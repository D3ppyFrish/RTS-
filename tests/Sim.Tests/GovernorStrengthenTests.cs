using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Issue #423: a governor strengthens the wall it lays, a tier at a time, out of goods it can spare.</summary>
public class GovernorStrengthenTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int R = AutomationSystem.WallRing;

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit at {x},{z}");

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what, Action? each = null)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
            each?.Invoke();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    /// <summary>
    /// Player 0's town hall with its middle at (63, 63) on a 128-column flat map, its barracks and four watchtowers
    /// up, <see cref="AutomationSystem.WallWorkers"/> workers, and its ring wall already standing finished: walls of
    /// <paramref name="wall"/> (those on the east side of <paramref name="east"/> if given) with a gate of
    /// <paramref name="gate"/> 3 wide in the middle of each side. No governor yet.
    /// </summary>
    private static (Simulation Sim, Building Hall, int Cx, int Cz) RingedTown(string wall = "barrier", string gate = "barrier_gate",
        string? east = null, int wood = 5000, int stone = 5000, bool barracks = true, bool held = false)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, 3));
        var hall = Place(sim, 0, "town_hall", 60, 60);
        hall.Stock[(int)Good.Wood] = wood;
        hall.Stock[(int)Good.Food] = 5000;
        hall.Stock[(int)Good.Stone] = stone;
        int cx = hall.X + hall.Def.SizeX / 2, cz = hall.Z + hall.Def.SizeZ / 2;
        if (barracks) Place(sim, 0, "barracks", cx - 3, cz + 12);
        foreach (var (dx, dz) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) })
            Place(sim, 0, "watchtower", cx + dx * AutomationSystem.TowerRing - 1, cz + dz * AutomationSystem.TowerRing - 1);
        for (int x = cx - R; x <= cx + R; x++)
        for (int z = cz - R; z <= cz + R; z++)
        {
            if (Math.Max(Math.Abs(x - cx), Math.Abs(z - cz)) != R) continue;
            bool middle = Math.Abs(x - cx) <= 1 || Math.Abs(z - cz) <= 1;
            string kind = east != null && x == cx + R ? east : wall;
            Place(sim, 0, middle ? GateOf(kind, gate) : kind, x, z);
        }
        var workers = new int[AutomationSystem.WallWorkers];
        for (int k = 0; k < workers.Length; k++) workers[k] = sim.SpawnUnit(0, "worker", cx - 6 + k, cz + 6);
        if (held) sim.Schedule(0, new StopCommand(0, workers)); // held by an order of the player's: they gather nothing
        return (sim, hall, cx, cz);
    }

    private static string GateOf(string wall, string gate) => wall switch
    {
        "barrier" => "barrier_gate",
        "wooden_wall" => "wooden_gate",
        "stone_wall" => "stone_gate",
        _ => gate,
    };

    private static List<Building> Ring(Simulation sim, int cx, int cz) =>
        sim.Buildings.All.Where(b => b.Owner == 0 && b.Def.IsWall && b.Def.FacingOf == null && !b.Planned
            && Math.Max(Math.Abs(b.X - cx), Math.Abs(b.Z - cz)) == R).ToList();

    private static int Upgrading(Simulation sim, int cx, int cz) =>
        Ring(sim, cx, cz).Sum(b => b.Upgrade == null ? 0 : b.Upgrade.Facing != null ? 3 : 1);

    [Fact]
    public void ADefenceGovernorUpgradesItsBarriersToWoodenWallsAFewAtATime()
    {
        var (sim, hall, cx, cz) = RingedTown();
        // A barrier line of the player's own outside the ring: not the governor's to strengthen.
        for (int x = cx - 5; x <= cx + 5; x++) Place(sim, 0, "barrier", x, cz + R + 8);
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Defence));
        int most = 0;
        RunUntil(sim, () => Ring(sim, cx, cz).All(b => b.Def.Tier == 1 && b.Upgrade == null), 15 * 60 * Tps, "the ring all wooden",
            () => most = Math.Max(most, Upgrading(sim, cx, cz)));
        Assert.InRange(most, 1, AutomationSystem.StrengthenSites);
        Assert.All(Ring(sim, cx, cz), b => Assert.Contains(b.Def.Id, new[] { "wooden_wall", "wooden_gate" }));
        // No masonry: nothing goes on to stone.
        sim.Run(60 * Tps);
        Assert.All(Ring(sim, cx, cz), b => Assert.Null(b.Upgrade));
        // The player's own line elsewhere is left as it is.
        Assert.All(sim.Buildings.All.Where(b => b.Owner == 0 && b.Def.IsWall && b.Z == cz + R + 8), b => Assert.Equal("barrier", b.Def.Id));
    }

    [Fact]
    public void EveryColumnIsWoodenBeforeAnyGoesToStone()
    {
        var (sim, hall, cx, cz) = RingedTown(wall: "wooden_wall", east: "barrier");
        sim.Economy.Grant(0, sim.Content.Tech("masonry"));
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Defence));
        RunUntil(sim, () => Ring(sim, cx, cz).Any(b => b.Def.Tier == 2 || b.Upgrade is { Tier: 2 }), 15 * 60 * Tps, "a column going to stone",
            () => Assert.False(Ring(sim, cx, cz).Any(b => b.Upgrade is { Tier: 2 }) && Ring(sim, cx, cz).Any(b => b.Def.Tier == 0),
                "stone ordered while barriers stand"));
        Assert.DoesNotContain(Ring(sim, cx, cz), b => b.Def.Tier == 0);
        RunUntil(sim, () => Ring(sim, cx, cz).Count(b => b.Def.Id == "stone_wall") >= 4, 15 * 60 * Tps, "stone walls",
            () => Assert.InRange(Upgrading(sim, cx, cz), 0, AutomationSystem.StrengthenSites));
    }

    [Fact]
    public void ItUpgradesOnlyOutOfWhatItCanSpare()
    {
        const int wood = 160;
        var (sim, hall, cx, cz) = RingedTown(wood: wood);
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Defence));
        sim.Run(3 * 60 * Tps);
        int upgraded = Ring(sim, cx, cz).Count(b => b.Def.Tier == 1 || b.Upgrade != null);
        Assert.True(upgraded > 0, "nothing upgraded");
        // A wooden wall is 3 wood more and a wooden gate 5: never past the 100 kept in hand.
        Assert.True(upgraded * 3 <= wood - AutomationSystem.StrengthenSpareWood, $"{upgraded} columns upgraded");
    }

    [Fact]
    public void StoneWallsLeaveStoneInHand()
    {
        // Its workers are held, so no stone comes in, and a quarry is up, so it does not want one.
        var (sim, hall, cx, cz) = RingedTown(wall: "wooden_wall", stone: 85, held: true);
        Place(sim, 0, "quarry", cx + 12, cz - 20);
        sim.Economy.Grant(0, sim.Content.Tech("masonry"));
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Defence));
        sim.Run(60 * Tps);
        // A stone wall is 10 stone and a stone gate 12: 25 to spare is two columns at most, and 60 stay in hand.
        int ordered = Ring(sim, cx, cz).Count(b => b.Def.Tier == 2 || b.Upgrade != null);
        Assert.InRange(ordered, 1, 2);
        Assert.True(sim.Economy.Stock(0, Good.Stone) >= AutomationSystem.StrengthenSpareStone, $"{sim.Economy.Stock(0, Good.Stone)} stone left");
    }

    [Fact]
    public void AGrowthGovernorLeavesTheWallAlone()
    {
        var (sim, hall, cx, cz) = RingedTown();
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        sim.Run(2 * 60 * Tps);
        Assert.All(Ring(sim, cx, cz), b => Assert.True(b.Def.Tier == 0 && b.Upgrade == null));
    }

    [Fact]
    public void ADefenceGovernorRecommendsMasonryForItsWoodenWall()
    {
        var (sim, hall, cx, cz) = RingedTown(wall: "wooden_wall");
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Defence));
        sim.Step();
        var masonry = sim.Content.Tech("masonry");
        var seen = new List<string>();
        for (int k = 0; k < 12; k++)
        {
            var advice = sim.Automation.Recommend(0);
            Assert.NotNull(advice);
            seen.Add(advice!.Value.Tech.Id);
            if (advice.Value.Building?.Id is "stone_wall" or "stone_gate")
            {
                Assert.True(advice.Value.Tech == masonry || masonry.Requires.Contains(advice.Value.Tech), advice.Value.Tech.Id);
                return;
            }
            sim.Economy.Grant(0, advice.Value.Tech);
        }
        Assert.Fail($"masonry never recommended: {string.Join(", ", seen)}");
    }
}
