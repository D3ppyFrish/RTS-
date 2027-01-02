using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;

namespace Rts.Game;

/// <summary>
/// What has hold of a unit, drawn round its body where that is (<see cref="UnitRenderer.Ties"/>): a spider's silk wound
/// about it and made fast to the ground all round, each strand stretching as it drags itself along until it parts, whips
/// back and is caught up behind it again; the Elves' roots coming up out of the ground beside its feet, over and round
/// its legs to the thigh, and drawing tight; and the sand closing round one that is down in it. When it comes free the
/// silk flies off it in shreds and the roots let go and draw back into the ground.
/// </summary>
public partial class CombatRenderer
{
    private const int Strands = 9, RootsALeg = 3;
    /// <summary>Seconds a strand that has parted is seen whipping back, and until it has caught again; seconds what is torn off flies.</summary>
    private const float SnapLife = 0.3f, CatchAgain = 0.45f, TornLife = 0.75f;

    private static readonly Color SilkGrey = new(0.74f, 0.75f, 0.76f), RootGreen = new(0.36f, 0.42f, 0.2f), WetSand = new(0.55f, 0.44f, 0.28f), PaleSand = new(0.83f, 0.72f, 0.5f);

    private struct Strand
    {
        /// <summary>Where it is fast to the ground (metres), when it was made fast, and when it parted (under 0 for one that holds).</summary>
        public Vector3 Ground;
        public float Fast, Parted;
        public bool Set;
    }

    private sealed class Binding
    {
        public DetailedUnits.SnareKind Kind;
        public uint Seed;
        public long Frame;
        public readonly Strand[] Strands = new Strand[Math.Max(CombatRenderer.Strands, 4 * RootsALeg)];
        /// <summary>When it came free (under 0 while it holds), where it stood, and its body then.</summary>
        public float Freed = -1f, Began;
        public DetailedUnits.Tie Last;
        public float Ground;
        public Vector3 Was, Going;
    }

    private readonly Dictionary<int, Binding> _bindings = new();
    private readonly List<int> _bindingsOver = new();
    private long _bindFrame;
    private int _silkDrawn, _rootsDrawn, _strandsParted, _sandRings;

    /// <summary>For scripted tests: units drawn wound in silk, held by roots and with the sand round them this frame, and strands of silk that parted so far.</summary>
    public string DescribeSnares() => $"in_silk={_silkDrawn} in_roots={_rootsDrawn} in_sand={_sandRings} strands_parted={_strandsParted}";

    private void DrawSnares()
    {
        (_silkDrawn, _rootsDrawn, _sandRings) = (0, 0, 0);
        if (_units == null) return;
        _bindFrame++;
        foreach (var (tie, ground) in _units.Ties())
        {
            var snare = tie.Snare;
            if (snare.Kind is DetailedUnits.SnareKind.Ice or DetailedUnits.SnareKind.Stone or DetailedUnits.SnareKind.None) continue;
            _detail = _eye.DistanceSquaredTo(tie.Hips) > 45f * 45f ? 0.5f : 1f;
            if (snare.Kind == DetailedUnits.SnareKind.Sand)
            {
                DrawSand(in tie, ground);
                continue;
            }
            if (!_bindings.TryGetValue(tie.Id, out var b) || b.Kind != snare.Kind || b.Freed >= 0f && snare.Freed > 90f)
            {
                if (snare.Freed < 90f) continue;
                _bindings[tie.Id] = b = new Binding { Kind = snare.Kind, Seed = Mix((uint)tie.Id * 2654435761u + (uint)(_time * 20f)), Began = _time, Was = tie.Middle };
            }
            b.Frame = _bindFrame;
            if (snare.Freed < 90f && b.Freed < 0f) b.Freed = _time;
            // Which way it drags itself, over a few frames.
            b.Going = b.Going.Lerp((tie.Middle - b.Was) with { Y = 0f }, 0.15f);
            (b.Was, b.Last, b.Ground) = (tie.Middle, tie, ground);
            if (snare.Kind == DetailedUnits.SnareKind.Web) DrawSilk(b);
            else DrawGrip(b);
        }
        // Those that are no longer there (struck down, or free for a while): what is left of it falls away.
        _bindingsOver.Clear();
        foreach (var (id, b) in _bindings)
        {
            if (b.Frame == _bindFrame) continue;
            if (b.Freed < 0f) b.Freed = _time;
            float t = _time - b.Freed;
            if (t < 0f || t > TornLife || _bindFrame - b.Frame > 200) { _bindingsOver.Add(id); continue; }
            _detail = _eye.DistanceSquaredTo(b.Last.Hips) > 45f * 45f ? 0.5f : 1f;
            if (b.Kind == DetailedUnits.SnareKind.Web) DrawSilk(b);
            else DrawGrip(b);
        }
        foreach (int id in _bindingsOver) _bindings.Remove(id);
        (_detail, _fade) = (1f, 1f);
    }

    /// <summary>A thread from a to b hanging a little (<paramref name="sag"/>, metres at its middle), as far along as it has got (<paramref name="grown"/>, 0..1).</summary>
    private void Thread(Vector3 a, Vector3 b, float sag, float thick, Color c, int parts, float grown = 1f)
    {
        var from = a;
        for (int k = 1; k <= parts; k++)
        {
            float v = k * grown / parts;
            var to = a.Lerp(b, v) + Vector3.Down * (sag * 4f * v * (1f - v));
            Limb(from, to, thick, c);
            from = to;
        }
    }

    private void DrawSilk(Binding b)
    {
        var tie = b.Last;
        uint seed = b.Seed;
        float free = b.Freed < 0f ? -1f : _time - b.Freed, hold = b.Freed < 0f ? tie.Snare.Hold : 1f, tall = tie.Tall;
        float thick = 0.011f * MathF.Sqrt(Math.Max(0.6f, tall / 0.97f));
        _silkDrawn++;
        // Wound round it: loops at every slant from its hips to its breast, each going round it as it takes hold; torn, they
        // fly outwards in pieces.
        float off = free < 0f ? 0f : free, torn = free < 0f ? 1f : 1f - Seg01(free, 0.05f, 0.4f);
        int loops = N(8), parts = _detail > 0.9f ? 12 : 7;
        for (int k = 0; k < loops && torn > 0.02f; k++)
        {
            float r = Rand(seed, k), r1 = Rand(seed, 20 + k), r2 = Rand(seed, 40 + k), v = (k + 0.5f * r) / loops;
            float went = Seg01(hold, 0.4f * v, 0.4f * v + 0.6f);
            if (went <= 0f) continue;
            // (Round a beast's barrel, that is, up over its back and under its belly.)
            var middle = tie.Hips.Lerp(tie.Breast, tie.Beast ? v : 1.12f * v) + (tie.Beast ? Vector3.Zero : tie.Breast.DirectionTo(tie.Head) * (0.02f * tall));
            var axis = tie.Hips.DirectionTo(tie.Breast);
            var ahead = ((tie.Beast ? tie.Aside.Cross(axis) : tie.Ahead) + axis * (0.9f * (r1 - 0.5f))).Normalized();
            var aside = (tie.Aside + axis * (0.9f * (r2 - 0.5f))).Normalized();
            float wide = tie.Wide * (1.12f + 0.12f * r) + thick, deep = tie.Deep * (1.1f + 0.12f * r1) + thick, start = r * MathF.Tau;
            var from = Around(0f);
            for (int j = 1; j <= parts; j++)
            {
                float at = j / (float)parts;
                if (at > went + 0.001f) break;
                var to = Around(at);
                if (free < 0f) Limb(from, to, thick * (0.8f + 0.5f * r2), (j + k) % 4 == 0 ? SilkGrey : Silk);
                else if ((j + k) % 2 == 0)
                {
                    // A shred of it, thrown out and falling.
                    var away = ((from + to) * 0.5f - middle).Normalized() * (1.6f + 1.4f * Rand(seed, 60 + j + k * 13)) + Vector3.Up * (0.7f + r);
                    var move = away * off - Vector3.Up * (0.5f * Gravity * 0.45f * off * off);
                    Limb(from + move, to + move + Vector3.Down * (0.1f * off), thick * torn, Silk);
                }
                from = to;
            }

            Vector3 Around(float u)
            {
                float turn = start + u * MathF.Tau;
                // (Not quite round: silk lies in straight lines from one thing it goes over to the next.)
                float bulge = 1f + 0.07f * MathF.Sin(turn * 3f + r * 9f);
                return middle + ahead * (MathF.Cos(turn) * deep * bulge) + aside * (MathF.Sin(turn) * wide * bulge);
            }
        }
        // Its shins bound too.
        if (free < 0f)
            for (int leg = 0; leg < tie.Legs; leg++)
            {
                var (foot, knee) = tie.Leg(leg);
                for (int k = 0; k < N(3); k++)
                {
                    var c = foot.Lerp(knee, 0.25f + 0.3f * k);
                    float wide = 0.062f * tall * (1.1f - 0.1f * k) * Seg01(hold, 0.3f, 1f), tilt = 0.6f * (Rand(seed, 80 + k + leg * 5) - 0.5f);
                    var was = c + tie.Ahead * wide;
                    for (int j = 1; j <= 6; j++)
                    {
                        float turn = j * MathF.Tau / 6f;
                        var to = c + tie.Ahead * (MathF.Cos(turn) * wide) + tie.Aside * (MathF.Sin(turn) * wide) + Vector3.Up * (MathF.Sin(turn + k) * wide * tilt);
                        Limb(was, to, thick, Silk);
                        was = to;
                    }
                }
            }
        // Fast to the ground all round.
        int n = N(Strands);
        float rest = 0.62f * tall, most = 1.12f * tall;
        // (A beast is longer than it is wide, and so is the ring of silk about it.)
        var length = tie.Beast ? (tie.Breast - tie.Hips) with { Y = 0f } * 0.5f : Vector3.Zero;
        var under = Flatten(tie.Middle);
        Span<Vector3> tops = stackalloc Vector3[Strands];
        Span<bool> whole = stackalloc bool[Strands];
        int level = (int)MathF.Round(b.Ground / ChunkMesher.BlockSize);
        for (int k = 0; k < n; k++)
        {
            ref var strand = ref b.Strands[k];
            float r = Rand(seed, 100 + k), r1 = Rand(seed, 120 + k), turn = (k + 0.6f * r) * MathF.Tau / n;
            var way = new Vector3(MathF.Cos(turn), 0f, MathF.Sin(turn));
            if (!strand.Set)
            {
                (strand.Set, strand.Fast, strand.Parted) = (true, b.Began + 0.12f * r1, -1f);
                strand.Ground = OnLand(under + Along(way) + way * (rest * (0.72f + 0.5f * r1)));
            }
            else if (strand.Parted >= 0f && _time - strand.Parted > CatchAgain && free < 0f)
            {
                // Caught up again, on the ground it is being dragged away from.
                var back = b.Going.LengthSquared() > 1e-7f ? -b.Going.Normalized() : way;
                var to = (back + way * 0.8f).Normalized();
                (strand.Fast, strand.Parted) = (_time, -1f);
                strand.Ground = OnLand(under + Along(to) + to * (rest * (0.55f + 0.4f * r1)));
            }
            // From whatever of it is on that side: a shoulder, its hips, the nearest knee or fist.
            float side = way.Dot(tie.Aside);
            Vector3 top;
            if (k % 4 == 0) top = (tie.Beast && way.Dot(tie.Ahead) < 0f ? tie.Hips : tie.Breast) + tie.Aside * (MathF.Sign(side) * tie.Wide * 0.95f) + Vector3.Up * (0.05f * tall);
            else if (k % 4 == 1)
            {
                top = tie.Knee0;
                for (int leg = 1; leg < tie.Legs; leg++)
                    if (tie.Leg(leg).Knee is var knee && knee.DistanceSquaredTo(strand.Ground) < top.DistanceSquaredTo(strand.Ground)) top = knee;
            }
            else if (k % 4 == 2) top = tie.Middle + Along(way) + way * (0.9f * tie.Deep);
            else top = tie.Hand0.DistanceSquaredTo(strand.Ground) < tie.Hand1.DistanceSquaredTo(strand.Ground) ? tie.Hand0 : tie.Hand1;
            tops[k] = top;
            float far = top.DistanceTo(strand.Ground);
            if (strand.Parted < 0f && (free >= 0f || far > most * (0.85f + 0.3f * r)))
            {
                strand.Parted = _time;
                if (free < 0f) _strandsParted++;
            }
            if (strand.Parted >= 0f)
            {
                float t = _time - strand.Parted;
                if (t > SnapLife) continue;
                // Parted in the middle: the one end whips back to the body, the other drops where it was fast.
                float left = 1f - t / SnapLife;
                var lash = Vector3.Up * (0.25f * tall * MathF.Sin(t * 30f + k) * left);
                Thread(top, top.Lerp(strand.Ground, 0.5f * left) + lash, 0.1f * tall * t / SnapLife, thick, Silk, 3);
                Thread(strand.Ground, strand.Ground.Lerp(top, 0.4f * left) + Vector3.Down * (0.3f * tall * (1f - left) * 0.4f), 0f, thick * left, Silk, 2);
                continue;
            }
            float grown = Seg01(_time, strand.Fast, strand.Fast + 0.13f) * Math.Min(1f, hold * 2f);
            if (grown <= 0f) continue;
            // Taut, it hums with the pull; slack, it hangs.
            float slack = Math.Max(0f, 1f - far / rest), hum = 0.006f * tall * MathF.Sin(_time * 60f + k * 2f) * Seg01(far, rest, most);
            Thread(top + Vector3.Up * hum, strand.Ground, 0.22f * tall * slack, thick * (1.15f - 0.35f * Seg01(far, rest, most)), Silk, 3, grown);
            // Where it is stuck, a splayed foot of it.
            if (grown >= 1f && _detail > 0.9f)
                for (int j = -1; j <= 1; j += 2)
                    Limb(strand.Ground + Vector3.Up * 0.01f, OnLand(strand.Ground + way.Rotated(Vector3.Up, 0.9f * j) * (0.09f * tall)) + Vector3.Up * 0.006f, thick * 0.9f, SilkGrey);
            whole[k] = grown >= 1f;
        }
        if (free >= 0f) return;
        // Threads across from one to the next: the web itself.
        for (int k = 0; k < n; k++)
        {
            int next = (k + 1) % n;
            if (!whole[k] || !whole[next] || b.Strands[k].Ground.DistanceTo(b.Strands[next].Ground) > 1.05f * tall) continue;
            for (int j = 0; j < (_detail > 0.9f ? 3 : 1); j++)
            {
                float v = 0.45f + 0.21f * j;
                Thread(tops[k].Lerp(b.Strands[k].Ground, v), tops[next].Lerp(b.Strands[next].Ground, v), 0.035f * tall, thick * 0.75f, j == 1 ? SilkGrey : Silk, 2);
            }
        }

        Vector3 Flatten(Vector3 p) => p with { Y = b.Ground };
        Vector3 Along(Vector3 way) => tie.Beast ? length * way.Dot(tie.Ahead) : Vector3.Zero;
        Vector3 OnLand(Vector3 p) => p with { Y = LandAt(p.X, p.Z, level) };
    }

    private void DrawGrip(Binding b)
    {
        var tie = b.Last;
        uint seed = b.Seed;
        float free = b.Freed < 0f ? -1f : _time - b.Freed, tall = tie.Tall, since = _time - b.Began;
        // Come free, they are torn off its legs and go back the way they came.
        float hold = free < 0f ? Math.Max(tie.Snare.Hold, 0.02f) : 1f - Seg01(free, 0.05f, 0.5f);
        int level = (int)MathF.Round(b.Ground / ChunkMesher.BlockSize);
        _rootsDrawn++;
        Splat(tie.Middle with { Y = b.Ground + Lift }, (tie.Beast ? 0.8f : 0.62f) * tall, With(SoilDark, 0.5f * hold), Rand(seed, 2));
        int each = tie.Beast ? N(2) : N(RootsALeg), parts = _detail > 0.9f ? 22 : 10;
        for (int side = 0; side < tie.Legs; side++)
        {
            var (foot, knee) = tie.Leg(side);
            var thigh = tie.Beast ? knee + Vector3.Up * (0.22f * tall) : tie.Hips + (knee - tie.Hips) * 0.25f;
            var outside = Flat(tie.Aside * ((side & 1) == 0 ? -1f : 1f));
            for (int k = 0; k < each; k++)
            {
                int which = side * RootsALeg + k;
                float r = Rand(seed, which), r1 = Rand(seed, 20 + which), r2 = Rand(seed, 40 + which);
                ref var root = ref b.Strands[which];
                if (!root.Set)
                {
                    var from = outside.Rotated(Vector3.Up, (k - 1) * 1.45f + 0.8f * (r - 0.5f)) * (tall * (0.17f + 0.2f * r1));
                    root = new Strand { Set = true, Ground = foot + from };
                    root.Ground.Y = LandAt(root.Ground.X, root.Ground.Z, level);
                }
                if (free < 0f) Bursts(root.Ground, since - 0.05f * k, 0.55f * MathF.Sqrt(tall), seed + (uint)which * 7, level);
                float grown = Ease(Seg01(hold, 0.12f * r2, 0.88f + 0.12f * r2));
                if (grown <= 0.02f) continue;
                // Up out of the ground, over in an arch, and round and round the leg; the last of it feeling about.
                var start = Flat(root.Ground - foot);
                float squeeze = 1f - 0.12f * MathF.Max(0f, MathF.Sin(_time * 5.5f + which));
                float turns = 1.3f + 0.6f * r1, dir = (which & 1) == 0 ? 1f : -1f, high = k == 1 ? 1.2f + 0.2f * r2 : 0.65f + 0.5f * r2, width = (k == 1 ? 0.06f : 0.042f) * tall;
                var arrive = Leg(0f);
                // (Coming at the leg from the side it goes round it by: out along the ground, then up and in.)
                var arch = root.Ground.Lerp(arrive, 0.6f) + Vector3.Up * (tall * (0.03f + 0.09f * r)) + Vector3.Up.Cross(start) * (-dir * tall * (0.13f + 0.09f * r2));
                var a = root.Ground - Vector3.Up * (0.06f * tall) + start * (0.03f * tall);
                for (int j = 1; j <= parts; j++)
                {
                    float v = j / (float)parts * grown;
                    Vector3 p;
                    const float Over = 0.27f;
                    if (v < Over)
                    {
                        float q = v / Over;
                        p = root.Ground.Lerp(arch, q).Lerp(arch.Lerp(arrive, q), q);
                    }
                    else p = Leg((v - Over) / (1f - Over));
                    // Torn loose, it writhes.
                    if (free >= 0f) p += (start * MathF.Sin(free * 26f + j) + Vector3.Up * MathF.Cos(free * 21f + j * 1.3f)) * (0.05f * tall * v) + start * (0.12f * tall * Seg01(free, 0f, 0.15f) * v);
                    float w = width * (0.16f + 0.84f * MathF.Pow(1f - v, 0.75f)) * (0.55f + 0.45f * grown) * (1f + 0.13f * MathF.Sin(j * 2.3f + which));
                    Limb(a, p, w, (j + which) % 7 == 0 ? RootGreen : Bark.Lerp(BarkDark, 0.25f + 0.55f * Rand(seed, which * 31 + j)));
                    if (_detail > 0.9f && j > 4 && (j + which) % 6 == 0)
                    {
                        // A rootlet, and now and then a leaf at the end of it.
                        var off = (p - a).Cross(Vector3.Up).Normalized() * ((j & 4) == 0 ? 0.075f : -0.075f) * tall + Vector3.Up * (0.03f * tall);
                        Limb(p, p + off, w * 0.45f, BarkDark);
                        if ((j + k) % 2 == 0) Tumble(p + off * 1.15f, 0.03f * tall, LeafGreen, r * 7f + j, seed + (uint)(which * 17 + j), 0.45f);
                    }
                    a = p;
                }

                Vector3 Leg(float w)
                {
                    // Along the leg from the ankle up: past the knee and on up the thigh.
                    float along = w * high * 1.45f;
                    var c = along < 1f ? foot.Lerp(knee, along) : knee.Lerp(thigh, along - 1f);
                    float turn = dir * w * turns * MathF.Tau;
                    float round = (0.075f + 0.02f * along) * tall * squeeze + width * 0.35f * (1f - w) + 0.09f * tall * Seg01(w, 0.86f, 1f);
                    // (It comes to the leg on the side it came up on.)
                    var one = start;
                    var two = Vector3.Up.Cross(one);
                    return c + one * (MathF.Cos(turn) * round) + two * (MathF.Sin(turn) * round) + Vector3.Up * (0.02f * tall);
                }
            }
        }
        if (free < 0f || free > TornLife) return;
        // Bits of root and bark flung off as it wrenches loose.
        for (int k = 0; k < N(12); k++)
        {
            float r = Rand(seed, 200 + k), r1 = Rand(seed, 220 + k), turn = (k + r) * MathF.Tau / 12f;
            var (low, high) = tie.Leg(k % tie.Legs);
            var at = high.Lerp(low, r1);
            var v = new Vector3(MathF.Cos(turn) * (0.7f + r1), 1.5f + 1.3f * r, MathF.Sin(turn) * (0.7f + r1)) * MathF.Sqrt(tall);
            var p = at + v * free - Vector3.Up * (0.5f * Gravity * free * free);
            if (p.Y < b.Ground + 0.01f) p.Y = b.Ground + 0.01f;
            Tumble(p, 0.05f * tall * (1f - Seg01(free, 0.5f, TornLife)), k % 4 == 3 ? LeafGreen : k % 2 == 0 ? Bark : BarkDark, free * (9f + 8f * r), seed + (uint)k * 3, 0.55f);
        }
    }

    /// <summary>The sand round one that is down in it: wet and dark where it goes in, dimpled, with rings going out as it struggles.</summary>
    private void DrawSand(in DetailedUnits.Tie tie, float ground)
    {
        float hold = tie.Snare.Hold, tall = tie.Tall, depth = ground - Math.Min(tie.Foot0.Y, tie.Foot1.Y), size = tie.Beast ? 1.45f : 1f;
        if (hold <= 0.02f || depth <= 0.02f) return;
        _sandRings++;
        var at = tie.Middle with { Y = ground + Lift };
        uint seed = Mix((uint)tie.Id * 40503u);
        Splat(at, 0.36f * size * tall * hold, With(WetSand, 0.8f * hold), Rand(seed, 1));
        for (int k = 0; k < N(3); k++)
        {
            float t = _time * 0.55f + k / 3f + Rand(seed, 2), u = t - MathF.Floor(t);
            Ring(at + Vector3.Up * (0.004f * k), (0.22f + 0.5f * u) * size * tall, With(k % 2 == 0 ? WetSand : PaleSand, 0.7f * hold * (1f - u) * Math.Min(1f, u * 5f)), 0.3f, 0f, 1f);
        }
        // Grains thrown off each leg as it is hauled up.
        for (int k = 0; k < N(5); k++)
        {
            float t = _time * 1.3f + Rand(seed, 10 + k), u = t - MathF.Floor(t), r = Rand(seed + (uint)(int)t * 31u, 20 + k), turn = r * MathF.Tau;
            var v = new Vector3(MathF.Cos(turn) * 0.5f, 1.3f + 0.6f * r, MathF.Sin(turn) * 0.5f) * MathF.Sqrt(tall);
            float s = u * 0.6f;
            var p = at + new Vector3(MathF.Cos(turn), 0f, MathF.Sin(turn)) * (0.12f * size * tall) + v * s - Vector3.Up * (0.5f * Gravity * s * s);
            if (p.Y > ground) Tumble(p, 0.028f * tall, k % 2 == 0 ? PaleSand : WetSand, t * 9f, seed + (uint)k);
        }
    }
}
