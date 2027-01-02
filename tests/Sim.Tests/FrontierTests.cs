using System.Linq;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The frontier of a map bigger than the default one (MonsterSystem.Frontier.cs): elder lairs, motherlodes and their
/// keepers far from every start, and raiding camps past the default map's count sent out there instead of to the starts.
/// </summary>
public class FrontierTests
{
    private static Simulation Match(int size, ulong seed = 1234, int players = 2)
    {
        var sim = new Simulation(seed, size, RegionGenerator.DefaultHeight, size, players: players);
        sim.PlaceStartingBuildings();
        sim.SpawnStartingUnits(24);
        sim.SpawnLairs();
        sim.SpawnCities();
        return sim;
    }

    /// <summary>The default map has no frontier: no elder lair and no motherlode.</summary>
    [Fact]
    public void TheDefaultMapHasNoFrontier()
    {
        var sim = Match(RegionGenerator.DefaultSize);
        Assert.False(sim.Monsters.HasFrontier);
        Assert.Empty(sim.Monsters.Motherlodes);
        Assert.DoesNotContain(sim.Monsters.Lairs, l => l.Elder);
    }

    /// <summary>
    /// Raiding camps: up to the default map's count, every one aimed at the starts as before; past it, only as many as each
    /// start would get on the default map, the rest going out to the frontier.
    /// </summary>
    [Fact]
    public void OnlyTheUsualRaidCampsAreAimedAtTheStarts()
    {
        Assert.Equal(2, MonsterSystem.AimedRaidCamps(1, 2, 2));   // the default map, unchanged
        Assert.Equal(2, MonsterSystem.AimedRaidCamps(1, 2, 4));
        Assert.Equal(4, MonsterSystem.AimedRaidCamps(1, 5, 4));   // the large map, four sides: one each
        Assert.Equal(2, MonsterSystem.AimedRaidCamps(1, 5, 2));   // two sides: one each, three out in the frontier
        Assert.Equal(4, MonsterSystem.AimedRaidCamps(1, 15, 4));  // the vast map
        Assert.Equal(4, MonsterSystem.AimedRaidCamps(2, 11, 2));  // two a map: two a start
        for (int count = 0; count <= 4; count++)
            Assert.Equal(count, MonsterSystem.AimedRaidCamps(2, count, 2)); // never fewer than the default map's
    }

    /// <summary>
    /// The large map: two motherlodes of gold ore round a crystal spire in the frontier, each with an elder lair keeping it;
    /// every lair whose den is out there is an elder, its pack half as big again; and no more raiding camps by each start
    /// than on the default map.
    /// </summary>
    [Fact]
    public void TheLargeMapsFrontierHasElderLairsAndGuardedMotherlodes()
    {
        var sim = Match(RegionGenerator.LargeSize, players: 4);
        Assert.True(sim.Monsters.HasFrontier);
        Assert.Equal(2, sim.Monsters.Motherlodes.Count);
        foreach (var (x, y, z) in sim.Monsters.Motherlodes)
        {
            Assert.True(sim.Monsters.InFrontier(x, z));
            Assert.True(sim.Monsters.NearestStart(x, z) >= MonsterSystem.FrontierGap);
            Assert.Equal(BlockType.Crystal, sim.World.Get(x, y, z));
            int gold = 0;
            for (int dz = -2; dz <= 2; dz++)
            for (int dx = -2; dx <= 2; dx++)
            for (int dy = -4; dy <= 1; dy++)
                if (sim.World.Get(x + dx, y + dy, z + dz) == BlockType.GoldOre) gold++;
            Assert.True(gold >= 60, $"{gold} blocks of gold ore at the motherlode at {x},{z}");
            var keeper = sim.Monsters.Lairs.FirstOrDefault(l => IntMath.Distance(l.X, l.Z, x, z) <= MonsterSystem.KeeperReach + 1);
            Assert.NotNull(keeper);
            Assert.True(keeper!.Elder);
        }
        var elders = sim.Monsters.Lairs.Where(l => l.Elder).ToList();
        Assert.True(elders.Count >= 3, $"{elders.Count} elder lairs");
        foreach (var lair in elders)
        {
            Assert.True(sim.Monsters.InFrontier(lair.X, lair.Z));
            Assert.True(lair.Pack.Count > lair.Monster.Lair!.Pack, $"elder {lair.Monster.Id} lair has {lair.Pack.Count}");
        }
        foreach (var lair in sim.Monsters.Lairs.Where(l => !l.Elder && !l.Monster.IsGame && sim.Monsters.InFrontier(l.X, l.Z)
                     && System.Math.Abs(Walk.GroundLevel(sim.World, l.X, l.Z) - l.Y) <= MonsterSystem.GuardHeight))
            Assert.True(lair.Monster.Lair!.Lurk || lair.Monster.Lair.Guise != null || lair.Monster.Lair.Necro != null || lair.Monster.Lair.Warlord != null
                || lair.Monster.Lair.Sea != null || lair.Monster.Lair.Barrow != null || lair.Monster.Lair.Pack == 0, $"{lair.Monster.Id} lair in the frontier is no elder");

        // Necromancers and barrows (who walk on the towns): past the default map's count, only out in the frontier.
        foreach (var monster in sim.Content.WildMonsters.Where(m => m.Lair!.Necro != null || m.Lair.Barrow != null))
        {
            int usual = MonsterSystem.WildCount(monster.Lair!.Count, (long)RegionGenerator.DefaultSize * RegionGenerator.DefaultSize);
            int inside = sim.Monsters.Lairs.Count(l => l.Monster == monster && !sim.Monsters.InFrontier(l.X, l.Z));
            Assert.True(inside <= usual, $"{inside} {monster.Id} lairs outside the frontier, the default map has {usual}");
        }

        // Raiding camps in raid reach of a start: no more than one a start for a monster with one camp a 512 map.
        foreach (var monster in sim.Content.WildMonsters.Where(m => m.Lair!.Raid != null && m.Lair.Burrow == null && m.Lair.Guise == null && m.Lair.Count == 1))
        {
            var raid = monster.Lair!.Raid!;
            foreach (var s in sim.Map.Starts)
            {
                int near = sim.Monsters.Lairs.Count(l => l.Monster == monster && IntMath.Distance(l.X, l.Z, s.X, s.Z) <= raid.Range
                    && sim.Map.Starts.All(o => IntMath.Distance(l.X, l.Z, o.X, o.Z) >= IntMath.Distance(l.X, l.Z, s.X, s.Z)));
                Assert.True(near <= 1, $"{near} {monster.Id} camps in reach of start {s.Player}");
            }
        }
    }

    /// <summary>Clearing an elder lair pays twice its monster's usual reward.</summary>
    [Fact]
    public void AnElderLairPaysDouble()
    {
        var sim = Match(RegionGenerator.LargeSize, players: 4);
        var lair = sim.Monsters.Lairs.First(l => l.Elder && l.Monster.Lair!.Reward.Length > 0 && l.Monster.Lair.Totem == null && l.Monster.Gaze == null);
        var reward = lair.Monster.Lair!.Reward;
        int spearman = sim.SpawnUnit(0, "spearman", lair.X + 3, lair.Z + 3);
        Assert.True(spearman > 0);
        // The pack beaten by player 0's spearman (the Settlers, who take the reward rather than tame the beasts).
        foreach (int id in lair.Pack.ToArray())
        {
            int i = sim.Units.IndexOf(id);
            sim.Units.Hp[i] = 1;
        }
        for (int t = 0; t < 4000 && !lair.Cleared; t++)
        {
            int s = sim.Units.IndexOf(spearman);
            if (s < 0) break;
            sim.Units.Hp[s] = sim.Content.Units[sim.Units.Def[s]].MaxHp;
            foreach (int id in lair.Pack) if (sim.Units.IndexOf(id) is int i and >= 0 && sim.Units.Hp[i] > 1) sim.Units.Hp[i] = 1;
            if (sim.Tick % 20 == 0 && lair.Pack.Count > 0 && sim.Units.IndexOf(lair.Pack[0]) is int first and >= 0)
                sim.Schedule(sim.Tick, new AttackCommand(0, new[] { spearman }, sim.Units.Id[first]));
            sim.Step();
        }
        Assert.True(lair.Cleared, "the elder lair was not cleared");
        Assert.Equal(0, lair.ClearedBy);
        Assert.Equal(reward[0].Amount * (100 + MonsterSystem.ElderRewardPercent) / 100, lair.Spoils.First(g => g.Good == reward[0].Good).Amount);
    }
}
