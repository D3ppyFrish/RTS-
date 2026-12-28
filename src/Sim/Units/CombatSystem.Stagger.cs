using System;

namespace Rts.Sim.Units;

/// <summary>
/// The Dwarves' Staggering blows (a <see cref="Content.TechEffectType.Stagger"/> tech, <c>dwarf_stagger</c>; see "The
/// Dwarves" in docs/rules.md): a blow of a unit whose player has it for that unit's type
/// (<see cref="Economy.EconomySystem.StaggerOf"/>) that lands on an enemy unit (not stopped by a shield, not a splash)
/// staggers it. For the stagger's ticks the struck can neither walk (<see cref="UnitStore.Stunned"/>, so
/// <see cref="Rooted"/>) nor strike (<see cref="UnitStore.Cooldown"/>); its orders wait. Then it cannot be staggered again
/// until the effect's wait is over, counted from the blow (<see cref="UnitStore.StaggerFree"/>), so one hammer cannot pin
/// one foe for good, but a line of them breaks the charge that meets it. Machines, ships, heroes and illusions are not
/// staggered, nor is anything the blow kills.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Units staggered since the match began (every blow that staggered one counts).</summary>
    public long Staggers { get; private set; }

    /// <summary>True if unit i is staggered now.</summary>
    public bool IsStaggered(int i) => (uint)i < (uint)U.Count && U.Staggered[i] > 0;

    /// <summary>True if unit t can be staggered at all: no machine, ship, hero or illusion.</summary>
    internal bool Staggerable(int t)
    {
        var target = Def(t);
        return !target.Machine && !target.IsBoat && !target.Hero && U.Illusion[t] == 0;
    }

    /// <summary>Unit i's blow has landed on unit t: staggers t if i's blows do and t is not shaking off the last one.</summary>
    private void Stagger(int i, UnitDef def, int t)
    {
        var u = U;
        if (u.Owner[i] >= Simulation.WildPlayer || u.StaggerFree[t] > 0) return;
        var (ticks, every) = _sim.Economy.StaggerOf(u.Owner[i], def);
        if (ticks <= 0 || !Staggerable(t)) return;
        u.Staggered[t] = Math.Max(u.Staggered[t], ticks);
        u.StaggerFree[t] = Math.Max(ticks, every);
        u.Stunned[t] = Math.Max(u.Stunned[t], ticks);
        u.Cooldown[t] = Math.Max(u.Cooldown[t], ticks);
        Staggers++;
    }

    /// <summary>Staggers wear off: each tick one less, and one less until the unit can be staggered again.</summary>
    private void StepStagger()
    {
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Staggered[i] > 0) u.Staggered[i]--;
            if (u.StaggerFree[i] > 0) u.StaggerFree[i]--;
        }
    }
}
