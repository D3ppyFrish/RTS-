namespace Rts.Sim.Units;

/// <summary>
/// Clan Kage's Watchers in the dark (a <see cref="Content.TechEffectType.Watchers"/> tech, <c>kage_watchers</c>; see
/// "Watchers in the dark" in docs/rules.md): a unit of a player who has it that is hiding (<see cref="Hiding"/>: standing
/// still with camouflage, the shinobi, kunoichi and master ninja) sees the effect's
/// <see cref="Content.TechEffect.Percent"/> further: through the fog of war (<c>VisionSystem</c>), for picking an enemy to
/// go after (<see cref="Nearest"/>) and for keeping sight of its target (<see cref="Sight"/>). The dark, the weather and a
/// pall of darkness still cut it down as they cut any sight. Machines, ships, illusions and wild monsters gain nothing.
/// It is worked out each time it is asked, so there is nothing to keep from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Percent further unit i sees now for its side's Watchers in the dark, 0 if it is not hiding or has none.</summary>
    public int WatchOf(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0) return 0;
        int percent = _sim.Economy.WatchPercent(u.Owner[i]);
        if (percent == 0) return 0;
        var def = Def(i);
        if (def.Machine || def.IsBoat || u.Aboard[i] != 0) return 0;
        return Hiding(i) ? percent : 0;
    }

    /// <summary>True if unit i is hiding and watching further for Watchers in the dark (see <see cref="WatchOf"/>).</summary>
    public bool Watching(int i) => WatchOf(i) > 0;

    /// <summary>Unit i's sight before the dark and the weather: its own, and further while it watches unseen.</summary>
    internal Fix64 BaseSight(int i, UnitDef def)
    {
        int watch = WatchOf(i);
        return watch > 0 ? def.Sight * (100 + watch) / 100 : def.Sight;
    }
}
