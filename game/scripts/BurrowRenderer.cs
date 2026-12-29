using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// The earth a burrower moves (see <c>MonsterSystem.Burrows.cs</c>), in lumps of soil and pieces of turf:
/// - a hole, dirt flung back out of it by its claws and a rim heaped up round it as one digs itself in, slumping shut after;
/// - the turf shouldered aside in a furrow round the back of one going along under it, a few clods tossed off the front;
/// - the trail of broken ground left over its way, settling over <see cref="MonsterSystem.ChurnSeconds"/>;
/// - and where one comes up, the turf peeled back in slabs round the hole, a rim of soil, and clods thrown high that come
///   down, hop and lie.
///
/// The bodies in the ground are <see cref="UnitRenderer.Grubs"/>; one too far off to be drawn in its pieces has a plain
/// heaving mound over it instead. The dust and the shaking of the ground are <c>CombatRenderer.Burrows.cs</c>'s, from
/// <see cref="Eruptions"/>. Only what you see is drawn, and the heads you see, hear or feel. Look only: it reads the core
/// and changes nothing.
/// </summary>
public partial class BurrowRenderer : Node3D
{
    private const int FloatsPerInstance = 16; // 12 transform + 4 colour
    private const int MostClods = 700;
    /// <summary>How long (seconds) the ground lies broken where one came up, and round a hole that has fallen shut.</summary>
    public const float BrokenSeconds = 9.5f;
    private const float Gravity = 9.8f;

    private static readonly Color Earth = new(0.54f, 0.39f, 0.25f);
    private static readonly Color EarthPale = new(0.62f, 0.48f, 0.33f), Pit = new(0.05f, 0.035f, 0.025f);

    // Colours are picked as on screen and turned linear for lighting, like the ground's (TerrainMaterials.cs).
    private const string ShaderCode = @"
shader_type spatial;
render_mode cull_back, specular_disabled;
vec3 linear_of(vec3 c) { return mix(c, c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878), 0.85); }
void fragment() {
    ALBEDO = linear_of(COLOR.rgb);
    ROUGHNESS = 1.0;
}
";

    /// <summary>
    /// Ground broken open by one coming up: where (metres), how long ago (seconds), how hard (1 a burst, less for one driven
    /// up, least for one that crept out), and a number to scatter its pieces by.
    /// </summary>
    public readonly record struct Eruption(Vector3 At, float Since, float Power, uint Seed);

    /// <summary>A clod in the air or lying where it fell.</summary>
    private struct Clod
    {
        public Vector3 At, Speed;
        public float Size, Flat, Turn, Spin, Yaw, Age, Life;
        public Color Colour;
        public Color? Turf;
        public bool Lies;
        public byte Hops;
    }

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private Batch _lumps = null!, _slabs = null!;
    private float _time;
    private uint _dice = 0x9E3779B9u;

    private readonly List<Clod> _clods = new();
    private readonly List<Eruption> _eruptions = new();
    // Ones that came up which the core keeps no note of (in the lab, or creeping out at their own pit): whose, where, when, how hard.
    private readonly List<(int Id, Vector3 At, float Born, float Power)> _own = new();
    // Holes being dug (whose, where, how far, when last seen) and holes that have fallen shut (where, when).
    private readonly Dictionary<int, (Vector3 Hole, float Far, float Yaw, float Seen)> _holes = new();
    private readonly List<(Vector3 At, float Born, uint Seed)> _shut = new();
    private readonly HashSet<(int, int, long)> _sprayed = new();
    private readonly List<int> _done = new();
    private float _spill, _toss;
    private int _digThrows, _ploughed, _mostPloughed, _peeled, _mostPeeled, _thrown;

    /// <summary>One shape, drawn many times.</summary>
    private sealed class Batch
    {
        public readonly MultiMesh Mesh;
        private float[] _buffer = Array.Empty<float>();
        public int Count;

        public Batch(Mesh shape) => Mesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = shape };

        public void Add(Vector3 at, Vector3 x, Vector3 y, Vector3 z, Color col)
        {
            int need = (Count + 1) * FloatsPerInstance;
            if (_buffer.Length < need) Array.Resize(ref _buffer, Math.Max(need, _buffer.Length * 2));
            int o = Count * FloatsPerInstance;
            _buffer[o + 0] = x.X; _buffer[o + 1] = y.X; _buffer[o + 2] = z.X; _buffer[o + 3] = at.X;
            _buffer[o + 4] = x.Y; _buffer[o + 5] = y.Y; _buffer[o + 6] = z.Y; _buffer[o + 7] = at.Y;
            _buffer[o + 8] = x.Z; _buffer[o + 9] = y.Z; _buffer[o + 10] = z.Z; _buffer[o + 11] = at.Z;
            _buffer[o + 12] = col.R; _buffer[o + 13] = col.G; _buffer[o + 14] = col.B; _buffer[o + 15] = 1f;
            Count++;
        }

        public void Send()
        {
            if (Mesh.InstanceCount < Count || Mesh.InstanceCount > Math.Max(64, Count * 4)) Mesh.InstanceCount = Math.Max(64, Count * 2);
            if (_buffer.Length != Mesh.InstanceCount * FloatsPerInstance) Array.Resize(ref _buffer, Mesh.InstanceCount * FloatsPerInstance);
            Mesh.VisibleInstanceCount = Count;
            if (Count > 0) Mesh.Buffer = _buffer;
        }
    }

    /// <summary>The bodies in the ground.</summary>
    public UnitRenderer? Units { get; set; }

    /// <summary>Where burrowers have come up and the ground still lies broken.</summary>
    public IReadOnlyList<Eruption> Eruptions => _eruptions;

    public void Init(Simulation sim, FogOfWar fog)
    {
        _sim = sim;
        _fog = fog;
        var worldBox = new Aabb(new Vector3(-8, -8, -8),
            new Vector3(sim.World.SizeX + 16, sim.World.SizeY + 16, sim.World.SizeZ + 16) * ChunkMesher.BlockSize);
        var material = new ShaderMaterial { Shader = new Shader { Code = ShaderCode } };
        (_lumps, _slabs) = (new Batch(Lump()), new Batch(Slab()));
        foreach (var batch in new[] { _lumps, _slabs }) AddChild(new MultiMeshInstance3D { Multimesh = batch.Mesh, MaterialOverride = material, CustomAabb = worldBox });
    }

    /// <summary>A rough lump about a metre across: twenty facets, no two of a shade.</summary>
    private static ArrayMesh Lump()
    {
        const float G = 1.618034f;
        var corners = new Vector3[]
        {
            new(-1, G, 0), new(1, G, 0), new(-1, -G, 0), new(1, -G, 0), new(0, -1, G), new(0, 1, G), new(0, -1, -G), new(0, 1, -G), new(G, 0, -1), new(G, 0, 1), new(-G, 0, -1), new(-G, 0, 1),
        };
        for (int i = 0; i < corners.Length; i++)
        {
            uint h = Hash(i, 71);
            corners[i] = corners[i].Normalized() * (0.4f + 0.17f * ((h & 0xFF) / 255f));
        }
        int[] faces =
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        var tris = new Vector3[faces.Length];
        for (int k = 0; k < faces.Length; k++) tris[k] = corners[faces[k]];
        return Faceted(tris, 0.18f);
    }

    /// <summary>A flat piece about a metre across and as thick as it is tall: seven uneven sides, broken off a little under its edge.</summary>
    private static ArrayMesh Slab()
    {
        const int Sides = 7;
        var (top, low) = (new Vector3[Sides], new Vector3[Sides]);
        for (int i = 0; i < Sides; i++)
        {
            uint h = Hash(i, 173);
            float a = (i + 0.5f * ((h & 0xFF) / 255f)) * Mathf.Tau / Sides, r = 0.42f + 0.15f * (((h >> 8) & 0xFF) / 255f);
            var way = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            (top[i], low[i]) = (way * r + Vector3.Up * 0.5f, way * (r * (0.78f + 0.16f * (((h >> 16) & 0xFF) / 255f))) + Vector3.Down * 0.5f);
        }
        var tris = new List<Vector3>();
        for (int i = 0; i < Sides; i++)
        {
            int n = (i + 1) % Sides;
            tris.AddRange(new[] { Vector3.Up * 0.5f, top[i], top[n], Vector3.Down * 0.5f, low[i], low[n], top[i], top[n], low[n], top[i], low[n], low[i] });
        }
        return Faceted(tris.ToArray(), 0.07f);
    }

    /// <summary>A mesh of flat facets round the origin, each up to <paramref name="uneven"/> darker than the rest.</summary>
    private static ArrayMesh Faceted(Vector3[] tris, float uneven)
    {
        var (normals, colours) = (new Vector3[tris.Length], new Color[tris.Length]);
        for (int f = 0; f < tris.Length; f += 3)
        {
            var (a, b, c) = (tris[f], tris[f + 1], tris[f + 2]);
            var n = (b - a).Cross(c - a).Normalized();
            if (n.Dot(a + b + c) < 0f) n = -n;
            else (tris[f + 1], tris[f + 2]) = (c, b); // seen from outside they go round clockwise
            float shade = 1f - uneven * (MathF.Abs(n.Y) > 0.99f ? 0f : (Hash(f, 5) & 0xFF) / 255f); // a flat top is all of a shade
            normals[f] = normals[f + 1] = normals[f + 2] = n;
            colours[f] = colours[f + 1] = colours[f + 2] = new Color(shade, shade, shade);
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        (arrays[(int)Mesh.ArrayType.Vertex], arrays[(int)Mesh.ArrayType.Normal], arrays[(int)Mesh.ArrayType.Color]) = (tris, normals, colours);
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>
    /// For scripted tests: lumps and pieces of turf drawn now, dirt flung out of holes and clods thrown up in bursts so far,
    /// and the most lumps shouldered aside by those under the turf and slabs peeled back round where they came up in one frame.
    /// </summary>
    public string DescribeEarth() => $"burrow_clods={_lumps.Count + _slabs.Count} dirt_flung={_digThrows} burst_clods={_thrown} turf_ploughed={_mostPloughed} turf_slabs={_mostPeeled}";

    public void UpdateFrame(float delta, float alpha)
    {
        _time += delta;
        _lumps.Count = _slabs.Count = _ploughed = _peeled = 0;
        FindEruptions(alpha);

        Trails(alpha);
        Heads(alpha);
        if (Units != null)
            foreach (var g in Units.Grubs)
            {
                if (g.At == DetailedUnits.Grubbing.Digging) Digging(in g, delta);
                else if (g.At == DetailedUnits.Grubbing.Under) Plough(in g, delta);
            }
        Holes();
        foreach (var e in _eruptions) Broken(in e);
        Fly(delta);
        _mostPloughed = Math.Max(_mostPloughed, _ploughed);
        _mostPeeled = Math.Max(_mostPeeled, _peeled);
        _lumps.Send();
        _slabs.Send();
    }

    // ---- coming up ---------------------------------------------------------------------------------------------------

    private void FindEruptions(float alpha)
    {
        float bs = ChunkMesher.BlockSize, now = _sim.Tick - 1 + alpha;
        _eruptions.Clear();
        foreach (var (x, y, z, tick, burst) in _sim.Monsters.Ups)
        {
            float t = (now - tick) / Simulation.TicksPerSecond;
            if (t > BrokenSeconds || !_fog.Sees(x, z)) continue;
            var e = new Eruption(new Vector3(x + 0.5f, y, z + 0.5f) * bs, Math.Max(0f, t), burst ? 1f : 0.6f, Hash(x * 31 + (int)tick, z));
            _eruptions.Add(e);
            if (t < 0.5f && _sprayed.Add((x, z, tick))) Spray(in e);
        }
        if (Units != null)
            foreach (var g in Units.Grubs)
            {
                if (g.At != DetailedUnits.Grubbing.Rising || (g.Id >= 0 && g.Rose != DetailedUnits.Emerge.Crept) || _own.Exists(o => o.Id == g.Id && _time - o.Born < 3f)) continue;
                _own.Add((g.Id, g.Hole, _time - g.Far, g.Rose switch { DetailedUnits.Emerge.Burst => 1f, DetailedUnits.Emerge.Driven => 0.6f, _ => 0.3f }));
                Spray(new Eruption(g.Hole, g.Far, _own[^1].Power, Hash(g.Id, (int)(_time * 20f))));
            }
        _own.RemoveAll(o => _time - o.Born > BrokenSeconds);
        foreach (var (id, at, born, power) in _own) _eruptions.Add(new Eruption(at, _time - born, power, Hash(id, (int)(born * 10f))));
    }

    /// <summary>Clods and pieces of turf thrown up as the ground breaks open.</summary>
    private void Spray(in Eruption e)
    {
        var turf = TurfRound(e.At, out var soil);
        int n = (int)(44 * e.Power);
        for (int k = 0; k < n; k++)
        {
            float a = Roll() * Mathf.Tau, out_ = (0.5f + 2.3f * Roll() * Roll()) * Mathf.Sqrt(e.Power), up = (2.6f + 4.6f * Roll()) * Mathf.Sqrt(e.Power);
            var way = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            bool piece = Roll() < 0.22f;
            float size = piece ? 0.16f + 0.14f * Roll() : 0.07f + 0.17f * Roll() * Roll();
            Throw(e.At + way * (0.35f * Roll()) + Vector3.Up * 0.05f, way * out_ + Vector3.Up * up, size, Of(soil, Roll()), 3.5f + 4f * Roll(), piece ? turf : null);
        }
        _thrown += n;
    }

    /// <summary>The ground where one came up: turf peeled back round it in slabs, soil heaped behind them.</summary>
    private void Broken(in Eruption e)
    {
        var turf = TurfRound(e.At, out var soil);
        float left = 1f - Smooth(Part(e.Since, BrokenSeconds - 2.5f, BrokenSeconds)), size = 0.45f + 0.55f * e.Power;
        if (left <= 0f) return;
        int slabs = e.Power > 0.5f ? 15 : 8;
        for (int k = 0; k < slabs; k++)
        {
            float r = Of01(e.Seed, k), r1 = Of01(e.Seed, 40 + k), r2 = Of01(e.Seed, 80 + k), a = (k + 0.6f * r) * Mathf.Tau / slabs;
            var way = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            float longer = (0.22f + 0.2f * r1) * size, wide = (0.22f + 0.2f * r2) * size;
            // Hinged at its outer edge: thrown open past upright, falling back a little, and sinking down in the end.
            float open = Part(e.Since, 0.015f * k, 0.09f + 0.015f * k), over = Part(e.Since, 0.1f, 0.55f);
            float tilt = Mathf.DegToRad(Mathf.Lerp(8f, 88f + 22f * r1, 1f - (1f - open) * (1f - open)) - (58f + 28f * r2) * Smooth(over)) * (0.25f + 0.75f * left);
            var hinge = e.At + way * ((0.4f + 0.24f * r) * size + 0.5f * longer);
            hinge.Y = GroundUnder(hinge);
            var along = -way * Mathf.Cos(tilt) + Vector3.Up * Mathf.Sin(tilt);
            var side = way.Cross(Vector3.Up);
            var face = side.Cross(along).Normalized();
            if (face.Y < 0f && tilt < Mathf.Pi / 2f) face = -face;
            var at = hinge + along * (longer * 0.5f) - Vector3.Up * (0.3f * (1f - left) * longer);
            Piece(at, side * wide, face * (0.1f * size), along * (longer * 1.15f), turf, Of(soil, r));
            _peeled++;
        }
        Rim(e.At, 0.5f * size, Part(e.Since, 0f, 0.12f), left, soil, e.Seed + 7, 24, 0.2f * size);
    }

    /// <summary>Soil heaped in a ring <paramref name="radius"/> metres from <paramref name="at"/>, <paramref name="grown"/> (0..1) up and <paramref name="left"/> (1..0) of it there still.</summary>
    private void Rim(Vector3 at, float radius, float grown, float left, Color soil, uint seed, int n, float most, float gap = 0f, float gapWay = 0f)
    {
        for (int k = 0; k < n; k++)
        {
            float r = Of01(seed, 200 + k), r1 = Of01(seed, 240 + k), a = (k + 0.7f * r) * Mathf.Tau / n;
            float size = most * (0.5f + 0.7f * r1) * Smooth(Part(grown, 0.35f * r, 0.6f + 0.4f * r)) * (0.35f + 0.65f * left);
            if (gap > 0f && MathF.Abs(Mathf.Wrap(a - gapWay, -Mathf.Pi, Mathf.Pi)) < gap) size *= 0.45f; // where its body lies over it
            if (size < 0.012f) continue;
            var p = at + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (radius * (0.85f + 0.5f * r));
            p.Y = GroundUnder(p) + size * (0.22f - 0.6f * (1f - left));
            Add(p, size * 1.25f, 0.8f, a + r * 3f, 0.5f * (r1 - 0.5f), Of(soil, r1));
        }
    }

    // ---- going down --------------------------------------------------------------------------------------------------

    private void Digging(in DetailedUnits.Burrowing g, float delta)
    {
        _holes[g.Id] = (g.Hole, g.Far, g.Yaw, _time);
        if (g.Far < 0.17f || g.Far > 0.97f) return;
        // Its claws throw the dirt back past it, more while it heaves than while it gets its breath.
        _spill += delta * (g.Pace > 0.12f ? 46f : 11f);
        _spill = Math.Min(_spill, 9f);
        var ahead = new Vector3(Mathf.Sin(g.Yaw), 0f, Mathf.Cos(g.Yaw));
        var side = new Vector3(ahead.Z, 0f, -ahead.X);
        var turf = Turf(g.Hole, out var soil);
        for (; _spill >= 1f; _spill -= 1f)
        {
            float s = Roll() < 0.5f ? -1f : 1f, r = Roll(), r1 = Roll();
            var way = side * (s * (0.55f + 0.9f * r)) - ahead * (0.35f + 1.3f * r1) + Vector3.Up * (1.7f + 1.9f * Roll());
            bool piece = g.Far < 0.4f && Roll() < 0.25f;
            Throw(g.Hole + side * (s * 0.3f) + ahead * (0.25f * (Roll() - 0.3f)) + Vector3.Up * 0.08f, way, piece ? 0.15f + 0.1f * Roll() : 0.05f + 0.12f * Roll() * Roll(), Of(soil, Roll()), 2f + 2.5f * Roll(), piece ? turf : null);
            _digThrows++;
        }
    }

    /// <summary>The holes being dug, and those that have fallen shut.</summary>
    private void Holes()
    {
        _done.Clear();
        foreach (var (id, h) in _holes)
        {
            uint seed = Hash(id, 977);
            Turf(h.Hole, out var soil);
            if (_time - h.Seen > 0.02f)
            {
                _done.Add(id);
                if (h.Far > 0.6f) _shut.Add((h.Hole, _time, seed));
                continue;
            }
            float grown = Part(h.Far, 0.17f, 0.8f);
            Mouth(h.Hole, Smooth(Part(h.Far, 0.16f, 0.24f)));
            Rim(h.Hole, 0.5f, grown, 1f, soil, seed, 27, 0.23f, 0.55f, Mathf.Atan2(-Mathf.Cos(h.Yaw), -Mathf.Sin(h.Yaw)));
        }
        foreach (int id in _done) _holes.Remove(id);
        _shut.RemoveAll(s => _time - s.Born > BrokenSeconds);
        foreach (var (at, born, seed) in _shut)
        {
            float t = _time - born;
            Turf(at, out var soil);
            Mouth(at, 1f - Smooth(Part(t, 0f, 0.6f)));
            // The rim runs back into it, and lies over it.
            Rim(at, Mathf.Lerp(0.5f, 0.34f, Smooth(Part(t, 0f, 0.7f))), 1f, 1f - 0.4f * Smooth(Part(t, 0f, 0.8f)) - 0.6f * Smooth(Part(t, BrokenSeconds - 4f, BrokenSeconds)), soil, seed, 27, 0.23f);
            Rim(at, 0.14f, Part(t, 0.1f, 0.7f), 1f - Smooth(Part(t, BrokenSeconds - 4f, BrokenSeconds)), soil, seed + 3, 8, 0.24f);
        }
    }

    /// <summary>The dark mouth of a hole.</summary>
    private void Mouth(Vector3 at, float open)
    {
        if (open <= 0.02f) return;
        at.Y = GroundUnder(at) + 0.015f;
        _slabs.Add(at, Vector3.Right * (1.02f * open), Vector3.Up * 0.03f, Vector3.Back * (1.02f * open), Pit);
    }

    // ---- under the turf ----------------------------------------------------------------------------------------------

    /// <summary>How far apart (metres) the lumps of a furrow lie.</summary>
    private const float Furrow = 0.24f;

    /// <summary>
    /// The turf over one going along just under it, shouldered up and out to either side: lumps that lie where they are in
    /// the ground, rising as its body comes by under them and sinking back behind it.
    /// </summary>
    private void Plough(in DetailedUnits.Burrowing g, float delta)
    {
        var b = g.Body;
        if (b.Length < 2) return;
        var ahead = new Vector3(Mathf.Sin(g.Yaw), 0f, Mathf.Cos(g.Yaw));
        var nose = b[0] + ahead * 0.34f;
        float shallow = 1f - Part(GroundUnder(b[1]) - b[1].Y, 0.4f, 1.15f);
        if (shallow <= 0f) return;
        float x0 = nose.X, x1 = nose.X, z0 = nose.Z, z1 = nose.Z;
        foreach (var p in b) (x0, x1, z0, z1) = (Math.Min(x0, p.X), Math.Max(x1, p.X), Math.Min(z0, p.Z), Math.Max(z1, p.Z));
        const float Far = 0.66f;
        var turf = Turf(b[0], out var soil);
        for (int cx = Mathf.FloorToInt((x0 - Far) / Furrow); cx <= Mathf.FloorToInt((x1 + Far) / Furrow); cx++)
            for (int cz = Mathf.FloorToInt((z0 - Far) / Furrow); cz <= Mathf.FloorToInt((z1 + Far) / Furrow); cz++)
            {
                uint h = Hash(cx * 7919, cz);
                float r = (h & 0xFF) / 255f, r1 = ((h >> 8) & 0xFF) / 255f, r2 = ((h >> 16) & 0xFF) / 255f;
                var p = new Vector3((cx + 0.15f + 0.7f * r) * Furrow, 0f, (cz + 0.15f + 0.7f * r1) * Furrow);
                // How far it is from the body, which way, and how far back along it.
                float near = Far, back = 0f;
                var from = Vector3.Zero;
                for (int i = 0; i < b.Length; i++)
                {
                    var (q0, q1) = (i == 0 ? nose : b[i - 1], b[i]);
                    float dx = q1.X - q0.X, dz = q1.Z - q0.Z, len = dx * dx + dz * dz;
                    float u = len > 1e-6f ? Math.Clamp(((p.X - q0.X) * dx + (p.Z - q0.Z) * dz) / len, 0f, 1f) : 0f;
                    var off = new Vector3(p.X - q0.X - dx * u, 0f, p.Z - q0.Z - dz * u);
                    float d = off.Length();
                    if (d < near) (near, back, from) = (d, (i + u) / b.Length, off);
                }
                if (near >= Far) continue;
                // Highest just beside it, wider behind its head than before it; hardly any over its back, where the rocks are.
                float beside = near / (0.3f + 0.1f * Part(back, 0f, 0.4f)), up = beside < 1f ? Mathf.Lerp(0.35f, 1f, Smooth(beside)) : 1f - Smooth(Part(beside, 1f, 1.85f));
                up *= shallow * Part(back, 0f, 0.12f) * (1f - 0.45f * Part(back, 0.65f, 1f));
                float size = (0.13f + 0.15f * r2) * up;
                if (size < 0.03f) continue;
                var out_ = near > 0.01f ? from / near : ahead;
                p += out_ * (0.1f * up);
                p.Y = GroundUnder(p) + size * 0.28f + 0.05f * up + 0.012f * up * Mathf.Sin(_time * 19f + (h & 31));
                bool piece = r2 > 0.55f;
                // Turf lies tipped away from it, its grass up.
                var side = out_.Cross(Vector3.Up);
                float tip = 0.75f * up;
                var y = Vector3.Up * Mathf.Cos(tip) + out_ * Mathf.Sin(tip);
                var z = side.Cross(y);
                if (r > 0.5f) (side, z) = (side * 0.8f + z * 0.6f, z * 0.8f - side * 0.6f);
                if (piece) Piece(p, side * (size * 1.4f), y * (size * 0.36f), z * (size * 1.4f), turf, Of(soil, r));
                else _lumps.Add(p, side * (size * 1.05f), y * (size * 0.85f), z * (size * 1.05f), Of(soil, r));
                _ploughed++;
            }
        // Clods tossed off the front of it.
        if (g.Pace < 0.1f) return;
        _toss = Math.Min(4f, _toss + delta * 13f * shallow);
        for (; _toss >= 1f; _toss -= 1f)
        {
            var side = new Vector3(ahead.Z, 0f, -ahead.X) * (Roll() < 0.5f ? -1f : 1f);
            var at = nose - ahead * (0.5f * Roll()) + side * 0.22f;
            at.Y = GroundUnder(at) + 0.08f;
            Throw(at, side * (0.4f + 0.7f * Roll()) + ahead * (0.7f * Roll()) + Vector3.Up * (1.1f + 1.3f * Roll()), 0.05f + 0.09f * Roll(), Of(soil, Roll()), 1.6f + 1.4f * Roll(), Roll() < 0.2f ? turf : null);
        }
    }

    /// <summary>One you know of but that is not drawn in its pieces (too far off, or only heard): a mound heaving over it.</summary>
    private void Heads(float alpha)
    {
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        foreach (var d in _sim.Monsters.Delves)
        {
            if (!d.Under) continue;
            int i = u.IndexOf(d.Id);
            if (i < 0 || !_fog.Shows(i) || Drawn(d.Id)) continue;
            float x = Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), alpha), z = Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), alpha);
            float ground = Turf(_sim, x, z), heave = 0.5f + 0.5f * Mathf.Sin(_time * 7f + d.Id);
            Turf(new Vector3(x, 0f, z) * bs, out var soil);
            for (int k = 0; k < 9; k++)
            {
                float a = k * 0.79f + d.Id, rad = k == 0 ? 0f : 0.6f + 0.08f * Mathf.Sin(_time * 5f + k);
                float s = k == 0 ? 1.15f + 0.15f * heave : 0.6f + 0.1f * Mathf.Sin(_time * 9f + k);
                var at = new Vector3(x + Mathf.Cos(a) * rad, ground - s * 0.18f + (k == 0 ? 0.15f * heave : 0f), z + Mathf.Sin(a) * rad);
                Add(at * bs, s * bs, 0.7f, a, 0.25f * Mathf.Sin(_time * 5f + k), Of(soil, k * 0.37f % 1f));
            }
        }
    }

    private bool Drawn(int id)
    {
        if (Units == null) return false;
        foreach (var g in Units.Grubs)
            if (g.Id == id) return true;
        return false;
    }

    /// <summary>The trails: each column one went under left broken, soil heaped along the middle and turf to the sides, settling as it ages.</summary>
    private void Trails(float alpha)
    {
        float bs = ChunkMesher.BlockSize, now = _sim.Tick - 1 + alpha;
        foreach (var (x, z, tick) in _sim.Monsters.Churn)
        {
            if (!_fog.Sees(x, z)) continue;
            float age = (now - tick) / Simulation.TicksPerSecond, fresh = 1f - Math.Clamp(age / MonsterSystem.ChurnSeconds, 0f, 1f);
            fresh = Mathf.Sqrt(fresh) * Part(age, 0f, 0.6f);
            if (fresh <= 0.02f) continue;
            uint h = Hash(x, z);
            var middle = new Vector3(x + 0.5f, 0f, z + 0.5f) * bs;
            var turf = Turf(middle, out var soil);
            for (int k = 0; k < 8; k++)
            {
                uint r = Hash((int)h, k);
                float r0 = (r & 0xFF) / 255f, r1 = ((r >> 8) & 0xFF) / 255f, r2 = ((r >> 16) & 0xFF) / 255f;
                // Two broad and low that run into the next column's, then clods strewn on and about them, then a piece of turf or two.
                bool bed = k < 2, piece = k >= 6;
                if (!bed && (r >> 24) % 5 == 0) continue; // here and there fewer
                float reach = bed ? 0.7f : piece ? 1.7f : 1.35f, size = bed ? 0.95f + 0.45f * r2 : piece ? 0.26f + 0.24f * r2 : 0.13f + 0.36f * r2 * r2 * r2;
                size *= (0.4f + 0.6f * fresh) * bs;
                var p = middle + new Vector3(r0 - 0.5f, 0f, r1 - 0.5f) * (reach * bs);
                p.Y = GroundUnder(p) + size * (bed ? 0.01f : piece ? 0.1f : 0.26f) - 0.1f * (1f - fresh) * bs;
                Add(p, size, bed ? (0.18f + 0.1f * r2) * (0.4f + 0.6f * fresh) : piece ? 0.3f : 0.8f, r1 * 6.3f, bed ? 0f : (r2 - 0.5f) * 0.9f * fresh, bed ? soil.Darkened(0.08f * r0) : Of(soil, r0), piece ? turf : null);
            }
        }
    }

    // ---- clods in the air --------------------------------------------------------------------------------------------

    private void Throw(Vector3 at, Vector3 speed, float size, Color colour, float life, Color? turf = null)
    {
        if (_clods.Count >= MostClods) return;
        _clods.Add(new Clod { At = at, Speed = speed, Size = size, Flat = turf != null ? 0.32f : 0.85f, Colour = colour, Turf = turf, Life = life, Yaw = Roll() * 6.3f, Turn = Roll() * 6.3f, Spin = (Roll() - 0.5f) * 22f });
    }

    private void Fly(float delta)
    {
        int kept = 0;
        for (int i = 0; i < _clods.Count; i++)
        {
            var c = _clods[i];
            c.Age += delta;
            if (c.Age >= c.Life) continue;
            if (!c.Lies && delta > 0f)
            {
                c.Speed.Y -= Gravity * delta;
                c.At += c.Speed * delta;
                c.Turn += c.Spin * delta;
                float lies = GroundUnder(c.At) + 0.32f * c.Size * c.Flat;
                if (c.At.Y < lies && c.Speed.Y < 0f)
                {
                    c.At.Y = lies;
                    if (c.Hops++ == 0 && c.Speed.Y < -2.2f) (c.Speed, c.Spin) = (new Vector3(c.Speed.X * 0.45f, -0.24f * c.Speed.Y, c.Speed.Z * 0.45f), c.Spin * 0.5f);
                    else (c.Lies, c.Turn) = (true, 0.35f * Mathf.Sin(c.Turn)); // flat side down
                }
            }
            _clods[kept++] = c;
            float left = Smooth(Part(c.Life - c.Age, 0f, 0.7f));
            Add(c.At - Vector3.Up * (0.3f * c.Size * (1f - left)), c.Size * (0.3f + 0.7f * left), c.Flat, c.Yaw, c.Turn, c.Colour, c.Turf);
        }
        _clods.RemoveRange(kept, _clods.Count - kept);
    }

    // ---- what it is all made of --------------------------------------------------------------------------------------

    /// <summary>The colour of the ground at <paramref name="at"/> (metres), and of the soil under it.</summary>
    private Color Turf(Vector3 at, out Color soil)
    {
        int x = Math.Clamp(Mathf.FloorToInt(at.X / ChunkMesher.BlockSize), 0, _sim.World.SizeX - 1), z = Math.Clamp(Mathf.FloorToInt(at.Z / ChunkMesher.BlockSize), 0, _sim.World.SizeZ - 1);
        int top = GroundTop(_sim, x, z);
        var block = _sim.World.Get(x, top, z);
        soil = block switch
        {
            BlockType.Sand or BlockType.Quicksand => new Color(0.74f, 0.65f, 0.44f),
            BlockType.Stone or BlockType.Scree or BlockType.LooseRock or BlockType.IronOre or BlockType.Coal or BlockType.GoldOre => new Color(0.46f, 0.44f, 0.43f),
            _ => Earth,
        };
        // Torn off, it is seen from its dead underside as often as from above.
        return block is BlockType.Soil or BlockType.Crust ? EarthPale : ChunkMesher.ColorOf(block).Lightened(0.05f).Lerp(soil, 0.12f);
    }

    /// <summary>
    /// The turf that lay over <paramref name="at"/> before something burst up through it: a burst blows a crater, and the
    /// ground at the bottom of that is not what was torn open, so what lies round it is asked.
    /// </summary>
    private Color TurfRound(Vector3 at, out Color soil)
    {
        float bs = ChunkMesher.BlockSize;
        for (int k = 0; k < 8; k++)
        {
            var p = at + new Vector3(Mathf.Cos(k * Mathf.Pi / 4f), 0f, Mathf.Sin(k * Mathf.Pi / 4f)) * (3f * bs);
            int x = Math.Clamp(Mathf.FloorToInt(p.X / bs), 0, _sim.World.SizeX - 1), z = Math.Clamp(Mathf.FloorToInt(p.Z / bs), 0, _sim.World.SizeZ - 1);
            if (_sim.World.Get(x, GroundTop(_sim, x, z), z) is BlockType.Stone or BlockType.Soil or BlockType.Crust) continue;
            return Turf(p, out soil);
        }
        return Turf(at, out soil);
    }

    /// <summary>One of the shades <paramref name="soil"/> comes in.</summary>
    private static Color Of(Color soil, float r) => r < 0.36f ? soil.Darkened(0.26f) : r < 0.74f ? soil : soil.Lightened(0.1f);

    /// <summary>How high (metres) the ground lies at <paramref name="p"/> (metres).</summary>
    private float GroundUnder(Vector3 p) => Turf(_sim, p.X / ChunkMesher.BlockSize, p.Z / ChunkMesher.BlockSize) * ChunkMesher.BlockSize;

    /// <summary>The highest block of the ground itself in a column, whatever is built or grows on it.</summary>
    private static int GroundTop(Simulation sim, int cx, int cz)
    {
        int top = sim.World.SurfaceHeight(cx, cz);
        while (top > 0 && sim.World.Get(cx, top, cz) is var t && (!BlockInfo.IsSolid(t) || BlockInfo.IsBuilt(t) || BlockInfo.IsLeaves(t) || BlockInfo.IsTrunk(t))) top--;
        return top;
    }

    /// <summary>
    /// How high (blocks) the ground itself lies at (<paramref name="x"/>, <paramref name="z"/>), whatever is built or grows
    /// on it: what burrows goes along under that. Sloping from the middle of one column to the next, as it is drawn.
    /// </summary>
    public static float Turf(Simulation sim, float x, float z)
    {
        int x0 = Mathf.FloorToInt(x - 0.5f), z0 = Mathf.FloorToInt(z - 0.5f);
        float fx = x - 0.5f - x0, fz = z - 0.5f - z0;
        float At(int cx, int cz)
        {
            cx = Math.Clamp(cx, 0, sim.World.SizeX - 1);
            cz = Math.Clamp(cz, 0, sim.World.SizeZ - 1);
            int top = GroundTop(sim, cx, cz);
            return top + 1 + ChunkRenderer.GroundDrop(cx + 0.5f, top + 1, cz + 0.5f);
        }
        return Mathf.Lerp(Mathf.Lerp(At(x0, z0), At(x0 + 1, z0), fx), Mathf.Lerp(At(x0, z0 + 1), At(x0 + 1, z0 + 1), fx), fz);
    }

    private static float Part(float t, float from, float to) => Math.Clamp((t - from) / (to - from), 0f, 1f);
    private static float Smooth(float t) => t * t * (3f - 2f * t);
    private static float Of01(uint seed, int k) => (Hash((int)seed, k) & 0xFFFF) / 65535f;

    private float Roll()
    {
        _dice ^= _dice << 13;
        _dice ^= _dice >> 17;
        _dice ^= _dice << 5;
        return (_dice & 0xFFFFFF) / (float)0x1000000;
    }

    /// <summary>
    /// A lump of <paramref name="col"/> <paramref name="size"/> metres across and <paramref name="flat"/> of that high, turned
    /// and tilted (radians); or, with <paramref name="turf"/>, a piece of that with the soil still on its roots.
    /// </summary>
    private void Add(Vector3 at, float size, float flat, float yaw, float tilt, Color col, Color? turf = null)
    {
        var basis = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, tilt);
        var (x, y, z) = (basis.X * size, basis.Y * (size * flat), basis.Z * size);
        if (turf is { } green) Piece(at, x, y, z, green, col);
        else _lumps.Add(at, x, y, z, col);
    }

    /// <summary>A piece of turf: grass on top of the soil that came up with it.</summary>
    private void Piece(Vector3 at, Vector3 x, Vector3 y, Vector3 z, Color turf, Color soil)
    {
        _slabs.Add(at + y * 0.32f, x, y * 0.5f, z, turf);
        _slabs.Add(at - y * 0.25f, x * 0.93f, y, z * 0.93f, soil);
    }

    private static uint Hash(int a, int b)
    {
        uint h = (uint)a * 0x9E3779B1u ^ (uint)b * 0x85EBCA77u;
        h ^= h >> 15;
        h *= 0xC2B2AE3Du;
        return h ^ (h >> 13);
    }
}
