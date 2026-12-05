using Rts.Sim.AI;
using Rts.Sim.Content;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Clan Kage's Watchers in the dark (see "Watchers in the dark" in docs/rules.md): once researched, a unit of theirs that
/// is hiding (standing still with camouflage) sees half as far again, through the fog of war and for finding enemies
/// (<see cref="TechEffectType.Watchers"/>, <c>CombatSystem.Watchers.cs</c>).
/// </summary>
public class WatchersTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Kage = 0, Settlers = 1;

    private static Simulation Flat(bool learn = true, bool fog = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = fog;
        sim.SetFaction(Kage, "kage");
        if (learn) sim.Economy.Grant(Kage, sim.Content.Tech("kage_watchers"));
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    [Fact]
    public void WatchersInTheDarkIsAKageTechAfterStrikeFromTheShadows()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("kage_watchers");
        Assert.Equal("Watchers in the dark", tech.Name);
        Assert.Equal("kage", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "kage_shadow_strike");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Watchers, e.Type);
        Assert.Equal(50, e.Percent);
        Assert.Contains("kage_watchers", AiPlayer.TechOrder);
        Assert.Contains("kage_watchers", AiPlayer.HardTechOrder);

        var sim = Flat(learn: false);
        Assert.Equal(0, sim.Economy.WatchPercent(Kage));
        sim.Economy.Grant(Kage, sim.Content.Tech("kage_watchers"));
        Assert.Equal(50, sim.Economy.WatchPercent(Kage));
        Assert.Equal(0, sim.Economy.WatchPercent(Settlers)); // only the player who researched it
    }

    /// <summary>A hiding kunoichi (sight 9) sees 13.5 columns through the fog with the tech, 9 without.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AHidingKunoichiSeesFurtherThroughTheFog(bool learn)
    {
        var sim = Flat(learn);
        int id = sim.SpawnUnit(Kage, "kunoichi", 20, 20, Stand);
        sim.Run(VisionSystem.UpdateTicks + 1);
        int i = Index(sim, id);
        Assert.True(sim.Combat.Hiding(i));
        Assert.Equal(learn ? 50 : 0, sim.Combat.WatchOf(i));
        Assert.Equal(learn, sim.Combat.Watching(i));
        int reach = learn ? 13 : 9;
        Assert.Equal(Sight.Visible, sim.Vision.At(Kage, 20 + reach, 20));
        Assert.Equal(Sight.Unseen, sim.Vision.At(Kage, 21 + reach, 20));
    }

    /// <summary>A hiding kunoichi goes after a worker 12 columns off only with the tech: without it, it is out of sight.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AHidingKunoichiPicksOutAnEnemyFurtherOff(bool learn)
    {
        var sim = Flat(learn, fog: false);
        int ninja = sim.SpawnUnit(Kage, "kunoichi", 20, 40, Stand);
        int worker = sim.SpawnUnit(Settlers, "worker", 32, 40, Stand);
        sim.Run(2 * Tps);
        Assert.Equal(learn, sim.Units.Target[Index(sim, ninja)] == worker);
    }

    /// <summary>Walking, it does not hide, so it sees as far as ever; a unit without camouflage never watches.</summary>
    [Fact]
    public void OnlyHidingUnitsWatch()
    {
        var sim = Flat();
        int shinobi = sim.SpawnUnit(Kage, "shinobi", 20, 20, Stand);
        int thrower = sim.SpawnUnit(Kage, "shuriken_thrower", 20, 60, Stand);
        int rival = sim.SpawnUnit(Settlers, "kunoichi", 70, 70, Stand); // taken in test mode, without the tech
        sim.Step();
        Assert.True(sim.Combat.Watching(Index(sim, shinobi)));
        Assert.False(sim.Combat.Watching(Index(sim, thrower)));
        Assert.True(sim.Combat.Hiding(Index(sim, rival)));
        Assert.False(sim.Combat.Watching(Index(sim, rival)));
        sim.Schedule(sim.Tick, new MoveCommand(Kage, new[] { shinobi }, 90, 20, Stand));
        sim.Step();
        Assert.False(sim.Combat.Hiding(Index(sim, shinobi)));
        Assert.Equal(0, sim.Combat.WatchOf(Index(sim, shinobi)));
    }

    [Fact]
    public void TheWatchNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"watchers\", \"percent\": 50", "\"type\": \"watchers\", \"percent\": 0");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'kage_watchers', effect 1:", e.Message);
    }
}
