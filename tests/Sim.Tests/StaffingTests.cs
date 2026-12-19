using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Staffing the empire's towns: workers shared out between governed towns, and each governed hall training for its own town.</summary>
public class StaffingTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    /// <summary>
    /// Player 0's town hall at (10, 10) with <paramref name="workers"/> automatic workers by it, and a second at (100, 100)
    /// with none; both governed (Growth) unless <paramref name="governSecond"/> is false. The workers only build, and there
    /// is nothing to build, so they stand idle; nothing is stocked, so nothing is trained.
    /// </summary>
    private static (Simulation Sim, Building Home, Building Far, int[] Workers) Empire(int workers = 12, bool governSecond = true,
        List<(long, Command)>? record = null, bool automation = true, List<(long Tick, Command Command)>? replay = null)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128));
        var home = Place(sim, 0, "town_hall", 10, 10);
        var far = Place(sim, 0, "town_hall", 100, 100);
        var ids = Enumerable.Range(0, workers).Select(k => sim.SpawnUnit(0, "worker", 20 + k % 6, 22 + k / 6)).ToArray();
        sim.Schedule(0, new DefaultPriorityCommand(0, WorkPriorities.Pack(WorkKind.Build)));
        sim.Schedule(0, new AutomateAllCommand(0, true));
        sim.Schedule(0, new GovernCommand(0, home.Id, GovernorFocus.Growth));
        if (governSecond) sim.Schedule(0, new GovernCommand(0, far.Id, GovernorFocus.Growth));
        sim.Automation.Enabled = automation;
        sim.Automation.Record = record;
        if (replay != null)
            foreach (var (tick, cmd) in replay) sim.Schedule(tick, cmd);
        return (sim, home, far, ids);
    }

    private static int In(Simulation sim, Building hall, int[] ids) => ids.Count(id =>
    {
        int i = sim.Units.IndexOf(id);
        return i >= 0 && hall.CentreDistance2(sim.Units.X[i].FloorToInt(), sim.Units.Z[i].FloorToInt()) <= 4L * AutomationSystem.GovernRadius * AutomationSystem.GovernRadius;
    });

    [Fact]
    public void Workers_are_shared_out_to_a_governed_town_with_none()
    {
        var (sim, home, far, ids) = Empire();
        // Home is short 18 of its 30, the new town all 30: they even out at 6 and 6.
        RunUntil(sim, () => In(sim, far, ids) == 6, 4 * 60 * Tps, "six workers to reach the new town");
        sim.Run(40 * Tps);
        Assert.Equal(6, In(sim, far, ids));
        Assert.Equal(6, In(sim, home, ids));
        foreach (int id in ids)
        {
            int i = sim.Units.IndexOf(id);
            Assert.True(sim.Units.Auto[i], "every worker is still automatic");
            Assert.False(sim.Units.Held[i], "no worker is left held by its walk");
            Assert.False(sim.Automation.OnWayToTown(id, out _));
        }
    }

    [Fact]
    public void A_town_without_a_governor_is_not_staffed()
    {
        var (sim, _, far, ids) = Empire(governSecond: false);
        sim.Run(60 * Tps);
        Assert.Equal(0, In(sim, far, ids));
        Assert.DoesNotContain(ids, id => sim.Automation.OnWayToTown(id, out _));
    }

    [Fact]
    public void Builders_and_held_workers_stay_where_they_are()
    {
        var (sim, home, far, ids) = Empire(workers: 4);
        // One the player holds, and three that build a third town hall (two minutes of work) in the home town.
        sim.Schedule(0, new MoveCommand(0, new[] { ids[0] }, 24, 30));
        home.Stock[(int)Good.Wood] = 500;
        home.Stock[(int)Good.Stone] = 500;
        sim.Schedule(1, new BuildCommand(0, ids.Skip(1).ToArray(), "town_hall", 32, 30));
        sim.Run(AutomationSystem.StaffTicks + Tps); // a look at the towns while they are at it
        Assert.All(ids.Skip(1), id => Assert.Equal(UnitJob.Build, sim.Units.Job[sim.Units.IndexOf(id)]));
        Assert.DoesNotContain(ids, id => sim.Automation.OnWayToTown(id, out _));
        Assert.Equal(0, In(sim, far, ids));
    }

    [Fact]
    public void An_order_of_the_players_ends_the_walk()
    {
        var (sim, _, far, ids) = Empire();
        RunUntil(sim, () => ids.Any(id => sim.Automation.OnWayToTown(id, out _)), 15 * Tps, "a worker to set off");
        int walker = ids.First(id => sim.Automation.OnWayToTown(id, out int h) && h == far.Id);
        sim.Schedule(sim.Tick, new StopCommand(0, new[] { walker }));
        sim.Step();
        Assert.False(sim.Automation.OnWayToTown(walker, out _));
        Assert.True(sim.Units.Held[sim.Units.IndexOf(walker)], "the player's stop holds it");
    }

    [Fact]
    public void Each_governed_hall_trains_for_its_own_town()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128));
        var home = Place(sim, 0, "town_hall", 10, 10);
        var far = Place(sim, 0, "town_hall", 100, 100);
        for (int k = 0; k < 4; k++) Place(sim, 0, "house", 20 + 5 * k, 30);
        home.Stock[(int)Good.Food] = 1000;
        home.Stock[(int)Good.Wood] = 1000;
        home.Stock[(int)Good.Stone] = 1000;
        // The home town already has the 15 workers an Army governor wants; the new one has none.
        var ids = Enumerable.Range(0, 15).Select(k => sim.SpawnUnit(0, "worker", 20 + k % 5, 22 + k / 5)).ToArray();
        sim.Schedule(0, new DefaultPriorityCommand(0, WorkPriorities.Pack(WorkKind.Build)));
        sim.Schedule(0, new GovernCommand(0, home.Id, GovernorFocus.Army));
        sim.Schedule(0, new GovernCommand(0, far.Id, GovernorFocus.Army));
        sim.Run(2 * AutomationSystem.GovernTicks + 1);

        Assert.DoesNotContain(home.Queue, q => sim.Content.Units[q].Role == UnitRole.Worker);
        Assert.Contains(far.Queue, q => sim.Content.Units[q].Role == UnitRole.Worker);
    }

    [Fact]
    public void With_one_governed_town_the_hall_trains_as_before()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128));
        var home = Place(sim, 0, "town_hall", 10, 10);
        var far = Place(sim, 0, "town_hall", 100, 100);
        for (int k = 0; k < 4; k++) Place(sim, 0, "house", 20 + 5 * k, 30);
        home.Stock[(int)Good.Food] = 1000;
        home.Stock[(int)Good.Wood] = 1000;
        // 15 workers, all far from the governed hall: the player has what an Army governor wants.
        for (int k = 0; k < 15; k++) sim.SpawnUnit(0, "worker", 95 + k % 5, 90 + k / 5);
        sim.Schedule(0, new GovernCommand(0, home.Id, GovernorFocus.Army));
        sim.Run(2 * AutomationSystem.GovernTicks + 1);
        Assert.DoesNotContain(home.Queue, q => sim.Content.Units[q].Role == UnitRole.Worker);
        Assert.Empty(far.Queue);
    }

    [Fact]
    public void Replaying_what_automation_gave_ends_the_same()
    {
        var given = new List<(long, Command)>();
        var (sim, _, far, ids) = Empire(record: given);
        RunUntil(sim, () => In(sim, far, ids) == 6, 4 * 60 * Tps, "six workers to reach the new town");
        sim.Run(15 * Tps);
        Assert.Contains(given, g => g.Item2 is MoveCommand);

        var (again, _, _, _) = Empire(automation: false, replay: given.ToList());
        again.Run((int)sim.Tick);
        Assert.Equal(sim.StateHash(), again.StateHash());
    }
}
