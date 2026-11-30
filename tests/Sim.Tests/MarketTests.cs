using System.Linq;
using Rts.Sim.Economy;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Markets (see <c>EconomySystem.Market.cs</c>, <see cref="BuildingKind.Market"/>): a player with a finished market buys
/// and sells goods for gold a lot at a time; each lot bought raises that good's price, each lot sold lowers it, the price
/// settles back with time, and a lot sells for less than it costs.
/// </summary>
public class MarketTests
{
    private const int P = 0;
    private const int Tps = Simulation.TicksPerSecond;

    private static (Simulation Sim, Building Hall, Building Market) Town()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, 3));
        var hall = sim.Economy.PlaceFinished(P, sim.Content.Building("town_hall"), 10, 10)!;
        var market = sim.Economy.PlaceFinished(P, sim.Content.Building("market"), 30, 10)!;
        Assert.NotNull(hall);
        Assert.NotNull(market);
        return (sim, hall, market);
    }

    private static void Do(Simulation sim, Command c)
    {
        sim.Schedule(sim.Tick, c);
        sim.Step();
    }

    [Fact]
    public void TheMarketIsInTheData()
    {
        var def = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, 3)).Content.Building("market");
        Assert.Equal(BuildingKind.Market, def.Kind);
        Assert.Empty(def.Requires); // no tech: every faction builds one
        var m = def.Market!;
        Assert.Equal(50, m.Lot);
        Assert.Equal(10, m.Prices[(int)Good.Food]);
        Assert.Equal(30, m.Prices[(int)Good.Iron]);
        Assert.Equal(0, m.Prices[(int)Good.Gold]);
        Assert.Equal(0, m.Prices[(int)Good.Crystal]); // crystal is not for sale
        Assert.Equal(70, m.SellPercent);
    }

    [Fact]
    public void BuyingALotTakesGoldAndRaisesThePrice()
    {
        var (sim, hall, market) = Town();
        hall.Stock[(int)Good.Gold] = 100;
        int food = sim.Economy.Stock(P, Good.Food);
        var m = market.Def.Market!;
        Assert.Equal(10, sim.Economy.BuyPrice(P, m, Good.Food));

        Do(sim, new ExchangeCommand(P, market.Id, Good.Food, Buy: true));
        Assert.Equal(90, sim.Economy.Stock(P, Good.Gold));
        Assert.Equal(food + 50, sim.Economy.Stock(P, Good.Food));
        Assert.Equal(110, sim.Economy.PriceLevel(P, Good.Food));
        Assert.Equal(11, sim.Economy.BuyPrice(P, m, Good.Food));
        Assert.Equal(10, sim.Economy.Player(P).Spent[(int)Good.Gold]);

        // Three more lots in one go, each at the price of the moment: 11 + 12 + 13.
        Do(sim, new ExchangeCommand(P, market.Id, Good.Food, Buy: true, Lots: 3));
        Assert.Equal(90 - 36, sim.Economy.Stock(P, Good.Gold));
        Assert.Equal(140, sim.Economy.PriceLevel(P, Good.Food));
        Assert.Equal(100, sim.Economy.PriceLevel(P, Good.Wood)); // other goods' prices stay
        Assert.Equal(4, sim.Economy.LotsTraded);
    }

    [Fact]
    public void SellingALotGivesGoldAndLowersThePrice()
    {
        var (sim, hall, market) = Town();
        hall.Stock[(int)Good.Iron] = 120;
        var m = market.Def.Market!;
        Assert.Equal(21, sim.Economy.SellPrice(P, m, Good.Iron)); // 70% of 30

        Do(sim, new ExchangeCommand(P, market.Id, Good.Iron, Buy: false, Lots: 5)); // only two whole lots to sell
        Assert.Equal(20, sim.Economy.Stock(P, Good.Iron));
        Assert.Equal(21 + 18, sim.Economy.Stock(P, Good.Gold)); // the second at level 90: 30 × 90% × 70%
        Assert.Equal(80, sim.Economy.PriceLevel(P, Good.Iron));
    }

    [Fact]
    public void PricesStayWithinTheirBoundsAndSettleBack()
    {
        var (sim, hall, market) = Town();
        var m = market.Def.Market!;
        hall.Stock[(int)Good.Gold] = 10000;
        for (int k = 0; k < 3; k++) Do(sim, new ExchangeCommand(P, market.Id, Good.Wood, Buy: true, Lots: 10));
        Assert.Equal(m.Most, sim.Economy.PriceLevel(P, Good.Wood));
        Assert.Equal(20, sim.Economy.BuyPrice(P, m, Good.Wood)); // never more than twice the price

        hall.Stock[(int)Good.Stone] = 10000;
        for (int k = 0; k < 3; k++) Do(sim, new ExchangeCommand(P, market.Id, Good.Stone, Buy: false, Lots: 10));
        Assert.Equal(m.Least, sim.Economy.PriceLevel(P, Good.Stone));

        // Every 15 seconds each level settles 10 points back toward 100: 10 steps from 200, 5 from 50.
        for (int t = 0; t < 5 * m.SettleTicks; t++) sim.Step();
        Assert.Equal(150, sim.Economy.PriceLevel(P, Good.Wood));
        Assert.Equal(100, sim.Economy.PriceLevel(P, Good.Stone));
        for (int t = 0; t < 6 * m.SettleTicks; t++) sim.Step();
        Assert.Equal(100, sim.Economy.PriceLevel(P, Good.Wood));
        Assert.Equal(100, sim.Economy.PriceLevel(P, Good.Stone));
    }

    /// <summary>A lot bought and sold straight back (or sold and bought back) always loses gold.</summary>
    [Fact]
    public void TradingBackAndForthOnlyLoses()
    {
        var (sim, hall, market) = Town();
        var m = market.Def.Market!;
        foreach (var good in Goods.All.Where(g => m.Prices[(int)g] > 0))
        {
            hall.Stock[(int)Good.Gold] = 1000;
            hall.Stock[(int)good] = 1000;
            for (int round = 0; round < 12; round++)
            {
                int gold = sim.Economy.Stock(P, Good.Gold);
                Do(sim, new ExchangeCommand(P, market.Id, good, Buy: true));
                Do(sim, new ExchangeCommand(P, market.Id, good, Buy: false));
                Assert.True(sim.Economy.Stock(P, Good.Gold) < gold, $"{good}: buying then selling gained gold");
                gold = sim.Economy.Stock(P, Good.Gold);
                Do(sim, new ExchangeCommand(P, market.Id, good, Buy: false));
                Do(sim, new ExchangeCommand(P, market.Id, good, Buy: true));
                Assert.True(sim.Economy.Stock(P, Good.Gold) < gold, $"{good}: selling then buying gained gold");
            }
        }
    }

    [Fact]
    public void NoTradeWithoutAFinishedMarketOfYourOwnOrTheGoods()
    {
        var (sim, hall, market) = Town();
        hall.Stock[(int)Good.Gold] = 5;
        hall.Stock[(int)Good.Crystal] = 500;
        Assert.Equal(ExchangeResult.NoGold, sim.Economy.CheckExchange(P, market, Good.Food, buy: true));
        Assert.Equal(ExchangeResult.NotTraded, sim.Economy.CheckExchange(P, market, Good.Crystal, buy: false));
        Assert.Equal(ExchangeResult.NoGoods, sim.Economy.CheckExchange(P, market, Good.CutStone, buy: false));
        Assert.Equal(ExchangeResult.NoMarket, sim.Economy.CheckExchange(1, market, Good.Food, buy: true)); // not theirs
        Assert.Equal(ExchangeResult.NoMarket, sim.Economy.CheckExchange(P, hall, Good.Food, buy: true)); // not a market

        Do(sim, new ExchangeCommand(P, market.Id, Good.Food, Buy: true));
        Do(sim, new ExchangeCommand(P, market.Id, Good.Crystal, Buy: false));
        Do(sim, new ExchangeCommand(P, hall.Id, Good.Food, Buy: true));
        Assert.Equal(5, sim.Economy.Stock(P, Good.Gold));
        Assert.Equal(500, sim.Economy.Stock(P, Good.Crystal));
        Assert.Equal(0, sim.Economy.LotsTraded);

        // A market still being built trades nothing.
        hall.Stock[(int)Good.Wood] = 100;
        hall.Stock[(int)Good.Stone] = 100;
        hall.Stock[(int)Good.Gold] = 100;
        Do(sim, new BuildCommand(P, System.Array.Empty<int>(), "market", 30, 30));
        var site = sim.Buildings.All.Single(b => b.Def.Id == "market" && !b.Active);
        Assert.Equal(ExchangeResult.NotFinished, sim.Economy.CheckExchange(P, site, Good.Food, buy: true));
    }

    [Fact]
    public void GoodsAndGoldGoToTheStorageNearestTheMarket()
    {
        var (sim, hall, market) = Town();
        var store = sim.Economy.PlaceFinished(P, sim.Content.Building("storehouse"), 40, 10)!;
        hall.Stock[(int)Good.Gold] = 50;
        Do(sim, new ExchangeCommand(P, market.Id, Good.Planks, Buy: true));
        Assert.Equal(50, store.Stock[(int)Good.Planks]);
        Assert.Equal(30, hall.Stock[(int)Good.Gold]);
    }

    [Fact]
    public void ExchangesReplayFromTheLog()
    {
        var log = new Replay.CommandLog();
        var c = new ExchangeCommand(P, 7, Good.CutStone, Buy: false, Lots: 3);
        log.Add(12, c);
        var back = Replay.CommandLog.Parse(log.ToString()).Commands.Single();
        Assert.Equal(12, back.Tick);
        Assert.Equal(c, back.Command);
    }
}
