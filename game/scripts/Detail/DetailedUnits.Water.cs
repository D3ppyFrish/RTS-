using System;
using Godot;

namespace Rts.Game.Detail;

// Through water, which comes up to a man's waist: wading, leaning into it and shouldering through a side at a time, with
// what it carries held up out of the wet and the free arm out over the water; or, one that lives in water (the
// Reptilians, the merfolk), swimming: laid out along the surface with its head up, arms back along its sides, winding
// from side to side with its tail behind it. How deep it stands and whether it swims is worked out by UnitRenderer
// (UnitRenderer.Water.cs); the splashes and ripples round it are SplashRenderer's.
public partial class DetailedUnits
{
    /// <summary>How far over a swimmer is laid (radians): not quite flat, its head higher than its feet.</summary>
    private const float SwimPitch = 1.3f;

    /// <summary>The same for one with a fish's tail, which lies out behind it already as it stands: its back is bent forwards instead.</summary>
    private const float TailPitch = 0.4f;

    /// <summary>How far the unit being placed is laid over in the water (radians), and how far its hips are lifted to the surface from where they are as it stands (metres).</summary>
    private (float Over, float Rise) _afloat;

    /// <summary>Whether <paramref name="model"/> can be laid out to swim: a person, on bones, or one with a fish's tail for legs.</summary>
    public bool Swims(string model)
    {
        var rig = RigOf(model);
        return ClimbsWith(rig) is { Rider: < 0 } || rig is { Tail: true, Skel: not null };
    }

    /// <summary>Lays the root of a swimmer over about its hips, and brings them up to the surface.</summary>
    private void Float(Skel sk, M3 heading, ref M3 root, ref Vector3 at)
    {
        var (over, rise) = _afloat;
        if (over <= 0f) return;
        float mid = sk.Centre.Y;
        root.TurnX(over);
        at += heading.Of(0f, mid + rise, 0f) - root.Of(0f, mid, 0f);
    }

    /// <summary>One struck down as it swam: over onto its face, going under to lie on the bottom.</summary>
    private void Sink(Rig rig, Skel sk, Death death, M3 heading, ref M3 root, ref Vector3 at)
    {
        var (over, rise) = _afloat;
        float mid = sk.Centre.Y, t = death.Seconds;
        root.TurnX(Mix(over, LiesAt(death), Mathf.SmoothStep(0f, 0.8f, t)));
        // As high over the bottom as one that fell on land (PlaceSkel).
        float foot = 0.12f * rig.Size, bed = foot + RestsAt(sk, death with { Forward = true, Side = false }, rig.Size, foot);
        at += heading.Of(0f, Mix(mid + rise, bed, Mathf.SmoothStep(0.1f, 1.3f, t)), 0f) - root.Of(0f, mid, 0f);
    }

    /// <summary>How far over and how high a unit <paramref name="swim"/> of the way (0..1) into swimming lies, the water <paramref name="deep"/> metres over the ground it is over.</summary>
    private static (float Over, float Rise) Afloat(Rig rig, float swim, float deep)
    {
        if (swim <= 0f) return (0f, 0f);
        var sk = rig.Skel!;
        if (rig.Tail) return (TailPitch * swim, (deep - 0.12f * sk.Height - sk.Centre.Y) * swim);
        // Its back just out of the water.
        return (SwimPitch * swim, (deep - 0.05f * sk.Height - sk.Centre.Y) * swim);
    }

    /// <summary>The pose of one wading or swimming, over the walk and whatever else it is doing.</summary>
    private static void WaterSkel(Rig rig, Skel sk, in Motion m, float time, int id, float phase, ref Pose j, ref Pose g, ref Feel feel)
    {
        float leg = sk.LegLength, s = Math.Clamp(m.Stride, 0f, 1f);
        int free = 1 - sk.Weapon;
        float wside = SideOf(sk.Weapon), lside = SideOf(sk.Lead);
        float swim = Math.Clamp(m.Swim, 0f, 1f), wade = Math.Clamp(m.Wade, 0f, 1f) * (1f - swim);
        if (wade > 0f)
        {
            float cw = MathF.Cos(phase), k = wade * s;
            // Leaning into it, the hips and shoulders thrown further round with every step to push through.
            j.Lean += 0.13f * k * rig.Lean;
            j.HipLean += 0.06f * k * rig.Lean;
            j.Nod -= 0.12f * k;
            g.HipTwist *= 1f + 0.8f * k;
            g.Twist *= 1f + 0.35f * k;
            g.Roll -= 0.1f * lside * k * cw;
            g.X += 0.05f * leg * lside * k * MathF.Sin(phase);
            g.FootAY *= 1f + 0.4f * k;
            g.FootBY *= 1f + 0.4f * k;
            // Its arms up out of the water as far as nothing else needs them.
            float up = wade * (0.55f + 0.45f * s) * (1f - m.Fight) * (1f - Math.Max(m.Guard, m.Jolt)) * (1f - m.Flourish) * (1f - 0.6f * m.Flinch) * (1f - m.Bound) * (1f - m.Kneel);
            if (up > 0f)
            {
                float sway = 0.07f * MathF.Sin(time * 1.7f + id * 1.3f), pull = 0.32f * cw * s;
                var out_ = sk.Shield == free
                    ? new ArmAt(-1.65f + sway + 0.12f * pull, 0.15f, -0.5f, 0.62f, -MathF.PI / 2f + 0.5f * sway)
                    : new ArmAt(-0.8f + sway + pull, 0.95f + 0.1f * cw * s, 0.1f - 0.5f * pull, 0.8f, float.NaN, 0f, 0.3f);
                // A shield in front of its chest; a blade, a spear or a staff slanting up past its shoulder; a bow or whatever else it has just held up.
                var held = sk.Item[sk.Weapon] == Held.Rod
                    ? new ArmAt(-2.2f - sway - 0.15f * pull, 0.75f, 0f, 0.62f, -2.75f + 0.5f * sway, 0.2f, 0.45f)
                    : new ArmAt(-1.65f - sway - 0.3f * pull, 0.65f, 0.05f, 0.7f, float.NaN, 0f, 0.35f);
                SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, out_, up);
                SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, held, up);
                // The walk's own swing of them, gone.
                (g.ArmA, g.ArmB, g.ReachA, g.ReachB) = (g.ArmA * (1f - up), g.ArmB * (1f - up), g.ReachA * (1f - up), g.ReachB * (1f - up));
            }
        }
        if (swim > 0f)
        {
            // Laid out: nothing of the walk or of standing left, the legs trailing from the hips.
            Quiet(ref j, swim);
            float fast = Math.Clamp(m.Speed / 1.8f, 0.4f, 1.4f), wave = time * (3.6f + 3.2f * fast) + id * 2.1f;
            float side = MathF.Sin(wave), behind = MathF.Sin(wave - 0.9f), kick = MathF.Sin(wave * 2f);
            j.Loose = Mix(j.Loose, 1f, swim);
            if (rig.Tail)
            {
                // A fish's tail beats up and down behind it, the back giving with it so that the head goes straight on.
                float beat = 0.24f * behind;
                j.HipLean += beat * swim;
                j.Lean += (0.8f - 0.75f * beat) * swim;
                j.Y += 0.03f * sk.Height * side * swim;
            }
            else
            {
                // Winding from side to side, the hips (and the tail on them) following the shoulders, the feet kicking.
                j.Yaw += 0.13f * side * swim;
                j.Roll += -0.24f * side * swim;
                j.HipRoll += 0.3f * behind * swim;
                j.HipTwist += 0.12f * behind * swim;
                j.Lean -= 0.26f * swim;
                j.LegA = Mix(j.LegA, 0.05f + 0.2f * kick, swim);
                j.LegB = Mix(j.LegB, 0.05f - 0.2f * kick, swim);
                j.LegSpread = Mix(j.LegSpread, 0.1f, swim);
                j.KneeA = Mix(j.KneeA, 0.12f - 0.1f * kick, swim);
                j.KneeB = Mix(j.KneeB, 0.12f + 0.1f * kick, swim);
            }
            // Its eyes on where it is going, over the water.
            j.Nod -= 0.78f * swim;
            j.Turn += -0.12f * side * swim;
            // Arms back along its sides, whatever it holds trailing with them.
            float scull = 0.1f * MathF.Sin(wave);
            var trail = new ArmAt(0.3f, 0.3f + scull, 0f, 0.9f, float.NaN, 0f, 0.1f);
            // (one with a fish's tail points it ahead of it)
            var hold = sk.Item[sk.Weapon] == Held.Rod ? trail with { Blade = rig.Tail ? -2.95f : 0.12f, Spread = 0.28f - scull } : trail with { Spread = 0.3f - scull };
            SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, trail, swim);
            SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, hold, swim);
            feel.Root = Math.Max(feel.Root, 24f);
        }
    }
}
