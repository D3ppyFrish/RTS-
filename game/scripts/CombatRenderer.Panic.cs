using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game;

/// <summary>
/// The dirt off the heels of those running for their lives (<see cref="UnitRenderer.Heels"/>): a puff of dust where each
/// foot comes down, and a clod or two kicked up behind it.
/// </summary>
public partial class CombatRenderer
{
    private const float HeelLife = 0.75f;
    private const int MostHeels = 160;

    private readonly List<(Vector3 At, Vector3 Way, float Size, float Born, uint Seed)> _heels = new();
    private int _heelsKicked;

    /// <summary>For scripted tests: feet of units running for their lives that kicked up dirt.</summary>
    public string DescribePanic() => $"heels_kicked={_heelsKicked}";

    private void DrawPanic()
    {
        if (_units == null) return;
        foreach (var (at, way, size) in _units.Heels)
        {
            if (_heels.Count >= MostHeels) break;
            _heels.Add((at - way * (0.12f * size), -way, size, _time, (uint)(_heelsKicked++ * 7919 + 13)));
        }
        if (_heels.Count == 0) return;
        float bs = ChunkMesher.BlockSize;
        for (int i = _heels.Count - 1; i >= 0; i--)
        {
            var (at, back, size, born, seed) = _heels[i];
            float t = _time - born;
            if (t > HeelLife || t < 0f) { _heels.RemoveAt(i); continue; }
            bool far = _eye.DistanceSquaredTo(at) > 45f * 45f;
            _detail = far ? 0.5f : 1f;
            Cloud(at, t, seed, N(2), 0.05f * size, 0.22f * size, 0.14f, 0.05f * size, 0.17f * size, HeelLife, 0.4f, Soil.Lerp(DustTan, 0.6f), DustTan, 0.03f, back);
            if (far || t > 0.6f) continue;
            _fade = 1f - Math.Max(0f, t - 0.35f) / 0.25f;
            var fx = new Fx { Ground = at.Y, Level = (int)MathF.Round(at.Y / bs) };
            Chips(at + Vector3.Up * 0.03f, back, t, seed + 3, 2, 1.5f * MathF.Sqrt(size), 0.022f * size, in fx, Soil, Soil.Lerp(DustTan, 0.35f));
        }
        (_detail, _fade) = (1f, 1f);
    }
}
