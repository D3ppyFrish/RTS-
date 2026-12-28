using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// Searing and firebrands (see "Searing and firebrands" under the troll bridge in docs/rules.md): a troll's wounds close
/// unless it is burned.
/// <list type="bullet">
/// <item><b>Searing</b>: a unit whose type is seared (<see cref="UnitDef.SearTicks"/>, <c>"seared"</c> in the data: the
/// trolls) that fire touches stops regenerating (<see cref="UnitDef.Regen"/>) for that long: a blow or shot of fire,
/// lightning or magic (<see cref="Sears"/>: fire pots, mages, the dragon's breath), a blow of a soldier carrying a lit
/// firebrand (<see cref="Brand"/>), burning oil (CombatSystem.Oil.cs), or standing in a fire's heat
/// (<see cref="World.FireSystem.HeatAt"/>). Each touch starts the time again. The usual healing out of the fight still
/// works once the troll has been out of the fight a while; only the regeneration stops.</item>
/// <item><b>Firebrands</b> (<see cref="FirebrandCommand"/>): the player lights a firebrand for each selected soldier on
/// foot or horseback (not a worker, caravan, caster, machine, boat or flyer), paying <see cref="BrandWood"/> wood for each
/// from the storage nearest it. It burns for <see cref="BrandSeconds"/>, and its blows sear; it goes out in rain or a
/// storm (as no tree can be set alight then) or when its bearer wades into water. One already carrying a lit firebrand is
/// passed over, and none are lit in the rain.</item>
/// </list>
/// The seared units and the firebrands are kept by unit id, in id order, and are part of the state hash.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Seconds a firebrand burns once lit.</summary>
    public const int BrandSeconds = 60;
    /// <summary>Wood a firebrand costs.</summary>
    public const int BrandWood = 1;

    private static readonly GoodAmount[] BrandCost = { new(Good.Wood, BrandWood) };

    // The seared units (ids) and the tick their regeneration comes back; the firebrands (bearer ids) and the tick each goes out.
    private readonly SortedDictionary<int, long> _seared = new();
    private readonly SortedDictionary<int, long> _brands = new();
    private readonly List<int> _searGone = new();

    /// <summary>Times fire touched a seared unit since the match began, and firebrands lit.</summary>
    public long Searings { get; private set; }
    public long BrandsLit { get; private set; }

    /// <summary>True if unit i is seared now: its regeneration stopped by fire.</summary>
    public bool Seared(int i) => (uint)i < (uint)U.Count && _seared.TryGetValue(U.Id[i], out long until) && until > _sim.Tick;

    /// <summary>Ticks left of unit i's searing, or 0.</summary>
    public int SearedFor(int i) =>
        (uint)i < (uint)U.Count && _seared.TryGetValue(U.Id[i], out long until) && until > _sim.Tick ? (int)(until - _sim.Tick) : 0;

    /// <summary>True if unit i carries a lit firebrand.</summary>
    public bool Brand(int i) => (uint)i < (uint)U.Count && _brands.TryGetValue(U.Id[i], out long until) && until > _sim.Tick;

    /// <summary>Ticks left of unit i's firebrand, or 0.</summary>
    public int BrandFor(int i) =>
        (uint)i < (uint)U.Count && _brands.TryGetValue(U.Id[i], out long until) && until > _sim.Tick ? (int)(until - _sim.Tick) : 0;

    /// <summary>How many of the player's units carry a lit firebrand.</summary>
    public int BrandsOf(int player)
    {
        int n = 0;
        foreach (var (id, until) in _brands)
            if (until > _sim.Tick && U.IndexOf(id) is var i && i >= 0 && U.Owner[i] == player) n++;
        return n;
    }

    /// <summary>True if a unit of this type can carry a firebrand: a soldier on foot or horseback.</summary>
    public static bool CanBearBrand(UnitDef def) =>
        def.Role is not (UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler or UnitRole.Boat or UnitRole.Caster or UnitRole.Siege or UnitRole.Flyer)
        && !def.Machine && !def.IsBoat && !def.Flies && def.Damage > 0;

    /// <summary>True if unit i's blows sear: fire, lightning or magic of its kind, or a lit firebrand in its hand.</summary>
    public bool SearsWith(int i, UnitDef def) => Sears(def) || Brand(i);

    /// <summary>Fire touches unit t: if its type is seared, its regeneration stops for that long (from now).</summary>
    internal void Sear(int t)
    {
        if ((uint)t >= (uint)U.Count) return;
        int ticks = Def(t).SearTicks;
        if (ticks <= 0 || U.Hp[t] <= 0) return;
        _seared[U.Id[t]] = _sim.Tick + ticks;
        Searings++;
    }

    internal void Apply(FirebrandCommand c)
    {
        if (!_sim.Fire.CanKindle) return; // nothing catches in the rain
        var u = U;
        foreach (int id in c.Units)
        {
            int i = u.IndexOf(id);
            if (i < 0 || u.Owner[i] != c.PlayerId || u.Hp[i] <= 0 || u.Subdued[i] || u.Aboard[i] != 0) continue;
            if (!CanBearBrand(Def(i)) || Brand(i) || InWater(i)) continue;
            if (!_sim.Economy.TrySpend(c.PlayerId, BrandCost, u.X[i].FloorToInt(), u.Z[i].FloorToInt())) break;
            _brands[id] = _sim.Tick + BrandSeconds * Tps;
            BrandsLit++;
        }
    }

    /// <summary>
    /// Once a second: searings and firebrands that have run out (or whose unit is gone) are dropped, and firebrands in the
    /// rain or the water go out.
    /// </summary>
    private void StepSearing()
    {
        if (_sim.Tick % Tps != 0 || (_seared.Count == 0 && _brands.Count == 0)) return;
        var u = U;
        long tick = _sim.Tick;
        _searGone.Clear();
        foreach (var (id, until) in _seared)
            if (until <= tick || u.IndexOf(id) < 0) _searGone.Add(id);
        foreach (int id in _searGone) _seared.Remove(id);
        _searGone.Clear();
        bool rain = !_sim.Fire.CanKindle;
        foreach (var (id, until) in _brands)
        {
            int i = u.IndexOf(id);
            if (until <= tick || i < 0 || rain || InWater(i)) _searGone.Add(id);
        }
        foreach (int id in _searGone) _brands.Remove(id);
    }

    private void HashSearing(Action<long> mix)
    {
        mix(_seared.Count);
        foreach (var (id, until) in _seared) { mix(id); mix(until); }
        mix(_brands.Count);
        foreach (var (id, until) in _brands) { mix(id); mix(until); }
        mix(Searings); mix(BrandsLit);
    }
}
