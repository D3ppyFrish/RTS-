using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Town orders: city-states ordering a good, the first player whose caravans bring it all getting gold (see
/// <c>CityStateSystem.Orders.cs</c>).
/// </summary>
public class TownOrderTests
{
    private const int Ground = 3;
    private const int Tps = Simulation.TicksPerSecond;
    private const int TownX = 128, TownZ = 200;

    /// <summary>Two players on a flat map, 0 in the west and 1 in the east, each with a town hall; the goblin town in the south.</summary>
    private static (Simulation Sim, CityState Town) TwoTowns(ulong seed = 1)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(256, 16, 256, Ground), seed);
        (int X, int Z)[] starts = { (40, 128), (216, 128) };
        for (int p = 0; p < starts.Length; p++) sim.Map.Starts.Add(new StartArea(p, starts[p].X, Ground + 1, starts[p].Z));
        sim.PlaceStartingBuildings();
        var town = sim.Cities.Place(sim.Content.CityState("goblins"), TownX, TownZ) ?? throw new InvalidOperationException("no ground for the town");
        return (sim, town);
    }

    private static Building Hall(Simulation sim, int player) =>
        sim.Buildings.All.First(b => b.Owner == player && b.Def.Kind == BuildingKind.TownHall);

    /// <summary>Fills the player's town hall with plenty of food and of every good the town may order.</summary>
    private static Building Stock(Simulation sim, CityState town, int player, int amount = 1000)
    {
        var hall = Hall(sim, player);
        hall.Stock[(int)town.Def.Buys] = amount;
        foreach (var w in town.Def.Wants) hall.Stock[(int)w.Good] = amount;
        return hall;
    }

    private static void Do(Simulation sim, Command c)
    {
        sim.Schedule(sim.Tick, c);
        sim.Run(1);
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks && !done(); t++) sim.Step();
        Assert.True(done(), $"timed out waiting until {what}");
    }

    private static List<GameEvent> Events(Simulation sim, int player, GameEventKind kind) =>
        sim.Events.After(0, player).Where(e => e.Kind == kind).ToList();

    private static int Caravan(Simulation sim, int player)
    {
        var hall = Hall(sim, player);
        return sim.SpawnUnit(player, "caravan", hall.X + hall.Def.SizeX + 1, hall.Z);
    }

    [Fact]
    public void EveryTownOrdersGoodsInTheData()
    {
        foreach (var def in ContentDb.Default.CityStates)
        {
            Assert.NotEmpty(def.Wants);
            Assert.Equal(240 * Tps, def.OrderEveryTicks);
            Assert.Equal(150 * Tps, def.OrderTicks);
            foreach (var w in def.Wants)
            {
                Assert.NotEqual(def.Buys, w.Good);
                Assert.NotEqual(def.Sells, w.Good);
                Assert.NotEqual(Good.Gold, w.Good);
                Assert.True(w.Amount > 0 && w.Gold > 0);
            }
        }
        var goblins = ContentDb.Default.CityState("goblins");
        Assert.Equal(new TownWant(Good.Planks, 40, 50), goblins.Wants[1]);
    }

    /// <summary>
    /// Four minutes in the town posts an order, and the players with a caravan are told (one without is not); unfilled,
    /// it runs out two and a half minutes later, and the next comes four minutes after that, never the same good twice
    /// running. The next city-state in the data posts its first order 30 seconds after the goblins.
    /// </summary>
    [Fact]
    public void ATownPostsAnOrderThatRunsOutUnfilled()
    {
        var (sim, town) = TwoTowns();
        var ogres = sim.Cities.Place(sim.Content.CityState("ogres"), 60, 200) ?? throw new InvalidOperationException("no ground for the ogres");
        Caravan(sim, 0);
        Assert.False(town.HasOrder);
        sim.Run(240 * Tps - 2);
        Assert.False(town.HasOrder);
        sim.Run(2);
        Assert.True(town.HasOrder);
        Assert.False(ogres.HasOrder);
        Assert.Equal(1, town.OrdersPosted);
        Assert.Equal(150 * Tps, town.OrderTimer);
        var first = town.Order;
        var posted = Assert.Single(Events(sim, 0, GameEventKind.OrderPosted));
        Assert.Equal((town.Id, town.Def.Index, first), (posted.Subject, posted.Def, posted.Detail));
        Assert.Empty(Events(sim, 1, GameEventKind.OrderPosted));
        sim.Run(CityStateSystem.OrderStagger);
        Assert.True(ogres.HasOrder);

        sim.Run(150 * Tps - CityStateSystem.OrderStagger);
        Assert.False(town.HasOrder);
        Assert.Empty(Events(sim, 0, GameEventKind.OrderLapsed)); // brought nothing, so not told
        Assert.Equal(0, sim.Cities.OrdersFilled);

        sim.Run(240 * Tps);
        Assert.True(town.HasOrder);
        Assert.NotEqual(first, town.Order);
        Assert.Equal(2, town.OrdersPosted);
    }

    /// <summary>
    /// With an order open, caravans sent to the town bring the ordered good instead of food, a load each, every load
    /// paid for as usual. Once they have brought the whole amount their player gets the reward in gold, the order
    /// closes and both players are told; the caravans then go back to bringing food.
    /// </summary>
    [Fact]
    public void CaravansBringTheOrderedGoodAndFillTheOrder()
    {
        var (sim, town) = TwoTowns();
        var hall = Stock(sim, town, 0);
        sim.Run(240 * Tps);
        Assert.True(town.HasOrder);
        var want = town.Want;
        int loads = (want.Amount + town.Def.Load - 1) / town.Def.Load;
        var caravans = Enumerable.Range(0, loads).Select(_ => Caravan(sim, 0)).ToArray();
        int goldBefore = hall.Stock[(int)Good.Gold];
        Do(sim, new TradeCommand(0, caravans, town.Id));
        RunUntil(sim, () => caravans.All(c => sim.Units.CarryAmount[Index(sim, c)] > 0), 30 * Tps, "the caravans load");
        Assert.All(caravans, c => Assert.Equal(want.Good, sim.Units.Carry[Index(sim, c)]));
        Assert.Equal(1000 - loads * town.Def.Load, hall.Stock[(int)want.Good]);
        Assert.Equal(loads * town.Def.Load, sim.Economy.OrderOnTheWay(0, town));

        RunUntil(sim, () => town.BroughtBy(0) > 0, 120 * Tps, "the first load reaches the market");
        Assert.Contains(caravans, c => sim.Units.Carry[Index(sim, c)] == town.Def.Sells); // paid as usual

        RunUntil(sim, () => !town.HasOrder, 30 * Tps, "the order is filled");
        Assert.Equal(1, sim.Cities.OrdersFilled);
        Assert.Equal(want.Gold, hall.Stock[(int)Good.Gold] - goldBefore);
        Assert.Equal(0, Assert.Single(Events(sim, 0, GameEventKind.OrderFilled)).Detail);
        Assert.Empty(Events(sim, 1, GameEventKind.OrderFilled)); // brought none
        Assert.Empty(Events(sim, 0, GameEventKind.OrderLapsed));
        Assert.Equal(1000 - loads * town.Def.Load, hall.Stock[(int)want.Good]);

        int first = caravans[0];
        RunUntil(sim, () => sim.Units.Carry[Index(sim, first)] == town.Def.Buys && sim.Units.CarryAmount[Index(sim, first)] > 0,
            120 * Tps, "the caravan goes back to bringing food");
    }

    /// <summary>A caravan brings the ordered good only from what its player can spare: 100 is kept back, even for one sent by hand.</summary>
    [Fact]
    public void CaravansBringOnlyWhatTheirPlayerCanSpare()
    {
        var (sim, town) = TwoTowns();
        var hall = Stock(sim, town, 0);
        sim.Run(240 * Tps);
        var good = town.Want.Good;
        hall.Stock[(int)good] = town.Def.Load + EconomySystem.CaravanReserve - 1;
        int caravan = Caravan(sim, 0);
        Do(sim, new TradeCommand(0, new[] { caravan }, town.Id));
        RunUntil(sim, () => sim.Units.CarryAmount[Index(sim, caravan)] > 0, 30 * Tps, "the caravan loads");
        Assert.Equal(town.Def.Buys, sim.Units.Carry[Index(sim, caravan)]);
        Assert.Equal(town.Def.Load + EconomySystem.CaravanReserve - 1, hall.Stock[(int)good]);
    }

    /// <summary>
    /// Both players race for the order: the one whose caravans bring it all first gets the gold, and the other's loads
    /// count for nothing more (though each was paid for). No player sends more loads than the order needs.
    /// </summary>
    [Fact]
    public void TheFirstToBringItAllGetsTheGold()
    {
        var (sim, town) = TwoTowns();
        var west = Stock(sim, town, 0);
        var east = Stock(sim, town, 1);
        sim.Run(240 * Tps);
        var want = town.Want;
        int loads = (want.Amount + town.Def.Load - 1) / town.Def.Load;
        // The west sends as many caravans as the order needs, and two spare; the east only one.
        var westCaravans = Enumerable.Range(0, loads + 2).Select(_ => Caravan(sim, 0)).ToArray();
        int eastCaravan = Caravan(sim, 1);
        Do(sim, new TradeCommand(0, westCaravans, town.Id));
        Do(sim, new TradeCommand(1, new[] { eastCaravan }, town.Id));
        int westGold = west.Stock[(int)Good.Gold], eastGold = east.Stock[(int)Good.Gold];
        RunUntil(sim, () => westCaravans.All(c => sim.Units.CarryAmount[Index(sim, c)] > 0), 30 * Tps, "the west's caravans load");
        Assert.Equal(loads, westCaravans.Count(c => sim.Units.Carry[Index(sim, c)] == want.Good));
        Assert.Equal(2, westCaravans.Count(c => sim.Units.Carry[Index(sim, c)] == town.Def.Buys));

        RunUntil(sim, () => !town.HasOrder, 150 * Tps, "the order is filled");
        Assert.Equal(want.Gold, west.Stock[(int)Good.Gold] - westGold);
        Assert.Equal(eastGold, east.Stock[(int)Good.Gold]);
        Assert.Equal(0, town.BroughtBy(1));
        Assert.All(Events(sim, 1, GameEventKind.OrderFilled), e => Assert.Equal(0, e.Detail));
    }

    /// <summary>
    /// An idle automatic caravan takes a town with an open order it can bring the good for before one without, though
    /// the other is nearer.
    /// </summary>
    [Fact]
    public void AutomaticCaravansGoWhereAnOrderIsOpen()
    {
        for (ulong seed = 1; seed < 20; seed++)
        {
            var (sim, goblins) = TwoTowns(seed);
            // The ogres stand nearer the west's hall, so without an order an automatic caravan would go there.
            var ogres = sim.Cities.Place(sim.Content.CityState("ogres"), 60, 200) ?? throw new InvalidOperationException("no ground for the ogres");
            sim.Run(240 * Tps + CityStateSystem.OrderStagger);
            Assert.True(goblins.HasOrder && ogres.HasOrder);
            if (goblins.Want.Good == ogres.Want.Good) continue;
            var hall = Hall(sim, 0);
            hall.Stock[(int)Good.Food] = 1000;
            hall.Stock[(int)goblins.Want.Good] = 1000;
            hall.Stock[(int)ogres.Want.Good] = 0;

            int caravan = Caravan(sim, 0);
            Do(sim, new AutomateCommand(0, new[] { caravan }, true));
            RunUntil(sim, () => sim.Units.Job[Index(sim, caravan)] == UnitJob.Trade, 5 * Tps, "the caravan picks a route");
            Assert.Equal(goblins.Id, sim.Units.JobTarget[Index(sim, caravan)]);

            // With no order it can bring, it goes to the nearer town.
            hall.Stock[(int)goblins.Want.Good] = 0;
            int other = Caravan(sim, 0);
            Do(sim, new AutomateCommand(0, new[] { other }, true));
            RunUntil(sim, () => sim.Units.Job[Index(sim, other)] == UnitJob.Trade, 5 * Tps, "the second caravan picks a route");
            Assert.Equal(ogres.Id, sim.Units.JobTarget[Index(sim, other)]);
            return;
        }
        Assert.Fail("no seed where the two towns order different goods");
    }

    [Fact]
    public void OrderDataIsCheckedAndHashed()
    {
        var files = ContentLoader.Files.ToDictionary(f => f, f => ContentLoader.EmbeddedText(f)!);
        string old = "{ \"good\": \"wood\", \"amount\": 60, \"gold\": 40 }, { \"good\": \"planks\"";
        Assert.Contains(old, files["citystates.json"]);
        files["citystates.json"] = files["citystates.json"].Replace(old, "{ \"good\": \"food\", \"amount\": 60, \"gold\": 40 }, { \"good\": \"planks\"");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.Contains("city-state 'goblins', orders, want 1: \"good\" is food"));

        ulong Hash(string from, string to)
        {
            var f = ContentLoader.Files.ToDictionary(x => x, x => ContentLoader.EmbeddedText(x)!);
            f["citystates.json"] = f["citystates.json"].Replace(from, to);
            return ContentLoader.Load(f).Hash;
        }
        Assert.NotEqual(ContentDb.Default.Hash, Hash("\"every\": 240", "\"every\": 241"));
        Assert.NotEqual(ContentDb.Default.Hash, Hash("\"amount\": 40, \"gold\": 50", "\"amount\": 40, \"gold\": 51"));
    }

    /// <summary>The same orders, picks and deliveries hash the same, and a delivery changes the hash.</summary>
    [Fact]
    public void OrdersAreInTheHash()
    {
        ulong Run(bool trade)
        {
            var (sim, town) = TwoTowns();
            Stock(sim, town, 0);
            int caravan = Caravan(sim, 0);
            sim.Run(240 * Tps);
            if (trade) Do(sim, new TradeCommand(0, new[] { caravan }, town.Id));
            else sim.Run(1);
            sim.Run(60 * Tps);
            return sim.Cities.ComputeHash();
        }
        Assert.Equal(Run(true), Run(true));
        Assert.NotEqual(Run(true), Run(false));
    }
}
