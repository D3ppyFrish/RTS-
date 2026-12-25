using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The dragon: a roaming boss asleep on a hoard of gold in the hills that flies. It wakes late in the match with warning
/// to everyone, or soon after a worker steals from its hoard and then goes for the thief first; up in the air only shots
/// reach it, and enough of them at once bring it down within reach of blades; its breath sets trees alight and scorches
/// buildings; its flights set the forest under it burning. It cannot be tamed.
/// </summary>
public class DragonTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0;

    private static Simulation Flat(int x = 160, int z = 96) => TestWorlds.Sim(TestWorlds.Flat(x, 32, z, 3));
    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    [Fact]
    public void TheDragonIsAFlyingRoamingBossOfTheHills()
    {
        var db = ContentDb.Default;
        var dragon = db.Unit("dragon");
        Assert.Contains(dragon, db.WildMonsters);
        Assert.Equal((Biome.Hills, 1, 1), (dragon.Lair!.Biome, dragon.Lair.Count, dragon.Lair.Pack));
        Assert.NotNull(dragon.Lair.Rampage);
        Assert.True(dragon.Flies);
        Assert.True(dragon.Flight!.Ground > 0 && dragon.Flight.GroundedTicks > 0);
        Assert.NotNull(dragon.Boss);
        Assert.Contains(dragon.Boss!.Moves, m => m.Burns > 0);
        var d = dragon.Dragon!;
        Assert.True(d.Hoard > 0 && d.Steal > 0 && d.WarnTicks > 0);
        Assert.Same(db.Relic("dragonscale"), dragon.Lair.Rampage!.Relic);
        // Only the dragon is a dragon.
        Assert.Single(db.WildMonsters, u => u.Dragon != null);
    }

    [Fact]
    public void ADragonNeedsWingsAndARampage()
    {
        var files = ContentTests.Files();
        files["units.json"] = files["units.json"].Replace("\"flies\": { \"height\": 9,", "\"wings\": { \"height\": 9,");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.Contains("a dragon \"flies\""));
    }

    /// <summary>
    /// The dragon sleeps on its hoard. A worker of the far player's in the hoard takes gold home; the dragon wakes eight
    /// seconds later and goes for the thief's town, not the nearer one. Everyone is told.
    /// </summary>
    [Fact]
    public void StealingFromTheHoardWakesItAndItComesForTheThief()
    {
        var sim = Flat();
        var near = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 100, 40)!;
        var far = sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 10, 40)!;
        var lair = sim.Monsters.Place(sim.Content.Unit("dragon"), 140, 48)!;
        int hoard = sim.Content.Unit("dragon").Dragon!.Hoard;
        int dragon = Assert.Single(lair.Pack);
        Assert.Equal(hoard, lair.Hoard[(int)Good.Gold]);
        sim.Run(5 * Tps);
        Assert.Equal(RampageState.Asleep, lair.Rampage);
        Assert.True(lair.Sleeping && sim.Combat.IsAsleep(Index(sim, dragon)), "it sleeps on its hoard");

        int gold = far.Stock[(int)Good.Gold];
        sim.SpawnUnit(1, "worker", 134, 48);
        RunUntil(sim, () => lair.Stolen > 0, 3 * Tps, "the worker steals");
        Assert.Equal(1, lair.Thief);
        Assert.True(far.Stock[(int)Good.Gold] > gold);
        Assert.Equal(hoard - lair.Stolen, lair.Hoard[(int)Good.Gold]);
        Assert.Contains(sim.Events.All, ev => ev.Kind == GameEventKind.DragonRobbed && ev.Player == Settlers && ev.Detail == 1);
        Assert.Contains(sim.Events.All, ev => ev.Kind == GameEventKind.DragonRobbed && ev.Player == 1);

        RunUntil(sim, () => lair.Rampage == RampageState.Marching, 10 * Tps, "the dragon wakes");
        Assert.Equal((1, far.Id), (lair.RampagePlayer, lair.RampageTarget));
        _ = near;
    }

    /// <summary>A minute before its first rampage every player is told it is stirring; nothing before that.</summary>
    [Fact]
    public void EveryoneIsWarnedBeforeItWakes()
    {
        var sim = Flat();
        sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 10, 40);
        sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 60, 70);
        var lair = sim.Monsters.Place(sim.Content.Unit("dragon"), 140, 48)!;
        var d = sim.Content.Unit("dragon");
        int first = d.Lair!.Rampage!.FirstTicks, warn = d.Dragon!.WarnTicks;
        sim.Run(first - warn - 2 * Tps);
        Assert.DoesNotContain(sim.Events.All, ev => ev.Kind == GameEventKind.DragonStirs);
        sim.Run(3 * Tps);
        Assert.Contains(sim.Events.All, ev => ev.Kind == GameEventKind.DragonStirs && ev.Player == Settlers && ev.Detail >= 55);
        Assert.Contains(sim.Events.All, ev => ev.Kind == GameEventKind.DragonStirs && ev.Player == 1);
        Assert.Equal(RampageState.Asleep, lair.Rampage);
        RunUntil(sim, () => lair.Rampage == RampageState.Marching, warn + 2 * Tps, "the dragon sets out");
    }

    /// <summary>
    /// Nobody robbed it: it is drawn to gold, so it flies past the nearer town for the one with the most gold in store.
    /// </summary>
    [Fact]
    public void ItGoesForTheRichestTown()
    {
        var sim = Flat();
        var far = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 10, 40)!;
        var near = sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 100, 50)!;
        far.Stock[(int)Good.Gold] = 300;
        near.Stock[(int)Good.Gold] = 100;
        var lair = sim.Monsters.Place(sim.Content.Unit("dragon"), 140, 48)!;
        sim.Monsters.Rouse(lair);
        RunUntil(sim, () => lair.Rampage == RampageState.Marching, 20 * Tps, "the dragon sets out");
        Assert.Equal(far.Id, lair.RampageTarget);
        Assert.Equal(Settlers, lair.RampagePlayer);
    }

    /// <summary>
    /// Flying over a line of spearmen it takes nothing; flying over a line of archers it is shot down, crashes to the
    /// ground and is held there, then climbs away again.
    /// </summary>
    [Fact]
    public void ArchersBringItDownWhereBladesCanReachIt()
    {
        (int Hp, bool Grounded, Simulation Sim, int Id) Over(string troop, int count)
        {
            var sim = Flat(128, 128);
            for (int k = 0; k < count; k++) sim.SpawnUnit(Settlers, troop, 56 + (k % 6) * 2, 50 + (k / 6) * 2);
            int dragon = sim.SpawnUnit(Simulation.WildPlayer, "dragon", 61, 10);
            sim.Units.Y[Index(sim, dragon)] = 12;
            sim.Schedule(sim.Tick, new MoveCommand(Simulation.WildPlayer, new[] { dragon }, 61, 120));
            bool grounded = false;
            for (int t = 0; t < 20 * Tps && !grounded; t++)
            {
                sim.Step();
                grounded = sim.Combat.Grounded(Index(sim, dragon));
            }
            return (sim.Units.Hp[Index(sim, dragon)], grounded, sim, dragon);
        }
        int max = ContentDb.Default.Unit("dragon").MaxHp;
        var spears = Over("spearman", 12);
        Assert.Equal(max, spears.Hp);
        Assert.False(spears.Grounded);

        var (hp, grounded, sim, id) = Over("archer", 24);
        Assert.True(hp < max);
        Assert.True(grounded, "the archers bring it down");
        Assert.Equal(1, sim.Combat.Groundings);
        Assert.Contains(sim.Events.All, ev => ev.Kind == GameEventKind.DragonGrounded && ev.Player == Settlers);
        // Down on the ground, in reach of blades.
        RunUntil(sim, () => !sim.Movement.Aloft(Index(sim, id)), 2 * Tps, "it crashes down");
        Assert.True(sim.Combat.Grounded(Index(sim, id)));
        // It climbs away once it is let go.
        RunUntil(sim, () => !sim.Combat.Grounded(Index(sim, id)), 10 * Tps, "it is let go");
        RunUntil(sim, () => sim.Movement.Aloft(Index(sim, id)) || Index(sim, id) < 0, 6 * Tps, "it climbs away");
    }

    /// <summary>Its breath, landing on a soldier by a wood and a house, sets the trees alight and scorches the house.</summary>
    [Fact]
    public void ItsBreathSetsTreesAlightAndScorchesBuildings()
    {
        var sim = Flat();
        var house = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("house"), 60, 40)!;
        for (int dz = 0; dz < 4; dz++) TestWorlds.Tree(sim.World, 57, 44 + dz * 2, 4);
        int spear = sim.SpawnUnit(Settlers, "spearman", 59, 44);
        sim.Units.Stance[Index(sim, spear)] = UnitStance.Hold;
        int dragon = sim.SpawnUnit(Simulation.WildPlayer, "dragon", 59, 50);
        sim.Schedule(sim.Tick, new AttackCommand(Simulation.WildPlayer, new[] { dragon }, spear));
        int health = house.Health;
        RunUntil(sim, () => sim.Combat.BossMoves > 0, 15 * Tps, "the dragon breathes fire");
        Assert.True(sim.Fire.Count > 0, "the trees catch");
        Assert.True(house.Health < health, "the house is scorched");
        Assert.True(sim.Combat.BuildingsBurned > 0);
    }

    /// <summary>
    /// Its breath burning down a torch goes on to scorch the house beside it (a match once stopped here: the burnt torch
    /// was taken off the list of buildings being scorched).
    /// </summary>
    [Fact]
    public void ItsBreathBurnsDownATorchAndScorchesTheHouseBesideItAsWell()
    {
        var sim = Flat();
        var weak = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("torch"), 58, 41)!;
        var next = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("house"), 62, 40)!;
        int spear = sim.SpawnUnit(Settlers, "spearman", 59, 44);
        sim.Units.Stance[Index(sim, spear)] = UnitStance.Hold;
        int dragon = sim.SpawnUnit(Simulation.WildPlayer, "dragon", 59, 50);
        sim.Schedule(sim.Tick, new AttackCommand(Simulation.WildPlayer, new[] { dragon }, spear));
        int health = next.Health;
        RunUntil(sim, () => sim.Combat.BossMoves > 0, 15 * Tps, "the dragon breathes fire");
        Assert.Null(sim.Buildings.Get(weak.Id));
        Assert.True(next.Health < health, "the house is scorched too");
    }

    /// <summary>Out on a rampage over a forest it sets the trees under it alight.</summary>
    [Fact]
    public void ItsFlightsSetTheForestsBurning()
    {
        var sim = Flat();
        sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 10, 40);
        for (int x = 30; x < 120; x += 3)
        for (int z = 38; z < 60; z += 3) TestWorlds.Tree(sim.World, x, z, 4);
        var lair = sim.Monsters.Place(sim.Content.Unit("dragon"), 140, 48)!;
        sim.Monsters.Rouse(lair);
        RunUntil(sim, () => lair.Rampage == RampageState.Marching, 12 * Tps, "the dragon sets out");
        RunUntil(sim, () => sim.Monsters.DragonScorched > 0, 40 * Tps, "it scorches the forest");
        Assert.True(sim.Fire.Count > 0);
    }

    /// <summary>Orcs who kill it cannot keep it: they take the reward and what is left of the hoard.</summary>
    [Fact]
    public void ItCannotBeTamed()
    {
        const int Orcs = 1;
        var sim = Flat();
        Assert.True(sim.Economy.Faction(Orcs).TamesMonsters);
        var hall = sim.Economy.PlaceFinished(Orcs, sim.Content.Building("town_hall"), 100, 40)!;
        var lair = sim.Monsters.Place(sim.Content.Unit("dragon"), 140, 48)!;
        int dragon = Assert.Single(lair.Pack);
        int i = Index(sim, dragon);
        sim.Units.Hp[i] = 5;
        int orc = sim.SpawnUnit(Orcs, "spearman", 140, 46);
        int gold = hall.Stock[(int)Good.Gold];
        sim.Schedule(sim.Tick, new AttackCommand(Orcs, new[] { orc }, dragon));
        RunUntil(sim, () => lair.Cleared, 20 * Tps, "the orc kills it");
        Assert.Equal(Orcs, lair.ClearedBy);
        Assert.True(hall.Stock[(int)Good.Gold] >= gold + sim.Content.Unit("dragon").Dragon!.Hoard);
    }
}
