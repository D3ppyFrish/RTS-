using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game.Sound;

/// <summary>Every sound the game plays (see <see cref="SoundBank"/> for how each is made).</summary>
public enum Sfx
{
    // In the world, heard from where they happen.
    SwordClash,
    SpearThrust,
    Crush,
    ShieldBlock,
    BowRelease,
    ArrowHit,
    MagicBolt,
    Blast,
    StoneDrop,
    Death,
    Chop,
    Pick,
    Dig,
    Hammer,
    TreeFall,
    Rumble,
    Splash,
    Thunder,
    // Alerts, heard wherever the camera is.
    Built,
    Researched,
    Trained,
    Alarm,
    Doom,
    Fanfare,
    // In the world again (after the rest, so their takes stay as they were made): a healer's heal, where the healed stands.
    Heal,
}

/// <summary>The loops under everything, louder or quieter with the time of day, the weather and the camera (see <see cref="Sounds"/>).</summary>
public enum Loop
{
    Wind,
    Birds,
    Crickets,
    Rain,
    Fire,
    Battle,
}

/// <summary>
/// The game's sounds, made in code the first time a match starts (a fraction of a second) and kept for later
/// matches: a few takes of each effect, so a hundred blows do not sound like one, and a loop of each kind of
/// ambience. Every effect is shaped to sound like what it is in a few strokes (a clang of bright partials for
/// blades, a band of noise and a low knock for an axe in wood, a falling saw tone for a groan) rather than
/// a recording. Levels and timbres are first guesses for playtesting.
/// </summary>
public static class SoundBank
{
    /// <summary>Takes of each effect.</summary>
    public const int Takes = 4;

    private static Dictionary<Sfx, AudioStreamWav[]>? _effects;
    private static Dictionary<Loop, AudioStreamWav>? _loops;

    /// <summary>Milliseconds the bank took to make, for the log.</summary>
    public static double BuildMs { get; private set; }

    public static bool Ready => _effects != null;

    public static void Build()
    {
        if (_effects != null) return;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        _effects = new Dictionary<Sfx, AudioStreamWav[]>();
        foreach (Sfx s in Enum.GetValues<Sfx>())
        {
            var takes = new AudioStreamWav[Takes];
            for (int k = 0; k < Takes; k++)
            {
                var rng = new Random((int)s * 7919 + k * 104729 + 17);
                takes[k] = Synth.Stream(Synth.Normalize(Make(s, rng, k), Peak(s)));
            }
            _effects[s] = takes;
        }
        _loops = new Dictionary<Loop, AudioStreamWav>();
        foreach (Loop l in Enum.GetValues<Loop>())
            _loops[l] = Synth.Stream(Synth.Normalize(Synth.Seamless(MakeLoop(l, new Random(1000 + (int)l)), 0.5f), 0.7f, fadeOut: false), loop: true);
        BuildMs = watch.Elapsed.TotalMilliseconds;
    }

    public static AudioStreamWav Effect(Sfx s, int take) => _effects![s][take % Takes];

    public static AudioStreamWav LoopOf(Loop l) => _loops![l];

    /// <summary>The loudest each effect is made, so a small tick does not ring as loud as a blast.</summary>
    private static float Peak(Sfx s) => s switch
    {
        Sfx.Chop or Sfx.Pick or Sfx.Dig or Sfx.Hammer => 0.55f,
        Sfx.ArrowHit or Sfx.BowRelease => 0.6f,
        Sfx.Death => 0.6f,
        Sfx.Heal => 0.5f,
        Sfx.Trained => 0.5f,
        Sfx.Built or Sfx.Researched => 0.55f,
        Sfx.Alarm or Sfx.Doom or Sfx.Fanfare => 0.6f,
        _ => 0.85f,
    };

    private static float[] Make(Sfx s, Random rng, int take)
    {
        float v = 1 + (take - 1.5f) * 0.05f; // each take a little higher or lower
        switch (s)
        {
            case Sfx.SwordClash:
            {
                // Steel on steel: a sharp scrape of noise and inharmonic partials ringing on a moment.
                var b = Synth.BandPass(Synth.Noise(rng, 0.4f, 0, 0.001f, 0.012f), 3200 * v, 1.2f);
                Synth.Bell(b, 0, 1180 * v * (0.95f + 0.1f * (float)rng.NextDouble()), 0.35f, 0.09f, 1f, 1.48f, 2.31f, 3.17f, 4.02f);
                return b;
            }
            case Sfx.SpearThrust:
            {
                // A quick swish and a dull stab.
                var b = Synth.Noise(rng, 0.25f, 0, 0.03f, 0.04f);
                Synth.BandPass(b, 1100 * v, 0.8f);
                Synth.Tone(b, 0.035f, 190 * v, 110 * v, 0.8f, 0.002f, 0.04f, 0.03f);
                return b;
            }
            case Sfx.Crush:
            {
                // A club, a hammer or a claw: a heavy low thud.
                var b = Synth.LowPass(Synth.Noise(rng, 0.3f, 0, 0.002f, 0.05f), 500);
                Synth.Tone(b, 0, 120 * v, 55 * v, 1.2f, 0.002f, 0.07f, 0.04f);
                return b;
            }
            case Sfx.ShieldBlock:
            {
                // Wood and iron: a hollow knock with a little ring.
                var b = Synth.BandPass(Synth.Noise(rng, 0.25f, 0, 0.001f, 0.025f), 520 * v, 3f);
                Synth.Tone(b, 0, 230 * v, 200 * v, 0.6f, 0.001f, 0.06f, 0.05f);
                Synth.Bell(b, 0, 1900 * v, 0.12f, 0.05f, 1f, 1.6f);
                return b;
            }
            case Sfx.BowRelease:
            {
                // The string's twang, then the arrow's hiss leaving.
                var b = Synth.Buffer(0.32f);
                Synth.Tone(b, 0, 210 * v, 160 * v, 0.6f, 0.001f, 0.06f, 0.02f);
                var hiss = Synth.BandPass(Synth.Noise(rng, 0.32f, 0.015f, 0.04f, 0.06f), 2600 * v, 1.5f);
                Synth.Mix(b, hiss, 0.8f);
                return b;
            }
            case Sfx.ArrowHit:
            {
                var b = Synth.BandPass(Synth.Noise(rng, 0.14f, 0, 0.001f, 0.012f), 1500 * v, 2f);
                Synth.Tone(b, 0, 340 * v, 260 * v, 0.6f, 0.001f, 0.03f, 0.02f);
                return b;
            }
            case Sfx.MagicBolt:
            {
                // A falling, shimmering zap.
                var b = Synth.Buffer(0.4f);
                Synth.Tone(b, 0, 1400 * v, 320 * v, 0.5f, 0.005f, 0.12f, 0.08f);
                Synth.Tone(b, 0, 2100 * v, 480 * v, 0.3f, 0.005f, 0.1f, 0.08f);
                Synth.Mix(b, Synth.HighPass(Synth.Noise(rng, 0.4f, 0, 0.005f, 0.08f), 3000), 0.25f);
                return b;
            }
            case Sfx.Blast:
            {
                // A boom: a crack, then a deep roll of low noise.
                var b = Synth.LowPass(Synth.Noise(rng, 1.1f, 0, 0.003f, 0.3f), 450 * v);
                Synth.Tone(b, 0, 90 * v, 38 * v, 1.4f, 0.004f, 0.28f, 0.1f);
                Synth.Mix(b, Synth.HighPass(Synth.Noise(rng, 0.1f, 0, 0.001f, 0.015f), 1500), 0.6f);
                return b;
            }
            case Sfx.StoneDrop:
            {
                var b = Synth.LowPass(Synth.Noise(rng, 0.5f, 0, 0.002f, 0.09f), 700);
                Synth.Tone(b, 0, 95 * v, 50 * v, 1f, 0.002f, 0.1f, 0.05f);
                // Grit scattering after.
                Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.4f, 0.05f, 0.01f, 0.08f), 2200, 1f), 0.3f);
                return b;
            }
            case Sfx.Death:
            {
                // A short groan falling away, and the body hitting the ground.
                var voice = Synth.Buffer(0.55f);
                float pitch = (115 + 40 * (float)rng.NextDouble()) * v;
                Synth.Saw(voice, 0, pitch, pitch * 0.62f, 0.6f, 0.03f, 0.12f, 0.18f, 0.02f);
                var a = (float[])voice.Clone();
                Synth.BandPass(voice, 650 * v, 4f);
                Synth.BandPass(a, 1150 * v, 5f);
                var b = Synth.Buffer(0.55f);
                Synth.Mix(b, voice, 1f);
                Synth.Mix(b, a, 0.6f);
                var thud = Synth.LowPass(Synth.Noise(rng, 0.3f, 0, 0.002f, 0.05f), 400);
                Synth.Tone(thud, 0, 85, 50, 1f, 0.002f, 0.05f, 0.03f);
                Synth.Mix(b, thud, 0.9f, 0.3f);
                return b;
            }
            case Sfx.Chop:
            {
                // An axe biting into wood: a knock with a woody body.
                var b = Synth.BandPass(Synth.Noise(rng, 0.18f, 0, 0.001f, 0.018f), 950 * v, 2.5f);
                Synth.Tone(b, 0, 420 * v, 360 * v, 0.7f, 0.001f, 0.035f, 0.02f);
                Synth.Tone(b, 0, 760 * v, 700 * v, 0.3f, 0.001f, 0.02f, 0.02f);
                return b;
            }
            case Sfx.Pick:
            {
                // A pick on stone: a bright tink and some grit.
                var b = Synth.BandPass(Synth.Noise(rng, 0.18f, 0, 0.001f, 0.008f), 3600 * v, 2f);
                Synth.Bell(b, 0, 2500 * v, 0.35f, 0.035f, 1f, 1.52f);
                Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.18f, 0.01f, 0.004f, 0.03f), 1800, 1f), 0.3f);
                return b;
            }
            case Sfx.Dig:
            {
                // A spade into earth: a soft crunching scoop.
                var b = Synth.Noise(rng, 0.28f, 0, 0.012f, 0.06f);
                for (int i = 0; i < b.Length; i++) b[i] *= 0.4f + 0.6f * (float)rng.NextDouble(); // grains of soil
                Synth.LowPass(b, 1300 * v);
                Synth.Tone(b, 0, 140 * v, 90 * v, 0.3f, 0.005f, 0.04f, 0.03f);
                return b;
            }
            case Sfx.Hammer:
            {
                // A hammer on a nail and a plank.
                var b = Synth.BandPass(Synth.Noise(rng, 0.18f, 0, 0.001f, 0.012f), 1500 * v, 2f);
                Synth.Tone(b, 0, 560 * v, 520 * v, 0.6f, 0.001f, 0.03f, 0.02f);
                Synth.Bell(b, 0, 3100 * v, 0.12f, 0.05f, 1f);
                return b;
            }
            case Sfx.TreeFall:
            {
                // Branches crashing down and the trunk's thump.
                var b = Synth.LowPass(Synth.Noise(rng, 1.4f, 0, 0.02f, 0.35f), 1100 * v);
                for (int k = 0; k < 40; k++) // snapping twigs
                {
                    float at = 0.03f + 0.6f * (float)rng.NextDouble();
                    var snap = Synth.BandPass(Synth.Noise(rng, 0.05f, 0, 0.0005f, 0.006f), 1200 + 2500 * (float)rng.NextDouble(), 2f);
                    Synth.Mix(b, snap, 0.5f * (1 - at), at);
                }
                Synth.Tone(b, 0.02f, 70 * v, 40 * v, 1.2f, 0.004f, 0.15f, 0.06f);
                return b;
            }
            case Sfx.Rumble:
            {
                var b = Synth.Shape(Synth.LowPass(Synth.Brown(rng, 1.8f), 220 * v), 0.06f, 0.55f);
                Synth.Tone(b, 0, 60 * v, 35 * v, 0.4f, 0.02f, 0.4f, 0.2f);
                return b;
            }
            case Sfx.Splash:
            {
                var b = Synth.HighPass(Synth.Noise(rng, 0.8f, 0, 0.004f, 0.18f), 600);
                for (int k = 0; k < 6; k++) // bubbles
                {
                    float at = 0.08f + 0.4f * (float)rng.NextDouble(), f = 380 + 500 * (float)rng.NextDouble();
                    Synth.Tone(b, at, f, f * 1.8f, 0.15f, 0.002f, 0.03f, 0.03f);
                }
                return b;
            }
            case Sfx.Thunder:
            {
                var b = Synth.Shape(Synth.LowPass(Synth.Brown(rng, 3.2f), 180), 0.15f, 0.9f, 0.05f);
                Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 0.6f, 0, 0.002f, 0.12f), 1800), 0.7f); // the crack
                return b;
            }
            case Sfx.Built:
            {
                // Two bell notes rising.
                var b = Synth.Buffer(1.3f);
                Synth.Bell(b, 0, 659.3f, 0.5f, 0.45f, 1f, 2.76f, 5.4f);
                Synth.Bell(b, 0.16f, 880f, 0.5f, 0.6f, 1f, 2.76f, 5.4f);
                return b;
            }
            case Sfx.Researched:
            {
                var b = Synth.Buffer(1.5f);
                float[] notes = { 523.3f, 659.3f, 784f, 1046.5f };
                for (int k = 0; k < notes.Length; k++) Synth.Bell(b, k * 0.11f, notes[k], 0.4f, 0.5f, 1f, 2.76f);
                return b;
            }
            case Sfx.Heal:
            {
                // A soft chime rising a fifth, with a breath of air under it.
                var b = Synth.Buffer(0.9f);
                Synth.Bell(b, 0, 784f * v, 0.3f, 0.45f, 1f, 2f);
                Synth.Bell(b, 0.09f, 1174.7f * v, 0.26f, 0.55f, 1f, 2f, 3f);
                Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.5f, 0, 0.12f, 0.3f), 2400 * v, 1.5f), 0.08f);
                return b;
            }
            case Sfx.Trained:
            {
                var b = Synth.Buffer(0.6f);
                Synth.Pluck(b, rng, 0, 392f, 0.6f, 0.993f);
                Synth.Pluck(b, rng, 0.07f, 587.3f, 0.5f, 0.993f);
                return b;
            }
            case Sfx.Alarm:
            {
                // A war horn blown twice: the town is under attack.
                var b = Synth.Buffer(1.35f);
                Synth.Saw(b, 0, 146.8f, 146.8f, 0.5f, 0.06f, 0.3f, 0.12f, 0.004f);
                Synth.Saw(b, 0.55f, 146.8f, 138f, 0.5f, 0.06f, 0.5f, 0.2f, 0.004f);
                Synth.Saw(b, 0, 220f, 220f, 0.2f, 0.06f, 0.3f, 0.12f, 0.004f);
                Synth.Saw(b, 0.55f, 220f, 207f, 0.2f, 0.06f, 0.5f, 0.2f, 0.004f);
                return Synth.LowPass(Synth.LowPass(b, 1100), 1500);
            }
            case Sfx.Doom:
            {
                // A low horn falling: something of yours is lost.
                var b = Synth.Buffer(2.1f);
                Synth.Saw(b, 0, 110f, 98f, 0.5f, 0.1f, 0.9f, 0.8f, 0.003f);
                Synth.Saw(b, 0, 130.8f, 116.5f, 0.35f, 0.1f, 0.9f, 0.8f, 0.003f);
                return Synth.LowPass(Synth.LowPass(b, 700), 900);
            }
            case Sfx.Fanfare:
            {
                // A horn rising through a triad: a victory.
                var b = Synth.Buffer(1.4f);
                float[] notes = { 196f, 246.9f, 293.7f };
                for (int k = 0; k < notes.Length; k++) Synth.Saw(b, k * 0.16f, notes[k], notes[k], 0.35f, 0.03f, k == 2 ? 0.6f : 0.1f, 0.12f, 0.004f);
                return Synth.LowPass(Synth.LowPass(b, 1600), 2200);
            }
        }
        return Synth.Buffer(0.1f);
    }

    private static float[] MakeLoop(Loop l, Random rng)
    {
        const float seconds = 8.5f;
        switch (l)
        {
            case Loop.Wind:
            {
                // Brown noise swelling and falling in slow gusts, a faint whistle on top.
                var b = Synth.LowPass(Synth.Brown(rng, seconds), 500);
                var whistle = Synth.BandPass(Synth.Noise(rng, seconds, 0, 0.001f, 1e6f), 700, 6f);
                for (int i = 0; i < b.Length; i++)
                {
                    float t = Synth.T(i), gust = 0.55f + 0.3f * MathF.Sin(2 * MathF.PI * t / 4.25f) + 0.15f * MathF.Sin(2 * MathF.PI * t / 1.7f + 1);
                    b[i] = (b[i] + whistle[i] * 0.5f * gust) * gust;
                }
                return b;
            }
            case Loop.Birds:
            {
                // Phrases of chirps here and there, from a few different birds.
                var b = Synth.Buffer(seconds);
                float at = 0.2f;
                while (at < seconds - 1)
                {
                    float f = 2600 + 2200 * (float)rng.NextDouble(), gain = 0.3f + 0.5f * (float)rng.NextDouble();
                    int notes = 2 + rng.Next(5);
                    for (int k = 0; k < notes; k++)
                    {
                        float len = 0.04f + 0.07f * (float)rng.NextDouble();
                        Synth.Tone(b, at, f * (1.15f + 0.2f * (float)rng.NextDouble()), f, gain, 0.008f, len / 3, len / 2);
                        at += len + 0.03f + 0.05f * (float)rng.NextDouble();
                    }
                    at += 0.4f + 1.4f * (float)rng.NextDouble();
                }
                return b;
            }
            case Loop.Crickets:
            {
                // A few crickets, each chirping in trains of pulses at its own pitch and pace.
                var b = Synth.Buffer(seconds);
                for (int c = 0; c < 4; c++)
                {
                    float f = 4200 + 700 * (float)rng.NextDouble(), every = 0.45f + 0.4f * (float)rng.NextDouble();
                    float gain = 0.25f + 0.25f * (float)rng.NextDouble();
                    for (float at = (float)rng.NextDouble() * every; at < seconds - 0.3f; at += every * (0.9f + 0.2f * (float)rng.NextDouble()))
                        for (int p = 0; p < 3; p++)
                            Synth.Tone(b, at + p * 0.045f, f, f, gain, 0.004f, 0.008f, 1);
                }
                return b;
            }
            case Loop.Rain:
            {
                // A steady hiss with drops pattering through it.
                var b = Synth.HighPass(Synth.LowPass(Synth.Noise(rng, seconds, 0, 0.001f, 1e6f), 5000), 700);
                for (int i = 0; i < b.Length; i++) b[i] *= 0.5f;
                for (int k = 0; k < 700; k++)
                {
                    float at = (float)rng.NextDouble() * (seconds - 0.05f);
                    var drop = Synth.BandPass(Synth.Noise(rng, 0.03f, 0, 0.0005f, 0.004f), 1500 + 3500 * (float)rng.NextDouble(), 3f);
                    Synth.Mix(b, drop, 0.6f + 0.8f * (float)rng.NextDouble(), at);
                }
                return b;
            }
            case Loop.Fire:
            {
                // A low roar of flame and the crackle and pop of burning wood.
                var b = Synth.LowPass(Synth.Brown(rng, seconds), 300);
                for (int i = 0; i < b.Length; i++) b[i] *= 0.6f;
                for (int k = 0; k < 260; k++)
                {
                    float at = (float)rng.NextDouble() * (seconds - 0.05f);
                    var pop = Synth.BandPass(Synth.Noise(rng, 0.04f, 0, 0.0003f, 0.003f + 0.006f * (float)rng.NextDouble()), 900 + 3000 * (float)rng.NextDouble(), 1.5f);
                    Synth.Mix(b, pop, 0.4f + 1.4f * (float)rng.NextDouble() * (float)rng.NextDouble(), at);
                }
                return b;
            }
            case Loop.Battle:
            {
                // The din of a big fight further off: many blades and thuds at once, under a low murmur of voices.
                var b = Synth.LowPass(Synth.Brown(rng, seconds), 400);
                for (int i = 0; i < b.Length; i++) b[i] *= 0.5f;
                for (int k = 0; k < 140; k++)
                {
                    float at = (float)rng.NextDouble() * (seconds - 0.5f);
                    var hit = Make(k % 3 == 0 ? Sfx.Crush : k % 3 == 1 ? Sfx.SwordClash : Sfx.ShieldBlock, rng, k % Takes);
                    Synth.Normalize(hit, 1);
                    Synth.LowPass(hit, 2500); // a little off, so a little dulled
                    Synth.Mix(b, hit, 0.15f + 0.3f * (float)rng.NextDouble(), at);
                }
                for (int k = 0; k < 18; k++) // shouts
                {
                    float at = (float)rng.NextDouble() * (seconds - 0.8f), p = 120 + 90 * (float)rng.NextDouble();
                    var shout = Synth.Buffer(0.7f);
                    Synth.Saw(shout, 0, p, p * (0.8f + 0.3f * (float)rng.NextDouble()), 0.3f, 0.05f, 0.25f, 0.25f, 0.02f);
                    Synth.BandPass(shout, 700 + 300 * (float)rng.NextDouble(), 3f);
                    Synth.Mix(b, shout, 0.5f, at);
                }
                return b;
            }
        }
        return Synth.Buffer(1);
    }
}
