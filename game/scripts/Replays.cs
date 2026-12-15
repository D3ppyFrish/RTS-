using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using Rts.Sim.Replay;

namespace Rts.Game;

/// <summary>
/// Saves a finished match's command log as a replay: by default in user://replays (on Windows,
/// %APPDATA%\Godot\app_userdata\RTS\replays), or in the folder given with --replays. A replay is watched in the game
/// (the start screen's Replays, or the end of match panel's Watch replay; see <see cref="ReplayBar"/>) and plays back
/// with the match runner: <c>dotnet run --project tools/MatchRunner -- --log=FILE</c>.
/// </summary>
public static class Replays
{
    public const string DefaultFolder = "user://replays";

    /// <summary>Where saved games go (issue #379): on Windows, %APPDATA%\Godot\app_userdata\RTS\saves; change with --saves.</summary>
    public const string SavesFolder = "user://saves";

    /// <summary>The one autosave file in the saves folder, written over every few minutes of a match.</summary>
    public const string AutosaveName = "autosave.log";

    /// <summary>
    /// Writes the log to a new file named after the time and seed, under a comment line saying how the match
    /// went. Returns the file's full path, or null if it could not be written (the error is printed).
    /// </summary>
    public static string? Save(CommandLog log, string comment, string? folder = null, string prefix = "match")
    {
        try
        {
            string dir = ProjectSettings.GlobalizePath(folder ?? DefaultFolder);
            Directory.CreateDirectory(dir);
            string stamp = DateTime.Now.ToString("yyyy-MM-dd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            string path = Path.Combine(dir, $"{prefix}-{stamp}-seed{log.Seed}.log");
            for (int k = 2; File.Exists(path); k++) path = Path.Combine(dir, $"{prefix}-{stamp}-seed{log.Seed}-{k}.log");
            using var w = new StreamWriter(path) { NewLine = "\n" };
            w.WriteLine("# " + comment);
            log.Write(w);
            return path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            GD.PrintErr($"Could not save the replay: {e.Message}");
            return null;
        }
    }

    /// <summary>
    /// Writes a saved game (a match's log with who plays, see <see cref="CommandLog.You"/>) in <paramref name="folder"/>:
    /// to a new file named after the time and seed, or over the autosave. Returns its full path, or null if it could not
    /// be written (the error is printed). A file is written whole, then put in place, so a crash halfway leaves the
    /// last autosave as it was.
    /// </summary>
    public static string? SaveGame(CommandLog log, string comment, string? folder, bool autosave)
    {
        try
        {
            string dir = ProjectSettings.GlobalizePath(folder ?? SavesFolder);
            Directory.CreateDirectory(dir);
            if (!autosave) return Save(log, comment, dir, "save");
            string path = Path.Combine(dir, AutosaveName), temp = path + ".tmp";
            using (var w = new StreamWriter(temp) { NewLine = "\n" })
            {
                w.WriteLine("# " + comment);
                log.Write(w);
            }
            File.Move(temp, path, overwrite: true);
            return path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            GD.PrintErr($"Could not save the game: {e.Message}");
            return null;
        }
    }

    /// <summary>A saved game on disk: its path, the comment line saying what it is, and when it was written.</summary>
    public sealed record SavedGame(string Path, string Comment, DateTime Written)
    {
        public bool Autosave => System.IO.Path.GetFileName(Path) == AutosaveName;
    }

    /// <summary>The replays of finished matches in <paramref name="folder"/> (by default user://replays), newest first.</summary>
    public static List<SavedGame> ListReplays(string? folder) => ListSaves(folder ?? DefaultFolder);

    /// <summary>The saved games in <paramref name="folder"/>, newest first (none if it does not exist).</summary>
    public static List<SavedGame> ListSaves(string? folder)
    {
        var saves = new List<SavedGame>();
        try
        {
            string dir = ProjectSettings.GlobalizePath(folder ?? SavesFolder);
            if (!Directory.Exists(dir)) return saves;
            foreach (var path in Directory.GetFiles(dir, "*.log"))
            {
                string comment;
                using (var r = new StreamReader(path)) comment = r.ReadLine() is { } first && first.StartsWith('#') ? first[1..].Trim() : Path.GetFileName(path);
                saves.Add(new SavedGame(path, comment, File.GetLastWriteTime(path)));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PrintErr($"Could not list the saved games: {e.Message}");
        }
        saves.Sort((a, b) => b.Written.CompareTo(a.Written));
        return saves;
    }
}
