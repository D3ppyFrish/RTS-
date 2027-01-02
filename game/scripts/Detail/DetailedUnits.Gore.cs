using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;
using Rts.Sim.Units;

namespace Rts.Game.Detail;

/// <summary>
/// Blood on the bodies of those drawn close up: a wound soaks the part it is in (head, body, an arm, a leg) and runs down
/// it, brighter while it bleeds; a blade comes away red from whoever it cut, and whoever swung it is spattered. How bloody
/// a unit is comes from its caller (<see cref="Gore"/>, kept by <c>UnitRenderer.Gore.cs</c>); here each part drawn is told
/// how much of it is its own (<see cref="_stain"/>, painted by <see cref="DetailShader"/>), and where on the body as it
/// stands now each open wound is, for what drips from it (<see cref="TryWound"/>). And how the wounded carry themselves
/// (<see cref="Hurting"/>).
/// </summary>
public partial class DetailedUnits
{
    /// <summary>How bloody a unit is, each 0 (clean) to 1.</summary>
    public struct Gore
    {
        /// <summary>From its own wounds, by where they are.</summary>
        public float Head, Torso, Arms, Legs;
        /// <summary>Others' blood: on what it fights with, and spattered over it.</summary>
        public float Blade, Spatter;
        /// <summary>Which of its wounds are bleeding: a bit for each <see cref="BodyPart"/>, as the rules have it.</summary>
        public byte Open;
        /// <summary>The linen round its wounds, by where they are: how much of it is on (0..1).</summary>
        public float BandHead, BandTorso, BandArms, BandLegs;

        public readonly bool Any => Head + Torso + Arms + Legs + Blade + Spatter + BandHead + BandTorso + BandArms + BandLegs > 0.02f;
        public readonly float Of(BodyPart part) => part switch { BodyPart.Head => Head, BodyPart.Arms => Arms, BodyPart.Legs => Legs, _ => Torso };
        public readonly float BandOf(BodyPart part) => part switch { BodyPart.Head => BandHead, BodyPart.Arms => BandArms, BodyPart.Legs => BandLegs, _ => BandTorso };
        public void Band(BodyPart part, float to)
        {
            if (part == BodyPart.Head) BandHead = to;
            else if (part == BodyPart.Arms) BandArms = to;
            else if (part == BodyPart.Legs) BandLegs = to;
            else BandTorso = to;
        }
        public void Raise(BodyPart part, float to)
        {
            if (part == BodyPart.Head) Head = Math.Max(Head, to);
            else if (part == BodyPart.Arms) Arms = Math.Max(Arms, to);
            else if (part == BodyPart.Legs) Legs = Math.Max(Legs, to);
            else Torso = Math.Max(Torso, to);
        }
    }

    /// <summary>Whether blood shows on bodies and blades and the wounded limp and hold their wounds (<c>--gore=off</c>: neither).</summary>
    public static bool Wounds { get; set; } = true;

    // How a part's blood lies (see v_blood_lies in DetailShader): soaked in from a wound, on a blade, spattered, or running fresh; or
    // what is over it, linen wound round a limb, round a brow, or round a body and over its shoulder.
    private enum Lies { Soaked, Blade, Spatter, Running, LimbBand, BrowBand, BodyBand }

    // What is added to the colour of the part being written, for the shader to take off again: twice the blood on it (0..7), twice
    // the pattern it lies in (0..7) and twice how it lies.
    private Vector3 _stain;
    // How bloody the unit being placed is, and which it is.
    private Gore _gore;
    private int _goreOf;

    private int _bloodied, _bloodiedNow, _redBlades, _redBladesNow, _limping, _limpingNow, _clutching, _clutchingNow;

    /// <summary>For scripted tests: the most units drawn in a frame with blood of their own on them, with blood on their weapons, limping, and holding a wound.</summary>
    public string DescribeGore() => $"bloodied={_bloodied} red_blades={_redBlades} limping={_limping} clutching={_clutching}";

    /// <summary>One of <see cref="DescribeGore"/>'s counts by its name, for a script to wait on.</summary>
    public int WoundsSeen(string what) => what switch
    {
        "bloodied" => _bloodied, "red" => _redBlades, "limping" => _limping, "clutching" => _clutching, _ => 0,
    };

    /// <summary>The unit placed next is this bloody.</summary>
    private void Bloody(in Motion m, int id)
    {
        (_gore, _goreOf) = (Wounds ? m.Gore : default, id);
        if (!Wounds || m.Death != null) return;
        if (m.Gore.Head + m.Gore.Torso + m.Gore.Arms + m.Gore.Legs > 0.1f) _bloodied = Math.Max(_bloodied, ++_bloodiedNow);
        if (m.Gore.Blade > 0.2f) _redBlades = Math.Max(_redBlades, ++_redBladesNow);
    }

    /// <summary>The side (0 at -x, 1 at +x) of the arm, or of the leg, that unit <paramref name="id"/> is hurt in.</summary>
    private static int HurtSide(int id, BodyPart part) => Chance(id, part == BodyPart.Arms ? 61 : 62) < 0.5f ? 0 : 1;

    /// <summary>The blood to paint a part with: <paramref name="amount"/> of it (0..1), as it <paramref name="lies"/>, in a pattern of the part's own.</summary>
    private static Vector3 Stain(float amount, Lies lies, int id, int part)
    {
        int level = (int)MathF.Round(Math.Clamp(amount, 0f, 1f) * 7f);
        if (level == 0) return Vector3.Zero;
        return new Vector3(2f * level, 2f * (int)(Chance(id, 70 + part) * 7.99f), 2f * (int)lies);
    }

    /// <summary>
    /// The blood on a part of <paramref name="where"/>, <paramref name="share"/> of what that part of the body has; a
    /// fighter's spatter shows where it has no wound of its own.
    /// </summary>
    private static Vector3 StainOn(in Gore g, BodyPart where, float share, int id, int part)
    {
        if (!Wounds) return Vector3.Zero;
        float own = g.Of(where) * share;
        if (own >= 0.07f && own >= g.Spatter * 0.4f) return Stain(own, (g.Open & (1 << (int)where)) != 0 ? Lies.Running : Lies.Soaked, id, part);
        return Stain(g.Spatter * (where == BodyPart.Legs ? 0.5f : 1f), Lies.Spatter, id, part);
    }

    /// <summary>
    /// Linen wound round a part, <paramref name="on"/> of it (0..1), at <paramref name="far"/> metres from the joint the part
    /// turns about: that goes to the shader where the pattern of a stain would, in steps of 3 cm.
    /// </summary>
    private static Vector3 Linen(float on, Lies lies, float far) =>
        new(2f * Math.Clamp((int)MathF.Ceiling(on * 7f), 1, 7), 2f * Math.Clamp((int)MathF.Round(far / 0.03f), 1, 15), 2f * (int)lies);

    /// <summary>The blood on a part of someone on two legs.</summary>
    private static Vector3 StainOf(RigBone bone, Skel sk, in Gore g, int id)
    {
        if (!Wounds || !g.Any) return Vector3.Zero;
        int part = (int)bone;
        switch (bone)
        {
            case RigBone.Head when g.BandHead > 0.02f: return Linen(g.BandHead, Lies.BrowBand, 0.62f * (sk.Height - sk.Neck.Y));
            case RigBone.Chest when g.BandTorso > 0.02f: return Linen(g.BandTorso, Lies.BodyBand, 0.42f * (sk.Neck.Y - sk.Waist.Y));
            case RigBone.UpperArmL or RigBone.UpperArmR when g.BandArms > 0.02f && (bone == RigBone.UpperArmL ? 0 : 1) == HurtSide(id, BodyPart.Arms):
                return Linen(g.BandArms, Lies.LimbBand, 0.66f * sk.Arm[bone == RigBone.UpperArmL ? 0 : 1].L1);
            case RigBone.ThighL or RigBone.ThighR when g.BandLegs > 0.02f && (bone == RigBone.ThighL ? 0 : 1) == HurtSide(id, BodyPart.Legs):
                return Linen(g.BandLegs, Lies.LimbBand, 0.62f * sk.Leg[bone == RigBone.ThighL ? 0 : 1].L1);
            case RigBone.Head: return StainOn(in g, BodyPart.Head, 1f, id, part);
            case RigBone.Chest: return StainOn(in g, BodyPart.Torso, 1f, id, part);
            case RigBone.Pelvis: return StainOn(in g, BodyPart.Torso, 0.6f, id, part);
            case RigBone.UpperArmL or RigBone.ForearmL or RigBone.HandL or RigBone.UpperArmR or RigBone.ForearmR or RigBone.HandR:
            {
                int side = bone is RigBone.UpperArmL or RigBone.ForearmL or RigBone.HandL ? 0 : 1;
                bool hand = bone is RigBone.HandL or RigBone.HandR;
                // The hand and what it holds are one piece: the weapon's blood shows on it.
                if (hand && sk.Item[side] != Held.Shield && g.Blade > 0.05f && (side == sk.Weapon || sk.Item[side] == Held.Rod)) return Stain(g.Blade, Lies.Blade, id, part);
                return StainOn(in g, BodyPart.Arms, side == HurtSide(id, BodyPart.Arms) ? 1f : 0.15f, id, part);
            }
            case RigBone.ThighL or RigBone.ShinL or RigBone.ThighR or RigBone.ShinR:
                return StainOn(in g, BodyPart.Legs, (bone is RigBone.ThighL or RigBone.ShinL ? 0 : 1) == HurtSide(id, BodyPart.Legs) ? 1f : 0.2f, id, part);
            default: return Vector3.Zero;
        }
    }

    /// <summary>The blood on a part of a beast: a wounded leg is one of its four; what it has bitten or gored is on its muzzle, and what its rider has cut on the rider.</summary>
    private static Vector3 StainOf(BeastBone bone, Beast b, in Gore g, int id)
    {
        int part = (int)bone;
        switch (bone)
        {
            case BeastBone.Head or BeastBone.Head2 or BeastBone.Head3:
                if (b.Rider < 0 && g.Blade * 0.9f > g.Head) return Stain(g.Blade * 0.9f, Lies.Spatter, id, part);
                return StainOn(in g, BodyPart.Head, bone == BeastBone.Head ? 1f : 0.6f, id, part);
            case BeastBone.Neck or BeastBone.NeckUp: return StainOn(in g, BodyPart.Head, 0.7f, id, part);
            case BeastBone.Hind: return StainOn(in g, BodyPart.Torso, 0.7f, id, part);
            case BeastBone.Fore: return StainOn(in g, BodyPart.Torso, 1f, id, part);
            case >= BeastBone.ForeUpL and <= BeastBone.HindLoR:
            {
                int leg = (bone - BeastBone.ForeUpL) / 2;
                return StainOn(in g, BodyPart.Legs, leg == (int)(Chance(id, 62) * 3.99f) ? 1f : 0.2f, id, part);
            }
            case BeastBone.Rider:
                if (Math.Max(g.Blade, g.Spatter) > Math.Max(g.Arms, g.Torso)) return Stain(Math.Max(g.Blade, g.Spatter), Lies.Spatter, id, part);
                return StainOn(in g, g.Arms > g.Torso ? BodyPart.Arms : BodyPart.Torso, 1f, id, part);
            case BeastBone.RiderHead: return StainOn(in g, BodyPart.Head, 1f, id, part);
            case BeastBone.RiderWeapon: return g.Blade > 0.05f ? Stain(g.Blade, Lies.Blade, id, part) : Vector3.Zero;
            case BeastBone.RiderArm or BeastBone.RiderFore or BeastBone.RiderOff or BeastBone.RiderOffFore:
                return StainOn(in g, BodyPart.Arms, (bone is BeastBone.RiderArm or BeastBone.RiderFore) == (HurtSide(id, BodyPart.Arms) == 0) ? 1f : 0.15f, id, part);
            default: return Vector3.Zero;
        }
    }

    /// <summary>The blood on a part of one that is neither on two legs nor four: its head's on its head, a limb's on one limb, the rest its body's.</summary>
    private static Vector3 StainOf(bool head, bool limb, in Gore g, int id, int part)
    {
        if (limb) return StainOn(in g, BodyPart.Legs, Chance(id, 90 + part) < 0.3f ? 1f : 0.15f, id, part);
        if (!head) return StainOn(in g, BodyPart.Torso, 0.6f + 0.4f * Chance(id, 90 + part), id, part);
        return g.Blade > g.Head ? Stain(g.Blade, Lies.Spatter, id, part) : StainOn(in g, BodyPart.Head, 1f, id, part);
    }

    // ---- Where the wounds are ------------------------------------------------------------------------

    // By unit id: the frame its wounds were placed in, and each part's (metres, in the world).
    private readonly Dictionary<int, (int Frame, Vector3 Head, Vector3 Torso, Vector3 Arm, Vector3 Leg)> _woundsAt = new();

    /// <summary>The necks of those whose heads were struck off, as they were placed this frame (see <see cref="UnitRenderer.Stumps"/>).</summary>
    public readonly List<(int Id, Vector3 At, Vector3 Way, float Since)> Stumps = new();

    private void PlaceWounds(Skel sk, in M3 root, Vector3 at, Span<M3> turn, Span<Vector3> joint)
    {
        var torso = sk.Chest >= 0 ? at + root.Of(joint[sk.Chest] + turn[sk.Chest].Of(sk.Breast - sk.Waist) * 0.6f) : at;
        var head = sk.Head >= 0 ? at + root.Of(joint[sk.Head] + turn[sk.Head].Of(sk.Snout - sk.Neck)) : torso;
        int arm = HurtSide(_goreOf, BodyPart.Arms), leg = HurtSide(_goreOf, BodyPart.Legs);
        var elbow = sk.HasArm[arm] ? at + root.Of(joint[sk.Arm[arm].Lower]) : torso;
        // (A centaur's are its beast's, placed just before.)
        var knee = sk.HasLegs ? at + root.Of(joint[sk.Leg[leg].Lower]) : _mount.On && _woundsAt.TryGetValue(_goreOf, out var beast) ? beast.Leg : torso;
        _woundsAt[_goreOf] = (_frameNo, head, torso, elbow, knee);
    }

    private void PlaceWounds(Vector3 head, Vector3 torso, Vector3 leg) => _woundsAt[_goreOf] = (_frameNo, head, torso, torso, leg);

    /// <summary>Where a wound of unit <paramref name="id"/> in <paramref name="part"/> is, if it was drawn close up this frame or the last.</summary>
    public bool TryWound(int id, BodyPart part, out Vector3 at)
    {
        at = default;
        if (!_woundsAt.TryGetValue(id, out var w) || w.Frame < _frameNo - 1) return false;
        at = part switch { BodyPart.Head => w.Head, BodyPart.Arms => w.Arm, BodyPart.Legs => w.Leg, _ => w.Torso };
        return true;
    }

    // ---- How the wounded carry themselves -----------------------------------------------------------

    /// <summary>
    /// A limp of <paramref name="lame"/> (0..1) on the leg on side <paramref name="side"/> (-1 or 1), as that leg takes the
    /// weight (<paramref name="on"/>, 0..1): it drops onto it, its body thrown over it, and its head goes down with it.
    /// </summary>
    private static void Limping(float lame, float side, float leg, float on, ref Pose g)
    {
        on *= on;
        g.Y -= leg * (0.03f + 0.085f * on) * lame;
        g.Roll -= side * 0.2f * on * lame;
        g.Lean += (0.05f + 0.10f * on) * lame;
        g.Nod += 0.16f * on * lame;
    }

    /// <summary>
    /// How one that is hurt holds itself when it is not striking: off its bad leg, doubled over a wound in its body, a hurt
    /// arm hanging; and near its end, bowed and fighting for breath.
    /// </summary>
    private static void Hurting(Skel sk, in Motion m, float time, int id, float still, ref Pose j)
    {
        float leg = sk.LegLength;
        if (m.Lame > 0f && sk.HasLegs)
        {
            // Its weight on the good leg, the other eased forward with the knee bent, only the toes on the ground.
            int lame = HurtSide(id, BodyPart.Legs);
            float side = SideOf(lame), w = m.Lame * still * (1f - m.Fight);
            j.X -= side * 0.10f * leg * w;
            j.HipRoll -= side * 0.09f * w;
            j.Roll += side * 0.07f * w;
            j.Y -= 0.03f * leg * w;
            if (lame == sk.Lead) (j.FootAZ, j.FootAY) = (j.FootAZ + 0.14f * leg * w, j.FootAY + 0.03f * leg * w);
            else (j.FootBZ, j.FootBY) = (j.FootBZ + 0.14f * leg * w, j.FootBY + 0.03f * leg * w);
        }
        if (m.Gut > 0f)
        {
            float side = Chance(id, 63) < 0.5f ? -1f : 1f;
            j.Lean += 0.20f * m.Gut;
            j.Roll -= side * 0.10f * m.Gut;
            j.Twist += side * 0.08f * m.Gut;
            j.Nod += 0.06f * m.Gut;
        }
        if (m.Maimed > 0f)
        {
            // The hurt arm hangs straight down, its shoulder dropped; a weapon in it droops.
            int side = HurtSide(id, BodyPart.Arms);
            float x = SideOf(side), w = m.Maimed;
            j.Roll -= x * 0.08f * w;
            if (side == sk.Weapon) (j.ArmB, j.SpreadB, j.ReachB) = (Mix(j.ArmB, -0.06f, 0.7f * w), Mix(j.SpreadB, 0.10f, 0.7f * w), Mix(j.ReachB, 0.97f, 0.7f * w));
            else if (sk.Shield != side) (j.ArmA, j.SpreadA, j.ReachA) = (Mix(j.ArmA, -0.06f, 0.8f * w), Mix(j.SpreadA, 0.08f, 0.8f * w), Mix(j.ReachA, 0.98f, 0.8f * w));
            else (j.ArmA, j.ReachA) = (j.ArmA + 0.25f * w, Mix(j.ReachA, 0.95f, 0.6f * w)); // a shield too heavy to hold up
        }
        if (m.Weak > 0f)
        {
            float gasp = Mathf.Sin(time * 4.6f + id * 1.3f), sway = Mathf.Sin(time * 1.1f + id * 0.7f);
            j.Lean += (0.17f + 0.045f * gasp) * m.Weak;
            j.Nod += (0.20f - 0.07f * gasp) * m.Weak;
            j.Y -= leg * (0.05f + 0.012f * gasp) * m.Weak;
            j.SpreadA += 0.05f * gasp * m.Weak;
            j.SpreadB += 0.05f * gasp * m.Weak;
            j.Roll += 0.05f * sway * m.Weak;
            j.X += 0.03f * leg * sway * m.Weak * still;
        }
    }

    /// <summary>Brings a wounded unit's free hand to its wound while it has nothing else to do with it, and away again when it has.</summary>
    private void Clutch(Puppet puppet, Skel sk, in Motion m, bool burdened, bool fresh, int id)
    {
        int free = 1 - sk.Weapon;
        bool arm = m.Gut < 0.15f && HurtSide(id, BodyPart.Arms) == sk.Weapon;
        float hurt = arm ? m.Maimed : m.Gut;
        bool idle = hurt > 0.15f && m.Death == null && m.Fight < 0.3f && m.Guard < 0.2f && m.Jolt < 0.1f && m.Flourish < 0.1f && m.Hold0 + m.Hold1 <= 0f && m.Tumble <= 0f
            && m.Swim <= 0f && m.Kneel + m.Bound <= 0f && m.Climb.Grip <= 0f && !m.Jelly.Held && !burdened && sk.HasArm[free] && sk.Item[free] == Held.Nothing && sk.Stands;
        puppet.Clutch = fresh ? idle ? 1f : 0f : Mathf.MoveToward(puppet.Clutch, idle ? 1f : 0f, _delta * (idle ? 2.4f : 5f));
        if (idle) puppet.ClutchArm = arm;
        if (m.Death != null) return;
        if (m.Lame > 0.3f && m.Stride > 0.3f) _limping = Math.Max(_limping, ++_limpingNow);
        if (puppet.Clutch > 0.9f) _clutching = Math.Max(_clutching, ++_clutchingNow);
    }

    /// <summary>Puts the free hand of the unit about to be placed on its wound: on its belly, or round its other arm.</summary>
    private void HoldWound(Puppet puppet, Skel sk, in Motion m, Vector3 pos, float yaw, int id)
    {
        int free = 1 - sk.Weapon;
        float x = SideOf(free), hold = Ease(puppet.Clutch);
        var belly = new Vector3(sk.Waist.X - x * 0.01f * sk.Height, sk.Waist.Y + 0.055f * sk.Height, sk.BellyZ + 0.025f * sk.Height);
        if (puppet.ClutchArm)
        {
            // Across its chest to the other arm, above the elbow.
            ref var arm = ref sk.Arm[sk.Weapon];
            belly = new Vector3(arm.Root.X + x * 0.02f * sk.Height, Mix(arm.Root.Y, arm.Mid.Y, 0.72f), sk.BellyZ + 0.01f * sk.Height);
        }
        if (free == 0) (_held.At0, _held.Hold0, _onChest.At0) = (pos, hold, belly);
        else (_held.At1, _held.Hold1, _onChest.At1) = (pos, hold, belly);
        (_onChest.Share0, _onChest.Share1) = (1f, 1f);
    }
}
