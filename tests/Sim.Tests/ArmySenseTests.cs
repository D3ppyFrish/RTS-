using System;
using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Reading the battle (see "Reading the battle" under Armies in docs/rules.md, <c>ArmySystem.Sense.cs</c>): an army that
/// finds itself outmatched falls back home to regroup instead of throwing its soldiers away.
/// </summary>
public class ArmySenseTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static (Simulation Sim, Army Army, int[] Men) Setup(int men)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, 3));
        sim.Fog = false;
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 10, 10);
        var ids = new int[men];
        for (int k = 0; k < men; k++) ids[k] = sim.SpawnUnit(0, "spearman", 40 + k % 3 * 2, 40 + k / 3 * 2);
        sim.Schedule(sim.Tick, new ArmyCommand(0, ids, 0));
        sim.Step();
        var army = Assert.Single(sim.Armies.All);
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.Hold, 70, 70));
        sim.Step();
        return (sim, army, ids);
    }

    private static int[] Enemies(Simulation sim, int n, int x, int z)
    {
        var ids = new int[n];
        for (int k = 0; k < n; k++) ids[k] = sim.SpawnUnit(1, "spearman", x + k % 4 * 2, z + k / 4 * 2);
        return ids;
    }

    private static void Steps(Simulation sim, int n)
    {
        for (int t = 0; t < n; t++) sim.Step();
    }

    [Fact]
    public void PowerIsHitPointsTimesDamageASecond()
    {
        var (sim, _, men) = Setup(1);
        int i = sim.Units.IndexOf(men[0]);
        Assert.Equal(80L * 8, sim.Armies.Power(i)); // 80 hit points, 8 damage a second
        int worker = sim.SpawnUnit(1, "worker", 60, 60);
        Assert.Equal(0, sim.Armies.Power(sim.Units.IndexOf(worker)));
    }

    [Fact]
    public void AnOutmatchedArmyFallsBackToRegroup()
    {
        var (sim, army, men) = Setup(3);
        Enemies(sim, 12, 60, 60);
        for (int t = 0; t < 30 * Tps && army.State != ArmyState.FallingBack; t++) sim.Step();
        Assert.Equal(ArmyState.FallingBack, army.State);
        Assert.True(army.RegroupUntil > sim.Tick);
        Assert.Equal(1, army.Regroups);
        var u = sim.Units;
        int i = u.IndexOf(men[0]);
        Assert.Equal(UnitOrder.Move, u.Order[i]);
        Assert.True(u.OrderX[i] < 30 && u.OrderZ[i] < 30, "home to the town hall");
    }

    [Fact]
    public void AnArmyThatIsNotOutmatchedFightsOn()
    {
        var (sim, army, _) = Setup(6);
        var foes = Enemies(sim, 4, 60, 60);
        for (int t = 0; t < 40 * Tps && foes.Any(sim.Units.Exists); t++) sim.Step();
        Assert.Equal(0, army.Regroups);
        Assert.DoesNotContain(foes, sim.Units.Exists);
    }

    [Fact]
    public void AnArmyCalledToChargeFightsOnWhateverTheOdds()
    {
        var (sim, army, _) = Setup(3);
        sim.Schedule(sim.Tick, new ArmyCallCommand(0, army.Id, ArmyCall.Charge));
        sim.Step();
        Assert.True(army.Committed);
        Enemies(sim, 12, 60, 60);
        Steps(sim, 5 * Tps); // the enemy in sight and closing, it charges on
        Assert.Equal(0, army.Regroups);
        Assert.Equal(ArmyState.Advancing, army.State);
        // A new goal ends the charge.
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.Hold, 70, 70));
        sim.Step();
        Assert.False(army.Committed);
    }

    [Fact]
    public void ItGoesOutAgainOnceItHasRegrouped()
    {
        var (sim, army, _) = Setup(3);
        var foes = Enemies(sim, 12, 60, 60);
        for (int t = 0; t < 30 * Tps && army.State != ArmyState.FallingBack; t++) sim.Step();
        Assert.Equal(ArmyState.FallingBack, army.State);
        foreach (int f in foes) sim.Units.Hp[sim.Units.IndexOf(f)] = 0; // the enemy marches off
        long until = army.RegroupUntil;
        Steps(sim, (int)(until - sim.Tick) - Tps);
        Assert.Equal(ArmyState.FallingBack, army.State); // it waits its time out
        for (int t = 0; t < 90 * Tps && army.State != ArmyState.Advancing; t++) sim.Step();
        Assert.Equal(ArmyState.Advancing, army.State);
        Assert.Equal(0, army.RegroupUntil);
    }
}
