using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>The ways an army changes how it fights to suit the enemy in front of it (see <c>ArmySystem.Tactics.cs</c>).</summary>
[Flags]
public enum ArmyTactic : ushort
{
    None = 0,
    /// <summary>The enemy hits an area (mages, catapults, giants): the army marches and stands spread out.</summary>
    Spread = 1,
    /// <summary>Enemy riders are charging it: the army stops, faces them in a line and locks shields if it can.</summary>
    Brace = 2,
    /// <summary>The enemy has casters, healers or engines: the army's riders go straight for them.</summary>
    Hunt = 4,
    /// <summary>The enemy is mostly archers and the army mostly melee: it closes on them fast, loose, drums beating.</summary>
    Rush = 8,
    /// <summary>The enemy is mostly slow melee and the army has archers: they keep out of its reach and shoot.</summary>
    Kite = 16,
    /// <summary>One great foe (a monster, a boss) is most of the enemy: everyone fights it at once, from all sides.</summary>
    GangUp = 32,
    /// <summary>An enemy colossus is near: those that hurt it most and the archers go at it, everyone near piles in while it is cracked open.</summary>
    Topple = 64,
    /// <summary>The army's own colossus is beset: its soldiers near turn on the foes at it, first those it is weak to.</summary>
    Escort = 128,
    /// <summary>Holding its ground with the enemy in sight but not yet on it: its soldiers throw up field works that suit the enemy (stakes against riders, trenches against archers, barricades otherwise), and pitch a camp in quiet times.</summary>
    DigIn = 256,
    /// <summary>Oozes that split under blades: its shots and casters go at them, nobody gangs up on one with blades, and those near one holding a soldier of its side cut it out.</summary>
    Scorch = 512,
    /// <summary>The enemy in sight: its archers take the high ground over them (ArmySystem.Terrain.cs).</summary>
    Perch = 1024,
    /// <summary>A stronger enemy coming at it: it draws them onto good ground of its own (a hill, a narrow way, bog before it against riders) rather than meet them in the open.</summary>
    Bait = 2048,
    /// <summary>Its riders keep to the open: they leave foes in the water and bog to the foot and step out of rough ground.</summary>
    OpenGround = 4096,
    /// <summary>Flyers that snatch soldiers up are about: its shots go at them, the one carrying a soldier of its side first, and its stragglers close up (ArmySystem.Talons.cs).</summary>
    Skyward = 8192,
}

/// <summary>
/// What an army makes of the enemy it faces (see <see cref="ArmySystem.ReadEnemy"/>): the enemy's weight in a fight
/// (<see cref="ArmySystem.Power"/>) in all and by kind, where the kinds that matter stand, and the player (not the wilds)
/// with the most weight there (<c>Lead</c>, -1 for none).
/// </summary>
public readonly record struct EnemyMix(
    long Total,
    long Area,
    long Riders,
    long Ranged,
    long SlowMelee,
    int Soft,
    int Big,
    bool Charging,
    int RiderX,
    int RiderZ,
    int RangedX,
    int RangedZ,
    int Lead = -1);

/// <summary>
/// Adapting to the enemy (see "Adapting to the enemy" under Armies in docs/rules.md): once a second an army going about
/// its goal reads the enemy soldiers and monsters its player sees within <see cref="SizeUpRadius"/> of its main body
/// (<see cref="ReadEnemy"/>) against its own main body, and picks the tactics that suit (<see cref="Army.Tactics"/>):
/// <list type="bullet">
/// <item><see cref="ArmyTactic.Spread"/>: area attackers are at least <see cref="SpreadPercent"/> of the enemy weight; the
/// army's marches stand each soldier <see cref="SpreadGap"/> columns from the next instead of shoulder to shoulder.</item>
/// <item><see cref="ArmyTactic.Brace"/>: riders are at least <see cref="BracePercent"/> of the enemy and one is charging it
/// within <see cref="BraceRadius"/> (none yet within <see cref="BraceNear"/>, and the army not already at grips), and the army
/// is not mostly riders itself; it stops, its main body forms a line facing
/// the riders, and those that can lock shields once they stand in it. It holds there until the riders strike home or turn away.</item>
/// <item><see cref="ArmyTactic.Hunt"/>: the enemy has casters, healers or siege engines in sight and the army has riders;
/// each rider attacks the nearest of them.</item>
/// <item><see cref="ArmyTactic.Rush"/>: the enemy is at least <see cref="RushPercent"/> ranged and the army at least
/// <see cref="RushMeleePercent"/> melee; its soldiers not yet fighting attack-move straight at the archers, loose, beating
/// war drums and on a forced march if they have them, instead of forming up under their arrows.</item>
/// <item><see cref="ArmyTactic.Kite"/>: the enemy is at least <see cref="KitePercent"/> melee slower than the army's
/// archers, and the archers are at least <see cref="KiteRangedPercent"/> of the army; an archer such a foe comes within
/// <see cref="KiteRadius"/> of steps <see cref="KiteBack"/> columns away from it, then shoots again.</item>
/// <item><see cref="ArmyTactic.GangUp"/>: one foe is at least <see cref="BigPercent"/> of the enemy weight and has at
/// least <see cref="BigHpTimes"/> times the army's average hit points; every soldier not hunting attacks it.</item>
/// </list>
/// Like the rest of the army's orders these are commands a player could give. On for a new army; the player can turn
/// it off (<see cref="ArmyTacticsCommand"/>). An army called to charge does not brace or kite. All numbers are first
/// guesses.
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>The share (percent) of the enemy weight in area attackers at which an army spreads out.</summary>
    public const int SpreadPercent = 20;

    /// <summary>Columns between soldiers of an army spread out.</summary>
    public const int SpreadGap = 3;

    /// <summary>The share (percent) of the enemy weight in riders at which an army braces for their charge.</summary>
    public const int BracePercent = 30;

    /// <summary>How near (columns) a charging enemy rider has to be for an army to brace.</summary>
    public const int BraceRadius = 20;

    /// <summary>
    /// A rider this near (columns) has struck home: the charge is over and the army fights it as it comes, braced no longer.
    /// </summary>
    public const int BraceNear = 4;

    /// <summary>How near (columns) the riders have to be before an army's soldiers in the brace line lock shields.</summary>
    public const int WallRadius = 10;

    /// <summary>The share (percent) of the enemy weight that is ranged at which a melee army rushes it.</summary>
    public const int RushPercent = 60;

    /// <summary>The share (percent) of the army's own weight that must be melee for it to rush archers.</summary>
    public const int RushMeleePercent = 50;

    /// <summary>The share (percent) of the enemy weight in slow melee at which an army's archers keep away from it.</summary>
    public const int KitePercent = 60;

    /// <summary>The share (percent) of the army's own weight that must be archers for them to keep away.</summary>
    public const int KiteRangedPercent = 30;

    /// <summary>How near (columns) a slow foe comes before an army's archer steps back from it.</summary>
    public const int KiteRadius = 5;

    /// <summary>How far (columns) an army's archer steps back from a slow foe.</summary>
    public const int KiteBack = 5;

    /// <summary>The share (percent) of the enemy weight one foe must be to be a great foe the army gangs up on.</summary>
    public const int BigPercent = 40;

    /// <summary>How many times the army's average hit points a great foe must have.</summary>
    public const int BigHpTimes = 4;

    /// <summary>Soldiers (ids) a tactic gave orders to at this step: the goal leaves them be.</summary>
    private readonly HashSet<int> _taken = new();

    /// <summary>
    /// True if the army adapts its tactics now: it is going about a goal (an army standing down only gathers and waits, as
    /// for reading the battle) and the player has not turned it off.
    /// </summary>
    private static bool AdaptsNow(Army a) => a.Adapts && a.Goal != ArmyGoal.None && a.State == ArmyState.Advancing;

    /// <summary>
    /// What the army makes of the enemy round its main body (see the class notes): the weight of the enemy soldiers and
    /// monsters the player sees within <see cref="SizeUpRadius"/> that still fight, and of those that hit an area, ride,
    /// shoot, or walk in melee slower than <paramref name="slowerThan"/>; how many are soft (casters, healers, engines);
    /// the great foe (index, or -1); whether a rider is charging the army; and where the riders and the ranged stand.
    /// </summary>
    public EnemyMix ReadEnemy(Army a, Fix64 slowerThan)
    {
        var u = U;
        long total = 0, area = 0, riders = 0, ranged = 0, slow = 0, rx = 0, rz = 0, gx = 0, gz = 0;
        int soft = 0, nr = 0, ng = 0, big = -1;
        long bigP = 0;
        bool charging = false, home = false;
        Array.Clear(_leadWeight);
        long r2 = (long)SizeUpRadius * SizeUpRadius, b2 = (long)BraceRadius * BraceRadius, n2 = (long)BraceNear * BraceNear;
        for (int t = 0; t < u.Count; t++)
        {
            if (u.Rout[t] > 0 || !Raider(a.Owner, t)) continue;
            int tx = u.X[t].FloorToInt(), tz = u.Z[t].FloorToInt();
            long d = Dist2(tx, tz, a.PosX, a.PosZ);
            if (d > r2 || !_sim.Vision.SeesUnit(a.Owner, t)) continue;
            long p = Power(t);
            if (p == 0) continue;
            var def = _sim.Content.Units[u.Def[t]];
            total += p;
            if (APlayer(u.Owner[t])) _leadWeight[u.Owner[t]] += p;
            if (def.Splash > Fix64.Zero && !def.BuildingsOnly) area += p;
            if (Soft(def)) soft++;
            if (p > bigP || p == bigP && big >= 0 && u.Id[t] < u.Id[big]) (big, bigP) = (t, p);
            if (def.IsRanged)
            {
                ranged += p;
                gx += tx;
                gz += tz;
                ng++;
            }
            else if (def.Role == UnitRole.Cavalry)
            {
                riders += p;
                rx += tx;
                rz += tz;
                nr++;
                if (d <= b2 && Charges(a, t)) charging = true;
                if (d <= n2) home = true;
            }
            else if (def.Speed < slowerThan && !def.BuildingsOnly && !def.Machine) slow += p;
        }
        // A great foe: much of the enemy's weight in one, and far tougher than the army's soldiers.
        if (big >= 0 && (bigP * 100 < total * BigPercent || _sim.MaxHpOf(big) < BigHpTimes * AverageHp(a))) big = -1;
        int lead = -1;
        for (int p = 0; p < _leadWeight.Length; p++)
            if (_leadWeight[p] > 0 && (lead < 0 || _leadWeight[p] > _leadWeight[lead])) lead = p;
        return new EnemyMix(total, area, riders, ranged, slow, soft, big, charging && !home,
            nr > 0 ? (int)(rx / nr) : a.PosX, nr > 0 ? (int)(rz / nr) : a.PosZ,
            ng > 0 ? (int)(gx / ng) : a.PosX, ng > 0 ? (int)(gz / ng) : a.PosZ, lead);
    }

    /// <summary>The weight of each player's soldiers in sight, as <see cref="ReadEnemy"/> sums it.</summary>
    private readonly long[] _leadWeight = new long[Simulation.WildPlayer];

    /// <summary>True if a unit of this kind is soft and worth riding down: a caster, a healer or a siege engine.</summary>
    private static bool Soft(UnitDef def) =>
        !def.IsBoat && (def.Role is UnitRole.Caster or UnitRole.Siege || def.Heal > 0 || def.Machine);

    /// <summary>True if a unit of this kind hunts: a melee rider (the cavalry role) or a flyer, which goes over the line to them.</summary>
    private static bool Hunter(UnitDef def) => def.Role is (UnitRole.Cavalry or UnitRole.Flyer) && !def.IsRanged && def.CanAttack && !def.IsBoat;

    /// <summary>True if a unit of this kind is an archer that keeps away from slow foes: of the ranged role, not a machine.</summary>
    private static bool Skirmisher(UnitDef def) => def.Role == UnitRole.Ranged && def.IsRanged && !def.Machine && !def.IsBoat && def.MinRange == Fix64.Zero;

    /// <summary>True if enemy rider t is charging the army: fighting one of its player's units, or bound for its main body.</summary>
    private bool Charges(Army a, int t)
    {
        var u = U;
        if (u.Target[t] != 0 && u.IndexOf(u.Target[t]) is var v && v >= 0 && u.Owner[v] == a.Owner) return true;
        return u.Order[t] != UnitOrder.Idle && !Far(u.DestX[t], u.DestZ[t], a.PosX, a.PosZ, GatherRadius);
    }

    /// <summary>The army's average most hit points, over its soldiers in the main body (1 with none).</summary>
    private int AverageHp(Army a)
    {
        long sum = 0;
        int n = 0;
        foreach (var m in a.Roll)
        {
            if (!m.InBody || U.IndexOf(m.Id) is var i && i < 0) continue;
            sum += _sim.MaxHpOf(i);
            n++;
        }
        return n == 0 ? 1 : (int)Math.Max(1, sum / n);
    }

    /// <summary>
    /// Reads the enemy and picks the army's tactics (see the class notes), then gives the orders they need. Soldiers given
    /// one go into <see cref="_taken"/>. True if the army holds where it stands at this step (bracing for a charge).
    /// </summary>
    private bool Adapt(Army a, List<int> fit)
    {
        _taken.Clear();
        // Soldiers stepping out of a boss's ring keep at it: no tactic or goal calls them back in (CombatSystem.Bosses.cs).
        if (_sim.Combat.Windups.Count > 0)
            foreach (int id in a.Members)
                if (U.IndexOf(id) is var k && k >= 0 && _sim.Combat.Dodging(k)) _taken.Add(id);
        var was = a.Tactics;
        // The rule of its battle plan it acts on forces some tactics on and keeps others off (ArmySystem.Plans.cs).
        var (planOn, planOff) = a.State == ArmyState.Advancing ? PlanTactics(a) : (ArmyTactic.None, ArmyTactic.None);
        if (!AdaptsNow(a) && planOn == ArmyTactic.None)
        {
            EndTactics(a);
            return false;
        }
        var u = U;
        // The army's own weight, by kind, over its main body.
        long ours = 0, melee = 0, archers = 0, riders = 0;
        Fix64 archerSpeed = Fix64.MaxValue;
        var body = new List<int>();
        foreach (int i in fit)
        {
            if (!a.InBody(u.Id[i])) continue;
            body.Add(i);
            var def = _sim.Content.Units[u.Def[i]];
            long p = Power(i);
            ours += p;
            if (Skirmisher(def))
            {
                archers += p;
                if (def.Speed < archerSpeed) archerSpeed = def.Speed;
            }
            else if (!def.IsRanged)
            {
                melee += p;
                if (Hunter(def)) riders += p;
            }
        }
        var mix = ReadEnemy(a, archers > 0 ? archerSpeed : Fix64.Zero);
        // Already at grips (half its main body fighting a foe within a few columns): too late to brace for anything.
        int fighting = 0;
        foreach (int i in body)
            if (u.Target[i] != 0 && u.IndexOf(u.Target[i]) is var f && f >= 0
                && !Far(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), u.X[f].FloorToInt(), u.Z[f].FloorToInt(), BraceNear)) fighting++;
        bool engaged = fighting * 2 >= body.Count && body.Count > 0;
        var t = ArmyTactic.None;
        // What the army learned of the rival it faces (ArmySystem.Learning.cs): the kind of their troops that kept killing
        // its side's soldiers is met sooner. Learned holds the tactics that only the lesson brought on.
        var foe = LessonFoeFor(a, mix);
        var learned = ArmyTactic.None;
        if (mix.Total > 0 && ours > 0)
        {
            if (Holds(mix.Area, mix.Total, SpreadPercent)) t |= ArmyTactic.Spread;
            else if (foe is UnitRole.Caster or UnitRole.Siege && Holds(mix.Area, mix.Total, LessonSpreadPercent)) learned |= ArmyTactic.Spread;
            if (!a.Committed && !engaged && mix.Charging && riders * 2 < ours)
            {
                if (Holds(mix.Riders, mix.Total, BracePercent)) t |= ArmyTactic.Brace;
                else if (foe == UnitRole.Cavalry && Holds(mix.Riders, mix.Total, LessonBracePercent)) learned |= ArmyTactic.Brace;
            }
            if (mix.Soft > 0 && riders > 0) t |= ArmyTactic.Hunt;
            if (((t | learned) & ArmyTactic.Brace) == 0 && melee * 100 >= ours * RushMeleePercent)
            {
                if (Holds(mix.Ranged, mix.Total, RushPercent)) t |= ArmyTactic.Rush;
                else if (foe == UnitRole.Ranged && Holds(mix.Ranged, mix.Total, LessonRushPercent)) learned |= ArmyTactic.Rush;
            }
            if (!a.Committed && archers * 100 >= ours * KiteRangedPercent)
            {
                if (Holds(mix.SlowMelee, mix.Total, KitePercent)) t |= ArmyTactic.Kite;
                else if (foe is UnitRole.LineInfantry or UnitRole.HeavyInfantry && Holds(mix.SlowMelee, mix.Total, LessonKitePercent)) learned |= ArmyTactic.Kite;
            }
            if (mix.Big >= 0) t |= ArmyTactic.GangUp;
            // Oozes (CombatSystem.Oozes.cs): blades only split them, so shots and casters take them, and a great ooze is no
            // great foe to pile on.
            // Harpies (CombatSystem.Talons.cs): they lift only soldiers alone, and let go when shot.
            if (TalonsNear(a)) t |= ArmyTactic.Skyward;
            if (OozesNear(a))
            {
                t |= ArmyTactic.Scorch;
                if (mix.Big >= 0 && _sim.Combat.Splits(mix.Big)) t &= ~ArmyTactic.GangUp;
            }
        }
        // Against a rival whose mages or engines kept killing its soldiers it goes spread out before any is in sight.
        if (foe is UnitRole.Caster or UnitRole.Siege && ours > 0 && (t & ArmyTactic.Spread) == 0) learned |= ArmyTactic.Spread;
        t |= learned;
        // Digging in where it holds, against the enemy in sight but not yet on it, or a camp in quiet times (ArmySystem.DigIn.cs).
        var dig = DigPlan(a, body, mix, engaged);
        if (dig != null) t |= ArmyTactic.DigIn;
        // Colossi (ArmySystem.Colossi.cs): bringing down theirs, keeping ours.
        int theirs = EnemyColossus(a);
        if (theirs >= 0) t |= ArmyTactic.Topple;
        int mine = OwnColossus(a, body);
        if (mine >= 0 && Beset(a, mine)) t |= ArmyTactic.Escort;
        // A burrower tunnelling at it (MonsterSystem.Burrows.cs): it stops and braces where it stands, shields locked,
        // so the burst finds it standing its ground rather than strung out on the march.
        if (!a.Committed && !engaged && Burrower(a) is var (bx, bz))
        {
            t |= ArmyTactic.Brace;
            mix = mix with { RiderX = bx, RiderZ = bz };
        }
        // Choosing the ground (ArmySystem.Terrain.cs): a stronger enemy drawn onto good ground of its own, its archers up on
        // the high ground over the enemy, its riders kept to the open.
        if ((t & (ArmyTactic.Brace | ArmyTactic.Rush)) == 0 && (planOn & (ArmyTactic.Brace | ArmyTactic.Rush)) == 0 && BaitNow(a, engaged, ours, was))
            t |= ArmyTactic.Bait;
        else if ((was & ArmyTactic.Bait) != 0) EndBait(a);
        var field = archers > 0 || (t & ArmyTactic.Bait) != 0 ? ReadField(a, false) : default;
        bool standing = (t & (ArmyTactic.Bait | ArmyTactic.Brace)) != 0 || fighting > 0
                        || Holds(a.Goal) && !Far(a.PosX, a.PosZ, a.StandX, a.StandZ, HoldRadius);
        if (archers > 0 && field.Count > 0 && standing) t |= ArmyTactic.Perch;
        if (riders > 0 && mix.Total > 0 && RoughNear(a, body)) t |= ArmyTactic.OpenGround;
        if ((t & ArmyTactic.Bait) != 0) t &= ~ArmyTactic.DigIn; // it is on its way to other ground
        // Bracing for a charge or rushing the archers, it has no time to dig.
        if ((t & (ArmyTactic.Brace | ArmyTactic.Rush)) != 0) t &= ~ArmyTactic.DigIn;
        if (!AdaptsNow(a)) t = ArmyTactic.None; // with adapting off, only what its plan forces
        t = (t | planOn) & ~planOff;
        // What still holds of what only the lesson brought on (a rule of its plan forcing it is the plan's doing, not the lesson's).
        learned &= t & ~planOn;
        // A spear wall with no riders faces the enemy's middle; a rush with no archers goes at it.
        if ((planOn & (ArmyTactic.Brace | ArmyTactic.Rush)) != 0)
        {
            Enemy(a.Owner, a.PosX, a.PosZ, out int ex, out int ez);
            if (mix.Riders == 0) mix = mix with { RiderX = ex, RiderZ = ez };
            if (mix.Ranged == 0) mix = mix with { RangedX = ex, RangedZ = ez };
        }
        // Breaking into a walled town the siege plan leads (ArmySystem.Siege.cs): no rushing off or standing still.
        if (a.Step is SiegeStep.Breaching or SiegeStep.Escalade or SiegeStep.Pouring) t &= ~(ArmyTactic.Rush | ArmyTactic.Brace | ArmyTactic.Kite);
        if ((was & ArmyTactic.Brace) != 0 && (t & ArmyTactic.Brace) == 0) EndBrace(a, fit);
        a.Tactics = t;
        UseLesson(a, foe, learned & t);
        a.BigFoe = mix.Big >= 0 ? u.Id[mix.Big] : 0;
        // Spreading out, or done rushing: the main body takes fresh orders at once.
        if ((t & ~was & ArmyTactic.Spread) != 0 || (was & ~t & ArmyTactic.Rush) != 0) a.Fresh = true;
        if ((t & (ArmyTactic.Brace | ArmyTactic.Rush)) == 0) KeepDigging(a, body, engaged);
        if ((t & ArmyTactic.Perch) == 0) a.Perched = 0;
        if (t == ArmyTactic.None) return false;

        if ((t & ArmyTactic.Scorch) != 0) Scorch(a, body);
        if ((t & ArmyTactic.Skyward) != 0) Skyward(a, body);
        if ((t & ArmyTactic.Hunt) != 0) HuntSoft(a, body);
        if ((t & ArmyTactic.OpenGround) != 0) KeepToOpen(a, body);
        if ((t & ArmyTactic.Escort) != 0) EscortColossus(a, body, mine);
        if ((t & ArmyTactic.Topple) != 0) BringDownColossus(a, body, theirs);
        if ((t & ArmyTactic.GangUp) != 0 && (mix.Big < 0 || mix.Big != theirs)) GangUp(a, body, mix.Big); // a colossus: only what hurts it
        if ((t & ArmyTactic.Kite) != 0) KeepAway(a, body, archerSpeed);
        if ((t & ArmyTactic.Perch) != 0 && !Perch(a, body, field)) a.Tactics &= ~ArmyTactic.Perch;
        if ((t & ArmyTactic.Rush) != 0) Rush(a, body, mix, (was & ArmyTactic.Rush) == 0);
        if ((t & ArmyTactic.DigIn) != 0 && dig != null) DigIn(a, body, dig.Value);
        if ((t & ArmyTactic.Bait) != 0)
        {
            HoldBait(a, body, field, (was & ArmyTactic.Bait) == 0);
            return true;
        }
        if ((t & ArmyTactic.Brace) != 0)
        {
            Brace(a, body, mix, (was & ArmyTactic.Brace) == 0);
            return true;
        }
        return false;
    }

    /// <summary>How near (columns) to an army's main body a burrower it knows of tunnelling under the ground makes it brace.</summary>
    public const int BurrowBraceRadius = 14;

    /// <summary>
    /// Where the nearest burrower is that the army's player knows of under the ground (see <c>MonsterSystem.Burrows.cs</c>:
    /// the churned earth over it in sight, heard, or felt by the town it is coming for), not on its way home, within
    /// <see cref="BurrowBraceRadius"/> of the army's main body; null for none.
    /// </summary>
    private (int X, int Z)? Burrower(Army a)
    {
        var u = U;
        (int X, int Z)? best = null;
        long bestD = (long)BurrowBraceRadius * BurrowBraceRadius;
        for (int t = 0; t < u.Count; t++)
        {
            if (!u.Delving[t] || u.Owner[t] != Simulation.WildPlayer || _sim.Monsters.DelveOf(u.Id[t]) is not { Home: false }) continue;
            if (!_sim.Vision.SeesUnit(a.Owner, t)) continue;
            int x = u.X[t].FloorToInt(), z = u.Z[t].FloorToInt();
            long d = Dist2(x, z, a.PosX, a.PosZ);
            if (d > bestD) continue;
            (bestD, best) = (d, (x, z));
        }
        return best;
    }

    /// <summary>How near (columns) an army's melee soldier goes for an ooze holding one of its side swallowed.</summary>
    public const int RescueRadius = 12;

    /// <summary>True if the army's player sees an ooze that splits within <see cref="SizeUpRadius"/> of its main body.</summary>
    private bool OozesNear(Army a)
    {
        var u = U;
        long r2 = (long)SizeUpRadius * SizeUpRadius;
        for (int t = 0; t < u.Count; t++)
        {
            if (!_sim.Combat.Splits(t) || !Raider(a.Owner, t)) continue;
            if (Dist2(u.X[t].FloorToInt(), u.Z[t].FloorToInt(), a.PosX, a.PosZ) > r2 || !_sim.Vision.SeesUnit(a.Owner, t)) continue;
            return true;
        }
        return false;
    }

    /// <summary>
    /// Against oozes (see <see cref="ArmyTactic.Scorch"/>): each of the army's shooters and casters not on an ooze attacks
    /// the nearest it sees (one holding a soldier of its side first), and each of its melee soldiers within
    /// <see cref="RescueRadius"/> of an ooze holding one of its side attacks that ooze. The rest of its blades fight as
    /// battle sense has them: the small ones first.
    /// </summary>
    private void Scorch(Army a, List<int> body)
    {
        var u = U;
        var c = _sim.Combat;
        long r2 = (long)SizeUpRadius * SizeUpRadius, h2 = (long)RescueRadius * RescueRadius;
        foreach (int i in body)
        {
            if (_taken.Contains(u.Id[i])) continue;
            var def = _sim.Content.Units[u.Def[i]];
            bool shoots = (def.IsRanged || CombatSystem.Sears(def)) && def.CanAttack && !def.IsBoat;
            if (shoots && u.Target[i] != 0 && u.IndexOf(u.Target[i]) is var on && on >= 0 && _sim.Content.Units[u.Def[on]].Ooze != null
                && (c.HoldsOneOf(on, a.Owner) || !AnyHolding(a))) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            int best = -1;
            long bestD = long.MaxValue;
            for (int t = 0; t < u.Count; t++)
            {
                if (_sim.Content.Units[u.Def[t]].Ooze == null || !Raider(a.Owner, t)) continue;
                int tx = u.X[t].FloorToInt(), tz = u.Z[t].FloorToInt();
                if (Dist2(tx, tz, a.PosX, a.PosZ) > r2 || !_sim.Vision.SeesUnit(a.Owner, t)) continue;
                bool holds = c.HoldsOneOf(t, a.Owner);
                long d = Dist2(tx, tz, x, z);
                if (!shoots && (!holds || d > h2)) continue;
                if (holds) d /= 16; // get them out first
                if (d >= bestD) continue;
                best = t;
                bestD = d;
            }
            if (best < 0 || u.Target[i] == u.Id[best]) continue;
            Issue(new AttackCommand(a.Owner, new[] { u.Id[i] }, u.Id[best]));
            _taken.Add(u.Id[i]);
        }
    }

    /// <summary>True if any ooze holds one of the army's player's units swallowed now.</summary>
    private bool AnyHolding(Army a)
    {
        var u = U;
        foreach (int s in _sim.Combat.Swallowed)
            if (u.IndexOf(s) is var t && t >= 0 && u.Owner[t] == a.Owner) return true;
        return false;
    }

    /// <summary>Each of the army's riders attacks the nearest soft foe (caster, healer, engine) in sight, unless on one already.</summary>
    private void HuntSoft(Army a, List<int> body)
    {
        var u = U;
        long r2 = (long)SizeUpRadius * SizeUpRadius;
        foreach (int i in body)
        {
            if (!Hunter(_sim.Content.Units[u.Def[i]])) continue;
            if (u.Target[i] != 0 && u.IndexOf(u.Target[i]) is var on && on >= 0 && Soft(_sim.Content.Units[u.Def[on]]))
            {
                _taken.Add(u.Id[i]);
                continue;
            }
            int best = -1;
            long bestD = long.MaxValue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            for (int t = 0; t < u.Count; t++)
            {
                if (u.Rout[t] > 0 || !Raider(a.Owner, t) || !Soft(_sim.Content.Units[u.Def[t]]) || Power(t) == 0) continue;
                int tx = u.X[t].FloorToInt(), tz = u.Z[t].FloorToInt();
                if (Dist2(tx, tz, a.PosX, a.PosZ) > r2 || !_sim.Vision.SeesUnit(a.Owner, t)) continue;
                long d = Dist2(tx, tz, x, z);
                if (d >= bestD) continue;
                best = t;
                bestD = d;
            }
            if (best < 0) continue;
            Issue(new AttackCommand(a.Owner, new[] { u.Id[i] }, u.Id[best]));
            _taken.Add(u.Id[i]);
        }
    }

    /// <summary>Every soldier of the main body not hunting attacks the great foe (index <paramref name="big"/>), unless on it already.</summary>
    private void GangUp(Army a, List<int> body, int big)
    {
        var u = U;
        int id = u.Id[big];
        var go = new List<int>();
        foreach (int i in body)
        {
            if (_taken.Contains(u.Id[i])) continue;
            _taken.Add(u.Id[i]);
            if (u.Target[i] != id) go.Add(i);
        }
        if (go.Count > 0) Issue(new AttackCommand(a.Owner, Ids(go), id));
    }

    /// <summary>
    /// The army's archers keep away from slow foes: one with an enemy melee foe slower than it within
    /// <see cref="KiteRadius"/> steps <see cref="KiteBack"/> columns straight away from it, unless stepping away already.
    /// </summary>
    private void KeepAway(Army a, List<int> body, Fix64 archerSpeed)
    {
        var u = U;
        long k2 = (long)KiteRadius * KiteRadius;
        foreach (int i in body)
        {
            var def = _sim.Content.Units[u.Def[i]];
            if (!Skirmisher(def) || _taken.Contains(u.Id[i])) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if (u.Order[i] == UnitOrder.Move && !u.FightsOnTheWay(i) && Far(u.OrderX[i], u.OrderZ[i], x, z, 1))
            {
                _taken.Add(u.Id[i]);
                continue;
            }
            int foe = -1;
            long foeD = long.MaxValue;
            for (int t = 0; t < u.Count; t++)
            {
                if (u.Rout[t] > 0 || !Raider(a.Owner, t)) continue;
                var fd = _sim.Content.Units[u.Def[t]];
                if (fd.IsRanged || !fd.CanAttack || fd.BuildingsOnly || fd.Machine || fd.Speed >= def.Speed) continue;
                long d = Dist2(u.X[t].FloorToInt(), u.Z[t].FloorToInt(), x, z);
                if (d > k2 || d >= foeD || !_sim.Vision.SeesUnit(a.Owner, t)) continue;
                foe = t;
                foeD = d;
            }
            if (foe < 0) continue;
            long dx = x - u.X[foe].FloorToInt(), dz = z - u.Z[foe].FloorToInt();
            long len = IntMath.ISqrt(dx * dx + dz * dz);
            if (len == 0) (dx, dz, len) = (a.PosX - u.X[foe].FloorToInt(), a.PosZ - u.Z[foe].FloorToInt(), 0);
            if (len == 0) len = IntMath.ISqrt(dx * dx + dz * dz);
            if (len == 0) continue;
            int gx = (int)Math.Clamp(x + dx * KiteBack / len, 0, _sim.World.SizeX - 1);
            int gz = (int)Math.Clamp(z + dz * KiteBack / len, 0, _sim.World.SizeZ - 1);
            Issue(new MoveCommand(a.Owner, new[] { u.Id[i] }, gx, gz));
            _taken.Add(u.Id[i]);
        }
    }

    /// <summary>
    /// The main body closes on the enemy's archers: those not already fighting attack-move straight at the archers' middle,
    /// loose (spread out if it is spreading); when it starts, they beat war drums and set off on a forced march if they have them ready.
    /// </summary>
    private void Rush(Army a, List<int> body, EnemyMix mix, bool start)
    {
        var u = U;
        var go = new List<int>();
        foreach (int i in body)
        {
            if (_taken.Contains(u.Id[i]) || _sim.Content.Units[u.Def[i]].SiegeTower) continue;
            _taken.Add(u.Id[i]);
            if (u.Target[i] != 0) continue; // already at grips
            bool on = u.Order[i] == UnitOrder.Move && u.FightsOnTheWay(i) && !Far(u.OrderX[i], u.OrderZ[i], mix.RangedX, mix.RangedZ, (a.Tactics & ArmyTactic.Spread) != 0 ? SizeUpRadius / 2 : HoldRadius);
            if (start || !on) go.Add(i);
        }
        if (go.Count == 0) return;
        var ids = Ids(go);
        if (start)
        {
            Issue(new ChargeCommand(a.Owner, ids));
            Issue(new ForcedMarchCommand(a.Owner, ids));
        }
        // Against casters that hit an area it rushes them spread out, not in a clump.
        if ((a.Tactics & ArmyTactic.Spread) != 0 && go.Count >= 2)
            MarchSpread(a, go, mix.RangedX, mix.RangedZ, 2 * mix.RangedX - a.PosX, 2 * mix.RangedZ - a.PosZ);
        else Issue(new AttackMoveCommand(a.Owner, ids, mix.RangedX, mix.RangedZ));
    }

    /// <summary>
    /// The army braces for a charge: when it starts, the main body forms a line where it stands facing the riders (riders of
    /// its own stay free); then those in the line that can lock shields do once the riders are within <see cref="WallRadius"/>.
    /// </summary>
    private void Brace(Army a, List<int> body, EnemyMix mix, bool start)
    {
        var u = U;
        var line = new List<int>();
        foreach (int i in body)
        {
            var def = _sim.Content.Units[u.Def[i]];
            if (_taken.Contains(u.Id[i]) || Hunter(def) || def.SiegeTower) continue;
            _taken.Add(u.Id[i]);
            line.Add(i);
        }
        if (line.Count == 0) return;
        (a.BraceX, a.BraceZ) = (mix.RiderX, mix.RiderZ);
        if (start)
        {
            // A line across the way the riders come, a few columns their side of the middle so the front rank meets them.
            long dx = mix.RiderX - a.PosX, dz = mix.RiderZ - a.PosZ;
            long len = IntMath.ISqrt(dx * dx + dz * dz);
            int x = a.PosX, z = a.PosZ;
            if (len > 0)
            {
                x += (int)(dx * 2 / len);
                z += (int)(dz * 2 / len);
            }
            bool formation = a.Formation;
            a.Formation = true;
            March(a, line, x, z, x + (int)(len > 0 ? dx * 8 / len : 0), z + (int)(len > 0 ? dz * 8 / len : 8), spread: false);
            a.Formation = formation;
            return;
        }
        if (Far(mix.RiderX, mix.RiderZ, a.PosX, a.PosZ, WallRadius)) return;
        var wall = new List<int>();
        foreach (int i in line)
            if (!u.ShieldWall[i] && Idle(i) && _sim.Combat.CanShieldWall(i)) wall.Add(i);
        if (wall.Count == 0) return;
        Issue(new ShieldWallCommand(a.Owner, Ids(wall), true));
        a.WallsUp = true;
    }

    /// <summary>The charge is over: shields the army locked come down, and it takes up its goal again.</summary>
    private void EndBrace(Army a, List<int> fit)
    {
        if (a.WallsUp)
        {
            var down = new List<int>();
            foreach (int i in fit)
                if (U.ShieldWall[i]) down.Add(i);
            if (down.Count > 0) Issue(new ShieldWallCommand(a.Owner, Ids(down), false));
            a.WallsUp = false;
        }
        a.Fresh = true;
    }

    /// <summary>Forgets the army's tactics (it stopped adapting, or is not going about its goal), ending a brace.</summary>
    private void EndTactics(Army a)
    {
        if (a.Tactics == ArmyTactic.None && !a.WallsUp) return;
        if ((a.Tactics & ArmyTactic.Brace) != 0 || a.WallsUp) EndBrace(a, Fit(a));
        if ((a.Tactics & ArmyTactic.Bait) != 0) EndBait(a);
        a.Perched = 0;
        a.Tactics = ArmyTactic.None;
        a.Learned = ArmyTactic.None;
        a.LessonFoe = UnitRole.Worker;
        a.BigFoe = 0;
    }

    /// <summary>
    /// Sends the soldiers to column (x, z) spread out, fighting on the way: each to its own place of a line across the way
    /// there facing (fx, fz), with <see cref="SpreadGap"/> columns between neighbours and between ranks.
    /// </summary>
    private void MarchSpread(Army a, List<int> ids, int x, int z, int fx, int fz)
    {
        var u = U;
        long dx = fx - x, dz = fz - z;
        long len = IntMath.ISqrt(dx * dx + dz * dz);
        if (len == 0) (dx, dz, len) = (0, 1, 1);
        // A line across the facing, as wide as the soldiers stand in one rank at a column apart, then spread by the gap.
        int half = Math.Max(1, ids.Count * 3 / 8);
        var members = new List<Formations.Member>(ids.Count);
        foreach (int i in ids)
        {
            var def = _sim.Content.Units[u.Def[i]];
            var rank = !def.CanAttack ? FormationRank.Support : def.IsRanged ? FormationRank.Ranged : FormationRank.Melee;
            members.Add(new Formations.Member(u.Id[i], u.X[i], u.Z[i], rank));
        }
        Fix64 px = Fix64.FromInt((int)(-dz * half / len)), pz = Fix64.FromInt((int)(dx * half / len));
        if (px == Fix64.Zero && pz == Fix64.Zero) px = Fix64.One;
        Fix64 cx = Fix64.FromInt(x), cz = Fix64.FromInt(z);
        var slots = Formations.Line(members, cx + px, cz + pz, cx - px, cz - pz, out _, out _);
        foreach (var s in slots)
        {
            int sx = Math.Clamp((cx + (s.X - cx) * SpreadGap).FloorToInt(), 0, _sim.World.SizeX - 1);
            int sz = Math.Clamp((cz + (s.Z - cz) * SpreadGap).FloorToInt(), 0, _sim.World.SizeZ - 1);
            Issue(new AttackMoveCommand(a.Owner, new[] { s.Id }, sx, sz));
        }
    }

    /// <summary>Turns adapting to the enemy on or off for the player's army; off, it forgets its tactics and drops a brace.</summary>
    internal void Apply(ArmyTacticsCommand c)
    {
        var a = Get(c.Army);
        if (a == null || a.Owner != c.PlayerId) return;
        a.Adapts = c.On;
        if (!c.On)
        {
            Prune(a);
            EndTactics(a);
        }
    }
}
