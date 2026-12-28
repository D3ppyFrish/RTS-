using System.Collections.Generic;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>
/// Taking the high ground (see "Armies" in docs/rules.md): an army sent to hold a place, or to wait at a post (defend the
/// towns, guard the caravans, clear the lairs, take the ancient sites), stands on the best ground near the spot it was
/// given rather than on the spot itself. Within <see cref="GroundRadius"/> columns of the spot, over ground its soldiers
/// can walk from the spot without leaving that square, it looks for natural ground at least
/// <see cref="CombatSystem.HighGround"/> levels above the spot, dry, safe and with room round it to stand
/// (<see cref="GroundRoom"/> of its eight neighbours walkable): its archers then shoot further and harder, and the enemy
/// has to climb to reach it. The highest such ground wins, then the nearest. With none, it stands on the spot.
/// Worked out once when the goal is set, from the ground as it is then.
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>How far (columns, each way) from its spot an army looks for high ground to stand on.</summary>
    public const int GroundRadius = 8;

    /// <summary>How many of its eight neighbours a column of high ground needs walkable for an army to stand on it.</summary>
    public const int GroundRoom = 6;

    /// <summary>True if an army with this goal waits on ground of its own between fights (see the class notes).</summary>
    public static bool Holds(ArmyGoal goal) =>
        goal is ArmyGoal.Hold or ArmyGoal.DefendTowns or ArmyGoal.GuardCaravans or ArmyGoal.ClearLairs or ArmyGoal.TakeSites or ArmyGoal.HuntBounties;

    private readonly HashSet<int> _groundSeen = new();
    private readonly Queue<int> _groundOpen = new();

    /// <summary>The column an army holding column (x, z) stands on: the best high ground near it, or (x, z) (see the class notes).</summary>
    internal (int X, int Z) GoodGround(int x, int z)
    {
        var g = _sim.Walkable;
        int start = g.NearestNode(x, z, -1);
        if (start < 0) return (x, z);
        int floor = g.Level(start) + CombatSystem.HighGround;
        _groundSeen.Clear();
        _groundOpen.Clear();
        _groundSeen.Add(start);
        _groundOpen.Enqueue(start);
        int best = -1, bestLevel = int.MinValue;
        long bestD = long.MaxValue;
        while (_groundOpen.Count > 0)
        {
            int n = _groundOpen.Dequeue();
            int room = 0;
            for (int d = 0; d < 8; d++)
            {
                int m = g.Step(n, d);
                if (m < 0) continue;
                room++;
                int mx = g.ColumnX(m), mz = g.ColumnZ(m);
                if (System.Math.Abs(mx - x) > GroundRadius || System.Math.Abs(mz - z) > GroundRadius) continue;
                if (_groundSeen.Add(m)) _groundOpen.Enqueue(m);
            }
            int level = g.Level(n);
            if (level < floor || level < bestLevel || room < GroundRoom || !Natural(n)) continue;
            int cx = g.ColumnX(n), cz = g.ColumnZ(n);
            long dist = Dist2(cx, cz, x, z);
            if (level == bestLevel && (dist > bestD || dist == bestD && n > best)) continue;
            best = n;
            bestLevel = level;
            bestD = dist;
        }
        return best < 0 ? (x, z) : (g.ColumnX(best), g.ColumnZ(best));
    }

    /// <summary>True if walk node n is good natural ground to stand on: dry, safe, out of a gate, on the land itself (no roof or tree).</summary>
    private bool Natural(int n)
    {
        var g = _sim.Walkable;
        if (g.IsWet(n) || g.IsHazard(n) || g.InGateAt(n)) return false;
        int x = g.ColumnX(n), z = g.ColumnZ(n), y = g.Level(n);
        if (y <= 0 || _sim.Buildings.At(x, y - 1, z) != null) return false;
        var below = _sim.World.Get(x, y - 1, z);
        return FineTerrain.IsTerrain(below) && !BlockInfo.IsTrunk(below) && !BlockInfo.IsLeaves(below);
    }
}
