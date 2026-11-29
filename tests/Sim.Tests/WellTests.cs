using System;
using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Wells (see <see cref="FireSystem"/>, <see cref="BuildingDef.Douse"/>): a finished well's bucket chain puts out the
/// fires within its reach, whoever lit them, so a grove beside a well burns far less than one without, and the wooden
/// buildings by it are scorched less. A well out of reach, or not yet built, does nothing.
/// </summary>
public class WellTests
{
    private const int Ground = 3;
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat() => TestWorlds.Sim(TestWorlds.Flat(64, 20, 64, Ground));

    private static int Trees(Simulation sim)
    {
        int n = 0;
        for (int z = 0; z < 64; z++)
        for (int x = 0; x < 64; x++)
            if (Enumerable.Range(Ground + 1, 4).Any(y => BlockInfo.IsTrunk(sim.World.Get(x, y, z)))) n++;
        return n;
    }

    /// <summary>A grove of six trees along z = 20, their crowns touching, set alight at its west end; burned out.</summary>
    private static void BurnGrove(Simulation sim)
    {
        for (int k = 0; k < 6; k++) TestWorlds.Tree(sim.World, 10 + 4 * k, 20, 5);
        Assert.True(sim.Fire.Ignite(10, Ground + 2, 20, 0));
        for (int t = 0; t < 200 * Tps && sim.Fire.Count > 0; t++) sim.Step();
        Assert.Equal(0, sim.Fire.Count);
    }

    [Fact]
    public void TheWellIsInTheData()
    {
        var def = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, Ground)).Content.Building("well");
        Assert.Equal(BuildingKind.Light, def.Kind);
        Assert.Equal(10, def.Douse);
        Assert.Equal(0, def.Light); // a well gives no light
        Assert.Empty(def.Requires); // no tech: every faction digs one
    }

    [Fact]
    public void AWellPutsOutTheFiresInItsReach()
    {
        var bare = Flat();
        BurnGrove(bare);
        Assert.Equal(0, Trees(bare)); // without a well the whole grove burns
        Assert.Equal(0, bare.Fire.WellDoused);

        var sim = Flat();
        var well = sim.Economy.PlaceFinished(1, sim.Content.Building("well"), 18, 24)!; // another player's: it still helps
        Assert.NotNull(well);
        Assert.Same(well, sim.Fire.WellFor(10, 20));
        Assert.Null(sim.Fire.WellFor(40, 20));
        BurnGrove(sim);
        Assert.True(sim.Fire.WellDoused > 0, "the bucket chain put fires out");
        Assert.True(Trees(sim) >= 3, $"most of the grove still stands by the well: {Trees(sim)} trees");
    }

    [Fact]
    public void AWellOutOfReachOrNotFinishedDoesNothing()
    {
        var far = Flat();
        Assert.NotNull(far.Economy.PlaceFinished(0, far.Content.Building("well"), 50, 50));
        BurnGrove(far);
        Assert.Equal(0, Trees(far));
        Assert.Equal(0, far.Fire.WellDoused);

        var planned = Flat();
        planned.Schedule(0, new PlanCommand(0, "well", 18, 24));
        planned.Step();
        Assert.Contains(planned.Buildings.All, b => b.Def.Douse > 0 && b.State == BuildingState.Planned);
        Assert.Null(planned.Fire.WellFor(18, 20));
        BurnGrove(planned);
        Assert.Equal(0, planned.Fire.WellDoused);
    }

    [Fact]
    public void AWoodenHouseByAWellIsScorchedLess()
    {
        int Scorched(bool well)
        {
            var sim = Flat();
            var house = sim.Economy.PlaceFinished(1, sim.Content.Building("house"), 22, 18)!;
            if (well) Assert.NotNull(sim.Economy.PlaceFinished(1, sim.Content.Building("well"), 26, 23));
            TestWorlds.Tree(sim.World, 20, 20, 5); // right against the house
            int health = house.Health;
            for (int y = Ground + 1; y <= Ground + 7; y++)
            for (int dz = -2; dz <= 2; dz++)
            for (int dx = -2; dx <= 2; dx++)
                sim.Fire.Ignite(20 + dx, y, 20 + dz, 0);
            sim.Run(12 * Tps);
            return health - house.Health;
        }
        int without = Scorched(false), with = Scorched(true);
        Assert.True(without > 0);
        Assert.True(with < without, $"by a well the house took {with}, without {without}");
    }

    [Fact]
    public void WhatAWellPutsOutStaysTooWetToCatchForAWhile()
    {
        var sim = Flat();
        Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("well"), 18, 24));
        TestWorlds.Tree(sim.World, 20, 20, 5);
        var trunk = (X: 20, Y: Ground + 2, Z: 20);
        Assert.True(sim.Fire.Ignite(trunk.X, trunk.Y, trunk.Z, 0));
        for (int t = 0; t < 12 * Tps && sim.Fire.Burning(trunk.X, trunk.Y, trunk.Z); t++) sim.Step();
        Assert.False(sim.Fire.Burning(trunk.X, trunk.Y, trunk.Z));
        Assert.True(BlockInfo.IsTrunk(sim.World.Get(trunk.X, trunk.Y, trunk.Z)), "put out before it burned through");
        Assert.True(sim.Fire.Soaked(trunk.X, trunk.Y, trunk.Z));
        Assert.False(sim.Fire.Ignite(trunk.X, trunk.Y, trunk.Z, 0)); // too wet
        sim.Run((FireSystem.SoakSeconds + 1) * Tps);
        Assert.False(sim.Fire.Soaked(trunk.X, trunk.Y, trunk.Z));
        Assert.True(sim.Fire.Ignite(trunk.X, trunk.Y, trunk.Z, 0)); // dry again
    }
}
