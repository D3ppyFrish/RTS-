using Godot;

namespace Rts.Game;

/// <summary>
/// Keeping the traced light (<see cref="Traced"/>) true to a world that changes, and the game smooth.
///
/// The engine traces its light through a field of distances it draws of the land once, as the camera comes to each
/// part of it; it never looks again at what is already drawn. So a wall going up, a wood cut down or a tunnel dug
/// would be lit as the land was before. Here the field is drawn afresh when the land near the camera has changed
/// and gone quiet (<see cref="KeepTraceFresh"/>): the light dips by a few hundredths for a few frames as it
/// gathers again, so it is not done more often than every <see cref="RefreshEvery"/> seconds. The same when the
/// height slice cuts the world open or shuts it, and when the windows light at dusk and go dark at dawn.
///
/// Only the land is in the field (the chunks: ground, trees, buildings). Everything else that is drawn (units,
/// clouds, ghosts, falling pieces, effects) is lit by the traced light but casts none of it, as it moves and the
/// field would keep it where it first stood.
///
/// And a frame rate that stays low turns the Lighting down a step, where the player has not picked it themselves
/// (<see cref="WatchFrameRate"/>).
/// </summary>
public partial class WorldLighting
{
    /// <summary>Metres from the camera within which a change to the land has the traced light drawn afresh.</summary>
    private const float StaleReach = 180f;
    /// <summary>Seconds the land must have been left alone before the traced light is drawn afresh, so not in the middle of a collapse.</summary>
    private const double RefreshQuiet = 1.5;
    /// <summary>Seconds after the first change at most, however much goes on changing.</summary>
    private const double RefreshLatest = 6;
    /// <summary>Seconds between two refreshes at least.</summary>
    private const double RefreshEvery = 10;

    private Vector3 _eye;
    private double _clock, _staleSince = -1, _lastChange = -100, _refreshedAt = -100;
    private bool _flip, _windowsLit;

    /// <summary>How often the traced light has been drawn afresh, for a scripted run's print.</summary>
    public int TraceRefreshes { get; private set; }

    private void WatchTheLand()
    {
        _sim.World.BlockChanged += OnBlockChanged;
        var tree = GetTree();
        tree.NodeAdded += KeepOutOfTrace;
        tree.NodeAdded += NoteLamp;
        foreach (var node in GetParent().FindChildren("*", "GeometryInstance3D", true, false)) KeepOutOfTrace(node);
    }

    private void StopWatching()
    {
        if (_sim != null) _sim.World.BlockChanged -= OnBlockChanged;
        if (!IsInsideTree()) return;
        GetTree().NodeAdded -= KeepOutOfTrace;
        GetTree().NodeAdded -= NoteLamp;
    }

    /// <summary>Only the land casts traced light: anything else drawn is lit by it and left out of its field.</summary>
    private static void KeepOutOfTrace(Node node)
    {
        if (node is GeometryInstance3D g && g.GetParent() is not ChunkRenderer)
            g.GIMode = GeometryInstance3D.GIModeEnum.Disabled;
    }

    private void OnBlockChanged(int x, int y, int z)
    {
        if (!Traced) return;
        float dx = (x + 0.5f) * ChunkMesher.BlockSize - _eye.X, dz = (z + 0.5f) * ChunkMesher.BlockSize - _eye.Z;
        if (dx * dx + dz * dz < StaleReach * StaleReach) LandChanged();
    }

    /// <summary>The land the camera sees is no longer as the traced light has it (blocks changed, the slice moved): it is drawn afresh shortly.</summary>
    public void LandChanged()
    {
        if (_staleSince < 0) _staleSince = _clock;
        _lastChange = _clock;
    }

    private void KeepTraceFresh(double delta, DayCycle.Light light)
    {
        _clock += delta;
        _eye = _rig.Camera.GlobalPosition;
        if (!Traced) { _staleSince = -1; return; }
        // The windows' lamplight is part of the field: it is drawn again as they light and as they go dark.
        bool lit = light.Lanterns > 0.5f;
        if (lit != _windowsLit) { _windowsLit = lit; LandChanged(); }
        if (_staleSince < 0 || _clock - _refreshedAt < RefreshEvery) return;
        if (_clock - _lastChange < RefreshQuiet && _clock - _staleSince < RefreshLatest) return;
        // The engine draws its field again when its make-up changes: a cell a hair bigger or smaller is enough.
        _flip = !_flip;
        _env.SdfgiMinCellSize = TraceCell * (_flip ? 1.0004f : 1f);
        _refreshedAt = _clock;
        // Changes in the last moments may not be in the meshes yet: once more after the wait, then.
        _staleSince = _clock - _lastChange < 0.5 ? _clock : -1;
        TraceRefreshes++;
    }

    /// <summary>Frames a second under which the game counts as running slowly.</summary>
    private const double SlowFps = 24;
    /// <summary>Seconds of a match before the frame rate is judged (shaders and the land are still loading).</summary>
    private const double WarmUp = 25;
    private const double Window = 5;
    private const int SlowWindows = 3;

    private double _played, _windowTime;
    private int _windowFrames, _slow;
    private CanvasLayer? _notice;
    private double _noticeLeft;

    /// <summary>
    /// Turns the Lighting down a step when the game has run under <see cref="SlowFps"/> frames a second for a
    /// quarter of a minute, and says so. Only in real play (not scripted runs), on the full renderer, and only
    /// until the player picks a Lighting themselves.
    /// </summary>
    private void WatchFrameRate(double delta)
    {
        if (_notice != null && (_noticeLeft -= delta) <= 0) { _notice.QueueFree(); _notice = null; }
        if (!_full || !GameSettings.UseSaved || GameSettings.LightingChosen || GameSettings.Lighting == LightingQuality.Low) return;
        // Not while the game stands still or cannot be seen: nothing to judge.
        if (GetTree().Paused || ChunkRenderer.Settling || !DisplayServer.WindowIsFocused() || delta > 1.0)
        {
            _windowTime = 0; _windowFrames = 0;
            return;
        }
        if ((_played += delta) < WarmUp) return;
        _windowTime += delta;
        _windowFrames++;
        if (_windowTime < Window) return;
        _slow = _windowFrames / _windowTime < SlowFps ? _slow + 1 : 0;
        _windowTime = 0; _windowFrames = 0;
        if (_slow < SlowWindows) return;
        _slow = 0;
        _played = WarmUp - 10; // a moment for the lighter look to settle before it is judged in turn
        if (GameSettings.TurnDownLighting())
            Notice($"The game was running slowly, so the lighting is now {GameSettings.Lighting}. Pick your own in Options (F11).");
    }

    private void Notice(string text)
    {
        _notice?.QueueFree();
        var label = new Label { Text = text, Theme = UiStyle.Theme };
        var panel = new PanelContainer { Name = "lighting_notice", Theme = UiStyle.Theme };
        panel.AddThemeStyleboxOverride("panel", UiStyle.Panel());
        panel.AddChild(label);
        panel.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        panel.GrowHorizontal = Control.GrowDirection.Both;
        panel.Position = new Vector2(0, 64);
        _notice = new CanvasLayer { Layer = 20 };
        _notice.AddChild(panel);
        AddChild(_notice);
        _noticeLeft = 14;
    }
}
