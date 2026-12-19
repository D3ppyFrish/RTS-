using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The werewolves: packs of three denning deep in the forests that keep the hours of the moon. By day the pack sleeps at
/// its den and does not stir for whoever walks past; hurting one rouses all of it. By night it hunts anyone out of the light
/// up to 80 blocks from the den and shuns the light: one whose quarry steps into the light breaks off. With day and night
/// off it guards its den as any pack does. Whoever clears a den takes up the moonfang.
/// </summary>
public class WerewolfTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0;

    private static Simulation Flat(int minute, bool dayNight = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(160, 16, 96, 3));
        sim.Fog = false;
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

    private static bool Hunting(Simulation sim, Lair lair, int prey) =>
        lair.Pack.Any(id => sim.Units.Target[Index(sim, id)] == prey);

    [Fact]
    public void WerewolvesDenInTheForestsAndHuntByNight()
    {
        var db = ContentDb.Default;
        var wolf = db.Unit("werewolf");
        Assert.Equal(UnitRole.Monster, wolf.Role);
        Assert.True(wolf.NightRegen);
        Assert.True(wolf.Regen > 0);
        var lair = wolf.Lair!;
        Assert.Equal(Biome.Forest, lair.Biome);
        Assert.Equal((3, 10, 16, 80), (lair.Pack, lair.Guard, lair.Leash, lair.Hunt));
        Assert.Contains(wolf, db.WildMonsters);
        Assert.False(lair.AtStarts);
        var fang = db.Relic("moonfang");
        Assert.Same(fang, lair.PrizeFor(db.Faction("settlers"))!.Relic);
        Assert.Same(fang, lair.PrizeFor(db.Faction("orcs"))!.Relic);
        // No other lair hunts by night.
        Assert.All(db.WildMonsters.Where(u => u != wolf), u => Assert.Equal(0, u.Lair!.Hunt));
    }

    [Fact]
    public void AHuntMustReachPastTheLeash()
    {
        var files = ContentTests.Files();
        files["units.json"] = files["units.json"].Replace("\"hunt\": 80,", "\"hunt\": 12,");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.Contains("unit 'werewolf', lair: \"hunt\" is 12"));
    }

    /// <summary>At ten in the morning the pack lies asleep at its den and lets a worker stand right by it.</summary>
    [Fact]
    public void ByDayThePackSleepsAndLetsPassersBy()
    {
        var sim = Flat(10 * 60);
        var lair = sim.Monsters.Place(sim.Content.Unit("werewolf"), 40, 48)!;
        sim.Run(2 * Tps);
        int worker = sim.SpawnUnit(Settlers, "worker", 45, 48);
        int hp = sim.Units.Hp[Index(sim, worker)];
        sim.Run(15 * Tps);
        Assert.True(lair.Sleeping);
        Assert.All(lair.Pack, id => Assert.True(sim.Combat.IsAsleep(Index(sim, id))));
        Assert.False(Hunting(sim, lair, worker));
        Assert.Equal(hp, sim.Units.Hp[Index(sim, worker)]);
    }

    /// <summary>A blow on one sleeper rouses the whole pack, which turns on whoever woke it.</summary>
    [Fact]
    public void HurtingASleeperRousesThePack()
    {
        var sim = Flat(10 * 60);
        var lair = sim.Monsters.Place(sim.Content.Unit("werewolf"), 40, 48)!;
        sim.Run(2 * Tps);
        Assert.True(lair.Sleeping);
        int spear = sim.SpawnUnit(Settlers, "spearman", 45, 48);
        sim.Schedule(sim.Tick, new AttackCommand(Settlers, new[] { spear }, lair.Pack[0]));
        RunUntil(sim, () => !lair.Sleeping, 20 * Tps, "the pack rouses");
        sim.Run(GuardIntervals(2));
        Assert.All(lair.Pack, id => Assert.False(sim.Combat.IsAsleep(Index(sim, id))));
        Assert.True(lair.Pack.Count(id => sim.Units.Target[Index(sim, id)] == spear) >= 2);
    }

    /// <summary>A pack roused by day lies down again once it has had nobody to fight for a while and is home.</summary>
    [Fact]
    public void ARousedPackLiesDownAgain()
    {
        var sim = Flat(10 * 60);
        var lair = sim.Monsters.Place(sim.Content.Unit("werewolf"), 40, 48)!;
        sim.Run(2 * Tps);
        int spear = sim.SpawnUnit(Settlers, "spearman", 45, 48);
        sim.Schedule(sim.Tick, new AttackCommand(Settlers, new[] { spear }, lair.Pack[0]));
        RunUntil(sim, () => Index(sim, spear) < 0, 60 * Tps, "the pack kills the spearman");
        Assert.False(lair.Sleeping);
        RunUntil(sim, () => lair.Sleeping, MonsterSystem.RouseTicks + 30 * Tps, "the pack lies down again");
    }

    /// <summary>
    /// At one in the night the pack runs 70 blocks from its den after a worker out in the dark, passing by one nearer that
    /// stands in a house's light.
    /// </summary>
    [Fact]
    public void ByNightThePackHuntsWhoeverIsOutOfTheLight()
    {
        var sim = Flat(1 * 60);
        var lair = sim.Monsters.Place(sim.Content.Unit("werewolf"), 20, 48)!;
        Assert.NotNull(sim.Economy.PlaceFinished(Settlers, sim.Content.Building("house"), 50, 40));
        int lit = sim.SpawnUnit(Settlers, "worker", 51, 44);
        int dark = sim.SpawnUnit(Settlers, "worker", 90, 48);
        sim.Run(2 * Tps);
        Assert.Equal(DayPart.Night, sim.Conditions.Part);
        Assert.True(sim.Monsters.InLight(Index(sim, lit)));
        Assert.False(sim.Monsters.InLight(Index(sim, dark)));
        Assert.False(lair.Sleeping);
        RunUntil(sim, () => Hunting(sim, lair, dark), 5 * Tps, "the pack hunts the worker in the dark");
        Assert.False(Hunting(sim, lair, lit));
    }

    /// <summary>Nobody stands out of the light, and nobody is out past 80 blocks: the pack stays home.</summary>
    [Fact]
    public void ThePackLeavesTheLitAndTheFarAlone()
    {
        var sim = Flat(1 * 60);
        var lair = sim.Monsters.Place(sim.Content.Unit("werewolf"), 20, 48)!;
        Assert.NotNull(sim.Economy.PlaceFinished(Settlers, sim.Content.Building("house"), 50, 40));
        int lit = sim.SpawnUnit(Settlers, "worker", 51, 44);
        int far = sim.SpawnUnit(Settlers, "worker", 110, 48);
        sim.Run(20 * Tps);
        Assert.False(Hunting(sim, lair, lit));
        Assert.False(Hunting(sim, lair, far));
        Assert.All(lair.Pack, id => Assert.True(sim.Units.X[Index(sim, id)].FloorToInt() < 30));
    }

    /// <summary>A werewolf whose quarry steps into the light breaks off.</summary>
    [Fact]
    public void QuarryThatStepsIntoTheLightIsLetGo()
    {
        var sim = Flat(1 * 60);
        var lair = sim.Monsters.Place(sim.Content.Unit("werewolf"), 20, 48)!;
        Assert.NotNull(sim.Economy.PlaceFinished(Settlers, sim.Content.Building("house"), 80, 40));
        int prey = sim.SpawnUnit(Settlers, "worker", 70, 48);
        RunUntil(sim, () => Hunting(sim, lair, prey), 5 * Tps, "the pack hunts the worker");
        sim.Schedule(sim.Tick, new MoveCommand(Settlers, new[] { prey }, 81, 44));
        RunUntil(sim, () => sim.Monsters.InLight(Index(sim, prey)), 20 * Tps, "the worker reaches the light");
        sim.Run(GuardIntervals(2));
        if (Index(sim, prey) >= 0) Assert.False(Hunting(sim, lair, prey));
    }

    /// <summary>With day and night off the pack is awake and guards its den as any pack does.</summary>
    [Fact]
    public void WithDayAndNightOffThePackGuardsItsDen()
    {
        var sim = Flat(0, dayNight: false);
        var lair = sim.Monsters.Place(sim.Content.Unit("werewolf"), 40, 48)!;
        int spear = sim.SpawnUnit(Settlers, "spearman", 45, 48);
        int far = sim.SpawnUnit(Settlers, "worker", 100, 48);
        RunUntil(sim, () => Hunting(sim, lair, spear), 5 * Tps, "the pack goes after the spearman at its den");
        Assert.False(lair.Sleeping);
        Assert.False(Hunting(sim, lair, far));
    }

    /// <summary>The same match played twice comes out the same, the pack's sleep and hunts and all.</summary>
    [Fact]
    public void NightHuntsAreDeterministic()
    {
        ulong Play()
        {
            var sim = Flat(18 * 60);
            sim.Monsters.Place(sim.Content.Unit("werewolf"), 20, 48);
            sim.SpawnUnit(Settlers, "worker", 70, 48);
            sim.SpawnUnit(Settlers, "spearman", 80, 50);
            sim.Run(Conditions.HourTicks * 4);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }

    /// <summary>The default map spreads werewolf dens in its forests, and its gnoll camps one in reach of each start.</summary>
    [Fact]
    public void TheDefaultMapHasWerewolfDensAndGnollCampsForEveryStart()
    {
        var sim = new Simulation(1234, RegionGenerator.DefaultSize, RegionGenerator.DefaultHeight, RegionGenerator.DefaultSize);
        sim.PlaceStartingBuildings();
        sim.SpawnStartingUnits(24);
        sim.SpawnLairs();
        sim.SpawnCities();
        var dens = sim.Monsters.Lairs.Where(l => l.Monster.Id == "werewolf").ToList();
        Assert.NotEmpty(dens);
        Assert.All(dens, l => Assert.Equal(Biome.Forest, sim.Map.BiomeAt(l.X, l.Z)));
        var camps = sim.Monsters.Lairs.Where(l => l.Monster.Id == "gnoll").ToList();
        var range = sim.Content.Unit("gnoll").Lair!.Raid!.Range;
        var starts = sim.Map.Starts;
        Assert.Equal(2, starts.Count);
        for (int k = 0; k < starts.Count; k++)
        {
            var s = starts[k];
            Assert.Contains(camps, c => IntMath.Distance(c.X, c.Z, s.X, s.Z) <= range - MonsterSystem.RaidReachMargin
                && starts.All(o => o == s || IntMath.Distance(c.X, c.Z, o.X, o.Z) > IntMath.Distance(c.X, c.Z, s.X, s.Z)));
        }
    }

    private static int GuardIntervals(int n) => n * MonsterSystem.GuardInterval;
}
