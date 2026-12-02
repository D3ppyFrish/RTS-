using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// The Orcs' Plunder (a <see cref="Content.TechEffectType.Plunder"/> tech, <c>orc_plunder</c>; see "Plunder" in
/// docs/rules.md): a finished building of another player that falls (see <see cref="Collapse"/>) within
/// <see cref="PlunderTicks"/> of a blow by a player who has it (<see cref="Building.LastHitBy"/>, the last side other than
/// its owner to hit it) gives that player the effect's <see cref="Content.TechEffect.Percent"/> of each good it cost
/// (rounded down), into their storage nearest it. Walls, towers, bridges and city-state totems give nothing, nor does a
/// site, a building of the wilds, or one that falls when the player has no storage standing.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>How long after a blow a building that falls still counts as fallen to it: 10 seconds.</summary>
    public const int PlunderTicks = 10 * Simulation.TicksPerSecond;

    /// <summary>Enemy buildings plundered since the match began.</summary>
    public long Plundered { get; private set; }

    /// <summary>Goods (all kinds together) carried off by Plunder since the match began.</summary>
    public long PlunderGoods { get; private set; }

    /// <summary>
    /// The player who would plunder building b if it fell now, or -1: the last other side to hit it, within
    /// <see cref="PlunderTicks"/>, if they have Plunder and b is worth plundering.
    /// </summary>
    public int PlundererOf(Building b)
    {
        if (!b.Active || (uint)b.Owner >= Simulation.WildPlayer) return -1;
        if (b.Def.IsRampart || b.Def.IsBridge || b.Def.Kind == BuildingKind.Totem) return -1;
        int by = b.LastHitBy;
        if ((uint)by >= Simulation.WildPlayer || by == b.Owner) return -1;
        if (b.LastHit < 0 || _sim.Tick - b.LastHit > PlunderTicks) return -1;
        return _sim.Economy.PlunderPercent(by) > 0 ? by : -1;
    }

    /// <summary>Building b is falling: its plunderer, if any, carries off their share of its cost (see the top of this file).</summary>
    private void Plunder(Building b)
    {
        int by = PlundererOf(b);
        if (by < 0) return;
        int percent = _sim.Economy.PlunderPercent(by);
        var store = _sim.Economy.NearestStorage(by, (b.X + b.MaxX) / 2, (b.Z + b.MaxZ) / 2);
        if (store == null) return;
        int total = 0;
        foreach (var c in b.Def.Cost)
        {
            int amount = c.Amount * percent / 100;
            if (amount <= 0) continue;
            store.Stock[(int)c.Good] += amount;
            total += amount;
        }
        if (total == 0) return;
        Plundered++;
        PlunderGoods += total;
    }
}
