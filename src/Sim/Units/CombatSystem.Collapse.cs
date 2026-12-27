using System;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>
/// Soldiers and falling towers. A tower that goes over (see <see cref="PhysicsSystem.BringDown"/>) takes a second or
/// two to come down, slowly at first, in a lane (see <see cref="TopplingSection.LaneX0"/>): once they have seen it go
/// (<see cref="ReactTicks"/>), units of any player standing in the lane that are free to (as for a boss's ring, see
/// <see cref="FreeToDodge"/>) step out of it sideways, to the first column past its nearer side. Its pieces never
/// leave the lane, so those who got out are safe. Those fighting, holding their ground, routing, working a machine
/// or sent somewhere stay, and are crushed; so is whoever is too slow.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Units that stepped out from under a falling tower so far (for the screenshot checks; not part of the state).</summary>
    public long TowerDodges { get; private set; }

    /// <summary>The piece is going over: free units in its lane step out sideways (see the class remarks).</summary>
    internal void ClearTheWay(TopplingSection t)
    {
        long tick = _sim.Tick, seen = tick - t.Started;
        if (seen < ReactTicks || (seen - ReactTicks) % 4 != 0) return;
        var u = U;
        bool alongX = t.DirX != 0;
        // The lane's middle line, across the way the tower falls.
        Fix64 mid = Fix64.FromInt((alongX ? t.LaneZ0 + t.LaneZ1 : t.LaneX0 + t.LaneX1) + 1) / 2;
        int left = (int)Math.Min(int.MaxValue, t.Started + t.Ticks - tick);
        for (int j = 0; j < u.Count; j++)
        {
            if (u.Hp[j] <= 0 || u.Aboard[j] != 0) continue;
            int x = u.X[j].FloorToInt(), z = u.Z[j].FloorToInt();
            if (x < t.LaneX0 || x > t.LaneX1 || z < t.LaneZ0 || z > t.LaneZ1 || Math.Abs(u.Y[j] - t.LandY) > 3) continue;
            if (!FreeToDodge(j)) continue;
            Fix64 across = (alongX ? u.Z[j] : u.X[j]) - mid;
            bool high = across > Fix64.Zero || (across == Fix64.Zero && (u.Id[j] & 1) == 0);
            if (!StepOutOfLane(j, t, high) && !StepOutOfLane(j, t, !high)) continue;
            u.Kite[j] = left + 2;
            u.Dived[j] = tick; // dives clear (CombatSystem.Dodge.cs)
            Dives++;
            TowerDodges++;
        }
    }

    /// <summary>
    /// Sends unit j to the first column past the lane's side (the one with the higher z or x if <paramref name="high"/>),
    /// straight out from where it stands, or a column or two along the lane either way if it cannot stand there.
    /// False if there is nowhere there to stand out of the lane.
    /// </summary>
    private bool StepOutOfLane(int j, TopplingSection t, bool high)
    {
        var u = U;
        bool alongX = t.DirX != 0;
        int x = u.X[j].FloorToInt(), z = u.Z[j].FloorToInt();
        int past = alongX ? (high ? t.LaneZ1 + 1 : t.LaneZ0 - 1) : (high ? t.LaneX1 + 1 : t.LaneX0 - 1);
        Span<int> along = stackalloc int[] { 0, 1, -1, 2, -2 };
        foreach (int a in along)
        {
            int gx = alongX ? x + a : past, gz = alongX ? past : z + a;
            if (gx < 0 || gz < 0 || gx >= _sim.World.SizeX || gz >= _sim.World.SizeZ) continue;
            var (sx, sz, sy) = _sim.StandingGoal(gx, gz, u.Y[j]);
            if (Math.Abs(sy - u.Y[j]) > 2 || Math.Abs(sx - gx) > 1 || Math.Abs(sz - gz) > 1) continue;
            if (sx >= t.LaneX0 && sx <= t.LaneX1 && sz >= t.LaneZ0 && sz <= t.LaneZ1) continue; // still in its way
            _sim.SendUnit(j, sx, sz, sy);
            return true;
        }
        return false;
    }
}
