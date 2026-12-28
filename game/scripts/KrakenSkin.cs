using System;
using Godot;
using static Rts.Game.KrakenBody;

namespace Rts.Game;

/// <summary>
/// What a kraken looks like: its <see cref="KrakenBody"/> covered every frame it is up in one skin, eight arms and a
/// mantle in rings of faces, mottled and spotted by its shader, with suckers down the inside of every arm, two eyes with
/// slits that follow what it is after under lids that narrow and blink, and barnacles on its back. Its spots light up
/// blue as it grips, and all colour goes out of it as it dies.
/// </summary>
public sealed partial class KrakenSkin : Node3D
{
    private const int Sides = 9, Round = 22, RibRings = 33;
    /// <summary>Rings of faces along an arm: two for each of its points but the last, so that it is round where it is wound tight.</summary>
    private const int Rings = 2 * Points - 1;
    private const int BitFloats = 20; // 12 transform + 4 colour + 4 custom
    private const float EyeSize = 0.37f, EyeOut = 0.8f;

    private const string SkinCode = @"
shader_type spatial;
render_mode cull_back;
uniform float slice_y = 100000.0;
uniform float glow = 0.0;
uniform float drained = 0.0;
uniform float hurt = 0.0;
varying float v_world_y;
float hash(vec2 p) {
    vec3 q = fract(vec3(p.xyx) * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}
float noise(vec2 p) {
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}
void vertex() {
    v_world_y = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
}
void fragment() {
    if (v_world_y > slice_y) discard;
    // How far it is the underside, how thick with spots, and how the light in them runs along it.
    float under = COLOR.r, spotted = COLOR.g, along = COLOR.b;
    vec2 p = UV;
    float n = 0.62 * noise(p * 0.9 + 3.1) + 0.38 * noise(p * 2.3);
    vec3 dark = vec3(0.095, 0.014, 0.03), mid = vec3(0.30, 0.045, 0.058), pale = vec3(0.60, 0.29, 0.235);
    vec3 skin = mix(dark, mid, smoothstep(0.28, 0.72, n));
    skin = mix(skin, vec3(0.42, 0.10, 0.075), 0.7 * smoothstep(0.62, 0.9, n));
    // Spots of all sizes, each with a ring round it.
    vec2 at = p * 1.25, cell = floor(at);
    float near = 9.0, who = 0.0;
    for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) {
        vec2 g = cell + vec2(float(x), float(y));
        float h = hash(g);
        float d = length(g + 0.2 + 0.6 * vec2(h, hash(g + 17.0)) - at) / (0.6 + 0.7 * hash(g + 5.0));
        if (d < near) { near = d; who = h; }
    }
    float has = step(0.4, who) * spotted * (1.0 - under);
    float spot = smoothstep(0.33, 0.27, near) * has;
    float ring = smoothstep(0.07, 0.02, abs(near - 0.36)) * has;
    skin = mix(skin, dark * 0.55, 0.85 * spot);
    skin = mix(skin, pale * 0.62, 0.35 * ring);
    skin = mix(skin, pale * (0.8 + 0.3 * n), smoothstep(0.25, 0.8, under));
    // The rings light up in waves running out along the arms.
    float lit = glow * ring * (0.35 + 0.65 * smoothstep(0.1, 1.0, sin(along - TIME * 7.0)));
    // Struck, it goes pale for a moment; dying, for good.
    skin = mix(skin, vec3(0.52, 0.34, 0.31) * (0.75 + 0.4 * n), max(0.55 * hurt * (1.0 - under), 0.0));
    skin = mix(skin, vec3(0.44, 0.40, 0.38) * (0.6 + 0.55 * n) * (1.0 - 0.35 * spot), 0.88 * drained);
    ALBEDO = skin;
    EMISSION = vec3(0.05, 0.55, 0.95) * lit * (1.0 - drained);
    // Wet all over, and a little flat in its faces, as everything in this world is.
    vec3 face = normalize(cross(dFdx(VERTEX), dFdy(VERTEX)));
    if (dot(face, VIEW) < 0.0) face = -face;
    NORMAL = normalize(mix(NORMAL, face, 0.22));
    ROUGHNESS = mix(0.4, 0.6, under);
    SPECULAR = 0.38;
    RIM = 0.35;
    RIM_TINT = 0.7;
}
";

    // Suckers, eyes, lids and barnacles: plain coloured faces, an eye painted by which way it looks.
    private const string BitCode = @"
shader_type spatial;
render_mode cull_back;
uniform float slice_y = 100000.0;
varying float v_world_y;
varying vec3 v_local;
varying flat vec4 v_kind;
void vertex() {
    v_world_y = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
    v_local = VERTEX;
    v_kind = INSTANCE_CUSTOM;
}
void fragment() {
    if (v_world_y > slice_y) discard;
    vec3 c = COLOR.rgb;
    ROUGHNESS = 0.4;
    SPECULAR = 0.5;
    if (v_kind.x > 0.5) {
        // An eye: a gold iris, streaked, dark round its edge, with a slit across it that opens and narrows (v_kind.y).
        vec3 n = normalize(v_local);
        float out_ = acos(clamp(n.z, -1.0, 1.0)), turn = atan(n.y, n.x);
        float streak = 0.8 + 0.2 * sin(turn * 23.0) * sin(turn * 9.0 + 1.0);
        vec3 iris = mix(vec3(1.0, 0.62, 0.05), vec3(0.75, 0.22, 0.02), smoothstep(0.2, 0.95, out_)) * streak;
        iris = mix(iris, vec3(0.42, 0.40, 0.36), 0.8 * v_kind.z);
        float slit = length(vec2(n.x / 0.62, n.y / mix(0.07, 0.42, v_kind.y)));
        float black = smoothstep(1.08, 0.94, slit);
        c = mix(iris, vec3(0.03, 0.012, 0.015), smoothstep(0.93, 1.02, out_));
        c = mix(c, vec3(0.004), black);
        EMISSION = iris * (0.4 * (1.0 - v_kind.z)) * (1.0 - black) * smoothstep(1.0, 0.9, out_);
        ROUGHNESS = 0.06;
        SPECULAR = 0.8;
    }
    ALBEDO = c;
}
";

    private static readonly Color Sucker = new(0.66f, 0.42f, 0.35f), Lid = new(0.13f, 0.022f, 0.036f), Barnacle = new(0.42f, 0.40f, 0.34f), Drained = new(0.45f, 0.42f, 0.40f);

    private static Shader? _skinShader, _bitShader;
    private static ArrayMesh? _suckerMesh, _barnacleMesh, _lidMesh;
    private static SphereMesh? _eyeMesh;

    private readonly ShaderMaterial _skin, _bits;
    private readonly ArrayMesh _mesh = new();
    private readonly MeshInstance3D _shown;
    private readonly Batch _suckers, _eyes, _lids, _barnacles;
    private readonly Godot.Collections.Array _arrays = new();
    private readonly Vector3[] _at, _normal;
    private readonly Vector2[] _uv;
    private readonly Color[] _color;
    private readonly int[] _faces;
    private readonly float[] _suckerPlaces;
    private readonly int _id;

    /// <summary>How brightly its rings glow, how pale it is from a blow, and how far it has gone grey in death (0..1).</summary>
    public float Glow, Hurt, Gone;
    /// <summary>What it looks at, and how far its eyes are open (1 as it stares, 0 shut) and its slits (0..1).</summary>
    public Vector3 Looks;
    public float Open = 1f, Wide = 0.3f;
    /// <summary>How low its brows are drawn (0..1).</summary>
    public float Anger;
    private readonly Vector3[] _looking = new Vector3[2];

    /// <summary>One kind of small thing on it, drawn many times over.</summary>
    private sealed class Batch
    {
        public readonly MultiMesh Mesh;
        public readonly float[] Buffer;
        public int Count;

        public Batch(Node3D owner, Mesh mesh, Material material, int most, bool shadow)
        {
            Mesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, Mesh = mesh, InstanceCount = most };
            Buffer = new float[most * BitFloats];
            Shown = new MultiMeshInstance3D
            {
                Multimesh = Mesh, MaterialOverride = material,
                CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
            };
            owner.AddChild(Shown);
        }

        public readonly MultiMeshInstance3D Shown;

        public void Add(Vector3 x, Vector3 y, Vector3 z, Vector3 at, Color c, float kind = 0f, float a = 0f, float b = 0f)
        {
            int o = Count * BitFloats;
            if (o + BitFloats > Buffer.Length) return;
            Count++;
            (Buffer[o], Buffer[o + 1], Buffer[o + 2], Buffer[o + 3]) = (x.X, y.X, z.X, at.X);
            (Buffer[o + 4], Buffer[o + 5], Buffer[o + 6], Buffer[o + 7]) = (x.Y, y.Y, z.Y, at.Y);
            (Buffer[o + 8], Buffer[o + 9], Buffer[o + 10], Buffer[o + 11]) = (x.Z, y.Z, z.Z, at.Z);
            (Buffer[o + 12], Buffer[o + 13], Buffer[o + 14], Buffer[o + 15]) = (c.R, c.G, c.B, 1f);
            (Buffer[o + 16], Buffer[o + 17], Buffer[o + 18], Buffer[o + 19]) = (kind, a, b, 0f);
        }

        public void Send(Aabb box)
        {
            RenderingServer.MultimeshSetBuffer(Mesh.GetRid(), Buffer);
            Mesh.VisibleInstanceCount = Count;
            Shown.CustomAabb = box;
            Count = 0;
        }
    }

    public KrakenSkin(int id)
    {
        _id = id;
        _skinShader ??= new Shader { Code = SkinCode };
        _bitShader ??= new Shader { Code = BitCode };
        _skin = new ShaderMaterial { Shader = _skinShader };
        _bits = new ShaderMaterial { Shader = _bitShader };
        _shown = new MeshInstance3D { Mesh = _mesh, MaterialOverride = _skin };
        AddChild(_shown);
        _suckers = new Batch(this, _suckerMesh ??= SuckerShape(), _bits, 520, false);
        _eyes = new Batch(this, _eyeMesh ??= new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 20, Rings = 12 }, _bits, 2, false);
        _lids = new Batch(this, _lidMesh ??= LidShape(), _bits, 4, true);
        _barnacles = new Batch(this, _barnacleMesh ??= BarnacleShape(), _bits, 40, false);

        int arm = Rings * (Sides + 1) + 1, verts = Arms * arm + RibRings * (Round + 1);
        (_at, _normal, _uv, _color) = (new Vector3[verts], new Vector3[verts], new Vector2[verts], new Color[verts]);
        _faces = new int[Arms * ((Rings - 1) * Sides * 6 + Sides * 3) + (RibRings - 1) * Round * 6];
        int f = 0;
        void Quad(int a, int b, int c, int d) { (_faces[f], _faces[f + 1], _faces[f + 2], _faces[f + 3], _faces[f + 4], _faces[f + 5]) = (a, b, c, b, d, c); f += 6; }
        for (int a = 0; a < Arms; a++)
        {
            int first = a * arm;
            for (int n = 0; n + 1 < Rings; n++)
                for (int k = 0; k < Sides; k++) Quad(first + n * (Sides + 1) + k, first + (n + 1) * (Sides + 1) + k, first + n * (Sides + 1) + k + 1, first + (n + 1) * (Sides + 1) + k + 1);
            int last = first + (Rings - 1) * (Sides + 1);
            for (int k = 0; k < Sides; k++) (_faces[f++], _faces[f++], _faces[f++]) = (last + k, first + arm - 1, last + k + 1);
        }
        int bag = Arms * arm;
        for (int n = 0; n + 1 < RibRings; n++)
            for (int k = 0; k < Round; k++) Quad(bag + n * (Round + 1) + k, bag + (n + 1) * (Round + 1) + k, bag + n * (Round + 1) + k + 1, bag + (n + 1) * (Round + 1) + k + 1);

        // Suckers closer and closer together as they get smaller towards the tip.
        var places = new System.Collections.Generic.List<float>();
        for (float s = 0.7f; s < ArmLength - 0.12f;)
        {
            places.Add(s);
            s += Math.Max(0.075f, 0.84f * Radius(s / ArmLength));
        }
        _suckerPlaces = places.ToArray();
        _arrays.Resize((int)Mesh.ArrayType.Max);
    }

    public void SetSlice(float y)
    {
        _skin.SetShaderParameter("slice_y", y);
        _bits.SetShaderParameter("slice_y", y);
    }

    /// <summary>Covers <paramref name="body"/> as it is now. <paramref name="dt"/>: seconds since it was last covered.</summary>
    public void Cover(KrakenBody body, float dt, float time)
    {
        var lo = body.Rib[0];
        var hi = lo;
        int v = 0;
        for (int a = 0; a < Arms; a++) CoverArm(body.Arm8[a], a, ref v, ref lo, ref hi, time);
        CoverMantle(body, v, ref lo, ref hi, dt, time);

        _arrays[(int)Mesh.ArrayType.Vertex] = _at;
        _arrays[(int)Mesh.ArrayType.Normal] = _normal;
        _arrays[(int)Mesh.ArrayType.TexUV] = _uv;
        _arrays[(int)Mesh.ArrayType.Color] = _color;
        _arrays[(int)Mesh.ArrayType.Index] = _faces;
        _mesh.ClearSurfaces();
        _mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, _arrays);
        var box = new Aabb(lo - Vector3.One * 0.6f, hi - lo + Vector3.One * 1.2f);
        _shown.CustomAabb = box;
        _suckers.Send(box);
        _eyes.Send(box);
        _lids.Send(box);
        _barnacles.Send(box);
        _skin.SetShaderParameter("glow", Glow);
        _skin.SetShaderParameter("hurt", Hurt);
        _skin.SetShaderParameter("drained", Gone);
    }

    private void CoverArm(Arm arm, int a, ref int v, ref Vector3 lo, ref Vector3 hi, float time)
    {
        float along = 7.3f * a;
        int sucker = 0;
        var tint = Sucker.Lerp(Drained, 0.8f * Gone);
        Vector3 inner = Vector3.Zero, across = Vector3.Zero, way = Vector3.Up, was = Vector3.Zero, wasInner = Vector3.Zero, wasAcross = Vector3.Zero;
        float wasThick = Thick;
        const float gap = 0.5f * Step;
        for (int n = 0; n < Rings; n++)
        {
            var p = On(arm.At, n);
            way = (On(arm.At, Math.Min(Rings - 1, n + 1)) - On(arm.At, Math.Max(0, n - 1))).Normalized();
            // Its suckers face where they are meant to, as nearly as lies across it; where that is along it, where they faced before.
            var face_ = arm.Inner[n / 2].Lerp(arm.Inner[Math.Min(Points - 1, (n + 1) / 2)], 0.5f);
            var want = face_ - way * face_.Dot(way);
            if (n > 0) want = want * 0.8f + (inner - way * inner.Dot(way));
            inner = want.LengthSquared() > 1e-6f ? want.Normalized() : way.Cross(Vector3.Right).Normalized();
            across = way.Cross(inner);
            float u = n / (Rings - 1f), thick = Radius(u);
            // Muscle bunching along it as it grips.
            thick *= 1f + 0.16f * arm.Grip * MathF.Sin(0.85f * n - 6.5f * time) * Math.Min(1f, 3f * (1f - u));
            along += gap / Math.Max(0.06f, thick);
            lo = lo.Min(p);
            hi = hi.Max(p);
            for (int k = 0; k <= Sides; k++, v++)
            {
                // From the middle of the underside, round the back, to there again.
                float turn = k * MathF.Tau / Sides, c = MathF.Cos(turn), s = MathF.Sin(turn);
                var out_ = inner * (c > 0f ? 0.78f * c : c) + across * s;
                _at[v] = p + out_ * thick;
                _normal[v] = (inner * c + across * s).Normalized();
                _uv[v] = new Vector2(along, turn * 1.2f);
                _color[v] = new Color(Math.Clamp(1.25f * c + 0.15f, 0f, 1f), Math.Clamp(1.6f - 1.7f * u, 0f, 1f), 0.3f * n, 1f);
            }
            // Two rows of suckers.
            while (n > 0 && sucker < _suckerPlaces.Length && _suckerPlaces[sucker] <= n * gap)
            {
                float t = _suckerPlaces[sucker++] / gap - (n - 1);
                var at = was.Lerp(p, t);
                var face = wasInner.Lerp(inner, t).Normalized();
                var side = wasAcross.Lerp(across, t).Normalized();
                float r = Mix(wasThick, thick, t), size = 0.40f * r;
                for (int row = -1; row <= 1; row += 2)
                {
                    var up = (face * 0.9f + side * (0.42f * row)).Normalized();
                    var x = way.Cross(up).Normalized();
                    _suckers.Add(x * size, up * size, x.Cross(up) * size, at + face * (0.70f * r) + side * (0.43f * row * r), tint);
                }
            }
            (was, wasInner, wasAcross, wasThick) = (p, inner, across, thick);
        }
        (_at[v], _normal[v], _uv[v], _color[v]) = (arm.At[Points - 1] + way * Thin, way, new Vector2(along + 1f, 0f), new Color(0.5f, 0f, 0f, 1f));
        v++;
    }

    /// <summary>Ring <paramref name="n"/> along an arm: at one of its points, or half way round the curve to the next.</summary>
    private static Vector3 On(Vector3[] at, int n)
    {
        int i = n / 2;
        if ((n & 1) == 0) return at[i];
        return (at[i] + at[i + 1]) * 0.5625f - (at[Math.Max(0, i - 1)] + at[Math.Min(at.Length - 1, i + 2)]) * 0.0625f;
    }

    /// <summary>How wide the mantle is at each of its <see cref="Ribs"/> (metres from its middle): its skirt, the narrows by the eyes, its bag.</summary>
    private static readonly float[] Wide_ = { 1.72f, 1.42f, 1.2f, 1.13f, 1.12f, 1.27f, 1.22f, 0.78f, 0.1f };

    private void CoverMantle(KrakenBody body, int first, ref Vector3 lo, ref Vector3 hi, float dt, float time)
    {
        int v = first;
        float along = 40f;
        var front = body.Front;
        Span<Vector3> eyeAt = stackalloc Vector3[2];
        Span<Vector3> eyeOut = stackalloc Vector3[2];
        Vector3 eyeUp = Vector3.Up;
        for (int j = 0; j < RibRings; j++)
        {
            float x = j / (RibRings - 1f) * (Ribs - 1);
            int i = Math.Min(Ribs - 2, (int)x);
            float t = x - i;
            Vector3 a = body.Rib[Math.Max(0, i - 1)], b = body.Rib[i], c = body.Rib[i + 1], d = body.Rib[Math.Min(Ribs - 1, i + 2)];
            var p = b.CubicInterpolate(c, a, d, t);
            float wide = Mathf.CubicInterpolate(Wide_[i], Wide_[i + 1], Wide_[Math.Max(0, i - 1)], Wide_[Math.Min(Ribs - 1, i + 2)], t);
            if (j == RibRings - 1) wide = 0.02f;
            else if (x > EyeRib + 0.5f) wide *= body.Full;
            var way = (c - b).Normalized().Lerp(((i + 2 < Ribs ? body.Rib[i + 2] : c) - b).Normalized(), 0.5f * t).Normalized();
            var ahead = (front - way * front.Dot(way)).Normalized();
            var across = way.Cross(ahead);
            // Flattened as it swims, top to bottom (its front is then up).
            float deep = body.Flat;
            along += (j == 0 ? 0f : p.DistanceTo(_centre)) * 2.3f;
            _centre = p;
            lo = lo.Min(p);
            hi = hi.Max(p);
            for (int k = 0; k <= Round; k++, v++)
            {
                float turn = k * MathF.Tau / Round, co = MathF.Cos(turn), si = MathF.Sin(turn);
                // Lumps and folds, brows over its eyes, and flutes down its bag.
                float lump = 1f + 0.05f * (Chance(j * 31 + _id, k % Round) - 0.5f) * 2f;
                float brow = MathF.Exp(-Sq((x - EyeRib - 0.62f) / 0.42f)) * (MathF.Exp(-Sq((turn - 0.85f) / 0.3f)) + MathF.Exp(-Sq((MathF.Tau - turn - 0.85f) / 0.3f)));
                float flute = x > 4f ? 0.03f * MathF.Cos(6f * turn) * Math.Min(1f, x - 4f) : 0f;
                float r = wide * (lump + 0.16f * brow + flute);
                var out_ = ahead * (co * deep) + across * si;
                _at[v] = p + out_ * r;
                _normal[v] = Vector3.Zero;
                // The seam down its back.
                float round = (k <= Round / 2 ? turn : turn - MathF.Tau) + MathF.PI;
                _uv[v] = new Vector2(along, 2.6f * round);
                _color[v] = new Color(x < 1.2f ? 0.55f * (1f - x / 1.2f) : 0f, 1f, 0.5f * j, 1f);
            }
            if (j == (int)MathF.Round((RibRings - 1f) * EyeRib / (Ribs - 1f)))
            {
                eyeUp = way;
                for (int e = 0; e < 2; e++)
                {
                    float turn = (e == 0 ? 1f : -1f) * 0.86f;
                    var out_ = (ahead * MathF.Cos(turn) * deep + across * MathF.Sin(turn));
                    (eyeAt[e], eyeOut[e]) = (p + out_ * (wide * 0.96f), out_.Normalized());
                }
            }
        }
        Normals(first, v);
        CoverEyes(eyeAt, eyeOut, eyeUp, dt);
        // Barnacles on its back.
        for (int k = 0; k < 26; k++)
        {
            int j = 12 + (int)(16f * Chance(_id, k + 40)), side = 4 + (int)((Round - 8) * Chance(_id, k + 80));
            int at = first + j * (Round + 1) + side;
            float size = 0.035f + 0.07f * Chance(_id, k + 120) * Chance(_id, k + 160);
            var up = _normal[at];
            var x = up.Cross(Vector3.Right).LengthSquared() > 0.01f ? up.Cross(Vector3.Right).Normalized() : up.Cross(Vector3.Back).Normalized();
            var by = (_at[at + Round + 1] - _at[at]) * Chance(_id, k + 200) * 0.9f + (_at[at + 1] - _at[at]) * Chance(_id, k + 240) * 0.9f;
            _barnacles.Add(x * size, up * (size * 1.2f), x.Cross(up) * size, _at[at] + by - up * 0.015f, Barnacle);
        }
    }
    private Vector3 _centre;

    private static float Sq(float x) => x * x;

    /// <summary>Its faces' normals gathered at the points they share (and across the seam).</summary>
    private void Normals(int first, int end)
    {
        for (int f = _faces.Length - (RibRings - 1) * Round * 6; f < _faces.Length; f += 3)
        {
            int a = _faces[f], b = _faces[f + 1], c = _faces[f + 2];
            var n = (_at[c] - _at[a]).Cross(_at[b] - _at[a]);
            _normal[a] += n;
            _normal[b] += n;
            _normal[c] += n;
        }
        for (int v = first; v < end; v += Round + 1)
        {
            var seam = _normal[v] + _normal[v + Round];
            (_normal[v], _normal[v + Round]) = (seam, seam);
        }
        for (int v = first; v < end; v++) _normal[v] = _normal[v].LengthSquared() > 1e-12f ? _normal[v].Normalized() : Vector3.Up;
    }

    private void CoverEyes(ReadOnlySpan<Vector3> at, ReadOnlySpan<Vector3> facing, Vector3 up, float dt)
    {
        var lid = Lid.Lerp(Drained * 0.8f, 0.8f * Gone);
        for (int e = 0; e < 2; e++)
        {
            // It turns towards what it looks at as far as it goes, in small quick starts.
            var want = (Looks - at[e]).Normalized();
            float open = want.Dot(facing[e]);
            const float most = 0.78f;
            if (open < most) want = (facing[e] * most + (want - facing[e] * open).Normalized() * MathF.Sqrt(1f - most * most)).Normalized();
            _looking[e] = _looking[e] == Vector3.Zero ? want : _looking[e].Lerp(want, 1f - MathF.Exp(-14f * dt)).Normalized();
            var z = _looking[e];
            var x = up.Cross(z).Normalized();
            var y = z.Cross(x);
            var middle = at[e] + facing[e] * (EyeSize * (EyeOut - 1f));
            _eyes.Add(x * EyeSize, y * EyeSize, z * EyeSize, middle, Colors.White, 1f, Wide, Gone);
            // Two lids, each half a shell turned about the eye: the upper one drawn down slantwise in anger.
            var ox = up.Cross(facing[e]).Normalized();
            var oy = facing[e].Cross(ox);
            float slant = (e == 0 ? 1f : -1f) * 0.34f * Anger;
            var sx = ox * MathF.Cos(slant) + oy * MathF.Sin(slant);
            var sy = oy * MathF.Cos(slant) - ox * MathF.Sin(slant);
            float upper = Mix(0.02f, Mix(0.85f, 0.42f, Anger), Open), lower = Mix(0.02f, Mix(0.75f, 0.45f, Anger), Open);
            Shell(middle, sx, sy, facing[e], upper, 1.13f);
            Shell(middle, ox, -oy, facing[e], lower, 1.09f);
            void Shell(Vector3 m, Vector3 lx, Vector3 ly, Vector3 out_, float by, float big)
            {
                // Its pole straight up (or down) as it is shut, tipped back over the eye as it opens.
                var pole = ly * MathF.Cos(by) - out_ * MathF.Sin(by);
                float size = EyeSize * big;
                _lids.Add(lx * size, pole * size, lx.Cross(pole) * size, m, lid);
            }
        }
    }

    // ---- Shapes --------------------------------------------------------------------------------------------------

    /// <summary>A shape turned about the y axis from rings of (radius, height, shade), its faces flat.</summary>
    private static ArrayMesh Turned(int sides, params (float R, float Y, float Shade)[] rings)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 P(int n, int k) => new(rings[n].R * MathF.Cos(k * MathF.Tau / sides), rings[n].Y, rings[n].R * MathF.Sin(k * MathF.Tau / sides));
        void Tri(int na, int ka, int nb, int kb, int nc, int kc)
        {
            Vector3 a = P(na, ka), b = P(nb, kb), c = P(nc, kc);
            var n = (c - a).Cross(b - a);
            if (n.LengthSquared() < 1e-10f) return;
            st.SetNormal(n.Normalized());
            foreach (var (p, r) in new[] { (a, na), (b, nb), (c, nc) })
            {
                float s = rings[r].Shade;
                st.SetColor(new Color(s, s, s));
                st.AddVertex(p);
            }
        }
        for (int n = 0; n + 1 < rings.Length; n++)
            for (int k = 0; k < sides; k++)
            {
                Tri(n, k, n, k + 1, n + 1, k);
                Tri(n + 1, k, n, k + 1, n + 1, k + 1);
            }
        return st.Commit();
    }

    private static ArrayMesh SuckerShape() => Turned(8, (0.8f, -0.2f, 0.8f), (1f, 0.3f, 1f), (0.86f, 0.46f, 1.12f), (0.55f, 0.34f, 0.62f), (0.3f, 0.12f, 0.3f), (0f, 0.08f, 0.22f));
    private static ArrayMesh BarnacleShape() => Turned(6, (1f, 0f, 0.75f), (0.62f, 0.75f, 1.05f), (0.42f, 0.78f, 1.1f), (0.3f, 0.35f, 0.25f), (0f, 0.3f, 0.2f));
    private static ArrayMesh LidShape()
    {
        var rings = new (float, float, float)[7];
        for (int n = 0; n < 7; n++)
        {
            float a = n * MathF.PI / 12f - 0.04f;
            rings[n] = (n == 6 ? 0f : MathF.Cos(a), MathF.Sin(a), n == 0 ? 0.7f : 1f + 0.12f * (n % 2));
        }
        return Turned(16, rings);
    }
}
