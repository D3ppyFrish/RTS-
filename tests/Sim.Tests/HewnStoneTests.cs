using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Dwarves' Deep-hewn stone (see "Deep-hewn stone" in docs/rules.md): once researched, every hit on a building of
/// theirs deals a quarter less, at least 1 (<see cref="TechEffectType.HewnStone"/>, <c>CombatSystem.HewnStone.cs</c>).
/// </summary>
public class HewnStoneTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Dwarves = 0;
    private const int Foes = 1;

    private static Simulation Flat(bool learn)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        sim.SetFaction(Dwarves, "dwarves");
        if (learn) sim.Economy.Grant(Dwarves, sim.Content.Tech("dwarf_hewn_stone"));
        return sim;
    }

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    private static int[] Band(Simulation sim, int owner, int count, int x, int z) =>
        Enumerable.Range(0, count).Select(k => sim.SpawnUnit(owner, "spearman", x + k, z, Stand)).ToArray();

    [Fact]
    public void DeepHewnStoneIsADwarvesTechAfterTheBookOfGrudgesAndMasonry()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("dwarf_hewn_stone");
        Assert.Equal("Deep-hewn stone", tech.Name);
        Assert.Equal("dwarves", tech.Faction?.Id);
        Assert.Contains(db.Tech("dwarf_grudges"), tech.Requires);
        Assert.Contains(db.Tech("masonry"), tech.Requires);
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.HewnStone, e.Type);
        Assert.Equal(25, e.Percent);
        Assert.Contains("dwarf_hewn_stone", AiPlayer.TechOrder);
        Assert.Contains("dwarf_hewn_stone", AiPlayer.HardTechOrder);

        var sim = Flat(learn: false);
        Assert.Equal(0, sim.Economy.HewnStonePercent(Dwarves));
        sim.Economy.Grant(Dwarves, sim.Content.Tech("dwarf_hewn_stone"));
        Assert.Equal(25, sim.Economy.HewnStonePercent(Dwarves));
        Assert.Equal(0, sim.Economy.HewnStonePercent(Foes)); // only the player who researched it
    }

    /// <summary>Four enemy spearmen hack at a dwarf barracks until it falls. Returns the ticks it took and the combat system.</summary>
    private static (long Ticks, CombatSystem Combat, Building Barracks) KnockDown(bool learn)
    {
        var sim = Flat(learn);
        var barracks = Place(sim, Dwarves, "barracks", 40, 40);
        var band = Band(sim, Foes, 4, 38, 50);
        sim.Schedule(0, new AttackBuildingCommand(Foes, band, barracks.Id));
        for (int t = 0; t < 600 * Tps; t++)
        {
            if (sim.Buildings.Get(barracks.Id) == null) return (sim.Tick, sim.Combat, barracks);
            sim.Step();
        }
        Assert.Fail("The barracks did not fall");
        return default;
    }

    [Fact]
    public void ADwarfBuildingStandsLongerUnderTheSameBlows()
    {
        var (plain, plainCombat, _) = KnockDown(learn: false);
        var (hewn, combat, barracks) = KnockDown(learn: true);
        Assert.Equal(0, plainCombat.StoneHits);
        Assert.True(combat.StoneHits > 0);
        Assert.True(combat.StoneTurned > 0);
        Assert.Equal(25, combat.HewnStoneOf(barracks));
        // A quarter less from every blow: about a third as long again to bring it down.
        Assert.True(hewn * 100 >= plain * 120, $"hewn stone fell after {hewn} ticks, plain after {plain}");
    }

    [Fact]
    public void TheDwarvesOwnBlowsOnEnemyBuildingsAreNotSoftened()
    {
        var sim = Flat(learn: true);
        var house = Place(sim, Foes, "house", 40, 40);
        var band = Band(sim, Dwarves, 4, 38, 50);
        Assert.Equal(0, sim.Combat.HewnStoneOf(house));
        sim.Schedule(0, new AttackBuildingCommand(Dwarves, band, house.Id));
        for (int t = 0; t < 120 * Tps && sim.Buildings.Get(house.Id) != null; t++) sim.Step();
        Assert.Null(sim.Buildings.Get(house.Id));
        Assert.Equal(0, sim.Combat.StoneHits);
    }
}
