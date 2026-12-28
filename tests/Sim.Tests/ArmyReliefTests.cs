using System;
using System.Linq;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Relief (see "Relief" under Armies in docs/rules.md, <c>ArmySystem.Relief.cs</c>): an army sent to the rescue of a fight at a
/// spot, not of another army, goes round the enemy's flank or rear and falls on them as a rescuer does, and the side it falls on
/// hears the horn, is told when it comes into sight and when it strikes.
/// </summary>
public class ArmyReliefTests
{
    private const int Tps = Simulation.TicksPerSecond;

    /// <summary>
    /// Player 1's four spearmen (no army) at (40, 40) set upon by player 0's six from (40, 48), and an army of player 1's of
    /// eight holding at (90, 40).
    /// </summary>
    private static (Simulation Sim, Army Relief) Scene()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(160, 16, 160, 3));
        sim.Fog = false;
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 4, 4);
        sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 140, 140);
        for (int k = 0; k < 4; k++) sim.SpawnUnit(1, "spearman", 38 + k * 2, 40);
        var ids = new int[8];
        for (int k = 0; k < 8; k++) ids[k] = sim.SpawnUnit(1, "spearman", 88 + k % 3 * 2, 38 + k / 3 * 2);
        sim.Schedule(sim.Tick, new ArmyCommand(1, ids, 0));
        sim.Step();
        var relief = sim.Armies.Of(ids[0])!;
        sim.Schedule(sim.Tick, new ArmyGoalCommand(1, relief.Id, ArmyGoal.Hold, 90, 40));
        sim.Run(2 * Tps);
        for (int k = 0; k < 6; k++) sim.SpawnUnit(0, "spearman", 36 + k * 2, 48);
        sim.Run(Tps);
        return (sim, relief);
    }

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    [Fact]
    public void ARelievingArmyComesRoundTheFlankAndTheRivalHearsAndSeesItComing()
    {
        var (sim, relief) = Scene();
        sim.Schedule(sim.Tick, new ArmyReliefCommand(1, relief.Id, 40, 42));
        sim.Step();
        Assert.True(relief.Relieving);
        Assert.Equal(RescueStep.Flanking, relief.Rescue);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.EnemyReliefHorn && e.Player == 0 && e.Subject == relief.Id && e.Def == 1);
        Assert.DoesNotContain(sim.Events.All, e => e.Kind == GameEventKind.EnemyReliefHorn && e.Player == 1);
        // It marches round without picking a fight, and the rival is told once that it is in sight.
        int i = sim.Units.IndexOf(relief.Members.First());
        RunUntil(sim, () => sim.Units.X[i].FloorToInt() < 80, 20 * Tps, "it marches");
        Assert.Equal(UnitOrder.Move, sim.Units.Order[i]);
        Assert.Single(sim.Events.All, e => e.Kind == GameEventKind.EnemyReliefSighted && e.Player == 0 && e.Subject == relief.Id);
        // It falls on them: both sides are told.
        RunUntil(sim, () => relief.Rescue == RescueStep.Striking, 60 * Tps, "it strikes");
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.ArmyFlankStrike && e.Player == 1 && e.Subject == relief.Id && e.Detail == 0);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.EnemyFlankStrike && e.Player == 0 && e.Subject == relief.Id && e.Detail == 1);
        // Once the enemy is beaten off and it has stood by a while, its relief is over.
        RunUntil(sim, () => !relief.Relieving, 120 * Tps, "the relief is over");
        Assert.Equal(RescueStep.None, relief.Rescue);
    }

    [Fact]
    public void NoReliefWithoutAnEnemyAtTheSpotOrForSomeoneElsesArmy()
    {
        var (sim, relief) = Scene();
        sim.Schedule(sim.Tick, new ArmyReliefCommand(1, relief.Id, 120, 120));
        sim.Step();
        Assert.False(relief.Relieving);
        sim.Schedule(sim.Tick, new ArmyReliefCommand(0, relief.Id, 40, 42));
        sim.Step();
        Assert.False(relief.Relieving);
        // Called off (x below 0), it goes back to its goal.
        sim.Schedule(sim.Tick, new ArmyReliefCommand(1, relief.Id, 40, 42));
        sim.Step();
        Assert.True(relief.Relieving);
        sim.Schedule(sim.Tick, new ArmyReliefCommand(1, relief.Id, -1, 0));
        sim.Step();
        Assert.False(relief.Relieving);
        Assert.Equal(RescueStep.None, relief.Rescue);
    }

    [Fact]
    public void ReliefCommandsGoThroughTheLogAndReplayTheSame()
    {
        var log = new CommandLog { Seed = 1, SizeX = 160, SizeY = 16, SizeZ = 160 };
        log.Add(1, new ArmyReliefCommand(1, 2, 40, 42));
        log.Add(2, new ArmyReliefCommand(1, 2, -1, 0));
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(log.Commands.Select(c => c.Command), back.Commands.Select(c => c.Command));

        ulong Play()
        {
            var (sim, relief) = Scene();
            sim.Schedule(sim.Tick, new ArmyReliefCommand(1, relief.Id, 40, 42));
            sim.Run(60 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
