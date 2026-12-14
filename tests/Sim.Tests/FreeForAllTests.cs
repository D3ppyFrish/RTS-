using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Matches with more than two sides on the map at once, a free-for-all (issue #323): a start for every player on a
/// generated map, placed fairly, and truces, trade deals, fog and the match's end working with every side.
/// </summary>
public class FreeForAllTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private static readonly ulong[] Seeds = { 1, 7, 1234 };

    /// <summary>The seeds' 512 maps with four starts, shared across tests.</summary>
    private static readonly Lazy<RegionMap>[] Four =
        Seeds.Select(s => new Lazy<RegionMap>(() => RegionGenerator.Generate(s, 512, 64, 512, players: 4))).ToArray();

    public static TheoryData<int> MapIndexes => new() { 0, 1, 2 };

    public static TheoryData<int> Sides => new() { 3, 4, 5, 6, 7 };

    [Fact]
    public void TwoPlayersStillGetTheMapEverySeedAlwaysHad()
    {
        var two = RegionGenerator.Generate(1234, 256, 64, 256);
        var asked = RegionGenerator.Generate(1234, 256, 64, 256, players: 2);
        Assert.Equal(two.ComputeHash(), asked.ComputeHash());
        Assert.Equal(2, two.Starts.Count);
        Assert.Equal(128, two.Starts[0].Z);
        Assert.Equal(128, two.Starts[1].Z);
    }

    [Theory, MemberData(nameof(Sides))]
    public void EveryPlayerGetsAStartEvenPlayersWestOddPlayersEast(int players)
    {
        var map = RegionGenerator.Generate(7, 512, 64, 512, players: players);
        Assert.Equal(Enumerable.Range(0, players), map.Starts.Select(s => s.Player));
        foreach (var s in map.Starts)
        {
            Assert.True(s.Player % 2 == 0 ? s.X < 256 : s.X > 256, $"player {s.Player}'s start at {s.X} is on the wrong coast");
            Assert.Equal(BlockType.Grass, map.World.Get(s.X, s.Y, s.Z));
            Assert.Equal(BlockType.Air, map.World.Get(s.X, s.Y + 1, s.Z));
            Assert.Equal(Biome.Grassland, map.BiomeAt(s.X, s.Z));
        }
        // Each coast's starts are spread evenly from north to south, and no two crowd each other.
        for (int side = 0; side < 2; side++)
        {
            var zs = map.Starts.Where(s => s.Player % 2 == side).Select(s => s.Z).ToList();
            for (int k = 0; k < zs.Count; k++) Assert.Equal(512 * (2 * k + 1) / (2 * zs.Count), zs[k]);
        }
        foreach (var a in map.Starts)
        foreach (var b in map.Starts)
            if (a.Player < b.Player)
                Assert.True(IntMath.Distance(a.X, a.Z, b.X, b.Z) > 2 * RegionGenerator.StartResourceRadius,
                    $"starts {a.Player} and {b.Player} are only {IntMath.Distance(a.X, a.Z, b.X, b.Z)} apart");
    }

    /// <summary>
    /// On the default map, whose further hill range and swamp would otherwise sit on the coasts the extra starts take,
    /// no start lies in the hills or the swamp: those are moved in toward the river.
    /// </summary>
    [Theory, InlineData(4), InlineData(6)]
    public void NoStartOnTheDefaultMapLiesInTheHillsOrTheSwamp(int players)
    {
        foreach (ulong seed in Seeds)
        {
            var map = RegionGenerator.Generate(seed, RegionGenerator.DefaultSize, RegionGenerator.DefaultHeight, RegionGenerator.DefaultSize, players: players);
            int r = RegionGenerator.StartResourceRadius * RegionGenerator.DefaultSize / 512;
            foreach (var s in map.Starts)
                for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (dx * dx + dz * dz > r * r) continue;
                    var b = map.BiomeAt(Math.Clamp(s.X + dx, 0, map.World.SizeX - 1), Math.Clamp(s.Z + dz, 0, map.World.SizeZ - 1));
                    Assert.True(b is not (Biome.Hills or Biome.Swamp), $"seed {seed}: player {s.Player}'s start has {b} at {s.X + dx},{s.Z + dz}");
                }
        }
    }

    [Theory, MemberData(nameof(MapIndexes))]
    public void EveryStartHasFoodWoodStoneAndIronAndTheyAreRoughlyBalanced(int m)
    {
        var map = Four[m].Value;
        Assert.Equal(4, map.Starts.Count);
        foreach (var need in new[] { BlockType.BerryBush, BlockType.Wood, BlockType.Stone, BlockType.IronOre })
        {
            var counts = map.Starts.Select(s => CountExposed(map.World, s.X, s.Z, RegionGenerator.StartResourceRadius, need)).ToList();
            Assert.True(counts.Min() > 0, $"seed {map.Seed}: a start has no {need} ({string.Join(", ", counts)})");
            Assert.True(counts.Min() * 3 >= counts.Max(), $"seed {map.Seed}: {need} is {string.Join(" vs ", counts)}");
        }
    }

    [Theory, MemberData(nameof(MapIndexes))]
    public void EveryStartCanWalkToEveryOther(int m)
    {
        var sim = new Simulation(Seeds[m], 512, 64, 512, players: 4);
        var starts = sim.Map.Starts;
        var ids = sim.SpawnStartingUnits(1);
        Assert.Equal(4, ids.Count);
        // Each player's unit heads for the next start round the map (0 to 1, 1 to 2 ... 3 to 0): every start
        // reaches the one beside it and the one across the river.
        var walkers = new int[4];
        for (int p = 0; p < 4; p++)
        {
            int i = sim.Units.IndexOf(ids[p]);
            Assert.Equal(p, sim.Units.Owner[i]);
            walkers[p] = i;
            var to = starts[(p + 1) % 4];
            sim.Schedule(0, new MoveCommand(p, new[] { ids[p] }, to.X, to.Z));
        }
        for (int t = 0; t < 200 && !walkers.All(i => sim.Paths.Get(sim.Units.Field[i]) is { Ready: true }); t++) sim.Step();
        for (int p = 0; p < 4; p++)
        {
            int i = walkers[p];
            var field = sim.Paths.Get(sim.Units.Field[i]);
            Assert.True(field is { Ready: true }, $"seed {Seeds[m]}: player {p}'s way never worked out");
            int node = sim.Walkable.Node(sim.Units.X[i].FloorToInt(), sim.Units.Z[i].FloorToInt(), sim.Units.Y[i]);
            Assert.True(field!.Distance(node) != FlowField.Unknown, $"seed {Seeds[m]}: no way from start {p} to start {(p + 1) % 4}");
        }
    }

    [Fact]
    public void AUsualStartWithFourSidesPutsEveryoneInTheMatchUntilOneIsLeft()
    {
        var log = CommandLog.UsualStart(1234, 512, 64, 512, players: 4);
        var sim = log.CreateSimulation();
        Assert.Equal(new[] { 0, 1, 2, 3 }, sim.Match.Players);
        for (int p = 0; p < 4; p++)
        {
            Assert.NotNull(sim.Economy.TownHall(p));
            Assert.Equal(Simulation.UsualStartUnits(sim.Content), Enumerable.Range(0, sim.Units.Count).Count(i => sim.Units.Owner[i] == p));
        }
        // Each side plays its own faction, in data order.
        Assert.Equal(Enumerable.Range(0, 4).Select(p => sim.Content.Factions[p % sim.Content.Factions.Count].Id),
            Enumerable.Range(0, 4).Select(p => sim.FactionOf(p).Id));

        // Players go out one by one; the match goes on while two or more are in.
        sim.Step();
        foreach (int p in new[] { 2, 0 })
        {
            sim.Schedule(sim.Tick, new SurrenderCommand(p));
            sim.Step();
            Assert.False(sim.Match.InPlay(p));
            Assert.False(sim.Match.Over);
        }
        Raze(sim, sim.Economy.TownHall(3)!);
        sim.Step();
        Assert.False(sim.Match.InPlay(3));
        Assert.True(sim.Match.Over);
        Assert.Equal(1, sim.Match.Winner);
    }

    /// <summary>
    /// Issue #324: in a free-for-all, while two or more rivals are still in, a Hard wave leaves a fifth more of its
    /// soldiers at home on top of the usual guard, so a third side's wave does not find the town empty. Down to one
    /// rival it goes back to the usual guard: a quarter for a faction it plays balanced, 15% for one played in waves.
    /// </summary>
    [Fact]
    public void HardKeepsMoreAtHomeWhileSeveralRivalsAreIn()
    {
        var sim = new Simulation(1234, 256, 64, 256, players: 3);
        sim.PlaceStartingBuildings();
        Assert.Equal("settlers", sim.FactionOf(0).Id); // balanced
        Assert.Equal("orcs", sim.FactionOf(1).Id); // waves
        var settlers = new AiPlayer(0, 1, AiLevel.Hard);
        var orcs = new AiPlayer(1, 1, AiLevel.Hard);
        Assert.Equal(2, settlers.RivalsInPlay(sim));
        Assert.Equal(AiPlayer.KeepGuardPercent + AiPlayer.FreeForAllGuardPercent, settlers.GuardPercentNow(sim));
        Assert.Equal(AiPlayer.HardGuardPercent + AiPlayer.FreeForAllGuardPercent, orcs.GuardPercentNow(sim));

        sim.Step();
        sim.Schedule(sim.Tick, new SurrenderCommand(2));
        sim.Step();
        Assert.False(sim.Match.InPlay(2));
        Assert.Equal(1, settlers.RivalsInPlay(sim));
        Assert.Equal(AiPlayer.KeepGuardPercent, settlers.GuardPercentNow(sim));
        Assert.Equal(AiPlayer.HardGuardPercent, orcs.GuardPercentNow(sim));
    }

    [Fact]
    public void TrucesAndTradeDealsAreBetweenTwoSidesOnly()
    {
        var sim = new Simulation(1234, 256, 64, 256, players: 4);
        sim.PlaceStartingBuildings();
        Agree(sim, (a, b) => new TruceCommand(a, b), 0, 1);
        Agree(sim, (a, b) => new TruceCommand(a, b), 2, 3);
        Assert.True(sim.Truces.AtPeace(0, 1) && sim.Truces.AtPeace(2, 3));
        foreach (var (a, b) in new[] { (0, 2), (0, 3), (1, 2), (1, 3) })
        {
            Assert.False(sim.Truces.AtPeace(a, b));
            Assert.True(sim.Truces.Hostile(a, b));
            Assert.True(sim.Truces.CanOffer(a, b));
        }

        Agree(sim, (a, b) => new TradeDealCommand(a, b), 0, 3);
        Agree(sim, (a, b) => new TradeDealCommand(a, b), 0, 2);
        Assert.True(sim.Deals.Partners(0, 3) && sim.Deals.Partners(0, 2));
        Assert.False(sim.Deals.Partners(2, 3));
        Assert.False(sim.Deals.Partners(0, 1));

        // A side that goes out takes no part any more; the rest still can.
        sim.Schedule(sim.Tick, new SurrenderCommand(3));
        sim.Step();
        Assert.False(sim.Truces.CanOffer(2, 3));
        Assert.True(sim.Truces.CanOffer(1, 2));
        Assert.False(sim.Match.Over);
    }

    [Fact]
    public void WithFogEachOfFourSidesSeesItsOwnStartAndNoneOfTheOthers()
    {
        var log = CommandLog.UsualStart(1234, 512, 64, 512, fog: true, players: 4);
        var sim = log.CreateSimulation();
        sim.Run(2);
        foreach (var me in sim.Map.Starts)
        foreach (var them in sim.Map.Starts)
            Assert.Equal(me.Player == them.Player, sim.Vision.Sees(me.Player, them.X, them.Z));
    }

    [Fact]
    public void AFourSideComputerMatchPlaysAndReplaysTheSame()
    {
        long ticks = 90 * Tps;
        var result = AiMatch.Play(1234, 512, 64, 512, ticks, levels: new[] { AiLevel.Classic }, players: 4);
        Assert.Equal(4, result.Log.Players);
        // Through the text format, as a saved replay would be.
        var text = result.Log.ToString();
        Assert.Contains("players 4", text);
        var log = CommandLog.Parse(text);
        Assert.Equal(4, log.Players);
        var a = MatchReplay.Run(log, 600, out var simA);
        var b = MatchReplay.Run(log, 600, out _);
        Assert.Equal(a.Select(s => s.Hash), b.Select(s => s.Hash));
        Assert.Equal(new[] { 0, 1, 2, 3 }, simA.Match.Players);
        // Every side got its economy going: each has given its workers orders.
        for (int p = 0; p < 4; p++)
            Assert.Contains(log.Commands, c => c.Command.PlayerId == p);
    }

    [Fact]
    public void ALogRefusesMoreSidesThanTheMapHasStartsFor()
    {
        Assert.Throws<FormatException>(() => CommandLog.Parse("rts-log 1\nseed 1\nworld 64 32 64\nplayers 8\n"));
        Assert.Throws<FormatException>(() => CommandLog.Parse("rts-log 1\nseed 1\nworld 64 32 64\nplayers 1\n"));
        Assert.Throws<ArgumentOutOfRangeException>(() => RegionGenerator.Generate(1, 64, 32, 64, players: RegionGenerator.MaxStarts + 1));
    }

    private static void Agree(Simulation sim, Func<int, int, Command> make, int a, int b)
    {
        sim.Schedule(sim.Tick, make(a, b));
        sim.Schedule(sim.Tick + 1, make(b, a));
        sim.Run(2);
    }

    private static void Raze(Simulation sim, Building b)
    {
        foreach (var t in b.Def.Blocks)
            sim.Schedule(sim.Tick, new DigCommand(b.Owner, b.X + t.X, b.Y + t.Y, b.Z + t.Z));
    }

    private static int CountExposed(VoxelWorld w, int cx, int cz, int radius, BlockType type)
    {
        int n = 0;
        for (int z = cz - radius; z <= cz + radius; z++)
        for (int x = cx - radius; x <= cx + radius; x++)
        {
            if ((x - cx) * (x - cx) + (z - cz) * (z - cz) > radius * radius) continue;
            int top = w.SurfaceHeight(x, z) + 12;
            for (int y = 1; y < Math.Min(top, w.SizeY); y++)
                if (w.InBounds(x, y, z) && w.Get(x, y, z) == type && Exposed(w, x, y, z)) n++;
        }
        return n;
    }

    private static bool Exposed(VoxelWorld w, int x, int y, int z) =>
        Air(w, x + 1, y, z) || Air(w, x - 1, y, z) || Air(w, x, y + 1, z) || Air(w, x, y - 1, z) || Air(w, x, y, z + 1) || Air(w, x, y, z - 1);

    private static bool Air(VoxelWorld w, int x, int y, int z) => !w.InBounds(x, y, z) || w.Get(x, y, z) == BlockType.Air;
}
