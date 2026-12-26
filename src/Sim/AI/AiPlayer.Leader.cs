using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Leaders (see "Leaders" under "Winning and computer players" in docs/rules.md): from Easy up a computer player can have a
// named leader (data/leaders.json) whose temperament changes how it plays, and who speaks to its rivals through their
// alerts. The temperament moves the computer player's own thresholds (when a wave sets out, how big, how much guard stays
// home, when forays start, whether it walls its town, when it goes for its great work) and picks its armies' battle plans;
// it gives it nothing a player does not have, and each knob is a nudge either way, so that a level plays about as strong
// whatever its leader (checked with matches between computer players: see the PR for issue-free numbers). The thinking it
// adds is a few sums once a second. Classic never has a leader. A computer player made with no leader plays as before.
public sealed partial class AiPlayer
{
    /// <summary>Pass as the leader to have one picked by chance (see <see cref="PickLeader"/>).</summary>
    public const string AnyLeader = "random";

    /// <summary>Its leader says nothing within this long (ticks) of its last line, but for a greeting.</summary>
    public const int LineGapTicks = 30 * Tps;
    /// <summary>
    /// How long a schemer holds back a wave its level would send, waiting for an opening, before it gives up waiting and
    /// goes as a steady leader would (an enemy who never leaves home gives it none).
    /// </summary>
    public const int PatienceTicks = 3 * 60 * Tps;

    /// <summary>It greets its rivals this long (ticks) into the match.</summary>
    public const int GreetTicks = 20 * Tps;

    /// <summary>Ticks between lines about its town being attacked, and about foray parties.</summary>
    public const int DefendLineTicks = 3 * 60 * Tps, RaidLineTicks = 2 * 60 * Tps;

    /// <summary>
    /// A schemer's opening: the enemy soldiers it saw in the last <see cref="OpeningTicks"/> more than
    /// <see cref="OpeningReach"/> columns from the town it means to hit weigh at least <see cref="OpeningAwayPercent"/> of all
    /// it knows of that enemy's, and those it knows of within that reach at most <see cref="OpeningHomePercent"/>.
    /// </summary>
    public const int OpeningReach = 48, OpeningTicks = 60 * Tps, OpeningAwayPercent = 50, OpeningHomePercent = 30;

    private readonly string? _leaderWanted;
    private bool _leaderSet;
    private readonly long[] _lineAt = new long[Enum.GetValues<LeaderMoment>().Length];
    private readonly int[] _lines = new int[Enum.GetValues<LeaderMoment>().Length];
    private long _lastLine = long.MinValue / 2;
    private long _heldSince = -1; // a schemer: since when it has held back a wave its level would send (-1: not)
    private bool _greeted;
    private long _eventSeq;

    /// <summary>Its leader (from Easy up, once it has started), or null.</summary>
    public LeaderDef? Leader { get; private set; }

    /// <summary>Its leader's id, as a saved game keeps it: the one picked, or the one asked for before it has started.</summary>
    public string? LeaderId => Leader?.Id ?? _leaderWanted;

    /// <summary>How its leader plays (<see cref="Temperament.Steady"/> with none).</summary>
    public Temperament Temperament => Leader?.Temperament ?? Temperament.Steady;

    /// <summary>Lines its leader has said so far.</summary>
    public int LinesSaid { get; private set; }

    /// <summary>
    /// The leader a computer player <paramref name="player"/> gets by chance in a match with this seed: a different one
    /// for each player while there are enough, and with the data listing temperaments in turn, neighbouring players of
    /// different temperaments. It draws on no random numbers of the match. Null if the data has no leaders.
    /// </summary>
    public static LeaderDef? PickLeader(ContentDb content, ulong seed, int player)
    {
        int n = content.Leaders.Count;
        if (n == 0) return null;
        ulong mix = (seed ^ 0x5EADE12UL) * 0x9E3779B97F4A7C15UL;
        int start = (int)((mix >> 33) % (ulong)n);
        return content.Leaders[(start + player) % n];
    }

    /// <summary>Takes up its leader as it starts, and tells the match who it is.</summary>
    private void StartLeader(Simulation sim, Action<Command> issue)
    {
        if (_leaderSet) return;
        _leaderSet = true;
        issue(new ComputerCommand(Player)); // a computer player: see LeaderSystem.IsComputer
        if (!Smart || _leaderWanted == null) return;
        Leader = _leaderWanted == AnyLeader ? PickLeader(sim.Content, _seed, Player) : sim.Content.Leader(_leaderWanted);
        if (Leader == null) return;
        _eventSeq = sim.Events.NextSeq - 1;
        issue(new LeaderCommand(Player, Leader.Index));
        Note(sim, $"is led by {Leader.FullName}, a {Leader.Temperament.ToString().ToLowerInvariant()}");
    }

    /// <summary>Once a second: its greeting, and what it says about town halls won and lost.</summary>
    private void LeaderStep(Simulation sim, Action<Command> issue)
    {
        if (Leader == null) return;
        if (!_greeted && sim.Tick >= GreetTicks)
        {
            _greeted = true;
            Say(sim, LeaderMoment.Greeting, issue);
        }
        foreach (var e in sim.Events.After(_eventSeq, Player))
        {
            _eventSeq = e.Seq;
            if (e.Kind is GameEventKind.EnemyTownHallDestroyed or GameEventKind.EnemyTownHallTaken) Say(sim, LeaderMoment.Triumph, issue);
            else if (e.Kind is GameEventKind.TownHallDestroyed or GameEventKind.TownHallCaptured) Say(sim, LeaderMoment.Losing, issue);
            else if (e.Kind == GameEventKind.ArmyLearned) Say(sim, LeaderMoment.Learned, issue); // ArmySystem.Lessons.cs
        }
    }

    /// <summary>The least time (ticks) between two of its leader's lines on what it learned.</summary>
    public const int LearnedLineTicks = 2 * 60 * Tps;

    /// <summary>Its leader says its next line for <paramref name="when"/>, unless it has spoken too lately.</summary>
    private void Say(Simulation sim, LeaderMoment when, Action<Command> issue)
    {
        if (Leader == null) return;
        int m = (int)when;
        long gap = when switch
        {
            LeaderMoment.Defend => DefendLineTicks,
            LeaderMoment.Raid => RaidLineTicks,
            LeaderMoment.Learned => LearnedLineTicks,
            _ => 0,
        };
        if (_lines[m] > 0 && sim.Tick - _lineAt[m] < gap) return;
        if (when is not (LeaderMoment.Greeting or LeaderMoment.Push) && sim.Tick - _lastLine < LineGapTicks) return; // a final push is always said
        var lines = Leader.LinesAt(when);
        if (lines.Count == 0) return;
        int line = lines[(_lines[m] + Player) % lines.Count];
        _lines[m]++;
        _lineAt[m] = _lastLine = sim.Tick;
        LinesSaid++;
        issue(new LeaderSaysCommand(Player, line));
    }

    // --- The temperament's knobs ------------------------------------------------------------------------------------

    /// <summary>Easy and Normal: no wave sets out before this tick.</summary>
    private int FirstWaveAt => Temperament switch
    {
        Temperament.Raider => 4 * 60 * Tps,
        Temperament.Builder => 11 * 30 * Tps,
        _ => SmartFirstWaveTicks,
    };

    /// <summary>
    /// A schemer out of patience: true once it has held back for <see cref="PatienceTicks"/> a wave its level would send
    /// (<paramref name="wouldGo"/>) for want of an opening; it then goes as a steady leader would until a wave sets out.
    /// </summary>
    public bool OutOfPatience(Simulation sim, bool opening, bool wouldGo)
    {
        if (Temperament != Temperament.Schemer || opening || !wouldGo) return false;
        if (_heldSince < 0) _heldSince = sim.Tick;
        return sim.Tick - _heldSince >= PatienceTicks;
    }

    /// <summary>A wave has set out: a schemer's patience starts again.</summary>
    public void WaveSent() => _heldSince = -1;

    /// <summary>Easy and Normal: soldiers more (or fewer) a wave needs than its level asks.</summary>
    private int WaveShift(bool opening, bool tired = false) => tired ? 0 : Temperament switch
    {
        Temperament.Raider => -4,
        Temperament.Builder => 0,
        Temperament.Schemer => opening ? -4 : 4,
        _ => 0,
    };

    /// <summary>
    /// Hard: the share (percent) of the enemy army it reckons with that a wave must be worth to set out (see
    /// <see cref="HardEdgePercent"/>).
    /// </summary>
    private int EdgePercent(bool opening, bool tired = false) => tired ? HardEdgePercent : Temperament switch
    {
        Temperament.Raider => 135,
        Temperament.Builder => HardEdgePercent,
        Temperament.Schemer => opening ? 120 : 175,
        _ => HardEdgePercent,
    };

    /// <summary>Hard: the fewest soldiers it sends as a wave (see <see cref="HardWave"/>).</summary>
    private int LeastHardWave => Temperament == Temperament.Raider ? HardWave - 2 : HardWave;

    /// <summary>Percent more (or less) of the soldiers at home a wave leaves behind.</summary>
    private int GuardShift => Temperament switch
    {
        Temperament.Builder => 5,
        Temperament.Raider => -5,
        _ => 0,
    };

    /// <summary>Hard: the first foray party sets out no earlier than this, and the next this long after the last.</summary>
    private (int First, int Again) ForayTiming => Temperament switch
    {
        Temperament.Raider => (6 * 60 * Tps, 60 * Tps),
        Temperament.Builder => (12 * 60 * Tps, ForayAgainTicks),
        _ => (ForayTicks, ForayAgainTicks),
    };

    /// <summary>True if it walls its town: for a faction it plays balanced, and for a builder whatever its faction.</summary>
    private bool WallsTown(Simulation sim) => Style(sim) == AiStyle.Balanced || Temperament == Temperament.Builder;

    /// <summary>Ticks into the match before it goes for a great work of its own (Normal and Hard; a builder sooner).</summary>
    private int AscendAt => Hard ? HardAscendTicks : AscendTicks;

    /// <summary>
    /// A schemer's opening at the enemy town at (x, z) of <paramref name="owner"/> (-1: any rival): most of their army was
    /// seen lately away from it, and little of it is known near it (see <see cref="OpeningReach"/>). Never for the other
    /// temperaments.
    /// </summary>
    private bool Opening(Simulation sim, int x, int z, int owner)
    {
        if (Temperament != Temperament.Schemer) return false;
        long all = 0, away = 0, near = 0, r2 = (long)OpeningReach * OpeningReach;
        foreach (var s in _spotted.Values)
        {
            if (!Rival(s.Owner) || owner >= 0 && s.Owner != owner) continue;
            all += s.Power;
            bool close = Dist2(s.X, s.Z, x, z) <= r2;
            if (close) near += s.Power;
            else if (sim.Tick - s.Tick <= OpeningTicks) away += s.Power;
        }
        return all > 0 && away * 100 >= all * OpeningAwayPercent && near * 100 <= all * OpeningHomePercent;
    }

    // --- Battle plans -------------------------------------------------------------------------------------------------

    /// <summary>The share (percent) of its losses one kind of rival troops must have dealt for its plans to meet that kind by habit.</summary>
    public const int BaneRulePercent = 35;

    /// <summary>
    /// The battle plan an army of its joint attack worth <paramref name="mine"/> gets, by its leader and the enemy it has
    /// seen: the temperament's ready-made plan (a raider's Aggressive, a builder's Hold the line, a schemer's Cautious with a
    /// chase when their line breaks, none for steady), with rules in front for what the enemy fields most of (a rush at an
    /// army of archers, a spear wall against riders, spreading out from mages and catapults), and a way to fall back when it
    /// is losing if the plan has none and the enemy outweighs it. With nothing to add a steady leader's army gets no plan, its
    /// own judgment.
    /// </summary>
    public (BattlePlan Plan, BattleRule[] Rules) PlanFor(Simulation sim, long mine)
    {
        long all = 0, ranged = 0, riders = 0, area = 0;
        foreach (var s in _spotted.Values)
        {
            if (!Rival(s.Owner)) continue;
            all += s.Power;
            if (s.Role == UnitRole.Ranged) ranged += s.Power;
            else if (s.Role == UnitRole.Cavalry) riders += s.Power;
            else if (s.Role is UnitRole.Caster or UnitRole.Siege) area += s.Power;
        }
        return PlanFor(Temperament, mine, all, ranged, riders, area, sim.Armies.Banes(Player));
    }

    /// <summary>
    /// The battle plan for a leader of <paramref name="temperament"/>'s army worth <paramref name="mine"/>, against an enemy it
    /// knows to be worth <paramref name="all"/>, of which <paramref name="ranged"/> archers, <paramref name="riders"/> riders and
    /// <paramref name="area"/> mages and catapults (see <see cref="PlanFor(Simulation, long)"/>). <paramref name="banes"/>, if
    /// given, is what it remembers its soldiers falling to, by the killer's role (<see cref="ArmySystem.Banes"/>): a kind
    /// that did at least <see cref="BaneRulePercent"/> of its killing (of <see cref="ArmySystem.BaneMin"/> or more) gets its
    /// rule even when none of it is in sight now, so a trick the rival keeps playing is met before it starts.
    /// </summary>
    public static (BattlePlan Plan, BattleRule[] Rules) PlanFor(Temperament temperament, long mine, long all, long ranged, long riders, long area,
        int[]? banes = null)
    {
        var basePlan = temperament switch
        {
            Temperament.Raider => BattlePlan.Aggressive,
            Temperament.Builder => BattlePlan.HoldTheLine,
            Temperament.Schemer => BattlePlan.Cautious,
            _ => BattlePlan.None,
        };
        var rules = new List<BattleRule>();
        if (all > 0)
        {
            if (ranged * 100 >= all * 50) rules.Add(new BattleRule(BattleWhen.ArchersShoot, BattleDo.Rush));
            if (riders * 100 >= all * 30) rules.Add(new BattleRule(BattleWhen.RidersCharge, BattleDo.SpearWall));
            if (area * 100 >= all * 20) rules.Add(new BattleRule(BattleWhen.AreaAttack, BattleDo.Spread));
        }
        if (banes != null)
        {
            // What it has learned (ArmySystem.Lessons.cs): the kinds that keep killing its soldiers.
            int lost = 0;
            foreach (int n in banes) lost += n;
            bool Bane(params UnitRole[] roles)
            {
                int n = 0;
                foreach (var r in roles) n += banes[(int)r];
                return n >= ArmySystem.BaneMin && n * 100 >= lost * BaneRulePercent;
            }
            if (Bane(UnitRole.Ranged)) rules.Add(new BattleRule(BattleWhen.ArchersShoot, BattleDo.Rush));
            if (Bane(UnitRole.Cavalry)) rules.Add(new BattleRule(BattleWhen.RidersCharge, BattleDo.SpearWall));
            if (Bane(UnitRole.Caster, UnitRole.Siege)) rules.Add(new BattleRule(BattleWhen.AreaAttack, BattleDo.Spread));
        }
        var preset = ArmySystem.Preset(basePlan);
        if (rules.Count == 0 && basePlan == BattlePlan.None) return (BattlePlan.None, Array.Empty<BattleRule>());
        foreach (var r in preset) rules.Add(r);
        if (temperament == Temperament.Schemer) rules.Add(new BattleRule(BattleWhen.EnemyBreaks, BattleDo.Chase));
        // One rule for each "when": the first given wins.
        var kept = new List<BattleRule>();
        foreach (var r in rules)
            if (!kept.Exists(k => k.When == r.When)) kept.Add(r);
        bool fallsBack = kept.Exists(k => k.Do is BattleDo.FallBackTower or BattleDo.FallBackTown or BattleDo.Regroup);
        if (!fallsBack && all > mine) kept.Add(new BattleRule(BattleWhen.Losing, BattleDo.Regroup));
        while (kept.Count > ArmySystem.MaxRules)
        {
            int drop = kept.FindLastIndex(k => k.Do is not (BattleDo.FallBackTower or BattleDo.FallBackTown or BattleDo.Regroup));
            kept.RemoveAt(drop >= 0 ? drop : kept.Count - 1);
        }
        bool same = kept.Count == preset.Count;
        for (int i = 0; same && i < kept.Count; i++) same = kept[i] == preset[i];
        return (same ? basePlan : BattlePlan.Custom, kept.ToArray());
    }
}
