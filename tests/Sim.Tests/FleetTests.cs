using System;
using System.Linq;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Fleet goals (blockade, raid, support) and fleet tactics on sea watch (BoatSystem.Fleet.cs).</summary>
public class FleetTests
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

    [Fact]
    public void ABroadsideDealsMoreThanAShotOverTheBow()
    {
        var sim = River();
        int ours = sim.SpawnUnit(0, "schooner", 30, 10);
        int theirs = sim.SpawnUnit(1, "fishing_boat", 30, 15);
        int i = Index(sim, ours), t = Index(sim, theirs);
        var def = sim.Content.Units[sim.Units.Def[i]];
        // Bow on: the target dead ahead.
        (sim.Units.FaceX[i], sim.Units.FaceZ[i]) = (Fix64.Zero, Fix64.One);
        Assert.False(sim.Boats.Abeam(i, sim.Units.X[t], sim.Units.Z[t]));
        int bow = sim.Combat.Damage(i, def, t);
        // Turned beam on.
        (sim.Units.FaceX[i], sim.Units.FaceZ[i]) = (Fix64.One, Fix64.Zero);
        Assert.True(sim.Boats.Abeam(i, sim.Units.X[t], sim.Units.Z[t]));
        int beam = sim.Combat.Damage(i, def, t);
        Assert.True(beam > bow, $"broadside {beam} should beat {bow}");
        Assert.InRange(beam, bow * BoatSystem.BroadsidePercent / 100 - 1, bow * BoatSystem.BroadsidePercent / 100 + 1);
    }

    [Fact]
    public void AWarshipOnWatchTurnsItsBroadsideToWhatItShoots()
    {
        var sim = River();
        int ours = sim.SpawnUnit(0, "schooner", 30, 10);
        int theirs = sim.SpawnUnit(1, "ship", 30, 20);
        sim.Schedule(0, new SeaWatchCommand(0, new[] { ours }, SeaDuty.Station));
        RunUntil(sim, () => sim.Units.Target[Index(sim, ours)] == theirs && sim.Units.Order[Index(sim, ours)] == UnitOrder.Idle
            && sim.Boats.Abeam(Index(sim, ours), sim.Units.X[Index(sim, theirs)], sim.Units.Z[Index(sim, theirs)]),
            30 * Tps, "the schooner to lie beam on to the ship it shoots");
    }

    [Fact]
    public void ABlockadeSinksBoatsFurtherOutThanAStationAndShellsTheDocks()
    {
        var sim = River();
        var dock = sim.Economy.PlaceFinished(1, sim.Content.Building("dock"), 15, 40);
        Assert.NotNull(dock);
        int ours = sim.SpawnUnit(0, "schooner", 30, 10);
        // Sixteen columns from the blockade's water: beyond a station's reach (14), within a blockade's (18).
        int boat = sim.SpawnUnit(1, "fishing_boat", 40, 22);
        sim.Schedule(0, new SeaWatchCommand(0, new[] { ours }, SeaDuty.Blockade, 24, 40));
        sim.Step();
        int i = Index(sim, ours);
        Assert.Equal(SeaDuty.Blockade, sim.Boats.DutyOf(i));
        Assert.True(sim.Boats.WatchPost(i, out int ax, out int az, out _, out _));
        Assert.True(sim.Boats.Navigable(ax, az));
        Assert.True(Math.Abs(az - 40) <= BoatSystem.FleetReach);
        RunUntil(sim, () => !sim.Units.Exists(boat), 90 * Tps, "the fishing boat to be sunk");
        // Nothing afloat: it shells the dock.
        int hp = dock!.Health;
        RunUntil(sim, () => dock.Health < hp, 90 * Tps, "the blockade to shell the enemy dock");
        Assert.Equal(dock.Id, sim.Units.TargetBuilding[Index(sim, ours)]);
    }

    [Fact]
    public void ARaiderLeavesWarshipsBeAndGoesForBoatsThatDoNotFight()
    {
        var sim = River();
        int ours = sim.SpawnUnit(0, "schooner", 30, 4);
        int fisher = sim.SpawnUnit(1, "fishing_boat", 26, 46);
        // A battered enemy schooner, too weak to drive it off.
        int guard = sim.SpawnUnit(1, "schooner", 40, 44);
        sim.Units.Hp[Index(sim, guard)] = 40;
        sim.Schedule(0, new SeaWatchCommand(0, new[] { ours }, SeaDuty.Raid, 30, 44));
        sim.Step();
        Assert.Equal(SeaDuty.Raid, sim.Boats.DutyOf(Index(sim, ours)));
        Assert.True(sim.Boats.WatchPost(Index(sim, ours), out int ax, out int az, out int bx, out int bz));
        Assert.Equal((30, 4), (ax, az));
        Assert.Equal((30, 44), (bx, bz));
        RunUntil(sim, () => sim.Units.Target[Index(sim, ours)] != 0, 60 * Tps, "the raider to pick a target");
        Assert.Equal(fisher, sim.Units.Target[Index(sim, ours)]);
        Assert.True(sim.Units.Exists(guard));
    }

    [Fact]
    public void ARaiderRunsFromAStrongerFleetAndGoesBackLater()
    {
        var sim = River();
        int ours = sim.SpawnUnit(0, "schooner", 30, 4);
        sim.Schedule(0, new SeaWatchCommand(0, new[] { ours }, SeaDuty.Raid, 30, 44));
        sim.Step();
        // Two enemy schooners lie off the raid's spot.
        int a = sim.SpawnUnit(1, "schooner", 28, 46), b = sim.SpawnUnit(1, "schooner", 32, 46);
        Assert.True(a > 0 && b > 0);
        RunUntil(sim, () => sim.Boats.Fleeing(Index(sim, ours)), 60 * Tps, "the raider to run");
        Assert.Equal(1, sim.Boats.Flights);
        RunUntil(sim, () => Col(sim.Units.Z[Index(sim, ours)]) <= 8, 40 * Tps, "the raider to run home");
        Assert.Equal(SeaDuty.Raid, sim.Boats.DutyOf(Index(sim, ours)));
    }

    [Fact]
    public void AWarshipSupportingAnArmyShootsTheEnemiesFightingItByTheShore()
    {
        var sim = River();
        var men = Enumerable.Range(0, 3).Select(k => sim.SpawnUnit(0, "spearman", 15, 30 + k)).ToArray();
        sim.Schedule(0, new ArmyCommand(0, men, 0));
        sim.Step();
        var army = sim.Armies.Of(men[0]);
        Assert.NotNull(army);
        int ours = sim.SpawnUnit(0, "schooner", 32, 4);
        sim.Schedule(sim.Tick, new SeaWatchCommand(0, new[] { ours }, SeaDuty.Support, Unit: army!.Id));
        sim.Step();
        Assert.Equal(SeaDuty.Support, sim.Boats.DutyOf(Index(sim, ours)));
        Assert.Equal(army.Id, sim.Boats.SupportOf(Index(sim, ours)));
        // It sails to the water by the army.
        RunUntil(sim, () => Math.Abs(Col(sim.Units.Z[Index(sim, ours)]) - 31) <= 3 && Col(sim.Units.X[Index(sim, ours)]) <= 23, 40 * Tps,
            "the schooner to keep by the army");
        // An enemy comes at the army from the land: the schooner shoots it from the water.
        int foe = sim.SpawnUnit(1, "spearman", 14, 38);
        Assert.True(foe > 0);
        RunUntil(sim, () => sim.Units.Target[Index(sim, ours)] == foe, 30 * Tps, "the schooner to shoot the enemy on land");
    }

    [Fact]
    public void ASupportingWarshipKeepsStationOnceItsArmyIsGone()
    {
        var sim = River();
        int man = sim.SpawnUnit(0, "spearman", 15, 30);
        sim.Schedule(0, new ArmyCommand(0, new[] { man }, 0));
        sim.Step();
        int ours = sim.SpawnUnit(0, "schooner", 32, 4);
        sim.Schedule(sim.Tick, new SeaWatchCommand(0, new[] { ours }, SeaDuty.Support, Unit: sim.Armies.Of(man)!.Id));
        Run(sim, 2);
        sim.Schedule(sim.Tick, new ArmyCommand(0, new[] { man }, -1));
        Run(sim, BoatSystem.WatchInterval * 2);
        Assert.Equal(SeaDuty.Station, sim.Boats.DutyOf(Index(sim, ours)));
    }

    [Fact]
    public void AWarshipWithBoardersAboardTakesABoatThatCannotFightOffBoarders()
    {
        var sim = River();
        int ours = sim.SpawnUnit(0, "schooner", 30, 10);
        Crew(sim, 0, "spearman", 2, ours);
        int theirs = sim.SpawnUnit(1, "fishing_boat", 32, 22);
        sim.Schedule(0, new SeaWatchCommand(0, new[] { ours }, SeaDuty.Station));
        RunUntil(sim, () => sim.Units.Owner[Index(sim, theirs)] == 0, 60 * Tps, "the fishing boat to be taken");
        Assert.Equal(1, sim.Boats.Boardings);
        Assert.Equal(1, sim.Boats.BoatsTaken);
    }

    [Fact]
    public void AWarshipShootsRatherThanBoardsACrewTooStrongForItsBoarders()
    {
        var sim = River();
        int ours = sim.SpawnUnit(0, "schooner", 30, 10);
        Crew(sim, 0, "spearman", 1, ours);
        int theirs = sim.SpawnUnit(1, "ship", 32, 22);
        Crew(sim, 1, "spearman", 4, theirs);
        sim.Schedule(0, new SeaWatchCommand(0, new[] { ours }, SeaDuty.Station));
        RunUntil(sim, () => sim.Units.Hp[Index(sim, theirs)] < sim.MaxHpOf(Index(sim, theirs)), 60 * Tps, "the schooner to shoot the ship");
        Assert.Equal(0, sim.Boats.Boardings);
        Assert.NotEqual(UnitJob.Grapple, sim.Units.Job[Index(sim, ours)]);
    }

    [Fact]
    public void ABombardShipOnWatchStandsOffFromASchoonerInsideItsLeastRange()
    {
        var sim = River();
        int ours = sim.SpawnUnit(0, "bombard_ship", 32, 30);
        sim.Schedule(0, new SeaWatchCommand(0, new[] { ours }, SeaDuty.Station));
        sim.Step();
        // An enemy schooner right alongside: too close for the bombard.
        int theirs = sim.SpawnUnit(1, "schooner", 32, 33);
        RunUntil(sim, () => sim.Boats.StandOffs > 0, 10 * Tps, "the bombard ship to stand off");
        RunUntil(sim, () =>
        {
            int i = Index(sim, ours), t = Index(sim, theirs);
            return t < 0 || !sim.Combat.TooClose(i, sim.Content.Units[sim.Units.Def[i]], t);
        }, 20 * Tps, "the bombard ship to get clear of its least range");
    }

    [Fact]
    public void ASchoonerClosesInUnderABombardShipsGuns()
    {
        var sim = River();
        int ours = sim.SpawnUnit(0, "schooner", 32, 10);
        int theirs = sim.SpawnUnit(1, "bombard_ship", 32, 20);
        sim.Schedule(0, new SeaWatchCommand(0, new[] { ours }, SeaDuty.Station));
        var bombard = sim.Content.Units[sim.Units.Def[Index(sim, theirs)]];
        RunUntil(sim, () =>
        {
            int i = Index(sim, ours), t = Index(sim, theirs);
            return sim.Combat.TooClose(t, bombard, i);
        }, 40 * Tps, "the schooner to get inside the bombard ship's least range");
        Assert.True(sim.Boats.StandOffs > 0);
    }

    [Fact]
    public void AFleetFocusesItsFire()
    {
        var sim = River();
        int a = sim.SpawnUnit(0, "schooner", 30, 10), b = sim.SpawnUnit(0, "schooner", 34, 10);
        int near = sim.SpawnUnit(1, "ship", 30, 19), far = sim.SpawnUnit(1, "ship", 36, 19);
        Assert.True(near > 0 && far > 0);
        sim.Schedule(0, new SeaWatchCommand(0, new[] { a }, SeaDuty.Station));
        RunUntil(sim, () => sim.Units.Target[Index(sim, a)] != 0, 10 * Tps, "the first schooner to pick a target");
        int first = sim.Units.Target[Index(sim, a)];
        sim.Schedule(sim.Tick, new SeaWatchCommand(0, new[] { b }, SeaDuty.Station));
        RunUntil(sim, () => sim.Units.Target[Index(sim, b)] != 0, 10 * Tps, "the second schooner to pick a target");
        Assert.Equal(first, sim.Units.Target[Index(sim, b)]);
    }

    [Fact]
    public void FleetGoalsKeepTheSameInputsSameHash()
    {
        static ulong Play()
        {
            var sim = River();
            int a = sim.SpawnUnit(0, "schooner", 30, 4), b = sim.SpawnUnit(0, "schooner", 34, 4);
            Crew(sim, 0, "spearman", 2, a);
            sim.SpawnUnit(1, "fishing_boat", 28, 40);
            sim.SpawnUnit(1, "schooner", 36, 44);
            sim.Schedule(0, new SeaWatchCommand(0, new[] { a }, SeaDuty.Raid, 30, 42));
            sim.Schedule(0, new SeaWatchCommand(0, new[] { b }, SeaDuty.Blockade, 30, 40));
            for (int t = 0; t < 40 * Tps; t++) sim.Step();
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
