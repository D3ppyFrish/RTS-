using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// The Reptilians' Torpor (a <see cref="TechEffectType.Torpor"/> tech, <c>reptile_torpor</c>; see "Torpor" in
/// docs/rules.md): a cold-blooded unit of a player who has it that is chilled (<see cref="Chilled"/>: in the cold of the
/// night or the hills, not by their basking stones) takes the effect's <see cref="TechEffect.Percent"/> less from every
/// blow and shot, after armour, shields, runes, bark and hides (see <see cref="TorporOf"/>, used in <c>Wound</c>). It is
/// worked out as the hit lands, so there is nothing to keep from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Hits on units since the match began that torpor turned some of (the Reptilians' Torpor).</summary>
    public long TorporHits { get; private set; }

    /// <summary>Hit points torpor has turned since the match began (the Reptilians' Torpor).</summary>
    public long TorporTurned { get; private set; }

    /// <summary>Percent less unit i takes from a hit for its side's Torpor, 0 if it gains nothing now.</summary>
    public int TorporOf(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0) return 0;
        int percent = _sim.Economy.TorporPercent(u.Owner[i]);
        if (percent <= 0) return 0;
        var def = Def(i);
        if (def.Machine || def.IsBoat) return 0;
        return Chilled(i) ? percent : 0;
    }

    /// <summary>The damage of a hit on unit t after t's Torpor; a hit always deals 1.</summary>
    private int Torpor(int t, int damage)
    {
        if (damage <= 1) return damage;
        int percent = TorporOf(t);
        if (percent <= 0) return damage;
        int left = System.Math.Max(1, damage * (100 - percent) / 100);
        if (left < damage)
        {
            TorporHits++;
            TorporTurned += damage - left;
        }
        return left;
    }
}
