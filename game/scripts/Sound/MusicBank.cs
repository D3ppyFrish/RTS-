using System;
using Godot;

namespace Rts.Game.Sound;

/// <summary>The layers of the music, played together in step and faded in and out by how fierce things are near the camera.</summary>
public enum MusicLayer
{
    /// <summary>Peace: a soft pad of strings and a lute picking through the chords.</summary>
    Calm,
    /// <summary>Enemies about: a low pulsing bass, a drone and a frame drum.</summary>
    Tension,
    /// <summary>A battle: war drums, brass and driving strings, on top of the tension layer.</summary>
    Battle,
}

/// <summary>
/// The music, made in code like every other sound (see <see cref="Synth"/>): one loop of eight bars at 90 beats a
/// minute in D minor (Dm, Bb, F, C, Dm, Bb, C, A), written three times over as the <see cref="MusicLayer"/>s. All three
/// are the same length to the sample and start together, so they stay in step and any mix of them is one piece of
/// music. <see cref="Sounds"/> fades them by the fighting it hears: calm alone while you build, the tension layer
/// coming in when enemies show up near the camera, the battle layer swelling over it as blows land.
/// </summary>
public static class MusicBank
{
    public const float Bpm = 90;
    public const int Bars = 8;
    /// <summary>Seconds of one beat.</summary>
    public const float Beat = 60f / Bpm;
    /// <summary>Samples in the loop: 8 bars of 4 beats (470,400 at 22,050 a second, 21.3 seconds).</summary>
    public static readonly int LoopSamples = (int)Math.Round(Bars * 4 * Beat * Synth.Rate);

    // Each bar's chord: its root (Hz, the octave below middle C) and whether it is minor.
    private static readonly (float Root, bool Minor)[] Chords =
    {
        (146.83f, true), (116.54f, false), (174.61f, false), (130.81f, false),
        (146.83f, true), (116.54f, false), (130.81f, false), (110.00f, false),
    };

    private static AudioStreamWav[]? _layers;

    /// <summary>Milliseconds the music took to make, for the log.</summary>
    public static double BuildMs { get; private set; }

    /// <summary>The most each layer is played at (linear), by <see cref="MusicLayer"/>.</summary>
    public static readonly float[] Gains = { 0.55f, 0.6f, 0.7f };

    /// <summary>
    /// The loudest sample of each layer as made, and of all three together played at their <see cref="Gains"/> (more
    /// than is ever heard: calm is faded out before the battle layer comes in). For scripted checks: below 1, no clipping.
    /// </summary>
    public static float[] Peaks { get; } = new float[4];

    public static AudioStreamWav Layer(MusicLayer l) => _layers![(int)l];

    private static float[][]? _raw;

    /// <summary>Writes the music (about half a second of work): safe off the main thread. Then <see cref="Finish"/>.</summary>
    public static void Make()
    {
        if (_raw != null) return;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var raw = new float[3][];
        raw[0] = Synth.Normalize(Synth.Wrap(Calm(new Random(9001)), LoopSamples), 0.42f, fadeOut: false);
        raw[1] = Synth.Normalize(Synth.Wrap(Tension(new Random(9002)), LoopSamples), 0.42f, fadeOut: false);
        raw[2] = Synth.Normalize(Synth.Wrap(Battle(new Random(9003)), LoopSamples), 0.5f, fadeOut: false);
        float all = 0;
        for (int i = 0; i < LoopSamples; i++) all = Math.Max(all, Math.Abs(raw[0][i] * Gains[0] + raw[1][i] * Gains[1] + raw[2][i] * Gains[2]));
        for (int l = 0; l < 3; l++)
        {
            float peak = 0;
            foreach (float s in raw[l]) peak = Math.Max(peak, Math.Abs(s));
            Peaks[l] = peak;
        }
        Peaks[3] = all;
        BuildMs = watch.Elapsed.TotalMilliseconds;
        _raw = raw;
    }

    /// <summary>Turns what <see cref="Make"/> wrote into streams, on the main thread.</summary>
    public static void Finish()
    {
        if (_layers != null) return;
        Make();
        _layers = new AudioStreamWav[3];
        for (int l = 0; l < 3; l++) _layers[l] = Synth.Stream(_raw![l], loop: true);
    }

    /// <summary>A loop's buffer with room after it for the last notes to ring on (folded back by <see cref="Synth.Wrap"/>).</summary>
    private static float[] Score() => new float[LoopSamples + 3 * Synth.Rate];

    private static float Bar(int bar) => bar * 4 * Beat;

    private static float Note(float root, int semitones) => root * MathF.Pow(2, semitones / 12f);

    /// <summary>The chord's root, third, fifth and octave, in semitones over the root.</summary>
    private static int[] Tones(bool minor) => new[] { 0, minor ? 3 : 4, 7, 12 };

    private static float[] Calm(Random rng)
    {
        var b = Score();
        var pad = Score();
        for (int bar = 0; bar < Bars; bar++)
        {
            var (root, minor) = Chords[bar];
            float t = Bar(bar), len = 4 * Beat;
            var tones = Tones(minor);
            // Strings: the chord held through the bar, two saws a hair apart for warmth, swelling in and out.
            for (int k = 0; k < 3; k++)
            {
                float f = Note(root, tones[k]);
                Synth.Saw(pad, t, f, f, 0.12f, 0.9f, len - 0.9f, 1.2f);
                Synth.Saw(pad, t, f * 1.004f, f * 1.004f, 0.1f, 0.9f, len - 0.9f, 1.2f);
            }
            Synth.Tone(b, t, root / 2, root / 2, 0.22f, 0.5f, 1.6f, 1); // a soft bass under it
            // A lute picking up through the chord and back.
            int[] pattern = { 0, 2, 1, 3, 2, 1 };
            float[] at = { 0, 1, 1.5f, 2, 3, 3.5f };
            for (int n = 0; n < pattern.Length; n++)
                Synth.Pluck(b, rng, t + at[n] * Beat, Note(root * 2, tones[pattern[n]]), n == 0 ? 0.28f : 0.18f, 0.995f, 1.6f);
        }
        Synth.LowPass(Synth.LowPass(pad, 900), 1100);
        Synth.Mix(b, pad, 1f);
        // A high bell every other bar, like a far chapel.
        for (int bar = 0; bar < Bars; bar += 2) Synth.Bell(b, Bar(bar) + 2 * Beat, Note(Chords[bar].Root * 4, 7), 0.06f, 0.9f, 1f, 2.76f);
        return Synth.Echo(b, Beat / 2, 0.3f, 0.22f);
    }

    private static float[] Tension(Random rng)
    {
        var b = Score();
        var drone = Score();
        float[] accents = { 1f, 0.45f, 0.6f, 0.45f, 0.85f, 0.45f, 0.6f, 0.55f };
        for (int bar = 0; bar < Bars; bar++)
        {
            var (root, minor) = Chords[bar];
            float t = Bar(bar), len = 4 * Beat;
            // A plucked bass on every eighth, pushing.
            for (int e = 0; e < 8; e++)
                Synth.Pluck(b, rng, t + e * Beat / 2, root / 2, 0.38f * accents[e], 0.985f, 0.5f);
            // A low drone on the root and fifth.
            Synth.Saw(drone, t, root / 2, root / 2, 0.16f, 0.3f, len - 0.3f, 0.5f, 0.002f);
            Synth.Saw(drone, t, Note(root / 2, 7), Note(root / 2, 7), 0.1f, 0.3f, len - 0.3f, 0.5f, 0.002f);
            // A frame drum on one and three, a tick on the off-beats.
            for (int beat = 0; beat < 4; beat += 2)
            {
                var drum = Synth.LowPass(Synth.Noise(rng, 0.3f, 0, 0.002f, 0.05f), 300);
                Synth.Tone(drum, 0, 95, 58, 0.9f, 0.002f, 0.09f, 0.03f);
                Synth.Mix(b, drum, beat == 0 ? 0.7f : 0.5f, t + beat * Beat);
            }
            for (int beat = 0; beat < 4; beat++)
                Synth.Mix(b, Synth.HighPass(Synth.Noise(rng, 0.05f, 0, 0.0005f, 0.008f), 5000), 0.12f, t + (beat + 0.5f) * Beat);
        }
        Synth.LowPass(Synth.LowPass(drone, 420), 500);
        Synth.Mix(b, drone, 1f);
        return Synth.Echo(b, Beat * 0.75f, 0.2f, 0.12f);
    }

    private static float[] Battle(Random rng)
    {
        var b = Score();
        var brass = Score();
        var strings = Score();
        for (int bar = 0; bar < Bars; bar++)
        {
            var (root, minor) = Chords[bar];
            float t = Bar(bar);
            var tones = Tones(minor);
            bool fill = bar % 4 == 3;
            // War drums: a big pattern in eighths, with a roll of sixteenths into the next phrase.
            float[] hits = fill ? new[] { 0, 1.5f, 2, 2.5f, 3, 3.25f, 3.5f, 3.75f } : new[] { 0, 0.75f, 1.5f, 2, 3, 3.5f };
            foreach (float h in hits)
            {
                var drum = Synth.LowPass(Synth.Noise(rng, 0.5f, 0, 0.002f, 0.07f), 260);
                Synth.Tone(drum, 0, 78, 40, 1.4f, 0.002f, 0.17f, 0.04f);
                Synth.Mix(b, drum, h == 0 ? 1f : h >= 3.25f ? 0.55f + 0.15f * (h - 3.25f) * 4 : 0.75f, t + h * Beat);
            }
            // A snare on the back-beat.
            for (int beat = 1; beat < 4; beat += 2)
            {
                var snare = Synth.BandPass(Synth.Noise(rng, 0.25f, 0, 0.001f, 0.06f), 1900, 0.9f);
                Synth.Tone(snare, 0, 210, 180, 0.4f, 0.001f, 0.04f, 0.02f);
                Synth.Mix(b, snare, 0.42f, t + beat * Beat);
            }
            // Brass: the chord on the downbeat and a stab on the and of three; a long swell into the A at the end.
            foreach (int k in new[] { 0, 2, 3 })
            {
                float f = Note(root, tones[k]);
                if (bar == Bars - 1) Synth.Saw(brass, t, f, f, 0.2f, 0.6f, 2.2f, 0.6f, 0.004f);
                else
                {
                    Synth.Saw(brass, t, f, f, 0.2f, 0.03f, 0.55f, 0.25f, 0.004f);
                    Synth.Saw(brass, t + 2.5f * Beat, f, f, 0.17f, 0.02f, 0.14f, 0.14f, 0.004f);
                }
            }
            // Strings driving in sixteenths on the root and fifth.
            for (int n = 0; n < 16; n++)
            {
                float f = Note(root, n % 4 == 3 ? 7 : 0);
                Synth.Saw(strings, t + n * Beat / 4, f, f, n % 4 == 0 ? 0.14f : 0.1f, 0.005f, Beat / 4 - 0.04f, 0.03f);
            }
            // A crash at the top of each phrase.
            if (bar % 4 == 0) Synth.Mix(b, Synth.HighPass(Synth.Noise(rng, 1.6f, 0, 0.002f, 0.45f), 3500), 0.22f, t);
        }
        Synth.LowPass(Synth.LowPass(brass, 1500), 1900);
        Synth.LowPass(strings, 1400);
        Synth.Mix(b, brass, 1f);
        Synth.Mix(b, strings, 0.9f);
        return Synth.Echo(b, Beat / 2, 0.2f, 0.12f);
    }
}
