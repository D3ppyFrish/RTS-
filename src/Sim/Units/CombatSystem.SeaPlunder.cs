namespace Rts.Sim.Units;

/// <summary>
/// Plunder at sea (the schooners' raiding): a boat sunk with goods aboard (a schooner's cargo, a fishing boat's catch)
/// loses them, and when what sank it is an enemy schooner (<see cref="UnitDef.IsSchooner"/>) that schooner takes
/// <see cref="SeaPlunderPercent"/> of them into its hold, as much as fits: all of its hold if it is empty, else only more
/// of the good it already carries. The schooner brings them home like any cargo (put into the storage by the dock it
/// next comes in to on its shipping run, or kept aboard). Counted in <see cref="SeaPlunders"/> and
/// <see cref="SeaPlunderGoods"/>.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Share (percent) of a sunk boat's goods the enemy schooner that sank it takes aboard.</summary>
    public const int SeaPlunderPercent = 50;

    /// <summary>Boats plundered at sea since the match began.</summary>
    public long SeaPlunders { get; private set; }

    /// <summary>Goods taken by plunder at sea since the match began.</summary>
    public long SeaPlunderGoods { get; private set; }

    /// <summary>How many goods schooner killer takes from boat d it has just sunk; 0 if none.</summary>
    public int SeaPlunderOf(int d, int killer)
    {
        var u = U;
        if ((uint)killer >= (uint)u.Count || (uint)d >= (uint)u.Count || killer == d) return 0;
        if (u.Owner[killer] == u.Owner[d] || u.Hp[killer] <= 0 || u.CarryAmount[d] <= 0) return 0;
        if (!Def(d).IsBoat) return 0;
        var raider = Def(killer);
        if (!raider.IsSchooner) return 0;
        if (u.CarryAmount[killer] > 0 && u.Carry[killer] != u.Carry[d]) return 0;
        int room = raider.Carry - u.CarryAmount[killer];
        return System.Math.Max(0, System.Math.Min(room, u.CarryAmount[d] * SeaPlunderPercent / 100));
    }

    /// <summary>Schooner killer plunders boat d it has just sunk (see <see cref="SeaPlunderOf"/>).</summary>
    private void PlunderAtSea(int d, int killer)
    {
        int take = SeaPlunderOf(d, killer);
        if (take <= 0) return;
        var u = U;
        u.Carry[killer] = u.Carry[d];
        u.CarryAmount[killer] += take;
        SeaPlunders++;
        SeaPlunderGoods += take;
    }
}
