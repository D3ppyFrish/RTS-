namespace Rts.Sim.Units;

/// <summary>
/// The Fey's Will-o'-the-wisp (a <see cref="Content.TechEffectType.WillOWisp"/> tech, <c>fey_will_o_wisp</c>; see
/// "Will-o'-the-wisp" in docs/rules.md): by night (from the end of dusk to the start of dawn, with day and night on), a shot
/// of a unit whose player has it for that unit's type (<see cref="Economy.EconomySystem.WillOWispOf"/>, the wisps) that
/// lands on an enemy unit (not a splash, not stopped by a shield) deals the effect's <see cref="Content.TechEffect.Percent"/>
/// more (see <see cref="WillOWisp(int, int, int)"/>). By day, at dawn and dusk, blows, shots on buildings, units on a ship
/// and illusions gain nothing. It is worked out from the time of day as the shot lands, so there is nothing to keep from
/// tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Shots landed on units since the match began that struck harder by night (the Fey's Will-o'-the-wisp).</summary>
    public long WispShots { get; private set; }

    /// <summary>Percent more unit i's shot on unit t deals for its owner's Will-o'-the-wisp now: 0 if it gains nothing.</summary>
    public int WillOWispOf(int i, int t)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || (uint)t >= (uint)u.Count || i == t) return 0;
        if (u.Owner[i] >= Simulation.WildPlayer || u.Owner[t] == u.Owner[i] || u.Illusion[i] > 0 || u.Aboard[i] != 0) return 0;
        if (u.Hp[t] <= 0 || u.Illusion[t] > 0) return 0;
        var def = Def(i);
        if (!def.IsRanged) return 0;
        int percent = _sim.Economy.WillOWispOf(u.Owner[i], def);
        if (percent <= 0 || !_sim.DayNight || _sim.Conditions.Part != DayPart.Night) return 0;
        return percent;
    }

    /// <summary>The damage of unit i's shot on unit t after its owner's Will-o'-the-wisp (see the top of this file).</summary>
    private int WillOWisp(int i, int t, int damage)
    {
        if (damage <= 0) return damage;
        int percent = WillOWispOf(i, t);
        if (percent <= 0) return damage;
        WispShots++;
        return damage * (100 + percent) / 100;
    }
}
