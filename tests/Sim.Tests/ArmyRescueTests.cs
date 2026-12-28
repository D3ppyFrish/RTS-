using System;
using System.Linq;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Calls for help (see "Calls for help" under Armies in docs/rules.md, <c>ArmySystem.Rescue.cs</c>): an army in trouble calls,
/// the player's other armies weigh whether they can get there in time and win, march round to the enemy's flank or rear and
/// fall on them, and go back to their goal once it is safe.
/// </summary>
public class ArmyRescueTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation World()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(160, 16, 160, 3));
        sim.Fog = false;
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 4, 4);
        return sim;
    }

    private static Army Form(Simulation sim, int owner, int men, int x, int z, string kind = "spearman")
    {
        var ids = new int[men];
        for (int k = 0; k < men; k++) ids[k] = sim.SpawnUnit(owner, kind, x + k % 3 * 2, z + k / 3 * 2);
        sim.Schedule(sim.Tick, new ArmyCommand(owner, ids, 0));
        sim.Step();
        return sim.Armies.Of(ids[0])!;
    }

    private static void Goal(Simulation sim, Army a, ArmyGoal goal, int x, int z)
    {
        sim.Schedule(sim.Tick, new ArmyGoalCommand(a.Owner, a.Id, goal, x, z));
        sim.Step();
    }

    /// <summary>An army holding its ground that will not fall back (reading the battle off), so it is pinned there.</summary>
    private static Army Pinned(Simulation sim, int men, int x, int z)
    {
        var a = Form(sim, 0, men, x, z);
        sim.Schedule(sim.Tick, new ArmySenseCommand(0, a.Id, false));
        Goal(sim, a, ArmyGoal.Hold, x, z);
        return a;
    }

    private static void Foes(Simulation sim, int men, int x, int z, int owner = 1)
    {
        for (int k = 0; k < men; k++) sim.SpawnUnit(owner, "spearman", x + k % 4 * 2, z + k / 4 * 2);
    }

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    [Fact]
    public void APinnedArmyCallsAndAnotherComesToItsRescue()
    {
        var sim = World();
        var weak = Pinned(sim, 6, 40, 40);
        var helper = Form(sim, 0, 12, 66, 40);
        Goal(sim, helper, ArmyGoal.Hold, 66, 40);
        sim.Run(3 * Tps);
        Foes(sim, 9, 40, 46);
        RunUntil(sim, () => helper.RescueFor == weak.Id, 30 * Tps, "help comes");
        Assert.Equal(CallWhy.Pinned, weak.Calling);
        Assert.Equal(CallAnswer.Coming, weak.Answer);
        Assert.True(helper.RescueEta > 0);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.ArmyCallsHelp && e.Subject == weak.Id && e.Detail / 10000 == helper.Id);
        Assert.Equal(new[] { helper }, sim.Armies.RescuersOf(weak));
        // It marches over without picking a fight on the way.
        int i = sim.Units.IndexOf(helper.Members.First());
        RunUntil(sim, () => sim.Units.X[i].FloorToInt() < 58, 30 * Tps, "the rescuer marches over");
        Assert.Equal(UnitOrder.Move, sim.Units.Order[i]);
    }

    [Fact]
    public void ARescuerFallsOnTheEnemyFromBeyondThemAndGoesBackToItsGoal()
    {
        var sim = World();
        var weak = Pinned(sim, 8, 60, 40);
        // The helper stands beyond the enemy: the rear is its nearest way at them.
        var helper = Form(sim, 0, 14, 60, 80);
        Goal(sim, helper, ArmyGoal.Hold, 60, 80);
        sim.Run(3 * Tps);
        Foes(sim, 9, 58, 46);
        RunUntil(sim, () => helper.RescueFor == weak.Id, 30 * Tps, "help comes");
        Assert.True(helper.FlankZ > 50, $"it comes at them from its own side, beyond them ({helper.Flank} at {helper.FlankX},{helper.FlankZ})");
        RunUntil(sim, () => helper.Rescue == RescueStep.Striking, 60 * Tps, "the rescuer strikes");
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.ArmyFlankStrike && e.Subject == helper.Id && e.Detail == weak.Id);
        RunUntil(sim, () => helper.RescueFor == 0, 120 * Tps, "the rescue ends");
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.ArmyRescued && e.Subject == weak.Id && e.Def == helper.Id);
        Assert.Equal(ArmyGoal.Hold, helper.Goal);
        Assert.Equal(0, sim.Units.Count > 0 ? Enumerable.Range(0, sim.Units.Count).Count(t => sim.Units.Owner[t] == 1 && sim.Units.Hp[t] > 0) : 0);
    }

    [Fact]
    public void ARescuerComesFromTheSideWhenThatIsNearer()
    {
        var sim = World();
        var weak = Pinned(sim, 6, 40, 60);
        var helper = Form(sim, 0, 14, 72, 44);
        Goal(sim, helper, ArmyGoal.Hold, 72, 44);
        sim.Run(3 * Tps);
        Foes(sim, 9, 40, 66);
        RunUntil(sim, () => helper.RescueFor == weak.Id, 30 * Tps, "help comes");
        Assert.True(helper.Flank != FlankSide.Rear, $"{helper.Flank} at {helper.FlankX},{helper.FlankZ}; it stood at {helper.PosX},{helper.PosZ}, the army at {weak.PosX},{weak.PosZ}");
        Assert.True(helper.FlankX > 40, $"it comes round on its own side ({helper.FlankX},{helper.FlankZ})");
    }

    [Fact]
    public void NobodyComesWhenTheyCouldNotWin()
    {
        var sim = World();
        // It falls back from a far stronger enemy: no time is pressing, but what could come is no match for them.
        var weak = Form(sim, 0, 4, 40, 40);
        Goal(sim, weak, ArmyGoal.Hold, 40, 40);
        var other = Form(sim, 0, 2, 90, 40);
        Goal(sim, other, ArmyGoal.Hold, 90, 40);
        sim.Run(3 * Tps);
        Foes(sim, 16, 36, 50);
        RunUntil(sim, () => weak.Calling != CallWhy.None, 30 * Tps, "it calls");
        for (int t = 0; t < 10 * Tps; t++)
        {
            sim.Step();
            Assert.Equal(0, other.RescueFor);
        }
        Assert.Equal(CallAnswer.TooWeak, weak.Answer);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.ArmyCallsHelp && e.Def % 16 == (int)CallAnswer.TooWeak);
    }

    [Fact]
    public void NobodyComesWhenTheyWouldBeTooLate()
    {
        var sim = World();
        var weak = Pinned(sim, 1, 20, 20);
        var other = Form(sim, 0, 12, 90, 20);
        Goal(sim, other, ArmyGoal.Hold, 90, 20);
        sim.Run(3 * Tps);
        Foes(sim, 8, 20, 25);
        RunUntil(sim, () => weak.Calling != CallWhy.None || weak.Count == 0, 30 * Tps, "it calls");
        Assert.Equal(0, other.RescueFor);
        Assert.Equal(CallAnswer.TooLate, weak.Answer);
    }

    [Fact]
    public void AnArmyWithAnsweringOffKeepsToItsGoal()
    {
        var sim = World();
        var weak = Pinned(sim, 6, 40, 40);
        var other = Form(sim, 0, 12, 66, 40);
        sim.Schedule(sim.Tick, new ArmyAnswerCommand(0, other.Id, false));
        Goal(sim, other, ArmyGoal.Hold, 66, 40);
        Assert.False(other.AnswersCalls);
        sim.Run(3 * Tps);
        Foes(sim, 9, 40, 46);
        for (int t = 0; t < 20 * Tps; t++)
        {
            sim.Step();
            Assert.Equal(0, other.RescueFor);
        }
        Assert.Equal(CallAnswer.NoneFree, weak.Answer);
    }

    [Fact]
    public void TurningAnsweringOffOrANewGoalEndsARescue()
    {
        var sim = World();
        var weak = Pinned(sim, 6, 40, 40);
        var helper = Form(sim, 0, 12, 66, 40);
        Goal(sim, helper, ArmyGoal.Hold, 66, 40);
        sim.Run(3 * Tps);
        Foes(sim, 9, 40, 46);
        RunUntil(sim, () => helper.RescueFor == weak.Id, 30 * Tps, "help comes");
        Goal(sim, helper, ArmyGoal.Hold, 120, 40);
        Assert.Equal(0, helper.RescueFor);
        Assert.Equal(RescueStep.None, helper.Rescue);
    }

    [Fact]
    public void AManualArmyDoesNotAnswer()
    {
        var sim = World();
        var weak = Pinned(sim, 6, 40, 40);
        var other = Form(sim, 0, 12, 66, 40);
        sim.Schedule(sim.Tick, new ArmyStyleCommand(0, other.Id, ArmyStyle.Manual));
        Goal(sim, other, ArmyGoal.Hold, 66, 40);
        sim.Run(3 * Tps);
        Foes(sim, 9, 40, 46);
        for (int t = 0; t < 20 * Tps; t++)
        {
            sim.Step();
            Assert.Equal(0, other.RescueFor);
        }
    }

    [Fact]
    public void ComputerPlayersDoNotCallYet()
    {
        var sim = World();
        sim.Schedule(sim.Tick, new ComputerCommand(0));
        var weak = Pinned(sim, 6, 40, 40);
        var other = Form(sim, 0, 12, 66, 40);
        Goal(sim, other, ArmyGoal.Hold, 66, 40);
        sim.Run(3 * Tps);
        Foes(sim, 9, 40, 46);
        for (int t = 0; t < 20 * Tps; t++)
        {
            sim.Step();
            Assert.Equal(0, other.RescueFor);
        }
        Assert.Equal(CallWhy.None, weak.Calling);
    }

    [Fact]
    public void AnArmyThatFellBackIsJoinedOnTheEnemyFlankAndGoesBackIn()
    {
        var sim = World();
        var weak = Form(sim, 0, 4, 60, 40);
        Goal(sim, weak, ArmyGoal.Hold, 60, 40);
        var helper = Form(sim, 0, 12, 110, 60);
        Goal(sim, helper, ArmyGoal.Hold, 110, 60);
        sim.Run(3 * Tps);
        Foes(sim, 9, 58, 52);
        RunUntil(sim, () => weak.State == ArmyState.FallingBack, 30 * Tps, "it falls back");
        RunUntil(sim, () => helper.RescueFor == weak.Id, 30 * Tps, "help comes");
        Assert.Equal(CallWhy.FellBack, weak.Calling);
        // The helper waits round the enemy's flank; once the odds are good the army goes back in, and they strike together.
        RunUntil(sim, () => weak.State == ArmyState.Advancing, 120 * Tps, "it goes back in");
        RunUntil(sim, () => helper.Rescue == RescueStep.Striking || helper.RescueFor == 0, 60 * Tps, "they strike");
    }

    [Fact]
    public void AnswerCommandsGoThroughTheLogAndReplayTheSame()
    {
        var log = new CommandLog { Seed = 1, SizeX = 160, SizeY = 16, SizeZ = 160 };
        log.Add(1, new ArmyAnswerCommand(0, 2, false));
        log.Add(2, new ArmyAnswerCommand(0, 2, true));
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(log.Commands.Select(c => c.Command), back.Commands.Select(c => c.Command));

        ulong Play()
        {
            var sim = World();
            var weak = Pinned(sim, 6, 40, 40);
            var helper = Form(sim, 0, 12, 66, 40);
            Goal(sim, helper, ArmyGoal.Hold, 66, 40);
            sim.Run(3 * Tps);
            Foes(sim, 9, 40, 46);
            sim.Run(60 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }

    /// <summary>
    /// A monster has no flank to turn and armies never fall back from one, so an army at grips with one watches how the fight
    /// goes: losing its soldiers faster than it wears the stone giant down, it calls, and another army near enough marches
    /// straight at the giant and falls on it.
    /// </summary>
    [Fact]
    public void AnArmyLosingToAGiantCallsAndAnotherMarchesStraightAtIt()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(200, 16, 200, 3));
        sim.Fog = false;
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 10, 10);
        var lair = sim.Monsters.Place(sim.Content.Unit("stone_giant"), 120, 120)!;
        int giant = lair.Pack[0];
        var weak = Form(sim, 0, 12, 100, 104, "archer");
        var helper = Form(sim, 0, 24, 76, 100);
        Goal(sim, helper, ArmyGoal.Hold, 76, 100);
        Goal(sim, weak, ArmyGoal.Hold, 104, 106);
        sim.Schedule(sim.Tick, new AttackCommand(0, weak.Members.ToArray(), giant)); // stir it up
        RunUntil(sim, () => weak.Calling == CallWhy.Beast, 90 * Tps, "the army at grips with the giant calls: " +
            $"{weak.Members.Count(sim.Units.Exists)} left, giant {sim.Units.Hp[sim.Units.IndexOf(giant)]}, lasts {weak.BeastLasts} kill {weak.BeastKill} at {weak.PosX},{weak.PosZ}");
        Assert.Equal(giant, weak.Beast);
        Assert.True(weak.BeastLasts < weak.BeastKill, $"it lasts {weak.BeastLasts}s, the giant {weak.BeastKill}s");
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.ArmyCallsHelp && e.Def / 16 == (int)CallWhy.Beast);
        RunUntil(sim, () => helper.RescueFor == weak.Id, 60 * Tps, $"help comes (answer {weak.Answer}, lasts {weak.BeastLasts} kill {weak.BeastKill}, eta {sim.Armies.Eta(helper, weak.PosX, weak.PosZ)}, left {weak.Members.Count(sim.Units.Exists)}, giant {sim.Units.Hp[sim.Units.IndexOf(giant)]})");
        Assert.Equal(giant, helper.RescueBeast);
        Assert.Equal(FlankSide.Straight, helper.Flank);
        RunUntil(sim, () => helper.Rescue == RescueStep.Striking, 60 * Tps, "the rescuer falls on the giant");
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.ArmyFlankStrike && e.Subject == helper.Id && e.Def == (int)FlankSide.Straight);
    }

    /// <summary>Gargoyles out hunting by night tear into a band of archers; an army with bows of its own comes to its rescue.</summary>
    [Fact]
    public void GargoylesFallingOnArchersAtNightBringHelp()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(200, 16, 160, 3));
        sim.Fog = false;
        sim.DayNight = true;
        sim.DayStart = 20 * 60 + 58;
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 170, 10);
        var roost = sim.Monsters.Place(sim.Content.Unit("gargoyle"), 40, 80)!;
        var weak = Form(sim, 0, 8, 80, 80, "archer");
        var helper = Form(sim, 0, 9, 130, 80, "archer");
        Goal(sim, weak, ArmyGoal.Hold, 80, 80);
        Goal(sim, helper, ArmyGoal.Hold, 130, 80);
        RunUntil(sim, () => helper.RescueFor == weak.Id, 90 * Tps, $"help comes (calling {weak.Calling}, answer {weak.Answer})");
        Assert.Contains(roost.Pack, id => id == helper.RescueBeast);
    }
}
