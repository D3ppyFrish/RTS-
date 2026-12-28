using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

/// <summary>
/// Hard hits where the enemy is weak, adapting to where it has seen their army. Its waves go for the enemy town hall it knows
/// of that has the least guard round it (see <see cref="Guard"/>), not just the nearest one. And while no wave is out
/// because the enemy army is too strong to take on at their door, it sends a foray party of its fastest soldiers
/// at an enemy building it knows of that stands away from that army: from <see cref="ForayTicks"/> into the match,
/// with at least <see cref="ForayParty"/> soldiers to spare beyond the guard, at the building the party outweighs
/// the guard of by <see cref="ForayEdgePercent"/> that is nearest home (walls and towers are left to the waves, and
/// town halls too unless it has seen nobody at all round one lately: an unguarded town hall comes first, wherever it
/// is). The party knocks it down, then goes on to the next such building within <see cref="ForayHop"/> columns (or to
/// an unguarded town hall, with its time counted afresh; with nobody of theirs round it, to the nearest such building however
/// far, its time counted afresh too: a beaten enemy's town is found that way), and comes home when there is none, when what it sees round it outweighs it, or after
/// <see cref="ForayGiveUpTicks"/>; a soldier of it badly hurt comes home on its own. A building it broke off from
/// is left alone for <see cref="ForayShunTicks"/>, and the next party sets out <see cref="ForayAgainTicks"/> after.
/// No party leaves while a wave waits only for a look at their town (see the gathering in AiPlayer.HardArmy.cs): the
/// soldiers it would take are the wave's.
/// </summary>
public sealed partial class AiPlayer
{
    /// <summary>The first foray party sets out no earlier than this tick.</summary>
    public const int ForayTicks = 10 * 60 * Tps;
    /// <summary>Fewest and most soldiers in a foray party.</summary>
    public const int ForayParty = 6, ForayMost = 10;
    /// <summary>A foray party sets out only at a building whose guard it outweighs by this share (percent).</summary>
    public const int ForayEdgePercent = 250;
    /// <summary>
    /// Enemy soldiers it has seen within this many columns of a building are its guard; a known tower within
    /// <see cref="ForayTowerRadius"/> counts as <see cref="TowerSoldiers"/> soldiers of the party's kind.
    /// </summary>
    public const int ForayGuardRadius = 36, ForayTowerRadius = 14, TowerSoldiers = 3;
    /// <summary>After knocking a building down the party goes on to the next it outweighs within this many columns.</summary>
    public const int ForayHop = 40;
    /// <summary>A party gives up after this long; one that broke off leaves that building alone for this long; the next sets out this long after.</summary>
    public const int ForayGiveUpTicks = 4 * 60 * Tps, ForayShunTicks = 5 * 60 * Tps, ForayAgainTicks = 90 * Tps;
    /// <summary>A party that has hit its building within this many ticks is still at work there and does not give up.</summary>
    public const int ForayHitTicks = 10 * Tps;
    /// <summary>A soldier of the party below this share (percent) of its hit points comes home on its own.</summary>
    public const int ForayHurtPercent = 40;

    private readonly List<int> _foray = new();
    private int _forayTarget;
    private long _foraySent, _forayAt;
    private readonly List<(int Building, long Until)> _shunnedForays = new();

    /// <summary>The soldiers of its foray party now (by id); empty if none is out.</summary>
    public IReadOnlyList<int> ForayPartyIds => _foray;

    /// <summary>The enemy building its foray party is after (by id), or 0.</summary>
    public int ForayTarget => _foray.Count > 0 ? _forayTarget : 0;

    /// <summary>Foray parties it has sent out.</summary>
    public int Forays { get; private set; }

    /// <summary>
    /// What it reckons stands guard at (x, z): the worth (see <see cref="Power"/>) of the enemy soldiers it has seen
    /// within <see cref="ForayGuardRadius"/> columns lately, and <paramref name="towerWorth"/> for each enemy tower it
    /// knows of within <see cref="ForayTowerRadius"/> columns.
    /// </summary>
    private long Guard(int x, int z, long towerWorth)
    {
        long sum = 0;
        long r2 = (long)ForayGuardRadius * ForayGuardRadius, t2 = (long)ForayTowerRadius * ForayTowerRadius;
        foreach (var s in _spotted.Values)
            if (Rival(s.Owner) && Dist2(s.X, s.Z, x, z) <= r2) sum += s.Power;
        foreach (var k in _known.Values)
            if (k.Kind == BuildingKind.Tower && k.Active && Rival(k.Owner) && Dist2(k.X, k.Z, x, z) <= t2) sum += towerWorth;
        return sum;
    }

    /// <summary>
    /// Hard: the enemy town hall it knows of with the least guard round it (see <see cref="Guard"/>), the nearer
    /// one of two guarded alike (within a tenth); null if it knows of none.
    /// </summary>
    private Foe? WeakestHall(Simulation sim, int x, int z)
    {
        Foe? best = null;
        long bestGuard = 0, bestD = 0;
        long tower = TowerSoldiers * AverageWorth(sim);
        foreach (var k in _known.Values)
        {
            if (k.Kind != BuildingKind.TownHall || !k.Active || !Rival(k.Owner)) continue;
            long g = Guard(k.X, k.Z, tower), d = Dist2(k.X, k.Z, x, z);
            bool better = best == null
                || g * 10 < bestGuard * 9
                || (g * 9 <= bestGuard * 10 && d < bestD);
            if (better) (best, bestGuard, bestD) = (k, g, d);
        }
        return best;
    }

    /// <summary>The worth of an average soldier of its own (that of a fresh spearman's hit points if it has none).</summary>
    private long AverageWorth(Simulation sim)
    {
        var u = sim.Units;
        long sum = 0;
        int n = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != Player) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (!def.CanAttack || def.Role is UnitRole.Worker or UnitRole.Trader) continue;
            sum += Power(def, def.MaxHp);
            n++;
        }
        return n > 0 ? sum / n : 1000;
    }

    /// <summary>The foray party out (see the class notes), if any, keeps going; its soldiers are taken out of <paramref name="home"/>.</summary>
    private void ForayStep(Simulation sim, Building hall, List<int> home, Action<Command> issue)
    {
        _shunnedForays.RemoveAll(s => sim.Tick >= s.Until);
        _foray.RemoveAll(id => !sim.Units.Exists(id));
        if (_foray.Count == 0) return;
        home.RemoveAll(_foray.Contains);
        KeepForaying(sim, hall, issue);
    }

    /// <summary>
    /// With no wave and no foray party out, sends a foray party (see the class notes) out of <paramref name="home"/>
    /// if it has the soldiers to spare and an enemy building it knows of is weakly enough guarded.
    /// </summary>
    private void SendForay(Simulation sim, Building hall, List<int> home, Action<Command> issue)
    {
        var u = sim.Units;
        if (_foray.Count > 0 || sim.Tick < Math.Max(_forayAt, ForayTiming.First) || _wave.Count > 0) return;
        if (SavingForWave) return; // nearly a wave at home: those it would take are the wave's (AiPlayer.Warlord.cs)

        var (hx, hz) = Middle(hall);
        var ready = new List<int>(home);
        ready.RemoveAll(_mending.Contains);
        ready.RemoveAll(id => id == _scout || id == _explorer);
        ready.RemoveAll(id => u.IndexOf(id) is var i && (i < 0 || EngineAt(sim, i) || Hurt(sim, i, HealedPercent)
            || sim.Content.Units[u.Def[i]] is var d && (d.Heal > 0 && !d.CanAttack || d.Role == UnitRole.Siege)));
        ready.RemoveAll(id => LeadsWave(sim, u.IndexOf(id))); // its champion is kept for the waves and the town's defence (hero duels)
        int guard = Math.Max(LeastGuard, home.Count * HomeGuardPercent(sim, home) / 100);
        int spare = Math.Min(ForayMost, ready.Count - guard);
        if (spare < ForayParty) return;

        // The fastest go: a foray is over before the enemy army can come to it.
        ready.Sort((a, b) =>
        {
            var da = sim.Content.Units[u.Def[u.IndexOf(a)]];
            var db = sim.Content.Units[u.Def[u.IndexOf(b)]];
            int c = db.Speed.CompareTo(da.Speed);
            return c != 0 ? c : a.CompareTo(b);
        });
        var party = ready.GetRange(0, spare);
        long worth = PowerOf(sim, party);
        if (ForayGoal(sim, hx, hz, worth, 0) is not { } target) return;

        _foray.AddRange(party);
        _forayTarget = target.Id;
        _foraySent = sim.Tick;
        Forays++;
        home.RemoveAll(_foray.Contains);
        Note(sim, $"sends a foray party of {party.Count} (worth {worth / 1000}k) at their {target.Kind} at {target.X},{target.Z}, away from their army");
        Say(sim, LeaderMoment.Raid, issue);
        issue(new AttackMoveCommand(Player, _foray.ToArray(), target.AX, target.AZ));
    }

    /// <summary>
    /// The enemy building a party worth <paramref name="worth"/> at (x, z) goes for: an unguarded town hall if it knows
    /// of one (see the class notes), else of those it knows of that are not town halls, walls or towers, nor shunned, nor <paramref name="not"/>, and whose guard the party outweighs by
    /// <see cref="ForayEdgePercent"/>, the nearest (within <paramref name="reach"/> columns if that is above 0). Null if none.
    /// </summary>
    private Foe? ForayGoal(Simulation sim, int x, int z, long worth, int reach, int not = 0)
    {
        long tower = TowerSoldiers * AverageWorth(sim);
        Foe? best = null;
        long bestD = reach > 0 ? (long)reach * reach + 1 : long.MaxValue;
        foreach (var k in _known.Values)
        {
            if (!Rival(k.Owner) || k.Id == not || k.Kind is BuildingKind.Tower or BuildingKind.Wall
                or BuildingKind.Gate or BuildingKind.Bridge) continue;
            if (sim.Buildings.Get(k.Id) is { } b && b.Def.IsRampart) continue;
            if (_shunnedForays.Exists(s => s.Building == k.Id)) continue;
            long guard = Guard(k.X, k.Z, tower);
            // A town hall is left to the waves, unless it has seen nobody at all round it lately: then it is
            // the first thing a party goes for.
            bool hall = k.Kind == BuildingKind.TownHall;
            if (hall && (guard > 0 || !k.Active)) continue;
            long d = hall ? 0 : Dist2(k.X, k.Z, x, z);
            if (d >= bestD) continue;
            if (guard * ForayEdgePercent > worth * 100) continue;
            (bestD, best) = (d, k);
        }
        return best;
    }

    /// <summary>The foray party out: see the class notes.</summary>
    private void KeepForaying(Simulation sim, Building hall, Action<Command> issue)
    {
        var u = sim.Units;
        var (rx, rz) = RallyAt(sim, hall, null);
        // The badly hurt come home on their own.
        _scratch.Clear();
        foreach (int id in _foray)
            if (Hurt(sim, u.IndexOf(id), ForayHurtPercent)) _scratch.Add(id);
        if (_scratch.Count > 0)
        {
            _foray.RemoveAll(_scratch.Contains);
            issue(new MoveCommand(Player, _scratch.ToArray(), rx, rz));
            if (_foray.Count == 0)
            {
                Note(sim, "its foray party is beaten");
                EndForay(sim, shun: true);
                return;
            }
        }

        var (cx, cz) = Centroid(sim, _foray);
        long worth = PowerOf(sim, _foray);
        // What it sees round the party now: more than it is worth, and it breaks off.
        long near = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (!Rival(u.Owner[i]) || u.Subdued[i] || !sim.Vision.SeesUnit(Player, i)) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (!def.CanAttack || def.Role is UnitRole.Worker or UnitRole.Trader) continue;
            if (Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), cx, cz) <= (long)ForayGuardRadius * ForayGuardRadius / 4)
                near += Power(def, u.Hp[i]);
        }
        bool outweighed = near > worth;
        // Late, unless it is still knocking its building down.
        bool late = sim.Tick - _foraySent > ForayGiveUpTicks
            && !(sim.Buildings.Get(_forayTarget) is { } hit && hit.LastHitBy == Player && sim.Tick - hit.LastHit <= ForayHitTicks);
        if (outweighed || late)
        {
            Note(sim, outweighed ? $"its foray party of {_foray.Count} breaks off: it sees {near / 1000}k of theirs round it"
                : "its foray party gives up and comes home");
            issue(new MoveCommand(Player, _foray.ToArray(), rx, rz));
            EndForay(sim, shun: true);
            return;
        }

        if (!_known.ContainsKey(_forayTarget) || Target(sim, _forayTarget) is null)
        {
            int was = _forayTarget;
            // Nobody of theirs round it: the way on is open, so it goes on to the nearest building of theirs it
            // knows of however far, rather than home.
            if ((ForayGoal(sim, cx, cz, worth, ForayHop, was) ?? (near == 0 ? ForayGoal(sim, cx, cz, worth, 0, was) : null)) is { } next)
            {
                Note(sim, $"its foray party goes on to their {next.Kind} at {next.X},{next.Z}");
                _forayTarget = next.Id;
                // The way to a town hall, or past the hop, may be long: time afresh.
                if (next.Kind == BuildingKind.TownHall || Dist2(next.X, next.Z, cx, cz) > (long)ForayHop * ForayHop) _foraySent = sim.Tick;
                issue(new AttackMoveCommand(Player, _foray.ToArray(), next.AX, next.AZ));
                return;
            }
            Note(sim, "its foray party has done its work and comes home");
            issue(new MoveCommand(Player, _foray.ToArray(), rx, rz));
            EndForay(sim, shun: false);
            return;
        }

        if (sim.Tick % (5 * ArmyTicks) >= ArmyTicks) return;
        var t = _known[_forayTarget];
        // At the building, those standing about knock it down; the rest go on to it.
        var idle = Unordered(sim, _foray, t.AX, t.AZ);
        if (idle.Count == 0) return;
        if (Dist2(cx, cz, t.X, t.Z) <= 16L * 16) issue(new AttackBuildingCommand(Player, idle.ToArray(), t.Id));
        else issue(new AttackMoveCommand(Player, idle.ToArray(), t.AX, t.AZ));
    }

    private void EndForay(Simulation sim, bool shun)
    {
        if (shun && _forayTarget != 0) _shunnedForays.Add((_forayTarget, sim.Tick + ForayShunTicks));
        _foray.Clear();
        _forayTarget = 0;
        _forayAt = sim.Tick + ForayTiming.Again; // a raider's sooner (AiPlayer.Leader.cs)
    }
}
