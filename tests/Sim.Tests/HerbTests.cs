using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Issue #414: herbs grow in the swamps, workers pick them, and they make a side's healers heal twice as much.</summary>
public class HerbTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat() => TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    private static int Hp(Simulation sim, int id) => sim.Units.Hp[sim.Units.IndexOf(id)];

    private static readonly Lazy<RegionMap>[] Maps =
        new ulong[] { 1, 7, 1234 }.Select(s => new Lazy<RegionMap>(() => RegionGenerator.Generate(s, 512, 64, 512))).ToArray();

    public static TheoryData<int> MapIndexes => new() { 0, 1, 2 };

    [Theory, MemberData(nameof(MapIndexes))]
    public void HerbsGrowInClumpsOnTheSwampsMudAndNeverNearAStart(int m)
    {
        var map = Maps[m].Value;
        var w = map.World;
        int plants = 0;
        for (int z = 0; z < w.SizeZ; z++)
        for (int x = 0; x < w.SizeX; x++)
        for (int y = 1; y < w.SizeY; y++)
        {
            if (w.Get(x, y, z) != BlockType.Herb) continue;
            plants++;
            Assert.Equal(Biome.Swamp, map.BiomeAt(x, z));
            Assert.Equal(BlockType.Mud, w.Get(x, y - 1, z)); // on dry mud, never on poison bog
            Assert.Equal(BlockType.Air, w.Get(x, y + 1, z));
            foreach (var s in map.Starts)
                Assert.True((s.X - x) * (s.X - x) + (s.Z - z) * (s.Z - z) > RegionGenerator.StartResourceRadius * RegionGenerator.StartResourceRadius,
                    $"seed {map.Seed}: a herb at {x},{z} near player {s.Player}'s start");
            // Each grows in a clump: another plant within the clump's reach.
            bool clump = false;
            int r = 2 * RegionGenerator.HerbClumpRadius;
            for (int dz = -r; dz <= r && !clump; dz++)
            for (int dx = -r; dx <= r && !clump; dx++)
            for (int dy = -3; dy <= 3 && !clump; dy++)
                clump = (dx, dz) != (0, 0) && w.Get(x + dx, y + dy, z + dz) == BlockType.Herb;
            Assert.True(clump, $"seed {map.Seed}: a lone herb at {x},{y},{z}");
        }
        Assert.True(plants >= 40, $"seed {map.Seed}: only {plants} herb plants");
    }

    [Fact]
    public void WorkersPickHerbPlantsWholeAndMoveOnToTheNextPlant()
    {
        var sim = Flat();
        var store = Place(sim, 0, "storehouse", 10, 10);
        for (int k = 0; k < 3; k++) sim.World.Set(24 + 2 * k, Ground + 1, 24, BlockType.Herb);
        int w = sim.SpawnUnit(0, "worker", 20, 20);
        sim.Schedule(0, new GatherCommand(0, new[] { w }, 24, Ground + 1, 24));
        for (int t = 0; t < 3000 && (sim.Tick == 0 || sim.Units.Job[sim.Units.IndexOf(w)] != UnitJob.None); t++) sim.Step();
        Assert.Equal(3 * Harvest.HerbsPerPlant, store.Stock[(int)Good.Herbs]);
        Assert.Equal(3 * Harvest.HerbsPerPlant, sim.Economy.Stock(0, Good.Herbs));
        for (int k = 0; k < 3; k++) Assert.Equal(BlockType.Air, sim.World.Get(24 + 2 * k, Ground + 1, 24));
        Assert.Equal("Herbs", Goods.Name(Good.Herbs));
        Assert.Contains(Good.Herbs, Goods.All);
    }

    [Fact]
    public void WithHerbsInStorageHealersHealTwiceAsMuchAndUseAHerbEveryFourHeals()
    {
        int herbs = 10;
        (int Gain, int HerbsLeft, Simulation Sim) Heal(int stocked, int enemyHerbs = 0)
        {
            var sim = Flat();
            var store = Place(sim, 0, "storehouse", 70, 70);
            store.Stock[(int)Good.Herbs] = stocked;
            Place(sim, 1, "storehouse", 10, 70).Stock[(int)Good.Herbs] = enemyHerbs; // a rival's herbs help nobody of ours
            sim.SpawnUnit(0, "healer", 40, 40);
            int friend = sim.SpawnUnit(0, "spearman", 43, 40);
            sim.Units.Hp[sim.Units.IndexOf(friend)] = 1;
            sim.Run(9 * Tps); // still in the fight's delay: only the healer helps
            return (Hp(sim, friend) - 1, store.Stock[(int)Good.Herbs], sim);
        }

        var plain = Heal(0, enemyHerbs: 50);
        var herbal = Heal(herbs);
        int heal = plain.Sim.Content.Unit("healer").Heal;
        Assert.True(plain.Gain >= 3 * heal, $"healed {plain.Gain}");
        Assert.Equal(0, plain.Gain % heal);
        Assert.Equal(plain.Gain * CombatSystem.HerbHealPercent / 100, herbal.Gain);
        int heals = plain.Gain / heal;
        Assert.Equal(herbs - heals / CombatSystem.HealsPerHerb, herbal.HerbsLeft);
        Assert.Equal(heals % CombatSystem.HealsPerHerb, herbal.Sim.Combat.HerbHealsPending(0));
        Assert.True(herbal.Sim.Combat.HealsWithHerbs(0));
        Assert.False(plain.Sim.Combat.HealsWithHerbs(0));
        Assert.True(plain.Sim.Combat.HealsWithHerbs(1));
    }

    [Fact]
    public void ASideThatRunsOutOfHerbsHealsAsUsualAgain()
    {
        var sim = Flat();
        var store = Place(sim, 0, "storehouse", 70, 70);
        store.Stock[(int)Good.Herbs] = 1;
        int heal = sim.Content.Unit("healer").Heal;
        sim.SpawnUnit(0, "healer", 40, 40);
        int friend = sim.SpawnUnit(0, "spearman", 43, 40);
        sim.Units.Hp[sim.Units.IndexOf(friend)] = 1;
        // Heal by heal: the first four are herbal and use up the one herb, then they are plain.
        var gains = new List<int>();
        int last = 1;
        for (int t = 0; t < 20 * Tps && gains.Count < 6; t++)
        {
            sim.Units.LastFight[sim.Units.IndexOf(friend)] = sim.Tick; // kept in the fight: only the healer heals it
            sim.Step();
            int hp = Hp(sim, friend);
            if (hp != last) { gains.Add(hp - last); last = hp; }
        }
        int herbal = heal * CombatSystem.HerbHealPercent / 100;
        Assert.Equal(new[] { herbal, herbal, herbal, herbal, heal, heal }, gains);
        Assert.Equal(0, sim.Economy.Stock(0, Good.Herbs));
        Assert.False(sim.Combat.HealsWithHerbs(0));
    }

    /// <summary>A computer player's town at (10, 10) with a healer, a clump of herbs 30 columns out, and a spare worker by its town hall with stone beside it.</summary>
    private static (Simulation Sim, int Worker) Town(bool healer = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Map.Starts.Add(new StartArea(0, 10, Ground + 1, 10));
        sim.PlaceStartingBuildings();
        for (int k = 0; k < 4; k++) sim.World.Set(40 + k, Ground + 1, 30, BlockType.Herb);
        if (healer) sim.SpawnUnit(0, "healer", 14, 14);
        for (int x = 12; x <= 16; x++) sim.World.Set(x, Ground + 1, 23, BlockType.Stone);
        int w = sim.SpawnUnit(0, "worker", 10, 20);
        sim.Run(5);
        return (sim, w);
    }

    private static List<Command> Play(Simulation sim, AiPlayer ai, int ticks, Func<bool>? until = null)
    {
        var log = new List<Command>();
        for (int t = 0; t < ticks && !(until?.Invoke() ?? false); t++)
        {
            ai.Think(sim, c => { log.Add(c); sim.Schedule(sim.Tick, c); });
            sim.Step();
        }
        return log;
    }

    [Theory]
    [InlineData(AiLevel.Normal)]
    [InlineData(AiLevel.Hard)]
    public void ComputerPlayersWithAHealerSendAWorkerToPickHerbs(AiLevel level)
    {
        var (sim, worker) = Town();
        var ai = new AiPlayer(0, 1, level);
        var plant = ai.HerbPlant(sim);
        Assert.Equal((40, Ground + 1, 30), plant);
        var log = Play(sim, ai, 3 * Tps);
        var send = (GatherCommand)Assert.Single(log, c => c is GatherCommand g && sim.World.Get(g.X, g.Y, g.Z) == BlockType.Herb);
        Assert.True(send.Units.Length is > 0 and <= AiPlayer.HerbPickers);
        Assert.Equal(1, ai.HerbSends);
        Play(sim, ai, 120 * Tps, () => sim.Economy.Stock(0, Good.Herbs) >= 2 * Harvest.HerbsPerPlant);
        Assert.True(sim.Economy.Stock(0, Good.Herbs) >= 2 * Harvest.HerbsPerPlant, $"{level}: herbs brought in");
        _ = worker;
    }

    [Theory]
    [InlineData(AiLevel.Classic, true)]
    [InlineData(AiLevel.Easy, true)]
    [InlineData(AiLevel.Normal, false)]
    public void ComputerPlayersLeaveHerbsWithNoHealerOrBelowNormal(AiLevel level, bool healer)
    {
        var (sim, _) = Town(healer);
        var ai = new AiPlayer(0, 1, level);
        Play(sim, ai, 5 * Tps);
        Assert.Equal(0, ai.HerbSends);
        Assert.Equal(4, Enumerable.Range(40, 4).Count(x => sim.World.Get(x, Ground + 1, 30) == BlockType.Herb));
    }

    [Fact]
    public void ComputerPlayersLeaveHerbsWhileTheyHaveEnough()
    {
        var (sim, _) = Town();
        sim.Economy.TownHall(0)!.Stock[(int)Good.Herbs] = AiPlayer.HerbsWanted;
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        Play(sim, ai, 5 * Tps);
        Assert.Equal(0, ai.HerbSends);
    }
}
