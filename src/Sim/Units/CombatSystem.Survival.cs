using System;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// Survival's boons and twists in a fight (see <see cref="World.SurvivalSystem"/>, "Survival" in docs/rules.md): a wave
/// Ironhide or Blood-mad takes less or deals more, the survivor's Headsman finishes off the waves' wounded, their Blood
/// oath drinks back what they deal to the waves, and their Stone ward softens the waves' blows on their buildings.
/// Nothing here outside Survival.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Monsters of the waves finished off by the Headsman's boon.</summary>
    public int Beheaded { get; private set; }

    /// <summary>Hit points the survivor's units drank back by their Blood oath.</summary>
    public int OathHealed { get; private set; }

    /// <summary>The percent more unit i deals and unit t takes because of their waves' twists (Blood-mad, Ironhide); 0 outside Survival.</summary>
    private Fix64 SurvivalEdge(int i, int t, Fix64 m)
    {
        if (_sim.Survival < 0) return m;
        var waves = _sim.Waves;
        int edge = waves.EdgeOf(U.Id[i]), guard = waves.GuardOf(U.Id[t]);
        if (edge > 0) m = m * (100 + edge) / 100;
        if (guard > 0) m = m * Math.Max(0, 100 - guard) / 100;
        return m;
    }

    /// <summary>
    /// The damage of unit i's blow on unit t after the Headsman's boon: a blow of the survivor's that leaves a monster of
    /// the waves alive at or under the boon's percent of its hit points takes the rest. Not a boss.
    /// </summary>
    private int Behead(int i, int t, int damage)
    {
        if (damage <= 0 || _sim.Survival < 0 || U.Owner[i] != _sim.Survival) return damage;
        int percent = _sim.Waves.HeadsmanPercent;
        if (percent <= 0 || !_sim.Waves.IsWaveMonster(U.Id[t]) || IsBoss(t)) return damage;
        var u = U;
        int left = u.Hp[t] - _pending[t] - damage;
        if (left <= 0 || (long)left * 100 > (long)_sim.MaxHpOf(t) * percent) return damage;
        Beheaded++;
        _finishes.Add(new Finish(_sim.Tick, u.Id[i], u.Id[t], u.X[t], u.Y[t], u.Z[t]));
        return damage + left;
    }

    /// <summary>Unit i of the survivor's dealt this much with a blow on unit t: with a Blood oath, if t is of the waves, it drinks its share back.</summary>
    private void SwearOath(int i, int t, int dealt)
    {
        if (dealt <= 0 || _sim.Survival < 0 || U.Owner[i] != _sim.Survival) return;
        int percent = _sim.Waves.OathPercent;
        if (percent <= 0 || !_sim.Waves.IsWaveMonster(U.Id[t])) return;
        int back = dealt * percent / 100;
        if (back <= 0 || U.Hp[i] >= _sim.MaxHpOf(i)) return;
        int was = U.Hp[i];
        HealHero(i, back);
        OathHealed += U.Hp[i] - was;
    }

    /// <summary>The waves' blow on one of the survivor's buildings after their Stone ward.</summary>
    private int StoneWard(Building b, int damage, int by)
    {
        if (_sim.Survival < 0 || by != Simulation.WildPlayer || b.Owner != _sim.Survival) return damage;
        int percent = _sim.Waves.WardPercent;
        return percent <= 0 ? damage : damage * Math.Max(0, 100 - percent) / 100;
    }

    /// <summary>Unit i is healed whole, wounds, bleeding and morale (Survival's Hearth fires). True if it was hurt.</summary>
    internal bool HealWhole(int i)
    {
        var u = U;
        u.Morale[i] = Math.Max(u.Morale[i], MaxMorale);
        if (u.Hp[i] >= _sim.MaxHpOf(i)) return false;
        HealHero(i, _sim.MaxHpOf(i));
        return true;
    }
}
