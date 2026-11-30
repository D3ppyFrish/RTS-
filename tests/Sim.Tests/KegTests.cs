using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The goblins' gadget (the design doc's "cheap gadgets" from the goblin city-state): the goblin keg bomber, hired at
/// the goblins' town by its holder. It goes only at buildings, and its first blow lights its keg: it blows up there,
/// blasting the enemy buildings and units round it, blowing a crater, and dying with it.
/// </summary>
public class KegTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Base = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat() => TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static void Run(Simulation sim, int seconds)
    {
        for (int t = 0; t < seconds * Tps; t++) sim.Step();
    }

    private static bool Solid(Simulation sim, int x, int y, int z) => BlockInfo.IsSolid(sim.World.Get(x, y, z));

    /// <summary>Solid blocks in the box from (x0, y0, z0) to (x1, y1, z1).</summary>
    private static int SolidIn(Simulation sim, int x0, int y0, int z0, int x1, int y1, int z1)
    {
        int n = 0;
        for (int y = y0; y <= y1; y++)
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
            if (Solid(sim, x, y, z)) n++;
        return n;
    }

    [Fact]
    public void TheKegBomberIsAGoblinMercenarySapperCarryingAKeg()
    {
        var content = ContentDb.Default;
        var bomber = content.Unit("goblin_bomber");
        Assert.Equal(UnitRole.Sapper, bomber.Role);
        Assert.Equal("goblins", bomber.HiredFrom?.Id);
        Assert.Contains(bomber, content.CityStates.Single(c => c.Id == "goblins").Mercenaries);
        Assert.NotNull(bomber.Keg);
        Assert.True(bomber.BuildingsOnly && !bomber.Ram && !bomber.Machine && !bomber.IsRanged);
        Assert.Equal(150, bomber.Keg!.Damage);
        Assert.Equal(Fix64.FromInt(3), bomber.Keg.Radius);
        Assert.Equal(2, bomber.Keg.Crater);
        Assert.Contains(bomber.Cost, c => c.Good == Good.Gold);
        // Cheap: less than a cutthroat in food, and nothing else carries a keg.
        Assert.True(bomber.Cost.Single(c => c.Good == Good.Food).Amount < content.Unit("goblin_cutthroat").Cost.Single(c => c.Good == Good.Food).Amount);
        Assert.All(content.Units.Where(u => u.Id != "goblin_bomber"), u => Assert.Null(u.Keg));
    }

    [Fact]
    public void ABomberNeverGoesAtUnitsEvenWhenOrderedTo()
    {
        var sim = Flat();
        int bomber = sim.SpawnUnit(0, "goblin_bomber", 20, 20);
        int foe = sim.SpawnUnit(1, "worker", 21, 20);
        sim.Units.Stance[Index(sim, foe)] = UnitStance.Hold;
        int full = sim.Units.Hp[Index(sim, foe)];
        Run(sim, 5);
        sim.Schedule(sim.Tick, new AttackCommand(0, new[] { bomber }, foe));
        Run(sim, 5);
        Assert.Equal(full, sim.Units.Hp[Index(sim, foe)]);
        Assert.True(Index(sim, bomber) >= 0);
        Assert.Equal(0, sim.Combat.KegsBlown);
    }

    [Fact]
    public void SentAtAHouseItBlowsUpTakingTheHouseAndTheEnemiesBesideItButSparingItsOwn()
    {
        var sim = Flat();
        var house = Place(sim, 1, "house", 30, 30);
        var shed = Place(sim, 1, "house", 30, 45); // far off: out of the blast
        int foe = sim.SpawnUnit(1, "spearman", 29, 33);
        int friend = sim.SpawnUnit(0, "spearman", 28, 29); // in the blast too, but out of the foe's reach
        foreach (int id in new[] { foe, friend }) sim.Units.Stance[Index(sim, id)] = UnitStance.Hold;
        int foeHp = sim.Units.Hp[Index(sim, foe)], friendHp = sim.Units.Hp[Index(sim, friend)];
        int bomber = sim.SpawnUnit(0, "goblin_bomber", 20, 31);
        int blocks = SolidIn(sim, house.X, Base, house.Z, house.MaxX, Base + house.Shape.Height, house.MaxZ);

        sim.Schedule(sim.Tick, new AttackBuildingCommand(0, new[] { bomber }, house.Id));
        for (int t = 0; t < 20 * Tps && sim.Combat.KegsBlown == 0; t++) sim.Step();
        Assert.Equal(1, sim.Combat.KegsBlown);
        Run(sim, 1);

        Assert.True(Index(sim, bomber) < 0, "the bomber goes up with its keg");
        // The house is holed: far more than one sapper's blow would knock out (a block).
        int left = SolidIn(sim, house.X, Base, house.Z, house.MaxX, Base + house.Shape.Height, house.MaxZ);
        Assert.True(blocks - left >= 5, $"{blocks} blocks before, {left} after");
        // The enemy beside it is hurt, its own soldier and the far house are not.
        int f = Index(sim, foe);
        Assert.True(f < 0 || sim.Units.Hp[f] < foeHp);
        Assert.Equal(friendHp, sim.Units.Hp[Index(sim, friend)]);
        Assert.Equal(0, shed.Damage);
        Assert.NotNull(sim.Buildings.Get(shed.Id));
        // It goes off only once.
        Run(sim, 5);
        Assert.Equal(1, sim.Combat.KegsBlown);
        // A second bomber brings the house down.
        int second = sim.SpawnUnit(0, "goblin_bomber", 20, 31);
        sim.Schedule(sim.Tick, new AttackBuildingCommand(0, new[] { second }, house.Id));
        for (int t = 0; t < 20 * Tps && sim.Combat.KegsBlown == 1; t++) sim.Step();
        Run(sim, 2);
        Assert.Null(sim.Buildings.Get(house.Id));
    }

    [Fact]
    public void AKegBlowsAGapInAThickStoneWall()
    {
        var sim = Flat();
        for (int x = 26; x <= 34; x++)
        {
            Place(sim, 1, "stone_facing", x, 29);
            Place(sim, 1, "stone_wall", x, 30);
            Place(sim, 1, "stone_facing", x, 31);
        }
        int before = SolidIn(sim, 26, Base, 29, 34, Base + 8, 31);
        int bomber = sim.SpawnUnit(0, "goblin_bomber", 30, 20);
        var target = sim.Buildings.All.Single(b => b.X == 30 && b.Z == 29);
        sim.Schedule(sim.Tick, new AttackBuildingCommand(0, new[] { bomber }, target.Id));
        for (int t = 0; t < 20 * Tps && sim.Combat.KegsBlown == 0; t++) sim.Step();
        Assert.Equal(1, sim.Combat.KegsBlown);
        Run(sim, 5); // what topples comes down
        int after = SolidIn(sim, 26, Base, 29, 34, Base + 8, 31);
        Assert.True(before - after >= 8, $"{before} wall blocks before, {after} after");
    }

    [Fact]
    public void TheBlastLeavesACraterInTheOpenGroundWhereTheBomberStood()
    {
        var sim = Flat();
        var house = Place(sim, 1, "house", 30, 30);
        int bomber = sim.SpawnUnit(0, "goblin_bomber", 20, 31);
        sim.Schedule(sim.Tick, new AttackBuildingCommand(0, new[] { bomber }, house.Id));
        int x = 0, z = 0;
        for (int t = 0; t < 20 * Tps && sim.Combat.KegsBlown == 0; t++)
        {
            int i = Index(sim, bomber);
            if (i >= 0) (x, z) = (sim.Units.X[i].FloorToInt(), sim.Units.Z[i].FloorToInt());
            sim.Step();
        }
        Assert.Equal(1, sim.Combat.KegsBlown);
        Assert.True(sim.Combat.Craters >= 1);
        Assert.False(Solid(sim, x, Ground, z) && Solid(sim, x - 1, Ground, z) && Solid(sim, x, Ground, z - 1), "the ground by the bomber is blown out");
    }

    [Fact]
    public void AKegNeedsSomeoneToCarryItUpClose()
    {
        var files = ContentLoader.Files.ToDictionary(f => f, f => ContentLoader.EmbeddedText(f)!);
        const string old = "\"id\": \"goblin_slinger\",";
        Assert.Contains(old, files["units.json"]);
        files["units.json"] = files["units.json"].Replace(old, old + " \"keg\": { \"damage\": 100 },");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("units.json: unit 'goblin_slinger': a keg (\"keg\") is carried up close by someone: it needs \"damage\", no \"range\" over 2, and no \"ram\" or \"machine\"", e.Errors);
    }
}
