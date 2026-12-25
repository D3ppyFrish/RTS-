using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>The war a player's general runs (see <c>ArmySystem.General.cs</c>, <see cref="GeneralCommand"/>).</summary>
public enum WarStrategy : byte
{
    /// <summary>No general.</summary>
    None = 0,
    /// <summary>Defend our lands: armies posted over the towns, help sent to a town that is outmatched, enemy forces in our lands driven off.</summary>
    Defend,
    /// <summary>Wear them down: one army guards home, the rest raid the enemy's outlying buildings, never the fights they cannot win.</summary>
    WearDown,
    /// <summary>Take that town: gather the armies, wait until they are strong enough, strike together; pull back and try another way when it fails.</summary>
    TakeTown,
}

/// <summary>How a general goes about taking a town, changed each time an attack fails.</summary>
public enum WarApproach : byte
{
    /// <summary>Gather on the near side and strike once a half again as strong as the defence.</summary>
    Direct = 0,
    /// <summary>Gather on another side of the town and strike from there.</summary>
    OtherSide,
    /// <summary>Raid the town's outlying buildings first, and strike only once twice as strong as the defence.</summary>
    WearDownFirst,
}

/// <summary>What the general has an army doing (see <see cref="Army.Task"/>).</summary>
public enum GeneralTask : byte
{
    None = 0,
    /// <summary>Posted to defend the towns.</summary>
    Guard,
    /// <summary>Sent to a town of ours that is outmatched.</summary>
    Reinforce,
    /// <summary>Sent at an enemy force in our lands.</summary>
    StrikeBack,
    /// <summary>Raiding an outlying building of the enemy's.</summary>
    Raid,
    /// <summary>Holding the border, with nothing of the enemy's to raid.</summary>
    Border,
    /// <summary>Gathering for the attack on the town.</summary>
    Gather,
    /// <summary>In the attack on the town.</summary>
    Strike,
}

/// <summary>What the general last said it is doing (see <see cref="General.Note"/>, <see cref="ArmySystem.Says"/>).</summary>
public enum GeneralNote : byte
{
    None = 0,
    NoArmies,
    Guarding,
    Reinforcing,
    Concentrating,
    StrikingBack,
    Raiding,
    RaidBeaten,
    NoTargets,
    Gathering,
    BuildingUp,
    WearingDown,
    Attacking,
    PullingBack,
    TownTaken,
    NoTown,
    TookCharge,
    Recovering,
}

/// <summary>A player's general: the war it runs and how it stands (see <c>ArmySystem.General.cs</c>).</summary>
public sealed class General
{
    public int Owner { get; internal set; }
    public WarStrategy Strategy { get; internal set; }
    /// <summary>The town to take (column X, Z), for <see cref="WarStrategy.TakeTown"/>.</summary>
    public int X { get; internal set; }
    public int Z { get; internal set; }
    /// <summary>Whose town it is, once a building of theirs has been seen there; -1 before.</summary>
    public int TownOwner { get; internal set; } = -1;
    public WarApproach Approach { get; internal set; }
    /// <summary>Attacks on the town that failed.</summary>
    public int Tries { get; internal set; }
    /// <summary>The weight of the town's defence (see <see cref="ArmySystem.Power"/>) as the general last knew it.</summary>
    public long Defence { get; internal set; }
    /// <summary>Where its armies gather before the attack (column X, Z).</summary>
    public int StageX { get; internal set; }
    public int StageZ { get; internal set; }
    /// <summary>The attack is under way: its armies are striking the town together.</summary>
    public bool Striking { get; internal set; }
    /// <summary>When the attack started (tick), and the weight it started with.</summary>
    internal long StrikeTick, StrikeOurs;
    /// <summary>
    /// After a failed attack: until when (tick) at least its armies fall back to a safe place and recover before they gather
    /// again, or 0; and where that is (column X, Z).
    /// </summary>
    public long RecoverUntil { get; internal set; }
    public int FallX { get; internal set; }
    public int FallZ { get; internal set; }
    /// <summary>When the recovering started (tick).</summary>
    internal long RecoverFrom;
    /// <summary>When the first army got to the gathering place (tick), or 0.</summary>
    internal long GatherFrom;
    /// <summary>The host the general made for the attack (its id), or 0.</summary>
    public int HostId { get; internal set; }

    /// <summary>What it says it is doing (see <see cref="ArmySystem.Says"/>), and what that is about.</summary>
    public GeneralNote Note { get; internal set; }
    public int NoteArmy { get; internal set; }
    public int NoteCount { get; internal set; }
    public int NotePercent { get; internal set; }
    public int NoteX { get; internal set; }
    public int NoteZ { get; internal set; }
    /// <summary>The building kind (definition index) the note is about, or -1.</summary>
    public int NoteDef { get; internal set; } = -1;
    /// <summary>Whose (player) the note's place is, or -1.</summary>
    public int NoteOwner { get; internal set; } = -1;

    /// <summary>Buildings (ids) its raids were beaten off from, and until when (tick) it leaves them alone, in the order they were beaten.</summary>
    internal readonly List<(int Building, long Until)> Avoid = new();
    public IReadOnlyList<(int Building, long Until)> Avoided => Avoid;
    internal bool Fresh;
}

/// <summary>
/// The general (see "The general" under Armies in docs/rules.md): the player puts armies under their general
/// (<see cref="ArmyGeneralCommand"/>) and picks the war it runs (<see cref="GeneralCommand"/>, <see cref="WarStrategy"/>):
/// defend our lands, wear them down, or take that town. Every <see cref="LookSeconds"/> the general looks at the war and gives
/// the armies under it their goals, the same goals the player gives, so each army still marches, fights, reads the battle,
/// adapts and regroups on its own.
///
/// Home comes first, whatever the war: a town of ours with enemies in it (within <see cref="ArmySystem.DefendRadius"/> of
/// its hall) that outweigh the armies there is sent help, the nearest armies first, until ours are half again as heavy; and
/// an enemy too heavy for all its armies together (<see cref="ArmySystem.OutmatchedPercent"/>) is met by all of them at that
/// town, under its towers, rather than one by one. Defending, the rest are posted over the towns to defend them, and an
/// enemy force seen in our lands (within <see cref="BorderReach"/> of a hall) that they outweigh by half again is driven off.
/// Wearing them down, one army guards home and the rest raid the enemy's outlying buildings (seen, more than
/// <see cref="OutlyingReach"/> from any of their town halls, with no more defenders seen round them than the army weighs),
/// nearest first and never two on one; a raid that has to fall back leaves that building alone for <see cref="AvoidSeconds"/>.
/// Taking a town, the armies (all but one guard at home, with three or more) gather <see cref="StageBack"/> columns short of
/// it, and strike together as one host once they weigh <see cref="AttackPercent"/> of its defence as last seen and are all
/// in place (or have waited <see cref="GatherSeconds"/>); short of that it waits for reinforcements. The attack fails when
/// half of its armies fall back outmatched, or it is down to <see cref="FailedPercent"/> of the weight it struck with: the
/// general pulls every army back to gather again, remembers the defence that beat it, and changes its approach: from
/// another side, then wearing the town down first (raiding round it until twice its defence). Once nothing of the enemy's
/// is left there the town is taken and the general goes back to defending our lands.
///
/// It says what it is doing and why (<see cref="Says"/>), and the news of an attack, a pull back, help sent home or a town
/// taken comes as an alert. An order of the player's to one of its armies (a goal, a charge or a retreat, joining or
/// leaving a host) wins: that army leaves the general's command until the player puts it back.
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>Seconds between a general's looks at the war.</summary>
    public const int LookSeconds = 2;
    /// <summary>How far from one of the player's town halls (columns) an enemy force counts as in their lands.</summary>
    public const int BorderReach = 56;
    /// <summary>
    /// How far short of the town (columns) the armies gather before an attack: out of reach of its towers and of the
    /// defenders that turn out round it (at 36 they were picked off while still gathering).
    /// </summary>
    public const int StageBack = 56;
    /// <summary>
    /// How far short of the town (columns), on the way home, they wait while they have less than the strength the attack
    /// takes, and fall back to after a failed attack: waiting for reinforcements, not standing at the enemy's door.
    /// </summary>
    public const int WeakStageBack = 110;
    /// <summary>Striking without every army in place, those in place must be at least this share (percent) of them all.</summary>
    public const int InPlacePercent = 60;
    /// <summary>An army counts as at the gathering place once its main body is within this many columns of it.</summary>
    public const int StagedRadius = 14;
    /// <summary>How long (seconds) after the first army gets to the gathering place the rest are waited for at most.</summary>
    public const int GatherSeconds = 60;
    /// <summary>The armies' weight, in percent of the town's defence, at which they attack.</summary>
    public const int AttackPercent = 150;
    /// <summary>The same, wearing the town down first.</summary>
    public const int PatientPercent = 200;
    /// <summary>An attack down to this share (percent) of the weight it struck with has failed.</summary>
    public const int FailedPercent = 40;
    /// <summary>After a failed attack, how long (seconds) at least its armies recover at a safe place before gathering again.</summary>
    public const int RecoverSeconds = 45;
    /// <summary>The longest (seconds) they wait there for an army still regrouping or healing on its own.</summary>
    public const int RecoverMostSeconds = 180;
    /// <summary>How long (seconds) a building a raid was beaten off from is left alone.</summary>
    public const int AvoidSeconds = 120;
    /// <summary>A building more than this many columns from every town hall of its owner's is outlying, to be raided.</summary>
    public const int OutlyingReach = TownRadius + 6;
    /// <summary>How far round the town (columns) the general raids, wearing it down first.</summary>
    public const int WearReach = 64;

    private readonly List<General> _generals = new();

    /// <summary>Every general, in player order.</summary>
    public IReadOnlyList<General> Generals => _generals;

    /// <summary>The player's general, or null.</summary>
    public General? GeneralOf(int player)
    {
        foreach (var g in _generals) if (g.Owner == player) return g;
        return null;
    }

    /// <summary>The player's armies under their general, in id order.</summary>
    public List<Army> Commanded(int player)
    {
        var list = new List<Army>();
        foreach (var a in _armies)
            if (a.Owner == player && a.UnderGeneral && a.Count > 0) list.Add(a);
        return list;
    }

    // --- Commands ----------------------------------------------------------------------------------

    internal void Apply(GeneralCommand c)
    {
        if (!Enum.IsDefined(c.Strategy) || c.PlayerId < 0 || c.PlayerId >= Simulation.WildPlayer) return;
        var g = GeneralOf(c.PlayerId);
        if (c.Strategy == WarStrategy.None)
        {
            if (g == null) return;
            foreach (var a in _armies)
                if (a.Owner == g.Owner && a.UnderGeneral) Release(g, a);
            BreakHost(g);
            _generals.Remove(g);
            return;
        }
        if (c.Strategy == WarStrategy.TakeTown && !OnMap(c.X, c.Z)) return;
        g ??= NewGeneral(c.PlayerId);
        g.Strategy = c.Strategy;
        (g.X, g.Z) = c.Strategy == WarStrategy.TakeTown ? (c.X, c.Z) : (0, 0);
        Restart(g);
    }

    internal void Apply(ArmyGeneralCommand c)
    {
        foreach (int id in c.Armies)
        {
            var a = Get(id);
            if (a == null || a.Owner != c.PlayerId || a.UnderGeneral == c.On) continue;
            var g = GeneralOf(c.PlayerId);
            if (c.On)
            {
                if (g == null)
                {
                    g = NewGeneral(c.PlayerId);
                    g.Strategy = WarStrategy.Defend;
                }
                a.UnderGeneral = true;
                a.Task = GeneralTask.None;
                a.TaskTarget = 0;
                g.Fresh = true;
            }
            else if (g != null) Release(g, a);
            else a.UnderGeneral = false;
        }
    }

    /// <summary>The player gave the army an order of their own: if it was under the general, it leaves the general's command.</summary>
    private void TakeCharge(Army a)
    {
        if (!a.UnderGeneral) return;
        var g = GeneralOf(a.Owner);
        if (g == null)
        {
            a.UnderGeneral = false;
            return;
        }
        Release(g, a);
        Say(g, GeneralNote.TookCharge, a.Id, 0, 0, a.PosX, a.PosZ);
        g.Fresh = true;
    }

    private General NewGeneral(int player)
    {
        var g = new General { Owner = player };
        int k = 0;
        while (k < _generals.Count && _generals[k].Owner < player) k++;
        _generals.Insert(k, g);
        return g;
    }

    /// <summary>A new war: the general starts over, and every army under it gets new orders.</summary>
    private void Restart(General g)
    {
        BreakHost(g);
        g.Approach = WarApproach.Direct;
        g.Tries = 0;
        g.Defence = 0;
        g.Striking = false;
        g.GatherFrom = 0;
        g.RecoverUntil = 0;
        g.TownOwner = -1;
        g.Avoid.Clear();
        foreach (var a in _armies)
            if (a.Owner == g.Owner && a.UnderGeneral) (a.Task, a.TaskTarget) = (GeneralTask.None, 0);
        g.Fresh = true;
    }

    private void Release(General g, Army a)
    {
        a.UnderGeneral = false;
        if (g.HostId != 0 && a.Host == g.HostId) LeaveHost(a);
        a.Task = GeneralTask.None;
        a.TaskTarget = 0;
    }

    private void BreakHost(General g)
    {
        if (g.HostId == 0) return;
        foreach (var h in _hosts)
            if (h.Id == g.HostId) Dissolve(h);
        _hosts.RemoveAll(h => h.Ids.Count < 2);
        g.HostId = 0;
    }

    // --- Step --------------------------------------------------------------------------------------

    private void StepGenerals()
    {
        if (_generals.Count == 0) return;
        long tick = _sim.Tick;
        foreach (var g in _generals)
        {
            if ((tick + g.Owner * 7) % (LookSeconds * Tps) != 0 && !g.Fresh) continue;
            g.Fresh = false;
            Look(g);
        }
    }

    /// <summary>The general's look at the war: home first, then the war it runs.</summary>
    private void Look(General g)
    {
        long tick = _sim.Tick;
        g.Avoid.RemoveAll(v => v.Until <= tick);
        var force = Commanded(g.Owner);
        foreach (var a in force) Prune(a);
        force.RemoveAll(a => a.Count == 0);
        if (force.Count == 0)
        {
            BreakHost(g);
            Say(g, GeneralNote.NoArmies, 0, 0, 0, 0, 0);
            return;
        }
        var halls = Halls(g.Owner);
        var busy = new List<Army>();
        bool home = DefendHome(g, force, halls, busy);
        var free = force.FindAll(a => !busy.Contains(a));
        switch (g.Strategy)
        {
            case WarStrategy.WearDown:
                WearDown(g, free, halls, home);
                break;
            case WarStrategy.TakeTown:
                Take(g, free, halls, home);
                break;
            default:
                Guard(g, free, halls, home);
                break;
        }
    }

    /// <summary>The player's finished town halls, in id order.</summary>
    private List<Building> Halls(int player)
    {
        var list = new List<Building>();
        foreach (var b in _sim.Buildings.All)
            if (b.Owner == player && b.Active && b.Def.Kind == BuildingKind.TownHall) list.Add(b);
        return list;
    }

    private static (int X, int Z) Centre(Building b) => ((b.X + b.MaxX) / 2, (b.Z + b.MaxZ) / 2);

    /// <summary>The weight of the army's soldiers that are not off healing (see <see cref="Power"/>).</summary>
    private long FitPower(Army a) => RegroupOdds(a).Ours;

    /// <summary>
    /// Gives the army a goal from the general, unless it has it already. An army falling back or regrouping is left to it
    /// unless <paramref name="force"/> (the general pulling it back). False if it was left alone.
    /// </summary>
    private bool Order(Army a, ArmyGoal goal, int x, int z, bool force = false)
    {
        if (a.State != ArmyState.Advancing && !force) return false;
        if (a.Goal == goal && a.X == x && a.Z == z && a.State == ArmyState.Advancing) return true;
        SetGoal(a, goal, x, z, 0, 0);
        return true;
    }

    // --- Home --------------------------------------------------------------------------------------

    /// <summary>
    /// A town of ours that enemies outweigh: help for it, or every army there when the enemy outweighs them all. True if
    /// any army was sent home (they are added to <paramref name="busy"/>).
    /// </summary>
    private bool DefendHome(General g, List<Army> force, List<Building> halls, List<Army> busy)
    {
        Building? worst = null;
        long worstThreat = 0;
        foreach (var hall in halls)
        {
            var (hx, hz) = Centre(hall);
            long t = Enemy(g.Owner, hx, hz, DefendRadius, out _, out _);
            if (t > worstThreat) (worst, worstThreat) = (hall, t);
        }
        // With our own towns clear, an ally's town attacked within AllyReach of one of ours is ours to help, unless the
        // war is taking a town (see AllianceSystem).
        if (worst == null && g.Strategy != WarStrategy.TakeTown && halls.Count > 0)
            foreach (var b in _sim.Buildings.All)
            {
                if (!b.Active || b.Def.Kind != BuildingKind.TownHall || !_sim.Allies.Allied(g.Owner, b.Owner)) continue;
                var (bx, bz) = Centre(b);
                bool close = false;
                foreach (var hall in halls)
                    if (Centre(hall) is var (cx, cz) && !Far(bx, bz, cx, cz, AllyReach)) close = true;
                if (!close) continue;
                long t = Enemy(g.Owner, bx, bz, DefendRadius, out _, out _);
                if (t > worstThreat) (worst, worstThreat) = (b, t);
            }
        if (worst == null)
        {
            foreach (var a in force)
                if (a.Task == GeneralTask.Reinforce) (a.Task, a.TaskTarget) = (GeneralTask.None, 0);
            return false;
        }
        var (wx, wz) = Centre(worst);
        long total = 0;
        foreach (var a in force) total += FitPower(a);
        if (worstThreat * 100 >= total * OutmatchedPercent)
        {
            // Too heavy for all of them together: they meet it together, at the town, under its towers.
            BreakHost(g);
            g.Striking = false;
            foreach (var a in force)
            {
                Order(a, ArmyGoal.Hold, wx, wz, force: true);
                (a.Task, a.TaskTarget) = (GeneralTask.Reinforce, worst.Id);
                busy.Add(a);
            }
            Say(g, GeneralNote.Concentrating, 0, force.Count, Percent(total, worstThreat), wx, wz);
            return true;
        }
        // Help from the nearest armies until ours there are half again as heavy; those in the attack on a town last.
        long ours = 0;
        var near = new List<(int Late, long D, Army A)>();
        foreach (var a in force)
        {
            if (a.Task == GeneralTask.Reinforce && a.TaskTarget == worst.Id || !Far(a.PosX, a.PosZ, wx, wz, DefendRadius + GatherRadius))
            {
                ours += FitPower(a);
                if (a.Task == GeneralTask.Reinforce) busy.Add(a);
                continue;
            }
            if (a.State != ArmyState.Advancing) continue;
            near.Add((a.Task == GeneralTask.Strike ? 1 : 0, Dist2(a.PosX, a.PosZ, wx, wz), a));
        }
        near.Sort((p, q) => p.Late != q.Late ? p.Late.CompareTo(q.Late) : p.D != q.D ? p.D.CompareTo(q.D) : p.A.Id.CompareTo(q.A.Id));
        Army? sent = null;
        int count = 0;
        foreach (var (_, _, a) in near)
        {
            if (ours * 100 >= worstThreat * ReengagePercent) break;
            Order(a, ArmyGoal.Hold, wx, wz);
            if (a.Host != 0 && a.Host == g.HostId) LeaveHost(a);
            (a.Task, a.TaskTarget) = (GeneralTask.Reinforce, worst.Id);
            busy.Add(a);
            ours += FitPower(a);
            sent ??= a;
            count++;
        }
        foreach (var a in force)
            if (a.Task == GeneralTask.Reinforce && a.TaskTarget != worst.Id) (a.Task, a.TaskTarget) = (GeneralTask.None, 0);
        if (sent != null) Say(g, GeneralNote.Reinforcing, sent.Id, count, Percent(ours, worstThreat), wx, wz);
        else if (busy.Count > 0) Say(g, GeneralNote.Reinforcing, busy[0].Id, busy.Count, Percent(ours, worstThreat), wx, wz);
        return busy.Count > 0;
    }

    // --- Defend our lands --------------------------------------------------------------------------

    /// <summary>Defending: an enemy force in our lands that they outweigh is driven off; the rest are posted over the towns.</summary>
    private void Guard(General g, List<Army> free, List<Building> halls, bool home)
    {
        var strikers = StrikeBack(g, free, halls);
        int guards = 0;
        foreach (var a in free)
        {
            if (strikers.Contains(a)) continue;
            if (Post(a, halls, guards)) guards++;
        }
        if (home) return;
        if (strikers.Count > 0)
            Say(g, GeneralNote.StrikingBack, strikers[0].Id, strikers.Count, 0, strikers[0].X, strikers[0].Z);
        else
            Say(g, GeneralNote.Guarding, 0, guards, halls.Count, 0, 0);
    }

    /// <summary>Posts the army to defend the towns, at the <paramref name="k"/>th town in turn. False with no town to post it at.</summary>
    private bool Post(Army a, List<Building> halls, int k)
    {
        if (halls.Count == 0) return false;
        var hall = halls[k % halls.Count];
        var (x, z) = Centre(hall);
        if (a.Task != GeneralTask.Guard || a.TaskTarget != hall.Id || a.Goal != ArmyGoal.DefendTowns)
        {
            if (!Order(a, ArmyGoal.DefendTowns, x, z)) return true;
        }
        (a.Task, a.TaskTarget) = (GeneralTask.Guard, hall.Id);
        return true;
    }

    /// <summary>
    /// The armies (of <paramref name="free"/>) sent at an enemy force in our lands: the force nearest a town of ours outside
    /// it and within <see cref="BorderReach"/>, when they outweigh it by half again; those already at it stay at it while it is there.
    /// </summary>
    private List<Army> StrikeBack(General g, List<Army> free, List<Building> halls)
    {
        var sent = new List<Army>();
        // Those already at it: on while there is an enemy where they were sent.
        foreach (var a in free)
        {
            if (a.Task != GeneralTask.StrikeBack) continue;
            if (a.State == ArmyState.Advancing && Enemy(a.Owner, a.X, a.Z, out _, out _) > 0) sent.Add(a);
            else (a.Task, a.TaskTarget) = (GeneralTask.None, 0);
        }
        if (sent.Count > 0) return sent;
        var u = U;
        int best = -1;
        long bestD = long.MaxValue;
        for (int t = 0; t < u.Count; t++)
        {
            if (!Raider(g.Owner, t) || u.Rout[t] > 0 || Power(t) == 0 || !_sim.Vision.SeesUnit(g.Owner, t)) continue;
            int tx = u.X[t].FloorToInt(), tz = u.Z[t].FloorToInt();
            long d = long.MaxValue;
            foreach (var hall in halls) d = Math.Min(d, hall.ColumnDistance(tx, tz));
            if (d <= DefendRadius || d > BorderReach || d >= bestD) continue;
            best = t;
            bestD = d;
        }
        if (best < 0) return sent;
        long theirs = Enemy(g.Owner, u.X[best].FloorToInt(), u.Z[best].FloorToInt(), out int cx, out int cz);
        var near = new List<(long D, Army A)>();
        long all = 0;
        foreach (var a in free)
        {
            if (a.State != ArmyState.Advancing) continue;
            near.Add((Dist2(a.PosX, a.PosZ, cx, cz), a));
            all += FitPower(a);
        }
        if (all * 100 < theirs * ReengagePercent) return sent; // not strong enough: they stay on guard
        near.Sort((p, q) => p.D != q.D ? p.D.CompareTo(q.D) : p.A.Id.CompareTo(q.A.Id));
        long ours = 0;
        foreach (var (_, a) in near)
        {
            if (ours * 100 >= theirs * ReengagePercent) break;
            Order(a, ArmyGoal.Hold, cx, cz);
            (a.Task, a.TaskTarget) = (GeneralTask.StrikeBack, 0);
            sent.Add(a);
            ours += FitPower(a);
        }
        return sent;
    }

    // --- Wear them down ----------------------------------------------------------------------------

    /// <summary>Wearing them down: one army guards home (with two or more), the rest raid.</summary>
    private void WearDown(General g, List<Army> free, List<Building> halls, bool home)
    {
        var raiders = new List<Army>(free);
        Army? guard = null;
        if (free.Count >= 2 && halls.Count > 0)
        {
            guard = free.Find(a => a.Task == GeneralTask.Guard) ?? Nearest(free, halls[0]);
            Post(guard, halls, 0);
            raiders.Remove(guard);
        }
        var (raiding, beaten) = Raid(g, raiders, halls, -1, 0, 0, 0);
        if (home) return;
        if (beaten != null) Say(g, GeneralNote.RaidBeaten, beaten.Id, raiding.Count, 0, beaten.X, beaten.Z);
        else if (raiding.Count > 0) SayRaid(g, GeneralNote.Raiding, raiding, guard);
        else Say(g, GeneralNote.NoTargets, guard?.Id ?? 0, raiders.Count, 0, 0, 0);
    }

    private void SayRaid(General g, GeneralNote note, List<Army> raiding, Army? guard)
    {
        var first = raiding[0];
        var b = _sim.Buildings.Get(first.TaskTarget);
        Say(g, note, first.Id, raiding.Count, 0, first.X, first.Z, b?.Def.Index ?? -1, b?.Owner ?? -1);
        g.NoteArmy = first.Id;
        if (guard != null) g.NotePercent = guard.Id; // the guard at home, for the words
    }

    /// <summary>The army of the list nearest the building's middle (ties to the lower id).</summary>
    private static Army Nearest(List<Army> armies, Building b)
    {
        var (x, z) = Centre(b);
        Army best = armies[0];
        long bestD = long.MaxValue;
        foreach (var a in armies)
        {
            long d = Dist2(a.PosX, a.PosZ, x, z);
            if (d >= bestD) continue;
            best = a;
            bestD = d;
        }
        return best;
    }

    /// <summary>
    /// The raiders each raid an outlying building of the enemy's (only <paramref name="owner"/>'s within <paramref name="reach"/>
    /// of (x, z), when given), or hold the border with none to raid. Returns the armies raiding, and one whose raid was
    /// just beaten off (or null).
    /// </summary>
    private (List<Army> Raiding, Army? Beaten) Raid(General g, List<Army> raiders, List<Building> halls, int owner, int x, int z, int reach)
    {
        var raiding = new List<Army>();
        Army? beaten = null;
        var taken = new List<int>();
        foreach (var a in raiders)
            if (a.Task == GeneralTask.Raid && a.TaskTarget != 0) taken.Add(a.TaskTarget);
        foreach (var a in raiders)
        {
            if (a.Task == GeneralTask.Raid)
            {
                var held = _sim.Buildings.Get(a.TaskTarget);
                bool stands = held != null && !held.Planned && _sim.Truces.Hostile(g.Owner, held.Owner);
                if (stands && a.State == ArmyState.FallingBack && a.RegroupUntil > 0)
                {
                    // Beaten off: that building is left alone a while, and the army regroups on its own.
                    g.Avoid.Add((a.TaskTarget, _sim.Tick + (long)AvoidSeconds * Tps));
                    taken.Remove(a.TaskTarget);
                    (a.Task, a.TaskTarget) = (GeneralTask.None, 0);
                    beaten ??= a;
                    continue;
                }
                if (stands)
                {
                    raiding.Add(a);
                    continue;
                }
                taken.Remove(a.TaskTarget);
                (a.Task, a.TaskTarget) = (GeneralTask.None, 0);
            }
            if (a.State != ArmyState.Advancing) continue;
            var target = RaidTarget(g, a, taken, owner, x, z, reach);
            if (target == null)
            {
                Border(g, a, halls);
                continue;
            }
            var (bx, bz) = Centre(target);
            Order(a, ArmyGoal.AttackTown, bx, bz);
            (a.Task, a.TaskTarget) = (GeneralTask.Raid, target.Id);
            taken.Add(target.Id);
            raiding.Add(a);
        }
        return (raiding, beaten);
    }

    /// <summary>
    /// The outlying building of the enemy's nearest the army that it can beat: seen, not a town hall, wall, gate or tower, more
    /// than <see cref="OutlyingReach"/> from every town hall of its owner's the player has seen, not raided by another army,
    /// not one a raid was beaten off from lately, with no more defenders seen round it than the army weighs.
    /// </summary>
    private Building? RaidTarget(General g, Army a, List<int> taken, int owner, int x, int z, int reach)
    {
        var halls = new List<Building>();
        foreach (var b in _sim.Buildings.All)
            if (b.Def.Kind == BuildingKind.TownHall && !b.Planned && b.Owner >= 0 && _sim.Truces.Hostile(g.Owner, b.Owner) && Known(g.Owner, b))
                halls.Add(b);
        long ours = FitPower(a);
        Building? best = null;
        long bestD = long.MaxValue;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Planned || b.Owner < 0 || b.Owner >= Simulation.WildPlayer || !_sim.Truces.Hostile(g.Owner, b.Owner)) continue;
            if (b.Def.Kind is BuildingKind.TownHall or BuildingKind.Gate || b.Def.IsRampart) continue;
            if (owner >= 0 && b.Owner != owner) continue;
            var (bx, bz) = Centre(b);
            if (reach > 0 && Far(bx, bz, x, z, reach)) continue;
            long d = Dist2(a.PosX, a.PosZ, bx, bz);
            if (d >= bestD || taken.Contains(b.Id) || !Known(g.Owner, b)) continue;
            bool avoided = false;
            foreach (var v in g.Avoid) avoided |= v.Building == b.Id;
            if (avoided) continue;
            bool outlying = true;
            foreach (var h in halls)
                if (h.Owner == b.Owner && h.ColumnDistance(bx, bz) <= OutlyingReach) outlying = false;
            if (!outlying) continue;
            if (Enemy(g.Owner, bx, bz, out _, out _) >= ours) continue;
            best = b;
            bestD = d;
        }
        return best;
    }

    /// <summary>True if the player has seen the building's middle.</summary>
    private bool Known(int player, Building b)
    {
        var (x, z) = Centre(b);
        return _sim.Vision.At(player, x, z) != Sight.Unseen;
    }

    /// <summary>With nothing to raid, the army holds the border: a third of the way from our town nearest the enemy to the nearest enemy building seen.</summary>
    private void Border(General g, Army a, List<Building> halls)
    {
        Building? foe = null;
        long bestD = long.MaxValue;
        Building? from = null;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Planned || b.Owner < 0 || b.Owner >= Simulation.WildPlayer || !_sim.Truces.Hostile(g.Owner, b.Owner) || !Known(g.Owner, b)) continue;
            var (bx, bz) = Centre(b);
            foreach (var h in halls)
            {
                long d = h.CentreDistance2(bx, bz);
                if (d >= bestD) continue;
                (foe, from, bestD) = (b, h, d);
            }
        }
        if (foe == null || from == null)
        {
            Post(a, halls, 0);
            return;
        }
        var (fx, fz) = Centre(from);
        var (ex, ez) = Centre(foe);
        int x = fx + (ex - fx) / 3, z = fz + (ez - fz) / 3;
        if (a.Task != GeneralTask.Border || a.Goal != ArmyGoal.Hold || Far(a.X, a.Z, x, z, 8))
            Order(a, ArmyGoal.Hold, x, z);
        (a.Task, a.TaskTarget) = (GeneralTask.Border, 0);
    }

    // --- Take that town ----------------------------------------------------------------------------

    /// <summary>Taking the town: gather, wait to be strong enough, strike together; pull back and change approach when it fails.</summary>
    private void Take(General g, List<Army> free, List<Building> halls, bool home)
    {
        long tick = _sim.Tick;
        // What of the enemy's the player has seen there, and its heart: their town hall, else the building nearest the spot.
        Building? heart = null;
        bool heartHall = false;
        long heartD = long.MaxValue;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Planned || b.Owner < 0 || b.Owner >= Simulation.WildPlayer || !_sim.Truces.Hostile(g.Owner, b.Owner)) continue;
            if (b.ColumnDistance(g.X, g.Z) > TownRadius || !Known(g.Owner, b)) continue;
            bool hall = b.Def.Kind == BuildingKind.TownHall;
            long d = b.CentreDistance2(g.X, g.Z);
            if (heartHall && !hall || heartHall == hall && d >= heartD) continue;
            (heart, heartHall, heartD) = (b, hall, d);
        }
        if (heart == null && _sim.Vision.Sees(g.Owner, g.X, g.Z))
        {
            // Nothing of theirs there: taken, or never a town.
            var note = g.TownOwner >= 0 ? GeneralNote.TownTaken : GeneralNote.NoTown;
            int owner = g.TownOwner;
            int x = g.X, z = g.Z;
            g.Strategy = WarStrategy.Defend;
            Restart(g);
            Say(g, note, 0, 0, 0, x, z, -1, owner);
            return;
        }
        if (heart != null) g.TownOwner = heart.Owner;
        var (tx, tz) = heart != null ? Centre(heart) : (g.X, g.Z);
        if (_sim.Vision.Sees(g.Owner, tx, tz)) g.Defence = Enemy(g.Owner, tx, tz, TownRadius + 4, out _, out _);

        // One army guards home, with three or more.
        var strikers = new List<Army>(free);
        if (free.Count >= 3 && halls.Count > 0 && !g.Striking)
        {
            var guard = free.Find(a => a.Task == GeneralTask.Guard) ?? Nearest(free, halls[0]);
            Post(guard, halls, 0);
            strikers.Remove(guard);
        }
        else if (g.Striking)
        {
            var guard = free.Find(a => a.Task == GeneralTask.Guard);
            if (guard != null) strikers.Remove(guard);
        }
        long ours = 0;
        foreach (var a in strikers) ours += FitPower(a);

        if (g.Striking)
        {
            var attackers = strikers.FindAll(a => a.Task == GeneralTask.Strike);
            int fled = 0;
            long threat = 0;
            foreach (var a in attackers)
                if (a.State == ArmyState.FallingBack && a.RegroupUntil > 0)
                {
                    fled++;
                    threat = Math.Max(threat, a.Threat);
                }
            if (attackers.Count == 0)
            {
                // Every army of the attack was called home: it is off, not lost, and they gather again after.
                g.Striking = false;
                g.GatherFrom = 0;
                BreakHost(g);
            }
            else if (fled * 2 >= attackers.Count || ours * 100 < g.StrikeOurs * FailedPercent)
            {
                // It is failing: everyone back to gather again, and another way next time.
                g.Tries++;
                g.Defence = Math.Max(g.Defence, threat);
                g.Striking = false;
                g.GatherFrom = 0;
                BreakHost(g);
                g.Approach = g.Tries % 2 == 1 ? WarApproach.OtherSide : WarApproach.WearDownFirst;
                // Back out of reach to a safe place on the way home to recover, not to the next gathering place by the
                // town: the armies regrouping on their own are left to it and come there once they go out again.
                (g.FallX, g.FallZ) = Fallback(g, halls, tx, tz);
                g.RecoverFrom = tick;
                g.RecoverUntil = tick + (long)RecoverSeconds * Tps;
                foreach (var a in strikers)
                {
                    Order(a, ArmyGoal.Hold, g.FallX, g.FallZ);
                    (a.Task, a.TaskTarget) = (GeneralTask.Gather, 0);
                }
                if (!home) Say(g, GeneralNote.PullingBack, 0, strikers.Count, (int)g.Approach, tx, tz, -1, g.TownOwner);
                return;
            }
            if (!g.Striking) return;
            // An attacker that took its spot and found the town's buildings beyond it goes back in at what is left.
            if (heart != null)
                foreach (var a in attackers)
                    if (a.Goal != ArmyGoal.AttackTown && a.State == ArmyState.Advancing) Strike(g, a, tx, tz);
            // Reinforcements join the attack as they come.
            var joining = strikers.FindAll(a => a.Task != GeneralTask.Strike && a.State == ArmyState.Advancing);
            foreach (var a in joining) Strike(g, a, tx, tz);
            if (!home) Say(g, GeneralNote.Attacking, 0, attackers.Count + joining.Count, Percent(ours, g.Defence), tx, tz, -1, g.TownOwner);
            return;
        }

        if (g.RecoverUntil > 0 && Recovering(g, strikers, home, tx, tz)) return;
        long need = g.Defence * (g.Approach == WarApproach.WearDownFirst ? PatientPercent : AttackPercent) / 100;
        // Short of the strength it takes, they wait for reinforcements on the way home, out of reach and clear of known
        // dangers, whatever the approach (not on the far side of the town, where the other side was), and move up to the
        // gathering place only once strong enough. (Waiting there at 55% on the vast map, an army was picked off from 12
        // to 7 over a quarter of an hour while the reinforcements it waited for never came.)
        (g.StageX, g.StageZ) = ours < need ? Fallback(g, halls, tx, tz) : Stage(g, halls, tx, tz);
        if (g.Approach == WarApproach.WearDownFirst && ours < need && g.TownOwner >= 0)
        {
            // Wearing the town down first: raiding round it until strong enough.
            var (raiding, _) = Raid(g, strikers, halls, g.TownOwner, tx, tz, WearReach);
            foreach (var a in strikers)
                if (!raiding.Contains(a) && a.Task != GeneralTask.Gather && a.State == ArmyState.Advancing)
                {
                    Order(a, ArmyGoal.Hold, g.StageX, g.StageZ);
                    (a.Task, a.TaskTarget) = (GeneralTask.Gather, 0);
                }
            if (!home) Say(g, GeneralNote.WearingDown, 0, raiding.Count, (int)Math.Min(99, ours * 100 / Math.Max(1, need)), tx, tz, -1, g.TownOwner);
            return;
        }
        int inPlace = 0;
        long placed = 0;
        foreach (var a in strikers)
        {
            if (a.Task != GeneralTask.Gather || a.Goal != ArmyGoal.Hold || Far(a.X, a.Z, g.StageX, g.StageZ, 4))
            {
                if (!Order(a, ArmyGoal.Hold, g.StageX, g.StageZ)) continue;
                (a.Task, a.TaskTarget) = (GeneralTask.Gather, 0);
            }
            if (a.State == ArmyState.Advancing && !Far(a.PosX, a.PosZ, a.StandX, a.StandZ, StagedRadius))
            {
                inPlace++;
                placed += FitPower(a);
            }
        }
        if (inPlace > 0 && g.GatherFrom == 0) g.GatherFrom = tick;
        if (inPlace == 0) g.GatherFrom = 0;
        bool allIn = inPlace == strikers.Count && strikers.Count > 0;
        bool waited = g.GatherFrom > 0 && tick - g.GatherFrom >= (long)GatherSeconds * Tps;
        // Not all in after waiting: those in place go only if they are most of the strength (one army in place does not
        // strike alone while the rest are still on the road) and enough for the defence.
        if (ours >= need && (allIn || waited && placed >= need && placed * 100 >= ours * InPlacePercent) && strikers.Count > 0)
        {
            // Strong enough, and in place: they strike together, as one host.
            var go = strikers.FindAll(a => a.State == ArmyState.Advancing && (allIn || !Far(a.PosX, a.PosZ, a.StandX, a.StandZ, StagedRadius)));
            BreakHost(g);
            if (go.Count >= 2) g.HostId = Join(g.Owner, new List<Army>(go));
            foreach (var a in go) Strike(g, a, tx, tz);
            g.Striking = true;
            g.StrikeTick = tick;
            g.StrikeOurs = Math.Max(1, ours);
            if (!home) Say(g, GeneralNote.Attacking, 0, go.Count, Percent(ours, g.Defence), tx, tz, -1, g.TownOwner);
            return;
        }
        if (home) return;
        if (ours < need) Say(g, GeneralNote.BuildingUp, 0, strikers.Count, (int)Math.Min(99, ours * 100 / Math.Max(1, need)), tx, tz, -1, g.TownOwner);
        else Say(g, GeneralNote.Gathering, inPlace, strikers.Count, Percent(ours, g.Defence), tx, tz, -1, g.TownOwner);
    }

    /// <summary>The army goes in: Attack a town on the town's heart, in the general's host if there is one.</summary>
    private void Strike(General g, Army a, int tx, int tz)
    {
        if (g.HostId != 0 && a.Host != g.HostId)
        {
            LeaveHost(a);
            foreach (var h in _hosts)
                if (h.Id == g.HostId)
                {
                    int k = 0;
                    while (k < h.Ids.Count && h.Ids[k] < a.Id) k++;
                    h.Ids.Insert(k, a.Id);
                    a.Host = h.Id;
                }
        }
        Order(a, ArmyGoal.AttackTown, tx, tz, force: true);
        (a.Task, a.TaskTarget) = (GeneralTask.Strike, 0);
    }

    /// <summary>
    /// After a failed attack: the armies hold the safe place they fell back to until <see cref="General.RecoverUntil"/> and
    /// none of them is still regrouping or healing on its own (for <see cref="RecoverMostSeconds"/> at most). True while
    /// they are at it (the general does nothing else with them).
    /// </summary>
    private bool Recovering(General g, List<Army> strikers, bool home, int tx, int tz)
    {
        long tick = _sim.Tick;
        int ready = 0;
        foreach (var a in strikers)
        {
            if (a.State != ArmyState.Advancing) continue;
            if (a.Task != GeneralTask.Gather || a.Goal != ArmyGoal.Hold || Far(a.X, a.Z, g.FallX, g.FallZ, 4))
            {
                if (!Order(a, ArmyGoal.Hold, g.FallX, g.FallZ)) continue;
                (a.Task, a.TaskTarget) = (GeneralTask.Gather, 0);
            }
            if (!Far(a.PosX, a.PosZ, a.StandX, a.StandZ, StagedRadius)) ready++;
        }
        bool waiting = tick < g.RecoverUntil || ready < strikers.Count && tick - g.RecoverFrom < (long)RecoverMostSeconds * Tps;
        if (!waiting || strikers.Count == 0)
        {
            g.RecoverUntil = 0;
            return false;
        }
        if (!home) Say(g, GeneralNote.Recovering, ready, strikers.Count, (int)g.Approach, tx, tz, -1, g.TownOwner);
        return true;
    }

    /// <summary>
    /// Where the armies fall back to after a failed attack on the town at (tx, tz): <see cref="WeakStageBack"/> short of it
    /// toward our town nearest it (never past that town), clear of the dangers the player knows of.
    /// </summary>
    private (int X, int Z) Fallback(General g, List<Building> halls, int tx, int tz)
    {
        var approach = g.Approach;
        g.Approach = WarApproach.Direct;
        var spot = Stage(g, halls, tx, tz, WeakStageBack);
        g.Approach = approach;
        return spot;
    }

    /// <summary>
    /// (x, z), or failing that the nearest spot toward (hx, hz), a few columns at a time, clear of the dangers (<see cref="Perils"/>)
    /// but the one round the town at (tx, tz) itself, which a gathering place is already out of.
    /// </summary>
    private (int X, int Z) Clear(List<Peril> perils, int x, int z, int hx, int hz)
    {
        long dx = hx - x, dz = hz - z;
        long len = IntMath.ISqrt(dx * dx + dz * dz);
        for (long d = 0; d <= len; d += 8)
        {
            int cx = (int)(x + (len == 0 ? 0 : dx * d / len)), cz = (int)(z + (len == 0 ? 0 : dz * d / len));
            if (!InPeril(perils, cx, cz)) return (cx, cz);
        }
        return (x, z);
    }

    /// <summary>
    /// Where the armies gather for the town at (tx, tz): <paramref name="back"/> columns short of it (<see cref="StageBack"/>,
    /// or <see cref="WeakStageBack"/> while weak), toward our town nearest it; for an attack from another side, a quarter turn round the town (one way, then the other, try by try).
    /// </summary>
    private (int X, int Z) Stage(General g, List<Building> halls, int tx, int tz, int back = StageBack)
    {
        long dx = 0, dz = back;
        if (halls.Count > 0)
        {
            Building best = halls[0];
            foreach (var h in halls)
                if (h.CentreDistance2(tx, tz) < best.CentreDistance2(tx, tz)) best = h;
            var (hx, hz) = Centre(best);
            (dx, dz) = (hx - tx, hz - tz);
        }
        long hdx = dx, hdz = dz;
        long len = Math.Max(1, IntMath.ISqrt(dx * dx + dz * dz));
        // Never past our own town: a town nearer than that gathers by its hall.
        if (halls.Count > 0) back = (int)Math.Min(back, Math.Max(StageBack, len - TownRadius));
        // The dangers the player knows of, but the town's own (the gathering place is already out of its reach).
        var perils = Perils(g.Owner);
        perils.RemoveAll(p => !Far(p.X, p.Z, tx, tz, TownRadius));
        (int X, int Z) Spot(long sx, long sz)
        {
            int x = (int)(tx + sx * back / len), z = (int)(tz + sz * back / len);
            return (Math.Clamp(x, 1, _sim.World.SizeX - 2), Math.Clamp(z, 1, _sim.World.SizeZ - 2));
        }
        if (g.Approach == WarApproach.OtherSide)
        {
            // A quarter turn round the town, one way then the other try by try; the other way when this one is in danger.
            var (ax, az) = g.Tries % 4 == 1 ? (-dz, dx) : (dz, -dx);
            var spot = Spot(ax, az);
            if (InPeril(perils, spot.X, spot.Z) && Spot(-ax, -az) is var other && !InPeril(perils, other.X, other.Z)) spot = other;
            if (!InPeril(perils, spot.X, spot.Z)) return spot;
            // Both sides in danger: the near side after all.
        }
        var near = Spot(hdx, hdz);
        // Out of danger on the way home: toward our town (its hall is (tx, tz) + (hdx, hdz)).
        return halls.Count > 0 ? Clear(perils, near.X, near.Z, (int)(tx + hdx), (int)(tz + hdz)) : near;
    }

    // --- Words -------------------------------------------------------------------------------------

    /// <summary>Ours in percent of theirs (capped), or 0 when nothing of theirs is known.</summary>
    private static int Percent(long ours, long theirs) => theirs <= 0 ? 0 : (int)Math.Min(999, ours * 100 / theirs);

    private void Say(General g, GeneralNote note, int army, int count, int percent, int x, int z, int def = -1, int owner = -1)
    {
        bool news = note != g.Note || army != g.NoteArmy && note is GeneralNote.Reinforcing or GeneralNote.RaidBeaten or GeneralNote.TookCharge;
        g.Note = note;
        (g.NoteArmy, g.NoteCount, g.NotePercent, g.NoteX, g.NoteZ, g.NoteDef, g.NoteOwner) = (army, count, percent, x, z, def, owner);
        if (!news || note is not (GeneralNote.Reinforcing or GeneralNote.Concentrating or GeneralNote.StrikingBack or GeneralNote.Attacking
                or GeneralNote.PullingBack or GeneralNote.RaidBeaten or GeneralNote.TownTaken or GeneralNote.NoTown or GeneralNote.TookCharge)) return;
        int cx = Math.Clamp(x, 0, _sim.World.SizeX - 1), cz = Math.Clamp(z, 0, _sim.World.SizeZ - 1);
        _sim.Events.GeneralNews(g.Owner, cx, _sim.World.SurfaceHeight(cx, cz), cz, note, army, note == GeneralNote.PullingBack ? percent : count);
    }

    /// <summary>The way after "our town": " to the east", or nothing for "by our town" (not "our town by our town").</summary>
    private static string Ours(string way) => way == "by our town" ? "" : " " + way;

    /// <summary>"to the north-east" of our town nearest (x, z), "by our town" close to it, or "at x,z" with no town.</summary>
    public string Way(int player, int x, int z)
    {
        Building? best = null;
        foreach (var h in Halls(player))
            if (best == null || h.CentreDistance2(x, z) < best.CentreDistance2(x, z)) best = h;
        if (best == null) return $"at {x},{z}";
        var (hx, hz) = Centre(best);
        int dx = x - hx, dz = z - hz;
        if (Dist2(0, 0, dx, dz) <= 16 * 16) return "by our town";
        int ax = Math.Abs(dx), az = Math.Abs(dz);
        string ns = dz < 0 ? "north" : "south", ew = dx > 0 ? "east" : "west";
        string way = ax * 5 < az * 2 ? ns : az * 5 < ax * 2 ? ew : ns + "-" + ew;
        return "to the " + way;
    }

    /// <summary>Ours against theirs in words: "twice their strength", "about even with them".</summary>
    public static string OddsText(int percent) => percent switch
    {
        <= 0 => "with no defenders seen",
        >= 300 => "three times their strength",
        >= 200 => "twice their strength",
        >= 140 => "well ahead of them",
        >= 90 => "about even with them",
        >= 60 => "behind them",
        _ => "far behind them",
    };

    private string Whose(int owner) =>
        owner >= 0 && owner < Simulation.WildPlayer ? $"the {_sim.Economy.Player(owner).Faction.Name}' town" : "the town";

    private static string Many(int n, string one) => n == 1 ? $"1 {one}" : one.EndsWith('y') ? $"{n} {one[..^1]}ies" : $"{n} {one}s";

    /// <summary>What the general is doing and why, in plain words.</summary>
    public string Says(General g) => Says(g, g.Note);

    /// <summary>The general's words for <paramref name="note"/>, with the rest of what it last noted.</summary>
    public string Says(General g, GeneralNote note)
    {
        string way = Way(g.Owner, g.NoteX, g.NoteZ);
        string town = $"{Whose(g.NoteOwner)} {way}";
        switch (note)
        {
            case GeneralNote.NoArmies:
                return "No armies under my command yet. Select an army and press Under the general.";
            case GeneralNote.Guarding:
                return g.NoteCount == 0
                    ? "Defending our lands, but we have no town to post the armies at."
                    : $"Defending our lands: {Many(g.NoteCount, "army")} posted over {Many(g.NotePercent, "town")}, ready to meet any raid.";
            case GeneralNote.Reinforcing:
                return $"Our town{Ours(way)} is outweighed by the enemy in it: sending army {g.NoteArmy}" +
                       (g.NoteCount > 1 ? $" and {g.NoteCount - 1} more" : "") + " to help.";
            case GeneralNote.Concentrating:
                return $"The enemy at our town{Ours(way)} is too strong to meet in the field: every army is going there to fight it together, under the towers.";
            case GeneralNote.StrikingBack:
                return $"An enemy force is in our lands {way}. We are stronger, so army {g.NoteArmy}" +
                       (g.NoteCount > 1 ? $" and {g.NoteCount - 1} more are" : " is") + " going to drive it off.";
            case GeneralNote.Raiding:
            {
                string what = g.NoteDef >= 0 && g.NoteDef < _sim.Content.Buildings.Count ? _sim.Content.Buildings[g.NoteDef].Name.ToLowerInvariant() : "outpost";
                return $"Wearing them down: army {g.NoteArmy} is raiding a {what} of theirs {way}, far from their town halls" +
                       (g.NoteCount > 1 ? $", with {g.NoteCount - 1} more raid{(g.NoteCount > 2 ? "s" : "")} under way" : "") +
                       (g.NotePercent > 0 ? $". Army {g.NotePercent} guards home." : ".");
            }
            case GeneralNote.RaidBeaten:
                return $"Army {g.NoteArmy}'s raid {way} met a defence too strong for it: it is falling back, and we will raid somewhere weaker.";
            case GeneralNote.NoTargets:
                return "Wearing them down, but we have seen no outlying building of theirs we can beat. Holding the border until we find one.";
            case GeneralNote.Gathering:
                return $"Gathering for the attack on {town}: {g.NoteArmy} of {Many(g.NoteCount, "army")} in place, {OddsText(g.NotePercent)}.";
            case GeneralNote.BuildingUp:
                return $"Not attacking {town} yet: we have {g.NotePercent}% of the strength it takes. Waiting for reinforcements.";
            case GeneralNote.WearingDown:
                return $"The last attack failed, so we wear {town} down first, raiding round it until we are twice its strength " +
                       $"({g.NotePercent}% of the way there).";
            case GeneralNote.Attacking:
                return $"Attacking {town} with {Many(g.NoteCount, "army")} together, {OddsText(g.NotePercent)}.";
            case GeneralNote.PullingBack:
                return $"The attack on {town} is failing: pulling back to regroup. Next we " +
                       ((WarApproach)g.NotePercent == WarApproach.WearDownFirst ? "wear it down first and come back stronger." : "attack it from another side.");
            case GeneralNote.Recovering:
                return $"The attack on {town} failed: we fell back out of its reach to recover ({g.NoteArmy} of {Many(g.NoteCount, "army")} back and ready). Next we " +
                       ((WarApproach)g.NotePercent == WarApproach.WearDownFirst ? "wear it down first and come back stronger." : "attack it from another side.");
            case GeneralNote.TownTaken:
                return $"We took {town}. Now defending our lands.";
            case GeneralNote.NoTown:
                return "There is no enemy town where you pointed. Defending our lands meanwhile.";
            case GeneralNote.TookCharge:
                return $"You took charge of army {g.NoteArmy}: it is out of my command until you put it back.";
            default:
                return "Looking over the war.";
        }
    }

    /// <summary>The alert for the general's news (see <see cref="GameEventKind.GeneralNews"/>).</summary>
    public string NewsText(GameEvent e)
    {
        string way = Way(e.Player, e.X, e.Z);
        return (GeneralNote)e.Def switch
        {
            GeneralNote.Reinforcing => $"General: sending army {e.Subject} to our town{Ours(way)}, which is outweighed",
            GeneralNote.Concentrating => $"General: the enemy at our town{Ours(way)} is too strong; every army is going there",
            GeneralNote.StrikingBack => $"General: army {e.Subject} is driving off an enemy force in our lands {way}",
            GeneralNote.Attacking => $"General: attacking the town {way} with {Many(e.Detail, "army")} together",
            GeneralNote.PullingBack => $"General: the attack on the town {way} is failing; pulling back to try " +
                                       ((WarApproach)e.Detail == WarApproach.WearDownFirst ? "wearing it down first" : "another side"),
            GeneralNote.RaidBeaten => $"General: army {e.Subject}'s raid {way} was beaten off; raiding somewhere weaker",
            GeneralNote.TownTaken => $"General: we took the town {way}",
            GeneralNote.NoTown => "General: there is no enemy town where you pointed",
            GeneralNote.TookCharge => $"General: you took charge of army {e.Subject}",
            _ => "General: new orders",
        };
    }

    private void MixGenerals(Action<long> mix)
    {
        mix(_generals.Count);
        foreach (var g in _generals)
        {
            mix(g.Owner); mix((int)g.Strategy); mix(g.X); mix(g.Z); mix(g.TownOwner); mix((int)g.Approach); mix(g.Tries); mix(g.Defence);
            mix(g.StageX); mix(g.StageZ); mix(g.Striking ? 1 : 0); mix(g.StrikeTick); mix(g.StrikeOurs); mix(g.GatherFrom); mix(g.HostId); mix(g.RecoverUntil); mix(g.RecoverFrom); mix(g.FallX); mix(g.FallZ);
            mix((int)g.Note); mix(g.NoteArmy); mix(g.NoteCount); mix(g.NotePercent); mix(g.NoteX); mix(g.NoteZ); mix(g.NoteDef); mix(g.NoteOwner);
            mix(g.Fresh ? 1 : 0);
            mix(g.Avoid.Count);
            foreach (var (b, until) in g.Avoid) { mix(b); mix(until); }
        }
        foreach (var a in _armies)
            if (a.UnderGeneral || a.Task != GeneralTask.None) { mix(a.Id); mix((int)a.Task); mix(a.TaskTarget); }
    }
}
