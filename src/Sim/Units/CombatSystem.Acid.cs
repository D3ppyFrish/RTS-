using System;

namespace Rts.Sim.Units;

/// <summary>
/// The Deepfolk's Corrosive spit (a <see cref="Content.TechEffectType.Acid"/> tech, <c>deep_acid</c>; see "The Deepfolk"
/// in docs/rules.md): a shot of a unit whose player has it for that unit's type (<see cref="Economy.EconomySystem.AcidOf"/>)
/// that lands on a unit (not stopped by a shield, not a splash) splashes it with acid. For the acid's ticks every blow and
/// shot landing on that unit, from anyone, deals the acid's percent more (<see cref="Corroding"/>): its armour and hide
/// are eaten away. A fresh shot starts the time again; two acids do not add up, the stronger holds. The shot that
/// splashes it is not itself made stronger by it. So spitters wear down armoured troops for the swarm to finish.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Units splashed with acid since the match began (every shot that splashed one counts).</summary>
    public long Corrosions { get; private set; }

    /// <summary>True if unit i is being eaten by acid now.</summary>
    public bool IsCorroded(int i) => (uint)i < (uint)U.Count && U.Corroded[i] > 0;

    /// <summary>Unit i's hit has landed on unit t: splashes t with acid if i's shots carry it.</summary>
    private void Corrode(int i, UnitDef def, int t)
    {
        var u = U;
        if (u.Owner[i] >= Simulation.WildPlayer) return;
        var (percent, ticks) = _sim.Economy.AcidOf(u.Owner[i], def);
        if (percent <= 0 || ticks <= 0) return;
        u.CorrodeMore[t] = u.Corroded[t] > 0 ? Math.Max(u.CorrodeMore[t], percent) : percent;
        u.Corroded[t] = Math.Max(u.Corroded[t], ticks);
        Corrosions++;
    }

    /// <summary>The damage of a hit landing on unit t, <paramref name="damage"/>, and the acid's percent more if t is corroded.</summary>
    public int Corroding(int t, int damage)
    {
        var u = U;
        if ((uint)t >= (uint)u.Count || u.Corroded[t] <= 0 || damage <= 0) return damage;
        return damage * (100 + u.CorrodeMore[t]) / 100;
    }

    /// <summary>Acid wears off: each tick one less, and the percent goes with the last tick.</summary>
    private void StepAcid()
    {
        var u = U;
        for (int i = 0; i < u.Count; i++)
            if (u.Corroded[i] > 0 && --u.Corroded[i] == 0) u.CorrodeMore[i] = 0;
    }
}
