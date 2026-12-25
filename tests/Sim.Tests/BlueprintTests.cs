using System;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Town blueprints: part of a town saved, laid out again turned as wanted and built in order as goods come in.</summary>
public class BlueprintTests
{
    private const int Ground = 3;

    private static Simulation Flat(int size = 96) => TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    private static Building Hall(Simulation sim, int wood = 0, int stone = 0)
    {
        var hall = Place(sim, 0, "town_hall", 10, 10);
        for (int g = 0; g < hall.Stock.Length; g++) hall.Stock[g] = 0;
        hall.Stock[(int)Good.Wood] = wood;
        hall.Stock[(int)Good.Stone] = stone;
        return hall;
    }

    private static Blueprint Row() => Blueprint.Parse("Row", "house:0:0,house:5:0,well:2:5");

    private static void Run(Simulation sim, int ticks)
    {
        for (int t = 0; t < ticks; t++) sim.Step();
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
    public void ABlueprintIsKeptFromItsCornerAndReadBackFromItsText()
    {
        var bp = Blueprint.Parse("  my   row!! ", "house:10:4,house:15:4,well:12:9");
        Assert.Equal("my row", bp.Name);
        Assert.Equal(new BlueprintPiece("house", 0, 0), bp.Pieces[0]);
        Assert.Equal(new BlueprintPiece("well", 2, 5), bp.Pieces[2]);
        Assert.Equal(bp, Blueprint.Parse(bp.Name, bp.PiecesText()));
        Assert.Throws<FormatException>(() => Blueprint.Parse("x", "house:1"));
    }

    [Fact]
    public void ABlueprintIsSavedFromBuildingsAsEveryonesBuildings()
    {
        var sim = Flat();
        sim.SetFaction(0, "elves");
        var a = Place(sim, 0, "house", 40, 40);
        var b = Place(sim, 0, "house", 45, 40);
        var wall = Place(sim, 0, sim.Economy.Faction(0).Own(sim.Content.Building("barrier")).Id, 40, 46);
        var bp = Blueprint.Of("Saved", new[] { a, b, wall }, sim.Content);
        Assert.NotNull(bp);
        Assert.Contains(new BlueprintPiece("barrier", 0, 6), bp!.Pieces);
        Assert.Contains(new BlueprintPiece("house", 5, 0), bp.Pieces);
    }

    [Fact]
    public void TurningABlueprintTurnsWhereItsBuildingsGo()
    {
        var sim = Flat();
        Hall(sim);
        var bp = Blueprint.Parse("Line", "house:0:0,house:5:0");
        var flat = sim.Economy.LayOut(0, bp, 50, 50, 0);
        var turned = sim.Economy.LayOut(0, bp, 50, 50, 1);
        Assert.All(flat.Concat(turned), s => Assert.True(s.Fits));
        // Unturned the houses sit side by side along x; turned a quarter they stand one behind the other along z.
        Assert.Equal(flat[0].Z, flat[1].Z);
        Assert.Equal(turned[0].X, turned[1].X);
        Assert.Equal(5, Math.Abs(turned[0].Z - turned[1].Z));
        // Four turns bring it back.
        var round = sim.Economy.LayOut(0, bp, 50, 50, 4);
        Assert.Equal(flat.Select(s => (s.X, s.Z)), round.Select(s => (s.X, s.Z)));
    }

    [Fact]
    public void ABlueprintIsPlannedAndStartedInOrderAsTheGoodsComeIn()
    {
        var sim = Flat();
        var hall = Hall(sim);
        sim.Schedule(0, new BlueprintCommand(0, Array.Empty<int>(), Row(), 50, 50));
        sim.Step();
        var mine = sim.Buildings.All.Where(b => b.Blueprint != 0).ToList();
        Assert.Equal(3, mine.Count);
        Assert.All(mine, b => Assert.Equal(BuildingState.Planned, b.State));
        Assert.Single(sim.Economy.Blueprints);
        // The houses come before the well; with wood for one house only one is started.
        hall.Stock[(int)Good.Wood] = 30; // one house
        Run(sim, EconomySystem.BlueprintTicks + 1);
        var started = mine.Where(b => !b.Planned).ToList();
        Assert.Single(started);
        Assert.Equal("house", started[0].Def.Id);
        // Then the rest as goods come.
        hall.Stock[(int)Good.Wood] = 500;
        hall.Stock[(int)Good.Stone] = 500;
        Run(sim, EconomySystem.BlueprintTicks * 2);
        Assert.Equal(2, mine.Count(b => !b.Planned)); // at most two going up at once
        Assert.Contains(mine, b => b.Def.Id == "well" && b.Planned);
    }

    [Fact]
    public void ABlueprintsBuildingsGoUpOneAfterAnotherWithTheWorkersSent()
    {
        var sim = Flat();
        var hall = Hall(sim, wood: 500, stone: 500);
        hall.Stock[(int)Good.Food] = 500;
        int w1 = sim.SpawnUnit(0, "worker", 30, 30), w2 = sim.SpawnUnit(0, "worker", 31, 30);
        sim.Schedule(0, new BlueprintCommand(0, new[] { w1, w2 }, Row(), 40, 40));
        sim.Step();
        var mine = sim.Buildings.All.Where(b => b.Blueprint != 0).ToList();
        RunUntil(sim, () => mine.All(b => b.Active), 200 * Simulation.TicksPerSecond, "the blueprint built");
        Run(sim, EconomySystem.BlueprintTicks);
        Assert.Empty(sim.Economy.Blueprints);
    }

    [Fact]
    public void WhatDoesNotFitIsLeftOutAndSaysWhy()
    {
        var sim = Flat();
        Hall(sim);
        // A town hall in the way of the second house.
        Place(sim, 1, "town_hall", 56, 46);
        var spots = sim.Economy.LayOut(0, Blueprint.Parse("Line", "house:0:0,house:5:0,house:10:0"), 52, 48, 0);
        Assert.True(spots[0].Fits);
        Assert.Contains(spots, s => !s.Fits && s.Result == PlaceResult.Crowded);
        // Off the edge of the map.
        var off = sim.Economy.LayOut(0, Row(), 94, 50, 0);
        Assert.Contains(off, s => s.Result == PlaceResult.OutOfBounds);
        sim.Schedule(0, new BlueprintCommand(0, Array.Empty<int>(), Blueprint.Parse("Line", "house:0:0,house:5:0,house:10:0"), 52, 48));
        sim.Step();
        Assert.Equal(spots.Count(s => s.Fits), sim.Buildings.All.Count(b => b.Blueprint != 0));
    }

    [Fact]
    public void ABuildingIsShiftedALittleToFitUnevenGround()
    {
        var sim = Flat();
        Hall(sim);
        // A rock in the way of the house's spot.
        var spots0 = sim.Economy.LayOut(0, Blueprint.Parse("One", "house:0:0"), 60, 60, 0);
        var s0 = spots0[0];
        sim.World.Set(s0.X + 1, Ground + 1, s0.Z + 1, BlockType.Stone);
        sim.World.Set(s0.X + 1, Ground + 2, s0.Z + 1, BlockType.Stone);
        var spot = sim.Economy.LayOut(0, Blueprint.Parse("One", "house:0:0"), 60, 60, 0)[0];
        Assert.True(spot.Fits);
        Assert.True(spot.Shifted);
        Assert.NotEqual((s0.X, s0.Z), (spot.X, spot.Z));
    }

    [Fact]
    public void ABuildingNotYetResearchedIsPlannedToWait()
    {
        var sim = Flat();
        Hall(sim, wood: 500, stone: 500);
        var farm = sim.Content.Building("farm");
        Assert.False(sim.Economy.Unlocked(0, farm));
        sim.Schedule(0, new BlueprintCommand(0, Array.Empty<int>(), Blueprint.Parse("Fields", "storehouse:7:0,farm:0:0"), 50, 50));
        sim.Step();
        Run(sim, EconomySystem.BlueprintTicks);
        var plan = Assert.Single(sim.Buildings.All, b => b.Def.Id == "farm");
        Assert.True(plan.Planned);
        Assert.Contains(sim.Buildings.All, b => b.Def.Id == "storehouse" && !b.Planned);
    }

    [Fact]
    public void CancellingABlueprintTakesAwayItsPlans()
    {
        var sim = Flat();
        Hall(sim);
        sim.Schedule(0, new BlueprintCommand(0, Array.Empty<int>(), Row(), 50, 50));
        sim.Step();
        int id = sim.Economy.Blueprints[0].Id;
        sim.Schedule(sim.Tick, new CancelBlueprintCommand(1, id)); // not theirs
        sim.Step();
        Assert.Equal(3, sim.Buildings.All.Count(b => b.Blueprint == id));
        sim.Schedule(sim.Tick, new CancelBlueprintCommand(0, id));
        Run(sim, EconomySystem.BlueprintTicks + 1);
        Assert.DoesNotContain(sim.Buildings.All, b => b.Blueprint == id);
        Assert.Empty(sim.Economy.Blueprints);
    }

    [Fact]
    public void AGovernorBuildsTheBlueprintsItIsGiven()
    {
        var sim = Flat();
        var hall = Place(sim, 0, "town_hall", 40, 40);
        hall.Stock[(int)Good.Wood] = 2000;
        hall.Stock[(int)Good.Stone] = 1000;
        hall.Stock[(int)Good.Food] = 1000;
        for (int k = 0; k < 4; k++) sim.SpawnUnit(0, "worker", 44 + k, 46);
        sim.Schedule(0, new GovernorBlueprintsCommand(0, new[] { Row() }));
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        RunUntil(sim, () => sim.Buildings.All.Any(b => b.Blueprint != 0), 120 * Simulation.TicksPerSecond, "a blueprint laid");
        var order = Assert.Single(sim.Economy.Blueprints);
        Assert.Equal(hall.Id, order.Hall);
        Assert.Equal("Row", order.Name);
        Assert.Single(sim.Automation.GovernorBlueprints(0));
        // It is laid within the town.
        Assert.All(sim.Buildings.All.Where(b => b.Blueprint != 0), b => Assert.True(b.ColumnDistance(41, 41) <= AutomationSystem.GovernRadius + 12));
    }

    [Fact]
    public void AGovernorLaysNoBlueprintItCannotStartKeepingTheReserve()
    {
        var sim = Flat();
        var hall = Place(sim, 0, "town_hall", 40, 40);
        for (int g = 0; g < hall.Stock.Length; g++) hall.Stock[g] = 0;
        hall.Stock[(int)Good.Wood] = 40;
        sim.Schedule(0, new ReserveCommand(0, Good.Wood, 40));
        sim.Schedule(0, new GovernorBlueprintsCommand(0, new[] { Row() }));
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        Run(sim, 60 * Simulation.TicksPerSecond);
        Assert.DoesNotContain(sim.Buildings.All, b => b.Blueprint != 0);
    }

    [Fact]
    public void BlueprintCommandsRoundTripThroughTheLog()
    {
        var log = new CommandLog { Seed = 5, SizeX = 64, SizeY = 32, SizeZ = 64, Ticks = 100, StartUnits = 3 };
        log.Add(1, new BlueprintCommand(0, new[] { 4, 9 }, Blueprint.Parse("Walled gate", "watchtower:0:0,barrier:3:1"), 60, 70, 3, 12));
        log.Add(1, new BlueprintCommand(1, Array.Empty<int>(), Row(), 6, 7));
        log.Add(2, new CancelBlueprintCommand(0, 7));
        log.Add(3, new GovernorBlueprintsCommand(0, new[] { Row(), Blueprint.Parse("Two words", "house:0:0") }));
        log.Add(4, new GovernorBlueprintsCommand(1, Array.Empty<Blueprint>()));
        var copy = CommandLog.Parse(log.ToString());
        Assert.Equal(log.Commands, copy.Commands);
        Assert.Equal(log.ToString(), copy.ToString());
    }

    [Fact]
    public void EveryReadyMadeBlueprintFitsFlatGroundForItsFactions()
    {
        var content = TestWorlds.Sim(TestWorlds.Flat(16, 16, 16, Ground)).Content;
        Assert.NotEmpty(content.Blueprints);
        foreach (var faction in content.Factions)
        {
            if (faction.Preview) continue;
            foreach (var def in content.Blueprints)
            {
                if (def.Faction != null && def.Faction != faction) continue;
                var sim = Flat();
                sim.SetFaction(0, faction);
                Hall(sim);
                var spots = sim.Economy.LayOut(0, def.Blueprint, 60, 60, 0);
                Assert.Equal(def.Blueprint.Pieces.Count, spots.Count);
                foreach (var s in spots)
                    Assert.True(s.Fits, $"{def.Id} for {faction.Id}: {s.Def.Id} at {s.X},{s.Z}: {s.Result}");
            }
        }
    }

    [Fact]
    public void BlueprintsKeepTheMatchTheSameEveryTime()
    {
        ulong Play()
        {
            var sim = Flat();
            var hall = Hall(sim, wood: 300, stone: 300);
            hall.Stock[(int)Good.Food] = 300;
            int w = sim.SpawnUnit(0, "worker", 30, 30);
            sim.Schedule(0, new BlueprintCommand(0, new[] { w }, Row(), 40, 40, 1));
            Run(sim, 30 * Simulation.TicksPerSecond);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
