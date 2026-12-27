using System;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Sea watch: warships keeping station, patrolling, escorting and pulling back to a dock on their own (BoatSystem.Watch.cs).</summary>
public class SeaWatchTests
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

    private static int Col(Fix64 v) => v.FloorToInt();

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    private static void Run(Simulation sim, int ticks)
    {
        for (int t = 0; t < ticks; t++) sim.Step();
    }

    [Fact]
    public void AWarshipOnStationGoesAfterAnEnemyBoatOutOfItsSightAndComesBack()
    {
        var sim = River();
        int ours = sim.SpawnUnit(0, "schooner", 30, 10);
        // Twelve columns off: beyond the schooner's sight (11), within the watch's reach (14).
        int theirs = sim.SpawnUnit(1, "fishing_boat", 30, 22);
        Assert.True(ours > 0 && theirs > 0);

        // Left alone, it lets the boat be.
        Run(sim, 5 * Tps);
        Assert.Equal(sim.MaxHpOf(Index(sim, theirs)), sim.Units.Hp[Index(sim, theirs)]);

        sim.Schedule(sim.Tick, new SeaWatchCommand(0, new[] { ours }, SeaDuty.Station));
        sim.Step();
        Assert.Equal(SeaDuty.Station, sim.Boats.DutyOf(Index(sim, ours)));
        RunUntil(sim, () => !sim.Units.Exists(theirs), 60 * Tps, "the enemy boat to be sunk");

        // Back to its station.
        RunUntil(sim, () => Math.Abs(Col(sim.Units.Z[Index(sim, ours)]) - 10) <= 2 && sim.Units.Order[Index(sim, ours)] == UnitOrder.Idle,
            30 * Tps, "the schooner to go back to its station");
        Assert.Equal(SeaDuty.Station, sim.Boats.DutyOf(Index(sim, ours)));
    }

    /// <summary>
    /// Repelling boarders: an enemy grappling one of its side's boats counts as hitting it, so a warship on watch goes for
    /// it even when the enemy fleet round it outguns its side (it would let a plain enemy boat there be).
    /// </summary>
    [Fact]
    public void AWarshipOnWatchGoesForAnEnemyGrapplingItsSidesBoat()
    {
        var sim = River();
        int ours = sim.SpawnUnit(0, "schooner", 30, 8);
        int ship = sim.SpawnUnit(0, "ship", 34, 20);
        int grappler = sim.SpawnUnit(1, "schooner", 26, 24);
        var fleet = new[] { sim.SpawnUnit(1, "schooner", 38, 30), sim.SpawnUnit(1, "schooner", 40, 32) };
        for (int k = 0; k < 2; k++)
        {
            int b = sim.SpawnUnit(1, "spearman", 10, 24 + k);
            sim.Units.Aboard[Index(sim, b)] = grappler;
        }
        sim.Schedule(0, new SeaWatchCommand(0, new[] { ours }, SeaDuty.Station));
        Run(sim, 2 * Tps);
        // Outgunned three to one: it lets the enemy fleet be.
        Assert.Equal(0, sim.Units.Target[Index(sim, ours)]);
        Assert.False(sim.Boats.Grappling(Index(sim, grappler), 0));

        sim.Schedule(sim.Tick, new GrappleCommand(1, new[] { grappler }, ship));
        sim.Step();
        Assert.True(sim.Boats.Grappling(Index(sim, grappler), 0));
        Assert.False(sim.Boats.Grappling(Index(sim, grappler), 1), "not a threat to its own side");
        RunUntil(sim, () => sim.Units.Target[Index(sim, ours)] == grappler, 5 * Tps, "the warship to go for the grappler");
        Assert.All(fleet, id => Assert.NotEqual(id, sim.Units.Target[Index(sim, ours)]));
    }

    [Fact]
    public void APatrolOrderOnTheWaterSailsBackAndForth()
    {
        var sim = River();
        int ours = sim.SpawnUnit(0, "schooner", 30, 8);
        sim.Schedule(0, new PatrolCommand(0, new[] { ours }, 30, 50));
        sim.Step();
        Assert.Equal(SeaDuty.Patrol, sim.Boats.DutyOf(Index(sim, ours)));
        Assert.True(sim.Boats.WatchPost(Index(sim, ours), out int ax, out int az, out int bx, out int bz));
        Assert.Equal((30, 8, 30, 50), (ax, az, bx, bz));
        RunUntil(sim, () => Col(sim.Units.Z[Index(sim, ours)]) >= 49, 30 * Tps, "the schooner to reach the far end");
        RunUntil(sim, () => Col(sim.Units.Z[Index(sim, ours)]) <= 9, 30 * Tps, "the schooner to come back");
        RunUntil(sim, () => Col(sim.Units.Z[Index(sim, ours)]) >= 49, 30 * Tps, "the schooner to go out again");

        // A patrol order on land for a schooner keeps to the water nearest the click.
        sim.Schedule(sim.Tick, new PatrolCommand(0, new[] { ours }, 14, 50));
        sim.Step();
        Assert.True(sim.Boats.WatchPost(Index(sim, ours), out _, out _, out bx, out bz));
        Assert.Equal((20, 50), (bx, bz));
    }

    [Fact]
    public void AnyOtherOrderEndsTheWatchAndBoatsThatDoNotFightIgnoreIt()
    {
        var sim = River();
        int ours = sim.SpawnUnit(0, "schooner", 30, 10);
        int ship = sim.SpawnUnit(0, "ship", 34, 10);
        sim.Schedule(0, new SeaWatchCommand(0, new[] { ours, ship }, SeaDuty.Station));
        sim.Step();
        Assert.Equal(SeaDuty.Station, sim.Boats.DutyOf(Index(sim, ours)));
        Assert.Equal(SeaDuty.None, sim.Boats.DutyOf(Index(sim, ship)));
        // A stance leaves it on watch; a move ends it.
        sim.Schedule(sim.Tick, new StanceCommand(0, new[] { ours }, UnitStance.Aggressive));
        sim.Step();
        Assert.Equal(SeaDuty.Station, sim.Boats.DutyOf(Index(sim, ours)));
        sim.Schedule(sim.Tick, new MoveCommand(0, new[] { ours }, 30, 40));
        sim.Step();
        Assert.Equal(SeaDuty.None, sim.Boats.DutyOf(Index(sim, ours)));
        // So does turning it off.
        sim.Schedule(sim.Tick, new SeaWatchCommand(0, new[] { ours }, SeaDuty.Station));
        sim.Step();
        sim.Schedule(sim.Tick, new SeaWatchCommand(0, new[] { ours }, SeaDuty.None));
        sim.Step();
        Assert.Equal(SeaDuty.None, sim.Boats.DutyOf(Index(sim, ours)));
        Assert.Equal(0, sim.Boats.Watching);
    }

    [Fact]
    public void AnEscortSailsWithItsChargeAndFightsOffWhoeverAttacksIt()
    {
        var sim = River();
        int ship = sim.SpawnUnit(0, "ship", 30, 6);
        int escort = sim.SpawnUnit(0, "schooner", 34, 4);
        // A guard order on the ship makes the schooner its escort.
        sim.Schedule(0, new GuardCommand(0, new[] { escort }, ship));
        sim.Step();
        Assert.Equal(SeaDuty.Escort, sim.Boats.DutyOf(Index(sim, escort)));
        Assert.Equal(ship, sim.Boats.EscortOf(Index(sim, escort)));
        Assert.Equal(CombatOrder.Auto, sim.Units.Combat[Index(sim, escort)]);

        sim.Schedule(sim.Tick, new MoveCommand(0, new[] { ship }, 30, 40));
        RunUntil(sim, () => Col(sim.Units.Z[Index(sim, ship)]) == 40 && sim.Units.Order[Index(sim, ship)] == UnitOrder.Idle,
            30 * Tps, "the ship to get there");
        Run(sim, 3 * Tps);
        int s = Index(sim, ship), e = Index(sim, escort);
        int off = Math.Max(Math.Abs(Col(sim.Units.X[e]) - Col(sim.Units.X[s])), Math.Abs(Col(sim.Units.Z[e]) - Col(sim.Units.Z[s])));
        Assert.True(off <= BoatSystem.EscortKeep, $"the escort kept up with its charge ({off} columns off)");

        // An enemy schooner comes for the ship: the escort goes for it.
        int raider = sim.SpawnUnit(1, "schooner", 30, 54);
        sim.Schedule(sim.Tick, new AttackCommand(1, new[] { raider }, ship));
        RunUntil(sim, () => !sim.Units.Exists(raider), 60 * Tps, "the escort to sink the raider");
        Assert.True(sim.Units.Exists(ship), "the ship came through");
    }

    [Fact]
    public void ABadlyHurtWarshipPullsBackToItsDockToBeMendedThenGoesBackOnStation()
    {
        var sim = River();
        var store = sim.Economy.PlaceFinished(0, sim.Content.Building("storehouse"), 4, 4)!;
        foreach (var g in new[] { Good.Wood, Good.Planks, Good.Food }) store.Stock[(int)g] = 500;
        var dock = sim.Economy.PlaceFinished(0, sim.Content.Building("dock"), 15, 20);
        Assert.NotNull(dock);
        int ours = sim.SpawnUnit(0, "schooner", 32, 50);
        sim.Schedule(0, new SeaWatchCommand(0, new[] { ours }, SeaDuty.Station));
        sim.Step();
        int i = Index(sim, ours);
        sim.Units.Hp[i] = sim.MaxHpOf(i) * 30 / 100;

        RunUntil(sim, () => sim.Boats.PullingBack(Index(sim, ours)), 2 * BoatSystem.WatchInterval, "the schooner to pull back");
        Assert.Equal(1, sim.Boats.PullBacks);
        RunUntil(sim, () => sim.Economy.YardFor(Index(sim, ours)) == dock, 40 * Tps, "the schooner to lie at its dock");
        RunUntil(sim, () => !sim.Boats.PullingBack(Index(sim, ours)), 90 * Tps, "the schooner to be mended");
        i = Index(sim, ours);
        Assert.Equal(sim.MaxHpOf(i), sim.Units.Hp[i]);
        RunUntil(sim, () => Math.Abs(Col(sim.Units.Z[Index(sim, ours)]) - 50) <= 2, 30 * Tps, "the schooner to go back on station");
        Assert.Equal(SeaDuty.Station, sim.Boats.DutyOf(Index(sim, ours)));
    }

    [Fact]
    public void AWarshipPullingBackDoesNotStopToFight()
    {
        var sim = River();
        var store = sim.Economy.PlaceFinished(0, sim.Content.Building("storehouse"), 4, 4)!;
        foreach (var g in new[] { Good.Wood, Good.Planks }) store.Stock[(int)g] = 500;
        Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("dock"), 15, 20));
        int ours = sim.SpawnUnit(0, "schooner", 32, 50);
        sim.Schedule(0, new SeaWatchCommand(0, new[] { ours }, SeaDuty.Station));
        sim.Step();
        sim.Units.Hp[Index(sim, ours)] = 40;
        // A fishing boat right on its way home.
        int bait = sim.SpawnUnit(1, "fishing_boat", 26, 36);
        RunUntil(sim, () => Col(sim.Units.Z[Index(sim, ours)]) <= 30, 30 * Tps, "the schooner to sail past");
        Assert.Equal(sim.MaxHpOf(Index(sim, bait)), sim.Units.Hp[Index(sim, bait)]);
    }

    [Fact]
    public void AWarshipDoesNotSeekOutAFleetThatOutgunsIt()
    {
        var sim = River();
        int ours = sim.SpawnUnit(0, "schooner", 30, 10);
        // A fishing boat thirteen columns off, with three enemy schooners round it.
        int boat = sim.SpawnUnit(1, "fishing_boat", 30, 23);
        for (int k = 0; k < 3; k++) sim.SpawnUnit(1, "schooner", 34 + k * 2, 26);
        sim.Schedule(0, new SeaWatchCommand(0, new[] { ours }, SeaDuty.Station));
        Run(sim, 5 * Tps);
        int i = Index(sim, ours);
        Assert.Equal(0, sim.Units.Target[i]);
        Assert.True(Math.Abs(Col(sim.Units.Z[i]) - 10) <= 2, "it kept its station");
        Assert.Equal(sim.MaxHpOf(Index(sim, boat)), sim.Units.Hp[Index(sim, boat)]);
    }

    [Fact]
    public void AChaseThatGoesTooFarFromItsPostIsGivenUp()
    {
        var sim = River();
        int ours = sim.SpawnUnit(0, "schooner", 30, 4);
        sim.Schedule(0, new SeaWatchCommand(0, new[] { ours }, SeaDuty.Station));
        sim.Step();
        // A fishing boat it is sent after by hand runs off far away up the river.
        int boat = sim.SpawnUnit(1, "fishing_boat", 30, 16);
        sim.Units.Target[Index(sim, ours)] = boat;
        sim.Schedule(sim.Tick, new MoveCommand(1, new[] { boat }, 30, 62));
        RunUntil(sim, () => sim.Units.Target[Index(sim, ours)] == 0 && Col(sim.Units.Z[Index(sim, ours)]) <= 6, 60 * Tps,
            "the schooner to give up and come back");
        Assert.Equal(SeaDuty.Station, sim.Boats.DutyOf(Index(sim, ours)));
    }
}
