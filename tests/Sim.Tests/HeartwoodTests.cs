using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Elves' Heartwood (see "Heartwood" in docs/rules.md): once researched, a unit of theirs within 3 columns of a tree
/// trunk gets back 1% of its most hit points a second, even in a fight (<see cref="TechEffectType.Heartwood"/>,
/// <c>CombatSystem.Heartwood.cs</c>).
/// </summary>
public class HeartwoodTests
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
        if (learn) sim.Economy.Grant(Elves, sim.Content.Tech("elf_heartwood"));
        return sim;
    }

    private static int Spawn(Simulation sim, int owner, string unit, int x, int z)
    {
        int id = sim.SpawnUnit(owner, unit, x, z);
        sim.Step();
        return sim.Units.IndexOf(id);
    }

    [Fact]
    public void HeartwoodIsAnElvesTech()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("elf_heartwood");
        Assert.Equal("Heartwood", tech.Name);
        Assert.Equal("elves", tech.Faction?.Id);
        Assert.Contains(db.Tech("elf_barkskin"), tech.Requires);
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Heartwood, e.Type);
        Assert.Equal((3, 1), (e.Radius, e.Percent));
        Assert.Contains("elf_heartwood", AiPlayer.TechOrder);
        Assert.Contains("elf_heartwood", AiPlayer.HardTechOrder);

        var sim = Flat(learn: false);
        Assert.Null(sim.Economy.Heartwood(Elves));
        sim.Economy.Grant(Elves, sim.Content.Tech("elf_heartwood"));
        Assert.Equal(1, sim.Economy.Heartwood(Elves)!.Percent);
        Assert.Null(sim.Economy.Heartwood(Rival)); // only the player who researched it
    }

    [Fact]
    public void HeartwoodIsWorkedOutFromWhereTheUnitStands()
    {
        var sim = Flat(learn: true);
        int near = Spawn(sim, Elves, "glade_warden", 30, Lane); // three columns from the trunks at row 27
        int far = Spawn(sim, Elves, "glade_warden", 30, Lane + 1); // four
        int foe = Spawn(sim, Rival, "spearman", 31, Lane - 1);
        int catapult = Spawn(sim, Elves, "catapult", 24, Lane - 1);
        Assert.Equal(1, sim.Combat.HeartwoodOf(near));
        Assert.True(sim.Combat.InHeartwood(near));
        Assert.False(sim.Combat.InHeartwood(far));
        Assert.False(sim.Combat.InHeartwood(foe)); // another player's unit by the same trees
        Assert.False(sim.Combat.InHeartwood(catapult)); // machines draw no sap

        var plain = Flat(learn: false);
        Assert.False(plain.Combat.InHeartwood(Spawn(plain, Elves, "glade_warden", 30, Lane)));
    }

    /// <summary>
    /// Hit points a hurt glade warden at <paramref name="z"/> gets back in 20 seconds while it stays in the fight (it is
    /// told it fought every tick, so it never rests), and what Heartwood counted.
    /// </summary>
    private static (int Healed, long Counted) MendInFight(bool learn, int z)
    {
        var sim = Flat(learn);
        int w = Spawn(sim, Elves, "glade_warden", 30, z);
        int id = sim.Units.Id[w];
        int max = sim.MaxHpOf(w);
        sim.Units.Hp[w] = max / 2;
        for (int t = 0; t < 20 * Tps; t++)
        {
            sim.Units.LastFight[sim.Units.IndexOf(id)] = sim.Tick;
            sim.Step();
        }
        return (sim.Units.Hp[sim.Units.IndexOf(id)] - max / 2, sim.Combat.HeartwoodHealed);
    }

    [Fact]
    public void AUnitByTheTreesHealsEvenInAFight()
    {
        var (plain, none) = MendInFight(learn: false, Lane);
        Assert.Equal(0, plain); // nobody heals in a fight on their own
        Assert.Equal(0, none);

        var (healed, counted) = MendInFight(learn: true, Lane);
        // 1% of 80 hit points a second for 20 seconds: 16, give or take the second it starts on.
        Assert.InRange(healed, 14, 17);
        Assert.Equal(healed, counted);

        // One column further from the trunks it heals as anyone does.
        var (away, awayCounted) = MendInFight(learn: true, Lane + 1);
        Assert.Equal(0, away);
        Assert.Equal(0, awayCounted);
    }

    [Fact]
    public void TheHeartwoodNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"heartwood\", \"radius\": 3, \"percent\": 1", "\"type\": \"heartwood\", \"radius\": 3, \"percent\": 40");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'elf_heartwood', effect 1:", e.Message);
    }

    [Fact]
    public void HeartwoodMatchesAreTheSameEveryTime()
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
