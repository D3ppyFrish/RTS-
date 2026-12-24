using System;
using System.Linq;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The living wilds (MonsterSystem.Wilds.cs): monster kinds at feud fight over the land, packs hunt and grow on what they
/// kill, take the dens they empty, move into the dens left cleared, and give chase far when riled.
/// </summary>
public class LivingWildsTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0;

    /// <summary>A flat world 192 columns across, grassland in the west half and forest in the east.</summary>
    private static Simulation World()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(192, 16, 192, Ground));
        for (int z = 0; z < 192; z++)
        for (int x = 0; x < 192; x++)
            sim.Map.SetBiome(x, z, x < 96 ? Biome.Grassland : Biome.Forest);
        sim.Fog = false;
        return sim;
    }

    private static Lair Place(Simulation sim, string monster, int x, int z) =>
        sim.Monsters.Place(sim.Content.Unit(monster), x, z) ?? throw new InvalidOperationException("no ground for the den");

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
    public void TheDataNamesTheFeuds()
    {
        var sim = World();
        var wolf = sim.Content.Unit("wolf");
        var boar = sim.Content.Unit("boar");
        var deer = sim.Content.Unit("deer");
        Assert.Contains(boar, wolf.Lair!.Rivals);
        Assert.Contains(deer, wolf.Lair!.Rivals);
        Assert.Contains(wolf, boar.Lair!.Rivals);
        Assert.True(MonsterSystem.Settles(wolf));
        Assert.True(MonsterSystem.Settles(boar));
        Assert.False(MonsterSystem.Settles(sim.Content.Unit("giant_spider")), "a nest round a totem settles no other den");
        Assert.Equal(6, MonsterSystem.FedSize(wolf.Lair!));
    }

    /// <summary>
    /// A wolf pack and a boar herd whose grounds meet fight it out with nobody else near: both lose beasts, and the
    /// side that kills feeds on it.
    /// </summary>
    [Fact]
    public void RivalKindsFightWhenTheirGroundsMeet()
    {
        var sim = World();
        var wolves = Place(sim, "wolf", 84, 96);
        var boars = Place(sim, "boar", 100, 96);
        int wolfIds = wolves.Pack.Count, boarIds = boars.Pack.Count;
        var first = wolves.Pack.Concat(boars.Pack).ToArray();
        // A beast falls, and the side that killed it feeds on it.
        RunUntil(sim, () => wolves.Kills + boars.Kills > 0, 30 * Tps, "a beast falls in the feud");
        Assert.Contains(first, id => !sim.Units.Exists(id));
        sim.Step();
        Assert.True(wolves.Kills > 0 ? wolves.Pack.Count >= wolfIds : boars.Pack.Count >= boarIds, "the winners were not fed");
    }

    /// <summary>
    /// A feud fought out, the winners lick their wounds before they pick another fight; a pack below its full strength
    /// picks none.
    /// </summary>
    [Fact]
    public void AfterAFeudThePackRests()
    {
        var sim = World();
        var wolves = Place(sim, "wolf", 84, 96);
        var boars = Place(sim, "boar", 100, 96);
        RunUntil(sim, () => wolves.Feuding || boars.Feuding, 10 * Tps, "a feud starts");
        RunUntil(sim, () => wolves.NextFeud > sim.Tick || boars.NextFeud > sim.Tick, 60 * Tps, "the feud is fought out");
        var rested = wolves.NextFeud > sim.Tick ? wolves : boars;
        Assert.InRange(rested.NextFeud - sim.Tick, 1, MonsterSystem.FeudRestSeconds * Tps);
    }

    /// <summary>Two packs of the same kind never fight, nor do kinds not at feud.</summary>
    [Fact]
    public void KindsNotAtFeudLetEachOtherBe()
    {
        var sim = World();
        var a = Place(sim, "wolf", 70, 96);
        var b = Place(sim, "wolf", 84, 96);
        var crabs = Place(sim, "giant_crab", 77, 110);
        int before = a.Pack.Count + b.Pack.Count + crabs.Pack.Count;
        sim.Run(30 * Tps);
        Assert.Equal(before, a.Pack.Count + b.Pack.Count + crabs.Pack.Count);
    }

    /// <summary>
    /// A boar herd emptied by wolves is the wolves' den now: half the pack that took it moves in, and the old den is
    /// gone (nobody can use it).
    /// </summary>
    [Fact]
    public void ADenEmptiedByARivalIsTheirs()
    {
        var sim = World();
        var wolves = Place(sim, "wolf", 84, 96);
        var boars = Place(sim, "boar", 97, 96);
        // Only one weak boar left: the wolves finish it.
        foreach (int id in boars.Pack.Skip(1).ToArray()) sim.Units.RemoveAt(sim.Units.IndexOf(id));
        int last = sim.Units.IndexOf(boars.Pack[0]);
        sim.Units.Hp[last] = 5;
        RunUntil(sim, () => boars.Cleared, 30 * Tps, "the wolves kill the last boar");
        Assert.Equal(Simulation.WildPlayer, boars.ClearedBy);
        Assert.True(boars.Used, "the boar den is not gone");
        var taken = sim.Monsters.Tenant(boars);
        Assert.NotNull(taken);
        Assert.Equal(sim.Content.Unit("wolf"), taken!.Monster);
        Assert.Equal((boars.X, boars.Z), (taken.X, taken.Z));
        Assert.Equal(wolves.Id, taken.Parent);
        Assert.Equal(4, taken.Pack.Count + wolves.Pack.Count - (wolves.Kills > 0 ? 1 : 0)); // the kill fed one more
        Assert.True(taken.Pack.Count >= 1 && wolves.Pack.Count >= 1);
        // The movers walk to their new den.
        sim.Run(20 * Tps);
        foreach (int id in taken.Pack)
        {
            int i = sim.Units.IndexOf(id);
            Assert.True(IntMath.Distance(sim.Units.X[i].FloorToInt(), sim.Units.Z[i].FloorToInt(), taken.X, taken.Z) <= taken.Monster.Lair!.Roam + MonsterSystem.HomeRadius);
        }
    }

    /// <summary>Wolves hunt deer that stray near while the pack is hungry, and each kill feeds one more wolf, up to its fed size.</summary>
    [Fact]
    public void PacksHuntPreyAndGrowOnIt()
    {
        var sim = World();
        var wolves = Place(sim, "wolf", 48, 96);
        var deer = Place(sim, "deer", 58, 96);
        int start = wolves.Pack.Count;
        RunUntil(sim, () => wolves.Kills > 0, 30 * Tps, "the wolves kill a deer");
        sim.Step();
        Assert.Equal(start + 1, wolves.Pack.Count);
        Assert.True(deer.Pack.Count < 4);
        // Fed full, they hunt no more.
        sim.Run(120 * Tps);
        Assert.True(wolves.Pack.Count <= MonsterSystem.FedSize(wolves.Monster.Lair!));
    }

    /// <summary>
    /// A den cleared and left alone with nobody near gets a new pack in time from a lair of a kind that spreads through
    /// that ground; a building by it keeps it empty.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACleaedDenLeftAloneGetsANewTenant(bool guarded)
    {
        var sim = World();
        var wolves = Place(sim, "wolf", 40, 96);
        var empty = Place(sim, "wolf", 40, 150);
        if (guarded) sim.Economy.PlaceFinished(Settlers, sim.Content.Building("house"), 48, 150);
        foreach (int id in empty.Pack.ToArray()) sim.Units.RemoveAt(sim.Units.IndexOf(id));
        sim.Step();
        Assert.True(empty.Cleared);
        sim.Run(MonsterSystem.ResettleSeconds * Tps - 20 * Tps);
        Assert.False(empty.Used, "moved in too soon");
        sim.Run(30 * Tps);
        if (guarded)
        {
            Assert.False(empty.Used, "a pack moved in by a building");
            return;
        }
        Assert.True(empty.Used, "no pack moved in");
        var tenant = sim.Monsters.Tenant(empty)!;
        Assert.Equal(wolves.Id, tenant.Parent);
        Assert.Equal((empty.X, empty.Z), (tenant.X, tenant.Z));
        Assert.Equal(wolves.Monster.Lair!.Pack, tenant.Pack.Count);
    }

    /// <summary>
    /// A wolf struck by a player's unit riles its pack: it chases the one who struck it well past its leash, where an
    /// unriled pack would turn back.
    /// </summary>
    [Fact]
    public void ARiledPackChasesFarPastItsLeash()
    {
        var sim = World();
        var wolves = Place(sim, "wolf", 48, 96);
        var def = wolves.Monster.Lair!;
        int rider = sim.SpawnUnit(Settlers, "knight", 58, 96);
        Assert.True(rider > 0);
        RunUntil(sim, () => sim.Monsters.Riled(wolves), 20 * Tps, "the knight and the wolves come to blows");
        // The knight rides off east; the wolves follow past their leash.
        sim.Schedule(sim.Tick, new MoveCommand(Settlers, new[] { rider }, 48 + MonsterSystem.RileLeash - 6, 96));
        int furthest = 0;
        for (int t = 0; t < 20 * Tps && sim.Units.Exists(rider); t++)
        {
            sim.Step();
            foreach (int id in wolves.Pack)
            {
                int i = sim.Units.IndexOf(id);
                furthest = Math.Max(furthest, sim.Units.X[i].FloorToInt() - wolves.HomeX);
            }
        }
        Assert.True(furthest > def.Leash + 4, $"the riled wolves turned back {furthest} columns out");
    }

    /// <summary>The same inputs give the same wilds.</summary>
    [Fact]
    public void TheWildsAreDeterministic()
    {
        ulong Play()
        {
            var sim = World();
            Place(sim, "wolf", 84, 96);
            Place(sim, "boar", 100, 96);
            Place(sim, "deer", 70, 110);
            sim.Run(90 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
