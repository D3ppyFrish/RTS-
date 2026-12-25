using Rts.Sim.Content;

namespace Rts.Sim;

/// <summary>
/// Who leads each player (see <see cref="LeaderDef"/>, <c>data/leaders.json</c>), and what they say to their rivals. A
/// computer player names its leader once at the start (<see cref="LeaderCommand"/>), so a replay or a saved game shows the
/// same leaders; its leader's lines (<see cref="LeaderSaysCommand"/>) reach every other player in the match as an alert
/// (<see cref="GameEventKind.LeaderSays"/>), at most one every <see cref="SayTicks"/> from each player. A leader changes
/// nothing in the rules: how a computer player plays by its temperament is its own doing (see <c>AI/AiPlayer.Leader.cs</c>),
/// so the leaders are not part of the state hash.
/// </summary>
public sealed class LeaderSystem
{
    /// <summary>A player's leader says at most one thing in this long (ticks).</summary>
    public const int SayTicks = 15 * Simulation.TicksPerSecond;

    private readonly Simulation _sim;
    private readonly int[] _leader = new int[Simulation.WildPlayer];
    private readonly long[] _said = new long[Simulation.WildPlayer];

    public LeaderSystem(Simulation sim)
    {
        _sim = sim;
        for (int p = 0; p < _leader.Length; p++) (_leader[p], _said[p]) = (-1, long.MinValue / 2);
    }

    /// <summary>The leader of player <paramref name="player"/>, or null if they have none (a person, or a computer player without one).</summary>
    public LeaderDef? Of(int player) =>
        player >= 0 && player < _leader.Length && _leader[player] >= 0 ? _sim.Content.Leaders[_leader[player]] : null;

    private readonly bool[] _computer = new bool[Simulation.WildPlayer];

    /// <summary>True if player <paramref name="player"/> is a computer player (it said so with a <see cref="ComputerCommand"/>).</summary>
    public bool IsComputer(int player) => player >= 0 && player < _computer.Length && _computer[player];

    internal void Apply(ComputerCommand c)
    {
        if (c.PlayerId >= 0 && c.PlayerId < _computer.Length) _computer[c.PlayerId] = true;
    }

    internal void Apply(LeaderCommand c)
    {
        if (c.PlayerId < 0 || c.PlayerId >= _leader.Length) return;
        if (c.Leader >= -1 && c.Leader < _sim.Content.Leaders.Count) _leader[c.PlayerId] = c.Leader;
    }

    internal void Apply(LeaderSaysCommand c)
    {
        if (Of(c.PlayerId) is not { } leader || c.Line < 0 || c.Line >= leader.Lines.Count) return;
        if (_sim.Tick - _said[c.PlayerId] < SayTicks) return;
        _said[c.PlayerId] = _sim.Tick;
        foreach (int p in _sim.Match.Players)
            if (p != c.PlayerId) _sim.Events.LeaderSays(p, c.PlayerId, leader.Index, c.Line);
    }
}
