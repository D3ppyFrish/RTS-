using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Ambushes (see "Setting an ambush" under Armies and "Leaders" under Winning and computer players in docs/rules.md): a
// computer player whose leader's temperament suits it sends a small party out from home as an army to lie in wait on the
// way its rivals come, the straight line from its town hall to the nearest rival town hall it knows of. The army system does
// the rest (finding cover, holding fire, springing it, letting too strong an enemy pass, slipping away when found), with the
// battle plan its leader gives every army it sends (AiPlayer.Leader.cs). A schemer lays one from Normal up, in the middle
// ground; a raider at Hard, far forward on their side; a builder at Hard, close in, guarding the way to its town. A steady
// leader, Easy and Classic never do. The party comes home when it is beaten, when it found no cover there, or after a while
// out with nothing sprung, and the next is laid a few minutes later. The thinking it adds is a few sums once a second.
public sealed partial class AiPlayer
{
    /// <summary>Ticks between one ambush party coming home and the next setting out.</summary>
    public const int AmbushAgainTicks = 3 * 60 * Tps;

    /// <summary>The longest (ticks) an ambush party stays out without springing it before it comes home.</summary>
    public const int AmbushOutTicks = 6 * 60 * Tps;

    /// <summary>Soldiers it keeps at home besides the party, at the least, before it sends one.</summary>
    public const int AmbushKeep = 6;

    /// <summary>An ambush party down to this share (percent) of its soldiers is beaten and comes home.</summary>
    public const int AmbushBeatenPercent = 50;

    // The party being formed into an army (unit ids), its army (id) once formed, where its trap is, when it set out,
    // how many it set out with, and when the next may set out.
    private readonly List<int> _ambushForming = new();
    private int _ambushArmy;
    private (int X, int Z) _ambushAt;
    private long _ambushSent, _ambushNext;
    private int _ambushSize;
    // Where its ambushes were found, beaten or waited for nothing, and when: it lays the next one elsewhere.
    private readonly List<(int X, int Z, long Tick)> _spentTraps = new();

    /// <summary>The army (id) of its ambush party that is out, or 0.</summary>
    public int AmbushArmy => _ambushArmy;

    /// <summary>Ambush parties it has sent out so far.</summary>
    public int AmbushesLaid { get; private set; }

    /// <summary>
    /// How a computer player of this level and temperament lays ambushes: the earliest tick, how many soldiers a party, and how
    /// far (columns) from its town hall toward the rival's the trap lies; null if it never does.
    /// </summary>
    public static (int From, int Party, int Distance)? AmbushPlan(AiLevel level, Temperament temperament) => (level, temperament) switch
    {
        (AiLevel.Normal, Temperament.Schemer) => (4 * 60 * Tps, 5, 40),
        (AiLevel.Hard, Temperament.Schemer) => (4 * 60 * Tps, 6, 40),
        (AiLevel.Hard, Temperament.Raider) => (4 * 60 * Tps, 8, 56),
        (AiLevel.Hard, Temperament.Builder) => (8 * 60 * Tps, 6, 28),
        _ => null,
    };

    /// <summary>True if the unit (id) is in its ambush party, or being formed into it.</summary>
    private bool InAmbush(Simulation sim, int id)
    {
        if (_ambushForming.Count > 0 && _ambushForming.Contains(id)) return true;
        return _ambushArmy != 0 && sim.Armies.Of(id) is { } a && a.Id == _ambushArmy;
    }

    /// <summary>
    /// Once a second: its ambush party is formed and sent, watched while it is out, or (when its leader lays ambushes and the
    /// time has come) chosen from <paramref name="home"/>, which loses those it takes.
    /// </summary>
    private void LayAmbush(Simulation sim, Building hall, List<int> home, Action<Command> issue)
    {
        if (AmbushPlan(Level, Temperament) is not var (from, party, distance)) return;
        var armies = sim.Armies;
        var u = sim.Units;
        if (_ambushForming.Count > 0)
        {
            Army? a = null;
            foreach (int id in _ambushForming)
                if (u.Exists(id) && armies.Of(id) is { } found && found.Owner == Player) { a = found; break; }
            var ids = _ambushForming.FindAll(u.Exists);
            _ambushForming.Clear();
            if (a == null)
            {
                _ambushNext = sim.Tick + AmbushAgainTicks;
                return;
            }
            _ambushArmy = a.Id;
            issue(new ArmySetupCommand(Player, a.Id, false, UnitStance.Aggressive, 0));
            var (plan, rules) = PlanFor(sim, PowerOf(sim, ids));
            if (plan != BattlePlan.None) issue(new ArmyPlanCommand(Player, a.Id, plan, rules));
            // From Hard it waylays: the party lays its own trap by the spot, where it sees their soldiers walk, and moves it
            // when it is found or learned (ArmySystem.Waylay.cs).
            issue(new ArmyGoalCommand(Player, a.Id, Level >= AiLevel.Hard ? ArmyGoal.Waylay : ArmyGoal.Ambush, _ambushAt.X, _ambushAt.Z));
            return;
        }
        if (_ambushArmy != 0)
        {
            var a = armies.Get(_ambushArmy);
            string? why = a == null || a.Count * 100 < _ambushSize * AmbushBeatenPercent ? "is beaten"
                : !ArmySystem.Ambushes(a) ? "was given other orders"
                : a.Ambush == Units.AmbushStep.Waiting && a.CoverCount == 0 ? "found no cover there"
                : sim.Tick - _ambushSent >= AmbushOutTicks && a.Springs == 0 && a.Ambush == Units.AmbushStep.Waiting ? "waited long enough"
                : null;
            if (why != null) EndAmbush(sim, hall, why, issue);
            return;
        }
        if (sim.Tick < from || sim.Tick < _ambushNext) return;
        if (home.Count < party + AmbushKeep) return;
        if (SavingForWave) return; // nearly a wave, its parties counted: those it would take are the wave's (AiPlayer.Warlord.cs)
        var (hx, hz) = Middle(hall);
        if (EnemyHall(sim, hx, hz) is not { } foe) return;
        // Learned (ArmySystem.Lessons.cs): lie in wait on the side that rival's raids keep coming from, not the straight way.
        int tx = foe.X, tz = foe.Z;
        string way = $"on the way from their town hall at {foe.X},{foe.Z}";
        if (sim.Armies.Approach(Player, foe.Owner) is { } habit)
        {
            var (sx, sz) = ArmySystem.SideWay(habit.Side);
            int far = distance * 2 + 16;
            tx = Math.Clamp(hx + sx * far / 100, 1, sim.World.SizeX - 2);
            tz = Math.Clamp(hz + sz * far / 100, 1, sim.World.SizeZ - 2);
            way = $"on the side their raids keep coming from ({habit.Times} times)";
        }
        _spentTraps.RemoveAll(t => sim.Tick - t.Tick > (long)ArmySystem.TrapForgetSeconds * Tps);
        if ((TrapWithCover(sim, hx, hz, tx, tz, distance, _spentTraps) ?? TrapWithCover(sim, hx, hz, tx, tz, distance)) is not { } spot)
        {
            _ambushNext = sim.Tick + AmbushAgainTicks;
            Note(sim, $"finds no cover to lie in wait {way}");
            return;
        }
        // Its archers first (they strike from cover best), then the rest; no machines, none hurt.
        var pick = home.FindAll(id => u.IndexOf(id) is var i && i >= 0 && !EngineAt(sim, i) && !Hurt(sim, i, HealedPercent));
        pick.Sort((p, q) =>
        {
            bool rp = sim.Content.Units[u.Def[u.IndexOf(p)]].IsRanged, rq = sim.Content.Units[u.Def[u.IndexOf(q)]].IsRanged;
            return rp != rq ? (rp ? -1 : 1) : p.CompareTo(q);
        });
        if (pick.Count < party) return;
        var go = pick.GetRange(0, party);
        _ambushForming.AddRange(go);
        home.RemoveAll(go.Contains);
        _ambushAt = spot;
        _ambushSent = sim.Tick;
        _ambushSize = go.Count;
        AmbushesLaid++;
        issue(new ArmyCommand(Player, go.ToArray(), 0));
        Note(sim, $"sends {go.Count} to lie in wait at {spot.X},{spot.Z}, {way}");
    }

    /// <summary>Columns of cover (sampled every other column each way) round a trap that are enough to lie in.</summary>
    public const int AmbushCoverNeeded = 6;

    /// <summary>
    /// Where on the way from its town hall (hx, hz) to the rival's (tx, tz) to lay its trap: the spot <paramref name="distance"/>
    /// columns out if there is cover round it to lie in (see <see cref="ArmySystem.Covered"/>), else the nearest of the spots
    /// a little nearer home, further out or to either side of the way that has; null if none has.
    /// </summary>
    private static (int X, int Z)? TrapWithCover(Simulation sim, int hx, int hz, int tx, int tz, int distance,
        List<(int X, int Z, long Tick)>? spent = null)
    {
        long dx = tx - hx, dz = tz - hz;
        long len = Math.Max(1, IntMath.ISqrt(dx * dx + dz * dz));
        foreach (int along in new[] { 0, -8, 8, -16, 16 })
        foreach (int side in new[] { 0, -12, 12 })
        {
            int d = distance + along;
            if (d < 8 || d >= len - 8) continue;
            var (x, z) = Toward(hx, hz, tx, tz, d, sim.World);
            x = Math.Clamp(x + (int)(-dz * side / len), 1, sim.World.SizeX - 2);
            z = Math.Clamp(z + (int)(dx * side / len), 1, sim.World.SizeZ - 2);
            if (spent != null && spent.Exists(t => (long)(t.X - x) * (t.X - x) + (long)(t.Z - z) * (t.Z - z) < (long)ArmySystem.TrapMerge * ArmySystem.TrapMerge)) continue;
            if (CoverAround(sim, x, z) >= AmbushCoverNeeded) return (x, z);
        }
        return null;
    }

    /// <summary>Covered columns round (x, z) within the army's reach for hiding, sampled every other column each way.</summary>
    private static int CoverAround(Simulation sim, int x, int z)
    {
        var w = sim.World;
        int r = ArmySystem.HideReach, n = 0;
        for (int cz = z - r; cz <= z + r; cz += 2)
        for (int cx = x - r; cx <= x + r; cx += 2)
        {
            if (Math.Max(Math.Abs(cx - x), Math.Abs(cz - z)) < ArmySystem.HideGap || !w.InBounds(cx, 0, cz)) continue;
            int y = Walk.GroundLevel(w, cx, cz);
            if (y < 0 || sim.Walkable.Node(cx, cz, y) < 0) continue;
            if (sim.Armies.Covered(cx, y, cz, x, z) && ++n >= AmbushCoverNeeded) return n;
        }
        return n;
    }

    /// <summary>Its ambush party comes home: out of its army, soldiers at home again (the hurt to heal), the next one later.</summary>
    private void EndAmbush(Simulation sim, Building hall, string why, Action<Command> issue)
    {
        var u = sim.Units;
        var members = new List<int>();
        if (sim.Armies.Get(_ambushArmy) is { } a)
        {
            members.AddRange(a.Members);
            // A trap that was found, beaten or that nobody walked into is spent: the next is laid somewhere else, as a rival who
            // met it there will march round it (ArmySystem.Lessons.cs).
            if (sim.Armies.Learns && (a.Spotter != 0 || why is "is beaten" or "waited long enough")) _spentTraps.Add((_ambushAt.X, _ambushAt.Z, sim.Tick));
        }
        else if (sim.Armies.Learns && why == "is beaten") _spentTraps.Add((_ambushAt.X, _ambushAt.Z, sim.Tick));
        _ambushArmy = 0;
        _ambushNext = sim.Tick + AmbushAgainTicks;
        Note(sim, $"its ambush party {why} and comes home");
        if (members.Count == 0) return;
        var ids = members.ToArray();
        issue(new ArmyCommand(Player, ids, -1));
        foreach (int id in members)
            if (!_leaving.Contains(id)) _leaving.Add(id);
        var (rx, rz) = RallyAt(sim, hall, null);
        issue(new MoveCommand(Player, ids, rx, rz));
        // An army's list can still hold a member killed this tick (a Hard Dwarves match against the Settlers crashed here).
        foreach (int id in members)
            if (u.IndexOf(id) is int i and >= 0 && Hurt(sim, i, HealedPercent) && !_mending.Contains(id)) _mending.Add(id);
    }
}
