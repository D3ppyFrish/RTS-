using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;

namespace Rts.Game;

/// <summary>
/// The action camera (see "Action camera" in docs/playing.md): turned on with Shift+C or the HUD's Action cam button, it
/// takes the camera and glides it between the most exciting moments of the match that <see cref="ActionDirector"/> finds
/// (big fights, boss attacks, sieges, faction powers, hero duels), framing each and slowly circling it, and swooping
/// up and over on a cut to somewhere far. The player gets the camera back the instant they move it (any camera key, the
/// window's edge, the middle mouse button, the wheel, the minimap, an alert) or give an order. It never turns on by
/// itself. With fog of war it shows only what the player can see; in a replay or as a spectator it sees everything.
/// It only reads the game and moves the camera, so a match plays exactly the same with it on or off.
/// </summary>
public partial class ActionCamera : Node
{
    /// <summary>Real seconds between looks for something better to watch.</summary>
    private const float LookEvery = 0.5f;
    /// <summary>How fast the camera follows the moment it watches (per second).</summary>
    private const float Follow = 1.6f;
    /// <summary>How fast the camera circles the moment it watches (degrees a real second).</summary>
    private const float Orbit = 4f;

    private Simulation _sim = null!;
    private CameraRig _rig = null!;
    private FogOfWar _fog = null!;
    private ActionDirector _director = null!;
    private Func<bool> _watching = () => false;

    private ActionShot? _shot;
    private float _sinceLook, _heldMs, _quietMs;
    // A cut under way: from where, how far along (0..1) and how long it takes.
    private Vector3 _fromPos, _toPos;
    private float _fromYaw, _toYaw, _fromPitch, _toPitch, _fromDist, _toDist, _lift, _cut = 1f, _cutTime = 1f;
    private float _yaw, _pitch, _dist;
    private Vector3 _pos;
    private int _swing = 1;
    // Where it put the camera last frame: anything else moving it (the minimap, an alert, a control group) hands it back.
    private Vector3 _drivenAt;

    /// <summary>True while the action camera has the camera.</summary>
    public bool On { get; private set; }

    /// <summary>What it is watching, in a few words, for the HUD's caption.</summary>
    public string Caption { get; private set; } = "";

    /// <summary>It turned on or off (the HUD's button and caption follow).</summary>
    public event Action<bool>? Toggled;

    /// <summary>Cuts made since it was turned on, and the last shot's kind (for scripted checks).</summary>
    public int Cuts { get; private set; }

    /// <param name="watching">True in a replay or as a spectator: no orders to give, and nothing hidden.</param>
    public void Init(Simulation sim, CameraRig rig, FogOfWar fog, Func<bool> watching)
    {
        _sim = sim;
        _rig = rig;
        _fog = fog;
        _watching = watching;
        _director = new ActionDirector(sim);
        BuildCaption();
        _rig.Moved += () => { if (On) TurnOff("the camera was moved"); };
        _sim.Scheduled += c => { if (On && !_watching() && c.PlayerId == PlayerControl.LocalPlayer) TurnOff("an order was given"); };
    }

    private PanelContainer _panel = null!;
    private Label _what = null!;

    /// <summary>The caption at the top of the screen while it is on: what it watches, and how to take the camera back.</summary>
    private void BuildCaption()
    {
        var layer = new CanvasLayer { Layer = 3 };
        AddChild(layer);
        var root = new Control { Theme = UiStyle.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(root);
        _panel = new PanelContainer { Name = "action_cam_caption", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _panel.AddThemeStyleboxOverride("panel", UiStyle.Box(UiStyle.Current.Fill, UiStyle.Current.Frame, alpha: 0.85f, margin: 8));
        root.AddChild(_panel);
        // At the foot of the screen, clear of the top bar's rows and the alerts; above the replay bar in a replay.
        Hud.Place(_panel, Control.LayoutPreset.CenterBottom, 0, _watching() ? -150 : -26);
        _panel.GrowHorizontal = Control.GrowDirection.Both;
        _panel.GrowVertical = Control.GrowDirection.Begin;
        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 2);
        _panel.AddChild(column);
        _what = Hud.MakeLabel("", 16);
        _what.Name = "action_cam_what";
        _what.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(_what);
        var hint = Hud.MakeLabel("Move the camera or give an order to take it back (Shift+C turns it off)", 12);
        hint.ThemeTypeVariation = UiStyle.Dim;
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(hint);
    }

    public void Toggle()
    {
        if (On) TurnOff("turned off");
        else TurnOn();
    }

    public void TurnOn()
    {
        if (On) return;
        On = true;
        Cuts = 0;
        _shot = null;
        _sinceLook = LookEvery; // look at once
        _pos = _rig.Position;
        _yaw = _rig.Yaw; _pitch = _rig.Pitch; _dist = _rig.Distance;
        _cut = 1f;
        _drivenAt = _rig.Position;
        Caption = "Looking for action";
        Hud.Place(_panel, Control.LayoutPreset.CenterBottom, 0, _watching() ? -150 : -26);
        _panel.Visible = true;
        Toggled?.Invoke(true);
    }

    public void TurnOff(string why)
    {
        if (!On) return;
        On = false;
        _shot = null;
        Caption = "";
        _panel.Visible = false;
        GD.Print($"Action camera off: {why}");
        Toggled?.Invoke(false);
    }

    public void UpdateFrame(float delta)
    {
        if (!On) return;
        // Someone else moved the camera (the minimap, an alert, a control group pressed twice): it is theirs again.
        if (_rig.Position.DistanceTo(_drivenAt) > 0.01f)
        {
            TurnOff("the camera was moved");
            return;
        }
        _sinceLook += delta;
        if (_shot != null) _heldMs += delta * 1000f;
        if (_sinceLook >= LookEvery)
        {
            float step = _sinceLook * 1000f;
            _sinceLook = 0;
            Look(step);
        }
        Glide(delta);
        _what.Text = "Action camera: " + Caption;
    }

    /// <summary>What there is to watch now, and whether to stay, follow or cut.</summary>
    private void Look(float stepMs)
    {
        var found = _director.Find(_fog.Enabled ? _fog.Sees : null);
        bool still = _shot is { } now && found.Exists(s => ActionDirector.Same(s, now));
        _quietMs = still || _shot == null ? 0 : _quietMs + stepMs;
        var (next, cut) = ActionDirector.Choose(_shot, (int)_heldMs, (int)_quietMs, found);
        if (next is not { } shot)
        {
            if (_shot != null) Caption = "Looking for action";
            _shot = null;
            return;
        }
        if (cut) CutTo(shot);
        _shot = shot;
        Caption = _director.Caption(shot);
        // Followed where it moved: the framing eases to it.
        if (!cut) (_toPos, _toPitch, _toDist) = (FocusOf(shot), PitchOf(shot), DistanceOf(shot));
    }

    private void CutTo(ActionShot shot)
    {
        Cuts++;
        _heldMs = 0;
        _quietMs = 0;
        _fromPos = _pos; _fromYaw = _yaw; _fromPitch = _pitch; _fromDist = _dist;
        _toPos = FocusOf(shot);
        _toPitch = PitchOf(shot);
        _toDist = DistanceOf(shot);
        // Swing round a little each cut, one way then the other, so each shot is from a new side.
        _swing = -_swing;
        _toYaw = _yaw + _swing * 35f;
        float far = new Vector2(_toPos.X - _fromPos.X, _toPos.Z - _fromPos.Z).Length();
        // Near: a quick glide. Far: a longer swoop, up over the land and down again.
        _cutTime = Mathf.Clamp(0.9f + far / 60f, 0.9f, 2.6f);
        _lift = far < 20f ? 0f : Mathf.Min(far * 0.45f, 70f);
        _cut = 0f;
    }

    private void Glide(float delta)
    {
        if (_cut < 1f)
        {
            _cut = Mathf.Min(1f, _cut + delta / _cutTime);
            float s = _cut * _cut * (3f - 2f * _cut); // ease in and out
            _pos = _fromPos.Lerp(_toPos, s);
            _yaw = Mathf.Lerp(_fromYaw, _toYaw, s);
            _pitch = Mathf.Lerp(_fromPitch, _toPitch, s) + Mathf.Sin(Mathf.Pi * s) * (_lift > 0 ? 12f : 0f);
            _dist = Mathf.Lerp(_fromDist, _toDist, s) + Mathf.Sin(Mathf.Pi * s) * _lift;
        }
        else
        {
            float k = 1f - Mathf.Exp(-Follow * delta);
            if (_shot != null)
            {
                _pos = _pos.Lerp(_toPos, k);
                _pitch = Mathf.Lerp(_pitch, _toPitch, k);
                _dist = Mathf.Lerp(_dist, _toDist, k);
            }
            // Slowly round the moment (and round where it was while nothing is on).
            _yaw += Orbit * delta * _swing;
        }
        _rig.Drive(_pos, _yaw, _pitch, _dist);
        _drivenAt = _rig.Position;
    }

    private Vector3 FocusOf(ActionShot s) =>
        new Vector3(s.X + 0.5f, Mathf.Max(0, s.Y), s.Z + 0.5f) * ChunkMesher.BlockSize;

    /// <summary>Close and low on a boss, high on a power's ring, between for a battle.</summary>
    private static float PitchOf(ActionShot s) => s.Kind switch
    {
        ActionKind.Boss => 30f,
        ActionKind.Duel => 28f,
        ActionKind.Power or ActionKind.GrandSpell => 52f,
        ActionKind.Snatch => 20f,
        ActionKind.Mine => 34f,
        ActionKind.Siege => 40f,
        _ => 36f,
    };

    /// <summary>Far enough back to frame the whole moment, never so far that the fighters are specks.</summary>
    private static float DistanceOf(ActionShot s)
    {
        float span = s.Span * ChunkMesher.BlockSize;
        float k = s.Kind is ActionKind.Duel or ActionKind.Boss or ActionKind.Snatch ? 1.4f : 1.8f;
        return Mathf.Clamp(span * k + 8f, 14f, 75f);
    }

    /// <summary>For scripted checks (<c>print</c>): on or off, what it watches and the cuts made.</summary>
    public string Describe() =>
        $"action_camera={(On ? "on" : "off")} action_shot={(_shot is { } s ? s.Kind.ToString() : "none")} action_cuts={Cuts} action_caption=\"{Caption}\"";
}
