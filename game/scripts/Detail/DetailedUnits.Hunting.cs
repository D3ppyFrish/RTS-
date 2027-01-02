using System;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// A hunter at its trade (see DetailedUnits.Trades.cs): a bow for a tool and a quiver at its hip. It takes an arrow out as
/// it sets off after a deer and lays it on the string, goes the last of the way bent low with the bow across its thighs,
/// waits on one knee, comes up side on with the bow, draws to its cheek, holds, and lets go; its string hand flies back and
/// the string hums. With the deer over its shoulders (DetailedUnits.Burdens.cs) it has the bow slung on its back.
///
/// What it is at and for how long: UnitRenderer.Hunters.cs.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>One out hunting with a bow.</summary>
    public struct Hunt
    {
        /// <summary>The seconds since it set out after the game it is stalking.</summary>
        public float Stalk;
        /// <summary>How near that is: 0 far off, 1 within shot or nearly.</summary>
        public float Creep;
        /// <summary>The seconds until its arrow goes, <see cref="Never"/> while it is not taking aim; and those since it went.</summary>
        public float ToShot, Loosed;
        /// <summary>Whether it shoots from the knee.</summary>
        public bool Knee;
        /// <summary>Where the kill lies that it stoops to (in the world, zero for none), the way that is turned, and how far it is rolled over onto its side (radians).</summary>
        public Vector3 Kill;
        public float KillYaw, KillOver;

        public const float Never = 99f;
    }

    /// <summary>The seconds before its shot at which a hunter begins to bring its bow up, begins to draw, and has it drawn; and those it keeps its stance after it.</summary>
    private const float RaiseFrom = 2.15f, DrawFrom = 1.5f, DrawnBy = 0.7f;
    public const float LoosedSeconds = 0.75f;

    /// <summary>The seconds into a stalk at which its hand is at the quiver, has the arrow clear of it, and has that on the string.</summary>
    private const float AtQuiver = 0.35f, ArrowClear = 0.6f, ArrowOn = 0.95f;

    /// <summary>A hunter's stance: where the bow is (how its back points and how far it is canted), and how far back (sculpt units from its grip) the string hand is.</summary>
    private static Posture Bowed(float twist, float lean, float hip, float nod, float crouch, float kneel, float feet, float x, float y, float z, float pitch, float yaw, float cant, float back,
        float turn = 0f, float fore = 0f) =>
        Lay(twist, lean, hip, nod: nod, turn: turn, crouch: crouch, kneel: kneel, fore: fore, feet: feet, x: x, y: y, z: z, pitch: pitch, yaw: yaw, edge: cant, other: back,
            fx: -0.62f, fy: -0.95f, fz: 0.05f);

    private static readonly Posture
        // Walking, the bow across it with the arrow on the string, pointing at the ground before it.
        BowReady = Bowed(-0.28f, 0.14f, 0.05f, 0f, 0.05f, 0f, -0.25f, 0.34f, -0.78f, 0.52f, 2.35f, 0.45f, 0.75f, 7.5f),
        // The last of the way: bent double, soft-kneed, its eyes on the deer.
        BowProwl = Bowed(-0.36f, 0.40f, 0.16f, -0.16f, 0.55f, 0f, -0.35f, 0.34f, -0.70f, 0.62f, 2.50f, 0.50f, 0.95f, 7.5f),
        // Waiting for it to stand, down on the other knee.
        BowWait = Bowed(-0.42f, 0.16f, 0.06f, -0.06f, 0f, -1f, -0.35f, 0.46f, -0.52f, 0.66f, 2.65f, 0.55f, 0.70f, 8f),
        // Side on, the bow up before it.
        BowRaised = Bowed(-0.80f, 0.02f, 0f, 0f, 0.10f, 0f, -0.50f, 0.86f, 0.02f, 0.74f, 3.08f, 1.04f, 0.18f, 9f, turn: 0.1f),
        // The string at its cheek, its back in it.
        BowDrawn = Bowed(-1.0f, -0.05f, -0.02f, 0.02f, 0.06f, 0f, -0.52f, 1.06f, 0.10f, 0.57f, MathF.PI, 1.30f, 0.14f, 23f, turn: 0.25f),
        // Gone: the bow rocking on, the string hand thrown back past the ear.
        BowLet = Bowed(-1.08f, -0.08f, -0.03f, 0.02f, 0.06f, 0f, -0.52f, 1.08f, 0.10f, 0.58f, 3.30f, 1.34f, 0.05f, 30f, turn: 0.25f);

    private static Posture OnKnee(Posture s, float much = 1f) { (s.Kneel, s.Crouch, s.Lean) = (-much, s.Crouch * (1f - much), s.Lean + 0.05f * much); return s; }

    /// <summary>The stance a hunter should be in now.</summary>
    private static Posture Hunting(in Motion m, int id, float time, out float snap)
    {
        var h = m.Hunt;
        float still = 1f - Math.Clamp(m.Stride, 0f, 1f), knee = h.Knee ? 1f : 0f;
        var low = Posture.Between(BowReady, BowProwl, Ease(h.Creep));
        Posture s;
        snap = 12f;
        if (h.Loosed < LoosedSeconds)
        {
            // Held a moment on the mark, then down.
            var let = BowLet;
            let.Grip = 0f;
            (let.FreeX, let.FreeY, let.FreeZ) = (-0.45f, 0.16f, 0.02f);
            snap = h.Loosed < 0.1f ? 46f : 14f;
            var down = BowReady;
            down.Grip = 0f;
            s = Posture.Between(OnKnee(let, knee), down, Ease(Seg(h.Loosed, 0.34f, LoosedSeconds)));
            (s.FreeX, s.FreeY, s.FreeZ) = (Mix(let.FreeX, -0.5f, Seg(h.Loosed, 0.34f, LoosedSeconds)), Mix(let.FreeY, -0.8f, Seg(h.Loosed, 0.34f, LoosedSeconds)), Mix(let.FreeZ, 0.2f, Seg(h.Loosed, 0.34f, LoosedSeconds)));
            return s;
        }
        if (h.ToShot < RaiseFrom)
        {
            float up = Ease(Seg(RaiseFrom - h.ToShot, 0f, RaiseFrom - DrawFrom)), pull = Ease(Seg(DrawFrom - h.ToShot, 0f, DrawFrom - DrawnBy));
            s = Posture.Between(Posture.Between(BowWait, OnKnee(BowRaised, knee), up), OnKnee(BowDrawn, knee), pull);
            // The weight of it, held.
            float hold = Seg(h.ToShot, DrawnBy + 0.1f, DrawnBy - 0.2f);
            s.Y += 0.007f * hold * MathF.Sin(time * 19f + id);
            s.X += 0.005f * hold * MathF.Sin(time * 23f + id * 1.7f);
            snap = 16f;
        }
        else
        {
            s = h.ToShot < Hunt.Never ? Posture.Between(low, BowWait, still) : low;
            // Its head goes from side to side a little: this way, that way.
            s.Turn += 0.16f * MathF.Sin(time * 1.3f + id) * (1f - 0.7f * h.Creep);
        }
        if (h.Stalk < ArrowOn)
        {
            // An arrow out of the quiver, and onto the string.
            var at = h.Stalk < AtQuiver ? new Vector3(-0.66f, -1.02f, -0.06f) : new Vector3(-0.66f, -1.02f, -0.06f).Lerp(new Vector3(-0.42f, -0.42f, 0.42f), Ease(Seg(h.Stalk, AtQuiver, ArrowClear)));
            (s.FreeX, s.FreeY, s.FreeZ) = (at.X, at.Y, at.Z);
            s.Grip = Ease(Seg(h.Stalk, ArrowClear, ArrowOn));
            s.Twist += 0.30f * (1f - s.Grip) * Ease(Seg(h.Stalk, 0f, AtQuiver));
            snap = 22f;
        }
        return s;
    }

    /// <summary>The ends of a hunter's bow from its grip (sculpt units: up its stave, and out towards its back), and how long its arrows are.</summary>
    private const float BowTip = 25.6f, BowDeep = -7.3f, HuntArrow = 27f;

    // What they were seen doing (for scripted tests).
    private int _bowsNow, _bows, _arrowsTaken, _slungNow, _slungMost;

    /// <summary>
    /// What goes with a hunter's bow, which is in its hand at <paramref name="from"/> turned by <paramref name="turn"/>, or
    /// slung: its string, the arrow it has out, and the quiver at its hip.
    /// </summary>
    private void AddBow(Skel sk, Level level, Machine c, Puppet puppet, in Motion m, in Hands hands, in M3 root, Vector3 from, in M3 turn, float k, Color team, bool again)
    {
        var s = puppet.Trade!;
        float q = k * Sculpt.UnitSize;
        int free = 1 - sk.Weapon;
        float x = SideOf(free);
        // At the hip of the hand that draws, its mouth a little forward, knocking about as it goes.
        var hips = root;
        hips.TurnX(puppet.Pose.HipLean);
        hips.TurnY(puppet.Pose.HipTwist);
        var at = hands.Hips + hips.Of(x * (Math.Abs(sk.Leg[free].Root.X - sk.Centre.X) + 5.2f * q), 3.5f * q, -2f * q);
        var hung = hips;
        hung.TurnX(0.30f + 0.06f * MathF.Sin(puppet.Phase * 2f) * Math.Clamp(m.Stride, 0f, 1f));
        hung.TurnZ(-x * 0.10f);
        Piece(level, c.Loads[(int)Tool.Quiver - (int)Tool.Axe], at, hung, k, team);
        if (!again) _bowsNow++;
        if (s.Held != Tool.Bow)
        {
            // Across its back, the stave outward.
            var d = new Vector3(x * 0.50f, 0.86f, 0f).Normalized();
            var e = new Vector3(0f, 0f, -1f);
            var on = new Vector3(sk.Neck.X, Mix(sk.Waist.Y, sk.Neck.Y, 0.42f), sk.BackZ - 2.5f * q);
            Piece(level, c.Loads[(int)Tool.Bow - (int)Tool.Axe], hands.Waist + hands.Chest.Of(on - sk.Waist), hands.Chest.Times(M3.Cols(d.Cross(e), d, e)), k, team);
            s.Nocked = 0f;
            if (!again) _slungNow++;
            return;
        }
        bool hunts = s.On > 0.3f && m.Style == Strike.Hunt, has = hunts && m.Hunt.Stalk > AtQuiver && m.Hunt.Loosed >= LoosedSeconds && m.Death == null;
        var (top, bottom) = (from + turn.Of(0f, BowTip * q, BowDeep * q), from + turn.Of(0f, -BowTip * q, BowDeep * q));
        var mid = (top + bottom) * 0.5f;
        if (!again)
        {
            if (has && s.Nocked <= 0f) _arrowsTaken++;
            s.Nocked = has ? Math.Min(1f, s.Nocked + _delta * 9f) : 0f;
            (puppet.Tip, puppet.TipFrame) = (from + turn.Of(0f, 1f * q, 4f * q), _frameNo);
        }
        if (has)
        {
            // In its fingers as it came out of the quiver, head down; then on the string, over the bow hand.
            float on = Ease(Seg(s.At.Grip, 0f, 1f));
            var rest = from + turn.Of(x * 1.7f * q, 1.2f * q, 1f * q);
            var along = (rest - hands.Free).Normalized();
            var out_ = (hung.Of(0f, -1f, 0f) + root.Of(0f, 0f, 0.25f)).Normalized();
            var d = on >= 1f ? along : out_.Slerp(along, on).Normalized();
            float length = HuntArrow * q * s.Nocked;
            Shafts.Add(new Loaded(hands.Free + d * (length * 0.5f - 1.2f * q), d, length, Shaft.Arrow));
            // The string goes back with the hand, as far as that is behind it.
            float back = (mid - hands.Free).Dot(along);
            mid = mid.Lerp(hands.Free, Seg(on, 0.9f, 1f) * Seg(back, 0f, 1.5f * q));
        }
        // It hums as it is let go.
        else if (hunts && m.Hunt.Loosed < 0.35f) mid += turn.Of(0f, 0f, 2.2f * q * MathF.Sin(m.Hunt.Loosed * 95f) * MathF.Exp(-m.Hunt.Loosed * 14f));
        String(top, mid);
        String(mid, bottom);
    }
}
