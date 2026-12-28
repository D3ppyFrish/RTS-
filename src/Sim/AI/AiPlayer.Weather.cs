using System;
using System.Collections.Generic;

namespace Rts.Sim.AI;

// Wet ground, from Normal up: a wave does not set out across mud in the rain. While it rains or storms on muddy ground
// (Conditions.MuddyFrom) the army waits at home for the ground to dry, unless it is far stronger than the enemy it
// knows of, and for no longer than MudHoldTicks at a time; a wave already out keeps going. The classic player marches
// whatever the weather.
//
// A gale, from Normal up: a wave that is mostly archers and other shooters does not march into the wind, where its shots
// would miss and the enemy's ride the wind at it. While a gale blows from where it would attack toward where its wave
// stands (within 45 degrees), it waits at home for the gale to pass, unless it is twice as strong, and for no longer than
// GaleHoldTicks; a wave of soldiers that fight hand to hand goes, and so does one with the wind at its back.
public sealed partial class AiPlayer
{
    /// <summary>Longest a wave of shooters waits at home for a gale in its face to pass: two hours of the day.</summary>
    public const int GaleHoldTicks = 2 * Conditions.HourTicks;

    private long _galeSince = -1;

    /// <summary>
    /// True if the wave (<paramref name="wave"/>, unit ids, worth <paramref name="mine"/>) should wait at home before it
    /// sets out for (gx, gz) against <paramref name="theirs"/>: for mud (<see cref="MudHolds"/>) or for a gale in its face
    /// (<see cref="GaleHolds"/>).
    /// </summary>
    private bool WeatherHolds(Simulation sim, List<int> wave, (int X, int Z) goal, long mine, long theirs) =>
        MudHolds(sim, mine, theirs) | GaleHolds(sim, wave, goal, mine, theirs);

    /// <summary>
    /// True if at least half of the units of <paramref name="wave"/> shoot, and the gale would blow in their faces on the
    /// way from where they stand (on average) to <paramref name="goal"/>.
    /// </summary>
    public static bool IntoGale(Simulation sim, List<int> wave, (int X, int Z) goal)
    {
        if (!sim.Conditions.Windy || wave.Count == 0) return false;
        var u = sim.Units;
        long sx = 0, sz = 0;
        int n = 0, shooters = 0;
        foreach (int id in wave)
        {
            int i = u.IndexOf(id);
            if (i < 0) continue;
            n++;
            sx += u.X[i].FloorToInt();
            sz += u.Z[i].FloorToInt();
            if (sim.Content.Units[u.Def[i]].IsRanged) shooters++;
        }
        if (n == 0 || shooters * 2 < n) return false;
        return sim.Conditions.Wind((int)(sx / n), (int)(sz / n), goal.X, goal.Z) < 0;
    }

    /// <summary>
    /// True if a wave of shooters should wait at home for the gale in its face to pass (see <see cref="IntoGale"/>): not
    /// when it is twice as strong, and not for more than <see cref="GaleHoldTicks"/> in a row.
    /// </summary>
    private bool GaleHolds(Simulation sim, List<int> wave, (int X, int Z) goal, long mine, long theirs)
    {
        if (mine > 2 * theirs || !IntoGale(sim, wave, goal))
        {
            _galeSince = -1;
            return false;
        }
        if (_galeSince < 0)
        {
            _galeSince = sim.Tick;
            if (Level >= AiLevel.Hard) Note(sim, $"holds its archers at home while the gale blows from the {Conditions.Quarters[sim.Conditions.WindFrom]} in their faces");
        }
        return sim.Tick - _galeSince < GaleHoldTicks;
    }

    /// <summary>Longest a wave waits at home for the mud to dry: three hours of the day.</summary>
    public const int MudHoldTicks = 3 * Conditions.HourTicks;

    private long _mudSince = -1;

    /// <summary>True if the ground is muddy and it is still raining or storming: no time to march.</summary>
    public static bool Mud(Simulation sim) =>
        sim.Conditions.Wetness >= Conditions.MuddyFrom && sim.Conditions.Weather is Weather.Rain or Weather.Storm;

    /// <summary>
    /// True if a wave worth <paramref name="mine"/> should wait at home for the mud to dry before it sets out
    /// against <paramref name="theirs"/>: only in the mud, not when it is twice as strong, and not for more than
    /// <see cref="MudHoldTicks"/> in a row.
    /// </summary>
    private bool MudHolds(Simulation sim, long mine, long theirs)
    {
        if (!Mud(sim) || mine > 2 * theirs)
        {
            _mudSince = -1;
            return false;
        }
        if (_mudSince < 0)
        {
            _mudSince = sim.Tick;
            if (Level >= AiLevel.Hard) Note(sim, "holds its wave at home while the rain turns the ground to mud");
        }
        return sim.Tick - _mudSince < MudHoldTicks;
    }
}
