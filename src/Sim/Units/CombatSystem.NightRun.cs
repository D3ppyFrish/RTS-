namespace Rts.Sim.Units;

/// <summary>
/// Clan Kage's Night runners (a <see cref="Content.TechEffectType.NightRun"/> tech, <c>kage_night_runners</c>; see "Night
/// runners" in docs/rules.md): a shadowborn unit (<see cref="UnitDef.Shadowborn"/>) of a player who has it moves the
/// effect's <see cref="Content.TechEffect.Percent"/> faster while it stands out of the daylight (<see cref="OutOfDaylight"/>):
/// by night or at dawn or dusk, underground, in the shadowed wilds, or in a pall of darkness (see <see cref="NightRunOf"/>,
/// used in <c>UnitMovement.Steer</c>). Machines, carts and ships do not run, nor do illusions or wild monsters. It is
/// worked out from where the unit stands each tick, so there is nothing to keep from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Percent faster unit i moves now for its Night runners, 0 if it stands in the daylight or its side has none.</summary>
    public int NightRunOf(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0) return 0;
        int percent = _sim.Economy.NightRunPercent(u.Owner[i]);
        if (percent == 0) return 0;
        var def = Def(i);
        if (!def.Shadowborn || def.Machine || def.IsBoat || def.Role == UnitRole.Hauler) return 0;
        return OutOfDaylight(u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt()) ? percent : 0;
    }

    /// <summary>True if unit i runs in the dark now (see <see cref="NightRunOf"/>).</summary>
    public bool NightRunning(int i) => NightRunOf(i) > 0;

    /// <summary>
    /// True if (x, y, z), where a unit stands with its feet at y, is out of the daylight for Night runners: underground
    /// (something solid over it), in the shadowed wilds, in a pall of darkness, or, with day and night on, at any hour but
    /// the day. With day and night off it is never night, so only the underground, the wilds and the dark count.
    /// </summary>
    public bool OutOfDaylight(int x, int y, int z)
    {
        var cond = _sim.Conditions;
        if (_sim.DayNight && cond.Part != DayPart.Day) return true;
        return _sim.World.SurfaceHeight(x, z) >= y || cond.InGloom(x, z) || InDarkness(x, y, z);
    }
}
