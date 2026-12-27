using System;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// One that sits astride another's neck (the giant rider's orc on his stone giant; <see cref="Skeleton.HasRider"/>):
/// three bones the mount's chest carries, his body with his legs turning on it about where he sits, his head on
/// that, and his weapon arm with the axe in it about the shoulder. The mount under him is a person like any other
/// (see <c>DetailedUnits.Skeleton.cs</c>); what the rider does follows what it is doing, and comes a little after it,
/// since he is not part of it:
/// he keeps himself upright as the chest under him leans and rolls, shifts in his seat and looks about on his own,
/// hefting the axe now and then; rocks with every footfall as it walks, his axe bouncing; leans back with the axe
/// raised as it winds up a blow and brings the axe down with it, thrown forward, as the blow lands; is whipped about
/// when it is struck; ducks down over its head as it lurches out of harm's way (it cannot roll with him up there);
/// shakes the axe over his head over a foe cut down; and goes slack as it dies, down with it onto his face before it
/// or onto his back behind its head, the axe flung out wide.
/// A look only: the rules know one unit, and deal its one blow.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>Whether one astride another's neck moves (--astride=off holds it as the model has it).</summary>
    public static bool Astride = true;

    /// <summary>
    /// Riders astride a neck drawn on their bones (the most in one frame), the blows one was drawn bringing its weapon
    /// down with, and those drawn slumped as their mount fell, since the start (for <see cref="DescribeAstride"/>).
    /// </summary>
    private int _astride, _astrideBlows, _astrideSlumps;
    private int _astrideFrame = -1, _astrideNow;

    /// <summary>
    /// Where the rider astride the neck of a unit doing <paramref name="m"/> aims to be, on top of what its mount
    /// does (<paramref name="j"/>: the pose the mount aims for, <paramref name="phase"/> its stride).
    /// </summary>
    private static void AimRider(Skel sk, in Motion m, float time, int id, float phase, ref Pose j)
    {
        if (!Astride) return;
        float s = Math.Clamp(m.Stride, 0f, 1f), still = 1f - s, fight = Math.Clamp(m.Fight, 0f, 1f);
        float side = sk.RiderArmSide;
        // He keeps himself upright as the chest under him leans and rolls, as far as he can.
        float lean = -0.55f * j.Lean, roll = -0.6f * j.Roll, twist = -0.35f * j.Twist;
        float nod = 0f, turn = -0.3f * j.Twist, arm = 0f, armOut = 0f;
        // Sitting: breathing, shifting in his seat, looking about in his own time (not his mount's), hefting the axe
        // now and then.
        float breath = Mathf.Sin(time * 1.7f + id * 2.9f);
        float shift = Mathf.Sin(time * 0.41f + id * 1.3f);
        float look = Mathf.Sin(time * 0.29f + id * 2.3f) + 0.7f * Mathf.Sin(time * 0.71f + id * 0.7f);
        float heft = Math.Max(0f, Mathf.Sin(time * 0.6f + id * 1.9f) - 0.82f) / 0.18f;
        float calm = still * (1f - fight);
        lean += (0.02f * breath + 0.03f * shift) * calm;
        roll += 0.045f * Mathf.Sin(time * 0.33f + id * 0.5f) * calm;
        turn += 0.5f * look * calm;
        nod += (0.05f * shift - 0.08f * heft) * calm;
        arm += (0.03f * breath - 0.3f * heft) * calm;
        armOut += 0.12f * heft * calm;
        // Walking: rocked by every footfall under him, his head nodding against it, the axe bouncing after.
        if (s > 0f)
        {
            float fall = Mathf.Cos(2f * phase - 0.7f), sway = Mathf.Sin(phase - 0.5f);
            lean += s * (0.05f + 0.06f * fall);
            roll -= s * 0.08f * sway;
            nod -= s * 0.07f * fall;
            turn += s * 0.12f * sway * (1f - fight);
            arm += s * (-0.08f + 0.1f * Mathf.Cos(2f * phase - 1.4f));
        }
        if (fight > 0f && m.Period > 0f)
        {
            // In the fight: hunched forward, glaring down, the axe held ready. As his mount winds up its blow he leans
            // back with the axe raised behind him; as it lands he brings the axe down with it, thrown forward.
            float wind = m.Until > 0f ? 1f - Math.Clamp(m.Until / Math.Min(0.55f, m.Period * 0.5f), 0f, 1f) : 0f;
            wind = wind * wind * (3f - 2f * wind);
            float hit = MathF.Exp(-Math.Max(0f, m.Since) * 3.2f);
            if (m.Since > m.Period) hit = 0f; // no blow yet, or long ago
            float heavy = m.Finisher >= 0 && m.Blow == m.Finisher + 1 ? 1.3f : 1f;
            lean += fight * (0.08f - 0.2f * wind + 0.3f * hit * heavy);
            twist += fight * side * (-0.22f * wind + 0.28f * hit);
            nod += fight * (0.12f - 0.2f * wind + 0.22f * hit);
            arm += fight * (-0.25f - 0.75f * wind + 1.25f * hit * heavy);
            armOut += fight * (0.1f + 0.2f * wind - 0.1f * hit);
        }
        // His mount struck: he is whipped the way it is knocked, his head after him, the axe flung wide.
        if (m.Flinch > 0f)
        {
            float f = m.Flinch;
            lean += 0.3f * f * m.FlinchZ;
            roll -= 0.3f * f * m.FlinchX;
            nod -= 0.35f * f * m.FlinchZ;
            turn += 0.3f * f * m.FlinchX;
            arm -= 0.3f * f;
            armOut += 0.35f * f;
        }
        // Out of harm's way (a dive, for one on its own two feet: DetailedUnits.Dodge.cs): his mount cannot roll with
        // him up there. It throws its weight forward into its stride and he ducks down over its head, holding on.
        if (m.Tumble > 0f && m.Death == null)
        {
            float k = Tuck(m.Tumble);
            j.Lean += 0.3f * k;
            j.HipLean += 0.12f * k;
            lean += 0.4f * k;
            nod += 0.3f * k;
            arm += 0.35f * k;
        }
        // A foe cut down: back in his seat, head thrown back, the axe shaken over his head.
        if (m.Flourish > 0f)
        {
            float f = m.Flourish, shake = Mathf.Sin(time * 13f + id);
            lean = Mix(lean, -0.2f, f);
            nod = Mix(nod, -0.4f, f);
            turn = Mix(turn, 0.15f * Mathf.Sin(time * 3.1f + id), f);
            arm = Mix(arm, -0.5f + 0.16f * shake, f);
            armOut = Mix(armOut, 0.4f + 0.12f * Mathf.Sin(time * 13f + id + 1.3f), f);
        }
        if (m.Death is { } death && death.Seconds > 0f)
        {
            // Dead with his mount: thrown back by the blow, then slack. He goes down with it the way it falls and lies
            // beyond its head, on his face before it or on his back behind it, his own head rolled over and his arm
            // flung up over his head as he lands, the axe on the ground past it. (Where he holds the axe in the
            // model, out before him, it would go into the ground under him or stand up in the air over him.)
            float t = death.Seconds;
            float rock = Ease(Seg(t, 0f, 0.1f)) * (1f - Ease(Seg(t, 0.15f, StaggerSeconds)));
            float slack = Ease(Seg(t, StaggerSeconds * 0.4f, StaggerSeconds + FallSeconds * 0.8f));
            float land = Ease(Seg(t, StaggerSeconds + FallSeconds * 0.7f, StaggerSeconds + FallSeconds + 0.12f));
            // A unit on its side goes over towards -x (see PlaceSkel); forward or back he is thrown the way it falls.
            float over = death.Side ? 1f : 0f, along = death.Side ? 0f : death.Forward ? 1f : -1f;
            // (How far he settles onto the ground is by how the model sits: its chest lower than his at the front,
            // its back lower than his behind.)
            lean = -0.25f * rock + slack * 0.05f * along + land * (along > 0f ? 0.15f : -0.27f * -along);
            roll = slack * (0.5f * over + 0.1f * side * land);
            twist = slack * 0.15f * side;
            nod = -0.3f * rock + slack * (0.275f + 0.275f * along);
            turn = slack * (-0.5f * over - 0.6f * side * land);
            arm = -0.4f * rock - slack * (0.35f + 0.8f * land);
            armOut = 0.3f * rock + slack * (0.15f + 0.2f * land);
        }
        // His legs hang either side of his mount's face: its own head turns and tips only a little between them.
        (j.Turn, j.Tilt) = (0.35f * j.Turn, 0.4f * j.Tilt);
        (j.RiderLean, j.RiderTwist, j.RiderRoll) = (lean, twist, roll);
        (j.RiderNod, j.RiderTurn) = (nod, turn);
        (j.RiderArm, j.RiderArmOut) = (arm, armOut);
    }

    /// <summary>
    /// Counts the rider astride this unit's neck as drawn on his bones this frame, the blows he brings his weapon
    /// down with and his slumping as it dies; with <see cref="Astride"/> off, holds him as the model has him.
    /// </summary>
    private void CountRider(Skel sk, Puppet puppet, ref Pose pose, in Motion m, bool again, bool fresh)
    {
        if (!Astride)
        {
            (pose.RiderLean, pose.RiderTwist, pose.RiderRoll, pose.RiderNod, pose.RiderTurn, pose.RiderArm, pose.RiderArmOut) = (0f, 0f, 0f, 0f, 0f, 0f, 0f);
            return;
        }
        if (again) return;
        if (_astrideFrame != _frameNo) (_astrideFrame, _astrideNow) = (_frameNo, 0);
        _astrideNow++;
        _astride = Math.Max(_astride, _astrideNow);
        // A blow: his arm on its way down just after his mount's blow landed.
        bool struck = m.Death == null && m.Fight > 0.5f && m.Period > 0f && m.Since < 0.3f && sk.RiderArm >= 0;
        if (struck && !puppet.RiderStruck && !fresh) _astrideBlows++;
        puppet.RiderStruck = struck;
        bool slumped = m.Death is { } death && death.Seconds > StaggerSeconds;
        if (slumped && !puppet.RiderSlumped) _astrideSlumps++;
        puppet.RiderSlumped = slumped;
    }

    /// <summary>
    /// For scripted tests: the most riders astride a neck drawn on their bones in one frame, the blows they were drawn
    /// bringing their weapons down with, and those drawn slumped as their mounts fell.
    /// </summary>
    public string DescribeAstride() => $"astride={_astride} astride_blows={_astrideBlows} astride_slumps={_astrideSlumps}";
}
