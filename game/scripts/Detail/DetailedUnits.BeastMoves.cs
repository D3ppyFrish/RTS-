using System;
using System.Runtime.InteropServices;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// The telegraphed moves of the bosses that do not go on two legs, in their bodies (see <c>DetailedUnits.Moves.cs</c>,
/// which has the rest and the times they share): the war mammoth rearing to trample, its head to the ground to toss a
/// foe on its tusks and rocking under its archers' volley; the swamp leviathan coiled to lash its tail round it, jaws
/// back for its death roll and its snout in the ground to throw up a wave of mud; the hydra's heads all drawn back
/// together, or held up with venom gathering in their jaws; and the brood mother, who has no legs but her two great
/// arms, flung round on them, shearing with her mandibles and spitting acid. All of them then stand spent for as long
/// as they are cracked open: heads hanging, sides heaving.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>A beast's body in a move: a <see cref="BeastStance"/> and what a blow does not need.</summary>
    private struct BeastBody
    {
        public BeastStance S;
        /// <summary>Its trunk rolled over (towards -x), its back bent (nose and rump towards +x), its tail swung (towards -x), and its weight thrown over to a side (body sizes, towards +x).</summary>
        public float Roll, Bend, Tail, X;

        public static BeastBody Between(in BeastBody a, in BeastBody b, float t) => new()
        {
            S = BeastStance.Between(a.S, b.S, t), Roll = Mix(a.Roll, b.Roll, t), Bend = Mix(a.Bend, b.Bend, t), Tail = Mix(a.Tail, b.Tail, t), X = Mix(a.X, b.X, t),
        };
    }

    private static BeastBody Bb(BeastStance s, float roll = 0f, float bend = 0f, float tail = 0f, float x = 0f) => new() { S = s, Roll = roll, Bend = bend, Tail = tail, X = x };

    /// <summary>What a beast makes of a move that is not known for one: by what it is aimed at.</summary>
    private static MoveLook OfBeasts(MoveLook look) => look switch
    {
        MoveLook.Trample or MoveLook.Toss or MoveLook.Volley or MoveLook.Lash or MoveLook.Wrench or MoveLook.Churn or MoveLook.Bites or MoveLook.Spit => look,
        MoveLook.Sweep or MoveLook.Boughs or MoveLook.Whirl or MoveLook.Tail => MoveLook.Lash,
        MoveLook.Slam or MoveLook.Hammer or MoveLook.Thrust or MoveLook.Shear => MoveLook.Toss,
        MoveLook.Quake or MoveLook.Stamp or MoveLook.Thrash => MoveLook.Trample,
        _ => MoveLook.Churn,
    };

    /// <summary>The three poses of a beast's move: drawn in for it, wound up and held, and as it lands. <paramref name="side"/> (-1 or 1) is the one it goes to.</summary>
    private static void BeastMovePoses(Beast b, MoveLook look, float side, out BeastBody gather, out BeastBody wound, out BeastBody hit)
    {
        switch (look)
        {
            case MoveLook.Trample:
                // Sat back on its haunches with its head tucked; up on its hind legs as high as it goes, trumpeting, its
                // forefeet over whoever is under them; down with all of its weight.
                gather = Bb(Bs(-0.08f, -0.1f, 0.05f, 0.1f, 0.3f, 0.2f, tail: 0.2f));
                wound = Bb(Bs(-0.1f, 0.12f, -0.66f, -0.08f, -0.05f, -0.42f, 1.15f, tail: 0.5f));
                hit = Bb(Bs(0.14f, -0.13f, 0.17f, 0.1f, 0.34f, 0.18f, tail: 0.7f));
                break;
            case MoveLook.Toss:
                // Head right down with its tusks along the ground, haunches up behind it; then heaved up and round.
                gather = Bb(Bs(-0.08f, -0.05f, 0.06f, 0.04f, 0.35f, 0.12f, tail: 0.1f));
                wound = Bb(Bs(-0.2f, -0.12f, 0.2f, 0.1f, 0.62f * Math.Max(0.8f, b.Graze), 0.3f, turn: -0.4f * side, tilt: -0.15f * side, tail: 0.3f), bend: -0.08f * side);
                hit = Bb(Bs(0.36f, 0.08f, -0.3f, -0.12f, -0.62f, -0.5f, 0.28f, 0.6f * side, 0.45f * side, 0.7f), 0.06f * side, 0.1f * side);
                break;
            case MoveLook.Volley:
                // Not its own blow: it stands like a wall under those on its back and is rocked as they loose.
                gather = Bb(Bs(0f, -0.03f, 0.02f, 0.02f, 0.12f, 0.08f));
                wound = Bb(Bs(-0.04f, -0.06f, -0.05f, 0.03f, -0.12f, 0.02f, tail: 0.15f));
                hit = Bb(Bs(-0.09f, -0.04f, -0.09f, 0.02f, 0.1f, 0.12f, tail: 0.3f));
                break;
            case MoveLook.Lash:
                // Coiled up on itself, nose and tail to the one side, as low as it goes; then right round (Lashed), its
                // tail out behind the turn.
                gather = Bb(Bs(0f, -0.06f, 0f, 0.02f, 0.05f, 0f, turn: 0.4f * side), bend: 0.12f * side, tail: -0.3f * side);
                wound = Bb(Bs(-0.02f, -0.13f, 0.02f, 0.05f, 0.1f, 0.05f, turn: 1.15f * side, tail: 0.12f), -0.1f * side, 0.42f * side, -0.95f * side, 0.04f * side);
                hit = Bb(Bs(0.03f, -0.08f, -0.02f, 0f, 0.05f, -0.1f, turn: -0.9f * side, tail: 0.2f), 0.14f * side, -0.36f * side, 1.05f * side);
                break;
            case MoveLook.Wrench:
                // Its head drawn back and up over its shoulders; thrown out with its jaws round its foe (and then rolled
                // from side to side: Wrenched).
                gather = Bb(Bs(-0.06f, -0.06f, 0.02f, 0.05f, -0.05f, -0.08f));
                wound = Bb(Bs(-0.24f, -0.09f, -0.14f, 0.12f, -0.4f, -0.3f, turn: -0.35f * side, tail: 0.2f), bend: -0.14f * side, tail: 0.4f * side);
                hit = Bb(Bs(0.46f, -0.05f, 0.1f, -0.1f, 0.24f, 0.12f, turn: 0.2f * side, tail: 0.3f), tail: -0.3f * side);
                break;
            case MoveLook.Churn:
                // Its snout driven into the ground and shoved along under it, haunches up; then thrown up out of it.
                gather = Bb(Bs(0f, -0.03f, 0.03f, 0.02f, 0.1f, 0.05f));
                wound = Bb(Bs(-0.05f, -0.14f, 0.17f, 0.12f, 0.6f * b.Graze + 0.12f, 0.16f, tail: 0.35f));
                hit = Bb(Bs(0.28f, 0.05f, -0.24f, -0.12f, -0.42f, -0.42f, 0.18f, tail: -0.1f), tail: 0.25f * side);
                break;
            case MoveLook.Bites:
                // Its heads do it (AimNecks): sat well back under them, then thrown forward onto its forelegs.
                gather = Bb(Bs(-0.04f, -0.03f, 0.02f, 0.03f, 0f, 0f, tail: 0.15f));
                wound = Bb(Bs(-0.18f, -0.05f, -0.13f, 0.09f, 0f, 0f, 0.05f, tail: 0.5f));
                hit = Bb(Bs(0.3f, -0.1f, 0.19f, -0.06f, 0f, 0f, tail: 0.9f));
                break;
            default: // Spit.
                gather = Bb(Bs(0f, -0.02f, 0.02f, 0.02f, 0.1f, 0.05f));
                wound = Bb(Bs(-0.12f, 0.02f, -0.2f, 0.06f, -0.2f, -0.2f, 0.05f, tail: 0.4f));
                hit = Bb(Bs(0.18f, -0.03f, 0.07f, -0.06f, 0.2f, -0.1f, tail: 0.5f));
                break;
        }
    }

    /// <summary>When a move's strike starts, before it lands (seconds): what it throws or raises has to get there first.</summary>
    private static float BeastLead(MoveLook look, float windFor) => look switch
    {
        MoveLook.Volley or MoveLook.Churn or MoveLook.Spit or MoveLook.Spray => ThrownBefore(windFor) + 0.05f,
        MoveLook.Trample => 0.17f,
        _ => 0.1f,
    };

    /// <summary>How far (0..1) a boss is taken up with the move it is in, which leaves that much less of it for its ordinary fighting; 0 when it is in none.</summary>
    private static float TakenUp(in Motion m)
    {
        if (!Moving(in m, out _, out float t, out float w)) return 0f;
        if (t < 0f) return Ease(Seg(w * m.WindFor, 0f, 0.2f));
        return 1f - Ease(m.Spent > 0.6f ? Seg(t, m.Spent - 0.35f, m.Spent + 0.15f) : Seg(t, MoveHeld, MoveHeld + MoveBack));
    }

    /// <summary>The side a boss goes to in its move: one of them each time, by turns as near as can be told (it is not said which move this is).</summary>
    private static float MoveSide(int id) => (id & 1) == 0 ? 1f : -1f;

    /// <summary>
    /// A boss on four legs doing one of its moves, put over what <see cref="AimBeast"/> has made of <paramref name="m"/>
    /// as far as it is taken up with it (<see cref="TakenUp"/>): its own feet, pose and what it adds as it whirls.
    /// </summary>
    private static void AimBeastMove(Rig rig, Beast b, in Motion m, float time, int id, float f, ref BeastPose j, ref BeastPose g, ref Feel feel)
    {
        if (f <= 0f || !Moving(in m, out var look, out float t, out float w)) return;
        look = OfBeasts(look);
        float size = rig.Size, leg = b.LegLength, side = MoveSide(id);
        BeastMovePoses(b, look, side, out var gather, out var wound, out var hit);
        float lead = BeastLead(look, m.WindFor);
        BeastBody now;
        if (t < -lead)
        {
            // Drawn in, wound up and held there: that is the warning. It shakes with the strain of it, more as it comes.
            float strain = Seg(w, 0.55f, 1f);
            now = BeastBody.Between(in gather, in wound, Ease(look == MoveLook.Churn ? Seg(w, 0.12f, 0.45f) : Seg(w, 0.2f, 0.6f)));
            float shake = MathF.Sin(time * 33f + id) * strain;
            now.S.Head += 0.03f * shake;
            now.S.Pitch -= 0.02f * strain + 0.006f * shake;
            now.S.Tilt += 0.03f * shake;
            if (look == MoveLook.Trample) now.S.Fore += 0.1f * MathF.Sin(time * 13f + id) * strain;
            if (look == MoveLook.Churn)
            {
                // Ploughing: its head shoved from side to side, its weight behind it.
                float digs = MathF.Sin(time * 9f + id) * Seg(w, 0.3f, 0.5f);
                now.S.Turn += 0.32f * digs;
                now.S.Tilt += 0.12f * digs;
                now.X += 0.02f * digs;
                now.S.Z += 0.03f * MathF.Abs(digs);
            }
            // Heavy: nothing of it is quick until it comes down.
            (feel.Body, feel.BodyDamp, feel.Head, feel.HeadDamp, feel.Arms, feel.ArmsDamp, feel.Root, feel.Legs) = (10f, 0.85f, 9f, 0.8f, 10f, 0.7f, 11f, 13f);
        }
        else if (t < MoveHeld || look == MoveLook.Wrench && t < WrenchSeconds)
        {
            now = hit;
            (feel.Body, feel.BodyDamp, feel.Head, feel.HeadDamp, feel.Arms, feel.ArmsDamp, feel.Root, feel.Legs) = (24f, 0.68f, 24f, 0.6f, 16f, 0.5f, 26f, 30f);
            if (look == MoveLook.Trample)
            {
                // Down from as high as that takes a moment, faster and faster.
                (feel.Body, feel.Legs) = (30f, 34f);
                // It gives as its weight lands on its forelegs, and comes up again.
                now.S.Y += 0.07f * Ease(Seg(t, 0.06f, 0.3f));
            }
            if (look == MoveLook.Volley) now.S.Pitch += 0.05f * MathF.Exp(-6f * Math.Max(0f, t + lead)) * MathF.Sin((t + lead) * 17f);
            if (look == MoveLook.Wrench && t > 0f) Wrenched(t, side, ref now);
            if (look == MoveLook.Spit) now.S.Head += 0.03f * MathF.Sin(time * 41f + id);
        }
        else
        {
            // Spent, for as long as it is cracked open: sunk on its legs, its head hanging, heaving for breath.
            float heave = MathF.Sin(time * 4.6f + id);
            float hangs = b.Necks.Length > 0 ? 0f : Math.Min(0.42f, 0.4f * b.Graze);
            var spent = Bb(Bs(-0.02f, -0.15f + 0.012f * heave, 0.05f, 0.07f + 0.045f * heave, hangs + 0.03f * heave, 0.22f, tail: -0.25f, tilt: 0.05f * MathF.Sin(time * 1.1f + id)),
                0.025f * MathF.Sin(time * 1.3f + id), tail: 0.2f * MathF.Sin(time * 0.9f + id));
            now = m.Spent > 0.6f ? BeastBody.Between(in hit, in spent, Ease(Seg(t, MoveHeld, MoveHeld + 0.4f))) : hit;
            if (look == MoveLook.Wrench && m.Spent <= 0.6f) Wrenched(t, side, ref now);
            (feel.Body, feel.BodyDamp, feel.Head, feel.HeadDamp, feel.Arms, feel.ArmsDamp, feel.Root, feel.Legs) = (8f, 0.8f, 8f, 0.7f, 8f, 0.6f, 10f, 14f);
        }
        // Walking off with its last move hardly over, only its body is still in it.
        float still = 1f - Math.Clamp(m.Stride, 0f, 1f);
        ref readonly var st = ref now.S;
        j.Z += st.Z * size * f * Mix(0.4f, 1f, still);
        j.Y += st.Y * size * f;
        j.X += now.X * size * f;
        j.Pitch = Mix(j.Pitch, st.Pitch, f);
        j.Arch = Mix(j.Arch, st.Arch, f);
        j.Roll = Mix(j.Roll, now.Roll, f);
        j.Bend = Mix(j.Bend, now.Bend, f);
        j.NeckPitch = Mix(j.NeckPitch, st.Neck, f);
        j.HeadPitch = Mix(j.HeadPitch, st.Head, f);
        j.NeckYaw = Mix(j.NeckYaw, st.Turn * 0.5f, f);
        j.HeadYaw = Mix(j.HeadYaw, st.Turn * 0.5f, f);
        j.HeadRoll = Mix(j.HeadRoll, st.Tilt, f);
        j.TailPitch += st.Tail * f;
        j.TailYaw = Mix(j.TailYaw, now.Tail, f);
        var feet = MemoryMarshal.CreateSpan(ref j.FootX0, 12);
        bool mirror = Chance(id, 3) > 0.5f;
        for (int k = 0; k < 4; k++)
        {
            // Square on its feet and a little wider than it stands; the forefeet up off the ground as it rears.
            var rest = b.Leg[k].End;
            var square = b.Square[k];
            float brace = f * still;
            feet[3 * k] = Mix(feet[3 * k], square.X - rest.X + MathF.Sign(square.X) * 0.16f * b.HalfWidth, brace);
            feet[3 * k + 2] = Mix(feet[3 * k + 2], square.Z - rest.Z, brace);
            if (k >= 2 || st.Fore <= 0f) continue;
            float ahead = (k == 0) == mirror ? 1f : 0.8f;
            feet[3 * k + 1] += st.Fore * leg * ahead * f;
            feet[3 * k + 2] += st.Fore * leg * 0.4f * ahead * f;
        }
        if (look == MoveLook.Lash) Lashed(b, t, f, side, ref g);
    }

    /// <summary>Seconds a death roll goes on once the jaws have shut.</summary>
    private const float WrenchSeconds = 0.8f;

    /// <summary>
    /// The death roll, <paramref name="t"/> seconds after its jaws have shut: thrown over to one side and wrenched back
    /// over to the other, its head going further than its body and its tail the other way. (Not right over: it has a
    /// cabin on its back.)
    /// </summary>
    private static void Wrenched(float t, float side, ref BeastBody now)
    {
        float u = Seg(t, 0f, WrenchSeconds);
        float over = MathF.Sin(MathF.Tau * 1.5f * u) * (1f - 0.55f * u) * side;
        now.Roll += 0.72f * over;
        now.S.Tilt += 0.75f * over;
        now.Bend -= 0.2f * over;
        now.S.Turn -= 0.35f * over;
        now.Tail += 0.7f * over;
        now.X -= 0.05f * over;
        now.S.Z -= 0.2f * u;
    }

    /// <summary>
    /// A tail lashed right round: the whole beast flung about after its nose, once, starting as its strike does and carried
    /// past the blow by its own weight; its feet scrabble round under it, one pair and then the other.
    /// </summary>
    private static void Lashed(Beast b, float t, float f, float side, ref BeastPose g)
    {
        const float From = -0.26f, To = 0.46f;
        if (t <= From || t >= To) return;
        float u = Seg(t, From, To);
        float gone = Mix(1f - MathF.Pow(1f - u, 1.7f), Ease(u), 0.45f);
        g.Yaw += side * MathF.Tau * gone * f;
        var steps = MemoryMarshal.CreateSpan(ref g.FootX0, 12);
        for (int k = 0; k < 4; k++)
        {
            float step = MathF.Sin(MathF.Tau * 2f * u + (k is 0 or 3 ? 0f : MathF.PI));
            steps[3 * k + 1] += Math.Max(0f, step) * 0.2f * b.LegLength * f;
        }
    }

    /// <summary>
    /// The necks of a boss with more heads than one in its move (see <see cref="AimNecks"/>): neck <paramref name="n"/> of
    /// <paramref name="b"/>, brought from where it is to where the move has it, as far as <paramref name="f"/>. For its bite
    /// they are all drawn back in a coil together and go in together, each a hair after the last; for its venom they are held
    /// up and apart, throats swelling, and thrown forward as they spit. Spent, they hang.
    /// </summary>
    private static void AimNeckMove(Beast b, int n, in Motion m, float time, int id, float f, ref NeckPose p)
    {
        if (f <= 0f || !Moving(in m, out var look, out float t, out float w)) return;
        look = OfBeasts(look);
        ref readonly var c = ref b.Necks[n];
        float outward = -c.Side, mine = id * 1.3f + n * 2.1f;
        bool spits = look is MoveLook.Spit or MoveLook.Churn or MoveLook.Volley;
        // Each head a little after the one before it, and those at the sides coming in on what is before the one in the middle.
        float late = 0.045f * Mathf.PosMod(n + id, b.Necks.Length), aim = -0.28f * c.Side;
        var gather = new NeckPose { Pitch = -0.1f, UpPitch = 0.12f, HeadPitch = 0.2f, Roll = 0.08f * outward };
        NeckPose wound, hit;
        if (spits)
        {
            wound = new NeckPose { Pitch = -0.3f, UpPitch = -0.12f, HeadPitch = -0.28f, Roll = 0.24f * outward, UpRoll = 0.05f * outward, Yaw = 0.3f * aim };
            hit = new NeckPose { Pitch = 0.42f, UpPitch = 0.3f, HeadPitch = -0.5f, Roll = 0.1f * outward, Yaw = 0.5f * aim, HeadYaw = 0.2f * aim };
        }
        else
        {
            wound = new NeckPose { Pitch = -0.56f, UpPitch = 0.3f, HeadPitch = 0.52f, Roll = 0.24f * outward, Yaw = 0.4f * aim, HeadYaw = 0.3f * aim };
            hit = new NeckPose { Pitch = 1.02f, UpPitch = 0.66f, HeadPitch = -0.76f, Yaw = aim, HeadYaw = 0.2f * aim };
        }
        float lead = BeastLead(look, m.WindFor);
        NeckPose now;
        if (t - late < -lead)
        {
            float strain = Seg(w, 0.5f, 1f);
            now = gather;
            now.Towards(in wound, Ease(Seg(w, 0.18f + 0.06f * n, 0.6f + 0.06f * n)));
            // Weaving as they wait, and shaking; those about to spit swell and sink with each breath they draw.
            now.Roll += 0.05f * MathF.Sin(time * 2.1f + mine) * (1f - strain);
            now.HeadPitch += 0.04f * MathF.Sin(time * 31f + mine) * strain;
            if (spits) now.UpPitch += 0.05f * MathF.Sin(time * 11f + mine);
        }
        else if (t - late < MoveHeld)
        {
            now = hit;
            // What they have closed on is worried; what they spit is swept across the ring.
            now.HeadYaw += (spits ? 0.14f * MathF.Sin((t + lead) * 9f + n) : 0.3f * MathF.Sin(Math.Max(0f, t - late) * 34f + n));
        }
        else
        {
            float heave = MathF.Sin(time * 4.6f + id - 0.5f * n);
            now = hit;
            if (m.Spent > 0.6f)
                now.Towards(new NeckPose
                {
                    Pitch = 0.55f + 0.05f * heave, UpPitch = 0.52f + 0.04f * heave, HeadPitch = 0.12f, Roll = 0.2f * outward,
                    HeadRoll = 0.15f * MathF.Sin(time * 1.1f + mine), HeadYaw = 0.12f * MathF.Sin(time * 0.8f + mine),
                }, Ease(Seg(t - late, MoveHeld, MoveHeld + 0.45f)));
        }
        p.Towards(in now, f);
    }

    /// <summary>A crawler's body in a move: a <see cref="CrawlStance"/> and what a blow does not need.</summary>
    private struct CrawlBody
    {
        public CrawlStance S;
        /// <summary>Its body rolled over (towards -x), its head too, and the first leg on each side lifted (leg lengths) and swung out.</summary>
        public float Roll, HeadRoll, RaiseL, RaiseR;

        public static CrawlBody Between(in CrawlBody a, in CrawlBody b, float t) => new()
        {
            S = CrawlStance.Between(a.S, b.S, t), Roll = Mix(a.Roll, b.Roll, t), HeadRoll = Mix(a.HeadRoll, b.HeadRoll, t),
            RaiseL = Mix(a.RaiseL, b.RaiseL, t), RaiseR = Mix(a.RaiseR, b.RaiseR, t),
        };
    }

    private static CrawlBody Cb(CrawlStance s, float roll = 0f, float headRoll = 0f, float left = 0f, float right = 0f) => new()
    {
        S = s, Roll = roll, HeadRoll = headRoll, RaiseL = left, RaiseR = right,
    };

    private static MoveLook OfCrawlers(MoveLook look) => look switch
    {
        MoveLook.Thrash or MoveLook.Shear or MoveLook.Spray => look,
        MoveLook.Spit or MoveLook.Churn or MoveLook.Volley or MoveLook.Blast or MoveLook.Hurl or MoveLook.Drag => MoveLook.Spray,
        MoveLook.Toss or MoveLook.Wrench or MoveLook.Bites or MoveLook.Slam or MoveLook.Thrust or MoveLook.Hammer => MoveLook.Shear,
        _ => MoveLook.Thrash,
    };

    /// <summary>The three poses of a crawler's move, as <see cref="BeastMovePoses"/> has a beast's.</summary>
    private static void CrawlerMovePoses(MoveLook look, float side, out CrawlBody gather, out CrawlBody wound, out CrawlBody hit)
    {
        float left = side < 0f ? 1f : 0f, right = 1f - left;
        switch (look)
        {
            case MoveLook.Thrash:
                // Crouched; up over one arm with the other raised high, her whole length coiled back behind it; flung
                // right round on it (Thrashed), arms and abdomen out.
                gather = Cb(Cs(0f, -0.12f, 0.04f, 0.1f, 0.05f, spread: 0.3f, turn: 0.2f * side));
                wound = Cb(Cs(-0.1f, 0.14f, -0.24f, -0.2f, -0.1f, spread: 0.4f, turn: 0.75f * side), 0.26f * side, 0f, 0.85f * left, 0.85f * right);
                hit = Cb(Cs(0.06f, -0.16f, 0.08f, 0.1f, 0.3f, spread: 1.3f, turn: -0.6f * side), -0.1f * side, 0.1f * side);
                break;
            case MoveLook.Shear:
                // Her head drawn back between her shoulders and turned on its side; driven out, mandibles first.
                gather = Cb(Cs(-0.06f, -0.04f, -0.04f, -0.05f, 0.08f, spread: 0.2f));
                wound = Cb(Cs(-0.34f, 0.1f, -0.26f, -0.42f, -0.16f, spread: 0.35f, turn: -0.35f * side), 0f, 0.55f * side);
                hit = Cb(Cs(0.55f, -0.14f, 0.24f, 0.34f, 0.32f, spread: 0.5f, turn: 0.25f * side), 0f, -0.65f * side);
                break;
            default: // Spray.
                // Reared on her arms, head thrown back and abdomen drawn in under her; thrown forward over them, the
                // abdomen squeezed up behind.
                gather = Cb(Cs(0f, -0.05f, 0.03f, 0.1f, 0.12f, spread: 0.25f));
                wound = Cb(Cs(-0.16f, 0.16f, -0.42f, -0.4f, -0.42f, spread: 0.4f));
                hit = Cb(Cs(0.22f, -0.04f, 0.08f, 0.1f, 0.42f, spread: 0.45f));
                break;
        }
    }

    /// <summary>A boss on many legs, or on two great arms, doing one of its moves (see <see cref="AimBeastMove"/>).</summary>
    private static void AimCrawlerMove(Rig rig, Crawler c, in Motion m, float time, int id, float f, ref CrawlerPose j, ref CrawlerPose g, ref Feel feel)
    {
        if (f <= 0f || !Moving(in m, out var look, out float t, out float w)) return;
        look = OfCrawlers(look);
        float size = rig.Size, side = MoveSide(id);
        CrawlerMovePoses(look, side, out var gather, out var wound, out var hit);
        float lead = BeastLead(look, m.WindFor);
        CrawlBody now;
        if (t < -lead)
        {
            float strain = Seg(w, 0.55f, 1f), shake = MathF.Sin(time * 35f + id) * strain;
            now = CrawlBody.Between(in gather, in wound, Ease(Seg(w, 0.2f, 0.6f)));
            now.S.Head += 0.035f * shake;
            now.S.Pitch -= 0.02f * strain;
            now.HeadRoll += 0.03f * shake;
            // What is in it for the spitting pumped up through it, faster and faster.
            if (look == MoveLook.Spray) now.S.Abdomen += 0.1f * MathF.Sin(time * 14f + id) * Seg(w, 0.25f, 0.6f);
            if (look == MoveLook.Shear) now.S.Turn += 0.05f * shake;
            (feel.Body, feel.BodyDamp, feel.Head, feel.HeadDamp, feel.Arms, feel.ArmsDamp, feel.Root, feel.Legs) = (10f, 0.85f, 10f, 0.8f, 10f, 0.6f, 11f, 13f);
        }
        else if (t < MoveHeld)
        {
            now = hit;
            // Shut on it: worried from side to side.
            if (look == MoveLook.Shear && t > 0f) (now.S.Turn, now.HeadRoll) = (now.S.Turn + 0.3f * MathF.Sin(t * 32f), now.HeadRoll + 0.15f * MathF.Sin(t * 27f));
            if (look == MoveLook.Spray) now.S.Head += 0.05f * MathF.Sin((t + lead) * 22f);
            (feel.Body, feel.BodyDamp, feel.Head, feel.HeadDamp, feel.Arms, feel.ArmsDamp, feel.Root, feel.Legs) = (24f, 0.66f, 30f, 0.58f, 15f, 0.45f, 26f, 26f);
        }
        else
        {
            float heave = MathF.Sin(time * 4.8f + id);
            var spent = Cb(Cs(0.02f, -0.24f + 0.02f * heave, 0.12f, 0.42f + 0.04f * heave, -0.22f + 0.07f * heave, spread: 0.7f, turn: 0.1f * MathF.Sin(time * 0.9f + id)),
                0.03f * MathF.Sin(time * 1.2f + id), 0.12f * MathF.Sin(time * 0.8f + id));
            now = m.Spent > 0.6f ? CrawlBody.Between(in hit, in spent, Ease(Seg(t, MoveHeld, MoveHeld + 0.4f))) : hit;
            (feel.Body, feel.BodyDamp, feel.Head, feel.HeadDamp, feel.Arms, feel.ArmsDamp, feel.Root, feel.Legs) = (8f, 0.8f, 8f, 0.65f, 8f, 0.55f, 10f, 13f);
        }
        ref readonly var st = ref now.S;
        j.Z += st.Z * size * f;
        j.Y += st.Y * size * f;
        j.Pitch = Mix(j.Pitch, st.Pitch, f);
        j.Roll = Mix(j.Roll, now.Roll, f);
        j.Sway = Mix(j.Sway, st.Turn * 0.5f, f);
        j.HeadPitch = Mix(j.HeadPitch, st.Head, f);
        j.HeadYaw = Mix(j.HeadYaw, st.Turn * 0.6f, f);
        j.HeadRoll = Mix(j.HeadRoll, now.HeadRoll, f);
        j.AbdomenPitch = Mix(j.AbdomenPitch, st.Abdomen, f);
        j.AbdomenYaw = Mix(j.AbdomenYaw, -st.Turn * 0.6f, f);
        j.FrontLift = Mix(j.FrontLift, st.Front, f);
        j.FrontReach = Mix(j.FrontReach, st.Reach, f);
        j.Spread = Mix(j.Spread, st.Spread, f);
        j.RaiseL = Mix(j.RaiseL, now.RaiseL, f);
        j.RaiseR = Mix(j.RaiseR, now.RaiseR, f);
        if (look == MoveLook.Thrash) Thrashed(t, f, side, ref g);
    }

    /// <summary>Flung right round, the arm that was raised coming down after it has swept half the way, the other then taking its turn.</summary>
    private static void Thrashed(float t, float f, float side, ref CrawlerPose g)
    {
        const float From = -0.24f, To = 0.44f;
        if (t <= From || t >= To) return;
        float u = Seg(t, From, To);
        float gone = Mix(1f - MathF.Pow(1f - u, 1.7f), Ease(u), 0.4f);
        g.Yaw -= side * MathF.Tau * gone * f;
        float first = 0.5f * MathF.Sin(MathF.PI * Seg(u, 0f, 0.5f)) * f, second = 0.4f * MathF.Sin(MathF.PI * Seg(u, 0.45f, 0.95f)) * f;
        if (side < 0f) (g.RaiseL, g.RaiseR) = (g.RaiseL + first, g.RaiseR + second);
        else (g.RaiseR, g.RaiseL) = (g.RaiseR + first, g.RaiseL + second);
    }

    /// <summary>The mouths of unit <paramref name="id"/> into <paramref name="at"/> (room for three) when it was drawn on a beast's or a crawler's bones, this frame or the last, and how many it has; 0 for one not drawn so.</summary>
    public int Mouths(int id, Span<Vector3> at)
    {
        if (!_puppets.TryGetValue(id, out var puppet) || puppet.MouthsFrame < _frameNo - 1) return 0;
        (at[0], at[1], at[2]) = (puppet.Mouth, puppet.Mouth1, puppet.Mouth2);
        return puppet.MouthCount;
    }

    /// <summary>The top of what unit <paramref name="id"/> carries on its back (or of its back) when it was drawn on a beast's bones, this frame or the last; false for one not drawn so.</summary>
    public bool PerchOf(int id, out Vector3 at)
    {
        bool drawn = _puppets.TryGetValue(id, out var puppet) && puppet.MouthsFrame >= _frameNo - 1;
        at = drawn ? puppet!.Perch : default;
        return drawn;
    }

    /// <summary>Where the middle of beast <paramref name="id"/>'s body was when it (or what is left of it) was drawn on its bones, this frame or the last; false for one not drawn so.</summary>
    public bool MiddleOf(int id, out Vector3 at)
    {
        bool drawn = _puppets.TryGetValue(id, out var puppet) && puppet.MouthsFrame >= _frameNo - 1;
        at = drawn ? puppet!.Middle : default;
        return drawn;
    }
}
