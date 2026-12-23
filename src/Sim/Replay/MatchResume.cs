using System;
using System.Collections.Generic;
using Rts.Sim.AI;
using Rts.Sim.Content;

namespace Rts.Sim.Replay;

/// <summary>
/// Resumes a saved game (issue #379): a match's command log, saved part way, played back on a fresh simulation from the
/// start to the tick it was saved at, a few ticks at a time (see <see cref="Advance"/>), so that a game can show its
/// progress. Its computer players (the log's <see cref="CommandLog.Computers"/>) play along as they did in the match,
/// thinking before every tick, but what they order is dropped, since the log already holds it: they come out of it with
/// the same memory and plans they had when the game was saved. Once <see cref="Done"/>, the simulation records on into
/// a copy of the log (see <see cref="CommandLog.Continue"/>), so a later save, and the replay at the end, hold the whole match.
/// </summary>
public sealed class MatchResume
{
    private readonly CommandLog _log;
    private readonly List<AiPlayer> _computers = new();
    private int _next;

    /// <summary>The simulation being played to the saved tick.</summary>
    public Simulation Sim { get; }
    /// <summary>The computer players, caught up as far as the simulation is.</summary>
    public IReadOnlyList<AiPlayer> Computers => _computers;
    /// <summary>The tick the game was saved at.</summary>
    public long Target => _log.Ticks;
    /// <summary>The simulation is at the tick the game was saved at, and records on.</summary>
    public bool Done { get; private set; }

    /// <summary>Starts resuming <paramref name="log"/>, with the game's own data unless given other content.</summary>
    public MatchResume(CommandLog log, ContentDb? content = null)
    {
        _log = log;
        Sim = log.CreateSimulation(content);
        foreach (var (player, level, leader) in log.Computers) _computers.Add(new AiPlayer(player, log.Seed, level, leader));
        if (Target <= 0) Finish();
    }

    /// <summary>
    /// Plays on up to <paramref name="maxTicks"/> ticks toward the saved tick. Returns true once there (<see cref="Done"/>).
    /// </summary>
    public bool Advance(int maxTicks)
    {
        if (Done) return true;
        for (int i = 0; i < maxTicks && Sim.Tick < Target; i++)
        {
            while (_next < _log.Commands.Count && _log.Commands[_next].Tick <= Sim.Tick)
                Sim.Schedule(Sim.Tick, _log.Commands[_next++].Command);
            foreach (var ai in _computers) ai.Think(Sim, Drop);
            Sim.Step();
        }
        if (Sim.Tick >= Target) Finish();
        return Done;
    }

    /// <summary>Plays all the way to the saved tick.</summary>
    public MatchResume PlayAll()
    {
        while (!Advance(int.MaxValue)) { }
        return this;
    }

    /// <summary>
    /// Whether the state reached is the one the game was saved in: true when the log has no hash to check against. False
    /// means the game's rules or data changed since it was saved, so the match plays on but not as it would have.
    /// </summary>
    public bool Matches => _log.StateHash is not { } hash || !Done || Sim.StateHash() == hash;

    private static void Drop(Command _) { }

    private void Finish()
    {
        Done = true;
        Sim.Recording = _log.Continue(before: Target);
        // Orders given before the save but not yet carried out (while paused, say) go back in the queue, and are
        // recorded when carried out.
        for (; _next < _log.Commands.Count; _next++) Sim.Schedule(_log.Commands[_next].Tick, _log.Commands[_next].Command);
    }

    /// <summary>
    /// The match as it stands, as a saved game: <paramref name="sim"/>'s recording so far, the orders queued and not
    /// yet carried out, the player at the keyboard (<paramref name="you"/>), the computer players and the state hash.
    /// The recording itself is left as it is. Throws if the match is not recorded (see <see cref="Simulation.Recording"/>).
    /// </summary>
    public static CommandLog Save(Simulation sim, int you, IEnumerable<AiPlayer> computers)
    {
        var recording = sim.Recording ?? throw new InvalidOperationException("Only a recorded match can be saved");
        var saved = recording.Continue();
        saved.Ticks = sim.Tick;
        saved.You = you;
        saved.Computers.Clear();
        foreach (var ai in computers) saved.Computers.Add((ai.Player, ai.Level, ai.LeaderId));
        saved.Computers.Sort((a, b) => a.Player.CompareTo(b.Player));
        saved.StateHash = sim.StateHash();
        foreach (var queued in sim.Queued()) saved.Add(queued.Tick, queued.Command);
        return saved;
    }
}
