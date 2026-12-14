using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using Rts.Sim.Replay;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// The maps folder (issue #389): handmade maps made in the map editor (see <see cref="MapEditorScreen"/>), saved by
/// name as NAME.rtsmap in user://maps (on Windows, %APPDATA%\Godot\app_userdata\RTS\maps) or the folder --maps=DIR
/// gives. A name is 1 to 64 letters, digits, '-' and '_' (see <see cref="CommandLog.IsMapName"/>), so that replays and
/// saved games can name the map they were played on.
/// </summary>
public static class Maps
{
    public const string DefaultFolder = "user://maps";
    public const string Extension = ".rtsmap";

    /// <summary>The folder maps are kept in (set from --maps=DIR).</summary>
    public static string Folder { get; set; } = DefaultFolder;

    private static string Dir => ProjectSettings.GlobalizePath(Folder);

    /// <summary>Lets replays and saved games load their handmade map from this folder (see <see cref="CommandLog.MapLoader"/>).</summary>
    public static void Use(string? folder)
    {
        if (folder != null) Folder = folder;
        CommandLog.MapLoader = name => Load(name, out _);
    }

    /// <summary>The path of the map with this name.</summary>
    public static string PathOf(string name) => System.IO.Path.Combine(Dir, name + Extension);

    /// <summary>A map's name made fit to save under: spaces to '_', anything else not allowed dropped, at most 64 long (empty if nothing is left).</summary>
    public static string Clean(string name)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char c in name.Trim())
        {
            char k = c == ' ' ? '_' : c;
            if (CommandLog.IsMapName(k.ToString())) sb.Append(k);
            if (sb.Length == 64) break;
        }
        return sb.ToString();
    }

    /// <summary>Every saved map's name and how many starts it has, by name.</summary>
    public static List<(string Name, int Starts)> List()
    {
        var maps = new List<(string, int)>();
        try
        {
            if (!Directory.Exists(Dir)) return maps;
            var files = Directory.GetFiles(Dir, "*" + Extension);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (var file in files)
            {
                string name = System.IO.Path.GetFileNameWithoutExtension(file);
                if (!CommandLog.IsMapName(name)) continue;
                var map = Load(name, out _);
                if (map != null) maps.Add((name, map.Starts.Count));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PrintErr($"Could not list the maps in {Dir}: {e.Message}");
        }
        return maps;
    }

    /// <summary>The saved map with this name, freshly loaded, or null (with the problem in <paramref name="problem"/>).</summary>
    public static RegionMap? Load(string name, out string? problem)
    {
        problem = null;
        if (!CommandLog.IsMapName(name)) { problem = $"{name} is not a map's name"; return null; }
        try
        {
            using var file = File.OpenRead(PathOf(name));
            return RegionMap.Load(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or EndOfStreamException)
        {
            problem = e.Message;
            return null;
        }
    }

    /// <summary>Saves the map under this name (over any map of that name). Null if it was saved, else the problem.</summary>
    public static string? Save(RegionMap map, string name)
    {
        if (!CommandLog.IsMapName(name)) return "A map's name is letters, digits, - and _ only";
        try
        {
            Directory.CreateDirectory(Dir);
            string path = PathOf(name), part = path + ".part";
            using (var file = File.Create(part)) map.Save(file);
            File.Move(part, path, overwrite: true);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return e.Message;
        }
    }
}
