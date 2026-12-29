using System;
using System.Collections.Generic;
using System.IO;

namespace Rts.Game.Sound;

/// <summary>
/// Two minutes of the music mixed offline, for listening to it without playing (<c>--music-demo=PATH</c>): the layers
/// faded by a made-up battle's intensity with the same curves <see cref="Sounds"/> uses (peace, enemies about, the
/// armies meeting, a boss in the fight, the boss brought down, a charge, a faction power, the fight dying away), the
/// stingers on their beats and in the key of their bar, and the ducking under them. Mono, 22,050 a second, 16 bits.
/// Returns a line of its levels: peak, loudest second and clipped samples.
/// </summary>
public static class MusicDemo
{
    public const float Seconds = 120f;

    /// <summary>The made-up battle: (second, intensity) points, eased between.</summary>
    private static readonly (float At, float I)[] Arc =
    {
        (0, 0f), (14, 0f), (18, 0.4f), (30, 0.45f), (32, 0.75f), (50, 0.8f), (54, 1f), (74, 1f), (77, 0.75f),
        (95, 0.7f), (100, 0.1f), (120, 0f),
    };

    /// <summary>The big moments: (second, stinger).</summary>
    private static readonly (float At, Sting S)[] Moments =
    {
        (32, Sting.Clash), (44, Sting.Charge), (62, Sting.Power), (75, Sting.Triumph), (86, Sting.Dread), (106, Sting.Aftermath),
    };

    public static string Write(string path)
    {
        MusicBank.Make();
        var layers = MusicBank.Raw!;
        var stings = MusicBank.RawStings!;
        int rate = Synth.Rate, n = (int)(Seconds * rate), loop = MusicBank.LoopSamples;
        var mix = new float[n];
        var level = new float[layers.Length];
        float intensity = 0, duck = 0, dt = 1f / rate;
        int next = 0;
        // Each stinger's start and pitch once its half beat has come.
        var placed = new List<(int Start, Sting S, float Pitch)>();
        foreach (var (at, s) in Moments)
        {
            float half = MusicBank.Beat / 2, t = MathF.Ceiling(at / half) * half;
            int bar = (int)(t % (loop / (float)rate) / MusicBank.BarSeconds);
            placed.Add(((int)(t * rate), s, MusicBank.StingPitch(bar)));
        }
        for (int i = 0; i < n; i++)
        {
            float t = i * dt;
            while (next < Arc.Length - 1 && Arc[next + 1].At <= t) next++;
            var (a0, i0) = Arc[next];
            var (a1, i1) = Arc[Math.Min(next + 1, Arc.Length - 1)];
            float target = a1 > a0 ? i0 + (i1 - i0) * Math.Clamp((t - a0) / (a1 - a0), 0, 1) : i0;
            // As in Sounds.Music: quick to rise, slow to settle.
            float rate1 = target > intensity ? 0.8f : 0.06f;
            intensity = target > intensity ? Math.Min(target, intensity + rate1 * dt) : Math.Max(target, intensity - rate1 * dt);
            float x = intensity;
            float[] want =
            {
                MusicBank.Gains[0] * (1 - Smooth(0.3f, 0.65f, x)),
                MusicBank.Gains[1] * Smooth(0.1f, 0.4f, x) * (1 - 0.3f * Smooth(0.7f, 1f, x)),
                MusicBank.Gains[2] * Smooth(0.45f, 0.85f, x),
                MusicBank.Gains[3] * Smooth(0.8f, 1f, x),
            };
            foreach (var p in placed) if (p.Start == i) duck = 1;
            duck = Math.Max(0, duck - 0.45f * dt);
            float bed = 1 - 0.5f * duck, s = 0;
            for (int l = 0; l < layers.Length; l++)
            {
                level[l] += (want[l] * bed - level[l]) * Math.Min(1, 2f * dt);
                s += layers[l][i % loop] * level[l];
            }
            foreach (var p in placed)
            {
                // Played at its pitch: read through the stinger faster or slower.
                float k = (i - p.Start) * p.Pitch;
                var b = stings[(int)p.S];
                if (k < 0 || k >= b.Length - 1) continue;
                int j = (int)k;
                float f = k - j;
                s += (b[j] * (1 - f) + b[j + 1] * f) * MusicBank.StingGains[(int)p.S];
            }
            mix[i] = s;
        }
        float peak = 0, loudest = 0;
        int clipped = 0;
        for (int sec = 0; sec * rate < n; sec++)
        {
            double sum = 0;
            int from = sec * rate, to = Math.Min(n, from + rate);
            for (int i = from; i < to; i++)
            {
                sum += mix[i] * mix[i];
                peak = Math.Max(peak, Math.Abs(mix[i]));
                if (Math.Abs(mix[i]) >= 1f) clipped++;
            }
            loudest = Math.Max(loudest, (float)Math.Sqrt(sum / (to - from)));
        }
        using (var w = new BinaryWriter(File.Create(path)))
        {
            w.Write("RIFF"u8.ToArray());
            w.Write(36 + n * 2);
            w.Write("WAVEfmt "u8.ToArray());
            w.Write(16);
            w.Write((short)1);
            w.Write((short)1);
            w.Write(rate);
            w.Write(rate * 2);
            w.Write((short)2);
            w.Write((short)16);
            w.Write("data"u8.ToArray());
            w.Write(n * 2);
            foreach (float v in mix) w.Write((short)Math.Clamp((int)MathF.Round(v * 32767), short.MinValue, short.MaxValue));
        }
        return string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"Music demo written to {path}: {Seconds:F0} s, peak {peak:F3}, loudest second rms {loudest:F3}, clipped {clipped}");
    }

    private static float Smooth(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }
}
