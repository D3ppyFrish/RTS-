using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Leaders for the computer players: named, with a temperament that changes how they play, and lines for their rivals.</summary>
public class AiLeaderTests
{
    private const int Ground = 3;
    private const int Tps = Simulation.TicksPerSecond;

    private static bool Play(Simulation sim, IReadOnlyList<AiPlayer> players, Func<bool> done, int maxTicks, List<Command>? log = null)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return true;
            foreach (var ai in players)
                ai.Think(sim, c =>
                {
                    log?.Add(c);
                    sim.Schedule(sim.Tick, c);
                });
            sim.Step();
        }
        return done();
    }

    /// <summary>Two towns far apart on a flat world.</summary>
    private static Simulation TwoTowns()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(192, 16, 192, Ground));
        sim.Map.Starts.Add(new StartArea(0, 20, Ground + 1, 96));
        sim.Map.Starts.Add(new StartArea(1, 170, Ground + 1, 96));
        sim.PlaceStartingBuildings();
        return sim;
    }

    [Fact]
    public void TheLeadersLoadWithEveryTemperamentAndALineForEveryMoment()
    {
        var db = ContentDb.Default;
        Assert.True(db.Leaders.Count >= 4);
        foreach (var t in Enum.GetValues<Temperament>()) Assert.Contains(db.Leaders, l => l.Temperament == t);
        foreach (var l in db.Leaders)
        {
            Assert.False(string.IsNullOrEmpty(l.Name));
            foreach (var m in Enum.GetValues<LeaderMoment>()) Assert.NotEmpty(l.LinesAt(m));
            Assert.Same(l, db.Leader(l.Id));
        }
        Assert.Equal(db.Leaders.Count, db.Leaders.Select(l => l.Id).Distinct().Count());
    }

    [Fact]
    public void ALeaderWithoutALineForAMomentIsRefused()
    {
        var files = new Dictionary<string, string>();
        foreach (var f in ContentLoader.Files) files[f] = ContentLoader.EmbeddedText(f)!;
        files["leaders.json"] = """[ { "id": "mute", "name": "Mute", "temperament": "steady", "lines": { "greeting": [ "Hello." ] } } ]""";
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.Contains("leaders.json") && m.Contains("\"attack\""));
        files["leaders.json"] = """[ { "id": "odd", "name": "Odd", "temperament": "sulky", "lines": { } } ]""";
        Assert.Throws<ContentException>(() => ContentLoader.Load(files));
    }

    [Fact]
    public void LeadersPickedByChanceDifferForEachPlayerAndNeighboursDifferInTemperament()
    {
        var db = ContentDb.Default;
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var picked = Enumerable.Range(0, Math.Min(db.Leaders.Count, Simulation.WildPlayer)).Select(p => AiPlayer.PickLeader(db, seed, p)!).ToList();
            Assert.Equal(picked.Count, picked.Distinct().Count());
            Assert.NotEqual(picked[0].Temperament, picked[1].Temperament);
            Assert.Same(picked[0], AiPlayer.PickLeader(db, seed, 0)); // the same every time
        }
    }

    [Fact]
    public void HardKeepsItsArmyAboveTheEdgeItsWavesNeed()
    {
        // #599: Hard keeps its army worth more than a wave of it must be to set out, whatever its leader's temper,
        // so a Hard player that never sees the enemy still gets a wave out of the army it keeps.
        foreach (var leader in ContentDb.Default.Leaders.Select(l => l.Id).Append(null))
        {
            var sim = TwoTowns();
            var ai = new AiPlayer(1, 7, AiLevel.Hard, leader);
            Play(sim, new[] { ai }, () => false, 2, new List<Command>());
            Assert.True(ai.ArmyKeepUpPercent >= ai.WaveEdgePercent + AiPlayer.HardKeepUpOverEdge, $"{leader ?? "no leader"} keeps its army at {ai.ArmyKeepUpPercent}% for waves of {ai.WaveEdgePercent}%");
            Assert.True(ai.ArmyKeepUpPercent >= AiPlayer.HardKeepUpPercent);
        }
    }

    [Fact]
    public void AComputerPlayerNamesItsLeaderAndGreetsItsRivals()
    {
        var sim = TwoTowns();
        var ai = new AiPlayer(1, 7, AiLevel.Normal, "vessa");
        var log = new List<Command>();
        Play(sim, new[] { ai }, () => false, 2, log);
        Assert.Equal("vessa", ai.Leader?.Id);
        Assert.Equal(Temperament.Raider, ai.Temperament);
        Assert.Same(ai.Leader, sim.Leaders.Of(1));
        Assert.Null(sim.Leaders.Of(0));

        // The greeting reaches player 0 as an alert, and not player 1.
        long seq = sim.Events.NextSeq - 1;
        Assert.True(Play(sim, new[] { ai }, () => sim.Events.After(seq, 0).Any(e => e.Kind == GameEventKind.LeaderSays), AiPlayer.GreetTicks + Tps, log));
        var said = sim.Events.After(seq, 0).First(e => e.Kind == GameEventKind.LeaderSays);
        Assert.Equal(1, said.Subject);
        Assert.Equal(ai.Leader!.Index, said.Def);
        Assert.Equal(LeaderMoment.Greeting, ai.Leader.Lines[said.Detail].When);
        Assert.DoesNotContain(sim.Events.After(seq, 1), e => e.Kind == GameEventKind.LeaderSays);
        Assert.Equal(1, ai.LinesSaid);
    }

    [Fact]
    public void WithoutALeaderOrAtClassicItPlaysAsBeforeAndSaysNothing()
    {
        var sim = TwoTowns();
        var none = new AiPlayer(0, 7, AiLevel.Hard);
        var classic = new AiPlayer(1, 7, AiLevel.Classic, AiPlayer.AnyLeader);
        var log = new List<Command>();
        Play(sim, new[] { none, classic }, () => false, AiPlayer.GreetTicks + 2 * Tps, log);
        Assert.Null(none.Leader);
        Assert.Null(classic.Leader);
        Assert.Equal(Temperament.Steady, none.Temperament);
        Assert.DoesNotContain(log, c => c is LeaderCommand or LeaderSaysCommand);
    }

    [Fact]
    public void LeaderLinesAreRateLimitedAndOnlyALeaderSpeaks()
    {
        var sim = TwoTowns();
        sim.Schedule(0, new LeaderSaysCommand(1, 0)); // no leader yet: nothing
        sim.Schedule(0, new LeaderCommand(1, 0));
        sim.Step();
        sim.Schedule(1, new LeaderSaysCommand(1, 0));
        sim.Schedule(1, new LeaderSaysCommand(1, 1)); // too soon after the first
        sim.Schedule(1, new LeaderSaysCommand(1, 999)); // no such line
        sim.Step();
        Assert.Single(sim.Events.After(0, 0), e => e.Kind == GameEventKind.LeaderSays);
        for (int t = 0; t < LeaderSystem.SayTicks; t++) sim.Step();
        sim.Schedule(sim.Tick, new LeaderSaysCommand(1, 1));
        sim.Step();
        Assert.Equal(2, sim.Events.After(0, 0).Count(e => e.Kind == GameEventKind.LeaderSays));
        sim.Schedule(sim.Tick, new LeaderCommand(1, -1)); // and none again
        sim.Step();
        Assert.Null(sim.Leaders.Of(1));
    }

    [Fact]
    public void LeaderCommandsAndASavedGamesLeadersReadBackTheSame()
    {
        var log = CommandLog.UsualStart(42, 128, 64, 128);
        log.Add(0, new LeaderCommand(1, 2));
        log.Add(400, new LeaderSaysCommand(1, 5));
        log.Computers.Add((1, AiLevel.Hard, "maudrin"));
        var read = CommandLog.Parse(log.ToString());
        Assert.Equal(log.Commands.Select(c => c.Command), read.Commands.Select(c => c.Command));
        Assert.Equal("maudrin", read.Computers[0].Leader);
    }

    [Fact]
    public void ASavedGameResumesWithTheSameLeaders()
    {
        var sim = TwoTowns();
        sim.Recording = CommandLog.UsualStart(42, 64, 16, 64); // only for saving: the resume below uses the scene below
        var ai = new AiPlayer(1, 7, AiLevel.Normal, AiPlayer.AnyLeader);
        Play(sim, new[] { ai }, () => false, 2);
        var saved = MatchResume.Save(sim, 0, new[] { ai });
        Assert.Equal(ai.Leader!.Id, saved.Computers.Single().Leader);
        var again = new AiPlayer(1, 7, AiLevel.Normal, saved.Computers.Single().Leader);
        Play(TwoTowns(), new[] { again }, () => false, 2);
        Assert.Same(ai.Leader, again.Leader);
    }

    [Fact]
    public void ASchemerFeintsSooner()
    {
        Assert.Equal((2, false), AiPlayer.JointPlan(AiLevel.Hard, 20));
        Assert.Equal((2, true), AiPlayer.JointPlan(AiLevel.Hard, 20, Temperament.Schemer));
        Assert.Equal((3, false), AiPlayer.JointPlan(AiLevel.Hard, 40, Temperament.Schemer));
        Assert.Equal((2, false), AiPlayer.JointPlan(AiLevel.Normal, 24));
        Assert.Equal((2, true), AiPlayer.JointPlan(AiLevel.Normal, 24, Temperament.Schemer));
        Assert.Equal((0, false), AiPlayer.JointPlan(AiLevel.Easy, 40, Temperament.Schemer));
    }

    [Fact]
    public void ASchemerWithNoOpeningGivesUpWaitingAfterAWhile()
    {
        var sim = TwoTowns();
        var schemer = new AiPlayer(1, 7, AiLevel.Normal, "selvarrow");
        var steady = new AiPlayer(0, 7, AiLevel.Normal, "bram");
        Play(sim, new[] { schemer, steady }, () => false, 2);
        Assert.Equal(Temperament.Schemer, schemer.Temperament);

        // Holding back a wave its level would send, it starts waiting; an opening or no wave to send is no wait.
        Assert.False(schemer.OutOfPatience(sim, opening: false, wouldGo: true));
        Assert.False(schemer.OutOfPatience(sim, opening: true, wouldGo: true));
        Assert.False(schemer.OutOfPatience(sim, opening: false, wouldGo: false));
        Play(sim, System.Array.Empty<AiPlayer>(), () => false, AiPlayer.PatienceTicks);
        Assert.True(schemer.OutOfPatience(sim, opening: false, wouldGo: true));
        Assert.False(steady.OutOfPatience(sim, opening: false, wouldGo: true));

        // A wave sent, it waits again.
        schemer.WaveSent();
        Assert.False(schemer.OutOfPatience(sim, opening: false, wouldGo: true));
    }

    [Fact]
    public void ArmiesGetABattlePlanByTheirLeaderAndTheEnemy()
    {
        // Nothing known of the enemy: the temperament's own plan, and a steady leader's army its own judgment.
        Assert.Equal(BattlePlan.None, AiPlayer.PlanFor(Temperament.Steady, 100, 0, 0, 0, 0).Plan);
        var raider = AiPlayer.PlanFor(Temperament.Raider, 100, 0, 0, 0, 0);
        Assert.Equal(BattlePlan.Aggressive, raider.Plan);
        Assert.Equal(ArmySystem.Preset(BattlePlan.Aggressive), raider.Rules);
        Assert.Equal(BattlePlan.HoldTheLine, AiPlayer.PlanFor(Temperament.Builder, 100, 0, 0, 0, 0).Plan);
        var schemer = AiPlayer.PlanFor(Temperament.Schemer, 100, 0, 0, 0, 0);
        Assert.Equal(BattlePlan.Custom, schemer.Plan);
        Assert.Contains(new BattleRule(BattleWhen.EnemyBreaks, BattleDo.Chase), schemer.Rules);
        Assert.Equal(new BattleRule(BattleWhen.Hurt, BattleDo.FallBackTown), schemer.Rules[0]);

        // An enemy of archers: a steady leader's army rushes them; a builder's holds the line but rushes archers first.
        var steady = AiPlayer.PlanFor(Temperament.Steady, 100, 100, 70, 0, 0);
        Assert.Equal(BattlePlan.Custom, steady.Plan);
        Assert.Equal(new[] { new BattleRule(BattleWhen.ArchersShoot, BattleDo.Rush) }, steady.Rules);
        var builder = AiPlayer.PlanFor(Temperament.Builder, 100, 100, 70, 0, 0);
        Assert.Equal(new BattleRule(BattleWhen.ArchersShoot, BattleDo.Rush), builder.Rules[0]);
        Assert.Contains(new BattleRule(BattleWhen.Outnumbered, BattleDo.Hold), builder.Rules);

        // Riders and mages, and an enemy stronger than the army: a raider's army braces, spreads and can fall back.
        var outweighed = AiPlayer.PlanFor(Temperament.Raider, 100, 300, 0, 120, 90);
        Assert.Equal(new BattleRule(BattleWhen.RidersCharge, BattleDo.SpearWall), outweighed.Rules[0]);
        Assert.Contains(new BattleRule(BattleWhen.AreaAttack, BattleDo.Spread), outweighed.Rules);
        Assert.Contains(new BattleRule(BattleWhen.Losing, BattleDo.Regroup), outweighed.Rules);
        Assert.InRange(outweighed.Rules.Length, 1, ArmySystem.MaxRules);
        Assert.Equal(outweighed.Rules.Length, outweighed.Rules.Select(r => r.When).Distinct().Count());
    }

    [Fact]
    public void ARaiderSendsItsFirstForaySooner()
    {
        // As AiForayTests: 24 spearmen against 30 at their door, and their storehouse far from them.
        Simulation Scene()
        {
            var sim = TwoTowns();
            for (int k = 0; k < 24; k++) sim.SpawnUnit(0, "spearman", 10 + k % 10, 106 + k / 10 * 2);
            var guards = new List<int>();
            for (int k = 0; k < 30; k++) guards.Add(sim.SpawnUnit(1, "spearman", 160 + k % 10, 108 + k / 10 * 2));
            sim.Schedule(0, new StanceCommand(1, guards.ToArray(), UnitStance.Hold));
            sim.Economy.PlaceFinished(1, sim.Content.Building("storehouse"), 110, 24);
            return sim;
        }
        var raiderSim = Scene();
        var raider = new AiPlayer(0, 1, AiLevel.Hard, "vessa");
        var log = new List<Command>();
        Assert.True(Play(raiderSim, new[] { raider }, () => raider.Forays > 0, 7 * 60 * Tps, log), "a raider's foray by 7 minutes");
        Assert.True(raiderSim.Tick < AiPlayer.ForayTicks);
        Assert.Contains(log, c => c is LeaderSaysCommand s && raider.Leader!.Lines[s.Line].When == LeaderMoment.Raid);

        var steadySim = Scene();
        var steady = new AiPlayer(0, 1, AiLevel.Hard, "bram");
        Play(steadySim, new[] { steady }, () => steady.Forays > 0, 7 * 60 * Tps);
        Assert.Equal(0, steady.Forays);
    }

    [Fact]
    public void ABuilderWallsItsTownWhateverItsFaction()
    {
        Simulation Orcs()
        {
            var sim = new Simulation(new RegionMap(1, TestWorlds.Flat(192, 16, 192, Ground)));
            sim.Map.Starts.Add(new StartArea(0, 60, Ground + 1, 96));
            sim.Map.Starts.Add(new StartArea(1, 132, Ground + 1, 96));
            sim.SetFaction(0, "orcs");
            sim.PlaceStartingBuildings();
            return sim;
        }
        var sim = Orcs();
        Assert.Equal(AiStyle.Waves, sim.Economy.Faction(0).AiStyle);
        var builder = new AiPlayer(0, 1, AiLevel.Hard, "maudrin");
        Play(sim, new[] { builder }, () => false, AiPlayer.EconomyTicks + 1);
        Assert.NotNull(builder.TownWall);

        var other = Orcs();
        var steady = new AiPlayer(0, 1, AiLevel.Hard, "bram");
        Play(other, new[] { steady }, () => false, AiPlayer.EconomyTicks + 1);
        Assert.Null(steady.TownWall);
    }

    [Fact]
    public void AMatchWithLeadersPlaysTheSameEveryTime()
    {
        var a = AiMatch.Play(3, 256, 64, 256, 2 * 60 * Tps, levels: new[] { AiLevel.Normal }, fog: true, leaders: new[] { "selvarrow", "korrak" });
        var b = AiMatch.Play(3, 256, 64, 256, 2 * 60 * Tps, levels: new[] { AiLevel.Normal }, fog: true, leaders: new[] { "selvarrow", "korrak" });
        Assert.Equal(a.Log.ToString(), b.Log.ToString());
        Assert.Contains(a.Log.Commands, c => c.Command is LeaderCommand { PlayerId: 0 });
        Assert.Contains(a.Log.Commands, c => c.Command is LeaderSaysCommand);
    }
}
