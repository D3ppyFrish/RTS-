using System;
using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Automatic caravans (#393): an idle one picks a trade route on its own (see <c>AutomationSystem.Caravans.cs</c>).</summary>
public class CaravanAutomationTests
{
    private const int Ground = 3;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0, Orcs = 1;
    // The goblin town's market, and the Settlers' town hall: its middle is 120 blocks west of the market.
    private const int TownX = 131, TownZ = 79;
    private const int HallX = 8, HallZ = 76;

    private static Simulation Flat(int size = 160) => TestWorlds.Sim(TestWorlds.Flat(size, 24, size, Ground));

    private static CityState PlaceTown(Simulation sim, int x = TownX, int z = TownZ) =>
        sim.Cities.Place(sim.Content.CityState("goblins"), x, z) ?? throw new InvalidOperationException("no ground for the town");

    private static Building Hall(Simulation sim, int owner, int food, int x = HallX, int z = HallZ)
    {
        var b = sim.Economy.PlaceFinished(owner, sim.Content.Building("town_hall"), x, z) ?? throw new InvalidOperationException("the hall does not fit");
        b.Stock[(int)Good.Food] = food;
        return b;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static void Do(Simulation sim, Command c)
    {
        sim.Schedule(sim.Tick, c);
        sim.Step();
    }

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks && !done(); t++) sim.Step();
        Assert.True(done(), $"timed out waiting until {what}");
    }

    /// <summary>A caravan of the Settlers', made automatic.</summary>
    private static int AutoCaravan(Simulation sim, int owner = Settlers, int x = HallX + 3, int z = HallZ + 9)
    {
        int id = sim.SpawnUnit(owner, "caravan", x, z);
        Do(sim, new AutomateCommand(owner, new[] { id }, true));
        Assert.True(sim.Units.Auto[Index(sim, id)]);
        return id;
    }

    private static (UnitJob Job, int Target) JobOf(Simulation sim, int id) =>
        (sim.Units.Job[Index(sim, id)], sim.Units.JobTarget[Index(sim, id)]);

    /// <summary>An automatic caravan goes to trade at the town on its own; one that is not automatic stays put.</summary>
    [Fact]
    public void AnAutomaticCaravanTradesWithTheTownOnItsOwn()
    {
        var sim = Flat();
        var hall = Hall(sim, Settlers, food: 1000);
        var town = PlaceTown(sim);
        int auto = AutoCaravan(sim);
        int manual = sim.SpawnUnit(Settlers, "caravan", HallX + 5, HallZ + 9);
        sim.Run(2 * Tps);
        Assert.Equal((UnitJob.Trade, town.Id), JobOf(sim, auto));
        Assert.Equal(UnitJob.None, sim.Units.Job[Index(sim, manual)]);
        RunUntil(sim, () => hall.Stock[(int)Good.Iron] > 0, 150 * Tps, "the automatic caravan brings iron home");
    }

    /// <summary>
    /// An automatic caravan takes no load that would leave less than 100 of the good: with 110 food it does not set out;
    /// at 120 it takes one load and, with 100 left, waits on its route for more.
    /// </summary>
    [Fact]
    public void AnAutomaticCaravanLeavesAReserve()
    {
        var sim = Flat();
        var hall = Hall(sim, Settlers, food: 110);
        PlaceTown(sim);
        int caravan = AutoCaravan(sim);
        sim.Run(3 * Tps);
        Assert.Equal(UnitJob.None, sim.Units.Job[Index(sim, caravan)]);
        Assert.Equal(110, hall.Stock[(int)Good.Food]);

        hall.Stock[(int)Good.Food] = 120;
        RunUntil(sim, () => sim.Units.CarryAmount[Index(sim, caravan)] == 20, 10 * Tps, "the caravan takes a load");
        Assert.Equal(EconomySystem.CaravanReserve, hall.Stock[(int)Good.Food]);
        RunUntil(sim, () => sim.Units.Carry[Index(sim, caravan)] == Good.Iron, 120 * Tps, "the load is sold");
        RunUntil(sim, () => sim.Units.Phase[Index(sim, caravan)] == JobPhase.Wait, 120 * Tps, "the caravan waits for more");
        Assert.Equal(EconomySystem.CaravanReserve, hall.Stock[(int)Good.Food]);
        Assert.Equal(UnitJob.Trade, sim.Units.Job[Index(sim, caravan)]);

        // A caravan sent by hand keeps no reserve.
        Do(sim, new AutomateCommand(Settlers, new[] { caravan }, false));
        RunUntil(sim, () => sim.Units.CarryAmount[Index(sim, caravan)] == 20, 30 * Tps, "the caravan, no longer automatic, takes a load");
        Assert.Equal(80, hall.Stock[(int)Good.Food]);
    }

    /// <summary>Automatic caravans spread over the routes: of two towns, each gets one caravan.</summary>
    [Fact]
    public void AutomaticCaravansSpreadOverTheRoutes()
    {
        var sim = Flat();
        Hall(sim, Settlers, food: 1000);
        var near = PlaceTown(sim, TownX - 30, TownZ);
        var far = PlaceTown(sim, TownX, 20);
        int a = AutoCaravan(sim), b = AutoCaravan(sim, x: HallX + 5);
        sim.Run(3 * Tps);
        var targets = new[] { JobOf(sim, a), JobOf(sim, b) };
        Assert.All(targets, t => Assert.Equal(UnitJob.Trade, t.Job));
        Assert.Equal(new[] { near.Id, far.Id }.OrderBy(x => x), targets.Select(t => t.Target).OrderBy(x => x));

        // A third goes to the shorter route, the two being even.
        int c = AutoCaravan(sim, x: HallX + 7);
        sim.Run(2 * Tps);
        Assert.Equal((UnitJob.Trade, near.Id), JobOf(sim, c));
    }

    /// <summary>
    /// A town held by an enemy of the caravan's player is left alone (its guards would fight the caravan); under a
    /// truce with the holder it is open again.
    /// </summary>
    [Fact]
    public void AnEnemyHeldTownIsLeftAlone()
    {
        var sim = Flat();
        Hall(sim, Settlers, food: 1000);
        var town = PlaceTown(sim);
        var squad = Enumerable.Range(0, 12).Select(k => sim.SpawnUnit(Orcs, "spearman", town.X - 2 + k % 4, town.Z + 3 + k / 4 * 2)).ToArray();
        Do(sim, new AttackBuildingCommand(Orcs, squad, (sim.Cities.Totem(town) ?? throw new InvalidOperationException()).Id));
        RunUntil(sim, () => town.Holder == Orcs && town.TotemId != 0, 90 * Tps, "the Orcs take the town");
        foreach (int id in squad) sim.Units.Remove(id);

        int caravan = AutoCaravan(sim);
        sim.Run(3 * Tps);
        Assert.Equal(UnitJob.None, sim.Units.Job[Index(sim, caravan)]);

        sim.Schedule(sim.Tick, new TruceCommand(Settlers, Orcs));
        sim.Schedule(sim.Tick + 1, new TruceCommand(Orcs, Settlers));
        sim.Run(2);
        Assert.True(sim.Truces.AtPeace(Settlers, Orcs));
        sim.Run(2 * Tps);
        Assert.Equal((UnitJob.Trade, town.Id), JobOf(sim, caravan));
    }

    /// <summary>With a trade deal on, an automatic caravan trades at the partner's town hall.</summary>
    [Fact]
    public void AnAutomaticCaravanTradesWithADealPartner()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(256, 16, 256, Ground));
        (int X, int Z)[] starts = { (30, 128), (220, 128) };
        for (int p = 0; p < starts.Length; p++) sim.Map.Starts.Add(new StartArea(p, starts[p].X, Ground + 1, starts[p].Z));
        sim.PlaceStartingBuildings();
        var mine = sim.Buildings.All.First(b => b.Owner == 0 && b.Def.Kind == BuildingKind.TownHall);
        var theirs = sim.Buildings.All.First(b => b.Owner == 1 && b.Def.Kind == BuildingKind.TownHall);
        mine.Stock[(int)Good.Food] = 1000;
        int caravan = AutoCaravan(sim, 0, mine.X + 2, mine.Z + mine.Def.SizeZ + 3);
        sim.Run(2 * Tps);
        Assert.Equal(UnitJob.None, sim.Units.Job[Index(sim, caravan)]); // nowhere to trade yet

        sim.Schedule(sim.Tick, new TradeDealCommand(0, 1));
        sim.Schedule(sim.Tick + 1, new TradeDealCommand(1, 0));
        sim.Run(2);
        Assert.True(sim.Deals.Partners(0, 1));
        sim.Run(2 * Tps);
        Assert.Equal((UnitJob.Market, theirs.Id), JobOf(sim, caravan));
    }

    /// <summary>
    /// The player's word wins: an automatic caravan that is stopped is held until made automatic again; one sent to a
    /// town by hand keeps that route.
    /// </summary>
    [Fact]
    public void AnOrderByHandHoldsAnAutomaticCaravan()
    {
        var sim = Flat();
        Hall(sim, Settlers, food: 1000);
        var near = PlaceTown(sim, TownX - 30, TownZ);
        var far = PlaceTown(sim, TownX, 20);
        int caravan = AutoCaravan(sim);
        sim.Run(2 * Tps);
        Assert.Equal(UnitJob.Trade, sim.Units.Job[Index(sim, caravan)]);

        Do(sim, new StopCommand(Settlers, new[] { caravan }));
        sim.Run(3 * Tps);
        Assert.Equal(UnitJob.None, sim.Units.Job[Index(sim, caravan)]);
        Assert.True(sim.Units.Held[Index(sim, caravan)]);

        Do(sim, new TradeCommand(Settlers, new[] { caravan }, far.Id));
        Assert.False(sim.Units.Held[Index(sim, caravan)]);
        sim.Run(3 * Tps);
        Assert.Equal((UnitJob.Trade, far.Id), JobOf(sim, caravan));
        Assert.NotEqual(near.Id, far.Id);
    }

    /// <summary>"Auto workers" (Shift+J) covers caravans: those the player has, and those trained while it is on.</summary>
    [Fact]
    public void AutoWorkersCoversCaravans()
    {
        var sim = Flat();
        var hall = Hall(sim, Settlers, food: 1000);
        hall.Stock[(int)Good.Wood] = 1000;
        int had = sim.SpawnUnit(Settlers, "caravan", HallX + 3, HallZ + 9);
        Do(sim, new AutomateAllCommand(Settlers, true));
        Assert.True(sim.Units.Auto[Index(sim, had)]);

        Do(sim, new TrainCommand(Settlers, hall.Id, "caravan"));
        RunUntil(sim, () => Caravans(sim).Count() == 2, 60 * Tps, "a caravan is trained");
        Assert.All(Caravans(sim), i => Assert.True(sim.Units.Auto[i]));

        Do(sim, new AutomateAllCommand(Settlers, false));
        Assert.All(Caravans(sim), i => Assert.False(sim.Units.Auto[i]));
    }

    private static System.Collections.Generic.IEnumerable<int> Caravans(Simulation sim) =>
        Enumerable.Range(0, sim.Units.Count).Where(i => sim.Units.Owner[i] == Settlers && sim.Content.Units[sim.Units.Def[i]].IsTrader);
}
