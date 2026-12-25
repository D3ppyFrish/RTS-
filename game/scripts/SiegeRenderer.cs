using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// The look of a siege, where you can see it. Nothing here is part of the game state.
/// <list type="bullet">
/// <item>Damage in stages: a wall, gate or tower that has lost a quarter of what it can take shows hairline cracks
/// across some of its faces, more and wider at half and at three quarters, and always on the blocks beside a gap
/// knocked in it (cracks spread from a breach). At three quarters dust trickles off its top.</item>
/// <item>Blocks knocked out: every block a building loses throws out chips of what it was made of, tumbling to the
/// ground, and a puff of dust; a wall, gate or tower that comes down raises a cloud of dust along its whole length.</item>
/// <item>Boiling oil (see <see cref="CombatSystem.OilPours"/>, <see cref="CombatSystem.OilPools"/>): an iron pot tips
/// over the edge of the wall and a stream of dark, glowing oil falls from its lip to the ground; it splashes there and
/// lies in a dark pool that burns, flames licking up off it under black smoke and lighting the wall, or in the rain
/// only steams, and dies down in its last second.</item>
/// </list>
/// </summary>
public partial class SiegeRenderer : Node3D
{
    private const string BitsShader = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_back, shadows_disabled;
uniform float slice_y = 100000.0;
varying vec4 v_col;
varying float v_world_y;
void vertex() {
    v_col = COLOR;
    v_world_y = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
}
void fragment() {
    if (v_world_y > slice_y) discard;
    ALBEDO = v_col.rgb;
    ALPHA = v_col.a;
}
";

    private const string GlowShader = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_back, shadows_disabled;
uniform float slice_y = 100000.0;
varying vec4 v_col;
varying float v_world_y;
void vertex() {
    v_col = COLOR;
    v_world_y = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
}
void fragment() {
    if (v_world_y > slice_y) discard;
    ALBEDO = v_col.rgb * v_col.a;
}
";

    private const string CrackShader = @"
shader_type spatial;
render_mode unshaded, cull_disabled;
uniform float slice_y = 100000.0;
varying float v_world_y;
varying vec4 v_col;
void vertex() {
    v_world_y = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
    v_col = COLOR;
}
void fragment() {
    if (v_world_y > slice_y) discard;
    ALBEDO = v_col.rgb;
}
";

    private const float Bs = ChunkMesher.BlockSize;

    /// <summary>The most loose bits (chips, dust) in the air at once; the oldest go first.</summary>
    private const int MaxBits = 900;
    /// <summary>The most pools of oil lit at once, those nearest the camera.</summary>
    private const int MaxOilLights = 3;

    private struct Bit
    {
        public Vector3 At, Velocity, Spin;
        public float Age, Life, Size, Grow;
        public Color Colour;
        public bool Falls, Glows;
    }

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private Node3D _rig = null!;
    private MultiMesh _bits = null!, _glow = null!;
    private ShaderMaterial _bitsMaterial = null!, _glowMaterial = null!, _crackMaterial = null!;
    private ImmediateMesh _cracks = null!;
    private readonly List<Bit> _flying = new();
    private readonly List<OmniLight3D> _lights = new();
    // Each building's blocks as last seen: how many it had lost, and which (by template index).
    private readonly Dictionary<int, (int Lost, bool[] Gone)> _seen = new();
    // Ramparts last seen standing, for the dust when one comes down: footprint and top.
    private readonly Dictionary<int, (int X0, int Z0, int X1, int Z1, int Y0, int Y1, BlockType Block)> _ramparts = new();
    private readonly List<int> _gone = new();
    private long _crackKey = -1;
    private float _crackWait;
    private float _trickle;
    private readonly RandomNumberGenerator _rng = new();
    // What is drawn this frame.
    private readonly List<(Transform3D T, Color C)> _drawn = new(), _glowing = new();

    public void Init(Simulation sim, FogOfWar fog, Node3D rig)
    {
        _sim = sim;
        _fog = fog;
        _rig = rig;
        _rng.Seed = 7331;
        _bitsMaterial = new ShaderMaterial { Shader = new Shader { Code = BitsShader } };
        _glowMaterial = new ShaderMaterial { Shader = new Shader { Code = GlowShader } };
        _crackMaterial = new ShaderMaterial { Shader = new Shader { Code = CrackShader } };
        _bits = NewMulti(_bitsMaterial);
        _glow = NewMulti(_glowMaterial);
        _cracks = new ImmediateMesh();
        AddChild(new MeshInstance3D { Mesh = _cracks, MaterialOverride = _crackMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        for (int k = 0; k < MaxOilLights; k++)
        {
            var l = new OmniLight3D { Visible = false, LightColor = new Color(1f, 0.55f, 0.2f), OmniRange = 5f, ShadowEnabled = false };
            _lights.Add(l);
            AddChild(l);
        }
    }

    private MultiMesh NewMulti(Material material)
    {
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = new BoxMesh { Size = Vector3.One * Bs },
        };
        AddChild(new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        return mm;
    }

    /// <summary>Hides what is above <paramref name="y"/> (the height slice).</summary>
    public void SetSlice(float y)
    {
        _bitsMaterial.SetShaderParameter("slice_y", y);
        _glowMaterial.SetShaderParameter("slice_y", y);
        _crackMaterial.SetShaderParameter("slice_y", y);
    }

    /// <summary>Counts for the scripted runs' print line.</summary>
    public string Describe() =>
        $"siege_bits={_flying.Count} cracked_walls={_crackedWalls} cracks={_crackCount} oil_pots={_sim.Combat.OilPours.Count} oil_pools={_sim.Combat.OilPools.Count} oil_poured={_sim.Combat.OilPoured} oil_burns={_sim.Combat.OilBurns} oil_ladders={_sim.Combat.OilLadders} oil_scrambles={_sim.Combat.OilScrambles}";

    private int _crackedWalls, _crackCount;

    public void UpdateFrame(float delta)
    {
        delta = Math.Clamp(delta, 0f, 0.1f);
        WatchBlocks();
        _crackWait -= delta;
        if (_crackWait <= 0f)
        {
            _crackWait = 0.25f;
            DrawCracks();
        }
        Trickle(delta);
        _drawn.Clear();
        _glowing.Clear();
        StepBits(delta);
        DrawOil();
        Fill(_bits, _drawn);
        Fill(_glow, _glowing);
    }

    private static void Fill(MultiMesh mm, List<(Transform3D T, Color C)> what)
    {
        if (mm.InstanceCount < what.Count || mm.InstanceCount > what.Count + 256) mm.InstanceCount = what.Count + 64;
        mm.VisibleInstanceCount = what.Count;
        for (int k = 0; k < what.Count; k++)
        {
            mm.SetInstanceTransform(k, what[k].T);
            mm.SetInstanceColor(k, what[k].C);
        }
    }

    // --- Blocks knocked out -----------------------------------------------------------------

    /// <summary>Finds the blocks each building lost since the last frame, and the ramparts that came down.</summary>
    private void WatchBlocks()
    {
        var all = _sim.Buildings.All;
        foreach (var b in all)
        {
            if (b.State != BuildingState.Active) continue;
            var shape = b.Shape;
            if (b.Def.IsRampart)
                _ramparts[b.Id] = (b.X, b.Z, b.MaxX, b.MaxZ, b.Y, b.Y + shape.Height, shape.Blocks.Count > 0 ? shape.Blocks[^1].Block : BlockType.Stone);
            if (!_seen.TryGetValue(b.Id, out var was))
            {
                if (b.Lost == 0) continue; // nothing to compare until it loses something
                was = (0, new bool[shape.Blocks.Count]);
            }
            if (was.Lost == b.Lost) continue;
            var gone = was.Gone.Length == shape.Blocks.Count ? was.Gone : new bool[shape.Blocks.Count];
            bool sees = _fog.Sees(b.X, b.Z) || _fog.Sees(b.MaxX, b.MaxZ);
            for (int k = 0; k < b.Placed && k < gone.Length; k++)
            {
                bool now = b.IsGone(k);
                if (now && !gone[k] && sees)
                {
                    var t = shape.Blocks[k];
                    Knocked(new Vector3(b.X + t.X + 0.5f, b.Y + t.Y + 0.5f, b.Z + t.Z + 0.5f), t.Block, b);
                }
                gone[k] = now;
            }
            _seen[b.Id] = (b.Lost, gone);
        }
        // Ramparts that are no more: a cloud of dust along them.
        _gone.Clear();
        foreach (var id in _ramparts.Keys)
            if (_sim.Buildings.Get(id) is not { State: BuildingState.Active }) _gone.Add(id);
        foreach (int id in _gone)
        {
            var r = _ramparts[id];
            _ramparts.Remove(id);
            _seen.Remove(id);
            if (_sim.Buildings.Get(id) != null) continue; // turned into something else (an upgrade), not knocked down
            if (_fog.Sees(r.X0, r.Z0) || _fog.Sees(r.X1, r.Z1)) Collapsed(r.X0, r.Z0, r.X1, r.Z1, r.Y0, r.Y1, r.Block);
        }
        if (_seen.Count > all.Count * 2 + 64)
        {
            _gone.Clear();
            foreach (var id in _seen.Keys)
                if (_sim.Buildings.Get(id) == null) _gone.Add(id);
            foreach (int id in _gone) _seen.Remove(id);
        }
    }

    private static Color ChipOf(BlockType t) => t switch
    {
        BlockType.StoneBrick or BlockType.Stone or BlockType.Rampart => new Color(0.56f, 0.54f, 0.5f),
        BlockType.Planks or BlockType.Palisade or BlockType.Gate or BlockType.Trestle or BlockType.Door => new Color(0.52f, 0.37f, 0.22f),
        BlockType.Thatch => new Color(0.78f, 0.66f, 0.36f),
        BlockType.Livewood => new Color(0.34f, 0.42f, 0.2f),
        _ => new Color(0.6f, 0.52f, 0.42f),
    };

    /// <summary>A block at <paramref name="at"/> (in blocks) was knocked out of building b: chips and a puff of dust.</summary>
    private void Knocked(Vector3 at, BlockType block, Building b)
    {
        var chip = ChipOf(block);
        var dust = chip.Lerp(new Color(0.72f, 0.66f, 0.56f), 0.55f);
        // Outward: away from the building's middle.
        var mid = new Vector3((b.X + b.MaxX + 1) * 0.5f, at.Y, (b.Z + b.MaxZ + 1) * 0.5f);
        var away = at - mid;
        away.Y = 0;
        away = away.LengthSquared() < 0.01f ? new Vector3(_rng.RandfRange(-1, 1), 0, _rng.RandfRange(-1, 1)).Normalized() : away.Normalized();
        for (int k = 0; k < 7; k++)
        {
            var v = away * _rng.RandfRange(0.5f, 2.6f) + new Vector3(_rng.RandfRange(-1.2f, 1.2f), _rng.RandfRange(1.2f, 3.8f), _rng.RandfRange(-1.2f, 1.2f));
            Add(new Bit
            {
                At = at + new Vector3(_rng.RandfRange(-0.35f, 0.35f), _rng.RandfRange(-0.35f, 0.35f), _rng.RandfRange(-0.35f, 0.35f)),
                Velocity = v, Spin = new Vector3(_rng.RandfRange(-9, 9), _rng.RandfRange(-9, 9), _rng.RandfRange(-9, 9)),
                Life = _rng.RandfRange(1.1f, 1.8f), Size = _rng.RandfRange(0.12f, 0.28f),
                Colour = chip * _rng.RandfRange(0.8f, 1.08f), Falls = true,
            });
        }
        for (int k = 0; k < 5; k++)
            Add(new Bit
            {
                At = at + new Vector3(_rng.RandfRange(-0.4f, 0.4f), _rng.RandfRange(-0.3f, 0.3f), _rng.RandfRange(-0.4f, 0.4f)),
                Velocity = away * _rng.RandfRange(0.2f, 0.9f) + new Vector3(0, _rng.RandfRange(0.15f, 0.6f), 0),
                Life = _rng.RandfRange(1.4f, 2.4f), Size = _rng.RandfRange(0.5f, 0.8f), Grow = _rng.RandfRange(0.6f, 1.1f),
                Colour = new Color(dust.R, dust.G, dust.B, 0.55f),
            });
    }

    /// <summary>A wall, gate or tower came down: a cloud of dust along it, and a spray of chips.</summary>
    private void Collapsed(int x0, int z0, int x1, int z1, int y0, int y1, BlockType block)
    {
        var dust = ChipOf(block).Lerp(new Color(0.72f, 0.66f, 0.56f), 0.6f);
        int cols = (x1 - x0 + 1) * (z1 - z0 + 1);
        int puffs = Math.Clamp(cols * 4, 8, 120);
        for (int k = 0; k < puffs; k++)
        {
            var at = new Vector3(_rng.RandfRange(x0, x1 + 1), _rng.RandfRange(y0, y0 + Math.Max(1, (y1 - y0) * 0.6f)), _rng.RandfRange(z0, z1 + 1));
            Add(new Bit
            {
                At = at, Velocity = new Vector3(_rng.RandfRange(-1.4f, 1.4f), _rng.RandfRange(0.3f, 1.2f), _rng.RandfRange(-1.4f, 1.4f)),
                Life = _rng.RandfRange(2.2f, 3.6f), Size = _rng.RandfRange(0.8f, 1.4f), Grow = _rng.RandfRange(0.6f, 1.2f),
                Colour = new Color(dust.R, dust.G, dust.B, 0.6f),
            });
            if (k % 2 == 0)
                Add(new Bit
                {
                    At = at, Velocity = new Vector3(_rng.RandfRange(-2.5f, 2.5f), _rng.RandfRange(1f, 4f), _rng.RandfRange(-2.5f, 2.5f)),
                    Spin = new Vector3(_rng.RandfRange(-9, 9), _rng.RandfRange(-9, 9), _rng.RandfRange(-9, 9)),
                    Life = _rng.RandfRange(1.2f, 2f), Size = _rng.RandfRange(0.15f, 0.32f), Colour = ChipOf(block), Falls = true,
                });
        }
    }

    private void Add(Bit b)
    {
        if (_flying.Count >= MaxBits) _flying.RemoveAt(0);
        _flying.Add(b);
    }

    /// <summary>Moves the loose bits on: chips fall and bounce off the ground, dust drifts, swells and thins.</summary>
    private void StepBits(float delta)
    {
        var w = _sim.World;
        for (int k = _flying.Count - 1; k >= 0; k--)
        {
            var b = _flying[k];
            b.Age += delta;
            if (b.Age >= b.Life)
            {
                _flying.RemoveAt(k);
                continue;
            }
            if (b.Falls)
            {
                b.Velocity.Y -= 14f * delta;
                var next = b.At + b.Velocity * delta;
                int gx = (int)MathF.Floor(next.X), gy = (int)MathF.Floor(next.Y - b.Size * 0.5f), gz = (int)MathF.Floor(next.Z);
                if (b.Velocity.Y < 0 && BlockInfo.IsSolid(w.Get(gx, gy, gz)))
                {
                    next.Y = gy + 1 + b.Size * 0.5f;
                    b.Velocity = new Vector3(b.Velocity.X * 0.45f, -b.Velocity.Y * 0.25f, b.Velocity.Z * 0.45f);
                    b.Spin *= 0.5f;
                }
                b.At = next;
            }
            else
            {
                b.At += b.Velocity * delta;
                b.Velocity *= 1f - Math.Min(1f, 1.6f * delta);
            }
            _flying[k] = b;
            float t = b.Age / b.Life;
            float size = b.Size * (1f + b.Grow * t);
            var basis = b.Falls ? Basis.FromEuler(b.Spin * b.Age) : Basis.Identity;
            var c = b.Colour;
            if (!b.Falls) c.A *= (1f - t) * (1f - t);
            else if (t > 0.8f) size *= (1f - t) / 0.2f;
            var tr = new Transform3D(basis.Scaled(Vector3.One * size), b.At * Bs);
            if (b.Glows) _glowing.Add((tr, c));
            else _drawn.Add((tr, c));
        }
    }

    // --- Cracks --------------------------------------------------------------------------------

    /// <summary>How far gone a building is, 0 to 3: a quarter, half or three quarters of what it can take lost.</summary>
    public static int StageOf(Building b)
    {
        if (b.MaxHealth <= 0 || !b.Damaged) return 0;
        int lost = b.MaxHealth - b.Health;
        return Math.Min(3, lost * 4 / b.MaxHealth);
    }

    private static uint Hash(int x, int y, int z, int k)
    {
        uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(z * 83492791) ^ (uint)(k * 2654435761u);
        h ^= h >> 13;
        h *= 0x5bd1e995;
        h ^= h >> 15;
        return h;
    }

    private static readonly (int X, int Z)[] Sides = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    /// <summary>Redraws the cracks on every damaged wall, gate and tower you can see, when any has changed.</summary>
    private void DrawCracks()
    {
        long key = 17;
        foreach (var b in _sim.Buildings.All)
        {
            if (!b.Def.IsRampart || !b.Active) continue;
            int stage = StageOf(b);
            if (stage == 0) continue;
            bool sees = _fog.Sees(b.X, b.Z) || _fog.Sees(b.MaxX, b.MaxZ);
            key = key * 1000003 + b.Id * 31 + stage * 7 + b.Lost + (sees ? 1 : 0);
        }
        if (key == _crackKey) return;
        _crackKey = key;
        _cracks.ClearSurfaces();
        _crackedWalls = _crackCount = 0;
        bool begun = false;
        var w = _sim.World;
        foreach (var b in _sim.Buildings.All)
        {
            if (!b.Def.IsRampart || !b.Active) continue;
            int stage = StageOf(b);
            if (stage == 0 || !(_fog.Sees(b.X, b.Z) || _fog.Sees(b.MaxX, b.MaxZ))) continue;
            _crackedWalls++;
            var shape = b.Shape;
            for (int k = 0; k < b.Placed && k < shape.Blocks.Count; k++)
            {
                if (b.IsGone(k)) continue;
                var t = shape.Blocks[k];
                int x = b.X + t.X, y = b.Y + t.Y, z = b.Z + t.Z;
                if (w.Get(x, y, z) != t.Block) continue;
                // Beside a gap knocked in it: one stage further gone.
                int s = stage;
                for (int d = 0; d < 6 && s == stage; d++)
                {
                    int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0), nz = z + (d == 4 ? 1 : d == 5 ? -1 : 0);
                    int j = b.Covers(nx, nz) && ny >= b.Y ? shape.BlockAt(nx - b.X, ny - b.Y, nz - b.Z) : -1;
                    if (j >= 0 && j < b.Placed && b.IsGone(j)) s = Math.Min(3, stage + 1);
                }
                int chance = s switch { 1 => 22, 2 => 48, _ => 78 };
                for (int f = 0; f < 4; f++)
                {
                    var (sx, sz) = Sides[f];
                    if (BlockInfo.IsSolid(w.Get(x + sx, y, z + sz))) continue;
                    uint h = Hash(x, y, z, f);
                    if (h % 100 >= chance) continue;
                    if (!begun)
                    {
                        _cracks.SurfaceBegin(Mesh.PrimitiveType.Triangles);
                        begun = true;
                    }
                    Crack(x, y, z, sx, sz, s, h);
                    _crackCount++;
                }
            }
        }
        if (begun) _cracks.SurfaceEnd();
    }

    /// <summary>A crack across the face of block (x, y, z) facing (sx, sz): a jagged line from an edge inward, branching once further gone.</summary>
    private void Crack(int x, int y, int z, int sx, int sz, int stage, uint h)
    {
        // The face's plane: its middle pushed out past the stone's face, and its two axes across and up.
        var n = new Vector3(sx, 0, sz);
        var across = new Vector3(-sz, 0, sx);
        var centre = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) + n * 0.555f;
        float width = stage switch { 1 => 0.022f, 2 => 0.032f, _ => 0.044f };
        var dark = new Color(0.07f, 0.06f, 0.06f);
        // Start on one of the four edges.
        float Rand(int k) => ((h >> (k * 3 % 29)) ^ (h * (uint)(k + 7))) % 1000 / 1000f;
        int edge = (int)(h % 4);
        float along = Rand(1) * 0.8f - 0.4f;
        var p = edge switch
        {
            0 => new Vector2(-0.5f, along), 1 => new Vector2(0.5f, along), 2 => new Vector2(along, 0.5f), _ => new Vector2(along, -0.5f),
        };
        var dir = (-p).Normalized();
        int segments = 2 + stage;
        var branchAt = Vector2.Zero;
        for (int k = 0; k < segments; k++)
        {
            float len = 0.14f + 0.12f * Rand(k + 2);
            float turn = (Rand(k + 9) - 0.5f) * 1.6f;
            dir = dir.Rotated(turn).Normalized();
            var q = p + dir * len;
            q = new Vector2(Math.Clamp(q.X, -0.48f, 0.48f), Math.Clamp(q.Y, -0.48f, 0.48f));
            Segment(centre, across, p, q, width * (1f - k * 0.12f), dark);
            if (k == 1) branchAt = q;
            p = q;
        }
        if (stage >= 2)
        {
            // A branch off the second joint, and at three quarters a chip knocked out of the face where it started.
            var bdir = dir.Rotated(Rand(20) > 0.5f ? 1.1f : -1.1f);
            var q = branchAt + bdir * (0.16f + 0.1f * Rand(21));
            q = new Vector2(Math.Clamp(q.X, -0.48f, 0.48f), Math.Clamp(q.Y, -0.48f, 0.48f));
            Segment(centre, across, branchAt, q, width * 0.7f, dark);
        }
        if (stage >= 3 && Rand(30) > 0.45f)
        {
            var c = new Vector2(Rand(31) * 0.6f - 0.3f, Rand(32) * 0.6f - 0.3f);
            float r = 0.07f + 0.06f * Rand(33);
            var spall = new Color(0.2f, 0.19f, 0.18f);
            Quad(Point(centre, across, c + new Vector2(-r, -r * 0.7f)), Point(centre, across, c + new Vector2(r * 0.8f, -r)),
                Point(centre, across, c + new Vector2(r, r * 0.6f)), Point(centre, across, c + new Vector2(-r * 0.6f, r)), spall);
        }
    }

    private static Vector3 Point(Vector3 centre, Vector3 across, Vector2 p) => (centre + across * p.X + Vector3.Up * p.Y) * Bs;

    private void Segment(Vector3 centre, Vector3 across, Vector2 a, Vector2 b, float width, Color c)
    {
        var d = (b - a).Normalized();
        var side = new Vector2(-d.Y, d.X) * width;
        Quad(Point(centre, across, a - side), Point(centre, across, b - side * 0.6f), Point(centre, across, b + side * 0.6f), Point(centre, across, a + side), c);
    }

    private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color colour)
    {
        _cracks.SurfaceSetColor(colour);
        _cracks.SurfaceAddVertex(a);
        _cracks.SurfaceAddVertex(b);
        _cracks.SurfaceAddVertex(c);
        _cracks.SurfaceAddVertex(a);
        _cracks.SurfaceAddVertex(c);
        _cracks.SurfaceAddVertex(d);
    }

    /// <summary>Dust trickling off the top of the walls, gates and towers you can see that are three quarters gone.</summary>
    private void Trickle(float delta)
    {
        _trickle += delta;
        if (_trickle < 0.3f) return;
        _trickle = 0f;
        int n = 0;
        foreach (var b in _sim.Buildings.All)
        {
            if (!b.Def.IsRampart || !b.Active || StageOf(b) < 3 || n >= 24) continue;
            if (!(_fog.Sees(b.X, b.Z) || _fog.Sees(b.MaxX, b.MaxZ))) continue;
            n++;
            int x = _rng.RandiRange(b.X, b.MaxX), z = _rng.RandiRange(b.Z, b.MaxZ);
            int top = Rts.Sim.Units.Walk.GroundLevel(_sim.World, x, z);
            if (top < 0) continue;
            var dust = ChipOf(b.Shape.Blocks.Count > 0 ? b.Shape.Blocks[^1].Block : BlockType.Stone).Lerp(new Color(0.75f, 0.7f, 0.6f), 0.6f);
            Add(new Bit
            {
                At = new Vector3(x + _rng.RandfRange(0.1f, 0.9f), top - 0.2f, z + _rng.RandfRange(0.1f, 0.9f)),
                Velocity = new Vector3(_rng.RandfRange(-0.2f, 0.2f), -0.6f, _rng.RandfRange(-0.2f, 0.2f)),
                Life = 1.6f, Size = 0.3f, Grow = 1.2f, Colour = new Color(dust.R, dust.G, dust.B, 0.4f),
            });
            if (_rng.Randf() < 0.35f)
                Add(new Bit
                {
                    At = new Vector3(x + _rng.RandfRange(0.1f, 0.9f), top, z + _rng.RandfRange(0.1f, 0.9f)),
                    Velocity = new Vector3(_rng.RandfRange(-0.6f, 0.6f), 0.5f, _rng.RandfRange(-0.6f, 0.6f)),
                    Spin = new Vector3(5, 3, 7), Life = 1.2f, Size = 0.1f, Colour = ChipOf(b.Shape.Blocks[^1].Block), Falls = true,
                });
        }
    }

    // --- Boiling oil ---------------------------------------------------------------------------

    private static readonly Color Iron = new(0.16f, 0.15f, 0.15f), Oil = new(0.09f, 0.06f, 0.03f),
        HotOil = new(0.75f, 0.38f, 0.08f), Steam = new(0.88f, 0.88f, 0.86f), Soot = new(0.12f, 0.11f, 0.1f);

    private void DrawOil()
    {
        var combat = _sim.Combat;
        float tps = Simulation.TicksPerSecond, now = (float)Time.GetTicksMsec() / 1000f;
        long tick = _sim.Tick;
        var rules = _sim.Content.Combat.Oil;
        foreach (var p in combat.OilPours)
        {
            if (!_fog.Sees(p.FromX, p.FromZ) && !_fog.Sees(p.X, p.Z)) continue;
            float t = 1f - Math.Clamp((p.Lands - tick) / (float)rules.WindupTicks, 0f, 1f);
            var target = new Vector3(p.X + 0.5f, p.Y, p.Z + 0.5f);
            var from = new Vector3(p.FromX + 0.5f, p.FromY + 0.35f, p.FromZ + 0.5f);
            var dir = new Vector3(target.X - from.X, 0, target.Z - from.Z);
            dir = dir.LengthSquared() < 0.01f ? Vector3.Forward : dir.Normalized();
            var pot = from + dir * 0.42f;
            // The pot tips over the edge as it is poured: up to a little past a quarter turn.
            var axis = new Vector3(dir.Z, 0, -dir.X);
            var basis = new Basis(axis, -t * 1.9f);
            _drawn.Add((new Transform3D(basis.Scaled(new Vector3(0.5f, 0.42f, 0.5f)), pot * Bs), Iron));
            _drawn.Add((new Transform3D(basis.Scaled(new Vector3(0.58f, 0.07f, 0.58f)), (pot + basis * new Vector3(0, 0.22f, 0)) * Bs), Iron * 1.4f));
            // Fire under it, and the steam off the top.
            _glowing.Add((new Transform3D(Basis.Identity.Scaled(Vector3.One * (0.22f + 0.05f * MathF.Sin(now * 17f))), (from + dir * 0.2f + Vector3.Down * 0.1f) * Bs), new Color(1f, 0.5f, 0.15f, 0.9f)));
            for (int k = 0; k < 3; k++)
            {
                float a = (now * 0.8f + k / 3f) % 1f;
                _drawn.Add((new Transform3D(Basis.Identity.Scaled(Vector3.One * (0.2f + 0.3f * a)), (pot + new Vector3(0.1f * k - 0.1f, 0.3f + a * 1.1f, 0)) * Bs), new Color(Steam.R, Steam.G, Steam.B, 0.35f * (1f - a))));
            }
            if (t < 0.45f) continue;
            // The stream from the lip to the ground, dark with a glow in it.
            var lip = pot + dir * 0.3f + Vector3.Up * 0.1f;
            float pour = (t - 0.45f) / 0.55f;
            int blobs = 14;
            for (int k = 0; k < blobs; k++)
            {
                float s = (k / (float)blobs + now * 2.5f) % 1f;
                if (s > pour + 0.15f) continue;
                var at = lip.Lerp(target, s) + Vector3.Up * (0.6f * s * (1f - s));
                at.Y = Mathf.Lerp(lip.Y, target.Y + 0.1f, s * s);
                float size = 0.16f + 0.06f * MathF.Sin(k * 1.7f + now * 9f);
                _drawn.Add((new Transform3D(Basis.Identity.Scaled(new Vector3(size, size * 1.8f, size)), at * Bs), new Color(Oil.R, Oil.G, Oil.B, 0.92f)));
                if (k % 3 == 0) _glowing.Add((new Transform3D(Basis.Identity.Scaled(Vector3.One * size * 0.7f), at * Bs), new Color(HotOil.R, HotOil.G, HotOil.B, 0.55f)));
            }
        }
        var lit = new List<(float D, Vector3 At, float Seed)>();
        var focus = _rig.GlobalPosition;
        foreach (var p in combat.OilPools)
        {
            if (!_fog.Sees(p.X, p.Z)) continue;
            float age = (tick - p.Landed) / tps, left = p.Left / tps;
            float fade = Math.Clamp(left / 1f, 0f, 1f);
            int r = rules.Radius;
            var mid = new Vector3(p.X + 0.5f, p.Y, p.Z + 0.5f);
            uint seed = Hash(p.X, p.Y, p.Z, (int)p.Landed);
            // The pool: dark, glossy slabs over the patch, rough at the edge.
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                int gy = Walk.GroundLevel(_sim.World, p.X + dx, p.Z + dz);
                if (gy < 0 || Math.Abs(gy - p.Y) > 1) continue;
                uint h = Hash(p.X + dx, gy, p.Z + dz, 3);
                bool edge = Math.Abs(dx) == r || Math.Abs(dz) == r;
                float sx = edge ? 0.7f + (h % 30) / 100f : 1.02f, sz = edge ? 0.7f + (h / 30 % 30) / 100f : 1.02f;
                var at = new Vector3(p.X + dx + 0.5f + (edge ? -dx * (1f - sx) * 0.5f : 0), gy + 0.1f, p.Z + dz + 0.5f + (edge ? -dz * (1f - sz) * 0.5f : 0));
                _drawn.Add((new Transform3D(Basis.Identity.Scaled(new Vector3(sx, 0.12f, sz)), at * Bs), new Color(Oil.R, Oil.G, Oil.B, 0.92f * Math.Min(1f, fade + 0.3f))));
                if (!p.Burning) continue;
                // Flames off it: four a column, each licking up and dying away on its own beat, a bright core in a glow.
                for (int k = 0; k < 4; k++)
                {
                    uint f = Hash(p.X + dx, k, p.Z + dz, 11);
                    float phase = (now * (1.4f + (f % 7) * 0.15f) + (f % 100) / 100f) % 1f;
                    float height = (0.9f + (f % 50) / 60f) * fade;
                    var fat = new Vector3(p.X + dx + 0.15f + (f % 70) / 100f, gy + 0.15f + phase * height, p.Z + dz + 0.15f + (f / 70 % 70) / 100f);
                    float size = (0.75f - 0.5f * phase) * fade;
                    if (size <= 0.02f) continue;
                    var core = phase < 0.35f ? new Color(1f, 0.86f, 0.4f, 0.95f) : new Color(1f, 0.5f, 0.12f, 0.9f * (1f - phase) + 0.1f);
                    var spin = new Basis(Vector3.Up, (f % 628) / 100f + now * 0.7f);
                    _drawn.Add((new Transform3D(spin.Scaled(new Vector3(size * 0.6f, size * 1.4f, size * 0.6f)), fat * Bs), core));
                    _glowing.Add((new Transform3D(spin.Scaled(new Vector3(size * 1.2f, size * 2f, size * 1.2f)), fat * Bs), new Color(1f, 0.45f, 0.1f, 0.35f * (1f - phase))));
                }
            }
            // Black smoke over a burning pool, or steam where the rain kept it from catching; a splash as it lands.
            int puffs = p.Burning ? 7 : 5;
            for (int k = 0; k < puffs; k++)
            {
                float a = (now * 0.35f + k / (float)puffs + (seed % 100) / 100f) % 1f;
                var at = mid + new Vector3(MathF.Sin(k * 2.3f + seed) * 0.6f, 0.5f + a * 3.2f, MathF.Cos(k * 1.9f + seed) * 0.6f) + new Vector3(a * 0.6f, 0, a * 0.3f);
                var c = p.Burning ? Soot : Steam;
                _drawn.Add((new Transform3D(Basis.Identity.Scaled(Vector3.One * (0.5f + 0.9f * a)), at * Bs), new Color(c.R, c.G, c.B, (p.Burning ? 0.55f : 0.4f) * (1f - a) * fade)));
            }
            if (age < 0.5f)
                for (int k = 0; k < 12; k++)
                {
                    float ang = k * MathF.Tau / 12f + (seed % 10);
                    float s = age / 0.5f;
                    var at = mid + new Vector3(MathF.Cos(ang) * (0.4f + 1.4f * s), 0.15f + 0.9f * s * (1f - s), MathF.Sin(ang) * (0.4f + 1.4f * s));
                    _drawn.Add((new Transform3D(Basis.Identity.Scaled(Vector3.One * 0.14f * (1f - s * 0.5f)), at * Bs), new Color(Oil.R, Oil.G, Oil.B, 1f - s)));
                }
            if (p.Burning) lit.Add((mid.DistanceSquaredTo(focus / Bs), mid, (seed % 100) / 100f));
        }
        lit.Sort((a, b) => a.D.CompareTo(b.D));
        for (int k = 0; k < _lights.Count; k++)
        {
            var l = _lights[k];
            l.Visible = k < lit.Count;
            if (!l.Visible) continue;
            l.Position = (lit[k].At + Vector3.Up * 0.8f) * Bs;
            l.LightEnergy = 1.6f + 0.35f * MathF.Sin(now * 13f + lit[k].Seed * 40f) + 0.2f * MathF.Sin(now * 7.1f);
        }
    }
}
