using System;
using Godot;

namespace Rts.Game.Detail;

// Coming up out of a grave, and becoming something else. One of the dead that rises is under the ground to begin with: the
// weapon comes through first and the fist on it, then the other hand, clawing; it heaves its head and shoulders out, sets
// its hands on the edge and pushes, gets a knee up, steps out and shakes the earth off. A tree that wakes comes up with its
// boughs over its head and lets them down into arms. One that evolves bows its head, draws itself up as the light goes over
// it, and lifts its new weapon. How far each is with it is UnitRenderer.Arrivals.cs's say, and how deep it still is in the
// ground GraveDepth's.
public partial class DetailedUnits
{
    /// <summary>
    /// How deep under where it will stand (of its height) one is <paramref name="p"/> (0..1) through climbing out of the
    /// ground: a heave at a time, held between them; a <paramref name="tree"/> comes up in three long ones.
    /// </summary>
    public static float GraveDepth(float p, bool tree) => tree
        ? 1.5f - 0.5f * Ease(Seg(p, 0f, 0.27f)) - 0.5f * Ease(Seg(p, 0.3f, 0.58f)) - 0.5f * Ease(Seg(p, 0.62f, 0.9f))
        : 1.95f - 0.72f * Ease(Seg(p, 0f, 0.13f)) - 0.24f * Ease(Seg(p, 0.2f, 0.34f)) - 0.34f * Ease(Seg(p, 0.42f, 0.56f))
            - 0.35f * Ease(Seg(p, 0.62f, 0.76f)) - 0.3f * Ease(Seg(p, 0.8f, 0.94f));

    /// <summary>Whether <paramref name="model"/> is drawn in full near the camera.</summary>
    public bool Draws(string model) => RigOf(model) != null;

    /// <summary>The pose of one <see cref="Motion.Unearth"/> through climbing out of the ground, instead of what it was doing.</summary>
    private static void UnearthSkel(Rig rig, Skel sk, in Motion m, float time, int id, ref Pose j, ref Feel feel)
    {
        float p = Math.Clamp(m.Unearth, 0f, 1f), leg = sk.LegLength;
        if (p >= 1f) return;
        float done = Ease(Seg(p, 0.86f, 1f));
        Quiet(ref j, 1f - done);
        if (m.Wakes)
        {
            // Boughs up and together, spreading as they come clear of the ground, shaken at each heave.
            float open = Seg(p, 0.2f, 0.6f), jar = MathF.Sin(time * 23f + id) * (1f - done) * (MathF.Sin(MathF.PI * Seg(p, 0.3f, 0.58f)) + MathF.Sin(MathF.PI * Seg(p, 0.62f, 0.9f)));
            Limbs(ref j, new ArmAt(-2.95f + 0.45f * open + 0.05f * jar, 0.12f + 0.75f * open, 0.08f, 0.95f, float.NaN, 0f, 0.2f),
                new ArmAt(-3f + 0.7f * open - 0.05f * jar, 0.12f + 0.85f * open, 0.1f, 0.92f, -3f, 0.1f, 0.25f), 1f - done);
            j.Roll += 0.05f * jar;
            j.Nod += 0.4f * (1f - Seg(p, 0.6f, 0.9f));
            j.Lean += 0.08f * MathF.Sin(MathF.PI * Seg(p, 0.62f, 0.95f));
            (feel.Body, feel.Arms) = (Math.Max(feel.Body, 14f), Math.Max(feel.Arms, 12f));
            return;
        }
        float claw = MathF.Sin(time * 13f + id * 1.3f), press = Seg(p, 0.38f, 0.5f) * (1f - Seg(p, 0.78f, 0.93f));
        float side = SideOf(sk.Weapon);
        // The weapon first, the other hand after it and feeling about for something to hold; then both pushing down.
        var armed = ArmAt.Between(new ArmAt(-3.02f, 0.1f, 0f, 0.98f, -3.15f, 0.05f), new ArmAt(-0.62f, 0.82f, 0.12f, 0.97f, -1.35f, 0.3f, 0.35f), press);
        var bare = ArmAt.Between(new ArmAt(-2.75f - 0.2f * Seg(p, 0.15f, 0.3f) + 0.12f * claw, 0.18f + 0.1f * claw, 0.05f, Mix(0.55f, 0.98f, Seg(p, 0.14f, 0.28f))),
            new ArmAt(-0.62f, 0.86f, 0.1f, 0.97f, float.NaN, 0f, 0.4f), press);
        float hold = p < 0.78f ? 1f : 1f - Seg(p, 0.78f, 0.95f);
        Limbs(ref j, bare, armed, hold);
        // Working itself out: each heave from the other shoulder.
        float first = MathF.Sin(MathF.PI * Seg(p, 0.18f, 0.38f)), second = MathF.Sin(MathF.PI * Seg(p, 0.4f, 0.6f)), third = MathF.Sin(MathF.PI * Seg(p, 0.6f, 0.8f));
        j.Twist += (0.3f * first - 0.34f * second + 0.22f * third) * side;
        j.Roll += (-0.12f * first + 0.16f * second - 0.1f * third) * side;
        j.Lean += 0.34f * press + 0.22f * third;
        j.Nod += -0.55f * Seg(p, 0.3f, 0.45f) * (1f - Seg(p, 0.62f, 0.8f)) + 0.2f * third;
        j.Tilt += 0.18f * claw * press * 0.5f;
        // A knee up onto the edge, the other leg dragged out after it.
        float up = Seg(p, 0.58f, 0.72f) * (1f - Seg(p, 0.76f, 0.88f)), drag = Seg(p, 0.6f, 0.7f) * (1f - Seg(p, 0.84f, 0.97f));
        j.FootAY += 0.52f * leg * up;
        j.FootAZ += 0.42f * leg * up;
        j.FootBZ -= 0.36f * leg * drag;
        j.FootBY += 0.12f * leg * drag;
        j.HipLean += 0.22f * up;
        // Out, and shaking it off.
        float shake = MathF.Sin(MathF.PI * Seg(p, 0.86f, 1f)) * MathF.Sin(time * 31f + id);
        j.Roll += 0.09f * shake;
        j.Tilt += 0.2f * shake;
        (feel.Arms, feel.ArmsDamp, feel.Body, feel.Head) = (Math.Max(feel.Arms, 20f), 0.7f, Math.Max(feel.Body, 20f), Math.Max(feel.Head, 14f));
        _ = rig;
    }

    /// <summary>The pose of one that evolved <see cref="Motion.Evolve"/> seconds ago, over standing there.</summary>
    private static void EvolveSkel(Rig rig, Skel sk, in Motion m, float time, int id, ref Pose j, ref Feel feel)
    {
        float t = m.Evolve, sweep = UnitRenderer.EvolveSeconds, all = UnitRenderer.EvolvedSeconds, leg = sk.LegLength;
        if (t <= 0f || t >= all) return;
        float bow = Ease(Seg(t, 0f, 0.16f)) * (1f - Ease(Seg(t, 0.3f, 0.6f)));
        float rise = Ease(Seg(t, 0.28f, 0.75f)) * (1f - Ease(Seg(t, sweep - 0.12f, sweep + 0.1f)));
        float lift = Ease(Seg(t, sweep - 0.12f, sweep + 0.12f)) * (1f - Ease(Seg(t, all - 0.32f, all)));
        // Its head bowed and its arms drawn in; then its chest and arms opened to the light.
        Limbs(ref j, new ArmAt(-0.75f, 0.12f, 0.5f, 0.6f, float.NaN, 0f, 0.1f), new ArmAt(-0.7f, 0.12f, 0.45f, 0.62f, float.NaN, 0f, 0.1f), 0.85f * bow);
        j.Nod += 0.42f * bow - 0.34f * rise;
        j.Lean += 0.12f * bow - 0.13f * rise;
        j.Y -= 0.14f * leg * bow;
        float tremble = 0.03f * MathF.Sin(time * 27f + id);
        Limbs(ref j, new ArmAt(-0.62f + tremble, 0.98f, 0f, 0.95f, float.NaN, 0f, 0.1f), new ArmAt(-0.58f - tremble, 0.98f, 0f, 0.95f, -1.5f, 0.2f, 0.1f), 0.9f * rise);
        j.Y += 0.03f * rig.Size * rise;
        // Its weapon up over it.
        if (lift > 0f)
        {
            Limbs(ref j, new ArmAt(-0.45f, 0.6f, 0.15f, 0.85f), new ArmAt(-2.95f, 0.22f, 0.08f, 0.98f, -3.18f, 0.08f), lift);
            j.Nod -= 0.24f * lift;
            j.Lean -= 0.1f * lift;
            j.FootBZ -= 0.1f * leg * lift;
            j.FootAZ += 0.1f * leg * lift;
        }
        feel.Arms = Math.Max(feel.Arms, 13f);
    }
}
