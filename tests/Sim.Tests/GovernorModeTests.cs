using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>The governor's modes (issue #326): Off, Zones (building only in the zones the player paints) and On (full control).</summary>
public class GovernorModeTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    /// <summary>Player 0's town hall with its middle at (63, 63) on a 128-column flat map, with goods and some workers.</summary>
    private static (Simulation Sim, Building Hall, int Cx, int Cz) Town(int workers, int food = 5000, int stone = 500, VoxelWorld? world = null)
    {
        var sim = TestWorlds.Sim(world ?? TestWorlds.Flat(128, 16, 128, 3));
        var hall = Place(sim, 0, "town_hall", 60, 60);
        hall.Stock[(int)Good.Wood] = 5000;
        hall.Stock[(int)Good.Food] = food;
        hall.Stock[(int)Good.Stone] = stone;
        int cx = hall.X + hall.Def.SizeX / 2, cz = hall.Z + hall.Def.SizeZ / 2;
        for (int k = 0; k < workers; k++) sim.SpawnUnit(0, "worker", cx - 6 + k % 12, cz + 6 + k / 12);
        return (sim, hall, cx, cz);
    }

    /// <summary>Fills the player's housing with spearmen far from town, so the governor wants a house.</summary>
    private static void FillHousing(Simulation sim)
    {
        int free = sim.Economy.Housing(0) - sim.Economy.Population(0);
        for (int k = 0; k < free - AutomationSystem.HouseHeadroom + 1; k++) sim.SpawnUnit(0, "spearman", 4 + k % 10, 120 - k / 10);
    }

    private static List<Building> Of(Simulation sim, BuildingKind kind) =>
        sim.Buildings.All.Where(b => b.Owner == 0 && b.Def.Kind == kind && !b.Planned).ToList();

    private static bool Inside(Building b, int x1, int z1, int x2, int z2) => b.X >= x1 && b.MaxX <= x2 && b.Z >= z1 && b.MaxZ <= z2;

    private static bool Touches(Building b, int x1, int z1, int x2, int z2) => b.X <= x2 && b.MaxX >= x1 && b.Z <= z2 && b.MaxZ >= z1;

    [Fact]
    public void TheModeIsSetWithTheFocusAndOffTakesTheGovernorAway()
    {
        var (sim, hall, _, _) = Town(0);
        Assert.Equal(GovernorMode.Off, hall.GovernorMode);
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Army, GovernorMode.Zones));
        sim.Step();
        Assert.Equal((GovernorFocus.Army, GovernorMode.Zones), (hall.Governor, hall.GovernorMode));
        ulong zones = sim.StateHash();

        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.Army)); // On unless said
        sim.Step();
        Assert.Equal(GovernorMode.On, hall.GovernorMode);
        Assert.NotEqual(zones, sim.StateHash());

        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.Growth, GovernorMode.Off));
        sim.Step();
        Assert.Equal((GovernorFocus.None, GovernorMode.Off), (hall.Governor, hall.GovernorMode));
        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.Growth, GovernorMode.On));
        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.None, GovernorMode.Zones));
        sim.Step();
        Assert.Equal((GovernorFocus.None, GovernorMode.Off), (hall.Governor, hall.GovernorMode));
    }

    [Fact]
    public void ZonesArePaintedOverAndRubbedOutAndArePartOfTheGameState()
    {
        var (sim, _, _, _) = Town(0);
        ulong before = sim.StateHash();
        sim.Schedule(0, new ZoneCommand(0, ZoneKind.Farms, 20, 10, 10, 20)); // corners in either order
        sim.Step();
        Assert.NotEqual(before, sim.StateHash());
        Assert.Equal(ZoneKind.Farms, sim.Economy.ZoneAt(0, 10, 10));
        Assert.Equal(ZoneKind.Farms, sim.Economy.ZoneAt(0, 20, 20));
        Assert.Equal(ZoneKind.None, sim.Economy.ZoneAt(0, 21, 20));
        Assert.Equal(ZoneKind.None, sim.Economy.ZoneAt(1, 15, 15)); // another player's ground is theirs to paint

        sim.Schedule(sim.Tick, new ZoneCommand(0, ZoneKind.KeepClear, 15, 15, 30, 30)); // over a corner of it
        sim.Schedule(sim.Tick, new ZoneCommand(0, ZoneKind.None, 10, 10, 12, 12)); // rubbed out
        sim.Step();
        Assert.Equal(ZoneKind.KeepClear, sim.Economy.ZoneAt(0, 16, 16));
        Assert.Equal(ZoneKind.Farms, sim.Economy.ZoneAt(0, 14, 14));
        Assert.Equal(ZoneKind.None, sim.Economy.ZoneAt(0, 11, 11));

        sim.Schedule(sim.Tick, new ZoneCommand(0, ZoneKind.Homes, 0, 0, 40, 40)); // covers both wholly: they are dropped
        sim.Schedule(sim.Tick, new ZoneCommand(0, ZoneKind.Industry, 0, 0, 0 + Zone.MaxSide, 5)); // too long
        sim.Step();
        Assert.Single(sim.Economy.Zones);
        Assert.Equal(ZoneKind.Homes, sim.Economy.ZoneAt(0, 16, 16));
    }

    [Fact]
    public void ModesAndZonesRoundTripThroughTheLog()
    {
        var log = new CommandLog { Seed = 5, SizeX = 64, SizeY = 32, SizeZ = 64, Ticks = 100 };
        log.Add(3, new GovernCommand(0, 7, GovernorFocus.Growth));
        log.Add(4, new GovernCommand(1, 2, GovernorFocus.Army, GovernorMode.Zones));
        log.Add(5, new GovernCommand(1, 2, GovernorFocus.Army, GovernorMode.Off));
        foreach (var kind in Enum.GetValues<ZoneKind>()) log.Add(6, new ZoneCommand(0, kind, 1, 2, 3, 4));
        var text = log.ToString();
        var back = CommandLog.Parse(text);
        Assert.Equal(log.Commands, back.Commands);
        Assert.Contains("governor 0 7 growth\n", text.Replace("\r", ""));
        Assert.Contains("governor 1 2 army zones", text);
        Assert.Contains("zone 0 keep-clear 1 2 3 4", text);
    }

    [Fact]
    public void InZonesModeNothingIsBuiltWithoutAZoneAndAHouseGoesInTheHomesZone()
    {
        var (sim, hall, cx, cz) = Town(4);
        FillHousing(sim);
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth, GovernorMode.Zones));
        sim.Run(AutomationSystem.GovernTicks * 3);
        Assert.Empty(sim.Buildings.All.Where(b => b.Owner == 0 && b.Def.Kind != BuildingKind.TownHall));

        // Homes 20 columns east of the hall: the house goes there, not by the hall.
        int x1 = cx + 18, z1 = cz - 6, x2 = cx + 30, z2 = cz + 6;
        sim.Schedule(sim.Tick, new ZoneCommand(0, ZoneKind.Homes, x1, z1, x2, z2));
        RunUntil(sim, () => Of(sim, BuildingKind.House).Count > 0, AutomationSystem.GovernTicks * 2, "a house");
        Assert.True(Inside(Of(sim, BuildingKind.House)[0], x1, z1, x2, z2));
    }

    [Fact]
    public void FarmsGoInFarmZonesAndKeepClearZonesStayEmpty()
    {
        var (sim, hall, cx, cz) = Town(9, food: 0);
        Place(sim, 0, "house", cx - 20, cz - 20);
        Place(sim, 0, "house", cx - 14, cz - 20);
        // A farms zone south of the hall, its half nearest the hall kept clear; homes and industry elsewhere.
        int x1 = cx - 12, z1 = cz + 8, x2 = cx + 12, z2 = cz + 30;
        sim.Schedule(0, new ZoneCommand(0, ZoneKind.Farms, x1, z1, x2, z2));
        sim.Schedule(0, new ZoneCommand(0, ZoneKind.KeepClear, x1, z1, x2, cz + 18));
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth, GovernorMode.Zones));
        sim.Schedule(0, new ResearchCommand(0, "farming")); // the governor recommends it; the player researches it
        RunUntil(sim, () => Of(sim, BuildingKind.Farm).Count >= 2, 3 * 60 * Tps, "two farms");
        Assert.All(Of(sim, BuildingKind.Farm), f => Assert.True(Inside(f, x1, cz + 19, x2, z2), $"farm at {f.X},{f.Z}"));
        Assert.DoesNotContain(sim.Buildings.All, b => b.Owner == 0 && Touches(b, x1, z1, x2, cz + 18));
    }

    [Fact]
    public void KeepClearZonesStayEmptyInOnModeToo()
    {
        var (sim, hall, cx, cz) = Town(4);
        FillHousing(sim);
        // Everything round the hall kept clear but the north.
        sim.Schedule(0, new ZoneCommand(0, ZoneKind.KeepClear, cx - 30, cz - 5, cx + 30, cz + 30));
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        RunUntil(sim, () => Of(sim, BuildingKind.House).Count > 0, AutomationSystem.GovernTicks * 2, "a house");
        Assert.False(Touches(Of(sim, BuildingKind.House)[0], cx - 30, cz - 5, cx + 30, cz + 30));
    }

    [Fact]
    public void BarracksGoInMilitaryZonesAndQuarriesInIndustryZones()
    {
        var (sim, hall, cx, cz) = Town(AutomationSystem.QuarryWorkers, stone: 0);
        Place(sim, 0, "house", cx - 20, cz - 20);
        Place(sim, 0, "house", cx - 14, cz - 20);
        int mx1 = cx + 14, mz1 = cz - 10, mx2 = cx + 30, mz2 = cz + 10;
        int ix1 = cx - 30, iz1 = cz - 4, ix2 = cx - 14, iz2 = cz + 12;
        sim.Schedule(0, new ZoneCommand(0, ZoneKind.Military, mx1, mz1, mx2, mz2));
        sim.Schedule(0, new ZoneCommand(0, ZoneKind.Industry, ix1, iz1, ix2, iz2));
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Army, GovernorMode.Zones));
        RunUntil(sim, () => Of(sim, BuildingKind.Quarry).Count > 0 && Of(sim, BuildingKind.Barracks).Count > 0, 4 * 60 * Tps, "a quarry and a barracks");
        Assert.True(Inside(Of(sim, BuildingKind.Quarry)[0], ix1, iz1, ix2, iz2));
        Assert.True(Inside(Of(sim, BuildingKind.Barracks)[0], mx1, mz1, mx2, mz2));
    }

    [Fact]
    public void AWallGoesUpAlongAWallZoneWithAGateInItsMiddle()
    {
        var (sim, hall, cx, cz) = Town(6);
        int z = cz + 20, x1 = cx - 10, x2 = cx + 10;
        sim.Schedule(0, new ZoneCommand(0, ZoneKind.Wall, x1, z, x2, z));
        sim.Schedule(0, new ZoneCommand(0, ZoneKind.KeepClear, cx + 8, z, cx + 10, z)); // its east end rubbed off the wall
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth, GovernorMode.Zones));
        var line = () => sim.Buildings.All.Where(b => b.Owner == 0 && b.Def.IsWall && !b.Planned && b.Z == z).ToList();
        RunUntil(sim, () => line().Count == cx + 7 - x1 + 1 && line().All(b => b.Active), 6 * 60 * Tps, "the wall to be built");
        var gates = line().Where(b => b.Def.Kind == BuildingKind.Gate).Select(b => b.X).OrderBy(x => x).ToList();
        Assert.Equal(new[] { cx - 1, cx, cx + 1 }, gates);
        Assert.DoesNotContain(line(), b => b.X > cx + 7);
        Assert.Empty(sim.Buildings.All.Where(b => b.Owner == 0 && b.Def.IsWall && b.Z != z)); // no ring wall of its own
    }

    [Fact]
    public void InOnModeAStorehouseGoesUpByOreBeyondTheSettlementButNotInZonesMode()
    {
        foreach (var mode in new[] { GovernorMode.On, GovernorMode.Zones })
        {
            var w = TestWorlds.Flat(128, 16, 128, 3);
            TestWorlds.Box(w, 98, 2, 60, 102, 3, 66, BlockType.IronOre); // 35 columns east of the hall
            var (sim, hall, cx, cz) = Town(AutomationSystem.StorehouseWorkers, world: w);
            Place(sim, 0, "storehouse", cx - 3, cz - 20); // the town's own
            Place(sim, 0, "house", cx - 20, cz - 20);
            Place(sim, 0, "house", cx - 14, cz - 20);
            if (mode == GovernorMode.Zones) sim.Schedule(0, new ZoneCommand(0, ZoneKind.Industry, cx - 30, cz + 8, cx + 30, cz + 30));
            sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth, mode));
            sim.Run(AutomationSystem.GovernTicks * 3);
            var far = Of(sim, BuildingKind.Storehouse).Where(b => b.CentreDistance2(100, 63) <= 4 * AutomationSystem.OreStoreReach * AutomationSystem.OreStoreReach).ToList();
            if (mode == GovernorMode.Zones)
            {
                Assert.Empty(far);
                continue;
            }
            var store = Assert.Single(far);
            Assert.True(store.CentreDistance2(cx, cz) > 4 * AutomationSystem.GovernRadius * AutomationSystem.GovernRadius, "beyond the settlement");
        }
    }

    [Fact]
    public void InOnModeAGrowthGovernorAnswersAKnownEnemyWithAnOutpostAWallTowardItAndAGuard()
    {
        var (sim, hall, cx, cz) = Town(AutomationSystem.ThreatWorkers);
        Place(sim, 0, "storehouse", cx - 3, cz - 20);
        for (int k = 0; k < 4; k++) Place(sim, 0, "house", cx - 22 + 6 * k, cz + 14);
        Place(sim, 1, "storehouse", 118, 66); // east of the town, in sight with no fog
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        RunUntil(sim, () => Of(sim, BuildingKind.ListeningPost).Count > 0, 4 * 60 * Tps, "an outpost");
        var post = Of(sim, BuildingKind.ListeningPost)[0];
        Assert.True(post.X > cx + AutomationSystem.GovernRadius, $"outpost at {post.X},{post.Z}");
        Assert.Single(Of(sim, BuildingKind.Barracks));

        int R = AutomationSystem.WallRing;
        RunUntil(sim, () => sim.Buildings.All.Any(b => b.Owner == 0 && b.Def.IsWall && !b.Planned), 6 * 60 * Tps, "a wall");
        int Soldiers() => Enumerable.Range(0, sim.Units.Count).Count(i => sim.Units.Owner[i] == 0
            && sim.Content.Units[sim.Units.Def[i]].Role is UnitRole.LineInfantry or UnitRole.HeavyInfantry or UnitRole.Ranged or UnitRole.Cavalry);
        RunUntil(sim, () => Soldiers() >= AutomationSystem.GrowthGuard, 8 * 60 * Tps, "the guard");
        sim.Run(60 * Tps);
        Assert.Equal(AutomationSystem.GrowthGuard, Soldiers());
        Assert.All(sim.Buildings.All.Where(b => b.Owner == 0 && b.Def.IsWall && !b.Planned), b => Assert.Equal(cx + R, b.X)); // the east side only
    }

    [Fact]
    public void AMonsterDenIsNoEnemyTownToWallAgainst()
    {
        var (sim, hall, cx, cz) = Town(AutomationSystem.ThreatWorkers);
        Place(sim, 0, "storehouse", cx - 3, cz - 20);
        for (int k = 0; k < 4; k++) Place(sim, 0, "house", cx - 22 + 6 * k, cz + 14);
        var lair = sim.Monsters.Place(sim.Content.Unit("gnoll"), 112, 62)!; // a gnoll camp east of the town, in sight with no fog
        Assert.Contains(sim.Buildings.All, b => b.Id == lair.Totem && b.Owner == Simulation.WildPlayer);
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        sim.Run(6 * 60 * Tps);
        Assert.Empty(Of(sim, BuildingKind.ListeningPost));
        Assert.DoesNotContain(sim.Buildings.All, b => b.Owner == 0 && b.Def.IsWall);
    }

    [Fact]
    public void ZonesModeGamesReplayTheSame()
    {
        (Simulation, List<(long, Command)>) Play(List<(long, Command)>? replay)
        {
            var (sim, hall, cx, cz) = Town(6, food: 300);
            sim.Schedule(0, new ZoneCommand(0, ZoneKind.Homes, cx - 30, cz - 30, cx + 30, cz - 8));
            sim.Schedule(0, new ZoneCommand(0, ZoneKind.Farms, cx - 30, cz + 8, cx + 30, cz + 30));
            sim.Schedule(0, new ZoneCommand(0, ZoneKind.Wall, cx + 20, cz - 10, cx + 20, cz + 10));
            sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth, GovernorMode.Zones));
            sim.Schedule(0, new ResearchCommand(0, "farming")); // the governor recommends it; the player researches it
            var given = new List<(long, Command)>();
            sim.Automation.Enabled = replay == null;
            sim.Automation.Record = given;
            if (replay != null)
                foreach (var (t, c) in replay) sim.Schedule(t, c);
            sim.Run(4 * 60 * Tps);
            return (sim, given);
        }
        var (first, orders) = Play(null);
        Assert.Contains(orders, o => o.Item2 is BuildCommand);
        Assert.Contains(orders, o => o.Item2 is WallCommand);
        var (again, _) = Play(orders);
        Assert.Equal(first.StateHash(), again.StateHash());
    }
}
