using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Skinchangers: the enemy that wins by deceit (MonsterSystem.Skinchangers.cs). A hollow in the forest sends its raider
/// in the shape of a worker of the player it raids: nobody fights it on their own, it fights nobody, it wrecks a
/// workshop's works and robs the storage, and slips away home. A blow, a soldier watching it long enough, or anyone near
/// right after its mischief unmasks it; a governed town raises the hue and cry, and computer players send soldiers to look.
/// </summary>
public class SkinchangerTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0;
    private const int Ground = 6;

    /// <summary>A flat map with a town hall and a barracks in the west and a skinchanger hollow in the east, ready to raid in a second.</summary>
    private static (Simulation Sim, Building Hall, Building Barracks, Lair Lair) Setup()
    {
        var w = TestWorlds.Flat(160, 24, 96, Ground);
        var sim = TestWorlds.Sim(w);
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 20, 40)!;
        Array.Clear(hall.Stock);
        hall.Stock[(int)Good.Food] = 400;
        hall.Stock[(int)Good.Wood] = 100;
        var barracks = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("barracks"), 20, 54)!;
        barracks.Stock[(int)Good.Wood] = 40;
        var lair = sim.Monsters.Place(sim.Content.Unit("skinchanger"), 130, 46)!;
        sim.Monsters.ReadyRaid(lair, Tps);
        return (sim, hall, barracks, lair);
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

    private static int Raider(Simulation sim, Lair lair) => sim.Units.IndexOf(lair.Raiders[0]);

    [Fact]
    public void SkinchangersDenInTheForestAndGoInDisguise()
    {
        var db = ContentDb.Default;
        var sc = db.Unit("skinchanger");
        Assert.Equal(UnitRole.Monster, sc.Role);
        var lair = sc.Lair!;
        Assert.Equal(Biome.Forest, lair.Biome);
        Assert.Same(db.Building("skin_hollow"), lair.Totem);
        Assert.Equal(1, lair.Raid!.Party);
        var g = lair.Guise!;
        Assert.Equal((4, 5 * Tps, 2, 6 * Tps, 60 * Tps, 25), (g.Spot, g.WatchTicks, g.Acts, g.WorkTicks, g.StallTicks, g.Spoil));
        Assert.Contains(sc, db.WildMonsters);
        Assert.All(db.WildMonsters.Where(u => u != sc), u => Assert.Null(u.Lair!.Guise));
    }

    [Fact]
    public void AGuiseNeedsARaid()
    {
        var files = ContentTests.Files();
        files["units.json"] = files["units.json"].Replace("\"raid\": { \"first\": 1500, \"every\": 360, \"party\": 1, \"range\": 220, \"carry\": 30, \"give\": 420 },", "");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.Contains("a lair that goes in \"guise\" needs a \"raid\""));
    }

    /// <summary>
    /// The raider takes a worker's shape and walks in; a spearman standing in the open far from where it goes leaves it be;
    /// it wrecks the barracks (idle, a quarter of its goods spoiled), robs the hall and slips home, where the goods go on
    /// the hoard.
    /// </summary>
    [Fact]
    public void ASkinchangerWalksInWrecksAWorkshopRobsTheStorageAndSlipsAway()
    {
        var (sim, hall, barracks, lair) = Setup();
        var u = sim.Units;
        int bystander = u.IndexOf(sim.SpawnUnit(Settlers, "spearman", 60, 84));
        RunUntil(sim, () => lair.Raiders.Count > 0, 3 * Tps, "a raid sent");
        int sc = Raider(sim, lair);
        Assert.Equal(Settlers, sim.Monsters.GuiseOf(sc));
        RunUntil(sim, () => barracks.Sabotaged > 0, 120 * Tps, "the barracks wrecked");
        Assert.True(barracks.Stock[(int)Good.Wood] <= 30, "a quarter spoiled");
        Assert.Equal(0, u.Target[sim.Units.IndexOf(u.Id[bystander])]); // nobody went for it
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.Mischief && e.Detail == (int)MischiefKind.Wrecked && e.Player == Settlers);
        RunUntil(sim, () => lair.Loads.Count > 0, 60 * Tps, "the hall robbed");
        Assert.Equal(370, hall.Stock[(int)Good.Food]);
        Assert.Equal(Settlers, sim.Monsters.GuiseOf(Raider(sim, lair))); // still in disguise
        RunUntil(sim, () => lair.Raiders.Count == 0, 120 * Tps, "home with the goods");
        Assert.Equal(30, lair.Hoard[(int)Good.Food]);
        Assert.Equal(0, sim.Monsters.Unmaskings);
        Assert.Empty(sim.Monsters.Impostors);
    }

    /// <summary>A soldier who comes and stands by the "worker" at its mischief watches it long enough and sees through it; it turns on him.</summary>
    [Fact]
    public void ASoldierWhoWatchesItLongEnoughUnmasksIt()
    {
        var (sim, _, barracks, lair) = Setup();
        var u = sim.Units;
        RunUntil(sim, () => lair.Raiders.Count > 0 && sim.Monsters.ImpostorOf(lair.Raiders[0]) is { State: GuiseState.Working }, 120 * Tps, "at its mischief");
        int sc = Raider(sim, lair);
        int watcher = sim.SpawnUnit(Settlers, "spearman", u.X[sc].FloorToInt() + 2, u.Z[sc].FloorToInt());
        RunUntil(sim, () => sim.Monsters.Unmaskings > 0, 6 * Tps, "unmasked");
        Assert.Equal(0, barracks.Sabotaged); // seen through before it was done
        Assert.Equal(0, sim.Events.All.Last(x => x.Kind == GameEventKind.Unmasked).Detail);
        Assert.Equal(-1, sim.Monsters.GuiseOf(sc));
        Assert.Equal(watcher, u.Target[sc]);
        Assert.Equal(GuiseState.Unmasked, sim.Monsters.ImpostorOf(u.Id[sc])!.State);
    }

    /// <summary>A unit ordered to attack the "worker" strikes it, and the blow shows what it is.</summary>
    [Fact]
    public void ABlowUnmasksIt()
    {
        var (sim, _, _, lair) = Setup();
        var u = sim.Units;
        RunUntil(sim, () => lair.Raiders.Count > 0, 3 * Tps, "a raid sent");
        int sc = Raider(sim, lair);
        int archer = sim.SpawnUnit(Settlers, "archer", u.X[sc].FloorToInt() - 6, u.Z[sc].FloorToInt());
        sim.Schedule(sim.Tick, new AttackCommand(Settlers, new[] { archer }, u.Id[sc]));
        RunUntil(sim, () => sim.Monsters.Unmaskings > 0, 30 * Tps, "struck and unmasked");
        Assert.Equal(2, sim.Events.All.Last(x => x.Kind == GameEventKind.Unmasked).Detail);
    }

    /// <summary>Right after its mischief, a soldier well beyond the watching reach who sees it catches it in the act.</summary>
    [Fact]
    public void ItIsCaughtInTheActRightAfterItsMischief()
    {
        var (sim, _, barracks, lair) = Setup();
        var u = sim.Units;
        RunUntil(sim, () => barracks.Sabotaged > 0, 120 * Tps, "the barracks wrecked");
        int sc = Raider(sim, lair);
        Assert.Equal(0, sim.Monsters.Unmaskings);
        sim.SpawnUnit(Settlers, "spearman", u.X[sc].FloorToInt() + 6, u.Z[sc].FloorToInt());
        RunUntil(sim, () => sim.Monsters.Unmaskings > 0, Tps, "caught in the act");
        Assert.Equal(1, sim.Events.All.Last(x => x.Kind == GameEventKind.Unmasked).Detail);
    }

    /// <summary>A governed town raises the hue and cry where mischief was done: its town guard goes there to search.</summary>
    [Fact]
    public void AGovernedTownRaisesTheHueAndCry()
    {
        var (sim, hall, barracks, lair) = Setup();
        sim.Schedule(0, new GovernCommand(Settlers, hall.Id, GovernorFocus.Defence));
        RunUntil(sim, () => barracks.Sabotaged > 0, 120 * Tps, "the barracks wrecked");
        Assert.True(hall.SearchUntil > sim.Tick);
        Assert.Equal((barracks.X + barracks.Def.SizeX / 2, barracks.Z + barracks.Def.SizeZ / 2), (hall.SearchX, hall.SearchZ));
    }

    /// <summary>Nobody's automation takes a skinchanger in disguise for a danger: workers do not run, the governor sees no enemy coming.</summary>
    [Fact]
    public void InDisguiseItIsNobodysDanger()
    {
        var (sim, hall, _, lair) = Setup();
        sim.Schedule(0, new GovernCommand(Settlers, hall.Id, GovernorFocus.Defence));
        RunUntil(sim, () => lair.Raiders.Count > 0 && sim.Units.X[Raider(sim, lair)].FloorToInt() < 40, 120 * Tps, "in the town");
        Assert.Equal(0, hall.AlarmUntil);
        Assert.False(sim.Economy.EnemyNear(hall, 40));
    }

    /// <summary>A computer player sends soldiers to the storage a skinchanger will rob next, and they unmask it there.</summary>
    [Fact]
    public void AComputerPlayerSendsSoldiersToLookWhereMischiefWasDone()
    {
        var (sim, hall, barracks, lair) = Setup();
        var ai = new AiPlayer(Settlers, 1, AiLevel.Normal);
        // Soldiers standing idle out of the way, on the far side of the hall.
        for (int k = 0; k < 3; k++) sim.SpawnUnit(Settlers, "spearman", 12 + k * 2, 30);
        RunUntil(sim, () => barracks.Sabotaged > 0, 120 * Tps, "the barracks wrecked");
        // With the storage still to rob, the soldiers are sent there to lie in wait, not to the wrecked barracks.
        Assert.Equal((hall.X + hall.Def.SizeX / 2, hall.Z + hall.Def.SizeZ / 2), sim.Monsters.LastMischief(Settlers, Tps) is var (x, z, _) ? (x, z) : (-1, -1));
        for (int t = 0; t < 60 * Tps && sim.Monsters.Unmaskings == 0; t++)
        {
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        Assert.True(sim.Monsters.Unmaskings > 0, "the soldiers sent found it");
    }

    /// <summary>A town walled from edge to edge but for its own gate: the "worker" is let in by the gate, as one of theirs would be.</summary>
    [Fact]
    public void TheGatesLetItInAsOneOfTheirs()
    {
        var (sim, _, barracks, lair) = Setup();
        for (int z = 0; z < 96; z++)
            if (z != 46) sim.Economy.PlaceFinished(Settlers, sim.Content.Building("stone_wall"), 60, z);
        Assert.NotNull(sim.Economy.PlaceFinished(Settlers, sim.Content.Building("stone_gate"), 60, 46));
        RunUntil(sim, () => barracks.Sabotaged > 0, 150 * Tps, "in through the gate to wreck the barracks");
    }

    /// <summary>The default map has skin hollows deep in the forest, the forest all round each, empty at first, the same for the same seed.</summary>
    [Fact]
    public void TheDefaultMapHasSkinHollowsDeepInTheForest()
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
        // Only marked at first: nothing of a hollow is in the world until its first skinchanger comes home.
        Assert.DoesNotContain(a.Monsters.Lairs, l => l.Monster.Id == "skinchanger");
        var hollows = a.Monsters.ComingHollows.ToList();
        Assert.NotEmpty(hollows);
        int d = MonsterSystem.HollowDepth;
        foreach (var (x, z, _) in hollows)
            foreach (var (dx, dz) in new[] { (0, 0), (d, 0), (-d, 0), (0, d), (0, -d), (d, d), (-d, -d), (d, -d), (-d, d) })
                Assert.Equal(Biome.Forest, a.Map.BiomeAt(x + dx, z + dz));
        var b = Match();
        Assert.Equal(hollows, b.Monsters.ComingHollows);
        // It comes "pack" times "grow" seconds before the first raid, so the pack is whole by then.
        var def = a.Content.WildMonsters.First(m => m.Id == "skinchanger").Lair!;
        long at = def.Raid!.FirstTicks - def.Pack * def.GrowTicks;
        Assert.All(hollows, h => Assert.Equal(at, h.At));
        while (b.Tick <= at) b.Step();
        Assert.Empty(b.Monsters.ComingHollows);
        var come = b.Monsters.Lairs.Where(l => l.Monster.Id == "skinchanger").ToList();
        Assert.Equal(hollows.Select(h => (h.X, h.Z)), come.Select(l => (l.X, l.Z)));
        Assert.All(come, l => { Assert.NotNull(b.Monsters.TotemOf(l)); Assert.Single(l.Pack); });
    }
}
