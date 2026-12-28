using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game;

/// <summary>
/// Draws what units do to the water they stand in (<see cref="UnitRenderer.InWater"/>): rings running out from every
/// step, so that those of a wader on its way cross into a wake behind it, the water heaped up before it and thrown off
/// its legs in drops, a splash where one jumps in, is struck or goes under, a swimmer's trail of foam, and the drops
/// running off it once it is out. Someone wounded in it clouds it with blood, and one struck down falls into it with a
/// splash. Rings, foam and blood lie flat on the water; drops fly and fall. A boat's wake is
/// <see cref="WakeRenderer"/>'s. Only a look: the simulation does not know about it.
/// </summary>
public partial class SplashRenderer : Node3D
{
    private const int FloatsPerInstance = 20; // 12 transform + 4 colour + 4 custom (what it is)

    private const string ShaderCode = @"
shader_type spatial;
render_mode blend_mix, cull_disabled, depth_draw_never, shadows_disabled;
uniform float slice_y = 100000.0;
varying float v_world_y;
varying flat vec4 v_kind;
void vertex() {
    v_world_y = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
    v_kind = INSTANCE_CUSTOM;
}
void fragment() {
    if (v_world_y > slice_y) discard;
    vec2 d = UV * 2.0 - 1.0;
    float r = length(d), a;
    if (v_kind.x < 0.5) {
        // Foam: a soft patch, thicker at its rim, broken up a little.
        // (or, churned up by a swimmer (v_kind.y), no rim: thick in the middle and ragged at the edge).
        float turn = atan(d.y, d.x);
        a = mix(smoothstep(1.0, 0.7, r) * mix(0.35, 1.0, smoothstep(0.2, 0.85, r)) * (0.75 + 0.25 * sin(turn * 5.0 + v_kind.z)),
            smoothstep(0.85 + 0.15 * sin(turn * 4.0 + v_kind.z), 0.1, r) * (0.7 + 0.3 * sin(d.x * 7.0 + v_kind.z * 3.0) * sin(d.y * 7.0 + v_kind.z)), v_kind.y);
    } else if (v_kind.x < 1.5) {
        // A ring: its crest sharp on the way out and soft behind, stronger towards one side (v_kind.w along z) for the
        // bow of a wake, wavering a little.
        float edge = 0.97 + 0.02 * sin(atan(d.y, d.x) * 3.0 + v_kind.z);
        float w = v_kind.y;
        a = smoothstep(edge, edge - 0.25 * w, r) * smoothstep(edge - w, edge - 0.25 * w, r);
        a *= 1.0 - v_kind.w * smoothstep(0.35, -0.75, d.y / max(r, 0.01));
    } else if (v_kind.x < 2.5) {
        // A drop, long the way it flies.
        a = smoothstep(1.0, 0.55, r);
    } else {
        // Blood in the water: a cloud with ragged arms, thickest in the middle.
        float turn = atan(d.y, d.x);
        float edge = 0.74 + 0.14 * sin(turn * 3.0 + v_kind.z) + 0.1 * sin(turn * 5.0 - 2.3 * v_kind.z);
        a = smoothstep(edge, 0.12, r) * (0.8 + 0.2 * sin(d.x * 5.0 + v_kind.z) * sin(d.y * 6.0 - v_kind.z));
    }
    ALBEDO = COLOR.rgb;
    ALPHA = clamp(COLOR.a, 0.0, 1.0) * a;
    ROUGHNESS = 0.5;
    SPECULAR = 0.4;
}
";

    private static readonly Color Foam = new(0.93f, 0.97f, 1f), Drop = new(0.82f, 0.92f, 1f), Blood = new(0.42f, 0.02f, 0.03f), Ink = new(0.012f, 0.008f, 0.02f);

    private const int MaxMarks = 6000;
    /// <summary>Metres from the camera beyond which a unit's splashes are too small to be worth drawing.</summary>
    private const float Reach = 42f;
    /// <summary>How fast drops fall (metres a second a second): units are half a man's height.</summary>
    private const float Gravity = 6f;

    private enum Kind : byte { Foam, Ring, Drop, Blood, Ink }

    private struct Mark
    {
        public Kind Kind;
        public Vector3 At, Way;
        public float Age, Life, Size, Grow, Strength, Thick, Turn, Bow, Floor;
        /// <summary>For a drop: whether it falls back into water, leaving a small ring there.</summary>
        public bool Wet;
    }

    private sealed class Wader
    {
        public Vector3 At;
        public float Gone, Depth, Struck, Still, Drips, Bled;
        public int Steps, Frame;
    }

    private UnitRenderer _units = null!;
    private ShaderMaterial _material = null!;
    private MultiMesh _mesh = null!;
    private float[] _buffer = Array.Empty<float>();
    private readonly List<Mark> _marks = new();
    private readonly Dictionary<int, Wader> _waders = new();
    private readonly List<int> _gone = new();
    private readonly RandomNumberGenerator _random = new();
    private readonly List<(UnitRenderer.Wet Who, float In)> _falling = new();
    private int _frame, _steps, _plunges, _drops, _strikes, _drips, _clouds, _falls, _n;

    public ShaderMaterial Material => _material;

    /// <summary>For the scripted <c>print</c>: steps through water, plunges into it, blows landing on those in it, bodies falling into it, drops thrown up, drops off those just out of it, and clouds of blood.</summary>
    public string Describe() => $"water_steps={_steps} water_plunges={_plunges} water_strikes={_strikes} water_falls={_falls} water_blood={_clouds} water_drops={_drops} water_drips={_drips} water_marks={_marks.Count} ships_under={_shipsUnder}";

    /// <summary>
    /// What is to be heard of it since the sounds last took it (see <c>Sounds.Follow</c>): where, and how hard someone
    /// went into the water (0..1; 0 a step through it).
    /// </summary>
    public readonly List<(Vector3 At, float Hard)> Heard = new();

    private void Hear(Vector3 at, float hard)
    {
        if (Heard.Count < 64) Heard.Add((at, hard));
    }

    public void Init(UnitRenderer units, Aabb worldBox)
    {
        _units = units;
        _random.Seed = 11;
        // Drawn after the water (also see-through), and after a boat's foam.
        _material = new ShaderMaterial { Shader = new Shader { Code = ShaderCode }, RenderPriority = 11 };
        _mesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new PlaneMesh { Size = Vector2.One * 2f },
        };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = _mesh, MaterialOverride = _material, CustomAabb = worldBox,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    private float R(float from, float to) => _random.RandfRange(from, to);

    public void UpdateFrame(float delta, Vector3 eye)
    {
        _frame++;
        foreach (var w in _units.InWater)
        {
            if (w.At.DistanceSquaredTo(eye) > Reach * Reach) continue;
            if (!_waders.TryGetValue(w.Id, out var was) || was.Frame < _frame - 3 || was.At.DistanceSquaredTo(w.At) > 2f)
            {
                // New here, or back in view: nothing happened to the water that was not seen.
                _waders[w.Id] = was = new Wader { At = w.At, Depth = w.Entered ? 0f : w.Depth, Frame = _frame, Still = R(0f, 1.5f), Struck = w.Struck, Gone = R(0f, 0.15f) };
                if (!w.Entered) continue;
            }
            Step(in w, was, delta);
            (was.At, was.Depth, was.Struck, was.Frame) = (w.At, w.Depth, w.Struck, _frame);
        }
        if (_waders.Count > 0 && _frame % 64 == 0)
        {
            _gone.Clear();
            foreach (var (id, w) in _waders) if (w.Frame < _frame - 3) _gone.Add(id);
            foreach (int id in _gone) _waders.Remove(id);
        }
        // Those struck down in it go under a moment later, as they fall.
        foreach (var w in _units.DiedInWater)
            if (w.At.DistanceSquaredTo(eye) < Reach * Reach) _falling.Add((w, 0.42f * MathF.Sqrt(Math.Max(0.5f, w.Height / 0.97f))));
        for (int k = _falling.Count - 1; k >= 0; k--)
        {
            var (w, wait) = _falling[k];
            _falling[k] = (w, wait -= delta);
            if (wait > 0f) continue;
            _falling.RemoveAt(k);
            _falls++;
            float big = w.Height / 0.97f;
            var on = w.At with { Y = w.Surface + 0.012f };
            Splash(on, 1.6f * w.Wide, 0.8f, (int)(14 * Math.Min(2f, big)));
            Hear(on, Math.Min(1f, 0.6f * Math.Min(1.6f, big)));
            if (w.Bleeds) Bleed(on, 0.8f * w.Wide, 2.6f * w.Wide, 9f, 0.8f);
        }
        // Thrown off a ship's deck into it.
        foreach (var (at, hard) in _units.Plunges)
        {
            if (at.DistanceSquaredTo(eye) > Reach * Reach) continue;
            _plunges++;
            Splash(at with { Y = at.Y + 0.012f }, 0.16f, hard, 16);
            Hear(at, 0.7f * hard);
        }
        foreach (var ship in _units.Foundering) Founder(in ship, delta);
        Move(delta);
        Draw(eye);
    }

    /// <summary>The water round a ship going down: foam where it washes in over its sides, a boil of it as the last of the hull goes under, and bubbles after that.</summary>
    private void Founder(in (int Id, Vector3 At, float Yaw, float Length, float Beam, float Seconds, float Up) ship, float delta)
    {
        if (!_founders.TryGetValue(ship.Id, out var f)) _founders[ship.Id] = f = new Founderer();
        if (ship.Seconds > 11.5f)
        {
            _founders.Remove(ship.Id);
            return;
        }
        var way = new Vector3(MathF.Sin(ship.Yaw), 0f, MathF.Cos(ship.Yaw));
        var side = new Vector3(way.Z, 0f, -way.X);
        var on = ship.At with { Y = ship.At.Y + 0.012f };
        float big = ship.Length / 5f;
        if (!f.Hit)
        {
            f.Hit = true;
            Hear(on, 1f);
        }
        // Less and less of it left to wash round, until it closes over.
        float half = 0.5f * ship.Length * Mix(0.35f, 1f, ship.Up), beam = 0.5f * ship.Beam;
        f.Foam += delta * (ship.Up > 0f ? 16f + 22f * (1f - ship.Up) : 9f * Math.Max(0f, 11.5f - ship.Seconds) / 6f) * big;
        while (f.Foam >= 1f)
        {
            f.Foam -= 1f;
            float along = R(-1f, 1f), out_ = ship.Up > 0f ? (R(0f, 1f) < 0.5f ? -1f : 1f) * MathF.Sqrt(1f - 0.8f * along * along) : R(-0.8f, 0.8f);
            var at = on + way * (along * half) + side * (out_ * beam);
            AddFoam(at, side * (out_ * R(0.05f, 0.3f)), R(1.2f, 2.4f), R(0.08f, 0.2f) * big, R(0.2f, 0.5f) * big, R(0.35f, 0.75f), churned: R(0f, 1f) < 0.6f);
            if (R(0f, 1f) < 0.3f) Throw(at, side * (out_ * 0.3f), 2, R(0.6f, 1.3f), 0.05f, 0.016f, on.Y);
        }
        f.Ring -= delta;
        if (f.Ring <= 0f)
        {
            f.Ring = R(0.5f, 1f);
            AddRing(on + way * (R(-0.7f, 0.7f) * half), 0.6f * beam, R(0.8f, 1.6f) * big, 2.4f, 0.4f, Vector3.Zero);
        }
        if (ship.Up <= 0f && !f.Under)
        {
            f.Under = true;
            _shipsUnder++;
            for (int k = -1; k <= 1; k++) Splash(on + way * (0.5f * k * half), beam, 1.1f, (int)(18 * big));
            for (int k = 0; k < 10; k++) AddFoam(on + way * (R(-1f, 1f) * half) + side * (R(-1f, 1f) * beam), Vector3.Zero, R(2f, 3.5f), 0.4f * beam, 0.9f * beam, 0.7f, churned: true);
            Hear(on, 1f);
        }
    }

    private sealed class Founderer
    {
        public float Foam, Ring;
        public bool Hit, Under;
    }
    private readonly Dictionary<int, Founderer> _founders = new();
    private int _shipsUnder;

    /// <summary>What one unit in the water, or just out of it, did to it since last frame.</summary>
    private void Step(in UnitRenderer.Wet w, Wader was, float delta)
    {
        float big = w.Height / 0.97f, surface = w.Surface + 0.012f;
        var on = new Vector3(w.At.X, surface, w.At.Z);
        if (w.Depth < 0.08f)
        {
            // Out of it: drops running off it, fewer and fewer.
            if (w.Drip <= 0f) return;
            was.Drips += delta * 16f * w.Drip * w.Drip * Math.Min(2f, big);
            while (was.Drips >= 1f)
            {
                was.Drips -= 1f;
                _drips++;
                float a = R(0f, MathF.Tau), r = w.Wide * R(0.4f, 1f);
                AddDrop(w.At + new Vector3(MathF.Cos(a) * r, w.Height * R(0.12f, 0.5f), MathF.Sin(a) * r), new Vector3(w.Way.X * w.Speed * 0.6f, 0f, w.Way.Y * w.Speed * 0.6f),
                    w.At.Y, R(0.008f, 0.014f), wet: false);
            }
            return;
        }
        var way = new Vector3(w.Way.X, 0f, w.Way.Y);
        var side = new Vector3(way.Z, 0f, -way.X);
        float speed = Math.Min(w.Speed, 5f);
        // In with a splash: harder the faster it goes, and the deeper it lands.
        if (was.Depth < 0.08f)
        {
            _plunges++;
            float hard = Math.Clamp(0.35f + 0.2f * speed + (was.At.Y - w.At.Y) * 1.5f, 0.35f, 1.2f);
            Splash(on + way * (0.6f * w.Wide), w.Wide, hard, (int)((7 + 9 * hard) * Math.Min(2f, big)));
            Hear(on, Math.Min(1f, hard * Math.Min(1.5f, big)));
            was.Gone = 0f;
        }
        // Struck: the water jumps round it.
        if (w.Struck > 0.45f && was.Struck < 0.3f)
        {
            _strikes++;
            Splash(on, w.Wide, 0.5f, (int)(6 * Math.Min(2f, big)));
            if (w.Bleeds) Bleed(on + new Vector3(R(-1f, 1f), 0f, R(-1f, 1f)) * w.Wide, 0.4f * w.Wide, 1.5f * w.Wide, 5f, 0.6f);
        }
        // Bleeding in it, it leaves a trail.
        if (w.Bleeding && (was.Bled -= delta) <= 0f)
        {
            was.Bled = R(0.5f, 0.9f);
            Bleed(on + new Vector3(R(-0.7f, 0.7f), 0f, R(-0.7f, 0.7f)) * w.Wide, 0.25f * w.Wide, 0.9f * w.Wide, 3.5f, 0.45f);
        }
        float moved = new Vector2(w.At.X - was.At.X, w.At.Z - was.At.Z).Length();
        if (moved > 1e-4f && w.Speed > 0.2f)
        {
            was.Still = 0.5f;
            was.Gone += moved;
            float every = Mix(0.26f, 0.17f, w.Swim) * Math.Clamp(big, 0.6f, 2f);
            int guard = 0;
            while (was.Gone >= every && guard++ < 4)
            {
                was.Gone -= every;
                was.Steps++;
                _steps++;
                if ((was.Steps & 1) == 0 && w.Swim < 0.5f) Hear(on, 0f);
                float left = (was.Steps & 1) == 0 ? 1f : -1f, strong = Math.Clamp(0.3f + 0.22f * speed, 0.3f, 0.95f);
                // The ring of the step, strongest ahead: one after another they cross into a wake.
                var bow = on + way * (Mix(0.4f * w.Wide, 0.42f * w.Height, w.Swim));
                AddRing(bow, 0.7f * w.Wide, (0.42f + 0.3f * speed) * Math.Min(1.6f, big), 1.5f, 0.46f * strong, way);
                // The water heaped up before it and running off to either side.
                for (int k = -1; k <= 1; k += 2)
                    AddFoam(bow + side * (k * 0.75f * w.Wide), side * (k * (0.16f + 0.16f * speed)) - way * 0.1f, R(0.7f, 1f), 0.45f * w.Wide, 0.9f * w.Wide, Mix(0.4f, 0.24f, w.Swim) * strong);
                if (w.Swim > 0.5f)
                {
                    // A swimmer's kick, churned up behind it, and its trail.
                    var stern = on - way * (0.5f * w.Height);
                    AddFoam(stern + side * R(-0.07f, 0.07f) + way * R(-0.05f, 0.05f), -way * 0.12f, R(0.9f, 1.7f), R(0.05f, 0.1f) * big, R(0.1f, 0.18f) * big, 0.7f, churned: true);
                    if ((was.Steps & 1) == 0) Throw(stern, side * (left * 0.25f) - way * 0.2f, 2, 0.75f, w.Wide * 0.4f, 0.011f * big, on.Y);
                }
                else
                {
                    // Off the leg coming through: a sheet of drops thrown ahead and out to its side.
                    int n = (int)(2.2f + 1.7f * speed * Math.Min(1.6f, big));
                    Throw(on + way * (0.7f * w.Wide) + side * (left * 0.6f * w.Wide), way * (0.35f + 0.45f * speed) + side * (left * (0.3f + 0.12f * speed)), n,
                        0.75f + 0.28f * speed, 0.5f * w.Wide, Math.Min(0.024f, 0.012f * big), on.Y);
                    AddFoam(on - way * (0.9f * w.Wide) + side * (left * 0.4f * w.Wide), Vector3.Zero, R(0.8f, 1.2f), 0.5f * w.Wide, 0.7f * w.Wide, 0.4f * strong);
                }
            }
        }
        else
        {
            // Standing in it, it is never quite still.
            was.Still -= delta;
            if (was.Still <= 0f)
            {
                was.Still = R(1.3f, 2.4f);
                AddRing(on, 0.8f * w.Wide, 0.4f * Math.Min(1.6f, big), 2f, 0.3f, Vector3.Zero);
            }
        }
    }

    // ---- What something as big as a kraken does to it (KrakenRenderer.cs) ---------------------------------------

    /// <summary>A burst of water thrown up round <paramref name="on"/>, <paramref name="n"/> drops of it each <paramref name="size"/> metres; heard, too.</summary>
    public void Burst(Vector3 on, float wide, float hard, int n, float size)
    {
        Splash(on, wide, hard, 0);
        for (int k = 0; k < n; k++)
        {
            float a = (k + R(0f, 1f)) * MathF.Tau / n;
            var out_ = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
            AddDrop(on + out_ * (wide * R(0.3f, 1f)), out_ * (R(0.3f, 1.3f) * (0.5f + hard)) + Vector3.Up * (R(1.2f, 3.1f) * (0.5f + 0.7f * hard)), on.Y, size * R(0.6f, 1.5f), wet: true);
        }
        for (int k = 0; k < 4; k++)
        {
            float a = R(0f, MathF.Tau);
            var out_ = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
            AddFoam(on + out_ * (wide * R(0.2f, 0.9f)), out_ * R(0.1f, 0.5f), R(1.4f, 2.6f), wide * 0.5f, wide * 0.9f, 0.75f, churned: true);
        }
        Hear(on, Math.Min(1f, hard));
    }

    /// <summary>Water churned white.</summary>
    public void Churn(Vector3 at, Vector3 way, float life, float from, float grow, float strength) => AddFoam(at, way, life * R(0.8f, 1.2f), from * R(0.8f, 1.2f), grow, strength, churned: true);

    /// <summary>A ring running out.</summary>
    public void Ripple(Vector3 at, float from, float grow, float life, float strength) => AddRing(at, from, grow, life, strength, Vector3.Zero);

    /// <summary>A drop running or thrown off something, back into the water at <paramref name="floor"/>.</summary>
    public void Shed(Vector3 at, Vector3 way, float size, float floor) => AddDrop(at, way, floor, size, wet: true);

    /// <summary>A cloud of ink spreading in the water, longer than blood does and black.</summary>
    public void Squirt(Vector3 at, Vector3 way, float from, float grow, float life, float strength)
    {
        if (_marks.Count >= MaxMarks) return;
        _marks.Add(new Mark { Kind = Kind.Ink, At = at - Vector3.Up * 0.004f, Way = way, Life = life * R(0.85f, 1.15f), Size = from, Grow = grow, Strength = strength, Turn = R(0f, MathF.Tau) });
    }

    /// <summary>A cloud of blood in the water round something hurt.</summary>
    public void Blooded(Vector3 at, float from, float grow, float life, float strength) => Bleed(at, from, grow, life, strength);

    /// <summary>A splash of <paramref name="n"/> drops all round, with rings and a patch of foam.</summary>
    private void Splash(Vector3 on, float wide, float hard, int n)
    {
        for (int k = 0; k < n; k++)
        {
            float a = (k + R(0f, 1f)) * MathF.Tau / n, up = R(0.8f, 1.5f) * (0.7f + 0.8f * hard);
            var out_ = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
            AddDrop(on + out_ * (wide * R(0.5f, 1f)), out_ * (R(0.25f, 0.7f) * (0.6f + hard)) + Vector3.Up * up, on.Y, R(0.011f, 0.022f), wet: true);
        }
        AddRing(on, 0.8f * wide, 0.55f + 0.5f * hard, 1.5f, 0.75f * Math.Min(1f, hard + 0.2f), Vector3.Zero);
        AddRing(on, 0.4f * wide, 0.3f + 0.35f * hard, 1.2f, 0.55f * Math.Min(1f, hard + 0.2f), Vector3.Zero);
        AddFoam(on, Vector3.Zero, 1.1f, wide, 1.2f * wide, 0.7f * Math.Min(1f, hard + 0.2f));
    }

    private void Throw(Vector3 from, Vector3 along, int n, float up, float spread, float size, float floor)
    {
        for (int k = 0; k < n; k++)
            AddDrop(from + new Vector3(R(-1f, 1f) * spread, 0f, R(-1f, 1f) * spread), along * R(0.5f, 1.2f) + new Vector3(R(-0.15f, 0.15f), up * R(0.55f, 1.15f), R(-0.15f, 0.15f)),
                floor, size * R(0.7f, 1.3f), wet: true);
    }

    private void AddDrop(Vector3 at, Vector3 way, float floor, float size, bool wet)
    {
        if (_marks.Count >= MaxMarks) return;
        if (wet) _drops++;
        _marks.Add(new Mark { Kind = Kind.Drop, At = at, Way = way, Life = 2f, Size = size, Strength = 0.9f, Floor = floor, Wet = wet });
    }

    private void AddRing(Vector3 at, float from, float grow, float life, float strength, Vector3 way)
    {
        if (_marks.Count >= MaxMarks) return;
        bool bow = way != Vector3.Zero;
        // Near a bank it dies away there instead of running up over it.
        float room = _units.WaterRoom(at, from + grow) + 0.12f;
        if (from + grow > room) (from, grow, life) = (Math.Min(from, room), Math.Max(0f, room - from), life * Math.Clamp(room / (from + grow), 0.35f, 1f));
        _marks.Add(new Mark
        {
            Kind = Kind.Ring, At = at, Life = life * R(0.9f, 1.1f), Size = from, Grow = grow, Strength = strength, Thick = 0.3f,
            Turn = bow ? MathF.Atan2(way.X, way.Z) : R(0f, MathF.Tau), Bow = bow ? 0.75f : 0f,
        });
    }

    private void AddFoam(Vector3 at, Vector3 way, float life, float from, float grow, float strength, bool churned = false)
    {
        if (_marks.Count >= MaxMarks) return;
        _marks.Add(new Mark { Kind = Kind.Foam, At = at, Way = way, Life = life, Size = from, Grow = grow, Strength = strength, Turn = R(0f, MathF.Tau), Thick = churned ? 1f : 0f });
    }

    /// <summary>A cloud of blood spreading in the water and thinning away.</summary>
    private void Bleed(Vector3 at, float from, float grow, float life, float strength)
    {
        if (_marks.Count >= MaxMarks) return;
        _clouds++;
        // Under the foam and the rings.
        _marks.Add(new Mark
        {
            Kind = Kind.Blood, At = at - Vector3.Up * 0.004f, Way = new Vector3(R(-0.05f, 0.05f), 0f, R(-0.05f, 0.05f)), Life = life * R(0.85f, 1.15f),
            Size = from, Grow = grow, Strength = strength, Turn = R(0f, MathF.Tau),
        });
    }

    private static float Mix(float a, float b, float t) => a + (b - a) * t;

    /// <summary>Ages and moves what is out, and lets go of what is over.</summary>
    private void Move(float delta)
    {
        int n = 0, count = _marks.Count;
        for (int k = 0; k < count; k++)
        {
            var m = _marks[k];
            m.Age += delta;
            if (m.Age >= m.Life) continue;
            if (m.Kind == Kind.Drop)
            {
                m.At += m.Way * delta;
                m.Way.Y -= Gravity * delta;
                if (m.At.Y <= m.Floor && m.Way.Y < 0f)
                {
                    // Back into the water: now and then a small ring shows where.
                    if (!m.Wet || _random.Randf() > 0.4f) continue;
                    m = new Mark { Kind = Kind.Ring, At = m.At with { Y = m.Floor }, Life = 0.6f, Size = 0.02f, Grow = 0.13f, Strength = 0.5f, Thick = 0.5f, Turn = m.At.X * 7f };
                }
            }
            else if (m.Kind != Kind.Ring) m.At += m.Way * (delta * MathF.Exp(-m.Age * 1.6f));
            _marks[n++] = m;
        }
        _marks.RemoveRange(n, count - n);
    }

    private void Draw(Vector3 eye)
    {
        int needed = Math.Max(16, _marks.Count + _units.InWater.Count), before = _n;
        if (before == 0 && _marks.Count + _units.InWater.Count == 0) return;
        if (_mesh.InstanceCount < needed)
        {
            int cap = 1 << (int)Math.Ceiling(Math.Log2(needed));
            _mesh.InstanceCount = cap;
            _buffer = new float[cap * FloatsPerInstance];
        }
        _n = 0;
        // Where the water meets each of them: a soft rim of foam, washing up and down a little.
        foreach (var w in _units.InWater)
        {
            if (w.Depth < 0.08f || w.At.DistanceSquaredTo(eye) > Reach * Reach) continue;
            float beat = MathF.Sin(_frame * 0.05f + w.Id * 1.7f), size = w.Wide * (1.25f + 0.08f * beat + 0.12f * w.Speed);
            float far = MathF.Atan2(w.Way.X, w.Way.Y);
            Flat(new Vector3(w.At.X, w.Surface + 0.01f, w.At.Z) + new Vector3(w.Way.X, 0f, w.Way.Y) * (0.25f * w.Height * w.Swim), size, size * (1f + 0.9f * w.Swim), far,
                Foam, Math.Min(0.7f, 0.34f + 0.14f * w.Speed) * (1f - 0.45f * w.Swim), Kind.Foam, 0f, w.Id * 1.3f, 0f);
        }
        for (int k = 0; k < _marks.Count; k++)
        {
            var m = _marks[k];
            float t = m.Age / m.Life;
            if (m.Kind == Kind.Drop)
            {
                Fly(m.At, m.Way, m.Size, eye, m.Strength);
                continue;
            }
            // Bright as it is thrown up, fading as it spreads.
            float size = m.Size + m.Grow * MathF.Sqrt(t), a = m.Strength * (1f - t) * (m.Kind == Kind.Ring ? 1f - 0.5f * t : 1f) * Math.Min(1f, m.Age * 12f);
            // Each a hair above the last, so that none flickers through another.
            Flat(m.At + Vector3.Up * (k * 1e-6f), size, size, m.Turn, m.Kind == Kind.Blood ? Blood : m.Kind == Kind.Ink ? Ink : Foam, a, m.Kind, m.Kind == Kind.Ring ? m.Thick * (1f - 0.6f * t) : m.Thick, m.Turn, m.Bow);
        }
        RenderingServer.MultimeshSetBuffer(_mesh.GetRid(), _buffer);
        _mesh.VisibleInstanceCount = _n;
    }

    /// <summary>One lying flat on the water, <paramref name="wide"/> by <paramref name="far"/> metres from its middle, turned <paramref name="turn"/>.</summary>
    private void Flat(Vector3 at, float wide, float far, float turn, Color c, float alpha, Kind kind, float thick, float seed, float bow)
    {
        float s = MathF.Sin(turn), co = MathF.Cos(turn);
        Write(new Vector3(co, 0f, -s) * wide, Vector3.Up, new Vector3(s, 0f, co) * far, at, c, alpha, kind, thick, seed, bow);
    }

    /// <summary>A drop in the air, seen from <paramref name="eye"/>: long the way it flies.</summary>
    private void Fly(Vector3 at, Vector3 way, float size, Vector3 eye, float alpha)
    {
        var look = (eye - at).Normalized();
        float speed = way.Length();
        var along = speed > 0.05f ? way / speed : Vector3.Up;
        var across = along.Cross(look);
        across = across.LengthSquared() > 1e-4f ? across.Normalized() : Vector3.Right;
        Write(across * size, look, along * (size * (1f + 0.55f * speed)), at, Drop, alpha, Kind.Drop, 0f, 0f, 0f);
    }

    private void Write(Vector3 x, Vector3 y, Vector3 z, Vector3 at, Color c, float alpha, Kind kind, float thick, float seed, float bow)
    {
        if ((_n + 1) * FloatsPerInstance > _buffer.Length) return;
        int o = _n++ * FloatsPerInstance;
        var b = _buffer;
        (b[o], b[o + 1], b[o + 2], b[o + 3]) = (x.X, y.X, z.X, at.X);
        (b[o + 4], b[o + 5], b[o + 6], b[o + 7]) = (x.Y, y.Y, z.Y, at.Y);
        (b[o + 8], b[o + 9], b[o + 10], b[o + 11]) = (x.Z, y.Z, z.Z, at.Z);
        (b[o + 12], b[o + 13], b[o + 14], b[o + 15]) = (c.R, c.G, c.B, Math.Clamp(alpha, 0f, 0.999f));
        (b[o + 16], b[o + 17], b[o + 18], b[o + 19]) = ((float)kind, thick, seed, bow);
    }
}
