using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Settlers' Hearth and home (see "Hearth and home" in docs/rules.md): once researched, a unit of theirs within 10
/// columns of one of their finished town halls or houses takes 25% less from every hit
/// (<see cref="TechEffectType.Hearth"/>, <c>CombatSystem.Hearth.cs</c>).
/// </summary>
public class HearthTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0, Rival = 1;

    /// <summary>A flat world with the Settlers' town hall at (10, 30), and Hearth and home if <paramref name="learn"/>.</summary>
    private static (Simulation Sim, Building? Hall) Town(bool learn, bool hall = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.Fog = false;
        sim.SetFaction(Settlers, "settlers");
        var h = hall ? sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 10, 30) : null;
        if (learn) sim.Economy.Grant(Settlers, sim.Content.Tech("settler_hearth"));
        return (sim, h);
    }

    private static int Spawn(Simulation sim, int owner, string unit, int x, int z)
    {
        int id = sim.SpawnUnit(owner, unit, x, z);
        sim.Step();
        return sim.Units.IndexOf(id);
    }

    [Fact]
    public void HearthAndHomeIsASettlersTech()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("settler_hearth");
        Assert.Equal("Hearth and home", tech.Name);
        Assert.Equal("settlers", tech.Faction?.Id);
        Assert.Contains(db.Tech("settler_bell"), tech.Requires);
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Hearth, e.Type);
        Assert.Equal((10, 25), (e.Radius, e.Percent));
        Assert.Contains("settler_hearth", AiPlayer.TechOrder);
        Assert.Contains("settler_hearth", AiPlayer.HardTechOrder);

        var (sim, _) = Town(learn: false);
        Assert.Null(sim.Economy.Hearth(Settlers));
        sim.Economy.Grant(Settlers, sim.Content.Tech("settler_hearth"));
        Assert.Equal(25, sim.Economy.Hearth(Settlers)!.Percent);
        Assert.Null(sim.Economy.Hearth(Rival)); // only the player who researched it
    }

    [Fact]
    public void TheHearthIsWorkedOutFromWhereTheUnitStands()
    {
        var (sim, hall) = Town(learn: true);
        int edge = hall!.MaxX;
        int near = Spawn(sim, Settlers, "spearman", edge + 10, hall.Z); // ten columns from the hall
        int far = Spawn(sim, Settlers, "spearman", edge + 11, hall.Z); // eleven
        int foe = Spawn(sim, Rival, "spearman", edge + 5, hall.Z);
        int catapult = Spawn(sim, Settlers, "catapult", edge + 4, hall.Z + 2);
        Assert.Equal(25, sim.Combat.HearthOf(near));
        Assert.True(sim.Combat.AtHearth(near));
        Assert.False(sim.Combat.AtHearth(far));
        Assert.False(sim.Combat.AtHearth(foe)); // another player's unit by the same hall
        Assert.False(sim.Combat.AtHearth(catapult)); // machines gain nothing

        // A house is a home too, and the rival's own hall is no hearth of theirs.
        Assert.NotNull(sim.Economy.PlaceFinished(Settlers, sim.Content.Building("house"), edge + 14, hall.Z));
        Assert.True(sim.Combat.AtHearth(far));
        Assert.NotNull(sim.Economy.PlaceFinished(Rival, sim.Content.Building("town_hall"), 40, 50));
        Assert.False(sim.Combat.AtHearth(Spawn(sim, Settlers, "spearman", 40, 47)));

        var (plain, plainHall) = Town(learn: false);
        Assert.False(plain.Combat.AtHearth(Spawn(plain, Settlers, "spearman", plainHall!.MaxX + 2, plainHall.Z)));
    }

    /// <summary>Hit points a rival spearman takes off a settler spearman holding its ground in a few seconds, and the hits turned.</summary>
    private static (int Dealt, long HearthHits) Fight(bool learn, bool hall)
    {
        var (sim, _) = Town(learn, hall);
        int x = 24, z = 30; // a few columns east of the hall
        int guardId = sim.SpawnUnit(Settlers, "spearman", x, z);
        sim.Schedule(0, new StanceCommand(Settlers, new[] { guardId }, UnitStance.Hold));
        int foeId = sim.SpawnUnit(Rival, "spearman", x + 1, z);
        sim.Step();
        int g = sim.Units.IndexOf(guardId);
        sim.Units.Hp[g] = 10_000; // it outlasts the test, so every blow counts
        sim.Units.Morale[g] = 1000;
        int f = sim.Units.IndexOf(foeId);
        sim.Units.Hp[f] = 10_000;
        sim.Units.Morale[f] = 1000;
        sim.Schedule(sim.Tick, new AttackCommand(Rival, new[] { foeId }, guardId));
        sim.Run(6 * Tps);
        return (10_000 - sim.Units.Hp[sim.Units.IndexOf(guardId)], sim.Combat.HearthHits);
    }

    [Fact]
    public void AUnitByItsHomeTakesAQuarterLess()
    {
        var (plain, none) = Fight(learn: false, hall: true);
        var (home, hits) = Fight(learn: true, hall: true);
        Assert.Equal(0, none);
        Assert.True(hits > 0);
        Assert.True(plain > 0);
        Assert.True(home < plain * 85 / 100, $"home {home}, plain {plain}");
        Assert.True(home > plain * 60 / 100, $"home {home}, plain {plain}");

        // Away from any home it takes as much as anyone.
        var (awayPlain, _) = Fight(learn: false, hall: false);
        var (away, awayHits) = Fight(learn: true, hall: false);
        Assert.Equal(0, awayHits);
        Assert.Equal(awayPlain, away);
    }

    [Fact]
    public void TheHearthNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"hearth\", \"radius\": 10, \"percent\": 25", "\"type\": \"hearth\", \"radius\": 10, \"percent\": 80");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'settler_hearth', effect 1:", e.Message);
    }

    [Fact]
    public void HearthMatchesAreTheSameEveryTime()
    {
        ulong Run()
        {
            var (sim, _) = Town(learn: true);
            sim.Map.Starts.Add(new StartArea(Settlers, 20, Stand, 40));
            sim.Map.Starts.Add(new StartArea(Rival, 44, Stand, 40));
            sim.SpawnStartingUnits(12);
            sim.Run(20 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }
}
