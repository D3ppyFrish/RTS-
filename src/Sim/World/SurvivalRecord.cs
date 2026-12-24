using System;
using System.Collections.Generic;
using System.Globalization;

namespace Rts.Sim.World;

/// <summary>
/// A run of Survival that ended, for the best runs kept between sessions (see "Survival" in docs/rules.md): who held out,
/// how many waves they beat, the score, how long the town stood, the boons they took (ids, in order) and the map's seed.
/// Kept as one line (<see cref="Encode"/>).
/// </summary>
public sealed record SurvivalRecord(string Faction, int Waves, long Score, int Seconds, IReadOnlyList<string> Boons, ulong Seed)
{
    /// <summary>The most best runs kept.</summary>
    public const int Kept = 10;

    /// <summary>The run of the survivor in <paramref name="sim"/> as it stands.</summary>
    public static SurvivalRecord Of(Simulation sim)
    {
        var boons = new List<string>();
        foreach (var b in sim.Waves.Held) boons.Add(b.Id);
        int p = Math.Max(0, sim.Survival);
        return new SurvivalRecord(sim.FactionOf(p).Id, sim.Waves.Beaten, sim.Waves.Score,
            (int)(sim.Tick / Simulation.TicksPerSecond), boons, sim.Seed);
    }

    public string Encode() => string.Create(CultureInfo.InvariantCulture,
        $"{Faction}|{Waves}|{Score}|{Seconds}|{string.Join(",", Boons)}|{Seed}");

    /// <summary>The record <see cref="Encode"/> wrote, or null.</summary>
    public static SurvivalRecord? Parse(string text)
    {
        var p = text.Trim().Split('|');
        if (p.Length != 6 || p[0].Length == 0) return null;
        var ci = CultureInfo.InvariantCulture;
        if (!int.TryParse(p[1], NumberStyles.Integer, ci, out int waves) || waves < 0) return null;
        if (!long.TryParse(p[2], NumberStyles.Integer, ci, out long score) || score < 0) return null;
        if (!int.TryParse(p[3], NumberStyles.Integer, ci, out int seconds) || seconds < 0) return null;
        if (!ulong.TryParse(p[5], NumberStyles.Integer, ci, out ulong seed)) return null;
        var boons = p[4].Length == 0 ? Array.Empty<string>() : p[4].Split(',');
        return new SurvivalRecord(p[0], waves, score, seconds, boons, seed);
    }

    /// <summary>Better than <paramref name="other"/>: the higher score, then more waves, then the longer stand.</summary>
    public bool Beats(SurvivalRecord other) =>
        Score != other.Score ? Score > other.Score : Waves != other.Waves ? Waves > other.Waves : Seconds > other.Seconds;

    /// <summary>
    /// Puts <paramref name="run"/> among the best runs (best first, at most <see cref="Kept"/>). Its place from 1, or 0 if
    /// it was not good enough to keep.
    /// </summary>
    public static int Keep(List<SurvivalRecord> best, SurvivalRecord run)
    {
        int at = 0;
        while (at < best.Count && !run.Beats(best[at])) at++;
        if (at >= Kept) return 0;
        best.Insert(at, run);
        if (best.Count > Kept) best.RemoveRange(Kept, best.Count - Kept);
        return at + 1;
    }
}
