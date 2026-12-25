using System.Collections.Generic;
using System.IO;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Teams and allies: no fighting, shared sight, winning together, calls, answers and gifts (see <see cref="AllianceSystem"/>).</summary>
public class AllianceTests
{
    private const int Ground = 3;
    private const int Tps = Simulation.TicksPerSecond;

    /// <summary>A flat map with a town hall at each start, the players on the teams given.</summary>
    private static Simulation Teams(int size, int[] teams, params (int X, int Z)[] starts)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        for (int p = 0; p < teams.Length; p++) sim.Allies.SetTeam(p, teams[p]);
        for (int p = 0; p < starts.Length; p++) sim.Map.Starts.Add(new StartArea(p, starts[p].X, Ground + 1, starts[p].Z));
        sim.PlaceStartingBuildings();
        return sim;
    }

    private static int[] Line(Simulation sim, int owner, string unit, int n, int x, int z)
    {
        var ids = new int[n];
        for (int k = 0; k < n; k++) ids[k] = sim.SpawnUnit(owner, unit, x, z + 2 * k);
        return ids;
    }

    private static List<GameEvent> Events(Simulation sim, int player, GameEventKind kind) =>
        sim.Events.After(0, player).Where(e => e.Kind == kind).ToList();

    private static int Hurt(Simulation sim, int[] ids) =>
        ids.Count(id => !sim.Units.Exists(id) || sim.Units.Hp[sim.Units.IndexOf(id)] < sim.Content.Units[sim.Units.Def[sim.Units.IndexOf(id)]].MaxHp);

    [Fact]
    public void AlliesNeverFightEachOtherButStillFightTheirRivals()
    {
        var sim = Teams(64, new[] { 0, 0, 1 }, (10, 10), (50, 10), (30, 54));
        Assert.True(sim.Allies.Allied(0, 1));
        Assert.False(sim.Allies.Allied(0, 2));
        Assert.False(sim.Truces.Hostile(0, 1));
        Assert.True(sim.Truces.Hostile(0, 2));
        Assert.False(sim.Truces.CanOffer(0, 1)); // allies need no truce
        Assert.True(sim.Truces.CanOffer(0, 2));

        var a = Line(sim, 0, "spearman", 4, 28, 20);
        var b = Line(sim, 1, "spearman", 4, 31, 20);
        sim.Schedule(0, new AttackMoveCommand(0, a, 34, 26));
        sim.Schedule(0, new AttackMoveCommand(1, b, 26, 26));
        sim.Run(15 * Tps);
        Assert.Equal(0, Hurt(sim, a));
        Assert.Equal(0, Hurt(sim, b));

        var c = Line(sim, 2, "spearman", 4, 30, 30);
        sim.Run(20 * Tps);
        Assert.True(Hurt(sim, c) > 0);
    }

    [Fact]
    public void TheMatchEndsOnceOneTeamIsLeftAndTheWholeTeamWins()
    {
        var sim = Teams(96, new[] { 0, 1, 0 }, (10, 10), (80, 10), (10, 80));
        sim.Run(1);
        Assert.False(sim.Match.Over);
        // The rival gives up: the two allies left win together.
        sim.Schedule(sim.Tick, new SurrenderCommand(1));
        sim.Run(2);
        Assert.True(sim.Match.Over);
        Assert.True(sim.Match.Won(0));
        Assert.True(sim.Match.Won(2));
        Assert.False(sim.Match.Won(1));
        Assert.Equal(0, sim.Match.Winner);
    }

    [Fact]
    public void AnAllyGoingOutDoesNotEndTheMatchWhileTheTeamFightsOn()
    {
        var sim = Teams(96, new[] { 0, 1, 0 }, (10, 10), (80, 10), (10, 80));
        sim.Schedule(0, new SurrenderCommand(0));
        sim.Run(2);
        Assert.False(sim.Match.Over);
        Assert.False(sim.Match.InPlay(0));
        sim.Schedule(sim.Tick, new SurrenderCommand(1));
        sim.Run(2);
        Assert.True(sim.Match.Over);
        Assert.True(sim.Match.Won(2));
        Assert.True(sim.Match.Won(0)); // out, but their side won
        Assert.Equal(2, sim.Match.Winner);
    }

    [Fact]
    public void AlliesShareTheirSight()
    {
        var sim = Teams(96, new[] { 0, 0, 1 }, (10, 10), (80, 10), (10, 80));
        sim.Fog = true;
        int scout = sim.SpawnUnit(0, "spearman", 50, 60);
        int foe = sim.SpawnUnit(2, "spearman", 52, 62);
        sim.Run(VisionSystem.UpdateTicks + 1);
        Assert.True(sim.Vision.Sees(0, 51, 61));
        Assert.True(sim.Vision.Sees(1, 51, 61));
        Assert.True(sim.Vision.SeesUnit(1, sim.Units.IndexOf(foe)));
        Assert.True(sim.Vision.SeesUnit(1, sim.Units.IndexOf(scout))); // an ally's units are always seen
        Assert.False(sim.Vision.Sees(2, 80, 20)); // the rival shares nothing
    }

    [Fact]
    public void AGiftMovesGoodsFromOneAllyToTheOther()
    {
        var sim = Teams(96, new[] { 0, 0, 1 }, (10, 10), (80, 10), (10, 80));
        int mine = sim.Economy.Stock(0, Good.Wood), theirs = sim.Economy.Stock(1, Good.Wood);
        Assert.True(mine >= 50);
        sim.Schedule(0, new GiftCommand(0, 1, Good.Wood, 50));
        sim.Schedule(0, new GiftCommand(0, 2, Good.Wood, 50)); // not to a rival
        sim.Run(1);
        Assert.Equal(mine - 50, sim.Economy.Stock(0, Good.Wood));
        Assert.Equal(theirs + 50, sim.Economy.Stock(1, Good.Wood));
        var gift = Assert.Single(Events(sim, 1, GameEventKind.GiftReceived));
        Assert.Equal(0, gift.Subject);
        Assert.Equal(50, gift.Detail);
        Assert.Empty(Events(sim, 2, GameEventKind.GiftReceived));
        // No more than they have.
        sim.Schedule(sim.Tick, new GiftCommand(0, 1, Good.Wood, 100000));
        sim.Run(1);
        Assert.Equal(0, sim.Economy.Stock(0, Good.Wood));
    }

    [Fact]
    public void ACallReachesTheAllyAndItsAnswerTheCaller()
    {
        var sim = Teams(96, new[] { 0, 0, 1 }, (10, 10), (80, 10), (10, 80));
        sim.Schedule(0, new AllyCallCommand(0, -1, AllyCallKind.Attack, 12, 78));
        sim.Schedule(0, new AllyCallCommand(0, 2, AllyCallKind.Help, 10, 10)); // not to a rival
        sim.Run(1);
        var call = Assert.Single(sim.Allies.Waiting(1));
        Assert.Equal(AllyCallKind.Attack, call.Kind);
        var told = Assert.Single(Events(sim, 1, GameEventKind.AllyCalled));
        Assert.Equal(0, told.Subject);
        Assert.Equal(call.Id, told.Detail);
        Assert.Empty(Events(sim, 2, GameEventKind.AllyCalled));

        sim.Schedule(sim.Tick, new AllyAnswerCommand(1, call.Id, false, AllyReason.TooFew));
        sim.Schedule(sim.Tick, new AllyAnswerCommand(1, call.Id, true, AllyReason.Coming)); // answered once only
        sim.Run(1);
        Assert.Empty(sim.Allies.Waiting(1));
        var answer = Assert.Single(Events(sim, 0, GameEventKind.AllyAnswered));
        Assert.Equal(1, answer.Subject);
        Assert.Equal((int)AllyCallKind.Attack * 256 + (int)AllyReason.TooFew, answer.Def);
        Assert.Equal(1, sim.Allies.Refused);

        // A call left unanswered runs out.
        sim.Schedule(sim.Tick, new AllyCallCommand(0, 1, AllyCallKind.Defend, 40, 40));
        sim.Run(AllianceSystem.CallTicks + 1);
        Assert.Empty(sim.Allies.Waiting(1));
    }

    [Fact]
    public void TeamsAndAllyCommandsAreKeptInTheLog()
    {
        var log = CommandLog.UsualStart(5, 64, 32, 64, teams: new[] { 0, 1, 0, 1 }, players: 4);
        log.Add(3, new AllyCallCommand(0, -1, AllyCallKind.Goods, 0, 0, Good.Stone, 120));
        log.Add(4, new AllyAnswerCommand(2, 1, true, AllyReason.Sending, 3));
        log.Add(5, new GiftCommand(2, 0, Good.Stone, 120));
        var w = new StringWriter();
        log.Write(w);
        Assert.Contains("teams 0 1 0 1", w.ToString());
        var back = CommandLog.Read(new StringReader(w.ToString()));
        Assert.Equal(new[] { 0, 1, 0, 1 }, back.Teams);
        Assert.Equal(log.Commands.Select(c => c.Command), back.Commands.Select(c => c.Command));
    }

    [Fact]
    public void AComputerAllyGivesGoodsItCanSpareAndSaysNoWhenItCannot()
    {
        var sim = Teams(96, new[] { 0, 0, 1 }, (10, 10), (80, 10), (10, 80));
        var ai = new AiPlayer(1, 1, AiLevel.Normal);
        int food = sim.Economy.Stock(1, Good.Food);
        sim.Schedule(0, new AllyCallCommand(0, 1, AllyCallKind.Goods, 0, 0, Good.Food, 40));
        // A second call of the same kind takes the place of one still waiting, so this one comes after the answer.
        sim.Schedule(2 * Tps, new AllyCallCommand(0, 1, AllyCallKind.Goods, 0, 0, Good.Crystal, 40));
        for (int t = 0; t < 5 * Tps; t++)
        {
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        var answers = Events(sim, 0, GameEventKind.AllyAnswered);
        Assert.Equal(2, answers.Count);
        bool gave = food - AiPlayer.GiftKeep >= 40;
        Assert.Contains(answers, e => e.Def == ((int)AllyCallKind.Goods * 256 + (int)(gave ? AllyReason.Sending : AllyReason.Short) + (gave ? 65536 : 0)));
        Assert.Contains(answers, e => e.Def == (int)AllyCallKind.Goods * 256 + (int)AllyReason.Short);
    }

    [Fact]
    public void AComputerAllyAnswersACallToArmsWithAnArmyAndSaysWhyWhenItCannot()
    {
        var sim = Teams(128, new[] { 0, 0, 1 }, (14, 14), (14, 100), (110, 60));
        var ai = new AiPlayer(1, 1, AiLevel.Normal);
        void Play(int ticks)
        {
            for (int t = 0; t < ticks; t++)
            {
                ai.Think(sim, c => sim.Schedule(sim.Tick, c));
                sim.Step();
            }
        }
        // Too few soldiers to spare: no, and why.
        sim.Schedule(0, new AllyCallCommand(0, 1, AllyCallKind.Defend, 60, 60));
        Play(3 * Tps);
        var no = Assert.Single(Events(sim, 0, GameEventKind.AllyAnswered));
        Assert.Equal((int)AllyCallKind.Defend * 256 + (int)AllyReason.TooFew, no.Def);
        Assert.False(ai.AidOut);

        // With soldiers at home: yes, and its spare soldiers march out as an army to hold the spot.
        Line(sim, 1, "spearman", 10, 20, 96);
        sim.Schedule(sim.Tick, new AllyCallCommand(0, 1, AllyCallKind.Defend, 60, 60));
        Play(3 * Tps);
        var yes = Events(sim, 0, GameEventKind.AllyAnswered).Last();
        Assert.Equal(65536 + (int)AllyCallKind.Defend * 256 + (int)AllyReason.Coming, yes.Def);
        Assert.True(ai.AidOut);
        var army = sim.Armies.Get(ai.AidArmy);
        Assert.NotNull(army);
        Assert.Equal(ArmyGoal.Hold, army!.Goal);
        Assert.Equal((60, 60), (army.X, army.Z));
        Assert.True(army.Count >= AiPlayer.LeastAid);

        // The same ally calling for help elsewhere: the aid out is sent on there.
        sim.Schedule(sim.Tick, new AllyCallCommand(0, 1, AllyCallKind.Help, 14, 14));
        Play(3 * Tps);
        Assert.Equal(65536 + (int)AllyCallKind.Help * 256 + (int)AllyReason.Coming, Events(sim, 0, GameEventKind.AllyAnswered).Last().Def);
        Assert.Equal((14, 14), (army.X, army.Z));
        Assert.Equal(AllyCallKind.Help, ai.AidKind);

        // Busy with that: a call to attack is refused for it.
        sim.Schedule(sim.Tick, new AllyCallCommand(0, 1, AllyCallKind.Attack, 110, 60));
        Play(3 * Tps);
        Assert.Equal((int)AllyCallKind.Attack * 256 + (int)AllyReason.Busy, Events(sim, 0, GameEventKind.AllyAnswered).Last().Def);
    }

    [Fact]
    public void AnArmyDefendingTheTownsGoesToAnAllysTownWhenItsOwnAreClear()
    {
        var sim = Teams(128, new[] { 0, 0, 1 }, (14, 14), (14, 100), (110, 60));
        var mine = Line(sim, 0, "spearman", 6, 20, 30);
        sim.Schedule(0, new ArmyCommand(0, mine, 0));
        sim.Run(1);
        var army = sim.Armies.Of(mine[0])!;
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.DefendTowns, 20, 30));
        sim.Run(5 * Tps);
        // Raiders at the ally's town hall: the army marches there.
        var raiders = Line(sim, 2, "spearman", 3, 22, 100);
        sim.Run(20 * Tps);
        var (px, pz) = (army.PosX, army.PosZ);
        Assert.True(pz > 60, $"the army stayed home at {px},{pz}");
        Assert.True(Hurt(sim, raiders) > 0);
    }
}
