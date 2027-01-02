using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Fighting as a group (see "Fighting as a group" in docs/rules.md, <c>CombatSystem.Tactics.cs</c>): archers focus their
/// fire on one enemy, and riders go for the enemy's back line, riding round the soldiers in their way.
/// </summary>
public class TacticsTests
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
    public void ArchersFocusOnTheEnemyTheirSideIsShooting()
    {
        var sim = Flat();
        int first = sim.SpawnUnit(Me, "archer", 20, 14, Stand);
        int second = sim.SpawnUnit(Me, "archer", 20, 20, Stand);
        int near = sim.SpawnUnit(Foes, "spearman", 26, 20, Stand); // 6 from the second archer
        int shot = sim.SpawnUnit(Foes, "spearman", 26, 16, Stand); // about 7 from it, but its fellow is shooting it
        var u = sim.Units;
        sim.Schedule(sim.Tick, new StanceCommand(Foes, new[] { near, shot }, UnitStance.Hold));
        sim.Schedule(sim.Tick, new AttackCommand(Me, new[] { first }, shot));
        Steps(sim, 2); // the attack order lands, then the shooting is marked
        int i = u.IndexOf(second);
        var def = sim.Content.Unit("archer");
        Assert.Equal(shot, u.Target[u.IndexOf(first)]);
        var d = Fix64.FromInt(100);
        // Both spearmen weigh alike but for the focus.
        Assert.Equal(sim.Combat.TargetWeight(i, def, u.IndexOf(near), d) * CombatSystem.FocusWeight / 100,
            sim.Combat.TargetWeight(i, def, u.IndexOf(shot), d));
        Steps(sim, CombatSystem.AcquireInterval);
        Assert.Equal(shot, u.Target[u.IndexOf(second)]);
    }

    [Fact]
    public void AnArcherAloneTakesTheNearest()
    {
        var sim = Flat();
        int archer = sim.SpawnUnit(Me, "archer", 20, 20, Stand);
        int near = sim.SpawnUnit(Foes, "spearman", 26, 20, Stand);
        int far = sim.SpawnUnit(Foes, "spearman", 26, 16, Stand);
        sim.Schedule(sim.Tick, new StanceCommand(Foes, new[] { near, far }, UnitStance.Hold));
        Steps(sim, CombatSystem.AcquireInterval + 1);
        Assert.Equal(near, sim.Units.Target[sim.Units.IndexOf(archer)]);
    }

    [Fact]
    public void ARiderWeighsTheBackLineNearer()
    {
        var sim = Flat();
        int rider = sim.SpawnUnit(Me, "rider", 20, 20, Stand);
        int spear = sim.SpawnUnit(Foes, "spearman", 25, 20, Stand);
        int archer = sim.SpawnUnit(Foes, "archer", 28, 20, Stand);
        int healer = sim.SpawnUnit(Foes, "healer", 28, 24, Stand);
        var u = sim.Units;
        var def = sim.Content.Unit("rider");
        var d = Fix64.FromInt(1000);
        int i = u.IndexOf(rider);
        // A standing spearman is a braced spear to a charging rider (CombatSystem.Charges.cs): weighed three times as far.
        Assert.Equal(d * CombatSystem.BracedWeight / 100, sim.Combat.TargetWeight(i, def, u.IndexOf(spear), d));
        // Cavalry is strong against archers anyway; flanking halves it again.
        Assert.Equal(d * CombatSystem.StrongWeight * CombatSystem.FlankWeight / 10000, sim.Combat.TargetWeight(i, def, u.IndexOf(archer), d));
        Assert.True(sim.Combat.TargetWeight(i, def, u.IndexOf(healer), d) <= d * CombatSystem.FlankWeight / 100);
    }

    [Fact]
    public void ARiderRidesRoundTheLineToTheArchers()
    {
        var sim = Flat();
        int rider = sim.SpawnUnit(Me, "rider", 16, 30, Stand);
        int spear = sim.SpawnUnit(Foes, "spearman", 21, 30, Stand); // square in the way
        int archer = sim.SpawnUnit(Foes, "archer", 25, 30, Stand);
        var u = sim.Units;
        sim.Schedule(sim.Tick, new StanceCommand(Foes, new[] { spear, archer }, UnitStance.Hold));
        int widest = 0;
        bool reached = false;
        for (int t = 0; t < 8 * Simulation.TicksPerSecond && !reached; t++)
        {
            sim.Step();
            int i = u.IndexOf(rider);
            if (i < 0) break;
            if (u.Target[i] != 0) Assert.Equal(archer, u.Target[i]); // it does not stop for the spearman
            widest = System.Math.Max(widest, System.Math.Abs(u.Z[i].FloorToInt() - 30));
            int a = u.IndexOf(archer);
            reached = a < 0 || u.Hp[a] < sim.MaxHpOf(a);
        }
        Assert.True(widest >= 2, $"it swings out round the spearman (widest {widest} off the line)");
        Assert.True(reached, "and gets at the archer");
    }

    [Fact]
    public void WithNobodyInTheWayARiderRidesStraight()
    {
        var sim = Flat();
        int rider = sim.SpawnUnit(Me, "rider", 16, 30, Stand);
        int archer = sim.SpawnUnit(Foes, "archer", 25, 30, Stand);
        var u = sim.Units;
        sim.Schedule(sim.Tick, new StanceCommand(Foes, new[] { archer }, UnitStance.Hold));
        for (int t = 0; t < 2 * Simulation.TicksPerSecond; t++)
        {
            sim.Step();
            int i = u.IndexOf(rider);
            if (u.Order[i] == UnitOrder.Chase) Assert.Equal(30, u.OrderZ[i]);
        }
    }
}
