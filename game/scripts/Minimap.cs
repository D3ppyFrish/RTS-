using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// The minimap in the bottom right corner: the whole map from above, as you know it. The land is drawn in the
/// colour of its top block (grass, sand, water, trees, stone, roads, roofs), lighter where it is high, with
/// a little shading on slopes; ground you have never seen is nearly black (the lie of the land just shows, as in the world) and ground you saw before but cannot
/// see now is dimmed, as in the world (<see cref="FogOfWar"/>). Buildings are squares and units dots in their
/// player's colour (your selected units white), only where you can see them (and never a hidden village you
/// have not found); a white outline shows the ground the camera looks at; each alert flashes a ring where it
/// happened for a few seconds after it comes in.
///
/// Left click (or drag) on it moves the camera there; right click sends the selected units there, keeping their
/// shape, and Ctrl+right click attack-moves them, as on open ground in the world. F3 hides and shows it.
///
/// The land is redrawn a few rows at a time, every frame, so digging, building and the fog show within a
/// fraction of a second without a frame's hitch on a big map.
/// </summary>
public partial class Minimap : PanelContainer
{
    /// <summary>The map's size on screen, in pixels (square; the map is drawn to fit).</summary>
    public const int Size = 184;
    /// <summary>At most this many texels across: a bigger map samples one column in every few.</summary>
    private const int MaxTexels = 256;
    /// <summary>Rows of texels redrawn every frame.</summary>
    private const int RowsPerFrame = 12;
    /// <summary>Seconds an alert's ring flashes on the map after it comes in.</summary>
    public const double PingSeconds = 5;

    private static readonly Color Unseen = new(0.05f, 0.05f, 0.06f);
    private static readonly Color Neutral = new(0.8f, 0.8f, 0.8f);

    private Simulation _sim = null!;
    private PlayerControl _control = null!;
    private Alerts _alerts = null!;
    private MapView _view = null!;
    private Image _image = null!;
    private ImageTexture _texture = null!;
    private byte[] _pixels = Array.Empty<byte>();
    private int[] _heights = Array.Empty<int>();
    private int _step, _texW, _texH, _row;
    private bool _dragging;
    private readonly HashSet<int> _selected = new();

    // For scripted tests: what was drawn last, and the last order given on the map.
    private int _unitsShown, _buildingsShown;
    private Rect2 _viewRect;
    private string _lastOrder = "none";

    public void Init(Simulation sim, PlayerControl control, Alerts alerts)
    {
        _sim = sim;
        _control = control;
        _alerts = alerts;
        Name = "minimap";
        MouseFilter = MouseFilterEnum.Ignore;
        var w = sim.World;
        _step = Math.Max(1, (Math.Max(w.SizeX, w.SizeZ) + MaxTexels - 1) / MaxTexels);
        _texW = (w.SizeX + _step - 1) / _step;
        _texH = (w.SizeZ + _step - 1) / _step;
        _pixels = new byte[_texW * _texH * 3];
        _heights = new int[_texW * _texH];
        _image = Image.CreateFromData(_texW, _texH, false, Image.Format.Rgb8, _pixels);
        // The whole map once, before the first frame, so it never starts black.
        for (int z = 0; z < _texH; z++) DrawRow(z);
        _image.SetData(_texW, _texH, false, Image.Format.Rgb8, _pixels);
        _texture = ImageTexture.CreateFromImage(_image);

        _view = new MapView(this)
        {
            Name = "minimap_view",
            CustomMinimumSize = new Vector2(Size, Size),
            // Pass, not Stop: what the map does not take (a box drag in the world let go over it, say) goes on to the world.
            MouseFilter = MouseFilterEnum.Pass,
        };
        AddChild(_view);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F3 })
        {
            Visible = !Visible;
            GetViewport().SetInputAsHandled();
        }
    }

    /// <summary>Redraws the next few rows of the land, and the units, buildings and view over it. Call every frame.</summary>
    public void Refresh()
    {
        if (!Visible) return;
        for (int k = 0; k < RowsPerFrame; k++)
        {
            DrawRow(_row);
            _row = (_row + 1) % _texH;
        }
        _image.SetData(_texW, _texH, false, Image.Format.Rgb8, _pixels);
        _texture.Update(_image);
        _view.QueueRedraw();
    }

    // ---- The land ----

    private void DrawRow(int tz)
    {
        var world = _control.Fog.World;
        var fog = _control.Fog;
        int top = world.SizeY - 1;
        int z = Math.Min(tz * _step + _step / 2, world.SizeZ - 1);
        for (int tx = 0; tx < _texW; tx++)
        {
            int x = Math.Min(tx * _step + _step / 2, world.SizeX - 1);
            int y = top;
            BlockType block = BlockType.Air;
            for (; y >= 0; y--)
            {
                block = world.Get(x, y, z);
                if (block != BlockType.Air) break;
            }
            int t = tz * _texW + tx;
            _heights[t] = y;
            Color c = y < 0 ? Unseen : ChunkMesher.ColorOf(block);
            // Higher ground lighter; a slope facing the light (north-west) lighter still, one facing away darker.
            float lift = 0.8f + 0.4f * Math.Clamp(y / (float)Math.Max(1, world.SizeY / 2), 0f, 1f);
            int before = tx > 0 ? _heights[t - 1] : y, above = tz > 0 ? _heights[t - _texW] : y;
            float slope = Math.Clamp((y - before + y - above) * 0.06f / _step, -0.25f, 0.25f);
            c = new Color(c.R * (lift + slope), c.G * (lift + slope), c.B * (lift + slope));
            c = fog.SightAt(x, z) switch
            {
                Sight.Unseen => c.Darkened(0.82f),
                Sight.Seen => c.Darkened(0.5f),
                _ => c,
            };
            _pixels[t * 3] = (byte)(Math.Clamp(c.R, 0f, 1f) * 255);
            _pixels[t * 3 + 1] = (byte)(Math.Clamp(c.G, 0f, 1f) * 255);
            _pixels[t * 3 + 2] = (byte)(Math.Clamp(c.B, 0f, 1f) * 255);
        }
    }

    // ---- Map and screen ----

    /// <summary>Pixels per block column on the map.</summary>
    private float Scale => Size / (float)Math.Max(_sim.World.SizeX, _sim.World.SizeZ);

    private Vector2 ToMap(float x, float z) => new(x * Scale, z * Scale);

    /// <summary>The block column under a point of the map (in the view's own pixels).</summary>
    private (int X, int Z) ToWorld(Vector2 p) =>
        (Math.Clamp((int)(p.X / Scale), 0, _sim.World.SizeX - 1), Math.Clamp((int)(p.Y / Scale), 0, _sim.World.SizeZ - 1));

    /// <summary>For scripted input: where column (x, z) is drawn on screen.</summary>
    public Vector2 ScreenPoint(int x, int z) => _view.GetGlobalRect().Position + ToMap(x + 0.5f, z + 0.5f);

    private void Look(Vector2 p)
    {
        var (x, z) = ToWorld(p);
        _control.LookAt(x, Math.Max(0, _sim.World.SurfaceHeight(x, z)), z);
    }

    private void Input(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } mb:
                _dragging = mb.Pressed;
                if (mb.Pressed) Look(mb.Position);
                _view.AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } mb:
            {
                var (x, z) = ToWorld(mb.Position);
                bool attack = mb.CtrlPressed;
                if (_control.OrderTo(x, z, attack)) _lastOrder = $"{(attack ? "attack" : "move")}:{x},{z}";
                _view.AcceptEvent();
                break;
            }
            case InputEventMouseMotion motion when _dragging:
                Look(motion.Position);
                _view.AcceptEvent();
                break;
        }
    }

    // ---- Drawing over the land ----

    private void Draw(Control view)
    {
        view.DrawTextureRect(_texture, new Rect2(Vector2.Zero, ToMap(_texW * _step, _texH * _step)), false);
        var fog = _control.Fog;
        int me = PlayerControl.LocalPlayer;
        float s = Scale;

        _buildingsShown = 0;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Planned && b.Owner != me) continue;
            if (!fog.Shows(b)) continue;
            var colour = b.Owner is >= 0 and < 8 ? UnitRenderer.TeamColors[b.Owner] : Neutral;
            if (b.Planned) colour.A = 0.35f;
            else if (b.State == Rts.Sim.Economy.BuildingState.Site) colour.A = 0.6f;
            var at = ToMap(b.X, b.Z);
            var size = new Vector2(Math.Max(3f, (b.MaxX - b.X + 1) * s), Math.Max(3f, (b.MaxZ - b.Z + 1) * s));
            view.DrawRect(new Rect2(at, size), colour);
            view.DrawRect(new Rect2(at, size), new Color(0, 0, 0, colour.A * 0.8f), false, 1f);
            _buildingsShown++;
        }

        _selected.Clear();
        foreach (int id in _control.Selected) _selected.Add(id);
        var u = _sim.Units;
        _unitsShown = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || !fog.Shows(i)) continue;
            int owner = u.Owner[i];
            var colour = _selected.Contains(u.Id[i]) ? Colors.White : owner is >= 0 and < 8 ? UnitRenderer.TeamColors[owner] : Neutral;
            var at = ToMap(u.X[i].ToFloat(), u.Z[i].ToFloat());
            view.DrawRect(new Rect2(at - new Vector2(1.5f, 1.5f), new Vector2(3f, 3f)), colour);
            _unitsShown++;
        }
        // Each warlord in sight, as a red diamond ringed in black, so he stands out from his warband (MonsterSystem.Warlord.cs).
        foreach (var camp in _sim.Monsters.Warlords)
        {
            if (camp.Cleared || camp.Pack.Count == 0) continue;
            int i = u.IndexOf(camp.Pack[0]);
            if (i < 0 || !fog.Shows(i)) continue;
            var at = ToMap(u.X[i].ToFloat(), u.Z[i].ToFloat());
            var diamond = new[] { at + new Vector2(0, -5), at + new Vector2(5, 0), at + new Vector2(0, 5), at + new Vector2(-5, 0), at + new Vector2(0, -5) };
            view.DrawColoredPolygon(diamond[..4], new Color(0.9f, 0.15f, 0.1f));
            view.DrawPolyline(diamond, Colors.Black, 1.5f);
        }

        foreach (var (x, z, colour, age) in _alerts.Recent(PingSeconds))
        {
            // A ring that shrinks onto the place, again each second.
            float phase = (float)(age % 1.0);
            var ring = new Color(colour.Lightened(0.35f), 1f - phase * 0.6f);
            view.DrawArc(ToMap(x + 0.5f, z + 0.5f), 4f + 10f * (1f - phase), 0, Mathf.Tau, 20, ring, 2f);
        }

        DrawCameraView(view);
    }

    /// <summary>The ground the camera looks at: where the corners of the screen meet the ground at the focus's height.</summary>
    private void DrawCameraView(Control view)
    {
        var camera = _control.Rig.Camera;
        var screen = camera.GetViewport().GetVisibleRect().Size;
        float ground = _control.Rig.GlobalPosition.Y;
        float far = 400f; // metres: a corner looking above the horizon is cut off this far out
        var corners = new[] { Vector2.Zero, new Vector2(screen.X, 0), screen, new Vector2(0, screen.Y) };
        var points = new Vector2[5];
        float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
        for (int k = 0; k < 4; k++)
        {
            var from = camera.ProjectRayOrigin(corners[k]);
            var dir = camera.ProjectRayNormal(corners[k]);
            float t = dir.Y < -0.01f ? (ground - from.Y) / dir.Y : far;
            t = Math.Clamp(t, 0f, far);
            var hit = (from + dir * t) / ChunkMesher.BlockSize;
            points[k] = ToMap(hit.X, hit.Z);
            minX = Math.Min(minX, hit.X); maxX = Math.Max(maxX, hit.X);
            minZ = Math.Min(minZ, hit.Z); maxZ = Math.Max(maxZ, hit.Z);
        }
        points[4] = points[0];
        _viewRect = new Rect2(minX, minZ, maxX - minX, maxZ - minZ);
        view.DrawPolyline(points, new Color(1, 1, 1, 0.9f), 1.5f);
    }

    /// <summary>For scripted tests: whether the map shows, what it drew, the camera's ground and the last order on it.</summary>
    public string Describe()
    {
        var focus = _control.CameraColumn;
        return $"minimap={(Visible ? "on" : "off")} map_units={_unitsShown} map_buildings={_buildingsShown} " +
               $"map_view={(int)_viewRect.Position.X},{(int)_viewRect.Position.Y},{(int)_viewRect.End.X},{(int)_viewRect.End.Y} " +
               $"map_focus={focus.X},{focus.Z} map_order={_lastOrder}";
    }

    /// <summary>The square the map is drawn in: draws through the minimap and hands it the mouse.</summary>
    private sealed partial class MapView : Control
    {
        private readonly Minimap _map;

        public MapView(Minimap map) => _map = map;

        public override void _Draw() => _map.Draw(this);

        public override void _GuiInput(InputEvent e) => _map.Input(e);
    }
}
