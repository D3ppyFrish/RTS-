using System;
using System.Collections.Generic;
using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// The Gravebound's techs on the dead (see "The Gravebound" in docs/rules.md):
/// <list type="bullet">
/// <item><b>Soul-mending</b> (a <see cref="TechEffectType.SoulMending"/> tech): each of the effect's unit (the gravecaller) of
/// the player's, every effect's ticks (spread over units by id), gives its hit points back to the most hurt of its side's dead
/// (<see cref="UnitDef.Undead"/>) within its range, never itself, for its souls (mana) a mending: with too few souls it
/// mends nobody. One running away, asleep or frozen mends nobody. The only healing their dead get in the field.</item>
/// <item><b>Rise again</b> (a <see cref="TechEffectType.RiseAgain"/> tech): an enemy soldier with life in it (one that bleeds;
/// not a worker, hero, machine, ship, illusion or wild monster) killed by a unit of the player's within the effect's radius
/// of one of the player's casters that is one of the dead rises where it fell, once the dead are gone, as one of the
/// effect's unit of the player's, while they have the housing for it. It still gives its soul as it dies.</item>
/// </list>
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Hit points given back by Soul-mending since the match began.</summary>
    public long SoulMended { get; private set; }

    /// <summary>Enemies risen again as the Gravebound's dead since the match began.</summary>
    public long RisenAgain { get; private set; }

    // This tick's risen: where they fell, whose they rise as, as what.
    private readonly List<(Fix64 X, int Y, Fix64 Z, int Player, UnitDef Unit)> _rising = new();

    private void StepSoulMending()
    {
        var u = U;
        var econ = _sim.Economy;
        long tick = _sim.Tick;
        for (int i = 0; i < u.Count; i++)
        {
            int owner = u.Owner[i];
            if (owner >= Simulation.WildPlayer || u.Hp[i] <= 0 || econ.SoulMendingOf(owner) is not { } mend) continue;
            if (u.Def[i] != mend.Unit?.Index || (tick + u.Id[i]) % mend.Ticks != 0) continue;
            if (u.Rout[i] > 0 || u.Asleep[i] > 0 || u.Frozen[i] > 0 || u.Illusion[i] > 0) continue;
            if (econ.Player(owner).Mana < mend.Most) continue;
            Near(u.X[i], u.Y[i], u.Z[i], Fix64.FromInt(mend.Radius), HealHeight, owner, allies: true, _near);
            int best = -1, bestMax = 0;
            long bestShare = long.MaxValue;
            foreach (int j in _near)
            {
                if (j == i || u.Owner[j] != owner || !Def(j).Undead) continue;
                int max = _sim.MaxHpOf(j);
                if (u.Hp[j] >= max) continue;
                long share = (long)u.Hp[j] * 1000 / max;
                if (share > bestShare || (share == bestShare && u.Id[j] > u.Id[best])) continue;
                best = j;
                bestMax = max;
                bestShare = share;
            }
            if (best < 0) continue;
            int was = u.Hp[best];
            u.Hp[best] = Math.Min(bestMax, u.Hp[best] + mend.Amount);
            econ.Player(owner).Mana -= mend.Most;
            SoulMended += u.Hp[best] - was;
            Mend(best, u.Hp[best] - was, u.Hp[best] >= bestMax);
            _heals.Add(new Healing(tick, u.Id[i], u.Id[best], u.X[i], u.Y[i], u.Z[i], u.X[best], u.Y[best], u.Z[best], u.Hp[best] - was,
                u.Hp[best] >= bestMax));
        }
    }

    /// <summary>Unit d, just killed by unit <paramref name="killer"/>, is to rise again for the killer's side if it has Rise again.</summary>
    private void RiseAgain(int d, int killer)
    {
        var u = U;
        int p = u.Owner[killer];
        if (p >= Simulation.WildPlayer || p == u.Owner[d] || _sim.Economy.RiseAgainOf(p) is not { Unit: { } unit } rise) return;
        var def = Def(d);
        if (!def.Bleeds || def.Undead || def.Hero || def.Machine || def.IsBoat || u.Illusion[d] > 0 || _sim.Monsters.IsWild(d)) return;
        if (def.Role is UnitRole.Worker or UnitRole.Monster or UnitRole.Hauler || u.Aboard[d] != 0) return;
        int x = u.X[d].FloorToInt(), z = u.Z[d].FloorToInt();
        bool caster = false;
        for (int i = 0; i < u.Count && !caster; i++)
        {
            if (u.Owner[i] != p || u.Hp[i] <= 0 || i == d) continue;
            var c = Def(i);
            if (c.Role != UnitRole.Caster || !c.Undead) continue;
            caster = Math.Max(Math.Abs(u.X[i].FloorToInt() - x), Math.Abs(u.Z[i].FloorToInt() - z)) <= rise.Radius;
        }
        if (caster) _rising.Add((u.X[d], u.Y[d], u.Z[d], p, unit));
    }

    /// <summary>Once the dead are gone: this tick's risen get up, each while its side has the housing.</summary>
    private void RaiseRisen()
    {
        var econ = _sim.Economy;
        foreach (var (x, y, z, p, unit) in _rising)
        {
            if (econ.Population(p) >= econ.Housing(p)) continue;
            int id = _sim.SpawnUnit(p, unit.Id, x.FloorToInt(), z.FloorToInt(), y);
            if (id > 0) RisenAgain++;
        }
        _rising.Clear();
    }
}
