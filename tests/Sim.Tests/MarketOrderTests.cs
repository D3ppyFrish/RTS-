using System.Collections.Generic;
using System.IO;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Standing market orders (issue #433, <see cref="MarketOrderCommand"/>, <c>AutomationSystem.Market.cs</c>): the market
/// keeps a good's stock between a buy level and a sell level on its own, a lot every few seconds, within price caps and
/// the gold to keep.
/// </summary>
public class MarketOrderTests
{
    private const int P = 0;
    private const int Lot = 50;
    private const int Every = AutomationSystem.MarketOrderTicks;

    private static (Simulation Sim, Building Hall, Building Market) Town(bool finished = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, 3));
        var hall = sim.Economy.PlaceFinished(P, sim.Content.Building("town_hall"), 10, 10)!;
        Building market;
        if (finished) market = sim.Economy.PlaceFinished(P, sim.Content.Building("market"), 30, 10)!;
        else
        {
            hall.Stock[(int)Good.Wood] += 200;
            hall.Stock[(int)Good.Stone] += 200;
            sim.Schedule(sim.Tick, new BuildCommand(P, System.Array.Empty<int>(), "market", 30, 10));
            sim.Step();
            market = sim.Buildings.All.Single(b => b.Def.Id == "market");
        }
        Assert.NotNull(hall);
        Assert.NotNull(market);
        Assert.Equal(finished, market.Active);
        return (sim, hall, market);
    }

    private static void Set(Simulation sim, Building hall, Good good, int stock) =>
        hall.Stock[(int)good] += stock - sim.Economy.Stock(P, good);

    private static void Order(Simulation sim, Good good, int buyBelow, int sellAbove)
    {
        sim.Schedule(sim.Tick, new MarketOrderCommand(P, good, buyBelow, sellAbove));
        sim.Step();
    }

    [Fact]
    public void ASellOrderSellsTheSurplusDownToItsLevel()
    {
        var (sim, hall, _) = Town();
        Set(sim, hall, Good.Wood, 420);
        Set(sim, hall, Good.Gold, 0);
        Order(sim, Good.Wood, 0, 300);
        Assert.Equal(300, sim.Economy.SellOrder(P, Good.Wood));

        sim.Run(Every * 6);
        // 420 -> 370 -> 320; another lot would leave less than 300.
        Assert.Equal(320, sim.Economy.Stock(P, Good.Wood));
        Assert.Equal(2, sim.Economy.OrderLots);
        Assert.True(sim.Economy.Stock(P, Good.Gold) > 0);
    }

    [Fact]
    public void ABuyOrderBuysAShortageUpToItsLevel()
    {
        var (sim, hall, _) = Town();
        Set(sim, hall, Good.Stone, 40);
        Set(sim, hall, Good.Gold, 500);
        Order(sim, Good.Stone, 120, 0);

        sim.Run(Every * 6);
        // 40 -> 90 -> 140: it buys while below 120, so it ends just over.
        Assert.Equal(140, sim.Economy.Stock(P, Good.Stone));
        Assert.Equal(2, sim.Economy.OrderLots);
        Assert.True(sim.Economy.Stock(P, Good.Gold) < 500);
    }

    [Fact]
    public void OrdersTradeOnlyEverySixSecondsAndOneLotEachWay()
    {
        var (sim, hall, _) = Town();
        Set(sim, hall, Good.Wood, 2000);
        Set(sim, hall, Good.Food, 0);
        Set(sim, hall, Good.Gold, 1000);
        sim.Schedule(sim.Tick, new MarketOrderCommand(P, Good.Wood, 0, 100));
        sim.Schedule(sim.Tick, new MarketOrderCommand(P, Good.Food, 1000, 0));

        int waited = 0;
        while (sim.Economy.OrderLots == 0 && waited++ < Every) sim.Step();
        Assert.Equal(2, sim.Economy.OrderLots); // one sale and one purchase in a check
        Assert.Equal(1950, sim.Economy.Stock(P, Good.Wood));
        Assert.Equal(50, sim.Economy.Stock(P, Good.Food));
        sim.Run(Every - 1);
        Assert.Equal(2, sim.Economy.OrderLots);
        sim.Run(1);
        Assert.Equal(4, sim.Economy.OrderLots);
    }

    [Fact]
    public void OrdersStopAtThePriceCaps()
    {
        var (sim, hall, _) = Town();
        Set(sim, hall, Good.Iron, 5000);
        Set(sim, hall, Good.Food, 0);
        Set(sim, hall, Good.Gold, 100000);
        Order(sim, Good.Iron, 0, 50);
        Order(sim, Good.Food, 5000, 0);

        sim.Run(Every * 20);
        // Prices settle back 10 points every 15 seconds, more slowly than orders move them, so they sit at the caps.
        Assert.InRange(sim.Economy.PriceLevel(P, Good.Food), AutomationSystem.OrderBuyCap, AutomationSystem.OrderBuyCap + 10);
        Assert.InRange(sim.Economy.PriceLevel(P, Good.Iron), AutomationSystem.OrderSellFloor - 10, AutomationSystem.OrderSellFloor);
        Assert.True(sim.Economy.Stock(P, Good.Iron) > 4000);
        Assert.True(sim.Economy.Stock(P, Good.Food) < 1000);
    }

    [Fact]
    public void BuyOrdersKeepTheGoldToKeep()
    {
        var (sim, hall, _) = Town();
        Set(sim, hall, Good.Food, 0);
        Set(sim, hall, Good.Gold, 135);
        Order(sim, Good.Gold, 100, 0);
        Order(sim, Good.Food, 1000, 0);
        Assert.Equal(100, sim.Economy.BuyOrder(P, Good.Gold));
        Assert.Equal(0, sim.Economy.SellOrder(P, Good.Gold));

        sim.Run(Every * 10);
        Assert.True(sim.Economy.Stock(P, Good.Gold) >= 100);
        Assert.True(sim.Economy.OrderLots >= 1); // 10, 11, 12 gold for the first lots
        Assert.True(sim.Economy.Stock(P, Good.Gold) - sim.Economy.BuyPrice(P, hall.Def.Market ?? sim.Content.Building("market").Market!, Good.Food) < 100);
    }

    [Fact]
    public void NothingTradesWithoutAFinishedMarket()
    {
        var (sim, hall, market) = Town(finished: false);
        Set(sim, hall, Good.Wood, 1000);
        Order(sim, Good.Wood, 0, 100);
        sim.Run(Every * 3);
        Assert.Equal(0, sim.Economy.OrderLots);
        Assert.Equal(1000, sim.Economy.Stock(P, Good.Wood));
    }

    [Fact]
    public void ASellLevelUnderTheBuyLevelIsRaisedToIt()
    {
        var (sim, hall, _) = Town();
        Set(sim, hall, Good.Stone, 100);
        Set(sim, hall, Good.Gold, 1000);
        Order(sim, Good.Stone, 200, 50);
        Assert.Equal(200, sim.Economy.BuyOrder(P, Good.Stone));
        Assert.Equal(200, sim.Economy.SellOrder(P, Good.Stone));

        // It buys up to 200 and never sells back what it bought.
        sim.Run(Every * 10);
        Assert.Equal(200, sim.Economy.Stock(P, Good.Stone));
        Assert.Equal(2, sim.Economy.OrderLots);
        Assert.True(sim.Economy.PriceLevel(P, Good.Stone) >= 100);
    }

    [Fact]
    public void GoodsTheMarketDoesNotTradeTakeNoOrder()
    {
        var (sim, _, _) = Town();
        Order(sim, Good.Crystal, 100, 500);
        Assert.Equal(0, sim.Economy.BuyOrder(P, Good.Crystal));
        Assert.Equal(0, sim.Economy.SellOrder(P, Good.Crystal));
        Assert.False(sim.Economy.HasMarketOrders(P));
        Order(sim, Good.Gold, 9999999, 300);
        Assert.Equal(MarketOrderCommand.Most, sim.Economy.BuyOrder(P, Good.Gold));
        Assert.Equal(0, sim.Economy.SellOrder(P, Good.Gold));
        Assert.False(sim.Economy.HasMarketOrders(P)); // the gold to keep alone trades nothing
    }

    [Fact]
    public void OrdersActOnlyThroughExchangeCommandsSoAReplayEndsTheSame()
    {
        Simulation Run(bool automation, List<(long, Command)>? replay, List<(long, Command)> given)
        {
            var (sim, hall, _) = Town();
            Set(sim, hall, Good.Wood, 800);
            Set(sim, hall, Good.Food, 20);
            Set(sim, hall, Good.Gold, 300);
            sim.Automation.Enabled = automation;
            sim.Automation.Record = given;
            sim.Schedule(0, new MarketOrderCommand(P, Good.Wood, 0, 300));
            sim.Schedule(0, new MarketOrderCommand(P, Good.Food, 200, 600));
            if (replay != null)
                foreach (var (t, c) in replay) sim.Schedule(t, c);
            sim.Run(Every * 15);
            return sim;
        }

        var given = new List<(long, Command)>();
        var first = Run(true, null, given);
        Assert.NotEmpty(given);
        Assert.All(given, g => Assert.IsType<ExchangeCommand>(g.Item2));
        var again = Run(false, given, new());
        Assert.Equal(first.StateHash(), again.StateHash());
        Assert.Equal(first.Economy.Stock(P, Good.Wood), again.Economy.Stock(P, Good.Wood));
    }

    [Fact]
    public void TheCommandLogKeepsOrders()
    {
        var log = new CommandLog { Seed = 1, SizeX = 64, SizeY = 16, SizeZ = 64 };
        log.Add(30, new MarketOrderCommand(P, Good.IronOre, 100, 400));
        var w = new StringWriter();
        log.Write(w);
        var read = CommandLog.Parse(w.ToString());
        var logged = Assert.Single(read.Commands);
        Assert.Equal(30, logged.Tick);
        Assert.Equal(new MarketOrderCommand(P, Good.IronOre, 100, 400), logged.Command);
    }
}
