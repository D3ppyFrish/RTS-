using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// A computer player as an ally (see "Allies" under Winning and computer players in docs/rules.md, AllianceSystem).
//
// Calls: it answers each call an ally makes on it, once a second, in its leader's own words. Goods it gives when it has
// them to spare beyond what it keeps (GiftKeep), up to what was asked; otherwise no, and why (Short). A call to arms
// (attack, hold, help) it takes up while its own town is clear, no aid of its is out already and, for an attack, no
// attack of its own is out; with at least LeastAid soldiers to spare beyond its guard, all of those go, as an army of
// their own (the aid). Otherwise it says why not: under attack, busy, too few, too far. Classic answers no call to arms.
//
// The aid: holding a spot, it holds it for HoldTicks; helping a town, it holds there until no enemy has been in reach for
// QuietTicks; attacking, it gathers AidStageBack columns short of the town and waits for the caller: it strikes once
// LeastCallers of the caller's soldiers are within CallerReach of the town (or AttackWaitTicks have gone by), so the two
// arrive together. It comes home when the aid is beaten, the work is done, it has been out too long, or its own town is
// attacked.
//
// On its own: it joins an ally's army marching on a town (goal: attack that town; the player's general's attacks are
// such armies) when it has soldiers to spare and nothing of its own out, and sends help to an ally's town it sees
// attacked, telling the ally both times (Join, Aid). When its own town is attacked by more than it can see off, it calls
// every ally to help (Help, at most every PleaTicks). When a wave or joint attack of its sets out, it calls its allies to
// attack the same town with it. And it shares: an ally nearly out of food, wood or stone while it has plenty is sent some.
public sealed partial class AiPlayer
{
    /// <summary>The fewest soldiers it sends to an ally's call (beyond its guard).</summary>
    public const int LeastAid = 4;
    /// <summary>Holding a spot for an ally, it holds this long (ticks).</summary>
    public const int HoldTicks = 3 * 60 * Tps;
    /// <summary>Helping an ally's town, it comes home once no enemy has been in reach this long (ticks).</summary>
    public const int QuietTicks = 20 * Tps;
    /// <summary>The longest any aid stays out (ticks).</summary>
    public const int AidTicks = 6 * 60 * Tps;
    /// <summary>Attacking with an ally, it waits for them at the gathering place at most this long (ticks), then strikes.</summary>
    public const int AttackWaitTicks = 2 * 60 * Tps;
    /// <summary>How far short of the town (columns) it gathers to attack with an ally.</summary>
    public const int AidStageBack = 30;
    /// <summary>It strikes once this many of the caller's soldiers are within <see cref="CallerReach"/> columns of the town.</summary>
    public const int LeastCallers = 3, CallerReach = 30;
    /// <summary>It calls its allies to help its town at most this often (ticks).</summary>
    public const int PleaTicks = 60 * Tps;
    /// <summary>It calls for help once the enemy at its town weighs more than this share (percent) of its soldiers at home.</summary>
    public const int PleaPercent = 70;
    /// <summary>Goods it keeps of each kind before it gives an ally any.</summary>
    public const int GiftKeep = 150;
    /// <summary>An ally with less than <see cref="ShortOf"/> of food, wood or stone is sent <see cref="ShareGift"/> by one with more than <see cref="PlentyOf"/>.</summary>
    public const int ShortOf = 30, PlentyOf = 600, ShareGift = 100;
    /// <summary>It shares goods with one ally at most this often (ticks).</summary>
    public const int ShareTicks = 3 * 60 * Tps;
    /// <summary>An ally's army of at least this many marching on a town is joined.</summary>
    public const int JoinArmySize = 6;

    private readonly List<int> _aidForming = new();
    private int _aidArmy, _aidFor, _aidSize;
    private AllyCallKind _aidKind;
    private (int X, int Z) _aidAt;
    private bool _aidStruck;
    private long _aidSent, _aidStruckAt, _aidQuiet = -1, _pleaAt = long.MinValue / 2, _inviteAt = long.MinValue / 2;
    private readonly long[] _sharedAt = new long[Simulation.WildPlayer];
    // Allies' armies (ids) it has joined, so that it does not join one twice.
    private readonly List<int> _joinedArmies = new();
    private int _agreeLines, _refuseLines;

    /// <summary>True while soldiers of its are out for an ally (or being formed for it).</summary>
    public bool AidOut => _aidArmy != 0 || _aidForming.Count > 0;

    /// <summary>The army (id) out for an ally, or 0.</summary>
    public int AidArmy => _aidArmy;

    /// <summary>What its aid is out for, and whose call it answers.</summary>
    public AllyCallKind AidKind => _aidKind;
    public int AidFor => _aidFor;

    /// <summary>Calls to arms it said yes to, and no to, so far (for the match runner's reports).</summary>
    public int AidsSent { get; private set; }
    public int AidsRefused { get; private set; }

    /// <summary>True if the unit (id) is out for an ally.</summary>
    private bool InAid(Simulation sim, int id)
    {
        if (_aidForming.Contains(id)) return true;
        return _aidArmy != 0 && sim.Armies.Of(id) is { } a && a.Id == _aidArmy;
    }

    /// <summary>
    /// Its part as an ally, from its army's look: the aid out, the calls to answer, help for its allies on its own, and
    /// its own calls for help. <paramref name="home"/> are its soldiers at home; those it sends out are taken off it.
    /// </summary>
    private void AllyStep(Simulation sim, Building hall, List<int> home, Action<Command> issue)
    {
        var allies = sim.Allies.AlliesOf(Player);
        if (allies.Count == 0)
        {
            if (AidOut) EndAid(sim, hall, issue);
            return;
        }
        var (hx, hz) = Middle(hall);
        int threat = NearestEnemy(sim, hx, hz, DefendRadius, soldiersOnly: true);
        bool attacked = threat >= 0;
        if (AidOut) AidStep(sim, hall, attacked, issue);
        if (attacked) Plead(sim, hx, hz, home, issue);
        Answer(sim, hall, home, attacked, issue);
        if (!attacked && !AidOut && Smart) Volunteer(sim, hall, home, allies, issue);
        Share(sim, allies, issue);
    }

    /// <summary>Its own town attacked by more than it can see off: every ally is called to help.</summary>
    private void Plead(Simulation sim, int hx, int hz, List<int> home, Action<Command> issue)
    {
        if (sim.Tick - _pleaAt < PleaTicks) return;
        var u = sim.Units;
        var foes = new List<int>();
        for (int i = 0; i < u.Count; i++)
        {
            if (!Rival(u.Owner[i]) || u.Owner[i] >= Simulation.WildPlayer || u.Subdued[i] || u.Hp[i] <= 0) continue;
            if (Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), hx, hz) > (long)DefendRadius * DefendRadius) continue;
            if (Smart && !sim.Vision.SeesUnit(Player, i)) continue;
            foes.Add(u.Id[i]);
        }
        if (foes.Count == 0) return;
        long theirs = PowerOf(sim, foes), mine = PowerOf(sim, home);
        if (theirs * 100 <= mine * PleaPercent) return;
        _pleaAt = sim.Tick;
        var (fx, fz) = Centroid(sim, foes);
        Note(sim, $"calls its allies to help its town against {foes.Count} at {fx},{fz}");
        issue(new AllyCallCommand(Player, -1, AllyCallKind.Help, fx, fz));
    }

    /// <summary>The calls waiting for its answer, oldest first.</summary>
    private void Answer(Simulation sim, Building hall, List<int> home, bool attacked, Action<Command> issue)
    {
        foreach (var call in sim.Allies.Waiting(Player))
        {
            if (call.Kind == AllyCallKind.Goods)
            {
                AnswerGoods(sim, call, issue);
                continue;
            }
            if (!attacked && _aidArmy != 0 && _aidFor == call.From && _aidKind != AllyCallKind.Attack && call.Kind != AllyCallKind.Attack
                && sim.Armies.Get(_aidArmy) is { Count: > 0 } out_)
            {
                // Its aid is already out for this ally: sent on to the new spot rather than refused as busy.
                (_aidKind, _aidAt, _aidQuiet) = (call.Kind, (call.X, call.Z), -1);
                issue(new ArmyGoalCommand(Player, out_.Id, ArmyGoal.Hold, call.X, call.Z));
                Note(sim, $"sends its aid on to {call.X},{call.Z} for player {call.From}");
                Reply(call, true, AllyReason.Coming, issue);
                continue;
            }
            var reason = CallToArms(sim, hall, home, attacked, call);
            if (reason != AllyReason.Coming)
            {
                AidsRefused++;
                Note(sim, $"refuses player {call.From}'s call to {call.Kind} at {call.X},{call.Z}: {reason}");
                Reply(call, false, reason, issue);
                continue;
            }
            StartAid(sim, call.Kind, call.From, call.X, call.Z, home, issue);
            Reply(call, true, call.Kind == AllyCallKind.Attack ? AllyReason.Gathering : AllyReason.Coming, issue);
        }
    }

    /// <summary>Whether it takes up the call to arms: <see cref="AllyReason.Coming"/> if so, otherwise why not.</summary>
    private AllyReason CallToArms(Simulation sim, Building hall, List<int> home, bool attacked, AllyCall call)
    {
        if (!Smart) return AllyReason.OwnPlan;
        if (attacked) return AllyReason.UnderAttack;
        if (AidOut || call.Kind == AllyCallKind.Attack && (_wave.Count > 0 && _waveLair == 0 || JointOut)) return AllyReason.Busy;
        var spare = Spare(home);
        if (spare.Count < LeastAid) return AllyReason.TooFew;
        if (CutOff(sim, NodeOf(sim, spare), call.X, call.Z)) return AllyReason.TooFar;
        return AllyReason.Coming;
    }

    /// <summary>
    /// True if its soldiers cannot walk from the walk graph's node to (gx, gz): no way by land within
    /// <see cref="AidWalkRatio"/> times the straight way (and a little), across the water or a very long way round.
    /// </summary>
    private bool CutOff(Simulation sim, int node, int gx, int gz)
    {
        if (node < 0) return false;
        // The same place asked about again within a minute: the same answer (the walk is a long search).
        foreach (var (cx, cz, at, cut) in _cutOff)
            if (Math.Abs(cx - gx) <= 8 && Math.Abs(cz - gz) <= 8 && sim.Tick - at < 60 * Tps) return cut;
        var g = sim.Walkable;
        int straight = (int)IntMath.ISqrt(Dist2(g.ColumnX(node), g.ColumnZ(node), gx, gz));
        bool result = LandSteps(sim, node, gx, gz, AidWalkRatio * straight + 64, near: 8) < 0;
        _cutOff.RemoveAll(c => sim.Tick - c.At >= 60 * Tps);
        _cutOff.Add((gx, gz, sim.Tick, result));
        return result;
    }

    private readonly List<(int X, int Z, long At, bool Cut)> _cutOff = new();

    /// <summary>The walk graph's node the first of the soldiers (ids) that stands on one stands at, or -1.</summary>
    private static int NodeOf(Simulation sim, List<int> ids)
    {
        var u = sim.Units;
        foreach (int id in ids)
        {
            int i = u.IndexOf(id);
            if (i < 0) continue;
            int n = sim.Walkable.Node(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), u.Y[i]);
            if (n >= 0) return n;
        }
        return -1;
    }

    /// <summary>How much longer than the straight way (times) the walk to an ally's call may be.</summary>
    public const int AidWalkRatio = 3;

    /// <summary>Its soldiers at home beyond its guard, not hurt, nearest id first.</summary>
    private List<int> Spare(List<int> home)
    {
        var ready = new List<int>(home);
        ready.RemoveAll(_mending.Contains);
        int guard = Math.Max(LeastGuard, ready.Count * Math.Max(0, GuardPercent + GuardShift) / 100);
        return ready.Count > guard ? ready.GetRange(guard, ready.Count - guard) : new List<int>();
    }

    /// <summary>Goods asked for: given if it has them to spare, otherwise no.</summary>
    private void AnswerGoods(Simulation sim, AllyCall call, Action<Command> issue)
    {
        int spare = sim.Economy.Stock(Player, call.Good) - GiftKeep - _keep[(int)call.Good];
        int give = Math.Min(call.Amount, spare);
        if (give <= 0)
        {
            Note(sim, $"has no {call.Good} to spare for player {call.From}");
            Reply(call, false, AllyReason.Short, issue);
            return;
        }
        Note(sim, $"gives player {call.From} {give} {call.Good}");
        issue(new GiftCommand(Player, call.From, call.Good, give));
        Reply(call, true, AllyReason.Sending, issue);
    }

    /// <summary>Its answer, with its leader's line for it if it has one.</summary>
    private void Reply(AllyCall call, bool yes, AllyReason reason, Action<Command> issue)
    {
        int line = -1;
        if (Leader?.LinesAt(yes ? LeaderMoment.Agree : LeaderMoment.Refuse) is { Count: > 0 } lines)
            line = lines[(yes ? _agreeLines++ : _refuseLines++) % lines.Count];
        issue(new AllyAnswerCommand(Player, call.Id, yes, reason, line));
    }

    /// <summary>
    /// Help nobody asked for: an ally's town it sees attacked, or an ally's army marching on a town, is joined by its soldiers
    /// to spare, and the ally told.
    /// </summary>
    private void Volunteer(Simulation sim, Building hall, List<int> home, List<int> allies, Action<Command> issue)
    {
        if (sim.Tick % (5 * ArmyTicks) >= ArmyTicks) return;
        if (_wave.Count > 0 && _waveLair == 0 || JointOut) return;
        var spare = Spare(home);
        if (spare.Count < LeastAid) return;
        int from = NodeOf(sim, spare);
        foreach (int ally in allies)
        {
            if (sim.Economy.TownHall(ally) is not { } theirs) continue;
            var (ax, az) = Middle(theirs);
            if (RivalSoldiersNear(sim, ax, az, DefendRadius) < LeastRaiders || CutOff(sim, from, ax, az)) continue;
            Note(sim, $"sees player {ally}'s town attacked and goes to help");
            StartAid(sim, AllyCallKind.Help, ally, ax, az, home, issue);
            issue(new AllyCallCommand(Player, ally, AllyCallKind.Aid, ax, az));
            return;
        }
        foreach (var a in sim.Armies.All)
        {
            if (a.Goal != ArmyGoal.AttackTown || !sim.Allies.Allied(Player, a.Owner) || a.Count < JoinArmySize || _joinedArmies.Contains(a.Id)) continue;
            if (CutOff(sim, from, a.X, a.Z)) continue;
            _joinedArmies.Add(a.Id);
            Note(sim, $"joins player {a.Owner}'s army {a.Id} marching on the town at {a.X},{a.Z}");
            StartAid(sim, AllyCallKind.Attack, a.Owner, a.X, a.Z, home, issue);
            issue(new AllyCallCommand(Player, a.Owner, AllyCallKind.Join, a.X, a.Z));
            return;
        }
    }

    /// <summary>Its soldiers to spare formed into the aid, for the call (kind) of <paramref name="ally"/> at (x, z).</summary>
    private void StartAid(Simulation sim, AllyCallKind kind, int ally, int x, int z, List<int> home, Action<Command> issue)
    {
        var go = Spare(home);
        if (go.Count == 0) return;
        home.RemoveAll(go.Contains);
        _aidForming.Clear();
        _aidForming.AddRange(go);
        (_aidKind, _aidFor, _aidAt, _aidSize, _aidSent) = (kind, ally, (x, z), go.Count, sim.Tick);
        (_aidStruck, _aidQuiet) = (false, -1);
        AidsSent++;
        Doing = "aid";
        issue(new ArmyCommand(Player, go.ToArray(), 0));
        Note(sim, $"sends {go.Count} soldiers to {kind} at {x},{z} for player {ally}");
    }

    /// <summary>The aid while it is out (see the top of this file).</summary>
    private void AidStep(Simulation sim, Building hall, bool attacked, Action<Command> issue)
    {
        var armies = sim.Armies;
        var u = sim.Units;
        if (_aidForming.Count > 0)
        {
            Army? formed = null;
            foreach (int id in _aidForming)
                if (u.Exists(id) && armies.Of(id) is { } a && a.Owner == Player) { formed = a; break; }
            _aidForming.Clear();
            if (formed == null) return;
            _aidArmy = formed.Id;
            issue(new ArmySetupCommand(Player, formed.Id, true, UnitStance.Aggressive, 0));
            issue(new ArmySiegeApproachCommand(Player, formed.Id, SiegeApproach.Breach)); // as in AiPlayer.Joint.cs
            var (tx, tz) = _aidAt;
            if (_aidKind == AllyCallKind.Attack)
            {
                var (sx, sz) = Toward(tx, tz, formed.PosX, formed.PosZ, AidStageBack, sim.World);
                issue(new ArmyGoalCommand(Player, formed.Id, ArmyGoal.Hold, sx, sz));
            }
            else issue(new ArmyGoalCommand(Player, formed.Id, ArmyGoal.Hold, tx, tz));
            return;
        }
        Doing = "aid";
        var army = armies.Get(_aidArmy);
        if (army == null || army.Count == 0)
        {
            Note(sim, "its aid is gone");
            EndAid(sim, hall, issue);
            return;
        }
        if (attacked)
        {
            Note(sim, "calls its aid home: its own town is attacked");
            EndAid(sim, hall, issue);
            return;
        }
        if (army.Count * 100 < _aidSize * RetreatPercent)
        {
            Note(sim, $"its aid is beaten: the {army.Count} left of {_aidSize} come home");
            EndAid(sim, hall, issue);
            return;
        }
        long out_ = sim.Tick - _aidSent;
        if (out_ > AidTicks)
        {
            EndAid(sim, hall, issue);
            return;
        }
        var (x, z) = _aidAt;
        switch (_aidKind)
        {
            case AllyCallKind.Attack:
                if (!_aidStruck)
                {
                    if (CallersNear(sim, x, z) >= LeastCallers || out_ > AttackWaitTicks)
                    {
                        _aidStruck = true;
                        _aidStruckAt = sim.Tick;
                        Note(sim, $"its aid strikes the town at {x},{z} with player {_aidFor}");
                        issue(new ArmyGoalCommand(Player, army.Id, ArmyGoal.AttackTown, x, z));
                    }
                }
                else if (army.Goal == ArmyGoal.Hold && sim.Tick - _aidStruckAt > 10 * Tps)
                {
                    Note(sim, "its aid has razed the town with its ally and comes home");
                    EndAid(sim, hall, issue);
                }
                break;
            case AllyCallKind.Defend:
                if (out_ > HoldTicks) EndAid(sim, hall, issue);
                break;
            default:
                bool there = Dist2(army.PosX, army.PosZ, x, z) <= (long)DefendRadius * DefendRadius;
                if (!there) break;
                if (NearestEnemy(sim, x, z, DefendRadius, soldiersOnly: true) >= 0) _aidQuiet = -1;
                else if (_aidQuiet < 0) _aidQuiet = sim.Tick;
                else if (sim.Tick - _aidQuiet >= QuietTicks)
                {
                    Note(sim, $"its aid has seen the enemy off at {x},{z} and comes home");
                    EndAid(sim, hall, issue);
                }
                break;
        }
    }

    /// <summary>An ally's town with at least this many rival soldiers in it is helped unasked (monsters raiding it are its own affair).</summary>
    public const int LeastRaiders = 3;

    /// <summary>Rival players' soldiers it sees within <paramref name="r"/> columns of column (x, z).</summary>
    private int RivalSoldiersNear(Simulation sim, int x, int z, int r)
    {
        var u = sim.Units;
        int n = 0;
        for (int i = 0; i < u.Count; i++)
        {
            int o = u.Owner[i];
            if (o >= Simulation.WildPlayer || !Rival(o) || u.Subdued[i] || u.Hp[i] <= 0) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (!def.CanAttack || def.Role is UnitRole.Worker or UnitRole.Trader) continue;
            if (Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), x, z) > (long)r * r) continue;
            if (Smart && !sim.Vision.SeesUnit(Player, i)) continue;
            n++;
        }
        return n;
    }

    /// <summary>The caller's soldiers within <see cref="CallerReach"/> columns of column (x, z).</summary>
    private int CallersNear(Simulation sim, int x, int z)
    {
        var u = sim.Units;
        int n = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != _aidFor || u.Hp[i] <= 0) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (!def.CanAttack || def.Role is UnitRole.Worker or UnitRole.Trader) continue;
            if (Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), x, z) <= (long)CallerReach * CallerReach) n++;
        }
        return n;
    }

    /// <summary>The aid is over: its army is disbanded and its soldiers come home (the hurt to heal).</summary>
    private void EndAid(Simulation sim, Building hall, Action<Command> issue)
    {
        var u = sim.Units;
        var members = new List<int>();
        if (sim.Armies.Get(_aidArmy) is { } a)
            foreach (int m in a.Members)
                if (u.Exists(m)) members.Add(m);
        members.AddRange(_aidForming.FindAll(u.Exists));
        _aidForming.Clear();
        _aidArmy = 0;
        if (members.Count == 0) return;
        var ids = members.ToArray();
        issue(new ArmyCommand(Player, ids, -1));
        foreach (int id in members)
            if (!_leaving.Contains(id)) _leaving.Add(id);
        var (rx, rz) = RallyAt(sim, hall, null);
        issue(new MoveCommand(Player, ids, rx, rz));
        foreach (int id in members)
            if (Hurt(sim, u.IndexOf(id), HealedPercent) && !_mending.Contains(id)) _mending.Add(id);
    }

    /// <summary>A wave or joint attack of its sets out on the town at (x, z): its allies are called to attack it too.</summary>
    private void InviteAllies(Simulation sim, int x, int z, Action<Command> issue)
    {
        if (sim.Tick - _inviteAt < PleaTicks || sim.Allies.AlliesOf(Player).Count == 0) return;
        _inviteAt = sim.Tick;
        issue(new AllyCallCommand(Player, -1, AllyCallKind.Attack, x, z));
    }

    /// <summary>An ally nearly out of food, wood or stone is sent some by it, when it has plenty.</summary>
    private void Share(Simulation sim, List<int> allies, Action<Command> issue)
    {
        if (sim.Tick % (10 * ArmyTicks) >= ArmyTicks) return;
        var mine = sim.Economy.Stockpile(Player);
        foreach (int ally in allies)
        {
            if (sim.Tick - _sharedAt[ally] < ShareTicks && _sharedAt[ally] != 0) continue;
            var theirs = sim.Economy.Stockpile(ally);
            foreach (var g in new[] { Good.Food, Good.Wood, Good.Stone })
            {
                if (theirs[(int)g] >= ShortOf || mine[(int)g] <= PlentyOf) continue;
                _sharedAt[ally] = sim.Tick;
                Note(sim, $"shares {ShareGift} {g} with player {ally}, who is short");
                issue(new GiftCommand(Player, ally, g, ShareGift));
                break;
            }
        }
    }
}
