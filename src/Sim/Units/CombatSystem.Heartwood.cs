namespace Rts.Sim.Units;

/// <summary>
/// The Elves' Heartwood (a <see cref="Content.TechEffectType.Heartwood"/> tech, <c>elf_heartwood</c>; see "Heartwood" in
/// docs/rules.md): a unit of a player who has it, within the effect's <see cref="Content.TechEffect.Radius"/> columns of a
/// tree trunk (<see cref="ByTrunk"/>), gets back the effect's <see cref="Content.TechEffect.Percent"/> of its most hit
/// points every second, even in a fight (in <see cref="StepRecovery"/>, as a regeneration rate: the higher of it and the
/// unit's own counts). Machines, carts and ships draw no sap, nor do illusions, wild monsters or units aboard a ship. It is
/// worked out from where the unit stands as it heals, so there is nothing to keep from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Hit points given back since the match began by Heartwood.</summary>
    public long HeartwoodHealed { get; private set; }

    /// <summary>Percent of its most hit points unit i heals a second by the trees now, 0 if it is not by them or its side has none.</summary>
    public int HeartwoodOf(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0 || u.Aboard[i] != 0) return 0;
        if (_sim.Economy.Heartwood(u.Owner[i]) is not { } sap) return 0;
        var def = Def(i);
        if (def.Machine || def.IsBoat || def.Role == UnitRole.Hauler) return 0;
        return ByTrunk(u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt(), sap.Radius) ? sap.Percent : 0;
    }

    /// <summary>True if unit i draws on the trees' heartwood now (see <see cref="HeartwoodOf"/>).</summary>
    public bool InHeartwood(int i) => HeartwoodOf(i) > 0;
}
