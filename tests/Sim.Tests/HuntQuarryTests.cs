using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Fey's quarry tech, The quarry (see "The quarry" in docs/rules.md): once researched, a wild huntsman's blow that lands on an
/// enemy unit at half its hit points or less deals 50% more (<see cref="TechEffectType.HuntQuarry"/>,
/// <c>CombatSystem.HuntQuarry.cs</c>).
/// </summary>
public class HuntQuarryTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;
    private const int Fey = 0, Rival = 1;

    private static Simulation Flat(bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.Fog = false;
        sim.SetFaction(Fey, "fey");
        if (learn) sim.Economy.Grant(Fey, sim.Content.Tech("fey_quarry"));
        return sim;
    }

    private static int Spawn(Simulation sim, int owner, string unit, int x, int z)
    {
        int id = sim.SpawnUnit(owner, unit, x, z);
        sim.Step();
        return sim.Units.IndexOf(id);
    }

    [Fact]
    public void TheQuarryIsAFeyTechForTheirWildHuntsmen()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("fey_quarry");
        Assert.Equal("The quarry", tech.Name);
        Assert.Equal("fey", tech.Faction?.Id);
        Assert.Contains(db.Tech("fey_wild_hunt"), tech.Requires);
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.HuntQuarry, e.Type);
        Assert.Equal(50, e.Amount);
        Assert.Equal(50, e.Percent);
        Assert.Equal("wild_huntsman", e.Unit!.Id);
        Assert.Contains("fey_quarry", AiPlayer.TechOrder);
        Assert.Contains("fey_quarry", AiPlayer.HardTechOrder);

        var sim = Flat(learn: false);
        var huntsman = sim.Content.Unit("wild_huntsman");
        Assert.Equal((0, 0), sim.Economy.HuntQuarryOf(Fey, huntsman));
        sim.Economy.Grant(Fey, sim.Content.Tech("fey_quarry"));
        Assert.Equal((50, 50), sim.Economy.HuntQuarryOf(Fey, huntsman));
        Assert.Equal((0, 0), sim.Economy.HuntQuarryOf(Fey, sim.Content.Unit("sprite"))); // only the huntsmen
        Assert.Equal((0, 0), sim.Economy.HuntQuarryOf(Rival, huntsman)); // only the player who researched it
    }

    [Fact]
    public void OnlyAWoundedFoeIsQuarry()
    {
        var sim = Flat();
        int hunter = Spawn(sim, Fey, "wild_huntsman", 20, 30);
        int sprite = Spawn(sim, Fey, "sprite", 22, 30);
        int foe = Spawn(sim, Rival, "spearman", 21, 30);
        var u = sim.Units;
        int max = sim.MaxHpOf(foe);

        u.Hp[foe] = max;
        Assert.Equal(0, sim.Combat.HuntQuarryOf(hunter, foe)); // unhurt
        u.Hp[foe] = max / 2 + 1;
        Assert.Equal(0, sim.Combat.HuntQuarryOf(hunter, foe)); // just over half
        u.Hp[foe] = max / 2;
        Assert.Equal(50, sim.Combat.HuntQuarryOf(hunter, foe)); // half: quarry
        u.Hp[foe] = 1;
        Assert.Equal(50, sim.Combat.HuntQuarryOf(hunter, foe));
        Assert.Equal(0, sim.Combat.HuntQuarryOf(sprite, foe)); // only the huntsmen
        u.Hp[hunter] = 1;
        Assert.Equal(0, sim.Combat.HuntQuarryOf(foe, hunter)); // the rival has no quarry
        Assert.Equal(0, sim.Combat.HuntQuarryOf(hunter, sprite)); // its own side

        var plain = Flat(learn: false);
        int h = Spawn(plain, Fey, "wild_huntsman", 20, 30);
        int f = Spawn(plain, Rival, "spearman", 21, 30);
        plain.Units.Hp[f] = 1;
        Assert.Equal(0, plain.Combat.HuntQuarryOf(h, f));
    }

    /// <summary>
    /// Hit points a wild huntsman takes off a spearman held at the given share of its hit points (set back each tick, so
    /// every blow lands on the same wound) in a few seconds.
    /// </summary>
    private static (int Dealt, long Blows) Hunt(bool learn, int hpPercent)
    {
        var sim = Flat(learn);
        int foeId = sim.SpawnUnit(Rival, "spearman", 30, 30);
        int hunterId = sim.SpawnUnit(Fey, "wild_huntsman", 29, 30);
        sim.Schedule(0, new StanceCommand(Rival, new[] { foeId }, UnitStance.Hold));
        sim.Schedule(0, new StanceCommand(Fey, new[] { hunterId }, UnitStance.Hold));
        sim.Step();
        var u = sim.Units;
        int hold = sim.MaxHpOf(u.IndexOf(foeId)) * hpPercent / 100;
        sim.Schedule(sim.Tick, new AttackCommand(Fey, new[] { hunterId }, foeId));
        int dealt = 0;
        for (int k = 0; k < 6 * Tps; k++)
        {
            int f = u.IndexOf(foeId), h = u.IndexOf(hunterId);
            u.Hp[f] = hold;
            u.Morale[f] = 1000; // it stands and takes it
            u.Hp[h] = 10_000; // the huntsman outlasts the test
            sim.Step();
            f = u.IndexOf(foeId);
            Assert.True(f >= 0);
            dealt += hold - u.Hp[f];
        }
        return (dealt, sim.Combat.QuarryBlows);
    }

    [Fact]
    public void AHuntsmanStrikesHarderAtAWoundedFoe()
    {
        var (plain, none) = Hunt(learn: false, hpPercent: 40);
        var (hunted, blows) = Hunt(learn: true, hpPercent: 40);
        Assert.Equal(0, none);
        Assert.True(blows > 0);
        Assert.True(plain > 0);
        Assert.True(hunted > plain * 13 / 10, $"hunted {hunted}, plain {plain}");

        var (freshPlain, _) = Hunt(learn: false, hpPercent: 90);
        var (fresh, freshBlows) = Hunt(learn: true, hpPercent: 90);
        Assert.Equal(0, freshBlows);
        Assert.Equal(freshPlain, fresh);
    }

    [Fact]
    public void TheQuarryNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"wild_huntsman\", \"below\": 50", "\"wild_huntsman\", \"below\": 100");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'fey_quarry', effect 1:", e.Message);
    }
}
