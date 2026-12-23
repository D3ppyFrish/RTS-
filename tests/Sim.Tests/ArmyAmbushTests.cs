using System;
using System.Linq;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Setting an ambush (see "Setting an ambush" under Armies in docs/rules.md, <c>ArmySystem.Ambush.cs</c>): an army hides in
/// cover by a trap, holds its fire, strikes together with the surprise once the enemy is well inside, lets too strong an enemy
/// pass, and once found fights or slips away as its battle plan says.
/// </summary>
public class ArmyAmbushTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int TrapX = 54, TrapZ = 56;

    /// <summary>A flat world with a wood north of the trap (z 34 to 46), a road's worth of open ground through the trap.</summary>
    private static Simulation World(bool fog = true)
    {
        var w = TestWorlds.Flat(128, 16, 128, 3);
        for (int x = 44; x <= 64; x += 3)
        for (int z = 34; z <= 46; z += 3)
            TestWorlds.Tree(w, x, z, 4);
        var sim = TestWorlds.Sim(w);
        sim.Fog = fog;
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 10, 10);
        sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 110, 110);
        return sim;
    }

    private static (Army Army, int[] Men) Raise(Simulation sim, int men, string kind = "spearman")
    {
        var ids = new int[men];
        for (int k = 0; k < men; k++) ids[k] = sim.SpawnUnit(0, kind, 30 + k % 3 * 2, 20 + k / 3 * 2);
        sim.Schedule(sim.Tick, new ArmyCommand(0, ids, 0));
        sim.Step();
        var army = sim.Armies.All.Last();
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.Ambush, TrapX, TrapZ));
        sim.Step();
        return (army, ids);
    }

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks)
    {
        for (int t = 0; t < maxTicks && !done(); t++) sim.Step();
    }

    private static int[] Column(Simulation sim, int n, string kind, int x, int z)
    {
        var ids = new int[n];
        for (int k = 0; k < n; k++) ids[k] = sim.SpawnUnit(1, kind, x - k % 2 * 2, z + k / 2 * 2 - 1);
        return ids;
    }

    private static void Walk(Simulation sim, int[] ids, int x, int z)
    {
        sim.Schedule(sim.Tick, new MoveCommand(1, ids, x, z));
        sim.Step();
    }

    [Fact]
    public void TheArmyHidesInTheWoodsByTheTrapAndHoldsItsFire()
    {
        var sim = World();
        var (army, men) = Raise(sim, 6);
        Assert.Equal(AmbushStep.Hiding, army.Ambush);
        // Its cover is in the wood, off the trap's spot.
        Assert.InRange(army.HideZ, 30, 50);
        Assert.True(Math.Abs(army.HideX - TrapX) + Math.Abs(army.HideZ - TrapZ) >= ArmySystem.HideGap);
        RunUntil(sim, () => army.Ambush == AmbushStep.Waiting, 60 * Tps);
        Assert.Equal(AmbushStep.Waiting, army.Ambush);
        sim.Step();
        Assert.True(army.HiddenCount >= 4, $"only {army.HiddenCount} hidden");
        int hidden = men.Select(sim.Units.IndexOf).First(i => sim.Armies.Hidden(i));
        Assert.True(sim.Armies.HoldsFire(hidden));
        // An enemy footman 6 columns off does not see it; it would see a soldier in the open that far.
        int hx = sim.Units.X[hidden].FloorToInt(), hz = sim.Units.Z[hidden].FloorToInt();
        int foe = sim.SpawnUnit(1, "spearman", hx + 6, hz + 1);
        sim.Schedule(sim.Tick, new StanceCommand(1, new[] { foe }, UnitStance.Hold));
        for (int t = 0; t < Tps; t++) sim.Step();
        hidden = sim.Units.IndexOf(sim.Units.Id[hidden]);
        Assert.False(sim.Vision.SeesUnit(1, hidden));
    }

    [Fact]
    public void ARiderSpotsTheAmbushFromFurtherThanAFootman()
    {
        var sim = World();
        var (army, men) = Raise(sim, 4);
        RunUntil(sim, () => army.Ambush == AmbushStep.Waiting, 60 * Tps);
        sim.Step();
        int hidden = men.Select(sim.Units.IndexOf).First(i => sim.Armies.Hidden(i));
        Assert.True(ArmySystem.Keen(sim.Content.Unit("rider")));
        Assert.False(ArmySystem.Keen(sim.Content.Unit("spearman")));
        int hx = sim.Units.X[hidden].FloorToInt(), hz = sim.Units.Z[hidden].FloorToInt();
        // A rider just outside the wood, 6 columns off, finds it.
        int id = sim.SpawnUnit(1, "rider", hx, hz + 6);
        sim.Schedule(sim.Tick, new StanceCommand(1, new[] { id }, UnitStance.Hold));
        RunUntil(sim, () => army.Ambush != AmbushStep.Waiting, 4 * Tps);
        Assert.NotEqual(AmbushStep.Waiting, army.Ambush);
        Assert.Equal(id, army.Spotter);
        Assert.Contains(sim.Events.After(-1, 1), e => e.Kind == GameEventKind.ArmyAmbushFound);
    }

    [Fact]
    public void ItSpringsOnTheEnemyWellInsideTheTrapWithTheSurprise()
    {
        var sim = World(fog: false);
        var (army, _) = Raise(sim, 8);
        RunUntil(sim, () => army.Ambush == AmbushStep.Waiting, 60 * Tps);
        Assert.Equal(AmbushStep.Waiting, army.Ambush);
        // A small column walks along the road through the trap.
        var foes = Column(sim, 3, "spearman", 20, TrapZ + 2);
        Walk(sim, foes, 100, TrapZ + 2);
        int Morale() => foes.Sum(id => sim.Units.IndexOf(id) is var i && i >= 0 ? sim.Units.Morale[i] : 0);
        int before = Morale();
        RunUntil(sim, () => { before = Math.Max(before, Morale()); return army.Ambush == AmbushStep.Sprung; }, 40 * Tps);
        Assert.Equal(AmbushStep.Sprung, army.Ambush);
        Assert.Equal(1, army.Surprises);
        // Sprung once they were in it, not as they came: they stood within the trap.
        var sprung = sim.Events.After(-1, 0).Last(e => e.Kind == GameEventKind.ArmyAmbush);
        Assert.Equal((int)ArmyAmbushNews.Sprung, sprung.Def);
        Assert.True(sprung.Detail >= 1);
        // Shaken: the column lost morale at once.
        Assert.True(Morale() <= before - foes.Length * (ArmySystem.SurpriseMorale - 1), $"morale {before} to {Morale()}");
        RunUntil(sim, () => sim.Combat.AmbushBlows > 0, 20 * Tps);
        var u = sim.Units;
        string dbg = string.Join(" | ", army.Members.Concat(foes).Select(id => u.IndexOf(id) is var i && i >= 0 ? $"{id}:{u.X[i].FloorToInt()},{u.Z[i].FloorToInt()} hp{u.Hp[i]} o{u.Order[i]} t{u.Target[i]} c{u.Combat[i]}" : $"{id}:dead"));
        Assert.True(sim.Combat.AmbushBlows > 0, dbg);
    }

    [Fact]
    public void ItLetsTooStrongAnEnemyPassAndKeepsHidden()
    {
        var sim = World(fog: false);
        var (army, _) = Raise(sim, 2);
        RunUntil(sim, () => army.Ambush == AmbushStep.Waiting, 60 * Tps);
        var foes = Column(sim, 10, "spearman", 20, TrapZ + 3);
        Walk(sim, foes, 100, TrapZ + 3);
        RunUntil(sim, () => army.LetPass > 0, 40 * Tps);
        Assert.True(army.LetPass > 0);
        Assert.Equal(AmbushStep.Waiting, army.Ambush);
        Assert.Equal(0, army.Springs);
    }

    [Fact]
    public void FoundAndOutnumberedACautiousArmySlipsAwayAndAnAggressiveOneFights()
    {
        foreach (var plan in new[] { BattlePlan.Cautious, BattlePlan.Aggressive })
        {
            var sim = World(fog: false);
            var (army, men) = Raise(sim, 3);
            sim.Schedule(sim.Tick, new ArmyPlanCommand(0, army.Id, plan, Array.Empty<BattleRule>()));
            RunUntil(sim, () => army.Ambush == AmbushStep.Waiting, 60 * Tps);
            sim.Step();
            int hidden = men.Select(sim.Units.IndexOf).First(i => sim.Armies.Hidden(i));
            int hx = sim.Units.X[hidden].FloorToInt(), hz = sim.Units.Z[hidden].FloorToInt();
            // Riders come right up to it: they find it, and far outweigh it.
            var riders = Enumerable.Range(0, 6).Select(k => sim.SpawnUnit(1, "rider", hx + k % 3 - 1, hz + 6 + k / 3)).ToArray();
            sim.Schedule(sim.Tick, new StanceCommand(1, riders, UnitStance.Hold));
            RunUntil(sim, () => army.Ambush != AmbushStep.Waiting, 4 * Tps);
            if (plan == BattlePlan.Cautious)
            {
                Assert.Equal(1, army.Slips);
                Assert.True(army.Ambush is AmbushStep.Slipping or AmbushStep.Hiding);
            }
            else
            {
                Assert.Equal(AmbushStep.Sprung, army.Ambush);
                Assert.Equal(0, army.Slips);
                Assert.Equal(0, army.Surprises); // found: no surprise left
            }
        }
    }

    [Fact]
    public void AnotherGoalForgetsTheAmbush()
    {
        var sim = World();
        var (army, men) = Raise(sim, 4);
        RunUntil(sim, () => army.Ambush == AmbushStep.Waiting, 60 * Tps);
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.Hold, 30, 30));
        sim.Step();
        Assert.Equal(AmbushStep.None, army.Ambush);
        Assert.False(sim.Armies.AnyLying);
        Assert.DoesNotContain(men, id => sim.Armies.Hidden(sim.Units.IndexOf(id)));
    }

    [Fact]
    public void TheAmbushGoalRoundTripsThroughTheLog()
    {
        var text = "rts-log 1\nseed 1\nworld 32 16 32\nticks 10\n5 army-goal 0 3 ambush 54 56\n";
        var log = CommandLog.Parse(text);
        var goal = Assert.IsType<ArmyGoalCommand>(log.Commands[0].Command);
        Assert.Equal((ArmyGoal.Ambush, 54, 56), (goal.Goal, goal.X1, goal.Z1));
        Assert.Equal(log.ToString(), CommandLog.Parse(log.ToString()).ToString());
    }
}
