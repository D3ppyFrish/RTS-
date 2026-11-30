using System;
using Rts.Sim.Economy;

namespace Rts.Sim.AI;

// Markets (see Economy.EconomySystem.Market.cs), at the smart levels (Easy and up). Once it has a finished barracks (its
// town is past the opening) and three times a market's price in hand (see Rich), it lays out one market by its town hall.
// With the market finished, every MarketTicks it trades at most one lot (see PickTrade):
// - it buys a lot of a good it is short on (it keeps more of it in hand for something it is saving up for than it has,
//   or its food is below FoodLow) with gold it does not keep for anything else, while that good's price level is at most
//   BuyMost;
// - it sells a lot of a good it has SurplusFrom more of than it keeps in hand, the dearest such lot first, while that
//   good's price level is at least SellLeast, and only when the gold does something: it is short on a good it has not
//   the gold to buy, it is short on gold itself, or the pile has grown past HoardFrom and lies idle.
// It never sells a good it is short on, and never trades a good back the other way within NoFlipTicks of trading it, so
// it does not buy and sell the same goods at a loss. Hard trades only while its town is calm. Classic never does.
public sealed partial class AiPlayer
{
    /// <summary>Ticks between its looks at its market (at most one lot each look).</summary>
    public const int MarketTicks = 6 * Tps;
    /// <summary>It buys a good only while that good's price level is at most this, in percent.</summary>
    public const int BuyMost = 150;
    /// <summary>It sells a good only while that good's price level is at least this, in percent.</summary>
    public const int SellLeast = 80;
    /// <summary>It sells only goods it has this many more of than it keeps in hand (on top of the lot it sells).</summary>
    public const int SurplusFrom = 600;
    /// <summary>A good piled up this far past what it keeps in hand is sold even with nothing to buy.</summary>
    public const int HoardFrom = 1500;
    /// <summary>Food below this counts as short, whatever it is saving for.</summary>
    public const int FoodLow = 100;
    /// <summary>Ticks after buying a good before it sells it, or after selling one before it buys it.</summary>
    public const int NoFlipTicks = 90 * Tps;

    private long _tradeAt;
    private readonly long[] _boughtAt = NeverTraded();
    private readonly long[] _soldAt = NeverTraded();

    private static long[] NeverTraded()
    {
        var a = new long[Goods.Count];
        Array.Fill(a, long.MinValue / 2);
        return a;
    }

    /// <summary>Markets it has laid out.</summary>
    public int MarketsLaid { get; private set; }
    /// <summary>Lots it has ordered bought at its market.</summary>
    public int LotsBought { get; private set; }
    /// <summary>Lots it has ordered sold at its market.</summary>
    public int LotsSold { get; private set; }

    /// <summary>The smart levels: a market by its town hall, and trading at it (see the top of this file).</summary>
    private void Market(Simulation sim, Building hall, bool calm, Action<Command> issue)
    {
        if (!Smart || !calm || !hall.Active) return;
        Building? market = null;
        bool barracks = false;
        foreach (var b in sim.Buildings.All)
        {
            if (b.Owner != Player) continue;
            if (b.Def.Market != null)
            {
                if (market == null || (b.Active && !market.Active)) market = b;
            }
            else if (IsBarracks(sim, b.Def) && b.Active) barracks = true;
        }
        if (market == null)
        {
            if (barracks) LayOutMarket(sim, hall, issue);
            return;
        }
        if (!market.Active || sim.Tick < _tradeAt) return;
        _tradeAt = sim.Tick + MarketTicks;
        var m = market.Def.Market!;
        var econ = sim.Economy;
        var stock = econ.Stockpile(Player);
        var levels = new int[Goods.Count];
        for (int g = 0; g < Goods.Count; g++) levels[g] = econ.PriceLevel(Player, (Good)g);
        var keep = (int[])_keep.Clone();
        if (keep[(int)Good.Food] < FoodLow) keep[(int)Good.Food] = FoodLow;
        var pick = PickTrade(m, stock, keep, levels, _boughtAt, _soldAt, sim.Tick);
        if (pick is not var (good, buy)) return;
        if (econ.CheckExchange(Player, market, good, buy) != ExchangeResult.Ok) return;
        int price = buy ? econ.BuyPrice(Player, m, good) : econ.SellPrice(Player, m, good);
        issue(new ExchangeCommand(Player, market.Id, good, buy));
        if (buy)
        {
            _keep[(int)Good.Gold] += price; // what is ordered after it this look does not count on the same gold
            _boughtAt[(int)good] = sim.Tick;
            LotsBought++;
            Note(sim, $"buys {m.Lot} {Goods.Name(good).ToLowerInvariant()} for {price} gold at its market");
        }
        else
        {
            _keep[(int)good] += m.Lot;
            _soldAt[(int)good] = sim.Tick;
            LotsSold++;
            Note(sim, $"sells {m.Lot} {Goods.Name(good).ToLowerInvariant()} for {price} gold at its market");
        }
    }

    /// <summary>One market by its town hall, once it has three times the price in hand.</summary>
    private void LayOutMarket(Simulation sim, Building hall, Action<Command> issue)
    {
        var def = FirstBuilding(sim, BuildingKind.Market);
        if (def == null || !Rich(sim, def.Cost)) return;
        int x, z;
        bool found = Hard
            ? Room(sim, def, Middle(hall), HardTownRadius, out x, out z)
            : sim.Automation.FindRoom(Player, def, Middle(hall).X, Middle(hall).Z, Automation.AutomationSystem.PlanRadius,
                out x, out z, (bx, bz) => SafeGround(sim, def, bx, bz));
        if (!found) return;
        issue(new BuildCommand(Player, Array.Empty<int>(), def.Id, x, z));
        if (Hard) Spend(def.Cost);
        MarketsLaid++;
        Note(sim, $"lays out a market at {x},{z}");
    }

    /// <summary>
    /// The one lot it trades now, or null (see the top of this file): <paramref name="stock"/>, <paramref name="keep"/>
    /// (what it keeps in hand) and <paramref name="levels"/> (its price levels, in percent) by <see cref="Good"/>;
    /// <paramref name="boughtAt"/> and <paramref name="soldAt"/> the ticks it last bought and sold each good.
    /// </summary>
    public static (Good Good, bool Buy)? PickTrade(MarketDef m, int[] stock, int[] keep, int[] levels,
        long[] boughtAt, long[] soldAt, long tick)
    {
        int gold = (int)Good.Gold;
        int spare = stock[gold] - keep[gold];

        // What it is short on: the good it lacks the most lots of.
        int shortGood = -1, shortLots = 0;
        for (int g = 0; g < Goods.Count; g++)
        {
            if (g == gold || m.Prices[g] == 0 || keep[g] <= stock[g]) continue;
            int lots = (keep[g] - stock[g] + m.Lot - 1) / m.Lot;
            if (lots > shortLots)
            {
                shortLots = lots;
                shortGood = g;
            }
        }
        bool cannotPay = false;
        if (shortGood >= 0)
        {
            int price = Price(m, levels[shortGood], buy: true, shortGood);
            if (levels[shortGood] <= BuyMost && tick - soldAt[shortGood] >= NoFlipTicks)
            {
                if (spare >= price) return ((Good)shortGood, true);
                cannotPay = true;
            }
        }
        bool needGold = cannotPay || keep[gold] > stock[gold];

        // What it has too much of: the dearest lot it can spare.
        int sellGood = -1, best = 0;
        for (int g = 0; g < Goods.Count; g++)
        {
            if (g == gold || m.Prices[g] == 0 || keep[g] > stock[g]) continue;
            int over = stock[g] - keep[g];
            if (over < SurplusFrom + m.Lot || levels[g] < SellLeast || tick - boughtAt[g] < NoFlipTicks) continue;
            if (!needGold && over < HoardFrom) continue;
            int price = Price(m, levels[g], buy: false, g);
            if (price <= best) continue;
            best = price;
            sellGood = g;
        }
        return sellGood >= 0 ? ((Good)sellGood, false) : null;
    }

    /// <summary>Gold for a lot of the good at the price level (as <see cref="EconomySystem.BuyPrice"/> and <see cref="EconomySystem.SellPrice"/> work it out).</summary>
    private static int Price(MarketDef m, int level, bool buy, int good) =>
        buy ? Math.Max(1, (m.Prices[good] * level + 99) / 100) : Math.Max(1, m.Prices[good] * level * m.SellPercent / 10000);
}
