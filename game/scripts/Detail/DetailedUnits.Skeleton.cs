using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Godot;
using Rts.Sim.Units;

namespace Rts.Game.Detail;

/// <summary>
/// How rigged units move (see <see cref="Skeleton"/>): units whose arms bend at the elbow and wrist and whose legs
/// bend at the knee. What a unit is doing (<see cref="Motion"/>) is turned into a pose it aims for
/// (<see cref="AimSkel"/>, a <see cref="Pose"/>), which says where things go rather than how each joint is turned:
/// where each hand is from its shoulder and which way the thing in it points, where each foot is on the ground,
/// how the hips, chest and head are turned. The pose it is drawn in follows on a spring per number, as for the
/// stiff models (<see cref="Puppet"/>), and the joints are then worked out from it (<see cref="PlaceSkel"/>): an arm
/// or a leg is two bones of fixed lengths between the shoulder and the hand, or the hip and the foot, so the elbow
/// or the knee goes where it must (<see cref="Solve"/>). Feet therefore stay where they are put while the body
/// lunges, sinks or leans over them, a sword's point leads its cut, and a shield comes up square.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>An arm or a leg as the model stands (metres): its joints, its bones' lengths and how they lie.</summary>
    private struct Limb
    {
        public Vector3 Root, Mid, End;
        public float L1, L2;
        /// <summary>The bones' own axes as it stands (along the bone, the hinge, across), turned back: see <see cref="Frame"/>.</summary>
        public M3 UpperRest, LowerRest;
        /// <summary>For an arm: the way the hand is from the shoulder as it stands, as a pose gives it.</summary>
        public float Pitch, Spread, Reach;
        /// <summary>
        /// For an arm: the way its hand lies from its shoulder as it stands, and how far round that line its elbow is
        /// from where an elbow would be of itself (radians, see <see cref="ArmPole"/>). Near how it stands the arm keeps
        /// that turn, so a unit standing still stands exactly as it was modelled.
        /// </summary>
        public Vector3 Way0;
        public float Swivel0;
        public int Upper, Lower, Hand;
    }

    /// <summary>A rigged model's bones, ready to pose.</summary>
    private sealed class Skel
    {
        public Vector3 Centre, Waist, Neck, Snout, Breast;
        public int Pelvis, Chest, Head;
        public Limb[] Arm = new Limb[2], Leg = new Limb[2];
        public bool[] HasArm = new bool[2];
        public bool HasLegs;
        /// <summary>It rises from a beast's shoulders (a centaur's upper body, <c>DetailedUnits.Centaurs.cs</c>): it has no legs of its own.</summary>
        public bool OnBeast;
        /// <summary>It is a person's body that what ails a person shows in, on legs of its own or on a beast's.</summary>
        public bool Stands => HasLegs || OnBeast;
        /// <summary>The side (0 towards -x, 1 towards +x) of the weapon arm, of the arm with a shield (-1 for none), and of the leg that leads the walk.</summary>
        public int Weapon, Shield = -1, Lead;
        public Held[] Item = new Held[2];
        public Vector3[] ItemAxis = new Vector3[2];
        /// <summary>How far a rod reaches from its grip, and how tall the model stands (metres).</summary>
        public float[] ItemReach = new float[2];
        public float Height;
        public float LegLength, ArmLength;
        /// <summary>The bone above each part's, as a part (-1 for the hips).</summary>
        public int[] Above = Array.Empty<int>();
        public RigBone[] BoneOf = Array.Empty<RigBone>();
        /// <summary>Half the distance between its feet as it stands.</summary>
        public float Stance;
        /// <summary>
        /// For a bowman, once looked for (see <see cref="FindBow"/>): the two ends of the bow in its weapon hand, from
        /// that hand's joint as the model stands (metres).
        /// </summary>
        public bool BowSought, HasBow;
        public Vector3 BowTop, BowBottom;
        /// <summary>Wings on its back (a fairy's): each side's part (-1 for none) and where it grows from the back.</summary>
        public int[] Wing = { -1, -1 };
        public Vector3[] WingRoot = new Vector3[2];
        public bool Winged;
        /// <summary>
        /// One astride its neck (see <c>DetailedUnits.Astride.cs</c>): its body's part, its head's and its weapon arm's
        /// (-1 for none), where each turns as the model stands, and the side its weapon arm is on (-1 or 1).
        /// </summary>
        public int Rider = -1, RiderHead = -1, RiderArm = -1;
        public Vector3 Seat, RiderNeck, RiderShoulder;
        public float RiderArmSide = 1f;
        /// <summary>
        /// Its tail (see <c>DetailedUnits.Tails.cs</c>): each piece's part, where each starts and its tip as the model
        /// stands, the way each lies and how long it is; how long and how thick (half across) it is in all, and whether
        /// it is a heavy one, a lizard's, or a thin one, a rat's (1 to 0).
        /// </summary>
        public bool Tailed;
        public int[] TailPart = new int[Skeleton.TailPieces];
        public Vector3[] TailAt = new Vector3[Skeleton.TailPieces + 1], TailWay = new Vector3[Skeleton.TailPieces];
        public float[] TailLen = new float[Skeleton.TailPieces];
        public float TailLength, TailThick, TailHeavy;
        /// <summary>Where goods it carries rest on it (see <see cref="Skeleton.ShoulderTop"/>), in metres.</summary>
        public Vector3[] ShoulderTop = new Vector3[2];
        public float BackZ, BellyZ, FrontZ, RearZ;
        public float[] HeadSide = new float[2];
        /// <summary>Where what it digs is heaped in a basket of its own, in metres, and how big (0 for none; see <see cref="RigDef.Basket"/>).</summary>
        public Vector3 Basket;
        public float BasketSize;
    }

    private static float SideOf(int side) => side == 0 ? -1f : 1f;

    private static Skel MakeSkel(Skeleton s)
    {
        const float u = Sculpt.UnitSize;
        var sk = new Skel
        {
            Waist = s.Waist * u, Neck = s.Neck * u, Centre = (s.Hip[0] + s.Hip[1]) / 2f * u,
            Pelvis = s.Part[(int)RigBone.Pelvis], Chest = s.Part[(int)RigBone.Chest], Head = s.Part[(int)RigBone.Head],
            Snout = s.Snout * u, Breast = s.Breast * u,
            Weapon = s.Weapon, Item = s.Item, HasLegs = s.HasLeg[0] && s.HasLeg[1], BoneOf = s.BoneOf, Height = s.Height * u,
        };
        sk.Above = new int[s.BoneOf.Length];
        for (int p = 0; p < sk.Above.Length; p++)
        {
            var up = s.BoneOf[p];
            if (up == RigBone.Pelvis) { sk.Above[p] = -1; continue; }
            do up = Skeleton.Parent(up); while (s.Part[(int)up] < 0);
            sk.Above[p] = s.Part[(int)up];
        }
        (sk.BackZ, sk.BellyZ, sk.FrontZ, sk.RearZ) = (s.BackZ * u, s.BellyZ * u, s.FrontZ * u, s.RearZ * u);
        (sk.Basket, sk.BasketSize) = (new Vector3(s.Basket.X, s.Basket.Y, s.Basket.Z) * u, s.Basket.W);
        for (int side = 0; side < 2; side++)
        {
            float x = SideOf(side);
            (sk.ShoulderTop[side], sk.HeadSide[side]) = (s.ShoulderTop[side] * u, s.HeadSide[side] * u);
            sk.HasArm[side] = s.HasArm[side];
            sk.ItemAxis[side] = s.ItemAxis[side];
            sk.ItemReach[side] = s.ItemReach[side] * u;
            // A shield's face is the side of it away from the body.
            if (s.Item[side] == Held.Shield && sk.ItemAxis[side].Dot(new Vector3(x, 0f, 0.5f)) < 0f) sk.ItemAxis[side] = -sk.ItemAxis[side];
            if (s.HasWing[side] && s.Part[(int)RigBone.WingL + side] is >= 0 and var wing)
                (sk.Wing[side], sk.WingRoot[side], sk.Winged) = (wing, s.WingRoot[side] * u, true);
            if (s.HasArm[side])
            {
                int b = (int)RigBone.UpperArmL + 3 * side;
                var arm = new Limb
                {
                    Root = s.Shoulder[side] * u, Mid = s.Elbow[side] * u, End = s.Wrist[side] * u,
                    Upper = s.Part[b], Lower = s.Part[b + 1], Hand = s.Part[b + 2],
                };
                var d = (arm.End - arm.Root).Normalized();
                var own = Across(ArmPole(x, d, 0f), d, new Vector3(x, 0f, -0.3f));
                var bent = Measure(ref arm, own, 0.12f);
                arm.Way0 = d;
                arm.Swivel0 = MathF.Atan2(d.Dot(own.Cross(bent)), own.Dot(bent));
                arm.Spread = MathF.Asin(Math.Clamp(x * d.X, -1f, 1f));
                arm.Pitch = MathF.Atan2(-d.Z, -d.Y);
                // An arm held up is up by way of the front, not swung round behind.
                if (arm.Pitch > 1.2f) arm.Pitch -= MathF.Tau;
                arm.Reach = (arm.End - arm.Root).Length() / (arm.L1 + arm.L2);
                sk.Arm[side] = arm;
                sk.ArmLength = Math.Max(sk.ArmLength, arm.L1 + arm.L2);
                if (s.Item[side] == Held.Shield && sk.Shield < 0) sk.Shield = side;
            }
            if (sk.HasLegs)
            {
                int b = (int)RigBone.ThighL + 2 * side;
                var leg = new Limb
                {
                    Root = s.Hip[side] * u, Mid = s.Knee[side] * u, End = s.Ankle[side] * u,
                    Upper = s.Part[b], Lower = s.Part[b + 1], Hand = -1,
                };
                // Boots under a robe: one bone from the hip.
                if (leg.Upper < 0) leg.Mid = (leg.Root + leg.End) / 2f;
                // A knee bends forward whichever way the model's own happens to lean.
                Measure(ref leg, new Vector3(x * 0.12f, 0f, 1f), float.PositiveInfinity);
                leg.Way0 = (leg.End - leg.Root).Normalized();
                sk.Leg[side] = leg;
                sk.LegLength = Math.Max(sk.LegLength, leg.L1 + leg.L2);
            }
        }
        if (s.HasRider && s.Part[(int)RigBone.Rider] is >= 0 and var rider)
        {
            (sk.Rider, sk.Seat) = (rider, s.Seat * u);
            if (s.HasRiderHead && s.Part[(int)RigBone.RiderHead] is >= 0 and var riderHead)
                (sk.RiderHead, sk.RiderNeck) = (riderHead, s.RiderNeck * u);
            if (s.HasRiderArm && s.Part[(int)RigBone.RiderArm] is >= 0 and var riderArm)
                (sk.RiderArm, sk.RiderShoulder, sk.RiderArmSide) = (riderArm, s.RiderShoulder * u, s.RiderShoulder.X < s.Seat.X ? -1f : 1f);
        }
        MakeTail(s, sk);
        // The walk leads with the leg opposite the weapon, so its arm swings forward with that leg's stride.
        sk.Lead = 1 - sk.Weapon;
        if (sk.HasLegs) sk.Stance = Math.Abs(sk.Leg[1].End.X - sk.Leg[0].End.X) / 2f;
        if (sk.Shield == sk.Weapon) sk.Shield = -1;
        return sk;
    }

    /// <summary>
    /// The lengths of a limb's bones and their axes as it stands. Its hinge is the one it is already bent about if it
    /// is bent by more than <paramref name="bent"/> of its length, else the one <paramref name="pole"/> gives.
    /// Returns the way its middle joint is bent, square to the line from its root to its end.
    /// </summary>
    private static Vector3 Measure(ref Limb l, Vector3 pole, float bent)
    {
        l.L1 = Math.Max(1e-4f, (l.Mid - l.Root).Length());
        l.L2 = Math.Max(1e-4f, (l.End - l.Mid).Length());
        var along = (l.End - l.Root).Normalized();
        var off = l.Mid - l.Root - along * (l.Mid - l.Root).Dot(along);
        var perp = off.Length() > bent * (l.L1 + l.L2) ? off.Normalized() : Across(pole, along, Vector3.Up);
        var n = along.Cross(perp).Normalized();
        l.UpperRest = Frame((l.Mid - l.Root) / l.L1, n).T();
        l.LowerRest = Frame((l.End - l.Mid) / l.L2, n).T();
        return perp;
    }

    /// <summary>A bone's axes as columns: along it (<paramref name="d"/>), its hinge (<paramref name="n"/>, made square to it), and across.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static M3 Frame(Vector3 d, Vector3 n)
    {
        n -= d * n.Dot(d);
        float len = n.Length();
        n = len > 1e-5f ? n / len : Across(Vector3.Forward, d, Vector3.Up);
        return M3.Cols(d, n, d.Cross(n));
    }

    /// <summary>The part of <paramref name="pole"/> square to <paramref name="along"/>, a unit long; of <paramref name="other"/> where the pole lies along it.</summary>
    private static Vector3 Across(Vector3 pole, Vector3 along, Vector3 other)
    {
        var p = pole - along * pole.Dot(along);
        float len = p.Length();
        if (len < 0.25f)
        {
            var q = other - along * other.Dot(along);
            p += q * ((0.25f - len) * 4f);
            len = p.Length();
            if (len < 1e-5f) return along.Cross(Vector3.Right).Normalized();
        }
        return p / len;
    }

    /// <summary>
    /// Which way an elbow points (the chest's frame) for an arm on the side <paramref name="x"/> (-1 or 1) reaching
    /// along <paramref name="along"/>: down, back and out with the arm low, forward and out with it overhead;
    /// <paramref name="raise"/> lifts it out to the side (1: level with the shoulder).
    /// </summary>
    private static Vector3 ArmPole(float x, Vector3 along, float raise)
    {
        float up = Mathf.SmoothStep(0.1f, 0.85f, along.Y);
        var pole = new Vector3(x * Mix(0.35f, 0.7f, up), Mix(-0.75f, 0.15f, up), Mix(-0.55f, 0.6f, up));
        if (raise != 0f) pole += new Vector3(x * 0.8f, 0.7f, -0.25f) * raise;
        return pole;
    }

    /// <summary>
    /// A limb of two bones <paramref name="l1"/> and <paramref name="l2"/> long reaching <paramref name="to"/> from its
    /// root, its middle joint bent towards <paramref name="pole"/> (<paramref name="other"/> where the pole lies along
    /// it): the way each bone lies and the hinge between them. A place out of reach is reached towards.
    /// </summary>
    private static void Solve(Vector3 to, float l1, float l2, Vector3 pole, Vector3 other, out Vector3 d1, out Vector3 d2, out Vector3 n)
    {
        float dist = to.Length();
        var along = dist > 1e-6f ? to / dist : Vector3.Down;
        dist = Math.Clamp(dist, MathF.Abs(l1 - l2) + 0.02f * (l1 + l2), (l1 + l2) * 0.999f);
        var perp = Across(pole, along, other);
        float a = (l1 * l1 - l2 * l2 + dist * dist) / (2f * dist);
        float b = MathF.Sqrt(MathF.Max(0f, l1 * l1 - a * a));
        var mid = along * a + perp * b;
        d1 = mid / l1;
        d2 = (along * dist - mid) / l2;
        n = along.Cross(perp);
    }

    /// <summary>
    /// A pose of a rigged unit: where its feet, hands and what they hold go, and how its hips, chest and head are
    /// turned (radians, metres). An arm is given by the way its hand lies from its shoulder, as for the stiff models
    /// (pitch: 0 hanging, negative forward, -pi/2 level, -pi overhead; spread out to its own side; sweep round the
    /// body, towards its own side or, negative, across the chest), how far of the arm's length the hand is out
    /// (reach), how far its elbow is lifted out to the side, and, as far as it is aimed (0: as the forearm carries
    /// it), the pitch and yaw of the thing in its hand (pitch as for the arm; yaw towards its own side).
    /// A is the free arm and the leg that leads the walk, B the weapon arm and the other leg.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Pose
    {
        /// <summary>Each foot from where it stands at rest, in the unit's own frame: out to its side, up, forward.</summary>
        public float FootAX, FootAY, FootAZ, FootBX, FootBY, FootBZ;
        /// <summary>How far its legs are off the ground and hang from the hips instead (dying), then each leg's swing, spread and how far its knee is bent.</summary>
        public float Loose, LegA, LegB, LegSpread, KneeA, KneeB;
        /// <summary>The chest about the waist (forward, turned towards +x, tilted) and the hips about their middle.</summary>
        public float Lean, Twist, Roll, HipLean, HipTwist, HipRoll;
        public float Nod, Turn, Tilt;
        public float ArmA, SpreadA, SweepA, ReachA, ElbowA, AimA, BladeA, YawA;
        public float ArmB, SpreadB, SweepB, ReachB, ElbowB, AimB, BladeB, YawB;
        /// <summary>
        /// How far its weapon hand is brought to where it wards a blow off, and how far the thing in it is turned to
        /// pass through the point where it meets a foe's weapon (see <c>DetailedUnits.Parry.cs</c>; the two places
        /// themselves are not followed on springs: see <see cref="Puppet.HandAt"/>).
        /// </summary>
        public float Parry, Meet;
        /// <summary>The hips moved in the unit's own frame (to its side, up, forward) and the whole unit turned.</summary>
        public float X, Y, Z, Yaw;
        /// <summary>
        /// A wyvern on all fours (see <see cref="OnAllFours"/>): how far its arms are planted on the ground as forelegs
        /// rather than where the arm numbers above put them, and each forefoot up and forward from where it is planted.
        /// </summary>
        public float Plant, HandAY, HandAZ, HandBY, HandBZ;
        /// <summary>
        /// Wings on its back (see <c>DetailedUnits.Wings.cs</c>): how far they are swept back from where the model holds
        /// them (radians; negative, spread forward) and how wide they beat about that (radians).
        /// </summary>
        public float WingFold, WingBeat;
        /// <summary>
        /// One astride its neck (see <c>DetailedUnits.Astride.cs</c>): its body on the chest that carries it (forward,
        /// turned towards +x, tilted), its head on that (down, turned towards +x), and its weapon arm about the
        /// shoulder, from where the model holds it (brought forward and down; negative, raised back; and out to its side).
        /// </summary>
        public float RiderLean, RiderTwist, RiderRoll, RiderNod, RiderTurn, RiderArm, RiderArmOut;
        public const int Count = 57;
        public const int Body = 12, Head = 18, Arms = 21, Root = 39, Rider = 50;
    }

    private static void Follow(Puppet p, ref Pose want, in Feel feel, float dt)
    {
        var at = MemoryMarshal.CreateSpan(ref p.Pose.FootAX, Pose.Count);
        var vel = MemoryMarshal.CreateSpan(ref p.PoseVel.FootAX, Pose.Count);
        var to = MemoryMarshal.CreateSpan(ref want.FootAX, Pose.Count);
        for (int k = 0; k < Pose.Count; k++)
        {
            float omega, damp;
            if (k < Pose.Body) (omega, damp) = (feel.Legs, feel.LegsDamp);
            else if (k < Pose.Head) (omega, damp) = (feel.Body, feel.BodyDamp);
            else if (k < Pose.Arms) (omega, damp) = (feel.Head, feel.HeadDamp);
            else if (k < Pose.Root) (omega, damp) = (feel.Arms, feel.ArmsDamp);
            else if (k < Pose.Rider) (omega, damp) = (feel.Root, feel.RootDamp);
            // One astride its neck is not part of the body under it: it comes after it, loosely.
            else (omega, damp) = (feel.Body * 0.7f, feel.BodyDamp * 0.8f);
            Spring(ref at[k], ref vel[k], to[k], omega, damp, dt);
        }
    }

    // ---- The walk ----------------------------------------------------------------------------------------

    /// <summary>The ground a whole cycle of both legs covers, in leg lengths, at a walk and at a run.</summary>
    private const float WalkStride = 1.6f, RunStride = 3.3f;

    /// <summary>
    /// How a rigged unit's legs go at a speed (metres a second): the ground covered by a whole cycle of both legs, the
    /// share of it each foot is on the ground, and how much of a run it is (0 a walk, 1 a run). Short legs take
    /// quick short steps; faster, the stride lengthens and the feet leave the ground between steps.
    /// </summary>
    private static (float Stride, float Contact, float Run) GaitAt(Skel sk, float speed)
    {
        float leg = Math.Max(0.05f, sk.LegLength);
        float run = Mathf.SmoothStep(0.45f, 1.05f, speed / MathF.Sqrt(9.8f * leg));
        return (leg * Mix(WalkStride, RunStride, run), Mix(0.56f, 0.3f, run), run);
    }

    /// <summary>1 for one going the way it faces or to its side, -1 for one on many legs going backwards: they take their steps the other way round.</summary>
    private static float Onward(float way) => MathF.Cos(way) < -0.25f ? -1f : 1f;

    /// <summary>
    /// The same going <paramref name="way"/> off the way it faces (radians): to the side or backwards it takes shorter,
    /// quicker steps, its feet longer on the ground and neither crossing the other.
    /// </summary>
    private static (float Stride, float Contact, float Run) Footwork(in (float Stride, float Contact, float Run) gait, float way)
    {
        float off = Mathf.SmoothStep(0.35f, 1.3f, Math.Abs(way));
        return (gait.Stride * Mix(1f, 0.58f, off), Mix(gait.Contact, Math.Max(gait.Contact, 0.55f), off), gait.Run * (1f - 0.7f * off));
    }

    /// <summary>
    /// Where a foot is <paramref name="u"/> (0..1) of the way through its cycle, from where it stands at rest: on the
    /// ground and carried back under the body for the first <paramref name="contact"/> of it, at the speed the ground
    /// goes by, so it does not slide; then lifted and swung forward, leaving and meeting the ground at that same speed.
    /// </summary>
    private static (float Up, float Forward) Step(float u, float stride, float contact, float lift)
    {
        float travel = contact * stride, front = 0.45f * travel, back = front - travel;
        if (u < contact) return (0f, front - u * stride);
        float t = (u - contact) / (1f - contact);
        // Leaving and landing at the ground's speed: a curve from the toe-off to the next footfall with that slope at both ends.
        float m = -stride * (1f - contact), t2 = t * t, t3 = t2 * t;
        float z = (2f * t3 - 3f * t2 + 1f) * back + (t3 - 2f * t2 + t) * m + (-2f * t3 + 3f * t2) * front + (t3 - t2) * m;
        // Up quickly behind (the heel kicked up), down gently in front.
        float h = MathF.Sin(MathF.PI * MathF.Pow(t, 0.8f));
        return (lift * h * h, z);
    }

    // ---- The pose a rigged unit aims for -----------------------------------------------------------------

    /// <summary>An arm in a blow: the way the hand lies from the shoulder, how far out, and the thing in the hand (NaN: as the arm carries it).</summary>
    private readonly record struct ArmAt(float Pitch, float Spread, float Sweep, float Reach = 0.85f, float Blade = float.NaN, float Yaw = 0f, float Elbow = 0f)
    {
        public static ArmAt Between(in ArmAt a, in ArmAt b, float t) => new(
            Mix(a.Pitch, b.Pitch, t), Mix(a.Spread, b.Spread, t), Mix(a.Sweep, b.Sweep, t), Mix(a.Reach, b.Reach, t),
            float.IsNaN(a.Blade) ? b.Blade : float.IsNaN(b.Blade) ? a.Blade : Mix(a.Blade, b.Blade, t),
            Mix(a.Yaw, b.Yaw, t), Mix(a.Elbow, b.Elbow, t));
    }

    /// <summary>
    /// A rigged unit's upper body in a blow, as if the weapon were in the hand on the +x side: the chest's twist
    /// (positive drawing the weapon's shoulder back), lean and roll, the head's nod, the weapon arm and the free arm,
    /// how far apart the feet stand fore and aft (in leg lengths), and the hips forward and up (in body heights).
    /// </summary>
    private struct Guard2
    {
        public float Twist, Lean, Roll, Nod;
        public ArmAt W, F;
        public float Feet, Z, Y;

        public static Guard2 Between(in Guard2 a, in Guard2 b, float t) => new()
        {
            Twist = Mix(a.Twist, b.Twist, t), Lean = Mix(a.Lean, b.Lean, t), Roll = Mix(a.Roll, b.Roll, t), Nod = Mix(a.Nod, b.Nod, t),
            W = ArmAt.Between(a.W, b.W, t), F = ArmAt.Between(a.F, b.F, t),
            Feet = Mix(a.Feet, b.Feet, t), Z = Mix(a.Z, b.Z, t), Y = Mix(a.Y, b.Y, t),
        };
    }

    private static Guard2 G(float twist, float lean, ArmAt w, ArmAt f, float feet = 0.3f, float z = 0f, float y = 0f, float nod = 0f, float roll = 0f) =>
        new() { Twist = twist, Lean = lean, Roll = roll, Nod = nod, W = w, F = f, Feet = feet, Z = z, Y = y };

    private static ArmAt A(float pitch, float spread, float sweep, float reach = 0.85f, float blade = float.NaN, float yaw = 0f, float elbow = 0f) =>
        new(pitch, spread, sweep, reach, blade, yaw, elbow);

    /// <summary>
    /// The three poses of a blow of <paramref name="style"/> for a rigged unit: standing ready between blows, wound up
    /// for it, and as it lands. <paramref name="stroke"/> picks one of the style's strokes; a
    /// <paramref name="finisher"/> is the heavy one that ends a fight.
    /// </summary>
    private static void Strokes(Strike style, int stroke, bool finisher, bool shield, out Guard2 ready, out Guard2 wound, out Guard2 hit)
    {
        Strokes(style, stroke, finisher, out ready, out wound, out hit);
        if (!shield || style is not (Strike.Swing or Strike.Thrust or Strike.Lance or Strike.Throw or Strike.Jab)) return;
        // A shield on the other arm is kept between its bearer and the foe, its face to the front: pushed out as the
        // blow is wound up, and swung aside out of the blow's way as it lands.
        ready.F = A(-1.05f, 0.05f, -0.40f, 0.58f, -MathF.PI / 2f, 0.1f);
        wound.F = A(-1.15f, 0.10f, -0.30f, 0.68f, -MathF.PI / 2f, 0.25f);
        hit.F = A(-0.75f, 0.45f, 0.35f, 0.55f, -MathF.PI / 2f, 1.0f);
    }

    private static void Strokes(Strike style, int stroke, bool finisher, out Guard2 ready, out Guard2 wound, out Guard2 hit)
    {
        switch (style)
        {
            case Strike.Swing:
                // On guard: the blade up in front of it, the other hand out for balance.
                ready = G(0.30f, 0.10f, A(-0.95f, 0.25f, 0.15f, 0.62f, -2.5f), A(-0.75f, 0.20f, -0.30f, 0.60f), 0.30f);
                if (finisher)
                {
                    // Both hands to the hilt high over the head, up on its toes, then the whole body thrown down into it.
                    wound = G(0.10f, -0.30f, A(-3.0f, 0.10f, -0.15f, 0.85f, -4.4f), A(-2.9f, 0.0f, -0.5f, 0.8f), 0.20f, -0.10f, 0.07f, -0.25f);
                    hit = G(-0.15f, 0.52f, A(-0.85f, 0.0f, -0.25f, 0.95f, -0.9f), A(-0.8f, 0.0f, -0.5f, 0.85f), 0.60f, 0.22f, 0f, 0.2f);
                }
                else switch (stroke % 3)
                {
                    case 0:
                        // A cut from high on the weapon's side down across the body.
                        wound = G(0.80f, -0.06f, A(-2.5f, 0.55f, 0.6f, 0.6f, -4.1f, 0.5f), A(-1.0f, 0.30f, -0.30f, 0.7f), 0.32f, -0.05f);
                        hit = G(-0.50f, 0.20f, A(-0.9f, -0.1f, -0.75f, 0.95f, -1.25f, -0.9f), A(-0.3f, 0.50f, 0.30f, 0.7f), 0.46f, 0.14f);
                        break;
                    case 1:
                        // The backhand: from over the other shoulder out to the weapon's side.
                        wound = G(-0.55f, 0.02f, A(-1.9f, -0.2f, -1.0f, 0.5f, -3.6f, -1.2f), A(-0.7f, 0.40f, 0.30f, 0.65f), 0.30f, -0.03f);
                        hit = G(0.50f, 0.16f, A(-1.5f, 0.2f, 0.75f, 0.97f, -1.5f, 1.0f), A(-0.85f, 0.20f, -0.45f, 0.6f), 0.42f, 0.11f);
                        break;
                    default:
                        // Overhead, down through the middle.
                        wound = G(0.50f, -0.14f, A(-2.9f, 0.2f, 0.1f, 0.7f, -4.3f), A(-1.0f, 0.20f, -0.20f, 0.7f), 0.32f, -0.05f, 0.02f, -0.1f);
                        hit = G(-0.40f, 0.32f, A(-1.15f, 0.05f, -0.2f, 0.97f, -1.2f, -0.1f), A(-0.45f, 0.40f, 0.25f, 0.7f), 0.48f, 0.15f, 0f, 0.1f);
                        break;
                }
                return;
            case Strike.Thrust:
                // The point levelled from the hip: drawn back by the ribs, then the whole body driven forward behind it.
                ready = G(0.35f, 0.10f, A(-0.5f, 0.15f, 0f, 0.6f, -1.9f, -0.1f), A(-1.0f, 0.10f, -0.40f, 0.6f), 0.32f);
                wound = G(0.70f, -0.04f, A(0.35f, 0.25f, 0f, 0.55f, -1.6f, 0f, 0.3f), A(-1.2f, 0.15f, -0.35f, 0.75f), 0.30f, finisher ? -0.12f : -0.06f);
                hit = finisher
                    ? G(-0.50f, 0.40f, A(-1.2f, 0.0f, -0.15f, 1f, -1.3f), A(-0.4f, 0.45f, 0.30f, 0.7f), 0.62f, 0.24f)
                    : G(-0.50f, 0.28f, A(-1.45f, 0.0f, -0.15f, 1f, -1.57f), A(-0.4f, 0.45f, 0.30f, 0.7f), 0.52f, 0.16f);
                return;
            case Strike.Lance:
                LanceStrokes(stroke, finisher, out ready, out wound, out hit);
                return;
            case Strike.Throw:
                ready = G(0.20f, 0.05f, A(-0.9f, 0.30f, 0.20f, 0.6f, -2.6f), A(-0.70f, 0.20f, -0.20f, 0.6f), 0.26f);
                wound = G(0.85f, -0.22f, A(-3.4f, 0.35f, 0.30f, 0.7f, -4.4f), A(-1.4f, 0.15f, -0.45f, 0.9f), 0.30f, -0.07f, 0.02f, -0.15f);
                hit = G(-0.70f, 0.34f, A(-1.3f, 0.05f, -0.40f, 1f, -1.2f), A(-0.20f, 0.50f, 0.40f, 0.7f), 0.50f, 0.13f, 0f, 0.1f);
                return;
            case Strike.Cast:
                // The staff held upright.
                ready = G(0.05f, 0.02f, A(-0.9f, 0.30f, 0.15f, 0.55f, -3.05f), A(-0.9f, 0.30f, 0.15f, 0.55f), 0.14f);
                if (stroke == ConjureHurl)
                {
                    // Throwing a spell at its mark: the staff swung back over the shoulder, the body turned away and
                    // the free hand out before it to aim; then the whole body thrown round into it, the staff's head
                    // driven out at the mark and the free hand flung back.
                    wound = G(0.55f, -0.16f, A(-2.7f, 0.40f, 0.35f, 0.8f, -3.8f), A(-1.35f, -0.20f, -0.30f, 0.9f), 0.18f, -0.06f, 0.03f, -0.22f);
                    hit = G(-0.45f, 0.26f, A(-1.5f, 0.05f, -0.15f, 1.0f, -1.55f), A(-0.55f, 0.65f, 0.35f, 0.75f), 0.34f, 0.08f, -0.03f, 0.28f);
                }
                else if (stroke % 2 == 0)
                {
                    // Both arms flung up and wide, then thrust out together.
                    wound = G(0.0f, -0.20f, A(-2.6f, 0.55f, 0.20f, 0.9f, -3.4f), A(-2.6f, 0.55f, 0.20f, 0.9f), 0.12f, -0.04f, 0.045f, -0.3f);
                    hit = G(0.0f, 0.22f, A(-1.5f, 0.05f, -0.25f, 1f, -2.2f), A(-1.5f, 0.05f, -0.25f, 1f), 0.40f, 0.10f, 0f, 0.12f);
                }
                else
                {
                    // The staff swept up over the shoulder and brought down, the other hand flung out behind.
                    wound = G(0.60f, -0.16f, A(-2.9f, 0.30f, 0.30f, 0.75f, -4.0f), A(-1.1f, 0.40f, -0.30f, 0.7f), 0.16f, -0.04f, 0.03f, -0.2f);
                    hit = G(-0.45f, 0.26f, A(-1.3f, 0.08f, -0.40f, 1f, -1.75f), A(-0.2f, 0.75f, 0.50f, 0.8f), 0.42f, 0.11f, 0f, 0.1f);
                }
                return;
            case Strike.Tend:
                // At rest: the staff upright at its side, the other hand low.
                ready = G(0.04f, 0.02f, A(-0.85f, 0.30f, 0.15f, 0.55f, -3.05f), A(-0.5f, 0.22f, 0.0f, 0.55f), 0.12f);
                if (stroke % 2 == 0)
                {
                    // The staff lifted high, its head to the sky, the other hand to the heart; then lowered towards the one
                    // it heals as the open hand is held out to them.
                    wound = G(0.16f, -0.12f, A(-2.35f, 0.38f, 0.15f, 0.85f, -3.2f), A(-1.15f, 0.02f, -0.55f, 0.42f, float.NaN, 0f, 0.4f), 0.12f, -0.02f, 0.03f, -0.22f);
                    hit = G(-0.22f, 0.14f, A(-1.25f, 0.42f, 0.25f, 0.8f, -2.75f), A(-1.3f, 0.06f, -0.2f, 0.97f), 0.24f, 0.05f, 0f, 0.1f);
                }
                else
                {
                    // Both hands to the staff and up, then it is set down before it and bowed over.
                    wound = G(0.0f, -0.14f, A(-2.5f, 0.2f, 0.0f, 0.75f, -3.14f), A(-2.35f, 0.08f, -0.4f, 0.7f), 0.12f, -0.02f, 0.035f, -0.25f);
                    hit = G(0.0f, 0.2f, A(-1.2f, 0.12f, -0.12f, 0.8f, -2.95f), A(-1.1f, 0.05f, -0.42f, 0.72f), 0.2f, 0.04f, -0.01f, 0.22f);
                }
                return;
            case Strike.Conjure:
                // At rest: the staff upright at its side, as a caster stands.
                ready = G(0.05f, 0.02f, A(-0.9f, 0.30f, 0.15f, 0.55f, -3.05f), A(-0.9f, 0.30f, 0.15f, 0.55f), 0.14f);
                if (stroke == ConjureHurl)
                {
                    // Throwing a spell at its mark: the staff swung back over the shoulder, the body turned away and
                    // the free hand out before it to aim; then the whole body thrown round into it, the staff's head
                    // driven out at the mark and the free hand flung back.
                    wound = G(0.55f, -0.16f, A(-2.7f, 0.40f, 0.35f, 0.8f, -3.8f), A(-1.35f, -0.20f, -0.30f, 0.9f), 0.18f, -0.06f, 0.03f, -0.22f);
                    hit = G(-0.45f, 0.26f, A(-1.5f, 0.05f, -0.15f, 1.0f, -1.55f), A(-0.55f, 0.65f, 0.35f, 0.75f), 0.34f, 0.08f, -0.03f, 0.28f);
                }
                else if (stroke % 2 == 0)
                {
                    // Raising the ground: bowed over the staff driven down before it, both hands low on it; then the
                    // whole body hauling upwards, the staff's head to the sky and the open hand lifting beside it.
                    wound = G(0.0f, 0.36f, A(-0.8f, 0.10f, -0.20f, 0.85f, -2.85f), A(-0.75f, 0.10f, -0.45f, 0.8f), 0.40f, 0.06f, -0.09f, 0.32f);
                    hit = G(0.0f, -0.24f, A(-2.75f, 0.22f, 0.05f, 0.95f, -3.3f), A(-2.5f, 0.50f, 0.20f, 0.92f), 0.30f, -0.05f, 0.05f, -0.36f);
                }
                else
                {
                    // Opening the ground: the staff's head slammed down before it; then both arms thrown wide and low,
                    // tearing it apart, knees bent and feet wide.
                    wound = G(0.0f, 0.44f, A(-1.0f, 0.05f, -0.20f, 0.97f, -1.9f), A(-0.9f, 0.05f, -0.45f, 0.9f), 0.44f, 0.12f, -0.10f, 0.36f);
                    hit = G(0.0f, 0.12f, A(-1.2f, 1.05f, 0.55f, 0.97f, -2.5f, 0.6f), A(-1.2f, 1.05f, 0.55f, 0.97f), 0.52f, 0.02f, -0.07f, -0.12f);
                }
                return;
            case Strike.Hammer:
                // Bent over the work, the other hand steadying it.
                ready = G(0.15f, 0.30f, A(-1.1f, 0.20f, 0.05f, 0.6f, -2.6f), A(-0.9f, 0.20f, -0.35f, 0.65f), 0.36f, 0f, 0f, 0.25f);
                wound = G(0.35f, 0.22f, A(-2.0f, 0.22f, 0.10f, 0.55f, -3.7f), A(-0.9f, 0.20f, -0.35f, 0.65f), 0.36f, 0f, 0f, 0.15f);
                hit = G(-0.05f, 0.38f, A(-1.0f, 0.10f, -0.10f, 0.85f, -1.35f), A(-0.9f, 0.20f, -0.35f, 0.65f), 0.38f, 0.02f, 0f, 0.3f);
                return;
            case Strike.Chop:
                // Side on, the tool in both hands swung from over the shoulder down across the body.
                ready = G(0.40f, 0.12f, A(-1.1f, 0.20f, 0.15f, 0.65f, -2.4f), A(-1.05f, 0.10f, -0.55f, 0.7f), 0.34f);
                wound = G(0.90f, -0.12f, A(-2.6f, 0.35f, 0.5f, 0.7f, -4.2f, 0.4f), A(-2.3f, 0.10f, -0.75f, 0.75f), 0.34f, -0.04f, 0.02f, -0.1f);
                hit = G(-0.55f, 0.34f, A(-0.95f, 0.10f, -0.45f, 0.95f, -1.1f, -0.5f), A(-0.9f, 0.10f, -0.35f, 0.8f), 0.46f, 0.06f, 0f, 0.2f);
                return;
            case Strike.Hoe:
                ready = G(0.10f, 0.32f, A(-0.9f, 0.10f, 0f, 0.65f, -1.9f), A(-0.8f, 0.10f, -0.30f, 0.7f), 0.34f, 0f, 0f, 0.2f);
                wound = G(0.20f, 0.18f, A(-2.2f, 0.12f, 0.05f, 0.7f, -3.5f), A(-1.95f, 0.10f, -0.35f, 0.7f), 0.32f, -0.03f, 0.01f, 0.05f);
                hit = G(-0.10f, 0.52f, A(-0.6f, 0.08f, -0.05f, 0.9f, -0.7f), A(-0.6f, 0.10f, -0.25f, 0.8f), 0.44f, 0.05f, 0f, 0.3f);
                return;
            default:
                // Nothing to strike with: it rears back and butts.
                ready = G(0f, 0.02f, A(-0.6f, 0.2f, 0f, 0.6f), A(-0.6f, 0.2f, 0f, 0.6f), 0.16f);
                wound = G(0f, finisher ? -0.26f : -0.16f, A(-0.3f, 0.3f, 0.2f, 0.6f), A(-0.3f, 0.3f, 0.2f, 0.6f), 0.16f, -0.12f, 0.04f, -0.35f);
                hit = G(0f, finisher ? 0.30f : 0.20f, A(-1.2f, 0.2f, -0.2f, 0.9f), A(-1.2f, 0.2f, -0.2f, 0.9f), 0.36f, 0.2f, 0f, 0.55f);
                return;
        }
    }

    /// <summary>
    /// A healer tending (<see cref="Strike.Tend"/>): seconds before a heal that it starts to lift its staff, and to give
    /// it; seconds after it that its hand stays held out, and that it then takes to come back to rest.
    /// </summary>
    public const float TendWind = 0.7f, TendLead = 0.1f, TendHold = 0.45f, TendBack = 0.55f;

    /// <summary>
    /// A caster moving the ground (<see cref="Strike.Conjure"/>): seconds from the cast that its staff is driven down,
    /// that it then takes to haul the ground up (or tear it apart), that it holds it there, and that it takes to let go.
    /// </summary>
    public const float ConjurePlant = 0.14f, ConjureHeave = 0.5f, ConjureHold = 0.55f, ConjureBack = 0.6f;

    /// <summary>Seconds a terrain spell's caster is taken up with it, from the cast.</summary>
    public const float ConjureTime = ConjurePlant + ConjureHeave + ConjureHold + ConjureBack;

    /// <summary>The <see cref="Strike.Conjure"/> stroke of a spell thrown at its mark (a mana spell; see <c>CastWatch</c>).</summary>
    public const int ConjureHurl = 2;

    /// <summary>A thrown spell: seconds from the cast that the staff is drawn back (the throw's light gathering), that the throw takes, and that the caster holds it after.</summary>
    public const float HurlDraw = 0.14f, HurlThrow = 0.08f, HurlHold = 0.45f;

    /// <summary>
    /// A bowman's shot of <paramref name="period"/> seconds: the seconds before the shot that it draws the string
    /// (<paramref name="pull"/>), the seconds after the last one that its hand takes to get to the quiver
    /// (<paramref name="take"/>, from a tenth of a second after it), and that it then takes to bring the arrow over
    /// its shoulder and lay it on the bow (<paramref name="bring"/>: as long as it has before the draw, within reason).
    /// </summary>
    private static void BowTimes(float period, out float pull, out float take, out float bring)
    {
        pull = Math.Min(0.55f, 0.45f * period);
        take = Math.Min(0.3f, 0.25f * period);
        bring = Math.Clamp(period - pull - 0.1f - take, 0.8f * take, 0.5f);
    }

    /// <summary>How far through bringing an arrow from the quiver to the bow the hand is by its ear, over its shoulder.</summary>
    private const float BowOver = 0.45f;

    /// <summary>The same for a crossbowman's hand bringing a bolt from the quiver on its back down onto the stock.</summary>
    private const float BoltOver = 0.4f;

    /// <summary>
    /// How long a shooter that loads as a crossbow is loaded has, of a shot every <paramref name="period"/> seconds, to
    /// fetch what it shoots and put it in place: longer for a bolt from the quiver on its back than for a dart from
    /// the belt (<paramref name="pipe"/>).
    /// </summary>
    private static float BoltPlace(float period, bool pipe) => pipe ? Math.Min(0.45f, 0.3f * period) : Math.Min(0.62f, 0.34f * period);

    /// <summary>
    /// The upper body of a rigged unit fighting or working as <paramref name="m"/> says, now; <paramref name="pipe"/>:
    /// what it loads as a crossbow is loaded is a blowpipe, its darts at its belt and not in a quiver on its back.
    /// </summary>
    private static Guard2 Striking(in Motion m, bool shield, bool pipe, float time, int id, ref Feel feel)
    {
        float period = Math.Max(0.3f, m.Period);
        float beat = Mathf.Sin(time * 5.2f + id * 1.7f);
        switch (m.Style)
        {
            case Strike.Bow:
            {
                // Side on, the bow held out upright towards the mark: an arrow taken from over the shoulder and nocked, the
                // string drawn back to the cheek and held, and let go on the shot, the hand flying back off it.
                var aim = G(-0.50f, 0.0f, A(-1.5f, 0.10f, 0.45f, 0.97f, -3.14f), A(-1.45f, 0.0f, -0.55f, 0.85f), 0.24f);
                var drawn = G(-0.62f, -0.07f, A(-1.5f, 0.10f, 0.55f, 1f, -3.14f), A(-1.55f, 0.25f, 0.15f, 0.42f, float.NaN, 0f, 1f), 0.26f, -0.02f);
                var loosed = G(-0.66f, -0.04f, A(-1.45f, 0.10f, 0.6f, 1f, -2.9f), A(-1.5f, 0.5f, 0.8f, 0.6f, float.NaN, 0f, 0.8f), 0.26f, -0.02f);
                // The quiver is on its back: the hand goes up and back over its own shoulder to the arrows' tails (a
                // pitch past straight up), and comes back the way it went, by the ear, the arrow trailing behind it.
                var quiver = G(-0.35f, 0.02f, A(-1.3f, 0.15f, 0.3f, 0.9f, -3.0f), A(-3.75f, 0.2f, 0.05f, 0.5f, float.NaN, 0f, 0.4f), 0.24f, 0f, 0f, 0.08f);
                var over = G(-0.45f, 0.0f, A(-1.45f, 0.12f, 0.4f, 0.95f, -3.1f), A(-2.55f, 0.3f, 0.1f, 0.42f, float.NaN, 0f, 0.5f), 0.24f);
                BowTimes(period, out float pull, out float take, out float bring);
                if (m.Since < 0.1f) { feel.Arms = 34f; return loosed; }
                if (m.Until > pull)
                {
                    if (m.Since < 0.1f + take) return Guard2.Between(loosed, quiver, Ease(Seg(m.Since, 0.1f, 0.1f + take * 0.7f)));
                    // One movement through the pose by the ear, not two with a stop between them.
                    float back = Ease(Seg(m.Since, 0.1f + take, 0.1f + take + bring));
                    return back < BowOver
                        ? Guard2.Between(quiver, over, back / BowOver)
                        : Guard2.Between(over, aim, (back - BowOver) / (1f - BowOver));
                }
                return Guard2.Between(aim, drawn, Ease(Seg(pull - m.Until, 0f, pull * 0.8f)));
            }
            case Strike.Crossbow:
            {
                // Held level to aim, the other hand under the stock; the shot kicks it up, then it is lowered and cranked.
                var aim = G(0.30f, 0.04f, A(-1.35f, 0.0f, -0.35f, 0.6f, -1.57f), A(-1.3f, 0.0f, -0.6f, 0.75f), 0.26f);
                var kick = G(0.36f, -0.10f, A(-1.5f, 0.0f, -0.35f, 0.55f, -1.95f), A(-1.45f, 0.0f, -0.6f, 0.7f), 0.26f, -0.05f);
                var load = G(0.10f, 0.30f, A(-0.7f, 0.10f, -0.15f, 0.5f, -0.9f), A(-0.6f, 0.10f, -0.50f, 0.5f), 0.30f, 0f, 0f, 0.3f);
                if (m.Since < 0.09f) { feel.Arms = 36f; return kick; }
                float raise = Math.Min(0.35f, 0.3f * period);
                if (m.Until <= raise) return Guard2.Between(load, aim, Ease(Seg(raise - m.Until, 0f, raise * 0.8f)));
                float lower = Seg(m.Since, 0.12f, 0.12f + 0.2f * period);
                var s = Guard2.Between(aim, load, Ease(lower));
                // Cranked, the free hand goes for a bolt and lays it on the stock (see Nock).
                float place = BoltPlace(period, pipe);
                float fetch = 1f - (m.Until - raise) / place;
                // Cranking: the free hand pumps.
                float crank = lower * (1f - Seg(fetch, -0.15f, 0.1f));
                s.F = s.F with { Pitch = s.F.Pitch + 0.3f * crank * Mathf.Sin(time * 11f + id), Reach = s.F.Reach + 0.12f * crank * Mathf.Cos(time * 11f + id) };
                if (fetch > 0f)
                {
                    var stock = A(-0.8f, 0.08f, -0.5f, 0.6f);
                    if (pipe)
                    {
                        // A blowpiper's darts are in a pouch at its belt.
                        var belt = A(-0.2f, 0.28f, 0.1f, 0.6f);
                        s.F = fetch < BoltTaken
                            ? ArmAt.Between(s.F, belt, Ease(Seg(fetch, 0f, BoltTaken - 0.06f)))
                            : ArmAt.Between(belt, stock, Ease(Seg(fetch, BoltTaken + 0.04f, 0.95f)));
                    }
                    else
                    {
                        // A crossbowman's bolts are in the quiver on its back: the hand goes up and back over its own
                        // shoulder for one, as a bowman's does, and brings it down by the ear onto the stock. It
                        // straightens a little to reach, and bends to the bow again.
                        var quiver = A(-3.75f, 0.2f, 0.05f, 0.5f, float.NaN, 0f, 0.4f);
                        var over = A(-2.5f, 0.32f, 0.1f, 0.42f, float.NaN, 0f, 0.5f);
                        float back = Ease(Seg(fetch, QuiverTaken + 0.03f, 0.97f));
                        s.F = fetch < QuiverTaken ? ArmAt.Between(s.F, quiver, Ease(Seg(fetch, 0f, QuiverTaken - 0.1f)))
                            : back < BoltOver ? ArmAt.Between(quiver, over, back / BoltOver)
                            : ArmAt.Between(over, stock, (back - BoltOver) / (1f - BoltOver));
                        float up = Ease(Seg(fetch, 0f, QuiverTaken - 0.1f)) * (1f - back);
                        s.Lean -= 0.14f * up;
                        s.Nod -= 0.2f * up;
                    }
                }
                return s;
            }
            case Strike.Fish:
            {
                // The rod held out over the water in both hands, jigged up now and then.
                var hold = G(0.10f, -0.03f, A(-1.2f, 0.10f, -0.10f, 0.75f, -2.2f), A(-1.0f, 0.10f, -0.50f, 0.65f), 0.18f);
                var jig = G(0.14f, -0.10f, A(-1.6f, 0.10f, -0.10f, 0.7f, -2.9f), A(-1.3f, 0.10f, -0.50f, 0.65f), 0.18f);
                float up = m.Since < 0.25f ? Ease(Seg(m.Since, 0f, 0.1f)) * (1f - Ease(Seg(m.Since, 0.12f, 0.25f))) : 0f;
                var s = Guard2.Between(hold, jig, up);
                s.W = s.W with { Blade = s.W.Blade + 0.04f * beat };
                return s;
            }
            case Strike.Conjure:
            {
                // The spell is cast at a stroke, so there is no winding up to it: the staff goes down with the cast, and
                // the caster then works the ground with its whole body for as long as the ground takes to move.
                Strokes(Strike.Conjure, m.Blow, false, out var rest, out var plant, out var heave);
                rest.Y += 0.006f * beat;
                rest.W = rest.W with { Blade = rest.W.Blade + 0.03f * beat };
                if (m.Blow == ConjureHurl)
                {
                    // Drawn back, thrown hard, held out after it, and back to rest.
                    if (m.Since < HurlDraw)
                    {
                        (feel.Arms, feel.ArmsDamp, feel.Body, feel.BodyDamp) = (26f, 0.75f, 18f, 0.8f);
                        return Guard2.Between(rest, plant, Ease(Seg(m.Since, 0f, HurlDraw * 0.8f)));
                    }
                    if (m.Since < HurlDraw + HurlThrow + HurlHold)
                    {
                        (feel.Arms, feel.ArmsDamp, feel.Body, feel.BodyDamp, feel.Root) = (40f, 0.6f, 28f, 0.65f, 30f);
                        return Guard2.Between(plant, heave, Ease(Seg(m.Since, HurlDraw, HurlDraw + HurlThrow)));
                    }
                    (feel.Arms, feel.ArmsDamp, feel.Body, feel.BodyDamp, feel.Head, feel.HeadDamp) = (10f, 0.85f, 9f, 0.9f, 9f, 0.8f);
                    return Guard2.Between(heave, rest, Ease(Seg(m.Since, HurlDraw + HurlThrow + HurlHold, ConjureTime)));
                }
                if (m.Since < ConjurePlant)
                {
                    (feel.Arms, feel.ArmsDamp, feel.Body, feel.BodyDamp, feel.Root) = (34f, 0.7f, 24f, 0.7f, 26f);
                    return plant;
                }
                float since = m.Since - ConjurePlant;
                if (since < ConjureHeave + ConjureHold)
                {
                    // Hauled up against the weight of it, and held there shaking with the strain.
                    (feel.Arms, feel.ArmsDamp, feel.Body, feel.BodyDamp, feel.Head, feel.HeadDamp) = (13f, 0.7f, 10f, 0.8f, 10f, 0.8f);
                    float up = Seg(since, 0f, ConjureHeave);
                    var now = Guard2.Between(plant, heave, up * up * (3f - 2f * up));
                    float strain = up * (1f - Seg(since, ConjureHeave + ConjureHold * 0.6f, ConjureHeave + ConjureHold));
                    float shake = Mathf.Sin(time * 41f + id) * 0.02f * strain;
                    now.W = now.W with { Pitch = now.W.Pitch + shake, Blade = now.W.Blade + shake * 1.5f };
                    now.F = now.F with { Pitch = now.F.Pitch - shake };
                    now.Lean += shake * 0.4f;
                    return now;
                }
                (feel.Arms, feel.ArmsDamp, feel.Body, feel.BodyDamp, feel.Head, feel.HeadDamp) = (10f, 0.85f, 9f, 0.9f, 9f, 0.8f);
                return Guard2.Between(heave, rest, Ease(Seg(since, ConjureHeave + ConjureHold, ConjureHeave + ConjureHold + ConjureBack)));
            }
            case Strike.Tend:
            {
                // Unhurried, nothing like a blow: the staff lifted while the light gathers, the heal given and the hand
                // held out a while after it, then back to rest. The next is lifted from wherever the arms have got to.
                bool given = m.Since < TendHold + TendBack;
                Strokes(Strike.Tend, (given ? m.Blow : m.Blow + 1) + id, false, out var rest, out var lift, out var give);
                (feel.Arms, feel.ArmsDamp, feel.Body, feel.BodyDamp, feel.Head, feel.HeadDamp) = (11f, 0.85f, 9f, 0.9f, 9f, 0.8f);
                rest.Y += 0.006f * beat;
                rest.W = rest.W with { Blade = rest.W.Blade + 0.03f * beat };
                var now = m.Since < TendHold ? give : given ? Guard2.Between(give, rest, Ease(Seg(m.Since, TendHold, TendHold + TendBack))) : rest;
                if (m.Until <= 0f || m.Until > TendWind) return now;
                if (m.Until <= TendLead)
                {
                    feel.Arms = 16f;
                    return give;
                }
                if (given) Strokes(Strike.Tend, m.Blow + 1 + id, false, out _, out lift, out _);
                return Guard2.Between(now, lift, Ease(Seg(TendWind - m.Until, 0f, (TendWind - TendLead) * 0.8f)));
            }
        }
        float wind = Math.Min(0.44f, 0.42f * period), follow = Math.Min(0.42f, 0.42f * period);
        const float Lead = 0.06f, Hold = 0.10f;
        int next = m.Blow + 1;
        Guard2 ready, wound, hit;
        if (m.Since < follow && (m.Since < Hold || m.Until > wind))
        {
            // The blow has landed: held a moment in it, then back to the ready.
            Strokes(m.Style, m.Blow + id, m.Blow == m.Finisher, shield, out ready, out wound, out hit);
            // Stopped on a weapon or a shield: it bounces back off that.
            if (m.Stopped == m.Blow + 1) return Bounced(in m, in ready, in wound, in hit, follow, ref feel);
            if (m.Since < Hold)
            {
                (feel.Arms, feel.ArmsDamp, feel.Body, feel.BodyDamp, feel.Root) = (40f, 0.6f, 26f, 0.65f, 30f);
                return hit;
            }
            return Guard2.Between(hit, ready, Ease(Seg(m.Since, Hold, follow)));
        }
        Strokes(m.Style, next + id, next == m.Finisher, shield, out ready, out wound, out hit);
        // Ready: alive on its feet, the weapon moving a little.
        ready.Y += 0.008f * beat;
        ready.W = ready.W with { Pitch = ready.W.Pitch + 0.04f * beat, Blade = ready.W.Blade + 0.05f * beat };
        ready.Lean += 0.012f * beat;
        if (m.Until <= 0f) return Guard2.Between(ready, wound, 0.55f); // waiting with the blow half wound up
        if (m.Until <= Lead)
        {
            // About to land: the blow comes down as it does, as far as what it meets lets it.
            (feel.Arms, feel.ArmsDamp, feel.Body, feel.BodyDamp, feel.Root) = (40f, 0.6f, 26f, 0.65f, 30f);
            return m.Stopped == next + 1 ? StoppedAt(in wound, in hit, m.Style) : hit;
        }
        if (m.Until <= wind) return Guard2.Between(ready, wound, Ease(Seg(wind - m.Until, 0f, (wind - Lead) * 0.85f)));
        return ready;
    }

    private static void SetArm(ref float pitch, ref float spread, ref float sweep, ref float reach, ref float elbow, ref float aim, ref float blade,
        ref float yaw, in ArmAt to, float f)
    {
        pitch = Mix(pitch, to.Pitch, f);
        spread = Mix(spread, to.Spread, f);
        sweep = Mix(sweep, to.Sweep, f);
        reach = Mix(reach, to.Reach, f);
        elbow = Mix(elbow, to.Elbow, f);
        if (float.IsNaN(to.Blade)) aim = Mix(aim, 0f, f);
        else
        {
            // Not aimed until now: it takes the new line straight away, and is turned to it as the aim comes on.
            if (aim < 0.01f) (blade, yaw) = (to.Blade, to.Yaw);
            else (blade, yaw) = (Mix(blade, to.Blade, f), Mix(yaw, to.Yaw, f));
            aim = Mix(aim, 1f, f);
        }
    }

    /// <summary>
    /// The pose a rigged unit aims for doing <paramref name="m"/> (<paramref name="j"/>), how tightly it is held, and
    /// its stride <paramref name="phase"/> (radians) through its walk (<paramref name="g"/>): what the walk adds to
    /// the pose it has come to. The stride is not followed on springs as the rest is: it is smooth as it is, and a
    /// foot on the ground has to be exactly where the ground is.
    /// </summary>
    private static void AimSkel(Rig rig, Skel sk, in Motion m, float time, int id, float phase, in (float Stride, float Contact, float Run) gait,
        ref Pose j, ref Pose g, ref Feel feel)
    {
        float s = Math.Clamp(m.Stride, 0f, 1f), still = 1f - s;
        float leg = sk.LegLength, size = rig.Size;
        float cw = Mathf.Cos(phase);
        int free = 1 - sk.Weapon;
        // The side (-1 or 1 along x) of the weapon arm, and of the leading leg.
        float wside = SideOf(sk.Weapon), lside = SideOf(sk.Lead);
        // As it stands: the arms where the model has them.
        ref var restA = ref sk.Arm[free];
        ref var restB = ref sk.Arm[sk.Weapon];
        (j.ArmA, j.SpreadA, j.ReachA) = sk.HasArm[free] ? (restA.Pitch, restA.Spread, restA.Reach) : (0f, 0.1f, 0.9f);
        (j.ArmB, j.SpreadB, j.ReachB) = sk.HasArm[sk.Weapon] ? (restB.Pitch, restB.Spread, restB.Reach) : (0f, 0.1f, 0.9f);
        float guard = Math.Max(m.Guard, m.Jolt);
        // Walking: each foot carried back along the ground and swung forward again, the hips riding over them and turning
        // with the stride, the chest and arms turning against the hips, leaning into a run.
        bool shambles = rig.Shambles && sk.HasLegs, adrift = m.Drift > 0f && sk.HasLegs;
        if (s > 0f && adrift) { }
        else if (s > 0f && shambles) Shamble(sk, rig, in m, id, phase, in gait, ref g);
        else if (s > 0f && sk.HasLegs)
        {
            float run = gait.Run;
            float u = phase / MathF.Tau;
            u -= MathF.Floor(u);
            float lift = leg * Mix(0.13f, 0.30f, run);
            // One hurt in a leg gets off it as fast as it can: that foot's step goes by quicker than the other's, and barely
            // leaves the ground. Its body lurches on over it by as much, so the foot stays where it is on the ground.
            float liftA = lift, liftB = lift, lurch = 0f;
            if (m.Lame > 0f)
            {
                bool lame = HurtSide(id, BodyPart.Legs) == sk.Lead;
                float on = u - (lame ? 0f : 0.5f) - gait.Contact * 0.5f, hurry = 0.42f * m.Lame / MathF.Tau * MathF.Sin(MathF.Tau * on);
                lurch = hurry * gait.Stride;
                u += hurry;
                u -= MathF.Floor(u);
                if (lame) liftA *= 1f - 0.7f * m.Lame; else liftB *= 1f - 0.7f * m.Lame;
                Limping(m.Lame * s, SideOf(HurtSide(id, BodyPart.Legs)), leg, 0.5f + 0.5f * MathF.Cos(MathF.Tau * on), ref g);
            }
            var a = Step(u, gait.Stride, gait.Contact, liftA);
            float ub = u + 0.5f;
            if (ub >= 1f) ub -= 1f;
            var b = Step(ub, gait.Stride, gait.Contact, liftB);
            // The way it goes, which is not always the way it faces (Motion.Way): one that keeps its face to a foe steps
            // aside or back from it.
            float ahead = MathF.Cos(m.Way), aside = MathF.Sin(m.Way);
            (g.FootAY, g.FootAZ) = (a.Up * s, (a.Forward + lurch) * ahead * s);
            (g.FootBY, g.FootBZ) = (b.Up * s, (b.Forward + lurch) * ahead * s);
            g.Z += lurch * ahead * s;
            g.X = lurch * aside * s;
            // The feet a little under the body, not out at the hips' width; stepping aside, as wide as it stands.
            g.FootAX = g.FootBX = sk.Stance * (Mix(-0.15f, -0.4f, run) * Math.Abs(ahead) + 0.25f * Math.Abs(aside)) * s;
            g.FootAX += lside * (a.Forward + lurch) * aside * s;
            g.FootBX -= lside * (b.Forward + lurch) * aside * s;
            // Down as each foot takes the weight, up between them: a walk is lowest as the feet change over, a run in
            // the middle of each footfall, and bounces more.
            float low = Mix(0.04f, gait.Contact * 0.5f, run);
            float mid = MathF.Cos(MathF.Tau * (u - gait.Contact * 0.5f));
            g.Y += -leg * s * (Mix(0.03f, 0.09f, run) + Mix(0.018f, 0.05f, run) * MathF.Cos(2f * MathF.Tau * (u - low)));
            // Over the foot that bears it.
            g.X += lside * leg * Mix(0.05f, 0.02f, run) * s * mid;
            // (Its hips come round part of the way to where it is going.)
            g.HipTwist = (-lside * Mix(0.13f, 0.22f, run) * cw * ahead + 0.4f * MathF.Sin(2f * m.Way)) * s;
            float rolled = g.Roll, stooped = g.Lean, bowed = g.Nod;
            g.HipRoll = lside * Mix(0.05f, 0.03f, run) * s * mid;
            g.HipLean = Mix(0.02f, 0.07f, run) * ahead * s * rig.Lean;
            g.Lean = stooped + Mix(0.04f, 0.15f, run) * ahead * s * rig.Lean;
            // The upper body as free to go with the stride as what else it is doing leaves it.
            float carry = (1f - m.Fight) * (1f - m.Flourish) * (1f - guard);
            g.Twist = -g.HipTwist * (1f + 0.8f * carry);
            g.Roll = rolled - g.HipRoll * 0.9f;
            g.Turn = -(g.Twist + g.HipTwist) * 0.8f;
            g.Nod = bowed - (g.Lean + g.HipLean) * 0.7f;
            // The arms against the legs, their elbows bent the more it runs; the weapon carried rather than pumped.
            float swing = Mix(0.36f, 0.8f, run) * s * cw * carry;
            // A shield is carried, not swung.
            float freely = sk.Shield == free ? 0.3f : 1f;
            g.ArmA = (swing - 0.25f * run * s * carry) * freely;
            g.ArmB = -swing * 0.5f - 0.15f * run * s * carry;
            g.ReachA = (0.72f - j.ReachA) * 0.8f * run * s * carry * freely;
            g.ReachB = (0.76f - j.ReachB) * 0.5f * run * s * carry;
        }
        else if (s > 0f) g.Y = cw * cw * s * 1.2f * rig.Bob;
        // Standing: breathing, shifting its weight from foot to foot, looking about now and then, each in its own time.
        if (still > 0f)
        {
            float breath = Mathf.Sin(time * 2.1f + id * 1.3f);
            float shift = Mathf.Sin(time * 0.53f + id * 2.1f);
            j.Lean += 0.014f * breath * still;
            j.Y -= leg * (0.02f + 0.006f * breath) * still;
            j.X += leg * 0.045f * shift * still;
            j.HipRoll += 0.035f * shift * still;
            j.Roll -= 0.05f * shift * still;
            j.ArmA += 0.03f * breath * still;
            j.ArmB += 0.02f * breath * still;
            j.SpreadA += 0.015f * breath * still;
            j.SpreadB += 0.015f * breath * still;
            float look = Mathf.Sin(time * 0.37f + id * 0.9f) + 0.6f * Mathf.Sin(time * 0.83f + id * 1.9f);
            j.Turn += 0.22f * look * still * (1f - m.Fight);
            j.Tilt += 0.03f * shift * still;
        }
        // On a beast's shoulders (DetailedUnits.Centaurs.cs).
        if (m.Ride.On && m.Death == null) Riding(sk, in m, time, id, ref j, ref g);
        // The walking dead, and a shade adrift (DetailedUnits.Dead.cs).
        if (adrift) Drift(sk, in m, time, id, ref j);
        else if (shambles) Slouch(sk, in m, time, id, ref j);
        // The wounded (DetailedUnits.Gore.cs).
        else if (m.Lame + m.Gut + m.Maimed + m.Weak > 0f && m.Death == null) Hurting(sk, in m, time, id, still, ref j);
        // A wyvern on all fours fights as a beast (OnAllFours), not as a person with a weapon.
        bool fours = rig.Fours && sk.HasLegs;
        if (m.Fight > 0f && !fours && m.Trade == Tool.None)
        {
            var st = Striking(in m, sk.Shield == free, rig.Pipe, time, id, ref feel);
            float f = m.Fight;
            if (m.Style == Strike.Lance) AtFoe(ref st, 1f + 0.3f * still);
            j.Twist = Mix(j.Twist, wside * st.Twist, f);
            j.Lean = Mix(j.Lean, st.Lean * rig.Lean, f);
            j.Roll = Mix(j.Roll, wside * st.Roll, f);
            // Its eyes stay on the foe however far its shoulders turn.
            j.Turn = Mix(j.Turn, Math.Clamp(-wside * st.Twist * 1.05f, -1f, 1f), f);
            j.Nod = Mix(j.Nod, st.Nod - st.Lean * 0.4f, f);
            SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, st.W, f);
            SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, st.F, f);
            // Its feet apart, the one on the free hand's side forward (walking, the legs keep walking), and a little wider.
            float feet = st.Feet * leg * f * still, wide = 0.08f * leg * f * still;
            bool leadFree = sk.Lead == free;
            j.FootAZ += leadFree ? feet * 0.55f : -feet * 0.45f;
            j.FootBZ += leadFree ? -feet * 0.45f : feet * 0.55f;
            j.FootAX += wide;
            j.FootBX += wide;
            // The hips turned a little with the feet, the body over the front foot as it strikes.
            j.HipTwist = Mix(j.HipTwist, wside * st.Twist * 0.3f, f * still);
            j.Z += st.Z * size * f;
            j.Y += st.Y * size * f;
        }
        // A blow warded off with the weapon, and the weapon turned to where it meets the foe's.
        if (m.Death == null && !fours && sk.HasArm[sk.Weapon] && sk.Item[sk.Weapon] == Held.Rod)
        {
            if (m.Ward > 0f) Warding(sk, rig, in m, wside, ref j, ref feel);
            j.Parry = Math.Max(j.Parry, m.HandTo);
            j.Meet = m.Meet;
            // Its own blow stopped: hand and blade come onto the place as fast as the blow does.
            if (m.Stopped != 0 && m.HandTo > 0f) feel.Arms = Math.Max(feel.Arms, StopSnap);
        }
        // At work on a siege engine (DetailedUnits.Crew.cs): stooped to it, knees bent, one foot before the other.
        if (m.Hold0 > 0f || m.Hold1 > 0f || m.Stoop != 0f || m.Crouch != 0f)
        {
            float hold = Math.Max(m.Hold0, m.Hold1);
            j.Lean += m.Stoop * 0.7f;
            j.HipLean += m.Stoop * 0.3f;
            j.Nod -= m.Stoop * 0.55f;
            j.Turn *= 1f - hold;
            j.Y -= m.Crouch * 0.34f * leg;
            j.Z += m.Shift;
            j.FootAZ += (0.16f * hold + 0.12f * m.Crouch) * leg * still;
            j.FootBZ -= (0.20f * hold + 0.10f * m.Crouch) * leg * still;
            (j.ElbowA, j.ElbowB) = (j.ElbowA - 0.15f * hold, j.ElbowB - 0.15f * hold);
        }
        // The shield raised square in front against a blow, its shoulder turned to it; one it stops knocks it back towards
        // the body, and the body with it.
        if (guard > 0f)
        {
            bool shieldOnFree = sk.Shield < 0 || sk.Shield == free;
            // Its face turned to the front (for an arm with a shield on it, the aim is the way the shield faces).
            var up = new ArmAt(-1.2f + 0.3f * m.Jolt, -0.1f, -0.55f, 0.62f - 0.2f * m.Jolt, sk.Shield < 0 ? float.NaN : -MathF.PI / 2f);
            if (shieldOnFree) SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, up, guard);
            else SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, up, guard);
            j.Twist += wside * 0.22f * m.Guard;
            j.Lean += 0.05f * m.Guard - 0.17f * m.Jolt;
            j.Z -= 0.09f * size * m.Jolt;
            j.Y -= 0.03f * size * m.Guard;
            j.Nod += 0.12f * m.Jolt;
        }
        // A blow that gets through rocks it the way it is struck: the body thrown over, the arms flying out.
        if (m.Flinch > 0f)
        {
            float f = m.Flinch;
            j.Lean += 0.36f * f * m.FlinchZ;
            j.Roll -= 0.30f * f * m.FlinchX;
            j.Twist += 0.30f * f * m.FlinchX;
            j.HipLean += 0.10f * f * m.FlinchZ;
            j.X += 0.10f * size * f * m.FlinchX;
            j.Z += 0.10f * size * f * m.FlinchZ;
            j.SpreadA += 0.35f * f;
            j.SpreadB += 0.25f * f;
            j.ArmA -= 0.25f * f;
            j.Nod -= 0.2f * f * m.FlinchZ;
            (feel.Body, feel.Head, feel.HeadDamp) = (24f, 15f, 0.45f);
        }
        // Cutting down a foe: the weapon thrust up high over it, the chest out, the head thrown back.
        if (m.Flourish > 0f && !fours)
        {
            float f = m.Flourish;
            var high = new ArmAt(-2.9f + 0.06f * Mathf.Sin(time * 15f + id), 0.3f, 0.1f, 0.97f, -3.2f + 0.1f * Mathf.Sin(time * 15f + id), 0.1f);
            SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, high, f);
            SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA,
                new ArmAt(-0.5f, 0.65f, 0.2f, 0.85f), f);
            j.Lean = Mix(j.Lean, -0.16f, f);
            j.Twist = Mix(j.Twist, 0f, f);
            j.Nod = Mix(j.Nod, -0.3f, f);
            j.Y += 0.02f * size * f;
        }
        // At its ease: sat by a fire, talking, a cup in its hand (DetailedUnits.Leisure.cs).
        if (m.Leisure.Any && m.Death == null && !fours && sk.HasLegs) LeisureSkel(sk, rig, in m, time, id, ref j, ref feel);
        // Binding a wound, a torch in its hand, searching a ruin, down behind the battlements (DetailedUnits.Chores.cs).
        if (m.Chore.Any && m.Death == null && m.Down == null && !fours && sk.HasLegs) ChoreSkel(sk, rig, in m, time, id, ref j, ref feel);
        // Its nerve going, or gone (DetailedUnits.Panic.cs).
        if (m.Ail.Any && m.Death == null && m.Down == null && !fours && sk.Stands) AilSkel(rig, sk, in m, time, id, still, ref j, ref g, ref feel);
        if (m.Fright.Any && m.Death == null && !fours && sk.Stands) PanicSkel(rig, sk, in m, time, id, ref j, ref g, ref feel);
        // Stood its ground until it has taken root (DetailedUnits.Rooting.cs).
        if (m.Rooted > 0f && m.Death == null && !fours && sk.HasLegs) RootSkel(rig, sk, in m, time, id, still, ref j, ref feel);
        // Become something else (DetailedUnits.Arrivals.cs).
        if (m.Evolve > 0f && m.Death == null && !fours && sk.HasLegs) EvolveSkel(rig, sk, in m, time, id, ref j, ref feel);
        // Held by a web, by roots or by the sand under it (DetailedUnits.Snares.cs).
        if (m.Snare.Any && m.Death == null && !fours && sk.Stands) SnareSkel(rig, sk, in m, time, id, phase, ref j, ref g, ref feel);
        // On fire (DetailedUnits.Burns.cs).
        if (m.Burn.Any && m.Death is null or { Seconds: <= 0f } && !fours && sk.Stands) BurnSkel(rig, sk, in m, time, id, ref j, ref g, ref feel);
        // A boss's telegraphed move, over all of that.
        if (!fours) AimMove(sk, rig, in m, time, id, ref j, ref g, ref feel);
        if (fours) OnAllFours(sk, rig, in m, time, id, phase, in gait, ref j, ref g, ref feel);
        if (m.Fly > 0f) Flap(sk, rig, in m, time, id, ref j, ref feel);
        if (fours && Moving(in m, out var move, out float since, out _))
        {
            if (m.Fly > 0f) AloftMove(sk, in m, time, id, ref j, ref feel);
            Whirled(sk, move, since, 1f, ref g);
        }
        if ((m.Kneel > 0f || m.Bound > 0f) && !fours) CaptiveSkel(sk, rig, in m, time, id, ref j, ref feel);
        if ((m.Perch > 0f || m.Wake > 0f) && !fours) PerchSkel(sk, rig, in m, time, id, ref j, ref feel);
        // (One with a rider on its shoulders does not roll: it lurches out of the way, see AimRider.)
        if (m.Tumble > 0f && m.Death == null && !fours && sk.Rider < 0) DodgeSkel(sk, rig, in m, ref j, ref feel);
        if ((m.Wade > 0f || m.Swim > 0f) && m.Death == null && !fours && (sk.HasLegs || rig.Tail)) WaterSkel(rig, sk, in m, time, id, phase, ref j, ref g, ref feel);
        if (m.Climb.Grip > 0f || m.Climb.Air > 0f || m.Climb.Landed > 0f) ClimbSkel(sk, in m, ref j, ref g, ref feel);
        if (m.Climb.Duck > 0f && m.Death == null)
        {
            // Out under a lintel lower than it is: its back bent, its head down between its shoulders.
            j.Lean += 0.55f * m.Climb.Duck;
            j.HipLean += 0.12f * m.Climb.Duck;
            j.Nod += 0.15f * m.Climb.Duck;
            j.Y -= 0.12f * sk.LegLength * m.Climb.Duck;
        }
        if (m.Unearth > 0f && m.Death == null && !fours && sk.HasLegs) UnearthSkel(rig, sk, in m, time, id, ref j, ref feel);
        if (m.Jelly.Held && m.Death == null) JellySkel(sk, in m, time, id, ref j, ref feel);
        if (m.Talons.Any && !fours) TalonsSkel(sk, rig, in m, time, id, ref j, ref feel); // in a harpy's talons (DetailedUnits.Talons.cs)
        if (m.Ambush.Any && m.Death == null && m.Down == null && !fours && sk.HasLegs) AmbushSkel(sk, rig, in m, time, id, ref j, ref feel); // lying in ambush, leaping out (DetailedUnits.Ambush.cs)
        if (sk.Winged) AimWings(sk, in m, time, id, gait.Run, ref j);
        if (sk.Rider >= 0) AimRider(sk, in m, time, id, phase, ref j);
        var standing = j;
        if (m.Death is { } death) DyingSkel(sk, death, id, ref j, ref feel);
        if (m.Burn.Dead && m.Death is { Seconds: > 0f } burnt && !fours && sk.HasLegs) PyreSkel(sk, in m.Burn, burnt, time, id, ref j);
        if (m.Down != null && !fours && sk.HasLegs && !rig.Tail && sk.Rider < 0) DownSkel(sk, in m, in standing, time, id, ref j, ref feel);
        if (m.Asleep && m.Death is { } bed) SleepSkel(bed, time, id, ref j);
        if (m.Ride.On) Seated(sk, in m, in standing, time, id, ref j, ref g, ref feel);
        if (Bend) Exercise(sk, time, ref j);
        if (Splay > 0f)
        {
            j.SpreadA += Splay;
            j.SpreadB += Splay;
            j.FootAX += Splay * 0.35f * leg;
            j.FootBX += Splay * 0.35f * leg;
        }
    }

    /// <summary>Wing beats a second of a flyer in the air (see <see cref="Flap"/>), and of one gliding down in a dive.</summary>
    public const float BeatsPerSecond = 2.4f, DiveBeats = 0.7f;

    /// <summary>
    /// A flyer on the wing (<see cref="Motion.Fly"/>; the harpies, whose arms are their wings): its arms spread out level
    /// and beating, up and down through about seventy degrees, a little forward on the downstroke and back on the
    /// upstroke; the body pitched forward and lifted on each downstroke; the legs drawn up and back under it. In a dive
    /// (<see cref="Motion.Dive"/>) the wings sweep back and half fold, beating slower, the body tips further over and
    /// the talons are thrown forward to rake.
    /// </summary>
    private static void Flap(Skel sk, Rig rig, in Motion m, float time, int id, ref Pose j, ref Feel feel)
    {
        float f = Math.Clamp(m.Fly, 0f, 1f), dive = Math.Clamp(m.Dive, 0f, 1f) * f;
        float leg = sk.LegLength, size = rig.Size;
        // Each flyer beats in its own time; the beat slows to a glide in a dive.
        float rate = Mix(BeatsPerSecond, DiveBeats, dive);
        float ph = time * MathF.Tau * rate + id * 1.7f;
        float beat = MathF.Sin(ph), stroke = MathF.Cos(ph);
        // Out level and beating; swept back and half folded in a dive.
        float spread = Mix(1.45f + 0.62f * beat, 0.75f + 0.12f * beat, dive);
        float pitch = Mix(-0.12f - 0.22f * stroke, 0.75f, dive);
        var wing = new ArmAt(pitch, spread, 0f, Mix(0.97f, 0.88f, dive));
        SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, wing, f);
        SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, wing, f);
        // The body pitched forward into its flight, lifted on the downstroke; head up to look where it goes.
        j.Lean = Mix(j.Lean, Mix(0.42f, 0.95f, dive), f);
        j.HipLean = Mix(j.HipLean, Mix(0.25f, 0.1f, dive), f);
        j.Twist = Mix(j.Twist, 0f, f);
        j.Roll = Mix(j.Roll, 0.05f * stroke * (1f - dive), f);
        j.Nod = Mix(j.Nod, Mix(-0.35f, -0.6f, dive), f);
        j.Y += size * 0.05f * -beat * (1f - dive) * f;
        // Legs drawn up and back under it; thrown forward, talons spread, to rake in a dive.
        float up = leg * Mix(0.32f, 0.22f, dive), fwd = leg * Mix(-0.38f, 0.55f, dive);
        j.FootAY = Mix(j.FootAY, up, f);
        j.FootBY = Mix(j.FootBY, up * 0.92f, f);
        j.FootAZ = Mix(j.FootAZ, fwd, f);
        j.FootBZ = Mix(j.FootBZ, fwd * 0.9f, f);
        j.FootAX = Mix(j.FootAX, -0.05f * leg + 0.12f * leg * dive, f);
        j.FootBX = Mix(j.FootBX, -0.05f * leg + 0.12f * leg * dive, f);
        // Wings beat faster than arms swing: held tighter, and the body follows the beat.
        feel.Arms = Mix(feel.Arms, 46f, f);
        feel.ArmsDamp = Mix(feel.ArmsDamp, 0.9f, f);
        feel.Legs = Mix(feel.Legs, 22f, f);
    }

    /// <summary>
    /// Looking at how the models are rigged (--lab=bend): every rigged unit put through its joints over and over, each
    /// part tinted its own colour, so a piece of a model that goes with the wrong bone is seen to leave the body.
    /// </summary>
    public static bool Bend;

    /// <summary>
    /// The rig's exercises, eight seconds round: both arms up over the head by way of the front, then out to the
    /// sides and bent, a deep knee bend with the chest and head turned each way, and a lunge on each foot.
    /// </summary>
    private static void Exercise(Skel sk, float time, ref Pose j)
    {
        float t = time % 8f;
        static float Hump(float t, float from, float to) => t <= from || t >= to ? 0f : 0.5f - 0.5f * MathF.Cos(MathF.Tau * (t - from) / (to - from));
        float up = Hump(t, 0f, 2f), wide = Hump(t, 2f, 4f), squat = Hump(t, 4f, 6f), lunge = Hump(t, 6f, 8f);
        float leg = sk.LegLength;
        j.ArmA = Mix(j.ArmA, -2.9f, up);
        j.ArmB = Mix(j.ArmB, -2.9f, up);
        j.ReachA = Mix(j.ReachA, 0.95f, Math.Max(up, wide));
        j.ReachB = Mix(j.ReachB, 0.95f, Math.Max(up, wide));
        j.SpreadA = Mix(j.SpreadA, 1.45f, wide);
        j.SpreadB = Mix(j.SpreadB, 1.45f, wide);
        // Bent and straightened twice while they are out.
        float bent = wide * (0.5f - 0.5f * MathF.Cos(MathF.Tau * (t - 2f)));
        j.ReachA -= 0.45f * bent;
        j.ReachB -= 0.45f * bent;
        float turn = squat * MathF.Sin(MathF.Tau * (t - 4f) / 2f);
        j.Y -= 0.32f * leg * squat;
        j.Twist += 0.7f * turn;
        j.Turn += 0.6f * turn;
        j.Lean += 0.35f * squat;
        j.Nod -= 0.3f * squat;
        float step = lunge * (t < 7f ? 1f : -1f) * 0.55f * leg;
        j.FootAZ += step;
        j.FootBZ -= step;
        j.Z += step * 0.25f;
        j.ArmA = Mix(j.ArmA, -1.5f, lunge);
        j.ArmB = Mix(j.ArmB, -1.5f, lunge);
        (j.AimA, j.AimB) = (0f, 0f);
        // Wings swept back and forward as far as they ever go, twice, while the arms are up.
        (j.WingFold, j.WingBeat) = (0.7f * up * MathF.Sin(MathF.Tau * t), 0f);
        // One astride its neck: leant forward and back and turned each way while the arms are up, its head turned and
        // nodded while they are out, its weapon arm raised back and brought down in the knee bend.
        (j.RiderLean, j.RiderTwist, j.RiderRoll) = (0.3f * up * MathF.Sin(MathF.Tau * t), 0.5f * up * MathF.Sin(MathF.PI * t), 0f);
        (j.RiderNod, j.RiderTurn) = (0.4f * wide * MathF.Sin(MathF.Tau * t), 0.7f * wide * MathF.Sin(MathF.PI * t));
        (j.RiderArm, j.RiderArmOut) = (0.9f * squat * MathF.Sin(MathF.PI * (t - 4f)), 0.4f * lunge);
    }

    /// <summary>A dead rigged unit's pose as it falls (see <see cref="Dying"/>): its legs off the ground and hanging from the hips, knees buckling.</summary>
    private static void DyingSkel(Skel sk, Death death, int id, ref Pose j, ref Feel feel)
    {
        float t = death.Seconds;
        if (death.HeadOff) t -= 0.22f;
        if (death.Seconds <= 0f) return;
        feel = new Feel
        {
            Legs = 14f, Body = 15f, Head = 11f, Arms = 10f, Root = 18f,
            LegsDamp = 0.55f, BodyDamp = 0.5f, HeadDamp = 0.4f, ArmsDamp = 0.42f, RootDamp = 0.8f,
        };
        float land = StaggerSeconds + FallSeconds;
        float rock = Ease(Seg(death.Seconds, 0f, 0.07f));
        float fall = Ease(Seg(t, StaggerSeconds * 0.6f, StaggerSeconds + FallSeconds * 0.5f));
        float down = Ease(Seg(t, land - 0.06f, land + 0.12f));
        float dir = death.Forward ? 1f : -1f;
        float r1 = Chance(id, 1), r2 = Chance(id, 2), r3 = Chance(id, 3), r4 = Chance(id, 4);
        float flip = r1 < 0.5f ? 1f : -1f;
        // Rocked by the blow, its knees going.
        float lean = dir * 0.36f, nod = dir * 0.4f;
        float armA = -0.85f, armB = -0.85f, spreadA = 0.75f, spreadB = 0.75f, reachA = 0.85f, reachB = 0.85f, sweep = 0.2f;
        float legA = 0.1f * dir, legB = -0.1f * dir, legSpread = 0.05f, kneeA = 0.3f, kneeB = 0.2f;
        float twist = flip * 0.25f, roll = 0f, turn = 0f, hipLean = 0f;
        // Going over: folded at the waist against the fall, a leg kicking up, the arms trailing behind the body.
        if (fall > 0f)
        {
            lean = Mix(lean, death.Forward ? 0.5f : 0.45f, fall);
            hipLean = Mix(hipLean, death.Forward ? 0.1f : 0.15f, fall);
            nod = Mix(nod, death.Forward ? -0.3f : 0.35f, fall);
            armA = Mix(armA, death.Forward ? -1.9f : -2.1f, fall);
            armB = Mix(armB, death.Forward ? -2.2f : -1.8f, fall);
            spreadA = Mix(spreadA, 0.6f, fall);
            spreadB = Mix(spreadB, 0.7f, fall);
            float kick = death.Forward ? 0.55f : -0.8f;
            legA = Mix(legA, flip > 0f ? kick : kick * 0.2f, fall);
            legB = Mix(legB, flip > 0f ? kick * 0.2f : kick, fall);
            kneeA = Mix(kneeA, flip > 0f ? 0.15f : 0.7f, fall);
            kneeB = Mix(kneeB, flip > 0f ? 0.7f : 0.15f, fall);
            legSpread = Mix(legSpread, 0.16f, fall);
            twist = Mix(twist, flip * 0.12f, fall);
        }
        // Landed: flat out, the limbs wherever they fell.
        if (down > 0f)
        {
            float over = death.Forward ? -3.25f : -3.0f, by = death.Forward ? 0.12f : -0.1f;
            float restA, restB, outA, outB;
            if (r2 < 0.34f) (restA, outA, restB, outB) = (by, 0.9f + 0.4f * r3, by, 0.5f + 0.5f * r4);        // both flung wide
            else if (r2 < 0.67f) (restA, outA, restB, outB) = (over, 0.25f + 0.4f * r3, by, 0.7f + 0.5f * r4); // one over its head
            else (restA, outA, restB, outB) = (by, 0.3f + 0.3f * r3, over, 0.3f + 0.5f * r4);                 // the weapon arm over its head
            lean = Mix(lean, death.Forward ? 0.03f : -0.05f, down);
            hipLean = Mix(hipLean, 0f, down);
            nod = Mix(nod, death.Forward ? -0.3f : -0.12f, down);
            turn = (death.Forward ? 1.1f : 0.45f) * flip * down;
            armA = Mix(armA, restA, down);
            armB = Mix(armB, restB, down);
            spreadA = Mix(spreadA, outA, down);
            spreadB = Mix(spreadB, outB, down);
            reachA = Mix(reachA, 0.75f + 0.2f * r4, down);
            reachB = Mix(reachB, 0.8f + 0.18f * r3, down);
            legA = Mix(legA, death.Forward ? 0.10f : -0.07f, down);
            legB = Mix(legB, death.Forward ? 0.04f : 0.03f, down);
            // On its back a knee can stay bent up; on its face they lie flat.
            kneeA = Mix(kneeA, death.Forward ? 0.05f : 0.1f + 0.5f * r1, down);
            kneeB = Mix(kneeB, death.Forward ? 0.05f : 0.1f + 0.5f * r2, down);
            legSpread = Mix(legSpread, 0.18f + 0.22f * r3, down);
            twist = Mix(twist, flip * 0.1f * r4, down);
            roll = flip * 0.07f * r3 * down;
        }
        // The head off: nothing holds the arms up.
        if (death.HeadOff && t < StaggerSeconds) (armA, armB, spreadA, spreadB) = (0.1f, 0.15f, 0.25f, 0.2f);
        j.X = Mix(j.X, 0f, rock);
        j.Y = Mix(j.Y, 0f, rock);
        j.Z = Mix(j.Z, 0f, rock);
        j.Loose = rock;
        j.Lean = Mix(j.Lean, lean, rock);
        j.HipLean = Mix(j.HipLean, hipLean, rock);
        j.HipTwist = Mix(j.HipTwist, 0f, rock);
        j.HipRoll = Mix(j.HipRoll, 0f, rock);
        j.Nod = Mix(j.Nod, nod, rock);
        j.Turn = Mix(j.Turn, turn, rock);
        j.Twist = Mix(j.Twist, twist, rock);
        j.Roll = Mix(j.Roll, roll, rock);
        j.ArmA = Mix(j.ArmA, armA, rock);
        j.ArmB = Mix(j.ArmB, armB, rock);
        j.SpreadA = Mix(j.SpreadA, spreadA, rock);
        j.SpreadB = Mix(j.SpreadB, spreadB, rock);
        j.SweepA = Mix(j.SweepA, sweep, rock);
        j.SweepB = Mix(j.SweepB, sweep, rock);
        j.ReachA = Mix(j.ReachA, reachA, rock);
        j.ReachB = Mix(j.ReachB, reachB, rock);
        j.ElbowA = Mix(j.ElbowA, 0f, rock);
        j.ElbowB = Mix(j.ElbowB, 0f, rock);
        j.AimA = Mix(j.AimA, 0f, rock);
        j.AimB = Mix(j.AimB, 0f, rock);
        (j.LegA, j.LegB, j.LegSpread, j.KneeA, j.KneeB) = (legA, legB, legSpread, kneeA, kneeB);
    }

    /// <summary>
    /// One asleep rather than dead, once it is down: on its side it curls up, knees drawn in and an arm under its head;
    /// on its back (the dead lying still in their barrow by day) it is laid out straight, its hands on its breast.
    /// Its chest rises and falls.
    /// </summary>
    private static void SleepSkel(Death bed, float time, int id, ref Pose j)
    {
        const float Land = StaggerSeconds + FallSeconds;
        float s = Ease(Seg(bed.Seconds, Land - 0.2f, Land + 0.8f));
        if (s <= 0f) return;
        float r1 = Chance(id, 1), r2 = Chance(id, 2), breath = MathF.Sin(time * 1.5f + id);
        bool curled = bed.Side;
        j.Lean = Mix(j.Lean, (curled ? 0.38f + 0.2f * r1 : 0f) + 0.035f * breath, s);
        j.HipLean = Mix(j.HipLean, curled ? -0.1f : 0f, s);
        j.Nod = Mix(j.Nod, curled ? 0.35f + 0.2f * r2 : 0.1f, s);
        j.Turn = Mix(j.Turn, 0f, s);
        j.Twist = Mix(j.Twist, curled ? 0.12f * (r2 - 0.5f) : 0f, s);
        j.Roll = Mix(j.Roll, 0f, s);
        j.ArmA = Mix(j.ArmA, curled ? -2.0f : -0.75f, s);
        j.ArmB = Mix(j.ArmB, curled ? -1.05f - 0.3f * r1 : -0.7f, s);
        j.SpreadA = Mix(j.SpreadA, curled ? 0.15f : 0.1f, s);
        j.SpreadB = Mix(j.SpreadB, 0.1f, s);
        j.SweepA = Mix(j.SweepA, curled ? -0.3f : -0.75f, s);
        j.SweepB = Mix(j.SweepB, curled ? -0.35f : -0.65f, s);
        j.ReachA = Mix(j.ReachA, 0.5f, s);
        j.ReachB = Mix(j.ReachB, 0.55f + 0.02f * breath, s);
        j.LegA = Mix(j.LegA, curled ? -1.2f - 0.25f * r2 : 0f, s);
        j.LegB = Mix(j.LegB, curled ? -0.85f - 0.3f * r1 : 0.02f, s);
        j.LegSpread = Mix(j.LegSpread, 0.03f, s);
        j.KneeA = Mix(j.KneeA, curled ? 1f : 0.02f, s);
        j.KneeB = Mix(j.KneeB, curled ? 0.95f : 0.02f, s);
    }

    // ---- Placing the bones -------------------------------------------------------------------------------

    /// <summary>The way a hand lies from its shoulder, or a thing points, for a pitch, spread and sweep on the side <paramref name="x"/> (see <see cref="Pose"/>).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 Way(float pitch, float spread, float sweep, float x)
    {
        float sb = MathF.Sin(x * spread), cb = MathF.Cos(spread);
        float sa = MathF.Sin(pitch), ca = MathF.Cos(pitch);
        float sy = MathF.Sin(x * sweep), cy = MathF.Cos(sweep);
        float px = sb, py = -cb * ca, pz = -cb * sa;
        return new Vector3(px * cy + pz * sy, py, -px * sy + pz * cy);
    }

    /// <summary>The turn that takes <paramref name="from"/> onto <paramref name="to"/> the short way (both a unit long); about <paramref name="about"/> if they are opposite.</summary>
    private static Quaternion Arc(Vector3 from, Vector3 to, Vector3 about)
    {
        float w = 1f + from.Dot(to);
        if (w < 1e-4f) return new Quaternion(about.X, about.Y, about.Z, 0f).Normalized();
        var c = from.Cross(to);
        return new Quaternion(c.X, c.Y, c.Z, w).Normalized();
    }

    /// <summary>How far on from the wrist the middle of a fist is, in the model's heights.</summary>
    private const float FistAlong = 0.04f;

    /// <summary>
    /// Where <see cref="PlaceSkel"/> put a unit's fists (the weapon hand's and the other's), and how its chest and
    /// its weapon hand are turned, in the world.
    /// </summary>
    private struct Hands
    {
        public Vector3 Weapon, Free;
        public M3 Chest, Held;
        /// <summary>The front of its face (the end of a dragon's snout) and the middle of its breast.</summary>
        public Vector3 Mouth, Breast;
        /// <summary>Where it bends at the waist: what lies on its chest turns about here with <see cref="Chest"/>.</summary>
        public Vector3 Waist;
        /// <summary>Its hips, and the ankle and knee of the leg on its -x and on its +x side.</summary>
        public Vector3 Hips, Foot0, Knee0, Foot1, Knee1;
    }

    /// <summary>
    /// Finds the two ends of the bow in <paramref name="sk"/>'s weapon hand: the corners of that hand's mesh furthest
    /// each way along what it holds. The models' bows have no string; one is drawn between these (see <see cref="Nock"/>).
    /// </summary>
    private static void FindBow(Rig rig, Skel sk)
    {
        sk.BowSought = true;
        int hand = sk.HasArm[sk.Weapon] ? sk.Arm[sk.Weapon].Hand : -1;
        Level? level = null;
        foreach (var l in rig.Levels)
            if (l.Skinned) level = l;
        if (hand < 0 || level == null || sk.Item[sk.Weapon] != Held.Rod) return;
        var axis = sk.ItemAxis[sk.Weapon];
        float top = float.MinValue, bottom = float.MaxValue;
        var mesh = level.Meshes[hand];
        for (int surface = 0; surface < mesh.GetSurfaceCount(); surface++)
            foreach (var v in mesh.SurfaceGetArrays(surface)[(int)Mesh.ArrayType.Vertex].AsVector3Array())
            {
                float along = v.Dot(axis);
                if (along > top) (top, sk.BowTop) = (along, v);
                if (along < bottom) (bottom, sk.BowBottom) = (along, v);
            }
        // A bow is long both ways from the hand.
        sk.HasBow = top > 0.1f * sk.Height && bottom < -0.1f * sk.Height;
    }

    /// <summary>How long a bowman's arrow is in its hand, and a crossbowman's bolt and a blowpiper's dart, in the model's heights.</summary>
    private const float ArrowLength = 0.5f, BoltLength = 0.26f, DartLength = 0.15f;

    /// <summary>
    /// How far through bringing an arrow from the quiver to the bow it trails behind the hand, over the shoulder, and
    /// stands upright in it (see <see cref="Nock"/>): about as much of the way as each is of the turn.
    /// </summary>
    private const float ArrowTrails = 0.44f, ArrowUpright = 0.74f;

    /// <summary>
    /// The arrow, bolt or dart a shooter doing <paramref name="m"/> has ready, added to <see cref="Shafts"/>, in step
    /// with the arms <see cref="Striking"/> gives it. A bowman's arrow comes up out of the quiver on its back in the
    /// draw hand, tail first, is swung round onto the bow and lies from that hand across the bow hand as the string
    /// is drawn; a crossbowman's bolt is taken from the belt once the bow is cranked and laid on the stock, where it
    /// lies until it is shot; a blowpiper's dart goes from the belt into the pipe. Gone with the shot, and none in
    /// the hands of a shooter not at its mark.
    /// </summary>
    private void Nock(Rig rig, Skel sk, Puppet puppet, in Motion m, Vector3 grip, Vector3 blade, in Hands hands, float yaw, bool fresh, bool near)
    {
        float period = Math.Max(0.3f, m.Period);
        bool bow = m.Style == Strike.Bow;
        float want = 0f, set = 0f;
        float h = sk.Height;
        var ahead = new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw));
        Vector3 top = default, bottom = default;
        bool strung = false;
        if (bow && near)
        {
            if (!sk.BowSought) FindBow(rig, sk);
            strung = sk.HasBow;
            (top, bottom) = (grip + hands.Held.Of(sk.BowTop), grip + hands.Held.Of(sk.BowBottom));
        }
        if (m.Fight >= 0.3f)
        {
            if (bow)
            {
                BowTimes(period, out float pull, out float take, out float bring);
                // In the hand once it is at the quiver, over the shoulder and onto the bow as the hand comes back with it.
                if (m.Since >= 0.1f + take * 0.75f)
                    (want, set) = (1f, m.Until <= pull ? 1f : Ease(Seg(m.Since, 0.1f + take, 0.1f + take + bring)));
            }
            else
            {
                float raise = Math.Min(0.35f, 0.3f * period), place = BoltPlace(period, rig.Pipe);
                float fetch = m.Until <= raise ? 1f : 1f - (m.Until - raise) / place;
                // In the hand once it is at the belt or the quiver, onto the stock as the hand comes to it.
                float taken = rig.Pipe ? BoltTaken : QuiverTaken;
                if (m.Since >= 0.09f + raise && fetch >= taken)
                    (want, set) = (1f, rig.Pipe ? Ease(Seg(fetch, taken + 0.05f, 0.95f)) : Ease(Seg(fetch, taken + 0.03f, 0.97f)));
            }
        }
        if (want <= 0f)
        {
            puppet.ShaftOut = 0f;
            if (strung)
            {
                // The string straight from end to end, humming for a moment after a shot.
                var mid = (top + bottom) * 0.5f;
                if (m.Fight > 0.5f && m.Since < 0.3f) mid += ahead * (0.03f * h * MathF.Sin(m.Since * 95f) * MathF.Exp(-m.Since * 16f));
                String(top, mid);
                String(mid, bottom);
            }
            return;
        }
        // It comes out over a tenth of a second, and is never swung round faster than a hand could swing it.
        bool first = fresh || puppet.ShaftOut <= 0f;
        puppet.ShaftOut = fresh ? 1f : Mathf.MoveToward(puppet.ShaftOut, 1f, _delta * 9f);
        puppet.ShaftSet = first ? set : Mathf.MoveToward(puppet.ShaftSet, set, _delta * 6f);
        set = puppet.ShaftSet;
        float shown = puppet.ShaftOut * Mathf.SmoothStep(0.3f, 0.7f, m.Fight);
        int free = 1 - sk.Weapon;
        float x = SideOf(free);
        if (bow)
        {
            // In the quiver it lies as the quiver does, from behind the draw hand's shoulder down towards the other
            // hip and in to the small of the back, its head down: it comes out into the hand inside it, unseen.
            var quiver = hands.Chest.Of(new Vector3(-x * 0.5f, -0.82f, 0.28f).Normalized());
            // Drawn out by its tail, it trails from the hand as that comes up over the shoulder: its head behind, a
            // little up and out, clear of the back and the head...
            var trailing = hands.Chest.Of(new Vector3(x * 0.2f, 0.3f, -0.93f).Normalized());
            // ...and is swung up and over, on the outside of the head, to come down onto the bow.
            var upright = hands.Chest.Of(new Vector3(x * 0.4f, 0.85f, 0.3f).Normalized());
            // On the bow it lies from the draw hand over the bow hand, towards the mark.
            var across = (hands.Weapon + blade * (0.035f * h) - hands.Free + ahead * (0.1f * h)).Normalized();
            // Round behind and over the top, never the short way down through its body.
            var d = (set < ArrowTrails ? quiver.Slerp(trailing, set / ArrowTrails)
                : set < ArrowUpright ? trailing.Slerp(upright, (set - ArrowTrails) / (ArrowUpright - ArrowTrails))
                : upright.Slerp(across, (set - ArrowUpright) / (1f - ArrowUpright))).Normalized();
            float length = ArrowLength * h * shown;
            Shafts.Add(new Loaded(hands.Free + d * (length * 0.5f - 0.03f * h), d, length, Shaft.Arrow));
            if (strung)
            {
                // The string goes back with the hand once the arrow is on it, as far as the hand is behind it.
                var mid = (top + bottom) * 0.5f;
                float back = (hands.Free - mid).Dot(-across);
                var nock = mid.Lerp(hands.Free, Seg(set, 0.8f, 1f) * Seg(back, 0f, 0.04f * h) * shown);
                String(top, nock);
                String(nock, bottom);
            }
            return;
        }
        {
            Vector3 d;
            if (rig.Pipe)
            {
                // At the belt a dart's head is down; it is turned to go into the pipe.
                var belt = hands.Chest.Of(new Vector3(x * 0.2f, -0.95f, 0.2f).Normalized());
                d = belt.Slerp(blade, Ease(Seg(set, 0f, 0.7f))).Normalized();
            }
            else
            {
                // A bolt lies in the quiver on the back as an arrow does, comes out by its tail trailing behind the
                // hand over the shoulder, and is swung up and over to lie along the stock: round the outside, as the
                // hand goes, never the short way through the body.
                var quiver = hands.Chest.Of(new Vector3(-x * 0.5f, -0.82f, 0.28f).Normalized());
                var trailing = hands.Chest.Of(new Vector3(x * 0.2f, 0.3f, -0.93f).Normalized());
                var upright = hands.Chest.Of(new Vector3(x * 0.4f, 0.85f, 0.3f).Normalized());
                d = (set < BoltTrails ? quiver.Slerp(trailing, set / BoltTrails)
                    : set < BoltUpright ? trailing.Slerp(upright, (set - BoltTrails) / (BoltUpright - BoltTrails))
                    : upright.Slerp(blade, (set - BoltUpright) / (1f - BoltUpright))).Normalized();
            }
            float length = (rig.Pipe ? DartLength : BoltLength) * h * shown;
            var up = Vector3.Up - blade * blade.Y;
            up = up.LengthSquared() > 0.01f ? up.Normalized() : hands.Chest.Of(0f, 0f, -1f);
            var seat = rig.Pipe
                ? grip - blade * (0.02f * h)
                : grip + blade * (sk.ItemReach[sk.Weapon] * BoltSeat) + up * (BoltRise * h);
            // A dart is gone into the pipe as it gets there.
            if (rig.Pipe) length *= 1f - Seg(set, 0.8f, 1f);
            if (length <= 0f) return;
            // A dart leaves the fingers for the pipe early; a bolt stays in the hand until the hand is at the stock.
            var at = (hands.Free + d * (length * 0.2f)).Lerp(seat, Ease(Seg(set, rig.Pipe ? 0.35f : BoltLaid, 1f)));
            Shafts.Add(new Loaded(at, d, length, rig.Pipe ? Shaft.Dart : Shaft.Bolt));
        }
    }

    /// <summary>A stretch of bowstring from <paramref name="a"/> to <paramref name="b"/>.</summary>
    private void String(Vector3 a, Vector3 b)
    {
        var d = b - a;
        float length = d.Length();
        if (length > 1e-4f) Shafts.Add(new Loaded((a + b) * 0.5f, d / length, length, Shaft.String));
    }

    /// <summary>
    /// How far through fetching a dart a blowpiper has it in its hand (the hand is at its belt), and where on a
    /// crossbow's stock a bolt is laid: how far along what the weapon hand holds its middle is, and how high over it
    /// (in heights).
    /// </summary>
    private const float BoltTaken = 0.42f, BoltSeat = 0.5f, BoltRise = 0.035f;

    /// <summary>
    /// How far through bringing a bolt from the quiver on its back to the stock it trails behind the hand, over the
    /// shoulder, and stands upright in it, and from where on it leaves the hand for its place on the stock.
    /// </summary>
    private const float BoltTrails = 0.3f, BoltUpright = 0.55f, BoltLaid = 0.72f;

    /// <summary>How far through fetching a bolt from the quiver on its back a crossbowman's hand has it: it is at the quiver's mouth.</summary>
    private const float QuiverTaken = 0.5f;

    /// <summary>
    /// Where the far end of the thing in unit <paramref name="id"/>'s weapon hand is as drawn this frame (the head of a
    /// staff, the point of a sword); false for a unit not drawn rigged this frame, or with nothing in its hand.
    /// </summary>
    public bool WeaponTip(int id, out Vector3 tip)
    {
        if (_puppets.TryGetValue(id, out var puppet) && puppet.TipFrame == _frameNo)
        {
            tip = puppet.Tip;
            return true;
        }
        tip = default;
        return false;
    }

    /// <summary>
    /// Where unit <paramref name="id"/>'s fist that holds no weapon (its shield arm's, if it bears one) was when it
    /// was drawn rigged, this frame or the last; false for one not drawn so.
    /// </summary>
    public bool OffHand(int id, out Vector3 fist)
    {
        if (_puppets.TryGetValue(id, out var puppet) && puppet.HandsFrame >= _frameNo - 1)
        {
            fist = puppet.Free;
            return true;
        }
        fist = default;
        return false;
    }

    /// <summary>Where both of unit <paramref name="id"/>'s fists were when it was drawn rigged, this frame or the last, whatever is in them; false for one not drawn so.</summary>
    public bool Fists(int id, out Vector3 weapon, out Vector3 free)
    {
        bool drawn = _puppets.TryGetValue(id, out var puppet) && puppet.HandsFrame >= _frameNo - 1;
        (weapon, free) = drawn ? (puppet!.Fist, puppet.Free) : (default, default);
        return drawn;
    }

    /// <summary>The front of unit <paramref name="id"/>'s face when it was drawn rigged, this frame or the last; false for one not drawn so.</summary>
    public bool MouthOf(int id, out Vector3 at)
    {
        bool drawn = _puppets.TryGetValue(id, out var puppet) && puppet.HandsFrame >= _frameNo - 1;
        at = drawn ? puppet!.Mouth : default;
        return drawn;
    }

    /// <summary>The middle of unit <paramref name="id"/>'s breast when it was drawn rigged, this frame or the last; false for one not drawn so.</summary>
    public bool BreastOf(int id, out Vector3 at)
    {
        bool drawn = _puppets.TryGetValue(id, out var puppet) && puppet.HandsFrame >= _frameNo - 1;
        at = drawn ? puppet!.Breast : default;
        return drawn;
    }

    /// <summary>
    /// Where unit <paramref name="id"/>'s weapon hand was and which way the thing in it pointed when it was drawn
    /// rigged, this frame or the last; false for one not drawn so, or with nothing in its hand.
    /// </summary>
    public bool WeaponLine(int id, out Vector3 grip, out Vector3 blade)
    {
        if (_puppets.TryGetValue(id, out var puppet) && puppet.HandsFrame >= _frameNo - 1 && puppet.Blade != Vector3.Zero)
        {
            (grip, blade) = (puppet.Grip, puppet.Blade);
            return true;
        }
        (grip, blade) = (default, default);
        return false;
    }

    /// <summary>Draws a rigged unit (see <see cref="Add"/>).</summary>
    private void AddSkel(Rig rig, Skel sk, Level level, Vector3 pos, float yaw, Color team, in Motion m, float time, int id)
    {
        // A centaur's upper body keeps its own pose, beside its beast's.
        Puppet? puppet;
        if (_mount.On) puppet = _puppets[id].Man ??= new Puppet { Frame = -10 };
        else if (!_puppets.TryGetValue(id, out puppet)) _puppets[id] = puppet = new Puppet { Frame = -10, Phase = Chance(id, 7) * MathF.Tau };
        bool fresh = puppet.Frame != _frameNo - 1 || !Same(puppet.Rig, rig), again = puppet.Frame == _frameNo;
        // Its legs go round as fast as the ground goes by.
        var gait = rig.Shambles ? ShambleAt(sk, m.Speed) : GaitAt(sk, m.Speed);
        if (m.Fright.Panic > 0f && !rig.Shambles) gait = Bolting(sk, in gait, m.Fright.Panic);
        if (m.Burn.Fire > 0f && !rig.Shambles && (m.Death == null || m.Burn.Dead)) gait = Bolting(sk, in gait, 0.75f * m.Burn.Fire * (1f - Math.Clamp(m.Fight, 0f, 1f)));
        if (m.Snare is { Hold: > 0f, Kind: SnareKind.Web or SnareKind.Sand }) gait = Dragging(in gait, m.Snare.Hold);
        if (m.Way != 0f && !rig.Shambles && m.Death == null) gait = Footwork(in gait, m.Way);
        float was = puppet.Phase;
        if (!again) puppet.Phase = Mathf.PosMod(puppet.Phase + m.Speed * _delta * MathF.Tau / gait.Stride, MathF.Tau);
        var want = default(Pose);
        var stride = default(Pose);
        var feel = Feel.Alive;
        AimSkel(rig, sk, in m, time, id, puppet.Phase, in gait, ref want, ref stride, ref feel);
        // What it carries (DetailedUnits.Burdens.cs).
        bool burdened = Burdened(puppet, in m);
        if (burdened) StepBurden(sk, puppet, in m, pos, yaw, puppet.Phase, id, fresh, again, ref want, ref feel);
        // Its trade (DetailedUnits.Trades.cs).
        bool trade = AtTrade(puppet, in m);
        if (trade) StepTrade(rig, sk, puppet, in m, time, id, fresh, again, ref want, ref feel);
        if (!again && m.Death == null && (rig.Shambles || m.Drift > 0f)) CountDead(in m, rig.Shambles, puppet.Phase < was);
        if (fresh)
        {
            // Not drawn last frame (new, or back in view): it takes up its pose as it is.
            puppet.Pose = want;
            puppet.PoseVel = default;
        }
        else if (!again)
        {
            // A thing in its hand not aimed until now takes its new line at once: nothing shows of it until the aim comes on.
            ref var at = ref puppet.Pose;
            if (at.AimA < 0.02f) (at.BladeA, at.YawA, puppet.PoseVel.BladeA, puppet.PoseVel.YawA) = (want.BladeA, want.YawA, 0f, 0f);
            if (at.AimB < 0.02f) (at.BladeB, at.YawB, puppet.PoseVel.BladeB, puppet.PoseVel.YawB) = (want.BladeB, want.YawB, 0f, 0f);
            Follow(puppet, ref want, in feel, _delta);
        }
        puppet.Rig = rig;
        puppet.Frame = _frameNo;
        // The stride on top of the pose it has come to, as far as its legs are its own to walk on (not once it is falling).
        var pose = puppet.Pose;
        float alive = 1f - Math.Clamp(pose.Loose, 0f, 1f);
        if (alive > 0f)
        {
            var to = MemoryMarshal.CreateSpan(ref pose.FootAX, Pose.Count);
            var add = MemoryMarshal.CreateSpan(ref stride.FootAX, Pose.Count);
            for (int k = 0; k < Pose.Count; k++) to[k] += add[k] * alive;
        }
        Stiffen(puppet, in m, time, id, ref pose);
        // Where its hand goes to ward and where the blades meet: taken as they are given while nothing of them shows,
        // then followed, so a new place does not jerk the arm across. A blow it stops drives hand and blade back at it.
        if (!again)
        {
            var ahead = new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw));
            var hand = m.HandAt - ahead * (0.11f * sk.Height * m.Knock) - Vector3.Up * (0.02f * sk.Height * m.Knock);
            var meet = m.MeetAt - (m.Ward > 0f ? ahead * (0.07f * sk.Height * m.Knock) : Vector3.Zero);
            float keep = fresh ? 0f : MathF.Exp(-_delta * 30f);
            puppet.HandAt = pose.Parry < 0.03f ? hand : hand.Lerp(puppet.HandAt, keep);
            puppet.MeetAt = pose.Meet < 0.03f ? meet : meet.Lerp(puppet.MeetAt, keep);
        }
        if (!again && !_mount.On) CountMove(puppet, in m);
        if (sk.Winged) Beat(sk, puppet, ref pose, again, fresh, id);
        if (sk.Rider >= 0) CountRider(sk, puppet, ref pose, in m, again, fresh);
        _held = (m.Held0, m.Held1, m.Death == null ? m.Hold0 : 0f, m.Death == null ? m.Hold1 : 0f);
        _onChest = default;
        _getting = m.Down is { Rise: > 0f } up && m.Death is { } lay && sk.HasLegs && !rig.Fours && !rig.Tail && sk.Rider < 0 ? (Math.Min(1f, up.Rise), lay) : default;
        if (burdened) GripBurden(sk, puppet.Burden!, pos, yaw);
        if (trade) GripTool(sk, puppet, in m, in pose);
        if (!again) Clutch(puppet, sk, in m, burdened || trade && puppet.Trade!.On > 0f, fresh, id);
        if (puppet.Clutch > 0f && !burdened && !(trade && puppet.Trade!.On > 0f) && m.Hold0 + m.Hold1 <= 0f) HoldWound(puppet, sk, in m, pos, yaw, id);
        if (m.Burn.Fire > 0f && !burdened && sk.Stands) PatFlames(sk, in m, pos, time, id, again);
        if (_getting.Up > 0f) PlantHands(sk, in m, pos, yaw);
        if (m.Climb.Grip > 0f && m.Death == null) GripFace(sk, in m.Climb, pos, yaw);
        _afloat = m.Swim > (m.Death == null ? 0f : 0.3f) && !rig.Fours && (sk.HasLegs || rig.Tail) && sk.Rider < 0 ? Afloat(rig, Math.Clamp(m.Swim, 0f, 1f), m.Death == null ? m.Water : m.Water - m.Sunk) : default;
        _jelly = m.Death == null ? Afloat(in m.Jelly, time, id) : default;
        if (_jelly.Held && !again) CountJelly(in m.Jelly);
        StepTail(rig, sk, puppet, in m, pos, time, id, gait.Run, fresh, again);
        PlaceSkel(rig, sk, level, pos, yaw, team, in pose, in puppet.Pose, m.Death, puppet.HandAt, puppet.MeetAt, out var grip, out var blade, out var hands, m.Death == null && !rig.Fours ? m.Tumble : 0f);
        if (!again && blade != Vector3.Zero && sk.Item[sk.Weapon] == Held.Rod)
            (puppet.Tip, puppet.TipFrame) = (grip + blade * sk.ItemReach[sk.Weapon], _frameNo);
        if (!again) (puppet.Grip, puppet.Blade, puppet.Free, puppet.HandsFrame) = (grip, blade, hands.Free, _frameNo);
        if (!again) (puppet.Fist, puppet.Mouth, puppet.Breast) = (hands.Weapon, hands.Mouth, hands.Breast);
        if (burdened) AddBurden(sk, level, puppet, in m, in hands, pos, yaw, team, again);
        if (trade) AddTool(sk, level, puppet, in m, in hands, pos, yaw, team, time, id, again);
        if (rig.Bare && m.Chore.Laid > 0f) AddLaid(rig, sk, level, in m.Chore, in hands, grip, pos, yaw, team, id);
        if (!again && !_mount.On && (m.Burn.Any || m.Snare.Any && m.Death == null)) AddTie(rig, sk, in m, id, in hands);
        if (!again && m.Rooted > 0f && m.Death == null && sk.HasLegs) TakenRoot.Add(BodyOf(sk, default, id, in hands));
        // The arrow or bolt it has ready.
        if (!again)
        {
            if (m.Style is Strike.Bow or Strike.Crossbow && m.Death == null && blade != Vector3.Zero)
                Nock(rig, sk, puppet, in m, grip, blade, in hands, yaw, fresh, level.Near);
            else puppet.ShaftOut = 0f;
        }
        // The streak its weapon leaves as it cuts, for those seen close enough to tell.
        if (!again && Streaks && level.Skinned && sk.Item[sk.Weapon] == Held.Rod && blade != Vector3.Zero)
            Streaking(puppet, in m, grip, blade, sk.ItemReach[sk.Weapon], sk.Height, fresh);
    }

    /// <summary>
    /// Where the fists of the unit being placed are at work, on its -x and its +x side (in the world), and how far they are
    /// brought there (0..1; see <see cref="Motion.Hold0"/>).
    /// </summary>
    private (Vector3 At0, Vector3 At1, float Hold0, float Hold1) _held;

    /// <summary>The same places as they lie on the chest of the unit being placed (its own as it stands, metres), and how far each is that rather than the one in the world (0..1).</summary>
    private (Vector3 At0, Vector3 At1, float Share0, float Share1) _onChest;

    /// <summary>How far over one struck down lies: flat out on its face or its back, its feet no lower than its neck.</summary>
    private static float LiesAt(in Death death) => death.Side ? death.Lie : death.Lie + (MathF.PI / 2f - 1.5f);

    /// <summary>
    /// How far above the ground one lying down turns, so that what is under it (its front, or its back and the
    /// cloak or pack on it) lies on the ground: a thin one lies lower than a stout one.
    /// </summary>
    private static float RestsAt(Skel sk, in Death death, float size, float foot)
    {
        float most = size * 0.17f;
        if (death.Side) return most;
        // On its face, its head is turned to the side: a cheek on the ground, not its nose.
        float deep = death.Forward ? Math.Max(sk.FrontZ, (sk.Neck.Z + sk.Snout.Z) / 2f) : -sk.RearZ;
        return Math.Clamp(deep + size * 0.02f - foot, 0f, most);
    }

    /// <summary>
    /// Writes the parts of rigged <paramref name="rig"/> in pose <paramref name="j"/> standing at <paramref name="pos"/>
    /// facing <paramref name="yaw"/>; a dead one (<paramref name="death"/>) gone over about its feet as far as it has
    /// fallen. <paramref name="stand"/> is its pose without its stride: its hips come down only as far as that needs
    /// to keep both feet on the ground (a wide stance, a lunge), so the stride's own rise and fall is as it was made,
    /// and a foot the stride carries out of reach behind leaves the ground heel first. Gives back where the thing in
    /// its weapon hand is held (<paramref name="grip"/>) and the way it points (<paramref name="blade"/>, zero for
    /// nothing held), in the world, and where its fists and its chest are (<paramref name="hands"/>).
    /// </summary>
    private void PlaceSkel(Rig rig, Skel sk, Level level, Vector3 pos, float yaw, Color team, in Pose j, in Pose stand, Death? death,
        Vector3 handAt, Vector3 meetAt, out Vector3 grip, out Vector3 blade, out Hands hands, float tumble = 0f)
    {
        (grip, blade, hands) = (default, default, default);
        Span<Vector3> fist = stackalloc Vector3[2];
        // (A centaur's upper body stands on its beast's shoulders, whichever way those are turned.)
        bool mounted = _mount.On;
        var heading = mounted ? _mount.Root : M3.Heading(yaw + j.Yaw);
        // Where its weapon hand goes to ward, and where its weapon meets a foe's, in its own frame.
        float parry = Math.Clamp(j.Parry, 0f, 1f), meets = Math.Clamp(j.Meet, 0f, 1f);
        if (parry > 0.001f) handAt = heading.T().Of(handAt - pos);
        if (meets > 0.001f) meetAt = heading.T().Of(meetAt - pos);
        var root = heading;
        var at = pos;
        float headSeconds = -1f;
        if (mounted)
        {
            // Its beast carries it, alive or falling.
            if (death is { HeadOff: true, Seconds: > 0f } struck) headSeconds = struck.Seconds;
        }
        else if (death is { } sunk && _afloat.Over > 0f) Sink(rig, sk, sunk, heading, ref root, ref at);
        else if (death is { } d && d.Seconds > 0f)
        {
            // Over about its heels (falling back), its toes (falling forward) or its side, coming to rest on its
            // back rather than half sunk into the ground.
            float body = d.HeadOff ? d.Seconds - 0.22f : d.Seconds;
            float over = Toppled(body, LiesAt(d));
            float foot = rig.Size * 0.12f, rest = Math.Abs(MathF.Sin(over)) * RestsAt(sk, d, rig.Size, foot);
            Vector3 about;
            if (d.Side) { root.TurnZ(over); about = new Vector3(foot, 0f, 0f); }
            else if (d.Forward) { root.TurnX(over); about = new Vector3(0f, 0f, foot); }
            else { root.TurnX(-over); about = new Vector3(0f, 0f, -foot); }
            at += heading.Of(about.X, about.Y + rest, about.Z) - root.Of(about.X, about.Y, about.Z);
            if (d.HeadOff) headSeconds = d.Seconds;
            if (_getting.Up > 0f) GetUp(rig, sk, in heading, pos, ref root, ref at);
        }
        else if (_jelly.Held) Suspend(sk, ref root, ref at);
        else if (tumble > 0f && sk.Rider < 0) Roll(tumble, rig.Size, heading, ref root, ref at);
        else Float(sk, heading, ref root, ref at);
        int parts = rig.Roles.Length;
        Span<M3> turn = stackalloc M3[parts];
        Span<Vector3> joint = stackalloc Vector3[parts];
        // In the unit's own frame, its feet at the origin: the hips first.
        var hipTurn = M3.Identity;
        hipTurn.TurnX(j.HipLean);
        hipTurn.TurnZ(j.HipRoll);
        hipTurn.TurnY(j.HipTwist);
        var centre = sk.Centre + new Vector3(j.X, j.Y, j.Z);
        int legA = sk.Lead;
        Span<Vector3> foot2 = stackalloc Vector3[2];
        if (sk.HasLegs)
        {
            // Where each foot goes: on the ground where the pose puts it, or hanging from the hips (dying).
            float sink = 0f;
            for (int side = 0; side < 2; side++)
            {
                ref var leg = ref sk.Leg[side];
                bool a = side == legA;
                float x = SideOf(side);
                var hip = centre + hipTurn.Of(leg.Root - sk.Centre);
                var planted = leg.End + new Vector3(x * (a ? j.FootAX : j.FootBX), a ? j.FootAY : j.FootBY, a ? j.FootAZ : j.FootBZ);
                // Getting up, it is tipped over still, but its feet are on the ground it stands up from.
                if (_getting.Up > 0f) planted = root.T().Of(pos + heading.Of(planted) - at);
                float length = leg.L1 + leg.L2;
                var hang = hip + hipTurn.Of(Way(a ? j.LegA : j.LegB, j.LegSpread, 0f, x)) * (length * (1f - 0.45f * (a ? j.KneeA : j.KneeB)));
                foot2[side] = planted.Lerp(hang, Math.Clamp(j.Loose, 0f, 1f));
                // The hips come down as far as a foot on the ground needs to stay there, its knee a little bent.
                if (leg.Upper >= 0 && j.Loose < 1f)
                {
                    var from = hip - new Vector3(j.X - stand.X, j.Y - stand.Y, j.Z - stand.Z);
                    var to = leg.End + new Vector3(x * (a ? stand.FootAX : stand.FootBX), a ? stand.FootAY : stand.FootBY, a ? stand.FootAZ : stand.FootBZ);
                    float flat = new Vector2(to.X - from.X, to.Z - from.Z).LengthSquared();
                    float reach = length * 0.985f;
                    float need = from.Y - (to.Y + MathF.Sqrt(MathF.Max(0f, reach * reach - flat)));
                    if (_getting.Up > 0f) need *= Stages(_getting.Up).Stand;
                    sink = Math.Max(sink, need * (1f - j.Loose));
                }
            }
            centre.Y -= Math.Min(sink, 0.5f * sk.LegLength);
            for (int side = 0; side < 2; side++)
            {
                ref var leg = ref sk.Leg[side];
                float x = SideOf(side);
                var hip = centre + hipTurn.Of(leg.Root - sk.Centre);
                Solve(foot2[side] - hip, leg.L1, leg.L2, hipTurn.Of(new Vector3(x * 0.12f, 0f, 1f)), hipTurn.Of(new Vector3(0f, 1f, 0.3f)),
                    out var d1, out var d2, out var n);
                var thigh = Frame(d1, n).Times(leg.UpperRest);
                var shin = Frame(d2, n).Times(leg.LowerRest);
                if (leg.Upper >= 0)
                {
                    turn[leg.Upper] = thigh;
                    joint[leg.Upper] = hip;
                    turn[leg.Lower] = shin;
                    joint[leg.Lower] = hip + thigh.Of(leg.Mid - leg.Root);
                }
                else if (leg.Lower >= 0)
                {
                    // Boots under a robe: each steps where its foot goes, tipped a little the way it is carried, and the
                    // robe hides the rest.
                    var whole = hipTurn;
                    var to = foot2[side] - hip;
                    float gone = to.Length();
                    if (gone > 1e-4f)
                    {
                        var q = Arc(leg.Way0, to / gone, Vector3.Right);
                        whole = M3.FromQuat(Quaternion.Identity.Slerp(q, 0.6f));
                    }
                    turn[leg.Lower] = whole;
                    joint[leg.Lower] = foot2[side] - whole.Of(leg.End - leg.Root);
                }
            }
        }
        turn[sk.Pelvis] = hipTurn;
        joint[sk.Pelvis] = centre;
        if (sk.Tailed) PlaceTail(sk, in hipTurn, centre, in root, at, in heading, turn, joint);
        // The chest about the waist; the head about the neck.
        var chest = hipTurn;
        chest.TurnX(j.Lean);
        chest.TurnZ(j.Roll);
        chest.TurnY(j.Twist);
        var waist = centre + hipTurn.Of(sk.Waist - sk.Centre);
        if (sk.Chest >= 0)
        {
            turn[sk.Chest] = chest;
            joint[sk.Chest] = waist;
        }
        bool headOff = false;
        if (sk.Head >= 0)
        {
            var head = chest;
            head.TurnY(j.Turn);
            head.TurnX(j.Nod);
            head.TurnZ(j.Tilt);
            turn[sk.Head] = head;
            joint[sk.Head] = waist + chest.Of(sk.Neck - sk.Waist);
            headOff = headSeconds >= 0f;
        }
        // Wings on its back: each side's swept back (or forward) about where it grows from the chest.
        for (int side = 0; sk.Winged && side < 2; side++)
        {
            if (sk.Wing[side] < 0) continue;
            var wing = chest;
            wing.TurnY(SideOf(side) * j.WingFold);
            turn[sk.Wing[side]] = wing;
            joint[sk.Wing[side]] = waist + chest.Of(sk.WingRoot[side] - sk.Waist);
        }
        // One astride its neck: carried by the chest, turning on it about where it sits; its head and its weapon arm on it.
        if (sk.Rider >= 0)
        {
            var rider = chest;
            rider.TurnX(j.RiderLean);
            rider.TurnZ(j.RiderRoll);
            rider.TurnY(j.RiderTwist);
            var seat = waist + chest.Of(sk.Seat - sk.Waist);
            turn[sk.Rider] = rider;
            joint[sk.Rider] = seat;
            if (sk.RiderHead >= 0)
            {
                var riderHead = rider;
                riderHead.TurnY(j.RiderTurn);
                riderHead.TurnX(j.RiderNod);
                turn[sk.RiderHead] = riderHead;
                joint[sk.RiderHead] = seat + rider.Of(sk.RiderNeck - sk.Seat);
            }
            if (sk.RiderArm >= 0)
            {
                var riderArm = rider;
                riderArm.TurnX(j.RiderArm);
                riderArm.TurnZ(-sk.RiderArmSide * j.RiderArmOut);
                turn[sk.RiderArm] = riderArm;
                joint[sk.RiderArm] = seat + rider.Of(sk.RiderShoulder - sk.Seat);
            }
        }
        // The arms: the hand where the pose puts it from the shoulder, the elbow where it must be, the thing in the hand
        // turned at the wrist to point as the pose says.
        for (int side = 0; side < 2; side++)
        {
            if (!sk.HasArm[side]) continue;
            ref var arm = ref sk.Arm[side];
            bool a = side != sk.Weapon;
            float x = SideOf(side);
            float length = arm.L1 + arm.L2;
            var way = Way(a ? j.ArmA : j.ArmB, a ? j.SpreadA : j.SpreadB, a ? j.SweepA : j.SweepB, x);
            float reach = Math.Clamp(a ? j.ReachA : j.ReachB, 0.25f, 1f);
            if (j.Plant > 0.001f) Planted(sk, side, a, in j, in chest, waist, ref way, ref reach);
            float raise = a ? j.ElbowA : j.ElbowB;
            float aim = Math.Clamp(a ? j.AimA : j.AimB, 0f, 1f);
            float work = side == 0 ? _held.Hold0 : _held.Hold1;
            if (work > 0.001f || !a && parry > 0.001f)
            {
                // Warding, or at work on a machine: the hand (the fist, for that) to the place given, as far as the arm reaches.
                bool holds = work > 0.001f;
                float bring = holds ? work : parry;
                var goal = !holds ? handAt : _getting.Up > 0f ? root.T().Of((side == 0 ? _held.At0 : _held.At1) - at) : heading.T().Of((side == 0 ? _held.At0 : _held.At1) - pos);
                // On something it carries, which goes with its chest.
                float share = side == 0 ? _onChest.Share0 : _onChest.Share1;
                if (holds && share > 0f) goal = goal.Lerp(waist + chest.Of((side == 0 ? _onChest.At0 : _onChest.At1) - sk.Waist), share);
                var to = chest.T().Of(goal - (waist + chest.Of(arm.Root - sk.Waist)));
                float far = to.Length();
                var mixed = far > 1e-4f ? way.Lerp(to / far, bring) : way;
                if (mixed.LengthSquared() > 1e-4f)
                {
                    way = mixed.Normalized();
                    if (holds) far -= FistAlong * sk.Height;
                    reach = Mix(reach, Math.Clamp(far / length, 0.3f, 0.98f), bring);
                }
            }
            var other = new Vector3(x, 0f, -0.3f);
            var perp = Across(ArmPole(x, way, raise), way, other);
            // Near how it stands, its elbow where the model has it.
            float swivel = arm.Swivel0 * Mathf.SmoothStep(0.5f, 0.95f, way.Dot(arm.Way0)) * (1f - Math.Min(1f, Math.Abs(raise)));
            if (j.Plant > 0.001f) FoldedElbow(x, way, other, in chest, j.Plant, ref perp, ref swivel);
            Vector3 d1, d2, n;
            if (sk.Item[side] == Held.Shield && aim > 0.001f)
            {
                // A shield is on the forearm: it is turned to face where the pose says by swinging the elbow round the
                // line from the shoulder to the hand.
                Solve(way * (reach * length), arm.L1, arm.L2, Swung(perp, way, swivel), other, out d1, out d2, out n);
                var faces = Frame(d2, n).Times(arm.LowerRest).Of(sk.ItemAxis[side]);
                var want = Way(a ? j.BladeA : j.BladeB, 0f, a ? j.YawA : j.YawB, x);
                var fp = faces - way * faces.Dot(way);
                var wp = want - way * want.Dot(way);
                if (fp.LengthSquared() > 0.01f && wp.LengthSquared() > 0.01f)
                    swivel += Math.Clamp(MathF.Atan2(way.Dot(fp.Cross(wp)), fp.Dot(wp)), -2.4f, 2.4f) * aim;
            }
            Solve(way * (reach * length), arm.L1, arm.L2, Swung(perp, way, swivel), other, out d1, out d2, out n);
            // In the chest's frame, then the unit's.
            var upperIn = Frame(d1, n).Times(arm.UpperRest);
            var foreIn = Frame(d2, n).Times(arm.LowerRest);
            var upper = chest.Times(upperIn);
            var fore = chest.Times(foreIn);
            var shoulder = waist + chest.Of(arm.Root - sk.Waist);
            var elbow = shoulder + upper.Of(arm.Mid - arm.Root);
            turn[arm.Upper] = upper;
            joint[arm.Upper] = shoulder;
            turn[arm.Lower] = fore;
            joint[arm.Lower] = elbow;
            // The middle of its fist: on from the wrist the way the forearm runs, or the hand once it is turned.
            var wrist = elbow + fore.Of(arm.End - arm.Mid);
            var palm = (arm.End - arm.Mid).Normalized() * (FistAlong * sk.Height);
            fist[side] = wrist + fore.Of(palm);
            if (arm.Hand < 0) continue;
            var hand = fore;
            bool meeting = !a && meets > 0.001f && sk.Item[side] == Held.Rod;
            if (aim > 0.001f || meeting)
            {
                // Where the forearm carries the thing, and where it should point: turned about the elbow's hinge as far
                // as that goes, then the rest of the way the short way round.
                var carried = foreIn.Of(sk.ItemAxis[side]);
                var want = aim > 0.001f ? Way(a ? j.BladeA : j.BladeB, 0f, a ? j.YawA : j.YawB, x) : carried.Normalized();
                if (meeting)
                {
                    // Meeting a foe's weapon: on from the wrist through the point where the two cross.
                    var through = chest.T().Of(meetAt - wrist);
                    if (through.LengthSquared() > 1e-6f)
                    {
                        var turned = want.Lerp(through.Normalized(), meets);
                        if (turned.LengthSquared() > 1e-4f) want = turned.Normalized();
                        aim = Math.Max(aim, meets);
                    }
                }
                var cp = carried - n * carried.Dot(n);
                var wp = want - n * want.Dot(n);
                float lc = cp.Length(), lw = wp.Length();
                var q = Quaternion.Identity;
                if (lc > 1e-3f && lw > 1e-3f)
                {
                    float angle = MathF.Atan2(n.Dot(cp.Cross(wp)), cp.Dot(wp)) * Mathf.SmoothStep(0.15f, 0.4f, Math.Min(lc, lw));
                    q = new Quaternion(n, angle);
                    carried = q * carried;
                }
                q = Arc(carried.Normalized(), want, n) * q;
                if (q.W < 0f) q = -q;
                if (aim < 0.999f) q = Quaternion.Identity.Slerp(q, aim);
                hand = chest.Times(M3.FromQuat(q).Times(foreIn));
            }
            turn[arm.Hand] = hand;
            joint[arm.Hand] = wrist;
            fist[side] = wrist + hand.Of(palm);
        }
        if (sk.HasArm[sk.Weapon] && sk.Arm[sk.Weapon].Hand is >= 0 and var held)
        {
            grip = at + root.Of(joint[held]);
            blade = root.Of(turn[held].Of(sk.ItemAxis[sk.Weapon]));
            hands.Held = root.Times(turn[held]);
        }
        (hands.Weapon, hands.Free, hands.Chest) = (at + root.Of(fist[sk.Weapon]), at + root.Of(fist[1 - sk.Weapon]), root.Times(chest));
        hands.Breast = at + root.Of(waist + chest.Of(sk.Breast - sk.Waist));
        hands.Waist = at + root.Of(waist);
        hands.Hips = at + root.Of((sk.Leg[0].Root + sk.Leg[1].Root) * 0.5f);
        if (sk.HasLegs)
        {
            (hands.Foot0, hands.Knee0) = (at + root.Of(foot2[0]), at + root.Of(joint[sk.Leg[0].Lower]));
            (hands.Foot1, hands.Knee1) = (at + root.Of(foot2[1]), at + root.Of(joint[sk.Leg[1].Lower]));
        }
        hands.Mouth = sk.Head >= 0 ? at + root.Of(joint[sk.Head] + turn[sk.Head].Of(sk.Snout - sk.Neck)) : hands.Breast;
        if (_gore.Open != 0) PlaceWounds(sk, in root, at, turn, joint);
        // Each part about its joint, and, for its skin, how it is turned from the part above it.
        for (int p = 0; p < parts; p++)
        {
            var m = root.Times(turn[p]);
            var o = at + root.Of(joint[p]);
            Quaternion q = Quaternion.Identity;
            int above = sk.Above[p];
            if (p == sk.Head && headOff)
            {
                // Struck off: it flies on its own, tumbling, not falling with the body.
                var neck = rig.Pivots[p];
                var (flat, ground) = (heading, pos);
                if (mounted) (flat, ground, neck.Y) = (_mount.Flat, _mount.Ground, neck.Y + _mount.Lift);
                var (up, forward, spin) = HeadFlight(headSeconds, neck.Y);
                if (Wounds) Stumps.Add((_goreOf, o, root.Of((above >= 0 ? turn[above] : turn[p]).Of(0f, 1f, 0f)), headSeconds));
                m = flat;
                m.TurnX(spin);
                m.TurnZ(spin * 0.37f);
                o = ground + flat.Of(neck.X, neck.Y + up, neck.Z + forward);
            }
            else if (above >= 0 && level.Skinned)
            {
                q = turn[p].T().Times(turn[above]).Quat();
                if (q.W < 0f) q = -q;
            }
            // What is left of a tail that was shed (DetailedUnits.Tails.cs): a stump, raw at first.
            float wash = _wash;
            var hue = team;
            if (sk.Tailed && _tail.State is { Grown: < 0.999f } stump && sk.BoneOf[p] >= RigBone.Tail1)
            {
                m = Stubbed(in m, sk.TailWay[sk.BoneOf[p] - RigBone.Tail1], stump.Grown);
                hue = Raw(team, stump.Raw);
            }
            if (_gore.Any) _stain = StainOf(sk.BoneOf[p], sk, in _gore, _goreOf);
            if (level.Skinned)
            {
                // Looking at how a model is cut (--lab=cut): each part in a colour of its own.
                bool tinted = Splay > 0f || Bend;
                WriteSkinned(level.Parts[p], in m, o, tinted ? BoneTints[(int)sk.BoneOf[p]] : hue, q, tinted);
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

    /// <summary><paramref name="perp"/>, square to <paramref name="along"/>, swung round it by <paramref name="angle"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 Swung(Vector3 perp, Vector3 along, float angle) =>
        angle == 0f ? perp : perp * MathF.Cos(angle) + along.Cross(perp) * MathF.Sin(angle);

    private static readonly Color[] BoneTints =
    {
        new(1f, 1f, 1f), new(0.6f, 0.6f, 0.65f), new(1f, 0.55f, 0.8f),
        new(0.3f, 0.85f, 0.3f), new(1f, 0.95f, 0.3f), new(1f, 0.5f, 0.15f),
        new(0.3f, 0.85f, 0.3f), new(1f, 0.95f, 0.3f), new(1f, 0.5f, 0.15f),
        new(0.3f, 0.45f, 1f), new(0.3f, 0.85f, 1f), new(0.3f, 0.45f, 1f), new(0.3f, 0.85f, 1f),
        new(0.75f, 0.5f, 1f), new(0.75f, 0.5f, 1f),
        new(0.95f, 0.5f, 0.45f), new(0.6f, 0.25f, 0.25f), new(0.5f, 0.95f, 0.8f),
        new(1f, 0.25f, 0.25f), new(1f, 0.8f, 0.2f), new(0.8f, 0.15f, 0.35f), new(1f, 0.65f, 0.35f), new(0.6f, 0f, 0.12f),
    };

    /// <summary>
    /// Adds an instance of a skinned part turned by <paramref name="m"/> with its joint at <paramref name="o"/>;
    /// <paramref name="q"/> is the turn that takes it back onto the part above it, which its skin follows as far as
    /// each corner says (see <see cref="DetailShader.SkinnedCode"/>). <paramref name="whole"/> colours all of it
    /// with <paramref name="tint"/>, not only what is in its side's colour.
    /// </summary>
    private void WriteSkinned(Batch b, in M3 m, Vector3 o, Color tint, Quaternion q, bool whole = false)
    {
        if ((b.Count + 1) * FloatsPerInstance > b.Buffer.Length)
        {
            int cap = b.Buffer.Length / FloatsPerInstance * 2;
            b.Mesh.InstanceCount = cap;
            Array.Resize(ref b.Buffer, cap * FloatsPerInstance);
        }
        int k = b.Count++ * FloatsPerInstance;
        var buf = b.Buffer;
        buf[k + 0] = m.Xx; buf[k + 1] = m.Xy; buf[k + 2] = m.Xz; buf[k + 3] = o.X;
        buf[k + 4] = m.Yx; buf[k + 5] = m.Yy; buf[k + 6] = m.Yz; buf[k + 7] = o.Y;
        buf[k + 8] = m.Zx; buf[k + 9] = m.Zy; buf[k + 10] = m.Zz; buf[k + 11] = o.Z;
        buf[k + 12] = q.X; buf[k + 13] = q.Y; buf[k + 14] = q.Z; buf[k + 15] = q.W;
        buf[k + 16] = tint.R + _stain.X; buf[k + 17] = tint.G + _stain.Y; buf[k + 18] = tint.B + _stain.Z; buf[k + 19] = whole ? DetailShader.Whole : WashAt(o.Y);
    }
}
