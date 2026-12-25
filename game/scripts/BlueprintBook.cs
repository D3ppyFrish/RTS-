using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim.Economy;

namespace Rts.Game;

/// <summary>
/// Your town blueprints, kept between matches in user://blueprints.cfg: the ones you saved from your towns, and which
/// blueprints (yours and the ready-made ones) your town governors may build. How a blueprint is laid out and built is
/// the core's rule (<see cref="EconomySystem.LayOut"/>, <see cref="Rts.Sim.BlueprintCommand"/>); this only remembers
/// them. A scripted or screenshot run (<see cref="GameSettings.UseSaved"/> false) starts with none and saves nothing,
/// though what it saves is kept for the rest of the run.
/// </summary>
public static class BlueprintBook
{
    private const string File = "user://blueprints.cfg";
    private const string SavedSection = "saved", GovernorSection = "governor";

    /// <summary>The most blueprints kept.</summary>
    public const int Most = 40;

    private static readonly List<Blueprint> SavedList = new();
    private static readonly SortedSet<string> GovernorKeys = new(StringComparer.Ordinal);
    private static bool _loaded;

    /// <summary>The blueprints you saved, oldest first.</summary>
    public static IReadOnlyList<Blueprint> Saved
    {
        get
        {
            Load();
            return SavedList;
        }
    }

    /// <summary>The key a governor choice is kept under: a ready-made blueprint's id, or a saved one's name.</summary>
    public static string ReadyKey(string id) => "ready:" + id;

    public static string SavedKey(string name) => "saved:" + name;

    /// <summary>Keeps a blueprint (its name made unique among yours by a number); returns it as kept, or null if you keep too many.</summary>
    public static Blueprint? Add(Blueprint bp)
    {
        Load();
        if (SavedList.Count >= Most) return null;
        string name = bp.Name;
        for (int n = 2; SavedList.Exists(s => s.Name == name); n++)
        {
            string tail = " " + n;
            name = (bp.Name.Length + tail.Length > Blueprint.MaxName ? bp.Name[..(Blueprint.MaxName - tail.Length)] : bp.Name) + tail;
        }
        var kept = name == bp.Name ? bp : new Blueprint(name, bp.Pieces);
        SavedList.Add(kept);
        Save();
        return kept;
    }

    /// <summary>Forgets the saved blueprint with that name (and the governors' choice of it).</summary>
    public static void Remove(string name)
    {
        Load();
        SavedList.RemoveAll(s => s.Name == name);
        GovernorKeys.Remove(SavedKey(name));
        Save();
    }

    /// <summary>A name for the next blueprint saved: "Blueprint N".</summary>
    public static string NextName()
    {
        Load();
        for (int n = SavedList.Count + 1; ; n++)
            if (!SavedList.Exists(s => s.Name == "Blueprint " + n)) return "Blueprint " + n;
    }

    /// <summary>Whether your town governors may build the blueprint kept under <paramref name="key"/>.</summary>
    public static bool ForGovernor(string key)
    {
        Load();
        return GovernorKeys.Contains(key);
    }

    public static void SetGovernor(string key, bool on)
    {
        Load();
        if (on ? !GovernorKeys.Add(key) : !GovernorKeys.Remove(key)) return;
        Save();
    }

    private static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        if (!GameSettings.UseSaved) return;
        var cfg = new ConfigFile();
        if (cfg.Load(File) != Error.Ok) return;
        if (cfg.HasSection(SavedSection))
        {
            // Kept as "1" = "Name|house:0:0,...", in the order saved.
            var keys = new List<string>(cfg.GetSectionKeys(SavedSection));
            keys.Sort((a, b) => int.TryParse(a, out int x) && int.TryParse(b, out int y) ? x.CompareTo(y) : string.CompareOrdinal(a, b));
            foreach (var k in keys)
            {
                var text = (string)cfg.GetValue(SavedSection, k, "");
                int bar = text.IndexOf('|');
                if (bar <= 0) continue;
                try
                {
                    var bp = Blueprint.Parse(text[..bar], text[(bar + 1)..]);
                    if (bp.Pieces.Count > 0 && !SavedList.Exists(s => s.Name == bp.Name)) SavedList.Add(bp);
                }
                catch (FormatException) { }
            }
        }
        if (cfg.HasSectionKey(GovernorSection, "chosen"))
            foreach (var k in (string[])cfg.GetValue(GovernorSection, "chosen", Array.Empty<string>()))
                GovernorKeys.Add(k);
    }

    private static void Save()
    {
        if (!GameSettings.UseSaved) return;
        var cfg = new ConfigFile();
        for (int k = 0; k < SavedList.Count; k++) cfg.SetValue(SavedSection, (k + 1).ToString(), SavedList[k].Name + "|" + SavedList[k].PiecesText());
        var chosen = new string[GovernorKeys.Count];
        GovernorKeys.CopyTo(chosen);
        cfg.SetValue(GovernorSection, "chosen", chosen);
        cfg.Save(File);
    }
}
