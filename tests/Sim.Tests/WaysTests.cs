using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The ways by water (<see cref="BoatSystem.WaysTo(int, int)"/>) are worked out only as far as they are read: every
/// column still reads what a search of the whole water would have given when the ways were made.
/// </summary>
public class WaysTests
{
    private const int Ground = 3;

    // A lake with an island in it (x 40..44, z 20..60) and a pond of its own to the west, at another level.
    private static Simulation Lake()
    {
        var w = TestWorlds.Flat(80, 16, 80, Ground);
        TestWorlds.Box(w, 30, 1, 0, 70, Ground, 79, BlockType.Water);
        TestWorlds.Box(w, 40, 1, 20, 44, Ground, 60, BlockType.Stone);
        TestWorlds.Box(w, 5, 1, 5, 12, Ground - 1, 12, BlockType.Water);
        TestWorlds.Box(w, 5, Ground, 5, 12, Ground, 12, BlockType.Air);
        return TestWorlds.Sim(w);
    }

    [Fact]
    public void ReadAsFarAsNeededTheWaysAreTheSameAsTheWholeSearch()
    {
        var full = Lake().Boats.WaysTo(35, 40)!.All();
        var sim = Lake();
        var ways = sim.Boats.WaysTo(35, 40)!;
        Assert.Equal(0, ways[40 * 80 + 35]);
        Assert.False(ways.Finished, "a read beside the goal searches only round it");
        // Read in an order that jumps about: far, near, dry, the pond, and every column after.
        int[] first = { 79 * 80 + 70, 41 * 80 + 36, 40 * 80 + 20, 8 * 80 + 8, 40 * 80 + 50 };
        foreach (int c in first) Assert.Equal(full[c], ways[c]);
        for (int c = 0; c < full.Length; c++) Assert.Equal(full[c], ways[c]);
        Assert.True(ways.Finished);
    }

    [Fact]
    public void TheWaysGoByTheWaterAsItWasWhenTheyWereMade()
    {
        var before = Lake().Boats.WaysTo(35, 40)!.All();
        var sim = Lake();
        var ways = sim.Boats.WaysTo(35, 40)!;
        Assert.Equal(10, ways[40 * 80 + 36]);
        // A dam across the lake south of the island, before the rest of the ways are read in the same tick.
        for (int x = 30; x <= 70; x++) sim.World.Set(x, Ground, 70, BlockType.Stone);
        Assert.Same(ways, sim.Boats.WaysTo(35, 40));
        for (int c = 0; c < before.Length; c++) Assert.Equal(before[c], ways[c]);
    }

    [Fact]
    public void CountingTheWaterStopsOnceThereIsEnough()
    {
        var sim = Lake();
        var ways = sim.Boats.WaysTo(35, 40)!;
        Assert.True(ways.Reaches(50));
        Assert.False(ways.Finished);
        int all = 0;
        foreach (int d in Lake().Boats.WaysTo(35, 40)!.All()) if (d >= 0) all++;
        Assert.Equal(all, ways.CountUpTo(all + 1));
        Assert.Equal(8 * 8, Lake().Boats.WaysTo(8, 8)!.CountUpTo(1000));
    }
}
