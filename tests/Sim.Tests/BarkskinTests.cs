using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Elves' Barkskin (see "Barkskin" in docs/rules.md): once researched, a unit of theirs within 3 columns of a tree
/// trunk takes 25% less from every hit (<see cref="TechEffectType.Barkskin"/>, <c>CombatSystem.Barkskin.cs</c>).
/// </summary>
public class BarkskinTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Elves = 0, Rival = 1;
    private const int Lane = 30; // trees three columns to the side of this row

    private static Simulation Flat(bool learn, bool trees = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.Fog = false;
        sim.SetFaction(Elves, "elves");
        if (trees)
            for (int x = 6; x <= 58; x += 6)
                Assert.True(Trees.Grow(sim.World, x, Ground, Lane - 3, 5, 0, TreeKind.Broadleaf, (ulong)x));
        if (learn) sim.Economy.Grant(Elves, sim.Content.Tech("elf_barkskin"));
        return sim;
    }

    private static int Spawn(Simulation sim, int owner, string unit, int x, int z)
    {
        int id = sim.SpawnUnit(owner, unit, x, z);
        sim.Step();
        return sim.Units.IndexOf(id);
    }

    [Fact]
    public void BarkskinIsAnElvesTech()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("elf_barkskin");
        Assert.Equal("Barkskin", tech.Name);
        Assert.Equal("elves", tech.Faction?.Id);
        Assert.Contains(db.Tech("elf_stride"), tech.Requires);
        Assert.Contains(db.Tech("elf_thornwood"), tech.Requires);
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Barkskin, e.Type);
        Assert.Equal((3, 25), (e.Radius, e.Percent));
        Assert.Contains("elf_barkskin", AiPlayer.TechOrder);
        Assert.Contains("elf_barkskin", AiPlayer.HardTechOrder);

        var sim = Flat(learn: false);
        Assert.Null(sim.Economy.Barkskin(Elves));
        sim.Economy.Grant(Elves, sim.Content.Tech("elf_barkskin"));
        Assert.Equal(25, sim.Economy.Barkskin(Elves)!.Percent);
        Assert.Null(sim.Economy.Barkskin(Rival)); // only the player who researched it
    }

    [Fact]
    public void BarkIsWorkedOutFromWhereTheUnitStands()
    {
        var sim = Flat(learn: true);
        int near = Spawn(sim, Elves, "glade_warden", 30, Lane); // three columns from the trunks at row 27
        int far = Spawn(sim, Elves, "glade_warden", 30, Lane + 1); // four
        int foe = Spawn(sim, Rival, "spearman", 31, Lane - 1);
        int catapult = Spawn(sim, Elves, "catapult", 24, Lane - 1);
        Assert.Equal(25, sim.Combat.BarkskinOf(near));
        Assert.True(sim.Combat.Barked(near));
        Assert.False(sim.Combat.Barked(far));
        Assert.False(sim.Combat.Barked(foe)); // another player's unit by the same trees
        Assert.False(sim.Combat.Barked(catapult)); // machines grow no bark

        var plain = Flat(learn: false);
        Assert.False(plain.Combat.Barked(Spawn(plain, Elves, "glade_warden", 30, Lane)));
    }

    /// <summary>Hit points a spearman takes off a glade warden holding its ground in a few seconds, and the hits bark turned.</summary>
    private static (int Dealt, long BarkHits) Fight(bool learn, bool trees)
    {
        var sim = Flat(learn, trees);
        int wardenId = sim.SpawnUnit(Elves, "glade_warden", 30, Lane);
        sim.Schedule(0, new StanceCommand(Elves, new[] { wardenId }, UnitStance.Hold));
        int foeId = sim.SpawnUnit(Rival, "spearman", 31, Lane);
        sim.Step();
        int w = sim.Units.IndexOf(wardenId);
        sim.Units.Hp[w] = 10_000; // it outlasts the test, so every blow counts
        sim.Units.Morale[w] = 1000;
        int f = sim.Units.IndexOf(foeId);
        sim.Units.Hp[f] = 10_000;
        sim.Units.Morale[f] = 1000;
        sim.Schedule(sim.Tick, new AttackCommand(Rival, new[] { foeId }, wardenId));
        sim.Run(6 * Tps);
        return (10_000 - sim.Units.Hp[sim.Units.IndexOf(wardenId)], sim.Combat.BarkHits);
    }

    [Fact]
    public void AUnitByTheTreesTakesAQuarterLess()
    {
        var (plain, none) = Fight(learn: false, trees: true);
        var (barked, hits) = Fight(learn: true, trees: true);
        Assert.Equal(0, none);
        Assert.True(hits > 0);
        Assert.True(plain > 0);
        Assert.True(barked < plain * 85 / 100, $"barked {barked}, plain {plain}");
        Assert.True(barked > plain * 60 / 100, $"barked {barked}, plain {plain}");

        // Out in the open it takes as much as anyone.
        var (openPlain, _) = Fight(learn: false, trees: false);
        var (open, openHits) = Fight(learn: true, trees: false);
        Assert.Equal(0, openHits);
        Assert.Equal(openPlain, open);
    }

    [Fact]
    public void TheBarkskinNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"radius\": 3, \"percent\": 25", "\"radius\": 3, \"percent\": 95");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'elf_barkskin', effect 1:", e.Message);
    }

    [Fact]
    public void BarkskinMatchesAreTheSameEveryTime()
    {
        ulong Run()
        {
            var sim = Flat(learn: true);
            sim.Map.Starts.Add(new StartArea(Elves, 20, Stand, 40));
            sim.Map.Starts.Add(new StartArea(Rival, 44, Stand, 40));
            sim.SpawnStartingUnits(12);
            sim.Run(20 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }
}
