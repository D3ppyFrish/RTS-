namespace Rts.Sim.Units;

/// <summary>
/// The Orcs' Grisly trophies (a <see cref="Content.TechEffectType.Trophies"/> tech, <c>orc_trophies</c>; see "Grisly
/// trophies" in docs/rules.md): an enemy unit killed by a unit of a player who has it (by a blow, a shot, or bleeding
/// out of a wound it cut) costs its own side's units near it the effect's <see cref="Content.TechEffect.Percent"/> more
/// morale than a death would (see <see cref="Mourn"/>). The orcs take the head and raise it, and the dead one's friends
/// see it. Illusions do not take trophies, and a wild monster an Orc beats is not killed, so it gives none.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Enemy units killed since the match began by units whose side takes grisly trophies.</summary>
    public long TrophiesTaken { get; private set; }

    /// <summary>
    /// Percent more morale the death of unit d at the hands of unit killer (-1 for none) costs d's friends, for the
    /// killer's side's Grisly trophies; 0 if it costs what a death always does.
    /// </summary>
    public int TrophyOf(int d, int killer)
    {
        var u = U;
        if ((uint)killer >= (uint)u.Count || (uint)d >= (uint)u.Count) return 0;
        int owner = u.Owner[killer];
        if (owner >= Simulation.WildPlayer || owner == u.Owner[d] || u.Illusion[killer] > 0) return 0;
        if (_sim.Monsters.IsWild(d)) return 0; // beaten or slain, a wild beast has nobody to frighten
        return _sim.Economy.TrophyPercent(owner);
    }
}
