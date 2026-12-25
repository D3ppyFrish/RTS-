using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The hydra, the map's roaming boss: it sleeps in its swamp until the twentieth minute, then crosses the map to each
/// player's town in turn, fighting whatever it meets, smashes the buildings round the storage it made for for a minute and
/// goes home to rest. Whoever kills it gets its hoard and the hydra scale it drops where it fell.
/// </summary>
public class HydraTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0;

    private static Simulation Flat() => TestWorlds.Sim(TestWorlds.Flat(160, 16, 96, 3));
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
    public void TheHydraIsARoamingBossOfTheSwamp()
    {
        var db = ContentDb.Default;
        var hydra = db.Unit("hydra");
        Assert.Equal(UnitRole.Monster, hydra.Role);
        Assert.Contains(hydra, db.WildMonsters);
        var lair = hydra.Lair!;
        Assert.Equal((Biome.Swamp, 1, 1), (lair.Biome, lair.Count, lair.Pack));
        var rampage = lair.Rampage!;
        Assert.Equal((1200 * Tps, 60 * Tps, 150 * Tps, 300 * Tps), (rampage.FirstTicks, rampage.StayTicks, rampage.RestTicks, rampage.GiveUpTicks));
        Assert.Same(db.Relic("hydra_scale"), rampage.Relic);
        Assert.Equal((60, 5), (rampage.Relic!.Hp, rampage.Relic.Damage));
        Assert.True(hydra.Splash > Fix64.Zero);
        // No other monster rampages.
        Assert.All(db.WildMonsters.Where(u => u != hydra && u.Dragon == null), u => Assert.Null(u.Lair!.Rampage)); // the dragon rampages too (DragonTests)
    }

    [Fact]
    public void ARoamingBossKeepsToItsOwnWays()
    {
        var files = ContentTests.Files();
        files["units.json"] = files["units.json"].Replace("\"rampage\": { \"first\": 1200,", "\"roam\": 20, \"rampage\": { \"first\": 1200,");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.StartsWith("units.json: unit 'hydra', lair: a roaming boss (\"rampage\")"));

        files = ContentTests.Files();
        files["units.json"] = files["units.json"].Replace("\"relic\": \"hydra_scale\"", "\"relic\": \"no_such_scale\"");
        e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.Contains("\"relic\" is \"no_such_scale\""));
    }

    /// <summary>
    /// The hydra sleeps at its den bearing the hydra scale; at the twentieth minute it sets out for the town hall, the
    /// player is told, it gets there and batters the hall, then after its minute of smashing goes home to rest.
    /// </summary>
    [Fact]
    public void TheHydraWakesSmashesATownAndGoesHome()
    {
        var sim = Flat();
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 10, 40)!;
        var lair = sim.Monsters.Place(sim.Content.Unit("hydra"), 140, 48)!;
        int hydra = Assert.Single(lair.Pack);
        Assert.Same(sim.Content.Relic("hydra_scale"), sim.RelicOf(Index(sim, hydra)));
        Assert.Equal(2400 + 60, sim.Units.Hp[Index(sim, hydra)]);
        Assert.Equal(RampageState.Asleep, lair.Rampage);

        sim.Run(1190 * Tps);
        Assert.Equal(RampageState.Asleep, lair.Rampage);
        Assert.DoesNotContain(sim.Events.All, ev => ev.Kind == GameEventKind.BossRampage);

        RunUntil(sim, () => lair.Rampage == RampageState.Marching, 20 * Tps, "the hydra sets out");
        Assert.Equal((Settlers, hall.Id), (lair.RampagePlayer, lair.RampageTarget));
        Assert.Contains(sim.Events.All, ev => ev.Kind == GameEventKind.BossRampage && ev.Player == Settlers && ev.Subject == lair.Id);

        int hp = hall.Health;
        RunUntil(sim, () => lair.Rampage == RampageState.Ravaging, 120 * Tps, "the hydra reaches the town");
        Assert.Equal(1, lair.Rampages);
        RunUntil(sim, () => hall.Health < hp, 10 * Tps, "the hydra batters the hall");
        Assert.Equal(hall.Id, sim.Units.TargetBuilding[Index(sim, hydra)]);

        RunUntil(sim, () => lair.Rampage == RampageState.Returning, 62 * Tps, "the hydra leaves after its minute");
        RunUntil(sim, () => lair.Rampage == RampageState.Resting, 120 * Tps, "the hydra gets home");
        Assert.InRange(IntMath.Distance(sim.Units.X[Index(sim, hydra)].FloorToInt(), sim.Units.Z[Index(sim, hydra)].FloorToInt(), lair.X, lair.Z),
            0, MonsterSystem.RestReach);
    }

    /// <summary>After resting, it goes for the next player's town, not the same one again.</summary>
    [Fact]
    public void TheHydraGoesForEachPlayerInTurn()
    {
        var sim = Flat();
        var near = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 10, 40)!;
        var far = sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 10, 70)!;
        var lair = sim.Monsters.Place(sim.Content.Unit("hydra"), 140, 40)!;
        RunUntil(sim, () => lair.Rampage == RampageState.Marching, 1202 * Tps, "the hydra sets out");
        Assert.Equal(near.Id, lair.RampageTarget);
        RunUntil(sim, () => lair.Rampage == RampageState.Resting, 400 * Tps, "the hydra comes home");
        RunUntil(sim, () => lair.Rampage == RampageState.Marching, 152 * Tps, "the hydra sets out again");
        Assert.Equal((1, far.Id), (lair.RampagePlayer, lair.RampageTarget));
        Assert.Contains(sim.Events.All, ev => ev.Kind == GameEventKind.BossRampage && ev.Player == 1);
    }

    /// <summary>A hydra put down in test mode wakes within ten seconds, so its rampage can be watched.</summary>
    [Fact]
    public void AHydraPlacedInTestModeWakesAtOnce()
    {
        var sim = Flat();
        sim.TestMode = true;
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 10, 40)!;
        sim.Schedule(sim.Tick, new SandboxLairCommand(Settlers, "hydra", 140, 48));
        sim.Step();
        var lair = Assert.Single(sim.Monsters.Lairs, l => l.Monster.Id == "hydra");
        Assert.Equal(RampageState.Asleep, lair.Rampage);
        RunUntil(sim, () => lair.Rampage == RampageState.Marching, (MonsterSystem.RouseSeconds + 2) * Tps, "the hydra sets out");
        Assert.Equal(hall.Id, lair.RampageTarget);
    }

    /// <summary>With nobody's storage on the map it sleeps on.</summary>
    [Fact]
    public void WithNoTownTheHydraSleepsOn()
    {
        var sim = Flat();
        var lair = sim.Monsters.Place(sim.Content.Unit("hydra"), 140, 48)!;
        sim.Run(1300 * Tps);
        Assert.Equal(RampageState.Asleep, lair.Rampage);
        Assert.DoesNotContain(sim.Events.All, ev => ev.Kind == GameEventKind.BossRampage);
    }

    /// <summary>
    /// Killed out in the field, the hydra pays its reward into the killer's storage and drops its scale where it fell,
    /// which the first fighter to walk over takes up.
    /// </summary>
    [Fact]
    public void KillingTheHydraPaysItsHoardAndDropsItsScale()
    {
        var sim = Flat();
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 10, 40)!;
        Array.Clear(hall.Stock);
        var lair = sim.Monsters.Place(sim.Content.Unit("hydra"), 140, 48)!;
        int hydra = lair.Pack[0];
        int i = Index(sim, hydra);
        sim.Units.Hp[i] = 1;
        int x = sim.Units.X[i].FloorToInt(), z = sim.Units.Z[i].FloorToInt();
        int archer = sim.SpawnUnit(Settlers, "archer", x - 6, z);
        sim.Schedule(sim.Tick, new AttackCommand(Settlers, new[] { archer }, hydra));
        RunUntil(sim, () => Index(sim, hydra) < 0, 20 * Tps, "the archer kills the hydra");
        sim.Step();
        Assert.True(lair.Cleared);
        Assert.Equal(Settlers, lair.ClearedBy);
        Assert.Equal((400, 200, 100), (hall.Stock[(int)Good.Gold], hall.Stock[(int)Good.Food], hall.Stock[(int)Good.Iron]));
        var scale = Assert.Single(sim.Items.Items, it => it.Relic?.Id == "hydra_scale");
        // Its first fall also drops its hero relic (see "Hero relics" in docs/rules.md).
        Assert.Single(sim.Items.Items, it => it.Relic?.Id == "hydra_hauberk");
        Assert.InRange(Math.Abs(scale.X - x), 0, 3);
        Assert.Contains(sim.Events.All, ev => ev.Kind == GameEventKind.LairCleared && ev.Subject == lair.Id);
    }

    /// <summary>The default map has one hydra, in the swamp far from every start, the same for the same seed.</summary>
    [Fact]
    public void TheDefaultMapHasOneHydra()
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
        var hydra = Assert.Single(a.Monsters.Lairs, l => l.Monster.Id == "hydra");
        Assert.Equal(Biome.Swamp, a.Map.BiomeAt(hydra.X, hydra.Z));
        Assert.All(a.Map.Starts, s => Assert.True(IntMath.Distance(hydra.X, hydra.Z, s.X, s.Z) >= MonsterSystem.WildStartGap));
        var b = Match();
        var again = Assert.Single(b.Monsters.Lairs, l => l.Monster.Id == "hydra");
        Assert.Equal((hydra.X, hydra.Z), (again.X, again.Z));
        Assert.Equal(a.StateHash(), b.StateHash());
    }
}
