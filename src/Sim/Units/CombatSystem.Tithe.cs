namespace Rts.Sim.Units;

/// <summary>
/// The Fey's Fairy tithe (a <see cref="Content.TechEffectType.Tithe"/> tech, <c>fey_tithe</c>; see "Fairy tithe" in
/// docs/rules.md): an enemy unit killed by a unit of a player who has it (by a blow, a shot, or bleeding out of a wound it
/// cut) gives that player the effect's <see cref="Content.TechEffect.Amount"/> mana at once. Only a dead that bleeds pays
/// it (not a machine, ship, golem or illusion), and a wild monster the Fey beat is not killed, so it pays none. An illusion
/// kills nothing, so it takes no tithe; a killer that dies in the same tick still does, as the mana goes to its side.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Enemy units killed since the match began that paid the Fey their tithe.</summary>
    public long TithesTaken { get; private set; }

    /// <summary>Mana gained since the match began by Fairy tithe.</summary>
    public long TitheMana { get; private set; }

    /// <summary>
    /// Mana the side of unit killer gets now for its killing unit d, for their Fairy tithe; 0 if it gets none.
    /// </summary>
    public int TitheOf(int d, int killer)
    {
        var u = U;
        if ((uint)killer >= (uint)u.Count || (uint)d >= (uint)u.Count || killer == d) return 0;
        int owner = u.Owner[killer];
        if (owner >= Simulation.WildPlayer || owner == u.Owner[d]) return 0;
        if (u.Illusion[killer] > 0 || u.Illusion[d] > 0 || _sim.Monsters.IsWild(d)) return 0;
        int mana = _sim.Economy.TitheMana(owner);
        if (mana == 0 || !Def(d).Bleeds) return 0;
        return mana;
    }

    /// <summary>Unit killer's side takes its tithe of unit d, just killed (see <see cref="TitheOf"/>).</summary>
    private void Tithe(int d, int killer)
    {
        int mana = TitheOf(d, killer);
        if (mana <= 0) return;
        _sim.Economy.Player(U.Owner[killer]).Mana += mana;
        TithesTaken++;
        TitheMana += mana;
    }
}
