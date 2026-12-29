using Rts.Sim.Units;

namespace Rts.Sim.Automation;

/// <summary>
/// Keeping clear of dens (found playtesting issue #702). Every start has a wild lair 20 to 40 columns out, and its pack
/// goes after whoever comes within its guard of the den. Once the woods by the town were cut, automatic workers were
/// sent to trees beyond the den and walked past it one after another: on two of two seeds a governed town lost a
/// worker every 20 to 30 seconds, as fast as its hall trained them, and stopped growing.
///
/// So an automatic worker is not sent to gather a block whose way there passes a den the player knows of: one within
/// the lair's guard (its <see cref="LairDef.Guard"/>) and <see cref="DenMargin"/> more of the straight line from
/// the worker to the block, or of the block. Only dens of lairs not yet cleared count, whose pack is still out and
/// that the player has seen (fog of war), and none once the player's workers are spared by the monsters (Beast lore).
/// Herds of deer are not lairs and are not shunned. A straight line is a guess at the way a worker walks; it misses a
/// den the path bends round, and shuns one it would bend away from. The numbers are first guesses for playtesting.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>Columns beyond a lair's guard that its den is kept clear by.</summary>
    public const int DenMargin = 3;

    /// <summary>True if the straight way from (x0, z0) to (x1, z1) passes a den the player's automatic workers keep clear of (see above).</summary>
    private bool PastDen(int p, int x0, int z0, int x1, int z1) => DenOnWay(p, x0, z0, x1, z1) != null;

    /// <summary>The first den (in lair order) the straight way from (x0, z0) to (x1, z1) passes that the player's automatic workers keep clear of, or null.</summary>
    private Lair? DenOnWay(int p, int x0, int z0, int x1, int z1)
    {
        if (Economy.SparesWorkers(p)) return null;
        foreach (var lair in _sim.Monsters.Lairs)
        {
            if (lair.Cleared || lair.Pack.Count == 0 || lair.Monster.Lair is not { } def) continue;
            long r = def.Guard + DenMargin;
            if (SegmentDistance2(x0, z0, x1, z1, lair.X, lair.Z) > r * r) continue;
            if (_sim.Vision.At(p, lair.X, lair.Z) == Sight.Unseen) continue;
            return lair;
        }
        return null;
    }

    /// <summary>Squared distance (columns) from (px, pz) to the nearest point of the line from (x0, z0) to (x1, z1), in whole columns.</summary>
    private static long SegmentDistance2(int x0, int z0, int x1, int z1, int px, int pz)
    {
        long dx = x1 - x0, dz = z1 - z0, len2 = dx * dx + dz * dz;
        long ax = px - x0, az = pz - z0;
        if (len2 == 0) return ax * ax + az * az;
        long t = ax * dx + az * dz; // the projection, times len2
        if (t <= 0) return ax * ax + az * az;
        if (t >= len2)
        {
            long bx = px - x1, bz = pz - z1;
            return bx * bx + bz * bz;
        }
        // |a|^2 - t^2 / len2, rounded down: the perpendicular distance squared.
        long cross = ax * dz - az * dx;
        return cross * cross / len2;
    }
}
