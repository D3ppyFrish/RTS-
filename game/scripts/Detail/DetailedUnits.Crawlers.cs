using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// How models on many legs move (see <see cref="CrawlerSkeleton"/>): the Deepfolk's ants, the giant spider, the
/// giant crab. As for a beast on four legs (<see cref="PlaceBeast"/>), what one is doing is turned into a pose it
/// aims for (<see cref="AimCrawler"/>, a <see cref="CrawlerPose"/>): how its body is tipped and where it is over
/// its feet, how its head and its abdomen are carried, how high its front legs and its claws are lifted. The pose it
/// is drawn in follows on springs, and each leg is then worked out from it (<see cref="PlaceCrawler"/>): two bones
/// between where it joins the body and its foot, so its knee folds as it must.
///
/// It walks as insects do: every other leg down one side with the legs between them on the other, three at a time
/// for six legs and four for eight, each set carrying it while the other swings forward; a foot on the ground stays
/// where it is put, so nothing slides (<see cref="Step"/>). However many legs the model has on each side, they take
/// turns from the front back. Its body rocks from one set to the other and snakes a little, and its abdomen trails
/// behind on a looser spring. Standing, it breathes with its abdomen, looks about, and drums its front feet now
/// and then. It fights as its kind does (<see cref="CrawlerBlow"/>): an ant draws back low and darts in behind its
/// jaws, a spitter rears and throws its head forward, a spider rears with its front legs high and brings them
/// down, a crab lifts its claws wide and snaps them shut. Struck, it is knocked the way of the blow, legs braced
/// wide; killed, it goes over onto its back, its legs folding in over its belly and twitching a while.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>A crawler's bones, ready to pose (metres, in the unit's own frame as the model stands).</summary>
    private sealed class Crawler
    {
        /// <summary>Where its body turns about (between its legs), where its abdomen hangs from it and where its head joins it.</summary>
        public Vector3 Middle, WaistAt, NeckAt;
        /// <summary>The end of its jaws (of its body, for one with no head of its own).</summary>
        public Vector3 Jaws;
        public int Abdomen = -1, Head = -1;
        /// <summary>Its claws as parts, where each turns on the body, and the side each is on (-1 towards -x, 1 towards +x).</summary>
        public int[] Claw = Array.Empty<int>();
        public Vector3[] ClawAt = Array.Empty<Vector3>();
        public float[] ClawSide = Array.Empty<float>();
        public Limb[] Leg = Array.Empty<Limb>();
        /// <summary>The way each leg's middle joint points as it stands, and the side it is on (-1 or 1).</summary>
        public Vector3[] Pole = Array.Empty<Vector3>();
        public float[] Side = Array.Empty<float>();
        /// <summary>When in a stride each foot comes down (0..1), and how much of a front leg each is: 1 for the first of its side, less for the second of a spider's, 0 for the rest.</summary>
        public float[] Land = Array.Empty<float>(), Front = Array.Empty<float>();
        /// <summary>Which of its two sets of legs each is in: those that step together.</summary>
        public bool[] Odd = Array.Empty<bool>();
        /// <summary>Which are the first of their side.</summary>
        public bool[] First = Array.Empty<bool>();
        public int[] Above = Array.Empty<int>();
        public CrawlerBone[] Kind = Array.Empty<CrawlerBone>();
        /// <summary>The mean length of its legs, half the width its feet stand apart, how far a foot is carried on the ground in an easy step, how high its back is over its middle and half its body's width.</summary>
        public float LegLength, HalfWidth, Sweep, Back, Flank;
        public CrawlerBlow Blow;
    }

    private static Crawler MakeCrawler(CrawlerSkeleton s)
    {
        const float u = Sculpt.UnitSize;
        int parts = s.Kind.Length;
        var c = new Crawler { Middle = s.Joint[0] * u, Above = s.Above, Kind = s.Kind, Blow = s.Blow, Flank = s.Flank * u };
        c.Jaws = s.End[0] * u;
        c.Back = Math.Max(0.02f, s.Top * u - c.Middle.Y);
        int legs = 0, claws = 0;
        for (int p = 0; p < parts; p++)
        {
            if (s.Kind[p] == CrawlerBone.Upper) legs++;
            if (s.Kind[p] == CrawlerBone.Claw) claws++;
        }
        (c.Leg, c.Pole, c.Side, c.Land, c.Front) = (new Limb[legs], new Vector3[legs], new float[legs], new float[legs], new float[legs]);
        (c.Claw, c.ClawAt, c.ClawSide, c.Odd, c.First) = (new int[claws], new Vector3[claws], new float[claws], new bool[legs], new bool[legs]);
        int k = 0, claw = 0;
        Span<int> onSide = stackalloc int[2];
        float nearest = float.MaxValue;
        for (int p = 0; p < parts; p++)
        {
            switch (s.Kind[p])
            {
                case CrawlerBone.Abdomen: (c.Abdomen, c.WaistAt) = (p, s.Joint[p] * u); break;
                case CrawlerBone.Head: (c.Head, c.NeckAt, c.Jaws) = (p, s.Joint[p] * u, s.End[p] * u); break;
                case CrawlerBone.Claw:
                    (c.Claw[claw], c.ClawAt[claw], c.ClawSide[claw]) = (p, s.Joint[p] * u, s.Joint[p].X < s.Joint[0].X ? -1f : 1f);
                    claw++;
                    break;
                case CrawlerBone.Upper:
                {
                    var leg = new Limb { Root = s.Joint[p] * u, Mid = s.Joint[p + 1] * u, End = s.End[p + 1] * u, Upper = p, Lower = p + 1, Hand = -1 };
                    float side = leg.Root.X < c.Middle.X ? -1f : 1f;
                    // Bent the way it is made bent, or up and out for a leg made straight.
                    c.Pole[k] = Measure(ref leg, new Vector3(0.6f * side, 1f, 0f), 0.012f);
                    leg.Way0 = (leg.End - leg.Root).Normalized();
                    int nth = onSide[side < 0f ? 0 : 1]++;
                    // Every other leg of a side comes down with the legs between them on the other side, each a
                    // little after the one in front of it, so no two feet land on the same instant.
                    c.Odd[k] = ((nth + (side < 0f ? 0 : 1)) & 1) == 1;
                    c.Land[k] = (c.Odd[k] ? 0.5f : 0f) + 0.05f * nth;
                    c.Front[k] = nth == 0 ? 1f : nth == 1 && s.Blow == CrawlerBlow.Stab ? 0.55f : 0f;
                    c.Side[k] = side;
                    c.First[k] = nth == 0;
                    // A foot swinging forward must not reach the one in front of it, standing as far back as it goes.
                    if (nth > 0 && c.Side[k - 1] == side) nearest = Math.Min(nearest, MathF.Abs(c.Leg[k - 1].End.Z - leg.End.Z));
                    c.Leg[k++] = leg;
                    c.LegLength += (leg.L1 + leg.L2) / legs;
                    c.HalfWidth += MathF.Abs(leg.End.X - c.Middle.X) / legs;
                    break;
                }
            }
        }
        // The only leg of its side carries it: it is never lifted for a blow, or its body would hang in the air.
        for (int n = 0; n < legs; n++)
            if (onSide[c.Side[n] < 0f ? 0 : 1] < 2) c.Front[n] = 0f;
        c.Sweep = Math.Max(0.02f, Math.Min(0.55f * c.LegLength, 0.85f * nearest));
        if (c.Flank < 0.3f * c.HalfWidth) c.Flank = 0.3f * c.HalfWidth;
        return c;
    }

    /// <summary>
    /// A pose of a crawler (radians, metres; lifts and reaches in leg lengths). Its body is tipped
    /// (<see cref="Pitch"/>: nose down), rolled and turned (<see cref="Sway"/>) about its middle, which is moved in
    /// the unit's own frame (to its side, up, forward); its head turns on it (pitch: down), its abdomen hangs from it
    /// (pitch: lifted), and its claws are lifted and swung out to their own sides.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct CrawlerPose
    {
        /// <summary>Its front legs lifted and reached forward; all its legs set wider; how far they hang from it instead of standing on the ground (dying), and how far they are then folded in.</summary>
        public float FrontLift, FrontReach, Spread, Loose, Curl;
        /// <summary>The first leg of each side lifted, however many it stands on (leg lengths): the arm a brood mother raises over the other.</summary>
        public float RaiseL, RaiseR;
        public float Pitch, Roll, Sway, X, Y, Z;
        public float HeadPitch, HeadYaw, HeadRoll;
        public float AbdomenPitch, AbdomenYaw, ClawLiftL, ClawLiftR, ClawSwingL, ClawSwingR;
        /// <summary>The whole unit turned.</summary>
        public float Yaw;
        public const int Count = 23;
        public const int Body = 7, Head = 13, Hung = 16, Root = 22;
    }

    private static void Follow(Puppet p, ref CrawlerPose want, in Feel feel, float dt)
    {
        var at = MemoryMarshal.CreateSpan(ref p.Crawler.FrontLift, CrawlerPose.Count);
        var vel = MemoryMarshal.CreateSpan(ref p.CrawlerVel.FrontLift, CrawlerPose.Count);
        var to = MemoryMarshal.CreateSpan(ref want.FrontLift, CrawlerPose.Count);
        for (int k = 0; k < CrawlerPose.Count; k++)
        {
            float omega, damp;
            if (k < CrawlerPose.Body) (omega, damp) = (feel.Legs, feel.LegsDamp);
            else if (k < CrawlerPose.Head) (omega, damp) = (feel.Body, feel.BodyDamp);
            else if (k < CrawlerPose.Hung) (omega, damp) = (feel.Head, feel.HeadDamp);
            // What hangs from it is the loosest thing on it (the arms' numbers, which it has no other use for).
            else if (k < CrawlerPose.Root) (omega, damp) = (feel.Arms, feel.ArmsDamp);
            else (omega, damp) = (feel.Root, feel.RootDamp);
            Spring(ref at[k], ref vel[k], to[k], omega, damp, dt);
        }
    }

    // ---- Its walk -----------------------------------------------------------------------------------------

    /// <summary>
    /// How a crawler's legs go at a speed: the ground a whole cycle covers (metres), the share of it each foot is on
    /// the ground, how high a foot is lifted, how far it crouches into a run, and how much of a run it is (0..1).
    /// </summary>
    private readonly record struct Scuttle(float Stride, float Duty, float Lift, float Crouch, float Run);

    /// <summary>
    /// How fast a crawler's legs go round at an easy step (cycles a second), past which each step covers more ground
    /// too, and the most they ever do: a blur past that.
    /// </summary>
    private const float EasyCadence = 3.2f, MostCadence = 5.2f;

    /// <summary>
    /// The pace of crawler <paramref name="c"/> at <paramref name="speed"/> (metres a second). Short legs go round
    /// fast, but only so fast: past <see cref="EasyCadence"/> each step covers more ground too, the feet carried
    /// further under it and a shorter time on the ground.
    /// </summary>
    private static Scuttle ScuttleOf(Crawler c, float speed)
    {
        float easy = c.Sweep / 0.6f;
        float cadence = speed / easy;
        float run = Mathf.SmoothStep(EasyCadence * 0.6f, EasyCadence * 2f, cadence);
        if (cadence > EasyCadence)
            cadence = EasyCadence + (MostCadence - EasyCadence) * (1f - MathF.Exp(-(cadence - EasyCadence) / (MostCadence - EasyCadence)));
        float stride = cadence > 1e-3f ? Math.Max(easy, speed / cadence) : easy;
        float duty = Mix(0.6f, 0.46f, run);
        return new Scuttle(stride, duty, c.LegLength * Mix(0.16f, 0.24f, run), c.LegLength * 0.03f * run, run);
    }

    // ---- The pose a crawler aims for ----------------------------------------------------------------------

    /// <summary>
    /// A crawler's body in a blow: its middle forward and up (in its middle's heights), its pitch, its head (pitch:
    /// down; turned), its abdomen (lifted), its front legs lifted and reached forward (leg lengths), all its legs
    /// set wider, and each claw lifted and swung out.
    /// </summary>
    private struct CrawlStance
    {
        public float Z, Y, Pitch, Head, Turn, Abdomen, Front, Reach, Spread, LiftL, LiftR, SwingL, SwingR;

        public static CrawlStance Between(in CrawlStance a, in CrawlStance b, float t) => new()
        {
            Z = Mix(a.Z, b.Z, t), Y = Mix(a.Y, b.Y, t), Pitch = Mix(a.Pitch, b.Pitch, t), Head = Mix(a.Head, b.Head, t),
            Turn = Mix(a.Turn, b.Turn, t), Abdomen = Mix(a.Abdomen, b.Abdomen, t), Front = Mix(a.Front, b.Front, t),
            Reach = Mix(a.Reach, b.Reach, t), Spread = Mix(a.Spread, b.Spread, t),
            LiftL = Mix(a.LiftL, b.LiftL, t), LiftR = Mix(a.LiftR, b.LiftR, t), SwingL = Mix(a.SwingL, b.SwingL, t), SwingR = Mix(a.SwingR, b.SwingR, t),
        };
    }

    private static CrawlStance Cs(float z, float y, float pitch, float head, float abdomen, float front = 0f, float reach = 0f, float turn = 0f,
        float spread = 0f) => new()
    {
        Z = z, Y = y, Pitch = pitch, Head = head, Abdomen = abdomen, Front = front, Reach = reach, Turn = turn, Spread = spread,
    };

    /// <summary>
    /// The three poses of a crawler's blow: ready between blows, wound up for it, and as it lands.
    /// <paramref name="stroke"/> picks one of its strokes; a <paramref name="finisher"/> is the heavy one that ends a fight.
    /// </summary>
    private static void CrawlerBlows(CrawlerBlow blow, int stroke, bool finisher, out CrawlStance ready, out CrawlStance wound, out CrawlStance hit)
    {
        // To one side or the other, or straight in.
        float side = (stroke % 3) switch { 1 => 1f, 2 => -1f, _ => 0f };
        switch (blow)
        {
            case CrawlerBlow.Spit:
                // Braced; reared back on its hind legs, head drawn in and abdomen tucked under; thrown forward, head out.
                ready = Cs(0f, 0f, -0.04f, 0.05f, 0.05f, spread: 0.3f);
                wound = Cs(-0.14f, 0.08f, -0.46f, -0.3f, -0.3f, 0.75f, 0.1f, spread: 0.4f);
                hit = Cs(0.16f, 0f, finisher ? 0.06f : -0.1f, 0.42f, 0.16f, 0.25f, 0.3f, 0.12f * side, 0.4f);
                return;
            case CrawlerBlow.Stab:
                // Low and wide; reared, its front legs high over its foe; down on it with them, the fangs after.
                ready = Cs(0f, -0.06f, -0.05f, 0f, 0.06f, 0.12f, 0.1f, spread: 0.2f);
                wound = Cs(-0.2f, 0.16f, -0.5f, 0f, -0.2f, 1.15f, 0.25f, -0.15f * side, 0.3f);
                hit = finisher
                    ? Cs(0.5f, -0.2f, 0.26f, 0f, 0.3f, 0.12f, 0.95f, 0.2f * side, 0.5f)
                    : Cs(0.42f, -0.12f, 0.16f, 0f, 0.22f, 0.2f, 0.85f, 0.3f * side, 0.4f);
                return;
            case CrawlerBlow.Pinch:
            {
                // Claws up and open before it; one drawn back and high; snapped shut across its front, the other covering.
                bool left = (stroke & 1) == 0;
                ready = Cs(0f, 0.02f, -0.08f, 0f, 0f, spread: 0.25f);
                (ready.LiftL, ready.LiftR, ready.SwingL, ready.SwingR) = (0.35f, 0.35f, 0.25f, 0.25f);
                wound = Cs(-0.12f, 0.08f, -0.2f, 0f, 0f, spread: 0.35f);
                (wound.LiftL, wound.LiftR) = left ? (0.95f, 0.3f) : (0.3f, 0.95f);
                (wound.SwingL, wound.SwingR) = left ? (0.6f, 0.2f) : (0.2f, 0.6f);
                hit = Cs(finisher ? 0.34f : 0.26f, -0.06f, 0.12f, 0f, 0f, spread: 0.35f);
                (hit.LiftL, hit.LiftR) = left ? (-0.2f, 0.45f) : (0.45f, -0.2f);
                (hit.SwingL, hit.SwingR) = left ? (-0.5f, 0.3f) : (0.3f, -0.5f);
                hit.Turn = (left ? 0.2f : -0.2f) * (finisher ? 1.4f : 1f);
                if (finisher) (hit.LiftL, hit.LiftR, hit.SwingL, hit.SwingR) = (-0.2f, -0.2f, -0.45f, -0.45f);
                return;
            }
            case CrawlerBlow.Hammer:
                // Head low; heaved up and back on its hind legs; hammered down, its whole front after it.
                ready = Cs(0f, -0.04f, 0.04f, 0.1f, 0.05f);
                wound = Cs(-0.12f, 0.1f, -0.36f, -0.5f, -0.15f, 0.5f, 0.05f, -0.1f * side);
                hit = Cs(0.3f, -0.12f, finisher ? 0.3f : 0.22f, finisher ? 0.6f : 0.5f, 0.25f, 0.1f, 0.4f, 0.12f * side, 0.3f);
                return;
            default:
                // Low on its feet, jaws forward; drawn back and down, abdomen up; darted in behind its jaws, which snap down and across.
                ready = Cs(0f, -0.06f, 0.04f, 0.08f, 0.1f, spread: 0.15f);
                wound = Cs(-0.24f, -0.14f, -0.1f, -0.28f, 0.34f, 0.2f, -0.1f, -0.25f * side, 0.2f);
                hit = finisher
                    ? Cs(0.52f, 0.02f, 0.2f, 0.46f, -0.2f, 0.55f, 0.6f, 0.3f * side, 0.3f)
                    : Cs(0.42f, -0.04f, 0.14f, 0.36f, -0.14f, 0.35f, 0.5f, 0.4f * side, 0.25f);
                return;
        }
    }

    /// <summary>A crawler's body in its blow, by where it is between blows (as a beast's, see <see cref="BeastStriking"/>), and how tightly it is held.</summary>
    private static CrawlStance CrawlerStriking(Crawler c, in Motion m, float time, int id, ref Feel feel)
    {
        float period = Math.Max(0.3f, m.Period);
        float beat = Mathf.Sin(time * 6.1f + id * 1.7f);
        float wind = Math.Min(0.42f, 0.42f * period), follow = Math.Min(0.44f, 0.44f * period);
        const float Lead = 0.07f, Hold = 0.11f;
        int next = m.Blow + 1;
        CrawlStance ready, wound, hit;
        if (m.Since < follow && (m.Since < Hold || m.Until > wind))
        {
            // The blow has landed: held a moment in it, then back to the ready.
            bool finisher = m.Blow == m.Finisher;
            CrawlerBlows(c.Blow, m.Blow + id, finisher, out ready, out wound, out hit);
            // Jaws shut on it: the head worried from side to side.
            if (c.Blow == CrawlerBlow.Bite) hit.Turn += (finisher ? 0.35f : 0.18f) * MathF.Sin(m.Since * 40f);
            if (m.Since < Hold)
            {
                (feel.Body, feel.BodyDamp, feel.Head, feel.HeadDamp, feel.Root, feel.Legs, feel.Arms) = (32f, 0.6f, 36f, 0.55f, 34f, 46f, 30f);
                return hit;
            }
            return CrawlStance.Between(hit, ready, Ease(Seg(m.Since, Hold, follow)));
        }
        CrawlerBlows(c.Blow, next + id, next == m.Finisher, out ready, out wound, out hit);
        // Ready: never still, weaving, its front feet feeling for its foe.
        ready.Y += 0.015f * beat;
        ready.Turn += 0.12f * Mathf.Sin(time * 2.7f + id);
        ready.Front += 0.06f * (0.5f + 0.5f * Mathf.Sin(time * 9f + id));
        if (m.Until <= 0f) return CrawlStance.Between(ready, wound, 0.55f); // waiting with the blow half wound up
        if (m.Until <= Lead)
        {
            (feel.Body, feel.BodyDamp, feel.Head, feel.HeadDamp, feel.Root, feel.Legs, feel.Arms) = (32f, 0.6f, 36f, 0.55f, 34f, 46f, 30f);
            return hit;
        }
        if (m.Until <= wind) return CrawlStance.Between(ready, wound, Ease(Seg(wind - m.Until, 0f, (wind - Lead) * 0.85f)));
        return ready;
    }

    /// <summary>
    /// The pose a crawler aims for doing <paramref name="m"/> (<paramref name="j"/>), how tightly it is held, and
    /// what its stride adds to the pose it has come to (<paramref name="g"/>), <paramref name="phase"/> (radians)
    /// through it. Its feet's own steps are worked out as it is drawn (<see cref="PlaceCrawler"/>): a foot on the
    /// ground has to be exactly where the ground is.
    /// </summary>
    private static void AimCrawler(Rig rig, Crawler c, in Motion m, float time, int id, float phase, in Scuttle pace, ref CrawlerPose j, ref CrawlerPose g, ref Feel feel)
    {
        float s = Math.Clamp(m.Stride, 0f, 1f), still = 1f - s;
        float leg = c.LegLength, size = rig.Size;
        if (s > 0f)
        {
            float u = phase / MathF.Tau;
            float beat = MathF.Sin(MathF.Tau * u), twice = MathF.Cos(2f * MathF.Tau * u);
            // Down a little as each set of legs takes it, rocked over the side that has two feet down, its body snaking.
            g.Y = (leg * 0.022f * twice - pace.Crouch) * s;
            g.Roll = 0.04f * beat * s;
            g.Sway = 0.06f * MathF.Cos(MathF.Tau * u) * s;
            // Its head held steady over that and low at a run; its abdomen trails after (on its spring) and bounces.
            g.HeadYaw = -0.05f * MathF.Cos(MathF.Tau * u) * s;
            g.HeadPitch = 0.06f * pace.Run * s;
            j.AbdomenYaw -= 0.2f * MathF.Cos(MathF.Tau * u - 0.9f) * s;
            j.AbdomenPitch += (0.07f * twice + 0.08f * pace.Run) * s;
            // A crab carries its claws up out of the way.
            j.ClawLiftL += 0.25f * s;
            j.ClawLiftR += 0.25f * s;
        }
        // Standing: its abdomen pumping, its weight shifting, looking about, each in its own time.
        float calm = still * (1f - m.Fight) * (1f - m.Flourish);
        if (still > 0f)
        {
            float breath = Mathf.Sin(time * 2.6f + id * 1.3f);
            float shift = Mathf.Sin(time * 0.47f + id * 2.1f);
            j.Y += leg * 0.012f * breath * still;
            j.AbdomenPitch += 0.05f * breath * still;
            j.X += leg * 0.035f * shift * still;
            j.Roll += 0.022f * shift * still;
            float look = Mathf.Sin(time * 0.41f + id * 0.9f) + 0.6f * Mathf.Sin(time * 0.93f + id * 1.9f);
            j.HeadYaw += 0.22f * look * calm;
            j.Sway += 0.05f * look * calm;
            j.HeadRoll += 0.1f * Mathf.Sin(time * 0.7f + id) * calm;
            // Its feelers tasting the air.
            j.HeadPitch += 0.05f * Mathf.Sin(time * 3.1f + id) * calm;
            j.AbdomenYaw += 0.06f * Mathf.Sin(time * 0.6f + id * 0.7f) * calm;
            // Claws opening and shutting idly.
            j.ClawSwingL += (0.08f + 0.1f * Mathf.Sin(time * 1.1f + id)) * calm;
            j.ClawSwingR += (0.08f + 0.1f * Mathf.Sin(time * 0.9f + id * 1.4f)) * calm;
            j.ClawLiftL += 0.07f * Mathf.Sin(time * 0.8f + id) * calm;
            j.ClawLiftR += 0.07f * Mathf.Sin(time * 0.7f + id * 2f) * calm;
            // Now and then it drums its front feet on the ground.
            float every = 7f + 5f * Chance(id, 11);
            float into = (time + Chance(id, 12) * every) % every;
            float drum = Ease(Seg(into, 0f, 0.25f)) * (1f - Ease(Seg(into, 1.1f, 1.35f))) * calm;
            if (drum > 0f)
            {
                j.FrontLift += 0.22f * (0.5f + 0.5f * Mathf.Sin(time * 15f + id)) * drum;
                j.FrontReach += 0.08f * drum;
                j.HeadPitch += 0.08f * drum;
            }
        }
        // In a move of a boss's it is that much less in its ordinary fight.
        float taken = TakenUp(in m);
        if (m.Fight * (1f - taken) > 0f)
        {
            var st = CrawlerStriking(c, in m, time, id, ref feel);
            float f = m.Fight * (1f - taken);
            j.Z += st.Z * size * f;
            j.Y += st.Y * size * f;
            j.Pitch = Mix(j.Pitch, st.Pitch, f);
            j.HeadPitch = Mix(j.HeadPitch, st.Head, f);
            j.HeadYaw = Mix(j.HeadYaw, st.Turn * 0.7f, f);
            j.Sway = Mix(j.Sway, st.Turn * 0.5f, f);
            j.AbdomenPitch = Mix(j.AbdomenPitch, st.Abdomen, f);
            j.AbdomenYaw = Mix(j.AbdomenYaw, -st.Turn * 0.6f, f);
            j.FrontLift = Mix(j.FrontLift, st.Front, f);
            j.FrontReach = Mix(j.FrontReach, st.Reach, f);
            j.Spread = Mix(j.Spread, st.Spread, f);
            j.ClawLiftL = Mix(j.ClawLiftL, st.LiftL, f);
            j.ClawLiftR = Mix(j.ClawLiftR, st.LiftR, f);
            j.ClawSwingL = Mix(j.ClawSwingL, st.SwingL, f);
            j.ClawSwingR = Mix(j.ClawSwingR, st.SwingR, f);
        }
        if (taken > 0f) AimCrawlerMove(rig, c, in m, time, id, taken, ref j, ref g, ref feel);
        // A blow that gets through knocks it the way it is struck: shoved and tipped over its feet, legs braced wide.
        if (m.Flinch > 0f)
        {
            float f = m.Flinch;
            j.X += 0.16f * size * f * m.FlinchX;
            j.Z += 0.14f * size * f * m.FlinchZ;
            j.Y -= 0.12f * size * f;
            j.Roll -= 0.26f * f * m.FlinchX;
            j.Pitch += 0.14f * f * m.FlinchZ;
            j.Sway -= 0.2f * f * m.FlinchX;
            j.Spread += 0.6f * f;
            j.HeadPitch -= 0.3f * f;
            j.HeadYaw -= 0.4f * f * m.FlinchX;
            j.AbdomenPitch += 0.35f * f;
            j.AbdomenYaw += 0.4f * f * m.FlinchX;
            j.ClawLiftL += 0.3f * f;
            j.ClawLiftR += 0.3f * f;
            (feel.Body, feel.Head, feel.HeadDamp) = (26f, 16f, 0.45f);
        }
        // Over a foe it has brought down: reared, its front legs and claws high and shaking.
        if (m.Flourish > 0f)
        {
            float f = m.Flourish;
            float shake = Mathf.Sin(time * 19f + id);
            j.Pitch = Mix(j.Pitch, -0.36f, f);
            j.Y += 0.08f * size * f;
            j.FrontLift = Mix(j.FrontLift, 0.9f + 0.12f * shake, f);
            j.FrontReach = Mix(j.FrontReach, 0.2f, f);
            j.HeadPitch = Mix(j.HeadPitch, -0.3f + 0.06f * shake, f);
            j.HeadYaw = Mix(j.HeadYaw, 0f, f);
            j.AbdomenPitch = Mix(j.AbdomenPitch, -0.2f + 0.08f * shake, f);
            j.ClawLiftL = Mix(j.ClawLiftL, 1f, f);
            j.ClawLiftR = Mix(j.ClawLiftR, 1f, f);
            j.ClawSwingL = Mix(j.ClawSwingL, 0.35f + 0.3f * shake, f);
            j.ClawSwingR = Mix(j.ClawSwingR, 0.35f - 0.3f * shake, f);
        }
        if (m.Ail.Any && m.Death == null && m.Down == null) AilCrawler(rig, in m, leg, time, id, ref j, ref feel);
        if (m.Fright.Any && m.Death == null) PanicCrawler(rig, in m, leg, time, id, ref j, ref feel);
        if (m.Snare.Any && m.Death == null) SnareCrawler(rig, in m, leg, time, id, ref j);
        if (m.Burn.Fire > 0f && m.Death == null) BurnCrawler(rig, in m, leg, time, id, ref j);
        if (m.Death == null)
        {
            if (m.Molt > 0f && m.Shell <= 0f) MoltCrawler(c, in m, time, id, ref j, ref feel);
            if (m.Sprung > 0f) SpringCrawler(c, in m, time, id, ref j, ref feel);
        }
        if (m.Death is { } death) DyingCrawler(c, death, id, ref j, ref feel);
        if (m.Down is { } felled) DownCrawler(felled, time, id, ref j, ref feel);
        if (Bend) Exercise(c, time, ref j);
        if (Splay > 0f) j.Spread += Splay;
    }

    /// <summary>How far over a dying crawler goes in all (radians): onto its back.</summary>
    private const float CrawlerLies = MathF.PI * 0.97f;

    /// <summary>Seconds a dead crawler's legs go on twitching once it is down.</summary>
    private const float TwitchSeconds = 2.6f;

    /// <summary>
    /// A dying crawler (see <see cref="Death"/>): rocked by the blow, its legs give under it as it goes over
    /// (<see cref="PlaceCrawler"/> rolls it), and once it is well over they leave the ground and fold in over its
    /// belly; its head and abdomen go slack.
    /// </summary>
    private static void DyingCrawler(Crawler c, Death death, int id, ref CrawlerPose j, ref Feel feel)
    {
        float t = death.Seconds;
        if (t <= 0f) return;
        feel = new Feel
        {
            Legs = 18f, Body = 16f, Head = 10f, Arms = 8f, Root = 20f,
            LegsDamp = 0.55f, BodyDamp = 0.55f, HeadDamp = 0.38f, ArmsDamp = 0.35f, RootDamp = 0.8f,
        };
        float land = StaggerSeconds + FallSeconds;
        float gone = Toppled(t, CrawlerLies) / CrawlerLies;
        float rock = Ease(Seg(t, 0f, 0.08f));
        float buckle = Ease(Seg(t, StaggerSeconds * 0.4f, StaggerSeconds + FallSeconds * 0.6f));
        float down = Ease(Seg(t, land - 0.08f, land + 0.2f));
        float side = FallsTo(id);
        float r1 = Chance(id, 1);
        j.Loose = Mathf.SmoothStep(0.12f, 0.5f, gone);
        j.Curl = Mix(0.25f, 0.7f + 0.25f * r1, Ease(Seg(t, land * 0.5f, land + 0.9f)));
        j.FrontLift *= 1f - buckle;
        j.FrontReach *= 1f - buckle;
        j.Spread = Mix(j.Spread, 0.5f, rock) * (1f - buckle);
        // Its legs give way: down it comes.
        j.Y = Mix(j.Y, -0.35f * c.Middle.Y, buckle) * (1f - down);
        j.Pitch = Mix(Mix(j.Pitch, death.Forward ? 0.12f : -0.14f, rock), 0f, down);
        j.Roll *= 1f - buckle;
        j.Sway = Mix(j.Sway, 0.2f * side * (r1 - 0.5f), down);
        j.X *= 1f - buckle;
        j.Z *= 1f - buckle;
        // Head thrown back, then lolling; abdomen jerked up, then slack. (On its back, up is down.)
        j.HeadPitch = Mix(Mix(j.HeadPitch, -0.4f, rock), -0.18f, down);
        j.HeadYaw = Mix(j.HeadYaw * (1f - rock), 0.3f * side, down);
        j.HeadRoll = Mix(j.HeadRoll, 0.15f * side, down);
        j.AbdomenPitch = Mix(Mix(j.AbdomenPitch, 0.4f, rock), -0.22f, down);
        j.AbdomenYaw = Mix(j.AbdomenYaw, -0.2f * side, down);
        // Claws fall open and in.
        (j.ClawLiftL, j.ClawLiftR) = (Mix(j.ClawLiftL, -0.3f, down), Mix(j.ClawLiftR, -0.3f, down));
        (j.ClawSwingL, j.ClawSwingR) = (Mix(j.ClawSwingL, -0.25f, down), Mix(j.ClawSwingR, -0.25f, down));
    }

    /// <summary>
    /// Looking at a rig (--lab=bend): the crawler's joints put through their range in turn, so a badly placed one
    /// shows. Its head down and up and swung, its abdomen lifted and swung, its claws, a squat, its body tipped and
    /// rolled, then its front legs lifted high and its legs set wide.
    /// </summary>
    private static void Exercise(Crawler c, float time, ref CrawlerPose j)
    {
        float t = time % 10f;
        static float Hump(float t, float from, float to) => t <= from || t >= to ? 0f : 0.5f - 0.5f * MathF.Cos(MathF.Tau * (t - from) / (to - from));
        float head = Hump(t, 0f, 2f), tail = Hump(t, 2f, 4f), body = Hump(t, 4f, 6f), squat = Hump(t, 6f, 7f), front = Hump(t, 7f, 8.5f), wide = Hump(t, 8.5f, 10f);
        j.HeadPitch += 0.6f * head * MathF.Sin(MathF.Tau * t / 2f);
        j.HeadYaw += 0.6f * head * MathF.Sin(MathF.Tau * t);
        j.AbdomenPitch += 0.6f * tail * MathF.Sin(MathF.Tau * (t - 2f) / 2f);
        j.AbdomenYaw += 0.6f * tail * MathF.Sin(MathF.Tau * (t - 2f));
        j.ClawLiftL += 0.9f * tail;
        j.ClawLiftR += 0.9f * head;
        j.ClawSwingL += 0.6f * tail * MathF.Sin(MathF.Tau * (t - 2f));
        j.ClawSwingR += 0.6f * head * MathF.Sin(MathF.Tau * t);
        j.Pitch += 0.4f * body * MathF.Sin(MathF.Tau * (t - 4f) / 2f);
        j.Roll += 0.3f * body * MathF.Sin(MathF.Tau * (t - 4f));
        j.Y -= 0.5f * c.Middle.Y * squat;
        j.FrontLift += 1.1f * front;
        j.FrontReach += 0.5f * front * MathF.Sin(MathF.Tau * (t - 7f) / 1.5f);
        j.Spread += 1.2f * wide;
    }

    // ---- Drawing it ---------------------------------------------------------------------------------------

    /// <summary>For scripted tests: the crawlers drawn on their bones in the last frame, and the legs they stood on.</summary>
    public int Crawlers { get; private set; }
    public int CrawlerLegs { get; private set; }

    private int _crawlersNow, _crawlerLegsNow;
    /// <summary>How big (of itself) the one being placed is.</summary>
    private float _crawlerSize = 1f;
    private long _crawlerSteps, _crawlerBlows, _crawlerFalls, _crawlerFeetDown, _crawlerFeetUp;

    /// <summary>
    /// For scripted tests: <c>crawler_rigs</c> (the crawler rigs read), <c>crawlers</c> and <c>crawler_legs</c>
    /// (those drawn on their bones in the last frame, and their legs), <c>crawler_steps</c> (the frames one was drawn
    /// walking), <c>crawler_feet_planted</c> and <c>crawler_feet_lifted</c> (the feet drawn on the ground and swinging
    /// forward in those frames), <c>crawler_blows</c> (the frames one was drawn winding up or landing a blow) and
    /// <c>crawler_falls</c> (the frames one was drawn going over dead).
    /// </summary>
    public string DescribeCrawlers() =>
        $"crawler_rigs={Sculpted.CrawlerCount} crawlers={Crawlers} crawler_legs={CrawlerLegs} crawler_steps={_crawlerSteps} " +
        $"crawler_feet_planted={_crawlerFeetDown} crawler_feet_lifted={_crawlerFeetUp} crawler_blows={_crawlerBlows} crawler_falls={_crawlerFalls}";

    /// <summary>A frame begins: the crawlers counted in the last one are those drawn.</summary>
    private void BeginCrawlers()
    {
        (Crawlers, CrawlerLegs) = (_crawlersNow, _crawlerLegsNow);
        _crawlersNow = _crawlerLegsNow = 0;
    }

    private void AddCrawler(Rig rig, Crawler c, Level level, Vector3 pos, float yaw, Color team, in Motion m, float time, int id)
    {
        if (!_puppets.TryGetValue(id, out var puppet)) _puppets[id] = puppet = new Puppet { Frame = -10, Phase = Chance(id, 7) * MathF.Tau };
        bool fresh = puppet.Frame != _frameNo - 1 || puppet.Rig != rig, again = puppet.Frame == _frameNo;
        // Its legs go round as fast as the ground goes by, and the other way as it backs off.
        var pace = ScuttleOf(c, m.Speed);
        if (!again) puppet.Phase = Mathf.PosMod(puppet.Phase + Onward(m.Way) * m.Speed * _delta * MathF.Tau / pace.Stride, MathF.Tau);
        float stride = Math.Clamp(m.Stride, 0f, 1f);
        bool walking = m.Death == null && stride > 0.5f && m.Speed > 0.05f;
        if (!again) CountHive(puppet, in m);
        if (!again && m.Shell <= 0f)
        {
            _crawlersNow++;
            _crawlerLegsNow += c.Leg.Length;
            if (m.Death != null) _crawlerFalls++;
            else if (m.Fight > 0.5f && (m.Since < 0.3f || (m.Until > 0f && m.Until < 0.3f))) _crawlerBlows++;
            else if (walking) _crawlerSteps++;
        }
        var want = default(CrawlerPose);
        var gait = default(CrawlerPose);
        var feel = Feel.Alive;
        (feel.Arms, feel.ArmsDamp) = (11f, 0.4f);
        AimCrawler(rig, c, in m, time, id, puppet.Phase, in pace, ref want, ref gait, ref feel);
        if (m.Shell > 0f)
        {
            gait = default;
            ShellCrawler(c, in m, time, id, ref want, ref feel);
        }
        // Into its shell as it splits, all at once: the shell itself hides it.
        if (m.Molt > MoltSplit && puppet.Molted <= MoltSplit) fresh = true;
        if (!again) puppet.Molted = m.Molt;
        if (m.Death == null) pos.Y += SprungHeight(c, m.Sprung);
        _crawlerSize = m.Shell > 0f || m.Death != null ? 1f : MoltSize(m.Molt);
        if (fresh)
        {
            // Not drawn last frame (new, or back in view): it takes up its pose as it is.
            puppet.Crawler = want;
            puppet.CrawlerVel = default;
            puppet.Rig = rig;
        }
        else if (!again) Follow(puppet, ref want, in feel, _delta);
        puppet.Frame = _frameNo;
        // The stride on top of the pose it has come to, as far as its legs are its own to go on (not once it is falling).
        var pose = puppet.Crawler;
        float alive = 1f - Math.Clamp(pose.Loose, 0f, 1f);
        if (alive > 0f)
        {
            var to = MemoryMarshal.CreateSpan(ref pose.FrontLift, CrawlerPose.Count);
            var add = MemoryMarshal.CreateSpan(ref gait.FrontLift, CrawlerPose.Count);
            for (int k = 0; k < CrawlerPose.Count; k++) to[k] += add[k] * alive;
        }
        if (!again) CountMove(puppet, in m);
        _kick = KickOf(in m, time, id);
        PlaceCrawler(rig, c, level, pos, yaw, team, in pose, in puppet.CrawlerVel, puppet.Phase / MathF.Tau, stride * alive, in pace, m.Death, id, walking && !again, again ? null : puppet);
    }

    /// <summary>
    /// Writes the parts of crawler <paramref name="rig"/> in pose <paramref name="j"/> (changing at
    /// <paramref name="v"/> a second) standing at
    /// <paramref name="pos"/> facing <paramref name="yaw"/>, <paramref name="u"/> (0..1) through a stride it takes
    /// <paramref name="stride"/> of (0 standing, 1 walking); a dead one (<paramref name="death"/>) turned over onto
    /// its back as far as it has fallen. Where its jaws come to is kept in <paramref name="note"/>.
    /// </summary>
    private void PlaceCrawler(Rig rig, Crawler c, Level level, Vector3 pos, float yaw, Color team, in CrawlerPose j, in CrawlerPose v, float u, float stride,
        in Scuttle pace, Death? death, int id, bool count, Puppet? note)
    {
        var heading = M3.Heading(yaw + j.Yaw);
        var root = heading;
        var at = pos;
        float side = FallsTo(id);
        float loose = Math.Clamp(j.Loose, 0f, 1f);
        float twitch = 0f, since = 0f;
        if (death is { } d && d.Seconds > 0f)
        {
            since = d.Seconds;
            float over = Toppled(since, CrawlerLies) * side;
            root.TurnZ(over);
            // Over about its own middle, which comes down onto its side and then its back as it goes.
            float a = MathF.Abs(over);
            float under = a < MathF.PI / 2f ? c.Middle.Y : c.Back;
            float high = MathF.Sqrt(MathF.Pow(c.Flank * MathF.Sin(a), 2f) + MathF.Pow(under * MathF.Cos(a), 2f));
            at += heading.Of(c.Middle.X, high, c.Middle.Z) - root.Of(c.Middle);
            float land = StaggerSeconds + FallSeconds;
            twitch = Seg(since, land, land + 0.15f) * (1f - Seg(since, land + 0.3f, land + TwitchSeconds));
        }
        if (_crawlerSize != 1f) root.Scale(_crawlerSize);
        int parts = rig.Roles.Length, legs = c.Leg.Length;
        Span<M3> turn = stackalloc M3[parts];
        Span<Vector3> joint = stackalloc Vector3[parts];
        Span<Vector3> feet = stackalloc Vector3[legs];
        var body = M3.Identity;
        body.TurnY(j.Sway);
        body.TurnZ(j.Roll);
        body.TurnX(j.Pitch);
        var middle = c.Middle + new Vector3(j.X, j.Y, j.Z);
        // Where each foot is: on the ground where its stride has it, a front one lifted for a blow, all of them set wider.
        float sink = 0f, travel = pace.Stride * pace.Duty * stride;
        // A lunge or a shove takes its feet half the way with it: they scuttle after its body, one set of legs lifted
        // as it goes forward and the other as it comes back, so no leg is left stretched out behind it.
        float alongX = 0.5f * j.X, alongZ = 0.5f * j.Z;
        float hop = Math.Min(0.1f * c.LegLength, 0.035f * MathF.Sqrt(v.X * v.X + v.Z * v.Z)) * (1f - loose);
        bool oddHops = v.Z < 0f;
        for (int k = 0; k < legs; k++)
        {
            ref var leg = ref c.Leg[k];
            float reach = leg.L1 + leg.L2;
            var rest = leg.End;
            rest.X += c.Side[k] * j.Spread * 0.22f * c.HalfWidth;
            if (c.Front[k] > 0f)
            {
                rest.Y += j.FrontLift * reach * c.Front[k];
                rest.Z += j.FrontReach * reach * c.Front[k];
                // Brought in before it as they come up, not left out at its sides.
                rest.X -= c.Side[k] * Math.Clamp(j.FrontLift, 0f, 1f) * 0.25f * MathF.Abs(leg.End.X - c.Middle.X) * c.Front[k];
            }
            float raised = c.First[k] ? c.Side[k] < 0f ? j.RaiseL : j.RaiseR : 0f;
            if (raised > 0f)
            {
                // Up and out, and a little forward.
                rest.Y += raised * reach;
                rest.X += c.Side[k] * 0.3f * raised * reach;
                rest.Z += 0.25f * raised * reach;
            }
            rest.Y = Math.Max(rest.Y, leg.End.Y);
            rest.X += alongX;
            rest.Z += alongZ;
            var foot = rest;
            if (c.Odd[k] == oddHops) foot.Y += hop;
            if (stride > 0f)
            {
                float ul = u - c.Land[k];
                ul -= MathF.Floor(ul);
                var (up, forward) = Step(ul, pace.Stride, pace.Duty, pace.Lift);
                foot.Y += up * stride;
                foot.Z += forward * stride;
                if (count)
                {
                    if (ul < pace.Duty) _crawlerFeetDown++; else _crawlerFeetUp++;
                }
            }
            feet[k] = foot;
            // How far its body must come down for this foot to stay on the ground from one end of its step to the
            // other, the leg never quite straight: by where the step ends, not where the foot is now, so the body
            // rides level through the stride and does not pump with every footfall.
            var from = middle + body.Of(leg.Root - c.Middle);
            float most = reach * 0.96f, across = foot.X - from.X, along = rest.Z - from.Z;
            float ahead = along + 0.45f * travel, behind = along - 0.55f * travel;
            float flat = across * across + Math.Max(ahead * ahead, behind * behind);
            sink = Math.Max(sink, from.Y - (rest.Y + MathF.Sqrt(MathF.Max(0f, most * most - flat))));
        }
        middle.Y -= Math.Min(sink, 0.34f * c.Middle.Y) * (1f - loose);
        turn[0] = body;
        joint[0] = middle;
        for (int k = 0; k < legs; k++)
        {
            ref var leg = ref c.Leg[k];
            var top = middle + body.Of(leg.Root - c.Middle);
            var foot = feet[k];
            var pole = c.Pole[k];
            if (loose > 0f)
            {
                // Limp: hanging from the body, folded in over its belly, knees out; a last few twitches once it is down.
                float fold = Math.Clamp(j.Curl + 0.16f * twitch * MathF.Sin(since * (21f + 3f * k) + k * 2.3f), 0f, 1f);
                float fore = 0.3f * (leg.End.Z - leg.Root.Z) / (leg.L1 + leg.L2);
                if (_kick.K > 0f)
                {
                    // On its back but alive, it claws at the air, every leg in its own time.
                    float beat = _kick.Time * 16f + k * 2.3f;
                    fold = Math.Clamp(fold + _kick.K * (0.42f * MathF.Sin(beat) - 0.3f), 0f, 1f);
                    fore += 0.45f * _kick.K * MathF.Cos(beat);
                }
                var way = new Vector3(-c.Side[k] * Mix(0.1f, 0.75f, fold), -1f, fore).Normalized();
                var hang = top + body.Of(way) * ((leg.L1 + leg.L2) * Mix(0.95f, 0.5f, fold));
                foot = foot.Lerp(hang, loose);
                pole = pole.Lerp(new Vector3(c.Side[k], -0.25f, 0f), loose).Normalized();
            }
            Solve(foot - top, leg.L1, leg.L2, body.Of(pole), body.Of(0f, 1f, 0f), out var d1, out var d2, out var n);
            var upper = Frame(d1, n).Times(leg.UpperRest);
            turn[leg.Upper] = upper;
            joint[leg.Upper] = top;
            turn[leg.Lower] = Frame(d2, n).Times(leg.LowerRest);
            joint[leg.Lower] = top + upper.Of(leg.Mid - leg.Root);
        }
        if (c.Abdomen >= 0)
        {
            var abdomen = body;
            abdomen.TurnY(j.AbdomenYaw);
            abdomen.TurnX(j.AbdomenPitch);
            turn[c.Abdomen] = abdomen;
            joint[c.Abdomen] = middle + body.Of(c.WaistAt - c.Middle);
        }
        if (c.Head >= 0)
        {
            var head = body;
            head.TurnY(j.HeadYaw);
            head.TurnX(j.HeadPitch);
            head.TurnZ(j.HeadRoll);
            turn[c.Head] = head;
            joint[c.Head] = middle + body.Of(c.NeckAt - c.Middle);
        }
        for (int i = 0; i < c.Claw.Length; i++)
        {
            bool left = c.ClawSide[i] < 0f;
            var claw = body;
            claw.TurnY(c.ClawSide[i] * (left ? j.ClawSwingL : j.ClawSwingR));
            claw.TurnX(-(left ? j.ClawLiftL : j.ClawLiftR));
            turn[c.Claw[i]] = claw;
            joint[c.Claw[i]] = middle + body.Of(c.ClawAt[i] - c.Middle);
        }
        if (note != null)
        {
            int skull = c.Head >= 0 ? c.Head : 0;
            (note.MouthCount, note.MouthsFrame) = (1, _frameNo);
            note.Mouth = at + root.Of(joint[skull] + turn[skull].Of((c.Jaws - (c.Head >= 0 ? c.NeckAt : c.Middle)) * 0.7f));
            note.Perch = at + root.Of(middle + body.Of(0f, c.Back, 0f));
        }
        // Each part about its joint, and, for its skin, how it is turned from the part above it.
        bool tinted = Splay > 0f || Bend;
        for (int p = 0; p < parts; p++)
        {
            var m = root.Times(turn[p]);
            var o = at + root.Of(joint[p]);
            if (_gore.Any) _stain = StainOf(c.Kind[p] is CrawlerBone.Head, c.Kind[p] >= CrawlerBone.Claw, in _gore, _goreOf, p);
            if (level.Skinned)
            {
                var q = Quaternion.Identity;
                int above = c.Above[p];
                if (above >= 0)
                {
                    q = turn[p].T().Times(turn[above]).Quat();
                    if (q.W < 0f) q = -q;
                }
                // Looking at how a model is cut (--lab=cut): each part in a colour of its own.
                WriteSkinned(level.Parts[p], in m, o, tinted ? CrawlerTint(c, p) : team, q, tinted);
                if (level.Shadow != null) WriteSkinned(level.Shadow[p], in m, o, team, q);
            }
            else
            {
                // Voxels are kept about the model's feet, not the part's joint.
                var pivot = rig.Pivots[p];
                o -= m.Of(pivot.X, pivot.Y, pivot.Z);
                Write(level.Parts[p], m.Xx, m.Xy, m.Xz, o.X, m.Yx, m.Yy, m.Yz, o.Y, m.Zx, m.Zy, m.Zz, o.Z, team);
                if (level.Shadow != null) Write(level.Shadow[p], m.Xx, m.Xy, m.Xz, o.X, m.Yx, m.Yy, m.Yz, o.Y, m.Zx, m.Zy, m.Zz, o.Z, team);
            }
            _stain = Vector3.Zero;
        }
    }

    /// <summary>The colours of scripts/rig-crawler.py's map: the body white, the abdomen grey, the head pink, a claw orange, the legs blue and green in turn, paler below the middle joint.</summary>
    private static Color CrawlerTint(Crawler c, int part)
    {
        switch (c.Kind[part])
        {
            case CrawlerBone.Body: return new Color(1f, 1f, 1f);
            case CrawlerBone.Abdomen: return new Color(0.6f, 0.6f, 0.65f);
            case CrawlerBone.Head: return new Color(1f, 0.55f, 0.8f);
            case CrawlerBone.Claw: return new Color(1f, 0.6f, 0.15f);
        }
        int nth = 0;
        for (int p = 0; p <= part; p++)
            if (c.Kind[p] == CrawlerBone.Upper) nth++;
        bool blue = (nth & 1) == 1;
        if (c.Kind[part] == CrawlerBone.Upper) return blue ? new Color(0.2f, 0.35f, 1f) : new Color(0.15f, 0.65f, 0.15f);
        return blue ? new Color(0.35f, 0.82f, 1f) : new Color(0.75f, 0.95f, 0.35f);
    }
}
