using System.Collections.Generic;
using Godot;
using Rts.Sim.Content;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// The conquest under way on this PC (see <see cref="ConquestRun"/>), kept between sessions in user://conquest.cfg as the
/// text <see cref="ConquestRun.Save"/> writes, saved after every change. A scripted or screenshot run
/// (<see cref="GameSettings.UseSaved"/> false) starts with none and saves nothing, though it keeps one for the rest of the run.
/// </summary>
public static class ConquestBook
{
    private const string File = "user://conquest.cfg";
    private const string Section = "conquest";

    private static ConquestRun? _run;
    private static bool _loaded;

    /// <summary>The conquest under way (or just won or lost), or null for none.</summary>
    public static ConquestRun? Run(ContentDb content)
    {
        if (_loaded) return _run;
        _loaded = true;
        if (!GameSettings.UseSaved) return null;
        var cfg = new ConfigFile();
        if (cfg.Load(File) != Error.Ok || !cfg.HasSectionKey(Section, "run")) return null;
        _run = ConquestRun.Load(content, (string)cfg.GetValue(Section, "run", ""));
        return _run;
    }

    /// <summary>Starts a new conquest with this faction, in place of any under way.</summary>
    public static ConquestRun Begin(ContentDb content, FactionDef faction)
    {
        _loaded = true;
        ulong seed = (ulong)(Time.GetUnixTimeFromSystem() * 1000) % 1_000_000_000UL + 1;
        if (!GameSettings.UseSaved) seed = 1234; // the same land every scripted run
        _run = ConquestRun.Begin(content, faction, seed);
        Save();
        return _run;
    }

    /// <summary>Gives up the conquest under way.</summary>
    public static void Abandon()
    {
        _loaded = true;
        _run = null;
        if (!GameSettings.UseSaved) return;
        var cfg = new ConfigFile();
        cfg.Save(File);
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
        if (!GameSettings.UseSaved || _run == null) return;
        var cfg = new ConfigFile();
        cfg.SetValue(Section, "run", _run.Save());
        cfg.Save(File);
    }
}
