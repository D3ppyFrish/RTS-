using Rts.Sim.Economy;

namespace Rts.Sim.Automation;

/// <summary>
/// Standing market orders (issue #433, issue #301's "the player decides where and why, automation decides how"): the
/// player sets, per good, a level to buy up to and a level to sell down to (<see cref="MarketOrderCommand"/>), and every
/// <see cref="MarketOrderTicks"/> their market trades on its own to keep the stock between them, through the same
/// <see cref="ExchangeCommand"/> a click on the market gives: at most one sale, then at most one purchase.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>How often a player's market orders trade (6 seconds, as computer players do).</summary>
    public const int MarketOrderTicks = 6 * Tps;
    /// <summary>A buy order buys only while the good's price level is at most this (percent of the usual).</summary>
    public const int OrderBuyCap = 150;
    /// <summary>A sell order sells only while the good's price level is at least this (percent of the usual).</summary>
    public const int OrderSellFloor = 80;

    private void StepMarketOrders()
    {
        long tick = _sim.Tick;
        for (int p = 0; p < Economy.PlayerCount; p++)
            if ((tick + p * 11) % MarketOrderTicks == 0 && Economy.HasMarketOrders(p)) MarketOrders(p);
    }

    /// <summary>The player's market that orders trade at: their finished one, not stalled, with the lowest id; null if none.</summary>
    internal Building? OrderMarket(int player)
    {
        Building? best = null;
        foreach (var b in Buildings.All)
        {
            if (b.Owner != player || b.Def.Market == null || !b.Active || Economy.Stalled(b)) continue;
            if (best == null || b.Id < best.Id) best = b;
        }
        return best;
    }

    private void MarketOrders(int player)
    {
        if (OrderMarket(player) is not { } market) return;
        var m = market.Def.Market!;
        var econ = Economy;

        // Sell a lot of the good furthest over its sell level that would still keep that level.
        Good? sell = null;
        int most = 0;
        foreach (var g in Goods.All)
        {
            int level = econ.SellOrder(player, g);
            if (level <= 0 || m.Prices[(int)g] == 0) continue;
            int over = econ.Stock(player, g) - m.Lot - level;
            if (over < 0 || econ.PriceLevel(player, g) < OrderSellFloor) continue;
            if (sell == null || over > most) (sell, most) = (g, over);
        }
        if (sell is { } s && econ.CheckExchange(player, market, s, buy: false) == ExchangeResult.Ok)
        {
            Issue(new ExchangeCommand(player, market.Id, s, Buy: false));
            econ.OrderLots++;
        }

        // Buy a lot of the good furthest under its buy level that the gold to keep allows.
        int keep = econ.BuyOrder(player, Good.Gold);
        Good? buy = null;
        int least = 0;
        foreach (var g in Goods.All)
        {
            int level = econ.BuyOrder(player, g);
            if (g == Good.Gold || level <= 0 || m.Prices[(int)g] == 0) continue;
            int under = level - econ.Stock(player, g);
            if (under <= 0 || econ.PriceLevel(player, g) > OrderBuyCap) continue;
            if (econ.Stock(player, Good.Gold) - econ.BuyPrice(player, m, g) < keep) continue;
            if (buy == null || under > least) (buy, least) = (g, under);
        }
        if (buy is { } b2 && econ.CheckExchange(player, market, b2, buy: true) == ExchangeResult.Ok)
        {
            Issue(new ExchangeCommand(player, market.Id, b2, Buy: true));
            econ.OrderLots++;
        }
    }
}
