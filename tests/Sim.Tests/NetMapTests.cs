using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Rts.Sim.AI;
using Rts.Sim.Net;
using Rts.Sim.Replay;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Issue #429: networked matches on handmade maps, the host sending the map to every PC (see <see cref="NetMap"/>).</summary>
public class NetMapTests
{
    private const int Tps = Simulation.TicksPerSecond;

    /// <summary>A playable handmade map: two starts on a flat field with a lake and a wood between them.</summary>
    private static RegionMap Handmade()
    {
        var map = MapEditor.Flat(11, 128, 48, 128, treeScale: 1);
        MapEditor.Level(map, 64, 64, 12, MapEditor.WaterLevel(map) - 3);
        MapEditor.Flood(map, 64, 64, 12);
        MapEditor.Plant(map, 64, 30, 14, 12);
        Assert.True(MapEditor.PlaceStart(map, 0, 24, 64));
        Assert.True(MapEditor.PlaceStart(map, 1, 104, 64));
        Assert.Empty(MapEditor.Problems(map));
        return map;
    }

    private static CommandLog HeaderOn(RegionMap map, string name = "lake_field") =>
        CommandLog.UsualStart(map.Seed, map.World.SizeX, map.World.SizeY, map.World.SizeZ, players: map.Starts.Count,
            mapName: name, mapHash: map.ComputeHash());

    [Fact]
    public void A_map_goes_over_the_wire_whole_on_one_line()
    {
        var map = Handmade();
        string line = NetMap.Format("lake_field", map);
        Assert.StartsWith($"map lake_field {map.ComputeHash():x16} ", line);
        Assert.DoesNotContain('\n', line);
        Assert.True(NetMap.IsMapLine(line));

        var (name, got) = NetMap.Read(line);
        Assert.Equal("lake_field", name);
        Assert.Equal(map.ComputeHash(), got.ComputeHash());
        Assert.Equal(map.Starts.Count, got.Starts.Count);
        Assert.Equal(map.World.TreeScale, got.World.TreeScale);
    }

    [Fact]
    public void A_damaged_or_mismatched_map_is_refused()
    {
        var map = Handmade();
        string line = NetMap.Format("lake_field", map);
        var f = line.Split(' ', 4);

        // Another hash than the map's, the data cut short, not base64, a bad name.
        Assert.Throws<FormatException>(() => NetMap.Read($"map lake_field {map.ComputeHash() ^ 1:x16} {f[3]}"));
        Assert.Throws<FormatException>(() => NetMap.Read($"map lake_field {f[2]} {f[3][..(f[3].Length / 2)]}"));
        Assert.Throws<FormatException>(() => NetMap.Read($"map lake_field {f[2]} not*base64"));
        Assert.Throws<FormatException>(() => NetMap.Read($"map ../lake {f[2]} {f[3]}"));
        Assert.Throws<ArgumentException>(() => NetMap.Format("a b", map));

        // A setup on a handmade map needs that very map; one on a generated map takes none.
        var header = HeaderOn(map);
        var other = Handmade();
        MapEditor.Level(other, 20, 20, 4, MapEditor.WaterLevel(other) + 2);
        Assert.Throws<ArgumentException>(() => new NetSetup(header, NetSetup.OnePlayerEach(2, 2)));
        Assert.Throws<ArgumentException>(() => new NetSetup(header, NetSetup.OnePlayerEach(2, 2), map: other));
        Assert.Throws<ArgumentException>(() => new NetSetup(CommandLog.UsualStart(3, 256, 64, 256), NetSetup.OnePlayerEach(2, 2), map: map));

        // The start message alone is not enough, nor with the wrong map.
        var setup = new NetSetup(header, NetSetup.OnePlayerEach(2, 2), map: map);
        Assert.Equal(line, setup.MapMessage);
        string start = setup.StartMessage(1);
        Assert.Throws<FormatException>(() => NetSetup.ParseStart(start));
        Assert.Throws<FormatException>(() => NetSetup.ParseStart(start, other));
        var (peer, got) = NetSetup.ParseStart(start, NetMap.Read(line).Map);
        Assert.Equal(1, peer);
        Assert.Equal(map.ComputeHash(), got.Map!.ComputeHash());

        // A simulation is made on the map given, and refuses another.
        Assert.Throws<InvalidOperationException>(() => header.CreateSimulation(null, other));
        Assert.Null(new NetSetup(CommandLog.UsualStart(3, 256, 64, 256), NetSetup.OnePlayerEach(2, 2)).MapMessage);
    }

    [Fact]
    public void Two_pcs_play_a_handmade_map_over_tcp_and_a_late_spectator_gets_it_too()
    {
        var map = Handmade();
        var header = HeaderOn(map);
        ulong content = Rts.Sim.Content.ContentDb.Default.Hash;
        using var host = new TcpHost(0, content, maxClients: 1);
        using var join = TcpJoin.Connect("127.0.0.1", host.Port, content, "Ria");
        var wait = Stopwatch.StartNew();
        while (host.Joined.Count < 1 && wait.ElapsedMilliseconds < 5000) Thread.Sleep(5);

        var setup = new NetSetup(header, NetSetup.OnePlayerEach(2, 2), map: map);
        host.Start(setup);
        NetSetup? got = null;
        while ((got = join.TryStart()) == null && !join.Lost && wait.ElapsedMilliseconds < 15_000) Thread.Sleep(5);
        Assert.Null(join.Problem);
        Assert.NotNull(got);
        Assert.Equal("lake_field", got!.Header.MapName);
        Assert.Equal(map.ComputeHash(), got.Map!.ComputeHash());

        // Neither PC reads a maps folder: each plays on the map the setup carries.
        var sims = new[] { setup.CreateSimulation(), got.CreateSimulation() };
        Assert.Equal(sims[0].StateHash(), sims[1].StateHash());
        Assert.Equal(128, sims[1].World.SizeX);
        var sessions = new[] { new LockstepSession(sims[0], host, setup), new LockstepSession(sims[1], join, got) };
        for (int k = 0; k < 2; k++)
        {
            var ai = new AiPlayer(k, header.Seed, AiLevel.Classic);
            var sim = sims[k];
            var session = sessions[k];
            session.BeforeTick = () => ai.Think(sim, session.Issue);
        }
        long goal = 30 * Tps;
        while ((sims[0].Tick < goal || sims[1].Tick < goal) && wait.ElapsedMilliseconds < 120_000)
        {
            bool moved = false;
            for (int k = 0; k < 2; k++)
                if (sims[k].Tick < goal) moved |= sessions[k].Advance((int)Math.Min(20, goal - sims[k].Tick)) > 0;
            if (!moved) Thread.Sleep(1);
        }
        Assert.Equal(goal, sims[0].Tick);
        Assert.Equal(goal, sims[1].Tick);
        Assert.Equal(sims[0].StateHash(), sims[1].StateHash());
        Assert.Equal(-1, sessions[1].DesyncTurn);

        // A spectator coming once the match is under way is sent the map before the match so far.
        using var watcher = TcpJoin.Connect("127.0.0.1", host.Port, content, "Wat", watch: true);
        NetSetup? watched = null;
        while ((watched = watcher.TryStart()) == null && !watcher.Lost && wait.ElapsedMilliseconds < 150_000) Thread.Sleep(5);
        Assert.NotNull(watched);
        Assert.Equal(map.ComputeHash(), watched!.Map!.ComputeHash());
    }
}
