using System;
using Godot;

namespace Rts.Game.Detail;

// Gargoyles (MonsterSystem.Gargoyles.cs in the core) as a pose. A statue crouches on its plinth like the gargoyles of old
// churches: haunches down, knees up, its talons resting on the stone in front of its feet, its wings half spread and
// mantled round it, its head up and watching. Cracking awake it trembles, harder as the stone gives. Then it wakes with a
// stretch: it surges up out of the crouch, flings its wings wide and high, throws its head back in a roar, and settles
// into its stance (or straight onto the wing, which Flap blends in as it lifts off). Turning back to stone it sinks into
// the crouch on the joints' springs, so the statue settles rather than snaps. Each part is mixed in by how far it is in.
public partial class DetailedUnits
{
    /// <summary>Seconds a gargoyle's waking stretch lasts (see <see cref="Motion.Wake"/>).</summary>
    public const float WakeSeconds = 1.3f;

    private static void PerchSkel(Skel sk, Rig rig, in Motion m, float time, int id, ref Pose j, ref Feel feel)
    {
        float p = Math.Clamp(m.Perch, 0f, 1f), w = Math.Clamp(m.Wake, 0f, 1f), c = Math.Clamp(m.Crack, 0f, 1f);
        float leg = sk.LegLength;
        if (p > 0f)
        {
            // The crouch: hips dropped and back over the heels, the feet a little apart, the chest bowed forward.
            if (sk.HasLegs)
            {
                j.Y -= 0.55f * leg * p;
                j.Z -= 0.12f * leg * p;
                j.FootAX = Mix(j.FootAX, -0.1f * leg, p);
                j.FootBX = Mix(j.FootBX, 0.1f * leg, p);
                j.FootAZ = Mix(j.FootAZ, 0.08f * leg, p);
                j.FootBZ = Mix(j.FootBZ, 0.08f * leg, p);
                j.FootAY = Mix(j.FootAY, 0f, p);
                j.FootBY = Mix(j.FootBY, 0f, p);
            }
            j.Lean = Mix(j.Lean, 0.62f, p);
            j.HipLean = Mix(j.HipLean, 0.35f, p);
            j.Twist = Mix(j.Twist, 0f, p);
            j.Roll = Mix(j.Roll, 0f, p);
            j.Turn = Mix(j.Turn, 0.18f * (((id >> 2) & 1) == 0 ? 1f : -1f), p); // each statue looks a little to its own side
            j.Nod = Mix(j.Nod, -0.55f, p);
            // Talons down on the stone before its feet, elbows out: the wings behind the arms hang half open round it.
            var rest = new ArmAt(-0.55f, 0.55f, 0.1f, 0.9f, float.NaN, 0f, 0.4f);
            SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, rest, p);
            SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, rest, p);
            // Cracking: a tremble through the whole statue, quick and growing as the stone gives.
            if (c > 0f)
            {
                float shake = c * c;
                j.Roll += 0.05f * shake * Mathf.Sin(time * 47f + id);
                j.Lean += 0.04f * shake * Mathf.Sin(time * 39f + id * 1.3f);
                j.Nod += 0.06f * shake * Mathf.Sin(time * 31f + id * 0.7f);
                j.Y += 0.015f * leg * shake * Mathf.Sin(time * 53f + id);
            }
            // Stone holds still: stiff springs, no sway.
            feel.Body = Mix(feel.Body, 40f, p);
            feel.Head = Mix(feel.Head, 30f, p);
            feel.Arms = Mix(feel.Arms, 36f, p);
            feel.BodyDamp = Mix(feel.BodyDamp, 1f, p);
            feel.HeadDamp = Mix(feel.HeadDamp, 1f, p);
            feel.ArmsDamp = Mix(feel.ArmsDamp, 1f, p);
        }
        if (w > 0f)
        {
            // The stretch: up out of the crouch (the first third), wings flung wide and high with the head thrown back
            // (held through the middle), then let down into its stance (the last third).
            float up = Math.Min(1f, w * 3f), down = Math.Clamp((w - 0.66f) * 3f, 0f, 1f);
            float k = up * (1f - down);
            k = k * k * (3f - 2f * k);
            var flung = new ArmAt(-1.25f + 0.08f * Mathf.Sin(time * 18f + id), 1.6f, -0.25f, 0.97f);
            SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, flung, k);
            SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, flung, k);
            j.Lean = Mix(j.Lean, -0.22f, k);
            j.HipLean = Mix(j.HipLean, -0.05f, k);
            j.Nod = Mix(j.Nod, -0.75f, k);
            j.Turn *= 1f - k;
            if (sk.HasLegs) j.Y += 0.06f * leg * k; // up on its toes
            // A shake of the head and shoulders as the roar comes out.
            j.Tilt += 0.12f * k * Mathf.Sin(time * 22f + id);
            feel.Arms = Mix(feel.Arms, 28f, k);
            feel.Body = Mix(feel.Body, 22f, k);
        }
    }
}
