using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Game;

// Comings and goings (the look only). In the rules a unit is there from one tick to the next: trained, it stands before the
// door; raised, over its grave; evolved, it is another unit; put aboard or ashore, at the other end. Drawn, the one just
// trained walks out through the door, a batch one after the other; the dead claw their way up out of the ground, and
// trees that wake pull themselves out of it; those going aboard jump from the shore to the deck and back again; and one
// that evolves changes from the feet up in a band of light. Those a power called up sink back into the ground as their time
// is up. The way there is one more stage of a climb
// (UnitRenderer.Climbs.cs), so what is drawn is a little behind the rules and catches up at a run. The body's part in it is
// Detail/DetailedUnits.Arrivals.cs's, the earth and the light CombatRenderer.Arrivals.cs's.
public partial class UnitRenderer
{
    /// <summary>--arrivals=off: units are there, changed or aboard at once, as the rules have it.</summary>
    public static bool Arrivals { get; set; } = true;

    /// <summary>How long (seconds) one takes to climb out of its grave, and a tree out of the ground.</summary>
    public const float GraveSeconds = 2.3f, WakeSeconds = 2.6f;
    /// <summary>How long one after the other (seconds) a batch comes out of a door, on foot and mounted, and how fast (blocks a second) it walks out.</summary>
    private const float DoorApart = 0.34f, RiddenApart = 0.62f, DoorPace = 3.4f;
    /// <summary>How long (seconds) a jump to a deck or off it takes, at the least and for each block of it, and how long after one another they go.</summary>
    private const float BoundTime = 0.55f, BoundEach = 0.05f, BoundApart = 0.18f;
    /// <summary>How long (seconds) the light takes up one that evolves, and how long until its weapon is down again.</summary>
    public const float EvolveSeconds = 1.15f, EvolvedSeconds = 1.9f;

    public enum Arrival { Grave, Wood, Evolved, Aboard, Ashore, Shut, Back }

    /// <summary>Who came or changed this frame: how, where (metres), how tall it is, which way it faces, and in whose colour.</summary>
    public readonly List<(Arrival What, Vector3 At, float Size, float Yaw, Color Team)> Arrived = new();

    /// <summary>The same since <c>Sounds.Arrivals</c> last asked.</summary>
    public readonly List<(Arrival What, Vector3 At, float Size)> ArrivalsHeard = new();

    /// <summary>Those with the light going up them now: where they stand (metres), how high it is over their feet, how tall they are, and how far through it they are (0..1).</summary>
    public readonly List<(int Id, Vector3 At, float Up, float Size, float Share)> Evolving = new();

    /// <summary>The buildings someone is on the way out of now (by id), whose doors stand open for them (DoorRenderer.cs).</summary>
    public readonly HashSet<int> DoorsUsed = new();

    /// <summary>Those of them that craftsmen go in and out by (TownLife.Crafts.cs), set before the units are drawn.</summary>
    public readonly HashSet<int> DoorsHeld = new();

    private readonly Dictionary<int, long> _newborn = new();
    private readonly List<int> _arrivalsOver = new();
    private readonly Dictionary<int, (string From, long Tick, long Seen)> _evolving = new();
    private (int Def, int Frame, string Model)[] _formById = new (int, int, string)[1024];
    private int _lastBorn;
    private long _bornSeen = -1;
    private int _cameOut, _climbedOut, _wokeUp, _evolved, _jumpedAboard, _jumpedAshore;

    /// <summary>For scripted tests: those drawn walking out of a door, climbing out of the ground (the dead, and trees that woke), changing as they evolved, and jumping aboard and ashore, so far.</summary>
    public string DescribeArrivals() =>
        $"walked_out={_cameOut} out_of_graves={_climbedOut} trees_woken={_wokeUp} evolved_drawn={_evolved} jumped_aboard={_jumpedAboard} jumped_ashore={_jumpedAshore} went_back={_wentBack}";

    /// <summary>For scripted input: how many units have been drawn on their way so far (<paramref name="what"/>: door, grave, evolved, aboard, ashore, back).</summary>
    public int ComingSeen(string what) => what switch { "grave" => _climbedOut + _wokeUp, "evolved" => _evolved, "aboard" => _jumpedAboard, "ashore" => _jumpedAshore, "back" => _wentBack, _ => _cameOut };

    private void ArriveNow(Arrival what, Vector3 at, float size, float yaw, Color team)
    {
        Arrived.Add((what, at, size, yaw, team));
        ArrivalsHeard.Add((what, at, size));
    }

    /// <summary>Notes the units that were not there when it last looked: ids only ever go up.</summary>
    private void FindArrivals()
    {
        Arrived.Clear();
        Evolving.Clear();
        DoorsUsed.Clear();
        foreach (var c in _climbs.Values) if (c.Stage == ClimbStage.Door) DoorsUsed.Add(c.Door);
        DoorsUsed.UnionWith(DoorsHeld);
        var u = _sim.Units;
        long tick = _sim.Tick;
        // Not on the first look, nor after a long way at once (a match loaded, a replay skipped on).
        bool follows = _bornSeen >= 0 && tick >= _bornSeen && tick - _bornSeen <= MostTicks;
        int last = _lastBorn;
        for (int i = 0; i < u.Count; i++)
        {
            int id = u.Id[i];
            if (id <= _lastBorn) continue;
            last = Math.Max(last, id);
            if (follows && Arrivals) _newborn[id] = tick;
        }
        (_lastBorn, _bornSeen) = (last, tick);
        if (_newborn.Count > 0)
        {
            // One not seen by now (in the fog, out of sight) has come and gone.
            _arrivalsOver.Clear();
            foreach (var (id, born) in _newborn) if (tick - born > MostTicks) _arrivalsOver.Add(id);
            foreach (int id in _arrivalsOver) _newborn.Remove(id);
        }
        if (_called.Count > 0)
        {
            _arrivalsOver.Clear();
            foreach (var (id, came) in _called) if (tick < came || tick - came > 3 * Simulation.TicksPerSecond) _arrivalsOver.Add(id);
            foreach (int id in _arrivalsOver) _called.Remove(id);
        }
        if (_evolving.Count > 0)
        {
            _arrivalsOver.Clear();
            foreach (var (id, e) in _evolving) if (tick < e.Tick || tick - e.Tick > 3 * Simulation.TicksPerSecond) _arrivalsOver.Add(id);
            foreach (int id in _arrivalsOver) _evolving.Remove(id);
        }
    }

    /// <summary>Whether <paramref name="stage"/> is one of these rather than a climb.</summary>
    private static bool Arrives(ClimbStage stage) => stage is ClimbStage.Door or ClimbStage.Grave or ClimbStage.Bound or ClimbStage.Aside;

    /// <summary>The way unit i, new this moment, comes to where the rules have it (blocks), if it is one that is seen coming.</summary>
    private Climb? ComesIn(int i, int id, UnitDef def, string model, float x, float y, float z)
    {
        var u = _sim.Units;
        if (def.Flies || def.IsBoat || def.Colossus != null || u.Aboard[i] != 0 || u.Illusion[i] != 0 || u.Penned[i] != 0 || !_detail.Draws(model)) return null;
        bool tree = def.Rooted != 0;
        // The door it stands before.
        int cx = u.X[i].FloorToInt(), cz = u.Z[i].FloorToInt();
        if (_sim.Buildings.AtColumn(cx, cz - 1) is { Active: true } b && b.Owner == u.Owner[i] && b.MaxZ == cz - 1 && b.Def.Trains.Length > 0 && !b.Def.Walkable
            && Math.Abs(u.Y[i] - b.Y) <= 1)
        {
            // From inside, out through the door its model has, or through the middle of its front.
            var door = BuildingModels.DoorOf(_sim, b);
            float middle = b.X + (door?.X ?? 0.5f * b.Def.SizeX), front = door != null ? b.Z + door.Value.Z : b.MaxZ + 1f;
            int before = 0;
            foreach (var o in _climbs.Values) if (o.Stage == ClimbStage.Door && o.Door == b.Id) before++;
            bool ridden = def.Role == UnitRole.Cavalry;
            float tall = TallOf(model);
            var c = new Climb
            {
                Stage = ClimbStage.Door, X = middle, Y = y, Z = front - 0.3f - (ridden ? 0.68f : 0.25f) * tall, Seq = ++_climbSeq, Door = b.Id,
                Wait = before * (ridden ? RiddenApart : DoorApart) + (door is { Leaves: true } ? 0.6f * DoorRenderer.Opens : 0f),
                // Whoever is taller than the door ducks under its lintel.
                Lintel = front, Low = door != null ? Math.Clamp((tall - door.Value.High + 0.1f) / 0.8f, 0f, 1f) : 0f,
                On = new Face(middle, b.MaxZ + 1.5f, 0f, 1f, y, y, false, false, false),
            };
            _climbs[id] = c;
            _cameOut++;
            return c;
        }
        if (_sim.Powers.Summoned(i) && _detail.Sheds(model)) _called[id] = _sim.Tick - 1; // UnitRenderer.Hive.cs
        if (!def.Undead && !tree || def.Incorporeal > 0) return null;
        float jitter = 0.35f * ((uint)id * 2654435761u >> 24) / 255f;
        var up = new Climb
        {
            Stage = ClimbStage.Grave, X = x, Y = y - DetailedUnits.GraveDepth(0f, tree) * TallOf(model), Z = z, Seq = ++_climbSeq, Wait = jitter,
            On = new Face(x, z, 0f, 1f, y, y, true, false, false), Wood = tree,
        };
        _climbs[id] = up;
        if (tree) _wokeUp++;
        else _climbedOut++;
        float bs = ChunkMesher.BlockSize;
        var at = new Vector3(x, y, z) * bs;
        ArriveNow(tree ? Arrival.Wood : Arrival.Grave, at, _detail.Tall(model), id < _yawById.Length ? _yawById[id] : 0f, default);
        return up;
    }

    /// <summary>Unit i has gone aboard, or been put ashore, since it was last drawn: a jump from where that was.</summary>
    private Climb Jumps(int i, int id, int boat, bool aboard, Climb? from)
    {
        ref var drawn = ref _drawnById[id];
        int before = 0;
        foreach (var o in _climbs.Values) if (o.Stage == ClimbStage.Bound && o.T < o.Wait + 0.05f) before++;
        var c = from ?? new Climb { X = drawn.X, Y = drawn.Y, Z = drawn.Z };
        (c.Next, c.Behind, c.Timed, c.Seq, c.Aboard, c.Wait, c.Door) = (null, 0f, false, ++_climbSeq, aboard, before % 8 * BoundApart, boat);
        Go(c, ClimbStage.Bound);
        _climbs[id] = c;
        c.Off = aboard ? Vector3.Zero : ClearOf(boat, i, id);
        (c.HeldX, c.HeldZ) = (_sim.Units.X[i].ToFloat(), _sim.Units.Z[i].ToFloat());
        if (aboard) _jumpedAboard++;
        else _jumpedAshore++;
        return c;
    }

    /// <summary>
    /// How far (blocks) from where the rules put unit i ashore it lands. A boat is drawn a good deal bigger than it is in the
    /// rules (<see cref="UnitModels.BoatScale"/>), so that is often inside its hull: on the nearest dry ground clear of it, then.
    /// </summary>
    private Vector3 ClearOf(int boat, int i, int id)
    {
        if (DetailedUnits.BerthOf(boat) is not { } berth) return Vector3.Zero;
        float bs = ChunkMesher.BlockSize;
        var u = _sim.Units;
        var (px, pz) = (u.X[i].ToFloat(), u.Z[i].ToFloat());
        var middle = berth.Lie.Origin / bs;
        var (on, aside) = (berth.Lie.Basis.Z.Normalized(), berth.Lie.Basis.X.Normalized());
        float half = 0.5f * berth.Parts.Length / bs + 0.5f, beam = 0.5f * berth.Parts.Beam / bs + 0.7f;
        bool InHull(float x, float z)
        {
            float dx = x - middle.X, dz = z - middle.Z, along = MathF.Abs(dx * on.X + dz * on.Z), across = MathF.Abs(dx * aside.X + dz * aside.Z);
            // Its bow and stern are narrower than its middle.
            return along < half && across < beam * MathF.Sqrt(Math.Max(0f, 1f - MathF.Pow(along / half, 3f)));
        }
        if (!InHull(px, pz)) return Vector3.Zero;
        var world = _sim.World;
        (float Far, Vector3 Off) best = (float.MaxValue, Vector3.Zero);
        const int Reach = 7;
        for (int ox = -Reach; ox <= Reach; ox++)
            for (int oz = -Reach; oz <= Reach; oz++)
            {
                float far = ox * ox + oz * oz, x = px + ox, z = pz + oz;
                if (far >= best.Far || InHull(x, z)) continue;
                int cx = Mathf.FloorToInt(x), cz = Mathf.FloorToInt(z);
                int level = Walk.NearestStandLevel(world, cx, cz, u.Y[i], 2);
                if (level < 0 || world.Get(cx, level, cz) == BlockType.Water) continue;
                bool taken = false;
                foreach (var (other, o) in _climbs)
                    taken |= other != id && o.Off != Vector3.Zero && MathF.Abs(o.HeldX + o.Off.X - x) + MathF.Abs(o.HeldZ + o.Off.Z - z) < 0.8f;
                if (!taken) best = (far, new Vector3(ox, level - u.Y[i], oz));
            }
        return best.Off;
    }

    /// <summary>One frame of an arrival (blocks), on its way to where the rules have it.</summary>
    private void Come(int id, Climb c, float x, float y, float z, float delta, string model, UnitDef def)
    {
        float bs = ChunkMesher.BlockSize;
        float hurry = 1f + 0.8f * Math.Clamp(c.Behind - 1.6f, 0f, 1.5f);
        c.T += delta;
        switch (c.Stage)
        {
            case ClimbStage.Door:
                if (c.T < c.Wait) break;
                // Out through it, and on to the first column before it.
                (c.X, c.Z) = Towards(c.X, c.Z, c.On.X, c.On.Z, delta * DoorPace * hurry);
                if (c.Z >= c.On.Z - 0.01f) Done(id, c, y);
                break;
            case ClimbStage.Grave:
            {
                float off = MathF.Abs(c.X - x) + MathF.Abs(c.Z - z);
                // It has not got all day once the rules have it walking.
                c.T += delta * Math.Clamp(off - 0.8f, 0f, 1.2f);
                float p = Math.Clamp((c.T - c.Wait) / (c.Wood ? WakeSeconds : GraveSeconds), 0f, 1f);
                c.Y = c.On.High - DetailedUnits.GraveDepth(p, c.Wood) * TallOf(model);
                if (p >= 1f) Done(id, c, y);
                break;
            }
            case ClimbStage.Aside:
                // Put ashore where the boat's side is drawn, it stands clear of it until it is sent somewhere or the boat is gone.
                (c.X, c.Z) = (x + c.Off.X, z + c.Off.Z);
                if (MathF.Abs(x - c.HeldX) + MathF.Abs(z - c.HeldZ) < 0.3f && DetailedUnits.BerthOf(c.Door) != null) break;
                c.Behind = 0f;
                Done(id, c, y);
                break;
            case ClimbStage.Bound:
            {
                (x, y, z) = (x + c.Off.X, y + c.Off.Y, z + c.Off.Z);
                float far = MathF.Sqrt((x - c.FromX) * (x - c.FromX) + (z - c.FromZ) * (z - c.FromZ));
                float t = Math.Clamp((c.T - c.Wait) / (BoundTime + BoundEach * Math.Min(far, 8f)), 0f, 1f);
                // Over the rail, not through the hull: up first and then across to the deck, and off it across first and then down.
                float over = c.Aboard ? Mathf.SmoothStep(0.22f, 1f, t) : Mathf.SmoothStep(-0.1f, 0.85f, t);
                float rise = c.Aboard ? Mathf.SmoothStep(-0.1f, 0.7f, t) : Mathf.SmoothStep(0.35f, 1.1f, t);
                // A machine is swung across, not jumped.
                float high = def.Machine ? 0.6f : 0.75f + 0.12f * Math.Min(far, 8f);
                (c.X, c.Z) = (Mathf.Lerp(c.FromX, x, over), Mathf.Lerp(c.FromZ, z, over));
                c.Y = Mathf.Lerp(c.FromY, y, rise) + high * 4f * t * (1f - t);
                if (t >= 1f) (c.X, c.Y, c.Z) = (x, y, z);
                if (t < 1f) break;
                c.Landed = def.Machine ? 0f : 0.75f;
                ArriveNow(c.Aboard ? Arrival.Aboard : Arrival.Ashore, new Vector3(c.X, c.Y, c.Z) * bs, _detail.Tall(model), 0f, default);
                (x, y, z) = (x - c.Off.X, y - c.Off.Y, z - c.Off.Z);
                if (c.Off != Vector3.Zero && c.Next == null) Go(c, ClimbStage.Aside);
                else Done(id, c, y);
                break;
            }
        }
        (c.WasX, c.WasZ) = (x, z);
    }

    /// <summary>What one drawn in full does as it comes up out of the ground (<paramref name="mo"/>).</summary>
    private void ArrivalMotion(Climb? climb, ref DetailedUnits.Motion mo)
    {
        (mo.Unearth, mo.Wakes) = (0f, false);
        if (climb is not { } c) return;
        if (c.Stage == ClimbStage.Grave)
        {
            mo.Unearth = Math.Clamp((c.T - c.Wait) / (c.Wood ? WakeSeconds : GraveSeconds), 0.001f, 1f);
            mo.Wakes = c.Wood;
            (mo.Fight, mo.Guard, mo.Stride, mo.Speed) = (0f, 0f, 0f, 0f);
        }
        else if (c.Stage == ClimbStage.Bound)
        {
            float t = c.T - c.Wait;
            // Bent to jump, and off.
            mo.Climb.Air = Math.Clamp(t / 0.1f, 0f, 1f);
            if (t < 0f) mo.Climb.Landed = Math.Max(mo.Climb.Landed, 0.35f * Math.Clamp(1f + t / 0.16f, 0f, 1f));
            (mo.Fight, mo.Stride, mo.Speed) = (0f, 0f, 0f);
        }
    }

    /// <summary>
    /// Unit i has become another unit where it stands (the core's EvolutionSystem): what it was is drawn over the light that
    /// goes up it, and what it is under it (<paramref name="mo"/>).
    /// </summary>
    private void EvolveMotion(int i, int id, float alpha, string model, Vector3 at, float yaw, Color team, float distSq, float pace, ref DetailedUnits.Motion mo)
    {
        mo.Evolve = 0f;
        if (id >= _formById.Length) Array.Resize(ref _formById, Math.Max(id + 1, _formById.Length * 2));
        ref var form = ref _formById[id];
        int def = _sim.Units.Def[i] + 1;
        if (Arrivals && form.Def != 0 && form.Def != def && form.Frame >= _frame - 2 && form.Model != null && form.Model != model)
        {
            _evolving[id] = (form.Model, _sim.Tick, _sim.Tick);
            _evolved++;
            ArriveNow(Arrival.Evolved, at, _detail.Tall(model), yaw, team);
        }
        form = (def, _frame, model);
        if (_evolving.Count == 0 || !_evolving.TryGetValue(id, out var e)) return;
        float t = (float)(_sim.Tick - e.Tick + (double)alpha) / Simulation.TicksPerSecond;
        if (t < 0f || t > EvolvedSeconds) return;
        // Standing, it draws itself up as the light goes over it and lifts what it has been given; busy, it goes on.
        mo.Evolve = pace > 0.4f || mo.Fight > 0.3f || mo.Death != null || mo.Down != null ? 0f : t;
        float share = t / EvolveSeconds;
        if (share >= 1f) return;
        float tall = 1.12f * Math.Max(_detail.Tall(model), _detail.Tall(e.From)), up = tall * Mathf.SmoothStep(0.02f, 1f, share);
        Evolving.Add((id, at, up, tall, share));
        var was = mo;
        was.Wash = DetailShader.Over(at.Y + up);
        mo.Wash = DetailShader.Under(at.Y + up);
        _detail.Add(e.From, at, distSq, yaw, team, in was, _time, int.MinValue / 4 + id);
    }

    /// <summary>For the lab (--lab=arrive): by turns up out of a grave, and turned from the next of the row into what it is.</summary>
    private void LabArrive(float t, in Poser p, int k, ref DetailedUnits.Motion mo)
    {
        const float All = 9f;
        float u = Mathf.PosMod(t, All);
        bool tree = p.Model.Contains("treant");
        float takes = tree ? WakeSeconds : GraveSeconds, tall = _detail.HeightOf(p.Model);
        mo.Stride = 0f;
        if (u < 1f + takes)
        {
            float q = Math.Clamp((u - 1f) / takes, 0.001f, 1f);
            mo.Unearth = q;
            mo.Wakes = tree;
            _labShove = Vector3.Down * (DetailedUnits.GraveDepth(q, tree) * tall);
            if (u >= 1f && !_labUp.Contains(k)) { _labUp.Add(k); ArriveNow(tree ? Arrival.Wood : Arrival.Grave, p.At, _detail.Tall(p.Model), p.Yaw, p.Team); }
            return;
        }
        _labUp.Remove(k);
        float since = u - 5f;
        if (since is < 0f or > EvolvedSeconds) return;
        mo.Evolve = since;
        float share = since / EvolveSeconds;
        if (share >= 1f) return;
        string before = Posers[(k + 1) % Posers.Count].Model;
        float high = 1.12f * Math.Max(_detail.Tall(before), _detail.Tall(p.Model)), up = high * Mathf.SmoothStep(0.02f, 1f, share);
        Evolving.Add((-1 - k, p.At, up, high, share));
        var was = mo;
        was.Wash = DetailShader.Over(p.At.Y + up);
        mo.Wash = DetailShader.Under(p.At.Y + up);
        _detail.Add(before, p.At, 1f, p.Yaw, p.Team, in was, _time, int.MinValue / 4 - 1 - k);
    }

    private readonly HashSet<int> _labUp = new();

    // --- Going back ---

    /// <summary>How long (seconds) one a power called up takes to go back under the ground.</summary>
    public const float BackSeconds = 1.5f;

    private sealed class Goer
    {
        public required string Model;
        public Vector3 At;
        public float Yaw;
        public Color Team;
        public long Began;
        public int Serial;
        public bool Hive;
    }

    /// <summary>Those a power called up whose time is nearly over (by id): what they were as they were last drawn, how many ticks they had left, and when that was.</summary>
    private readonly Dictionary<int, (Goer As, int Left, long Tick)> _timesUp = new();
    private readonly List<Goer> _goers = new();
    private int _wentBack;

    /// <summary>Unit i, drawn like this now, is noted if it goes back in a moment (the core's PowerSystem: the dead that walk, and the hive's brood; a treant takes root as a tree).</summary>
    private void NoteTimesUp(int i, int id, string model, Vector3 at, float yaw, Color team, UnitDef def)
    {
        if (!Arrivals || !_sim.Powers.Summoned(i) || def.FallsAsTree || _sim.Powers.SummonedLeft(i) is not (> 0 and <= MostTicks and var left)) return;
        _timesUp[id] = (new Goer { Model = model, At = at, Yaw = yaw, Team = team, Hive = _detail.Sheds(model) }, left, _sim.Tick);
    }

    /// <summary>Those whose time is over, sinking back into the ground they came out of.</summary>
    private void DrawGoers(float alpha, bool detailed, Vector3 eye)
    {
        if (_timesUp.Count > 0)
        {
            _arrivalsOver.Clear();
            foreach (var (id, (goer, left, seen)) in _timesUp)
            {
                long since = _sim.Tick - seen;
                if (_sim.Units.IndexOf(id) >= 0 && since is >= 0 and <= MostTicks) continue;
                _arrivalsOver.Add(id);
                // (One struck down before its time was up is among the dead.)
                if (since < 0 || since > 2 * MostTicks || left > since) continue;
                (goer.Began, goer.Serial) = (seen + left, ++_wentBack);
                _goers.Add(goer);
                ArriveNow(Arrival.Back, goer.At, _detail.Tall(goer.Model), goer.Yaw, goer.Team);
            }
            foreach (int id in _arrivalsOver) _timesUp.Remove(id);
        }
        for (int k = _goers.Count - 1; k >= 0; k--)
        {
            var g = _goers[k];
            float t = (float)(_sim.Tick - 1 - g.Began + (double)alpha) / Simulation.TicksPerSecond / BackSeconds;
            if (t >= 1f || t < -0.5f) { _goers.RemoveAt(k); continue; }
            const float bs = ChunkMesher.BlockSize;
            if (!detailed || !InView(g.At) || !_fog.Sees(Mathf.FloorToInt(g.At.X / bs), Mathf.FloorToInt(g.At.Z / bs))) continue;
            t = Math.Max(0f, t);
            var mo = new DetailedUnits.Motion { Finisher = -1, Since = 100f };
            float deep;
            if (g.Hive)
            {
                // Digging itself in, legs going.
                deep = 1.25f * t * t;
                (mo.Stride, mo.Speed) = (1f, 2.4f);
            }
            else
            {
                // Dragged under: the way it came, the other way round.
                mo.Unearth = Math.Max(0.001f, 0.88f * (1f - Mathf.SmoothStep(0f, 1f, t)));
                deep = DetailedUnits.GraveDepth(mo.Unearth, false);
            }
            var at = g.At + Vector3.Down * (deep * _detail.Tall(g.Model));
            _detail.Add(g.Model, at, at.DistanceSquaredTo(eye), g.Yaw, g.Team, in mo, _time, int.MinValue / 8 + g.Serial);
        }
    }
}
