using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Deepfolk's Terror from below (see "Terror from below" in docs/rules.md): once researched, each unit of theirs that
/// bursts up out of the ground costs every enemy within 4 columns 6 morale, at most 60 from each in one tick
/// (<see cref="TechEffectType.Terror"/>, <c>CombatSystem.Terror.cs</c>).
/// </summary>
public class TerrorTests
{
    private const int Ground = 10; // grass at 10, units on the surface stand at 11
    private const int Tunnel = 4;  // a tunnel's floor: units in it stand at 4, under rock from 6 to 10
    private const int Hive = 0;
    private const int Foes = 1;

    [Fact]
    public void TerrorFromBelowIsADeepfolkTechAfterPheromoneTrails()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, 3)).Content;
        var tech = db.Tech("deep_terror");
        Assert.Equal("Terror from below", tech.Name);
        Assert.Equal("deepfolk", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "deep_trails");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Terror, e.Type);
        Assert.Equal(4, e.Radius);
        Assert.Equal(6, e.Amount);
        Assert.Equal(60, e.Most);
    }

    /// <summary>
    /// A wide tunnel under the rock with <paramref name="bugs"/> skitterlings of the hive's in it round (15, 30), marked as
    /// underground. Then the rock over it is dug away into an open pit, an enemy worker (too tough to die in the test) put
    /// in the pit at (15, 30) among them, another at (24, 30) further off, and one of the hive's own at (15, 33), and the
    /// hive's units look once more: they have burst out. Returns the ids of the near enemy, the far one and the hive's own.
    /// </summary>
    private static (Simulation Sim, int Near, int Far, int Kin) Burst(int bugs, bool learn = true, string near = "worker")
    {
        var w = TestWorlds.Flat(64, 24, 64, Ground);
        var sim = TestWorlds.Sim(w);
        sim.Fog = false;
        sim.SetFaction(Hive, "deepfolk");
        if (learn) sim.Economy.Grant(Hive, sim.Content.Tech("deep_terror"));
        TestWorlds.Box(w, 8, Tunnel, 26, 28, Tunnel + 1, 34, BlockType.Air);
        var spots = new List<(int X, int Z)>();
        for (int z = 28; z <= 32; z++)
        for (int x = 13; x <= 17; x++)
            if (x != 15 || z != 30) spots.Add((x, z));
        var ids = new List<int>();
        for (int k = 0; k < bugs; k++) ids.Add(sim.SpawnUnit(Hive, "skitterling", spots[k].X, spots[k].Z, Tunnel));
        sim.Schedule(0, new StanceCommand(Hive, ids.ToArray(), UnitStance.Hold));
        sim.Run(CombatSystem.BurstLook * 2);
        foreach (int id in ids) Assert.True(sim.Units.Burrowed[sim.Units.IndexOf(id)]);

        TestWorlds.Box(w, 8, Tunnel, 26, 28, Ground, 34, BlockType.Air);
        int nearId = sim.SpawnUnit(Foes, near, 15, 30, Tunnel);
        int far = sim.SpawnUnit(Foes, "worker", 24, 30, Tunnel);
        int kin = sim.SpawnUnit(Hive, "burrower", 15, 33, Tunnel);
        sim.Schedule(sim.Tick, new StanceCommand(Foes, new[] { nearId, far }, UnitStance.Hold));
        foreach (int id in new[] { nearId, far, kin })
        {
            int i = sim.Units.IndexOf(id);
            sim.Units.Hp[i] = 100000;
            sim.Units.Morale[i] = CombatSystem.MaxMorale;
        }
        sim.Run(CombatSystem.BurstLook); // they look, and come up
        foreach (int id in ids) Assert.True(sim.Combat.Bursting(sim.Units.IndexOf(id)), "a skitterling did not burst out");
        return (sim, nearId, far, kin);
    }

    private static int Morale(Simulation sim, int id) => sim.Units.Morale[sim.Units.IndexOf(id)];

    [Fact]
    public void EachUnitBurstingOutCostsTheEnemiesRoundItMorale()
    {
        var (sim, near, far, kin) = Burst(3);
        Assert.InRange(Morale(sim, near), CombatSystem.MaxMorale - 3 * 6, CombatSystem.MaxMorale - 3 * 6 + 1);
        Assert.Equal(CombatSystem.MaxMorale, Morale(sim, far)); // 9 columns off
        Assert.Equal(CombatSystem.MaxMorale, Morale(sim, kin)); // the hive's own are spared
        Assert.Equal(3, sim.Combat.TerrorBursts);
        Assert.Equal(1, sim.Combat.Terrified);
    }

    [Fact]
    public void AWholeWaveTakesNoMoreThanTheMostAndBreaksNobodyAlone()
    {
        var (sim, near, _, _) = Burst(16);
        Assert.InRange(Morale(sim, near), CombatSystem.MaxMorale - 60, CombatSystem.MaxMorale - 60 + 1);
        Assert.Equal(0, sim.Units.Rout[sim.Units.IndexOf(near)]);
    }

    [Fact]
    public void WithoutTheTechComingUpFrightensNoOne()
    {
        var (sim, near, _, _) = Burst(8, learn: false);
        Assert.Equal(CombatSystem.MaxMorale, Morale(sim, near));
        Assert.Equal(0, sim.Combat.TerrorBursts);
    }

    [Fact]
    public void HeroesAndMonstersAreNotFrightened()
    {
        foreach (string unit in new[] { "wolf", "marshal" })
        {
            var (sim, near, _, _) = Burst(8, near: unit);
            Assert.Equal(CombatSystem.MaxMorale, Morale(sim, near));
        }
    }
}
