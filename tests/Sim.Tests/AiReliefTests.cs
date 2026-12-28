using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Computer players' relief (see <c>AiPlayer.Relief.cs</c>): a party of theirs losing a fight gets help from the soldiers at
/// home beyond the guard, formed into an army that comes round the enemy's flank (<see cref="ArmyReliefCommand"/>); the town
/// keeps its guard, and nothing goes from home while an enemy is near it.
/// </summary>
public class AiReliefTests
{
    private const int Ground = 3;
    private const int Tps = Simulation.TicksPerSecond;

    /// <summary>
    /// Player 0 (the computer player) at (20, 96) with <paramref name="mine"/> spearmen, player 1 (no orders) at (170, 96) with 30
    /// spearmen holding by its town hall, and a storehouse of player 1's at (70, 60), not far from player 0's town.
    /// </summary>
    private static (Simulation Sim, Building Store) Scene(int mine)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(192, 16, 192, Ground));
        sim.Map.Starts.Add(new StartArea(0, 20, Ground + 1, 96));
        sim.Map.Starts.Add(new StartArea(1, 170, Ground + 1, 96));
        sim.PlaceStartingBuildings();
        for (int k = 0; k < mine; k++) sim.SpawnUnit(0, "spearman", 10 + k % 10, 106 + k / 10 * 2);
        var guards = new List<int>();
        for (int k = 0; k < 30; k++) guards.Add(sim.SpawnUnit(1, "spearman", 160 + k % 10, 108 + k / 10 * 2));
        sim.Schedule(0, new StanceCommand(1, guards.ToArray(), UnitStance.Hold));
        var store = sim.Economy.PlaceFinished(1, sim.Content.Building("storehouse"), 70, 60) ?? throw new InvalidOperationException("no room");
        return (sim, store);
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

    /// <summary>Plays until its foray party is at the storehouse, then sets <paramref name="foes"/> of player 1's spearmen on it.</summary>
    private static List<int> Ambush(Simulation sim, AiPlayer ai, Building store, int foes)
    {
        Assert.True(Play(sim, ai, () => ai.ForayPartyIds.Count > 0 && ai.ForayPartyIds.Any(id => sim.Units.IndexOf(id) is var i && i >= 0
            && Math.Abs(sim.Units.X[i].FloorToInt() - 72) + Math.Abs(sim.Units.Z[i].FloorToInt() - 62) < 14), AiPlayer.ForayTicks + 90 * Tps), "the foray at the storehouse\n" + Story(ai));
        var (cx, cz) = (0, 0);
        foreach (int id in ai.ForayPartyIds) { int i = sim.Units.IndexOf(id); cx += sim.Units.X[i].FloorToInt(); cz += sim.Units.Z[i].FloorToInt(); }
        cx /= ai.ForayPartyIds.Count; cz /= ai.ForayPartyIds.Count;
        var ids = new List<int>();
        for (int k = 0; k < foes; k++) ids.Add(sim.SpawnUnit(1, "spearman", cx + 3 + k % 4, cz - 3 + k / 4));
        return ids;
    }

    [Fact]
    public void AForayPartyCaughtNearHomeIsRelievedFromHomeAndTheRivalHearsTheHorn()
    {
        var (sim, store) = Scene(30);
        var ai = new AiPlayer(0, 1, AiLevel.Hard);
        var log = new List<Command>();
        Ambush(sim, ai, store, 14);
        Assert.True(Play(sim, ai, () => ai.Reliefs > 0, 20 * Tps, log), "a relief\n" + Story(ai));
        Assert.Contains(ai.Journal, j => j.Text.StartsWith("its foray party is losing") && j.Text.Contains("to its relief"));
        Assert.True(Play(sim, ai, () => ai.ReliefArmy != 0 && sim.Armies.Get(ai.ReliefArmy) is { Relieving: true }, 5 * Tps, log), "the relief army\n" + Story(ai));
        var relief = sim.Armies.Get(ai.ReliefArmy)!;
        Assert.Contains(log, c => c is ArmyReliefCommand r && r.Army == relief.Id);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.EnemyReliefHorn && e.Player == 1 && e.Def == 0);
        // The town keeps a guard: not every soldier at home went.
        int left = 0;
        for (int i = 0; i < sim.Units.Count; i++)
            if (sim.Units.Owner[i] == 0 && sim.Units.Hp[i] > 0 && sim.Content.Units[sim.Units.Def[i]].CanAttack && !relief.Members.Contains(sim.Units.Id[i])
                && !ai.ForayPartyIds.Contains(sim.Units.Id[i]) && sim.Units.X[i].FloorToInt() < 40) left++;
        Assert.True(left >= AiPlayer.LeastGuard, $"{left} left at home");
        // It falls on them, and once it is over the relief is let go.
        Assert.True(Play(sim, ai, () => relief.Rescue == RescueStep.Striking || !relief.Relieving, 60 * Tps, log), "the strike\n" + Story(ai));
        Assert.True(Play(sim, ai, () => ai.ReliefArmy == 0, (ArmySystem.RescueSeconds + 20) * Tps, log), "the relief home\n" + Story(ai));
        Assert.Contains(log, c => c is ArmyCommand a && a.Army == -1);
    }

    [Fact]
    public void NoReliefFromHomeWhileAnEnemyIsAtTheTown()
    {
        var (sim, store) = Scene(30);
        var ai = new AiPlayer(0, 1, AiLevel.Hard);
        Ambush(sim, ai, store, 14);
        // A rival party at its town hall at the same time: those at home stay to meet it.
        for (int k = 0; k < 3; k++) sim.SpawnUnit(1, "spearman", 26 + k, 90);
        Play(sim, ai, () => ai.Reliefs > 0, 10 * Tps);
        Assert.Equal(0, ai.Reliefs);
    }

    [Fact]
    public void ClassicAndEasySendNoRelief()
    {
        foreach (var level in new[] { AiLevel.Classic, AiLevel.Easy })
        {
            var (sim, _) = Scene(30);
            var ai = new AiPlayer(0, 1, level);
            Play(sim, ai, () => false, 60 * Tps);
            Assert.Equal(0, ai.Reliefs);
        }
    }
}
