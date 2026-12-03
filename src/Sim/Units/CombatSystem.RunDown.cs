namespace Rts.Sim.Units;

/// <summary>
/// The Orcs' Run them down (a <see cref="Content.TechEffectType.RunDown"/> tech, <c>orc_run_down</c>; see "Run them down"
/// in docs/rules.md): a blow or shot (not a splash, not stopped by a shield) of a unit whose player has it, landing on an
/// enemy unit that is routing (its morale broken, running home: <see cref="UnitStore.Rout"/>), deals the effect's
/// <see cref="Content.TechEffect.Percent"/> more (see <see cref="RunDown(int, int, int)"/>). Machines, ships and illusions
/// gain nothing, nor do wild monsters or blows on buildings. It is worked out from the target's rout as the hit lands, so
/// there is nothing to keep from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Hits landed on routing units since the match began that struck harder for the Orcs' Run them down.</summary>
    public long RunDownHits { get; private set; }

    /// <summary>Percent more unit i's hits on routing enemy units deal for its owner's Run them down: 0 if it gains nothing.</summary>
    public int RunDownOf(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0) return 0;
        int percent = _sim.Economy.RunDownPercent(u.Owner[i]);
        if (percent <= 0) return 0;
        var def = Def(i);
        return def.Machine || def.IsBoat ? 0 : percent;
    }

    /// <summary>Percent more unit i's hit on unit t deals now for Run them down: t is an enemy that is routing.</summary>
    public int RunDownOf(int i, int t)
    {
        var u = U;
        if ((uint)t >= (uint)u.Count || u.Rout[t] <= 0 || u.Hp[t] <= 0) return 0;
        if ((uint)i >= (uint)u.Count || u.Owner[t] == u.Owner[i]) return 0;
        return RunDownOf(i);
    }

    /// <summary>The damage of unit i's hit on unit t after its owner's Run them down (see the top of this file).</summary>
    private int RunDown(int i, int t, int damage)
    {
        if (damage <= 0) return damage;
        int percent = RunDownOf(i, t);
        if (percent <= 0) return damage;
        RunDownHits++;
        return damage * (100 + percent) / 100;
    }
}
