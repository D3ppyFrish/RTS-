using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Settlers' Shared glory (see "Shared glory" in docs/rules.md): once researched, when a unit of theirs kills an enemy
/// unit, every other unit of theirs within 6 columns that can still evolve earns 5 experience
/// (<see cref="TechEffectType.Glory"/>, <see cref="EvolutionSystem.GloryOf"/>).
/// </summary>
public class GloryTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    // Players are given the factions in data order: the Settlers earn experience, the Orcs do not.
    private const int Settlers = 0, Orcs = 1;

    private static Simulation Flat(bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        if (learn) sim.Economy.Grant(Settlers, sim.Content.Tech("settler_glory"));
        return sim;
    }

    private static int Xp(Simulation sim, int id) => sim.Units.Xp[sim.Units.IndexOf(id)];

    /// <summary>Spawns a unit of the player's that holds its ground, so it neither wanders nor joins the fight.</summary>
    private static int Holding(Simulation sim, int owner, string unit, int x, int z)
    {
        int id = sim.SpawnUnit(owner, unit, x, z, Stand);
        sim.Schedule(sim.Tick, new StanceCommand(owner, new[] { id }, UnitStance.Hold));
        return id;
    }

    /// <summary>The killer cuts down an orc spearman at 1 hit point set beside it.</summary>
    private static void Kill(Simulation sim, int killer)
    {
        var u = sim.Units;
        int k = u.IndexOf(killer);
        int foe = sim.SpawnUnit(Orcs, "spearman", u.X[k].FloorToInt(), u.Z[k].FloorToInt() - 1, Stand);
        sim.Schedule(sim.Tick, new StanceCommand(Orcs, new[] { foe }, UnitStance.Hold));
        sim.Step();
        u.Hp[u.IndexOf(foe)] = 1;
        sim.Schedule(sim.Tick, new AttackCommand(u.Owner[u.IndexOf(killer)], new[] { killer }, foe));
        for (int t = 0; t < 10 * Tps && u.IndexOf(foe) >= 0; t++) sim.Step();
        Assert.True(u.IndexOf(foe) < 0, "the foe did not die");
    }

    [Fact]
    public void SharedGloryIsASettlersTechAfterHeirsOfTheFallen()
    {
        var db = Flat(learn: false).Content;
        var tech = db.Tech("settler_glory");
        Assert.Equal("Shared glory", tech.Name);
        Assert.Equal("settlers", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "settler_heirs");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Glory, e.Type);
        Assert.Equal(6, e.Radius);
        Assert.Equal(5, e.Amount);
    }

    [Fact]
    public void AKillTeachesTheRecruitsNearTheKiller()
    {
        var sim = Flat();
        int killer = Holding(sim, Settlers, "spearman", 40, 40);
        int near = Holding(sim, Settlers, "spearman", 44, 40);
        int knight = Holding(sim, Settlers, "knight", 40, 45);
        int far = Holding(sim, Settlers, "spearman", 48, 40);
        Kill(sim, killer);
        Assert.Equal(5, Xp(sim, near));
        Assert.Equal(5, Xp(sim, knight)); // a knight can still become the Marshal
        Assert.Equal(0, Xp(sim, far));
        Assert.True(Xp(sim, killer) >= 10, "the killer earns its own kill as ever");
        Assert.Equal(1, sim.Evolution.GloryKills);
        Assert.Equal(10, sim.Evolution.GloryXp);
    }

    [Fact]
    public void HeroesMachinesAndRivalsLearnNothing()
    {
        var sim = Flat();
        int killer = Holding(sim, Settlers, "spearman", 40, 40);
        int marshal = Holding(sim, Settlers, "marshal", 40, 45);
        int rival = Holding(sim, 2, "spearman", 36, 42);
        int catapult = Holding(sim, Settlers, "catapult", 45, 40);
        sim.Step();
        // Neither the hero, the catapult (no forms) nor the rival would learn; the catapult is then taken away so it
        // does not shoot the foe itself.
        Assert.Empty(sim.Evolution.GloryOf(sim.Units.IndexOf(killer)));
        sim.Units.RemoveAt(sim.Units.IndexOf(catapult));
        int marshalXp = Xp(sim, marshal), rivalXp = Xp(sim, rival);
        Kill(sim, killer);
        Assert.Equal(marshalXp, Xp(sim, marshal)); // a hero has no forms left
        Assert.Equal(rivalXp, Xp(sim, rival));
        Assert.Equal(0, sim.Evolution.GloryKills);
    }

    [Fact]
    public void WithoutTheTechAKillTeachesOnlyTheKiller()
    {
        var sim = Flat(learn: false);
        int killer = Holding(sim, Settlers, "spearman", 40, 40);
        int near = Holding(sim, Settlers, "spearman", 43, 40);
        Kill(sim, killer);
        Assert.Equal(0, Xp(sim, near));
        Assert.True(Xp(sim, killer) >= 10);
        Assert.Empty(sim.Evolution.GloryOf(sim.Units.IndexOf(killer)));
    }

    [Fact]
    public void AMentorDoublesWhatTheRecruitsLearn()
    {
        var sim = Flat();
        sim.Economy.Grant(Settlers, sim.Content.Tech("settler_mentors"));
        int killer = Holding(sim, Settlers, "spearman", 40, 40);
        int near = Holding(sim, Settlers, "spearman", 43, 40);
        Holding(sim, Settlers, "knight", 45, 40); // a veteran beside the recruit
        Kill(sim, killer);
        Assert.Equal(10, Xp(sim, near));
    }
}
