using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Deepfolk's Hive larder (see "Hive larder" in docs/rules.md): once researched, a unit of theirs that dies in a
/// fight gives back half the food one of it cost into their storage nearest where it fell
/// (<see cref="TechEffectType.Larder"/>, <c>CombatSystem.Larder.cs</c>).
/// </summary>
public class LarderTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Hive = 0;
    private const int Foes = 1;

    private static Simulation Flat(bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        sim.SetFaction(Hive, "deepfolk");
        if (learn) sim.Economy.Grant(Hive, sim.Content.Tech("deep_larder"));
        return sim;
    }

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new System.InvalidOperationException($"{def} does not fit");

    [Fact]
    public void HiveLarderIsADeepfolkTechAfterBroodWarrens()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, Ground)).Content;
        var tech = db.Tech("deep_larder");
        Assert.Equal("Hive larder", tech.Name);
        Assert.Equal("deepfolk", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "deep_warrens");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Larder, e.Type);
        Assert.Equal(25, e.Percent); // a quarter (half before issue #324)
    }

    /// <summary>
    /// A nearly dead unit of the hive's of the given type, holding its ground, is cut down by an enemy spearman, with a
    /// storehouse of the hive's near and one far. Returns the food in each storehouse after, and what the larder counted.
    /// </summary>
    private static (int Near, int Far, long Eaten, long Food) Fall(bool learn, string unit, int owner = Hive)
    {
        var sim = Flat(learn);
        var near = Place(sim, owner, "storehouse", 30, 40);
        var far = Place(sim, owner, "storehouse", 80, 80);
        int victim = sim.SpawnUnit(owner, unit, 40, 40, Stand);
        sim.Schedule(0, new StanceCommand(owner, new[] { victim }, UnitStance.Hold));
        int foe = sim.SpawnUnit(Foes, "spearman", 40, 38, Stand);
        sim.Step();
        int nearStart = near.Stock[(int)Good.Food], farStart = far.Stock[(int)Good.Food];
        sim.Units.Hp[sim.Units.IndexOf(victim)] = 1;
        sim.Schedule(sim.Tick, new AttackCommand(Foes, new[] { foe }, victim));
        for (int t = 0; t < 10 * Tps && sim.Units.IndexOf(victim) >= 0; t++) sim.Step();
        Assert.True(sim.Units.IndexOf(victim) < 0, "the victim did not die");
        return (near.Stock[(int)Good.Food] - nearStart, far.Stock[(int)Good.Food] - farStart, sim.Combat.LarderEaten, sim.Combat.LarderFood);
    }

    [Fact]
    public void AFallenSkitterlingGivesBackHalfItsShareOfTheBatchFood()
    {
        // A batch of 4 skitterlings costs 140 food: 35 each, so a quarter, 8 (rounded down), comes back, into the storehouse nearest the body.
        var (none, _, noneEaten, _) = Fall(learn: false, "skitterling");
        Assert.Equal(0, none);
        Assert.Equal(0, noneEaten);
        var (near, far, eaten, food) = Fall(learn: true, "skitterling");
        Assert.Equal(8, near);
        Assert.Equal(0, far);
        Assert.Equal(1, eaten);
        Assert.Equal(8, food);
    }

    [Fact]
    public void WorkersAndBurrowersGiveBackAQuarterOfTheirFood()
    {
        Assert.Equal(7, Fall(learn: true, "worker").Near); // 30 food
        Assert.Equal(10, Fall(learn: true, "burrower").Near); // 40 food, a batch of one
    }

    [Fact]
    public void AnotherPlayersDeadGiveBackNothing()
    {
        // The tech is the hive's (player 0); player 2 lacks it.
        var (near, _, eaten, _) = Fall(learn: true, "skitterling", owner: 2);
        Assert.Equal(0, near);
        Assert.Equal(0, eaten);
    }

    [Fact]
    public void NothingComesBackForAMachineOrWithoutAStorehouse()
    {
        var sim = Flat();
        int ram = sim.SpawnUnit(Hive, "battering_ram", 40, 40, Stand);
        int skitter = sim.SpawnUnit(Hive, "skitterling", 44, 40, Stand);
        int foe = sim.SpawnUnit(Foes, "skitterling", 48, 40, Stand);
        sim.Step();
        int r = sim.Units.IndexOf(ram), s = sim.Units.IndexOf(skitter), f = sim.Units.IndexOf(foe);
        Assert.Equal(0, sim.Combat.LarderOf(r)); // nothing in a ram to eat
        Assert.Equal(8, sim.Combat.LarderOf(s));
        Assert.Equal(0, sim.Combat.LarderOf(f)); // the foe has no larder
        Assert.Equal(0, sim.Combat.LarderOf(-1));

        // With no storehouse standing, the food has nowhere to go.
        sim.Units.Hp[s] = 1;
        int killer = sim.SpawnUnit(Foes, "spearman", 44, 38, Stand);
        sim.Step();
        sim.Schedule(sim.Tick, new AttackCommand(Foes, new[] { killer }, skitter));
        for (int t = 0; t < 10 * Tps && sim.Units.IndexOf(skitter) >= 0; t++) sim.Step();
        Assert.True(sim.Units.IndexOf(skitter) < 0);
        Assert.Equal(0, sim.Combat.LarderEaten);
    }

    [Fact]
    public void TheLarderNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"larder\", \"percent\": 25", "\"type\": \"larder\", \"percent\": 0");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'deep_larder', effect 1:", e.Message);
    }
}
