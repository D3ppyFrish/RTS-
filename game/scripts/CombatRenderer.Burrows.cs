using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;

namespace Rts.Game;

/// <summary>
/// The dust a burrower raises and how it shakes the ground: smoking out of the hole as it digs, drifting off the furrow it
/// ploughs under the turf, blown up in a column and rolling out all round where it bursts up, and thrown out flat where it
/// comes down full length (<see cref="UnitRenderer.GrubSlams"/>). The earth itself is <see cref="BurrowRenderer"/>'s.
/// </summary>
public partial class CombatRenderer
{
    /// <summary>How long (seconds) the dust of a burst, and of a body coming down, takes to settle.</summary>
    private const float BurstDust = 2.4f, SlamDust = 1.5f;

    private readonly List<(Vector3 At, float Power, float Born, uint Seed)> _grubSlams = new();
    private readonly HashSet<uint> _shaken = new();
    private int _burstDusts, _slamDusts;

    /// <summary>Draws the earth the burrowers move: what this draws the dust of.</summary>
    public BurrowRenderer? Burrows { get; set; }

    /// <summary>For scripted tests: bursts and slams of burrowers whose dust was drawn.</summary>
    public string DescribeBurrows() => $"burst_dusts={_burstDusts} slam_dusts={_slamDusts}";

    private void DrawBurrows()
    {
        if (_units == null) return;
        float bs = ChunkMesher.BlockSize;
        foreach (var g in _units.Grubs)
        {
            var at = g.Hole;
            uint seed = (uint)(g.Id * 7919 + 5);
            if (g.At == DetailedUnits.Grubbing.Digging && g.Far > 0.17f && g.Far < 0.97f)
            {
                // Out of the hole, a breath of it with every heave.
                for (int k = 0; k < N(5); k++)
                {
                    float u = Mathf.PosMod(_time * 0.8f + k / 5f, 1f), r = Rand(seed, k + 17 * (int)MathF.Floor(_time * 0.8f + k / 5f)), turn = (k + r) * Mathf.Tau / 5f;
                    var p = at + new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn)) * (0.3f + 0.5f * u) + Vector3.Up * (0.12f + 0.55f * u * (0.6f + 0.6f * r)) + _wind * (0.25f * u);
                    Puff(p, 0.2f + 0.45f * u, With(DustTan, 0.42f * Math.Min(1f, u * 6f) * (1f - u)), r * 5f);
                }
            }
            else if (g.At == DetailedUnits.Grubbing.Under && g.Pace > 0.1f && g.Body.Length > 2)
            {
                // Off the furrow behind its head.
                for (int k = 0; k < N(4); k++)
                {
                    float u = Mathf.PosMod(_time * 0.9f + k / 4f, 1f), r = Rand(seed, k + 13 * (int)MathF.Floor(_time * 0.9f + k / 4f));
                    var p = g.Body[Math.Min(g.Body.Length - 1, (int)(1 + 4f * u))];
                    p.Y = at.Y + 0.14f + 0.3f * u;
                    var side = new Vector3(Mathf.Cos(g.Yaw), 0f, -Mathf.Sin(g.Yaw)) * (r < 0.5f ? -1f : 1f);
                    Puff(p + side * (0.25f + 0.3f * u) + _wind * (0.2f * u), 0.16f + 0.3f * u, With(DustTan, 0.3f * Math.Min(1f, u * 5f) * (1f - u)), r * 5f);
                }
            }
        }

        if (Burrows != null)
            foreach (var e in Burrows.Eruptions)
            {
                float t = e.Since, p = e.Power;
                if (t > BurstDust) continue;
                if (_shaken.Add(e.Seed))
                {
                    _burstDusts++;
                    if (p > 0.5f) Jolt(e.At, 0.55f * p);
                }
                _detail = _eye.DistanceSquaredTo(e.At) > 45f * 45f ? 0.5f : 1f;
                // Straight up out of the hole after it, then falling back and rolling out along the ground.
                if (p > 0.5f) Cloud(e.At, t, e.Seed, N(8), 0.2f, 0.45f * p, 1.9f * p, 0.3f * p, 0.85f * p, 1.3f, 0.85f, Soil.Lerp(DustTan, 0.35f), DustTan, 0.12f, thick: true);
                Cloud(e.At, t - 0.05f, e.Seed + 3, N((int)(6 + 8 * p)), 0.4f * p, 1.7f * p, 0.35f, 0.25f * p, 0.75f * p, BurstDust - 0.3f, 0.6f, Soil.Lerp(DustTan, 0.6f), DustTan, 0.2f);
                if (t < 0.45f && p > 0.5f) DustRing(e.At + Vector3.Up * Lift, (0.5f + 4.2f * t) * p, With(DustTan, 0.3f * (1f - t / 0.45f)), 0.5f);
            }
        _detail = 1f;

        foreach (var (at, power) in _units.GrubSlams)
        {
            _grubSlams.Add((at, power, _time, (uint)(_slamDusts++ * 104729 + 31)));
            Jolt(at, 0.34f * power);
        }
        for (int i = _grubSlams.Count - 1; i >= 0; i--)
        {
            var (at, power, born, seed) = _grubSlams[i];
            float t = _time - born;
            if (t > SlamDust || t < 0f) { _grubSlams.RemoveAt(i); continue; }
            int level = (int)MathF.Round(at.Y / bs);
            Cloud(at, t, seed, N((int)(5 + 9 * power)), 0.35f, 1.25f * power, 0.22f, 0.16f, 0.5f * (0.6f + 0.4f * power), SlamDust, 0.55f, Soil.Lerp(DustTan, 0.5f), DustTan, 0.08f);
            if (t < 0.35f) DustRing(at with { Y = LandAt(at.X, at.Z, level) + Lift }, (0.35f + 3.4f * t) * (0.5f + 0.5f * power), With(DustTan, 0.3f * power * (1f - t / 0.35f)), 0.45f);
        }
    }
}
