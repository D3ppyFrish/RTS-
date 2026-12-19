using System;
using System.Linq;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Boarding actions: grappling an enemy boat, crossing onto its deck, fighting there and taking it (BoatSystem.Grapple.cs).</summary>
public class GrappleTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3;

    /// <summary>Flat ground with a wide, deep river along z, from x = 20 to 44.</summary>
    private static Simulation River()
    {
        var w = TestWorlds.Flat(64, 16, 64, Ground);
        TestWorlds.Box(w, 20, 1, 0, 44, Ground, 63, BlockType.Water);
        return TestWorlds.Sim(w);
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    // Spawns units of the player and puts them aboard the boat at once.
    private static int[] Crew(Simulation sim, int player, string unit, int n, int boat)
    {
        int b = Index(sim, boat);
        var ids = Enumerable.Range(0, n).Select(_ => sim.SpawnUnit(player, unit, 10, sim.Units.Z[b].FloorToInt())).ToArray();
        foreach (int id in ids)
        {
            Assert.True(id > 0);
            sim.Units.Aboard[Index(sim, id)] = boat;
        }
        return ids;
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
    public void BoardersCrossKillTheCrewAndTakeTheShip()
    {
        var sim = River();
        int ours = sim.SpawnUnit(0, "ship", 26, 10);
        int theirs = sim.SpawnUnit(1, "ship", 38, 30);
        var boarders = Crew(sim, 0, "spearman", 4, ours);
        var crew = Crew(sim, 1, "spearman", 1, theirs);

        sim.Schedule(0, new GrappleCommand(0, new[] { ours }, theirs));
        RunUntil(sim, () => sim.Boats.GrappledTo(Index(sim, ours)) == Index(sim, theirs), 30 * Tps, "the grapples to hold");
        Assert.True(sim.Boats.Held(Index(sim, theirs)), "the enemy ship is held fast");

        RunUntil(sim, () => sim.Units.Owner[Index(sim, theirs)] == 0, 60 * Tps, "the enemy ship to be taken");
        Assert.False(sim.Units.Exists(crew[0]), "its crew fell on its deck");
        Assert.True(sim.Combat.DeckBlows > 0);
        Assert.Equal(1, sim.Boats.BoatsTaken);
        // The boarders still standing are its crew now; the grapples are cast off.
        var alive = boarders.Where(sim.Units.Exists).ToArray();
        Assert.NotEmpty(alive);
        Assert.All(alive, b => Assert.Equal(theirs, sim.Units.Aboard[Index(sim, b)]));
        sim.Step();
        Assert.NotEqual(UnitJob.Grapple, sim.Units.Job[Index(sim, ours)]);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.BoatTaken && e.Player == 0);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.BoatLost && e.Player == 1);

        // Taken, it sails for its new owner.
        sim.Schedule(sim.Tick, new MoveCommand(0, new[] { theirs }, 30, 50));
        RunUntil(sim, () => sim.Units.Z[Index(sim, theirs)].FloorToInt() == 50, 30 * Tps, "the taken ship to sail");
    }

    [Fact]
    public void AGrapplerComingUpAstemLiesAlongsideFacingTheSameWay()
    {
        var sim = River();
        // The enemy has sailed north (it faces +z); ours comes up behind it, straight astern.
        int theirs = sim.SpawnUnit(1, "fishing_boat", 32, 30);
        int t = Index(sim, theirs);
        sim.Units.FaceX[t] = Fix64.Zero;
        sim.Units.FaceZ[t] = Fix64.One;
        int ours = sim.SpawnUnit(0, "ship", 32, 10);
        sim.Schedule(0, new GrappleCommand(0, new[] { ours }, theirs));
        RunUntil(sim, () => sim.Boats.GrappledTo(Index(sim, ours)) >= 0, 30 * Tps, "the grapples to hold");
        int i = Index(sim, ours);
        Assert.InRange(Fix64.Abs(sim.Units.X[i] - sim.Units.X[t]).FloorToInt(), BoatSystem.GrappleSail - 1, BoatSystem.GrappleSail + 1);
        Assert.InRange(Fix64.Abs(sim.Units.Z[i] - sim.Units.Z[t]).FloorToInt(), 0, 2);
        Assert.Equal(sim.Units.FaceZ[t], sim.Units.FaceZ[i]);
        Assert.Equal(sim.Units.FaceX[t], sim.Units.FaceX[i]);
    }

    [Fact]
    public void OnlyMeleeFightersCrossAndNoMoreThanTheDeckHolds()
    {
        var sim = River();
        int ours = sim.SpawnUnit(0, "ship", 30, 10);
        int theirs = sim.SpawnUnit(1, "schooner", 32, 10); // 4 seats
        var spears = Crew(sim, 0, "spearman", 6, ours);
        var archers = Crew(sim, 0, "archer", 2, ours);
        Crew(sim, 1, "spearman", 4, theirs);
        sim.Schedule(0, new GrappleCommand(0, new[] { ours }, theirs));
        RunUntil(sim, () => sim.Boats.BoardersCrossed > 0, 10 * Tps, "the boarders to cross");
        sim.Step();
        Assert.Equal(4, spears.Count(s => sim.Units.Exists(s) && sim.Units.Aboard[Index(sim, s)] == theirs));
        Assert.All(archers, a => Assert.Equal(ours, sim.Units.Aboard[Index(sim, a)]));
    }

    [Fact]
    public void ABoatWithNoDeckStrikesItsColoursOnceTheGrapplesHold()
    {
        var sim = River();
        int ours = sim.SpawnUnit(0, "ship", 30, 10);
        int boat = sim.SpawnUnit(1, "fishing_boat", 33, 12);
        Crew(sim, 0, "spearman", 1, ours);
        sim.Schedule(0, new GrappleCommand(0, new[] { ours }, boat));
        RunUntil(sim, () => sim.Units.Owner[Index(sim, boat)] == 0, 15 * Tps, "the fishing boat to be taken");
        Assert.InRange(sim.Tick, BoatSystem.GrappleTicks, 15 * Tps);
    }

    [Fact]
    public void AnEmptyShipHoldsTheEnemyFastButTakesNothing()
    {
        var sim = River();
        int ours = sim.SpawnUnit(0, "ship", 30, 10);
        int boat = sim.SpawnUnit(1, "fishing_boat", 32, 10);
        sim.Schedule(0, new GrappleCommand(0, new[] { ours }, boat));
        sim.Run(BoatSystem.GrappleTicks + 5);
        Assert.True(sim.Boats.Held(Index(sim, boat)));

        // Held fast, it cannot sail away.
        sim.Schedule(sim.Tick, new MoveCommand(1, new[] { boat }, 32, 50));
        sim.Run(5 * Tps);
        Assert.Equal(1, sim.Units.Owner[Index(sim, boat)]);
        Assert.InRange(sim.Units.Z[Index(sim, boat)].FloorToInt(), 9, 11);

        // Cast off (the grappler sails away), it goes.
        sim.Schedule(sim.Tick, new MoveCommand(0, new[] { ours }, 40, 5));
        sim.Run(Tps);
        Assert.False(sim.Boats.Held(Index(sim, boat)));
        sim.Schedule(sim.Tick, new MoveCommand(1, new[] { boat }, 32, 50));
        RunUntil(sim, () => sim.Units.Z[Index(sim, boat)].FloorToInt() == 50, 30 * Tps, "the freed boat to sail");
    }

    [Fact]
    public void TheCrewHoldsWhenItIsStrongerAndTheBoardersFall()
    {
        var sim = River();
        int ours = sim.SpawnUnit(0, "ship", 30, 10);
        int theirs = sim.SpawnUnit(1, "ship", 32, 10);
        var boarders = Crew(sim, 0, "spearman", 1, ours);
        Crew(sim, 1, "spearman", 5, theirs);
        sim.Schedule(0, new GrappleCommand(0, new[] { ours }, theirs));
        RunUntil(sim, () => !sim.Units.Exists(boarders[0]), 60 * Tps, "the lone boarder to fall");
        sim.Run(Tps);
        Assert.Equal(1, sim.Units.Owner[Index(sim, theirs)]);
        Assert.Equal(0, sim.Boats.BoatsTaken);
    }

    [Fact]
    public void ItIgnoresItsOwnBoatsAndLandUnitsDoNotGrapple()
    {
        var sim = River();
        int ours = sim.SpawnUnit(0, "ship", 30, 10);
        int mine = sim.SpawnUnit(0, "fishing_boat", 33, 10);
        int spear = sim.SpawnUnit(0, "spearman", 10, 10);
        sim.Schedule(0, new GrappleCommand(0, new[] { ours, spear }, mine));
        sim.Step();
        Assert.Equal(UnitJob.None, sim.Units.Job[Index(sim, ours)]);
        int theirs = sim.SpawnUnit(1, "ship", 36, 10);
        sim.Schedule(sim.Tick, new GrappleCommand(0, new[] { ours, spear, mine }, theirs));
        sim.Step();
        Assert.Equal(UnitJob.Grapple, sim.Units.Job[Index(sim, ours)]);
        Assert.Equal(UnitJob.None, sim.Units.Job[Index(sim, spear)]);
        Assert.Equal(UnitJob.None, sim.Units.Job[Index(sim, mine)]); // no seats: it cannot grapple
    }

    [Fact]
    public void TheGrappleOrderIsLoggedAndReplays()
    {
        var log = CommandLog.Parse("rts-log 1\nseed 1\nworld 32 16 32\nticks 10\n");
        var cmd = new GrappleCommand(0, new[] { 5, 7 }, 12);
        log.Add(3, cmd);
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(cmd, back.Commands.Single().Command);
    }
}
