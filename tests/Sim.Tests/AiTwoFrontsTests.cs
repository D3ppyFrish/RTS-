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
/// Hard fights two rivals at once (issue #614): a raid at home that would call its wave back gets a home party out of the
/// wave instead, and the rest goes on; on a big map it clears the lairs on its way to a far rival.
/// </summary>
public class AiTwoFrontsTests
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

    private static bool Play(Simulation sim, IReadOnlyList<AiPlayer> players, Func<bool> done, int maxTicks)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return true;
            foreach (var ai in players) ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        return done();
    }

    private static int Alive(Simulation sim, int owner)
    {
        int n = 0;
        for (int i = 0; i < sim.Units.Count; i++) if (sim.Units.Owner[i] == owner && sim.Units.Hp[i] > 0) n++;
        return n;
    }

    private static string Story(AiPlayer ai) => string.Join("\n", ai.Journal.Select(j => $"{j.Tick / Tps}s {j.Text}"));

    /// <summary>A Hard player 0 with 12 spearmen at first (its starting army), then more up to the given number, its wave out at player 1.</summary>
    private static (Simulation Sim, AiPlayer Ai, AiPlayer[] Players) WaveOut(int spearmen)
    {
        var sim = WithStarts(192, (20, 96), (170, 96), (96, 176));
        sim.TestMode = true;
        for (int k = 0; k < 12; k++) sim.SpawnUnit(0, "spearman", 6 + k % 14, 104 + k / 14);
        var ai = new AiPlayer(0, 1, AiLevel.Hard, "bram") { JointAttacks = false };
        var players = new[] { ai };
        Play(sim, players, () => false, Tps);
        for (int k = 12; k < spearmen; k++) sim.SpawnUnit(0, "spearman", 6 + k % 14, 104 + k / 14);
        Assert.True(Play(sim, players, () => ai.Waves == 1 && ai.Wave.Count > 0, 2 * 60 * Tps), Story(ai));
        // Let it get well under way.
        Play(sim, players, () => false, 20 * Tps);
        ThinHome(sim, ai, 12);
        return (sim, ai, players);
    }

    /// <summary>
    /// Leaves only <paramref name="keep"/> of player 0's soldiers at home (those not out with its wave, its reserve or on their way to it), as if the rest had
    /// fallen: these tests are about a raid on a town with a handful at home. (The guard a wave leaves is not sent after
    /// it any more, AiJointTests.JointReinforcementsLeaveTheGuardTheWaveLeftAtHome.)
    /// </summary>
    private static void ThinHome(Simulation sim, AiPlayer ai, int keep)
    {
        var u = sim.Units;
        var gone = new List<int>();
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != 0 || ai.Wave.Contains(u.Id[i]) || ai.Joining.Contains(u.Id[i]) || ai.ReserveIds.Contains(u.Id[i])) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (!def.CanAttack || def.Role is UnitRole.Worker or UnitRole.Trader) continue;
            if (keep > 0) keep--;
            else gone.Add(u.Id[i]);
        }
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(0, gone.ToArray(), SandboxAction.Remove));
        sim.Step();
    }

    [Fact]
    public void ASmallRaidAtHomeGetsAHomePartyAndTheWaveGoesOn()
    {
        var (sim, ai, players) = WaveOut(70);
        int before = ai.Wave.Count;
        // A party of player 1's spearmen, more than those at home can see off, walks up to its town hall.
        for (int k = 0; k < 14; k++) sim.SpawnUnit(1, "spearman", 18 + k % 7, 85 + k / 7);
        Assert.True(Play(sim, players, () => ai.HomeParties == 1, 10 * Tps), Story(ai));
        Assert.DoesNotContain(ai.Journal, j => j.Text.StartsWith("calls its wave"));
        Assert.InRange(ai.Wave.Count, AiPlayer.HardWave, before - 3);
        Assert.NotEmpty(ai.HomePartyIds);
        // The party sees the raiders off (dead, or run off out of reach of the town), and those still out keep on to their town.
        var hall = sim.Economy.TownHall(0)!;
        bool SeenOff()
        {
            var u = sim.Units;
            for (int i = 0; i < u.Count; i++)
                if (u.Owner[i] == 1 && u.Hp[i] > 0 && u.Rout[i] == 0
                    && IntMath.Distance(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), hall.X + hall.Def.SizeX / 2, hall.Z + hall.Def.SizeZ / 2) <= 40)
                    return false;
            return true;
        }
        Assert.True(Play(sim, players, SeenOff, 60 * Tps), Story(ai));
        Assert.True(ai.Wave.Count >= AiPlayer.HardWave, Story(ai));
    }

    [Fact]
    public void ARaidTooBigForAPartyStillCallsTheWholeWaveHome()
    {
        var (sim, ai, players) = WaveOut(70);
        for (int k = 0; k < 40; k++) sim.SpawnUnit(1, "spearman", 14 + k % 20, 84 + k / 20);
        Assert.True(Play(sim, players, () => ai.Journal.Any(j => j.Text.StartsWith("calls its wave")), 10 * Tps), Story(ai));
        Assert.Equal(0, ai.HomeParties);
    }

    [Fact]
    public void OnABigMapItHuntsTheLairOnItsWayToAFarRival()
    {
        // The two towns are further apart than PressOnFar; a herd of boar lies on the way, another as near off it.
        var sim = WithStarts(720, (20, 360), (700, 360));
        for (int k = 0; k < 8; k++) sim.SpawnUnit(0, "spearman", 16 + k, 372);
        var onWay = sim.Monsters.Place(sim.Content.Unit("boar"), 320, 380) ?? throw new InvalidOperationException("no ground");
        var offWay = sim.Monsters.Place(sim.Content.Unit("boar"), 40, 640) ?? throw new InvalidOperationException("no ground");
        var ai = new AiPlayer(0, 1, AiLevel.Hard, "bram") { JointAttacks = false };
        Assert.True(Play(sim, [ai], () => ai.HuntPartyIds.Count > 0, AiPlayer.HuntTicks + 30 * Tps), Story(ai));
        Assert.Equal(onWay.Id, ai.HuntLair);
        Assert.NotEqual(offWay.Id, ai.HuntLair);
    }
}
