using System;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// A wyvern on the ground (<see cref="RigDef.Fours"/>; the dragon, issue #578). It is rigged as a person is, so that its
/// arms are its wings and beat as the harpy's do in the air (<c>Flap</c>), but on the ground it goes on all fours as a
/// bat or a pterosaur does: its body tipped forward level over its hind legs, its long neck held out in front with
/// the head up and looking ahead, the tail lifted off the ground behind, and the wrists of its folded wings planted
/// on the ground before its shoulders as forefeet (<see cref="Planted"/>), the wing hide trailing back along its
/// flanks. It walks with its forefeet stepping against its hind feet, each a diagonal pair, and fights as a beast:
/// it rears back on its hind legs with its wings flung open and its head drawn back, then throws itself down on what
/// it strikes, claws first and jaws snapping (<see cref="WyvernBlow"/>). Over a kill it rears up and roars. Taking
/// off and landing are the same pose eased into the flying one as <see cref="Motion.Fly"/> comes and goes.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>How far a wyvern on all fours tips its hips and its chest forward (radians), and how far its hips sink (leg lengths).</summary>
    private const float FoursHipLean = 0.35f, FoursChestLean = 1.05f, FoursSink = 0.32f;

    /// <summary>
    /// Where a wyvern's forefeet are planted, from its shoulders: out to its side and forward (arm lengths), and how
    /// high its wrist is held over the soles of its hind feet (its height): the fist below it rests on the ground.
    /// </summary>
    private const float ForeOut = 0.2f, ForeAhead = 0.12f, ForeUp = 0.03f;

    /// <summary>
    /// The pose of a wyvern (<see cref="RigDef.Fours"/>) on the ground, put over what <see cref="AimSkel"/> has made of
    /// <paramref name="m"/> so far (its walk in <paramref name="g"/>, the rest in <paramref name="j"/>), as far as it is
    /// not up in the air. It stands, walks and fights here rather than as a person.
    /// </summary>
    private static void OnAllFours(Skel sk, Rig rig, in Motion m, float time, int id, float phase,
        in (float Stride, float Contact, float Run) gait, ref Pose j, ref Pose g, ref Feel feel)
    {
        float ground = 1f - Math.Clamp(m.Fly, 0f, 1f);
        if (ground <= 0f) return;
        float leg = sk.LegLength, size = rig.Size;
        float s = Math.Clamp(m.Stride, 0f, 1f);
        // Tipped forward level over its hind legs, which crouch under it; the tail goes up behind with the hips.
        float hip = FoursHipLean, chest = FoursChestLean, sink = FoursSink * leg, nod = 0f, plant = 1f;
        float ahead = 0f, z = 0f, y = 0f, turn = 0f, roll = 0f;
        // Breathing deep and slow, and its head weaving low on its long neck, looking about.
        float breath = Mathf.Sin(time * 1.3f + id * 1.1f);
        float weave = Mathf.Sin(time * 0.71f + id * 0.7f) + 0.5f * Mathf.Sin(time * 1.63f + id * 2.3f);
        chest += 0.03f * breath;
        nod += 0.06f * breath;
        turn += 0.28f * weave * (1f - 0.6f * s);
        // The wings, as far as they are not planted: folded close against its flanks.
        var folded = new ArmAt(-0.35f, 0.25f, 0f, 0.55f);
        ArmAt wings = folded;
        float lift = 0f;
        // Fighting: rearing up and throwing itself down on what it strikes.
        bool moving = WyvernMove(sk, in m, time, id, ref feel, out var move);
        if (m.Fight > 0f || m.Flourish > 0f || moving)
        {
            var (rear, lunge) = moving ? (move.Rear, move.Lunge) : WyvernBlow(in m, time, id, ref feel);
            float f = moving ? 1f : Math.Max(m.Fight, m.Flourish);
            // Over a kill it rears up as high as it goes and roars at the sky, its wings spread wide.
            float roar = Math.Clamp(m.Flourish, 0f, 1f);
            rear = Math.Max(rear, roar);
            bool heavy = m.Blow + 1 == m.Finisher || m.Blow == m.Finisher;
            // At the ready: crouched lower, its head down and thrust out at the foe, wings half open over its back.
            float ready = f * (1f - rear) * (1f - lunge);
            sink += 0.06f * leg * ready;
            nod += 0.22f * ready;
            turn *= 1f - 0.7f * f;
            wings = ArmAt.Between(folded, new ArmAt(-1.25f, 0.95f, 0f, 0.8f), 0.5f * ready);
            // Reared back on its hind legs: the body up near upright, wings flung open and up, head drawn back to strike.
            if (rear > 0f)
            {
                float r = rear * (heavy ? 1.1f : 0.85f) * f;
                hip -= 0.55f * r;
                chest -= 0.85f * r;
                sink -= 0.2f * leg * r;
                z -= 0.12f * size * r;
                nod -= Mix(0.35f, 0.75f, roar) * r;
                plant = 1f - Math.Min(1f, rear * 1.4f);
                wings = ArmAt.Between(wings, new ArmAt(-2.3f + 0.12f * Mathf.Sin(time * 9f + id), 1.25f, 0.15f, 0.97f), Math.Min(1f, rear * 1.3f));
            }
            // Thrown down on the foe: claws slammed into the ground ahead of it, neck shot forward, jaws at it.
            if (lunge > 0f)
            {
                float l = lunge * f;
                hip += 0.12f * l;
                chest += (heavy ? 0.42f : 0.3f) * l;
                sink += 0.1f * leg * l;
                z += 0.2f * size * l;
                nod += 0.3f * l;
                ahead += 0.45f * l;
                roll += 0.06f * l * (Chance(id + m.Blow, 5) < 0.5f ? 1f : -1f);
            }
        }
        // One of its telegraphed moves (DetailedUnits.Moves.cs): the rest of it.
        if (moving)
        {
            (nod, turn, sink) = (nod + move.Nod, turn + move.Turn, sink + move.Sink * leg);
            j.Yaw += move.Yaw * ground;
            if (move.Wings > 0f)
            {
                plant *= 1f - move.Wings;
                wings = ArmAt.Between(wings, new ArmAt(-1.75f, 1.2f, 0.2f, 0.97f), move.Wings);
            }
        }
        // Rocked by a blow, it is thrown back off its forefeet; dying, it falls as the falling has it (DyingSkel, after this).
        if (m.Flinch > 0f) plant *= 1f - 0.5f * m.Flinch;
        if (m.Death is { Seconds: > 0f }) plant = 0f;
        float c = ground;
        j.HipLean += hip * c;
        j.Lean += chest * c;
        j.Y -= sink * c;
        j.Y += y * c;
        j.Z += z * c;
        j.Roll += roll * c;
        // The head held up level to look where it goes however far the neck is tipped, a little high.
        j.Nod = Mix(j.Nod, -(hip + chest) + 0.05f + nod, c);
        j.Turn = Mix(j.Turn, turn, c);
        // Its arms are its forelegs: planted, and between steps or reared up, its wings.
        SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, wings, c);
        SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, wings, c);
        j.Plant = plant * c;
        j.HandAZ = j.HandBZ = ahead * c;
        j.HandAY = j.HandBY = lift * c;
        if (s > 0f && sk.HasLegs)
        {
            // Walking: each forefoot steps with the hind foot on the other side, carried back along the ground as the
            // hind feet are, so neither slides; the arms do not swing as a person's do.
            float u = phase / MathF.Tau + 0.5f;
            u -= MathF.Floor(u);
            float ub = u + 0.5f;
            if (ub >= 1f) ub -= 1f;
            float step = leg * Mix(0.2f, 0.32f, gait.Run);
            var a = Step(u, gait.Stride, gait.Contact, step);
            var b = Step(ub, gait.Stride, gait.Contact, step);
            (g.HandAY, g.HandAZ) = (a.Up * s * c, a.Forward * s * c);
            (g.HandBY, g.HandBZ) = (b.Up * s * c, b.Forward * s * c);
            g.ArmA *= 1f - c;
            g.ArmB *= 1f - c;
            g.ReachA *= 1f - c;
            g.ReachB *= 1f - c;
            // A beast's back does not twist against its hips as a person's chest does; its shoulders roll with the step.
            g.Twist *= 1f - 0.7f * c;
            g.Roll += 0.05f * s * c * MathF.Cos(phase);
            g.Nod -= g.Lean * 0.5f * c;
        }
        // Heavy: the body follows a little slower, the forefeet as firmly as the hind.
        feel.Body = Mix(feel.Body, 13f, c);
    }

    /// <summary>
    /// How far a wyvern is into rearing back for a blow (0..1) and into throwing itself down with it (0..1), now: it
    /// rears over the wind-up, comes down on the blow and is held there a moment, then settles back to the ready.
    /// </summary>
    private static (float Rear, float Lunge) WyvernBlow(in Motion m, float time, int id, ref Feel feel)
    {
        if (m.Fight <= 0f) return (0f, 0f);
        float period = Math.Max(0.4f, m.Period);
        float wind = Math.Min(0.7f, 0.45f * period), follow = Math.Min(0.6f, 0.4f * period);
        const float Lead = 0.08f, Hold = 0.12f;
        if (m.Since < follow && (m.Since < Hold || m.Until > wind))
        {
            if (m.Since < Hold)
            {
                (feel.Arms, feel.ArmsDamp, feel.Body, feel.BodyDamp, feel.Root) = (36f, 0.65f, 24f, 0.7f, 30f);
                return (0f, 1f);
            }
            return (0f, 1f - Ease(Seg(m.Since, Hold, follow)));
        }
        if (m.Until <= 0f) return (0.25f + 0.05f * Mathf.Sin(time * 4f + id), 0f); // waiting half reared, swaying
        if (m.Until <= Lead)
        {
            (feel.Arms, feel.ArmsDamp, feel.Body, feel.BodyDamp, feel.Root) = (36f, 0.65f, 24f, 0.7f, 30f);
            return (0f, 1f);
        }
        if (m.Until <= wind) return (Ease(Seg(wind - m.Until, 0f, (wind - Lead) * 0.85f)), 0f);
        return (0f, 0f);
    }

    /// <summary>
    /// A wyvern's arm as a foreleg (<see cref="Pose.Plant"/>): <paramref name="way"/> and <paramref name="reach"/>
    /// (in the chest's frame) turned towards the wrist planted on the ground before its shoulder, as far as it is
    /// planted, so the fist under it rests on the ground wherever the body is. <paramref name="a"/>: the free arm.
    /// </summary>
    private static void Planted(Skel sk, int side, bool a, in Pose j, in M3 chest, Vector3 waist, ref Vector3 way, ref float reach)
    {
        ref var arm = ref sk.Arm[side];
        float x = SideOf(side), length = arm.L1 + arm.L2;
        var shoulder = waist + chest.Of(arm.Root - sk.Waist);
        float soles = Math.Min(sk.Leg[0].End.Y, sk.Leg[1].End.Y);
        var wrist = new Vector3(shoulder.X + x * ForeOut * length, soles + ForeUp * sk.Height + (a ? j.HandAY : j.HandBY),
            shoulder.Z + ForeAhead * length + (a ? j.HandAZ : j.HandBZ) * length);
        var to = chest.T().Of(wrist - shoulder);
        float gone = to.Length();
        if (gone < 1e-4f) return;
        float p = Math.Clamp(j.Plant, 0f, 1f);
        way = way.Slerp(to / gone, p).Normalized();
        reach = Mix(reach, Math.Clamp(gone / length, 0.25f, 1f), p);
    }

    /// <summary>
    /// The elbow of a wyvern's planted arm (<see cref="Planted"/>) pointing up and back, out a little, as a bat's does
    /// walking on its wrists: the folded wing then stands up over its shoulder in a peak and its hide lies back along its
    /// flank, rather than hanging down off the arm like a cape. <paramref name="perp"/> is the way the elbow points
    /// square to the arm (the chest's frame), turned that way as far as the arm is planted.
    /// </summary>
    private static void FoldedElbow(float x, Vector3 way, Vector3 other, in M3 chest, float plant, ref Vector3 perp, ref float swivel)
    {
        float p = Math.Clamp(plant, 0f, 1f);
        var up = chest.T().Of(new Vector3(x * ElbowOut, 1f, -ElbowBack).Normalized());
        var folded = Across(up, way, other);
        perp = perp.Slerp(folded, p).Normalized();
        swivel *= 1f - p;
    }

    /// <summary>How far out to its side and back a planted arm's elbow points, for each of it pointing up.</summary>
    private const float ElbowOut = 0.35f, ElbowBack = 0.7f;
}
