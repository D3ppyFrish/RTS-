using System;
using Godot;
using Rts.Sim;
using Rts.Sim.Cinematics;

namespace Rts.Game;

/// <summary>
/// The intro film (see "Intro film" in docs/playing.md): the game's own world, filmed. The match it shows is staged
/// and directed by the rules (<see cref="IntroFilm"/>): ships beaching at dawn, the peoples before their halls, a town,
/// a march, a battle and the dark power waking. This is the camera, the words and the music over it: for each scene a
/// camera move (low and slow, on a path from one view of the scene's place to another), the hour's light (set by
/// the film's match), a line of the story or a people's name, a dip through black at every cut, black bars top and
/// bottom, slow motion where the lines meet and the spells land, and the game's name over the last of it. It is timed
/// by the match's ticks, so it plays the same at any frame rate. Esc, Space, Enter or a click skips it. It changes
/// nothing in the match: it drives the camera and the clock, and hides the HUD.
/// </summary>
public partial class IntroCinematic : CanvasLayer
{
    /// <summary>The game's name, as the start screen shows it.</summary>
    public const string GameTitle = "RTS";
    /// <summary>Seconds of black at the very start and end, and the dip at each cut (half out, half in).</summary>
    public const float OpenFade = 1.6f, CloseFade = 1.4f, CutDip = 0.45f;

    /// <summary>The film is over (played out or skipped) and has faded to black: time for the start screen.</summary>
    public event Action? Finished;

    public bool Skipped { get; private set; }
    public bool Ending { get; private set; }
    public IntroScene Scene { get; private set; }

    private IntroFilm _film = null!;
    private Simulation _sim = null!;
    private CameraRig _rig = null!;
    private GameClock _clock = null!;
    private Sound.Sounds _sounds = null!;

    private double _time;       // the film's time in ticks, smooth between the match's ticks
    private float _real;        // real seconds since it started
    private float _endTime;     // real seconds since it began to end
    private float _hintTime;    // real seconds the skip hint still shows
    private float _cover = 1f;
    private Vector3 _focus;
    private bool _focusSet;
    private long _slowFrom = -1;
    private bool _done;

    private ColorRect _top = null!, _bottom = null!, _black = null!;
    private Label _line = null!, _name = null!, _epithet = null!, _title = null!, _tagline = null!, _hint = null!;
    private Control _people = null!, _titleBox = null!;

    /// <summary>A camera move: the view at the scene's start and at its end, and where it looks relative to the scene's place (blocks).</summary>
    private readonly record struct Move(float Yaw0, float Pitch0, float Dist0, float Yaw1, float Pitch1, float Dist1,
        Vector3 Off0, Vector3 Off1, float Follow = 0f);

    /// <summary>What each scene says: a line of the story (bottom middle), or a people's name and what they are (bottom left).</summary>
    private static (string Line, string Name, string Epithet) Words(IntroScene scene) => scene switch
    {
        IntroScene.Landfall => ("They came over the sea to a land on no chart.", "", ""),
        IntroScene.Orcs => ("They were not the first.", "THE ORCS", "Clans who ride the monsters they break"),
        IntroScene.Elves => ("", "THE ELVES", "Guardians of the old forest"),
        IntroScene.Dwarves => ("", "THE DWARVES", "Iron clans who never forget a grudge"),
        IntroScene.Deepfolk => ("", "THE DEEPFOLK", "The hive under the hills"),
        IntroScene.Fey => ("", "THE FEY", "Tricksters of the old magic"),
        IntroScene.Gravebound => ("", "THE GRAVEBOUND", "The dead who would not rest"),
        IntroScene.Town => ("So they dug in, and they built.", "", ""),
        IntroScene.March => ("And when the land grew too small,", "", ""),
        IntroScene.Battle => ("they went to war.", "", ""),
        IntroScene.Dark => ("No one asked what slept beneath it.", "", ""),
        _ => ("", "", ""),
    };

    /// <summary>How loud the battle music is held through each scene (0 to 1).</summary>
    private static float Music(IntroScene scene) => scene switch
    {
        IntroScene.Landfall => 0.15f,
        IntroScene.Town => 0.3f,
        IntroScene.March => 0.65f,
        IntroScene.Battle => 1f,
        IntroScene.Dark => 0.75f,
        IntroScene.Title => 0.5f,
        _ => 0.4f,
    };

    public void Init(IntroFilm film, CameraRig rig, GameClock clock, Sound.Sounds sounds)
    {
        _film = film;
        _sim = film.Sim;
        _rig = rig;
        _clock = clock;
        _sounds = sounds;
        Layer = 8;
        Build();
        _rig.MinDistance = Math.Min(_rig.MinDistance, 4f);
        _clock.SetSpeed(1, resume: true);
        _clock.SlowMotion = 1;
        _hintTime = 6f;
        _time = _sim.Tick;
        Scene = IntroFilm.ShotAt(_sim.Tick).Scene;
        Aim(0f);
        GD.Print($"Intro film: {IntroFilm.Shots.Count} scenes, {IntroFilm.End} ticks, field {_film.Field.X},{_film.Field.Z}");
    }

    private void Build()
    {
        var root = new Control { Theme = UiStyle.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        _black = new ColorRect { Color = new Color(0, 0, 0, 1), MouseFilter = Control.MouseFilterEnum.Ignore };
        _black.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_black);
        _top = Bar(root, top: true);
        _bottom = Bar(root, top: false);

        // The story's line: bottom middle, just over the lower bar.
        _line = Text("", 30, heading: true);
        _line.Name = "intro_line";
        _line.HorizontalAlignment = HorizontalAlignment.Center;
        _line.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
        _line.GrowVertical = Control.GrowDirection.Begin;
        _line.AddThemeColorOverride("font_color", new Color(0.96f, 0.93f, 0.86f));
        root.AddChild(_line);

        // A people's name and what they are: bottom left.
        _people = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _people.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        _people.GrowVertical = Control.GrowDirection.Begin;
        _people.AddThemeConstantOverride("separation", -2);
        root.AddChild(_people);
        _name = Text("", 50, heading: true);
        _name.Name = "intro_people";
        _name.AddThemeColorOverride("font_color", new Color(1f, 0.82f, 0.4f));
        _people.AddChild(_name);
        _epithet = Text("", 24, heading: false);
        _epithet.AddThemeColorOverride("font_color", new Color(0.95f, 0.93f, 0.88f));
        _people.AddChild(_epithet);

        // The game's name over the last of it.
        _titleBox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        _titleBox.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _titleBox.AddThemeConstantOverride("separation", 6);
        root.AddChild(_titleBox);
        _title = Text(GameTitle, 150, heading: true);
        _title.Name = "intro_title";
        _title.HorizontalAlignment = HorizontalAlignment.Center;
        _title.AddThemeColorOverride("font_color", new Color(1f, 0.84f, 0.42f));
        _title.AddThemeConstantOverride("outline_size", 14);
        _titleBox.AddChild(_title);
        _tagline = Text("A land to win. A dark to wake.", 26, heading: true);
        _tagline.HorizontalAlignment = HorizontalAlignment.Center;
        _tagline.AddThemeColorOverride("font_color", new Color(0.93f, 0.9f, 0.84f));
        _titleBox.AddChild(_tagline);
        _titleBox.Modulate = new Color(1, 1, 1, 0);

        // How to skip it: small, bottom right, for the first seconds and whenever the mouse moves.
        _hint = Text("Esc  skip", 14, heading: false);
        _hint.Name = "intro_skip";
        _hint.ThemeTypeVariation = UiStyle.Dim;
        _hint.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        _hint.GrowHorizontal = Control.GrowDirection.Begin;
        _hint.GrowVertical = Control.GrowDirection.Begin;
        _hint.OffsetRight = -28;
        _hint.OffsetBottom = -14;
        root.AddChild(_hint);
    }

    private static Label Text(string text, int size, bool heading)
    {
        var l = Hud.MakeLabel(text, size);
        if (heading) l.ThemeTypeVariation = UiStyle.Heading;
        l.MouseFilter = Control.MouseFilterEnum.Ignore;
        l.AddThemeConstantOverride("outline_size", 8);
        l.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.8f));
        return l;
    }

    private static ColorRect Bar(Control root, bool top)
    {
        var bar = new ColorRect { Color = new Color(0, 0, 0, 1), MouseFilter = Control.MouseFilterEnum.Ignore };
        bar.SetAnchorsPreset(top ? Control.LayoutPreset.TopWide : Control.LayoutPreset.BottomWide);
        bar.GrowVertical = top ? Control.GrowDirection.End : Control.GrowDirection.Begin;
        root.AddChild(bar);
        return bar;
    }

    /// <summary>Skips the film: it fades to black from wherever it is, then the start screen.</summary>
    public void Skip()
    {
        if (Ending) return;
        Skipped = true;
        BeginEnd();
    }

    private void BeginEnd()
    {
        Ending = true;
        _endTime = 0;
        GD.Print($"Intro film {(Skipped ? "skipped" : "played")} at tick {_sim.Tick} of {IntroFilm.End}");
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseMotion)
        {
            _hintTime = Math.Max(_hintTime, 2.5f);
            return;
        }
        bool skip = e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape or Key.Space or Key.Enter or Key.KpEnter }
            || e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right }
            || e is InputEventJoypadButton { Pressed: true };
        if (!skip) return;
        Skip();
        GetViewport().SetInputAsHandled();
    }

    // ---- The camera ----

    private static Vector3 Blocks(float x, float y, float z) => new Vector3(x, y, z);

    /// <summary>The camera's move through a scene. Yaw 0 looks north (at a hall's front, over its parade ground).</summary>
    private Move MoveOf(IntroScene scene)
    {
        // The way the army marches, as the yaw that looks at it head on.
        float ahead = -Mathf.RadToDeg(Mathf.Atan2(_film.MarchWay.X, _film.MarchWay.Z));
        return scene switch
        {
            // Low over the water beside the ships as they come in, rising as their people go ashore.
            IntroScene.Landfall => new Move(ShoreYaw() + 62, 5, 22, ShoreYaw() + 24, 15, 24, Blocks(0, 2, 0), Blocks(0, 1, 0), Follow: 1.1f),
            // Each people: a different move, so the six do not feel like one shot six times.
            IntroScene.Orcs => new Move(-30, 8, 15, -10, 10, 12, Blocks(0, 2, 9), Blocks(2, 2, 8)),
            IntroScene.Elves => new Move(24, 16, 12, 6, 9, 14, Blocks(0, 2, 8), Blocks(0, 3, 7)),
            IntroScene.Dwarves => new Move(-8, 6, 10, 12, 8, 13, Blocks(-4, 2, 9), Blocks(2, 2, 8)),
            IntroScene.Deepfolk => new Move(34, 12, 15, 16, 8, 11, Blocks(0, 2, 9), Blocks(0, 2, 8)),
            IntroScene.Fey => new Move(-16, 7, 11, -32, 9, 13, Blocks(2, 2, 9), Blocks(-2, 2, 8)),
            IntroScene.Gravebound => new Move(16, 14, 15, 2, 7, 12, Blocks(0, 2, 9), Blocks(0, 2, 8)),
            // The town from over its roofs, turning.
            IntroScene.Town => new Move(150, 26, 36, 196, 18, 25, Blocks(0, 2, 0), Blocks(0, 2, 2)),
            // The army head on and to one side, low, giving ground before it.
            IntroScene.March => new Move(ahead + 38, 7, 13, ahead + 20, 9, 10, Blocks(0, 2, 0), Blocks(0, 2, 0), Follow: 3f),
            // The field from the side as the lines close, in close at the shock, then round and up as the spells land.
            IntroScene.Battle => new Move(ahead + 96, 8, 17, ahead + 168, 18, 13, Blocks(0, 2, 0), Blocks(0, 2, 0), Follow: 1.5f),
            // Down out of the night sky over the Heartscar.
            IntroScene.Dark => new Move(215, 34, 44, 262, 17, 24, Blocks(0, 2, 0), Blocks(0, 2, 0)),
            _ => new Move(262, 17, 24, 288, 26, 44, Blocks(0, 2, 0), Blocks(0, 6, 0)),
        };
    }

    // The yaw that looks from the beach out to the ships, as the film's map has them.
    private float ShoreYaw()
    {
        var beach = _film.Beach;
        var home = _film.Focus(IntroScene.Town);
        // Out to sea is away from the camp.
        return -Mathf.RadToDeg(Mathf.Atan2(home.X - beach.X, home.Z - beach.Z));
    }

    private static float Ease(float t) => t * t * (3f - 2f * t);

    /// <summary>Puts the camera where the film has it now.</summary>
    private void Aim(float dt)
    {
        var shot = IntroFilm.Shot(Scene);
        float t = Mathf.Clamp((float)((_time - shot.Start) / Math.Max(1, shot.End - shot.Start)), 0f, 1f);
        var move = MoveOf(Scene);
        // The moves drift rather than start and stop: mostly even, eased a little.
        float k = Mathf.Lerp(t, Ease(t), 0.35f);
        if (Scene == IntroScene.Battle) k = BattleCurve(t);
        var at = _film.Focus(Scene);
        var place = new Vector3(at.X + 0.5f, at.Y, at.Z + 0.5f) + move.Off0.Lerp(move.Off1, k);
        var goal = place * ChunkMesher.BlockSize;
        // A scene about people on the move follows them smoothly; a cut starts on its place at once.
        if (!_focusSet || move.Follow <= 0f) _focus = goal;
        else _focus = _focus.Lerp(goal, 1f - Mathf.Exp(-move.Follow * dt));
        _focusSet = true;
        _rig.Drive(_focus, Mathf.Lerp(move.Yaw0, move.Yaw1, k), Mathf.Lerp(move.Pitch0, move.Pitch1, k), Mathf.Lerp(move.Dist0, move.Dist1, k));
    }

    // The battle's move is three: hold wide as they close, push in for the shock, then sweep round.
    private static float BattleCurve(float t) => t < 0.3f ? t * 0.35f : 0.105f + Ease((t - 0.3f) / 0.7f) * 0.895f;

    // ---- Each frame ----

    public override void _Process(double delta)
    {
        if (_done) return;
        float dt = (float)Math.Min(delta, 0.1);
        _real += dt;
        var size = GetViewport().GetVisibleRect().Size;
        float bars = MathF.Round(size.Y * 0.115f);
        _top.OffsetBottom = bars;
        _bottom.OffsetTop = -bars;
        _line.OffsetBottom = -bars - 18;
        _people.OffsetLeft = size.X * 0.06f;
        _people.OffsetBottom = -bars - 22;

        // The film's time: the match's tick, smoothed between ticks at the clock's pace.
        if (!_clock.Paused) _time += dt * Simulation.TicksPerSecond * _clock.Speed * _clock.SlowMotion;
        _time = Math.Clamp(_time, _sim.Tick, _sim.Tick + 1.0);
        var shot = IntroFilm.ShotAt(_sim.Tick);
        if (shot.Scene != Scene)
        {
            Scene = shot.Scene;
            _focusSet = false;
        }
        Aim(dt);

        // Slow motion: as the lines meet (the two armies' middles close), and as the meteors come down.
        _clock.SlowMotion = SlowNow();

        float sinceCut = (float)(_time - shot.Start) / Simulation.TicksPerSecond;
        float toCut = (float)(shot.End - _time) / Simulation.TicksPerSecond;
        bool last = shot.Scene == IntroScene.Title;
        bool softCut = shot.Scene is IntroScene.Battle or IntroScene.Title; // the march runs into the battle, the dark into the title
        // Black: out of it at the start, a dip at each cut, into it at the end.
        float cover = Math.Max(0f, 1f - (_real - 0.4f) / OpenFade);
        if (!(softCut && sinceCut < CutDip)) cover = Math.Max(cover, 1f - sinceCut / (CutDip * 0.5f));
        bool nextSoft = shot.Scene is IntroScene.March or IntroScene.Dark;
        if (!last && !nextSoft) cover = Math.Max(cover, 1f - toCut / (CutDip * 0.5f));
        if (last) cover = Math.Max(cover, 1f - toCut / CloseFade);
        if (Ending)
        {
            _endTime += dt;
            cover = Math.Max(cover, _endTime / (Skipped ? 0.5f : 0.2f));
        }
        else if (_sim.Tick >= IntroFilm.End) BeginEnd();
        _cover = Mathf.Clamp(cover, 0f, 1f);
        _black.Color = new Color(0, 0, 0, _cover);

        // The words: in a little after the cut, out before the next.
        var (line, name, epithet) = Words(shot.Scene);
        float show = Mathf.Clamp((sinceCut - 0.5f) / 0.7f, 0f, 1f) * Mathf.Clamp((toCut - 0.35f) / 0.6f, 0f, 1f);
        if (Ending) show *= 1f - _cover;
        // A people's scene that also has a line says the line first, then the name.
        bool both = line.Length > 0 && name.Length > 0;
        float lineShow = both ? show * Mathf.Clamp(1f - (sinceCut - 1.5f) / 0.4f, 0f, 1f) : show;
        float nameShow = both ? Mathf.Clamp((sinceCut - 1.9f) / 0.5f, 0f, 1f) * Mathf.Clamp((toCut - 0.35f) / 0.6f, 0f, 1f) : show;
        _line.Text = line;
        _line.Modulate = new Color(1, 1, 1, lineShow);
        _name.Text = name;
        _epithet.Text = epithet;
        _people.Modulate = new Color(1, 1, 1, name.Length > 0 ? nameShow : 0f);
        _people.OffsetLeft += (1f - Ease(Mathf.Clamp(nameShow, 0f, 1f))) * -24f;

        // The name of the game: up over the last scene, held through the fade so it is the last thing seen.
        float titleIn = last ? Mathf.Clamp((sinceCut - 0.6f) / 1.6f, 0f, 1f) : 0f;
        float titleOut = Ending ? Mathf.Clamp(1f - (_endTime - 0.9f) / 0.6f, 0f, 1f) : 1f;
        _titleBox.Modulate = new Color(1, 1, 1, Skipped ? 0f : Ease(titleIn) * titleOut);
        _tagline.Modulate = new Color(1, 1, 1, last ? Mathf.Clamp((sinceCut - 2.2f) / 1.2f, 0f, 1f) : 0f);
        _titleBox.MoveToFront();

        _hintTime -= dt;
        _hint.Modulate = new Color(1, 1, 1, Ending ? 0f : Mathf.Clamp(_hintTime / 0.8f, 0f, 1f) * 0.85f);

        _sounds.MusicFloor = Ending ? Mathf.MoveToward(_sounds.MusicFloor, 0f, dt * 0.8f) : Music(shot.Scene);

        if (Ending && _endTime >= (Skipped ? 0.6f : 1.6f))
        {
            _done = true;
            _clock.SlowMotion = 1;
            _sounds.MusicFloor = 0;
            Finished?.Invoke();
        }
    }

    private double SlowNow()
    {
        if (Scene != IntroScene.Battle || Ending) return 1;
        var battle = IntroFilm.Shot(IntroScene.Battle);
        // The shock: from the tick the armies' middles come within reach of each other, for a second and a half of the match.
        if (_slowFrom < 0)
        {
            var a = _film.Focus(IntroScene.March);
            var b = _film.HostMiddle();
            long dx = a.X - b.X, dz = a.Z - b.Z;
            if (dx * dx + dz * dz <= 15 * 15) _slowFrom = _sim.Tick;
        }
        if (_slowFrom >= 0 && _sim.Tick < _slowFrom + 30) return 0.35;
        // The meteors: the first of them lands a channel after the spell is worked.
        long lands = battle.Start + IntroFilm.MeteorsLandAfter;
        if (_sim.Tick >= lands - 6 && _sim.Tick < lands + 26) return 0.45;
        return 1;
    }

    /// <summary>For scripted checks (<c>print</c>).</summary>
    public string Describe() =>
        $"intro={(Ending ? (Skipped ? "skipped" : "ending") : "playing")} intro_scene={Scene.ToString().ToLowerInvariant()} intro_tick={_sim.Tick} intro_end={IntroFilm.End} " +
        $"intro_cover={_cover:F2} intro_line={(_line.Modulate.A > 0.5f && _line.Text.Length > 0 ? 1 : 0)} intro_people={(_people.Modulate.A > 0.5f ? _name.Text.Replace(' ', '_') : "none")} intro_title={(_titleBox.Modulate.A > 0.5f ? 1 : 0)} " +
        $"intro_slow={(_clock.SlowMotion < 1 ? 1 : 0)} intro_army={_film.Left(_film.Army)}/{_film.Army.Count} intro_host={_film.Left(_film.Host)}/{_film.Host.Count} intro_town={_film.TownBuildings} " +
        $"intro_dark={_sim.DarkPower.Stage} music_floor={_sounds.MusicFloor:F2}";
}
