using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Rts.Sim;
using Rts.Sim.Content;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// The map editor (issue #389): the design doc's handmade maps. Opened from the start screen's Map editor button (or
/// --map-editor[=NAME]), it shows a map as a match would, with the camera of a match, and a panel of tools on the
/// left. Left click (and drag) uses the tool picked with a round brush; Ctrl+Z (or Undo) takes the last stroke back.
/// The rules of every tool are in <see cref="MapEditor"/>; this only draws, takes the mouse and saves through
/// <see cref="Maps"/>. Its controls are named for scripted input: editor_tool_raise (lower, level, smooth, paint,
/// flood, drain, plant, clear), editor_start_1 to editor_start_7, editor_biome, editor_brush, editor_strength,
/// editor_name, editor_save, editor_undo, editor_seed, editor_size, editor_new_seed, editor_new_flat, editor_open,
/// editor_open_button and editor_back.
/// </summary>
public partial class MapEditorScreen : Node3D
{
    private const float Bs = ChunkMesher.BlockSize;

    /// <summary>Back to the start screen was pressed.</summary>
    public event Action? BackPressed;

    /// <summary>Most bytes the undo history keeps; the oldest strokes are forgotten past it.</summary>
    private const long UndoBudget = 256L << 20;

    /// <summary>Seconds between dabs while the mouse is held still.</summary>
    private const double DabEvery = 0.08;

    private static readonly (MapTool Tool, string Id, string Name, string Tip)[] Tools =
    {
        (MapTool.Raise, "raise", "Raise", "Raise the ground: most in the middle of the brush, less at its rim. Hold to keep raising."),
        (MapTool.Lower, "lower", "Lower", "Lower the ground the same way. Water that stood over it fills what is dug out."),
        (MapTool.Level, "level", "Level", "Level the ground to the height where the stroke began."),
        (MapTool.Smooth, "smooth", "Smooth", "Smooth the ground: each column moves towards its neighbours' height."),
        (MapTool.Paint, "paint", "Paint", "Paint the biome picked below, and its ground: grass, sand, mud or gloom moss."),
        (MapTool.Flood, "flood", "Flood", "Fill low ground with water up to the sea level."),
        (MapTool.Drain, "drain", "Drain", "Take the water away."),
        (MapTool.Plant, "plant", "Plant trees", "Plant trees of each column's biome, spaced like a wood. Strength is how thick the wood is."),
        (MapTool.ClearTrees, "clear", "Clear trees", "Cut every tree in the brush away."),
    };

    private static readonly (Biome Biome, string Name)[] Biomes =
    {
        (Biome.Grassland, "Grassland"), (Biome.Forest, "Forest"), (Biome.Hills, "Hills"), (Biome.Swamp, "Swamp"),
        (Biome.Beach, "Beach"), (Biome.Ocean, "Ocean"), (Biome.River, "River"), (Biome.Wilds, "Shadowed wilds"),
    };

    private static readonly int[] NewSizes = { 256, 512, 768 };

    private ContentDb _content = null!;
    private RegionMap _map = null!;
    private Simulation _sim = null!;
    private CameraRig _rig = null!;
    private TerrainMaterials _terrain = null!;
    private ChunkRenderer _chunks = null!;
    private FogOfWar _fog = null!;
    private WorldLighting _lighting = null!;
    private Ambience _ambience = null!;
    private MeshInstance3D _ring = null!;
    private ImmediateMesh _ringMesh = null!;
    private Node3D _markers = null!;

    // The tool picked: a MapTool, or a player's start (_startFor >= 0).
    private MapTool _tool = MapTool.Raise;
    private int _startFor = -1;
    private readonly List<Button> _toolButtons = new();
    private readonly List<Button> _startButtons = new();
    private OptionButton _biome = null!;
    private SpinBox _brush = null!;
    private SpinBox _strength = null!;
    private LineEdit _name = null!;
    private LineEdit _seed = null!;
    private OptionButton _size = null!;
    private OptionButton _open = null!;
    private Label _status = null!;
    private Label _problems = null!;
    private Label _hover = null!;

    // The stroke being made: the left button held, the level Level keeps to, and the time since the last dab.
    private bool _stroking;
    private int _levelTo;
    private double _sinceDab;
    private (int X, int Z) _lastDab = (-1, -1);
    private List<MapPatch>? _stroke;
    private readonly LinkedList<List<MapPatch>> _undo = new();
    private long _undoBytes;
    private bool _startsChanged = true;

    /// <summary>The map being edited.</summary>
    public RegionMap Map => _map;

    /// <summary>The name the map is saved under, as typed (cleaned on saving).</summary>
    public string MapName => _name.Text;

    public void Init(ContentDb content, RegionMap map, string name)
    {
        _content = content;
        BuildPanel(name);
        Show(map);
    }

    /// <summary>Puts a map in the editor, in place of the one there: a new world to draw, an empty undo history.</summary>
    private void Show(RegionMap map)
    {
        foreach (var child in GetChildren())
            if (child is not CanvasLayer) { RemoveChild(child); child.QueueFree(); }
        _map = map;
        _sim = new Simulation(map, _content);
        _undo.Clear();
        _undoBytes = 0;
        _terrain = new TerrainMaterials();
        _chunks = new ChunkRenderer();
        AddChild(_chunks);
        _rig = new CameraRig();
        AddChild(_rig);
        int cx = map.World.SizeX / 2, cz = map.World.SizeZ / 2;
        if (map.Starts.Count > 0) (cx, cz) = (map.Starts[0].X, map.Starts[0].Z);
        _rig.Position = new Vector3(cx, Mathf.Max(0, MapEditor.GroundHeight(map.World, cx, cz)), cz) * Bs;
        _rig.MaxDistance = 480f;
        _rig.SetView(45f, 55f, 90f);
        _fog = new FogOfWar(_sim, 0);
        _chunks.Init(_fog.World, _terrain, () => _rig.Camera.GlobalPosition);
        _chunks.LoadAll();
        _terrain.SetFog(_fog.Texture, new Vector2(map.World.SizeX, map.World.SizeZ) * Bs);
        _lighting = new WorldLighting(new DayCycle(_sim));
        AddChild(_lighting);
        _lighting.Init(_sim, _fog, _rig);
        _ambience = new Ambience();
        AddChild(_ambience);
        _ambience.Init(_sim, _fog, _rig, _lighting, _terrain);

        _ringMesh = new ImmediateMesh();
        _ring = new MeshInstance3D
        {
            Mesh = _ringMesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                NoDepthTest = true,
                AlbedoColor = new Color(1f, 0.95f, 0.6f),
                VertexColorUseAsAlbedo = false,
            },
        };
        AddChild(_ring);
        _markers = new Node3D { Name = "StartMarkers" };
        AddChild(_markers);
        _startsChanged = true;
        RefreshStatus();
    }

    // --- The panel ----------------------------------------------------------------------------------

    private void BuildPanel(string name)
    {
        var layer = new CanvasLayer { Layer = 5 };
        AddChild(layer);
        var panel = new PanelContainer { Theme = UiStyle.Theme, Position = new Vector2(12, 12) };
        panel.AddThemeStyleboxOverride("panel", UiStyle.Panel(0.93f, 12));
        layer.AddChild(panel);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 6);
        panel.AddChild(column);

        var title = Hud.MakeLabel("Map editor", 22);
        title.ThemeTypeVariation = UiStyle.Heading;
        column.AddChild(title);

        var tools = new GridContainer { Columns = 3 };
        tools.AddThemeConstantOverride("h_separation", 4);
        tools.AddThemeConstantOverride("v_separation", 4);
        column.AddChild(tools);
        foreach (var (tool, id, label, tip) in Tools)
        {
            var b = Hud.MakeToolButton(label);
            b.Name = "editor_tool_" + id;
            b.TooltipText = tip;
            b.CustomMinimumSize = new Vector2(96, 0);
            b.Pressed += () => Pick(tool, -1);
            tools.AddChild(b);
            _toolButtons.Add(b);
        }

        var biomeRow = Row(column, "Biome");
        _biome = new OptionButton { Name = "editor_biome", FocusMode = Control.FocusModeEnum.None };
        foreach (var (_, biomeName) in Biomes) _biome.AddItem(biomeName);
        _biome.TooltipText = "The biome Paint paints. It sets the ground's top block and which trees Plant grows.";
        _biome.ItemSelected += _ => Pick(MapTool.Paint, -1);
        biomeRow.AddChild(_biome);

        var brushRow = Row(column, "Brush");
        _brush = Spin("editor_brush", 0, MapEditor.MaxBrush, 6, "The brush's radius in columns (0 is one column)");
        brushRow.AddChild(_brush);
        brushRow.AddChild(Hud.MakeLabel("Strength", 14));
        _strength = Spin("editor_strength", 1, 20, 2, "How many blocks a dab raises or lowers the middle; for Plant, trees in a hundred columns");
        brushRow.AddChild(_strength);

        column.AddChild(Hud.MakeLabel("Starts (right click takes one away)", 14));
        var starts = new GridContainer { Columns = 4 };
        starts.AddThemeConstantOverride("h_separation", 4);
        starts.AddThemeConstantOverride("v_separation", 4);
        column.AddChild(starts);
        for (int p = 0; p < RegionGenerator.MaxStarts; p++)
        {
            int player = p;
            var b = Hud.MakeToolButton($"Player {p + 1}");
            b.Name = $"editor_start_{p + 1}";
            b.CustomMinimumSize = new Vector2(72, 0);
            b.AddThemeColorOverride("font_color", UnitRenderer.TeamColors[p].Lightened(0.4f));
            b.TooltipText = $"Click the ground to put player {p + 1}'s start there: a flat grass clearing for the town hall";
            b.Pressed += () => Pick(MapTool.Raise, player);
            starts.AddChild(b);
            _startButtons.Add(b);
        }

        var nameRow = Row(column, "Name");
        _name = new LineEdit { Name = "editor_name", Text = name, MaxLength = 64, CustomMinimumSize = new Vector2(170, 0),
            TooltipText = "The map's name: letters, digits, - and _ (spaces become _)" };
        nameRow.AddChild(_name);
        var save = Button("editor_save", "Save", Hud.AccentColour, "Save the map in the maps folder under this name");
        save.Pressed += SaveMap;
        nameRow.AddChild(save);
        var undo = Button("editor_undo", "Undo", Hud.PlainColour, "Take the last stroke back (Ctrl+Z)");
        undo.Pressed += Undo;
        nameRow.AddChild(undo);

        var openRow = Row(column, "Open");
        _open = new OptionButton { Name = "editor_open", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(170, 0) };
        openRow.AddChild(_open);
        var openButton = Button("editor_open_button", "Open", Hud.PlainColour, "Open the saved map picked (what is not saved here is lost)");
        openButton.Pressed += OpenMap;
        openRow.AddChild(openButton);
        FillOpen();

        var newRow = Row(column, "New");
        _size = new OptionButton { Name = "editor_size", FocusMode = Control.FocusModeEnum.None };
        foreach (int s in NewSizes) _size.AddItem($"{s} across");
        _size.Select(1);
        newRow.AddChild(_size);
        var flat = Button("editor_new_flat", "Flat", Hud.PlainColour, "A new map of flat grassland, to shape from nothing");
        flat.Pressed += () => NewMap(flat: true);
        newRow.AddChild(flat);
        var seedRow = Row(column, "Seed");
        _seed = new LineEdit { Name = "editor_seed", Text = "1234", MaxLength = 18, CustomMinimumSize = new Vector2(110, 0) };
        seedRow.AddChild(_seed);
        var generated = Button("editor_new_seed", "Generate", Hud.PlainColour, "A new map generated from this seed, as a match's would be, to change");
        generated.Pressed += () => NewMap(flat: false);
        seedRow.AddChild(generated);

        _hover = Hud.MakeLabel("", 13);
        _hover.ThemeTypeVariation = UiStyle.Dim;
        column.AddChild(_hover);
        _status = Hud.MakeLabel("", 14);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.CustomMinimumSize = new Vector2(320, 0);
        column.AddChild(_status);
        _problems = Hud.MakeLabel("", 13);
        _problems.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _problems.CustomMinimumSize = new Vector2(320, 0);
        _problems.AddThemeColorOverride("font_color", new Color(1f, 0.75f, 0.5f));
        column.AddChild(_problems);

        var back = Button("editor_back", "Back to the start screen", Hud.PlainColour, "Leave the editor (what is not saved is lost)");
        back.Pressed += () => BackPressed?.Invoke();
        column.AddChild(back);

        Pick(MapTool.Raise, -1);
    }

    private static HBoxContainer Row(VBoxContainer column, string label)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        var l = Hud.MakeLabel(label, 14);
        l.CustomMinimumSize = new Vector2(52, 0);
        l.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(l);
        column.AddChild(row);
        return row;
    }

    private static SpinBox Spin(string name, int min, int max, int value, string tip)
    {
        var s = new SpinBox { Name = name, MinValue = min, MaxValue = max, Value = value, Step = 1, TooltipText = tip };
        s.GetLineEdit().FocusMode = Control.FocusModeEnum.Click;
        return s;
    }

    private static Button Button(string name, string text, Color colour, string tip)
    {
        var b = Hud.MakeButton(text);
        b.Name = name;
        b.ToggleMode = false;
        b.TooltipText = tip;
        b.AddThemeFontSizeOverride("font_size", 14);
        Hud.Frame(b, colour);
        return b;
    }

    private void Pick(MapTool tool, int startFor)
    {
        _tool = tool;
        _startFor = startFor;
        for (int k = 0; k < Tools.Length; k++) _toolButtons[k].SetPressedNoSignal(startFor < 0 && Tools[k].Tool == tool);
        for (int p = 0; p < _startButtons.Count; p++) _startButtons[p].SetPressedNoSignal(p == startFor);
    }

    private void FillOpen()
    {
        _open.Clear();
        foreach (var (mapName, starts) in Maps.List()) _open.AddItem($"{mapName} ({starts} starts)");
        _open.Disabled = _open.ItemCount == 0;
    }

    private Biome PaintBiome => Biomes[Math.Max(0, _biome.Selected)].Biome;

    // --- Editing ------------------------------------------------------------------------------------

    public override void _UnhandledInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventKey { Pressed: true, Keycode: Key.Z, CtrlPressed: true }:
                Undo();
                GetViewport().SetInputAsHandled();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } mb:
                if (mb.Pressed) BeginStroke(mb.Position);
                else EndStroke();
                GetViewport().SetInputAsHandled();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } mb when _startFor >= 0:
                // Right click with a start picked takes that player's start away.
                var patch = MapEditor.Capture(_map, 0, 0, 0);
                if (MapEditor.RemoveStart(_map, _startFor)) { Remember(new List<MapPatch> { patch }); _startsChanged = true; RefreshStatus(); }
                GetViewport().SetInputAsHandled();
                break;
        }
    }

    /// <summary>The column under a point of the screen, or null.</summary>
    private (int X, int Z)? ColumnAt(Vector2 screen)
    {
        if (!VoxelRay.FromScreen(_rig.Camera, screen, _map.World, int.MaxValue, out var hit, out _)) return null;
        return (hit.X, hit.Z);
    }

    private void BeginStroke(Vector2 screen)
    {
        if (ColumnAt(screen) is not { } c) return;
        if (_startFor >= 0)
        {
            var patch = MapEditor.Capture(_map, c.X, c.Z, MapEditor.StartClearing + 1);
            if (MapEditor.PlaceStart(_map, _startFor, c.X, c.Z))
            {
                Remember(new List<MapPatch> { patch });
                _startsChanged = true;
                _status.Text = $"Player {_startFor + 1} starts at {c.X}, {c.Z}.";
            }
            else _status.Text = "A start needs dry ground over the sea level, with room for its clearing inside the map.";
            RefreshStatus(keepStatus: true);
            return;
        }
        _stroking = true;
        _stroke = new List<MapPatch>();
        _levelTo = MapEditor.GroundHeight(_map.World, c.X, c.Z);
        _lastDab = (-1, -1);
        Dab(c);
    }

    private void Dab((int X, int Z) c)
    {
        int radius = (int)_brush.Value, amount = _tool == MapTool.Level ? _levelTo : (int)_strength.Value;
        var patch = MapEditor.Capture(_map, c.X, c.Z, radius);
        int changed = MapEditor.Apply(_map, _tool, c.X, c.Z, radius, amount, PaintBiome);
        if (changed > 0) _stroke?.Add(patch);
        _sinceDab = 0;
        _lastDab = c;
    }

    private void EndStroke()
    {
        if (!_stroking) return;
        _stroking = false;
        if (_stroke is { Count: > 0 } stroke) Remember(stroke);
        _stroke = null;
        RefreshStatus();
    }

    private void Remember(List<MapPatch> stroke)
    {
        _undo.AddLast(stroke);
        foreach (var p in stroke) _undoBytes += p.Bytes;
        while (_undoBytes > UndoBudget && _undo.Count > 1)
        {
            foreach (var p in _undo.First!.Value) _undoBytes -= p.Bytes;
            _undo.RemoveFirst();
        }
    }

    private void Undo()
    {
        if (_stroking || _undo.Last is not { } last) return;
        var stroke = last.Value;
        _undo.RemoveLast();
        for (int i = stroke.Count - 1; i >= 0; i--)
        {
            MapEditor.Restore(_map, stroke[i]);
            _undoBytes -= stroke[i].Bytes;
        }
        _startsChanged = true;
        _status.Text = "Undone.";
        RefreshStatus(keepStatus: true);
    }

    public override void _Process(double delta)
    {
        if (_map == null) return;
        var mouse = GetViewport().GetMousePosition();
        var c = ColumnAt(mouse);
        if (_stroking && c is { } at)
        {
            _sinceDab += delta;
            // A new dab where the mouse has moved to, or again where it is held for the tools that build up.
            bool moved = at != _lastDab, again = _tool is MapTool.Raise or MapTool.Lower or MapTool.Smooth;
            if (moved && _sinceDab >= DabEvery / 2 || again && _sinceDab >= DabEvery) Dab(at);
        }
        if (c is { } h)
            _hover.Text = $"Column {h.X}, {h.Z} · ground {MapEditor.GroundHeight(_map.World, h.X, h.Z)} (sea {MapEditor.WaterLevel(_map)}) · {_map.BiomeAt(h.X, h.Z)}";
        DrawRing(c);
        if (_startsChanged) DrawStarts();
        _fog.Update();
        _lighting.UpdateFrame(0f);
        _ambience.UpdateFrame((float)delta);
    }

    /// <summary>The brush's rim on the ground round the column under the mouse (a start's clearing while placing one).</summary>
    private void DrawRing((int X, int Z)? at)
    {
        _ringMesh.ClearSurfaces();
        if (at is not { } c) return;
        int r = _startFor >= 0 ? MapEditor.StartClearing : (int)_brush.Value;
        var w = _map.World;
        _ringMesh.SurfaceBegin(Mesh.PrimitiveType.LineStrip);
        int steps = Math.Max(12, r * 6);
        for (int i = 0; i <= steps; i++)
        {
            float a = Mathf.Tau * i / steps, rr = r + 0.5f;
            float x = c.X + 0.5f + rr * Mathf.Cos(a), z = c.Z + 0.5f + rr * Mathf.Sin(a);
            int gx = Math.Clamp((int)x, 0, w.SizeX - 1), gz = Math.Clamp((int)z, 0, w.SizeZ - 1);
            float y = Math.Max(MapEditor.GroundHeight(w, gx, gz), MapEditor.WaterLevel(_map)) + 1.1f;
            _ringMesh.SurfaceAddVertex(new Vector3(x, y, z) * Bs);
        }
        _ringMesh.SurfaceEnd();
    }

    /// <summary>A tall post in each start's colour, with its player's number over it.</summary>
    private void DrawStarts()
    {
        _startsChanged = false;
        foreach (var child in _markers.GetChildren()) child.QueueFree();
        foreach (var s in _map.Starts)
        {
            var colour = UnitRenderer.TeamColors[s.Player & 7];
            var post = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 6f },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = colour, EmissionEnabled = true, Emission = colour * 0.4f },
                Position = new Vector3(s.X + 0.5f, s.Y + 1, s.Z + 0.5f) * Bs + new Vector3(0, 3f, 0),
            };
            _markers.AddChild(post);
            var label = new Label3D
            {
                Text = $"Start {s.Player + 1}",
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                FontSize = 96,
                PixelSize = 0.02f,
                Modulate = colour.Lightened(0.4f),
                OutlineSize = 12,
                NoDepthTest = true,
                Position = post.Position + new Vector3(0, 4f, 0),
            };
            _markers.AddChild(label);
        }
    }

    private void RefreshStatus(bool keepStatus = false)
    {
        var problems = MapEditor.Problems(_map);
        _problems.Text = problems.Count == 0 ? "" : "Not playable yet: " + string.Join(" ", problems);
        if (!keepStatus)
            _status.Text = $"{_map.World.SizeX} by {_map.World.SizeZ} blocks, {_map.Starts.Count} starts" +
                           (problems.Count == 0 ? ": ready to play." : ".");
    }

    // --- Files --------------------------------------------------------------------------------------

    private void SaveMap()
    {
        string name = Maps.Clean(_name.Text);
        if (name.Length == 0) { _status.Text = "Give the map a name first."; return; }
        _name.Text = name;
        string? problem = Maps.Save(_map, name);
        _status.Text = problem == null ? $"Saved as {name}." : $"Could not save: {problem}";
        RefreshStatus(keepStatus: true);
        FillOpen();
    }

    private void OpenMap()
    {
        var maps = Maps.List();
        int k = _open.Selected;
        if (k < 0 || k >= maps.Count) return;
        var map = Maps.Load(maps[k].Name, out var problem);
        if (map == null) { _status.Text = $"Could not open {maps[k].Name}: {problem}"; return; }
        _name.Text = maps[k].Name;
        Show(map);
        _status.Text = $"Opened {maps[k].Name}.";
    }

    private void NewMap(bool flat)
    {
        int size = NewSizes[Math.Max(0, _size.Selected)];
        int height = RegionGenerator.DefaultHeight;
        ulong seed = ulong.TryParse(_seed.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var s) ? s : 1;
        var map = flat ? MapEditor.Flat(seed, size, height, size) : RegionGenerator.Generate(seed, size, height, size);
        _name.Text = flat ? "new_map" : $"seed_{seed}";
        Show(map);
    }

    /// <summary>For scripted tests: one dab of a tool at a column, as a click there would do (Level levels to <paramref name="amount"/>).</summary>
    public void DabAt(MapTool tool, int x, int z, int radius, int amount)
    {
        var patch = MapEditor.Capture(_map, x, z, radius);
        if (MapEditor.Apply(_map, tool, x, z, radius, amount, PaintBiome) > 0) Remember(new List<MapPatch> { patch });
        RefreshStatus();
    }

    /// <summary>A line describing the editor, for scripted tests.</summary>
    public string Describe() =>
        $"EDITOR map={_name.Text} size={_map.World.SizeX}x{_map.World.SizeZ} starts={_map.Starts.Count} problems={MapEditor.Problems(_map).Count} undo={_undo.Count}";
}
