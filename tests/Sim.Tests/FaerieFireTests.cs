using System;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Fey's Faerie fire (see "Faerie fire" in docs/rules.md): once researched, a wisp's shot that lands on another
/// player's unit outlines it in witchfire for 10 seconds. It cannot hide, the Fey see it through the fog of war, and in
/// the dark it is in the light (<see cref="TechEffectType.FaerieFire"/>, <c>CombatSystem.FaerieFire.cs</c>).
/// </summary>
public class FaerieFireTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0, Fey = 1;
    private const int GlowTicks = 10 * Tps;

    private static Simulation Flat(bool tech, int size = 96)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = false;
        sim.SetFaction(Fey, "fey");
        if (tech) sim.Economy.Grant(Fey, sim.Content.Tech("fey_faerie_fire"));
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    /// <summary>A unit of the Fey's six blocks from a tough enemy, ordered to attack it; the enemy holds its ground.</summary>
    private static (int Shooter, int Foe) Fight(Simulation sim, string shooter = "wisp", string foe = "spearman")
    {
        int s = sim.SpawnUnit(Fey, shooter, 40, 40);
        int enemy = sim.SpawnUnit(Settlers, foe, 46, 40);
        int t = Index(sim, enemy);
        sim.Units.Hp[t] = 100000; // lives through the sparks
        sim.Units.Stance[t] = UnitStance.Hold;
        sim.Schedule(0, new AttackCommand(Fey, new[] { s }, enemy));
        return (s, enemy);
    }

    private static bool Struck(Simulation sim, int foe) => sim.Units.Hp[Index(sim, foe)] < 100000;

    [Fact]
    public void FaerieFireIsTheFeysAndCarriedByWisps()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("fey_faerie_fire");
        Assert.Equal("fey", tech.Faction!.Id);
        Assert.Contains(db.Tech("fey_glamour"), tech.Requires);
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.FaerieFire, e.Type);
        Assert.Equal(GlowTicks, e.Ticks);
        Assert.Equal("wisp", e.Unit!.Id);
        Assert.Contains("fey_faerie_fire", AiPlayer.TechOrder);
        Assert.Contains("fey_faerie_fire", AiPlayer.HardTechOrder);

        var sim = Flat(tech: false);
        var wisp = sim.Content.Unit("wisp");
        Assert.Equal(0, sim.Economy.GlowOf(Fey, wisp));
        sim.Economy.Grant(Fey, sim.Content.Tech("fey_faerie_fire"));
        Assert.Equal(GlowTicks, sim.Economy.GlowOf(Fey, wisp));
        Assert.Equal(0, sim.Economy.GlowOf(Fey, sim.Content.Unit("sprite"))); // only the wisps' sparks
    }

    /// <summary>Without the tech a wisp's spark lights nobody; with it, the struck glows, lit by the Fey.</summary>
    [Fact]
    public void AWispsSparkOutlinesOnlyWithTheTech()
    {
        foreach (bool tech in new[] { false, true })
        {
            var sim = Flat(tech);
            var (wisp, foe) = Fight(sim);
            RunUntil(sim, () => Struck(sim, foe), 15 * Tps, "the wisp's first spark lands");
            int t = Index(sim, foe);
            Assert.Equal(tech, sim.Combat.IsGlowing(t));
            Assert.Equal(tech, sim.Combat.FaerieFires == 1);
            Assert.Equal(tech, CombatSystem.Lit(sim.Units, Fey, t));
            Assert.False(CombatSystem.Lit(sim.Units, Settlers, t));
            Assert.False(sim.Combat.IsGlowing(Index(sim, wisp)));
        }
    }

    /// <summary>A sprite's thorn does not light anyone: only the wisps carry the witchfire.</summary>
    [Fact]
    public void ASpritesBlowDoesNotOutline()
    {
        var sim = Flat(tech: true);
        var (_, foe) = Fight(sim, shooter: "sprite");
        RunUntil(sim, () => Struck(sim, foe), 20 * Tps, "the sprite's first blow lands");
        Assert.False(sim.Combat.IsGlowing(Index(sim, foe)));
        Assert.Equal(0, sim.Combat.FaerieFires);
    }

    /// <summary>The fire goes out 10 seconds after the last spark; a fresh spark starts the time again.</summary>
    [Fact]
    public void TheFireGoesOutAfterTenSecondsUnlessLitAgain()
    {
        var sim = Flat(tech: true);
        var (wisp, foe) = Fight(sim);
        RunUntil(sim, () => sim.Combat.FaerieFires > 0, 15 * Tps, "the first spark");
        int first = sim.Units.Glowing[Index(sim, foe)];
        Assert.InRange(first, GlowTicks - 1, GlowTicks);
        RunUntil(sim, () => sim.Combat.FaerieFires > 1, 5 * Tps, "a second spark");
        Assert.InRange(sim.Units.Glowing[Index(sim, foe)], GlowTicks - 1, GlowTicks); // the time starts again

        sim.Schedule(sim.Tick, new StopCommand(Fey, new[] { wisp }));
        sim.Units.X[Index(sim, wisp)] = Fix64.FromInt(10); // well out of its sight, so it lights no more
        RunUntil(sim, () => !sim.Combat.IsGlowing(Index(sim, foe)), GlowTicks + 2, "the fire goes out");
        int t = Index(sim, foe);
        Assert.Equal(0, sim.Units.GlowBy[t]);
        Assert.False(CombatSystem.Lit(sim.Units, Fey, t));
    }

    /// <summary>A shinobi standing still hides; outlined in faerie fire it hides nowhere, and shows again once the fire goes out.</summary>
    [Fact]
    public void AGlowingUnitCannotHide()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        sim.SetFaction(Settlers, "kage");
        sim.SetFaction(Fey, "fey");
        int s = Index(sim, sim.SpawnUnit(Settlers, "shinobi", 50, 50));
        sim.Run(2);
        Assert.True(sim.Combat.Hiding(s));
        Assert.True(sim.Combat.Lurking(s));

        sim.Units.Glowing[s] = GlowTicks;
        sim.Units.GlowBy[s] = 1 << Fey;
        Assert.False(sim.Combat.Hiding(s));
        Assert.False(sim.Combat.Lurking(s));

        sim.Run(GlowTicks + 1);
        s = Index(sim, sim.Units.Id[s]);
        Assert.False(sim.Combat.IsGlowing(s));
        Assert.True(sim.Combat.Hiding(s));
    }

    /// <summary>With the fog on, the Fey see a glowing enemy wherever it goes; nobody else does, and nor do they once it goes out.</summary>
    [Fact]
    public void TheFeySeeAGlowingEnemyThroughTheFog()
    {
        var sim = Flat(tech: true, size: 160);
        sim.Fog = true;
        var (wisp, foe) = Fight(sim);
        RunUntil(sim, () => sim.Combat.FaerieFires > 0, 15 * Tps, "the first spark");
        sim.Schedule(sim.Tick, new StopCommand(Fey, new[] { wisp }));
        int t = Index(sim, foe);
        sim.Units.X[t] = Fix64.FromInt(140); // carried far off, out of every Fey unit's sight
        sim.Units.Z[t] = Fix64.FromInt(140);
        sim.Step();
        t = Index(sim, foe);
        Assert.True(sim.Combat.IsGlowing(t));
        Assert.True(sim.Vision.SeesUnit(Fey, t));
        int third = 2;
        Assert.False(CombatSystem.Lit(sim.Units, third, t));

        RunUntil(sim, () => !sim.Combat.IsGlowing(Index(sim, foe)), GlowTicks + 2, "the fire goes out");
        sim.Step();
        Assert.False(sim.Vision.SeesUnit(Fey, Index(sim, foe)));
    }
}
