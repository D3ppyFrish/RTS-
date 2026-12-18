using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;
using Rts.Sim.Meshing;
using Rts.Sim.Units;
using Rts.Game.Detail;

namespace Rts.Game;

/// <summary>
/// Draws every unit with one MultiMesh per model, so thousands of units cost a handful of draw calls.
/// A faction with its own version of a model (see <see cref="UnitModels.ForFaction"/>) has its units drawn
/// with it, so Orc spearmen look like orcs.
/// Positions are interpolated between the previous and current simulation tick for smooth motion;
/// units turn to face the way they walk. Workers carrying goods have a load on their back in the goods'
/// colour. Monster lairs have a den at their middle, each kind of monster its own (see <see cref="MonsterSystem"/>), and city-state towns a
/// banner at their market in their ally's colour (see <see cref="CityStateSystem"/>). Under fog of war
/// (<see cref="FogOfWar"/>) other players' units show only where you can see, and dens and banners once
/// you have seen where they stand.
/// </summary>
public partial class UnitRenderer : Node3D
{
    /// <summary>How far (blocks) a lurking monster lying in the water sinks below where it stands: to its shoulders, feet already in the water.</summary>
    private const float SubmergedSink = 0.7f;
    /// <summary>How far a unit hiding as it stands still (Clan Kage) crouches.</summary>
    private const float HidingCrouch = 0.2f;
    private float[] _sinkById = new float[256];

    /// <summary>
    /// How much higher (blocks; negative is lower) unit i is drawn than it stands. On the deck of a wall, gate or
    /// tower, which is drawn sunk between its battlements (see <see cref="StructureDetail.DeckSink"/>), its feet are
    /// on the deck. Aboard a boat it stands on the boat's deck, which rides well above the water (see
    /// <see cref="UnitModels.DeckHeight"/>). A boat, and those aboard with it, bobs gently on the water. 0 anywhere else.
    /// </summary>
    public static float DeckOffset(Simulation sim, int i)
    {
        var u = sim.Units;
        if (u.Aboard[i] != 0 && u.IndexOf(u.Aboard[i]) is int b and >= 0)
            return UnitModels.DeckHeight(sim.Content.Units[u.Def[b]].Model) + Bob(u.Id[b]);
        if (sim.Content.Units[u.Def[i]].IsBoat) return Bob(u.Id[i]);
        return sim.Economy.WallUnder(i) is { Def.Walkway: true } ? -StructureDetail.DeckSink / (float)StructureDetail.Size : 0f;
    }

    /// <summary>A boat's gentle rise and fall on the water (blocks), each boat on its own swell.</summary>
    private static float Bob(int id) => 0.06f * Mathf.Sin(Time.GetTicksMsec() * 0.0013f + id * 1.7f);

    /// <summary>
    /// Where unit i is drawn on the ground (blocks), from where it stands at (x, z): aboard a boat, its seat is spread
    /// out from the boat's middle as the boat is scaled up (<see cref="UnitModels.BoatScale"/>), so those aboard stand
    /// along the big deck in their rows instead of bunched in the middle of it. Elsewhere where it stands.
    /// </summary>
    public static (float X, float Z) DrawnAt(Simulation sim, int i, float x, float z, float alpha)
    {
        var u = sim.Units;
        if (u.Aboard[i] == 0 || u.IndexOf(u.Aboard[i]) is not (int b and >= 0)) return (x, z);
        float bx = Mathf.Lerp(u.PrevX[b].ToFloat(), u.X[b].ToFloat(), alpha);
        float bz = Mathf.Lerp(u.PrevZ[b].ToFloat(), u.Z[b].ToFloat(), alpha);
        // The seat along and across the boat as the simulation lays it out (BoatSystem.SeatOffset: on the way the boat
        // faces, or +X before it has moved), turned to the way the boat is drawn facing and spread out with its size.
        float fx = u.FaceX[b].ToFloat(), fz = u.FaceZ[b].ToFloat();
        float f = Mathf.Sqrt(fx * fx + fz * fz);
        if (f < 1e-6f) (fx, fz, f) = (1f, 0f, 1f);
        fx /= f;
        fz /= f;
        float ox = x - bx, oz = z - bz;
        float along = ox * fx + oz * fz, across = -ox * fz + oz * fx;
        int id = u.Id[b];
        float yaw = id < _yawById.Length ? _yawById[id] : 0f;
        float s = Mathf.Sin(yaw), c = Mathf.Cos(yaw);
        float k = UnitModels.BoatScaleOf(sim.Content.Units[u.Def[b]].Model);
        return (bx + (s * along - c * across) * k, bz + (c * along + s * across) * k);
    }

    // 12 transform + 4 colour (always white) + 4 custom data (team colour). The colour slot is unused but
    // switched on: the Compatibility renderer reads custom data wrongly when instance colours are off.
    private const int FloatsPerInstance = 20;

    /// <summary>Each player's colour; the last is the wild monsters' (<see cref="Simulation.WildPlayer"/>).</summary>
    public static readonly Color[] TeamColors =
    {
        new(0.2f, 0.45f, 0.95f), new(0.9f, 0.2f, 0.15f), new(0.25f, 0.75f, 0.3f), new(0.95f, 0.8f, 0.2f),
        new(0.6f, 0.3f, 0.8f), new(0.95f, 0.55f, 0.15f), new(0.2f, 0.8f, 0.8f), new(0.5f, 0.42f, 0.3f),
    };

    private sealed class Batch
    {
        public required MultiMesh Mesh;
        public float[] Buffer = Array.Empty<float>();
        public int Count;
    }

    /// <summary>
    /// Models drawn where they stand that are not units of the rules (--golems=N, --showcase): scenery for looking
    /// at the detail and measuring what it costs. Positions in metres.
    /// </summary>
    public readonly List<(string Model, Vector3 At, float Yaw, Color Team)> Showpieces = new();

    /// <summary>
    /// Models striking over and over where they stand (--poses): each unit type's attack motion, and a shield raised
    /// and knocked back by a blow every time, to look at (issue #352). Positions in metres.
    /// </summary>
    public readonly List<(string Model, Vector3 At, float Yaw, Color Team, Strike Style, bool Shield)> Posers = new();
    /// <summary>Seconds from one blow to the next of a poser.</summary>
    public const float PoseSeconds = 1.6f;

    /// <summary>Units drawn detailed last frame in their finest voxels.</summary>
    public int FineCount => _detail.DrawnFine;

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private readonly List<(MeshInstance3D Node, Lair Lair)> _dens = new();
    private readonly Dictionary<string, Batch> _batches = new();
    /// <summary>The batch each player's units of each type are drawn in: [owner][def].</summary>
    private Batch[][] _batchByOwnerDef = Array.Empty<Batch[]>();
    private Batch _loads = null!;
    private Batch _staff = null!;
    /// <summary>Each kind of totem's carved bands and head, by the totem building's id (models "&lt;id&gt;_band" and "&lt;id&gt;_head").</summary>
    private readonly Dictionary<string, (Batch Bands, Batch Head)> _totems = new();
    /// <summary>A totem's paint while nobody holds its town.</summary>
    private static readonly Color Neutral = new(0.86f, 0.84f, 0.78f);
    // Static so a boat's drawn heading can lay out its passengers' seats (DrawnAt, also used by SelectionRenderer).
    private static float[] _yawById = new float[1024];
    // Detailed units near the camera (see DetailedUnits): the model each player's units of each type use, and
    // per unit id the walk cycle's phase and how much of a stride it is taking.
    private DetailedUnits _detail = null!;
    private string[][] _modelByOwnerDef = Array.Empty<string[]>();
    private float[] _phaseById = new float[1024];
    private float[] _strideById = new float[1024];
    // Per unit id: its walking speed smoothed (blocks a second), how far it is between blows, and how much it is
    // fighting rather than walking (0..1, eased).
    private float[] _speedById = new float[1024];
    private float[] _strikeById = new float[1024];
    private float[] _fightById = new float[1024];
    // Per unit id: how far its shield is raised against a blow from the front (0..1, eased), and the frame it was last
    // threatened from the front. Per unit type: how its arms strike (see StrikeOf).
    private float[] _guardById = new float[1024];
    private int[] _threatById = new int[1024];
    private int _frame;
    private Strike[] _strikeOfDef = Array.Empty<Strike>();
    /// <summary>Unit ids whose shield stopped a blow or a shot a moment ago, and how hard it is still knocked back (0..1).</summary>
    private readonly Dictionary<int, float> _jolts = new();
    /// <summary>How quickly a shield comes up (the whole way in a sixth of a second) and goes down.</summary>
    private const float GuardPerSecond = 6f;
    /// <summary>Seconds a shield stays knocked back by a blow it stops.</summary>
    private const float JoltSeconds = 0.35f;

    /// <summary>
    /// How a unit type's arms strike (issue #352): casters cast; bows draw, crossbows and blowpipes kick, other shooters
    /// (slings, rocks, stars, harpoons) throw; in close, spears thrust and swords, axes and clubs swing.
    /// </summary>
    public static Strike StrikeOf(UnitDef def)
    {
        string m = def.Model;
        if (def.Role == UnitRole.Caster) return Strike.Cast;
        if (def.IsRanged)
        {
            if (m.Contains("crossbow") || m.Contains("blowpipe")) return Strike.Crossbow;
            if (m.Contains("archer") || m.Contains("bow") || m.Contains("ranger")) return Strike.Bow;
            return Strike.Throw;
        }
        return def.Attack == AttackKind.Pierce ? Strike.Thrust : Strike.Swing;
    }

    /// <summary>
    /// Marks the units with a shield that an enemy is attacking from the front this frame (they raise it), and finds
    /// how hard each shield that just stopped a hit is knocked back: from when a blow lands, or a shot arrives.
    /// </summary>
    private void FindBlocks(float alpha)
    {
        var u = _sim.Units;
        var defs = _sim.Content.Units;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Target[i] == 0) continue;
            int t = u.IndexOf(u.Target[i]);
            if (t < 0 || defs[u.Def[t]].Shield <= 0 || !_sim.Combat.FromFront(i, t)) continue;
            int id = u.Id[t];
            if (id >= _threatById.Length) Array.Resize(ref _threatById, Math.Max(id + 1, _threatById.Length * 2));
            _threatById[id] = _frame;
        }
        _jolts.Clear();
        long now = _sim.Tick - 1;
        foreach (var shot in _sim.Combat.Shots)
        {
            if (!shot.Blocked || shot.Target == 0) continue;
            float since = (now - shot.Tick + alpha - (shot.Ranged ? CombatRenderer.ArrowTicks : 0)) / Simulation.TicksPerSecond;
            if (since < 0 || since >= JoltSeconds) continue;
            float jolt = 1f - since / JoltSeconds;
            jolt *= jolt;
            if (!_jolts.TryGetValue(shot.Target, out float had) || had < jolt) _jolts[shot.Target] = jolt;
        }
    }
    /// <summary>How quickly a unit eases between walking and fighting poses (the whole way in a fifth of a second).</summary>
    private const float FightBlendPerSecond = 5f;
    /// <summary>Fastest a unit turns, radians a second (a half turn in about a third of a second).</summary>
    private const float TurnPerSecond = 9f;

    /// <summary>
    /// Which way unit i wants to face, at (x, z) having moved (dx, dz) this tick: the way its shield wall faces; at
    /// what it fights while it stands and strikes; the way it walks; standing in formation, the way the formation
    /// faces; else nowhere new (zero).
    /// </summary>
    private (float X, float Z) FaceTowards(UnitStore u, int i, float x, float z, float dx, float dz)
    {
        if (u.ShieldWall[i]) return (u.WallX[i].ToFloat(), u.WallZ[i].ToFloat());
        // A siege tower faces the wall its bridge is let down onto.
        if (BridgeDown(i) is { } bridge) return (bridge.FaceX + 0.5f - x, bridge.FaceZ + 0.5f - z);
        bool moving = dx * dx + dz * dz > 1e-5f;
        if (!moving || u.Cooldown[i] > 0)
        {
            int t = u.Target[i] != 0 ? u.IndexOf(u.Target[i]) : -1;
            if (t >= 0) return (u.X[t].ToFloat() - x, u.Z[t].ToFloat() - z);
            if (u.TargetBuilding[i] != 0 && _sim.Buildings.Get(u.TargetBuilding[i]) is { } b)
                return (b.X + b.Shape.SizeX * 0.5f - x, b.Z + b.Shape.SizeZ * 0.5f - z);
        }
        if (moving) return (dx, dz);
        if (u.Formation[i] && u.Order[i] == UnitOrder.Idle && u.Target[i] == 0 && (u.FaceX[i] != Fix64.Zero || u.FaceZ[i] != Fix64.Zero))
            return (u.FaceX[i].ToFloat(), u.FaceZ[i].ToFloat());
        return (0, 0);
    }

    /// <summary>Turns a yaw towards <paramref name="target"/>: easing in as it gets close, at most <see cref="TurnPerSecond"/>.</summary>
    private static float TurnTowards(float yaw, float target, float delta)
    {
        float diff = Mathf.Wrap(target - yaw, -Mathf.Pi, Mathf.Pi);
        float step = diff * (1f - Mathf.Exp(-delta * 12f));
        float most = TurnPerSecond * delta;
        return yaw + Math.Clamp(step, -most, most);
    }
    private float _time;

    /// <summary>Average milliseconds UpdateInstances has taken (all units, plain and detailed) since the first frame.</summary>
    public double AverageUpdateMs => _updates == 0 ? 0 : _updateMs / _updates;
    private double _updateMs;
    private int _updates;

    /// <summary>Of <see cref="AverageUpdateMs"/>, the average spent animating detailed units and uploading them.</summary>
    public string DetailSplit => _detail.Frames == 0 ? "-" : $"{_detail.PlaceMs / _detail.Frames:F2}/{_detail.UploadMs / _detail.Frames:F2}";

    /// <summary>Units drawn detailed last frame.</summary>
    public int DetailedCount => _detail.Drawn;
    private ShaderMaterial _material = null!;

    /// <summary>
    /// The town's totem carved over its pole (a goblin's wooden pole, an ogre's stone idol): a band for each
    /// block of the pole still standing (from the plinth up), the top one a head, all painted in the holder's
    /// colour. Nothing while it is down.
    /// </summary>
    private void WriteTotem(CityState town, float bs)
    {
        if (_sim.Cities.Totem(town) is not { } totem) return;
        WriteTotem(totem, town.Holder >= 0 ? TeamColors[town.Holder & 7] : Neutral, bs);
    }

    /// <summary>The totem carved over the pole of totem building <paramref name="totem"/>, painted <paramref name="colour"/>.</summary>
    private void WriteTotem(Building totem, Color colour, float bs)
    {
        var def = totem.Def;
        int x = def.SizeX / 2 + totem.X, z = def.SizeZ / 2 + totem.Z;
        int top = 0;
        while (top + 1 < def.Height && _sim.World.Get(x, totem.Y + top + 1, z) == def.Wall) top++;
        if (top == 0) return;
        float px = (x + 0.5f) * bs, pz = (z + 0.5f) * bs;
        var (bands, head) = _totems[def.Id];
        for (int y = 1; y < top; y++) Write(bands, 1, 0, px, (totem.Y + y) * bs, pz, colour);
        Write(head, 1, 0, px, (totem.Y + top) * bs, pz, colour);
    }

    public static readonly string ShaderCode = @"
shader_type spatial;
render_mode cull_back;
uniform float slice_y = 100000.0;
varying vec3 v_team;
varying vec4 v_col;
varying float v_world_y;
// A hive unit molting or soft after it is drawn paler: its new shell not yet hardened (custom alpha 2 + paleness).
varying float v_pale;
// A unit sick with Clan Kage's plague is drawn a sickly green (custom alpha 4 + how green).
varying float v_sick;
// A unit in the Deepfolk's swarm frenzy is flushed an angry red (custom alpha 6 + how red).
varying float v_frenzy;
// Colours are picked as on screen (sRGB) and turned linear for lighting, like the terrain's.
vec3 linear_of(vec3 c) { return mix(c, c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878), 0.85); }
void vertex() {
    v_team = INSTANCE_CUSTOM.rgb;
    v_col = COLOR;
    v_pale = INSTANCE_CUSTOM.a > 1.5 && INSTANCE_CUSTOM.a < 3.5 ? clamp(INSTANCE_CUSTOM.a - 2.0, 0.0, 1.0) : 0.0;
    v_sick = INSTANCE_CUSTOM.a > 3.5 && INSTANCE_CUSTOM.a < 5.5 ? clamp(INSTANCE_CUSTOM.a - 4.0, 0.0, 1.0) : 0.0;
    v_frenzy = INSTANCE_CUSTOM.a > 5.5 ? clamp(INSTANCE_CUSTOM.a - 6.0, 0.0, 1.0) : 0.0;
    v_world_y = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
}
void fragment() {
    if (v_world_y > slice_y) discard;
    vec3 albedo = v_col.a < 0.5 ? v_team * v_col.r : v_col.rgb;
    ALBEDO = linear_of(mix(mix(mix(albedo, vec3(0.93, 0.86, 0.74), v_pale), vec3(0.52, 0.62, 0.22), v_sick), vec3(0.86, 0.16, 0.10), v_frenzy));
    ROUGHNESS = 0.9;
}
";

    public ShaderMaterial Material => _material;
    /// <summary>Hides detailed units above <paramref name="y"/> metres, as the height slice does.</summary>
    public void SetDetailSlice(float y) => _detail.SetSlice(y);

    /// <summary>F7 turns detailed units on and off, to compare the looks and the frame time.</summary>
    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F7 })
        {
            DetailedUnits.Enabled = !DetailedUnits.Enabled;
            GD.Print($"Detailed units {(DetailedUnits.Enabled ? "on" : "off")}");
        }
    }

    /// <summary>The colour of a load of each good.</summary>
    public static Color LoadColor(Good g) => g switch
    {
        Good.Food => new Color(0.85f, 0.2f, 0.3f),
        Good.Wood => new Color(0.6f, 0.4f, 0.2f),
        Good.Stone => new Color(0.62f, 0.62f, 0.64f),
        Good.IronOre => new Color(0.72f, 0.42f, 0.28f),
        Good.Coal => new Color(0.13f, 0.13f, 0.15f),
        _ => new Color(0.78f, 0.82f, 0.9f),
    };

    public void Init(Simulation sim, FogOfWar fog)
    {
        _sim = sim;
        _yawById = new float[1024];
        _fog = fog;
        _material = new ShaderMaterial { Shader = new Shader { Code = ShaderCode } };
        var defs = sim.Content.Units;
        var worldBox = new Aabb(new Vector3(-8, -8, -8),
            new Vector3(sim.World.SizeX + 16, sim.World.SizeY + 16, sim.World.SizeZ + 16) * ChunkMesher.BlockSize);
        _batchByOwnerDef = new Batch[Simulation.WildPlayer + 1][];
        _modelByOwnerDef = new string[Simulation.WildPlayer + 1][];
        _detail = new DetailedUnits();
        AddChild(_detail);
        _detail.Init(worldBox);
        for (int owner = 0; owner <= Simulation.WildPlayer; owner++)
        {
            string faction = sim.Economy.Faction(owner).Id;
            var row = _batchByOwnerDef[owner] = new Batch[defs.Count];
            var models = _modelByOwnerDef[owner] = new string[defs.Count];
            for (int d = 0; d < defs.Count; d++)
            {
                string model = models[d] = UnitModels.ForFaction(defs[d].Model, faction);
                if (!_batches.TryGetValue(model, out var batch))
                {
                    var mm = new MultiMesh
                    {
                        TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                        UseColors = true,
                        UseCustomData = true,
                        Mesh = UnitModels.Build(model),
                    };
                    var node = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = _material, CustomAabb = worldBox };
                    AddChild(node);
                    batch = new Batch { Mesh = mm };
                    _batches[model] = batch;
                }
                row[d] = batch;
            }
        }
        var loads = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = UnitModels.Build("load"),
        };
        AddChild(new MultiMeshInstance3D { Multimesh = loads, MaterialOverride = _material, CustomAabb = worldBox });
        _loads = new Batch { Mesh = loads };
        _batches["load"] = _loads;
        // City-state totems: a carved band per block of the pole, and a head on the top one.
        Batch Totem(string model)
        {
            var mesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                UseCustomData = true,
                Mesh = UnitModels.Build(model),
            };
            AddChild(new MultiMeshInstance3D { Multimesh = mesh, MaterialOverride = _material, CustomAabb = worldBox });
            var batch = new Batch { Mesh = mesh };
            _batches[model] = batch;
            return batch;
        }
        _staff = Totem("dusk_staff_bearer");
        _towerDown = Totem("siege_tower_down");
        foreach (var city in sim.Content.CityStates)
            if (city.Totem is { } t && !_totems.ContainsKey(t.Id)) _totems[t.Id] = (Totem(t.Id + "_band"), Totem(t.Id + "_head"));
        // The wild lairs' totems (the giant spiders' at the bottom of their hill caves).
        foreach (var monster in sim.Content.WildMonsters)
            if (monster.Lair?.Totem is { } t && !_totems.ContainsKey(t.Id)) _totems[t.Id] = (Totem(t.Id + "_band"), Totem(t.Id + "_head"));

        AddDens();
    }

    /// <summary>The look of each kind of monster's den, by monster id, built once (see <see cref="AddDens"/>).</summary>
    private readonly Dictionary<string, Mesh> _denMeshes = new();
    /// <summary>How many of the lairs (in <see cref="MonsterSystem.Lairs"/> order) have been looked at for a den.</summary>
    private int _densSeen;

    /// <summary>Dens drawn so far, one for each lair but the dusk tree's (see <see cref="AddDens"/>).</summary>
    public int DenCount => _dens.Count;
    /// <summary>How many kinds of monster have a den drawn in a look of their own (not the plain "den").</summary>
    public int DenLooks
    {
        get
        {
            int n = 0;
            foreach (var id in _denMeshes.Keys) if (UnitModels.Has("den_" + id)) n++;
            return n;
        }
    }

    /// <summary>
    /// The dens of the lairs placed since last time, which stay where they are until a player uses one: at match
    /// start, and those a pack founds as it spreads, or test mode puts down. Each kind of monster's den has its own
    /// look (issue #307: "den_&lt;monster id&gt;" in <see cref="UnitModels"/>, else the plain "den"). Every lair has one
    /// but the dusk warden's, whose lair is the dusk tree itself; a den no faction has a prize at is only a look.
    /// </summary>
    private void AddDens()
    {
        var lairs = _sim.Monsters.Lairs;
        float bs = ChunkMesher.BlockSize;
        for (; _densSeen < lairs.Count; _densSeen++)
        {
            var lair = lairs[_densSeen];
            if (lair.Monster.Lair!.DuskTree) continue;
            string id = lair.Monster.Id;
            if (!_denMeshes.TryGetValue(id, out var mesh))
                _denMeshes[id] = mesh = UnitModels.Build(UnitModels.Has("den_" + id) ? "den_" + id : "den");
            var node = new MeshInstance3D { Mesh = mesh, MaterialOverride = _material, Position = new Vector3(lair.X + 0.5f, lair.Y, lair.Z + 0.5f) * bs };
            AddChild(node);
            _dens.Add((node, lair));
        }
    }

    /// <summary>Updates every instance. <paramref name="alpha"/> is how far we are between the last tick and the next (0..1).</summary>
    public void UpdateInstances(float alpha, float delta)
    {
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        var u = _sim.Units;
        foreach (var b in _batches.Values) b.Count = 0;
        for (int i = 0; i < u.Count; i++)
        {
            BatchOf(i).Count++;
            if (u.CarryAmount[i] > 0) _loads.Count++;
        }
        foreach (var piece in Showpieces)
            if (_batches.TryGetValue(piece.Model, out var plain)) plain.Count++;
        foreach (var town in _sim.Cities.Towns)
        {
            if (town.Def.Totem is not { } t) continue;
            var (bands, head) = _totems[t.Id];
            head.Count++;
            bands.Count += t.Height;
        }
        foreach (var lair in _sim.Monsters.Lairs)
        {
            if (lair.Monster.Lair!.Totem is not { } t || !_totems.TryGetValue(t.Id, out var batches)) continue;
            batches.Head.Count++;
            batches.Bands.Count += t.Height;
        }
        foreach (var b in _batches.Values)
        {
            int needed = Math.Max(16, b.Count);
            if (b.Mesh.InstanceCount < needed)
            {
                int cap = (int)Math.Min(int.MaxValue / 2, 1L << (int)Math.Ceiling(Math.Log2(needed)));
                b.Mesh.InstanceCount = cap;
                b.Buffer = new float[cap * FloatsPerInstance];
            }
            b.Count = 0;
        }

        float bs = ChunkMesher.BlockSize;
        _time += delta;
        _detail.BeginFrame();
        _frame++;
        FindBlocks(alpha);
        if (_strikeOfDef.Length != _sim.Content.Units.Count)
        {
            _strikeOfDef = new Strike[_sim.Content.Units.Count];
            for (int d = 0; d < _strikeOfDef.Length; d++) _strikeOfDef[d] = StrikeOf(_sim.Content.Units[d]);
        }
        bool detailed = DetailedUnits.Enabled;
        var camera = GetViewport()?.GetCamera3D();
        var eye = camera?.GlobalPosition ?? Vector3.Zero;
        var defs = _sim.Content.Units;
        for (int i = 0; i < u.Count; i++)
        {
            if (!_fog.Shows(i)) continue;
            var b = BatchOf(i);
            float px = u.PrevX[i].ToFloat(), pz = u.PrevZ[i].ToFloat();
            float cx = u.X[i].ToFloat(), cz = u.Z[i].ToFloat();
            float x = Mathf.Lerp(px, cx, alpha), z = Mathf.Lerp(pz, cz, alpha);
            (x, z) = DrawnAt(_sim, i, x, z, alpha);
            float y = Mathf.Lerp(u.PrevY[i], u.Y[i], alpha) + DeckOffset(_sim, i) + ChunkRenderer.GroundDrop(x, u.Y[i], z);

            int id = u.Id[i];
            if (id >= _yawById.Length) Array.Resize(ref _yawById, Math.Max(id + 1, _yawById.Length * 2));
            // A lurking monster lying in the water sinks to its eyes, and rises as it comes out at someone.
            if (id >= _sinkById.Length) Array.Resize(ref _sinkById, Math.Max(id + 1, _sinkById.Length * 2));
            // A Reptilian lying in the water sinks too; Clan Kage's shinobi and kunoichi hiding crouch low.
            float sinkTo = _sim.Combat.Hiding(i) ? HidingCrouch : _sim.Monsters.Submerged(i) || _sim.Combat.Lurking(i) ? SubmergedSink : 0f;
            _sinkById[id] = Mathf.MoveToward(_sinkById[id], sinkTo, delta * 3f);
            y -= _sinkById[id];
            float dx = cx - px, dz = cz - pz;
            // Fighting: the blend from walking to fighting eases in and out, so the weapon arm never jumps between the
            // two poses. It fights while it has a target and is striking or standing at it; chasing, it walks.
            if (id >= _fightById.Length) Array.Resize(ref _fightById, _yawById.Length);
            bool fighting = (u.Target[i] != 0 || u.TargetBuilding[i] != 0) && (u.Cooldown[i] > 0 || dx * dx + dz * dz < 1e-5f);
            _fightById[id] = Mathf.MoveToward(_fightById[id], fighting ? 1f : 0f, delta * FightBlendPerSecond);
            // It turns towards where it wants to face, easing in and never faster than a steady turning speed, so a
            // sudden new heading is a quick turn instead of a snap.
            var (fx, fz) = FaceTowards(u, i, x, z, dx, dz);
            if (fx * fx + fz * fz > 1e-6f) _yawById[id] = TurnTowards(_yawById[id], Mathf.Atan2(fx, fz), delta);
            float yaw = _yawById[id];
            // Molting: it shudders where it stands, its shell splitting, and is drawn pale until the new one hardens.
            float pale = 0f;
            if (u.Molting[i] > 0)
            {
                yaw += Mathf.Sin(_time * 30f + id) * 0.15f;
                y -= 0.08f;
                pale = 0.75f;
            }
            else if (u.Soft[i] > 0) pale = 0.6f;
            // An illusion of yours (the Fey's Glamour) shimmers pale, so you know it from the real thing; to the enemy it
            // looks like any other.
            else if (u.Illusion[i] > 0 && u.Owner[i] == PlayerControl.LocalPlayer)
            {
                pale = 0.45f + 0.2f * (0.5f + 0.5f * Mathf.Sin(_time * 6f + id));
                y += 0.06f * Mathf.Sin(_time * 3f + id);
            }
            // Outlined in the Fey's faerie fire: a pale witch-light that flickers quickly over it, to friend and foe alike.
            if (pale == 0f && u.Glowing[i] > 0) pale = 0.4f + 0.3f * (0.5f + 0.5f * Mathf.Sin(_time * 13f + id * 1.7f));
            // Sick with Clan Kage's plague: a sickly green that comes and goes.
            float sick = pale == 0f && u.Plagued[i] > 0 ? 0.4f + 0.15f * (0.5f + 0.5f * Mathf.Sin(_time * 4f + id)) : 0f;
            // Eaten by the Deepfolk's acid: a fizzing green, quicker than the plague's.
            if (sick == 0f && pale == 0f && u.Corroded[i] > 0) sick = 0.55f + 0.2f * (0.5f + 0.5f * Mathf.Sin(_time * 11f + id));
            // In the Deepfolk's swarm frenzy: flushed red, the more the bigger the swarm, throbbing.
            int frenzy = pale == 0f && sick == 0f ? _sim.Combat.FrenzyOf(i) : 0;
            if (frenzy > 0) sick = -(0.15f + 0.3f * Math.Min(1f, frenzy / 40f) * (0.75f + 0.25f * Mathf.Sin(_time * 7f + id)));
            // In the Orcs' blood rage: flushed a deep red that pulses like a heartbeat.
            else if (pale == 0f && sick == 0f && _sim.Combat.Raging(i)) sick = -(0.35f + 0.15f * Mathf.Max(0f, Mathf.Sin(_time * 9f + id)));
            float s = Mathf.Sin(yaw), c = Mathf.Cos(yaw);
            var team = TeamColors[u.Owner[i] & 7];
            // Asleep under the Fey's enchanted sleep: it lies on its side where it fell, breathing slowly.
            bool asleep = u.Asleep[i] > 0;
            if (asleep) y += 0.3f + 0.02f * Mathf.Sin(_time * 1.5f + id);
            // Staggered by a dwarf's hammer blow (the Dwarves' Staggering blows): it reels where it stands, swaying side to side.
            else if (u.Staggered[i] > 0) yaw += Mathf.Sin(_time * 14f + id) * 0.3f;
            // Held by the Elves' grasping roots: sunk to the ankles in the ground, twisting to tear free.
            else if (u.Entangled[i] > 0)
            {
                y -= 0.18f;
                yaw += Mathf.Sin(_time * 22f + id) * 0.12f;
            }

            if (u.CarryAmount[i] > 0) Write(_loads, c, s, x * bs, y * bs, z * bs, LoadColor(u.Carry[i]));
            var at = new Vector3(x * bs, y * bs, z * bs);
            string model = _modelByOwnerDef[u.Owner[i] & 7][u.Def[i]];
            float d2 = at.DistanceSquaredTo(eye);
            if (detailed && camera != null && pale == 0f && sick == 0f && !asleep && !_sim.DuskTree.HasStaff(i) && _detail.Covers(model, d2))
            {
                if (id >= _phaseById.Length)
                {
                    Array.Resize(ref _phaseById, _yawById.Length);
                    Array.Resize(ref _strideById, _yawById.Length);
                    Array.Resize(ref _speedById, _yawById.Length);
                    Array.Resize(ref _strikeById, _yawById.Length);
                }
                if (id >= _guardById.Length) Array.Resize(ref _guardById, Math.Max(id + 1, _yawById.Length));
                // Walk cycle: one stride every 1.6 blocks walked; the stride eases in and out. The speed it walks at is
                // smoothed, so a tick where it waits on its path does not jerk its legs to a stop and off again.
                float speed = Mathf.Sqrt(dx * dx + dz * dz) * Simulation.TicksPerSecond;
                float ease = 1f - Mathf.Exp(-delta * 10f);
                _speedById[id] = Mathf.Lerp(_speedById[id], speed, ease);
                _strideById[id] = Mathf.Lerp(_strideById[id], _speedById[id] > 0.05f ? 1f : 0f, 1f - Mathf.Exp(-delta * 8f));
                _phaseById[id] = Mathf.PosMod(_phaseById[id] + _speedById[id] * delta * Mathf.Tau / _detail.StrideBlocks(model), Mathf.Tau);
                // A blow, timed by its attack cooldown; with none due it holds the last one wound up, ready, as the
                // fighting blend fades.
                var def = defs[u.Def[i]];
                if (fighting && def.AttackTicks > 0)
                    _strikeById[id] = u.Cooldown[i] > 0 ? 1f - Math.Clamp((u.Cooldown[i] - alpha) / def.AttackTicks, 0f, 1f) : 1f;
                float strike = _strikeById[id];
                // A shield comes up while an enemy attacks from the front, and is knocked back by a blow it stops.
                bool threatened = id < _threatById.Length && _threatById[id] == _frame;
                _guardById[id] = Mathf.MoveToward(_guardById[id], threatened ? 1f : 0f, delta * GuardPerSecond);
                float jolt = _jolts.GetValueOrDefault(id);
                if (_detail.Add(model, at, d2, yaw, team, _phaseById[id], _strideById[id], strike, _fightById[id], _time, id,
                        _strikeOfDef[u.Def[i]], _guardById[id], jolt))
                    continue;
            }
            // A siege tower with its bridge down is drawn as tall as the wall it reaches, the bridge level with the top.
            float tall = BridgeDown(i) is { } bridge ? bridge.Rungs * 8f / UnitModels.TowerBridgeVoxels : 1f;
            Write(b, c, s, x * bs, y * bs, z * bs, team, pale, sick, asleep, tall);
        }
        foreach (var town in _sim.Cities.Towns)
            if (_fog.HasSeen(town.X, town.Z)) WriteTotem(town, bs);
        foreach (var lair in _sim.Monsters.Lairs)
            if (_sim.Monsters.TotemOf(lair) is { } totem && _fog.HasSeen(lair.X, lair.Z)) WriteTotem(totem, Neutral, bs);
        // Showpieces (--golems, --showcase): models that are not units of the rules, standing still and breathing;
        // plain where they would be, if they have a plain model.
        for (int k = 0; k < Showpieces.Count; k++)
        {
            var (model, at, yaw, team) = Showpieces[k];
            if (detailed && camera != null && _detail.Add(model, at, at.DistanceSquaredTo(eye), yaw, team, 0, 0, 0, 0, _time, -1 - k)) continue;
            if (_batches.TryGetValue(model, out var plain)) Write(plain, Mathf.Cos(yaw), Mathf.Sin(yaw), at.X, at.Y, at.Z, team);
        }
        for (int k = 0; k < Posers.Count; k++)
        {
            var (model, at, yaw, team, style, shield) = Posers[k];
            float strike = Mathf.PosMod(_time / PoseSeconds + k * 0.07f, 1f);
            // Its shield is struck halfway between its own blows.
            float since = (strike - 0.5f) * PoseSeconds;
            float jolt = shield && since >= 0 && since < JoltSeconds ? (1 - since / JoltSeconds) * (1 - since / JoltSeconds) : 0f;
            if (detailed && camera != null)
                _detail.Add(model, at, at.DistanceSquaredTo(eye), yaw, team, 0, 0, strike, 1f, _time, -1000 - k, style, shield ? 1f : 0f, jolt);
        }
        AddDens();
        foreach (var (node, lair) in _dens) node.Visible = !lair.Used && _fog.HasSeen(lair.X, lair.Z); // a used den is gone

        _detail.EndFrame();
        foreach (var b in _batches.Values)
        {
            RenderingServer.MultimeshSetBuffer(b.Mesh.GetRid(), b.Buffer);
            b.Mesh.VisibleInstanceCount = b.Count;
        }
        _updateMs += (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        _updates++;
    }

    private Batch BatchOf(int i) =>
        _sim.DuskTree.HasStaff(i) ? _staff
        : BridgeDown(i) != null ? _towerDown
        : _batchByOwnerDef[_sim.Units.Owner[i] & 7][_sim.Units.Def[i]];

    /// <summary>The bridge a siege tower has let down onto a wall, or null (not a tower, or its bridge is up).</summary>
    private Rts.Sim.Economy.Ladder? BridgeDown(int i) =>
        _sim.Content.Units[_sim.Units.Def[i]].SiegeTower ? _sim.Economy.TowerLadder(_sim.Units.Id[i]) : null;

    /// <summary>A siege tower with its bridge let down (see "siege_tower_down" in <see cref="UnitModels"/>).</summary>
    private Batch _towerDown = null!;

    /// <summary>
    /// Adds an instance turned by yaw (sine s, cosine c) at (x, y, z) metres, tinted <paramref name="tint"/>; a negative
    /// <paramref name="sick"/> is the swarm frenzy's red instead of the plague's green.
    /// </summary>
    private static void Write(Batch b, float c, float s, float x, float y, float z, Color tint, float pale = 0f, float sick = 0f, bool lying = false, float tall = 1f)
    {
        int o = b.Count++ * FloatsPerInstance;
        var buf = b.Buffer;
        if (lying)
        {
            // Turned by yaw, then tipped over onto its side (a quarter turn about its forward axis).
            buf[o + 0] = 0; buf[o + 1] = -c; buf[o + 2] = s; buf[o + 3] = x;
            buf[o + 4] = 1; buf[o + 5] = 0; buf[o + 6] = 0; buf[o + 7] = y;
            buf[o + 8] = 0; buf[o + 9] = s; buf[o + 10] = c; buf[o + 11] = z;
        }
        else
        {
            buf[o + 0] = c; buf[o + 1] = 0; buf[o + 2] = s; buf[o + 3] = x;
            buf[o + 4] = 0; buf[o + 5] = tall; buf[o + 6] = 0; buf[o + 7] = y;
            buf[o + 8] = -s; buf[o + 9] = 0; buf[o + 10] = c; buf[o + 11] = z;
        }
        buf[o + 12] = 1; buf[o + 13] = 1; buf[o + 14] = 1; buf[o + 15] = 1;
        buf[o + 16] = tint.R; buf[o + 17] = tint.G; buf[o + 18] = tint.B; buf[o + 19] = sick < 0f ? 6f - sick : sick > 0f ? 4f + sick : pale > 0f ? 2f + pale : 1f;
    }
}
