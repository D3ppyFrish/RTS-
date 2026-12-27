using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Replay;

namespace Rts.Sim.AI;

/// <summary>How a match between computer players ended.</summary>
/// <param name="Log">The match as a command log: replaying it plays the same match.</param>
/// <param name="Winner">The player who won, or -1 (a draw, or nobody had won when time ran out).</param>
/// <param name="EndTick">The tick the match was decided on, or -1 if time ran out first.</param>
public sealed record AiMatchResult(CommandLog Log, int Winner, long EndTick)
{
    /// <summary>The match as it ended (who is still alive, say), or null.</summary>
    public Simulation? Final { get; init; }
}

/// <summary>
/// Plays computer players (<see cref="AiPlayer"/>) against each other from the usual start (see
/// <see cref="Simulation.SetUpUsualStart"/>): a town hall and four of every unit type that is trained for
/// each player, the monster lairs and the city-states' towns. The match runs until one player is left in
/// it (see <see cref="MatchSystem"/>) or time runs out, and is recorded as it goes (see
/// <see cref="Simulation.Recording"/>).
/// </summary>
public static class AiMatch
{

    /// <param name="levels">
    /// Each player's level, in the order of <see cref="MatchSystem.Players"/> (the last one given for the
    /// rest); <see cref="AiLevel.Classic"/> for everyone if not given.
    /// </param>
    /// <param name="fog">Play with fog of war (see <see cref="Simulation.Fog"/>).</param>
    /// <param name="dayNight">Play with day, night and weather (see <see cref="Simulation.DayNight"/>), from <paramref name="dayStart"/>.</param>
    /// <param name="dominion">Play with dominion, the ancient sites' win (see <see cref="Simulation.Dominion"/>).</param>
    /// <param name="awakening">Play with the Awakening, the dark power waking late on (see <see cref="Simulation.Awakening"/>).</param>
    /// <param name="landfall">Play with the Landfall start, coming ashore by ship (see <see cref="Simulation.Landfall"/>).</param>
    /// <param name="worldEvents">Play with world events (see <see cref="Simulation.WorldEvents"/>).</param>
    /// <param name="factions">The faction each player plays, by player id (see <see cref="Simulation.SetFaction(int, string)"/>); null, or a null entry, for the factions in data order.</param>
    /// <param name="players">How many computer players: the map gets a start for each (see <see cref="World.RegionGenerator.MaxStarts"/>), a free-for-all.</param>
    /// <param name="survival">Play Survival with this player holding out alone (see <see cref="Simulation.Survival"/>), or -1.</param>
    /// <param name="leaders">
    /// Each computer player's leader (see <see cref="AiPlayer.Leader"/>), in the order of <see cref="MatchSystem.Players"/>: a
    /// leader's id, <see cref="AiPlayer.AnyLeader"/> for one by chance, or null for none. Null, or a missing entry, for one by
    /// chance, as in the game.
    /// </param>
    /// <param name="mission">Play this story mission (see <see cref="Simulation.Mission"/>), or null.</param>
    /// <param name="conquest">Play this conquest battle (see <see cref="Simulation.ConquestBattle"/>, <see cref="World.ConquestBattle.Encode"/>), or null.</param>
    /// <param name="aiSeed">The computer players' own seed, if not the match's (the same land, played differently).</param>
    /// <param name="teams">Each player's team, by player id (see <see cref="AllianceSystem"/>), or null for a free-for-all.</param>
    /// <param name="noCombos">Play without combo moves (see <see cref="Units.CombatSystem.Teamwork"/>).</param>
    /// <param name="watch">Called before every tick with the match as it stands and the computer players, to report on it (it must change nothing).</param>
    public static AiMatchResult Play(ulong seed, int sizeX, int sizeY, int sizeZ, long maxTicks, ContentDb? content = null,
        IReadOnlyList<AiLevel>? levels = null, bool fog = false, bool dayNight = false, int dayStart = Conditions.StartMinute,
        Action<Simulation, IReadOnlyList<AiPlayer>>? watch = null, bool dominion = false,
        bool awakening = false, IReadOnlyList<string?>? factions = null, int players = 2, bool landfall = false,
        IReadOnlyList<string?>? leaders = null, int survival = -1, string? mission = null, bool worldEvents = false, string? conquest = null, ulong? aiSeed = null,
        IReadOnlyList<int>? teams = null, bool noCombos = false)
    {
        content ??= ContentDb.Default;
        var log = CommandLog.UsualStart(seed, sizeX, sizeY, sizeZ, content, fog, dayNight, dayStart,
            dominion: dominion, awakening: awakening, factions: factions, players: players, landfall: landfall, survival: survival,
            mission: mission, worldEvents: worldEvents, conquest: conquest, teams: teams, noCombos: noCombos);
        var sim = log.CreateSimulation(content);
        sim.Recording = log;
        var ais = new List<AiPlayer>();
        foreach (int p in sim.Match.Players)
        {
            if (survival >= 0 && p != survival) continue; // Survival: the other starts stay empty
            var level = levels is { Count: > 0 } ? levels[Math.Min(ais.Count, levels.Count - 1)] : AiLevel.Classic;
            var leader = leaders != null && ais.Count < leaders.Count ? leaders[ais.Count] : AiPlayer.AnyLeader;
            ais.Add(new AiPlayer(p, aiSeed ?? seed, level, leader));
        }
        void Issue(Command c) => sim.Schedule(sim.Tick, c);
        while (sim.Tick < maxTicks && !sim.Match.Over)
        {
            watch?.Invoke(sim, ais);
            foreach (var ai in ais) ai.Think(sim, Issue);
            sim.Step();
        }
        return new AiMatchResult(log, sim.Match.Winner, sim.Match.EndTick) { Final = sim };
    }
}
