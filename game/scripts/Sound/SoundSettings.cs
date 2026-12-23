using Godot;

namespace Rts.Game.Sound;

/// <summary>How loud the game is: on, quiet or off.</summary>
public enum SoundLevel
{
    On,
    Quiet,
    Off,
}

/// <summary>The kinds of sound with a volume of their own, each on its own bus under the master.</summary>
public enum SoundGroup
{
    /// <summary>Blows, shots, spells, work and alerts.</summary>
    Effects,
    /// <summary>Wind, birds, crickets, rain, fire and the town.</summary>
    Ambience,
    /// <summary>The music, rising as a battle builds.</summary>
    Music,
}

/// <summary>
/// The volume (the Sound button under the top bar's right end, or F12, steps on, quiet, off), set on the master
/// bus and kept between matches and sessions in user://sound.cfg. Under it the Options panel sets the effects,
/// the ambience and the music each on a bus of its own (<see cref="SoundGroup"/>). <c>--sound=off</c> (or on, quiet) on the
/// command line sets it for that run without saving it.
/// </summary>
public static class SoundSettings
{
    private const string File = "user://sound.cfg";
    private static bool _loaded, _fromArgs;

    public static SoundLevel Level { get; private set; } = SoundLevel.On;
    /// <summary>The volume slider in the Options panel (issue #398), 0 to 100 percent, under the level.</summary>
    public static int Volume { get; private set; } = 100;

    /// <summary>Each group's volume, 0 to 100 percent, by <see cref="SoundGroup"/>.</summary>
    private static readonly int[] _group = { 100, 100, DefaultMusic };

    /// <summary>The music starts a little under the rest, so it sits behind the battle rather than over it.</summary>
    public const int DefaultMusic = 70;

    public static int GroupVolume(SoundGroup g) => _group[(int)g];

    /// <summary>The bus a group plays on.</summary>
    public static string Bus(SoundGroup g) => g.ToString();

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
        Volume = System.Math.Clamp((int)cfg.GetValue("sound", "volume", 100), 0, 100);
        foreach (SoundGroup g in System.Enum.GetValues<SoundGroup>())
            _group[(int)g] = System.Math.Clamp((int)cfg.GetValue("sound", g.ToString().ToLowerInvariant(), _group[(int)g]), 0, 100);
    }

    /// <summary>On, then quiet, then off, then on again.</summary>
    public static void Step()
    {
        Load();
        Level = Level switch { SoundLevel.On => SoundLevel.Quiet, SoundLevel.Quiet => SoundLevel.Off, _ => SoundLevel.On };
        Apply();
        Save();
    }

    /// <summary>Sets the volume, 0 to 100 percent (the Options panel's slider).</summary>
    public static void SetVolume(int percent)
    {
        Load();
        Volume = System.Math.Clamp(percent, 0, 100);
        Apply();
        Save();
    }

    /// <summary>Sets one group's volume, 0 to 100 percent (the Options panel's sliders).</summary>
    public static void SetGroup(SoundGroup g, int percent)
    {
        Load();
        _group[(int)g] = System.Math.Clamp(percent, 0, 100);
        Apply();
        Save();
    }

    /// <summary>Everything back as the game starts.</summary>
    public static void ResetDefaults()
    {
        Load();
        Volume = 100;
        _group[(int)SoundGroup.Effects] = 100;
        _group[(int)SoundGroup.Ambience] = 100;
        _group[(int)SoundGroup.Music] = DefaultMusic;
        Apply();
        Save();
    }

    private static void Save()
    {
        if (_fromArgs || !GameSettings.UseSaved) return;
        var cfg = new ConfigFile();
        cfg.SetValue("sound", "level", (int)Level);
        cfg.SetValue("sound", "volume", Volume);
        foreach (SoundGroup g in System.Enum.GetValues<SoundGroup>()) cfg.SetValue("sound", g.ToString().ToLowerInvariant(), _group[(int)g]);
        cfg.Save(File);
    }

    public static void Apply()
    {
        int master = AudioServer.GetBusIndex("Master");
        AudioServer.SetBusMute(master, Level == SoundLevel.Off || Volume == 0);
        float volume = Mathf.LinearToDb(Mathf.Max(Volume, 1) / 100f);
        AudioServer.SetBusVolumeDb(master, volume + (Level == SoundLevel.Quiet ? -12f : 0f));
        foreach (SoundGroup g in System.Enum.GetValues<SoundGroup>())
        {
            int bus = EnsureBus(Bus(g));
            int v = _group[(int)g];
            AudioServer.SetBusMute(bus, v == 0);
            AudioServer.SetBusVolumeDb(bus, Mathf.LinearToDb(Mathf.Max(v, 1) / 100f));
        }
    }

    /// <summary>The bus of that name, made (sending to the master) if there is none yet.</summary>
    private static int EnsureBus(string name)
    {
        int i = AudioServer.GetBusIndex(name);
        if (i >= 0) return i;
        AudioServer.AddBus();
        i = AudioServer.BusCount - 1;
        AudioServer.SetBusName(i, name);
        AudioServer.SetBusSend(i, "Master");
        return i;
    }

    /// <summary>The volumes, for scripted checks.</summary>
    public static string Describe() =>
        $"volume={Volume} effects_volume={_group[0]} ambience_volume={_group[1]} music_volume={_group[2]}";

    /// <summary>The button's text.</summary>
    public static string Label => Level switch { SoundLevel.On => "Sound: on", SoundLevel.Quiet => "Sound: quiet", _ => "Sound: off" };
}
