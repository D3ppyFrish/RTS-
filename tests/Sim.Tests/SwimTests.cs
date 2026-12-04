using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Reptilians' Swift swimmers (see "Swift swimmers" in docs/rules.md): once researched, their amphibious units moving
/// with their feet in the water go a third faster (<see cref="TechEffectType.Swim"/>, <c>CombatSystem.Swim.cs</c>).
/// </summary>
public class SwimTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4 (in the water at 3)
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Brood = 0, Rival = 1;
    private const int Lane = 30;

    private static Simulation Flat(bool learn, bool water = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 64, Ground));
        sim.Fog = false;
        sim.DayNight = false; // never night, so the brood is never chilled
        sim.SetFaction(Brood, "reptilians");
        if (water)
            for (int z = Lane - 4; z <= Lane + 4; z++)
            for (int x = 0; x < 96; x++)
                sim.World.Set(x, Ground, z, BlockType.Water); // a river along the lane
        if (learn) sim.Economy.Grant(Brood, sim.Content.Tech("reptile_swift_swimmers"));
        return sim;
    }

    /// <summary>How far (whole columns) a unit of this type goes east along the lane in two seconds.</summary>
    private static int Walked(bool learn, bool water = true, int player = Brood, string unit = "scale_guard")
    {
        var sim = Flat(learn, water);
        int y = water ? Ground : Stand;
        int id = sim.SpawnUnit(player, unit, 8, Lane, y);
        sim.Schedule(0, new MoveCommand(player, new[] { id }, 90, Lane, y));
        sim.Run(2 * Tps);
        return sim.Units.X[sim.Units.IndexOf(id)].FloorToInt() - 8;
    }

    [Fact]
    public void SwiftSwimmersIsAReptilianTechAfterLurkersStrike()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("reptile_swift_swimmers");
        Assert.Equal("Swift swimmers", tech.Name);
        Assert.Equal("reptilians", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "reptile_lurkers");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Swim, e.Type);
        Assert.Equal(33, e.Percent);
        Assert.Contains("reptile_swift_swimmers", AiPlayer.TechOrder);
        Assert.Contains("reptile_swift_swimmers", AiPlayer.HardTechOrder);

        var sim = Flat(learn: false);
        Assert.Equal(0, sim.Economy.SwimPercent(Brood));
        sim.Economy.Grant(Brood, sim.Content.Tech("reptile_swift_swimmers"));
        Assert.Equal(33, sim.Economy.SwimPercent(Brood));
        Assert.Equal(0, sim.Economy.SwimPercent(Rival)); // only the player who researched it
    }

    [Fact]
    public void InTheWaterTheBroodGoesAThirdFaster()
    {
        int plain = Walked(learn: false), swimming = Walked(learn: true);
        Assert.True(plain >= 6, $"walked {plain}");
        Assert.InRange(swimming, plain * 125 / 100, plain * 140 / 100 + 1);
        // Raptor riders and blowpipers swim too.
        Assert.True(Walked(learn: true, unit: "blowpiper") > Walked(learn: false, unit: "blowpiper"));
        Assert.True(Walked(learn: true, unit: "raptor_rider") > Walked(learn: false, unit: "raptor_rider"));
    }

    [Fact]
    public void OnDryGroundTheyWalkAsEver()
    {
        Assert.Equal(Walked(learn: false, water: false), Walked(learn: true, water: false));
    }

    [Fact]
    public void OthersDoNotSwim()
    {
        // Another player's spearmen wade as ever.
        Assert.Equal(Walked(learn: false, player: Rival, unit: "spearman"), Walked(learn: true, player: Rival, unit: "spearman"));
        // Their own workers are not amphibious.
        Assert.Equal(Walked(learn: false, unit: "worker"), Walked(learn: true, unit: "worker"));
    }

    [Fact]
    public void SwimOfIsWorkedOutFromWhereTheUnitStands()
    {
        var sim = Flat(learn: true);
        int wet = sim.SpawnUnit(Brood, "scale_guard", 20, Lane, Ground);
        int dry = sim.SpawnUnit(Brood, "scale_guard", 20, Lane + 10, Stand);
        int rival = sim.SpawnUnit(Rival, "spearman", 30, Lane, Ground);
        sim.Step();
        Assert.Equal(33, sim.Combat.SwimOf(sim.Units.IndexOf(wet)));
        Assert.True(sim.Combat.Swimming(sim.Units.IndexOf(wet)));
        Assert.Equal(0, sim.Combat.SwimOf(sim.Units.IndexOf(dry)));
        Assert.Equal(0, sim.Combat.SwimOf(sim.Units.IndexOf(rival)));
        Assert.Equal(0, sim.Combat.SwimOf(-1));
    }

    [Fact]
    public void TheSwimNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"swim\", \"percent\": 33", "\"type\": \"swim\", \"percent\": 150");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'reptile_swift_swimmers', effect 1:", e.Message);
    }

    [Fact]
    public void SwiftSwimmersMatchesAreTheSameEveryTime()
    {
        ulong Run()
        {
            var sim = Flat(learn: true);
            sim.Map.Starts.Add(new StartArea(Brood, 20, Stand, 50));
            sim.Map.Starts.Add(new StartArea(Rival, 70, Stand, 50));
            sim.SpawnStartingUnits(12);
            int s = sim.SpawnUnit(Brood, "scale_guard", 10, Lane, Ground);
            sim.Schedule(0, new MoveCommand(Brood, new[] { s }, 70, Lane, Ground));
            sim.Run(20 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }
}
