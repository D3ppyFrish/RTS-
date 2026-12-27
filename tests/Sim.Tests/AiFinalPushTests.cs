using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Hard's final push (issue #597): far ahead, it stops playing for safety and goes to finish the match. Its leader says
/// so; its wave is called home only by a rival's force at a town hall, and fights on rather than falling back.
/// </summary>
public class AiFinalPushTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3;

    private static Simulation WithStarts(int size, params (int X, int Z)[] starts)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        for (int p = 0; p < starts.Length; p++) sim.Map.Starts.Add(new StartArea(p, starts[p].X, Ground + 1, starts[p].Z));
        sim.PlaceStartingBuildings();
        return sim;
    }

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

    /// <summary>A Hard player 0 (led by Bram) with a rider and 12 spearmen, then more up to the given number against player 1's town, under the fog.</summary>
    private static (Simulation Sim, AiPlayer Ai, AiPlayer[] Players) FarAhead(int spearmen, bool early = false)
    {
        var sim = WithStarts(192, (20, 96), (170, 96));
        sim.Fog = true;
        sim.TestMode = true;
        sim.SpawnUnit(0, "rider", 24, 104);
        for (int k = 0; k < 12; k++) sim.SpawnUnit(0, "spearman", 6 + k % 14, 104 + k / 14);
        var ai = new AiPlayer(0, 1, AiLevel.Hard, "bram") { JointAttacks = false };
        if (!early) ai.PushFromTick = 0;
        var players = new[] { ai };
        // It takes the enemy to have at least the army it started with: the rest come after.
        Play(sim, players, () => false, Tps);
        for (int k = 12; k < spearmen; k++) sim.SpawnUnit(0, "spearman", 6 + k % 14, 104 + k / 14);
        return (sim, ai, players);
    }

    /// <summary>
    /// Leaves only <paramref name="keep"/> of player 0's soldiers at home (those not in its wave), as if the rest had
    /// fallen: these tests are about a raid on a town with a handful at home. (The guard a wave leaves is not sent after
    /// it any more, AiJointTests.JointReinforcementsLeaveTheGuardTheWaveLeftAtHome.)
    /// </summary>
    private static void ThinHome(Simulation sim, AiPlayer ai, int keep)
    {
        var u = sim.Units;
        var gone = new List<int>();
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != 0 || ai.Wave.Contains(u.Id[i])) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (!def.CanAttack || def.Role is UnitRole.Worker or UnitRole.Trader) continue;
            if (keep > 0) keep--;
            else gone.Add(u.Id[i]);
        }
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(0, gone.ToArray(), SandboxAction.Remove));
        sim.Step();
    }

    [Fact]
    public void FarAheadHardMakesItsFinalPushAndItsLeaderSaysSo()
    {
        var (sim, ai, players) = FarAhead(AiPlayer.PushLeast + 10);
        var log = new List<Command>();
        Assert.True(Play(sim, players, () => ai.Pushing, 5 * Tps, log), "the final push to begin");
        Assert.Equal(1, ai.Pushes);
        Assert.Contains(ai.Journal, j => j.Text.EndsWith("makes its final push"));
        Play(sim, players, () => false, 2 * Tps, log);
        var said = log.OfType<LeaderSaysCommand>().Select(c => ai.Leader!.Lines[c.Line].When).ToList();
        Assert.Contains(LeaderMoment.Push, said);
    }

    [Fact]
    public void NoFinalPushBeforeItsTimeOrWithTooFewSoldiers()
    {
        // Before the twentieth minute, however far ahead.
        var (sim, ai, players) = FarAhead(AiPlayer.PushLeast + 10, early: true);
        Play(sim, players, () => false, 5 * Tps);
        Assert.False(ai.Pushing);
        // Too few soldiers for a push, though they are worth far more than a player's start.
        (sim, ai, players) = FarAhead(AiPlayer.PushLeast - 12);
        Play(sim, players, () => false, 5 * Tps);
        Assert.False(ai.Pushing);
    }

    [Fact]
    public void PushingAWaveIsCalledHomeOnlyForARivalsForceAtATownHall()
    {
        // Eight enemy spearmen at a storehouse of its own just by where the wave is: not pushing, the wave, still near
        // home, comes back for them; pushing, it goes on and leaves them to the guard and the soldiers it trains.
        foreach (bool pushing in new[] { false, true })
        {
            var (sim, ai, players) = FarAhead(AiPlayer.PushLeast + 10);
            if (!pushing) ai.PushFromTick = long.MaxValue;
            Assert.True(Play(sim, players, () => ai.Waves == 1, 3 * 60 * Tps), "the wave to set out");
            Assert.True(pushing == ai.Pushing, string.Join("\n", ai.Journal.Select(j => $"{j.Tick} {j.Text}")));
            Play(sim, players, () => false, 2 * Tps);
            ThinHome(sim, ai, 3);
            var store = sim.Economy.PlaceFinished(0, sim.Content.Building("storehouse"), 30, 140)!;
            for (int k = 0; k < 8; k++) sim.SpawnUnit(1, "spearman", store.X + k, store.MaxZ + 3);
            Play(sim, players, () => false, 3 * Tps);
            // Not pushing, all of the wave comes back, or a home party out of it when that is enough (AiTwoFrontsTests).
            Assert.Equal(pushing, ai.Wave.Count > 0 && ai.HomeParties == 0);
            Assert.Equal(!pushing, ai.Journal.Any(j => j.Text.StartsWith("calls its wave") || j.Text.Contains("of its wave home")));
        }
        // Pushing, twice that at the town hall calls it home: more than those at home can see off.
        {
            var (sim, ai, players) = FarAhead(AiPlayer.PushLeast + 10);
            Assert.True(Play(sim, players, () => ai.Waves == 1, 3 * 60 * Tps), "the wave to set out");
            Play(sim, players, () => false, 2 * Tps);
            ThinHome(sim, ai, 3);
            var hall = sim.Economy.TownHall(0)!;
            for (int k = 0; k < 16; k++) sim.SpawnUnit(1, "spearman", hall.X + k % 8, hall.MaxZ + 6 + k / 8);
            Play(sim, players, () => false, 3 * Tps);
            Assert.True(ai.Pushing);
            Assert.True(ai.Wave.Count == 0 || ai.HomeParties == 1, $"{ai.Wave.Count} out, {ai.HomeParties} home parties");
        }
    }
}
