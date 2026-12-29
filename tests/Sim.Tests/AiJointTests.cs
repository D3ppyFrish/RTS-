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
    private static (Simulation Sim, AiPlayer Ai) Scene(AiLevel level, int mine, bool testMode = false, bool third = false)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(192, 16, 192, Ground));
        sim.TestMode = testMode; // to kill soldiers off (SandboxUnitsCommand)
        sim.Map.Starts.Add(new StartArea(0, 20, Ground + 1, 96));
        sim.Map.Starts.Add(new StartArea(1, 170, Ground + 1, 96));
        if (third) sim.Map.Starts.Add(new StartArea(2, 96, Ground + 1, 176)); // a second rival, off to the side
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
    public void AWaveAtAWalledTownGoesAsOneArmyThatLaysItsOwnSiege()
    {
        // Player 1's town hall walled round with barriers, a gap of 4 columns.
        (Simulation Sim, AiPlayer Ai) Walled(bool siegeArmies)
        {
            var (sim, ai) = Scene(AiLevel.Hard, 36);
            ai.SiegeArmies = siegeArmies;
            var hall = sim.Economy.TownHall(1)!;
            int x0 = hall.X - 5, z0 = hall.Z - 5, x1 = hall.MaxX + 5, z1 = hall.MaxZ + 5;
            for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
                if ((x == x0 || x == x1 || z == z0 || z == z1) && sim.Buildings.AtColumn(x, z) == null)
                    sim.Economy.PlaceFinished(1, sim.Content.Building("barrier"), x, z);
            return (sim, ai);
        }
        var (s1, a1) = Walled(true);
        Assert.True(Play(s1, a1, () => a1.JointArmies.Count > 0, 4 * 60 * Tps), Story(a1));
        Play(s1, a1, () => false, 2 * Tps);
        // One army, no feint and no host: the whole wave goes at one way in.
        var army = s1.Armies.Get(Assert.Single(a1.JointArmies))!;
        Assert.Equal(0, a1.FeintArmy);
        Assert.Null(s1.Armies.HostOf(army));
        Assert.Equal(ArmyGoal.AttackTown, army.Goal);
        Assert.True(army.Count >= AiPlayer.HardJointFrom, $"{army.Count} in the army");
        Assert.Contains(a1.Journal, j => j.Text.StartsWith("sends its wave of") && j.Text.Contains("one army to lay siege"));

        // Off, the wave goes as one wave of the classic kind, as it did before.
        var (s2, a2) = Walled(false);
        Assert.True(Play(s2, a2, () => a2.Waves > 0, 4 * 60 * Tps), Story(a2));
        Assert.False(a2.JointOut);
        Assert.Empty(s2.Armies.All);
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

    /// <summary>
    /// Enemies at the town hall call a joint attack home while it is still near home: half its soldiers or more within
    /// <see cref="AiPlayer.RecallRadius"/> columns of the town hall. One soldier of it back there (the last of an army
    /// that fell back home to heal) is not the attack being near home: the rest, across the map, fight on.
    /// </summary>
    [Fact]
    public void AJointAttackIsCalledHomeByItsSoldiersNearHomeNotByOneStraggler()
    {
        // Still by the town when a rival's soldier shows at the town hall: it comes back.
        var (sim, ai) = Scene(AiLevel.Hard, 36, testMode: true);
        Assert.True(Play(sim, ai, () => ai.JointArmies.Count == 2, 4 * 60 * Tps), Story(ai));
        var hall = sim.Economy.TownHall(0)!;
        var (hx, hz) = (hall.X + hall.Def.SizeX / 2, hall.Z + hall.Def.SizeZ / 2);
        Play(sim, ai, () => false, 2 * Tps);
        Assert.All(sim.Armies.All, a => Assert.True(IntMath.Distance(a.PosX, a.PosZ, hx, hz) <= AiPlayer.RecallRadius));
        sim.SpawnUnit(1, "spearman", hx + 8, hz + 8);
        Assert.True(Play(sim, ai, () => !ai.JointOut, 5 * Tps), Story(ai));
        Assert.Contains(ai.Journal, j => j.Text == "calls its joint attack home to help");

        // Well on its way, one army down to a soldier who is back at the town hall: the same soldier of theirs there
        // is seen to by those at home, and the attack goes on.
        (sim, ai) = Scene(AiLevel.Hard, 36, testMode: true);
        Assert.True(Play(sim, ai, () => ai.JointArmies.Count == 2, 4 * 60 * Tps), Story(ai));
        hall = sim.Economy.TownHall(0)!;
        var u = sim.Units;
        var armies = sim.Armies;
        Assert.True(Play(sim, ai, () => armies.All.All(a => IntMath.Distance(a.PosX, a.PosZ, hx, hz) > AiPlayer.RecallRadius + 16), 2 * 60 * Tps), Story(ai));
        var broken = armies.Get(ai.JointArmies.First())!;
        int straggler = broken.Members.First();
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(0, broken.Members.Skip(1).ToArray(), SandboxAction.Kill));
        bool Home() // kept by the town hall, whatever its army would have it do
        {
            int at = u.IndexOf(straggler);
            (u.X[at], u.Z[at]) = (Fix64.FromInt(hx) + Fix64.Half, Fix64.FromInt(hall.MaxZ + 3) + Fix64.Half);
            return broken.Count == 1 && IntMath.Distance(broken.PosX, broken.PosZ, hx, hz) <= AiPlayer.RecallRadius;
        }
        Assert.True(Play(sim, ai, Home, 10 * Tps), $"the straggler's army is at {broken.PosX},{broken.PosZ} with {broken.Count}");
        Assert.True(ai.JointOut, Story(ai));
        sim.SpawnUnit(1, "spearman", hx + 8, hz + 8);
        Assert.True(Play(sim, ai, () => Home() && ai.Journal.Any(j => j.Text.StartsWith("defends its town")), 5 * Tps), Story(ai));
        Play(sim, ai, () => !Home(), 10 * Tps);
        Assert.True(ai.JointOut, Story(ai));
        Assert.DoesNotContain(ai.Journal, j => j.Text == "calls its joint attack home to help");
    }

    /// <summary>
    /// Hard, with two rivals in: soldiers trained while a joint attack is out go after it only from beyond the guard the
    /// wave left at home. The guard used to be reckoned again as a share of those at home, so one more soldier trained
    /// took all but two of it out to the attack, and a counter-raid found the town empty.
    /// </summary>
    [Fact]
    public void JointReinforcementsLeaveTheGuardTheWaveLeftAtHome()
    {
        var (sim, ai) = Scene(AiLevel.Hard, 36, third: true);
        Assert.Equal(2, ai.RivalsInPlay(sim));
        Assert.True(Play(sim, ai, () => ai.JointArmies.Count >= 2, 4 * 60 * Tps), Story(ai));
        Play(sim, ai, () => false, 2 * Tps); // the armies formed
        var u = sim.Units;
        List<int> Home() => Enumerable.Range(0, u.Count).Where(i => u.Owner[i] == 0 && sim.Content.Units[u.Def[i]].Id == "spearman")
            .Select(i => u.Id[i]).Where(id => sim.Armies.Of(id) == null && !ai.ReserveIds.Contains(id)).ToList(); // the reserve is out with the attack
        int guard = Home().Count;
        Assert.True(guard > AiPlayer.LeastGuard, $"{guard} left at home");

        // One more trained: it stays with the guard, and none of the guard goes.
        sim.SpawnUnit(0, "spearman", 14, 112);
        Play(sim, ai, () => false, 20 * Tps);
        Assert.True(Home().Count >= guard + 1, $"{Home().Count} at home of a guard of {guard} and one more\n" + Story(ai));
        Assert.DoesNotContain(ai.Journal, j => j.Text.Contains("from home to army"));

        // Enough more for a group: they go, and the guard stays.
        for (int k = 0; k < AiPlayer.JoinSize; k++) sim.SpawnUnit(0, "spearman", 10 + k, 114);
        Assert.True(Play(sim, ai, () => ai.Journal.Any(j => j.Text.Contains("from home to army")), 20 * Tps), Story(ai));
        Assert.True(Home().Count >= guard, $"{Home().Count} at home of a guard of {guard}\n" + Story(ai));
    }

    /// <summary>
    /// Hard, against one rival: the guard is reckoned again as a share of those at home, so a group trained while the
    /// joint attack is out goes to it even when that takes some of the guard the wave left. Kept whole, that guard held
    /// back every soldier trained after a big wave while the wave was worn away, and Hard lost to Classic (the AI
    /// matches of seeds 4 and 5).
    /// </summary>
    [Fact]
    public void AgainstOneRivalReinforcementsMayTakeFromTheGuardTheWaveLeft()
    {
        var (sim, ai) = Scene(AiLevel.Hard, 36);
        Assert.Equal(1, ai.RivalsInPlay(sim));
        Assert.True(Play(sim, ai, () => ai.JointArmies.Count >= 2, 4 * 60 * Tps), Story(ai));
        Play(sim, ai, () => false, 2 * Tps); // the armies formed
        var u = sim.Units;
        List<int> Home() => Enumerable.Range(0, u.Count).Where(i => u.Owner[i] == 0 && sim.Content.Units[u.Def[i]].Id == "spearman")
            .Select(i => u.Id[i]).Where(id => sim.Armies.Of(id) == null).ToList();
        int guard = Home().Count;
        Assert.True(guard > AiPlayer.LeastGuard + 1, $"{guard} left at home");

        // Just enough more for a group: the group goes, and with it some of the guard, down to the share of those at home.
        for (int k = 0; k < AiPlayer.JoinSize; k++) sim.SpawnUnit(0, "spearman", 10 + k, 114);
        Assert.True(Play(sim, ai, () => ai.Journal.Any(j => j.Text.Contains("from home to army")), 20 * Tps), Story(ai));
        Play(sim, ai, () => false, 5 * Tps);
        Assert.True(Home().Count < guard, $"{Home().Count} at home of a guard of {guard}\n" + Story(ai));
        Assert.True(Home().Count >= AiPlayer.LeastGuard, $"{Home().Count} at home\n" + Story(ai));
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
