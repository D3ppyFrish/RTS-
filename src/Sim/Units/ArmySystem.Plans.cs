using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>What a rule of a battle plan watches for (see <c>ArmySystem.Plans.cs</c>).</summary>
public enum BattleWhen : byte
{
    /// <summary>The enemy round the army weighs at least <see cref="ArmySystem.OutnumberedPercent"/> of its main body.</summary>
    Outnumbered = 0,
    /// <summary>The fight is going against the army (see <see cref="ArmySystem.Losing(long, long, long, long)"/>).</summary>
    Losing,
    /// <summary>The army is down to <see cref="ArmySystem.HurtPercent"/> of its full strength or less.</summary>
    Hurt,
    /// <summary>Enemy riders are charging it (as for bracing, see <c>ArmySystem.Tactics.cs</c>).</summary>
    RidersCharge,
    /// <summary>The enemy round it is mostly archers (<see cref="ArmySystem.RushPercent"/>).</summary>
    ArchersShoot,
    /// <summary>The enemy hits an area: mages, catapults, giants (<see cref="ArmySystem.SpreadPercent"/>).</summary>
    AreaAttack,
    /// <summary>One great foe, a monster or a boss, is most of the enemy (as for ganging up).</summary>
    GreatFoe,
    /// <summary>The enemy line breaks: at least <see cref="ArmySystem.BreakPercent"/> of the enemy round it is running.</summary>
    EnemyBreaks,
    /// <summary>The army outweighs the enemy round it at least <see cref="ArmySystem.WinningPercent"/> to 100.</summary>
    Winning,
}

/// <summary>What a rule of a battle plan has the army do (see <c>ArmySystem.Plans.cs</c>).</summary>
public enum BattleDo : byte
{
    /// <summary>Fall back to regroup at the nearest safe tower (any safe rally point with none).</summary>
    FallBackTower = 0,
    /// <summary>Fall back to regroup at the nearest safe town hall (any safe rally point with none).</summary>
    FallBackTown,
    /// <summary>Fall back to regroup at the nearest safe town hall, tower or healer, as reading the battle does.</summary>
    Regroup,
    /// <summary>Stop and form a spear wall facing the enemy: a line, shields locked where they can be.</summary>
    SpearWall,
    /// <summary>Stand its ground where it is, in its line: no falling back, no chasing.</summary>
    Hold,
    /// <summary>Spread out against area attacks.</summary>
    Spread,
    /// <summary>Close fast on the enemy, loose, drums beating.</summary>
    Rush,
    /// <summary>Charge the nearest enemy, drums beating.</summary>
    Charge,
    /// <summary>Run down the enemy that flees: every soldier not at grips goes after the nearest one running.</summary>
    Chase,
    /// <summary>Use the abilities it has ready that need no target, once as the rule starts.</summary>
    Abilities,
}

/// <summary>One rule of a battle plan: when this happens, do that.</summary>
public readonly record struct BattleRule(BattleWhen When, BattleDo Do);

/// <summary>The ready-made battle plans, and Custom for one the player changed.</summary>
public enum BattlePlan : byte
{
    /// <summary>No plan: the army reads the battle and adapts on its own (see <c>ArmySystem.Sense.cs</c>, <c>ArmySystem.Tactics.cs</c>).</summary>
    None = 0,
    Cautious,
    Aggressive,
    HoldTheLine,
    /// <summary>Rules the player put together or changed.</summary>
    Custom,
}

/// <summary>
/// Battle plans (see "Battle plans" under Armies in docs/rules.md): the player gives an army a few "when this happens, do
/// that" rules (<see cref="BattleRule"/>, at most <see cref="MaxRules"/>), from a ready-made plan (<see cref="Preset"/>) or
/// put together by hand. Once a second an army going about a goal looks at its rules in order, and acts on the first whose
/// "when" holds (<see cref="Army.Acting"/>). The plan steers the army's own judgment rather than adding to it:
/// <list type="bullet">
/// <item>With a plan, the army falls back only when a rule says so (a plan takes over reading the battle); the fall-back rules
/// regroup as reading the battle does, at the kind of rally point the rule names, and go out again the same way.</item>
/// <item>A spear wall, spreading out and rushing are the tactics of <c>ArmySystem.Tactics.cs</c>, forced on while their rule
/// acts, whether the army adapts on its own or not; charging, chasing and holding keep it from bracing or keeping away.</item>
/// <item>Holding, a spear wall and chasing keep the army from its goal while they act; charging and rushing go at the enemy,
/// and abilities are used once as their rule starts.</item>
/// </list>
/// With no rule acting, the army goes about its goal and adapts as it would without a plan. An army called to charge does not
/// fall back by its plan. All numbers are first guesses.
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>The most rules a battle plan has.</summary>
    public const int MaxRules = 6;

    /// <summary>The enemy's weight, in percent of the army's main body, at which it counts as outnumbered.</summary>
    public const int OutnumberedPercent = 150;

    /// <summary>The army's hit points, in percent of its full strength, at or under which it counts as hurt.</summary>
    public const int HurtPercent = 50;

    /// <summary>The share (percent) of the enemy weight round the army that must be running for its line to count as broken.</summary>
    public const int BreakPercent = 40;

    /// <summary>The army's weight, in percent of the enemy round it, at which it counts as winning.</summary>
    public const int WinningPercent = 200;

    /// <summary>The rules of a ready-made plan.</summary>
    public static IReadOnlyList<BattleRule> Preset(BattlePlan plan) => plan switch
    {
        BattlePlan.Cautious => new[]
        {
            new BattleRule(BattleWhen.Hurt, BattleDo.FallBackTown),
            new BattleRule(BattleWhen.Outnumbered, BattleDo.FallBackTower),
            new BattleRule(BattleWhen.Losing, BattleDo.Regroup),
            new BattleRule(BattleWhen.RidersCharge, BattleDo.SpearWall),
            new BattleRule(BattleWhen.AreaAttack, BattleDo.Spread),
        },
        BattlePlan.Aggressive => new[]
        {
            new BattleRule(BattleWhen.EnemyBreaks, BattleDo.Chase),
            new BattleRule(BattleWhen.RidersCharge, BattleDo.SpearWall),
            new BattleRule(BattleWhen.ArchersShoot, BattleDo.Rush),
            new BattleRule(BattleWhen.GreatFoe, BattleDo.Abilities),
            new BattleRule(BattleWhen.Winning, BattleDo.Charge),
        },
        BattlePlan.HoldTheLine => new[]
        {
            new BattleRule(BattleWhen.RidersCharge, BattleDo.SpearWall),
            new BattleRule(BattleWhen.AreaAttack, BattleDo.Spread),
            new BattleRule(BattleWhen.Outnumbered, BattleDo.Hold),
            new BattleRule(BattleWhen.EnemyBreaks, BattleDo.Hold),
        },
        _ => Array.Empty<BattleRule>(),
    };

    /// <summary>
    /// Gives the player's army a battle plan: the command's rules (at most <see cref="MaxRules"/>, unknown ones dropped), or a
    /// ready-made plan's when it names one and gives none. No rules: no plan, the army reads the battle on its own again.
    /// </summary>
    internal void Apply(ArmyPlanCommand c)
    {
        var a = Get(c.Army);
        if (a == null || a.Owner != c.PlayerId || !Enum.IsDefined(c.Plan)) return;
        var rules = new List<BattleRule>();
        IReadOnlyList<BattleRule> from = c.Rules.Length == 0 ? Preset(c.Plan) : c.Rules;
        foreach (var r in from)
            if (Enum.IsDefined(r.When) && Enum.IsDefined(r.Do) && rules.Count < MaxRules) rules.Add(r);
        a.Rules.Clear();
        a.Rules.AddRange(rules);
        a.Plan = rules.Count == 0 ? BattlePlan.None : c.Plan == BattlePlan.None ? BattlePlan.Custom : c.Plan;
        a.Acting = -1;
        // A plan with no fall-back rule sends an army regrouping by its old judgment out again at once.
        if (a.Plan != BattlePlan.None && !FallsBack(a) && a.State == ArmyState.FallingBack && a.RegroupUntil > 0) Resume(a);
    }

    /// <summary>True if one of the army's rules falls back.</summary>
    private static bool FallsBack(Army a)
    {
        foreach (var r in a.Rules)
            if (IsFallBack(r.Do)) return true;
        return false;
    }

    private static bool IsFallBack(BattleDo d) => d is BattleDo.FallBackTower or BattleDo.FallBackTown or BattleDo.Regroup;

    /// <summary>The rule the army acts on now, or null.</summary>
    public static BattleRule? ActingRule(Army a) => a.Acting >= 0 && a.Acting < a.Rules.Count ? a.Rules[a.Acting] : null;

    /// <summary>
    /// What the army sees round it for its plan: its main body's weight and the enemy's (allies of its host counted as its own),
    /// what the enemy is made of, how much of it runs, and its middle.
    /// </summary>
    private readonly record struct PlanView(long Ours, long Theirs, long Running, EnemyMix Mix, int Ex, int Ez);

    private PlanView View(Army a)
    {
        var (ours, theirs) = Odds(a);
        ours += Allies(a, a.PosX, a.PosZ);
        Enemy(a.Owner, a.PosX, a.PosZ, out int ex, out int ez);
        var u = U;
        long running = 0, r2 = (long)SizeUpRadius * SizeUpRadius;
        for (int t = 0; t < u.Count; t++)
        {
            if (u.Rout[t] <= 0 || !Raider(a.Owner, t)) continue;
            if (Dist2(u.X[t].FloorToInt(), u.Z[t].FloorToInt(), a.PosX, a.PosZ) > r2 || !_sim.Vision.SeesUnit(a.Owner, t)) continue;
            running += Power(t);
        }
        return new PlanView(ours, theirs, running, ReadEnemy(a, Fix64.Zero), ex, ez);
    }

    /// <summary>True if the rule's "when" holds for the army now.</summary>
    private bool Holds(Army a, BattleWhen when, in PlanView v)
    {
        var m = v.Mix;
        switch (when)
        {
            case BattleWhen.Outnumbered: return v.Theirs > 0 && v.Theirs * 100 >= v.Ours * OutnumberedPercent;
            case BattleWhen.Losing: return Losing(a, v.Ours, v.Theirs);
            case BattleWhen.Hurt:
            {
                var (_, now) = Strength(a);
                return a.Peak > 0 && now * 100 <= a.Peak * HurtPercent;
            }
            case BattleWhen.RidersCharge: return m.Charging && m.Riders * 100 >= m.Total * BracePercent;
            case BattleWhen.ArchersShoot: return m.Total > 0 && m.Ranged * 100 >= m.Total * RushPercent;
            case BattleWhen.AreaAttack: return m.Total > 0 && m.Area * 100 >= m.Total * SpreadPercent;
            case BattleWhen.GreatFoe: return m.Big >= 0;
            case BattleWhen.EnemyBreaks: return v.Running > 0 && v.Running * 100 >= (v.Running + v.Theirs) * BreakPercent;
            case BattleWhen.Winning: return v.Theirs > 0 && v.Ours * 100 >= v.Theirs * WinningPercent;
            default: return false;
        }
    }

    /// <summary>
    /// The army's plan, once a second while it goes about its goal: picks the rule it acts on and, for a fall-back rule,
    /// regroups. True if it fell back; otherwise <see cref="Army.Acting"/> says what the rest of its step is to do.
    /// </summary>
    private bool FollowPlan(Army a, List<int> fit)
    {
        if (a.Goal == ArmyGoal.None)
        {
            a.Acting = -1;
            return false;
        }
        var v = View(a);
        int acting = -1;
        for (int k = 0; k < a.Rules.Count && acting < 0; k++)
        {
            var r = a.Rules[k];
            if (a.Committed && IsFallBack(r.Do)) continue; // called to charge: it fights on whatever the odds
            if (Holds(a, r.When, v)) acting = k;
        }
        bool start = acting != a.Acting;
        a.Acting = acting;
        if (acting < 0)
        {
            TakeStock(a, v.Ours, v.Theirs);
            return false;
        }
        var rule = a.Rules[acting];
        switch (rule.Do)
        {
            case BattleDo.FallBackTower:
            case BattleDo.FallBackTown:
            case BattleDo.Regroup:
                Regroup(a, fit, v.Theirs, rule.Do switch
                {
                    BattleDo.FallBackTower => RallyKind.Tower,
                    BattleDo.FallBackTown => RallyKind.Town,
                    _ => RallyKind.None,
                });
                return true;
            case BattleDo.Hold:
                if (start) StandFirm(a, fit, v.Ex, v.Ez);
                break;
            case BattleDo.Charge:
                if (start) Charge(a, Body(a, fit));
                break;
            case BattleDo.Abilities:
                if (start) UseAbilities(a, Ids(Body(a, fit)));
                break;
        }
        TakeStock(a, v.Ours, v.Theirs);
        a.FaceX = v.Ex;
        a.FaceZ = v.Ez;
        return false;
    }

    /// <summary>The fit soldiers (indexes) in the army's main body.</summary>
    private List<int> Body(Army a, List<int> fit)
    {
        var body = new List<int>(fit.Count);
        foreach (int i in fit)
            if (a.InBody(U.Id[i])) body.Add(i);
        return body;
    }

    /// <summary>The soldiers (ids) use the abilities they have ready that need no target.</summary>
    private void UseAbilities(Army a, int[] ids)
    {
        if (ids.Length == 0) return;
        Issue(new ChargeCommand(a.Owner, ids));
        Issue(new ForcedMarchCommand(a.Owner, ids));
        Issue(new GlamourCommand(a.Owner, ids));
        Issue(new CaltropsCommand(a.Owner, ids));
        Issue(new SmokeCommand(a.Owner, ids));
    }

    /// <summary>Holding its ground: the main body forms its line where it stands, facing the enemy's middle (ex, ez).</summary>
    private void StandFirm(Army a, List<int> fit, int ex, int ez)
    {
        var body = Body(a, fit);
        body.RemoveAll(i => _sim.Content.Units[U.Def[i]].SiegeTower);
        if (body.Count == 0) return;
        long dx = ex - a.PosX, dz = ez - a.PosZ;
        long len = IntMath.ISqrt(dx * dx + dz * dz);
        int fx = a.PosX + (int)(len > 0 ? dx * 8 / len : 0), fz = a.PosZ + (int)(len > 0 ? dz * 8 / len : 8);
        March(a, body, a.PosX, a.PosZ, fx, fz);
    }

    /// <summary>
    /// Chasing: each soldier of the main body not at grips attacks the nearest enemy running away that its player sees within
    /// <see cref="ChargeRadius"/> of the main body, or with none running, attack-moves at the enemy's middle.
    /// </summary>
    private void Chase(Army a, List<int> body)
    {
        var u = U;
        long r2 = (long)ChargeRadius * ChargeRadius;
        var loose = new List<int>();
        foreach (int i in body)
        {
            if (_taken.Contains(u.Id[i]) || _sim.Content.Units[u.Def[i]].SiegeTower) continue;
            _taken.Add(u.Id[i]);
            if (u.Target[i] != 0 && u.IndexOf(u.Target[i]) is var on && on >= 0 && u.Hp[on] > 0) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            int best = -1;
            long bestD = long.MaxValue;
            for (int t = 0; t < u.Count; t++)
            {
                if (u.Rout[t] <= 0 || !Raider(a.Owner, t)) continue;
                int tx = u.X[t].FloorToInt(), tz = u.Z[t].FloorToInt();
                if (Dist2(tx, tz, a.PosX, a.PosZ) > r2 || !_sim.Vision.SeesUnit(a.Owner, t)) continue;
                long d = Dist2(tx, tz, x, z);
                if (d >= bestD) continue;
                best = t;
                bestD = d;
            }
            if (best >= 0) Issue(new AttackCommand(a.Owner, new[] { u.Id[i] }, u.Id[best]));
            else if (Idle(i)) loose.Add(i);
        }
        if (loose.Count > 0) Issue(new AttackMoveCommand(a.Owner, Ids(loose), a.FaceX, a.FaceZ));
    }

    /// <summary>
    /// How the rule the army acts on bends its tactics (see <c>ArmySystem.Tactics.cs</c>): the tactics it forces on, and those
    /// it keeps off.
    /// </summary>
    private static (ArmyTactic On, ArmyTactic Off) PlanTactics(Army a)
    {
        if (ActingRule(a) is not { } r) return (ArmyTactic.None, ArmyTactic.None);
        return r.Do switch
        {
            BattleDo.SpearWall => (ArmyTactic.Brace, ArmyTactic.Rush | ArmyTactic.Kite),
            BattleDo.Spread => (ArmyTactic.Spread, ArmyTactic.None),
            BattleDo.Rush => (ArmyTactic.Rush, ArmyTactic.Brace | ArmyTactic.Kite),
            BattleDo.Charge or BattleDo.Chase => (ArmyTactic.None, ArmyTactic.Brace | ArmyTactic.Kite),
            BattleDo.Hold => (ArmyTactic.None, ArmyTactic.Rush),
            _ => (ArmyTactic.None, ArmyTactic.None),
        };
    }

    /// <summary>True if the rule the army acts on keeps it from its goal this step (holding, a spear wall, chasing).</summary>
    private static bool PlanHolds(Army a) => ActingRule(a) is { Do: BattleDo.Hold or BattleDo.SpearWall or BattleDo.Chase };
}
