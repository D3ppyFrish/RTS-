using Rts.Sim.Content;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Clan Kage's Night runners (see "Night runners" in docs/rules.md): once researched, their shadowborn units out of the
/// daylight (by night, at dawn or dusk, underground, in the shadowed wilds or in a pall of darkness) move a third faster
/// (<see cref="TechEffectType.NightRun"/>, <c>CombatSystem.NightRun.cs</c>).
/// </summary>
public class NightRunTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Kage = 0, Settlers = 1;
    private const int Lane = 30;
    private const int Noon = 12 * 60, Midnight = 0;

    private static Simulation Flat(bool learn, int? minute)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 64, Ground));
        sim.Fog = false;
        sim.SetFaction(Kage, "kage");
        if (minute is int m)
        {
            sim.DayNight = true;
            sim.DayStart = m;
        }
        if (learn) sim.Economy.Grant(Kage, sim.Content.Tech("kage_night_runners"));
        return sim;
    }

    /// <summary>How far (whole columns) a unit of this type walks east along the lane in two seconds.</summary>
    private static int Walked(bool learn, int? minute, int player = Kage, string unit = "shinobi", bool wilds = false)
    {
        var sim = Flat(learn, minute);
        if (wilds)
            for (int x = 0; x < 96; x++) sim.Map.SetBiome(x, Lane, Biome.Wilds);
        int id = sim.SpawnUnit(player, unit, 8, Lane, Stand);
        sim.Schedule(0, new MoveCommand(player, new[] { id }, 90, Lane, Stand));
        sim.Run(2 * Tps);
        return sim.Units.X[sim.Units.IndexOf(id)].FloorToInt() - 8;
    }

    [Fact]
    public void NightRunnersIsAKageTech()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, Ground)).Content;
        var tech = db.Tech("kage_night_runners");
        Assert.Equal("Night runners", tech.Name);
        Assert.Equal("kage", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "kage_shadow_strike");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.NightRun, e.Type);
        Assert.Equal(33, e.Percent);
    }

    [Fact]
    public void ByNightTheyRunAThirdFaster()
    {
        int plain = Walked(learn: false, Midnight), running = Walked(learn: true, Midnight);
        Assert.True(plain >= 6, $"walked {plain}");
        Assert.InRange(running, plain * 125 / 100, plain * 140 / 100 + 1);
    }

    [Fact]
    public void InTheDaylightTheyWalkAsEver()
    {
        Assert.Equal(Walked(learn: false, Noon), Walked(learn: true, Noon));
        // With day and night off it is never night: out in the open they walk as ever.
        Assert.Equal(Walked(learn: false, null), Walked(learn: true, null));
    }

    [Fact]
    public void TheShadowedWildsCountAtAnyHour()
    {
        int plain = Walked(learn: false, Noon, wilds: true), running = Walked(learn: true, Noon, wilds: true);
        Assert.InRange(running, plain * 125 / 100, plain * 140 / 100 + 1);
    }

    [Fact]
    public void OthersAndMachinesDoNotRun()
    {
        // Another player's units by night walk as ever.
        Assert.Equal(Walked(learn: false, Midnight, Settlers, "spearman"), Walked(learn: true, Midnight, Settlers, "spearman"));
        // Their siege machines do not run.
        Assert.Equal(Walked(learn: false, Midnight, unit: "catapult"), Walked(learn: true, Midnight, unit: "catapult"));
    }

    [Fact]
    public void UndergroundCountsWithDayAndNightOff()
    {
        var sim = Flat(learn: true, minute: null);
        int open = sim.SpawnUnit(Kage, "kunoichi", 20, Lane, Stand);
        int roofed = sim.SpawnUnit(Kage, "kunoichi", 40, Lane, Stand);
        sim.World.Set(40, Stand + 3, Lane, BlockType.Stone); // a roof of rock over it
        sim.Run(1);
        Assert.False(sim.Combat.NightRunning(sim.Units.IndexOf(open)));
        Assert.True(sim.Combat.NightRunning(sim.Units.IndexOf(roofed)));
        Assert.Equal(33, sim.Combat.NightRunOf(sim.Units.IndexOf(roofed)));
        Assert.True(sim.Combat.OutOfDaylight(40, Stand, Lane));
        Assert.False(sim.Combat.OutOfDaylight(20, Stand, Lane));
    }

    [Fact]
    public void NightRunnersMatchesAreTheSameEveryTime()
    {
        ulong Run()
        {
            var sim = Flat(learn: true, Midnight);
            sim.Map.Starts.Add(new StartArea(Kage, 20, Stand, 40));
            sim.Map.Starts.Add(new StartArea(Settlers, 70, Stand, 40));
            sim.SpawnStartingUnits(12);
            int s = sim.SpawnUnit(Kage, "shinobi", 10, Lane, Stand);
            sim.Schedule(0, new MoveCommand(Kage, new[] { s }, 70, Lane, Stand));
            sim.Run(20 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }
}
