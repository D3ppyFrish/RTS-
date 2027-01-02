using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Game.Sound;

/// <summary>
/// Plays the match's sounds (issue #386), only reading the rules' state, never changing it, so replays and
/// lockstep are untouched:
/// <list type="bullet">
/// <item>After every tick (<see cref="AfterTick"/>): the tick's new blows and shots (<see cref="CombatSystem.Shots"/>),
/// deaths (units gone that were hurt), ground and trees landing (<see cref="Rts.Sim.World.PhysicsSystem.Landings"/>),
/// lightning, workers' strokes at their work, and the alerts of the local player's events.</item>
/// <item>Every frame (<see cref="UpdateFrame"/>): the loops under it all (wind, birds by day, crickets by night,
/// rain, fire near the camera, the din of a battle too big to hear blow by blow), and the listener moved with the camera.</item>
/// </list>
/// Sounds in the world come from where they happen, through an <see cref="AudioListener3D"/> a little above the
/// ground the camera looks at, so they pan left and right and fade with distance and zoom. Only what the fog of
/// war shows the player is heard. A tick's sounds are thinned to the nearest few of each kind; the rest of a
/// big fight is heard as the battle loop swelling. The volume is <see cref="SoundSettings"/>.
/// </summary>
public partial class Sounds : Node3D
{
    /// <summary>Players for sounds in the world, reused round-robin (the oldest is cut off when all are busy).</summary>
    private const int Voices = 40;
    /// <summary>The most of one kind started in one tick (blows on units count as one kind, a few more of them), and in all.</summary>
    private const int PerKindPerTick = 3, HitsPerTick = 5, PerTick = 12;
    /// <summary>Metres from the camera's ground point a sound is heard from, at the closest zoom and per metre of zoom.</summary>
    private const float HearNear = 30f, HearPerZoom = 0.7f;

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private CameraRig _rig = null!;
    private AudioListener3D _listener = null!;
    private readonly List<AudioStreamPlayer3D> _voices = new();
    // How much each voice's sound matters, and when it started: a busy voice is only taken for a sound that matters more.
    private readonly List<float> _voiceWeight = new();
    private readonly List<double> _voiceStart = new();
    /// <summary>Sounds dropped because every voice was busy with something that mattered more (for scripted checks).</summary>
    public int Dropped { get; private set; }
    private readonly AudioStreamPlayer[] _music = new AudioStreamPlayer[4];
    private readonly float[] _musicLevel = new float[4];
    // The stingers over the music: two players, so one can ring on as the next starts.
    private readonly AudioStreamPlayer[] _stingers = new AudioStreamPlayer[2];
    private int _nextStinger;
    // A stinger waiting for its beat: which, when (seconds on _now), the bar it lands in.
    private Sting? _stingWaiting;
    private double _stingAt;
    private Sting? _stingPlaying;
    private double _stingStarted = -100;
    private readonly double[] _stingLast = { -100, -100, -100, -100, -100, -100 };
    /// <summary>Stingers played since the match began, by kind (for scripted checks).</summary>
    public Dictionary<Sting, int> Stung { get; } = new();
    // The music ducking under a stinger, and the din and roar ducking under a huge moment (0..1, easing back).
    private float _duck, _hush;
    // The most intensity reached since the last aftermath, and how long it has been quiet since.
    private float _peak, _calmFor;
    // How hard the fighting heard was last frame, to hear the armies come to blows.
    private float _fightWas;
    // Units in a fight round the camera (any side), for the roar of a great host and the climax.
    private int _fighters;
    // Which kind each voice plays, and the most voices busy at once (for scripted checks).
    private readonly List<Sfx> _voiceSfx = new();
    /// <summary>The most world voices busy at once since the match began.</summary>
    public int VoicesPeak { get; private set; }
    // War drummers' charge left as last seen (id -> ticks), bosses heard falling (id -> landed), powers heard.
    private readonly Dictionary<int, int> _drumLeft = new();
    // When each unit last struck or shot (id -> tick), for how many are in the fight round the camera.
    private readonly Dictionary<int, long> _struck = new();
    private readonly List<int> _struckGone = new();
    private readonly Dictionary<int, bool> _bossHeard = new();
    private readonly List<int> _bossGone = new();
    // How fierce things are near the camera (0 calm .. 1 a big fight), what it is easing toward, and its parts.
    private float _intensity, _threat, _townNear;
    private int _enemiesNear;
    private readonly AudioStreamPlayer[] _ui = new AudioStreamPlayer[4];
    private int _nextUi;
    private readonly Dictionary<Loop, AudioStreamPlayer> _loops = new();
    private readonly Dictionary<Loop, float> _loopLevel = new();
    private readonly Random _rng = new(386);

    // The tick's candidates: what, where (metres), how far from the camera's ground point.
    private readonly List<(Sfx Sound, Vector3 At, float Score, float GainDb, float Pitch)> _pending = new();
    private readonly Dictionary<Sfx, int> _startedThisTick = new();
    // Units seen last tick: id -> (where, hurt), to hear them fall.
    private Dictionary<int, (Vector3 At, bool Hurt)> _alive = new(), _aliveNext = new();
    private long _lastSeq, _lastShotTick = -1, _lastBolt = -1, _lastTick = -2;
    private readonly Dictionary<Sfx, double> _uiLast = new();
    // Blows that could not all be played lately: the battle loop's level.
    private float _din;
    private float _fireNear, _fireCheck;
    private double _now;

    /// <summary>Sounds started since the match began, by kind (for scripted checks).</summary>
    public Dictionary<Sfx, int> Played { get; } = new();

    private SpellRenderer? _spells;

    /// <summary>Lets the sounds hear ground that magic moves (see <see cref="SpellRenderer"/>).</summary>
    public void Follow(SpellRenderer spells) => _spells = spells;

    private SplashRenderer? _splashes;
    private double _nextWade;

    /// <summary>Lets the sounds hear those who wade and fall into water (see <see cref="SplashRenderer"/>).</summary>
    public void Follow(SplashRenderer splashes) => _splashes = splashes;

    /// <summary>What was heard of those in the water since the last tick: every splash, and now and then a step through it.</summary>
    private void Splashes()
    {
        if (_splashes == null) return;
        foreach (var (at, hard) in _splashes.Heard)
        {
            if (hard > 0f) Want(Sfx.Splash, at, Mathf.Lerp(-9f, -1f, hard), Mathf.Lerp(1.25f, 0.9f, hard));
            else if (_now >= _nextWade)
            {
                _nextWade = _now + 0.11;
                Want(Sfx.Wade, at);
            }
        }
        _splashes.Heard.Clear();
    }

    /// <summary>Those knocked off their feet hitting the ground (UnitRenderer.Downs.cs), a big one deeper and louder.</summary>
    private void Downed()
    {
        if (UnitRenderer.Live is not { } units) return;
        foreach (var (at, size, steel) in units.DownsHeard)
            Want(steel ? Sfx.ArmourFall : Sfx.BodyFall, at, Mathf.Clamp(3f * (size - 1f), -3f, 6f), Mathf.Clamp(1.1f - 0.25f * (size - 1f), 0.6f, 1.15f));
        units.DownsHeard.Clear();
    }

    /// <summary>Those whose nerve goes crying out as they break (UnitRenderer.Panic.cs), the bigger the deeper.</summary>
    private void Panicked()
    {
        if (UnitRenderer.Live is not { } units) return;
        foreach (var (at, size, mounted) in units.PanicsHeard)
            Want(Sfx.PanicCry, at, 0f, mounted ? 1f : Mathf.Clamp(1.15f - 0.3f * (size - 1f), 0.6f, 1.25f));
        units.PanicsHeard.Clear();
    }

    /// <summary>Those knocked off balance grunting, and the sick coughing (UnitRenderer.Ails.cs), the bigger the deeper.</summary>
    private void Ailing()
    {
        if (UnitRenderer.Live is not { } units) return;
        foreach (var (what, at, size) in units.AilsHeard)
            Want(what == UnitRenderer.AilMoment.Cough ? Sfx.Cough : Sfx.Grunt, at, 0f, Mathf.Clamp(1.15f - 0.3f * (size - 1f), 0.6f, 1.25f));
        units.AilsHeard.Clear();
    }

    /// <summary>What soldiers do between fights (UnitRenderer.Chores.cs): torches thrown and come down, doors kicked in, a ruin's stones thrown aside, a find.</summary>
    private void Choring()
    {
        if (UnitRenderer.Live is not { } units) return;
        foreach (var (what, at, size) in units.ChoresHeard)
            switch (what)
            {
                case UnitRenderer.ChoreMoment.Hurled: Want(Sfx.Whoosh, at, -4f, 1.5f); break;
                case UnitRenderer.ChoreMoment.Landed: Want(Sfx.CatchFire, at, 0f, 0.9f); break;
                case UnitRenderer.ChoreMoment.Kicked: Want(Sfx.Chop, at, 2f, Mathf.Clamp(0.72f - 0.1f * (size - 1f), 0.5f, 0.8f)); break;
                case UnitRenderer.ChoreMoment.StoneTossed: Want(Sfx.StoneDrop, at, -3f, 1.35f); break;
                case UnitRenderer.ChoreMoment.Heaved: Want(Sfx.Pry, at, -2f, 0.9f); break;
                case UnitRenderer.ChoreMoment.Found: Want(Sfx.Ward, at, 0f, 1.5f); break;
            }
        units.ChoresHeard.Clear();
    }

    /// <summary>Those caught in a web or by roots, and those tearing loose of them (UnitRenderer.Snares.cs).</summary>
    private void Snared()
    {
        if (UnitRenderer.Live is not { } units) return;
        foreach (var (at, kind, freed) in units.SnaresHeard)
            if (kind is Detail.DetailedUnits.SnareKind.Web or Detail.DetailedUnits.SnareKind.Roots)
                Want(freed ? Sfx.TearFree : kind == Detail.DetailedUnits.SnareKind.Web ? Sfx.WebCatch : Sfx.RootGrip, at);
        units.SnaresHeard.Clear();
    }

    /// <summary>The hive bursting out of the ground and its shells splitting (UnitRenderer.Hive.cs), and treants putting their roots down and tearing them up (UnitRenderer.Rooting.cs).</summary>
    private void Hive()
    {
        if (UnitRenderer.Live is not { } units) return;
        foreach (var (what, at) in units.HiveHeard)
            Want(what == UnitRenderer.HiveMoment.Sprang ? Sfx.HiveBurst : Sfx.ShellSplit, at, 0f, what switch { UnitRenderer.HiveMoment.Out => 1.12f, UnitRenderer.HiveMoment.Crumbled => 1.35f, _ => 1f });
        units.HiveHeard.Clear();
        foreach (var (at, up) in units.RootsHeard) Want(up ? Sfx.TearFree : Sfx.RootGrip, at, 0f, up ? 0.72f : 0.8f);
        units.RootsHeard.Clear();
    }

    /// <summary>Doors opening for those who walk out and falling shut (DoorRenderer.cs), the dead and the trees climbing out of the ground, one changing as it evolves, feet on a deck and on the shore (UnitRenderer.Arrivals.cs).</summary>
    private void Comings()
    {
        if (UnitRenderer.Live is not { } units) return;
        foreach (var (what, at, size) in units.ArrivalsHeard)
            switch (what)
            {
                case UnitRenderer.Arrival.Shut: Want(Sfx.Hammer, at, -8f, 0.5f); break; // a door fallen shut
                case UnitRenderer.Arrival.Grave or UnitRenderer.Arrival.Back: Want(Sfx.HiveBurst, at, -4f, 0.72f); break;
                case UnitRenderer.Arrival.Wood: Want(Sfx.Grow, at, 0f, 0.8f); break;
                case UnitRenderer.Arrival.Evolved: Want(Sfx.Ward, at, 0f, Mathf.Clamp(1.3f - 0.15f * size, 0.8f, 1.25f)); break;
                case UnitRenderer.Arrival.Aboard: Want(Sfx.Hammer, at, -7f, 0.62f); break; // feet on the deck
                case UnitRenderer.Arrival.Ashore: Want(Sfx.BodyFall, at, -9f, 1.3f); break;
            }
        units.ArrivalsHeard.Clear();
    }

    /// <summary>Those catching fire: the flames taking hold and a cry; and going out: a hiss of steam in water, a last breath of it otherwise (UnitRenderer.Burns.cs).</summary>
    private void Burnt()
    {
        if (UnitRenderer.Live is not { } units) return;
        foreach (var (at, size, voice, what) in units.BurnsHeard)
        {
            float pitch = Mathf.Clamp(1.12f - 0.2f * (size - 1f), 0.6f, 1.25f);
            if (what == UnitRenderer.BurnSound.Doused) Want(Sfx.Melt, at, 0f, 1.15f * pitch);
            if (what != UnitRenderer.BurnSound.Caught) continue;
            Want(Sfx.CatchFire, at, 0f, pitch);
            if (voice) Want(Sfx.PanicCry, at, 1f, 1.06f * pitch);
        }
        units.BurnsHeard.Clear();
    }

    /// <summary>
    /// The rockmaws and the ground they go through: claws in the dirt as one digs in, a grumble under the turf that comes
    /// along with it, and the burst. Those driven up by a listening post come up with less of a bang.
    /// </summary>
    private void Burrowers(long tick, float bs)
    {
        var u = _sim.Units;
        foreach (var d in _sim.Monsters.Delves)
        {
            // Each on its own beat, so two side by side do not sound as one.
            long beat = tick + d.Id * 5L;
            if (beat % (d.Under ? 13 : 9) != 0) continue;
            int i = u.IndexOf(d.Id);
            if (i < 0 || !_fog.Sees(u.X[i].FloorToInt(), u.Z[i].FloorToInt())) continue;
            Want(d.Under ? Sfx.MawChurn : Sfx.MawDig, new Vector3(u.X[i].ToFloat(), u.Y[i] + 0.5f, u.Z[i].ToFloat()) * bs);
        }
        foreach (var (x, y, z, at, burst) in _sim.Monsters.Ups)
            if (at == tick && _fog.Sees(x, z)) Want(Sfx.MawBurst, new Vector3(x + 0.5f, y + 1f, z + 0.5f) * bs, burst ? 0f : -4f, burst ? 1f : 1.12f);
    }

    /// <summary>Mines under walls: the pick heard through the ground by those who dig it, see its mouth or have heard it; then,
    /// once fired, the rush of the props catching and their low roar and creak until the wall comes down (the fall itself is
    /// <see cref="Collapses"/>).</summary>
    private void Galleries(long tick, float bs)
    {
        int me = _fog.Player;
        foreach (var g in _sim.Economy.Galleries)
        {
            bool knows = g.Owner == me || g.Heard(me) || _fog.Sees(g.MouthX, g.MouthZ);
            if (!knows) continue;
            var (hx, hy, hz) = g.Heart;
            var heart = new Vector3(hx + 0.5f, hy + 0.5f, hz + 0.5f) * bs;
            if (g.Stage == Rts.Sim.Economy.GalleryStage.Digging)
            {
                if (tick - g.WorkedAt > 2 || (tick + g.Id * 7L) % 11 != 0) continue;
                var at = g.Steps[0];
                foreach (var st in g.Steps) if (st.Done) at = st;
                Want(Sfx.MineDig, new Vector3(at.X + 0.5f, at.Low + 0.5f, at.Z + 0.5f) * bs, -3f, 0.9f + 0.2f * (float)_rng.NextDouble());
            }
            else if (tick == g.FiredAt + 1) Want(Sfx.CatchFire, heart, 2f, 0.7f);
            else if ((tick - g.FiredAt) % 28 == 0) Want(Sfx.PropsBurn, heart, tick > g.BurnsAt - 3 * 20 ? 3f : 0f, 0.9f + 0.15f * (float)_rng.NextDouble());
        }
    }

    /// <summary>The oozes: the squelch of one creeping along, an arm of it coming down, and what becomes of them and of those they swallow. The bigger, the deeper.</summary>
    private void Oozes(long tick, float bs)
    {
        var u = _sim.Units;
        var defs = _sim.Content.Units;
        for (int i = 0; i < u.Count; i++)
        {
            var def = defs[u.Def[i]];
            if (def.Ooze == null || (tick + u.Id[i] * 7L) % 17 != 0 || (u.X[i] == u.PrevX[i] && u.Z[i] == u.PrevZ[i])) continue;
            if (_fog.Sees(u.X[i].FloorToInt(), u.Z[i].FloorToInt())) Want(Sfx.OozeCreep, Of(i), pitch: Deep(def));
        }
        foreach (var s in _sim.Combat.Shots)
            if (s.Tick == tick && !s.Dropped && u.IndexOf(s.Attacker) is int a and >= 0 && defs[u.Def[a]] is { Ooze: not null } by && _fog.Sees(s.ToX.FloorToInt(), s.ToZ.FloorToInt()))
                Want(Sfx.OozeSlap, new Vector3(s.ToX.ToFloat(), s.ToY + 1, s.ToZ.ToFloat()) * bs, pitch: Deep(by));
        foreach (var m in _sim.Combat.OozeMoments)
        {
            int x = m.X.FloorToInt(), z = m.Z.FloorToInt();
            if (m.Tick != tick || m.Kind == OozeMoment.Freed || !_fog.Sees(x, z)) continue;
            Want(m.Kind switch { OozeMoment.Split => Sfx.OozeSplit, OozeMoment.Burnt => Sfx.OozeBoil, OozeMoment.Swallowed => Sfx.OozeGulp, _ => Sfx.OozeBelch },
                new Vector3(m.X.ToFloat(), m.Y + 0.5f, m.Z.ToFloat()) * bs);
        }
        Vector3 Of(int i) => new Vector3(u.X[i].ToFloat(), u.Y[i] + 0.5f, u.Z[i].ToFloat()) * bs;
        static float Deep(Rts.Sim.Units.UnitDef def) => def.MaxHp >= 200 ? 0.86f : def.MaxHp >= 80 ? 1.05f : 1.35f;
    }

    public void Init(Simulation sim, FogOfWar fog, CameraRig rig)
    {
        _sim = sim;
        _fog = fog;
        _rig = rig;
        SoundSettings.Load();
        SoundSettings.Apply(); // makes the buses the players below play on
        // The sounds and the music take a second or so to write: that is done beside the game, which goes on
        // silent until they are ready (see Ready), rather than holding up the match's first frame.
        _making ??= System.Threading.Tasks.Task.Run(() =>
        {
            SoundBank.Make();
            MusicBank.Make();
        });
        _listener = new AudioListener3D();
        AddChild(_listener);
        _listener.MakeCurrent();
        for (int i = 0; i < Voices; i++)
        {
            var p = new AudioStreamPlayer3D
            {
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
                UnitSize = 14f,
                MaxDb = 0f,
                AttenuationFilterCutoffHz = 6000f,
                AttenuationFilterDb = -12f,
                DopplerTracking = AudioStreamPlayer3D.DopplerTrackingEnum.Disabled,
                Bus = SoundSettings.Bus(SoundGroup.Effects),
            };
            AddChild(p);
            _voices.Add(p);
            _voiceWeight.Add(0);
            _voiceStart.Add(0);
            _voiceSfx.Add(Sfx.Death);
        }
        for (int i = 0; i < _ui.Length; i++)
        {
            _ui[i] = new AudioStreamPlayer { Bus = SoundSettings.Bus(SoundGroup.Effects) };
            AddChild(_ui[i]);
        }
        foreach (Loop l in Enum.GetValues<Loop>())
        {
            var p = new AudioStreamPlayer
            {
                VolumeDb = -80f,
                Bus = SoundSettings.Bus(l == Loop.Battle ? SoundGroup.Effects : SoundGroup.Ambience),
            };
            AddChild(p);
            _loops[l] = p;
            _loopLevel[l] = 0;
        }
        // The music's layers start together and are the same length, so they stay in step whatever is faded in.
        // On a bus of their own under the music's, which ducks a little under loud fighting (a compressor keyed by the
        // effects), so blows stay clear over it; the stingers play on the music's own bus, over the ducking.
        string bed = MusicBed();
        for (int l = 0; l < _music.Length; l++)
        {
            _music[l] = new AudioStreamPlayer { VolumeDb = -80f, Bus = bed };
            AddChild(_music[l]);
        }
        for (int k = 0; k < _stingers.Length; k++)
        {
            _stingers[k] = new AudioStreamPlayer { Bus = SoundSettings.Bus(SoundGroup.Music) };
            AddChild(_stingers[k]);
        }
        _lastSeq = sim.Events.NextSeq - 1;
        _lastShotTick = sim.Tick - 1;
        _lastTick = sim.Tick - 1;
        Limit();
        Ready();
    }

    private static System.Threading.Tasks.Task? _making;
    private bool _ready;

    /// <summary>
    /// Once the sounds are written: makes their streams, starts the loops and the music. False until then (checked
    /// every tick and frame; a match that starts with the bank already made is ready at once).
    /// </summary>
    private bool Ready()
    {
        if (_ready) return true;
        if (_making is { IsCompleted: false } && !SoundBank.Ready) return false;
        _making?.Wait(); // done: rethrows if writing failed
        bool fresh = !SoundBank.Ready;
        SoundBank.Build();
        MusicBank.Finish();
        foreach (var (l, p) in _loops)
        {
            p.Stream = SoundBank.LoopOf(l);
            p.Play((float)(_rng.NextDouble() * 4)); // not every loop from its start together
        }
        // The music's layers start together and are the same length, so they stay in step whatever is faded in.
        for (int l = 0; l < _music.Length; l++) _music[l].Stream = MusicBank.Layer((MusicLayer)l);
        foreach (var m in _music) m.Play();
        _ready = true;
        if (fresh)
            GD.Print($"Sound bank made in {SoundBank.BuildMs:F0} ms, music in {MusicBank.BuildMs:F0} ms, off the main thread " +
                     $"(layer peaks {MusicBank.Peaks[0]:F2} {MusicBank.Peaks[1]:F2} {MusicBank.Peaks[2]:F2} {MusicBank.Peaks[3]:F2}, all together {MusicBank.Peaks[4]:F2})");
        return true;
    }

    /// <summary>
    /// A limiter on the master bus, so a big fight right under the camera gets louder without ever clipping.
    /// </summary>
    private static void Limit()
    {
        int master = AudioServer.GetBusIndex("Master");
        for (int i = 0; i < AudioServer.GetBusEffectCount(master); i++)
            if (AudioServer.GetBusEffect(master, i) is AudioEffectHardLimiter) return;
        AudioServer.AddBusEffect(master, new AudioEffectHardLimiter { CeilingDb = -1f, PreGainDb = 0f, Release = 0.1f });
        // The effects glued by a gentle compressor first, so a hundred blows at once swell without slamming the limiter.
        int fx = AudioServer.GetBusIndex(SoundSettings.Bus(SoundGroup.Effects));
        if (fx >= 0 && AudioServer.GetBusEffectCount(fx) == 0)
            AudioServer.AddBusEffect(fx, new AudioEffectCompressor { Threshold = -12f, Ratio = 3f, AttackUs = 8000f, ReleaseMs = 220f, Gain = 5f });
    }

    /// <summary>The bus the music's layers play on: under the music's, ducking under loud effects. Made once.</summary>
    private static string MusicBed()
    {
        const string name = "MusicBed";
        if (AudioServer.GetBusIndex(name) >= 0) return name;
        AudioServer.AddBus();
        int i = AudioServer.BusCount - 1;
        AudioServer.SetBusName(i, name);
        AudioServer.SetBusSend(i, SoundSettings.Bus(SoundGroup.Music));
        AudioServer.AddBusEffect(i, new AudioEffectCompressor
        {
            Threshold = -22f, Ratio = 2.5f, AttackUs = 20000f, ReleaseMs = 600f, Gain = 0f,
            Sidechain = SoundSettings.Bus(SoundGroup.Effects),
        });
        return name;
    }

    /// <summary>The camera's ground point, in metres.</summary>
    private Vector3 Focus => _rig.Position;

    private float HearRange => HearNear + _rig.Distance * HearPerZoom;

    /// <summary>Hears what happened in the tick that just ran. Call after every <see cref="Simulation.Step"/>.</summary>
    public void AfterTick()
    {
        _pending.Clear();
        long tick = _sim.Tick - 1;
        if (!Ready() || tick != _lastTick + 1)
        {
            // Ticks run without us (a saved game played back): catch up without a burst of old sounds.
            _lastTick = tick;
            _lastShotTick = tick;
            _lastSeq = _sim.Events.NextSeq - 1;
            _alive.Clear();
            return;
        }
        _lastTick = tick;
        float bs = ChunkMesher.BlockSize;
        var u = _sim.Units;
        var defs = _sim.Content.Units;

        // Blows and shots: each new one is heard where it lands, a bow also where it was loosed.
        int blows = 0;
        foreach (var shot in _sim.Combat.Shots)
        {
            if (shot.Tick <= _lastShotTick) continue;
            _struck[shot.Attacker] = shot.Tick;
            int fx = shot.FromX.FloorToInt(), fz = shot.FromZ.FloorToInt(), tx = shot.ToX.FloorToInt(), tz = shot.ToZ.FloorToInt();
            bool seenFrom = _fog.Sees(fx, fz), seenTo = _fog.Sees(tx, tz);
            if (!seenFrom && !seenTo) continue;
            var from = new Vector3(shot.FromX.ToFloat(), shot.FromY + 1, shot.FromZ.ToFloat()) * bs;
            var to = new Vector3(shot.ToX.ToFloat(), shot.ToY + 1, shot.ToZ.ToFloat()) * bs;
            if (shot.Dropped)
            {
                Want(Sfx.StoneDrop, to);
                continue;
            }
            int a = u.IndexOf(shot.Attacker);
            var def = a >= 0 ? defs[u.Def[a]] : null;
            Sfx cast = def?.Lightning == true ? Sfx.Zap : Sfx.MagicBolt;
            if (!shot.Ranged)
            {
                blows++;
                // Stopped on a weapon or a shield (UnitRenderer.Meetings.cs): steel rings on steel, anything else knocks.
                if (UnitRenderer.Live?.MeetingOf(shot) is { Stopped: true } met)
                {
                    if (met.Quiet) continue;
                    bool two = met.Kind == MeetKind.Clashed;
                    float tone = 0.94f + 0.12f * ((shot.Attacker * 7 + shot.Tick) % 5) / 4f;
                    if (met.Sparks) Want(Sfx.SwordClash, met.Point, gainDb: two ? 1f : -1f, pitch: tone * (two ? 0.96f : 1.05f));
                    else Want(Sfx.ShieldBlock, met.Point, gainDb: -2f, pitch: tone * (met.Kind == MeetKind.Shielded ? 1f : 1.25f));
                }
                else if (shot.Blocked) Want(Sfx.ShieldBlock, to);
                else Landed(shot, def, to, false);
                continue;
            }
            if (shot.Splash)
            {
                Want(def?.Role == UnitRole.Caster ? cast : Sfx.BowRelease, from);
                Want(Sfx.Blast, to); // heard as it is loosed: close enough to its landing a moment later
                continue;
            }
            if (def?.Role == UnitRole.Caster) Want(cast, from);
            else if (seenFrom) Want(Sfx.BowRelease, from);
            if (seenTo)
            {
                if (shot.Blocked) Want(Sfx.ShieldBlock, to);
                else Landed(shot, def, to, true);
            }
        }
        _lastShotTick = tick;

        // Ground that magic moved going back as it was: a wall coming down, a chasm heaving shut, ice breaking up, a
        // flood draining (their coming is heard with the other spells, below); and trees springing up, a sapling
        // grown more softly than a grove called up.
        if (_spells != null)
            foreach (var shift in _spells.Shifts)
            {
                if (shift.Born != tick) continue;
                Sfx? heard = shift.Kind switch
                {
                    SpellRenderer.Kind.WallFall => Sfx.EarthCrumble,
                    SpellRenderer.Kind.ChasmClose => Sfx.EarthHeave,
                    SpellRenderer.Kind.IceThaw => Sfx.IceBreak,
                    SpellRenderer.Kind.FloodDrain => Sfx.Drain,
                    SpellRenderer.Kind.TreeGrow => Sfx.Grow,
                    _ => null,
                };
                if (heard is not { } sfx) continue;
                var mid = (shift.From + shift.To) * 0.5f;
                if (!_fog.Sees(Mathf.FloorToInt(mid.X / bs), Mathf.FloorToInt(mid.Z / bs))) continue;
                bool sapling = shift.Kind == SpellRenderer.Kind.TreeGrow && shift.Trees.Count > 0 && shift.Trees[0].How == Sprout.Sapling;
                Want(sfx, mid + Vector3.Up * bs, sapling ? -7f : 0f, sapling ? 1.25f : 1f);
            }

        // Heals: a soft chime where the healed stands.
        foreach (var heal in _sim.Combat.Heals)
            if (heal.Tick == tick && _fog.Sees(heal.ToX.FloorToInt(), heal.ToZ.FloorToInt()))
                Want(Sfx.Heal, new Vector3(heal.ToX.ToFloat(), heal.ToY + 1, heal.ToZ.ToFloat()) * bs);

        Specials(tick, bs);

        // Deaths: a unit seen hurt last tick and gone now fell.
        _aliveNext.Clear();
        for (int i = 0; i < u.Count; i++)
        {
            if (!_fog.Shows(i)) continue;
            var at = new Vector3(u.X[i].ToFloat(), u.Y[i] + 0.5f, u.Z[i].ToFloat()) * bs;
            _aliveNext[u.Id[i]] = (at, u.Hp[i] < _sim.MaxHpOf(i));
            Work(i, at, tick);
            // A lizard's tail shed this very tick (CombatSystem.ShedTail.cs).
            if (u.TailWait[i] > 0 && _sim.Economy.ShedTail(u.Owner[i]) is { } shed && u.TailWait[i] == shed.Wait) Want(Sfx.TailTear, at);
        }
        // The town's craftsmen at their benches (TownLife.Crafts.cs).
        foreach (var bench in TownLife.AtBench)
            if (Strikes(bench.Work, bench.Id, tick)) Stroke(bench.Work, bench.At);
        foreach (var (id, seen) in _alive)
            if (seen.Hurt && !_aliveNext.ContainsKey(id) && u.IndexOf(id) < 0) Want(Sfx.Death, seen.At);
        (_alive, _aliveNext) = (_aliveNext, _alive);

        // Ground and trees coming down, and pieces of buildings: timber cracks and clatters, stone booms and
        // tumbles, the bigger the piece the deeper.
        foreach (var l in _sim.Physics.Landings)
        {
            if (!_fog.Sees(l.X, l.Z)) continue;
            var at = new Vector3(l.X + 0.5f, l.Y + 0.5f, l.Z + 0.5f) * bs;
            if (l.Section == 0) Want(Sfx.TreeFall, at);
            else if (l.Splash) Want(Sfx.Splash, at);
            else if (l.Building && l.Blocks >= 3)
                Want(Timber(l.Of) ? Sfx.TimberCrash : Sfx.MasonryCrash, at, Mathf.Clamp(l.Blocks / 10f - 3f, -3f, 3f), Mathf.Clamp(1.2f - l.Blocks / 70f, 0.8f, 1.2f));
            else Want(l.Broke || l.Blocks >= 12 ? Sfx.Rumble : Sfx.StoneDrop, at);
        }
        Splashes();
        Downed();
        Panicked();
        Ailing();
        Choring();
        Snared();
        Hive();
        Comings();
        Burnt();
        Burrowers(tick, bs);
        Galleries(tick, bs);
        Oozes(tick, bs);
        Collapses(tick, bs);

        // Lightning: thunder wherever it fell in sight, loud near and rolling far off.
        foreach (var s in _sim.Lightning.Recent)
        {
            if (s.Tick <= _lastBolt || s.Tick > tick) continue;
            _lastBolt = s.Tick;
            if (_fog.Sees(s.X, s.Z)) PlayUi(Sfx.Thunder, 0.9f, minGap: 0.5);
        }

        // The local player's alerts.
        foreach (var e in _sim.Events.After(_lastSeq, PlayerControl.LocalPlayer)) Alert(e);
        _lastSeq = _sim.Events.NextSeq - 1;

        StartPending(blows);
    }

    /// <summary>
    /// A blow or a shot that landed on something: on a unit, by its weapon and the armour where it struck (steel rings
    /// on plate, chinks on mail and leather, thuds into flesh), heavier and lower the bigger a share of the target's life
    /// it took, with a deep thump under the heaviest; on a building or a machine, the weapon on wood.
    /// </summary>
    private void Landed(Shot shot, Rts.Sim.Units.UnitDef? by, Vector3 to, bool ranged)
    {
        var u = _sim.Units;
        int t = shot.Target != 0 ? u.IndexOf(shot.Target) : -1;
        var weapon = ranged ? HitWeapon.Arrow : by?.Attack switch { AttackKind.Pierce => HitWeapon.Stab, AttackKind.Crush => HitWeapon.Crush, _ => HitWeapon.Slash };
        if (shot.Target == 0 || shot.Part is not { } part)
        {
            // A building, a miss, or the ground.
            Want(ranged ? Sfx.ArrowHit : weapon switch { HitWeapon.Stab => Sfx.SpearThrust, HitWeapon.Crush => Sfx.Crush, _ => Sfx.SwordClash }, to);
            return;
        }
        // A unit gone this tick took its death blow: as heavy as they come.
        float share = t >= 0 ? shot.Damage / (float)Math.Max(1, _sim.MaxHpOf(t)) : 1f;
        var def = t >= 0 ? _sim.Content.Units[u.Def[t]] : null;
        if (def != null && def.Machine)
        {
            Want(ranged ? Sfx.ArrowHit : Sfx.ShieldBlock, to);
            return;
        }
        float weight = Math.Clamp(share * 2.5f, 0, 1); // a quarter of its life or more: full weight
        Want(SoundBank.Hit(weapon, ArmourOf(def, part)), to, gainDb: -2f + 4f * weight, pitch: 1.04f - 0.14f * weight);
        if (share >= 0.25f && shot.Damage > 0) Want(Sfx.HeavyImpact, to, gainDb: -3f + 3f * weight);
    }

    /// <summary>How the armour on that part of a unit of that type sounds when struck.</summary>
    public static ArmourSound ArmourOf(Rts.Sim.Units.UnitDef? def, BodyPart part)
    {
        int armour = def?.ArmourOn(part) ?? 0;
        return armour >= 3 ? ArmourSound.Plate : armour >= 1 ? ArmourSound.Mail : ArmourSound.Flesh;
    }

    /// <summary>
    /// The tick's set pieces: heroes' finishing blows, bosses gathering themselves and their moves landing, elemental
    /// combos, terrain spells and the spells the clans and the fey cast, each heard where it happens if it is seen.
    /// </summary>
    private void Specials(long tick, float bs)
    {
        var c = _sim.Combat;
        Vector3 At(Fix64 x, int y, Fix64 z) => new Vector3(x.ToFloat(), y + 1, z.ToFloat()) * bs;
        Vector3 AtCell(int x, int y, int z) => new Vector3(x + 0.5f, y + 1, z + 0.5f) * bs;
        bool Seen(Fix64 x, Fix64 z) => _fog.Sees(x.FloorToInt(), z.FloorToInt());

        foreach (var f in c.Finishes)
            if (f.Tick == tick && Seen(f.X, f.Z)) Want(Sfx.Finisher, At(f.X, f.Y, f.Z), gainDb: f.Boss ? 3f : 0f, pitch: f.Boss ? 0.85f : 1f);
        // Soldiers teaming up on combo moves (CombatSystem.Combos.cs): each has a sound of its own. One horn for all who
        // go in for the same rider; a finisher is the heroes' finishing blow, quicker and lighter, heavier when it kills.
        int horned = 0;
        foreach (var m in c.Combos)
        {
            if (m.Tick != tick || !Seen(m.X, m.Z)) continue;
            var at = At(m.X, m.Y, m.Z);
            switch (m.Kind)
            {
                case ComboKind.ShieldCover: Want(Sfx.ComboCover, at); break;
                case ComboKind.SpearCheck: Want(Sfx.ComboCheck, at); break;
                case ComboKind.CounterCharge:
                    if (m.Target != horned) Want(Sfx.ComboHorn, at);
                    horned = m.Target;
                    break;
                case ComboKind.Pincer: Want(Sfx.ComboPincer, at); break;
                default:
                    Want(Sfx.Finisher, at, gainDb: m.Killed ? -1f : -4f, pitch: m.Killed ? 1.08f : 1.25f);
                    break;
            }
        }
        foreach (var w in c.Windups)
            if (w.Began == tick && Seen(w.X, w.Z))
            {
                // Stretched to the move's own wind-up, so the swell peaks as it lands.
                float seconds = (w.Lands - w.Began) / (float)Simulation.TicksPerSecond;
                Want(Sfx.BossWindup, At(w.X, w.Y, w.Z), gainDb: 2f, pitch: Mathf.Clamp(0.8f / Math.Max(0.3f, seconds), 0.7f, 1.4f));
            }
        foreach (var l in c.Landings)
            if (l.Tick == tick && Seen(l.X, l.Z)) Want(Sfx.BossSlam, At(l.X, l.Y, l.Z), gainDb: 2f);
        foreach (var r in c.Reactions)
            if (r.Tick == tick && Seen(r.ToX, r.ToZ))
                Want(r.Kind switch { ReactionKind.Conduct => Sfx.Conduct, ReactionKind.Freeze => Sfx.Freeze, ReactionKind.Shatter => Sfx.Shatter, _ => Sfx.Melt }, At(r.ToX, r.ToY, r.ToZ));

        var sp = _sim.Spells;
        foreach (var w in sp.Walls) if (w.Raised == tick) SpellAt(Sfx.SpellEarth, w.Blocks);
        foreach (var i in sp.IceBridges) if (i.Frozen == tick) SpellAt(Sfx.Freeze, i.Blocks);
        foreach (var ch in sp.Chasms) if (ch.Opened == tick) SpellAt(Sfx.SpellEarth, ch.Blocks);
        foreach (var fl in sp.Floods) if (fl.Flooded == tick) SpellAt(Sfx.SpellWater, fl.Blocks);
        foreach (var s in c.Sleeps) if (s.Cast == tick && _fog.Sees(s.X, s.Z)) Want(Sfx.SpellSleep, AtCell(s.X, s.Y, s.Z));
        foreach (var p in c.Palls) if (p.Cast == tick && _fog.Sees(p.X, p.Z)) Want(Sfx.SpellDark, AtCell(p.X, p.Y, p.Z));
        foreach (var k in c.Clouds) if (k.Thrown == tick && Seen(k.X, k.Z)) Want(Sfx.SmokePuff, At(k.X, k.Y, k.Z));
        foreach (var w in c.Runes) if (w.Carved == tick && _fog.Sees(w.X, w.Z)) Want(Sfx.Ward, AtCell(w.X, w.Y, w.Z));
        BigMoments(tick, bs);
    }

    /// <summary>
    /// The moments a battle turns on, each heard where it happens and answered by the music: a faction power coming
    /// down (rising to its landing, then a huge boom), a boss's death roar and its body hitting the ground, and a war
    /// drummer beating the charge (a war cry, and the horns).
    /// </summary>
    private void BigMoments(long tick, float bs)
    {
        int me = PlayerControl.LocalPlayer;
        foreach (var call in _sim.Powers.Calls)
        {
            if (!_fog.Sees(call.X, call.Z)) continue;
            var at = new Vector3(call.X + 0.5f, call.Y + 1, call.Z + 0.5f) * bs;
            if (call.Called == tick)
            {
                float seconds = (call.Lands - call.Called) / (float)Simulation.TicksPerSecond;
                Want(Sfx.PowerRise, at, 2f, Mathf.Clamp(2.1f / Math.Max(0.5f, seconds), 0.5f, 1.6f));
            }
            if (call.Lands == tick)
            {
                Want(Sfx.PowerLand, at, 3f);
                Moment(Sting.Power, at);
            }
        }
        // Grand spells: rising while the caster channels, a boom as it lands, and each meteor's and bolt's crash.
        foreach (var rit in _sim.GrandSpells.Rituals)
        {
            if (!_fog.Sees(rit.X, rit.Z) && !_fog.Sees(rit.CasterX, rit.CasterZ)) continue;
            var at = new Vector3(rit.X + 0.5f, rit.Y + 1, rit.Z + 0.5f) * bs;
            if (rit.Started == tick)
            {
                float seconds = (rit.Lands - rit.Started) / (float)Simulation.TicksPerSecond;
                Want(Sfx.PowerRise, new Vector3(rit.CasterX + 0.5f, rit.CasterY + 1, rit.CasterZ + 0.5f) * bs, 2f, Mathf.Clamp(2.1f / Math.Max(0.5f, seconds), 0.5f, 1.6f));
            }
            if (rit.Lands == tick)
            {
                Want(Sfx.PowerLand, at, 3f);
                Moment(Sting.Power, at);
            }
            foreach (var s in rit.Strikes)
                if (s.Tick == tick && s.X >= 0) Want(rit.Kind == Rts.Sim.Content.GrandSpellKind.Storm ? Sfx.Zap : Sfx.PowerLand, new Vector3(s.X + 0.5f, s.Y + 1, s.Z + 0.5f) * bs, 1.2f, 1.3f);
        }
        if (UnitRenderer.Live is { } r)
        {
            foreach (var f in r.BossFalls)
            {
                var at = new Vector3(f.X + 0.5f, f.Ground + 1.5f, f.Z + 0.5f) * bs;
                bool seen = _fog.Sees((int)MathF.Floor(f.X), (int)MathF.Floor(f.Z));
                if (!_bossHeard.TryGetValue(f.Id, out bool landed))
                {
                    _bossHeard[f.Id] = false;
                    if (seen) Want(Sfx.BossDeath, at, 2f, Mathf.Clamp(1.2f - f.Size / 10f, 0.75f, 1.1f));
                    continue;
                }
                if (landed || r.SinceFall(f, 1f) < f.Lands) continue;
                _bossHeard[f.Id] = true;
                if (!seen) continue;
                var mid = new Vector3(f.MidX + 0.5f, f.Ground + 1f, f.MidZ + 0.5f) * bs;
                Want(Sfx.BossThud, mid, 3f, Mathf.Clamp(1.15f - f.Size / 12f, 0.7f, 1.05f));
                bool foe = me < 0 || f.Owner == Simulation.WildPlayer || _sim.Truces.Hostile(me, f.Owner);
                Moment(foe ? Sting.Triumph : Sting.Dread, mid);
            }
            if (_bossHeard.Count > r.BossFalls.Count)
            {
                _bossGone.Clear();
                foreach (int id in _bossHeard.Keys)
                {
                    bool live = false;
                    foreach (var f in r.BossFalls) live |= f.Id == id;
                    if (!live) _bossGone.Add(id);
                }
                foreach (int id in _bossGone) _bossHeard.Remove(id);
            }
        }
        var u = _sim.Units;
        var defs = _sim.Content.Units;
        for (int i = 0; i < u.Count; i++)
        {
            if (defs[u.Def[i]].Drums == null) continue;
            int id = u.Id[i], left = u.DrumLeft[i];
            bool began = left > 0 && _drumLeft.TryGetValue(id, out int was) && was == 0;
            _drumLeft[id] = left;
            if (!began || !_fog.Shows(i)) continue;
            var at = new Vector3(u.X[i].ToFloat(), u.Y[i] + 1, u.Z[i].ToFloat()) * bs;
            Want(Sfx.WarCry, at, 1f);
            Moment(Sting.Charge, at);
        }
        if (_drumLeft.Count > 256) _drumLeft.Clear();
    }

    /// <summary>How much each stinger matters when two come at once.</summary>
    private static int Rank(Sting s) => s switch
    {
        Sting.Triumph => 5,
        Sting.Power or Sting.Dread => 4,
        Sting.Charge => 3,
        Sting.Clash => 2,
        _ => 1,
    };

    /// <summary>Seconds before the same stinger can play again.</summary>
    private static double Gap(Sting s) => s switch
    {
        Sting.Clash => 25,
        Sting.Charge => 8,
        Sting.Dread => 10,
        Sting.Aftermath => 30,
        _ => 3,
    };

    /// <summary>
    /// A big moment near the camera: the music answers with a stinger on its next half beat (if one of these matters
    /// more is not ringing already), and the din and the roar draw back for a moment so it is heard.
    /// </summary>
    private void Moment(Sting s, Vector3 at)
    {
        if (at != Vector3.Inf && new Vector2(at.X - Focus.X, at.Z - Focus.Z).Length() > HearRange * 1.2f) return;
        if (s is not (Sting.Clash or Sting.Aftermath)) _hush = 1f;
        if (_now - _stingLast[(int)s] < Gap(s)) return;
        if (_stingWaiting is { } w && Rank(w) >= Rank(s)) return;
        if (_stingPlaying is { } p && Rank(p) > Rank(s) && _now - _stingStarted < 2.5) return;
        _stingWaiting = s;
        // In step with the music: on its next half beat.
        float pos = _music[0].Playing ? _music[0].GetPlaybackPosition() + (float)AudioServer.GetTimeSinceLastMix() : 0f;
        float half = MusicBank.Beat / 2, wait = half - pos % half;
        if (wait < 0.04f || !_music[0].Playing) wait = 0;
        _stingAt = _now + wait;
    }

    /// <summary>Plays the stinger waiting for its beat once the beat comes, as written for the chord of the bar it lands in.</summary>
    private void Stingers()
    {
        if (_stingWaiting is not { } s || _now < _stingAt) return;
        _stingWaiting = null;
        float pos = _music[0].Playing ? _music[0].GetPlaybackPosition() : 0f;
        int bar = (int)(pos / MusicBank.BarSeconds);
        var p = _stingers[_nextStinger];
        _nextStinger = (_nextStinger + 1) % _stingers.Length;
        p.Stream = MusicBank.StingOf(s, bar);
        p.PitchScale = 1;
        p.VolumeDb = Mathf.LinearToDb(MusicBank.StingGains[(int)s]);
        p.Play();
        _stingPlaying = s;
        _stingStarted = _now;
        _stingLast[(int)s] = _now;
        _duck = 1f;
        Stung[s] = Stung.GetValueOrDefault(s) + 1;
    }

    /// <summary>A terrain spell, heard from the middle of the blocks it changed.</summary>
    private void SpellAt(Sfx s, List<(int X, int Y, int Z)> blocks)
    {
        if (blocks.Count == 0) return;
        var (x, y, z) = blocks[blocks.Count / 2];
        if (_fog.Sees(x, z)) Want(s, new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) * ChunkMesher.BlockSize);
    }

    /// <summary>
    /// A worker's stroke at its work, heard in the tick it is seen to land (see <see cref="UnitRenderer.StrokeLands"/>:
    /// each worker keeps its own beat, so a crew does not strike as one).
    /// </summary>
    private void Work(int i, Vector3 at, long tick)
    {
        var u = _sim.Units;
        if (u.Job[i] == UnitJob.None || !UnitRenderer.AtTrade(_sim, i)) return;
        var work = UnitRenderer.TradeOf(_sim, i).Style;
        // This tick is drawn from the one before it up to it: the stroke that lands on the way.
        if (!UnitRenderer.StrokeLands(_sim, i, work, tick)) return;
        if (!Detail.DetailedUnits.Trades)
        {
            Sfx? s = u.Job[i] switch
            {
                UnitJob.Build or UnitJob.Ramp => Sfx.Hammer,
                UnitJob.Quarry => Sfx.Pick,
                UnitJob.Gather or UnitJob.Dig or UnitJob.Tunnel => KindOf(u.JobBlock[i]),
                _ => null,
            };
            if (s is { } sound) Want(sound, at);
            return;
        }
        Stroke(work, at);
    }

    private static bool Strikes(Detail.Strike work, int id, long tick)
    {
        int stroke = UnitRenderer.StrokeAt(work, id, tick).Stroke;
        return stroke != UnitRenderer.StrokeAt(work, id, tick - 1).Stroke && (!Detail.DetailedUnits.Trades || Detail.DetailedUnits.Lands(work, stroke));
    }

    private void Stroke(Detail.Strike work, Vector3 at)
    {
        switch (work)
        {
            case Detail.Strike.Chop: Want(Sfx.Chop, at); break;
            case Detail.Strike.Pick: Want(Sfx.Pick, at); break;
            case Detail.Strike.Dig: Want(Sfx.Dig, at); break;
            case Detail.Strike.Hoe or Detail.Strike.Plant: Want(Sfx.Dig, at, -7f, 1.25f); break;
            case Detail.Strike.Hammer: Want(Sfx.Hammer, at); break;
            case Detail.Strike.Sound: Want(Sfx.Pick, at, -5f, 0.8f); break;
            case Detail.Strike.Mow: Want(Sfx.Scythe, at, -3f); break;
            case Detail.Strike.Pluck: Want(Sfx.Rustle, at, -3f); break;
            case Detail.Strike.Sow: Want(Sfx.Rustle, at, -9f, 1.5f); break;
            case Detail.Strike.Scrub: Want(Sfx.Rustle, at, -6f, 0.7f); break;
            case Detail.Strike.Saw: Want(Sfx.Saw, at, -2f); break;
            case Detail.Strike.Chisel: Want(Sfx.Chisel, at, -2f); break;
            case Detail.Strike.Pry: Want(Sfx.Pry, at); break;
        }
    }

    /// <summary>What a stroke at a block sounds like: an axe in wood, a pick in stone and ore, a spade in the rest.</summary>
    private static Sfx KindOf(BlockType b)
    {
        string name = b.ToString();
        if (name.Contains("Wood") || name.Contains("Leaves") || name.Contains("Needles") || name.Contains("Stem") || BlockInfo.IsBush(b)) return Sfx.Chop;
        if (name.Contains("Stone") || name.Contains("Ore") || name.Contains("Coal") || name.Contains("Crystal") || name.Contains("Gold") || b == BlockType.Bedrock) return Sfx.Pick;
        return Sfx.Dig;
    }

    /// <summary>
    /// Asks for a sound this tick. Of all asked for, the ones that matter most are played: the nearer to where the
    /// camera looks, the more if it is on screen, and the bigger the moment (a boss's slam over a footstep's worth).
    /// </summary>
    private void Want(Sfx s, Vector3 at, float gainDb = 0, float pitch = 1)
    {
        var flat = new Vector2(at.X - Focus.X, at.Z - Focus.Z);
        float d = flat.Length();
        if (d > HearRange) return;
        bool onScreen = _rig.Camera.IsPositionInFrustum(at);
        _pending.Add((s, at, (d + 4) * (onScreen ? 1 : 2.5f) / Weight(s), gainDb, pitch));
    }

    /// <summary>How much a kind of sound matters when there are more than can be played.</summary>
    private static float Weight(Sfx s) => s switch
    {
        Sfx.BossSlam or Sfx.BossWindup or Sfx.Finisher or Sfx.TowerFall => 4f,
        Sfx.PowerLand or Sfx.BossThud or Sfx.BossDeath => 5f,
        Sfx.PowerRise or Sfx.WarCry => 3.5f,
        Sfx.ComboCheck or Sfx.ComboPincer or Sfx.ComboCover or Sfx.ComboHorn => 3f,
        Sfx.Groan or Sfx.Whoosh or Sfx.TimberCrash or Sfx.MasonryCrash => 2.2f,
        Sfx.Blast or Sfx.Conduct or Sfx.Shatter or Sfx.Freeze or Sfx.SpellEarth or Sfx.SpellWater or Sfx.SpellDark or Sfx.SpellSleep => 2.5f,
        Sfx.IceBreak or Sfx.Drain or Sfx.Grow => 2f,
        Sfx.Death or Sfx.TreeFall or Sfx.Rumble or Sfx.HeavyImpact => 1.8f,
        Sfx.Chop or Sfx.Pick or Sfx.Dig or Sfx.Hammer or Sfx.Saw or Sfx.Scythe or Sfx.Rustle or Sfx.Chisel or Sfx.Pry => 0.6f,
        Sfx.Wade => 0.4f,
        Sfx.MawBurst => 3.5f,
        Sfx.MawChurn => 1.4f,
        Sfx.OozeCreep => 0.5f,
        Sfx.TailTear => 2f,
        Sfx.PropsBurn => 1.6f,
        Sfx.MineDig => 0.9f,
        Sfx.BodyFall or Sfx.ArmourFall => 1.3f,
        Sfx.PanicCry => 1.6f,
        Sfx.Grunt => 1.1f,
        Sfx.Cough => 0.7f,
        Sfx.WebCatch or Sfx.RootGrip => 1.7f,
        Sfx.TearFree => 1.4f,
        Sfx.HiveBurst => 2.2f,
        Sfx.ShellSplit => 1.3f,
        Sfx.CatchFire => 1.8f,
        Sfx.OozeGulp or Sfx.OozeSplit or Sfx.OozeBoil or Sfx.OozeBelch => 2.4f,
        _ => 1f,
    };

    /// <summary>Blows that land on units are counted together against <see cref="HitsPerTick"/>.</summary>
    private static bool IsHit(Sfx s) => s >= Sfx.SlashPlate && s <= Sfx.ArrowFlesh;

    /// <summary>A blow of hand to hand (on a unit, a shield or a building), for the din.</summary>
    private static bool IsBlow(Sfx s) => s is Sfx.SwordClash or Sfx.SpearThrust or Sfx.Crush or Sfx.ShieldBlock
        || (s >= Sfx.SlashPlate && s <= Sfx.CrushFlesh);

    /// <summary>Starts the nearest of the tick's sounds, a few of each kind; blows beyond those swell the battle loop.</summary>
    private void StartPending(int blows)
    {
        _startedThisTick.Clear();
        _pending.Sort((a, b) => a.Score.CompareTo(b.Score));
        int started = 0, blowsPlayed = 0, hits = 0;
        foreach (var (s, at, score, gain, pitch) in _pending)
        {
            if (started >= PerTick) break;
            if (IsHit(s))
            {
                if (hits >= HitsPerTick) continue;
                hits++;
            }
            else
            {
                int n = _startedThisTick.GetValueOrDefault(s);
                if (n >= PerKindPerTick) continue;
                _startedThisTick[s] = n + 1;
            }
            // No more than a few of one kind at once, and room always kept for the big moments: a hundred blows
            // played at once only blur into each other (the din carries the rest).
            if ((IsHit(s) || IsBlow(s)) && (Busy(s) >= SameKindAtOnce || BusyBlows() >= BlowsAtOnce)) continue;
            if (!PlayAt(s, at, Weight(s) / Math.Max(1, score), gain, pitch)) continue;
            started++;
            if (IsBlow(s)) blowsPlayed++;
        }
        // Every blow heard adds to the din; it fades over a couple of seconds once the fighting stops.
        _din = Math.Min(1.5f, _din + Math.Max(0, blows - blowsPlayed) * 0.03f + blowsPlayed * 0.01f);
        int fighting = 0;
        foreach (var w in _pending)
            if (IsHit(w.Sound) || IsBlow(w.Sound) || w.Sound is Sfx.Blast or Sfx.Finisher or Sfx.BossSlam or Sfx.ArrowHit) fighting++;
        _fight = Math.Min(1f, _fight + fighting * 0.05f);
    }

    /// <summary>The most voices one kind of blow plays on at once, and blows of every kind together.</summary>
    private const int SameKindAtOnce = 4, BlowsAtOnce = 18;

    private int Busy(Sfx s)
    {
        int n = 0;
        for (int i = 0; i < _voices.Count; i++) if (_voices[i].Playing && _voiceSfx[i] == s) n++;
        return n;
    }

    private int BusyBlows()
    {
        int n = 0;
        for (int i = 0; i < _voices.Count; i++) if (_voices[i].Playing && (IsHit(_voiceSfx[i]) || IsBlow(_voiceSfx[i]))) n++;
        return n;
    }

    /// <summary>
    /// Plays a sound on a free voice, or else on the one playing what matters least (weighed down the longer it has
    /// played), if that matters less than this; false if nothing could be given up for it.
    /// </summary>
    private bool PlayAt(Sfx s, Vector3 at, float weight, float gainDb, float pitch)
    {
        int pick = -1;
        float least = float.MaxValue;
        for (int i = 0; i < _voices.Count; i++)
        {
            if (!_voices[i].Playing)
            {
                pick = i;
                break;
            }
            float left = _voiceWeight[i] / (1 + 3 * (float)(_now - _voiceStart[i]));
            if (left < least)
            {
                least = left;
                pick = i;
            }
        }
        if (pick < 0 || (_voices[pick].Playing && least >= weight))
        {
            Dropped++;
            return false;
        }
        var p = _voices[pick];
        _voiceWeight[pick] = weight;
        _voiceStart[pick] = _now;
        _voiceSfx[pick] = s;
        p.Stream = SoundBank.Effect(s, _rng.Next(SoundBank.Takes));
        p.PitchScale = pitch * (0.94f + 0.12f * (float)_rng.NextDouble());
        p.VolumeDb = Gain(s) + gainDb;
        p.Position = at;
        p.Play();
        Played[s] = Played.GetValueOrDefault(s) + 1;
        int busy = 0;
        foreach (var v in _voices) if (v.Playing) busy++;
        VoicesPeak = Math.Max(VoicesPeak, busy);
        return true;
    }

    /// <summary>Decibels each kind is played at in the world.</summary>
    private static float Gain(Sfx s) => s switch
    {
        Sfx.Chop or Sfx.Pick or Sfx.Dig or Sfx.Hammer or Sfx.Wade or Sfx.Saw or Sfx.Scythe or Sfx.Rustle or Sfx.Chisel or Sfx.Pry => -14f,
        Sfx.BowRelease or Sfx.ArrowHit or Sfx.MagicBolt => -13f,
        Sfx.Heal or Sfx.Ward or Sfx.SpellSleep => -15f,
        Sfx.ArrowPlate or Sfx.ArrowMail or Sfx.ArrowFlesh => -12f,
        Sfx.HeavyImpact or Sfx.SmokePuff or Sfx.Melt => -11f,
        Sfx.Blast or Sfx.Rumble or Sfx.TreeFall or Sfx.SpellEarth or Sfx.SpellWater or Sfx.SpellDark or Sfx.Shatter or Sfx.Conduct => -8f,
        Sfx.Finisher or Sfx.BossWindup => -6f,
        Sfx.ComboCheck => -7f,
        Sfx.ComboCover or Sfx.ComboPincer => -9f,
        Sfx.ComboHorn => -12f,
        Sfx.BossSlam or Sfx.TowerFall => -4f,
        Sfx.PowerLand or Sfx.BossThud => -3f,
        Sfx.BossDeath => -4f,
        Sfx.PowerRise => -7f,
        Sfx.WarCry => -8f,
        Sfx.MawBurst => -5f,
        Sfx.MawDig => -12f,
        Sfx.OozeCreep => -19f,
        Sfx.TailTear => -8f,
        Sfx.PropsBurn => -7f,
        Sfx.MineDig => -10f,
        Sfx.BodyFall or Sfx.ArmourFall => -9f,
        Sfx.PanicCry => -11f,
        Sfx.Grunt => -13f,
        Sfx.Cough => -15f,
        Sfx.WebCatch or Sfx.RootGrip => -8f,
        Sfx.TearFree => -9f,
        Sfx.HiveBurst => -7f,
        Sfx.ShellSplit => -10f,
        Sfx.CatchFire => -7f,
        Sfx.OozeSlap => -11f,
        Sfx.OozeGulp or Sfx.OozeSplit => -7f,
        Sfx.OozeBoil or Sfx.OozeBelch => -9f,
        Sfx.MawChurn => -9f,
        Sfx.TimberCrash or Sfx.MasonryCrash => -7f,
        Sfx.Groan or Sfx.Whoosh => -9f,
        Sfx.EarthHeave or Sfx.EarthCrumble => -8f,
        Sfx.IceBreak or Sfx.Drain or Sfx.Grow => -10f,
        _ => -10f,
    };

    /// <summary>Plays an alert sound wherever the camera is, at most once every <paramref name="minGap"/> seconds of that kind.</summary>
    private void PlayUi(Sfx s, float volume, double minGap)
    {
        if (_uiLast.TryGetValue(s, out double last) && _now - last < minGap) return;
        _uiLast[s] = _now;
        var p = _ui[_nextUi];
        _nextUi = (_nextUi + 1) % _ui.Length;
        p.Stream = SoundBank.Effect(s, _rng.Next(SoundBank.Takes));
        p.VolumeDb = Mathf.LinearToDb(volume);
        p.Play();
        Played[s] = Played.GetValueOrDefault(s) + 1;
    }

    private void Alert(GameEvent e)
    {
        switch (e.Kind)
        {
            case GameEventKind.UnitsAttacked or GameEventKind.BuildingAttacked:
                PlayUi(Sfx.Alarm, 0.8f, minGap: 20);
                break;
            case GameEventKind.BuildingFinished or GameEventKind.GreatWorkBegun or GameEventKind.BandJoined or GameEventKind.BeastBefriended or GameEventKind.TributeSent or GameEventKind.OrderPosted:
                PlayUi(Sfx.Built, 0.7f, minGap: 1.5);
                break;
            case GameEventKind.ResearchDone or GameEventKind.TechDiscovered or GameEventKind.RuinSearched or GameEventKind.VaultFound or GameEventKind.LairCleared
                or GameEventKind.ChestOpened or GameEventKind.MimicSlain:
                PlayUi(Sfx.Researched, 0.7f, minGap: 1.5);
                break;
            case GameEventKind.Ambushed:
                PlayUi(Sfx.Ambush, 0.85f, minGap: 6);
                _intensity = Math.Max(_intensity, 0.6f); // the music answers at once
                break;
            case GameEventKind.ArmyAmbush when e.Def is (int)ArmyAmbushNews.Sprung or (int)ArmyAmbushNews.Found:
                PlayUi(Sfx.Ambush, 0.8f, minGap: 6);
                _intensity = Math.Max(_intensity, 0.6f);
                break;
            case GameEventKind.ArmyCallsHelp:
                PlayUi(Sfx.HelpHorn, 0.75f, minGap: 8);
                break;
            case GameEventKind.ArmyReserve when e.Def / 16 == (int)ReserveNews.Goes:
                PlayUi(Sfx.HelpHorn, 0.6f, minGap: 6);
                break;
            case GameEventKind.ArmyReserve:
                PlayUi(Sfx.ComboHorn, 0.85f, minGap: 3);
                _intensity = Math.Max(_intensity, 0.7f);
                break;
            case GameEventKind.ArmyFlankStrike:
                PlayUi(Sfx.ComboHorn, 0.8f, minGap: 3);
                _intensity = Math.Max(_intensity, 0.6f);
                break;
            case GameEventKind.ArmyRescued:
                PlayUi(Sfx.Promoted, 0.6f, minGap: 2);
                break;
            case GameEventKind.EnemyReliefHorn:
                PlayUi(Sfx.EnemyHorn, 0.8f, minGap: 8);
                _intensity = Math.Max(_intensity, 0.5f);
                break;
            case GameEventKind.EnemyReliefSighted:
                PlayUi(Sfx.Alarm, 0.7f, minGap: 6);
                break;
            case GameEventKind.EnemyFlankStrike:
                PlayUi(Sfx.ComboHorn, 0.8f, minGap: 3);
                _intensity = Math.Max(_intensity, 0.7f);
                break;
            case GameEventKind.DuelBegun:
                PlayUi(Sfx.Ambush, 0.7f, minGap: 4);
                _intensity = Math.Max(_intensity, 0.6f);
                break;
            case GameEventKind.DuelEnded when e.Detail / 10000 is 0 or 3:
                PlayUi(Sfx.Promoted, 0.7f, minGap: 2);
                break;
            case GameEventKind.UnitPromoted or GameEventKind.HeroLevelled:
                PlayUi(Sfx.Promoted, 0.55f, minGap: 2);
                break;
            case GameEventKind.UnitTrained:
                PlayUi(Sfx.Trained, 0.6f, minGap: 1);
                break;
            case GameEventKind.TownHallDestroyed or GameEventKind.TownHallCaptured or GameEventKind.TownLost or GameEventKind.SiteLost
                or GameEventKind.AwakeningStage or GameEventKind.BroodRising or GameEventKind.WaveCame or GameEventKind.LairRaid or GameEventKind.DeadRaised or GameEventKind.CurseBrewing or GameEventKind.CurseLanded or GameEventKind.UnitLostToHazard or GameEventKind.BoatLost or GameEventKind.BossRampage or GameEventKind.KrakenRises or GameEventKind.KrakenDragsDown or GameEventKind.WarlordTaunt or GameEventKind.TownNeedsHelp:
                PlayUi(Sfx.Doom, 0.8f, minGap: 6);
                break;
            case GameEventKind.EnemyTownHallDestroyed or GameEventKind.EnemyTownHallTaken or GameEventKind.TownConquered or GameEventKind.SiteTaken
                or GameEventKind.GreatWorkFinished or GameEventKind.BoatTaken or GameEventKind.KrakenBeatenOff when e.Kind != GameEventKind.KrakenBeatenOff || e.Detail == 0:
                PlayUi(Sfx.Fanfare, 0.8f, minGap: 4);
                break;
        }
    }

    /// <summary>Moves the listener with the camera and sets the loops' levels. Call once a frame.</summary>
    public void UpdateFrame(float delta, bool paused)
    {
        _now += delta;
        if (!Ready()) return;
        var cam = _rig.Camera.GlobalTransform;
        var back = cam.Basis.Z.Normalized();
        // A little above the ground the camera looks at, further up the further out it is zoomed.
        _listener.GlobalTransform = new Transform3D(cam.Basis, Focus + back * Mathf.Min(_rig.Distance * 0.3f, 45f));

        float near = Mathf.Clamp(1 - (_rig.Distance - 15) / 220, 0.15f, 1); // 1 close to the ground, low from high up
        var c = _sim.Conditions;
        bool dayNight = _sim.DayNight;
        var part = dayNight ? c.Part : DayPart.Day;
        var weather = c.Weather;
        bool wet = weather is Weather.Rain or Weather.Storm;

        _fireCheck -= delta;
        if (_fireCheck <= 0)
        {
            _fireCheck = 0.5f;
            _fireNear = FireNear();
            LookAround();
        }
        if (!paused)
        {
            _din = Math.Max(0, _din - delta * 0.5f);
            _fight = Math.Max(0, _fight - delta * 0.3f);
        }
        _duck = Math.Max(0, _duck - delta * 0.45f);
        _hush = Math.Max(0, _hush - delta * 0.7f);
        float fierce = Mathf.Clamp(_intensity, 0, 1);
        // Birdsong, crickets and the town's bustle draw back under a fight, so it is the fight that is heard.
        float hushed = 1 - 0.65f * fierce;

        Level(Loop.Wind, 0.18f + 0.35f * (1 - near) + (weather == Weather.Storm ? 0.35f : 0), delta);
        Level(Loop.Birds, (part == DayPart.Day && !wet ? 0.35f * near : part == DayPart.Twilight && !wet ? 0.12f * near : 0) * hushed, delta);
        Level(Loop.Crickets, (part == DayPart.Night && !wet ? 0.3f * near : part == DayPart.Twilight && !wet ? 0.12f * near : 0) * hushed, delta);
        Level(Loop.Rain, weather == Weather.Storm ? 0.7f : weather == Weather.Rain ? 0.45f : 0, delta);
        Level(Loop.Fire, _fireNear * 0.8f, delta);
        Level(Loop.Swarm, SwarmNear() * 0.7f, delta);
        Level(Loop.Battle, Mathf.Clamp(_din, 0, 1) * 0.55f * Mathf.Lerp(0.5f, 1, near) * (1 - 0.6f * _hush), delta);
        // A great host in the fight round the camera roars, heard more the further out you look over it.
        Level(Loop.Roar, Smooth(12, 90, _fighters) * 0.5f * Mathf.Lerp(0.7f, 1, 1 - near) * (1 - 0.6f * _hush), delta);
        // Folk in the street: by day, and hushed while there is fighting near.
        float awake = part == DayPart.Day ? 1 : part == DayPart.Twilight ? 0.6f : 0.25f;
        Level(Loop.Town, _townNear * 0.4f * awake * (wet ? 0.6f : 1) * near * (1 - Mathf.Clamp(_din, 0, 1)), delta);
        Music(delta, paused);
        Stingers();
    }

    /// <summary>
    /// How fierce things are near the camera, from the blows heard (the din), the enemies in sight round the camera's
    /// ground point and a boss winding up there: 0 calm, about 0.4 enemies about, 1 a big fight.
    /// </summary>
    public float Target => Mathf.Clamp(Math.Max(MusicFloor, Math.Max(_fight, _threat) + (_bossNear ? 0.35f : 0) + 0.3f * Smooth(30, 120, _fighters) * _fight), 0, 1);

    /// <summary>
    /// The least the music's intensity is held at, whatever is heard (0 for none): the highlights reel
    /// (<see cref="HighlightReel"/>) keeps the battle music, and the climax for the greatest moments, under its clips.
    /// </summary>
    public float MusicFloor { get; set; }

    /// <summary>
    /// How hard the fighting heard is (0..1): every hit, blow and blast near the camera adds to it, and it ebbs over a
    /// few seconds. About a dozen a second keeps it full; a pair trading blows keeps it low.
    /// </summary>
    private float _fight;

    private bool _bossNear;

    /// <summary>
    /// Fades the music's layers by <see cref="Target"/>: quick to rise as a fight starts, slow to settle after it, so
    /// it does not drop out between blows. Calm alone in peace; the tension layer as enemies show up; the battle layer
    /// swelling over it.
    /// </summary>
    private void Music(float delta, bool paused)
    {
        float target = Target;
        float rate = target > _intensity ? 0.8f : paused ? 0 : 0.06f;
        _intensity = Mathf.MoveToward(_intensity, target, rate * delta);
        float i = _intensity;
        float calm = 1 - Smooth(0.3f, 0.65f, i);
        float tension = Smooth(0.1f, 0.4f, i) * (1 - 0.3f * Smooth(0.7f, 1f, i));
        float battle = Smooth(0.45f, 0.85f, i);
        float climax = Smooth(0.8f, 1f, i);
        // Two armies coming to blows out of the quiet: the music crashes in.
        if (_fight >= 0.35f && _fightWas < 0.35f) Moment(Sting.Clash, Vector3.Inf);
        _fightWas = _fight;
        // A great fight over: once it has been quiet a while, the music settles with a few bars of its own.
        _peak = Math.Max(_peak, i);
        if (_peak > 0.75f && target < 0.15f)
        {
            _calmFor += paused ? 0 : delta;
            if (_calmFor > 5f)
            {
                Moment(Sting.Aftermath, Vector3.Inf);
                _peak = 0;
                _calmFor = 0;
            }
        }
        else _calmFor = 0;
        float bed = 1 - 0.5f * _duck; // under a stinger
        Fade(MusicLayer.Calm, MusicBank.Gains[0] * Math.Max(calm, 0.0f) * bed, delta);
        Fade(MusicLayer.Tension, MusicBank.Gains[1] * tension * bed, delta);
        Fade(MusicLayer.Battle, MusicBank.Gains[2] * battle * bed, delta);
        Fade(MusicLayer.Climax, MusicBank.Gains[3] * climax * bed, delta);
    }

    private static float Smooth(float a, float b, float x)
    {
        float t = Mathf.Clamp((x - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }

    private void Fade(MusicLayer l, float target, float delta)
    {
        int k = (int)l;
        _musicLevel[k] = Mathf.Lerp(_musicLevel[k], target, Mathf.Min(1, delta * 2f));
        _music[k].VolumeDb = _musicLevel[k] < 0.001f ? -80f : Mathf.LinearToDb(_musicLevel[k]);
    }

    /// <summary>
    /// Twice a second: the enemy fighters seen round the camera's ground point (the music's threat), a boss winding up
    /// there, and how much of the local player's town is round it (the bustle of the streets).
    /// </summary>
    private void LookAround()
    {
        float bs = ChunkMesher.BlockSize, range = HearRange;
        int me = PlayerControl.LocalPlayer;
        var u = _sim.Units;
        var defs = _sim.Content.Units;
        int enemies = 0, fighters = 0;
        bool bossFighting = false;
        for (int i = 0; i < u.Count; i++)
        {
            // In the fight: struck or shot in the last two seconds, or a boss after someone, seen near the camera.
            bool struck = _struck.TryGetValue(u.Id[i], out long when) && _sim.Tick - when <= 2 * Simulation.TicksPerSecond;
            bool boss = defs[u.Def[i]].Boss != null && (struck || u.Target[i] != 0);
            if ((struck || boss) && _fog.Shows(i)
                && new Vector2(u.X[i].ToFloat() * bs - Focus.X, u.Z[i].ToFloat() * bs - Focus.Z).Length() < range)
            {
                fighters++;
                if (boss) bossFighting = true;
            }
            int owner = u.Owner[i];
            if (owner == me || (me >= 0 && !_sim.Truces.Hostile(me, owner))) continue;
            var def = defs[u.Def[i]];
            if (!def.CanAttack || def.Role == UnitRole.Worker || !_fog.Shows(i)) continue;
            // Beasts at their lairs are not a threat until they are on someone.
            if (owner == Simulation.WildPlayer && u.Target[i] == 0 && u.TargetBuilding[i] == 0 && u.Order[i] != UnitOrder.Chase) continue;
            float d = new Vector2(u.X[i].ToFloat() * bs - Focus.X, u.Z[i].ToFloat() * bs - Focus.Z).Length();
            if (d < range) enemies++;
        }
        _enemiesNear = enemies;
        _threat = enemies == 0 ? 0 : Mathf.Clamp(0.3f + enemies / 40f, 0, 0.55f);
        _fighters = fighters;
        _struckGone.Clear();
        foreach (var (id, when) in _struck) if (_sim.Tick - when > 2 * Simulation.TicksPerSecond) _struckGone.Add(id);
        foreach (int id in _struckGone) _struck.Remove(id);
        _bossNear = bossFighting;
        foreach (var w in _sim.Combat.Windups)
            if (_fog.Sees(w.X.FloorToInt(), w.Z.FloorToInt())
                && new Vector2(w.X.ToFloat() * bs - Focus.X, w.Z.ToFloat() * bs - Focus.Z).Length() < range)
                _bossNear = true;
        float town = 0;
        if (me >= 0)
            foreach (var b in _sim.Buildings.All)
            {
                if (b.Owner != me) continue;
                float d = new Vector2(b.X * bs - Focus.X, b.Z * bs - Focus.Z).Length();
                if (d < range * 0.8f) town += 1 - d / (range * 0.8f);
            }
        _townNear = Mathf.Clamp(town / 4f, 0, 1);
    }

    /// <summary>Eases a loop toward a level (0..1) over about a second.</summary>
    private void Level(Loop l, float target, float delta)
    {
        float v = Mathf.Lerp(_loopLevel[l], target, Mathf.Min(1, delta * 1.5f));
        _loopLevel[l] = v;
        _loops[l].VolumeDb = v < 0.001f ? -80f : Mathf.LinearToDb(v);
    }

    /// <summary>How loud fire is round the camera's ground point (0..1): burning blocks and buildings alight seen near it, the nearer and more the louder.</summary>
    /// <summary>How near (1 over it, 0 out of hearing) a locust swarm you can see is to the camera.</summary>
    private float SwarmNear()
    {
        if (_sim.Happenings.SwarmUp is not { } e || !_fog.Sees(e.SwarmX, e.SwarmZ)) return 0f;
        float bs = ChunkMesher.BlockSize, d = new Vector2(e.Swarm64X / 64f * bs - Focus.X, e.Swarm64Z / 64f * bs - Focus.Z).Length();
        float thick = Mathf.Clamp(e.Strength / (float)Math.Max(1, e.Def.Strength), 0.3f, 1.5f);
        return Mathf.Clamp((1 - d / (HearRange * 1.5f)) * thick, 0, 1);
    }

    private float FireNear()
    {
        float bs = ChunkMesher.BlockSize, range = HearRange, sum = 0;
        foreach (var (x, y, z) in _sim.Fire.All())
        {
            if (!_fog.Sees(x, z)) continue;
            float d = new Vector2(x * bs - Focus.X, z * bs - Focus.Z).Length();
            if (d < range) sum += 1 - d / range;
        }
        // The flames on buildings are found only where the player sees (see CombatRenderer.FindBlazes).
        if (BuildingFlames != null)
            foreach (var (at, size, _) in BuildingFlames)
            {
                float d = new Vector2(at.X - Focus.X, at.Z - Focus.Z).Length();
                if (d < range) sum += (1 - d / range) * size;
            }
        if (UnitRenderer.Live is { } units) sum += units.FlamesNear(Focus, range);
        return Mathf.Clamp(sum / 12f, 0, 1);
    }

    /// <summary>The flames burning on buildings now (see <see cref="CombatRenderer.BuildingFlames"/>), heard in the fire's crackle.</summary>
    public IReadOnlyList<(Vector3 At, float Size, float Seed)>? BuildingFlames { get; set; }

    private static bool Timber(BlockType t) => FireSystem.Flammable(t) || t is BlockType.WoodRubble or BlockType.TreeRubble or BlockType.CharredWood;

    private readonly HashSet<int> _wrecksHeard = new();
    private readonly List<int> _wrecksGone = new();

    /// <summary>
    /// Buildings coming down: one that gives way groans first (a flattened one has no time to: it booms; fire
    /// takes one with a rush), and a piece that went over whole crashes where it lands, a tower's with a boom.
    /// </summary>
    private void Collapses(long tick, float bs)
    {
        var physics = _sim.Physics;
        foreach (var w in physics.Wrecks)
        {
            if (!_wrecksHeard.Add(w.Id) || w.Started < tick - 1) continue;
            int mx = (w.X + w.MaxX) / 2, mz = (w.Z + w.MaxZ) / 2;
            if (!_fog.Sees(mx, mz)) continue;
            var at = new Vector3(mx + 0.5f, w.Y + w.Height * 0.5f, mz + 0.5f) * bs;
            // The bigger the building, the deeper its voice.
            float pitch = Mathf.Clamp(1.25f - w.Blocks / 500f, 0.7f, 1.25f);
            // A wall, gate or tower coming down, or a great building: the music marks it (darkly when it is yours).
            if (w.Def.IsRampart || w.Blocks >= 200)
            {
                int me = PlayerControl.LocalPlayer;
                bool ours = me >= 0 && (w.Owner == me || !_sim.Truces.Hostile(me, w.Owner));
                Moment(ours ? Sting.Dread : Sting.Clash, at);
            }
            switch (w.Style)
            {
                case CollapseStyle.Flattened: Want(Sfx.TowerFall, at, 0f, Math.Min(1.3f, pitch + 0.25f)); break;
                case CollapseStyle.Burnt: Want(Sfx.Whoosh, at, 2f, pitch); break;
                case CollapseStyle.Blown: Want(Sfx.TimberCrash, at, 3f, pitch * 0.9f); break;
                default: Want(Sfx.Groan, at, 3f, pitch); break;
            }
        }
        if (_wrecksHeard.Count > 64)
        {
            _wrecksGone.Clear();
            foreach (int id in _wrecksHeard)
            {
                bool live = false;
                foreach (var w in physics.Wrecks) live |= w.Id == id;
                if (!live) _wrecksGone.Add(id);
            }
            foreach (int id in _wrecksGone) _wrecksHeard.Remove(id);
        }
        // A part of a standing building giving way (a stretch of wall folding in, the roof falling in): it groans as
        // it lets go, higher than a whole building does; what lands is heard as it lands. One that fire took does
        // not let go: the fire roars up through it, and its timbers crackle as they burn.
        foreach (var g in physics.GaveWay)
        {
            if (!_fog.Sees(g.X, g.Z)) continue;
            var at = new Vector3(g.X + 0.5f, g.Y + 0.5f, g.Z + 0.5f) * bs;
            if (g.Burnt)
            {
                Want(Sfx.Whoosh, at, 1f, Mathf.Clamp(1.3f - g.Blocks / 120f, 1f, 1.3f));
                Want(Sfx.PropsBurn, at, 1f, 0.95f);
            }
            else Want(Sfx.Groan, at, 1f, Mathf.Clamp(1.45f - g.Blocks / 120f, 1.05f, 1.45f));
        }
        foreach (var s in physics.Smashes)
        {
            if (!_fog.Sees(s.X, s.Z)) continue;
            var at = new Vector3(s.X + 0.5f, s.Y + 0.5f, s.Z + 0.5f) * bs;
            if (s.Heavy) Want(Sfx.TowerFall, at, 2f, Mathf.Clamp(1.15f - s.Blocks / 600f, 0.75f, 1.15f));
            else Want(Timber(s.Of) ? Sfx.TimberCrash : Sfx.MasonryCrash, at, 2f, Mathf.Clamp(1.1f - s.Blocks / 120f, 0.75f, 1.1f));
        }
    }

    /// <summary>The loops' levels and what has played, for scripted checks.</summary>
    public string Describe()
    {
        int total = 0;
        var kinds = new List<string>();
        foreach (Sfx s in Enum.GetValues<Sfx>())
            if (Played.TryGetValue(s, out int n))
            {
                total += n;
                kinds.Add($"{s}:{n}");
            }
        string loops = string.Join(",", LoopLevels());
        string music = string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"Calm:{_musicLevel[0]:F2},Tension:{_musicLevel[1]:F2},Battle:{_musicLevel[2]:F2},Climax:{_musicLevel[3]:F2}");
        var stung = new List<string>();
        foreach (Sting s in Enum.GetValues<Sting>()) if (Stung.TryGetValue(s, out int n)) stung.Add($"{s}:{n}");
        return $"sound={SoundSettings.Level.ToString().ToLowerInvariant()} sounds_played={total} sound_kinds={(kinds.Count > 0 ? string.Join(",", kinds) : "none")} loops={loops} " +
               string.Create(System.Globalization.CultureInfo.InvariantCulture, $"music={music} intensity={_intensity:F2} enemies_near={_enemiesNear} sounds_dropped={Dropped} " +
               $"stingers={(stung.Count > 0 ? string.Join(",", stung) : "none")} fighters_near={_fighters} voices_peak={VoicesPeak}");
    }

    private IEnumerable<string> LoopLevels()
    {
        foreach (Loop l in Enum.GetValues<Loop>()) yield return $"{l}:{_loopLevel[l]:F2}";
    }
}
