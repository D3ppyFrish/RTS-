using System;
using System.Linq;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Battle plans (see "Battle plans" under Armies in docs/rules.md, <c>ArmySystem.Plans.cs</c>): the player gives an army a few
/// "when this happens, do that" rules, and the army acts on the first that holds, steering its own judgment.
/// </summary>
public class ArmyPlanTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation World()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, 3));
        sim.Fog = false;
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 10, 10);
        return sim;
    }

    private static (Army Army, int[] Men) Raise(Simulation sim, int men, string kind = "spearman", int x = 40, int z = 40, int hx = 70, int hz = 70)
    {
        var ids = new int[men];
        for (int k = 0; k < men; k++) ids[k] = sim.SpawnUnit(0, kind, x + k % 3 * 2, z + k / 3 * 2);
        sim.Schedule(sim.Tick, new ArmyCommand(0, ids, 0));
        sim.Step();
        var army = sim.Armies.All.Last();
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.Hold, hx, hz));
        sim.Step();
        return (army, ids);
    }

    private static int[] Enemies(Simulation sim, int n, int x, int z, string kind = "spearman")
    {
        var ids = new int[n];
        for (int k = 0; k < n; k++) ids[k] = sim.SpawnUnit(1, kind, x + k % 4 * 2, z + k / 4 * 2);
        sim.Schedule(sim.Tick, new StanceCommand(1, ids, UnitStance.Hold));
        sim.Step();
        return ids;
    }

    private static void Plan(Simulation sim, Army army, BattlePlan plan, params BattleRule[] rules)
    {
        sim.Schedule(sim.Tick, new ArmyPlanCommand(0, army.Id, plan, rules));
        sim.Step();
    }

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks)
    {
        for (int t = 0; t < maxTicks && !done(); t++) sim.Step();
    }

    [Fact]
    public void ANewArmyHasNoPlanAndAReadyMadeOneCanBePickedAndChanged()
    {
        var sim = World();
        var (army, _) = Raise(sim, 3);
        Assert.Equal(BattlePlan.None, army.Plan);
        Assert.Empty(army.PlanRules);
        Plan(sim, army, BattlePlan.Cautious);
        Assert.Equal(BattlePlan.Cautious, army.Plan);
        Assert.Equal(ArmySystem.Preset(BattlePlan.Cautious), army.PlanRules);
        // Changed by hand: its rules are its own.
        var changed = army.PlanRules.Skip(1).ToArray();
        Plan(sim, army, BattlePlan.None, changed);
        Assert.Equal(BattlePlan.Custom, army.Plan);
        Assert.Equal(changed, army.PlanRules);
        // Too many rules: only the first few count.
        Plan(sim, army, BattlePlan.None, Enumerable.Repeat(new BattleRule(BattleWhen.Hurt, BattleDo.Regroup), 10).ToArray());
        Assert.Equal(ArmySystem.MaxRules, army.PlanRules.Count);
        // No plan again.
        Plan(sim, army, BattlePlan.None);
        Assert.Equal(BattlePlan.None, army.Plan);
        Assert.Empty(army.PlanRules);
    }

    [Fact]
    public void OnlyItsOwnerGivesAnArmyAPlan()
    {
        var sim = World();
        var (army, _) = Raise(sim, 3);
        sim.Schedule(sim.Tick, new ArmyPlanCommand(1, army.Id, BattlePlan.Aggressive, Array.Empty<BattleRule>()));
        sim.Step();
        Assert.Equal(BattlePlan.None, army.Plan);
    }

    [Fact]
    public void WithAPlanItFallsBackOnlyWhenARuleSaysSo()
    {
        // Outmatched four to one: on its own it would fall back, but its plan says to stand its ground.
        var sim = World();
        var (army, _) = Raise(sim, 3);
        Plan(sim, army, BattlePlan.None, new BattleRule(BattleWhen.Outnumbered, BattleDo.Hold));
        Enemies(sim, 12, 60, 60);
        RunUntil(sim, () => army.Acting >= 0, 30 * Tps);
        Assert.Equal(0, army.Acting);
        sim.Run(3 * Tps);
        Assert.Equal(ArmyState.Advancing, army.State);
        Assert.Equal(new BattleRule(BattleWhen.Outnumbered, BattleDo.Hold), ArmySystem.ActingRule(army));
    }

    [Fact]
    public void FallingBackToATowerGoesToATowerOverANearerTownHall()
    {
        var sim = World();
        sim.Economy.PlaceFinished(0, sim.Content.Building("watchtower"), 4, 76);
        var (army, _) = Raise(sim, 3, x: 30, z: 30);
        Plan(sim, army, BattlePlan.Cautious);
        Enemies(sim, 12, 50, 50);
        RunUntil(sim, () => army.State == ArmyState.FallingBack, 30 * Tps);
        Assert.Equal(ArmyState.FallingBack, army.State);
        Assert.Equal(RallyKind.Tower, army.Rally);
        Assert.Equal(BattleDo.FallBackTower, ArmySystem.ActingRule(army)?.Do);
        Assert.InRange(army.RallyZ, 66, 86);
    }

    [Fact]
    public void FallingBackToATowerWithNoTowerGoesToTheNearestSafePlace()
    {
        var sim = World();
        var (army, _) = Raise(sim, 3, x: 30, z: 30);
        Plan(sim, army, BattlePlan.None, new BattleRule(BattleWhen.Outnumbered, BattleDo.FallBackTower));
        Enemies(sim, 12, 50, 50);
        RunUntil(sim, () => army.State == ArmyState.FallingBack, 30 * Tps);
        Assert.Equal(ArmyState.FallingBack, army.State);
        Assert.Equal(RallyKind.Town, army.Rally);
    }

    [Fact]
    public void ASpearWallRuleBracesEvenWithAdaptingOff()
    {
        var sim = World();
        var (army, _) = Raise(sim, 8, hx: 40, hz: 44);
        sim.Schedule(sim.Tick, new ArmyTacticsCommand(0, army.Id, false));
        Plan(sim, army, BattlePlan.None, new BattleRule(BattleWhen.RidersCharge, BattleDo.SpearWall));
        sim.Run(3 * Tps);
        var riders = Enumerable.Range(0, 4).Select(k => sim.SpawnUnit(1, "rider", 40 + k * 2, 76)).ToArray();
        sim.Schedule(sim.Tick, new AttackMoveCommand(1, riders, 40, 40));
        RunUntil(sim, () => (army.Tactics & ArmyTactic.Brace) != 0, 6 * Tps);
        Assert.True((army.Tactics & ArmyTactic.Brace) != 0);
        Assert.Equal(BattleDo.SpearWall, ArmySystem.ActingRule(army)?.Do);
    }

    [Fact]
    public void WhenTheEnemyBreaksItChasesThem()
    {
        var sim = World();
        var (army, men) = Raise(sim, 6, hx: 40, hz: 40);
        var foes = Enemies(sim, 4, 40, 54);
        Plan(sim, army, BattlePlan.Aggressive);
        sim.Run(2 * Tps);
        var u = sim.Units;
        foreach (int id in foes) u.Rout[u.IndexOf(id)] = 20 * Tps; // their line breaks
        RunUntil(sim, () => army.Acting >= 0, 3 * Tps);
        Assert.Equal(new BattleRule(BattleWhen.EnemyBreaks, BattleDo.Chase), ArmySystem.ActingRule(army));
        sim.Run(2);
        int chasing = men.Count(id => u.IndexOf(id) is >= 0 and var i && foes.Contains(u.Target[i]));
        Assert.True(chasing >= men.Length / 2, $"{chasing} of {men.Length} soldiers chase the routed");
    }

    [Fact]
    public void HoldingTheLineItDoesNotChaseTheBroken()
    {
        var sim = World();
        var (army, men) = Raise(sim, 6, hx: 40, hz: 40);
        var foes = Enemies(sim, 4, 40, 54);
        Plan(sim, army, BattlePlan.HoldTheLine);
        sim.Run(2 * Tps);
        var u = sim.Units;
        foreach (int id in foes) u.Rout[u.IndexOf(id)] = 20 * Tps;
        RunUntil(sim, () => army.Acting >= 0, 3 * Tps);
        Assert.Equal(new BattleRule(BattleWhen.EnemyBreaks, BattleDo.Hold), ArmySystem.ActingRule(army));
        sim.Run(2 * Tps);
        Assert.InRange(army.PosZ, 36, 46);
    }

    [Fact]
    public void ArmyCalledToChargeDoesNotFallBackByItsPlan()
    {
        var sim = World();
        var (army, _) = Raise(sim, 3);
        Plan(sim, army, BattlePlan.Cautious);
        Enemies(sim, 12, 60, 60);
        sim.Schedule(sim.Tick, new ArmyCallCommand(0, army.Id, ArmyCall.Charge));
        sim.Run(8 * Tps);
        Assert.Equal(ArmyState.Advancing, army.State);
    }

    [Fact]
    public void ThePlanCommandRoundTripsThroughTheLog()
    {
        var text = "rts-log 1\nseed 1\nworld 32 16 32\nticks 10\n5 army-plan 0 3 Custom Outnumbered:FallBackTower,EnemyBreaks:Chase\n6 army-plan 0 3 Cautious -\n";
        var log = CommandLog.Parse(text);
        Assert.Equal(new ArmyPlanCommand(0, 3, BattlePlan.Custom, new[]
        {
            new BattleRule(BattleWhen.Outnumbered, BattleDo.FallBackTower),
            new BattleRule(BattleWhen.EnemyBreaks, BattleDo.Chase),
        }), log.Commands[0].Command);
        Assert.Equal(new ArmyPlanCommand(0, 3, BattlePlan.Cautious, Array.Empty<BattleRule>()), log.Commands[1].Command);
        Assert.Equal(log.ToString(), CommandLog.Parse(log.ToString()).ToString());
        Assert.Throws<FormatException>(() => CommandLog.Parse("rts-log 1\nseed 1\nworld 32 16 32\nticks 10\n5 army-plan 0 3 Custom Outnumbered\n"));
    }

    [Fact]
    public void APlanSteersTheSameInputsToTheSameHash()
    {
        static ulong Play()
        {
            var sim = World();
            var (army, _) = Raise(sim, 4, hx: 40, hz: 40);
            Enemies(sim, 8, 40, 56);
            Plan(sim, army, BattlePlan.Aggressive);
            sim.Run(10 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
