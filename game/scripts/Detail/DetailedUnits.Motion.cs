using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// How detailed units move. Each frame a unit's <see cref="Motion"/> (what it is doing: walking, fighting, struck,
/// dying) is turned into the pose it is aiming for (<see cref="Aim"/>): an angle or an offset for every joint
/// (<see cref="Joints"/>). The pose it is drawn in (<see cref="Puppet"/>) follows that on a spring per joint
/// (<see cref="Spring"/>), so nothing ever jumps, however suddenly what the unit does changes: a blow that lands
/// while it walks, a shield knocked back, a death in the middle of a swing. The springs are a little loose, the
/// arms looser than the body and the head loosest, so a fast move overshoots and settles (the follow-through of a
/// blow, the head whipping after the body) without any of it being drawn by hand. The parts are then placed
/// (<see cref="Place"/>): the body leans, twists and rolls about the waist and carries the head and arms, which
/// turn about the neck and shoulders three ways (an arm raised, out to its side, and swept round the body), and
/// the legs step from the hips, lifted as they swing forward, the whole unit sinking as its feet spread so they
/// stay on the ground.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>What a unit is doing, for drawing it (see <see cref="Add"/>).</summary>
    public partial struct Motion
    {
        /// <summary>The walk cycle's phase (radians), and how much of a stride it takes (0 standing, 1 walking).</summary>
        public float Walk, Stride;
        /// <summary>
        /// How fast it is going over the ground (metres a second). A rigged unit (see <see cref="Skeleton"/>) steps
        /// to this rather than to <see cref="Walk"/>: its legs take the strides that speed needs, so its feet do not slide.
        /// </summary>
        public float Speed;
        /// <summary>Which way it goes, from the way it faces (radians, towards its +x side): a fighter steps aside or back with its face to its foe.</summary>
        public float Way;
        /// <summary>How its arms strike or work.</summary>
        public Strike Style;
        /// <summary>How far it is in its fighting (or working) stance rather than walking or standing (0..1, eased by the caller).</summary>
        public float Fight;
        /// <summary>
        /// Seconds since its last blow landed (large if none has), seconds until it can strike again (0 while it waits
        /// ready), and seconds from one blow to the next.
        /// </summary>
        public float Since, Until, Period;
        /// <summary>How many blows it has struck: each blow is a different stroke from the last.</summary>
        public int Blow;
        /// <summary>The blow (as counted by <see cref="Blow"/>) that is a finishing stroke, heavier than the rest; -1 for none.</summary>
        public int Finisher;
        /// <summary>How far its shield is raised against a blow from the front (0..1), and how hard a blow it just stopped knocks it back (0..1).</summary>
        public float Guard, Jolt;
        /// <summary>How hard a blow that got through rocks it (0..1), and which way it is knocked in its own frame (to its side, forward).</summary>
        public float Flinch, FlinchX, FlinchZ;
        /// <summary>How far into raising its weapon over a foe it has just cut down it is (0..1).</summary>
        public float Flourish;
        /// <summary>How far into its charge a rider running a foe down is (0..1): its lance comes down (see <c>DetailedUnits.Saddle.cs</c>).</summary>
        public float Charge;
        /// <summary>
        /// The blow (as counted by <see cref="Blow"/>, plus one; 0 for none) that is stopped before it gets through: on
        /// its foe's weapon or shield, or on the foe's own blow coming the other way. It lands on
        /// <see cref="MeetAt"/> and bounces back off it (see <c>DetailedUnits.Parry.cs</c>).
        /// </summary>
        public int Stopped;
        /// <summary>
        /// How far the thing in its weapon hand is turned to pass through <see cref="MeetAt"/> (0..1), the point where
        /// its weapon and a foe's meet (in the world, metres).
        /// </summary>
        public float Meet;
        public Vector3 MeetAt;
        /// <summary>
        /// How far its weapon hand is brought to <see cref="HandAt"/> (in the world, metres; 0..1): where it holds its
        /// weapon to ward a blow off, or where its own blow is stopped. <see cref="Ward"/>: how far it stands to ward
        /// one off (0..1), and <see cref="Knock"/> how hard the blow it stops there knocks it back (0..1).
        /// </summary>
        public float HandTo, Ward, Knock;
        public Vector3 HandAt;
        /// <summary>
        /// A flyer (the harpies): how far it is up in the air on its wings rather than standing (0..1), and how far into a
        /// dive or a strike from the air it is (0..1), wings swept back and talons thrown forward (see <c>Flap</c>).
        /// </summary>
        public float Fly, Dive;
        /// <summary>A prisoner (see <c>DetailedUnits.Captive.cs</c>): how far down on one knee it is, and how far its hands are bound behind it rather than up (0..1).</summary>
        public float Kneel, Bound;
        /// <summary>A restless shade, which does not walk but hangs in the air: how far it drifts (0..1; see <c>DetailedUnits.Dead.cs</c>).</summary>
        public float Drift;
        /// <summary>
        /// A gargoyle (see <c>DetailedUnits.Perch.cs</c>): how far it is crouched on its plinth as a statue (0..1), how far
        /// through cracking awake out of its stone it is (0..1, trembling harder as it goes), and how far through the
        /// stretch it wakes with (0..1: rising, wings flung wide, a roar, and settling).
        /// </summary>
        public float Perch, Crack, Wake;
        /// <summary>
        /// A basilisk fixing its stare (see <c>DetailedUnits.Basilisk.cs</c>): how far it has reared up to it (0..1), and how
        /// hard it holds it (0..1: its head trembling).
        /// </summary>
        public float Glare, Stare;
        /// <summary>How far through a dive out of harm it is (0..1; 0 for none): a forward roll (see <c>DetailedUnits.Dodge.cs</c>).</summary>
        public float Tumble;
        /// <summary>
        /// A boss winding up one of its telegraphed moves (the core's <c>CombatSystem.Windups</c>): which kind
        /// (<see cref="Move"/>: 0 for none, 1 round itself, 2 on a foe, 3 thrown far) and how far through winding it
        /// up it is (0..1, landing at 1); and the last one it landed (<see cref="LandedMove"/>, 0 for none) with the
        /// seconds since.
        /// </summary>
        public int Move, LandedMove;
        public float Wind, Landed;
        /// <summary>
        /// The same moves by how they look in the body of a boss on two legs (see <c>DetailedUnits.Moves.cs</c>), the
        /// seconds the one it winds up takes in all (or the one it landed took), and the seconds the one it landed
        /// leaves it standing cracked open (0 for none).
        /// </summary>
        public MoveLook Look, LandedLook;
        public float WindFor, Spent;
        /// <summary>
        /// The colour a spell or a sickness washes over it, and how strongly, as the shader takes it (see
        /// <see cref="DetailShader.Pale"/> and those after it); 0 for none.
        /// </summary>
        public float Wash;
        /// <summary>
        /// Climbing out of the ground: how far through that it is (0 for one that is not, up to 1), and whether it is a tree
        /// that wakes rather than one of the dead; and the seconds since it evolved, 0 for one that has not just now (see
        /// <c>DetailedUnits.Arrivals.cs</c>).
        /// </summary>
        public float Unearth, Evolve;
        public bool Wakes;
        /// <summary>How frightened it is: wavering, running for its life, pulling itself together (see <c>DetailedUnits.Panic.cs</c>).</summary>
        public Fright Fright;
        /// <summary>What has hold of it: a web, roots, ice or quicksand (see <c>DetailedUnits.Snares.cs</c>).</summary>
        public Snare Snare;
        /// <summary>On fire, or smoking from it (see <c>DetailedUnits.Burns.cs</c>).</summary>
        public Burn Burn;
        /// <summary>What ails it: off balance, winded, sick, cold, blinded (see <c>DetailedUnits.Ails.cs</c>).</summary>
        public Ail Ail;
        /// <summary>The blood on it, its own and others' (see <c>DetailedUnits.Gore.cs</c>).</summary>
        public Gore Gore;
        /// <summary>How badly it is hurt in a leg, in its body, in an arm and altogether, each 0 to 1: how it limps, holds itself and tires.</summary>
        public float Lame, Gut, Maimed, Weak;
        /// <summary>Inside an ooze that has swallowed it (see <c>DetailedUnits.Jelly.cs</c>).</summary>
        public JellyMotion Jelly;
        /// <summary>Dead, or asleep (<see cref="Asleep"/>): how it falls.</summary>
        public Death? Death;
        /// <summary>Not dead but knocked off its feet, as <see cref="Death"/> has it going over: how it lies there and gets up again (see <c>DetailedUnits.Downs.cs</c>).</summary>
        public Downed? Down;
        /// <summary>
        /// One of a siege engine's crew (see <c>DetailedUnits.Crew.cs</c>): where its fists are on its -x and its +x side (in
        /// the world, metres) and how far they are brought there (0..1), how far it stoops (radians), how deep it bends
        /// its knees (0..1), and how far its hips are thrown forward over its feet (metres).
        /// </summary>
        public Vector3 Held0, Held1;
        public float Hold0, Hold1, Stoop, Crouch, Shift;
        /// <summary>For a siege engine: the model of the workers who crew it, null for none; for a beast, of whoever leads it.</summary>
        public string? Crew;
        /// <summary>What a cart has in its bed or a mule on its back, how much of what it can carry that is (0..1) and in what colour (see <c>DetailedUnits.Carts.cs</c>).</summary>
        public Cargo Cargo;
        public float Load;
        public Color LoadColor;
        /// <summary>
        /// What one on two legs carries (see <c>DetailedUnits.Burdens.cs</c>), as much of it as <see cref="Load"/> says and in
        /// <see cref="LoadColor"/>; whether it lays that by for the while (it has work before it that takes both hands), and
        /// whether it is at any work at all.
        /// </summary>
        public Burden Burden;
        public bool LaidBy, AtWork;
        /// <summary>
        /// The tool its trade asks for (see <c>DetailedUnits.Trades.cs</c>), <see cref="Tool.None"/> for one with no trade in
        /// hand; how high over its feet (metres) lies what it works at, where the water is that it fishes (in the world, zero
        /// for none near), and the colour of what it digs.
        /// </summary>
        public Tool Trade;
        public float WorkY;
        public Vector3 WorkAt;
        public Color Matter;
        /// <summary>At its trade: throwing what it digs on ahead rather than aside, working low down on one knee, and looking over its shoulder.</summary>
        public bool Heap, Low, Sly;
        /// <summary>
        /// For a siege tower at a wall: how high (metres) the top its bridge goes onto is, 0 when it stands at none, and how
        /// far it is through letting the bridge down (0..1, 1 once it is down).
        /// </summary>
        public float Reach, Lower;
        /// <summary>For a battering ram: how far ahead of its middle (metres) the face of what stands in its way is, 0 when nothing near does.</summary>
        public float Room;
        /// <summary>
        /// A lizard that has shed its tail (see <c>DetailedUnits.Tails.cs</c>): how much of it has still to grow back (1 to 0; 0
        /// for one with all of its tail) and how raw the stump is (0..1).
        /// </summary>
        public float TailLost, TailRaw;
        /// <summary>A hunter's hunt: how near its game is, the time to its shot and since it (see <c>DetailedUnits.Hunting.cs</c>).</summary>
        public Hunt Hunt;
        /// <summary>With no work in hand: sitting by a fire, talking, drinking (see <c>DetailedUnits.Leisure.cs</c>).</summary>
        public Leisure Leisure;
        /// <summary>What a soldier does between blows: binding a wound, a torch in its hand, searching a ruin (see <c>DetailedUnits.Chores.cs</c>).</summary>
        public Chore Chore;
        /// <summary>Not dead but asleep where it lies, breathing (see <c>UnitRenderer.Lying</c>).</summary>
        public bool Asleep;
        /// <summary>One on its way up or down a ladder, a wall or a bank, or jumping down off one (see <c>DetailedUnits.Climb.cs</c>).</summary>
        public ClimbMotion Climb;
        /// <summary>
        /// In the water (see <c>DetailedUnits.Water.cs</c>): how high over its feet the water stands (metres, 0 on dry
        /// ground), how far it is into wading through it (0..1), and into swimming at the surface instead (0..1).
        /// </summary>
        public float Water, Wade, Swim;
        /// <summary>How much lower it is drawn than where it stands, lying low in the water (metres): one struck down there comes up from it as it dies.</summary>
        public float Sunk;
        /// <summary>For a boat that is sunk: whether a kraken drags it under, and not the water in it.</summary>
        public bool Dragged;

        /// <summary>For a ship going down: how much water there is under its bow and its stern (metres).</summary>
        public float WaterFore, WaterAft;
        /// <summary>
        /// A burrower (see <c>DetailedUnits.Maws.cs</c>): how far through digging itself in it is (0..1, 0 when it is not) and
        /// how long (seconds) that takes it in all; whether it is under the turf; how it last came up and the seconds since;
        /// and whether it lies reeling from it.
        /// </summary>
        public float Dig, DigFor, Up;
        public bool Under, Dazed;
        public Emerge Rose;
        /// <summary>
        /// One of the hive (see <c>DetailedUnits.Hive.cs</c>): the seconds since it burst up out of the ground (0 for one that
        /// has not), and how far through getting out of its shell it is (0..1, 0 when it is not).
        /// </summary>
        public float Sprung, Molt;
        /// <summary>The empty shell one has got out of: the seconds since it split (0 for one that is alive), and how much of it has crumbled (0..1).</summary>
        public float Shell, Crumbled;
        /// <summary>One that stands its ground as a tree does (see <c>DetailedUnits.Rooting.cs</c>): how far it has taken root (0..1), and how far it has settled into standing like one (0..1).</summary>
        public float Rooted, Settled;
        /// <summary>In the lab: how far off the ground it is drawn (metres).</summary>
        public float Lifted;
    }

    /// <summary>
    /// How a dead unit falls (see <see cref="Motion.Death"/>): <see cref="Seconds"/> since it was struck down, going over
    /// backwards (forwards if <see cref="Forward"/>, onto its side if <see cref="Side"/>) <see cref="Lie"/> radians in
    /// all, its head struck off and flying if <see cref="HeadOff"/>.
    /// </summary>
    public readonly record struct Death(float Seconds, bool Forward, bool Side, bool HeadOff, float Lie = 1.5f);

    /// <summary>Seconds a dead unit staggers before it goes over, and that it then takes to hit the ground.</summary>
    public const float StaggerSeconds = 0.12f, FallSeconds = 0.5f;

    /// <summary>
    /// How far over (radians) a dead unit is <paramref name="t"/> seconds after it was struck down, going
    /// <paramref name="most"/> in all: rocked by the blow, then falling ever faster, then a small bounce that dies away.
    /// </summary>
    public static float Toppled(float t, float most)
    {
        if (t <= 0f) return 0f;
        if (t < StaggerSeconds) return most * 0.05f * Mathf.SmoothStep(0f, StaggerSeconds, t);
        float u = (t - StaggerSeconds) / FallSeconds;
        if (u < 1f) return most * (0.05f + 0.95f * u * u * (0.6f + 0.4f * u));
        float after = t - StaggerSeconds - FallSeconds;
        return most * (1f - 0.07f * Mathf.Exp(-after * 7f) * Mathf.Abs(Mathf.Sin(after * 15f)));
    }

    /// <summary>
    /// Where a struck-off head is <paramref name="t"/> seconds after the blow, relative to the neck (metres, up and
    /// forward in the unit's own frame), and how far it has turned over: thrown up and back, it tumbles, lands and rolls to a stop.
    /// </summary>
    public static (float Up, float Forward, float Spin) HeadFlight(float t, float neck)
    {
        const float Up = 2.4f, Back = 1.3f, G = 9.8f;
        // It lands when it has fallen the neck's height below where it started (to the ground, give or take its size).
        float land = (Up + Mathf.Sqrt(Up * Up + 2f * G * neck * 0.85f)) / G;
        if (t < land) return (Up * t - 0.5f * G * t * t, -Back * t, -9f * t);
        float roll = t - land;
        // A small bounce, then it rolls on, slowing to a stop in about half a second.
        float bounce = 0.12f * neck * Mathf.Exp(-roll * 6f) * Mathf.Abs(Mathf.Sin(roll * 14f));
        float rolled = 0.35f * (1f - Mathf.Exp(-roll * 5f));
        return (-neck * 0.85f + bounce, -Back * land - rolled, -9f * land - rolled * 9f);
    }

    /// <summary>
    /// A pose: every joint's angle (radians) and the unit's own offset (metres). Arms and legs hang down, so a positive
    /// turn about the hip or shoulder swings one back and a negative one forward (-pi/2 level, -pi overhead); an arm's
    /// spread lifts it out to its own side and its sweep turns it round the body, towards its own side or (negative)
    /// across the chest; its reach slides it along the way the body faces (a thrust, a bowstring drawn back).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Joints
    {
        public float LegA, LegB, LegSpread, LiftA, LiftB;
        /// <summary>The body about the waist: forward, turned towards +x, tilted.</summary>
        public float Lean, Twist, Roll;
        /// <summary>The head on the body: nodding forward, turned towards +x.</summary>
        public float Nod, Turn;
        public float ArmA, SpreadA, SweepA, ReachA;
        public float ArmB, SpreadB, SweepB, ReachB;
        /// <summary>The whole unit moved in its own frame (to its side, up, forward) and turned.</summary>
        public float X, Y, Z, Yaw;
        public const int Count = 22;
        public const int Legs = 0, Body = 5, Head = 8, Arms = 10, Root = 18;
    }

    /// <summary>How tightly each group of joints follows the pose it aims for (a spring's frequency, radians a second) and how soon it settles (its damping: 1 never overshoots).</summary>
    private struct Feel
    {
        public float Legs, Body, Head, Arms, Root;
        public float LegsDamp, BodyDamp, HeadDamp, ArmsDamp, RootDamp;
        /// <summary>A rider's arms, where they are its own (0: as a person's; <see cref="Arms"/> is its mount's tail).</summary>
        public float Hands, HandsDamp;
        public static Feel Alive => new()
        {
            Legs = 42f, Body = 17f, Head = 13f, Arms = 19f, Root = 34f,
            LegsDamp = 1f, BodyDamp = 0.8f, HeadDamp = 0.62f, ArmsDamp = 0.68f, RootDamp = 1f,
        };
    }

    /// <summary>A unit as drawn: its joints and how fast each is moving, following the pose it aims for.</summary>
    private sealed class Puppet
    {
        /// <summary>Whether it was leaping out of the ground, and which heave it was at in its shell (DetailedUnits.Hive.cs).</summary>
        public bool Leaping;
        public int Heave;
        /// <summary>How far through its molt it was when it was drawn last.</summary>
        public float Molted;
        public Joints At, Vel;
        /// <summary>A centaur's upper body, which has a pose of its own (<c>DetailedUnits.Centaurs.cs</c>).</summary>
        public Puppet? Man;
        /// <summary>For a rigged unit: its pose, how fast each number of it is moving, and how far through its stride it is (radians).</summary>
        public Pose Pose, PoseVel;
        /// <summary>For one fast in the ice: the pose it was struck in, which it keeps till it is out.</summary>
        public Pose IcePose;
        public bool Iced;
        /// <summary>How far its free hand is brought to a wound of its own (0..1), and whether that is on its other arm (or on its body).</summary>
        public float Clutch;
        public bool ClutchArm;
        /// <summary>For a beast on four legs: its pose and how fast each number of it is moving.</summary>
        public BeastPose Beast, BeastVel;
        /// <summary>For a model on many legs: its pose and how fast each number of it is moving.</summary>
        public CrawlerPose Crawler, CrawlerVel;
        /// <summary>For a model on no legs: its pose and how fast each number of it is moving.</summary>
        public SerpentPose Serpent, SerpentVel;
        /// <summary>For a model that hangs in the air: its pose and how fast each number of it is moving.</summary>
        public HovererPose Hoverer, HovererVel;
        /// <summary>For a machine: how far each of its parts is through what it does, and its crew.</summary>
        public MachineState? Machine;
        /// <summary>For a ship: how its sails, its rudder and its guns are, how it rides the water, and its crew.</summary>
        public ShipState? Ship;
        /// <summary>For a rockmaw: its body on the ground, its pose and its teeth.</summary>
        public MawState? Maw;
        /// <summary>For a beast that is led: whoever leads it.</summary>
        public LeadState? Lead;
        public float Phase;
        public int Frame;
        public Rig? Rig;
        /// <summary>Where its weapon has just been (see <see cref="Streak"/>), once it has struck a blow.</summary>
        public Streak? Streak;
        /// <summary>Where the far end of the thing in its weapon hand was when it was last drawn rigged, and the frame that was.</summary>
        public Vector3 Tip;
        public int TipFrame = -10;
        /// <summary>
        /// A shooter's next arrow or bolt (see <see cref="Ready"/>): how much of it is out of the quiver (0 for none in
        /// hand), and how far it has come round from there onto the string or the stock (0..1).
        /// </summary>
        public float ShaftOut, ShaftSet;
        /// <summary>
        /// Where its weapon hand goes to ward a blow off and where its weapon meets a foe's (in the world, metres), as
        /// followed from frame to frame (see <see cref="Motion.HandAt"/>, <see cref="Motion.MeetAt"/>).
        /// </summary>
        public Vector3 HandAt, MeetAt;
        /// <summary>How far a rider has its sabre out (0 in its scabbard .. 1 in its hand, ready), and the seconds since it last had use for it.</summary>
        public float Sabre, SabreIdle;
        /// <summary>
        /// Where its weapon hand, the thing in it (the way it points) and its other fist were when it was last drawn
        /// rigged, in the world, and the frame that was.
        /// </summary>
        public Vector3 Grip, Blade, Free;
        /// <summary>Its weapon fist, whatever is in it, the front of its face and the middle of its breast, in the world.</summary>
        public Vector3 Fist, Mouth, Breast;
        /// <summary>The middle of an ox's yoke, in the world (see <c>DetailedUnits.Carts.cs</c>).</summary>
        public Vector3 Yoke;
        /// <summary>The middle of a beast's body, standing or lying, as drawn.</summary>
        public Vector3 Middle;
        /// <summary>The top of a beast's back and how that is turned, in the world, and the pack on it.</summary>
        public Vector3 Back;
        public M3 BackTurn;
        public PackState? Pack;
        /// <summary>What one on two legs carries (see <c>DetailedUnits.Burdens.cs</c>); null until it first carries anything.</summary>
        public BurdenState? Burden;
        /// <summary>The tool one at a trade has in its hand, and how it works with it (see <c>DetailedUnits.Trades.cs</c>); null until it first has one.</summary>
        public TradeState? Trade;
        /// <summary>For a beast or a crawler: how many mouths it has, the first in <see cref="Mouth"/>, the others of one with more heads, and the top of what is on its back, in the world.</summary>
        public int MouthCount;
        public Vector3 Mouth1, Mouth2, Perch;
        public int MouthsFrame = -10;
        public int HandsFrame = -10;
        /// <summary>For a boss: the move it was last drawn in (see <c>DetailedUnits.Moves.cs</c>).</summary>
        public int InMove;
        /// <summary>For one with wings on its back: how far through a beat they are (radians), and whether the last beat counted was a downstroke.</summary>
        public float WingPhase;
        public bool WingDown;
        /// <summary>For one with a tail: where that is and how it moves (see <c>DetailedUnits.Tails.cs</c>).</summary>
        public TailState? Tail;
        /// <summary>For one with a rider astride its neck: whether he was last drawn bringing his weapon down with its blow, and slumped as it died.</summary>
        public bool RiderStruck, RiderSlumped;
    }

    private readonly Dictionary<int, Puppet> _puppets = new();
    private readonly List<int> _stale = new();
    private int _frameNo;
    private float _delta;

    /// <summary>
    /// One joint a frame on: a damped spring from <paramref name="x"/> moving at <paramref name="v"/> towards
    /// <paramref name="target"/>, stepped implicitly so it is steady at any frame rate.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Spring(ref float x, ref float v, float target, float omega, float damp, float dt)
    {
        float f = 1f + 2f * dt * damp * omega, hoo = dt * omega * omega, hhoo = dt * hoo;
        float inv = 1f / (f + hhoo);
        float nx = (f * x + dt * v + hhoo * target) * inv;
        v = (v + hoo * (target - x)) * inv;
        x = nx;
    }

    private static void Follow(Puppet p, ref Joints want, in Feel feel, float dt)
    {
        var at = MemoryMarshal.CreateSpan(ref p.At.LegA, Joints.Count);
        var vel = MemoryMarshal.CreateSpan(ref p.Vel.LegA, Joints.Count);
        var to = MemoryMarshal.CreateSpan(ref want.LegA, Joints.Count);
        for (int k = 0; k < Joints.Count; k++)
        {
            float omega, damp;
            if (k < Joints.Body) (omega, damp) = (feel.Legs, feel.LegsDamp);
            else if (k < Joints.Head) (omega, damp) = (feel.Body, feel.BodyDamp);
            else if (k < Joints.Arms) (omega, damp) = (feel.Head, feel.HeadDamp);
            else if (k < Joints.Root) (omega, damp) = (feel.Arms, feel.ArmsDamp);
            else (omega, damp) = (feel.Root, feel.RootDamp);
            Spring(ref at[k], ref vel[k], to[k], omega, damp, dt);
        }
    }

    /// <summary>The wash of the unit being written (see <see cref="Motion.Wash"/>), as its instances carry it: 1 for none.</summary>
    private float _wash = 1f;

    /// <summary>Where the unit being written stands and how tall it is (metres), for stone creeping up it (see <see cref="WashAt"/>).</summary>
    private float _foot, _tall = 2.3f;

    /// <summary>
    /// The wash an instance of the unit being written carries with its origin <paramref name="oy"/> metres up: as it is,
    /// but for stone creeping up from the feet (<see cref="DetailShader.Stone"/> plus how far), which each part is told
    /// as how far above its own origin the stone's line is (eighths of 8 metres about the middle; 1 whole), since a part
    /// does not know where the feet are.
    /// </summary>
    private float WashAt(float oy)
    {
        if (_wash < DetailShader.Stone || _wash >= DetailShader.Stone + 1.5f) return _wash;
        float far = _wash - DetailShader.Stone;
        if (far >= 0.999f) return DetailShader.Stone + 1f;
        return DetailShader.Stone + Math.Clamp((_foot + far * _tall - oy) / 8f + 0.5f, 0.001f, 0.998f);
    }

    // The most units drawn in full detail in one frame with a colour washed over them, and lying asleep.
    private int _washed, _washedNow, _asleep, _asleepNow;

    /// <summary>For scripted tests: the most units drawn in one frame washed over with a colour, and lying asleep.</summary>
    public string DescribeWashed() => $"units_washed={_washed} units_lying_asleep={_asleep}";

    /// <summary>
    /// Draws one unit of <paramref name="model"/> standing at <paramref name="pos"/> (metres) facing
    /// <paramref name="yaw"/>, <paramref name="distanceSquared"/> (metres, squared) from the camera, doing
    /// <paramref name="m"/>. <paramref name="time"/> drives breathing and the like so a crowd standing still is not
    /// frozen; <paramref name="id"/> tells one unit from the next from frame to frame (its pose follows on from the
    /// last frame's) and gives each its own rhythm. Returns false if the model has no detailed version at that distance.
    /// </summary>
    public bool Add(string model, Vector3 pos, float distanceSquared, float yaw, Color team, in Motion m, float time, int id)
    {
        if (RigOf(model) is not { } rig || LevelAt(rig, distanceSquared) is not { } level) return false;
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        Drawn++;
        if (level.Near) DrawnFine++;
        _wash = m.Wash != 0f ? m.Wash : 1f;
        (_foot, _tall) = (pos.Y, rig.Beast != null ? 3f : 2.3f);
        if (m.Wash > 0f) _washed = Math.Max(_washed, ++_washedNow);
        if (m.Asleep) _asleep = Math.Max(_asleep, ++_asleepNow);
        Bloody(in m, id);
        if (rig.Skel is { } sk)
        {
            // Its own tool put away while it needs its hands for what it carries, or has another for its trade in them.
            bool full = HandsFull(sk, in m, id);
            if ((TakesTool(sk, in m, id, full) || full || LaysBy(rig, sk, in m)) && CrewModel(model) is { } empty && RigOf(empty) is { Skel: { } bareSk } bareRig && LevelAt(bareRig, distanceSquared) is { } bareLevel)
                (rig, sk, level) = (bareRig, bareSk, bareLevel);
            AddSkel(rig, sk, level, pos, yaw, team, in m, time, id);
            PlaceMs += (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            return true;
        }
        if (rig.Beast is { } beast)
        {
            // Whoever leads it is counted in with it: they are added from in here.
            double sofar = PlaceMs;
            AddBeast(rig, beast, level, pos, yaw, team, in m, time, id);
            if (m.Cargo != Cargo.None || _puppets[id].Pack != null) AddPack(_puppets[id], team, in m, distanceSquared);
            if (m.Crew != null) AddLeader(beast, _puppets[id], pos, yaw, team, in m, distanceSquared, time, id);
            PlaceMs = sofar + (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            return true;
        }
        if (rig.Crawler is { } crawler)
        {
            AddCrawler(rig, crawler, level, pos, yaw, team, in m, time, id);
            PlaceMs += (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            return true;
        }
        if (rig.Serpent is { } serpent)
        {
            AddSerpent(rig, serpent, level, pos, yaw, team, in m, time, id);
            PlaceMs += (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            return true;
        }
        if (rig.Hoverer is { } hoverer)
        {
            AddHoverer(rig, hoverer, level, pos, yaw, team, in m, time, id);
            PlaceMs += (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            return true;
        }
        if (rig.Machine is { } machine)
        {
            // Its crew are counted in with it: they are added from in here.
            double before = PlaceMs;
            AddMachine(rig, machine, level, pos, yaw, team, in m, distanceSquared, time, id);
            PlaceMs = before + (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            return true;
        }
        if (rig.Ship is { } ship)
        {
            // Its crew are counted in with it: they are added from in here.
            double before = PlaceMs;
            AddShip(rig, ship, level, pos, yaw, team, in m, distanceSquared, time, id);
            PlaceMs = before + (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            return true;
        }
        if (rig.Maw is { } maw)
        {
            AddMaw(rig, maw, level, pos, yaw, team, in m, time, id);
            PlaceMs += (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            return true;
        }
        var want = default(Joints);
        var feel = Feel.Alive;
        Aim(rig, in m, time, id, ref want, ref feel);
        if (!_puppets.TryGetValue(id, out var puppet)) _puppets[id] = puppet = new Puppet { Frame = -10 };
        if (puppet.Frame != _frameNo - 1 || puppet.Rig != rig)
        {
            // Not drawn last frame (new, or back in view): it takes up its pose as it is.
            puppet.At = want;
            puppet.Vel = default;
            puppet.Rig = rig;
        }
        else if (puppet.Frame != _frameNo) Follow(puppet, ref want, in feel, _delta);
        puppet.Frame = _frameNo;
        Place(rig, level, pos, yaw, team, in puppet.At, m.Death, m.Death == null ? m.Tumble : 0f);
        PlaceMs += (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        return true;
    }

    // ---- The pose a unit aims for ------------------------------------------------------------------------

    private static float Seg(float x, float a, float b) => Math.Clamp((x - a) / (b - a), 0f, 1f);
    private static float Ease(float t) => t * t * (3f - 2f * t);
    private static float Mix(float a, float b, float t) => a + (b - a) * t;
    /// <summary>A steady number in 0..1 for a unit, a different one for each <paramref name="salt"/>.</summary>
    private static float Chance(int id, int salt)
    {
        uint h = (uint)id * 2654435761u + (uint)salt * 40503u;
        h ^= h >> 15;
        h *= 2246822519u;
        h ^= h >> 13;
        return (h & 0xFFFF) / 65535f;
    }

    /// <summary>
    /// The upper body in a blow, as if the weapon were in the hand on the +x side (mirrored for the other): the body's
    /// twist (positive drawing the weapon's shoulder back), lean and roll, the head's nod, the weapon arm
    /// (<c>W</c>) and the free arm (<c>F</c>), how far apart the feet stand fore and aft (radians at the hips),
    /// and the whole unit forward and up (in body heights).
    /// </summary>
    private struct Stance
    {
        public float Twist, Lean, Roll, Nod;
        public float W, WSpread, WSweep, WReach;
        public float F, FSpread, FSweep, FReach;
        public float Legs, Z, Y;

        public static Stance Between(in Stance a, in Stance b, float t) => new()
        {
            Twist = Mix(a.Twist, b.Twist, t), Lean = Mix(a.Lean, b.Lean, t), Roll = Mix(a.Roll, b.Roll, t), Nod = Mix(a.Nod, b.Nod, t),
            W = Mix(a.W, b.W, t), WSpread = Mix(a.WSpread, b.WSpread, t), WSweep = Mix(a.WSweep, b.WSweep, t), WReach = Mix(a.WReach, b.WReach, t),
            F = Mix(a.F, b.F, t), FSpread = Mix(a.FSpread, b.FSpread, t), FSweep = Mix(a.FSweep, b.FSweep, t), FReach = Mix(a.FReach, b.FReach, t),
            Legs = Mix(a.Legs, b.Legs, t), Z = Mix(a.Z, b.Z, t), Y = Mix(a.Y, b.Y, t),
        };
    }

    private static Stance St(float twist, float lean, float w, float wSpread, float wSweep, float f, float fSpread, float fSweep,
        float legs = 0.24f, float z = 0f, float y = 0f, float nod = 0f, float wReach = 0f, float fReach = 0f, float roll = 0f) => new()
    {
        Twist = twist, Lean = lean, Roll = roll, Nod = nod, W = w, WSpread = wSpread, WSweep = wSweep, WReach = wReach,
        F = f, FSpread = fSpread, FSweep = fSweep, FReach = fReach, Legs = legs, Z = z, Y = y,
    };

    /// <summary>
    /// The three poses of a blow of <paramref name="style"/>: standing ready between blows, wound up for it, and as
    /// it lands. <paramref name="stroke"/> picks one of the style's strokes; a <paramref name="finisher"/> is the
    /// heavy one that ends a fight.
    /// </summary>
    private static void Blows(Strike style, int stroke, bool finisher, out Stance ready, out Stance wound, out Stance hit)
    {
        switch (style)
        {
            case Strike.Swing:
                ready = St(0.30f, 0.10f, -1.10f, 0.30f, 0.25f, -0.80f, 0.12f, -0.35f, 0.26f);
                if (finisher)
                {
                    // Both hands over the head, up on its toes, and the whole body thrown down into it.
                    wound = St(0.10f, -0.30f, -3.0f, 0.12f, 0.0f, -2.75f, 0.12f, -0.2f, 0.16f, -0.10f, 0.07f, -0.25f);
                    hit = St(-0.15f, 0.52f, -0.30f, 0.05f, -0.15f, -0.40f, 0.15f, -0.2f, 0.52f, 0.22f, 0f, 0.2f);
                }
                else switch (stroke % 3)
                {
                    case 0:
                        // A cut from the weapon's side across the body.
                        wound = St(0.80f, -0.06f, -1.60f, 0.25f, 0.95f, -0.95f, 0.30f, -0.30f, 0.28f, -0.05f);
                        hit = St(-0.65f, 0.20f, -1.30f, 0.10f, -0.70f, -0.50f, 0.55f, 0.45f, 0.40f, 0.14f);
                        break;
                    case 1:
                        // The backhand: from across the body out to the weapon's side.
                        wound = St(-0.55f, 0.02f, -1.55f, 0.08f, -0.75f, -0.70f, 0.40f, 0.30f, 0.26f, -0.03f);
                        hit = St(0.60f, 0.16f, -1.40f, 0.30f, 0.85f, -0.85f, 0.20f, -0.45f, 0.36f, 0.11f);
                        break;
                    default:
                        // Overhead, down through the middle.
                        wound = St(0.50f, -0.14f, -2.80f, 0.25f, 0.10f, -1.00f, 0.20f, -0.20f, 0.28f, -0.05f, 0.02f, -0.1f);
                        hit = St(-0.40f, 0.32f, -0.45f, 0.10f, -0.35f, -0.45f, 0.40f, 0.25f, 0.42f, 0.15f, 0f, 0.1f);
                        break;
                }
                return;
            case Strike.Thrust:
                // A spear is held upright, so its point comes down to the front as the arm swings back: drawn back and
                // levelled, then the whole body driven forward behind it.
                ready = St(0.35f, 0.10f, 0.50f, 0.12f, 0f, -0.75f, 0.10f, -0.30f, 0.28f);
                wound = St(0.70f, -0.04f, finisher ? 1.25f : 1.05f, 0.16f, 0f, -1.00f, 0.15f, -0.35f, 0.26f, finisher ? -0.12f : -0.06f, 0f, 0f, -0.5f);
                hit = St(-0.50f, finisher ? 0.40f : 0.28f, 1.40f, 0.05f, 0f, -0.40f, 0.45f, 0.30f, finisher ? 0.55f : 0.45f, finisher ? 0.24f : 0.16f, 0f, 0f, 1f);
                return;
            case Strike.Throw:
                ready = St(0.20f, 0.05f, -0.90f, 0.30f, 0.20f, -0.70f, 0.20f, -0.20f, 0.22f);
                wound = St(0.85f, -0.22f, -3.30f, 0.30f, 0.30f, -1.25f, 0.15f, -0.45f, 0.26f, -0.07f, 0.02f, -0.15f);
                hit = St(-0.70f, 0.34f, -0.55f, 0.10f, -0.50f, -0.20f, 0.50f, 0.40f, 0.44f, 0.13f, 0f, 0.1f);
                return;
            case Strike.Cast:
            case Strike.Tend: // a healer with no rig of its own tends as a caster casts
            case Strike.Conjure: // and a terrain spell is cast as any other
                ready = St(0.05f, 0.02f, -0.95f, 0.35f, 0.15f, -0.95f, 0.35f, 0.15f, 0.12f);
                if (stroke % 2 == 0)
                {
                    // Both arms flung up and wide, then thrust out together.
                    wound = St(0.0f, -0.20f, -2.75f, 0.50f, 0.20f, -2.65f, 0.50f, 0.20f, 0.10f, -0.04f, 0.045f, -0.3f);
                    hit = St(0.0f, 0.22f, -1.50f, 0.05f, -0.28f, -1.50f, 0.05f, -0.28f, 0.34f, 0.10f, 0f, 0.12f);
                }
                else
                {
                    // The staff swept up over the shoulder and brought down, the other hand flung out behind.
                    wound = St(0.60f, -0.16f, -2.90f, 0.30f, 0.30f, -1.10f, 0.40f, -0.30f, 0.14f, -0.04f, 0.03f, -0.2f);
                    hit = St(-0.45f, 0.26f, -1.25f, 0.08f, -0.40f, -0.30f, 0.75f, 0.50f, 0.36f, 0.11f, 0f, 0.1f);
                }
                return;
            case Strike.Hammer:
                // Bent over the work, the other hand steadying it.
                ready = St(0.15f, 0.30f, -1.20f, 0.20f, 0.05f, -0.90f, 0.20f, -0.35f, 0.34f, 0f, 0f, 0.25f);
                wound = St(0.35f, 0.22f, -2.20f, 0.22f, 0.10f, -0.90f, 0.20f, -0.35f, 0.34f, 0f, 0f, 0.15f);
                hit = St(-0.05f, 0.38f, -0.70f, 0.10f, -0.10f, -0.90f, 0.20f, -0.35f, 0.36f, 0.02f, 0f, 0.3f);
                return;
            case Strike.Chop:
                // Side on, the tool in both hands swung from over the shoulder down across the body.
                ready = St(0.40f, 0.12f, -1.10f, 0.20f, 0.15f, -1.05f, 0.10f, -0.55f, 0.30f);
                wound = St(0.90f, -0.12f, -2.55f, 0.30f, 0.45f, -2.30f, 0.10f, -0.75f, 0.30f, -0.04f, 0.02f, -0.1f);
                hit = St(-0.55f, 0.34f, -0.75f, 0.10f, -0.45f, -0.85f, 0.10f, -0.30f, 0.40f, 0.06f, 0f, 0.2f);
                return;
            case Strike.Hoe:
                ready = St(0.10f, 0.32f, -0.90f, 0.10f, 0f, -0.80f, 0.10f, -0.30f, 0.30f, 0f, 0f, 0.2f);
                wound = St(0.20f, 0.18f, -2.20f, 0.12f, 0.05f, -1.95f, 0.10f, -0.35f, 0.28f, -0.03f, 0.01f, 0.05f);
                hit = St(-0.10f, 0.52f, -0.15f, 0.08f, -0.05f, -0.35f, 0.10f, -0.25f, 0.38f, 0.05f, 0f, 0.3f);
                return;
            default:
                // No arms of its own: the whole body rears back and lunges (the head, if it has one, bites).
                ready = St(0f, 0.02f, 0f, 0f, 0f, 0f, 0f, 0f, 0.14f);
                wound = St(0f, finisher ? -0.26f : -0.16f, 0f, 0f, 0f, 0f, 0f, 0f, 0.14f, -0.22f, 0.04f, -0.35f);
                hit = St(0f, finisher ? 0.30f : 0.20f, 0f, 0f, 0f, 0f, 0f, 0f, 0.3f, 0.42f, 0f, 0.55f);
                return;
        }
    }

    /// <summary>A trade's motion (DetailedUnits.Trades.cs) as one of the three there are for those without the hands to take up its tool.</summary>
    private static Strike Plainly(Strike style) => style switch
    {
        Strike.Pick or Strike.Pry => Strike.Chop,
        Strike.Dig or Strike.Mow or Strike.Sow or Strike.Scrub or Strike.Plant or Strike.Pray => Strike.Hoe,
        Strike.Pluck or Strike.Sound or Strike.Saw or Strike.Chisel => Strike.Hammer,
        Strike.Hunt => Strike.Bow,
        _ => style,
    };

    /// <summary>The upper body of a unit fighting or working as <paramref name="m"/> says, now.</summary>
    private static Stance Fighting(Rig rig, in Motion m, float time, int id, ref Feel feel)
    {
        float period = Math.Max(0.3f, m.Period);
        float beat = Mathf.Sin(time * 5.2f + id * 1.7f);
        switch (Plainly(m.Style))
        {
            case Strike.Bow:
            {
                // Side on, the bow held out towards the mark: an arrow taken from over the shoulder and nocked, the
                // string drawn back and held, and let go on the shot, the hand flying back off it.
                var aim = St(-0.50f, 0.0f, -1.15f, 0.15f, -0.20f, -1.20f, 0.05f, -0.60f, 0.20f);
                var drawn = St(-0.62f, -0.07f, -1.25f, 0.15f, -0.20f, -1.42f, 0.25f, -0.15f, 0.22f, -0.02f, 0f, 0f, 0f, -1f);
                var loosed = St(-0.66f, -0.04f, -1.08f, 0.15f, -0.20f, -1.35f, 0.50f, 0.45f, 0.22f, -0.02f, 0f, 0f, 0f, -1.3f);
                var quiver = St(-0.35f, 0.02f, -1.05f, 0.15f, -0.15f, -2.85f, 0.25f, 0.25f, 0.20f, 0f, 0f, 0.08f);
                float pull = Math.Min(0.55f, 0.45f * period), take = Math.Min(0.3f, 0.25f * period);
                if (m.Since < 0.1f) { feel.Arms = 34f; return loosed; }
                if (m.Since < 0.1f + take && m.Until > pull) return Stance.Between(loosed, quiver, Ease(Seg(m.Since, 0.1f, 0.1f + take * 0.7f)));
                if (m.Until > pull) return Stance.Between(quiver, aim, Ease(Seg(m.Since, 0.1f + take, 0.1f + take * 1.8f)));
                return Stance.Between(aim, drawn, Ease(Seg(pull - m.Until, 0f, pull * 0.8f)));
            }
            case Strike.Crossbow:
            {
                // Held level to aim, the other hand under the stock; the shot kicks it up, then it is lowered and cranked.
                var aim = St(0.30f, 0.04f, -0.22f, 0.08f, -0.12f, -0.60f, 0.08f, -0.60f, 0.22f);
                var kick = St(0.36f, -0.10f, -0.62f, 0.08f, -0.12f, -0.95f, 0.08f, -0.60f, 0.22f, -0.05f);
                var load = St(0.10f, 0.30f, 0.14f, 0.10f, -0.05f, -0.55f, 0.10f, -0.50f, 0.26f, 0f, 0f, 0.3f);
                if (m.Since < 0.09f) { feel.Arms = 36f; return kick; }
                float raise = Math.Min(0.35f, 0.3f * period);
                if (m.Until <= raise) return Stance.Between(load, aim, Ease(Seg(raise - m.Until, 0f, raise * 0.8f)));
                float lower = Seg(m.Since, 0.12f, 0.12f + 0.2f * period);
                var s = Stance.Between(aim, load, Ease(lower));
                // Cranking: the free hand pumps.
                s.F += 0.45f * lower * Mathf.Sin(time * 11f + id);
                return s;
            }
            case Strike.Fish:
            {
                // The rod held out over the water in both hands, jigged up now and then.
                var hold = St(0.10f, -0.03f, -1.15f, 0.10f, -0.10f, -0.95f, 0.10f, -0.50f, 0.16f);
                var jig = St(0.14f, -0.10f, -1.60f, 0.10f, -0.10f, -1.25f, 0.10f, -0.50f, 0.16f);
                float up = m.Since < 0.25f ? Ease(Seg(m.Since, 0f, 0.1f)) * (1f - Ease(Seg(m.Since, 0.12f, 0.25f))) : 0f;
                var s = Stance.Between(hold, jig, up);
                s.W += 0.03f * beat;
                return s;
            }
        }
        float wind = Math.Min(0.44f, 0.42f * period), follow = Math.Min(0.42f, 0.42f * period);
        const float Lead = 0.06f, Hold = 0.10f;
        bool armed = rig.HasWeaponArm && m.Style != Strike.Jab;
        var style = armed ? m.Style : Strike.Jab;
        // Which stroke each blow is: three in turn, each unit starting on its own.
        int next = m.Blow + 1;
        Stance ready, wound, hit;
        if (m.Since < follow && (m.Since < Hold || m.Until > wind))
        {
            // The blow has landed: held a moment in it, then back to the ready.
            Blows(style, m.Blow + id, m.Blow == m.Finisher, out ready, out wound, out hit);
            if (m.Since < Hold)
            {
                (feel.Arms, feel.ArmsDamp, feel.Body, feel.BodyDamp, feel.Root) = (40f, 0.55f, 26f, 0.6f, 30f);
                return hit;
            }
            return Stance.Between(hit, ready, Ease(Seg(m.Since, Hold, follow)));
        }
        Blows(style, next + id, next == m.Finisher, out ready, out wound, out hit);
        // Ready: alive on its feet, the weapon moving a little.
        ready.Y += 0.008f * beat;
        ready.W += 0.04f * beat;
        ready.Lean += 0.012f * beat;
        if (m.Until <= 0f) return Stance.Between(ready, wound, 0.55f); // waiting with the blow half wound up
        if (m.Until <= Lead)
        {
            // About to land: the blow comes down as it does.
            (feel.Arms, feel.ArmsDamp, feel.Body, feel.BodyDamp, feel.Root) = (40f, 0.55f, 26f, 0.6f, 30f);
            return hit;
        }
        if (m.Until <= wind) return Stance.Between(ready, wound, Ease(Seg(wind - m.Until, 0f, (wind - Lead) * 0.85f)));
        return ready;
    }

    /// <summary>The pose <paramref name="rig"/> aims for doing <paramref name="m"/>, and how tightly it is held (see <see cref="Feel"/>).</summary>
    private static void Aim(Rig rig, in Motion m, float time, int id, ref Joints j, ref Feel feel)
    {
        float s = Math.Clamp(m.Stride, 0f, 1f);
        float sw = Mathf.Sin(m.Walk), cw = Mathf.Cos(m.Walk);
        float size = rig.Size;
        // Walking: the legs swing from the hips, each lifted as it comes forward; the arms swing against them, the
        // shoulders turning against the hips; it leans into the run and sways from foot to foot.
        j.LegA = sw * rig.LegSwing * s;
        j.LegB = -j.LegA;
        float step = 0.16f * rig.Hip * s;
        j.LiftA = step * Math.Max(0f, -cw) * Math.Max(0f, -cw);
        j.LiftB = step * Math.Max(0f, cw) * Math.Max(0f, cw);
        float arms = sw * rig.ArmSwing * s;
        j.ArmB = rig.WeaponSide == rig.LegSide ? -arms * 0.7f : arms * 0.7f;
        j.ArmA = rig.WeaponSide == rig.LegSide ? arms : -arms;
        j.SpreadA = j.SpreadB = 0.06f + 0.05f * s;
        j.Lean = 0.11f * s * rig.Lean;
        j.Twist = -rig.LegSide * 0.16f * s * sw;
        j.Roll = rig.LegSide * 0.035f * s * cw;
        j.Turn = -j.Twist * 0.7f;
        j.Nod = -j.Lean * 0.5f;
        // A model with no legs of its own bobs as it goes (one with legs sinks as they spread, see Place).
        j.Y = rig.Hip > 0f ? 0f : cw * cw * s * 1.2f * rig.Bob;
        // A beast or a rider in one piece rocks as it runs.
        if (rig.OnePiece) j.Lean = (0.03f + 0.05f * Mathf.Sin(m.Walk * 2f + 0.9f)) * s * rig.Lean;
        // Standing: breathing, shifting its weight, looking about now and then, each in its own time.
        float still = 1f - s;
        if (still > 0f)
        {
            float breath = Mathf.Sin(time * 2.1f + id * 1.3f);
            j.Y += 0.25f * rig.Bob * breath * still;
            j.Lean += 0.012f * breath * still;
            j.ArmA += 0.03f * breath * still;
            j.ArmB += 0.02f * breath * still;
            j.Roll += 0.02f * Mathf.Sin(time * 0.53f + id * 2.1f) * still;
            float look = Mathf.Sin(time * 0.37f + id * 0.9f) + 0.6f * Mathf.Sin(time * 0.83f + id * 1.9f);
            j.Turn += 0.22f * look * still * (1f - m.Fight);
        }
        if (m.Fight > 0f)
        {
            var st = Fighting(rig, in m, time, id, ref feel);
            float f = m.Fight, side = rig.WeaponSide;
            j.Twist = Mix(j.Twist, side * st.Twist, f);
            j.Lean = Mix(j.Lean, st.Lean * rig.Lean, f);
            j.Roll = Mix(j.Roll, side * st.Roll, f);
            j.Turn = Mix(j.Turn, -side * st.Twist * 0.75f, f);
            j.Nod = Mix(j.Nod, st.Nod - st.Lean * 0.4f, f);
            j.ArmB = Mix(j.ArmB, st.W, f);
            j.SpreadB = Mix(j.SpreadB, st.WSpread, f);
            j.SweepB = st.WSweep * f;
            j.ReachB = st.WReach * rig.Pull * f;
            j.ArmA = Mix(j.ArmA, st.F, f);
            j.SpreadA = Mix(j.SpreadA, st.FSpread, f);
            j.SweepA = st.FSweep * f;
            j.ReachA = st.FReach * rig.Pull * f;
            // Its feet apart, the one on the free hand's side forward (walking, the legs keep walking).
            float feet = st.Legs * f * still * (rig.LegSide == side ? 1f : -1f);
            j.LegA += feet;
            j.LegB -= feet * 0.85f;
            j.Z += st.Z * size * f;
            j.Y += st.Y * size * f;
            // A model in one piece, or with only a head to bite with, throws its head into it.
            if (!rig.HasWeaponArm) j.Nod = Mix(j.Nod, st.Nod, f);
        }
        // The shield raised in front against a blow, its shoulder turned to it; one it stops knocks it back towards
        // the body, and the body with it.
        float guard = Math.Max(m.Guard, m.Jolt);
        if (guard > 0f)
        {
            j.ArmA = Mix(j.ArmA, -1.15f + 0.65f * m.Jolt, guard);
            j.SpreadA = Mix(j.SpreadA, 0.05f, guard);
            j.SweepA = Mix(j.SweepA, -0.55f, guard);
            j.Twist += rig.WeaponSide * 0.22f * m.Guard;
            j.Lean += 0.05f * m.Guard - 0.17f * m.Jolt;
            j.Z -= 0.09f * size * m.Jolt;
            j.Nod += 0.12f * m.Jolt;
        }
        // A blow that gets through rocks it the way it is struck: the body thrown over, the arms flying out.
        if (m.Flinch > 0f)
        {
            float f = m.Flinch;
            j.Lean += 0.36f * f * m.FlinchZ;
            j.Roll -= 0.30f * f * m.FlinchX;
            j.Twist += 0.30f * f * m.FlinchX;
            j.X += 0.10f * size * f * m.FlinchX;
            j.Z += 0.10f * size * f * m.FlinchZ;
            j.SpreadA += 0.35f * f;
            j.SpreadB += 0.25f * f;
            j.ArmA -= 0.25f * f;
            (feel.Body, feel.Head, feel.HeadDamp) = (24f, 15f, 0.45f);
        }
        // Cutting down a foe: the weapon thrust up high over it, the chest out, the head thrown back.
        if (m.Flourish > 0f)
        {
            float f = m.Flourish;
            j.ArmB = Mix(j.ArmB, -2.95f + 0.1f * Mathf.Sin(time * 15f + id), f);
            j.SpreadB = Mix(j.SpreadB, 0.28f, f);
            j.SweepB = Mix(j.SweepB, 0f, f);
            j.ReachB = Mix(j.ReachB, 0f, f);
            j.ArmA = Mix(j.ArmA, -0.55f, f);
            j.SpreadA = Mix(j.SpreadA, 0.6f, f);
            j.Lean = Mix(j.Lean, -0.16f, f);
            j.Twist = Mix(j.Twist, 0f, f);
            j.Nod = Mix(j.Nod, -0.3f, f);
            j.Y += 0.03f * size * f;
        }
        if (m.Kneel > 0f || m.Bound > 0f) Captive(rig, in m, time, id, ref j, ref feel);
        if (m.Tumble > 0f && m.Death == null) Dodge(rig, in m, ref j, ref feel);
        if (m.Talons.Any) Talons(rig, in m, time, id, ref j, ref feel); // in a harpy's talons (DetailedUnits.Talons.cs)
        if (m.Death is { } death) Dying(rig, death, id, ref j, ref feel);
        if (Splay > 0f)
        {
            // Looking at how a model is cut: its limbs held out from the body.
            j.SpreadA += Splay;
            j.SpreadB += Splay;
            j.LegSpread += Splay * 0.35f;
            j.Nod -= Splay * 0.3f;
        }
    }

    /// <summary>
    /// For looking at how the models are cut into limbs (--lab=cut): every unit's arms and legs held this far out from
    /// its body (radians), and each part tinted its own colour (legs blue, arms green and yellow, the head pink).
    /// </summary>
    public static float Splay;

    private static readonly Color[] PartTints =
    {
        new(0.45f, 0.55f, 1f), new(0.3f, 0.75f, 1f), new(1f, 1f, 1f), new(1f, 0.6f, 0.85f), new(0.5f, 1f, 0.5f), new(1f, 1f, 0.4f), new(0.7f, 0.7f, 0.7f),
    };

    /// <summary>
    /// A dead unit's pose as it falls: rocked by the blow, its arms flung out; going over, it folds at the waist, a
    /// leg kicking up, its arms trailing; landed, it flops flat and its limbs fall wherever they fall, each body
    /// lying its own way. Loose all the while (see <see cref="Feel"/>), so every part lags the one that carries it.
    /// </summary>
    private static void Dying(Rig rig, Death death, int id, ref Joints j, ref Feel feel)
    {
        float t = death.Seconds;
        // Its head struck off, it stands a moment before it drops.
        if (death.HeadOff) t -= 0.22f;
        if (death.Seconds <= 0f) return;
        feel = new Feel
        {
            Legs = 13f, Body = 15f, Head = 11f, Arms = 10f, Root = 18f,
            LegsDamp = 0.5f, BodyDamp = 0.5f, HeadDamp = 0.4f, ArmsDamp = 0.42f, RootDamp = 0.8f,
        };
        float land = StaggerSeconds + FallSeconds;
        float rock = Ease(Seg(death.Seconds, 0f, 0.07f));
        float fall = Ease(Seg(t, StaggerSeconds * 0.6f, StaggerSeconds + FallSeconds * 0.5f));
        float down = Ease(Seg(t, land - 0.06f, land + 0.12f));
        float dir = death.Forward ? 1f : -1f;
        float r1 = Chance(id, 1), r2 = Chance(id, 2), r3 = Chance(id, 3), r4 = Chance(id, 4);
        float flip = r1 < 0.5f ? 1f : -1f;
        j.X = j.Z = j.Y = 0f;
        j.ReachA = j.ReachB = 0f;
        j.LiftA = j.LiftB = 0f;
        if (rig.OnePiece || death.Side)
        {
            // In one piece (or a rider with its mount): it only goes over, see Place.
            j.Lean = Mix(j.Lean, 0f, rock);
            return;
        }
        // Rocked by the blow.
        float lean = dir * 0.36f, nod = dir * 0.4f;
        float arm = -0.85f, spread = 0.75f, sweep = 0.2f;
        float legA = j.LegA * 0.5f, legB = j.LegB * 0.5f, legSpread = 0.05f;
        float twist = flip * 0.25f, roll = 0f, turn = 0f;
        float armA = arm, armB = arm, spreadA = spread, spreadB = spread;
        // Going over: folded at the waist against the fall, a leg kicking up, the arms trailing behind the body.
        if (fall > 0f)
        {
            lean = Mix(lean, death.Forward ? 0.55f : 0.5f, fall);
            nod = Mix(nod, death.Forward ? -0.3f : 0.35f, fall);
            armA = Mix(armA, death.Forward ? -1.9f : -2.1f, fall);
            armB = Mix(armB, death.Forward ? -2.2f : -1.8f, fall);
            spreadA = Mix(spreadA, 0.6f, fall);
            spreadB = Mix(spreadB, 0.7f, fall);
            float kick = death.Forward ? 0.55f : -0.75f;
            legA = Mix(legA, flip > 0f ? kick : kick * 0.2f, fall);
            legB = Mix(legB, flip > 0f ? kick * 0.2f : kick, fall);
            legSpread = Mix(legSpread, 0.16f, fall);
            twist = Mix(twist, flip * 0.12f, fall);
        }
        // Landed: flat out, the limbs wherever they fell.
        if (down > 0f)
        {
            // On its back the arms lie a little above the line of the body, on its face a little below it: on the ground either way.
            float over = death.Forward ? -3.25f : -3.0f, by = death.Forward ? 0.12f : -0.1f;
            float restA, restB, outA, outB;
            if (r2 < 0.34f) (restA, outA, restB, outB) = (by, 0.9f + 0.4f * r3, by, 0.5f + 0.5f * r4);        // both flung wide
            else if (r2 < 0.67f) (restA, outA, restB, outB) = (over, 0.25f + 0.4f * r3, by, 0.7f + 0.5f * r4); // one over its head
            else (restA, outA, restB, outB) = (by, 0.3f + 0.3f * r3, over, 0.3f + 0.5f * r4);                 // the weapon arm over its head
            lean = Mix(lean, death.Forward ? 0.03f : -0.05f, down);
            nod = Mix(nod, death.Forward ? -0.3f : -0.12f, down);
            turn = (death.Forward ? 1.1f : 0.45f) * flip * down;
            armA = Mix(armA, restA, down);
            armB = Mix(armB, restB, down);
            spreadA = Mix(spreadA, outA, down);
            spreadB = Mix(spreadB, outB, down);
            legA = Mix(legA, death.Forward ? 0.10f : -0.07f, down);
            legB = Mix(legB, death.Forward ? 0.04f : 0.03f, down);
            legSpread = Mix(legSpread, 0.18f + 0.22f * r3, down);
            twist = Mix(twist, flip * 0.1f * r4, down);
            roll = flip * 0.07f * r3 * down;
        }
        // The head off: nothing holds the arms up.
        if (death.HeadOff && t < StaggerSeconds) (armA, armB, spreadA, spreadB) = (0.1f, 0.15f, 0.25f, 0.2f);
        j.Lean = Mix(j.Lean, lean, rock);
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
        j.LegA = Mix(j.LegA, legA, rock);
        j.LegB = Mix(j.LegB, legB, rock);
        j.LegSpread = Mix(j.LegSpread, legSpread, rock);
    }

    // ---- Placing the parts -------------------------------------------------------------------------------

    /// <summary>A turn: three rows.</summary>
    private struct M3
    {
        public float Xx, Xy, Xz, Yx, Yy, Yz, Zx, Zy, Zz;

        /// <summary>A turn about the y axis (a heading).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static M3 Heading(float a)
        {
            float s = MathF.Sin(a), c = MathF.Cos(a);
            return new M3 { Xx = c, Xz = s, Yy = 1f, Zx = -s, Zz = c };
        }

        /// <summary>Then turned about its own x axis.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void TurnX(float a)
        {
            if (a == 0f) return;
            float s = MathF.Sin(a), c = MathF.Cos(a), y, z;
            y = Xy * c + Xz * s; z = Xz * c - Xy * s; Xy = y; Xz = z;
            y = Yy * c + Yz * s; z = Yz * c - Yy * s; Yy = y; Yz = z;
            y = Zy * c + Zz * s; z = Zz * c - Zy * s; Zy = y; Zz = z;
        }

        /// <summary>Then turned about its own y axis.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void TurnY(float a)
        {
            if (a == 0f) return;
            float s = MathF.Sin(a), c = MathF.Cos(a), x, z;
            x = Xx * c - Xz * s; z = Xx * s + Xz * c; Xx = x; Xz = z;
            x = Yx * c - Yz * s; z = Yx * s + Yz * c; Yx = x; Yz = z;
            x = Zx * c - Zz * s; z = Zx * s + Zz * c; Zx = x; Zz = z;
        }

        /// <summary>Then turned about its own z axis.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void TurnZ(float a)
        {
            if (a == 0f) return;
            float s = MathF.Sin(a), c = MathF.Cos(a), x, y;
            x = Xx * c + Xy * s; y = Xy * c - Xx * s; Xx = x; Xy = y;
            x = Yx * c + Yy * s; y = Yy * c - Yx * s; Yx = x; Yy = y;
            x = Zx * c + Zy * s; y = Zy * c - Zx * s; Zx = x; Zy = y;
        }

        /// <summary>Everything it turns made <paramref name="k"/> times as big.</summary>
        public void Scale(float k)
        {
            (Xx, Xy, Xz, Yx, Yy, Yz, Zx, Zy, Zz) = (Xx * k, Xy * k, Xz * k, Yx * k, Yy * k, Yz * k, Zx * k, Zy * k, Zz * k);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly Vector3 Of(float x, float y, float z) =>
            new(Xx * x + Xy * y + Xz * z, Yx * x + Yy * y + Yz * z, Zx * x + Zy * y + Zz * z);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly Vector3 Of(Vector3 v) => Of(v.X, v.Y, v.Z);

        /// <summary>No turn at all.</summary>
        public static M3 Identity => new() { Xx = 1f, Yy = 1f, Zz = 1f };

        /// <summary>The turn that takes the x, y and z axes onto <paramref name="a"/>, <paramref name="b"/> and <paramref name="c"/>.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static M3 Cols(Vector3 a, Vector3 b, Vector3 c) =>
            new() { Xx = a.X, Xy = b.X, Xz = c.X, Yx = a.Y, Yy = b.Y, Yz = c.Y, Zx = a.Z, Zy = b.Z, Zz = c.Z };

        /// <summary>This turn after <paramref name="o"/>: what <paramref name="o"/> turns, turned again by this.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly M3 Times(in M3 o) => new()
        {
            Xx = Xx * o.Xx + Xy * o.Yx + Xz * o.Zx, Xy = Xx * o.Xy + Xy * o.Yy + Xz * o.Zy, Xz = Xx * o.Xz + Xy * o.Yz + Xz * o.Zz,
            Yx = Yx * o.Xx + Yy * o.Yx + Yz * o.Zx, Yy = Yx * o.Xy + Yy * o.Yy + Yz * o.Zy, Yz = Yx * o.Xz + Yy * o.Yz + Yz * o.Zz,
            Zx = Zx * o.Xx + Zy * o.Yx + Zz * o.Zx, Zy = Zx * o.Xy + Zy * o.Yy + Zz * o.Zy, Zz = Zx * o.Xz + Zy * o.Yz + Zz * o.Zz,
        };

        /// <summary>The turn back.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly M3 T() => new() { Xx = Xx, Xy = Yx, Xz = Zx, Yx = Xy, Yy = Yy, Yz = Zy, Zx = Xz, Zy = Yz, Zz = Zz };

        /// <summary>This turn as a quaternion.</summary>
        public readonly Quaternion Quat()
        {
            float trace = Xx + Yy + Zz;
            if (trace > 0f)
            {
                float s = MathF.Sqrt(trace + 1f) * 2f;
                return new Quaternion((Zy - Yz) / s, (Xz - Zx) / s, (Yx - Xy) / s, 0.25f * s);
            }
            if (Xx > Yy && Xx > Zz)
            {
                float s = MathF.Sqrt(1f + Xx - Yy - Zz) * 2f;
                return new Quaternion(0.25f * s, (Xy + Yx) / s, (Xz + Zx) / s, (Zy - Yz) / s);
            }
            if (Yy > Zz)
            {
                float s = MathF.Sqrt(1f + Yy - Xx - Zz) * 2f;
                return new Quaternion((Xy + Yx) / s, 0.25f * s, (Yz + Zy) / s, (Xz - Zx) / s);
            }
            else
            {
                float s = MathF.Sqrt(1f + Zz - Xx - Yy) * 2f;
                return new Quaternion((Xz + Zx) / s, (Yz + Zy) / s, 0.25f * s, (Yx - Xy) / s);
            }
        }

        /// <summary>The turn of quaternion <paramref name="q"/> (a unit long).</summary>
        public static M3 FromQuat(Quaternion q)
        {
            float xx = q.X * q.X, yy = q.Y * q.Y, zz = q.Z * q.Z, xy = q.X * q.Y, xz = q.X * q.Z, yz = q.Y * q.Z;
            float wx = q.W * q.X, wy = q.W * q.Y, wz = q.W * q.Z;
            return new M3
            {
                Xx = 1f - 2f * (yy + zz), Xy = 2f * (xy - wz), Xz = 2f * (xz + wy),
                Yx = 2f * (xy + wz), Yy = 1f - 2f * (xx + zz), Yz = 2f * (yz - wx),
                Zx = 2f * (xz - wy), Zy = 2f * (yz + wx), Zz = 1f - 2f * (xx + yy),
            };
        }
    }

    /// <summary>
    /// Writes the parts of <paramref name="rig"/> in pose <paramref name="j"/> standing at <paramref name="pos"/>
    /// facing <paramref name="yaw"/>; a dead one (<paramref name="death"/>) gone over about its feet as far as it has fallen.
    /// </summary>
    private void Place(Rig rig, Level level, Vector3 pos, float yaw, Color team, in Joints j, Death? death, float tumble = 0f)
    {
        var waist = rig.Pivots[rig.Body];
        var heading = M3.Heading(yaw + j.Yaw);
        // Its feet stay on the ground: it sinks as its legs spread (a stride, a wide stance).
        float open = Math.Max(Math.Abs(j.LegA), Math.Abs(j.LegB));
        float sink = rig.Hip * (1f - MathF.Cos(Math.Min(open, 1.2f))) * 0.8f;
        var root = heading;
        var at = pos;
        float headSeconds = -1f;
        if (death is { } d && d.Seconds > 0f)
        {
            // Over about its heels (falling back), its toes (falling forward) or its side, coming to rest on its
            // back rather than half sunk into the ground.
            float body = d.HeadOff ? d.Seconds - 0.22f : d.Seconds;
            float over = Toppled(body, d.Lie);
            float foot = rig.Size * 0.12f, rest = Math.Abs(MathF.Sin(over)) * rig.Size * 0.17f;
            sink *= Math.Max(0f, 1f - over * 1.5f);
            Vector3 about;
            if (d.Side) { root.TurnZ(over); about = new Vector3(foot, 0f, 0f); }
            else if (d.Forward) { root.TurnX(over); about = new Vector3(0f, 0f, foot); }
            else { root.TurnX(-over); about = new Vector3(0f, 0f, -foot); }
            at += heading.Of(about.X, about.Y + rest, about.Z) - root.Of(about.X, about.Y, about.Z);
            if (d.HeadOff) headSeconds = d.Seconds;
        }
        else if (tumble > 0f) { Roll(tumble, rig.Size, heading, ref root, ref at); sink = 0f; }
        at += heading.Of(j.X, j.Y - sink, j.Z);
        // The body about the waist, and where the waist is.
        var chest = root;
        chest.TurnX(j.Lean);
        chest.TurnZ(j.Roll);
        chest.TurnY(j.Twist);
        var hips = at + root.Of(waist.X, waist.Y, waist.Z);
        for (int p = 0; p < rig.Roles.Length; p++)
        {
            var pivot = rig.Pivots[p];
            float side = pivot.X >= 0f ? 1f : -1f;
            M3 m;
            Vector3 joint;
            switch (rig.Roles[p])
            {
                case Role.LegA:
                case Role.LegB:
                {
                    bool a = rig.Roles[p] == Role.LegA;
                    m = root;
                    m.TurnX(a ? j.LegA : j.LegB);
                    m.TurnZ(side * j.LegSpread);
                    joint = at + root.Of(pivot.X, pivot.Y + (a ? j.LiftA : j.LiftB), pivot.Z);
                    break;
                }
                case Role.Body:
                    m = chest;
                    joint = hips;
                    break;
                case Role.Head:
                    if (headSeconds >= 0f)
                    {
                        // Struck off: it flies on its own, tumbling, not falling with the body.
                        var (up, forward, spin) = HeadFlight(headSeconds, pivot.Y);
                        m = heading;
                        m.TurnX(spin);
                        m.TurnZ(spin * 0.37f);
                        joint = pos + heading.Of(pivot.X, pivot.Y + up, pivot.Z + forward);
                        break;
                    }
                    m = chest;
                    m.TurnY(j.Turn);
                    m.TurnX(j.Nod);
                    joint = hips + chest.Of(pivot.X - waist.X, pivot.Y - waist.Y, pivot.Z - waist.Z);
                    break;
                case Role.ArmA:
                case Role.ArmB:
                {
                    bool a = rig.Roles[p] == Role.ArmA;
                    m = chest;
                    m.TurnY(side * (a ? j.SweepA : j.SweepB));
                    m.TurnX(a ? j.ArmA : j.ArmB);
                    m.TurnZ(side * (a ? j.SpreadA : j.SpreadB));
                    joint = hips + chest.Of(pivot.X - waist.X, pivot.Y - waist.Y, pivot.Z - waist.Z + (a ? j.ReachA : j.ReachB));
                    break;
                }
                default:
                    m = chest;
                    joint = hips + chest.Of(pivot.X - waist.X, pivot.Y - waist.Y, pivot.Z - waist.Z);
                    break;
            }
            // The part turns about its joint: v -> M (v - P) + J.
            var o = joint - m.Of(pivot.X, pivot.Y, pivot.Z);
            Write(level.Parts[p], m.Xx, m.Xy, m.Xz, o.X, m.Yx, m.Yy, m.Yz, o.Y, m.Zx, m.Zy, m.Zz, o.Z, team);
            if (Splay > 0f)
            {
                var batch = level.Parts[p];
                var tint = PartTints[(int)rig.Roles[p]];
                int k = (batch.Count - 1) * FloatsPerInstance;
                (batch.Buffer[k + 12], batch.Buffer[k + 13], batch.Buffer[k + 14]) = (tint.R, tint.G, tint.B);
            }
            if (level.Shadow != null)
                Write(level.Shadow[p], m.Xx, m.Xy, m.Xz, o.X, m.Yx, m.Yy, m.Yz, o.Y, m.Zx, m.Zy, m.Zz, o.Z, team);
        }
    }
}
