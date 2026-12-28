using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;

namespace Rts.Game;

/// <summary>
/// What a boss's telegraphed move calls up out of the ground or down out of the sky (see <c>CombatRenderer.Throws.cs</c>
/// for what is thrown): the dead hands of the bone colossus clutching at whoever it dragged down, the elder treant's roots
/// curling over its, the shadow oni's black claw closing, the Erlking's ring of briars and his moonfire, and, under the
/// heavy blows, the ground itself, broken into slabs that heave up in a wave from where the blow fell and settle again.
/// Each stirs while the move is wound up, is up on the tick the move lands, and then goes on by itself, whatever its boss
/// turns to next.
/// </summary>
public partial class CombatRenderer
{
    /// <summary>One of them: what it looks like, where, how wide (metres), where it came from (the roots), and when it landed (<see cref="_time"/>).</summary>
    private readonly record struct Upheaval(MoveLook Look, Vector3 At, float Radius, Vector3 From, int Level, uint Seed, float Landed);

    private readonly List<Upheaval> _upheavals = new();
    private long _hands, _roots, _claws, _briars, _moonfires, _breaks;

    private static readonly Color GraveLight = new(0.4f, 1f, 0.72f), Bone = new(0.87f, 0.83f, 0.7f), BoneDark = new(0.6f, 0.54f, 0.42f),
        Bark = new(0.38f, 0.27f, 0.17f), BarkDark = new(0.25f, 0.17f, 0.11f), Briar = new(0.2f, 0.29f, 0.12f), BriarTip = new(0.78f, 0.74f, 0.5f),
        MoonCore = new(0.93f, 0.97f, 1f), Moonlight = new(0.56f, 0.76f, 1f), MoonDeep = new(0.25f, 0.36f, 0.86f),
        Soil = new(0.36f, 0.27f, 0.18f), SoilDark = new(0.24f, 0.18f, 0.12f);

    /// <summary>For scripted tests: what bosses' moves have called up, as drawn: rings of dead hands, of roots, shadow claws, rings of briars, moonfires, and blows that broke the ground.</summary>
    public string DescribeUpheavals() => $"boss_hands={_hands} boss_roots={_roots} boss_claws={_claws} boss_briars={_briars} boss_moonfires={_moonfires} boss_breaks={_breaks}";

    /// <summary>
    /// Whether a move of this look calls something up, how long before it lands that starts, and how long after it lands
    /// that is gone (seconds): what holds soldiers down goes about when they get up (<c>down</c> in the data).
    /// </summary>
    private static bool CallsUp(MoveLook look, out float before, out float life)
    {
        (before, life) = look switch
        {
            MoveLook.Drag => (0.16f, 3.1f),
            MoveLook.Roots => (0.2f, 3.6f),
            MoveLook.Grip => (0.3f, 3.1f),
            MoveLook.Thorns => (0.06f, 1.7f),
            MoveLook.CallDown => (0.12f, 1.5f),
            MoveLook.Slam or MoveLook.Hammer or MoveLook.Quake or MoveLook.Stamp or MoveLook.Trample => (0f, 1.9f),
            _ => (0f, 0f),
        };
        return life > 0f;
    }

    /// <summary>A boss in a move that calls something up: the first signs of it while it is wound up, and then the thing itself, noted down to go on by itself.</summary>
    private void DrawCalling(in UnitRenderer.Act act, float before)
    {
        int level = (int)MathF.Round(act.At.Y / ChunkMesher.BlockSize);
        uint seed = (uint)(act.Id * 3571 + (int)act.Look * 101);
        if (Passes(act, -before))
        {
            _upheavals.Add(new Upheaval(act.Look, act.At, act.Radius, _boulderAt.GetValueOrDefault(act.Id, act.At), level,
                act.Look == MoveLook.Roots ? seed : seed + (uint)(_time * 7f), _time - act.Since));
            switch (act.Look)
            {
                case MoveLook.Drag: _hands++; break;
                case MoveLook.Roots: _roots++; break;
                case MoveLook.Grip: _claws++; break;
                case MoveLook.Thorns: _briars++; break;
                case MoveLook.CallDown: _moonfires++; break;
                default: _breaks++; break;
            }
        }
        if (act.Since < -before) Stirring(in act, 1f + act.Since / Math.Max(0.05f, act.WindFor), level, seed);
    }

    /// <summary>Draws everything that has been called up and is not gone yet.</summary>
    private void DrawUpheavals()
    {
        for (int i = _upheavals.Count - 1; i >= 0; i--)
        {
            var up = _upheavals[i];
            float t = _time - up.Landed;
            CallsUp(up.Look, out float before, out float life);
            if (t > life || t < -before - 0.5f) { _upheavals.RemoveAt(i); continue; } // gone, or the clock went round
            if (!_fog.Sees((int)MathF.Floor(up.At.X / ChunkMesher.BlockSize), (int)MathF.Floor(up.At.Z / ChunkMesher.BlockSize))) continue;
            _detail = _eye.DistanceSquaredTo(up.At) > 45f * 45f ? 0.5f : 1f;
            switch (up.Look)
            {
                case MoveLook.Drag: DrawHands(in up, t, life); break;
                case MoveLook.Roots: DrawRoots(in up, t, life); break;
                case MoveLook.Grip: DrawClaw(in up, t, life); break;
                case MoveLook.Thorns: DrawBriars(in up, t, life); break;
                case MoveLook.CallDown: DrawMoonfire(in up, t, life); break;
                default: DrawBreak(in up, t, life); break;
            }
        }
        (_detail, _fade) = (1f, 1f);
    }

    /// <summary>
    /// The height (metres) of the ground as drawn at (x, z) (metres) by a move that landed on ground of
    /// <paramref name="level"/>: up to two steps higher or lower with the land, so that nothing of it hangs over a slope
    /// or is buried in one.
    /// </summary>
    private float LandAt(float x, float z, int level)
    {
        int cx = (int)MathF.Floor(x / ChunkMesher.BlockSize), cz = (int)MathF.Floor(z / ChunkMesher.BlockSize);
        int top = _sim.World.InBounds(cx, 0, cz) ? _sim.World.SurfaceHeight(cx, cz) + 1 : level;
        return GroundAt(x, z, Math.Abs(top - level) <= 2 ? top : level);
    }

    /// <summary>The <paramref name="k"/>-th of <paramref name="n"/> places spread evenly over a ring, on the ground.</summary>
    private Vector3 Spread(Vector3 at, float radius, int level, int k, int n, float r, float inner = 0f)
    {
        float turn = (k * 0.382f + 0.08f * r) * Mathf.Tau, out_ = radius * Mathf.Lerp(inner, 1f, MathF.Sqrt((k + 0.5f) / n));
        var p = at + new Vector3(Mathf.Cos(turn) * out_, 0f, Mathf.Sin(turn) * out_);
        return p with { Y = LandAt(p.X, p.Z, level) };
    }

    /// <summary>A bone, a length of root or of claw from <paramref name="a"/> to <paramref name="b"/>.</summary>
    private void Limb(Vector3 a, Vector3 b, float thick, Color c)
    {
        var d = b - a;
        float len = d.Length();
        if (len > 0.004f) Stick((a + b) * 0.5f, d / len, len + 0.35f * thick, thick, c);
    }

    /// <summary>Earth thrown up where something breaks through the ground at p, <paramref name="t"/> seconds ago.</summary>
    private void Bursts(Vector3 p, float t, float size, uint seed, int level)
    {
        if (t < 0f || t > 0.9f) return;
        float bs = ChunkMesher.BlockSize;
        for (int k = 0; k < N(4); k++)
        {
            float r = Rand(seed, 500 + k), r1 = Rand(seed, 510 + k), turn = (k + r) * Mathf.Tau / 4f;
            var v = new Vector3(Mathf.Cos(turn) * (0.5f + 0.7f * r1), 1.7f + 1.2f * r, Mathf.Sin(turn) * (0.5f + 0.7f * r1)) * size;
            var q = p + v * t - Vector3.Up * (0.5f * Gravity * t * t);
            if (q.Y > LandAt(q.X, q.Z, level)) Tumble(q, (0.1f + 0.12f * r) * bs * size, r1 > 0.5f ? Soil : SoilDark, t * (8f + 6f * r), seed + (uint)k);
        }
        if (t < 0.4f) Puff(p + Vector3.Up * ((0.15f + 1.2f * t) * bs), (0.4f + 1.4f * t) * bs * size, With(DustTan, 0.55f * (1f - t / 0.4f)), Rand(seed, 520));
    }

    /// <summary>The first signs of what is coming, <paramref name="w"/> of the way through its wind-up.</summary>
    private void Stirring(in UnitRenderer.Act act, float w, int level, uint seed)
    {
        float bs = ChunkMesher.BlockSize, f = Seg01(w, 0.3f, 1f);
        if (f <= 0f) return;
        var at = act.At;
        switch (act.Look)
        {
            case MoveLook.Drag:
                // Grave light under the ground, and the tips of fingers feeling their way out of it.
                Pool(at + Vector3.Up * Lift, act.Radius * (0.5f + 0.4f * f), With(GraveLight, 0.2f * f * (0.8f + 0.2f * Mathf.Sin(_time * 17f))), 0.05f, 1.2f, 0.4f);
                for (int k = 0; k < N(9); k++)
                {
                    float r = Rand(seed, k), up = Seg01(f, 0.3f + 0.4f * r, 1f);
                    if (up <= 0f) continue;
                    var p = Spread(at, act.Radius * 0.85f, level, k, 9, r);
                    for (int j = 0; j < 3; j++)
                    {
                        var foot = p + new Vector3(j - 1f, 0f, r - 0.5f) * (0.13f * bs);
                        float feels = Mathf.Sin(_time * (15f + 5f * r) + j * 1.9f + k);
                        Limb(foot, foot + new Vector3(0.06f * feels, 0.3f * up * (0.8f + 0.2f * feels), 0.05f * feels) * bs, 0.075f * bs, Bone);
                    }
                }
                break;
            case MoveLook.Roots:
                // Something running along under the grass from its hands to the ring.
                if (f < 0.2f || !_boulderAt.ContainsKey(act.Id)) _boulderAt[act.Id] = _units!.Fists(act.Id, out var a, out var b) ? (a + b) * 0.5f : Over(act.Id, 0f);
                Furrows(_boulderAt[act.Id], at, act.Radius, level, seed, 1.3f * f, 1f);
                break;
            case MoveLook.Grip:
                // Darkness gathering in the ring, running in from its edge.
                Splat(at + Vector3.Up * Lift, act.Radius * (0.3f + 0.65f * f), With(Night, 0.7f * f), Rand(seed, 1));
                for (int k = 0; k < N(12); k++)
                {
                    float r = Rand(seed, k), v = Mathf.PosMod(_time * (1.2f + 0.5f * r) + r, 1f), turn = (k * 0.382f + v * 0.12f) * Mathf.Tau;
                    var p = at + new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn)) * (act.Radius * (1.1f - 0.9f * v));
                    Puff(p + Vector3.Up * (0.3f * bs), (0.25f + 0.3f * v) * bs, With(Night, 0.6f * f * v), r);
                    if (k % 3 == 0) Glow(p + Vector3.Up * (0.25f * bs), 0.18f * bs, With(Shade, 0.8f * f * (1f - v)), 0.3f, 1.4f, 0.5f);
                }
                break;
            case MoveLook.Thorns:
                // Shoots poking up all round him, turning towards his staff.
                for (int k = 0; k < N(22); k++)
                {
                    float r = Rand(seed, k), up = Seg01(f, 0.5f * r, 0.5f * r + 0.5f);
                    if (up <= 0f) continue;
                    var p = Spread(at, act.Radius * 0.95f, level, k, 22, r, 0.3f);
                    float sways = Mathf.Sin(_time * 11f + k);
                    Limb(p, p + new Vector3(0.06f * sways, 0.42f * up, 0.05f * sways) * bs, 0.07f * bs, Briar);
                    Cube(p + new Vector3(0.06f * sways, 0.42f * up, 0.05f * sways) * bs, 0.09f * bs * up, LeafGreen);
                }
                break;
            case MoveLook.CallDown:
                // A shaft of moonlight coming on over the ring, motes drifting down in it.
                Pool(at + Vector3.Up * Lift, act.Radius * 0.85f, With(Moonlight, 0.35f * f), 0.2f, 1.1f, 0.5f);
                StreakOn(_lights, at + Vector3.Up * (15f * bs), at, act.Radius * 1.5f, With(Moonlight, 0.2f * f), 0.1f);
                for (int k = 0; k < N(16); k++)
                {
                    float r = Rand(seed, k), r1 = Rand(seed, 30 + k), v = Mathf.PosMod(_time * (0.5f + 0.5f * r) + r1, 1f), turn = r1 * Mathf.Tau + v * 2f;
                    var p = at + new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn)) * (act.Radius * 0.85f * MathF.Sqrt(r)) + Vector3.Up * ((9f * (1f - v * v) + 0.2f) * bs);
                    Glow(p, (0.08f + 0.09f * f) * bs, With(MoonCore, f * Math.Min(1f, 5f * (1f - v)) * Math.Min(1f, 4f * v)), 0.8f, 1.5f, 0.5f);
                }
                Lamp(at + Vector3.Up * (1.5f * bs), Moonlight, 1.4f * f, act.Radius * 3f);
                break;
        }
    }

    /// <summary>Earth heaved up in three crooked lines from <paramref name="from"/> to a ring as something runs along under it, <paramref name="ran"/> of the way, <paramref name="left"/> of it still standing.</summary>
    private void Furrows(Vector3 from, Vector3 at, float radius, int level, uint seed, float ran, float left)
    {
        if (left <= 0.02f) return;
        float bs = ChunkMesher.BlockSize, far = new Vector2(at.X - from.X, at.Z - from.Z).Length();
        var way = Flat(at - from);
        var side = way.Cross(Vector3.Up);
        int n = N(Math.Clamp((int)(far / bs * 1.7f), 8, 22));
        for (int line = -1; line <= 1; line++)
            for (int k = 0; k < n; k++)
            {
                float v = (k + 0.5f) / n, r = Rand(seed, 40 + k + line * 23), gone = ran - v;
                if (gone < 0f) continue;
                float up = Ease(Seg01(gone, 0f, 0.12f)) * (1f - 0.4f * Seg01(gone, 0.12f, 0.6f)) * left;
                var p = from + way * (far * v) + side * (line * (0.25f + 0.5f * v) * radius + 0.25f * bs * Mathf.Sin(v * 13f + line * 2f));
                p.Y = LandAt(p.X, p.Z, level) - 0.1f * bs * (1f - left);
                Tumble(p, (0.4f + 0.32f * r) * bs * up, r > 0.5f ? Soil : SoilDark, r * 6f, seed + (uint)(k + line * 30 + 40), 0.8f);
                if (gone < 0.15f) Puff(p + Vector3.Up * (0.25f * bs), 0.45f * bs, With(DustTan, 0.5f * (1f - gone / 0.15f)), r);
            }
    }

    /// <summary>
    /// Dead hands: arms of bone thrust up out of the ground all over the ring, clutching, hauling down whoever they have,
    /// and going back under.
    /// </summary>
    private void DrawHands(in Upheaval up, float t, float life)
    {
        float bs = ChunkMesher.BlockSize;
        int n = N(9);
        float left = 1f - Seg01(t, life - 0.7f, life);
        Pool(up.At + Vector3.Up * Lift, up.Radius * 0.95f, With(GraveLight, 0.2f * left), 0f, 1.2f, 0.3f);
        Splat(up.At + Vector3.Up * Lift, up.Radius * 0.9f, With(SoilDark, 0.75f * left), Rand(up.Seed, 2));
        for (int k = 0; k < n; k++)
        {
            float r = Rand(up.Seed, k), r1 = Rand(up.Seed, 20 + k), r2 = Rand(up.Seed, 40 + k), late = -0.16f + 0.14f * r1;
            var p = Spread(up.At, up.Radius * 0.88f, up.Level, k, n, r);
            float rise = Ease(Seg01(t, late, late + 0.16f)), sink = Ease(Seg01(t, life - 0.75f + 0.3f * r2, life - 0.15f + 0.1f * r2));
            Bursts(p, t - late, 1.1f, up.Seed + (uint)k * 7, up.Level);
            float full = rise * (1f - sink);
            if (full <= 0.02f) continue;
            // Straight up first, then bent over from the elbow, hauling in and down, again and again.
            float clutch = Ease(Seg01(t, late + 0.14f, late + 0.3f)), hauls = clutch * (0.7f + 0.3f * Mathf.Sin(_time * (7f + 3f * r) + k * 1.7f));
            // Those at the edge reach in, those in the middle any way at all.
            float mid = 1f - Seg01(new Vector2(p.X - up.At.X, p.Z - up.At.Z).Length(), 0.2f * up.Radius, 0.75f * up.Radius);
            var inwards = Flat(up.At - p).Rotated(Vector3.Up, (r - 0.5f) * Mathf.Lerp(1.8f, 6f, mid));
            float size = (0.8f + 0.45f * r2) * bs;
            var lean = (Vector3.Up + inwards * (0.3f * (r1 - 0.6f) + 0.18f * hauls)).Normalized();
            var bent = (Vector3.Up * (1f - 0.62f * hauls) + inwards * (0.1f + 0.62f * hauls)).Normalized();
            var foot = p - Vector3.Up * (2.1f * size * (1f - full) + 0.15f * bs);
            var elbow = foot + lean * (1.15f * size);
            var wrist = elbow + bent * (0.95f * size);
            var across = bent.Cross(inwards.Rotated(Vector3.Up, 1.2f)).Normalized();
            if (elbow.Y > p.Y) Limb(foot, elbow, 0.2f * size, BoneDark);
            Limb(elbow + across * (0.08f * size), wrist + across * (0.05f * size), 0.1f * size, Bone);
            Limb(elbow - across * (0.08f * size), wrist - across * (0.05f * size), 0.1f * size, Bone);
            var palm = wrist + bent * (0.17f * size);
            Stick(palm, bent, 0.26f * size, 0.27f * size, Bone);
            // Fingers spread as it breaks out, then closed on what it has.
            var over = across.Cross(bent).Normalized();
            float grips = -0.15f + 1.15f * hauls;
            for (int j = 0; j < 5; j++)
            {
                bool thumb = j == 4;
                float off = thumb ? 0.19f : (j - 1.5f) * 0.088f;
                var root = palm + across * (off * size) + bent * ((thumb ? -0.04f : 0.12f) * size);
                float curl = grips * (thumb ? 0.6f : 1f) + 0.1f * Mathf.Sin(_time * 13f + j + k);
                var d0 = (bent * Mathf.Cos(curl * 0.55f) + over * (Mathf.Sin(curl * 0.55f)) + across * (thumb ? 0.7f : 1.1f * off * (1f - 0.6f * clutch))).Normalized();
                var d1 = (bent * Mathf.Cos(curl * 1.5f) + over * (Mathf.Sin(curl * 1.5f)) + across * (thumb ? 0.15f : 0f)).Normalized();
                var knuckle = root + d0 * (0.23f * size);
                Limb(root, knuckle, 0.07f * size, Bone);
                Limb(knuckle, knuckle + d1 * (0.21f * size), 0.06f * size, j % 2 == 0 ? Bone : Bone.Darkened(0.12f));
            }
        }
        Lamp(up.At + Vector3.Up * bs, GraveLight, 0.6f * left, up.Radius * 3f);
    }

    /// <summary>Roots: thick ones breaking out all round the ring and arching in over it, thinner ones among them, holding, and drawn back under.</summary>
    private void DrawRoots(in Upheaval up, float t, float life)
    {
        float bs = ChunkMesher.BlockSize;
        float left = 1f - Seg01(t, life - 0.6f, life);
        Splat(up.At + Vector3.Up * Lift, up.Radius * 0.95f, With(SoilDark, 0.7f * left), Rand(up.Seed, 2));
        Furrows(up.From, up.At, up.Radius, up.Level, up.Seed, 1.6f, 1f - Ease(Seg01(t, 0.4f, 1.3f)));
        int n = N(13);
        for (int k = 0; k < n; k++)
        {
            float r = Rand(up.Seed, k), r1 = Rand(up.Seed, 20 + k), r2 = Rand(up.Seed, 40 + k), late = -0.2f + 0.16f * r1;
            bool thick = k % 3 != 2;
            float turn = (k + 0.5f * r) * Mathf.Tau / n, out_ = up.Radius * (thick ? 0.92f : 0.5f);
            var p = up.At + new Vector3(Mathf.Cos(turn) * out_, 0f, Mathf.Sin(turn) * out_);
            p.Y = LandAt(p.X, p.Z, up.Level);
            Bursts(p, t - late, thick ? 1.3f : 0.9f, up.Seed + (uint)k * 7, up.Level);
            float grown = Ease(Seg01(t, late, late + 0.26f)) * (1f - Ease(Seg01(t, life - 0.7f + 0.25f * r2, life - 0.1f)));
            if (grown <= 0.03f) continue;
            // Up out of the ground and bent over on itself, further as it takes hold, writhing.
            const int Parts = 8;
            float length = (thick ? 1.15f : 0.75f) * up.Radius * (0.85f + 0.4f * r2) * grown, bend = 0.7f + 1.75f * Ease(Seg01(t, late + 0.1f, late + 0.42f)) * (0.8f + 0.35f * r);
            var inwards = Flat(up.At - p).Rotated(Vector3.Up, (r1 - 0.5f) * 1.1f);
            var side = inwards.Cross(Vector3.Up);
            var a = p - Vector3.Up * (0.12f * bs);
            float width = (thick ? 0.42f : 0.24f) * bs * (0.45f + 0.55f * grown);
            for (int j = 0; j < Parts; j++)
            {
                float v = (j + 0.5f) / Parts, turned = 0.18f + bend * v * v * 1.15f + 0.07f * Mathf.Sin(_time * 5f + j * 0.9f + k * 2f);
                var d = (Vector3.Up * Mathf.Cos(turned) + inwards * Mathf.Sin(turned) + side * (0.3f * Mathf.Sin(v * 5f + r * 9f + _time * 1.7f))).Normalized();
                var b = a + d * (length / Parts);
                if (b.Y < p.Y - 0.1f * bs) break;
                float w = width * (1f - 0.8f * v);
                Limb(a, b, w, (j + k) % 3 == 0 ? BarkDark : Bark.Lerp(BarkDark, 0.35f * r));
                if (j > 1 && (j + k) % 3 == 0)
                {
                    // A rootlet off the side, a leaf here and there.
                    var off = (side * ((j & 2) == 0 ? 1f : -1f) + d * 0.7f).Normalized();
                    Limb(a, a + off * (0.42f * bs * grown), w * 0.4f, BarkDark);
                    if (k % 2 == 0) Tumble(a + off * (0.5f * bs * grown), 0.13f * bs, LeafGreen, r * 6f, up.Seed + (uint)(k * 9 + j), 0.5f);
                }
                a = b;
            }
        }
    }

    /// <summary>A claw of shadow: five black talons as tall as a man up out of a pool of darkness round the ring, closing over the middle of it, hauled down.</summary>
    private void DrawClaw(in Upheaval up, float t, float life)
    {
        float bs = ChunkMesher.BlockSize;
        float left = 1f - Seg01(t, life - 0.6f, life), rise = Ease(Seg01(t, -0.3f, -0.04f)), shut = Ease(Seg01(t, -0.12f, 0.1f)), drawn = Ease(Seg01(t, life - 1f, life - 0.1f));
        Splat(up.At + Vector3.Up * Lift, up.Radius * (0.95f + 0.1f * rise) * (1f - 0.75f * drawn), With(Night, 0.9f * left), Rand(up.Seed, 2));
        Ring(up.At + Vector3.Up * (Lift + 0.01f), up.Radius * (1.02f + 0.03f * Mathf.Sin(_time * 15f)) * (1f - 0.8f * drawn), With(Shade, 0.5f * left), 0.12f, 0.2f, 0.6f);
        float faces = Rand(up.Seed, 3) * Mathf.Tau;
        for (int k = 0; k < 5; k++)
        {
            float r = Rand(up.Seed, 10 + k), turn = faces + (k < 4 ? (k - 1.5f) * 0.62f : MathF.PI);
            var outwards = new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn));
            var p = up.At + outwards * (0.98f * up.Radius);
            p.Y = LandAt(p.X, p.Z, up.Level);
            Bursts(p, t + 0.28f, 1.1f, up.Seed + (uint)k * 7, up.Level);
            const int Parts = 7;
            float length = up.Radius * (k == 4 ? 1.45f : 1.75f) * (0.92f + 0.16f * r) * rise;
            var a = p - Vector3.Up * (length * 0.85f * drawn + 0.35f * bs);
            for (int j = 0; j < Parts; j++)
            {
                // Bent at two knuckles, standing open and then shut so that their points meet.
                float v = (j + 0.5f) / Parts, turned = Mathf.Lerp(-0.35f, 0.05f, shut) + Mathf.Lerp(0.5f, 2.15f, shut) * v + 0.04f * Mathf.Sin(_time * 21f + k) * shut;
                var d = Vector3.Up * Mathf.Cos(turned) - outwards * Mathf.Sin(turned);
                var b = a + d * (length / Parts);
                float w = (j is 2 or 4 ? 0.46f : 0.35f) * bs * (1f - 0.82f * v * v);
                if (b.Y > p.Y - 0.2f * bs)
                {
                    Limb(a, b, w, j == Parts - 1 ? Shade.Darkened(0.35f) : Night.Lerp(Shade, 0.06f + 0.05f * (j & 1)));
                    Streak(a, b, w * 2.1f, With(Shade, 0.35f * left), 0f, 0.3f);
                    if (j % 2 == 0) Puff(a + outwards * (0.2f * bs), 0.5f * bs, With(Night, 0.35f * left), r + j * 0.2f);
                }
                a = b;
            }
        }
        if (t is > 0f and < 0.3f) Halo(up.At + Vector3.Up * bs, up.Radius * (0.4f + 1.6f * t), With(Shade, 0.8f * (1f - t / 0.3f)), 0.2f);
        for (int k = 0; k < N(12); k++)
        {
            // Smoke coming off it.
            float r = Rand(up.Seed, 60 + k), v = Mathf.PosMod(_time * (0.8f + 0.5f * r) + r, 1f), turn = k * 2.4f;
            Puff(up.At + new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn)) * (up.Radius * (0.4f + 0.7f * r)) + Vector3.Up * ((0.2f + 2.4f * v) * bs), (0.4f + 0.6f * v) * bs, With(Night.Lerp(Shade, 0.2f), 0.5f * left * rise * (1f - v)), r);
        }
        Lamp(up.At + Vector3.Up * bs, Shade, 2f * left * rise, up.Radius * 3f);
    }

    /// <summary>Briars: great thorns shooting up in ring after ring from his staff outwards, bent away from him, and withering.</summary>
    private void DrawBriars(in Upheaval up, float t, float life)
    {
        float bs = ChunkMesher.BlockSize;
        for (int ring = 0; ring < 3; ring++)
        {
            int n = N(ring switch { 0 => 8, 1 => 13, _ => 18 });
            float out_ = up.Radius * (0.42f + 0.27f * ring), late = -0.06f + 0.055f * ring;
            for (int k = 0; k < n; k++)
            {
                float r = Rand(up.Seed, k + ring * 30), r1 = Rand(up.Seed, 100 + k + ring * 30), turn = (k + 0.6f * r + 0.5f * (ring & 1)) * Mathf.Tau / n;
                var outwards = new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn));
                var p = up.At + outwards * (out_ * (0.92f + 0.16f * r1));
                p.Y = LandAt(p.X, p.Z, up.Level);
                float from = late + 0.05f * r, shot = Seg01(t, from, from + 0.09f), back = Ease(Seg01(t, life - 0.85f + 0.4f * r1, life - 0.1f));
                if (k % 2 == 0) Bursts(p, t - from, 0.9f, up.Seed + (uint)(k * 7 + ring), up.Level);
                // Past its height, and back to it.
                float full = shot * (1f + 0.25f * MathF.Exp(-9f * Math.Max(0f, t - from - 0.09f)) * MathF.Cos(28f * Math.Max(0f, t - from - 0.09f))) * (1f - back);
                if (full <= 0.03f) continue;
                float tall = (1.5f + 1.1f * r) * bs * (1f + 0.12f * ring) * full, width = (0.27f + 0.1f * r1) * bs * (0.4f + 0.6f * (1f - back));
                var side = outwards.Cross(Vector3.Up) * (r1 - 0.5f);
                var a = p - Vector3.Up * (0.1f * bs);
                for (int j = 0; j < 5; j++)
                {
                    float v = (j + 0.5f) / 5f, turned = -0.1f + 1.05f * v * v + 0.15f * r;
                    var d = (Vector3.Up * Mathf.Cos(turned) + (outwards + side) * Mathf.Sin(turned)).Normalized();
                    var b = a + d * (tall / 5f);
                    Limb(a, b, width * (1f - 0.85f * v), j == 4 ? BriarTip : Briar.Lerp(BarkDark, 0.3f * r + 0.5f * back));
                    if (j is 1 or 2 && _detail >= 1f)
                    {
                        var off = (outwards.Cross(Vector3.Up) * ((j + k) % 2 == 0 ? 1f : -1f) + d * 0.5f).Normalized();
                        Limb(b, b + off * (0.24f * bs * full), 0.07f * bs, BriarTip);
                    }
                    a = b;
                }
            }
        }
        // The charm that drives it running out along the ground.
        if (t < 0.3f) Ring(up.At + Vector3.Up * Lift, up.Radius * (0.3f + 0.8f * Ease(Seg01(t, -0.06f, 0.24f))), With(WispLight, 0.9f * (1f - Math.Max(0f, t) / 0.3f)), 0.16f, 0.4f, 0.6f);
        for (int k = 0; k < N(14); k++)
        {
            // Leaves shaken loose.
            float r = Rand(up.Seed, 300 + k), r1 = Rand(up.Seed, 320 + k), u = t / (0.8f + 0.5f * r);
            if (u is < 0f or > 1f) continue;
            float turn = (k * 0.382f) * Mathf.Tau + u, high = 2.6f * r1 * bs * MathF.Sin(MathF.PI * Math.Min(1f, 0.25f + 0.75f * u));
            var p = Spread(up.At, up.Radius, up.Level, k, 14, r) + new Vector3(Mathf.Cos(turn) * 0.7f * u, 0f, Mathf.Sin(turn) * 0.7f * u) * bs + Vector3.Up * high;
            Tumble(p, 0.12f * bs, r > 0.5f ? LeafGreen : Briar.Lightened(0.2f), u * 9f, up.Seed + (uint)k, 0.4f);
        }
    }

    /// <summary>Moonfire: a pillar of white light down on the ring with splinters of it all round, and cold blue flames where it struck.</summary>
    private void DrawMoonfire(in Upheaval up, float t, float life)
    {
        float bs = ChunkMesher.BlockSize, falls = Seg01(t, -0.12f, 0f), gone = Seg01(t, 0.12f, 0.55f), full = (1f - gone) * (1f - gone);
        var sky = up.At + Vector3.Up * (22f * bs);
        var foot = sky.Lerp(up.At, falls * falls);
        if (full > 0f)
        {
            float beat = 0.92f + 0.08f * Mathf.Sin(_time * 47f);
            StreakOn(_puffs, sky, foot, up.Radius * 1.7f * (1f - 0.5f * gone), With(Moonlight, 0.55f * full), 0f);
            Streak(sky, foot, up.Radius * 1.25f * (1f - 0.6f * gone) * beat, With(Moonlight, 0.8f * full), 0.4f, 0.4f);
            Streak(sky, foot, up.Radius * 0.6f * (1f - 0.8f * gone) * beat, With(MoonCore, 0.95f * full), 1f, 0.8f);
            for (int k = 0; k < N(9); k++)
            {
                // Splinters of it coming down beside it.
                float r = Rand(up.Seed, k), late = 0.24f * Rand(up.Seed, 20 + k), u = Seg01(t, -0.12f + late, 0.03f + late);
                if (u is <= 0f or >= 1f) continue;
                var p = Spread(up.At, up.Radius, up.Level, k, 9, r) + Vector3.Up * ((1f - u) * 15f * bs);
                Streak(p + Vector3.Up * (2.4f * bs), p, 0.22f * bs, With(MoonCore, 0.9f), 0.9f, 0.5f);
            }
        }
        if (t < 0f) return;
        if (t < 0.32f)
        {
            float f = t / 0.32f;
            Glow(up.At + Vector3.Up * (0.5f * bs), up.Radius * (0.9f + 0.7f * f), With(MoonCore, 0.9f * (1f - f)), 0.8f, 1.5f, 0.5f);
            Ring(up.At + Vector3.Up * Lift, up.Radius * (0.3f + 1.1f * Ease(f)), With(MoonCore, 1f - f), 0.22f, 0.6f);
        }
        float left = 1f - Seg01(t, 0.6f, life), grown = Ease(Seg01(t, 0f, 0.1f));
        Pool(up.At + Vector3.Up * Lift, up.Radius * 1.02f, With(MoonDeep, 0.75f * left), 0.05f, 1f, 0.8f);
        int n = N(20);
        for (int k = 0; k < n; k++)
        {
            float r = Rand(up.Seed, 200 + k), r1 = Rand(up.Seed, 230 + k);
            var p = Spread(up.At, up.Radius * 0.98f, up.Level, k, n, r);
            float lick = 0.6f + 0.4f * Mathf.Sin(_time * (7f + 6f * r) + r1 * Mathf.Tau), whole = Seg01(left * 1.7f - 0.7f * k / n, 0f, 0.6f) * grown;
            Tongue(p, (1.1f + 1.7f * r) * bs * lick * whole, (0.55f + 0.4f * r1) * bs * (0.5f + 0.5f * whole),
                new Vector3(Mathf.Sin(_time * 4f + r * 9f), 0f, Mathf.Cos(_time * 3.4f + r1 * 9f)) * (0.12f * bs), whole, MoonDeep, Moonlight, MoonCore);
            if (k % 3 != 0) continue;
            float rises = Mathf.PosMod(_time * 0.7f + r, 1f);
            Glow(p + Vector3.Up * ((0.4f + 3.4f * rises) * bs), 0.1f * bs, With(MoonCore, whole * (1f - rises)), 0.8f, 1.4f, 0.5f);
        }
        Lamp(up.At + Vector3.Up * (1.2f * bs), Moonlight, 1.6f * left + 5f * (1f - Seg01(t, 0f, 0.25f)), up.Radius * 4f);
    }

    /// <summary>
    /// The ground broken by a heavy blow: cracks run out from under it and slabs heave up in a wave, tipped away from
    /// where it fell, drop back, lie there tilted and sink into the grass.
    /// </summary>
    private void DrawBreak(in Upheaval up, float t, float life)
    {
        float bs = ChunkMesher.BlockSize, left = 1f - Ease(Seg01(t, life - 0.75f, life)), ran = Ease(Seg01(t, 0f, 0.13f));
        // A blow all round a boss leaves it standing in the middle; any other breaks the ground right under it.
        bool round = up.Look is MoveLook.Quake or MoveLook.Trample;
        int cracks = N(9);
        for (int k = 0; k < cracks; k++)
        {
            float r = Rand(up.Seed, k), turn = (k + 0.7f * r) * Mathf.Tau / cracks;
            var a = up.At + new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn)) * (0.15f * up.Radius);
            for (int j = 0; j < 4; j++)
            {
                // Each runs on crookedly, thinner and thinner.
                if (ran * 4f < j) break;
                float r1 = Rand(up.Seed, 40 + k * 4 + j);
                turn += (r1 - 0.5f) * 0.9f;
                var b = a + new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn)) * (0.27f * up.Radius * Math.Min(1f, ran * 4f - j));
                var (p, q) = (a with { Y = LandAt(a.X, a.Z, up.Level) }, b with { Y = LandAt(b.X, b.Z, up.Level) });
                float wide = (0.19f - 0.04f * j) * bs * left;
                if (wide > 0.01f)
                {
                    var d = q - p;
                    if (d.LengthSquared() > 1e-5f) _shots.Add(d.Cross(Vector3.Up).Normalized() * wide, Vector3.Up * 0.02f, d, (p + q) * 0.5f, SoilDark.Darkened(0.55f));
                }
                a = b;
            }
        }
        int slabs = N(Math.Clamp((int)(up.Radius / bs * 7f), 12, 28));
        for (int k = 0; k < slabs; k++)
        {
            float r = Rand(up.Seed, 200 + k), r1 = Rand(up.Seed, 230 + k), r2 = Rand(up.Seed, 260 + k);
            var p = Spread(up.At, up.Radius * 0.92f, up.Level, k, slabs, r, round ? 0.42f : 0.12f);
            var outwards = Flat(p - up.At).Rotated(Vector3.Up, (r1 - 0.5f) * 0.8f);
            float off = new Vector2(p.X - up.At.X, p.Z - up.At.Z).Length() / up.Radius, late = 0.02f + 0.16f * off, since = t - late;
            if (since < 0f) continue;
            // Up fast, tipped over outwards, down again by its own weight, and lying crooked after.
            float heaves = MathF.Sin(MathF.PI * Seg01(since, 0f, 0.34f)), lies = Ease(Seg01(since, 0.05f, 0.3f));
            float size = (0.62f + 0.55f * r) * bs * (1.1f - 0.4f * off), tips = (0.3f + 0.35f * r2) * lies + (0.35f + 0.3f * r1) * heaves;
            var axis = outwards.Cross(Vector3.Up).Normalized();
            var turned = new Basis(axis, -tips) * new Basis(Vector3.Up, r2 * 6f);
            var at = p + Vector3.Up * ((0.02f + 0.85f * heaves * (1.15f - off) * (0.7f + 0.6f * r)) * bs - 0.55f * size * (1f - left));
            _shots.Add(turned.X * size, turned.Y * (0.3f * size), turned.Z * (size * (0.7f + 0.4f * r1)), at, (k % 3 == 0 ? RockDark : k % 3 == 1 ? Soil : Soil.Lerp(Rock, 0.5f)).Darkened(0.12f * r2));
            if (k % 3 == 0) Bursts(p, since, 0.95f, up.Seed + (uint)k * 11, up.Level);
        }
    }
}
