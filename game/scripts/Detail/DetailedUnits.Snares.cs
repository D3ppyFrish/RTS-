using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;

namespace Rts.Game.Detail;

// Caught: in a spider's web, by the Elves' grasping roots, fast in the ice or down in quicksand (the core's
// UnitStore.Webbed, Entangled and Frozen, and the block underfoot). One held fights to get out in bouts: it gathers
// itself, heaves until it trembles, and lets go. In a web it drags at the silk with both hands and wades on bent into the
// pull; by the roots it tears at them with its hands and then rears up to wrench a leg out, first the one and then the
// other; in the sand it goes on with its arms out wide, hauling each knee up; in the ice it stays as it was struck. As it
// comes free it bursts out of it with its arms flung wide, and one out of the ice stands and shivers. The silk and the
// roots themselves are CombatRenderer.Snares.cs's, drawn round where the body is (Tied); what holds each is
// UnitRenderer.Snares.cs's say.
public partial class DetailedUnits
{
    public enum SnareKind { None, Web, Roots, Ice, Sand, Stone }

    /// <summary>
    /// What holds a unit: how fast (<paramref name="Hold"/>, 0..1), the seconds since it was caught and until it is let
    /// go, and the seconds since it came free (long, for one that has not).
    /// </summary>
    public readonly record struct Snare(SnareKind Kind, float Hold, float Since, float Left, float Freed)
    {
        public bool Any => Kind != SnareKind.None && (Hold > 0f || Freed < FreeSeconds);
    }

    /// <summary>How long (seconds) one that has come free takes over it.</summary>
    public const float FreeSeconds = 0.65f;

    /// <summary>
    /// Where the body of one that is held is, for what is wound round it (in the world, metres): each ankle and knee, its
    /// hips, its waist, the middle of its breast, its fists and its head; which way is forward and to its side for its
    /// chest; half of how wide and how deep its body is, and how tall it is altogether. A <paramref name="Beast"/> lies
    /// along from its <paramref name="Hips"/> to its <paramref name="Breast"/> on four legs (its forelegs, then its hind
    /// legs), <paramref name="Deep"/> being half of how high its body is, and its "fists" are its flanks.
    /// </summary>
    public readonly record struct Tie(int Id, Snare Snare, Vector3 Foot0, Vector3 Knee0, Vector3 Foot1, Vector3 Knee1, Vector3 Hips, Vector3 Waist, Vector3 Breast,
        Vector3 Hand0, Vector3 Hand1, Vector3 Head, Vector3 Ahead, Vector3 Aside, float Wide, float Deep, float Tall, bool Beast)
    {
        public Vector3 Foot2 { get; init; }
        public Vector3 Knee2 { get; init; }
        public Vector3 Foot3 { get; init; }
        public Vector3 Knee3 { get; init; }
        /// <summary>Whether it is known how a beast's back lies: where its tail, its neck and its head join.</summary>
        public bool Spined { get; init; }
        public Vector3 Rump { get; init; }
        public Vector3 Withers { get; init; }
        public Vector3 Skull { get; init; }
        /// <summary>Whether someone rides it, and where that rider's hips and neck are.</summary>
        public bool Ridden { get; init; }
        public Vector3 Seat { get; init; }
        public Vector3 RiderNeck { get; init; }
        public int Legs => Beast ? 4 : 2;
        public (Vector3 Foot, Vector3 Knee) Leg(int n) => n switch { 0 => (Foot0, Knee0), 1 => (Foot1, Knee1), 2 => (Foot2, Knee2), _ => (Foot3, Knee3) };
        /// <summary>The middle of it: a person's hips, a beast's belly.</summary>
        public Vector3 Middle => Beast ? (Hips + Breast) * 0.5f : Hips;
    }

    /// <summary>What holds the beast being placed, and whether <see cref="PlaceBeast"/> is to note where its body is (for that, or for the flames on it).</summary>
    private Snare _snare;
    private bool _tie;

    /// <summary>Those held (or just come free), and those on fire (DetailedUnits.Burns.cs), as they were drawn this frame.</summary>
    public readonly List<Tie> Tied = new();

    /// <summary>Whether <paramref name="model"/> goes on four legs or more, or has whoever rides it on such a beast.</summary>
    public bool OnFourLegs(string model) => RigOf(model) is { } rig && (rig.Beast is { TwoLegged: false } || rig.Crawler != null);

    /// <summary>For scripted tests: heaves made against web, roots and sand so far, and units held stiff in ice.</summary>
    private int _heaves, _iced;
    public string DescribeSnares() => $"heaves={_heaves} held_stiff={_iced}";

    /// <summary>The bout one held for <paramref name="since"/> seconds is in: how hard it pulls (0..1), and how many it has made.</summary>
    private static (float Pull, int Bout) Heaving(int id, float since)
    {
        float every = 0.95f + 0.45f * Chance(id, 51), at = Math.Max(0f, since) / every + 0.2f * Chance(id, 52);
        int n = (int)at;
        float u = at - n;
        return (Ease(Seg(u, 0.08f, 0.3f)) * (1f - Ease(Seg(u, 0.66f, 0.92f))), n);
    }

    /// <summary>Counts the bouts of one held, by the seconds since it was caught last frame and now.</summary>
    public void CountHeaves(int id, float was, float now)
    {
        if (now > was && Heaving(id, was).Pull < 0.5f && Heaving(id, now).Pull >= 0.5f) _heaves++;
    }

    /// <summary>How far one that came free <paramref name="freed"/> seconds ago is flung open by it (0..1).</summary>
    private static float Burst(float freed) => freed >= FreeSeconds ? 0f : Ease(Seg(freed, 0f, 0.12f)) * (1f - Ease(Seg(freed, 0.26f, FreeSeconds)));

    /// <summary>The stride of one that drags what holds it along: short and slow to leave the ground.</summary>
    private static (float Stride, float Contact, float Run) Dragging(in (float Stride, float Contact, float Run) gait, float hold) =>
        (gait.Stride * (1f - 0.3f * hold), Mix(gait.Contact, 0.72f, hold), gait.Run * (1f - hold));

    /// <summary>The pose of a person who is held, over what it is doing (see the top of this file).</summary>
    private static void SnareSkel(Rig rig, Skel sk, in Motion m, float time, int id, float phase, ref Pose j, ref Pose g, ref Feel feel)
    {
        var snare = m.Snare;
        float k = Math.Clamp(snare.Hold, 0f, 1f), s = Math.Clamp(m.Stride, 0f, 1f), leg = sk.LegLength, size = rig.Size;
        // One in a fight, at work or with its hands full has other things to do with its hands.
        float busy = Math.Clamp(m.Fight + m.Hold0 + m.Hold1 + m.Guard, 0f, 1f), hands = 1f - busy;
        var (pull, bout) = Heaving(id, snare.Since);
        float way = ((bout + id) & 1) == 0 ? 1f : -1f, tremble = pull * MathF.Sin(time * 41f + id * 1.7f), slack = 1f - pull;
        // A shield on its free arm is swung edge on or before it, never held out flat like a tray.
        bool shield = sk.Shield >= 0 && sk.Shield != sk.Weapon;
        ArmAt Free(in ArmAt open, in ArmAt shielded) => shield ? shielded : open;
        if (k > 0f)
        {
            switch (snare.Kind)
            {
                case SnareKind.Web:
                {
                    // Bowed under it and dragging at it, one hand and then the other hauling the silk off its chest.
                    float walk = s * k, up = k * hands;
                    j.Y -= (0.09f + 0.05f * pull) * leg * k;
                    j.Lean = Mix(j.Lean, Mix(0.16f + 0.1f * slack, 0.42f, s) * rig.Lean, k * (0.35f + 0.65f * hands));
                    j.Twist += (0.42f * way * pull + 0.03f * tremble) * k * (0.3f + 0.7f * hands);
                    j.HipTwist -= 0.12f * way * pull * k * (1f - s);
                    j.Roll += (0.07f * way * pull + 0.012f * tremble) * k;
                    j.Nod += (0.12f - 0.3f * pull) * up;
                    j.Turn -= 0.3f * way * pull * up;
                    // It braces on its back foot as it hauls.
                    j.FootAZ += 0.14f * leg * way * pull * up * (1f - s);
                    j.FootBZ -= 0.14f * leg * way * pull * up * (1f - s);
                    (j.FootAX, j.FootBX) = (j.FootAX + 0.07f * leg * k, j.FootBX + 0.07f * leg * k);
                    var grasp = Free(new ArmAt(-0.95f, -0.12f, -0.5f, 0.5f, float.NaN, 0f, 0.35f), new ArmAt(-0.85f, 0.05f, -0.45f, 0.6f, -1.45f));
                    var haul = Free(new ArmAt(-1.5f + 0.05f * tremble, 0.75f, 0.35f, 0.9f, float.NaN, 0f, 0.3f), new ArmAt(-1.45f + 0.05f * tremble, 0.7f, 0.3f, 0.88f, -1.6f, 0.75f));
                    var low = new ArmAt(-0.55f, 0.1f, -0.3f, 0.6f, -0.6f, 0f, 0.2f);
                    var fling = new ArmAt(-1.05f + 0.05f * tremble, 0.85f, 0.3f, 0.92f, -1.5f, 0.3f, 0.2f);
                    float a = way > 0f ? pull : 0f, b = way > 0f ? 0f : pull;
                    Limbs(ref j, ArmAt.Between(grasp, haul, a), ArmAt.Between(low, fling, b), up);
                    g.ArmA *= 1f - 0.8f * walk;
                    g.ArmB *= 1f - 0.8f * walk;
                    // Each foot dragged up out of the silk on the ground.
                    j.FootAY += 0.1f * leg * walk * Math.Max(0f, MathF.Sin(phase));
                    j.FootBY += 0.1f * leg * walk * Math.Max(0f, -MathF.Sin(phase));
                    break;
                }
                case SnareKind.Roots:
                {
                    // Feet held where they are. Down at them with both hands, tearing; then up, and one leg wrenched at.
                    float tear = slack * k * hands, wrench = pull * k;
                    float rip = MathF.Sin(time * 15f + id);
                    (j.FootAX, j.FootBX) = (j.FootAX + 0.1f * leg * k, j.FootBX + 0.1f * leg * k);
                    j.Y -= (0.1f + 0.16f * tear) * leg * k;
                    j.Lean = Mix(j.Lean, 0.78f + 0.05f * rip, tear);
                    j.HipLean = Mix(j.HipLean, 0.3f, tear);
                    j.Nod = Mix(j.Nod, 0.12f, tear);
                    j.Twist += 0.16f * way * tear;
                    j.Z -= 0.07f * size * tear;
                    Limbs(ref j, Free(new ArmAt(-0.92f + 0.1f * rip, 0.02f, -0.1f, 0.92f + 0.05f * rip), new ArmAt(-0.75f + 0.06f * rip, 0.4f, 0f, 0.75f, -1.2f, 0.5f)), new ArmAt(-0.8f - 0.1f * rip, 0.04f, -0.08f, 0.9f - 0.05f * rip, -0.5f), tear);
                    // (The heel comes up, the toe does not.)
                    float mine = way * SideOf(sk.Lead);
                    if (way > 0f) (j.FootAY, j.FootAZ) = (j.FootAY + 0.17f * leg * wrench, j.FootAZ - 0.08f * leg * wrench);
                    else (j.FootBY, j.FootBZ) = (j.FootBY + 0.17f * leg * wrench, j.FootBZ - 0.08f * leg * wrench);
                    j.X -= 0.06f * size * mine * wrench;
                    j.HipRoll += (0.13f + 0.02f * tremble) * mine * wrench;
                    j.HipTwist += 0.14f * way * wrench;
                    float up = wrench * (0.35f + 0.65f * hands);
                    j.Lean = Mix(j.Lean, -0.24f + 0.02f * tremble, up);
                    j.Twist += (0.3f * way + 0.03f * tremble) * up;
                    j.Nod = Mix(j.Nod, -0.22f, up);
                    j.Y += 0.05f * leg * wrench;
                    Limbs(ref j, Free(new ArmAt(-0.75f + 0.04f * tremble, 0.7f, 0.25f, 0.68f, float.NaN, 0f, 0.4f), new ArmAt(-1.4f + 0.04f * tremble, 0.6f, 0.2f, 0.84f, -1.55f, 0.6f)), new ArmAt(-0.7f, 0.75f, 0.2f, 0.72f, -1.9f, 0f, 0.3f), wrench * hands);
                    break;
                }
                case SnareKind.Sand:
                {
                    // Down to its knees or its waist in it: bent forward, its arms out wide to keep it up, a knee hauled up at a time.
                    float beat = s > 0.3f ? MathF.Sin(phase) : way * pull;
                    j.Lean = Mix(j.Lean, 0.32f * rig.Lean, k * (0.4f + 0.6f * hands));
                    j.Twist += 0.3f * beat * k * (0.3f + 0.7f * hands);
                    j.Roll += 0.12f * beat * k;
                    j.Nod -= 0.16f * k * hands;
                    j.FootAY += 0.3f * leg * k * Math.Max(0f, beat);
                    j.FootBY += 0.3f * leg * k * Math.Max(0f, -beat);
                    j.FootAX += 0.07f * leg * k;
                    j.FootBX += 0.07f * leg * k;
                    Limbs(ref j, Free(new ArmAt(-1.25f - 0.4f * beat, 0.85f, 0.1f, 0.92f), new ArmAt(-1.4f - 0.3f * beat, 0.7f, 0.1f, 0.85f, -1.8f, 0.6f)), new ArmAt(-1.25f + 0.4f * beat, 0.9f, 0.1f, 0.92f, -1.9f), 0.9f * k * hands);
                    break;
                }
            }
            feel.Body = Math.Max(feel.Body, 19f);
            feel.Arms = Math.Max(feel.Arms, 21f);
        }
        if (snare.Freed >= FreeSeconds) return;
        if (snare.Kind == SnareKind.Ice)
        {
            // Out of the ice: its arms wrapped round itself, shaking all over.
            float cold = (1f - Ease(Seg(snare.Freed, 0.35f, FreeSeconds))) * (0.4f + 0.6f * hands), shake = MathF.Sin(time * 47f + id);
            j.Y -= 0.08f * leg * cold;
            j.Lean = Mix(j.Lean, 0.26f + 0.03f * shake, cold);
            j.Nod = Mix(j.Nod, 0.2f, cold);
            j.X += 0.008f * size * shake * cold;
            Limbs(ref j, Free(new ArmAt(-0.95f, -0.3f, -0.6f, 0.5f), new ArmAt(-0.85f, 0f, -0.5f, 0.5f, -1.4f)), new ArmAt(-0.85f, -0.25f, -0.55f, 0.52f, -1.2f), cold * hands);
            return;
        }
        // It gives: everything flung open, a step to catch itself.
        float burst = Burst(snare.Freed) * (snare.Kind == SnareKind.Sand ? 0.5f : 1f), all = burst * (0.3f + 0.7f * hands);
        j.Lean = Mix(j.Lean, -0.24f, all);
        j.HipLean = Mix(j.HipLean, -0.06f, all);
        j.Nod = Mix(j.Nod, -0.32f, all);
        j.Y += 0.03f * leg * burst;
        j.FootBZ -= 0.2f * leg * burst * (1f - s);
        j.FootAX += 0.1f * leg * burst;
        j.FootBX += 0.1f * leg * burst;
        Limbs(ref j, Free(new ArmAt(-1.45f, 1.15f, 0.45f, 0.97f), new ArmAt(-1.45f, 1.05f, 0.4f, 0.95f, -1.75f, 1f)), new ArmAt(-1.7f, 1.1f, 0.4f, 0.97f, -2.2f, 0.3f), burst * hands);
        (feel.Body, feel.Arms) = (Math.Max(feel.Body, 26f), Math.Max(feel.Arms, 30f));
    }

    /// <summary>A beast that is held, with its rider: it hangs back on its haunches and hauls, throws its head from side to side, and lifts its feet one after another; coming free it leaps up in front.</summary>
    private static void SnareBeast(Rig rig, Beast b, in Motion m, float time, int id, ref BeastPose j, ref Feel feel)
    {
        var snare = m.Snare;
        if (snare.Kind is SnareKind.Ice or SnareKind.Stone) return;
        float k = Math.Clamp(snare.Hold, 0f, 1f), s = Math.Clamp(m.Stride, 0f, 1f), leg = b.LegLength, size = rig.Size, calm = 1f - 0.7f * m.Fight;
        var (pull, bout) = Heaving(id, snare.Since);
        float way = ((bout + id) & 1) == 0 ? 1f : -1f, toss = MathF.Sin(time * 11f + id * 1.3f), tremble = pull * MathF.Sin(time * 39f + id);
        var feet = MemoryMarshal.CreateSpan(ref j.FootX0, 12);
        int first = b.TwoLegged ? 2 : 0;
        if (k > 0f)
        {
            j.Y -= 0.12f * leg * k;
            j.Pitch -= (0.1f * pull + 0.006f * tremble) * k * calm;
            j.Z -= 0.05f * size * pull * k * calm * (1f - s);
            j.Bend += 0.16f * way * pull * k * calm;
            j.NeckPitch += (-0.3f * pull + 0.14f) * k * calm;
            j.NeckYaw += 0.32f * toss * (1f - 0.5f * pull) * k * calm;
            j.HeadPitch += (0.25f * pull + 0.1f * toss) * k * calm;
            j.HeadYaw += 0.3f * toss * k * calm;
            j.TailYaw += 0.45f * toss * k;
            for (int n = first; n < 4; n++)
            {
                // One foot at a time, as far as it is let.
                float up = Math.Max(0f, MathF.Sin(time * 5.2f + id + n * 1.571f));
                feet[3 * n + 1] += (snare.Kind == SnareKind.Sand ? 0.32f : 0.2f) * leg * up * up * k * (1f - s);
            }
            if (b.Rider >= 0)
            {
                j.RiderPitch += (0.2f - 0.4f * pull) * k * calm;
                j.RiderRoll += 0.1f * toss * k;
                j.RiderHeadPitch += 0.2f * k * calm;
                j.RiderHeadYaw += 0.4f * way * k * calm;
            }
        }
        float burst = Burst(snare.Freed) * calm;
        if (burst <= 0f) return;
        j.Pitch = Mix(j.Pitch, b.TwoLegged ? -0.2f : -0.34f, burst);
        j.Y += 0.06f * size * burst;
        j.NeckPitch = Mix(j.NeckPitch, -0.25f, burst);
        for (int n = first; n < 2; n++)
        {
            feet[3 * n + 1] += 0.55f * leg * burst;
            feet[3 * n + 2] += 0.3f * leg * burst;
        }
        if (b.Rider >= 0) j.RiderPitch = Mix(j.RiderPitch, 0.35f, burst);
        (feel.Root, feel.Body) = (Math.Max(feel.Root, 30f), Math.Max(feel.Body, 24f));
    }

    /// <summary>One on many legs that is held: flat to the ground, heaving up against it and rocking from side to side.</summary>
    private static void SnareCrawler(Rig rig, in Motion m, float leg, float time, int id, ref CrawlerPose j)
    {
        var snare = m.Snare;
        if (snare.Kind is SnareKind.Ice or SnareKind.Stone) return;
        float k = Math.Clamp(snare.Hold, 0f, 1f) * (1f - 0.5f * m.Fight), size = rig.Size, burst = Burst(snare.Freed);
        var (pull, bout) = Heaving(id, snare.Since);
        float way = ((bout + id) & 1) == 0 ? 1f : -1f, tremble = pull * MathF.Sin(time * 43f + id);
        j.Y += (-0.3f + 0.34f * pull) * leg * k;
        j.Roll += (0.14f * way * pull + 0.012f * tremble) * k;
        j.Pitch -= 0.16f * pull * k + 0.3f * burst;
        j.Sway += 0.2f * way * pull * k;
        j.HeadYaw += 0.35f * MathF.Sin(time * 8f + id) * k;
        j.AbdomenPitch += 0.25f * pull * k;
        j.AbdomenYaw += 0.25f * way * pull * k;
        j.Spread += 0.3f * pull * k + 0.4f * burst;
        j.FrontLift = Math.Max(j.FrontLift, 0.6f * burst);
        j.Y += 0.05f * size * burst;
    }

    /// <summary>
    /// One fast in the ice, or turned to stone by a basilisk's stare, stays as it was the moment it was struck:
    /// <paramref name="pose"/> is put back to that, but for a shudder as the ice is about to let it go or as its friends
    /// chip the stone off it. Out of it, it goes on from there.
    /// </summary>
    private void Stiffen(Puppet puppet, in Motion m, float time, int id, ref Pose pose)
    {
        if (m.Snare.Kind is not (SnareKind.Ice or SnareKind.Stone) || m.Snare.Hold <= 0f || m.Death != null)
        {
            if (!puppet.Iced) return;
            puppet.Iced = false;
            pose = puppet.Pose = puppet.IcePose;
            puppet.PoseVel = default;
            return;
        }
        if (!puppet.Iced)
        {
            (puppet.Iced, puppet.IcePose) = (true, pose);
            _iced++;
        }
        pose = puppet.IcePose;
        float shake = MathF.Sin(time * 53f + id) * ((m.Snare.Kind == SnareKind.Stone ? 0f : 0.15f) + 0.85f * Ease(Seg(0.9f - m.Snare.Left, 0f, 0.8f)));
        pose.Roll += 0.014f * shake;
        pose.Nod += 0.02f * shake;
        pose.Twist += 0.016f * shake;
    }

    /// <summary>Notes where the body of a beast that is held is, from where its joints and feet are (in its own frame).</summary>
    private void AddTie(Beast b, int id, in M3 root, Vector3 at, in M3 fore, in M3 hind, ReadOnlySpan<Vector3> joint, ReadOnlySpan<Vector3> foot)
    {
        var rootOf = root;
        Vector3 rump = joint[b.Hind], withers = joint[b.Fore], along = (withers - rump).Normalized(), aside = fore.Of(new Vector3(1f, 0f, 0f));
        float wide = Math.Max(b.Flank, 0.12f * b.Spine), tall = 1.9f * b.LegLength;
        // (The joints of its back lie high in it.)
        var sag = hind.Of(new Vector3(0f, -0.35f * wide, 0f));
        var middle = (rump + withers) * 0.5f + sag;
        // (On two legs its forelegs are arms: the hind pair are the ones to hold it by.)
        int first = b.TwoLegged ? 2 : 0;
        Tied.Add(new Tie(id, _snare, In(foot[first]), In(joint[b.Leg[first].Lower]), In(foot[first + 1]), In(joint[b.Leg[first + 1].Lower]), In(rump + sag + along * (0.1f * b.Spine)), In(middle), In(withers + sag),
            In(middle - aside * wide), In(middle + aside * wide), In(withers + along * (0.5f * b.Spine) + fore.Of(new Vector3(0f, 0.5f * b.LegLength, 0f))),
            root.Of(along), root.Of(aside), wide, 1.15f * wide, tall, true)
        {
            Foot2 = In(foot[2]), Knee2 = In(joint[b.Leg[2].Lower]), Foot3 = In(foot[3]), Knee3 = In(joint[b.Leg[3].Lower]),
        });

        Vector3 In(Vector3 p) => at + rootOf.Of(p);
    }

    /// <summary>Notes where the body of one that is held is.</summary>
    private void AddTie(Rig rig, Skel sk, in Motion m, int id, in Hands hands) => Tied.Add(BodyOf(sk, m.Snare, id, in hands));

    /// <summary>Where the body of one on two legs is, as it was placed.</summary>
    private static Tie BodyOf(Skel sk, in Snare snare, int id, in Hands hands)
    {
        var chest = hands.Chest;
        float wide = 0.5f * MathF.Abs(sk.Arm[0].Root.X - sk.Arm[1].Root.X);
        if (!sk.HasArm[0] || !sk.HasArm[1] || wide <= 0.01f) wide = 0.14f * sk.Height;
        // (A cloak or a pack is in the measure of its back: a body is no deeper than it is wide.)
        float deep = Math.Clamp(0.45f * (sk.FrontZ - sk.RearZ), 0.55f * wide, wide);
        return new Tie(id, snare, hands.Foot0, hands.Knee0, hands.Foot1, hands.Knee1, hands.Hips, hands.Waist, hands.Breast,
            sk.Weapon == 0 ? hands.Weapon : hands.Free, sk.Weapon == 0 ? hands.Free : hands.Weapon, hands.Mouth,
            chest.Of(0f, 0f, 1f), chest.Of(1f, 0f, 0f), wide, deep, sk.Height, false);
    }
}
