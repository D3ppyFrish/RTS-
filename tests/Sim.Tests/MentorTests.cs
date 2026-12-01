using System;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Settlers' Mentors (see "Mentors" in docs/rules.md): once researched, their units that can still evolve earn
/// twice the experience while one of their evolved units (a form) stands within 6 columns
/// (<see cref="TechEffectType.Mentors"/>, <see cref="EvolutionSystem.Mentored"/>).
/// </summary>
public class MentorTests
{
    private const int Ground = 3;
    // Players are given the factions in data order: the Settlers earn experience, the Orcs do not.
    private const int Settlers = 0, Orcs = 1;

    private static Simulation Flat(bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.Fog = false;
        if (learn) sim.Economy.Grant(Settlers, sim.Content.Tech("settler_mentors"));
        return sim;
    }

    private static int Xp(Simulation sim, int id) => sim.Units.Xp[sim.Units.IndexOf(id)];

    private static bool Mentored(Simulation sim, int id) => sim.Evolution.Mentored(sim.Units.IndexOf(id));

    /// <summary>Runs the first minute out: every unit earns its experience for staying alive.</summary>
    private static void AMinute(Simulation sim) => sim.Run(EvolutionSystem.Minute - (int)sim.Tick + 1);

    private static int PerMinute(Simulation sim) => sim.Evolution.Rules(Settlers)!.PerMinute;

    [Fact]
    public void MentorsIsASettlersTechAfterVeteransSchool()
    {
        var db = Flat(learn: false).Content;
        var tech = db.Tech("settler_mentors");
        Assert.Equal("Mentors", tech.Name);
        Assert.Equal("settlers", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "settler_veterans");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Mentors, e.Type);
        Assert.Equal(6, e.Radius);
        Assert.Equal(100, e.Percent);
    }

    [Fact]
    public void ARecruitBesideAKnightLearnsTwiceAsFast()
    {
        var sim = Flat();
        sim.SpawnUnit(Settlers, "knight", 20, 30);
        int recruit = sim.SpawnUnit(Settlers, "spearman", 23, 30);
        int alone = sim.SpawnUnit(Settlers, "spearman", 50, 30);
        Assert.True(Mentored(sim, recruit));
        Assert.False(Mentored(sim, alone));
        AMinute(sim);
        Assert.Equal(2 * PerMinute(sim), Xp(sim, recruit));
        Assert.Equal(PerMinute(sim), Xp(sim, alone));
    }

    [Fact]
    public void WithoutTheTechARecruitLearnsAtTheUsualPace()
    {
        var sim = Flat(learn: false);
        sim.SpawnUnit(Settlers, "knight", 20, 30);
        int recruit = sim.SpawnUnit(Settlers, "spearman", 23, 30);
        Assert.False(Mentored(sim, recruit));
        AMinute(sim);
        Assert.Equal(PerMinute(sim), Xp(sim, recruit));
    }

    [Fact]
    public void AMentorTeachesOnlyWithinSixColumnsAndFourLevels()
    {
        var sim = Flat();
        sim.SpawnUnit(Settlers, "knight", 20, 30);
        int six = sim.SpawnUnit(Settlers, "spearman", 26, 30);
        int seven = sim.SpawnUnit(Settlers, "spearman", 20, 37);
        int diagonal = sim.SpawnUnit(Settlers, "spearman", 25, 35); // 5 and 5: about 7 columns away
        Assert.True(Mentored(sim, six));
        Assert.False(Mentored(sim, seven));
        Assert.False(Mentored(sim, diagonal));
    }

    [Fact]
    public void AVeteranDoesNotTeachItselfButTwoTeachEachOther()
    {
        var sim = Flat();
        int lone = sim.SpawnUnit(Settlers, "knight", 10, 10);
        int a = sim.SpawnUnit(Settlers, "knight", 40, 40);
        int b = sim.SpawnUnit(Settlers, "knight", 42, 40);
        Assert.False(Mentored(sim, lone));
        Assert.True(Mentored(sim, a));
        Assert.True(Mentored(sim, b));
        AMinute(sim);
        Assert.Equal(PerMinute(sim), Xp(sim, lone));
        Assert.Equal(2 * PerMinute(sim), Xp(sim, a));
    }

    [Fact]
    public void HeroesTeachButCannotLearnAndRivalsTeachNothing()
    {
        var sim = Flat();
        sim.Economy.Grant(Orcs, sim.Content.Tech("settler_mentors"));
        int marshal = sim.SpawnUnit(Settlers, "marshal", 20, 30);
        int recruit = sim.SpawnUnit(Settlers, "archer", 22, 30);
        sim.SpawnUnit(Orcs, "knight", 50, 50);
        int byRival = sim.SpawnUnit(Settlers, "spearman", 52, 50);
        Assert.True(Mentored(sim, recruit));
        Assert.False(Mentored(sim, marshal)); // a hero has no forms left to grow into
        Assert.False(Mentored(sim, byRival));
    }

    [Fact]
    public void AWorkerBesideAForemanLearnsTwiceAsFast()
    {
        var sim = Flat();
        sim.SpawnUnit(Settlers, "foreman", 20, 30);
        int worker = sim.SpawnUnit(Settlers, "worker", 21, 30);
        AMinute(sim);
        Assert.Equal(2 * PerMinute(sim), Xp(sim, worker));
    }

    /// <summary>
    /// Where the mentors stand is taken after each tick's commands, so a spearman evolving into a knight teaches from that
    /// tick on whether or not anything (the game's unit panel) asked before the tick: the runs agree.
    /// </summary>
    [Fact]
    public void AskingBeforeATickChangesNothing()
    {
        int RecruitXp(bool ask)
        {
            var sim = Flat();
            int spear = sim.SpawnUnit(Settlers, "spearman", 20, 30);
            int recruit = sim.SpawnUnit(Settlers, "spearman", 22, 30);
            sim.Units.Xp[sim.Units.IndexOf(spear)] = 150;
            sim.Run(10);
            sim.Schedule(sim.Tick, new EvolveCommand(Settlers, new[] { spear }, "knight"));
            if (ask) Assert.False(Mentored(sim, recruit)); // still a spearman: no mentor yet
            sim.Step();
            Assert.Equal("knight", sim.Content.Units[sim.Units.Def[sim.Units.IndexOf(spear)]].Id);
            Assert.True(Mentored(sim, recruit));
            AMinute(sim);
            return Xp(sim, recruit);
        }
        Assert.Equal(RecruitXp(ask: false), RecruitXp(ask: true));
        Assert.Equal(2 * 5, RecruitXp(ask: false));
    }
}
