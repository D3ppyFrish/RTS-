using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Field works (see "Field works" in docs/rules.md), from Easy up. When a rival force (at least DigForce soldiers on the move) is
// seen coming, within DigSee columns of its town hall but not yet within DefendRadius, the soldiers waiting at home dig in
// where they stand, facing the force's middle, with the work that suits it (CombatSystem.SuitedWork: stakes against
// riders, a trench against archers, a barricade otherwise); each with no work of its side's within DigRoom. When the
// force comes on, its shooters in their works and its melee behind them hold there (HoldsWork) and let it come to them
// instead of running out to meet it, until it is within HoldNear of them; a rival standing about near the town they go
// out and clear as ever.
public sealed partial class AiPlayer
{
    /// <summary>A rival force this many soldiers strong or more is worth digging in against.</summary>
    public const int DigForce = 3;

    /// <summary>How far (columns) from its town hall a rival force coming makes the soldiers at home dig in.</summary>
    public const int DigSee = 56;

    /// <summary>A rival this near (columns) to one of its melee soldiers holding a work brings it out to fight.</summary>
    public const int HoldNear = 5;

    /// <summary>The rival soldiers seen within <see cref="DigSee"/> of the hall, but none within the defence radius: dig in.</summary>
    private void DigIn(Simulation sim, Building hall, Action<Command> issue)
    {
        var u = sim.Units;
        var combat = sim.Combat;
        var (hx, hz) = Middle(hall);
        long see2 = (long)DigSee * DigSee, defend2 = (long)DefendRadius * DefendRadius;
        long total = 0, riders = 0, ranged = 0, sx = 0, sz = 0;
        int n = 0;
        for (int t = 0; t < u.Count; t++)
        {
            if (!Rival(u.Owner[t]) || u.Subdued[t] || u.Aboard[t] != 0 || u.Hp[t] <= 0) continue;
            var def = sim.Content.Units[u.Def[t]];
            if (!def.CanAttack || def.IsBoat || def.Role is UnitRole.Worker or UnitRole.Trader) continue;
            int tx = u.X[t].FloorToInt(), tz = u.Z[t].FloorToInt();
            long d = Dist2(tx, tz, hx, hz);
            if (d > see2 || !sim.Vision.SeesUnit(Player, t)) continue;
            if (d <= defend2) return; // already on the town: the defence takes it from here
            if (!Coming(sim, t)) continue; // standing about out there, not coming on
            long w = Math.Max(1, sim.MaxHpOf(t));
            total += w;
            if (def.Role == UnitRole.Cavalry) riders += w;
            else if (def.IsRanged) ranged += w;
            sx += tx;
            sz += tz;
            n++;
        }
        if (n < DigForce) return;
        int fx = (int)(sx / n), fz = (int)(sz / n);
        var kind = CombatSystem.SuitedWork(total, riders, ranged);
        var dig = new List<int>();
        foreach (int id in Soldiers(sim))
        {
            if (_wave.Contains(id)) continue;
            int i = u.IndexOf(id);
            if (!combat.ReadyToDig(i) || u.Order[i] != UnitOrder.Idle || u.Target[i] != 0 || u.Job[i] != UnitJob.None) continue;
            if (combat.Digging(id) >= 0) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if (Dist2(x, z, hx, hz) > defend2 || combat.WorkNear(Player, x, z, ArmySystem.DigRoom, null)) continue;
            dig.Add(id);
        }
        if (dig.Count > 0) issue(new DigInCommand(Player, dig.ToArray(), kind, fx, fz));
    }

    /// <summary>True if rival unit t is on the move or at grips: coming on, not standing about.</summary>
    private static bool Coming(Simulation sim, int t) =>
        sim.Units.Order[t] != UnitOrder.Idle || sim.Units.Target[t] != 0 || sim.Units.TargetBuilding[t] != 0;

    /// <summary>
    /// True if soldier <paramref name="id"/> holds its work (<see cref="HoldsWork"/>) against enemies at (tx, tz): ones
    /// within <see cref="DigSee"/> of it, coming its way. Enemies elsewhere in the town are met as ever.
    /// </summary>
    private bool HoldsWorkAgainst(Simulation sim, int id, int tx, int tz)
    {
        int i = sim.Units.IndexOf(id);
        if (i < 0 || Dist2(sim.Units.X[i].FloorToInt(), sim.Units.Z[i].FloorToInt(), tx, tz) > (long)DigSee * DigSee) return false;
        return HoldsWork(sim, id);
    }

    /// <summary>
    /// True if soldier <paramref name="id"/> holds a work of its side's in the defence: at one going up, or by a finished
    /// one, a shooter always and a melee soldier until a rival is within <see cref="HoldNear"/>.
    /// </summary>
    private bool HoldsWork(Simulation sim, int id)
    {
        var u = sim.Units;
        var combat = sim.Combat;
        if (combat.Works.Count == 0) return false;
        int i = u.IndexOf(id);
        if (i < 0) return false;
        if (combat.Digging(id) >= 0) return NearestEnemy(sim, u.X[i].FloorToInt(), u.Z[i].FloorToInt(), HoldNear, soldiersOnly: true) < 0;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        bool by = combat.CoverOf(i) != null || combat.WorkNear(Player, x, z, ArmySystem.DigRoom, null);
        if (!by) return false;
        if (sim.Content.Units[u.Def[i]].IsRanged) return true;
        return NearestEnemy(sim, x, z, HoldNear, soldiersOnly: true) < 0;
    }
}
