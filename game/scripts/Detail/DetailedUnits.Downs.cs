using System;
using System.Runtime.InteropServices;
using Godot;

namespace Rts.Game.Detail;

// Knocked off its feet and getting up again (the core's CombatSystem.Knockdowns: a gore, a stampede, a boss's slam). It
// goes down as the dead do (Motion.Death: thrown over by the blow, onto its back or its face, a bounce), but it is alive:
// it comes to where it lies, a hand to its head, its knees drawn up, and then gets up with its whole body. From its back
// it sits up with a hand planted behind it, its feet drawn in under it, then a crouch, and it stands; from its face it
// pushes itself up on both hands, gets a knee under it, and stands. Its hips are carried from the one place to the next
// (GetUp), its feet stay on the ground once they are down, and its hands are planted on it (PlantHands); the rest is the
// pose, on its springs (DownSkel). Those with no such legs to get up on (beasts, a merman, one with a rider on its neck)
// go over and come back up the way they fell, faster. When and which way is UnitRenderer.Downs.cs's say.
public partial class DetailedUnits
{
    /// <summary>
    /// One knocked down but alive (see <see cref="Motion.Down"/>): how long (seconds) it has lain there since it landed (0
    /// for one struck dead as it lay, which no longer stirs) and how far it is through getting up (0..1).
    /// </summary>
    public readonly record struct Downed(float Lying, float Rise);

    /// <summary>Whether <paramref name="model"/> gets up from the ground on arms and legs of its own, rather than back the way it fell.</summary>
    public bool GetsUp(string model) => RigOf(model) is { Tail: false, Fours: false, Skel: { HasLegs: true, Rider: < 0 } };

    /// <summary>How tall <paramref name="model"/> stands (metres), 0 if it has no detailed version.</summary>
    public float Tall(string model) => RigOf(model)?.Size ?? 0f;

    /// <summary>The unit being placed is getting up off the ground: how far through it is (0 for one that is not), and how it lay.</summary>
    private (float Up, Death Lay) _getting;

    /// <summary>
    /// How far a unit <paramref name="e"/> (0..1) through getting up is from lying to sitting (or on hands and knees), from
    /// there to a crouch over its feet, and from that to standing.
    /// </summary>
    private static (float Sit, float Crouch, float Stand) Stages(float e) =>
        (Ease(Seg(e, 0f, 0.42f)), Ease(Seg(e, 0.34f, 0.72f)), Ease(Seg(e, 0.62f, 1f)));

    /// <summary>
    /// Brings <paramref name="root"/> and <paramref name="at"/> of a unit getting up from how it lay (as given) to standing:
    /// its hips go from where they lie by way of where they are as it sits or kneels, and crouches, turning upright.
    /// </summary>
    private void GetUp(Rig rig, Skel sk, in M3 heading, Vector3 pos, ref M3 root, ref Vector3 at)
    {
        var (sit, crouch, stand) = Stages(_getting.Up);
        var lay = _getting.Lay;
        float leg = sk.LegLength, high = sk.Centre.Y;
        float over = Toppled(lay.Seconds, LiesAt(lay));
        var hips = heading.T().Of(at + root.Of(sk.Centre) - pos);
        float tip;
        if (lay.Forward)
        {
            tip = Mix(Mix(Mix(over, 1.12f, sit), 0.42f, crouch), 0f, stand);
            hips = hips.Lerp(new Vector3(0f, 0.52f * high, 0.66f * leg), sit).Lerp(new Vector3(0f, 0.66f * high, 0.34f * leg), crouch);
        }
        else
        {
            tip = Mix(Mix(Mix(-over, -0.62f, sit), 0.3f, crouch), 0f, stand);
            hips = hips.Lerp(new Vector3(0f, Math.Max(0.32f * high, 0.13f * rig.Size), -0.62f * leg), sit).Lerp(new Vector3(0f, 0.52f * high, -0.24f * leg), crouch);
        }
        hips = hips.Lerp(sk.Centre, stand);
        root = heading;
        root.TurnX(tip);
        at = pos + heading.Of(hips) - root.Of(sk.Centre);
    }

    /// <summary>
    /// The pose of one knocked down (see the top of this file): <paramref name="j"/> as the fall has it, brought by way of
    /// lying there dazed, sitting up or pushing itself up, and a crouch to <paramref name="up"/>, how it would be standing.
    /// </summary>
    private static void DownSkel(Skel sk, in Motion m, in Pose up, float time, int id, ref Pose j, ref Feel feel)
    {
        if (m.Down is not { } down || m.Death is not { } lay) return;
        float leg = sk.LegLength, r1 = Chance(id, 1), r2 = Chance(id, 2);
        float off = SideOf(1 - sk.Weapon);
        // It comes to: from its back the knees draw up and a hand goes to its head, which it rocks from side to side; on its
        // face it draws its elbows in under it, a knee up beside it, and lifts its head and shakes it.
        float l = Ease(Seg(down.Lying, 0.1f, 0.5f)) * (1f - Seg(down.Rise, 0f, 0.3f));
        if (l > 0f)
        {
            float daze = MathF.Sin(time * 5.2f + id * 1.7f);
            if (lay.Forward)
            {
                var under = new ArmAt(-1.75f, 0.75f, 0.1f, 0.5f, float.NaN, 0f, 0.7f);
                SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, under, l);
                SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, under with { Reach = 0.7f }, 0.8f * l);
                j.Nod = Mix(j.Nod, -0.35f, l);
                j.Turn = Mix(j.Turn, 0.3f * daze, l);
                j.LegA = Mix(j.LegA, -0.2f, l);
                j.KneeA = Mix(j.KneeA, 0.7f, l);
                j.LegSpread = Mix(j.LegSpread, 0.3f, l);
            }
            else
            {
                // (One with a shield on that arm lets it lie on its breast.)
                SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA,
                    sk.Shield >= 0 && sk.Shield != sk.Weapon ? new ArmAt(-0.45f, 0.25f, -0.4f, 0.7f, -1.35f, 0f, 0.4f) : new ArmAt(-2.35f, 0.15f, -0.35f, 0.62f, float.NaN, 0f, 0.9f), l);
                j.Nod = Mix(j.Nod, 0.22f, l);
                j.Turn = Mix(j.Turn, 0.35f * daze, l);
                j.LegA = Mix(j.LegA, -0.12f, l);
                j.LegB = Mix(j.LegB, -0.05f, l);
                j.KneeA = Mix(j.KneeA, 0.75f + 0.25f * r1, l);
                j.KneeB = Mix(j.KneeB, 0.25f + 0.4f * r2 + 0.15f * daze, l);
            }
            j.Roll += 0.07f * MathF.Sin(time * 3.1f + id) * l;
        }
        if (down.Rise <= 0f) return;
        var (sit, crouch, stand) = Stages(down.Rise);
        Pose first = j, then = j;
        first.Loose = then.Loose = 0f;
        first.Roll = then.Roll = first.HipLean = then.HipLean = first.HipTwist = then.HipTwist = first.HipRoll = then.HipRoll = 0f;
        first.X = first.Y = first.Z = then.X = then.Y = then.Z = 0f;
        first.FootAX = first.FootBX = then.FootAX = then.FootBX = 0.05f * leg;
        first.FootAY = first.FootBY = then.FootAY = then.FootBY = 0f;
        first.Tilt = then.Tilt = 0f;
        if (lay.Forward)
        {
            // On its hands and knees, a foot brought up under it; then up on that foot, a hand on the knee.
            (first.FootAZ, first.FootBZ) = (0.3f * leg, -0.14f * leg);
            first.FootAY = 0.1f * leg * MathF.Sin(MathF.PI * crouch);
            (first.Lean, first.Twist, first.Nod, first.Turn) = (-0.08f, 0f, -0.55f, 0f);
            var down1 = new ArmAt(-1.3f, 0.2f, 0f, 0.9f);
            Arms(ref first, down1, down1 with { Blade = -1.57f - 1.05f });
            (then.FootAZ, then.FootBZ) = (0.62f * leg, -0.14f * leg);
            (then.Lean, then.Twist, then.Nod, then.Turn) = (0.3f, 0f, -0.42f, 0f);
            Arms(ref then, new ArmAt(-0.75f, 0.12f, -0.1f, 0.72f), new ArmAt(-0.55f, 0.3f, 0.1f, 0.85f));
        }
        else
        {
            // Sitting up, a hand behind it and its weapon out before it for balance; then folded over its feet, pushing off.
            (first.FootAZ, first.FootBZ) = (0.02f * leg, -0.1f * leg);
            (first.Lean, first.Twist, first.Nod, first.Turn) = (0.62f, -0.25f * off, -0.05f, 0f);
            Arms(ref first, new ArmAt(0.6f, 0.45f, 0f, 0.92f), new ArmAt(-1.0f, 0.4f, 0.1f, 0.85f));
            (then.FootAZ, then.FootBZ) = (0.12f * leg, -0.16f * leg);
            (then.Lean, then.Twist, then.Nod, then.Turn) = (0.42f, 0f, -0.42f, 0f);
            Arms(ref then, new ArmAt(-0.1f, 0.5f, 0.1f, 0.85f), new ArmAt(-0.85f, 0.35f, 0f, 0.8f));
        }
        Blend(ref j, in first, sit);
        Blend(ref j, in then, crouch);
        Blend(ref j, in up, stand);
        feel = new Feel
        {
            Legs = 26f, Body = 17f, Head = 13f, Arms = 18f, Root = 30f,
            LegsDamp = 0.95f, BodyDamp = 0.85f, HeadDamp = 0.62f, ArmsDamp = 0.75f, RootDamp = 1f,
        };
    }

    /// <summary>How hard the beast or crawler being placed kicks as it lies knocked over (0..1), and on what clock (seconds).</summary>
    private (float K, float Time) _kick;

    /// <summary>One on its side or its back kicks from the moment it has come to until it is well on its way up.</summary>
    private static (float K, float Time) KickOf(in Motion m, float time, int id) =>
        m.Down is { } down ? (Ease(Seg(down.Lying, 0.04f, 0.22f)) * (1f - Ease(Seg(down.Rise, 0.35f, 0.75f))), time + id * 0.37f) : default;

    /// <summary>
    /// A beast knocked over onto its side but alive: its head thrown up off the ground again and again, its back working
    /// and its tail lashing as its legs run (see <see cref="_kick"/>); then it rolls up with its head flung high and its legs
    /// gathered under it, and stands. Its rider holds on, thrown about, and rights himself as it comes up.
    /// </summary>
    private static void DownBeast(Beast b, Downed down, float time, int id, ref BeastPose j, ref Feel feel)
    {
        float side = FallsTo(id), at = time + id * 0.37f;
        float l = Ease(Seg(down.Lying, 0.04f, 0.25f)) * (1f - Ease(Seg(down.Rise, 0.4f, 0.9f)));
        float heave = MathF.Sin(at * 7.5f), up = 0.5f + 0.5f * heave;
        j.NeckYaw = Mix(j.NeckYaw, side * (0.12f + 0.5f * up), l);
        j.NeckPitch = Mix(j.NeckPitch, -0.2f, l);
        j.HeadYaw = Mix(j.HeadYaw, side * 0.25f * up, l);
        j.Bend = Mix(j.Bend, side * (0.02f + 0.14f * up), l);
        j.Arch = Mix(j.Arch, -0.07f - 0.1f * heave, l);
        j.TailYaw = Mix(j.TailYaw, 0.7f * MathF.Sin(at * 11f), l);
        // Coming up: the legs gathered under it, head first.
        float gather = MathF.Sin(MathF.PI * Seg(down.Rise, 0.05f, 0.95f));
        j.Fold = Mix(j.Fold, 0.85f, 0.8f * gather);
        j.Splay = Mix(j.Splay, 0.25f, 0.6f * gather);
        j.NeckPitch -= 0.3f * gather;
        j.Pitch -= 0.12f * gather;
        if (b.Rider >= 0)
        {
            j.RiderPitch = Mix(j.RiderPitch, 0.35f + 0.12f * heave, 0.8f * l);
            j.RiderRoll -= side * 0.14f * up * l;
            j.RiderHeadPitch = Mix(j.RiderHeadPitch, -0.1f, l);
            j.RiderHeadYaw = Mix(j.RiderHeadYaw, 0.25f * MathF.Sin(at * 5f), l);
        }
        feel = new Feel
        {
            Legs = 26f, Body = 18f, Head = 16f, Arms = 12f, Root = 24f,
            LegsDamp = 0.8f, BodyDamp = 0.7f, HeadDamp = 0.55f, ArmsDamp = 0.45f, RootDamp = 0.9f,
        };
    }

    /// <summary>One on many legs knocked onto its back but alive: rocking from side to side to get a hold, its head and claws snapping up at the air, till it has rolled over again.</summary>
    private static void DownCrawler(Downed down, float time, int id, ref CrawlerPose j, ref Feel feel)
    {
        float at = time + id * 0.37f;
        float l = Ease(Seg(down.Lying, 0.04f, 0.25f)) * (1f - Ease(Seg(down.Rise, 0.3f, 0.8f)));
        float rock = MathF.Sin(at * 6.5f);
        j.Roll += 0.3f * rock * l;
        j.Sway = Mix(j.Sway, 0.12f * MathF.Sin(at * 4.3f), l);
        j.HeadPitch = Mix(j.HeadPitch, 0.35f + 0.25f * MathF.Sin(at * 9f), l);
        j.HeadYaw = Mix(j.HeadYaw, 0.4f * rock, l);
        j.AbdomenPitch = Mix(j.AbdomenPitch, 0.2f + 0.2f * MathF.Sin(at * 8f + 1f), l);
        j.AbdomenYaw = Mix(j.AbdomenYaw, -0.3f * rock, l);
        (j.ClawLiftL, j.ClawLiftR) = (Mix(j.ClawLiftL, 0.4f * MathF.Sin(at * 12f), l), Mix(j.ClawLiftR, 0.4f * MathF.Sin(at * 12f + 2f), l));
        feel = new Feel
        {
            Legs = 28f, Body = 18f, Head = 16f, Arms = 14f, Root = 24f,
            LegsDamp = 0.8f, BodyDamp = 0.75f, HeadDamp = 0.6f, ArmsDamp = 0.6f, RootDamp = 0.9f,
        };
    }

    /// <summary>Sets both arms of a pose: the free one and the one with its weapon.</summary>
    private static void Arms(ref Pose j, ArmAt free, ArmAt weapon)
    {
        SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, free, 1f);
        SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, weapon, 1f);
    }

    /// <summary>Brings every number of <paramref name="j"/> <paramref name="k"/> (0..1) of the way to <paramref name="to"/>'s.</summary>
    private static void Blend(ref Pose j, in Pose to, float k)
    {
        if (k <= 0f) return;
        var at = MemoryMarshal.CreateSpan(ref j.FootAX, Pose.Count);
        var end = MemoryMarshal.CreateReadOnlySpan(in to.FootAX, Pose.Count);
        for (int n = 0; n < Pose.Count; n++) at[n] += (end[n] - at[n]) * k;
    }

    /// <summary>
    /// Plants the hands of one getting up on the ground (as those at work are brought to theirs: <see cref="_held"/>): the
    /// free one behind it as it sits up from its back, both of them before it as it pushes itself up from its face.
    /// </summary>
    private void PlantHands(Skel sk, in Motion m, Vector3 pos, float yaw)
    {
        if (m.Down is not { } down || m.Death is not { } lay) return;
        float e = down.Rise, leg = sk.LegLength, tall = sk.Height;
        float k = lay.Forward ? Ease(Seg(e, 0f, 0.16f)) * (1f - Ease(Seg(e, 0.42f, 0.62f))) : Ease(Seg(e, 0.04f, 0.24f)) * (1f - Ease(Seg(e, 0.44f, 0.66f)));
        if (k <= 0f) return;
        var heading = M3.Heading(yaw);
        for (int side = 0; side < 2; side++)
        {
            bool free = side != sk.Weapon;
            if (!sk.HasArm[side] || !lay.Forward && !free) continue;
            float x = SideOf(side);
            var spot = lay.Forward ? new Vector3(x * 0.2f * tall, 0.03f * tall, 0.66f * leg + 0.36f * tall) : new Vector3(x * 0.24f * tall, 0.03f * tall, -0.62f * leg - 0.26f * tall);
            var hold = pos + heading.Of(spot);
            float by = lay.Forward && !free ? 0.8f * k : k;
            if (side == 0) (_held.At0, _held.Hold0) = (hold, by);
            else (_held.At1, _held.Hold1) = (hold, by);
        }
    }
}
