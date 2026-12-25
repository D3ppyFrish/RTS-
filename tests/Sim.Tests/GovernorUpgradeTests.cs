using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Issue #445: a governor upgrades its town's buildings, one at a time, out of goods it can spare.</summary>
public class GovernorUpgradeTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Building Place(Simulation sim, string def, int x, int z) =>
        sim.Economy.PlaceFinished(0, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit at {x},{z}");

    /// <summary>
    /// Player 0's town on a 128-column flat map: a hall (<paramref name="hallDef"/>) with its corner at (60, 60), a
    /// storehouse 20 columns off (so a Growth governor wants none), plenty of food, and <paramref name="workers"/>
    /// workers, held by an order of the player's unless <paramref name="free"/> (held ones gather and build nothing,
    /// so the stock stays as set). No governor yet.
    /// </summary>
    private static (Simulation Sim, Building Hall, int Cx, int Cz) Town(int workers = AutomationSystem.UpgradeWorkers,
        int wood = 5000, int stone = 5000, string hallDef = "town_hall", bool free = false)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 32, 128, 3));
        var hall = Place(sim, hallDef, 60, 60);
        hall.Stock[(int)Good.Wood] = wood;
        hall.Stock[(int)Good.Food] = 5000;
        hall.Stock[(int)Good.Stone] = stone;
        int cx = hall.X + hall.Def.SizeX / 2, cz = hall.Z + hall.Def.SizeZ / 2;
        Place(sim, "storehouse", cx + 20, cz - 2);
        var ids = new int[workers];
        for (int k = 0; k < workers; k++) ids[k] = sim.SpawnUnit(0, "worker", cx - 10 + k % 20, cz + 10 + k / 20);
        if (!free) sim.Schedule(0, new StopCommand(0, ids));
        return (sim, hall, cx, cz);
    }

    private static void Govern(Simulation sim, Building hall, GovernorFocus focus, GovernorMode mode = GovernorMode.On) =>
        sim.Schedule(0, new GovernCommand(0, hall.Id, focus, mode));

    private static List<Building> Upgrading(Simulation sim) =>
        sim.Buildings.All.Where(b => b.Owner == 0 && b.Upgrade != null && !b.Def.IsWall).ToList();

    [Fact]
    public void AGrowthGovernorGrowsItsHallIntoAGreatHall()
    {
        var (sim, hall, _, _) = Town(free: true);
        Govern(sim, hall, GovernorFocus.Growth);
        for (int t = 0; t < 6 * 60 * Tps && hall.Def.Id != "great_hall"; t++) sim.Step();
        Assert.Equal("great_hall", hall.Def.Id);
        Assert.Equal(GovernorFocus.Growth, hall.Governor); // the grown hall keeps its governor
        // No masonry: it does not go on to a castle keep.
        sim.Run(30 * Tps);
        Assert.Null(hall.Upgrade);
    }

    [Fact]
    public void NothingIsUpgradedBelowTheWorkersItWaitsFor()
    {
        var (sim, hall, _, _) = Town(workers: AutomationSystem.UpgradeWorkers - 1);
        Govern(sim, hall, GovernorFocus.Growth);
        // The hall trains a worker meanwhile: the upgrade waits for the twelfth.
        int Workers() => sim.Units.Count; // workers only, in this town
        for (int t = 0; t < 60 * Tps && hall.Upgrade == null; t++)
        {
            int before = Workers();
            sim.Step();
            if (hall.Upgrade != null) Assert.True(before >= AutomationSystem.UpgradeWorkers, $"upgraded with {before} workers");
        }
        Assert.NotNull(hall.Upgrade);
    }

    [Fact]
    public void AFullTownUpgradesItsHallWithoutWaitingForWorkers()
    {
        // Five workers and twenty soldiers fill the hall's 25 places; with no homes zone painted, a Zones governor
        // has nowhere to put a house, so the great hall is the only way the town can grow.
        var (sim, hall, cx, cz) = Town(workers: 5);
        for (int k = 0; k < 20; k++) sim.SpawnUnit(0, "spearman", cx - 10 + k % 20, cz - 12 - k / 20);
        Govern(sim, hall, GovernorFocus.Growth, GovernorMode.Zones);
        for (int t = 0; t < 60 * Tps && hall.Upgrade == null; t++) sim.Step();
        Assert.NotNull(hall.Upgrade);
    }

    [Fact]
    public void ItUpgradesOnlyOutOfWhatItCanSpare()
    {
        // A great hall is 150 wood and 150 stone: 249 wood leaves less than the 100 kept in hand.
        var (sim, hall, _, _) = Town(wood: 249);
        Govern(sim, hall, GovernorFocus.Growth);
        sim.Run(30 * Tps);
        Assert.Null(hall.Upgrade);

        // Nor 209 stone: less than the 60 kept in hand.
        (sim, hall, _, _) = Town(stone: 209);
        Govern(sim, hall, GovernorFocus.Growth);
        sim.Run(30 * Tps);
        Assert.Null(hall.Upgrade);

        (sim, hall, _, _) = Town(wood: 250, stone: 210);
        Govern(sim, hall, GovernorFocus.Growth);
        sim.Run(30 * Tps);
        Assert.NotNull(hall.Upgrade);
        Assert.Equal(AutomationSystem.StrengthenSpareWood, sim.Economy.Stock(0, Good.Wood));
        Assert.Equal(AutomationSystem.StrengthenSpareStone, sim.Economy.Stock(0, Good.Stone));
    }

    [Fact]
    public void HousesGrowOnlyWhileHousingIsTight()
    {
        // A great hall (and no masonry for a keep), so the hall is not wanted; it houses 40 and the houses 5 each.
        var (sim, hall, cx, cz) = Town(hallDef: "great_hall");
        var near = Place(sim, "house", cx - 16, cz - 16);
        var far = Place(sim, "house", cx + 14, cz + 18);
        Govern(sim, hall, GovernorFocus.Growth);
        sim.Run(30 * Tps);
        Assert.Empty(Upgrading(sim)); // 50 places for 12 workers

        (sim, hall, cx, cz) = Town(workers: 44, hallDef: "great_hall"); // 6 places free
        near = Place(sim, "house", cx - 16, cz - 16);
        far = Place(sim, "house", cx + 14, cz + 18);
        Govern(sim, hall, GovernorFocus.Growth);
        sim.Run(30 * Tps);
        var up = Assert.Single(Upgrading(sim)); // one at a time
        Assert.Equal(near.Id, up.Id); // the house nearest the hall first
        Assert.Equal("large_house", up.Upgrade!.Id);
    }

    [Fact]
    public void AnArmyGovernorGrowsItsBarracksFirstAndOneAtATime()
    {
        var (sim, hall, cx, cz) = Town();
        var barracks = Place(sim, "barracks", cx - 3, cz + 16);
        Govern(sim, hall, GovernorFocus.Army);
        sim.Run(30 * Tps);
        var up = Assert.Single(Upgrading(sim));
        Assert.Equal(barracks.Id, up.Id);
        Assert.Equal("great_barracks", up.Upgrade!.Id);
        Assert.Null(hall.Upgrade); // the hall waits for the barracks
    }

    [Fact]
    public void ABuildingWithNoRoomToGrowIsPassedOver()
    {
        var (sim, hall, cx, cz) = Town(workers: 44, hallDef: "great_hall");
        // A house with a farm one column off its west side has no room to grow; the one further off has.
        var hemmed = Place(sim, "house", cx - 16, cz - 16);
        Place(sim, "farm", hemmed.X - 7, hemmed.Z - 1);
        var open = Place(sim, "house", cx + 14, cz + 18);
        Assert.NotEqual(PlaceResult.Ok, sim.Economy.CanUpgrade(hemmed));
        Govern(sim, hall, GovernorFocus.Growth);
        sim.Run(30 * Tps);
        Assert.Equal(open.Id, Assert.Single(Upgrading(sim)).Id);
    }

    [Fact]
    public void InZonesModeAGrowthStaysInsideItsZone()
    {
        Simulation Run(int margin, out Building house)
        {
            var (sim, hall, cx, cz) = Town(workers: 44, hallDef: "great_hall");
            house = Place(sim, "house", cx - 16, cz - 16);
            // A homes zone round the house: exactly its footprint, or room for a large house (6 by 6) as well.
            sim.Schedule(0, new ZoneCommand(0, ZoneKind.Homes, house.X - margin, house.Z - margin,
                house.X + house.Def.SizeX - 1 + margin, house.Z + house.Def.SizeZ - 1 + margin));
            Govern(sim, hall, GovernorFocus.Growth, GovernorMode.Zones);
            sim.Run(30 * Tps);
            return sim;
        }

        var tight = Run(0, out _);
        Assert.Empty(Upgrading(tight));
        var roomy = Run(1, out var house);
        Assert.Equal(house.Id, Assert.Single(Upgrading(roomy)).Id);
    }

    [Fact]
    public void NoUpgradeGrowsOntoAKeepClearZone()
    {
        var (sim, hall, cx, cz) = Town();
        // Keep clear the column just west of the hall, where a great hall would grow.
        sim.Schedule(0, new ZoneCommand(0, ZoneKind.KeepClear, hall.X - 1, hall.Z, hall.X - 1, hall.Z));
        Govern(sim, hall, GovernorFocus.Growth);
        sim.Run(30 * Tps);
        Assert.Null(hall.Upgrade);
    }

    [Fact]
    public void ItActsOnlyThroughUpgradeOrdersSoAReplayEndsTheSame()
    {
        Simulation Run(List<(long, Command)>? replay, List<(long, Command)> given)
        {
            var (sim, hall, cx, cz) = Town(free: true);
            Place(sim, "barracks", cx - 3, cz + 16);
            sim.Automation.Enabled = replay == null;
            sim.Automation.Record = given;
            Govern(sim, hall, GovernorFocus.Army);
            if (replay != null)
                foreach (var (t, c) in replay) sim.Schedule(t, c);
            sim.Run(60 * Tps);
            return sim;
        }

        var given = new List<(long, Command)>();
        var first = Run(null, given);
        Assert.Contains(given, g => g.Item2 is UpgradeCommand);
        var again = Run(given, new());
        Assert.Equal(first.StateHash(), again.StateHash());
    }
}
