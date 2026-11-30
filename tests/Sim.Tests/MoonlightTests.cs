using Rts.Sim.Content;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Fey's Moonlit revels (see "Moonlit revels" in docs/rules.md): once researched, by night a unit of theirs under the
/// open sky heals 2% of its most hit points a second, even in a fight (<see cref="TechEffectType.Moonlight"/>,
/// <c>CombatSystem.Moonlight.cs</c>).
/// </summary>
public class MoonlightTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Fey = 0;

    /// <summary>A flat world with the Fey as player 0, by night at 1 in the morning unless <paramref name="minute"/> says otherwise.</summary>
    private static Simulation Flat(bool learn = true, bool dayNight = true, int minute = 60)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        sim.SetFaction(Fey, "fey");
        sim.DayNight = dayNight;
        sim.DayStart = minute;
        if (learn) sim.Economy.Grant(Fey, sim.Content.Tech("fey_moonlight"));
        return sim;
    }

    /// <summary>Spawns a unit, lets it settle a tick, then sets its hit points to the given percent of its most.</summary>
    private static int Hurt(Simulation sim, int owner, string unit, int percent, int x = 40)
    {
        int id = sim.SpawnUnit(owner, unit, x, 40, Stand);
        sim.Step();
        int i = sim.Units.IndexOf(id);
        sim.Units.Hp[i] = sim.MaxHpOf(i) * percent / 100;
        return i;
    }

    /// <summary>Hit points unit i gets back over the given seconds while kept in the fight (it never rests).</summary>
    private static int HealedFighting(Simulation sim, int i, int seconds)
    {
        int id = sim.Units.Id[i];
        int was = sim.Units.Hp[i];
        for (int t = 0; t < seconds * Tps; t++)
        {
            sim.Units.LastFight[sim.Units.IndexOf(id)] = sim.Tick;
            sim.Step();
        }
        return sim.Units.Hp[sim.Units.IndexOf(id)] - was;
    }

    [Fact]
    public void MoonlitRevelsIsAFeyTechAfterGlamour()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, Ground)).Content;
        var tech = db.Tech("fey_moonlight");
        Assert.Equal("Moonlit revels", tech.Name);
        Assert.Equal("fey", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "fey_glamour");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Moonlight, e.Type);
        Assert.Equal(2, e.Percent);
    }

    [Fact]
    public void ByNightAFeyUnitHealsEvenInAFight()
    {
        var sim = Flat();
        int i = Hurt(sim, Fey, "sprite", 20);
        Assert.Equal(2, sim.Combat.MoonlightOf(i));
        Assert.True(sim.Combat.Moonlit(i));
        int max = sim.MaxHpOf(i);
        int healed = HealedFighting(sim, i, 10);
        // 2% of its most hit points a second, for 10 seconds (a whole hit point or so either way for the spread).
        int expected = max * 2 * 10 / 100;
        Assert.InRange(healed, expected - 2, expected + 1);
        Assert.Equal(healed, sim.Combat.MoonlitHealed);
    }

    [Fact]
    public void WithoutTheTechAFeyUnitInAFightDoesNotHeal()
    {
        var sim = Flat(learn: false);
        int i = Hurt(sim, Fey, "sprite", 20);
        Assert.Equal(0, sim.Combat.MoonlightOf(i));
        Assert.Equal(0, HealedFighting(sim, i, 5));
    }

    [Fact]
    public void ByDayAtDuskOrWithNoNightThereIsNoMoon()
    {
        Assert.Equal(0, Moon(Flat(minute: 12 * 60))); // noon
        Assert.Equal(0, Moon(Flat(minute: 20 * 60))); // dusk
        Assert.Equal(0, Moon(Flat(minute: 5 * 60 + 30))); // dawn
        Assert.Equal(0, Moon(Flat(dayNight: false)));
        Assert.Equal(2, Moon(Flat(minute: 23 * 60)));

        static int Moon(Simulation sim) => sim.Combat.MoonlightOf(Hurt(sim, Fey, "sprite", 50));
    }

    [Fact]
    public void UnderARoofThereIsNoMoon()
    {
        var sim = Flat();
        sim.World.Set(40, Stand + 3, 40, BlockType.Stone);
        int i = Hurt(sim, Fey, "sprite", 50);
        Assert.Equal(0, sim.Combat.MoonlightOf(i));
        int j = Hurt(sim, Fey, "sprite", 50, 46);
        Assert.Equal(2, sim.Combat.MoonlightOf(j));
    }

    [Fact]
    public void MachinesAndOtherPlayersAreNotHealed()
    {
        var sim = Flat();
        Assert.Equal(0, sim.Combat.MoonlightOf(Hurt(sim, Fey, "catapult", 50)));
        Assert.Equal(0, sim.Combat.MoonlightOf(Hurt(sim, 1, "spearman", 50, 60)));
    }

    [Fact]
    public void TheMoonlightNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"moonlight\", \"percent\": 2", "\"type\": \"moonlight\", \"percent\": 0");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'fey_moonlight', effect 1:", e.Message);
    }
}
