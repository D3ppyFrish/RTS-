using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;
using Rts.Sim.Content;
using Rts.Sim.Units;

namespace Rts.Game;

// Units whose nerve goes (the look only). The rules break a unit whose morale runs out (CombatSystem.StartRout): for
// CombatSystem.RoutTicks it obeys nobody and runs for home, or away from the enemy, and then it rallies. Here each is
// followed from wavering to rallying, on the match's clock; its poses are Detail/DetailedUnits.Panic.cs's, the dirt off
// its heels CombatRenderer.Panic.cs's and its cry Sounds.Panicked's.
public partial class UnitRenderer
{
    /// <summary>--panic=off: units that break just walk away, as they used to.</summary>
    public static bool Panics { get; set; } = true;

    /// <summary>The morale at which a unit in a fight begins to look as though it might break; at CombatSystem.BreakMorale it does.</summary>
    private const int WaverMorale = 55;

    /// <summary>The longest (seconds) one stands there before it goes.</summary>
    private const float MostDawns = 0.3f;

    private sealed class Frightened
    {
        /// <summary>The tick it broke (-1 for one that only wavers), the tick it rallied (-1 for one that has not), and where it stood as it broke.</summary>
        public long Broke = -1, Rallied = -1;
        public float X, Z;
        public float Waver, Panic;
        /// <summary>Seconds since it broke when it was last drawn, how far (blocks) it has been drawn running since its foot last came down, and the frame.</summary>
        public float Since = -1f, Ran;
        public long Frame;
        public bool Cowers;
        /// <summary>How long (seconds) it stands there before it goes: a line that breaks as one does not start as one. And whether it is still to cry out.</summary>
        public float Dawns;
        public bool Cries;
    }

    private readonly Dictionary<int, Frightened> _frights = new();
    private readonly List<int> _frightsOver = new();
    private long _frightTick = -1;
    private int _broke, _rallied, _cowered, _wavered, _running, _shaking;

    /// <summary>Feet of those running for their lives that came down hard this frame: where (metres), and which way they go.</summary>
    public readonly List<(Vector3 At, Vector3 Way, float Size)> Heels = new();

    /// <summary>Those that broke since <c>Sounds.Panicked</c> last asked: where, and how big (a man 1).</summary>
    public readonly List<(Vector3 At, float Size, bool Mounted)> PanicsHeard = new();

    /// <summary>For scripted tests: units seen to break, rally, cower with nowhere to run, and waver so far; those running and shaking now.</summary>
    public string DescribePanic() =>
        $"nerves_broke={_broke} nerves_rallied={_rallied} nerves_cowered={_cowered} nerves_wavered={_wavered} in_flight={_running} shaking={_shaking} {_detail.DescribePanic()}";

    /// <summary>One of <see cref="DescribePanic"/>'s counts by a short name, for a script to wait on.</summary>
    public int PanicSeen(string what) => what switch
    {
        "rallied" => _rallied, "cowered" => _cowered, "wavered" => _wavered, "now" => _running, _ => _broke,
    };

    /// <summary>For scripted input: the unit that broke last that is still there (its id), 0 for none.</summary>
    public int PanicLast { get; private set; }

    /// <summary>Lets go of those that are gone or have themselves in hand again.</summary>
    private void FindFrights()
    {
        Heels.Clear();
        (_running, _shaking) = (0, 0);
        // Played back from an earlier tick (a replay rewound): nobody has broken that did.
        if (_sim.Tick < _frightTick) _frights.Clear();
        _frightTick = _sim.Tick;
        if (_frights.Count == 0) return;
        _frightsOver.Clear();
        foreach (var (id, f) in _frights) if (_sim.Units.IndexOf(id) < 0 || f.Frame < _frame - 600) _frightsOver.Add(id);
        foreach (int id in _frightsOver)
        {
            if (_frights[id].Broke >= 0 && !_climbs.ContainsKey(id)) Room(ref _shiftById, id) = Vector3.Zero;
            _frights.Remove(id);
        }
    }

    /// <summary>Whether unit <paramref name="i"/> can lose its nerve at all, as the rules have it, and has a body to show it.</summary>
    private static bool CanBreak(UnitDef def) => def.Role != UnitRole.Monster && !def.OneOfAKind && !def.Machine && !def.Undead && !def.IsBoat && !def.SiegeTower && !IsEngine(def) && !IsCart(def);

    /// <summary>
    /// Steps unit <paramref name="i"/> through losing its nerve and getting it back, and where it is drawn
    /// (<paramref name="x"/>, <paramref name="z"/>, blocks): it is thrown back on its heels (a horse on its hind legs) for a
    /// moment before it runs, and makes that up in its first strides. <paramref name="pace"/> is how fast it is drawn to go,
    /// for how fast it does (blocks a second).
    /// </summary>
    private DetailedUnits.Fright StepPanic(int i, int id, UnitDef def, float alpha, float delta, bool held, ref float x, ref float z, ref float pace)
    {
        var u = _sim.Units;
        int rout = u.Rout[i];
        // In a fight, or just out of one, its nerve going.
        float waver = rout == 0 && !held && u.Morale[i] < WaverMorale && u.LastFight[i] > 0 && _sim.Tick - u.LastFight[i] < 3 * Simulation.TicksPerSecond && u.Called[i] == 0
            ? Math.Clamp((WaverMorale - u.Morale[i]) / (float)(WaverMorale - CombatSystem.BreakMorale), 0f, 1f) : 0f;
        if (!_frights.TryGetValue(id, out var f))
        {
            if (rout == 0 && waver <= 0f || !Panics || !CanBreak(def)) return None;
            _frights[id] = f = new Frightened();
        }
        bool seen = f.Frame >= _frame - 2;
        f.Frame = _frame;
        if (rout > 0 && f.Broke < 0)
        {
            (f.Broke, f.Rallied, f.Since, f.Ran, f.Cowers) = (_sim.Tick - (CombatSystem.RoutTicks - rout), -1, -1f, 0f, false);
            // Seen to break, not come upon already running.
            bool now = _sim.Tick - f.Broke <= 4;
            (f.X, f.Z) = now ? (x, z) : (float.NaN, 0f);
            (f.Panic, f.Dawns, f.Cries) = (0f, now ? MostDawns * DetailedUnits.Lot(id, 41) : 0f, now && !held);
            _broke++;
            PanicLast = id;
        }
        else if (rout == 0 && f.Broke >= 0 && f.Rallied < 0)
        {
            f.Rallied = _sim.Tick;
            _rallied++;
        }
        float rallied = f.Rallied < 0 ? 99f : Math.Max(0f, (_sim.Tick - f.Rallied + alpha) / Simulation.TicksPerSecond);
        if (f.Rallied >= 0 && rallied >= DetailedUnits.RallySeconds) (f.Broke, f.Rallied, rallied) = (-1, -1, 99f);
        if (waver > 0.3f && f.Waver <= 0.3f && f.Broke < 0) _wavered++;
        f.Waver = seen ? Mathf.MoveToward(f.Waver, waver, delta * 1.6f) : waver;
        float since = f.Broke < 0 ? 99f : (_sim.Tick - 1 - f.Broke + alpha) / Simulation.TicksPerSecond - f.Dawns;
        bool gone = rout > 0 && since >= 0f;
        // It breaks from one frame to the next (its body follows on its springs), and comes to itself more slowly.
        f.Panic = held ? Mathf.MoveToward(f.Panic, 0f, delta * 6f) : gone ? 1f : rout > 0 ? 0f : Mathf.MoveToward(f.Panic, 0f, delta * 3f);
        if (gone && f.Cries)
        {
            f.Cries = false;
            if (PanicsHeard.Count < 24) PanicsHeard.Add((new Vector3(x, u.Y[i] + 1.5f, z) * ChunkMesher.BlockSize, Math.Max(0.5f, _detail.Tall(_modelByOwnerDef[LookOwner(i) & 7][LookDef(i)])) / 0.97f, def.Role == UnitRole.Cavalry));
        }
        if (f.Waver <= 0f && f.Panic <= 0f && f.Broke < 0)
        {
            _frights.Remove(id);
            return None;
        }
        since = Math.Max(0f, since);
        bool mounted = def.Role == UnitRole.Cavalry;
        if (!float.IsNaN(f.X) && f.Broke >= 0 && (rout == 0 || held)) (f.X, Room(ref _shiftById, id)) = (float.NaN, Vector3.Zero);
        else if (rout > 0 && !float.IsNaN(f.X) && !_climbs.ContainsKey(id))
        {
            float a = mounted ? 0.34f : 0.14f, b = mounted ? 1f : 0.62f, h = Math.Clamp((since - a) / (b - a), 0f, 1f), on = h * h * (3f - 2f * h);
            float gx = x - f.X, gz = z - f.Z, way = MathF.Sqrt(gx * gx + gz * gz);
            // Taken somewhere else altogether meanwhile, it is drawn there.
            if (h >= 1f || way > 6f) (f.X, Room(ref _shiftById, id)) = (float.NaN, Vector3.Zero);
            else
            {
                (x, z) = (f.X + gx * on, f.Z + gz * on);
                Room(ref _shiftById, id) = new Vector3(gx * (on - 1f), 0f, gz * (on - 1f)); // what is drawn over it goes with it
                pace = pace * on + way * 6f * h * (1f - h) / (b - a);
            }
        }
        if (rout > 0 && !held)
        {
            _running++;
            // Its feet coming down, a stride apart, and what they throw up.
            float step = mounted ? 1.7f : 0.8f;
            f.Ran += pace * delta;
            if (pace < 0.3f)
            {
                if (since > 0.8f && !f.Cowers) (f.Cowers, _cowered) = (true, _cowered + 1);
            }
            else if (f.Ran >= step)
            {
                f.Ran %= step;
                float yaw = id < _yawById.Length ? _yawById[id] : 0f;
                if (Heels.Count < 64 && !(id < _waterById.Length && _waterById[id].Wade > 0f)) Heels.Add((new Vector3(x, u.Y[i], z) * ChunkMesher.BlockSize, new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw)), mounted ? 1.6f : 1f));
            }
        }
        else if (f.Waver > 0.3f) _shaking++;
        if (f.Panic > 0f) _detail.CountPanic(_modelByOwnerDef[LookOwner(i) & 7][LookDef(i)], id, f.Since, since, pace > 0.3f);
        f.Since = since;
        return new DetailedUnits.Fright((rout > 0 ? 1f : f.Waver) * (1f - f.Panic), f.Panic, since, rallied);
    }

    private static readonly DetailedUnits.Fright None = new(0f, 0f, 99f, 99f);

    /// <summary>How far over the plain model of one running for its life is tipped (radians, forwards positive), for those drawn far off.</summary>
    private float PanicTip(in DetailedUnits.Fright f, int id, bool runs) =>
        f.Panic <= 0f ? 0f : f.Panic * (f.Broke < DetailedUnits.RecoilSeconds ? -0.35f * MathF.Sin(MathF.PI * f.Broke / DetailedUnits.RecoilSeconds)
            : runs ? 0.24f + 0.09f * MathF.Sin(_time * 12f + id) : 0.34f + 0.03f * MathF.Sin(_time * 31f + id));
}
