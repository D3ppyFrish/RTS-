using System;
using Rts.Sim.Units;

namespace Rts.Sim.Economy;

/// <summary>
/// Caravans trading with city-states (see <see cref="CityStateSystem"/>). A caravan on the
/// <see cref="UnitJob.Trade"/> job goes round: it fetches a load of the good the town buys from its owner's
/// storage nearest the town that holds a whole load (<see cref="JobPhase.Fetch"/>), carries it to the market
/// (<see cref="JobPhase.ToWork"/>), sells it there for the good the town sells, and carries that to the
/// storage nearest the market (<see cref="JobPhase.ToStore"/>). With no load to be had it waits and looks
/// again. It keeps going until given another order.
/// </summary>
public sealed partial class EconomySystem
{
    /// <summary>
    /// An automatic caravan (see <c>AutomationSystem.Caravans.cs</c>) takes no load that would leave its player with
    /// less than this much of the good: it waits instead, so trade never empties the town.
    /// </summary>
    public const int CaravanReserve = 100;

    /// <summary>True if the player can spare a load of the good for an automatic caravan: a whole load and <see cref="CaravanReserve"/> besides (or the player's reserve of it, if more: see <see cref="ReserveCommand"/>).</summary>
    public bool CanSpare(int player, Good good, int load) => Stock(player, good) >= load + Math.Max(CaravanReserve, Reserve(player, good));

    /// <summary>True if unit i may take a load of the good: any caravan sent by hand, an automatic one only from what its player can spare.</summary>
    private bool MayLoad(int i, Good good, int load) => !U.Auto[i] || CanSpare(U.Owner[i], good, load);

    /// <summary>
    /// Caravan or cart i was robbed bare by bandits (see MonsterSystem.Bandits.cs): it carries nothing now, so a caravan on a
    /// route fetches a new load before it trades again (and earns nothing for the load it lost).
    /// </summary>
    internal void Robbed(int i)
    {
        var u = U;
        u.CarryAmount[i] = 0;
        u.JobX[i] = 0;
        if (u.Job[i] == UnitJob.Trade && _sim.Cities.Get(u.JobTarget[i]) is { } town) DecideTrade(i, town);
        else if (u.Job[i] == UnitJob.Market && PartnerHall(u.Owner[i], u.JobTarget[i]) is { } hall) DecideMarket(i, hall);
    }

    /// <summary>Unit i takes what it carries to the storage building, then stops (a city-state's tribute caravan).</summary>
    internal void Deliver(int i, Building store)
    {
        StartJob(i, UnitJob.Deliver, 0);
        U.JobStore[i] = store.Id;
        SetPhase(i, JobPhase.ToStore);
    }

    /// <summary>The caravans among the command's units start trading with the town (those already trading there carry on).</summary>
    internal void Apply(TradeCommand c)
    {
        if (_sim.Cities.Get(c.City) is not { } town) return;
        foreach (int i in OwnedUnits(c))
        {
            if (!Content.Units[U.Def[i]].IsTrader) continue;
            if (U.Job[i] == UnitJob.Trade && U.JobTarget[i] == town.Id) continue;
            StartJob(i, UnitJob.Trade, town.Id);
            DecideTrade(i, town);
        }
    }

    private void StepTrade(int i)
    {
        var u = U;
        if (_sim.Cities.Get(u.JobTarget[i]) is not { } town)
        {
            EndJob(i);
            return;
        }
        switch (u.Phase[i])
        {
            case JobPhase.Fetch:
                StepLoad(i, town);
                return;
            case JobPhase.ToStore:
                if (StepToStore(i)) DecideTrade(i, town);
                return;
            case JobPhase.Wait:
                if (--u.JobTimer[i] <= 0) DecideTrade(i, town);
                return;
            case JobPhase.ToWork:
                switch (Approach(i, AtTown(i, town)))
                {
                    case Travel.Arrived:
                        Sell(i, town);
                        return;
                    case Travel.NeedSpot:
                        if (_sim.Cities.TradeSpot(town, out int tx, out int ty, out int tz)) _sim.SendUnit(i, tx, tz, ty);
                        else Wait(i);
                        return;
                    case Travel.Failed:
                        Wait(i);
                        return;
                }
                return;
            default:
                DecideTrade(i, town);
                return;
        }
    }

    /// <summary>
    /// What the caravan does next: take a load it carries (loaded on this trip) to the town, unload anything
    /// else it carries, or fetch a load; it waits if no storage of its owner's holds a whole load.
    /// </summary>
    private void DecideTrade(int i, CityState town)
    {
        var u = U;
        var def = town.Def;
        if (u.JobX[i] > 0 && u.CarryAmount[i] >= def.Load && (u.Carry[i] == def.Buys || town.Wants(u.Carry[i])))
        {
            SetPhase(i, JobPhase.ToWork);
            return;
        }
        if (u.CarryAmount[i] > 0)
        {
            GoToStorage(i);
            return;
        }
        var good = LoadFor(i, town);
        var store = MayLoad(i, good, def.Load) ? StorageHolding(u.Owner[i], good, def.Load, town.X, town.Z) : null;
        if (store == null)
        {
            Wait(i);
            return;
        }
        u.JobStore[i] = store.Id;
        SetPhase(i, JobPhase.Fetch);
    }

    /// <summary>
    /// The good caravan i takes to the town on its next trip: the town's open order's good (see
    /// <c>CityStateSystem.Orders.cs</c>) while its player can spare a load of it (<see cref="CanSpare"/>, sent by hand
    /// or not) and has not brought the whole order, counting loads already on the way; otherwise what the town buys.
    /// </summary>
    public Good LoadFor(int i, CityState town)
    {
        var def = town.Def;
        if (!town.HasOrder) return def.Buys;
        var want = town.Want;
        int owner = U.Owner[i];
        if (!CanSpare(owner, want.Good, def.Load) || StorageHolding(owner, want.Good, def.Load, town.X, town.Z) == null) return def.Buys;
        return town.BroughtBy(owner) + OrderOnTheWay(owner, town, i) < want.Amount ? want.Good : def.Buys;
    }

    /// <summary>How much of the town's ordered good the player's caravans (other than unit <paramref name="except"/>) are carrying there now.</summary>
    public int OrderOnTheWay(int player, CityState town, int except = -1)
    {
        var u = U;
        var good = town.Want.Good;
        int n = 0;
        for (int k = 0; k < u.Count; k++)
            if (k != except && u.Owner[k] == player && u.Job[k] == UnitJob.Trade && u.JobTarget[k] == town.Id && u.Carry[k] == good && u.JobX[k] > 0)
                n += u.CarryAmount[k];
        return n;
    }

    /// <summary>Walks to storage <see cref="UnitStore.JobStore"/> and takes a load there, noting the route's length.</summary>
    private void StepLoad(int i, CityState town)
    {
        var u = U;
        var def = town.Def;
        var good = LoadFor(i, town);
        var s = Buildings.Get(u.JobStore[i]);
        if (s == null || s.Owner != u.Owner[i] || !s.Active || !s.Def.Storage || s.Stock[(int)good] < def.Load || !MayLoad(i, good, def.Load))
        {
            DecideTrade(i, town);
            return;
        }
        switch (Approach(i, AtBuilding(i, s)))
        {
            case Travel.Arrived:
                s.Stock[(int)good] -= def.Load;
                u.Carry[i] = good;
                u.CarryAmount[i] = def.Load;
                u.JobX[i] = Math.Max(1, CityStateSystem.Route(s, town));
                SetPhase(i, JobPhase.ToWork);
                return;
            case Travel.NeedSpot:
                if (AccessSpot(s, out int x, out int z, out int y)) _sim.SendUnit(i, x, z, y);
                else Wait(i);
                return;
            case Travel.Failed:
                Wait(i);
                return;
        }
    }

    /// <summary>
    /// At the market: the load is sold for the town's good (more for its holder), and the caravan heads home. A load of
    /// the ordered good counts toward the town's order too; one of a good the town no longer wants goes home unsold.
    /// </summary>
    private void Sell(int i, CityState town)
    {
        var u = U;
        int owner = u.Owner[i], route = u.JobX[i];
        if (u.Carry[i] != town.Def.Buys && !_sim.Cities.Bring(town, owner, u.Carry[i], u.CarryAmount[i]))
        {
            GoToStorage(i);
            return;
        }
        int gain = _sim.Cities.Earnings(town, owner, route);
        Player(owner).Spent[(int)u.Carry[i]] += u.CarryAmount[i];
        u.Carry[i] = town.Def.Sells;
        u.CarryAmount[i] = gain;
        if (gain > 0) GoToStorage(i);
        else DecideTrade(i, town);
    }

    /// <summary>True if unit i is near enough the town's market to trade: within <see cref="CityStateSystem.TradeReach"/> columns and levels.</summary>
    public bool AtTown(int i, CityState town)
    {
        var u = U;
        int d = Math.Max(Math.Abs(u.X[i].FloorToInt() - town.X), Math.Abs(u.Z[i].FloorToInt() - town.Z));
        return d <= CityStateSystem.TradeReach && Math.Abs(u.Y[i] - town.Y) <= CityStateSystem.TradeReach;
    }

    /// <summary>
    /// The player's finished storage building nearest to column (x, z) (by straight line, then id) holding at
    /// least <paramref name="amount"/> of the good; null if there is none.
    /// </summary>
    public Building? StorageHolding(int player, Good good, int amount, int x, int z)
    {
        Building? best = null;
        long bestD = long.MaxValue;
        foreach (var b in Buildings.All)
        {
            if (b.Owner != player || !b.Active || !b.Def.Storage || b.Stock[(int)good] < amount) continue;
            long d = b.CentreDistance2(x, z);
            if (d >= bestD) continue;
            bestD = d;
            best = b;
        }
        return best;
    }

    // --- Market trips: trading at a deal partner's town hall (see TradeDealSystem) ---------------------------

    /// <summary>The town hall a caravan of the player's may trade at: a finished town hall of a trade partner's; null if not.</summary>
    public Building? PartnerHall(int player, int hall) =>
        Buildings.Get(hall) is { Active: true, Planned: false } b && b.Def.Kind == BuildingKind.TownHall && _sim.Deals.Partners(player, b.Owner)
            ? b : null;

    /// <summary>The caravans among the command's units start trading at the partner's town hall (those already trading there carry on).</summary>
    internal void Apply(MarketCommand c)
    {
        if (PartnerHall(c.PlayerId, c.Hall) is not { } hall) return;
        foreach (int i in OwnedUnits(c))
        {
            if (!Content.Units[U.Def[i]].IsTrader) continue;
            if (U.Job[i] == UnitJob.Market && U.JobTarget[i] == hall.Id) continue;
            StartJob(i, UnitJob.Market, hall.Id);
            DecideMarket(i, hall);
        }
    }

    private void StepMarket(int i)
    {
        var u = U;
        var hall = PartnerHall(u.Owner[i], u.JobTarget[i]);
        if (hall == null)
        {
            // The deal is over or the hall is gone: gold already bought still goes home, a load not yet sold too.
            if (u.CarryAmount[i] == 0) EndJob(i);
            else if (u.Phase[i] != JobPhase.ToStore) GoToStorage(i);
            else if (StepToStore(i)) EndJob(i);
            return;
        }
        switch (u.Phase[i])
        {
            case JobPhase.Fetch:
                StepMarketLoad(i, hall);
                return;
            case JobPhase.ToStore:
                if (StepToStore(i)) DecideMarket(i, hall);
                return;
            case JobPhase.Wait:
                if (--u.JobTimer[i] <= 0) DecideMarket(i, hall);
                return;
            case JobPhase.ToWork:
                switch (Approach(i, AtBuilding(i, hall)))
                {
                    case Travel.Arrived:
                        SellAt(i, hall);
                        return;
                    case Travel.NeedSpot:
                        if (AccessSpot(hall, out int x, out int z, out int y)) _sim.SendUnit(i, x, z, y);
                        else Wait(i);
                        return;
                    case Travel.Failed:
                        Wait(i);
                        return;
                }
                return;
            default:
                DecideMarket(i, hall);
                return;
        }
    }

    /// <summary>As <see cref="DecideTrade"/>, for a trip to a partner's town hall with a load of food.</summary>
    private void DecideMarket(int i, Building hall)
    {
        var u = U;
        if (u.Carry[i] == Good.Food && u.CarryAmount[i] >= TradeDealSystem.Load && u.JobX[i] > 0)
        {
            SetPhase(i, JobPhase.ToWork);
            return;
        }
        if (u.CarryAmount[i] > 0)
        {
            GoToStorage(i);
            return;
        }
        var store = MayLoad(i, Good.Food, TradeDealSystem.Load) ? StorageHolding(u.Owner[i], Good.Food, TradeDealSystem.Load, hall.X, hall.Z) : null;
        if (store == null)
        {
            Wait(i);
            return;
        }
        u.JobStore[i] = store.Id;
        SetPhase(i, JobPhase.Fetch);
    }

    private void StepMarketLoad(int i, Building hall)
    {
        var u = U;
        var s = Buildings.Get(u.JobStore[i]);
        if (s == null || s.Owner != u.Owner[i] || !s.Active || !s.Def.Storage || s.Stock[(int)Good.Food] < TradeDealSystem.Load
            || !MayLoad(i, Good.Food, TradeDealSystem.Load))
        {
            DecideMarket(i, hall);
            return;
        }
        switch (Approach(i, AtBuilding(i, s)))
        {
            case Travel.Arrived:
                s.Stock[(int)Good.Food] -= TradeDealSystem.Load;
                u.Carry[i] = Good.Food;
                u.CarryAmount[i] = TradeDealSystem.Load;
                u.JobX[i] = Math.Max(1, MarketRoute(s, hall));
                SetPhase(i, JobPhase.ToWork);
                return;
            case Travel.NeedSpot:
                if (AccessSpot(s, out int x, out int z, out int y)) _sim.SendUnit(i, x, z, y);
                else Wait(i);
                return;
            case Travel.Failed:
                Wait(i);
                return;
        }
    }

    /// <summary>
    /// At the partner's hall: the food goes into the hall's stock (the partner's to keep), and the caravan takes
    /// gold home for it (see <see cref="TradeDealSystem.Earnings"/>), so both sides gain.
    /// </summary>
    private void SellAt(int i, Building hall)
    {
        var u = U;
        int owner = u.Owner[i];
        int gain = TradeDealSystem.Earnings(u.JobX[i]);
        Player(owner).Spent[(int)Good.Food] += u.CarryAmount[i];
        hall.Stock[(int)Good.Food] += u.CarryAmount[i];
        u.Carry[i] = Good.Gold;
        u.CarryAmount[i] = gain;
        if (gain > 0) GoToStorage(i);
        else DecideMarket(i, hall);
    }

    /// <summary>The length of a market route from the storage building to the hall: the straight-line distance between their middles.</summary>
    public static int MarketRoute(Building store, Building hall) =>
        (int)(IntMath.ISqrt(store.CentreDistance2(hall.X + hall.Def.SizeX / 2, hall.Z + hall.Def.SizeZ / 2)) / 2);
}
