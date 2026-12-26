using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>
/// Digging in (see "Adapting to the enemy" under Armies in docs/rules.md, and "Field works"): an army holding a place
/// or waiting at its post (<see cref="Holds"/>), its main body on the ground it holds, with the enemy in sight within
/// <see cref="SizeUpRadius"/> but none yet within <see cref="DigNear"/> of it and not at grips, digs in
/// (<see cref="ArmyTactic.DigIn"/>): each of its idle foot soldiers with no work of its side's by it throws up the work
/// that suits the enemy (<see cref="CombatSystem.SuitedWork"/>: stakes against riders, a trench against archers, a
/// barricade otherwise) facing the enemy's middle. With no enemy in sight and a soldier of the main body hurt, one of
/// them pitches a camp where the army stands, if it has none there, so the hurt rest as at home. Soldiers at a work are
/// left to it by the goal until the enemy is on them.
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>An enemy this near (columns) to the army's main body is too near to start digging in.</summary>
    public const int DigNear = 8;

    /// <summary>How near (columns) to a soldier a work of its side's leaves it nothing to dig.</summary>
    public const int DigRoom = 2;

    /// <summary>A soldier of the main body below this share (percent) of its hit points makes the army pitch a camp.</summary>
    public const int CampHurtPercent = 75;

    /// <summary>
    /// Whether the army digs in at this step, and with what (see the class notes): the kind and where the enemy's middle
    /// is, or null.
    /// </summary>
    private (FieldWorkKind Kind, int X, int Z)? DigPlan(Army a, List<int> body, EnemyMix mix, bool engaged)
    {
        // A rule of its battle plan acting (a chase, a stand) has the say over its soldiers (ArmySystem.Plans.cs).
        if (!Holds(a.Goal) || a.Committed || engaged || body.Count == 0 || a.Acting >= 0) return null;
        if (Far(a.PosX, a.PosZ, a.StandX, a.StandZ, HoldRadius)) return null; // not yet on its ground
        var u = U;
        if (mix.Total == 0)
        {
            // Quiet: a camp for the hurt, unless one stands (or goes up) by it already.
            bool hurt = false;
            foreach (int i in body)
                if ((long)u.Hp[i] * 100 < (long)_sim.MaxHpOf(i) * CampHurtPercent) hurt = true;
            if (!hurt || _sim.Combat.WorkNear(a.Owner, a.PosX, a.PosZ, GatherRadius, FieldWorkKind.Camp)) return null;
            return (FieldWorkKind.Camp, a.PosX, a.PosZ + DigNear);
        }
        // The enemy's middle, and the nearest of them.
        long r2 = (long)SizeUpRadius * SizeUpRadius, near = long.MaxValue, sx = 0, sz = 0, n = 0;
        for (int t = 0; t < u.Count; t++)
        {
            if (u.Rout[t] > 0 || !Raider(a.Owner, t)) continue;
            int tx = u.X[t].FloorToInt(), tz = u.Z[t].FloorToInt();
            long d = Dist2(tx, tz, a.PosX, a.PosZ);
            if (d > r2 || Power(t) == 0 || !_sim.Vision.SeesUnit(a.Owner, t)) continue;
            if (d < near) near = d;
            sx += tx;
            sz += tz;
            n++;
        }
        if (n == 0 || near < (long)DigNear * DigNear) return null;
        return (CombatSystem.SuitedWork(mix.Total, mix.Riders, mix.Ranged), (int)(sx / n), (int)(sz / n));
    }

    /// <summary>
    /// The army digs in (see the class notes): its soldiers at a work stay at it; its idle foot soldiers with no work of
    /// theirs by them throw up the planned kind facing the enemy (a camp: only the one nearest the army's middle).
    /// </summary>
    private void DigIn(Army a, List<int> body, (FieldWorkKind Kind, int X, int Z) plan)
    {
        var u = U;
        var combat = _sim.Combat;
        a.DigKind = plan.Kind;
        var dig = new List<int>();
        int best = -1;
        long bestD = long.MaxValue;
        foreach (int i in body)
        {
            if (_taken.Contains(u.Id[i]) || !Idle(i) || !combat.ReadyToDig(i)) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if (plan.Kind == FieldWorkKind.Camp)
            {
                long d = Dist2(x, z, a.PosX, a.PosZ);
                if (d < bestD) (best, bestD) = (i, d);
                continue;
            }
            if (combat.WorkNear(a.Owner, x, z, DigRoom, null)) continue;
            dig.Add(i);
        }
        if (best >= 0) dig.Add(best);
        if (dig.Count == 0) return;
        foreach (int i in dig) _taken.Add(u.Id[i]);
        Issue(new DigInCommand(a.Owner, Ids(dig), plan.Kind, plan.X, plan.Z));
    }

    /// <summary>Soldiers of the main body at a work of theirs are left to it (not while the army is at grips, or a rule of its plan acts).</summary>
    private void KeepDigging(Army a, List<int> body, bool engaged)
    {
        if (engaged || a.Acting >= 0 || _sim.Combat.Works.Count == 0) return;
        var u = U;
        foreach (int i in body)
            if (_sim.Combat.Digging(u.Id[i]) >= 0) _taken.Add(u.Id[i]);
    }
}
