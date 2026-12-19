using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Automation;

/// <summary>
/// Automatic caravans (#393, issue #301's "caravans run themselves"): an idle one picks a trade route on its own.
/// It looks at every place it may trade (a city-state town not held by an enemy of its player nor at feud with
/// them, and a trade deal partner's finished town hall far enough off to pay) for which its player can spare a
/// load (<see cref="EconomySystem.CaravanReserve"/>). Of those it takes the one with the fewest of its player's
/// caravans already trading there, so caravans spread over the routes; ties go to the shortest route, then to
/// towns before halls, then to the lowest id. A town with an open order it can bring the good for (see
/// <c>CityStateSystem.Orders.cs</c>) comes before all of those. With nowhere to go it looks again a second later.
/// </summary>
public sealed partial class AutomationSystem
{
    private Command? CaravanJob(int i, int[] me)
    {
        var u = U;
        int owner = u.Owner[i];
        var cities = _sim.Cities;

        int bestKind = -1, bestId = 0, bestCount = 0, bestRoute = 0, bestOrder = 0;
        void Consider(int kind, int id, int route, bool order = false)
        {
            int count = Trading(owner, kind == 0 ? UnitJob.Trade : UnitJob.Market, id, u.Id[i]);
            int o = order ? 0 : 1;
            if (bestKind >= 0 && (o, count, route, kind, id).CompareTo((bestOrder, bestCount, bestRoute, bestKind, bestId)) >= 0) return;
            (bestKind, bestId, bestCount, bestRoute, bestOrder) = (kind, id, count, route, o);
        }

        foreach (var town in cities.Towns)
        {
            if (!OpenTo(town, owner)) continue;
            var def = town.Def;
            var good = Economy.LoadFor(i, town);
            if (!Economy.CanSpare(owner, good, def.Load)) continue;
            if (Economy.StorageHolding(owner, good, def.Load, town.X, town.Z) is not { } store) continue;
            int route = CityStateSystem.Route(store, town);
            bool order = good != def.Buys;
            if (!order && cities.Earnings(town, owner, route) <= 0) continue;
            Consider(0, town.Id, route, order);
        }

        if (Economy.CanSpare(owner, Good.Food, TradeDealSystem.Load))
            foreach (var b in Buildings.All)
            {
                if (b.Owner == owner || Economy.PartnerHall(owner, b.Id) is not { } hall) continue;
                if (Economy.StorageHolding(owner, Good.Food, TradeDealSystem.Load, hall.X, hall.Z) is not { } store) continue;
                int route = EconomySystem.MarketRoute(store, hall);
                if (TradeDealSystem.Earnings(route) <= 0) continue;
                Consider(1, hall.Id, route);
            }

        return bestKind switch
        {
            0 => new TradeCommand(owner, me, bestId),
            1 => new MarketCommand(owner, me, bestId),
            _ => null,
        };
    }

    /// <summary>
    /// True if the player's caravans may be sent to trade at the town: no enemy of theirs holds it (its guards
    /// would fight them) and it has no feud with them.
    /// </summary>
    private bool OpenTo(CityState town, int player) =>
        (town.Holder < 0 || town.Holder == player || !_sim.Truces.Hostile(town.Holder, player)) && town.FeudWith(player) == 0;

    /// <summary>The player's caravans, other than unit <paramref name="except"/>, on the job at that place.</summary>
    private int Trading(int player, UnitJob job, int target, int except)
    {
        var u = U;
        int n = 0;
        for (int k = 0; k < u.Count; k++)
            if (u.Owner[k] == player && u.Job[k] == job && u.JobTarget[k] == target && u.Id[k] != except) n++;
        return n;
    }
}
