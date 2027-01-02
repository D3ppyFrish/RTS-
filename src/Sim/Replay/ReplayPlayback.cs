using System;
using Rts.Sim.Content;

namespace Rts.Sim.Replay;

/// <summary>
/// Watching a finished match's replay: its command log played on a fresh simulation, one tick at a time
/// (<see cref="Step"/>), so the game can draw the match as it went, at whatever speed the watcher picks, and skip ahead.
/// Each logged command is queued on the tick it was carried out in the match, so the simulation goes through the same
/// states it did then and ends on the same tick (<see cref="End"/>) with the same state. Orders given on the
/// simulation while it plays back (a watcher clicking about) are dropped: <see cref="Simulation.Outbox"/> swallows
/// them, so nothing but the log changes the match. Playback stops at the end of the log. Going back means starting
/// again on a fresh simulation, since the simulation only runs forward.
/// </summary>
public sealed class ReplayPlayback
{
    private readonly CommandLog? _log;
    private readonly Action? _direct;
    private readonly long _end;
    private int _next;

    /// <summary>The simulation playing the match back.</summary>
    public Simulation Sim { get; }

    /// <summary>The tick the match ended on, where the replay stops.</summary>
    public long End => _log?.Ticks ?? _end;

    /// <summary>The replay has played to the end of the match.</summary>
    public bool AtEnd => Sim.Tick >= End;

    /// <summary>How far through the match the replay is, in thousandths (1000 at the end).</summary>
    public int Permille => End > 0 ? (int)Math.Min(1000, Sim.Tick * 1000 / End) : 1000;

    /// <summary>
    /// Sets up <paramref name="log"/> to play back, with the game's own data unless given other content. Throws
    /// <see cref="InvalidOperationException"/> if the log was recorded with other game data, which would not play back
    /// the same.
    /// </summary>
    public ReplayPlayback(CommandLog log, ContentDb? content = null)
    {
        _log = log;
        Sim = log.CreateSimulation(content);
        Sim.Outbox = Drop;
    }

    /// <summary>
    /// A staged match played the same way (the intro film, see <see cref="Cinematics.IntroFilm"/>): <paramref name="sim"/>
    /// stepped to tick <paramref name="end"/>, with <paramref name="direct"/> called before each tick to give that tick's
    /// orders (with <see cref="Simulation.Enqueue"/>). Orders from anyone else are dropped, as in a replay.
    /// </summary>
    internal ReplayPlayback(Simulation sim, long end, Action direct)
    {
        Sim = sim;
        _end = end;
        _direct = direct;
        Sim.Outbox = Drop;
    }

    /// <summary>Plays one tick of the match: the commands carried out on it, then the tick. False at the end.</summary>
    public bool Step()
    {
        if (AtEnd) return false;
        _direct?.Invoke();
        while (_log != null && _next < _log.Commands.Count && _log.Commands[_next].Tick <= Sim.Tick)
        {
            var c = _log.Commands[_next++];
            if (c.Tick < Sim.Tick) throw new InvalidOperationException($"Command at tick {c.Tick} is in the past");
            Sim.Enqueue(c.Tick, c.Command);
        }
        Sim.Step();
        return true;
    }

    /// <summary>Plays up to <paramref name="maxTicks"/> ticks, stopping at the end. Returns how many it played.</summary>
    public int Advance(int maxTicks)
    {
        int played = 0;
        while (played < maxTicks && Step()) played++;
        return played;
    }

    /// <summary>Plays on to <paramref name="tick"/> (or the end, if that comes first). Returns how many ticks it played.</summary>
    public int SkipTo(long tick) => Advance((int)Math.Clamp(Math.Min(tick, End) - Sim.Tick, 0, int.MaxValue));

    private static void Drop(Command _) { }
}
