using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game.Detail;

// A treant that stands its ground takes root (the core's CombatSystem.TakenRoot): it stamps one foot into the earth and
// then the other, sinks its weight onto them, and with nobody to fight lifts its arms out into boughs, bows its head and
// stands swaying as a tree does. Sent on, or somebody at it, it is itself again. How far each is with it is
// UnitRenderer.Rooting.cs's say, the roots that run out from its feet CombatRenderer.Rooting.cs's.
public partial class DetailedUnits
{
    /// <summary>Those that have taken root, as they were drawn this frame: where their feet and bodies are.</summary>
    public readonly List<Tie> TakenRoot = new();

    /// <summary>The pose of one that has taken root (<see cref="Motion.Rooted"/>, <see cref="Motion.Settled"/>), over what it is doing.</summary>
    private static void RootSkel(Rig rig, Skel sk, in Motion m, float time, int id, float still, ref Pose j, ref Feel feel)
    {
        float r = Math.Clamp(m.Rooted, 0f, 1f), leg = sk.LegLength, size = rig.Size;
        float down = Ease(r) * still;
        // One foot up and stamped in, and the other after it, the whole of it shaken as each goes in.
        float first = MathF.Sin(MathF.PI * Seg(r, 0.02f, 0.4f)), second = MathF.Sin(MathF.PI * Seg(r, 0.36f, 0.74f));
        float jar = MathF.Exp(-14f * Math.Max(0f, r - 0.4f)) * Seg(r, 0.39f, 0.41f) + MathF.Exp(-14f * Math.Max(0f, r - 0.74f)) * Seg(r, 0.73f, 0.75f);
        j.FootAY += (0.26f * first - 0.1f * Seg(r, 0.34f, 0.44f)) * leg * still;
        j.FootBY += (0.26f * second - 0.1f * Seg(r, 0.68f, 0.78f)) * leg * still;
        j.FootAX += 0.15f * leg * down;
        j.FootBX += 0.15f * leg * down;
        j.X += SideOf(sk.Lead) * 0.1f * leg * (second - first) * still;
        j.HipRoll += SideOf(sk.Lead) * 0.09f * (second - first) * still;
        // Heavier on its feet, its knees bent out over them.
        j.Y -= (0.15f * down + 0.07f * jar * still) * leg;
        j.Lean += 0.1f * jar * still;
        j.Nod += 0.12f * jar * still;
        if (r < 1f) feel.Body = Math.Max(feel.Body, 17f);

        float s = Math.Clamp(m.Settled, 0f, 1f);
        if (s <= 0f) return;
        // Standing like a tree: its arms are boughs, up and out, each stirred by the wind in its own time; what wind there
        // is goes through all of it, slowly, and comes back.
        float gust = MathF.Sin(time * 0.71f + id * 1.7f) + 0.45f * MathF.Sin(time * 1.63f + id * 0.6f);
        float leafA = MathF.Sin(time * 1.31f + id * 2.3f), leafB = MathF.Sin(time * 1.13f + id * 3.1f + 1.4f);
        var bough = new ArmAt(-2.25f + 0.07f * leafA + 0.04f * gust, 0.72f + 0.05f * leafB, 0.14f, 0.9f, float.NaN, 0f, 0.3f);
        var other = new ArmAt(-1.9f + 0.06f * leafB - 0.04f * gust, 0.95f + 0.05f * leafA, 0.2f, 0.84f, -2.3f + 0.05f * leafB, 0.2f, 0.4f);
        Limbs(ref j, bough, other, s);
        j.Lean = Mix(j.Lean, -0.05f + 0.012f * gust, s);
        j.Roll = Mix(j.Roll, 0.045f * gust, s);
        j.Twist = Mix(j.Twist, 0.05f * leafB, s);
        j.HipTwist *= 1f - s;
        j.Nod = Mix(j.Nod, 0.34f + 0.03f * leafA, s);
        j.Turn = Mix(j.Turn, 0.06f * gust, s);
        j.Tilt = Mix(j.Tilt, 0.1f * MathF.Sin(id * 1.9f), s);
        j.Y -= 0.02f * size * s;
        (feel.Arms, feel.ArmsDamp, feel.Body, feel.Head) = (Mix(feel.Arms, 5f, s), Mix(feel.ArmsDamp, 0.9f, s), Mix(feel.Body, 6f, s), Mix(feel.Head, 5f, s));
    }
}
