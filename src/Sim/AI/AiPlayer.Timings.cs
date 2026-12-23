using System.Collections.Generic;
using System.Diagnostics;

namespace Rts.Sim.AI;

/// <summary>
/// Where a computer player's thinking went, by part, for the match runner's <c>--profile</c>: the time each part took
/// in all, the slowest single time of each, and the slowest whole think with the part that took most of it. Timing
/// changes nothing in the match (the clock is read, never used to decide anything).
/// </summary>
public sealed class AiTimings
{
    /// <summary>By part: the time in all and the slowest single time, in <see cref="Stopwatch"/> ticks.</summary>
    public readonly SortedDictionary<string, (long Total, long Slowest)> Parts = new();
    /// <summary>All its thinking, in <see cref="Stopwatch"/> ticks.</summary>
    public long Total;
    /// <summary>The slowest whole think, the tick it was on and its slowest part.</summary>
    public long Slowest, SlowestTick;
    public string SlowestPart = "";
    /// <summary>The slowest part within <see cref="SlowestPart"/> in that think, and its time ("" if none was timed).</summary>
    public string SlowestSub = "";
    public long SlowestSubTicks;

    // This think so far: when it began, and its slowest part.
    internal long ThinkStart;
    internal long ThinkPart, ThinkSub;
    internal string ThinkPartName = "", ThinkSubName = "";

    internal void Add(string part, long took)
    {
        Parts[part] = Parts.TryGetValue(part, out var p) ? (p.Total + took, System.Math.Max(p.Slowest, took)) : (took, took);
        // A part within another ("economy: dock" in "economy") is kept apart: the slowest think names both.
        if (part.Contains(':')) { if (took > ThinkSub) (ThinkSub, ThinkSubName) = (took, part); }
        else if (took > ThinkPart) (ThinkPart, ThinkPartName) = (took, part);
    }

    /// <summary>Clears the slowest think (for the slowest of each span of a match).</summary>
    public void ClearSlowest() => (Slowest, SlowestTick, SlowestPart, SlowestSub, SlowestSubTicks) = (0, 0, "", "", 0);
}

public sealed partial class AiPlayer
{
    /// <summary>Set to time its thinking by part (see <see cref="AiTimings"/>); null, the default, times nothing.</summary>
    public AiTimings? Timings { get; set; }

    // The clock now if it is timed, else 0.
    private long Clock() => Timings != null ? Stopwatch.GetTimestamp() : 0;

    // Adds the time since `since` to the part, and moves `since` on to now.
    private void Lap(string part, ref long since)
    {
        if (Timings == null) return;
        long now = Stopwatch.GetTimestamp();
        Timings.Add(part, now - since);
        since = now;
    }

    private void BeginThink()
    {
        if (Timings == null) return;
        Timings.ThinkStart = Stopwatch.GetTimestamp();
        (Timings.ThinkPart, Timings.ThinkPartName, Timings.ThinkSub, Timings.ThinkSubName) = (0, "", 0, "");
    }

    private void EndThink(long tick)
    {
        if (Timings is not { } t) return;
        long took = Stopwatch.GetTimestamp() - t.ThinkStart;
        t.Total += took;
        if (took > t.Slowest)
        {
            bool within = t.ThinkSubName.StartsWith(t.ThinkPartName + ":", System.StringComparison.Ordinal);
            (t.Slowest, t.SlowestTick, t.SlowestPart) = (took, tick, t.ThinkPartName);
            (t.SlowestSub, t.SlowestSubTicks) = within ? (t.ThinkSubName, t.ThinkSub) : ("", 0);
        }
    }
}
