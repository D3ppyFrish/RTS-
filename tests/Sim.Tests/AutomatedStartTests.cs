using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Issue #325: a match starts with your workers automatic and a Growth governor in your first town hall, both of which turn off.</summary>
public class AutomatedStartTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation UsualStart() => CommandLog.UsualStart(3, 256, 64, 256).CreateSimulation();

    private static int[] Workers(Simulation sim, int player)
    {
        var u = sim.Units;
        return Enumerable.Range(0, u.Count)
            .Where(i => u.Owner[i] == player && sim.Content.Units[u.Def[i]].Role == UnitRole.Worker).ToArray();
    }

    private static void Start(Simulation sim, int player)
    {
        foreach (var order in AutomationSystem.AutomatedStart(sim, player)) sim.Schedule(sim.Tick, order);
        sim.Step();
    }

    [Fact]
    public void Your_workers_are_automatic_and_your_first_hall_has_a_growth_governor()
    {
        var sim = UsualStart();
        var hall = sim.Economy.TownHall(0);
        Assert.NotNull(hall);
        Assert.NotEmpty(Workers(sim, 0));

        Start(sim, 0);

        Assert.True(sim.Economy.Player(0).AutoWorkers);
        Assert.All(Workers(sim, 0), i => Assert.True(sim.Units.Auto[i]));
        Assert.Equal(GovernorFocus.Growth, hall!.Governor);
        // Only your side: the rival's workers and hall are left alone.
        Assert.False(sim.Economy.Player(1).AutoWorkers);
        Assert.All(Workers(sim, 1), i => Assert.False(sim.Units.Auto[i]));
        Assert.Equal(GovernorFocus.None, sim.Economy.TownHall(1)!.Governor);
    }

    [Fact]
    public void Workers_trained_later_are_automatic_too()
    {
        var sim = UsualStart();
        Start(sim, 0);
        int before = Workers(sim, 0).Length;
        // The Growth governor trains more workers; every one of them comes out automatic.
        for (int t = 0; t < 180 * Tps && Workers(sim, 0).Length <= before; t++) sim.Step();
        Assert.True(Workers(sim, 0).Length > before, "the governor trained no worker in 3 minutes");
        Assert.All(Workers(sim, 0), i => Assert.True(sim.Units.Auto[i]));
    }

    [Fact]
    public void Both_turn_off_as_always()
    {
        var sim = UsualStart();
        Start(sim, 0);
        var hall = sim.Economy.TownHall(0)!;

        sim.Schedule(sim.Tick, new AutomateAllCommand(0, false));
        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.None));
        sim.Step();

        Assert.False(sim.Economy.Player(0).AutoWorkers);
        Assert.All(Workers(sim, 0), i => Assert.False(sim.Units.Auto[i]));
        Assert.Equal(GovernorFocus.None, hall.Governor);
    }

    [Fact]
    public void Only_the_first_finished_hall_and_nothing_for_a_player_without_one()
    {
        var sim = UsualStart();
        var orders = AutomationSystem.AutomatedStart(sim, 0);
        var govern = Assert.Single(orders.OfType<GovernCommand>());
        Assert.Equal(sim.Economy.TownHall(0)!.Id, govern.Building);
        Assert.Equal(GovernorFocus.Growth, govern.Focus);

        // A player with no town hall gets automatic workers only.
        var none = AutomationSystem.AutomatedStart(sim, 5);
        Assert.Empty(none.OfType<GovernCommand>());
        Assert.Single(none.OfType<AutomateAllCommand>());
    }
}
