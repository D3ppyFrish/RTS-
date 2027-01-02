using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// The crew at a siege engine (see <see cref="MachineState"/>): two at a catapult, four at a ram, four at a siege tower,
/// workers of its owner's own people, their tools put away. They are drawn with the machine and are nothing apart from
/// it: the rules have only the machine, whose hit points are theirs too.
///
/// Rolling, they lean into it from behind, or walk along inside the ram. At a catapult one hauls the windlass round pull
/// by pull, taking hold of the next handspike each time, while the other fetches a stone out of the rack, carries it
/// round and lifts it over into the cup; the first throws up an arm and brings it down as the order to let fly, and both
/// duck as the arm slams home. In the ram's shed all four swing the log by its pegs with their whole bodies. At a siege
/// tower two wind the storeys up while the others hold it to the wall. When their machine is destroyed they go down
/// with it. Each has a place to be, somewhere for each hand and a way to stand (<see cref="CrewPlace"/>), worked out from
/// the machine's own moving parts, and walks from one place to the next.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>Whether siege engines are drawn with their crews (--crews=off).</summary>
    public static bool Crews = true;

    /// <summary>How high (metres) the ground lies near a point in the world, for a machine's wheels and the feet of its crew; null to take it as level.</summary>
    public Func<Vector3, float>? Ground;

    /// <summary>One of a crew, as last drawn: where it stands and which way it faces in its machine's frame, and what its hands are at.</summary>
    private struct CrewState
    {
        public Vector3 At, Was, Hand0, Hand1;
        public float Yaw, Speed, Hold0, Hold1, Stoop, Crouch, Shift, Up;
        public bool Met;
    }

    /// <summary>
    /// Where one of a crew should be (metres, in its machine's frame) and facing, where its hands go (on its -x and its
    /// +x side; how far, 0..1), how far it stoops (radians), how deep it bends its knees (0..1) and how far its hips are
    /// thrown forward over its feet (metres).
    /// </summary>
    private struct CrewPlace
    {
        public Vector3 At, Hand0, Hand1;
        public float Yaw, Hold0, Hold1, Stoop, Crouch, Shift;

        public void Take(Vector3 left, Vector3 right, float hold = 1f) => (Hand0, Hand1, Hold0, Hold1) = (left, right, hold, hold);
    }

    /// <summary>What marks the model of a crew in <see cref="_rigs"/>: a unit's own, with nothing in its hands.</summary>
    private const string BareHands = "+bare";
    /// <summary>And what marks the thing that unit holds, without the unit (see <see cref="AddLaid"/>).</summary>
    private const string JustHeld = "+held";
    private readonly Dictionary<string, string> _crewModels = new();

    /// <summary>The model a crew of <paramref name="worker"/>s is drawn with; null if it has no bones to work with.</summary>
    private string? CrewModel(string worker)
    {
        if (!_crewModels.TryGetValue(worker, out var model))
            _crewModels[worker] = model = Sculpted.Rigs.TryGetValue(worker, out var def) && def.Bones != null ? worker + BareHands : "";
        return model.Length > 0 ? model : null;
    }

    /// <summary>
    /// Makes ready a side's workers with nothing in their hands, as they crew its machines and carry a stone, and what
    /// they carry and work with (DetailedUnits.Burdens.cs, DetailedUnits.Trades.cs), so that the first one seen does not hold up the match.
    /// </summary>
    public void WarmCrew(string worker)
    {
        if (!Sculpted.Machines) return;
        if (CrewModel(worker) is { } model) RigOf(model);
        RigOf(BurdenModel);
        if (Trades) RigOf(ToolModel);
    }

    /// <summary>
    /// <paramref name="parts"/> of a unit with bones <paramref name="bones"/>, with the thing in its hand taken away: what
    /// lies further from the wrist than a fist does is drawn in to it.
    /// </summary>
    private static void Empty(ArrayMesh[] parts, Skeleton bones)
    {
        for (int side = 0; side < 2; side++)
        {
            int p = bones.Part[(int)RigBone.UpperArmL + 3 * side + 2];
            if (p < 0 || bones.Item[side] != Held.Rod || parts[p].GetSurfaceCount() == 0) continue;
            float reach = 0.085f * bones.Height * Sculpt.UnitSize;
            var middle = (bones.Wrist[side] - bones.Elbow[side]).Normalized() * (0.6f * reach);
            var arrays = parts[p].SurfaceGetArrays(0);
            var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            for (int k = 0; k < verts.Length; k++)
            {
                var off = verts[k] - middle;
                float far = off.Length();
                if (far > reach) verts[k] = middle + off * (reach / far);
            }
            arrays[(int)Mesh.ArrayType.Vertex] = verts;
            const Mesh.ArrayFormat format = (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift);
            var bare = new ArrayMesh();
            bare.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, null, null, format);
            parts[p] = bare;
        }
    }

    /// <summary>
    /// Of <paramref name="parts"/> of a unit with bones <paramref name="bones"/>, only the thing in its weapon hand, the fist round it
    /// drawn in to its grip; returns how far that thing goes on beyond the fist at its other end (metres).
    /// </summary>
    private static float OnlyHeld(ArrayMesh[] parts, Skeleton bones, int side)
    {
        float butt = 0f;
        int held = bones.Item[side] == Held.Rod ? bones.Part[(int)RigBone.UpperArmL + 3 * side + 2] : -1;
        for (int p = 0; p < parts.Length; p++)
        {
            if (p != held || parts[p].GetSurfaceCount() == 0) { parts[p] = new ArrayMesh(); continue; }
            float tall = bones.Height * Sculpt.UnitSize, grip = 0.014f * tall;
            var middle = (bones.Wrist[side] - bones.Elbow[side]).Normalized() * (0.051f * tall);
            var axis = bones.ItemAxis[side].Normalized();
            var arrays = parts[p].SurfaceGetArrays(0);
            var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            for (int k = 0; k < verts.Length; k++)
            {
                var off = verts[k] - middle;
                butt = Math.Max(butt, -off.Dot(axis));
                // (A fist is no wider than this; the guard of a big sword is, and keeps its ends.)
                var across = off - axis * off.Dot(axis);
                float wide = across.Length();
                if (wide > grip && wide < 0.105f * tall && off.Dot(axis) is var far && far > -0.08f * tall && far < 0.115f * tall) verts[k] -= across * (1f - grip / wide);
            }
            arrays[(int)Mesh.ArrayType.Vertex] = verts;
            const Mesh.ArrayFormat format = (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift);
            parts[p] = new ArrayMesh();
            parts[p].AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, null, null, format);
        }
        return butt;
    }

    /// <summary>How many work machine <paramref name="c"/>.</summary>
    private static int CrewOf(Machine c) => c.Arm >= 0 ? 2 : c.Log >= 0 || c.Storeys > 0 ? 4 : 0;

    /// <summary>
    /// Where the crew of a machine of <paramref name="model"/> stand when it is too far off for its parts to be told, in
    /// blocks across and ahead of its middle; none if it has no crew.
    /// </summary>
    public IReadOnlyList<Vector2> CrewStands(string model)
    {
        if (_crewStands.TryGetValue(model, out var stands)) return stands;
        var found = new List<Vector2>();
        if (Crews && RigOf(model)?.Machine is { } c)
        {
            var m = new Motion { Since = 100f, Finisher = -1, Stride = 1f, Speed = 1f };
            Span<M3> turn = stackalloc M3[c.Kind.Length];
            Span<Vector3> at = stackalloc Vector3[c.Kind.Length];
            Span<bool> gone = stackalloc bool[c.Kind.Length];
            var s = new MachineState();
            PoseMachine(c, s, in m, 0f, 0, turn, at, gone, out _);
            for (int k = 0; k < CrewOf(c); k++)
            {
                var place = PlaceOf(c, s, turn, at, in m, 0f, k, out _);
                found.Add(new Vector2(place.At.X, place.At.Z) / ChunkMesher.BlockSize);
            }
        }
        return _crewStands[model] = found;
    }
    private readonly Dictionary<string, List<Vector2>> _crewStands = new();

    /// <summary>
    /// Steps and draws the crew of a machine posed as <paramref name="turn"/> and <paramref name="at"/> have it. Gives back
    /// where the stone one of them carries is, in the machine's frame, if one does.
    /// </summary>
    private Vector3? AddCrew(Machine c, MachineState s, Span<M3> turn, Span<Vector3> at, Vector3 pos, M3 root, float yaw, Color team,
        in Motion m, float distanceSquared, float time, int id, bool fresh, bool again, float dt)
    {
        if (!Crews || m.Crew == null || CrewModel(m.Crew) is not { } model) return null;
        int count = CrewOf(c);
        if (s.Crew.Length != count) (s.Crew, fresh) = (new CrewState[count], true);
        Vector3? stone = null;
        float dead = m.Death is { } d ? Math.Max(0f, d.Seconds) : -1f;
        for (int k = 0; k < count; k++)
        {
            ref var one = ref s.Crew[k];
            var place = PlaceOf(c, s, turn, at, in m, time + k * 1.7f + id, k, out bool carries);
            if (dead >= 0f)
            {
                if (fresh) Settle(ref one, in place);
                place.At = one.At;
                place.Yaw = one.Yaw;
                (place.Hold0, place.Hold1) = (0f, 0f);
            }
            if (fresh) Settle(ref one, in place);
            else if (!again) StepCrew(ref one, in place, dt);
            _crewNow++;

            var feet = pos + root.Of(one.At);
            float falls = -1f;
            if (dead >= 0f)
            {
                // Struck down with their machine, one after another, thrown clear of it as it breaks up.
                falls = dead - 0.1f * k - 0.25f * Chance(id, 30 + k);
                var out2 = new Vector3(one.At.X, 0f, one.At.Z - c.BackAxle * 0.5f);
                if (out2.LengthSquared() > 1e-4f) feet += root.Of(out2.Normalized()) * (0.35f * (1f - MathF.Exp(-3.5f * Math.Max(0f, falls))));
                feet.Y = pos.Y;
            }
            if (Ground != null) feet.Y += Math.Clamp(Ground(new Vector3(feet.X, pos.Y, feet.Z)) - Ground(pos), -1.2f, 1.2f);
            if (fresh || !one.Met) one.Was = feet;
            if (!again && dt > 0f)
            {
                var went = feet - one.Was;
                went.Y = 0f;
                float pace = Math.Min(3f, went.Length() / dt);
                one.Speed = fresh || !one.Met ? m.Speed : Mathf.Lerp(one.Speed, pace, 1f - MathF.Exp(-12f * dt));
            }
            (one.Was, one.Met) = (feet, true);

            var mo = new Motion
            {
                Since = 100f, Finisher = -1, Speed = dead >= 0f ? 0f : one.Speed, Stride = dead >= 0f ? 0f : Mathf.SmoothStep(0.04f, 0.3f, one.Speed),
                Hold0 = one.Hold0, Hold1 = one.Hold1, Held0 = pos + root.Of(one.Hand0), Held1 = pos + root.Of(one.Hand1),
                Stoop = one.Stoop, Crouch = one.Crouch, Shift = one.Shift, Wash = m.Wash,
            };
            if (m.Flinch > 0f) (mo.Flinch, mo.FlinchX, mo.FlinchZ) = (0.5f * m.Flinch, m.FlinchX, m.FlinchZ);
            if (falls >= 0f) mo.Death = new Death(falls, Chance(id, 40 + k) < 0.4f, Chance(id, 50 + k) < 0.3f, false);
            else if (dead >= 0f) (mo.Flinch, mo.FlinchZ) = (0.8f, -1f);
            Add(model, feet, distanceSquared, yaw + one.Yaw, team, in mo, time, With(id, k));
            if (carries && dead < 0f && one.Hold0 > 0.6f) stone = (one.Hand0 + one.Hand1) / 2f;
        }
        return stone;
    }

    private static void Settle(ref CrewState one, in CrewPlace to)
    {
        (one.At, one.Yaw, one.Hand0, one.Hand1, one.Hold0, one.Hold1) = (to.At, to.Yaw, to.Hand0, to.Hand1, to.Hold0, to.Hold1);
        (one.Stoop, one.Crouch, one.Shift, one.Met) = (to.Stoop, to.Crouch, to.Shift, false);
    }

    /// <summary>How fast (metres a second) they go about from one place to the next.</summary>
    private const float CrewPace = 1.7f;

    /// <summary>Walks <paramref name="one"/> on towards the place it should be, turning to go and turning back once it is there, its hands following.</summary>
    private static void StepCrew(ref CrewState one, in CrewPlace to, float dt)
    {
        var way = to.At - one.At;
        float far = way.Length();
        if (far > 1e-4f) one.At += way * (Math.Min(far, dt * Math.Min(CrewPace, 0.2f + 6f * far)) / far);
        float face = far > 0.3f ? MathF.Atan2(way.X, way.Z) : to.Yaw;
        one.Yaw += Mathf.Wrap(face - one.Yaw, -MathF.PI, MathF.PI) * (1f - MathF.Exp(-11f * dt));
        float there = Mathf.SmoothStep(0.34f, 0.12f, far), quick = 1f - MathF.Exp(-28f * dt), soft = 1f - MathF.Exp(-12f * dt);
        // A hand not at anything yet goes to its hold from wherever it is, so nothing is dragged across.
        one.Hand0 = one.Hold0 < 0.03f ? to.Hand0 : one.Hand0.Lerp(to.Hand0, quick);
        one.Hand1 = one.Hold1 < 0.03f ? to.Hand1 : one.Hand1.Lerp(to.Hand1, quick);
        one.Hold0 = Mathf.MoveToward(one.Hold0, to.Hold0 * there, 7f * dt);
        one.Hold1 = Mathf.MoveToward(one.Hold1, to.Hold1 * there, 7f * dt);
        one.Stoop = Mathf.Lerp(one.Stoop, to.Stoop * there, soft);
        one.Crouch = Mathf.Lerp(one.Crouch, to.Crouch * there, soft);
        one.Shift = Mathf.Lerp(one.Shift, to.Shift * there, soft);
    }

    /// <summary>A place in a machine's frame, from the sculpt units its model is made in.</summary>
    private static Vector3 U(float x, float y, float z) => new Vector3(x, y, z) * Sculpt.UnitSize;

    /// <summary>
    /// Where crewman <paramref name="k"/> of machine <paramref name="c"/> should be and what its hands should be at, by what
    /// the machine is doing; <paramref name="carries"/> if that is carrying a stone.
    /// </summary>
    private static CrewPlace PlaceOf(Machine c, MachineState s, Span<M3> turn, Span<Vector3> at, in Motion m, float time, int k, out bool carries)
    {
        carries = false;
        float roll = Math.Clamp(m.Stride, 0f, 1f), side = (k & 1) == 0 ? -1f : 1f;
        if (c.Arm >= 0) return k == 0 ? Winder(c, s, turn, at, in m, roll) : Loader(c, turn, at, in m, roll, out carries);
        if (c.Log >= 0) return Swinger(c, s, turn, at, in m, roll, side, k >= 2);
        return Towerman(c, s, turn, at, in m, roll, side, k >= 2);
    }

    /// <summary>Where a point as modelled on part <paramref name="p"/> is now, in the machine's frame.</summary>
    private static Vector3 On(Machine c, Span<M3> turn, Span<Vector3> at, int p, Vector3 point) => at[p] + turn[p].Of(point - c.Joint[p]);

    /// <summary>Both hands on a handspike <paramref name="angle"/> radians over from upright towards the crew, turning about <paramref name="axle"/>.</summary>
    private static void TakeSpike(ref CrewPlace place, Vector3 axle, float angle, float length)
    {
        var along = new Vector3(0f, MathF.Cos(angle), -MathF.Sin(angle));
        place.Take(axle + along * (length * 0.95f) + U(-2f, 0f, -1f), axle + along * (length * 0.6f) + U(2f, 0f, -1f));
    }

    /// <summary>The handspike's angle in a pull <paramref name="x"/> (0..1) of the way through: hauled over and down, then up to the next.</summary>
    private static float SpikeAngle(float x)
    {
        if (x < PullShare) return SpikeAt + PullTurn * Ease(x / PullShare);
        return SpikeAt + PullTurn * (1f - Ease((x - PullShare) / (1f - PullShare)));
    }

    /// <summary>The way one stands who leans into a machine to push it along.</summary>
    private static void Shove(ref CrewPlace place, float roll, float time, Vector3 left, Vector3 right)
    {
        place.Take(left, right, Math.Min(1f, roll * 1.5f));
        place.Stoop = 0.42f * roll + 0.03f * MathF.Sin(time * 5f) * roll;
        place.Crouch = 0.12f * roll;
    }

    /// <summary>The one at a catapult's windlass, who also gives the order.</summary>
    private static CrewPlace Winder(Machine c, MachineState s, Span<M3> turn, Span<Vector3> at, in Motion m, float roll)
    {
        float t = m.Since * Paced(m.Period, 5f), w = (t - WindFrom) / (WindTo - WindFrom);
        var place = new CrewPlace { At = U(-34f, 0f, -97f), Yaw = 0.12f };
        if (w > -0.12f && w < 1f)
        {
            float x = Math.Max(0f, w) * WindPulls;
            x -= MathF.Floor(x);
            float a = SpikeAngle(x), pull = (a - SpikeAt) / PullTurn;
            place.At = U(-26f, 0f, -95f);
            place.Yaw = 0f;
            TakeSpike(ref place, On(c, turn, at, 0, U(-26f, 29f, -66f)), a, 17f * Sculpt.UnitSize);
            (place.Stoop, place.Crouch, place.Shift) = (Mix(0.5f, 0.3f, pull), Mix(0.05f, 0.5f, pull), Mix(5f, -5f, pull) * Sculpt.UnitSize);
            return place;
        }
        if (roll > 0.05f)
        {
            place.At = U(-13f, 0f, -96f);
            place.Yaw = 0f;
            Shove(ref place, roll, s.WheelL, On(c, turn, at, 0, U(-19f, 37f, -73f)), On(c, turn, at, 0, U(-8f, 32f, -73f)));
            return place;
        }
        if (t < 0.7f)
        {
            // The arm slams home a man's length away: they duck.
            place.Stoop = 0.35f * MathF.Exp(-3f * t);
            place.Crouch = 0.5f * MathF.Exp(-3f * t);
        }
        else if (m.Fight > 0.5f && m.Until > 0f && m.Until < 0.75f)
        {
            // Stand clear ... loose!
            float drop = m.Until < ArmSwing ? 1f - m.Until / ArmSwing : 0f;
            place.Hand0 = place.At + U(Mix(-9f, -10f, drop), Mix(84f, 34f, drop), Mix(6f, 22f, drop));
            place.Hold0 = 1f;
            place.Stoop = 0.12f * drop;
        }
        return place;
    }

    /// <summary>The one who sees to a catapult's stones.</summary>
    private static CrewPlace Loader(Machine c, Span<M3> turn, Span<Vector3> at, in Motion m, float roll, out bool carries)
    {
        carries = false;
        float t = m.Since * Paced(m.Period, 5f);
        var place = new CrewPlace { At = U(48f, 0f, -52f), Yaw = -0.5f };
        const float beside = -MathF.PI / 2f;
        if (roll > 0.05f)
        {
            place.At = U(13f, 0f, -96f);
            place.Yaw = 0f;
            Shove(ref place, roll, m.Walk + 2f, On(c, turn, at, 0, U(8f, 32f, -73f)), On(c, turn, at, 0, U(19f, 37f, -73f)));
            return place;
        }
        if (t < 0.6f)
        {
            place.Stoop = 0.4f * MathF.Exp(-3f * t);
            place.Crouch = 0.55f * MathF.Exp(-3f * t);
            return place;
        }
        if (t >= LoadAt + 0.25f) return place;
        // Its hands either side of a stone about eight across, seen from the machine's side: -x of its own is behind.
        var grip = U(0f, 0f, 7.5f);
        var stone = On(c, turn, at, 0, U(18f, 37f, -31f));
        place.Yaw = beside;
        if (t < StoneOut)
        {
            // Down over the rack for the next one.
            place.At = U(43f, 0f, -32f);
            place.Stoop = 0.55f;
            place.Crouch = 0.25f;
            place.Take(stone - grip, stone + grip);
            return place;
        }
        carries = t < LoadAt;
        // Up against its belly, along to the cup, and over into it.
        var cup = c.Stone >= 0 ? at[c.Stone] : at[c.Arm];
        float up = Ease(Math.Clamp((t - StoneOut) / 0.35f, 0f, 1f)), over = Ease(Math.Clamp((t - StoneUp) / (LoadAt - StoneUp), 0f, 1f)), off = Math.Clamp((t - LoadAt) / 0.25f, 0f, 1f);
        place.At = U(Mix(43f, 37f, over), 0f, Mix(-32f, -52f, Ease(Math.Clamp((t - StoneOut - 0.3f) / 0.9f, 0f, 1f))));
        var held = place.At + U(-16f, 38f, 0f);
        held = stone.Lerp(held, up).Lerp(cup, over);
        held.Y += 20f * Sculpt.UnitSize * MathF.Sin(MathF.PI * over) * (1f - 0.3f * over);
        place.Take(held - grip, held + grip, 1f - off);
        place.Stoop = Mix(Mix(0.55f, -0.12f, up), 0.75f, over) * (1f - off);
        place.Crouch = 0.25f * (1f - up) + 0.12f * MathF.Sin(MathF.PI * up);
        place.Shift = 6f * Sculpt.UnitSize * over * (1f - off);
        return place;
    }

    /// <summary>One of the four at a ram's log, on its <paramref name="side"/>, at the front pegs or the <paramref name="back"/> ones.</summary>
    private static CrewPlace Swinger(Machine c, MachineState s, Span<M3> turn, Span<Vector3> at, in Motion m, float roll, float side, bool back)
    {
        float peg = back ? -76f : -12f;
        var place = new CrewPlace { At = U(side * 32f, 0f, peg - 13f) };
        float busy = Math.Clamp(Math.Max(m.Fight, roll * 1.5f), 0f, 1f);
        if (busy <= 0f) return place;
        var inner = On(c, turn, at, c.Log, U(side * 27.5f, 46f, peg - 1f));
        var outer = On(c, turn, at, c.Log, U(side * 35f, 46f, peg - 1f));
        place.Take(side < 0f ? outer : inner, side < 0f ? inner : outer, busy);
        // Their whole weight goes back and forth with it, their feet planted.
        float went = s.Swing * m.Fight;
        place.Shift = Math.Clamp(went * 26f, -12f, 8f) * Sculpt.UnitSize;
        place.Stoop = (0.16f + went * 0.9f) * m.Fight + 0.2f * roll * (1f - m.Fight);
        place.Crouch = (0.22f + 0.35f * Math.Max(0f, -went)) * m.Fight;
        return place;
    }

    /// <summary>One of the four behind a siege tower: the two in the middle at the push bar, the <paramref name="outer"/> ones at the windlass too.</summary>
    private static CrewPlace Towerman(Machine c, MachineState s, Span<M3> turn, Span<Vector3> at, in Motion m, float roll, float side, bool outer)
    {
        float x = side * (outer ? 27f : 9.5f);
        var place = new CrewPlace { At = U(x, 0f, -101f) };
        bool winding = s.Raising && (m.Reach > 0f || roll < 0.05f);
        if (outer && winding)
        {
            place.At = U(side * 38f, 0f, -93f);
            float x01 = Mathf.PosMod(s.Drum / PullTurn, 1f);
            TakeSpike(ref place, On(c, turn, at, 0, U(side * 38f, 40f, -64f)), SpikeAngle(x01), 17f * Sculpt.UnitSize);
            place.Stoop = Mix(0.35f, 0.15f, x01);
            place.Crouch = Mix(0.02f, 0.3f, x01);
            return place;
        }
        // Holding it to the wall while the storeys go up and the bridge drops.
        float brace = m.Reach > 0f && m.Lower < 1f ? 1f : roll;
        if (brace > 0.05f)
            Shove(ref place, brace, s.WheelL + x, On(c, turn, at, 0, U(x - 6f, 29f, -82f)), On(c, turn, at, 0, U(x + 6f, 29f, -82f)));
        return place;
    }
}
