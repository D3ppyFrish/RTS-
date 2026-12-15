using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Rts.Sim.Content;

namespace Rts.Game;

/// <summary>
/// The achievements earned on this PC (issue #407), kept between sessions in user://achievements.cfg: each one's id
/// and the day it was first earned. Which ones a match earns is the core's rule (<see cref="Rts.Sim.Achievements"/>);
/// this only remembers them. A scripted or screenshot run (<see cref="GameSettings.UseSaved"/> false) starts with none
/// and saves nothing, though what it earns is still shown for the rest of the run.
/// </summary>
public static class AchievementBook
{
    private const string File = "user://achievements.cfg";
    private const string Section = "earned";

    private static readonly SortedDictionary<string, string> Earned = new(StringComparer.Ordinal);
    private static bool _loaded;

    /// <summary>The day <paramref name="def"/> was first earned (yyyy-MM-dd), or null if it has not been.</summary>
    public static string? EarnedOn(AchievementDef def)
    {
        Load();
        return Earned.TryGetValue(def.Id, out var day) ? day : null;
    }

    /// <summary>How many of <paramref name="all"/> have been earned.</summary>
    public static int Count(IReadOnlyList<AchievementDef> all)
    {
        int n = 0;
        foreach (var a in all)
            if (EarnedOn(a) != null) n++;
        return n;
    }

    /// <summary>Notes a match's achievements as earned today; returns the ones earned for the first time.</summary>
    public static List<AchievementDef> Record(IReadOnlyList<AchievementDef> earned)
    {
        Load();
        var fresh = new List<AchievementDef>();
        string today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        foreach (var a in earned)
            if (Earned.TryAdd(a.Id, today)) fresh.Add(a);
        if (fresh.Count > 0) Save();
        return fresh;
    }

    private static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        if (!GameSettings.UseSaved) return;
        var cfg = new ConfigFile();
        if (cfg.Load(File) != Error.Ok || !cfg.HasSection(Section)) return;
        foreach (var id in cfg.GetSectionKeys(Section))
            Earned[id] = (string)cfg.GetValue(Section, id, "");
    }

    private static void Save()
    {
        if (!GameSettings.UseSaved) return;
        var cfg = new ConfigFile();
        foreach (var (id, day) in Earned) cfg.SetValue(Section, id, day);
        cfg.Save(File);
    }
}
