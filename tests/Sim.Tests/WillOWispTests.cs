using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Fey's wisp tech, Will-o'-the-wisp (see "Will-o'-the-wisp" in docs/rules.md): once researched, by night a wisp's shot
/// that lands on an enemy unit deals 50% more (<see cref="TechEffectType.WillOWisp"/>, <c>CombatSystem.WillOWisp.cs</c>).
/// </summary>
public class WillOWispTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;
    private const int Fey = 0, Rival = 1;
    private const int Night = 60, Noon = 12 * 60, Dusk = 20 * 60, Dawn = 5 * 60 + 30;

    /// <summary>A flat world with the Fey as player 0, at 1 in the morning unless <paramref name="minute"/> says otherwise.</summary>
    private static Simulation Flat(bool learn = true, bool dayNight = true, int minute = Night)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.Fog = false;
        sim.SetFaction(Fey, "fey");
        sim.DayNight = dayNight;
        sim.DayStart = minute;
        if (learn) sim.Economy.Grant(Fey, sim.Content.Tech("fey_will_o_wisp"));
        return sim;
    }

    private static int Spawn(Simulation sim, int owner, string unit, int x, int z)
    {
        int id = sim.SpawnUnit(owner, unit, x, z);
        sim.Step();
        return sim.Units.IndexOf(id);
    }

    [Fact]
    public void WillOWispIsAFeyTechForTheirWisps()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("fey_will_o_wisp");
        Assert.Equal("Will-o'-the-wisp", tech.Name);
        Assert.Equal("fey", tech.Faction?.Id);
        Assert.Contains(db.Tech("fey_faerie_fire"), tech.Requires);
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.WillOWisp, e.Type);
        Assert.Equal(50, e.Percent);
        Assert.Equal("wisp", e.Unit!.Id);
        Assert.Contains("fey_will_o_wisp", AiPlayer.TechOrder);
        Assert.Contains("fey_will_o_wisp", AiPlayer.HardTechOrder);

        var sim = Flat(learn: false);
        var wisp = sim.Content.Unit("wisp");
        Assert.Equal(0, sim.Economy.WillOWispOf(Fey, wisp));
        sim.Economy.Grant(Fey, sim.Content.Tech("fey_will_o_wisp"));
        Assert.Equal(50, sim.Economy.WillOWispOf(Fey, wisp));
        Assert.Equal(0, sim.Economy.WillOWispOf(Fey, sim.Content.Unit("sprite"))); // only the wisps
        Assert.Equal(0, sim.Economy.WillOWispOf(Rival, wisp)); // only the player who researched it
    }

    [Fact]
    public void OnlyAWispsShotOnAnEnemyByNightStrikesHarder()
    {
        var sim = Flat();
        int wisp = Spawn(sim, Fey, "wisp", 20, 30);
        int sprite = Spawn(sim, Fey, "sprite", 22, 30);
        int foe = Spawn(sim, Rival, "spearman", 26, 30);
        Assert.Equal(50, sim.Combat.WillOWispOf(wisp, foe));
        Assert.Equal(0, sim.Combat.WillOWispOf(sprite, foe)); // a blow, and not a wisp
        Assert.Equal(0, sim.Combat.WillOWispOf(wisp, sprite)); // its own side
        Assert.Equal(0, sim.Combat.WillOWispOf(foe, wisp)); // the rival has none

        foreach (var minute in new[] { Noon, Dusk, Dawn })
        {
            var day = Flat(minute: minute);
            int w = Spawn(day, Fey, "wisp", 20, 30);
            int f = Spawn(day, Rival, "spearman", 26, 30);
            Assert.Equal(0, day.Combat.WillOWispOf(w, f));
        }
        var noNight = Flat(dayNight: false);
        int nw = Spawn(noNight, Fey, "wisp", 20, 30);
        int nf = Spawn(noNight, Rival, "spearman", 26, 30);
        Assert.Equal(0, noNight.Combat.WillOWispOf(nw, nf));

        var plain = Flat(learn: false);
        int pw = Spawn(plain, Fey, "wisp", 20, 30);
        int pf = Spawn(plain, Rival, "spearman", 26, 30);
        Assert.Equal(0, plain.Combat.WillOWispOf(pw, pf));
    }

    /// <summary>Hit points a wisp takes off a spearman holding its ground 5 columns away in a few seconds.</summary>
    private static (int Dealt, long Shots) Volley(bool learn, int minute)
    {
        var sim = Flat(learn, minute: minute);
        int foeId = sim.SpawnUnit(Rival, "spearman", 25, 30);
        sim.Schedule(0, new StanceCommand(Rival, new[] { foeId }, UnitStance.Hold));
        int wispId = sim.SpawnUnit(Fey, "wisp", 20, 30);
        sim.Schedule(0, new StanceCommand(Fey, new[] { wispId }, UnitStance.Hold));
        sim.Step();
        int f = sim.Units.IndexOf(foeId);
        sim.Units.Hp[f] = 10_000; // it outlasts the test, so every spark counts
        sim.Units.Morale[f] = 1000;
        sim.Schedule(sim.Tick, new AttackCommand(Fey, new[] { wispId }, foeId));
        sim.Run(8 * Tps);
        f = sim.Units.IndexOf(foeId);
        return (10_000 - sim.Units.Hp[f], sim.Combat.WispShots);
    }

    [Fact]
    public void ByNightAWispScorchesHarder()
    {
        var (plain, none) = Volley(learn: false, Night);
        var (lit, shots) = Volley(learn: true, Night);
        Assert.Equal(0, none);
        Assert.True(shots > 0);
        Assert.True(plain > 0);
        Assert.True(lit > plain * 13 / 10, $"lit {lit}, plain {plain}");

        var (dayPlain, _) = Volley(learn: false, Noon);
        var (day, dayShots) = Volley(learn: true, Noon);
        Assert.Equal(0, dayShots);
        Assert.True(day > 0);
        Assert.Equal(dayPlain, day);
    }

    [Fact]
    public void TheWillOWispNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"unit\": \"wisp\", \"percent\": 50", "\"unit\": \"wisp\", \"percent\": 0");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'fey_will_o_wisp', effect 1:", e.Message);
    }
}
