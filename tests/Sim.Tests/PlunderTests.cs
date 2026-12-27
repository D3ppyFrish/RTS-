using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Orcs' Plunder (see "Plunder" in docs/rules.md): once researched, an enemy building that falls within 10 seconds of
/// their units' last blow on it gives them half of every good it cost, into their storage nearest it
/// (<see cref="TechEffectType.Plunder"/>, <c>CombatSystem.Plunder.cs</c>).
/// </summary>
public class PlunderTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Orcs = 0;
    private const int Foes = 1;

    private static Simulation Flat(bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        sim.SetFaction(Orcs, "orcs");
        if (learn) sim.Economy.Grant(Orcs, sim.Content.Tech("orc_plunder"));
        return sim;
    }

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    private static int[] Band(Simulation sim, int owner, int count, int x, int z) =>
        Enumerable.Range(0, count).Select(k => sim.SpawnUnit(owner, "spearman", x + k, z, Stand)).ToArray();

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
    public void PlunderIsAnOrcsTechAfterGrislyTrophies()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("orc_plunder");
        Assert.Equal("Plunder", tech.Name);
        Assert.Equal("orcs", tech.Faction?.Id);
        Assert.Contains(db.Tech("orc_trophies"), tech.Requires);
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Plunder, e.Type);
        Assert.Equal(50, e.Percent);
        Assert.Contains("orc_plunder", AiPlayer.TechOrder);
        Assert.Contains("orc_plunder", AiPlayer.HardTechOrder);

        var sim = Flat(learn: false);
        Assert.Equal(0, sim.Economy.PlunderPercent(Orcs));
        sim.Economy.Grant(Orcs, sim.Content.Tech("orc_plunder"));
        Assert.Equal(50, sim.Economy.PlunderPercent(Orcs));
        Assert.Equal(0, sim.Economy.PlunderPercent(Foes)); // only the player who researched it
    }

    /// <summary>
    /// Eight orc spearmen knock down an enemy barracks (80 wood, 20 stone). Returns what the orcs' storehouse holds after
    /// and the buildings counted as plundered.
    /// </summary>
    private static (int Wood, int Stone, long Plundered, long Goods) KnockDownBarracks(bool learn)
    {
        var sim = Flat(learn);
        var store = Place(sim, Orcs, "storehouse", 6, 6);
        var barracks = Place(sim, Foes, "barracks", 40, 40);
        var band = Band(sim, Orcs, 8, 38, 50);
        sim.Schedule(0, new AttackBuildingCommand(Orcs, band, barracks.Id));
        RunUntil(sim, () => sim.Buildings.Get(barracks.Id) == null, 240 * Tps, "the barracks to fall");
        return (store.Stock[(int)Good.Wood], store.Stock[(int)Good.Stone], sim.Combat.Plundered, sim.Combat.PlunderGoods);
    }

    [Fact]
    public void AnEnemyBuildingKnockedDownGivesTheOrcsHalfItsCost()
    {
        var (wood, stone, plundered, goods) = KnockDownBarracks(learn: true);
        Assert.Equal(40, wood);
        Assert.Equal(10, stone);
        Assert.Equal(1, plundered);
        Assert.Equal(50, goods);
    }

    [Fact]
    public void WithoutTheTechNothingIsCarriedOff()
    {
        var (wood, stone, plundered, _) = KnockDownBarracks(learn: false);
        Assert.Equal(0, wood);
        Assert.Equal(0, stone);
        Assert.Equal(0, plundered);
    }

    [Fact]
    public void WithNoStorageStandingThePlunderIsLost()
    {
        var sim = Flat();
        var house = Place(sim, Foes, "house", 40, 40);
        var band = Band(sim, Orcs, 6, 38, 50);
        sim.Schedule(0, new AttackBuildingCommand(Orcs, band, house.Id));
        RunUntil(sim, () => sim.Buildings.Get(house.Id) == null, 120 * Tps, "the house to fall");
        Assert.Equal(0, sim.Combat.Plundered);
    }

    [Fact]
    public void TheClaimLastsTenSecondsAfterTheLastBlow()
    {
        var sim = Flat();
        sim.Combat.Torching = false; // no torches: the blows alone are measured
        Place(sim, Orcs, "storehouse", 6, 6);
        var barracks = Place(sim, Foes, "barracks", 40, 40);
        var band = Band(sim, Orcs, 2, 38, 50);
        Assert.Equal(-1, sim.Combat.PlundererOf(barracks)); // not hit yet
        sim.Schedule(0, new AttackBuildingCommand(Orcs, band, barracks.Id));
        RunUntil(sim, () => barracks.LastHitBy == Orcs, 30 * Tps, "the first blow");
        Assert.Equal(Orcs, sim.Combat.PlundererOf(barracks));

        // Called off and walked away: the claim runs out 10 seconds after their last blow.
        sim.Schedule(sim.Tick, new MoveCommand(Orcs, band, 80, 80));
        sim.Run(2 * Tps);
        long last = barracks.LastHit;
        Assert.Equal(Orcs, sim.Combat.PlundererOf(barracks));
        RunUntil(sim, () => sim.Tick > last + CombatSystem.PlunderTicks, 20 * Tps, "the claim to run out");
        Assert.NotNull(sim.Buildings.Get(barracks.Id));
        Assert.Equal(-1, sim.Combat.PlundererOf(barracks));
    }

    [Fact]
    public void WallsAndTheirOwnBuildingsAreNoPlunder()
    {
        var sim = Flat();
        Place(sim, Orcs, "storehouse", 6, 6);
        var wall = Place(sim, Foes, "wooden_wall", 40, 40);
        var own = Place(sim, Orcs, "house", 60, 40);
        sim.Schedule(0, new AttackBuildingCommand(Orcs, Band(sim, Orcs, 2, 38, 44), wall.Id));
        RunUntil(sim, () => wall.LastHitBy == Orcs, 30 * Tps, "the first blow on the wall");
        Assert.Equal(-1, sim.Combat.PlundererOf(wall)); // a wall holds nothing worth taking
        Assert.Equal(-1, sim.Combat.PlundererOf(own)); // nobody plunders their own
    }
}
