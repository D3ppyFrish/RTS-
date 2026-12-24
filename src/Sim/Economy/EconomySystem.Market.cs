using System;
using Rts.Sim.Content;

namespace Rts.Sim.Economy;

/// <summary>
/// Markets (every faction, no tech; see <see cref="BuildingKind.Market"/>): a player with a finished market trades goods
/// for gold there a lot at a time (<see cref="ExchangeCommand"/>). Buying takes the gold from their storage nearest the
/// market and puts the lot in it; selling takes the lot and puts the gold there. Each player has a price level per good
/// (in percent, 100 to start) shared by all their markets: buying a lot raises it, selling one lowers it, and with time it
/// settles back (see <see cref="MarketDef"/>). A lot sells for less than it costs, so trading back and forth only loses.
/// </summary>
public sealed partial class EconomySystem
{
    /// <summary>The first market in the content (whose settling every player's price levels follow); null if there is none.</summary>
    private MarketDef? _marketDef;
    private bool _marketLooked;

    private MarketDef? MarketRules
    {
        get
        {
            if (_marketLooked) return _marketDef;
            _marketLooked = true;
            foreach (var d in Content.Buildings)
                if (d.Market != null) return _marketDef = d.Market;
            return null;
        }
    }

    /// <summary>The player's price level for a good, in percent (100 until they first trade it).</summary>
    public int PriceLevel(int player, Good good)
    {
        var levels = Player(player).PriceLevels;
        return levels[(int)good];
    }

    /// <summary>Gold one lot of the good costs the player at the market now; 0 if the market does not trade it.</summary>
    public int BuyPrice(int player, MarketDef market, Good good)
    {
        int basePrice = market.Prices[(int)good];
        if (basePrice == 0) return 0;
        return Math.Max(1, (basePrice * PriceLevel(player, good) + 99) / 100);
    }

    /// <summary>Gold one lot of the good sells for at the market now; 0 if the market does not trade it.</summary>
    public int SellPrice(int player, MarketDef market, Good good)
    {
        int basePrice = market.Prices[(int)good];
        if (basePrice == 0) return 0;
        return Math.Max(1, basePrice * PriceLevel(player, good) * market.SellPercent / 10000);
    }

    /// <summary>
    /// Gold a lot of the good sells for at this market now: its owner's price, and more in a Trade town
    /// (EconomySystem.Specialities.cs), but always less than buying the lot back after the sale would cost, so trading
    /// back and forth still only loses.
    /// </summary>
    public int SellPriceAt(Building market, Good good)
    {
        if (market.Def.Market is not { } m) return 0;
        int price = SellPrice(market.Owner, m, good);
        if (market.TownBonus <= 0 || price == 0) return price;
        int after = Math.Max(m.Least, PriceLevel(market.Owner, good) - m.Step); // the price level once it is sold
        int buyBack = Math.Max(1, (m.Prices[(int)good] * after + 99) / 100);
        return Math.Max(price, Math.Min(price * (100 + market.TownBonus) / 100, buyBack - 1));
    }

    /// <summary>Why a trade cannot be made now, or <see cref="ExchangeResult.Ok"/>.</summary>
    public ExchangeResult CheckExchange(int player, Building? market, Good good, bool buy)
    {
        if (market == null || market.Owner != player || market.Def.Market is not { } m) return ExchangeResult.NoMarket;
        if (!market.Active) return ExchangeResult.NotFinished;
        if (Stalled(market)) return ExchangeResult.Sabotaged;
        if (m.Prices[(int)good] == 0) return ExchangeResult.NotTraded;
        if (buy) return Stock(player, Good.Gold) >= BuyPrice(player, m, good) ? ExchangeResult.Ok : ExchangeResult.NoGold;
        return Stock(player, good) >= m.Lot ? ExchangeResult.Ok : ExchangeResult.NoGoods;
    }

    /// <summary>Lots traded at markets, all players (for tests and the screenshot scripts).</summary>
    public int LotsTraded { get; private set; }

    /// <summary>The player buys or sells lots of a good at their market, one lot at a time at the price of the moment, while they can.</summary>
    internal void Apply(ExchangeCommand c)
    {
        var market = Buildings.Get(c.Building);
        int lots = Math.Clamp(c.Lots, 1, ExchangeCommand.MaxLots);
        for (int n = 0; n < lots; n++)
        {
            if (CheckExchange(c.PlayerId, market, c.Good, c.Buy) != ExchangeResult.Ok) return;
            var m = market!.Def.Market!;
            var p = Player(c.PlayerId);
            int cx = market.X + market.Def.SizeX / 2, cz = market.Z + market.Def.SizeZ / 2;
            if (c.Buy)
            {
                int price = BuyPrice(c.PlayerId, m, c.Good);
                Take(c.PlayerId, Good.Gold, price, (cx, cz));
                p.Spent[(int)Good.Gold] += price;
                NearestStorage(c.PlayerId, cx, cz)!.Stock[(int)c.Good] += m.Lot;
                p.PriceLevels[(int)c.Good] = Math.Min(m.Most, p.PriceLevels[(int)c.Good] + m.Step);
            }
            else
            {
                int price = SellPriceAt(market, c.Good);
                Take(c.PlayerId, c.Good, m.Lot, (cx, cz));
                NearestStorage(c.PlayerId, cx, cz)!.Stock[(int)Good.Gold] += price;
                p.PriceLevels[(int)c.Good] = Math.Max(m.Least, p.PriceLevels[(int)c.Good] - m.Step);
            }
            LotsTraded++;
            market.TownWork += TradeLotWork; // toward a Trade town (EconomySystem.Specialities.cs)
        }
    }

    /// <summary>
    /// Sets the player's standing market order for a good (issue #433): levels clamped to 0 to
    /// <see cref="MarketOrderCommand.Most"/>, and a sell level under the buy level raised to it, so an order never buys
    /// a good back that it sold. Gold takes only the gold to keep, and a good the market does not trade takes no order.
    /// </summary>
    internal void Apply(MarketOrderCommand c)
    {
        if (!HasPlayer(c.PlayerId) || (uint)c.Good >= Goods.Count) return;
        var p = Player(c.PlayerId);
        int buy = Math.Clamp(c.BuyBelow, 0, MarketOrderCommand.Most);
        int sell = Math.Clamp(c.SellAbove, 0, MarketOrderCommand.Most);
        if (c.Good == Good.Gold) sell = 0;
        else if (MarketRules is not { } m || m.Prices[(int)c.Good] == 0) buy = sell = 0;
        if (sell > 0 && sell < buy) sell = buy;
        p.BuyBelow[(int)c.Good] = buy;
        p.SellAbove[(int)c.Good] = sell;
    }

    /// <summary>True if the player has any standing market order to buy or sell (the gold to keep alone is none).</summary>
    public bool HasMarketOrders(int player)
    {
        var p = Player(player);
        for (int g = 0; g < Goods.Count; g++)
            if (g != (int)Good.Gold && (p.BuyBelow[g] > 0 || p.SellAbove[g] > 0)) return true;
        return false;
    }

    /// <summary>The player's buy level for a good (for gold, the gold buy orders keep); 0 for no order.</summary>
    public int BuyOrder(int player, Good good) => Player(player).BuyBelow[(int)good];

    /// <summary>The player's sell level for a good; 0 for no order.</summary>
    public int SellOrder(int player, Good good) => Player(player).SellAbove[(int)good];

    /// <summary>Lots traded by standing market orders, all players (for tests and the screenshot scripts).</summary>
    public int OrderLots { get; internal set; }

    /// <summary>Every settling time, each player's price levels move a step back toward 100.</summary>
    private void SettlePrices()
    {
        if (MarketRules is not { } m || _sim.Tick == 0 || _sim.Tick % m.SettleTicks != 0) return;
        foreach (var p in _players)
        {
            var levels = p.PriceLevels;
            for (int g = 0; g < levels.Length; g++)
            {
                if (levels[g] > 100) levels[g] = Math.Max(100, levels[g] - m.Step);
                else if (levels[g] < 100) levels[g] = Math.Min(100, levels[g] + m.Step);
            }
        }
    }

    private void MixMarkets(ref ulong h)
    {
        foreach (var p in _players)
            foreach (int level in p.PriceLevels)
                h = (h ^ (ulong)level) * 1099511628211UL;
        h = (h ^ (ulong)LotsTraded) * 1099511628211UL;
        // Standing orders (issue #433), mixed only where set so games without them hash as before.
        for (int pl = 0; pl < _players.Count; pl++)
        {
            var p = _players[pl];
            for (int g = 0; g < Goods.Count; g++)
            {
                if (p.BuyBelow[g] == 0 && p.SellAbove[g] == 0) continue;
                h = (h ^ (ulong)(pl * 64 + g)) * 1099511628211UL;
                h = (h ^ (ulong)p.BuyBelow[g]) * 1099511628211UL;
                h = (h ^ (ulong)p.SellAbove[g]) * 1099511628211UL;
            }
        }
    }
}

/// <summary>Whether a market trade can be made (see <see cref="EconomySystem.CheckExchange"/>).</summary>
public enum ExchangeResult : byte
{
    Ok,
    /// <summary>The building is not a market of the player's.</summary>
    NoMarket,
    /// <summary>The market is still being built.</summary>
    NotFinished,
    /// <summary>Saboteurs have stalled it (see <c>EconomySystem.Sabotage.cs</c>).</summary>
    Sabotaged,
    /// <summary>The market does not trade that good.</summary>
    NotTraded,
    /// <summary>Not enough gold in storage for a lot.</summary>
    NoGold,
    /// <summary>Not a whole lot of the good in storage.</summary>
    NoGoods,
}
