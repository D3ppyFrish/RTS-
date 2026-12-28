using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;

namespace Rts.Game;

/// <summary>
/// What flies out of a boss's telegraphed move, from its own hands or mouth to the ring where the rules land it (see
/// <c>UnitRenderer.Moves.cs</c> and the poses of <c>Detail/DetailedUnits.Moves.cs</c>): the boulder a stone giant or a rune
/// golem tears out of the ground, heaves over its head and throws, breaking up where it lands; the fire of the iron
/// colossus's furnace and of the dragon's breath, gathering first and then pouring out; and the fire the dragon spits at
/// the sky, coming down on the ring. Each arrives on the tick the move lands. (What comes out of the beasts and the brood
/// mother is in <c>CombatRenderer.Spouts.cs</c>, what comes up out of the ground in <c>CombatRenderer.Upheavals.cs</c>.)
/// </summary>
public partial class CombatRenderer
{
    /// <summary>Where the boulder in the hands of each boss last was (or a beast's snout, or the tower on its back), for what is let go of to come from (metres).</summary>
    private readonly Dictionary<int, Vector3> _boulderAt = new();
    private long _bouldersThrown, _streams, _rains;
    /// <summary>What fire is at its edges and as it goes out.</summary>
    private static readonly Color FireRed = new(0.86f, 0.17f, 0.04f);
    /// <summary>The seconds each boss's move had gone past its landing (or still had to go) as last seen, to tell when one lets go.</summary>
    private readonly Dictionary<(int, MoveLook), float> _throwing = new();

    /// <summary>For scripted tests: boulders thrown, fires poured out and rains of fire called down by bosses, as drawn.</summary>
    public string DescribeThrows() => $"boss_boulders={_bouldersThrown} boss_fires={_streams} boss_firerains={_rains} {DescribeSpouts()} {DescribeUpheavals()}";

    private void DrawThrows()
    {
        if (_units == null || !DetailedUnits.Moves) return;
        foreach (var act in _units.Acts)
        {
            bool calls = CallsUp(act.Look, out float before, out _);
            if (!calls && act.Look is not (MoveLook.Hurl or MoveLook.Blast or MoveLook.Breath or MoveLook.FireRain or MoveLook.Spit or MoveLook.Spray or MoveLook.Churn or MoveLook.Volley)) continue;
            float bs = ChunkMesher.BlockSize;
            int k = _sim.Units.IndexOf(act.Id);
            if (!_fog.Sees((int)MathF.Floor(act.At.X / bs), (int)MathF.Floor(act.At.Z / bs)) && (k < 0 || !_fog.Shows(k))) continue;
            _detail = _eye.DistanceSquaredTo(act.At) > 45f * 45f ? 0.5f : 1f;
            _fade = 1f;
            if (calls) DrawCalling(in act, before);
            else switch (act.Look)
            {
                case MoveLook.Hurl: DrawHurl(in act); break;
                case MoveLook.FireRain: DrawFireRain(in act); break;
                case MoveLook.Spit or MoveLook.Spray: DrawSpew(in act); break;
                case MoveLook.Churn: DrawMudWave(in act); break;
                case MoveLook.Volley: DrawVolley(in act); break;
                default: DrawPouring(in act); break;
            }
        }
        DrawUpheavals();
    }

    /// <summary>True once for each throw: as <paramref name="act"/> passes the moment <paramref name="at"/> seconds from its landing.</summary>
    private bool Passes(in UnitRenderer.Act act, float at)
    {
        bool was = _throwing.TryGetValue((act.Id, act.Look), out float last) && last < at && act.Since - last < 1f;
        _throwing[(act.Id, act.Look)] = act.Since;
        return was && act.Since >= at;
    }

    /// <summary>A boss's place and height above it where nothing better is known: it is too far off to be drawn in detail.</summary>
    private Vector3 Over(int id, float up)
    {
        int k = _sim.Units.IndexOf(id);
        float bs = ChunkMesher.BlockSize;
        if (k < 0) return _boulderAt.GetValueOrDefault(id);
        var u = _sim.Units;
        return new Vector3(Mathf.Lerp(u.PrevX[k].ToFloat(), u.X[k].ToFloat(), _alpha), u.Y[k] + up, Mathf.Lerp(u.PrevZ[k].ToFloat(), u.Z[k].ToFloat(), _alpha)) * bs;
    }

    /// <summary>A boulder torn out of the ground, thrown and breaking up.</summary>
    private void DrawHurl(in UnitRenderer.Act act)
    {
        float bs = ChunkMesher.BlockSize, size = Math.Clamp(0.62f * act.Radius, 0.9f * bs, 2f * bs);
        float t = act.Since, w = 1f + t / Math.Max(0.05f, act.WindFor), let = DetailedUnits.ThrownBefore(act.WindFor);
        uint seed = (uint)(act.Id * 7919 + 13);
        if (Passes(act, -let)) _bouldersThrown++;
        if (t < -let)
        {
            // In its hands: out of the ground with them, shedding earth as it is heaved up.
            const float Grip = DetailedUnits.TornUp - 0.12f;
            var at = _units!.Fists(act.Id, out var a, out var b) ? (a + b) / 2f + Vector3.Up * (0.42f * size) : Over(act.Id, 6f * Seg01(w, Grip, 0.6f));
            _boulderAt[act.Id] = at;
            if (w < Grip) return;
            Boulder(at, size * Ease(Seg01(w, Grip, DetailedUnits.TornUp)), new Basis(Vector3.Right, 0.4f * w), seed);
            float since = (w - Grip) * act.WindFor;
            var foot = at with { Y = GroundAt(at.X, at.Z, (int)MathF.Round(act.At.Y / bs)) };
            for (int k = 0; k < N(7); k++)
            {
                // Earth running off it as it comes up.
                float r0 = Rand(seed, 20 + k), r1 = Rand(seed, 30 + k), gone = since - 0.12f - 0.5f * r0;
                if (gone < 0f || gone > 0.45f) continue;
                var p = at + new Vector3(r1 - 0.5f, -0.45f - 5f * gone * gone, Rand(seed, 40 + k) - 0.5f) * size;
                if (p.Y > foot.Y) Tumble(p, (0.07f + 0.08f * r0) * bs, k % 2 == 0 ? Rock : Earth.Darkened(0.35f), gone * 11f, seed + (uint)k);
            }
            float up = since / 0.7f;
            if (up < 1f)
                for (int k = 0; k < N(6); k++)
                {
                    float turn = k * Mathf.Tau / 6f + seed % 5;
                    Puff(foot + new Vector3(Mathf.Cos(turn), 0.25f + 0.5f * up, Mathf.Sin(turn)) * (size * (0.5f + 0.8f * up)), (0.35f + 0.5f * up) * size, With(DustTan, 0.6f * (1f - up)), k * 0.3f);
                }
            return;
        }
        if (!_boulderAt.TryGetValue(act.Id, out var from)) from = Over(act.Id, 5f);
        var to = act.At + Vector3.Up * (0.3f * size);
        if (t < 0f)
        {
            // Turning over as it goes, dust off it behind.
            float u = 1f + t / let;
            Vector3 On(float v) => from.Lerp(to, v) + Vector3.Up * ((0.16f * from.DistanceTo(to) + 0.4f * bs) * 4f * v * (1f - v));
            var p = On(u);
            StreakOn(_puffs, On(Math.Max(0f, u - 0.28f)), p, 0.9f * size, With(DustTan, 0.4f), 0f);
            for (int k = 1; k < 4; k++)
                if (u > 0.09f * k) Puff(On(u - 0.09f * k), (0.45f - 0.07f * k) * size, With(DustTan, 0.4f - 0.09f * k), k * 0.4f);
            var way = Flat(to - from);
            Boulder(p, size, new Basis(way.Cross(Vector3.Up).Normalized(), -5.5f * u) * new Basis(Vector3.Right, 0.3f), seed);
            return;
        }
        if (t > 1.5f) { _boulderAt.Remove(act.Id); return; }
        // Down, in pieces.
        _fade = Math.Clamp((1.5f - t) / 0.4f, 0f, 1f);
        var fx = new Fx
        {
            Look = new Look(Missile.Boulder, Rock, 1.25f), From = from, To = to, Level = (int)MathF.Round(act.At.Y / bs), Ground = GroundAt(to.X, to.Z, (int)MathF.Round(act.At.Y / bs)),
            Radius = act.Radius * 0.8f, Seed = seed,
        };
        Crash(fx, t * Rts.Sim.Simulation.TicksPerSecond, true);
        Chips(to, Flat(to - from), t, seed + 40, N(6), 3.2f, 0.34f * size, fx, Rock, RockDark);
        if (t < 0.15f) Lamp(to + Vector3.Up * bs, DustTan, 1.6f * (1f - t / 0.15f), act.Radius * 2f);
        _fade = 1f;
    }

    /// <summary>A boulder <paramref name="size"/> metres across: rough blocks grown into one another, turned as one.</summary>
    private void Boulder(Vector3 p, float size, in Basis turn, uint seed)
    {
        if (size <= 0.02f) return;
        for (uint k = 0; k < 6; k++)
        {
            float r0 = Rand(seed, 61 + (int)k), r1 = Rand(seed, 71 + (int)k), r2 = Rand(seed, 81 + (int)k);
            var off = k == 0 ? Vector3.Zero : new Vector3(r0 - 0.5f, r1 - 0.5f, r2 - 0.5f) * (0.75f * size);
            var axis = new Vector3(r1 - 0.5f, r2 - 0.5f, r0 - 0.4f).Normalized();
            var b = turn * new Basis(axis, 0.5f + 2f * r0);
            float s = size * (k == 0 ? 0.72f : 0.36f + 0.24f * r2);
            var c = (k % 3 == 1 ? RockDark : Rock).Lerp(Earth, 0.25f * r1);
            _shots.Add(b.X * s, b.Y * (s * 0.86f), b.Z * (s * 0.94f), p + turn * off, c);
        }
    }

    /// <summary>
    /// Fire poured out over a ring: gathering in the furnace of the iron colossus's breast or between the dragon's jaws
    /// as it winds up, then a roaring stream of it from there to the ring, which burns for a moment after.
    /// </summary>
    private void DrawPouring(in UnitRenderer.Act act)
    {
        float bs = ChunkMesher.BlockSize, t = act.Since, w = 1f + t / Math.Max(0.05f, act.WindFor);
        bool breath = act.Look == MoveLook.Breath;
        const float Lead = 0.28f, Pours = 0.4f, Burns = 1.1f;
        if (Passes(act, -Lead)) _streams++;
        if (t > Burns) return;
        Vector3 from;
        if (!(breath ? _units!.MouthOf(act.Id, out from) : _units!.BreastOf(act.Id, out from))) from = Over(act.Id, breath ? 4f : 4.5f);
        uint seed = (uint)(act.Id * 5881 + 7);
        if (t < -Lead)
        {
            // Drawn in: sparks run to it and it glows brighter and brighter.
            float f = Seg01(w, 0.15f, 0.9f);
            if (f <= 0f) return;
            float beat = 0.85f + 0.15f * Mathf.Sin(_time * 41f);
            Glow(from, (0.35f + 0.75f * f) * bs * beat, With(Ember, 0.35f + 0.5f * f), 0.9f, 1.6f, 0.6f);
            Glow(from, (0.15f + 0.35f * f) * bs * beat, With(Hot, 0.4f + 0.6f * f), 1f, 1.3f);
            for (int k = 0; k < N(9); k++)
            {
                float r = Rand(seed, k), v = Mathf.PosMod(_time * (1.6f + r) + r * 7f, 1f);
                float turn = Rand(seed, 20 + k) * Mathf.Tau, high = Rand(seed, 40 + k) * 2f - 1f;
                var p = from + new Vector3(Mathf.Cos(turn), high, Mathf.Sin(turn)) * ((1f - v) * 1.7f * bs);
                Glow(p, 0.09f * bs, With(Ember.Lerp(Hot, v), f * v), 0.9f, 1.4f);
            }
            Lamp(from, Ember, 2.2f * f * beat, 7f * bs);
            return;
        }
        // Out: the head of it reaches the ring as the move lands, and it dies away from the mouth outwards.
        float head = Ease(Seg01(t, -Lead, 0f)), tail = Seg01(t, Pours, Pours + 0.22f);
        var sweep = Flat(act.At - from).Cross(Vector3.Up) * (act.Radius * 0.6f * (breath ? MathF.Sin((t + Lead) * 8f) : 0.25f * MathF.Sin(t * 21f)));
        var to = act.At + Vector3.Up * (0.35f * bs) + sweep;
        if (_units!.BreastOf(act.Id, out var breast))
        {
            // On a foe right under it, it pours down in front of its own feet and not back between them.
            var way = Flat(act.At - breast);
            to += way * Math.Max(0f, 2f * bs - (to - from).Dot(way));
        }
        float reach = from.DistanceTo(to);
        int n = N(Math.Clamp((int)(reach / bs * 3.2f), 10, 40));
        for (int k = 0; k < n && tail < 1f; k++)
        {
            float r = Rand(seed, 60 + k), r1 = Rand(seed, 110 + k), r2 = Rand(seed, 160 + k);
            // Each lick of it runs down the stream over and over.
            float s = Mathf.PosMod((k + r) / n + _time * 2.6f, 1f);
            if (s > head || s < tail) continue;
            float wide = Mathf.Lerp(0.12f * bs, 0.62f * act.Radius, s * s * 0.6f + s * 0.4f);
            var p = from.Lerp(to, s) + new Vector3(r - 0.5f, (r1 - 0.5f) * 0.7f + 0.15f * s, r2 - 0.5f) * (2f * wide) - Vector3.Up * (0.12f * reach * s * (1f - s));
            FireLump(p, (0.24f * bs + wide * 0.85f) * (0.7f + 0.6f * r1), Math.Min(1f, 0.15f + 0.8f * s + 0.3f * r), 1f - tail);
            if (k % 3 == 0) Puff(p + Vector3.Up * (0.5f * wide + 0.2f * bs), wide * 0.9f + 0.2f * bs, With(Soot, 0.34f * s), r);
        }
        if (tail < 1f)
        {
            float wild = 0.5f * act.Radius;
            for (int k = 0; k < 7; k++)
            {
                // Licks of flame running along it, thin behind and thick ahead.
                float r = Rand(seed, 300 + k), s = Mathf.PosMod(k / 7f + _time * 2.1f, 1f), s1 = Math.Min(head, s + 0.3f);
                if (s1 - Math.Max(tail, s) < 0.05f) continue;
                Vector3 Off(float v) => new Vector3(MathF.Sin(v * 9f + r * 19f + _time * 13f), 0.7f * MathF.Cos(v * 8f + r * 31f), MathF.Cos(v * 9f + r * 23f + _time * 11f)) * (wild * v);
                Streak(from.Lerp(to, Math.Max(tail, s)) + Off(s), from.Lerp(to, s1) + Off(s1), (0.5f + 0.9f * s1) * bs, With(Hot.Lerp(Ember, s1), 0.75f * (1f - tail)), 0.7f * (1f - s1), 0.5f);
            }
            Glow(from, 0.8f * bs, With(Hot, 0.9f * (1f - tail)), 1f, 1.3f);
            Lamp(from.Lerp(to, 0.35f), Ember, 4f * (1f - tail), 9f * bs);
        }
        if (t >= -0.03f) Burning(act.At, act.Radius, t + 0.03f, Burns, seed);
    }

    /// <summary>The ground of a ring on fire <paramref name="t"/> seconds after it caught, out after <paramref name="life"/>.</summary>
    private void Burning(Vector3 at, float radius, float t, float life, uint seed)
    {
        float bs = ChunkMesher.BlockSize, left = 1f - Seg01(t, life * 0.45f, life), up = Ease(Seg01(t, 0f, 0.12f));
        if (left <= 0f) return;
        Pool(at + Vector3.Up * Lift, radius * (0.7f + 0.4f * up), With(Soot, 0.5f * left * up), 0f, 0.9f, 1f);
        Pool(at + Vector3.Up * (Lift + 0.01f), radius * (0.6f + 0.4f * up), With(FireRed, 0.7f * left), 0.2f, 1.3f, 0.7f);
        int n = N(22);
        for (int k = 0; k < n; k++)
        {
            float r = Rand(seed, 200 + k), r1 = Rand(seed, 230 + k), turn = (k * 0.382f + 0.1f * r) * Mathf.Tau;
            float out_ = radius * 0.95f * MathF.Sqrt((k + 0.5f) / n) * (0.35f + 0.65f * up);
            // Each tongue licks up, wavers and sinks over and over, the ones at the edge dying first.
            float lick = 0.55f + 0.45f * Mathf.Sin(_time * (9f + 7f * r) + r1 * Mathf.Tau), full = Seg01(left * 1.6f - 0.6f * out_ / radius, 0f, 0.6f);
            var foot = at + new Vector3(Mathf.Cos(turn) * out_, 0f, Mathf.Sin(turn) * out_);
            foot.Y = GroundAt(foot.X, foot.Z, (int)MathF.Round(at.Y / bs));
            Tongue(foot, (1.2f + 1.9f * r) * bs * lick * full * up, (0.7f + 0.5f * r1) * bs * (0.6f + 0.4f * full), new Vector3(Mathf.Sin(_time * 5f + r * 9f), 0f, Mathf.Cos(_time * 4.3f + r1 * 9f)) * (0.16f * bs), full);
            if (k % 4 == 0)
            {
                float rise = Mathf.PosMod(_time * 0.9f + r, 1f);
                Puff(foot + Vector3.Up * ((0.8f + 2f * rise) * bs), (0.35f + 0.6f * rise) * bs, With(Soot, 0.42f * left * up * rise * (1f - rise) * 3f), r);
            }
        }
        Lamp(at + Vector3.Up * bs, Ember, 3.5f * left * up, radius * 3.5f);
    }

    /// <summary>The dragon's fire spat up at the sky in gouts, and coming down all over the ring, the first of it as the move lands.</summary>
    private void DrawFireRain(in UnitRenderer.Act act)
    {
        float bs = ChunkMesher.BlockSize, t = act.Since, w = 1f + t / Math.Max(0.05f, act.WindFor);
        const float Fall = 0.55f, Last = 0.35f, Life = 1.4f;
        const int Gouts = 9;
        if (Passes(act, 0f)) _rains++;
        if (t > Life) return;
        uint seed = (uint)(act.Id * 4801 + 3);
        if (_units!.MouthOf(act.Id, out var mouth) || t < 0f && (mouth = Over(act.Id, 5f)) != Vector3.Zero)
        {
            float gather = Seg01(w, 0.2f, 0.45f) * (1f - Seg01(t, -0.35f, -0.1f));
            if (gather > 0f)
            {
                Glow(mouth, 0.9f * bs * gather, With(Ember, 0.7f * gather), 0.9f, 1.5f, 0.5f);
                Lamp(mouth, Ember, 2.5f * gather, 8f * bs);
            }
            for (int k = 0; k < Gouts; k++)
            {
                // Up out of its jaws, one after another, and out of sight.
                float left = act.WindFor * (0.45f + 0.35f * k / Gouts), gone = t + act.WindFor - left;
                if (gone < 0f || gone > 0.5f) continue;
                var p = mouth + new Vector3((Rand(seed, k) - 0.5f) * 3f * gone, 15f * gone, (Rand(seed, 20 + k) - 0.5f) * 3f * gone);
                Fireball(p, Vector3.Up, 0.34f * bs, 1f - Seg01(gone, 0.3f, 0.5f));
            }
        }
        float last = 0f;
        for (int k = 0; k < Gouts; k++)
        {
            float r = Rand(seed, 40 + k), lands = Last * k / (Gouts - 1f) - 0.02f, turn = (k * 0.382f + r * 0.2f) * Mathf.Tau;
            float out_ = act.Radius * 0.85f * MathF.Sqrt((k + 0.3f) / Gouts);
            var to = act.At + new Vector3(Mathf.Cos(turn) * out_, 0f, Mathf.Sin(turn) * out_);
            float since = t - lands;
            if (since < -Fall) continue;
            if (since < 0f)
            {
                float u = 1f + since / Fall;
                var down = new Vector3(0.18f, -1f, 0.1f).Normalized();
                Fireball(to - down * (13f * bs * (1f - u * (0.55f + 0.45f * u))), down, 0.42f * bs, Math.Min(1f, u * 3f));
                continue;
            }
            last = Math.Max(last, 1f - since / 0.3f);
            if (since > 0.6f) continue;
            float f = since / 0.6f;
            var g = to + Vector3.Up * Lift;
            if (since < 0.12f) Glow(to + Vector3.Up * (0.3f * bs), 0.9f * bs, With(Hot, 1f - since / 0.12f), 1f, 1.3f);
            if (since < 0.35f)
                for (int j = 0; j < N(4); j++)
                {
                    float v = since / 0.35f, way = (j + Rand(seed, 60 + k)) * Mathf.Tau / 4f;
                    FireLump(to + new Vector3(Mathf.Cos(way) * 0.8f * Ease(v), 0.25f + 0.7f * v, Mathf.Sin(way) * 0.8f * Ease(v)) * bs, (0.6f - 0.25f * v) * bs, 0.25f + 0.75f * v, 1f - v * v);
                }
            for (int j = 0; j < N(3); j++)
                Puff(to + new Vector3(Rand(seed, 90 + k * 3 + j) - 0.5f, 0.3f + 1.6f * f, Rand(seed, 140 + k * 3 + j) - 0.5f) * bs, (0.3f + 0.6f * f) * bs, With(Soot, 0.5f * (1f - f)), j * 0.4f);
        }
        if (last > 0f) Lamp(act.At + Vector3.Up * (1.5f * bs), Ember, 5f * last, act.Radius * 4f);
        if (t >= 0f) Burning(act.At, act.Radius, t, Life, seed);
    }

    /// <summary>
    /// A lump of rolling fire at p, <paramref name="gone"/> of the way (0 to 1) from white hot through orange to a dull
    /// red, <paramref name="full"/> of it left. Drawn thick, so that the grass does not shine through it green.
    /// </summary>
    private void FireLump(Vector3 p, float radius, float gone, float full)
    {
        var c = gone < 0.4f ? Hot.Lerp(Ember, gone / 0.4f) : Ember.Lerp(FireRed, (gone - 0.4f) / 0.6f);
        Glow(p, radius, With(c, 0.6f * full), 0.7f * (1f - gone), 1.5f, 1.4f);
    }

    /// <summary>A tongue of flame standing <paramref name="high"/> metres up from <paramref name="foot"/>, its tip blown aside by <paramref name="lean"/>.</summary>
    private void Tongue(Vector3 foot, float high, float wide, Vector3 lean, float full) => Tongue(foot, high, wide, lean, full, FireRed, Ember, Hot);

    /// <summary>The same in other colours, from its edges in.</summary>
    private void Tongue(Vector3 foot, float high, float wide, Vector3 lean, float full, Color edge, Color middle, Color core)
    {
        if (high < 0.04f || full <= 0f) return;
        var sunk = foot - Vector3.Up * (0.12f * high);
        Streak(foot + Vector3.Up * high + lean, sunk, wide * 1.5f, With(edge, 0.8f * full), 0f, 1.1f);
        Streak(foot + Vector3.Up * (0.72f * high) + lean * 0.7f, sunk, wide, With(middle, 0.8f * full), 0.4f, 0.9f);
        Streak(foot + Vector3.Up * (0.4f * high) + lean * 0.3f, sunk, wide * 0.55f, With(core, 0.7f * full), 1f, 0.4f);
    }

    /// <summary>A gout of fire at p going along <paramref name="way"/>, a tongue of it behind.</summary>
    private void Fireball(Vector3 p, Vector3 way, float size, float full)
    {
        if (full <= 0f) return;
        Streak(p - way * (size * 6f), p + way * size, size * 2.2f, With(FireRed, 0.9f * full), 0.1f, 0.85f);
        Streak(p - way * (size * 3.5f), p + way * (0.6f * size), size * 1.3f, With(Ember, full), 0.8f, 0.5f);
        Glow(p, size * 1.5f, With(Ember, 0.7f * full), 0.8f, 1.6f, 0.6f);
        Puff(p - way * (size * 4.5f), size * 1.3f, With(Soot, 0.4f * full), size);
    }
}
