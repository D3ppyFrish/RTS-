using System;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Queued orders (Shift+right click, issue #378): moves and attacks carried out one after another.</summary>
public class OrderQueueTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(int size = 64) => TestWorlds.Sim(TestWorlds.Flat(size, 16, size, 3));

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static (int X, int Z) At(Simulation sim, int id)
    {
        int i = Index(sim, id);
        return (sim.Units.X[i].FloorToInt(), sim.Units.Z[i].FloorToInt());
    }

    private static QueueOrderCommand Move(int player, int[] units, int x, int z) =>
        new(player, units, QueuedOrderKind.Move, x, z);

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    private static bool Idle(Simulation sim, int id) => sim.Units.Order[Index(sim, id)] == UnitOrder.Idle;

    [Fact]
    public void AnIdleUnitStartsAQueuedMoveAtOnceThenTheNext()
    {
        var sim = Flat();
        int spear = sim.SpawnUnit(0, "spearman", 10, 10);
        sim.Schedule(0, Move(0, new[] { spear }, 40, 10));
        sim.Schedule(0, Move(0, new[] { spear }, 40, 40));
        sim.Schedule(0, Move(0, new[] { spear }, 10, 40));
        sim.Step();
        Assert.Equal(UnitOrder.Move, sim.Units.Order[Index(sim, spear)]); // the first started at once
        Assert.Equal(2, sim.Queues.Of(spear).Count);
        // It goes round the corners in turn: by (40, 10), then (40, 40), and stops at (10, 40).
        RunUntil(sim, () => At(sim, spear).X >= 39 && At(sim, spear).Z <= 11, 60 * Tps, "the first corner");
        RunUntil(sim, () => At(sim, spear).Z >= 39 && At(sim, spear).X >= 38, 60 * Tps, "the second corner");
        RunUntil(sim, () => Idle(sim, spear) && sim.Queues.Of(spear).Count == 0, 60 * Tps, "the last waypoint");
        Assert.Equal((10, 40), At(sim, spear));
        Assert.Equal(0, sim.Queues.Count);
    }

    [Fact]
    public void AQueuedOrderWaitsForTheOneBeforeToFinish()
    {
        var sim = Flat();
        int spear = sim.SpawnUnit(0, "spearman", 10, 10);
        sim.Schedule(0, new MoveCommand(0, new[] { spear }, 40, 10));
        sim.Schedule(Tps, Move(0, new[] { spear }, 40, 40));
        sim.Run(2 * Tps);
        // Still on the plain move: the queued one waits behind it.
        Assert.Single(sim.Queues.Of(spear));
        Assert.Equal(40, sim.Units.OrderX[Index(sim, spear)]);
        Assert.Equal(10, sim.Units.OrderZ[Index(sim, spear)]);
        RunUntil(sim, () => Idle(sim, spear) && sim.Queues.Of(spear).Count == 0 && At(sim, spear).Z >= 39, 90 * Tps, "both moves");
        Assert.Equal((40, 40), At(sim, spear));
    }

    [Fact]
    public void AQueuedAttackIsFollowedByTheNextOrderOnceTheTargetIsDead()
    {
        var sim = Flat();
        int spear = sim.SpawnUnit(0, "spearman", 10, 30);
        int worker = sim.SpawnUnit(1, "worker", 20, 30);
        sim.Schedule(0, new QueueOrderCommand(0, new[] { spear }, QueuedOrderKind.Attack, 0, 0, -1, worker));
        sim.Schedule(0, Move(0, new[] { spear }, 10, 50));
        RunUntil(sim, () => !sim.Units.Exists(worker), 60 * Tps, "the spearman to cut down the worker");
        RunUntil(sim, () => Idle(sim, spear) && sim.Queues.Count == 0, 60 * Tps, "the spearman to walk on");
        Assert.Equal((10, 50), At(sim, spear));
    }

    [Fact]
    public void AQueuedAttackOnATargetAlreadyGoneIsSkipped()
    {
        var sim = Flat();
        int spear = sim.SpawnUnit(0, "spearman", 10, 30);
        int worker = sim.SpawnUnit(1, "worker", 50, 50);
        sim.Schedule(0, new MoveCommand(0, new[] { spear }, 30, 30));
        sim.Schedule(1, new QueueOrderCommand(0, new[] { spear }, QueuedOrderKind.Attack, 0, 0, -1, worker));
        sim.Schedule(1, Move(0, new[] { spear }, 30, 10));
        int other = sim.SpawnUnit(0, "spearman", 49, 50);
        sim.Schedule(0, new AttackCommand(0, new[] { other }, worker)); // cut down before the first spearman's turn comes
        RunUntil(sim, () => Idle(sim, spear) && sim.Queues.Count == 0 && At(sim, spear).Z <= 11, 90 * Tps, "the spearman to go on to the last waypoint");
        Assert.Equal((30, 10), At(sim, spear));
    }

    [Fact]
    public void AQueuedAttackMoveFightsOnTheWay()
    {
        var sim = Flat();
        int spear = sim.SpawnUnit(0, "spearman", 10, 30);
        int worker = sim.SpawnUnit(1, "worker", 40, 31); // on the second leg
        sim.Schedule(0, Move(0, new[] { spear }, 30, 30));
        sim.Schedule(0, new QueueOrderCommand(0, new[] { spear }, QueuedOrderKind.AttackMove, 55, 30));
        RunUntil(sim, () => !sim.Units.Exists(worker), 90 * Tps, "the spearman to cut down the worker on its way");
        RunUntil(sim, () => Idle(sim, spear) && sim.Queues.Count == 0 && At(sim, spear).X >= 54, 60 * Tps, "the spearman to carry on");
    }

    [Fact]
    public void APlainOrderClearsTheQueue()
    {
        var sim = Flat();
        int spear = sim.SpawnUnit(0, "spearman", 10, 10);
        sim.Schedule(0, Move(0, new[] { spear }, 40, 10));
        sim.Schedule(0, Move(0, new[] { spear }, 40, 40));
        sim.Schedule(2 * Tps, new MoveCommand(0, new[] { spear }, 20, 20));
        sim.Run(2 * Tps + 1);
        Assert.Equal(0, sim.Queues.Count);
        RunUntil(sim, () => Idle(sim, spear), 60 * Tps, "the spearman to get there");
        sim.Run(5 * Tps);
        Assert.Equal((20, 20), At(sim, spear));
    }

    [Fact]
    public void AStanceChangeKeepsTheQueue()
    {
        var sim = Flat();
        int spear = sim.SpawnUnit(0, "spearman", 10, 10);
        sim.Schedule(0, Move(0, new[] { spear }, 40, 10));
        sim.Schedule(0, Move(0, new[] { spear }, 40, 40));
        sim.Schedule(Tps, new StanceCommand(0, new[] { spear }, UnitStance.Hold));
        sim.Run(Tps + 1);
        Assert.Single(sim.Queues.Of(spear));
    }

    [Fact]
    public void AQueuedOrderTakesOverFromAPatrolAtOnce()
    {
        var sim = Flat();
        int spear = sim.SpawnUnit(0, "spearman", 10, 30);
        sim.Schedule(0, new PatrolCommand(0, new[] { spear }, 40, 30));
        sim.Schedule(Tps, Move(0, new[] { spear }, 10, 50));
        sim.Run(Tps + 1);
        int i = Index(sim, spear);
        Assert.Equal(CombatOrder.Auto, sim.Units.Combat[i]);
        Assert.Equal((10, 50), (sim.Units.OrderX[i], sim.Units.OrderZ[i]));
        Assert.Equal(0, sim.Queues.Count);
    }

    [Fact]
    public void OnlyTheOwnersUnitsTakeQueuedOrders()
    {
        var sim = Flat();
        int spear = sim.SpawnUnit(1, "spearman", 10, 10);
        sim.Schedule(0, Move(0, new[] { spear }, 40, 10));
        sim.Run(2);
        Assert.Equal(UnitOrder.Idle, sim.Units.Order[Index(sim, spear)]);
        Assert.Equal(0, sim.Queues.Count);
    }

    [Fact]
    public void QueuedOrdersAreLoggedAndReplayTheSame()
    {
        var text = "rts-log 1\nseed 1\nworld 32 16 32\nticks 10\n"
            + "5 queue 0 move 20 21 1,2\n5 queue 0 attack-move 20 21 1,2 9\n6 queue 0 attack 7 1\n6 queue 0 attack-building 4 1\n";
        var log = CommandLog.Parse(text);
        Assert.Equal(new QueueOrderCommand(0, new[] { 1, 2 }, QueuedOrderKind.Move, 20, 21), log.Commands[0].Command);
        Assert.Equal(new QueueOrderCommand(0, new[] { 1, 2 }, QueuedOrderKind.AttackMove, 20, 21, 9), log.Commands[1].Command);
        Assert.Equal(new QueueOrderCommand(0, new[] { 1 }, QueuedOrderKind.Attack, 0, 0, -1, 7), log.Commands[2].Command);
        Assert.Equal(new QueueOrderCommand(0, new[] { 1 }, QueuedOrderKind.AttackBuilding, 0, 0, -1, 4), log.Commands[3].Command);
        Assert.Equal(log.ToString(), CommandLog.Parse(log.ToString()).ToString());
    }

    [Fact]
    public void TheSameQueuedOrdersGiveTheSameHash()
    {
        ulong Play()
        {
            var sim = Flat();
            var ids = new int[6];
            for (int k = 0; k < ids.Length; k++) ids[k] = sim.SpawnUnit(0, "spearman", 8 + k, 10);
            int foe = sim.SpawnUnit(1, "worker", 40, 30);
            sim.Schedule(0, Move(0, ids, 40, 10));
            sim.Schedule(0, new QueueOrderCommand(0, ids, QueuedOrderKind.Attack, 0, 0, -1, foe));
            sim.Schedule(0, new QueueOrderCommand(0, ids, QueuedOrderKind.AttackMove, 20, 45));
            sim.Run(15 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
