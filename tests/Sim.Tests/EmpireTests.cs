using System;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Issue #328: the empire panel's towns, and a governor for each new town hall.</summary>
public class EmpireTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(int size = 128) => TestWorlds.Sim(TestWorlds.Flat(size, 16, size));

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    /// <summary>Puts up a second town hall at (90, 90) with workers and a stocked storehouse beside it, and runs until it is finished.</summary>
    private static Building BuildSecondHall(Simulation sim)
    {
        var store = Place(sim, 0, "storehouse", 100, 90);
        store.Stock[(int)Good.Wood] = 500;
        store.Stock[(int)Good.Stone] = 500;
        var ids = Enumerable.Range(0, 6).Select(k => sim.SpawnUnit(0, "worker", 86 + k, 86)).ToArray();
        sim.Schedule(sim.Tick, new BuildCommand(0, ids, "town_hall", 90, 90));
        sim.Step();
        var hall = sim.Buildings.All.Single(b => b.Owner == 0 && b.Def.Kind == BuildingKind.TownHall && b.X == 90);
        for (int t = 0; t < 10 * 60 * Tps && !hall.Active; t++) sim.Step();
        Assert.True(hall.Active, "the second town hall was not finished in 10 minutes");
        return hall;
    }

    [Fact]
    public void A_new_town_hall_gets_a_governor_when_you_govern_another_town()
    {
        var sim = Flat();
        var first = Place(sim, 0, "town_hall", 10, 10);
        sim.Schedule(0, new GovernCommand(0, first.Id, GovernorFocus.Army, GovernorMode.Zones));
        sim.Step();

        var hall = BuildSecondHall(sim);

        Assert.Equal(AutomationSystem.NewTownFocus, hall.Governor);
        Assert.Equal(GovernorMode.On, hall.GovernorMode);
        // The first town keeps its own governor as it was.
        Assert.Equal(GovernorFocus.Army, first.Governor);
        Assert.Equal(GovernorMode.Zones, first.GovernorMode);
    }

    [Fact]
    public void A_player_who_runs_their_towns_themselves_gets_no_governor()
    {
        var sim = Flat();
        Place(sim, 0, "town_hall", 10, 10);
        var hall = BuildSecondHall(sim);
        Assert.Equal(GovernorFocus.None, hall.Governor);
        Assert.Equal(GovernorMode.Off, hall.GovernorMode);
    }

    [Fact]
    public void A_hall_put_down_at_setup_gets_none()
    {
        var sim = Flat();
        var first = Place(sim, 0, "town_hall", 10, 10);
        sim.Schedule(0, new GovernCommand(0, first.Id, GovernorFocus.Growth));
        sim.Step();
        var second = Place(sim, 0, "town_hall", 90, 90);
        sim.Step();
        Assert.Equal(GovernorFocus.None, second.Governor);
    }

    [Fact]
    public void Each_town_lists_its_governor_people_housing_food_and_work()
    {
        var sim = Flat();
        var a = Place(sim, 0, "town_hall", 10, 10);
        var b = Place(sim, 0, "town_hall", 90, 90);
        Place(sim, 0, "house", 22, 10);
        Place(sim, 1, "house", 10, 25); // a rival's house counts for no town of yours
        a.Stock[(int)Good.Food] = 70;
        a.Stock[(int)Good.Wood] = 500;
        b.Stock[(int)Good.Food] = 5;
        var near = Enumerable.Range(0, 3).Select(k => sim.SpawnUnit(0, "worker", 20 + k, 20)).ToArray();
        sim.SpawnUnit(0, "worker", 85, 85);
        sim.SpawnUnit(0, "worker", 5, 120); // out of reach of both halls
        sim.Schedule(0, new GovernCommand(0, b.Id, GovernorFocus.Defence));
        sim.Schedule(0, new BuildCommand(0, near, "house", 28, 20));
        sim.Schedule(0, new TrainCommand(0, a.Id, "worker"));
        sim.Step();

        var towns = sim.Automation.Towns(0);
        Assert.Equal(2, towns.Count);
        var ta = towns[0];
        var tb = towns[1];
        Assert.Same(a, ta.Hall);
        Assert.Same(b, tb.Hall);
        Assert.Equal(GovernorFocus.None, ta.Focus);
        Assert.Equal(GovernorFocus.Defence, tb.Focus);
        Assert.Equal(GovernorMode.On, tb.Mode);
        Assert.Equal(3, ta.People);
        Assert.Equal(1, tb.People);
        Assert.Equal(a.Def.Housing + sim.Content.Building("house").Housing, ta.Housing);
        Assert.Equal(b.Def.Housing, tb.Housing);
        int fed = sim.Content.Unit("worker").Cost.Where(c => c.Good == Good.Food).Sum(c => c.Amount); // the worker in training was paid for
        Assert.Equal(70 - fed, ta.Food);
        Assert.Equal(5, tb.Food);
        Assert.Equal("house", Assert.Single(ta.Sites).Id);
        Assert.Empty(tb.Sites);
        Assert.Equal("worker", Assert.Single(ta.Training).Id);
        Assert.Empty(tb.Training);
        Assert.Empty(sim.Automation.Towns(2));
    }
}
