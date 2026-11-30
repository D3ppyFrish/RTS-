using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Economy;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Computer players and markets (see <c>AI/AiPlayer.Market.cs</c>): a smart computer player with a barracks and goods to
/// spare lays out a market by its town hall; at its market it buys what it is short on and sells what it has piled up,
/// never trading a good back the other way soon after, and not at prices that have run too far. Classic never does.
/// </summary>
public class AiMarketTests
{
    private const int Ground = 6;
    private const int Tps = Simulation.TicksPerSecond;

    /// <summary>A town in the west of a flat map with a barracks, and a rival's town hall in the east.</summary>
    private static (Simulation Sim, Building Hall) Town(bool market, bool barracks = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(192, 24, 192, Ground));
        sim.Fog = false;
        sim.Map.Starts.Add(new StartArea(0, 40, Ground + 1, 96));
        sim.Map.Starts.Add(new StartArea(1, 160, Ground + 1, 96));
        sim.PlaceStartingBuildings();
        var hall = sim.Economy.TownHall(0)!;
        for (int k = 0; k < 4; k++) Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("house"), 14 + 6 * k, 60));
        if (barracks) Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("barracks"), 24, 130));
        if (market) Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("market"), 60, 130));
        for (int k = 0; k < 6; k++) sim.SpawnUnit(0, "worker", 30 + k, 110);
        return (sim, hall);
    }

    private static void Play(Simulation sim, AiPlayer ai, int seconds, Action? each = null)
    {
        for (int s = 0; s < seconds; s++)
        {
            each?.Invoke();
            for (int t = 0; t < Tps; t++)
            {
                ai.Think(sim, c => sim.Schedule(sim.Tick, c));
                sim.Step();
            }
        }
    }

    private static Building[] Markets(Simulation sim) =>
        sim.Buildings.All.Where(b => b.Owner == 0 && b.Def.Market != null).ToArray();

    private static MarketDef Rules(Simulation sim) => sim.Content.Building("market").Market!;

    [Theory]
    [InlineData(AiLevel.Normal)]
    [InlineData(AiLevel.Hard)]
    public void ASmartComputerWithGoodsToSpareBuildsAMarketByItsTownHall(AiLevel level)
    {
        var (sim, hall) = Town(market: false);
        var ai = new AiPlayer(0, 1, level);
        Play(sim, ai, 150, () =>
        {
            hall.Stock[(int)Good.Wood] = Math.Max(hall.Stock[(int)Good.Wood], 800);
            hall.Stock[(int)Good.Stone] = Math.Max(hall.Stock[(int)Good.Stone], 600);
            hall.Stock[(int)Good.Food] = Math.Max(hall.Stock[(int)Good.Food], 600);
        });
        var market = Assert.Single(Markets(sim));
        Assert.True(market.Active, "the market is built");
        Assert.InRange(ai.MarketsLaid, 1, 3); // a site that would not fit is tried again
        long dx = market.X - hall.X, dz = market.Z - hall.Z;
        Assert.True(dx * dx + dz * dz <= 40L * 40, $"the market at {market.X},{market.Z} is by the town hall");
    }

    [Fact]
    public void WithoutABarracksOrGoodsToSpareItBuildsNone()
    {
        var (sim, hall) = Town(market: false, barracks: false);
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        Play(sim, ai, 30, () => hall.Stock[(int)Good.Wood] = Math.Max(hall.Stock[(int)Good.Wood], 800));
        Assert.Empty(Markets(sim));

        // A barracks, but not three times a market's price in hand.
        var (poor, poorHall) = Town(market: false);
        poorHall.Stock[(int)Good.Wood] = 100;
        poorHall.Stock[(int)Good.Stone] = 40;
        var poorAi = new AiPlayer(0, 1, AiLevel.Normal);
        Play(poor, poorAi, 10);
        Assert.Empty(Markets(poor));
    }

    [Fact]
    public void ItSellsAPileItHasNoUseForAndNeverBuysItBack()
    {
        var (sim, hall) = Town(market: true);
        hall.Stock[(int)Good.Wood] = 3000;
        hall.Stock[(int)Good.Food] = 1000;
        hall.Stock[(int)Good.Gold] = 0;
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        int least = 100;
        Play(sim, ai, 120, () => least = Math.Min(least, sim.Economy.PriceLevel(0, Good.Wood)));
        Assert.True(ai.LotsSold > 0, "it sells some of its wood");
        Assert.True(sim.Economy.Stock(0, Good.Gold) > 0, "for gold");
        Assert.True(least >= AiPlayer.SellLeast - Rules(sim).Step, $"not below {AiPlayer.SellLeast}% (went to {least}%)");
        Assert.DoesNotContain(ai.Journal, j => j.Text.StartsWith("buys"));
        Assert.True(sim.Economy.Stock(0, Good.Wood) >= AiPlayer.SurplusFrom, "it keeps a good stock of wood");
    }

    [Fact]
    public void ItBuysFoodWhenItRunsShortAndHasGold()
    {
        var (sim, hall) = Town(market: true);
        hall.Stock[(int)Good.Food] = 0;
        hall.Stock[(int)Good.Gold] = 300;
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        Play(sim, ai, 30);
        Assert.True(ai.LotsBought > 0, "it buys food");
        Assert.Contains(ai.Journal, j => j.Text.StartsWith("buys 50 food"));
        Assert.DoesNotContain(ai.Journal, j => j.Text.StartsWith("sells"));
        Assert.True(sim.Economy.Stock(0, Good.Gold) < 300, "paid for in gold");
    }

    [Fact]
    public void ClassicTradesNothing()
    {
        var (sim, hall) = Town(market: true);
        hall.Stock[(int)Good.Wood] = 3000;
        hall.Stock[(int)Good.Food] = 0;
        hall.Stock[(int)Good.Gold] = 300;
        var ai = new AiPlayer(0, 1, AiLevel.Classic);
        Play(sim, ai, 60);
        Assert.Equal(0, ai.LotsBought + ai.LotsSold);
        Assert.Equal(0, sim.Economy.LotsTraded);
        Assert.Single(Markets(sim));
    }

    // --- PickTrade, the choice of a lot --------------------------------------------------------------

    private static (int[] Stock, int[] Keep, int[] Levels, long[] Bought, long[] Sold) Books()
    {
        var levels = new int[Goods.Count];
        Array.Fill(levels, 100);
        var bought = new long[Goods.Count];
        var sold = new long[Goods.Count];
        Array.Fill(bought, -1_000_000);
        Array.Fill(sold, -1_000_000);
        return (new int[Goods.Count], new int[Goods.Count], levels, bought, sold);
    }

    private static MarketDef Def() => TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, 3)).Content.Building("market").Market!;

    [Fact]
    public void ItBuysWhatItIsShortestOnWithGoldItDoesNotKeep()
    {
        var m = Def();
        var (stock, keep, levels, bought, sold) = Books();
        keep[(int)Good.Stone] = 200; // saving up stone for something
        keep[(int)Good.Wood] = 60;
        stock[(int)Good.Gold] = 100;
        Assert.Equal((Good.Stone, true), AiPlayer.PickTrade(m, stock, keep, levels, bought, sold, 0));

        keep[(int)Good.Gold] = 95; // the gold is kept for something else
        Assert.Null(AiPlayer.PickTrade(m, stock, keep, levels, bought, sold, 0));
    }

    [Fact]
    public void ItBuysNothingDearOrJustSold()
    {
        var m = Def();
        var (stock, keep, levels, bought, sold) = Books();
        keep[(int)Good.Stone] = 200;
        stock[(int)Good.Gold] = 500;
        levels[(int)Good.Stone] = AiPlayer.BuyMost + 10;
        Assert.Null(AiPlayer.PickTrade(m, stock, keep, levels, bought, sold, 0));

        levels[(int)Good.Stone] = 100;
        sold[(int)Good.Stone] = 0;
        Assert.Null(AiPlayer.PickTrade(m, stock, keep, levels, bought, sold, AiPlayer.NoFlipTicks - 1));
        Assert.Equal((Good.Stone, true), AiPlayer.PickTrade(m, stock, keep, levels, bought, sold, AiPlayer.NoFlipTicks));
    }

    [Fact]
    public void ItSellsASurplusOnlyWhenTheGoldDoesSomething()
    {
        var m = Def();
        var (stock, keep, levels, bought, sold) = Books();
        stock[(int)Good.Wood] = 900;
        stock[(int)Good.Food] = 900;
        Assert.Null(AiPlayer.PickTrade(m, stock, keep, levels, bought, sold, 0)); // nothing wanted: it keeps its goods

        keep[(int)Good.Stone] = 100; // short on stone with no gold: it sells the dearer surplus
        Assert.Contains(AiPlayer.PickTrade(m, stock, keep, levels, bought, sold, 0)!.Value.Good, new[] { Good.Wood, Good.Food });
        Assert.False(AiPlayer.PickTrade(m, stock, keep, levels, bought, sold, 0)!.Value.Buy);

        // Not a good it bought lately, nor at a price run too low.
        bought[(int)Good.Wood] = 0;
        bought[(int)Good.Food] = 0;
        Assert.Null(AiPlayer.PickTrade(m, stock, keep, levels, bought, sold, 10));
        Array.Fill(bought, -1_000_000);
        levels[(int)Good.Wood] = levels[(int)Good.Food] = AiPlayer.SellLeast - 10;
        Assert.Null(AiPlayer.PickTrade(m, stock, keep, levels, bought, sold, 10));

        // A pile past HoardFrom is sold even with nothing to buy.
        var (s2, k2, l2, b2, d2) = Books();
        s2[(int)Good.Iron] = AiPlayer.HoardFrom + 50;
        s2[(int)Good.Wood] = AiPlayer.HoardFrom + 50;
        Assert.Equal((Good.Iron, false), AiPlayer.PickTrade(m, s2, k2, l2, b2, d2, 0)); // the dearer lot
    }

    [Fact]
    public void ItNeverSellsWhatItIsShortOn()
    {
        var m = Def();
        var (stock, keep, levels, bought, sold) = Books();
        stock[(int)Good.Wood] = 2000;
        keep[(int)Good.Wood] = 2100;
        levels[(int)Good.Wood] = AiPlayer.BuyMost + 10; // too dear to buy
        Assert.Null(AiPlayer.PickTrade(m, stock, keep, levels, bought, sold, 0));
    }
}
