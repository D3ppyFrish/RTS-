using System;
using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Sacking a town (see "Sacking a town" in docs/rules.md): torches put to undefended timber buildings
/// (<c>CombatSystem.Torches.cs</c>) and an army spreading out over a town whose defence is broken (<c>ArmySystem.Sack.cs</c>).
/// </summary>
public class SackTests
{
    private const int Ground = 3;
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Us = 0, Them = 1;

    private static Simulation Flat(int size = 96, Weather? weather = null)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = false;
        if (weather is { } w)
        {
            sim.DayNight = true;
            sim.Conditions.SetWeather(w, 2L * Conditions.DayTicks, w);
        }
        return sim;
    }

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    private static int[] Band(Simulation sim, int owner, int count, int x, int z, string def = "spearman") =>
        Enumerable.Range(0, count).Select(k => sim.SpawnUnit(owner, def, x + k % 6, z + k / 6, Stand)).ToArray();

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    private static bool Hurt(Building b) => b.Health < b.MaxHealth;

    [Fact]
    public void ABlowOnAnUndefendedTimberBuildingSetsItAlightAndItBurnsDownOnItsOwn()
    {
        var sim = Flat();
        var house = Place(sim, Them, "house", 40, 40);
        Assert.True(CombatSystem.Burnable(house));
        var band = Band(sim, Us, 2, 36, 46);
        sim.Schedule(0, new AttackBuildingCommand(Us, band, house.Id));
        RunUntil(sim, () => house.Ablaze > 0, 30 * Tps, "the house is set alight");
        Assert.Equal(Us, house.AblazeBy);
        Assert.Equal(1, sim.Combat.TorchesLit);
        // The soldiers walk off: the fire burns on and brings the house down by itself.
        sim.Schedule(sim.Tick, new MoveCommand(Us, band, 10, 80));
        RunUntil(sim, () => sim.Buildings.Get(house.Id) == null, CombatSystem.BurnSeconds * Tps, "the house burns down");
    }

    [Fact]
    public void AFireLeftAloneBurnsOutAfterItsTimeAndScorchesAShareASecond()
    {
        var sim = Flat();
        var hall = Place(sim, Them, "town_hall", 40, 40); // twice as sturdy: it outlasts one fire
        var band = Band(sim, Us, 1, 36, 52);
        sim.Schedule(0, new AttackBuildingCommand(Us, band, hall.Id));
        RunUntil(sim, () => hall.Ablaze > 0, 30 * Tps, "the hall is set alight");
        sim.Schedule(sim.Tick, new MoveCommand(Us, band, 10, 90));
        sim.Step();
        int before = hall.Health;
        for (int t = 0; t < 5 * Tps; t++) sim.Step();
        int burnt = before - hall.Health;
        Assert.Equal(CombatSystem.BurnMost, CombatSystem.BurnDamage(hall));
        Assert.InRange(burnt, 4 * CombatSystem.BurnMost, 6 * CombatSystem.BurnMost + 60);
        RunUntil(sim, () => hall.Ablaze == 0, CombatSystem.BurnSeconds * Tps, $"the fire burns out ({hall.Ablaze} left, lit {sim.Combat.TorchesLit}, spread {sim.Combat.FiresSpread}, by {hall.AblazeBy}, unit at {sim.Units.X[0]},{sim.Units.Z[0]} target {sim.Units.TargetBuilding[0]})");
        Assert.NotNull(sim.Buildings.Get(hall.Id));
        Assert.Equal(-1, hall.AblazeBy);
        int after = hall.Health;
        for (int t = 0; t < 5 * Tps; t++) sim.Step();
        Assert.Equal(after, hall.Health); // out: no more burning
    }

    [Fact]
    public void NoTorchTakesWhileADefenderStandsNearOrOnStone()
    {
        var sim = Flat();
        var house = Place(sim, Them, "house", 40, 40);
        var tower = Place(sim, Them, "stone_tower", 70, 40);
        Assert.False(CombatSystem.Burnable(tower));
        // A defender of theirs within reach of the house, too far to see our men and walk over at once.
        int guard = sim.SpawnUnit(Them, "spearman", 40, 30, Stand);
        Assert.True(sim.Combat.Defended(house));
        var band = Band(sim, Us, 2, 38, 48);
        var masons = Band(sim, Us, 2, 66, 46);
        sim.Schedule(0, new AttackBuildingCommand(Us, band, house.Id));
        sim.Schedule(0, new AttackBuildingCommand(Us, masons, tower.Id));
        RunUntil(sim, () => Hurt(house) && Hurt(tower), 30 * Tps, "both are struck");
        Assert.Equal(0, house.Ablaze);
        Assert.Equal(0, tower.Ablaze);
        Assert.Equal(0, sim.Combat.TorchesLit);
        Assert.True(sim.Units.Exists(guard));
    }

    [Fact]
    public void NoTorchTakesInTheRainNorByAWell()
    {
        var wet = Flat(weather: Weather.Rain);
        var house = Place(wet, Them, "house", 40, 40);
        wet.Schedule(0, new AttackBuildingCommand(Us, Band(wet, Us, 2, 38, 48), house.Id));
        RunUntil(wet, () => Hurt(house), 30 * Tps, "the house is struck in the rain");
        for (int t = 0; t < 3 * Tps; t++) wet.Step();
        Assert.Equal(0, house.Ablaze);

        var dry = Flat();
        var by = Place(dry, Them, "house", 40, 40);
        Place(dry, Them, "well", 46, 40);
        Assert.False(dry.Combat.Torchable(Us, by));
        dry.Schedule(0, new AttackBuildingCommand(Us, Band(dry, Us, 2, 38, 48), by.Id));
        RunUntil(dry, () => Hurt(by), 30 * Tps, "the house by the well is struck");
        for (int t = 0; t < 3 * Tps; t++) dry.Step();
        Assert.Equal(0, by.Ablaze);
    }

    [Fact]
    public void FireLeapsToTimberBuildingsBesideIt()
    {
        var sim = Flat();
        var first = Place(sim, Them, "house", 40, 40);
        var next = Place(sim, Them, "house", first.MaxX + 2, 40); // a column between them
        var band = Band(sim, Us, 1, 36, 48);
        sim.Schedule(0, new AttackBuildingCommand(Us, band, first.Id));
        RunUntil(sim, () => first.Ablaze > 0, 30 * Tps, "the first house is set alight");
        sim.Schedule(sim.Tick, new MoveCommand(Us, band, 10, 90));
        RunUntil(sim, () => next.Ablaze > 0, CombatSystem.BurnSeconds * Tps, "the fire leaps to the next house");
        Assert.Equal(Us, next.AblazeBy);
        Assert.True(sim.Combat.FiresSpread >= 1);
    }

    [Fact]
    public void ABigArmySackingAnUndefendedTownSpreadsOverItsBuildingsWhileTheHallStillStands()
    {
        var sim = Flat(128);
        var hall = Place(sim, Them, "town_hall", 60, 60);
        var houses = new[] { Place(sim, Them, "house", 76, 60), Place(sim, Them, "house", 60, 76), Place(sim, Them, "house", 44, 62) };
        var men = Band(sim, Us, 30, 60, 90);
        sim.Schedule(0, new ArmyCommand(Us, men, 0));
        sim.Step();
        var army = Assert.Single(sim.Armies.All.Where(a => a.Owner == Us));
        sim.Schedule(sim.Tick, new ArmyGoalCommand(Us, army.Id, ArmyGoal.AttackTown, 64, 64));
        bool spread = false;
        RunUntil(sim, () =>
        {
            if (sim.Buildings.Get(hall.Id) == null) return true;
            spread |= houses.Any(h => sim.Units.TargetBuilding.Take(sim.Units.Count).Count(t => t == h.Id) > 0);
            return spread;
        }, 120 * Tps, "soldiers go for the houses");
        Assert.True(spread, "the army spread out before the hall fell");
        Assert.NotNull(sim.Buildings.Get(hall.Id));
        Assert.True(sim.Armies.SackSent > 0);
        // The hall keeps its share.
        Assert.True(sim.Units.TargetBuilding.Take(sim.Units.Count).Count(t => t == hall.Id) >= ArmySystem.SackHall);
        RunUntil(sim, () => sim.Buildings.Get(hall.Id) == null && houses.All(h => sim.Buildings.Get(h.Id) == null), 240 * Tps, "the town falls");
    }

    [Fact]
    public void ASmallArmyOrADefendedTownKeepsToTheOneBuilding()
    {
        var sim = Flat(128);
        var hall = Place(sim, Them, "town_hall", 60, 60);
        var house = Place(sim, Them, "house", 76, 60);
        var men = Band(sim, Us, ArmySystem.SackHall, 60, 90);
        sim.Schedule(0, new ArmyCommand(Us, men, 0));
        sim.Step();
        var army = Assert.Single(sim.Armies.All.Where(a => a.Owner == Us));
        sim.Schedule(sim.Tick, new ArmyGoalCommand(Us, army.Id, ArmyGoal.AttackTown, 64, 64));
        RunUntil(sim, () => Hurt(hall), 120 * Tps, "the hall is struck");
        for (int t = 0; t < 10 * Tps; t++)
        {
            sim.Step();
            Assert.DoesNotContain(house.Id, sim.Units.TargetBuilding.Take(sim.Units.Count));
        }
        Assert.Equal(0, sim.Armies.SackSent);
    }
}
