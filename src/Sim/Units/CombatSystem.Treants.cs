using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>
/// The Elves' treants (Wake the wood, <c>elf_treants</c>; see "The Elves" in docs/rules.md): trees of the old groves
/// woken to walk and fight. A treant that stands its ground takes root (<see cref="UnitDef.Rooted"/>,
/// <see cref="TakenRoot"/>) and heals while it stands there, even in a fight; one that dies falls as a tree
/// (<see cref="UnitDef.FallsAsTree"/>): a full-grown tree springs up where it lay, if the ground has room for one.
/// </summary>
public sealed partial class CombatSystem
{
    // Columns where units that fall as trees died this tick, planted once the dead are gone (they stood in the way).
    private readonly List<(int X, int Z)> _fallen = new();

    /// <summary>Trees that have sprung up where treants fell, in all.</summary>
    public int TreesFallen { get; private set; }

    /// <summary>
    /// True if unit i roots (a treant) and has not moved since its last once-a-second look: it has taken root and
    /// heals at its <see cref="UnitDef.Rooted"/> rate.
    /// </summary>
    public bool TakenRoot(int i)
    {
        var u = U;
        return (uint)i < (uint)u.Count && Def(i).Rooted > 0 && u.X[i] == u.RootX[i] && u.Z[i] == u.RootZ[i]
            && u.Aboard[i] == 0;
    }

    /// <summary>
    /// A rooting unit's regeneration at its once-a-second look (from <see cref="StepRecovery"/>): its rooted rate if it
    /// stands where it stood at the last look, else <paramref name="regen"/>. Then where it stands now is kept for the
    /// next look.
    /// </summary>
    private int RootRegen(int i, UnitDef def, int regen)
    {
        var u = U;
        if (TakenRoot(i)) regen = Math.Max(regen, def.Rooted);
        u.RootX[i] = u.X[i];
        u.RootZ[i] = u.Z[i];
        return regen;
    }

    /// <summary>Dead unit d falls as a tree if its type does: where it lay is kept to plant once the dead are gone.</summary>
    private void FallAsTree(int d)
    {
        if (Def(d).FallsAsTree) _fallen.Add((U.X[d].FloorToInt(), U.Z[d].FloorToInt()));
    }

    /// <summary>A tree springs up where each treant of the tick fell, where the ground has room for one.</summary>
    private void PlantFallen()
    {
        foreach (var (x, z) in _fallen)
            if (_sim.Spells.GrowTreeAt(x, z)) TreesFallen++;
        _fallen.Clear();
    }
}
