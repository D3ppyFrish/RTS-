using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim;

/// <summary>
/// Who is still in the match, and who won. Every player given a town hall at match start
/// (<see cref="Simulation.PlaceStartingBuildings"/>) is in the match. A player with no finished town hall
/// left standing is out (with <see cref="Simulation.Landfall"/>, one whose camp is still being built is in), and so is a player who surrenders (<see cref="SurrenderCommand"/>). When one
/// player (or one team of allies, see <see cref="AllianceSystem"/>) is left in, they win. If the last players go out on the same tick, the match ends in a draw. A
/// match with fewer than two players (a sandbox, most tests) never ends. Checked at the end of every tick. With
/// <see cref="Simulation.Dominion"/> on, a player holding most of the ancient sites long enough wins at once
/// (<see cref="World.DominionSystem"/>), and so does a player whose great work stands finished long enough
/// (<see cref="World.AscendancySystem"/>). In Survival (<see cref="Simulation.Survival"/>) the one player in the match
/// holds out until they have no town hall left or surrender, and nobody wins.
/// </summary>
public sealed class MatchSystem
{
    private readonly Simulation _sim;
    private readonly List<int> _players = new();
    // The tick each player went out on (by their place in _players), or -1 while they are in.
    private readonly List<long> _outAt = new();
    private readonly int[] _halls = new int[Simulation.WildPlayer];
    // By player: out of the match (kept with _outAt, for Beaten, which every check of who fights whom asks).
    private readonly bool[] _gone = new bool[Simulation.WildPlayer];

    public MatchSystem(Simulation sim)
    {
        _sim = sim;
    }

    /// <summary>The players in the match, in order.</summary>
    public IReadOnlyList<int> Players => _players;
    /// <summary>True once the match has ended, with a winner or in a draw.</summary>
    public bool Over { get; private set; }
    /// <summary>
    /// The player who won, or -1 (no result yet, or a draw). With teams (see <see cref="AllianceSystem"/>) the whole team
    /// wins: this is the first of them still in (or the one who won it outright), and <see cref="Won"/> says who else did.
    /// </summary>
    public int Winner { get; private set; } = -1;

    /// <summary>True if the match is over and the player's side won it: the winner or one of the winner's allies.</summary>
    public bool Won(int player) => Over && Winner >= 0 && (player == Winner || _sim.Allies.Allied(player, Winner));
    /// <summary>True if the winner won by dominion, holding most of the ancient sites (see <see cref="World.DominionSystem"/>).</summary>
    public bool ByDominion { get; private set; }
    /// <summary>True if the winner won by ascendancy, their great work standing long enough (see <see cref="World.AscendancySystem"/>).</summary>
    public bool ByAscendancy { get; private set; }
    /// <summary>The tick the match ended on, or -1.</summary>
    public long EndTick { get; private set; } = -1;

    /// <summary>Puts the player in the match (match setup).</summary>
    internal void Join(int player)
    {
        if (player < 0 || player >= Simulation.WildPlayer || _players.Contains(player)) return;
        int at = 0;
        while (at < _players.Count && _players[at] < player) at++;
        _players.Insert(at, player);
        _outAt.Insert(at, -1);
    }

    /// <summary>True if the player is in the match and has not gone out.</summary>
    public bool InPlay(int player)
    {
        int k = _players.IndexOf(player);
        return k >= 0 && _outAt[k] < 0;
    }

    /// <summary>
    /// True if the player has gone out of a match that goes on without them (issue #614). A beaten side lays down its
    /// arms: what is left of its army and town no longer fights anyone and nobody fights it (<see cref="TruceSystem.Hostile"/>),
    /// so the sides still in fight each other. In four-player matches the winner's armies used to spend minutes cutting
    /// down the soldiers and houses of a side already out (28 of a wave of 70 in one free-for-all), while the last
    /// rival rebuilt. Once the match is over, false again.
    /// </summary>
    public bool Beaten(int player) => !Over && (uint)player < (uint)_gone.Length && _gone[player];

    private void GoOut(int k)
    {
        _outAt[k] = _sim.Tick;
        if ((uint)_players[k] < (uint)_gone.Length) _gone[_players[k]] = true;
    }

    /// <summary>The tick the player went out on, or -1 if they are still in (or never played).</summary>
    public long OutAt(int player)
    {
        int k = _players.IndexOf(player);
        return k >= 0 ? _outAt[k] : -1;
    }

    /// <summary>A surrender: the player is out from this tick on (who won is settled at the end of the tick).</summary>
    internal void Apply(SurrenderCommand c)
    {
        if (Over) return;
        int k = _players.IndexOf(c.PlayerId);
        if (k >= 0 && _outAt[k] < 0) GoOut(k);
    }

    /// <summary>The player held most of the ancient sites long enough: they win, and every other player still in goes out.</summary>
    internal void WinByDominion(int player)
    {
        if (WinOutright(player)) ByDominion = true;
    }

    /// <summary>The player's great work stood long enough: they win, and every other player still in goes out.</summary>
    internal void WinByAscendancy(int player)
    {
        if (WinOutright(player)) ByAscendancy = true;
    }

    /// <summary>The player wins at once and everyone else still in goes out; false if the match is over or they are out.</summary>
    private bool WinOutright(int player)
    {
        if (Over || !InPlay(player)) return false;
        for (int k = 0; k < _players.Count; k++)
            if (_players[k] != player && _outAt[k] < 0 && !_sim.Allies.Allied(player, _players[k])) GoOut(k);
        Over = true;
        Winner = player;
        EndTick = _sim.Tick;
        return true;
    }

    internal void Step()
    {
        if (Over) return;
        if (_sim.Survival >= 0)
        {
            StepSurvival();
            return;
        }
        if (_sim.Mission != null && StepMission()) return;
        if (_players.Count < 2) return;
        System.Array.Clear(_halls);
        foreach (var b in _sim.Buildings.All)
            if (b.Active && b.Def.Kind == BuildingKind.TownHall && b.Owner >= 0 && b.Owner < _halls.Length) _halls[b.Owner]++;
        int left = 0, last = -1;
        for (int k = 0; k < _players.Count; k++)
        {
            if (_outAt[k] >= 0) continue;
            // A Landfall camp still being built keeps its side in (see World.LandfallSystem).
            if (_halls[_players[k]] == 0 && (!_sim.Landfall || _sim.Landings.Camp(_players[k]) == null))
            {
                GoOut(k);
                continue;
            }
            // Allies still in count as one side: the first of them stands for the team.
            if (left > 0 && _sim.Allies.Allied(last, _players[k])) continue;
            left++;
            last = _players[k];
        }
        if (left > 1) return;
        Over = true;
        Winner = last;
        EndTick = _sim.Tick;
    }

    /// <summary>
    /// A story mission (see <see cref="World.CampaignSystem"/>): won, the player wins at once; lost (or surrendered), the
    /// match ends with them out, won by the one other side still in if there is one. True if that settled the tick; false
    /// to go on as in any match (the rival's last town hall down wins the mission too).
    /// </summary>
    private bool StepMission()
    {
        var story = _sim.Campaign;
        int p = World.CampaignSystem.Player;
        int k = _players.IndexOf(p);
        if (k < 0)
        {
            // Never in the match (no start for them): over as soon as the mission is.
            if (story.Failed || story.Finished) (Over, EndTick) = (true, _sim.Tick);
            return true;
        }
        if (story.Finished)
        {
            WinOutright(p);
            return true;
        }
        if (!story.Failed && _outAt[k] < 0) return _players.Count < 2;
        if (_outAt[k] < 0) GoOut(k);
        int left = 0, last = -1;
        for (int j = 0; j < _players.Count; j++)
            if (_outAt[j] < 0) (left, last) = (left + 1, _players[j]);
        Over = true;
        Winner = left == 1 ? last : -1;
        EndTick = _sim.Tick;
        return true;
    }

    /// <summary>
    /// Survival (see <see cref="World.SurvivalSystem"/>): the match ends, won by nobody, once the survivor surrendered or
    /// has no finished town hall left.
    /// </summary>
    private void StepSurvival()
    {
        int k = _players.IndexOf(_sim.Survival);
        if (k < 0) return;
        if (_outAt[k] < 0 && (_sim.Economy.TownHall(_sim.Survival) != null || _sim.Landfall && _sim.Landings.Camp(_sim.Survival) != null)) return;
        if (_outAt[k] < 0) GoOut(k);
        Over = true;
        Winner = -1;
        EndTick = _sim.Tick;
    }

    public ulong ComputeHash()
    {
        ulong h = 0xCBF29CE484222325UL;
        for (int k = 0; k < _players.Count; k++)
            h = (h ^ (ulong)_players[k] ^ (ulong)_outAt[k] << 8) * 0x100000001B3UL;
        return h ^ (ulong)(Winner + 1) << 56 ^ (ulong)EndTick ^ (ByDominion ? 0x40000000000000UL : 0)
            ^ (ByAscendancy ? 0x20000000000000UL : 0);
    }
}
