namespace Rts.Sim.Units;

/// <summary>
/// Clan Kage's Shadow dance (a <see cref="Content.TechEffectType.ShadowDance"/> tech, <c>kage_shadow_dance</c>; see
/// "Shadow dance" in docs/rules.md): a blow or shot on a unit with camouflage (the shinobi, kunoichi and master ninja)
/// of a player who has it, while that unit stands out of the daylight (<see cref="OutOfDaylight"/>: by night, at dawn or
/// dusk, underground, in the shadowed wilds or in a pall of darkness), misses the effect's
/// <see cref="Content.TechEffect.Percent"/> of the time: it lands nothing, no wound, no bleeding, nothing it carries (see
/// <see cref="DancesAside"/>, from <c>Wound</c>). The roll is from the match seed, the tick and the two units, as a
/// shield's is, so it does not hang on the order hits are worked out in. A blast's splash still catches it, and shots
/// that already miss in the dark miss as ever. Illusions, units aboard a ship and wild monsters gain nothing. It is worked
/// out each time a hit lands, so there is nothing to keep from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Blows and shots since the match began that missed a unit for its side's Shadow dance.</summary>
    public long ShadowDances { get; private set; }

    /// <summary>
    /// Percent of the blows and shots on unit t that miss now for its side's Shadow dance: the effect's percent while it
    /// has camouflage and stands out of the daylight, else 0.
    /// </summary>
    public int ShadowDanceOf(int t)
    {
        var u = U;
        if ((uint)t >= (uint)u.Count || u.Hp[t] <= 0 || u.Owner[t] >= Simulation.WildPlayer || u.Illusion[t] > 0 || u.Aboard[t] != 0) return 0;
        int percent = _sim.Economy.DancePercent(u.Owner[t]);
        if (percent == 0) return 0;
        var def = Def(t);
        if (!def.Camouflage || def.Machine || def.IsBoat) return 0;
        return OutOfDaylight(u.X[t].FloorToInt(), u.Y[t], u.Z[t].FloorToInt()) ? percent : 0;
    }

    /// <summary>True if unit t dances in the shadows now, and some hits on it miss (see <see cref="ShadowDanceOf"/>).</summary>
    public bool ShadowDancing(int t) => ShadowDanceOf(t) > 0;

    /// <summary>Whether unit i's blow or shot on unit t misses for t's Shadow dance: rolled like a shield's block.</summary>
    private bool DancesAside(int i, int t)
    {
        int percent = ShadowDanceOf(t);
        if (percent == 0) return false;
        var u = U;
        return DeterministicRandom.Hash((int)(_sim.Tick & 0x7FFFFFFF), u.Id[i] * 65599 ^ u.Id[t], _sim.Seed ^ 0xDA9CEUL) % 100 < (uint)percent;
    }
}
