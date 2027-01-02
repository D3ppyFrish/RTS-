using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game;

/// <summary>
/// What comes off units that something ails (<see cref="UnitRenderer.AilMoments"/>): the dust their heels plough up as they
/// are knocked off balance, the breath of the winded and of those in the cold, and what the sick cough up.
/// </summary>
public partial class CombatRenderer
{
    private const int MostAils = 160;
    private static readonly Color BreathWhite = new(0.93f, 0.95f, 0.98f), Phlegm = new(0.52f, 0.62f, 0.2f);

    private readonly List<(UnitRenderer.AilMoment What, int Id, Vector3 At, Vector3 Way, Vector3 Mouth, float Size, float Born, uint Seed)> _ails = new();
    private uint _ailSeed;

    private void DrawAils()
    {
        if (_units == null) return;
        foreach (var (what, id, at, way, size) in _units.AilMoments)
        {
            if (_ails.Count >= MostAils) break;
            var mouth = _units.MouthOf(id, out var m) ? m : at + Vector3.Up * (0.8f * size);
            _ails.Add((what, id, at, way, mouth, size, _time, ++_ailSeed * 7919 + 29));
        }
        if (_ails.Count == 0) return;
        float bs = ChunkMesher.BlockSize;
        for (int i = _ails.Count - 1; i >= 0; i--)
        {
            var (what, id, at, way, mouth, size, born, seed) = _ails[i];
            float t = _time - born, life = what switch { UnitRenderer.AilMoment.Reeled => 0.9f, UnitRenderer.AilMoment.Cough => 1.1f, UnitRenderer.AilMoment.Cold => 1.3f, _ => 0.75f };
            if (t > life || t < 0f) { _ails.RemoveAt(i); continue; }
            bool far = _eye.DistanceSquaredTo(at) > 32f * 32f;
            _detail = far ? 0.5f : 1f;
            var fx = new Fx { Ground = at.Y, Level = (int)MathF.Round(at.Y / bs) };
            switch (what)
            {
                case UnitRenderer.AilMoment.Reeled:
                    // Both heels dug in as it is thrown back.
                    Cloud(at + way * (0.1f * size), t, seed, N(4), 0.1f * size, 0.3f * size, 0.16f, 0.06f * size, 0.2f * size, life, 0.42f, Soil.Lerp(DustTan, 0.55f), DustTan, 0.02f, way);
                    if (far || t > 0.7f) break;
                    _fade = 1f - Math.Max(0f, t - 0.4f) / 0.3f;
                    Chips(at + way * (0.12f * size) + Vector3.Up * 0.03f, way, t, seed + 5, 4, 1.6f * MathF.Sqrt(size), 0.024f * size, in fx, Soil, Soil.Lerp(DustTan, 0.35f));
                    break;
                case UnitRenderer.AilMoment.Cough:
                    if (far) break;
                    // A wet one: a spatter of it, and a sickly breath.
                    _fade = 1f - Math.Max(0f, t - 0.7f) / 0.4f;
                    Droplets(mouth, way, t, seed, 5, 1.1f * MathF.Sqrt(size), 0.02f * size, in fx, Phlegm, Phlegm.Darkened(0.35f));
                    BreathOut(mouth, way, t, 0.6f, size, seed, Phlegm.Lerp(BreathWhite, 0.45f), 0.3f);
                    break;
                default:
                    if (!far) BreathOut(mouth, way, t, life, size, seed, BreathWhite, what == UnitRenderer.AilMoment.Cold ? 0.3f : 0.36f);
                    break;
            }
            _fade = 1f;
        }
        (_detail, _fade) = (1f, 1f);
    }

    /// <summary>A breath let go at <paramref name="mouth"/>: a few soft puffs on out of it that spread, slow down and are gone.</summary>
    private void BreathOut(Vector3 mouth, Vector3 way, float t, float life, float size, uint seed, Color c, float alpha)
    {
        for (int k = 0; k < 3; k++)
        {
            float v = Math.Clamp((t - 0.07f * k) / (life - 0.14f), 0f, 1f);
            if (v <= 0f || v >= 1f) continue;
            float gone = 1f - (1f - v) * (1f - v), r = Rand(seed, k + 1) - 0.5f;
            var p = mouth + way * (size * (0.05f + 0.34f * gone)) + way.Cross(Vector3.Up) * (0.1f * r * gone * size) + Vector3.Up * (size * (0.02f + 0.1f * v * v));
            Puff(p, size * Mathf.Lerp(0.03f, 0.11f, gone), new Color(c.R, c.G, c.B, alpha * Math.Min(1f, v * 6f) * (1f - v)), k);
        }
    }
}
