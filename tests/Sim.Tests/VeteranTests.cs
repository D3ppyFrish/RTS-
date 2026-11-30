using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Settlers' Veterans' school (see "Veterans' school" in docs/rules.md): once researched, every unit they train
/// whose type can evolve comes out with 75 experience, halfway to its first form (<see cref="TechEffectType.Veterans"/>,
/// <see cref="EvolutionSystem.TrainedXp"/>).
/// </summary>
public class VeteranTests
{
    private const int Ground = 10;

    private static Simulation Flat(bool learn = true, string faction = "settlers")
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 24, 64, Ground));
        sim.Fog = false;
        sim.SetFaction(0, faction);
        if (learn) sim.Economy.Grant(0, sim.Content.Tech("settler_veterans"));
        return sim;
    }

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    /// <summary>Trains one unit of the type at the building and returns its index once it has stepped out.</summary>
    private static int Train(Simulation sim, Building at, string unit)
    {
        var hall = sim.Economy.TownHall(0)!;
        foreach (var g in Enum.GetValues<Good>()) hall.Stock[(int)g] = 500;
        int def = sim.Content.Unit(unit).Index;
        sim.Schedule(sim.Tick, new TrainCommand(0, at.Id, unit));
        sim.Run(sim.Content.Unit(unit).TrainTicks + 4);
        var trained = Enumerable.Range(0, sim.Units.Count).Where(i => sim.Units.Def[i] == def && sim.Units.Owner[i] == 0).ToList();
        return Assert.Single(trained);
    }

    [Fact]
    public void VeteransSchoolIsASettlersTechAfterCraftGuilds()
    {
        var db = Flat(learn: false).Content;
        var tech = db.Tech("settler_veterans");
        Assert.Equal("Veterans' school", tech.Name);
        Assert.Equal("settlers", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "settler_guilds");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Veterans, e.Type);
        Assert.Equal(75, e.Amount);
    }

    [Fact]
    public void ATrainedSpearmanComesOutHalfwayToItsFirstForm()
    {
        var sim = Flat();
        Place(sim, 0, "town_hall", 10, 10);
        var barracks = Place(sim, 0, "barracks", 34, 10);
        int i = Train(sim, barracks, "spearman");
        Assert.Equal(75, sim.Units.Xp[i]);
        Assert.Equal(0, sim.Evolution.Level(i));
        // Half the first level's experience: half the fighting to become a knight.
        Assert.Equal(sim.Evolution.Rules(0)!.Levels[0], 2 * sim.Units.Xp[i]);
    }

    [Fact]
    public void ATrainedWorkerStartsWithExperienceToo()
    {
        var sim = Flat();
        var hall = Place(sim, 0, "town_hall", 10, 10);
        int i = Train(sim, hall, "worker");
        Assert.Equal(75, sim.Units.Xp[i]);
    }

    [Fact]
    public void WithoutTheTechTrainedUnitsStartWithNone()
    {
        var sim = Flat(learn: false);
        var hall = Place(sim, 0, "town_hall", 10, 10);
        int i = Train(sim, hall, "worker");
        Assert.Equal(0, sim.Units.Xp[i]);
    }

    [Fact]
    public void UnitsAlreadyAliveLearnNothingNew()
    {
        var sim = Flat(learn: false);
        int id = sim.SpawnUnit(0, "spearman", 40, 40, Ground + 1);
        sim.Step();
        sim.Economy.Grant(0, sim.Content.Tech("settler_veterans"));
        sim.Step();
        Assert.Equal(0, sim.Units.Xp[sim.Units.IndexOf(id)]);
    }

    [Fact]
    public void MachinesAndFactionsThatDoNotEvolveGetNothing()
    {
        var sim = Flat();
        Assert.Equal(75, sim.Evolution.TrainedXp(0, sim.Content.Unit("spearman")));
        Assert.Equal(0, sim.Evolution.TrainedXp(0, sim.Content.Unit("catapult"))); // no forms to grow into
        // The Orcs earn no experience, so the tech (were they ever to have it) gives them none.
        var orcs = Flat(faction: "orcs");
        Assert.Null(orcs.Evolution.Rules(0));
        Assert.Equal(0, orcs.Evolution.TrainedXp(0, orcs.Content.Unit("spearman")));
    }
}
