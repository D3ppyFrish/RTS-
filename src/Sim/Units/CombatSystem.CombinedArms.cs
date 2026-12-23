using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>
/// The Settlers' Combined arms (a <see cref="Content.TechEffectType.CombinedArms"/> tech, <c>settler_combined_arms</c>;
/// see "Combined arms" in docs/rules.md): each tick, before anyone strikes, every fighting unit of a player who has it
/// (see <see cref="IsArm"/>) looks round it, and one with units of its side of at least the effect's
/// <see cref="Content.TechEffect.Amount"/> other fighting roles within the effect's <see cref="Content.TechEffect.Radius"/>
/// columns (and <see cref="MoraleHeight"/> levels) strikes the effect's <see cref="Content.TechEffect.Percent"/> harder
/// this tick, blows and shots, on units and buildings alike (see <see cref="AttackOf"/>). Company that counts: alive, not
/// running, not aboard a ship, not an illusion, of a fighting role (siege machines too: a catapult behind the line is an
/// arm of the army). Machines, ships, carts, workers, illusions and units aboard gain nothing themselves.
/// </summary>
public sealed partial class CombatSystem
{
    // Percent harder each unit (by index) strikes this tick for Combined arms; only kept while anyone has it.
    private int[] _arms = Array.Empty<int>();
    private bool _anyArms;
    private readonly List<int> _armsNear = new();

    /// <summary>Blows and shots landed on units since the match began by units striking harder for Combined arms.</summary>
    public long CombinedBlows { get; private set; }

    /// <summary>True if the role is one of the fighting roles Combined arms counts (not workers, monsters, caravans, carts or boats).</summary>
    public static bool IsArm(UnitRole role) => role is UnitRole.LineInfantry or UnitRole.HeavyInfantry or UnitRole.Ranged
        or UnitRole.Cavalry or UnitRole.Sapper or UnitRole.Caster or UnitRole.Siege or UnitRole.Flyer;

    /// <summary>Works out who fights in combined arms this tick (see the top of this file). After the grid is built.</summary>
    private void StepCombinedArms()
    {
        var u = U;
        if (_arms.Length < u.Capacity) _arms = new int[u.Capacity];
        if (_anyArms) Array.Clear(_arms);
        _anyArms = false;
        bool any = false;
        for (int p = 0; p < Simulation.WildPlayer && !any; p++) any = _sim.Economy.CombinedArms(p) != null;
        if (!any) return;
        for (int i = 0; i < u.Count; i++)
        {
            if (!CanCombineArms(i)) continue;
            var e = _sim.Economy.CombinedArms(u.Owner[i])!;
            var own = Def(i).Role;
            Near(u.X[i], u.Y[i], u.Z[i], Fix64.FromInt(e.Radius), MoraleHeight, u.Owner[i], allies: true, _armsNear);
            int roles = 0;
            foreach (int j in _armsNear)
            {
                if (j == i || u.Hp[j] <= 0 || u.Rout[j] != 0 || u.Aboard[j] != 0 || u.Illusion[j] > 0) continue;
                var role = Def(j).Role;
                if (role != own && IsArm(role)) roles |= 1 << (int)role;
            }
            if (System.Numerics.BitOperations.PopCount((uint)roles) < e.Amount) continue;
            _arms[i] = e.Percent;
            _anyArms = true;
        }
    }

    /// <summary>True if unit i's side has Combined arms and it is a unit that can gain from it (see the top of this file).</summary>
    private bool CanCombineArms(int i)
    {
        var u = U;
        if (u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0 || u.Aboard[i] != 0) return false;
        if (_sim.Economy.CombinedArms(u.Owner[i]) == null) return false;
        var def = Def(i);
        return !def.Machine && !def.IsBoat && IsArm(def.Role);
    }

    /// <summary>
    /// Percent harder unit i strikes this tick for Combined arms, 0 if too few other kinds of its side stand near or its
    /// side has none. Worked out at the start of the tick, from where the units stood then.
    /// </summary>
    public int CombinedArmsOf(int i) => _anyArms && (uint)i < (uint)_arms.Length && i < U.Count ? _arms[i] : 0;

    /// <summary>True if unit i fights in combined arms this tick (see <see cref="CombinedArmsOf"/>).</summary>
    public bool InCombinedArms(int i) => CombinedArmsOf(i) > 0;
}
