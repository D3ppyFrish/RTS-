namespace Rts.Sim.Units;

/// <summary>
/// Patching up the wounded (see "Patching up the wounded" in docs/rules.md): a player's badly wounded soldier fighting
/// on its own, with a healer of its side in sight, pulls back behind that healer to be patched up instead of fighting
/// on until it drops, and rejoins the fight once it is healed.
/// <list type="bullet">
/// <item><b>Pulling back</b> (<see cref="PatchUp"/>): down to <see cref="RetreatPercent"/> of its hit points, a melee
/// soldier (not an archer, caster or healer, a machine or a ship) on no order of its own (fighting what it meets, an
/// attack-move or a patrol; not holding its ground) walks to <see cref="PatchGap"/> columns behind the nearest healer it
/// sees, on the side away from the enemy that hurt it. An army's soldier does so too instead of walking home to the town
/// hall, when a healer is in sight (see <see cref="ArmySystem"/>).</item>
/// <item><b>Being patched up</b>: by the healer, it does not chase anyone, but still strikes an enemy that comes within
/// its reach. A few times a second it looks for the healer again and follows it if it moved off.</item>
/// <item><b>Rejoining</b>: back at <see cref="PatchedPercent"/> of its hit points it fights on as before. With no healer
/// left in sight it fights on as it is.</item>
/// </list>
/// A player's own order (a move, an attack, a stance) ends it at once.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Hit points (percent of its most) at which a patched-up soldier rejoins the fight; the same as an army's healed.</summary>
    public const int PatchedPercent = ArmySystem.HealedPercent;

    /// <summary>How far (columns) behind the healer a wounded soldier stands.</summary>
    public const int PatchGap = 2;

    /// <summary>Ticks a wounded soldier walks back to its healer before it looks again.</summary>
    public const int PatchTicks = 3 * Tps;

    /// <summary>True if unit i has pulled back to a healer to be patched up (see the class notes).</summary>
    public bool PatchingUp(int i) => U.PatchingUp[i];

    /// <summary>
    /// True if unit i is a kind of soldier that pulls back to be patched up: a player's fighting unit that is not soft
    /// (see <see cref="InBackLine"/>), not a healer, a machine, a ship or a worker, not an illusion, aboard a ship or up on a wall.
    /// </summary>
    private bool Patchable(int i, UnitDef def)
    {
        var u = U;
        if (!Sensible(i) || !def.CanAttack || def.BuildingsOnly || def.Heal > 0 || InBackLine(i) || def.Machine || def.IsBoat) return false;
        if (def.Role is UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler or UnitRole.Monster) return false;
        return u.Illusion[i] == 0 && u.Aboard[i] == 0 && !u.Subdued[i] && !Holding(i);
    }

    /// <summary>
    /// True if unit i is a soldier that changes places in its army's line (see <c>ArmySystem.Rotation.cs</c>): one that pulls
    /// back to be patched up, fighting hand to hand, and not one of a kind (a hero or a colossus, which have their own ways).
    /// </summary>
    internal bool CanStepBack(int i)
    {
        var def = Def(i);
        return !def.IsRanged && !def.OneOfAKind && U.Job[i] == UnitJob.None && U.Rout[i] == 0 && Patchable(i, def);
    }

    /// <summary>Where a wounded soldier stands by healer h: <see cref="PatchGap"/> behind it, away from enemy unit foe (-1 for none, by the healer).</summary>
    internal (int X, int Z, int Y) BehindHealer(int h, int foe)
    {
        var u = U;
        Fix64 near = Fix64.Max(Fix64.One, Def(h).HealRange - Fix64.One);
        int gx = u.X[h].FloorToInt(), gz = u.Z[h].FloorToInt();
        if (foe >= 0)
        {
            Fix64 dx = u.X[h] - u.X[foe], dz = u.Z[h] - u.Z[foe];
            Fix64 len = Fix64.Sqrt(dx * dx + dz * dz);
            Fix64 gap = Fix64.Min(Fix64.FromInt(PatchGap), near);
            if (len > Fix64.Zero) (gx, gz) = ((u.X[h] + dx * gap / len).FloorToInt(), (u.Z[h] + dz * gap / len).FloorToInt());
        }
        if (gx < 0 || gz < 0 || gx >= _sim.World.SizeX || gz >= _sim.World.SizeZ) (gx, gz) = (u.X[h].FloorToInt(), u.Z[h].FloorToInt());
        return _sim.StandingGoal(gx, gz, u.Y[h]);
    }

    /// <summary>The nearest healer of unit i's side that i sees and that can tend it now (ties to the lowest id), or -1.</summary>
    internal int FieldHealer(int i)
    {
        var u = U;
        Near(u.X[i], u.Y[i], u.Z[i], BaseSight(i, Def(i)), HealHeight, u.Owner[i], allies: true, _near);
        int best = -1;
        Fix64 bestD = Fix64.MaxValue;
        foreach (int h in _near)
        {
            if (h == i || u.Owner[h] != u.Owner[i] || u.Hp[h] <= 0 || u.Rout[h] > 0 || u.Subdued[h] || u.Aboard[h] != 0
                || u.Illusion[h] != 0 || u.Asleep[h] > 0 || u.PatchingUp[h]) continue;
            var d = Def(h);
            if (d.Heal == 0 || d.Machine || d.IsBoat) continue;
            Fix64 di = Dist2(i, h);
            if (di < bestD || (di == bestD && u.Id[h] < u.Id[best]))
            {
                best = h;
                bestD = di;
            }
        }
        return best;
    }

    /// <summary>
    /// An army sends badly wounded soldier i to a healer in sight rather than home (see <see cref="ArmySystem"/>): true if
    /// it pulled back to be patched up, false if it is not a soldier that does or no healer is in sight.
    /// </summary>
    internal bool StartPatchUp(int i)
    {
        var u = U;
        var def = Def(i);
        if (u.Job[i] != UnitJob.None || u.Rout[i] > 0 || !Hurt(i) || !Patchable(i, def) || FieldHealer(i) < 0) return false;
        u.ClearCombat(i);
        if (u.Order[i] != UnitOrder.Idle) Halt(i);
        u.PatchingUp[i] = true;
        return true;
    }

    /// <summary>
    /// Patching up (see the class notes), a few times a second: a badly wounded soldier with a healer in sight pulls back
    /// behind it, one patched up rejoins. True if it set off for its healer this tick (it does nothing else).
    /// </summary>
    private bool PatchUp(int i, UnitDef def)
    {
        var u = U;
        if (u.PatchingUp[i])
        {
            if (u.Hp[i] * 100 >= _sim.MaxHpOf(i) * PatchedPercent || u.Job[i] != UnitJob.None || !Patchable(i, def))
            {
                u.PatchingUp[i] = false;
                return false;
            }
        }
        if ((_sim.Tick + u.Id[i]) % AcquireInterval != 0) return false;
        if (u.Order[i] == UnitOrder.Move && !u.FightsOnTheWay(i)) return false; // walking somewhere (back to its healer, or sent): it goes
        if (!u.PatchingUp[i])
        {
            if (!Hurt(i) || u.Job[i] != UnitJob.None || !Patchable(i, def)
                || u.Combat[i] is not (CombatOrder.Auto or CombatOrder.AttackMove or CombatOrder.Patrol or CombatOrder.PatrolArea)) return false;
        }
        int h = FieldHealer(i);
        if (h < 0)
        {
            u.PatchingUp[i] = false; // nobody to patch it up: it fights on as it is
            return false;
        }
        bool was = u.PatchingUp[i];
        u.PatchingUp[i] = true;
        var hd = Def(h);
        Fix64 near = Fix64.Max(Fix64.One, hd.HealRange - Fix64.One);
        if (was && Dist2(i, h) <= near * near) return false; // by its healer: it waits there, striking only what comes in reach
        // Behind the healer: away from the enemy that hurt it (or that it fought), else just by the healer.
        int foe = u.HitBy[i] != 0 ? u.IndexOf(u.HitBy[i]) : -1;
        if (foe < 0 && u.Target[i] != 0) foe = u.IndexOf(u.Target[i]);
        int gx = u.X[h].FloorToInt(), gz = u.Z[h].FloorToInt();
        if (foe >= 0)
        {
            Fix64 dx = u.X[h] - u.X[foe], dz = u.Z[h] - u.Z[foe];
            Fix64 len = Fix64.Sqrt(dx * dx + dz * dz);
            Fix64 gap = Fix64.Min(Fix64.FromInt(PatchGap), near);
            if (len > Fix64.Zero) (gx, gz) = ((u.X[h] + dx * gap / len).FloorToInt(), (u.Z[h] + dz * gap / len).FloorToInt());
        }
        if (gx < 0 || gz < 0 || gx >= _sim.World.SizeX || gz >= _sim.World.SizeZ) (gx, gz) = (u.X[h].FloorToInt(), u.Z[h].FloorToInt());
        var (sx, sz, sy) = _sim.StandingGoal(gx, gz, u.Y[h]);
        _sim.SendUnit(i, sx, sz, sy);
        u.Target[i] = u.TargetBuilding[i] = 0;
        u.Kite[i] = PatchTicks;
        return true;
    }
}
