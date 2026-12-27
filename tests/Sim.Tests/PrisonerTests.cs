using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Prisoners and ransom (see "Prisoners and ransom" in docs/rules.md, <c>Units/PrisonerSystem.cs</c>): a broken soldier
/// struck down gives up instead of dying, is marched to its captor's town hall, and is ransomed, put to work, won over,
/// let go or rescued.
/// </summary>
public class PrisonerTests
{
    private const int Ground = 3;
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int A = 0, B = 1;

    private static Simulation Flat(out Building hallA, out Building hallB)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, Ground));
        sim.Fog = false;
        hallA = sim.Economy.PlaceFinished(A, sim.Content.Building("town_hall"), 20, 20) ?? throw new InvalidOperationException("no room");
        hallB = sim.Economy.PlaceFinished(B, sim.Content.Building("town_hall"), 100, 100) ?? throw new InvalidOperationException("no room");
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    /// <summary>A routing B spearman at (x, z) on its last legs, struck by an A spearman beside it. Returns the victim; it gives up.</summary>
    private static int Capture(Simulation sim, int x, int z, out int striker, bool routing = true)
    {
        int victim = sim.SpawnUnit(B, "spearman", x, z, Stand);
        striker = sim.SpawnUnit(A, "spearman", x - 1, z, Stand);
        sim.Schedule(sim.Tick, new StanceCommand(B, new[] { victim }, UnitStance.Hold));
        sim.Step();
        int v = Index(sim, victim);
        sim.Units.Hp[v] = 1;
        if (routing) sim.Units.Rout[v] = 60 * Tps;
        sim.Schedule(sim.Tick, new AttackCommand(A, new[] { striker }, victim));
        return victim;
    }

    [Fact]
    public void ABrokenSoldierStruckDownGivesUpInsteadOfDying()
    {
        var sim = Flat(out _, out _);
        int victim = Capture(sim, 60, 60, out _);
        RunUntil(sim, () => sim.Prisoners.Of(victim) != null, 5 * Tps, "the spearman gives up");
        int i = Index(sim, victim);
        Assert.True(i >= 0, "it lives");
        Assert.Equal(A, sim.Units.Owner[i]);
        Assert.True(sim.Units.Subdued[i]);
        Assert.True(sim.Units.Hp[i] >= 1);
        var p = sim.Prisoners.Of(victim)!;
        Assert.Equal(B, p.From);
        Assert.Equal(A, p.Captor);
        Assert.Equal(PrisonerStage.Yielding, p.Stage);
        Assert.Equal(0, sim.Combat.Losses(B));
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.SoldierCaptured && e.Player == B && e.Subject == victim);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.PrisonerTaken && e.Player == A && e.Subject == victim);
        // A prisoner does not take a place in its captor's houses, nor is it in their army.
        Assert.DoesNotContain(victim, sim.Combat.ArmyUnits(A));
        Assert.Equal(1, sim.Economy.Population(A)); // the striker alone
    }

    [Fact]
    public void OneStandingItsGroundDiesAsEver()
    {
        var sim = Flat(out _, out _);
        int victim = Capture(sim, 60, 60, out _, routing: false);
        RunUntil(sim, () => !sim.Units.Exists(victim), 5 * Tps, "the spearman dies");
        Assert.Equal(0, sim.Prisoners.Taken);
        Assert.Equal(1, sim.Combat.Losses(B));
    }

    [Fact]
    public void NobodyGivesUpToASideWithNoTownHall()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        int victim = Capture(sim, 40, 40, out _);
        RunUntil(sim, () => !sim.Units.Exists(victim), 5 * Tps, "the spearman dies");
        Assert.Equal(0, sim.Prisoners.Taken);
    }

    [Fact]
    public void APrisonerIsMarchedToItsCaptorsTownHallAndPutToWorkIfNobodyChooses()
    {
        var sim = Flat(out var hallA, out _);
        int victim = Capture(sim, 50, 50, out _);
        RunUntil(sim, () => sim.Prisoners.Of(victim) is { Stage: PrisonerStage.Marching }, 5 * Tps, "marched off");
        RunUntil(sim, () => sim.Prisoners.Of(victim) is { Stage: PrisonerStage.Held }, 40 * Tps, "held at the hall");
        int i = Index(sim, victim);
        Assert.True(hallA.ColumnDistance(sim.Units.X[i].FloorToInt(), sim.Units.Z[i].FloorToInt()) <= PrisonerSystem.HoldRadius);
        int wood = sim.Economy.Stock(A, Good.Wood), stone = sim.Economy.Stock(A, Good.Stone);
        RunUntil(sim, () => sim.Prisoners.Of(victim) is { Stage: PrisonerStage.Working }, PrisonerSystem.DecideTicks + Tps, "put to work");
        sim.Run(2 * PrisonerSystem.WorkTicks + 1);
        Assert.True(sim.Economy.Stock(A, Good.Wood) + sim.Economy.Stock(A, Good.Stone) >= wood + stone + 2 * PrisonerSystem.WorkYield);
        Assert.True(sim.Prisoners.Worked >= 2 * PrisonerSystem.WorkYield);
    }

    private static int HeldPrisoner(Simulation sim, out int striker)
    {
        int victim = Capture(sim, 50, 50, out striker);
        RunUntil(sim, () => sim.Prisoners.Of(victim) is { Stage: PrisonerStage.Held }, 45 * Tps, "held at the hall");
        return victim;
    }

    [Fact]
    public void RansomIsPaidByThePrisonersSideAndItGoesHome()
    {
        var sim = Flat(out var hallA, out var hallB);
        hallB.Stock[(int)Good.Food] = 100;
        hallB.Stock[(int)Good.Wood] = 100;
        int victim = HeldPrisoner(sim, out _);
        int foodA = sim.Economy.Stock(A, Good.Food);
        var price = sim.Prisoners.Ransom(Index(sim, victim));
        Assert.Contains(price, g => g.Good == Good.Food && g.Amount == 20); // half of the spearman's 40 food
        sim.Schedule(sim.Tick, new PrisonerCommand(A, new[] { victim }, PrisonerChoice.Ransom));
        sim.Step();
        int i = Index(sim, victim);
        Assert.Null(sim.Prisoners.Of(victim));
        Assert.Equal(B, sim.Units.Owner[i]);
        Assert.False(sim.Units.Subdued[i]);
        Assert.Equal(80, sim.Economy.Stock(B, Good.Food));
        Assert.Equal(foodA + 20, sim.Economy.Stock(A, Good.Food));
        Assert.Equal(1, sim.Prisoners.Ransomed);
        Assert.Equal(UnitOrder.Move, sim.Units.Order[i]); // home it goes
    }

    [Fact]
    public void NoRansomWhenTheSideCannotPayAndOnlyTheCaptorChoosesWork()
    {
        var sim = Flat(out _, out var hallB);
        Array.Clear(hallB.Stock);
        int victim = HeldPrisoner(sim, out _);
        sim.Schedule(sim.Tick, new PrisonerCommand(A, new[] { victim }, PrisonerChoice.Ransom));
        sim.Schedule(sim.Tick, new PrisonerCommand(B, new[] { victim }, PrisonerChoice.Release)); // not theirs to choose
        sim.Step();
        Assert.Equal(PrisonerStage.Held, sim.Prisoners.Of(victim)!.Stage);
        // Its own side buys it back once it has the goods.
        hallB.Stock[(int)Good.Food] = 20;
        hallB.Stock[(int)Good.Wood] = 10;
        sim.Schedule(sim.Tick, new PrisonerCommand(B, new[] { victim }, PrisonerChoice.Ransom));
        sim.Step();
        Assert.Null(sim.Prisoners.Of(victim));
        Assert.Equal(B, sim.Units.Owner[Index(sim, victim)]);
    }

    [Fact]
    public void APrisonerWonOverFightsForItsCaptor()
    {
        var sim = Flat(out _, out _);
        int victim = HeldPrisoner(sim, out _);
        sim.Schedule(sim.Tick, new PrisonerCommand(A, new[] { victim }, PrisonerChoice.WinOver));
        sim.Step();
        Assert.Equal(PrisonerStage.WinningOver, sim.Prisoners.Of(victim)!.Stage);
        RunUntil(sim, () => sim.Prisoners.Of(victim) == null, PrisonerSystem.WinOverTicks + Tps, "won over");
        int i = Index(sim, victim);
        Assert.Equal(A, sim.Units.Owner[i]);
        Assert.False(sim.Units.Subdued[i]);
        Assert.True(sim.Units.Hp[i] >= sim.MaxHpOf(i) / 2);
        Assert.Contains(victim, sim.Combat.ArmyUnits(A));
        Assert.Equal(1, sim.Prisoners.WonOver);
    }

    [Fact]
    public void AChoiceMadeOnTheMarchIsCarriedOutAtTheHall()
    {
        var sim = Flat(out _, out _);
        int victim = Capture(sim, 50, 50, out _);
        RunUntil(sim, () => sim.Prisoners.Of(victim) is { Stage: PrisonerStage.Marching }, 5 * Tps, "marched off");
        sim.Schedule(sim.Tick, new PrisonerCommand(A, new[] { victim }, PrisonerChoice.WinOver));
        RunUntil(sim, () => sim.Prisoners.Of(victim) is { Stage: PrisonerStage.WinningOver }, 45 * Tps, "being won over at the hall");
    }

    [Fact]
    public void IdleFriendsComeForAnUnguardedPrisonerAndFreeIt()
    {
        var sim = Flat(out _, out _);
        int victim = Capture(sim, 60, 60, out int striker);
        RunUntil(sim, () => sim.Prisoners.Of(victim) != null, 5 * Tps, "gives up");
        // The captor's spearman walks off home; a B spearman some way off walks over on its own and frees it.
        sim.Schedule(sim.Tick, new MoveCommand(A, new[] { striker }, 110, 20));
        sim.Run(5 * Tps);
        int i = Index(sim, victim);
        int friend = sim.SpawnUnit(B, "spearman", sim.Units.X[i].FloorToInt() - 4, sim.Units.Z[i].FloorToInt() + 9, Stand);
        sim.Run(PrisonerSystem.LookTicks * 2 + 1);
        int f = Index(sim, friend), s2 = Index(sim, striker), v2 = Index(sim, victim);
        Assert.True(sim.Units.Order[f] == UnitOrder.Move, $"friend order {sim.Units.Order[f]} target {sim.Units.Target[f]} combat {sim.Units.Combat[f]} stance {sim.Units.Stance[f]} job {sim.Units.Job[f]} striker at {sim.Units.X[s2]},{sim.Units.Z[s2]} victim {sim.Units.X[v2]},{sim.Units.Z[v2]} friend {sim.Units.X[f]},{sim.Units.Z[f]} stage {sim.Prisoners.Of(victim)?.Stage}");
        RunUntil(sim, () => sim.Prisoners.Of(victim) == null, 20 * Tps, "rescued");
        Assert.Equal(B, sim.Units.Owner[Index(sim, victim)]);
        Assert.False(sim.Units.Subdued[Index(sim, victim)]);
        Assert.Equal(1, sim.Prisoners.Rescued);
    }

    [Fact]
    public void AGuardedPrisonerIsNotFreed()
    {
        var sim = Flat(out _, out _);
        int victim = Capture(sim, 60, 60, out int striker);
        RunUntil(sim, () => sim.Prisoners.Of(victim) != null, 5 * Tps, "gives up");
        int i = Index(sim, victim);
        int friend = sim.SpawnUnit(B, "spearman", sim.Units.X[i].FloorToInt() + 1, sim.Units.Z[i].FloorToInt() + 1, Stand);
        sim.Schedule(sim.Tick, new StanceCommand(B, new[] { friend }, UnitStance.Hold));
        sim.Schedule(sim.Tick, new StanceCommand(A, new[] { striker }, UnitStance.Hold));
        sim.Run(PrisonerSystem.LookTicks * 2 + 1);
        Assert.NotNull(sim.Prisoners.Of(victim));
    }

    [Fact]
    public void ACaptorWithNoTownHallLetsItsPrisonersGo()
    {
        var sim = Flat(out var hallA, out _);
        int victim = Capture(sim, 50, 50, out _);
        RunUntil(sim, () => sim.Prisoners.Of(victim) is { Stage: PrisonerStage.Marching }, 5 * Tps, "marched off");
        foreach (var t in hallA.Def.Blocks)
            sim.Schedule(sim.Tick, new DigCommand(A, hallA.X + t.X, hallA.Y + t.Y, hallA.Z + t.Z));
        RunUntil(sim, () => sim.Prisoners.Of(victim) == null, 3 * Tps, "let go");
        Assert.Equal(B, sim.Units.Owner[Index(sim, victim)]);
    }

    [Fact]
    public void HeroesNeverGiveUp()
    {
        var sim = Flat(out _, out _);
        int hero = sim.SpawnUnit(B, "marshal", 60, 60, Stand);
        Assert.False(sim.Prisoners.CanYield(Index(sim, hero)));
        Assert.True(sim.Prisoners.CanYield(Index(sim, sim.SpawnUnit(B, "archer", 70, 70, Stand))));
    }

    [Fact]
    public void ACommandLogRoundTripsAPrisonerChoice()
    {
        var log = new Replay.CommandLog();
        log.Add(5, new PrisonerCommand(1, new[] { 12, 13 }, PrisonerChoice.WinOver));
        var back = Replay.CommandLog.Parse(log.ToString());
        Assert.Equal(new PrisonerCommand(1, new[] { 12, 13 }, PrisonerChoice.WinOver), back.Commands.Single().Command);
    }

    [Fact]
    public void ComputerPlayersChooseForTheirPrisoners()
    {
        var sim = Flat(out _, out var hallB);
        Array.Clear(hallB.Stock);
        var ai = new AiPlayer(A, 7, AiLevel.Normal);
        int victim = HeldPrisoner(sim, out _);
        for (int t = 0; t < AiPlayer.ArmyTicks * 2 && sim.Prisoners.Of(victim) is { Stage: PrisonerStage.Held }; t++)
        {
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        Assert.NotEqual(PrisonerStage.Held, sim.Prisoners.Of(victim)?.Stage);
    }

    [Fact]
    public void AComradeGivingUpDisheartensThoseNearAndCountsForItsCaptorAsAKill()
    {
        var sim = Flat(out _, out _);
        int friend = sim.SpawnUnit(B, "spearman", 60, 65, Stand);
        sim.Schedule(sim.Tick, new StanceCommand(B, new[] { friend }, UnitStance.Hold));
        int victim = Capture(sim, 60, 60, out int striker);
        int moraleBefore = sim.Units.Morale[Index(sim, friend)];
        int valorBefore = sim.Units.Valor[Index(sim, striker)];
        RunUntil(sim, () => sim.Prisoners.Of(victim) != null, 5 * Tps, "the spearman gives up");
        // As a death does: those of its side near it lose heart, and the blow counts for the striker as a kill.
        Assert.True(sim.Units.Morale[Index(sim, friend)] < moraleBefore, "a comrade giving up should dishearten those near it");
        Assert.True(sim.Units.Valor[Index(sim, striker)] >= valorBefore + CombatSystem.ValorPerKill, "taking a prisoner should count as a kill");
    }

    /// <summary>An A spearman (a veteran) held by B at B's town hall, with <paramref name="aSoldiers"/> more A soldiers and <paramref name="bSoldiers"/> more B soldiers about.</summary>
    private static int HeldByB(Simulation sim, int aSoldiers, int bSoldiers)
    {
        int victim = sim.SpawnUnit(A, "spearman", 90, 90, Stand);
        int striker = sim.SpawnUnit(B, "spearman", 89, 90, Stand);
        for (int k = 0; k < aSoldiers; k++) sim.SpawnUnit(A, "spearman", 10 + k % 10, 40 + k / 10, Stand);
        for (int k = 0; k < bSoldiers; k++) sim.SpawnUnit(B, "spearman", 110 + k % 10, 80 + k / 10, Stand);
        sim.Schedule(sim.Tick, new StanceCommand(A, new[] { victim }, UnitStance.Hold));
        sim.Step();
        int v = Index(sim, victim);
        sim.Units.Hp[v] = 1;
        sim.Units.Rout[v] = 60 * Tps;
        sim.Units.Valor[v] = CombatSystem.RankValor[0];
        sim.Schedule(sim.Tick, new AttackCommand(B, new[] { striker }, victim));
        RunUntil(sim, () => sim.Prisoners.Of(victim) is { Stage: PrisonerStage.Held }, 45 * Tps, "held at B's hall");
        return victim;
    }

    [Theory]
    [InlineData(4, 4, true)] // an even war: it buys its veteran back
    [InlineData(10, 4, false)] // it is beating them: the ransom would only pay for their next soldiers
    public void ComputerPlayersBuyBackTheirVeteransButNotFromARivalTheyAreBeating(int aSoldiers, int bSoldiers, bool buysBack)
    {
        var sim = Flat(out var hallA, out _);
        hallA.Stock[(int)Good.Food] = 500;
        hallA.Stock[(int)Good.Wood] = 500;
        int victim = HeldByB(sim, aSoldiers, bSoldiers);
        var ai = new AiPlayer(A, 7, AiLevel.Normal);
        for (int t = 0; t < AiPlayer.ArmyTicks * 2 && sim.Prisoners.Of(victim) != null; t++)
        {
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        Assert.Equal(buysBack, sim.Prisoners.Of(victim) == null);
        if (buysBack) Assert.Equal(A, sim.Units.Owner[Index(sim, victim)]);
    }
}
