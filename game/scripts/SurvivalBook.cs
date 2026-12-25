using System.Collections.Generic;
using Godot;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// The best runs of Survival on this PC (see <see cref="SurvivalRecord"/>), the best first, kept between sessions in
/// user://survival.cfg, one line each. A scripted or screenshot run (<see cref="GameSettings.UseSaved"/> false) starts
/// with none and saves nothing, though it keeps them for the rest of the run.
/// </summary>
public static class SurvivalBook
{
    private const string File = "user://survival.cfg";
    private const string Section = "survival";

    private static readonly List<SurvivalRecord> _best = new();
    private static bool _loaded;

    /// <summary>The best runs, the best first.</summary>
    public static IReadOnlyList<SurvivalRecord> Best
    {
        get
        {
            Load();
            return _best;
        }
    }

    private static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        if (!GameSettings.UseSaved) return;
        var cfg = new ConfigFile();
        if (cfg.Load(File) != Error.Ok) return;
        foreach (var line in ((string)cfg.GetValue(Section, "best", "")).Split('\n'))
            if (SurvivalRecord.Parse(line) is { } r && _best.Count < SurvivalRecord.Kept) _best.Add(r);
    }

    /// <summary>Keeps the run among the best if it is one of them: its place from 1, or 0.</summary>
    public static int Record(SurvivalRecord run)
    {
        Load();
        int place = SurvivalRecord.Keep(_best, run);
        if (place > 0 && GameSettings.UseSaved)
        {
            var cfg = new ConfigFile();
            var lines = new List<string>();
            foreach (var r in _best) lines.Add(r.Encode());
            cfg.SetValue(Section, "best", string.Join("\n", lines));
            cfg.Save(File);
        }
        return place;
    }

    /// <summary>The best runs as a few lines for the start screen: "1. Orcs: 14 waves, score 23,456 (40 min)".</summary>
    public static string Describe(int most = 5)
    {
        var lines = new List<string>();
        for (int k = 0; k < Best.Count && k < most; k++)
        {
            var r = Best[k];
            lines.Add($"{k + 1}. {Capital(r.Faction)}: {r.Waves} waves, score {r.Score:N0} ({r.Seconds / 60} min, {r.Boons.Count} boons)");
        }
        return lines.Count == 0 ? "No runs yet." : string.Join("\n", lines);
    }

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
