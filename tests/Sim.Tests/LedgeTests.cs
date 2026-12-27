using System;
using System.Linq;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Units on a shore ledge under a bank they cannot step up (#319).</summary>
public class LedgeTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static double Across(Simulation sim, int id, int x, int z)
    {
        int i = Index(sim, id);
        double dx = sim.Units.X[i].ToFloat() - (x + 0.5), dz = sim.Units.Z[i].ToFloat() - (z + 0.5);
        return Math.Sqrt(dx * dx + dz * dz);
    }

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.True(done(), $"waited {maxTicks} ticks for {what}");
    }

    /// <summary>
    /// A river bank like the generator's: grass east of x = 19 (units stand at 12), a sandy strip one block wide at
    /// x = 18 a bank of <paramref name="bank"/> blocks below it, and deep water west of it, with land again beyond
    /// x = 6. Nobody can step from the strip up the bank or down into the water.
    /// </summary>
    private static Simulation Shore(int bank = 2)
    {
        var w = TestWorlds.Flat(64, 20, 64, 11);
        TestWorlds.Box(w, 7, 3, 0, 17, 11, 63, BlockType.Air);
        TestWorlds.Box(w, 7, 3, 0, 17, 8, 63, BlockType.Water); // deep: no standing in it
        TestWorlds.Box(w, 18, 12 - bank, 0, 18, 11, 63, BlockType.Air);
        for (int z = 0; z < 64; z++) w.Set(18, 11 - bank, z, BlockType.Sand);
        return TestWorlds.Sim(w);
    }

    [Fact]
    public void ArchersOnAShoreLedgeScrambleUpTheBankWhenSentInland()
    {
        var sim = Shore();
        var ids = Enumerable.Range(0, 3).Select(k => sim.SpawnUnit(0, "archer", 18, 20 + 3 * k)).ToArray();
        Assert.All(ids, id => Assert.Equal(10, sim.Units.Y[Index(sim, id)]));
        Assert.False(sim.Walkable.ReachesMoreThan(sim.Walkable.Node(18, 20, 10), UnitMovement.TrapLimit), "the strip is a trap");

        sim.Schedule(0, new MoveCommand(0, ids, 40, 30));
        sim.Run(2);
        RunUntil(sim, () => ids.All(id => sim.Units.Order[Index(sim, id)] == UnitOrder.Idle), 60 * Tps, "the archers to stop");
        Assert.All(ids, id => Assert.True(Across(sim, id, 40, 30) < 3, $"archer {id} stopped {Across(sim, id, 40, 30):F1} from where it was sent"));
        Assert.All(ids, id => Assert.Equal(12, sim.Units.Y[Index(sim, id)]));
        Assert.True(sim.Movement.Scrambles >= 3);
    }

    [Fact]
    public void UnitsSentAcrossTheRiverStayOnTheBankAboveTheLedge()
    {
        // Across the deep water there is no way: they go as near as they can, which is the top of the bank, not the
        // strip under it that they could drop onto but not walk off.
        var sim = Shore();
        var ids = Enumerable.Range(0, 3).Select(k => sim.SpawnUnit(0, "archer", 30, 20 + 3 * k)).ToArray();
        sim.Schedule(0, new MoveCommand(0, ids, 3, 25));
        sim.Run(2);
        RunUntil(sim, () => ids.All(id => sim.Units.Order[Index(sim, id)] == UnitOrder.Idle), 90 * Tps, "the archers to stop");
        Assert.All(ids, id => Assert.Equal(12, sim.Units.Y[Index(sim, id)]));
        Assert.All(ids, id => Assert.True(sim.Units.X[Index(sim, id)].ToFloat() < 23, "it went to the water's side"));
        Assert.Equal(0, sim.Movement.Scrambles);
    }

    [Fact]
    public void ABankThreeHighIsTooHighToScrambleUp()
    {
        // One block more than a scramble, as deep as a chasm: whoever is down there stays there.
        var sim = Shore(bank: 3);
        int id = sim.SpawnUnit(0, "archer", 18, 20);
        Assert.Equal(9, sim.Units.Y[Index(sim, id)]);
        sim.Schedule(0, new MoveCommand(0, new[] { id }, 40, 30));
        sim.Run(20 * Tps);
        Assert.Equal(9, sim.Units.Y[Index(sim, id)]);
        Assert.Equal(0, sim.Movement.Scrambles);
    }

    [Fact]
    public void SoldiersInAPitInsideAPitScrambleOutLedgeByLedge()
    {
        // Two rockmaws bursting up on one spot: each blows a small crater, the second in the floor of the first. The
        // middle ends four blocks down in a ring two blocks down, under a rim of thrown-up earth two blocks high with a
        // gap in it. No bank of the middle leads straight out: the ring round it is a pit too.
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 20, 64, 11));
        sim.Combat.Crater(Fix64.FromInt(30) + Fix64.Half, 12, Fix64.FromInt(30) + Fix64.Half, 1);
        sim.Combat.Crater(Fix64.FromInt(30) + Fix64.Half, 10, Fix64.FromInt(30) + Fix64.Half, 1);
        var w = sim.World;
        Assert.Equal(7, w.SurfaceHeight(30, 30));
        Assert.Equal(9, w.SurfaceHeight(31, 30));
        Assert.Equal(13, w.SurfaceHeight(32, 30));
        var g = sim.Walkable;
        g.Update();
        Assert.False(g.ReachesMoreThan(g.Node(31, 30, 10), UnitMovement.TrapLimit), "the ring is a trap too");

        var ids = Enumerable.Range(0, 3).Select(_ => sim.SpawnUnit(0, "spearman", 30, 30)).ToArray();
        Assert.All(ids, id => Assert.Equal(8, sim.Units.Y[Index(sim, id)]));
        // Sent on again and again, as an army sends its idle soldiers: up onto the ring, round to the gap, and out.
        for (int t = 0; t < 60 * Tps && !ids.All(id => Across(sim, id, 45, 30) < 3); t++)
        {
            if (t % (2 * Tps) == 0) sim.Schedule(sim.Tick, new MoveCommand(0, ids, 45, 30));
            sim.Step();
        }
        Assert.All(ids, id => Assert.True(Across(sim, id, 45, 30) < 3, $"spearman {id} is {Across(sim, id, 45, 30):F1} from where it was sent"));
        Assert.All(ids, id => Assert.Equal(12, sim.Units.Y[Index(sim, id)]));
        Assert.True(sim.Movement.Scrambles >= 6, $"{sim.Movement.Scrambles} scrambles");
    }

    [Fact]
    public void NobodyScramblesOntoALedgeThatLeadsNowhere()
    {
        // The same pit inside a pit, but walled in three blocks high all round: up on the ring it would be no nearer out,
        // so whoever is in the middle stays there.
        var w = TestWorlds.Flat(64, 20, 64, 13);
        TestWorlds.Box(w, 29, 11, 29, 31, 13, 31, BlockType.Air);
        w.Set(30, 10, 30, BlockType.Air);
        w.Set(30, 9, 30, BlockType.Air);
        var sim = TestWorlds.Sim(w);
        int id = sim.SpawnUnit(0, "spearman", 30, 30);
        Assert.Equal(9, sim.Units.Y[Index(sim, id)]);
        Assert.True(UnitMovement.Scrambleable(w, 30, 30, 9, 31, 30, 11), "it could get up onto the ring");
        for (int t = 0; t < 20 * Tps; t++)
        {
            if (t % (2 * Tps) == 0) sim.Schedule(sim.Tick, new MoveCommand(0, new[] { id }, 45, 30));
            sim.Step();
        }
        Assert.Equal(9, sim.Units.Y[Index(sim, id)]);
        Assert.Equal(0, sim.Movement.Scrambles);
    }

    [Fact]
    public void NobodyScramblesUpAWall()
    {
        // The same strip with the bank's face built of planks: that is a wall, not a bank.
        var sim = Shore();
        var w = sim.World;
        Assert.True(UnitMovement.Scrambleable(w, 18, 20, 10, 19, 20, 12));
        w.Set(19, 10, 20, BlockType.Planks);
        Assert.False(UnitMovement.Scrambleable(w, 18, 20, 10, 19, 20, 12));
        Assert.False(UnitMovement.Scrambleable(w, 18, 21, 10, 19, 22, 12), "never on a diagonal");
        Assert.False(UnitMovement.Scrambleable(w, 18, 21, 10, 19, 21, 11), "one up is a step, not a scramble");
    }
}
