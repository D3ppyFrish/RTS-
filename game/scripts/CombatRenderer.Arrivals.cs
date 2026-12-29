using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game;

/// <summary>
/// What goes with somebody coming or changing (<see cref="UnitRenderer.Arrived"/>): the earth heaped up and thrown off
/// where one of the dead climbs out of it, and a tree that wakes; the light that goes up one that evolves
/// (<see cref="UnitRenderer.Evolving"/>), a ring round it with sparks off it, and the flash as its weapon goes up; the dust
/// where one lands on the shore.
/// </summary>
public partial class CombatRenderer
{
    private const int MostArrivals = 72;
    /// <summary>How long (seconds) the broken ground is seen where one climbed out of it.</summary>
    private const float GraveLife = 12f;

    private static readonly Color EvolveGold = new(1f, 0.78f, 0.34f), LeafShade = new(0.22f, 0.36f, 0.14f);

    private readonly List<(UnitRenderer.Arrival What, Vector3 At, float Size, float Born, uint Seed)> _arrivals = new();
    private int _gravesDrawn, _evolveRings;

    /// <summary>For scripted tests: graves broken open, and changes the light was drawn going up for.</summary>
    public string DescribeArrivals() => $"graves_drawn={_gravesDrawn} evolve_lights={_evolveRings}";

    private void DrawArrivals()
    {
        if (_units == null) return;
        foreach (var (what, at, size, _, _) in _units.Arrived)
        {
            if (what is UnitRenderer.Arrival.Aboard or UnitRenderer.Arrival.Shut) continue;
            if (_arrivals.Count >= MostArrivals) _arrivals.RemoveAt(0);
            if (what is UnitRenderer.Arrival.Grave or UnitRenderer.Arrival.Wood) _gravesDrawn++;
            if (what == UnitRenderer.Arrival.Evolved) _evolveRings++;
            _arrivals.Add((what, at, size, _time, Mix((uint)((_gravesDrawn + _evolveRings) * 7919 + (int)what * 104729 + 11))));
        }
        for (int i = _arrivals.Count - 1; i >= 0; i--)
        {
            var (what, at, size, born, seed) = _arrivals[i];
            float t = _time - born, life = what switch { UnitRenderer.Arrival.Grave or UnitRenderer.Arrival.Wood or UnitRenderer.Arrival.Back => GraveLife, UnitRenderer.Arrival.Evolved => 2.4f, _ => 0.9f };
            if (t > life || t < 0f) { _arrivals.RemoveAt(i); continue; }
            _detail = _eye.DistanceSquaredTo(at) > 45f * 45f ? 0.5f : 1f;
            _fade = 1f;
            int level = (int)MathF.Round(at.Y / ChunkMesher.BlockSize);
            if (what != UnitRenderer.Arrival.Evolved) at.Y = LandAt(at.X, at.Z, level);
            var fx = new Fx { Ground = at.Y, Level = level };
            switch (what)
            {
                case UnitRenderer.Arrival.Grave: Unearthed(at, size, t, seed, level, in fx, UnitRenderer.GraveSeconds, false); break;
                case UnitRenderer.Arrival.Back: Unearthed(at, size, t, seed, level, in fx, UnitRenderer.BackSeconds, false); break;
                case UnitRenderer.Arrival.Wood: Unearthed(at, size, t, seed, level, in fx, UnitRenderer.WakeSeconds, true); break;
                case UnitRenderer.Arrival.Evolved: Changed(at, size, t, seed); break;
                default:
                    Cloud(at, t, seed, N(6), 0.2f * size, 0.45f * size, 0.08f, 0.07f * size, 0.2f * size, 0.8f, 0.34f, Soil.Lerp(DustTan, 0.7f), DustTan, 0.03f);
                    break;
            }
        }
        (_detail, _fade) = (1f, 1f);
        foreach (var (id, at, up, size, share) in _units.Evolving) Sweeping(at, up, size, share, Mix((uint)id * 31u + 5u));
    }

    /// <summary>The ground at p from which something of this size began to climb <paramref name="t"/> seconds ago, over <paramref name="takes"/> seconds.</summary>
    private void Unearthed(Vector3 p, float size, float t, uint seed, int level, in Fx fx, float takes, bool tree)
    {
        float left = 1f - Seg01(t, GraveLife - 4f, GraveLife), big = 0.32f + 0.5f * size, opens = Seg01(t, 0f, 0.35f) * (0.6f + 0.4f * Seg01(t, 0.4f, takes * 0.7f));
        // Broken earth, dark where it came out, and more of it heaped round with every heave.
        Splat(p + Vector3.Up * Lift, 0.92f * big * opens, With(Soil, 0.75f * left), Rand(seed, 1));
        Splat(p + Vector3.Up * (1.6f * Lift), 0.56f * big * opens, With(SoilDark.Darkened(0.4f), 0.92f * left), Rand(seed, 2));
        // (When it heaves, as DetailedUnits.GraveDepth has it.)
        Span<float> heaves = tree ? stackalloc float[] { 0.02f, 0.32f, 0.63f, 0.8f } : stackalloc float[] { 0.02f, 0.22f, 0.44f, 0.64f };
        const int Heaps = 17;
        for (int k = 0; k < N(Heaps); k++)
        {
            float r = Rand(seed, 20 + k), r1 = Rand(seed, 40 + k), r2 = Rand(seed, 60 + k), turn = (k + 0.8f * r) * MathF.Tau / Heaps;
            float from = heaves[k % heaves.Length] * takes, up = Seg01(t, from, from + 0.3f);
            if (up <= 0f) continue;
            // Rolled out from the middle to where it lies.
            var q = p + new Vector3(MathF.Cos(turn), 0f, MathF.Sin(turn)) * (big * (0.2f + (0.32f + 0.26f * r1) * up));
            q.Y = LandAt(q.X, q.Z, level);
            float s = (0.09f + 0.13f * r2) * big * left * (0.5f + 0.5f * up);
            Tumble(q + Vector3.Up * (0.22f * big * MathF.Sin(MathF.PI * up) + 0.25f * s), s, r > 0.55f ? Soil : r > 0.2f ? SoilDark : Soil.Lerp(DustTan, 0.35f), r * 6f + 3f * up, seed + (uint)k);
        }
        // Clods and dust off each heave.
        for (int h = 0; h < heaves.Length; h++)
        {
            float a = t - heaves[h] * takes;
            if (a is <= 0f or > 1.8f) continue;
            float hard = h == 0 ? 1f : 0.75f;
            _fade = 1f - Seg01(a, 1.2f, 1.8f);
            Chips(p + Vector3.Up * 0.05f, Vector3.Forward, a, seed + (uint)(3 + 17 * h), N(9), 1.9f * hard * MathF.Sqrt(big), 0.07f * big, in fx, Soil, SoilDark, round: true);
            if (tree) Chips(p + Vector3.Up * (0.7f * size), Vector3.Forward, a, seed + (uint)(7 + 13 * h), N(8), 1.2f * hard * MathF.Sqrt(big), 0.06f * big, in fx, LeafGreen, LeafShade, round: true, thin: 0.15f);
            _fade = 1f;
            if (a < 1.1f) Cloud(p, a, seed + (uint)(9 + 11 * h), N(5), 0.3f * big, 0.5f * big, 0.3f, 0.09f * big, 0.3f * big, 1.1f, 0.4f * hard, Soil.Lerp(DustTan, 0.5f), DustTan, 0.05f);
        }
    }

    /// <summary>The light on its way up one that evolves: a ring of it round the line it changes at, sparks let go behind it, and what it throws on the ground.</summary>
    private void Sweeping(Vector3 at, float up, float size, float share, uint seed)
    {
        float round = 0.5f * size * (0.85f + 0.15f * MathF.Sin(share * 9f)), bright = Math.Min(1f, share * 7f) * (1f - Seg01(share, 0.86f, 1f));
        var p = at + Vector3.Up * up;
        Ring(p, round, With(EvolveGold, 0.75f * bright), 0.16f, 0.7f, 0.25f);
        Ring(p - Vector3.Up * (0.12f * size), 0.92f * round, With(EvolveGold, 0.3f * bright), 0.3f, 0.5f, 0f);
        Glow(p, 0.7f * size, With(EvolveGold, 0.22f * bright), 0.4f, 1.6f);
        Lamp(p, EvolveGold, 1.1f * bright, 3.2f * size);
        for (int k = 0; k < N(5); k++)
        {
            // Points of light running round with the ring, each with its tail.
            float turn = MathF.Tau * (k / 5f + 1.15f * share) + Rand(seed, 3), back = turn - 0.5f;
            var head = p + new Vector3(MathF.Cos(turn), 0f, MathF.Sin(turn)) * round;
            var tail = p + new Vector3(MathF.Cos(back), 0f, MathF.Sin(back)) * round - Vector3.Up * (0.09f * size);
            Streak(tail, head, 0.05f * size, With(EvolveGold, 0.8f * bright), 0.8f, 0.15f);
            Glow(head, 0.07f * size, With(EvolveGold, 0.9f * bright), 0.95f, 1.5f);
        }
    }

    /// <summary>One that began to evolve <paramref name="t"/> seconds ago: the ring on the ground it starts from, motes after it, and the flash as it is done.</summary>
    private void Changed(Vector3 p, float size, float t, uint seed)
    {
        if (t < 0.6f) Ring(p + Vector3.Up * (2f * Lift), size * (0.95f - 0.75f * Seg01(t, 0f, 0.3f)), With(EvolveGold, 0.6f * (1f - t / 0.6f)), 0.2f, 0.6f, 0.4f);
        for (int k = 0; k < N(16); k++)
        {
            // Motes let go as the light passes, that drift on up and go out.
            float r = Rand(seed, 10 + k), r1 = Rand(seed, 40 + k), r2 = Rand(seed, 70 + k), a = t - (0.1f + 0.9f * r);
            if (a is <= 0f or > 1f) continue;
            float turn = r1 * MathF.Tau + 1.2f * a, out_ = size * (0.34f + 0.2f * r2 + 0.12f * a);
            var q = p + new Vector3(MathF.Cos(turn) * out_, size * (1.05f * r + 0.45f * a), MathF.Sin(turn) * out_);
            Glow(q, 0.045f * size * (1f - 0.5f * a), With(EvolveGold, 0.85f * (1f - a)), 0.9f, 1.5f);
        }
        float done = t - UnitRenderer.EvolveSeconds;
        if (done is > 0f and < 0.55f)
        {
            float f = 1f - done / 0.55f;
            Ring(p + Vector3.Up * (2f * Lift), size * (0.35f + 2.4f * done), With(EvolveGold, 0.7f * f), 0.14f, 0.7f, 0.3f);
            Glint(p + Vector3.Up * (1.45f * size), 0.85f * size * f, With(EvolveGold, f), 0.4f + done * 2f);
            Lamp(p + Vector3.Up * size, EvolveGold, 1.6f * f, 4f * size);
        }
    }
}
