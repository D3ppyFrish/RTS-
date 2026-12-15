using System.Collections.Generic;
using System.Linq;
using Godot;
using Rts.Sim;
using Rts.Sim.Net;

namespace Rts.Game;

/// <summary>
/// A networked match's news at the top of the screen (issue #382): who the match is waiting for, who paused it and
/// how many pauses you have left, a player who lost their connection and the time they have to rejoin, one who came
/// back or left, catching up after you rejoined (issue #400), the host gone, or the PCs out of sync. A spectator
/// (issue #409) sees that it is watching, catching up when it came in late, and the players' news. Named net_status.
/// </summary>
public partial class NetStatus : CanvasLayer
{
    private LockstepSession _session = null!;
    private Simulation _sim = null!;
    private Label _label = null!;
    private double _waited;
    private readonly HashSet<int> _toldLeft = new();
    private readonly HashSet<int> _away = new();
    private string _news = "";
    private double _newsLeft;

    public void Init(Simulation sim, LockstepSession session)
    {
        _sim = sim;
        _session = session;
        Layer = 4;
        _label = Hud.MakeLabel("", 18);
        _label.Name = "net_status";
        _label.HorizontalAlignment = HorizontalAlignment.Center;
        _label.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _label.GrowHorizontal = Control.GrowDirection.Both;
        _label.Position = new Vector2(0, 186); // under the paused banner
        _label.AddThemeColorOverride("font_outline_color", Colors.Black);
        _label.AddThemeConstantOverride("outline_size", 6);
        AddChild(_label);
    }

    /// <summary>For scripted tests: peer, turn, pauses left, and waiting, paused, desync and lost as 0 or 1.</summary>
    public string Describe() =>
        $"net_peer={_session.Peer} net_turn={_session.Turn} net_pauses={_session.PausesLeft(_session.Peer)} net_waiting={(_session.Waiting ? 1 : 0)} " +
        $"net_paused={(_session.Paused ? 1 : 0)} net_desync={(_session.DesyncTurn >= 0 ? 1 : 0)} net_host_lost={(_session.HostLost ? 1 : 0)} " +
        $"net_away={Enumerable.Range(0, _session.Setup.Peers).Count(_session.IsAway)} net_catching_up={(_session.CatchingUp ? 1 : 0)} net_watching={(_session.Watching ? 1 : 0)} " +
        $"net_hash={_sim.StateHash():X16}";

    public override void _Process(double delta)
    {
        for (int k = 1; k < _session.Setup.Peers; k++)
            if (_session.HasLeft(k) && _toldLeft.Add(k))
            {
                _news = $"{Players(new[] { k })} did not come back in time, and surrendered.";
                _newsLeft = 10;
            }
        for (int k = 1; k < _session.Setup.Peers; k++)
        {
            if (k == _session.Peer) continue; // your own drop, read while catching up
            if (_session.IsAway(k)) _away.Add(k);
            else if (_away.Remove(k) && !_session.HasLeft(k))
            {
                _news = $"{Players(new[] { k })} is back.";
                _newsLeft = 10;
            }
        }
        _newsLeft -= delta;
        double before = _waited;
        _waited = _session.Waiting ? _waited + delta : 0;
        if (System.Math.Floor(_waited / 5) > System.Math.Floor(before / 5))
            GD.Print($"Networked match: waiting {_waited:F0} s for {Players(_session.WaitingFor)} at turn {_session.Turn} (tick {_sim.Tick})");
        var lines = new List<string>();
        if (_session.Watching)
        {
            // A spectator (issue #409): nothing to rejoin, no pauses of its own.
            if (_session.HostLost) lines.Add("The host has closed the match: there is no more to watch.");
            else if (_session.CatchingUp)
                lines.Add($"Catching up with the match… {System.Math.Min(99, _session.Turn * 100 / System.Math.Max(1, _session.Newest))}%");
            else if (_session.Paused) lines.Add($"Paused by {Players(new[] { _session.PausedBy })}.");
            else lines.Add("Watching the match");
        }
        else if (_session.HostLost)
            lines.Add("Lost the connection to the host: the match cannot go on here. If the host is still playing, " +
                      $"Join them again from the start screen within {LockstepSession.UsualRejoinTurns * LockstepSession.TicksPerTurn / Simulation.TicksPerSecond / 60} minutes to play on.");
        else if (_session.CatchingUp)
            lines.Add($"Rejoining: catching up with the match… {System.Math.Min(99, _session.Turn * 100 / System.Math.Max(1, _session.Newest))}%");
        else if (_session.Paused)
            lines.Add($"Paused by {(_session.PausedBy == _session.Peer ? "you" : Players(new[] { _session.PausedBy }))}: Space ends it for everyone. " +
                      $"Your pauses left: {_session.PausesLeft(_session.Peer)}");
        else if (_waited > 0.5) lines.Add($"Waiting for {Players(_session.WaitingFor)}…");
        foreach (int k in _away)
        {
            long left = _session.AwaySince(k) + _session.RejoinTurns - _session.Turn;
            int seconds = (int)System.Math.Max(0, left * LockstepSession.TicksPerTurn / Simulation.TicksPerSecond);
            lines.Add($"{Capital(Players(new[] { k }))} lost their connection: {seconds / 60}:{seconds % 60:00} to rejoin, or they surrender.");
        }
        if (_session.DesyncTurn >= 0 && _session.Watching)
            lines.Add($"Out of sync with the players since {_session.DesyncTurn * LockstepSession.TicksPerTurn / Simulation.TicksPerSecond} s in: " +
                      "you no longer see the match they play.");
        else if (_session.DesyncTurn >= 0)
            lines.Add($"Out of sync with {Players(_session.DesyncPeers)} since {_session.DesyncTurn * LockstepSession.TicksPerTurn / Simulation.TicksPerSecond} s in: " +
                      "you no longer see the same match.");
        if (_newsLeft > 0) lines.Add(_news);
        _label.Text = string.Join("\n", lines);
        _label.Visible = lines.Count > 0;
    }

    private static string Capital(string s) => s.Length > 0 ? char.ToUpperInvariant(s[0]) + s[1..] : s;

    /// <summary>The players peers give orders for, as "player 1" or "players 1 and 3".</summary>
    private string Players(IEnumerable<int> peers)
    {
        var players = peers.Where(k => k >= 0 && k < _session.Setup.Peers).SelectMany(k => _session.Setup.Controls[k].Take(1)).OrderBy(p => p).ToList();
        return players.Count == 1 ? $"player {players[0]}" : $"players {string.Join(", ", players.Take(players.Count - 1))} and {players.LastOrDefault()}";
    }
}
