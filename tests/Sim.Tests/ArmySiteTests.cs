using System;
using System.Linq;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>The Take the sites army goal (issue #441): an army that takes and holds the ancient sites round its post.</summary>
public class ArmySiteTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int P0 = 0, P1 = 1;
    /// <summary>Four sites, so holding two does not start the dominion clock (it takes three).</summary>
    private static readonly (int X, int Z)[] Sites = { (32, 100), (64, 100), (110, 110), (115, 20) };

    /// <summary>A flat world with the four ruins and a start (town hall) for each of two players.</summary>
    private static Simulation World(bool dominion = true, bool fog = false)
    {
        var map = new RegionMap(1, TestWorlds.Flat(128, 16, 128, Ground));
        foreach (var (x, z) in Sites) map.Ruins.Add((x, Ground, z));
        map.Starts.Add(new StartArea(P0, 24, Ground + 1, 30));
        map.Starts.Add(new StartArea(P1, 104, Ground + 1, 30));
        var sim = new Simulation(map) { Dominion = dominion, Fog = fog };
        sim.PlaceStartingBuildings();
        return sim;
    }

    /// <summary>Six tough spearmen of player 0 round (x, z), formed into an army.</summary>
    private static (Army Army, int[] Men) Army(Simulation sim, int x, int z)
    {
        var men = new int[6];
        for (int k = 0; k < men.Length; k++)
        {
            men[k] = sim.SpawnUnit(P0, "spearman", x + k % 3 * 2, z + k / 3 * 2, Ground + 1);
            sim.Units.Hp[sim.Units.IndexOf(men[k])] = 100000;
        }
        sim.Schedule(sim.Tick, new ArmyCommand(P0, men, 0));
        sim.Step();
        return (Assert.Single(sim.Armies.All), men);
    }

    private static void Goal(Simulation sim, Army a, int x, int z)
    {
        sim.Schedule(sim.Tick, new ArmyGoalCommand(P0, a.Id, ArmyGoal.TakeSites, x, z));
        sim.Step();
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

    private static bool Within(Simulation sim, int id, int x, int z, int r)
    {
        int i = sim.Units.IndexOf(id);
        int dx = sim.Units.X[i].FloorToInt() - x, dz = sim.Units.Z[i].FloorToInt() - z;
        return dx * dx + dz * dz <= r * r;
    }

    private static AncientRuin Site(Simulation sim, int k) => sim.Ruins.Ruins[k];

    [Fact]
    public void AnArmyTakesTheSitesInReachNearestFirstEvenFromARivalAndGoesBackToItsPost()
    {
        var sim = World();
        // The rival holds the nearest site to start with, a spearman of theirs standing in it.
        int theirs = sim.SpawnUnit(P1, "spearman", Sites[0].X, Sites[0].Z, Ground + 1);
        sim.Units.Stance[sim.Units.IndexOf(theirs)] = UnitStance.Hold;
        RunUntil(sim, () => Site(sim, 0).Holder == P1, DominionSystem.ClaimTicks + 2, "the rival takes the first site");

        var (army, men) = Army(sim, 36, 40);
        Goal(sim, army, 40, 90);
        RunUntil(sim, () => army.Target == 1, 3 * Tps, "the army goes after the nearest site");
        RunUntil(sim, () => Site(sim, 0).Holder == P0, 180 * Tps, "the army takes the first site from the rival");
        RunUntil(sim, () => army.Target == 2, 2 * Tps, "then it turns to the next site in reach");
        RunUntil(sim, () => Site(sim, 1).Holder == P0, 120 * Tps, "the army takes the second site");
        RunUntil(sim, () => army.Target == 0, 2 * Tps, "nothing in reach is left to take");
        RunUntil(sim, () => men.All(id => Within(sim, id, 40, 90, ArmySystem.HoldRadius + 3)), 120 * Tps, "the army is back at its post");
        Assert.Equal(-1, Site(sim, 2).Holder);
        Assert.Equal(-1, Site(sim, 3).Holder);
        Assert.Equal(ArmyGoal.TakeSites, army.Goal);
        Assert.Equal(2, sim.Sites.Held(P0));
    }

    [Fact]
    public void AnArmyLeavesSitesOutOfReachAndThoseNotYetFoundAlone()
    {
        var sim = World(fog: true);
        var (army, _) = Army(sim, 62, 54);
        Goal(sim, army, 64, 56);
        Assert.True(Math.Abs(Sites[1].Z - 56) <= ArmySystem.SiteReach);
        sim.Run(10 * Tps);
        Assert.Equal(Sight.Unseen, sim.Vision.At(P0, Sites[1].X, Sites[1].Z));
        Assert.Equal(0, army.Target);

        // A scout that sees the site finds it: then the army goes and takes it, and only it.
        int scout = sim.SpawnUnit(P0, "spearman", Sites[1].X, Sites[1].Z - 6, Ground + 1);
        sim.Units.Stance[sim.Units.IndexOf(scout)] = UnitStance.Hold;
        RunUntil(sim, () => army.Target == 2, 5 * Tps, "the army goes after the site once it is found");
        RunUntil(sim, () => Site(sim, 1).Holder == P0, 120 * Tps, "the army takes the site");
        RunUntil(sim, () => army.Target == 0, 2 * Tps, "the others are out of reach");
        sim.Run(10 * Tps);
        Assert.Equal(0, army.Target);
        Assert.All(new[] { 0, 2, 3 }, k => Assert.Equal(-1, Site(sim, k).Holder));
    }

    [Fact]
    public void WithoutDominionAnArmyTakingTheSitesHoldsItsPost()
    {
        var sim = World(dominion: false);
        var (army, men) = Army(sim, 36, 40);
        Goal(sim, army, 40, 90);
        RunUntil(sim, () => men.All(id => Within(sim, id, 40, 90, ArmySystem.HoldRadius + 3)), 120 * Tps, "the army gets to its post");
        sim.Run(10 * Tps);
        Assert.Equal(0, army.Target);
        Assert.All(sim.Ruins.Ruins, r => Assert.Equal(-1, r.Holder));
    }

    [Fact]
    public void AnArmyTakingTheSitesPlaysTheSameTwice()
    {
        ulong Play()
        {
            var sim = World();
            var (army, _) = Army(sim, 36, 40);
            Goal(sim, army, 40, 90);
            sim.Run(60 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
