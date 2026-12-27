using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Swapping out the wounded (see "Swapping out the wounded" under Armies in docs/rules.md, <c>ArmySystem.Rotation.cs</c>).</summary>
public class ArmyRotationTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3;
    private const int Stand = Ground + 1;
    private const int Me = 0;
    private const int Foes = 1;

    private static void Steps(Simulation sim, int n)
    {
        for (int t = 0; t < n; t++) sim.Step();
    }

    private static void Wound(Simulation sim, int id, int percent)
    {
        int i = sim.Units.IndexOf(id);
        sim.Units.Hp[i] = Math.Max(1, sim.MaxHpOf(i) * percent / 100);
    }

    /// <summary>
    /// Our army holding (28, 20): a spearman at the front fighting an enemy spearman that holds its ground at (31, 20), and
    /// <paramref name="reserves"/> fresh spearmen just come up behind (out of the fight: too far back to see the enemy yet).
    /// </summary>
    private static (Simulation Sim, Army Army, int Front, int[] Fresh, int Foe) Line(int reserves = 1, bool healer = false)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.Fog = false;
        int front = sim.SpawnUnit(Me, "spearman", 30, 20, Stand);
        var ids = new List<int> { front };
        if (healer) ids.Add(sim.SpawnUnit(Me, "healer", 21, 20, Stand));
        int foe = sim.SpawnUnit(Foes, "spearman", 31, 20, Stand);
        sim.Schedule(sim.Tick, new StanceCommand(Foes, new[] { foe }, UnitStance.Hold));
        // The enemy is all but unkillable, so the fight lasts.
        sim.Units.Hp[sim.Units.IndexOf(foe)] = 100000;
        sim.Schedule(sim.Tick, new ArmyCommand(Me, ids.ToArray(), 0));
        Steps(sim, 1);
        var army = Assert.Single(sim.Armies.All);
        // It stands its ground however the odds look (the enemy is all but unkillable).
        sim.Schedule(sim.Tick, new ArmySenseCommand(Me, army.Id, false));
        sim.Schedule(sim.Tick, new ArmyGoalCommand(Me, army.Id, ArmyGoal.Hold, 28, 20, 0, 0));
        Steps(sim, 2 * Tps);
        var fresh = Enumerable.Range(0, reserves).Select(k => sim.SpawnUnit(Me, "spearman", 22, 20 + k, Stand)).ToArray();
        if (fresh.Length > 0) sim.Schedule(sim.Tick, new ArmyCommand(Me, fresh, army.Id));
        Steps(sim, 1);
        return (sim, army, front, fresh, foe);
    }

    /// <summary>Keeps the front soldier at <paramref name="percent"/> while it fights, for up to <paramref name="ticks"/>, until it steps back.</summary>
    private static void HurtUntilSwapped(Simulation sim, Army army, int front, int percent, int ticks)
    {
        for (int t = 0; t < ticks && army.Resting(front) == RestKind.None; t++)
        {
            Wound(sim, front, percent);
            sim.Step();
        }
    }

    [Fact]
    public void AWoundedSoldierAtTheFrontChangesPlacesWithAFreshOne()
    {
        var (sim, army, front, fresh, foe) = Line();
        var u = sim.Units;
        Assert.NotEqual(0L, u.LastFight[u.IndexOf(front)]); // in the fight
        HurtUntilSwapped(sim, army, front, 45, 3 * Tps);
        Assert.Equal(RestKind.Breather, army.Resting(front));
        Assert.Equal(1, army.Swaps);
        Assert.Equal(1, army.RestingCount);
        int f = u.IndexOf(fresh[0]);
        Assert.Equal(foe, u.Target[f]);
        Steps(sim, 3 * Tps);
        int i = u.IndexOf(front);
        Assert.True(u.X[i] <= Fix64.FromInt(26), "it stepped back behind the line");
        Assert.True(u.SteppedBack[i], "and waits there");
        f = u.IndexOf(fresh[0]);
        Assert.True(u.X[f] >= Fix64.FromInt(29), "the fresh one took its place");
        Assert.False(army.Healing(front), "it is not sent home: it is only resting");
    }

    [Fact]
    public void ARestedSoldierGoesBackIntoTheLine()
    {
        var (sim, army, front, _, _) = Line();
        HurtUntilSwapped(sim, army, front, 45, 3 * Tps);
        Assert.Equal(RestKind.Breather, army.Resting(front));
        Steps(sim, ArmySystem.BreatherTicks + 2 * Tps);
        Assert.Equal(RestKind.None, army.Resting(front));
        // Not straight back out again: it has its turn in the line first.
        Assert.False(sim.Units.SteppedBack[sim.Units.IndexOf(front)]);
        Assert.Equal(1, army.Swaps);
    }

    [Fact]
    public void WithAHealerInSightTheWoundedRestsBehindIt()
    {
        var (sim, army, front, _, _) = Line(healer: true);
        HurtUntilSwapped(sim, army, front, 45, 3 * Tps);
        Assert.Equal(RestKind.Healer, army.Resting(front));
        Steps(sim, 4 * Tps);
        var u = sim.Units;
        int i = u.IndexOf(front);
        int h = u.IndexOf(army.Members.First(id => sim.Content.Units[u.Def[u.IndexOf(id)]].Heal > 0));
        Fix64 dx = u.X[i] - u.X[h], dz = u.Z[i] - u.Z[h];
        Assert.True(dx * dx + dz * dz <= Fix64.FromInt(16), "by its healer");
    }

    [Fact]
    public void WithNoFreshSoldierNobodyStepsBack()
    {
        var (sim, army, front, fresh, _) = Line();
        Wound(sim, fresh[0], 60); // hurt too: not fresh enough to take its place
        HurtUntilSwapped(sim, army, front, 45, 3 * Tps);
        Assert.Equal(RestKind.None, army.Resting(front));
        Assert.Equal(0, army.Swaps);
    }

    [Fact]
    public void ThePlayerCanTurnItOff()
    {
        var (sim, army, front, _, _) = Line();
        Assert.True(army.Rotates, "on for a new army");
        sim.Schedule(sim.Tick, new ArmyRotateCommand(Me, army.Id, false));
        Steps(sim, 1);
        Assert.False(army.Rotates);
        HurtUntilSwapped(sim, army, front, 45, 3 * Tps);
        Assert.Equal(RestKind.None, army.Resting(front));
        // A rival cannot turn it off for us.
        sim.Schedule(sim.Tick, new ArmyRotateCommand(Foes, army.Id, true));
        Steps(sim, 1);
        Assert.False(army.Rotates);
    }

    [Fact]
    public void TurningItOffSendsTheRestingBackAtOnce()
    {
        var (sim, army, front, _, _) = Line();
        HurtUntilSwapped(sim, army, front, 45, 3 * Tps);
        Assert.NotEqual(RestKind.None, army.Resting(front));
        sim.Schedule(sim.Tick, new ArmyRotateCommand(Me, army.Id, false));
        Steps(sim, 1);
        Assert.Equal(RestKind.None, army.Resting(front));
        Assert.False(sim.Units.SteppedBack[sim.Units.IndexOf(front)]);
    }

    [Fact]
    public void ABadlyHurtSoldierStillLeavesToHealAsBefore()
    {
        var (sim, army, front, _, _) = Line();
        HurtUntilSwapped(sim, army, front, 25, 2 * Tps);
        Assert.Equal(RestKind.None, army.Resting(front));
    }

    [Fact]
    public void TheCommandGoesIntoTheLogAndBack()
    {
        var log = CommandLog.Parse("rts-log 1\nseed 1\nworld 32 16 32\nticks 20\n12 army-rotate 1 7 off\n");
        Assert.Equal(new ArmyRotateCommand(1, 7, false), log.Commands[0].Command);
        Assert.Contains("12 army-rotate 1 7 off", log.ToString());
    }

    [Fact]
    public void SteppingBackGoesIntoTheLogAndBack()
    {
        var log = CommandLog.Parse("rts-log 1\nseed 1\nworld 32 16 32\nticks 20\n12 step-back 1 on 4,9\n");
        var c = Assert.IsType<StepBackCommand>(log.Commands[0].Command);
        Assert.Equal((1, true), (c.PlayerId, c.On));
        Assert.Equal(new[] { 4, 9 }, c.Ids);
        Assert.Contains("12 step-back 1 on 4,9", log.ToString());
    }

    [Fact]
    public void SteppingBackMarksOnlyTheSoldiersOwn()
    {
        var (sim, _, front, _, _) = Line();
        int i = sim.Units.IndexOf(front);
        sim.Schedule(sim.Tick, new StepBackCommand(Me + 1, new[] { front }, true));
        Steps(sim, 1);
        Assert.False(sim.Units.SteppedBack[i]);
        sim.Schedule(sim.Tick, new StepBackCommand(Me, new[] { front }, true));
        Steps(sim, 1);
        Assert.True(sim.Units.SteppedBack[i]);
    }
}
