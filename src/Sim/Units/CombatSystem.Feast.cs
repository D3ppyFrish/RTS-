namespace Rts.Sim.Units;

/// <summary>
/// The Orcs' Feast of the fallen (a <see cref="Content.TechEffectType.Feast"/> tech, <c>orc_feast</c>; see "Feast of the
/// fallen" in docs/rules.md): a unit of a player who has it that kills an enemy unit (by a blow, a shot, or bleeding out
/// of a wound it cut) gets back the effect's <see cref="Content.TechEffect.Percent"/> of its most hit points at once,
/// never past them. Only a dead that bleeds feeds it (not a machine, ship, golem or illusion), and a wild monster an Orc
/// beats is not killed, so it feeds none. Machines, ships and illusions do not feast, nor a killer that dies in the same
/// tick. A killer's kills in one tick add up the same whatever order the dead are counted in, as the gain only stops at
/// its most hit points.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Enemy units killed since the match began by units that feasted on them.</summary>
    public long Feasts { get; private set; }

    /// <summary>Hit points given back since the match began by Feast of the fallen.</summary>
    public long FeastHealed { get; private set; }

    /// <summary>
    /// Hit points unit killer gets back now for killing unit d, for its side's Feast of the fallen; 0 if it gets none.
    /// </summary>
    public int FeastOf(int d, int killer)
    {
        var u = U;
        if ((uint)killer >= (uint)u.Count || (uint)d >= (uint)u.Count || killer == d) return 0;
        int owner = u.Owner[killer];
        if (owner >= Simulation.WildPlayer || owner == u.Owner[d] || u.Hp[killer] <= 0) return 0;
        if (u.Illusion[killer] > 0 || u.Illusion[d] > 0 || _sim.Monsters.IsWild(d)) return 0;
        int percent = _sim.Economy.FeastPercent(owner);
        if (percent == 0) return 0;
        var eater = Def(killer);
        if (eater.Machine || eater.IsBoat || !Def(d).Bleeds) return 0;
        return _sim.MaxHpOf(killer) * percent / 100;
    }

    /// <summary>Unit killer feasts on unit d it has just killed (see <see cref="FeastOf"/>).</summary>
    private void Feast(int d, int killer)
    {
        int gain = FeastOf(d, killer);
        if (gain <= 0) return;
        var u = U;
        int was = u.Hp[killer];
        u.Hp[killer] = System.Math.Max(was, System.Math.Min(_sim.MaxHpOf(killer), was + gain));
        Feasts++;
        FeastHealed += u.Hp[killer] - was;
    }
}
