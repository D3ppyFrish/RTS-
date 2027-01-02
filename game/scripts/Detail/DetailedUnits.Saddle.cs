using System;
using System.Runtime.InteropServices;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// Riders with arms of their own (look only): a rider on a beast's bones (see <see cref="BeastSkeleton"/>) whose two
/// arms, and the lance, sword or axe in one of them, are bones too. It carries its lance upright at a walk and its
/// sword over its shoulder, lowers it as its mount gathers speed and couches it in a charge; fights with cuts and
/// stabs of its own, as varied as a man's on foot, while its mount turns to bring its weapon side to the foe; wards
/// blows off and has its own stopped as fighters on foot do (see <c>DetailedUnits.Parry.cs</c>); raises its shield;
/// holds its weapon high over a foe it has brought down; clings to its mount's neck when its nerve is gone; and
/// lets its arms fall slack as it dies. The same pose numbers and the same springs as a person's arms on foot
/// (<c>DetailedUnits.Skeleton.cs</c>), in the frame of the rider where it sits on its mount.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>Whether riders swing their own arms (<c>--rider-arms=off</c>: in one piece from the saddle up, as they were).</summary>
    public static bool RiderArms = true;

    /// <summary>One arm of a rider in a pose: the same numbers as a person's (see <see cref="Pose"/>).</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct SaddleArm
    {
        public float Pitch, Spread, Sweep, Reach, Elbow, Aim, Blade, Yaw;
        public const int Count = 8;

        /// <summary>This, <paramref name="f"/> of the way to <paramref name="to"/>.</summary>
        public void Towards(in ArmAt to, float f)
        {
            if (f > 0f) SetArm(ref Pitch, ref Spread, ref Sweep, ref Reach, ref Elbow, ref Aim, ref Blade, ref Yaw, in to, f);
        }
    }

    /// <summary>The shortest thing in a rider's hand that is a weapon (sculpt units): less is its fist.</summary>
    private const float LeastHeld = 10f;

    /// <summary>A person's height in the lengths of its back (from the saddle to its neck): how tall a rider would stand.</summary>
    private const float BackShare = 0.37f;

    /// <summary>How high a person's seat is over its feet, in its heights.</summary>
    private const float SeatShare = 0.48f;

    /// <summary>A rider's arms, if they are on bones of their own.</summary>
    private static void MakeSaddle(Beast b, BeastSkeleton s)
    {
        if (b.Rider < 0 || s.Part[(int)BeastBone.RiderWeapon] < 0) return;
        const float u = Sculpt.UnitSize;
        b.Armed = true;
        b.WeaponSide = s.Joint[(int)BeastBone.RiderArm].X < s.Joint[(int)BeastBone.Rider].X ? 0 : 1;
        for (int side = 0; side < 2; side++)
        {
            bool weapon = side == b.WeaponSide;
            int upper = (int)(weapon ? BeastBone.RiderArm : BeastBone.RiderOff), lower = upper + 1;
            float x = SideOf(side);
            var arm = new Limb
            {
                Root = s.Joint[upper] * u, Mid = s.Joint[lower] * u, End = s.End[lower] * u,
                Upper = s.Part[upper], Lower = s.Part[lower], Hand = weapon ? s.Part[(int)BeastBone.RiderWeapon] : -1,
            };
            // As a person's (MakeSkel).
            var d = (arm.End - arm.Root).Normalized();
            var own = Across(ArmPole(x, d, 0f), d, new Vector3(x, 0f, -0.3f));
            var bent = Measure(ref arm, own, 0.12f);
            arm.Way0 = d;
            arm.Swivel0 = MathF.Atan2(d.Dot(own.Cross(bent)), own.Dot(bent));
            arm.Spread = MathF.Asin(Math.Clamp(x * d.X, -1f, 1f));
            arm.Pitch = MathF.Atan2(-d.Z, -d.Y);
            if (arm.Pitch > 1.2f) arm.Pitch -= MathF.Tau;
            arm.Reach = (arm.End - arm.Root).Length() / (arm.L1 + arm.L2);
            b.Arm[side] = arm;
        }
        var held = (s.End[(int)BeastBone.RiderWeapon] - s.Joint[(int)BeastBone.RiderWeapon]) * u;
        b.ItemReach = held.Length();
        b.Holds = b.ItemReach > LeastHeld * u;
        b.ItemAxis = b.ItemReach > 1e-4f ? held / b.ItemReach : new Vector3(0f, 0f, 1f);
        b.ShieldWay = s.Shield;
        b.RiderTall = (b.RiderNeck.Y - b.Seat.Y) / BackShare;
        if (!b.Holds && s.Rider == RiderBlow.Slash) WearSabre(b);
    }

    /// <summary>What a rider with arms of its own fights with (see <see cref="FighterOf"/>): a person as tall as it would stand, lifted into the saddle.</summary>
    private static Fighter? FromTheSaddle(BeastSkeleton s)
    {
        if (!RiderArms || s.Part[(int)BeastBone.RiderWeapon] < 0) return null;
        const float u = Sculpt.UnitSize;
        Vector3 J(BeastBone b) => s.Joint[(int)b] * u;
        var (shoulder, seat) = (J(BeastBone.RiderArm), J(BeastBone.Rider));
        float held = (s.End[(int)BeastBone.RiderWeapon] - s.Joint[(int)BeastBone.RiderWeapon]).Length();
        float arm = J(BeastBone.RiderArm).DistanceTo(J(BeastBone.RiderFore)) + J(BeastBone.RiderFore).DistanceTo(J(BeastBone.RiderWeapon));
        float tall = (J(BeastBone.RiderHead).Y - seat.Y) / BackShare, lift = seat.Y - SeatShare * tall;
        if (held <= LeastHeld && s.Rider == RiderBlow.Slash && Sabres) held = SabreReach * tall / (PersonTall * u);
        return new Fighter(held > LeastHeld, s.Shield != Vector3.Zero, tall, arm, held * u, shoulder.X < seat.X ? -1f : 1f,
            shoulder.Y - lift, MathF.Abs(shoulder.X - seat.X), lift, seat.Z, true, s.Rider == RiderBlow.Lance);
    }

    // ---- What it aims for --------------------------------------------------------------------------------

    /// <summary>How far a mount turns to bring its rider's weapon side to its foe (radians): a horse further than one that bites and gores for itself.</summary>
    private static float TurnsOut(Beast b) => b.Blow == BeastBlow.Ridden ? 0.34f : 0.2f;

    /// <summary>
    /// A rider's blow: standing ready between blows, wound up for it, and as it lands, as if its weapon were in the hand
    /// on the +x side (see <see cref="Guard2"/>; <see cref="Guard2.Roll"/>: leaning out of the saddle to the weapon's
    /// side). A lance's line is given from the way its foe lies (see <see cref="AimSaddle"/>), a sword's from its chest.
    /// </summary>
    private static void SaddleBlows(Beast b, int stroke, bool finisher, in ArmAt rein, out Guard2 ready, out Guard2 wound, out Guard2 hit)
    {
        // Its reins gathered in as it winds up, and given as it goes in.
        var gathered = rein with { Reach = rein.Reach * 0.82f, Pitch = rein.Pitch + 0.25f };
        var given = rein with { Reach = Math.Min(0.98f, rein.Reach * 1.12f), Pitch = rein.Pitch - 0.2f };
        if (b.Riding == RiderBlow.Lance)
        {
            // Under its arm, drawn back past its hip and driven in with its whole body behind it; over its shoulder,
            // stabbed down; or leaning far out of the saddle, low.
            ready = G(0.22f, 0.06f, A(-0.45f, 0.16f, 0.05f, 0.70f, -1.45f, -0.16f, 0.1f), rein);
            if (finisher)
            {
                wound = G(0.50f, -0.30f, A(-2.95f, 0.30f, 0.20f, 0.92f, -1.0f, -0.10f, 0.4f), gathered, roll: 0.05f);
                hit = G(-0.45f, 0.58f, A(-1.25f, 0.05f, -0.15f, 1.0f, -0.80f, -0.16f), given, roll: 0.22f);
            }
            else if (stroke % 3 == 1)
            {
                wound = G(0.55f, -0.18f, A(-2.55f, 0.45f, 0.30f, 0.72f, -1.20f, -0.14f, 0.6f), gathered);
                hit = G(-0.40f, 0.42f, A(-1.45f, 0.05f, -0.12f, 1.0f, -1.05f, -0.18f, 0.3f), given, roll: 0.12f);
            }
            else
            {
                bool low = stroke % 3 == 2;
                wound = G(0.58f, -0.16f, A(0.35f, 0.18f, 0f, 0.62f, -1.42f, -0.14f), gathered, roll: low ? 0.12f : 0f);
                hit = low
                    ? G(-0.42f, 0.44f, A(-1.0f, 0.10f, -0.05f, 1.0f, -1.28f, -0.14f), given, roll: 0.36f)
                    : G(-0.38f, 0.38f, A(-1.2f, 0.02f, -0.12f, 1.0f, -1.20f, -0.18f), given, roll: 0.1f);
            }
            return;
        }
        // A sword or an axe: held up by its head; cut down on its weapon's side as it leans out after it; brought back
        // the other way across its mount's neck; or both stirrups stood in and straight down.
        ready = G(0.18f, 0.03f, A(-1.45f, 0.40f, 0.10f, 0.66f, -3.25f, 0.1f, 0.3f), rein);
        if (finisher || stroke % 3 == 2)
        {
            wound = G(0.35f, finisher ? -0.32f : -0.22f, A(-3.15f, 0.25f, 0.10f, 0.92f, -4.5f), gathered, roll: 0.04f);
            hit = G(-0.35f, finisher ? 0.66f : 0.48f, A(-1.1f, 0.08f, -0.15f, 1.0f, -1.05f), given, roll: finisher ? 0.3f : 0.2f);
        }
        else if (stroke % 3 == 1)
        {
            wound = G(-0.65f, 0.02f, A(-2.05f, -0.30f, -0.80f, 0.62f, -3.3f, -1.1f, 0.5f), gathered, roll: -0.08f);
            hit = G(0.42f, 0.32f, A(-1.25f, 0.45f, 0.45f, 1.0f, -1.40f, 0.45f), given, roll: 0.26f);
        }
        else
        {
            wound = G(0.68f, -0.16f, A(-2.75f, 0.50f, 0.45f, 0.86f, -4.0f, 0.3f), gathered, roll: -0.05f);
            hit = G(-0.45f, 0.38f, A(-1.05f, 0.18f, -0.25f, 1.0f, -1.15f, -0.25f), given, roll: 0.38f);
        }
    }

    /// <summary>A rider's upper body in its blow now, on the same clock as its mount's (<c>BeastStriking</c>) and a man's on foot (<c>Striking</c>).</summary>
    private static Guard2 SaddleStriking(Beast b, in Motion m, in ArmAt rein, float time, int id, ref Feel feel)
    {
        float period = Math.Max(0.3f, m.Period);
        float beat = Mathf.Sin(time * 4.3f + id * 1.7f);
        float wind = Math.Min(0.44f, 0.42f * period), follow = Math.Min(0.46f, 0.44f * period);
        const float Lead = 0.07f, Hold = 0.11f;
        var style = b.Riding == RiderBlow.Lance ? Strike.Thrust : Strike.Swing;
        int next = m.Blow + 1;
        Guard2 ready, wound, hit;
        if (m.Since < follow && (m.Since < Hold || m.Until > wind))
        {
            SaddleBlows(b, m.Blow + id, m.Blow == m.Finisher, in rein, out ready, out wound, out hit);
            if (m.Stopped == m.Blow + 1)
            {
                // Stopped on a weapon or a shield: it bounces back off that.
                var mine = m;
                mine.Style = style;
                var (tail, loose) = (feel.Arms, feel.ArmsDamp);
                var back = Bounced(in mine, in ready, in wound, in hit, follow, ref feel);
                (feel.Hands, feel.HandsDamp, feel.Arms, feel.ArmsDamp) = (feel.Arms, feel.ArmsDamp, tail, loose);
                return back;
            }
            if (m.Since < Hold)
            {
                (feel.Hands, feel.HandsDamp) = (40f, 0.6f);
                return hit;
            }
            return Guard2.Between(hit, ready, Ease(Seg(m.Since, Hold, follow)));
        }
        SaddleBlows(b, next + id, next == m.Finisher, in rein, out ready, out wound, out hit);
        ready.W = ready.W with { Pitch = ready.W.Pitch + 0.04f * beat, Blade = ready.W.Blade + 0.05f * beat };
        ready.Lean += 0.014f * beat;
        if (m.Until <= 0f) return Guard2.Between(ready, wound, 0.55f);
        if (m.Until <= Lead)
        {
            (feel.Hands, feel.HandsDamp) = (40f, 0.6f);
            return m.Stopped == next + 1 ? StoppedAt(in wound, in hit, style) : hit;
        }
        if (m.Until <= wind) return Guard2.Between(ready, wound, Ease(Seg(wind - m.Until, 0f, (wind - Lead) * 0.85f)));
        return ready;
    }

    /// <summary>
    /// A rider's upper body and arms as it rides and as it fights: how it carries its weapon at each gait, what it does
    /// with itself while its mount stands, the lance couched in a charge, and its blows. What befalls it comes after
    /// (<see cref="ArmsInSaddle"/>).
    /// </summary>
    private static void AimSaddle(Beast b, in Motion m, float time, int id, float phase, in Pace pace, ref BeastPose j, ref BeastPose g, ref Feel feel)
    {
        float s = Math.Clamp(m.Stride, 0f, 1f), still = 1f - s, wside = SideOf(b.WeaponSide);
        ref var w = ref j.Weapon;
        ref var o = ref j.Off;
        ref var restW = ref b.Arm[b.WeaponSide];
        ref var restO = ref b.Arm[1 - b.WeaponSide];
        var rein = new ArmAt(restO.Pitch, restO.Spread, 0f, restO.Reach);
        o.Towards(rein, 1f);
        w.Towards(new ArmAt(restW.Pitch, restW.Spread, 0f, restW.Reach), 1f);
        bool lance = b.Riding == RiderBlow.Lance;
        float trotting = s * Math.Clamp(pace.Gait, 0f, 1f), bounding = s * (b.TwoLegged ? 0.6f * Math.Clamp(pace.Gait, 0f, 1f) : Math.Clamp(pace.Gait - 1f, 0f, 2f) / 2f);
        if (b.Holds)
        {
            // Upright, its foot by the stirrup, or the blade laid back over its shoulder; tipped forward, or held out low
            // behind, as it gallops.
            var carried = lance ? A(-0.62f, 0.20f, 0.05f, 0.74f, -2.95f, 0.06f) : A(-1.05f, 0.06f, -0.15f, 0.50f, -3.95f, 0.15f);
            var running = lance ? A(-0.60f, 0.16f, 0f, 0.70f, -2.30f, 0f) : A(-0.25f, 0.42f, 0.15f, 0.85f, -2.15f, 0.25f);
            w.Towards(ArmAt.Between(in carried, in running, bounding), 1f);
        }
        if (s > 0f)
        {
            // Its weapon and its rein hand give with the gait, a little after its body.
            float u = phase / MathF.Tau;
            float beat = MathF.Sin(2f * MathF.Tau * u - 1.9f) * (1f - 0.6f * bounding) + MathF.Sin(MathF.Tau * u - 1.7f) * bounding;
            float share = s * (1f - 0.7f * m.Charge);
            g.Weapon.Blade = (0.035f + 0.03f * trotting) * beat * share;
            g.Weapon.Pitch = 0.05f * beat * share;
            g.Off.Pitch = 0.07f * MathF.Sin(2f * MathF.Tau * u - 0.9f) * s;
            g.Off.Reach = 0.04f * MathF.Sin(2f * MathF.Tau * u - 0.3f) * s;
        }
        float calm = still * (1f - m.Fight) * (1f - m.Flourish) * (1f - m.Guard);
        if (calm > 0f) IdleInSaddle(b, lance, time, id, calm, in rein, ref j);
        // Riding down a foe: the lance couched and levelled at it, the sword's point held out over its mount's ears, and
        // itself down behind it, out of the saddle.
        float charge = Ease(Math.Clamp(m.Charge, 0f, 1f)) * (1f - m.Fight);
        if (charge > 0f && b.Holds)
        {
            w.Towards(lance ? A(-0.38f, 0.15f, 0.02f, 0.66f, -1.5f, -0.14f, 0.15f) : A(-1.42f, 0.30f, 0.05f, 0.95f, -1.72f, -0.08f), charge);
            j.RiderPitch = Mix(j.RiderPitch, lance ? 0.20f : 0.30f, charge);
            j.RiderYaw = Mix(j.RiderYaw, (lance ? 0.2f : -0.3f) * wside, charge);
            j.RiderHeadYaw = Mix(j.RiderHeadYaw, (lance ? -0.18f : 0.26f) * wside, charge);
            // Level whatever its body does over its mount's back.
            w.Blade -= (j.RiderPitch + (lance ? 0.12f : 0f)) * charge;
            w.Yaw -= wside * j.RiderYaw * charge;
        }
        if (m.Fight > 0f)
        {
            float f = m.Fight;
            var st = SaddleStriking(b, in m, in rein, time, id, ref feel);
            // Its mount turned to bring its weapon to the foe, and looking round at it.
            float out_ = -wside * TurnsOut(b) * f * still;
            j.Yaw += out_;
            bool jaws = b.Blow != BeastBlow.Ridden;
            j.NeckYaw -= (jaws ? 0.6f : 0.35f) * out_;
            j.HeadYaw -= (jaws ? 0.4f : 0.25f) * out_;
            float yaw = wside * st.Twist - 0.7f * out_;
            j.RiderPitch = Mix(j.RiderPitch, st.Lean, f);
            j.RiderYaw = Mix(j.RiderYaw, yaw, f);
            j.RiderRoll = Mix(j.RiderRoll, -wside * st.Roll, f);
            // Its eyes stay on its foe, down below it.
            j.RiderHeadPitch = Mix(j.RiderHeadPitch, 0.1f - 0.6f * st.Lean, f);
            j.RiderHeadYaw = Mix(j.RiderHeadYaw, Math.Clamp(-out_ - yaw, -1f, 1f), f);
            if (b.Holds)
            {
                // A lance points at the foe however its bearer leans and turns behind it.
                if (lance) st.W = st.W with { Blade = st.W.Blade - st.Lean, Yaw = st.W.Yaw + wside * (-out_ - yaw) };
                w.Towards(st.W, f);
            }
            o.Towards(st.F, f);
        }
        if (m.Death != null || !b.Holds) return;
        // A blow warded off with the weapon, and the weapon turned to where it meets the foe's.
        if (m.Ward > 0f)
        {
            w.Towards(A(-1.3f, 0.12f, -0.1f, 0.62f, -2.5f, -0.3f, 0.25f), m.Ward);
            j.RiderPitch -= 0.05f * m.Ward + 0.14f * m.Knock;
            j.RiderYaw -= 0.14f * wside * m.Ward;
            j.RiderHeadPitch -= 0.1f * m.Knock;
            feel.Hands = Math.Max(feel.Hands, 30f);
        }
        j.Parry = Math.Max(j.Parry, m.HandTo);
        j.Meet = m.Meet;
        if (m.Stopped != 0 && m.HandTo > 0f) feel.Hands = Math.Max(feel.Hands, StopSnap);
    }

    /// <summary>
    /// What a rider does with itself while its mount stands, each in its own time: pats its mount's neck, looks out from
    /// under its hand, turns in the saddle to look behind it, or works its weapon arm loose.
    /// </summary>
    private static void IdleInSaddle(Beast b, bool lance, float time, int id, float calm, in ArmAt rein, ref BeastPose j)
    {
        float every = 9f + 6f * Chance(id, 31), lasts = 3.2f;
        float at = time + Chance(id, 32) * every;
        float into = at % every;
        if (into > lasts) return;
        float on = Ease(Seg(into, 0f, 0.7f)) * (1f - Ease(Seg(into, lasts - 0.7f, lasts))) * calm;
        int what = (int)(Chance(id + (int)(at / every) * 7919, 33) * 3.99f);
        bool shield = b.ShieldWay != Vector3.Zero;
        float wside = SideOf(b.WeaponSide);
        ref var o = ref j.Off;
        ref var w = ref j.Weapon;
        // With a shield on that arm there is no patting and no shading its eyes.
        if (shield && what < 2) what += 2;
        switch (what)
        {
            case 0:
                // Down over the neck, patting it.
                float pat = MathF.Abs(MathF.Sin(time * 7.5f));
                j.RiderPitch += 0.30f * on;
                j.RiderRoll += 0.10f * wside * on;
                j.RiderHeadPitch += 0.12f * on;
                o.Towards(A(-1.05f - 0.16f * pat, 0.06f, 0.05f, 0.99f), on);
                break;
            case 1:
                // Under its hand, from one side to the other.
                j.RiderPitch -= 0.05f * on;
                j.RiderHeadYaw = Mix(j.RiderHeadYaw, 0.55f * MathF.Sin((into - 1f) * 1.9f), on);
                j.RiderHeadPitch = Mix(j.RiderHeadPitch, -0.08f, on);
                o.Towards(A(-2.25f, 0.12f, -0.55f, 0.72f, float.NaN, 0f, 0.7f), on);
                break;
            case 2:
                // Round in the saddle to see what is behind it, on its rein hand's side.
                j.RiderYaw += -0.55f * wside * on;
                j.RiderHeadYaw = Mix(j.RiderHeadYaw, -0.95f * wside, on);
                break;
            default:
                // Its weapon swung forward and back to loosen its arm.
                if (!b.Holds) break;
                float swing = MathF.Sin((into - 0.5f) * 4.2f);
                w.Towards(lance ? A(-0.9f, 0.30f, 0.05f, 0.85f, -2.6f + 0.35f * swing, 0.1f) : A(-1.3f, 0.45f, 0.15f, 0.9f, -2.6f + 0.8f * swing, 0.2f), on);
                j.RiderHeadYaw = Mix(j.RiderHeadYaw, 0.35f * wside, on);
                break;
        }
    }

    /// <summary>A rider's arms in what befalls it: its shield up, rocked by a blow, its weapon high over a foe, ducking, in flight, ailing, burning, falling.</summary>
    private static void ArmsInSaddle(Beast b, in Motion m, float time, int id, ref BeastPose j, ref Feel feel)
    {
        ref var w = ref j.Weapon;
        ref var o = ref j.Off;
        bool lance = b.Riding == RiderBlow.Lance, shield = b.ShieldWay != Vector3.Zero;
        float guard = Math.Max(m.Guard, m.Jolt), wside = SideOf(b.WeaponSide);
        if (b.Draws) ReachForSabre(b, ref j, ref feel);
        if (guard > 0f)
            // Between it and the blow, turned to the front; knocked back at it as it stops one.
            o.Towards(new ArmAt(-1.25f + 0.3f * m.Jolt, -0.05f, -0.45f, 0.66f - 0.2f * m.Jolt, shield ? -MathF.PI / 2f : float.NaN), shield ? guard : 0.5f * guard);
        if (m.Flinch > 0f)
        {
            // Thrown about after its body.
            o.Spread += 0.35f * m.Flinch;
            o.Pitch -= 0.3f * m.Flinch;
            w.Spread += 0.3f * m.Flinch;
            if (b.Holds) w.Blade -= 0.35f * m.Flinch * m.FlinchZ;
        }
        if (m.Flourish > 0f && b.Holds)
        {
            // High over its head, pumped; its reins hauled in as its mount rears.
            float pump = MathF.Sin(time * 11f + id);
            w.Towards(lance ? A(-2.75f + 0.1f * pump, 0.25f, 0.1f, 0.96f, -3.3f + 0.1f * pump, 0.1f) : A(-2.9f + 0.1f * pump, 0.25f, 0.1f, 0.97f, -3.2f + 0.12f * pump, 0.1f), m.Flourish);
            o.Pitch += 0.35f * m.Flourish;
            o.Reach = Mix(o.Reach, 0.6f, m.Flourish);
        }
        // Down along its mount's neck through a door, what it holds pointed ahead of it.
        if (m.Climb.Duck > 0f && m.Death == null && b.Holds) w.Towards(lance ? A(-0.9f, 0.1f, 0f, 0.75f, -2.45f, 0f) : A(-1.1f, 0.1f, 0f, 0.7f, -2.5f, 0f), m.Climb.Duck);
        float fled = Math.Clamp(m.Fright.Panic, 0f, 1f);
        if (fled > 0f && m.Death == null)
        {
            // An arm round its mount's neck, its weapon bouncing behind it, forgotten.
            float shake = MathF.Sin(time * 13f + id);
            o.Towards(A(-1.15f, -0.12f, -0.2f, 0.97f), fled);
            if (b.Holds) w.Towards(A(-0.35f, 0.55f, 0.2f, 0.82f, -2.55f - 0.18f * shake, 0.5f), fled);
        }
        if (m.Ail.Any && m.Death == null && m.Down == null && m.Fight < 0.5f)
        {
            // Hugging itself in the cold.
            float cold = Math.Clamp(m.Ail.Cold, 0f, 1f);
            if (!shield) o.Towards(A(-1.0f, -0.15f, -0.9f, 0.45f), 0.8f * cold);
        }
        if (m.Burn.Fire > 0f && m.Death == null)
        {
            // Beating at the flames on itself with its free hand.
            float beat = MathF.Sin(time * 15f + id);
            o.Towards(A(-0.8f + 0.25f * beat, 0.1f + 0.1f * beat, -0.75f, 0.52f), Math.Clamp(m.Burn.Fire, 0f, 1f) * (1f - m.Fight));
        }
        // Slack: its arms down to the ground it falls to, what it holds along it.
        float limp = Math.Clamp(j.Loose, 0f, 1f);
        if (limp > 0f)
        {
            // The side of it that comes down (see PlaceBeast), from the arm's own.
            float side = -FallsTo(id), r = Chance(id, 34);
            float droopW = side * wside > 0f ? 0.25f : -0.7f, droopO = side * wside > 0f ? -0.7f : 0.25f;
            w.Towards(new ArmAt(-1.3f - 0.9f * r, droopW, 0f, 0.93f, b.Holds ? -1.35f - 1.1f * r : float.NaN, droopW * 0.25f), limp);
            o.Towards(new ArmAt(-0.7f - 1.2f * Chance(id, 35), droopO, 0f, 0.9f), limp);
            (feel.Hands, feel.HandsDamp) = (9f, 0.4f);
        }
    }

    /// <summary>A rig looked at (--lab=bend): a rider's arms put through their range, one and then the other, and its weapon turned right round.</summary>
    private static void ExerciseArms(Beast b, float t, ref BeastPose j)
    {
        for (int k = 0; k < 2; k++)
        {
            ref var a = ref (k == 0 ? ref j.Weapon : ref j.Off);
            float u = Math.Clamp((t - 2.5f * k) / 2.5f, 0f, 1f);
            if (u <= 0f || u >= 1f) continue;
            float on = Math.Min(1f, 6f * Math.Min(u, 1f - u)), round = MathF.Tau * u;
            a.Towards(new ArmAt(-1.5f + 1.4f * MathF.Cos(round), 0.35f + 0.45f * MathF.Sin(round), 0f, 0.8f + 0.18f * MathF.Sin(2f * round),
                k == 0 && b.Holds ? -3.1f + 1.6f * MathF.Sin(round) : float.NaN, 0.5f * MathF.Sin(round)), on);
        }
    }

    // ---- Placing them ------------------------------------------------------------------------------------

    /// <summary>Where the weapon hand of the rider being drawn goes to ward, and where its weapon meets a foe's (in the world, metres).</summary>
    private Vector3 _saddleHand, _saddleMeet;

    /// <summary>What a rider holds takes the line it is given at once while none of its aim shows, as a person's does: it does not swing there from where it last was.</summary>
    private static void TakeLine(Puppet puppet, in BeastPose want)
    {
        ref var at = ref puppet.Beast;
        ref var vel = ref puppet.BeastVel;
        if (at.Weapon.Aim < 0.02f) (at.Weapon.Blade, at.Weapon.Yaw, vel.Weapon.Blade, vel.Weapon.Yaw) = (want.Weapon.Blade, want.Weapon.Yaw, 0f, 0f);
        if (at.Off.Aim < 0.02f) (at.Off.Blade, at.Off.Yaw, vel.Off.Blade, vel.Off.Yaw) = (want.Off.Blade, want.Off.Yaw, 0f, 0f);
    }

    /// <summary>Where a rider's hand goes to ward and where the blades meet, followed from frame to frame as a person's on foot (<c>AddSkel</c>).</summary>
    private void FollowHands(Beast b, Puppet puppet, in Motion m, in BeastPose pose, float yaw, bool fresh)
    {
        var ahead = new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw));
        var hand = m.HandAt - ahead * (0.11f * b.RiderTall * m.Knock) - Vector3.Up * (0.02f * b.RiderTall * m.Knock);
        var meet = m.MeetAt - (m.Ward > 0f ? ahead * (0.07f * b.RiderTall * m.Knock) : Vector3.Zero);
        float keep = fresh ? 0f : MathF.Exp(-_delta * 30f);
        puppet.HandAt = pose.Parry < 0.03f ? hand : hand.Lerp(puppet.HandAt, keep);
        puppet.MeetAt = pose.Meet < 0.03f ? meet : meet.Lerp(puppet.MeetAt, keep);
    }

    /// <summary>
    /// A rider's arms, its body turned <paramref name="rider"/> about <paramref name="seat"/>: each hand where the pose
    /// puts it from its shoulder, or where a blow is stopped, the elbow where it must be, and what it holds turned at
    /// the wrist, as a person's on foot (<c>PlaceSkel</c>). <paramref name="root"/> and <paramref name="at"/>: its
    /// mount in the world.
    /// </summary>
    private void PlaceSaddle(Beast b, in BeastPose j, in M3 rider, Vector3 seat, in M3 root, Vector3 at, Span<M3> turn, Span<Vector3> joint, Puppet? note)
    {
        for (int side = 0; side < 2; side++)
        {
            ref var arm = ref b.Arm[side];
            var shoulder = seat + rider.Of(arm.Root - b.Seat);
            joint[arm.Upper] = shoulder;
            if (!RiderArms)
            {
                // In one piece with its body.
                turn[arm.Upper] = turn[arm.Lower] = rider;
                joint[arm.Lower] = seat + rider.Of(arm.Mid - b.Seat);
                if (arm.Hand >= 0) (turn[arm.Hand], joint[arm.Hand]) = (rider, seat + rider.Of(arm.End - b.Seat));
                continue;
            }
            bool weapon = side == b.WeaponSide;
            ref readonly var p = ref (weapon ? ref j.Weapon : ref j.Off);
            float x = SideOf(side), length = arm.L1 + arm.L2;
            var way = Way(p.Pitch, p.Spread, p.Sweep, x);
            float reach = Math.Clamp(p.Reach, 0.25f, 1f), raise = p.Elbow, aim = Math.Clamp(p.Aim, 0f, 1f);
            float parry = weapon && b.Holds ? Math.Clamp(j.Parry, 0f, 1f) : 0f, meets = weapon && b.Holds ? Math.Clamp(j.Meet, 0f, 1f) : 0f;
            if (parry > 0.001f)
            {
                var to = rider.T().Of(root.T().Of(_saddleHand - at) - shoulder);
                float far = to.Length();
                var mixed = far > 1e-4f ? way.Lerp(to / far, parry) : way;
                if (mixed.LengthSquared() > 1e-4f)
                {
                    way = mixed.Normalized();
                    reach = Mix(reach, Math.Clamp(far / length, 0.3f, 0.99f), parry);
                }
            }
            var other = new Vector3(x, 0f, -0.3f);
            var perp = Across(ArmPole(x, way, raise), way, other);
            // Near how it is modelled, its elbow where the model has it.
            float swivel = arm.Swivel0 * Mathf.SmoothStep(0.5f, 0.95f, way.Dot(arm.Way0)) * (1f - Math.Min(1f, Math.Abs(raise)));
            Vector3 d1, d2, n;
            if (!weapon && b.ShieldWay != Vector3.Zero && aim > 0.001f)
            {
                // A shield is turned to face where the pose says by swinging the elbow round.
                Solve(way * (reach * length), arm.L1, arm.L2, Swung(perp, way, swivel), other, out d1, out d2, out n);
                var faces = Frame(d2, n).Times(arm.LowerRest).Of(b.ShieldWay);
                var want = Way(p.Blade, 0f, p.Yaw, x);
                var fp = faces - way * faces.Dot(way);
                var wp = want - way * want.Dot(way);
                if (fp.LengthSquared() > 0.01f && wp.LengthSquared() > 0.01f)
                    swivel += Math.Clamp(MathF.Atan2(way.Dot(fp.Cross(wp)), fp.Dot(wp)), -2.4f, 2.4f) * aim;
            }
            Solve(way * (reach * length), arm.L1, arm.L2, Swung(perp, way, swivel), other, out d1, out d2, out n);
            var upper = rider.Times(Frame(d1, n).Times(arm.UpperRest));
            var foreIn = Frame(d2, n).Times(arm.LowerRest);
            var fore = rider.Times(foreIn);
            var elbow = shoulder + upper.Of(arm.Mid - arm.Root);
            turn[arm.Upper] = upper;
            turn[arm.Lower] = fore;
            joint[arm.Lower] = elbow;
            var wrist = elbow + fore.Of(arm.End - arm.Mid);
            if (note != null && !weapon) note.Free = at + root.Of(wrist);
            if (arm.Hand < 0) continue;
            var hand = fore;
            if (aim > 0.001f || meets > 0.001f)
            {
                // Turned about the elbow's hinge as far as that goes, then the rest of the way the short way round.
                var carried = foreIn.Of(b.ItemAxis);
                var want = aim > 0.001f ? Way(p.Blade, 0f, p.Yaw, x) : carried.Normalized();
                if (meets > 0.001f)
                {
                    var through = rider.T().Of(root.T().Of(_saddleMeet - at) - wrist);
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
                hand = rider.Times(M3.FromQuat(q).Times(foreIn));
            }
            turn[arm.Hand] = hand;
            joint[arm.Hand] = wrist;
            if (b.Draws) (_sabreFist, _sabreGrip) = (root.Times(hand), at + root.Of(wrist));
            if (note == null) continue;
            note.Grip = note.Fist = at + root.Of(wrist);
            note.Blade = b.Holds ? root.Of(hand.Of(b.ItemAxis)) : Vector3.Zero;
            note.HandsFrame = _frameNo;
            if (b.Holds) (note.Tip, note.TipFrame) = (note.Grip + note.Blade * b.ItemReach, _frameNo);
        }
        if (b.Draws && RiderArms) (_sabreBody, _sabreSeat) = (root.Times(rider), at + root.Of(seat));
        if (note != null && RiderArms) note.Breast = at + root.Of(seat + rider.Of((b.RiderNeck - b.Seat) * 0.7f));
    }

    // ---- For scripted tests ------------------------------------------------------------------------------

    private long _riderCharges, _riderCuts, _riderStabs, _riderWards, _riderStops;
    private int _riderArmsNow;

    /// <summary>For scripted tests: the riders drawn with arms of their own in the last frame.</summary>
    public int ArmedRiders { get; private set; }

    /// <summary>
    /// For scripted tests: <c>rider_arms</c> (the riders drawn with arms of their own in the last frame), and the frames one
    /// was drawn with its weapon levelled in a charge (<c>rider_charges</c>), winding up or landing a cut or a stab of
    /// its own (<c>rider_cuts</c>, <c>rider_stabs</c>), warding a blow off (<c>rider_wards</c>) and having one of its
    /// own stopped (<c>rider_stops</c>); <c>sabres_drawn</c> and <c>sabres_sheathed</c>: the times one took its sabre out and put it back.
    /// </summary>
    public string DescribeSaddles() =>
        $"rider_arms={ArmedRiders} rider_charges={_riderCharges} rider_cuts={_riderCuts} rider_stabs={_riderStabs} rider_wards={_riderWards} rider_stops={_riderStops} "
        + $"sabres_drawn={_sabresDrawn} sabres_sheathed={_sabresSheathed}";

    private void CountSaddle(Beast b, in Motion m)
    {
        _riderArmsNow++;
        if (m.Death != null || !b.Holds) return;
        if (m.Ward > 0.5f) _riderWards++;
        if (m.Stopped != 0 && m.HandTo > 0.5f) _riderStops++;
        if (m.Fight > 0.5f && (m.Since < 0.3f || m.Until > 0f && m.Until < 0.3f))
        {
            if (b.Riding == RiderBlow.Lance) _riderStabs++; else _riderCuts++;
        }
        else if (m.Charge > 0.5f && m.Fight < 0.5f) _riderCharges++;
    }
}
