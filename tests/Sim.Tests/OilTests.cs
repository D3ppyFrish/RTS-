using System;
using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Boiling oil: a unit on its side's wall tips a pot onto a crowd of the enemy at the foot of it, for wood; the oil
/// scalds, burns a while, hurts machines three times over, burns the ladders raised there, does not catch in the rain,
/// and those free to scramble out of it do.
/// </summary>
public class OilTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;
    private const int LineZ = 30, MidX = 32;

    private static Simulation Flat(Weather? weather = null)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 20, 64, Ground));
        if (weather is { } w)
        {
            sim.DayNight = true;
            sim.Conditions.SetWeather(w, 2L * Conditions.DayTicks, w);
        }
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    /// <summary>Player 0's stone wall along x at <see cref="LineZ"/>, and a storehouse with <paramref name="wood"/> wood behind it.</summary>
    private static Building Wall(Simulation sim, int wood = 100)
    {
        Building? wall = null;
        for (int x = MidX - 8; x <= MidX + 8; x++)
            wall = sim.Economy.PlaceFinished(0, sim.Content.Building("stone_wall"), x, LineZ) ?? throw new InvalidOperationException($"no wall at {x}");
        var store = sim.Economy.PlaceFinished(0, sim.Content.Building("storehouse"), MidX - 3, LineZ + 10)!;
        store.Stock[(int)Good.Wood] = wood;
        return wall!;
    }

    /// <summary>A unit of player 0 standing on top of the wall at column x.</summary>
    private static int Defender(Simulation sim, Building wall, int x, string unit = "worker")
    {
        int id = sim.SpawnUnit(0, unit, x, LineZ + 3);
        int i = Index(sim, id);
        sim.Units.X[i] = Fix64.FromInt(x) + Fix64.Half;
        sim.Units.Z[i] = Fix64.FromInt(LineZ) + Fix64.Half;
        sim.Units.Y[i] = wall.Y + wall.Shape.Height;
        return id;
    }

    /// <summary>Enemy units (player 1) standing at the foot of the wall on the south side, holding their ground there.</summary>
    private static int[] Foes(Simulation sim, int count, string unit = "spearman", bool hold = true)
    {
        var ids = Enumerable.Range(0, count).Select(k => sim.SpawnUnit(1, unit, MidX - 1 + k % 3, LineZ - 1 - k / 3)).ToArray();
        if (hold) sim.Schedule(sim.Tick, new StanceCommand(1, ids, UnitStance.Hold));
        return ids;
    }

    private static int Hp(Simulation sim, int[] ids) => ids.Sum(id => Index(sim, id) is var i and >= 0 ? sim.Units.Hp[i] : 0);
    private static int Full(Simulation sim, int[] ids) => ids.Sum(id => sim.MaxHpOf(Index(sim, id)));

    private static void Run(Simulation sim, int seconds)
    {
        for (int t = 0; t < seconds * Tps; t++) sim.Step();
    }

    [Fact]
    public void ADefenderOnTheWallPoursOilOnACrowdAtItsFoot()
    {
        var sim = Flat();
        var wall = Wall(sim, wood: 100);
        Defender(sim, wall, MidX);
        var foes = Foes(sim, 3);
        int full = Full(sim, foes);
        Run(sim, 3);
        Assert.Equal(1, sim.Combat.OilPoured);
        Assert.Equal(100 - sim.Content.Combat.Oil.Wood, sim.Economy.Stock(0, Good.Wood));
        Assert.Single(sim.Combat.OilPools);
        Assert.True(sim.Combat.OilPools[0].Burning);
        Run(sim, 6);
        var rules = sim.Content.Combat.Oil;
        // Scalded, then burnt each second they stood in it (they hold their ground).
        int lost = full - Hp(sim, foes);
        Assert.True(lost >= 3 * (rules.Scald + 4 * rules.Burn), $"lost {lost}");
        Assert.Empty(sim.Combat.OilPools);
    }

    [Fact]
    public void ALoneEnemyIsNotWorthAPot()
    {
        var sim = Flat();
        var wall = Wall(sim);
        Defender(sim, wall, MidX);
        Foes(sim, 1);
        Run(sim, 5);
        Assert.Equal(0, sim.Combat.OilPoured);
    }

    [Fact]
    public void WithoutWoodNoOilIsPoured()
    {
        var sim = Flat();
        var wall = Wall(sim, wood: 0);
        Defender(sim, wall, MidX);
        var foes = Foes(sim, 3);
        Run(sim, 5);
        Assert.Equal(0, sim.Combat.OilPoured);
        Assert.Equal(Full(sim, foes), Hp(sim, foes));
    }

    [Fact]
    public void NobodyOnTheWallPoursNothing()
    {
        var sim = Flat();
        Wall(sim);
        sim.SpawnUnit(0, "worker", MidX, LineZ + 2); // behind the wall, on the ground
        Foes(sim, 4);
        Run(sim, 5);
        Assert.Equal(0, sim.Combat.OilPoured);
    }

    [Fact]
    public void APourerWaitsBeforeItsNextPot()
    {
        var sim = Flat();
        var wall = Wall(sim);
        Defender(sim, wall, MidX);
        Foes(sim, 6, "knight");
        Run(sim, 15);
        Assert.Equal(1, sim.Combat.OilPoured);
        Run(sim, 8);
        Assert.Equal(2, sim.Combat.OilPoured);
    }

    [Fact]
    public void ARamAtTheFootTakesTheOilThreeTimesOver()
    {
        var sim = Flat();
        var wall = Wall(sim);
        Defender(sim, wall, MidX);
        int ram = sim.SpawnUnit(1, "battering_ram", MidX, LineZ - 1);
        sim.Schedule(sim.Tick, new StanceCommand(1, new[] { ram }, UnitStance.Hold));
        int full = sim.MaxHpOf(Index(sim, ram));
        Run(sim, 3);
        Assert.Equal(1, sim.Combat.OilPoured); // a machine alone is worth a pot
        var rules = sim.Content.Combat.Oil;
        Run(sim, 6);
        int i = Index(sim, ram);
        int lost = full - (i >= 0 ? sim.Units.Hp[i] : 0);
        Assert.True(lost >= (rules.Scald + 4 * rules.Burn) * rules.Machines / 100, $"lost {lost}");
    }

    [Fact]
    public void OilBurnsTheEnemysLadderRaisedThere()
    {
        var sim = Flat();
        var wall = Wall(sim);
        var store = sim.Economy.PlaceFinished(1, sim.Content.Building("storehouse"), MidX - 3, LineZ - 14)!;
        store.Stock[(int)Good.Wood] = 100;
        var builders = Enumerable.Range(0, 3).Select(k => sim.SpawnUnit(1, "worker", MidX - 1 + k, LineZ - 3)).ToArray();
        sim.Schedule(sim.Tick, new LadderCommand(1, builders, MidX, LineZ - 1, MidX, LineZ));
        for (int t = 0; t < 60 * Tps && !(sim.Economy.Ladders.FirstOrDefault()?.Done ?? false); t++) sim.Step();
        Assert.True(sim.Economy.Ladders.Single().Done);
        // Climbers bunch at its foot; a defender comes up.
        Foes(sim, 2);
        Defender(sim, wall, MidX + 1);
        Run(sim, 3);
        Assert.True(sim.Combat.OilPoured >= 1);
        Assert.Equal(1, sim.Combat.OilLadders);
        Assert.Empty(sim.Economy.Ladders);
        Assert.Equal(0, Enumerable.Range(0, sim.World.SizeY).Count(y => sim.World.Get(MidX, y, LineZ - 1) == BlockType.Ladder));
    }

    [Fact]
    public void InTheRainOilScaldsButDoesNotCatch()
    {
        var sim = Flat(Weather.Rain);
        var wall = Wall(sim);
        Defender(sim, wall, MidX);
        var foes = Foes(sim, 3);
        int full = Full(sim, foes);
        Run(sim, 3);
        Assert.Equal(1, sim.Combat.OilPoured);
        Assert.All(sim.Combat.OilPools, p => Assert.False(p.Burning));
        Run(sim, 6);
        Assert.Equal(3 * sim.Content.Combat.Oil.Scald, full - Hp(sim, foes));
    }

    [Fact]
    public void ThoseFreeToMoveScrambleOutOfTheBurningOil()
    {
        var sim = Flat();
        var wall = Wall(sim);
        Defender(sim, wall, MidX);
        var foes = Foes(sim, 3, hold: false);
        int full = Full(sim, foes);
        Run(sim, 3);
        Assert.Equal(1, sim.Combat.OilPoured);
        Run(sim, 7);
        Assert.True(sim.Combat.OilScrambles >= 3);
        // They took the scald, but out of the fire they were burnt far less than those who held their ground there.
        var rules = sim.Content.Combat.Oil;
        int lost = full - Hp(sim, foes);
        Assert.True(lost < 3 * (rules.Scald + 2 * rules.Burn), $"lost {lost}");
    }
}
