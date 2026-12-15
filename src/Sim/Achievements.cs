using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;

namespace Rts.Sim;

/// <summary>
/// Achievements (issue #407): which of the data's <see cref="AchievementDef"/>s a player earned in a match. Checked once
/// the match is over for them (it has ended, or they are out), from the match's result and its
/// <see cref="MatchStats"/>. It only reads the game, so it never changes the state hash. Test mode earns none; the game
/// also leaves out the tutorial and watched replays, and keeps what was earned on the player's PC.
/// </summary>
public static class Achievements
{
    /// <summary>
    /// The achievements <paramref name="player"/> earned, in the data's order; none if they are not in the match, the
    /// match is not over for them, or it is a test mode match.
    /// </summary>
    /// <param name="levelOf">Each rival's computer level, or null for a person.</param>
    public static List<AchievementDef> Earned(Simulation sim, int player, Func<int, AiLevel?> levelOf)
    {
        var earned = new List<AchievementDef>();
        var match = sim.Match;
        if (sim.TestMode || !match.Players.Contains(player) || (!match.Over && match.InPlay(player))) return earned;
        foreach (var a in sim.Content.Achievements)
            if (Meets(sim, player, a, levelOf)) earned.Add(a);
        return earned;
    }

    /// <summary>True if <paramref name="player"/>'s finished match asks for everything <paramref name="a"/> needs.</summary>
    public static bool Meets(Simulation sim, int player, AchievementDef a, Func<int, AiLevel?> levelOf)
    {
        var match = sim.Match;
        bool won = match.Over && match.Winner == player;
        if (a.Win)
        {
            if (!won) return false;
            switch (a.Way)
            {
                case WinWay.Conquest when match.ByDominion || match.ByAscendancy:
                case WinWay.Dominion when !match.ByDominion:
                case WinWay.Ascendancy when !match.ByAscendancy:
                    return false;
            }
        }
        if (a.Faction != null && sim.FactionOf(player) != a.Faction) return false;
        int rivals = 0;
        foreach (int p in match.Players)
        {
            if (p == player) continue;
            rivals++;
            if (a.Level is { } level && levelOf(p) is { } theirs && theirs < level) return false;
        }
        if (rivals < a.Rivals) return false;
        if (a.Minutes > 0)
        {
            long end = match.InPlay(player) ? match.EndTick : match.OutAt(player);
            if (end < 0 || end > (long)a.Minutes * 60 * Simulation.TicksPerSecond) return false;
        }
        var stats = sim.Stats;
        var now = stats.Take(player);
        return now.Kills >= a.Kills && Math.Max(stats.PeakArmy(player), now.Soldiers) >= a.PeakArmy
            && stats.Built(player) >= a.Built && now.Gathered >= a.Gathered && now.Techs >= a.Techs
            && stats.Trained(player) >= a.Trained && (a.MaxLost < 0 || stats.Lost(player) <= a.MaxLost);
    }
}
