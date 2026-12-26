using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;

namespace Rts.Game;

/// <summary>
/// Draws the water a moving boat pushes aside: a bow wave curling off both sides of its bow and spreading out in a
/// V behind it, foam along its sides, and a churned trail of foam behind its stern. Each is a flat patch of foam on the
/// water that drifts outward, grows and fades. The boat's size comes from its model (boats are drawn large, see
/// <see cref="UnitModels.BoatScale"/>), so a ship throws a broad wake and a fishing boat a small one. Only a look: the
/// simulation does not know about it.
/// </summary>
public partial class WakeRenderer : Node3D
{
    private const int FloatsPerInstance = 16; // 12 transform + 4 colour

    private const string ShaderCode = @"
shader_type spatial;
render_mode blend_mix, cull_disabled, depth_draw_never, shadows_disabled;
uniform float slice_y = 100000.0;
varying float v_world_y;
void vertex() {
    v_world_y = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
}
void fragment() {
    if (v_world_y > slice_y) discard;
    // A soft patch of foam, thicker at its rim, broken up a little so it does not read as a disc.
    vec2 d = UV * 2.0 - 1.0;
    float r = length(d);
    float edge = smoothstep(1.0, 0.75, r);
    float rim = mix(0.45, 1.0, smoothstep(0.25, 0.85, r));
    float broken = 0.75 + 0.25 * sin(atan(d.y, d.x) * 5.0 + COLOR.a * 13.0);
    ALBEDO = COLOR.rgb;
    ALPHA = clamp(COLOR.a, 0.0, 1.0) * edge * rim * broken;
    ROUGHNESS = 0.6;
    SPECULAR = 0.3;
}
";

    private static readonly Color Foam = new(0.93f, 0.97f, 1f);

    /// <summary>Metres a boat moves between one puff of foam and the next.</summary>
    private const float PuffEvery = 0.3f;
    private const int MaxPuffs = 6000;

    private struct Puff
    {
        public Vector3 At, Drift;
        public float Age, Life, Size, Grow, Strength;
    }

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private ShaderMaterial _material = null!;
    private MultiMesh _mesh = null!;
    private float[] _buffer = Array.Empty<float>();
    private readonly List<Puff> _puffs = new();
    private readonly Dictionary<int, float> _travelled = new();
    private readonly Dictionary<int, Vector3> _lastAt = new();
    private readonly Dictionary<string, Aabb> _hulls = new();
    private readonly RandomNumberGenerator _random = new();

    public ShaderMaterial Material => _material;

    public void Init(Simulation sim, FogOfWar fog)
    {
        _sim = sim;
        _fog = fog;
        _random.Seed = 7;
        // Drawn after the water (also see-through), so the foam lies on it instead of under it.
        _material = new ShaderMaterial { Shader = new Shader { Code = ShaderCode }, RenderPriority = 10 };
        var worldBox = new Aabb(new Vector3(-8, -8, -8),
            new Vector3(sim.World.SizeX + 16, sim.World.SizeY + 16, sim.World.SizeZ + 16) * ChunkMesher.BlockSize);
        _mesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = new PlaneMesh { Size = Vector2.One },
        };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = _mesh, MaterialOverride = _material, CustomAabb = worldBox,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    /// <summary>The hull of a boat drawn with this model, in metres in its own space (bow towards +Z).</summary>
    private Aabb Hull(string model)
    {
        if (!_hulls.TryGetValue(model, out var box))
        {
            // The hull at the waterline, not the masts and sails above it.
            var full = UnitModels.Build(model).GetAabb();
            float deck = UnitModels.DeckHeight(model) * ChunkMesher.BlockSize;
            _hulls[model] = box = new Aabb(full.Position, full.Size with { Y = Math.Max(0.1f, deck - full.Position.Y) });
        }
        return box;
    }

    /// <summary>Puts out foam behind every moving boat you can see, and moves, grows and fades what is already out.</summary>
    public void UpdateFrame(float alpha, float delta)
    {
        var u = _sim.Units;
        var defs = _sim.Content.Units;
        float bs = ChunkMesher.BlockSize;
        for (int i = 0; i < u.Count; i++)
        {
            var def = defs[u.Def[i]];
            if (!def.IsBoat || def.Lair?.Kraken != null || !_fog.Shows(i)) continue; // a kraken draws its own wake (KrakenRenderer.cs)
            int id = u.Id[i];
            float x = Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), alpha) * bs;
            float z = Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), alpha) * bs;
            var at = new Vector3(x, u.Y[i] * bs, z);
            if (!_lastAt.TryGetValue(id, out var last) || last.DistanceSquaredTo(at) > 4f)
            {
                _lastAt[id] = at;
                continue;
            }
            _lastAt[id] = at;
            var step = new Vector2(at.X - last.X, at.Z - last.Z);
            float moved = step.Length();
            if (moved < 1e-4f) continue;
            // A boat on dry ground (the water drained away) throws no wake.
            if (_sim.Boats.FloatLevel((int)MathF.Floor(x / bs), (int)MathF.Floor(z / bs)) != u.Y[i]) continue;
            float speed = delta > 0f ? moved / delta : 0f;
            float travelled = _travelled.GetValueOrDefault(id) + moved;
            var hull = Hull(UnitModels.ForFaction(def.Model, _sim.Economy.Faction(u.Owner[i]).Id));
            var forward = step / moved;
            var side = new Vector2(forward.Y, -forward.X);
            float halfWidth = hull.Size.X / 2f, bow = hull.End.Z, stern = hull.Position.Z;
            float y = at.Y + 0.015f;
            while (travelled >= PuffEvery)
            {
                travelled -= PuffEvery;
                // Faster boats push harder: a whiter, broader wake.
                float strength = Math.Clamp(speed / 2.5f, 0.35f, 1f);
                foreach (float s in stackalloc[] { 1f, -1f })
                {
                    // The bow wave: off each side of the bow, running out and back in a V.
                    var off = forward * (bow * 0.82f) + side * (s * halfWidth * 0.35f);
                    var drift = (side * s * 0.9f - forward * 0.25f) * (0.6f + 0.6f * strength);
                    Add(at, off, drift, y, 2.2f, halfWidth * 0.3f, halfWidth * 0.9f, strength * 0.7f);
                    // Foam pushed off along the sides, from amidships to the stern.
                    float along = Mathf.Lerp(stern * 0.6f, bow * 0.4f, _random.Randf());
                    off = forward * along + side * (s * halfWidth * 1.02f);
                    drift = side * s * 0.45f * (0.5f + strength);
                    Add(at, off, drift, y, 1.4f, halfWidth * 0.25f, halfWidth * 0.5f, strength * 0.45f);
                }
                // The churned trail behind the stern.
                var trail = forward * (stern * 1.02f) + side * ((_random.Randf() - 0.5f) * halfWidth * 0.9f);
                Add(at, trail, -forward * 0.15f, y, 2.8f, halfWidth * 0.4f, halfWidth * 1.1f, strength * 0.6f);
            }
            _travelled[id] = travelled;
        }

        // Age, drift and draw what is out.
        int n = 0;
        for (int k = 0; k < _puffs.Count; k++)
        {
            var p = _puffs[k];
            p.Age += delta;
            if (p.Age >= p.Life) continue;
            float drag = Mathf.Exp(-p.Age * 0.9f);
            p.At += p.Drift * (delta * drag);
            _puffs[n++] = p;
        }
        _puffs.RemoveRange(n, _puffs.Count - n);

        int needed = Math.Max(16, _puffs.Count);
        if (_mesh.InstanceCount < needed)
        {
            int cap = 1 << (int)Math.Ceiling(Math.Log2(needed));
            _mesh.InstanceCount = cap;
            _buffer = new float[cap * FloatsPerInstance];
        }
        var b = _buffer;
        for (int k = 0; k < _puffs.Count; k++)
        {
            var p = _puffs[k];
            float t = p.Age / p.Life;
            float size = p.Size + p.Grow * Mathf.Sqrt(t);
            // Bright as it is thrown up, fading as it spreads.
            float a = p.Strength * (1f - t) * Mathf.Min(1f, p.Age * 8f);
            int o = k * FloatsPerInstance;
            b[o + 0] = size; b[o + 1] = 0; b[o + 2] = 0; b[o + 3] = p.At.X;
            b[o + 4] = 0; b[o + 5] = 1; b[o + 6] = 0; b[o + 7] = p.At.Y + k * 1e-6f;
            b[o + 8] = 0; b[o + 9] = 0; b[o + 10] = size; b[o + 11] = p.At.Z;
            b[o + 12] = Foam.R; b[o + 13] = Foam.G; b[o + 14] = Foam.B; b[o + 15] = Math.Clamp(a, 0f, 0.999f);
        }
        RenderingServer.MultimeshSetBuffer(_mesh.GetRid(), b);
        _mesh.VisibleInstanceCount = _puffs.Count;
    }

    private void Add(Vector3 at, Vector2 off, Vector2 drift, float y, float life, float size, float grow, float strength)
    {
        if (_puffs.Count >= MaxPuffs) return;
        float jitter = 0.8f + 0.4f * _random.Randf();
        _puffs.Add(new Puff
        {
            At = new Vector3(at.X + off.X, y, at.Z + off.Y),
            Drift = new Vector3(drift.X, 0, drift.Y) * jitter,
            Life = life * jitter, Size = size * jitter, Grow = grow, Strength = strength,
        });
    }
}
