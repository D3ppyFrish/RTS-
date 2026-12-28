using System;
using Godot;
using Rts.Game.Detail;

namespace Rts.Game;

/// <summary>
/// What comes out of the telegraphed moves of the bosses that do not go on two legs (see <c>CombatRenderer.Throws.cs</c>
/// for the rest, and the poses of <c>Detail/DetailedUnits.BeastMoves.cs</c>): the hydra's venom, a stream out of each of
/// its mouths, and the brood mother's acid, gathering in the jaws and dripping first and lying in a seething pool where
/// it lands; the swamp leviathan's wave of mud, thrown up by its snout and running along the ground to break over the
/// ring; and the flight of arrows the archers on the war mammoth's back loose at theirs. Each arrives on the tick the
/// move lands.
/// </summary>
public partial class CombatRenderer
{
    private static readonly Color MudWet = new(0.33f, 0.24f, 0.15f), MudDark = new(0.21f, 0.15f, 0.09f), MudPale = new(0.47f, 0.37f, 0.25f),
        Bile = new(0.4f, 0.62f, 0.06f), BileDark = new(0.2f, 0.34f, 0.04f);
    private long _spews, _mudWaves, _volleys;

    /// <summary>For scripted tests: venom and acid spat, waves of mud thrown up and volleys loosed off a beast's back by bosses, as drawn.</summary>
    public string DescribeSpouts() => $"boss_spews={_spews} boss_mudwaves={_mudWaves} boss_volleys={_volleys}";

    /// <summary>Seconds after a blob of what is spat has landed that the last of the stream lands.</summary>
    private const float Spouts = 0.34f;

    /// <summary>
    /// Bile or acid: gathering between the jaws of each head as the move is wound up, dripping from them, then a stream of
    /// it from each to the ring, swept over it, and a pool of it seething there after.
    /// </summary>
    private void DrawSpew(in UnitRenderer.Act act)
    {
        float bs = ChunkMesher.BlockSize, t = act.Since, w = 1f + t / Math.Max(0.05f, act.WindFor), flies = DetailedUnits.ThrownBefore(act.WindFor);
        if (Passes(act, -flies)) _spews++;
        uint seed = (uint)(act.Id * 6151 + 11);
        Span<Vector3> mouths = stackalloc Vector3[3];
        int heads = _units!.Mouths(act.Id, mouths);
        if (heads == 0) (heads, mouths[0]) = (1, Over(act.Id, 3f));
        var (mouth0, mouth1, mouth2) = (mouths[0], mouths[1], mouths[2]);
        Vector3 MouthAt(int h) => h switch { 0 => mouth0, 1 => mouth1, _ => mouth2 };
        int level = (int)MathF.Round(act.At.Y / bs);
        if (t < -flies)
        {
            float f = Seg01(w, 0.2f, 0.95f);
            if (f <= 0f) return;
            for (int h = 0; h < heads; h++)
            {
                float beat = 0.88f + 0.12f * Mathf.Sin(_time * 23f + h * 2f);
                Glow(MouthAt(h), (0.25f + 0.6f * f) * bs * beat, With(Acid, 0.3f + 0.45f * f), 0.35f * f, 1.7f, 0.8f);
                for (int k = 0; k < N(3); k++)
                {
                    // Running over between the teeth.
                    float r = Rand(seed, h * 7 + k), fall = Mathf.PosMod(_time * (1.3f + 0.5f * r) + r * 3f, 1f) * 0.62f;
                    var p = MouthAt(h) + new Vector3(r - 0.5f, 0f, Rand(seed, 30 + h * 7 + k) - 0.5f) * (0.4f * bs) - Vector3.Up * (0.5f * Gravity * fall * fall);
                    if (p.Y > act.At.Y) Stick(p, Vector3.Up, (0.1f + 0.35f * fall) * bs, 0.08f * bs, With(AcidGreen, f));
                }
                Lamp(MouthAt(h), Acid, 1.1f * f * beat, 5f * bs);
            }
            return;
        }
        const float Life = 1.55f;
        if (t > Life) return;
        const int Blobs = 13;
        var to = act.At;
        float wide = act.Radius;
        for (int h = 0; h < heads && t < Spouts; h++)
        {
            // Where the b-th blob of it is: each leaves the mouth a little after the last, for a place of its own in the ring.
            Vector3 To(int b)
            {
                float across = heads > 1 ? (h - (heads - 1) / 2f) * 0.6f : 0f, along = (b + 0.5f) / Blobs;
                float turn = seed % 7 + h * 2.1f + along * 7f;
                var spot = to + new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn)) * (wide * (0.2f + 0.6f * along)) + Flat(to - MouthAt(h)).Cross(Vector3.Up) * (across * wide);
                return spot with { Y = GroundAt(spot.X, spot.Z, level) };
            }
            Vector3 last = default;
            bool drawn = false;
            for (int b = 0; b < Blobs; b++)
            {
                float r = Rand(seed, 50 + h * 20 + b), u = (t + flies - Spouts * b / Blobs) / flies;
                if (u < 0f || u > 1f) { drawn = false; continue; }
                var from = MouthAt(h);
                var spot = To(b);
                float far = from.DistanceTo(spot);
                var p = from.Lerp(spot, u) + Vector3.Up * ((0.1f * far + 0.3f * bs) * 4f * u * (1f - u));
                // Gouts of it drawn out along their way, strung together by ropes that thin as they part, drops shaken off them.
                float size = (0.16f + 0.2f * r) * bs * (0.7f + 0.7f * u);
                var ahead = from.Lerp(spot, Math.Min(1f, u + 0.03f)) + Vector3.Up * ((0.1f * far + 0.3f * bs) * 4f * (u + 0.03f) * (0.97f - u));
                var d = (ahead - p).LengthSquared() > 1e-6f ? (ahead - p).Normalized() : Vector3.Down;
                Stick(p, d, size * 2.3f, size, r > 0.45f ? Bile : BileDark);
                Stick(p + d * (0.5f * size), d, size * 1.5f, size * 0.6f, Acid);
                Glow(p, size * 1.7f, With(Acid, 0.3f), 0.1f, 1.8f, 0.3f);
                if (drawn && last.DistanceTo(p) > 0.01f) Stick((p + last) * 0.5f, (last - p).Normalized(), last.DistanceTo(p), (0.13f - 0.06f * u) * bs, Bile);
                (last, drawn) = (p, true);
                for (int k = 0; k < 2; k++)
                {
                    float r1 = Rand(seed, 400 + h * 40 + b * 2 + k), fell = u * flies;
                    Cube(p + new Vector3(r1 - 0.5f, 0f, r - 0.5f) * (1.6f * u * bs) - Vector3.Up * ((0.15f + 0.5f * r1) * Gravity * fell * fell), (0.06f + 0.05f * r1) * bs, k == 0 ? Bile : Acid);
                }
            }
            if (t < Spouts - flies + 0.1f) Glow(MouthAt(h), 0.6f * bs, With(Acid, 0.8f), 0.6f, 1.5f, 0.6f);
        }
        if (t < 0f) return;
        // Lying there, spreading, seething and smoking.
        float up = Ease(Seg01(t, 0f, 0.4f)), left = 1f - Seg01(t, 1f, Life);
        _fade = left;
        var middle = to + Vector3.Up * Lift;
        Splat(middle, act.Radius * (0.45f + 0.6f * up), With(BileDark, 0.92f * left), Rand(seed, 3));
        Splat(middle + Vector3.Up * 0.01f, act.Radius * (0.35f + 0.5f * up), With(Bile, 0.95f * left), Rand(seed, 4));
        Pool(middle + Vector3.Up * 0.02f, act.Radius * (0.3f + 0.5f * up), With(Acid, 0.3f * left * (0.8f + 0.2f * Mathf.Sin(_time * 9f))), 0.1f, 1.4f, 0.3f);
        var fx = new Fx { From = to, To = to, Level = level, Ground = to.Y, Seed = seed };
        for (int k = 0; k < 4; k++)
        {
            // Splashing up as each gout of it comes down.
            float at = Spouts * k / 4f, turn = k * 2.4f + seed % 5;
            if (t < at) continue;
            var spot = to + new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn)) * (0.45f * act.Radius);
            Droplets(spot + Vector3.Up * (0.1f * bs), Flat(spot - to), t - at, seed + 90 + (uint)k * 13, N(11), 2.6f, 0.11f * bs, fx, Bile, BileDark);
            if (t - at < 0.14f) Glow(spot + Vector3.Up * (0.3f * bs), 0.9f * bs, With(Acid, 0.7f * (1f - (t - at) / 0.14f)), 0.4f, 1.6f, 0.8f);
        }
        for (int k = 0; k < N(12); k++)
        {
            float r = Rand(seed, 140 + k), r1 = Rand(seed, 160 + k), cycle = Mathf.PosMod(_time * (1.1f + 0.8f * r) + r1, 1f), turn = k * 2.4f + r;
            var p = to + new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn)) * (act.Radius * 0.85f * up * MathF.Sqrt((k + 0.5f) / 12f));
            p.Y = GroundAt(p.X, p.Z, level);
            // A bubble swells and bursts, and what it lets go of drifts off.
            if (cycle < 0.6f) Glow(p + Vector3.Up * (0.1f * bs * cycle), (0.1f + 0.4f * cycle) * bs, With(Acid.Lerp(Colors.White, 0.25f), 0.7f * left), 0.5f, 1.1f, 0.7f);
            else if (k % 2 == 0) Puff(p + Vector3.Up * ((0.2f + 2.6f * (cycle - 0.6f)) * bs), (0.3f + 0.9f * (cycle - 0.6f)) * bs, With(AcidGreen.Lerp(Colors.White, 0.35f), 0.4f * left * (1f - cycle) * 2.5f), r);
        }
        Lamp(to + Vector3.Up * bs, Acid, 2.2f * left * up, act.Radius * 3f);
        _fade = 1f;
    }

    /// <summary>
    /// A wave of mud: clods thrown up as the snout ploughs the ground, then a bank of it running from there to the ring,
    /// growing as it goes, and breaking over it.
    /// </summary>
    private void DrawMudWave(in UnitRenderer.Act act)
    {
        float bs = ChunkMesher.BlockSize, t = act.Since, w = 1f + t / Math.Max(0.05f, act.WindFor), runs = DetailedUnits.ThrownBefore(act.WindFor);
        if (Passes(act, -runs)) _mudWaves++;
        uint seed = (uint)(act.Id * 5273 + 17);
        int level = (int)MathF.Round(act.At.Y / bs);
        Span<Vector3> mouths = stackalloc Vector3[3];
        if (t < -runs)
        {
            var snout = _units!.Mouths(act.Id, mouths) > 0 ? mouths[0] : Over(act.Id, 0.3f);
            _boulderAt[act.Id] = snout;
            float f = Seg01(w, 0.35f, 0.55f);
            if (f <= 0f) return;
            var digs = snout with { Y = GroundAt(snout.X, snout.Z, level) };
            for (int k = 0; k < N(9); k++)
            {
                // Clods heaved out to either side of it, over and over.
                float r = Rand(seed, k), r1 = Rand(seed, 20 + k), life = Mathf.PosMod(_time * 1.9f + k / 9f, 1f) * 0.6f, turn = Rand(seed, 40 + k) * Mathf.Tau;
                var v = new Vector3(Mathf.Cos(turn) * (0.7f + r), 1.7f + 1.3f * r1, Mathf.Sin(turn) * (0.7f + r));
                var p = digs + v * life - Vector3.Up * (0.5f * Gravity * life * life);
                if (p.Y > digs.Y) Tumble(p, (0.1f + 0.16f * r) * bs * f, r1 > 0.5f ? MudWet : MudDark, life * 13f, seed + (uint)k);
            }
            Splat(digs + Vector3.Up * Lift, 1.5f * bs * f, With(MudDark, 0.85f * f), Rand(seed, 5));
            for (int k = 0; k < N(4); k++) Puff(digs + new Vector3(Rand(seed, 60 + k) - 0.5f, 0.25f, Rand(seed, 70 + k) - 0.5f) * (1.6f * bs), 0.5f * bs, With(MudPale, 0.4f * f), k * 0.3f);
            return;
        }
        const float Life = 1.5f;
        if (t > Life) { _boulderAt.Remove(act.Id); return; }
        if (!_boulderAt.TryGetValue(act.Id, out var from)) from = Over(act.Id, 0.3f);
        var way = Flat(act.At - from);
        var side = way.Cross(Vector3.Up);
        float far = new Vector2(act.At.X - from.X, act.At.Z - from.Z).Length();
        // Where the crest of it is, and the last of it: over the ring and sinking once the move has landed.
        float gone = Seg01(t, -runs, 0f), u = gone * gone * 0.35f + gone * 0.65f, sinks = Seg01(t, 0.02f, 0.4f), left = 1f - Seg01(t, 0.95f, Life);
        Vector3 Ground(float along, float across)
        {
            var p = from + way * along + side * across;
            return p with { Y = GroundAt(p.X, p.Z, level) };
        }
        float crest = far * u + Math.Min(0.6f * act.Radius, 1.6f * bs) * Ease(Seg01(t, 0f, 0.3f)), wide = Mathf.Lerp(0.45f, 0.95f, u) * act.Radius, high = Mathf.Lerp(0.9f, 2.3f, u) * bs * (1f - Ease(sinks));
        // The ground it has gone over, wet and torn.
        int marks = N(9);
        for (int k = 0; k < marks; k++)
        {
            float v = (k + 0.5f) / marks * u;
            Splat(Ground(far * v, 0f) + Vector3.Up * (Lift + 0.002f * k), Mathf.Lerp(0.5f, 0.9f, v) * act.Radius, With(k % 2 == 0 ? MudDark : MudWet, 0.8f * left), Rand(seed, 6 + k));
        }
        if (high > 0.05f * bs)
        {
            const int Across = 9;
            for (int row = 0; row < 3; row++)
                for (int k = 0; k < Across; k++)
                {
                    // Rough slabs of it heaved up one behind another, highest in the middle, curling over at the front.
                    float r = Rand(seed, 100 + row * Across + k), r1 = Rand(seed, 140 + row * Across + k), x = (k + 0.5f) / Across * 2f - 1f;
                    float h = high * (1f - 0.55f * x * x) * (row switch { 0 => 0.8f, 1 => 1f, _ => 0.6f }) * (0.75f + 0.45f * r) * (0.9f + 0.1f * Mathf.Sin(_time * 19f + k * 1.7f + row));
                    var foot = Ground(crest - row * 0.55f * bs - 0.5f * x * x * act.Radius, x * wide);
                    float slab = 2.3f * wide / Across;
                    var stands = (Vector3.Up + way * (row == 0 ? 0.55f : 0.25f) + side * (0.3f * (r1 - 0.5f))).Normalized();
                    var out_ = stands.Cross(side).Normalized();
                    _shots.Add(side * slab, stands * h, out_ * (0.7f * bs), foot + stands * (0.42f * h), (row == 0 ? MudWet : row == 1 ? MudPale : MudDark).Lerp(MudDark, 0.4f * r1));
                }
            for (int k = 0; k < N(10); k++)
            {
                // Clods and spray thrown on ahead of it off the top.
                float r = Rand(seed, 200 + k), r1 = Rand(seed, 220 + k), life = Mathf.PosMod(_time * 2.7f + r, 1f), x = 2f * r1 - 1f;
                var p = Ground(crest, x * wide) + Vector3.Up * (high * (1f - 0.55f * x * x) + (1.2f * life - 2.2f * life * life) * bs) + way * (life * 1.6f * bs);
                Tumble(p, (0.12f + 0.16f * r) * bs, r > 0.5f ? MudWet : MudPale, life * 11f, seed + 30 + (uint)k);
                if (k % 2 == 0) Puff(p, (0.45f + 0.4f * life) * bs, With(MudPale, 0.45f * (1f - life)), r);
            }
        }
        if (t < 0f) return;
        // Broken over it: thrown up all round, and lying there.
        _fade = left;
        Splat(act.At + Vector3.Up * (Lift + 0.03f), act.Radius * (0.7f + 0.4f * Ease(Seg01(t, 0f, 0.3f))), With(MudWet, 0.95f * left), Rand(seed, 7));
        var fx = new Fx { From = from, To = act.At, Level = level, Ground = act.At.Y, Seed = seed };
        Chips(act.At + Vector3.Up * (0.8f * bs), way, t, seed + 50, N(16), 3.4f, 0.24f * bs, fx, MudWet, MudDark, true);
        Droplets(act.At + Vector3.Up * bs, way, t, seed + 70, N(18), 4f, 0.11f * bs, fx, MudWet, MudDark);
        if (t < 0.6f)
            for (int k = 0; k < N(9); k++)
            {
                float turn = k * Mathf.Tau / 9f, v = t / 0.6f;
                Puff(act.At + new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn)) * (act.Radius * (0.4f + 0.6f * Ease(v))) + Vector3.Up * ((0.5f + 1.3f * v) * bs), (0.7f + 0.7f * v) * bs, With(MudPale, 0.6f * (1f - v)), k * 0.3f);
            }
        _fade = 1f;
    }

    /// <summary>A flight of arrows loosed from the tower on a beast's back, coming down all over the ring and standing in the ground there.</summary>
    private void DrawVolley(in UnitRenderer.Act act)
    {
        float bs = ChunkMesher.BlockSize, t = act.Since, flies = DetailedUnits.ThrownBefore(act.WindFor);
        const float Life = 1.55f, Ragged = 0.2f;
        if (Passes(act, -flies)) _volleys++;
        if (t < -flies || t > Life) return;
        uint seed = (uint)(act.Id * 4513 + 5);
        if (t < Ragged - flies + 0.05f || !_boulderAt.ContainsKey(act.Id)) _boulderAt[act.Id] = _units!.PerchOf(act.Id, out var perch) ? perch : Over(act.Id, 5f);
        var from = _boulderAt[act.Id];
        int level = (int)MathF.Round(act.At.Y / bs);
        var way = Flat(act.At - from);
        var side = way.Cross(Vector3.Up);
        float fade = 1f - Seg01(t, 1.2f, Life);
        int n = N(16);
        for (int k = 0; k < n; k++)
        {
            float r = Rand(seed, k), r1 = Rand(seed, 30 + k), r2 = Rand(seed, 60 + k), late = Ragged * r2;
            float turn = (k * 0.382f + 0.1f * r) * Mathf.Tau, out_ = act.Radius * 0.92f * MathF.Sqrt((k + 0.4f) / n);
            var to = act.At + new Vector3(Mathf.Cos(turn) * out_, 0f, Mathf.Sin(turn) * out_);
            to.Y = GroundAt(to.X, to.Z, level);
            var start = from + side * ((r - 0.5f) * 1.6f * bs) + way * ((r1 - 0.5f) * 1.2f * bs);
            float arc = (0.14f + 0.08f * r1) * start.DistanceTo(to) + 0.4f * bs;
            Vector3 On(float v) => start.Lerp(to, v) + Vector3.Up * (arc * 4f * v * (1f - v));
            float u = (t + flies - late) / flies;
            if (u < 0f) continue;
            if (u < 1f)
            {
                var p = On(u);
                var d = (On(Math.Min(1f, u + 0.02f)) - On(Math.Max(0f, u - 0.02f))).Normalized();
                Shafted(p, d, 1.5f, 0.06f, Shaft, Steel, Arrow);
                Streak(On(Math.Max(0f, u - 0.16f)), p, 0.13f * bs, With(Colors.White, 0.28f), 0.2f, 0.5f);
                continue;
            }
            // In the ground, quivering a moment, with a spurt of earth.
            float since = (u - 1f) * flies;
            var into = (to - On(0.97f)).Normalized();
            into = (into + side * (0.12f * MathF.Exp(-9f * since) * MathF.Sin(since * 70f))).Normalized();
            if (fade > 0.02f) Shafted(to - into * (0.42f * bs * fade), into, 1.3f * fade, 0.06f, Shaft, Steel, Arrow);
            if (since < 0.35f) Puff(to + Vector3.Up * ((0.1f + 1.2f * since) * bs), (0.25f + 1.1f * since) * bs, With(DustTan, 0.65f * (1f - since / 0.35f)), r);
        }
        if (t > Life - 0.05f) _boulderAt.Remove(act.Id);
    }
}
