using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>What a combo move was (see <see cref="CombatSystem.ComboMove"/>).</summary>
public enum ComboKind : byte
{
    /// <summary>A soldier caught on its shield a shot meant for the archer it covers.</summary>
    ShieldCover,
    /// <summary>A standing spearman took a rider's charge on the point: the rider reels.</summary>
    SpearCheck,
    /// <summary>A soldier of the checked rider's foes rides (or runs) in to finish it: the counter-charge.</summary>
    CounterCharge,
    /// <summary>A foe locked with one soldier was struck from behind by another: it reels.</summary>
    Pincer,
    /// <summary>A reeling foe was struck by another soldier of the setter's side: a finishing blow.</summary>
    Finisher,
    /// <summary>A rider's charge landed on the target (see <c>CombatSystem.Charges.cs</c>): knocked down; Killed if the blow fells it.</summary>
    ChargeImpact,
    /// <summary>A foe beside the one a rider's charge struck (the partner) was bowled over by it.</summary>
    Trampled,
}

/// <summary>
/// Combo moves (see "Combo moves" in docs/rules.md, <c>ComboTests</c>): a player's soldiers of different kinds team up
/// by themselves when the fight suits, with no tech and no order, so a mixed army does more than the sum of its parts.
/// <list type="bullet">
/// <item><b>Shield cover</b>: an archer (any unit of the ranged role) an enemy shooter is aiming at is covered by a foot
/// soldier of its side (line or heavy infantry) within <see cref="CoverReach"/> that is free (fighting on its own and
/// not locked in a melee): it steps <see cref="ScreenGap"/> columns from the archer towards the shooter and stands there,
/// shield up. A shot (not a splash, not a lob) from that side at the archer is caught by its cover instead, which takes
/// <see cref="CoverPercent"/> of the shot's damage (and its own shield may stop it).</item>
/// <item><b>Spear check and counter-charge</b>: a rider's first blow in a charge (it had not struck for
/// <see cref="FreshTicks"/>) on a standing spearman (line infantry, not walking, not in a shield wall) deals
/// <see cref="CheckPercent"/> and leaves the rider reeling; up to <see cref="ChargersMax"/> free soldiers of the
/// spearman's side (riders within <see cref="ChargeRidersReach"/>, other melee within <see cref="ChargeFootReach"/>) go for it.</item>
/// <item><b>Pincer</b>: a melee blow from behind on a foe locked in a fight with a soldier of another role of the striker's side deals
/// <see cref="PincerPercent"/> and leaves it reeling.</item>
/// <item><b>Finisher</b>: reeling, a unit can neither walk nor strike for <see cref="ReelTicks"/> (so battle sense
/// counts it helpless), and the next blow or shot from another unit of the setter's side deals <see cref="FinisherPercent"/>.
/// A unit can be set up again only <see cref="ReelFreeTicks"/> after the last time. Heroes, colossi, bosses, machines,
/// ships and illusions are never set up.</item>
/// </list>
/// Computer players' soldiers do all of this as the player's do. Wild monsters do not, but can be set up. Each combo is
/// kept for drawing (<see cref="Combos"/>). All numbers are first guesses for playtesting.
/// </summary>
public sealed partial class CombatSystem
{
    public const int CoverReach = 6;
    public static readonly Fix64 ScreenGap = Fix64.FromRatio(3, 2);
    /// <summary>How far from the archer a cover can stand and still catch its shots, and how far off the line from archer to shooter.</summary>
    public static readonly Fix64 CatchReach = Fix64.FromRatio(5, 2), CatchSide = Fix64.FromRatio(5, 4);
    public const int CoverPercent = 50;
    /// <summary>Ticks a cover holds after the archer was last aimed at, and ticks before a soldier whose cover ended covers again.</summary>
    public const int CoverTicks = 3 * Tps, CoverRest = 2 * Tps;
    public const int FreshTicks = 2 * Tps;
    public const int CheckPercent = 50;
    public const int ChargersMax = 3, ChargeRidersReach = 12, ChargeFootReach = 6;
    /// <summary>Columns from a rider charging it within which a spearman stops and stands to take the charge on its spear.</summary>
    public const int BraceReach = 5;
    public const int PincerPercent = 150;
    public const int FinisherPercent = 200;
    public const int ReelTicks = Tps, ReelFreeTicks = 6 * Tps;
    /// <summary>Ticks a combo is kept for drawing.</summary>
    public const int ComboShownTicks = 2 * Tps;

    /// <summary>
    /// True (the default) if soldiers make combo moves in this match. Off, nobody covers, stands to a charge, checks, pincers
    /// or finishes, and computer players train as they did without them: the match plays as one without combo moves, for
    /// comparing matches with and without them. Set before the first tick; a recorded match keeps it
    /// (<see cref="Rts.Sim.Replay.CommandLog.NoCombos"/>, the match runner's <c>--no-combos</c>).
    /// </summary>
    public bool Teamwork { get; set; } = true;

    /// <summary>A combo move on a tick: what, who made it (unit ids), the partner whose work it finished, the foe, where, and whether the blow killed.</summary>
    public readonly record struct ComboMove(long Tick, ComboKind Kind, int By, int Partner, int Target, Fix64 X, int Y, Fix64 Z, bool Killed = false);

    private readonly List<ComboMove> _combos = new();
    private readonly List<int> _comboNear = new();
    // Per unit, this tick: the enemy shooter aiming at it (a unit index), or -1.
    private int[] _aimedBy = Array.Empty<int>();
    // Whether the blow being struck now is a rider's first in a charge (worked out in Hit before Fought).
    private bool _freshBlow;

    /// <summary>Combo moves of the last <see cref="ComboShownTicks"/>, for drawing; not part of the state.</summary>
    public IReadOnlyList<ComboMove> Combos => _combos;

    public long ShieldCovers { get; private set; }
    public long SpearChecks { get; private set; }
    public long CounterCharges { get; private set; }
    public long Pincers { get; private set; }
    public long ComboFinishers { get; private set; }

    /// <summary>True if unit i is reeling from a set-up now.</summary>
    public bool IsReeling(int i) => (uint)i < (uint)U.Count && U.Reeling[i] > 0;

    /// <summary>True if unit i stands covering an archer of its side now.</summary>
    public bool IsCovering(int i) => (uint)i < (uint)U.Count && U.Covering[i] != 0;

    /// <summary>
    /// Each tick, after the grid is built: reeling and covers wear off, who is aimed at is marked, and free foot soldiers
    /// take up covers for archers that are aimed at and have none.
    /// </summary>
    private void StepCombos()
    {
        var u = U;
        long tick = _sim.Tick;
        int old = 0;
        while (old < _combos.Count && _combos[old].Tick <= tick - ComboShownTicks) old++;
        _combos.RemoveRange(0, old);
        if (_aimedBy.Length < u.Capacity) _aimedBy = new int[u.Capacity];
        for (int i = 0; i < u.Count; i++)
        {
            _aimedBy[i] = -1;
            if (u.Reeling[i] > 0 && --u.Reeling[i] == 0) u.ReelBy[i] = u.ReelOwner[i] = 0;
            if (u.ReelFree[i] > 0) u.ReelFree[i]--;
            if (u.CoverWait[i] > 0) u.CoverWait[i]--;
        }
        // Who is aimed at: each shooter's target, if it is a ranged unit of a player's within the shot's reach.
        for (int m = 0; m < u.Count; m++)
        {
            if (u.Hp[m] <= 0 || u.Target[m] == 0) continue;
            var def = Def(m);
            if (!def.IsRanged || def.Splash > Fix64.Zero || def.Lobs) continue;
            int t = u.IndexOf(u.Target[m]);
            if (t < 0 || _aimedBy[t] >= 0 || !Coverable(t) || !Within(m, t, Reach(m, def, t) + Fix64.FromInt(2))) continue;
            _aimedBy[t] = m;
        }
        // Covers hold, end, or are taken up.
        for (int c = 0; c < u.Count; c++)
        {
            if (u.Covering[c] == 0) continue;
            int a = u.IndexOf(u.Covering[c]);
            if (a >= 0 && _aimedBy[a] >= 0)
            {
                u.CoverFrom[c] = u.Id[_aimedBy[a]];
                u.CoverLeft[c] = CoverTicks;
            }
            else if (u.CoverLeft[c] > 0) u.CoverLeft[c]--;
            if (a < 0 || u.Hp[a] <= 0 || u.CoverLeft[c] == 0 || !FreeToCover(c, a) || !Within(c, a, Fix64.FromInt(CoverReach + 2))) EndCover(c);
        }
        if (!Teamwork) return;
        for (int a = 0; a < u.Count; a++)
        {
            if (_aimedBy[a] < 0 || ShieldOf(a) >= 0) continue;
            Near(u.X[a], u.Y[a], u.Z[a], Fix64.FromInt(CoverReach), 3, u.Owner[a], allies: true, _comboNear);
            int best = -1;
            Fix64 bestD = Fix64.MaxValue;
            foreach (int c in _comboNear)
            {
                if (u.Covering[c] != 0 || u.CoverWait[c] > 0 || !FreeToCover(c, -1)) continue;
                Fix64 dx = u.X[c] - u.X[a], dz = u.Z[c] - u.Z[a];
                Fix64 d = dx * dx + dz * dz;
                if (d < bestD || (d == bestD && u.Id[c] < u.Id[best])) (best, bestD) = (c, d);
            }
            if (best < 0) continue;
            u.Covering[best] = u.Id[a];
            u.CoverFrom[best] = u.Id[_aimedBy[a]];
            u.CoverLeft[best] = CoverTicks;
        }
    }

    /// <summary>True if unit a is an archer that can be covered: a player's unit of the ranged role, on the ground.</summary>
    private bool Coverable(int a)
    {
        var u = U;
        if (u.Owner[a] >= Simulation.WildPlayer || u.Hp[a] <= 0 || u.Aboard[a] != 0 || Aloft(a)) return false;
        var def = Def(a);
        return def.Role == UnitRole.Ranged && !def.Machine && !def.IsBoat;
    }

    /// <summary>
    /// True if unit c is a foot soldier free to stand cover (for archer a it covers already, or -1 to take one up): line or
    /// heavy infantry fighting on its own, not locked in a melee, not holding its ground, and not walking where it was sent
    /// (its own walk to its place between the archer and the shooter aside).
    /// </summary>
    private bool FreeToCover(int c, int a)
    {
        var u = U;
        if (u.Hp[c] <= 0 || !Sensible(c) || Spared(c) || u.Rout[c] > 0 || Rooted(c) || u.Penned[c] != 0 || u.RunStage[c] != 0) return false;
        if (u.Combat[c] is CombatOrder.Attack or CombatOrder.Guard or CombatOrder.Explore) return false;
        var def = Def(c);
        if (def.Role is not (UnitRole.LineInfantry or UnitRole.HeavyInfantry) || def.IsRanged || def.OneOfAKind || !def.CanAttack || def.Speed <= Fix64.Zero) return false;
        if (u.Job[c] != UnitJob.None || u.Called[c] != 0 || u.Stance[c] == UnitStance.Hold || HoldsGround(c, u.Combat[c]) || Locked(c)) return false;
        if (u.Order[c] == UnitOrder.Move && !u.FightsOnTheWay(c))
        {
            // Walking where it was sent: no cover, unless that walk is its own to its place.
            int s = a >= 0 ? u.IndexOf(u.CoverFrom[c]) : -1;
            if (s < 0) return false;
            var (x, z) = CoverSpot(a, s);
            if (Math.Abs(u.OrderX[c] - x.FloorToInt()) > 2 || Math.Abs(u.OrderZ[c] - z.FloorToInt()) > 2) return false;
        }
        return true;
    }

    /// <summary>The unit covering archer a now (an index), or -1.</summary>
    private int ShieldOf(int a)
    {
        var u = U;
        Near(u.X[a], u.Y[a], u.Z[a], Fix64.FromInt(CoverReach + 2), 3, u.Owner[a], allies: true, _comboNear);
        foreach (int c in _comboNear)
            if (u.Covering[c] == u.Id[a]) return c;
        return -1;
    }

    private void EndCover(int c)
    {
        var u = U;
        u.Covering[c] = u.CoverFrom[c] = u.CoverLeft[c] = 0;
        u.CoverWait[c] = CoverRest;
    }

    /// <summary>
    /// In <see cref="StepUnit"/>: a soldier standing cover walks to its place between the archer and the shooter and
    /// stands there (true), or fights as ever (false) once a foe is within its reach.
    /// </summary>
    private bool Cover(int c)
    {
        var u = U;
        if (u.Covering[c] == 0) return false;
        int a = u.IndexOf(u.Covering[c]), s = u.IndexOf(u.CoverFrom[c]);
        if (a < 0 || s < 0)
        {
            EndCover(c);
            return false;
        }
        var (x, z) = CoverSpot(a, s);
        Fix64 dx = x - u.X[c], dz = z - u.Z[c];
        u.Target[c] = u.TargetBuilding[c] = 0;
        if (dx * dx + dz * dz <= Fix64.Half * Fix64.Half)
        {
            if (u.Order[c] == UnitOrder.Move) Halt(c);
            return true;
        }
        if (u.Order[c] != UnitOrder.Move || ((_sim.Tick + u.Id[c]) & 7) == 0)
        {
            var (gx, gz, gy) = _sim.StandingGoal(x.FloorToInt(), z.FloorToInt(), u.Y[a]);
            if (Math.Abs(gy - u.Y[a]) <= 2) _sim.SendUnit(c, gx, gz, gy);
        }
        return true;
    }

    /// <summary>Where a soldier covering archer a from shooter s stands: <see cref="ScreenGap"/> from the archer towards the shooter.</summary>
    private (Fix64 X, Fix64 Z) CoverSpot(int a, int s)
    {
        var u = U;
        Fix64 dx = u.X[s] - u.X[a], dz = u.Z[s] - u.Z[a];
        Fix64 len = Fix64.Sqrt(dx * dx + dz * dz);
        if (len < Fix64.FromRatio(1, 4)) return (u.X[a], u.Z[a]);
        return (u.X[a] + dx * ScreenGap / len, u.Z[a] + dz * ScreenGap / len);
    }

    /// <summary>In <see cref="Hit"/>: the cover that catches shooter i's shot at archer t (an index), or -1.</summary>
    private int Catcher(int i, UnitDef def, int t)
    {
        var u = U;
        if (!Teamwork || !def.IsRanged || def.Splash > Fix64.Zero || def.Lobs || !Coverable(t)) return -1;
        Fix64 sx = u.X[i] - u.X[t], sz = u.Z[i] - u.Z[t];
        Fix64 len = Fix64.Sqrt(sx * sx + sz * sz);
        if (len < Fix64.One) return -1;
        sx /= len;
        sz /= len;
        Near(u.X[t], u.Y[t], u.Z[t], CatchReach, 2, u.Owner[t], allies: true, _comboNear);
        foreach (int c in _comboNear)
        {
            if (u.Covering[c] != u.Id[t] || u.Hp[c] <= 0 || _pending[c] >= u.Hp[c]) continue;
            Fix64 cx = u.X[c] - u.X[t], cz = u.Z[c] - u.Z[t];
            Fix64 along = cx * sx + cz * sz, side = Fix64.Abs(cx * sz - cz * sx);
            if (along > Fix64.Zero && along < len && side <= CatchSide) return c;
        }
        return -1;
    }

    /// <summary>The cover c caught shooter i's shot at archer t: counted and kept for drawing.</summary>
    private void Caught(int i, int c, int t)
    {
        var u = U;
        ShieldCovers++;
        _combos.Add(new ComboMove(_sim.Tick, ComboKind.ShieldCover, u.Id[c], u.Id[t], u.Id[i], u.X[c], u.Y[c], u.Z[c]));
    }

    /// <summary>True if unit t can be set up: alive, a player's or wild, and none of the kinds that never reel.</summary>
    private bool Settable(int t)
    {
        var u = U;
        if (u.Hp[t] <= 0 || u.ReelFree[t] > 0 || !Staggerable(t) || Def(t).OneOfAKind || IsBoss(t) || InDuel(t)) return false;
        return true;
    }

    /// <summary>Unit t reels from a set-up by unit by.</summary>
    private void Reel(int by, int t)
    {
        var u = U;
        u.Reeling[t] = ReelTicks;
        u.ReelFree[t] = ReelFreeTicks;
        u.ReelBy[t] = u.Id[by];
        u.ReelOwner[t] = u.Owner[by] + 1;
        u.Stunned[t] = Math.Max(u.Stunned[t], ReelTicks);
        u.Cooldown[t] = Math.Max(u.Cooldown[t], ReelTicks);
    }

    /// <summary>
    /// In <see cref="Wound"/>, for a blow (not a splash) of unit i on unit t that got past t's shield: the damage after
    /// any combo it makes (a finisher on a reeling foe, a pincer from behind, a spear checking a charge).
    /// </summary>
    private int ComboBlow(int i, UnitDef def, int t, int damage)
    {
        var u = U;
        if (!Teamwork || damage <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0 || def.Machine || def.IsBoat) return damage;
        int owner = u.Owner[i];
        // A reeling foe, set up by another of the striker's side: the finishing blow.
        if (u.Reeling[t] > 0 && u.ReelOwner[t] == owner + 1 && u.ReelBy[t] != u.Id[i])
        {
            int partner = u.ReelBy[t];
            u.Reeling[t] = 0;
            u.ReelBy[t] = u.ReelOwner[t] = 0;
            u.Stunned[t] = Math.Min(u.Stunned[t], 1);
            damage = damage * FinisherPercent / 100;
            ComboFinishers++;
            bool kills = damage >= u.Hp[t] - _pending[t];
            _combos.Add(new ComboMove(_sim.Tick, ComboKind.Finisher, u.Id[i], partner, u.Id[t], u.X[t], u.Y[t], u.Z[t], kills));
            return damage;
        }
        if (def.IsRanged || u.Owner[t] == owner) return damage;
        // A spearman standing to a charge takes it on the point: the rider reels.
        if (u.Owner[t] < Simulation.WildPlayer && def.Role == UnitRole.Cavalry && _freshBlow && Def(t).Role == UnitRole.LineInfantry
            && !u.ShieldWall[t] && u.Order[t] != UnitOrder.Move && u.Order[t] != UnitOrder.Chase && u.Hp[t] > 0 && u.Rout[t] == 0 && Settable(i))
        {
            Reel(t, i);
            SpearChecks++;
            _combos.Add(new ComboMove(_sim.Tick, ComboKind.SpearCheck, u.Id[t], 0, u.Id[i], u.X[t], u.Y[t], u.Z[t]));
            CounterCharge(t, i);
            return Math.Max(1, damage * CheckPercent / 100);
        }
        // A foe locked with another of the striker's side, struck from behind: the pincer.
        if (u.Target[t] != 0 && Settable(t) && !FromFront(i, t))
        {
            int p = u.IndexOf(u.Target[t]);
            if (p >= 0 && p != i && u.Owner[p] == owner && u.Hp[p] > 0 && Def(p).Role != def.Role && Within(t, p, Reach(t, Def(t), p) + Fix64.One))
            {
                Reel(i, t);
                Pincers++;
                _combos.Add(new ComboMove(_sim.Tick, ComboKind.Pincer, u.Id[i], u.Id[p], u.Id[t], u.X[t], u.Y[t], u.Z[t]));
                return damage * PincerPercent / 100;
            }
        }
        return damage;
    }

    /// <summary>
    /// True if unit i, out of reach of its target t, stands and lets it come: a player's spearman (line infantry that
    /// fights hand to hand, not in a shield wall, not sent at that unit by name) whose target is a rider of another
    /// player charging it (the rider's own target, coming on, its blow still a charge, able to be set up) within
    /// <see cref="BraceReach"/> columns. Standing, it checks the charge on its spear; walking to meet it, it would not.
    /// </summary>
    private bool Braces(int i, UnitDef def, int t)
    {
        var u = U;
        if (!Teamwork || u.Owner[i] >= Simulation.WildPlayer || def.Role != UnitRole.LineInfantry || def.IsRanged || u.ShieldWall[i] || u.Illusion[i] > 0) return false;
        if (u.Combat[i] == CombatOrder.Attack || u.Owner[t] >= Simulation.WildPlayer || u.Owner[t] == u.Owner[i]) return false;
        var foe = Def(t);
        if (foe.Role != UnitRole.Cavalry || foe.IsRanged || foe.Machine || foe.IsBoat) return false;
        if (u.Target[t] != u.Id[i] || u.Order[t] != UnitOrder.Chase || !Settable(t)) return false;
        if (u.LastFight[t] != 0 && _sim.Tick - u.LastFight[t] < FreshTicks) return false;
        return Within(i, t, Fix64.FromInt(BraceReach));
    }

    /// <summary>True if unit i is a spearman standing to take the charge of the rider coming at it (see <see cref="Braces"/>).</summary>
    public bool StandsToCharge(int i)
    {
        var u = U;
        if (u.Hp[i] <= 0 || u.Target[i] == 0 || u.Order[i] != UnitOrder.Idle) return false;
        int t = u.IndexOf(u.Target[i]);
        return t >= 0 && u.Hp[t] > 0 && Braces(i, Def(i), t);
    }

    /// <summary>Spearman s checked rider r: up to <see cref="ChargersMax"/> free soldiers of s's side go for r.</summary>
    private void CounterCharge(int s, int r)
    {
        var u = U;
        Near(u.X[r], u.Y[r], u.Z[r], Fix64.FromInt(ChargeRidersReach), 3, u.Owner[s], allies: true, _comboNear);
        int sent = 0;
        // Riders first, then foot, each the nearest first (the grid's order breaks ties).
        for (int pass = 0; pass < 2 && sent < ChargersMax; pass++)
        {
            while (sent < ChargersMax)
            {
                int best = -1;
                Fix64 bestD = Fix64.MaxValue;
                foreach (int j in _comboNear)
                {
                    if (j == s || u.Target[j] == u.Id[r]) continue;
                    var def = Def(j);
                    if ((def.Role == UnitRole.Cavalry) != (pass == 0) || def.IsRanged || !def.CanAttack || def.Machine || def.IsBoat) continue;
                    if (!Sensible(j) || !FreeToDodge(j) || Locked(j) || u.Job[j] != UnitJob.None || u.Covering[j] != 0) continue;
                    if (u.Combat[j] is CombatOrder.Attack or CombatOrder.Guard or CombatOrder.Explore) continue;
                    Fix64 dx = u.X[j] - u.X[r], dz = u.Z[j] - u.Z[r];
                    Fix64 d = dx * dx + dz * dz;
                    int reach = pass == 0 ? ChargeRidersReach : ChargeFootReach;
                    if (d > Fix64.FromInt(reach * reach)) continue;
                    if (d < bestD) (best, bestD) = (j, d);
                }
                if (best < 0) break;
                u.Target[best] = u.Id[r];
                u.TargetBuilding[best] = 0;
                u.ChaseRetry[best] = 0;
                CounterCharges++;
                sent++;
                _combos.Add(new ComboMove(_sim.Tick, ComboKind.CounterCharge, u.Id[best], u.Id[s], u.Id[r], u.X[best], u.Y[best], u.Z[best]));
            }
        }
    }
}
