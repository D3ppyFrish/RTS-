using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Hard's reserve (see <c>AiPlayer.Reserve.cs</c>, issue #681): a big wave holds back a share of its soldiers that follows it
/// behind, goes to its relief round the enemy's flank when its fight turns, and joins it once it has won on its own.
/// </summary>
public class AiReserveTests
{
    private const int Ground = 3;
    private const int Tps = Simulation.TicksPerSecond;

    /// <summary>
    /// Player 0 at (20, 96) with <paramref name="mine"/> spearmen (12 first, the rest a second later), player 1 (no orders) at
    /// (170, 96) with 4 spearmen holding by its town hall. Without <paramref name="joint"/> attacks its wave goes as a single wave
    /// (as one too small to split does: on the default map a wave big enough to set out is mostly split).
    /// </summary>
    private static (Simulation Sim, AiPlayer Ai) Scene(AiLevel level, int mine, bool joint = false)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(192, 16, 192, Ground));
        sim.TestMode = true; // for KnockDownTheirHall
        sim.Map.Starts.Add(new StartArea(0, 20, Ground + 1, 96));
        sim.Map.Starts.Add(new StartArea(1, 170, Ground + 1, 96));
        sim.PlaceStartingBuildings();
        for (int k = 0; k < 12; k++) sim.SpawnUnit(0, "spearman", 10 + k % 10, 106 + k / 10 * 2);
        var guards = new List<int>();
        for (int k = 0; k < 4; k++) guards.Add(sim.SpawnUnit(1, "spearman", 160 + k, 108));
        sim.Schedule(0, new StanceCommand(1, guards.ToArray(), UnitStance.Hold));
        var ai = new AiPlayer(0, 1, level) { JointAttacks = joint };
        Play(sim, ai, () => false, Tps);
        for (int k = 12; k < mine; k++) sim.SpawnUnit(0, "spearman", 10 + k % 10, 106 + k / 10 * 2);
        return (sim, ai);
    }

    private static bool Play(Simulation sim, AiPlayer ai, Func<bool> done, int maxTicks, List<Command>? log = null)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return true;
            ai.Think(sim, c =>
            {
                log?.Add(c);
                sim.Schedule(sim.Tick, c);
            });
            sim.Step();
        }
        return done();
    }

    private static string Story(AiPlayer ai) => string.Join("\n", ai.Journal.Select(j => j.Text));

    private static (int X, int Z) Middle(Simulation sim, IEnumerable<int> ids)
    {
        long x = 0, z = 0;
        int n = 0;
        foreach (int id in ids)
        {
            int i = sim.Units.IndexOf(id);
            if (i < 0) continue;
            x += sim.Units.X[i].FloorToInt();
            z += sim.Units.Z[i].FloorToInt();
            n++;
        }
        return n == 0 ? (0, 0) : ((int)(x / n), (int)(z / n));
    }

    [Fact]
    public void AHardSingleWaveHoldsBackAReserveThatFollowsBehindIt()
    {
        var (sim, ai) = Scene(AiLevel.Hard, 30);
        Assert.True(Play(sim, ai, () => ai.Wave.Count > 0, 4 * 60 * Tps), Story(ai));
        Assert.Empty(ai.JointArmies);
        int n = ai.ReserveIds.Count;
        Assert.True(n >= AiPlayer.LeastReserve, Story(ai));
        Assert.Equal(1, ai.Reserves);
        Assert.Empty(ai.ReserveIds.Intersect(ai.Wave));
        Assert.True(n * 100 <= (n + ai.Wave.Count) * 30, $"{n} of {n + ai.Wave.Count}");
        // Out on the march it is behind the wave (toward home), and keeps near the way it goes.
        Assert.True(Play(sim, ai, () => Middle(sim, ai.Wave).X >= 80, 2 * 60 * Tps), Story(ai));
        Play(sim, ai, () => false, 8 * Tps);
        var (wx, _) = Middle(sim, ai.Wave);
        var (rx, _) = Middle(sim, ai.ReserveIds);
        Assert.Equal(n, ai.ReserveIds.Count);
        Assert.InRange(wx - rx, 12, AiPlayer.ReserveTrail + 24);
    }

    [Fact]
    public void TheReserveJoinsAWaveThatWinsOnItsOwn()
    {
        var (sim, ai) = Scene(AiLevel.Hard, 30);
        Assert.True(Play(sim, ai, () => ai.ReserveIds.Count > 0, 4 * 60 * Tps), Story(ai));
        var reserve = ai.ReserveIds.ToList();
        // Four holding spearmen are no match for it: once the wave is at their town hall with nobody left round it, there is no
        // flank to fall on, and the reserve walks up and joins it.
        Assert.True(Play(sim, ai, () => ai.ReserveIds.Count == 0, 4 * 60 * Tps), Story(ai));
        Assert.Contains(ai.Journal, j => j.Text.Contains("its reserve of") && j.Text.Contains("joins it"));
        Assert.Equal(0, ai.Reliefs);
        // They walk up to the wave and are part of it.
        Assert.True(Play(sim, ai, () => reserve.Where(sim.Units.Exists).All(ai.Wave.Contains), 60 * Tps), Story(ai));
    }

    [Fact]
    public void TheReserveJoinsAWaveOnceTheBuildingItWasSentAtHasFallen()
    {
        var (sim, ai) = Scene(AiLevel.Hard, 30);
        // A second town of theirs away from the first, so that the match goes on once the first town hall falls.
        Assert.NotNull(sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 176, 176));
        Assert.True(Play(sim, ai, () => ai.ReserveIds.Count > 0, 4 * 60 * Tps), Story(ai));
        // Still out on the march, far from it: its town hall knocked down (as if by someone else), and the reserve joins.
        Assert.True(Play(sim, ai, () => Middle(sim, ai.Wave).X >= 80, 2 * 60 * Tps), Story(ai));
        Assert.NotEmpty(ai.ReserveIds);
        KnockDownTheirHall(sim, (176, 176));
        Assert.True(Play(sim, ai, () => ai.ReserveIds.Count == 0, 10 * Tps), Story(ai));
        Assert.Contains(ai.Journal, j => j.Text.Contains("has won at") && j.Text.Contains("joins it"));
    }

    /// <summary>The town hall of player 1's nearest the spot falls at once (test mode's damage; the scene is in test mode).</summary>
    private static void KnockDownTheirHall(Simulation sim, (int X, int Z) near)
    {
        var hall = sim.Buildings.All.Where(b => b.Owner == 1 && b.Def.Id == "town_hall")
            .OrderBy(b => (b.X - near.X) * (b.X - near.X) + (b.Z - near.Z) * (b.Z - near.Z)).First();
        sim.Schedule(sim.Tick, new SandboxDamageCommand(0, hall.X + hall.Def.SizeX / 2, hall.Z + hall.Def.SizeZ / 2, 1_000_000));
        sim.Step();
        Assert.Null(sim.Buildings.Get(hall.Id));
    }

    [Fact]
    public void TheReserveGoesRoundTheFlankWhenTheWavesFightTurns()
    {
        var (sim, ai) = Scene(AiLevel.Hard, 30);
        var log = new List<Command>();
        Assert.True(Play(sim, ai, () => ai.Wave.Count > 0 && Middle(sim, ai.Wave).X >= 90, 6 * 60 * Tps, log), Story(ai));
        var reserve = ai.ReserveIds.ToList();
        Assert.NotEmpty(reserve);
        // Rival soldiers fall on the wave, a match for it: more than it can surely beat, not so many that it falls back.
        var (wx, wz) = Middle(sim, ai.Wave);
        int foes = ai.Wave.Count * 11 / 10 + 1;
        for (int k = 0; k < foes; k++) sim.SpawnUnit(1, "spearman", wx + 4 + k % 4, wz - 4 + k / 4 * 2);
        Assert.True(Play(sim, ai, () => ai.Reliefs > 0, 10 * Tps, log), Story(ai));
        Assert.Contains(ai.Journal, j => j.Text.StartsWith("its wave is losing") && j.Text.Contains("(its reserve among them)"));
        Assert.Empty(ai.ReserveIds);
        Assert.True(Play(sim, ai, () => ai.ReliefArmy != 0, 3 * Tps, log), Story(ai));
        var relief = sim.Armies.Get(ai.ReliefArmy)!;
        Assert.Contains(log, c => c is ArmyReliefCommand r && r.Army == relief.Id);
        Assert.True(reserve.Where(sim.Units.Exists).All(relief.Members.Contains), Story(ai));
        // The side it falls on hears it coming.
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.EnemyReliefHorn && e.Player == 1 && e.Def == 0);
    }

    [Fact]
    public void TheReserveGoesInWhenTheWaveIsWornDownNearItsGoalByWhatItDoesNotSee()
    {
        var (sim, ai) = Scene(AiLevel.Hard, 30);
        Assert.True(Play(sim, ai, () => ai.Wave.Count > 0 && Middle(sim, ai.Wave).X >= 100, 6 * 60 * Tps), Story(ai));
        var reserve = ai.ReserveIds.ToList();
        Assert.NotEmpty(reserve);
        Play(sim, ai, () => false, 2 * Tps);
        Assert.Equal(0, ai.Reliefs);
        // A third of the wave lost to nothing it sees (as to towers, or shooters out of sight): no fight calls the reserve,
        // but the wave worn down this near its goal does.
        var lost = ai.Wave.Take(ai.Wave.Count / 3).ToArray();
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(0, lost, SandboxAction.Remove));
        Assert.True(Play(sim, ai, () => ai.Reliefs > 0, 10 * Tps), Story(ai));
        Assert.Contains(ai.Journal, j => j.Text.StartsWith("its wave is losing") && j.Text.Contains("(its reserve among them)"));
        Assert.Empty(ai.ReserveIds);
    }

    [Fact]
    public void OnlyHardHoldsAReserve()
    {
        var (sim, ai) = Scene(AiLevel.Normal, 30);
        Play(sim, ai, () => ai.Wave.Count > 0, 4 * 60 * Tps);
        Assert.Empty(ai.ReserveIds);
        Assert.Equal(0, ai.Reserves);
    }

    [Fact]
    public void AJointAttackHoldsBackAReserveThatFollowsItAndJoinsItOnceItHasWon()
    {
        // A wave big enough to split: its reserve is taken out first, the rest goes as the joint attack's armies.
        var (sim, ai) = Scene(AiLevel.Hard, 36, joint: true);
        Assert.NotNull(sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 176, 176)); // a second town: the match goes on after the first falls
        Assert.True(Play(sim, ai, () => ai.JointArmies.Count > 0, 4 * 60 * Tps), Story(ai));
        Assert.Equal(1, ai.Reserves);
        var reserve = ai.ReserveIds.ToList();
        Assert.InRange(reserve.Count, AiPlayer.LeastReserve, 36 * 30 / 100);
        foreach (int a in ai.JointArmies)
            Assert.DoesNotContain(sim.Armies.Get(a)!.Members, reserve.Contains);
        // It follows the joint attack's soldiers, behind them.
        int Lead()
        {
            var ids = ai.JointArmies.SelectMany(a => sim.Armies.Get(a)?.Members ?? Enumerable.Empty<int>()).ToList();
            return ids.Count == 0 ? 0 : Middle(sim, ids).X;
        }
        Assert.True(Play(sim, ai, () => Lead() >= 80, 3 * 60 * Tps), Story(ai));
        Play(sim, ai, () => false, 5 * Tps);
        Assert.True(Lead() - Middle(sim, reserve).X >= 12, $"{Lead()} and {Middle(sim, reserve).X}\n{Story(ai)}");
        // Four holding spearmen are no match for it: at their town hall with nobody left round it, the reserve joins its host's first army.
        Assert.True(Play(sim, ai, () => Lead() >= 150, 3 * 60 * Tps), Story(ai));
        Assert.True(Play(sim, ai, () => ai.Journal.Any(j => j.Text.Contains("joins it")), 3 * 60 * Tps), Story(ai));
        Assert.Empty(ai.ReserveIds);
        Assert.Contains(sim.Armies.Get(ai.JointArmies[0])!.Members, reserve.Contains);
    }

    [Fact]
    public void AHardWaveThatGetsNoNearerForMinutesGivesUpAndComesHome()
    {
        var (sim, ai) = Scene(AiLevel.Hard, 30);
        // A sheer ring of rock round their town, 6 high and no way through: the wave can walk no nearer than its foot.
        for (int x = 130; x < 192; x++)
        for (int z = 56; z <= 136; z++)
        {
            int d = Math.Max(Math.Abs(x - 170), Math.Abs(z - 96));
            if (d is >= 36 and <= 38)
                for (int y = Ground + 1; y <= Ground + 6; y++) sim.World.Set(x, y, z, BlockType.Stone);
        }
        Assert.True(Play(sim, ai, () => ai.Wave.Count > 0, 4 * 60 * Tps), Story(ai));
        Assert.True(Play(sim, ai, () => ai.Journal.Any(j => j.Text.Contains("has got no nearer")), AiPlayer.WaveStuckTicks + 4 * 60 * Tps), Story(ai));
        Assert.Contains(ai.Journal, j => j.Text.Contains("gives up and comes home"));
        Assert.Empty(ai.Wave);
    }
}
