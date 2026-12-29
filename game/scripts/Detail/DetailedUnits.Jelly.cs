using System;
using Godot;

namespace Rts.Game.Detail;

// Swallowed by an ooze (the core's CombatSystem.Oozes.cs): the arm of slime over it, it is dragged in off its feet, beating
// at it; afloat inside, curled up for want of room, it shoves and kicks at the skin and is slowly rolled over; and as the
// life goes out of it (its hit points) the kicks come seldomer and weaker, until it hangs there limp. Where its middle is
// and how far in it has been drawn is the ooze's (OozeRenderer.Inside).
public partial class DetailedUnits
{
    /// <summary>
    /// Someone inside an ooze: where their middle is (in the world, metres), how far in they are (0 as they are struck,
    /// 1 afloat inside), how much life is left in them (0..1), and seconds since they went in.
    /// </summary>
    public record struct JellyMotion(bool Held, Vector3 Middle, float In, float Life, float Since);

    /// <summary>Where the middle of the unit being placed is held (in the world, metres), and how far it is turned over and onto its side about that (radians), if an ooze has it.</summary>
    private (bool Held, Vector3 Middle, float Over, float Side) _jelly;

    private int _struggling, _limp, _strugglingNow, _limpNow, _jellyFrame;

    /// <summary>For scripted tests: the most swallowed at once drawn struggling, and hanging limp.</summary>
    public string DescribeJelly() => $"jelly_struggling={_struggling} jelly_limp={_limp}";

    /// <summary>Whether <paramref name="model"/> can be drawn struggling inside an ooze: a person, on bones.</summary>
    public bool Struggles(string model) => RigOf(model) is { Skel: { HasLegs: true, Rider: < 0 }, Fours: false };

    private void CountJelly(in JellyMotion g)
    {
        if (_jellyFrame != _frameNo) (_jellyFrame, _strugglingNow, _limpNow) = (_frameNo, 0, 0);
        if (Fighting(g.Life) > 0.35f) _struggling = Math.Max(_struggling, ++_strugglingNow);
        else _limp = Math.Max(_limp, ++_limpNow);
    }

    /// <summary>How hard one with this much <paramref name="life"/> left still fights to get out (0..1).</summary>
    private static float Fighting(float life) => Mathf.SmoothStep(0.08f, 0.6f, life);

    /// <summary>One shove or kick of a limb, drawn in and thrust out (0..1), in its own time (<paramref name="beats"/>); some are left out, and more the less it still has in it.</summary>
    private static float Shove(float beats, int id, int limb, float fight)
    {
        int n = (int)MathF.Floor(beats);
        if (Chance(id + limb * 131, n & 1023) > 0.25f + 0.75f * fight) return 0f;
        float t = beats - n;
        // Out at once, and drawn in again slowly through the slime.
        return t < 0.22f ? Mathf.SmoothStep(0f, 0.22f, t) : 1f - Mathf.SmoothStep(0.3f, 0.95f, t);
    }

    /// <summary>The pose of one in an ooze, over whatever else it was doing.</summary>
    private static void JellySkel(Skel sk, in Motion m, float time, int id, ref Pose j, ref Feel feel)
    {
        var g = m.Jelly;
        float k = Math.Clamp(g.In, 0f, 1f), fight = Fighting(g.Life), own = Chance(id, 3) * 7f;
        Quiet(ref j, 1f);
        j.AimA = j.AimB = 0f;
        // Taken hold of: bent back from it, both arms beating at the slime coming over its head.
        float beat = MathF.Sin(time * 17f + own);
        // Afloat: each limb in its own time, slower as it tires.
        float pace = 0.75f + 0.85f * fight, clock = time * pace + own;
        float a = Shove(clock * 1.05f, id, 0, fight) * (0.4f + 0.6f * fight), b = Shove(clock * 0.93f + 0.5f, id, 1, fight) * (0.4f + 0.6f * fight);
        float la = Shove(clock * 0.8f + 0.25f, id, 2, fight) * (0.35f + 0.65f * fight), lb = Shove(clock * 0.88f + 0.7f, id, 3, fight) * (0.35f + 0.65f * fight);
        float drift = MathF.Sin(time * 0.8f + own), drift2 = MathF.Sin(time * 0.63f + own * 1.7f), limp = 1f - fight;
        // What the arms do: drawn in against the chest and shoved out flat against the skin; or adrift over its head.
        var pushA = new ArmAt(-1.35f - 0.35f * a, 0.35f + 0.5f * a, -0.35f + 0.3f * a, 0.42f + 0.52f * a);
        var pushB = new ArmAt(-1.15f - 0.75f * b, 0.4f + 0.35f * b, -0.3f + 0.2f * b, 0.45f + 0.5f * b);
        var looseA = new ArmAt(-1.7f + 0.2f * drift, 0.55f + 0.12f * drift2, 0.1f, 0.72f);
        var looseB = new ArmAt(-1.1f + 0.25f * drift2, 0.7f + 0.1f * drift, 0.1f, 0.68f);
        var beatA = new ArmAt(-2.35f + 0.5f * beat, 0.45f, -0.1f, 0.78f);
        var beatB = new ArmAt(-2.2f - 0.5f * beat, 0.5f, -0.1f, 0.78f);
        void Arms(ref Pose p, in ArmAt left, in ArmAt right, float share)
        {
            SetArm(ref p.ArmA, ref p.SpreadA, ref p.SweepA, ref p.ReachA, ref p.ElbowA, ref p.AimA, ref p.BladeA, ref p.YawA, left, share);
            SetArm(ref p.ArmB, ref p.SpreadB, ref p.SweepB, ref p.ReachB, ref p.ElbowB, ref p.AimB, ref p.BladeB, ref p.YawB, right, share);
        }
        Arms(ref j, beatA, beatB, 1f);
        Arms(ref j, pushA, pushB, k);
        Arms(ref j, looseA, looseB, k * limp * limp);
        // Off its feet, its knees drawn up to its chest, and a leg kicked out straight.
        j.Loose = Mix(j.Loose, 1f, Mathf.SmoothStep(0f, 0.35f, k));
        float up = k * (1f - 0.55f * limp);
        j.LegA = Mix(0.1f, -1.45f + 0.95f * la + 0.12f * drift, up);
        j.LegB = Mix(-0.1f, -1.2f + 0.85f * lb + 0.12f * drift2, up);
        j.LegSpread = Mix(j.LegSpread, 0.16f + 0.1f * limp, k);
        j.KneeA = Mix(0.1f, 1f - 0.85f * la, up);
        j.KneeB = Mix(0.1f, 0.92f - 0.8f * lb, up);
        // Curled round itself, thrown about by its own kicking; its face turned up for air, then hanging.
        j.Lean = Mix(-0.22f + 0.08f * beat, 0.42f - 0.35f * Math.Max(a, b) + 0.05f * drift - 0.15f * limp, k);
        j.HipLean = Mix(-0.05f, -0.12f, k);
        j.Twist = Mix(0.18f * beat, 0.42f * (a - b) + 0.1f * drift2, k);
        j.HipTwist = 0.3f * (lb - la) * k;
        j.Roll = 0.16f * (b - a) * k;
        j.Nod = Mix(-0.45f, -0.3f * fight + 0.38f * limp + 0.1f * drift, k);
        j.Turn = Mix(0.25f * beat, 0.45f * MathF.Sin(time * 2.1f + own) * fight + 0.12f * drift, k);
        // Everything goes slowly through the slime.
        (feel.Arms, feel.Legs, feel.Body, feel.Head) = (Mix(19f, 11f, k), Mix(30f, 10f, k), Mix(17f, 8f, k), Mix(13f, 7f, k));
        (feel.ArmsDamp, feel.LegsDamp, feel.BodyDamp, feel.HeadDamp) = (0.95f, 1f, 1f, 0.95f);
    }

    /// <summary>How the one an ooze has is held in it: rolled slowly over about its middle, jerked round by its own kicking.</summary>
    private static (bool, Vector3, float, float) Afloat(in JellyMotion g, float time, int id)
    {
        if (!g.Held) return default;
        float k = Mathf.SmoothStep(0f, 1f, Math.Clamp(g.In, 0f, 1f)), fight = Fighting(g.Life), own = Chance(id, 3) * 7f;
        float over = 0.3f + 0.35f * MathF.Sin(g.Since * 0.42f + own) + 0.45f * (1f - fight) + 0.14f * fight * MathF.Sin(time * 3.3f + own);
        float side = 0.45f * MathF.Sin(g.Since * 0.33f + own * 1.6f) + 0.16f * fight * MathF.Sin(time * 2.7f + own * 2f);
        return (true, g.Middle, over * k, side * k);
    }

    /// <summary>Puts the root of one in an ooze where the ooze has it, turned over about its hips.</summary>
    private void Suspend(Skel sk, ref M3 root, ref Vector3 at)
    {
        root.TurnX(_jelly.Over);
        root.TurnZ(_jelly.Side);
        at = _jelly.Middle - root.Of(0f, sk.Centre.Y + 0.08f * sk.Height, 0f);
    }
}
