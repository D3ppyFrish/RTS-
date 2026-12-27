using System;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>A smarter governor (issue #51): a storehouse put up by work its town's workers do far from storage.</summary>
public class GovernorCampTests
{
    private const int Ground = 3;

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    /// <summary>
    /// Player 0's hall with its middle near (63, 63) on a flat map, a stone ridge <paramref name="ridgeDx"/> columns
    /// east of it, and <paramref name="cutters"/> workers sent to cut it.
    /// </summary>
    private static (Simulation Sim, Building Hall, int Cx, int Cz, int RidgeX) Town(int ridgeDx, int cutters, GovernorMode mode = GovernorMode.On, bool builder = false)
    {
        var w = TestWorlds.Flat(128, 16, 128, Ground);
        int ridgeX = 63 + ridgeDx;
        TestWorlds.Box(w, ridgeX, Ground, 50, ridgeX + 8, Ground + 2, 70, BlockType.Stone); // a stone ridge, dug for a long while
        var sim = TestWorlds.Sim(w);
        var hall = Place(sim, 0, "town_hall", 60, 60);
        hall.Stock[(int)Good.Wood] = 1000;
        hall.Stock[(int)Good.Food] = 5000;
        hall.Stock[(int)Good.Stone] = 500;
        int cx = hall.X + hall.Def.SizeX / 2, cz = hall.Z + hall.Def.SizeZ / 2;
        Place(sim, 0, "house", cx - 20, cz - 20); // room to spare, so no house is wanted first
        Place(sim, 0, "house", cx - 14, cz - 20);
        Place(sim, 0, "farm", cx - 20, cz + 10);
        var ids = new int[cutters];
        for (int k = 0; k < cutters; k++) ids[k] = sim.SpawnUnit(0, "worker", cx - 4 + k, cz + 6);
        sim.Schedule(0, new GatherCommand(0, ids, ridgeX, Ground + 2, 58));
        if (builder) sim.SpawnUnit(0, "worker", cx + 4, cz + 6); // idle: the governor makes it automatic, and it builds
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Army, mode));
        return (sim, hall, cx, cz, ridgeX);
    }

    private static Building[] Storehouses(Simulation sim) =>
        sim.Buildings.All.Where(b => b.Owner == 0 && b.Def.Kind == BuildingKind.Storehouse && !b.Planned).ToArray();

    [Fact]
    public void AStorehouseGoesUpByWorkFarFromStorage()
    {
        var (sim, _, cx, cz, ridgeX) = Town(32, 4, builder: true);
        sim.Run(10 * Simulation.TicksPerSecond);
        var store = Assert.Single(Storehouses(sim));
        int sx = store.X + store.Def.SizeX / 2;
        Assert.True(Math.Abs(sx - ridgeX) <= AutomationSystem.CampSlack + 3, $"the storehouse at {sx} stands by the ridge at {ridgeX}");
        // One site is enough: none more while it goes up (its goods carried out to it), and once it stands the work is no longer far.
        sim.Run(240 * Simulation.TicksPerSecond);
        Assert.Single(Storehouses(sim));
        Assert.True(Storehouses(sim)[0].Active, "built");
        Assert.Null(sim.Automation.FarWork(0, cx, cz));
    }

    [Fact]
    public void WorkNearTheHallOrTooFewWorkersBuildNoStorehouse()
    {
        var (near, _, _, _, _) = Town(10, 4);
        near.Run(20 * Simulation.TicksPerSecond);
        Assert.Empty(Storehouses(near));

        var (few, _, _, _, _) = Town(32, AutomationSystem.CampWorkers - 1);
        few.Run(20 * Simulation.TicksPerSecond);
        Assert.Empty(Storehouses(few));
    }

    [Fact]
    public void InZonesModeTheStorehouseGoesOnlyInAnIndustryZone()
    {
        var (bare, _, _, _, _) = Town(32, 4, GovernorMode.Zones);
        bare.Run(10 * Simulation.TicksPerSecond);
        Assert.Empty(Storehouses(bare)); // no industry zone

        var (sim, _, _, _, ridgeX) = Town(32, 4, GovernorMode.Zones);
        sim.Schedule(0, new ZoneCommand(0, ZoneKind.Industry, ridgeX - 10, 52, ridgeX - 1, 64));
        sim.Run(10 * Simulation.TicksPerSecond);
        var store = Assert.Single(Storehouses(sim));
        Assert.True(store.X >= ridgeX - 10 && store.MaxX <= ridgeX - 1 && store.Z >= 52 && store.MaxZ <= 64, "inside the zone");
    }
}
