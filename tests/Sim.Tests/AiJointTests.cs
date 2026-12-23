using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Sandbox;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Joint attacks by computer players (see <c>AiPlayer.Joint.cs</c>): a big wave from Normal up splits into armies joined
/// into a host, Hard's with a feint, which strike together; Easy never does.
/// </summary>
public class AiJointTests
{
    private const int Ground = 3;
    private const int Tps = Simulation.TicksPerSecond;

    /// <summary>
    /// Player 0 at (20, 96) with <paramref name="mine"/> spearmen (12 first, so that it takes the enemy to have started
    /// with as many, the rest a second later), player 1 (no orders) at (170, 96) with 4 spearmen holding by its town hall.
    /// </summary>
    private static (Simulation Sim, AiPlayer Ai) Scene(AiLevel level, int mine, bool testMode = false)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(192, 16, 192, Ground));
        sim.TestMode = testMode; // to kill soldiers off (SandboxUnitsCommand)
        sim.Map.Starts.Add(new StartArea(0, 20, Ground + 1, 96));
        sim.Map.Starts.Add(new StartArea(1, 170, Ground + 1, 96));
        sim.PlaceStartingBuildings();
        for (int k = 0; k < 12; k++) sim.SpawnUnit(0, "spearman", 10 + k % 10, 106 + k / 10 * 2);
        var guards = new List<int>();
        for (int k = 0; k < 4; k++) guards.Add(sim.SpawnUnit(1, "spearman", 160 + k, 108));
        sim.Schedule(0, new StanceCommand(1, guards.ToArray(), UnitStance.Hold));
        var ai = new AiPlayer(0, 1, level);
        Play(sim, ai, () => false, Tps);
        for (int k = 12; k < mine; k++) sim.SpawnUnit(0, "spearman", 10 + k % 10, 106 + k / 10 * 2);
        return (sim, ai);
    }

    private static bool Play(Simulation sim, AiPlayer ai, Func<bool> done, int maxTicks)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return true;
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        return done();
    }

    private static string Story(AiPlayer ai) => string.Join("\n", ai.Journal.Select(j => j.Text));

    [Fact]
    public void JointAttacksScaleWithTheLevel()
    {
        Assert.Equal((0, false), AiPlayer.JointPlan(AiLevel.Classic, 60));
        Assert.Equal((0, false), AiPlayer.JointPlan(AiLevel.Easy, 60));
        Assert.Equal((0, false), AiPlayer.JointPlan(AiLevel.Normal, AiPlayer.NormalJointFrom - 1));
        Assert.Equal((2, false), AiPlayer.JointPlan(AiLevel.Normal, 60));
        Assert.Equal((0, false), AiPlayer.JointPlan(AiLevel.Hard, AiPlayer.HardJointFrom - 1));
        Assert.Equal((2, false), AiPlayer.JointPlan(AiLevel.Hard, AiPlayer.HardJointFrom));
        Assert.Equal((2, true), AiPlayer.JointPlan(AiLevel.Hard, AiPlayer.FeintFrom));
        Assert.Equal((3, false), AiPlayer.JointPlan(AiLevel.Hard, AiPlayer.ThreeArmiesFrom));
    }

    [Fact]
    public void HardSplitsABigWaveIntoAHostAndAFeintThatStrikeTogether()
    {
        var (sim, ai) = Scene(AiLevel.Hard, 36);
        Assert.True(Play(sim, ai, () => ai.JointArmies.Count == 2 && ai.FeintArmy != 0, 4 * 60 * Tps), Story(ai));
        Play(sim, ai, () => false, 2 * Tps); // the goals given
        var armies = ai.JointArmies.Select(id => sim.Armies.Get(id)!).ToList();
        var feint = sim.Armies.Get(ai.FeintArmy)!;
        var host = sim.Armies.HostOf(armies[0]);
        Assert.NotNull(host);
        Assert.Equal(host!.Id, armies[1].Host);
        Assert.Equal(0, feint.Host); // the feint is on its own
        Assert.All(armies, a => Assert.Equal(ArmyGoal.AttackTown, a.Goal));
        Assert.Equal(ArmyGoal.Hold, feint.Goal);
        // Each host army has its share of the wave; the feint is the smaller.
        Assert.All(armies, a => Assert.True(a.Count > feint.Count));
        // The soldiers in the armies are no longer soldiers at home: no wave of the classic kind is out beside them.
        Assert.Empty(ai.Wave);

        // The host gets to its sides and strikes together; then the feint joins in.
        Assert.True(Play(sim, ai, () => host.Struck, 3 * 60 * Tps), Story(ai));
        Assert.True(Play(sim, ai, () => feint.Goal == ArmyGoal.AttackTown, 5 * Tps), Story(ai));
        Assert.Contains(ai.Journal, j => j.Text.StartsWith("its feint joins the attack"));
        // Their sides are apart: the two armies close in on the town from different ways.
        Assert.True(Math.Abs(armies[0].SideZ - armies[1].SideZ) + Math.Abs(armies[0].SideX - armies[1].SideX) >= 16);
    }

    [Fact]
    public void NormalSplitsABigWaveIntoTwoArmiesWithNoFeint()
    {
        var (sim, ai) = Scene(AiLevel.Normal, 40);
        Assert.True(Play(sim, ai, () => ai.JointArmies.Count == 2, 8 * 60 * Tps), Story(ai));
        Assert.Equal(0, ai.FeintArmy);
        Assert.Contains(ai.Journal, j => j.Text.StartsWith("splits its wave") && j.Text.Contains("2 armies") && !j.Text.Contains("feint"));
    }

    [Fact]
    public void EasyNeverSplitsItsWave()
    {
        var (sim, ai) = Scene(AiLevel.Easy, 40);
        Assert.True(Play(sim, ai, () => ai.Waves > 0, 8 * 60 * Tps), Story(ai));
        Assert.False(ai.JointOut);
        Assert.Empty(sim.Armies.All);
    }

    [Fact]
    public void ABeatenJointAttackComesHomeOutOfItsArmies()
    {
        var (sim, ai) = Scene(AiLevel.Hard, 36, testMode: true);
        Assert.True(Play(sim, ai, () => ai.JointArmies.Count == 2, 4 * 60 * Tps), Story(ai));
        Play(sim, ai, () => false, 2 * Tps);
        // Nearly all of them fall.
        var members = sim.Armies.All.SelectMany(a => a.Members).ToList();
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(0, members.Skip(2).ToArray(), SandboxAction.Kill));
        Assert.True(Play(sim, ai, () => !ai.JointOut, 10 * Tps), Story(ai));
        Assert.Contains(ai.Journal, j => j.Text.StartsWith("its joint attack is beaten"));
        // Out of their armies, once they stop running (a soldier running away takes no orders).
        Assert.True(Play(sim, ai, () => sim.Armies.All.Count == 0, 30 * Tps), string.Join(";", sim.Armies.All.Select(a => $"{a.Id} {a.Count} {a.Goal} {a.State}")));
    }

    [Fact]
    public void JointAttacksReplayTheSame()
    {
        ulong Run()
        {
            var (sim, ai) = Scene(AiLevel.Hard, 36);
            Play(sim, ai, () => false, 3 * 60 * Tps);
            Assert.NotEmpty(ai.JointArmies);
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }
}
