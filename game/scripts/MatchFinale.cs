using System;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// The last moments of a match (see "The end of a match" in docs/playing.md): the screen goes to cinema bars, the camera
/// swoops down to where the war ended (the last town hall falling, the town that gave up, the winner's hall; from
/// <see cref="WarStory.Finale"/>) and circles it while the match plays on in slow motion, the result comes up in large
/// letters with what happened, then the camera rises over the winning army while it cheers (<see cref="UnitRenderer.Cheering"/>)
/// and the war's name is shown. Then <see cref="Finished"/>: the story of the war (<see cref="MatchEndPanel"/>). Any key or
/// click skips it. The look only: the match was decided and its replay saved before it starts.
/// </summary>
public partial class MatchFinale : CanvasLayer
{
    /// <summary>Real seconds of each part: the swoop down, the circling, the rise over the winners.</summary>
    public const float SwoopSeconds = 2.4f, HoldSeconds = 3.4f, RiseSeconds = 3.2f;
    public const float TotalSeconds = SwoopSeconds + HoldSeconds + RiseSeconds;
    /// <summary>How fast the match runs while the camera swoops and circles, and while it rises.</summary>
    public const double SlowHold = 0.25, SlowRise = 0.6;

    /// <summary>The finale is over, played out or skipped.</summary>
    public event Action? Finished;

    /// <summary>Real seconds since it began.</summary>
    public float Time { get; private set; }
    public bool Skipped { get; private set; }
    public bool Done { get; private set; }

    private Simulation _sim = null!;
    private CameraRig _rig = null!;
    private GameClock _clock = null!;
    private bool _slow;
    private Vector3 _fromPos, _focus, _army;
    private float _fromYaw, _fromPitch, _fromDist, _yaw;
    private ColorRect _top = null!, _bottom = null!, _flash = null!;
    private Label _title = null!, _caption = null!, _name = null!, _skip = null!;
    private string _shotWhat = "";

    /// <param name="cheering">The sides that cheer, or null for none.</param>
    /// <param name="slow">Run the match on in slow motion (not in a networked match).</param>
    public void Init(Simulation sim, CameraRig rig, GameClock clock, WarStory story, string title, Color colour, Func<int, bool>? cheering, bool slow)
    {
        _sim = sim;
        _rig = rig;
        _clock = clock;
        _slow = slow;
        Layer = 6;
        float bs = ChunkMesher.BlockSize;
        _focus = new Vector3(story.FinalX + 0.5f, Math.Max(0, story.FinalY) + 1f, story.FinalZ + 0.5f) * bs;
        _army = ArmyNear(sim, story, cheering) is { } a ? a : _focus;
        _fromPos = rig.Position;
        (_fromYaw, _fromPitch, _fromDist) = (rig.Yaw, rig.Pitch, rig.Distance);
        // Swing round to a new side as it comes down.
        _yaw = _fromYaw + 70f;
        _shotWhat = story.Finale.ToString();
        if (_slow)
        {
            _clock.SetSpeed(1, resume: true);
            _clock.SlowMotion = SlowHold;
        }

        var root = new Control { Theme = UiStyle.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);
        _flash = new ColorRect { Color = new Color(colour, 0f), MouseFilter = Control.MouseFilterEnum.Ignore };
        _flash.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_flash);
        _top = Bar(root, top: true);
        _bottom = Bar(root, top: false);

        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        column.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        column.OffsetTop = 120;
        column.AddThemeConstantOverride("separation", 4);
        root.AddChild(column);
        _title = Hud.MakeLabel(title.ToUpperInvariant(), 104);
        _title.Name = "finale_title";
        _title.ThemeTypeVariation = UiStyle.Heading;
        _title.HorizontalAlignment = HorizontalAlignment.Center;
        _title.AddThemeColorOverride("font_color", colour);
        _title.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.85f));
        _title.AddThemeConstantOverride("shadow_offset_x", 3);
        _title.AddThemeConstantOverride("shadow_offset_y", 4);
        _title.AddThemeConstantOverride("outline_size", 10);
        _title.AddThemeColorOverride("font_outline_color", new Color(0.05f, 0.03f, 0.02f, 0.8f));
        _title.Modulate = new Color(1, 1, 1, 0);
        column.AddChild(_title);
        // The caption and then the war's name, in the bottom bar like a film's.
        _caption = Lower(root, story.FinalCaption, 30, heading: false);
        _caption.Name = "finale_caption";
        _name = Lower(root, story.Name, 40, heading: true);
        _name.Name = "finale_name";
        _name.AddThemeColorOverride("font_color", new Color(1f, 0.85f, 0.45f));

        _skip = Hud.MakeLabel("Click or press any key to skip", 15);
        _skip.Name = "finale_skip";
        _skip.ThemeTypeVariation = UiStyle.Dim;
        _skip.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        _skip.GrowHorizontal = Control.GrowDirection.Begin;
        _skip.GrowVertical = Control.GrowDirection.Begin;
        _skip.OffsetRight = -28;
        _skip.OffsetBottom = -22;
        _skip.Modulate = new Color(1, 1, 1, 0);
        root.AddChild(_skip);
        GD.Print($"Finale: {_shotWhat} at {story.FinalX},{story.FinalZ}, \"{story.FinalCaption}\", {story.Name}");
    }

    private static Label Lower(Control root, string text, int size, bool heading)
    {
        var label = Hud.MakeLabel(text, size);
        if (heading) label.ThemeTypeVariation = UiStyle.Heading;
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;
        label.AddThemeConstantOverride("outline_size", 6);
        label.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.8f));
        label.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
        label.MouseFilter = Control.MouseFilterEnum.Ignore;
        label.Modulate = new Color(1, 1, 1, 0);
        root.AddChild(label);
        return label;
    }

    private static ColorRect Bar(Control root, bool top)
    {
        var bar = new ColorRect { Color = new Color(0.01f, 0.01f, 0.015f, 1f), MouseFilter = Control.MouseFilterEnum.Ignore };
        bar.SetAnchorsPreset(top ? Control.LayoutPreset.TopWide : Control.LayoutPreset.BottomWide);
        bar.GrowVertical = top ? Control.GrowDirection.End : Control.GrowDirection.Begin;
        root.AddChild(bar);
        return bar;
    }

    /// <summary>The middle of the cheering side's soldiers nearest where the war ended, or null if they have none near.</summary>
    private static Vector3? ArmyNear(Simulation sim, WarStory story, Func<int, bool>? cheering)
    {
        if (cheering == null) return null;
        var u = sim.Units;
        float sx = 0, sy = 0, sz = 0;
        int n = 0;
        const int Reach = 70;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || u.Town[i] != 0 || !cheering(u.Owner[i])) continue;
            var role = sim.Content.Units[u.Def[i]].Role;
            if (role is UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler or UnitRole.Boat) continue;
            float x = u.X[i].ToFloat(), z = u.Z[i].ToFloat();
            if (Math.Abs(x - story.FinalX) > Reach || Math.Abs(z - story.FinalZ) > Reach) continue;
            (sx, sy, sz, n) = (sx + x, sy + u.Y[i], sz + z, n + 1);
        }
        if (n < 3) return null;
        return new Vector3(sx / n, sy / n, sz / n) * ChunkMesher.BlockSize;
    }

    public override void _Input(InputEvent e)
    {
        if (Done || Time < 0.3f) return;
        if (e is InputEventKey { Pressed: true, Echo: false } || e is InputEventMouseButton { Pressed: true })
        {
            GetViewport().SetInputAsHandled();
            Skipped = true;
            Finish();
        }
    }

    /// <summary>Skips to the end (scripted input, or a key).</summary>
    public void Finish()
    {
        if (Done) return;
        Done = true;
        if (_slow) _clock.SlowMotion = 1;
        GD.Print($"Finale {(Skipped ? "skipped" : "played")} after {Time:0.0}s");
        Finished?.Invoke();
    }

    public override void _Process(double delta)
    {
        if (Done) return;
        float dt = (float)Math.Min(delta, 0.1);
        Time += dt;
        float t = Time;
        var size = GetViewport().GetVisibleRect().Size;

        // The bars come in at the start and stay.
        float bars = Smooth(Math.Clamp(t / 0.8f, 0f, 1f)) * size.Y * 0.11f;
        _top.OffsetBottom = bars;
        _bottom.OffsetTop = -bars;
        _caption.OffsetTop = _name.OffsetTop = -bars;
        _caption.OffsetBottom = _name.OffsetBottom = 0;
        // A flash of the result's colour as the title lands.
        float since = t - SwoopSeconds * 0.55f;
        _flash.Color = new Color(_flash.Color, since is > 0f and < 0.9f ? 0.22f * (1f - since / 0.9f) : 0f);
        _title.Modulate = new Color(1, 1, 1, Fade(t, SwoopSeconds * 0.55f, 0.5f, TotalSeconds - 0.6f));
        _title.PivotOffset = _title.Size / 2;
        float pop = Math.Clamp(since / 0.35f, 0f, 1f);
        _title.Scale = Vector2.One * (since > 0 ? 1.35f - 0.35f * Smooth(pop) : 1.35f);
        _caption.Modulate = new Color(1, 1, 1, Fade(t, SwoopSeconds + 0.2f, 0.6f, SwoopSeconds + HoldSeconds));
        _name.Modulate = new Color(1, 1, 1, Fade(t, SwoopSeconds + HoldSeconds + 0.3f, 0.7f, TotalSeconds - 0.2f));
        _skip.Modulate = new Color(1, 1, 1, Math.Clamp((t - 0.6f) / 0.5f, 0f, 0.8f));

        Vector3 pos;
        float pitch, dist;
        if (t < SwoopSeconds)
        {
            // Down out of the sky to where it ended: a long arc up and over when it is far.
            float s = Smooth(t / SwoopSeconds);
            float far = new Vector2(_focus.X - _fromPos.X, _focus.Z - _fromPos.Z).Length();
            float lift = Math.Min(far * 0.4f, 60f);
            pos = _fromPos.Lerp(_focus, s);
            pitch = Mathf.Lerp(_fromPitch, 24f, s) + Mathf.Sin(Mathf.Pi * s) * (lift > 4f ? 14f : 0f);
            dist = Mathf.Lerp(_fromDist, 30f, s) + Mathf.Sin(Mathf.Pi * s) * lift;
            _yaw = Mathf.Lerp(_fromYaw, _fromYaw + 70f, s);
        }
        else if (t < SwoopSeconds + HoldSeconds)
        {
            // Slowly round it, edging closer.
            float s = (t - SwoopSeconds) / HoldSeconds;
            pos = _focus;
            pitch = 24f - 4f * s;
            dist = 30f - 6f * s;
            _yaw += 9f * dt;
        }
        else
        {
            // Up and back over the winners.
            if (_slow) _clock.SlowMotion = SlowRise;
            float s = Smooth(Math.Clamp((t - SwoopSeconds - HoldSeconds) / RiseSeconds, 0f, 1f));
            pos = _focus.Lerp(_army, s);
            pitch = Mathf.Lerp(20f, 40f, s);
            dist = Mathf.Lerp(24f, 52f, s);
            _yaw += 6f * dt;
        }
        _rig.Drive(pos, _yaw, pitch, dist);
        if (t >= TotalSeconds) Finish();
    }

    private static float Smooth(float s) => s * s * (3f - 2f * s);

    /// <summary>0 before <paramref name="start"/>, rising over <paramref name="rise"/> seconds to 1, and falling to 0 over half a second before <paramref name="end"/>.</summary>
    private static float Fade(float t, float start, float rise, float end) =>
        Math.Clamp((t - start) / rise, 0f, 1f) * Math.Clamp((end - t) / 0.5f, 0f, 1f);

    /// <summary>For scripted checks (<c>print</c>).</summary>
    public string Describe() => $"finale={(Done ? (Skipped ? "skipped" : "done") : "playing")} finale_shot={_shotWhat} finale_time={Time:0.0}";
}
