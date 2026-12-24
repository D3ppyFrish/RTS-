using System.Collections.Generic;
using Godot;
using Rts.Sim.Content;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// The conquest under way on this PC (see <see cref="ConquestRun"/>), kept between sessions in user://conquest.cfg as the
/// text <see cref="ConquestRun.Save"/> writes, saved after every change, and the chronicle of past conquests beside it (the
/// <see cref="ConquestRecord"/> of each one won or lost, the latest <see cref="ChronicleSize"/>). A scripted or screenshot
/// run (<see cref="GameSettings.UseSaved"/> false) starts with none and saves nothing, though it keeps them for the rest of
/// the run.
/// </summary>
public static class ConquestBook
{
    private const string File = "user://conquest.cfg";
    private const string Section = "conquest";

    /// <summary>The most past conquests the chronicle keeps.</summary>
    public const int ChronicleSize = 20;

    private static ConquestRun? _run;
    private static readonly List<ConquestRecord> _chronicle = new();
    private static bool _loaded;

    /// <summary>The conquest under way (or just won or lost), or null for none.</summary>
    public static ConquestRun? Run(ContentDb content)
    {
        Load(content);
        return _run;
    }

    /// <summary>The past conquests, won or lost, the latest first.</summary>
    public static IReadOnlyList<ConquestRecord> Chronicle(ContentDb content)
    {
        Load(content);
        return _chronicle;
    }

    private static void Load(ContentDb content)
    {
        if (_loaded) return;
        _loaded = true;
        if (!GameSettings.UseSaved) return;
        var cfg = new ConfigFile();
        if (cfg.Load(File) != Error.Ok) return;
        if (cfg.HasSectionKey(Section, "run")) _run = ConquestRun.Load(content, (string)cfg.GetValue(Section, "run", ""));
        foreach (var line in ((string)cfg.GetValue(Section, "chronicle", "")).Split('\n'))
            if (ConquestRecord.Parse(line) is { } r && _chronicle.Count < ChronicleSize) _chronicle.Add(r);
    }

    /// <summary>Starts a new conquest with this faction at this difficulty, the realm dealt afresh, in place of any under way.</summary>
    public static ConquestRun Begin(ContentDb content, FactionDef faction, ConquestDifficulty difficulty)
    {
        Load(content);
        ulong seed = (ulong)(Time.GetUnixTimeFromSystem() * 1000) % 1_000_000_000UL + 1;
        if (!GameSettings.UseSaved) seed = 1234; // the same land every scripted run
        _run = ConquestRun.Begin(content, faction, seed, difficulty);
        Save();
        return _run;
    }

    /// <summary>Gives up the conquest under way (one won or lost is already in the chronicle).</summary>
    public static void Abandon(ContentDb content)
    {
        Load(content);
        _run = null;
        Save();
    }

    /// <summary>
    /// The battle for <paramref name="region"/> ended: taken (with <paramref name="survivors"/> as the honour guard) or lost.
    /// False if it was not a battle of the conquest under way (a replay, an old saved game): then nothing changes.
    /// </summary>
    public static bool Record(ContentDb content, ConquestBattle battle, FactionDef faction, bool won, IReadOnlyList<CarriedUnit> survivors)
    {
        if (Run(content) is not { } run || run.Faction != faction || !run.CanAttack(battle.Region) || battle.Taken != run.TakenRegions.Count) return false;
        if (won) run.Win(battle.Region, survivors);
        else run.Lose(battle.Region);
        // Won or lost for good: into the chronicle.
        if (run.Record() is { } record)
        {
            _chronicle.Insert(0, record);
            if (_chronicle.Count > ChronicleSize) _chronicle.RemoveRange(ChronicleSize, _chronicle.Count - ChronicleSize);
        }
        Save();
        return true;
    }

    /// <summary>Picks a boon offered.</summary>
    public static bool Choose(ContentDb content, BoonDef boon)
    {
        if (Run(content) is not { } run || !run.Choose(boon)) return false;
        Save();
        return true;
    }

    private static void Save()
    {
        if (!GameSettings.UseSaved) return;
        var cfg = new ConfigFile();
        if (_run != null) cfg.SetValue(Section, "run", _run.Save());
        var lines = new List<string>();
        foreach (var r in _chronicle) lines.Add(r.Encode());
        if (lines.Count > 0) cfg.SetValue(Section, "chronicle", string.Join("\n", lines));
        cfg.Save(File);
    }
}
