using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Battle lessons (see "Battle lessons" under Armies in docs/rules.md, <c>ArmySystem.Lessons.cs</c>): each side remembers
/// where a rival's ambushes caught it, which side a rival's raids come from and what kinds of troops keep killing its
/// soldiers, only from what it saw, and its armies and computer players act on it.
/// </summary>
public class LessonTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int TrapX = 54, TrapZ = 56;

    /// <summary>The ambush tests' world: a wood north of the trap, open ground through it.</summary>
    private static Simulation AmbushWorld()
    {
        var w = TestWorlds.Flat(128, 16, 128, 3);
        for (int x = 44; x <= 64; x += 3)
        for (int z = 34; z <= 46; z += 3)
            TestWorlds.Tree(w, x, z, 4);
        var sim = TestWorlds.Sim(w);
        sim.Fog = false;
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 10, 10);
        sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 110, 110);
        return sim;
    }

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks)
    {
        for (int t = 0; t < maxTicks && !done(); t++) sim.Step();
    }

    /// <summary>Player 0 sets an ambush; a column of player 1's walks through it; returns once it has sprung.</summary>
    private static Army SpringOnce(Simulation sim, Army? army = null)
    {
        if (army == null)
        {
            var ids = new int[8];
            for (int k = 0; k < 8; k++) ids[k] = sim.SpawnUnit(0, "spearman", 30 + k % 3 * 2, 20 + k / 3 * 2);
            sim.Schedule(sim.Tick, new ArmyCommand(0, ids, 0));
            sim.Step();
            army = sim.Armies.All.Last();
            sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.Ambush, TrapX, TrapZ));
            sim.Step();
        }
        var a = army;
        RunUntil(sim, () => a.Ambush == AmbushStep.Waiting, 90 * Tps);
        Assert.Equal(AmbushStep.Waiting, a.Ambush);
        var foes = new int[3];
        for (int k = 0; k < 3; k++) foes[k] = sim.SpawnUnit(1, "spearman", 20 - k % 2 * 2, TrapZ + 1 + k / 2 * 2);
        sim.Schedule(sim.Tick, new MoveCommand(1, foes, 100, TrapZ + 2));
        sim.Step();
        int springs = a.Springs;
        RunUntil(sim, () => a.Springs > springs, 60 * Tps);
        Assert.True(a.Springs > springs, "sprung");
        // Let it finish them and go back into cover.
        RunUntil(sim, () => foes.All(id => sim.Units.IndexOf(id) < 0) && a.Ambush == AmbushStep.Waiting, 120 * Tps);
        foreach (int id in foes)
            if (sim.Units.IndexOf(id) >= 0) sim.Units.Remove(id);
        sim.Run(2 * Tps);
        return a;
    }

    [Fact]
    public void CaughtTwiceInOneAmbushTheSideLearnsToMarchRoundIt()
    {
        var sim = AmbushWorld();
        var army = SpringOnce(sim);
        var trap = Assert.Single(sim.Armies.Traps(1));
        Assert.Equal(0, trap.Rival);
        Assert.Equal(1, trap.Times);
        Assert.False(trap.Avoided);
        Assert.DoesNotContain(sim.Armies.Perils(1), p => p.R == ArmySystem.TrapPeril);
        Assert.Empty(sim.Armies.Traps(0)); // the side that laid it learns nothing of its own trap

        SpringOnce(sim, army);
        trap = Assert.Single(sim.Armies.Traps(1));
        Assert.Equal(2, trap.Times);
        Assert.True(trap.Avoided);
        var peril = Assert.Single(sim.Armies.Perils(1), p => p.R == ArmySystem.TrapPeril);
        Assert.True(Math.Abs(peril.X - TrapX) <= ArmySystem.TrapMerge && Math.Abs(peril.Z - TrapZ) <= ArmySystem.TrapMerge, $"at {peril.X},{peril.Z}");
        // The player is told once, at the second time.
        var told = Assert.Single(sim.Events.After(-1, 1), e => e.Kind == GameEventKind.ArmyLearned && e.Def == (int)ArmyLesson.Trap);
        Assert.Equal((int)ArmyLesson.Trap, told.Def);
        Assert.Equal(0, told.Subject);
    }

    [Fact]
    public void AnArmyThatLearnedATrapGoesRoundItAndSaysSo()
    {
        var sim = AmbushWorld();
        var army = SpringOnce(sim);
        SpringOnce(sim, army);
        Assert.True(sim.Armies.Traps(1)[0].Avoided);
        // Player 1 marches an army from the west, past the trap, to the east.
        var ids = new int[4];
        for (int k = 0; k < 4; k++) ids[k] = sim.SpawnUnit(1, "spearman", 8 + k % 2 * 2, TrapZ + k / 2 * 2);
        sim.Schedule(sim.Tick, new ArmyCommand(1, ids, 0));
        sim.Step();
        var marcher = sim.Armies.Of(ids[0])!;
        sim.Schedule(sim.Tick, new ArmyGoalCommand(1, marcher.Id, ArmyGoal.Hold, 118, TrapZ));
        sim.Run(2 * Tps);
        Assert.True(marcher.ViaX >= 0, "a waypoint round the trap");
        var trap = sim.Armies.Traps(1)[0];
        long d2 = (long)(marcher.ViaX - trap.X) * (marcher.ViaX - trap.X) + (long)(marcher.ViaZ - trap.Z) * (marcher.ViaZ - trap.Z);
        Assert.True(d2 > (long)ArmySystem.TrapPeril * ArmySystem.TrapPeril);
        Assert.StartsWith("Going round the ambush at", sim.Armies.LessonText(marcher));
    }

    [Fact]
    public void WithLessonsOffNothingIsLearned()
    {
        var sim = AmbushWorld();
        sim.Armies.Learns = false;
        var army = SpringOnce(sim);
        SpringOnce(sim, army);
        Assert.Empty(sim.Armies.Traps(1));
        Assert.Equal(0, sim.Armies.TrapsLearned);
    }

    [Fact]
    public void SidesOfATownGoRoundTheCompass()
    {
        Assert.Equal(0, ArmySystem.SideOf(10, 1));
        Assert.Equal(1, ArmySystem.SideOf(10, 10));
        Assert.Equal(2, ArmySystem.SideOf(0, 10));
        Assert.Equal(4, ArmySystem.SideOf(-10, -2));
        Assert.Equal(6, ArmySystem.SideOf(1, -10));
        Assert.Equal(7, ArmySystem.SideOf(10, -10));
        for (int s = 0; s < ArmySystem.Sides; s++)
        {
            var (x, z) = ArmySystem.SideWay(s);
            Assert.Equal(s, ArmySystem.SideOf(x, z));
        }
    }

    private static Simulation OpenWorld()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(200, 16, 200, 3));
        sim.Fog = false;
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 40, 100);
        sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 180, 100);
        return sim;
    }

    private static void Raid(Simulation sim, int n, int x, int z)
    {
        var ids = Enumerable.Range(0, n).Select(k => sim.SpawnUnit(1, "spearman", x + k % 2, z + k / 2)).ToArray();
        sim.Run(3 * Tps);
        foreach (int id in ids)
            if (sim.Units.IndexOf(id) >= 0) sim.Units.Remove(id);
        sim.Run((ArmySystem.RaidGapSeconds + 3) * Tps);
    }

    [Fact]
    public void RaidsFromOneSideTeachWhichWayARivalComes()
    {
        var sim = OpenWorld();
        var hall = sim.Buildings.All.First(b => b.Owner == 0);
        var (hx, hz) = ((hall.X + hall.MaxX) / 2, (hall.Z + hall.MaxZ) / 2);
        Raid(sim, 2, hx, hz + 14); // two scouts are no raid
        Assert.Null(sim.Armies.Approach(0, 1));
        Raid(sim, 4, hx, hz + 14);
        Assert.Null(sim.Armies.Approach(0, 1)); // once is not a habit
        Raid(sim, 4, hx + 1, hz + 16);
        var way = sim.Armies.Approach(0, 1);
        Assert.NotNull(way);
        Assert.Equal(2, way!.Value.Side); // from +Z
        Assert.Equal(2, way.Value.Times);
        Assert.Contains(sim.Events.After(-1, 0), e => e.Kind == GameEventKind.ArmyLearned && e.Def == (int)ArmyLesson.Approach && e.Detail == 2);
        Assert.Null(sim.Armies.Approach(1, 0));
    }

    [Fact]
    public void LossesToOneKindOfTroopsMakeItThatRivalsBane()
    {
        var sim = OpenWorld();
        // Lessons count the fallen: a charge's blow to morale makes more of the archers give up (prisoners, not deaths),
        // which is not what this checks.
        sim.Combat.Charges = false;
        var victims = Enumerable.Range(0, 8).Select(k => sim.SpawnUnit(0, "archer", 100 + k % 4 * 2, 60 + k / 4 * 2)).ToArray();
        var riders = Enumerable.Range(0, 8).Select(k => sim.SpawnUnit(1, "rider", 100 + k % 4 * 2, 70 + k / 4 * 2)).ToArray();
        RunUntil(sim, () => victims.Count(id => sim.Units.IndexOf(id) >= 0) <= 2, 90 * Tps);
        sim.Run(2 * Tps);
        Assert.Equal(UnitRole.Cavalry, sim.Armies.Bane(0, 1));
        Assert.True(sim.Armies.Banes(0)[(int)UnitRole.Cavalry] >= ArmySystem.BaneMin);
        Assert.Contains(sim.Events.After(-1, 0), e => e.Kind == GameEventKind.ArmyLearned && e.Def == (int)ArmyLesson.Bane);
    }

    [Fact]
    public void AComputerPlayersPlanMeetsTheTroopsThatKeepKillingItEvenUnseen()
    {
        var banes = new int[CombatRules.RoleCount];
        // Nothing seen now, so a steady leader's army would have no plan...
        var (plan, rules) = AiPlayer.PlanFor(Temperament.Steady, 100, 0, 0, 0, 0);
        Assert.Equal(BattlePlan.None, plan);
        // ...but riders did most of its killing: a spear wall against their charge.
        banes[(int)UnitRole.Cavalry] = 6;
        banes[(int)UnitRole.Ranged] = 2;
        (plan, rules) = AiPlayer.PlanFor(Temperament.Steady, 100, 0, 0, 0, 0, banes);
        Assert.Contains(new BattleRule(BattleWhen.RidersCharge, BattleDo.SpearWall), rules);
        Assert.DoesNotContain(rules, r => r.When == BattleWhen.ArchersShoot);
        // Too few to be a habit.
        banes[(int)UnitRole.Cavalry] = 2;
        (plan, _) = AiPlayer.PlanFor(Temperament.Steady, 100, 0, 0, 0, 0, banes);
        Assert.Equal(BattlePlan.None, plan);
    }

    [Fact]
    public void EveryLeaderHasSomethingToSayWhenItLearns()
    {
        foreach (var l in ContentDb.Default.Leaders) Assert.NotEmpty(l.LinesAt(LeaderMoment.Learned));
    }
}
