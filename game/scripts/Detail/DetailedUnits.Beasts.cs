using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// How beasts on four legs move (see <see cref="BeastSkeleton"/>): wolves, boars, deer, hounds, the pack pony. As
/// for a rigged person (<see cref="PlaceSkel"/>), what a beast is doing is turned into a pose it aims for
/// (<see cref="AimBeast"/>, a <see cref="BeastPose"/>) that says where things go: where each foot is on the ground,
/// how its trunk is tipped and how its back is bent, where its neck carries its head, how its tail hangs. The pose it
/// is drawn in follows on springs, and the legs are then worked out from it (<see cref="PlaceBeast"/>): each is two
/// bones between its hip or shoulder and its foot, so its knee or hock folds as it must.
///
/// It goes at the gait its speed asks of legs its length (<see cref="PaceOf"/>): a walk, each foot in turn; a trot,
/// on its diagonals; a canter; a gallop, hind feet then forefeet with a moment in the air after each pair, its back
/// arching and stretching and its trunk rocking over them. A foot on the ground stays where it is put, so nothing
/// slides (<see cref="Step"/>). Standing, it breathes, shifts, looks about and swishes its tail, and a grazer puts
/// its head down to the ground now and then. It fights as its kind does (<see cref="BeastBlow"/>): a wolf crouches
/// and springs, a boar or a stag lowers its head and throws it up, a pony rears. Struck, it is knocked the way of
/// the blow; killed, its legs give way and it rolls onto its side, neck and tail gone limp.
///
/// A beast with a rider on it (<see cref="BeastBone.Rider"/>) carries it: the rider sits where the saddle is, keeps
/// itself upright as its mount rocks, rears and lunges under it, leans into a run, looks about, and strikes with
/// its whole body (<see cref="RiderBlow"/>) as its mount surges or bites or gores under it; struck, it is thrown
/// about in the saddle, and killed, it slumps and goes down with its mount. A centaur (<see cref="Beast.Upright"/>)
/// is a beast whose neck is a body: it carries that upright, and strikes or shoots with it.
///
/// One with more heads than one (the hydra: <see cref="Beast.Necks"/>) carries each on a neck of two bones, and each
/// has a mind of its own (<see cref="AimNecks"/>): they weave and look about each in its own time, two of them fall
/// out now and then, they bite one after the other, roar together over what they have killed, and die one at a time.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>A beast's bones, ready to pose (metres, in the unit's own frame as the model stands).</summary>
    private sealed class Beast
    {
        public Vector3 Pelvis, Waist, NeckAt, Skull, Nose, TailAt;
        public int Hind, Fore, Neck, Head, Tail = -1;
        /// <summary>Its legs: the forelegs on the -x and the +x side, then the hind legs.</summary>
        public readonly Limb[] Leg = new Limb[4];
        /// <summary>The way each leg's middle joint points: a knee forward, a hock back.</summary>
        public readonly Vector3[] Pole = new Vector3[4];
        /// <summary>
        /// Where each foot stands square: as far in front of or behind its own joint as its pair's are between them.
        /// A model made in the middle of a stride stands as it was made, but walks about these.
        /// </summary>
        public readonly Vector3[] Square = new Vector3[4];
        /// <summary>The bone above each part's, as a part (-1 for the hindquarters).</summary>
        public int[] Above = Array.Empty<int>();
        public BeastBone[] BoneOf = Array.Empty<BeastBone>();
        /// <summary>The mean length of its legs, from hips to shoulders, half the width its feet stand apart, and half its body's.</summary>
        public float LegLength, Spine, HalfWidth, Flank;
        /// <summary>How far its tail points up from straight behind as it stands (radians).</summary>
        public float TailRise;
        /// <summary>The way its tail lies as the model stands (length 1), and how long and how thick (half across) it is (metres).</summary>
        public Vector3 TailWay;
        public float TailLength, TailThick;
        /// <summary>How far its neck comes down to put its nose to the ground (radians).</summary>
        public float Graze;
        /// <summary>How steeply its neck rises from its shoulders to its skull as it stands (radians).</summary>
        public float NeckRise;
        public BeastBlow Blow;
        public bool Grazes;
        /// <summary>Its rider's body and head as parts (-1 without one), where the rider turns on its back and where the rider's head turns.</summary>
        public int Rider = -1, RiderHead = -1;
        public Vector3 Seat, RiderNeck;
        public RiderBlow Riding;
        /// <summary>Its neck is a body standing on its shoulders (a centaur): carried upright, never put down to the ground.</summary>
        public bool Upright;
        /// <summary>The top of its forequarters and of what they carry (a howdah and its crew), as the model stands.</summary>
        public Vector3 Perch;
        /// <summary>The top of its back, where a pack is roped on (see <c>DetailedUnits.Carts.cs</c>).</summary>
        public Vector3 Back;
        /// <summary>
        /// How much its rider holds out to a side, 0 (nothing much past its mount's flanks) to 1 (an axe at arm's length, twice as far out):
        /// that far a fallen rider rolls onto its back, so what it held lies on the ground and does not point at the sky.
        /// </summary>
        public float Sprawl;
        /// <summary>
        /// How much it goes as a lizard does, 0 to 1: its feet stand far out to its sides (a crocodile's), so its back
        /// bends from side to side as it walks and its tail swings after it.
        /// </summary>
        public float Waddle;
        /// <summary>
        /// The necks of one with more heads than one (the hydra), the one in the middle first. None for the rest,
        /// whose one neck and head are <see cref="Neck"/> and <see cref="Head"/>.
        /// </summary>
        public NeckChain[] Necks = Array.Empty<NeckChain>();
        /// <summary>
        /// It goes on its hind legs alone (the raptor under its rider): its forelegs are arms, which hang from its
        /// chest and go where that goes. A pose moves their claws in the chest's own frame, not over the ground, and
        /// nothing in front holds it up: its whole trunk rides its hind feet.
        /// </summary>
        public bool TwoLegged;
        /// <summary>Its rider's own tail as a part (-1 without one), and where that turns on the rider (metres, as the model stands).</summary>
        public int RiderTail = -1;
        public Vector3 RiderTailAt;
        /// <summary>
        /// Its rider's arms are bones of their own (see <c>DetailedUnits.Saddle.cs</c>): the one on its -x and the one on its
        /// +x side, which of them its weapon is in, whether that holds anything longer than its fist, the way that
        /// points as the model stands and how long it is (metres), and the way the shield on its other arm faces (zero
        /// for none).
        /// </summary>
        public bool Armed, Holds;
        public int WeaponSide;
        public readonly Limb[] Arm = new Limb[2];
        public Vector3 ItemAxis, ShieldWay;
        public float ItemReach;
        /// <summary>How tall its rider would stand (metres).</summary>
        public float RiderTall;
        /// <summary>
        /// Its rider is modelled with an empty hand and wears a sabre (see <c>DetailedUnits.Sabres.cs</c>): where its hilt
        /// hangs on the rider (metres, as the model stands) and how the arm reaches it. <see cref="Holds"/> and how far it is
        /// drawn are the one's being drawn.
        /// </summary>
        public bool Draws;
        public Vector3 Hilt;
        public ArmAt ToHilt;
        public float Drawn;
    }

    /// <summary>
    /// One neck of a beast with more heads than one: where it stands on the forequarters, where it bends in the
    /// middle, where its head turns on it and the head's nose (metres, as the model stands), and its parts.
    /// </summary>
    private struct NeckChain
    {
        public Vector3 At, Mid, Skull, Nose;
        public int Lower, Upper, Head;
        /// <summary>The side of the beast it stands on: -1 (towards -x), 0 (the middle) or 1.</summary>
        public float Side;
        /// <summary>How long it is, from where it stands to its skull (metres).</summary>
        public float Length;
    }

    private static Beast MakeBeast(BeastSkeleton s)
    {
        const float u = Sculpt.UnitSize;
        Vector3 J(BeastBone bone) => s.Joint[(int)bone] * u;
        Vector3 E(BeastBone bone) => s.End[(int)bone] * u;
        var b = new Beast
        {
            Pelvis = J(BeastBone.Hind), Waist = J(BeastBone.Fore), NeckAt = J(BeastBone.Neck), Skull = J(BeastBone.Head), Nose = E(BeastBone.Head),
            Hind = s.Part[(int)BeastBone.Hind], Fore = s.Part[(int)BeastBone.Fore], Neck = s.Part[(int)BeastBone.Neck],
            Head = s.Part[(int)BeastBone.Head], Tail = s.Part[(int)BeastBone.Tail], BoneOf = s.BoneOf,
            Blow = s.Blow, Grazes = s.Grazes, Flank = s.Flank * u, Upright = s.Upright, Perch = s.Perch * u, Back = s.Back * u,
        };
        if (s.Part[(int)BeastBone.Rider] >= 0 && s.Part[(int)BeastBone.RiderHead] >= 0)
        {
            (b.Rider, b.RiderHead, b.Riding) = (s.Part[(int)BeastBone.Rider], s.Part[(int)BeastBone.RiderHead], s.Rider);
            (b.Seat, b.RiderNeck) = (J(BeastBone.Rider), J(BeastBone.RiderHead));
            if (s.Flank > 0f) b.Sprawl = Math.Clamp((s.RiderReach / s.Flank - 1.5f) * 2f, 0f, 1f);
            if (s.Part[(int)BeastBone.RiderTail] >= 0) (b.RiderTail, b.RiderTailAt) = (s.Part[(int)BeastBone.RiderTail], J(BeastBone.RiderTail));
            MakeSaddle(b, s);
        }
        // On two legs: its forefeet end well clear of the ground its hind feet stand on, a good share of a hind leg up.
        float stoodOn = Math.Max(E(BeastBone.HindLoL).Y, E(BeastBone.HindLoR).Y);
        float hindLong = J(BeastBone.HindUpL).DistanceTo(J(BeastBone.HindLoL)) + J(BeastBone.HindLoL).DistanceTo(E(BeastBone.HindLoL));
        b.TwoLegged = Math.Min(E(BeastBone.ForeLoL).Y, E(BeastBone.ForeLoR).Y) - stoodOn > 0.3f * hindLong;
        int stands = b.TwoLegged ? 2 : 4;
        b.Above = new int[s.BoneOf.Length];
        for (int p = 0; p < b.Above.Length; p++)
            b.Above[p] = s.BoneOf[p] == BeastBone.Hind ? -1 : s.Part[(int)s.Parent(s.BoneOf[p])];
        if (s.ManyHeaded)
        {
            b.Necks = new NeckChain[BeastSkeleton.Necks.Length];
            for (int n = 0; n < b.Necks.Length; n++)
            {
                var (lower, upper, head) = BeastSkeleton.Necks[n];
                var c = new NeckChain
                {
                    At = J(lower), Mid = J(upper), Skull = J(head), Nose = E(head),
                    Lower = s.Part[(int)lower], Upper = s.Part[(int)upper], Head = s.Part[(int)head],
                };
                c.Length = c.At.DistanceTo(c.Mid) + c.Mid.DistanceTo(c.Skull);
                b.Necks[n] = c;
            }
            // Which side each stands on: out from the one in the middle by more than a little.
            for (int n = 0; n < b.Necks.Length; n++)
            {
                float off = b.Necks[n].At.X - b.Necks[0].At.X;
                b.Necks[n].Side = MathF.Abs(off) < 0.1f * b.Necks[0].Length ? 0f : MathF.Sign(off);
            }
        }
        if (b.Tail >= 0)
        {
            b.TailAt = J(BeastBone.Tail);
            var d = E(BeastBone.Tail) - b.TailAt;
            b.TailRise = MathF.Atan2(d.Y, -d.Z);
            b.TailLength = Math.Max(1e-3f, d.Length());
            (b.TailWay, b.TailThick) = (d / b.TailLength, 0.09f * b.TailLength);
        }
        for (int k = 0; k < 4; k++)
        {
            var upper = BeastBone.ForeUpL + 2 * k;
            var leg = new Limb
            {
                Root = J(upper), Mid = J(upper + 1), End = E(upper + 1),
                Upper = s.Part[(int)upper], Lower = s.Part[(int)upper + 1], Hand = -1,
            };
            // Bent the way it is made bent: the tool puts a foreleg's knee to the front of its line, and a hock is behind its own.
            b.Pole[k] = Measure(ref leg, new Vector3(0f, 0f, k < 2 ? 1f : -1f), 0.012f);
            leg.Way0 = (leg.End - leg.Root).Normalized();
            b.Leg[k] = leg;
            // An arm bears none of it.
            if (b.TwoLegged && k < 2) continue;
            b.LegLength += (leg.L1 + leg.L2) / stands;
            b.HalfWidth += MathF.Abs(leg.End.X) / stands;
            // How far out from its top each foot stands for the leg's length: under a fifth for all that stand on
            // their legs, twice that for the swamp leviathan.
            b.Waddle += MathF.Abs(leg.End.X - leg.Root.X) / Math.Max(1e-4f, leg.L1 + leg.L2) / stands;
        }
        b.Waddle = Math.Clamp((b.Waddle - 0.25f) / 0.1f, 0f, 1f);
        for (int pair = 0; pair < 4; pair += 2)
        {
            ref var l = ref b.Leg[pair];
            ref var r = ref b.Leg[pair + 1];
            float ahead = (l.End.Z - l.Root.Z + r.End.Z - r.Root.Z) / 2f;
            float ground = (l.End.Y + r.End.Y) / 2f;
            b.Square[pair] = new Vector3(l.End.X, ground, l.Root.Z + ahead);
            b.Square[pair + 1] = new Vector3(r.End.X, ground, r.Root.Z + ahead);
            // Arms hang as they were made.
            if (b.TwoLegged && pair == 0) (b.Square[0], b.Square[1]) = (l.End, r.End);
        }
        b.Spine = Math.Max(0.05f, ((b.Leg[0].Root + b.Leg[1].Root) / 2f).DistanceTo((b.Leg[2].Root + b.Leg[3].Root) / 2f));
        if (b.Flank < b.HalfWidth) b.Flank = b.HalfWidth * 1.3f;
        var carried = b.Skull - b.NeckAt;
        b.NeckRise = MathF.Atan2(carried.Y, MathF.Max(1e-4f, carried.Z));
        // Its nose to the ground: its neck swung down about its root as far as that takes.
        var reach = b.Nose - b.NeckAt;
        float long_ = MathF.Sqrt(reach.Y * reach.Y + reach.Z * reach.Z);
        if (long_ > 1e-4f)
        {
            float now = MathF.Atan2(reach.Y, reach.Z);
            float down = -MathF.Asin(Math.Clamp((b.NeckAt.Y - 0.05f * b.LegLength) / long_, 0f, 1f));
            b.Graze = Math.Clamp(now - down, 0f, 1.7f);
        }
        return b;
    }

    /// <summary>
    /// A pose of a beast (radians, metres). A foot is given from where it stands as the model was made, in the
    /// unit's own frame (towards +x, up, forward). Its trunk is tipped (<see cref="Pitch"/>: nose down) and rolled
    /// about its waist, which is also where its back bends: arched (<see cref="Arch"/>: humped, its feet gathered
    /// under it; negative, hollow and stretched out), bent to a side, twisted. The neck turns on the forequarters and
    /// the head on the neck (pitch: down); the tail on the hindquarters (pitch: lifted). A rider turns where it sits
    /// (pitch: leaning forward; yaw: towards +x; roll: leaning towards -x), on top of keeping itself upright
    /// (<see cref="PlaceBeast"/>), and its head on it.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct BeastPose
    {
        public float FootX0, FootY0, FootZ0, FootX1, FootY1, FootZ1, FootX2, FootY2, FootZ2, FootX3, FootY3, FootZ3;
        /// <summary>How far its legs hang from it instead of standing on the ground (dying): then how far they are folded, thrown fore and aft, and drooped to the ground it lies on.</summary>
        public float Loose, Fold, Splay, Droop;
        public float Pitch, Roll, Arch, Bend, Twist;
        public float NeckPitch, NeckYaw, HeadPitch, HeadYaw, HeadRoll;
        public float TailPitch, TailYaw;
        /// <summary>The waist moved in the unit's own frame (to its side, up, forward) and the whole unit turned.</summary>
        public float X, Y, Z, Yaw;
        public float RiderPitch, RiderYaw, RiderRoll, RiderHeadPitch, RiderHeadYaw;
        /// <summary>A rider's own tail, where it has one (<see cref="Beast.RiderTail"/>), on its mount's back (pitch: lifted; yaw: towards +x).</summary>
        public float RiderTailPitch, RiderTailYaw;
        /// <summary>The necks of one with more heads than one (<see cref="Beast.Necks"/>), each on top of the neck and head above, which are then only what its stride asks of them all.</summary>
        public NeckPose Neck0, Neck1, Neck2;
        /// <summary>A rider's weapon arm and its other one, where they are its own (<see cref="Beast.Armed"/>).</summary>
        public SaddleArm Weapon, Off;
        /// <summary>How far its weapon hand is brought to where it wards, and its weapon turned to where it meets a foe's (see <see cref="Motion.HandTo"/>, <see cref="Motion.Meet"/>).</summary>
        public float Parry, Meet;
        public const int Body = 16, Head = 21, TailAt = 26, Root = 28, Rider = 32, RiderHead = 35, RiderTail = 37, Necks = 39;
        public const int Saddle = Necks + 3 * NeckPose.Count, Count = Saddle + 2 * SaddleArm.Count + 2;
    }

    /// <summary>
    /// How one neck of a beast with more heads than one is held (radians): its lower half on the forequarters
    /// (pitch: tipped forward; yaw: turned towards +x; roll: leaning towards -x), its upper half on that, and its
    /// head on that (pitch: nose down).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct NeckPose
    {
        public float Pitch, Yaw, Roll, UpPitch, UpRoll, HeadPitch, HeadYaw, HeadRoll;
        public const int Count = 8;

        /// <summary>This, <paramref name="t"/> of the way to <paramref name="to"/>.</summary>
        public void Towards(in NeckPose to, float t)
        {
            Pitch = Mix(Pitch, to.Pitch, t); Yaw = Mix(Yaw, to.Yaw, t); Roll = Mix(Roll, to.Roll, t);
            UpPitch = Mix(UpPitch, to.UpPitch, t); UpRoll = Mix(UpRoll, to.UpRoll, t);
            HeadPitch = Mix(HeadPitch, to.HeadPitch, t); HeadYaw = Mix(HeadYaw, to.HeadYaw, t); HeadRoll = Mix(HeadRoll, to.HeadRoll, t);
        }
    }

    private static void Follow(Puppet p, ref BeastPose want, in Feel feel, float dt)
    {
        var at = MemoryMarshal.CreateSpan(ref p.Beast.FootX0, BeastPose.Count);
        var vel = MemoryMarshal.CreateSpan(ref p.BeastVel.FootX0, BeastPose.Count);
        var to = MemoryMarshal.CreateSpan(ref want.FootX0, BeastPose.Count);
        for (int k = 0; k < BeastPose.Count; k++)
        {
            float omega, damp;
            if (k < BeastPose.Body) (omega, damp) = (feel.Legs, feel.LegsDamp);
            else if (k < BeastPose.Head) (omega, damp) = (feel.Body, feel.BodyDamp);
            else if (k < BeastPose.TailAt) (omega, damp) = (feel.Head, feel.HeadDamp);
            // A tail is the loosest thing on it (the arms' numbers, which a beast has no other use for).
            else if (k < BeastPose.Root) (omega, damp) = (feel.Arms, feel.ArmsDamp);
            else if (k < BeastPose.Rider) (omega, damp) = (feel.Root, feel.RootDamp);
            // A rider is a body on a body: a little behind its mount in everything, and it rocks a little longer.
            else if (k < BeastPose.RiderHead) (omega, damp) = (feel.Body * 0.8f, feel.BodyDamp * 0.85f);
            else if (k < BeastPose.RiderTail) (omega, damp) = (feel.Head, feel.HeadDamp);
            // A rider's tail is as loose as its mount's.
            else if (k < BeastPose.Necks) (omega, damp) = (feel.Arms, feel.ArmsDamp);
            // Long necks are slower than a head on a short one, and sway on a little after they stop.
            else if (k < BeastPose.Saddle) (omega, damp) = (feel.Head * 0.85f, feel.HeadDamp * 0.9f);
            // A rider's arms as a person's on foot.
            else (omega, damp) = feel.Hands > 0f ? (feel.Hands, feel.HandsDamp) : (19f, 0.68f);
            Spring(ref at[k], ref vel[k], to[k], omega, damp, dt);
        }
    }

    // ---- Gaits -------------------------------------------------------------------------------------------

    /// <summary>
    /// How a beast's legs go at a speed: the ground a whole cycle covers (metres), the share of it each foot is on the
    /// ground, the gait (0 a walk, 1 a trot, 2 a canter, 3 a gallop, and between), when in the cycle each foot comes
    /// down (forelegs -x and +x, hind legs -x and +x), how high a foot is lifted and how far it crouches into its run.
    /// </summary>
    private readonly record struct Pace(float Stride, float Duty, float Gait, float Land0, float Land1, float Land2, float Land3, float Lift, float Crouch);

    /// <summary>A number at a gait between its values at a walk, a trot, a canter and a gallop.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float At(float gait, float walk, float trot, float canter, float gallop) =>
        gait <= 1f ? Mix(walk, trot, gait) : gait <= 2f ? Mix(trot, canter, gait - 1f) : Mix(canter, gallop, Math.Min(1f, gait - 2f));

    /// <summary>
    /// The pace of beast <paramref name="b"/> at <paramref name="speed"/> (metres a second). Short legs change up
    /// sooner: the gait goes by the speed over the square root of the leg's length, as it does for real animals. A
    /// walk puts each foot down in turn (hind, fore on the same side, then the other side's); a trot the diagonal
    /// pairs together; a canter a hind foot, the other hind foot with the foreleg across from it, then the last
    /// foreleg; a gallop the two hind feet one after the other, then the two forefeet, with a moment in the air
    /// after each pair. The faster the gait, the longer the stride and the shorter each foot's time on the ground.
    /// One on two legs (<see cref="Beast.TwoLegged"/>) walks or runs.
    /// </summary>
    private static Pace PaceOf(Beast b, float speed)
    {
        float leg = Math.Max(0.05f, b.LegLength);
        float f = speed / MathF.Sqrt(9.8f * leg);
        if (b.TwoLegged)
        {
            // On two legs there is a walk, one foot always on the ground, and a run, with a moment in the air between
            // its feet (the gait: 0 to 1); they come down half a stride apart at both, and it lifts them high.
            float run = Mathf.SmoothStep(0.45f, 0.85f, f);
            float on = Mix(0.62f, 0.36f, run);
            float covers = leg * Mix(0.85f, 0.95f, run) / on;
            if (f > 1.6f)
            {
                float more = MathF.Pow(f / 1.6f, 0.7f);
                covers *= more;
                on /= more;
            }
            return new Pace(covers, on, run, 0f, 0.5f, 0f, 0.5f, leg * Mix(0.16f, 0.3f, run), leg * Mix(0.03f, 0.07f, run));
        }
        float gait = Mathf.SmoothStep(0.5f, 0.9f, f) + Mathf.SmoothStep(1f, 1.35f, f) + Mathf.SmoothStep(1.45f, 1.85f, f);
        // A foot is on the ground for about a leg's length of it: all a leg can cover under a body a little crouched.
        float duty = At(gait, 0.64f, 0.46f, 0.34f, 0.25f);
        float stride = leg * At(gait, 0.85f, 0.9f, 0.92f, 0.95f) / duty;
        // Faster than a gallop needs: longer strides in the air, the feet no longer on the ground.
        if (f > 1.9f)
        {
            float more = MathF.Pow(f / 1.9f, 0.7f);
            stride *= more;
            duty /= more;
        }
        return new Pace(stride, duty, gait,
            At(gait, 0.25f, 0.5f, 0.3f, 0.5f), At(gait, 0.75f, 1f, 0.6f, 0.6f), 0f, At(gait, 0.5f, 0.5f, 0.3f, 0.1f),
            leg * At(gait, 0.13f, 0.2f, 0.26f, 0.3f), leg * At(gait, 0.02f, 0.03f, 0.05f, 0.06f));
    }

    // ---- The pose a beast aims for ------------------------------------------------------------------------

    /// <summary>
    /// A beast's body in a blow: its waist forward and up (in its waist's heights), its trunk's pitch and its back's
    /// arch, its neck and head (pitch: down), its head turned and tilted, its forefeet off the ground (in leg
    /// lengths), its tail lifted; and its rider's: leaning forward, turned (towards +x) and leaning over to a side
    /// (towards -x).
    /// </summary>
    private struct BeastStance
    {
        public float Z, Y, Pitch, Arch, Neck, Head, Turn, Tilt, Fore, Tail;
        public float Lean, Twist, Sway;

        public static BeastStance Between(in BeastStance a, in BeastStance b, float t) => new()
        {
            Z = Mix(a.Z, b.Z, t), Y = Mix(a.Y, b.Y, t), Pitch = Mix(a.Pitch, b.Pitch, t), Arch = Mix(a.Arch, b.Arch, t),
            Neck = Mix(a.Neck, b.Neck, t), Head = Mix(a.Head, b.Head, t), Turn = Mix(a.Turn, b.Turn, t), Tilt = Mix(a.Tilt, b.Tilt, t),
            Fore = Mix(a.Fore, b.Fore, t), Tail = Mix(a.Tail, b.Tail, t),
            Lean = Mix(a.Lean, b.Lean, t), Twist = Mix(a.Twist, b.Twist, t), Sway = Mix(a.Sway, b.Sway, t),
        };
    }

    private static BeastStance Bs(float z, float y, float pitch, float arch, float neck, float head, float fore = 0f, float turn = 0f,
        float tilt = 0f, float tail = 0f) => new()
    {
        Z = z, Y = y, Pitch = pitch, Arch = arch, Neck = neck, Head = head, Fore = fore, Turn = turn, Tilt = tilt, Tail = tail,
    };

    /// <summary>
    /// The three poses of a beast's blow: ready between blows, wound up for it, and as it lands.
    /// <paramref name="stroke"/> picks one of its strokes; a <paramref name="finisher"/> is the heavy one that ends a fight;
    /// its neck is <paramref name="lowered"/> that much further throughout, and half that as a finisher lands: a neck
    /// long enough to be lowered is thrown up past where it is carried, which a boar's cannot be.
    /// </summary>
    private static void BeastBlows(BeastBlow blow, RiderBlow rider, int stroke, bool finisher, float lowered, out BeastStance ready, out BeastStance wound, out BeastStance hit)
    {
        Blows(blow, stroke, finisher, out ready, out wound, out hit);
        ready.Neck += lowered;
        wound.Neck += lowered;
        hit.Neck += finisher ? 0.5f * lowered : lowered;
        if (rider != RiderBlow.None) RiderBlows(rider, stroke, finisher, ref ready, ref wound, ref hit);
    }

    /// <summary>
    /// A rider's part in its mount's blow (see <see cref="BeastBlows"/>). It is one piece from the saddle up, lance,
    /// sword and all, so the blow is in its body: sat back and turned as its mount gathers, then thrown forward
    /// behind the point, or down and across with the cut, on one side or the other of its mount's neck.
    /// </summary>
    private static void RiderBlows(RiderBlow rider, int stroke, bool finisher, ref BeastStance ready, ref BeastStance wound, ref BeastStance hit)
    {
        float side = (stroke & 1) == 0 ? 1f : -1f;
        if (rider == RiderBlow.Slash)
        {
            (ready.Lean, ready.Twist, ready.Sway) = (0.04f, -0.1f * side, 0f);
            (wound.Lean, wound.Twist, wound.Sway) = (-0.24f, -0.5f * side, 0.1f * side);
            (hit.Lean, hit.Twist, hit.Sway) = finisher ? (0.5f, 0.5f * side, 0.36f * side) : (0.38f, 0.4f * side, 0.28f * side);
            return;
        }
        (ready.Lean, ready.Twist, ready.Sway) = (0.07f, 0f, 0f);
        (wound.Lean, wound.Twist, wound.Sway) = (-0.16f, -0.18f * side, 0f);
        (hit.Lean, hit.Twist, hit.Sway) = finisher ? (0.56f, 0.14f * side, 0.1f * side) : (0.42f, 0.12f * side, 0.06f * side);
    }

    /// <summary>How steeply a boar carries its neck (radians): what the blows with the head are made for.</summary>
    private const float BoarNeck = 0.3f;

    private static void Blows(BeastBlow blow, int stroke, bool finisher, out BeastStance ready, out BeastStance wound, out BeastStance hit)
    {
        // To one side or the other, or straight in.
        float side = (stroke % 3) switch { 1 => 1f, 2 => -1f, _ => 0f };
        switch (blow)
        {
            case BeastBlow.Gore:
                // Head down behind its tusks or antlers; drawn back with it lower still; driven in and thrown up.
                ready = Bs(0f, -0.04f, 0.07f, 0.03f, 0.38f, 0.10f, tail: 0.2f);
                wound = Bs(-0.16f, -0.08f, 0.13f, 0.12f, 0.62f, 0.22f, turn: -0.25f * side, tail: 0.35f);
                hit = finisher
                    ? Bs(0.42f, 0.05f, -0.14f, -0.10f, -0.48f, -0.32f, 0.24f, 0.3f * side, 0.25f * side, 0.6f)
                    : Bs(0.38f, 0.04f, -0.15f, -0.08f, -0.42f, -0.28f, 0.16f, 0.45f * side, 0.3f * side, 0.45f);
                return;
            case BeastBlow.Rear:
                // Up on its hind legs, forefeet striking out.
                ready = Bs(0f, 0f, 0f, 0f, 0.05f, 0f);
                wound = Bs(-0.08f, -0.05f, -0.12f, 0.08f, 0.15f, 0.1f, 0.1f);
                hit = Bs(0.12f, 0.12f, finisher ? -0.75f : -0.6f, -0.06f, 0.3f, 0.2f, finisher ? 1.1f : 0.9f, 0.2f * side, tail: 0.5f);
                return;
            case BeastBlow.Ridden:
                // Collected, its chin tucked; gathered back onto its haunches, its neck up; in under the blow, its
                // neck stretched out low, or half rearing as its rider strikes down from it.
                ready = Bs(0f, -0.02f, 0f, 0.02f, 0.1f, 0.14f, tail: 0.1f);
                wound = Bs(-0.11f, -0.05f, -0.07f, 0.09f, -0.06f, 0.24f, turn: -0.15f * side, tail: 0.2f);
                hit = finisher
                    ? Bs(0.3f, 0.08f, -0.22f, -0.04f, 0.06f, 0.12f, 0.5f, 0.15f * side, 0f, 0.5f)
                    : Bs(0.3f, 0.02f, 0.04f, -0.06f, 0.26f, -0.18f, 0.1f, 0.2f * side, 0f, 0.35f);
                return;
            case BeastBlow.Heads:
                // Its heads do the striking (AimNecks): it stands its ground under them, sat back a little as they
                // draw back, and thrown forward and down on its forelegs as they go in.
                ready = Bs(0f, -0.03f, 0.02f, 0.02f, 0f, 0f, tail: 0.1f);
                wound = Bs(-0.07f, -0.04f, -0.05f, 0.05f, 0f, 0f, tail: 0.3f);
                hit = finisher ? Bs(0.2f, -0.08f, 0.15f, -0.05f, 0f, 0f, tail: 0.6f) : Bs(0.14f, -0.06f, 0.11f, -0.04f, 0f, 0f, tail: 0.4f);
                return;
            case BeastBlow.Snap:
                // On two legs: sunk on its haunches, its neck coiled back over them; then thrown forward and down,
                // jaws first, its neck out low under its rider's spear and its claws reaching, its tail flung up
                // behind it for balance.
                ready = Bs(0f, -0.05f, 0.03f, 0f, 0.04f, 0.06f, tail: 0.15f);
                wound = Bs(-0.14f, -0.12f, -0.1f, 0.05f, -0.32f, 0.36f, turn: -0.2f * side, tail: 0.35f);
                hit = finisher
                    ? Bs(0.46f, -0.1f, 0.3f, -0.05f, 0.3f, -0.26f, 0.4f, 0.3f * side, 0.25f * side, 0.8f)
                    : Bs(0.38f, -0.08f, 0.24f, -0.04f, 0.26f, -0.2f, 0.28f, 0.35f * side, 0.2f * side, 0.6f);
                return;
            case BeastBlow.Thrust:
            {
                // A centaur's own body: drawn back and turned behind its lance; thrown forward and down behind the
                // point, its head up to see it home; rearing to strike down on the last of them.
                float way = (stroke & 1) == 0 ? 1f : -1f;
                ready = Bs(0f, -0.02f, 0f, 0.02f, 0.05f, 0f, tail: 0.1f);
                wound = Bs(-0.12f, -0.05f, -0.06f, 0.09f, -0.2f, 0.1f, turn: -0.5f * way, tail: 0.25f);
                hit = finisher
                    ? Bs(0.34f, 0.1f, -0.26f, -0.04f, 0.6f, -0.34f, 0.6f, 0.3f * way, 0f, 0.5f)
                    : Bs(0.32f, 0.02f, 0.03f, -0.06f, 0.46f, -0.3f, 0.1f, 0.35f * way, 0f, 0.35f);
                return;
            }
            case BeastBlow.Loose:
            {
                // An archer on four legs: turned side on to draw, leaning back from the bow; rocked as it looses.
                float way = (stroke & 1) == 0 ? 1f : -1f;
                ready = Bs(0f, 0f, 0f, 0f, 0f, 0f, turn: 0.35f * way);
                wound = Bs(-0.03f, -0.01f, -0.03f, 0.03f, -0.16f, 0.06f, turn: 0.75f * way, tail: 0.1f);
                hit = Bs(0.02f, 0f, 0.01f, -0.01f, -0.05f, -0.04f, turn: 0.6f * way, tilt: 0.05f * way, tail: 0.2f);
                return;
            }
            default:
                // Low on its feet, head level with its back; bunched back onto its haunches; sprung at the throat,
                // forefeet off the ground, the head snapping down and across as the jaws close.
                ready = Bs(0f, -0.07f, 0.05f, 0.05f, 0.24f, -0.14f, tail: 0.15f);
                wound = Bs(-0.18f, -0.15f, -0.10f, 0.17f, 0.12f, -0.12f, turn: -0.2f * side, tail: -0.1f);
                hit = finisher
                    ? Bs(0.56f, 0.10f, -0.2f, -0.16f, -0.30f, 0.34f, 0.55f, 0.35f * side, 0.4f * side, 0.5f)
                    : Bs(0.42f, 0.04f, -0.1f, -0.12f, -0.22f, 0.26f, 0.3f, 0.4f * side, 0.35f * side, 0.4f);
                return;
        }
    }

    /// <summary>A beast's body in its blow, by where it is between blows (as a person's, see <c>Striking</c>), and how tightly it is held.</summary>
    private static BeastStance BeastStriking(Beast b, in Motion m, float time, int id, ref Feel feel)
    {
        float period = Math.Max(0.3f, m.Period);
        float beat = Mathf.Sin(time * 5.2f + id * 1.7f);
        float wind = Math.Min(0.44f, 0.42f * period), follow = Math.Min(0.46f, 0.44f * period);
        const float Lead = 0.07f, Hold = 0.12f;
        int next = m.Blow + 1;
        BeastStance ready, wound, hit;
        // A blow with the head is made from a neck carried low, as a boar's: a stag's comes down that far to make it.
        float lowered = b.Blow == BeastBlow.Gore ? Math.Max(0f, b.NeckRise - BoarNeck) : 0f;
        // Jaws snap; a head with tusks or antlers on it is heaved.
        float swing = b.Blow == BeastBlow.Gore ? 22f : 34f;
        if (m.Since < follow && (m.Since < Hold || m.Until > wind))
        {
            // The blow has landed: held a moment in it, then back to the ready.
            bool finisher = m.Blow == m.Finisher;
            BeastBlows(b.Blow, b.Riding, m.Blow + id, finisher, lowered, out ready, out wound, out hit);
            // Jaws shut on it: the head worried from side to side.
            if (b.Blow is BeastBlow.Bite or BeastBlow.Snap) hit.Turn += (finisher ? 0.4f : 0.2f) * MathF.Sin(m.Since * 38f);
            if (m.Since < Hold)
            {
                (feel.Body, feel.BodyDamp, feel.Head, feel.HeadDamp, feel.Root, feel.Legs) = (30f, 0.6f, swing, 0.55f, 34f, 46f);
                return hit;
            }
            return BeastStance.Between(hit, ready, Ease(Seg(m.Since, Hold, follow)));
        }
        BeastBlows(b.Blow, b.Riding, next + id, next == m.Finisher, lowered, out ready, out wound, out hit);
        // Ready: alive on its feet, weaving a little.
        ready.Y += 0.012f * beat;
        ready.Neck += 0.03f * beat;
        ready.Turn += 0.1f * Mathf.Sin(time * 2.3f + id);
        if (m.Until <= 0f) return BeastStance.Between(ready, wound, 0.55f); // waiting with the blow half wound up
        if (m.Until <= Lead)
        {
            (feel.Body, feel.BodyDamp, feel.Head, feel.HeadDamp, feel.Root, feel.Legs) = (30f, 0.6f, swing, 0.55f, 34f, 46f);
            return hit;
        }
        if (m.Until <= wind) return BeastStance.Between(ready, wound, Ease(Seg(wind - m.Until, 0f, (wind - Lead) * 0.85f)));
        return ready;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Landing(in Pace pace, int leg) => leg switch { 0 => pace.Land0, 1 => pace.Land1, 2 => pace.Land2, _ => pace.Land3 };

    /// <summary>
    /// The pose a beast aims for doing <paramref name="m"/> (<paramref name="j"/>), how tightly it is held, and what
    /// its stride adds to the pose it has come to (<paramref name="g"/>), <paramref name="phase"/> (radians) through
    /// it: the stride is not followed on springs, since a foot on the ground has to be exactly where the ground is.
    /// </summary>
    private static void AimBeast(Rig rig, Beast b, in Motion m, float time, int id, float phase, in Pace pace, ref BeastPose j, ref BeastPose g, ref Feel feel)
    {
        float s = Math.Clamp(m.Stride, 0f, 1f), still = 1f - s;
        float leg = b.LegLength, size = rig.Size;
        var feet = MemoryMarshal.CreateSpan(ref j.FootX0, 12);
        var steps = MemoryMarshal.CreateSpan(ref g.FootX0, 12);
        // Half of them lead with the other side.
        bool mirror = Chance(id, 3) > 0.5f;
        float gait = pace.Gait;
        if (s > 0f)
        {
            float u = phase / MathF.Tau;
            u -= MathF.Floor(u);
            float run = Math.Min(1f, gait / 3f), trotting = Math.Clamp(gait, 0f, 1f), bounding = Math.Clamp(gait - 1f, 0f, 2f) / 2f;
            float foreDown = 0f, hindDown = 0f, onLeft = 0f, onRight = 0f;
            for (int k = 0; k < 4; k++)
            {
                if (b.TwoLegged && k < 2)
                {
                    // Its arms: tucked up under its chest the faster it goes, bobbing with each footfall, one a little after the other.
                    float arm = b.Leg[k].L1 + b.Leg[k].L2;
                    float beat = MathF.Sin(2f * MathF.Tau * u - 0.8f - 0.9f * k);
                    steps[3 * k + 1] = arm * (0.2f * trotting + 0.05f * beat) * s;
                    steps[3 * k + 2] = arm * (0.05f * beat - 0.08f * trotting) * s;
                    continue;
                }
                float ul = u - Landing(in pace, mirror ? k ^ 1 : k);
                ul -= MathF.Floor(ul);
                var (up, forward) = Step(ul, pace.Stride, pace.Duty, pace.Lift);
                var rest = b.Leg[k].End;
                var square = b.Square[k];
                // About where it stands square, its feet a little under it as it runs.
                steps[3 * k] = (square.X - rest.X - square.X * 0.3f * run) * s;
                steps[3 * k + 1] = (square.Y - rest.Y + up) * s;
                steps[3 * k + 2] = (square.Z - rest.Z + forward) * s;
                // How much of its weight is on this foot: most in the middle of its time on the ground.
                float on = ul < pace.Duty ? MathF.Sin(MathF.PI * ul / pace.Duty) : 0f;
                on *= on;
                if (k < 2) foreDown += on; else hindDown += on;
                if (square.X < 0f) onLeft += on; else onRight += on;
            }
            // Each end of it down as its feet take its weight and up as they push off, so it rocks over them.
            float rise = leg * At(gait, 0.012f, 0.04f, 0.05f, 0.055f);
            // On two legs both ends of it ride its hind feet.
            if (b.TwoLegged) (foreDown, rise) = (hindDown, leg * Mix(0.03f, 0.07f, trotting));
            float fore = rise * (pace.Duty - foreDown), hind = rise * (pace.Duty - hindDown);
            g.Y = ((fore + hind) / 2f - pace.Crouch) * s;
            g.Pitch = Math.Clamp((hind - fore) / b.Spine, -0.35f, 0.35f) * s;
            // And it leans into a run, nodding with each step.
            if (b.TwoLegged) g.Pitch = (0.1f * trotting + 0.03f * MathF.Sin(2f * MathF.Tau * u - 0.5f)) * s;
            // At a walk it sways over the side that bears it, and its back bends with its hips.
            float sway = (onRight - onLeft) * (1f - 0.7f * trotting) * (1f - bounding);
            g.X = leg * 0.035f * sway * s;
            g.Roll = 0.035f * sway * s;
            g.Bend = (0.07f + 0.13f * b.Waddle) * MathF.Sin(MathF.Tau * (u - (mirror ? 0.5f : 0f))) * (1f - bounding) * s;
            // In a canter and a gallop its back humps as its feet gather under it in the air, and stretches out hollow
            // as it flies from its hind feet to its forefeet.
            g.Arch = At(gait, 0f, 0.02f, 0.2f, 0.34f) * MathF.Cos(MathF.Tau * (u - At(gait, 0.9f, 0.9f, 0.97f, 0.92f))) * s;
            // Its head held steady over all that, low and reaching at a run, nodding with its forefeet at a walk.
            float tips = g.Pitch + g.Arch * 0.5f;
            g.NeckPitch = (-0.65f * tips + 0.12f * bounding + 0.05f * MathF.Cos(2f * MathF.Tau * u) * (1f - trotting)) * s;
            g.HeadPitch = (-0.3f * tips - 0.1f * bounding) * s;
            if (b.TwoLegged)
            {
                // Its neck reaches forward and low as it runs, its head level on it; at a walk its head goes forward
                // and back with each step, as a bird's does.
                float pecks = MathF.Cos(2f * MathF.Tau * u) * (1f - trotting);
                g.NeckPitch = (-0.4f * tips + 0.3f * trotting + 0.1f * pecks) * s;
                g.HeadPitch = (-0.3f * tips - 0.2f * trotting - 0.08f * pecks) * s;
            }
            if (b.Upright)
            {
                // A centaur's own body upright over all that, and into the wind at a run.
                g.NeckPitch = (-0.9f * tips + 0.16f * bounding + 0.03f * MathF.Cos(2f * MathF.Tau * u) * (1f - trotting)) * s;
                g.HeadPitch = -0.08f * bounding * s;
            }
            if (b.Rider >= 0)
            {
                // Its rider forward over its neck the faster it goes, giving with each beat of the gait a little after
                // it (it keeps itself upright as its mount rocks under it: PlaceBeast).
                float gives = 0.04f * MathF.Sin(2f * MathF.Tau * u - 1.2f) * (1f - bounding) + 0.07f * MathF.Sin(MathF.Tau * u - 1f) * bounding;
                g.RiderPitch = (0.04f * trotting + 0.2f * bounding + gives) * s;
                g.RiderHeadPitch = -0.6f * g.RiderPitch;
            }
            // Its tail out behind it at a run, waving with its stride (on a spring, so it trails).
            float streams = (b.TwoLegged ? trotting : Mathf.SmoothStep(0.5f, 2.5f, gait)) * s;
            // A lizard's heavy tail does not bob: it swings from side to side after its hips, the way they have just turned.
            float light = 1f - 0.75f * b.Waddle;
            j.TailPitch += Math.Clamp(0.15f - b.TailRise, -0.25f, 0.45f) * streams + 0.16f * light * MathF.Sin(2f * MathF.Tau * u - 0.6f) * s;
            j.TailYaw += 0.26f * light * MathF.Sin(MathF.Tau * u - 1f) * s
                - 0.4f * b.Waddle * MathF.Sin(MathF.Tau * (u - (mirror ? 0.5f : 0f)) - 1.2f) * (1f - bounding) * s;
            if (b.RiderTail >= 0)
            {
                // Its rider's own tail trails along its back, swinging a beat behind its own and lifted off it at a run.
                j.RiderTailYaw += 0.24f * MathF.Sin(MathF.Tau * u - 2.2f) * s;
                j.RiderTailPitch += (0.1f * trotting + 0.1f * MathF.Sin(2f * MathF.Tau * u - 1.6f)) * s;
            }
        }
        // Standing: its sides rising and falling, its weight shifting, looking about, its tail swishing, each in its own time.
        float calm = still * (1f - m.Fight) * (1f - m.Flourish);
        if (still > 0f)
        {
            float breath = Mathf.Sin(time * 2.1f + id * 1.3f);
            float shift = Mathf.Sin(time * 0.53f + id * 2.1f);
            j.Arch += 0.018f * breath * still;
            j.Y += leg * 0.008f * breath * still;
            j.X += leg * 0.045f * shift * still;
            j.Roll += 0.03f * shift * still;
            float look = Mathf.Sin(time * 0.37f + id * 0.9f) + 0.6f * Mathf.Sin(time * 0.83f + id * 1.9f);
            j.NeckYaw += (b.Upright ? 0.16f : 0.3f) * look * calm;
            j.HeadYaw += 0.24f * look * calm;
            if (b.Rider >= 0)
            {
                // Its rider has its own things to look at.
                float watch = Mathf.Sin(time * 0.29f + id * 1.7f) + 0.5f * Mathf.Sin(time * 0.71f + id * 0.6f);
                j.RiderHeadYaw += 0.4f * watch * calm;
                j.RiderYaw += 0.1f * watch * calm;
                j.RiderPitch += 0.012f * breath * still;
            }
            j.HeadRoll += 0.07f * Mathf.Sin(time * 0.61f + id) * calm;
            j.TailYaw += (0.2f * Mathf.Sin(time * 1.3f + id * 0.7f) + 0.14f * Mathf.Sin(time * 3.7f + id)) * still;
            if (b.RiderTail >= 0)
            {
                // Its rider's tail curls slowly from side to side behind it.
                j.RiderTailYaw += (0.2f * Mathf.Sin(time * 0.9f + id * 1.3f) + 0.08f * Mathf.Sin(time * 2.3f + id)) * still;
                j.RiderTailPitch += 0.06f * Mathf.Sin(time * 0.7f + id * 0.4f) * still;
            }
            if (b.TwoLegged)
                for (int k = 0; k < 2; k++)
                {
                    // Its claws flex, each in its own time.
                    float arm = b.Leg[k].L1 + b.Leg[k].L2;
                    float flex = Mathf.Sin(time * 1.9f + id + 2.1f * k) * calm;
                    feet[3 * k + 1] += 0.05f * arm * flex;
                    feet[3 * k + 2] += 0.04f * arm * flex;
                }
            // Its head down to the ground now and then: a grazer at its grass a good while, a hunter at a scent.
            float every = (b.Grazes ? 9f : 15f) + 6f * Chance(id, 11), lasts = b.Grazes ? 5f : 2.2f;
            float into = (time + Chance(id, 12) * every) % every;
            float down = Ease(Seg(into, 0f, 1.1f)) * (1f - Ease(Seg(into, lasts, lasts + 1.1f))) * calm;
            if (down > 0f && (b.Blow == BeastBlow.Ridden || b.Upright))
            {
                // A horse with a rider up, and a centaur, have no business with the ground: it paws at it, and a
                // horse throws its head.
                int paw = mirror ? 1 : 0;
                float strike = Math.Max(0f, Mathf.Sin(time * 6.5f + id));
                feet[3 * paw + 1] += 0.28f * leg * strike * down;
                feet[3 * paw + 2] += 0.14f * leg * strike * down;
                if (!b.Upright)
                {
                    j.NeckPitch += (0.16f - 0.24f * strike) * down;
                    j.HeadPitch += 0.2f * strike * down;
                }
                j.TailYaw += 0.3f * Mathf.Sin(time * 5f + id) * down;
            }
            else if (down > 0f)
            {
                float busy = b.Grazes ? 0.07f * Mathf.Sin(time * 8f + id) : 0.05f * Mathf.Sin(time * 13f + id);
                j.NeckPitch += b.Graze * 0.72f * down;
                j.HeadPitch += (b.Graze * 0.2f + busy) * down;
                j.NeckYaw *= 1f - 0.7f * down;
                j.HeadYaw *= 1f - 0.7f * down;
                j.Pitch += 0.05f * down;
            }
        }
        // In a move of a boss's it is that much less in its ordinary fight.
        float taken = TakenUp(in m);
        if (m.Fight * (1f - taken) > 0f)
        {
            var st = BeastStriking(b, in m, time, id, ref feel);
            float f = m.Fight * (1f - taken);
            j.Z += st.Z * size * f;
            j.Y += st.Y * size * f;
            j.Pitch = Mix(j.Pitch, st.Pitch, f);
            j.Arch = Mix(j.Arch, st.Arch, f);
            j.NeckPitch = Mix(j.NeckPitch, st.Neck, f);
            j.HeadPitch = Mix(j.HeadPitch, st.Head, f);
            // A centaur turns its whole body to the blow, and keeps its eyes on its foe.
            j.NeckYaw = Mix(j.NeckYaw, st.Turn * (b.Upright ? 0.9f : 0.5f), f);
            j.HeadYaw = Mix(j.HeadYaw, st.Turn * (b.Upright ? -0.5f : 0.5f), f);
            j.HeadRoll = Mix(j.HeadRoll, st.Tilt, f);
            j.TailPitch += st.Tail * f;
            if (b.Rider >= 0)
            {
                j.RiderPitch = Mix(j.RiderPitch, st.Lean, f);
                j.RiderYaw = Mix(j.RiderYaw, st.Twist, f);
                j.RiderRoll = Mix(j.RiderRoll, st.Sway, f);
                // Its eyes stay on its foe.
                j.RiderHeadPitch = Mix(j.RiderHeadPitch, -0.6f * st.Lean, f);
                j.RiderHeadYaw = Mix(j.RiderHeadYaw, -0.7f * st.Twist, f);
            }
            // Its forefeet up off the ground and tucked as it springs or rears; standing to fight, square on its feet.
            for (int k = 0; k < 4; k++)
            {
                var rest = b.Leg[k].End;
                var square = b.Square[k];
                float brace = f * still;
                feet[3 * k] += (square.X - rest.X + MathF.Sign(square.X) * 0.12f * b.HalfWidth) * brace;
                feet[3 * k + 2] += (square.Z - rest.Z) * brace;
                if (k >= 2 || st.Fore <= 0f) continue;
                // One forefoot a little ahead of the other.
                float lead = (k == 0) == mirror ? 1f : 0.75f;
                if (b.TwoLegged)
                {
                    // Arms reach for it, further out than up.
                    float arm = b.Leg[k].L1 + b.Leg[k].L2;
                    feet[3 * k + 1] += st.Fore * arm * 0.6f * lead * f;
                    feet[3 * k + 2] += st.Fore * arm * 1.2f * lead * f;
                    continue;
                }
                feet[3 * k + 1] += st.Fore * leg * lead * f;
                feet[3 * k + 2] += st.Fore * leg * 0.45f * lead * f;
            }
        }
        if (b.Armed && RiderArms) AimSaddle(b, in m, time, id, phase, in pace, ref j, ref g, ref feel);
        // A centaur with arms of its own brings their weapon's side round to its foe: most for a bow, which is drawn side on.
        if (rig.Man != null && RiderArms) j.Yaw -= rig.ManSide * (b.Blow == BeastBlow.Loose ? 0.38f : 0.14f) * m.Fight * still;
        if (taken > 0f) AimBeastMove(rig, b, in m, time, id, taken, ref j, ref g, ref feel);
        // A blow stopped on a rider's shield, or a centaur's: braced behind it, and rocked back as it lands.
        if ((m.Guard > 0f || m.Jolt > 0f) && (b.Rider >= 0 || b.Upright))
        {
            j.Z -= 0.06f * size * m.Jolt;
            j.Pitch -= 0.04f * m.Jolt;
            if (b.Rider >= 0)
            {
                j.RiderPitch += 0.08f * m.Guard - 0.22f * m.Jolt;
                j.RiderYaw += 0.25f * m.Guard;
                j.RiderHeadYaw -= 0.2f * m.Guard;
                j.RiderHeadPitch += 0.1f * m.Guard - 0.15f * m.Jolt;
                j.NeckPitch -= 0.1f * m.Jolt;
            }
            else
            {
                j.NeckPitch += 0.06f * m.Guard - 0.2f * m.Jolt;
                j.NeckYaw += 0.3f * m.Guard;
                j.HeadYaw -= 0.25f * m.Guard;
            }
        }
        // A blow that gets through knocks it the way it is struck: shoved and tipped over its feet, its head thrown.
        if (m.Flinch > 0f)
        {
            float f = m.Flinch;
            j.X += 0.14f * size * f * m.FlinchX;
            j.Z += 0.12f * size * f * m.FlinchZ;
            j.Roll -= 0.22f * f * m.FlinchX;
            j.Pitch += 0.10f * f * m.FlinchZ;
            j.Bend -= 0.2f * f * m.FlinchX;
            j.Arch += 0.08f * f;
            j.Y -= 0.05f * size * f;
            j.NeckPitch -= 0.3f * f;
            j.NeckYaw -= 0.45f * f * m.FlinchX;
            j.HeadRoll += 0.3f * f * m.FlinchX;
            j.TailPitch -= 0.5f * f;
            if (b.Rider >= 0)
            {
                // Its rider is thrown further than it is, the way of the blow, its head snapping after.
                j.RiderPitch += (0.4f * m.FlinchZ - 0.08f) * f;
                j.RiderRoll -= 0.4f * f * m.FlinchX;
                j.RiderYaw -= 0.25f * f * m.FlinchX;
                j.RiderHeadPitch -= 0.3f * f;
                j.RiderHeadYaw -= 0.3f * f * m.FlinchX;
                j.RiderTailPitch += 0.35f * f;
                j.RiderTailYaw += 0.4f * f * m.FlinchX;
            }
            (feel.Body, feel.Head, feel.HeadDamp) = (24f, 15f, 0.45f);
        }
        // Over a foe it has brought down: a hunter throws its head back and howls, a tusker tosses its head, a pony rears.
        if (m.Flourish > 0f)
        {
            float f = m.Flourish;
            switch (b.Blow)
            {
                case BeastBlow.Bite:
                    j.NeckPitch = Mix(j.NeckPitch, -0.8f, f);
                    j.HeadPitch = Mix(j.HeadPitch, -0.5f + 0.03f * Mathf.Sin(time * 17f), f);
                    j.NeckYaw = Mix(j.NeckYaw, 0f, f);
                    j.HeadYaw = Mix(j.HeadYaw, 0f, f);
                    j.Pitch = Mix(j.Pitch, -0.07f, f);
                    j.Arch = Mix(j.Arch, -0.06f, f);
                    j.TailPitch += 0.35f * f;
                    break;
                case BeastBlow.Snap:
                    // Up on its legs, its head thrown up and shaking as it screeches, its claws spread wide and its
                    // tail lashing.
                    j.NeckPitch = Mix(j.NeckPitch, -0.45f, f);
                    j.HeadPitch = Mix(j.HeadPitch, -0.4f + 0.05f * Mathf.Sin(time * 23f), f);
                    j.NeckYaw = Mix(j.NeckYaw, 0f, f);
                    j.HeadYaw = Mix(j.HeadYaw, 0.12f * Mathf.Sin(time * 7f + id), f);
                    j.Pitch = Mix(j.Pitch, -0.12f, f);
                    j.Y += 0.04f * size * f;
                    j.TailPitch += 0.3f * f;
                    j.TailYaw += 0.45f * Mathf.Sin(time * 6f + id) * f;
                    for (int k = 0; k < 2; k++)
                    {
                        float arm = b.Leg[k].L1 + b.Leg[k].L2;
                        feet[3 * k] += (k == 0 ? -0.35f : 0.35f) * arm * f;
                        feet[3 * k + 1] += 0.22f * arm * f;
                        feet[3 * k + 2] += 0.15f * arm * f;
                    }
                    break;
                case BeastBlow.Heads:
                    // Up on straight legs under its roaring heads (AimNecks), its tail lashing.
                    j.Pitch = Mix(j.Pitch, -0.08f, f);
                    j.Y += 0.03f * size * f;
                    j.TailPitch += 0.4f * f;
                    j.TailYaw += 0.5f * Mathf.Sin(time * 6f + id) * f;
                    break;
                case BeastBlow.Gore:
                    float toss = Mathf.Sin(time * 8f + id);
                    j.NeckPitch = Mix(j.NeckPitch, -0.3f + 0.3f * toss, f);
                    j.HeadPitch = Mix(j.HeadPitch, -0.15f + 0.2f * toss, f);
                    j.HeadYaw = Mix(j.HeadYaw, 0.25f * Mathf.Sin(time * 4f + id), f);
                    j.Pitch = Mix(j.Pitch, -0.05f, f);
                    j.TailPitch += 0.5f * f;
                    // Stamping a forefoot.
                    int stamp = mirror ? 1 : 0;
                    float lifted = Math.Max(0f, Mathf.Sin(time * 8f + id + 1f));
                    feet[3 * stamp + 1] += 0.3f * leg * lifted * f;
                    feet[3 * stamp + 2] += 0.1f * leg * lifted * f;
                    break;
                default:
                    j.Pitch = Mix(j.Pitch, -0.5f, f);
                    j.Y += 0.1f * size * f;
                    for (int k = 0; k < 2; k++)
                    {
                        feet[3 * k + 1] += (0.8f + 0.15f * Mathf.Sin(time * 11f + k * 2.1f)) * leg * f;
                        feet[3 * k + 2] += 0.4f * leg * f;
                    }
                    // A centaur's own body upright over its rearing (a rider keeps its seat by itself).
                    if (b.Upright)
                    {
                        j.NeckPitch = Mix(j.NeckPitch, 0.42f, f);
                        j.HeadPitch = Mix(j.HeadPitch, -0.15f, f);
                    }
                    break;
            }
            if (b.Rider >= 0)
            {
                // Its rider sits tall in the saddle, chin up.
                j.RiderPitch = Mix(j.RiderPitch, b.Blow == BeastBlow.Ridden ? 0.08f : -0.12f, f);
                j.RiderHeadPitch = Mix(j.RiderHeadPitch, -0.22f, f);
                j.RiderYaw = Mix(j.RiderYaw, 0f, f);
            }
        }
        if (m.Glare > 0f && m.Death == null) Glare(b, in m, time, id, ref j);
        if (m.Ail.Any && m.Death == null && m.Down == null) AilBeast(rig, b, in m, time, id, ref j, ref feel);
        if (m.Climb.Duck > 0f && m.Death == null)
        {
            // Out through a door: its rider down along its neck, its head low.
            float d = m.Climb.Duck;
            j.NeckPitch += (b.Upright ? 0.5f : 0.3f) * d;
            if (b.Upright) j.HeadPitch += 0.2f * d;
            if (b.Rider >= 0) (j.RiderPitch, j.RiderHeadPitch) = (Mix(j.RiderPitch, 1.05f, d), Mix(j.RiderHeadPitch, -0.45f, d));
            feel.Body = Math.Max(feel.Body, 16f);
        }
        if (m.Fright.Any && m.Death == null) PanicBeast(rig, b, in m, time, id, ref j, ref feel);
        if (m.Snare.Any && m.Death == null) SnareBeast(rig, b, in m, time, id, ref j, ref feel);
        if (m.Burn.Fire > 0f && m.Death == null) BurnBeast(rig, b, in m, time, id, ref j, ref feel);
        if (m.Death is { } death) DyingBeast(b, death, id, ref j, ref feel);
        if (m.Down is { } felled) DownBeast(b, felled, time, id, ref j, ref feel);
        if (b.Necks.Length > 0) AimNecks(b, in m, time, id, phase, taken, ref j);
        if (b.Armed && RiderArms) ArmsInSaddle(b, in m, time, id, ref j, ref feel);
        if (Bend) Exercise(b, time, ref j);
        if (Splay > 0f)
            for (int k = 0; k < 4; k++) feet[3 * k] += MathF.Sign(b.Square[k].X) * Splay * 0.5f * leg;
    }

    /// <summary>How long after the head before it each head of a beast goes in at a blow (seconds), and when they all go in together.</summary>
    private const float HeadsApart = 0.11f, HeadsTogether = 0.03f;

    /// <summary>
    /// Where head <paramref name="n"/> of a beast with <paramref name="heads"/> of them is in its blow: how far drawn
    /// back for it and how far thrown into it (0..1 each), which blow that is (as <see cref="Motion.Blow"/> counts)
    /// and how long since the head went in (seconds; negative before it has). A different head leads each blow and
    /// the others follow it in turn, so each is that much behind the blow itself (see <see cref="BeastStriking"/>,
    /// which has the same times for the body under them); a finishing blow they strike all but together.
    /// </summary>
    private static (float Wound, float Hit, int Blow, float Since) NeckBlow(in Motion m, int n, int heads, int id)
    {
        float period = Math.Max(0.3f, m.Period);
        float wind = Math.Min(0.44f, 0.42f * period), follow = Math.Min(0.46f, 0.44f * period);
        const float Lead = 0.07f, Hold = 0.12f;
        int finisher = m.Finisher;
        float Late(int blow) => Mathf.PosMod(n - blow - id, heads) * (blow == finisher ? HeadsTogether : HeadsApart);
        float since = m.Since - Late(m.Blow), until = m.Until + Late(m.Blow + 1);
        // The blow has landed and this head is not yet in: on its way, drawn back until just before it is.
        if (since < 0f) return (-since <= Lead ? 0f : 1f, -since <= Lead ? 1f : 0f, m.Blow, since);
        if (since < follow && (since < Hold || until > wind))
            return (0f, since < Hold ? 1f : 1f - Ease(Seg(since, Hold, follow)), m.Blow, since);
        if (m.Until <= 0f) return (0.55f, 0f, m.Blow + 1, -1f);
        if (until <= Lead) return (0f, 1f, m.Blow + 1, -until);
        if (until <= wind) return (Ease(Seg(wind - until, 0f, (wind - Lead) * 0.85f)), 0f, m.Blow + 1, -until);
        return (0f, 0f, m.Blow + 1, -until);
    }

    /// <summary>
    /// The quarrel among the heads of beast <paramref name="id"/> at <paramref name="time"/>: every so often (eleven
    /// to seventeen seconds, by the beast), for a couple of seconds, one of the heads at its sides has had enough of
    /// the one in the middle. How far into it they are (0..1), which neck starts it (<paramref name="who"/>, -1 for
    /// a beast without three heads) and how hard it snaps just now (twice in a quarrel).
    /// </summary>
    private static float Quarrel(float time, int id, int heads, out int who, out float snap)
    {
        float every = 11f + 6f * Chance(id, 21);
        float clock = time + Chance(id, 22) * every;
        float into = clock % every;
        who = heads == 3 ? 1 + ((int)(clock / every) & 1) : -1;
        snap = MathF.Sin(MathF.PI * Seg(into, 0.9f, 1.2f)) + 0.7f * MathF.Sin(MathF.PI * Seg(into, 1.35f, 1.6f));
        return who < 0 ? 0f : Ease(Seg(into, 0f, 0.5f)) * (1f - Ease(Seg(into, 1.8f, 2.3f)));
    }

    /// <summary>
    /// The necks of a beast with more heads than one (<see cref="Beast.Necks"/>, the hydra) doing <paramref name="m"/>,
    /// into <paramref name="j"/>, once the rest of it is aimed (<see cref="AimBeast"/>, <see cref="DyingBeast"/>).
    /// Each head has a mind of its own. Standing, each neck weaves and each head looks where it likes, and now and
    /// then one of the heads at its sides turns on the one in the middle and snaps at it, which jerks away while the
    /// third looks on. On the march they are carried forward and low. In a fight each is held high over its foe,
    /// drawn back in a coil and thrown down at it, one after the other (<see cref="NeckBlow"/>), the one that leads
    /// going for what the beast faces and the others for what stands to either side; struck, they are all thrown
    /// the way of the blow; over a kill they rear and roar at the sky together. Killed, they are thrown back and
    /// then go slack one at a time, and sink to lie along the ground beside the body as it comes to rest on its side.
    /// As far as it is <paramref name="taken"/> up with one of its moves (<see cref="TakenUp"/>) they go into that together
    /// (<see cref="AimNeckMove"/>).
    /// </summary>
    private static void AimNecks(Beast b, in Motion m, float time, int id, float phase, float taken, ref BeastPose j)
    {
        // What a beast with one head does with it is not for these: only what its stride asks of them all is left there.
        j.NeckPitch = j.NeckYaw = j.HeadPitch = j.HeadYaw = j.HeadRoll = 0f;
        int heads = b.Necks.Length;
        var necks = MemoryMarshal.CreateSpan(ref j.Neck0, 3);
        float s = Math.Clamp(m.Stride, 0f, 1f), still = 1f - s;
        float calm = still * (1f - m.Fight) * (1f - m.Flourish);
        float u = phase / MathF.Tau;
        float spat = Quarrel(time, id, heads, out int quarrels, out float snap) * calm;
        for (int n = 0; n < heads; n++)
        {
            ref readonly var c = ref b.Necks[n];
            ref var p = ref necks[n];
            p = default;
            float mine = id * 1.3f + n * 2.1f;
            // A roll that leans it out to its own side (a roll is towards -x).
            float outward = -c.Side;
            // Never still: each neck weaves, its upper half a little behind its lower, and each head looks where it likes.
            p.Roll = 0.07f * Mathf.Sin(time * 0.9f + mine);
            p.UpRoll = -0.06f * Mathf.Sin(time * 0.9f + mine - 0.9f);
            p.Pitch = 0.05f * Mathf.Sin(time * 0.7f + mine * 1.7f);
            p.UpPitch = -0.04f * Mathf.Sin(time * 0.7f + mine * 1.7f - 0.8f);
            float look = Mathf.Sin(time * 0.37f + id * 0.9f + n * 2.3f) + 0.6f * Mathf.Sin(time * 0.83f + id * 1.9f + n * 1.1f);
            p.Yaw = 0.12f * look * calm;
            p.HeadYaw = 0.32f * look * calm;
            p.HeadPitch = (0.06f + 0.07f * Mathf.Sin(time * 0.51f + mine)) * calm;
            p.HeadRoll = 0.09f * Mathf.Sin(time * 0.61f + mine * 0.7f) * calm;
            if (s > 0f)
            {
                // On the march: carried forward, each nodding with the stride in its own time.
                float nods = MathF.Sin(2f * MathF.Tau * u + n * 2.1f);
                p.Pitch += (0.16f + 0.035f * nods) * s;
                p.UpPitch += 0.08f * s;
                p.HeadPitch += (-0.16f - 0.03f * nods) * s;
            }
            if (spat > 0f && quarrels > 0)
            {
                // Which side the quarrel is on: both lean away from it, one in over the other, which gives way.
                float from = b.Necks[quarrels].Side;
                if (n == quarrels)
                {
                    p.Roll += from * (0.2f + 0.16f * snap) * spat;
                    p.UpRoll += from * (0.1f + 0.2f * snap) * spat;
                    p.Pitch -= 0.06f * spat;
                    p.HeadYaw = Mix(p.HeadYaw, -from * 0.95f, spat);
                    p.HeadPitch += (0.12f - 0.2f * snap) * spat;
                    p.HeadRoll += from * 0.2f * spat;
                }
                else if (n == 0)
                {
                    p.Roll += from * (0.08f + 0.15f * snap) * spat;
                    p.Pitch -= 0.12f * snap * spat;
                    p.HeadYaw = Mix(p.HeadYaw, from * 0.85f, spat);
                    p.HeadPitch -= 0.14f * snap * spat;
                }
                else
                {
                    // The third watches them at it.
                    p.HeadYaw = Mix(p.HeadYaw, from * 0.6f, 0.8f * spat);
                    p.HeadRoll += 0.12f * spat;
                }
            }
            if (m.Fight > 0f)
            {
                var (wound, hit, blow, since) = NeckBlow(in m, n, heads, id);
                bool finisher = blow == m.Finisher, leads = Mathf.PosMod(blow + id, heads) == n;
                float reach = finisher ? 1.12f : leads ? 1f : 0.82f;
                // The one that leads goes for what the beast faces; the others for what is to either side of it.
                float aim = leads ? -0.3f * c.Side : c.Side != 0f ? 0.2f * c.Side : (blow & 1) == 0 ? 0.24f : -0.24f;
                // Held high over its foe and looking down at it; drawn back in a coil, its upper half forward of its
                // lower; thrown down at it, nose first.
                var stance = new NeckPose { Pitch = -0.04f, UpPitch = 0.1f, HeadPitch = 0.24f, Roll = 0.05f * outward, Yaw = 0.3f * aim };
                var back = new NeckPose { Pitch = -0.42f, UpPitch = 0.26f, HeadPitch = 0.5f, Roll = 0.16f * outward, Yaw = 0.5f * aim, HeadYaw = 0.3f * aim };
                var struck = new NeckPose { Pitch = 0.95f * reach, UpPitch = 0.62f * reach, HeadPitch = -0.72f * reach, Yaw = aim, HeadYaw = 0.2f * aim };
                stance.Towards(in back, wound);
                stance.Towards(in struck, hit);
                // Still weaving as it waits, and its jaws worrying what they have closed on.
                float alive = 1f - Math.Max(wound, hit);
                stance.Roll += 0.6f * p.Roll * alive;
                stance.UpRoll += 0.6f * p.UpRoll * alive;
                stance.Pitch += 0.6f * p.Pitch * alive;
                if (hit > 0f && since >= 0f) stance.HeadYaw += (finisher ? 0.32f : 0.2f) * MathF.Sin(since * 38f) * hit;
                p.Towards(in stance, m.Fight);
            }
            // In one of its moves they are all in it together.
            if (taken > 0f) AimNeckMove(b, n, in m, time, id, taken, ref p);
            if (m.Flinch > 0f)
            {
                // Thrown the way of the blow, each a little differently, their heads snapping back.
                float f = m.Flinch * (0.8f + 0.2f * n);
                p.Pitch -= (0.2f + 0.14f * m.FlinchZ) * f;
                p.UpPitch -= 0.12f * f;
                p.Roll -= 0.26f * f * m.FlinchX;
                p.UpRoll -= 0.2f * f * m.FlinchX;
                p.HeadPitch -= 0.3f * f;
                p.HeadRoll += 0.25f * f * m.FlinchX;
            }
            if (m.Flourish > 0f)
            {
                // Reared up and spread, their heads thrown back, roaring at the sky.
                var roar = new NeckPose
                {
                    Pitch = -0.24f, UpPitch = -0.2f, Roll = 0.3f * outward, UpRoll = 0.08f * outward,
                    HeadPitch = -0.72f + 0.04f * Mathf.Sin(time * 19f + n * 2f), HeadRoll = 0.1f * Mathf.Sin(time * 7f + n * 2.4f),
                };
                p.Towards(in roar, m.Flourish);
            }
            if (m.Death is { } death && death.Seconds > 0f)
            {
                // They do not die together: each is thrown back by the blow, then goes slack in its own time, the
                // last a good half second after the first, and hangs forward as the body goes over. Once that lies
                // on its side each neck sinks to the ground beside it, as far as that is below where it stands out.
                float t = death.Seconds, land = StaggerSeconds + FallSeconds;
                float mineT = t - 0.26f * Mathf.PosMod(n + id, heads);
                float rock = Ease(Seg(t, 0f, 0.1f)), limp = Ease(Seg(mineT, 0.12f, 0.6f)), down = Ease(Seg(mineT, land - 0.1f, land + 0.35f));
                float side = FallsTo(id), r = Chance(id, 31 + n);
                var thrown = new NeckPose { Pitch = -0.32f, UpPitch = -0.26f, HeadPitch = -0.6f, Roll = 0.28f * outward, HeadRoll = 0.3f * (r - 0.5f) };
                p.Towards(in thrown, rock);
                var slack = new NeckPose
                {
                    Pitch = 0.3f + 0.25f * r, UpPitch = 0.5f, HeadPitch = 0.35f, Yaw = 0.3f * (r - 0.5f),
                    Roll = -0.2f * side, HeadYaw = 0.5f * (r - 0.5f), HeadRoll = 0.3f * side,
                };
                // Lying on its side its necks stand out of its back, and how high each is over the ground goes by
                // which side of it that neck is on. Each sinks, from the lean it stands at, as far as lays its head in
                // the grass, or hangs straight down where the ground is further off than it is long; and they fall
                // apart: the lowest out along the ground behind its back, the next forward of that, the highest
                // forward over its chest.
                float rank = side * c.Side;
                float reach = c.At.DistanceTo(c.Skull), cheek = 0.45f * c.Skull.DistanceTo(c.Nose);
                float leans = MathF.Asin(Math.Clamp(side * (c.Skull.X - c.At.X) / Math.Max(1e-3f, reach), -1f, 1f));
                float rests = MathF.Asin(Math.Clamp((cheek - (side * c.At.X + b.Flank)) / Math.Max(1e-3f, reach), -0.94f, 0.3f));
                float sinks = leans - rests;
                float forward = 0.3f + 0.75f * rank + 0.2f * (r - 0.5f);
                var lying = new NeckPose
                {
                    Roll = side * sinks * 0.8f, UpRoll = side * sinks * 0.4f, HeadRoll = -side * sinks * (rank > 0f ? 0.7f : 1.1f),
                    Pitch = 0.6f * forward, UpPitch = 0.4f * forward, HeadPitch = -0.75f * forward + 0.2f * (r - 0.5f), HeadYaw = 0.4f * (r - 0.5f),
                };
                slack.Towards(in lying, down);
                p.Towards(in slack, limp);
            }
        }
    }

    /// <summary>The side (-1 or 1 along x) a dying beast goes down on: half of them on each.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float FallsTo(int id) => Chance(id, 5) > 0.5f ? 1f : -1f;

    /// <summary>How far a fallen rider that holds something out to its side turns at the waist to lie on its back (radians).</summary>
    private const float RiderOnBack = 1.15f;

    /// <summary>How far over a dying beast goes in all (radians): onto its side.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float BeastLies(Death death) => Math.Min(death.Lie, 1.5f) * 0.98f;

    /// <summary>
    /// A dying beast (see <see cref="Death"/>): rocked by the blow, its legs buckle under it (forelegs first if it
    /// falls forward) as it goes over onto its side (<see cref="PlaceBeast"/> rolls it), so it comes down rather than
    /// tips over; once it is well over they leave the ground and hang limp, thrown out fore and aft, those
    /// uppermost sinking to the ground, its neck and head dropping to lie along it and its tail gone slack.
    /// </summary>
    private static void DyingBeast(Beast b, Death death, int id, ref BeastPose j, ref Feel feel)
    {
        float t = death.Seconds;
        if (t <= 0f) return;
        feel = new Feel
        {
            Legs = 20f, Body = 16f, Head = 10f, Arms = 8f, Root = 20f,
            LegsDamp = 0.6f, BodyDamp = 0.55f, HeadDamp = 0.38f, ArmsDamp = 0.35f, RootDamp = 0.8f,
        };
        float land = StaggerSeconds + FallSeconds;
        float most = BeastLies(death);
        float gone = Toppled(t, most) / most;
        float rock = Ease(Seg(t, 0f, 0.08f));
        float buckle = Ease(Seg(t, StaggerSeconds * 0.4f, StaggerSeconds + FallSeconds * 0.7f));
        float limp = Mathf.SmoothStep(0.3f, 0.85f, gone);
        float down = Ease(Seg(t, land - 0.08f, land + 0.15f));
        float side = FallsTo(id);
        float r1 = Chance(id, 1), r2 = Chance(id, 2);
        j.Loose = limp;
        j.Fold = Mix(0.75f, 0.45f + 0.3f * r1, down) * limp;
        j.Splay = Mix(0.1f, 0.3f + 0.25f * r2, down) * limp;
        j.Droop = down;
        // Its legs give way: down it comes, the end that was struck first.
        j.Y = Mix(j.Y, -0.5f * b.LegLength, buckle);
        j.Pitch = Mix(Mix(j.Pitch, death.Forward ? 0.1f : -0.1f, rock), death.Forward ? 0.22f : -0.12f, buckle) * (1f - down);
        j.Roll *= 1f - buckle;
        j.Arch = Mix(Mix(j.Arch, 0.14f, rock), -0.07f, down);
        j.Bend = Mix(j.Bend, -0.12f * side, down);
        j.Twist = 0f;
        // Its neck and head: thrown back, then down along the ground on the side it lies on.
        j.NeckPitch = Mix(Mix(j.NeckPitch, -0.35f, rock), 0.25f + 0.2f * r1, down);
        j.NeckYaw = Mix(j.NeckYaw * (1f - rock), -0.4f * side, down);
        j.HeadPitch = Mix(Mix(j.HeadPitch, -0.2f, rock), 0.15f, down);
        j.HeadYaw = Mix(j.HeadYaw * (1f - rock), -0.3f * side, down);
        j.HeadRoll = Mix(j.HeadRoll, 0f, buckle);
        j.TailPitch = Mix(j.TailPitch, -0.6f, buckle);
        j.TailYaw = Mix(j.TailYaw, -0.5f * side, down);
        if (b.Rider >= 0)
        {
            // Its rider: rocked by the blow, then slumped over its neck or thrown back in the saddle as its mount's
            // legs go, its head lolling; it comes down with its mount and lies by it.
            float slump = (death.Forward ? 0.55f : -0.42f) + 0.2f * (r2 - 0.5f);
            j.RiderPitch = Mix(Mix(j.RiderPitch, death.Forward ? 0.15f : -0.25f, rock), slump, buckle);
            j.RiderRoll = Mix(j.RiderRoll * (1f - rock), 0.12f * side, down);
            j.RiderYaw = Mix(j.RiderYaw * (1f - rock), 0.35f * side * (r1 - 0.3f), buckle) + RiderOnBack * b.Sprawl * side * limp;
            j.RiderHeadPitch = Mix(Mix(j.RiderHeadPitch, -0.3f, rock), 0.45f, buckle);
            j.RiderHeadYaw = Mix(j.RiderHeadYaw * (1f - rock), 0.35f * side, down);
            // Its own tail thrown up as it is struck, then slack along the ground.
            j.RiderTailPitch = Mix(Mix(j.RiderTailPitch, 0.4f, rock), -0.15f, buckle);
            j.RiderTailYaw = Mix(j.RiderTailYaw * (1f - rock), -0.35f * side, down);
        }
        j.X *= 1f - buckle;
        j.Z *= 1f - buckle;
        // Whatever its feet were at is over: they are under it as it stood, as long as they hold the ground.
        var feet = MemoryMarshal.CreateSpan(ref j.FootX0, 12);
        for (int k = 0; k < 12; k++) feet[k] *= 1f - buckle;
    }

    /// <summary>
    /// Looking at a rig (--lab=bend): the beast's joints put through their range in turn, so a badly placed one shows.
    /// Its neck down to the ground and up, its head and tail swung, its back arched and bent, a squat, then each foot lifted high.
    /// </summary>
    private static void Exercise(Beast b, float time, ref BeastPose j)
    {
        float t = time % 10f;
        static float Hump(float t, float from, float to) => t <= from || t >= to ? 0f : 0.5f - 0.5f * MathF.Cos(MathF.Tau * (t - from) / (to - from));
        float leg = b.LegLength;
        float neck = Hump(t, 0f, 2f), wag = Hump(t, 2f, 4f), back = Hump(t, 4f, 6f), squat = Hump(t, 6f, 7f);
        j.NeckPitch += b.Graze * 0.8f * neck * (t < 1f ? 1f : 0f) - 0.6f * neck * (t >= 1f ? 1f : 0f);
        float swing = wag * MathF.Sin(MathF.Tau * (t - 2f));
        j.NeckYaw += 0.7f * swing;
        j.HeadYaw += 0.5f * swing;
        j.TailYaw += 0.9f * swing;
        j.TailPitch += 0.7f * wag;
        j.RiderYaw += 0.6f * swing;
        j.RiderHeadYaw += 0.5f * swing;
        j.RiderPitch += 0.5f * wag * MathF.Sin(MathF.Tau * (t - 2f) / 2f);
        if (b.Armed) ExerciseArms(b, t, ref j);
        j.RiderTailYaw += 0.8f * back * MathF.Sin(MathF.Tau * (t - 4f));
        j.RiderTailPitch += 0.6f * back * MathF.Sin(MathF.Tau * (t - 4f) / 2f);
        float bend = back * MathF.Sin(MathF.Tau * (t - 4f) / 2f);
        j.Arch += 0.45f * bend;
        j.Bend += 0.4f * back * MathF.Sin(MathF.Tau * (t - 4f));
        j.Y -= 0.3f * leg * squat;
        // More heads than one: each neck forward from where it stands and back, then from its middle, then from side to side.
        var necks = MemoryMarshal.CreateSpan(ref j.Neck0, 3);
        for (int n = 0; n < b.Necks.Length; n++)
        {
            float there = MathF.Sin(MathF.Tau * t);
            necks[n].Pitch += 0.7f * neck * (t < 1f ? there : 0f);
            necks[n].UpPitch += 0.7f * neck * (t >= 1f ? there : 0f);
            necks[n].Roll += 0.5f * swing;
            necks[n].UpRoll += 0.4f * wag * MathF.Sin(MathF.Tau * (t - 2f) * 2f);
            necks[n].HeadYaw += 0.6f * swing;
            necks[n].HeadPitch += 0.5f * back * MathF.Sin(MathF.Tau * (t - 4f));
        }
        var feet = MemoryMarshal.CreateSpan(ref j.FootX0, 12);
        for (int k = 0; k < 4; k++)
        {
            float lift = Hump(t, 7f + k * 0.75f, 7.75f + k * 0.75f);
            feet[3 * k + 1] += 0.5f * leg * lift;
            feet[3 * k + 2] += (k < 2 ? 0.3f : -0.1f) * leg * lift;
        }
    }

    // ---- Drawing it ---------------------------------------------------------------------------------------

    /// <summary>For scripted tests: the beasts drawn on their bones in the last frame.</summary>
    public int Beasts { get; private set; }

    /// <summary>For scripted tests: of those, the ones with a rider on them, and the centaurs.</summary>
    public int Riders { get; private set; }
    public int Centaurs { get; private set; }

    /// <summary>For scripted tests: the heads on necks of their own (the hydra's three) drawn in the last frame.</summary>
    public int BeastHeads { get; private set; }

    /// <summary>For scripted tests: of the beasts drawn in the last frame, those that go on two legs, and the tails of their riders' own.</summary>
    public int TwoLegged { get; private set; }
    public int RiderTails { get; private set; }

    private int _beastsNow, _ridersNow, _centaursNow, _headsNow, _twoLeggedNow, _riderTailsNow;
    private readonly long[] _beastGaits = new long[4];
    private long _beastBlows, _beastFalls, _riderBlows, _centaurBlows, _beastWaddles, _headBites, _headTurns, _headFalls, _headQuarrels;
    private long _twoLegWalks, _twoLegRuns;

    /// <summary>
    /// For scripted tests: <c>beast_rigs</c> (the beast rigs read), <c>beasts</c> (those drawn on their bones in the
    /// last frame), <c>beast_walks</c>, <c>beast_trots</c>, <c>beast_canters</c>, <c>beast_gallops</c> (the frames
    /// one was drawn moving at each gait), <c>beast_blows</c> (the frames one was drawn winding up or landing a
    /// blow) and <c>beast_falls</c> (the frames one was drawn falling dead); <c>beast_riders</c> and <c>centaurs</c>
    /// (those of the beasts drawn in the last frame that carry a rider, and that are centaurs; not <c>riders</c>,
    /// which <c>print</c> already has for the tamed monsters being ridden), <c>rider_blows</c> and
    /// <c>centaur_blows</c> (the frames one of them was drawn winding up or landing a blow); <c>beast_waddles</c>
    /// (the frames one whose feet stand far out to its sides was drawn walking as a lizard does); <c>beast_heads</c>
    /// (the heads on necks of their own, the hydra's three, drawn in the last frame), <c>head_bites</c> (the frames
    /// one of those heads was drawn thrown into its bite), <c>head_turns</c> (the frames some of a beast's heads were
    /// in their bite and others not: they bite one after the other), <c>head_quarrels</c> (the frames two of the
    /// heads of one standing idle were drawn falling out) and <c>head_falls</c> (the frames one was drawn going slack, dead);
    /// <c>two_legged</c> (the beasts drawn in the last frame that go on two legs, the raptor), <c>two_leg_walks</c>
    /// and <c>two_leg_runs</c> (the frames one was drawn walking and running; not among the four-legged gaits) and
    /// <c>rider_tails</c> (the riders' own tails drawn on a bone in the last frame).
    /// </summary>
    public string DescribeBeasts() =>
        $"beast_rigs={Sculpted.BeastCount} beasts={Beasts} beast_walks={_beastGaits[0]} beast_trots={_beastGaits[1]} " +
        $"beast_canters={_beastGaits[2]} beast_gallops={_beastGaits[3]} beast_blows={_beastBlows} beast_falls={_beastFalls} " +
        $"beast_riders={Riders} rider_blows={_riderBlows} centaurs={Centaurs} centaur_blows={_centaurBlows} beast_waddles={_beastWaddles} " +
        $"beast_heads={BeastHeads} head_bites={_headBites} head_turns={_headTurns} head_quarrels={_headQuarrels} head_falls={_headFalls} " +
        $"two_legged={TwoLegged} two_leg_walks={_twoLegWalks} two_leg_runs={_twoLegRuns} rider_tails={RiderTails} {DescribeSaddles()} {DescribeCentaurs()}";

    /// <summary>A frame begins: the beasts counted in the last one are those drawn.</summary>
    private void BeginBeasts()
    {
        (Beasts, Riders, Centaurs, BeastHeads, TwoLegged, RiderTails) = (_beastsNow, _ridersNow, _centaursNow, _headsNow, _twoLeggedNow, _riderTailsNow);
        _beastsNow = _ridersNow = _centaursNow = _headsNow = _twoLeggedNow = _riderTailsNow = 0;
        (ArmedRiders, _riderArmsNow, _menNow) = (_riderArmsNow, 0, 0);
    }

    private void AddBeast(Rig rig, Beast b, Level level, Vector3 pos, float yaw, Color team, in Motion m, float time, int id)
    {
        if (!_puppets.TryGetValue(id, out var puppet)) _puppets[id] = puppet = new Puppet { Frame = -10, Phase = Chance(id, 7) * MathF.Tau };
        bool fresh = puppet.Frame != _frameNo - 1 || puppet.Rig != rig, again = puppet.Frame == _frameNo;
        // Its legs go round as fast as the ground goes by, and the other way as it backs off.
        var pace = PaceOf(b, m.Speed);
        if (!again) puppet.Phase = Mathf.PosMod(puppet.Phase + Onward(m.Way) * m.Speed * _delta * MathF.Tau / pace.Stride, MathF.Tau);
        if (!again)
        {
            _beastsNow++;
            if (b.Rider >= 0) _ridersNow++;
            if (b.Upright) _centaursNow++;
            if (b.TwoLegged) _twoLeggedNow++;
            if (b.RiderTail >= 0) _riderTailsNow++;
            int heads = b.Necks.Length, biting = 0;
            _headsNow += heads;
            for (int n = 0; n < heads; n++)
                if (m.Death != null) _headFalls++;
                else if (m.Fight > 0.5f && NeckBlow(in m, n, heads, id).Hit > 0.5f) biting++;
            _headBites += biting;
            if (biting > 0 && biting < heads) _headTurns++;
            if (heads > 0 && m.Death == null && m.Fight <= 0f && m.Stride <= 0f && m.Flourish <= 0f && Quarrel(time, id, heads, out _, out _) > 0.5f) _headQuarrels++;
            if (m.Death != null) _beastFalls++;
            else if (m.Fight > 0.5f && (m.Since < 0.3f || (m.Until > 0f && m.Until < 0.3f)))
            {
                _beastBlows++;
                if (b.Rider >= 0) _riderBlows++;
                if (b.Upright) _centaurBlows++;
            }
            else if (m.Stride > 0.5f && m.Speed > 0.05f && b.TwoLegged)
            {
                if (pace.Gait < 0.5f) _twoLegWalks++; else _twoLegRuns++;
            }
            else if (m.Stride > 0.5f && m.Speed > 0.05f)
            {
                _beastGaits[Math.Clamp((int)MathF.Round(pace.Gait), 0, 3)]++;
                if (b.Waddle > 0.5f && pace.Gait < 2.5f) _beastWaddles++;
            }
        }
        if (b.Draws) StepSabre(b, puppet, in m, fresh, again);
        if (b.Armed && RiderArms && !again) CountSaddle(b, in m);
        var want = default(BeastPose);
        var stride = default(BeastPose);
        var feel = Feel.Alive;
        (feel.Arms, feel.ArmsDamp) = (13f, 0.4f);
        AimBeast(rig, b, in m, time, id, puppet.Phase, in pace, ref want, ref stride, ref feel);
        if (fresh)
        {
            // Not drawn last frame (new, or back in view): it takes up its pose as it is.
            puppet.Beast = want;
            puppet.BeastVel = default;
            puppet.Rig = rig;
        }
        else if (!again)
        {
            if (b.Armed) TakeLine(puppet, in want);
            Follow(puppet, ref want, in feel, _delta);
        }
        puppet.Frame = _frameNo;
        // The stride on top of the pose it has come to, as far as its legs are its own to go on (not once it is falling).
        var pose = puppet.Beast;
        float alive = 1f - Math.Clamp(pose.Loose, 0f, 1f);
        if (alive > 0f)
        {
            var to = MemoryMarshal.CreateSpan(ref pose.FootX0, BeastPose.Count);
            var add = MemoryMarshal.CreateSpan(ref stride.FootX0, BeastPose.Count);
            for (int k = 0; k < BeastPose.Count; k++) to[k] += add[k] * alive;
        }
        if (!again) CountMove(puppet, in m);
        _stump = m.TailLost > 0f ? (GrownBack(m.TailLost), Math.Clamp(m.TailRaw, 0f, 1f)) : (1f, 0f);
        _kick = KickOf(in m, time, id);
        _snare = m.Death == null && !again ? m.Snare : default;
        _tie = !again && (m.Burn.Any || _snare.Any);
        bool armed = b.Armed && RiderArms;
        if (armed && !again) FollowHands(b, puppet, in m, in pose, yaw, fresh);
        if (armed) (_saddleHand, _saddleMeet) = (puppet.HandAt, puppet.MeetAt);
        PlaceBeast(rig, b, level, pos, yaw, team, in pose, in puppet.Beast, m.Death, id, again ? null : puppet);
        if (armed && !again && Streaks && level.Skinned && b.Holds) Streaking(puppet, in m, puppet.Grip, puppet.Blade, b.ItemReach, b.RiderTall, fresh);
        if (armed && b.Draws) AddSabre(b, level, team, again);
        if (HasMan(rig, level)) AddMan(rig, b, level, yaw, team, in m, in pace, pose.Yaw, time, id, again);
    }

    /// <summary>The steepest a beast's back tips to keep the feet of one end on the ground (a slope: rise over run).</summary>
    private const float MaxTip = 0.3f;

    /// <summary>How much of its mount's tipping forward and back a rider takes out by leaning the other way: it sits a rearing horse almost upright.</summary>
    private const float RiderKeeps = 0.78f;

    /// <summary>The trunk of a beast in pose <paramref name="j"/> tipped a further <paramref name="tip"/>: its hindquarters and forequarters, each turned about the waist.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Trunk(in BeastPose j, float tip, out M3 hind, out M3 fore)
    {
        var body = M3.Identity;
        body.TurnZ(j.Roll);
        body.TurnX(j.Pitch + tip);
        hind = body;
        hind.TurnY(-j.Bend * 0.5f);
        hind.TurnX(-j.Arch * 0.5f);
        fore = body;
        fore.TurnY(j.Bend * 0.5f);
        fore.TurnX(j.Arch * 0.5f);
        fore.TurnZ(j.Twist);
    }

    /// <summary>
    /// Writes the parts of beast <paramref name="rig"/> in pose <paramref name="j"/> standing at <paramref name="pos"/>
    /// facing <paramref name="yaw"/>; a dead one (<paramref name="death"/>) rolled over onto its side about the feet
    /// on that side as far as it has fallen. <paramref name="stand"/> is its pose without its stride: each end of it
    /// comes down only as far as that needs to keep its feet on the ground (a lunge, a crouch), so its stride's own
    /// rise and fall is as it was made. Where its mouths and the top of its back come to is kept in <paramref name="note"/>.
    /// </summary>
    private void PlaceBeast(Rig rig, Beast b, Level level, Vector3 pos, float yaw, Color team, in BeastPose j, in BeastPose stand, Death? death, int id, Puppet? note)
    {
        var heading = M3.Heading(yaw + j.Yaw);
        var root = heading;
        var at = pos;
        float side = FallsTo(id);
        if (death is { } d && d.Seconds > 0f)
        {
            float over = Toppled(d.Seconds, BeastLies(d)) * side;
            root.TurnZ(over);
            // About the feet on the side it falls to, its flank coming to rest on the ground.
            var about = new Vector3(-side * b.HalfWidth, 0f, 0f);
            float rest = Math.Abs(MathF.Sin(over)) * Math.Max(0f, b.Flank - b.HalfWidth);
            at += heading.Of(about.X, about.Y + rest, about.Z) - root.Of(about.X, about.Y, about.Z);
        }
        int parts = rig.Roles.Length;
        Span<M3> turn = stackalloc M3[parts];
        Span<Vector3> joint = stackalloc Vector3[parts];
        float loose = Math.Clamp(j.Loose, 0f, 1f);
        // Its back humps up and sags down from its hips and shoulders, which stay where its legs hold them.
        var waist = b.Waist + new Vector3(j.X, j.Y + 0.5f * b.Spine * MathF.Sin(0.5f * j.Arch), j.Z);
        Trunk(in j, 0f, out var hind, out var fore);
        var feet = MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in j.FootX0), 12);
        var standing = MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in stand.FootX0), 12);
        // How far each end must come down for its feet to stay on the ground, their legs a little bent.
        if (loose < 1f)
        {
            float foreSink = 0f, hindSink = 0f;
            var waist0 = b.Waist + new Vector3(stand.X, stand.Y + 0.5f * b.Spine * MathF.Sin(0.5f * stand.Arch), stand.Z);
            Trunk(in stand, 0f, out var hind0, out var fore0);
            for (int k = b.TwoLegged ? 2 : 0; k < 4; k++)
            {
                ref var leg = ref b.Leg[k];
                var from = waist0 + (k < 2 ? fore0 : hind0).Of(leg.Root - b.Waist);
                var to = leg.End + new Vector3(standing[3 * k], standing[3 * k + 1], standing[3 * k + 2]);
                float flat = new Vector2(to.X - from.X, to.Z - from.Z).LengthSquared();
                float reach = (leg.L1 + leg.L2) * 0.985f;
                float need = from.Y - (to.Y + MathF.Sqrt(MathF.Max(0f, reach * reach - flat)));
                if (k < 2) foreSink = Math.Max(foreSink, need); else hindSink = Math.Max(hindSink, need);
            }
            // On two legs nothing in front holds it up: all of it comes down as far as its hind feet need.
            if (b.TwoLegged) foreSink = hindSink;
            float most = 0.6f * b.LegLength;
            foreSink = Math.Min(foreSink, most);
            hindSink = Math.Min(hindSink, most);
            // Neither end further down than a back tips (a long-legged stag lunging would stand up on its hind legs):
            // past that its feet come along instead.
            float lean = MaxTip * b.Spine;
            foreSink = Math.Min(foreSink, hindSink + lean);
            hindSink = Math.Min(hindSink, foreSink + lean);
            foreSink *= 1f - loose;
            hindSink *= 1f - loose;
            if (foreSink > 0f || hindSink > 0f)
            {
                // Its middle by the mean of the two, tipped by their difference.
                waist.Y -= (foreSink + hindSink) / 2f;
                Trunk(in j, MathF.Atan((foreSink - hindSink) / b.Spine), out hind, out fore);
            }
        }
        Span<Vector3> stood = stackalloc Vector3[4];
        turn[b.Hind] = hind;
        joint[b.Hind] = waist + hind.Of(b.Pelvis - b.Waist);
        turn[b.Fore] = fore;
        joint[b.Fore] = waist;
        // The legs: each foot on the ground where the pose puts it, or hanging from its joint (dying), the knee or hock where it must be.
        for (int k = 0; k < 4; k++)
        {
            ref var leg = ref b.Leg[k];
            var end = k < 2 ? fore : hind;
            var top = waist + end.Of(leg.Root - b.Waist);
            var foot = leg.End + new Vector3(feet[3 * k], feet[3 * k + 1], feet[3 * k + 2]);
            // An arm hangs from its shoulder wherever its chest takes it: the pose moves its claws in the chest's own frame.
            if (b.TwoLegged && k < 2) foot = top + end.Of(leg.End - leg.Root + new Vector3(feet[3 * k], feet[3 * k + 1], feet[3 * k + 2]));
            if (loose > 0f)
            {
                // Limp: down from the body as it lies, forelegs thrown forward and hind legs back, the legs of its
                // upper side sunk towards the ground.
                bool upper = leg.End.X * side > 0f;
                float out_ = (k < 2 ? 1f : -1f) * j.Splay * (upper ? 1.3f : 0.7f);
                float droop = upper ? -side * 0.55f * j.Droop : side * 0.12f * j.Droop;
                float fold = j.Fold * (upper ? 1.2f : 0.8f);
                if (_kick.K > 0f)
                {
                    // Knocked over but alive, it runs lying down: every leg thrown out and drawn in again, one after another.
                    float beat = _kick.Time * 15f + k * 2.2f;
                    out_ += 0.75f * _kick.K * MathF.Sin(beat);
                    fold += 0.45f * _kick.K * MathF.Cos(beat);
                }
                var way = new Vector3(droop, -1f, out_).Normalized();
                var hang = top + end.Of(way) * ((leg.L1 + leg.L2) * (1f - 0.45f * Math.Clamp(fold, 0f, 1f)));
                foot = foot.Lerp(hang, loose);
            }
            Solve(foot - top, leg.L1, leg.L2, end.Of(b.Pole[k]), end.Of(new Vector3(0f, 1f, 0f)), out var d1, out var d2, out var n);
            var upperTurn = Frame(d1, n).Times(leg.UpperRest);
            turn[leg.Upper] = upperTurn;
            joint[leg.Upper] = top;
            turn[leg.Lower] = Frame(d2, n).Times(leg.LowerRest);
            joint[leg.Lower] = top + upperTurn.Of(leg.Mid - leg.Root);
            stood[k] = foot;
        }
        if (_tie) AddTie(b, id, in root, at, in fore, in hind, joint, stood);
        // The neck on the forequarters, the head on the neck, the tail on the hindquarters.
        if (b.Necks.Length > 0)
        {
            // More heads than one: each neck's lower half on the forequarters, its upper half on that, its head on that.
            var poses = MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in j.Neck0), 3);
            for (int n = 0; n < b.Necks.Length; n++)
            {
                ref readonly var c = ref b.Necks[n];
                ref readonly var p = ref poses[n];
                var lower = fore;
                lower.TurnY(p.Yaw + j.NeckYaw);
                lower.TurnX(p.Pitch + j.NeckPitch);
                lower.TurnZ(p.Roll);
                var stands = waist + fore.Of(c.At - b.Waist);
                turn[c.Lower] = lower;
                joint[c.Lower] = stands;
                var upper = lower;
                upper.TurnX(p.UpPitch);
                upper.TurnZ(p.UpRoll);
                var bends = stands + lower.Of(c.Mid - c.At);
                turn[c.Upper] = upper;
                joint[c.Upper] = bends;
                var skull = upper;
                skull.TurnY(p.HeadYaw + j.HeadYaw);
                skull.TurnX(p.HeadPitch + j.HeadPitch);
                skull.TurnZ(p.HeadRoll + j.HeadRoll);
                turn[c.Head] = skull;
                joint[c.Head] = bends + upper.Of(c.Skull - c.Mid);
            }
        }
        else
        {
            var neck = fore;
            neck.TurnY(j.NeckYaw);
            neck.TurnX(j.NeckPitch);
            var neckAt = waist + fore.Of(b.NeckAt - b.Waist);
            turn[b.Neck] = neck;
            joint[b.Neck] = neckAt;
            var head = neck;
            head.TurnY(j.HeadYaw);
            head.TurnX(j.HeadPitch);
            head.TurnZ(j.HeadRoll);
            turn[b.Head] = head;
            joint[b.Head] = neckAt + neck.Of(b.Skull - b.NeckAt);
        }
        // A centaur's own body stands on its shoulders in place of that neck and head (DetailedUnits.Centaurs.cs).
        bool man = HasMan(rig, level);
        if (man)
            _mount = (false, root.Times(fore), at + root.Of(waist + fore.Of(new Vector3(0f, rig.ManLift, 0f) - b.Waist)), heading, pos, rig.ManLift,
                MathF.Asin(Math.Clamp(-fore.Yz, -1f, 1f)), MathF.Asin(Math.Clamp(fore.Yx, -1f, 1f)));
        if (b.Tail >= 0)
        {
            var tail = hind;
            tail.TurnY(j.TailYaw);
            tail.TurnX(j.TailPitch);
            turn[b.Tail] = tail;
            joint[b.Tail] = waist + hind.Of(b.TailAt - b.Waist);
            // Where it lies, for a lizard's that comes off (DetailedUnits.Tails.cs).
            if (b.TwoLegged && note != null) NoteTail(note, at + root.Of(joint[b.Tail]), root.Times(tail).Of(b.TailWay * (b.TailLength * _stump.Grown)));
        }
        if (_tie)
        {
            var (withers, skull) = b.Necks.Length > 0 ? (joint[b.Necks[0].Lower], joint[b.Necks[0].Head]) : (joint[b.Neck], joint[b.Head]);
            Tied[^1] = Tied[^1] with { Spined = true, Rump = at + root.Of(b.Tail >= 0 ? joint[b.Tail] : joint[b.Hind]), Withers = at + root.Of(withers), Skull = at + root.Of(skull) };
        }
        if (b.Rider >= 0)
        {
            // Its rider, where it sits on the forequarters: upright for the most part however its mount is tipped under
            // it, for as long as it has the strength, and turned as its own pose says on top of that; its head on it.
            float keeps = 1f - loose;
            float tipped = MathF.Asin(Math.Clamp(-fore.Yz, -1f, 1f)), rolled = MathF.Asin(Math.Clamp(fore.Yx, -1f, 1f));
            var rider = fore;
            rider.TurnX(-RiderKeeps * tipped * keeps);
            rider.TurnZ(-0.6f * rolled * keeps);
            rider.TurnY(j.RiderYaw);
            rider.TurnX(j.RiderPitch);
            rider.TurnZ(j.RiderRoll);
            var seat = waist + fore.Of(b.Seat - b.Waist);
            turn[b.Rider] = rider;
            joint[b.Rider] = seat;
            var face = rider;
            face.TurnY(j.RiderHeadYaw);
            face.TurnX(j.RiderHeadPitch);
            turn[b.RiderHead] = face;
            joint[b.RiderHead] = seat + rider.Of(b.RiderNeck - b.Seat);
            if (_tie) Tied[^1] = Tied[^1] with { Ridden = true, Seat = at + root.Of(seat), RiderNeck = at + root.Of(joint[b.RiderHead]) };
            if (b.RiderTail >= 0)
            {
                // Its own tail lies along its mount's back: it goes with the mount under it rather than with the
                // rider's leaning and turning, and takes a share of those the other way, as a tail does.
                var tail = fore;
                tail.TurnY(j.RiderTailYaw - 0.35f * j.RiderYaw * keeps);
                tail.TurnX(j.RiderTailPitch + 0.3f * j.RiderPitch * keeps);
                turn[b.RiderTail] = tail;
                joint[b.RiderTail] = seat + rider.Of(b.RiderTailAt - b.Seat);
            }
            if (b.Armed) PlaceSaddle(b, in j, in rider, seat, in root, at, turn, joint, note);
        }
        if (note != null)
        {
            // What it spits comes out from between its jaws, a little short of the end of its nose.
            Vector3 Jaws(int head, Vector3 skull, Vector3 nose, Span<M3> turns, Span<Vector3> joints) => at + root.Of(joints[head] + turns[head].Of((nose - skull) * 0.85f));
            if (b.Necks.Length > 0)
            {
                note.MouthCount = Math.Min(3, b.Necks.Length);
                for (int n = 0; n < note.MouthCount; n++)
                {
                    var jaws = Jaws(b.Necks[n].Head, b.Necks[n].Skull, b.Necks[n].Nose, turn, joint);
                    if (n == 0) note.Mouth = jaws; else if (n == 1) note.Mouth1 = jaws; else note.Mouth2 = jaws;
                }
            }
            else (note.MouthCount, note.Mouth) = (1, Jaws(b.Head, b.Skull, b.Nose, turn, joint));
            note.Perch = at + root.Of(waist + fore.Of(b.Perch - b.Waist));
            note.Middle = at + root.Of(waist);
            note.Yoke = at + root.Of(waist + fore.Of(Yoke - b.Waist));
            // A pack lies along the whole back, and so between the turns of its two ends.
            var back = M3.Identity;
            back.TurnZ(j.Roll);
            back.TurnX(j.Pitch);
            (note.Back, note.BackTurn) = (at + root.Of(waist + back.Of(b.Back - b.Waist)), root.Times(back));
            note.MouthsFrame = _frameNo;
            if (_gore.Open != 0)
            {
                int lame = (int)(Chance(id, 62) * 3.99f);
                if (b.TwoLegged) lame |= 2;
                PlaceWounds(note.Mouth, at + root.Of(waist + fore.Of((b.Perch - b.Waist) * new Vector3(1f, 0.1f, 1f))), at + root.Of(joint[b.Leg[lame].Lower]));
            }
        }
        // Each part about its joint, and, for its skin, how it is turned from the part above it.
        bool tinted = Splay > 0f || Bend;
        for (int p = 0; p < parts; p++)
        {
            if (man && (p == b.Neck || p == b.Head)) continue;
            var m = root.Times(turn[p]);
            var o = at + root.Of(joint[p]);
            // What is left of a tail that was shed: a stump, raw at first.
            float wash = _wash;
            var hue = team;
            if (p == b.Tail && _stump.Grown < 0.999f)
            {
                m = Stubbed(in m, b.TailWay, _stump.Grown);
                hue = Raw(team, _stump.Raw);
            }
            if (_gore.Any) _stain = StainOf(b.BoneOf[p], b, in _gore, _goreOf);
            if (level.Skinned)
            {
                var q = Quaternion.Identity;
                int above = b.Above[p];
                if (above >= 0)
                {
                    q = turn[p].T().Times(turn[above]).Quat();
                    if (q.W < 0f) q = -q;
                }
                // Looking at how a model is cut (--lab=cut): each part in a colour of its own.
                WriteSkinned(level.Parts[p], in m, o, tinted ? BeastTints[(int)b.BoneOf[p]] : hue, q, tinted);
                if (level.Shadow != null) WriteSkinned(level.Shadow[p], in m, o, hue, q);
            }
            else
            {
                // Voxels are kept about the model's feet, not the part's joint.
                var pivot = rig.Pivots[p];
                o -= m.Of(pivot.X, pivot.Y, pivot.Z);
                Write(level.Parts[p], m.Xx, m.Xy, m.Xz, o.X, m.Yx, m.Yy, m.Yz, o.Y, m.Zx, m.Zy, m.Zz, o.Z, hue);
                if (level.Shadow != null) Write(level.Shadow[p], m.Xx, m.Xy, m.Xz, o.X, m.Yx, m.Yy, m.Yz, o.Y, m.Zx, m.Zy, m.Zz, o.Z, hue);
            }
            _wash = wash;
            _stain = Vector3.Zero;
        }
    }

    /// <summary>The colours of scripts/rig-beast.py's map, by <see cref="BeastBone"/>.</summary>
    private static readonly Color[] BeastTints =
    {
        new(1f, 1f, 1f), new(0.6f, 0.6f, 0.65f), new(0.67f, 0.47f, 1f), new(1f, 0.55f, 0.8f), new(1f, 0.6f, 0.15f),
        new(0.3f, 0.45f, 1f), new(0.3f, 0.85f, 1f), new(0.15f, 0.25f, 0.8f), new(0f, 0.6f, 0.8f),
        new(0.25f, 0.75f, 0.25f), new(0.75f, 0.95f, 0.35f), new(0.1f, 0.5f, 0.1f), new(0.55f, 0.75f, 0.15f),
        new(0.98f, 0.86f, 0.24f), new(0.9f, 0.27f, 0.24f),
        new(0.82f, 0.7f, 1f), new(0.59f, 0.35f, 0.86f), new(0.78f, 0.63f, 0.96f), new(1f, 0.43f, 0.67f),
        new(0.47f, 0.27f, 0.75f), new(0.73f, 0.59f, 0.92f), new(0.92f, 0.35f, 0.59f),
        new(0.78f, 0.63f, 0.12f),
        new(1f, 0.24f, 0.12f), new(1f, 0.59f, 0.24f), new(0.24f, 1f, 0.78f), new(0.16f, 0.35f, 1f), new(0.43f, 0.78f, 1f),
    };
}
