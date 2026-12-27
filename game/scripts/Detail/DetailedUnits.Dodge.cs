using System;
using Godot;

namespace Rts.Game.Detail;

// Diving out of harm (CombatSystem.Dodge.cs in the core): a soldier that sees a power, a keg, a big shot, a boss's
// ring or an ooze coming throws itself the way it runs in a forward roll. It springs off low, tucks knees to chest and
// arms in over the turn, and comes up on its feet already running: the whole body turns once about its middle
// (Tumbled, at Place and PlaceSkel), carried a little off the ground at the start, the joints' springs stiffened so
// the tuck keeps up with the turn.
public partial class DetailedUnits
{
    /// <summary>How far round a unit diving (<see cref="Motion.Tumble"/> 0..1) has turned (radians), and how far its middle is off the ground (in its size).</summary>
    public static (float Spin, float Lift) Tumbled(float t)
    {
        if (t <= 0f || t >= 1f) return (0f, 0f);
        // Slow off the ground, quick through the turn, slowing as it comes up.
        float spin = MathF.Tau * Ease(Seg(t, 0.08f, 0.92f));
        float lift = 0.12f * MathF.Sin(MathF.PI * Math.Min(1f, t / 0.45f)) * (t < 0.45f ? 1f : 0f);
        return (spin, lift);
    }

    /// <summary>How tucked a diving unit is (0..1): in as it turns, out as it comes up.</summary>
    private static float Tuck(float t) => t <= 0f || t >= 1f ? 0f : Seg(t, 0f, 0.2f) * (1f - Seg(t, 0.75f, 1f));

    /// <summary>Turns <paramref name="root"/> through the dive about the unit's middle and moves its feet to match.</summary>
    private static void Roll(float tumble, float size, M3 heading, ref M3 root, ref Vector3 at)
    {
        var (spin, lift) = Tumbled(tumble);
        if (spin <= 0f && lift <= 0f) return;
        float mid = size * 0.38f;
        root.TurnX(spin);
        at += heading.Of(0f, mid + lift * size, 0f) - root.Of(0f, mid, 0f);
    }

    /// <summary>The tuck, for a rigged unit.</summary>
    private static void DodgeSkel(Skel sk, Rig rig, in Motion m, ref Pose j, ref Feel feel)
    {
        float k = Tuck(m.Tumble);
        if (k <= 0f) return;
        float leg = sk.LegLength;
        if (sk.HasLegs)
        {
            // Knees to the chest: both feet drawn up and in under the hips.
            j.FootAY += 0.5f * leg * k;
            j.FootBY += 0.5f * leg * k;
            j.FootAZ = Mix(j.FootAZ, 0.12f * leg, k);
            j.FootBZ = Mix(j.FootBZ, 0.05f * leg, k);
            j.Y -= 0.28f * leg * k;
        }
        var tucked = new ArmAt(-1.1f, 0.18f, -0.55f, 0.6f, float.NaN, 0f, 1.2f);
        SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, tucked, k);
        SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, tucked, k);
        j.Lean = Mix(j.Lean, 0.75f, k);
        j.HipLean = Mix(j.HipLean, 0.35f, k);
        j.Nod = Mix(j.Nod, 0.5f, k);
        j.Twist *= 1f - k;
        Stiffen(ref feel);
        _ = rig;
    }

    /// <summary>The same for a unit drawn in parts on the older rig (<see cref="Joints"/>).</summary>
    private static void Dodge(Rig rig, in Motion m, ref Joints j, ref Feel feel)
    {
        float k = Tuck(m.Tumble);
        if (k <= 0f) return;
        j.LegA = Mix(j.LegA, -1.4f, k);
        j.LegB = Mix(j.LegB, -1.2f, k);
        j.ArmA = Mix(j.ArmA, -1.0f, k);
        j.ArmB = Mix(j.ArmB, -1.0f, k);
        j.SpreadA = Mix(j.SpreadA, 0.15f, k);
        j.SpreadB = Mix(j.SpreadB, 0.15f, k);
        j.SweepA = Mix(j.SweepA, -0.5f, k);
        j.SweepB = Mix(j.SweepB, -0.5f, k);
        j.Lean = Mix(j.Lean, 0.7f, k);
        j.Nod = Mix(j.Nod, 0.5f, k);
        j.Y -= 0.12f * rig.Size * k;
        Stiffen(ref feel);
    }

    private static void Stiffen(ref Feel feel)
    {
        feel.Legs = Math.Max(feel.Legs, 70f);
        feel.Body = Math.Max(feel.Body, 60f);
        feel.Arms = Math.Max(feel.Arms, 60f);
        feel.Head = Math.Max(feel.Head, 50f);
    }
}
