using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// What a boss's telegraphed move looks like in its body (the core's <c>CombatSystem.Bosses.cs</c>; see
/// <see cref="DetailedUnits.LookOf"/>).
/// </summary>
public enum MoveLook : byte
{
    None,
    /// <summary>The weapon drawn far back and swept right round it, the whole body going round with it.</summary>
    Sweep,
    /// <summary>The same with both arms out, bare handed.</summary>
    Boughs,
    /// <summary>Round twice, fast.</summary>
    Whirl,
    /// <summary>Both fists (or the weapon in both hands) high overhead and down into the ground before it.</summary>
    Slam,
    /// <summary>The same with what is in its other hand (the iron colossus's hammer).</summary>
    Hammer,
    /// <summary>Crouched, leaping, and coming down on both fists.</summary>
    Quake,
    /// <summary>A knee lifted high and the foot stamped down before it.</summary>
    Stamp,
    /// <summary>A boulder torn out of the ground, heaved overhead and thrown.</summary>
    Hurl,
    /// <summary>The point drawn far back and driven out in a long lunge.</summary>
    Thrust,
    /// <summary>The free hand driven into the ground and torn up out of it: what it calls comes up under its foes.</summary>
    Drag,
    /// <summary>The same with both hands.</summary>
    Roots,
    /// <summary>The free hand held out at a foe far off, closed on it and wrenched down.</summary>
    Grip,
    /// <summary>The weapon lifted upright and its butt driven into the ground.</summary>
    Thorns,
    /// <summary>Weapon and hand lifted to the sky, then swept down to point at its mark.</summary>
    CallDown,
    /// <summary>The chest thrown back and then out at its mark: what is in it pours out.</summary>
    Blast,
    /// <summary>A dragon's: the head drawn back and shot forward, sweeping from side to side.</summary>
    Breath,
    /// <summary>A dragon's: crouched and coiled, and round with its tail out.</summary>
    Tail,
    /// <summary>A dragon's: reared up with its head to the sky.</summary>
    FireRain,
    /// <summary>A beast's (<c>DetailedUnits.BeastMoves.cs</c>): up on its hind legs and down with all its weight.</summary>
    Trample,
    /// <summary>A beast's: its head to the ground, and heaved up and round.</summary>
    Toss,
    /// <summary>A beast's: braced under those on its back as they loose.</summary>
    Volley,
    /// <summary>A beast's: coiled, and right round with its tail out.</summary>
    Lash,
    /// <summary>A beast's: its jaws shut on a foe and its whole body wrenched over from side to side.</summary>
    Wrench,
    /// <summary>A beast's: its snout ploughed through the ground and thrown up out of it.</summary>
    Churn,
    /// <summary>All of a beast's heads drawn back and thrown in together.</summary>
    Bites,
    /// <summary>Its heads held up and apart, swelling, and thrown forward as they spit.</summary>
    Spit,
    /// <summary>A crawler's: over one arm with the other raised, and flung right round.</summary>
    Thrash,
    /// <summary>A crawler's: its head drawn back between its shoulders, and driven out behind its mandibles.</summary>
    Shear,
    /// <summary>A crawler's: reared with its head thrown back, and thrown forward as it spits.</summary>
    Spray,
}

/// <summary>
/// A boss on two legs (and the dragon, on all fours or on the wing) winding up its telegraphed moves in its body, as the
/// cave wyrm does in its own way (<c>DetailedUnits.Serpents.cs</c>), and the beasts and the brood mother in theirs
/// (<c>DetailedUnits.BeastMoves.cs</c>): the ring on the ground says where a move will land,
/// and the boss itself which one is coming. Each is wound up well before it lands and held there shaking with the strain,
/// comes down as the rules land it, and a boss cracked open after it stands bent over and heaving for breath for as long
/// as it is open. The rules are the core's; this only looks.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>Whether bosses show their moves in their bodies (--moves=off: only the ring on the ground, as before).</summary>
    public static bool Moves = true;

    /// <summary>What a boss's move <paramref name="id"/> (its id in the data) looks like; <paramref name="kind"/> as in <see cref="Motion.Move"/>, for one not known here.</summary>
    public static MoveLook LookOf(string id, int kind) => id switch
    {
        "sweep" or "reap" => MoveLook.Sweep,
        "boughs" => MoveLook.Boughs,
        "whirl" => MoveLook.Whirl,
        "slam" or "fists" or "smash" => MoveLook.Slam,
        "hammer" => MoveLook.Hammer,
        "quake" => MoveLook.Quake,
        "stamp" => MoveLook.Stamp,
        "boulder" => MoveLook.Hurl,
        "spear" => MoveLook.Thrust,
        "grasp" => MoveLook.Drag,
        "snare" => MoveLook.Roots,
        "grip" => MoveLook.Grip,
        "thorns" => MoveLook.Thorns,
        "moonfire" => MoveLook.CallDown,
        "furnace" => MoveLook.Blast,
        "breath" => MoveLook.Breath,
        "tail" => MoveLook.Tail,
        "firerain" => MoveLook.FireRain,
        "trample" => MoveLook.Trample,
        "toss" => MoveLook.Toss,
        "volley" => MoveLook.Volley,
        "lash" => MoveLook.Lash,
        "roll" => MoveLook.Wrench,
        "mud" => MoveLook.Churn,
        "bite" => MoveLook.Bites,
        "venom" => MoveLook.Spit,
        "thrash" => MoveLook.Thrash,
        "shear" => MoveLook.Shear,
        "spray" => MoveLook.Spray,
        _ => kind switch { 1 => MoveLook.Sweep, 2 => MoveLook.Slam, _ => MoveLook.Drag },
    };

    /// <summary>Seconds before a move wound up for <paramref name="wind"/> seconds lands that what it throws leaves its hands.</summary>
    public static float ThrownBefore(float wind) => Math.Min(0.5f, 0.35f * wind);

    /// <summary>How far through winding up a throw what it throws is out of the ground and in its hands.</summary>
    public const float TornUp = 0.3f;

    /// <summary>Seconds after a move has landed that a boss is still in it, and that it then takes to be itself again (or to sag, spent).</summary>
    private const float MoveHeld = 0.35f, MoveBack = 0.45f;

    /// <summary>Seconds after a move that leaves a boss cracked open for <paramref name="spent"/> seconds that its body is still taken up with it.</summary>
    public static float MoveOver(float spent) => Math.Max(MoveHeld + MoveBack, spent + 0.15f);

    /// <summary>A body in a move: a <see cref="Guard2"/> and what a blow does not need: the hips bent, a foot lifted.</summary>
    private struct Body
    {
        public Guard2 S;
        /// <summary>The hips bent forward (radians), and the front foot lifted (leg lengths).</summary>
        public float Hip, Lift;

        public static Body Between(in Body a, in Body b, float t) => new()
        {
            S = Guard2.Between(a.S, b.S, t), Hip = Mix(a.Hip, b.Hip, t), Lift = Mix(a.Lift, b.Lift, t),
        };
    }

    private static Body B(Guard2 s, float hip = 0f, float lift = 0f) => new() { S = s, Hip = hip, Lift = lift };

    /// <summary>
    /// The three poses of a move, as if the weapon were in the hand on the +x side: drawn in for it, wound up and held,
    /// and as it lands.
    /// </summary>
    private static void MovePoses(MoveLook look, out Body gather, out Body wound, out Body hit)
    {
        switch (look)
        {
            case MoveLook.Sweep:
            case MoveLook.Whirl:
                // Coiled round to its weapon's side, the weapon as far behind it as it goes, the other hand out before it.
                gather = B(G(0.35f, 0.16f, A(-1.0f, 0.2f, 0.3f, 0.8f, -2.0f, 0.4f), A(-0.9f, 0.2f, -0.3f, 0.7f), 0.45f, 0f, -0.05f));
                wound = B(G(1.05f, 0.14f, A(-1.2f, 0.3f, 1.25f, 0.96f, -1.55f, 1.9f), A(-1.35f, 0.05f, -0.55f, 0.85f), 0.62f, -0.05f, -0.11f, 0f, 0.1f), 0.1f);
                hit = B(G(-0.15f, 0.2f, A(-1.45f, 0.3f, 1.0f, 1.0f, -1.5f, 1.35f), A(-1.4f, 0.4f, 1.1f, 0.9f), 0.5f, 0f, -0.1f, 0f, -0.08f), 0.08f);
                break;
            case MoveLook.Boughs:
                gather = B(G(0.3f, 0.2f, A(-0.8f, 0.2f, 0.1f, 0.8f), A(-0.8f, 0.2f, 0f, 0.8f), 0.45f, 0f, -0.05f));
                wound = B(G(1.0f, 0.1f, A(-1.5f, 0.45f, 1.2f, 1.0f), A(-1.55f, 0.1f, -0.75f, 1.0f), 0.6f, -0.05f, -0.1f, 0f, 0.12f), 0.1f);
                hit = B(G(0f, 0.14f, A(-1.5f, 0.35f, 1.25f, 1.0f), A(-1.5f, 0.35f, 1.25f, 1.0f), 0.45f, 0f, -0.09f), 0.06f);
                break;
            case MoveLook.Slam:
                // Arms swung down and back as the knees bend, then up over the head with the whole back arched.
                gather = B(G(0f, 0.38f, A(0.25f, 0.25f, 0f, 0.8f, -1.2f), A(0.25f, 0.25f, 0f, 0.8f), 0.4f, 0f, -0.1f, -0.1f), 0.15f);
                wound = B(G(0.05f, -0.36f, A(-3.25f, 0.14f, -0.22f, 0.94f, -4.3f), A(-3.15f, 0.08f, -0.42f, 0.92f), 0.32f, -0.08f, 0.04f, -0.2f), -0.08f);
                hit = B(G(-0.05f, 0.78f, A(-1.15f, 0f, -0.2f, 1f, -1.35f), A(-1.1f, 0f, -0.38f, 1f), 0.95f, 0.26f, -0.16f, -0.1f), 0.38f);
                break;
            case MoveLook.Hammer:
                // One handed: round behind the shoulder and up, and down with the whole side of the body behind it.
                gather = B(G(0.6f, 0.2f, A(0.5f, 0.3f, 0.3f, 0.85f, -0.4f, 0.4f), A(-1.1f, 0.2f, -0.2f, 0.8f), 0.45f, -0.02f, -0.07f));
                wound = B(G(0.7f, -0.26f, A(-3.2f, 0.32f, 0.25f, 0.92f, -4.3f), A(-1.2f, 0.3f, -0.1f, 0.85f), 0.42f, -0.1f, 0.03f, -0.15f), -0.05f);
                hit = B(G(-0.6f, 0.66f, A(-1.2f, 0f, -0.25f, 1f, -1.3f), A(0.2f, 0.6f, 0.4f, 0.85f), 0.95f, 0.26f, -0.16f, -0.1f), 0.32f);
                break;
            case MoveLook.Quake:
                gather = B(G(0f, 0.5f, A(0.45f, 0.35f, 0.1f, 0.85f), A(0.45f, 0.35f, 0.1f, 0.85f), 0.1f, 0f, -0.24f, -0.25f), 0.35f);
                wound = B(G(0f, -0.28f, A(-3.1f, 0.25f, -0.1f, 0.95f), A(-3.1f, 0.25f, -0.1f, 0.95f), 0.1f, 0f, 0f, 0.1f), -0.05f);
                hit = B(G(0f, 0.85f, A(-1.0f, 0.12f, -0.05f, 1f), A(-1.0f, 0.12f, -0.05f, 1f), 0.25f, 0.05f, -0.28f, -0.15f), 0.45f);
                break;
            case MoveLook.Stamp:
                gather = B(G(0f, 0.18f, A(-0.5f, 0.45f, 0.3f, 0.85f), A(-0.5f, 0.45f, 0.3f, 0.85f), 0.2f, -0.03f, -0.05f));
                wound = B(G(0.1f, -0.2f, A(-1.7f, 0.75f, 0.9f, 0.95f), A(-1.7f, 0.75f, 0.9f, 0.95f), 0.75f, -0.1f, 0.02f, 0.2f), -0.12f, 0.8f);
                hit = B(G(-0.1f, 0.4f, A(-0.5f, 0.75f, 0.5f, 0.95f), A(-0.5f, 0.75f, 0.5f, 0.95f), 0.9f, 0.18f, -0.14f, 0.15f), 0.16f);
                break;
            case MoveLook.Hurl:
                // Bent double with both hands in the ground, then what it tears out of it up over its head.
                gather = B(G(0f, 0.72f, A(-1.0f, 0.05f, -0.18f, 0.98f), A(-1.0f, 0.05f, -0.18f, 0.98f), 0.5f, 0.02f, -0.24f, 0.05f), 0.48f);
                wound = B(G(0f, -0.3f, A(-3.05f, 0.1f, -0.2f, 0.9f), A(-3.05f, 0.1f, -0.2f, 0.9f), 0.4f, -0.08f, 0.02f, -0.1f), -0.08f);
                hit = B(G(0f, 0.5f, A(-1.75f, 0.12f, -0.12f, 1f), A(-1.75f, 0.12f, -0.12f, 1f), 0.8f, 0.2f, -0.06f, -0.15f), 0.15f);
                break;
            case MoveLook.Thrust:
                gather = B(G(0.5f, 0.12f, A(-0.2f, 0.25f, 0.05f, 0.6f, -1.7f), A(-1.1f, 0.1f, -0.3f, 0.7f), 0.45f, -0.04f, -0.06f));
                wound = B(G(1.0f, -0.02f, A(0.55f, 0.35f, 0.25f, 0.7f, -1.58f, -0.1f, 0.3f), A(-1.45f, 0.05f, -0.25f, 0.95f), 0.6f, -0.18f, -0.1f), 0.08f);
                hit = B(G(-0.65f, 0.42f, A(-1.5f, 0f, -0.15f, 1f, -1.55f), A(0.3f, 0.6f, 0.4f, 0.85f), 1.05f, 0.36f, -0.14f, -0.05f), 0.16f);
                break;
            case MoveLook.Drag:
            case MoveLook.Roots:
            {
                // Down on what it calls up, a hand (or both) in the ground to the wrist; then hauled up out of it.
                bool both = look == MoveLook.Roots;
                gather = B(G(both ? 0f : -0.1f, -0.12f, A(-1.2f, 0.4f, 0.4f, 0.8f, -2.4f), A(-2.4f, 0.3f, 0.1f, 0.9f), 0.4f, -0.04f, 0.02f, -0.1f));
                wound = B(G(both ? 0f : 0.45f, 0.74f, both ? A(-1.0f, 0.12f, 0f, 1f) : A(-0.3f, 0.65f, 0.4f, 0.85f, -0.9f, 0.8f), A(-1.0f, 0.05f, -0.1f, 1f), 0.6f, 0.06f, -0.24f, -0.15f), 0.48f);
                hit = B(G(both ? 0f : -0.35f, -0.26f, both ? A(-2.65f, 0.4f, 0.2f, 0.98f) : A(-0.5f, 0.6f, 0.5f, 0.85f, -1.6f, 0.8f), A(-2.6f, 0.35f, 0.15f, 0.98f), 0.5f, -0.05f, 0.03f, -0.25f), -0.06f);
                break;
            }
            case MoveLook.Grip:
                // Side on, the claw brought up from low behind and stretched out at its mark, shaking; then clenched and
                // wrenched down to the hip with the whole body.
                gather = B(G(-0.7f, 0.22f, A(-0.5f, 0.35f, 0.2f, 0.8f, -1.3f, 0.4f), A(0.35f, 0.45f, 0.3f, 0.9f), 0.5f, -0.05f, -0.09f), 0.1f);
                wound = B(G(0.85f, -0.12f, A(0.3f, 0.5f, 0.4f, 0.85f, -0.7f, 0.6f), A(-1.95f, 0.1f, 0.25f, 1f), 0.65f, 0.04f, -0.03f, -0.1f));
                hit = B(G(-0.55f, 0.55f, A(0.1f, 0.6f, 0.4f, 0.85f, -0.7f, 0.6f), A(-0.45f, 0.2f, -0.2f, 0.5f, float.NaN, 0f, 0.4f), 0.75f, -0.05f, -0.2f, 0.1f), 0.24f);
                break;
            case MoveLook.Thorns:
                gather = B(G(0.1f, 0.08f, A(-1.1f, 0.2f, 0.1f, 0.75f, -3.05f), A(-0.9f, 0.3f, 0f, 0.7f), 0.3f, 0f, -0.04f));
                wound = B(G(0.1f, -0.18f, A(-2.35f, 0.15f, 0f, 0.95f, -3.14f), A(-2.1f, 0.05f, -0.35f, 0.85f), 0.25f, -0.03f, 0.05f, -0.2f));
                hit = B(G(-0.1f, 0.34f, A(-1.15f, 0.1f, -0.05f, 0.85f, -3.25f), A(-0.7f, 0.95f, 0.5f, 0.95f), 0.6f, 0.08f, -0.2f, 0.1f), 0.22f);
                break;
            case MoveLook.CallDown:
                gather = B(G(0.3f, 0.12f, A(-0.6f, 0.3f, 0.3f, 0.75f, -2.4f), A(-0.6f, 0.3f, 0.2f, 0.75f), 0.35f, 0f, -0.06f, 0.1f));
                wound = B(G(0.25f, -0.26f, A(-2.95f, 0.3f, 0.1f, 0.98f, -3.2f), A(-2.6f, 0.55f, 0.35f, 0.95f), 0.35f, -0.06f, 0.05f, -0.35f), -0.06f);
                hit = B(G(-0.5f, 0.34f, A(-1.55f, 0.05f, -0.1f, 1f, -1.45f), A(-0.3f, 0.75f, 0.5f, 0.85f), 0.75f, 0.16f, -0.08f, -0.05f), 0.12f);
                break;
            default: // Blast (and what is a dragon's, for one that is not).
                gather = B(G(0f, 0.3f, A(-1.0f, 0.1f, -0.4f, 0.6f, -2.2f), A(-1.0f, 0.1f, -0.4f, 0.6f, -2.2f), 0.35f, 0f, -0.08f, 0.2f), 0.1f);
                wound = B(G(0f, -0.4f, A(-0.6f, 0.95f, 0.9f, 0.9f, -1.0f, 0.9f), A(-0.6f, 0.95f, 0.9f, 0.9f, -1.0f, 0.9f), 0.45f, -0.1f, 0.02f, -0.2f), -0.12f);
                hit = B(G(0f, 0.14f, A(0.55f, 0.75f, 0.5f, 0.92f, -0.3f, 0.7f), A(0.55f, 0.75f, 0.5f, 0.92f, -0.3f, 0.7f), 0.75f, 0.16f, -0.09f, -0.2f), 0.14f);
                break;
        }
    }

    /// <summary>
    /// A boss on two legs doing one of its moves (<see cref="Motion.Look"/> as it winds it up, <see cref="Motion.LandedLook"/>
    /// once it has landed), put over whatever else <see cref="AimSkel"/> has made of <paramref name="m"/>.
    /// </summary>
    private static void AimMove(Skel sk, Rig rig, in Motion m, float time, int id, ref Pose j, ref Pose g, ref Feel feel)
    {
        if (!Moving(in m, out var look, out float t, out float w)) return;
        bool mirrored = look == MoveLook.Hammer;
        // Something in the hand it strikes with that hangs down out of it: a stone fist is no weapon to be pointed.
        int hand = mirrored ? 1 - sk.Weapon : sk.Weapon;
        bool armed = sk.HasArm[hand] && sk.Item[hand] == Held.Rod && sk.ItemAxis[hand].Y < 0f && sk.ItemReach[hand] > 0.2f * sk.Height;
        MovePoses(look, out var gather, out var wound, out var hit);
        if (!armed)
        {
            gather.S.W = gather.S.W with { Blade = float.NaN };
            wound.S.W = wound.S.W with { Blade = float.NaN };
            hit.S.W = hit.S.W with { Blade = float.NaN };
        }
        // When the strike starts down, before it lands: what is thrown or poured out has to get there first.
        float lead = look switch
        {
            MoveLook.Hurl => ThrownBefore(m.WindFor) + 0.07f,
            MoveLook.Blast => 0.34f,
            MoveLook.CallDown => 0.22f,
            MoveLook.Quake => 0.07f,
            MoveLook.Drag or MoveLook.Roots => 0.13f,
            _ => 0.1f,
        };
        Body now;
        float f = 1f;
        if (t < -lead)
        {
            // Drawn in, wound up, and held there: that is the warning. It shakes with the strain of it, more as it comes.
            float strain = Seg(w, 0.55f, 1f);
            float draw = look switch
            {
                MoveLook.Hurl => Ease(Seg(w, TornUp, TornUp + 0.28f)),
                MoveLook.Quake => t < -LeapSeconds ? 0f : 1f,
                MoveLook.Drag or MoveLook.Roots => Ease(Seg(w, 0.18f, 0.42f)),
                _ => Ease(Seg(w, 0.22f, 0.6f)),
            };
            now = Body.Between(gather, wound, draw);
            float shake = MathF.Sin(time * 37f + id) * 0.035f * strain;
            now.S.W = now.S.W with { Pitch = now.S.W.Pitch + shake };
            now.S.F = now.S.F with { Pitch = now.S.F.Pitch - shake * 0.8f };
            now.S.Lean += shake * 0.5f - 0.05f * strain;
            // Heavy: nothing of it is quick until it comes down.
            (feel.Arms, feel.ArmsDamp, feel.Body, feel.BodyDamp, feel.Head, feel.HeadDamp, feel.Root, feel.Legs) = (12f, 0.8f, 10f, 0.85f, 9f, 0.8f, 11f, 16f);
            if (look == MoveLook.Quake && t >= -LeapSeconds) (feel.Arms, feel.Body, feel.Root) = (24f, 18f, 24f);
        }
        else if (t < MoveHeld)
        {
            now = hit;
            (feel.Arms, feel.ArmsDamp, feel.Body, feel.BodyDamp, feel.Head, feel.Root, feel.Legs) = (32f, 0.62f, 24f, 0.66f, 16f, 26f, 30f);
            if (look is MoveLook.Drag or MoveLook.Roots) (feel.Arms, feel.Body) = (22f, 17f);
            // What pours out of it shakes it.
            if (look == MoveLook.Blast) now.S.Lean += MathF.Sin(time * 47f + id) * 0.03f;
        }
        else
        {
            // Spent, for as long as it is cracked open: bent over, its arms hanging, heaving for breath; then up again.
            float sag = Ease(Seg(t, MoveHeld, MoveHeld + 0.4f));
            float rise = m.Spent > 0.6f ? Seg(t, m.Spent - 0.35f, m.Spent + 0.15f) : Seg(t, MoveHeld, MoveHeld + MoveBack);
            f = 1f - Ease(rise);
            float heave = MathF.Sin(time * 5.2f + id);
            var spent = B(G(0.16f, 0.62f + 0.07f * heave, A(-0.75f, 0.16f, 0.02f, 0.97f, armed ? -0.85f : float.NaN, 0.1f), A(-0.8f, 0.12f, -0.1f, 0.95f),
                0.75f, 0.02f, -0.2f + 0.014f * heave, 0.36f + 0.05f * heave, 0.07f * MathF.Sin(time * 1.3f + id)), 0.32f);
            now = m.Spent > 0.6f ? Body.Between(hit, spent, sag) : hit;
            (feel.Arms, feel.ArmsDamp, feel.Body, feel.BodyDamp, feel.Head, feel.HeadDamp, feel.Root, feel.Legs) = (9f, 0.7f, 8f, 0.8f, 8f, 0.7f, 10f, 14f);
        }
        if (f <= 0f) return;
        Stand(sk, rig, in now, f * (1f - Math.Clamp(m.Stride, 0f, 1f) * (t >= MoveHeld ? 1f : 0f)), mirrored, ref j);
        Whirled(sk, look, t, f, ref g);
        if (look == MoveLook.Quake && t is > -LeapSeconds and < 0f)
        {
            // Up off the ground with both feet under it, and down again as it lands.
            float u = 1f + t / LeapSeconds;
            float up = 4f * u * (1f - u);
            g.Y += LeapHigh * rig.Size * up;
            g.FootAY += LeapHigh * rig.Size * up + 0.22f * sk.LegLength * up;
            g.FootBY += LeapHigh * rig.Size * up + 0.1f * sk.LegLength * up;
        }
    }

    /// <summary>Seconds a leap takes (see <see cref="MoveLook.Quake"/>), and how high it goes (body heights).</summary>
    private const float LeapSeconds = 0.5f, LeapHigh = 0.3f;

    /// <summary>
    /// The move <paramref name="m"/> is in now, if any: how it looks, the seconds since it landed (negative before that)
    /// and how far through winding it up it is (0..1).
    /// </summary>
    private static bool Moving(in Motion m, out MoveLook look, out float t, out float wind)
    {
        (look, t, wind) = (MoveLook.None, 0f, 1f);
        if (m.Death != null || !Moves) return false;
        // One wound up on the heels of the last: that one's blow is seen through first.
        bool still = m.LandedLook != MoveLook.None && m.Landed < MoveHeld && m.Wind < 0.5f;
        if (m.Look != MoveLook.None && m.Wind > 0f && !still)
        {
            (look, t, wind) = (m.Look, -(1f - Math.Clamp(m.Wind, 0f, 1f)) * m.WindFor, m.Wind);
            return true;
        }
        if (m.LandedLook == MoveLook.None || m.Landed >= MoveOver(m.Spent)) return false;
        (look, t) = (m.LandedLook, m.Landed);
        return true;
    }

    /// <summary>Counts the move <paramref name="puppet"/> is drawn in, once as it starts it and once more as it lands it (see <see cref="DescribeMoves"/>).</summary>
    private void CountMove(Puppet puppet, in Motion m)
    {
        if (!Moving(in m, out var look, out float t, out _)) { puppet.InMove = 0; return; }
        int now = (int)look * 2 + (t < 0f ? 0 : 1);
        if (now + 1 == puppet.InMove) return;
        puppet.InMove = now + 1;
        if (t < 0f) _movesWound[(int)look]++;
        else _movesLanded[(int)look]++;
    }

    private readonly int[] _movesWound = new int[Enum.GetValues<MoveLook>().Length], _movesLanded = new int[Enum.GetValues<MoveLook>().Length];

    /// <summary>
    /// For scripted tests: the moves bosses (all but the wyrm, which counts its own) have been drawn winding up (<c>moves_wound</c>)
    /// and landing (<c>moves_landed</c>), each as NAME:COUNT by how it looks.
    /// </summary>
    public string DescribeMoves()
    {
        static string Of(int[] n)
        {
            var said = new List<string>();
            for (int k = 1; k < n.Length; k++)
                if (n[k] > 0) said.Add($"{((MoveLook)k).ToString().ToLowerInvariant()}:{n[k]}");
            return said.Count > 0 ? string.Join(",", said) : "none";
        }
        return $"moves_wound={Of(_movesWound)} moves_landed={Of(_movesLanded)}";
    }

    /// <summary>
    /// The turn of a move that goes right round: starting as the strike does and carried on past the blow by its own
    /// weight, the way that unwinds its body; whole turns, so it ends facing as it did. Its feet step round under it.
    /// </summary>
    private static void Whirled(Skel sk, MoveLook look, float t, float f, ref Pose g)
    {
        (float from, float to, int turns) = look switch
        {
            MoveLook.Sweep or MoveLook.Boughs => (-0.2f, 0.36f, 1),
            MoveLook.Whirl => (-0.3f, 0.5f, 2),
            MoveLook.Tail => (-0.22f, 0.4f, 1),
            _ => (0f, 0f, 0),
        };
        if (turns == 0 || t <= from || t >= to) return;
        float u = Seg(t, from, to);
        // Fast into it and slowing out of it.
        float gone = 1f - MathF.Pow(1f - u, 1.7f);
        gone = Mix(gone, Ease(u), 0.35f);
        g.Yaw -= SideOf(sk.Weapon) * MathF.Tau * turns * gone * f;
        float step = MathF.Sin(MathF.Tau * turns * u);
        g.FootAY += Math.Max(0f, step) * 0.16f * sk.LegLength;
        g.FootBY += Math.Max(0f, -step) * 0.16f * sk.LegLength;
    }

    /// <summary>
    /// Pose <paramref name="j"/> brought to <paramref name="b"/> as far as <paramref name="f"/>; <paramref name="mirrored"/>,
    /// the other way round, with what is in its free hand.
    /// </summary>
    private static void Stand(Skel sk, Rig rig, in Body b, float f, bool mirrored, ref Pose j)
    {
        if (f <= 0f) return;
        float leg = sk.LegLength, size = rig.Size;
        float side = SideOf(sk.Weapon) * (mirrored ? -1f : 1f);
        ref readonly var st = ref b.S;
        j.Twist = Mix(j.Twist, side * st.Twist, f);
        j.Lean = Mix(j.Lean, st.Lean * rig.Lean, f);
        j.Roll = Mix(j.Roll, side * st.Roll, f);
        j.HipLean = Mix(j.HipLean, b.Hip * rig.Lean, f);
        j.HipTwist = Mix(j.HipTwist, side * st.Twist * 0.3f, f);
        j.HipRoll = Mix(j.HipRoll, 0f, f);
        // Its eyes on the foe however far its body turns and bends.
        j.Turn = Mix(j.Turn, Math.Clamp(-side * st.Twist * 1.1f, -1f, 1f), f);
        j.Nod = Mix(j.Nod, st.Nod - (st.Lean + b.Hip) * 0.45f, f);
        j.Tilt = Mix(j.Tilt, 0f, f);
        SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, mirrored ? st.F : st.W, f);
        SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, mirrored ? st.W : st.F, f);
        // The foot across from the striking hand forward, both a little wide of the hips.
        float feet = st.Feet * leg, wide = 0.12f * leg;
        bool leadFront = (sk.Lead == sk.Weapon) == mirrored;
        j.FootAZ = Mix(j.FootAZ, leadFront ? feet * 0.55f : -feet * 0.45f, f);
        j.FootBZ = Mix(j.FootBZ, leadFront ? -feet * 0.45f : feet * 0.55f, f);
        j.FootAX = Mix(j.FootAX, wide, f);
        j.FootBX = Mix(j.FootBX, wide, f);
        j.FootAY = Mix(j.FootAY, leadFront ? b.Lift * leg : 0f, f);
        j.FootBY = Mix(j.FootBY, leadFront ? 0f : b.Lift * leg, f);
        // Over the foot it stands on while the other is up.
        float front = SideOf(leadFront ? sk.Lead : 1 - sk.Lead);
        j.X = Mix(j.X, -front * Math.Min(1f, b.Lift * 2f) * 0.16f * leg, f);
        j.Z = Mix(j.Z, st.Z * size, f);
        j.Y = Mix(j.Y, st.Y * size, f);
        (j.Parry, j.Meet) = (Mix(j.Parry, 0f, f), Mix(j.Meet, 0f, f));
    }

    /// <summary>
    /// What a wyvern's move does with it on all fours (<see cref="OnAllFours"/>): how far it is reared back on its hind
    /// legs and thrown down on its forelegs (0..1 each), its head tipped down and turned (radians), its body turned and
    /// let down (radians, leg lengths), and how far its wings are flung out off the ground (0..1).
    /// </summary>
    private struct WyvernPose
    {
        public float Rear, Lunge, Nod, Turn, Yaw, Sink, Wings;
    }

    /// <summary>The dragon's moves: false while it does none.</summary>
    private static bool WyvernMove(Skel sk, in Motion m, float time, int id, ref Feel feel, out WyvernPose p)
    {
        p = default;
        if (!Moving(in m, out var look, out float t, out float w)) return false;
        float side = SideOf(sk.Weapon), shake = MathF.Sin(time * 31f + id) * Seg(w, 0.5f, 1f);
        float lead = look switch { MoveLook.Breath => 0.28f, MoveLook.FireRain => -0.15f, _ => 0.12f };
        if (t < -lead)
        {
            float draw = Ease(Seg(w, 0.1f, 0.55f));
            switch (look)
            {
                case MoveLook.Tail:
                    // Down low and coiled round, looking back over its shoulder along its tail.
                    (p.Sink, p.Yaw, p.Turn, p.Nod) = (0.16f * draw, 0.55f * side * draw, 0.7f * side * draw, 0.2f * draw + 0.03f * shake);
                    break;
                case MoveLook.FireRain:
                    // Up on its hind legs, wings wide, its fire going up into the sky.
                    (p.Rear, p.Nod, p.Turn) = (draw, -0.75f * draw + 0.05f * shake, 0.12f * MathF.Sin(time * 5f + id) * draw);
                    break;
                default:
                    // Breath (and anything else): its head drawn back on its neck as its chest fills.
                    (p.Rear, p.Nod) = (0.62f * draw, -0.3f * draw + 0.03f * shake);
                    break;
            }
            (feel.Arms, feel.ArmsDamp, feel.Body, feel.BodyDamp, feel.Head, feel.HeadDamp, feel.Root) = (15f, 0.8f, 10f, 0.85f, 9f, 0.8f, 11f);
            return true;
        }
        if (t < MoveHeld)
        {
            switch (look)
            {
                case MoveLook.Tail:
                    // Round on its hind legs with its wings flung out, its tail cracking through whoever is there.
                    (p.Rear, p.Wings, p.Nod) = (0.35f, 1f, 0.15f);
                    break;
                case MoveLook.Breath:
                    // The neck shot out level and swept across, the fire with it.
                    (p.Lunge, p.Nod, p.Turn) = (0.55f, -0.3f, side * 0.5f * MathF.Sin((t + lead) / (MoveHeld + lead) * MathF.Tau * 0.75f));
                    break;
                default:
                    (p.Lunge, p.Nod) = (1f, 0.1f);
                    break;
            }
            (feel.Arms, feel.ArmsDamp, feel.Body, feel.BodyDamp, feel.Head, feel.Root) = (34f, 0.65f, 22f, 0.7f, 20f, 26f);
            return true;
        }
        // Spent: down on its elbows, its head hanging.
        float rise = m.Spent > 0.6f ? Seg(t, m.Spent - 0.35f, m.Spent + 0.15f) : Seg(t, MoveHeld, MoveHeld + MoveBack);
        float f = 1f - Ease(rise), heave = MathF.Sin(time * 4.6f + id);
        if (m.Spent > 0.6f) (p.Sink, p.Nod) = ((0.2f + 0.02f * heave) * f, (0.42f + 0.06f * heave) * f);
        else if (look == MoveLook.Breath) (p.Lunge, p.Nod) = (0.55f * f, -0.3f * f);
        (feel.Body, feel.Head, feel.HeadDamp) = (9f, 8f, 0.7f);
        return f > 0f;
    }

    /// <summary>The dragon's moves up on the wing, over what <see cref="Flap"/> has made of it: the same, hung in the air.</summary>
    private static void AloftMove(Skel sk, in Motion m, float time, int id, ref Pose j, ref Feel feel)
    {
        float up = Math.Clamp(m.Fly, 0f, 1f);
        var own = feel;
        if (up <= 0f || !WyvernMove(sk, in m, time, id, ref own, out var p)) return;
        // Its body swung up under it, its chest to the foe, as far as it rears; thrown forward and down as it strikes.
        float r = Math.Max(p.Rear, p.Wings) * up, l = p.Lunge * up;
        j.HipLean += (0.14f * l - 0.6f * r) * up;
        j.Lean += (0.22f * l - 0.35f * r) * up;
        j.Nod += (0.55f * r + p.Nod - 0.25f * l) * up;
        j.Turn += p.Turn * up;
        j.Yaw += p.Yaw * up;
        j.FootAZ += 0.35f * sk.LegLength * r;
        j.FootBZ += 0.3f * sk.LegLength * r;
        (feel.Body, feel.BodyDamp, feel.Head, feel.Root) = (own.Body, own.BodyDamp, own.Head, own.Root);
    }
}
