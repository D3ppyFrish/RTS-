using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Game;

// Climbing (the look only). In the rules a unit goes up a siege ladder, through a siege tower, off a wall or out of a pit
// in a single tick, and Clan Kage's climbers and the archers posted on a wall wait at its foot and then stand on top.
// Drawn, each goes the way there: to the foot, up the rungs or the face hand over hand and over the edge at the top; or
// back first over the edge, down, and off with a jump for the last of it. A short drop off a ledge is a jump down, bent
// knees and all, and a beast leaps where a person climbs. The rules have it at the other end from the first tick, so what
// is drawn is a little behind and catches up at a run; its ring and all else drawn by its place go with it (DrawnAt).
public partial class UnitRenderer
{
    /// <summary>--climbs=off: units are at the top or the bottom at once, as the rules have it.</summary>
    public static bool Climbing { get; set; } = true;

    /// <summary>What a climber is at: getting to the foot (or the edge), over the edge, on the face, over the top, in the air, a beast's leap, and running to where the rules have it; and the ways one arrives (UnitRenderer.Arrivals.cs): out of a door, out of the ground, a jump aboard or ashore.</summary>
    private enum ClimbStage { Approach, Over, Face, Top, Fall, Leap, CatchUp, Door, Grave, Bound, Aside }

    /// <summary>A way up or down between two columns: the lower one it hangs in, which way the face is from there, and the levels at its foot and its top (blocks, as drawn).</summary>
    private readonly record struct Face(float X, float Z, float FaceX, float FaceZ, float Low, float High, bool Up, bool Rungs, bool Tower)
    {
        public bool Same(in Face o) => X == o.X && Z == o.Z && Up == o.Up;
    }

    private sealed class Climb
    {
        public Face On;
        /// <summary>The next one, met before it was done with this.</summary>
        public Face? Next;
        public ClimbStage Stage;
        /// <summary>Kept in step with a climb the rules take their time over (Clan Kage's, an archer going up to its post), rather than its own pace.</summary>
        public bool Timed;
        public float X, Y, Z;
        /// <summary>How fast it is falling (blocks a second), how far through its stage it is, and where it was when that began.</summary>
        public float Speed, T, FromX, FromY, FromZ;
        /// <summary>Where the rules had it last frame (blocks).</summary>
        public float WasX, WasZ;
        /// <summary>How far its hands and feet are on the face (0..1), how far into landing (1 just landed), and how fast it goes up or down, and over the ground (blocks a second).</summary>
        public float Grip, Landed, Pace, Run;
        /// <summary>Seconds since the rules had it at the other end, and the order they set out in.</summary>
        public float Behind;
        /// <summary>Where it was drawn the frame before.</summary>
        public (float X, float Y, float Z)? Last;
        public int Seq;
        public int Frame;
        /// <summary>One arriving: how long it waits its turn, whether it is a tree that wakes, and whether it goes aboard rather than ashore.</summary>
        public float Wait;
        /// <summary>The building it walks out of, or the boat it jumps to or from (its id).</summary>
        public int Door;
        /// <summary>One put ashore: how far from where the rules have it it lands, clear of the boat's side, and where the rules had it then (blocks).</summary>
        public Vector3 Off;
        public float HeldX, HeldZ;
        public bool Wood, Aboard;
        /// <summary>One walking out of a door too low for it: where the front of the building is, and how much it has to duck (0..1).</summary>
        public float Lintel, Low;
    }

    /// <summary>Where a unit stood in the rules when it was last drawn, to tell when it goes up or down more than a step.</summary>
    private struct Stood
    {
        public int Frame, Level;
        public long Tick;
        public float X, Z;
        /// <summary>The boat it was aboard, 0 for none.</summary>
        public int Aboard;
    }

    private readonly Dictionary<int, Climb> _climbs = new();
    private Stood[] _stoodById = new Stood[1024];
    private static Vector3[] _shiftById = new Vector3[1024];
    private int _climbSeq;
    private float _climbLate;

    // Seen so far, for scripted checks.
    private int _climbsUp, _climbsDown, _climbsLadder, _climbsTower, _jumpsDown, _leapsUp, _climbFalls, _climbing, _climbingNow, _topMost;

    /// <summary>For the scripted input's <c>print</c>: units on a face now; faces gone up and down so far, of those the ones by a ladder and through a siege tower; jumps down off a ledge, beasts' leaps, climbers struck off a face, the most on faces at once, and the longest one was still on a face after the rules had it over (seconds).</summary>
    public string DescribeClimbs() =>
        $"on_faces={_climbing} climbed_up={_climbsUp} climbed_down={_climbsDown} ladder_climbs={_climbsLadder} tower_climbs={_climbsTower} "
        + $"jumps_down={_jumpsDown} leaps_up={_leapsUp} fell_climbing={_climbFalls} most_on_faces={_topMost} "
        + string.Create(System.Globalization.CultureInfo.InvariantCulture, $"climb_late={_climbLate:0.0}");

    /// <summary>How far unit <paramref name="id"/> is drawn from where the rules have it (blocks), while it climbs or comes after, is out on a field (FieldRenderer.cs), stood by its kill (UnitRenderer.Hunters.cs) or makes room for the next one (UnitRenderer.Elbow.cs).</summary>
    private static Vector3 ShiftOf(int id) => (id < _shiftById.Length ? _shiftById[id] : Vector3.Zero) + FieldRenderer.ShiftOf(id) + ElbowOf(id)
        + (Lagging.Count > 0 && Lagging.TryGetValue(id, out var behind) ? behind : Vector3.Zero);

    /// <summary>How far unit i is drawn from where it stands while it climbs or falls, is out on a field or makes room for the next one (blocks), for what is drawn over it: its health bar, icon and blood.</summary>
    public static Vector3 ShiftAt(Simulation sim, int i) => ShiftOf(sim.Units.Id[i]);

    /// <summary>The same for the unit with that id, also one that has just fallen.</summary>
    public static Vector3 ShiftFor(int id) => ShiftOf(id);

    /// <summary>Blocks a second a climber goes up and down a face, at its own pace.</summary>
    private const float ClimbPace = 4.6f, DescendPace = 6f;

    /// <summary>How far under the top a climber's feet are (of its height) as its hands go over the edge, and how high over the ground it lets go on its way down.</summary>
    private const float HangShare = 0.62f, LetGoLadder = 1.1f, LetGoFace = 2.2f;

    /// <summary>Seconds it takes over the edge, up and down.</summary>
    private const float TopSeconds = 0.34f, OverSeconds = 0.3f;

    /// <summary>Blocks a second a second a unit falls at.</summary>
    private const float Gravity = 34f;

    /// <summary>The most columns off a unit can be at the other end of a climb; further, it did not climb there.</summary>
    private const float ClimbReach = 4.5f;

    /// <summary>
    /// Where unit <paramref name="i"/> is drawn (blocks), given where the rules have it this frame: there, unless it is
    /// climbing, jumping down or coming after (<paramref name="climb"/>).
    /// </summary>
    private (float X, float Y, float Z) StepClimb(int i, int id, float x, float y, float z, float alpha, float delta, string model, out Climb? climb)
    {
        var u = _sim.Units;
        if (id >= _stoodById.Length) Array.Resize(ref _stoodById, Math.Max(id + 1, _stoodById.Length * 2));
        ref var stood = ref _stoodById[id];
        var was = stood;
        stood = new Stood { Frame = _frame, Level = u.Y[i], Tick = _sim.Tick, X = u.X[i].ToFloat(), Z = u.Z[i].ToFloat(), Aboard = u.Aboard[i] };
        _climbs.TryGetValue(id, out climb);
        var def = _sim.Content.Units[u.Def[i]];
        if (Arrivals)
        {
            // New this moment, or gone aboard or ashore (UnitRenderer.Arrivals.cs).
            if (_newborn.Count > 0 && _newborn.Remove(id) && climb == null) climb = ComesIn(i, id, def, model, x, y, z);
            else if (was.Frame >= _frame - 1 && was.Aboard != stood.Aboard && (was.Aboard == 0 || stood.Aboard == 0) && _sim.Tick - was.Tick <= MostTicks
                && u.Hp[i] > 0 && _drawnById[id].Seen && MathF.Abs(_drawnById[id].X - x) + MathF.Abs(_drawnById[id].Z - z) < 14f)
                climb = Jumps(i, id, stood.Aboard != 0 ? stood.Aboard : was.Aboard, stood.Aboard != 0, climb);
            if (climb != null && (Arrives(climb.Stage) || stood.Aboard != 0 && climb.Stage == ClimbStage.CatchUp))
            {
                climb.Behind += delta;
                if (climb.Stage == ClimbStage.CatchUp) Go(id, climb, x, y, z, delta, model);
                else Come(id, climb, x, y, z, delta, model, def);
                return Came(id, ref climb, x, y, z, delta);
            }
        }
        // Not the ones that fly, sail, burrow, are carried, or have just come into view or gone a long way at once.
        bool able = Climbing && !def.Flies && !def.IsBoat && !def.Machine && !def.SiegeTower && u.Aboard[i] == 0 && u.Engulfed[i] == 0 && u.Penned[i] == 0;
        if (!able || was.Frame < _frame - 1 || _sim.Tick - was.Tick > MostTicks)
        {
            if (climb != null) Drop(id);
            climb = null;
            if (!able || was.Frame < _frame - 1) return (x, y, z);
            was = stood;
        }
        bool person = _detail.Climbs(model);
        // Clan Kage's climbers and archers on their way up to a post: on the face as far as they have come.
        float along = 0f;
        Face timed = default;
        bool working = person && climb is not { Stage: ClimbStage.Fall } && Working(i, alpha, out timed, out along);
        // It went up or down more than a step since it was last drawn.
        int rise = u.Y[i] - was.Level;
        if (Math.Abs(rise) >= 2)
        {
            float far = Math.Max(Math.Abs(stood.X - was.X), Math.Abs(stood.Z - was.Z));
            if (far < ClimbReach && !JustStepped(i) && Between(was, stood, out var face))
            {
                if (climb is { Timed: true } && climb.On.Same(face))
                {
                    // Up on top at last (or down at the foot): over the edge, or off.
                    climb.Timed = false;
                    climb.Behind = 0f;
                    Go(climb, face.Up ? ClimbStage.Top : ClimbStage.Fall);
                }
                else if (climb != null && climb.Stage is not (ClimbStage.CatchUp or ClimbStage.Fall))
                {
                    if (climb.Next != null) { Drop(id); climb = null; }
                    else climb.Next = face;
                }
                else climb = Begin(id, face, person, climb);
            }
            else if (climb != null) { Drop(id); climb = null; }
        }
        if (working && climb == null)
        {
            climb = Begin(id, timed, person, null);
            climb.Timed = true;
        }
        if (climb == null) return (x, y, z);
        climb.Frame = _frame;
        climb.Behind += climb.Timed ? 0f : delta;
        if (climb.Stage != ClimbStage.CatchUp) _climbLate = Math.Max(_climbLate, climb.Behind);
        if (climb.Timed && !working)
        {
            // Struck, or sent elsewhere: it lets go.
            climb.Timed = false;
            climb.Next = null;
            Go(climb, climb.On.Up ? ClimbStage.Fall : ClimbStage.Face);
            if (climb.On.Up) _climbFalls++;
            else climb.On = climb.On with { Up = true };
        }
        if (climb.Timed) Hold(climb, along, delta, model);
        else Go(id, climb, x, y, z, delta, model);
        return Came(id, ref climb, x, y, z, delta);
    }

    /// <summary>What a climb came to this frame: how fast it went, how far it is drawn from where the rules have it, and whether it is done.</summary>
    private (float X, float Y, float Z) Came(int id, ref Climb? going, float x, float y, float z, float delta)
    {
        var climb = going!;
        climb.Frame = _frame;
        var (bx, before, bz) = climb.Last ?? (climb.X, climb.Y, climb.Z);
        climb.Last = (climb.X, climb.Y, climb.Z);
        if (delta > 1e-5f)
        {
            float run = MathF.Sqrt((climb.X - bx) * (climb.X - bx) + (climb.Z - bz) * (climb.Z - bz)) / delta;
            climb.Run = Mathf.Lerp(climb.Run, climb.Stage is ClimbStage.Approach or ClimbStage.CatchUp or ClimbStage.Door ? run : 0f, 1f - MathF.Exp(-delta * 16f));
            climb.Pace = Mathf.Lerp(climb.Pace, (climb.Y - before) / delta, 1f - MathF.Exp(-delta * 16f));
        }
        climb.Landed = Math.Max(0f, climb.Landed - delta * 3.4f);
        bool on = climb.Stage == ClimbStage.Face || climb.Stage == ClimbStage.Over || climb.Stage == ClimbStage.Top && climb.T < 0.55f;
        climb.Grip = Mathf.MoveToward(climb.Grip, on ? 1f : 0f, delta * (on ? 9f : 6f));
        if (climb.Stage == ClimbStage.Face) _climbingNow++;
        var at = (climb.X, climb.Y, climb.Z);
        Room(ref _shiftById, id) = new Vector3(climb.X - x, climb.Y - y, climb.Z - z);
        if (climb.Stage == ClimbStage.CatchUp && climb.Landed <= 0f && climb.Grip <= 0f
            && MathF.Abs(climb.X - x) + MathF.Abs(climb.Z - z) < 0.06f && MathF.Abs(climb.Y - y) < 0.1f)
        {
            Drop(id);
            going = null;
        }
        return at;
    }

    private static ref Vector3 Room(ref Vector3[] of, int id)
    {
        if (id >= of.Length) Array.Resize(ref of, Math.Max(id + 1, of.Length * 2));
        return ref of[id];
    }

    /// <summary>The most ticks between two frames for a unit's rise from one to the next to be told apart from a long way gone.</summary>
    private const int MostTicks = 12;

    /// <summary>Those no longer drawn (dead, gone into the fog or aboard) are done climbing.</summary>
    private void EndClimbs()
    {
        (_climbing, _climbingNow) = (_climbingNow, 0);
        _topMost = Math.Max(_topMost, _climbing);
        if (_climbs.Count == 0) return;
        _doneClimbing.Clear();
        foreach (var (id, c) in _climbs) if (c.Frame != _frame) _doneClimbing.Add(id);
        foreach (int id in _doneClimbing) Drop(id);
    }
    private readonly List<int> _doneClimbing = new();

    private void Drop(int id)
    {
        _climbs.Remove(id);
        if (id < _shiftById.Length) _shiftById[id] = Vector3.Zero;
    }

    /// <summary>Whether unit i has just gone through the shadows (Clan Kage's Shadow step) rather than up anything.</summary>
    private bool JustStepped(int i)
    {
        var u = _sim.Units;
        foreach (var s in _sim.Combat.ShadowSteps)
            if (s.Owner == u.Owner[i] && CombatSystem.StepShowTicks - s.Left <= MostTicks
                && Math.Abs(u.X[i].ToFloat() - s.ToX) < 5f && Math.Abs(u.Z[i].ToFloat() - s.ToZ) < 5f) return true;
        return false;
    }

    private Climb Begin(int id, in Face face, bool person, Climb? from)
    {
        var c = from ?? new Climb();
        if (from == null)
        {
            // From where it was last drawn.
            ref var drawn = ref _drawnById[id];
            (c.X, c.Y, c.Z) = (drawn.X, drawn.Y, drawn.Z);
        }
        (c.On, c.Next, c.Behind, c.Seq) = (face, null, 0f, ++_climbSeq);
        _climbs[id] = c;
        if (!person || !face.Up && !face.Rungs && face.High - face.Low < 3.6f)
        {
            Go(c, face.Up ? ClimbStage.Leap : ClimbStage.Fall);
            c.Speed = face.Up ? 0f : -2.2f; // it hops off the edge
            if (face.Up) _leapsUp++;
            else _jumpsDown++;
        }
        else
        {
            Go(c, ClimbStage.Approach);
            if (face.Up) _climbsUp++;
            else _climbsDown++;
            if (face.Tower) _climbsTower++;
            else if (face.Rungs) _climbsLadder++;
        }
        return c;
    }

    private static void Go(Climb c, ClimbStage stage)
    {
        (c.Stage, c.T, c.FromX, c.FromY, c.FromZ) = (stage, 0f, c.X, c.Y, c.Z);
        if (stage == ClimbStage.Fall) c.Speed = 0f;
    }

    /// <summary>
    /// The face a unit went up or down between where it stood before and where it stands now: the lower column of the two,
    /// and the side of it there is something to climb. False where it was lifted or let down on the spot.
    /// </summary>
    private bool Between(in Stood was, in Stood now, out Face face)
    {
        bool up = now.Level > was.Level;
        var (low, high) = up ? (was, now) : (now, was);
        int lx = Mathf.FloorToInt(low.X), lz = Mathf.FloorToInt(low.Z);
        face = default;
        if (lx == Mathf.FloorToInt(high.X) && lz == Mathf.FloorToInt(high.Z)) return false;
        return FaceBy(lx, low.Level, lz, high.X, high.Z, high.Level, up, out face);
    }

    /// <summary>The face from column (lx, lz) at level <paramref name="ll"/> up towards (hx, hz) at level <paramref name="hl"/>.</summary>
    private bool FaceBy(int lx, int ll, int lz, float hx, float hz, int hl, bool up, out Face face)
    {
        var w = _sim.World;
        float dx = hx - (lx + 0.5f), dz = hz - (lz + 0.5f);
        int best = -1;
        float most = -1f;
        for (int k = 0; k < 4; k++)
        {
            var (sx, sz) = SidesOf[k];
            float score = (sx * dx + sz * dz) / Math.Max(0.01f, MathF.Sqrt(dx * dx + dz * dz));
            if (score <= 0.05f) continue;
            if (w.InBounds(lx + sx, hl - 1, lz + sz) && BlockInfo.IsSolid(w.Get(lx + sx, hl - 1, lz + sz))) score += 2f;
            if (score > most) (best, most) = (k, score);
        }
        face = default;
        if (best < 0) return false;
        bool rungs = w.InBounds(lx, ll, lz) && w.Get(lx, ll, lz) == BlockType.Ladder, tower = false;
        if (rungs)
            foreach (var l in _sim.Economy.Ladders)
                if (l.X == lx && l.Z == lz) { tower = l.Tower != 0; break; }
        var (fx, fz) = SidesOf[best];
        float foot = ll + ChunkRenderer.GroundDrop(lx + 0.5f, ll, lz + 0.5f);
        float top = hl + ChunkRenderer.GroundDrop(lx + 0.5f + fx, hl, lz + 0.5f + fz);
        face = new Face(lx + 0.5f, lz + 0.5f, fx, fz, foot, top, up, rungs, tower);
        return true;
    }

    private static readonly (int X, int Z)[] SidesOf = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    /// <summary>
    /// The climb unit i is busy with in the rules, and how far through it is (0..1): Clan Kage's up or down a face, and a
    /// soldier's up onto the wall or tower it is posted on.
    /// </summary>
    private bool Working(int i, float alpha, out Face face, out float along)
    {
        var u = _sim.Units;
        (face, along) = (default, 0f);
        if (u.Phase[i] != JobPhase.Working) return false;
        int cx = Mathf.FloorToInt(u.X[i].ToFloat()), cz = Mathf.FloorToInt(u.Z[i].ToFloat());
        if (u.Job[i] == UnitJob.Climb)
        {
            if (!_sim.Economy.ClimbOf(i, out var r)) return false;
            bool up = r.ToY > r.FootY;
            along = (u.JobTimer[i] + alpha) / Math.Max(1f, _sim.Content.Combat.Climb.TicksPerLevel * r.Levels);
            return up ? FaceBy(r.FootX, r.FootY, r.FootZ, r.ToX + 0.5f, r.ToZ + 0.5f, r.ToY, true, out face)
                : FaceBy(r.ToX, r.ToY, r.ToZ, r.FootX + 0.5f, r.FootZ + 0.5f, r.FootY, false, out face);
        }
        if (u.Job[i] != UnitJob.Post || _sim.Buildings.Get(u.JobTarget[i]) is not { } b) return false;
        int top = b.Y + b.Shape.Height;
        if (top - u.Y[i] < 2) return false;
        along = (u.JobTimer[i] + alpha) / Math.Max(1f, EconomySystem.ClimbTicks * b.Shape.Height);
        return FaceBy(cx, u.Y[i], cz, u.JobX[i] + 0.5f, u.JobZ[i] + 0.5f, top, true, out face);
    }

    /// <summary>Where a climber of <paramref name="model"/> hangs on its face: how far from the middle of the lower column towards it (blocks).</summary>
    private float HangAt(in Face on, string model)
    {
        float body = _detail.ClimbRoom(model) / ChunkMesher.BlockSize;
        return on.Tower ? 0.1f - body : on.Rungs ? 0.2f - body : 0.5f - body;
    }

    /// <summary>How tall a climber of <paramref name="model"/> is (blocks).</summary>
    private float TallOf(string model) => Math.Clamp(_detail.HeightOf(model) / ChunkMesher.BlockSize, 1f, 4f);

    /// <summary>On a face as far as the rules say it has come.</summary>
    private void Hold(Climb c, float along, float delta, string model)
    {
        var on = c.On;
        float hang = HangAt(on, model), under = Math.Min(HangShare * TallOf(model), on.High - on.Low);
        float at = Math.Clamp(along, 0f, 1f), edge = on.High - under;
        float y = on.Up ? Mathf.Lerp(on.Low, edge, Math.Clamp((at - 0.05f) / 0.95f, 0f, 1f)) : Mathf.Lerp(edge, on.Low, Math.Clamp((at - 0.08f) / 0.92f, 0f, 1f));
        float step = delta * 4.5f;
        (c.X, c.Z) = Towards(c.X, c.Z, on.X + on.FaceX * hang, on.Z + on.FaceZ * hang, step);
        c.Stage = ClimbStage.Face;
        c.Y = Mathf.MoveToward(c.Y, y, delta * 7f);
    }

    /// <summary>One frame of a climb at its own pace, on its way to where the rules have it (blocks).</summary>
    private void Go(int id, Climb c, float x, float y, float z, float delta, string model)
    {
        var on = c.On;
        float tall = TallOf(model), hang = HangAt(on, model), under = Math.Min(HangShare * tall, on.High - on.Low);
        float hx = on.X + on.FaceX * hang, hz = on.Z + on.FaceZ * hang;
        // Behind the rules by more than a moment, it hurries.
        float hurry = 1f + 0.8f * Math.Clamp(c.Behind - 0.9f, 0f, 2.2f);
        c.T += delta;
        switch (c.Stage)
        {
            case ClimbStage.Approach:
            {
                // To the foot; or, going down, to the edge.
                float ex = on.Up ? hx : on.X + on.FaceX * 0.85f, ez = on.Up ? hz : on.Z + on.FaceZ * 0.85f;
                float ground = on.Up ? on.Low : on.High;
                (c.X, c.Z) = Towards(c.X, c.Z, ex, ez, delta * 5.5f * hurry);
                c.Y = Mathf.MoveToward(c.Y, ground, delta * 8f);
                if (MathF.Abs(c.X - ex) + MathF.Abs(c.Z - ez) < 0.05f || c.T > 0.8f) Go(c, on.Up ? ClimbStage.Face : ClimbStage.Over);
                break;
            }
            case ClimbStage.Over:
            {
                // Back first over the edge until it hangs from it.
                float t = Math.Min(1f, c.T * hurry / OverSeconds);
                float back = Mathf.SmoothStep(0f, 0.7f, t), down = Mathf.SmoothStep(0.25f, 1f, t);
                (c.X, c.Y, c.Z) = (Mathf.Lerp(c.FromX, hx, back), Mathf.Lerp(c.FromY, on.High - under, down), Mathf.Lerp(c.FromZ, hz, back));
                if (t >= 1f) Go(c, ClimbStage.Face);
                break;
            }
            case ClimbStage.Face:
            {
                (c.X, c.Z) = Towards(c.X, c.Z, hx, hz, delta * 3f);
                float pace = Math.Min(c.T / 0.12f, 1f) * hurry * (on.Up ? ClimbPace : DescendPace) * (on.Rungs ? 1f : 0.85f);
                if (on.Up)
                {
                    // Not over the one ahead of it on the same rungs, closer the longer it has waited.
                    float room = tall * Math.Clamp(1.05f - 0.45f * Math.Max(0f, c.Behind - 0.8f), 0.3f, 1.05f), most = on.High - under;
                    foreach (var o in _climbs.Values)
                        if (o != c && o.Seq < c.Seq && o.Stage is ClimbStage.Face or ClimbStage.Top && o.On.Same(on)) most = Math.Min(most, o.Y - room);
                    c.Y = Math.Max(c.Y, Math.Min(most, c.Y + pace * delta));
                    if (c.Y >= on.High - under - 0.01f) Go(c, ClimbStage.Top);
                }
                else
                {
                    c.Y -= pace * delta;
                    float letGo = on.Low + Math.Min(on.Rungs ? LetGoLadder : LetGoFace, 0.5f * (on.High - on.Low));
                    if (c.Y <= letGo)
                    {
                        Go(c, ClimbStage.Fall);
                        c.Speed = pace * 0.5f;
                    }
                }
                break;
            }
            case ClimbStage.Top:
            {
                // Up over the edge, and on in: a siege tower's floor and its bridge first.
                float t = Math.Min(1f, c.T * hurry / (TopSeconds * (on.Tower ? 1.5f : 1f))), into = on.Tower ? 1.15f : 0.95f;
                float up = Mathf.SmoothStep(0f, 0.75f, t), over = Mathf.SmoothStep(0.3f, 1f, t);
                (c.X, c.Y, c.Z) = (Mathf.Lerp(c.FromX, on.X + on.FaceX * into, over), Mathf.Lerp(c.FromY, on.High, up), Mathf.Lerp(c.FromZ, on.Z + on.FaceZ * into, over));
                if (t >= 1f) Done(id, c, y);
                break;
            }
            case ClimbStage.Leap:
            {
                // A beast (or anything else with no hands): one bound up onto it.
                float t = Math.Min(1f, c.T / (0.38f + 0.035f * (on.High - on.Low)));
                float over = Mathf.SmoothStep(0.15f, 1f, t);
                (c.X, c.Z) = (Mathf.Lerp(c.FromX, x, over), Mathf.Lerp(c.FromZ, z, over));
                c.Y = Mathf.Lerp(c.FromY, on.High, MathF.Sin(0.5f * MathF.PI * Math.Min(1f, t * 1.25f))) + 0.5f * MathF.Sin(MathF.PI * t);
                if (t >= 1f)
                {
                    c.Landed = 0.6f;
                    Done(id, c, y);
                }
                break;
            }
            case ClimbStage.Fall:
            {
                // Down through the air to the ground, going the way it is going.
                (c.X, c.Z) = Towards(c.X, c.Z, x, z, delta * Math.Max(3.5f, 5f * MathF.Sqrt((c.X - x) * (c.X - x) + (c.Z - z) * (c.Z - z))));
                float ground = c.Next is { } then ? then.Up ? then.Low : then.High : y;
                c.Speed += Gravity * delta;
                c.Y -= c.Speed * delta;
                if (c.Y <= ground)
                {
                    c.Y = ground;
                    c.Landed = Math.Clamp(c.Speed / 12f, 0.35f, 1f);
                    Done(id, c, y);
                }
                break;
            }
            case ClimbStage.CatchUp:
            {
                // After where the rules have it, at a run.
                float off = MathF.Sqrt((c.X - x) * (c.X - x) + (c.Z - z) * (c.Z - z));
                float dx = x - c.WasX, dz = z - c.WasZ;
                (c.X, c.Z) = (c.X + dx, c.Z + dz);
                (c.X, c.Z) = Towards(c.X, c.Z, x, z, delta * Math.Max(1.6f, 1.7f * off));
                if (y < c.Y - 1.5f) Go(c, ClimbStage.Fall);
                else (c.Y, c.Speed) = Follow(c.Y, c.Speed, y, delta);
                break;
            }
        }
        (c.WasX, c.WasZ) = (x, z);
    }

    /// <summary>Which way a climber faces (east and south), if its climb says so.</summary>
    private static Vector2? ClimbFacing(Climb c, float x, float z, float bs)
    {
        _ = (x, z, bs);
        return c.Stage switch
        {
            ClimbStage.Over or ClimbStage.Face or ClimbStage.Top => new Vector2(c.On.FaceX, c.On.FaceZ),
            ClimbStage.Approach when c.On.Up => new Vector2(c.On.FaceX, c.On.FaceZ),
            ClimbStage.Door => new Vector2(c.On.FaceX, c.On.FaceZ),
            ClimbStage.Bound when MathF.Abs(x - c.FromX) + MathF.Abs(z - c.FromZ) > 0.2f => new Vector2(x - c.FromX, z - c.FromZ),
            _ => null,
        };
    }

    /// <summary>How far (blocks) a climber struck down falls before it lies on the ground: to the foot of what it was on.</summary>
    private float DropFrom(Climb c)
    {
        if (c.Stage is not (ClimbStage.Face or ClimbStage.Over or ClimbStage.Top or ClimbStage.Fall)) return 0f;
        _climbFalls++;
        return Math.Max(0f, c.Y - (c.Stage == ClimbStage.Top && c.T > 0.6f * TopSeconds ? c.On.High : c.On.Low));
    }

    /// <summary>What the body of a climber drawn in full does (<paramref name="mo"/>), standing at <paramref name="feet"/> metres up.</summary>
    private void ClimbMotion(Climb? climb, float feet, string model, ref DetailedUnits.Motion mo)
    {
        mo.Climb = default;
        if (climb is not { } c) return;
        float bs = ChunkMesher.BlockSize;
        var on = c.On;
        float along = (c.X - on.X) * on.FaceX + (c.Z - on.Z) * on.FaceZ;
        float face = on.Tower ? 0.12f : on.Rungs ? 0.27f : 0.49f, room = _detail.ClimbRoom(model);
        mo.Climb = new DetailedUnits.ClimbMotion
        {
            Grip = c.Grip,
            At = feet,
            Pace = c.Pace * bs,
            Ahead = Math.Clamp((face - along) * bs, 0.55f * room, 1.5f * room),
            Edge = on.High * bs,
            Rails = on.Rungs,
            Over = c.Stage switch
            {
                ClimbStage.Top => Math.Clamp(c.T / (TopSeconds * (on.Tower ? 1.5f : 1f)), 0f, 1f),
                // On its way over the edge backwards, the same the other way round.
                ClimbStage.Over => 1f - Math.Clamp(c.T / OverSeconds, 0f, 1f),
                _ => 0f,
            },
            Air = c.Stage == ClimbStage.Fall ? Math.Min(1f, c.T / 0.12f) : c.Stage == ClimbStage.Leap ? 0.6f : 0f,
            Landed = c.Landed,
            Duck = c.Stage == ClimbStage.Door && c.Low > 0f ? c.Low * (1f - Mathf.SmoothStep(c.Lintel + 0.35f, c.Lintel + 1.1f, c.Z)) : 0f,
        };
        mo.Fight *= 1f - Math.Max(c.Grip, mo.Climb.Air);
        mo.Guard *= 1f - c.Grip;
        // On its feet it goes as fast as it is drawn going, not as the rules have it.
        float run = c.Stage is ClimbStage.Approach or ClimbStage.CatchUp or ClimbStage.Door ? c.Run : 0f;
        mo.Speed = run * bs;
        mo.Stride = Math.Min(1f, run / 1.2f) * (1f - c.Grip);
    }

    /// <summary>At the other end: on to the next face if it has met one meanwhile, or after where the rules have it.</summary>
    private void Done(int id, Climb c, float y)
    {
        if (c.Next is { } next)
        {
            var landed = c.Landed;
            Begin(id, next, true, c);
            c.Landed = landed;
            return;
        }
        Go(c, ClimbStage.CatchUp);
        c.Speed = 0f;
    }

    private static (float X, float Z) Towards(float x, float z, float tx, float tz, float step)
    {
        float dx = tx - x, dz = tz - z, far = MathF.Sqrt(dx * dx + dz * dz);
        return far <= step || far < 1e-5f ? (tx, tz) : (x + dx / far * step, z + dz / far * step);
    }
}
