using Rts.Sim.Content;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Deepfolk's Pheromone trails (see "Pheromone trails" in docs/rules.md): once researched, a unit of theirs walking
/// where another of theirs walked in the last 20 seconds moves a quarter faster (<see cref="TechEffectType.Trails"/>,
/// <c>CombatSystem.Trails.cs</c>).
/// </summary>
public class TrailTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Hive = 0, Other = 1;
    private const int Lane = 30;

    private static Simulation Flat(bool trails, string other = "settlers")
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 64, Ground));
        sim.SetFaction(Hive, "deepfolk");
        sim.SetFaction(Other, other);
        if (trails)
        {
            sim.Economy.Grant(Hive, sim.Content.Tech("deep_trails"));
            if (other == "deepfolk") sim.Economy.Grant(Other, sim.Content.Tech("deep_trails"));
        }
        return sim;
    }

    /// <summary>
    /// How far (whole columns) a follower walks east along the lane in two seconds, set off <paramref name="after"/>
    /// seconds behind a leader of <paramref name="leaderOwner"/> who walked the same lane (no leader if null).
    /// </summary>
    private static int Followed(bool trails, int? leaderOwner = Hive, int after = 8, int follower = Hive,
        string unit = "skitterling", string other = "settlers")
    {
        var sim = Flat(trails, other);
        if (leaderOwner is int lo)
        {
            int lead = sim.SpawnUnit(lo, lo == Hive || other == "deepfolk" ? "skitterling" : "spearman", 8, Lane, Stand);
            sim.Schedule(0, new MoveCommand(lo, new[] { lead }, 90, Lane, Stand));
        }
        sim.Run(after * Tps);
        int id = sim.SpawnUnit(follower, unit, 8, Lane, Stand);
        sim.Schedule(sim.Tick, new MoveCommand(follower, new[] { id }, 90, Lane, Stand));
        sim.Run(2 * Tps);
        return sim.Units.X[sim.Units.IndexOf(id)].FloorToInt() - 8;
    }

    [Fact]
    public void PheromoneTrailsIsADeepfolkTech()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, Ground)).Content;
        var tech = db.Tech("deep_trails");
        Assert.Equal("Pheromone trails", tech.Name);
        Assert.Equal("deepfolk", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "deep_swarm");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Trails, e.Type);
        Assert.Equal(25, e.Percent);
        Assert.Equal(20 * Tps, e.Ticks);
    }

    [Fact]
    public void AUnitOnAnotherOnesTrailWalksAQuarterFaster()
    {
        int plain = Followed(trails: false), trailing = Followed(trails: true);
        Assert.True(plain >= 6, $"walked {plain}");
        Assert.InRange(trailing, plain * 118 / 100, plain * 132 / 100 + 1);
    }

    [Fact]
    public void ALoneUnitIsNotHurriedByItsOwnScent()
    {
        Assert.Equal(Followed(trails: false, leaderOwner: null), Followed(trails: true, leaderOwner: null));

        // Walking back over its own trail does not hurry it either.
        var sim = Flat(trails: true);
        int id = sim.SpawnUnit(Hive, "skitterling", 8, Lane, Stand);
        sim.Schedule(0, new MoveCommand(Hive, new[] { id }, 30, Lane, Stand));
        sim.Run(6 * Tps);
        sim.Schedule(sim.Tick, new MoveCommand(Hive, new[] { id }, 8, Lane, Stand));
        for (int t = 0; t < 2 * Tps; t++)
        {
            sim.Run(1);
            Assert.Equal(0, sim.Combat.TrailOf(sim.Units.IndexOf(id)));
        }
    }

    [Fact]
    public void TheScentFadesAfterTwentySeconds()
    {
        int plain = Followed(trails: false, after: 30);
        // The leader crossed the first columns of the lane long before: they are no longer scented.
        Assert.Equal(plain, Followed(trails: true, after: 30));
    }

    [Fact]
    public void OnlyTheirOwnSideFollowsTheTrail()
    {
        // A rival hive with the same tech does not follow the first hive's scent.
        Assert.Equal(Followed(trails: false, follower: Other, other: "deepfolk"),
            Followed(trails: true, follower: Other, other: "deepfolk"));
        // Nor does a hive unit follow a rival's footsteps.
        Assert.Equal(Followed(trails: false, leaderOwner: Other), Followed(trails: true, leaderOwner: Other));
    }

    [Fact]
    public void TheTrailIsKeptPerColumnAndSeen()
    {
        var sim = Flat(trails: true);
        int lead = sim.SpawnUnit(Hive, "skitterling", 8, Lane, Stand);
        sim.Schedule(0, new MoveCommand(Hive, new[] { lead }, 40, Lane, Stand));
        sim.Run(4 * Tps);
        Assert.True(sim.Combat.Scented(Hive, 10, Lane));
        Assert.False(sim.Combat.Scented(Hive, 10, Lane + 5));
        Assert.False(sim.Combat.Scented(Other, 10, Lane));
        Assert.True(sim.Combat.TrailsLaid > 0);
        sim.Run(25 * Tps);
        Assert.False(sim.Combat.Scented(Hive, 10, Lane));
    }

    [Fact]
    public void TrailsLeaveTheSameHashForTheSameInputs()
    {
        static ulong Run()
        {
            var sim = Flat(trails: true);
            var ids = new int[6];
            for (int k = 0; k < ids.Length; k++) ids[k] = sim.SpawnUnit(Hive, "skitterling", 8 + k, Lane, Stand);
            sim.Schedule(0, new MoveCommand(Hive, ids, 80, Lane, Stand));
            sim.Run(6 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }
}
