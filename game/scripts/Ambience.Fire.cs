using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;

namespace Rts.Game;

/// <summary>
/// What fire and smoke look like wherever they stand still long enough to be part of the place: torches and fire pits, camp
/// fires, wardfires, burning woods and buildings, chimneys. Every fire is a few flat cards turned to the camera, their
/// shape made in the shader from noise drifting upwards: tongues with a red edge, an orange body and a yellow heart that
/// lick, part and reform, sparks climbing out of it, and by night a glow round it. Smoke is a column of soft lumpy puffs
/// lit from above, dark and thick over a big fire, thin and grey over a hearth. (Flames that move with what burns, on a
/// unit or out of a dragon's mouth, are <see cref="CombatRenderer"/>'s.)
/// </summary>
public partial class Ambience
{
    /// <summary>What a card of a fire shows (see the shader): the flames, a spark out of them, the glow round them.</summary>
    private const float FlameCard = 0f, SparkCard = 1f, GlowCard = 2f;

    /// <summary>The fires of camps and braziers (see <see cref="ItemRenderer.Fires"/>), which bring lights of their own.</summary>
    public IReadOnlyList<(Vector3 At, float Size, float Seed, bool Cold)>? CampFires { get; set; }

    /// <summary>The fires, the flames of woods and buildings alight, the fires of camps and wardfires, and the cards and puffs of smoke they are drawn with, for <c>print</c>.</summary>
    public string DescribeFires() => $"fires={_fires.Count} blaze_flames={_blazes.Count} camp_fires={CampFires?.Count ?? 0} fire_cards={_cards} smoke_puffs={_puffs}";

    private int _cards, _puffs;
    private float[] _cardData = Array.Empty<float>(), _puffData = Array.Empty<float>();
    private readonly List<(float Depth, Vector3 At, float Size, float Seed, Fire Kind)> _farToNear = new();

    /// <summary>A fire by itself, one flame of a burning wood's or building's many, or a wardfire.</summary>
    private enum Fire : byte { Lone, Blaze, Cold }

    /// <summary>Hides the fires and the smoke that rise from above the slice.</summary>
    public void SetSlice(float y)
    {
        _flameMat.SetShaderParameter("slice_y", y);
        _smokeMat.SetShaderParameter("slice_y", y);
    }

    private void InitFire()
    {
        _flameMat = new ShaderMaterial { Shader = new Shader { Code = FlameCode } };
        _smokeMat = new ShaderMaterial { Shader = new Shader { Code = SmokeCode } };
        foreach (var m in new[] { _flameMat, _smokeMat }) m.SetShaderParameter("noise", FireNoise());
        _flames = Instances(new QuadMesh { Size = new Vector2(2f, 2f) }, _flameMat);
        _smoke = Instances(new QuadMesh { Size = new Vector2(2f, 2f) }, _smokeMat);
        // A fire shines through the smoke round it.
        _flameMat.RenderPriority = 1;
    }

    /// <summary>
    /// Lays out the cards of every fire and the puffs of every column of smoke, those far from the camera first, so that
    /// what is near is drawn over what is behind it.
    /// </summary>
    private void PlaceFires()
    {
        var eye = GetViewport().GetCamera3D()?.GlobalPosition ?? _rig.GlobalPosition;
        _farToNear.Clear();
        foreach (var (at, size, seed) in _fires) _farToNear.Add((at.DistanceSquaredTo(eye), at, size, seed, Fire.Lone));
        foreach (var (at, size, seed) in _blazes) _farToNear.Add((at.DistanceSquaredTo(eye), at, size, seed, Fire.Blaze));
        if (CampFires != null)
            foreach (var (at, size, seed, cold) in CampFires) _farToNear.Add((at.DistanceSquaredTo(eye), at, size, seed, cold ? Fire.Cold : Fire.Lone));
        _farToNear.Sort((a, b) => b.Depth.CompareTo(a.Depth));
        int most = _farToNear.Count * 7;
        if (_cardData.Length < most * 16) Array.Resize(ref _cardData, most * 16);
        _cards = 0;
        for (int i = 0; i < _farToNear.Count; i++)
        {
            var (_, at, size, seed, kind) = _farToNear[i];
            float crowd = kind == Fire.Blaze ? 1f : 0f, hue = kind == Fire.Cold ? 1f : 0f;
            // A wood alight has a glow for every fourth of its flames and a spark for each; a lone fire, more of both.
            if (kind != Fire.Blaze || i % 4 == 0) Put(_cardData, _cards++, at, size, new Color(seed, GlowCard, crowd, hue));
            Put(_cardData, _cards++, at, size, new Color(seed, FlameCard, crowd, hue));
            int sparks = kind == Fire.Blaze ? 1 : size > 0.5f ? 5 : 2;
            for (int k = 0; k < sparks; k++) Put(_cardData, _cards++, at, size, new Color((seed + k * 0.19f) % 1f, SparkCard, crowd, hue));
        }
        Send(_flames.Multimesh, ref _cardData, _cards);

        _farToNear.Clear();
        foreach (var (at, amount, seed) in _chimneys) _farToNear.Add((at.DistanceSquaredTo(eye), at, amount, seed, Fire.Lone));
        _farToNear.Sort((a, b) => b.Depth.CompareTo(a.Depth));
        _puffs = _farToNear.Count * PuffsPerSource;
        if (_puffData.Length < _puffs * 16) Array.Resize(ref _puffData, _puffs * 16);
        for (int i = 0; i < _puffs; i++)
        {
            var (_, at, amount, seed, _) = _farToNear[i / PuffsPerSource];
            int k = i % PuffsPerSource;
            // Phase, speed, how thick, and a scatter value for this puff.
            Put(_puffData, i, at, 1f, new Color((seed + k / (float)PuffsPerSource) % 1f, 0.12f + 0.03f * seed, amount, (k * 0.37f + seed) % 1f));
        }
        Send(_smoke.Multimesh, ref _puffData, _puffs);
    }

    /// <summary>The most flames of forest fires shown at once, those nearest the camera.</summary>
    private const int MaxWoodFlames = 900;
    /// <summary>The flames of the woods and buildings alight now.</summary>
    private readonly List<(Vector3 At, float Size, float Seed)> _blazes = new();
    // By cells of two blocks a side: how many blocks burn in it, open to the air, and whether one has nothing over it; how
    // big its flame has grown; and by cells of a crown's clump of leaves, how many leaves are left in it.
    private readonly Dictionary<(int X, int Y, int Z), (int Count, bool Top)> _woodAlight = new();
    private readonly Dictionary<(int X, int Y, int Z), float> _woodFlames = new();
    private readonly Dictionary<(int X, int Y, int Z), int> _leavesLeft = new();
    private readonly List<(float Distance, (int X, int Y, int Z) Cell)> _woodOrder = new();

    /// <summary>
    /// Forest fires (see <see cref="Rts.Sim.World.FireSystem"/>): one flame for every two blocks a side of burning wood or
    /// leaves the player can see, open to the air on top or at a side: the bigger the more of them burn, the highest over
    /// the top of the crown. It grows as the fire takes hold and dies down as it burns out. Thick smoke from the tops.
    /// </summary>
    private void AddForestFires()
    {
        if (_sim.Fire.Count == 0 && _woodFlames.Count == 0) return;
        var w = _sim.World;
        _woodAlight.Clear();
        _leavesLeft.Clear();
        foreach (var (x, y, z) in _sim.Fire.All())
        {
            if (!_fog.Sees(x, z)) continue;
            bool top = !BlockInfo.IsSolid(w.Get(x, y + 1, z));
            if (!top && BlockInfo.IsSolid(w.Get(x + 1, y, z)) && BlockInfo.IsSolid(w.Get(x - 1, y, z))
                && BlockInfo.IsSolid(w.Get(x, y, z + 1)) && BlockInfo.IsSolid(w.Get(x, y, z - 1))) continue;
            if (!BlockInfo.IsTrunk(w.Get(x, y, z)) && LeavesRound(x, y, z) < LowPolyFoliage.LeastLeaves) continue; // drawn no more
            var cell = (x >> 1, y >> 1, z >> 1);
            var (count, open) = _woodAlight.GetValueOrDefault(cell);
            _woodAlight[cell] = (count + 1, open | top);
        }
        foreach (var cell in _woodAlight.Keys) _woodFlames.TryAdd(cell, 0f);
        var focus = _rig.GlobalPosition;
        _woodOrder.Clear();
        foreach (var cell in _woodFlames.Keys)
            _woodOrder.Add((new Vector3(cell.X * 2 + 1, cell.Y * 2 + 1, cell.Z * 2 + 1).DistanceSquaredTo(focus / Bs), cell));
        _woodOrder.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        for (int i = 0; i < _woodOrder.Count; i++)
        {
            var cell = _woodOrder[i].Cell;
            var (count, top) = _woodAlight.GetValueOrDefault(cell);
            uint h = (uint)(cell.X * 73856093 ^ cell.Y * 19349663 ^ cell.Z * 83492791);
            float seed = (h % 1000) / 1000f;
            float full = count == 0 ? 0f : (0.8f + 0.16f * count) * (top ? 1.05f + 0.6f * seed : 0.9f);
            float size = Mathf.MoveToward(_woodFlames[cell], full, 0.3f);
            if (size <= 0.05f && count == 0)
            {
                _woodFlames.Remove(cell);
                continue;
            }
            _woodFlames[cell] = size;
            if (i >= MaxWoodFlames) continue;
            var at = new Vector3(cell.X * 2 + 0.6f + 0.8f * seed, cell.Y * 2 + (top ? 1.2f : 0.5f), cell.Z * 2 + 0.6f + 0.8f * (h / 1000 % 1000) / 1000f) * Bs;
            _blazes.Add((at, size, seed));
            if (top && h % 3 == 0 && _chimneys.Count < 300) _chimneys.Add((at + new Vector3(0, 0.6f * size, 0), 1.35f + 0.4f * size, seed));
        }
    }

    // How many leaves are left in the clump of a crown (see LowPolyFoliage) that the block is part of.
    private int LeavesRound(int x, int y, int z)
    {
        const int c = LowPolyFoliage.Clump;
        var cell = (X: x / c, Y: y / c, Z: z / c);
        if (_leavesLeft.TryGetValue(cell, out int left)) return left;
        for (int dy = 0; dy < c; dy++)
        for (int dz = 0; dz < c; dz++)
        for (int dx = 0; dx < c; dx++)
            if (LowPolyFoliage.IsCrown(_sim.World.Get(cell.X * c + dx, cell.Y * c + dy, cell.Z * c + dz))) left++;
        return _leavesLeft[cell] = left;
    }

    private static void Put(float[] data, int i, Vector3 at, float size, Color custom)
    {
        int o = i * 16;
        Array.Clear(data, o, 12);
        data[o] = data[o + 5] = data[o + 10] = size;
        (data[o + 3], data[o + 7], data[o + 11]) = (at.X, at.Y, at.Z);
        (data[o + 12], data[o + 13], data[o + 14], data[o + 15]) = (custom.R, custom.G, custom.B, custom.A);
    }

    private static void Send(MultiMesh mesh, ref float[] data, int count)
    {
        // Room for a quarter more than it needs, so that a spreading fire does not ask for new room every time.
        if (count > mesh.InstanceCount || count < mesh.InstanceCount / 3) mesh.InstanceCount = count + count / 4;
        mesh.VisibleInstanceCount = count;
        if (count == 0) return;
        int size = mesh.InstanceCount * 16;
        if (data.Length < size) Array.Resize(ref data, size);
        RenderingServer.MultimeshSetBuffer(mesh.GetRid(), data.AsSpan(0, size));
    }

    // Three layers of soft noise that repeat without a seam, one in each colour: what the flames and the smoke are shaped by.
    private static ImageTexture? _fireNoise;

    private static ImageTexture FireNoise()
    {
        if (_fireNoise != null) return _fireNoise;
        const int n = 64;
        var data = new byte[n * n * 3];
        var random = new Random(7);
        var sum = new float[n * n];
        for (int layer = 0; layer < 3; layer++)
        {
            Array.Clear(sum);
            float weight = 0.5f;
            for (int cells = 4; cells <= 32; cells *= 2, weight *= 0.5f)
            {
                var at = new float[cells * cells];
                for (int k = 0; k < at.Length; k++) at[k] = random.NextSingle();
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float fx = x * cells / (float)n, fy = y * cells / (float)n;
                    int ix = (int)fx, iy = (int)fy, jx = (ix + 1) % cells, jy = (iy + 1) % cells;
                    float u = Mathf.SmoothStep(0f, 1f, fx - ix), v = Mathf.SmoothStep(0f, 1f, fy - iy);
                    sum[y * n + x] += weight * Mathf.Lerp(Mathf.Lerp(at[iy * cells + ix], at[iy * cells + jx], u), Mathf.Lerp(at[jy * cells + ix], at[jy * cells + jx], u), v);
                }
            }
            float low = float.MaxValue, high = float.MinValue;
            foreach (float s in sum) (low, high) = (Math.Min(low, s), Math.Max(high, s));
            for (int k = 0; k < sum.Length; k++) data[k * 3 + layer] = (byte)(255f * (sum[k] - low) / (high - low));
        }
        var image = Image.CreateFromData(n, n, false, Image.Format.Rgb8, data);
        image.GenerateMipmaps();
        return _fireNoise = ImageTexture.CreateFromImage(image);
    }

    // A fire's cards. Instance data: a seed, what the card shows, whether it is one flame of a great many (1: its foot is lost
    // in the flames below it, so that a wood alight is one fire and not a pattern of flames), and its hue (0 a wood fire,
    // 1 a wardfire's pale blue). The colour is laid over what is behind it and lights it at once (premultiplied): a flame reads
    // against a bright field as well as against the night. (No haze is laid over it: on a card that lets what is behind it
    // through, that would be a pane of white.)
    private const string FlameCode = @"
shader_type spatial;
render_mode unshaded, blend_premul_alpha, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;
uniform sampler2D noise : repeat_enable, filter_linear_mipmap;
uniform float glow = 1.0;
uniform float dark = 0.0;
uniform float slice_y = 100000.0;
uniform vec2 wind_dir = vec2(1.0, 0.0);
uniform float wind = 0.2;
varying flat vec4 v_c;
varying vec2 v_p;
varying float v_live;
void vertex() {
    v_c = INSTANCE_CUSTOM;
    float size = length(MODEL_MATRIX[0].xyz);
    vec3 at = MODEL_MATRIX[3].xyz;
    vec3 cam = INV_VIEW_MATRIX[3].xyz;
    vec3 back = normalize(cam - at);
    vec3 right = INV_VIEW_MATRIX[0].xyz;
    vec3 lean = vec3(wind_dir.x, 0.0, wind_dir.y);
    vec3 p;
    v_live = 1.0;
    if (v_c.y < 0.5) {
        // The flames stand up, tilted some way toward a camera that looks down on them, and lean over with the wind.
        v_p = vec2(VERTEX.x * 0.85, VERTEX.y * 0.85 + 0.72);
        vec3 up = normalize(vec3(0.0, 1.0, 0.0) + INV_VIEW_MATRIX[1].xyz * 0.45);
        p = at + size * (right * v_p.x + up * v_p.y + lean * wind * 0.4 * max(0.0, v_p.y) * v_p.y) + back * 0.22 * size;
    } else if (v_c.y < 1.5) {
        // A spark: climbs out of the fire, wandering, and goes out.
        v_p = VERTEX.xy;
        float t = TIME * (0.34 + 0.3 * fract(v_c.x * 7.31)) + v_c.x * 9.0;
        float k = fract(t);
        float turn = v_c.x * 40.0 + floor(t) * 2.4;
        vec2 off = vec2(cos(turn), sin(turn)) * (0.12 + 0.3 * k) + 0.09 * vec2(sin(k * 9.0 + turn), cos(k * 7.0 + turn));
        p = at + size * vec3(off.x, 0.35 + 1.9 * k * (0.7 + 0.6 * fract(turn)), off.y) + lean * wind * 1.3 * size * k * k;
        v_live = smoothstep(0.0, 0.08, k) * (1.0 - k) * (0.65 + 0.35 * sin(k * 40.0 + turn)) * step(fract(turn * 1.7), 0.75);
        p += (right * VERTEX.x + INV_VIEW_MATRIX[1].xyz * VERTEX.y) * (0.014 + 0.02 * sqrt(size)) * (1.0 - 0.6 * k);
    } else {
        // The glow round it by night, brought toward the camera so that the ground does not cut it off.
        v_p = VERTEX.xy;
        float r = 1.5 * size;
        p = at + vec3(0.0, 0.45 * size, 0.0) + (right * VERTEX.x + INV_VIEW_MATRIX[1].xyz * VERTEX.y) * r + back * r;
        v_live = dark * (0.85 + 0.1 * sin(TIME * 11.0 + v_c.x * 40.0) + 0.05 * sin(TIME * 17.0 + v_c.x * 9.0));
    }
    if (at.y > slice_y || v_live <= 0.0) p = at; // above the slice the player looks at, or nothing to show now
    VERTEX = (inverse(MODEL_MATRIX) * vec4(p, 1.0)).xyz;
}
void fragment() {
    vec3 edge = mix(vec3(0.62, 0.035, 0.004), vec3(0.02, 0.09, 0.75), v_c.w);
    vec3 body = mix(vec3(1.0, 0.2, 0.012), vec3(0.14, 0.46, 1.0), v_c.w);
    vec3 heart = mix(vec3(1.0, 0.68, 0.17), vec3(0.8, 0.94, 1.0), v_c.w);
    if (v_c.y < 0.5) {
        float y = v_p.y;
        float t = TIME * 0.9 + v_c.x * 17.0;
        // Slow noise bends the whole flame, quick noise parts it into tongues, more so the higher; both climb.
        float bend = texture(noise, vec2(v_c.x * 3.7 + v_p.x * 0.2, y * 0.28 - t * 0.55)).r - 0.5;
        float tear = texture(noise, vec2(v_p.x * 1.05 + v_c.x * 5.1 + bend * 0.3, y * 0.36 - t * 0.95)).g;
        float fine = texture(noise, vec2(v_p.x * 1.9 - v_c.x * 2.3, y * 0.8 - t * 1.6)).b;
        float x = v_p.x + bend * 0.8 * smoothstep(0.1, 1.1, y);
        float wide = 0.43 * (1.0 - 0.55 * smoothstep(0.1, 1.4, y));
        float f = 1.0 - length(vec2(x / wide, min(0.0, y - 0.2) / 0.24));
        f -= smoothstep(0.0, 0.55, y) * (1.42 * (0.68 * tear + 0.32 * fine) - 0.3) + 0.4 * y * y - 0.05;
        // The body is not even either: darker folds climb through it.
        float fold = f - 0.34 * (0.5 * tear + 0.5 * fine) * (1.0 + 0.8 * v_c.z);
        float a = smoothstep(0.0, 0.16, f);
        if (a < 0.004) discard;
        vec3 c = mix(edge, body, smoothstep(0.0, 0.24, min(f, fold + 0.12)));
        c = mix(c, heart, smoothstep(0.2 - 0.06 * v_c.z, 0.62 - 0.1 * v_c.z, fold) * (1.0 - 0.15 * v_c.z));
        // The foot of the flame is thin and see-through, its tips the colour of embers.
        float foot = smoothstep(-0.1, mix(0.16, 0.55, v_c.z), y);
        ALBEDO = c * glow * a * mix(0.55 + 0.45 * foot, foot, v_c.z);
        ALPHA = a * 0.9 * foot * smoothstep(0.0, 0.3, f);
    } else if (v_c.y < 1.5) {
        float d = 1.0 - length(v_p);
        if (d <= 0.0 || v_live <= 0.0) discard;
        float a = smoothstep(0.0, 0.5, d) * v_live;
        ALBEDO = mix(body, heart, smoothstep(0.45, 0.9, d)) * glow * 1.4 * a;
        ALPHA = a * 0.6;
    } else {
        float d = clamp(1.0 - length(v_p), 0.0, 1.0);
        ALBEDO = body * 0.38 * d * d * v_live;
        ALPHA = 0.0;
    }
}
";

    // A puff of smoke: rises, swells, drifts with the wind and thins away, each a little behind the last. Instance data:
    // its phase, its speed, how thick the smoke is (over 1: a big fire's, dark, high and wide), and a scatter value.
    private const string SmokeCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
uniform sampler2D noise : repeat_enable, filter_linear_mipmap;
uniform vec3 tint : source_color = vec3(0.6);
uniform vec2 wind_dir = vec2(1.0, 0.0);
uniform float wind = 0.2;
uniform float slice_y = 100000.0;
varying flat vec4 v_c;
varying vec3 v_p;
varying float v_big;
void vertex() {
    v_c = INSTANCE_CUSTOM;
    float ph = fract(TIME * v_c.y + v_c.x);
    v_big = clamp(v_c.z - 1.0, 0.0, 1.2);
    float rise = (0.15 + ph * (3.6 - 1.8 * wind)) * (1.0 + 0.5 * v_big);
    vec2 drift = wind_dir * (0.25 + 2.8 * wind) * ph * ph * (1.0 + 0.4 * v_big)
        + vec2(sin(ph * 6.0 + v_c.w * 30.0), cos(ph * 5.0 + v_c.w * 11.0)) * 0.14 * ph * (1.0 + v_big);
    float r = mix(0.16, 0.62, sqrt(ph)) * mix(0.75, 1.0, min(v_c.z, 1.0)) * (1.0 + 0.55 * v_big);
    vec3 p = MODEL_MATRIX[3].xyz + vec3(drift.x, rise, drift.y)
        + (INV_VIEW_MATRIX[0].xyz * VERTEX.x + INV_VIEW_MATRIX[1].xyz * VERTEX.y) * r;
    if (MODEL_MATRIX[3].y > slice_y) p = MODEL_MATRIX[3].xyz;
    v_p = vec3(VERTEX.xy, ph);
    VERTEX = (inverse(MODEL_MATRIX) * vec4(p, 1.0)).xyz;
}
void fragment() {
    float ph = v_p.z;
    // Each puff is cut out of the noise at a place of its own, turning slowly as it goes.
    float turn = v_c.w * 6.283 + ph * (v_c.w - 0.5) * 2.4;
    vec2 q = mat2(vec2(cos(turn), sin(turn)), vec2(-sin(turn), cos(turn))) * v_p.xy;
    float lump = texture(noise, q * 0.24 + vec2(v_c.w * 3.1, v_c.w * 7.7)).r;
    float fine = texture(noise, q * 0.55 + vec2(v_c.w * 5.3, -ph * 0.3)).g;
    float f = 1.0 - length(v_p.xy) - 0.75 * (0.65 * lump + 0.35 * fine) + 0.18;
    float a = smoothstep(0.0, 0.42, f) * smoothstep(0.0, 0.1, ph) * pow(1.0 - ph, 1.2) * min(v_c.z, 1.25);
    if (a < 0.004) discard;
    // Lit from above, darker in its folds and beneath; sooty over a big fire, whose light still warms the first of it.
    float light = 0.8 + 0.24 * v_p.y + 0.3 * (fine - 0.5);
    vec3 c = tint * light * mix(1.0, 0.42, smoothstep(0.15, 0.9, v_big) * (1.0 - 0.45 * ph));
    ALBEDO = c + vec3(0.85, 0.28, 0.05) * smoothstep(0.1, 0.4, v_big) * pow(1.0 - ph, 9.0) * 0.6;
    ALPHA = clamp(a * mix(0.6, 0.85, min(1.0, v_big)), 0.0, 1.0);
}
";
}
