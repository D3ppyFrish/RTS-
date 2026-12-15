using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Computer players building great works of their own (see <c>AiPlayer.Ascend.cs</c>): from Normal up they research
/// the final tech, dig a hall out of a chamber of the deep caves, build their great work there and guard it.
/// </summary>
public class AiAscendTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int P0 = 0, P1 = 1;
    private const int Land = 65; // the land's top block; units on it stand at 66
    private const int Floor = 51; // where units stand on the chamber's floor

    /// <summary>
    /// A 112 by 112 world, 128 high, whose land stands over the deep rock, with a chamber under it (open from 51 to 62
    /// over columns 30..50 by 30..50, stone stumps two high every four columns across its floor, so a great work fits nowhere
    /// without digging, and alcoves off its sides) and a sloping tunnel from its east side up to the land at column 66, its steps of bedrock so that the town's
    /// stone diggers do not dig them away. The Settlers (the
    /// computer player) start at (90, 80) with workers, spearmen and goods enough for anything; the Orcs far off.
    /// </summary>
    private static Simulation UnderTheLand()
    {
        var w = TestWorlds.Flat(112, 128, 112, Land);
        TestWorlds.Box(w, 30, Floor, 30, 50, 62, 50, BlockType.Air);
        for (int z = 32; z <= 48; z += 4)
        for (int x = 32; x <= 48; x += 4)
            TestWorlds.Box(w, x, Floor, z, x, Floor + 1, z, BlockType.Stone);
        // Alcoves off its east and west sides, with room for a storehouse but not a great work.
        TestWorlds.Box(w, 51, Floor, 29, 57, Floor + 8, 35, BlockType.Air);
        TestWorlds.Box(w, 23, Floor, 44, 29, Floor + 8, 50, BlockType.Air);
        w.Set(46, Floor + 1, 34, BlockType.Crystal);
        for (int k = 0; k <= 16; k++)
        {
            TestWorlds.Box(w, 51 + k, Floor + k, 38, 51 + k, Floor + k + 3, 40, BlockType.Air);
            TestWorlds.Box(w, 51 + k, Floor + k - 1, 38, 51 + k, Floor + k - 1, 40, BlockType.Bedrock); // steps nobody digs away
        }
        var sim = TestWorlds.Sim(w);
        sim.Map.Starts.Add(new StartArea(P0, 90, Land + 1, 80));
        sim.Map.Starts.Add(new StartArea(P1, 95, Land + 1, 12));
        sim.Map.Deeps.Add((40, 56, 40));
        sim.PlaceStartingBuildings();
        var store = sim.Economy.PlaceFinished(P0, sim.Content.Building("storehouse"), 78, 90)!;
        foreach (var g in Goods.All) store.Stock[(int)g] += 400;
        var hall = sim.Economy.TownHall(P0)!;
        for (int k = 0; k < 8; k++) sim.SpawnUnit(P0, "worker", 84 + k, hall.MaxZ + 3, Land + 1);
        for (int k = 0; k < 12; k++) sim.SpawnUnit(P0, "spearman", 82 + k % 6, hall.MaxZ + 5 + k / 6, Land + 1);
        return sim;
    }

    private readonly Xunit.Abstractions.ITestOutputHelper _out;
    public AiAscendTests(Xunit.Abstractions.ITestOutputHelper output) => _out = output;

    private static bool Play(Simulation sim, AiPlayer ai, Func<bool> done, int maxTicks)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return true;
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        return done();
    }

    private static Building? GreatWork(Simulation sim, int player) =>
        sim.Buildings.All.FirstOrDefault(b => b.Owner == player && b.Def.Kind == BuildingKind.GreatWork);

    [Theory]
    [InlineData(AiLevel.Normal)]
    [InlineData(AiLevel.Hard)]
    public void ItDigsAHallInTheDeepCavesAndBuildsItsGreatWorkThere(AiLevel level)
    {
        var sim = UnderTheLand();
        // Its other techs done, so the final tech is next.
        foreach (var id in new[] { "masonry", "settler_drill", "settler_guilds" }) sim.Economy.Grant(P0, sim.Content.Tech(id));
        var ai = new AiPlayer(P0, 1, level) { AscendFrom = 0 };
        using var journal = new Journal(_out, ai);
        var final = sim.Content.Tech("settler_legends");

        Assert.True(Play(sim, ai, () => sim.Economy.Researching(P0) == final || sim.Economy.HasTech(P0, final), 30 * Tps),
            "it researches the final tech");
        Assert.True(Play(sim, ai, () => ai.HallFloor != null, 10 * Tps), "a hall picked");
        var (hx, hz, hy) = ai.HallFloor!.Value;
        Assert.Equal(Floor, hy);
        Assert.InRange(hx, 30, 50 - 6);
        Assert.InRange(hz, 30, 50 - 6);
        Assert.True(Play(sim, ai, () => ai.HallDiggerIds.Count == AiPlayer.HallDiggers, 10 * Tps), "diggers sent");
        // First a storehouse in the chamber by the hall, for what they dig.
        Assert.True(Play(sim, ai, () => sim.Buildings.All.Any(b => b.Owner == P0 && b.Def.Id == "storehouse" && b.Y == Floor && b.Active), 5 * 60 * Tps),
            "a storehouse put up in the chamber");
        // The stumps in its way are dug away, and the rock over the chamber's floor is left be.
        Assert.True(Play(sim, ai, () => ai.HallDug, 8 * 60 * Tps), "the hall dug out");
        Assert.Equal(PlaceResult.Ok, sim.Economy.CanPlace(P0, sim.Content.Building("hall_of_legends"), hx, hz, out int y, checkPlayer: false, level: Floor));
        Assert.Equal(Floor, y);
        Assert.Equal(BlockType.Stone, sim.World.Get(40, 63, 40));

        Assert.True(Play(sim, ai, () => GreatWork(sim, P0) != null, 3 * 60 * Tps), "the great work laid out; in stock: "
            + string.Join(" ", sim.Content.Building("hall_of_legends").Cost.Select(c => $"{c.Good}={sim.Economy.Stock(P0, c.Good)}/{c.Amount}")));
        var work = GreatWork(sim, P0)!;
        Assert.Equal((hx, Floor, hz), (work.X, work.Y, work.Z));
        Assert.Equal(1, ai.GreatWorksLaid);
        // A guard stands by it while it goes up.
        Assert.True(Play(sim, ai, () => ai.HallGuardIds.Count == (level == AiLevel.Hard ? AiPlayer.HardHallGuard : AiPlayer.HallGuard), 20 * Tps),
            "a guard sent to the hall");
        var u0 = sim.Units;
        Assert.True(Play(sim, ai, () => work.Active, 10 * 60 * Tps), "the great work finished; its builders: "
            + string.Join(" ", ai.HallDiggerIds.Select(id => u0.IndexOf(id)).Select(i => $"{u0.Job[i]}/{u0.Phase[i]}@{u0.X[i].FloorToInt()},{u0.Y[i]},{u0.Z[i].FloorToInt()}")));
        Assert.NotNull(sim.Ascendancy.Finished(P0));
        Assert.True(Play(sim, ai, () => ai.HallDiggerIds.Count == 0, 10 * Tps), "the diggers let go once it stands");
        var u = sim.Units;
        Assert.True(Play(sim, ai, () => ai.HallGuardIds.All(id => Math.Abs(u.Y[u.IndexOf(id)] - Floor) <= 2), 3 * 60 * Tps),
            "the guard down in the chamber by it: "
            + string.Join(" ", ai.HallGuardIds.Select(id => u.IndexOf(id)).Select(i => $"{u.X[i].FloorToInt()},{u.Y[i]},{u.Z[i].FloorToInt()}")));
    }

    [Fact]
    public void EasyNeverGoesForAGreatWork()
    {
        var sim = UnderTheLand();
        foreach (var id in new[] { "masonry", "settler_drill", "settler_guilds" }) sim.Economy.Grant(P0, sim.Content.Tech(id));
        var ai = new AiPlayer(P0, 1, AiLevel.Easy) { AscendFrom = 0 };
        Play(sim, ai, () => false, 60 * Tps);
        Assert.Null(ai.HallFloor);
        Assert.False(sim.Economy.HasTech(P0, sim.Content.Tech("settler_legends")));
        Assert.NotEqual(sim.Content.Tech("settler_legends"), sim.Economy.Researching(P0));
    }

    [Fact]
    public void NotBeforeItsTime()
    {
        var sim = UnderTheLand();
        foreach (var id in new[] { "masonry", "settler_drill", "settler_guilds" }) sim.Economy.Grant(P0, sim.Content.Tech(id));
        var ai = new AiPlayer(P0, 1, AiLevel.Normal);
        Play(sim, ai, () => false, 60 * Tps);
        Assert.Null(ai.HallFloor);
        Assert.NotEqual(sim.Content.Tech("settler_legends"), sim.Economy.Researching(P0));
        Assert.True(AiPlayer.AscendTicks > AiPlayer.HardAscendTicks);
    }

    [Fact]
    public void AChamberWithACrawlerNestInItIsLeftAlone()
    {
        var sim = UnderTheLand();
        sim.Economy.Grant(P0, sim.Content.Tech("settler_legends"));
        // A lair in the chamber that nobody has cleared.
        Assert.NotNull(sim.Monsters.Place(sim.Content.Unit("wolf"), 40, 44, near: Floor));
        var ai = new AiPlayer(P0, 1, AiLevel.Normal) { AscendFrom = 0 };
        Play(sim, ai, () => false, 20 * Tps);
        Assert.Null(ai.HallFloor);
    }

    /// <summary>Writes what the computer player did to the test's output when the test ends.</summary>
    private sealed class Journal : IDisposable
    {
        private readonly Xunit.Abstractions.ITestOutputHelper _out;
        private readonly AiPlayer _ai;
        public Journal(Xunit.Abstractions.ITestOutputHelper output, AiPlayer ai) => (_out, _ai) = (output, ai);
        public void Dispose()
        {
            foreach (var (tick, text) in _ai.Journal) _out.WriteLine($"{tick / Tps}s {text}");
        }
    }
}
