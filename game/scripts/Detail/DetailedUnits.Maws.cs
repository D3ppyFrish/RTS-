using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// The rockmaw (<see cref="MawParts"/>): a heavy, blind grub that eats its way through the ground.
///
/// Its body is a chain of points on the ground, a ring of it between each two. The front of it goes where the unit does
/// and lifts, rears, lunges and turns as its pose has it (<see cref="MawPose"/>, on springs); each ring behind is dragged
/// after the one ahead of it, bending no more than its plates let it, so its tail follows the way it has come round a
/// corner. Crawling, a squeeze runs back along it from ring to ring, its claws reach and pull and its stub legs ripple.
///
/// What it does with the ground it does with that same body:
/// - digging in, it rears, drives its spinning maw down and is drawn after it over the lip of the hole, a heave at a time,
///   its claws throwing the earth back, the tail last;
/// - under the turf it is drawn still, so shallow that the rocks on its back cut the surface in a row, rising and dipping;
/// - bursting up, it comes straight out of the ground its own height and more, turning as it comes, hangs there with its
///   jaws wide, and falls forward full length, its tail tearing out of the ground after it;
/// - driven up by a listening post it flops out and lies reeling, its jaws hanging.
///
/// It bites from above, from the side or tears with its claws, worries what it has hold of, roars over what it has killed,
/// and dies thrashing, rolling onto its back and curling up as grubs do.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>How a burrower came up out of the ground (see <see cref="Motion.Rose"/>).</summary>
    public enum Emerge { None, Burst, Driven, Crept }

    /// <summary>What a rockmaw is doing with the ground, for the earth it throws up (<c>BurrowRenderer.cs</c>).</summary>
    public enum Grubbing { None, Digging, Under, Rising }

    /// <summary>
    /// A rockmaw as last drawn with its body in the ground: what it is at, how far through (0..1 digging, seconds since it
    /// came up rising), how fast it is going into or along the ground just now, where the hole is, which way it faces, and
    /// its body from the neck to the tail. The points are its own and change from frame to frame.
    /// </summary>
    public readonly record struct Burrowing(int Id, Grubbing At, Emerge Rose, float Far, float Pace, Vector3 Hole, float Yaw, Vector3[] Body);

    /// <summary>The rockmaws drawn this frame with their bodies in the ground.</summary>
    public readonly List<Burrowing> Grubs = new();
    /// <summary>Where a rockmaw has come down hard on the ground this frame, and how hard (0..1).</summary>
    public readonly List<(Vector3 At, float Power)> Slams = new();

    /// <summary>The pose of a rockmaw's front (its rings behind follow): each a number on a spring.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct MawPose
    {
        /// <summary>Its front thrown ahead and off the ground (metres), reared up (radians at the neck), and bent to its left.</summary>
        public float Lunge, Lift, Rear, Sway;
        /// <summary>Its head up, to its left and rolled; its jaws from shut (0) to wide (1).</summary>
        public float Nose, Look, Cock, Jaw;
        /// <summary>Its plates stood up off its back (0..1), and its body swollen (a share of its girth).</summary>
        public float Flare, Swell;
        /// <summary>Each claw lifted off the ground to over its head (0..1), and thrown ahead (metres): the left one, the right one.</summary>
        public float UpL, ForeL, UpR, ForeR;
        /// <summary>Its tail lifted (metres), and its body curled round to its left (radians a ring).</summary>
        public float Tail, Curl;
        /// <summary>Rolled over onto its left side (radians), and its legs folded in (0..1).</summary>
        public float Roll, Fold;

        public const int Count = 18;
        public const int Head = 4, Plates = 8, Claws = 10, Hind = 14, Over = 16;

        public static MawPose Between(in MawPose a, in MawPose b, float t)
        {
            var c = a;
            var to = MemoryMarshal.CreateReadOnlySpan(ref MemoryMarshal.GetReference(MemoryMarshal.CreateReadOnlySpan(in b.Lunge, Count)), Count);
            var x = MemoryMarshal.CreateSpan(ref c.Lunge, Count);
            for (int k = 0; k < Count; k++) x[k] += (to[k] - x[k]) * t;
            return c;
        }
    }

    /// <summary>A rockmaw as drawn: its body on the ground and all that carries over from frame to frame.</summary>
    private sealed class MawState
    {
        /// <summary>The joints between its rings, neck to tail, in the world; what they were off by when it last changed what it does; and which way each ring points.</summary>
        public Vector3[] P = Array.Empty<Vector3>(), Slip = Array.Empty<Vector3>();
        public float[] Way = Array.Empty<float>();
        public MawPose At, Vel;
        public float Yaw, YawVel, Phase, Step, Spin, Grind, Deep, Pace;
        public int Mode, Blow = -1;
        public bool Slammed, Roared;
        /// <summary>Its hole, while it digs.</summary>
        public Vector3 Hole;
        public float Down;
    }

    // Counted for scripted tests: rockmaws drawn in their pieces in the last frame and the most in one, frames of one
    // crawling, under the turf, reeling; and each hole dug, burst, flop, blow, slam, roar and death once.
    private int _mawsNow, _maws, _mawCrawls, _mawCrests, _mawReels, _mawDigs, _mawBursts, _mawFlops, _mawBites, _mawSlams, _mawRoars, _mawFalls;

    /// <summary>For scripted tests: what the rockmaws drawn have done.</summary>
    public string DescribeMaws() =>
        $"maws={_maws} maw_crawls={_mawCrawls} maw_digs={_mawDigs} maw_crests={_mawCrests} maw_bursts={_mawBursts} maw_flops={_mawFlops} maw_reels={_mawReels} maw_bites={_mawBites} maw_slams={_mawSlams} maw_roars={_mawRoars} maw_falls={_mawFalls}";

    /// <summary>Whether <paramref name="model"/> is one that digs with a body of its own.</summary>
    public bool IsMaw(string model) => RigOf(model)?.Maw != null;

    private void BeginMaws()
    {
        _maws = Math.Max(_maws, _mawsNow);
        _mawsNow = 0;
        Grubs.Clear();
        Slams.Clear();
    }

    // ---- What it aims for ------------------------------------------------------------------------------------------

    /// <summary>How far (metres) ahead of the unit's middle its neck lies.</summary>
    private const float MawNeck = 0.3f;
    /// <summary>
    /// How far ahead of the unit's middle it digs its hole, the length of the bend over the lip, how much higher than it lies
    /// it goes over it, and how far short of the hole's mouth it is as its jaws first go in (metres).
    /// </summary>
    private const float HoleAhead = 0.72f, LipBend = 1.02f, LipLift = 0.14f, LipShort = 0.34f;
    /// <summary>How deep under where it lies it goes under the turf (metres): the rocks on its back just out of it.</summary>
    private const float TurfDeep = 0.6f;
    /// <summary>How long (seconds) it takes to be all out of the ground again: bursting, driven up, creeping out.</summary>
    private const float BurstSeconds = 1.25f, FlopSeconds = 1.1f, CreepSeconds = 1.5f;
    /// <summary>When in a burst it is at its highest, starts to fall and hits the ground.</summary>
    private const float BurstTop = 0.2f, BurstFalls = 0.44f, BurstLands = 0.72f;

    /// <summary>The three poses of blow <paramref name="n"/>: ready, wound up, landed.</summary>
    private static void Mauls(int n, bool finisher, out MawPose ready, out MawPose wound, out MawPose hit)
    {
        float side = (n / 3 & 1) == 0 ? 1f : -1f;
        ready = new MawPose { Lunge = -0.12f, Rear = 0.3f, Nose = 0.02f, Jaw = 0.42f, Flare = 0.22f };
        if (finisher)
        {
            // Up on its hind rings with both claws over it, and all of it brought down.
            wound = new MawPose { Lunge = -0.34f, Rear = 1.2f, Nose = 0.35f, Jaw = 1f, Flare = 1f, UpL = 1f, UpR = 1f, ForeL = -0.05f, ForeR = -0.05f, Tail = 0.06f, Swell = 0.06f };
            hit = new MawPose { Lunge = 0.24f, Rear = -0.14f, Nose = -0.42f, Jaw = 0.12f, Flare = 0.15f, ForeL = 0.24f, ForeR = 0.24f, Tail = 0.2f };
            return;
        }
        switch (((n % 3) + 3) % 3)
        {
            case 0:
                // From above: reared, jaws open like a flower, and shut on it.
                wound = new MawPose { Lunge = -0.28f, Rear = 0.85f, Nose = 0.3f, Jaw = 1f, Flare = 0.6f, UpL = 0.35f, UpR = 0.35f, Swell = 0.04f };
                hit = new MawPose { Lunge = 0.2f, Rear = -0.06f, Nose = -0.3f, Jaw = 0.1f, Flare = 0.1f, ForeL = 0.12f, ForeR = 0.12f, Tail = 0.08f };
                return;
            case 1:
                // From the side: its front swung out, and across.
                wound = new MawPose { Lunge = -0.2f, Rear = 0.38f, Sway = 0.85f * side, Look = 0.3f * side, Cock = 0.5f * side, Jaw = 1f, Flare = 0.45f, UpL = side > 0 ? 0.3f : 0f, UpR = side > 0 ? 0f : 0.3f };
                hit = new MawPose { Lunge = 0.2f, Rear = 0.05f, Sway = -0.4f * side, Look = -0.3f * side, Cock = -0.6f * side, Jaw = 0.1f, Flare = 0.1f, Curl = -0.12f * side };
                return;
            default:
                // Its claws, one after the other in one tearing pull, its mouth open over them.
                wound = new MawPose { Lunge = -0.14f, Rear = 0.98f, Nose = -0.1f, Jaw = 0.7f, Flare = 0.7f, UpL = side > 0 ? 1f : 0.7f, UpR = side > 0 ? 0.7f : 1f, Sway = 0.22f * side };
                hit = new MawPose { Lunge = 0.16f, Rear = 0.18f, Nose = -0.05f, Jaw = 0.85f, Flare = 0.3f, ForeL = side > 0 ? 0.3f : 0.14f, ForeR = side > 0 ? 0.14f : 0.3f, Sway = -0.3f * side };
                return;
        }
    }

    /// <summary>Where a rockmaw is in its next blow or the last (<see cref="Motion.Until"/>, <see cref="Motion.Since"/>).</summary>
    private static MawPose Mauling(in Motion m, float time, int id, out bool snap)
    {
        float period = Math.Max(0.4f, m.Period), wind = Math.Min(0.62f, 0.45f * period), follow = Math.Min(0.85f, 0.5f * period);
        const float Lead = 0.09f, Hold = 0.12f;
        snap = false;
        MawPose ready, wound, hit;
        if (m.Since < follow && (m.Since < Hold || m.Until > wind))
        {
            bool finisher = m.Blow == m.Finisher, claws = !finisher && ((m.Blow + id) % 3 + 3) % 3 == 2;
            Mauls(m.Blow + id, finisher, out ready, out wound, out hit);
            snap = m.Since < Hold;
            // It has hold of it: it worries it from side to side, grinding, and drags it back.
            float hold = Ease(Seg(m.Since, 0.05f, 0.14f)) * (1f - Ease(Seg(m.Since, follow * 0.6f, follow)));
            if (!claws)
            {
                float worry = MathF.Sin(m.Since * (finisher ? 27f : 31f)) * hold * (finisher ? 1.3f : 1f);
                hit.Look += 0.24f * worry;
                hit.Cock += 0.3f * worry;
                hit.Sway += 0.12f * worry;
                hit.Jaw += 0.1f * MathF.Abs(worry);
                hit.Lunge -= 0.16f * Seg(m.Since, 0.08f, follow * 0.7f);
            }
            return MawPose.Between(hit, ready, Ease(Seg(m.Since, follow * 0.55f, follow)));
        }
        int next = m.Blow + 1;
        Mauls(next + id, next == m.Finisher, out ready, out wound, out hit);
        // Ready: weaving, its jaws working.
        ready.Sway += 0.16f * MathF.Sin(time * 2.1f + id);
        ready.Look += 0.14f * MathF.Sin(time * 2.7f + id * 1.7f);
        ready.Rear += 0.06f * MathF.Sin(time * 3.3f + id);
        ready.Jaw += 0.14f * MathF.Sin(time * 5.5f + id);
        if (m.Until <= 0f) return MawPose.Between(ready, wound, 0.55f);
        if (m.Until <= Lead)
        {
            snap = true;
            hit.Jaw = Math.Max(hit.Jaw, 0.95f * Seg(m.Until, 0f, Lead)); // they shut on it as they get there
            return hit;
        }
        return m.Until <= wind ? MawPose.Between(ready, wound, Ease(Seg(wind - m.Until, 0f, (wind - Lead) * 0.8f))) : ready;
    }

    private static MawPose AimMaw(in Motion m, MawState s, float time, int id, out bool snap)
    {
        var j = default(MawPose);
        snap = false;
        float go = Math.Clamp(m.Stride, 0f, 1f), still = 1f - go, side = FallsTo(id);
        float breath = MathF.Sin(time * 1.5f + id * 1.3f);
        // Crawling: its head swinging a little from claw to claw, chewing as it comes.
        j.Rear = 0.05f + go * (0.05f + 0.05f * MathF.Sin(2f * s.Phase + 0.6f));
        j.Sway = go * 0.1f * MathF.Sin(s.Phase);
        j.Look = go * 0.09f * MathF.Sin(s.Phase - 0.7f);
        j.Cock = go * 0.08f * MathF.Sin(s.Phase + 0.4f);
        j.Lunge = go * 0.03f * MathF.Sin(2f * s.Phase);
        j.Jaw = 0.1f + go * (0.12f + 0.08f * MathF.Sin(2f * s.Phase + 1.5f));
        j.Flare = go * 0.06f;
        // Standing: it breathes, and tastes the ground and the air by turns; now and then it shakes the dirt off its plates.
        j.Swell = 0.022f * breath * still;
        if (still > 0f)
        {
            float every = 11f, into = (time + Chance(id, 3) * every) % every;
            float down = Ease(Seg(into, 1f, 1.8f)) * (1f - Ease(Seg(into, 4.2f, 5f))), up = Ease(Seg(into, 5.4f, 6.2f)) * (1f - Ease(Seg(into, 8.4f, 9.2f)));
            float seek = MathF.Sin(time * 0.9f + id) + 0.5f * MathF.Sin(time * 2.1f + id * 1.7f);
            j.Rear += still * (-0.1f * down + 0.62f * up);
            j.Nose += still * (-0.3f * down + 0.12f * up + 0.05f * breath);
            j.Sway += still * 0.26f * seek * (0.35f + 0.65f * Math.Max(down, up));
            j.Look += still * 0.2f * MathF.Sin(time * 1.3f + id * 0.7f);
            j.Jaw += still * (0.05f * breath + 0.3f * up * (0.5f + 0.5f * MathF.Sin(time * 4f)) + 0.16f * down * MathF.Abs(MathF.Sin(time * 6f)));
            j.UpL += still * 0.1f * up;
            float shake = Seg(into, 9.6f, 9.8f) * (1f - Seg(into, 10.3f, 10.6f));
            j.Flare += still * shake * (0.35f + 0.3f * MathF.Sin(time * 33f));
            j.Cock += still * shake * 0.22f * MathF.Sin(time * 27f);
            j.Curl += still * 0.05f * MathF.Sin(time * 0.5f + id * 2.1f);
        }
        if (m.Fight > 0f) j = MawPose.Between(j, Mauling(in m, time, id, out snap), Math.Clamp(m.Fight, 0f, 1f));
        if (m.Dazed)
        {
            // Reeling: its head going round loose on its neck, its jaws hanging, one claw pawing at nothing.
            var d = new MawPose
            {
                Rear = 0.42f + 0.16f * MathF.Sin(time * 2.6f + id), Sway = 0.5f * MathF.Sin(time * 1.9f + id), Nose = -0.35f + 0.2f * MathF.Sin(time * 2.6f + id + 1.2f),
                Look = 0.3f * MathF.Sin(time * 1.9f + id - 0.9f), Cock = 0.55f * MathF.Sin(time * 1.9f + id + 1.4f), Jaw = 0.62f + 0.12f * MathF.Sin(time * 3.1f + id),
                Flare = 0.35f + 0.12f * MathF.Sin(time * 4.3f + id), UpL = 0.18f + 0.18f * MathF.Sin(time * 2.3f + id), Curl = 0.14f * MathF.Sin(time * 1.1f + id), Tail = 0.05f,
            };
            j = d;
        }
        if (m.Flinch > 0f)
        {
            // Struck: it draws itself in and its plates come up all along it.
            float f = m.Flinch;
            j.Lunge += 0.12f * f * m.FlinchZ - 0.05f * f;
            j.Sway += 0.32f * f * m.FlinchX;
            j.Cock -= 0.3f * f * m.FlinchX;
            j.Rear += 0.22f * f;
            j.Nose += 0.2f * f;
            j.Jaw += 0.5f * f;
            j.Flare += 0.8f * f;
            j.Tail += 0.08f * f;
        }
        if (m.Flourish > 0f && !m.Dazed)
        {
            // Over what it has killed: up as high as it goes, its mouth wide open at the sky, every plate on end and shaking.
            float f = Ease(Math.Clamp(m.Flourish * 1.4f, 0f, 1f));
            var roar = new MawPose
            {
                Lunge = -0.16f, Rear = 1.12f + 0.03f * MathF.Sin(time * 31f), Nose = 0.32f, Jaw = 1f + 0.05f * MathF.Sin(time * 43f), Flare = 0.95f + 0.12f * MathF.Sin(time * 37f),
                UpL = 0.8f, UpR = 0.8f, ForeL = -0.05f, ForeR = -0.05f, Sway = 0.14f * MathF.Sin(time * 3f), Tail = 0.1f, Swell = 0.05f,
            };
            j = MawPose.Between(j, roar, f);
        }
        if (m.Death is { } death)
        {
            float t = Math.Max(0f, death.Seconds);
            if (m.Asleep)
                return new MawPose { Rear = -0.05f, Sway = 0.5f * side, Look = 0.3f * side, Curl = 0.42f * side, Jaw = 0.02f, Swell = 0.03f * breath, Fold = 0.6f, Nose = -0.1f };
            // Struck down: it is thrown back, lashes about with its jaws wide, comes down, rolls over and curls up.
            float lash = Seg(t, 0.06f, 0.2f) * (1f - Ease(Seg(t, 0.75f, 1.1f))), over = Ease(Seg(t, 0.8f, 1.35f)), last = Seg(t, 2.1f, 2.2f) * (1f - Seg(t, 2.35f, 2.7f));
            return new MawPose
            {
                Lunge = -0.1f * lash, Rear = (t < 0.8f ? 0.55f + 0.5f * lash : 0.35f * lash) * (1f - over), Nose = 0.45f * lash - 0.12f * over + 0.1f * last,
                Sway = side * (0.85f * lash * MathF.Sin(t * 12f) + 0.75f * over), Look = side * (0.5f * lash * MathF.Sin(t * 12f - 0.8f) + 0.25f * over),
                Cock = 0.7f * lash * MathF.Sin(t * 9f), Jaw = (1f - over) * (t < 0.06f ? 0.5f : 1f) + over * (0.42f + 0.25f * last),
                Flare = lash * (0.8f + 0.2f * MathF.Sin(t * 40f)) + 0.12f * over, UpL = lash * (0.55f + 0.45f * MathF.Sin(t * 14f)), UpR = lash * (0.55f - 0.45f * MathF.Sin(t * 14f)),
                Tail = 0.3f * lash * MathF.Abs(MathF.Sin(t * 8f)), Curl = side * (0.35f * lash * MathF.Sin(t * 10f) + 0.4f * over), Roll = 2.5f * side * over, Fold = over * (1f - 0.35f * last),
            };
        }
        return j;
    }

    /// <summary>Steps each number of a rockmaw's pose on its spring: quick for a blow, loose in the head and the plates.</summary>
    private static void FollowMaw(MawState s, in MawPose want, bool snap, float dt)
    {
        var to = want;
        var at = MemoryMarshal.CreateSpan(ref s.At.Lunge, MawPose.Count);
        var vel = MemoryMarshal.CreateSpan(ref s.Vel.Lunge, MawPose.Count);
        var aim = MemoryMarshal.CreateSpan(ref to.Lunge, MawPose.Count);
        for (int k = 0; k < MawPose.Count; k++)
        {
            (float omega, float damp) = k < MawPose.Head ? (snap ? 32f : 14f, snap ? 0.72f : 0.82f) : k < MawPose.Plates ? (snap ? 36f : 18f, snap ? 0.6f : 0.62f)
                : k < MawPose.Claws ? (21f, 0.36f) : k < MawPose.Hind ? (snap ? 34f : 19f, 0.75f) : k < MawPose.Over ? (9f, 0.6f) : (9f, 0.72f);
            Spring(ref at[k], ref vel[k], aim[k], omega, damp, dt);
        }
    }

    // ---- Its body ----------------------------------------------------------------------------------------------------

    /// <summary>How high (metres) the one being drawn stands: the ground its body lies on is looked for from there, not from wherever a joint of it is.</summary>
    private float _mawStands;

    /// <summary>The ground under <paramref name="p"/> as high as it is drawn (metres).</summary>
    private float GroundAt(Vector3 p) => Ground?.Invoke(p with { Y = _mawStands }) ?? _mawStands;

    /// <summary>
    /// Where the ground falls or rises more steeply than its body bends (the edge of a crater, a wall), it keeps its length
    /// all the same: each joint out from the hip is drawn in to the one before it.
    /// </summary>
    private static void KeepLength(MawParts c, Span<Vector3> p)
    {
        void Draw(Span<Vector3> q, int i, int to)
        {
            var d = q[i] - q[to];
            float far = d.Length();
            if (far > 1.22f * c.Link) q[i] = q[to] + d * (1.22f * c.Link / far);
        }
        for (int i = MawHip - 1; i >= 0; i--) Draw(p, i, i + 1);
        for (int i = MawHip + 1; i < p.Length; i++) Draw(p, i, i - 1);
    }

    private void AddMaw(Rig rig, MawParts c, Level level, Vector3 pos, float yaw, Color team, in Motion m, float time, int id)
    {
        if (!_puppets.TryGetValue(id, out var puppet)) _puppets[id] = puppet = new Puppet { Frame = -10 };
        bool fresh = puppet.Frame != _frameNo - 1 || puppet.Rig != rig || puppet.Maw == null, again = puppet.Frame == _frameNo;
        var s = puppet.Maw ??= new MawState { P = new Vector3[c.Rings + 1], Slip = new Vector3[c.Rings + 1], Way = new float[c.Rings], Phase = Chance(id, 5) * MathF.Tau };
        puppet.Rig = rig;
        _mawStands = pos.Y;
        if (!again) StepMaw(c, s, pos, yaw, in m, time, id, fresh, _delta);
        puppet.Frame = _frameNo;
        PlaceMaw(c, s, puppet, level, pos, team, in m, time, id);
    }

    /// <summary>What it is at with the ground: 0 nothing, 1 digging in, 2 under it, 3 coming up, 4 dead.</summary>
    private static int MawMode(in Motion m) => m.Death != null && !m.Asleep ? 4 : m.Under ? 2 : m.Dig > 0f ? 1 : m.Rose != Emerge.None && m.Up < Risen(m.Rose) ? 3 : 0;

    private static float Risen(Emerge how) => how switch { Emerge.Burst => BurstSeconds, Emerge.Driven => FlopSeconds, _ => CreepSeconds };

    private void StepMaw(MawParts c, MawState s, Vector3 pos, float yaw, in Motion m, float time, int id, bool fresh, float dt)
    {
        int n = c.Rings, mode = MawMode(in m);
        float go = Math.Clamp(m.Stride, 0f, 1f);
        _mawsNow++;
        // Its claws take the strides its speed needs; turning on the spot it steps round.
        float turning = fresh ? 0f : MathF.Abs(Mathf.Wrap(yaw - s.Yaw, -MathF.PI, MathF.PI));
        s.Phase = Mathf.PosMod(s.Phase + (m.Speed * dt + 0.03f * Math.Min(turning, 0.3f)) / ClawCycle * MathF.Tau, MathF.Tau);
        s.Step = Mathf.PosMod(s.Step + (m.Speed * dt + 0.03f * Math.Min(turning, 0.3f)) / LegCycle * MathF.Tau, MathF.Tau);

        var want = AimMaw(in m, s, time, id, out bool snap);
        if (fresh)
        {
            (s.At, s.Vel, s.Yaw, s.YawVel, s.Mode, s.Blow) = (want, default, yaw, 0f, mode, m.Blow);
            LayOut(c, s, pos, yaw);
            s.Deep = mode == 2 ? TurfDeep : 1.6f;
        }
        else
        {
            float to = s.Yaw + Mathf.Wrap(yaw - s.Yaw, -MathF.PI, MathF.PI);
            Spring(ref s.Yaw, ref s.YawVel, to, snap ? 26f : 13f, 0.9f, dt);
            FollowMaw(s, in want, snap, dt);
        }
        if (mode != s.Mode)
        {
            if (mode == 2 || s.Mode == 2)
            {
                // Where it went into the ground and where it goes along it have nothing to do with each other: nobody sees it get from the one to the other.
                (s.Yaw, s.YawVel, s.Deep) = (yaw, 0f, 1.6f);
                LayOut(c, s, pos, yaw);
                Array.Clear(s.Slip);
            }
            if (mode == 1) (_mawDigs, s.Down) = (_mawDigs + 1, -LipShort);
            if (mode == 3)
            {
                if (m.Rose == Emerge.Burst) _mawBursts++;
                else _mawFlops++;
                (s.At, s.Vel, s.Slammed) = (want, default, false);
            }
            if (mode == 4) _mawFalls++;
        }

        // The front of it, from the third ring forward, as its pose has it.
        Span<Vector3> p = stackalloc Vector3[n + 1];
        Span<float> way = stackalloc float[n];
        s.P.CopyTo(p);
        s.Way.CopyTo(way);
        float off = pos.Y - GroundAt(pos); // a body sinking into the ground sinks whole
        Forward(c, s, pos, off, p, way);
        s.Pace = m.Speed;
        float w = 0f;
        if (mode == 1) DigIn(c, s, pos, in m, p, way, dt, out w);
        else if (mode == 3) Erupt(c, s, pos, off, in m, p, way);
        Behind(c, s, pos, off, in m, mode, w, p, way, time, dt);

        // Under the turf its whole length rides just below, rising and dipping as it goes.
        if (mode == 2)
        {
            s.Deep += (TurfDeep - s.Deep) * (1f - MathF.Exp(-1.6f * dt));
            for (int i = 0; i <= n; i++) p[i].Y -= s.Deep + 0.07f * MathF.Sin(time * 4.2f - i * 0.95f + id) - 0.045f;
            _mawCrests++;
        }

        // Whatever it did last it goes on from: the difference dies away.
        float keep = MathF.Exp(-9f * dt);
        for (int i = 0; i <= n; i++)
        {
            if (!fresh && mode != s.Mode && mode != 2 && s.Mode != 2 && mode != 3) s.Slip[i] = s.P[i] - p[i];
            else s.Slip[i] = fresh ? Vector3.Zero : s.Slip[i] * keep;
            s.P[i] = p[i] + s.Slip[i];
        }
        KeepLength(c, s.P);
        for (int i = 0; i < n; i++)
        {
            var d = s.P[i] - s.P[i + 1];
            s.Way[i] = d.X * d.X + d.Z * d.Z > 0.0016f ? MathF.Atan2(d.X, d.Z) : way[i];
        }
        s.Mode = mode;

        // Its teeth: going round whenever its mouth is open, and flat out when it digs or has hold of something.
        float grind = mode is 1 or 2 ? 15f : mode == 3 && m.Up < 0.8f ? 20f : mode == 4 ? Math.Max(0f, 9f - 6f * (m.Death?.Seconds ?? 0f)) : 0.6f + 9f * Math.Clamp(s.At.Jaw, 0f, 1f) * Math.Max(m.Fight, m.Flourish) + 2.5f * s.At.Jaw;
        s.Grind += (grind - s.Grind) * (1f - MathF.Exp(-7f * dt));
        s.Spin = Mathf.PosMod(s.Spin + s.Grind * dt, MathF.Tau);

        if (mode == 0)
        {
            if (m.Dazed) _mawReels++;
            else if (go > 0.5f && m.Speed > 0.05f) _mawCrawls++;
            if (m.Blow != s.Blow && m.Since < 0.3f) _mawBites++;
            bool roar = m.Flourish > 0.5f;
            if (roar && !s.Roared) _mawRoars++;
            s.Roared = roar;
        }
        s.Blow = m.Blow;
    }

    /// <summary>Lays its body out straight behind <paramref name="pos"/>.</summary>
    private void LayOut(MawParts c, MawState s, Vector3 pos, float yaw)
    {
        var ahead = new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw));
        for (int i = 0; i <= c.Rings; i++)
        {
            var at = pos + ahead * (MawNeck - i * c.Link);
            s.P[i] = at with { Y = GroundAt(at) + c.High[i] };
            if (i < c.Rings) s.Way[i] = yaw;
        }
    }

    /// <summary>The joint its front turns on: the rings ahead of it are lifted and turned by its pose, those behind dragged after.</summary>
    private const int MawHip = 3;

    /// <summary>Places the joints from the hip forward as the pose has them.</summary>
    private void Forward(MawParts c, MawState s, Vector3 pos, float off, Span<Vector3> p, Span<float> way)
    {
        ref readonly var j = ref s.At;
        var ahead = new Vector3(MathF.Sin(s.Yaw), 0f, MathF.Cos(s.Yaw));
        var hip = pos + ahead * (MawNeck - MawHip * c.Link + j.Lunge);
        p[MawHip] = hip with { Y = GroundAt(hip) + off + c.High[MawHip] + j.Lift };
        ReadOnlySpan<float> rears = stackalloc float[] { 1f, 0.62f, 0.26f }, sways = stackalloc float[] { 1f, 0.6f, 0.22f };
        for (int i = MawHip - 1; i >= 0; i--)
        {
            float to = s.Yaw + j.Sway * sways[i], length = c.Link * Squeeze(s, i);
            var flat = p[i + 1] + new Vector3(MathF.Sin(to), 0f, MathF.Cos(to)) * length;
            float slope = MathF.Asin(Math.Clamp((GroundAt(flat) + off + c.High[i] - (p[i + 1].Y - (i + 1 == MawHip ? j.Lift : 0f))) / length, -0.85f, 0.85f));
            // Reared, it is the one behind it that says how it stands, not the ground.
            float up = Mix(slope, 0f, Math.Clamp(j.Rear * 1.4f, 0f, 1f)) + j.Rear * rears[i], flatly = MathF.Cos(up) * length;
            p[i] = p[i + 1] + new Vector3(MathF.Sin(to) * flatly, MathF.Sin(up) * length, MathF.Cos(to) * flatly);
            way[i] = to;
        }
    }

    /// <summary>How long ring <paramref name="i"/> is drawn out just now: a squeeze runs back along it as it crawls.</summary>
    private static float Squeeze(MawState s, int i) => 1f + 0.13f * Math.Clamp(s.Pace, 0f, 1f) * MathF.Sin(2f * s.Phase - i * 1.05f);

    /// <summary>Drags the joints behind the hip after the ones ahead of them; those already gone down its hole (<paramref name="gone"/>) are where that takes them.</summary>
    private void Behind(MawParts c, MawState s, Vector3 pos, float off, in Motion m, int mode, float gone, Span<Vector3> p, Span<float> way, float time, float dt)
    {
        ref readonly var j = ref s.At;
        float most = 0.62f;
        for (int i = MawHip + 1; i <= c.Rings; i++)
        {
            if (mode == 3) break; // it is coming out of the ground: see Erupt
            if (mode == 1 && gone > 0f && HoleRun(c, s, i) < LipBend) continue;
            // Towards where it was, no further round than it bends.
            float ahead = way[i - 2], to;
            if (MathF.Abs(j.Curl) > 0.06f && (mode == 4 || m.Asleep || m.Speed < 0.1f))
            {
                float round = ahead - j.Curl, was = way[i - 1];
                to = was + Mathf.Wrap(round - was, -MathF.PI, MathF.PI) * (1f - MathF.Exp(-(mode == 4 ? 7f : 3f) * dt));
            }
            else
            {
                var d = p[i - 1] - s.P[i];
                to = d.X * d.X + d.Z * d.Z > 1e-5f ? MathF.Atan2(d.X, d.Z) : ahead;
            }
            to = ahead + Math.Clamp(Mathf.Wrap(to - ahead, -MathF.PI, MathF.PI), -most, most);
            float length = c.Link * Squeeze(s, i - 1);
            var at = p[i - 1] - new Vector3(MathF.Sin(to), 0f, MathF.Cos(to)) * length;
            float hind = (i - MawHip) / (float)(c.Rings - MawHip);
            p[i] = at with { Y = GroundAt(at) + off + c.High[i] + j.Tail * hind * hind };
            way[i - 1] = to;
        }
    }

    // ---- Into the ground -----------------------------------------------------------------------------------------------

    /// <summary>When in digging in (0..1) its head goes down, and when its tail is gone.</summary>
    private const float DigStrikes = 0.17f, DigTakes = 0.23f, DigGone = 0.96f;

    /// <summary>How far (metres, along its body) joint <paramref name="i"/> still is from the mouth of its hole: under 0 it is down it.</summary>
    private static float HoleRun(MawParts c, MawState s, int i) => c.Head * 0.82f + i * c.Link - s.Down;

    /// <summary>Digging in: reared and struck down, then drawn over the lip and down, a heave at a time.</summary>
    private void DigIn(MawParts c, MawState s, Vector3 pos, in Motion m, Span<Vector3> p, Span<float> way, float dt, out float w)
    {
        float dig = m.Dig;
        var ahead = new Vector3(MathF.Sin(s.Yaw), 0f, MathF.Cos(s.Yaw));
        var hole = pos + ahead * HoleAhead;
        hole.Y = GroundAt(hole);
        s.Hole = hole;
        w = Ease(Seg(dig, DigStrikes, DigTakes));
        float was = s.Down, all = c.Rings * c.Link + 0.82f * c.Head + c.Tail - 0.08f;
        s.Down = Mix(-LipShort, all, Ratchet(Seg(dig, DigTakes - 0.02f, DigGone), 5));
        s.Pace = dt > 0f ? (s.Down - was) / dt : 0f;
        if (dig < DigTakes)
        {
            // Up, its mouth wide and its claws high, and down into the turf with all of it.
            float up = Ease(Seg(dig, 0f, DigStrikes * 0.72f)) * (1f - w);
            s.At.Rear = Mix(s.At.Rear, 1.15f, up);
            s.At.Nose = Mix(s.At.Nose, 0.15f, up);
            s.At.Jaw = Mix(s.At.Jaw, 1f, Math.Max(up, w));
            s.At.Flare = Mix(s.At.Flare, 0.5f, up);
            s.At.UpL = s.At.UpR = Mix(s.At.UpL, 0.9f, up);
            s.At.Lunge = Mix(s.At.Lunge, -0.2f, up);
            Forward(c, s, pos, 0f, p, way);
            if (dig > DigStrikes && !s.Slammed)
            {
                s.Slammed = true;
                Slams.Add((hole, 0.5f));
            }
            if (dig < DigStrikes) s.Slammed = false;
        }
        if (w <= 0f) return;
        for (int i = 0; i <= c.Rings; i++)
        {
            float u = HoleRun(c, s, i);
            Vector3 at;
            if (u < LipBend) at = HolePath(c, s, i, u, hole, ahead);
            else if (i > MawHip) break; // dragged after the rest: see Behind
            else
            {
                at = i > 0 ? p[i - 1] - ahead * c.Link : hole - ahead * u;
                at.Y = GroundAt(at) + c.High[i];
            }
            p[i] = i <= MawHip ? p[i].Lerp(at, w) : at;
            if (i > 0) way[i - 1] = s.Yaw;
        }
        // Its claws scrabbling at the edge, one and then the other, its plates laid flat to go through.
        float t = dig * m.DigFor * 9.5f;
        s.At.UpL = Mix(s.At.UpL, 0.32f + 0.3f * MathF.Sin(t), w);
        s.At.ForeL = Mix(s.At.ForeL, 0.12f + 0.16f * MathF.Cos(t), w);
        s.At.UpR = Mix(s.At.UpR, 0.32f - 0.3f * MathF.Sin(t), w);
        s.At.ForeR = Mix(s.At.ForeR, 0.12f - 0.16f * MathF.Cos(t), w);
        s.At.Flare = Mix(s.At.Flare, 0.1f + 0.16f * MathF.Sin(t * 0.7f), w);
        s.At.Cock = Mix(s.At.Cock, 0.3f * MathF.Sin(t * 0.5f), w);
        s.At.Rear = s.At.Sway = s.At.Nose = s.At.Look = 0f;
        s.At.Tail = Mix(s.At.Tail, 0.16f + 0.1f * MathF.Sin(t * 0.8f), w);
    }

    /// <summary>Where a joint <paramref name="u"/> metres short of its hole lies: over the lip and straight down.</summary>
    private static Vector3 HolePath(MawParts c, MawState s, int i, float u, Vector3 hole, Vector3 ahead)
    {
        const float Round = LipBend / (MathF.PI / 2f);
        float top = c.High[Math.Min(i, 3)] + LipLift;
        if (u <= 0f) return hole + new Vector3(0f, top - Round + u, 0f);
        float over = Math.Clamp(1f - u / LipBend, 0f, 1f), a = over * MathF.PI / 2f; // 0 lying along the ground, a quarter turn pointing down
        return hole + ahead * (-(1f - MathF.Sin(a)) * Round) + new Vector3(0f, c.High[Math.Min(i, 3)] + LipLift * Ease(Math.Min(1f, 2f * over)) - (1f - MathF.Cos(a)) * Round, 0f);
    }

    // ---- And out of it -------------------------------------------------------------------------------------------------

    /// <summary>Coming up: the joints as its burst (or its flop) has them, all of them at once.</summary>
    private void Erupt(MawParts c, MawState s, Vector3 pos, float off, in Motion m, Span<Vector3> p, Span<float> way)
    {
        float t = m.Up, lie = c.High[MawHip], x, y;
        bool burst = m.Rose == Emerge.Burst;
        Span<float> up = stackalloc float[c.Rings];
        if (burst)
        {
            float rise = 1f - MathF.Pow(1f - Seg(t, 0f, BurstTop), 2.4f), fall = Seg(t, BurstFalls, BurstLands);
            x = Mix(-0.12f, MawNeck - MawHip * c.Link, Ease(Seg(t, 0.3f, BurstLands)));
            y = Mix(Mix(-1.75f, 0.42f, rise) + 0.07f * MathF.Sin(Seg(t, BurstTop, BurstFalls) * MathF.PI), lie, fall * fall);
            for (int i = 0; i < c.Rings; i++)
            {
                float lag = i < MawHip ? (MawHip - 1 - i) * 0.03f : 0f;
                if (i < MawHip)
                {
                    float f = Seg(t - lag, BurstFalls - 0.07f, BurstLands);
                    float bounce = t - lag > BurstLands ? 0.16f * MathF.Exp(-7f * (t - lag - BurstLands)) * MathF.Sin(15f * (t - lag - BurstLands)) : 0f;
                    up[i] = Mix(1.62f, -0.08f, f * f * (1.6f - 0.6f * f)) * (t - lag > BurstLands ? MathF.Exp(-8f * (t - lag - BurstLands)) : 1f) + bounce;
                }
                else
                {
                    // The hind part of it, still in the ground, comes out after: torn up through the turf, over, and down.
                    float r = Seg(t - (i - MawHip) * 0.045f, BurstLands - 0.16f, BurstLands + 0.24f), k = i - MawHip + 1;
                    float down = Seg(t - (i - MawHip) * 0.03f, BurstLands + 0.24f, BurstSeconds - 0.04f);
                    up[i] = Mix(1.5f, -0.2f * k, Ease(r)) * (1f - down * down);
                }
            }
            float turn = 1f - Seg(t, 0.02f, 0.4f);
            s.At.Roll = -MathF.Tau * 0.9f * turn * turn * FallsTo(0);
            float open = Seg(t, 0.04f, 0.16f), shut = Seg(t, BurstLands - 0.05f, BurstLands + 0.02f);
            s.At.Jaw = Mix(Mix(0.05f, 1.08f, Ease(open)), 0.08f, shut) + 0.6f * Seg(t, BurstLands + 0.12f, BurstLands + 0.3f) * (1f - Seg(t, 1f, BurstSeconds));
            s.At.Flare = Ease(Seg(t, 0.12f, 0.3f)) * (1f - 0.9f * Seg(t, BurstLands - 0.1f, BurstLands)) + 0.5f * MathF.Exp(-6f * MathF.Abs(t - BurstLands - 0.06f)) * (t > BurstLands ? 1f : 0f);
            float claws = Ease(Seg(t, 0.06f, 0.24f)) * (1f - Ease(Seg(t, BurstFalls + 0.12f, BurstLands)));
            (s.At.UpL, s.At.UpR) = (claws, claws);
            (s.At.ForeL, s.At.ForeR) = (0.12f * claws, 0.12f * claws);
            s.At.Nose = 0.12f * Seg(t, BurstTop, BurstFalls) * (1f - shut) - 0.3f * Seg(t, BurstFalls + 0.1f, BurstLands) * (1f - Seg(t, BurstLands, 1f));
            s.At.Swell = -0.08f * (1f - open);
            s.Pace = t < BurstTop ? 8f : 0f;
            if (!s.Slammed && t >= BurstLands)
            {
                s.Slammed = true;
                _mawSlams++;
                Slams.Add((pos + new Vector3(MathF.Sin(s.Yaw), 0f, MathF.Cos(s.Yaw)) * 0.45f, 1f));
            }
        }
        else
        {
            // Pushed up through the turf, and out onto its belly: limp if it was driven, feeling its way if it was not.
            bool driven = m.Rose == Emerge.Driven;
            float all = driven ? FlopSeconds : CreepSeconds, lands = 0.62f * all;
            float rise = Ease(Seg(t, 0f, 0.45f * all)), fall = Seg(t, 0.42f * all, lands);
            x = MawNeck - MawHip * c.Link;
            y = Mix(-1.1f, lie, rise);
            for (int i = 0; i < c.Rings; i++)
            {
                float lag = MathF.Abs(i - MawHip + 1) * 0.03f;
                float f = i < MawHip ? Seg(t - lag, 0.42f * all, lands) : Seg(t - (i - MawHip) * 0.05f, 0.5f * all, 0.92f * all);
                up[i] = i < MawHip ? Mix(1.05f, 0f, driven ? f * f : Ease(f)) : Mix(0.95f, 0f, Ease(f)) - 0.12f * MathF.Sin(f * MathF.PI);
            }
            s.At.Jaw = Mix(driven ? 0.8f : 0.3f, s.At.Jaw, Seg(t, lands, all));
            s.At.Roll = driven ? 0.35f * MathF.Sin(t * 9f) * (1f - Seg(t, 0f, all)) : 0f;
            s.Pace = t < 0.45f * all ? 2.4f : 0f;
            if (driven && !s.Slammed && fall >= 1f)
            {
                s.Slammed = true;
                _mawSlams++;
                Slams.Add((pos + new Vector3(MathF.Sin(s.Yaw), 0f, MathF.Cos(s.Yaw)) * 0.45f, 0.45f));
            }
        }
        s.Vel = default;
        (s.At.Rear, s.At.Sway, s.At.Look, s.At.Cock, s.At.Lunge) = (0f, 0f, 0f, 0f, 0f);
        var ahead = new Vector3(MathF.Sin(s.Yaw), 0f, MathF.Cos(s.Yaw));
        var hip = pos + ahead * x;
        s.Hole = hip with { Y = GroundAt(hip) };
        p[MawHip] = hip with { Y = s.Hole.Y + off + y };
        for (int i = MawHip - 1; i >= 0; i--)
        {
            p[i] = p[i + 1] + ahead * (MathF.Cos(up[i]) * c.Link) + Vector3.Up * (MathF.Sin(up[i]) * c.Link);
            Floor(c, p, i, off, t, m.Rose);
            way[i] = s.Yaw;
        }
        for (int i = MawHip + 1; i <= c.Rings; i++)
        {
            p[i] = p[i - 1] - ahead * (MathF.Cos(up[i - 1]) * c.Link) - Vector3.Up * (MathF.Sin(up[i - 1]) * c.Link);
            way[i - 1] = s.Yaw;
        }
        // As it comes to rest every joint finds the ground under it.
        float settle = Ease(Seg(t, Risen(m.Rose) * 0.72f, Risen(m.Rose)));
        for (int i = 0; i <= c.Rings; i++) p[i].Y = Mix(p[i].Y, GroundAt(p[i]) + off + c.High[i], settle);
    }

    /// <summary>What has fallen forward does not go through the ground.</summary>
    private void Floor(MawParts c, Span<Vector3> p, int i, float off, float t, Emerge rose)
    {
        if (t < (rose == Emerge.Burst ? BurstFalls : 0.4f)) return;
        p[i].Y = Math.Max(p[i].Y, GroundAt(p[i]) + off + c.High[i] * 0.92f);
    }

    // ---- Its pieces ----------------------------------------------------------------------------------------------------

    /// <summary>How far (metres) it goes to a full cycle of its claws, and of its stub legs; how much of one a foot is on the ground.</summary>
    private const float ClawCycle = 0.86f, LegCycle = 0.46f, OnGround = 0.62f;

    /// <summary>Where a foot is in its cycle <paramref name="phase"/> (radians): from +1 (reached ahead) back to -1 on the ground, and forward again; and how far it is lifted (0..1).</summary>
    private static (float Along, float Lift) FootAt(float phase)
    {
        float t = Mathf.PosMod(phase / MathF.Tau, 1f);
        if (t < OnGround) return (1f - 2f * t / OnGround, 0f);
        float u = (t - OnGround) / (1f - OnGround);
        return (-1f + 2f * Ease(u), MathF.Sin(u * MathF.PI));
    }

    private void PlaceMaw(MawParts c, MawState s, Puppet puppet, Level level, Vector3 pos, Color team, in Motion m, float time, int id)
    {
        int n = c.Rings, parts = c.Kind.Length;
        ref readonly var j = ref s.At;
        float go = Math.Clamp(m.Stride, 0f, 1f) * (s.Mode == 0 ? 1f : 0f);
        Span<M3> turn = stackalloc M3[parts];
        Span<Vector3> at = stackalloc Vector3[parts];
        Span<float> lean = stackalloc float[n];
        // Each ring, from its front joint back to the next, lying across level however it climbs, then rolled over.
        for (int i = 0; i < n; i++)
        {
            var d = s.P[i] - s.P[i + 1];
            float length = Math.Max(0.02f, d.Length()), way = s.Way[i];
            var f = d / length;
            var right = new Vector3(MathF.Cos(way), 0f, -MathF.Sin(way));
            right = (right - f * right.Dot(f)).Normalized();
            var up = f.Cross(right);
            lean[i] = MathF.Asin(Math.Clamp(f.Y, -1f, 1f));
            float roll = j.Roll;
            if (m.Death is { } dead && !m.Asleep) roll *= Ease(Seg(dead.Seconds, 0.75f + i * 0.05f, 1.2f + i * 0.05f)); // over from the head back
            float cr = MathF.Cos(roll), sr = MathF.Sin(roll);
            (right, up) = (right * cr + up * sr, up * cr - right * sr);
            // Drawn out it is thin, squeezed up it is fat.
            float stretch = length / c.Link, fat = (1f + j.Swell) * Math.Clamp(1f / MathF.Sqrt(stretch), 0.85f, 1.2f);
            turn[i] = M3.Cols(right * fat, up * fat, f * stretch);
            at[i] = s.P[i] + Vector3.Up * (0.07f * MathF.Pow(MathF.Sin(roll * 0.5f), 2f));
        }

        int foot = 0, claw = 0;
        var mouth = at[0];
        for (int k = n; k < parts; k++)
        {
            int above = c.Above[k];
            var onto = turn[above];
            var o = at[above] + onto.Of(c.Joint[k]);
            switch (c.Kind[k])
            {
                case MawBone.Plate:
                {
                    int i = above;
                    // Stood up when it bristles, rippling as it goes, and lifted by the ring behind when its back is hollow.
                    float hollow = i + 1 < n ? Math.Max(0f, lean[i] - lean[i + 1]) : 0f;
                    float ripple = go * 0.1f * (0.5f + 0.5f * MathF.Sin(2f * s.Phase - i * 1.05f)) + 0.05f * MathF.Max(0f, j.Flare) * MathF.Sin(time * 21f + i * 1.9f);
                    float flare = Math.Max(-0.05f, 0.72f * j.Flare + ripple + 0.55f * hollow);
                    var t = onto;
                    t.TurnX(flare);
                    (turn[k], at[k]) = (t, o);
                    break;
                }
                case MawBone.Head:
                {
                    var t = onto;
                    // It goes over the lip ahead of the ring it is on.
                    if (s.Mode == 1 && s.Down > -LipShort) t.TurnX(0.5f * Seg(HoleRun(c, s, 0), 0f, LipBend * 0.6f));
                    t.TurnY(j.Look);
                    t.TurnX(-j.Nose);
                    t.TurnZ(-j.Cock);
                    (turn[k], at[k]) = (t, o);
                    mouth = o + t.Of(0f, 0f, 0.32f);
                    puppet.Mouth = mouth;
                    break;
                }
                case MawBone.Jaw:
                case MawBone.Feeler:
                {
                    float a = c.Side[k];
                    // Its own frame on the lip: y out from the middle of the mouth, z ahead.
                    var t = onto.Times(M3.Cols(new Vector3(MathF.Sin(a), -MathF.Cos(a), 0f), new Vector3(MathF.Cos(a), MathF.Sin(a), 0f), new Vector3(0f, 0f, 1f)));
                    if (c.Kind[k] == MawBone.Jaw)
                    {
                        float open = j.Jaw + 0.03f * MathF.Sin(time * 3.1f + a * 2f + id);
                        t.TurnX(Mix(0.62f, -1.02f, Math.Clamp(open, 0f, 1.12f)));
                    }
                    else
                    {
                        float limp = m.Death != null ? 0.2f : 1f;
                        t.TurnX(-0.75f - 0.35f * j.Jaw + limp * 0.22f * MathF.Sin(time * 2.7f + a * 3f + id));
                        t.TurnY(limp * 0.3f * MathF.Sin(time * 1.9f + a * 5f + id * 1.3f));
                    }
                    (turn[k], at[k]) = (t, o);
                    break;
                }
                case MawBone.Teeth:
                {
                    var t = onto;
                    t.TurnZ(s.Spin * c.Side[k] * (c.Side[k] > 0f ? 1f : 1.3f));
                    (turn[k], at[k]) = (t, o);
                    break;
                }
                case MawBone.Tail:
                {
                    var t = onto;
                    t.TurnX(-0.5f * Math.Clamp(j.Tail * 2f, -0.4f, 1f));
                    t.TurnY(0.16f * MathF.Sin(time * 1.3f + id) * (m.Death != null ? 0f : 1f));
                    (turn[k], at[k]) = (t, at[above] + (s.P[n] - s.P[n - 1]));
                    break;
                }
                case MawBone.Leg:
                {
                    float side = c.Side[k];
                    var (along, lift) = FootAt(s.Step + (side > 0 ? 0f : MathF.PI) - (foot / 2) * 1.25f);
                    foot++;
                    float ground = GroundAt(o) + (pos.Y - GroundAt(pos));
                    float reach = MathF.Asin(Math.Clamp((o.Y - ground - 0.01f) / c.Leg, -0.3f, 0.95f)), loose = MathF.Abs(j.Roll) > 0.5f || s.Mode is 1 or 3 ? 1f : 0f;
                    // Down to the ground; off it they paddle, and folded they are drawn in over its belly.
                    float down = Mix(Mix(reach, 0.55f, loose) - 0.6f * lift * go, 1.35f, j.Fold), swing = 0.6f * along * go + loose * (1f - j.Fold) * 0.5f * MathF.Sin(time * 17f + foot * 1.1f);
                    var side3 = new Vector3(side * MathF.Cos(down) * MathF.Cos(swing), -MathF.Sin(down), MathF.Cos(down) * MathF.Sin(swing) + 0.25f * j.Fold);
                    (turn[k], at[k]) = (Along(onto, side3, new Vector3(side * MathF.Sin(down), MathF.Cos(down), 0f)), o);
                    break;
                }
                case MawBone.Arm:
                {
                    // The claw: put on the ground where its stride has it, lifted or thrown as the pose says, the elbow out and up.
                    float side = c.Side[k], lifted = side > 0f ? j.UpL : j.UpR, fore = side > 0f ? j.ForeL : j.ForeR;
                    var (along, step) = FootAt(s.Phase + (side > 0f ? 0f : MathF.PI));
                    var flat = new Vector3(MathF.Sin(s.Yaw), 0f, MathF.Cos(s.Yaw));
                    var out_ = new Vector3(MathF.Cos(s.Yaw), 0f, -MathF.Sin(s.Yaw)) * side;
                    var planted = o + out_ * 0.17f + flat * (0.27f + 0.5f * OnGround * ClawCycle * along * go);
                    planted.Y = GroundAt(planted) + (pos.Y - GroundAt(pos)) + 0.05f + 0.15f * step * go;
                    // High and wide for a blow, in its own frame; dead, they fall in over its chest.
                    var high = o + onto.Of(side * 0.26f, 0.4f, 0.16f);
                    var slack = o + onto.Of(side * -0.02f, -0.3f, 0.12f);
                    var tip = planted.Lerp(high, Math.Clamp(lifted, 0f, 1.1f)) + (flat + onto.Of(0f, 0f, 1f)) * (0.5f * fore);
                    tip = tip.Lerp(slack, Math.Clamp(j.Fold, 0f, 1f));
                    // Reared, a claw that has nothing to stand on hangs ready.
                    float hang = Ease(Seg(o.Y - GroundAt(o), 0.34f, 0.55f)) * (1f - Math.Clamp(lifted, 0f, 1f)) * (1f - Math.Clamp(j.Fold, 0f, 1f));
                    if (hang > 0f) tip = tip.Lerp(o + onto.Of(side * 0.14f, -0.2f, 0.34f), hang);
                    var reach = tip - o;
                    float far = Math.Clamp(reach.Length(), 0.12f, (c.Arm + c.Claw) * 0.98f);
                    var dir = reach.LengthSquared() > 1e-6f ? reach.Normalized() : flat;
                    float bend = Math.Clamp((c.Arm * c.Arm + far * far - c.Claw * c.Claw) / (2f * c.Arm * far), -1f, 1f);
                    var pole = (Vector3.Up * 0.7f + onto.Of(side * 0.8f, 0.35f, -0.15f)).Normalized();
                    pole = (pole - dir * pole.Dot(dir)).Normalized();
                    var elbow = o + dir * (c.Arm * bend) + pole * (c.Arm * MathF.Sqrt(1f - bend * bend));
                    (turn[k], at[k]) = (Aimed((elbow - o).Normalized(), pole), o);
                    var hand = (o + dir * far - elbow).Normalized();
                    (turn[k + 1], at[k + 1]) = (Aimed(hand, (pole + Vector3.Up * 0.4f).Normalized()), elbow);
                    claw++;
                    break;
                }
            }
        }
        (puppet.MouthsFrame, puppet.MouthCount) = (_frameNo, 1);

        for (int p = 0; p < parts; p++)
        {
            ref readonly var t = ref turn[p];
            var o = at[p];
            Write(level.Parts[p], t.Xx, t.Xy, t.Xz, o.X, t.Yx, t.Yy, t.Yz, o.Y, t.Zx, t.Zy, t.Zz, o.Z, team);
            if (level.Shadow != null) Write(level.Shadow[p], t.Xx, t.Xy, t.Xz, o.X, t.Yx, t.Yy, t.Yz, o.Y, t.Zx, t.Zy, t.Zz, o.Z, team);
        }

        if (s.Mode is 1 or 2 or 3)
            Grubs.Add(new Burrowing(id, s.Mode == 1 ? Grubbing.Digging : s.Mode == 2 ? Grubbing.Under : Grubbing.Rising, m.Rose,
                s.Mode == 1 ? m.Dig : s.Mode == 3 ? m.Up : 0f, s.Pace, s.Mode == 2 ? pos : s.Hole, s.Yaw, s.P));
    }

    /// <summary>The turn that lays a piece's z along <paramref name="z"/> (a unit's length) with its y as near <paramref name="up"/> as that allows.</summary>
    private static M3 Aimed(Vector3 z, Vector3 up)
    {
        var x = up.Cross(z);
        x = x.LengthSquared() > 1e-6f ? x.Normalized() : new Vector3(z.Z, 0f, -z.X).Normalized();
        return M3.Cols(x, z.Cross(x), z);
    }

    /// <summary><see cref="Aimed"/> in the frame of the piece it is on, that one's own stretch left out.</summary>
    private static M3 Along(in M3 on, Vector3 z, Vector3 up)
    {
        var x = new Vector3(on.Xx, on.Yx, on.Zx).Normalized();
        var y = new Vector3(on.Xy, on.Yy, on.Zy).Normalized();
        var w = new Vector3(on.Xz, on.Yz, on.Zz).Normalized();
        return Aimed((x * z.X + y * z.Y + w * z.Z).Normalized(), (x * up.X + y * up.Y + w * up.Z).Normalized());
    }
}
