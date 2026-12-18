using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Battle sense (see "Battle sense" in docs/rules.md, <c>CombatSystem.BattleSense.cs</c>): a player's soldier fighting
/// on its own weighs its enemies instead of taking the nearest, and turns on an enemy it can hit rather than walk past it.
/// </summary>
public class BattleSenseTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Me = 0;
    private const int Foes = 1;

    private static Simulation Flat()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.Fog = false;
        return sim;
    }

    private static int TargetOf(Simulation sim, int id) => sim.Units.Target[sim.Units.IndexOf(id)];

    private static void Steps(Simulation sim, int n)
    {
        for (int t = 0; t < n; t++) sim.Step();
    }

    [Fact]
    public void AnArcherShootsTheSpearmanItBeatsBeforeANearerRider()
    {
        var sim = Flat();
        int archer = sim.SpawnUnit(Me, "archer", 20, 20, Stand);
        int rider = sim.SpawnUnit(Foes, "rider", 25, 20, Stand); // 5 off
        int spear = sim.SpawnUnit(Foes, "spearman", 20, 26, Stand); // 6 off, but ranged beats line infantry
        Steps(sim, CombatSystem.AcquireInterval);
        Assert.Equal(spear, TargetOf(sim, archer));
        Assert.NotEqual(rider, TargetOf(sim, archer));
    }

    [Fact]
    public void ASoldierFightsASoldierBeforeANearerWorker()
    {
        var sim = Flat();
        int me = sim.SpawnUnit(Me, "spearman", 20, 20, Stand);
        sim.SpawnUnit(Foes, "worker", 23, 20, Stand); // 3 off, but cannot fight back
        int soldier = sim.SpawnUnit(Foes, "spearman", 20, 24, Stand); // 4 off
        Steps(sim, CombatSystem.AcquireInterval);
        Assert.Equal(soldier, TargetOf(sim, me));
    }

    [Fact]
    public void ASoldierGoesToFinishOffTheWounded()
    {
        var sim = Flat();
        int me = sim.SpawnUnit(Me, "spearman", 20, 20, Stand);
        int fresh = sim.SpawnUnit(Foes, "spearman", 24, 20, Stand); // 4 off
        int hurt = sim.SpawnUnit(Foes, "spearman", 20, 25, Stand); // 5 off, at a quarter of its hit points
        sim.Units.Hp[sim.Units.IndexOf(hurt)] = 20;
        Steps(sim, CombatSystem.AcquireInterval);
        Assert.Equal(hurt, TargetOf(sim, me));
        Assert.NotEqual(fresh, TargetOf(sim, me));
    }

    [Fact]
    public void ASoldierLetsABrokenEnemyRunAndFightsOneStillFighting()
    {
        var sim = Flat();
        int me = sim.SpawnUnit(Me, "spearman", 20, 20, Stand);
        int running = sim.SpawnUnit(Foes, "spearman", 23, 20, Stand); // 3 off, broken
        int fighting = sim.SpawnUnit(Foes, "spearman", 20, 25, Stand); // 5 off
        var u = sim.Units;
        u.Rout[u.IndexOf(running)] = 100;
        u.Hp[u.IndexOf(running)] = 10; // nearly dead, but running: still let go
        Steps(sim, CombatSystem.AcquireInterval);
        Assert.Equal(fighting, TargetOf(sim, me));
    }

    [Fact]
    public void AChaserTurnsOnAnEnemyItCanHitNow()
    {
        var sim = Flat();
        int me = sim.SpawnUnit(Me, "spearman", 20, 20, Stand);
        int archer = sim.SpawnUnit(Foes, "archer", 27, 20, Stand);
        Steps(sim, CombatSystem.AcquireInterval);
        Assert.Equal(archer, TargetOf(sim, me));
        var u = sim.Units;
        int i = u.IndexOf(me);
        int blocker = sim.SpawnUnit(Foes, "spearman", (u.X[i] + Fix64.One).FloorToInt(), u.Z[i].FloorToInt(), Stand);
        Steps(sim, 2 * CombatSystem.AcquireInterval);
        Assert.Equal(blocker, TargetOf(sim, me));
    }

    [Fact]
    public void AnAttackOrderIsKeptEvenWithAnEnemyAtHand()
    {
        var sim = Flat();
        int me = sim.SpawnUnit(Me, "spearman", 20, 20, Stand);
        int archer = sim.SpawnUnit(Foes, "archer", 27, 20, Stand);
        sim.Schedule(sim.Tick, new AttackCommand(Me, new[] { me }, archer));
        Steps(sim, CombatSystem.AcquireInterval);
        var u = sim.Units;
        int i = u.IndexOf(me);
        sim.SpawnUnit(Foes, "spearman", (u.X[i] + Fix64.One).FloorToInt(), u.Z[i].FloorToInt(), Stand);
        Steps(sim, 2 * CombatSystem.AcquireInterval);
        Assert.Equal(archer, TargetOf(sim, me));
    }

    [Fact]
    public void WeightsMultiply()
    {
        var sim = Flat();
        int me = sim.SpawnUnit(Me, "archer", 20, 20, Stand);
        int spear = sim.SpawnUnit(Foes, "spearman", 30, 30, Stand); // out of reach
        int worker = sim.SpawnUnit(Foes, "worker", 40, 40, Stand);
        var u = sim.Units;
        int i = u.IndexOf(me), s = u.IndexOf(spear), w = u.IndexOf(worker);
        var def = sim.Content.Unit("archer");
        var d = Fix64.FromInt(400);
        Assert.Equal(Fix64.FromInt(200), sim.Combat.TargetWeight(i, def, s, d)); // strong against
        u.Hp[s] = 10;
        Assert.Equal(Fix64.FromInt(100), sim.Combat.TargetWeight(i, def, s, d)); // and wounded
        // Ranged beats workers too: strong (half) and harmless (three times).
        Assert.Equal(Fix64.FromInt(600), sim.Combat.TargetWeight(i, def, w, d));
    }

    // --- Skirmishing ---------------------------------------------------------------------------------

    /// <summary>Steps until unit id has shot (its cooldown set), at most maxTicks; true if it did.</summary>
    private static bool UntilShot(Simulation sim, int id, int maxTicks = 100)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            sim.Step();
            int i = sim.Units.IndexOf(id);
            if (i >= 0 && sim.Units.Cooldown[i] > 0) return true;
        }
        return false;
    }

    [Fact]
    public void AnArcherStepsBackFromASpearmanBetweenShots()
    {
        var sim = Flat();
        int archer = sim.SpawnUnit(Me, "archer", 20, 20, Stand);
        int spear = sim.SpawnUnit(Foes, "spearman", 22, 20, Stand);
        Assert.True(UntilShot(sim, archer));
        var u = sim.Units;
        int i = u.IndexOf(archer);
        Assert.True(u.Kite[i] > 0);
        Assert.Equal(UnitOrder.Move, u.Order[i]);
        Assert.True(u.OrderX[i] < 20, "it steps away from the spearman");
        var x0 = u.X[i];
        Steps(sim, 10);
        Assert.True(u.X[u.IndexOf(archer)] < x0);
        Assert.Equal(spear, TargetOf(sim, archer)); // and keeps shooting the same one
    }

    [Fact]
    public void ASkirmishingArcherBeatsASpearmanOneOnOne()
    {
        var sim = Flat();
        int archer = sim.SpawnUnit(Me, "archer", 32, 20, Stand);
        int spear = sim.SpawnUnit(Foes, "spearman", 38, 20, Stand);
        for (int t = 0; t < 60 * Simulation.TicksPerSecond && sim.Units.Exists(archer) && sim.Units.Exists(spear); t++) sim.Step();
        Assert.True(sim.Units.Exists(archer));
        Assert.False(sim.Units.Exists(spear));
    }

    [Fact]
    public void NoStepBackFromAFasterRiderOrWhileHoldingGround()
    {
        var sim = Flat();
        int a = sim.SpawnUnit(Me, "archer", 20, 20, Stand);
        sim.SpawnUnit(Foes, "rider", 22, 20, Stand); // faster than it: no use running
        int b = sim.SpawnUnit(Me, "archer", 20, 50, Stand);
        sim.SpawnUnit(Foes, "spearman", 22, 50, Stand);
        sim.Schedule(sim.Tick, new StanceCommand(Me, new[] { b }, UnitStance.Hold));
        Assert.True(UntilShot(sim, a));
        Assert.True(UntilShot(sim, b));
        Assert.Equal(0, sim.Units.Kite[sim.Units.IndexOf(a)]);
        Assert.Equal(0, sim.Units.Kite[sim.Units.IndexOf(b)]);
    }
}
