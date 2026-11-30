namespace Rts.Sim.Units;

/// <summary>
/// The Fey's Moonlit revels (a <see cref="Content.TechEffectType.Moonlight"/> tech, <c>fey_moonlight</c>; see "Moonlit
/// revels" in docs/rules.md): by night (not at dawn or dusk), a unit of a player who has it, standing under the open sky,
/// gets back the effect's <see cref="Content.TechEffect.Percent"/> of its most hit points every second, even in a fight
/// (in <see cref="StepRecovery"/>, as a regeneration rate: the higher of it and the unit's own counts). Machines, ships,
/// illusions and wild monsters are not healed by it; underground, under a roof or with day and night off it does
/// nothing. It is worked out as the unit heals, so there is nothing to keep from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Hit points given back since the match began by Moonlit revels.</summary>
    public long MoonlitHealed { get; private set; }

    /// <summary>Percent of its most hit points unit i heals a second under the moon now, 0 if it does not.</summary>
    public int MoonlightOf(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0) return 0;
        int percent = _sim.Economy.MoonlightPercent(u.Owner[i]);
        if (percent == 0 || !_sim.DayNight || _sim.Conditions.Part != DayPart.Night) return 0;
        var def = Def(i);
        if (def.Machine || def.IsBoat || u.Aboard[i] != 0) return 0;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        return _sim.World.SurfaceHeight(x, z) < u.Y[i] ? percent : 0;
    }

    /// <summary>True if unit i is under the moon with Moonlit revels now (see <see cref="MoonlightOf"/>).</summary>
    public bool Moonlit(int i) => MoonlightOf(i) > 0;
}
