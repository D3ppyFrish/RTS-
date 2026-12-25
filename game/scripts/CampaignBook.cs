using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Rts.Sim.Content;

namespace Rts.Game;

/// <summary>
/// The story missions won on this PC, kept between sessions in user://campaign.cfg: each one's id and the day it was first
/// won. Each campaign's first mission is always open; each won opens the next in its campaign (see <see cref="Open"/>). A scripted or screenshot run
/// (<see cref="GameSettings.UseSaved"/> false) starts with none won and saves nothing, though what it wins still opens the
/// next for the rest of the run.
/// </summary>
public static class CampaignBook
{
    private const string File = "user://campaign.cfg";
    private const string Section = "won";

    private static readonly SortedDictionary<string, string> Won = new(StringComparer.Ordinal);
    private static bool _loaded;

    /// <summary>The day the mission was first won (yyyy-MM-dd), or null if it has not been.</summary>
    public static string? WonOn(MissionDef def)
    {
        Load();
        return Won.TryGetValue(def.Id, out var day) ? day : null;
    }

    /// <summary>True if the mission can be played: a campaign's first, or one whose mission before it in its campaign was won.</summary>
    public static bool Open(MissionDef def, IReadOnlyList<MissionDef> all) => def.Previous == null || WonOn(def.Previous) != null;

    /// <summary>How many of <paramref name="all"/> have been won.</summary>
    public static int Count(IReadOnlyList<MissionDef> all)
    {
        int n = 0;
        foreach (var m in all)
            if (WonOn(m) != null) n++;
        return n;
    }

    /// <summary>Notes the mission as won today; true if it was won for the first time.</summary>
    public static bool Record(MissionDef def)
    {
        Load();
        if (!Won.TryAdd(def.Id, DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))) return false;
        Save();
        return true;
    }

    private static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        if (!GameSettings.UseSaved) return;
        var cfg = new ConfigFile();
        if (cfg.Load(File) != Error.Ok || !cfg.HasSection(Section)) return;
        foreach (var id in cfg.GetSectionKeys(Section))
            Won[id] = (string)cfg.GetValue(Section, id, "");
    }

    private static void Save()
    {
        if (!GameSettings.UseSaved) return;
        var cfg = new ConfigFile();
        foreach (var (id, day) in Won) cfg.SetValue(Section, id, day);
        cfg.Save(File);
    }
}
