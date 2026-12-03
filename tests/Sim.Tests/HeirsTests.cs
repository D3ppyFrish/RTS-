using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Settlers' Heirs of the fallen (see "Heirs of the fallen" in docs/rules.md): once researched, when a unit of theirs
/// dies half its experience passes to the nearest unit of theirs within 8 columns that can still evolve
/// (<see cref="TechEffectType.Heirs"/>, <see cref="EvolutionSystem.HeirOf"/>, <see cref="EvolutionSystem.Bequeath"/>).
/// </summary>
public class HeirsTests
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
        if (learn) sim.Economy.Grant(Settlers, sim.Content.Tech("settler_heirs"));
        return sim;
    }

    private static int Xp(Simulation sim, int id) => sim.Units.Xp[sim.Units.IndexOf(id)];

    private static void SetXp(Simulation sim, int id, int xp) => sim.Units.Xp[sim.Units.IndexOf(id)] = xp;

    /// <summary>Spawns a unit of the player's that holds its ground, so it neither wanders nor joins the fight.</summary>
    private static int Holding(Simulation sim, int owner, string unit, int x, int z)
    {
        int id = sim.SpawnUnit(owner, unit, x, z, Stand);
        sim.Schedule(sim.Tick, new StanceCommand(owner, new[] { id }, UnitStance.Hold));
        return id;
    }

    /// <summary>The unit, brought down to 1 hit point, is cut down by an orc spearman beside it.</summary>
    private static void CutDown(Simulation sim, int victim)
    {
        var u = sim.Units;
        int v = u.IndexOf(victim);
        int foe = sim.SpawnUnit(Orcs, "spearman", u.X[v].FloorToInt(), u.Z[v].FloorToInt() - 2, Stand);
        sim.Step();
        u.Hp[u.IndexOf(victim)] = 1;
        sim.Schedule(sim.Tick, new AttackCommand(Orcs, new[] { foe }, victim));
        for (int t = 0; t < 10 * Tps && u.IndexOf(victim) >= 0; t++) sim.Step();
        Assert.True(u.IndexOf(victim) < 0, "the victim did not die");
    }

    [Fact]
    public void HeirsOfTheFallenIsASettlersTechAfterVeteransSchool()
    {
        var db = Flat(learn: false).Content;
        var tech = db.Tech("settler_heirs");
        Assert.Equal("Heirs of the fallen", tech.Name);
        Assert.Equal("settlers", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "settler_veterans");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Heirs, e.Type);
        Assert.Equal(8, e.Radius);
        Assert.Equal(50, e.Percent);
    }

    [Fact]
    public void AFallenKnightLeavesHalfItsExperienceToTheNearestRecruit()
    {
        var sim = Flat();
        int knight = Holding(sim, Settlers, "knight", 40, 40);
        int near = Holding(sim, Settlers, "spearman", 44, 40);
        int further = Holding(sim, Settlers, "spearman", 46, 40);
        SetXp(sim, knight, 300);
        CutDown(sim, knight);
        // Half its 300, and half of whatever it earned striking back, up to its last blow.
        Assert.InRange(Xp(sim, near), 150, 200);
        Assert.Equal(0, Xp(sim, further));
        Assert.Equal(1, sim.Evolution.Bequests);
        Assert.Equal(Xp(sim, near), sim.Evolution.BequeathedXp);
    }

    [Fact]
    public void WithoutTheTechTheExperienceIsLost()
    {
        var sim = Flat(learn: false);
        int knight = Holding(sim, Settlers, "knight", 40, 40);
        int near = Holding(sim, Settlers, "spearman", 44, 40);
        SetXp(sim, knight, 300);
        CutDown(sim, knight);
        Assert.Equal(0, Xp(sim, near));
        Assert.Equal(0, sim.Evolution.Bequests);
    }

    [Fact]
    public void TheHeirMustStandWithinEightColumnsAndFourLevels()
    {
        var sim = Flat();
        int fallen = Holding(sim, Settlers, "knight", 40, 40);
        Holding(sim, Settlers, "spearman", 49, 40); // 9 columns: too far
        Holding(sim, Settlers, "spearman", 46, 46); // 6 and 6: about 8.5 columns, too far
        sim.Step();
        int f = sim.Units.IndexOf(fallen);
        sim.Units.Xp[f] = 200;
        Assert.Equal((-1, 0), sim.Evolution.HeirOf(f));

        int eight = Holding(sim, Settlers, "spearman", 40, 48);
        sim.Step();
        f = sim.Units.IndexOf(fallen);
        var (heir, xp) = sim.Evolution.HeirOf(f);
        Assert.Equal(eight, sim.Units.Id[heir]);
        Assert.Equal(100, xp);

        // Up on a wall 5 levels over the fallen, it does not count.
        sim.Units.Y[sim.Units.IndexOf(eight)] = Stand + 5;
        Assert.Equal((-1, 0), sim.Evolution.HeirOf(f));
    }

    [Fact]
    public void OnlyAUnitThatCanStillEvolveOfTheSameSideIsAnHeir()
    {
        var sim = Flat();
        sim.Economy.Grant(Orcs, sim.Content.Tech("settler_heirs"));
        int knight = Holding(sim, Settlers, "knight", 40, 40);
        Holding(sim, Settlers, "marshal", 41, 40); // a hero: no forms left to grow into
        Holding(sim, Orcs, "spearman", 42, 40); // a rival's
        int recruit = Holding(sim, Settlers, "archer", 45, 40);
        sim.Step();
        int k = sim.Units.IndexOf(knight);
        sim.Units.Xp[k] = 300;
        var (heir, xp) = sim.Evolution.HeirOf(k);
        Assert.Equal(recruit, sim.Units.Id[heir]);
        Assert.Equal(150, xp);

        // A unit with no experience leaves nothing, and a rival faction that earns none passes none on.
        sim.Units.Xp[k] = 0;
        Assert.Equal((-1, 0), sim.Evolution.HeirOf(k));
        int orc = sim.SpawnUnit(Orcs, "spearman", 60, 60, Stand);
        Holding(sim, Orcs, "spearman", 62, 60);
        sim.Step();
        int o = sim.Units.IndexOf(orc);
        sim.Units.Xp[o] = 100;
        Assert.Equal((-1, 0), sim.Evolution.HeirOf(o));
        Assert.Equal((-1, 0), sim.Evolution.HeirOf(-1));
    }

    [Fact]
    public void ARecruitWhoInheritsEnoughCanEvolve()
    {
        var sim = Flat();
        int knight = Holding(sim, Settlers, "knight", 40, 40);
        int recruit = Holding(sim, Settlers, "spearman", 43, 40);
        SetXp(sim, knight, 300);
        CutDown(sim, knight);
        Assert.True(sim.Evolution.CanEvolve(sim.Units.IndexOf(recruit), sim.Content.Unit("knight")));
    }

    [Fact]
    public void TheHeirsNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"heirs\", \"radius\": 8, \"percent\": 50", "\"type\": \"heirs\", \"radius\": 8, \"percent\": 0");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'settler_heirs', effect 1:", e.Message);
    }
}
