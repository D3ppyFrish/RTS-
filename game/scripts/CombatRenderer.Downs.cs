using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game;

/// <summary>
/// The dust a unit knocked off its feet raises where it hits the ground (<see cref="UnitRenderer.DownLandings"/>): thrown on
/// the way it was going, with a ring of it running out over the ground under a big one.
/// </summary>
public partial class CombatRenderer
{
    /// <summary>How long (seconds) it takes to settle, and how many clouds of it are drawn at once at most.</summary>
    private const float DownDust = 0.95f;
    private const int MostDownDusts = 48;

    private readonly List<(Vector3 At, Vector3 Way, float Size, float Born, uint Seed)> _downDusts = new();
    private int _downDustsRaised;

    /// <summary>For scripted tests: units knocked down whose dust was drawn.</summary>
    public string DescribeDowns() => $"down_dusts={_downDustsRaised}";

    private void DrawDowns()
    {
        if (_units == null) return;
        foreach (var (at, way, size) in _units.DownLandings)
        {
            if (_downDusts.Count >= MostDownDusts) break;
            // Where its body comes down, not its feet.
            _downDusts.Add((at + way * (0.42f * size), way, size, _time, (uint)(_downDustsRaised++ * 104729 + 71)));
        }
        float bs = ChunkMesher.BlockSize;
        for (int i = _downDusts.Count - 1; i >= 0; i--)
        {
            var (at, way, size, born, seed) = _downDusts[i];
            float t = _time - born;
            if (t > DownDust || t < 0f) { _downDusts.RemoveAt(i); continue; }
            _detail = _eye.DistanceSquaredTo(at) > 45f * 45f ? 0.5f : 1f;
            float big = Math.Min(2.2f, size);
            Cloud(at, t, seed, N((int)(4 + 3 * big)), 0.3f * big, 0.42f * big, 0.16f, 0.07f * big, 0.24f * big, DownDust, 0.42f, Soil.Lerp(DustTan, 0.6f), DustTan, 0.05f);
            Cloud(at, t, seed + 5, N(3), 0.16f * big, 0.55f * big, 0.12f, 0.07f * big, 0.22f * big, DownDust, 0.38f, Soil.Lerp(DustTan, 0.6f), DustTan, 0.04f, way);
            if (big > 1.3f && t < 0.3f) DustRing(at with { Y = LandAt(at.X, at.Z, (int)MathF.Round(at.Y / bs)) + Lift }, (0.3f + 2.2f * t) * big, With(DustTan, 0.24f * (1f - t / 0.3f)), 0.45f);
        }
        _detail = 1f;
    }
}
