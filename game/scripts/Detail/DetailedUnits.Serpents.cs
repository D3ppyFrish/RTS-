using System;
using System.Runtime.InteropServices;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// How models on no legs move (see <see cref="SerpentSkeleton"/>): the cave wyrm. As for a beast on four legs
/// (<see cref="PlaceBeast"/>), what one is doing is turned into a pose it aims for (<see cref="AimSerpent"/>, a
/// <see cref="SerpentPose"/>) that the pose it is drawn in follows on springs; its bones are then worked out from that
/// pose (<see cref="PlaceSerpent"/>).
///
/// What lies on the ground winds: a wave runs back along it from its chest to the tip of its tail, as fast over its
/// body as the ground goes by under it, so each piece follows the one before it round the same bends
/// (<see cref="Winding"/>). The whole of it can be bowed to one side, drawn up in coils and its tail swung and lifted
/// besides; however it is bent it stays where its weight is, on the ground. Its neck is told only where to carry its
/// head: the lean and the curl of its pieces that put the head there are worked out (<see cref="SolveNeck"/>), so it
/// arches like a swan's when the head is drawn back and straightens as it is thrown forward.
///
/// Standing, it sways its neck, cocks its blind head to listen, tastes the air, curls the tip of its tail and gapes
/// now and then. It fights coiled: drawn back with its head high over its foe, back further with its jaws wide, then
/// thrown down and forward as its coils straighten, its jaws shut on what it hits. A boss's telegraphed moves show in
/// its body (<see cref="Motion.Move"/>): for one round itself it draws its tail round to one side and whips it across
/// to the other; for one thrown far it rears and throws its head forward. Killed, it shrieks with its head thrown
/// back, lashes its whole length for a second, and comes down: its neck laid out along the ground to one side, its
/// head on its cheek with its jaws open, its body over on its side a little.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>A serpent's bones, ready to pose (metres, in the unit's own frame as the model lies).</summary>
    private sealed class Serpent
    {
        public SerpentBone[] Kind = Array.Empty<SerpentBone>();
        public int[] Above = Array.Empty<int>();
        public Vector3[] Joint = Array.Empty<Vector3>(), End = Array.Empty<Vector3>();
        /// <summary>The pieces of its body from its chest back to its tail, those of its neck from its chest up, its head and its jaw (-1 for none).</summary>
        public int[] Body = Array.Empty<int>(), Neck = Array.Empty<int>();
        public int Head, Jaw = -1;
        /// <summary>How far back along what lies on the ground each piece of its body begins and ends (0 at the front of its chest, 1 at the tip of its tail), and where its chest ends.</summary>
        public float[] From = Array.Empty<float>(), To = Array.Empty<float>();
        public float ChestTo;
        /// <summary>Each piece of its neck as it is modelled, and its head's joint from the bottom of its neck: up (x) and forward (y).</summary>
        public Vector2[] NeckRest = Array.Empty<Vector2>();
        public Vector2 HeadRest;
        /// <summary>The length of what lies on the ground, of its neck and of its head; how high it carries its head; half the width of its body.</summary>
        public float Lying, NeckLength, HeadLength, Size, Flank;
    }

    private static Serpent MakeSerpent(SerpentSkeleton s)
    {
        const float u = Sculpt.UnitSize;
        int parts = s.Kind.Length;
        var c = new Serpent
        {
            Kind = s.Kind, Above = s.Above, Joint = new Vector3[parts], End = new Vector3[parts], Flank = s.Flank * u,
            Body = new int[s.Bodies], Neck = new int[s.Necks], From = new float[s.Bodies], To = new float[s.Bodies], NeckRest = new Vector2[s.Necks],
        };
        int b = 0, n = 0;
        for (int p = 0; p < parts; p++)
        {
            (c.Joint[p], c.End[p]) = (s.Joint[p] * u, s.End[p] * u);
            switch (s.Kind[p])
            {
                case SerpentBone.Body: c.Body[b++] = p; break;
                case SerpentBone.Neck: c.Neck[n++] = p; break;
                case SerpentBone.Head: c.Head = p; break;
                case SerpentBone.Jaw: c.Jaw = p; break;
            }
        }
        static float Flat(Vector3 v) => MathF.Sqrt(v.X * v.X + v.Z * v.Z);
        float along = Flat(c.End[0] - c.Joint[c.Body[0]]);
        c.ChestTo = along;
        for (int i = 0; i < c.Body.Length; i++)
        {
            c.From[i] = along;
            along += Flat(c.End[c.Body[i]] - c.Joint[c.Body[i]]);
            c.To[i] = along;
        }
        c.Lying = Math.Max(along, 1e-3f);
        c.ChestTo /= c.Lying;
        for (int i = 0; i < c.Body.Length; i++) (c.From[i], c.To[i]) = (c.From[i] / c.Lying, c.To[i] / c.Lying);
        for (int k = 0; k < c.Neck.Length; k++)
        {
            var v = (k + 1 < c.Neck.Length ? c.Joint[c.Neck[k + 1]] : c.Joint[c.Head]) - c.Joint[c.Neck[k]];
            c.NeckRest[k] = new Vector2(v.Y, v.Z);
            c.NeckLength += c.NeckRest[k].Length();
        }
        var rest = c.Joint[c.Head] - c.Joint[c.Neck[0]];
        c.HeadRest = new Vector2(rest.Y, rest.Z);
        c.HeadLength = (c.End[c.Head] - c.Joint[c.Head]).Length();
        c.Size = Math.Max(0.05f, c.Joint[c.Head].Y);
        return c;
    }

    /// <summary>
    /// A pose of a serpent (radians, metres). All of it moved in the unit's own frame (to its side, up, forward) and
    /// turned; its chest tipped (<see cref="Pitch"/>: nose down, so reared is negative) and all that lies on the
    /// ground rolled about its own spine; how far it winds (<see cref="Wave"/>, 0..1), is bowed to one side all along
    /// (<see cref="Bow"/>: how far its tail is turned from its chest) and drawn up in coils (<see cref="Coil"/>); its
    /// tail swung and lifted; where its head's joint is carried from where it is modelled (up, forward) with its
    /// neck turned and leaned to a side; its head as it is held over its chest (pitch: down), and its jaw (0 shut,
    /// 1 wide).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct SerpentPose
    {
        public float X, Y, Z, Yaw;
        public float Pitch, Roll;
        public float Wave, Bow, Coil;
        public float TailYaw, TailLift;
        public float HeadY, HeadZ, Turn, Tilt;
        public float HeadPitch, HeadYaw, HeadRoll, Jaw;
        public const int Count = 19;
        public const int Chest = 4, Windings = 6, Tail = 9, NeckAt = 11, HeadAt = 15;
    }

    private static void Follow(Puppet p, ref SerpentPose want, in Feel feel, float dt)
    {
        var at = MemoryMarshal.CreateSpan(ref p.Serpent.X, SerpentPose.Count);
        var vel = MemoryMarshal.CreateSpan(ref p.SerpentVel.X, SerpentPose.Count);
        var to = MemoryMarshal.CreateSpan(ref want.X, SerpentPose.Count);
        for (int k = 0; k < SerpentPose.Count; k++)
        {
            float omega, damp;
            if (k < SerpentPose.Chest) (omega, damp) = (feel.Root, feel.RootDamp);
            else if (k < SerpentPose.Windings) (omega, damp) = (feel.Body, feel.BodyDamp);
            // Its length is the heaviest thing about it (the legs' numbers, which it has no other use for), and its tail the loosest (the arms').
            else if (k < SerpentPose.Tail) (omega, damp) = (feel.Legs, feel.LegsDamp);
            else if (k < SerpentPose.NeckAt) (omega, damp) = (feel.Arms, feel.ArmsDamp);
            else if (k < SerpentPose.HeadAt) (omega, damp) = (feel.Head * 0.85f, feel.HeadDamp);
            else (omega, damp) = (feel.Head * 1.25f, feel.HeadDamp);
            Spring(ref at[k], ref vel[k], to[k], omega, damp, dt);
        }
    }

    // ---- Its winding and its neck -------------------------------------------------------------------------

    /// <summary>How many waves lie along a serpent's body as it winds, how much of its winding it keeps lying still, and how far its jaw drops (radians).</summary>
    private const float Waves = 1.15f, RestWave = 0.4f, Gape = 0.6f;

    /// <summary>How much of the turn its bends would give the whole of it its chest takes up, and how much of its chest's winding its neck undoes so its head keeps to its line.</summary>
    private const float Balance = 0.35f, Steady = 0.85f;

    /// <summary>
    /// Which way (radians, from the way it faces) serpent <paramref name="c"/> in pose <paramref name="j"/> lies
    /// <paramref name="s"/> of the way back along its body (0 the front of its chest, 1 the tip of its tail),
    /// <paramref name="phase"/> through its winding: the wave, wider towards the tail, with its bow, its coils and
    /// the swing of its tail on top.
    /// </summary>
    private static float Winding(in SerpentPose j, float phase, float s) =>
        j.Wave * Mix(0.13f, 0.5f, s) * MathF.Cos(phase - MathF.Tau * Waves * s)
        + j.Bow * s + j.Coil * MathF.Sin(MathF.Tau * 0.85f * s) + j.TailYaw * Ease(Seg(s, 0.45f, 1f));

    /// <summary>How much of a neck's curl piece <paramref name="k"/> of <paramref name="m"/> takes: back at the bottom (-1), forward at the top (1).</summary>
    private static float CurlAt(int k, int m) => m > 1 ? 2f * k / (m - 1) - 1f : 0f;

    /// <summary>Where the top of serpent <paramref name="c"/>'s neck is from the bottom of it (up, forward) with every piece leaned <paramref name="lean"/> and the neck curled <paramref name="curl"/>.</summary>
    private static Vector2 NeckEnd(Serpent c, float lean, float curl)
    {
        var at = Vector2.Zero;
        int m = c.NeckRest.Length;
        for (int k = 0; k < m; k++)
        {
            var (sin, cos) = MathF.SinCos(lean + curl * CurlAt(k, m));
            var v = c.NeckRest[k];
            at += new Vector2(cos * v.X - sin * v.Y, sin * v.X + cos * v.Y);
        }
        return at;
    }

    /// <summary>
    /// The lean of serpent <paramref name="c"/>'s neck and its curl (its lower pieces drawn back and its upper ones
    /// forward) that carry its head's joint <paramref name="want"/> (up, forward) from the bottom of its neck: as near
    /// as its neck reaches, and never folded up on itself.
    /// </summary>
    private static void SolveNeck(Serpent c, Vector2 want, out float lean, out float curl)
    {
        int m = c.NeckRest.Length;
        float far = want.Length(), most = 0.985f * c.NeckLength, least = 0.4f * c.NeckLength;
        if (far > most) want *= most / far;
        else if (far < least) want = far > 1e-4f ? want * (least / far) : new Vector2(least, 0f);
        (lean, curl) = (0f, m > 1 ? 0.3f : 0f);
        const float h = 1e-3f;
        for (int n = 0; n < 8; n++)
        {
            var at = NeckEnd(c, lean, curl);
            var e = want - at;
            if (e.LengthSquared() < 1e-9f) break;
            var dl = (NeckEnd(c, lean + h, curl) - at) / h;
            if (m < 2)
            {
                float d = dl.LengthSquared();
                if (d < 1e-9f) break;
                lean += Math.Clamp(e.Dot(dl) / d, -0.6f, 0.6f);
                continue;
            }
            var dc = (NeckEnd(c, lean, curl + h) - at) / h;
            float det = dl.X * dc.Y - dl.Y * dc.X;
            if (MathF.Abs(det) < 1e-7f)
            {
                // Straight out: any curl at all gives it something to work with.
                curl += 0.15f;
                continue;
            }
            lean += Math.Clamp((e.X * dc.Y - e.Y * dc.X) / det, -0.6f, 0.6f);
            curl = Math.Clamp(curl + Math.Clamp((dl.X * e.Y - dl.Y * e.X) / det, -0.6f, 0.6f), -1.5f, 1.5f);
        }
    }

    // ---- The pose a serpent aims for ----------------------------------------------------------------------

    /// <summary>
    /// A serpent in a blow: its whole length back or forward (in body lengths), its chest's pitch, its coils, where
    /// its head is carried (in neck lengths: up, forward) with its neck turned, its head's pitch (down), its jaw,
    /// and its tail swung and lifted.
    /// </summary>
    private struct Coiled
    {
        public float Z, Pitch, Coil, HeadY, HeadZ, Turn, Head, Jaw, Tail, Lift;

        public static Coiled Between(in Coiled a, in Coiled b, float t) => new()
        {
            Z = Mix(a.Z, b.Z, t), Pitch = Mix(a.Pitch, b.Pitch, t), Coil = Mix(a.Coil, b.Coil, t), HeadY = Mix(a.HeadY, b.HeadY, t),
            HeadZ = Mix(a.HeadZ, b.HeadZ, t), Turn = Mix(a.Turn, b.Turn, t), Head = Mix(a.Head, b.Head, t), Jaw = Mix(a.Jaw, b.Jaw, t),
            Tail = Mix(a.Tail, b.Tail, t), Lift = Mix(a.Lift, b.Lift, t),
        };
    }

    /// <summary>
    /// The three poses of a serpent's blow: ready between blows, wound up for it, and as it lands.
    /// <paramref name="stroke"/> picks the side it comes from; a <paramref name="finisher"/> is the heavy one that ends a fight.
    /// </summary>
    private static void SerpentBlows(int stroke, bool finisher, out Coiled ready, out Coiled wound, out Coiled hit)
    {
        float side = (stroke % 3) switch { 1 => 1f, 2 => -1f, _ => 0f };
        // Coiled, its neck drawn up over its chest and its head high, looking down at its foe.
        ready = new Coiled { Z = -0.1f, Pitch = -0.08f, Coil = 0.7f, HeadY = 0.1f, HeadZ = -0.5f, Head = 0.3f, Jaw = 0.15f, Tail = 0.2f };
        // Back further and higher, its jaws wide.
        wound = new Coiled { Z = -0.14f, Pitch = -0.16f, Coil = 0.9f, HeadY = 0.04f, HeadZ = -0.72f, Turn = -0.3f * side, Head = -0.15f, Jaw = 1f, Tail = 0.45f, Lift = 0.25f };
        // Thrown down and forward on its foe as its coils straighten, its jaws shut on it.
        hit = new Coiled { Z = 0.03f, Pitch = 0.03f, Coil = 0.3f, HeadY = -0.3f, HeadZ = -0.2f, Turn = 0.25f * side, Head = 0.65f, Tail = -0.2f };
        if (!finisher) return;
        (wound.HeadY, wound.Pitch, wound.Coil, wound.Lift) = (0.14f, -0.26f, 1f, 0.5f);
        hit = new Coiled { Z = 0.06f, Pitch = 0.06f, Coil = 0.12f, HeadY = -0.44f, HeadZ = -0.1f, Turn = 0.15f * side, Head = 0.8f, Tail = -0.35f };
    }

    /// <summary>A serpent in its blow, by where it is between blows (as a beast's, see <see cref="BeastStriking"/>), and how tightly it is held.</summary>
    private static Coiled SerpentStriking(in Motion m, float time, int id, ref Feel feel)
    {
        float period = Math.Max(0.3f, m.Period);
        float wind = Math.Min(0.55f, 0.45f * period), follow = Math.Min(0.6f, 0.44f * period);
        const float Lead = 0.08f, Hold = 0.16f;
        int next = m.Blow + 1;
        Coiled ready, wound, hit;
        if (m.Since < follow && (m.Since < Hold || m.Until > wind))
        {
            // The blow has landed: held on it a moment, its head worrying what it has hold of, then back up.
            bool finisher = m.Blow == m.Finisher;
            SerpentBlows(m.Blow + id, finisher, out ready, out wound, out hit);
            hit.Turn += (finisher ? 0.22f : 0.1f) * MathF.Sin(m.Since * 38f);
            if (m.Since < Hold)
            {
                (feel.Body, feel.BodyDamp, feel.Head, feel.HeadDamp, feel.Root, feel.Legs) = (30f, 0.6f, 30f, 0.55f, 34f, 20f);
                return hit;
            }
            return Coiled.Between(hit, ready, Ease(Seg(m.Since, Hold, follow)));
        }
        SerpentBlows(next + id, next == m.Finisher, out ready, out wound, out hit);
        // Ready: never still, its head weaving over its foe.
        ready.Turn += 0.2f * Mathf.Sin(time * 2.3f + id);
        ready.HeadY += 0.05f * Mathf.Sin(time * 3.1f + id * 1.7f);
        ready.Jaw += 0.08f * (0.5f + 0.5f * Mathf.Sin(time * 5f + id));
        if (m.Until <= 0f) return Coiled.Between(ready, wound, 0.5f); // waiting with the blow half wound up
        if (m.Until <= Lead)
        {
            (feel.Body, feel.BodyDamp, feel.Head, feel.HeadDamp, feel.Root, feel.Legs) = (30f, 0.6f, 30f, 0.55f, 34f, 20f);
            return hit;
        }
        if (m.Until <= wind) return Coiled.Between(ready, wound, Ease(Seg(wind - m.Until, 0f, (wind - Lead) * 0.85f)));
        return ready;
    }

    /// <summary>Seconds a serpent's move that has landed still shows in its body.</summary>
    private const float MoveSeconds = 1.1f;

    /// <summary>
    /// The pose a serpent aims for doing <paramref name="m"/> (<paramref name="j"/>) and how tightly it is held;
    /// <paramref name="run"/> is how far (radians) its winding has run on besides what the ground it covers gives it:
    /// a dying one lashes where it lies.
    /// </summary>
    private static void AimSerpent(Serpent c, in Motion m, float time, int id, ref SerpentPose j, ref Feel feel, out float run)
    {
        run = 0f;
        float s = Math.Clamp(m.Stride, 0f, 1f), still = 1f - s;
        float neck = c.NeckLength;
        j.Wave = Mix(RestWave, 1f, s);
        if (s > 0f)
        {
            // Winding along: its neck leaned into it and its head low and level.
            j.HeadZ += 0.14f * neck * s;
            j.HeadY -= 0.1f * neck * s;
            j.HeadPitch += 0.05f * s;
            j.Jaw += 0.05f * s;
        }
        float calm = still * (1f - m.Fight) * (1f - m.Flourish);
        if (still > 0f)
        {
            // Its neck swaying, its blind head cocked to listen and turned after what it hears, tasting the air.
            float breath = Mathf.Sin(time * 1.7f + id * 1.3f);
            float look = Mathf.Sin(time * 0.37f + id * 0.9f) + 0.6f * Mathf.Sin(time * 0.83f + id * 1.9f);
            j.HeadY += 0.025f * neck * breath * still;
            j.HeadZ += 0.06f * neck * Mathf.Sin(time * 0.6f + id * 2.3f) * calm;
            j.Turn += 0.28f * look * calm;
            j.Tilt += 0.07f * Mathf.Sin(time * 0.5f + id) * calm;
            j.HeadYaw += 0.18f * Mathf.Sin(time * 0.61f + id * 2.3f) * calm;
            j.HeadRoll += 0.2f * Mathf.Sin(time * 0.43f + id * 1.1f) * calm;
            j.HeadPitch += 0.07f * Mathf.Sin(time * 0.9f + id) * calm;
            j.Jaw += (0.07f + 0.05f * Mathf.Sin(time * 2.3f + id)) * calm;
            // The tip of its tail curling one way and the other.
            j.TailYaw += 0.4f * Mathf.Sin(time * 0.55f + id * 0.7f) * still;
            j.TailLift += 0.08f * (0.5f + 0.5f * Mathf.Sin(time * 0.8f + id)) * still;
            // Now and then it lifts its head and gapes.
            float every = 9f + 6f * Chance(id, 11);
            float into = (time + Chance(id, 12) * every) % every;
            float gape = Ease(Seg(into, 0f, 0.5f)) * (1f - Ease(Seg(into, 1.5f, 2.1f))) * calm;
            if (gape > 0f)
            {
                j.Jaw += 0.8f * gape;
                j.HeadY += 0.06f * neck * gape;
                j.HeadZ -= 0.2f * neck * gape;
                j.HeadPitch -= 0.3f * gape;
                j.Pitch -= 0.05f * gape;
                j.TailLift += 0.2f * gape;
            }
        }
        if (m.Fight > 0f)
        {
            var st = SerpentStriking(in m, time, id, ref feel);
            float f = m.Fight;
            j.Z += st.Z * c.Lying * f;
            j.Pitch = Mix(j.Pitch, st.Pitch, f);
            j.Coil = Mix(j.Coil, st.Coil, f);
            j.HeadY = Mix(j.HeadY, st.HeadY * neck, f);
            j.HeadZ = Mix(j.HeadZ, st.HeadZ * neck, f);
            j.Turn = Mix(j.Turn, st.Turn, f);
            j.HeadPitch = Mix(j.HeadPitch, st.Head, f);
            j.HeadYaw *= 1f - f;
            j.Jaw = Mix(j.Jaw, st.Jaw, f);
            j.TailYaw = Mix(j.TailYaw, st.Tail, f);
            j.TailLift = Mix(j.TailLift, st.Lift, f);
        }
        // A boss's move: its tail drawn round to one side and whipped across to the other, or reared and its head thrown forward.
        float side = FallsTo(id);
        if (m.Move != 0 && m.Wind > 0f)
        {
            // Wound up well before it lands, and held there taut: that is the warning.
            float w = Ease(Seg(m.Wind, 0f, 0.7f));
            float taut = Mathf.Sin(time * 23f + id) * Seg(m.Wind, 0.6f, 1f);
            if (m.Move == 1)
            {
                // Its whole length drawn round to one side, its head turned to look down it.
                j.Bow = Mix(j.Bow, 2f * side, w);
                j.TailYaw = Mix(j.TailYaw, (0.9f + 0.05f * taut) * side, w);
                j.TailLift = Mix(j.TailLift, 0.3f, w);
                j.Coil *= 1f - w;
                j.Yaw += 0.3f * side * w;
                j.Turn = Mix(j.Turn, 0.6f * side, w);
                j.HeadY = Mix(j.HeadY, -0.2f * neck, w);
                j.HeadZ = Mix(j.HeadZ, -0.2f * neck, w);
                j.HeadPitch = Mix(j.HeadPitch, 0.15f, w);
                j.Jaw = Mix(j.Jaw, 0.45f, w);
            }
            else
            {
                j.Pitch = Mix(j.Pitch, m.Move == 2 ? -0.22f : -0.3f, w);
                j.Coil = Mix(j.Coil, 0.8f, w);
                j.HeadY = Mix(j.HeadY, 0.12f * neck, w);
                j.HeadZ = Mix(j.HeadZ, -0.6f * neck, w);
                j.HeadPitch = Mix(j.HeadPitch, -0.5f + 0.04f * taut, w);
                j.Jaw = Mix(j.Jaw, 0.9f, w);
                j.TailLift = Mix(j.TailLift, 0.5f + 0.1f * taut, w);
            }
            (feel.Legs, feel.LegsDamp, feel.Arms, feel.Root) = (13f, 0.85f, 11f, 12f);
        }
        else if (m.LandedMove != 0 && m.Landed < MoveSeconds)
        {
            // Landed: thrown through it at once, then let go.
            float held = 1f - Ease(Seg(m.Landed, 0.35f, MoveSeconds));
            if (m.LandedMove == 1)
            {
                // Whipped across to the other side, the whole of it swinging round after its tail.
                j.Bow = Mix(j.Bow, -2.1f * side, held);
                j.TailYaw = Mix(j.TailYaw, -1f * side, held);
                j.TailLift = Mix(j.TailLift, 0.12f, held);
                j.Coil *= 1f - held;
                j.Yaw -= 0.45f * side * held;
                j.Turn = Mix(j.Turn, -0.35f * side, held);
                j.HeadY = Mix(j.HeadY, -0.1f * neck, held);
                j.Jaw = Mix(j.Jaw, 0.7f, held);
                if (m.Landed < 0.35f) (feel.Legs, feel.LegsDamp, feel.Arms, feel.ArmsDamp, feel.Root) = (26f, 0.7f, 22f, 0.5f, 22f);
                else feel.Root = 9f;
            }
            else
            {
                j.Pitch = Mix(j.Pitch, 0.05f, held);
                j.Coil = Mix(j.Coil, 0.15f, held);
                j.HeadY = Mix(j.HeadY, -0.2f * neck, held);
                j.HeadZ = Mix(j.HeadZ, 0.05f * neck, held);
                j.HeadPitch = Mix(j.HeadPitch, 0.35f, held);
                j.Jaw = Mix(j.Jaw, m.LandedMove == 2 ? 0f : 1f, held);
                if (m.Landed < 0.3f) (feel.Head, feel.HeadDamp, feel.Body, feel.Legs) = (30f, 0.55f, 28f, 20f);
            }
        }
        // A blow that gets through: shoved the way it is struck, its neck whipped back the other way, a hiss.
        if (m.Flinch > 0f)
        {
            float f = m.Flinch;
            j.X += 0.1f * c.Size * f * m.FlinchX;
            j.Z += 0.08f * c.Size * f * m.FlinchZ;
            j.Roll -= 0.2f * f * m.FlinchX;
            j.Pitch += 0.1f * f * m.FlinchZ;
            j.Tilt -= 0.35f * f * m.FlinchX;
            j.HeadZ += 0.3f * neck * f * m.FlinchZ;
            j.HeadY -= 0.12f * neck * f;
            j.HeadPitch -= 0.35f * f;
            j.HeadYaw -= 0.4f * f * m.FlinchX;
            j.Jaw += 0.6f * f;
            j.TailYaw += 0.7f * f * (m.FlinchX != 0f ? m.FlinchX : side);
            j.TailLift += 0.3f * f;
            j.Wave += 0.5f * f;
            (feel.Body, feel.Head, feel.HeadDamp) = (24f, 16f, 0.45f);
        }
        // Over a foe it has brought down: reared as tall as it goes, its head thrown back and its jaws wide, shaking.
        if (m.Flourish > 0f)
        {
            float f = m.Flourish;
            float shake = Mathf.Sin(time * 21f + id);
            j.Pitch = Mix(j.Pitch, -0.3f, f);
            j.Coil = Mix(j.Coil, 0.5f, f);
            j.HeadY = Mix(j.HeadY, 0.16f * neck, f);
            j.HeadZ = Mix(j.HeadZ, -0.42f * neck, f);
            j.Turn = Mix(j.Turn, 0.12f * Mathf.Sin(time * 2.6f + id), f);
            j.HeadPitch = Mix(j.HeadPitch, -0.7f + 0.05f * shake, f);
            j.HeadYaw = Mix(j.HeadYaw, 0.08f * shake, f);
            j.HeadRoll = Mix(j.HeadRoll, 0.1f * Mathf.Sin(time * 17f + id), f);
            j.Jaw = Mix(j.Jaw, 1f, f);
            j.TailLift = Mix(j.TailLift, 0.55f + 0.12f * shake, f);
            j.TailYaw = Mix(j.TailYaw, 0.3f * shake, f);
        }
        if (m.Death is { } death) DyingSerpent(c, death, id, ref j, ref feel, ref run);
        if (Bend) ExerciseSerpent(c, time, ref j, ref run);
    }

    /// <summary>
    /// A dying serpent (see <see cref="Death"/>): its head thrown up and back with a shriek, its whole length lashing
    /// for a second, slower and slower; then down it comes, its neck laid out along the ground to one side and its
    /// head on its cheek with its jaws open, its body over on its side a little and its tail in a last curl.
    /// </summary>
    private static void DyingSerpent(Serpent c, Death death, int id, ref SerpentPose j, ref Feel feel, ref float run)
    {
        float t = death.Seconds;
        if (t <= 0f) return;
        feel = new Feel
        {
            Legs = 10f, Body = 12f, Head = 9f, Arms = 7f, Root = 20f,
            LegsDamp = 0.6f, BodyDamp = 0.65f, HeadDamp = 0.5f, ArmsDamp = 0.36f, RootDamp = 0.8f,
        };
        float side = FallsTo(id), r1 = Chance(id, 1), r2 = Chance(id, 2);
        float neck = c.NeckLength;
        float rock = Ease(Seg(t, 0f, 0.1f));
        float lash = Seg(t, 0.05f, 0.25f) * (1f - Ease(Seg(t, 0.8f, 1.6f)));
        float fall = Ease(Seg(t, 0.6f, 1.2f)), down = Ease(Seg(t, 1.05f, 1.6f));
        run = 12f * (1f - MathF.Exp(-t * 1.7f));
        j.Wave = Mix(Mix(j.Wave, 1.6f, lash), 0.6f, down);
        j.Bow = Mix(j.Bow * (1f - rock), 0.45f * side * (0.5f + r1), down);
        j.Coil = Mix(j.Coil, 0.2f, rock);
        j.TailYaw = Mix(j.TailYaw * (1f - rock), -0.7f * side * r2, down);
        j.TailLift = Mix(Mix(j.TailLift, 0.5f, lash), 0f, down);
        j.Roll = Mix(j.Roll * (1f - rock), 0.5f * side, fall);
        j.Pitch = Mix(Mix(j.Pitch, -0.24f, rock), 0f, fall);
        j.X *= 1f - rock;
        j.Z *= 1f - rock;
        // Where its head comes to rest: on its cheek on the ground, out in front of the bottom of its neck.
        var bottom = c.Joint[c.Neck[0]];
        float cheek = 0.3f * c.HeadLength - bottom.Y;
        float restY = cheek - c.HeadRest.X, restZ = MathF.Sqrt(MathF.Max(0f, MathF.Pow(0.97f * neck, 2f) - cheek * cheek)) - c.HeadRest.Y;
        j.HeadY = Mix(Mix(j.HeadY, 0.1f * neck, rock), restY, fall);
        j.HeadZ = Mix(Mix(j.HeadZ, -0.4f * neck, rock), restZ, fall);
        j.Turn = Mix(j.Turn * (1f - rock) + 0.3f * lash * MathF.Sin(t * 9f + id), 0.7f * side, fall);
        j.Tilt *= 1f - rock;
        j.HeadPitch = Mix(Mix(j.HeadPitch, -0.6f, rock), 0.05f, fall);
        j.HeadYaw = Mix(j.HeadYaw * (1f - rock), 0.3f * side, down);
        j.HeadRoll = Mix(j.HeadRoll * (1f - rock), 0.9f * side, down);
        j.Jaw = Mix(Mix(j.Jaw, 1f, rock), 0.55f, down);
    }

    /// <summary>
    /// Looking at a rig (--lab=bend): the serpent's joints put through their range in turn, so a badly placed one
    /// shows. Its head down, up and round and its jaw dropped; its head carried back, up and forward with its neck
    /// turned; its length bowed one way and the other, then coiled; its tail swung and lifted; a few waves run along
    /// it where it lies; and its chest reared.
    /// </summary>
    private static void ExerciseSerpent(Serpent c, float time, ref SerpentPose j, ref float run)
    {
        float t = time % 14f;
        static float Hump(float t, float from, float to) => t <= from || t >= to ? 0f : 0.5f - 0.5f * MathF.Cos(MathF.Tau * (t - from) / (to - from));
        float head = Hump(t, 0f, 2f), jaw = Hump(t, 2f, 3f), neck = Hump(t, 3f, 6f), bow = Hump(t, 6f, 8f), coil = Hump(t, 8f, 9.5f), tail = Hump(t, 9.5f, 11f);
        float wave = Hump(t, 11f, 13f), rear = Hump(t, 13f, 14f);
        j.HeadPitch += 0.6f * head * MathF.Sin(MathF.Tau * t / 2f);
        j.HeadYaw += 0.6f * head * MathF.Sin(MathF.Tau * t);
        j.HeadRoll += 0.5f * head * MathF.Sin(MathF.Tau * t / 2f);
        j.Jaw += jaw;
        j.HeadZ -= 0.7f * c.NeckLength * neck * MathF.Sin(MathF.Tau * (t - 3f) / 3f);
        j.HeadY -= 0.35f * c.NeckLength * neck;
        j.Turn += 0.8f * neck * MathF.Sin(MathF.Tau * (t - 3f) / 1.5f);
        j.Bow += 1.5f * bow * MathF.Sin(MathF.Tau * (t - 6f) / 2f);
        j.Coil += coil;
        j.TailYaw += tail * MathF.Sin(MathF.Tau * (t - 9.5f) / 1.5f);
        j.TailLift += 0.6f * tail;
        j.Wave += wave;
        if (t > 11f) run += MathF.Tau * 1.5f * Math.Min(t - 11f, 2f);
        j.Pitch -= 0.3f * rear;
    }

    // ---- Drawing it ---------------------------------------------------------------------------------------

    /// <summary>For scripted tests: the serpents drawn on their bones in the last frame, and the bones they have.</summary>
    public int Serpents { get; private set; }
    public int SerpentBones { get; private set; }

    private int _serpentsNow, _serpentBonesNow;
    private long _serpentWinds, _serpentBlows, _serpentGapes, _serpentMoves, _serpentFalls;

    /// <summary>
    /// For scripted tests: <c>serpent_rigs</c> (the serpent rigs read), <c>serpents</c> and <c>serpent_bones</c>
    /// (those drawn on their bones in the last frame, and their bones), <c>serpent_winds</c> (the frames one was drawn
    /// winding along), <c>serpent_blows</c> (winding up or landing a blow), <c>serpent_gapes</c> (with its jaws wide),
    /// <c>serpent_moves</c> (winding up or landing a boss's move) and <c>serpent_falls</c> (dying).
    /// </summary>
    public string DescribeSerpents() =>
        $"serpent_rigs={Sculpted.SerpentCount} serpents={Serpents} serpent_bones={SerpentBones} serpent_winds={_serpentWinds} " +
        $"serpent_blows={_serpentBlows} serpent_gapes={_serpentGapes} serpent_moves={_serpentMoves} serpent_falls={_serpentFalls}";

    /// <summary>A frame begins: the serpents counted in the last one are those drawn.</summary>
    private void BeginSerpents()
    {
        (Serpents, SerpentBones) = (_serpentsNow, _serpentBonesNow);
        _serpentsNow = _serpentBonesNow = 0;
    }

    private void AddSerpent(Rig rig, Serpent c, Level level, Vector3 pos, float yaw, Color team, in Motion m, float time, int id)
    {
        if (!_puppets.TryGetValue(id, out var puppet)) _puppets[id] = puppet = new Puppet { Frame = -10, Phase = Chance(id, 7) * MathF.Tau };
        bool fresh = puppet.Frame != _frameNo - 1 || puppet.Rig != rig, again = puppet.Frame == _frameNo;
        // The wave runs back along it as fast as the ground goes by under it.
        if (!again) puppet.Phase = Mathf.PosMod(puppet.Phase + m.Speed * _delta * MathF.Tau * Waves / c.Lying, MathF.Tau);
        var want = default(SerpentPose);
        var feel = Feel.Alive;
        (feel.Legs, feel.LegsDamp, feel.Arms, feel.ArmsDamp, feel.Body, feel.BodyDamp) = (7f, 0.9f, 6f, 0.42f, 13f, 0.8f);
        AimSerpent(c, in m, time, id, ref want, ref feel, out float run);
        if (fresh)
        {
            // Not drawn last frame (new, or back in view): it takes up its pose as it is.
            puppet.Serpent = want;
            puppet.SerpentVel = default;
            puppet.Rig = rig;
        }
        else if (!again) Follow(puppet, ref want, in feel, _delta);
        puppet.Frame = _frameNo;
        if (!again)
        {
            _serpentsNow++;
            _serpentBonesNow += c.Kind.Length;
            if (m.Death != null) _serpentFalls++;
            else if ((m.Move != 0 && m.Wind > 0f) || (m.LandedMove != 0 && m.Landed < MoveSeconds)) _serpentMoves++;
            else if (m.Fight > 0.5f && (m.Since < 0.3f || (m.Until > 0f && m.Until < 0.3f))) _serpentBlows++;
            else if (m.Stride > 0.5f && m.Speed > 0.05f) _serpentWinds++;
            if (c.Jaw >= 0 && puppet.Serpent.Jaw > 0.6f) _serpentGapes++;
        }
        PlaceSerpent(rig, c, level, pos, yaw, team, in puppet.Serpent, puppet.Phase + run);
    }

    /// <summary>
    /// Writes the parts of serpent <paramref name="rig"/> in pose <paramref name="j"/> lying at <paramref name="pos"/>
    /// facing <paramref name="yaw"/>, <paramref name="phase"/> (radians) through its winding.
    /// </summary>
    private void PlaceSerpent(Rig rig, Serpent c, Level level, Vector3 pos, float yaw, Color team, in SerpentPose j, float phase)
    {
        var root = M3.Heading(yaw + j.Yaw);
        int parts = c.Kind.Length, bodies = c.Body.Length, necks = c.Neck.Length;
        Span<M3> turn = stackalloc M3[parts];
        Span<Vector3> joint = stackalloc Vector3[parts];
        Span<float> way = stackalloc float[bodies + 1];
        // Which way each piece of what lies on the ground points. Its chest, with its neck and head on it, is the
        // heaviest of them: it turns least for what the rest does.
        float chestWeight = 2.5f * c.ChestTo, weight = chestWeight;
        way[0] = Winding(in j, phase, 0.5f * c.ChestTo);
        float mean = way[0] * chestWeight;
        for (int i = 0; i < bodies; i++)
        {
            way[i + 1] = Winding(in j, phase, 0.5f * (c.From[i] + c.To[i]));
            mean += way[i + 1] * (c.To[i] - c.From[i]);
            weight += c.To[i] - c.From[i];
        }
        mean *= Balance / weight;
        var chest = M3.Identity;
        chest.TurnY(way[0] - mean);
        chest.TurnX(j.Pitch);
        turn[0] = chest;
        joint[0] = c.Joint[0];
        float sideways = 0f, lengthways = 0f, low = 0f;
        for (int i = 0; i < bodies; i++)
        {
            int p = c.Body[i], above = c.Above[p];
            var t = turn[above];
            t.TurnY(way[i + 1] - way[i]);
            // What its chest is tipped back the first of its body takes up, so the rest lies as it lay; its tail lifted towards the tip.
            float lift = j.TailLift * (Ease(Seg(c.To[i], 0.5f, 1f)) - Ease(Seg(c.From[i], 0.5f, 1f)));
            t.TurnX(lift - (i == 0 ? 0.6f : i == 1 ? 0.4f : 0f) * j.Pitch);
            turn[p] = t;
            joint[p] = joint[above] + turn[above].Of(c.Joint[p] - c.Joint[above]);
            // Where it has got to: it stays where its weight is, and on the ground.
            var end = joint[p] + t.Of(c.End[p] - c.Joint[p]);
            var mid = 0.5f * (joint[p] + end) - 0.5f * (c.Joint[p] + c.End[p]);
            sideways += mid.X * (c.To[i] - c.From[i]);
            lengthways += mid.Z * (c.To[i] - c.From[i]);
            low = Math.Min(low, Math.Min(joint[p].Y - c.Joint[p].Y, end.Y - c.End[p].Y));
        }
        var shift = new Vector3(j.X - sideways / weight, j.Y - low, j.Z - lengthways / weight);
        joint[0] += shift;
        for (int i = 0; i < bodies; i++) joint[c.Body[i]] += shift;
        // Rolled, each piece about its own spine where it lies.
        if (j.Roll != 0f)
        {
            turn[0].TurnZ(j.Roll);
            for (int i = 0; i < bodies; i++) turn[c.Body[i]].TurnZ(j.Roll);
        }
        // Its neck, carrying its head where the pose has it; turned and leaned at the bottom.
        SolveNeck(c, c.HeadRest + new Vector2(j.HeadY, j.HeadZ), out float lean, out float curl);
        float last = 0f;
        for (int k = 0; k < necks; k++)
        {
            int p = c.Neck[k], above = c.Above[p];
            var t = turn[above];
            if (k == 0)
            {
                t.TurnY(j.Turn - Steady * (way[0] - mean));
                t.TurnZ(j.Tilt);
            }
            float a = lean + curl * CurlAt(k, necks);
            t.TurnX(a - last);
            last = a;
            turn[p] = t;
            joint[p] = joint[above] + turn[above].Of(c.Joint[p] - c.Joint[above]);
        }
        {
            int p = c.Head, above = c.Above[p];
            var t = turn[above];
            t.TurnY(j.HeadYaw);
            t.TurnX(j.HeadPitch - last);
            t.TurnZ(j.HeadRoll - j.Tilt);
            turn[p] = t;
            joint[p] = joint[above] + turn[above].Of(c.Joint[p] - c.Joint[above]);
        }
        if (c.Jaw >= 0)
        {
            int p = c.Jaw, above = c.Above[p];
            var t = turn[above];
            t.TurnX(Gape * Math.Clamp(j.Jaw, 0f, 1.15f));
            turn[p] = t;
            joint[p] = joint[above] + turn[above].Of(c.Joint[p] - c.Joint[above]);
        }
        // Each part about its joint, and, for its skin, how it is turned from the part above it.
        bool tinted = Splay > 0f || Bend;
        for (int p = 0; p < parts; p++)
        {
            var m = root.Times(turn[p]);
            var o = pos + root.Of(joint[p]);
            if (_gore.Any) _stain = StainOf(c.Kind[p] >= SerpentBone.Head, false, in _gore, _goreOf, p);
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
                WriteSkinned(level.Parts[p], in m, o, tinted ? SerpentTint(c, p) : team, q, tinted);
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

    /// <summary>The colours of scripts/rig-serpent.py's map: the chest white, the body blue and green in turn to the tail, the neck purple (paler in turn), the head pink, the jaw orange.</summary>
    private static Color SerpentTint(Serpent c, int part)
    {
        switch (c.Kind[part])
        {
            case SerpentBone.Chest: return new Color(1f, 1f, 1f);
            case SerpentBone.Head: return new Color(1f, 0.55f, 0.8f);
            case SerpentBone.Jaw: return new Color(1f, 0.6f, 0.15f);
        }
        int nth = 0;
        for (int p = 0; p < part; p++)
            if (c.Kind[p] == c.Kind[part]) nth++;
        bool even = (nth & 1) == 0;
        if (c.Kind[part] == SerpentBone.Body) return even ? new Color(0.2f, 0.35f, 1f) : new Color(0.15f, 0.65f, 0.15f);
        return even ? new Color(0.6f, 0.35f, 0.85f) : new Color(0.82f, 0.7f, 1f);
    }
}
