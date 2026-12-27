using System;
using System.Linq;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Learning from past battles (see "Learning from past battles" under Armies in docs/rules.md, <c>ArmySystem.Learning.cs</c>):
/// an army fights a rival the way its side's losses to that rival taught it, says so, and can be told not to.
/// </summary>
public class ArmyLearningTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation World()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, 3));
        sim.Fog = false;
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 10, 10);
        sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 110, 110);
        sim.Run(Tps); // past the first fading of old lessons
        return sim;
    }

    private static Army Raise(Simulation sim, string kind, int n, int x = 40, int z = 40)
    {
        var ids = new int[n];
        for (int k = 0; k < n; k++) ids[k] = sim.SpawnUnit(0, kind, x + k % 4 * 2, z + k / 4 * 2);
        sim.Schedule(sim.Tick, new ArmyCommand(0, ids, 0));
        sim.Step();
        var army = sim.Armies.All.Last();
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.Hold, x, z));
        sim.Step();
        return army;
    }

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks)
    {
        for (int t = 0; t < maxTicks && !done(); t++) sim.Step();
    }

    /// <summary>Six spearmen holding (40, 40) face three archers and a spearman of player 1's: a bit over half the enemy shoots.</summary>
    private static Army FaceMixedArchers(Simulation sim)
    {
        var army = Raise(sim, "spearman", 6);
        for (int k = 0; k < 3; k++) sim.SpawnUnit(1, "archer", 40 + k * 2, 58);
        sim.SpawnUnit(1, "spearman", 46, 58);
        sim.Run(4 * Tps);
        return army;
    }

    [Fact]
    public void WithNothingLearnedAHalfArcherEnemyIsNotRushed()
    {
        var sim = World();
        var army = FaceMixedArchers(sim);
        Assert.True(army.Learns);
        Assert.Equal(1, army.Facing);
        Assert.Equal(ArmyTactic.None, army.Tactics & ArmyTactic.Rush);
        Assert.Equal(ArmyTactic.None, army.Learned);
        Assert.Null(sim.Armies.LearningText(army));
    }

    [Fact]
    public void AfterLosingToARivalsArchersItClosesOnThemSooner()
    {
        var sim = World();
        sim.Armies.Teach(0, 1, UnitRole.Ranged, 8);
        Assert.Equal(UnitRole.Ranged, sim.Armies.Bane(0, 1));
        var army = FaceMixedArchers(sim);
        Assert.True((army.Tactics & ArmyTactic.Rush) != 0, $"tactics {army.Tactics}");
        Assert.Equal(ArmyTactic.Rush, army.Learned & ArmyTactic.Rush);
        Assert.Equal(UnitRole.Ranged, army.LessonFoe);
        string text = sim.Armies.LearningText(army)!;
        Assert.Contains("archers killed 8 of yours", text);
        Assert.Contains("closes on their archers sooner (doing so now)", text);
        // The player is told once that the army fights that way now.
        var told = sim.Events.After(-1, 0).Where(e => e.Kind == GameEventKind.ArmyUsesLesson).ToList();
        Assert.Single(told);
        Assert.Equal(army.Id, told[0].Subject);
        Assert.Equal(1, told[0].Def);
        Assert.Equal((int)UnitRole.Ranged * 1000 + 8, told[0].Detail);
        sim.Run(5 * Tps);
        Assert.Single(sim.Events.After(-1, 0), e => e.Kind == GameEventKind.ArmyUsesLesson);
    }

    [Fact]
    public void ALessonAboutOneRivalDoesNotChangeHowItFightsAnother()
    {
        var sim = World();
        sim.Economy.PlaceFinished(2, sim.Content.Building("town_hall"), 110, 10);
        sim.Armies.Teach(0, 2, UnitRole.Ranged, 8);
        var army = FaceMixedArchers(sim); // player 1's, not 2's
        Assert.Equal(ArmyTactic.None, army.Tactics & ArmyTactic.Rush);
        Assert.Equal(ArmyTactic.None, army.Learned);
    }

    [Fact]
    public void TurnedOffItFightsEveryRivalAlikeAndSaysSo()
    {
        var sim = World();
        sim.Armies.Teach(0, 1, UnitRole.Ranged, 8);
        var army = Raise(sim, "spearman", 6);
        sim.Schedule(sim.Tick, new ArmyLearnCommand(0, army.Id, false));
        sim.Step();
        Assert.False(army.Learns);
        for (int k = 0; k < 3; k++) sim.SpawnUnit(1, "archer", 40 + k * 2, 58);
        sim.SpawnUnit(1, "spearman", 46, 58);
        sim.Run(4 * Tps);
        Assert.Equal(ArmyTactic.None, army.Tactics & ArmyTactic.Rush);
        Assert.Equal(ArmyTactic.None, army.Learned);
        Assert.Contains("lessons off", sim.Armies.LearningText(army));
        // Another player's command does nothing.
        sim.Schedule(sim.Tick, new ArmyLearnCommand(1, army.Id, true));
        sim.Step();
        Assert.False(army.Learns);
    }

    [Fact]
    public void WithFixedTacticsALessonChangesNothing()
    {
        var sim = World();
        sim.Armies.Teach(0, 1, UnitRole.Ranged, 8);
        var army = Raise(sim, "spearman", 6);
        sim.Schedule(sim.Tick, new ArmyTacticsCommand(0, army.Id, false));
        sim.Step();
        for (int k = 0; k < 3; k++) sim.SpawnUnit(1, "archer", 40 + k * 2, 58);
        sim.SpawnUnit(1, "spearman", 46, 58);
        sim.Run(4 * Tps);
        Assert.Equal(ArmyTactic.None, army.Tactics);
        Assert.Equal(ArmyTactic.None, army.Learned);
    }

    [Fact]
    public void AgainstARivalWhoseMagesKeptKillingItItGoesSpreadOutBeforeAnyIsInSight()
    {
        var sim = World();
        sim.Armies.Teach(0, 1, UnitRole.Caster, 6);
        var army = Raise(sim, "spearman", 6);
        sim.Run(2 * Tps);
        // Holding with no enemy anywhere: nothing to face, nothing to do.
        Assert.Equal(-1, army.Facing);
        Assert.Equal(ArmyTactic.None, army.Tactics);
        // Sent at their town, it goes spread out from the start.
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.AttackTown, 110, 110));
        RunUntil(sim, () => (army.Tactics & ArmyTactic.Spread) != 0, 5 * Tps);
        Assert.Equal(1, army.Facing);
        Assert.True((army.Tactics & ArmyTactic.Spread) != 0, $"tactics {army.Tactics} facing {army.Facing} target {army.Target} state {army.State} goal {army.Goal}");
        Assert.Equal(ArmyTactic.Spread, army.Learned);
        Assert.Contains("goes spread out against them", sim.Armies.LearningText(army));
    }

    [Fact]
    public void ACounterArmyThatLearnsTrainsAgainstTheBaneOutOfSight()
    {
        var sim = World();
        var army = Raise(sim, "spearman", 4);
        sim.Schedule(sim.Tick, new ArmyCounterCommand(0, army.Id, true));
        sim.Step();
        Assert.All(sim.Armies.CounterSeen(army), n => Assert.Equal(0, n));
        sim.Armies.Teach(0, 1, UnitRole.Cavalry, 6);
        Assert.Equal(6, sim.Armies.CounterSeen(army)[(int)UnitRole.Cavalry]);
        // Nothing of it seen lately, and the army set not to learn: only what was seen counts.
        sim.Schedule(sim.Tick, new ArmyLearnCommand(0, army.Id, false));
        sim.Step();
        Assert.Equal(0, sim.Armies.CounterSeen(army)[(int)UnitRole.Cavalry]);
    }

    [Fact]
    public void TheCommandGoesIntoTheLogAndBack()
    {
        var log = CommandLog.Parse("rts-log 1\nseed 1\nworld 32 16 32\nticks 20\n12 army-learn 1 7 off\n");
        Assert.Equal(new ArmyLearnCommand(1, 7, false), log.Commands[0].Command);
        Assert.Contains("12 army-learn 1 7 off", log.ToString());
    }
}
