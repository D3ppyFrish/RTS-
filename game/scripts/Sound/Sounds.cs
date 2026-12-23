using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;
using Rts.Sim.Units;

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
    private const int Voices = 32;
    /// <summary>The most of one kind started in one tick, and in all.</summary>
    private const int PerKindPerTick = 3, PerTick = 10;
    /// <summary>Metres from the camera's ground point a sound is heard from, at the closest zoom and per metre of zoom.</summary>
    private const float HearNear = 30f, HearPerZoom = 0.7f;

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private CameraRig _rig = null!;
    private AudioListener3D _listener = null!;
    private readonly List<AudioStreamPlayer3D> _voices = new();
    private int _nextVoice;
    private readonly AudioStreamPlayer[] _ui = new AudioStreamPlayer[4];
    private int _nextUi;
    private readonly Dictionary<Loop, AudioStreamPlayer> _loops = new();
    private readonly Dictionary<Loop, float> _loopLevel = new();
    private readonly Random _rng = new(386);

    // The tick's candidates: what, where (metres), how far from the camera's ground point.
    private readonly List<(Sfx Sound, Vector3 At, float Distance)> _pending = new();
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

    public void Init(Simulation sim, FogOfWar fog, CameraRig rig)
    {
        _sim = sim;
        _fog = fog;
        _rig = rig;
        SoundBank.Build();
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
            };
            AddChild(p);
            _voices.Add(p);
        }
        for (int i = 0; i < _ui.Length; i++)
        {
            _ui[i] = new AudioStreamPlayer();
            AddChild(_ui[i]);
        }
        foreach (Loop l in Enum.GetValues<Loop>())
        {
            var p = new AudioStreamPlayer { Stream = SoundBank.LoopOf(l), VolumeDb = -80f };
            AddChild(p);
            p.Play((float)(_rng.NextDouble() * 4)); // not every loop from its start together
            _loops[l] = p;
            _loopLevel[l] = 0;
        }
        _lastSeq = sim.Events.NextSeq - 1;
        _lastShotTick = sim.Tick - 1;
        _lastTick = sim.Tick - 1;
        SoundSettings.Load();
        SoundSettings.Apply();
        Limit();
        GD.Print($"Sound bank made in {SoundBank.BuildMs:F0} ms");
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
    }

    /// <summary>The camera's ground point, in metres.</summary>
    private Vector3 Focus => _rig.Position;

    private float HearRange => HearNear + _rig.Distance * HearPerZoom;

    /// <summary>Hears what happened in the tick that just ran. Call after every <see cref="Simulation.Step"/>.</summary>
    public void AfterTick()
    {
        _pending.Clear();
        long tick = _sim.Tick - 1;
        if (tick != _lastTick + 1)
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
            if (!shot.Ranged)
            {
                blows++;
                if (shot.Blocked) Want(Sfx.ShieldBlock, to);
                else Want(def?.Attack switch { AttackKind.Pierce => Sfx.SpearThrust, AttackKind.Crush => Sfx.Crush, _ => Sfx.SwordClash }, to);
                continue;
            }
            if (shot.Splash)
            {
                Want(def?.Role == UnitRole.Caster ? Sfx.MagicBolt : Sfx.BowRelease, from);
                Want(Sfx.Blast, to); // heard as it is loosed: close enough to its landing a moment later
                continue;
            }
            if (def?.Role == UnitRole.Caster) Want(Sfx.MagicBolt, from);
            else if (seenFrom) Want(Sfx.BowRelease, from);
            if (seenTo) Want(shot.Blocked ? Sfx.ShieldBlock : Sfx.ArrowHit, to);
        }
        _lastShotTick = tick;

        // Heals: a soft chime where the healed stands.
        foreach (var heal in _sim.Combat.Heals)
            if (heal.Tick == tick && _fog.Sees(heal.ToX.FloorToInt(), heal.ToZ.FloorToInt()))
                Want(Sfx.Heal, new Vector3(heal.ToX.ToFloat(), heal.ToY + 1, heal.ToZ.ToFloat()) * bs);

        // Deaths: a unit seen hurt last tick and gone now fell.
        _aliveNext.Clear();
        for (int i = 0; i < u.Count; i++)
        {
            if (!_fog.Shows(i)) continue;
            var at = new Vector3(u.X[i].ToFloat(), u.Y[i] + 0.5f, u.Z[i].ToFloat()) * bs;
            _aliveNext[u.Id[i]] = (at, u.Hp[i] < _sim.MaxHpOf(i));
            Work(i, at, tick);
        }
        foreach (var (id, seen) in _alive)
            if (seen.Hurt && !_aliveNext.ContainsKey(id) && u.IndexOf(id) < 0) Want(Sfx.Death, seen.At);
        (_alive, _aliveNext) = (_aliveNext, _alive);

        // Ground and trees coming down.
        foreach (var l in _sim.Physics.Landings)
        {
            if (!_fog.Sees(l.X, l.Z)) continue;
            var at = new Vector3(l.X + 0.5f, l.Y + 0.5f, l.Z + 0.5f) * bs;
            if (l.Section == 0) Want(Sfx.TreeFall, at);
            else if (l.Splash) Want(Sfx.Splash, at);
            else Want(l.Broke || l.Blocks >= 12 ? Sfx.Rumble : Sfx.StoneDrop, at);
        }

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
    /// A worker's stroke at its work, heard in the tick it is seen to land (see <see cref="UnitRenderer.StrokeAt"/>:
    /// each worker keeps its own beat, so a crew does not strike as one).
    /// </summary>
    private void Work(int i, Vector3 at, long tick)
    {
        var u = _sim.Units;
        if (u.Phase[i] != JobPhase.Working) return;
        var work = UnitRenderer.WorkOf(u.Job[i]);
        // This tick is drawn from the one before it up to it: the stroke that lands on the way.
        if (UnitRenderer.StrokeAt(work, u.Id[i], tick).Stroke == UnitRenderer.StrokeAt(work, u.Id[i], tick - 1).Stroke) return;
        Sfx? s = u.Job[i] switch
        {
            UnitJob.Build or UnitJob.Ramp => Sfx.Hammer,
            UnitJob.Quarry => Sfx.Pick,
            UnitJob.Gather or UnitJob.Dig or UnitJob.Tunnel => KindOf(u.JobBlock[i]),
            _ => null,
        };
        if (s is { } sound) Want(sound, at);
    }

    /// <summary>What a stroke at a block sounds like: an axe in wood, a pick in stone and ore, a spade in the rest.</summary>
    private static Sfx KindOf(BlockType b)
    {
        string name = b.ToString();
        if (name.Contains("Wood") || name.Contains("Leaves") || name.Contains("Needles") || name.Contains("Stem") || BlockInfo.IsBush(b)) return Sfx.Chop;
        if (name.Contains("Stone") || name.Contains("Ore") || name.Contains("Coal") || name.Contains("Crystal") || name.Contains("Gold") || b == BlockType.Bedrock) return Sfx.Pick;
        return Sfx.Dig;
    }

    private void Want(Sfx s, Vector3 at)
    {
        var flat = new Vector2(at.X - Focus.X, at.Z - Focus.Z);
        float d = flat.Length();
        if (d > HearRange) return;
        _pending.Add((s, at, d));
    }

    /// <summary>Starts the nearest of the tick's sounds, a few of each kind; blows beyond those swell the battle loop.</summary>
    private void StartPending(int blows)
    {
        _startedThisTick.Clear();
        _pending.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        int started = 0, blowsPlayed = 0;
        foreach (var (s, at, _) in _pending)
        {
            if (started >= PerTick) break;
            int n = _startedThisTick.GetValueOrDefault(s);
            if (n >= PerKindPerTick) continue;
            _startedThisTick[s] = n + 1;
            started++;
            if (s is Sfx.SwordClash or Sfx.SpearThrust or Sfx.Crush or Sfx.ShieldBlock) blowsPlayed++;
            PlayAt(s, at);
        }
        // Every blow heard adds to the din; it fades over a couple of seconds once the fighting stops.
        _din = Math.Min(1.5f, _din + Math.Max(0, blows - blowsPlayed) * 0.03f + blowsPlayed * 0.01f);
    }

    private void PlayAt(Sfx s, Vector3 at)
    {
        var p = _voices[_nextVoice];
        _nextVoice = (_nextVoice + 1) % _voices.Count;
        p.Stream = SoundBank.Effect(s, _rng.Next(SoundBank.Takes));
        p.PitchScale = 0.93f + 0.14f * (float)_rng.NextDouble();
        p.VolumeDb = Gain(s);
        p.Position = at;
        p.Play();
        Played[s] = Played.GetValueOrDefault(s) + 1;
    }

    /// <summary>Decibels each kind is played at in the world.</summary>
    private static float Gain(Sfx s) => s switch
    {
        Sfx.Chop or Sfx.Pick or Sfx.Dig or Sfx.Hammer => -14f,
        Sfx.BowRelease or Sfx.ArrowHit or Sfx.MagicBolt => -13f,
        Sfx.Heal => -15f,
        Sfx.Blast or Sfx.Rumble or Sfx.TreeFall => -8f,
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
            case GameEventKind.BuildingFinished or GameEventKind.GreatWorkBegun or GameEventKind.BandJoined or GameEventKind.TributeSent or GameEventKind.OrderPosted:
                PlayUi(Sfx.Built, 0.7f, minGap: 1.5);
                break;
            case GameEventKind.ResearchDone or GameEventKind.TechDiscovered or GameEventKind.RuinSearched or GameEventKind.LairCleared:
                PlayUi(Sfx.Researched, 0.7f, minGap: 1.5);
                break;
            case GameEventKind.UnitTrained:
                PlayUi(Sfx.Trained, 0.6f, minGap: 1);
                break;
            case GameEventKind.TownHallDestroyed or GameEventKind.TownHallCaptured or GameEventKind.TownLost or GameEventKind.SiteLost
                or GameEventKind.AwakeningStage or GameEventKind.BroodRising or GameEventKind.WaveCame or GameEventKind.LairRaid or GameEventKind.Ambushed or GameEventKind.DeadRaised or GameEventKind.UnitLostToHazard or GameEventKind.BoatLost or GameEventKind.BossRampage or GameEventKind.WarlordTaunt or GameEventKind.TownNeedsHelp:
                PlayUi(Sfx.Doom, 0.8f, minGap: 6);
                break;
            case GameEventKind.EnemyTownHallDestroyed or GameEventKind.EnemyTownHallTaken or GameEventKind.TownConquered or GameEventKind.SiteTaken
                or GameEventKind.GreatWorkFinished or GameEventKind.BoatTaken:
                PlayUi(Sfx.Fanfare, 0.8f, minGap: 4);
                break;
        }
    }

    /// <summary>Moves the listener with the camera and sets the loops' levels. Call once a frame.</summary>
    public void UpdateFrame(float delta, bool paused)
    {
        _now += delta;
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
        }
        if (!paused) _din = Math.Max(0, _din - delta * 0.5f);

        Level(Loop.Wind, 0.18f + 0.35f * (1 - near) + (weather == Weather.Storm ? 0.35f : 0), delta);
        Level(Loop.Birds, part == DayPart.Day && !wet ? 0.35f * near : part == DayPart.Twilight && !wet ? 0.12f * near : 0, delta);
        Level(Loop.Crickets, part == DayPart.Night && !wet ? 0.3f * near : part == DayPart.Twilight && !wet ? 0.12f * near : 0, delta);
        Level(Loop.Rain, weather == Weather.Storm ? 0.7f : weather == Weather.Rain ? 0.45f : 0, delta);
        Level(Loop.Fire, _fireNear * 0.8f, delta);
        Level(Loop.Battle, Mathf.Clamp(_din, 0, 1) * 0.55f * Mathf.Lerp(0.5f, 1, near), delta);
    }

    /// <summary>Eases a loop toward a level (0..1) over about a second.</summary>
    private void Level(Loop l, float target, float delta)
    {
        float v = Mathf.Lerp(_loopLevel[l], target, Mathf.Min(1, delta * 1.5f));
        _loopLevel[l] = v;
        _loops[l].VolumeDb = v < 0.001f ? -80f : Mathf.LinearToDb(v);
    }

    /// <summary>How loud fire is round the camera's ground point (0..1): burning blocks seen near it, the nearer and more the louder.</summary>
    private float FireNear()
    {
        if (_sim.Fire.Count == 0) return 0;
        float bs = ChunkMesher.BlockSize, range = HearRange, sum = 0;
        foreach (var (x, y, z) in _sim.Fire.All())
        {
            if (!_fog.Sees(x, z)) continue;
            float d = new Vector2(x * bs - Focus.X, z * bs - Focus.Z).Length();
            if (d < range) sum += 1 - d / range;
        }
        return Mathf.Clamp(sum / 12f, 0, 1);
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
        return $"sound={SoundSettings.Level.ToString().ToLowerInvariant()} sounds_played={total} sound_kinds={(kinds.Count > 0 ? string.Join(",", kinds) : "none")} loops={loops}";
    }

    private IEnumerable<string> LoopLevels()
    {
        foreach (Loop l in Enum.GetValues<Loop>()) yield return $"{l}:{_loopLevel[l]:F2}";
    }
}
