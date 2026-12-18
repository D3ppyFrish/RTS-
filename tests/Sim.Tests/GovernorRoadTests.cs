using System;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// A governor lays roads: from its hall to the town's storehouses and on to its quarries, mines and smelters, then a
/// link road to the nearest other town hall, out of spare stone, once the player has the Roads tech.
/// </summary>
public class GovernorRoadTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3;

    private static Building Place(Simulation sim, string def, int x, int z) =>
        sim.Economy.PlaceFinished(0, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit at {x},{z}");

    /// <summary>
    /// Player 0's town on a flat map: a hall with its corner at (40, 60), a storehouse 24 columns east, and held workers
    /// (they gather nothing, so the stock stays as set). No wood, so nothing else is built or upgraded. No governor yet.
    /// </summary>
    private static (Simulation Sim, Building Hall, Building Store) Town(bool roads = true, int stone = 1000, int workers = AutomationSystem.RoadWorkers, int size = 256)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 32, 128, Ground));
        var hall = Place(sim, "town_hall", 40, 60);
        hall.Stock[(int)Good.Food] = 5000;
        hall.Stock[(int)Good.Stone] = stone;
        var store = Place(sim, "storehouse", 70, 62);
        var ids = new int[workers];
        for (int k = 0; k < workers; k++) ids[k] = sim.SpawnUnit(0, "worker", 30 + k % 10, 80 + k / 10);
        sim.Schedule(0, new StopCommand(0, ids));
        if (roads) sim.Economy.Grant(0, sim.Content.Tech("roads"));
        return (sim, hall, store);
    }

    private static void Govern(Simulation sim, Building hall, GovernorMode mode = GovernorMode.On) =>
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth, mode));

    /// <summary>Road blocks on top along the road from (x1, z1) to (x2, z2).</summary>
    private static int RoadOn(Simulation sim, (int X1, int Z1, int X2, int Z2) r)
    {
        int n = 0;
        foreach (var (x, z) in EconomySystem.RoadLine(r.X1, r.Z1, r.X2, r.Z2))
            if (sim.World.Get(x, Ground, z) == BlockType.Road) n++;
        return n;
    }

    private static int AllRoad(Simulation sim)
    {
        int n = 0;
        for (int x = 0; x < sim.World.SizeX; x++)
            for (int z = 0; z < sim.World.SizeZ; z++)
                if (sim.World.Get(x, Ground, z) == BlockType.Road) n++;
        return n;
    }

    [Fact]
    public void AGovernorPavesTheWayToItsStorehouseOutOfSpareStone()
    {
        var (sim, hall, store) = Town();
        Govern(sim, hall);
        sim.Run(45 * Tps);
        var way = AutomationSystem.RoadBetween(hall, store);
        int laid = RoadOn(sim, way);
        Assert.True(laid >= AutomationSystem.RoadLeast, $"only {laid} road blocks to the storehouse");
        Assert.Equal(laid, AllRoad(sim)); // nothing else paved: there is no other town
        Assert.Equal(1000 - laid * EconomySystem.StonePerRoad, sim.Economy.Stock(0, Good.Stone));
    }

    [Fact]
    public void NoRoadsWithoutTheTechTheWorkersOrTheStone()
    {
        var (sim, hall, _) = Town(roads: false);
        Govern(sim, hall);
        sim.Run(45 * Tps);
        Assert.Equal(0, AllRoad(sim));

        (sim, hall, _) = Town(workers: AutomationSystem.RoadWorkers - 1);
        Govern(sim, hall);
        // The hall trains a worker meanwhile: the road waits for the eighth.
        for (int t = 0; t < 90 * Tps && AllRoad(sim) == 0; t++)
        {
            int before = sim.Units.Count; // workers only, in this town
            sim.Step();
            if (AllRoad(sim) > 0) Assert.True(before >= AutomationSystem.RoadWorkers, $"paved with {before} workers");
        }
        Assert.True(AllRoad(sim) > 0);

        // The road is under 30 blocks: 100 stone is not enough to keep 100 in hand.
        (sim, hall, _) = Town(stone: AutomationSystem.RoadSpareStone + 5);
        Govern(sim, hall);
        sim.Run(45 * Tps);
        Assert.Equal(0, AllRoad(sim));
    }

    [Fact]
    public void ATownRunByThePlayerGetsNoRoads()
    {
        var (sim, _, _) = Town();
        sim.Run(45 * Tps);
        Assert.Equal(0, AllRoad(sim));
    }

    [Fact]
    public void TwoTownsAreLinkedHallToHallAStretchAtATime()
    {
        var (sim, hall, store) = Town();
        var far = Place(sim, "town_hall", 180, 60); // an ungoverned town 140 columns east: three stretches of road
        Govern(sim, hall);
        sim.Run(3 * 60 * Tps);
        var stretches = AutomationSystem.LinkStretches(hall, far).ToList();
        Assert.Equal(3, stretches.Count);
        foreach (var s in stretches)
        {
            Assert.True(Math.Max(Math.Abs(s.X2 - s.X1), Math.Abs(s.Z2 - s.Z1)) < EconomySystem.MaxRoad);
            int columns = EconomySystem.RoadLine(s.X1, s.Z1, s.X2, s.Z2).Count(c => sim.Buildings.AtColumn(c.X, c.Z) == null);
            Assert.Equal(columns, RoadOn(sim, s)); // the whole stretch paved, but where the storehouse stands in the way
        }
        Assert.True(RoadOn(sim, AutomationSystem.RoadBetween(hall, store)) >= AutomationSystem.RoadLeast); // the storehouse first
    }

    [Fact]
    public void BothGovernorsLayTheSameLinkRoad()
    {
        var (sim, hall, _) = Town();
        var far = Place(sim, "town_hall", 180, 60);
        Govern(sim, hall);
        sim.Schedule(0, new GovernCommand(0, far.Id, GovernorFocus.Growth, GovernorMode.On));
        sim.Run(3 * 60 * Tps);
        int link = AutomationSystem.LinkStretches(hall, far).Sum(s => RoadOn(sim, s));
        var store = sim.Buildings.All.First(b => b.Def.Kind == BuildingKind.Storehouse);
        int toStore = RoadOn(sim, AutomationSystem.RoadBetween(hall, store));
        // Every road block is on the link road or the storehouse's road (the two share at most a few columns): no second link.
        Assert.True(AllRoad(sim) <= link + toStore, $"{AllRoad(sim)} road blocks, {link} on the link and {toStore} to the storehouse");
        Assert.True(link > 100, $"only {link} blocks of link road");
    }

    [Fact]
    public void TownsTooFarApartAreNotLinked()
    {
        var (sim, hall, store) = Town(size: 320);
        Place(sim, "town_hall", 40 + AutomationSystem.LinkFar + 20, 60);
        Govern(sim, hall);
        sim.Run(2 * 60 * Tps);
        Assert.Equal(RoadOn(sim, AutomationSystem.RoadBetween(hall, store)), AllRoad(sim));
    }

    [Fact]
    public void NoRoadThroughAZoneKeptForBuildings()
    {
        var (sim, hall, store) = Town();
        // Homes painted across the way to the storehouse: that road is not laid.
        sim.Schedule(0, new ZoneCommand(0, ZoneKind.Homes, 58, 50, 64, 80));
        Govern(sim, hall, GovernorMode.Zones);
        sim.Run(45 * Tps);
        Assert.Equal(0, AllRoad(sim));
        Assert.Equal(0, sim.Automation.RoadBlocks(0, AutomationSystem.RoadBetween(hall, store).X1, AutomationSystem.RoadBetween(hall, store).Z1,
            AutomationSystem.RoadBetween(hall, store).X2, AutomationSystem.RoadBetween(hall, store).Z2));
    }

    [Fact]
    public void ARoadDugUpIsLaidAgain()
    {
        var (sim, hall, store) = Town();
        Govern(sim, hall);
        sim.Run(45 * Tps);
        var way = AutomationSystem.RoadBetween(hall, store);
        int laid = RoadOn(sim, way);
        Assert.True(laid >= AutomationSystem.RoadLeast);
        foreach (var (x, z) in EconomySystem.RoadLine(way.X1, way.Z1, way.X2, way.Z2))
            if (sim.World.Get(x, Ground, z) == BlockType.Road) sim.World.Set(x, Ground, z, BlockType.Grass);
        sim.Run(45 * Tps);
        Assert.Equal(laid, RoadOn(sim, way));
    }
}
