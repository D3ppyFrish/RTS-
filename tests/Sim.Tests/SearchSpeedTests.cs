using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The quicker pieces the searches and the fire use to keep huge battles smooth (<see cref="KeyHeap"/>, <see cref="NodeSet"/>,
/// <see cref="World.FireSystem.HeatAt"/> by columns): they give exactly what the slower ones they stand in for gave.
/// </summary>
public class SearchSpeedTests
{
    [Fact]
    public void TheKeyHeapHandsKeysBackInTheOrderAPriorityQueueDoes()
    {
        var rng = new DeterministicRandom(7);
        var heap = new KeyHeap();
        var queue = new PriorityQueue<long, long>();
        var used = new HashSet<long>();
        var fromHeap = new List<long>();
        var fromQueue = new List<long>();
        // Pushes and pops mixed, as a search does them: a few in, one out, over and over.
        for (int round = 0; round < 20_000; round++)
        {
            int pushes = rng.Range(0, 4);
            for (int k = 0; k < pushes; k++)
            {
                long key = ((long)rng.Range(0, 1 << 20) << 26) | (uint)rng.Range(0, 1 << 26);
                if (!used.Add(key)) continue;
                heap.Push(key);
                queue.Enqueue(key, key);
            }
            Assert.Equal(queue.Count, heap.Count);
            if (heap.Count == 0) continue;
            fromHeap.Add(heap.Pop());
            fromQueue.Add(queue.Dequeue());
        }
        while (heap.Count > 0) fromHeap.Add(heap.Pop());
        while (queue.Count > 0) fromQueue.Add(queue.Dequeue());
        Assert.True(fromHeap.Count > 20_000);
        Assert.Equal(fromQueue, fromHeap);
    }

    [Fact]
    public void ANodeSetAddsLooksUpAndClearsAsAHashSetDoes()
    {
        var rng = new DeterministicRandom(11);
        var set = new NodeSet();
        var hash = new HashSet<int>();
        for (int round = 0; round < 5; round++)
        {
            var order = new List<int>();
            for (int k = 0; k < 3000; k++)
            {
                int n = rng.Range(0, 2_000_000);
                bool added = hash.Add(n);
                Assert.Equal(added, set.Add(n));
                if (added) order.Add(n);
            }
            Assert.Equal(hash.Count, set.Count);
            for (int k = 0; k < 3000; k++)
            {
                int n = rng.Range(0, 2_000_000);
                Assert.Equal(hash.Contains(n), set.Contains(n));
            }
            Assert.False(set.Contains(-1));
            Assert.False(set.Contains(int.MaxValue));
            Assert.Equal(order, set.ToList()); // walked in the order they came
            set.Clear();
            hash.Clear();
            Assert.Equal(0, set.Count);
            Assert.DoesNotContain(order.Take(50), set.Contains);
        }
    }

    /// <summary>The fire's heat round a unit, as it was worked out before: any burning block in the 3 by 3 columns round it, from the level under its feet to two above.</summary>
    private static int HeatTheSlowWay(Simulation sim, int x, int y, int z)
    {
        for (int dy = -1; dy <= 2; dy++)
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
            if (sim.Fire.Burning(x + dx, y + dy, z + dz)) return World.FireSystem.HeatDamage;
        return 0;
    }

    [Fact]
    public void TheHeatOfAFireIsFoundByItsColumnsAsItWasBlockByBlock()
    {
        const int ground = 3;
        var sim = TestWorlds.Sim(TestWorlds.Flat(48, 20, 48, ground));
        for (int k = 0; k < 6; k++) TestWorlds.Tree(sim.World, 6 + 7 * k, 10 + 5 * (k % 3), 5);
        TestWorlds.Tree(sim.World, 2, 2, 4); // by the edge of the world too
        Assert.True(sim.Fire.Ignite(6, ground + 1, 10, -1));
        Assert.True(sim.Fire.Ignite(2, ground + 2, 2, -1));
        // As the fire spreads, burns down and goes out, every place agrees with the old way, the edges of the world too.
        for (int second = 0; second < 90; second++)
        {
            if (second % 6 == 0)
                for (int z = -1; z <= 48; z++)
                for (int x = -1; x <= 48; x++)
                for (int y = ground; y <= ground + 8; y += 2)
                    Assert.Equal(HeatTheSlowWay(sim, x, y, z), sim.Fire.HeatAt(x, y, z));
            for (int t = 0; t < Simulation.TicksPerSecond; t++) sim.Step();
        }
        Assert.True(sim.Fire.BurntOut > 0);
    }
}
