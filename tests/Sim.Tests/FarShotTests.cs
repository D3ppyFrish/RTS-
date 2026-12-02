using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Elves' Far shot (see "Far shot" in docs/rules.md): once researched, an elf archer's arrow that lands on an enemy unit
/// 9 or more columns away deals 30% more (<see cref="TechEffectType.FarShot"/>, <c>CombatSystem.FarShot.cs</c>).
/// </summary>
public class FarShotTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;
    private const int Elves = 0, Rival = 1;

    private static Simulation Flat(bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.Fog = false;
        sim.SetFaction(Elves, "elves");
        if (learn) sim.Economy.Grant(Elves, sim.Content.Tech("elf_far_shot"));
        return sim;
    }

    private static int Spawn(Simulation sim, int owner, string unit, int x, int z)
    {
        int id = sim.SpawnUnit(owner, unit, x, z);
        sim.Step();
        return sim.Units.IndexOf(id);
    }

    [Fact]
    public void FarShotIsAnElfTechForTheirArchers()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("elf_far_shot");
        Assert.Equal("Far shot", tech.Name);
        Assert.Equal("elves", tech.Faction?.Id);
        Assert.Contains(db.Tech("elf_veil"), tech.Requires);
        Assert.Contains(db.Tech("archery"), tech.Requires);
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.FarShot, e.Type);
        Assert.Equal((9, 30), (e.Radius, e.Percent));
        Assert.Equal("elf_archer", e.Unit!.Id);
        Assert.Contains("elf_far_shot", AiPlayer.TechOrder);
        Assert.Contains("elf_far_shot", AiPlayer.HardTechOrder);

        var sim = Flat(learn: false);
        var archer = sim.Content.Unit("elf_archer");
        Assert.Equal((0, 0), sim.Economy.FarShotOf(Elves, archer));
        sim.Economy.Grant(Elves, sim.Content.Tech("elf_far_shot"));
        Assert.Equal((9, 30), sim.Economy.FarShotOf(Elves, archer));
        Assert.Equal((0, 0), sim.Economy.FarShotOf(Elves, sim.Content.Unit("glade_warden"))); // only the archers
        Assert.Equal((0, 0), sim.Economy.FarShotOf(Rival, archer)); // only the player who researched it
    }

    [Fact]
    public void OnlyAShotFromFarOffStrikesHarder()
    {
        var sim = Flat();
        int archer = Spawn(sim, Elves, "elf_archer", 20, 30);
        int far = Spawn(sim, Rival, "spearman", 30, 30); // 10 columns
        int edge = Spawn(sim, Rival, "spearman", 20, 39); // just 9
        int near = Spawn(sim, Rival, "spearman", 25, 30); // 5
        int warden = Spawn(sim, Elves, "glade_warden", 20, 20);
        Assert.Equal(30, sim.Combat.FarShotOf(archer, far));
        Assert.Equal(30, sim.Combat.FarShotOf(archer, edge));
        Assert.Equal(0, sim.Combat.FarShotOf(archer, near));
        Assert.Equal(0, sim.Combat.FarShotOf(warden, far)); // a blow, not a shot
        Assert.Equal(0, sim.Combat.FarShotOf(archer, warden)); // its own side
        Assert.Equal(0, sim.Combat.FarShotOf(far, archer)); // the rival has no Far shot

        var plain = Flat(learn: false);
        int a = Spawn(plain, Elves, "elf_archer", 20, 30);
        int f = Spawn(plain, Rival, "spearman", 30, 30);
        Assert.Equal(0, plain.Combat.FarShotOf(a, f));
    }

    /// <summary>Hit points an elf archer takes off a spearman holding its ground the given columns away in a few seconds.</summary>
    private static (int Dealt, long FarShots) Volley(bool learn, int gap)
    {
        var sim = Flat(learn);
        int foeId = sim.SpawnUnit(Rival, "spearman", 20 + gap, 30);
        sim.Schedule(0, new StanceCommand(Rival, new[] { foeId }, UnitStance.Hold));
        int archerId = sim.SpawnUnit(Elves, "elf_archer", 20, 30);
        sim.Schedule(0, new StanceCommand(Elves, new[] { archerId }, UnitStance.Hold));
        sim.Step();
        int f = sim.Units.IndexOf(foeId);
        sim.Units.Hp[f] = 10_000; // it outlasts the test, so every arrow counts
        sim.Units.Morale[f] = 1000;
        sim.Schedule(sim.Tick, new AttackCommand(Elves, new[] { archerId }, foeId));
        sim.Run(6 * Tps);
        f = sim.Units.IndexOf(foeId);
        return (10_000 - sim.Units.Hp[f], sim.Combat.FarShots);
    }

    [Fact]
    public void AnElfArcherAtTheEndOfHerReachShootsHarder()
    {
        var (plain, none) = Volley(learn: false, gap: 11);
        var (far, shots) = Volley(learn: true, gap: 11);
        Assert.Equal(0, none);
        Assert.True(shots > 0);
        Assert.True(plain > 0);
        Assert.True(far > plain * 12 / 10, $"far {far}, plain {plain}");

        var (closePlain, _) = Volley(learn: false, gap: 5);
        var (close, closeShots) = Volley(learn: true, gap: 5);
        Assert.Equal(0, closeShots);
        Assert.Equal(closePlain, close);
    }

    [Fact]
    public void TheFarShotNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"range\": 9, \"percent\": 30", "\"range\": 0, \"percent\": 30");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'elf_far_shot', effect 1:", e.Message);
    }
}
