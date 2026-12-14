using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>The lost bands camped out in the wild, talked round to join a town (see <see cref="BandSystem"/>).</summary>
public class BandTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;
    private const int P0 = 0, P1 = 1;
    private const int CampX = 48, CampZ = 48;

    private const string Woodcutters =
        "[ { \"id\": \"woodcutters\", \"name\": \"a band of woodcutters\", \"lore\": \"Words.\", \"workers\": 3, \"goods\": { \"wood\": 50 } } ]";

    private static Dictionary<string, string> Files()
    {
        var files = new Dictionary<string, string>();
        foreach (var f in ContentLoader.Files) files[f] = ContentLoader.EmbeddedText(f)!;
        return files;
    }

    /// <summary>A flat world with one camp in the middle and a town hall for each player (P0's left out if asked).</summary>
    private static Simulation WithBand(bool hall0 = true)
    {
        var files = Files();
        files["bands.json"] = Woodcutters;
        files["omens.json"] = "[]"; // the omens' band is not in this list
        var content = ContentLoader.Load(files);
        var map = new RegionMap(1, TestWorlds.Flat(96, 16, 96, Ground));
        var sim = new Simulation(map, content);
        if (hall0) sim.Economy.PlaceFinished(P0, sim.Content.Building("town_hall"), 12, 12);
        else sim.Economy.PlaceFinished(P0, sim.Content.Building("storehouse"), 12, 12);
        sim.Economy.PlaceFinished(P1, sim.Content.Building("town_hall"), 80, 80);
        sim.Bands.Add(CampX, Ground + 1, CampZ, sim.Content.Bands[0]);
        return sim;
    }

    private static LostBand TheBand(Simulation sim) => sim.Bands.Bands[0];

    private static int Spawn(Simulation sim, int owner, string unit, int x, int z) => sim.SpawnUnit(owner, unit, x, z, Ground + 1);

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static int Workers(Simulation sim, int player) =>
        Enumerable.Range(0, sim.Units.Count).Count(i => sim.Units.Owner[i] == player && sim.Content.Units[sim.Units.Def[i]].Role == UnitRole.Worker);

    private static int RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return t;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
        return maxTicks;
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(7UL)]
    public void AUsualMatchPutsCampsFarFromTheStartsOnOpenGround(ulong seed)
    {
        var sim = new Simulation(seed, 512, 64, 512);
        sim.SetUpUsualStart();
        var bands = sim.Bands.Bands;
        Assert.Equal(BandSystem.BandsPer512, bands.Count);
        foreach (var b in bands)
        {
            Assert.Equal(Biome.Grassland, sim.Map.BiomeAt(b.X, b.Z));
            Assert.All(sim.Map.Starts, s => Assert.True(IntMath.Distance(b.X, b.Z, s.X, s.Z) >= BandSystem.StartGap));
            Assert.Equal(b.Y, Walk.GroundLevel(sim.World, b.X, b.Z));
            Assert.False(b.Joined);
        }
        Assert.Equal(bands.Count, bands.Select(b => b.Def.Id).Distinct().Count());
        Assert.True(IntMath.Distance(bands[0].X, bands[0].Z, bands[1].X, bands[1].Z) >= BandSystem.BandGap);
        // The same map has the same camps, and a hand-built match none.
        var again = new Simulation(seed, 512, 64, 512);
        again.SetUpUsualStart();
        Assert.Equal(bands.Select(b => (b.X, b.Z, b.Def.Id)), again.Bands.Bands.Select(b => (b.X, b.Z, b.Def.Id)));
        Assert.Empty(new Simulation(seed, 512, 64, 512).Bands.Bands);
    }

    [Fact]
    public void AUnitTalksTheBandRoundAndItJoinsWithItsGoods()
    {
        var sim = WithBand();
        int spear = Spawn(sim, P0, "spearman", CampX - 20, CampZ);
        int workers = Workers(sim, P0);
        int wood = sim.Economy.Stock(P0, Good.Wood);
        Assert.True(sim.Bands.CanUse(P0, 0, new[] { Index(sim, spear) }));
        sim.Schedule(sim.Tick, new WelcomeBandCommand(P0, new[] { spear }, 0));
        sim.Step();
        Assert.Equal(0, sim.Bands.Talking(spear));

        int took = RunUntil(sim, () => TheBand(sim).Joined, 40 * Tps, "the band to join");
        Assert.True(took > BandSystem.TalkTicks, "it walks there, then talks the whole time");
        Assert.True(sim.Bands.InReach(TheBand(sim), Index(sim, spear)));
        Assert.Equal(P0, TheBand(sim).JoinedBy);
        Assert.Equal(workers + 3, Workers(sim, P0));
        Assert.Equal(wood + 50, sim.Economy.Stock(P0, Good.Wood));
        Assert.Equal(-1, sim.Bands.Talking(spear));
        Assert.Null(sim.Bands.At(CampX, CampZ));
        var e = Assert.Single(sim.Events.All, e => e.Kind == GameEventKind.BandJoined);
        Assert.Equal((P0, spear, 0), (e.Player, e.Subject, e.Def));
        // The new workers stand round the fire.
        for (int i = 0; i < sim.Units.Count; i++)
            if (sim.Units.Owner[i] == P0 && sim.Units.Id[i] != spear)
                Assert.InRange(IntMath.Distance(sim.Units.X[i].FloorToInt(), sim.Units.Z[i].FloorToInt(), CampX, CampZ), 1, BandSystem.CampHalf + 3);

        // Once a match.
        Assert.False(sim.Bands.CanUse(P0, 0, new[] { Index(sim, spear) }));
        sim.Schedule(sim.Tick, new WelcomeBandCommand(P0, new[] { spear }, 0));
        sim.Run(BandSystem.TalkTicks + Tps);
        Assert.Equal(workers + 3, Workers(sim, P0));
        Assert.Single(sim.Events.All, e => e.Kind == GameEventKind.BandJoined);
    }

    [Fact]
    public void TheyJoinAsWorkersOfThePlayersOwnFaction()
    {
        var sim = WithBand();
        sim.SetFaction(P0, "orcs");
        int w = Spawn(sim, P0, "spearman", CampX - 1, CampZ);
        sim.Schedule(sim.Tick, new WelcomeBandCommand(P0, new[] { w }, 0));
        RunUntil(sim, () => TheBand(sim).Joined, 20 * Tps, "the band to join");
        var own = sim.FactionOf(P0).Own(sim.Content.Unit("worker"));
        Assert.Equal(3, Enumerable.Range(0, sim.Units.Count).Count(i => sim.Units.Owner[i] == P0 && sim.Units.Def[i] == own.Index));
    }

    [Fact]
    public void WithoutRoomTheBandWaitsAndJoinsOnceThereIsRoom()
    {
        var sim = WithBand(hall0: false); // a storehouse houses nobody
        int w = Spawn(sim, P0, "spearman", CampX - 1, CampZ);
        Assert.False(sim.Bands.HasRoom(P0, TheBand(sim)));
        sim.Schedule(sim.Tick, new WelcomeBandCommand(P0, new[] { w }, 0));
        sim.Run(BandSystem.TalkTicks + 3 * Tps);
        Assert.False(TheBand(sim).Joined);
        Assert.Equal(BandSystem.TalkTicks, sim.Bands.Progress(P0, 0));
        Assert.Single(sim.Events.All, e => e.Kind == GameEventKind.BandNeedsRoom && e.Player == P0);
        Assert.Equal(0, sim.Bands.Talking(w));

        // A house (5) has room for the spearman and the three of them.
        sim.Economy.PlaceFinished(P0, sim.Content.Building("house"), 20, 12);
        sim.Step();
        sim.Step();
        Assert.Equal(P0, TheBand(sim).JoinedBy);
        Assert.Single(sim.Events.All, e => e.Kind == GameEventKind.BandNeedsRoom);
    }

    [Fact]
    public void AnotherOrderStopsTheTalkButTheTalkDoneStays()
    {
        var sim = WithBand();
        int w = Spawn(sim, P0, "worker", CampX - 1, CampZ);
        sim.Schedule(sim.Tick, new WelcomeBandCommand(P0, new[] { w }, 0));
        sim.Run(3 * Tps);
        int done = sim.Bands.Progress(P0, 0);
        Assert.InRange(done, 2 * Tps, 3 * Tps);

        sim.Schedule(sim.Tick, new MoveCommand(P0, new[] { w }, CampX - 15, CampZ));
        sim.Run(BandSystem.TalkTicks);
        Assert.False(TheBand(sim).Joined);
        Assert.Equal(-1, sim.Bands.Talking(w));
        Assert.Equal(done, sim.Bands.Progress(P0, 0));

        sim.Schedule(sim.Tick, new WelcomeBandCommand(P0, new[] { w }, 0));
        sim.Step();
        RunUntil(sim, () => sim.Bands.InReach(TheBand(sim), Index(sim, w)), 20 * Tps, "the worker to walk back");
        int rest = RunUntil(sim, () => TheBand(sim).Joined, 20 * Tps, "the band to join");
        Assert.True(rest < BandSystem.TalkTicks - Tps, "only the rest of the talk is left");
    }

    [Fact]
    public void TheFirstPlayerToTalkThemRoundGetsThem()
    {
        var sim = WithBand();
        int ours = Spawn(sim, P0, "worker", CampX - 1, CampZ);
        int theirs = Spawn(sim, P1, "worker", CampX + 15, CampZ);
        sim.Schedule(sim.Tick, new WelcomeBandCommand(P1, new[] { theirs }, 0));
        sim.Schedule(sim.Tick, new WelcomeBandCommand(P0, new[] { ours }, 0));
        RunUntil(sim, () => TheBand(sim).Joined, 20 * Tps, "the band to join");
        Assert.Equal(P0, TheBand(sim).JoinedBy);
        Assert.Equal(-1, sim.Bands.Talking(theirs));
        Assert.Equal(1, Workers(sim, P1));
        // A player cannot talk with another's units.
        var sim2 = WithBand();
        int other = Spawn(sim2, P1, "worker", CampX, CampZ);
        Assert.False(sim2.Bands.CanUse(P0, 0, new[] { Index(sim2, other) }));
    }

    [Fact]
    public void TalkingIsPartOfTheStateAndTheLog()
    {
        var a = WithBand();
        var b = WithBand();
        int ua = Spawn(a, P0, "worker", CampX - 1, CampZ);
        Spawn(b, P0, "worker", CampX - 1, CampZ);
        Assert.Equal(a.StateHash(), b.StateHash());
        a.Schedule(a.Tick, new WelcomeBandCommand(P0, new[] { ua }, 0));
        a.Step();
        b.Step();
        Assert.NotEqual(a.StateHash(), b.StateHash());

        var log = CommandLog.Parse("rts-log 1\nseed 1\nworld 32 16 32\nticks 10\n5 welcome-band 0 2 4,7\n");
        Assert.Equal(new WelcomeBandCommand(0, new[] { 4, 7 }, 2), log.Commands[0].Command);
        Assert.Equal(log.ToString(), CommandLog.Parse(log.ToString()).ToString());
    }

    [Fact]
    public void BadBandsAreReported()
    {
        var files = Files();
        files["omens.json"] = "[]";
        files["bands.json"] = "[ { \"id\": \"none\", \"name\": \"Nobody\" }, { \"id\": \"none\", \"name\": \"Again\", \"workers\": 2, \"goods\": { \"mana\": 5 } } ]";
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.StartsWith("bands.json: band 'none'") && m.Contains("workers"));
        Assert.Contains(e.Errors, m => m.StartsWith("bands.json: band 'none'") && m.Contains("another band already has this id"));
    }

    [Fact]
    public void TheGameDataHasBandsWithLore()
    {
        var bands = ContentDb.Default.Bands;
        Assert.True(bands.Count >= 4);
        Assert.All(bands, b => Assert.False(string.IsNullOrEmpty(b.Lore)));
        Assert.All(bands, b => Assert.InRange(b.Workers, 1, 6));
    }
}
