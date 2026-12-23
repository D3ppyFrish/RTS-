using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Reading the fight (see "Reading the fight" in docs/rules.md, <c>CombatSystem.Openings.cs</c>): soldiers fighting on
/// their own go for the enemy that has left itself open, step off harmful ground and out of a big shot's splash, and
/// holding orders still win.
/// </summary>
public class OpeningsTests
{
    private const int Ground = 3;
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

    private static int TargetOf(Simulation sim, int id) => sim.Units.Target[sim.Units.IndexOf(id)];

    [Fact]
    public void ASoldierGoesForTheStaggeredEnemyOverANearerFreshOne()
    {
        var sim = Flat();
        int me = sim.SpawnUnit(Me, "spearman", 20, 20, Stand);
        int fresh = sim.SpawnUnit(Foes, "spearman", 24, 20, Stand); // 4 off
        int reeling = sim.SpawnUnit(Foes, "spearman", 20, 25, Stand); // 5 off, but knocked down
        var u = sim.Units;
        u.Stunned[u.IndexOf(reeling)] = 200;
        Steps(sim, CombatSystem.AcquireInterval);
        Assert.Equal(reeling, TargetOf(sim, me));
        Assert.NotEqual(fresh, TargetOf(sim, me));
    }

    [Fact]
    public void ASoldierPicksOffTheEnemyStandingAlone()
    {
        var sim = Flat();
        int me = sim.SpawnUnit(Me, "spearman", 20, 20, Stand);
        sim.SpawnUnit(Foes, "spearman", 24, 20, Stand); // 4 off, with a friend beside it
        sim.SpawnUnit(Foes, "spearman", 26, 21, Stand);
        int alone = sim.SpawnUnit(Foes, "spearman", 19, 24, Stand); // 4.1 off, on its own
        Steps(sim, CombatSystem.AcquireInterval);
        Assert.Equal(alone, TargetOf(sim, me));
    }

    [Fact]
    public void ASoldierInAFightTurnsOnAnEnemyBesideItThatIsKnockedDown()
    {
        var sim = Flat();
        int me = sim.SpawnUnit(Me, "spearman", 20, 20, Stand);
        int first = sim.SpawnUnit(Foes, "spearman", 21, 20, Stand);
        Steps(sim, CombatSystem.AcquireInterval);
        Assert.Equal(first, TargetOf(sim, me));
        int other = sim.SpawnUnit(Foes, "spearman", 20, 21, Stand);
        var u = sim.Units;
        u.Stunned[u.IndexOf(other)] = 200;
        Steps(sim, CombatSystem.AcquireInterval * 2);
        Assert.Equal(other, TargetOf(sim, me));
        Assert.True(sim.Combat.Punishes > 0);
    }

    [Fact]
    public void AnAttackOrderKeepsItsTargetWhateverOpensUp()
    {
        var sim = Flat();
        int me = sim.SpawnUnit(Me, "spearman", 20, 20, Stand);
        int first = sim.SpawnUnit(Foes, "spearman", 21, 20, Stand);
        sim.Schedule(sim.Tick, new AttackCommand(Me, new[] { me }, first));
        Steps(sim, CombatSystem.AcquireInterval);
        int other = sim.SpawnUnit(Foes, "spearman", 20, 21, Stand);
        var u = sim.Units;
        u.Stunned[u.IndexOf(other)] = 200;
        Steps(sim, CombatSystem.AcquireInterval * 2);
        Assert.Equal(first, TargetOf(sim, me));
    }

    private static Simulation Bog(out int archer, bool hold)
    {
        var sim = Flat();
        for (int z = 18; z <= 22; z++)
        for (int x = 18; x <= 22; x++)
            sim.World.Set(x, Ground, z, BlockType.Bog);
        archer = sim.SpawnUnit(Me, "archer", 20, 20, Stand);
        if (hold) sim.Units.Stance[sim.Units.IndexOf(archer)] = UnitStance.Hold;
        sim.SpawnUnit(Foes, "archer", 27, 20, Stand);
        return sim;
    }

    [Fact]
    public void AnArcherInAFightStepsOffTheBog()
    {
        var sim = Bog(out int archer, hold: false);
        Steps(sim, 3 * Simulation.TicksPerSecond);
        var u = sim.Units;
        int i = u.IndexOf(archer);
        Assert.True(sim.Combat.GroundShunned > 0);
        Assert.NotEqual(BlockType.Bog, sim.World.Get(u.X[i].FloorToInt(), u.Y[i] - 1, u.Z[i].FloorToInt()));
    }

    [Fact]
    public void AnArcherHoldingItsGroundStaysOnTheBog()
    {
        var sim = Bog(out int archer, hold: true);
        Steps(sim, 3 * Simulation.TicksPerSecond);
        var u = sim.Units;
        int i = u.IndexOf(archer);
        Assert.Equal(0, sim.Combat.GroundShunned);
        Assert.Equal(BlockType.Bog, sim.World.Get(u.X[i].FloorToInt(), u.Y[i] - 1, u.Z[i].FloorToInt()));
    }

    [Fact]
    public void SoldiersStepOutOfACatapultShotsSplash()
    {
        var sim = Flat();
        for (int k = 0; k < 4; k++) sim.SpawnUnit(Me, "archer", 30 + (k & 1), 20 + k / 2, Stand);
        sim.SpawnUnit(Foes, "catapult", 30, 32, Stand); // 12 off: in its reach, out of the archers'
        Steps(sim, 12 * Simulation.TicksPerSecond);
        Assert.True(sim.Combat.ShotsDodged > 0);
    }

    [Fact]
    public void SoldiersHoldingTheirGroundTakeTheSplash()
    {
        var sim = Flat();
        for (int k = 0; k < 4; k++)
        {
            int id = sim.SpawnUnit(Me, "archer", 30 + (k & 1), 20 + k / 2, Stand);
            sim.Units.Stance[sim.Units.IndexOf(id)] = UnitStance.Hold;
        }
        sim.SpawnUnit(Foes, "catapult", 30, 32, Stand);
        Steps(sim, 12 * Simulation.TicksPerSecond);
        Assert.Equal(0, sim.Combat.ShotsDodged);
    }
}
