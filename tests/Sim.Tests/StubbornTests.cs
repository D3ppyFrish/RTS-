using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Dwarves' Shoulder to shoulder (see "The Dwarves" in docs/rules.md): once researched, a unit of theirs with at
/// least 2 others of theirs within 3 columns does not break, however low its morale (<see cref="TechEffectType.Stubborn"/>,
/// <c>CombatSystem.Stubborn.cs</c>).
/// </summary>
public class StubbornTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Dwarves = 0;

    private static Simulation Flat(bool learn)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.SetFaction(Dwarves, "dwarves");
        sim.Economy.PlaceFinished(Dwarves, sim.Content.Building("town_hall"), 4, 4);
        if (learn) sim.Economy.Grant(Dwarves, sim.Content.Tech("dwarf_stubborn"));
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    /// <summary>Spawns ironshields at the given columns (z = 60), lets them settle a tick, then shakes them all to breaking.</summary>
    private static int[] Shaken(Simulation sim, params int[] xs)
    {
        var ids = xs.Select(x => sim.SpawnUnit(Dwarves, "ironshield", x, 60, Stand)).ToArray();
        sim.Step();
        foreach (int id in ids) sim.Units.Morale[Index(sim, id)] = 10;
        return ids;
    }

    private static bool Routing(Simulation sim, int id) => sim.Units.Rout[Index(sim, id)] > 0;

    [Fact]
    public void ShoulderToShoulderIsADwarvesTech()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, Ground)).Content;
        var tech = db.Tech("dwarf_stubborn");
        Assert.Equal("Shoulder to shoulder", tech.Name);
        Assert.Equal("dwarves", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "dwarf_grudges");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Stubborn, e.Type);
        Assert.Equal(3, e.Radius);
        Assert.Equal(2, e.Amount);
    }

    [Fact]
    public void ThreeDwarvesSideBySideDoNotBreak()
    {
        var sim = Flat(learn: true);
        var line = Shaken(sim, 60, 61, 62);
        sim.Run(2 * Tps);
        foreach (int id in line)
        {
            Assert.False(Routing(sim, id), "held firm by its kin");
            Assert.True(sim.Units.Morale[Index(sim, id)] <= CombatSystem.BreakMorale, "still shaken");
            Assert.True(sim.Combat.HoldsFirm(Index(sim, id)));
        }
    }

    [Fact]
    public void WithoutTheTechTheSameLineBreaks()
    {
        var sim = Flat(learn: false);
        var line = Shaken(sim, 60, 61, 62);
        sim.Run(2);
        Assert.All(line, id => Assert.True(Routing(sim, id)));
    }

    [Fact]
    public void TooFewKinOrKinTooFarOffAndTheyBreak()
    {
        // Two side by side: each has only one of its kin by it.
        var pair = Flat(learn: true);
        var two = Shaken(pair, 60, 61);
        pair.Run(2);
        Assert.All(two, id => Assert.True(Routing(pair, id)));

        // Three, but the third 6 columns off the second: the first two still have only one each in reach.
        var apart = Flat(learn: true);
        var three = Shaken(apart, 60, 62, 68);
        apart.Run(2);
        Assert.All(three, id => Assert.True(Routing(apart, id)));
    }

    [Fact]
    public void KinThatRunsNoLongerSteadiesTheRest()
    {
        var sim = Flat(learn: true);
        var line = Shaken(sim, 60, 61, 62);
        sim.Run(Tps);
        Assert.All(line, id => Assert.False(Routing(sim, id)));

        // One of the three breaks (as from a sting or a fright): the two left with one kin each go with it.
        sim.Units.Rout[Index(sim, line[2])] = 10 * Tps;
        sim.Run(2);
        Assert.True(Routing(sim, line[0]));
        Assert.True(Routing(sim, line[1]));
    }
}
