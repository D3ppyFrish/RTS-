using System;
using Godot;

namespace Rts.Game.Detail;

// Lying in ambush and leaping out of it (the core's ArmySystem.Ambush.cs). In cover a soldier crouches down on one knee, its
// free hand down by the ground, its weapon held low and ready, leaning in with its head up and watching the trap, its
// breath slow; every so often it peeks round one way or the other. Sprung, it coils down lower for a moment, then leaps up
// and forward off its back foot with its knees tucked, its weapon flung high over its head and its mouth open in a shout,
// and lands leaning into a run with the weapon coming down in front of it. How far into each it is, is
// UnitRenderer.Ambush.cs's say.
public partial class DetailedUnits
{
    /// <summary>
    /// Lying in ambush: how far it is crouched in cover (0..1), and seconds into its leap out of it (0 for none).
    /// </summary>
    public readonly record struct AmbushMotion(float Crouch, float Leap)
    {
        public bool Any => Crouch > 0.01f || Leap > 0f && Leap < SpringSeconds;
    }

    /// <summary>How long (seconds) a leap out of cover takes, and how long of that it coils down before it springs up.</summary>
    public const float SpringSeconds = 0.72f, SpringCoil = 0.14f;

    public partial struct Motion
    {
        /// <summary>Crouched in cover, or leaping out of it (see <c>DetailedUnits.Ambush.cs</c>).</summary>
        public AmbushMotion Ambush;
    }

    /// <summary>How far round (−1..1) one crouched in cover is peeking, <paramref name="time"/> seconds into the match.</summary>
    private static float Peek(int id, float time)
    {
        float every = 3.2f + 2.6f * Chance(id, 61), into = time + Chance(id, 62) * every;
        int n = (int)(into / every);
        into -= n * every;
        float look = Ease(Seg(into, 0f, 0.35f)) * (1f - Ease(Seg(into, 1.1f, 1.6f)));
        return Chance(id, 63 + n * 3) < 0.5f ? -look : look;
    }

    /// <summary>The ambush's pose, for a rigged person, over whatever else it was doing.</summary>
    private static void AmbushSkel(Skel sk, Rig rig, in Motion m, float time, int id, ref Pose j, ref Feel feel)
    {
        var a = m.Ambush;
        float leg = sk.LegLength, size = rig.Size;
        float k = Math.Clamp(a.Crouch, 0f, 1f) * (1f - Math.Clamp(m.Fight, 0f, 1f));
        if (k > 0f && a.Leap <= 0f)
        {
            // Down on one knee in cover, leaning in, head up and watching, weapon low and ready.
            float breath = MathF.Sin(time * 1.7f + id * 0.9f), peek = Peek(id, time);
            j.Y -= (0.34f + 0.01f * breath) * leg * k;
            j.FootAZ = Mix(j.FootAZ, 0.16f * leg, k);
            j.FootBZ = Mix(j.FootBZ, -0.2f * leg, k);
            j.FootAX = Mix(j.FootAX, 0.05f * leg, k);
            j.FootBX = Mix(j.FootBX, -0.04f * leg, k);
            j.Lean = Mix(j.Lean, 0.45f + 0.015f * breath, k);
            j.HipLean = Mix(j.HipLean, 0.12f, k);
            j.Nod = Mix(j.Nod, -0.32f, k);
            j.Turn += 0.55f * peek * k;
            j.Twist += 0.12f * peek * k;
            Limbs(ref j, new ArmAt(-0.35f, 0.32f, 0.1f, 0.95f), new ArmAt(-0.75f, 0.2f, -0.15f, 0.62f, -0.9f), k);
            feel.Legs = Math.Max(feel.Legs, 18f);
        }
        if (a.Leap > 0f && a.Leap < SpringSeconds)
        {
            float t = a.Leap;
            float coil = t < SpringCoil ? Ease(t / SpringCoil) : 1f - Ease(Seg(t, SpringCoil, SpringCoil + 0.1f));
            float air = Ease(Seg(t, SpringCoil, SpringCoil + 0.08f)) * (1f - Ease(Seg(t, 0.44f, 0.56f)));
            float land = Ease(Seg(t, 0.44f, 0.54f)) * (1f - Ease(Seg(t, 0.56f, SpringSeconds)));
            float out_ = 1f - Ease(Seg(t, 0.58f, SpringSeconds));
            // Coiled down, lower than it lay.
            j.Y -= 0.44f * leg * coil;
            j.Lean = Mix(j.Lean, 0.6f, coil);
            j.Nod = Mix(j.Nod, -0.25f, coil);
            // In the air: knees tucked, one foot reaching forward, the other trailing; chest up, the shout.
            j.FootAZ = Mix(j.FootAZ, 0.28f * leg, air);
            j.FootBZ = Mix(j.FootBZ, -0.32f * leg, air);
            j.FootAY = Mix(j.FootAY, 0.16f * leg, air);
            j.FootBY = Mix(j.FootBY, 0.22f * leg, air);
            j.Lean = Mix(j.Lean, 0.12f, air);
            j.HipLean = Mix(j.HipLean, -0.1f, air);
            j.Nod = Mix(j.Nod, -0.4f, air);
            // Landing: crushed onto its front foot, leaning into the run.
            j.Y -= 0.2f * leg * land;
            j.FootAZ = Mix(j.FootAZ, 0.2f * leg, land);
            j.Lean = Mix(j.Lean, 0.42f, land);
            j.Y += 0.03f * size * air;
            // The weapon flung high over its head, the free arm thrown out behind for balance, then the weapon down in front.
            float up = Math.Max(coil * 0.4f, air);
            Limbs(ref j, new ArmAt(0.55f, 0.75f, 0.15f, 0.92f), new ArmAt(-2.9f, 0.28f, 0.1f, 0.97f, -3.3f, 0.1f), up * out_);
            Limbs(ref j, new ArmAt(-0.6f, 0.4f, 0.1f, 0.85f), new ArmAt(-1.35f, 0.15f, -0.05f, 0.9f, -1.1f), land * out_);
            feel.Legs = Math.Max(feel.Legs, 60f);
            feel.Body = Math.Max(feel.Body, 40f);
            feel.Arms = Math.Max(feel.Arms, 40f);
        }
    }
}
