namespace Rts.Sim.Units;

/// <summary>
/// Clan Kage's Lick their wounds (a <see cref="Content.TechEffectType.LickWounds"/> tech, <c>kage_lick_wounds</c>; see
/// "Lick their wounds" in docs/rules.md): a unit of a player who has it that is hiding (<see cref="Hiding"/>: standing
/// still with camouflage, the shinobi, kunoichi and master ninja) gets back the effect's
/// <see cref="Content.TechEffect.Percent"/> of its most hit points every second, at once, without waiting out the
/// recovery delay (in <see cref="StepRecovery"/>, as a regeneration rate: the higher of it and the unit's own counts).
/// Machines, ships, illusions and wild monsters do not. It is worked out as the unit heals, so there is nothing to keep
/// from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Hit points given back since the match began by Lick their wounds.</summary>
    public long WoundsLicked { get; private set; }

    /// <summary>Percent of its most hit points unit i heals a second while it hides now, 0 if it does not.</summary>
    public int LickOf(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0) return 0;
        int percent = _sim.Economy.LickPercent(u.Owner[i]);
        if (percent == 0) return 0;
        var def = Def(i);
        if (def.Machine || def.IsBoat || u.Aboard[i] != 0) return 0;
        return Hiding(i) ? percent : 0;
    }

    /// <summary>True if unit i is hiding and licking its wounds now (see <see cref="LickOf"/>).</summary>
    public bool LickingWounds(int i) => LickOf(i) > 0;
}
