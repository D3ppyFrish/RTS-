using System;
using System.Linq;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Battle reports (see "Battle reports" in docs/rules.md, <c>BattleReports.cs</c>): when a real fight is over, each player in
/// it gets a report of who won, the losses, the standouts, what their armies decided and a suggestion or two.
/// </summary>
public class BattleReportTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation World()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, 3));
        sim.Fog = false;
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 10, 10);
        sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 110, 110);
        return sim;
    }

    private static int[] Spawn(Simulation sim, int owner, int n, string kind, int x, int z)
    {
        var ids = new int[n];
        for (int k = 0; k < n; k++) ids[k] = sim.SpawnUnit(owner, kind, x + k % 3 * 2, z + k / 3 * 2);
        return ids;
    }

    private static void Attack(Simulation sim, int owner, int[] ids, int x, int z)
    {
        sim.Schedule(sim.Tick, new AttackMoveCommand(owner, ids, x, z));
        sim.Step();
    }

    private static Army Army(Simulation sim, int[] ids, int hx, int hz)
    {
        sim.Schedule(sim.Tick, new ArmyCommand(0, ids, 0));
        sim.Step();
        var army = sim.Armies.All.Last();
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.Hold, hx, hz));
        sim.Step();
        return army;
    }

    /// <summary>Runs until the player has a report, at most the given seconds.</summary>
    private static BattleReport? Fight(Simulation sim, int player = 0, int seconds = 120)
    {
        for (int t = 0; t < seconds * Tps && sim.Battles.Of(player).Count == 0; t++) sim.Step();
        return sim.Battles.Of(player).LastOrDefault();
    }

    [Fact]
    public void ARealFightEndsInAReportForEachSide()
    {
        var sim = World();
        var ours = Spawn(sim, 0, 8, "spearman", 50, 50);
        var theirs = Spawn(sim, 1, 4, "spearman", 60, 50);
        Attack(sim, 0, ours, 62, 51);
        Attack(sim, 1, theirs, 50, 51);
        var mine = Fight(sim);
        Assert.NotNull(mine);
        var r = mine!;
        Assert.Equal(1, r.Number);
        Assert.Equal(new[] { 1 }, r.Foes);
        Assert.Equal(BattleOutcome.Won, r.Outcome);
        Assert.Equal(4, r.KilledCount);
        Assert.Equal(sim.Combat.Losses(0), r.LostCount);
        Assert.Equal(8, r.Fought);
        Assert.Equal(4, r.EnemyFought);
        Assert.True(r.End > r.Start);
        // The other side has its own, the other way round.
        var theirsReport = Assert.Single(sim.Battles.Of(1));
        Assert.Equal(BattleOutcome.Lost, theirsReport.Outcome);
        Assert.Equal(r.LostCount, theirsReport.KilledCount);
        // Those who did the killing stand out, and the alert went out.
        Assert.NotEmpty(r.Standouts);
        Assert.Equal(r.Standouts.Sum(s => s.Kills), r.KilledCount);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.BattleReported && e.Player == 0 && e.Subject == 1
            && e.Def == (int)BattleOutcome.Won && e.Detail == r.LostCount);
        Assert.Same(r, sim.Battles.Get(0, 1));
    }

    [Fact]
    public void ASkirmishGetsNoReport()
    {
        var sim = World();
        var ours = Spawn(sim, 0, 2, "spearman", 50, 50);
        var theirs = Spawn(sim, 1, 1, "spearman", 56, 50);
        Attack(sim, 0, ours, 56, 50);
        Assert.Null(Fight(sim, seconds: 60));
        Assert.Empty(sim.Battles.Of(1));
        Assert.Equal(0, sim.Battles.Open);
    }

    [Fact]
    public void RidersCuttingDownAnArmyAdviseCounters()
    {
        var sim = World();
        sim.Economy.PlaceFinished(0, sim.Content.Building("barracks"), 20, 10);
        var archers = Spawn(sim, 0, 6, "archer", 50, 50).Concat(Spawn(sim, 0, 6, "spearman", 44, 50)).ToArray();
        var army = Army(sim, archers, 50, 50);
        var riders = Spawn(sim, 1, 4, "rider", 66, 50);
        Attack(sim, 1, riders, 50, 51);
        var r = Fight(sim);
        Assert.NotNull(r);
        Assert.Equal(UnitRole.Cavalry, r!.BaneRole);
        Assert.True(r.BaneKills >= 2);
        if (r.Bane is { } bane) Assert.Equal(sim.Content.Unit("rider").Index, bane.Def);
        var ba = Assert.Single(r.Armies);
        Assert.Equal(army.Id, ba.Army);
        Assert.True(ba.Lost > 0);
        Assert.True(army.Count > 0, $"some of the army lives to be set: lost {r.LostCount} {string.Join(",", r.Lost)}");
        var counter = Assert.Single(r.Advice, a => a.Kind == BattleAdviceKind.CounterOn);
        Assert.Equal(army.Id, counter.Army);
        Assert.Equal(UnitRole.Cavalry, counter.Foe);
        foreach (var c in sim.Battles.Commands(0, counter)) sim.Schedule(sim.Tick, c);
        sim.Step();
        Assert.True(army.Counters);
    }

    [Fact]
    public void WithNoArmyItAdvisesTrainingWhatBeatsThem()
    {
        var sim = World();
        var barracks = sim.Economy.PlaceFinished(0, sim.Content.Building("barracks"), 20, 10);
        var archers = Spawn(sim, 0, 6, "archer", 50, 50);
        sim.Schedule(sim.Tick, new StanceCommand(0, archers, UnitStance.Hold));
        var riders = Spawn(sim, 1, 6, "rider", 66, 50);
        Attack(sim, 1, riders, 50, 51);
        var r = Fight(sim);
        Assert.NotNull(r);
        Assert.Empty(r!.Armies);
        Assert.Equal(BattleOutcome.Lost, r.Outcome);
        Assert.Equal(UnitRole.Cavalry, r.BaneRole);
        Assert.Equal(sim.Content.Unit("rider").Index, Assert.NotNull(r.Bane).Def);
        var train = Assert.Single(r.Advice, a => a.Kind == BattleAdviceKind.TrainCounter);
        var unit = sim.Content.Units[train.Unit];
        Assert.True(sim.Content.Combat.StrongAgainst(unit.Role, UnitRole.Cavalry));
        Assert.Equal(barracks!.Id, train.Building);
        var cmds = sim.Battles.Commands(0, train);
        Assert.Equal(BattleReports.TrainCount, cmds.Length);
        Assert.All(cmds, c => Assert.Equal(unit.Id, Assert.IsType<TrainCommand>(c).Unit));
        Assert.Contains(r.Advice, a => a.Kind == BattleAdviceKind.FormArmy);
    }

    [Fact]
    public void ItNotesWhichPlanRuleActed()
    {
        // Eight against three: the Aggressive plan's "when it has the upper hand, charge" acts, and the report says so.
        var sim = World();
        var men = Spawn(sim, 0, 9, "spearman", 40, 40);
        var army = Army(sim, men, 60, 60);
        sim.Schedule(sim.Tick, new ArmyPlanCommand(0, army.Id, BattlePlan.Aggressive, Array.Empty<BattleRule>()));
        sim.Step();
        var enemies = Spawn(sim, 1, 3, "spearman", 58, 58);
        Attack(sim, 1, enemies, 40, 40);
        var r = Fight(sim, seconds: 180);
        Assert.NotNull(r);
        var ba = Assert.Single(r!.Armies);
        Assert.Equal(BattlePlan.Aggressive, ba.Plan);
        var rule = r.Notes.First(n => n.Kind == ArmyNoteKind.Rule);
        Assert.Equal(army.Id, rule.Army);
        Assert.Equal(ArmySystem.Preset(BattlePlan.Aggressive)[rule.Rule], new BattleRule(rule.When, rule.Do));
        Assert.Equal(BattleOutcome.Won, r.Outcome);
    }

    [Fact]
    public void TheSameMatchWritesTheSameReports()
    {
        static string Play()
        {
            var sim = World();
            var ours = Spawn(sim, 0, 6, "spearman", 50, 50);
            var theirs = Spawn(sim, 1, 6, "archer", 62, 50);
            Attack(sim, 0, ours, 62, 51);
            Attack(sim, 1, theirs, 50, 51);
            Fight(sim);
            var r = sim.Battles.Of(0).Single();
            return $"{r.Outcome} {r.Start} {r.End} {r.X},{r.Z} {string.Join(",", r.Lost)} {string.Join(",", r.Killed)} " +
                $"{string.Join(",", r.Standouts)} {string.Join(",", r.Advice)} {sim.StateHash()}";
        }
        Assert.Equal(Play(), Play());
    }
}
