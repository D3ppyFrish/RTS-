using System;

namespace Rts.Sim.Units;

/// <summary>
/// The Fey's Faerie fire (a <see cref="Content.TechEffectType.FaerieFire"/> tech, <c>fey_faerie_fire</c>; see "Faerie
/// fire" in docs/rules.md): a shot of a unit whose player has it for that unit's type (the wisps,
/// <see cref="Economy.EconomySystem.GlowOf"/>) that lands on another player's unit (not stopped by a shield, not a splash)
/// outlines it in witchfire for the effect's ticks (<see cref="UnitStore.Glowing"/>). While it glows:
/// <list type="bullet">
/// <item>it cannot hide: no lying in wait in the water, no hiding as it stands still, no veil of the trees
/// (<see cref="Lurking"/> is false), so it is seen and gone after as any unit is;</item>
/// <item>every player whose wisps lit it sees it through the fog of war (<see cref="Lit"/>, in
/// <see cref="VisionSystem.SeesUnit"/>), as a grudge is seen;</item>
/// <item>in the dark it is in the light, so it is seen and picked as far as by day (<see cref="Nearest"/>).</item>
/// </list>
/// A fresh shot starts the time again. A cloud of smoke still hides it. So wisps light up the Kage hiding in the grass,
/// the Reptilians lying in the pools and the Elves under the trees, and a raider that runs is followed through the fog.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Units outlined in faerie fire since the match began (every shot that lit one counts).</summary>
    public long FaerieFires { get; private set; }

    /// <summary>True if unit i is outlined in faerie fire now.</summary>
    public bool IsGlowing(int i) => (uint)i < (uint)U.Count && U.Glowing[i] > 0;

    /// <summary>True if <paramref name="player"/>'s wisps lit the faerie fire outlining unit i now.</summary>
    public static bool Lit(UnitStore u, int player, int i) =>
        (uint)player < Simulation.WildPlayer && (uint)i < (uint)u.Count && u.Glowing[i] > 0 && (u.GlowBy[i] & (1 << player)) != 0;

    /// <summary>Unit i's hit has landed on unit t: outlines t in faerie fire if i's shots carry it.</summary>
    private void Outline(int i, UnitDef def, int t)
    {
        var u = U;
        int owner = u.Owner[i];
        if ((uint)owner >= Simulation.WildPlayer || u.Owner[t] == owner || u.Hp[t] <= 0) return;
        int ticks = _sim.Economy.GlowOf(owner, def);
        if (ticks <= 0) return;
        if (u.Glowing[t] <= 0) u.GlowBy[t] = 0;
        u.Glowing[t] = Math.Max(u.Glowing[t], ticks);
        u.GlowBy[t] |= (byte)(1 << owner);
        FaerieFires++;
    }

    /// <summary>Faerie fire goes out: each tick one less, and whoever lit it loses sight of it with the last tick.</summary>
    private void StepFaerieFire()
    {
        var u = U;
        for (int i = 0; i < u.Count; i++)
            if (u.Glowing[i] > 0 && --u.Glowing[i] == 0) u.GlowBy[i] = 0;
    }
}
