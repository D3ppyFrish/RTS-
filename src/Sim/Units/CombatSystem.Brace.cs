namespace Rts.Sim.Units;

/// <summary>
/// The Dwarves' Braced crossbows (a <see cref="Content.TechEffectType.Brace"/> tech, <c>dwarf_brace</c>; see "Braced
/// crossbows" in docs/rules.md): a unit of a player who has it for that unit's type
/// (<see cref="Economy.EconomySystem.BraceOf"/>, the crossbowmen) that has not moved for the effect's
/// <see cref="Content.TechEffect.Ticks"/> has set its crossbow on its brace, and its shots, on units and buildings alike,
/// deal the effect's <see cref="Content.TechEffect.Percent"/> more (see <see cref="AttackOf"/>). The first step it takes
/// loses the brace, and it must stand the whole time again. Each tick, before anyone strikes, every such unit is looked
/// at (<see cref="StepBrace"/>): one aboard a ship, penned, broken and running, or subdued braces nothing. Posted on a
/// wall or a tower it stands still, so a dwarf rampart lined with braced crossbows is the faction's answer to a siege.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Shots landed on units since the match began by braced units.</summary>
    public long BracedShots { get; private set; }

    /// <summary>Counts, for each unit that braces, the ticks it has stood unmoved (see the top of this file).</summary>
    private void StepBrace()
    {
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            bool moved = u.X[i] != u.BraceX[i] || u.Z[i] != u.BraceZ[i];
            u.BraceX[i] = u.X[i];
            u.BraceZ[i] = u.Z[i];
            if (moved || !Braces(i, out _, out _)) u.Braced[i] = 0;
            else if (u.Braced[i] < int.MaxValue) u.Braced[i]++;
        }
    }

    /// <summary>True if unit i braces when it stands still: the ticks it needs and the percent it then gains.</summary>
    private bool Braces(int i, out int ticks, out int percent)
    {
        var u = U;
        ticks = percent = 0;
        if (u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0) return false;
        if (u.Aboard[i] != 0 || u.Penned[i] != 0 || u.Rout[i] > 0 || u.Subdued[i]) return false;
        (ticks, percent) = _sim.Economy.BraceOf(u.Owner[i], Def(i));
        return ticks > 0 && percent > 0;
    }

    /// <summary>Percent more unit i's shots deal now for being braced, 0 if it is not.</summary>
    public int BraceOf(int i)
    {
        if ((uint)i >= (uint)U.Count || !Braces(i, out int ticks, out int percent)) return 0;
        return U.Braced[i] >= ticks ? percent : 0;
    }

    /// <summary>True if unit i is braced now (see <see cref="BraceOf"/>).</summary>
    public bool IsBraced(int i) => BraceOf(i) > 0;
}
