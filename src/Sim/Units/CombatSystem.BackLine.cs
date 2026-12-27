namespace Rts.Sim.Units;

/// <summary>
/// Keeping the back line (see "Keeping the back line" in docs/rules.md): a player's soldiers fighting on their own keep
/// their soft units (archers, casters, healers) behind the fighting and look after them.
/// <list type="bullet">
/// <item><b>Healers hang back and tend</b> (<see cref="Tend"/>, <see cref="HangsBack"/>): a player's melee healer of the
/// caster role (the healer; not the druid, who fights with its bolts) does not walk into a fight on its own: it only strikes an enemy it can reach from where it
/// stands. A few times a second, with nobody hurt within its healing reach, it walks to the most hurt ally it sees and
/// stands <see cref="TendGap"/> columns behind it, on the side away from the enemy that ally fights.</item>
/// <item><b>Guarding the back line</b> (<see cref="BackLineWeight"/> in <see cref="TargetWeight"/>): a melee soldier
/// weighs an enemy that is attacking one of its side's soft units as nearer, so it peels attackers off its archers and
/// healers.</item>
/// <item><b>Falling back behind the line</b> (<see cref="Cover"/>, used by <see cref="StepBack"/>): a skirmisher stepping
/// back from a melee enemy steps behind the nearest melee soldier of its side within <see cref="CoverRadius"/> instead
/// of straight away, so the enemy has to go through the line to follow it.</item>
/// </list>
/// All is worked out from the state of the tick; walking to tend reuses <see cref="UnitStore.Kite"/>.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Weight (percent of the squared distance) of an enemy attacking one of the soldier's side's soft units.</summary>
    public const int BackLineWeight = 50;

    /// <summary>How far (columns) behind the ally it tends a healer stands.</summary>
    public const int TendGap = 3;

    /// <summary>Ticks a healer walks to tend an ally before it looks at the fight again.</summary>
    public const int TendTicks = 2 * Tps;

    /// <summary>How far (columns) a skirmisher looks for a melee soldier of its side to fall back behind.</summary>
    public const int CoverRadius = 6;

    /// <summary>How far (columns) behind that soldier it stands.</summary>
    public const int CoverGap = 2;

    /// <summary>True if unit a is soft: one its side's melee soldiers should keep the enemy off (ranged, a caster, a healer).</summary>
    public bool InBackLine(int a)
    {
        var d = Def(a);
        return !d.Machine && !d.IsBoat && (d.Role is UnitRole.Ranged or UnitRole.Caster || d.Heal > 0);
    }

    /// <summary>True if enemy j is attacking a soft unit (see <see cref="InBackLine"/>) of unit i's side.</summary>
    private bool ThreatensBackLine(int i, int j)
    {
        var u = U;
        if (u.Target[j] == 0) return false;
        int a = u.IndexOf(u.Target[j]);
        return a >= 0 && a != i && u.Owner[a] == u.Owner[i] && InBackLine(a);
    }

    /// <summary>True if unit i is a healer that hangs back from the fighting on its own (see the class notes).</summary>
    private bool HealerHangingBack(int i, UnitDef def)
    {
        var u = U;
        // A ranged healer (the druid) fights from where its bolts reach, as other casters do: only a melee healer hangs back.
        if (def.Heal == 0 || def.Role != UnitRole.Caster || def.IsRanged || !Sensible(i) || u.Illusion[i] != 0) return false;
        return u.Combat[i] is CombatOrder.Auto or CombatOrder.AttackMove or CombatOrder.Patrol or CombatOrder.PatrolArea;
    }

    /// <summary>
    /// True if unit i, with target t out of its reach, should stay where it is rather than chase it: a healer hanging back,
    /// a wounded soldier being patched up (CombatSystem.PatchUp.cs), or one swapped out of its army's line (ArmySystem.Rotation.cs).
    /// </summary>
    private bool HangsBack(int i, UnitDef def) => HealerHangingBack(i, def) || U.PatchingUp[i] || U.SteppedBack[i];

    /// <summary>
    /// A healer hanging back (see the class notes) looks for an ally to tend, a few times a second; with nobody hurt in
    /// its reach it walks behind the most hurt ally it sees (for <see cref="TendTicks"/>). True if it set off.
    /// </summary>
    private bool Tend(int i, UnitDef def)
    {
        var u = U;
        if (!HealerHangingBack(i, def) || u.Job[i] != UnitJob.None || (_sim.Tick + u.Id[i]) % AcquireInterval != 0) return false;
        if (u.Order[i] == UnitOrder.Move && !u.FightsOnTheWay(i)) return false; // sent somewhere: it goes
        if (Holding(i) || u.Aboard[i] != 0 || _sim.Economy.WallUnder(i) != null) return false;
        Near(u.X[i], u.Y[i], u.Z[i], def.HealRange, HealHeight, u.Owner[i], allies: true, _near);
        foreach (int j in _near)
            if (j != i && Tendable(j)) return false; // someone to heal where it stands
        Near(u.X[i], u.Y[i], u.Z[i], BaseSight(i, def), HealHeight, u.Owner[i], allies: true, _near);
        int best = -1;
        long bestShare = long.MaxValue;
        foreach (int j in _near)
        {
            if (j == i || !Tendable(j)) continue;
            long share = (long)u.Hp[j] * 1000 / _sim.MaxHpOf(j) + (u.Bleeding[j] != 0 ? 0 : 1000);
            if (share > bestShare || (share == bestShare && u.Id[j] > u.Id[best])) continue;
            best = j;
            bestShare = share;
        }
        if (best < 0) return false;
        // Behind it: away from the enemy it fights (or that hit it), else on the healer's own side.
        int foe = u.Target[best] != 0 ? u.IndexOf(u.Target[best]) : -1;
        if (foe < 0 && u.HitBy[best] != 0) foe = u.IndexOf(u.HitBy[best]);
        Fix64 dx, dz;
        if (foe >= 0) (dx, dz) = (u.X[best] - u.X[foe], u.Z[best] - u.Z[foe]);
        else (dx, dz) = (u.X[i] - u.X[best], u.Z[i] - u.Z[best]);
        Fix64 len = Fix64.Sqrt(dx * dx + dz * dz);
        Fix64 gap = Fix64.Min(Fix64.FromInt(TendGap), def.HealRange - Fix64.One);
        int gx, gz;
        if (len <= Fix64.Zero) (gx, gz) = (u.X[best].FloorToInt(), u.Z[best].FloorToInt());
        else (gx, gz) = ((u.X[best] + dx * gap / len).FloorToInt(), (u.Z[best] + dz * gap / len).FloorToInt());
        if (gx < 0 || gz < 0 || gx >= _sim.World.SizeX || gz >= _sim.World.SizeZ) return false;
        var (sx, sz, sy) = _sim.StandingGoal(gx, gz, u.Y[best]);
        _sim.SendUnit(i, sx, sz, sy);
        u.Target[i] = 0;
        u.Kite[i] = TendTicks;
        return true;
    }

    /// <summary>True if unit j is an ally worth tending: hurt, alive, not an illusion, not aboard a ship or beaten.</summary>
    private bool Tendable(int j)
    {
        var u = U;
        return u.Hp[j] > 0 && u.Hp[j] < _sim.MaxHpOf(j) && u.Illusion[j] == 0 && u.Aboard[j] == 0 && !u.Subdued[j]
            && !Def(j).Machine && !Def(j).IsBoat;
    }

    /// <summary>
    /// Where skirmisher i stepping back from melee enemy th should go: <see cref="CoverGap"/> columns behind the nearest
    /// melee soldier of its side within <see cref="CoverRadius"/> that stands no further from the enemy than i does (so
    /// the line is between them), or false if there is none.
    /// </summary>
    private bool Cover(int i, int th, out Fix64 x, out Fix64 z)
    {
        var u = U;
        x = z = Fix64.Zero;
        Near(u.X[i], u.Y[i], u.Z[i], Fix64.FromInt(CoverRadius), MeleeSearchHeight, u.Owner[i], allies: true, _near);
        Fix64 mine = Dist2(i, th);
        int best = -1;
        Fix64 bestD = Fix64.MaxValue;
        foreach (int m in _near)
        {
            if (m == i || u.Hp[m] <= 0 || u.Rout[m] > 0 || u.Subdued[m] || u.Aboard[m] != 0 || u.Illusion[m] != 0) continue;
            var d = Def(m);
            if (d.Role is not (UnitRole.LineInfantry or UnitRole.HeavyInfantry or UnitRole.Cavalry) || !d.CanAttack || d.IsRanged) continue;
            if (Dist2(m, th) > mine) continue; // it would have to walk past the enemy to get behind this one
            Fix64 di = Dist2(i, m);
            if (di < bestD || (di == bestD && u.Id[m] < u.Id[best]))
            {
                best = m;
                bestD = di;
            }
        }
        if (best < 0) return false;
        Fix64 dx = u.X[best] - u.X[th], dz = u.Z[best] - u.Z[th];
        Fix64 len = Fix64.Sqrt(dx * dx + dz * dz);
        if (len <= Fix64.Zero) return false;
        x = u.X[best] + dx * CoverGap / len;
        z = u.Z[best] + dz * CoverGap / len;
        return true;
    }

    private Fix64 Dist2(int a, int b)
    {
        Fix64 dx = U.X[a] - U.X[b], dz = U.Z[a] - U.Z[b];
        return dx * dx + dz * dz;
    }
}
