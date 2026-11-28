using System;
using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// The plague, Clan Kage's (see "Clan Kage" in docs/rules.md): once a player has the tech for it
/// (<see cref="TechEffectType.Plague"/>, their shadow casters), each blow of a carrier's that lands (not one a shield
/// stops, nor a blast's splash) makes the enemy unit struck sick, if it can catch it (<see cref="Catches"/>). For
/// <see cref="PlagueRules.Ticks"/>:
/// <list type="bullet">
/// <item>it loses <see cref="PlagueRules.Damage"/> hit points a second, landing with the tick's hits as poison does (and
/// killing as bleeding does, the kill the carrier's);</item>
/// <item>every <see cref="PlagueRules.EveryTicks"/> (spread over units by id) it passes the sickness to the nearest unit of
/// its owner's within <see cref="PlagueRules.Spread"/> columns that can catch it (ties to the lowest id), so it runs
/// through a crowded army or town.</item>
/// </list>
/// A fresh blow does not start the time again. One over it, or cured by a healer (who draws it out when it heals), cannot
/// catch it again for <see cref="PlagueRules.ImmuneTicks"/>. Clan Kage's own units never catch it (see
/// <see cref="Economy.EconomySystem.PlagueFree"/>), nor ships, machines, monsters, illusions or units aboard a ship.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Units made sick by a carrier's blow since the match began.</summary>
    public long PlagueStruck { get; private set; }
    /// <summary>Units that caught the plague from a sick unit beside them since the match began.</summary>
    public long PlagueCaught { get; private set; }
    /// <summary>Sick units a healer cured since the match began.</summary>
    public long PlagueCured { get; private set; }

    /// <summary>True if unit i is sick with the plague now.</summary>
    public bool IsPlagued(int i) => (uint)i < (uint)U.Count && U.Plagued[i] > 0;

    /// <summary>True if unit i is over the plague (or was cured) and cannot catch it again yet.</summary>
    public bool PlagueImmune(int i) => (uint)i < (uint)U.Count && U.Plagued[i] == 0 && U.PlagueFree[i] > 0;

    /// <summary>True if unit i's blows carry the plague: its type's, by its player's techs.</summary>
    public bool CarriesPlague(int i, UnitDef def) =>
        U.Owner[i] < Simulation.WildPlayer && U.Town[i] == 0 && _sim.Economy.CanPlague(U.Owner[i], def);

    /// <summary>True if unit t can catch the plague now: well, not just over it, and of a kind that sickens.</summary>
    public bool Catches(int t)
    {
        var u = U;
        if ((uint)t >= (uint)u.Count || u.Plagued[t] > 0 || u.PlagueFree[t] > 0 || u.Hp[t] <= 0 || u.Aboard[t] != 0) return false;
        if (u.Illusion[t] > 0) return false;
        var def = Def(t);
        if (def.Machine || def.IsBoat || def.Role == UnitRole.Monster) return false;
        return !_sim.Economy.PlagueFree(u.Owner[t]);
    }

    /// <summary>Unit t falls sick, the sickness the work of unit <paramref name="by"/> (an id) for the kill.</summary>
    private void Sicken(int t, int by)
    {
        var u = U;
        u.Plagued[t] = Math.Max(1, Rules.Plague.Ticks);
        if (by != 0) u.Cutter[t] = by;
    }

    /// <summary>Unit i's blow has landed on unit t: t falls sick, if i's blows carry the plague and t can catch it.</summary>
    private void Infect(int i, UnitDef def, int t)
    {
        if (!CarriesPlague(i, def) || !Hostile(U.Owner[i], U.Owner[t]) || !Catches(t)) return;
        Sicken(t, U.Id[i]);
        PlagueStruck++;
    }

    /// <summary>
    /// Each tick, after the grid is built: the sick lose their hit points once a second, pass the sickness on every so
    /// often, and get over it; those over it count down until they can catch it again.
    /// </summary>
    private void StepPlague()
    {
        var u = U;
        var rules = Rules.Plague;
        long tick = _sim.Tick;
        int every = Math.Max(1, rules.EveryTicks);
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Plagued[i] == 0)
            {
                if (u.PlagueFree[i] > 0) u.PlagueFree[i]--;
                continue;
            }
            if (u.Hp[i] <= 0) continue;
            if ((tick + u.Id[i]) % Tps == 0) _bled[i] += rules.Damage;
            if (rules.Spread > 0 && u.Aboard[i] == 0 && (tick + u.Id[i]) % every == 0) PassOn(i, rules.Spread);
            if (--u.Plagued[i] == 0) u.PlagueFree[i] = rules.ImmuneTicks;
        }
    }

    /// <summary>Sick unit i passes the plague to the nearest unit of its owner's within reach that can catch it.</summary>
    private void PassOn(int i, int spread)
    {
        var u = U;
        Near(u.X[i], u.Y[i], u.Z[i], Fix64.FromInt(spread), 2, u.Owner[i], allies: true, _near);
        int best = -1;
        Fix64 bestD = Fix64.Zero;
        foreach (int j in _near)
        {
            if (j == i || !Catches(j)) continue;
            Fix64 dx = u.X[j] - u.X[i], dz = u.Z[j] - u.Z[i];
            Fix64 d = dx * dx + dz * dz;
            if (best >= 0 && (d > bestD || (d == bestD && u.Id[j] > u.Id[best]))) continue;
            best = j;
            bestD = d;
        }
        if (best < 0) return;
        Sicken(best, u.Cutter[i]);
        PlagueCaught++;
    }

    /// <summary>A healer has healed unit t: it draws out the plague too, and t cannot catch it again for a while.</summary>
    private void Cure(int t)
    {
        var u = U;
        if (u.Plagued[t] == 0) return;
        u.Plagued[t] = 0;
        u.PlagueFree[t] = Rules.Plague.ImmuneTicks;
        PlagueCured++;
    }
}
