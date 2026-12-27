using System;
using Godot;

namespace Rts.Game;

/// <summary>
/// Free 3D RTS camera orbiting a focus point on the ground.
///   Pan:    WASD / arrow keys, or hold Shift + middle mouse and drag
///   Orbit:  hold middle mouse and drag (horizontal = rotate, vertical = tilt), or Q/E and R/F
///   Zoom:   mouse wheel (moves the camera toward or away from the focus point)
///   Edge:   the mouse at the window's edge pans too, if edge scrolling is on (see <see cref="GameSettings"/>)
/// Pan and turn speeds are scaled by the Options panel's (<see cref="GameSettings.PanSpeed"/>, <see cref="GameSettings.RotateSpeed"/>).
/// Command-line overrides for screenshots: --cam-yaw, --cam-pitch, --cam-distance.
/// </summary>
public partial class CameraRig : Node3D
{
    public float MinDistance { get; set; } = 6f;
    public float MaxDistance { get; set; } = 320f;
    /// <summary>Low enough to look out to the horizon and see the sun rise and set (see <see cref="WorldLighting"/>).</summary>
    public float MinPitch { get; set; } = 3f;
    public float MaxPitch { get; set; } = 85f;
    public float PanSpeed { get; set; } = 25f;
    public float KeyRotateSpeed { get; set; } = 90f;
    public float MouseRotateSpeed { get; set; } = 0.3f;

    public float Yaw { get; set; } = 45f;
    public float Pitch { get; set; } = 50f;
    public float Distance { get; set; } = 60f;

    private float _targetDistance;
    private Camera3D _camera = null!;
    private bool _orbiting;
    private bool _panning;
    // Whether the mouse is in the window: set by moving it there, cleared when it leaves (edge scrolling).
    private bool _mouseIn;

    public Camera3D Camera => _camera;

    /// <summary>How hard the camera is being shaken (0 to 1), and the clock its shaking runs on (seconds).</summary>
    private float _jolt, _joltClock;
    /// <summary>The furthest the hardest jolt turns the camera off its aim (degrees): a few pixels, never the view.</summary>
    private const float JoltDegrees = 0.55f;

    /// <summary>
    /// Shakes the camera for a moment: something heavy came down near where it looks. <paramref name="strength"/>
    /// is 0 to 1; a harder jolt takes the place of one still dying away. Off with the Camera shake option.
    /// </summary>
    public void Jolt(float strength)
    {
        if (!GameSettings.CameraShake) return;
        _jolt = Math.Max(_jolt, Math.Clamp(strength, 0f, 1f));
    }

    /// <summary>
    /// The player moved the camera themselves: a camera key, the window's edge, the middle mouse button or the wheel.
    /// The action camera (<see cref="ActionCamera"/>) hands the camera back at once.
    /// </summary>
    public event Action? Moved;

    public override void _Ready()
    {
        _camera = new Camera3D { Projection = Camera3D.ProjectionType.Perspective, Fov = 50f, Near = 0.1f, Far = 1000f };
        AddChild(_camera);
        _targetDistance = Distance;
        UpdateTransform();
        GetWindow().MouseExited += () => _mouseIn = false;
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventMouseMotion) _mouseIn = true;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        var input = Vector2.Zero;
        // Keys typed into a text box (the chat line, a search) do not move the camera.
        bool keys = !EncyclopediaPanel.IsOpen && GetViewport().GuiGetFocusOwner() is not (LineEdit or TextEdit);
        if (keys && (KeyBindings.Held("camera_up") || Input.IsKeyPressed(Key.Up))) input.Y -= 1;
        if (keys && (KeyBindings.Held("camera_down") || Input.IsKeyPressed(Key.Down))) input.Y += 1;
        if (keys && (KeyBindings.Held("camera_left") || Input.IsKeyPressed(Key.Left))) input.X -= 1;
        if (keys && (KeyBindings.Held("camera_right") || Input.IsKeyPressed(Key.Right))) input.X += 1;
        if (!EncyclopediaPanel.IsOpen) input += EdgeInput();
        if (input != Vector2.Zero)
        {
            Moved?.Invoke();
            Pan(input.Normalized() * PanSpeed * PanScale * dt * (Distance / 60f));
        }

        float turn = KeyRotateSpeed * TurnScale * dt;
        if (keys && KeyBindings.Held("camera_turn_left")) Yaw -= turn;
        if (keys && KeyBindings.Held("camera_turn_right")) Yaw += turn;
        if (keys && KeyBindings.Held("camera_tilt_up")) Pitch += turn * 0.5f;
        if (keys && KeyBindings.Held("camera_tilt_down")) Pitch -= turn * 0.5f;
        if (keys && (KeyBindings.Held("camera_turn_left") || KeyBindings.Held("camera_turn_right")
                     || KeyBindings.Held("camera_tilt_up") || KeyBindings.Held("camera_tilt_down")))
            Moved?.Invoke();

        Distance = Mathf.Lerp(Distance, _targetDistance, Mathf.Min(1f, dt * 10f));
        // A jolt dies away in half a second or so, the hard start of it fastest.
        _joltClock += dt;
        _jolt = Mathf.MoveToward(_jolt, 0f, dt * (1.1f + 2.4f * _jolt));
        UpdateTransform();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Middle or MouseButton.WheelUp or MouseButton.WheelDown })
            Moved?.Invoke();
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Middle } mb:
                _panning = mb.Pressed && mb.ShiftPressed;
                _orbiting = mb.Pressed && !mb.ShiftPressed;
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp }:
                _targetDistance = Mathf.Max(MinDistance, _targetDistance * 0.9f);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown }:
                _targetDistance = Mathf.Min(MaxDistance, _targetDistance * 1.1f);
                break;
            case InputEventMouseMotion motion when _orbiting:
                Yaw -= motion.Relative.X * MouseRotateSpeed * TurnScale;
                Pitch += motion.Relative.Y * MouseRotateSpeed * TurnScale;
                break;
            case InputEventMouseMotion motion when _panning:
                Pan(-motion.Relative * 0.002f * Distance);
                break;
        }
    }

    private static float PanScale => GameSettings.PanSpeed / 100f;
    private static float TurnScale => GameSettings.RotateSpeed / 100f;

    /// <summary>How many pixels from the window's edge the mouse pans the camera.</summary>
    public const float EdgeMargin = 6f;

    /// <summary>
    /// The pan from the mouse touching the window's edge: only with edge scrolling on, the window focused, the
    /// mouse inside it and no mouse button held (so dragging a box or orbiting near the edge doesn't scroll), and
    /// never with the Options panel open.
    /// </summary>
    private Vector2 EdgeInput()
    {
        if (!GameSettings.EdgeScrollActive || OptionsPanel.IsOpen || !_mouseIn || !(GameSettings.EdgeScrollTest || DisplayServer.WindowIsFocused())) return Vector2.Zero;
        if (Input.IsMouseButtonPressed(MouseButton.Left) || Input.IsMouseButtonPressed(MouseButton.Right) || _orbiting || _panning)
            return Vector2.Zero;
        var viewport = GetViewport();
        var size = viewport.GetVisibleRect().Size;
        var at = viewport.GetMousePosition();
        if (at.X < 0 || at.Y < 0 || at.X > size.X || at.Y > size.Y) return Vector2.Zero;
        var edge = Vector2.Zero;
        if (at.X <= EdgeMargin) edge.X -= 1;
        else if (at.X >= size.X - EdgeMargin) edge.X += 1;
        if (at.Y <= EdgeMargin) edge.Y -= 1;
        else if (at.Y >= size.Y - EdgeMargin) edge.Y += 1;
        return edge;
    }

    /// <summary>Instantly sets the view (used by tests and screenshots).</summary>
    public void SetView(float yaw, float pitch, float distance)
    {
        Yaw = yaw; Pitch = pitch; Distance = _targetDistance = distance;
        if (_camera != null) UpdateTransform();
    }

    /// <summary>Puts the camera where the action camera wants it this frame: the focus point and the view, at once.</summary>
    public void Drive(Vector3 focus, float yaw, float pitch, float distance)
    {
        Position = focus;
        Yaw = yaw; Pitch = pitch; Distance = _targetDistance = Mathf.Clamp(distance, MinDistance, MaxDistance);
        if (_camera != null) UpdateTransform();
    }

    private void Pan(Vector2 screenDelta)
    {
        // Move the focus point along the ground relative to where the camera faces.
        var move = new Vector3(screenDelta.X, 0, screenDelta.Y).Rotated(Vector3.Up, Mathf.DegToRad(-Yaw));
        Position += move;
    }

    private void UpdateTransform()
    {
        Pitch = Mathf.Clamp(Pitch, MinPitch, MaxPitch);
        Distance = Mathf.Clamp(Distance, MinDistance, MaxDistance);
        float yaw = Mathf.DegToRad(-Yaw), pitch = Mathf.DegToRad(Pitch);
        var offset = new Vector3(
            Mathf.Sin(yaw) * Mathf.Cos(pitch),
            Mathf.Sin(pitch),
            Mathf.Cos(yaw) * Mathf.Cos(pitch)) * Distance;
        _camera.Position = offset;
        _camera.LookAt(GlobalPosition, Vector3.Up);
        if (_jolt > 0.002f)
        {
            // Off its aim by a hair, up and down the most, to and fro at speeds that never fall in step.
            float t = _joltClock, by = Mathf.DegToRad(JoltDegrees) * _jolt * Mathf.Sqrt(_jolt);
            float tilt = (Mathf.Sin(t * 53f) + 0.6f * Mathf.Sin(t * 91f + 1.3f)) * 0.62f * by;
            float turn = (Mathf.Sin(t * 47f + 2.1f) + 0.6f * Mathf.Sin(t * 79f)) * 0.42f * by;
            float roll = Mathf.Sin(t * 39f + 0.7f) * 0.35f * by;
            _camera.RotateObjectLocal(Vector3.Right, tilt);
            _camera.RotateObjectLocal(Vector3.Up, turn);
            _camera.RotateObjectLocal(Vector3.Back, roll);
        }
    }
}
