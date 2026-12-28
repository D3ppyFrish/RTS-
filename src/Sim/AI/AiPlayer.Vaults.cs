using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Sim.AI;

/// <summary>
/// Delving (the sealed vaults in the deep caves, see <see cref="RuinSystem.Vaults"/>): from Normal up, once the match is
/// <see cref="DelveTicks"/> old, with no wave out and soldiers to spare beyond the guard (and, for Hard, beyond a wave's worth), a delving party goes down to
/// the nearest vault it knows of (found by its units underground, or told of by the writing in a ruin it searched)
/// within <see cref="DelveReach"/> of its town hall that nobody has searched. While the vault's sentinels stand, the
/// party is enough soldiers to outweigh them by <see cref="LairOddsPercent"/> (a vault too strong for what it can spare
/// is left alone); it attack-moves on the vault until they are dead, then searches it, together. It breaks off and
/// comes home, leaving that vault alone for <see cref="ShunTicks"/>, when it is losing (worth less than
/// <see cref="BreakOffPercent"/> of the sentinels left), and gives up after <see cref="DelveGiveUpTicks"/>. Its
/// ruin parties and hunting parties leave the vaults and their sentinels to it. All numbers are first guesses.
/// </summary>
public sealed partial class AiPlayer
{
    /// <summary>The first delving party sets out no earlier than this tick; after one ends the next may set out this many ticks later.</summary>
    public const int DelveTicks = 12 * 60 * Tps, DelveRetryTicks = 90 * Tps;
    /// <summary>A delving party goes to vaults at most this far (columns) from the town hall, and comes home after this many ticks.</summary>
    public const int DelveReach = 320, DelveGiveUpTicks = 6 * 60 * Tps;
    /// <summary>The fewest soldiers in a delving party; with its sentinels dead, it is this many.</summary>
    public const int LeastDelve = 2;

    /// <summary>The soldiers out delving, by id.</summary>
    public IReadOnlyList<int> DelvePartyIds => _delveParty;
    /// <summary>The vault (index in <see cref="RuinSystem.Ruins"/>) the delving party is after, or -1.</summary>
    public int DelveTarget => _delveParty.Count > 0 ? _delveVault : -1;
    /// <summary>Vaults it has searched, and delves it broke off.</summary>
    public int VaultsSearched { get; private set; }
    public int DelvesBrokenOff { get; private set; }

    private readonly List<int> _delveParty = new();
    private int _delveVault = -1;
    private long _delveSent, _delveAt = DelveTicks;
    private readonly List<(int Vault, long Until)> _shunnedVaults = new();

    /// <summary>What a haunted ruin's dead are reckoned at against a party, in percent of their worth: weapons pass through them until the wardfires burn.</summary>
    public const int HauntWorthPercent = 200;

    /// <summary>What the vault's sentinels left are worth (0 once they are dead); for a haunted ruin, its dead (see <see cref="HauntWorth"/>).</summary>
    private static long SentinelWorth(Simulation sim, AncientRuin vault)
    {
        if (vault.Haunted) return HauntWorth(sim, vault);
        if (vault.Guards == RuinSystem.Dormant) // not woken yet: a full pack of them, as they will step out
            return sim.Content.VaultGuards.Count > 0 && sim.Content.VaultGuards[0] is { Lair: { } l } g ? Power(g, g.MaxHp) * l.Pack : 0;
        return sim.Ruins.Guarded(vault) && sim.Monsters.GetLair(vault.Guards) is { } lair ? PackWorth(sim, lair) : 0;
    }

    /// <summary>
    /// What a haunted ruin's dead are worth to a party (0 once it can be searched): while any wardfire is dark, a full pack
    /// (the fallen rise again) at <see cref="HauntWorthPercent"/>; once all burn, those left.
    /// </summary>
    private static long HauntWorth(Simulation sim, AncientRuin ruin)
    {
        if (!sim.Ruins.Guarded(ruin) || sim.Content.HauntGuards.Count == 0 || sim.Content.HauntGuards[0] is not { Lair: { } l } g) return 0;
        long full = Power(g, g.MaxHp) * l.Pack * HauntWorthPercent / 100;
        if (!ruin.Laid || sim.Monsters.GetLair(ruin.Guards) is not { } lair) return full;
        return PackWorth(sim, lair) * HauntWorthPercent / 100;
    }

    /// <summary>The places a delving party may go: the sealed vaults it knows of, then the haunted ruins it has seen.</summary>
    private IEnumerable<AncientRuin> DelveSites(Simulation sim)
    {
        foreach (var v in sim.Ruins.Vaults) yield return v;
        foreach (var h in sim.Ruins.Haunts)
            if (RuinSeen(sim, h)) yield return h;
    }

    /// <summary>The delving party: see the class notes. The party is taken out of <paramref name="home"/>.</summary>
    private void DelveStep(Simulation sim, Building hall, List<int> home, int guardPercent, Action<Command> issue)
    {
        if (!Skilled) return;
        var u = sim.Units;
        _delveParty.RemoveAll(id => !u.Exists(id));
        _shunnedVaults.RemoveAll(s => sim.Tick >= s.Until);
        if (_delveVault >= 0)
        {
            home.RemoveAll(_delveParty.Contains);
            StepDelve(sim, hall, issue);
            return;
        }
        if (sim.Tick < _delveAt || sim.Ruins.Vaults.Count == 0 && sim.Ruins.Haunts.Count == 0 || _wave.Count > 0) return;

        var (hx, hz) = Middle(hall);
        if (NearestEnemy(sim, hx, hz, 2 * DefendRadius, soldiersOnly: true) >= 0 || (Hard && sim.Tick - _alarm <= AlarmTicks)) return;
        var ready = new List<int>(home);
        ready.RemoveAll(_mending.Contains);
        ready.RemoveAll(id => id == _scout || id == _explorer);
        ready.RemoveAll(id => Hurt(sim, u.IndexOf(id), HealedPercent) || !sim.Ruins.CanSearch(u.IndexOf(id)));
        int guard = Math.Max(LeastGuard, home.Count * guardPercent / 100);
        // Hard keeps a wave's worth at home besides: the vault waits, the war does not.
        int spare = ready.Count - guard - (Hard ? LeastHardWave : 0);
        if (spare < LeastDelve) return;

        AncientRuin? best = null;
        long bestD = (long)DelveReach * DelveReach + 1;
        foreach (var vault in DelveSites(sim))
        {
            if (vault.Searched || !sim.Ruins.Knows(Player, vault) || _shunnedVaults.Exists(s => s.Vault == vault.Index)) continue;
            long d = Dist2(hx, hz, vault.X, vault.Z);
            if (d >= bestD || KeepsOff(sim, vault.X, vault.Z)) continue;
            SortNearest(sim, ready, vault.X, vault.Z);
            long guards = SentinelWorth(sim, vault);
            if (guards > 0 && PowerOf(sim, ready.GetRange(0, spare)) * 100 < guards * LairOddsPercent) continue;
            (bestD, best) = (d, vault);
        }
        if (best == null) return;

        // Just enough of them, nearest the vault first.
        SortNearest(sim, ready, best.X, best.Z);
        long worth = 0, need = SentinelWorth(sim, best);
        foreach (int id in ready)
        {
            if (_delveParty.Count >= spare) break;
            if (_delveParty.Count >= LeastDelve && worth * 100 >= need * LairOddsPercent) break;
            _delveParty.Add(id);
            worth += PowerOf(sim, [id]);
        }
        home.RemoveAll(_delveParty.Contains);
        _delveVault = best.Index;
        _delveSent = sim.Tick;
        Note(sim, $"sends a delving party of {_delveParty.Count} (worth {worth / 1000}k) to the {(best.Haunted ? "haunted ruin" : "sealed vault")} at {best.X},{best.Y},{best.Z} ({(best.Haunted ? "its dead" : "sentinels")} worth {need / 1000}k)");
        GoDelve(sim, best, _delveParty, issue);
    }

    /// <summary>Sends the units at the vault: at its sentinels while they stand, else in to search it.</summary>
    private void GoDelve(Simulation sim, AncientRuin vault, List<int> ids, Action<Command> issue)
    {
        if (ids.Count == 0) return;
        // A copy: those sent to the wardfires are taken out of it, not out of the party (ids is often the party itself, which
        // KindleWardfires goes through: taking them out of the list it goes through threw).
        var fight = new List<int>(ids);
        if (vault.Haunted && sim.Ruins.Guarded(vault)) KindleWardfires(sim, vault, fight, issue);
        if (fight.Count == 0) return;
        if (sim.Ruins.Guarded(vault)) issue(new AttackMoveCommand(Player, fight.ToArray(), vault.X, vault.Z, vault.Y + 1));
        else issue(new SearchRuinCommand(Player, fight.ToArray(), vault.Index));
    }

    /// <summary>
    /// At a haunted ruin: for each dark wardfire with none of the party at it or on the way, the one of <paramref name="ids"/>
    /// nearest it goes to stand by it and kindle it (and is taken out of <paramref name="ids"/>); the rest fight.
    /// </summary>
    private void KindleWardfires(Simulation sim, AncientRuin ruin, List<int> ids, Action<Command> issue)
    {
        var u = sim.Units;
        foreach (var f in ruin.Wardfires)
        {
            if (f.Lit) continue;
            bool manned = false;
            foreach (int id in _delveParty)
            {
                int i = u.IndexOf(id);
                if (i < 0) continue;
                bool going = u.Order[i] == UnitOrder.Move && u.OrderX[i] == f.X && u.OrderZ[i] == f.Z;
                bool there = u.Target[i] == 0 && Math.Abs(u.X[i].FloorToInt() - f.X) <= RuinSystem.KindleReach
                    && Math.Abs(u.Z[i].FloorToInt() - f.Z) <= RuinSystem.KindleReach;
                if (going || there) { manned = true; ids.Remove(id); }
            }
            if (manned || ids.Count == 0) continue;
            SortNearest(sim, ids, f.X, f.Z);
            int go = ids[0];
            ids.RemoveAt(0);
            issue(new MoveCommand(Player, [go], f.X, f.Z));
        }
    }

    /// <summary>The party out: see <see cref="DelveStep"/>.</summary>
    private void StepDelve(Simulation sim, Building hall, Action<Command> issue)
    {
        var u = sim.Units;
        var vault = sim.Ruins.Ruins[_delveVault];
        if (vault.Searched)
        {
            if (vault.SearchedBy == Player) VaultsSearched++;
            Note(sim, $"its delving party is done: the vault at {vault.X},{vault.Z} is {(vault.SearchedBy == Player ? "searched" : "searched by another")}");
            EndDelve(sim, hall, issue, home: true);
            return;
        }
        long worth = PowerOf(sim, _delveParty), guards = SentinelWorth(sim, vault);
        if (_delveParty.Count == 0 || worth * 100 < guards * BreakOffPercent)
        {
            DelvesBrokenOff++;
            _shunnedVaults.Add((vault.Index, sim.Tick + ShunTicks));
            Note(sim, $"its delving party breaks off from the vault at {vault.X},{vault.Z}: {worth / 1000}k left against {guards / 1000}k");
            EndDelve(sim, hall, issue, home: true);
            return;
        }
        if (sim.Tick - _delveSent > DelveGiveUpTicks)
        {
            Note(sim, "its delving party gives up and comes home");
            EndDelve(sim, hall, issue, home: true);
            return;
        }
        if (sim.Tick % (5 * ArmyTicks) >= ArmyTicks) return;
        _scratch.Clear();
        if (guards > 0)
        {
            // At the sentinels: those not fighting nor on their way already.
            foreach (int id in Unordered(sim, _delveParty, vault.X, vault.Z)) _scratch.Add(id);
        }
        else
            foreach (int id in NotFighting(sim, _delveParty))
                if (sim.Ruins.Searching(id) != vault.Index && sim.Ruins.CanSearch(u.IndexOf(id))) _scratch.Add(id);
        GoDelve(sim, vault, _scratch, issue);
    }

    /// <summary>The delve is over: the hurt go home to heal, and all of them home if <paramref name="home"/>.</summary>
    private void EndDelve(Simulation sim, Building hall, Action<Command> issue, bool home)
    {
        var u = sim.Units;
        foreach (int id in _delveParty)
            if (Hurt(sim, u.IndexOf(id), HealedPercent) && !_mending.Contains(id)) _mending.Add(id);
        if (home && _delveParty.Count > 0)
        {
            var (rx, rz) = RallyAt(sim, hall, null);
            issue(new MoveCommand(Player, _delveParty.ToArray(), rx, rz));
        }
        _delveParty.Clear();
        _delveVault = -1;
        _delveAt = sim.Tick + DelveRetryTicks;
    }
}
