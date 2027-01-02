using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// Draws a ring under every selected unit (green for yours, red for others), a paler ring under units
/// inside a selection box being dragged, a short-lived marker where an order was given, a frame around
/// the selected building or city-state town, the road being laid, the wall being drawn (green where a column goes up, red where not), the areas being dug (marked out, or being dug by your units), and
/// a ring where each selected unit would stand in a formation line being dragged out.
/// </summary>
public partial class SelectionRenderer : Node3D
{
    private const int FloatsPerInstance = 16; // 12 transform + 4 colour

    public static readonly Color Own = new(0.35f, 1f, 0.4f);
    public static readonly Color Other = new(1f, 0.3f, 0.25f);
    public static readonly Color Preview = new(0.8f, 1f, 0.8f);
    /// <summary>Marker for work orders: gathering, building, farming.</summary>
    public static readonly Color Work = new(1f, 0.85f, 0.3f);
    private static readonly Color RoadOk = new(0.95f, 0.85f, 0.55f);
    /// <summary>The places in a formation line being dragged out.</summary>
    private static readonly Color FormationSpot = new(1f, 1f, 1f);
    private static readonly Color DigMarked = new(0.75f, 0.55f, 0.3f);
    /// <summary>The edge of an area scouts patrol (issue #345), and of the one the patrol-area tool marks out.</summary>
    public static readonly Color PatrolRoute = new(0.35f, 0.85f, 0.95f);

    /// <summary>The colour a governor's zone of that kind is painted on the ground in (white: rubbing out).</summary>
    public static Color ZoneColor(ZoneKind kind) => kind switch
    {
        ZoneKind.Homes => new Color(0.98f, 0.72f, 0.38f),
        ZoneKind.Farms => new Color(0.55f, 0.92f, 0.28f),
        ZoneKind.Industry => new Color(0.62f, 0.58f, 0.82f),
        ZoneKind.Military => new Color(0.95f, 0.28f, 0.25f),
        ZoneKind.Wall => new Color(0.82f, 0.82f, 0.78f),
        ZoneKind.KeepClear => new Color(0.3f, 0.65f, 1f),
        _ => new Color(1f, 1f, 1f),
    };

    /// <summary>How far (metres) a selection ring, a formation spot and the order marker reach from their middles.</summary>
    private const float RingRadius = 0.4f, SpotRadius = 0.34f, MarkerRadius = 0.7f;
    /// <summary>How many times wider a boat's selection ring is than a unit's: round its scaled-up hull's middle.</summary>
    private const float BoatRing = 7f;

    private const string ShaderCode = @"
shader_type spatial;
render_mode unshaded, cull_disabled;
uniform float slice_y = 100000.0;
varying float v_world_y;
void vertex() {
    v_world_y = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
}
void fragment() {
    if (v_world_y > slice_y) discard;
    ALBEDO = COLOR.rgb;
}
";

    private Simulation _sim = null!;
    private MultiMesh _rings = null!;
    private float[] _buffer = Array.Empty<float>();
    private ShaderMaterial _material = null!;
    private MeshInstance3D _marker = null!;
    private StandardMaterial3D _markerMaterial = null!;
    private double _markerAge = double.MaxValue;
    private const double MarkerSeconds = 0.7;
    private MeshInstance3D _frame = null!;
    private Node3D _goalFlag = null!, _roadFlag = null!, _rescueFlag = null!;
    private Node3D _rally = null!;
    private StandardMaterial3D _frameMaterial = null!;
    private int _frameBuilding;
    private MultiMesh _road = null!;
    private float[] _roadBuffer = Array.Empty<float>();
    private MultiMesh _dig = null!;
    private float[] _digBuffer = Array.Empty<float>();
    private MultiMesh _zones = null!;
    private float[] _zoneBuffer = Array.Empty<float>();
    private readonly List<(int X, int Y, int Z, float Size, Color C)> _zoneSquares = new();
    private long _zoneKey = long.MinValue;
    private int _zoneFrames;
    private MultiMesh _spots = null!;
    private float[] _spotBuffer = Array.Empty<float>();
    private MultiMesh _shields = null!;
    private float[] _shieldBuffer = Array.Empty<float>();

    /// <summary>Colour of the shield plate drawn in front of a unit in a shield wall: a steel grey, tinted to its side.</summary>
    private static readonly Color ShieldSteel = new(0.36f, 0.37f, 0.40f);
    private readonly List<(int X, int Y, int Z, Color C)> _digSquares = new();

    public ShaderMaterial Material => _material;

    public void Init(Simulation sim)
    {
        _sim = sim;
        _material = new ShaderMaterial { Shader = new Shader { Code = ShaderCode } };
        _rings = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = Ring(0.3f, RingRadius, 32),
        };
        var worldBox = new Aabb(new Vector3(-8, -8, -8),
            new Vector3(sim.World.SizeX + 16, sim.World.SizeY + 16, sim.World.SizeZ + 16) * ChunkMesher.BlockSize);
        AddChild(new MultiMeshInstance3D { Multimesh = _rings, MaterialOverride = _material, CustomAabb = worldBox });

        _markerMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            NoDepthTest = true,
        };
        _marker = new MeshInstance3D { Mesh = Ring(0.55f, MarkerRadius, 40), MaterialOverride = _markerMaterial, Visible = false };
        AddChild(_marker);

        _frameMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        _frame = new MeshInstance3D { MaterialOverride = _frameMaterial, Visible = false };
        AddChild(_frame);
        _rally = RallyFlag();
        AddChild(_rally);
        _goalFlag = RallyFlag(GoalCloth);
        AddChild(_goalFlag);
        _roadFlag = RallyFlag(GoalCloth);
        AddChild(_roadFlag);
        _rescueFlag = RallyFlag(RescueCloth);
        AddChild(_rescueFlag);
        _road = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = Square(0.42f),
        };
        AddChild(new MultiMeshInstance3D { Multimesh = _road, MaterialOverride = _material, CustomAabb = worldBox });
        _dig = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = Square(0.3f),
        };
        AddChild(new MultiMeshInstance3D { Multimesh = _dig, MaterialOverride = _material, CustomAabb = worldBox });
        _zones = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = Square(ChunkMesher.BlockSize / 2),
        };
        AddChild(new MultiMeshInstance3D { Multimesh = _zones, MaterialOverride = _material, CustomAabb = worldBox });
        _spots = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = Ring(0.22f, SpotRadius, 24),
        };
        AddChild(new MultiMeshInstance3D { Multimesh = _spots, MaterialOverride = _material, CustomAabb = worldBox });
        _shields = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            // A tall shield held in front: 0.8 blocks wide, 1 high, a little thick (metres).
            Mesh = new BoxMesh { Size = new Vector3(0.8f, 1f, 0.12f) * ChunkMesher.BlockSize },
        };
        AddChild(new MultiMeshInstance3D { Multimesh = _shields, MaterialOverride = _material, CustomAabb = worldBox });
        InitWaypoints(worldBox);
    }

    /// <summary>Updates the building being placed, the selected building's frame and the road preview.</summary>
    public void UpdateTools(PlayerControl control)
    {
        float bs = ChunkMesher.BlockSize;
        // The building being placed is drawn as a see-through model by GhostRenderer.
        var b = _sim.Buildings.Get(control.SelectedBuilding);
        var town = _sim.Cities.Get(control.SelectedCity);
        if (b != null)
        {
            if (_frameBuilding != b.Id) _frame.Mesh = Frame(b.Def.SizeX, b.Def.SizeZ);
            _frameBuilding = b.Id;
            _frame.Position = new Vector3(b.X, b.Y, b.Z) * bs + new Vector3(0, 0.03f, 0);
            _frameMaterial.AlbedoColor = b.Owner == PlayerControl.LocalPlayer ? Own : Other;
            _frame.Visible = true;
        }
        else if (town != null)
        {
            // Towns use negative keys, so a town's frame is never mistaken for a building's.
            int r = CityStateSystem.TownRadius;
            if (_frameBuilding != -town.Id) _frame.Mesh = Frame(2 * r + 1, 2 * r + 1);
            _frameBuilding = -town.Id;
            _frame.Position = new Vector3(town.X - r, town.Y, town.Z - r) * bs + new Vector3(0, 0.03f, 0);
            _frameMaterial.AlbedoColor = town.Holder == PlayerControl.LocalPlayer ? Own : Work;
            _frame.Visible = true;
        }
        else
        {
            _frame.Visible = false;
            _frameBuilding = 0;
        }
        // The selected building's rally point: a flag where its trained units walk to.
        _rally.Visible = b is { HasRally: true } && b.Owner == PlayerControl.LocalPlayer;
        if (_rally.Visible)
        {
            var foot = new Vector3(b!.RallyX + 0.5f, b.RallyY, b.RallyZ + 0.5f) * bs;
            _rally.Position = foot + new Vector3(0, ChunkRenderer.GroundDropAt(foot), 0);
        }

        // The selected army's goal: a red-pennant flag at its spot, and a second at the road's other end.
        var army = control.SelectedArmy();
        bool goal = army is { Goal: not ArmyGoal.None };
        PlaceFlag(_goalFlag, goal, goal ? army!.X : 0, goal ? army!.Z : 0);
        bool guard = army is { Goal: ArmyGoal.GuardRoad };
        PlaceFlag(_roadFlag, guard, guard ? army!.X2 : 0, guard ? army!.Z2 : 0);
        // Coming to a rescue (ArmySystem.Rescue.cs): a gold pennant where it comes round the enemy's flank or rear.
        // Or its reserve going round the enemy (ArmySystem.Reserve.cs): the same flag where the reserve makes for.
        bool rescue = army is { RescueFor: not 0, Rescue: RescueStep.Flanking or RescueStep.Waiting };
        bool reserve = !rescue && army is { Reserve: ReserveStep.Flanking };
        PlaceFlag(_rescueFlag, rescue || reserve, rescue ? army!.FlankX : reserve ? army!.ReserveX : 0, rescue ? army!.FlankZ : reserve ? army!.ReserveZ : 0);

        var road = control.RoadPreview;
        int needed = Math.Max(16, road.Count);
        if (_road.InstanceCount < needed)
        {
            int cap = 1 << (int)Math.Ceiling(Math.Log2(needed));
            _road.InstanceCount = cap;
            _roadBuffer = new float[cap * FloatsPerInstance];
        }
        int stone = road.Count > 0 ? _sim.Economy.Stock(PlayerControl.LocalPlayer, Good.Stone) : 0;
        for (int k = 0; k < road.Count; k++)
        {
            var (x, y, z) = road[k];
            var color = k < stone / EconomySystem.StonePerRoad ? RoadOk : Other;
            int o = k * FloatsPerInstance;
            var r = _roadBuffer;
            r[o + 0] = 1; r[o + 1] = 0; r[o + 2] = 0; r[o + 3] = (x + 0.5f) * bs;
            r[o + 4] = 0; r[o + 5] = 1; r[o + 6] = 0; r[o + 7] = (y + ChunkRenderer.GroundDrop(x + 0.5f, y, z + 0.5f)) * bs + 0.03f;
            r[o + 8] = 0; r[o + 9] = 0; r[o + 10] = 1; r[o + 11] = (z + 0.5f) * bs;
            r[o + 12] = color.R; r[o + 13] = color.G; r[o + 14] = color.B; r[o + 15] = 1;
        }
        RenderingServer.MultimeshSetBuffer(_road.GetRid(), _roadBuffer);
        _road.VisibleInstanceCount = road.Count;
        UpdateDig(control);
        UpdateZones(control);
        UpdateSpots(control);
        UpdateShields(control);
    }

    /// <summary>
    /// A shield plate in front of every unit in a shield wall that you can see, turned the way the wall faces, so a
    /// line in the wall reads as one (see Rts.Sim.Units.CombatSystem).
    /// </summary>
    private void UpdateShields(PlayerControl control)
    {
        float bs = ChunkMesher.BlockSize;
        var u = _sim.Units;
        int n = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (!u.ShieldWall[i] || !control.Fog.Shows(i)) continue;
            if (_shields.InstanceCount <= n)
            {
                int cap = Math.Max(16, 1 << (int)Math.Ceiling(Math.Log2(n + 1)));
                var old = _shieldBuffer;
                _shields.InstanceCount = cap;
                _shieldBuffer = new float[cap * FloatsPerInstance];
                Array.Copy(old, _shieldBuffer, Math.Min(old.Length, _shieldBuffer.Length));
            }
            float fx = u.WallX[i].ToFloat(), fz = u.WallZ[i].ToFloat();
            float x = u.X[i].ToFloat() + fx * 0.42f, z = u.Z[i].ToFloat() + fz * 0.42f;
            float y = u.Y[i] + ChunkRenderer.GroundDrop(x, u.Y[i], z) + 0.62f;
            var team = UnitRenderer.TeamColors[u.Owner[i] & 7];
            var c = ShieldSteel.Lerp(team, 0.45f);
            int o = n * FloatsPerInstance;
            var r = _shieldBuffer;
            // Local x along the wall's line, local z the way it faces.
            r[o + 0] = fz; r[o + 1] = 0; r[o + 2] = fx; r[o + 3] = x * bs;
            r[o + 4] = 0; r[o + 5] = 1; r[o + 6] = 0; r[o + 7] = y * bs;
            r[o + 8] = -fx; r[o + 9] = 0; r[o + 10] = fz; r[o + 11] = z * bs;
            r[o + 12] = c.R; r[o + 13] = c.G; r[o + 14] = c.B; r[o + 15] = 1;
            n++;
        }
        if (n > 0) RenderingServer.MultimeshSetBuffer(_shields.GetRid(), _shieldBuffer);
        _shields.VisibleInstanceCount = n;
    }

    /// <summary>A ring on each place in the formation line being dragged out.</summary>
    private void UpdateSpots(PlayerControl control)
    {
        float bs = ChunkMesher.BlockSize;
        var line = control.FormationPreview;
        int needed = Math.Max(16, line.Count);
        if (_spots.InstanceCount < needed)
        {
            int cap = 1 << (int)Math.Ceiling(Math.Log2(needed));
            _spots.InstanceCount = cap;
            _spotBuffer = new float[cap * FloatsPerInstance];
        }
        for (int k = 0; k < line.Count; k++)
        {
            var p = line[k];
            int o = k * FloatsPerInstance;
            var r = _spotBuffer;
            r[o + 0] = 1; r[o + 1] = 0; r[o + 2] = 0; r[o + 3] = p.X * bs;
            r[o + 4] = 0; r[o + 5] = 1; r[o + 6] = 0; r[o + 7] = (p.Y + ChunkRenderer.GroundDrop(p.X, Mathf.RoundToInt(p.Y), p.Z, SpotRadius / bs)) * bs + 0.04f;
            r[o + 8] = 0; r[o + 9] = 0; r[o + 10] = 1; r[o + 11] = p.Z * bs;
            r[o + 12] = FormationSpot.R; r[o + 13] = FormationSpot.G; r[o + 14] = FormationSpot.B; r[o + 15] = 1;
        }
        RenderingServer.MultimeshSetBuffer(_spots.GetRid(), _spotBuffer);
        _spots.VisibleInstanceCount = line.Count;
    }

    private readonly List<(int, int, int, int)> _areas = new();
    private readonly List<(int X, int Y, int Z)> _areaEdge = new();

    /// <summary>
    /// A small square on each column of the area the dig tool is marking out, and on each column of your dig
    /// areas that still has something to dig; and round the edge of the area the patrol-area tool is marking
    /// out, and of each area the selected scouts patrol (issue #345).
    /// </summary>

    private void UpdateDig(PlayerControl control)
    {
        float bs = ChunkMesher.BlockSize;
        _digSquares.Clear();
        foreach (var (x, y, z) in control.DigPreview) _digSquares.Add((x, y, z, Work));
        foreach (var (x, y, z, ok) in control.WallPreview) _digSquares.Add((x, y, z, ok ? Own : Other));
        var w = control.Fog.World;
        foreach (var (x, y, z) in control.AreaPreview) _digSquares.Add((x, y, z, PatrolRoute));
        // The areas the selected scouts of yours patrol, each once.
        _areas.Clear();
        var u = _sim.Units;
        foreach (int id in control.Selected)
        {
            int i = u.IndexOf(id);
            if (i < 0 || u.Owner[i] != PlayerControl.LocalPlayer || u.Combat[i] != CombatOrder.PatrolArea) continue;
            var area = (u.PatrolX[i], u.PatrolZ[i], u.AreaX[i], u.AreaZ[i]);
            if (_areas.Contains(area)) continue;
            _areas.Add(area);
            _areaEdge.Clear();
            PlayerControl.AreaEdge(w, area.Item1, area.Item2, area.Item3, area.Item4, _areaEdge);
            foreach (var (x, y, z) in _areaEdge) _digSquares.Add((x, y, z, PatrolRoute));
        }
        foreach (var a in _sim.Economy.DigAreas)
        {
            if (a.Owner != PlayerControl.LocalPlayer) continue;
            for (int z = a.Z1; z <= a.Z2; z++)
            for (int x = a.X1; x <= a.X2; x++)
            {
                int y = Rts.Sim.Units.Walk.GroundLevel(w, x, z);
                if (y > a.LowestDug(x, z)) _digSquares.Add((x, y, z, DigMarked));
            }
        }
        int needed = Math.Max(16, _digSquares.Count);
        if (_dig.InstanceCount < needed)
        {
            int cap = 1 << (int)Math.Ceiling(Math.Log2(needed));
            _dig.InstanceCount = cap;
            _digBuffer = new float[cap * FloatsPerInstance];
        }
        for (int k = 0; k < _digSquares.Count; k++)
        {
            var (x, y, z, color) = _digSquares[k];
            int o = k * FloatsPerInstance;
            var r = _digBuffer;
            r[o + 0] = 1; r[o + 1] = 0; r[o + 2] = 0; r[o + 3] = (x + 0.5f) * bs;
            r[o + 4] = 0; r[o + 5] = 1; r[o + 6] = 0; r[o + 7] = (y + ChunkRenderer.GroundDrop(x + 0.5f, y, z + 0.5f)) * bs + 0.03f;
            r[o + 8] = 0; r[o + 9] = 0; r[o + 10] = 1; r[o + 11] = (z + 0.5f) * bs;
            r[o + 12] = color.R; r[o + 13] = color.G; r[o + 14] = color.B; r[o + 15] = 1;
        }
        RenderingServer.MultimeshSetBuffer(_dig.GetRid(), _digBuffer);
        _dig.VisibleInstanceCount = _digSquares.Count;
    }

    /// <summary>
    /// Your painted governor zones (see <see cref="ZoneCommand"/>), while <see cref="PlayerControl.ShowZones"/>: a
    /// full square on each column at a zone's edge and a small one on every other column inside, in the zone's
    /// colour, so the ground still shows through; and the zone being dragged out, filled.
    /// </summary>
    private void UpdateZones(PlayerControl control)
    {
        var zones = _sim.Economy.Zones;
        var preview = control.ZonePreview;
        bool show = control.ShowZones;
        // Rebuilt when the zones or the drag change, and now and then for the ground under them.
        long key = show ? zones.Count * 1000003L + preview.Count : -1;
        if (show && zones.Count > 0) key = key * 31 + zones[^1].GetHashCode();
        if (show && preview.Count > 0) key = key * 31 + preview[0].GetHashCode() * 17 + preview[^1].GetHashCode();
        key = key * 7 + (int)control.PaintZone;
        if (key == _zoneKey && ++_zoneFrames < 30) return;
        _zoneKey = key;
        _zoneFrames = 0;
        _zoneSquares.Clear();
        if (show)
        {
            var w = control.Fog.World;
            var econ = _sim.Economy;
            int p = PlayerControl.LocalPlayer;
            var seen = new HashSet<(int, int)>();
            for (int k = zones.Count - 1; k >= 0; k--)
            {
                var zn = zones[k];
                if (zn.Owner != p || zn.Kind == ZoneKind.None) continue;
                for (int z = zn.Z1; z <= zn.Z2; z++)
                for (int x = zn.X1; x <= zn.X2; x++)
                {
                    if (!seen.Add((x, z)) || econ.ZoneAt(p, x, z) != zn.Kind) continue;
                    bool edge = econ.ZoneAt(p, x - 1, z) != zn.Kind || econ.ZoneAt(p, x + 1, z) != zn.Kind ||
                                econ.ZoneAt(p, x, z - 1) != zn.Kind || econ.ZoneAt(p, x, z + 1) != zn.Kind;
                    if (!edge && ((x + z) & 1) != 0) continue;
                    int y = Rts.Sim.Units.Walk.GroundLevel(w, x, z);
                    if (y >= 1) _zoneSquares.Add((x, y, z, edge ? 0.9f : 0.4f, ZoneColor(zn.Kind)));
                }
            }
            var paint = ZoneColor(control.PaintZone);
            foreach (var (x, y, z) in preview)
                if (y >= 1) _zoneSquares.Add((x, y, z, 0.6f, paint));
        }
        float bs = ChunkMesher.BlockSize;
        int needed = Math.Max(16, _zoneSquares.Count);
        if (_zones.InstanceCount < needed)
        {
            int cap = 1 << (int)Math.Ceiling(Math.Log2(needed));
            _zones.InstanceCount = cap;
            _zoneBuffer = new float[cap * FloatsPerInstance];
        }
        for (int k = 0; k < _zoneSquares.Count; k++)
        {
            var (x, y, z, size, color) = _zoneSquares[k];
            int o = k * FloatsPerInstance;
            var r = _zoneBuffer;
            r[o + 0] = size; r[o + 1] = 0; r[o + 2] = 0; r[o + 3] = (x + 0.5f) * bs;
            r[o + 4] = 0; r[o + 5] = 1; r[o + 6] = 0; r[o + 7] = (y + ChunkRenderer.GroundDrop(x + 0.5f, y, z + 0.5f)) * bs + 0.025f;
            r[o + 8] = 0; r[o + 9] = 0; r[o + 10] = size; r[o + 11] = (z + 0.5f) * bs;
            r[o + 12] = color.R; r[o + 13] = color.G; r[o + 14] = color.B; r[o + 15] = 1;
        }
        if (_zoneSquares.Count > 0) RenderingServer.MultimeshSetBuffer(_zones.GetRid(), _zoneBuffer);
        _zones.VisibleInstanceCount = _zoneSquares.Count;
    }

    /// <summary>Shows the order marker at a world position (metres), on the ground as it is drawn there.</summary>
    public void ShowMarker(Vector3 position, Color color)
    {
        _marker.Position = position + new Vector3(0, 0.04f + ChunkRenderer.GroundDropAt(position, MarkerRadius), 0);
        _markerMaterial.AlbedoColor = color;
        _markerAge = 0;
        _marker.Visible = true;
    }

    /// <summary>Rebuilds the rings for this frame; <paramref name="alpha"/> interpolates between ticks.</summary>
    public void UpdateRings(IReadOnlyList<int> selected, IReadOnlyList<int> preview, int localPlayer, float alpha, double delta)
    {
        int needed = Math.Max(16, selected.Count + preview.Count);
        if (_rings.InstanceCount < needed)
        {
            int cap = 1 << (int)Math.Ceiling(Math.Log2(needed));
            _rings.InstanceCount = cap;
            _buffer = new float[cap * FloatsPerInstance];
        }
        int count = 0;
        foreach (int id in selected) count = Add(id, null, localPlayer, count, alpha);
        foreach (int id in preview) count = Add(id, Preview, localPlayer, count, alpha);
        RenderingServer.MultimeshSetBuffer(_rings.GetRid(), _buffer);
        _rings.VisibleInstanceCount = count;
        UpdateWaypoints(selected, localPlayer);

        if (_marker.Visible)
        {
            _markerAge += delta;
            float t = (float)(_markerAge / MarkerSeconds);
            if (t >= 1) _marker.Visible = false;
            else
            {
                _marker.Scale = Vector3.One * Mathf.Lerp(1.3f, 0.7f, t);
                var c = _markerMaterial.AlbedoColor;
                _markerMaterial.AlbedoColor = new Color(c.R, c.G, c.B, 1 - t);
            }
        }
    }

    private int Add(int id, Color? fixedColor, int localPlayer, int count, float alpha)
    {
        var u = _sim.Units;
        int i = u.IndexOf(id);
        if (i < 0) return count;
        var color = fixedColor ?? (u.Owner[i] == localPlayer ? Own : Other);
        float bs = ChunkMesher.BlockSize;
        float x = Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), alpha);
        float z = Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), alpha);
        (x, z) = UnitRenderer.DrawnAt(_sim, i, x, z, alpha);
        // A boat is drawn many times a unit's size (UnitModels.BoatScale): its ring goes round its hull.
        float r = _sim.Content.Units[u.Def[i]].IsBoat ? BoatRing : 1f;
        float y = SpellRenderer.Carried(x, z, u.Y[i], Mathf.Lerp(u.PrevY[i], u.Y[i], alpha) + UnitRenderer.DeckOffset(_sim, i) + ChunkRenderer.GroundDrop(x, u.Y[i], z, r * RingRadius / bs));
        int o = count * FloatsPerInstance;
        var b = _buffer;
        b[o + 0] = r; b[o + 1] = 0; b[o + 2] = 0; b[o + 3] = x * bs;
        b[o + 4] = 0; b[o + 5] = 1; b[o + 6] = 0; b[o + 7] = y * bs + (r > 1f ? 0.08f : 0.03f);
        b[o + 8] = 0; b[o + 9] = 0; b[o + 10] = r; b[o + 11] = z * bs;
        b[o + 12] = color.R; b[o + 13] = color.G; b[o + 14] = color.B; b[o + 15] = 1;
        return count + 1;
    }

    /// <summary>A rescuer's flag, where it comes round the enemy: a bright gold.</summary>
    private static readonly Color RescueCloth = new(0.95f, 0.75f, 0.15f);

    /// <summary>The army goal flags' pennant: a war red.</summary>
    private static readonly Color GoalCloth = new(0.85f, 0.2f, 0.15f);

    private void PlaceFlag(Node3D flag, bool show, int x, int z)
    {
        flag.Visible = show;
        if (!show) return;
        var w = _sim.World;
        int cx = Math.Clamp(x, 0, w.SizeX - 1), cz = Math.Clamp(z, 0, w.SizeZ - 1);
        var foot = new Vector3(cx + 0.5f, Walk.GroundLevel(w, cx, cz), cz + 0.5f) * ChunkMesher.BlockSize;
        flag.Position = foot + new Vector3(0, ChunkRenderer.GroundDropAt(foot), 0);
    }

    /// <summary>A rally flag: a pole with a pennant (pale unless given) and a ring in the player's selection colour at its foot. Its origin is the ground.</summary>
    private static Node3D RallyFlag(Color? pennant = null)
    {
        float bs = ChunkMesher.BlockSize;
        var flag = new Node3D { Visible = false };
        var pole = new StandardMaterial3D { AlbedoColor = new Color(0.45f, 0.32f, 0.2f) };
        var ring = new StandardMaterial3D { AlbedoColor = Own, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        // A pale pennant: it stands out on grass, sand and stone alike.
        var cloth = new StandardMaterial3D { AlbedoColor = pennant ?? new Color(1f, 0.96f, 0.85f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        flag.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.15f, 3f, 0.15f) * bs },
            MaterialOverride = pole,
            Position = new Vector3(0, 1.5f, 0) * bs,
        });
        // The pennant stands across the usual camera's view (it looks from the south-west), not edge-on.
        var pivot = new Node3D { Position = new Vector3(0, 2.55f, 0) * bs, RotationDegrees = new Vector3(0, -45, 0) };
        pivot.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(1.2f, 0.8f, 0.08f) * bs },
            MaterialOverride = cloth,
            Position = new Vector3(0.67f, 0, 0) * bs,
        });
        flag.AddChild(pivot);
        flag.AddChild(new MeshInstance3D
        {
            Mesh = Ring(0.45f, 0.6f, 32),
            MaterialOverride = ring,
            Position = new Vector3(0, 0.04f, 0),
        });
        return flag;
    }

    /// <summary>A flat square in the ground plane, half its side in metres.</summary>
    private static ArrayMesh Square(float half)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetColor(Colors.White);
        st.SetNormal(Vector3.Up);
        var a = new Vector3(-half, 0, -half);
        var b = new Vector3(half, 0, -half);
        var c = new Vector3(half, 0, half);
        var d = new Vector3(-half, 0, half);
        st.AddVertex(a); st.AddVertex(b); st.AddVertex(c);
        st.AddVertex(a); st.AddVertex(c); st.AddVertex(d);
        return st.Commit();
    }

    /// <summary>
    /// A flat frame around a building's footprint of sx by sz blocks, in the gap half a block outside it.
    /// Its origin is the footprint's corner.
    /// </summary>
    private static ArrayMesh Frame(int sx, int sz)
    {
        float bs = ChunkMesher.BlockSize, o = 0.55f * bs, t = 0.18f * bs;
        float x0 = -o, z0 = -o, x1 = sx * bs + o, z1 = sz * bs + o;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetColor(Colors.White);
        st.SetNormal(Vector3.Up);
        void Bar(float ax, float az, float bx, float bz)
        {
            var p0 = new Vector3(ax, 0, az);
            var p1 = new Vector3(bx, 0, az);
            var p2 = new Vector3(bx, 0, bz);
            var p3 = new Vector3(ax, 0, bz);
            st.AddVertex(p0); st.AddVertex(p1); st.AddVertex(p2);
            st.AddVertex(p0); st.AddVertex(p2); st.AddVertex(p3);
        }
        Bar(x0, z0, x1, z0 + t);
        Bar(x0, z1 - t, x1, z1);
        Bar(x0, z0 + t, x0 + t, z1 - t);
        Bar(x1 - t, z0 + t, x1, z1 - t);
        return st.Commit();
    }

    /// <summary>A flat ring in the ground plane, radii in metres.</summary>
    internal static ArrayMesh Ring(float inner, float outer, int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetColor(Colors.White);
        for (int s = 0; s < segments; s++)
        {
            float a0 = Mathf.Tau * s / segments, a1 = Mathf.Tau * (s + 1) / segments;
            var i0 = new Vector3(Mathf.Cos(a0) * inner, 0, Mathf.Sin(a0) * inner);
            var o0 = new Vector3(Mathf.Cos(a0) * outer, 0, Mathf.Sin(a0) * outer);
            var i1 = new Vector3(Mathf.Cos(a1) * inner, 0, Mathf.Sin(a1) * inner);
            var o1 = new Vector3(Mathf.Cos(a1) * outer, 0, Mathf.Sin(a1) * outer);
            st.SetNormal(Vector3.Up);
            st.AddVertex(i0); st.AddVertex(o0); st.AddVertex(o1);
            st.AddVertex(i0); st.AddVertex(o1); st.AddVertex(i1);
        }
        return st.Commit();
    }
}
