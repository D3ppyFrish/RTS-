using System;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// How the walking dead move, for models rigged as people (<see cref="RigDef.Shambles"/>: the necromancer's risen dead, the
/// barrow wights). They do not march: one leg, not the same one for each of them, is no good and scrapes along behind,
/// the body lurching up over the other and dropping again; the head lolls, the arms reach out before them or hang and
/// swing late, and standing still they sway and now and then twitch. Only their walk and stance: they strike, are rocked
/// and fall as anyone does. A restless shade (<see cref="Motion.Drift"/>) does not walk at all: it hangs in the air,
/// leaning the way it goes, its legs trailing and its free hand out.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>The share of a whole cycle the good leg and the dragged one bear a shambler's weight.</summary>
    private const float GoodContact = 0.62f, BadContact = 0.26f;

    // The most of the walking dead drawn shambling and of shades drawn adrift in one frame, and the steps taken on a good leg.
    private int _shambling, _drifting, _lurches, _deadFrame, _shamblingNow, _driftingNow;

    /// <summary>For scripted tests: the most walking dead drawn shambling in one frame, the lurching steps they took, and the most shades drawn adrift.</summary>
    public string DescribeDead() => $"shambling={_shambling} lurches={_lurches} drifting={_drifting}";

    /// <summary>Counts one of the walking dead or a shade drawn this frame; <paramref name="stepped"/> if its good leg came down.</summary>
    private void CountDead(in Motion m, bool shambles, bool stepped)
    {
        if (_deadFrame != _frameNo) (_deadFrame, _shamblingNow, _driftingNow) = (_frameNo, 0, 0);
        if (m.Drift > 0f) _drifting = Math.Max(_drifting, ++_driftingNow);
        else if (shambles && m.Stride > 0.5f && m.Speed > 0.05f)
        {
            _shambling = Math.Max(_shambling, ++_shamblingNow);
            if (stepped) _lurches++;
        }
    }

    /// <summary>Whether a shambler's dragged leg is its leading one (<see cref="Role.LegA"/>'s side).</summary>
    private static bool DragsLead(int id) => Chance(id, 11) < 0.5f;

    /// <summary>The ground a shambler's whole step covers (metres), and how hard it lurches: hurried, it lurches on rather than runs.</summary>
    private static (float Stride, float Contact, float Run) ShambleAt(Skel sk, float speed)
    {
        float leg = Math.Max(0.05f, sk.LegLength);
        float run = Mathf.SmoothStep(0.3f, 1.05f, speed / MathF.Sqrt(9.8f * leg));
        return (leg * Mix(1.3f, 2.7f, run), GoodContact, run);
    }

    /// <summary>A shambler's walk, in place of a soldier's: its feet, hips and chest go straight to the stride (<paramref name="g"/>).</summary>
    private static void Shamble(Skel sk, Rig rig, in Motion m, int id, float phase, in (float Stride, float Contact, float Run) gait, ref Pose g)
    {
        float s = Math.Clamp(m.Stride, 0f, 1f), leg = sk.LegLength, run = gait.Run;
        bool lead = DragsLead(id);
        // The side of its good leg, and how far through that leg's step it is: its foot down from 0.
        float side = SideOf(sk.Lead) * (lead ? -1f : 1f);
        float u = phase / MathF.Tau;
        u -= MathF.Floor(u);
        float ub = u + 0.42f;
        if (ub >= 1f) ub -= 1f;
        var good = Step(u, gait.Stride, gait.Contact, leg * Mix(0.16f, 0.26f, run));
        // The other hardly leaves the ground, comes no further forward than the body and is left well behind.
        var bad = Step(ub, gait.Stride, BadContact, leg * 0.035f);
        float behind = bad.Forward * 0.9f - leg * Mix(0.2f, 0.34f, run);
        (float ay, float az) = lead ? (bad.Up, behind) : (good.Up, good.Forward);
        (float by, float bz) = lead ? (good.Up, good.Forward) : (bad.Up, behind);
        (g.FootAY, g.FootAZ, g.FootBY, g.FootBZ) = (ay * s, az * s, by * s, bz * s);
        // The dragged foot out to its side, the good one under the body.
        (g.FootAX, g.FootBX) = lead ? (0.05f * leg * s, -sk.Stance * 0.4f * s) : (-sk.Stance * 0.4f * s, 0.05f * leg * s);
        // Up and over the good leg, then down hard as the other takes the weight and cannot hold it.
        float over = MathF.Cos(MathF.Tau * (u - gait.Contact * 0.5f)), after = MathF.Cos(MathF.Tau * (u - gait.Contact * 0.5f - 0.16f));
        g.Y = -leg * s * (Mix(0.09f, 0.13f, run) - Mix(0.045f, 0.065f, run) * over);
        g.X = side * leg * s * (0.03f + 0.08f * over);
        g.HipRoll = side * 0.10f * over * s;
        g.HipTwist = -side * 0.16f * MathF.Cos(phase) * s;
        g.HipLean = Mix(0.05f, 0.1f, run) * s;
        g.Lean = Mix(0.12f, 0.22f, run) * s - 0.07f * after * s;
        g.Roll = -side * s * (0.05f + 0.14f * after);
        g.Twist = side * 0.12f * MathF.Cos(phase - 0.7f) * s;
        g.Tilt = side * 0.10f * after * s;
        g.Nod = 0.09f * after * s - 0.4f * (g.Lean + g.HipLean);
        // The arms swing a beat after the shoulders that carry them.
        float late = MathF.Cos(phase - 1.5f) * (1f - m.Fight) * (1f - m.Flourish) * (1f - Math.Max(m.Guard, m.Jolt)) * s;
        g.ArmA = 0.13f * late;
        g.ArmB = -0.17f * late;
    }

    /// <summary>How a shambler holds itself, walking or standing: bowed, its head lolling, its arms out before it or hanging.</summary>
    private static void Slouch(Skel sk, in Motion m, float time, int id, ref Pose j)
    {
        float s = Math.Clamp(m.Stride, 0f, 1f), still = 1f - s, ease = 1f - Math.Clamp(m.Fight, 0f, 1f);
        float side = SideOf(sk.Lead) * (DragsLead(id) ? -1f : 1f), leg = sk.LegLength;
        int free = 1 - sk.Weapon;
        // Swaying where it stands, the weight all on the good leg; a twitch of the head now and then.
        float sway = Mathf.Sin(time * 0.95f + id * 1.7f), slow = Mathf.Sin(time * 0.41f + id * 2.3f);
        float twitch = Mathf.SmoothStep(0.955f, 0.985f, Mathf.Sin(time * 0.8f + id * 2.9f)) * Mathf.Sin(time * 31f) * ease;
        j.X += side * leg * (0.07f + 0.05f * sway) * still * ease;
        j.HipRoll += side * 0.06f * still * ease;
        j.Roll -= side * (0.10f + 0.07f * sway) * still * ease;
        j.Lean += (0.17f + 0.04f * slow) * still * ease + 0.05f * m.Fight;
        j.Tilt += side * (0.30f + 0.06f * slow) * (0.4f + 0.6f * ease) + 0.12f * twitch;
        j.Nod += (0.12f * still + 0.03f) * ease;
        j.Turn = j.Turn * 0.5f + 0.16f * twitch;
        j.Y -= leg * 0.035f * still * ease;
        // One in three comes on with both arms out, one with the free one, one with neither; standing, they sink.
        float kind = Chance(id, 12), r = Chance(id, 13), groping = 0.07f * Mathf.Sin(time * 2.3f + id);
        float held = Mix(0.35f, 1f, s) * ease * (1f - Math.Max(m.Guard, m.Jolt)) * (1f - m.Flourish);
        var hang = new ArmAt(-0.28f, 0.12f, 0.05f, 0.94f);
        var reach = new ArmAt(-1.55f + 0.25f * r + groping, 0.04f, -0.08f, 0.99f);
        if (sk.Shield != free && sk.HasArm[free])
            SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, kind < 0.67f ? reach : hang, held);
        if (sk.Shield != sk.Weapon && sk.HasArm[sk.Weapon])
        {
            // A blade held out points ahead and droops; hanging, it trails.
            var arm = kind < 0.34f ? reach with { Pitch = reach.Pitch + 0.25f, Blade = -1.15f + groping } : hang with { Blade = -0.35f };
            SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, arm, held);
        }
    }

    /// <summary>A shade adrift (<see cref="Motion.Drift"/>): no steps, its legs hanging and trailing, its body leaning the way it goes.</summary>
    private static void Drift(Skel sk, in Motion m, float time, int id, ref Pose j)
    {
        float d = Math.Clamp(m.Drift, 0f, 1f), s = Math.Clamp(m.Stride, 0f, 1f), leg = sk.LegLength, ease = 1f - Math.Clamp(m.Fight, 0f, 1f);
        float wave = Mathf.Sin(time * 1.6f + id * 1.3f), late = Mathf.Sin(time * 1.6f + id * 1.3f - 1.1f);
        j.FootAX -= sk.Stance * 0.35f * d;
        j.FootBX -= sk.Stance * 0.35f * d;
        j.FootAY += leg * (0.10f + 0.03f * wave + 0.10f * s) * d;
        j.FootBY += leg * (0.05f + 0.03f * late + 0.07f * s) * d;
        j.FootAZ -= leg * (0.14f + 0.05f * wave + 0.42f * s) * d;
        j.FootBZ -= leg * (0.05f + 0.05f * late + 0.30f * s) * d;
        j.HipLean += (0.05f + 0.16f * s) * d;
        j.Lean += (0.04f + 0.14f * s) * d * ease;
        j.Nod -= 0.2f * s * d * ease;
        j.Roll += 0.05f * wave * d;
        j.HipTwist += 0.08f * late * d;
        int free = 1 - sk.Weapon;
        float held = d * ease * (1f - Math.Max(m.Guard, m.Jolt)) * (1f - m.Flourish);
        if (sk.Shield != free && sk.HasArm[free])
            SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA,
                new ArmAt(Mix(-0.35f, -1.3f, s) + 0.08f * wave, 0.2f, 0f, 0.9f), held * Mix(0.5f, 1f, s));
        // The blade let trail behind it as it goes.
        if (sk.HasArm[sk.Weapon])
            SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB,
                new ArmAt(0.45f + 0.06f * late, 0.3f, 0.1f, 0.95f, 0.75f), held * s);
    }
}
