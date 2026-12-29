using System;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// A governor's raid response (issue #51): it rings the watch bell when the workers can turn a raid its soldiers would
/// lose (and not when they cannot), and the soldiers it called to help go back to where they stood afterwards.
/// </summary>
public class GovernorRaidTests
{
    private const int Tps = Simulation.TicksPerSecond;

    /// <summary>Player 0's (the Settlers') town hall at (20, 20), its middle at (23, 23), with a Growth governor; with Watch bell if <paramref name="bell"/>.</summary>
    private static (Simulation Sim, Building Hall) Town(bool bell = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, 3));
        var hall = sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 20, 20) ?? throw new InvalidOperationException();
        hall.Stock[(int)Good.Food] = 300;
        if (bell) sim.Economy.Grant(0, sim.Content.Tech("settler_bell"));
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        return (sim, hall);
    }

    private static int[] Spawn(Simulation sim, int owner, string def, int n, int x, int z) =>
        Enumerable.Range(0, n).Select(k => sim.SpawnUnit(owner, def, x + k % 4, z + k / 4)).ToArray();

    private static int I(Simulation sim, int id) => sim.Units.IndexOf(id);

    /// <summary>Six workers by the hall, one spearman, and <paramref name="raiders"/> enemy spearmen holding their ground in the town.</summary>
    private static (int[] Workers, int[] Raiders) Raid(Simulation sim, int raiders)
    {
        var workers = Spawn(sim, 0, "worker", 6, 18, 30);
        sim.SpawnUnit(0, "spearman", 24, 30);
        sim.Run(3 * Tps);
        var foes = Spawn(sim, 1, "spearman", raiders, 23, 36);
        foreach (int r in foes) sim.Units.Stance[I(sim, r)] = UnitStance.Hold;
        return (workers, foes);
    }

    [Fact]
    public void TheGovernorRingsTheBellWhenTheWorkersCanTurnARaidItsSoldiersWouldLose()
    {
        var (sim, hall) = Town();
        var (workers, _) = Raid(sim, 2); // two spearmen against one: lost alone, won with six workers striking twice as hard
        sim.Run(3 * Tps);
        Assert.True(hall.BellWait > 0);
        Assert.All(workers, w => Assert.True(sim.Combat.CalledToArms(I(sim, w))));
    }

    [Fact]
    public void AgainstARaidTheWorkersCannotTurnTheBellStaysSilent()
    {
        var (sim, hall) = Town();
        var (workers, _) = Raid(sim, 5); // five spearmen outweigh the spearman and the six workers, bell or not
        sim.Run(3 * Tps);
        Assert.Equal(0, hall.BellWait);
        Assert.DoesNotContain(workers, w => sim.Combat.CalledToArms(I(sim, w)));
    }

    [Fact]
    public void WithoutWatchBellOrWithTownDefenceOffNoBellRings()
    {
        var (sim, hall) = Town(bell: false);
        Raid(sim, 2);
        sim.Run(3 * Tps);
        Assert.Equal(0, hall.BellWait);

        var (off, offHall) = Town();
        off.Schedule(0, new TownDefenceCommand(0, offHall.Id, false));
        Raid(off, 2);
        off.Run(3 * Tps);
        Assert.Equal(0, offHall.BellWait);
    }

    [Fact]
    public void SoldiersCalledToHelpGoBackWhereTheyStoodOnceTheAlarmIsOver()
    {
        var (sim, hall) = Town(bell: false);
        sim.SpawnUnit(0, "spearman", 24, 30);
        // Spare soldiers 40 columns east, out of the town; one the player will send elsewhere.
        var helpers = Spawn(sim, 0, "spearman", 4, 63, 23);
        var posts = helpers.Select(h => (X: sim.Units.X[I(sim, h)].FloorToInt(), Z: sim.Units.Z[I(sim, h)].FloorToInt())).ToArray();
        sim.Run(3 * Tps);

        var raiders = Spawn(sim, 1, "spearman", 5, 23, 53);
        foreach (int r in raiders) sim.Units.Stance[I(sim, r)] = UnitStance.Hold;
        sim.Run(3 * Tps);
        Assert.All(helpers, h => Assert.Equal(CombatOrder.AttackMove, sim.Units.Combat[I(sim, h)]));
        Assert.All(helpers, h => Assert.True(sim.Automation.CalledToHelp(h, hall.Id)));

        // The player takes one of them for something else.
        sim.Schedule(sim.Tick, new MoveCommand(0, new[] { helpers[3] }, 80, 80));
        sim.Run(3 * Tps); // the governor looks every 2 seconds
        Assert.False(sim.Automation.CalledToHelp(helpers[3], hall.Id));

        // The raiders gone, the alarm runs out and the rest go back to their posts.
        foreach (int r in raiders) sim.Units.Hp[I(sim, r)] = 0;
        sim.Run(AutomationSystem.AlarmTicks + 40 * Tps);
        Assert.True(hall.AlarmUntil <= sim.Tick);
        for (int k = 0; k < 3; k++)
        {
            int i = I(sim, helpers[k]);
            Assert.InRange(sim.Units.X[i].FloorToInt(), posts[k].X - 3, posts[k].X + 3);
            Assert.InRange(sim.Units.Z[i].FloorToInt(), posts[k].Z - 3, posts[k].Z + 3);
            Assert.False(sim.Automation.CalledToHelp(helpers[k], hall.Id));
        }
        int taken = I(sim, helpers[3]);
        Assert.InRange(sim.Units.X[taken].FloorToInt(), 77, 83);
        Assert.InRange(sim.Units.Z[taken].FloorToInt(), 77, 83);
    }
}
