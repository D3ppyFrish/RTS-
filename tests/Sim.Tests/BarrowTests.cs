using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Barrow wights: the old dead of the burial mounds in the grassland. By day they lie still in their barrow; by night they
/// walk on the nearest town and batter its storage; the barrow raises them again however often they are killed, and only
/// a unit that heals, saying the rite at the barrow, lays it to rest. The undead cannot be tamed and do not bleed.
/// </summary>
public class BarrowTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0;
    private const int Orcs = 1;

    private static Simulation Flat(int minute, bool dayNight = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(160, 16, 96, 3));
        sim.Fog = false;
        sim.TestMode = true;
        sim.DayNight = dayNight;
        if (dayNight) sim.DayStart = minute;
        return sim;
    }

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

    private static Lair Barrow(Simulation sim, int x, int z, bool walkNow = true)
    {
        var lair = sim.Monsters.Place(sim.Content.Unit("barrow_wight"), x, z)!;
        if (walkNow) sim.Monsters.RouseBarrow(lair);
        return lair;
    }

    [Fact]
    public void WightsKeepBarrowsInTheGrassland()
    {
        var db = ContentDb.Default;
        var wight = db.Unit("barrow_wight");
        Assert.Equal(UnitRole.Monster, wight.Role);
        Assert.True(wight.Undead);
        Assert.False(wight.Bleeds);
        Assert.True(wight.Fear > 0);
        var lair = wight.Lair!;
        Assert.Equal(Biome.Grassland, lair.Biome);
        Assert.Equal((4, 60 * Tps, 6), (lair.Pack, lair.GrowTicks, lair.GrowTo));
        var barrow = lair.Barrow!;
        Assert.Equal((600 * Tps, 160, 20 * Tps), (barrow.FirstTicks, barrow.Range, barrow.RiteTicks));
        Assert.Contains(wight, db.WildMonsters);
        var blade = db.Relic("barrow_blade");
        Assert.Same(blade, lair.PrizeFor(db.Faction("settlers"))!.Relic);
        Assert.Same(blade, lair.PrizeFor(db.Faction("orcs"))!.Relic);
        // No other lair is a barrow, and no other monster is undead but the necromancer and his risen (NecromancerTests) and the haunted ruins' shades (HauntTests); the
        // Gravebound's units are a player's dead (GraveboundTests).
        Assert.All(db.WildMonsters.Where(u => u != wight), u => Assert.Null(u.Lair!.Barrow));
        Assert.All(db.Units.Where(u => u != wight && u.Faction == null && u.Id is not ("necromancer" or "risen_dead" or "restless_shade")), u => Assert.False(u.Undead));
    }

    [Fact]
    public void ABarrowMustRaiseItsDeadAgain()
    {
        var files = ContentTests.Files();
        files["units.json"] = files["units.json"].Replace("\"pack\": 4, \"guard\": 10, \"leash\": 16, \"grow\": 60, \"growTo\": 6,", "\"pack\": 4, \"guard\": 10, \"leash\": 16,");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.Contains("unit 'barrow_wight', lair: a \"barrow\" raises its dead again"));
    }

    /// <summary>A match on the default map has barrows in the grassland, their dead raised at the first step.</summary>
    [Fact]
    public void TheMapHasBarrowsWhoseDeadRiseAtTheFirstStep()
    {
        var sim = new Simulation(1234, RegionGenerator.DefaultSize, RegionGenerator.DefaultHeight, RegionGenerator.DefaultSize);
        sim.SetUpUsualStart();
        var barrows = sim.Monsters.Lairs.Where(l => l.Monster.Id == "barrow_wight").ToList();
        Assert.Equal(2, barrows.Count);
        Assert.All(barrows, l => Assert.Empty(l.Pack));
        sim.Step();
        Assert.All(barrows, l =>
        {
            Assert.Equal(4, l.Pack.Count);
            Assert.Equal(Biome.Grassland, sim.Map.BiomeAt(l.X, l.Z));
            foreach (var s in sim.Map.Starts)
                Assert.True(IntMath.Distance(l.X, l.Z, s.X, s.Z) >= MonsterSystem.WildStartGap);
        });
    }

    /// <summary>By day the wights lie still and let a worker stand by the barrow.</summary>
    [Fact]
    public void ByDayTheDeadLieStill()
    {
        var sim = Flat(10 * 60);
        var lair = Barrow(sim, 40, 48);
        sim.Run(2 * Tps);
        int worker = sim.SpawnUnit(Settlers, "worker", 46, 48);
        int hp = sim.Units.Hp[Index(sim, worker)];
        sim.Run(15 * Tps);
        Assert.True(lair.Sleeping);
        Assert.All(lair.Pack, id => Assert.True(sim.Combat.IsAsleep(Index(sim, id))));
        Assert.Equal(hp, sim.Units.Hp[Index(sim, worker)]);
    }

    /// <summary>By night the wights walk on the town hall within range, its owner hears of it, and they batter it.</summary>
    [Fact]
    public void ByNightTheDeadWalkOnTheNearestTown()
    {
        var sim = Flat(23 * 60);
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 120, 44)!;
        var lair = Barrow(sim, 30, 48);
        int hp = hall.Health;
        RunUntil(sim, () => lair.WalkTarget == hall.Id, 5 * Tps, "the dead set out");
        Assert.Equal(Settlers, lair.WalkPlayer);
        Assert.Equal(1, lair.Walks);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.LairRaid && e.Player == Settlers && e.Subject == lair.Id && e.Detail == 4);
        RunUntil(sim, () => hall.Health < hp, 60 * Tps, "the dead batter the town hall");
        Assert.True(lair.Pack.Count(id => sim.Units.TargetBuilding[Index(sim, id)] == hall.Id) >= 2);
    }

    /// <summary>Before the barrow's first walk, or with no town in range, the dead stay home.</summary>
    [Fact]
    public void TheDeadDoNotWalkTooSoonOrTooFar()
    {
        var sim = Flat(23 * 60);
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 120, 44)!;
        var lair = Barrow(sim, 30, 48, walkNow: false);
        sim.Run(10 * Tps);
        Assert.Equal(0, lair.WalkTarget);
        Assert.All(lair.Pack, id => Assert.True(IntMath.Distance(sim.Units.X[Index(sim, id)].FloorToInt(), sim.Units.Z[Index(sim, id)].FloorToInt(), 30, 48) <= 10));

        var far = TestWorlds.Sim(TestWorlds.Flat(256, 16, 64, 3));
        far.Fog = false;
        far.DayNight = true;
        far.DayStart = 23 * 60;
        far.Economy.PlaceFinished(Settlers, far.Content.Building("town_hall"), 230, 30);
        var lone = Barrow(far, 20, 32);
        far.Run(10 * Tps);
        Assert.Equal(0, lone.WalkTarget);
    }

    /// <summary>Killing every wight does not clear the barrow: it raises them again.</summary>
    [Fact]
    public void KilledTheDeadRiseAgain()
    {
        var sim = Flat(10 * 60, dayNight: false);
        var lair = Barrow(sim, 40, 48);
        sim.Step();
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(Settlers, lair.Pack.ToArray(), SandboxAction.Kill));
        sim.Run(2 * Tps);
        Assert.Empty(lair.Pack);
        Assert.False(lair.Cleared);
        sim.Run(61 * Tps);
        Assert.Single(lair.Pack);
        Assert.False(lair.Cleared);
    }

    /// <summary>
    /// A healer standing at the barrow says the rite: its first words rouse the dead, and 20 seconds of it lay the barrow
    /// to rest. Every wight crumbles, the healer's player gets the reward, and the den gives up the barrow blade.
    /// </summary>
    [Fact]
    public void AHealerSayingTheRiteLaysTheBarrowToRest()
    {
        var sim = Flat(10 * 60);
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 120, 44)!;
        Array.Clear(hall.Stock);
        var lair = Barrow(sim, 40, 48);
        sim.Run(2 * Tps);
        Assert.True(lair.Sleeping);
        // A healer alone at a barrow whose dead are about is struck down as the rite rouses them: it needs an escort.
        int lone = sim.SpawnUnit(Settlers, "healer", 43, 48);
        RunUntil(sim, () => lair.RiteBy == Settlers, 2 * Tps, "the rite begins");
        RunUntil(sim, () => !lair.Sleeping, 2 * Tps, "the dead stir");
        RunUntil(sim, () => Index(sim, lone) < 0, 20 * Tps, "the dead strike the healer down");
        Assert.False(lair.Cleared);
        // With the wights struck down (the barrow raises the next only in a minute), a second healer says it to the end.
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(Settlers, lair.Pack.ToArray(), SandboxAction.Kill));
        sim.Run(Tps);
        int healer = sim.SpawnUnit(Settlers, "healer", 43, 48);
        RunUntil(sim, () => lair.Cleared, 25 * Tps, "the barrow is laid to rest");
        Assert.True(lair.Consecrated);
        Assert.Equal(Settlers, lair.ClearedBy);
        Assert.Empty(lair.Pack);
        Assert.Equal((150, 40), (hall.Stock[(int)Good.Gold], hall.Stock[(int)Good.Iron]));
        int spear = sim.SpawnUnit(Settlers, "spearman", 44, 50);
        Assert.True(sim.Monsters.CanUseDen(Settlers, lair, new[] { Index(sim, healer), Index(sim, spear) }));
        // Laid to rest, it raises no more.
        sim.Run(70 * Tps);
        Assert.Empty(lair.Pack);
    }

    /// <summary>A rite broken off starts over; a unit that does not heal says none.</summary>
    [Fact]
    public void OnlyAHealerSaysTheRiteAndABreakStartsItOver()
    {
        var sim = Flat(10 * 60, dayNight: false);
        var lair = Barrow(sim, 40, 48);
        sim.Step();
        int spear = sim.SpawnUnit(Settlers, "spearman", 42, 48);
        sim.Run(2 * Tps);
        Assert.Equal(-1, lair.RiteBy);
        Assert.Equal(0, lair.Rite);
        Assert.Equal(-1, sim.Monsters.RiteSayer(lair));
        // A healer begins it; taken out of reach, the rite is broken off and starts over.
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(Settlers, lair.Pack.ToArray(), SandboxAction.Kill));
        int healer = sim.SpawnUnit(Settlers, "healer", 43, 48);
        sim.Run(5 * Tps);
        Assert.Equal(Settlers, lair.RiteBy);
        Assert.True(lair.Rite >= 3 * Tps);
        sim.Schedule(sim.Tick, new MoveCommand(Settlers, new[] { healer, spear }, 70, 48));
        sim.Run(5 * Tps);
        Assert.Equal((-1, 0), (lair.RiteBy, lair.Rite));
        Assert.False(lair.Cleared);
    }

    /// <summary>The undead cannot be tamed: Orcs fighting wights kill them, and none is beaten and kept.</summary>
    [Fact]
    public void OrcsCannotTameTheDead()
    {
        var sim = Flat(10 * 60, dayNight: false);
        var lair = Barrow(sim, 40, 48);
        sim.Step();
        sim.Schedule(sim.Tick, new SandboxCheatCommand(Orcs, Orcs, SandboxCheat.Invulnerable, true));
        var orcs = Enumerable.Range(0, 6).Select(k => sim.SpawnUnit(Orcs, "spearman", 44, 44 + 2 * k)).ToArray();
        RunUntil(sim, () => lair.Pack.Count == 0, 120 * Tps, "the orcs kill the wights");
        Assert.DoesNotContain(Enumerable.Range(0, sim.Units.Count),
            i => sim.Units.Def[i] == sim.Content.Unit("barrow_wight").Index && (sim.Units.Owner[i] == Orcs || sim.Units.Subdued[i]));
        Assert.False(lair.Cleared);
    }

    /// <summary>With day and night on, the sun burns a wight caught out by day, away from its barrow.</summary>
    [Fact]
    public void TheSunBurnsWightsCaughtOut()
    {
        var sim = Flat(12 * 60);
        var lair = Barrow(sim, 30, 48);
        sim.Step();
        int id = lair.Pack[0];
        // One of the pack caught far out in the sun: it walks home, burning on the way.
        sim.Units.X[Index(sim, id)] = Fix64.FromInt(80);
        int hp = sim.Units.Hp[Index(sim, id)];
        sim.Run(3 * Tps);
        Assert.True(Index(sim, id) >= 0 && sim.Units.Hp[Index(sim, id)] <= hp - 2 * MonsterSystem.SunBurn);
        // Those lying in the barrow's shade are not burned.
        Assert.All(lair.Pack.Where(p => p != id), p => Assert.Equal(sim.Content.Unit("barrow_wight").MaxHp, sim.Units.Hp[Index(sim, p)]));
    }
}
