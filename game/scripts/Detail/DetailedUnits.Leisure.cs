using System;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// People with no work in hand (the folk at the camps out in the wild, see <c>ItemRenderer.Folk.cs</c>): sitting by a fire,
/// holding their hands out to it, talking with their hands, drinking, putting an edge on a blade, standing with a
/// bowed head, waving somebody over, pointing out a way, juggling. Each is how far it is taken up (0 to 1); they go
/// together as far as a body can do them at once: sitting is for the legs, the rest for the arms, the head and the back.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>What someone at their ease is doing, each 0 to 1 (see <see cref="Motion.Leisure"/>).</summary>
    public struct Leisure
    {
        /// <summary>Sat down, on a log or a stone a third of its leg's length high.</summary>
        public float Sit;
        /// <summary>Its hands held out to a fire in front of it, and rubbed now and then.</summary>
        public float Warm;
        /// <summary>Talking, a free hand saying as much as the mouth; <see cref="Listen"/>: nodding along to who does.</summary>
        public float Talk, Listen;
        /// <summary>A cup in its free hand, and how far that is lifted to its mouth.</summary>
        public float Cup, Sip;
        /// <summary>Its blade laid across its knees, a stone run along it.</summary>
        public float Whet;
        /// <summary>Its head bowed and a hand on its breast.</summary>
        public float Bow;
        /// <summary>An arm thrown up and waved over its head.</summary>
        public float Wave;
        /// <summary>An arm straight out in front of it, showing the way it faces.</summary>
        public float Point;
        /// <summary>Juggling: both hands tossing in turn (see <see cref="TossBeat"/>).</summary>
        public float Toss;
        /// <summary>How far its head is turned from the way its body faces (radians, towards its +x).</summary>
        public float Look;

        public readonly bool Any => Sit + Warm + Talk + Listen + Cup + Sip + Whet + Bow + Wave + Point + Toss > 0f || Look != 0f;

        /// <summary>Everything in it brought towards <paramref name="to"/>, by at most <paramref name="step"/>.</summary>
        public void Towards(in Leisure to, float step)
        {
            Sit = Mathf.MoveToward(Sit, to.Sit, step);
            Warm = Mathf.MoveToward(Warm, to.Warm, step);
            Talk = Mathf.MoveToward(Talk, to.Talk, step);
            Listen = Mathf.MoveToward(Listen, to.Listen, step);
            Cup = Mathf.MoveToward(Cup, to.Cup, step);
            Sip = Mathf.MoveToward(Sip, to.Sip, step);
            Whet = Mathf.MoveToward(Whet, to.Whet, step);
            Bow = Mathf.MoveToward(Bow, to.Bow, step);
            Wave = Mathf.MoveToward(Wave, to.Wave, step);
            Point = Mathf.MoveToward(Point, to.Point, step);
            Toss = Mathf.MoveToward(Toss, to.Toss, step);
            Look = Mathf.MoveToward(Look, to.Look, step * 1.2f);
        }
    }

    /// <summary>Seconds between one throw of a juggler and the next, his hands taking turns.</summary>
    public const float TossBeat = 0.3f;

    /// <summary>How high the seat is that <see cref="Leisure.Sit"/> sits on (of the leg's length), and how high the hips are over the ground then.</summary>
    private const float SeatHigh = 0.34f, HipsSat = 0.50f;

    /// <summary>
    /// What <paramref name="model"/> has in its hands: whether the one that holds no weapon is empty (no shield on that
    /// arm), and whether what is in the other is short enough to lay across its knees; false if it has no bones to show it.
    /// </summary>
    public bool HandsOf(string model, out bool free, out bool blade)
    {
        (free, blade) = (false, false);
        if (RigOf(model)?.Skel is not { } sk || !sk.HasLegs) return false;
        free = sk.HasArm[1 - sk.Weapon] && sk.Item[1 - sk.Weapon] == Held.Nothing;
        blade = sk.HasArm[sk.Weapon] && sk.Item[sk.Weapon] == Held.Rod && !Long(sk) && !model.EndsWith(BareHands);
        return true;
    }

    /// <summary>The height of a seat for one drawn as <paramref name="model"/> (metres).</summary>
    public float SeatOf(string model) => RigOf(model)?.Skel is { HasLegs: true } sk ? SeatHigh * sk.LegLength : 0.15f;

    /// <summary>Whether what is in its weapon hand is a pole, a staff or a bow, to be stood on its end, rather than a blade.</summary>
    private static bool Long(Skel sk) => sk.ItemReach[sk.Weapon] > 0.62f * sk.Height;

    private static void LeisureSkel(Skel sk, Rig rig, in Motion m, float time, int id, ref Pose j, ref Feel feel)
    {
        ref readonly var l = ref m.Leisure;
        if (!l.Any) return;
        float leg = sk.LegLength, r1 = Chance(id, 61), r2 = Chance(id, 62), r3 = Chance(id, 63);
        int free = 1 - sk.Weapon;
        bool shield = sk.Item[free] == Held.Shield, armed = sk.Item[sk.Weapon] == Held.Rod && !rig.Bare, pole = armed && Long(sk);
        float sit = Ease(l.Sit);
        if (sit > 0f)
        {
            // Hips down on the seat and back over it, the feet out in front, one a little further than the other.
            bool out0 = r1 < 0.5f;
            float near = (0.34f + 0.08f * r2) * leg * sit, far = (0.50f + 0.14f * r3) * leg * sit, wide = (0.06f + 0.10f * r2) * leg * sit;
            j.FootAZ += out0 ? far : near;
            j.FootBZ += out0 ? near : far;
            j.FootAX += wide;
            j.FootBX += wide;
            j.Y = Mix(j.Y, -(1f - HipsSat) * leg, sit);
            j.X *= 1f - sit;
            j.Z -= 0.06f * leg * sit;
            j.HipRoll *= 1f - 0.8f * sit;
            j.Roll *= 1f - 0.6f * sit;
            // Some sit up, some with their elbows on their knees.
            float slump = 0.16f + 0.26f * r1;
            j.HipLean += 0.06f * sit;
            j.Lean += slump * sit;
            j.Nod -= 0.35f * slump * sit;
            var knee = new ArmAt(-0.72f - 0.25f * slump, 0.20f, -0.12f, 0.80f, float.NaN, 0f, 0.2f);
            SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, knee, sit);
            // A pole stood up beside the knee, a blade's point let down to the ground between the feet.
            var rest = pole ? new ArmAt(-1.12f, 0.34f, 0.05f, 0.80f, -MathF.PI + 0.10f, 0.05f, 0.15f)
                : armed ? new ArmAt(-0.95f, 0.02f, -0.18f, 0.80f, -0.30f, -0.1f, 0.2f)
                : knee;
            SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, rest, sit);
            (feel.Body, feel.BodyDamp) = (Math.Min(feel.Body, 10f), Math.Max(feel.BodyDamp, 0.9f));
            feel.Root = Math.Min(feel.Root, 9f);
        }
        if (l.Warm > 0f)
        {
            float w = Ease(l.Warm);
            // Rubbed together now and then, else held still, palms to the fire.
            float rub = Smooth(0.35f, 0.7f, MathF.Sin(time * 0.8f + id * 1.7f)) * MathF.Sin(time * 11f + id);
            var out_ = new ArmAt(-1.22f, 0.05f, -0.20f, 0.80f, float.NaN, 0f, 0.1f);
            if (!shield)
                SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA,
                    out_ with { Reach = 0.80f + 0.05f * rub }, w);
            if (!armed)
                SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB,
                    out_ with { Reach = 0.80f - 0.05f * rub }, w);
            j.Lean += 0.10f * w;
            j.Nod += 0.08f * w;
        }
        if (l.Whet > 0f && armed && !pole)
        {
            float w = Ease(l.Whet), u = Mathf.PosMod(time * 0.9f + r1, 1f);
            // Out along the edge, pressed, and quickly back.
            float along = u < 0.62f ? Ease(u / 0.62f) : 1f - Ease((u - 0.62f) / 0.38f);
            SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB,
                new ArmAt(-0.80f, 0.22f, -0.05f, 0.66f, -1.42f, -1.05f, 0.3f), w);
            if (!shield)
                SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA,
                    new ArmAt(-0.98f, 0.02f + 0.22f * along, -0.30f + 0.25f * along, 0.62f + 0.12f * along, float.NaN, 0f, 0.25f), w);
            j.Lean += (0.10f + 0.03f * along) * w;
            j.Nod += 0.24f * w;
            j.Turn *= 1f - w;
        }
        if (l.Cup > 0f && !shield)
        {
            float c = Ease(l.Cup), up = Ease(l.Sip);
            var at = ArmAt.Between(new ArmAt(-1.0f, 0.16f, -0.22f, 0.66f, float.NaN, 0f, 0.2f), new ArmAt(-1.98f, 0.10f, -0.62f, 0.56f, float.NaN, 0f, 0.55f), up);
            SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, at, c);
            j.Nod -= 0.24f * up * c;
            j.Lean -= 0.10f * up * c;
            j.Turn *= 1f - 0.8f * up * c;
        }
        if (l.Talk > 0f)
        {
            // In phrases, with a breath between them: the hand turned over, thrown out, brought down on the word.
            float phrase = Smooth(-0.35f, 0.35f, MathF.Sin(time * 1.15f + id * 0.9f)), t = l.Talk;
            float a = MathF.Sin(time * 4.3f + id), b = MathF.Sin(time * 2.7f + id * 2.3f), c = MathF.Sin(time * 6.1f + id * 1.1f);
            var say = new ArmAt(-1.02f - (0.30f * a + 0.14f * c) * phrase, 0.24f + 0.20f * b * phrase, -0.12f + 0.18f * b * phrase,
                0.64f + 0.12f * a * phrase, float.NaN, 0f, 0.15f);
            float busy = 1f - Math.Max(Ease(l.Cup), Ease(l.Whet));
            if (!shield) SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, say, t * (0.35f + 0.65f * phrase) * busy);
            if (!armed)
                SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB,
                    say with { Pitch = -0.92f + (0.26f * b - 0.12f * c) * phrase, Spread = 0.24f - 0.16f * a * phrase }, t * phrase * 0.8f);
            j.Nod += (0.07f * c + 0.05f * a) * phrase * t;
            j.Tilt += 0.06f * b * phrase * t;
            j.Twist += 0.07f * a * phrase * t;
            j.Lean += 0.04f * phrase * t;
        }
        if (l.Listen > 0f)
            // A nod now and then: two quick ones and a wait.
            j.Nod += l.Listen * (0.04f + 0.13f * Smooth(0.6f, 0.95f, MathF.Sin(time * 0.9f + id * 2.9f)) * Math.Max(0f, MathF.Sin(time * 7f + id)));
        if (l.Bow > 0f)
        {
            float b = Ease(l.Bow);
            j.Nod = Mix(j.Nod, 0.55f, b);
            j.Turn *= 1f - b;
            j.Lean += 0.12f * b;
            if (!shield)
                SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA,
                    new ArmAt(-1.05f, 0.05f, -0.85f, 0.52f, float.NaN, 0f, 0.4f), b);
        }
        if (l.Wave > 0f && !shield)
        {
            float w = Ease(l.Wave), swing = MathF.Sin(time * 7.2f + id);
            SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA,
                new ArmAt(-2.75f, 0.36f + 0.34f * swing, 0f, 0.92f, float.NaN, 0f, 0.1f), w);
            j.Roll += 0.05f * swing * w;
            j.Lean = Mix(j.Lean, -0.05f, w * (1f - sit));
            j.Nod -= 0.1f * w;
            feel.Arms = Math.Max(feel.Arms, 17f);
        }
        if (l.Point > 0f && !shield)
        {
            float p = Ease(l.Point);
            SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA,
                new ArmAt(-1.55f + 0.05f * MathF.Sin(time * 3f), 0.03f, -0.06f, 0.98f, float.NaN, 0f, 0f), p);
            j.Lean += 0.07f * p;
            j.Turn *= 1f - p;
        }
        if (l.Toss > 0f)
        {
            // Each hand up as it lets go and down as it takes the next: the two half a round apart.
            float t = Ease(l.Toss), round = time / (2f * TossBeat);
            float up0 = MathF.Cos(MathF.Tau * (round - 0.2f)), up1 = MathF.Cos(MathF.Tau * (round + 0.3f));
            float in0 = MathF.Cos(MathF.Tau * round), in1 = MathF.Cos(MathF.Tau * (round + 0.5f));
            var hand = new ArmAt(-1.05f, 0.12f, -0.05f, 0.66f, float.NaN, 0f, 0f);
            SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA,
                hand with { Pitch = -1.05f - 0.20f * up0, Sweep = -0.02f - 0.12f * in0 }, t);
            SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB,
                hand with { Pitch = -1.05f - 0.20f * up1, Sweep = -0.02f - 0.12f * in1 }, t);
            j.Nod = Mix(j.Nod, -0.32f, t);
            j.Turn = Mix(j.Turn, 0.08f * MathF.Sin(MathF.Tau * round * 0.5f), t);
            feel.Arms = Math.Max(feel.Arms, 26f);
        }
        j.Turn = Math.Clamp(j.Turn + l.Look, -1.15f, 1.15f);
        // Turned a good way, the shoulders go with the head.
        j.Twist += 0.25f * l.Look;
    }

    private static float Smooth(float from, float to, float x) => Mathf.SmoothStep(from, to, x);
}
