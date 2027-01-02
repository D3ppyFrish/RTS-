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
    // Blows and arrows on a unit, by weapon and by the armour where they land (issue: battles sound great): steel
    // rings on plate, chinks on mail and leather, and thuds into flesh and hide.
    SlashPlate,
    SlashMail,
    SlashFlesh,
    StabPlate,
    StabMail,
    StabFlesh,
    CrushPlate,
    CrushMail,
    CrushFlesh,
    ArrowPlate,
    ArrowMail,
    ArrowFlesh,
    /// <summary>Laid under a blow that takes a big share of its target's life: a deep body thump.</summary>
    HeavyImpact,
    /// <summary>A hero's finishing blow: a rushing swing and a crushing, ringing impact.</summary>
    Finisher,
    /// <summary>A boss gathering itself for a move: a growl and a rising drone, until it lands.</summary>
    BossWindup,
    /// <summary>A boss's move landing: a ground-shaking slam.</summary>
    BossSlam,
    /// <summary>Lightning running through water: a crackling zap.</summary>
    Conduct,
    /// <summary>Water freezing fast round a unit, or an ice bridge frozen: a glassy creak.</summary>
    Freeze,
    /// <summary>Ice shattered by a heavy blow.</summary>
    Shatter,
    /// <summary>Fire melting ice: a hiss of steam.</summary>
    Melt,
    /// <summary>A lightning mage's blast leaving: a sharp electric crack.</summary>
    Zap,
    /// <summary>An earth wall rising or a chasm opening: grinding stone.</summary>
    SpellEarth,
    /// <summary>Ground flooded by a spell: a surge of water.</summary>
    SpellWater,
    /// <summary>A sleep spell: a soft descending shimmer.</summary>
    SpellSleep,
    /// <summary>A pall of darkness: a deep breathy whoosh.</summary>
    SpellDark,
    /// <summary>A smoke pot bursting.</summary>
    SmokePuff,
    /// <summary>A ward rune carved: a struck chime with a hum.</summary>
    Ward,
    // Alerts again.
    /// <summary>An ambush sprung, on you or by you: a sharp drum hit and a clashing brass stab.</summary>
    Ambush,
    /// <summary>One of yours promoted or a hero levelled: a bright rising arpeggio.</summary>
    Promoted,
    // Ground that magic moves, going back as it was (see SpellRenderer): an earth wall coming down, a chasm heaving shut.
    EarthCrumble,
    EarthHeave,
    /// <summary>An ice bridge breaking up as it thaws: a crack through it, glassy knocks, and the floes going under.</summary>
    IceBreak,
    /// <summary>A flood draining away: a wash thinning out, gurgles and a last suck.</summary>
    Drain,
    /// <summary>A tree springing up: the earth breaking, wood creaking as it stretches, leaves opening with a rush.</summary>
    Grow,
    // Buildings coming down (see CombatRenderer.Collapse.cs for what is seen of it).
    /// <summary>Timber coming down: beams cracking through, boards clattering onto one another, a low thump under it.</summary>
    TimberCrash,
    /// <summary>Stonework coming down: a deep knock, and stones tumbling over one another after it.</summary>
    MasonryCrash,
    /// <summary>A building giving way: its timbers creaking under the strain and cracking one after another, faster and faster.</summary>
    Groan,
    /// <summary>A tower hitting the ground whole, or a building flattened: a huge boom that rolls on, and stones spilling long after.</summary>
    TowerFall,
    /// <summary>Fire taking hold of a whole building: a rush of flame with a crackle in it.</summary>
    Whoosh,
    // Soldiers teaming up on combo moves (CombatSystem.Combos.cs), each heard where it happens.
    /// <summary>A shot caught on a cover's shield: it whistles in and rings off the boss.</summary>
    ComboCover,
    /// <summary>A rider's charge taken on a spear: the shaft's crack, the thump of the horse brought up short, a ring of steel.</summary>
    ComboCheck,
    /// <summary>The counter-charge: a short rising horn call.</summary>
    ComboHorn,
    /// <summary>A pincer snapping shut: two quick rings of steel, the second higher.</summary>
    ComboPincer,
    /// <summary>An army calling for help: a far horn sounding a long note three times, each falling at its end.</summary>
    HelpHorn,
    /// <summary>An enemy's horn sounding for help: lower and rougher than one's own, two long blasts, the second rising.</summary>
    EnemyHorn,
    /// <summary>A leg pushed through water: a soft slosh.</summary>
    Wade,
    // The rockmaws and the ground they go through (MonsterSystem.Burrows.cs).
    /// <summary>One digging itself in: claws raking earth and stones, and the dirt landing behind it.</summary>
    MawDig,
    /// <summary>One going by under the turf: the ground grumbling, its plates grinding on stones, grass tearing.</summary>
    MawChurn,
    /// <summary>One bursting up out of the ground: a boom, clods raining down, and the roar out of its rings of teeth.</summary>
    MawBurst,
    // The oozes (CombatSystem.Oozes.cs).
    /// <summary>One creeping along: a soft, sticky squelch.</summary>
    OozeCreep,
    /// <summary>An arm of slime coming down on someone: a wet smack.</summary>
    OozeSlap,
    /// <summary>A lizard's tail torn off, and slapping about on the ground.</summary>
    TailTear,
    /// <summary>One closing over whoever it swallows: a long sucking gulp.</summary>
    OozeGulp,
    /// <summary>One cut to pieces: jelly tearing wetly in two, and the bits of it slapping down.</summary>
    OozeSplit,
    /// <summary>One burning away: a hiss, bubbling hard and then drying to a crackle.</summary>
    OozeBoil,
    /// <summary>One that has digested whoever it had: a deep wet belch.</summary>
    OozeBelch,
    // Big moments (issue: battles sound epic), heard where they happen.
    /// <summary>A faction power coming down: a choir of air and a rising tone, stretched to its landing.</summary>
    PowerRise,
    /// <summary>A faction power landing: a huge boom, a crack and a shimmer ringing out.</summary>
    PowerLand,
    /// <summary>A boss struck its death blow: a great roar falling away.</summary>
    BossDeath,
    /// <summary>A boss's body hitting the ground: the deepest thud there is, and the ground shaking under it.</summary>
    BossThud,
    /// <summary>A charge: many voices raising a war cry together.</summary>
    WarCry,
    /// <summary>One knocked off its feet hitting the ground, the breath going out of it.</summary>
    BodyFall,
    /// <summary>The same for one in plate or mail: its armour and what it carries clattering down with it.</summary>
    ArmourFall,
    /// <summary>One whose nerve has gone crying out as it breaks and runs.</summary>
    PanicCry,
    /// <summary>A web wrapping round someone: a wet slap and threads twanging as they draw tight.</summary>
    WebCatch,
    /// <summary>Roots breaking out of the ground and creaking tight round a pair of legs.</summary>
    RootGrip,
    /// <summary>Someone tearing loose of a web or of roots: a rip and the last of it snapping.</summary>
    TearFree,
    /// <summary>One of the hive bursting up out of the ground: the turf thrown up, clods coming down, a chitter.</summary>
    HiveBurst,
    /// <summary>An old shell splitting down the back: dry cracks one after another, and something wet working inside it.</summary>
    ShellSplit,
    /// <summary>Someone catching fire: a soft rush as the flames take hold, and the first crackle of them.</summary>
    CatchFire,
    /// <summary>A pick under the ground, heard through earth: a dull knock, a scrape of spoil and a trickle of loose soil.</summary>
    MineDig,
    /// <summary>A mine's props burning under a wall: a low roar of fire in the dark, timber popping and creaking under the load.</summary>
    PropsBurn,
    /// <summary>The wind knocked half out of someone, thrown off balance: a grunt, cut short.</summary>
    Grunt,
    /// <summary>Someone sick: two or three wet coughs.</summary>
    Cough,
    // Work with the right tool for it (DetailedUnits.Trades.cs).
    /// <summary>A stroke of a saw through a log: a rasp out, and a shorter one back.</summary>
    Saw,
    /// <summary>A scythe through the straw: a long dry swish.</summary>
    Scythe,
    /// <summary>A hand in a bush, or a brush at a wall: leaves rustling.</summary>
    Rustle,
    /// <summary>A mallet on a chisel: a dull knock and a small bright ring of the iron.</summary>
    Chisel,
    /// <summary>A crowbar at a joint: wood creaking, then giving with a crack.</summary>
    Pry,
}

/// <summary>The weapons a hit on a unit is heard by (an arrow or bolt counts on its own).</summary>
public enum HitWeapon
{
    Slash,
    Stab,
    Crush,
    Arrow,
}

/// <summary>How a hit on a unit sounds where it lands: by its armour there.</summary>
public enum ArmourSound
{
    Plate,
    Mail,
    Flesh,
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
    /// <summary>The bustle of your town round the camera: folk talking, a far hammer, a cart, a dog.</summary>
    Town,
    /// <summary>The roar of a great host fighting: many voices yelling and a sea of steel, far off; swells with how many are in the fight.</summary>
    Roar,
    /// <summary>A locust swarm overhead: the drone of a million wings, rising and falling as the cloud churns.</summary>
    Swarm,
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

    private static Dictionary<Sfx, float[][]>? _rawEffects;
    private static Dictionary<Loop, float[]>? _rawLoops;

    /// <summary>Writes every effect and loop (most of a second of work): safe off the main thread. Then <see cref="Build"/>.</summary>
    public static void Make()
    {
        if (_rawEffects != null) return;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var effects = new Dictionary<Sfx, float[][]>();
        foreach (Sfx s in Enum.GetValues<Sfx>())
        {
            var takes = new float[Takes][];
            for (int k = 0; k < Takes; k++)
            {
                var rng = new Random((int)s * 7919 + k * 104729 + 17);
                takes[k] = Synth.Normalize(Make(s, rng, k), Peak(s));
            }
            effects[s] = takes;
        }
        var loops = new Dictionary<Loop, float[]>();
        foreach (Loop l in Enum.GetValues<Loop>())
            loops[l] = Synth.Normalize(Synth.Seamless(MakeLoop(l, new Random(1000 + (int)l)), 0.5f), 0.7f, fadeOut: false);
        BuildMs = watch.Elapsed.TotalMilliseconds;
        _rawLoops = loops;
        _rawEffects = effects;
    }

    /// <summary>Turns what <see cref="Make"/> wrote into streams (writing it first if it was not), on the main thread.</summary>
    public static void Build()
    {
        if (_effects != null) return;
        Make();
        var effects = new Dictionary<Sfx, AudioStreamWav[]>();
        foreach (var (s, takes) in _rawEffects!)
        {
            var streams = new AudioStreamWav[Takes];
            for (int k = 0; k < Takes; k++) streams[k] = Synth.Stream(takes[k]);
            effects[s] = streams;
        }
        _loops = new Dictionary<Loop, AudioStreamWav>();
        foreach (var (l, b) in _rawLoops!) _loops[l] = Synth.Stream(b, loop: true);
        _effects = effects;
    }

    public static AudioStreamWav Effect(Sfx s, int take) => _effects![s][take % Takes];

    public static AudioStreamWav LoopOf(Loop l) => _loops![l];

    /// <summary>The loudest each effect is made, so a small tick does not ring as loud as a blast.</summary>
    private static float Peak(Sfx s) => s switch
    {
        Sfx.Chop or Sfx.Pick or Sfx.Dig or Sfx.Hammer or Sfx.Saw or Sfx.Scythe or Sfx.Rustle or Sfx.Chisel or Sfx.Pry => 0.55f,
        Sfx.ArrowHit or Sfx.BowRelease => 0.6f,
        Sfx.Death => 0.6f,
        Sfx.Heal => 0.5f,
        Sfx.Trained => 0.5f,
        Sfx.Built or Sfx.Researched => 0.55f,
        Sfx.Alarm or Sfx.Doom or Sfx.Fanfare or Sfx.Ambush or Sfx.Promoted => 0.6f,
        Sfx.ArrowPlate or Sfx.ArrowMail or Sfx.ArrowFlesh => 0.65f,
        Sfx.SpellSleep or Sfx.Ward or Sfx.SmokePuff => 0.55f,
        Sfx.Finisher or Sfx.BossSlam or Sfx.TowerFall or Sfx.PowerLand or Sfx.BossThud => 0.95f,
        Sfx.PowerRise or Sfx.WarCry => 0.7f,
        Sfx.Groan or Sfx.Whoosh => 0.6f,
        Sfx.ComboHorn or Sfx.HelpHorn or Sfx.EnemyHorn => 0.6f,
        Sfx.ComboCover or Sfx.ComboPincer => 0.75f,
        _ => 0.85f,
    };

    /// <summary>The hit sound of a weapon on armour.</summary>
    public static Sfx Hit(HitWeapon weapon, ArmourSound armour) => (Sfx)((int)Sfx.SlashPlate + (int)weapon * 3 + (int)armour);

    /// <summary>A bubble coming up through something thick and bursting: a note that slides up as it does, <paramref name="hz"/> to begin with.</summary>
    private static void Bubble(float[] b, Random rng, float at, float hz, float amp)
    {
        hz *= 0.85f + 0.3f * (float)rng.NextDouble();
        Synth.Tone(b, at, hz, hz * 2.4f, amp, 0.012f, 0.045f, 0.05f);
        Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.03f, 0, 0.001f, 0.005f), 900 + 4f * hz, 1.5f), 0.4f * amp, at + 0.07f);
    }

    private static float[] Make(Sfx s, Random rng, int take)
    {
        float v = 1 + (take - 1.5f) * 0.05f; // each take a little higher or lower
        if (s >= Sfx.SlashPlate && s <= Sfx.ArrowFlesh)
            return HitOn((HitWeapon)((s - Sfx.SlashPlate) / 3), (ArmourSound)((s - Sfx.SlashPlate) % 3), rng, v);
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
            case Sfx.Saw:
            {
                // Teeth catching one after another: noise chopped by a buzz, louder on the push than on the way back.
                var b = Synth.BandPass(Synth.Noise(rng, 0.85f, 0, 0.001f, 1e6f), 1900 * v, 1.1f);
                float phase = 0f;
                for (int i = 0; i < b.Length; i++)
                {
                    float t = Synth.T(i), push = Bow(t, 0.02f, 0.42f), back = Bow(t, 0.48f, 0.34f);
                    phase += MathF.Tau * (70f + 55f * push + 40f * back) * v / Synth.Rate;
                    b[i] *= (0.35f + 0.65f * MathF.Abs(MathF.Sin(phase))) * (push + 0.5f * back);
                }
                return b;
                static float Bow(float t, float from, float len) => t < from || t > from + len ? 0f : MathF.Sin(MathF.PI * (t - from) / len);
            }
            case Sfx.Scythe:
            {
                // The blade sweeping up in pitch, and the stalks parting.
                var b = Synth.BandPass(Synth.Noise(rng, 0.45f, 0, 0.12f, 0.09f), 3000 * v, 1.2f);
                var stalks = Synth.HighPass(Synth.Noise(rng, 0.45f, 0.08f, 0.05f, 0.07f), 4200);
                for (int i = 0; i < stalks.Length; i++) stalks[i] *= rng.NextDouble() < 0.25 ? 1f : 0.15f;
                Synth.Mix(b, stalks, 0.7f);
                return b;
            }
            case Sfx.Rustle:
            {
                var b = Synth.Buffer(0.35f);
                for (int k = 0; k < 9; k++)
                {
                    float at = 0.2f * (float)rng.NextDouble();
                    Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.12f, 0, 0.012f, 0.025f), (2200 + 2600 * (float)rng.NextDouble()) * v, 1.4f), 0.35f + 0.5f * (float)rng.NextDouble(), at);
                }
                return b;
            }
            case Sfx.Chisel:
            {
                var b = Synth.BandPass(Synth.Noise(rng, 0.2f, 0, 0.001f, 0.012f), 800 * v, 2f);
                Synth.Tone(b, 0, 330 * v, 300 * v, 0.5f, 0.001f, 0.025f, 0.02f);
                Synth.Bell(b, 0, 3700 * v, 0.28f, 0.04f, 1f, 1.61f);
                return b;
            }
            case Sfx.Pry:
            {
                // Short slips of wood on wood, closer and closer, and the crack as it lets go.
                var b = Synth.Buffer(0.6f);
                for (float at = 0f, gap = 0.05f; at < 0.4f; at += gap, gap *= 0.9f)
                {
                    var slip = Synth.BandPass(Synth.Noise(rng, 0.04f, 0, 0.001f, 0.008f), (420 + 500 * at) * v, 5f);
                    Synth.Mix(b, slip, 0.35f + 0.8f * at, at);
                }
                var crack = Synth.BandPass(Synth.Noise(rng, 0.15f, 0, 0.0005f, 0.018f), 1300 * v, 1.6f);
                Synth.Tone(crack, 0, 300 * v, 210 * v, 0.6f, 0.001f, 0.03f, 0.02f);
                Synth.Mix(b, crack, 1f, 0.42f);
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
            case Sfx.OozeCreep:
            {
                // Suction let go a bit at a time, and a bubble or two.
                var b = Synth.Buffer(0.5f);
                for (int k = 0; k < 5; k++)
                {
                    float at = 0.05f * k + 0.03f * (float)rng.NextDouble(), f = (330 + 260 * (float)rng.NextDouble()) * v;
                    Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.12f, 0, 0.02f, 0.022f), f, 2.2f), 0.6f, at);
                }
                Bubble(b, rng, 0.2f + 0.1f * (float)rng.NextDouble(), 210 * v, 0.2f);
                return b;
            }
            case Sfx.OozeSlap:
            {
                // The flat of it landing, the slime squeezed out from under it, and the arm peeling off again.
                var b = Synth.Buffer(0.7f);
                Synth.Tone(b, 0, 150 * v, 62 * v, 0.75f, 0.002f, 0.07f, 0.03f);
                Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 0.2f, 0, 0.001f, 0.03f), 1500 * v), 0.95f);
                Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.3f, 0, 0.012f, 0.06f), 950 * v, 1.4f), 0.45f, 0.025f);
                for (int k = 0; k < 5; k++)
                    Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.09f, 0, 0.014f, 0.016f), (520 + 170 * k) * v, 3f), 0.34f, 0.2f + 0.045f * k);
                return b;
            }
            case Sfx.OozeGulp:
            {
                // It closes with a slap, sucks in with a voice that slides down and back, and swallows: two deep bubbles.
                var b = Synth.Buffer(1.5f);
                Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 0.2f, 0, 0.002f, 0.035f), 1200), 0.8f);
                var suck = Synth.Noise(rng, 0.75f, 0, 0.16f, 0.2f);
                float low = 0, band = 0;
                for (int i = 0; i < suck.Length; i++)
                {
                    // A narrow band sweeping down, as a mouth of slime closing would.
                    float t = Synth.T(i), hz = (1250 * MathF.Exp(-t * 3.1f) + 170) * v, f = 2f * MathF.Sin(MathF.PI * hz / Synth.Rate);
                    low += f * band;
                    band += f * (suck[i] - low - 0.22f * band);
                    suck[i] = band * (0.72f + 0.28f * MathF.Sin(MathF.Tau * 21f * t));
                }
                Synth.Mix(b, suck, 0.55f, 0.05f);
                Synth.Tone(b, 0.62f, 190 * v, 74 * v, 0.95f, 0.02f, 0.10f, 0.07f);
                Bubble(b, rng, 0.78f, 92 * v, 0.7f);
                Bubble(b, rng, 1.0f, 128 * v, 0.4f);
                Bubble(b, rng, 1.17f, 175 * v, 0.22f);
                return b;
            }
            case Sfx.OozeSplit:
            {
                // Stretched until it tears: a run of snaps, closer and closer, a slop as the halves drop, then bits of it.
                var b = Synth.Buffer(1.5f);
                float at = 0;
                for (int k = 0; k < 13; k++)
                {
                    Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.08f, 0, 0.003f, 0.014f), (480 + 95 * k) * v, 2.4f), 0.45f + 0.03f * k, at);
                    at += 0.045f * MathF.Pow(0.88f, k);
                }
                Synth.Tone(b, at, 170 * v, 58 * v, 0.9f, 0.003f, 0.11f, 0.04f);
                Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 0.5f, 0, 0.004f, 0.09f), 1300 * v), 1.05f, at);
                for (int k = 0; k < 11; k++)
                {
                    float when = at + 0.12f + 0.75f * MathF.Pow((float)rng.NextDouble(), 1.4f);
                    Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 0.07f, 0, 0.001f, 0.012f), 900 + 1500 * (float)rng.NextDouble()), 0.5f * (1.35f - when), when);
                }
                Bubble(b, rng, at + 0.3f, 150 * v, 0.3f);
                return b;
            }
            case Sfx.OozeBoil:
            {
                // Steam: bright at once, and sinking away; the jelly bubbling under it, faster and smaller, and dry snaps last.
                var b = Synth.Buffer(2.6f);
                Synth.Mix(b, Synth.HighPass(Synth.Noise(rng, 2.4f, 0, 0.05f, 0.6f), 2400), 0.5f);
                Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 1.9f, 0, 0.12f, 0.5f), 1500 * v, 0.8f), 0.5f);
                for (int k = 0; k < 24; k++)
                {
                    float when = 0.05f + 1.5f * (float)rng.NextDouble();
                    Bubble(b, rng, when, (130 + 260 * when) * v, 0.34f * (1.7f - when));
                }
                for (int k = 0; k < 26; k++)
                    Synth.Mix(b, Synth.HighPass(Synth.Noise(rng, 0.02f, 0, 0.0004f, 0.003f), 1500), 0.55f, 0.8f + 1.6f * MathF.Sqrt((float)rng.NextDouble()));
                return b;
            }
            case Sfx.BodyFall:
            case Sfx.ArmourFall:
            {
                // The body flat on the turf, an arm or a leg after it, and the breath knocked out of it in a grunt.
                bool steel = s == Sfx.ArmourFall;
                var b = Synth.Buffer(steel ? 0.85f : 0.6f);
                Synth.Tone(b, 0, 112 * v, 46 * v, 1.1f, 0.002f, 0.085f, 0.04f);
                Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 0.3f, 0, 0.002f, 0.05f), 620 * v), 1f);
                Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 0.2f, 0, 0.002f, 0.03f), 900 * v), 0.45f, 0.07f + 0.03f * (float)rng.NextDouble());
                var grunt = Synth.Buffer(0.22f);
                Synth.Saw(grunt, 0, 132 * v, 84 * v, 0.3f, 0.01f, 0.05f, 0.08f);
                Synth.BandPass(grunt, 560 * v, 2.2f);
                Synth.Mix(b, grunt, 0.35f, 0.03f);
                if (!steel) return b;
                for (int k = 0; k < 6; k++)
                {
                    var plate = Synth.Buffer(0.16f);
                    Synth.Bell(plate, 0, (900 + 1500 * (float)rng.NextDouble()) * v, 0.24f, 0.028f, 1f, 1.83f, 2.71f, 4.2f);
                    Synth.Mix(b, plate, 0.5f - 0.06f * k, 0.004f + 0.045f * k * (0.6f + 0.8f * (float)rng.NextDouble()));
                }
                return b;
            }
            case Sfx.PanicCry:
            {
                // A yell that jumps up out of the throat, cracks and tails off as whoever it is gets away; each voice its own.
                var b = Synth.Buffer(0.95f);
                float p = (190 + 110 * (float)rng.NextDouble()) * v, held = 0.12f + 0.16f * (float)rng.NextDouble();
                var voice = Synth.Buffer(0.95f);
                Synth.Saw(voice, 0, p * 0.8f, p * 1.45f, 0.5f, 0.02f, 0.09f, 0.05f, 0.01f);
                Synth.Saw(voice, 0.11f, p * 1.5f, p * 1.2f, 0.6f, 0.03f, held, 0.1f, 0.05f);
                Synth.Saw(voice, 0.2f + held, p * 1.15f, p * 0.7f, 0.42f, 0.03f, 0.08f, 0.22f, 0.06f);
                var a = (float[])voice.Clone();
                var e = (float[])voice.Clone();
                Synth.BandPass(voice, 820 * v, 3.2f);
                Synth.BandPass(a, 1350 * v, 4f);
                Synth.BandPass(e, 2700 * v, 5f);
                Synth.Mix(b, voice, 1f);
                Synth.Mix(b, a, 0.75f);
                Synth.Mix(b, e, 0.22f);
                // The breath in it.
                Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.5f, 0, 0.04f, 0.16f), 1500 * v, 1.2f), 0.1f, 0.05f);
                return b;
            }
            case Sfx.Grunt:
            {
                // A short low voice dropping as the breath goes out behind it.
                var b = Synth.Buffer(0.42f);
                float p = (105 + 45 * (float)rng.NextDouble()) * v;
                var voice = Synth.Buffer(0.42f);
                Synth.Saw(voice, 0, p * 1.35f, p * 0.8f, 0.6f, 0.008f, 0.07f, 0.11f, 0.02f);
                var a = (float[])voice.Clone();
                Synth.BandPass(voice, 520 * v, 2.6f);
                Synth.BandPass(a, 1050 * v, 3.4f);
                Synth.Mix(b, voice, 1f);
                Synth.Mix(b, a, 0.5f);
                Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.3f, 0, 0.01f, 0.08f), 900 * v, 1.1f), 0.22f, 0.02f);
                return b;
            }
            case Sfx.Cough:
            {
                // Two or three barks of air from the chest, each with a rattle of voice in it, the first the hardest.
                var b = Synth.Buffer(0.95f);
                int coughs = 2 + rng.Next(2);
                float at = 0f;
                for (int k = 0; k < coughs; k++)
                {
                    float loud = 1f - 0.22f * k;
                    Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.25f, 0, 0.004f, 0.045f), 720 * v, 1.3f), 0.95f * loud, at);
                    Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.25f, 0, 0.004f, 0.03f), 2100 * v, 1.6f), 0.35f * loud, at);
                    var chest = Synth.Buffer(0.25f);
                    Synth.Saw(chest, 0, 150 * v, 92 * v, 0.5f, 0.004f, 0.03f, 0.07f, 0.03f);
                    Synth.BandPass(chest, 480 * v, 2.2f);
                    Synth.Mix(b, chest, 0.7f * loud, at);
                    at += 0.21f + 0.05f * (float)rng.NextDouble();
                }
                return b;
            }
            case Sfx.WebCatch:
            {
                // A wet slap of silk, then threads catching one after another, each a dull twang drawn up as it tightens.
                var b = Synth.Buffer(0.8f);
                Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 0.2f, 0, 0.002f, 0.035f), 1300 * v), 0.9f);
                Synth.Tone(b, 0, 170 * v, 80 * v, 0.45f, 0.002f, 0.05f, 0.03f);
                Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.45f, 0, 0.03f, 0.13f), 3100 * v, 1.1f), 0.32f, 0.02f);
                float at = 0.06f;
                for (int k = 0; k < 6; k++)
                {
                    Synth.Pluck(b, rng, at, (210 + 45 * k + 60 * (float)rng.NextDouble()) * v, 0.34f - 0.035f * k, 0.972f, 0.25f);
                    at += 0.035f + 0.05f * (float)rng.NextDouble();
                }
                return b;
            }
            case Sfx.RootGrip:
            {
                // The turf bursting, clods pattering down, and the wood creaking lower and lower as it winds itself tight.
                var b = Synth.Buffer(1.3f);
                Synth.Mix(b, Synth.Shape(Synth.LowPass(Synth.Brown(rng, 0.4f), 320 * v), 0.004f, 0.12f), 1f);
                for (int k = 0; k < 7; k++)
                    Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 0.05f, 0, 0.001f, 0.01f), 1500 * v), 0.35f, 0.1f + 0.45f * (float)rng.NextDouble());
                for (int k = 0; k < 6; k++)
                {
                    float at = 0.07f + 0.13f * k + 0.04f * (float)rng.NextDouble(), f = (330 - 28 * k) * v;
                    Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.16f, 0, 0.02f, 0.07f), f * 3.4f, 7f), 0.62f, at);
                    Synth.Saw(b, at, f * 0.5f, f * 0.36f, 0.09f, 0.02f, 0.05f, 0.05f, 0.06f);
                }
                Synth.Mix(b, Synth.HighPass(Synth.Noise(rng, 0.7f, 0, 0.15f, 0.25f), 3600), 0.13f, 0.1f);
                return b;
            }
            case Sfx.CatchFire:
            {
                // The air drawn into it, a dull whump as it goes up, and then flames fluttering and cloth crackling.
                var b = Synth.Buffer(1.15f);
                Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 0.5f, 0, 0.05f, 0.13f), 620 * v), 1.5f);
                Synth.Tone(b, 0.03f, 105 * v, 46 * v, 0.6f, 0.02f, 0.14f, 0.1f);
                var flutter = Synth.BandPass(Synth.Noise(rng, 1.05f, 0, 0.09f, 0.34f), 950 * v, 0.6f);
                for (int i = 0; i < flutter.Length; i++)
                {
                    float at = i / (float)Synth.Rate;
                    flutter[i] *= 0.62f + 0.38f * MathF.Sin(MathF.Tau * (17f * at + 0.8f * MathF.Sin(MathF.Tau * 3.1f * at)));
                }
                Synth.Mix(b, flutter, 0.75f, 0.03f);
                for (int k = 0; k < 16; k++)
                {
                    float at = 0.1f + 0.95f * (float)rng.NextDouble();
                    var pop = Synth.BandPass(Synth.Noise(rng, 0.04f, 0, 0.0003f, 0.003f + 0.005f * (float)rng.NextDouble()), 1300 + 2800 * (float)rng.NextDouble(), 1.5f);
                    Synth.Mix(b, pop, (0.5f + 1.1f * (float)rng.NextDouble()) * (1f - 0.6f * at), at);
                }
                return b;
            }
            case Sfx.MineDig:
            {
                // Heard through the ground, so no top to it: the knock of the pick, the spoil scraped back, a trickle of soil.
                var b = Synth.Buffer(0.7f);
                Synth.Tone(b, 0, 82 * v, 58 * v, 0.9f, 0.003f, 0.09f, 0.06f);
                Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 0.08f, 0, 0.002f, 0.06f), 380 * v), 1.1f);
                Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 0.22f, 0, 0.04f, 0.15f), 520 * v), 0.45f, 0.18f);
                for (int k = 0; k < 9; k++)
                    Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.03f, 0, 0.001f, 0.02f), (600 + 500 * (float)rng.NextDouble()) * v, 2f), 0.16f, 0.3f + 0.35f * (float)rng.NextDouble());
                return b;
            }
            case Sfx.PropsBurn:
            {
                // Fire in a closed space roars low; the timbers pop, and one groans as the load comes onto it.
                var b = Synth.Buffer(1.6f);
                var roar = Synth.LowPass(Synth.Brown(rng, 1.55f), 260 * v);
                for (int i = 0; i < roar.Length; i++)
                {
                    float at = i / (float)Synth.Rate;
                    roar[i] *= MathF.Min(1f, at * 6f) * MathF.Min(1f, (1.55f - at) * 4f) * (0.7f + 0.3f * MathF.Sin(MathF.Tau * 2.3f * at));
                }
                Synth.Mix(b, roar, 1.6f);
                for (int k = 0; k < 12; k++)
                {
                    float at = 0.05f + 1.4f * (float)rng.NextDouble();
                    Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.04f, 0, 0.0003f, 0.006f), (900 + 1800 * (float)rng.NextDouble()) * v, 1.5f), 0.6f + 0.6f * (float)rng.NextDouble(), at);
                }
                float c = 0.6f + 0.5f * (float)rng.NextDouble();
                Synth.Saw(b, c, 92 * v, 70 * v, 0.5f, 0.12f, 0.2f, 0.25f, 0.12f);
                return b;
            }
            case Sfx.TearFree:
            {
                // A rip that runs quicker and quicker, a crack as the last of it goes, and bits of it pattering down.
                var b = Synth.Buffer(0.9f);
                float at = 0f, gap = 0.035f;
                for (int k = 0; k < 10; k++)
                {
                    Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.05f, 0, 0.001f, 0.01f), (1100 + 160 * k) * v, 1.4f), 0.45f + 0.04f * k, at);
                    at += gap;
                    gap *= 0.86f;
                }
                Synth.Mix(b, Synth.HighPass(Synth.Noise(rng, 0.12f, 0, 0.0008f, 0.02f), 1000), 0.95f, at);
                Synth.Tone(b, at, 230 * v, 90 * v, 0.5f, 0.001f, 0.05f, 0.03f);
                for (int k = 0; k < 6; k++)
                    Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 0.04f, 0, 0.001f, 0.009f), 2200 * v), 0.22f, at + 0.12f + 0.4f * (float)rng.NextDouble());
                return b;
            }
            case Sfx.HiveBurst:
            {
                // A thump from under it, the turf ripped open, clods pattering down, and mandibles clicking as it lands.
                var b = Synth.Buffer(1.2f);
                Synth.Mix(b, Synth.Shape(Synth.LowPass(Synth.Brown(rng, 0.45f), 420 * v), 0.002f, 0.13f), 1.1f);
                Synth.Tone(b, 0f, 120 * v, 48 * v, 0.7f, 0.002f, 0.1f, 0.06f);
                Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.3f, 0, 0.004f, 0.08f), 900 * v, 0.8f), 0.8f);
                for (int k = 0; k < 12; k++)
                    Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 0.05f, 0, 0.001f, 0.011f), 1300 + 900 * (float)rng.NextDouble()), 0.4f, 0.25f + 0.6f * (float)rng.NextDouble());
                for (int k = 0; k < 9; k++)
                    Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.03f, 0, 0.0005f, 0.004f), (2500 + 260 * (k % 3)) * v, 4f), 0.75f, 0.55f + 0.042f * k + 0.01f * (float)rng.NextDouble());
                return b;
            }
            case Sfx.ShellSplit:
            {
                // Crack upon dry crack running down its back, each lower than the last, a creak as it gives, and a wet stir inside.
                var b = Synth.Buffer(1.3f);
                float at = 0f;
                for (int k = 0; k < 9; k++)
                {
                    Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.05f, 0, 0.0004f, 0.006f), (3300 - 210 * k) * v, 2.2f), 0.85f - 0.05f * k, at);
                    Synth.Tone(b, at, (900 - 55 * k) * v, 300 * v, 0.28f, 0.0005f, 0.012f, 0.01f);
                    at += 0.03f + 0.07f * (float)rng.NextDouble();
                }
                Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.35f, 0, 0.08f, 0.12f), 640 * v, 6f), 0.5f, 0.3f);
                Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 0.5f, 0, 0.12f, 0.16f), 480 * v), 0.7f, 0.55f);
                return b;
            }
            case Sfx.TailTear:
            {
                // The joint cracks, the skin rips, a wet slop as it drops, and the tail slapping the ground by itself, slower and weaker.
                var b = Synth.Buffer(1.9f);
                Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.05f, 0, 0.0008f, 0.007f), 1900 * v, 1.6f), 1f);
                float at = 0.02f;
                for (int k = 0; k < 9; k++)
                {
                    Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.05f, 0, 0.002f, 0.009f), (850 + 130 * k) * v, 1.8f), 0.4f + 0.035f * k, at);
                    at += 0.017f;
                }
                Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 0.3f, 0, 0.003f, 0.05f), 1100 * v), 0.9f, at);
                Synth.Tone(b, at, 150 * v, 62 * v, 0.7f, 0.003f, 0.08f, 0.03f);
                float gap = 0.13f, when = 0.45f;
                for (int k = 0; k < 8 && when < 1.75f; k++)
                {
                    float hard = 0.55f * (1f - 0.1f * k) * (0.7f + 0.5f * (float)rng.NextDouble());
                    Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 0.09f, 0, 0.001f, 0.014f), 1500 * v), hard, when);
                    Synth.Tone(b, when, 125 * v, 78 * v, 0.45f * hard, 0.002f, 0.035f, 0.02f);
                    when += gap * (0.75f + 0.5f * (float)rng.NextDouble());
                    gap *= 1.16f;
                }
                return b;
            }
            case Sfx.OozeBelch:
            {
                // A rough low voice through wet lips, and what is left of the air in it bubbling out.
                var b = Synth.Buffer(1.3f);
                float hz = (62 + 10 * (float)rng.NextDouble()) * v;
                var voice = Synth.Buffer(0.9f);
                Synth.Saw(voice, 0, hz * 1.3f, hz * 0.8f, 0.8f, 0.03f, 0.35f, 0.3f, 0.09f);
                float flap = 26f + 6f * (float)rng.NextDouble();
                for (int i = 0; i < voice.Length; i++) voice[i] *= 0.35f + 0.65f * MathF.Pow(0.5f + 0.5f * MathF.Sin(MathF.Tau * flap * Synth.T(i)), 2f);
                Synth.Mix(b, Synth.LowPass(voice, 620), 0.95f);
                Synth.Mix(b, Synth.BandPass(voice, 830 * v, 2.5f), 0.5f);
                for (int k = 0; k < 4; k++) Bubble(b, rng, 0.5f + 0.16f * k, (110 + 45 * k) * v, 0.4f - 0.07f * k);
                return b;
            }
            case Sfx.Wade:
            {
                // Water pushed aside and falling back: a swell of hiss, low, and a couple of drops after it.
                var b = Synth.BandPass(Synth.Noise(rng, 0.45f, 0, 0.07f, 0.09f), 520 * v, 0.8f);
                Synth.Mix(b, Synth.HighPass(Synth.Noise(rng, 0.3f, 0, 0.05f, 0.05f), 1800), 0.12f, 0.04f);
                for (int k = 0; k < 2; k++)
                {
                    float at = 0.14f + 0.16f * (float)rng.NextDouble(), f = 520 + 420 * (float)rng.NextDouble();
                    Synth.Tone(b, at, f, f * 1.6f, 0.09f, 0.002f, 0.02f, 0.02f);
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
            case Sfx.EarthHeave:
            {
                // The ground grinding upwards to close a chasm: a low roar swelling for half a second with a tone
                // climbing under it, a rattle of stones through it, and the thump of it stopping.
                var b = Synth.Shape(Synth.LowPass(Synth.Brown(rng, 1.5f), 300 * v), 0.3f, 0.45f);
                Synth.Tone(b, 0.02f, 42 * v, 78 * v, 0.5f, 0.25f, 0.4f, 0.5f);
                for (int k = 0; k < 26; k++)
                {
                    float at = 0.05f + 0.75f * (float)rng.NextDouble();
                    var stone = Synth.BandPass(Synth.Noise(rng, 0.05f, 0, 0.0005f, 0.012f), 500 + 1500 * (float)rng.NextDouble(), 2f);
                    Synth.Mix(b, stone, 0.3f, at);
                }
                Synth.Tone(b, 0.62f, 90 * v, 45 * v, 0.9f, 0.004f, 0.22f, 0.08f);
                return b;
            }
            case Sfx.IceBreak:
            {
                // Ice giving way: a deep crack running through it, glassy knocks as the floes part, and a wash and a
                // few plops as they go under.
                var b = Synth.Buffer(1.7f);
                Synth.Mix(b, Synth.HighPass(Synth.Noise(rng, 0.25f, 0, 0.001f, 0.05f), 900), 0.8f);
                Synth.Tone(b, 0, 190 * v, 70 * v, 0.6f, 0.002f, 0.09f, 0.05f);
                for (int k = 0; k < 14; k++)
                {
                    float at = 0.08f + 0.9f * (float)rng.NextDouble();
                    Synth.Bell(b, at, (1300 + 2600 * (float)rng.NextDouble()) * v, 0.16f, 0.05f, 1f, 2.1f);
                    if (k % 3 == 0) Synth.Mix(b, Synth.HighPass(Synth.Noise(rng, 0.08f, 0, 0.001f, 0.02f), 1500), 0.4f, at);
                }
                Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 1.3f, 0, 0.5f, 0.5f), 1400 * v), 0.3f, 0.3f);
                for (int k = 0; k < 5; k++)
                {
                    float at = 0.6f + 0.8f * (float)rng.NextDouble(), f = 260 + 380 * (float)rng.NextDouble();
                    Synth.Tone(b, at, f, f * 1.6f, 0.14f, 0.002f, 0.04f, 0.03f);
                }
                return b;
            }
            case Sfx.Drain:
            {
                // Water running away into the ground: a wash that thins, gurgles falling as it goes, and a last suck.
                var b = Synth.LowPass(Synth.Noise(rng, 1.5f, 0, 0.1f, 0.6f), 1300 * v);
                for (int k = 0; k < 12; k++)
                {
                    float at = 0.05f + (float)rng.NextDouble(), f = (520 - 260 * at) * (0.8f + 0.5f * (float)rng.NextDouble());
                    Synth.Tone(b, at, f * 1.5f, f, 0.13f, 0.003f, 0.05f, 0.04f);
                }
                Synth.Tone(b, 1.05f, 240 * v, 110 * v, 0.3f, 0.02f, 0.18f, 0.15f);
                return b;
            }
            case Sfx.Grow:
            {
                // A tree coming up: the earth it breaks, wood creaking as it stretches (each creak higher than the
                // last), and its leaves opening with a rush.
                var b = Synth.Buffer(1.9f);
                Synth.Mix(b, Synth.Shape(Synth.LowPass(Synth.Brown(rng, 0.5f), 260 * v), 0.02f, 0.3f), 0.7f);
                for (int k = 0; k < 7; k++)
                {
                    float at = 0.05f + k * 0.11f + 0.04f * (float)rng.NextDouble(), f = (150 + k * 38) * v;
                    Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.14f, 0, 0.01f, 0.08f), f * 4f, 6f), 0.5f, at);
                    Synth.Tone(b, at, f, f * 1.35f, 0.16f, 0.01f, 0.09f, 0.08f);
                }
                Synth.Mix(b, Synth.HighPass(Synth.Noise(rng, 1.3f, 0, 0.45f, 0.6f), 3200), 0.3f, 0.5f);
                return b;
            }
            case Sfx.TimberCrash:
            {
                var b = Synth.LowPass(Synth.Noise(rng, 1.1f, 0, 0.004f, 0.22f), 900 * v);
                Synth.Tone(b, 0.01f, 85 * v, 48 * v, 1.0f, 0.004f, 0.16f, 0.07f);
                for (int k = 0; k < 4; k++) // beams cracking through
                {
                    float at = 0.02f + 0.25f * (float)rng.NextDouble();
                    var crack = Synth.BandPass(Synth.Noise(rng, 0.09f, 0, 0.0005f, 0.012f), 900 + 900 * (float)rng.NextDouble(), 1.5f);
                    Synth.Mix(b, crack, 0.9f, at);
                }
                for (int k = 0; k < 22; k++) // boards clattering down
                {
                    float at = 0.06f + 0.75f * (float)rng.NextDouble();
                    var knock = Synth.BandPass(Synth.Noise(rng, 0.07f, 0, 0.0005f, 0.014f), (260 + 700 * (float)rng.NextDouble()) * v, 5f);
                    Synth.Mix(b, knock, 0.55f * (1.1f - at), at);
                }
                return b;
            }
            case Sfx.MasonryCrash:
            {
                var b = Synth.LowPass(Synth.Noise(rng, 1.3f, 0, 0.003f, 0.3f), 520 * v);
                Synth.Tone(b, 0, 72 * v, 36 * v, 1.3f, 0.003f, 0.24f, 0.09f);
                Synth.Mix(b, Synth.HighPass(Synth.Noise(rng, 0.08f, 0, 0.001f, 0.014f), 1400), 0.5f);
                for (int k = 0; k < 20; k++) // stones tumbling
                {
                    float at = 0.08f + 0.95f * (float)rng.NextDouble();
                    var stone = Synth.BandPass(Synth.Noise(rng, 0.05f, 0, 0.0005f, 0.009f), 600 + 2000 * (float)rng.NextDouble(), 2.5f);
                    Synth.Mix(b, stone, 0.4f * (1.25f - at), at);
                }
                return b;
            }
            case Sfx.Groan:
            {
                var b = Synth.Buffer(1.0f);
                float f = (150 + 50 * (float)rng.NextDouble()) * v;
                Synth.Saw(b, 0, f, f * 0.7f, 0.5f, 0.08f, 0.45f, 0.3f, 0.08f);
                Synth.BandPass(b, 520 * v, 3f);
                for (int k = 0; k < 9; k++) // cracks, closer together toward the end
                {
                    float u = k / 8f, at = 0.05f + 0.85f * (1f - (1f - u) * (1f - u));
                    var crack = Synth.BandPass(Synth.Noise(rng, 0.06f, 0, 0.0005f, 0.01f), 800 + 1400 * (float)rng.NextDouble(), 2f);
                    Synth.Mix(b, crack, 0.35f + 0.5f * u, at);
                }
                Synth.Mix(b, Synth.LowPass(Synth.Brown(rng, 1.0f), 160), 0.5f); // the weight of it shifting
                return b;
            }
            case Sfx.TowerFall:
            {
                var b = Synth.LowPass(Synth.Noise(rng, 2.6f, 0, 0.002f, 0.55f), 420 * v);
                Synth.Tone(b, 0, 62 * v, 24 * v, 2.0f, 0.003f, 0.6f, 0.15f);
                Synth.Tone(b, 0.06f, 45 * v, 30 * v, 1.0f, 0.02f, 0.7f, 0.2f);
                Synth.Mix(b, Synth.HighPass(Synth.Noise(rng, 0.14f, 0, 0.001f, 0.025f), 1100), 0.8f);
                Synth.Mix(b, Synth.Shape(Synth.LowPass(Synth.Brown(rng, 2.4f), 200 * v), 0.05f, 0.8f), 0.9f, 0.05f);
                for (int k = 0; k < 34; k++) // its stones spilling, fewer and fewer
                {
                    float at = 0.12f + 2.1f * (float)(rng.NextDouble() * rng.NextDouble());
                    var stone = Synth.BandPass(Synth.Noise(rng, 0.06f, 0, 0.0005f, 0.011f), 500 + 2000 * (float)rng.NextDouble(), 2f);
                    Synth.Mix(b, stone, 0.4f * MathF.Max(0.15f, 1.2f - at * 0.5f), at);
                }
                return b;
            }
            case Sfx.Whoosh:
            {
                var b = Synth.BandPass(Synth.Noise(rng, 1.5f, 0, 0.25f, 0.5f), 420 * v, 0.7f);
                Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 1.5f, 0, 0.3f, 0.6f), 180), 0.8f);
                for (int k = 0; k < 26; k++) // the crackle in it
                {
                    float at = 0.1f + 1.2f * (float)rng.NextDouble();
                    var snap = Synth.HighPass(Synth.Noise(rng, 0.02f, 0, 0.0003f, 0.004f), 2000 + 2000 * (float)rng.NextDouble());
                    Synth.Mix(b, snap, 0.5f, at);
                }
                return b;
            }
            case Sfx.EarthCrumble:
            {
                // Loose earth coming down: a soft slump and a long hiss of dirt and pebbles running out.
                var b = Synth.Shape(Synth.LowPass(Synth.Brown(rng, 1.7f), 380 * v), 0.25f, 0.6f, 0.1f);
                Synth.Mix(b, Synth.Shape(Synth.BandPass(Synth.Noise(rng, 1.4f, 0, 0.2f, 0.5f), 2600 * v, 0.7f), 0.3f, 0.5f, 0.15f), 0.22f);
                Synth.Tone(b, 0.4f, 70 * v, 40 * v, 0.6f, 0.01f, 0.3f, 0.15f);
                for (int k = 0; k < 30; k++)
                {
                    float at = 0.15f + 1.0f * (float)rng.NextDouble();
                    var pebble = Synth.BandPass(Synth.Noise(rng, 0.04f, 0, 0.0005f, 0.008f), 700 + 2200 * (float)rng.NextDouble(), 2.5f);
                    Synth.Mix(b, pebble, 0.22f, at);
                }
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
            case Sfx.HeavyImpact:
            {
                // A deep body blow felt as much as heard.
                var b = Synth.LowPass(Synth.Noise(rng, 0.45f, 0, 0.002f, 0.06f), 300);
                Synth.Tone(b, 0, 95 * v, 42 * v, 1.3f, 0.003f, 0.11f, 0.05f);
                return b;
            }
            case Sfx.Finisher:
            {
                // A rushing swing rising into a crushing blow, ringing metal and a deep boom, with a short echo.
                var b = Synth.Buffer(1.3f);
                var swing = Synth.Noise(rng, 0.16f, 0, 0.11f, 0.03f);
                for (int i = 0; i < swing.Length; i++) swing[i] *= 0.5f + 0.5f * MathF.Sin(i * 0.002f);
                Synth.BandPass(swing, 1400 * v, 1.2f);
                Synth.Mix(b, swing, 0.7f);
                const float hit = 0.12f;
                Synth.Mix(b, HitOn(HitWeapon.Crush, ArmourSound.Flesh, rng, v * 0.9f), 1f, hit);
                Synth.Mix(b, HitOn(HitWeapon.Slash, ArmourSound.Plate, rng, v * 0.8f), 0.6f, hit);
                var boom = Synth.LowPass(Synth.Noise(rng, 0.9f, 0, 0.003f, 0.22f), 260);
                Synth.Tone(boom, 0, 80 * v, 34 * v, 1.6f, 0.004f, 0.25f, 0.08f);
                Synth.Mix(b, boom, 1f, hit);
                Synth.Echo(b, 0.13f, 0.35f, 0.3f);
                return b;
            }
            case Sfx.BossWindup:
            {
                // A growl gathering and a drone rising under it, cut off when the move lands (about 0.8 s on).
                var b = Synth.Buffer(1.1f);
                float p = (55 + 8 * (float)rng.NextDouble()) * v;
                Synth.Saw(b, 0, p, p * 1.6f, 0.5f, 0.6f, 0.25f, 0.2f, 0.03f);
                Synth.Saw(b, 0, p * 1.5f, p * 2.5f, 0.3f, 0.6f, 0.25f, 0.2f, 0.05f);
                Synth.LowPass(b, 700);
                var air = Synth.BandPass(Synth.Noise(rng, 1.1f, 0, 0.7f, 0.2f), 900 * v, 0.8f);
                Synth.Mix(b, air, 0.35f);
                // Grows from nothing: the swell is the warning.
                for (int i = 0; i < b.Length; i++) b[i] *= MathF.Min(1, Synth.T(i) / 0.75f);
                return b;
            }
            case Sfx.PowerRise:
            {
                // Air rushing in and a choir-like tone climbing: about two seconds, stretched by the pitch to the landing.
                var b = Synth.Buffer(2.2f);
                var air = Synth.BandPass(Synth.Noise(rng, 2.2f, 0, 2f, 0.1f), 1400 * v, 0.7f);
                Synth.Mix(b, air, 0.6f);
                foreach (float r in new[] { 1f, 1.5f, 2f })
                    Synth.Saw(b, 0, 110 * r * v, 220 * r * v, 0.18f, 1.9f, 0.05f, 0.2f, 0.008f);
                Synth.BandPass(b, 900, 0.6f);
                for (int i = 0; i < b.Length; i++) b[i] *= MathF.Min(1, Synth.T(i) / 2f);
                return b;
            }
            case Sfx.PowerLand:
            {
                // The power striking: a crack, a boom that shakes, and a bright shimmer ringing out over it.
                var b = Synth.LowPass(Synth.Noise(rng, 2.6f, 0, 0.002f, 0.6f), 300 * v);
                Synth.Tone(b, 0, 64 * v, 24 * v, 2f, 0.003f, 0.7f, 0.15f);
                Synth.Mix(b, Synth.HighPass(Synth.Noise(rng, 0.15f, 0, 0.001f, 0.03f), 1500), 0.9f);
                Synth.Bell(b, 0.02f, 520 * v, 0.25f, 1.2f, 1f, 1.5f, 2f, 3.01f);
                return b;
            }
            case Sfx.BossDeath:
            {
                // A great beast's last roar: a rough low voice falling away, through a growl.
                var b = Synth.Buffer(2.2f);
                float hz = (75 + 10 * (float)rng.NextDouble()) * v;
                var voice = Synth.Buffer(2.2f);
                Synth.Saw(voice, 0, hz * 1.6f, hz * 0.6f, 0.9f, 0.08f, 1.1f, 0.9f, 0.05f);
                Synth.Saw(voice, 0, hz * 2.4f, hz * 0.9f, 0.5f, 0.08f, 1.1f, 0.9f, 0.07f);
                for (int i = 0; i < voice.Length; i++) voice[i] *= 0.6f + 0.4f * MathF.Sin(MathF.Tau * 31f * Synth.T(i));
                Synth.Mix(b, Synth.LowPass(voice, 700), 1f);
                Synth.Mix(b, Synth.BandPass((float[])voice.Clone(), 1100, 2f), 0.4f);
                Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 2f, 0, 0.1f, 0.6f), 500), 0.4f);
                return b;
            }
            case Sfx.BossThud:
            {
                // A body far too big hitting the ground: a deep boom, the ground rumbling on and stones rattling down.
                var b = Synth.LowPass(Synth.Brown(rng, 3f), 160);
                for (int i = 0; i < b.Length; i++) b[i] *= Synth.Env(Synth.T(i), 0.01f, 0.9f) * 0.6f;
                Synth.Tone(b, 0, 52 * v, 22 * v, 2.2f, 0.004f, 0.6f, 0.1f);
                Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 0.5f, 0, 0.002f, 0.12f), 700), 0.8f);
                for (int k = 0; k < 18; k++)
                {
                    float at = 0.2f + 1.4f * (float)rng.NextDouble();
                    var stone = Synth.BandPass(Synth.Noise(rng, 0.06f, 0, 0.0005f, 0.01f), 500 + 1500 * (float)rng.NextDouble(), 2f);
                    Synth.Mix(b, stone, 0.3f * (1.7f - at), at);
                }
                return b;
            }
            case Sfx.WarCry:
            {
                // A crowd yelling as one: a dozen voices, each its own pitch, rising "ah" and held, and the clatter of arms.
                var b = Synth.Buffer(1.8f);
                for (int k = 0; k < 12; k++)
                {
                    float p = (110 + 90 * (float)rng.NextDouble()) * v, at = 0.12f * (float)rng.NextDouble();
                    var voice = Synth.Buffer(1.8f);
                    Synth.Saw(voice, at, p * 0.85f, p * 1.15f, 0.3f, 0.12f, 0.7f + 0.3f * (float)rng.NextDouble(), 0.4f, 0.03f);
                    var e = (float[])voice.Clone();
                    Synth.BandPass(voice, 700 + 150 * (float)rng.NextDouble(), 2.5f);
                    Synth.BandPass(e, 1150 + 200 * (float)rng.NextDouble(), 3f);
                    Synth.Mix(voice, e, 0.6f);
                    Synth.Mix(b, voice, 0.5f);
                }
                for (int k = 0; k < 10; k++)
                    Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.05f, 0, 0.0005f, 0.01f), 2500 + 2000 * (float)rng.NextDouble(), 3f), 0.3f, 0.2f + 1.2f * (float)rng.NextDouble());
                return b;
            }
            case Sfx.BossSlam:
            {
                // The ground struck hard: a crack, a huge low boom and stones rattling down after.
                var b = Synth.LowPass(Synth.Noise(rng, 1.8f, 0, 0.002f, 0.4f), 380 * v);
                Synth.Tone(b, 0, 70 * v, 28 * v, 1.8f, 0.003f, 0.45f, 0.12f);
                Synth.Mix(b, Synth.HighPass(Synth.Noise(rng, 0.12f, 0, 0.001f, 0.02f), 1200), 0.8f);
                for (int k = 0; k < 14; k++)
                {
                    float at = 0.15f + 0.9f * (float)rng.NextDouble();
                    var stone = Synth.BandPass(Synth.Noise(rng, 0.06f, 0, 0.0005f, 0.01f), 700 + 1800 * (float)rng.NextDouble(), 2f);
                    Synth.Mix(b, stone, 0.35f * (1.2f - at), at);
                }
                return b;
            }
            case Sfx.MawDig:
            {
                // Three claws after one another through earth and grit, then the dirt they threw pattering down.
                var b = Synth.Buffer(0.62f);
                for (int k = 0; k < 3; k++)
                {
                    float at = 0.055f * k + 0.015f * (float)rng.NextDouble();
                    Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.2f, 0, 0.025f, 0.045f), (820 + 260 * k) * v, 1.1f), 0.8f, at);
                    Synth.Mix(b, Synth.HighPass(Synth.Noise(rng, 0.07f, 0, 0.004f, 0.014f), 2600), 0.2f, at + 0.03f);
                }
                Synth.Tone(b, 0.02f, 105 * v, 58 * v, 0.5f, 0.01f, 0.08f, 0.1f);
                for (int k = 0; k < 16; k++)
                    Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.04f, 0, 0.0005f, 0.007f), 450 + 1300 * (float)rng.NextDouble(), 2f), 0.3f, 0.24f + 0.3f * (float)rng.NextDouble());
                return b;
            }
            case Sfx.MawChurn:
            {
                // A low grumble that swells and goes, shell grating over stones in it, and turf tearing along the top.
                var b = Synth.Shape(Synth.LowPass(Synth.Brown(rng, 1.15f), 210 * v), 0.3f, 0.32f, 0.02f);
                var grate = Synth.BandPass(Synth.Noise(rng, 1.0f, 0, 0.25f, 0.28f), 620 * v, 1.6f);
                float beat = 15f + 5f * (float)rng.NextDouble();
                for (int i = 0; i < grate.Length; i++) grate[i] *= 0.35f + 0.65f * MathF.Pow(0.5f + 0.5f * MathF.Sin(MathF.Tau * beat * Synth.T(i)), 3f);
                Synth.Mix(b, grate, 0.5f, 0.05f);
                for (int k = 0; k < 12; k++)
                    Synth.Mix(b, Synth.HighPass(Synth.Noise(rng, 0.05f, 0, 0.002f, 0.009f), 1700 + 1500 * (float)rng.NextDouble()), 0.12f, 0.12f + 0.7f * (float)rng.NextDouble());
                return b;
            }
            case Sfx.MawBurst:
            {
                // The ground blown open: a thud from below and a crack through the turf, then the clods coming down.
                var b = Synth.Buffer(2.1f);
                Synth.Tone(b, 0, 88 * v, 30 * v, 1.5f, 0.004f, 0.36f, 0.1f);
                Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 1.2f, 0, 0.004f, 0.26f), 620 * v), 0.95f);
                Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.7f, 0, 0.03f, 0.16f), 1900, 0.7f), 0.3f, 0.02f);
                for (int k = 0; k < 34; k++)
                {
                    float at = 0.35f + 0.95f * MathF.Sqrt((float)rng.NextDouble());
                    Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.07f, 0, 0.0006f, 0.014f), 260 + 900 * (float)rng.NextDouble(), 1.8f), 0.4f * (1.5f - at), at);
                }
                // The roar: two rough voices a hair apart, chopped fast as its rings of teeth turn against each other,
                // hoarse with breath, rising as it comes out of the hole and sinking away.
                var roar = Synth.Buffer(1.5f);
                float low = (74 + 9 * (float)rng.NextDouble()) * v;
                Synth.Saw(roar, 0, low, low * 1.35f, 0.55f, 0.16f, 0.4f, 0.75f, 0.05f);
                Synth.Saw(roar, 0, low * 2.03f, low * 2.5f, 0.35f, 0.2f, 0.35f, 0.7f, 0.07f);
                Synth.Mix(roar, Synth.BandPass(Synth.Noise(rng, 1.4f, 0, 0.22f, 0.4f), 1150 * v, 0.9f), 0.75f);
                float turn = 27f + 6f * (float)rng.NextDouble();
                for (int i = 0; i < roar.Length; i++)
                {
                    float t = Synth.T(i);
                    roar[i] *= 0.45f + 0.55f * MathF.Abs(MathF.Sin(MathF.PI * turn * t * (1f - 0.18f * t)));
                }
                Synth.Mix(b, Synth.LowPass(roar, 1900), 0.8f, 0.3f);
                return b;
            }
            case Sfx.Conduct:
            case Sfx.Zap:
            {
                // Electric crackle: noise chopped into bursts, over a buzzing tone.
                float len = s == Sfx.Conduct ? 0.6f : 0.35f;
                var b = Synth.HighPass(Synth.Noise(rng, len, 0, 0.001f, len / 3), 1800);
                bool on = true;
                for (int i = 0; i < b.Length; i++)
                {
                    if (rng.Next(220) == 0) on = !on;
                    if (!on) b[i] *= 0.1f;
                }
                Synth.Saw(b, 0, 120 * v, 90 * v, 0.25f, 0.002f, len * 0.4f, len * 0.4f, 0.08f);
                Synth.Tone(b, 0, 2600 * v, 700 * v, 0.3f, 0.001f, 0.05f, 0.03f);
                return b;
            }
            case Sfx.Freeze:
            {
                // Ice forming: glassy creaks climbing and a cold shimmer.
                var b = Synth.Buffer(0.9f);
                for (int k = 0; k < 9; k++)
                {
                    float at = k * 0.07f + 0.02f * (float)rng.NextDouble(), f = (1800 + k * 260) * v;
                    Synth.Bell(b, at, f, 0.25f, 0.05f, 1f, 2.3f);
                }
                Synth.Mix(b, Synth.HighPass(Synth.Noise(rng, 0.9f, 0, 0.3f, 0.2f), 5000), 0.2f);
                return b;
            }
            case Sfx.Shatter:
            {
                // Ice bursting: a hard crack and a shower of glassy shards.
                var b = Synth.HighPass(Synth.Noise(rng, 0.8f, 0, 0.001f, 0.05f), 1500);
                for (int k = 0; k < 26; k++)
                {
                    float at = 0.01f + 0.45f * (float)rng.NextDouble() * (float)rng.NextDouble();
                    Synth.Bell(b, at, (2200 + 3600 * (float)rng.NextDouble()) * v, 0.18f, 0.04f, 1f, 1.7f);
                }
                Synth.Tone(b, 0, 160 * v, 80 * v, 0.6f, 0.002f, 0.05f, 0.03f);
                return b;
            }
            case Sfx.Melt:
            {
                // Steam hissing off, and a drip or two.
                var b = Synth.HighPass(Synth.Noise(rng, 1.0f, 0, 0.05f, 0.3f), 2500);
                for (int k = 0; k < 3; k++)
                {
                    float at = 0.25f + 0.5f * (float)rng.NextDouble(), f = 700 + 500 * (float)rng.NextDouble();
                    Synth.Tone(b, at, f, f * 2f, 0.25f, 0.002f, 0.03f, 0.02f);
                }
                return b;
            }
            case Sfx.SpellEarth:
            {
                // Stone grinding up out of the ground.
                var b = Synth.LowPass(Synth.Brown(rng, 1.4f), 300 * v);
                Synth.Shape(b, 0.25f, 0.4f);
                var grit = Synth.BandPass(Synth.Noise(rng, 1.4f, 0, 0.2f, 0.35f), 1100 * v, 1f);
                for (int i = 0; i < grit.Length; i++) grit[i] *= 0.3f + 0.7f * (float)rng.NextDouble();
                Synth.Mix(b, grit, 0.35f);
                Synth.Tone(b, 0, 48 * v, 62 * v, 0.6f, 0.3f, 0.35f, 0.5f);
                return b;
            }
            case Sfx.SpellWater:
            {
                // A surge of water spreading out.
                var b = Synth.LowPass(Synth.Noise(rng, 1.5f, 0, 0.15f, 0.45f), 1600 * v);
                for (int k = 0; k < 10; k++)
                {
                    float at = 0.1f + (float)rng.NextDouble(), f = 300 + 600 * (float)rng.NextDouble();
                    Synth.Tone(b, at, f, f * 1.7f, 0.12f, 0.002f, 0.03f, 0.03f);
                }
                return b;
            }
            case Sfx.SpellSleep:
            {
                // A slow shimmer stepping down: a lullaby in three notes.
                var b = Synth.Buffer(1.4f);
                float[] notes = { 1174.7f, 987.8f, 784f };
                for (int k = 0; k < notes.Length; k++) Synth.Bell(b, k * 0.18f, notes[k] * v, 0.3f, 0.5f, 1f, 2f, 3f);
                Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 1.4f, 0, 0.4f, 0.4f), 3000, 2f), 0.06f);
                return b;
            }
            case Sfx.SpellDark:
            {
                // A deep breath of shadow sweeping over.
                var b = Synth.Noise(rng, 1.6f, 0, 0.5f, 0.45f);
                Synth.LowPass(b, 500 * v);
                Synth.Saw(b, 0, 65 * v, 49 * v, 0.25f, 0.4f, 0.4f, 0.6f, 0.01f);
                Synth.LowPass(b, 700);
                return b;
            }
            case Sfx.SmokePuff:
            {
                var b = Synth.LowPass(Synth.Noise(rng, 0.7f, 0, 0.01f, 0.18f), 1200 * v);
                Synth.Tone(b, 0, 140 * v, 70 * v, 0.5f, 0.002f, 0.05f, 0.03f);
                return b;
            }
            case Sfx.ComboCover:
            {
                // The shot whistling in for a moment, then a big round clang off the shield's boss, with a thud under it.
                var b = Synth.Buffer(1.0f);
                var whistle = Synth.BandPass(Synth.Noise(rng, 0.2f, 0, 0.16f, 0.02f), 2600 * v, 3f);
                Synth.Mix(b, whistle, 0.5f);
                const float hit = 0.17f;
                Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.25f, 0, 0.001f, 0.02f), 2200 * v, 1f), 0.8f, hit);
                Synth.Bell(b, hit, 640 * v * (0.96f + 0.08f * (float)rng.NextDouble()), 0.5f, 0.22f, 1f, 1.59f, 2.14f, 2.83f, 3.9f);
                Synth.Tone(b, hit, 150 * v, 80 * v, 0.8f, 0.002f, 0.06f, 0.04f);
                return b;
            }
            case Sfx.ComboCheck:
            {
                // The spear's shaft cracking as it takes the charge, the weight of horse and rider stopped dead, steel ringing.
                var b = Synth.Buffer(1.1f);
                Synth.Mix(b, Synth.HighPass(Synth.Noise(rng, 0.1f, 0, 0.0005f, 0.012f), 1500), 1f);
                Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.3f, 0, 0.001f, 0.05f), 900 * v, 1.5f), 0.7f);
                var thump = Synth.LowPass(Synth.Noise(rng, 0.6f, 0, 0.003f, 0.14f), 280);
                Synth.Tone(thump, 0, 120 * v, 45 * v, 1.5f, 0.003f, 0.16f, 0.06f);
                Synth.Mix(b, thump, 1f, 0.02f);
                Synth.Bell(b, 0.02f, 980 * v, 0.3f, 0.16f, 1f, 1.48f, 2.31f, 3.17f);
                Synth.Echo(b, 0.11f, 0.3f, 0.25f);
                return b;
            }
            case Sfx.ComboHorn:
            {
                // Two quick notes of a horn going up a fifth: after them!
                var b = Synth.Buffer(0.75f);
                Synth.Saw(b, 0, 196f * v, 196f * v, 0.4f, 0.03f, 0.1f, 0.04f, 0.003f);
                Synth.Saw(b, 0.15f, 293.7f * v, 293.7f * v, 0.45f, 0.03f, 0.3f, 0.2f, 0.004f);
                Synth.Saw(b, 0.15f, 440.5f * v, 440.5f * v, 0.12f, 0.03f, 0.3f, 0.2f, 0.004f);
                return Synth.LowPass(Synth.LowPass(b, 1700), 2300);
            }
            case Sfx.HelpHorn:
            {
                // Three long calls of a horn far off, each sagging at its end, the last the longest: to me!
                var b = Synth.Buffer(2.3f);
                for (int k = 0; k < 3; k++)
                {
                    float at = k * 0.62f, len = k == 2 ? 0.7f : 0.42f;
                    Synth.Saw(b, at, 174.6f * v, 155.6f * v, 0.42f, 0.05f, len, 0.18f, 0.004f);
                    Synth.Saw(b, at, 261.6f * v, 233.1f * v, 0.16f, 0.05f, len, 0.18f, 0.004f);
                }
                Synth.Echo(b, 0.21f, 0.35f, 0.3f);
                return Synth.LowPass(Synth.LowPass(b, 900), 1200);
            }
            case Sfx.EnemyHorn:
            {
                // A war horn across the field, theirs: two long, low, rough blasts, the second climbing at its end.
                var b = Synth.Buffer(2.4f);
                for (int k = 0; k < 2; k++)
                {
                    float at = k * 0.9f, len = k == 1 ? 0.95f : 0.7f;
                    float to = k == 1 ? 146.8f : 116.5f;
                    Synth.Saw(b, at, 110f * v, to * v, 0.5f, 0.06f, len, 0.22f, 0.006f);
                    Synth.Saw(b, at, 164.8f * v, to * 1.5f * v, 0.2f, 0.06f, len, 0.22f, 0.006f);
                    Synth.Saw(b, at, 55f * v, 55f * v, 0.18f, 0.08f, len, 0.25f, 0.01f);
                }
                Synth.Echo(b, 0.24f, 0.32f, 0.3f);
                return Synth.LowPass(Synth.LowPass(b, 750), 1000);
            }
            case Sfx.ComboPincer:
            {
                // Steel closing from both sides: two rings a moment apart, the second higher, and a short hiss between.
                var b = Synth.Buffer(0.8f);
                for (int k = 0; k < 2; k++)
                {
                    float at = k * 0.075f, hz = (k == 0 ? 1250 : 1700) * v * (0.97f + 0.06f * (float)rng.NextDouble());
                    Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.2f, 0, 0.001f, 0.01f), 3600 * v, 1.2f), 0.8f, at);
                    Synth.Bell(b, at, hz, 0.4f, 0.12f, 1f, 1.48f, 2.31f, 3.17f, 4.02f);
                }
                Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.09f, 0, 0.05f, 0.02f), 5200, 2f), 0.3f);
                return b;
            }
            case Sfx.Ward:
            {
                var b = Synth.Buffer(1.3f);
                Synth.Bell(b, 0, 523.3f * v, 0.4f, 0.6f, 1f, 2.76f, 5.4f);
                Synth.Tone(b, 0, 261.6f * v, 261.6f * v, 0.2f, 0.2f, 0.4f, 1);
                return b;
            }
            case Sfx.Ambush:
            {
                // A sharp war-drum hit and a clashing brass stab: they are on you (or you are on them).
                var b = Synth.Buffer(1.5f);
                var drum = Synth.LowPass(Synth.Noise(rng, 0.6f, 0, 0.002f, 0.12f), 400);
                Synth.Tone(drum, 0, 110, 50, 1.4f, 0.002f, 0.15f, 0.04f);
                Synth.Mix(b, drum, 1f);
                Synth.Mix(b, drum, 0.8f, 0.14f);
                var brass = Synth.Buffer(1.5f);
                foreach (float f in new[] { 146.8f, 207.7f, 293.7f }) // a tritone: something is wrong
                    Synth.Saw(brass, 0.14f, f, f * 0.97f, 0.3f, 0.02f, 0.45f, 0.5f, 0.004f);
                Synth.LowPass(Synth.LowPass(brass, 1600), 2000);
                Synth.Mix(b, brass, 1f);
                return b;
            }
            case Sfx.Promoted:
            {
                var b = Synth.Buffer(1.2f);
                float[] notes = { 392f, 493.9f, 587.3f, 784f };
                for (int k = 0; k < notes.Length; k++) Synth.Pluck(b, rng, k * 0.07f, notes[k], 0.45f, 0.994f);
                Synth.Bell(b, 0.28f, 1568f, 0.2f, 0.4f, 1f, 2.76f);
                return b;
            }
        }
        return Synth.Buffer(0.1f);
    }

    /// <summary>
    /// A weapon landing on a unit: the weapon's own strike (an edge's bite, a point's stab, a club's knock, an arrow's
    /// smack) and how the armour there answers it (plate rings, mail and leather chink and slap, flesh and hide thud).
    /// </summary>
    private static float[] HitOn(HitWeapon w, ArmourSound a, Random rng, float v)
    {
        var b = Synth.Buffer(0.5f);
        // The weapon.
        switch (w)
        {
            case HitWeapon.Slash:
                Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.15f, 0, 0.001f, 0.014f), 2600 * v, 1.2f), 0.8f);
                break;
            case HitWeapon.Stab:
                Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.12f, 0, 0.001f, 0.02f), 1300 * v, 1.5f), 0.7f);
                Synth.Tone(b, 0, 220 * v, 130 * v, 0.5f, 0.001f, 0.03f, 0.02f);
                break;
            case HitWeapon.Crush:
                Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 0.25f, 0, 0.002f, 0.045f), 600), 0.9f);
                Synth.Tone(b, 0, 125 * v, 55 * v, 1.1f, 0.002f, 0.07f, 0.04f);
                break;
            case HitWeapon.Arrow:
                Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.08f, 0, 0.0005f, 0.008f), 1800 * v, 2f), 0.6f);
                break;
        }
        // The armour. Heavier weapons ring plate lower and longer.
        float weight = w switch { HitWeapon.Crush => 0.7f, HitWeapon.Arrow => 1.35f, HitWeapon.Stab => 1.1f, _ => 1f };
        switch (a)
        {
            case ArmourSound.Plate:
            {
                float f = 1050 * v * weight * (0.94f + 0.12f * (float)rng.NextDouble());
                Synth.Bell(b, 0.002f, f, w == HitWeapon.Arrow ? 0.25f : 0.4f, w == HitWeapon.Arrow ? 0.05f : 0.11f, 1f, 1.47f, 2.09f, 2.56f, 3.43f);
                Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.06f, 0, 0.0005f, 0.006f), 4200 * v, 1.5f), 0.4f);
                break;
            }
            case ArmourSound.Mail:
            {
                // Rings jingling and the leather under them taking it.
                for (int k = 0; k < 7; k++)
                {
                    float at = 0.002f + 0.05f * (float)rng.NextDouble();
                    Synth.Bell(b, at, (3400 + 2600 * (float)rng.NextDouble()) * v, 0.09f, 0.025f, 1f, 1.6f);
                }
                Synth.Mix(b, Synth.LowPass(Synth.Noise(rng, 0.12f, 0, 0.001f, 0.025f), 1500), 0.5f);
                Synth.Tone(b, 0, 170 * v, 110 * v, 0.35f / weight, 0.002f, 0.035f, 0.02f);
                break;
            }
            case ArmourSound.Flesh:
            {
                // A wet, meaty thud.
                var thud = Synth.LowPass(Synth.Noise(rng, 0.2f, 0, 0.002f, 0.04f), 700);
                for (int i = 0; i < thud.Length; i++) thud[i] *= 0.6f + 0.4f * MathF.Sin(i * 0.05f);
                Synth.Mix(b, thud, 0.8f);
                Synth.Tone(b, 0, 150 * v / weight, 70 * v / weight, 0.7f, 0.002f, 0.05f, 0.03f);
                Synth.Mix(b, Synth.BandPass(Synth.Noise(rng, 0.09f, 0.008f, 0.002f, 0.015f), 900 * v, 3f), 0.35f);
                break;
            }
        }
        return b;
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
            case Loop.Swarm:
            {
                // Many wings at once: detuned buzzing tones beating against each other, under a rough hiss, the whole
                // swelling and falling as the cloud churns.
                var b = Synth.Buffer(seconds);
                for (int k = 0; k < 14; k++)
                {
                    float f = 150 + 140 * (float)rng.NextDouble();
                    Synth.Saw(b, 0, f, f * (0.97f + 0.06f * (float)rng.NextDouble()), 0.05f, 0.5f, seconds - 1f, 0.5f, 0.02f);
                }
                Synth.LowPass(b, 1400);
                var hiss = Synth.BandPass(Synth.Noise(rng, seconds, 0, 0.001f, 1e6f), 2400, 1.2f);
                for (int i = 0; i < b.Length; i++)
                {
                    float t = Synth.T(i), swell = 0.7f + 0.2f * MathF.Sin(2 * MathF.PI * t / 4.25f) + 0.1f * MathF.Sin(2 * MathF.PI * t / 1.7f + 2);
                    b[i] = (b[i] * (0.8f + 0.2f * MathF.Sin(2 * MathF.PI * 31f * t)) + hiss[i] * 0.25f) * swell;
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
            case Loop.Roar:
            {
                // A host far off: a sea of voices yelling (many vowel-shaped saws), a rumble of feet and a hiss of steel.
                var b = Synth.LowPass(Synth.Brown(rng, seconds), 220);
                for (int i = 0; i < b.Length; i++) b[i] *= 0.5f;
                var voices = Synth.Buffer(seconds);
                for (int k = 0; k < 90; k++)
                {
                    float at = (float)rng.NextDouble() * (seconds - 1.2f), p = 100 + 120 * (float)rng.NextDouble();
                    Synth.Saw(voices, at, p, p * (0.8f + 0.45f * (float)rng.NextDouble()), 0.12f + 0.12f * (float)rng.NextDouble(), 0.15f, 0.3f + 0.5f * (float)rng.NextDouble(), 0.3f, 0.03f);
                }
                var e = (float[])voices.Clone();
                Synth.BandPass(voices, 750, 1.8f);
                Synth.BandPass(e, 1200, 2.2f);
                Synth.Mix(b, voices, 1f);
                Synth.Mix(b, e, 0.6f);
                var steel = Synth.HighPass(Synth.Noise(rng, seconds, 0, 0.001f, 1e6f), 3000);
                for (int i = 0; i < steel.Length; i++) steel[i] *= 0.04f * (0.6f + 0.4f * MathF.Sin(MathF.Tau * Synth.T(i) * 0.7f));
                Synth.Mix(b, steel, 1f);
                return Synth.LowPass(b, 2200);
            }
            case Loop.Town:
            {
                // Folk talking in the street (vowel-shaped buzzes rising and falling), a far hammer, a cart and a dog.
                var b = Synth.LowPass(Synth.Brown(rng, seconds), 600);
                for (int i = 0; i < b.Length; i++) b[i] *= 0.25f;
                for (int k = 0; k < 70; k++) // snatches of talk
                {
                    float at = (float)rng.NextDouble() * (seconds - 0.6f), p = 110 + 130 * (float)rng.NextDouble();
                    var word = Synth.Buffer(0.45f);
                    Synth.Saw(word, 0, p, p * (0.85f + 0.3f * (float)rng.NextDouble()), 0.25f, 0.03f, 0.08f + 0.15f * (float)rng.NextDouble(), 0.08f, 0.03f);
                    var formant = (float[])word.Clone();
                    Synth.BandPass(word, 500 + 400 * (float)rng.NextDouble(), 4f);
                    Synth.BandPass(formant, 1300 + 700 * (float)rng.NextDouble(), 5f);
                    Synth.Mix(word, formant, 0.6f);
                    Synth.LowPass(word, 1800); // across the street, a little dulled
                    Synth.Mix(b, word, 0.4f + 0.5f * (float)rng.NextDouble(), at);
                }
                for (float at = 0.6f; at < seconds - 0.4f; at += 0.6f) // a smith a street away
                    if (at % 4.2f < 2.2f)
                    {
                        var clang = Synth.Buffer(0.3f);
                        Synth.Bell(clang, 0, 1250, 0.3f, 0.06f, 1f, 2.4f, 3.9f);
                        Synth.Mix(b, Synth.LowPass(clang, 2500), 0.35f, at);
                    }
                var cart = Synth.BandPass(Synth.Noise(rng, 2.5f, 0, 0.8f, 0.6f), 260, 1f); // a cart's wheels rolling by
                for (int i = 0; i < cart.Length; i++) cart[i] *= 0.6f + 0.4f * MathF.Sin(Synth.T(i) * 2 * MathF.PI * 3f);
                Synth.Mix(b, cart, 0.5f, 4.5f);
                for (int k = 0; k < 2; k++) // a dog
                {
                    var bark = Synth.Buffer(0.2f);
                    Synth.Saw(bark, 0, 420, 300, 0.4f, 0.005f, 0.04f, 0.06f);
                    Synth.BandPass(bark, 900, 2f);
                    Synth.Mix(b, bark, 0.3f, 2.1f + k * 0.28f);
                }
                return b;
            }
        }
        return Synth.Buffer(1);
    }
}
