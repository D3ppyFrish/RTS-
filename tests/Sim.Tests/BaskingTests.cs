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
/// Basking stones, the Reptilians' (see "The Reptilians" in docs/rules.md): cold-blooded units of the stones' owner
/// within their warmth are never chilled (<see cref="CombatSystem.Warmed"/>), at night or up in the hills; and computer
/// players lay them by their town hall and barracks (<c>AiPlayer.Basking.cs</c>).
/// </summary>
public class BaskingTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0, Brood = 1;

    private static Simulation Night(int size = 64)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = false;
        sim.SetFaction(Brood, "reptilians");
        sim.DayNight = true;
        sim.DayStart = 1 * 60; // 1 in the night
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static Building Stones(Simulation sim, int owner, int x, int z)
    {
        var b = sim.Economy.PlaceFinished(owner, sim.Content.Building("basking_stones"), x, z);
        Assert.NotNull(b);
        return b!;
    }

    [Fact]
    public void BaskingStonesAreTheBroodsAndNeedTheirTech()
    {
        var db = ContentDb.Default;
        var stones = db.Building("basking_stones");
        Assert.Equal("reptilians", stones.Faction!.Id);
        Assert.Equal(BuildingKind.Light, stones.Kind);
        Assert.Equal(8, stones.Warmth);
        Assert.Equal("reptile_basking", db.Tech("reptile_basking").Id);
        Assert.Equal("reptilians", db.Tech("reptile_basking").Faction!.Id);
        Assert.All(db.Buildings.Where(b => b.Id != "basking_stones"), b => Assert.Equal(0, b.Warmth));

        var sim = Night();
        Assert.False(sim.Economy.Unlocked(Brood, stones));
        sim.Economy.Grant(Brood, db.Tech("reptile_basking"));
        Assert.True(sim.Economy.Unlocked(Brood, stones));
        Assert.False(sim.Economy.Unlocked(Settlers, stones)); // nobody else lays them
    }

    [Fact]
    public void TheirWarmthKeepsTheColdBloodedFromTheNightsChill()
    {
        var sim = Night();
        int near = sim.SpawnUnit(Brood, "scale_guard", 24, 20, Stand);
        int far = sim.SpawnUnit(Brood, "scale_guard", 40, 20, Stand);
        Assert.True(sim.Combat.Chilled(Index(sim, near)));
        Stones(sim, Brood, 20, 20); // its middle at (21, 21): the near guard 3 columns off, the far one 19
        Assert.False(sim.Combat.Chilled(Index(sim, near)));
        Assert.True(sim.Combat.Chilled(Index(sim, far)));
        // Warm, it strikes at full strength and heals even at night.
        int foe = sim.SpawnUnit(Settlers, "spearman", 25, 20, Stand);
        var def = sim.Content.Unit("scale_guard");
        int warm = sim.Combat.Damage(Index(sim, near), def, Index(sim, foe));
        int cold = sim.Combat.Damage(Index(sim, far), def, Index(sim, foe));
        Assert.True(warm > cold, $"warm {warm}, cold {cold}");
    }

    [Fact]
    public void TheyReachEightColumnsFromTheirMiddle()
    {
        var sim = Night();
        Stones(sim, Brood, 20, 20); // the stones cover (20..21, 20..21), their middle at (21, 21)
        Assert.True(sim.Combat.Warmed(Brood, 28, 20)); // 7.5 columns off
        Assert.False(sim.Combat.Warmed(Brood, 29, 20)); // 8.5
        Assert.True(sim.Combat.Warmed(Brood, 13, 20));
        Assert.False(sim.Combat.Warmed(Brood, 12, 20));
        Assert.True(sim.Combat.Warmed(Brood, 26, 26)); // 5.5 each way: 7.8
        Assert.False(sim.Combat.Warmed(Brood, 27, 27)); // 6.5 each way: 9.2
    }

    [Fact]
    public void TheyWarmTheHillsToo()
    {
        var sim = Night();
        sim.DayNight = false; // never night: only the hills are cold
        int guard = sim.SpawnUnit(Brood, "scale_guard", 22, 22, Stand);
        sim.Map.SetBiome(22, 22, Biome.Hills);
        Assert.True(sim.Combat.Chilled(Index(sim, guard)));
        Stones(sim, Brood, 18, 18);
        Assert.False(sim.Combat.Chilled(Index(sim, guard)));
    }

    [Fact]
    public void OnlyTheirOwnersFinishedStonesWarm()
    {
        var sim = Night();
        sim.SetFaction(2, "reptilians");
        int guard = sim.SpawnUnit(Brood, "scale_guard", 22, 20, Stand);
        // A rival brood's stones do not warm it.
        Stones(sim, 2, 20, 20);
        Assert.True(sim.Combat.Chilled(Index(sim, guard)));
        // Nor its own stones still being laid.
        sim.Economy.Grant(Brood, sim.Content.Tech("reptile_basking"));
        var hall = sim.Economy.PlaceFinished(Brood, sim.Content.Building("town_hall"), 40, 40)!;
        hall.Stock[(int)Good.Stone] = hall.Stock[(int)Good.Wood] = 100;
        Assert.Equal(PlaceResult.Ok, sim.Economy.CanPlace(Brood, sim.Content.Building("basking_stones"), 20, 24, out _));
        sim.Schedule(sim.Tick, new BuildCommand(Brood, Array.Empty<int>(), "basking_stones", 20, 24));
        sim.Run(2);
        var site = sim.Buildings.All.Single(b => b.Owner == Brood && b.Def.Id == "basking_stones");
        Assert.False(site.Active);
        Assert.True(sim.Combat.Chilled(Index(sim, guard)));
        // Units that are not cold-blooded are never chilled, warm or not.
        int spear = sim.SpawnUnit(Brood, "spearman", 22, 22, Stand);
        Assert.False(sim.Combat.Chilled(Index(sim, spear)));
    }

    [Fact]
    public void WarmTheyWalkAtFullPace()
    {
        static Fix64 Walked(Simulation sim, int id, int ticks)
        {
            var x = sim.Units.X[sim.Units.IndexOf(id)];
            sim.Schedule(sim.Tick, new MoveCommand(Brood, new[] { id }, 36, 30));
            sim.Run(ticks);
            return sim.Units.X[sim.Units.IndexOf(id)] - x;
        }
        var cold = Night();
        var warm = Night();
        Stones(warm, Brood, 26, 26); // warmth round (27, 27) takes in the whole walk from 22 to 32
        Fix64 a = Walked(cold, cold.SpawnUnit(Brood, "scale_guard", 22, 30, Stand), 2 * Tps);
        Fix64 b = Walked(warm, warm.SpawnUnit(Brood, "scale_guard", 22, 30, Stand), 2 * Tps);
        Assert.InRange((a * 100 / b).RoundToInt(), CombatSystem.ColdPercent - 3, CombatSystem.ColdPercent + 3);
    }

    // Computer players.

    /// <summary>A Reptilian town in the west of a flat map with a barracks well off its hall, and a rival's town in the east.</summary>
    private static (Simulation Sim, Building Hall, Building Barracks) Town(bool dayNight = true, bool tech = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(192, 24, 192, 6));
        sim.Fog = false;
        sim.DayNight = dayNight;
        sim.SetFaction(0, "reptilians");
        sim.Map.Starts.Add(new StartArea(0, 40, 7, 96));
        sim.Map.Starts.Add(new StartArea(1, 160, 7, 96));
        sim.PlaceStartingBuildings();
        var hall = sim.Economy.TownHall(0)!;
        for (int k = 0; k < 4; k++) Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("house"), 14 + 6 * k, 60));
        var barracks = sim.Economy.PlaceFinished(0, sim.Content.Building("barracks"), 24, 130)!;
        Assert.NotNull(barracks);
        for (int k = 0; k < 6; k++) sim.SpawnUnit(0, "worker", 30 + k, 110);
        if (tech) sim.Economy.Grant(0, sim.Content.Tech("reptile_basking"));
        return (sim, hall, barracks);
    }

    private static void Play(Simulation sim, AiPlayer ai, int seconds, Building hall)
    {
        for (int s = 0; s < seconds; s++)
        {
            foreach (var (good, n) in new[] { (Good.Food, 1500), (Good.Wood, 800), (Good.Stone, 600), (Good.Iron, 100) })
                hall.Stock[(int)good] = Math.Max(hall.Stock[(int)good], n);
            for (int t = 0; t < Tps; t++)
            {
                ai.Think(sim, c => sim.Schedule(sim.Tick, c));
                sim.Step();
            }
        }
    }

    private static Building[] OwnStones(Simulation sim) =>
        sim.Buildings.All.Where(b => b.Owner == 0 && b.Def.Warmth > 0).ToArray();

    private static bool Warms(Simulation sim, Building b) =>
        sim.Combat.Warmed(0, b.X + b.Def.SizeX / 2, b.Z + b.Def.SizeZ / 2);

    [Theory]
    [InlineData(AiLevel.Normal)]
    [InlineData(AiLevel.Hard)]
    public void ASmartBroodLaysStonesByItsHallThenItsBarracks(AiLevel level)
    {
        var (sim, hall, barracks) = Town();
        var ai = new AiPlayer(0, 1, level);
        Play(sim, ai, 150, hall);
        var stones = OwnStones(sim);
        Assert.Equal(AiPlayer.MostBasking, stones.Length);
        Assert.All(stones, s => Assert.True(s.Active, "the stones are laid"));
        Assert.True(Warms(sim, hall), "the stones warm the town hall");
        Assert.True(Warms(sim, barracks), "the stones warm the barracks");
        Play(sim, ai, 30, hall);
        Assert.Equal(AiPlayer.MostBasking, OwnStones(sim).Length); // never more
    }

    [Fact]
    public void NoTechNoColdOrClassicNoStones()
    {
        var (noTech, h1, _) = Town(tech: false);
        Play(noTech, new AiPlayer(0, 1, AiLevel.Normal), 60, h1);
        Assert.Empty(OwnStones(noTech));
        // Without day and night its town on the grass is never cold: no need for them.
        var (mild, h2, _) = Town(dayNight: false);
        Play(mild, new AiPlayer(0, 1, AiLevel.Hard), 60, h2);
        Assert.Empty(OwnStones(mild));
        var (classic, h3, _) = Town();
        Play(classic, new AiPlayer(0, 1, AiLevel.Classic), 60, h3);
        Assert.Empty(OwnStones(classic));
    }
}
