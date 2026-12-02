namespace Rts.Sim.Units;

/// <summary>
/// The Elves' Far shot (a <see cref="Content.TechEffectType.FarShot"/> tech, <c>elf_far_shot</c>; see "Far shot" in
/// docs/rules.md): a shot of a unit whose player has it for that unit's type (<see cref="Economy.EconomySystem.FarShotOf"/>,
/// the elf archers) that lands on an enemy unit (not a splash, not stopped by a shield) at least the effect's
/// <see cref="Content.TechEffect.Radius"/> columns away, measured across the ground from shooter to struck as it lands,
/// deals the effect's <see cref="Content.TechEffect.Percent"/> more (see <see cref="FarShot(int, int, int)"/>). Blows from
/// close up, shots on buildings and units on a ship shooting gain nothing. It is worked out from where the two stand, so
/// there is nothing to keep from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Shots landed on units since the match began that struck harder for flying far (the Elves' Far shot).</summary>
    public long FarShots { get; private set; }

    /// <summary>Percent more unit i's shot on unit t deals for its owner's Far shot: 0 if it gains nothing.</summary>
    public int FarShotOf(int i, int t)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || (uint)t >= (uint)u.Count || i == t) return 0;
        if (u.Owner[i] >= Simulation.WildPlayer || u.Owner[t] == u.Owner[i] || u.Illusion[i] > 0 || u.Aboard[i] != 0) return 0;
        var def = Def(i);
        if (!def.IsRanged) return 0;
        var (range, percent) = _sim.Economy.FarShotOf(u.Owner[i], def);
        if (range <= 0 || percent <= 0) return 0;
        Fix64 dx = u.X[i] - u.X[t], dz = u.Z[i] - u.Z[t];
        Fix64 far = Fix64.FromInt(range);
        return dx * dx + dz * dz >= far * far ? percent : 0;
    }

    /// <summary>The damage of unit i's shot on unit t after its owner's Far shot (see the top of this file).</summary>
    private int FarShot(int i, int t, int damage)
    {
        if (damage <= 0) return damage;
        int far = FarShotOf(i, t);
        if (far <= 0) return damage;
        FarShots++;
        return damage * (100 + far) / 100;
    }
}
