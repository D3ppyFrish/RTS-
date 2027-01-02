using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game;

/// <summary>
/// The burst where a soldier leaps out of cover as its army's ambush is sprung (<see cref="UnitRenderer.AmbushBursts"/>):
/// torn leaves and twigs flung up and forward, and a puff of dust off the ground it lay on.
/// </summary>
public partial class CombatRenderer
{
    private const float AmbushBurstLife = 1.1f;
    private const int MostAmbushBursts = 96;

    private static readonly Color AmbushLeaf = new(0.27f, 0.45f, 0.16f), AmbushLeafDry = new(0.52f, 0.5f, 0.2f);

    private readonly List<(Vector3 At, Vector3 Way, float Size, float Born, uint Seed)> _ambushBursts = new();
    private int _ambushBurstsThrown;

    /// <summary>For scripted tests: bursts of leaves thrown up by soldiers leaping out of an ambush.</summary>
    public string DescribeAmbush() => $"ambush_bursts={_ambushBurstsThrown}";

    private void DrawAmbush()
    {
        if (_units == null) return;
        foreach (var (at, way, size) in _units.AmbushBursts)
        {
            if (_ambushBursts.Count >= MostAmbushBursts) break;
            _ambushBursts.Add((at, way, size, _time, (uint)(_ambushBurstsThrown++ * 6151 + 29)));
        }
        if (_ambushBursts.Count == 0) return;
        float bs = ChunkMesher.BlockSize;
        for (int i = _ambushBursts.Count - 1; i >= 0; i--)
        {
            var (at, way, size, born, seed) = _ambushBursts[i];
            float t = _time - born;
            if (t > AmbushBurstLife || t < 0f) { _ambushBursts.RemoveAt(i); continue; }
            bool far = _eye.DistanceSquaredTo(at) > 50f * 50f;
            _detail = far ? 0.5f : 1f;
            Cloud(at, t, seed, N(3), 0.08f * size, 0.3f * size, 0.18f, 0.06f * size, 0.22f * size, AmbushBurstLife * 0.8f, 0.35f, Soil.Lerp(DustTan, 0.5f), DustTan, 0.03f, way);
            if (far) continue;
            _fade = 1f - Math.Max(0f, t - 0.6f) / 0.5f;
            var fx = new Fx { Ground = at.Y, Level = (int)MathF.Round(at.Y / bs) };
            var up = (way + Vector3.Up * 1.6f).Normalized();
            Chips(at + Vector3.Up * (0.25f * bs), up, t, seed + 5, 6, 2.6f * MathF.Sqrt(size), 0.03f * size, in fx, AmbushLeaf, AmbushLeafDry, false, 0.35f);
            Chips(at + Vector3.Up * 0.04f, way, t, seed + 9, 2, 1.4f * MathF.Sqrt(size), 0.02f * size, in fx, Soil, Soil.Lerp(DustTan, 0.35f));
        }
        (_detail, _fade) = (1f, 1f);
    }
}
