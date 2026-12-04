using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>
/// The Elves' treants (Wake the wood, <c>elf_treants</c>; see "The Elves" in docs/rules.md): trees of the old groves
/// woken to walk and fight. A treant that stands its ground takes root (<see cref="UnitDef.Rooted"/>,
/// <see cref="TakenRoot"/>) and heals while it stands there, even in a fight; one that dies falls as a tree
/// (<see cref="UnitDef.FallsAsTree"/>): a full-grown tree springs up where it lay, if the ground has room for one.
/// With Return to the wood (a <see cref="Content.TechEffectType.ReturnToWood"/> tech, <c>elf_return</c>) every unit of
/// theirs that falls in the open does the same (<see cref="ReturnsToWood"/>).
/// </summary>
public sealed partial class CombatSystem
{
    // Columns where units that fall as trees died this tick, planted once the dead are gone (they stood in the way);
    // Returned for those that fall as trees only for their side's Return to the wood.
    private readonly List<(int X, int Z, bool Returned)> _fallen = new();

    /// <summary>Trees that have sprung up where treants (and, with Return to the wood, other units) fell, in all.</summary>
    public int TreesFallen { get; private set; }

    /// <summary>Of <see cref="TreesFallen"/>, those that sprang up where a unit other than a treant fell (Return to the wood).</summary>
    public int ReturnedToWood { get; private set; }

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

    /// <summary>
    /// Dead unit d falls as a tree if its type does, or if its side has Return to the wood and it may
    /// (<see cref="ReturnsToWood"/>): where it lay is kept to plant once the dead are gone.
    /// </summary>
    private void FallAsTree(int d)
    {
        if (Def(d).FallsAsTree) _fallen.Add((U.X[d].FloorToInt(), U.Z[d].FloorToInt(), false));
        else if (ReturnsToWood(d)) _fallen.Add((U.X[d].FloorToInt(), U.Z[d].FloorToInt(), true));
    }

    /// <summary>
    /// True if unit i would leave a tree where it fell for its side's Return to the wood: a player's unit (not a
    /// machine, cart or ship, an illusion or a unit aboard) standing on the open ground, not underground or
    /// in the water. Whether the ground there has room is seen as the tree is planted.
    /// </summary>
    public bool ReturnsToWood(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0 || u.Aboard[i] != 0) return false;
        if (!_sim.Economy.ReturnsToWood(u.Owner[i])) return false;
        var def = Def(i);
        if (def.Machine || def.IsBoat || def.Role == UnitRole.Hauler) return false;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        var w = _sim.World;
        return w.InBounds(x, u.Y[i], z) && Walk.GroundLevel(w, x, z) == u.Y[i] && !InWater(i);
    }

    /// <summary>A tree springs up where each unit of the tick that falls as a tree fell, where the ground has room for one.</summary>
    private void PlantFallen()
    {
        foreach (var (x, z, returned) in _fallen)
            if (_sim.Spells.GrowTreeAt(x, z))
            {
                TreesFallen++;
                if (returned) ReturnedToWood++;
            }
        _fallen.Clear();
    }
}
