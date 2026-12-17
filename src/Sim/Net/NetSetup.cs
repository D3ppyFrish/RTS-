using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Rts.Sim.Replay;
using Rts.Sim.World;

namespace Rts.Sim.Net;

/// <summary>
/// What every PC in a networked match agrees on before the first tick, as the host sent it: the match (a command
/// log's header: seed, map, factions and the rest), which players each peer gives orders for, and the speed.
/// Spectators (issue #409) are peers numbered from <see cref="FirstWatcher"/> up: they are not in <see cref="Controls"/>,
/// give no orders and are never waited for.
/// </summary>
public sealed class NetSetup
{
    public NetSetup(CommandLog header, IReadOnlyList<int[]> controls, int speedPercent = 100, RegionMap? map = null)
    {
        if (header.MapName == null && map != null) throw new ArgumentException("A match on a generated map takes no handmade map", nameof(map));
        if (header.MapName != null && map == null) throw new ArgumentException($"The match is played on the map {header.MapName}, which was not given", nameof(map));
        if (map != null && map.ComputeHash() != header.MapHash)
            throw new ArgumentException($"The map given is not the map {header.MapName} the match is played on", nameof(map));
        if (header.Commands.Count > 0) throw new ArgumentException("A networked match starts from a header with no commands", nameof(header));
        if (controls.Count < 1) throw new ArgumentException("A networked match needs at least the host", nameof(controls));
        if (controls.Count > FirstWatcher) throw new ArgumentException($"At most {FirstWatcher} peers play", nameof(controls));
        if (!SpeedsPercent.Contains(speedPercent)) throw new ArgumentOutOfRangeException(nameof(speedPercent), "0.5x, 1x, 2x or 4x");
        var seen = new HashSet<int>();
        foreach (var players in controls)
            foreach (int p in players)
                if (p < 0 || p >= header.Players || !seen.Add(p))
                    throw new ArgumentException($"Player {p} is not on the map or is given to two peers", nameof(controls));
        Header = header;
        Controls = controls.Select(c => c.OrderBy(p => p).ToArray()).ToArray();
        SpeedPercent = speedPercent;
        Map = map;
        // Packed at once, before any simulation can be set up on the map and change it.
        MapMessage = map == null ? null : NetMap.Format(header.MapName!, map);
    }

    /// <summary>
    /// The handmade map the match is played on (issue #429), as the host loaded it and sent it to every PC; null on a
    /// generated map. Its hash is the header's <see cref="CommandLog.MapHash"/>. Play on a copy (see <see cref="CreateSimulation"/>).
    /// </summary>
    public RegionMap? Map { get; }

    /// <summary>
    /// The line the host sends each PC before its start message when the match is on a handmade map (see
    /// <see cref="NetMap"/>), or null on a generated map. Made once, when the setup is: a big map takes a moment to pack.
    /// </summary>
    public string? MapMessage { get; }

    /// <summary>
    /// The match's simulation, set up from <see cref="Header"/>, on a fresh copy of <see cref="Map"/> when it is on a
    /// handmade one (a simulation changes the map it plays on, and <see cref="Map"/> stays as it was sent).
    /// </summary>
    public Simulation CreateSimulation(Rts.Sim.Content.ContentDb? content = null) =>
        Header.CreateSimulation(content, MapMessage is { } line ? NetMap.Read(line).Map : null);

    /// <summary>
    /// The first spectator's peer number (issue #409): peers from here up watch the match, playing no side. Far above
    /// any player peer, so a spectator's number never changes when a player leaves the lobby.
    /// </summary>
    public const int FirstWatcher = 64;

    /// <summary>True when <paramref name="peer"/> is a spectator's number (see <see cref="FirstWatcher"/>).</summary>
    public static bool IsWatcher(int peer) => peer >= FirstWatcher;

    /// <summary>The speeds a host can set, in percent: the single-player speeds (0.5x, 1x, 2x, 4x).</summary>
    public static readonly int[] SpeedsPercent = { 50, 100, 200, 400 };

    /// <summary>The match, as a command log's header (no commands).</summary>
    public CommandLog Header { get; }

    /// <summary>For each peer (0 the host), the players it gives orders for, lowest first; the host also runs the computer players.</summary>
    public IReadOnlyList<int[]> Controls { get; }

    /// <summary>The match's speed, agreed at the start: 100 is 1x. Nobody can change it during the match.</summary>
    public int SpeedPercent { get; }

    public int Peers => Controls.Count;

    /// <summary>
    /// The usual layout: peer k plays player k, and the host gives the orders for every player past the last peer
    /// (the computer players).
    /// </summary>
    public static int[][] OnePlayerEach(int peers, int players)
    {
        if (peers < 1 || peers > players) throw new ArgumentOutOfRangeException(nameof(peers), "1 peer up to one a player");
        var controls = new int[peers][];
        controls[0] = new[] { 0 }.Concat(Enumerable.Range(peers, players - peers)).ToArray();
        for (int k = 1; k < peers; k++) controls[k] = new[] { k };
        return controls;
    }

    /// <summary>The peer that gives orders for <paramref name="player"/>, or -1 for none (the wild, city-states).</summary>
    public int PeerOf(int player)
    {
        for (int k = 0; k < Controls.Count; k++)
            if (Array.IndexOf(Controls[k], player) >= 0) return k;
        return -1;
    }

    /// <summary>
    /// The start message for <paramref name="peer"/>: <c>start PEER SPEED CONTROLS HEADER</c>, with the controls as
    /// <c>0,2;1</c> (peer 0 plays players 0 and 2, peer 1 player 1) and the header's lines joined by <c>|</c>.
    /// </summary>
    public string StartMessage(int peer)
    {
        var ci = CultureInfo.InvariantCulture;
        string controls = string.Join(';', Controls.Select(c => string.Join(',', c.Select(p => p.ToString(ci)))));
        string header = Header.ToString().TrimEnd('\n').Replace('\n', '|');
        return string.Create(ci, $"start {peer} {SpeedPercent} {controls} {header}");
    }

    /// <summary>
    /// Reads a start message (see <see cref="StartMessage"/>): this PC's peer number and the setup. A spectator's
    /// message carries its own number (from <see cref="FirstWatcher"/> up), which is in no peer's controls. A match on a
    /// handmade map needs the <paramref name="map"/> that came before it (see <see cref="NetMap"/>), which must be the one
    /// the header names.
    /// </summary>
    public static (int Peer, NetSetup Setup) ParseStart(string message, RegionMap? map = null)
    {
        var f = message.Split(' ', 5);
        if (f.Length < 5 || f[0] != "start") throw new FormatException("Not a start message");
        var ci = CultureInfo.InvariantCulture;
        int peer = int.Parse(f[1], ci);
        int speed = int.Parse(f[2], ci);
        var controls = f[3].Split(';').Select(c => c.Length == 0 ? Array.Empty<int>() : c.Split(',').Select(p => int.Parse(p, ci)).ToArray()).ToArray();
        var header = CommandLog.Parse(f[4].Replace('|', '\n'));
        if (peer < 1 || (peer >= controls.Length && !IsWatcher(peer))) throw new FormatException($"start: no peer {peer}");
        if (header.MapName != null && map == null) throw new FormatException($"start: the map {header.MapName} did not come");
        if (header.MapName != null && map!.ComputeHash() != header.MapHash) throw new FormatException($"start: the map that came is not {header.MapName}");
        return (peer, new NetSetup(header, controls, speed, header.MapName != null ? map : null));
    }
}

/// <summary>
/// Commands as text on the wire: each one a command log line without its tick (see <see cref="CommandLog"/>), so
/// the network carries what a replay saves.
/// </summary>
public static class CommandWire
{
    private const string Header = "rts-log 1\nseed 0\nworld 1 1 1\n";

    /// <summary>One command as a line with no tick, such as <c>move 0 200 260 1,2,3</c>.</summary>
    public static string Format(Command command)
    {
        var log = new CommandLog { Seed = 0, SizeX = 1, SizeY = 1, SizeZ = 1 };
        log.Add(0, command);
        foreach (var line in log.ToString().Split('\n'))
            if (line.StartsWith("0 ", StringComparison.Ordinal)) return line[2..];
        throw new InvalidOperationException($"No line for {command.GetType().Name}");
    }

    /// <summary>Reads lines made by <see cref="Format"/>, in order.</summary>
    public static List<Command> Parse(IEnumerable<string> lines)
    {
        var text = new StringBuilder(Header);
        foreach (var line in lines)
        {
            if (line.Contains('\n') || line.Contains('|')) throw new FormatException("A command is one line");
            text.Append("0 ").Append(line).Append('\n');
        }
        return CommandLog.Read(new StringReader(text.ToString())).Commands.Select(c => c.Command).ToList();
    }
}
