using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// Draws the oozes (see <c>CombatSystem.Oozes.cs</c>) as wobbling heaps of green jelly instead of voxel models: each a
/// translucent, faceted blob with a darker heart and bubbles rising through it, squashing and stretching as it creeps,
/// drawing back and slapping forward as it strikes, quivering when struck, leaving a glistening slime trail, and swollen
/// round whoever it holds (UnitRenderer draws the swallowed curled up and floating inside it). Its moments: a split throws
/// the pieces apart with a pop and a spray of droplets; fire or magic boils it away in steam and embers; a swallow is a
/// gulp and a ring of spatter; the swallowed bursting out alive, a splash; a death, a spreading puddle. The pools bubble.
/// Only what you see is drawn. Look only: it reads the core and changes nothing.
/// </summary>
public partial class OozeRenderer : Node3D
{
    private const int FloatsPerInstance = 16; // 12 transform + 4 colour
    private const float SplitSeconds = 0.55f, BurnSeconds = 1.1f, SplashSeconds = 0.9f, PuddleSeconds = 6f, TrailSeconds = 7f;
    private const int Droplets = 14;

    private static readonly Color Jelly = new(0.36f, 0.82f, 0.24f, 0.62f), JellyDeep = new(0.16f, 0.5f, 0.12f, 0.75f);
    private static readonly Color Heart = new(0.1f, 0.32f, 0.08f), Bubble = new(0.78f, 1f, 0.6f), Shine = new(0.95f, 1f, 0.9f);
    private static readonly Color Slime = new(0.3f, 0.62f, 0.2f, 0.55f), Char = new(0.12f, 0.1f, 0.08f, 0.85f);
    private static readonly Color Steam = new(0.82f, 0.84f, 0.8f, 0.5f), Ember = new(1f, 0.55f, 0.12f), PoolGreen = new(0.3f, 0.7f, 0.2f, 0.7f);

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private MultiMesh _jelly = null!, _solid = null!;
    private float[] _jellyBuf = Array.Empty<float>(), _solidBuf = Array.Empty<float>();
    private int _jellyCount, _solidCount;
    private float _time;
    private int _drawn, _splits, _burns;

    // Per ooze id: the squash-and-stretch phase, the quiver from blows, the last hit point count seen and where the trail last dropped.
    private readonly Dictionary<int, Body> _bodies = new();
    // Slime left on the ground: where, when (seconds of this renderer's clock) and how wide.
    private readonly List<(Vector3 At, float Since, float Size)> _trail = new();

    private struct Body
    {
        public float Phase, Quiver, QuiverV, Swell;
        public int Hp;
        public Vector3 LastDrop;
        public bool Seen;
    }

    public void Init(Simulation sim, FogOfWar fog)
    {
        _sim = sim;
        _fog = fog;
        var worldBox = new Aabb(new Vector3(-8, -8, -8),
            new Vector3(sim.World.SizeX + 16, sim.World.SizeY + 16, sim.World.SizeZ + 16) * ChunkMesher.BlockSize);
        // Jelly: translucent, a little glossy and lit from within, faceted like the rest of the game's low-poly look.
        var jellyMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.18f,
            Metallic = 0f, RimEnabled = true, Rim = 0.6f, RimTint = 0.4f, EmissionEnabled = true, Emission = new Color(0.08f, 0.2f, 0.04f),
            CullMode = BaseMaterial3D.CullModeEnum.Back,
        };
        _jelly = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true,
            Mesh = new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 10, Rings = 6 },
        };
        AddChild(new MultiMeshInstance3D { Multimesh = _jelly, MaterialOverride = jellyMat, CustomAabb = worldBox, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        var solidMat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.4f, Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
        _solid = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true,
            Mesh = new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 7, Rings = 4 },
        };
        AddChild(new MultiMeshInstance3D { Multimesh = _solid, MaterialOverride = solidMat, CustomAabb = worldBox });
    }

    /// <summary>What is drawn now, for scripted checks.</summary>
    public string Describe()
    {
        var c = _sim.Combat;
        return $"oozes_drawn={_drawn} ooze_splits={c.OozesSplit} ooze_burnt={c.OozesBurnt} swallowed={c.Swallowed.Count} swallowed_total={c.UnitsSwallowed} "
            + $"swallowed_freed={c.SwallowedFreed} swallowed_digested={c.SwallowedDigested} splits_drawn={_splits} burns_drawn={_burns} slime={_trail.Count}";
    }

    /// <summary>How wide (blocks) an ooze of this kind is drawn, by its hit points: a great ooze over two blocks.</summary>
    public static float SizeOf(UnitDef def) => def.MaxHp >= 200 ? 2.3f : def.MaxHp >= 80 ? 1.45f : 0.85f;

    public void UpdateFrame(float delta, float alpha)
    {
        _time += delta;
        _jellyCount = _solidCount = 0;
        _drawn = _splits = _burns = 0;
        float bs = ChunkMesher.BlockSize;
        var u = _sim.Units;
        var defs = _sim.Content.Units;
        var c = _sim.Combat;

        // The pieces of a split just now: they spring out of where it died, small at first and swelling with a pop.
        var popping = new Dictionary<int, float>();
        foreach (var m in c.OozeMoments)
            if (m.Kind == OozeMoment.Split)
            {
                float t = (_sim.Tick - m.Tick + alpha) / Simulation.TicksPerSecond;
                if (t < SplitSeconds) foreach (int p in m.Pieces) popping[p] = t;
            }

        for (int i = 0; i < u.Count; i++)
        {
            var def = defs[u.Def[i]];
            if (def.Ooze == null || !_fog.Shows(i)) continue;
            int id = u.Id[i];
            _bodies.TryGetValue(id, out var body);
            float px = u.PrevX[i].ToFloat(), pz = u.PrevZ[i].ToFloat(), cx = u.X[i].ToFloat(), cz = u.Z[i].ToFloat();
            float x = Mathf.Lerp(px, cx, alpha), z = Mathf.Lerp(pz, cz, alpha);
            float y = Mathf.Lerp(u.PrevY[i], u.Y[i], alpha) + ChunkRenderer.GroundDrop(x, u.Y[i], z);
            float vx = (cx - px) * Simulation.TicksPerSecond, vz = (cz - pz) * Simulation.TicksPerSecond;
            float speed = Mathf.Sqrt(vx * vx + vz * vz);
            float size = SizeOf(def);
            // It creeps in heaves: each heave squashes it down and spreads it, then draws it up tall.
            body.Phase += delta * (2.2f + speed * 2.6f / size);
            // A blow on it sets it quivering, a spring that dies away.
            if (body.Seen && u.Hp[i] < body.Hp) body.QuiverV += 9f * Math.Min(1f, (body.Hp - u.Hp[i]) / (float)Math.Max(1, def.MaxHp) * 6f + 0.3f);
            body.Hp = u.Hp[i];
            body.QuiverV += (-60f * body.Quiver - 7f * body.QuiverV) * delta;
            body.Quiver += body.QuiverV * delta;
            // Swollen round whoever it holds.
            body.Swell = Mathf.MoveToward(body.Swell, c.Engulfing(i) >= 0 ? 1f : 0f, delta * 2.5f);
            float heave = Mathf.Sin(body.Phase), moving = Math.Min(1f, speed / 1.5f);
            float squash = (0.06f + 0.1f * moving) * heave + 0.12f * body.Quiver;
            float tall = 0.78f * (1f + squash), wide = 1f / Mathf.Sqrt(1f + squash);
            float grow = 1f + 0.18f * body.Swell;
            // Striking: it draws back and then slaps forward at its foe, stretched long.
            var face = speed > 0.05f ? new Vector2(vx, vz) / speed : Vector2.Zero;
            float lunge = 0f;
            if (u.Target[i] != 0 && u.IndexOf(u.Target[i]) is var foe && foe >= 0)
            {
                var to = new Vector2(u.X[foe].ToFloat() - x, u.Z[foe].ToFloat() - z);
                if (to.LengthSquared() > 1e-4f) face = to.Normalized();
                float since = (def.AttackTicks - u.Cooldown[i] + alpha) / Simulation.TicksPerSecond;
                if (u.Cooldown[i] > 0 && since < 0.45f) lunge = since < 0.12f ? Mathf.Sin(since / 0.12f * Mathf.Pi * 0.5f) : 1f - (since - 0.12f) / 0.33f;
                else if (u.Cooldown[i] > 0 && u.Cooldown[i] < 6) lunge = -0.35f * (1f - u.Cooldown[i] / 6f); // drawing back to strike
            }
            // Popping out of a split ooze: small, then overshooting and settling.
            float pop = 1f;
            if (popping.TryGetValue(id, out float pt))
            {
                float k = pt / SplitSeconds;
                pop = 0.35f + 0.65f * k + 0.25f * Mathf.Sin(k * Mathf.Pi) ;
                body.QuiverV += delta * 30f;
            }
            float r = size * grow * pop;
            float stretch = 1f + 0.45f * Math.Max(0f, lunge) - 0.15f * Math.Max(0f, -lunge);
            var centre = new Vector3(x + face.X * 0.3f * lunge * size, y + r * tall * 0.5f * (1f - 0.15f * Math.Max(0f, lunge)), z + face.Y * 0.3f * lunge * size);
            float yaw = face == Vector2.Zero ? 0f : Mathf.Atan2(face.X, face.Y);
            // Leaning into the way it goes.
            float lean = 0.18f * moving * (0.6f + 0.4f * heave) + 0.25f * Math.Max(0f, lunge);
            var tint = body.Swell > 0.01f ? Jelly.Lerp(JellyDeep, 0.35f * body.Swell) : Jelly;
            // Clearer while it holds someone, so who it swallowed shows through.
            tint.A = Mathf.Lerp(Jelly.A, 0.38f, body.Swell);
            if (def.MaxHp < 80) tint = tint.Lerp(new Color(0.62f, 0.9f, 0.22f, 0.6f), 0.5f); // oozelings yellower
            AddJelly(centre * bs, new Vector3(r * wide, r * tall, r * wide * stretch) * bs, yaw, lean, tint);
            // A skin of lighter jelly at the top, wobbling on its own a little behind.
            var top = centre + new Vector3(0f, r * tall * 0.22f + 0.04f * Mathf.Sin(body.Phase - 0.8f) * size, 0f);
            AddJelly(top * bs, new Vector3(r * wide * 0.62f, r * tall * 0.45f, r * wide * 0.62f * stretch) * bs, yaw, lean, new Color(0.55f, 0.95f, 0.4f, 0.35f * (1f - 0.7f * body.Swell)));
            // The heart: a dark knot bobbing inside.
            var heart = centre + new Vector3(0.12f * Mathf.Sin(_time * 1.3f + id) * size, -0.05f * size + 0.06f * Mathf.Sin(body.Phase + 1f) * size, 0.1f * Mathf.Cos(_time * 1.1f + id) * size);
            if (body.Swell < 0.5f) AddSolid(heart * bs, Vector3.One * 0.28f * size * bs, 0f, Heart, 0.95f);
            // Bubbles rising through it and fading at the top.
            for (int k = 0; k < 3; k++)
            {
                float t = (_time * (0.45f + 0.1f * k) + k / 3f + id * 0.17f) % 1f;
                float a = id * 2.3f + k * 2.1f;
                var at = centre + new Vector3(Mathf.Cos(a) * 0.22f * r, (-0.35f + 0.75f * t) * r * tall, Mathf.Sin(a) * 0.22f * r);
                AddSolid(at * bs, Vector3.One * (0.05f + 0.06f * Mathf.Sin(t * Mathf.Pi)) * size * bs, 0f, Bubble, 0.8f * (1f - t));
            }
            // A glint of light on its top.
            AddSolid((centre + new Vector3(-0.18f * r, 0.32f * r * tall, -0.12f * r)) * bs, new Vector3(0.16f, 0.07f, 0.11f) * r * bs, yaw, Shine, 0.75f);
            // Slime left behind where it creeps.
            var feet = new Vector3(x, y, z);
            if (!body.Seen) body.LastDrop = feet;
            if (speed > 0.05f && feet.DistanceSquaredTo(body.LastDrop) > 0.45f * 0.45f)
            {
                _trail.Add((feet, _time, size * 0.8f));
                body.LastDrop = feet;
            }
            body.Seen = true;
            _bodies[id] = body;
            _drawn++;
        }
        // Forget the oozes gone.
        if (_bodies.Count > 0 && (_sim.Tick & 63) == 0)
        {
            var gone = new List<int>();
            foreach (var key in _bodies.Keys)
                if (u.IndexOf(key) < 0) gone.Add(key);
            foreach (int key in gone) _bodies.Remove(key);
        }

        // The slime trail: glistening patches flattening and fading.
        _trail.RemoveAll(t => _time - t.Since > TrailSeconds);
        if (_trail.Count > 600) _trail.RemoveRange(0, _trail.Count - 600);
        foreach (var (at, since, s) in _trail)
        {
            if (!_fog.Sees((int)at.X, (int)at.Z)) continue;
            float k = (_time - since) / TrailSeconds;
            AddSolid((at + new Vector3(0, 0.03f, 0)) * bs, new Vector3(s, 0.04f, s * 0.8f) * bs, since * 3f, Slime, Slime.A * (1f - k));
        }

        // The moments.
        foreach (var m in c.OozeMoments)
        {
            int mx = m.X.FloorToInt(), mz = m.Z.FloorToInt();
            if (!_fog.Sees(mx, mz)) continue;
            float t = (_sim.Tick - m.Tick + alpha) / Simulation.TicksPerSecond;
            var at = new Vector3(m.X.ToFloat(), m.Y + ChunkRenderer.GroundDrop(m.X.ToFloat(), m.Y, m.Z.ToFloat()), m.Z.ToFloat());
            var def = (uint)u.IndexOf(m.Ooze) < (uint)u.Count ? defs[u.Def[u.IndexOf(m.Ooze)]] : null;
            switch (m.Kind)
            {
                case OozeMoment.Split:
                    if (t < SplitSeconds) _splits++;
                    Spray(at, t, m.Ooze, 1.4f, Jelly);
                    Puddle(at, t, 1.3f, Jelly);
                    break;
                case OozeMoment.Burnt:
                    if (t < BurnSeconds) _burns++;
                    Boil(at, t, m.Ooze);
                    Puddle(at, t, 1.1f, Char);
                    break;
                case OozeMoment.Swallowed:
                    Spray(at + new Vector3(0, 0.6f, 0), t * 1.4f, m.Other, 0.8f, Jelly);
                    break;
                case OozeMoment.Freed:
                    Spray(at + new Vector3(0, 0.4f, 0), t, m.Other, 1.6f, Jelly);
                    Puddle(at, t, 1.2f, Jelly);
                    break;
                case OozeMoment.Digested:
                    // A burp of bubbles out of its top.
                    for (int k = 0; k < 8 && t < 1.2f; k++)
                    {
                        float a = k * 0.8f + m.Other;
                        float h = 0.6f + t * (1.2f + (k % 3) * 0.4f);
                        AddSolid(new Vector3(at.X + Mathf.Cos(a) * 0.25f * t, at.Y + h, at.Z + Mathf.Sin(a) * 0.25f * t) * bs,
                            Vector3.One * (0.12f + 0.05f * (k % 2)) * bs, 0f, Bubble, 0.8f * (1f - t / 1.2f));
                    }
                    break;
            }
        }
        // A death that neither split nor burnt (an oozeling cut down): a spreading puddle and a few drops.
        foreach (var f in c.Deaths)
        {
            if ((uint)f.Def >= (uint)defs.Count || defs[f.Def].Ooze is not { } oz || oz.Splits != null) continue;
            int fx = f.X.FloorToInt(), fz = f.Z.FloorToInt();
            if (!_fog.Sees(fx, fz)) continue;
            float t = (_sim.Tick - f.Tick + alpha) / Simulation.TicksPerSecond;
            var at = new Vector3(f.X.ToFloat(), f.Y + ChunkRenderer.GroundDrop(f.X.ToFloat(), f.Y, f.Z.ToFloat()), f.Z.ToFloat());
            Spray(at, t, f.Id, 0.8f, Jelly);
            Puddle(at, t, 0.8f, Jelly);
        }

        // The pools: the ooze in them heaving and bubbling while they stand.
        foreach (var lair in _sim.Monsters.Lairs)
        {
            if (lair.Monster.Ooze == null || lair.Cleared || !_fog.Sees(lair.X, lair.Z)) continue;
            float gx = lair.X + 0.5f, gz = lair.Z + 0.5f, gy = lair.Y + 0.1f;
            AddJelly(new Vector3(gx, gy + 0.05f * Mathf.Sin(_time * 1.4f + lair.Id), gz) * bs, new Vector3(2.4f, 0.35f + 0.05f * Mathf.Sin(_time * 2.1f), 2.2f) * bs, _time * 0.1f, 0f, PoolGreen);
            for (int k = 0; k < 6; k++)
            {
                float tt = (_time * 0.6f + k / 6f + lair.Id * 0.3f) % 1f;
                float a = k * 1.9f + lair.Id;
                float rad = 0.3f + (k % 3) * 0.3f;
                float sz = (0.12f + 0.22f * tt) * (k % 2 == 0 ? 1f : 0.7f);
                AddJelly(new Vector3(gx + Mathf.Cos(a) * rad, gy + 0.18f + 0.1f * tt, gz + Mathf.Sin(a) * rad) * bs, Vector3.One * sz * bs, 0f, 0f,
                    new Color(0.6f, 1f, 0.45f, 0.6f * (1f - tt * tt)));
            }
        }

        Flush(_jelly, ref _jellyBuf, _jellyCount);
        Flush(_solid, ref _solidBuf, _solidCount);
    }

    // Droplets flung out of (at) along arcs, landing and gone: a split, a burst, a swallow.
    private void Spray(Vector3 at, float t, int seed, float power, Color col)
    {
        if (t < 0f || t > SplashSeconds) return;
        float bs = ChunkMesher.BlockSize;
        for (int k = 0; k < Droplets; k++)
        {
            uint r = Hash(seed, k);
            float a = (r & 0xFFFF) / 65535f * Mathf.Tau, out_ = (1.2f + ((r >> 16) & 0xFF) / 255f * 2.2f) * power;
            float up = (2.5f + ((r >> 24) & 0xFF) / 255f * 3.5f) * power;
            float h = 0.5f + up * t - 9.8f * t * t;
            if (h < 0f) continue;
            float s = 0.1f + ((r >> 8) & 0x3F) / 63f * 0.14f;
            AddSolid(new Vector3(at.X + Mathf.Cos(a) * out_ * t, at.Y + h, at.Z + Mathf.Sin(a) * out_ * t) * bs,
                new Vector3(s, s * 1.3f, s) * bs, a, col, 0.85f);
        }
    }

    // A puddle spreading where it fell and fading out.
    private void Puddle(Vector3 at, float t, float size, Color col)
    {
        if (t < 0f || t > PuddleSeconds) return;
        float k = t / PuddleSeconds;
        float spread = Math.Min(1f, t / 0.35f);
        AddSolid((at + new Vector3(0, 0.04f, 0)) * ChunkMesher.BlockSize, new Vector3(size * (0.4f + 0.8f * spread), 0.05f, size * (0.35f + 0.75f * spread)) * ChunkMesher.BlockSize,
            at.X * 0.7f, col, col.A * (1f - k * k));
    }

    // Boiled away by fire or magic: the blob shrinking and going dark in a cloud of steam, embers spitting out.
    private void Boil(Vector3 at, float t, int seed)
    {
        if (t < 0f || t > BurnSeconds + 0.8f) return;
        float bs = ChunkMesher.BlockSize;
        float k = Math.Clamp(t / BurnSeconds, 0f, 1f);
        if (k < 1f)
        {
            float r = 1.3f * (1f - k) * (1f + 0.12f * Mathf.Sin(t * 40f));
            AddJelly((at + new Vector3(0, r * 0.38f, 0)) * bs, new Vector3(r, r * 0.75f * (1f - 0.4f * k), r) * bs, t * 2f, 0f, Jelly.Lerp(Char, k));
        }
        for (int n = 0; n < 9; n++)
        {
            uint h = Hash(seed, n + 40);
            float tt = t - (h & 0xFF) / 255f * 0.5f;
            if (tt < 0f || tt > 1.2f) continue;
            float a = (h >> 8 & 0xFF) / 255f * Mathf.Tau;
            float rise = 0.6f + tt * 2.2f, sz = 0.35f + tt * 0.9f;
            AddJelly(new Vector3(at.X + Mathf.Cos(a) * (0.3f + tt * 0.6f), at.Y + rise, at.Z + Mathf.Sin(a) * (0.3f + tt * 0.6f)) * bs,
                Vector3.One * sz * bs, a, 0f, new Color(Steam.R, Steam.G, Steam.B, Steam.A * (1f - tt / 1.2f)));
        }
        for (int n = 0; n < 7 && t < BurnSeconds; n++)
        {
            uint h = Hash(seed, n + 90);
            float tt = (t * 1.6f + (h & 0xFF) / 255f) % 1f;
            float a = (h >> 8 & 0xFF) / 255f * Mathf.Tau;
            AddSolid(new Vector3(at.X + Mathf.Cos(a) * tt * 1.4f, at.Y + 0.4f + 2.4f * tt - 2f * tt * tt, at.Z + Mathf.Sin(a) * tt * 1.4f) * bs,
                Vector3.One * 0.09f * bs, 0f, Ember, 1f - tt);
        }
    }

    private void AddJelly(Vector3 at, Vector3 scale, float yaw, float lean, Color col) =>
        Add(ref _jellyBuf, ref _jellyCount, at, scale, yaw, lean, col);

    private void AddSolid(Vector3 at, Vector3 scale, float yaw, Color col, float a)
    {
        col.A = a;
        Add(ref _solidBuf, ref _solidCount, at, scale, yaw, 0f, col);
    }

    private static void Add(ref float[] buf, ref int count, Vector3 at, Vector3 scale, float yaw, float lean, Color col)
    {
        int need = (count + 1) * FloatsPerInstance;
        if (buf.Length < need) Array.Resize(ref buf, Math.Max(need, buf.Length * 2));
        var basis = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, lean);
        basis = basis.Scaled(scale);
        int o = count * FloatsPerInstance;
        buf[o + 0] = basis.X.X; buf[o + 1] = basis.Y.X; buf[o + 2] = basis.Z.X; buf[o + 3] = at.X;
        buf[o + 4] = basis.X.Y; buf[o + 5] = basis.Y.Y; buf[o + 6] = basis.Z.Y; buf[o + 7] = at.Y;
        buf[o + 8] = basis.X.Z; buf[o + 9] = basis.Y.Z; buf[o + 10] = basis.Z.Z; buf[o + 11] = at.Z;
        buf[o + 12] = col.R; buf[o + 13] = col.G; buf[o + 14] = col.B; buf[o + 15] = col.A;
        count++;
    }

    private static void Flush(MultiMesh mm, ref float[] buf, int count)
    {
        if (mm.InstanceCount < count || mm.InstanceCount > Math.Max(64, count * 4))
            mm.InstanceCount = Math.Max(64, count * 2);
        if (buf.Length != mm.InstanceCount * FloatsPerInstance) Array.Resize(ref buf, mm.InstanceCount * FloatsPerInstance);
        mm.VisibleInstanceCount = count;
        if (count > 0) mm.Buffer = buf;
    }

    private static uint Hash(int a, int b)
    {
        uint h = (uint)a * 0x9E3779B1u ^ (uint)b * 0x85EBCA77u;
        h ^= h >> 15;
        h *= 0xC2B2AE3Du;
        return h ^ (h >> 13);
    }
}
