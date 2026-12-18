using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Keeping the back line (see "Keeping the back line" in docs/rules.md, <c>CombatSystem.BackLine.cs</c>): healers hang
/// back and tend the wounded, melee soldiers peel enemies off their archers and healers, and skirmishers fall back
/// behind their own melee soldiers.
/// </summary>
public class BackLineTests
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

    private static void Steps(Simulation sim, int n)
    {
        for (int t = 0; t < n; t++) sim.Step();
    }

    [Fact]
    public void AHealerDoesNotWalkIntoAFightOnItsOwn()
    {
        var sim = Flat();
        int healer = sim.SpawnUnit(Me, "healer", 20, 20, Stand);
        int foe = sim.SpawnUnit(Foes, "spearman", 26, 20, Stand); // in sight, out of reach
        sim.Schedule(sim.Tick, new StanceCommand(Foes, new[] { foe }, UnitStance.Hold));
        Steps(sim, 3 * Simulation.TicksPerSecond);
        var u = sim.Units;
        Assert.True(u.X[u.IndexOf(healer)] < Fix64.FromInt(21), "it stays behind instead of charging the spearman");
    }

    [Fact]
    public void ADruidStillFightsFromRange()
    {
        // The druid heals too, but fights with its bolts: it closes to shooting range as other casters do.
        var sim = Flat();
        int druid = sim.SpawnUnit(Me, "druid", 20, 20, Stand);
        int foe = sim.SpawnUnit(Foes, "spearman", 29, 20, Stand); // in sight, out of its range
        sim.Schedule(sim.Tick, new StanceCommand(Foes, new[] { foe }, UnitStance.Hold));
        Steps(sim, 3 * Simulation.TicksPerSecond);
        var u = sim.Units;
        Assert.True(u.X[u.IndexOf(druid)] > Fix64.FromInt(21), "it walks into range");
    }

    [Fact]
    public void AHealerOrderedToAttackStillGoes()
    {
        var sim = Flat();
        int healer = sim.SpawnUnit(Me, "healer", 20, 20, Stand);
        int foe = sim.SpawnUnit(Foes, "spearman", 26, 20, Stand);
        sim.Schedule(sim.Tick, new StanceCommand(Foes, new[] { foe }, UnitStance.Hold));
        sim.Schedule(sim.Tick, new AttackCommand(Me, new[] { healer }, foe));
        Steps(sim, 3 * Simulation.TicksPerSecond);
        var u = sim.Units;
        Assert.True(u.X[u.IndexOf(healer)] > Fix64.FromInt(22));
    }

    [Fact]
    public void AHealerWalksBehindAHurtAllyAndHealsIt()
    {
        var sim = Flat();
        int healer = sim.SpawnUnit(Me, "healer", 20, 20, Stand);
        int ally = sim.SpawnUnit(Me, "spearman", 27, 20, Stand); // in sight, out of healing reach
        int foe = sim.SpawnUnit(Foes, "spearman", 29, 20, Stand);
        var u = sim.Units;
        sim.Schedule(sim.Tick, new StanceCommand(Foes, new[] { foe }, UnitStance.Hold));
        sim.Schedule(sim.Tick, new StanceCommand(Me, new[] { ally }, UnitStance.Hold));
        u.Hp[u.IndexOf(ally)] = 30;
        u.Target[u.IndexOf(ally)] = foe;
        Steps(sim, CombatSystem.AcquireInterval);
        int h = u.IndexOf(healer);
        Assert.Equal(UnitOrder.Move, u.Order[h]);
        Assert.True(u.OrderX[h] < 27, "it stands on the far side of the ally from the enemy");
        Steps(sim, 4 * Simulation.TicksPerSecond);
        h = u.IndexOf(healer);
        int a = u.IndexOf(ally);
        Fix64 dx = u.X[h] - u.X[a];
        Assert.True(dx < Fix64.Zero && dx > -Fix64.FromInt(6), "within healing reach, behind it");
        Assert.True(u.Hp[a] > 30, "and heals it");
        Assert.True(u.X[h] < u.X[u.IndexOf(foe)] - Fix64.FromInt(3), "not up against the enemy");
    }

    [Fact]
    public void ASpearmanPeelsAnEnemyOffItsArcher()
    {
        var sim = Flat();
        int me = sim.SpawnUnit(Me, "spearman", 20, 20, Stand);
        int archer = sim.SpawnUnit(Me, "archer", 20, 26, Stand);
        int near = sim.SpawnUnit(Foes, "spearman", 24, 20, Stand); // 4 off
        int onArcher = sim.SpawnUnit(Foes, "spearman", 20, 25, Stand); // 5 off, but at its archer
        var u = sim.Units;
        u.Target[u.IndexOf(onArcher)] = archer;
        sim.Schedule(sim.Tick, new StanceCommand(Foes, new[] { near, onArcher }, UnitStance.Hold)); // they stand where they are
        int i = u.IndexOf(me);
        var def = sim.Content.Unit("spearman");
        var d = Fix64.FromInt(100);
        Assert.Equal(Fix64.FromInt(50), sim.Combat.TargetWeight(i, def, u.IndexOf(onArcher), d));
        Assert.Equal(d, sim.Combat.TargetWeight(i, def, u.IndexOf(near), d));
        Steps(sim, CombatSystem.AcquireInterval);
        Assert.Equal(onArcher, u.Target[u.IndexOf(me)]);
    }

    [Fact]
    public void AnArcherFallsBackBehindItsSpearman()
    {
        var sim = Flat();
        int archer = sim.SpawnUnit(Me, "archer", 20, 20, Stand);
        sim.SpawnUnit(Foes, "spearman", 22, 20, Stand);
        sim.SpawnUnit(Me, "spearman", 21, 22, Stand); // beside the enemy, to the archer's side
        var u = sim.Units;
        for (int t = 0; t < 100; t++)
        {
            sim.Step();
            if (u.Kite[u.IndexOf(archer)] > 0) break;
        }
        int i = u.IndexOf(archer);
        Assert.True(u.Kite[i] > 0);
        // Straight away would be 4 columns west on the same row; behind the spearman is north-west of it.
        Assert.True(u.OrderZ[i] >= 22, $"it falls back behind the spearman (went to {u.OrderX[i]},{u.OrderZ[i]})");
    }
}
