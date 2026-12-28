using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

/// <summary>
/// Hunting parties (issue #78): the smart levels clear the lairs spread across the map (boar, stone giants,
/// bog horrors, crabs, wolves) for their rewards and prizes, but weigh each pack first. With no wave out and
/// soldiers to spare, a party sets out for the nearest lair it has seen within <see cref="HuntReach"/> that it
/// outweighs by <see cref="LairOddsPercent"/>: just enough soldiers, nearest the den first, and never so many
/// that fewer than the guard stay home. A lair too strong for what it can spare is left alone. A party that
/// is losing (what is left of it worth less than <see cref="BreakOffPercent"/> of what is left of the pack)
/// comes home, and that lair is left alone for <see cref="ShunTicks"/>.
/// </summary>
public sealed partial class AiPlayer
{
    /// <summary>The first hunting party sets out no earlier than this tick; after one ends the next may set out this many ticks later.</summary>
    public const int HuntTicks = 4 * 60 * Tps, HuntRetryTicks = 60 * Tps;
    /// <summary>A hunting party goes for lairs at most this far (columns) from the town hall, and comes home after this many ticks.</summary>
    public const int HuntReach = 200, HuntGiveUpTicks = 4 * 60 * Tps;
    /// <summary>A party (or the opening raid) is sent at a pack only worth at most 100/this of the soldiers sent (percent).</summary>
    public const int LairOddsPercent = 200;
    /// <summary>A party worth less than this percent of what is left of the pack breaks off and comes home.</summary>
    public const int BreakOffPercent = 100;
    /// <summary>A lair a party broke off from is left alone for this many ticks.</summary>
    public const int ShunTicks = 10 * 60 * Tps;
    /// <summary>The fewest soldiers in a hunting party.</summary>
    public const int LeastHunt = 2;

    /// <summary>The soldiers out hunting a lair, by id.</summary>
    public IReadOnlyList<int> HuntPartyIds => _huntParty;
    /// <summary>The lair the hunting party is after (0 if none is out).</summary>
    public int HuntLair => _huntParty.Count > 0 ? _huntLair : 0;
    /// <summary>Lairs it has cleared with a hunting party, and hunts it broke off.</summary>
    public int Hunts { get; private set; }
    public int HuntsBrokenOff { get; private set; }

    /// <summary>How near a lair's totem (columns) a hunting party has to be, seeing none of the pack, to attack the totem.</summary>
    public const int TotemNear = 12;

    private readonly List<int> _huntParty = new();
    private int _huntLair;
    private long _huntSent, _huntAt = HuntTicks;
    // Lairs left alone after a party broke off, until when; in the order they were left.
    private readonly List<(int Lair, long Until)> _shunned = new();

    /// <summary>
    /// What the monsters left in the lair's pack are worth (see <see cref="Power"/>), as they are now; those out raiding
    /// (see <see cref="Lair.Raiders"/>) are not at home to meet a party, and its defence deals with them.
    /// </summary>
    private static long PackWorth(Simulation sim, Lair lair)
    {
        if (lair.Raiders.Count == 0) return PowerOf(sim, (List<int>)[.. lair.Pack]);
        var home = new List<int>(lair.Pack.Count);
        foreach (int id in lair.Pack)
        {
            bool out_ = false;
            foreach (int r in lair.Raiders)
                if (r == id) { out_ = true; break; }
            if (!out_) home.Add(id);
        }
        return PowerOf(sim, home);
    }

    /// <summary>True if soldiers worth <paramref name="force"/> are enough to send at the lair's pack (see <see cref="LairOddsPercent"/>).</summary>
    private static bool Outweighs(Simulation sim, long force, Lair lair) =>
        force * 100 >= PackWorth(sim, lair) * LairOddsPercent * (MoonUp(sim) ? 3 : 2) / 2; // a blood moon's beasts strike harder (AiPlayer.WorldEvents.cs)

    /// <summary>
    /// A lair a hunting party may go for: on open ground (not the cavern; the dusk tree's only while it wants the tree,
    /// see <see cref="WantsDuskTree"/>), with monsters still about, and not shunned.
    /// </summary>
    private bool Huntable(Simulation sim, Lair lair)
    {
        // A nest whose pack is dead still stands until its totem is down (see LairDef.Totem).
        if (lair.Cleared || (lair.Pack.Count == 0 && sim.Monsters.TotemOf(lair) == null)) return false;
        if (lair.Monster.Lair is not { Cavern: CavernSpot.None } def) return false;
        if (def.Vault || def.Haunt) return false; // a vault's guardians and a haunted ruin's dead are a delve's (see AiPlayer.Vaults.cs)
        if (def.DuskTree && !WantsDuskTree(sim)) return false; // the warden only for a player that wants the tree
        foreach (var s in _shunned)
            if (s.Lair == lair.Id && sim.Tick < s.Until) return false;
        if (KeepsOff(sim, lair.X, lair.Z)) return false; // on the corrupted ground
        // A barrow's dead rise again however often they are killed: only a party with a unit that heals, to say the rite at
        // it, goes (see MonsterSystem.Barrows.cs).
        if (def.Barrow != null && !HasHealer(sim)) return false;
        if (RoostAwake(sim, lair)) return false; // a gargoyle roost only by day, while it is stone (AiPlayer.Gargoyles.cs)
        return !Smart || LairKnown(sim, lair) || Raider(lair); // a camp that raided it is known (AiPlayer.Raided.cs)
    }

    /// <summary>
    /// The hunting party: it attack-moves on the pack (where it sees one of them, else the den), and ends when
    /// the lair is cleared, when it is wiped out or losing, or after <see cref="HuntGiveUpTicks"/>. With none out,
    /// no wave out and soldiers to spare at home, a new one sets out. The party is taken out of <paramref name="home"/>.
    /// </summary>
    private void HuntStep(Simulation sim, Building hall, List<int> home, int guardPercent, Action<Command> issue)
    {
        var u = sim.Units;
        _huntParty.RemoveAll(id => !u.Exists(id));
        _shunned.RemoveAll(s => sim.Tick >= s.Until);
        if (_huntParty.Count > 0)
        {
            home.RemoveAll(_huntParty.Contains);
            StepHunt(sim, hall, issue);
            return;
        }
        // A witch coven brewing a curse on it is gone after at once, not only when the next hunt is due (MonsterSystem.Covens.cs).
        if ((sim.Tick < _huntAt && !Brewed(sim)) || _wave.Count > 0) return;
        // Making its final push, its soldiers are for the rival's town, not the lairs on the way (AiPlayer.FinalPush.cs): on CI
        // seed 3 a hunting party of 31 left in the middle of a push, and the push, weighing those left at home, ended.
        if (Pushing && !Brewed(sim)) return;

        var (hx, hz) = Middle(hall);
        // Not while its town is under attack, or just was: those it would send are needed at home.
        if (NearestEnemy(sim, hx, hz, 2 * DefendRadius, soldiersOnly: true) >= 0 || (Hard && sim.Tick - _alarm <= AlarmTicks)) return;
        var ready = new List<int>(home);
        ready.RemoveAll(_mending.Contains);
        ready.RemoveAll(id => Hurt(sim, u.IndexOf(id), HealedPercent));
        ready.RemoveAll(id => LeadsWave(sim, u.IndexOf(id))); // its champion is kept for the waves and the town's defence (hero duels)
        int guard = Math.Max(LeastGuard, home.Count * guardPercent / 100);
        int spare = ready.Count - guard;
        if (spare < LeastHunt) return;
        long force = 0;
        foreach (int id in ready) force += PowerOf(sim, [id]);

        // The nearest lair it can beat with what it can spare; a camp that has raided it before any other within reach.
        Lair? best = null;
        bool bestRaider = false;
        long bestD = long.MaxValue;
        foreach (var lair in sim.Monsters.Lairs)
        {
            if (!Huntable(sim, lair)) continue;
            bool raider = Raider(lair);
            if (bestRaider && !raider) continue;
            if (!raider && SavingForWave) continue; // nearly a wave at home: only a camp that raids it (AiPlayer.Warlord.cs)
            long d = Dist2(hx, hz, lair.X, lair.Z);
            // Beyond its reach only a lair on its way to a far rival (AiPlayer.ClearWay.cs).
            bool far = d > (long)HuntReach * HuntReach;
            // Among lairs alike, one with a bounty on its pack is gold for the taking, and rivals race for it
            // (Units/BountySystem.cs): it counts as half as far.
            if (Smart && Bountied(sim, lair)) d /= 4;
            if (far && !OnTheWay(sim, hx, hz, lair.X, lair.Z) || (d >= bestD && !(raider && !bestRaider))) continue;
            // What it can spare: all but the guard, those nearest the den first.
            SortNearest(sim, ready, lair.X, lair.Z);
            if (lair.Monster.Dragon != null) RangedFirst(sim, ready); // a dragon is brought down by shots (AiPlayer.Dragon.cs)
            if (lair.Monster.Dragon != null ? TooFewShooters(sim, ready.GetRange(0, spare), lair) : !Outweighs(sim, PowerOf(sim, ready.GetRange(0, spare)), lair)) continue;
            (bestD, best, bestRaider) = (d, lair, raider);
        }
        if (best == null) return;

        // Just enough of them: the nearest to the den until the party outweighs the pack. A barrow's party takes a unit
        // that heals along, to say the rite.
        SortNearest(sim, ready, best.X, best.Z);
        if (best.Monster.Lair!.Barrow != null && Healer(sim) is int priest and > 0)
        {
            _huntParty.Add(priest);
            ready.Remove(priest);
        }
        bool dragon = best.Monster.Dragon != null;
        if (dragon) RangedFirst(sim, ready);
        long worth = 0, pack = PackWorth(sim, best);
        foreach (int id in ready)
        {
            if (_huntParty.Count >= spare) break;
            if (!dragon && _huntParty.Count >= LeastHunt && Outweighs(sim, worth, best)) break; // all it can spare at a dragon
            _huntParty.Add(id);
            worth += PowerOf(sim, [id]);
        }
        home.RemoveAll(_huntParty.Contains);
        _huntLair = best.Id;
        _huntSent = sim.Tick;
        Note(sim, $"sends a party of {_huntParty.Count} (worth {worth / 1000}k) to clear the {best.Monster.Name} {(bestRaider ? "camp that raids it" : "lair")} at {best.X},{best.Z} (worth {pack / 1000}k)");
        issue(new AttackMoveCommand(Player, _huntParty.ToArray(), best.X, best.Z, best.Y));
    }

    /// <summary>The party out: see <see cref="HuntStep"/>.</summary>
    private void StepHunt(Simulation sim, Building hall, Action<Command> issue)
    {
        var u = sim.Units;
        var lair = sim.Monsters.GetLair(_huntLair);
        if (lair == null || lair.Cleared)
        {
            if (lair != null && lair.ClearedBy == Player) Hunts++;
            Note(sim, $"its hunting party is done: the lair is {(lair?.ClearedBy == Player ? "ours" : "cleared")}");
            EndHunt(sim, hall, issue, home: false);
            return;
        }
        long worth = PowerOf(sim, _huntParty), pack = PackWorth(sim, lair);
        if (lair.Monster.Dragon != null ? TooFewShooters(sim, _huntParty, lair, odds: 1, least: DragonShooters / 2) : worth * 100 < pack * BreakOffPercent)
        {
            HuntsBrokenOff++;
            _shunned.Add((lair.Id, sim.Tick + ShunTicks));
            Note(sim, $"its hunting party breaks off from the {lair.Monster.Name} lair: {worth / 1000}k left against {pack / 1000}k");
            EndHunt(sim, hall, issue, home: true);
            return;
        }
        if (RoostAwake(sim, lair))
        {
            Note(sim, $"its hunting party leaves the {lair.Monster.Name} roost before nightfall");
            EndHunt(sim, hall, issue, home: true);
            return;
        }
        if (sim.Tick - _huntSent > HuntGiveUpTicks)
        {
            Note(sim, "its hunting party gives up and comes home");
            EndHunt(sim, hall, issue, home: true);
            return;
        }
        if (sim.Tick % (5 * ArmyTicks) >= ArmyTicks) return;
        // After the pack where it sees one of them (a pack roams), else to the den.
        var (gx, gy, gz) = (lair.X, lair.Y, lair.Z);
        bool seen = false;
        foreach (int id in lair.Pack)
        {
            int i = u.IndexOf(id);
            if (i < 0 || !sim.Vision.SeesUnit(Player, i)) continue;
            (gx, gy, gz) = (u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt());
            seen = true;
            break;
        }
        // A nest that hatches again while its totem stands, or a barrow that raises its dead: the party goes to the den.
        bool hatches = lair.Monster.Lair!.GrowTicks > 0 && (lair.Totem != 0 || lair.Monster.Lair.Barrow != null);
        if (hatches) (gx, gy, gz) = (lair.X, lair.Y, lair.Z);
        var idle = Unordered(sim, _huntParty, gx, gz);
        if (idle.Count == 0) return;
        // No monster in sight and a totem at the den (see LairDef.Totem): knock it down. A nest that hatches again while
        // its totem stands (the giant hornets' hive) is never swatted clear: the party goes for the hive once near it.
        int first = u.IndexOf(idle[0]);
        if ((!seen || hatches) && sim.Monsters.TotemOf(lair) is { } totem && Dist2(gx, gz, u.X[first].FloorToInt(), u.Z[first].FloorToInt()) <= (long)TotemNear * TotemNear)
            issue(new AttackBuildingCommand(Player, idle.ToArray(), totem.Id));
        else issue(new AttackMoveCommand(Player, idle.ToArray(), gx, gz, gy));
    }

    /// <summary>The hunt is over: the hurt go home to heal, and all of them home if <paramref name="home"/>.</summary>
    private void EndHunt(Simulation sim, Building hall, Action<Command> issue, bool home)
    {
        var u = sim.Units;
        foreach (int id in _huntParty)
            if (Hurt(sim, u.IndexOf(id), HealedPercent) && !_mending.Contains(id)) _mending.Add(id);
        if (home && _huntParty.Count > 0)
        {
            var (rx, rz) = RallyAt(sim, hall, null);
            issue(new MoveCommand(Player, _huntParty.ToArray(), rx, rz));
        }
        _huntParty.Clear();
        _huntLair = 0;
        _huntAt = sim.Tick + HuntRetryTicks;
    }

    /// <summary>True if one of the lair's pack has a bounty on it (see <see cref="BountySystem"/>): rivals race for it, so it goes first.</summary>
    private static bool Bountied(Simulation sim, Lair lair)
    {
        foreach (var b in sim.Bounties.Posted)
            foreach (int id in lair.Pack)
                if (id == b.Target) return true;
        return false;
    }

    /// <summary>True if the player has a unit that heals (see <see cref="Healer"/>).</summary>
    private bool HasHealer(Simulation sim) => Healer(sim) > 0;

    /// <summary>
    /// The player's unit (an id) that heals, lowest id first, not in a party already and not mending; 0 if none: the one
    /// a barrow's hunting party takes along to say the rite (see <see cref="Units.MonsterSystem.RiteSayer"/>).
    /// </summary>
    private int Healer(Simulation sim)
    {
        var u = sim.Units;
        int best = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != Player || u.Subdued[i] || sim.Content.Units[u.Def[i]].Heal <= 0) continue;
            int id = u.Id[i];
            if (_huntParty.Contains(id) || _mending.Contains(id)) continue;
            if (best == 0 || id < best) best = id;
        }
        return best;
    }

    /// <summary>Sorts the units by id nearest (x, z) first (ties by id).</summary>
    private static void SortNearest(Simulation sim, List<int> ids, int x, int z)
    {
        var u = sim.Units;
        ids.Sort((a, b) =>
        {
            int ia = u.IndexOf(a), ib = u.IndexOf(b);
            int c = Dist2(u.X[ia].FloorToInt(), u.Z[ia].FloorToInt(), x, z).CompareTo(Dist2(u.X[ib].FloorToInt(), u.Z[ib].FloorToInt(), x, z));
            return c != 0 ? c : a.CompareTo(b);
        });
    }
}
