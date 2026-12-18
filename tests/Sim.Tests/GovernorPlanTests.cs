using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Issue #51: a smarter governor that does not kneecap itself. It plans its town so every building can grow
/// through all its upgrades with a street between them, leaves the player's roads alone, and never shuts in a
/// door or cuts the town in two.
/// </summary>
public class GovernorPlanTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3; // the top block of TestWorlds.Flat; units stand a level up

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    private static int Houses(Simulation sim) => sim.Buildings.All.Count(b => b.Owner == 0 && b.Def.Kind == BuildingKind.House && !b.Planned);

    /// <summary>A Growth governor at a hall on a 96-wide flat map that keeps wanting houses: the housing is full of soldiers.</summary>
    private static (Simulation Sim, Building Hall) HouseHungryTown(Action<VoxelWorld>? shape = null, GovernorFocus focus = GovernorFocus.Growth)
    {
        var w = TestWorlds.Flat(96, 24, 96, Ground);
        shape?.Invoke(w);
        var sim = TestWorlds.Sim(w);
        var hall = Place(sim, 0, "town_hall", 40, 40);
        hall.Stock[(int)Good.Wood] = 5000;
        hall.Stock[(int)Good.Food] = 5000;
        hall.Stock[(int)Good.Stone] = 500;
        for (int k = 0; k < 6; k++) sim.SpawnUnit(0, "worker", 38 + k, 50);
        sim.Schedule(0, new GovernCommand(0, hall.Id, focus));
        return (sim, hall);
    }

    /// <summary>Keeps the player's housing full with soldiers, so the governor keeps putting up houses.</summary>
    private static void RunFull(Simulation sim, int houses, int maxTicks)
    {
        for (int t = 0; t < maxTicks && Houses(sim) < houses; t++)
        {
            if (t % Tps == 0)
            {
                int spare = sim.Economy.Housing(0) - sim.Economy.Population(0);
                for (int k = 0; k < spare; k++) sim.SpawnUnit(0, "spearman", 5 + k % 6, 5 + k / 6);
            }
            sim.Step();
        }
        Assert.True(Houses(sim) >= houses, $"only {Houses(sim)} houses");
    }

    [Fact]
    public void HousesAreLeftRoomToBecomeManorsWithAStreetBetweenThem()
    {
        var (sim, _) = HouseHungryTown();
        RunFull(sim, 5, 20 * 60 * Tps);
        var mine = sim.Buildings.All.Where(b => b.Owner == 0 && !b.Def.IsRampart && !b.Def.Walkable).ToList();
        foreach (var a in mine)
        foreach (var b in mine)
        {
            if (a.Id >= b.Id) continue;
            var (ax0, az0, ax1, az1) = AutomationSystem.Grown(a.Def, a.X, a.Z);
            var (bx0, bz0, bx1, bz1) = AutomationSystem.Grown(b.Def, b.X, b.Z);
            int g = AutomationSystem.Lane;
            bool close = ax0 - g <= bx1 && ax1 + g >= bx0 && az0 - g <= bz1 && az1 + g >= bz0;
            Assert.False(close, $"{a.Def.Id} at ({a.X}, {a.Z}) and {b.Def.Id} at ({b.X}, {b.Z}) leave no street once grown");
        }
        // Planned to the last tier: a house as big as a manor.
        var (x0, _, x1, _) = AutomationSystem.Grown(sim.Content.Building("house"), 10, 10);
        Assert.Equal(sim.Content.Building("manor").SizeX, x1 - x0 + 1);
    }

    [Fact]
    public void ADefenceGovernorKeepsItsTowerCornersFreeForTheTowers()
    {
        var (sim, hall) = HouseHungryTown(focus: GovernorFocus.Defence);
        RunFull(sim, 5, 20 * 60 * Tps);
        int cx = hall.X + hall.Def.SizeX / 2, cz = hall.Z + hall.Def.SizeZ / 2, r = AutomationSystem.TowerRing;
        foreach (var b in sim.Buildings.All.Where(b => b.Owner == 0 && !b.Def.IsRampart))
        {
            var (x0, z0, x1, z1) = AutomationSystem.Grown(b.Def, b.X, b.Z);
            foreach (var (dx, dz) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) })
            {
                int tx = cx + dx * r, tz = cz + dz * r;
                Assert.False(x0 <= tx + 3 && x1 >= tx - 3 && z0 <= tz + 3 && z1 >= tz - 3, $"{b.Def.Id} at ({b.X}, {b.Z}) takes the tower corner at ({tx}, {tz})");
            }
        }
    }

    [Fact]
    public void TheGovernorNeverBuildsOverARoad()
    {
        // A road along z = 52, across the hall's door, and one down x = 56, beside the hall.
        var roads = new List<(int X, int Z)>();
        for (int k = 4; k < 92; k++)
        {
            roads.Add((k, 52));
            roads.Add((56, k));
        }
        var (sim, _) = HouseHungryTown(w =>
        {
            foreach (var (x, z) in roads) w.Set(x, Ground, z, BlockType.Road);
        });
        RunFull(sim, 5, 20 * 60 * Tps);
        foreach (var b in sim.Buildings.All.Where(b => b.Owner == 0))
        {
            var (x0, z0, x1, z1) = AutomationSystem.Grown(b.Def, b.X, b.Z);
            Assert.DoesNotContain(roads, r => r.X >= x0 && r.X <= x1 && r.Z >= z0 && r.Z <= z1);
        }
        Assert.All(roads, r => Assert.Equal(BlockType.Road, sim.World.Get(r.X, Ground, r.Z)));
    }

    /// <summary>
    /// A ridge of rock across the map at z 32 to 44 with one pass, 6 columns wide (x 30 to 35), between the hall to
    /// the north and a storehouse to the south.
    /// </summary>
    private static (Simulation Sim, Building Hall) Pass()
    {
        var w = TestWorlds.Flat(64, 16, 64, Ground);
        TestWorlds.Box(w, 0, Ground + 1, 32, 29, Ground + 6, 44, BlockType.Stone);
        TestWorlds.Box(w, 36, Ground + 1, 32, 63, Ground + 6, 44, BlockType.Stone);
        var sim = TestWorlds.Sim(w);
        var hall = Place(sim, 0, "town_hall", 30, 18);
        hall.Stock[(int)Good.Wood] = 5000;
        hall.Stock[(int)Good.Food] = 5000;
        Place(sim, 0, "storehouse", 31, 50);
        return (sim, hall);
    }

    /// <summary>True if the columns (x0, z0)-(x1, z1) fill the pass from side to side somewhere along it.</summary>
    private static bool Fills(int x0, int z0, int x1, int z1) => x0 <= 30 && x1 >= 35 && z0 <= 44 && z1 >= 32;

    [Fact]
    public void AHouseIsNeverPutWhereItWouldCutTheTownInTwo()
    {
        var (sim, _) = Pass();
        var house = sim.Content.Building("house");
        // There is room for a house in the pass...
        Assert.True(sim.Automation.FindRoom(0, house, 33, 38, 3, out _, out _));
        // ...but once grown to a manor it would fill the pass, and the hall's door and the storehouse's would no
        // longer be joined: a town planned with room to grow leaves the pass open.
        Assert.False(sim.Automation.FindRoom(0, house, 33, 38, 3, out _, out _, growRoom: true));
        // Out in the open it still goes up, nearest first.
        Assert.True(sim.Automation.FindRoom(0, house, 33, 38, 20, out int x, out int z, growRoom: true));
        var (x0, z0, x1, z1) = AutomationSystem.Grown(house, x, z);
        Assert.False(Fills(x0, z0, x1, z1), $"the house at ({x}, {z}) fills the pass");
    }

    [Fact]
    public void AHouseIsNeverPutWhereItCouldNotGrow()
    {
        // On the ridge's edge a house fits, but a manor would hang out over the pass.
        var (sim, _) = Pass();
        var house = sim.Content.Building("house");
        Assert.True(sim.Automation.FindRoom(0, house, 29, 40, 1, out _, out _));
        Assert.False(sim.Automation.FindRoom(0, house, 29, 40, 1, out _, out _, growRoom: true));
        // Wherever it goes, the ground it grows onto is level with it.
        Assert.True(sim.Automation.FindRoom(0, house, 29, 40, 20, out int x, out int z, growRoom: true));
        var (x0, z0, x1, z1) = AutomationSystem.Grown(house, x, z);
        int level = Walk.GroundLevel(sim.World, x + 2, z + 2);
        for (int cz = z0; cz <= z1; cz++)
        for (int cx = x0; cx <= x1; cx++)
            Assert.InRange(Walk.GroundLevel(sim.World, cx, cz), level - 1, level + 1);
    }

    [Fact]
    public void AGovernorKeepsThePassOpenAndItsDoorsJoined()
    {
        var (sim, hall) = Pass();
        for (int k = 0; k < 6; k++) sim.SpawnUnit(0, "worker", 20 + k, 28);
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        RunFull(sim, 3, 15 * 60 * Tps);
        foreach (var b in sim.Buildings.All.Where(b => b.Owner == 0 && !b.Def.Walkable))
        {
            var (x0, z0, x1, z1) = AutomationSystem.Grown(b.Def, b.X, b.Z);
            Assert.False(Fills(x0, z0, x1, z1), $"{b.Def.Id} at ({b.X}, {b.Z}) fills the pass");
        }
    }
}
