using System.Linq;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Retreat and regroup (see "Reading the battle" under Armies in docs/rules.md, <c>ArmySystem.Sense.cs</c>): an army that
/// is outmatched or losing falls back in good order to the nearest safe rally point, and goes out again once the odds
/// are better; the player can turn it off.
/// </summary>
public class ArmyRegroupTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation World(bool hall = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, 3));
        sim.Fog = false;
        if (hall) sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 10, 10);
        return sim;
    }

    private static (Army Army, int[] Men) Raise(Simulation sim, int men, int x = 40, int z = 40)
    {
        var ids = new int[men];
        for (int k = 0; k < men; k++) ids[k] = sim.SpawnUnit(0, "spearman", x + k % 3 * 2, z + k / 3 * 2);
        sim.Schedule(sim.Tick, new ArmyCommand(0, ids, 0));
        sim.Step();
        var army = sim.Armies.All.Last();
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.Hold, 70, 70));
        sim.Step();
        return (army, ids);
    }

    /// <summary>Enemy spearmen standing their ground at (x, z): they fight what reaches them but do not give chase.</summary>
    private static int[] Enemies(Simulation sim, int n, int x, int z)
    {
        var ids = new int[n];
        for (int k = 0; k < n; k++) ids[k] = sim.SpawnUnit(1, "spearman", x + k % 4 * 2, z + k / 4 * 2);
        sim.Schedule(sim.Tick, new StanceCommand(1, ids, UnitStance.Hold));
        sim.Step();
        return ids;
    }

    private static void UntilFallingBack(Simulation sim, Army army)
    {
        for (int t = 0; t < 30 * Tps && army.State != ArmyState.FallingBack; t++) sim.Step();
        Assert.Equal(ArmyState.FallingBack, army.State);
    }

    [Fact]
    public void ItRegroupsAtTheNearestTowerRatherThanAFarTownHall()
    {
        var sim = World();
        sim.Economy.PlaceFinished(0, sim.Content.Building("watchtower"), 30, 50);
        var (army, men) = Raise(sim, 3);
        Enemies(sim, 12, 60, 60);
        UntilFallingBack(sim, army);
        Assert.Equal(RallyKind.Tower, army.Rally);
        Assert.InRange(army.RallyX, 26, 36);
        Assert.InRange(army.RallyZ, 46, 56);
        Assert.True(army.Threat > 0);
        var u = sim.Units;
        int i = u.IndexOf(men[0]);
        Assert.Equal(UnitOrder.Move, u.Order[i]);
        Assert.False(u.FightsOnTheWay(i), "it withdraws without stopping to fight");
    }

    [Fact]
    public void ItFallsBackInFormationAtThePaceOfTheSlowest()
    {
        var sim = World();
        var (army, men) = Raise(sim, 3);
        Enemies(sim, 12, 60, 60);
        UntilFallingBack(sim, army);
        var u = sim.Units;
        Assert.All(men.Where(u.Exists).Select(u.IndexOf), i => Assert.True(u.Formation[i]));
    }

    [Fact]
    public void ItLeavesOutARallyPointPastTheEnemy()
    {
        var sim = World(hall: false);
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 74, 74); // beyond the enemy, a little nearer
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 4, 4);
        var (army, _) = Raise(sim, 3);
        Enemies(sim, 12, 60, 60);
        UntilFallingBack(sim, army);
        Assert.Equal(RallyKind.Town, army.Rally);
        Assert.True(army.RallyX < 30 && army.RallyZ < 30, "the hall behind it, not the one past the enemy");
    }

    [Fact]
    public void ItRegroupsOnAHealer()
    {
        var sim = World(hall: false);
        sim.SpawnUnit(0, "healer", 30, 36);
        var (army, _) = Raise(sim, 3);
        Enemies(sim, 12, 60, 60);
        UntilFallingBack(sim, army);
        Assert.Equal(RallyKind.Healer, army.Rally);
        Assert.InRange(army.RallyX, 26, 34);
    }

    [Fact]
    public void WithNowhereToGoItBacksAwayFromTheEnemy()
    {
        var sim = World(hall: false);
        var (army, _) = Raise(sim, 3);
        Enemies(sim, 12, 60, 60);
        UntilFallingBack(sim, army);
        Assert.Equal(RallyKind.Away, army.Rally);
        Assert.True(army.RallyX < army.FledX && army.RallyZ < army.FledZ, "away from the enemy");
    }

    [Fact]
    public void ItWaitsForBetterOddsThenGoesOutAgain()
    {
        var sim = World();
        var (army, _) = Raise(sim, 3);
        Enemies(sim, 6, 60, 60);
        UntilFallingBack(sim, army);
        sim.Run((int)(army.RegroupUntil - sim.Tick) + 5 * Tps);
        Assert.Equal(ArmyState.FallingBack, army.State); // waited its time, but the enemy is still there in strength
        var (ours, threat) = sim.Armies.RegroupOdds(army);
        Assert.True(ours * 100 < threat * ArmySystem.ReengagePercent);

        // Reinforced well past the enemy, it goes out again.
        var fresh = Enumerable.Range(0, 10).Select(k => sim.SpawnUnit(0, "spearman", 20 + k % 4 * 2, 20 + k / 4 * 2)).ToArray();
        sim.Schedule(sim.Tick, new ArmyCommand(0, fresh, army.Id));
        for (int t = 0; t < 5 * Tps && army.State != ArmyState.Advancing; t++) sim.Step();
        Assert.Equal(ArmyState.Advancing, army.State);
        Assert.Equal(RallyKind.None, army.Rally);
    }

    [Fact]
    public void AnArmyThatDoesNotReadTheBattleFightsOn()
    {
        var sim = World();
        var (army, _) = Raise(sim, 3);
        sim.Schedule(sim.Tick, new ArmySenseCommand(0, army.Id, false));
        sim.Step();
        Assert.False(army.ReadsBattle);
        Enemies(sim, 12, 60, 60);
        sim.Run(10 * Tps);
        Assert.Equal(0, army.Regroups);
        Assert.Equal(ArmyState.Advancing, army.State);
    }

    [Fact]
    public void TurningItOffWhileRegroupingSendsTheArmyBackOut()
    {
        var sim = World();
        var (army, _) = Raise(sim, 3);
        Enemies(sim, 12, 60, 60);
        UntilFallingBack(sim, army);
        sim.Schedule(sim.Tick, new ArmySenseCommand(0, army.Id, false));
        sim.Step();
        Assert.Equal(ArmyState.Advancing, army.State);
        Assert.Equal(0, army.RegroupUntil);
    }

    [Fact]
    public void AFightGoingBadlyCountsAsLost()
    {
        // Lost a fifth of its weight while the enemy, already stronger, lost a twentieth: losing.
        Assert.True(ArmySystem.Losing(1000, 1200, 800, 1140));
        // The same losses on both sides: an even fight, fought on.
        Assert.False(ArmySystem.Losing(1000, 1200, 800, 960));
        // Losing fast, but still the stronger: fought on.
        Assert.False(ArmySystem.Losing(1000, 900, 800, 880));
        // Hardly a scratch: fought on.
        Assert.False(ArmySystem.Losing(1000, 1200, 950, 1200));
        // Nobody left to fight.
        Assert.False(ArmySystem.Losing(1000, 1200, 500, 0));
    }

    [Fact]
    public void AnArmyLosingAFightPullsOutBeforeItIsWipedOut()
    {
        var sim = World();
        var (army, men) = Raise(sim, 4);
        for (int k = 0; k < 7; k++) sim.SpawnUnit(1, "spearman", 60 + k % 4 * 2, 60 + k / 4 * 2); // not two to one: it goes in
        for (int t = 0; t < 60 * Tps && army.Regroups == 0; t++) sim.Step();
        Assert.Equal(1, army.Regroups);
        Assert.Contains(men, sim.Units.Exists);
    }

    [Fact]
    public void ReadingTheBattleGoesThroughTheLogAndReplaysTheSame()
    {
        var log = new CommandLog { Seed = 1, SizeX = 128, SizeY = 16, SizeZ = 128 };
        log.Add(1, new ArmySenseCommand(0, 1, false));
        log.Add(2, new ArmySenseCommand(0, 1, true));
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(log.Commands.Select(c => c.Command), back.Commands.Select(c => c.Command));

        ulong Play()
        {
            var sim = World();
            sim.Economy.PlaceFinished(0, sim.Content.Building("watchtower"), 30, 50);
            var (army, _) = Raise(sim, 3);
            Enemies(sim, 12, 60, 60);
            sim.Run(60 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
