using System;
using System.Linq;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Waylaying (see "Waylay them" under Armies in docs/rules.md, <c>ArmySystem.Waylay.cs</c>): an ambush that lays its own trap by
/// a post, where the enemy it has seen walks most or on the way a rival would come, and moves it once it is found, or once
/// nothing comes by while the enemy walks elsewhere.
/// </summary>
public class ArmyWaylayTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int PostX = 64, PostZ = 64;

    /// <summary>
    /// A flat world, our hall at the north-west corner and the rival's at the south-east. Two woods by the post: one on the
    /// way between the halls (south-east of the post), one off it (south-west of the post).
    /// </summary>
    private static Simulation World(bool fog = false)
    {
        var w = TestWorlds.Flat(160, 16, 160, 3);
        for (int x = 74; x <= 86; x += 3)
        for (int z = 62; z <= 70; z += 3)
            TestWorlds.Tree(w, x, z, 4); // on the way
        for (int x = 40; x <= 50; x += 3)
        for (int z = 76; z <= 86; z += 3)
            TestWorlds.Tree(w, x, z, 4); // off it
        var sim = TestWorlds.Sim(w);
        sim.Fog = fog;
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 10, 10);
        sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 140, 140);
        return sim;
    }

    private static Army Raise(Simulation sim, int men, int x = 60, int z = 50)
    {
        var ids = new int[men];
        for (int k = 0; k < men; k++) ids[k] = sim.SpawnUnit(0, "spearman", x + k % 3 * 2, z + k / 3 * 2);
        sim.Schedule(sim.Tick, new ArmyCommand(0, ids, 0));
        sim.Step();
        return sim.Armies.All.Last();
    }

    private static void Waylay(Simulation sim, Army a)
    {
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, a.Id, ArmyGoal.Waylay, PostX, PostZ));
        sim.Step();
    }

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks)
    {
        for (int t = 0; t < maxTicks && !done(); t++) sim.Step();
    }

    /// <summary>Distance (columns) of (x, z) from the straight line between the two halls.</summary>
    private static double OffTheWay(int x, int z) => Math.Abs(x - z) / Math.Sqrt(2);

    [Fact]
    public void HavingSeenNobodyItLaysItsTrapOnTheWayTheRivalWouldCome()
    {
        var sim = World();
        var army = Raise(sim, 6);
        Waylay(sim, army);
        Assert.Equal(ArmyGoal.Waylay, army.Goal);
        Assert.Equal((PostX, PostZ), (army.PostX, army.PostZ));
        Assert.Equal(WaylayWhy.TheirWay, army.TrapWhy);
        Assert.Equal(AmbushStep.Hiding, army.Ambush);
        // Toward the rival (south-east of the post), by the wood on the way, not the one off it.
        Assert.True(army.X >= PostX && army.Z >= PostZ, $"trap at {army.X},{army.Z}");
        Assert.True(OffTheWay(army.X, army.Z) <= 12, $"trap at {army.X},{army.Z}");
        Assert.InRange(army.HideX, 70, 90);
        RunUntil(sim, () => army.Ambush == AmbushStep.Waiting, 60 * Tps);
        Assert.Equal(AmbushStep.Waiting, army.Ambush);
        sim.Step();
        Assert.True(army.HiddenCount >= 4, $"only {army.HiddenCount} hidden");
    }

    [Fact]
    public void ItLaysItsTrapWhereItHasSeenTheEnemyWalk()
    {
        var sim = World();
        var army = Raise(sim, 6);
        // Enemy workers go to and fro past the wood off the way, south-west of the post, and are seen doing it.
        var walkers = Enumerable.Range(0, 3).Select(k => sim.SpawnUnit(1, "worker", 30, 72 + k)).ToArray();
        for (int trip = 0; trip < 8; trip++)
        {
            sim.Schedule(sim.Tick, new MoveCommand(1, walkers, trip % 2 == 0 ? 60 : 30, 73));
            RunUntil(sim, () => false, 12 * Tps);
        }
        Assert.True(sim.Armies.TrailAt(0, 46, 73) >= ArmySystem.WaylayTrailMin, $"trail {sim.Armies.TrailAt(0, 46, 73)}");
        Assert.Equal(0, sim.Armies.TrailAt(1, 46, 73)); // a side notes only its enemies
        Waylay(sim, army);
        Assert.Equal(WaylayWhy.Trail, army.TrapWhy);
        Assert.True(Math.Abs(army.Z - 73) <= ArmySystem.TrapRadius, $"trap at {army.X},{army.Z}");
        Assert.True(army.X < PostX, $"trap at {army.X},{army.Z}");
    }

    [Fact]
    public void TheTrailFades()
    {
        var sim = World();
        Raise(sim, 1);
        var walkers = Enumerable.Range(0, 3).Select(k => sim.SpawnUnit(1, "worker", 30, 72 + k)).ToArray();
        sim.Schedule(sim.Tick, new MoveCommand(1, walkers, 60, 73));
        RunUntil(sim, () => false, 12 * Tps);
        int seen = sim.Armies.TrailAt(0, 46, 73);
        Assert.True(seen > 0);
        RunUntil(sim, () => false, 2 * ArmySystem.TrailFadeSeconds * Tps);
        Assert.True(sim.Armies.TrailAt(0, 46, 73) < seen, $"{sim.Armies.TrailAt(0, 46, 73)} of {seen}");
    }

    [Fact]
    public void FoundItFightsAndThenLaysItsTrapSomewhereElse()
    {
        var sim = World();
        var army = Raise(sim, 6);
        Waylay(sim, army);
        RunUntil(sim, () => army.Ambush == AmbushStep.Waiting, 60 * Tps);
        int fx = army.X, fz = army.Z;
        // A lone rider comes up to the cover: keen eyes find it, and it fights the rider down.
        int hidden = army.Members.Select(sim.Units.IndexOf).First(i => i >= 0);
        int rider = sim.SpawnUnit(1, "rider", sim.Units.X[hidden].FloorToInt() + 6, sim.Units.Z[hidden].FloorToInt());
        RunUntil(sim, () => army.Spotter != 0 || army.Ambush == AmbushStep.Sprung, 20 * Tps);
        Assert.Equal(AmbushStep.Sprung, army.Ambush);
        RunUntil(sim, () => army.TrapMoves > 0, 90 * Tps);
        Assert.Equal(1, army.TrapMoves);
        Assert.True(Math.Abs(army.X - fx) + Math.Abs(army.Z - fz) > ArmySystem.TrapMerge, $"first at {fx},{fz}, now {army.X},{army.Z}");
        Assert.True(Math.Max(Math.Abs(army.X - PostX), Math.Abs(army.Z - PostZ)) <= ArmySystem.WaylayReach);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.ArmyAmbush && e.Def == (int)ArmyAmbushNews.Moved && e.Detail == (int)WaylayMove.Found);
        _ = rider;
    }

    [Fact]
    public void WithNobodyComingItMovesToWhereTheEnemyWalks()
    {
        var sim = World();
        var army = Raise(sim, 6);
        Waylay(sim, army);
        Assert.Equal(WaylayWhy.TheirWay, army.TrapWhy);
        int fx = army.X, fz = army.Z;
        RunUntil(sim, () => army.Ambush == AmbushStep.Waiting, 60 * Tps);
        // Meanwhile the enemy takes the other way, past the wood south-west of the post, and never comes into the trap.
        var walkers = Enumerable.Range(0, 3).Select(k => sim.SpawnUnit(1, "worker", 30, 80 + k)).ToArray();
        for (int trip = 0; trip < 14 && army.TrapMoves == 0; trip++)
        {
            sim.Schedule(sim.Tick, new MoveCommand(1, walkers, trip % 2 == 0 ? 56 : 30, 81));
            RunUntil(sim, () => army.TrapMoves > 0, 12 * Tps);
        }
        Assert.Equal(1, army.TrapMoves);
        Assert.Equal(WaylayWhy.Trail, army.TrapWhy);
        Assert.True(Math.Abs(army.Z - 81) <= ArmySystem.TrapRadius && army.X < PostX, $"first at {fx},{fz}, now {army.X},{army.Z}");
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.ArmyAmbush && e.Def == (int)ArmyAmbushNews.Moved && e.Detail == (int)WaylayMove.Walked);
    }

    [Fact]
    public void WaylayIsLoggedAndReplayed()
    {
        var cmd = new ArmyGoalCommand(0, 3, ArmyGoal.Waylay, PostX, PostZ);
        var log = CommandLog.Parse("rts-log 1\nseed 1\nworld 32 16 32\nticks 10\n");
        log.Add(5, cmd);
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(cmd, back.Commands.Single().Command);
    }

    [Fact]
    public void ATrapLeftByOneArmyIsNotLaidAgainByTheNext()
    {
        var sim = World();
        var first = Raise(sim, 6);
        Waylay(sim, first);
        var (fx, fz) = (first.X, first.Z);
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, first.Id, ArmyGoal.Hold, 20, 20));
        sim.Step();
        var next = Raise(sim, 6, 30, 30);
        Waylay(sim, next);
        long d2 = (long)(next.X - fx) * (next.X - fx) + (long)(next.Z - fz) * (next.Z - fz);
        Assert.True(d2 >= (long)ArmySystem.TrapMerge * ArmySystem.TrapMerge, $"first at {fx},{fz}, next at {next.X},{next.Z}");
    }
}
