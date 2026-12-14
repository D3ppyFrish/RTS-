using Godot;

namespace Rts.Game.Sound;

/// <summary>How loud the game is: on, quiet or off.</summary>
public enum SoundLevel
{
    On,
    Quiet,
    Off,
}

/// <summary>
/// The volume (the Sound button under the top bar's right end, or F12, steps on, quiet, off), set on the master
/// bus and kept between matches and sessions in user://sound.cfg. <c>--sound=off</c> (or on, quiet) on the
/// command line sets it for that run without saving it.
/// </summary>
public static class SoundSettings
{
    private const string File = "user://sound.cfg";
    private static bool _loaded, _fromArgs;

    public static SoundLevel Level { get; private set; } = SoundLevel.On;

    /// <summary>Sets the level for this run only, from the command line.</summary>
    public static void FromArgs(string value)
    {
        Level = value.ToLowerInvariant() switch { "off" or "0" or "false" => SoundLevel.Off, "quiet" or "low" => SoundLevel.Quiet, _ => SoundLevel.On };
        _fromArgs = _loaded = true;
        Apply();
    }

    public static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        var cfg = new ConfigFile();
        if (cfg.Load(File) != Error.Ok) return;
        Level = (SoundLevel)(int)cfg.GetValue("sound", "level", (int)SoundLevel.On);
    }

    /// <summary>On, then quiet, then off, then on again.</summary>
    public static void Step()
    {
        Load();
        Level = Level switch { SoundLevel.On => SoundLevel.Quiet, SoundLevel.Quiet => SoundLevel.Off, _ => SoundLevel.On };
        Apply();
        if (_fromArgs) return;
        var cfg = new ConfigFile();
        cfg.SetValue("sound", "level", (int)Level);
        cfg.Save(File);
    }

    public static void Apply()
    {
        int master = AudioServer.GetBusIndex("Master");
        AudioServer.SetBusMute(master, Level == SoundLevel.Off);
        AudioServer.SetBusVolumeDb(master, Level == SoundLevel.Quiet ? -12f : 0f);
    }

    /// <summary>The button's text.</summary>
    public static string Label => Level switch { SoundLevel.On => "Sound: on", SoundLevel.Quiet => "Sound: quiet", _ => "Sound: off" };
}
