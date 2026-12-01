using System;

namespace Rts.Sim.Units;

/// <summary>
/// The Elves' Grasping roots (a <see cref="Content.TechEffectType.Entangle"/> tech, <c>elf_roots</c>; see "Grasping
/// roots" in docs/rules.md): a hit of a unit whose player has it for that unit's type (the druids,
/// <see cref="Economy.EconomySystem.EntangleOf"/>) that lands on an enemy unit (not stopped by a shield, not a splash)
/// standing on dry ground roots it to the spot. For the hold's ticks the struck cannot walk
/// (<see cref="UnitStore.Stunned"/>, so <see cref="Rooted"/>), but it still strikes and shoots what it reaches; its
/// orders to go anywhere wait. Then it cannot be rooted again until the effect's wait is over, counted from the hit
/// (<see cref="UnitStore.EntangleFree"/>), so one druid cannot pin one foe for good. Machines, ships, heroes, illusions and
/// anything standing in water are not held, nor is anything the hit kills.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Units rooted to the spot since the match began (every hit that rooted one counts).</summary>
    public long Entanglements { get; private set; }

    /// <summary>True if unit i is held by grasping roots now.</summary>
    public bool IsEntangled(int i) => (uint)i < (uint)U.Count && U.Entangled[i] > 0;

    /// <summary>Unit i's hit has landed on unit t: roots t, if i's hits do and t can be held and is not tearing free of the last roots.</summary>
    private void Entangle(int i, UnitDef def, int t)
    {
        var u = U;
        if (u.Owner[i] >= Simulation.WildPlayer || u.EntangleFree[t] > 0) return;
        var (ticks, every) = _sim.Economy.EntangleOf(u.Owner[i], def);
        if (ticks <= 0 || !Staggerable(t) || u.Aboard[t] != 0 || InWater(t)) return;
        u.Entangled[t] = Math.Max(u.Entangled[t], ticks);
        u.EntangleFree[t] = Math.Max(ticks, every);
        u.Stunned[t] = Math.Max(u.Stunned[t], ticks);
        Entanglements++;
    }

    /// <summary>Roots let go: each tick one less, and one less until the unit can be rooted again.</summary>
    private void StepRoots()
    {
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Entangled[i] > 0) u.Entangled[i]--;
            if (u.EntangleFree[i] > 0) u.EntangleFree[i]--;
        }
    }
}
