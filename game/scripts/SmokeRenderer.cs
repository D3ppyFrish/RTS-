using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// Draws Clan Kage's smoke bombs (see <see cref="CombatSystem.Clouds"/>): each cloud as a heap of grey voxel puffs over
/// the ground where it was thrown, as wide as the cloud reaches, swelling as it is thrown, churning slowly, and thinning
/// out in its last seconds. A cloud shows where you can see its middle; the units in it are hidden by the rules.
/// Their shadow steps (see <see cref="CombatSystem.ShadowSteps"/>) as a swirl of dark violet puffs where the units went
/// into the shadows and where they came out, for a moment after the step, where you can see. The Fey's fairy paths (see
/// <see cref="CombatSystem.FairyPaths"/>) the same way at both rings, in pale green fey light. Their palls of darkness
/// (see <see cref="CombatSystem.Palls"/>) as a heap of near-black voxel puffs as wide as the pall reaches, where you can
/// see its middle. The Dwarves' runes of warding (see <see cref="CombatSystem.Runes"/>) as a ring of glowing golden voxels
/// on the ground as wide as the rune wards, a rune cut across its middle and sparks rising from it, where you can see it.
/// Clan Kage's caltrops (see <see cref="CombatSystem.Caltrops"/>) as little four-pointed iron spikes strewn over the ground
/// they cover, where you can see it and, under the fog of war, only when they are your side's or an ally's (the enemy
/// does not see them). Buildings cursed by Clan Kage's Curse of ruin (see <see cref="Rts.Sim.Economy.Building.Cursed"/>) as
/// glowing violet motes rising up their walls, where you can see the building. The Fey's enchanted sleeps (see
/// <see cref="CombatSystem.Sleeps"/>) as a swirl of fey light where each fell, for a moment after the casting.
/// </summary>
public partial class SmokeRenderer : Node3D
{
    private const string ShaderCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_back, shadows_disabled;
uniform float slice_y = 100000.0;
varying float v_alpha;
varying float v_shade;
varying float v_world_y;
varying float v_dark;
void vertex() {
    vec4 c = INSTANCE_CUSTOM; // x: seed, y: how thick the cloud is (0 to 1), z: how far it has swelled (0 to 1), w: 1 for shadow, 2 for fey light, 3 for darkness, 4 for a rune of warding, 5 for caltrops, 6 for a curse
    v_dark = c.w;
    float t = TIME * 0.6 + c.x * 40.0;
    vec3 churn = vec3(sin(t), sin(t * 0.7 + 1.3) * 0.5 + 0.5, cos(t * 0.8)) * 0.18;
    VERTEX = VERTEX * mix(0.35, 1.0, c.z) + churn * (c.w > 4.5 ? 0.0 : c.w > 3.5 ? 0.12 : 1.0);
    v_alpha = c.y;
    v_shade = 0.52 + 0.16 * fract(c.x * 7.0);
    v_world_y = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
}
void fragment() {
    if (v_world_y > slice_y) discard;
    vec3 grey = vec3(v_shade, v_shade, v_shade * 1.03);
    vec3 shadow = vec3(0.19, 0.08, 0.30) + vec3(0.10, 0.04, 0.14) * (v_shade - 0.52) * 6.0;
    vec3 fey = vec3(0.55, 0.95, 0.55) + vec3(0.35, 0.10, 0.25) * fract(v_shade * 13.0);
    vec3 night = vec3(0.035, 0.025, 0.06) + vec3(0.03, 0.015, 0.05) * fract(v_shade * 11.0);
    float pulse = 0.85 + 0.15 * sin(TIME * 3.0 + v_shade * 20.0);
    vec3 rune = vec3(1.0, 0.78, 0.30) * pulse + vec3(0.15, 0.10, 0.0) * fract(v_shade * 9.0);
    vec3 iron = vec3(0.30, 0.31, 0.34) + vec3(0.22, 0.21, 0.20) * fract(v_shade * 17.0);
    vec3 hex = vec3(0.62, 0.22, 0.95) * pulse + vec3(0.25, 0.10, 0.20) * fract(v_shade * 7.0);
    ALBEDO = v_dark > 5.5 ? hex : v_dark > 4.5 ? iron : v_dark > 3.5 ? rune : v_dark > 2.5 ? night : v_dark > 1.5 ? fey : mix(grey, shadow, v_dark);
    ALPHA = v_dark > 5.5 ? v_alpha * 0.85 : v_dark > 4.5 ? v_alpha : v_dark > 3.5 ? v_alpha * 0.9 : v_dark > 2.5 ? v_alpha * 0.66 : v_dark > 1.5 ? v_alpha * 0.75 : v_alpha * mix(0.7, 0.55, v_dark);
}
";

    /// <summary>Puffs drawn for each cloud.</summary>
    private const int Puffs = 44;

    /// <summary>Puffs drawn for each pall of darkness.</summary>
    private const int PallPuffs = 110;

    /// <summary>Glowing voxels drawn for each rune of warding: its ring, the rune across its middle, and sparks.</summary>
    private const int RingVoxels = 40, GlyphVoxels = 20, Sparks = 12, RuneVoxels = RingVoxels + GlyphVoxels + Sparks;

    /// <summary>Spikes strewn for each patch of caltrops, and the voxels drawn for each spike.</summary>
    private const int Spikes = 26, SpikeVoxels = 3;

    /// <summary>Motes drawn round each cursed building.</summary>
    private const int CurseMotes = 48;

    /// <summary>Puffs drawn at each end of a shadow step.</summary>
    private const int StepPuffs = 22;

    /// <summary>Seconds a thrown bomb takes to swell to its full cloud, and the last seconds it thins out over.</summary>
    private const float Swell = 0.6f, Thin = 2f;

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private MultiMesh _multi = null!;
    private ShaderMaterial _material = null!;

    public ShaderMaterial Material => _material;

    public void Init(Simulation sim, FogOfWar fog)
    {
        _sim = sim;
        _fog = fog;
        _material = new ShaderMaterial { Shader = new Shader { Code = ShaderCode } };
        _multi = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseCustomData = true,
            Mesh = new BoxMesh { Size = Vector3.One * ChunkMesher.BlockSize },
        };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = _multi,
            MaterialOverride = _material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    public void UpdateFrame()
    {
        var clouds = _sim.Combat.Clouds;
        var rules = _sim.Content.Combat.Smoke;
        float s = ChunkMesher.BlockSize, tps = Simulation.TicksPerSecond;
        var shown = new List<CombatSystem.SmokeCloud>();
        foreach (var c in clouds)
            if (_fog.Sees(c.X.FloorToInt(), c.Z.FloorToInt())) shown.Add(c);
        // Each end of a step made lately that you can see.
        var ends = new List<(float X, float Y, float Z, float Age, float Left, uint Seed, float Kind)>();
        float show = CombatSystem.StepShowTicks / tps;
        foreach (var st in _sim.Combat.ShadowSteps)
        {
            float age = show - st.Left / tps, left = st.Left / tps;
            uint seed = (uint)(st.FromX * 73856093 ^ st.ToZ * 19349663 ^ st.Left / 1000);
            if (_fog.Sees(st.FromX, st.FromZ)) ends.Add((st.FromX + 0.5f, st.FromY, st.FromZ + 0.5f, age, left, seed, 1));
            if (_fog.Sees(st.ToX, st.ToZ)) ends.Add((st.ToX + 0.5f, st.ToY, st.ToZ + 0.5f, age, left, seed * 31 + 7, 1));
        }
        foreach (var fp in _sim.Combat.FairyPaths)
        {
            float age = show - fp.Left / tps, left = fp.Left / tps;
            uint seed = (uint)(fp.FromX * 83492791 ^ fp.ToZ * 19349663 ^ fp.Left / 1000);
            if (_fog.Sees(fp.FromX, fp.FromZ)) ends.Add((fp.FromX + 0.5f, fp.FromY, fp.FromZ + 0.5f, age, left, seed, 2));
            if (_fog.Sees(fp.ToX, fp.ToZ)) ends.Add((fp.ToX + 0.5f, fp.ToY, fp.ToZ + 0.5f, age, left, seed * 31 + 7, 2));
        }
        // The Fey's enchanted sleeps: a swirl of fey light where each fell, for a moment after the casting.
        foreach (var sl in _sim.Combat.Sleeps)
        {
            float age = (_sim.Tick - sl.Cast) / tps, left = Math.Max(0f, CombatSystem.SleepShown / tps - age);
            // It swirls up as the thrown spell lands (CombatRenderer.Casts.cs).
            age -= CastWatch.LandsAfter(CastWatch.Kind.Sleep);
            if (age >= 0f && _fog.Sees(sl.X, sl.Z)) ends.Add((sl.X + 0.5f, sl.Y, sl.Z + 0.5f, age, left, (uint)(sl.X * 49979687 ^ sl.Z * 15485863 ^ (int)sl.Cast), 2));
        }
        var palls = new List<CombatSystem.DarkPall>();
        foreach (var pl in _sim.Combat.Palls)
            if (_fog.Sees(pl.X, pl.Z)) palls.Add(pl);
        var runes = new List<CombatSystem.WardRune>();
        foreach (var r in _sim.Combat.Runes)
            if (_fog.Sees(r.X, r.Z)) runes.Add(r);
        var spiked = new List<CombatSystem.CaltropPatch>();
        foreach (var p in _sim.Combat.Caltrops)
            if (_sim.Combat.SeesCaltrops(PlayerControl.LocalPlayer, p) && _fog.Sees(p.X.FloorToInt(), p.Z.FloorToInt())) spiked.Add(p);
        var cursed = new List<Rts.Sim.Economy.Building>();
        foreach (var b in _sim.Buildings.All)
            if (b.Cursed > 0 && _fog.Sees((b.X + b.MaxX) / 2, (b.Z + b.MaxZ) / 2) && !_sim.Vision.HiddenFrom(PlayerControl.LocalPlayer, b))
                cursed.Add(b);
        _multi.InstanceCount = shown.Count * Puffs + ends.Count * StepPuffs + palls.Count * PallPuffs + runes.Count * RuneVoxels
                               + spiked.Count * Spikes * SpikeVoxels + cursed.Count * CurseMotes;
        int k = 0;
        float now = _sim.Tick / tps;
        foreach (var b in cursed)
        {
            float thick = Mathf.Clamp(b.Cursed / tps / Thin, 0f, 1f);
            // The motes come as the thrown curse lands, and thick at first.
            float since = (_sim.Content.Combat.Curse.Ticks - b.Cursed) / tps - CastWatch.LandsAfter(CastWatch.Kind.Curse);
            thick *= Mathf.Clamp(since / 0.3f, 0f, 1f);
            float x0 = b.X, x1 = b.MaxX + 1, z0 = b.Z, z1 = b.MaxZ + 1, high = Math.Max(2, b.Shape.Height);
            float round = 2 * (x1 - x0 + z1 - z0);
            for (int p = 0; p < CurseMotes; p++)
            {
                // Each mote its own place round the walls, rising up them and starting again from the foot.
                uint h = Hash((uint)(b.Id * 7919 + p * 1013));
                float along = (h & 1023) / 1023f * round;
                float x, z;
                if (along < x1 - x0) (x, z) = (x0 + along, z0 - 0.2f);
                else if ((along -= x1 - x0) < z1 - z0) (x, z) = (x1 + 0.2f, z0 + along);
                else if ((along -= z1 - z0) < x1 - x0) (x, z) = (x1 - along, z1 + 0.2f);
                else (x, z) = (x0 - 0.2f, z1 - (along - (x1 - x0)));
                float rise = (now * 0.5f + ((h >> 10) & 1023) / 1023f * (high + 1)) % (high + 1);
                float size = 0.22f + ((h >> 20) & 15) / 15f * 0.18f;
                _multi.SetInstanceTransform(k, new Transform3D(Basis.FromScale(Vector3.One * size * (1f - rise / (high + 1) * 0.5f)),
                    new Vector3(x, b.Y + 0.2f + rise, z) * s));
                _multi.SetInstanceCustomData(k, new Color((h & 0xFFFF) / 65535f, thick, 1f, 6));
                k++;
            }
        }
        var trops = _sim.Content.Combat.Caltrops;
        foreach (var p in spiked)
        {
            float left = p.Left / tps, thick = Mathf.Clamp(left / Thin, 0f, 1f);
            float cx = p.X.ToFloat(), cz = p.Z.ToFloat(), y = p.Y + 0.05f;
            for (int n = 0; n < Spikes; n++)
            {
                // Each spike its own place and turn, the same every frame: a point standing up and two lying crossed.
                uint h = Hash((uint)(p.Scattered * 43 + p.By * 17 + n * 1009));
                float a = (h & 1023) / 1023f * Mathf.Tau, d = MathF.Sqrt(((h >> 10) & 1023) / 1023f) * trops.Radius;
                float turn = ((h >> 20) & 255) / 255f * Mathf.Pi;
                var at = new Vector3(cx + MathF.Cos(a) * d, y, cz + MathF.Sin(a) * d);
                var spin = new Basis(Vector3.Up, turn);
                for (int v = 0; v < SpikeVoxels; v++)
                {
                    var (scale, lift) = v switch
                    {
                        0 => (new Vector3(0.07f, 0.26f, 0.07f), 0.13f),
                        1 => (new Vector3(0.30f, 0.06f, 0.06f), 0.03f),
                        _ => (new Vector3(0.06f, 0.06f, 0.30f), 0.03f),
                    };
                    var basis = spin * Basis.FromScale(scale);
                    _multi.SetInstanceTransform(k, new Transform3D(basis, (at + Vector3.Up * lift) * s));
                    _multi.SetInstanceCustomData(k, new Color((h & 0xFFFF) / 65535f, thick, 1f, 5));
                    k++;
                }
            }
        }
        var ward = _sim.Content.Combat.Ward;
        foreach (var r in runes)
        {
            // It takes as the line of gold reaches it (CombatRenderer.Casts.cs).
            float age = (_sim.Tick - r.Carved) / tps - CastWatch.LandsAfter(CastWatch.Kind.Ward) - 0.15f, left = r.Left / tps;
            float swell = Mathf.Clamp(age / Swell, 0f, 1f), thick = age < 0f ? 0f : Mathf.Clamp(left / Thin, 0f, 1f);
            float cx = r.X + 0.5f, cz = r.Z + 0.5f, y = r.Y + 0.06f, rad = ward.Radius;
            for (int p = 0; p < RuneVoxels; p++)
            {
                uint h = Hash((uint)(r.Carved * 41 + r.Owner * 13 + p * 1013));
                Vector3 at, scale;
                if (p < RingVoxels)
                {
                    // The ring, flat on the ground at the edge of what it wards.
                    float a = p / (float)RingVoxels * Mathf.Tau;
                    at = new Vector3(cx + MathF.Cos(a) * rad, y, cz + MathF.Sin(a) * rad);
                    scale = new Vector3(0.55f, 0.12f, 0.55f);
                }
                else if (p < RingVoxels + GlyphVoxels)
                {
                    // The rune: two strokes crossing in the middle and a bar through them.
                    int g = p - RingVoxels, stroke = g % 3;
                    float t = (g / 3) / (float)(GlyphVoxels / 3) * 2f - 1f;
                    float half = rad * 0.6f;
                    var (dx, dz) = stroke switch { 0 => (t * half, t * half), 1 => (t * half, -t * half), _ => (0f, t * half) };
                    at = new Vector3(cx + dx, y, cz + dz);
                    scale = new Vector3(0.45f, 0.1f, 0.45f);
                }
                else
                {
                    // Sparks rising from the rune and fading as they go.
                    float a = (h & 1023) / 1023f * Mathf.Tau, d = MathF.Sqrt(((h >> 10) & 1023) / 1023f) * rad;
                    float rise = (age * 0.8f + ((h >> 20) & 255) / 255f * 2f) % 2f;
                    at = new Vector3(cx + MathF.Cos(a) * d, y + 0.2f + rise, cz + MathF.Sin(a) * d);
                    scale = Vector3.One * (0.18f * (1f - rise * 0.4f));
                }
                _multi.SetInstanceTransform(k, new Transform3D(Basis.FromScale(scale), at * s));
                _multi.SetInstanceCustomData(k, new Color((h & 0xFFFF) / 65535f, thick, swell, 4));
                k++;
            }
        }
        var dark = _sim.Content.Combat.Darkness;
        foreach (var pl in palls)
        {
            // It billows out as the thrown spell lands (CombatRenderer.Casts.cs).
            float age = (_sim.Tick - pl.Cast) / tps - CastWatch.LandsAfter(CastWatch.Kind.Darkness), left = pl.Left / tps;
            float swell = Mathf.Clamp(age / Swell, 0f, 1f), thick = age < 0f ? 0f : Mathf.Clamp(left / Thin, 0f, 1f);
            int reach = _sim.Combat.RadiusOf(pl);
            for (int p = 0; p < PallPuffs; p++)
            {
                // A dome of dark over the spot, as wide as it reaches, thick to the ground.
                uint h = Hash((uint)(pl.Cast * 37 + pl.Owner * 11 + p * 977));
                float a = (h & 1023) / 1023f * Mathf.Tau;
                float d = MathF.Sqrt(((h >> 10) & 1023) / 1023f) * reach * swell;
                float up = ((h >> 20) & 255) / 255f * (1.6f + dark.Height * 0.6f) * (1f - 0.6f * d / Math.Max(1, reach));
                float size = 0.9f + ((h >> 28) & 15) / 15f * 1.0f;
                var at = new Vector3((pl.X + 0.5f + MathF.Cos(a) * d) * s, (pl.Y + 0.4f + up) * s, (pl.Z + 0.5f + MathF.Sin(a) * d) * s);
                _multi.SetInstanceTransform(k, new Transform3D(Basis.FromScale(Vector3.One * size), at));
                _multi.SetInstanceCustomData(k, new Color((h & 0xFFFF) / 65535f, thick, swell, 3));
                k++;
            }
        }
        foreach (var e in ends)
        {
            float swell = Mathf.Clamp(e.Age / 0.3f, 0f, 1f), thick = Mathf.Clamp(e.Left / 1.2f, 0f, 1f);
            for (int p = 0; p < StepPuffs; p++)
            {
                // A low swirl round the spot, rising as it fades.
                uint h = Hash(e.Seed + (uint)p * 977);
                float a = (h & 1023) / 1023f * Mathf.Tau + e.Age * 2.5f;
                float d = (0.4f + ((h >> 10) & 1023) / 1023f * 2.2f) * swell;
                float up = ((h >> 20) & 255) / 255f * 2.2f + e.Age * 0.6f;
                float size = 0.35f + ((h >> 28) & 15) / 15f * 0.4f;
                var at = new Vector3((e.X + MathF.Cos(a) * d) * s, (e.Y + 0.3f + up) * s, (e.Z + MathF.Sin(a) * d) * s);
                _multi.SetInstanceTransform(k, new Transform3D(Basis.FromScale(Vector3.One * size), at));
                _multi.SetInstanceCustomData(k, new Color((h & 0xFFFF) / 65535f, thick, swell, e.Kind));
                k++;
            }
        }
        foreach (var c in shown)
        {
            float age = (_sim.Tick - c.Thrown) / tps, left = c.Left / tps;
            float swell = Mathf.Clamp(age / Swell, 0f, 1f);
            float thick = Mathf.Clamp(left / Thin, 0f, 1f);
            float cx = c.X.ToFloat(), cz = c.Z.ToFloat(), ground = c.Y;
            for (int p = 0; p < Puffs; p++)
            {
                // Each puff its own place in the cloud, the same every frame: fuller in the middle, low to the ground.
                uint h = Hash((uint)(c.Thrown * 31 + c.Owner * 7 + p * 977));
                float a = (h & 1023) / 1023f * Mathf.Tau;
                float d = MathF.Sqrt(((h >> 10) & 1023) / 1023f) * rules.Radius * swell;
                float up = ((h >> 20) & 255) / 255f * (1.4f + rules.Height * 0.4f) * (1f - 0.5f * d / Math.Max(1, rules.Radius));
                float size = 0.8f + ((h >> 28) & 15) / 15f * 0.9f;
                var at = new Vector3((cx + MathF.Cos(a) * d) * s, (ground + 0.4f + up) * s, (cz + MathF.Sin(a) * d) * s);
                _multi.SetInstanceTransform(k, new Transform3D(Basis.FromScale(Vector3.One * size), at));
                _multi.SetInstanceCustomData(k, new Color((h & 0xFFFF) / 65535f, thick, swell, 0));
                k++;
            }
        }
    }

    private static uint Hash(uint x)
    {
        x ^= x >> 16;
        x *= 0x7feb352d;
        x ^= x >> 15;
        x *= 0x846ca68b;
        x ^= x >> 16;
        return x;
    }
}
