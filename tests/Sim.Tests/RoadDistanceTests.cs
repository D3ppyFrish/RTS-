using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The path searches' distances to the nearest road (see <see cref="Units.PathService.RoadDistance"/>) are spread out
/// from the roads laid since the last tick, not worked out over the whole map again: the same distances either way.
/// </summary>
public class RoadDistanceTests
{
    private const int Feet = 4;

    private static void Lay(VoxelWorld w, int x0, int z0, int dx, int dz, int n)
    {
        for (int k = 0; k < n; k++) w.Set(x0 + k * dx, Feet - 1, z0 + k * dz, BlockType.Road);
    }

    private static void Same(Simulation a, Simulation b)
    {
        var w = a.World;
        for (int z = 0; z < w.SizeZ; z++)
        for (int x = 0; x < w.SizeX; x++)
            Assert.True(a.Paths.RoadDistance(x, z) == b.Paths.RoadDistance(x, z),
                $"column {x},{z}: {a.Paths.RoadDistance(x, z)} laid a bit at a time, {b.Paths.RoadDistance(x, z)} all at once");
    }

    [Fact]
    public void RoadsLaidOneAfterAnotherGiveTheSameDistancesAsAllAtOnce()
    {
        var bit = TestWorlds.Sim(TestWorlds.Flat(96, 16, 80));
        bit.Step();
        Lay(bit.World, 10, 10, 1, 0, 30);
        bit.Step();
        Lay(bit.World, 50, 5, 1, 1, 40);
        Lay(bit.World, 80, 70, -1, 0, 5);
        bit.Step();
        Lay(bit.World, 20, 60, 0, -1, 12);
        bit.Step();

        var whole = TestWorlds.Flat(96, 16, 80);
        Lay(whole, 10, 10, 1, 0, 30);
        Lay(whole, 50, 5, 1, 1, 40);
        Lay(whole, 80, 70, -1, 0, 5);
        Lay(whole, 20, 60, 0, -1, 12);
        var all = TestWorlds.Sim(whole);
        all.Step();
        Same(bit, all);
        Assert.Equal(0, bit.Paths.RoadDistance(30, 10));
        Assert.Equal(10, bit.Paths.RoadDistance(30, 11));

        // A road taken up: worked out over the whole map again.
        for (int k = 0; k < 30; k++) bit.World.Set(10 + k, Feet - 1, 10, BlockType.Stone);
        bit.Step();
        for (int k = 0; k < 30; k++) all.World.Set(10 + k, Feet - 1, 10, BlockType.Stone);
        all.Step();
        Same(bit, all);
        Assert.True(bit.Paths.RoadDistance(20, 10) > 0);

        // Some of a road taken up and another laid in the same tick.
        foreach (var sim in new[] { bit, all })
        {
            for (int k = 10; k < 25; k++) sim.World.Set(50 + k, Feet - 1, 5 + k, BlockType.Grass);
            Lay(sim.World, 5, 40, 1, 0, 60);
            sim.Step();
        }
        Same(bit, all);
    }
}
