using System;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>
/// Soldiers and falling towers. A tower that goes over (see <see cref="PhysicsSystem.BringDown"/>) takes a second or
/// two to come down, slowly at first: once they have seen it go (<see cref="ReactTicks"/>), units of any player
/// standing where it will land that are free to (as for a boss's ring, see <see cref="FreeToDodge"/>) step out
/// sideways, to the nearer edge of the strip it lands on and a little past. Those fighting, holding their ground,
/// routing, working a machine or sent somewhere stay, and are crushed.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Units that stepped out from under a falling tower so far (for the screenshot checks; not part of the state).</summary>
    public long TowerDodges { get; private set; }

    /// <summary>The piece is going over: free units where it will land step out sideways (see the class remarks).</summary>
    internal void ClearTheWay(TopplingSection t)
    {
        long tick = _sim.Tick, seen = tick - t.Started;
        if (seen < ReactTicks || (seen - ReactTicks) % 4 != 0) return;
        var u = U;
        bool alongX = t.DirX != 0;
        // The strip's middle line, across the way it falls, and half its width.
        Fix64 mid = Fix64.FromInt((alongX ? t.LandZ0 + t.LandZ1 : t.LandX0 + t.LandX1) + 1) / 2;
        Fix64 half = Fix64.FromInt((alongX ? t.LandZ1 - t.LandZ0 : t.LandX1 - t.LandX0) + 1) / 2;
        int left = (int)Math.Min(int.MaxValue, t.Started + t.Ticks - tick);
        for (int j = 0; j < u.Count; j++)
        {
            if (u.Hp[j] <= 0 || u.Aboard[j] != 0) continue;
            int x = u.X[j].FloorToInt(), z = u.Z[j].FloorToInt();
            if (x < t.LandX0 || x > t.LandX1 || z < t.LandZ0 || z > t.LandZ1 || Math.Abs(u.Y[j] - t.LandY) > 3) continue;
            if (!FreeToDodge(j)) continue;
            Fix64 across = (alongX ? u.Z[j] : u.X[j]) - mid;
            Fix64 side = across > Fix64.Zero || (across == Fix64.Zero && (u.Id[j] & 1) == 0) ? Fix64.One : -Fix64.One;
            Fix64 cx = alongX ? u.X[j] : mid, cz = alongX ? mid : u.Z[j];
            Fix64 nx = alongX ? Fix64.Zero : side, nz = alongX ? side : Fix64.Zero;
            if (!StepOut(j, cx, cz, nx, nz, half + DodgeMargin)) continue;
            u.Kite[j] = left + 2;
            TowerDodges++;
        }
    }
}
