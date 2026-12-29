using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;

namespace Rts.Game;

/// <summary>
/// The roots of a treant that stands its ground (<see cref="UnitRenderer.PlantedNow"/>): they push out from its feet as each is
/// stamped in and snake away over the ground, diving under it and up again, thinner and thinner, with the earth broken
/// where they go in; while it is hurt, green light runs in along them to its feet and up. When it goes they are torn up,
/// and lash back in under it with the earth still on them.
/// </summary>
public partial class CombatRenderer
{
    private const int RootsAFoot = 6;
    private const float UprootLife = 1.1f;

    private static readonly Color SapLight = new(0.55f, 1f, 0.42f);

    private sealed class Anchorage
    {
        public uint Seed;
        public long Frame;
        public DetailedUnits.Tie Last;
        public float Ground, Rooted, Began, Torn = -1f, Reached;
        public bool Set, Hurt;
        /// <summary>Where its feet were stamped in (metres): the roots stay there however it sways.</summary>
        public Vector3 Foot0, Foot1, Ahead, Aside;
    }

    private readonly Dictionary<int, Anchorage> _anchorages = new();
    private readonly List<int> _anchoragesOver = new();
    private long _rootFrame;
    private int _rootsOut, _rootsTorn, _sapRuns;

    /// <summary>For scripted tests: treants drawn with their roots out this frame, those whose roots were torn up so far, and those green light ran up into.</summary>
    public string DescribeRooting() => $"roots_out={_rootsOut} roots_ripped={_rootsTorn} sap_runs={_sapRuns}";

    private void DrawRooting()
    {
        _rootsOut = 0;
        if (_units == null) return;
        _rootFrame++;
        foreach (var (body, ground, rooted, _, hurt) in _units.PlantedNow())
        {
            if (!_anchorages.TryGetValue(body.Id, out var a) || a.Torn >= 0f && rooted > a.Rooted)
                _anchorages[body.Id] = a = new Anchorage { Seed = Mix((uint)body.Id * 2654435761u), Began = _time };
            a.Frame = _rootFrame;
            // Going again: torn up from where they were.
            if (rooted < a.Rooted - 0.001f && a.Torn < 0f)
            {
                a.Torn = _time;
                if (a.Rooted > 0.5f) _rootsTorn++;
            }
            a.Last = body;
            a.Ground = ground;
            if (a.Torn < 0f) a.Rooted = rooted;
            if (!a.Set || rooted < 0.76f && a.Torn < 0f)
            {
                // (Until both feet are in, where they are.)
                (a.Foot0, a.Foot1) = (body.Foot0 with { Y = ground }, body.Foot1 with { Y = ground });
                (a.Ahead, a.Aside) = (Flat(body.Ahead), Flat(body.Aside));
                a.Set = true;
            }
            if (hurt && !a.Hurt && rooted >= 1f) { a.Hurt = true; _sapRuns++; }
            else if (!hurt) a.Hurt = false;
        }
        if (_anchorages.Count == 0) return;
        _anchoragesOver.Clear();
        foreach (var (id, a) in _anchorages)
        {
            if (a.Frame != _rootFrame && a.Torn < 0f)
            {
                // Out of sight, or cut down where it stands: then its roots stay a moment and go.
                a.Torn = _time;
            }
            if (a.Torn >= 0f && _time - a.Torn > UprootLife) { _anchoragesOver.Add(id); continue; }
            _detail = _eye.DistanceSquaredTo(a.Last.Middle) > 40f * 40f ? 0.5f : 1f;
            _fade = 1f;
            DrawRoots(a);
        }
        foreach (int id in _anchoragesOver) _anchorages.Remove(id);
        (_detail, _fade) = (1f, 1f);
    }

    private void DrawRoots(Anchorage a)
    {
        float tall = a.Last.Tall, torn = a.Torn < 0f ? -1f : _time - a.Torn;
        uint seed = a.Seed;
        int level = (int)MathF.Round(a.Ground / ChunkMesher.BlockSize), each = N(RootsAFoot), parts = _detail > 0.9f ? 15 : 8;
        _rootsOut++;
        for (int side = 0; side < 2; side++)
        {
            // Each foot's go out as that foot comes down (DetailedUnits.RootSkel): the one, then the other.
            bool lead = side == 0;
            float comes = lead ? 0.4f : 0.72f, went = Seg01(a.Rooted, comes, 1f), hold = torn < 0f ? 1f : 1f - Ease(Seg01(torn, 0.02f, 0.42f));
            var foot = side == 0 ? a.Foot0 : a.Foot1;
            // (Where its foot is drawn now; the roots lead from there into the ground.)
            var ankle = side == 0 ? a.Last.Foot0 : a.Last.Foot1;
            if (went <= 0f) continue;
            var ground = foot with { Y = LandAt(foot.X, foot.Z, level) };
            Splat(ground + Vector3.Up * Lift, 0.24f * tall * MathF.Sqrt(went) * (torn < 0f ? 1f : 1f + 0.35f * Seg01(torn, 0f, 0.15f)), With(SoilDark, 0.62f * (torn < 0f ? 1f : 1f - Seg01(torn, 0.5f, UprootLife))), Rand(seed, side));
            // The earth jumping as the foot is stamped in, heaped up round it after.
            float stamped = torn < 0f ? (a.Rooted < 1f ? (a.Rooted - comes) * 1.5f : 9f) : 9f;
            for (int k = 0; k < N(3); k++) Bursts(ground + Around(k * 2.1f + side, 0.11f * tall), stamped - 0.03f * k, 0.5f * MathF.Sqrt(tall), seed + (uint)(k * 7 + side), level);
            if (stamped < 0.5f) DustRing(ground + Vector3.Up * Lift, (0.12f + 0.6f * stamped) * tall, With(DustTan, 0.4f * (1f - stamped / 0.5f)), 0.4f);
            for (int k = 0; k < each; k++)
            {
                int which = side * RootsAFoot + k;
                float r = Rand(seed, 10 + which), r1 = Rand(seed, 30 + which), r2 = Rand(seed, 50 + which);
                // Out all round, but not in under its other foot.
                float turn = (k + 0.25f + 0.5f * r) / each * 1.32f * MathF.PI - 0.66f * MathF.PI;
                var way = (a.Aside * (side == 0 ? -1f : 1f)).Rotated(Vector3.Up, turn);
                var across = new Vector3(way.Z, 0f, -way.X);
                float length = tall * (0.36f + 0.3f * r1), grown = Ease(Seg01(went, 0.25f * r2, 0.75f + 0.25f * r2)) * hold;
                if (grown <= 0.03f) continue;
                float thick = tall * (0.056f + 0.024f * r2), bends = (r > 0.5f ? 1f : -1f) * (0.07f + 0.08f * r1), wave = 1.1f + 0.9f * r2, dives = 0.55f + 0.2f * r;
                var last = Root(0f);
                bool under = false;
                for (int j = 1; j <= parts; j++)
                {
                    float v = j / (float)parts;
                    if (v > grown + 0.5f / parts) break;
                    var p = Root(Math.Min(v, grown));
                    float w = thick * (0.16f + 0.84f * MathF.Pow(1f - v, 0.9f)) * (0.5f + 0.5f * grown) * (1f + 0.12f * MathF.Sin(j * 2.1f + which));
                    float land = LandAt(p.X, p.Z, level);
                    bool below = p.Y < land - 0.3f * w;
                    if (!below || !under) Limb(last, p, w, (j + which) % 6 == 0 ? RootGreen : Bark.Lerp(BarkDark, 0.2f + 0.6f * Rand(seed, which * 31 + j)));
                    // Broken earth where it goes in or comes out.
                    if (below != under && _detail > 0.9f && torn < 0f)
                        Tumble(new Vector3(p.X, land + 0.3f * w, p.Z), 1.15f * w, Rand(seed, which * 13 + j) > 0.5f ? Soil : SoilDark, j * 1.7f + which, seed + (uint)(which * 17 + j), 0.7f);
                    if (_detail > 0.9f && !below && j > 2 && (j + which) % 4 == 0)
                    {
                        // A rootlet off to the side.
                        var off = across * ((j & 1) == 0 ? 0.07f : -0.07f) * tall + way * (0.03f * tall);
                        var tip = p + off;
                        tip.Y = LandAt(tip.X, tip.Z, level) + 0.004f;
                        Limb(p, tip, 0.42f * w, BarkDark);
                    }
                    under = below;
                    last = p;
                }
                // Hurt, it draws on the ground: light running in along the root.
                if (a.Hurt && torn < 0f && grown >= 1f)
                {
                    float run = Mathf.PosMod(_time * 0.55f + r + 0.37f * which, 1f), v = 1f - run;
                    var p = Root(v);
                    p.Y = Math.Max(p.Y, LandAt(p.X, p.Z, level)) + 0.6f * thick;
                    float bright = MathF.Sin(MathF.PI * run);
                    Glow(p, 0.075f * tall, With(SapLight, 0.55f * bright), 0.7f, 1.8f);
                    Glow(Root(Math.Min(1f, v + 0.09f)) + Vector3.Up * (0.6f * thick), 0.045f * tall, With(SapLight, 0.3f * bright), 0.4f, 1.8f);
                }

                Vector3 Root(float v)
                {
                    float at = v * length;
                    var p = ground + way * (0.05f * tall + at) + across * (length * bends * MathF.Sin(MathF.PI * wave * v));
                    float land = LandAt(p.X, p.Z, level);
                    // Down off the foot, along the ground in low humps, and into it for good, or up out of it again further on.
                    float ride = 0.2f + 0.22f * MathF.Cos(v * MathF.PI * (3.2f + 1.3f * r1) + 0.4f);
                    ride -= 1.5f * Seg01(v, dives - 0.1f, dives + 0.05f) * (which % 3 == 0 ? 1f : 1f - Seg01(v, dives + 0.12f, dives + 0.26f));
                    p.Y = land + thick * ride;
                    float close = 1f - Seg01(v, 0f, 0.3f);
                    if (close > 0f) p = p.Lerp(ankle + Vector3.Up * (0.1f * tall) + way * (0.03f * tall), close * close);
                    if (torn >= 0f)
                    {
                        // Ripped up out of the ground, whipping.
                        float lash = Seg01(torn, 0f, 0.1f) * v;
                        p.Y = Math.Max(p.Y, land) + tall * lash * (0.10f + 0.09f * MathF.Sin(torn * 24f + which + 3f * v));
                        p += across * (0.08f * tall * lash * MathF.Cos(torn * 21f + which * 1.7f));
                    }
                    return p;
                }
            }
            if (torn >= 0f && torn < UprootLife)
            {
                _fade = 1f - Seg01(torn, 0.7f, UprootLife);
                var fx = new Fx { Ground = ground.Y, Level = level };
                Chips(ground + Vector3.Up * 0.06f, a.Ahead, torn, seed + 200 + (uint)side, N(9), 1.7f * MathF.Sqrt(tall), 0.045f * tall, in fx, Soil, SoilDark, round: true);
                Cloud(ground, torn, seed + 210 + (uint)side, N(4), 0.12f * tall, 0.3f * tall, 0.15f, 0.05f * tall, 0.16f * tall, UprootLife, 0.4f, Soil.Lerp(DustTan, 0.6f), DustTan, 0.03f);
                _fade = 1f;
            }
        }
        // And up through it, out at its breast and its boughs.
        if (a.Hurt && torn < 0f && a.Rooted >= 1f && _detail > 0.9f)
            for (int k = 0; k < 5; k++)
            {
                float r = Rand(seed, 90 + k), t = Mathf.PosMod(_time * 0.4f + r, 1f), turn = r * 40f + _time * 0.6f;
                var p = a.Last.Middle + new Vector3(MathF.Cos(turn) * 0.2f, -0.15f + 0.75f * t, MathF.Sin(turn) * 0.2f) * tall;
                Glow(p, 0.035f * tall, With(SapLight, 0.5f * MathF.Sin(MathF.PI * t)), 0.8f, 1.7f);
            }

        Vector3 Around(float turn, float r) => new(MathF.Cos(turn) * r, 0f, MathF.Sin(turn) * r);
    }
}
