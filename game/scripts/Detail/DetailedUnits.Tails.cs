using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// Tails (the lizardfolk's, the ratfolk's, the kobolds', a gargoyle's and the dragon's; <see cref="Skeleton.HasTail"/>): five
/// bones on the hips, each on the one before it. What a tail aims for follows what its owner is doing
/// (<see cref="AimTail"/>): hung as the model has it and swaying slowly as it stands, with a flick of the tip now and then;
/// swung against the stride at a walk and streaming out behind at a run; up and lashing in a fight, thrown out to the
/// other side from a blow as it is wound up and round with it as it lands; curled up over a spell; sculling from side
/// to side behind a swimmer; spread on the ground behind one kneeling; limp in one struck down.
/// <para>And it has a weight of its own (<see cref="StepTail"/>): every piece is a point on a spring that pulls it to where
/// it aims to be from the piece before it, slacker towards the tip, so a tail comes after the body it is on: it is
/// flung out by a turn, whips on when its owner stops short, is thrown up by a blow that rocks it and slaps down after.
/// It lies on the ground rather than going into it.</para>
/// <para>A lizard's tail can come off (the rules' Shed tail, <see cref="Motion.TailLost"/>): what was its tail falls to the
/// ground and thrashes there by itself, slower and slower, until it lies still (<see cref="DropTail"/>), and its owner
/// runs on with a raw stump that grows back. A look only: the rules know nothing of any of it but that it was shed.</para>
/// </summary>
public partial class DetailedUnits
{
    /// <summary>Whether tails move (--tails=off holds them as the models have them, as before they had bones; one shed is just gone).</summary>
    public static bool Tails = true;

    private const int TailPieces = Skeleton.TailPieces;

    /// <summary>What a tail aims for: its root lifted and swung towards +x, every further piece curled up and bent towards +x (radians), how far it is drawn out straight behind the way its owner goes (0..1), and how wide it waves (radians a piece).</summary>
    private struct TailPose
    {
        public float Lift, Side, Curl, Bend, Straight, Wave, Tip;
    }

    /// <summary>A tail as drawn: where each piece starts and its tip (in the world), and how fast each is going.</summary>
    private sealed class TailState
    {
        public readonly Vector3[] At = new Vector3[TailPieces + 1], Vel = new Vector3[TailPieces + 1];
        public TailPose Pose, Vels;
        /// <summary>How far through its wave it is (radians).</summary>
        public float Phase;
        /// <summary>How much of its length it has now (0..1) and how raw the end of it is, once it has been shed.</summary>
        public float Grown = 1f, Raw;
        public bool Set, Lashed;
        public int Frame = -10;
    }

    /// <summary>How the tail of the unit being placed is to be moved this frame (set by <see cref="AddSkel"/> for <see cref="PlaceSkel"/>).</summary>
    private struct TailStep
    {
        public TailState? State;
        public float Stiff, Damp, Weight, Most, Floor, GaitSide, GaitBend, Gait;
        /// <summary>It moves on this frame, rather than being drawn again where it already is.</summary>
        public bool Moves;
    }

    private TailStep _tail;

    private int _tailed, _tailedNow, _tailedFrame = -1, _tailLashes, _tailsShed, _stumps, _stumpsNow;

    /// <summary>
    /// For scripted tests: the most units drawn in one frame with their tails on bones, the times a tail has been thrown
    /// round with a blow, tails seen shed, the most owners of a stump drawn in one frame, and shed tails on the ground now.
    /// </summary>
    public string DescribeTails() => $"tailed={_tailed} tail_lashes={_tailLashes} tails_dropped={_tailsShed} tail_stumps={_stumps} loose_tails={_loose.Count}";

    /// <summary>Whether <paramref name="model"/> has a tail on bones.</summary>
    public bool HasTail(string model) => RigOf(model)?.Skel is { Tailed: true };

    /// <summary>Reads a model's tail into <paramref name="sk"/>.</summary>
    private static void MakeTail(Skeleton s, Skel sk)
    {
        if (!s.HasTail) return;
        const float u = Sculpt.UnitSize;
        sk.Tailed = true;
        for (int k = 0; k <= TailPieces; k++) sk.TailAt[k] = s.TailJoint[k] * u;
        for (int k = 0; k < TailPieces; k++)
        {
            sk.TailPart[k] = s.Part[(int)RigBone.Tail1 + k];
            var d = sk.TailAt[k + 1] - sk.TailAt[k];
            sk.TailLen[k] = Math.Max(1e-3f, d.Length());
            sk.TailWay[k] = d / sk.TailLen[k];
            sk.TailLength += sk.TailLen[k];
        }
        sk.TailThick = s.TailThick * u;
        // A lizard's thick tail swings slow and wide; a rat's thin one is quick and curls.
        sk.TailHeavy = Mathf.SmoothStep(0.028f, 0.062f, sk.TailThick / sk.TailLength);
    }

    /// <summary>
    /// Where the tail of a unit doing <paramref name="m"/> aims to be: <paramref name="run"/> is how much of a run its walk is
    /// (0..1), <paramref name="phase"/> how far through its stride it is.
    /// </summary>
    private static TailPose AimTail(Rig rig, Skel sk, in Motion m, float time, int id, float phase, float run, ref TailStep step, out float rate)
    {
        var j = default(TailPose);
        float heavy = sk.TailHeavy, s = Math.Clamp(m.Stride, 0f, 1f), still = 1f - s, fight = Math.Clamp(m.Fight, 0f, 1f);
        float t = time + Chance(id, 21) * 20f;
        // The bigger, the slower.
        float slow = MathF.Sqrt(0.95f / Math.Max(0.3f, sk.Height));
        step.Stiff = Mix(25f, 17f, heavy) * slow;
        step.Damp = 0.42f;
        step.Most = 0.8f;
        step.Weight = 0f;
        rate = Mix(2.1f, 1.25f, heavy);
        if (m.Death is { } death)
        {
            // Limp: thrown about by the fall and lying where it comes down.
            float gone = Mathf.SmoothStep(0f, 0.25f, death.Seconds);
            step.Stiff = Mix(step.Stiff, 4.5f * slow, gone);
            step.Damp = Mix(0.42f, 1.3f, gone);
            step.Weight = 7f * gone;
            step.Most = Mix(0.8f, 1.5f, gone);
            float aside = (id & 1) == 0 ? gone : -gone;
            if (m.Asleep) (j.Bend, j.Side) = (0.24f, 0.2f);
            // A last twitch or two of the tip.
            else
            {
                // Out from under it to one side.
                (j.Side, j.Bend) = (0.75f * aside, (0.05f + 0.22f * Chance(id, 24)) * aside);
                j.Wave = 0.5f * MathF.Exp(-death.Seconds * 1.1f) * Math.Max(0f, MathF.Sin(death.Seconds * 5f + Chance(id, 22) * 6f));
            }
            rate = 13f;
            return j;
        }
        // A statue's is stone; it stirs as the stone cracks off it.
        float stone = Math.Clamp(m.Perch, 0f, 1f) * (1f - Math.Clamp(m.Wake * 3f, 0f, 1f));
        if (stone > 0.5f)
        {
            step.Stiff = 60f;
            step.Damp = 1f;
            j.Side = 0.03f * m.Crack * MathF.Sin(time * 47f);
            return j;
        }
        // Standing: swaying from the root, a slow wave running down it, and the tip flicked now and then.
        float flick = Math.Max(0f, MathF.Sin(t * 0.9f + id) - 0.8f) / 0.2f;
        j.Side = 0.17f * MathF.Sin(t * Mix(0.9f, 0.6f, heavy)) * still;
        j.Lift = 0.05f * MathF.Sin(t * 0.7f + 1f) * still;
        j.Wave = Mix(0.12f, 0.085f, heavy) * still;
        j.Tip = Mix(0.55f, 0.3f, heavy) * flick * MathF.Sin(t * 13f) * still * (1f - fight);
        // On the move: carried off the ground and out behind, more the faster it goes, swinging against its steps.
        j.Lift += Mix(0.1f, 0.16f, run) * s;
        j.Straight = Mix(0.3f, 0.78f, run) * s;
        j.Wave += 0.05f * s;
        step.GaitSide = Mix(0.2f, 0.12f, run) * s;
        step.GaitBend = Mix(0.12f, 0.19f, run) * s;
        step.Gait = phase;
        if (fight > 0f)
        {
            // Up off the ground and restless.
            rate = Mix(rate, Mix(7.5f, 4.6f, heavy) * slow, fight);
            j.Lift += 0.16f * fight;
            j.Straight = Math.Max(j.Straight, 0.22f * fight);
            j.Wave += Mix(0.13f, 0.11f, heavy) * fight * still;
            if (m.Period > 0f)
            {
                // Out to the other side from the blow as it is wound up, and flung round with it as it lands: it is what
                // keeps its owner on its feet. One that shoots or casts lifts and curls it as it draws, and lets it drop.
                float wind = m.Until > 0f ? 1f - Math.Clamp(m.Until / Math.Min(0.5f, m.Period * 0.5f), 0f, 1f) : 0f;
                float landed = MathF.Exp(-Math.Max(0f, m.Since) * 4.2f);
                bool far = m.Style is Strike.Bow or Strike.Crossbow or Strike.Tend or Strike.Conjure;
                float round = SideOf(sk.Weapon) * ((m.Blow & 1) == 0 ? 1f : -1f);
                if (far)
                {
                    j.Lift += fight * (0.34f * wind - 0.2f * landed);
                    j.Curl += fight * 0.17f * wind;
                }
                else
                {
                    j.Side += fight * round * (0.95f * landed - 0.5f * wind);
                    j.Bend += fight * round * (0.2f * landed - 0.09f * wind);
                    j.Lift += fight * (0.14f * wind + 0.2f * landed);
                    if (m.Blow == m.Finisher) j.Lift += fight * 0.25f * landed;
                }
            }
        }
        // Braced behind a shield, or warding a blow: down and out behind it as a third leg. Rocked by a blow: thrown up.
        float brace = Math.Max(m.Guard, m.Ward);
        j.Lift -= 0.16f * brace;
        j.Straight = Math.Max(j.Straight, 0.45f * brace);
        j.Lift += 0.3f * Math.Max(m.Jolt, m.Knock) + 0.6f * m.Flinch;
        j.Side += 0.7f * m.Flinch * (Math.Abs(m.FlinchX) > 0.2f ? m.FlinchX : (id & 1) == 0 ? 0.5f : -0.5f);
        j.Curl += 0.12f * m.Flinch;
        // Over a foe cut down: high and waving.
        if (m.Flourish > 0f)
        {
            j.Lift = Mix(j.Lift, 0.75f, m.Flourish);
            j.Curl += 0.12f * m.Flourish;
            j.Wave += 0.14f * m.Flourish;
        }
        // On its knees, its hands up or bound: laid round it on the ground.
        if (m.Kneel > 0f)
        {
            j.Lift = Mix(j.Lift, -0.05f, m.Kneel);
            j.Bend += 0.22f * m.Kneel;
            j.Wave *= 1f - 0.6f * m.Kneel;
        }
        // On a face, hung down from it.
        if (m.Climb.Grip > 0f) (j.Straight, j.Lift) = (j.Straight * (1f - m.Climb.Grip), Mix(j.Lift, -0.15f, m.Climb.Grip));
        // Leaping or thrown through the air, rolling: trailing.
        if (m.Tumble > 0f) (j.Straight, j.Curl) = (0.55f, 0.16f);
        if (m.Climb.Air > 0f) (j.Lift, j.Straight) = (j.Lift + 0.5f * m.Climb.Air, Math.Max(j.Straight, 0.3f));
        // In the water: afloat behind it as it wades, and driving it from side to side as it swims.
        if (m.Wade > 0f) j.Lift += 0.22f * m.Wade * (1f - m.Swim);
        if (m.Swim > 0f)
        {
            j.Straight = Mix(j.Straight, 0.95f, m.Swim);
            j.Lift = Mix(j.Lift, 0.02f, m.Swim);
            j.Wave = Mix(j.Wave, Mix(0.16f, 0.27f, s), m.Swim);
            rate = Mix(rate, Mix(3f, 7.5f, s), m.Swim);
            (step.GaitSide, step.GaitBend) = (0f, 0f);
        }
        // Inside an ooze: thrashing, then hanging.
        if (m.Jelly.Held) (j.Wave, rate) = (0.3f, 6f);
        // Up on its wings: out behind it, steering, and thrown forward under it as it stoops.
        if (m.Fly > 0f)
        {
            j.Straight = Mix(j.Straight, 0.85f, m.Fly);
            j.Lift = Mix(j.Lift, 0.05f + 0.3f * m.Dive, m.Fly);
            j.Wave = Mix(j.Wave, 0.12f, m.Fly);
            rate = Mix(rate, 2.4f * slow, m.Fly);
        }
        // On all fours: level behind it, hanging to the ground towards the tip.
        if (rig.Fours)
        {
            float down = 1f - Math.Clamp(m.Fly, 0f, 1f);
            j.Straight = Math.Max(j.Straight, 0.85f * down);
            j.Lift += 0.1f * down;
            j.Curl -= 0.05f * down;
        }
        // A boss at one of its moves: raised as it winds it up, brought down with it.
        if (m.Move != 0) j.Lift += 0.4f * Mathf.SmoothStep(0f, 1f, m.Wind);
        if (m.LandedMove != 0 && m.Landed < 1f)
        {
            j.Lift -= 0.25f * (1f - m.Landed);
            j.Side += 0.5f * MathF.Exp(-m.Landed * 4f) * SideOf(sk.Weapon);
        }
        return j;
    }

    /// <summary>Works out how the tail of the unit about to be placed goes this frame (see <see cref="_tail"/>).</summary>
    private void StepTail(Rig rig, Skel sk, Puppet puppet, in Motion m, Vector3 pos, float time, int id, float run, bool fresh, bool again)
    {
        _tail = default;
        if (!sk.Tailed) return;
        var s = puppet.Tail ??= new TailState { Phase = Chance(id, 23) * MathF.Tau };
        // What is left of it once it has been shed: next to nothing, growing slowly back.
        s.Grown = GrownBack(m.TailLost);
        s.Raw = Math.Clamp(m.TailRaw, 0f, 1f);
        _tail.State = s;
        if (!Tails) return;
        _tail.Moves = !again && s.Frame != _frameNo && _delta > 1e-5f;
        if (!_tail.Moves) return;
        var want = AimTail(rig, sk, in m, time, id, puppet.Phase, run, ref _tail, out float rate);
        if (fresh || !s.Set) (s.Pose, s.Vels) = (want, default);
        else
        {
            float quick = _tail.Stiff * 0.62f;
            Spring(ref s.Pose.Lift, ref s.Vels.Lift, want.Lift, quick, 0.8f, _delta);
            Spring(ref s.Pose.Side, ref s.Vels.Side, want.Side, quick, 0.75f, _delta);
            Spring(ref s.Pose.Curl, ref s.Vels.Curl, want.Curl, quick, 0.9f, _delta);
            Spring(ref s.Pose.Bend, ref s.Vels.Bend, want.Bend, quick, 0.8f, _delta);
            Spring(ref s.Pose.Straight, ref s.Vels.Straight, want.Straight, 7f, 1f, _delta);
            Spring(ref s.Pose.Wave, ref s.Vels.Wave, want.Wave, 6f, 1f, _delta);
            Spring(ref s.Pose.Tip, ref s.Vels.Tip, want.Tip, 30f, 0.9f, _delta);
        }
        s.Phase = Mathf.PosMod(s.Phase + rate * _delta, MathF.Tau);
        if (fresh) s.Set = false;
        // It lies on the ground its owner stands on, unless there is none under it.
        bool up = m.Fly > 0.15f || m.Climb.Grip > 0f || m.Climb.Air > 0f || m.Swim > 0.2f || m.Perch > 0.3f || m.Jelly.Held || m.Tumble > 0f;
        _tail.Floor = up ? float.NegativeInfinity : pos.Y;
        // Counted for scripted tests.
        if (_tailedFrame != _frameNo) (_tailedFrame, _tailedNow, _stumpsNow) = (_frameNo, 0, 0);
        _tailed = Math.Max(_tailed, ++_tailedNow);
        if (m.TailLost > 0f) _stumps = Math.Max(_stumps, ++_stumpsNow);
        bool lashes = m.Death == null && m.Fight > 0.5f && m.Period > 0f && m.Since < 0.2f;
        if (lashes && !s.Lashed) _tailLashes++;
        s.Lashed = lashes;
    }

    /// <summary>
    /// Puts the pieces of a tail in <paramref name="turn"/> and <paramref name="joint"/> (the unit's own frame, as the other parts
    /// are), on hips turned by <paramref name="hips"/> with their middle at <paramref name="centre"/>; the unit's frame is
    /// <paramref name="root"/> at <paramref name="at"/>, and <paramref name="heading"/> the way it faces.
    /// </summary>
    private void PlaceTail(Skel sk, in M3 hips, Vector3 centre, in M3 root, Vector3 at, in M3 heading, Span<M3> turn, Span<Vector3> joint)
    {
        var start = centre + hips.Of(sk.TailAt[0] - sk.Centre);
        if (_tail.State is not { } s || !Tails)
        {
            // As the model has it.
            for (int k = 0; k < TailPieces; k++)
            {
                turn[sk.TailPart[k]] = hips;
                joint[sk.TailPart[k]] = centre + hips.Of(sk.TailAt[k] - sk.Centre);
            }
            return;
        }
        // How each piece would lie if it were stiff: as the model has it on its hips, turned as the pose says from piece to
        // piece, or, as far as it is drawn out straight, behind the way its owner faces whatever its hips do.
        Span<M3> frame = stackalloc M3[TailPieces];
        Span<Vector3> way = stackalloc Vector3[TailPieces];
        var body = root.Times(hips);
        var behind = heading;
        ref var j = ref s.Pose;
        float straight = Math.Clamp(j.Straight, 0f, 1f);
        for (int k = 0; k < TailPieces; k++)
        {
            float wave = j.Wave * (0.55f + 0.25f * k) * MathF.Sin(s.Phase - k * 0.95f)
                + _tail.GaitBend * MathF.Sin(_tail.Gait - (k + 1) * 0.75f) + (k >= 3 ? j.Tip : 0f);
            float side = k == 0 ? j.Side + _tail.GaitSide * MathF.Sin(_tail.Gait) + wave : j.Bend + wave;
            float up = k == 0 ? j.Lift : j.Curl;
            body.TurnY(-side);
            body.TurnX(up);
            behind.TurnY(-side);
            behind.TurnX(up);
            var own = body.Of(sk.TailWay[k]);
            frame[k] = body;
            way[k] = own;
            if (straight > 0.001f)
            {
                var out_ = own.Lerp(behind.Of(new Vector3(0f, -0.27f, -0.96f)), straight);
                if (out_.LengthSquared() > 1e-3f)
                {
                    way[k] = out_.Normalized();
                    frame[k] = M3.FromQuat(Arc(own, way[k], Vector3.Up)).Times(body);
                }
            }
        }
        var rootAt = at + root.Of(start);
        if (_tail.Moves) Swing(sk, s, rootAt, way);
        else if (!s.Set) Lay(sk, s, rootAt, way);
        s.Frame = _frameNo;
        var back = root.T();
        for (int k = 0; k < TailPieces; k++)
        {
            var d = s.At[k + 1] - s.At[k];
            d = d.LengthSquared() > 1e-9f ? d.Normalized() : way[k];
            turn[sk.TailPart[k]] = back.Times(M3.FromQuat(Arc(way[k], d, Vector3.Up)).Times(frame[k]));
            joint[sk.TailPart[k]] = back.Of(s.At[k] + (rootAt - s.At[0]) - at);
        }
    }

    /// <summary>Lays a tail out stiff from <paramref name="from"/>, each piece along its <paramref name="way"/>.</summary>
    private static void Lay(Skel sk, TailState s, Vector3 from, ReadOnlySpan<Vector3> way)
    {
        s.At[0] = from;
        s.Vel[0] = Vector3.Zero;
        for (int k = 0; k < TailPieces; k++)
        {
            s.At[k + 1] = s.At[k] + way[k] * (sk.TailLen[k] * s.Grown);
            s.Vel[k + 1] = Vector3.Zero;
        }
        s.Set = true;
    }

    /// <summary>
    /// Moves a tail on by this frame, its root carried to <paramref name="to"/>: every piece pulled to its <paramref name="way"/> as
    /// that is turned by how far the piece before it has been thrown from its own, so a lash runs down it to the tip.
    /// </summary>
    private void Swing(Skel sk, TailState s, Vector3 to, ReadOnlySpan<Vector3> way)
    {
        // Far from where it was last drawn (it was taken through a fairy ring, say): there at once.
        var from = s.At[0];
        if (!s.Set || (to - from).Length() > 1.4f * sk.Height + 6f * _delta)
        {
            Lay(sk, s, to, way);
            return;
        }
        int steps = Math.Clamp((int)MathF.Ceiling(_delta * 130f), 1, 13);
        float dt = _delta / steps, most = 9f * MathF.Sqrt(sk.Height);
        // It is carried along with its owner for the most part, and drags behind it for the rest.
        var carried = (to - from) / _delta * 0.7f;
        float cos = MathF.Cos(_tail.Most);
        for (int n = 1; n <= steps; n++)
        {
            s.At[0] = from.Lerp(to, (float)n / steps);
            var thrown = Quaternion.Identity;
            for (int k = 0; k < TailPieces; k++)
            {
                float length = sk.TailLen[k] * s.Grown;
                var want = thrown * way[k];
                ref var p = ref s.At[k + 1];
                ref var v = ref s.Vel[k + 1];
                var was = p;
                // Slacker towards the tip.
                float omega = _tail.Stiff * (1f - 0.115f * k);
                v += ((s.At[k] + want * length - p) * (omega * omega) - (v - carried) * (2f * _tail.Damp * omega) + Vector3.Down * _tail.Weight) * dt;
                p += v * dt;
                var d = p - s.At[k];
                d = d.LengthSquared() > 1e-10f ? d.Normalized() : want;
                // No further round than a tail bends.
                float dot = d.Dot(want);
                if (dot < cos)
                {
                    var off = d - want * dot;
                    if (off.LengthSquared() > 1e-8f) d = want * cos + off.Normalized() * MathF.Sin(_tail.Most);
                    else d = want;
                }
                p = s.At[k] + d * length;
                // On the ground, not in it: laid out along it instead.
                float low = _tail.Floor + sk.TailThick * (0.75f - 0.1f * k);
                if (p.Y < low)
                {
                    float drop = Math.Clamp(low - s.At[k].Y, -length, length), flat = MathF.Sqrt(Math.Max(0f, length * length - drop * drop));
                    var along = new Vector3(d.X, 0f, d.Z);
                    if (along.LengthSquared() < 1e-6f) along = new Vector3(want.Z, 0f, -want.X);
                    if (along.LengthSquared() < 1e-6f) along = Vector3.Back;
                    p = s.At[k] + along.Normalized() * flat + Vector3.Up * drop;
                    d = (p - s.At[k]) / length;
                }
                v = (p - was) / dt;
                float fast = v.Length();
                if (fast > most) v *= most / fast;
                thrown = Arc(way[k], d, Vector3.Up);
            }
        }
    }

    // ---- Shed ---------------------------------------------------------------------------------------------

    /// <summary>What there is of a beast's tail (the raptor's, one stiff piece on its hips) that is being placed: how much of its length, and how raw its end is.</summary>
    private (float Grown, float Raw) _stump = (1f, 0f);

    /// <summary>How much of a shed tail there is while <paramref name="lost"/> of it has still to grow back: a stump at first.</summary>
    private static float GrownBack(float lost) => lost > 0f ? Mix(1f, 0.1f, Math.Clamp(lost, 0f, 1f)) : 1f;

    /// <summary>Notes where a beast's tail lies this frame, from <paramref name="from"/> along <paramref name="along"/>.</summary>
    private void NoteTail(Puppet puppet, Vector3 from, Vector3 along)
    {
        var s = puppet.Tail ??= new TailState();
        for (int k = 0; k <= TailPieces; k++) s.At[k] = from + along * ((float)k / TailPieces);
        (s.Grown, s.Raw, s.Set, s.Frame) = (_stump.Grown, _stump.Raw, true, _frameNo);
        if (_tailedFrame != _frameNo) (_tailedFrame, _tailedNow, _stumpsNow) = (_frameNo, 0, 0);
        if (s.Grown < 0.999f) _stumps = Math.Max(_stumps, ++_stumpsNow);
    }

    /// <summary>A tail shed, on the ground by itself: in five pieces, or a beast's in one.</summary>
    private sealed class LooseTail
    {
        public required Rig Rig;
        public required Color Team;
        public int Seed;
        /// <summary>Its pieces: each one's part, the way it lies in the model and how long it is; how long and thick it is in all.</summary>
        public required int[] Part;
        public required Vector3[] Rest;
        public required float[] Len;
        public float Length, Thick, Age;
        /// <summary>The middle of it, how fast that goes, the way its root lies (radians) and how fast it is turning, and how far it is rolled over.</summary>
        public Vector3 At, Vel;
        public float Yaw, Spin, Roll;
        /// <summary>How far through its thrashing it is (radians), and the time to its next leap off the ground.</summary>
        public float Phase, Leap;
        /// <summary>How each piece lay as it came off, in the world.</summary>
        public required Vector3[] From;
    }

    private readonly List<LooseTail> _loose = new();

    /// <summary>Seconds a shed tail thrashes, lies there in all, and takes to sink away.</summary>
    public const float ThrashSeconds = 7.5f;
    private const float LooseSeconds = 26f, LooseSinks = 2.5f;

    /// <summary>How hard a shed tail still thrashes <paramref name="age"/> seconds after it came off (1 to 0).</summary>
    private static float Thrash(float age) => MathF.Pow(1f - Math.Clamp(age / ThrashSeconds, 0f, 1f), 0.75f);

    /// <summary>
    /// Unit <paramref name="id"/> sheds its tail: what was its tail as last drawn falls to the ground, thrown on along
    /// <paramref name="push"/> (metres a second). Gives where it was torn off and the way it lay; false for one not drawn with
    /// a tail this last frame or two.
    /// </summary>
    public bool DropTail(int id, Color team, Vector3 push, out Vector3 at, out Vector3 way)
    {
        (at, way) = (default, default);
        if (!_puppets.TryGetValue(id, out var puppet) || puppet.Frame < _frameNo - 2 || puppet.Rig is not { } rig || puppet.Tail is not { Set: true, Grown: > 0.4f } tail)
            return false;
        LooseTail loose;
        int seed = id * 31 + _tailsShed;
        if (rig.Skel is { Tailed: true } sk)
        {
            loose = new LooseTail { Rig = rig, Team = team, Seed = seed, Part = sk.TailPart, Rest = sk.TailWay, Len = sk.TailLen, Length = sk.TailLength, Thick = sk.TailThick, From = new Vector3[TailPieces] };
            for (int k = 0; k < TailPieces; k++) loose.From[k] = (tail.At[k + 1] - tail.At[k]).Normalized();
        }
        else if (rig.Beast is { Tail: >= 0 } b)
        {
            var lay = (tail.At[TailPieces] - tail.At[0]).Normalized();
            loose = new LooseTail { Rig = rig, Team = team, Seed = seed, Part = new[] { b.Tail }, Rest = new[] { b.TailWay }, Len = new[] { b.TailLength }, Length = b.TailLength, Thick = b.TailThick, From = new[] { lay } };
        }
        else return false;
        var middle = Vector3.Zero;
        for (int k = 0; k <= TailPieces; k++) middle += tail.At[k] / (TailPieces + 1);
        at = tail.At[0];
        var d = middle - at;
        way = new Vector3(d.X, 0f, d.Z);
        way = way.LengthSquared() > 1e-6f ? way.Normalized() : Vector3.Back;
        loose.At = middle;
        loose.Vel = push + way * 0.7f + Vector3.Up * 1.5f;
        loose.Yaw = MathF.Atan2(way.X, way.Z);
        loose.Spin = (Chance(seed, 31) < 0.5f ? -1f : 1f) * (5f + 4f * Chance(seed, 32));
        loose.Phase = Chance(seed, 33) * MathF.Tau;
        loose.Leap = 0.5f;
        // Many come off in a big fight in the marsh: the oldest go first.
        if (_loose.Count >= 40) _loose.RemoveAt(0);
        _loose.Add(loose);
        _tailsShed++;
        return true;
    }

    /// <summary>
    /// Draws the shed tails on the ground, those <paramref name="shown"/>, seen from <paramref name="eye"/>: falling, thrashing from
    /// side to side and leaping off the ground, flopping over, then only twitching, then still, and at last sinking away.
    /// </summary>
    public void DrawLooseTails(Vector3 eye, Func<Vector3, bool> shown)
    {
        for (int i = _loose.Count - 1; i >= 0; i--)
        {
            var tail = _loose[i];
            tail.Age += _delta;
            if (tail.Age > LooseSeconds + LooseSinks) { _loose.RemoveAt(i); continue; }
            float ground = Ground?.Invoke(tail.At) ?? tail.At.Y;
            float rest = ground + 0.8f * tail.Thick;
            float wild = Thrash(tail.Age);
            // Through the air, down, and slowing on the ground; kicked up off it again while it is wild.
            tail.Vel.Y -= 9.8f * _delta;
            tail.At += tail.Vel * _delta;
            bool down = tail.At.Y <= rest;
            if (down)
            {
                tail.At.Y = rest;
                tail.Vel.Y = tail.Vel.Y < -1.2f ? -0.3f * tail.Vel.Y : 0f;
                float slow = MathF.Exp(-_delta * 7f);
                (tail.Vel.X, tail.Vel.Z) = (tail.Vel.X * slow, tail.Vel.Z * slow);
                tail.Spin *= MathF.Exp(-_delta * 3.5f);
                tail.Leap -= _delta;
                if (tail.Leap <= 0f && wild > 0.12f)
                {
                    int n = (int)(tail.Age * 10f);
                    float hop = wild * (0.7f + 0.8f * Chance(tail.Seed, 40 + n));
                    float to = Chance(tail.Seed, 60 + n) * MathF.Tau;
                    tail.Vel += new Vector3(MathF.Sin(to) * 0.6f * wild, 1.25f * hop, MathF.Cos(to) * 0.6f * wild);
                    tail.Spin += (Chance(tail.Seed, 80 + n) - 0.5f) * 16f * wild;
                    tail.Leap = 0.22f + 0.5f * Chance(tail.Seed, 100 + n) + 0.6f * (1f - wild);
                }
            }
            // Rolling right over as it leaps.
            else tail.Roll += tail.Spin * 0.8f * _delta;
            tail.Yaw += tail.Spin * _delta;
            tail.Phase += _delta * (4f + 13f * wild);
            if (shown(tail.At) && LevelAt(tail.Rig, tail.At.DistanceSquaredTo(eye)) is { } level) PlaceLoose(tail, level, wild);
        }
    }

    private void PlaceLoose(LooseTail tail, Level level, float wild)
    {
        // Bent one way and the other in turn, a wave running down it; what is left of a bend stays when it lies still.
        int n = tail.Part.Length;
        Span<Vector3> way = stackalloc Vector3[n];
        Span<Vector3> at = stackalloc Vector3[n + 1];
        float curl = 0.13f + 0.12f * (Chance(tail.Seed, 35) - 0.5f), yaw = tail.Yaw;
        float swing = 0.62f * wild + 0.05f * Math.Max(0f, MathF.Sin(tail.Age * 2.3f)) * Math.Clamp((LooseSeconds * 0.6f - tail.Age) * 0.2f, 0f, 1f);
        float settle = Mathf.SmoothStep(0f, 0.3f, tail.Age);
        at[0] = Vector3.Zero;
        var middle = Vector3.Zero;
        for (int k = 0; k < n; k++)
        {
            float bend = swing * MathF.Sin(tail.Phase - k * 1.15f) + ((tail.Seed & 1) == 0 ? curl : -curl);
            yaw += k == 0 ? -1.5f * bend : bend;
            float rise = 0.5f * wild * MathF.Sin(tail.Phase * 0.63f + 1.3f - k * 1.4f);
            var d = tail.From[k].Lerp(new Vector3(MathF.Sin(yaw), rise, MathF.Cos(yaw)).Normalized(), settle);
            way[k] = d.LengthSquared() > 1e-4f ? d.Normalized() : Vector3.Back;
            at[k + 1] = at[k] + way[k] * tail.Len[k];
            middle += at[k + 1] / (n + 1);
        }
        float low = float.MaxValue;
        for (int k = 0; k <= n; k++)
        {
            at[k] += tail.At - middle;
            low = Math.Min(low, at[k].Y);
        }
        // No part of it in the ground, until it sinks away.
        float lift = Math.Max(0f, tail.At.Y - low) * settle - Mathf.SmoothStep(LooseSeconds, LooseSeconds + LooseSinks, tail.Age) * tail.Thick * 3f;
        float over = MathF.Cos(tail.Roll), aside = MathF.Sin(tail.Roll);
        var above = M3.Identity;
        for (int k = 0; k < n; k++)
        {
            // Its back is up, until it is rolled over.
            var side = way[k].Cross(Vector3.Up);
            side = side.LengthSquared() > 1e-4f ? side.Normalized() : Vector3.Right;
            var top = side.Cross(way[k]) * over + side * aside;
            var restTop = Across(new Vector3(0f, 1f, -0.4f), tail.Rest[k], Vector3.Up);
            var turned = Frame(way[k], top).Times(Frame(tail.Rest[k], restTop).T());
            var q = Quaternion.Identity;
            if (k > 0)
            {
                q = turned.T().Times(above).Quat();
                if (q.W < 0f) q = -q;
            }
            above = turned;
            WriteTailPiece(level, tail.Rig, tail.Part[k], in turned, at[k] + Vector3.Up * lift, tail.Team, q);
        }
    }

    /// <summary>Writes piece <paramref name="p"/> of a shed tail.</summary>
    private void WriteTailPiece(Level level, Rig rig, int p, in M3 m, Vector3 o, Color team, Quaternion q)
    {
        float was = _wash;
        _wash = 1f;
        if (level.Skinned)
        {
            WriteSkinned(level.Parts[p], in m, o, team, q);
            if (level.Shadow != null) WriteSkinned(level.Shadow[p], in m, o, team, q);
        }
        else
        {
            var pivot = rig.Pivots[p];
            o -= m.Of(pivot.X, pivot.Y, pivot.Z);
            Write(level.Parts[p], m.Xx, m.Xy, m.Xz, o.X, m.Yx, m.Yy, m.Yz, o.Y, m.Zx, m.Zy, m.Zz, o.Z, team);
            if (level.Shadow != null) Write(level.Shadow[p], m.Xx, m.Xy, m.Xz, o.X, m.Yx, m.Yy, m.Yz, o.Y, m.Zx, m.Zy, m.Zz, o.Z, team);
        }
        _wash = was;
    }

    /// <summary>The colour of its owner's cloth on a stump <paramref name="raw"/> (0..1) from having been torn, which is flushed red all over by as much (see <see cref="_wash"/>).</summary>
    private Color Raw(Color team, float raw)
    {
        if (raw < 0.02f) return team;
        _wash = DetailShader.Flushed + 0.9f * raw;
        return team.Lerp(new Color(0.34f, 0.02f, 0.02f), raw);
    }

    /// <summary>
    /// A piece of a stump: <paramref name="m"/> drawn only <paramref name="along"/> as long the way the tail lies, as thick as ever,
    /// so all that is not there yet closes the end of it.
    /// </summary>
    private static M3 Stubbed(in M3 m, Vector3 way, float along)
    {
        float a = along - 1f;
        return m.Times(M3.Cols(new Vector3(1f, 0f, 0f) + way * (a * way.X), new Vector3(0f, 1f, 0f) + way * (a * way.Y), new Vector3(0f, 0f, 1f) + way * (a * way.Z)));
    }
}
