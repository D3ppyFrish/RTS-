using System;
using Rts.Sim.Content;

namespace Rts.Sim.Economy;

public sealed partial class CityState
{
    /// <summary>The town's open order (an index into <see cref="CityStateDef.Wants"/>), or -1 while it has none.</summary>
    public int Order { get; internal set; } = -1;
    /// <summary>While an order is open, ticks left before it runs out; while none is, ticks until the next is posted.</summary>
    public int OrderTimer { get; internal set; }
    /// <summary>How many orders the town has posted this match (it picks the next one by this).</summary>
    public int OrdersPosted { get; internal set; }
    /// <summary>How much of the open order each player's caravans have brought so far.</summary>
    internal readonly int[] Brought = new int[Simulation.WildPlayer];

    /// <summary>True while the town has an open order.</summary>
    public bool HasOrder => Order >= 0;
    /// <summary>The open order (meaningless while <see cref="HasOrder"/> is false).</summary>
    public TownWant Want => HasOrder ? Def.Wants[Order] : default;
    /// <summary>How much of the open order the player's caravans have brought so far.</summary>
    public int BroughtBy(int player) => player >= 0 && player < Brought.Length ? Brought[player] : 0;
    /// <summary>True if the town has an open order for this good.</summary>
    public bool Wants(Good good) => HasOrder && Want.Good == good;
}

/// <summary>
/// Town orders: every <see cref="CityStateDef.OrderEveryTicks"/> a city-state's merchants post an order for one of
/// their <see cref="CityStateDef.Wants"/> (a good, an amount and a reward in gold), the first of each town
/// <see cref="OrderStagger"/> after the one before it in data order; every player still in the match with a caravan
/// is told. Those who brought some are told when it is filled (and by whom) or runs out. Caravans trading at the town bring the ordered good instead of the one the town usually buys, a load at a
/// time, while their player can spare it (<see cref="EconomySystem.CaravanReserve"/> kept back, sent by hand or not)
/// and has not brought (or got on the way) the whole order yet. Each load is paid for at the market as usual. The first
/// player whose caravans have brought the whole amount gets the reward in gold at their storage nearest the market, and
/// the order closes for everyone; the others' loads were still paid for. An order not filled within
/// <see cref="CityStateDef.OrderTicks"/> runs out. Either way the next is posted <see cref="CityStateDef.OrderEveryTicks"/>
/// later. Nothing is posted once the match is over. Anyone's caravans may fill an order, whoever holds the town.
/// </summary>
public sealed partial class CityStateSystem
{
    /// <summary>Ticks between one city-state's first order and the next's (by data order), so the towns do not all post at once.</summary>
    public const int OrderStagger = 30 * Simulation.TicksPerSecond;

    /// <summary>
    /// True if the player is told of orders: still in the match and with a caravan of their own, not a town's tribute caravan (anyone else can still
    /// see the order on the town's panel).
    /// </summary>
    private bool HearsOfOrders(int player)
    {
        if (!_sim.Match.InPlay(player)) return false;
        var u = U;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == player && u.Town[i] == 0 && _sim.Content.Units[u.Def[i]].IsTrader) return true;
        return false;
    }

    private void StepOrder(CityState town)
    {
        var def = town.Def;
        if (def.Wants.Count == 0) return;
        if (--town.OrderTimer > 0) return;
        if (town.HasOrder)
        {
            for (int p = 0; p < Simulation.WildPlayer; p++)
                if (town.Brought[p] > 0) _sim.Events.OrderLapsed(town, p);
            CloseOrder(town);
            return;
        }
        if (_sim.Match.Over)
        {
            town.OrderTimer = def.OrderEveryTicks;
            return;
        }
        town.Order = PickOrder(town);
        town.OrderTimer = def.OrderTicks;
        town.OrdersPosted++;
        Array.Clear(town.Brought);
        foreach (int p in _sim.Match.Players)
            if (HearsOfOrders(p)) _sim.Events.OrderPosted(town, p);
    }

    /// <summary>Which of its wants the town orders next: picked from the match seed, the town and how many it has posted, never the same twice running when it has others.</summary>
    private int PickOrder(CityState town)
    {
        int n = town.Def.Wants.Count;
        ulong h = _sim.Seed ^ ((ulong)town.Id * 0x9E3779B97F4A7C15UL) ^ ((ulong)(town.OrdersPosted + 1) * 0xBF58476D1CE4E5B9UL);
        h = (h ^ (h >> 30)) * 0xBF58476D1CE4E5B9UL;
        h = (h ^ (h >> 27)) * 0x94D049BB133111EBUL;
        h ^= h >> 31;
        if (n == 1) return 0;
        int last = town.LastOrder;
        int pick = (int)(h % (ulong)(last >= 0 ? n - 1 : n));
        return last >= 0 && pick >= last ? pick + 1 : pick;
    }

    private void CloseOrder(CityState town)
    {
        town.LastOrder = town.Order;
        town.Order = -1;
        town.OrderTimer = town.Def.OrderEveryTicks;
        Array.Clear(town.Brought);
    }

    /// <summary>
    /// A caravan of the player's brought a load of the ordered good to the market: it counts toward the order, and
    /// the player who has brought the whole amount first gets the reward and closes the order. Returns true if the
    /// load counted.
    /// </summary>
    internal bool Bring(CityState town, int player, Good good, int amount)
    {
        if (!town.Wants(good) || player < 0 || player >= Simulation.WildPlayer) return false;
        town.Brought[player] += amount;
        var want = town.Want;
        if (town.Brought[player] < want.Amount) return true;
        if (Economy.NearestStorage(player, town.X, town.Z) is { } store) store.Stock[(int)Good.Gold] += want.Gold;
        for (int p = 0; p < Simulation.WildPlayer; p++)
            if (p == player || town.Brought[p] > 0) _sim.Events.OrderFilled(town, p, player);
        OrdersFilled++;
        CloseOrder(town);
        return true;
    }

    /// <summary>Orders filled this match, by anyone (for tests and the match runner).</summary>
    public int OrdersFilled { get; private set; }

    private static void MixOrder(CityState town, Action<long> mix)
    {
        mix(town.Order); mix(town.OrderTimer); mix(town.OrdersPosted); mix(town.LastOrder);
        foreach (int b in town.Brought) mix(b);
    }
}

public sealed partial class CityState
{
    /// <summary>The town's last order (an index into <see cref="CityStateDef.Wants"/>), or -1 before its first.</summary>
    internal int LastOrder { get; set; } = -1;
    /// <summary>The town's last closed order (an index into <see cref="CityStateDef.Wants"/>), or -1 before its first.</summary>
    public int LastOrderIndex => LastOrder;
}
