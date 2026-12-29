using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game;

/// <summary>
/// What the hive throws about (<see cref="UnitRenderer.HiveMoments"/>): the earth where one is flung up out of the ground,
/// the hole it leaves and the dust where it comes down; scraps of shell off the back of one as it splits, and as it kicks
/// itself free; and the flakes of an old shell crumbling away.
/// </summary>
public partial class CombatRenderer
{
    private const int MostHiveBursts = 72;
    /// <summary>How long (seconds) the broken ground is seen where one came up, and until it is down again.</summary>
    private const float HoleLife = 9f, HiveLands = 0.56f;

    private static readonly Color ShellPale = new(0.82f, 0.7f, 0.49f), ShellBrown = new(0.52f, 0.37f, 0.22f);

    private readonly List<(UnitRenderer.HiveMoment What, Vector3 At, Vector3 Ahead, float Size, float Born, uint Seed)> _hiveBursts = new();
    private int _hiveBurstsDrawn, _shellScraps;

    /// <summary>For scripted tests: places the earth was thrown up where one of the hive came out of it, and shells whose scraps were drawn flying.</summary>
    public string DescribeHive() => $"hive_bursts={_hiveBurstsDrawn} shell_scraps={_shellScraps}";

    private void DrawHive()
    {
        if (_units == null) return;
        foreach (var (what, at, size, yaw) in _units.HiveMoments)
        {
            if (_hiveBursts.Count >= MostHiveBursts) _hiveBursts.RemoveAt(0);
            int n = what == UnitRenderer.HiveMoment.Sprang ? _hiveBurstsDrawn++ : _shellScraps++;
            _hiveBursts.Add((what, at, new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw)), size, _time, Mix((uint)(n * 7919 + (int)what * 104729 + 7))));
        }
        for (int i = _hiveBursts.Count - 1; i >= 0; i--)
        {
            var (what, at, ahead, size, born, seed) = _hiveBursts[i];
            float t = _time - born, life = what switch { UnitRenderer.HiveMoment.Sprang => HoleLife, UnitRenderer.HiveMoment.Crumbled => 5.4f, _ => 1.6f };
            if (t > life || t < 0f) { _hiveBursts.RemoveAt(i); continue; }
            bool far = _eye.DistanceSquaredTo(at) > 45f * 45f;
            _detail = far ? 0.5f : 1f;
            _fade = 1f;
            int level = (int)MathF.Round(at.Y / ChunkMesher.BlockSize);
            at.Y = LandAt(at.X, at.Z, level);
            var fx = new Fx { Ground = at.Y, Level = level };
            switch (what)
            {
                case UnitRenderer.HiveMoment.Sprang: Sprang(at, ahead, size, t, seed, level, in fx); break;
                case UnitRenderer.HiveMoment.Split: Split(at, ahead, size, t, seed, in fx, 13, 1f); break;
                case UnitRenderer.HiveMoment.Out: Split(at, ahead, size, t, seed, in fx, 7, 0.7f); break;
                default: Crumbling(at, size, t, seed, level); break;
            }
        }
        (_detail, _fade) = (1f, 1f);
    }

    /// <summary>Flung up out of the ground at p <paramref name="t"/> seconds ago.</summary>
    private void Sprang(Vector3 p, Vector3 ahead, float size, float t, uint seed, int level, in Fx fx)
    {
        float left = 1f - Seg01(t, HoleLife - 3f, HoleLife), big = 0.55f + 0.45f * size, opens = Seg01(t, 0f, 0.1f);
        // The hole: dark in the middle, broken earth heaped round it, sinking back.
        Splat(p + Vector3.Up * Lift, 0.95f * big * opens, With(Soil, 0.7f * left), Rand(seed, 1));
        Splat(p + Vector3.Up * (1.6f * Lift), 0.55f * big * opens, With(SoilDark.Darkened(0.45f), 0.9f * left), Rand(seed, 2));
        for (int k = 0; k < N(13); k++)
        {
            float r = Rand(seed, 20 + k), r1 = Rand(seed, 40 + k), r2 = Rand(seed, 60 + k), turn = (k + 0.7f * r) * MathF.Tau / 13f;
            var q = p + new Vector3(MathF.Cos(turn), 0f, MathF.Sin(turn)) * (big * (0.5f + 0.3f * r1));
            q.Y = LandAt(q.X, q.Z, level);
            // (Thrust up with it, and settling.)
            float up = MathF.Sin(MathF.PI * Seg01(t, 0f, 0.35f)) * 0.35f * r2 * big, s = (0.1f + 0.13f * r2) * big * left;
            Tumble(q + Vector3.Up * (up + 0.25f * s), s, r > 0.55f ? Soil : r > 0.2f ? SoilDark : Soil.Lerp(DustTan, 0.35f), r * 6f + 4f * Seg01(t, 0f, 0.35f), seed + (uint)k);
        }
        if (t < 2.6f)
        {
            // Clods thrown up and out, that lie where they fall for a while.
            _fade = 1f - Seg01(t, 1.8f, 2.6f);
            Chips(p + Vector3.Up * 0.1f, ahead, t, seed + 3, N(20), 3.1f * MathF.Sqrt(big), 0.085f * big, in fx, Soil, SoilDark, round: true);
            Chips(p + Vector3.Up * 0.1f, ahead, t, seed + 71, N(9), 4.4f * MathF.Sqrt(big), 0.05f * big, in fx, SoilDark, Soil.Lerp(DustTan, 0.3f), round: true);
        }
        // The dust: a column straight up out of the hole, and a skirt of it running out low.
        if (t < 1.3f)
        {
            Cloud(p, t, seed + 9, N(5), 0.2f * big, 0.35f * big, 1.5f * big, 0.16f * big, 0.5f * big, 1.3f, 0.5f, Soil.Lerp(DustTan, 0.5f), DustTan, 0.1f);
            Cloud(p, t, seed + 15, N(8), 0.35f * big, 1.05f * big, 0.2f, 0.13f * big, 0.38f * big, 1.3f, 0.45f, Soil.Lerp(DustTan, 0.6f), DustTan, 0.06f);
        }
        if (t < 0.32f) DustRing(p + Vector3.Up * Lift, (0.4f + 3.6f * t) * big, With(DustTan, 0.4f * (1f - t / 0.32f)), 0.4f);
        // Down on its feet again.
        float down = t - HiveLands;
        if (down is > 0f and < 0.8f)
        {
            Cloud(p, down, seed + 31, N(7), 0.5f * big, 0.6f * big, 0.1f, 0.08f * big, 0.24f * big, 0.8f, 0.42f, Soil.Lerp(DustTan, 0.7f), DustTan, 0.04f);
            if (down < 0.25f) DustRing(p + Vector3.Up * Lift, (0.5f + 2.6f * down) * big, With(DustTan, 0.3f * (1f - down / 0.25f)), 0.35f);
        }
    }

    /// <summary>A shell coming open down the back <paramref name="t"/> seconds ago: dry scraps of it thrown up and turning over as they come down.</summary>
    private void Split(Vector3 p, Vector3 ahead, float size, float t, uint seed, in Fx fx, int n, float hard)
    {
        _fade = 1f - Seg01(t, 1f, 1.6f);
        var back = p + Vector3.Up * (0.7f * size) - ahead * (0.1f * size);
        Chips(back, ahead, t, seed, N(n), 1.9f * hard * MathF.Sqrt(size), 0.075f * size, in fx, ShellPale, ShellBrown, round: true, thin: 0.3f);
        if (t < 0.7f) Cloud(back, t, seed + 5, N(4), 0.2f * size, 0.3f * size, 0.35f, 0.07f * size, 0.22f * size, 0.7f, 0.3f * hard, ShellPale.Lerp(DustTan, 0.5f), ShellPale, 0f);
    }

    /// <summary>An old shell crumbling: flakes slipping off it and a little dust at its feet, for as long as it takes.</summary>
    private void Crumbling(Vector3 p, float size, float t, uint seed, int level)
    {
        for (int k = 0; k < N(26); k++)
        {
            float r = Rand(seed, k), r1 = Rand(seed, 100 + k), r2 = Rand(seed, 200 + k), at = t - 4.1f * (k + r) / 26f;
            if (at < 0f || at > 1.5f) continue;
            float turn = r1 * MathF.Tau, high = size * (0.25f + 0.55f * r2), out_ = size * (0.2f + 0.5f * r);
            var q = p + new Vector3(MathF.Cos(turn), 0f, MathF.Sin(turn)) * (out_ + 0.12f * at);
            float ground = LandAt(q.X, q.Z, level);
            // Light: it flutters down rather than drops.
            q.Y = Math.Max(ground + 0.012f, p.Y + high - 0.9f * at - 1.1f * at * at);
            bool lies = q.Y <= ground + 0.013f;
            Tumble(q + new Vector3(MathF.Sin(at * 9f + k), 0f, MathF.Cos(at * 8f + k)) * (lies ? 0f : 0.03f), 0.07f * size * (0.6f + 0.7f * r2) * (1f - Seg01(at, 1f, 1.5f)), r > 0.5f ? ShellPale : ShellBrown,
                lies ? r * 6f : at * 7f + r * 6f, seed + (uint)k, 0.28f);
        }
        for (int k = 0; k < 3; k++)
        {
            float at = t - 1.3f * k - 0.4f;
            if (at is > 0f and < 1.6f) Cloud(p, at, seed + 7 + (uint)k, N(4), 0.4f * size, 0.3f * size, 0.1f, 0.08f * size, 0.24f * size, 1.6f, 0.24f, ShellPale.Lerp(DustTan, 0.6f), DustTan, 0.02f);
        }
    }
}
