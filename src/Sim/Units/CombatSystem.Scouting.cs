using System;
using System.Collections.Generic;
using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// Scouting (issue #320): two standing orders for a scout (a pathfinder or any other soldier) that keep it busy on
/// its own, and leave it out of the army (see <see cref="Scouts"/>).
/// <list type="bullet">
/// <item><b>Explore</b> (<see cref="ExploreCommand"/>): it walks to the nearest ground its player has never seen, a
/// point of a grid <see cref="ExploreGrid"/> columns apart, then on to the next (as soon as it sees the one it heads for,
/// from afar or close), until the whole map has been seen.
/// It keeps away from known danger: it never heads for a point within <see cref="DangerReach"/> columns of an enemy
/// soldier its player sees or of an enemy tower its player has seen, it turns off to another point when danger
/// comes near the one it heads for, and it never stops to fight; an enemy that hits it is danger too. A point it
/// cannot get to (it ends its walk with the point still unseen) is given up for good, for its player.</item>
/// <item><b>Patrol an area</b> (<see cref="PatrolAreaCommand"/>): it walks rounds of the area the player marked,
/// its corners and the middles of its sides (as the town guard walks its rounds, see <see cref="RoundSteps"/>),
/// starting at the point nearest it, fighting what it meets on the way as on a patrol, then going on to the next
/// point. A point it fails to reach <see cref="PatrolMisses"/> times in a row is passed over that round.</item>
/// </list>
/// Any other order ends either.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Exploring scouts head for the points of a grid this many columns apart.</summary>
    public const int ExploreGrid = 8;

    /// <summary>An exploring scout keeps its goal at least this far (columns) from known danger.</summary>
    public const int DangerReach = 12;

    /// <summary>How often (ticks) an exploring scout on its way looks whether danger has come near its goal.</summary>
    public const int ExploreCheckTicks = 8;

    /// <summary>How often (ticks) an exploring scout with only dangerous ground left to see looks again.</summary>
    public const int ExploreWaitTicks = 60;

    /// <summary>An exploring scout runs from an enemy that hit it, or one this close (columns) that is going for it.</summary>
    public const int ChaseReach = 8;

    /// <summary>How far (columns) an exploring scout runs from whoever chases it before it looks again.</summary>
    public const int ScoutFleeDistance = 20;

    // Explore goals each player's scouts gave up on (they could not get there): player << 32 | z << 16 | x, sorted.
    private readonly SortedSet<long> _exploreGivenUp = new();

    /// <summary>
    /// The player's scouts, in id order: their combat units exploring or patrolling an area. The army
    /// (<see cref="ArmyUnits"/>) leaves them out; the HUD's scouts button selects these.
    /// </summary>
    public List<int> Scouts(int player) => Fighters(player, FighterKind.Scout);

    /// <summary>True if unit i is scouting: exploring or patrolling an area.</summary>
    public bool Scouting(int i) => U.Combat[i] is CombatOrder.Explore or CombatOrder.PatrolArea;

    /// <summary>True if the player's scouts gave up on the explore point at column (x, z).</summary>
    public bool GaveUpExploring(int player, int x, int z) => _exploreGivenUp.Contains(GoalKey(player, x, z));

    private static long GoalKey(int player, int x, int z) => ((long)player << 32) | ((long)z << 16) | (uint)x;

    /// <summary>True if the unit can be sent scouting: one of its player's combat units on land (no worker, trader, cart or boat).</summary>
    private bool CanScout(int i)
    {
        var role = _sim.Content.Units[U.Def[i]].Role;
        return role is not (UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler or UnitRole.Boat);
    }

    /// <summary>The units set off exploring (see the class summary).</summary>
    public void Apply(ExploreCommand c)
    {
        var u = U;
        foreach (int i in _sim.OwnedUnits(c))
        {
            if (!CanScout(i)) continue;
            u.ClearJob(i);
            u.ClearCombat(i);
            u.ClearFormation(i);
            Halt(i);
            u.Combat[i] = CombatOrder.Explore;
            u.DestX[i] = u.DestZ[i] = -1; // no goal yet
            u.DestY[i] = 0;
        }
    }

    /// <summary>The units patrol the marked area (see the class summary). An area off the map is ignored.</summary>
    public void Apply(PatrolAreaCommand c)
    {
        int x0 = Math.Max(0, Math.Min(c.X1, c.X2)), x1 = Math.Min(World.SizeX - 1, Math.Max(c.X1, c.X2));
        int z0 = Math.Max(0, Math.Min(c.Z1, c.Z2)), z1 = Math.Min(World.SizeZ - 1, Math.Max(c.Z1, c.Z2));
        if (x0 > x1 || z0 > z1) return;
        var u = U;
        foreach (int i in _sim.OwnedUnits(c))
        {
            if (!CanScout(i)) continue;
            u.ClearJob(i);
            u.ClearCombat(i);
            u.ClearFormation(i);
            Halt(i);
            u.Combat[i] = CombatOrder.PatrolArea;
            (u.PatrolX[i], u.PatrolZ[i], u.AreaX[i], u.AreaZ[i]) = (x0, z0, x1, z1);
            // Its first point is the one nearest it.
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt(), first = 0;
            long best = long.MaxValue;
            for (int k = 0; k < RoundPoints; k++)
            {
                var (px, pz) = AreaPoint(i, k);
                long d = Dist2(x, z, px, pz);
                if (d < best) (best, first) = (d, k);
            }
            u.PatrolState[i] = first + 1;
            GoToAreaPoint(i);
        }
    }

    private static long Dist2(int ax, int az, int bx, int bz) => (long)(ax - bx) * (ax - bx) + (long)(az - bz) * (az - bz);

    // --- Exploring ---------------------------------------------------------------------------------

    /// <summary>
    /// Exploring scout i's tick: on its way, it turns off if danger has come near its goal (or something hit it);
    /// at its goal (or stopped short of it) it heads for the next. It never fights. Ends the order once there is
    /// nothing left to see.
    /// </summary>
    private void Explore(int i)
    {
        var u = U;
        int player = u.Owner[i];
        bool hit = u.HitBy[i] != 0;
        // Chased (hit, or an enemy close by is going for it): it runs straight away from the chaser, and looks
        // again on the way; it explores on once nothing chases it.
        if ((hit || (_sim.Tick + u.Id[i]) % ExploreCheckTicks == 0) && Chaser(i) is var chaser && chaser >= 0)
        {
            Flee(i, chaser);
            return;
        }
        if (u.Order[i] == UnitOrder.Move)
        {
            // On its way: it looks now and then (at once when hit) whether it has seen its goal from afar already,
            // or danger has come near it; if so, it turns off to the next.
            if (!hit && (_sim.Tick + u.Id[i]) % ExploreCheckTicks != 0) return;
            bool seen = u.DestX[i] >= 0 && _sim.Vision.At(player, u.DestX[i], u.DestZ[i]) != Rts.Sim.Sight.Unseen;
            if (!seen && !Dangerous(Dangers(player, i), u.DestX[i], u.DestZ[i])) return;
        }
        else
        {
            // Stopped: if it ended its walk with its goal still unseen, it cannot get there.
            if (u.DestX[i] >= 0 && _sim.Vision.At(player, u.DestX[i], u.DestZ[i]) == Rts.Sim.Sight.Unseen && !hit)
                _exploreGivenUp.Add(GoalKey(player, u.DestX[i], u.DestZ[i]));
            else if (u.DestX[i] < 0 && u.DestY[i] > 0 && --u.DestY[i] > 0) return; // waiting to look again
        }
        u.Target[i] = u.TargetBuilding[i] = 0;
        if (!NextExploreGoal(i, out int gx, out int gz, out bool anyLeft))
        {
            if (!anyLeft)
            {
                // Seen it all: it stands, back in the army.
                Halt(i);
                u.ClearCombat(i);
                return;
            }
            // Only dangerous ground is left to see: it stands back and looks again later.
            Halt(i);
            u.DestX[i] = u.DestZ[i] = -1;
            u.DestY[i] = ExploreWaitTicks;
            return;
        }
        var (sx, sz, sy) = _sim.StandingGoal(gx, gz, -1);
        _sim.SendUnit(i, sx, sz, sy);
        (u.DestX[i], u.DestZ[i], u.DestY[i]) = (gx, gz, 0);
    }

    /// <summary>
    /// The enemy scout i runs from (an index), or -1: the one that just hit it, else the nearest enemy that can fight,
    /// within <see cref="ChaseReach"/> columns and in its player's sight, that is going for it.
    /// </summary>
    private int Chaser(int i)
    {
        var u = U;
        if (u.HitBy[i] != 0 && u.IndexOf(u.HitBy[i]) is var by && by >= 0) return by;
        int player = u.Owner[i], x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt(), best = -1;
        long bestD = (long)ChaseReach * ChaseReach + 1;
        for (int j = 0; j < u.Count; j++)
        {
            if (u.Target[j] != u.Id[i] || u.Owner[j] == player || u.Subdued[j] || !Hostile(player, u.Owner[j])) continue;
            if (!_sim.Content.Units[u.Def[j]].CanAttack || !_sim.Vision.SeesUnit(player, j)) continue;
            long d = Dist2(x, z, u.X[j].FloorToInt(), u.Z[j].FloorToInt());
            if (d < bestD) (bestD, best) = (d, j);
        }
        return best;
    }

    /// <summary>Scout i runs <see cref="ScoutFleeDistance"/> columns straight away from the chaser (index), as far as the map goes.</summary>
    private void Flee(int i, int chaser)
    {
        var u = U;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        int dx = x - u.X[chaser].FloorToInt(), dz = z - u.Z[chaser].FloorToInt();
        if (dx == 0 && dz == 0) dx = x < World.SizeX / 2 ? -1 : 1; // on top of it: away from the middle of the map
        int far = Math.Max(Math.Abs(dx), Math.Abs(dz));
        int gx = Math.Clamp(x + dx * ScoutFleeDistance / far, 0, World.SizeX - 1);
        int gz = Math.Clamp(z + dz * ScoutFleeDistance / far, 0, World.SizeZ - 1);
        u.Target[i] = u.TargetBuilding[i] = 0;
        var (sx, sz, sy) = _sim.StandingGoal(gx, gz, -1);
        _sim.SendUnit(i, sx, sz, sy);
        (u.DestX[i], u.DestZ[i], u.DestY[i]) = (-1, -1, 0); // no explore goal while it runs
    }

    /// <summary>
    /// The nearest point of the explore grid that scout i's player has never seen, has not given up on, and that
    /// lies clear of known danger. False if there is none; <paramref name="anyLeft"/> then says whether any unseen
    /// point is left at all (danger aside).
    /// </summary>
    private bool NextExploreGoal(int i, out int gx, out int gz, out bool anyLeft)
    {
        var u = U;
        int player = u.Owner[i];
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        var danger = Dangers(player, i);
        long best = long.MaxValue;
        gx = gz = -1;
        anyLeft = false;
        for (int pz = ExploreGrid / 2; pz < World.SizeZ; pz += ExploreGrid)
        for (int px = ExploreGrid / 2; px < World.SizeX; px += ExploreGrid)
        {
            if (_sim.Vision.At(player, px, pz) != Rts.Sim.Sight.Unseen || _exploreGivenUp.Contains(GoalKey(player, px, pz))) continue;
            anyLeft = true;
            long d = Dist2(x, z, px, pz);
            if (d >= best || Dangerous(danger, px, pz)) continue;
            (best, gx, gz) = (d, px, pz);
        }
        return gx >= 0;
    }

    /// <summary>
    /// Known danger to the player's scout i, as columns: enemy soldiers the player sees (and the one that just hit
    /// it, seen or not), enemy towers standing on ground the player has seen, and the dens of lairs of fighting
    /// monsters the player has found and not cleared.
    /// </summary>
    private List<(int X, int Z)> Dangers(int player, int i)
    {
        var u = U;
        var list = new List<(int X, int Z)>();
        if (u.HitBy[i] != 0 && u.IndexOf(u.HitBy[i]) is var by && by >= 0)
            list.Add((u.X[by].FloorToInt(), u.Z[by].FloorToInt()));
        for (int j = 0; j < u.Count; j++)
        {
            if (u.Owner[j] == player || u.Subdued[j] || !Hostile(player, u.Owner[j])) continue;
            if (!_sim.Content.Units[u.Def[j]].CanAttack || !_sim.Vision.SeesUnit(player, j)) continue;
            list.Add((u.X[j].FloorToInt(), u.Z[j].FloorToInt()));
        }
        foreach (var b in Buildings.All)
        {
            if (!b.Def.IsTower || b.Planned || !Hostile(player, b.Owner)) continue;
            int bx = b.X + b.Def.SizeX / 2, bz = b.Z + b.Def.SizeZ / 2;
            if (_sim.Vision.At(player, bx, bz) == Rts.Sim.Sight.Unseen || _sim.Vision.HiddenFrom(player, b)) continue;
            list.Add((bx, bz));
        }
        foreach (var l in _sim.Monsters.Lairs)
            if (!l.Cleared && !l.Used && l.Monster.CanAttack && l.Monster.Lair is not { Vault: true } && _sim.Vision.At(player, l.X, l.Z) != Rts.Sim.Sight.Unseen)
                list.Add((l.X, l.Z));
        return list;
    }

    private static bool Dangerous(List<(int X, int Z)> danger, int x, int z)
    {
        foreach (var (dx, dz) in danger)
            if (Dist2(dx, dz, x, z) <= (long)DangerReach * DangerReach) return true;
        return false;
    }

    // --- Patrolling an area ------------------------------------------------------------------------

    /// <summary>
    /// Point k of the rounds of scout i's area: its corners and the middles of its sides, clockwise seen from
    /// above (as <see cref="RoundSteps"/>).
    /// </summary>
    private (int X, int Z) AreaPoint(int i, int k)
    {
        var u = U;
        var (sx, sz) = RoundSteps[k];
        int x = sx < 0 ? u.PatrolX[i] : sx > 0 ? u.AreaX[i] : (u.PatrolX[i] + u.AreaX[i]) / 2;
        int z = sz < 0 ? u.PatrolZ[i] : sz > 0 ? u.AreaZ[i] : (u.PatrolZ[i] + u.AreaZ[i]) / 2;
        return (x, z);
    }

    /// <summary>Scout i walks to the point of its area's rounds it is on (<see cref="UnitStore.PatrolState"/>'s low byte, plus one).</summary>
    private void GoToAreaPoint(int i)
    {
        var u = U;
        var (px, pz) = AreaPoint(i, (u.PatrolState[i] & 0xFF) - 1);
        var (gx, gz, gy) = _sim.StandingGoal(px, pz, -1);
        _sim.SendUnit(i, gx, gz, gy);
        (u.DestX[i], u.DestZ[i], u.DestY[i]) = (gx, gz, gy);
    }

    /// <summary>
    /// Scout i patrolling an area, with nothing to fight and nowhere to walk: at the point it was heading for (or
    /// after <see cref="PatrolMisses"/> walks in a row that ended short of it), on to the next; else back to it.
    /// Misses are kept in <see cref="UnitStore.PatrolState"/> above its low byte.
    /// </summary>
    private void PatrolArea(int i)
    {
        var u = U;
        int state = u.PatrolState[i], point = (state & 0xFF) - 1, misses = state >> 8;
        Fix64 dx = u.X[i] - (Fix64.FromInt(u.DestX[i]) + Fix64.Half), dz = u.Z[i] - (Fix64.FromInt(u.DestZ[i]) + Fix64.Half);
        Fix64 near = u.ArriveRadius[i] + Fix64.FromInt(PatrolSlack);
        if (dx * dx + dz * dz <= near * near || misses + 1 >= PatrolMisses)
            (point, misses) = ((point + 1) % RoundPoints, 0);
        else
            misses++;
        u.PatrolState[i] = (point + 1) | (misses << 8);
        GoToAreaPoint(i);
    }

    private void HashScouting(Action<long> mix)
    {
        mix(_exploreGivenUp.Count);
        foreach (long k in _exploreGivenUp) mix(k);
    }
}
