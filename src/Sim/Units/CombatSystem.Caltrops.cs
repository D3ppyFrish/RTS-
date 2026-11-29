using System;
using System.Collections.Generic;
using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// Caltrops, Clan Kage's (see "Clan Kage" in docs/rules.md): a unit whose player has the tech for it
/// (<see cref="TechEffectType.Caltrops"/>) and is ready scatters iron spikes at its feet (<see cref="CaltropsCommand"/>).
/// For <see cref="CaltropRules.Ticks"/> they lie there, <see cref="CaltropRules.Radius"/> columns round and
/// <see cref="CaltropRules.Height"/> levels up and down (<see cref="Spiked"/>). Each second (spread over units by id) an
/// enemy unit on them that treads the ground (no ship, machine or illusion, nobody aboard a ship) is cut: it loses
/// <see cref="CaltropRules.Damage"/> hit points, landing with the tick's hits as poison does (the kill the scatterer's),
/// and is hobbled, walking at <see cref="CaltropRules.Pace"/> percent of its pace for
/// <see cref="CaltropRules.HobbleTicks"/>, as a raptor's bite hobbles. The scatterer's side and its allies walk over them
/// unharmed, and with fog of war on their enemies do not see them (<see cref="SeesCaltrops"/>). The scatterer waits
/// <see cref="CaltropRules.WaitTicks"/> (from the scattering) before it can scatter more.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>A patch of caltrops: whose they are, who scattered them (an id), where, the ticks left, and when.</summary>
    public readonly record struct CaltropPatch(int Owner, int By, Fix64 X, int Y, Fix64 Z, int Left, long Scattered);

    // The caltrops lying about now, in the order they were scattered.
    private readonly List<CaltropPatch> _caltrops = new();

    /// <summary>The caltrops lying about now, oldest first (for the game to draw).</summary>
    public IReadOnlyList<CaltropPatch> Caltrops => _caltrops;

    /// <summary>Patches of caltrops scattered since the match began.</summary>
    public long CaltropsScattered { get; private set; }

    /// <summary>Cuts enemy units took from caltrops since the match began (one a unit a second on them).</summary>
    public long CaltropCuts { get; private set; }

    /// <summary>True if unit i, of its type and its player's techs, can scatter caltrops at all (ready or not).</summary>
    public bool CanCaltrop(int i) =>
        (uint)i < (uint)U.Count && U.Town[i] == 0 && U.Owner[i] < Simulation.WildPlayer && _sim.Economy.CanCaltrop(U.Owner[i], Def(i));

    /// <summary>
    /// True if unit i can scatter caltrops now: it can scatter them, its last are long enough ago, and it is not beaten,
    /// aboard a ship, kept in a pen or dead. Running away it can: spikes behind it slow whoever gives chase.
    /// </summary>
    public bool ReadyToCaltrop(int i)
    {
        var u = U;
        return CanCaltrop(i) && u.CaltropWait[i] == 0 && !u.Subdued[i] && u.Aboard[i] == 0 && u.Penned[i] == 0 && u.Hp[i] > 0;
    }

    /// <summary>
    /// True if <paramref name="player"/> sees the patch: its side's or an ally's always, an enemy's only with fog of war
    /// off (the spikes lie hidden in the grass).
    /// </summary>
    public bool SeesCaltrops(int player, CaltropPatch p) => !_sim.Fog || !Hostile(player, p.Owner);

    /// <summary>
    /// The first patch (index in <see cref="Caltrops"/>) under the point that is hostile to <paramref name="hostileTo"/>,
    /// or of <paramref name="owner"/>'s scattered on tick <paramref name="scattered"/>, by whichever is not -1; -1 if none.
    /// </summary>
    private int CaltropsAt(Fix64 x, int y, Fix64 z, int hostileTo, int owner, long scattered)
    {
        var rules = Rules.Caltrops;
        Fix64 r = Fix64.FromInt(rules.Radius), r2 = r * r;
        for (int c = 0; c < _caltrops.Count; c++)
        {
            var p = _caltrops[c];
            if (owner >= 0 && (p.Owner != owner || p.Scattered != scattered)) continue;
            if (hostileTo >= 0 && !Hostile(hostileTo, p.Owner)) continue;
            if (Math.Abs(y - p.Y) > rules.Height) continue;
            Fix64 dx = x - p.X, dz = z - p.Z;
            if (Fix64.Abs(dx) > r || Fix64.Abs(dz) > r) continue;
            if (dx * dx + dz * dz <= r2) return c;
        }
        return -1;
    }

    /// <summary>True if unit i stands on caltrops of an enemy's now and treads the ground, so they cut it.</summary>
    public bool Spiked(int i)
    {
        if (_caltrops.Count == 0 || (uint)i >= (uint)U.Count || !Treads(i)) return false;
        return CaltropsAt(U.X[i], U.Y[i], U.Z[i], U.Owner[i], -1, 0) >= 0;
    }

    /// <summary>True if unit i walks on the ground, where caltrops cut it: not a ship, machine or illusion, not aboard.</summary>
    private bool Treads(int i)
    {
        var u = U;
        if (u.Hp[i] <= 0 || u.Aboard[i] != 0 || u.Illusion[i] > 0) return false;
        var def = Def(i);
        return !def.Machine && !def.IsBoat;
    }

    /// <summary>The ready scatterers among the units scatter caltrops at their feet, one patch to a spot.</summary>
    internal void Apply(CaltropsCommand c)
    {
        var u = U;
        var rules = Rules.Caltrops;
        long tick = _sim.Tick;
        foreach (int i in _sim.OwnedUnits(c))
        {
            if (!ReadyToCaltrop(i)) continue;
            // Already on caltrops of its side scattered just now: it keeps its own for later.
            if (CaltropsAt(u.X[i], u.Y[i], u.Z[i], -1, u.Owner[i], tick) >= 0) continue;
            _caltrops.Add(new CaltropPatch(u.Owner[i], u.Id[i], u.X[i], u.Y[i], u.Z[i], Math.Max(1, rules.Ticks), tick));
            u.CaltropWait[i] = rules.WaitTicks;
            CaltropsScattered++;
        }
    }

    /// <summary>
    /// Each tick, after the grid is built: the spikes cut and hobble the enemy units on them once a second, the patches
    /// rust away, and the scatterers' wait counts down.
    /// </summary>
    private void StepCaltrops()
    {
        var u = U;
        var rules = Rules.Caltrops;
        long tick = _sim.Tick;
        for (int i = 0; i < u.Count; i++)
            if (u.CaltropWait[i] > 0) u.CaltropWait[i]--;
        if (_caltrops.Count == 0) return;
        for (int i = 0; i < u.Count; i++)
        {
            if ((tick + u.Id[i]) % Tps != 0 || !Treads(i)) continue;
            int c = CaltropsAt(u.X[i], u.Y[i], u.Z[i], u.Owner[i], -1, 0);
            if (c < 0) continue;
            _bled[i] += rules.Damage;
            u.Cutter[i] = _caltrops[c].By; // the kill is the scatterer's, as a bleeding wound is the cutter's
            if (rules.HobbleTicks > 0)
            {
                u.HobblePace[i] = u.Hobbled[i] > 0 ? Math.Min(u.HobblePace[i], rules.Pace) : rules.Pace;
                u.Hobbled[i] = Math.Max(u.Hobbled[i], rules.HobbleTicks);
            }
            CaltropCuts++;
        }
        for (int c = _caltrops.Count - 1; c >= 0; c--)
        {
            var p = _caltrops[c];
            if (p.Left <= 1) _caltrops.RemoveAt(c);
            else _caltrops[c] = p with { Left = p.Left - 1 };
        }
    }

    private void HashCaltrops(Action<long> mix)
    {
        mix(_caltrops.Count);
        foreach (var p in _caltrops)
        {
            mix(p.Owner); mix(p.By); mix(p.X.Raw); mix(p.Y); mix(p.Z.Raw); mix(p.Left); mix(p.Scattered);
        }
        mix(CaltropsScattered);
        mix(CaltropCuts);
    }
}
