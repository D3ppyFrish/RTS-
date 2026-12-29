using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Joint attacks (Normal and Hard): a big wave going for a town it can walk to does not set out as one body. It is
// split into two or three armies (see ArmySystem), which are joined into a host and given the town to attack, so
// that each marches to a side of its own, waits there for the others, and then they strike together (see
// ArmySystem.Joint.cs). Hard also sends a feint first, when it has soldiers enough: a small, fast army that makes for
// the front of their town and holds there, drawing their defenders out to it, while the host comes in on the flanks;
// the feint joins the attack once the host strikes. While the joint attack is out Hard sends the soldiers it trains to
// the army of the host that is worst off, and the armies of the host help each other on their own. The armies fight
// on their own (the army system gives their orders), with the computer player's focus fire on top; it calls them
// home when they are beaten, when the town falls with nothing else of theirs it knows of, or when they are needed at
// home, and they are soldiers at home again from then on. Easy and Classic never attack this way.
public sealed partial class AiPlayer
{
    /// <summary>
    /// The fewest soldiers a wave splits into a joint attack: Normal's into two armies; Hard's into two from
    /// <see cref="HardJointFrom"/>, two and a feint from <see cref="FeintFrom"/>, and three from <see cref="ThreeArmiesFrom"/>.
    /// </summary>
    public const int NormalJointFrom = 20, HardJointFrom = 16, FeintFrom = 24, ThreeArmiesFrom = 36;

    /// <summary>A feint is this share (percent) of the wave (at least <see cref="LeastFeint"/>), its fastest soldiers.</summary>
    public const int FeintPercent = 20, LeastFeint = 4;

    /// <summary>How far (columns) in front of the town, on the way the host comes from, the feint holds.</summary>
    public const int FeintDistance = 12;

    /// <summary>
    /// A joint attack that has not taken a building in this long (ticks) comes home: it is stuck, or the town is too
    /// strong for it.
    /// </summary>
    public const int JointGiveUpTicks = 6 * 60 * Tps;

    /// <summary>A joint attack whose armies have all been falling back this long (ticks) is over: they are home.</summary>
    public const int JointRegroupTicks = 90 * Tps;

    /// <summary>
    /// Making its final push, a joint attack whose soldiers have got no nearer the town in this long (ticks), stuck on the
    /// way (at a cliff, say), goes on as one wave: its soldiers find their own ways there (see <see cref="Unstick"/>).
    /// </summary>
    public const int JointStuckTicks = 3 * 60 * Tps;

    /// <summary>A joint attack this near the town (columns) is there, not stuck on the way.</summary>
    public const int JointThere = 40;

    // The groups (unit ids) it has just formed into armies, waiting for their army ids; the feint's group is the last
    // one when there is a feint.
    private readonly List<List<int>> _forming = new();
    private bool _formingFeint;
    // The armies of the host (army ids, in the order they were formed), and the feint's army (0 if none).
    private readonly List<int> _joint = new();
    private int _feint;
    // The town it attacks (column X, Z), the building it was sent for, when it set out, when it last took a
    // building, how many soldiers and what worth it set out with, and since when every army has been falling back.
    private (int X, int Z) _jointAt;
    private int _jointBuilding;
    private long _jointSent, _jointProgress, _jointWorth, _jointBack = -1;
    // How near (columns) its soldiers' middle has got to the town, and when it last got nearer.
    private int _jointNear = int.MaxValue;
    private long _jointNearAt;
    private int _jointSize;
    private bool _feintIn;
    // Soldiers of a joint attack that is over still to be taken out of their armies: one running away cannot be given
    // orders, so it is taken out once it has stopped.
    private readonly List<int> _leaving = new();

    /// <summary>The armies (army ids) of its joint attack that is out, in the order they were formed; empty if none.</summary>
    public IReadOnlyList<int> JointArmies => _joint;

    /// <summary>The army (id) feinting for its joint attack, or 0.</summary>
    public int FeintArmy => _feint;

    /// <summary>
    /// A town with walls, gates or towers it knows of within this many columns of the building it goes for is attacked by
    /// one wave, which brings its whole siege (ladders, tunnels, climbers, bombard ships) to one breach.
    /// </summary>
    public const int WalledReach = 40;

    /// <summary>
    /// Whether a wave big enough for a joint attack goes at a walled town (see <see cref="WalledReach"/>) as one army, which
    /// lays its own siege (on by default; off: as one wave, with the computer player's own siege orders, as before). With
    /// bombard ships it goes as one wave all the same, so that they sail out with it.
    /// </summary>
    public bool SiegeArmies { get; set; } = true;

    /// <summary>Whether it attacks this way at all (on by default; off to play the one-wave attacks alone, as before).</summary>
    public bool JointAttacks { get; set; } = true;

    /// <summary>True while a joint attack of its is out (or its armies are being formed).</summary>
    public bool JointOut => _joint.Count > 0 || _feint != 0 || _forming.Count > 0;

    /// <summary>True if the unit (id) is in the armies of its joint attack, or being formed into one.</summary>
    private bool InJoint(Simulation sim, int id)
    {
        if (!JointOut) return false;
        foreach (var g in _forming)
            if (g.Contains(id)) return true;
        var a = sim.Armies.Of(id);
        return a != null && (a.Id == _feint || _joint.Contains(a.Id));
    }

    /// <summary>
    /// How many armies (and whether a feint) a wave of this many soldiers splits into at its level: (0, false) when it
    /// sets out as one wave.
    /// </summary>
    public static (int Armies, bool Feint) JointPlan(AiLevel level, int soldiers, Content.Temperament temperament = Content.Temperament.Steady) => level switch
    {
        // A schemer feints sooner: from 20 soldiers at Hard, and from 24 at Normal too (AiPlayer.Leader.cs).
        AiLevel.Hard when temperament == Content.Temperament.Schemer && soldiers is >= 20 and < ThreeArmiesFrom => (2, true),
        AiLevel.Normal when temperament == Content.Temperament.Schemer && soldiers >= FeintFrom => (2, true),
        AiLevel.Hard when soldiers >= ThreeArmiesFrom => (3, false),
        AiLevel.Hard when soldiers >= FeintFrom => (2, true),
        AiLevel.Hard when soldiers >= HardJointFrom => (2, false),
        AiLevel.Normal when soldiers >= NormalJointFrom => (2, false),
        _ => (0, false),
    };

    /// <summary>
    /// Sends the wave as a joint attack on the known building <paramref name="building"/> if its level and size call for
    /// one and it can walk there; false (nothing done) if it is to set out as one wave instead. <paramref name="held"/>: how many
    /// of the wave its reserve took.
    /// </summary>
    private bool LaunchJoint(Simulation sim, List<int> wave, int building, Action<Command> issue, int held = 0)
    {
        // Planned for the whole wave, the reserve it held back (AiPlayer.Reserve.cs) with it: the reserve comes out of the host.
        var (armies, feint) = JointPlan(Level, wave.Count + held, Temperament);
        if (!JointAttacks || armies == 0 || building == 0 || Target(sim, building) is not { } foe) return false;
        bool walled = Walled(foe.X, foe.Z);
        // With bombard ships it goes as one wave, which they sail out with to shell the wall from the water (AiPlayer.Ships.cs).
        if (walled && (!SiegeArmies || HasBombards(sim))) return false;
        // A walled town: one army, which brings the whole wave to one way in (ArmySystem.Siege.cs, ArmySystem.Approach.cs).
        if (walled) (armies, feint) = (1, false);
        var u = sim.Units;
        var (cx, cz) = Centroid(sim, wave);
        // Across the water, or a long way round by land: the wave goes as one, by ship (AiPlayer.Ships.cs).
        if (ByLandFar(sim, sim.Walkable.NearestNode(cx, cz, -1), foe.AX, foe.AZ)) return false;
        var rest = new List<int>(wave);
        _forming.Clear();
        _formingFeint = feint;
        List<int>? feinters = null;
        if (feint)
        {
            // The feint: its fastest soldiers that are not machines (ties to the lower id).
            var fast = rest.FindAll(id => !EngineAt(sim, u.IndexOf(id)));
            fast.Sort((a, b) =>
            {
                var sa = sim.Content.Units[u.Def[u.IndexOf(a)]].Speed;
                var sb = sim.Content.Units[u.Def[u.IndexOf(b)]].Speed;
                return sa != sb ? sb.CompareTo(sa) : a.CompareTo(b);
            });
            int n = Math.Max(LeastFeint, wave.Count * FeintPercent / 100);
            feinters = fast.GetRange(0, Math.Min(n, fast.Count));
            rest.RemoveAll(feinters.Contains);
        }
        // The host's armies: dealt out in turn by kind, so that each gets its share of every kind.
        rest.Sort((a, b) =>
        {
            int da = u.Def[u.IndexOf(a)], db = u.Def[u.IndexOf(b)];
            return da != db ? da.CompareTo(db) : a.CompareTo(b);
        });
        for (int k = 0; k < armies; k++) _forming.Add(new List<int>());
        for (int k = 0; k < rest.Count; k++) _forming[k % armies].Add(rest[k]);
        if (feinters != null) _forming.Add(feinters);
        foreach (var g in _forming) issue(new ArmyCommand(Player, g.ToArray(), 0));
        _jointAt = (foe.X, foe.Z);
        _jointBuilding = building;
        _jointSent = _jointProgress = _jointNearAt = sim.Tick;
        _jointNear = int.MaxValue;
        _jointSize = wave.Count;
        _jointWorth = PowerOf(sim, wave);
        _jointBack = -1;
        _feintIn = false;
        _waves++;
        GazeAt(sim, foe.X, foe.Z, issue); // the crystal lens shows where it is going
        Say(sim, LeaderMoment.Attack, issue);
        InviteAllies(sim, foe.X, foe.Z, issue); // its allies called to attack the town too (AiPlayer.Allies.cs)
        if (walled) Note(sim, $"sends its wave of {wave.Count} as one army to lay siege to their walled {foe.Kind} at {foe.X},{foe.Z}");
        else Note(sim, $"splits its wave of {wave.Count} into a joint attack of {armies} armies" + (feint ? $" and a feint of {feinters!.Count}" : "")
            + $" on their {foe.Kind} at {foe.X},{foe.Z}");
        return true;
    }

    /// <summary>True if it has a bombard ship (see AiPlayer.Ships.cs).</summary>
    private bool HasBombards(Simulation sim)
    {
        var u = sim.Units;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == Player && u.Hp[i] > 0 && Bombarder(sim.Content.Units[u.Def[i]])) return true;
        return false;
    }

    /// <summary>True if it knows of a rival wall, gate or tower within <see cref="WalledReach"/> columns of column (x, z).</summary>
    private bool Walled(int x, int z)
    {
        foreach (var k in _known.Values)
            if (k.Kind is BuildingKind.Wall or BuildingKind.Gate or BuildingKind.Tower && Rival(k.Owner)
                && Dist2(k.X, k.Z, x, z) <= (long)WalledReach * WalledReach) return true;
        return false;
    }

    /// <summary>
    /// The joint attack while it is out: its armies get their goals once formed; then it watches how they do (see the
    /// top of this file). <paramref name="home"/> are its soldiers at home, which Hard sends out to the army worst off.
    /// </summary>
    private void JointStep(Simulation sim, Building hall, List<int> home, Action<Command> issue)
    {
        if (_forming.Count > 0)
        {
            Form(sim, hall, issue);
            return;
        }
        Doing = "joint attack";
        var armies = sim.Armies;
        _joint.RemoveAll(id => armies.Get(id) == null);
        if (_feint != 0 && armies.Get(_feint) == null) _feint = 0;
        if (!JointOut) return;
        var members = JointMembers(sim);
        if (members.Count == 0)
        {
            Note(sim, "its joint attack is beaten: the last of it are dead");
            Say(sim, LeaderMoment.Beaten, issue);
            JointBeaten(sim);
            EndJoint(sim, hall, issue);
            return;
        }
        if (members.Count * 100 < _jointSize * RetreatPercent)
        {
            Note(sim, $"its joint attack is beaten: the {members.Count} left of {_jointSize} come home");
            Say(sim, LeaderMoment.Beaten, issue);
            JointBeaten(sim);
            EndJoint(sim, hall, issue);
            return;
        }
        // Every army falling back (regrouping, or gone home to heal) for long enough: the attack has failed.
        bool back = true;
        foreach (int id in _joint)
            if (armies.Get(id) is { } a && a.State == ArmyState.Advancing) back = false;
        if (!back) _jointBack = -1;
        else if (_jointBack < 0) _jointBack = sim.Tick;
        else if (sim.Tick - _jointBack >= JointRegroupTicks)
        {
            Note(sim, "its joint attack has fallen back and comes home");
            Say(sim, LeaderMoment.Beaten, issue);
            JointBeaten(sim);
            EndJoint(sim, hall, issue);
            return;
        }
        // Making its final push it does not give the town up for taking nothing for long (AiPlayer.FinalPush.cs).
        if (!Pushing && sim.Tick - _jointProgress > JointGiveUpTicks)
        {
            Note(sim, "its joint attack has taken nothing for long and comes home");
            EndJoint(sim, hall, issue);
            return;
        }
        if (Pushing && Unstick(sim, hall, members, issue)) return;
        // The feint goes in once the host strikes, or once the host is gone.
        var lead = _joint.Count > 0 ? armies.Get(_joint[0]) : null;
        var host = lead != null ? armies.HostOf(lead) : null;
        if (_feint != 0 && !_feintIn && (host == null || host.Struck))
        {
            _feintIn = true;
            issue(new ArmyGoalCommand(Player, _feint, ArmyGoal.AttackTown, _jointAt.X, _jointAt.Z));
            Note(sim, "its feint joins the attack as the host strikes");
        }
        // The town is taken (the armies hold it): on to the next building of theirs it knows of, or home.
        bool taken = true;
        foreach (int id in JointIds())
            if (armies.Get(id) is { } a && a.Goal != ArmyGoal.Hold) taken = false;
        if (taken)
        {
            var (mx, mz) = Centroid(sim, members);
            if (NextTarget(sim, mx, mz) is { } next && !ByLandFar(sim, sim.Walkable.NearestNode(mx, mz, -1), next.AX, next.AZ))
            {
                Note(sim, $"its joint attack has taken the town and goes on to their {next.Kind} at {next.X},{next.Z}");
                _jointAt = (next.X, next.Z);
                _jointBuilding = next.Id;
                _jointProgress = sim.Tick;
                foreach (int id in JointIds()) issue(new ArmyGoalCommand(Player, id, ArmyGoal.AttackTown, next.X, next.Z));
                return;
            }
            if (Pushing && sim.Fog)
            {
                // Making its final push it does not go home with their town still standing somewhere: its soldiers look
                // for the rest as one wave (AiPlayer.FinalPush.cs).
                EndJoint(sim, hall, issue);
                _wave.AddRange(members.FindAll(id => !_mending.Contains(id)));
                _waveSize = _wave.Count;
                _waveSent = sim.Tick;
                if (_wave.Count == 0 || !Seek(sim, hall, issue)) EndWave();
                return;
            }
            Note(sim, "its joint attack has razed every building of theirs it knew of and comes home");
            EndJoint(sim, hall, issue);
            return;
        }
        if (Target(sim, _jointBuilding) == null)
        {
            _jointProgress = sim.Tick; // the building it was sent for is down
            if (lead != null && lead.Target != 0) _jointBuilding = lead.Target;
        }
        PushCharges(sim, issue); // making its final push, its armies charge the town (AiPlayer.FinalPush.cs)
        if (Skilled) Micro(sim, members, issue);
        if (Hard) JointReinforce(sim, home, issue);
    }

    /// <summary>
    /// Making its final push: a joint attack still more than <see cref="JointThere"/> columns from the town that has got no
    /// nearer in <see cref="JointStuckTicks"/> (in seed 11's free-for-all the Elves' host of 130 stood for ten minutes at a
    /// cliff's edge 240 columns short of the town it was sent for) is broken up and goes on as one wave, each soldier
    /// finding its own way there; the wave looks for a way round, ferries or freezes a crossing as any wave does. True if
    /// it did.
    /// </summary>
    private bool Unstick(Simulation sim, Building hall, List<int> members, Action<Command> issue)
    {
        var (mx, mz) = Centroid(sim, members);
        int far = (int)IntMath.ISqrt(Dist2(mx, mz, _jointAt.X, _jointAt.Z));
        if (far < _jointNear - 8 || far <= JointThere)
        {
            _jointNear = Math.Min(_jointNear, far);
            _jointNearAt = sim.Tick;
            return false;
        }
        if (sim.Tick - _jointNearAt < JointStuckTicks) return false;
        Note(sim, $"its joint attack has got no nearer their town in {JointStuckTicks / 60 / Tps} minutes, {far} columns off: it goes on as one wave");
        int building = Target(sim, _jointBuilding) is { } foe ? foe.Id : 0;
        EndJoint(sim, hall, issue);
        _wave.Clear();
        _wave.AddRange(members.FindAll(id => !_mending.Contains(id)));
        _waveSize = _wave.Count;
        _waveSent = sim.Tick;
        _waveBest = int.MaxValue;
        _waveCheck = sim.Tick;
        _waveBuilding = building;
        if (_wave.Count == 0) EndWave();
        else if (Target(sim, building) is { } t) issue(new AttackMoveCommand(Player, _wave.ToArray(), t.AX, t.AZ));
        else if (!Seek(sim, hall, issue)) EndWave();
        return true;
    }

    /// <summary>The armies just formed get their setup, are joined into a host and given the town; any group that did not form goes home.</summary>
    private void Form(Simulation sim, Building hall, Action<Command> issue)
    {
        var armies = sim.Armies;
        var u = sim.Units;
        var stray = new List<int>();
        for (int k = 0; k < _forming.Count; k++)
        {
            Army? a = null;
            foreach (int id in _forming[k])
                if (u.Exists(id) && armies.Of(id) is { Owner: var o } found && o == Player) { a = found; break; }
            bool isFeint = _formingFeint && k == _forming.Count - 1;
            if (a == null || a.Id == _feint || _joint.Contains(a.Id))
            {
                stray.AddRange(_forming[k]);
                continue;
            }
            // In formation, aggressive; they read the battle and fall back from a fight they are losing (the army system's own call).
            issue(new ArmySetupCommand(Player, a.Id, true, UnitStance.Aggressive, 0));
            // Into a walled town it picks its own way in, as a player's army does (ArmySystem.Approach.cs): towers first,
            // over or under the wall, or through it.
            // Its battle plan, by its leader and the enemy it has seen (AiPlayer.Leader.cs).
            var (plan, rules) = PlanFor(sim, PowerOf(sim, _forming[k]));
            if (plan != BattlePlan.None) issue(new ArmyPlanCommand(Player, a.Id, plan, rules));
            if (isFeint) _feint = a.Id;
            else _joint.Add(a.Id);
        }
        _forming.Clear();
        stray.RemoveAll(id => !u.Exists(id));
        if (stray.Count > 0)
        {
            var (rx, rz) = RallyAt(sim, hall, null);
            issue(new MoveCommand(Player, stray.ToArray(), rx, rz));
        }
        var (tx, tz) = _jointAt;
        if (_joint.Count >= 2) issue(new ArmyHostCommand(Player, _joint.ToArray()));
        foreach (int id in _joint) issue(new ArmyGoalCommand(Player, id, ArmyGoal.AttackTown, tx, tz));
        if (_feint != 0)
        {
            // The front of their town, on the way the host comes from: the feint holds there and draws the defenders out.
            var (cx, cz) = Centroid(sim, JointMembers(sim));
            var (fx, fz) = Toward(tx, tz, cx, cz, FeintDistance, sim.World);
            issue(new ArmyGoalCommand(Player, _feint, ArmyGoal.Hold, fx, fz));
        }
        if (_joint.Count == 0 && _feint != 0)
        {
            // No host formed: the feint is the whole attack.
            _joint.Add(_feint);
            _feint = 0;
            _feintIn = true;
        }
    }

    /// <summary>The armies of the joint attack (host and feint), by id.</summary>
    private List<int> JointIds()
    {
        var ids = new List<int>(_joint);
        if (_feint != 0) ids.Add(_feint);
        return ids;
    }

    /// <summary>Every soldier (id) in the armies of the joint attack.</summary>
    private List<int> JointMembers(Simulation sim)
    {
        var list = new List<int>();
        foreach (int id in JointIds())
            if (sim.Armies.Get(id) is { } a)
                foreach (int m in a.Members)
                    if (sim.Units.Exists(m)) list.Add(m);
        return list;
    }

    /// <summary>Hard remembers what a beaten joint attack was worth, as it does a beaten wave (see <see cref="BeatenTicks"/>).</summary>
    private void JointBeaten(Simulation sim)
    {
        if (Hard) (_beaten, _beatenAt) = (BeatenWorth(_jointWorth), sim.Tick); // only what the rival took (AiPlayer.Finish.cs)
    }

    /// <summary>
    /// Hard: soldiers at home beyond its guard, <see cref="JoinSize"/> or more of them, join the army of the joint attack
    /// worst off (the most enemy weight round it for its own), and walk out to it.
    /// </summary>
    private void JointReinforce(Simulation sim, List<int> home, Action<Command> issue)
    {
        if (sim.Tick % (5 * ArmyTicks) >= ArmyTicks) return;
        var ready = new List<int>(home);
        ready.RemoveAll(_mending.Contains);
        int guard = StayHome(sim, ready); // never into the guard the wave left (AiPlayer.HardArmy.cs)
        if (ready.Count - guard < JoinSize) return;
        var (jx, jz) = _jointAt;
        if (ready.Count - guard < JoinSizeFor(sim, jx, jz)) return; // far off, they go as a body (AiPlayer.Finish.cs)
        Army? worst = null;
        long worstOurs = 1, worstTheirs = -1;
        foreach (int id in JointIds())
        {
            if (sim.Armies.Get(id) is not { } a || a.Count == 0) continue;
            var (ours, theirs) = sim.Armies.Odds(a);
            ours = Math.Max(1, ours);
            // theirs / ours, compared without dividing; ties to the smaller army, then the lower id.
            long cmp = worst == null ? 1 : (theirs * worstOurs).CompareTo(worstTheirs * ours);
            if (cmp == 0) cmp = worst!.Count.CompareTo(a.Count);
            if (cmp > 0) (worst, worstOurs, worstTheirs) = (a, ours, theirs);
        }
        if (worst == null) return;
        var go = ready.GetRange(0, ready.Count - guard);
        Note(sim, $"sends {go.Count} from home to army {worst.Id} of its joint attack");
        issue(new ArmyCommand(Player, go.ToArray(), worst.Id));
        _jointSize += go.Count;
        _jointWorth += PowerOf(sim, go);
    }

    /// <summary>The joint attack is over: its armies are disbanded and their soldiers come home (the hurt to heal).</summary>
    private void EndJoint(Simulation sim, Building hall, Action<Command> issue)
    {
        var u = sim.Units;
        var members = JointMembers(sim);
        foreach (var g in _forming) members.AddRange(g.FindAll(u.Exists));
        _forming.Clear();
        _joint.Clear();
        _feint = 0;
        _jointBack = -1;
        if (members.Count == 0) return;
        var ids = members.ToArray();
        issue(new ArmyCommand(Player, ids, -1)); // out of their armies: soldiers at home again
        foreach (int id in members)
            if (!_leaving.Contains(id)) _leaving.Add(id);
        var (rx, rz) = RallyAt(sim, hall, null);
        issue(new MoveCommand(Player, ids, rx, rz));
        foreach (int id in members)
            if (Hurt(sim, u.IndexOf(id), HealedPercent) && !_mending.Contains(id)) _mending.Add(id);
    }

    /// <summary>Soldiers of a joint attack that is over still in their armies (they were running away) are taken out of them.</summary>
    private void LeaveArmies(Simulation sim, Action<Command> issue)
    {
        if (_leaving.Count == 0) return;
        var u = sim.Units;
        _leaving.RemoveAll(id => !u.Exists(id) || sim.Armies.Of(id) == null || InJoint(sim, id));
        if (_leaving.Count == 0) return;
        var ready = _leaving.FindAll(id => u.Rout[u.IndexOf(id)] == 0);
        if (ready.Count > 0) issue(new ArmyCommand(Player, ready.ToArray(), -1));
    }

    /// <summary>
    /// Enemies at home: a joint attack still near home (half its soldiers or more in armies within
    /// <see cref="RecallRadius"/> of the town hall) comes back to fight them, when <paramref name="recall"/> says they
    /// are worth it. True if it was called back. By its soldiers, not by any one army: the last soldier of an army
    /// that had fallen back home to heal used to count as the attack being near home, and called the other thirty-three
    /// back across the whole map from the last buildings of a town they had taken.
    /// </summary>
    private bool RecallJoint(Simulation sim, Building hall, bool recall, Action<Command> issue)
    {
        if (!JointOut || !recall) return false;
        var (hx, hz) = Middle(hall);
        int near = 0, all = 0;
        foreach (int id in JointIds())
        {
            if (sim.Armies.Get(id) is not { } a) continue;
            all += a.Count;
            if (Dist2(a.PosX, a.PosZ, hx, hz) <= (long)RecallRadius * RecallRadius) near += a.Count;
        }
        if ((near == 0 || near * 2 < all) && _forming.Count == 0) return false;
        Note(sim, "calls its joint attack home to help");
        EndJoint(sim, hall, issue);
        return true;
    }
}
