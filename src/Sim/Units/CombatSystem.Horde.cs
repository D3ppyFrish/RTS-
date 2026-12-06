using System;

namespace Rts.Sim.Units;

/// <summary>
/// The Orcs' The horde (a <see cref="Content.TechEffectType.Horde"/> tech, <c>orc_horde</c>; see "The horde" in
/// docs/rules.md): each tick, before anyone strikes, every unit of a player who has it looks round it, and one with at
/// least the effect's <see cref="Content.TechEffect.Amount"/> other units of its side within the effect's
/// <see cref="Content.TechEffect.Radius"/> columns (and <see cref="MoraleHeight"/> levels; units running, aboard a ship,
/// siege machines and boats not counted: see <see cref="Kin"/>) strikes the effect's <see cref="Content.TechEffect.Percent"/>
/// harder this tick, blows and shots, on units and buildings alike (see <see cref="AttackOf"/>). Machines, carts and ships
/// gain nothing, nor do illusions, units aboard a ship or wild monsters.
/// </summary>
public sealed partial class CombatSystem
{
    // Percent harder each unit (by index) strikes this tick for The horde; only kept while anyone has it.
    private int[] _horde = Array.Empty<int>();
    private bool _anyHorde;

    /// <summary>Blows and shots landed on units since the match began by units striking harder in the horde.</summary>
    public long HordeBlows { get; private set; }

    /// <summary>Works out who strikes in the horde this tick (see the top of this file). After the grid is built.</summary>
    private void StepHorde()
    {
        var u = U;
        if (_horde.Length < u.Capacity) _horde = new int[u.Capacity];
        if (_anyHorde) Array.Clear(_horde);
        _anyHorde = false;
        bool any = false;
        for (int p = 0; p < Simulation.WildPlayer && !any; p++) any = _sim.Economy.Horde(p) != null;
        if (!any) return;
        for (int i = 0; i < u.Count; i++)
        {
            if (!CanJoinHorde(i)) continue;
            var e = _sim.Economy.Horde(u.Owner[i])!;
            if (Kin(i, Fix64.FromInt(e.Radius)) < e.Amount) continue;
            _horde[i] = e.Percent;
            _anyHorde = true;
        }
    }

    /// <summary>True if unit i's side has The horde and it is a unit that can gain from it (see the top of this file).</summary>
    private bool CanJoinHorde(int i)
    {
        var u = U;
        if (u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0 || u.Aboard[i] != 0) return false;
        if (_sim.Economy.Horde(u.Owner[i]) == null) return false;
        var def = Def(i);
        return !def.Machine && !def.IsBoat && def.Role != UnitRole.Hauler;
    }

    /// <summary>
    /// Percent harder unit i strikes this tick for The horde, 0 if too few of its side stand near or its side has none.
    /// Worked out at the start of the tick, from where the units stood then.
    /// </summary>
    public int HordeOf(int i) => _anyHorde && (uint)i < (uint)_horde.Length && i < U.Count ? _horde[i] : 0;

    /// <summary>True if unit i strikes in the horde this tick (see <see cref="HordeOf"/>).</summary>
    public bool InHorde(int i) => HordeOf(i) > 0;
}
