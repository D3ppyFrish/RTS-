using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// Draws the krakens (see <c>MonsterSystem.Kraken.cs</c>) in place of their unit model, all in boxes on one MultiMesh:
/// <list type="bullet">
/// <item>Under the water (asleep, hunting, diving, resting) a dark shape gliding just under the surface, with a wake of
/// foam behind it while it swims.</item>
/// <item>Rising: the warning ring of churned, reddened foam round the prey, closing in as the time runs out, and its
/// arms breaking the surface round the ring's edge, climbing and swaying, curling inward over the ring as they close. Its
/// mantle and great yellow eyes come up out of the water.</item>
/// <item>Gripping: the arms slide in from the ring and wrap the hull, coiling up over the rail and down onto the deck,
/// squeezing in time with the crush; two free arms rear up and lash at the boats round it. The held boat shakes and is
/// pulled lower and lower (<see cref="Hold"/>, read by <see cref="UnitRenderer.DeckOffset"/>).</item>
/// <item>Dragged under: the arms stay wrapped round the hull as it goes down, and a whirl of foam closes over it.</item>
/// <item>Thrashing: the arms whip about the mantle and the water boils white before it sinks out of sight.</item>
/// </list>
/// Every change is eased over a few frames, so nothing pops. Only a look: the simulation does not know about it.
/// </summary>
public partial class KrakenRenderer : Node3D
{
    private const int FloatsPerInstance = 16; // 12 transform + 4 colour
    private const int Arms = 8;
    private const int Segments = 14;
    /// <summary>How much bigger than a man's scale the kraken is drawn, to stand beside the boats (drawn
    /// <see cref="UnitModels.BoatScale"/> times larger).</summary>
    private const float Size = 1.9f;
    /// <summary>Seconds a boat dragged under is drawn going down in the arms.</summary>
    public const float DragSeconds = 2.6f;

    private static readonly Color Skin = new(0.30f, 0.11f, 0.15f);
    private static readonly Color SkinDark = new(0.16f, 0.05f, 0.09f);
    private static readonly Color SkinLight = new(0.48f, 0.24f, 0.25f);
    private static readonly Color Sucker = new(0.82f, 0.62f, 0.55f);
    private static readonly Color Eye = new(1.0f, 0.84f, 0.18f);
    private static readonly Color Pupil = new(0.05f, 0.03f, 0.03f);
    private static readonly Color Foam = new(0.90f, 0.94f, 0.96f);
    private static readonly Color WarnFoam = new(0.95f, 0.52f, 0.46f);
    private static readonly Color Shadow = new(0.04f, 0.07f, 0.10f);

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private MultiMesh _mesh = null!;
    private float[] _buffer = Array.Empty<float>();
    private int _count;
    private float _time;

    // What each kraken (by unit id) looks like now, eased toward what it is doing.
    private sealed class Look
    {
        public float Up;      // the mantle out of the water: 0 under, 1 up
        public float Arms;    // how far the arms are out of the water: 0 to 1
        public float Wrap;    // how far round the held hull they are: 0 to 1
        public float Thrash;  // how wildly they whip about: 0 to 1
        public Vector2 Ring;  // the middle the arms rise round (blocks)
        public float Radius;  // the ring's radius (blocks)
        public Vector2 Held;  // the held boat's middle (blocks) and its hull's half width
        public float HeldWidth;
        public float HeldY;
        public int HeldId;
        public bool Seen;
    }

    private readonly Dictionary<int, Look> _looks = new();
    // Boats going down in a kraken's arms: where, how wide, since when (seconds of _time).
    private readonly List<(int Id, Vector2 At, float Width, float Y, float Water, float Since)> _sinking = new();
    private readonly HashSet<int> _sinkingIds = new();

    /// <summary>The renderer the game draws with, for <see cref="Hold"/> and <see cref="DraggedDown"/>.</summary>
    public static KrakenRenderer? Current { get; private set; }

    public void Init(Simulation sim, FogOfWar fog)
    {
        _sim = sim;
        _fog = fog;
        Current = this;
        var material = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.55f };
        _mesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = new BoxMesh { Size = Vector3.One },
        };
        var worldBox = new Aabb(new Vector3(-8, -8, -8),
            new Vector3(sim.World.SizeX + 16, sim.World.SizeY + 16, sim.World.SizeZ + 16) * ChunkMesher.BlockSize);
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = _mesh, MaterialOverride = material, CustomAabb = worldBox,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    public override void _ExitTree()
    {
        if (Current == this) Current = null;
    }

    /// <summary>
    /// How far down (blocks) a boat held in a kraken's arms is pulled, with its shaking: a little at first, more as the
    /// grip goes on. 0 for a boat nobody holds.
    /// </summary>
    public static float Hold(Simulation sim, int i)
    {
        if (sim.Monsters.Krakens.Count == 0 || sim.Monsters.GripOn(i) is not { } k) return 0f;
        var def = k.Lair.Monster.Lair!.Kraken!;
        float t = Math.Clamp((sim.Tick - k.Since) / (float)Math.Max(1, def.GripTicks), 0f, 1f);
        float ms = Time.GetTicksMsec() * 0.001f;
        float shake = (0.05f + 0.07f * t) * Mathf.Sin(ms * 23f + sim.Units.Id[i]) + 0.03f * Mathf.Sin(ms * 37f);
        return -0.15f - 0.55f * t * t + shake;
    }

    /// <summary>True if boat id is one going down in a kraken's arms: its wreck sinks fast instead of settling.</summary>
    public static bool DraggedDown(int id) => Current != null && Current._sinkingIds.Contains(id);

    public void UpdateFrame(float alpha, float delta)
    {
        _count = 0;
        _time += delta;
        var krakens = _sim.Monsters.Krakens;
        if (krakens.Count == 0 && _sinking.Count == 0)
        {
            Flush();
            return;
        }
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        float ease = 1f - Mathf.Exp(-delta * 5f);
        foreach (var k in krakens)
        {
            int i = u.IndexOf(k.Unit);
            if (k.Done || i < 0) { _looks.Remove(k.Unit); continue; }
            var def = k.Lair.Monster.Lair!.Kraken!;
            if (!_looks.TryGetValue(k.Unit, out var look)) _looks[k.Unit] = look = new Look();
            var at = new Vector2(Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), alpha), Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), alpha));
            float water = u.Y[i] - LowPolyMesher.WaterDrop;
            bool up = MonsterSystem.Surfaced(k);
            float since = (_sim.Tick - k.Since + alpha) / Simulation.TicksPerSecond;

            // Where the arms rise and what they hold.
            var ring = new Vector2(k.RiseX.ToFloat(), k.RiseZ.ToFloat());
            if (!look.Seen || look.Arms < 0.02f) look.Ring = up ? ring : at;
            look.Ring = look.Ring.Lerp(up ? ring : at, ease);
            look.Seen = true;
            int held = k.Gripped != 0 ? u.IndexOf(k.Gripped) : -1;
            if (held >= 0)
            {
                var h = new Vector2(Mathf.Lerp(u.PrevX[held].ToFloat(), u.X[held].ToFloat(), alpha), Mathf.Lerp(u.PrevZ[held].ToFloat(), u.Z[held].ToFloat(), alpha));
                if (look.HeldId != k.Gripped) (look.Held, look.HeldId) = (h, k.Gripped);
                look.Held = look.Held.Lerp(h, ease);
                look.HeldWidth = HalfWidth(_sim.Content.Units[u.Def[held]].Model) / bs;
                look.HeldY = u.Y[held] + UnitRenderer.DeckOffset(_sim, held) + UnitModels.DeckHeight(_sim.Content.Units[u.Def[held]].Model);
            }
            // A boat it held is gone: if it was dragged under, it goes down wrapped in the arms.
            if (look.HeldId != 0 && held < 0)
            {
                if (WasDragged(look.HeldId) && _sinkingIds.Add(look.HeldId))
                    _sinking.Add((look.HeldId, look.Held, look.HeldWidth, look.HeldY, water, _time));
                look.HeldId = 0;
            }

            float armsTo = k.State switch
            {
                KrakenState.Rising => Mathf.SmoothStep(0f, 1f, Math.Min(1f, since / Math.Max(0.1f, def.RiseTicks / (float)Simulation.TicksPerSecond))),
                KrakenState.Gripping or KrakenState.Thrashing => 1f,
                _ => 0f,
            };
            look.Up = Mathf.MoveToward(look.Up, up ? 1f : 0f, delta * (up ? 0.9f : 1.4f));
            look.Arms = Mathf.MoveToward(look.Arms, armsTo, delta * (armsTo > look.Arms ? 2.5f : 1.6f));
            look.Wrap = Mathf.MoveToward(look.Wrap, k.State == KrakenState.Gripping && held >= 0 ? 1f : 0f, delta * 1.8f);
            look.Thrash = Mathf.MoveToward(look.Thrash, k.State == KrakenState.Thrashing ? 1f : 0f, delta * 3f);
            look.Radius = def.Radius;

            if (!_fog.Shows(i) && !_fog.Sees((int)MathF.Floor(look.Ring.X), (int)MathF.Floor(look.Ring.Y))) continue;

            if (look.Up < 0.98f) DrawShadow(i, at, water, 1f - look.Up);
            if (k.State == KrakenState.Rising) DrawWarning(look.Ring, water, def.Radius, since, def.RiseTicks / (float)Simulation.TicksPerSecond);
            if (look.Up > 0.01f) DrawMantle(at, look.Ring, look.Wrap > 0.05f ? look.Held : look.Ring, water, look.Up, look.Thrash, k.Unit);
            if (look.Arms > 0.01f) DrawArms(look, at, water, k.Unit, since);
            if (look.Up > 0.05f || look.Arms > 0.05f) DrawChurn(at, water, Math.Max(look.Up, look.Arms) * (0.6f + look.Thrash), k.Unit);
        }

        // Boats going down in the arms.
        for (int s = _sinking.Count - 1; s >= 0; s--)
        {
            var (id, at, width, y, sea, since) = _sinking[s];
            float t = _time - since;
            if (t > DragSeconds + 4f)
            {
                _sinking.RemoveAt(s);
                _sinkingIds.Remove(id);
                continue;
            }
            if (t > DragSeconds || !_fog.Sees((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y))) continue;
            float down = t / DragSeconds;
            float deck = y - 2.2f * down * down;
            DrawWrapped(at, width, deck, sea, 1f, id, 0.6f, 1f - down * 0.3f);
            DrawWhirl(at, sea, width + 1f, t, 1f - down * 0.5f);
        }
        Flush();
    }

    private bool WasDragged(int id)
    {
        foreach (var d in _sim.Monsters.DraggedUnder)
            if (d.Boat == id) return true;
        return false;
    }

    // A dark shape gliding just under the surface, and a wake behind it while it swims.
    private void DrawShadow(int i, Vector2 at, float water, float strength)
    {
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        float fx = u.FaceX[i].ToFloat(), fz = u.FaceZ[i].ToFloat();
        float f = Mathf.Sqrt(fx * fx + fz * fz);
        if (f < 1e-5f) (fx, fz, f) = (1f, 0f, 1f);
        var dir = new Vector2(fx / f, fz / f);
        var side = new Vector2(-dir.Y, dir.X);
        float y = (water - 0.35f) * bs;
        float pulse = 1f + 0.08f * Mathf.Sin(_time * 1.6f + u.Id[i]);
        // The body: an elongated dark mass, its arms trailing behind in a fan.
        AddFlat(at, dir, y, 3.2f * Size * pulse * strength, 2.2f * Size * strength, Shadow);
        AddFlat(at - dir * 2.2f * Size, dir, y - 0.02f, 3.6f * Size * strength, 1.4f * Size * strength, Shadow);
        for (int a = -2; a <= 2; a++)
        {
            float wave = 0.4f * Mathf.Sin(_time * 3f + a * 1.3f);
            var tip = at - dir * (5f + Math.Abs(a) * 0.4f) * Size + side * (a * 0.9f + wave) * Size;
            var from = at - dir * 2.5f * Size;
            AddSegment(new Vector3(from.X * bs, y - 0.03f, from.Y * bs), new Vector3(tip.X * bs, y - 0.03f, tip.Y * bs), 0.28f * Size * strength, Shadow, flat: true);
        }
        // Swimming: a V of foam behind it on the surface.
        float speed = new Vector2(u.X[i].ToFloat() - u.PrevX[i].ToFloat(), u.Z[i].ToFloat() - u.PrevZ[i].ToFloat()).Length();
        if (speed < 0.01f) return;
        float ws = (water + 0.02f) * bs;
        for (int n = 0; n < 6; n++)
        {
            float back = (1.5f + n * 1.1f) * Size;
            float spread = 0.5f + n * 0.45f;
            float fade = 1f - n / 6f;
            var c = Foam.Lerp(Shadow, 0.35f + 0.5f * (1f - fade));
            foreach (int sgn in new[] { -1, 1 })
            {
                var p = at - dir * back + side * (sgn * spread);
                AddBox(new Vector3(p.X * bs, ws, p.Y * bs), new Vector3(0.35f * fade + 0.1f, 0.03f, 0.5f), c);
            }
        }
    }

    // The warning: a ring of reddened churned foam on the water round the prey, its gaps closing as the arms come up.
    private void DrawWarning(Vector2 middle, float water, int radius, float since, float rise)
    {
        float bs = ChunkMesher.BlockSize;
        float left = Math.Clamp(1f - since / Math.Max(0.1f, rise), 0f, 1f);
        float y = (water + 0.03f) * bs;
        int dots = 48;
        float spin = _time * 0.6f;
        for (int d = 0; d < dots; d++)
        {
            float a = d * Mathf.Tau / dots + spin;
            // The ring fills in as the time runs out: at first every other dot, at the end all of them.
            if (left > 0.5f && d % 2 == 1) continue;
            float wob = 0.15f * Mathf.Sin(_time * 4f + d * 0.7f);
            var p = middle + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (radius + wob);
            float s = 0.35f + 0.25f * (1f - left) + 0.1f * Mathf.Sin(_time * 7f + d);
            AddBox(new Vector3(p.X * bs, y, p.Y * bs), new Vector3(s, 0.05f, s), WarnFoam.Lerp(Foam, 0.3f * left));
        }
        // An inner ring, pulsing faster as it closes, so the danger reads at a glance.
        float pulse = 0.5f + 0.5f * Mathf.Sin(_time * (4f + 10f * (1f - left)));
        for (int d = 0; d < 24; d++)
        {
            float a = d * Mathf.Tau / 24f - spin * 1.5f;
            var p = middle + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (radius * (0.55f + 0.3f * left));
            AddBox(new Vector3(p.X * bs, y, p.Y * bs), new Vector3(0.22f, 0.04f, 0.22f), WarnFoam.Lerp(Shadow, 0.5f * (1f - pulse)));
        }
    }

    // The mantle: a great rounded dome of mottled skin heaving out of the water, its bulbous crown leaning back, two huge
    // yellow eyes low on its front turned on its prey.
    private void DrawMantle(Vector2 at, Vector2 ring, Vector2 looking, float water, float up, float thrash, int id)
    {
        const float S = Size;
        float bs = ChunkMesher.BlockSize;
        float lift = Mathf.SmoothStep(0f, 1f, up);
        float breathe = 0.05f * Mathf.Sin(_time * 1.1f + id);
        float heave = 0.15f * Mathf.Sin(_time * 1.3f + id) + thrash * 0.35f * Mathf.Sin(_time * 9f);
        // Rising out of the water: from wholly under to the eyes and the dome above it, the rest of it below.
        float baseY = water - 2.8f * S + 2.5f * S * lift + heave;
        var look = looking - at;
        if (look.LengthSquared() < 0.01f) look = ring - at;
        if (look.LengthSquared() < 0.01f) look = new Vector2(1, 0);
        var dir = look.Normalized();
        var side = new Vector2(-dir.Y, dir.X);
        // The head: a rounded dome in thin layers (each an octagon, two slabs turned 45 degrees apart), and behind it the
        // crown, the long bag of its body swelling up and back.
        const int layers = 9;
        float tall = 2.2f * S, wide = 1.45f * S;
        for (int l = 0; l < layers; l++)
        {
            float h = (l + 0.5f) / layers;
            float y = (baseY + h * tall) * bs;
            if (y < (water - 0.5f * S) * bs) continue;
            float r = wide * Mathf.Sqrt(Math.Max(0.05f, 1f - h * h)) * (1f + breathe);
            var mid = at + dir * (0.25f * S * (1f - h));
            var c = h < 0.3f ? SkinDark.Lerp(Skin, 0.7f) : Skin.Lerp(SkinLight, 0.35f * h);
            AddSlab(mid, dir, y, r * 2f, r * 1.8f, tall / layers + 0.02f, c);
            AddSlab(mid, dir.Rotated(Mathf.Pi / 4f), y, r * 1.9f, r * 1.9f, tall / layers + 0.02f, c);
        }
        for (int l = 0; l < layers; l++)
        {
            // The bag rises steeply up and back from behind the eyes, rounded at the top, tapering to its tip.
            float h = (l + 0.5f) / layers;
            float r = 1.2f * S * Mathf.Sqrt(Math.Max(0.04f, 1f - h * h * 0.85f)) * (1f - 0.35f * h) * (1f + breathe * 1.5f);
            var mid = at - dir * ((0.5f + 1.3f * h) * S);
            float y = (baseY + (0.8f + 2.6f * h) * S) * bs;
            if (y < (water - 0.5f * S) * bs) continue;
            var c = Skin.Lerp(SkinLight, 0.15f + 0.3f * h);
            AddSlab(mid, dir, y, r * 2.1f, r * 1.8f, 0.42f * S, c);
            AddSlab(mid, dir.Rotated(Mathf.Pi / 4f), y, r * 1.9f, r * 1.9f, 0.42f * S, c);
        }
        // Mottles over its crown.
        for (int m = 0; m < 9; m++)
        {
            float h = DeterministicHash(id, m), h2 = DeterministicHash(m, id + 7);
            var p = at - dir * ((0.6f + h * 1.4f) * S) + side * ((h2 * 1.4f - 0.7f) * S * (1f - 0.4f * h));
            AddBox(new Vector3(p.X * bs, (baseY + (1.4f + h * 2.2f) * S) * bs, p.Y * bs), new Vector3(0.4f, 0.12f, 0.35f) * S, SkinDark);
        }
        // The eyes, low on the front of the dome under heavy brows, each with its slot of a pupil, blinking now and then.
        float blink = (Mathf.PosMod(_time + id * 0.37f, 4.3f) < 0.12f) ? 0.15f : 1f;
        foreach (int sgn in new[] { -1, 1 })
        {
            var e = at + dir * (1.55f * S) + side * (sgn * 0.8f * S);
            float ey = (baseY + 0.7f * S) * bs;
            if (ey < (water - 0.1f) * bs) continue;
            var brow = at + dir * (1.5f * S) + side * (sgn * 0.8f * S);
            AddOriented(new Vector3(brow.X * bs, ey + 0.32f * S * bs, brow.Y * bs), dir.Rotated(sgn * 0.25f), new Vector3(0.65f, 0.2f, 0.4f) * S, SkinDark);
            AddOriented(new Vector3(e.X * bs, ey, e.Y * bs), dir.Rotated(sgn * 0.35f), new Vector3(0.5f, 0.4f * blink, 0.16f) * S, Eye);
            var pp = e + dir * (0.07f * S);
            AddOriented(new Vector3(pp.X * bs, ey, pp.Y * bs), dir.Rotated(sgn * 0.35f), new Vector3(0.12f, 0.4f * blink, 0.18f) * S, Pupil);
        }
    }

    // A steady pseudo-random number in [0, 1) for (a, b): the same every frame.
    private static float DeterministicHash(int a, int b)
    {
        uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663);
        h ^= h >> 13;
        h *= 0x5bd1e995;
        h ^= h >> 15;
        return (h & 0xFFFF) / 65536f;
    }

    // The arms: rising round the ring, wrapping the held hull, or whipping about the mantle.
    private void DrawArms(Look look, Vector2 at, float water, int id, float since)
    {
        if (look.Wrap > 0.01f)
        {
            // Six arms wrap the hull; two free ones rear up behind and lash about.
            float squeeze = 0.5f + 0.5f * Mathf.Sin(_time * 3.2f);
            DrawWrapped(look.Held, look.HeldWidth, look.HeldY, water, look.Wrap, id, squeeze, look.Arms);
            for (int a = 0; a < 2; a++)
            {
                var side = new Vector2(-(look.Held - at).Normalized().Y, (look.Held - at).Normalized().X);
                var root = at + side * (a == 0 ? -1.6f : 1.6f) * Size;
                DrawFree(root, water, look.Arms, id * 7 + a, 1f, look.Held);
            }
            if (look.Wrap > 0.95f) return;
        }
        float rise = look.Arms * (1f - look.Wrap);
        if (rise < 0.01f) return;
        float bs = ChunkMesher.BlockSize;
        for (int a = 0; a < Arms; a++)
        {
            float ang = a * Mathf.Tau / Arms + id * 0.31f;
            var outward = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            // Thrashing, the arms come in round the mantle; rising, they stand on the ring's edge.
            var middle = look.Ring.Lerp(at, look.Thrash);
            float radius = Mathf.Lerp(look.Radius * 0.95f, 2.4f * Size, look.Thrash);
            var root = middle + outward * radius;
            float height = rise * (5.5f + 1.0f * Mathf.Sin(a * 2.1f)) * Size;
            // Each arm breaks the surface a little after the one before, so they come up in a rippling wave.
            float stagger = Math.Clamp(rise * 1.4f - a * 0.05f, 0f, 1f);
            height *= stagger;
            if (height < 0.05f) continue;
            float curl = Mathf.Lerp(0.6f, 3.2f, rise) * (1f - look.Thrash * 0.5f);
            float whip = look.Thrash * 1.6f;
            DrawArm(new Vector3(root.X, water - 0.4f, root.Y), -outward, height, curl, whip, id * 13 + a, 0.8f * Size * (0.7f + 0.3f * stagger));
            // Water streaming off it where it breaks the surface.
            AddBox(new Vector3(root.X * bs, (water + 0.03f) * bs, root.Y * bs), new Vector3(0.6f, 0.05f, 0.6f) * (0.7f + 0.3f * Mathf.Sin(_time * 6f + a)), Foam);
        }
    }

    // One arm: from its root straight up out of the water, bending over more and more toward inward along its length so
    // its tip curls over in a hook, thinning to the tip and swaying; pale suckers down its inner side.
    private void DrawArm(Vector3 root, Vector2 inward, float height, float curl, float whip, int seed, float thick)
    {
        float bs = ChunkMesher.BlockSize;
        var side = new Vector2(-inward.Y, inward.X);
        float length = height * 1.2f, step = length / Segments;
        float bendTo = 0.25f + curl * 0.55f; // radians from the upright at the tip
        var p = root;
        var prev = new Vector3(p.X * bs, p.Y * bs, p.Z * bs);
        for (int n = 1; n <= Segments; n++)
        {
            float s = n / (float)Segments;
            float bend = 0.1f + bendTo * s * s;
            float sway = (0.25f + whip * 0.6f) * Mathf.Sin(_time * (1.5f + whip * 4f) + seed * 1.7f + s * 2.6f) * s;
            float lift = Mathf.Cos(bend), over = Mathf.Sin(bend);
            var flat = inward * over * Mathf.Cos(sway) + side * Mathf.Sin(sway) * over + side * sway * 0.3f;
            p += new Vector3(flat.X, lift, flat.Y) * step;
            var q = new Vector3(p.X * bs, p.Y * bs, p.Z * bs);
            float w = thick * (1f - 0.82f * s);
            AddSegment(prev, q, w, n % 3 == 0 ? SkinDark : n % 3 == 1 ? Skin : Skin.Lerp(SkinLight, 0.3f));
            if (n % 2 == 0 && n < Segments)
            {
                // Suckers on the inside of the curl: toward inward and down as the arm bends over.
                var under = new Vector3(inward.X * lift, -over, inward.Y * lift) * w * 0.5f * bs;
                AddBox((prev + q) / 2f + under, Vector3.One * (w * 0.42f), Sucker);
            }
            prev = q;
        }
    }

    // Arms wrapped round a hull: each from the water by the hull, up over the rail and down across the deck.
    private void DrawWrapped(Vector2 boat, float width, float deck, float water, float wrap, int id, float squeeze, float rise)
    {
        float bs = ChunkMesher.BlockSize;
        int arms = 6;
        for (int a = 0; a < arms; a++)
        {
            float ang = a * Mathf.Tau / arms + id * 0.31f + 0.2f * Mathf.Sin(_time * 0.7f + a);
            var outward = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            // Sliding in from the ring onto the hull as they take hold.
            float reach = Mathf.Lerp(6f, width + 1.6f, wrap);
            var root = boat + outward * reach;
            float squeezeIn = 0.15f * squeeze;
            var rail = boat + outward * (width * (1.05f - squeezeIn));
            var over = boat + outward * (width * 0.25f) + new Vector2(-outward.Y, outward.X) * 0.6f;
            float top = deck + 1.2f * Size * rise + 0.2f * Mathf.Sin(_time * 2f + a);
            var p0 = new Vector3(root.X * bs, (water - 0.5f) * bs, root.Y * bs);
            var p1 = new Vector3(rail.X * bs, top * bs, rail.Y * bs);
            var p2 = new Vector3(over.X * bs, (deck + 0.25f) * bs, over.Y * bs);
            // A smooth curve through the three: from the water up over the rail and down onto the deck.
            var prev = p0;
            for (int n = 1; n <= Segments; n++)
            {
                float s = n / (float)Segments * Mathf.Lerp(0.55f, 1f, wrap);
                var q = Bezier(p0, p1 + Vector3.Up * 0.3f, p2, s);
                float w = 0.75f * Size * (1f - 0.7f * s) * (1f + 0.15f * squeeze);
                AddSegment(prev, q, w, n % 3 == 0 ? SkinDark : Skin);
                if (n % 2 == 1)
                {
                    var toBoat = new Vector3(-outward.X, 0f, -outward.Y) * w * 0.45f * bs;
                    AddBox((prev + q) / 2f + toBoat, Vector3.One * (w * 0.38f), Sucker);
                }
                prev = q;
            }
            AddBox(new Vector3(root.X * bs, (water + 0.03f) * bs, root.Y * bs), new Vector3(0.7f, 0.05f, 0.7f), Foam);
        }
    }

    // A free arm rearing up out of the water and lashing about (at the boats coming to the rescue).
    private void DrawFree(Vector2 root, float water, float rise, int seed, float whip, Vector2 away)
    {
        var inward = (away - root).LengthSquared() > 0.01f ? -(away - root).Normalized() : new Vector2(1, 0);
        float swing = Mathf.Sin(_time * 2.3f + seed);
        var dir = inward.Rotated(swing * 1.2f);
        DrawArm(new Vector3(root.X, water - 0.4f, root.Y), dir, 6f * Size * rise, 2.5f + 1.5f * swing, whip, seed, 0.8f * Size);
    }

    // White water churning round it while it is up.
    private void DrawChurn(Vector2 at, float water, float strength, int id)
    {
        float bs = ChunkMesher.BlockSize;
        float y = (water + 0.04f) * bs;
        int bits = 14;
        for (int n = 0; n < bits; n++)
        {
            float a = n * Mathf.Tau / bits + _time * 0.8f + id;
            float r = (2.4f + 0.6f * Mathf.Sin(_time * 2.5f + n * 1.9f)) * Size;
            var p = at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            float s = (0.3f + 0.3f * Mathf.Abs(Mathf.Sin(_time * 3f + n))) * strength;
            if (s < 0.05f) continue;
            AddBox(new Vector3(p.X * bs, y + 0.05f * Mathf.Sin(_time * 5f + n), p.Y * bs), new Vector3(s, 0.05f, s), Foam);
        }
    }

    // A whirl of foam closing over a boat going down.
    private void DrawWhirl(Vector2 at, float water, float radius, float t, float strength)
    {
        float bs = ChunkMesher.BlockSize;
        float y = (water + 0.04f) * bs;
        for (int n = 0; n < 20; n++)
        {
            float a = n * Mathf.Tau / 20f + t * 2.5f + n * 0.15f;
            float r = radius * (1f - 0.6f * (n % 4) / 4f) * (1f - 0.3f * Math.Min(1f, t / DragSeconds));
            var p = at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            float s = 0.4f * strength;
            AddBox(new Vector3(p.X * bs, y, p.Y * bs), new Vector3(s, 0.05f, s * 1.6f), Foam);
        }
    }

    private static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, float t)
    {
        float m = 1f - t;
        return a * (m * m) + b * (2f * m * t) + c * (t * t);
    }

    // Half a hull's drawn width (metres), from its model's size.
    private static readonly Dictionary<string, float> HalfWidths = new();

    private static float HalfWidth(string model)
    {
        if (HalfWidths.TryGetValue(model, out float w)) return w;
        var box = UnitModels.Build(model).GetAabb();
        return HalfWidths[model] = Math.Max(0.4f, Math.Min(box.Size.X, box.Size.Z) / 2f);
    }

    // --- Boxes ---------------------------------------------------------------------------------------

    // A flat oval-ish patch (two crossed slabs) at height y (metres), long along dir (blocks).
    private void AddFlat(Vector2 at, Vector2 dir, float y, float length, float width, Color colour)
    {
        float bs = ChunkMesher.BlockSize;
        var fwd = new Vector3(dir.X, 0f, dir.Y);
        var x = Vector3.Up.Cross(fwd).Normalized();
        Put(new Transform3D(new Basis(x * width * bs, Vector3.Up * 0.04f, fwd * length * bs), new Vector3(at.X * bs, y, at.Y * bs)), colour);
        Put(new Transform3D(new Basis(x * width * 0.7f * bs, Vector3.Up * 0.04f, fwd * length * 1.2f * bs), new Vector3(at.X * bs, y - 0.01f, at.Y * bs)), colour);
    }

    // A slab (blocks across) turned to face dir, at height y (metres).
    private void AddSlab(Vector2 at, Vector2 dir, float y, float length, float width, float tall, Color colour)
    {
        float bs = ChunkMesher.BlockSize;
        var fwd = new Vector3(dir.X, 0f, dir.Y);
        var x = Vector3.Up.Cross(fwd).Normalized();
        Put(new Transform3D(new Basis(x * width * bs, Vector3.Up * tall * bs, fwd * length * bs), new Vector3(at.X * bs, y, at.Y * bs)), colour);
    }

    private void AddOriented(Vector3 at, Vector2 dir, Vector3 size, Color colour)
    {
        float bs = ChunkMesher.BlockSize;
        var fwd = new Vector3(dir.X, 0f, dir.Y);
        var x = Vector3.Up.Cross(fwd).Normalized();
        Put(new Transform3D(new Basis(x * size.X * bs, Vector3.Up * size.Y * bs, fwd * size.Z * bs), at), colour);
    }

    private void AddSegment(Vector3 from, Vector3 to, float thick, Color colour, bool flat = false)
    {
        var d = to - from;
        float len = d.Length();
        if (len < 1e-4f) return;
        var z = d / len;
        var up = Math.Abs(z.Y) > 0.95f ? Vector3.Right : Vector3.Up;
        var x = up.Cross(z).Normalized();
        var y = z.Cross(x);
        float bs = ChunkMesher.BlockSize;
        var basis = new Basis(x * thick * bs, y * (flat ? 0.04f : thick * bs), z * (len + thick * bs * 0.3f));
        Put(new Transform3D(basis, (from + to) / 2f), colour);
    }

    // A box at (metres), its size in blocks.
    private void AddBox(Vector3 at, Vector3 size, Color colour) =>
        Put(new Transform3D(Basis.Identity.Scaled(size * ChunkMesher.BlockSize), at), colour);

    private void Put(Transform3D t, Color colour)
    {
        int need = (_count + 1) * FloatsPerInstance;
        if (_buffer.Length < need)
        {
            int cap = Math.Max(256, 1 << (int)Math.Ceiling(Math.Log2(_count + 1)));
            Array.Resize(ref _buffer, cap * FloatsPerInstance);
        }
        int o = _count * FloatsPerInstance;
        var b = t.Basis;
        _buffer[o + 0] = b.X.X; _buffer[o + 1] = b.Y.X; _buffer[o + 2] = b.Z.X; _buffer[o + 3] = t.Origin.X;
        _buffer[o + 4] = b.X.Y; _buffer[o + 5] = b.Y.Y; _buffer[o + 6] = b.Z.Y; _buffer[o + 7] = t.Origin.Y;
        _buffer[o + 8] = b.X.Z; _buffer[o + 9] = b.Y.Z; _buffer[o + 10] = b.Z.Z; _buffer[o + 11] = t.Origin.Z;
        _buffer[o + 12] = colour.R; _buffer[o + 13] = colour.G; _buffer[o + 14] = colour.B; _buffer[o + 15] = 1f;
        _count++;
    }

    private void Flush()
    {
        int cap = _buffer.Length / FloatsPerInstance;
        if (_mesh.InstanceCount != cap) _mesh.InstanceCount = cap;
        if (cap > 0) RenderingServer.MultimeshSetBuffer(_mesh.GetRid(), _buffer);
        _mesh.VisibleInstanceCount = _count;
    }
}
