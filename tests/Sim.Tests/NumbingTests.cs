using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Reptilians' Numbing venom (see "Numbing venom" in docs/rules.md): once researched, an enemy their units poison
/// (the blowpipers' venomed darts) walks at 70% of its pace for as long as the poison lasts
/// (<see cref="TechEffectType.Numbing"/>, <c>CombatSystem.Webs.cs</c>).
/// </summary>
public class NumbingTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Brood = 0;
    private const int Foes = 1;

    private static Simulation Flat(bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 64, Ground));
        sim.Fog = false;
        sim.SetFaction(Brood, "reptilians");
        if (learn) sim.Economy.Grant(Brood, sim.Content.Tech("reptile_numbing"));
        return sim;
    }

    [Fact]
    public void NumbingVenomIsAReptilianTechAfterLurkersStrikeAndArchery()
    {
        var tech = ContentDb.Default.Tech("reptile_numbing");
        Assert.Equal("Numbing venom", tech.Name);
        Assert.Equal("reptilians", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "reptile_lurkers");
        Assert.Contains(tech.Requires, t => t.Id == "archery");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Numbing, e.Type);
        Assert.Equal(70, e.Percent);
    }

    /// <summary>A blowpiper of the brood shoots an enemy spearman holding its ground until it is poisoned.</summary>
    private static (Simulation Sim, int Spear) Shot(bool learn)
    {
        var sim = Flat(learn);
        int piper = sim.SpawnUnit(Brood, "blowpiper", 30, 30, Stand);
        int spear = sim.SpawnUnit(Foes, "spearman", 36, 30, Stand);
        sim.Schedule(0, new StanceCommand(Foes, new[] { spear }, UnitStance.Hold));
        sim.Step();
        sim.Units.Morale[sim.Units.IndexOf(spear)] = 1000;
        sim.Schedule(sim.Tick, new AttackCommand(Brood, new[] { piper }, spear));
        for (int t = 0; t < 10 * Tps && !sim.Combat.IsPoisoned(sim.Units.IndexOf(spear)); t++) sim.Step();
        Assert.True(sim.Combat.IsPoisoned(sim.Units.IndexOf(spear)), "the dart did not poison the spearman");
        return (sim, spear);
    }

    [Fact]
    public void ADartNumbsTheStruckOnlyOnceResearched()
    {
        var (plain, plainSpear) = Shot(learn: false);
        Assert.False(plain.Combat.IsNumbed(plain.Units.IndexOf(plainSpear)));
        Assert.Equal(0, plain.Combat.Numbings);

        var (sim, spear) = Shot(learn: true);
        int s = sim.Units.IndexOf(spear);
        Assert.True(sim.Combat.IsNumbed(s));
        Assert.Equal(70, sim.Units.NumbPace[s]);
        Assert.True(sim.Combat.Numbings >= 1);
    }

    /// <summary>How far an enemy worker walks in two seconds, numbed or not.</summary>
    private static Fix64 Walk(bool numbed)
    {
        var sim = Flat();
        int id = sim.SpawnUnit(Foes, "worker", 20, 30, Stand);
        sim.Step();
        int i = sim.Units.IndexOf(id);
        var x0 = sim.Units.X[i];
        if (numbed)
        {
            sim.Units.Poisoned[i] = 10 * Tps;
            sim.Units.NumbPace[i] = 70;
        }
        sim.Schedule(sim.Tick, new MoveCommand(Foes, new[] { id }, 100, 30, Stand));
        sim.Run(2 * Tps);
        return sim.Units.X[sim.Units.IndexOf(id)] - x0;
    }

    [Fact]
    public void ANumbedUnitWalksSlower()
    {
        var free = Walk(numbed: false);
        var slow = Walk(numbed: true);
        Assert.True(slow > Fix64.Zero);
        Assert.True(slow * 10 < free * 8, $"numbed {slow}, free {free}");
        Assert.True(slow * 10 > free * 6, $"numbed {slow}, free {free}");
    }

    [Fact]
    public void TheNumbnessEndsWithThePoison()
    {
        var (sim, spear) = Shot(learn: true);
        // Nothing more shoots it: the blowpiper is taken away, and the poison runs out.
        for (int i = sim.Units.Count - 1; i >= 0; i--)
            if (sim.Units.Owner[i] == Brood) sim.Units.Remove(sim.Units.Id[i]);
        for (int t = 0; t < 10 * Tps && sim.Combat.IsPoisoned(sim.Units.IndexOf(spear)); t++) sim.Step();
        int s = sim.Units.IndexOf(spear);
        Assert.False(sim.Combat.IsPoisoned(s));
        Assert.False(sim.Combat.IsNumbed(s));
        Assert.Equal(0, sim.Units.NumbPace[s]);
    }

    [Fact]
    public void TheNumbingPaceIsChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"numbing\", \"pace\": 70", "\"type\": \"numbing\", \"pace\": 100");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'reptile_numbing', effect 1:", e.Message);
    }
}
