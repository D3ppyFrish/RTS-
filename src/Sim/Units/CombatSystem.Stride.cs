namespace Rts.Sim.Units;

/// <summary>
/// The Elves' Woodland stride (a <see cref="Content.TechEffectType.Stride"/> tech, <c>elf_stride</c>; see "Woodland
/// stride" in docs/rules.md): a unit of a player who has it, within the effect's <see cref="Content.TechEffect.Radius"/>
/// columns of a tree trunk (<see cref="ByTrunk"/>), moves the effect's <see cref="Content.TechEffect.Percent"/> faster (see
/// <see cref="StrideOf"/>, used in <c>UnitMovement.Steer</c>). Machines, carts and ships do not stride, nor do illusions
/// or wild monsters. It is worked out from where the unit stands each tick, so there is nothing to keep from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Percent faster unit i moves now for its Woodland stride, 0 if it is not by the trees or its side has none.</summary>
    public int StrideOf(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0) return 0;
        if (_sim.Economy.Stride(u.Owner[i]) is not { } stride) return 0;
        var def = Def(i);
        if (def.Machine || def.IsBoat || def.Role == UnitRole.Hauler) return 0;
        return ByTrunk(u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt(), stride.Radius) ? stride.Percent : 0;
    }

    /// <summary>True if unit i strides through the woods now (see <see cref="StrideOf"/>).</summary>
    public bool Striding(int i) => StrideOf(i) > 0;
}
