using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Hard clears the way to a far rival (issue #614). On the large map the towns stand more than PressOnFar columns apart
// with the shadowed wilds between them, and the shade stalkers' dens there grow and spread while nobody troubles them:
// by the 30th minute a hundred of them wore down every wave on the way, and the match had no winner. Its hunting parties
// only went for lairs within HuntReach of its town hall, so it never touched them. Now, with the rival town it would
// attack further off than PressOnFar, a lair within WayReach columns of the straight way there (and nearer it than that
// town) is in its hunting parties' reach too, weighed as any other lair; the nearest such lair goes first.
public sealed partial class AiPlayer
{
    /// <summary>A lair this near (columns) the straight way from its town hall to a far rival's town is on its way (see the top of this file).</summary>
    public const int WayReach = 64;

    /// <summary>
    /// Hard: true if the lair at (x, z) is on its way to the rival town hall it would attack, when that is further than
    /// <see cref="PressOnFar"/> from its own at (hx, hz): within <see cref="WayReach"/> of the straight way and short of the town.
    /// </summary>
    private bool OnTheWay(Simulation sim, int hx, int hz, int x, int z)
    {
        if (!Hard || WeakestHall(sim, hx, hz) is not { } foe) return false;
        long dx = foe.X - hx, dz = foe.Z - hz, len2 = dx * dx + dz * dz;
        if (len2 <= (long)PressOnFar * PressOnFar) return false;
        long px = x - hx, pz = z - hz, along = px * dx + pz * dz;
        if (along <= 0 || along >= len2) return false;
        // The distance from the way, squared: |p x d|^2 / |d|^2.
        long cross = px * dz - pz * dx;
        return cross * cross / len2 <= (long)WayReach * WayReach;
    }
}
