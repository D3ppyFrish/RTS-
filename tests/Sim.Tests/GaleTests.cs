using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Gales: the wind, the shots and fires that go with it, the warning before weather comes, and the computer players (see <see cref="Conditions"/>).</summary>
public class GaleTests
{
    private const int Ground = 3;
    private const int North = 0, East = 2, South = 4, West = 6;

    private static Simulation Flat(Weather weather, int windFrom = North, long hours = 48)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        sim.DayNight = true;
        sim.Conditions.SetWind(windFrom);
        sim.Conditions.SetWeather(weather, hours * Conditions.HourTicks, weather);
        return sim;
    }

    [Fact]
    public void AShotFliesWithTheWindAgainstItOrAcrossIt()
    {
        var sim = Flat(Weather.Gale, North); // blows to the south: +z
        var c = sim.Conditions;
        Assert.Equal((0, 1), c.WindTo);
        Assert.Equal(1, c.Wind(10, 10, 10, 20)); // shooting south, with the wind
        Assert.Equal(1, c.Wind(10, 10, 14, 20)); // within 45 degrees of it
        Assert.Equal(-1, c.Wind(10, 20, 10, 10)); // shooting north, into it
        Assert.Equal(0, c.Wind(10, 10, 20, 10)); // across it
        Assert.Equal(0, c.Wind(10, 10, 10, 10));
        c.SetWind(7); // from the north-west: to +x, +z
        Assert.Equal(1, c.Wind(0, 0, 5, 5));
        Assert.Equal(1, c.Wind(0, 0, 5, 1)); // 11 degrees off the wind
        Assert.Equal(-1, c.Wind(5, 5, 0, 0));
        Assert.Equal(0, c.Wind(0, 0, 5, -5));
        // No gale, no wind.
        var calm = Flat(Weather.Clear);
        Assert.Equal(0, calm.Conditions.Wind(10, 10, 10, 20));
    }

    [Fact]
    public void AGaleDriesTheGroundBlowsTheMistAwayAndPutsOutTorches()
    {
        var sim = Flat(Weather.Gale);
        sim.Conditions.SetWetness(80);
        sim.Run(Conditions.HourTicks);
        Assert.InRange(sim.Conditions.Wetness, 50, 60); // a quarter an hour
        Assert.Equal(100, sim.Conditions.SightPercent(10, 10, lit: false));
        Assert.False(sim.Conditions.InMist(10, 10));
        Assert.Equal(100, sim.Conditions.HitChance(10, 10));
        Assert.Equal(100 - Conditions.GaleMiss, sim.Conditions.HitChance(10, 10, againstWind: true));
    }

    /// <summary>Four archers shoot four spearmen to the south for a few seconds: with the wind, against it, and on a calm day.</summary>
    private static (int Lost, long Misses, Simulation Sim) Volley(Weather weather, int windFrom)
    {
        var sim = Flat(weather, windFrom);
        var targets = new List<int>();
        for (int k = 0; k < 4; k++) sim.SpawnUnit(0, "archer", 20 + 2 * k, 20);
        for (int k = 0; k < 4; k++) targets.Add(sim.SpawnUnit(1, "spearman", 20 + 2 * k, 26));
        int before = targets.Sum(id => sim.Units.Hp[sim.Units.IndexOf(id)]);
        sim.Run(5 * Simulation.TicksPerSecond);
        int after = targets.Sum(id => sim.Units.IndexOf(id) is var i and >= 0 ? sim.Units.Hp[i] : 0);
        return (before - after, sim.Combat.Misses, sim);
    }

    [Fact]
    public void ShotsWithTheWindStrikeHarderAndShotsIntoItMissMore()
    {
        var calm = Volley(Weather.Clear, North);
        var tail = Volley(Weather.Gale, North); // blows south, from the archers to the spearmen
        var head = Volley(Weather.Gale, South); // blows north, in the archers' faces
        Assert.True(calm.Lost > 0);
        Assert.Equal(0, calm.Misses);
        Assert.True(tail.Sim.Combat.TailwindShots > 0);
        Assert.True(tail.Lost > calm.Lost, $"with the wind {tail.Lost}, calm {calm.Lost}");
        Assert.Equal(0, tail.Misses);
        Assert.True(head.Sim.Combat.HeadwindShots > 0);
        Assert.True(head.Misses > 0);
        Assert.True(head.Lost < calm.Lost, $"into the wind {head.Lost}, calm {calm.Lost}");
    }

    [Fact]
    public void ArchersTurnOnTheEnemyTheWindCarriesTheirShotsTo()
    {
        // From the west, the wind blows east: of two spearmen as far away, the archer shoots the one to the east.
        var sim = Flat(Weather.Gale, West);
        int archer = sim.SpawnUnit(0, "archer", 40, 40);
        int west = sim.SpawnUnit(1, "spearman", 34, 40);
        int east = sim.SpawnUnit(1, "spearman", 46, 40);
        sim.Run(Simulation.TicksPerSecond);
        Assert.Equal(east, sim.Units.Target[sim.Units.IndexOf(archer)]);
        // And from the east, the other one.
        var other = Flat(Weather.Gale, East);
        archer = other.SpawnUnit(0, "archer", 40, 40);
        west = other.SpawnUnit(1, "spearman", 34, 40);
        other.SpawnUnit(1, "spearman", 46, 40);
        other.Run(Simulation.TicksPerSecond);
        Assert.Equal(west, other.Units.Target[other.Units.IndexOf(archer)]);
    }

    /// <summary>A row of leaves on the ground, set alight in the middle: how many blocks east of it and west of it burnt or burn.</summary>
    private static (int East, int West) BurnRow(Weather weather, int windFrom)
    {
        var sim = Flat(weather, windFrom);
        for (int x = 20; x <= 60; x++) sim.World.Set(x, Ground + 1, 30, BlockType.Leaves);
        Assert.True(sim.Fire.Ignite(40, Ground + 1, 30, -1));
        sim.Run(12 * Simulation.TicksPerSecond);
        int Gone(int x) => sim.World.Get(x, Ground + 1, 30) != BlockType.Leaves || sim.Fire.Burning(x, Ground + 1, 30) ? 1 : 0;
        return (Enumerable.Range(41, 20).Sum(Gone), Enumerable.Range(20, 20).Sum(Gone));
    }

    [Fact]
    public void AGaleFansFireDownwind()
    {
        var (east, west) = BurnRow(Weather.Gale, West); // blows east
        Assert.True(east > west + 2, $"downwind {east}, upwind {west}");
        var (e2, w2) = BurnRow(Weather.Gale, East);
        Assert.True(w2 > e2 + 2, $"downwind {w2}, upwind {e2}");
    }

    [Fact]
    public void EveryoneIsWarnedAnHourBeforeAGaleComesAndWhereFrom()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.DayNight = true;
        sim.Conditions.SetWind(3);
        sim.Conditions.SetWeather(Weather.Clear, 3 * Conditions.HourTicks, Weather.Gale);
        sim.Run(2 * Conditions.HourTicks - 1);
        Assert.DoesNotContain(sim.Events.All, e => e.Kind == GameEventKind.WeatherComing);
        sim.Run(2);
        var warned = sim.Events.All.Where(e => e.Kind == GameEventKind.WeatherComing).ToList();
        Assert.Contains(warned, e => e.Player == 0);
        Assert.Contains(warned, e => e.Player == 1);
        var w = warned[0];
        Assert.Equal((int)Weather.Gale, w.Def);
        Assert.Equal(3, w.Detail);
        Assert.InRange(w.Subject, Conditions.WarnTicks - 2, Conditions.WarnTicks);
        Assert.True(w.X < 0);
        // Only once.
        int count = sim.Events.All.Count(e => e.Kind == GameEventKind.WeatherComing);
        sim.Run(Conditions.HourTicks / 2);
        Assert.Equal(count, sim.Events.All.Count(e => e.Kind == GameEventKind.WeatherComing));
        sim.Run(Conditions.HourTicks);
        Assert.Equal(Weather.Gale, sim.Conditions.Weather);
        Assert.InRange(sim.Conditions.ChangesAt - sim.Tick, 0, Conditions.GaleMaxHours * Conditions.HourTicks);
    }

    [Fact]
    public void NoWarningForWeatherThatIsNoThreat()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.DayNight = true;
        sim.Conditions.SetWeather(Weather.Clear, 2 * Conditions.HourTicks, Weather.Cloudy);
        sim.Run(2 * Conditions.HourTicks + 1);
        Assert.DoesNotContain(sim.Events.All, e => e.Kind == GameEventKind.WeatherComing);
    }

    [Fact]
    public void GalesComeAndGoInLongMatches()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(32, 8, 32));
        sim.DayNight = true;
        bool gale = false, warned = false;
        for (long t = 0; t < 12L * Conditions.DayTicks && !(gale && warned); t += Conditions.HourTicks / 4)
        {
            sim.Run(Conditions.HourTicks / 4);
            gale |= sim.Conditions.Weather == Weather.Gale;
            warned |= sim.Events.All.Any(e => e.Kind == GameEventKind.WeatherComing && e.Def == (int)Weather.Gale);
        }
        Assert.True(gale, "no gale in twelve days");
        Assert.True(warned);
    }

    [Fact]
    public void AWaveOfArchersDoesNotMarchIntoAGale()
    {
        var sim = Flat(Weather.Gale, East); // blows west
        var archers = Enumerable.Range(0, 4).Select(k => sim.SpawnUnit(0, "archer", 20 + k, 20)).ToList();
        var spears = Enumerable.Range(0, 4).Select(k => sim.SpawnUnit(0, "spearman", 20 + k, 24)).ToList();
        Assert.True(AiPlayer.IntoGale(sim, archers, (70, 20))); // east: into the wind
        Assert.False(AiPlayer.IntoGale(sim, archers, (2, 20))); // west: the wind at their backs
        Assert.False(AiPlayer.IntoGale(sim, archers, (20, 80))); // south: across it
        Assert.False(AiPlayer.IntoGale(sim, spears, (70, 20))); // soldiers that fight hand to hand go
        Assert.True(AiPlayer.IntoGale(sim, archers.Concat(spears.Take(2)).ToList(), (70, 20))); // mostly archers
        var calm = Flat(Weather.Rain, East);
        var a2 = Enumerable.Range(0, 4).Select(k => calm.SpawnUnit(0, "archer", 20 + k, 20)).ToList();
        Assert.False(AiPlayer.IntoGale(calm, a2, (70, 20)));
    }

    [Fact]
    public void TheSameMatchInAGaleGivesTheSameHash()
    {
        ulong Play()
        {
            var sim = Flat(Weather.Gale, 5);
            for (int k = 0; k < 4; k++) sim.SpawnUnit(0, "archer", 20 + 2 * k, 20);
            for (int k = 0; k < 4; k++) sim.SpawnUnit(1, "archer", 26, 14 + 2 * k);
            for (int x = 30; x <= 50; x++) sim.World.Set(x, Ground + 1, 40, BlockType.Leaves);
            sim.Fire.Ignite(40, Ground + 1, 40, -1);
            sim.Run(10 * Simulation.TicksPerSecond);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
