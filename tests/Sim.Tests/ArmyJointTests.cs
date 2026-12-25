using System;
using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Fighting as one (see "Fighting as one" under Armies in docs/rules.md, <c>ArmySystem.Joint.cs</c>): armies joined into a
/// host agree on a target, wait on their sides until all are in place, strike together and send help to one that is losing.
/// </summary>
public class ArmyJointTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation World()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, 3));
        sim.Fog = false;
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 4, 4);
        return sim;
    }

    private static Army Form(Simulation sim, int men, int x, int z)
    {
        var ids = new int[men];
        for (int k = 0; k < men; k++) ids[k] = sim.SpawnUnit(0, "spearman", x + k % 3 * 2, z + k / 3 * 2);
        sim.Schedule(sim.Tick, new ArmyCommand(0, ids, 0));
        sim.Step();
        return sim.Armies.Of(ids[0])!;
    }

    private static void Host(Simulation sim, params Army[] armies)
    {
        sim.Schedule(sim.Tick, new ArmyHostCommand(0, armies.Select(a => a.Id).ToArray()));
        sim.Step();
    }

    private static void Goal(Simulation sim, Army a, ArmyGoal goal, int x, int z)
    {
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, a.Id, goal, x, z));
        sim.Step();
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
    public void ArmiesJoinAHostAndLeaveIt()
    {
        var sim = World();
        var a = Form(sim, 3, 30, 30);
        var b = Form(sim, 3, 30, 60);
        var c = Form(sim, 3, 60, 30);
        Host(sim, a, b, c);
        var host = Assert.Single(sim.Armies.Hosts);
        Assert.Equal(new[] { a.Id, b.Id, c.Id }, host.Armies);
        Assert.All(new[] { a, b, c }, x => Assert.Equal(host.Id, x.Host));

        // One army taken out fights alone; the last two left are still a host.
        sim.Schedule(sim.Tick, new ArmyHostCommand(0, new[] { c.Id }));
        sim.Step();
        Assert.Equal(0, c.Host);
        Assert.Equal(new[] { a.Id, b.Id }, host.Armies);
        // Another one out and the host is gone.
        sim.Schedule(sim.Tick, new ArmyHostCommand(0, new[] { b.Id }));
        sim.Step();
        Assert.Empty(sim.Armies.Hosts);
        Assert.Equal(0, a.Host);

        // Not another player's armies.
        int theirs = sim.SpawnUnit(1, "spearman", 100, 100);
        sim.Schedule(sim.Tick, new ArmyCommand(1, new[] { theirs }, 0));
        sim.Step();
        var other = sim.Armies.Of(theirs)!;
        sim.Schedule(sim.Tick, new ArmyHostCommand(0, new[] { a.Id, other.Id }));
        sim.Step();
        Assert.Empty(sim.Armies.Hosts);
    }

    [Fact]
    public void AnAttackGivenToOneGoesToTheWholeHostAndTheyAgreeOnTheTarget()
    {
        var sim = World();
        var hall = sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 96, 96)!;
        sim.Economy.PlaceFinished(1, sim.Content.Building("house"), 106, 90);
        var a = Form(sim, 4, 60, 100);
        var b = Form(sim, 4, 100, 60);
        Host(sim, a, b);
        Goal(sim, a, ArmyGoal.AttackTown, 100, 100);
        Assert.Equal(ArmyGoal.AttackTown, b.Goal);
        Assert.Equal((100, 100), (b.X, b.Z));
        sim.Run(2 * Tps);
        Assert.Equal(hall.Id, a.Target);
        Assert.Equal(hall.Id, b.Target);
        Assert.Equal(hall.Id, sim.Armies.Hosts[0].Target);
    }

    [Fact]
    public void TheyWaitOnTheirSidesUntilAllAreThereThenStrikeTogether()
    {
        var sim = World();
        var hall = sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 96, 96)!;
        int tx = (hall.X + hall.MaxX) / 2, tz = (hall.Z + hall.MaxZ) / 2;
        var near = Form(sim, 4, 76, 92); // close by
        var far = Form(sim, 4, 30, 40);  // a long way off
        Host(sim, near, far);
        Goal(sim, near, ArmyGoal.AttackTown, tx, tz);
        sim.Run(2 * Tps);
        Assert.Equal(JointStep.Closing, far.Joint);
        // Each its own side, well apart, both about the distance out.
        long apart = (long)(near.SideX - far.SideX) * (near.SideX - far.SideX) + (long)(near.SideZ - far.SideZ) * (near.SideZ - far.SideZ);
        Assert.True(apart >= 16 * 16, $"sides {near.SideX},{near.SideZ} and {far.SideX},{far.SideZ} are apart");

        // The near army gets to its side first and waits there, leaving the hall alone.
        RunUntil(sim, () => near.Joint == JointStep.Waiting, 40 * Tps, "the near army is on its side");
        int hp = hall.Health;
        for (int t = 0; t < 8 * Tps && far.Joint != JointStep.Waiting && !sim.Armies.Hosts[0].Struck; t++)
        {
            sim.Step();
            Assert.Equal(JointStep.Waiting, near.Joint);
        }
        Assert.Equal(hp, hall.Health);
        Assert.False(sim.Armies.Hosts[0].Struck);

        // Once the far one is on its side too they go in together.
        RunUntil(sim, () => sim.Armies.Hosts[0].Struck, 90 * Tps, "the host strikes");
        Assert.Equal(JointStep.Striking, near.Joint);
        Assert.Equal(JointStep.Striking, far.Joint);
        RunUntil(sim, () => sim.Buildings.Get(hall.Id) == null, 240 * Tps, "the hall falls");
    }

    [Fact]
    public void TheHostStrikesWithSoldiersJustFallen()
    {
        // A soldier dying the tick before the host strikes may still be on an army's roll, the army not having stepped yet:
        // the charge goes to the living.
        // The far army a long way off, so the near one waits the whole time and the host strikes when it tires of waiting.
        var sim = TestWorlds.Sim(TestWorlds.Flat(320, 16, 320, 3));
        sim.Fog = false;
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 4, 4);
        var hall = sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 290, 290)!;
        int tx = (hall.X + hall.MaxX) / 2, tz = (hall.Z + hall.MaxZ) / 2;
        var near = Form(sim, 4, 270, 286);
        var far = Form(sim, 4, 6, 10);
        Host(sim, near, far);
        Goal(sim, near, ArmyGoal.AttackTown, tx, tz);
        var host = sim.Armies.Hosts[0];
        RunUntil(sim, () => host.WaitFrom != 0 || host.Struck, 60 * Tps, "the first army waits");
        bool fell = false;
        RunUntil(sim, () =>
        {
            if (!fell && sim.Tick - host.WaitFrom >= ArmySystem.WaitSeconds * Tps - 2)
            {
                fell = true;
                foreach (var a in new[] { near, far }) sim.Units.Remove(a.Members.Last());
            }
            return host.Struck;
        }, (ArmySystem.WaitSeconds + 5) * Tps, "the host strikes");
        Assert.True(fell, $"fell before the strike (waited from {host.WaitFrom}, now {sim.Tick})");
        sim.Run(2 * Tps);
        Assert.Equal(JointStep.Striking, near.Joint);
        Assert.Equal(3, near.Count);
    }

    [Fact]
    public void AWaitingArmySetUponSpringsTheAttack()
    {
        var sim = World();
        var hall = sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 96, 96)!;
        int tx = (hall.X + hall.MaxX) / 2, tz = (hall.Z + hall.MaxZ) / 2;
        var near = Form(sim, 6, 76, 92);
        var far = Form(sim, 4, 10, 40);
        Host(sim, near, far);
        Goal(sim, near, ArmyGoal.AttackTown, tx, tz);
        RunUntil(sim, () => near.Joint == JointStep.Waiting, 40 * Tps, "the near army is on its side");
        Assert.False(sim.Armies.Hosts[0].Struck);
        // A defender comes out at it.
        int foe = sim.SpawnUnit(1, "spearman", near.PosX + 4, near.PosZ);
        sim.Schedule(sim.Tick, new AttackMoveCommand(1, new[] { foe }, near.PosX, near.PosZ));
        RunUntil(sim, () => sim.Armies.Hosts[0].Struck, 20 * Tps, "the host strikes early");
    }

    [Fact]
    public void AnArmyThatIsLosingIsSentHelp()
    {
        var sim = World();
        var weak = Form(sim, 3, 40, 40);
        var helper = Form(sim, 8, 80, 40);
        Host(sim, weak, helper);
        Goal(sim, weak, ArmyGoal.Hold, 40, 40);
        Goal(sim, helper, ArmyGoal.Hold, 80, 40);
        sim.Run(3 * Tps);
        for (int k = 0; k < 8; k++) sim.SpawnUnit(1, "spearman", 40 + k % 4 * 2, 56 + k / 4 * 2);
        RunUntil(sim, () => helper.Joint == JointStep.Helping, 30 * Tps, "help is sent");
        Assert.Equal(weak.Id, helper.HelpFor);
        int i = sim.Units.IndexOf(helper.Members.First());
        RunUntil(sim, () => sim.Units.X[i].FloorToInt() < 64, 30 * Tps, "the helper marches over");
    }

    [Fact]
    public void AnArmyAloneIsNotSentHelp()
    {
        var sim = World();
        var weak = Form(sim, 3, 40, 40);
        var other = Form(sim, 8, 80, 40);
        Goal(sim, weak, ArmyGoal.Hold, 40, 40);
        Goal(sim, other, ArmyGoal.Hold, 80, 40);
        sim.Run(3 * Tps);
        for (int k = 0; k < 8; k++) sim.SpawnUnit(1, "spearman", 40 + k % 4 * 2, 56 + k / 4 * 2);
        for (int t = 0; t < 20 * Tps; t++)
        {
            sim.Step();
            Assert.Equal(JointStep.None, other.Joint);
        }
    }

    [Fact]
    public void ArmiesSideBySideCountEachOtherWhenTheyReadTheBattle()
    {
        bool Fled(bool joined)
        {
            var sim = World();
            var a = Form(sim, 4, 60, 60);
            var b = Form(sim, 4, 60, 66);
            if (joined) Host(sim, a, b);
            Goal(sim, a, ArmyGoal.Hold, 60, 60);
            Goal(sim, b, ArmyGoal.Hold, 60, 66);
            sim.Run(3 * Tps);
            // Ten foes: twice as strong as one army, not as both.
            for (int k = 0; k < 10; k++) sim.SpawnUnit(1, "spearman", 56 + k % 5 * 2, 80 + k / 5 * 2);
            for (int t = 0; t < 10 * Tps; t++)
            {
                sim.Step();
                if (a.Regroups + b.Regroups > 0) return true;
            }
            return false;
        }
        Assert.True(Fled(false));
        Assert.False(Fled(true));
    }

    [Fact]
    public void HostCommandsGoThroughTheLogAndReplayTheSame()
    {
        var log = new CommandLog { Seed = 1, SizeX = 128, SizeY = 16, SizeZ = 128 };
        log.Add(1, new ArmyHostCommand(0, new[] { 1, 2, 3 }));
        log.Add(2, new ArmyHostCommand(0, new[] { 2 }));
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(log.Commands.Select(c => c.Command), back.Commands.Select(c => c.Command));

        ulong Play()
        {
            var sim = World();
            sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 96, 96);
            var a = Form(sim, 4, 60, 100);
            var b = Form(sim, 4, 100, 60);
            Host(sim, a, b);
            Goal(sim, b, ArmyGoal.AttackTown, 100, 100);
            sim.SpawnUnit(1, "spearman", 90, 90);
            sim.Run(60 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
