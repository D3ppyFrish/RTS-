namespace Rts.Sim.Units;

/// <summary>
/// The Reptilians' Sun-warmed blood (a <see cref="Content.TechEffectType.SunWarmed"/> tech, <c>reptile_sun_warmed</c>;
/// see "Sun-warmed blood" in docs/rules.md): a cold-blooded unit (<see cref="UnitDef.ColdBlooded"/>) of a player who has
/// it, standing in the daylight (<see cref="Conditions.InDaylight"/>: day, not dawn or dusk, nothing solid over it), not
/// in the shadowed wilds' gloom or a pall of darkness, and not chilled (<see cref="Chilled"/>: up in the hills it is cold
/// even at noon, unless basking stones keep it warm), strikes the effect's <see cref="Content.TechEffect.Percent"/>
/// harder (see <see cref="AttackOf"/>). Machines, carts and ships do not bask, nor do illusions or wild monsters. With
/// day and night off there is no daylight, so it changes nothing. It is worked out from where the unit stands as it
/// strikes, so there is nothing to keep from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Blows and shots landed on units since the match began by units warmed by the sun.</summary>
    public long SunWarmedBlows { get; private set; }

    /// <summary>Percent harder unit i strikes now for its Sun-warmed blood, 0 if it is out of the sun or its side has none.</summary>
    public int SunWarmedOf(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0) return 0;
        int percent = _sim.Economy.SunWarmedPercent(u.Owner[i]);
        if (percent == 0) return 0;
        var def = Def(i);
        if (!def.ColdBlooded || def.Machine || def.IsBoat || def.Role == UnitRole.Hauler) return 0;
        return InTheSun(i) && !Chilled(i) ? percent : 0;
    }

    /// <summary>True if unit i is warmed by the sun now (see <see cref="SunWarmedOf"/>).</summary>
    public bool SunWarmed(int i) => SunWarmedOf(i) > 0;

    /// <summary>
    /// True if unit i stands in the daylight (<see cref="Conditions.InDaylight"/>), out of the shadowed wilds' gloom and
    /// any pall of darkness, and not aboard a ship.
    /// </summary>
    public bool InTheSun(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Aboard[i] != 0) return false;
        int x = u.X[i].FloorToInt(), y = u.Y[i], z = u.Z[i].FloorToInt();
        var cond = _sim.Conditions;
        return cond.InDaylight(x, y, z) && !cond.InGloom(x, z) && !InDarkness(x, y, z);
    }
}
