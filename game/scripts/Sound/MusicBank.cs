using System;
using Godot;

namespace Rts.Game.Sound;

/// <summary>The layers of the music, played together in step and faded in and out by how fierce things are near the camera.</summary>
public enum MusicLayer
{
    /// <summary>Peace: a soft pad of strings and a lute picking through the chords, a flute over the second half.</summary>
    Calm,
    /// <summary>Enemies about: a low pulsing bass, a drone and a frame drum.</summary>
    Tension,
    /// <summary>A battle: war drums, brass and driving strings, on top of the tension layer; the horns take up the theme in the second half.</summary>
    Battle,
    /// <summary>The height of a great battle (a boss in the fight, hundreds clashing): a choir, high strings and great drums over the battle layer.</summary>
    Climax,
}

/// <summary>
/// The music's stingers: one-off phrases played over it, in step with its beat and written for the chord of the bar they land in,
/// when something big happens near the camera (see <see cref="Sounds"/>).
/// </summary>
public enum Sting
{
    /// <summary>Two armies come to blows: a great drum hit and a brass stab, as the battle music comes in.</summary>
    Clash,
    /// <summary>A charge is beaten or sounded: a drum roll rising into a horn call.</summary>
    Charge,
    /// <summary>A boss brought down, or an enemy's wall, gate or tower: a gong, a crash of drums and the choir and brass ringing out.</summary>
    Triumph,
    /// <summary>One of your walls, gates or towers comes down: low brass falling and timpani.</summary>
    Dread,
    /// <summary>A faction power lands: a cymbal swell into a choir and brass chord with a boom under it.</summary>
    Power,
    /// <summary>A great fight is over: low strings and a far horn settling as the music eases back.</summary>
    Aftermath,
}

/// <summary>
/// The music, made in code like every other sound (see <see cref="Synth"/>): one loop of sixteen bars at 90 beats a
/// minute in D minor, two phrases of eight (Dm Bb F C Dm Bb C A, then Gm Dm Bb F Gm C Bb A, where the melody comes in),
/// written four times over as the <see cref="MusicLayer"/>s. All four are the same length to the sample and start
/// together, so they stay in step and any mix of them is one piece of music. <see cref="Sounds"/> fades them by the
/// fighting it hears: calm alone while you build, the tension layer coming in when enemies show up near the camera,
/// the battle layer swelling over it as blows land and the climax over that at the height of a great battle; and it
/// plays the <see cref="Sting"/>s over them as big moments land. Everything here is written by the game itself: no
/// recordings or samples from anywhere else.
/// </summary>
public static class MusicBank
{
    public const float Bpm = 90;
    public const int Bars = 16;
    /// <summary>Seconds of one beat.</summary>
    public const float Beat = 60f / Bpm;
    /// <summary>Seconds of one bar.</summary>
    public const float BarSeconds = 4 * Beat;
    /// <summary>Samples in the loop: 16 bars of 4 beats (940,800 at 22,050 a second, 42.7 seconds).</summary>
    public static readonly int LoopSamples = (int)Math.Round(Bars * 4 * Beat * Synth.Rate);

    private const float D = 146.83f, Bb = 116.54f, F = 174.61f, C = 130.81f, A = 110.00f, G = 196.00f;

    // Each bar's chord: its root (Hz, round the octave below middle C) and whether it is minor.
    private static readonly (float Root, bool Minor)[] Chords =
    {
        (D, true), (Bb, false), (F, false), (C, false), (D, true), (Bb, false), (C, false), (A, false),
        (G, true), (D, true), (Bb, false), (F, false), (G, true), (C, false), (Bb, false), (A, false),
    };

    /// <summary>The theme the flute (calm) and the horns (battle) take up in the second phrase: per bar, (beat, semitones over D4, beats long).</summary>
    private static readonly (float At, int Note, float Len)[][] Theme =
    {
        new[] { (0f, 8, 1.5f), (1.5f, 7, 0.5f), (2f, 5, 2f) },              // Gm
        new[] { (0f, 3, 1f), (1f, 7, 1f), (2f, 12, 2f) },                   // Dm
        new[] { (0f, 12, 1.5f), (1.5f, 10, 0.5f), (2f, 8, 2f) },            // Bb
        new[] { (0f, 7, 1f), (1f, 10, 1f), (2f, 7, 2f) },                   // F
        new[] { (0f, 5, 1f), (1f, 8, 1f), (2f, 12, 1.5f), (3.5f, 10, 0.5f) }, // Gm
        new[] { (0f, 14, 2f), (2f, 12, 1f), (3f, 10, 1f) },                 // C
        new[] { (0f, 8, 3f), (3f, 7, 1f) },                                 // Bb
        new[] { (0f, 7, 2f), (2f, 11, 2f) },                                // A
    };

    private static AudioStreamWav[]? _layers;
    private static AudioStreamWav[][]? _stings;

    /// <summary>Milliseconds the music took to make, for the log.</summary>
    public static double BuildMs { get; private set; }

    /// <summary>The most each layer is played at (linear), by <see cref="MusicLayer"/>.</summary>
    public static readonly float[] Gains = { 0.55f, 0.6f, 0.7f, 0.6f };

    /// <summary>How loud each stinger is played (linear), by <see cref="Sting"/>.</summary>
    public static readonly float[] StingGains = { 0.7f, 0.65f, 0.8f, 0.75f, 0.8f, 0.3f };

    /// <summary>
    /// The loudest sample of each layer as made, and (the fifth) of the loudest mix that is ever heard: the layers that
    /// can sound together at their <see cref="Gains"/> (calm and tension; or tension, battle and climax, calm being gone
    /// by then) with the loudest stinger over them at its <see cref="StingGains"/>. For scripted checks: below 1, no clipping.
    /// </summary>
    public static float[] Peaks { get; } = new float[5];

    public static AudioStreamWav Layer(MusicLayer l) => _layers![(int)l];

    /// <summary>The stinger as written for the chord of the bar it lands in (see <see cref="StingChord"/>).</summary>
    public static AudioStreamWav StingOf(Sting s, int bar) => _stings![(int)s][StingChord(bar)];

    /// <summary>Seconds each stinger lasts.</summary>
    public static float StingSeconds(Sting s) => _rawStings![(int)s][0].Length / (float)Synth.Rate;

    /// <summary>The chord of a bar of the loop (for the stingers' key).</summary>
    public static (float Root, bool Minor) ChordAt(int bar) => Chords[((bar % Bars) + Bars) % Bars];

    /// <summary>The root the stingers are written round (D): each chord's root is folded to within half an octave of it.</summary>
    public const float StingRoot = D;

    /// <summary>The loop's chords, each once, in the order they first come: the stingers are written for each of them.</summary>
    private static readonly (float Root, bool Minor)[] StingChords = DistinctChords();

    private static (float Root, bool Minor)[] DistinctChords()
    {
        var list = new System.Collections.Generic.List<(float Root, bool Minor)>();
        foreach (var c in Chords) if (!list.Contains(c)) list.Add(c);
        return list.ToArray();
    }

    /// <summary>Which of the written chords (<see cref="StingChords"/>) a stinger landing in this bar of the loop is played in.</summary>
    public static int StingChord(int bar) => Array.IndexOf(StingChords, ChordAt(bar));

    private static float[][]? _raw;
    private static float[][][]? _rawStings;

    /// <summary>The layers as written (for <see cref="MusicDemo"/>); null until <see cref="Make"/> has run.</summary>
    internal static float[][]? Raw => _raw;
    internal static float[][][]? RawStings => _rawStings;

    /// <summary>Writes the music (about a second of work): safe off the main thread. Then <see cref="Finish"/>.</summary>
    public static void Make()
    {
        if (_raw != null) return;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var raw = new float[4][];
        raw[0] = Synth.Normalize(Synth.Wrap(Calm(new Random(9001)), LoopSamples), 0.42f, fadeOut: false);
        raw[1] = Synth.Normalize(Synth.Wrap(Tension(new Random(9002)), LoopSamples), 0.42f, fadeOut: false);
        raw[2] = Synth.Normalize(Synth.Wrap(Battle(new Random(9003)), LoopSamples), 0.5f, fadeOut: false);
        raw[3] = Synth.Normalize(Synth.Wrap(Climax(new Random(9004)), LoopSamples), 0.4f, fadeOut: false);
        // Each stinger written in every chord of the loop: a chord's third (major or minor) is its own, so a stinger never
        // sounds a major third over a minor chord or the other way round, and it keeps the music's tempo (no resampling).
        var stings = new float[Enum.GetValues<Sting>().Length][][];
        foreach (Sting s in Enum.GetValues<Sting>())
        {
            stings[(int)s] = new float[StingChords.Length][];
            for (int c = 0; c < StingChords.Length; c++)
            {
                var (root, minor) = StingChords[c];
                stings[(int)s][c] = Synth.Normalize(MakeSting(s, new Random(9100 + (int)s), Fold(root), minor), 0.6f);
            }
        }
        for (int l = 0; l < 4; l++)
        {
            float peak = 0;
            foreach (float s in raw[l]) peak = Math.Max(peak, Math.Abs(s));
            Peaks[l] = peak;
        }
        float loudestSting = 0;
        for (int s = 0; s < stings.Length; s++) loudestSting = Math.Max(loudestSting, 0.6f * StingGains[s]);
        float all = 0;
        for (int i = 0; i < LoopSamples; i++)
        {
            float quiet = raw[0][i] * Gains[0] + raw[1][i] * Gains[1];
            float fierce = raw[1][i] * Gains[1] * 0.7f + raw[2][i] * Gains[2] + raw[3][i] * Gains[3];
            all = Math.Max(all, Math.Max(Math.Abs(quiet), Math.Abs(fierce)));
        }
        // A stinger ducks the layers under it (see Sounds.Music) by about half.
        Peaks[4] = all * 0.5f + loudestSting;
        BuildMs = watch.Elapsed.TotalMilliseconds;
        _rawStings = stings;
        _raw = raw;
    }

    /// <summary>Turns what <see cref="Make"/> wrote into streams, on the main thread.</summary>
    public static void Finish()
    {
        if (_layers != null) return;
        Make();
        _layers = new AudioStreamWav[_raw!.Length];
        for (int l = 0; l < _raw.Length; l++) _layers[l] = Synth.Stream(_raw[l], loop: true);
        _stings = new AudioStreamWav[_rawStings!.Length][];
        for (int s = 0; s < _rawStings.Length; s++)
        {
            _stings[s] = new AudioStreamWav[_rawStings[s].Length];
            for (int c = 0; c < _rawStings[s].Length; c++) _stings[s][c] = Synth.Stream(_rawStings[s][c]);
        }
    }

    /// <summary>A loop's buffer with room after it for the last notes to ring on (folded back by <see cref="Synth.Wrap"/>).</summary>
    private static float[] Score() => new float[LoopSamples + 3 * Synth.Rate];

    private static float Bar(int bar) => bar * BarSeconds;

    private static float Note(float root, int semitones) => root * MathF.Pow(2, semitones / 12f);

    /// <summary>The chord's root, third, fifth and octave, in semitones over the root.</summary>
    private static int[] Tones(bool minor) => new[] { 0, minor ? 3 : 4, 7, 12 };

    /// <summary>A soft wind voice: a sine with a breath of noise and a slow vibrato, swelling in.</summary>
    private static void Flute(float[] b, Random rng, float start, float hz, float amp, float seconds)
    {
        int from = (int)(start * Synth.Rate), n = (int)(seconds * Synth.Rate);
        double phase = 0;
        for (int i = 0; i < n && from + i < b.Length; i++)
        {
            float t = i / (float)Synth.Rate;
            float env = Math.Min(1, t / 0.08f) * Math.Min(1, (seconds - t) / 0.15f) * (1 - 0.15f * t / seconds);
            float f = hz * (1 + 0.004f * MathF.Sin(2 * MathF.PI * 5f * t) * Math.Min(1, t / 0.4f));
            phase += 2 * Math.PI * f / Synth.Rate;
            float s = (float)Math.Sin(phase) + 0.18f * (float)Math.Sin(2 * phase) + 0.05f * (float)(rng.NextDouble() * 2 - 1);
            b[from + i] += amp * Math.Max(0, env) * s;
        }
    }

    /// <summary>
    /// A choir singing "ah" on a note: a few saws a hair apart (several voices) with a slow vibrato, written into
    /// <paramref name="b"/> for <see cref="Formants"/> to shape afterwards.
    /// </summary>
    private static void Voices(float[] b, float start, float hz, float amp, float attack, float hold, float release)
    {
        foreach (float detune in new[] { 0.996f, 1f, 1.0045f })
            Synth.Saw(b, start, hz * detune, hz * detune, amp / 3, attack, hold, release, 0.006f);
    }

    /// <summary>Shapes raw voices into "ah": the two formants of the vowel (about 700 and 1150 Hz) and a little air.</summary>
    private static float[] Formants(float[] raw)
    {
        var a = (float[])raw.Clone();
        var e = (float[])raw.Clone();
        Synth.BandPass(a, 720, 1.4f);
        Synth.BandPass(e, 1150, 1.8f);
        Synth.LowPass(raw, 450);
        var b = new float[raw.Length];
        for (int i = 0; i < b.Length; i++) b[i] = a[i] * 1.3f + e[i] * 0.8f + raw[i] * 0.5f;
        return b;
    }

    /// <summary>A big drum: a low boom falling in pitch over a thump of noise.</summary>
    private static float[] Drum(Random rng, float hz, float decay, float seconds = 0.6f)
    {
        var drum = Synth.LowPass(Synth.Noise(rng, seconds, 0, 0.002f, 0.06f), 280);
        Synth.Tone(drum, 0, hz * 1.9f, hz, 1.4f, 0.002f, decay, 0.05f);
        return drum;
    }

    private static float[] Calm(Random rng)
    {
        var b = Score();
        var pad = Score();
        for (int bar = 0; bar < Bars; bar++)
        {
            var (root, minor) = Chords[bar];
            float t = Bar(bar), len = BarSeconds;
            var tones = Tones(minor);
            bool second = bar >= 8;
            // Strings: the chord held through the bar, two saws a hair apart for warmth, swelling in and out.
            for (int k = 0; k < 3; k++)
            {
                float f = Note(root, tones[k]);
                Synth.Saw(pad, t, f, f, 0.12f, 0.9f, len - 0.9f, 1.2f);
                Synth.Saw(pad, t, f * 1.004f, f * 1.004f, 0.1f, 0.9f, len - 0.9f, 1.2f);
            }
            Synth.Tone(b, t, root / 2, root / 2, 0.22f, 0.5f, 1.6f, 1); // a soft bass under it
            // A lute picking up through the chord and back; quieter and sparser under the flute.
            int[] pattern = second ? new[] { 0, 2, 3, 2 } : new[] { 0, 2, 1, 3, 2, 1 };
            float[] at = second ? new[] { 0, 1, 2, 3f } : new[] { 0, 1, 1.5f, 2, 3, 3.5f };
            for (int n = 0; n < pattern.Length; n++)
                Synth.Pluck(b, rng, t + at[n] * Beat, Note(root * 2, tones[pattern[n]]), (n == 0 ? 0.28f : 0.18f) * (second ? 0.8f : 1f), 0.995f, 1.6f);
            // The flute takes up the theme in the second phrase.
            if (second)
                foreach (var (nAt, note, nLen) in Theme[bar - 8])
                    Flute(b, rng, t + nAt * Beat, Note(D * 2, note), 0.16f, nLen * Beat * 0.97f);
        }
        Synth.LowPass(Synth.LowPass(pad, 900), 1100);
        Synth.Mix(b, pad, 1f);
        // A high bell every other bar, like a far chapel.
        for (int bar = 0; bar < 8; bar += 2) Synth.Bell(b, Bar(bar) + 2 * Beat, Note(Chords[bar].Root * 4, 7), 0.06f, 0.9f, 1f, 2.76f);
        return Synth.Echo(b, Beat / 2, 0.3f, 0.22f);
    }

    private static float[] Tension(Random rng)
    {
        var b = Score();
        var drone = Score();
        float[] accents = { 1f, 0.45f, 0.6f, 0.45f, 0.85f, 0.45f, 0.6f, 0.55f };
        float[] dotted = { 0, 0.75f, 1.5f, 2, 2.75f, 3.5f };
        for (int bar = 0; bar < Bars; bar++)
        {
            var (root, _) = Chords[bar];
            float t = Bar(bar), len = BarSeconds;
            bool second = bar >= 8;
            // A plucked bass pushing: on every eighth, then in a dotted gallop in the second phrase.
            if (!second)
                for (int e = 0; e < 8; e++)
                    Synth.Pluck(b, rng, t + e * Beat / 2, root / 2, 0.38f * accents[e], 0.985f, 0.5f);
            else
                for (int e = 0; e < dotted.Length; e++)
                    Synth.Pluck(b, rng, t + dotted[e] * Beat, root / 2, e % 3 == 0 ? 0.4f : 0.28f, 0.985f, 0.5f);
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
            bool fill = bar % 4 == 3, second = bar >= 8;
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
            if (!second)
            {
                // Brass: the chord on the downbeat and a stab on the and of three; a long swell into the A at the end.
                foreach (int k in new[] { 0, 2, 3 })
                {
                    float f = Note(root, tones[k]);
                    if (bar == 7) Synth.Saw(brass, t, f, f, 0.2f, 0.6f, 2.2f, 0.6f, 0.004f);
                    else
                    {
                        Synth.Saw(brass, t, f, f, 0.2f, 0.03f, 0.55f, 0.25f, 0.004f);
                        Synth.Saw(brass, t + 2.5f * Beat, f, f, 0.17f, 0.02f, 0.14f, 0.14f, 0.004f);
                    }
                }
            }
            else
            {
                // The horns take up the theme, in octaves, over a held low chord.
                foreach (var (nAt, note, nLen) in Theme[bar - 8])
                {
                    float f = Note(D, note), held = nLen * Beat;
                    Synth.Saw(brass, t + nAt * Beat, f, f, 0.2f, 0.05f, held - 0.2f, 0.15f, 0.005f);
                    Synth.Saw(brass, t + nAt * Beat, f / 2, f / 2, 0.14f, 0.05f, held - 0.2f, 0.15f, 0.005f);
                }
                foreach (int k in new[] { 0, 2 })
                    Synth.Saw(brass, t, Note(root / 2, tones[k]), Note(root / 2, tones[k]), 0.1f, 0.2f, BarSeconds - 0.5f, 0.3f, 0.003f);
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

    /// <summary>
    /// The height of it, on top of the battle layer: a choir holding the chord, high strings trembling on its third and
    /// fifth, great drums on one and three (rolling into each phrase) and a cymbal swelling into the top of each phrase.
    /// </summary>
    private static float[] Climax(Random rng)
    {
        var b = Score();
        var choir = Score();
        var high = Score();
        for (int bar = 0; bar < Bars; bar++)
        {
            var (root, minor) = Chords[bar];
            float t = Bar(bar);
            var tones = Tones(minor);
            // The choir: root, fifth and the third over the octave, swelling through the bar.
            Voices(choir, t, Note(root, tones[0]), 0.3f, 0.35f, BarSeconds - 0.5f, 0.6f);
            Voices(choir, t, Note(root, tones[2]), 0.26f, 0.35f, BarSeconds - 0.5f, 0.6f);
            Voices(choir, t, Note(root * 2, tones[1]), 0.22f, 0.35f, BarSeconds - 0.5f, 0.6f);
            // High strings in a tremolo of thirty-seconds on the third and the fifth, two octaves up.
            for (int n = 0; n < 32; n++)
            {
                float f = Note(root * 4, tones[n % 2 == 0 ? 1 : 2]);
                Synth.Saw(high, t + n * Beat / 8, f, f, 0.06f + 0.03f * (n / 32f), 0.004f, Beat / 8 - 0.02f, 0.015f);
            }
            // Great drums: deep and long on one and three, a roll into the next phrase.
            bool fill = bar % 4 == 3;
            float[] hits = fill ? new[] { 0, 2, 3, 3.5f, 3.75f } : new[] { 0, 2, 2.5f };
            foreach (float h in hits)
                Synth.Mix(b, Drum(rng, 46, 0.42f, 1.4f), h == 0 ? 1f : h == 2 ? 0.85f : 0.6f, t + h * Beat);
            // A cymbal swelling up into the top of each phrase.
            if (fill)
            {
                var swell = Synth.HighPass(Synth.Noise(rng, BarSeconds, 0, BarSeconds * 0.95f, 0.05f), 4000);
                Synth.Mix(b, swell, 0.3f, t);
            }
        }
        Synth.Mix(b, Formants(choir), 1f);
        Synth.LowPass(Synth.HighPass(high, 700), 3500);
        Synth.Mix(b, high, 0.8f);
        return Synth.Echo(b, Beat * 0.75f, 0.3f, 0.2f);
    }

    /// <summary>
    /// A stinger written on the chord it lands in: <paramref name="root"/> (within half an octave of D) and its third,
    /// minor or major. The drums and the gong are the same in every chord.
    /// </summary>
    private static float[] MakeSting(Sting s, Random rng, float root, bool minor)
    {
        float D = root;
        int third = minor ? 3 : 4;
        switch (s)
        {
            case Sting.Clash:
            {
                var b = Synth.Buffer(3.2f);
                Synth.Mix(b, Drum(rng, 42, 0.5f, 2f), 1f);
                Synth.Mix(b, Synth.HighPass(Synth.Noise(rng, 2.5f, 0, 0.002f, 0.6f), 3000), 0.3f);
                var brass = Synth.Buffer(3.2f);
                foreach (int n in new[] { 0, 7, 12, 19 })
                    Synth.Saw(brass, 0, Note(D / 2, n), Note(D / 2, n), 0.2f, 0.02f, 0.5f, 1.2f, 0.004f);
                Synth.Mix(b, Synth.LowPass(brass, 1600), 1f);
                return Synth.Echo(b, Beat / 2, 0.3f, 0.25f);
            }
            case Sting.Charge:
            {
                var b = Synth.Buffer(3.4f);
                // A roll of the drums rising for a beat and a half.
                for (int k = 0; k < 12; k++)
                    Synth.Mix(b, Drum(rng, 70, 0.08f, 0.3f), 0.25f + 0.05f * k, k * Beat / 8);
                Synth.Mix(b, Drum(rng, 50, 0.4f, 1.4f), 1f, 1.5f * Beat);
                // The horn call: a fifth and up to the octave, held.
                var horn = Synth.Buffer(3.4f);
                float at = 1.5f * Beat;
                Synth.Saw(horn, at, Note(D, 0), Note(D, 0), 0.25f, 0.03f, Beat * 0.4f, 0.08f, 0.004f);
                Synth.Saw(horn, at + Beat * 0.5f, Note(D, 7), Note(D, 7), 0.25f, 0.03f, Beat * 0.4f, 0.08f, 0.004f);
                Synth.Saw(horn, at + Beat, Note(D, 12), Note(D, 12), 0.28f, 0.05f, Beat * 1.5f, 0.6f, 0.006f);
                Synth.Saw(horn, at + Beat, Note(D, 0), Note(D, 0), 0.16f, 0.05f, Beat * 1.5f, 0.6f, 0.006f);
                Synth.Mix(b, Synth.LowPass(horn, 2000), 1f);
                return Synth.Echo(b, Beat / 2, 0.3f, 0.2f);
            }
            case Sting.Triumph:
            {
                var b = Synth.Buffer(6.5f);
                // A gong: inharmonic partials ringing long, over a great drum.
                Synth.Bell(b, 0, 74, 0.5f, 2.6f, 1f, 1.52f, 2.11f, 2.73f, 3.4f, 4.3f);
                Synth.Mix(b, Drum(rng, 40, 0.7f, 2.5f), 1f);
                Synth.Mix(b, Drum(rng, 55, 0.3f, 1f), 0.7f, Beat);
                Synth.Mix(b, Drum(rng, 40, 0.7f, 2.5f), 0.9f, 1.5f * Beat);
                // The choir and brass on the chord, open and bright, swelling in on the drum: its major third high up, or
                // on a minor chord the open fifth and octave (a minor third would not ring out in triumph).
                var choir = Synth.Buffer(6.5f);
                foreach (int n in minor ? new[] { 0, 7, 12, 19 } : new[] { 0, 7, 16, 19 })
                    Voices(choir, 0.05f, Note(D, n), 0.32f, 0.4f, 2.6f, 2.5f);
                Synth.Mix(b, Formants(choir), 1f);
                var brass = Synth.Buffer(6.5f);
                foreach (int n in new[] { -12, 0, 7, 12 })
                    Synth.Saw(brass, 1.5f * Beat, Note(D, n), Note(D, n), 0.16f, 0.1f, 2f, 2f, 0.005f);
                Synth.Mix(b, Synth.LowPass(brass, 1700), 1f);
                return Synth.Echo(b, Beat * 0.75f, 0.35f, 0.3f);
            }
            case Sting.Dread:
            {
                var b = Synth.Buffer(5f);
                // Timpani: three falling strokes.
                for (int k = 0; k < 3; k++) Synth.Mix(b, Drum(rng, 58 - 6 * k, 0.5f, 1.6f), 0.8f + 0.1f * k, k * Beat * 0.5f);
                // Low brass sliding down a semitone into the chord, dark and low.
                var brass = Synth.Buffer(5f);
                foreach (int n in new[] { -12, 0, third, 7 })
                    Synth.Saw(brass, Beat, Note(D, n + 1), Note(D, n), 0.18f, 0.3f, 1.6f, 1.8f, 0.004f);
                Synth.Mix(b, Synth.LowPass(brass, 900), 1f);
                return Synth.Echo(b, Beat, 0.35f, 0.25f);
            }
            case Sting.Power:
            {
                var b = Synth.Buffer(6f);
                // A reversed cymbal swelling up to the landing a beat and a half in, then the boom.
                float land = 1.5f * Beat;
                Synth.Mix(b, Synth.HighPass(Synth.Noise(rng, land + 0.05f, 0, land, 0.03f), 3500), 0.5f);
                Synth.Mix(b, Drum(rng, 36, 0.9f, 3f), 1f, land);
                Synth.Mix(b, Synth.HighPass(Synth.Noise(rng, 3f, 0, 0.002f, 0.8f), 2500), 0.3f, land);
                var choir = Synth.Buffer(6f);
                foreach (int n in new[] { -12, 0, 7, 12, 12 + third })
                    Voices(choir, land, Note(D, n), 0.3f, 0.06f, 1.8f, 2.6f);
                Synth.Mix(b, Formants(choir), 1.1f);
                var brass = Synth.Buffer(6f);
                foreach (int n in new[] { -12, 0, 7 })
                    Synth.Saw(brass, land, Note(D, n), Note(D, n), 0.18f, 0.02f, 1.2f, 1.6f, 0.004f);
                Synth.Mix(b, Synth.LowPass(brass, 1500), 1f);
                return Synth.Echo(b, Beat * 0.75f, 0.35f, 0.3f);
            }
            default: // Aftermath
            {
                var b = Synth.Buffer(9f);
                var pad = Synth.Buffer(9f);
                // Low strings on the open fifth of the chord: no third, as it rings on over the next bars and their chords.
                foreach (int n in new[] { -12, 0, 7, 12 })
                {
                    Synth.Saw(pad, 0, Note(D, n), Note(D, n), 0.13f, 1.6f, 2.8f, 3.5f);
                    Synth.Saw(pad, 0, Note(D, n) * 1.004f, Note(D, n) * 1.004f, 0.1f, 1.6f, 2.8f, 3.5f);
                }
                Synth.LowPass(Synth.LowPass(pad, 700), 900);
                Synth.Mix(b, pad, 1f);
                // A far horn: the fifth falling to the root.
                var horn = Synth.Buffer(9f);
                Synth.Saw(horn, 2 * Beat, Note(D, 7), Note(D, 7), 0.14f, 0.4f, Beat * 1.5f, 0.6f, 0.004f);
                Synth.Saw(horn, 4 * Beat, Note(D, 0), Note(D, 0), 0.14f, 0.4f, Beat * 3f, 2f, 0.004f);
                Synth.Mix(b, Synth.LowPass(horn, 1100), 0.8f);
                return Synth.Echo(b, Beat, 0.4f, 0.3f);
            }
        }
    }

    /// <summary>A chord's root folded to within half an octave of D (<see cref="StingRoot"/>), where the stingers are written.</summary>
    private static float Fold(float root)
    {
        float r = root / StingRoot;
        while (r > 1.42f) r /= 2;
        while (r < 0.71f) r *= 2;
        return StingRoot * r;
    }
}
