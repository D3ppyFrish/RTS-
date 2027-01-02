using System;
using System.Runtime.InteropServices;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// Centaurs: a horse's body on a beast's bones (<c>DetailedUnits.Beasts.cs</c>) and, rising from its breast where its neck
/// would be, a person's from the waist up on a person's (<c>DetailedUnits.Skeleton.cs</c>). The two are models of their own,
/// made in one place (<c>scripts/restyle/centaurs.py</c>; <see cref="RigDef.Man"/>): the beast is placed first, without the
/// neck and head of its own rig, and the man then stands where its shoulders have come to, whichever way they are turned.
/// So a centaur draws a bow, couches a lance, wards, is hurt, burns and panics as anyone on foot does, with what a back
/// that gallops and rears under it adds: it keeps itself upright, gives with the stride, and turns at the waist.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>
    /// What a centaur's upper body needs to know of the beast under it: how far through its stride that is (radians), how
    /// far into a trot and into a gallop it is (0..1, 0 standing), how far its shoulders are tipped back and rolled and it
    /// is turned from where the unit faces (radians), which way it falls (-1 or 1), and whether it bears a bow and not a lance.
    /// </summary>
    public struct RideMotion
    {
        public bool On, Bow;
        public float Phase, Trot, Bound, Tipped, Rolled, Yaw, Falls;
    }

    public partial struct Motion
    {
        /// <summary>For a centaur's upper body only.</summary>
        public RideMotion Ride;
    }

    /// <summary>
    /// The shoulders of the centaur being drawn: how they are turned and where the ground its man is modelled on is from
    /// there (in the world, metres); the same for the whole unit, level, and how much higher the man's ground is.
    /// <c>On</c> while the man is placed on them.
    /// </summary>
    private (bool On, M3 Root, Vector3 At, M3 Flat, Vector3 Ground, float Lift, float Tipped, float Rolled) _mount;

    private int _menNow, _centaurMen;
    private long _manWards, _manStops, _manShots, _manStabs;

    /// <summary>
    /// For scripted tests: <c>centaur_men</c> (the most centaurs drawn in a frame with an upper body on a person's bones), the
    /// frames one was drawn with the string drawn back or driving its lance in (<c>centaur_draws</c>, <c>centaur_thrusts</c>),
    /// and warding a blow off and having its own stopped (<c>centaur_wards</c>, <c>centaur_stops</c>).
    /// </summary>
    public string DescribeCentaurs() =>
        $"centaur_men={_centaurMen} centaur_draws={_manShots} centaur_thrusts={_manStabs} centaur_wards={_manWards} centaur_stops={_manStops}";

    /// <summary>Whether <paramref name="rig"/> is a centaur drawn with an upper body of its own at <paramref name="level"/>.</summary>
    private static bool HasMan(Rig rig, Level level) => rig.Man != null && RiderArms && level.Skinned;

    /// <summary>What a centaur fights with (see <see cref="FighterOf"/>): a person as tall as its upper body's would be, its waist where the centaur's is; null for anything else.</summary>
    private static Fighter? FromTheWaist(RigDef def)
    {
        if (!RiderArms || def.Man is not { } man || !Sculpted.Rigs.TryGetValue(man, out var upper) || upper.Bones is not { } s || !s.HasArm[s.Weapon]) return null;
        const float u = Sculpt.UnitSize;
        int w = s.Weapon;
        float arm = (s.Elbow[w] - s.Shoulder[w]).Length() + (s.Wrist[w] - s.Elbow[w]).Length(), up = upper.Floor - def.Floor;
        float lift = s.Waist.Y + up - WaistShare * s.Height;
        return new Fighter(s.Item[w] == Held.Rod, s.Item[1 - w] == Held.Shield && s.HasArm[1 - w], s.Height * u, arm * u, s.ItemReach[w] * u, SideOf(w),
            (s.Shoulder[w].Y + up - lift) * u, Math.Abs(s.Shoulder[w].X - s.Waist.X) * u, lift * u, s.Waist.Z * u, true, def.Beast?.Blow == BeastBlow.Thrust);
    }

    /// <summary>How high a person's waist is, in their heights.</summary>
    private const float WaistShare = 0.56f;

    /// <summary>Draws the upper body of a centaur whose beast has just been placed (<see cref="PlaceBeast"/>), and notes on its puppet where its hands, its face and its weapon are.</summary>
    private void AddMan(Rig beast, Beast b, Level level, float yaw, Color team, in Motion m, in Pace pace, float horseYaw, float time, int id, bool again)
    {
        if (RigOf(beast.Man!) is not { Skel: { } sk } rig) return;
        var puppet = _puppets[id];
        float s = Math.Clamp(m.Stride, 0f, 1f);
        var mine = new Motion
        {
            Walk = m.Walk, Stride = m.Stride, Speed = m.Speed, Style = m.Style == Strike.Thrust ? Strike.Lance : m.Style,
            Fight = m.Fight, Since = m.Since, Until = m.Until, Period = m.Period, Blow = m.Blow, Finisher = m.Finisher,
            Guard = m.Guard, Jolt = m.Jolt, Flinch = m.Flinch, FlinchX = m.FlinchX, FlinchZ = m.FlinchZ, Flourish = m.Flourish, Charge = m.Charge,
            Stopped = m.Stopped, Meet = m.Meet, MeetAt = m.MeetAt, HandTo = m.HandTo, Ward = m.Ward, Knock = m.Knock, HandAt = m.HandAt,
            Kneel = m.Kneel, Bound = m.Bound, Wash = m.Wash, Fright = m.Fright, Snare = m.Snare, Burn = m.Burn, Ail = m.Ail, Gore = m.Gore,
            Gut = m.Gut, Maimed = m.Maimed, Weak = m.Weak, Death = m.Death, Down = m.Down, Asleep = m.Asleep,
            Climb = new ClimbMotion { Duck = m.Climb.Duck },
            Ride = new RideMotion
            {
                On = true, Bow = b.Blow == BeastBlow.Loose, Phase = puppet.Phase,
                Trot = s * Math.Clamp(pace.Gait, 0f, 1f), Bound = s * Math.Clamp(pace.Gait - 1f, 0f, 2f) / 2f,
                Tipped = _mount.Tipped, Rolled = _mount.Rolled, Yaw = horseYaw, Falls = FallsTo(id),
            },
        };
        _mount.On = true;
        try { AddSkel(rig, sk, rig.Levels[level.Near ? 0 : 1], _mount.At, yaw + horseYaw, team, in mine, time, id); }
        finally { _mount.On = false; }
        if (again || puppet.Man is not { } man) return;
        (puppet.Tip, puppet.TipFrame, puppet.Grip, puppet.Blade, puppet.Free, puppet.HandsFrame) = (man.Tip, man.TipFrame, man.Grip, man.Blade, man.Free, man.HandsFrame);
        (puppet.Fist, puppet.Mouth, puppet.Breast, puppet.MouthCount, puppet.MouthsFrame) = (man.Fist, man.Mouth, man.Breast, 1, _frameNo);
        if (_tie) Tied[^1] = Tied[^1] with { Skull = man.Mouth };
        _centaurMen = Math.Max(_centaurMen, ++_menNow);
        if (m.Death != null) return;
        if (m.Ward > 0.5f) _manWards++;
        if (m.Stopped != 0 && m.HandTo > 0.5f) _manStops++;
        if (m.Fight <= 0.5f) return;
        if (mine.Style == Strike.Bow && m.Until > 0f && m.Until < 0.2f) _manShots++;
        if (mine.Style == Strike.Lance && m.Since < 0.1f) _manStabs++;
    }

    // ---- How it holds itself -----------------------------------------------------------------------------

    /// <summary>
    /// The strokes of a lance held under the arm by one well above its foe, as <see cref="Strokes"/> gives them: drawn back
    /// past the hip and driven in with the whole body behind it; over the shoulder, stabbed down; or low, leaning far out
    /// after it. The lance's own line is from the way the foe lies (see <see cref="AtFoe"/>).
    /// </summary>
    private static void LanceStrokes(int stroke, bool finisher, out Guard2 ready, out Guard2 wound, out Guard2 hit)
    {
        ready = G(0.24f, 0.05f, A(-0.45f, 0.16f, 0.05f, 0.70f, -1.52f, -0.14f, 0.1f), A(-1.0f, 0.10f, -0.40f, 0.6f));
        var back = A(-1.2f, 0.15f, -0.35f, 0.75f);
        var out_ = A(-0.4f, 0.45f, 0.30f, 0.7f);
        if (finisher)
        {
            wound = G(0.50f, -0.28f, A(-2.95f, 0.30f, 0.20f, 0.92f, -1.0f, -0.08f, 0.4f), back, nod: -0.1f);
            hit = G(-0.42f, 0.52f, A(-1.25f, 0.05f, -0.15f, 1.0f, -0.95f, -0.10f), out_, nod: 0.15f, roll: -0.16f);
        }
        else if (stroke % 3 == 1)
        {
            wound = G(0.52f, -0.16f, A(-2.55f, 0.45f, 0.30f, 0.72f, -1.20f, -0.10f, 0.6f), back);
            hit = G(-0.38f, 0.36f, A(-1.45f, 0.05f, -0.12f, 1.0f, -1.14f, -0.12f, 0.3f), out_, roll: -0.10f);
        }
        else
        {
            bool low = stroke % 3 == 2;
            wound = G(0.56f, -0.12f, A(0.35f, 0.20f, 0f, 0.62f, -1.42f, -0.10f), back, roll: low ? -0.10f : 0f);
            hit = low
                ? G(-0.40f, 0.38f, A(-1.0f, 0.10f, -0.05f, 1.0f, -1.40f, -0.10f), out_, roll: -0.28f)
                : G(-0.36f, 0.32f, A(-1.2f, 0.02f, -0.12f, 1.0f, -1.34f, -0.12f), out_, roll: -0.06f);
        }
    }

    /// <summary>A lance's line taken from the way the foe lies to the chest that bears it: it points at the foe however its bearer leans and turns behind it. <paramref name="whole"/>: its twist with its hips', in its twist's.</summary>
    private static void AtFoe(ref Guard2 st, float whole) => st.W = st.W with { Blade = st.W.Blade - st.Lean, Yaw = st.W.Yaw - whole * st.Twist };

    /// <summary>
    /// A centaur's upper body as its beast stands and goes: into the wind at a run, giving with the stride a little after
    /// it, its bow or lance carried clear of its forelegs, its free arm going as a runner's does; the lance couched in a
    /// charge; and, standing, what it does with itself.
    /// </summary>
    private static void Riding(Skel sk, in Motion m, float time, int id, ref Pose j, ref Pose g)
    {
        var ride = m.Ride;
        float wside = SideOf(sk.Weapon), still = 1f - Math.Clamp(m.Stride, 0f, 1f), trot = ride.Trot, bound = ride.Bound;
        bool shield = sk.Shield == 1 - sk.Weapon;
        if (m.Stride > 0f)
        {
            float u = ride.Phase / MathF.Tau;
            float beat = MathF.Sin(2f * MathF.Tau * u - 1.2f) * (1f - bound), surge = MathF.Sin(MathF.Tau * u - 1f);
            float carry = (1f - m.Fight) * (1f - m.Flourish);
            g.Lean = 0.05f * trot + 0.24f * bound + 0.035f * beat * trot + 0.085f * surge * bound;
            g.Nod = -0.65f * g.Lean;
            g.Twist = 0.05f * MathF.Sin(MathF.Tau * u) * trot * carry;
            g.Turn = -g.Twist;
            // What it holds: a bow low and tipped forward, a lance leant over its shoulder's line, both clear of its forelegs.
            var run = ride.Bow ? A(-0.78f, 0.26f, 0.05f, 0.64f, -2.6f, 0.25f) : A(-0.60f, 0.18f, 0f, 0.70f, -2.35f, 0.02f);
            SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, run, Math.Clamp(0.45f * trot + 0.6f * bound, 0f, 1f));
            g.ArmB = (0.05f * beat * trot + 0.08f * surge * bound) * carry;
            g.BladeB = 0.07f * MathF.Sin(MathF.Tau * u - 1.7f) * bound * carry;
            if (!shield)
            {
                // Bent at the elbow, against its forelegs.
                SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA,
                    A(-0.45f, 0.20f, -0.10f, 0.64f), Math.Clamp(0.5f * trot + 0.5f * bound, 0f, 1f));
                g.ArmA = (0.14f * MathF.Sin(MathF.Tau * u + 2f) * trot * (1f - bound) + 0.42f * MathF.Sin(MathF.Tau * u + 2f) * bound) * carry;
            }
            else g.ArmA = 0.06f * beat * trot * carry;
        }
        float calm = still * (1f - m.Fight) * (1f - m.Flourish) * (1f - m.Guard) * (1f - Math.Clamp(m.Gut + m.Maimed + m.Weak, 0f, 1f));
        if (calm > 0f && !m.Ail.Any && !m.Fright.Any && !m.Snare.Any && !m.Burn.Any) AtItsEase(sk, ride.Bow, shield, time, id, calm, ref j);
        // Riding down a foe: the lance couched and levelled at it, and itself down behind it.
        float charge = ride.Bow ? 0f : Ease(Math.Clamp(m.Charge, 0f, 1f)) * (1f - m.Fight);
        if (charge <= 0f) return;
        const float Lean = 0.22f, Twist = 0.2f;
        SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB,
            A(-0.38f, 0.15f, 0.02f, 0.66f, -1.5f - Lean - 0.1f, -0.10f - Twist, 0.15f), charge);
        j.Lean = Mix(j.Lean, Lean, charge);
        j.Twist = Mix(j.Twist, Twist * wside, charge);
        j.Turn = Mix(j.Turn, -Twist * wside, charge);
        j.Nod = Mix(j.Nod, -0.5f * Lean, charge);
    }

    /// <summary>
    /// What a centaur does with itself while it stands, each in its own time: looks out from under its hand, pats its own
    /// flank as if to quiet a horse, turns right round at the waist to see what is behind it, or works its weapon arm loose.
    /// </summary>
    private static void AtItsEase(Skel sk, bool bow, bool shield, float time, int id, float calm, ref Pose j)
    {
        float every = 8f + 6f * Chance(id, 31), lasts = 3.2f;
        float at = time + Chance(id, 32) * every;
        float into = at % every;
        if (into > lasts) return;
        float on = Ease(Seg(into, 0f, 0.7f)) * (1f - Ease(Seg(into, lasts - 0.7f, lasts))) * calm;
        int what = (int)(Chance(id + (int)(at / every) * 7919, 33) * 3.99f);
        float fside = -SideOf(sk.Weapon);
        if (shield && what < 2) what += 2;
        switch (what)
        {
            case 0:
                j.Lean -= 0.05f * on;
                j.Turn = Mix(j.Turn, 0.6f * MathF.Sin((into - 1f) * 1.9f), on);
                j.Nod = Mix(j.Nod, -0.06f, on);
                SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, A(-2.25f, 0.12f, -0.55f, 0.72f, float.NaN, 0f, 0.7f), on);
                break;
            case 1:
                // Its hand down and back to its withers, its eyes after it.
                float pat = MathF.Abs(MathF.Sin(time * 7.5f));
                j.Twist += 0.45f * fside * on;
                j.Roll -= 0.16f * fside * on;
                j.Turn = Mix(j.Turn, 0.55f * fside, on);
                j.Nod = Mix(j.Nod, 0.3f, on);
                SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, A(0.5f, 0.38f + 0.14f * pat, 0f, 0.97f), on);
                break;
            case 2:
                j.Twist += 0.75f * fside * on;
                j.Lean -= 0.05f * on;
                j.Turn = Mix(j.Turn, 0.9f * fside, on);
                break;
            default:
                float swing = MathF.Sin((into - 0.5f) * 4.2f);
                j.Turn = Mix(j.Turn, -0.35f * fside, on);
                SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB,
                    bow ? A(-1.3f + 0.2f * swing, 0.45f, 0.1f, 0.9f, -2.9f + 0.45f * swing, 0.2f) : A(-0.9f, 0.30f, 0.05f, 0.85f, -2.6f + 0.35f * swing, 0.1f), on);
                break;
        }
    }

    /// <summary>
    /// A centaur's upper body on its beast, over all it does: it has no hips to move, only the waist it turns at, so what a
    /// person on foot does with those it does there; it keeps itself upright for the most part however the beast rears and
    /// plunges under it, and its front to where the unit faces however the beast is turned. Struck down it goes the way
    /// the beast does, and lies along the ground.
    /// </summary>
    private static void Seated(Skel sk, in Motion m, in Pose standing, float time, int id, ref Pose j, ref Pose g, ref Feel feel)
    {
        var ride = m.Ride;
        if (m.Death is { Seconds: > 0f } death) LiesWithIt(sk, in m, in standing, death, time, id, ref j, ref feel);
        AtTheWaist(ref j);
        AtTheWaist(ref g);
        g.Lean -= RiderKeeps * ride.Tipped;
        g.Roll -= 0.6f * ride.Rolled;
        g.Twist -= ride.Yaw;
        // Running for its life, and cowering: a person on foot goes bent double over its knees, and this one has a horse's
        // shoulders before it.
        float panic = m.Fright.Panic;
        if (panic > 0f)
        {
            const float Bends = 0.3f;
            if (j.Lean > Bends) j.Lean = Mix(j.Lean, Bends + 0.35f * (j.Lean - Bends), panic);
            g.Lean *= 1f - 0.5f * panic;
        }
        // Never further round, or over, than a waist goes.
        j.Twist = Math.Clamp(j.Twist, -1.25f, 1.25f);
        j.Lean = Math.Clamp(j.Lean, -0.6f, 1.15f);
    }

    private static void AtTheWaist(ref Pose p)
    {
        p.Lean += p.HipLean;
        p.Roll += p.HipRoll;
        p.Twist += p.HipTwist + p.Yaw;
        p.HipLean = p.HipRoll = p.HipTwist = p.Yaw = p.X = p.Y = p.Z = 0f;
    }

    /// <summary>
    /// Falling, and fallen: limp at the waist, sunk from the beast's flank to the ground on the side it falls to, the arm
    /// underneath flung out along the ground, the other dropped across its chest, what it holds lying flat. Only knocked down
    /// (<see cref="Motion.Down"/>) it props itself up on that arm till the beast has got its legs under it again.
    /// </summary>
    private static void LiesWithIt(Skel sk, in Motion m, in Pose standing, in Death death, float time, int id, ref Pose j, ref Feel feel)
    {
        float side = m.Ride.Falls, land = StaggerSeconds + FallSeconds;
        float over = Ease(Seg(death.Seconds, 0.6f * StaggerSeconds, land)), down = Ease(Seg(death.Seconds, land - 0.1f, land + 0.14f));
        float r1 = Chance(id, 1), r2 = Chance(id, 2), r3 = Chance(id, 3);
        // Falling to one side (positive: onto its -x side), its head goes the other way at first, then down.
        j.Roll = Mix(j.Roll, side * Mix(-0.22f, 0.24f, down), over);
        j.Tilt = Mix(j.Tilt, side * Mix(-0.15f, 0.2f, down), over);
        j.Lean = Mix(j.Lean, 0.12f + 0.3f * (r1 - 0.3f), down);
        j.Twist = Mix(j.Twist, 0.35f * (r2 - 0.5f), down);
        j.Nod = Mix(j.Nod, 0.15f, down);
        j.Turn = Mix(j.Turn, 0.5f * (r3 - 0.5f), down);
        bool weaponUnder = SideOf(sk.Weapon) * side < 0f;
        var under = A(-2.2f - 0.7f * r2, 0.02f, 0f, 0.92f, float.NaN, 0f, 0.1f);
        var upper = A(-1.15f - 0.5f * r3, -0.35f, -0.3f, 0.82f, float.NaN, 0f, 0.1f);
        // What the weapon hand holds lies along the ground, its head a little down from a hand that is up off it.
        var (wa, fa) = weaponUnder ? (under with { Blade = under.Pitch - 0.35f, Yaw = 0f }, upper) : (upper with { Blade = upper.Pitch + 0.5f, Yaw = -0.3f }, under);
        SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, wa, down);
        SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, fa, down);
        if (m.Down is not { } felled) return;
        float at = time + id * 0.37f, heave = 0.5f + 0.5f * MathF.Sin(at * 7.5f);
        float props = Ease(Seg(felled.Lying, 0.1f, 0.5f)) * (1f - Ease(Seg(felled.Rise, 0.5f, 0.95f)));
        j.Roll = Mix(j.Roll, -side * (0.25f + 0.2f * heave), props);
        j.Lean = Mix(j.Lean, 0.25f + 0.12f * heave, props);
        j.Turn = Mix(j.Turn, 0.5f * MathF.Sin(at * 3.1f), props);
        j.Nod = Mix(j.Nod, -0.1f, props);
        var prop = A(-0.55f, 0.95f, 0f, 0.8f + 0.1f * heave);
        if (weaponUnder) SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, prop with { Blade = -2.4f }, props);
        else SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, prop, props);
        // Up with its beast, and ready again as it is.
        float up = Ease(Seg(felled.Rise, 0.45f, 1f));
        var to = MemoryMarshal.CreateSpan(ref j.FootAX, Pose.Count);
        var from = MemoryMarshal.CreateReadOnlySpan(ref System.Runtime.CompilerServices.Unsafe.AsRef(in standing.FootAX), Pose.Count);
        for (int k = 0; k < Pose.Count; k++) to[k] = Mix(to[k], from[k], up);
        (feel.Body, feel.BodyDamp, feel.Arms, feel.ArmsDamp) = (16f, 0.7f, 14f, 0.6f);
    }
}
