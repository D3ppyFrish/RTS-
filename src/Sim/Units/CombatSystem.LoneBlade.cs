using System;

namespace Rts.Sim.Units;

/// <summary>
/// Clan Kage's Lone blade (a <see cref="Content.TechEffectType.LoneBlade"/> tech, <c>kage_lone_blade</c>; see "Lone
/// blade" in docs/rules.md): each tick, before anyone strikes, every unit of a player who has it looks round it, and one
/// with no other unit of its side within the effect's <see cref="Content.TechEffect.Radius"/> columns (and
/// <see cref="MoraleHeight"/> levels; units running, aboard a ship, siege machines and boats not counted: see
/// <see cref="Kin"/>) strikes the effect's <see cref="Content.TechEffect.Percent"/> harder this tick, blows and shots,
/// on units and buildings alike (see <see cref="AttackOf"/>). Machines, carts and ships gain nothing, nor do illusions,
/// units aboard a ship or wild monsters.
/// </summary>
public sealed partial class CombatSystem
{
    // Percent harder each unit (by index) strikes this tick for its Lone blade; only kept while anyone has one.
    private int[] _lone = Array.Empty<int>();
    private bool _anyLone;

    /// <summary>Blows and shots landed on units since the match began by units striking alone for Lone blade.</summary>
    public long LoneBlows { get; private set; }

    /// <summary>Works out who strikes alone this tick (see the top of this file). After the grid is built.</summary>
    private void StepLoneBlade()
    {
        var u = U;
        if (_lone.Length < u.Capacity) _lone = new int[u.Capacity];
        if (_anyLone) Array.Clear(_lone);
        _anyLone = false;
        bool any = false;
        for (int p = 0; p < Simulation.WildPlayer && !any; p++) any = _sim.Economy.LoneBlade(p) != null;
        if (!any) return;
        for (int i = 0; i < u.Count; i++)
        {
            if (!CanStrikeAlone(i)) continue;
            var e = _sim.Economy.LoneBlade(u.Owner[i])!;
            if (Kin(i, Fix64.FromInt(e.Radius)) > 0) continue;
            _lone[i] = e.Percent;
            _anyLone = true;
        }
    }

    /// <summary>True if unit i's side has Lone blade and it is a unit that can gain from it (see the top of this file).</summary>
    private bool CanStrikeAlone(int i)
    {
        var u = U;
        if (u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0 || u.Aboard[i] != 0) return false;
        if (_sim.Economy.LoneBlade(u.Owner[i]) == null) return false;
        var def = Def(i);
        return !def.Machine && !def.IsBoat && def.Role != UnitRole.Hauler;
    }

    /// <summary>
    /// Percent harder unit i strikes this tick for its Lone blade, 0 if another of its side stands near or its side has
    /// none. Worked out at the start of the tick, from where the units stood then.
    /// </summary>
    public int LoneBladeOf(int i) => _anyLone && (uint)i < (uint)_lone.Length && i < U.Count ? _lone[i] : 0;

    /// <summary>True if unit i strikes alone this tick (see <see cref="LoneBladeOf"/>).</summary>
    public bool StrikingAlone(int i) => LoneBladeOf(i) > 0;
}
