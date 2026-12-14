using System;
using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.Tutorial;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>The tutorial's steps, checked off from the match (see <see cref="TutorialGuide"/>).</summary>
public class TutorialTests
{
    private const int Ground = 3;

    /// <summary>A flat world 160 wide with player 0's start in the west and player 1's far off in the east.</summary>
    private static Simulation TwoStarts()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(160, 16, 64, Ground));
        sim.Map.Starts.Add(new StartArea(0, 16, Ground + 1, 32));
        sim.Map.Starts.Add(new StartArea(1, 144, Ground + 1, 32));
        sim.PlaceStartingBuildings();
        return sim;
    }

    private static Building Hall(Simulation sim, int player) =>
        Assert.Single(sim.Buildings.All, b => b.Owner == player && b.Active && b.Def.Kind == BuildingKind.TownHall);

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
    public void StartsAtTheFirstStepAndWaitsForTheCameraAndASelectedWorker()
    {
        var sim = TwoStarts();
        var guide = new TutorialGuide(sim, 0);
        Assert.Equal(TutorialStep.LookAround, guide.Step);
        Assert.False(guide.Update(cameraMoved: false, workerSelected: true));
        Assert.Equal(TutorialStep.LookAround, guide.Step);
        Assert.True(guide.Update(cameraMoved: true, workerSelected: false));
        Assert.Equal(TutorialStep.SelectWorkers, guide.Step);
        Assert.True(guide.Update(cameraMoved: true, workerSelected: true));
        Assert.Equal(TutorialStep.GatherWood, guide.Step);
    }

    [Fact]
    public void WhatThePlayerStartsWithDoesNotCount()
    {
        var sim = TwoStarts();
        // Two houses and a barracks before the tutorial starts: it asks for one more of each.
        Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("house"), 30, 10));
        Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("house"), 36, 10));
        var guide = new TutorialGuide(sim, 0);
        guide.Update(true, true);
        sim.Economy.Player(0).Gathered[(int)Good.Wood] += TutorialGuide.WoodGoal;
        guide.Update(true, true);
        Assert.Equal(TutorialStep.BuildHouse, guide.Step);
        Assert.Equal((0, 1), guide.Progress(TutorialStep.BuildHouse));
        Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("house"), 42, 10));
        Assert.True(guide.Update(true, true));
        Assert.Equal(TutorialStep.Research, guide.Step);
    }

    [Fact]
    public void WoodIsCountedUpToTheGoal()
    {
        var sim = TwoStarts();
        var guide = new TutorialGuide(sim, 0);
        guide.Update(true, true);
        var gathered = sim.Economy.Player(0).Gathered;
        gathered[(int)Good.Wood] += 7;
        Assert.False(guide.Update(true, true));
        Assert.Equal((7, TutorialGuide.WoodGoal), guide.Progress(TutorialStep.GatherWood));
        gathered[(int)Good.Wood] += 100;
        Assert.Equal((TutorialGuide.WoodGoal, TutorialGuide.WoodGoal), guide.Progress(TutorialStep.GatherWood));
        Assert.True(guide.Update(true, true));
        Assert.Equal(TutorialStep.BuildHouse, guide.Step);
    }

    [Fact]
    public void StepsAreTakenInOrderAndLaterStepsDoneEarlyArePassedAtOnce()
    {
        var sim = TwoStarts();
        var guide = new TutorialGuide(sim, 0);
        // A barracks, a farm and a worker early do not skip the house and the research, but are passed at once after them.
        Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("barracks"), 30, 10));
        Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("farm"), 46, 10));
        sim.SpawnUnit(0, "worker", 30, 40);
        guide.Update(true, true);
        sim.Economy.Player(0).Gathered[(int)Good.Wood] += TutorialGuide.WoodGoal;
        guide.Update(true, true);
        Assert.Equal(TutorialStep.BuildHouse, guide.Step);
        Assert.Equal((1, 1), guide.Progress(TutorialStep.BuildBarracks));
        Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("house"), 40, 10));
        guide.Update(true, true);
        Assert.Equal(TutorialStep.Research, guide.Step);
        // Starting a tech is enough: research takes its time.
        Hall(sim, 0).Stock[(int)Good.Wood] += 200;
        Hall(sim, 0).Stock[(int)Good.Food] += 200;
        sim.Schedule(sim.Tick, new ResearchCommand(0, "farming"));
        sim.Step();
        Assert.NotNull(sim.Economy.Researching(0));
        Assert.True(guide.Update(true, true));
        Assert.Equal(TutorialStep.TrainSoldiers, guide.Step);
    }

    [Fact]
    public void SoldiersAreCountedAndStepsCanBeSkipped()
    {
        var sim = TwoStarts();
        sim.Fog = true;
        var guide = new TutorialGuide(sim, 0);
        for (int k = 0; k < (int)TutorialStep.TrainSoldiers; k++) guide.Skip();
        Assert.True(guide.Skipped(TutorialStep.BuildHouse));
        Assert.False(guide.Skipped(TutorialStep.TrainSoldiers));
        Assert.Equal(TutorialStep.TrainSoldiers, guide.Step);
        for (int k = 0; k < TutorialGuide.SoldierGoal - 1; k++) sim.SpawnUnit(0, "spearman", 30 + k, 44);
        Assert.False(guide.Update(true, true));
        Assert.Equal((TutorialGuide.SoldierGoal - 1, TutorialGuide.SoldierGoal), guide.Progress(TutorialStep.TrainSoldiers));
        sim.SpawnUnit(0, "spearman", 40, 44);
        Assert.True(guide.Update(true, true));
        Assert.Equal(TutorialStep.FindRival, guide.Step);
    }

    [Fact]
    public void FindingTheRivalNeedsTheirTownHallSeenWithFogOn()
    {
        var sim = TwoStarts();
        sim.Fog = true;
        sim.Run(VisionSystem.UpdateTicks + 1);
        var guide = new TutorialGuide(sim, 0);
        for (int k = 0; k < (int)TutorialStep.FindRival; k++) guide.Skip();
        Assert.False(guide.Update(true, true));
        var hall = Hall(sim, 1);
        Assert.Equal(Sight.Unseen, sim.Vision.At(0, hall.X + hall.Def.SizeX / 2, hall.Z + hall.Def.SizeZ / 2));
        // A scout walks up to the rival's hall.
        sim.SpawnUnit(0, "worker", hall.X - 1, hall.Z + hall.Def.SizeZ / 2);
        sim.Run(2 * VisionSystem.UpdateTicks + 1);
        Assert.NotEqual(Sight.Unseen, sim.Vision.At(0, hall.X + hall.Def.SizeX / 2, hall.Z + hall.Def.SizeZ / 2));
        Assert.True(guide.Update(true, true));
        Assert.Equal(TutorialStep.WinFight, guide.Step);
    }

    [Fact]
    public void WithoutFogTheRivalIsFoundAtOnce()
    {
        var sim = TwoStarts();
        var guide = new TutorialGuide(sim, 0);
        for (int k = 0; k < (int)TutorialStep.FindRival; k++) guide.Skip();
        Assert.True(guide.Update(true, true));
        Assert.Equal(TutorialStep.WinFight, guide.Step);
    }

    [Fact]
    public void KillsAreCountedFromTheStartAndWinningFinishesTheTutorial()
    {
        var sim = TwoStarts();
        var guide = new TutorialGuide(sim, 0);
        for (int k = 0; k < (int)TutorialStep.WinFight; k++) guide.Skip();
        Assert.Equal((0, TutorialGuide.KillGoal), guide.Progress(TutorialStep.WinFight));
        int spear = sim.SpawnUnit(0, "spearman", 80, 30);
        for (int k = 0; k < TutorialGuide.KillGoal; k++)
        {
            int victim = sim.SpawnUnit(1, "worker", 82, 30 + k);
            sim.Units.Hp[sim.Units.IndexOf(victim)] = 1;
            sim.Schedule(sim.Tick, new AttackCommand(0, new[] { spear }, victim));
            RunUntil(sim, () => !sim.Units.Exists(victim), 20 * Simulation.TicksPerSecond, "the spearman kills the worker");
        }
        Assert.True(guide.Update(true, true));
        Assert.Equal(TutorialStep.Win, guide.Step);
        Assert.False(guide.Finished);
        // Razing the rival's town hall wins the match.
        var hall = Hall(sim, 1);
        foreach (var t in hall.Def.Blocks)
            sim.Schedule(sim.Tick, new DigCommand(1, hall.X + t.X, hall.Y + t.Y, hall.Z + t.Z));
        RunUntil(sim, () => sim.Match.Over, 20 * Simulation.TicksPerSecond, "the match is won");
        Assert.Equal(0, sim.Match.Winner);
        Assert.True(guide.Update(true, true));
        Assert.True(guide.Finished);
        Assert.Equal((1, 1), guide.Progress(TutorialStep.Win));
    }

    [Fact]
    public void TheGuideOnlyReadsTheMatch()
    {
        var a = TwoStarts();
        var b = TwoStarts();
        var guide = new TutorialGuide(a, 0);
        for (int t = 0; t < 60; t++)
        {
            guide.Update(t > 10, t > 20);
            guide.Progress(guide.Step);
            a.Step();
            b.Step();
        }
        Assert.Equal(b.StateHash(), a.StateHash());
    }
}
