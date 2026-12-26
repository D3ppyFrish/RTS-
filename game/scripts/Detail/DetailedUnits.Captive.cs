using System;
using Godot;

namespace Rts.Game.Detail;

// Prisoners (Units/PrisonerSystem.cs in the core): a soldier that gives up drops to one knee, its weapon arm thrown out to
// let go and both hands then up over its head; marched off, it walks bowed, hands bound behind its back; held at the town
// hall it kneels again, head down, hands still bound. Each part comes in on the joints' springs, so it sinks and lifts
// smoothly rather than snapping into the pose.
public partial class DetailedUnits
{
    /// <summary>The kneel and the hands, for a rigged unit (see <see cref="Motion.Kneel"/>, <see cref="Motion.Bound"/>).</summary>
    private static void CaptiveSkel(Skel sk, Rig rig, in Motion m, float time, int id, ref Pose j, ref Feel feel)
    {
        float k = Math.Clamp(m.Kneel, 0f, 1f), b = Math.Clamp(m.Bound, 0f, 1f);
        if (k <= 0f && b <= 0f) return;
        float leg = sk.LegLength, size = rig.Size;
        float up = k * (1f - b); // hands up while it kneels unbound
        if (k > 0f && sk.HasLegs)
        {
            // Down on one knee: the hips low, the lead foot planted forward, the other drawn back under the body.
            bool leadA = sk.Lead == 1 - sk.Weapon;
            float fwd = 0.32f * leg * k, back = -0.42f * leg * k;
            if (leadA) { j.FootAZ += fwd; j.FootBZ += back; j.FootBY += 0.04f * leg * k; }
            else { j.FootBZ += fwd; j.FootAZ += back; j.FootAY += 0.04f * leg * k; }
            j.Y -= 0.46f * leg * k;
            j.Z -= 0.06f * leg * k;
            j.HipLean += 0.08f * k;
        }
        // Its breath comes short: a small tremble while its hands are up.
        float shake = 0.02f * Mathf.Sin(time * 11f + id) * up;
        if (up > 0f)
        {
            var high = new ArmAt(-2.75f + shake, 0.42f, 0.15f, 0.8f, float.NaN, 0f, 0.35f);
            SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, high, up);
            SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, high, up);
            j.Lean = Mix(j.Lean, -0.05f, up);
            j.Nod = Mix(j.Nod, 0.15f, up);
            j.Turn *= 1f - 0.7f * up;
        }
        if (b > 0f)
        {
            // Hands bound behind the back, the shoulders drawn back, the head hung.
            var tied = new ArmAt(0.5f, 0.1f, -0.75f, 0.78f, float.NaN, 0f, 0.9f);
            SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, tied, b);
            SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, tied, b);
            j.Lean = Mix(j.Lean, 0.12f + 0.1f * k, b);
            j.Nod = Mix(j.Nod, 0.38f, b);
            j.Turn *= 1f - 0.8f * b;
        }
        (feel.Body, feel.BodyDamp) = (Math.Min(feel.Body, 11f), Math.Max(feel.BodyDamp, 0.9f));
        _ = size;
    }

    /// <summary>The same for a unit drawn in parts on the older rig (<see cref="Joints"/>).</summary>
    private static void Captive(Rig rig, in Motion m, float time, int id, ref Joints j, ref Feel feel)
    {
        float k = Math.Clamp(m.Kneel, 0f, 1f), b = Math.Clamp(m.Bound, 0f, 1f);
        if (k <= 0f && b <= 0f) return;
        float size = rig.Size;
        float up = k * (1f - b);
        if (k > 0f)
        {
            j.LegA = Mix(j.LegA, -1.25f, k);
            j.LegB = Mix(j.LegB, 0.35f, k);
            j.Y -= 0.22f * size * k;
        }
        float shake = 0.02f * Mathf.Sin(time * 11f + id) * up;
        if (up > 0f)
        {
            j.ArmA = Mix(j.ArmA, -2.8f + shake, up);
            j.ArmB = Mix(j.ArmB, -2.8f - shake, up);
            j.SpreadA = Mix(j.SpreadA, 0.4f, up);
            j.SpreadB = Mix(j.SpreadB, 0.4f, up);
            j.SweepA = Mix(j.SweepA, 0f, up);
            j.SweepB = Mix(j.SweepB, 0f, up);
            j.Nod = Mix(j.Nod, 0.15f, up);
        }
        if (b > 0f)
        {
            j.ArmA = Mix(j.ArmA, 0.55f, b);
            j.ArmB = Mix(j.ArmB, 0.55f, b);
            j.SpreadA = Mix(j.SpreadA, 0.08f, b);
            j.SpreadB = Mix(j.SpreadB, 0.08f, b);
            j.SweepA = Mix(j.SweepA, -0.6f, b);
            j.SweepB = Mix(j.SweepB, -0.6f, b);
            j.Lean = Mix(j.Lean, 0.14f + 0.1f * k, b);
            j.Nod = Mix(j.Nod, 0.4f, b);
        }
        (feel.Body, feel.BodyDamp) = (Math.Min(feel.Body, 11f), Math.Max(feel.BodyDamp, 0.9f));
    }
}
