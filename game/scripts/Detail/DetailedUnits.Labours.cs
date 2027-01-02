using System;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// The motions of each trade (see DetailedUnits.Trades.cs), as stances a worker goes through on every stroke: how its
/// body is bent, where its hands are and which way its tool points, the stroke landing as the round begins.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>
    /// One stance at work, as if the weapon hand (the tool's) were on the +x side. The body: the chest's twist (positive
    /// drawing the tool's shoulder back), lean and roll, the head's nod and turn, the hips' lean, how deep its knees are
    /// bent and how far it is down on one knee (0..1), the hips forward (in body heights) and how far apart its feet are
    /// (in leg lengths). The hands, from the middle of its shoulders in arm lengths, with its chest: the tool's
    /// (<see cref="X"/>, <see cref="Y"/>, <see cref="Z"/>), where along the shaft that and the other hand hold it
    /// (sculpt units from the tool's own grip), how far the other is on it at all (<see cref="Grip"/>) and where it is
    /// when it is not. The tool: how far up from hanging straight down it points (a quarter turn is straight ahead, a half
    /// straight up) and out to the side, how far it is turned about its own shaft, and how far (0..1) it is aimed instead so that
    /// its head comes down on the mark (<see cref="Aim"/>) or the hand itself goes there (<see cref="Go"/>; the other
    /// hand <see cref="FreeGo"/>, to a mark of its own). The marks lie from its feet (sculpt units), over the height of
    /// what it works at.
    /// </summary>
    private struct Posture
    {
        public float Twist, Lean, Roll, Nod, Turn, Hip, Crouch, Kneel, Fore, Feet;
        public float X, Y, Z, Pitch, Yaw, Edge, Slide, Other, Grip, Aim, Go;
        public float FreeX, FreeY, FreeZ, FreeGo;
        public float MarkX, MarkY, MarkZ, HoldX, HoldY, HoldZ;
        /// <summary>How many numbers it is, and how many of them, the first, are the body's (which follows them by itself).</summary>
        public const int Count = 31, Body = 10;

        public static Posture Between(Posture a, Posture b, float t)
        {
            Span<float> from = Span(ref a), to = Span(ref b);
            for (int k = 0; k < Count; k++) from[k] += (to[k] - from[k]) * t;
            return a;
        }

        public static Span<float> Span(ref Posture s) => System.Runtime.InteropServices.MemoryMarshal.CreateSpan(ref s.Twist, Count);
    }

    /// <summary>
    /// A stance on the way through a stroke: when (0..1 of the round from one landing to the next), how it is come into (gathering
    /// speed all the way, as a blow is, or easing in and out), and how closely it is followed (a spring's radians a second).
    /// </summary>
    private readonly record struct Key(float At, Posture S, bool Blow = false, float Snap = 20f);

    private static Posture Lay(float twist = 0f, float lean = 0f, float hip = 0f, float roll = 0f, float nod = 0f, float turn = 0f, float crouch = 0f, float kneel = 0f, float fore = 0f, float feet = 0.3f,
        float x = 0f, float y = -0.6f, float z = 0.7f, float pitch = 1.57f, float yaw = 0f, float edge = 0f, float slide = 0f, float other = -6f, float grip = 1f, float aim = 0f, float go = 0f,
        float fx = -0.5f, float fy = -0.7f, float fz = 0.45f, float fgo = 0f,
        float mx = 0f, float my = 0f, float mz = 16f, float hx = -4f, float hy = 0f, float hz = 15f) => new()
    {
        Twist = twist, Lean = lean, Roll = roll, Nod = nod, Turn = turn, Hip = hip, Crouch = crouch, Kneel = kneel, Fore = fore, Feet = feet,
        X = x, Y = y, Z = z, Pitch = pitch, Yaw = yaw, Edge = edge, Slide = slide, Other = other, Grip = grip, Aim = aim, Go = go,
        FreeX = fx, FreeY = fy, FreeZ = fz, FreeGo = fgo,
        MarkX = mx, MarkY = my, MarkZ = mz, HoldX = hx, HoldY = hy, HoldZ = hz,
    };

    // ---- An axe at a tree ----------------------------------------------------------------------------------------

    // Side on to the trunk: the axe up over the shoulder, the upper hand sliding to its head, then the whole body round
    // into the cut and the hands coming together at its foot; tugged loose, and up again.
    private static readonly Key[] Chopping =
    {
        new(0f, Lay(-0.45f, 0.26f, 0.08f, nod: 0.1f, crouch: 0.10f, feet: 0.46f, x: -0.05f, y: -0.62f, z: 0.80f, pitch: 1.4f, yaw: -0.2f, edge: 0.55f, slide: 1f, other: -5.5f, aim: 1f), true, 60f),
        new(0.12f, Lay(-0.45f, 0.27f, 0.08f, nod: 0.1f, crouch: 0.12f, feet: 0.46f, x: -0.05f, y: -0.64f, z: 0.78f, pitch: 1.4f, yaw: -0.2f, edge: 0.55f, slide: 1f, other: -5.5f, aim: 1f), Snap: 40f),
        new(0.26f, Lay(-0.15f, 0.12f, 0.04f, nod: 0.05f, crouch: 0.05f, feet: 0.42f, x: 0.05f, y: -0.55f, z: 0.62f, pitch: 1.75f, yaw: -0.05f, edge: 0.4f, slide: 3f, other: -5f)),
        new(0.58f, Lay(0.70f, -0.06f, -0.02f, nod: 0f, feet: 0.36f, fore: -0.02f, x: 0.36f, y: 0.10f, z: 0.48f, pitch: 3.35f, yaw: 0.45f, edge: 0.3f, slide: 8f, other: -2f), Snap: 16f),
        new(0.76f, Lay(0.85f, -0.10f, -0.03f, nod: 0f, feet: 0.36f, fore: -0.03f, x: 0.38f, y: 0.22f, z: 0.42f, pitch: 3.65f, yaw: 0.5f, edge: 0.3f, slide: 8f, other: -2f), Snap: 16f),
    };

    // ---- A pick at rock --------------------------------------------------------------------------------------------

    // Straight up over the head, up on its toes, and down with its back in it; the point wrenched out of the rock.
    private static readonly Key[] Picking =
    {
        new(0f, Lay(-0.08f, 0.40f, 0.14f, nod: 0.12f, crouch: 0.22f, feet: 0.44f, x: 0f, y: -0.55f, z: 0.82f, pitch: 1.2f, slide: 1f, other: -6f, aim: 1f), true, 60f),
        new(0.12f, Lay(-0.06f, 0.42f, 0.14f, nod: 0.12f, crouch: 0.25f, feet: 0.44f, x: 0f, y: -0.58f, z: 0.80f, pitch: 1.2f, slide: 1f, other: -6f, aim: 1f), Snap: 40f),
        new(0.24f, Lay(0.05f, 0.30f, 0.10f, nod: 0.12f, crouch: 0.20f, feet: 0.40f, x: 0.05f, y: -0.42f, z: 0.70f, pitch: 1.65f, slide: 2f, other: -6f, aim: 0.3f), Snap: 26f),
        new(0.58f, Lay(0.25f, -0.10f, -0.04f, nod: -0.06f, feet: 0.34f, x: 0.24f, y: 0.40f, z: 0.50f, pitch: 3.15f, yaw: 0.35f, slide: 7f, other: -2.5f), Snap: 16f),
        new(0.76f, Lay(0.30f, -0.16f, -0.06f, nod: -0.1f, crouch: -0.04f, feet: 0.34f, fore: -0.02f, x: 0.32f, y: 0.50f, z: 0.38f, pitch: 3.7f, yaw: 0.6f, slide: 7f, other: -2.5f), Snap: 16f),
    };

    // ---- A spade in earth -----------------------------------------------------------------------------------------

    // Stabbed in and trodden down, the handle hauled back, the load swung up and thrown off to the side.
    private static readonly Key[] Digging =
    {
        new(0f, Lay(0.05f, 0.42f, 0.16f, nod: 0.15f, crouch: 0.20f, feet: 0.40f, x: 0.10f, y: -0.72f, z: 0.62f, pitch: 0.7f, edge: MathF.PI, slide: 2f, other: -10f, aim: 1f, my: -4f, mz: 17f), true, 50f),
        new(0.13f, Lay(0.05f, 0.46f, 0.18f, nod: 0.15f, crouch: 0.32f, feet: 0.42f, x: 0.10f, y: -0.76f, z: 0.62f, pitch: 0.7f, edge: MathF.PI, slide: 2f, other: -10f, aim: 1f, my: -9f, mz: 18f)),
        new(0.27f, Lay(0.10f, 0.44f, 0.18f, nod: 0.12f, crouch: 0.38f, feet: 0.42f, x: 0.12f, y: -0.80f, z: 0.66f, pitch: 1.3f, edge: MathF.PI, slide: 3f, other: -9f, aim: 0.5f, my: 0f, mz: 22f), Snap: 16f),
        new(0.42f, Lay(0.40f, 0.16f, 0.06f, nod: 0.12f, crouch: 0.10f, feet: 0.36f, x: 0.20f, y: -0.62f, z: 0.72f, pitch: 1.62f, yaw: 0.25f, edge: MathF.PI, slide: 4f, other: -8f), Snap: 16f),
        new(0.52f, Lay(0.55f, 0.14f, 0.04f, nod: 0.05f, crouch: 0.12f, feet: 0.36f, x: 0.25f, y: -0.62f, z: 0.66f, pitch: 1.6f, yaw: 0.35f, edge: MathF.PI, slide: 4f, other: -8f), Snap: 18f),
        new(0.64f, Lay(-0.70f, 0.08f, 0f, nod: 0f, turn: -0.3f, feet: 0.36f, x: -0.10f, y: -0.25f, z: 0.86f, pitch: 1.95f, yaw: -0.65f, edge: MathF.PI * 0.72f, slide: 3f, other: -8f), true, 40f),
        new(0.74f, Lay(-0.72f, 0.08f, 0f, nod: 0f, turn: -0.3f, feet: 0.36f, x: -0.10f, y: -0.25f, z: 0.84f, pitch: 1.9f, yaw: -0.65f, edge: MathF.PI * 0.75f, slide: 3f, other: -8f)),
        new(0.90f, Lay(0.05f, 0.18f, 0.06f, nod: 0.12f, crouch: 0.05f, feet: 0.36f, x: 0.10f, y: -0.35f, z: 0.62f, pitch: 0.95f, edge: MathF.PI, slide: 2f, other: -10f, aim: 0.6f, my: 8f, mz: 18f), Snap: 16f),
    };

    // The same, thrown on ahead: heaping a bank up, stoking a fire.
    private static readonly Key[] Heaping = With(Digging,
        (5, Lay(-0.10f, 0.26f, 0.08f, nod: 0f, feet: 0.44f, fore: 0.03f, x: 0.02f, y: -0.40f, z: 0.92f, pitch: 1.95f, edge: MathF.PI, slide: 3f, other: -8f)),
        (6, Lay(-0.10f, 0.24f, 0.08f, nod: 0f, feet: 0.44f, fore: 0.03f, x: 0.02f, y: -0.42f, z: 0.90f, pitch: 1.85f, edge: MathF.PI, slide: 3f, other: -8f)));

    private static Key[] With(Key[] keys, params (int At, Posture S)[] others)
    {
        var made = (Key[])keys.Clone();
        foreach (var (at, s) in others) made[at] = made[at] with { S = s };
        return made;
    }

    // ---- A hoe, a scythe and seed in the field ------------------------------------------------------------------

    private static readonly Key[] Hoeing =
    {
        new(0f, Lay(-0.05f, 0.36f, 0.12f, nod: 0.12f, crouch: 0.12f, feet: 0.40f, x: 0.06f, y: -0.55f, z: 0.80f, pitch: 1.0f, slide: 0f, other: -9f, aim: 1f, mz: 27f), true, 50f),
        new(0.12f, Lay(-0.05f, 0.38f, 0.12f, nod: 0.12f, crouch: 0.14f, feet: 0.40f, x: 0.06f, y: -0.58f, z: 0.78f, pitch: 1.0f, slide: 0f, other: -9f, aim: 1f, my: -1.5f, mz: 26f), Snap: 34f),
        new(0.42f, Lay(0.25f, 0.24f, 0.06f, nod: 0.12f, crouch: 0.14f, feet: 0.36f, fore: -0.02f, x: 0.16f, y: -0.62f, z: 0.56f, pitch: 0.8f, slide: 0f, other: -9f, aim: 1f, my: -1f, mz: 17f), Snap: 16f),
        new(0.72f, Lay(0.30f, 0.06f, 0f, nod: 0.08f, feet: 0.34f, x: 0.14f, y: -0.12f, z: 0.66f, pitch: 2.35f, slide: 2f, other: -7f), Snap: 16f),
        new(0.80f, Lay(0.30f, 0.05f, 0f, nod: 0.08f, feet: 0.34f, x: 0.14f, y: -0.08f, z: 0.66f, pitch: 2.45f, slide: 2f, other: -7f), Snap: 16f),
    };

    // Swung flat and wide round the body, low over the ground, and carried back.
    private static readonly Key[] Mowing =
    {
        new(0f, Lay(0f, 0.26f, 0.08f, nod: 0.1f, crouch: 0.14f, feet: 0.30f, x: 0.05f, y: -0.62f, z: 0.80f, pitch: 0.9f, edge: 1.45f, slide: 1f, other: -8f, aim: 1f, my: 3f, mz: 23f), true, 36f),
        new(0.20f, Lay(-0.80f, 0.24f, 0.08f, nod: 0.1f, turn: 0.2f, crouch: 0.14f, feet: 0.30f, x: -0.10f, y: -0.60f, z: 0.80f, pitch: 0.95f, yaw: -0.3f, edge: 1.45f, slide: 1f, other: -8f, aim: 1f, mx: -20f, my: 4f, mz: 15f), Snap: 26f),
        new(0.32f, Lay(-0.80f, 0.20f, 0.06f, nod: 0.1f, turn: 0.2f, crouch: 0.10f, feet: 0.30f, x: -0.10f, y: -0.56f, z: 0.78f, pitch: 1.05f, yaw: -0.3f, edge: 1.35f, slide: 1f, other: -8f, aim: 1f, mx: -19f, my: 8f, mz: 15f)),
        new(0.70f, Lay(0.75f, 0.18f, 0.06f, nod: 0.1f, turn: -0.2f, crouch: 0.10f, feet: 0.30f, x: 0.26f, y: -0.56f, z: 0.70f, pitch: 1.05f, yaw: 0.35f, edge: 1.35f, slide: 1f, other: -8f, aim: 1f, mx: 21f, my: 7f, mz: 14f), Snap: 14f),
        new(0.80f, Lay(0.80f, 0.22f, 0.06f, nod: 0.1f, turn: -0.2f, crouch: 0.12f, feet: 0.30f, x: 0.26f, y: -0.60f, z: 0.70f, pitch: 0.95f, yaw: 0.35f, edge: 1.45f, slide: 1f, other: -8f, aim: 1f, mx: 21f, my: 4f, mz: 14f)),
    };

    // A handful out of the pouch at its belt, cast in a wide arc; a step, and the next.
    private static readonly Key[] Sowing =
    {
        new(0f, Lay(0f, 0.06f, nod: 0.12f, feet: 0.30f, grip: 0f, x: 0.55f, y: -0.30f, z: 0.80f, fx: -0.42f, fy: -0.86f, fz: 0.36f), true, 34f),
        new(0.16f, Lay(0.60f, 0.0f, nod: 0.05f, turn: 0.5f, feet: 0.34f, grip: 0f, x: 1.02f, y: -0.16f, z: 0.16f, fx: -0.42f, fy: -0.86f, fz: 0.36f), Snap: 26f),
        new(0.30f, Lay(0.55f, 0.0f, nod: 0.05f, turn: 0.5f, feet: 0.34f, grip: 0f, x: 0.98f, y: -0.28f, z: 0.18f, fx: -0.42f, fy: -0.86f, fz: 0.36f)),
        new(0.62f, Lay(-0.35f, 0.16f, nod: 0.28f, feet: 0.28f, grip: 0f, x: -0.18f, y: -0.86f, z: 0.44f, fx: -0.40f, fy: -0.86f, fz: 0.36f), Snap: 16f),
        new(0.76f, Lay(-0.45f, 0.14f, nod: 0.24f, feet: 0.28f, grip: 0f, x: -0.24f, y: -0.80f, z: 0.44f, fx: -0.40f, fy: -0.86f, fz: 0.36f), Snap: 16f),
    };

    // ---- Berries and herbs, by hand -------------------------------------------------------------------------------

    // One hand after the other: in among the leaves, a tug, and what comes away dropped by.
    private static readonly Key[] PluckTool = Plucking(true), PluckFree = Plucking(false);

    private static Key[] Plucking(bool tool)
    {
        Posture At(float reach, float back, float twist, float lean)
        {
            var s = Lay(tool ? -twist : twist, lean, 0.10f, nod: 0.12f, crouch: 0.22f, feet: 0.36f, grip: 0f, x: 0.30f, y: -0.55f, z: 0.62f, fx: -0.30f, fy: -0.55f, fz: 0.62f, mz: 15f, hz: 15f, mx: 2f, hx: -3f);
            if (tool) (s.Go, s.X, s.Y, s.Z) = (reach, Mix(0.30f, -0.10f, back), Mix(-0.35f, -0.92f, back), Mix(0.70f, 0.55f, back));
            else (s.FreeGo, s.FreeX, s.FreeY, s.FreeZ) = (reach, Mix(-0.30f, -0.30f, back), Mix(-0.35f, -0.92f, back), Mix(0.70f, 0.55f, back));
            return s;
        }
        return new Key[]
        {
            new(0f, At(1f, 0f, 0.25f, 0.34f), Snap: 26f),
            new(0.14f, At(1f, 0f, 0.25f, 0.36f)),
            new(0.28f, At(0.2f, 0f, 0f, 0.26f), true, 34f),
            new(0.55f, At(0f, 1f, -0.15f, 0.30f)),
            new(0.70f, At(0f, 1f, -0.12f, 0.30f)),
        };
    }

    // ---- A hammer at a building ----------------------------------------------------------------------------------

    // At four heights in turn, a few blows at each (see LabourKeys): before the breast, up over the head, off to the side,
    // down on one knee. The other hand holds what is driven in.
    private static readonly Key[][] Hammering =
    {
        Driving(Lay(0f, 0.12f, 0.03f, nod: 0.05f, feet: 0.36f, mx: 1f, my: 38f, mz: 17f, hx: -4f, hy: 37f, hz: 15f), 0.05f),
        Driving(Lay(0f, -0.14f, 0f, nod: -0.34f, crouch: -0.06f, feet: 0.30f, mx: 1f, my: 56f, mz: 15f, hx: -5f, hy: 54f, hz: 13f), 0.25f),
        Driving(Lay(0.12f, 0.24f, 0.08f, nod: 0.12f, turn: 0.1f, crouch: 0.16f, feet: 0.44f, mx: 5f, my: 25f, mz: 17f, hx: 0f, hy: 25f, hz: 15f), 0f),
        Driving(Lay(0f, 0.34f, 0.12f, nod: 0.18f, kneel: 1f, feet: 0.30f, mx: 1f, my: 7f, mz: 18f, hx: -4f, hy: 7f, hz: 16f), 0f),
    };

    /// <summary>The key a rest between blows is taken with: the tool let hang, the eye run over the work.</summary>
    private static readonly Key[][] HammerRests =
    {
        Resting(Hammering[0][0].S, 0.2f), Resting(Hammering[1][0].S, -0.3f), Resting(Hammering[2][0].S, 0.3f), Resting(Hammering[3][0].S, 0f),
    };

    private static Key[] Driving(Posture hit, float up)
    {
        (hit.Grip, hit.Aim, hit.FreeGo, hit.X, hit.Y, hit.Z, hit.Slide, hit.Pitch) = (0f, 1f, 1f, 0.22f, -0.30f + up, 0.70f, 0f, 1.5f);
        var bounce = hit;
        (bounce.Aim, bounce.Pitch, bounce.Y) = (0.55f, 2.0f, hit.Y + 0.05f);
        var wound = hit;
        (wound.Aim, wound.Pitch, wound.X, wound.Y, wound.Z, wound.Twist, wound.Lean) = (0f, 3.0f + 0.3f * up, 0.42f, 0.02f + up, 0.50f, hit.Twist + 0.22f, hit.Lean - 0.05f);
        return new Key[] { new(0f, hit, true, 60f), new(0.16f, bounce, Snap: 40f), new(0.50f, wound, Snap: 24f), new(0.62f, wound, Snap: 24f) };
    }

    private static Key[] Resting(Posture at, float turn)
    {
        var rest = at;
        (rest.Aim, rest.Pitch, rest.X, rest.Y, rest.Z, rest.Turn, rest.Lean, rest.FreeGo) = (0f, 1.7f, 0.35f, -0.85f, 0.35f, turn, at.Lean * 0.5f, 0.7f);
        return new Key[] { new(0f, rest, Snap: 14f), new(0.6f, rest, Snap: 14f) };
    }

    // ---- A crowbar ------------------------------------------------------------------------------------------------

    // Its claw worked in under what is to come away, tried, and then heaved down on with the whole of its weight.
    private static readonly Key[] Prying =
    {
        new(0f, Lay(-0.10f, 0.52f, 0.20f, nod: 0.1f, crouch: 0.44f, feet: 0.50f, x: 0f, y: -0.80f, z: 0.72f, pitch: 1.2f, slide: 0f, other: -7f, aim: 1f, my: 9f, mz: 19f), true, 34f),
        new(0.14f, Lay(-0.10f, 0.52f, 0.20f, nod: 0.1f, crouch: 0.46f, feet: 0.50f, x: 0f, y: -0.82f, z: 0.72f, pitch: 1.2f, slide: 0f, other: -7f, aim: 1f, my: 11f, mz: 19f)),
        new(0.32f, Lay(0.20f, 0.20f, 0.06f, nod: 0.16f, crouch: 0.10f, feet: 0.40f, x: 0.12f, y: -0.45f, z: 0.62f, pitch: 1.3f, slide: 0f, other: -7f, aim: 0.6f, my: 12f, mz: 14f), Snap: 16f),
        new(0.50f, Lay(0.0f, 0.34f, 0.12f, nod: 0.16f, crouch: 0.14f, feet: 0.44f, x: 0.05f, y: -0.38f, z: 0.76f, pitch: 0.9f, slide: 0f, other: -7f, aim: 1f, my: 4f, mz: 19f), true, 34f),
        new(0.62f, Lay(0.0f, 0.40f, 0.14f, nod: 0.14f, crouch: 0.22f, feet: 0.46f, x: 0.04f, y: -0.50f, z: 0.76f, pitch: 0.9f, slide: 0f, other: -7f, aim: 1f, my: 5f, mz: 19f)),
        new(0.72f, Lay(0.0f, 0.36f, 0.12f, nod: 0.14f, crouch: 0.16f, feet: 0.46f, x: 0.04f, y: -0.40f, z: 0.76f, pitch: 0.9f, slide: 0f, other: -7f, aim: 1f, my: 4f, mz: 19f)),
    };

    // ---- Down on its knees -----------------------------------------------------------------------------------------

    // A brush pushed out and drawn back in both hands, a little further round each time.
    private static readonly Key[] Scrubbing =
    {
        new(0f, Lay(-0.10f, 0.62f, 0.24f, nod: 0.05f, kneel: 1f, feet: 0.30f, grip: 0f, pitch: 0f, go: 1f, fgo: 1f, mx: 3f, my: 6f, mz: 24f, hx: -2f, hy: 7f, hz: 23f), Snap: 22f),
        new(0.5f, Lay(0.12f, 0.46f, 0.16f, nod: 0.12f, kneel: 1f, feet: 0.30f, grip: 0f, pitch: 0f, go: 1f, fgo: 1f, mx: 5f, my: 6f, mz: 13f, hx: 0f, hy: 7f, hz: 12f), Snap: 22f),
    };

    // The ground sounded: tapped with a hammer, and an ear laid to it.
    private static readonly Key[] Sounding = Driving(Lay(0f, 0.36f, 0.14f, nod: 0.18f, kneel: 1f, feet: 0.30f, my: 0f, mz: 18f, hx: -6f, hy: 0f, hz: 17f), -0.12f);
    private static readonly Key[] Listening =
    {
        new(0f, Lay(-0.35f, 0.92f, 0.42f, roll: 0.10f, nod: -0.25f, turn: 1.1f, kneel: 1f, crouch: 0.2f, feet: 0.34f, grip: 0f, x: 0.55f, y: -0.55f, z: 0.55f, pitch: 1.4f, fgo: 1f, hx: -9f, hy: 0f, hz: 20f), Snap: 8f),
        new(0.5f, Lay(-0.35f, 0.95f, 0.42f, roll: 0.10f, nod: -0.25f, turn: 1.15f, kneel: 1f, crouch: 0.2f, feet: 0.34f, grip: 0f, x: 0.55f, y: -0.55f, z: 0.55f, pitch: 1.4f, fgo: 1f, hx: -9f, hy: 0f, hz: 20f), Snap: 8f),
    };

    // A sapling set: a hole made with a few stabs of the trowel, the tree lowered in, and the earth patted down round it.
    private static readonly Key[] Planting =
    {
        new(0f, Set(4f, 3f, 0.8f, false), Snap: 26f), new(0.05f, Set(4f, 9f, 1.1f, false), Snap: 26f), new(0.10f, Set(2f, 2f, 0.7f, false), Snap: 26f),
        new(0.15f, Set(4f, 9f, 1.2f, false), Snap: 26f), new(0.20f, Set(5f, 2f, 0.7f, false), Snap: 26f), new(0.28f, Set(10f, 7f, 1.5f, false)),
        new(0.44f, Set(11f, 6f, 1.4f, true), Snap: 12f), new(0.54f, Set(9f, 6f, 1.2f, true), Snap: 14f),
        new(0.60f, Set(5f, 1f, 1.1f, true), Snap: 24f), new(0.66f, Set(5f, 7f, 1.4f, true), Snap: 24f), new(0.72f, Set(4f, 1f, 1.1f, false), Snap: 24f), new(0.78f, Set(5f, 7f, 1.4f, false), Snap: 24f),
        new(0.90f, Lay(0.15f, 0.12f, 0f, nod: 0.2f, kneel: 0.9f, feet: 0.30f, grip: 0f, x: 0.40f, y: -0.80f, z: 0.45f, pitch: 1.4f, fx: -0.45f, fy: -0.75f, fz: 0.45f), Snap: 10f),
    };

    private static Posture Set(float x, float y, float pitch, bool holding) =>
        Lay(0.05f, 0.44f, 0.16f, nod: 0.14f, kneel: 1f, feet: 0.30f, grip: 0f, x: 0.25f, y: -0.60f, z: 0.80f, pitch: pitch, aim: 0.75f, go: 0.35f, mx: x, my: y, mz: 19f,
            fx: -0.40f, fy: -0.70f, fz: 0.55f, fgo: holding ? 1f : 0.35f, hx: holding ? -1f : -8f, hy: holding ? 9f : 1f, hz: 18f);

    // ---- At a bench ------------------------------------------------------------------------------------------------

    // A log across a sawhorse: long pushes and pulls, the other hand and a little of its weight on the log.
    private static readonly Key[] Sawing =
    {
        new(0f, Lay(-0.30f, 0.34f, 0.10f, nod: 0.12f, crouch: 0.08f, feet: 0.50f, fore: 0.02f, grip: 0f, x: 0.10f, y: -0.52f, z: 0.92f, pitch: 1.35f, fgo: 1f, aim: 1f, mx: 2f, my: 23f, mz: 23f, hx: -9f, hy: 28f, hz: 17f), Snap: 20f),
        new(0.45f, Lay(0.42f, 0.26f, 0.08f, nod: 0.14f, crouch: 0.10f, feet: 0.50f, fore: -0.01f, grip: 0f, x: 0.34f, y: -0.55f, z: 0.18f, pitch: 1.35f, fgo: 1f, aim: 1f, mx: 2f, my: 24.5f, mz: 23f, hx: -9f, hy: 28f, hz: 17f), Snap: 20f),
        new(0.55f, Lay(0.42f, 0.26f, 0.08f, nod: 0.14f, crouch: 0.10f, feet: 0.50f, fore: -0.01f, grip: 0f, x: 0.34f, y: -0.55f, z: 0.18f, pitch: 1.35f, fgo: 1f, aim: 1f, mx: 2f, my: 24f, mz: 23f, hx: -9f, hy: 28f, hz: 17f), Snap: 20f),
    };

    // A stone on a stump: the chisel set to it, short blows of the mallet, a breath blown over the cut now and then.
    private static readonly Key[][] Chiselling =
    {
        Driving(Lay(0.05f, 0.30f, 0.08f, nod: 0.2f, crouch: 0.08f, feet: 0.40f, mx: 2.5f, my: 35f, mz: 8f, hx: 1f, hy: 30.5f, hz: 11f), 0f),
        Driving(Lay(0.10f, 0.30f, 0.08f, roll: 0.06f, nod: 0.2f, crouch: 0.10f, feet: 0.40f, mx: 7f, my: 33f, mz: 8f, hx: 5.5f, hy: 28.5f, hz: 11f), 0f),
    };
    private static readonly Key[] Blowing =
    {
        new(0f, Lay(0f, 0.52f, 0.16f, nod: 0.1f, crouch: 0.10f, feet: 0.40f, grip: 0f, x: 0.55f, y: -0.80f, z: 0.45f, pitch: 1.5f, fx: -0.45f, fy: -0.70f, fz: 0.55f), Snap: 10f),
        new(0.6f, Lay(0f, 0.55f, 0.16f, nod: 0.1f, crouch: 0.10f, feet: 0.40f, grip: 0f, x: 0.55f, y: -0.80f, z: 0.45f, pitch: 1.5f, fx: -0.45f, fy: -0.70f, fz: 0.55f), Snap: 10f),
    };

    // ---- By the water ----------------------------------------------------------------------------------------------

    private static readonly Posture RodOut = Lay(0.10f, 0f, nod: 0.12f, feet: 0.34f, x: 0.14f, y: -0.62f, z: 0.66f, pitch: 1.95f, slide: 1f, other: -5.5f);

    // The rod held out over the water, the float watched; lifted a little now and then to feel for a bite.
    private static readonly Key[] Angling =
    {
        new(0f, RodOut, Snap: 14f),
        new(0.35f, RodOut with { Pitch = 1.9f, Y = -0.64f, Turn = 0.12f }, Snap: 8f),
        new(0.7f, RodOut with { Pitch = 2.1f, Y = -0.56f, Lean = -0.04f }, Snap: 14f),
    };
    // A bite: struck hard, the fish swung in and taken off; then the rod back over the shoulder and the line cast again.
    private static readonly Key[] LandingFish =
    {
        new(0f, RodOut, Snap: 14f),
        new(0.07f, RodOut with { Pitch = 2.85f, Y = -0.30f, Z = 0.60f, Lean = -0.20f, Hip = -0.05f, Crouch = 0.16f, Fore = -0.03f }, true, 40f),
        new(0.30f, RodOut with { Pitch = 2.75f, Y = -0.36f, Z = 0.60f, Lean = -0.14f, Hip = -0.04f, Crouch = 0.12f, Fore = -0.02f }, Snap: 12f),
        new(0.42f, RodOut with { Pitch = 2.6f, X = 0.34f, Y = -0.45f, Z = 0.50f, Grip = 0f, FreeX = 0f, FreeY = -0.20f, FreeZ = 0.86f, Lean = 0.02f, Nod = 0.2f }, Snap: 14f),
        new(0.58f, RodOut with { Pitch = 2.6f, X = 0.34f, Y = -0.45f, Z = 0.50f, Grip = 0f, FreeX = -0.35f, FreeY = -0.85f, FreeZ = 0.35f, Lean = 0.10f, Nod = 0.25f }, Snap: 14f),
        new(0.80f, RodOut with { Pitch = 3.95f, X = 0.30f, Y = 0.12f, Z = 0.30f, Twist = 0.65f, Lean = -0.12f, Feet = 0.40f }, Snap: 14f),
        new(0.86f, RodOut with { Pitch = 4.0f, X = 0.30f, Y = 0.14f, Z = 0.28f, Twist = 0.70f, Lean = -0.13f, Feet = 0.40f }, Snap: 14f),
        new(0.95f, RodOut with { Pitch = 1.75f, X = 0.05f, Y = -0.40f, Z = 0.90f, Twist = -0.25f, Lean = 0.16f, Feet = 0.44f }, true, 44f),
    };

    // ---- Before a shrine -------------------------------------------------------------------------------------------

    // Arms lifted to it, and a slow bow.
    private static readonly Key[] Praying =
    {
        new(0f, Lay(0f, 0.55f, 0.20f, nod: 0.30f, crouch: 0.10f, feet: 0.12f, grip: 0f, x: 0.55f, y: -0.55f, z: 0.62f, fx: -0.55f, fy: -0.55f, fz: 0.62f), Snap: 6f),
        new(0.18f, Lay(0f, 0.55f, 0.20f, nod: 0.30f, crouch: 0.10f, feet: 0.12f, grip: 0f, x: 0.55f, y: -0.55f, z: 0.62f, fx: -0.55f, fy: -0.55f, fz: 0.62f), Snap: 6f),
        new(0.55f, Lay(0f, -0.12f, 0f, nod: -0.32f, feet: 0.12f, grip: 0f, x: 0.60f, y: 0.62f, z: 0.42f, fx: -0.60f, fy: 0.62f, fz: 0.42f), Snap: 6f),
        new(0.75f, Lay(0f, -0.12f, 0f, nod: -0.32f, feet: 0.12f, grip: 0f, x: 0.60f, y: 0.66f, z: 0.42f, fx: -0.60f, fy: 0.66f, fz: 0.42f), Snap: 6f),
    };

    /// <summary>How many blows of a hammer come at one height, the last of them a rest.</summary>
    private const int HammerGroup = 6;

    /// <summary>
    /// Whether stroke <paramref name="stroke"/> of <paramref name="work"/> lands on anything: some are a breath taken
    /// between blows, an ear to the ground, a float watched.
    /// </summary>
    public static bool Lands(Strike work, int stroke) => work switch
    {
        Strike.Hammer => Turn(stroke, HammerGroup) != HammerGroup - 1,
        Strike.Sound => Turn(stroke, 8) < 4,
        Strike.Chisel => Turn(stroke, 9) < 7,
        Strike.Fish or Strike.Pray or Strike.Hunt => false,
        _ => true,
    };

    private static int Turn(int stroke, int of) => (stroke % of + of) % of;
    private static int Round(int stroke, int of) => (stroke - Turn(stroke, of)) / of;

    /// <summary>The stances of the stroke unit <paramref name="id"/> is on.</summary>
    private static Key[] LabourKeys(in Motion m, int id)
    {
        int n = m.Blow;
        switch (m.Style)
        {
            case Strike.Chop: return Chopping;
            case Strike.Pick: return Picking;
            case Strike.Dig: return m.Heap ? Heaping : Digging;
            case Strike.Hoe: return Hoeing;
            case Strike.Mow: return Mowing;
            case Strike.Sow: return Sowing;
            case Strike.Pluck: return Turn(n, 2) == 0 ? PluckTool : PluckFree;
            case Strike.Pry: return Prying;
            case Strike.Scrub: return Scrubbing;
            case Strike.Sound: return Turn(n, 8) < 4 ? Sounding : Listening;
            case Strike.Plant: return Planting;
            case Strike.Saw: return Sawing;
            case Strike.Chisel: return Turn(n, 9) >= 7 ? Blowing : Chiselling[Turn(Round(n, 9), 2)];
            case Strike.Fish: return Turn(n, 4) == 3 ? LandingFish : Angling;
            case Strike.Pray: return Praying;
            default:
            {
                int at = m.Low ? 3 : Turn(Round(n, HammerGroup) + id, 4);
                return Turn(n, HammerGroup) == HammerGroup - 1 ? HammerRests[at] : Hammering[at];
            }
        }
    }

    /// <summary>Whether <paramref name="style"/> is work, not fighting or a spell.</summary>
    public static bool IsLabour(Strike style) => style is Strike.Hammer or Strike.Chop or Strike.Hoe or Strike.Fish or >= Strike.Pick;

    /// <summary>The stance unit <paramref name="id"/> should be in now at the work <paramref name="m"/> says it is at, and how closely to follow it.</summary>
    private static Posture Labour(in Motion m, int id, float time, out float snap)
    {
        if (m.Style == Strike.Hunt) return Hunting(in m, id, time, out snap);
        var keys = LabourKeys(in m, id);
        float p = Math.Clamp(m.Since / Math.Max(0.1f, m.Period), 0f, 0.9999f);
        int k = keys.Length - 1;
        while (k > 0 && keys[k].At > p) k--;
        Key from = keys[k], to;
        float end;
        if (k + 1 < keys.Length) (to, end) = (keys[k + 1], keys[k + 1].At);
        else
        {
            // On into the next stroke, which may be another motion.
            var next = m;
            next.Blow++;
            (to, end) = (LabourKeys(in next, id)[0], 1f);
        }
        float t = Seg(p, from.At, end);
        // A blow gathers way; anything else eases out of one stance and into the next.
        t = to.Blow ? t * t * (0.4f + 0.6f * t) : Ease(t);
        snap = to.Snap;
        // Just landed, it is held to where it struck.
        if (from.Blow && m.Since - from.At * m.Period < 0.05f) snap = Math.Max(snap, from.Snap);
        var s = Posture.Between(from.S, to.S, t);
        // No two strokes quite alike.
        float loose = Chance(id * 31 + m.Blow, 41) - 0.5f;
        s.Twist += 0.08f * loose;
        s.MarkX += 2.2f * loose;
        if (m.Style == Strike.Scrub) (s.MarkX, s.HoldX) = (s.MarkX + 6f * MathF.Sin(m.Blow * 0.9f), s.HoldX + 6f * MathF.Sin(m.Blow * 0.9f));
        if (m.Style == Strike.Plant)
        {
            // Along a row: to its left, before it, to its right.
            float along = 9f * (Turn(m.Blow, 3) - 1);
            (s.MarkX, s.HoldX, s.Twist) = (s.MarkX + along, s.HoldX + along, s.Twist - 0.02f * along);
        }
        // The strain of it, on a bar that will not give yet.
        if (m.Style == Strike.Pry && p is > 0.55f and < 0.98f) s.Y += 0.03f * MathF.Sin(time * 34f);
        // One up to no good looks over its shoulder.
        if (m.Sly) s.Turn += 1.1f * MathF.Sin(time * 0.9f + id) * Mathf.SmoothStep(0.3f, 0.7f, Math.Abs(MathF.Sin(time * 0.9f + id)));
        return s;
    }
}
