using System;
using Godot;

namespace Rts.Game.Sound;

/// <summary>
/// The building blocks every sound of the game is made from, in code, at start-up: noise, tones, filters and
/// envelopes written into float buffers of <see cref="Rate"/> samples a second, and those buffers turned into
/// Godot streams. Nothing here is recorded or downloaded, so there are no sound files to license or ship.
/// Only the game's look and feel uses it, never the rules, so <see cref="Random"/> is fine here.
/// </summary>
public static class Synth
{
    /// <summary>Samples a second. Enough for everything up to the crickets' 4.6 kHz chirp.</summary>
    public const int Rate = 22050;

    public static float[] Buffer(float seconds) => new float[Math.Max(1, (int)(seconds * Rate))];

    /// <summary>Seconds of sample <paramref name="i"/>.</summary>
    public static float T(int i) => i / (float)Rate;

    /// <summary>A fast rise over <paramref name="attack"/> seconds, then an exponential fall with time constant <paramref name="decay"/>.</summary>
    public static float Env(float t, float attack, float decay)
    {
        if (t < 0) return 0;
        if (t < attack) return t / attack;
        return MathF.Exp(-(t - attack) / decay);
    }

    /// <summary>Adds a sine tone that glides from <paramref name="f0"/> to <paramref name="f1"/> Hz, starting at <paramref name="start"/>, shaped by <see cref="Env"/>.</summary>
    public static void Tone(float[] b, float start, float f0, float f1, float amp, float attack, float decay, float glide = 0.1f)
    {
        double phase = 0;
        int from = Math.Max(0, (int)(start * Rate));
        int to = Math.Min(b.Length, from + (int)((attack + decay * 7) * Rate));
        for (int i = from; i < to; i++)
        {
            float t = (i - from) / (float)Rate;
            float f = f1 + (f0 - f1) * MathF.Exp(-t / glide);
            phase += 2 * Math.PI * f / Rate;
            b[i] += amp * Env(t, attack, decay) * (float)Math.Sin(phase);
        }
    }

    /// <summary>Adds a sawtooth (rich, buzzy: horns and voices) from <paramref name="f0"/> to <paramref name="f1"/> Hz, held <paramref name="hold"/> seconds.</summary>
    public static void Saw(float[] b, float start, float f0, float f1, float amp, float attack, float hold, float release, float vibrato = 0)
    {
        double phase = 0;
        int from = Math.Max(0, (int)(start * Rate));
        float length = attack + hold + release;
        int to = Math.Min(b.Length, from + (int)(length * Rate));
        for (int i = from; i < to; i++)
        {
            float t = (i - from) / (float)Rate;
            float f = f0 + (f1 - f0) * Math.Min(1, t / length);
            f *= 1 + vibrato * MathF.Sin(2 * MathF.PI * 5.5f * t);
            phase += f / Rate;
            phase -= Math.Floor(phase);
            float env = t < attack ? t / attack : t < attack + hold ? 1 : 1 - (t - attack - hold) / release;
            b[i] += amp * env * (float)(2 * phase - 1);
        }
    }

    /// <summary>White noise, shaped by <see cref="Env"/>, starting at <paramref name="start"/>.</summary>
    public static float[] Noise(Random rng, float seconds, float start, float attack, float decay)
    {
        var b = Buffer(seconds);
        int from = (int)(start * Rate);
        for (int i = Math.Max(0, from); i < b.Length; i++)
            b[i] = (float)(rng.NextDouble() * 2 - 1) * Env((i - from) / (float)Rate, attack, decay);
        return b;
    }

    /// <summary>Brown noise (a random walk, deep and rumbling), not shaped.</summary>
    public static float[] Brown(Random rng, float seconds)
    {
        var b = Buffer(seconds);
        float y = 0;
        for (int i = 0; i < b.Length; i++)
        {
            y = (y + (float)(rng.NextDouble() * 2 - 1) * 0.06f) * 0.995f;
            b[i] = y * 6;
        }
        return b;
    }

    /// <summary>A one-pole low-pass at <paramref name="hz"/>, in place.</summary>
    public static float[] LowPass(float[] b, float hz)
    {
        float a = 1 - MathF.Exp(-2 * MathF.PI * hz / Rate), y = 0;
        for (int i = 0; i < b.Length; i++) b[i] = y += a * (b[i] - y);
        return b;
    }

    /// <summary>A one-pole high-pass at <paramref name="hz"/>, in place.</summary>
    public static float[] HighPass(float[] b, float hz)
    {
        float a = 1 - MathF.Exp(-2 * MathF.PI * hz / Rate), y = 0;
        for (int i = 0; i < b.Length; i++)
        {
            y += a * (b[i] - y);
            b[i] -= y;
        }
        return b;
    }

    /// <summary>A two-pole band-pass round <paramref name="hz"/> (higher <paramref name="q"/>, narrower), in place.</summary>
    public static float[] BandPass(float[] b, float hz, float q)
    {
        // The usual biquad (constant 0 dB peak gain).
        double w = 2 * Math.PI * hz / Rate, alpha = Math.Sin(w) / (2 * q), a0 = 1 + alpha;
        double b0 = alpha / a0, b2 = -alpha / a0, a1 = -2 * Math.Cos(w) / a0, a2 = (1 - alpha) / a0;
        double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
        for (int i = 0; i < b.Length; i++)
        {
            double x = b[i], y = b0 * x + b2 * x2 - a1 * y1 - a2 * y2;
            x2 = x1; x1 = x; y2 = y1; y1 = y;
            b[i] = (float)y;
        }
        return b;
    }

    /// <summary>Adds <paramref name="src"/> times <paramref name="gain"/> into <paramref name="dst"/> from <paramref name="at"/> seconds on.</summary>
    public static void Mix(float[] dst, float[] src, float gain = 1, float at = 0)
    {
        int from = (int)(at * Rate);
        for (int i = 0; i < src.Length && from + i < dst.Length; i++)
            if (from + i >= 0) dst[from + i] += src[i] * gain;
    }

    /// <summary>Multiplies by <see cref="Env"/>, in place.</summary>
    public static float[] Shape(float[] b, float attack, float decay, float start = 0)
    {
        for (int i = 0; i < b.Length; i++) b[i] *= Env(T(i) - start, attack, decay);
        return b;
    }

    /// <summary>A plucked string (Karplus-Strong) at <paramref name="hz"/>, added from <paramref name="start"/>.</summary>
    public static void Pluck(float[] b, Random rng, float start, float hz, float amp, float damping = 0.996f, float seconds = 1e6f)
    {
        int period = Math.Max(2, (int)(Rate / hz));
        var ring = new float[period];
        for (int i = 0; i < period; i++) ring[i] = (float)(rng.NextDouble() * 2 - 1);
        int from = (int)(start * Rate), length = (int)Math.Min(int.MaxValue / 2, seconds * Rate);
        for (int i = 0; from + i < b.Length && i < length; i++)
        {
            int k = i % period;
            float s = ring[k];
            ring[k] = damping * 0.5f * (s + ring[(k + 1) % period]);
            if (from + i >= 0) b[from + i] += amp * s;
        }
    }

    /// <summary>
    /// A struck bell or metal: partials at the given ratios of <paramref name="hz"/>, the higher ones dying sooner.
    /// </summary>
    public static void Bell(float[] b, float start, float hz, float amp, float decay, params float[] ratios)
    {
        for (int k = 0; k < ratios.Length; k++)
            Tone(b, start, hz * ratios[k], hz * ratios[k], amp / (1 + k * 0.7f), 0.002f, decay / (1 + k * 0.6f), 1);
    }

    /// <summary>
    /// A feedback echo in place: each repeat <paramref name="delay"/> seconds after the last, <paramref name="feedback"/>
    /// times as loud, mixed in at <paramref name="mix"/>. A cheap sense of space (a hall, a valley).
    /// </summary>
    public static float[] Echo(float[] b, float delay, float feedback, float mix)
    {
        int d = Math.Max(1, (int)(delay * Rate));
        var wet = new float[b.Length];
        for (int i = d; i < b.Length; i++) wet[i] = (b[i - d] + wet[i - d]) * feedback;
        for (int i = 0; i < b.Length; i++) b[i] += wet[i] * mix / Math.Max(feedback, 0.01f);
        return b;
    }

    /// <summary>
    /// Folds everything past <paramref name="samples"/> back onto the start and cuts it there: notes that ring on past
    /// the end of a loop of music are heard over its start, as they would be the next time round, so it loops without a seam.
    /// </summary>
    public static float[] Wrap(float[] b, int samples)
    {
        var loop = new float[samples];
        for (int i = 0; i < b.Length; i++) loop[i % samples] += b[i];
        return loop;
    }

    /// <summary>Scales so the loudest sample is <paramref name="peak"/>, and (unless it loops) fades the last 10 ms out so nothing clicks.</summary>
    public static float[] Normalize(float[] b, float peak = 0.9f, bool fadeOut = true)
    {
        float max = 1e-6f;
        foreach (float s in b) max = Math.Max(max, Math.Abs(s));
        float g = peak / max;
        int fade = Math.Min(b.Length, Rate / 100);
        for (int i = 0; i < b.Length; i++)
        {
            b[i] *= g;
            int left = b.Length - 1 - i;
            if (fadeOut && left < fade) b[i] *= left / (float)fade;
        }
        return b;
    }

    /// <summary>
    /// Makes a buffer loop without a seam: the last <paramref name="overlap"/> seconds are faded into the start, and cut off.
    /// </summary>
    public static float[] Seamless(float[] b, float overlap)
    {
        int n = (int)(overlap * Rate), keep = b.Length - n;
        var loop = new float[keep];
        Array.Copy(b, loop, keep);
        for (int i = 0; i < n; i++)
        {
            float f = i / (float)n; // the tail fades out as the head fades in
            loop[i] = b[i] * MathF.Sqrt(f) + b[keep + i] * MathF.Sqrt(1 - f);
        }
        return loop;
    }

    /// <summary>The buffer as a 16-bit mono stream; <paramref name="loop"/> plays it round and round.</summary>
    public static AudioStreamWav Stream(float[] b, bool loop = false)
    {
        var data = new byte[b.Length * 2];
        for (int i = 0; i < b.Length; i++)
        {
            short s = (short)Math.Clamp((int)MathF.Round(b[i] * 32767), short.MinValue, short.MaxValue);
            data[2 * i] = (byte)(s & 0xFF);
            data[2 * i + 1] = (byte)((s >> 8) & 0xFF);
        }
        var stream = new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = Rate,
            Stereo = false,
            Data = data,
        };
        if (loop)
        {
            stream.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
            stream.LoopBegin = 0;
            stream.LoopEnd = b.Length;
        }
        return stream;
    }
}
