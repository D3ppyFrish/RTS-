using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Economy;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Hard hits where the enemy is weak: its waves go for the least guarded town hall, and forays for buildings away from their army.</summary>
public class AiForayTests
{
    private const int Ground = 3;
    private const int Tps = Simulation.TicksPerSecond;

    /// <summary>
    /// Player 0 (Hard) at (20, 96) with <paramref name="mine"/> spearmen, player 1 (no orders) at (170, 96) with
    /// <paramref name="theirs"/> spearmen holding by its town hall (or by the storehouse), and a storehouse of player 1's at (110, 24), far from them.
    /// </summary>
    private static (Simulation Sim, Building Store) Scene(int mine, int theirs, bool byStore = false)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(192, 16, 192, Ground));
        sim.Map.Starts.Add(new StartArea(0, 20, Ground + 1, 96));
        sim.Map.Starts.Add(new StartArea(1, 170, Ground + 1, 96));
        sim.PlaceStartingBuildings();
        for (int k = 0; k < mine; k++) sim.SpawnUnit(0, "spearman", 10 + k % 10, 106 + k / 10 * 2);
        var guards = new List<int>();
        for (int k = 0; k < theirs; k++)
            guards.Add(byStore ? sim.SpawnUnit(1, "spearman", 104 + k % 10, 34 + k / 10 * 2) : sim.SpawnUnit(1, "spearman", 160 + k % 10, 108 + k / 10 * 2));
        sim.Schedule(0, new StanceCommand(1, guards.ToArray(), Units.UnitStance.Hold));
        var store = sim.Economy.PlaceFinished(1, sim.Content.Building("storehouse"), 110, 24) ?? throw new InvalidOperationException("no room");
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

    [Fact]
    public void TooWeakForTheirTownHardSendsAForayAtABuildingAwayFromTheirArmy()
    {
        // 24 spearmen against 30: no wave; but their storehouse far from those 30 is worth knocking down.
        var (sim, store) = Scene(24, 30);
        var ai = new AiPlayer(0, 1, AiLevel.Hard);
        var log = new List<Command>();
        Assert.True(Play(sim, ai, () => ai.Forays > 0, AiPlayer.ForayTicks + 30 * Tps, log), "a foray");
        Assert.True(sim.Tick >= AiPlayer.ForayTicks, "not before its time");
        Assert.Equal(0, ai.Waves);
        Assert.Equal(store.Id, ai.ForayTarget);
        Assert.InRange(ai.ForayPartyIds.Count, AiPlayer.ForayParty, AiPlayer.ForayMost);
        Assert.Contains(ai.Journal, j => j.Text.StartsWith("sends a foray party"));

        // It knocks the storehouse down and comes home.
        int id = store.Id;
        Assert.True(Play(sim, ai, () => sim.Buildings.Get(id) == null, 3 * 60 * Tps, log), "the storehouse down");
        Assert.True(Play(sim, ai, () => ai.ForayPartyIds.Count == 0, 10 * Tps, log), "the party home");
        Assert.Contains(log, c => c is AttackBuildingCommand a && a.Building == id);
    }

    [Fact]
    public void NoForayAtABuildingItsArmyGuards()
    {
        // The same, but their soldiers stand by the storehouse: nothing there it outweighs (and a few by the town
        // hall, so that is not left unguarded either).
        var (sim, _) = Scene(24, 30, byStore: true);
        var few = new int[3];
        for (int k = 0; k < few.Length; k++) few[k] = sim.SpawnUnit(1, "spearman", 160 + k, 108);
        sim.Schedule(0, new StanceCommand(1, few, Units.UnitStance.Hold));
        var ai = new AiPlayer(0, 1, AiLevel.Hard);
        Play(sim, ai, () => ai.Forays > 0, AiPlayer.ForayTicks + 30 * Tps);
        Assert.Equal(0, ai.Forays);
    }

    [Fact]
    public void AForayGoesForATownHallNobodyGuardsAndStaysAtItPastItsTime()
    {
        // Their 30 stand by their storehouse, nobody by their town hall: the party goes for the hall, the bigger prize.
        var (sim, _) = Scene(24, 30, byStore: true);
        var hall = sim.Buildings.All.First(b => b.Owner == 1 && b.Def.Kind == BuildingKind.TownHall);
        var ai = new AiPlayer(0, 1, AiLevel.Hard);
        Assert.True(Play(sim, ai, () => ai.Forays > 0, AiPlayer.ForayTicks + 30 * Tps), "a foray");
        Assert.Equal(hall.Id, ai.ForayTarget);
        Assert.Equal(0, ai.Waves);

        // A town hall takes long to knock down: a party still hitting it when its time is up keeps at it.
        Assert.True(Play(sim, ai, () => hall.LastHitBy == 0, 2 * 60 * Tps), "the hall under attack");
        Play(sim, ai, () => ai.ForayPartyIds.Count == 0, AiPlayer.ForayGiveUpTicks);
        Assert.True(ai.ForayPartyIds.Count > 0 || sim.Buildings.Get(hall.Id) == null, string.Join("\n", ai.Journal.Select(j => j.Text)));
        Assert.DoesNotContain(ai.Journal, j => j.Text.Contains("gives up"));
    }

    [Fact]
    public void AForayNobodyStandsInTheWayOfGoesOnToAFarBuilding()
    {
        // Their 30 by their town hall; two storehouses of theirs far from them and far apart (beyond the hop).
        var (sim, store) = Scene(24, 30);
        var far = sim.Economy.PlaceFinished(1, sim.Content.Building("storehouse"), 116, 172) ?? throw new InvalidOperationException("no room");
        Assert.True((far.X - store.X) * (far.X - store.X) + (far.Z - store.Z) * (far.Z - store.Z) > AiPlayer.ForayHop * AiPlayer.ForayHop);
        var ai = new AiPlayer(0, 1, AiLevel.Hard);
        Assert.True(Play(sim, ai, () => ai.Forays > 0, AiPlayer.ForayTicks + 30 * Tps), "a foray");
        Assert.Equal(store.Id, ai.ForayTarget);

        // With the first down and nobody of theirs round it, the party goes on to the far one instead of home.
        int first = store.Id, second = far.Id;
        Assert.True(Play(sim, ai, () => sim.Buildings.Get(first) == null, 3 * 60 * Tps), "the first storehouse down");
        Assert.True(Play(sim, ai, () => ai.ForayTarget == second, 10 * Tps), string.Join("\n", ai.Journal.Select(j => j.Text)));
        Assert.True(Play(sim, ai, () => sim.Buildings.Get(second) == null, 4 * 60 * Tps), "the far storehouse down");
        Assert.DoesNotContain(ai.Journal, j => j.Text.Contains("gives up"));
    }

    [Fact]
    public void HardsWaveGoesForTheLeastGuardedTownHall()
    {
        // Their second town hall, farther off, has nobody by it: the wave goes there, not to the guarded one.
        var (sim, _) = Scene(12, 12);
        var far = sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 160, 170) ?? throw new InvalidOperationException("no room");
        var ai = new AiPlayer(0, 1, AiLevel.Hard);
        // It takes the enemy to have started with as many as it did: the rest come after.
        Play(sim, ai, () => false, Tps);
        for (int k = 0; k < 30; k++) sim.SpawnUnit(0, "spearman", 10 + k % 10, 112 + k / 10 * 2);
        Assert.True(Play(sim, ai, () => ai.Waves > 0, 4 * 60 * Tps), "a wave");
        var (fx, fz) = (far.X + far.Def.SizeX / 2, far.Z + far.Def.SizeZ / 2);
        Assert.True(ai.Journal.Any(j => j.Text.StartsWith("sends a wave") && j.Text.EndsWith($"at their TownHall at {fx},{fz}")), string.Join("\n", ai.Journal.Select(j => j.Text)));
    }
}
