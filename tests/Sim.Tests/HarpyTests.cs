using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Harpies, the first flyers: eyries on the highest hilltops; flying straight over walls and water 6 blocks over the
/// ground, out of reach of anyone fighting on foot; diving to strike and staying down a moment after; picking off workers
/// and stragglers before soldiers in company; snatching what a worker carries and flying it home to the hoard; raiding
/// storage over the walls.
/// </summary>
public class HarpyTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0;

    private static Simulation Flat(int x = 128, int y = 32, int z = 96) => TestWorlds.Sim(TestWorlds.Flat(x, y, z, 3));
    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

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
    public void HarpiesFlyAndNestOnTheHills()
    {
        var db = ContentDb.Default;
        var harpy = db.Unit("harpy");
        Assert.Equal(UnitRole.Monster, harpy.Role);
        Assert.True(harpy.Flies);
        Assert.Equal((6, 30, true), (harpy.Flight!.Height, harpy.Flight.LowTicks, harpy.Flight.Snatch));
        var lair = harpy.Lair!;
        Assert.Equal(Biome.Hills, lair.Biome);
        Assert.True(lair.Perch);
        Assert.Same(db.Building("harpy_eyrie"), lair.Totem);
        Assert.Equal((3, 45 * Tps, 6), (lair.Pack, lair.GrowTicks, lair.GrowTo));
        Assert.Equal((720 * Tps, 240 * Tps, 3, 20), (lair.Raid!.FirstTicks, lair.Raid.EveryTicks, lair.Raid.Party, lair.Raid.Carry));
        Assert.Same(db.Relic("storm_pinion"), lair.PrizeFor(db.Faction("settlers"))!.Relic);
        Assert.Contains(harpy, db.WildMonsters);
        // The wild flyers (gargoyles in GargoyleTests); the players' flyers are in FlyerTests.
        Assert.Equal(new[] { "harpy", "dragon", "gargoyle" }, db.Units.Where(u => u.Flies && u.Role == UnitRole.Monster).Select(u => u.Id));
    }

    [Fact]
    public void ShipsAndMachinesDoNotFly()
    {
        var files = ContentTests.Files();
        files["units.json"] = files["units.json"].Replace("\"machine\": true,", "\"machine\": true, \"flies\": { },");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.Contains("does not fly (\"flies\")"));
    }

    /// <summary>
    /// A wall 8 high and a moat in front of it cut the map in two: a spearman sent across gets nowhere, a harpy flies
    /// straight over both, 6 blocks over the wall's top, and lands where it was sent.
    /// </summary>
    [Fact]
    public void AHarpyFliesOverWallsAndWater()
    {
        var sim = Flat();
        var w = sim.World;
        for (int x = 0; x < w.SizeX; x++)
        {
            for (int y = 3; y <= 10; y++) w.Set(x, y, 48, BlockType.Stone);
            for (int z = 44; z <= 46; z++) w.Set(x, 2, z, BlockType.Water);
        }
        int harpy = sim.SpawnUnit(Simulation.WildPlayer, "harpy", 60, 20);
        int spear = sim.SpawnUnit(Settlers, "spearman", 64, 20);
        sim.Schedule(sim.Tick, new MoveCommand(Simulation.WildPlayer, new[] { harpy }, 60, 80));
        sim.Schedule(sim.Tick, new MoveCommand(Settlers, new[] { spear }, 64, 80));
        int highest = 0;
        RunUntil(sim, () =>
        {
            int i = Index(sim, harpy);
            if (sim.Units.Z[i].FloorToInt() == 48) highest = Math.Max(highest, sim.Units.Y[i]);
            return sim.Units.Order[i] == UnitOrder.Idle && sim.Units.Z[i] > Fix64.FromInt(78);
        }, 30 * Tps, "the harpy flies over the wall");
        Assert.True(highest >= 11 + 6, $"over the wall at {highest}");
        sim.Run(2 * Tps);
        int h = Index(sim, harpy);
        Assert.Equal(Walk.GroundLevel(w, sim.Units.X[h].FloorToInt(), sim.Units.Z[h].FloorToInt()), sim.Units.Y[h]); // landed with nothing to do
        Assert.True(sim.Units.Z[Index(sim, spear)] < Fix64.FromInt(48));
    }

    /// <summary>A harpy flying over a line of spearmen is out of their reach; flying over a line of archers it is shot.</summary>
    [Fact]
    public void OnlyShotsReachAHarpyInTheAir()
    {
        int Flown(string troop)
        {
            var sim = Flat();
            for (int k = 0; k < 6; k++) sim.SpawnUnit(Settlers, troop, 60 + (k % 2) * 2, 30 + k * 4);
            int harpy = sim.SpawnUnit(Simulation.WildPlayer, "harpy", 61, 10);
            sim.Units.Y[Index(sim, harpy)] = 9;
            sim.Schedule(sim.Tick, new MoveCommand(Simulation.WildPlayer, new[] { harpy }, 61, 90));
            int lowest = int.MaxValue;
            for (int t = 0; t < 14 * Tps && Index(sim, harpy) >= 0; t++)
            {
                sim.Step();
                int i = Index(sim, harpy);
                if (i >= 0 && sim.Units.Z[i] > Fix64.FromInt(26) && sim.Units.Z[i] < Fix64.FromInt(54)) lowest = Math.Min(lowest, sim.Units.Y[i]);
            }
            Assert.True(lowest >= 3 + 6, $"flew over at {lowest}");
            int j = Index(sim, harpy);
            return j < 0 ? 0 : sim.Units.Hp[j];
        }
        int max = ContentDb.Default.Unit("harpy").MaxHp;
        Assert.Equal(max, Flown("spearman"));
        Assert.True(Flown("archer") < max);
    }

    /// <summary>
    /// One of an eyrie's harpies dives on a worker carrying wood (not on the two spearmen standing nearer): it is down at the
    /// worker's level as it strikes, snatches the wood, stays down a moment, climbs away and takes the wood to the hoard.
    /// </summary>
    [Fact]
    public void AHarpyDivesOnAWorkerAndSnatchesItsLoad()
    {
        var sim = Flat();
        var lair = sim.Monsters.Place(sim.Content.Unit("harpy"), 90, 48)!;
        Assert.NotNull(sim.Monsters.TotemOf(lair));
        Assert.Equal("harpy_eyrie", sim.Monsters.TotemOf(lair)!.Def.Id);
        int worker = sim.SpawnUnit(Settlers, "worker", 90, 60);
        int w = Index(sim, worker);
        sim.Units.Carry[w] = Good.Wood;
        sim.Units.CarryAmount[w] = 15;
        sim.SpawnUnit(Settlers, "spearman", 82, 58);
        sim.SpawnUnit(Settlers, "spearman", 83, 58);
        int full = sim.Units.Hp[w];
        RunUntil(sim, () => sim.Units.Hp[Index(sim, worker)] < full, 30 * Tps, "a harpy strikes the worker");
        int harpy = lair.Loads.Single().Id; // the one that struck it snatched its load
        int h = Index(sim, harpy);
        w = Index(sim, worker);
        Assert.InRange(sim.Units.Y[h] - sim.Units.Y[w], -1, 1);
        Assert.Equal(sim.Content.Unit("harpy").Flight!.LowTicks - 1, sim.Units.Low[h]); // a tick of it already gone by
        Assert.Equal(0, sim.Units.CarryAmount[w]);
        Assert.Equal((harpy, Good.Wood, 15), lair.Loads.Single());
        Assert.Equal(1, lair.Snatched);
        Assert.Contains(harpy, lair.Raiders);
        // Down a moment, then up and away.
        sim.Run(sim.Content.Unit("harpy").Flight!.LowTicks - 3);
        Assert.False(sim.Combat.Aloft(Index(sim, harpy)));
        sim.Run(5 * UnitMovement.ClimbTicks);
        Assert.True(sim.Combat.Aloft(Index(sim, harpy)));
        RunUntil(sim, () => lair.Raiders.Count == 0, 60 * Tps, "the harpy takes the wood home");
        Assert.Equal(15, lair.Hoard[(int)Good.Wood]);
    }

    /// <summary>A wild harpy weighs a soldier with company as twice as far off as a worker, and a soldier alone as near as it is.</summary>
    [Fact]
    public void HarpiesPickOffWorkersAndStragglers()
    {
        int Picked(bool pair)
        {
            var sim = Flat();
            int harpy = sim.SpawnUnit(Simulation.WildPlayer, "harpy", 60, 40);
            int worker = sim.SpawnUnit(Settlers, "worker", 60, 52);
            int soldier = sim.SpawnUnit(Settlers, "spearman", 60, 32);
            if (pair) sim.SpawnUnit(Settlers, "spearman", 61, 31);
            RunUntil(sim, () => sim.Units.Target[Index(sim, harpy)] != 0, 5 * Tps, "the harpy picks its prey");
            int t = sim.Units.Target[Index(sim, harpy)];
            return t == worker ? 0 : t == soldier ? 1 : 2;
        }
        Assert.Equal(0, Picked(pair: true));
        Assert.Equal(1, Picked(pair: false));
    }

    /// <summary>
    /// Behind a stone ring 8 high round the town hall, the storage is out of the gnolls' way but not the harpies': on the
    /// twelfth minute three fly over the wall, each snatches 20 food and flies it home.
    /// </summary>
    [Fact]
    public void HarpiesRaidOverTheWalls()
    {
        var sim = Flat();
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 10, 40)!;
        Array.Clear(hall.Stock);
        hall.Stock[(int)Good.Food] = 300;
        var w = sim.World;
        for (int x = hall.X - 4; x <= hall.MaxX + 4; x++)
        for (int z = hall.Z - 4; z <= hall.MaxZ + 4; z++)
        {
            bool edge = x == hall.X - 4 || x == hall.MaxX + 4 || z == hall.Z - 4 || z == hall.MaxZ + 4;
            if (edge && w.InBounds(x, 0, z)) for (int y = 3; y <= 10; y++) w.Set(x, y, z, BlockType.Stone);
        }
        var lair = sim.Monsters.Place(sim.Content.Unit("harpy"), 100, 48)!;
        RunUntil(sim, () => lair.Loads.Count == 3, 820 * Tps, "three harpies snatch food from behind the wall");
        Assert.All(lair.Loads, l => Assert.Equal((Good.Food, 20), (l.Good, l.Amount)));
        Assert.Equal(240, hall.Stock[(int)Good.Food]);
        RunUntil(sim, () => lair.Raiders.Count == 0, 90 * Tps, "they fly it home");
        Assert.Equal(60, lair.Hoard[(int)Good.Food]);
    }

    /// <summary>Harpies out on a raid fly straight over spearmen in their way, after the goods and not a fight.</summary>
    [Fact]
    public void RaidingHarpiesFlyOverSoldiersToTheGoods()
    {
        var sim = Flat();
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 10, 40)!;
        Array.Clear(hall.Stock);
        hall.Stock[(int)Good.Food] = 300;
        var spears = Enumerable.Range(0, 6).Select(k => sim.SpawnUnit(Settlers, "spearman", 50 + 4 * k, 44)).ToList();
        var hp = spears.Select(id => sim.Units.Hp[Index(sim, id)]).ToList();
        var lair = sim.Monsters.Place(sim.Content.Unit("harpy"), 100, 48)!;
        RunUntil(sim, () => lair.Raiders.Count > 0, 820 * Tps, "the eyrie sends a raid");
        Assert.All(lair.Raiders, id => Assert.Equal(UnitOrder.Move, sim.Units.Order[Index(sim, id)]));
        RunUntil(sim, () => lair.Loads.Count == 3, 60 * Tps, "three harpies take food from the hall");
        Assert.Equal(hp, spears.Select(id => sim.Units.Hp[Index(sim, id)]));
    }

    /// <summary>An eyrie placed in test mode sends its first raid within seconds, so it can be watched.</summary>
    [Fact]
    public void AnEyrieInTestModeRaidsAtOnce()
    {
        var sim = Flat();
        sim.TestMode = true;
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 10, 40)!;
        hall.Stock[(int)Good.Food] = 300;
        sim.Schedule(sim.Tick, new SandboxLairCommand(Settlers, "harpy", 100, 48));
        sim.Step();
        var lair = sim.Monsters.Lairs.Single(l => l.Monster.Id == "harpy");
        Assert.True(lair.NextRaid <= sim.Tick + Rts.Sim.Sandbox.SandboxSystem.SandboxRaidTicks);
        Assert.True(lair.Pack.Count > lair.Monster.Lair!.Raid!.Party); // hatched up to raiding strength at once
        RunUntil(sim, () => lair.Raiders.Count > 0, 10 * Tps, "the eyrie sends a raid");
    }

    /// <summary>The default map has harpy eyries in the hills, each on the highest ground round it, the same for the same seed.</summary>
    [Fact]
    public void EyriesStandOnTheHilltops()
    {
        Simulation Match()
        {
            var sim = new Simulation(1234, RegionGenerator.DefaultSize, RegionGenerator.DefaultHeight, RegionGenerator.DefaultSize);
            sim.PlaceStartingBuildings();
            sim.SpawnStartingUnits(24);
            sim.SpawnLairs();
            sim.SpawnCities();
            return sim;
        }
        var a = Match();
        var eyries = a.Monsters.Lairs.Where(l => l.Monster.Id == "harpy").ToList();
        Assert.NotEmpty(eyries);
        foreach (var l in eyries)
        {
            Assert.Equal(Biome.Hills, a.Map.BiomeAt(l.X, l.Z));
            Assert.NotNull(a.Monsters.TotemOf(l));
        }
        var b = Match();
        Assert.Equal(eyries.Select(l => (l.X, l.Z)), b.Monsters.Lairs.Where(l => l.Monster.Id == "harpy").Select(l => (l.X, l.Z)));
        Assert.Equal(a.StateHash(), b.StateHash());
    }
}
