using System;

namespace Rts.Sim.Units;

/// <summary>
/// Cavalry charges (see "Cavalry charges" under Combat in docs/rules.md, <c>ChargeTests</c>): a rider's charge builds
/// up, lands with weight, and is stopped by a braced line of spears; and a rider fighting on its own picks its moment.
/// <list type="bullet">
/// <item><b>The run</b>: every melee rider (<see cref="Charger"/>: the cavalry role, not a mounted archer, not a goring
/// tusker, which has its own run in <c>CombatSystem.Gore.cs</c>) counts the columns it rides (in the gore run's
/// <see cref="UnitStore.GoreRun"/>, looked at once a tick before anyone strikes). Standing still for more than
/// <see cref="GoreRest"/> ticks or striking any blow starts it again. A wheel out of a fight counts: it is the run-up
/// for the next charge.</item>
/// <item><b>The gallop</b>: riding down an enemy unit, a rider goes faster the longer its run, up to
/// <see cref="GallopPercent"/> more at <see cref="ChargeRun"/> columns (<see cref="GallopOf"/>), so a charge visibly
/// gathers pace.</item>
/// <item><b>The impact</b>: a rider's blow at a unit after a run of <see cref="ChargeRun"/> columns or more is a charge.
/// It deals <see cref="ImpactPercent"/> more, knocks the struck down for <see cref="ImpactDownTicks"/> and shakes it
/// (<see cref="ImpactMorale"/> morale), and bowls over up to <see cref="BowlMost"/> more of the rider's foes on foot
/// within <see cref="BowlReach"/> columns of it, each taking <see cref="BowlPercent"/> of the rider's blow and
/// knocked down for <see cref="BowlDownTicks"/> (<see cref="BowlMorale"/> morale). Riders, machines, ships,
/// heroes, bosses, one of a kind and monsters keep their feet (they take the blow all the same).</item>
/// <item><b>Braced spears</b>: a charge into a standing spearman is checked on the point (the spear check of
/// <c>CombatSystem.Combos.cs</c>); one into the front of a shield wall is repelled (<c>CombatSystem.ShieldWall.cs</c>);
/// and one at a unit with a standing spearman of its side within <see cref="HedgeReach"/> columns of it lands on the
/// hedge of points (<see cref="Hedged"/>): none of these is an impact, so a braced line of spears stops a charge dead.</item>
/// <item><b>Picking the moment</b> (a player's riders fighting on their own, a computer player's too): weighing targets
/// (battle sense) a rider counts a standing spearman or a shield wall at <see cref="BracedWeight"/> percent of its
/// distance (one behind a hedge of them too), a wavering foe (morale at most <see cref="WaverMorale"/>) at <see cref="WaverWeight"/> and a foe already
/// fighting another of the rider's side (a flank to hit) at <see cref="EngagedWeight"/>.</item>
/// <item><b>Wheeling</b>: a rider that has struck <see cref="WheelAfter"/> blows since it came in and is held in a melee
/// (an enemy melee soldier going for it, or its target fighting back hand to hand, within <see cref="WheelClose"/>
/// columns) pulls out: it rides <see cref="WheelRun"/> columns straight away from its target, not fighting, then picks
/// its next target and charges again. Not one with a foe nearly dead in front of it, nor on an attack order, a guard,
/// holding its ground, in a duel or aboard.</item>
/// </list>
/// The numbers are first guesses for playtesting.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Columns a rider rides before its next blow is a charge.</summary>
    public const int ChargeRun = 6;
    /// <summary>Percent faster a rider riding down a foe goes at the end of a full run (less on the way to it).</summary>
    public const int GallopPercent = 30;
    /// <summary>Percent more a charge's blow deals.</summary>
    public const int ImpactPercent = 75;
    /// <summary>Ticks a unit struck by a charge is knocked down for.</summary>
    public const int ImpactDownTicks = 3 * Tps / 4;
    /// <summary>Morale the unit struck by a charge loses.</summary>
    public const int ImpactMorale = 15;
    /// <summary>The most foes beside the struck that a charge bowls over.</summary>
    public const int BowlMost = 2;
    /// <summary>Columns from the struck within which a charge bowls foes over.</summary>
    public static readonly Fix64 BowlReach = Fix64.FromRatio(3, 2);
    /// <summary>Percent of the rider's blow each foe bowled over takes.</summary>
    public const int BowlPercent = 40;
    /// <summary>Ticks a foe bowled over is down for.</summary>
    public const int BowlDownTicks = Tps / 2;
    /// <summary>Morale each foe bowled over loses.</summary>
    public const int BowlMorale = 10;
    /// <summary>Columns from the struck within which a standing spearman of its side makes the charge land on its hedge.</summary>
    public const int HedgeReach = 2;
    /// <summary>Weight (percent of the squared distance) a rider gives a braced foe: a standing spearman or a shield wall.</summary>
    public const int BracedWeight = 300;
    /// <summary>Weight a rider gives a wavering foe (morale at most <see cref="WaverMorale"/>).</summary>
    public const int WaverWeight = 60;
    /// <summary>Morale at or below which a foe is wavering, for a rider picking its charge.</summary>
    public const int WaverMorale = 50;
    /// <summary>Weight a rider gives a foe already fighting another unit of its side: its flank is open.</summary>
    public const int EngagedWeight = 70;
    /// <summary>Blows a rider strikes in a melee before it may wheel out of it.</summary>
    public const int WheelAfter = 2;
    /// <summary>Columns within which an enemy melee soldier holds a rider in the melee.</summary>
    public const int WheelClose = 2;
    /// <summary>Columns a rider rides out of the melee before it turns to charge again.</summary>
    public const int WheelRun = 10;
    /// <summary>Ticks a wheel lasts at most (it ends sooner on arrival).</summary>
    public const int WheelTicks = 3 * Tps;

    /// <summary>
    /// True (the default) if riders charge in this match: off, there is no gallop, no impact and no wheeling (the spear
    /// check and the rest stay), for comparing fights with and without (the playtest fight runner).
    /// </summary>
    public bool Charges { get; set; } = true;

    /// <summary>Charges that landed (an impact) since the match began.</summary>
    public long ChargeImpacts { get; private set; }
    /// <summary>Foes bowled over by charges since the match began (the struck not counted).</summary>
    public long BowledOver { get; private set; }
    /// <summary>Charges stopped on braced spears or a shield wall since the match began (no impact).</summary>
    public long ChargesStopped { get; private set; }
    /// <summary>Times a rider wheeled out of a melee to charge again since the match began.</summary>
    public long Wheels { get; private set; }

    // Whether the blow being struck now is a charge (worked out in Hit, used in Wound), and whether it landed.
    private bool _charging, _impacted;
    private int _chargeBy = -1;
    private readonly System.Collections.Generic.List<int> _hedgeNear = new();

    /// <summary>True if a unit of this kind charges: a melee rider (the cavalry role) that does not gore.</summary>
    public static bool Charger(UnitDef def) => def.Role == UnitRole.Cavalry && !def.IsRanged && def.CanAttack && !def.IsBoat && !def.Machine && def.Gore == null;

    /// <summary>True if unit i is down, bowled over by a charge.</summary>
    public bool IsDowned(int i) => (uint)i < (uint)U.Count && U.Downed[i] > 0;

    /// <summary>True if rider i has run far enough that its next blow at a unit is a charge.</summary>
    public bool ChargeReady(int i) => Charges && (uint)i < (uint)U.Count && Charger(Def(i)) && U.GoreRun[i] >= Fix64.FromInt(ChargeRun);

    /// <summary>True if rider i is wheeling out of a melee to charge again.</summary>
    public bool IsWheeling(int i) => (uint)i < (uint)U.Count && U.Wheel[i] > 0;

    /// <summary>
    /// Once a tick, before anyone strikes: knocks wear off, wheels count down, and every charger's run grows by the
    /// columns it rode since the last look (as a gore's run), or is lost once it has stood still for more than
    /// <see cref="GoreRest"/>. Aboard, penned, stunned, broken or subdued, a rider runs nothing.
    /// </summary>
    private void StepCharges()
    {
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Downed[i] > 0) u.Downed[i]--;
            if (u.Wheel[i] > 0 && (--u.Wheel[i] == 0 || u.Kite[i] == 0 || u.Order[i] != UnitOrder.Move))
            {
                u.Wheel[i] = 0;
                u.RiderBlows[i] = 0;
            }
            var def = Def(i);
            if (!Charger(def)) continue;
            Fix64 dx = Fix64.Abs(u.X[i] - u.GoreX[i]), dz = Fix64.Abs(u.Z[i] - u.GoreZ[i]);
            u.GoreX[i] = u.X[i];
            u.GoreZ[i] = u.Z[i];
            if (!Charges || u.Aboard[i] != 0 || u.Penned[i] != 0 || u.Stunned[i] > 0 || u.Rout[i] > 0 || u.Subdued[i])
            {
                u.GoreRun[i] = Fix64.Zero;
                u.GoreStill[i] = 0;
                continue;
            }
            Fix64 step = dx > dz ? dx : dz;
            if (step > Fix64.Zero)
            {
                // A jump (a fairy path, put ashore) is not a run: count at most a sprint's step.
                if (u.GoreRun[i] < Fix64.FromInt(4 * ChargeRun)) u.GoreRun[i] += step > Fix64.One ? Fix64.One : step;
                u.GoreStill[i] = 0;
            }
            else if (++u.GoreStill[i] > GoreRest) u.GoreRun[i] = Fix64.Zero;
        }
    }

    /// <summary>
    /// Percent faster rider i goes now for its gallop: riding down an enemy unit (chasing it), the share of a full run it
    /// has ridden of <see cref="GallopPercent"/>; else 0.
    /// </summary>
    public int GallopOf(int i)
    {
        var u = U;
        if (!Charges || (uint)i >= (uint)u.Count || u.Order[i] != UnitOrder.Chase || u.Target[i] == 0 || u.Wheel[i] > 0) return 0;
        if (!Charger(Def(i))) return 0;
        Fix64 run = u.GoreRun[i];
        if (run <= Fix64.Zero) return 0;
        if (run >= Fix64.FromInt(ChargeRun)) return GallopPercent;
        return (run * GallopPercent / ChargeRun).FloorToInt();
    }

    /// <summary>From <see cref="Hit"/>, for any blow unit i strikes: whether it is a charge (see <see cref="ChargeReady"/>); its run starts again.</summary>
    private void ChargeBlow(int i, UnitDef def)
    {
        _charging = _impacted = false;
        if (!Charger(def)) return;
        _charging = ChargeReady(i) && U.Illusion[i] == 0;
        _chargeBy = i;
        U.GoreRun[i] = Fix64.Zero;
        U.GoreStill[i] = 0;
    }

    /// <summary>
    /// In <see cref="Wound"/>, for a charge's blow (not a splash) of rider i on unit t that got past t's shield: the damage
    /// it deals. Checked on a spear (<paramref name="checkedOnSpear"/>), into the front of a shield wall or onto a hedge of
    /// spears it is no impact; else it deals <see cref="ImpactPercent"/> more and knocks t down.
    /// </summary>
    private int ChargeImpact(int i, UnitDef def, int t, int damage, bool checkedOnSpear)
    {
        _charging = false;
        var u = U;
        // A boss takes a charge as an ordinary blow: horses break lines, not giants.
        if (damage <= 0 || u.Owner[t] == u.Owner[i] || IsBoss(t)) return damage;
        if (checkedOnSpear || (u.ShieldWall[t] && InFrontOfWall(i, t)) || Hedged(i, t))
        {
            ChargesStopped++;
            return damage;
        }
        ChargeImpacts++;
        _impacted = true;
        Knock(i, t, ImpactDownTicks, ImpactMorale);
        _combos.Add(new ComboMove(_sim.Tick, ComboKind.ChargeImpact, u.Id[i], 0, u.Id[t], u.X[t], u.Y[t], u.Z[t],
            damage * (100 + ImpactPercent) / 100 >= u.Hp[t] - _pending[t]));
        return damage * (100 + ImpactPercent) / 100;
    }

    /// <summary>
    /// True if rider i's charge at unit t lands on a hedge of spears: a spearman of t's side (line infantry that fights
    /// hand to hand, standing, not broken) within <see cref="HedgeReach"/> columns of t, t itself not counted (its own
    /// check is the spear check).
    /// </summary>
    private bool Hedged(int i, int t)
    {
        var u = U;
        Near(u.X[t], u.Y[t], u.Z[t], Fix64.FromInt(HedgeReach), MeleeHeight, u.Owner[t], allies: true, _hedgeNear);
        foreach (int s in _hedgeNear)
            if (s != t && Bristles(s)) return true;
        return false;
    }

    /// <summary>True if unit s is a braced spear: a spearman (line infantry, hand to hand) standing still, not broken, not subdued.</summary>
    private bool Bristles(int s)
    {
        var u = U;
        var d = Def(s);
        return d.Role == UnitRole.LineInfantry && !d.IsRanged && d.CanAttack && u.Hp[s] > 0 && u.Rout[s] == 0 && !u.Subdued[s]
            && u.Order[s] is not (UnitOrder.Move or UnitOrder.Chase) && u.Downed[s] == 0 && u.Illusion[s] == 0;
    }

    /// <summary>True if unit t is knocked off its feet by a charge: not a rider, machine, ship, hero, boss, monster, treant or one of a kind.</summary>
    private bool Knockable(int t)
    {
        var d = Def(t);
        return Staggerable(t) && d.Rooted == 0 && !d.OneOfAKind && !IsBoss(t) && !d.Flies && d.Role is not (UnitRole.Cavalry or UnitRole.Monster or UnitRole.Siege);
    }

    /// <summary>Rider i's charge knocks unit t down for <paramref name="ticks"/> (if it can be) and shakes it; a treant stands firm.</summary>
    private void Knock(int i, int t, int ticks, int morale)
    {
        var u = U;
        // A treant (one that takes root) is a tree: horses neither bowl it over nor frighten it.
        if (Def(t).Rooted > 0) return;
        if (Frightened(t)) u.Morale[t] = Math.Max(0, u.Morale[t] - morale);
        if (!Knockable(t)) return;
        u.Downed[t] = Math.Max(u.Downed[t], ticks);
        u.Stunned[t] = Math.Max(u.Stunned[t], ticks);
        u.Cooldown[t] = Math.Max(u.Cooldown[t], ticks);
        Fix64 dx = u.X[t] - u.X[i], dz = u.Z[t] - u.Z[i];
        Fix64 len = Fix64.Sqrt(dx * dx + dz * dz);
        if (len > Fix64.Zero) (u.DownX[t], u.DownZ[t]) = ((dx * 100 / len).FloorToInt(), (dz * 100 / len).FloorToInt());
        else (u.DownX[t], u.DownZ[t]) = (0, 0);
    }

    /// <summary>
    /// After rider i's charge landed on unit t (from <see cref="Hit"/>): it bowls over up to <see cref="BowlMost"/> more
    /// foes on foot within <see cref="BowlReach"/> of t, nearest first, each taking <see cref="BowlPercent"/> of the blow.
    /// </summary>
    private int BowlOver(int i, UnitDef def, int t)
    {
        var u = U;
        _impacted = false;
        Near(u.X[t], u.Y[t], u.Z[t], BowlReach, MeleeHeight, u.Owner[i], allies: false, _comboNear);
        int dealt = 0;
        for (int n = 0; n < BowlMost; n++)
        {
            int best = -1;
            Fix64 bestD = Fix64.MaxValue;
            foreach (int j in _comboNear)
            {
                if (j == t || u.Hp[j] <= 0 || u.Downed[j] > 0 || !Knockable(j) || u.Aboard[j] != 0 || u.Engulfed[j] != 0 || u.Delving[j]) continue;
                Fix64 d = Dist2(t, j);
                if (d < bestD || (d == bestD && u.Id[j] < u.Id[best])) (best, bestD) = (j, d);
            }
            if (best < 0) break;
            dealt += Wound(i, def, best, splash: true, 0, BowlPercent).Damage;
            Knock(i, best, BowlDownTicks, BowlMorale);
            BowledOver++;
            _combos.Add(new ComboMove(_sim.Tick, ComboKind.Trampled, u.Id[i], u.Id[t], u.Id[best], u.X[best], u.Y[best], u.Z[best]));
        }
        return dealt;
    }

    /// <summary>Battle sense for a charger (see <see cref="TargetWeight"/>): percent of the squared distance it weighs enemy j at.</summary>
    private int ChargeWeight(int i, int j)
    {
        var u = U;
        if (!Charges) return 100;
        int w = 100;
        if (Bristles(j) || u.ShieldWall[j] || (u.Owner[j] < Simulation.WildPlayer && Hedged(i, j))) w = w * BracedWeight / 100;
        else if (u.Morale[j] <= WaverMorale && Frightened(j)) w = w * WaverWeight / 100;
        if (u.Target[j] != 0 && u.Target[j] != u.Id[i] && u.IndexOf(u.Target[j]) is var p && p >= 0 && u.Owner[p] == u.Owner[i])
            w = w * EngagedWeight / 100;
        return w;
    }

    /// <summary>
    /// Rider i has just struck enemy unit t (from <see cref="StepUnit"/>): it counts the blow and, held in the melee after
    /// <see cref="WheelAfter"/> blows, wheels out of it (see the top of this file).
    /// </summary>
    private void WheelOut(int i, UnitDef def, int t)
    {
        var u = U;
        if (!Charges || !Sensible(i) || def.Role != UnitRole.Cavalry || def.IsRanged || def.IsBoat || def.Machine) return;
        if (u.RiderBlows[i] < int.MaxValue) u.RiderBlows[i]++;
        if (u.RiderBlows[i] < WheelAfter || u.Hp[t] <= 0) return;
        if (u.Combat[i] is CombatOrder.Attack or CombatOrder.Guard || HoldsGround(i, u.Combat[i]) || u.ShieldWall[i]) return;
        if (u.Aboard[i] != 0 || InDuel(i) || _sim.Economy.WallUnder(i) != null) return;
        // A foe nearly dead in front of it: finish it first.
        if (u.Hp[t] - _pending[t] <= 2 * Math.Max(1, def.Damage)) return;
        if (!HeldInMelee(i, t)) return;
        Fix64 dx = u.X[i] - u.X[t], dz = u.Z[i] - u.Z[t];
        Fix64 len = Fix64.Sqrt(dx * dx + dz * dz);
        if (len <= Fix64.Zero) return;
        int gx = (u.X[i] + dx * WheelRun / len).FloorToInt(), gz = (u.Z[i] + dz * WheelRun / len).FloorToInt();
        if (gx < 0 || gz < 0 || gx >= _sim.World.SizeX || gz >= _sim.World.SizeZ) return;
        var (sx, sz, sy) = _sim.StandingGoal(gx, gz, u.Y[i]);
        if (Math.Abs(sy - u.Y[i]) > 2 || Math.Abs(sx - gx) > 2 || Math.Abs(sz - gz) > 2) return;
        _sim.SendUnit(i, sx, sz, sy);
        u.Target[i] = u.TargetBuilding[i] = 0;
        u.Kite[i] = WheelTicks;
        u.Wheel[i] = WheelTicks;
        u.RiderBlows[i] = 0;
        Wheels++;
    }

    /// <summary>True if rider i is held in a melee with its target t: an enemy melee soldier going for it, or t fighting back hand to hand, within <see cref="WheelClose"/>.</summary>
    private bool HeldInMelee(int i, int t)
    {
        var u = U;
        if (u.Target[t] == u.Id[i] && InTheWay(t)) return true;
        Near(u.X[i], u.Y[i], u.Z[i], Fix64.FromInt(WheelClose), MeleeHeight, u.Owner[i], allies: false, _near);
        foreach (int m in _near)
            if (u.Target[m] == u.Id[i] && InTheWay(m)) return true;
        return false;
    }
}
