using System;
using System.Runtime.InteropServices;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// How models that hang in the air on beating wings move (see <see cref="HovererSkeleton"/>): the giant hornet. As
/// for a beast on four legs (<see cref="PlaceBeast"/>), what one is doing is turned into a pose it aims for
/// (<see cref="AimHoverer"/>, a <see cref="HovererPose"/>) that the pose it is drawn in follows on springs; its bones
/// are then worked out from that pose (<see cref="PlaceHoverer"/>).
///
/// It is never still. Its wings beat too fast to follow (<see cref="Buzz"/> times a second, the hind pair a little
/// after the fore); it rides up and down on them, holds a place in the air a moment and leaves it at once for
/// another a hand's breadth off, leaning the way it goes, its head turning in jerks; its legs hang under it and
/// swing after it, each in its own time; its abdomen, which the model hangs to one side, sways out from behind it
/// and back. Flying along it tips its nose down, its abdomen streams out behind and its legs trail. It fights with
/// its sting: back and up with its abdomen cocked, then thrown down on its foe reared, its abdomen curled right
/// under it so that the sting goes in forward, its forelegs reaching to take hold. A blow that gets through knocks
/// it across the air, its wings faltering; over a foe brought down it climbs and weaves, pumping its abdomen.
/// Killed, its wings stop: it is knocked back, drops spinning, ever faster, onto its back, bounces, and lies with
/// its wings flat on the ground, its legs curling up over it and a last buzz or two in its wings.
/// A look only: the rules know nothing of wings, and count it as walking.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>A hoverer's bones, ready to pose (metres, in the unit's own frame as the model hangs).</summary>
    private sealed class Hoverer
    {
        public HovererBone[] Kind = Array.Empty<HovererBone>();
        public int[] Above = Array.Empty<int>();
        public Vector3[] Joint = Array.Empty<Vector3>(), End = Array.Empty<Vector3>();
        /// <summary>Its abdomen, the end of that and its head (-1 for none); its wings; its legs, and each one's bone below the knee (-1 for a leg of one bone).</summary>
        public int Abdomen = -1, Sting = -1, Head = -1;
        public int[] Wing = Array.Empty<int>(), Leg = Array.Empty<int>(), Shin = Array.Empty<int>();
        /// <summary>Each wing: the side it is on (-1 the -x side, 1 the +x), how far back it is swept and how far it rises as modelled (radians), and how long after the foremost it beats (radians).</summary>
        public float[] WingSide = Array.Empty<float>(), WingBack = Array.Empty<float>(), WingRise = Array.Empty<float>(), WingLag = Array.Empty<float>();
        /// <summary>Each leg: its side, and where along the body it hangs (-1 the foremost, 1 the hindmost).</summary>
        public float[] LegSide = Array.Empty<float>(), LegAlong = Array.Empty<float>();
        /// <summary>How far its abdomen is turned to bring it straight behind (radians): the model hangs it to one side.</summary>
        public float Straight;
        /// <summary>Its length from the front of its head to the end of its abdomen; how high the middle of its body hangs; how high that is lying on its back.</summary>
        public float Size, Height, OnBack;
    }

    private static Hoverer MakeHoverer(HovererSkeleton s)
    {
        const float u = Sculpt.UnitSize;
        int parts = s.Kind.Length;
        var c = new Hoverer
        {
            Kind = s.Kind, Above = s.Above, Joint = new Vector3[parts], End = new Vector3[parts],
            Wing = new int[s.Wings], WingSide = new float[s.Wings], WingBack = new float[s.Wings], WingRise = new float[s.Wings], WingLag = new float[s.Wings],
            Leg = new int[s.Legs], Shin = new int[s.Legs], LegSide = new float[s.Legs], LegAlong = new float[s.Legs],
        };
        int w = 0, l = 0;
        for (int p = 0; p < parts; p++)
        {
            (c.Joint[p], c.End[p]) = (s.Joint[p] * u, s.End[p] * u);
            switch (s.Kind[p])
            {
                case HovererBone.Abdomen: c.Abdomen = p; break;
                case HovererBone.Sting: c.Sting = p; break;
                case HovererBone.Head: c.Head = p; break;
                case HovererBone.Wing: c.Wing[w++] = p; break;
                case HovererBone.Upper: (c.Leg[l], c.Shin[l]) = (p, -1); l++; break;
                case HovererBone.Lower: c.Shin[l - 1] = p; break;
            }
        }
        float front = float.MinValue, back = float.MaxValue;
        foreach (int p in c.Wing) (front, back) = (Math.Max(front, c.Joint[p].Z), Math.Min(back, c.Joint[p].Z));
        for (int k = 0; k < c.Wing.Length; k++)
        {
            int p = c.Wing[k];
            var d = c.End[p] - c.Joint[p];
            float out_ = MathF.Abs(d.X);
            c.WingSide[k] = d.X >= 0f ? 1f : -1f;
            c.WingBack[k] = MathF.Atan2(-d.Z, Math.Max(out_, 1e-4f));
            c.WingRise[k] = MathF.Atan2(d.Y, MathF.Sqrt(d.X * d.X + d.Z * d.Z));
            c.WingLag[k] = front - back > 1e-4f ? 0.9f * (front - c.Joint[p].Z) / (front - back) : 0f;
        }
        (front, back) = (float.MinValue, float.MaxValue);
        foreach (int p in c.Leg) (front, back) = (Math.Max(front, c.Joint[p].Z), Math.Min(back, c.Joint[p].Z));
        for (int k = 0; k < c.Leg.Length; k++)
        {
            int p = c.Leg[k];
            c.LegSide[k] = c.Joint[p].X >= c.Joint[0].X ? 1f : -1f;
            c.LegAlong[k] = front - back > 1e-4f ? 1f - 2f * (c.Joint[p].Z - back) / (front - back) : 0f;
        }
        if (c.Abdomen >= 0)
        {
            var tip = c.End[c.Sting >= 0 ? c.Sting : c.Abdomen] - c.Joint[c.Abdomen];
            if (tip.Z < 0f) c.Straight = MathF.Atan2(tip.X, -tip.Z);
        }
        var nose = c.Head >= 0 ? c.End[c.Head] : c.End[0];
        var tail = c.Sting >= 0 ? c.Joint[c.Sting] : c.Abdomen >= 0 ? c.End[c.Abdomen] : c.Joint[0];
        c.Size = Math.Max(0.05f, (nose - tail).Length());
        c.Height = c.Joint[0].Y;
        c.OnBack = Math.Clamp(s.Back * u - c.Joint[0].Y, 0.01f, Math.Max(0.01f, c.Height));
        return c;
    }

    /// <summary>
    /// A pose of a hoverer (radians, metres). All of it moved in the unit's own frame (to its side, up, forward) and
    /// turned; its body tipped (<see cref="Pitch"/>: nose down, so reared is negative) and rolled; its abdomen curled
    /// under it (<see cref="Curl"/>), swung to a side and the end of it curled further; its head; its wings swept
    /// back, lifted, laid level (<see cref="Flat"/>, 0..1) and how wide they beat (<see cref="Beat"/>, 1 in the air);
    /// its legs trailing back, drawn up under it (<see cref="Tuck"/>, 0..1), the fore ones reaching forward and all
    /// of them spread.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct HovererPose
    {
        public float X, Y, Z, Yaw;
        public float Pitch, Roll;
        public float Curl, Swing, Tip;
        public float HeadPitch, HeadYaw, HeadRoll;
        public float Sweep, Lift, Flat, Beat;
        public float Trail, Tuck, Reach, Spread;
        public const int Count = 20;
        public const int Trunk = 4, AbdomenAt = 6, HeadAt = 9, WingsAt = 12, LegsAt = 16;
    }

    private static void Follow(Puppet p, ref HovererPose want, in Feel feel, float dt)
    {
        var at = MemoryMarshal.CreateSpan(ref p.Hoverer.X, HovererPose.Count);
        var vel = MemoryMarshal.CreateSpan(ref p.HovererVel.X, HovererPose.Count);
        var to = MemoryMarshal.CreateSpan(ref want.X, HovererPose.Count);
        for (int k = 0; k < HovererPose.Count; k++)
        {
            float omega, damp;
            if (k < HovererPose.Trunk) (omega, damp) = (feel.Root, feel.RootDamp);
            else if (k < HovererPose.AbdomenAt) (omega, damp) = (feel.Body, feel.BodyDamp);
            // Its abdomen and its legs hang from it (the arms' numbers, which it has no other use for), its legs the looser; its wings are quick (the legs').
            else if (k < HovererPose.HeadAt) (omega, damp) = (feel.Arms, feel.ArmsDamp);
            else if (k < HovererPose.WingsAt) (omega, damp) = (feel.Head, feel.HeadDamp);
            else if (k < HovererPose.LegsAt) (omega, damp) = (feel.Legs, feel.LegsDamp);
            else (omega, damp) = (feel.Arms * 0.8f, feel.ArmsDamp * 0.8f);
            Spring(ref at[k], ref vel[k], to[k], omega, damp, dt);
        }
    }

    // ---- The pose a hoverer aims for ----------------------------------------------------------------------

    /// <summary>Beats a second of a hoverer's wings, and how far each way they go from where they are held (radians).</summary>
    public const float Buzz = 17f, WingStroke = 0.62f;

    /// <summary>
    /// The place in the air hoverer <paramref name="id"/> holds at <paramref name="time"/> (each number -1..1): one
    /// it keeps for <paramref name="every"/> seconds and then leaves at once for another.
    /// </summary>
    private static void Dart(float time, int id, float every, out float x, out float z)
    {
        int k = (int)MathF.Floor(time / every + Chance(id, 23) * 9f);
        (x, z) = (2f * Chance(id + k * 7919, 24) - 1f, 2f * Chance(id + k * 7919, 25) - 1f);
    }

    /// <summary>
    /// A hoverer in a blow: where it is from its place in the air (in body lengths: aside, up, forward), its body's
    /// pitch and roll, its abdomen curled under and the end of it further, how far its abdomen is brought straight
    /// behind it (0..1), its head's pitch, and its legs drawn up and its forelegs reaching.
    /// </summary>
    private struct Stab
    {
        public float X, Y, Z, Pitch, Roll, Curl, Tip, Straight, Head, Tuck, Reach;

        public static Stab Between(in Stab a, in Stab b, float t) => new()
        {
            X = Mix(a.X, b.X, t), Y = Mix(a.Y, b.Y, t), Z = Mix(a.Z, b.Z, t), Pitch = Mix(a.Pitch, b.Pitch, t), Roll = Mix(a.Roll, b.Roll, t),
            Curl = Mix(a.Curl, b.Curl, t), Tip = Mix(a.Tip, b.Tip, t), Straight = Mix(a.Straight, b.Straight, t), Head = Mix(a.Head, b.Head, t),
            Tuck = Mix(a.Tuck, b.Tuck, t), Reach = Mix(a.Reach, b.Reach, t),
        };
    }

    /// <summary>
    /// The three poses of a hoverer's blow: ready between blows, wound up for it, and as it lands.
    /// <paramref name="stroke"/> picks the side it comes from; a <paramref name="finisher"/> is the heavy one that ends a fight.
    /// </summary>
    private static void HovererBlows(int stroke, bool finisher, out Stab ready, out Stab wound, out Stab hit)
    {
        float side = (stroke % 3) switch { 1 => 1f, 2 => -1f, _ => 0f };
        // Before its foe, a little back and up, its sting brought round under it already.
        ready = new Stab { Y = 0.1f, Z = -0.1f, Pitch = -0.12f, Curl = 0.3f, Tip = 0.15f, Straight = 0.7f, Reach = 0.25f };
        // Back and up and off to one side, its abdomen cocked out behind it, its legs drawn up.
        wound = new Stab { X = 0.35f * side, Y = 0.4f, Z = -0.45f, Pitch = 0.3f, Roll = -0.3f * side, Curl = -0.35f, Tip = -0.25f, Straight = 1f, Head = 0.3f, Tuck = 0.5f, Reach = 0.1f };
        // Thrown down on its foe, reared, its abdomen curled right under it so the sting goes in forward, its forelegs taking hold.
        hit = new Stab { X = -0.05f * side, Y = -0.18f, Z = 0.5f, Pitch = -0.8f, Roll = 0.12f * side, Curl = 1.05f, Tip = 0.65f, Straight = 1f, Head = 0.35f, Reach = 1f };
        if (!finisher) return;
        (wound.Y, wound.Z) = (0.6f, -0.55f);
        (hit.Z, hit.Pitch, hit.Curl, hit.Tip) = (0.6f, -0.95f, 1.25f, 0.8f);
    }

    /// <summary>A hoverer in its blow, by where it is between blows (as a beast's, see <see cref="BeastStriking"/>), and how tightly it is held.</summary>
    private static Stab HovererStriking(in Motion m, float time, int id, ref Feel feel)
    {
        float period = Math.Max(0.3f, m.Period);
        float wind = Math.Min(0.4f, 0.45f * period), follow = Math.Min(0.45f, 0.44f * period);
        const float Lead = 0.06f, Hold = 0.12f;
        int next = m.Blow + 1;
        Stab ready, wound, hit;
        if (m.Since < follow && (m.Since < Hold || m.Until > wind))
        {
            // The blow has landed: held on it a moment, the sting driven in again and again, then away.
            bool finisher = m.Blow == m.Finisher;
            HovererBlows(m.Blow + id, finisher, out ready, out wound, out hit);
            hit.Curl += (finisher ? 0.2f : 0.1f) * MathF.Sin(m.Since * 52f);
            if (m.Since < Hold)
            {
                (feel.Root, feel.RootDamp, feel.Body, feel.BodyDamp, feel.Arms, feel.ArmsDamp) = (40f, 0.8f, 34f, 0.75f, 34f, 0.7f);
                return hit;
            }
            return Stab.Between(hit, ready, Ease(Seg(m.Since, Hold, follow)));
        }
        HovererBlows(next + id, next == m.Finisher, out ready, out wound, out hit);
        // Ready: never still, shifting from side to side before its foe.
        Dart(time, id, 0.45f, out float dx, out float dz);
        ready.X += 0.3f * dx;
        ready.Y += 0.12f * dz;
        ready.Roll -= 0.2f * dx;
        if (m.Until <= 0f) return Stab.Between(ready, wound, 0.4f); // waiting with the blow part wound up
        if (m.Until <= Lead)
        {
            (feel.Root, feel.RootDamp, feel.Body, feel.BodyDamp, feel.Arms, feel.ArmsDamp) = (40f, 0.8f, 34f, 0.75f, 34f, 0.7f);
            return hit;
        }
        if (m.Until <= wind) return Stab.Between(ready, wound, Ease(Seg(wind - m.Until, 0f, (wind - Lead) * 0.85f)));
        return ready;
    }

    /// <summary>
    /// The pose a hoverer aims for doing <paramref name="m"/> (<paramref name="j"/>) and how tightly it is held;
    /// <paramref name="buzz"/> is how fast its wings beat, in <see cref="Buzz"/>es.
    /// </summary>
    private static void AimHoverer(Hoverer c, in Motion m, float time, int id, ref HovererPose j, ref Feel feel, out float buzz)
    {
        float s = Math.Clamp(m.Stride, 0f, 1f), still = 1f - s, fight = Math.Clamp(m.Fight, 0f, 1f);
        float size = c.Size;
        buzz = 1f + 0.2f * s;
        j.Beat = 1f;
        // Riding up and down on its wings, with a shiver in it.
        j.Y = size * (0.07f * Mathf.Sin(time * 2.6f + id * 1.3f) + 0.018f * Mathf.Sin(time * 11f + id));
        // It holds a place a moment and leaves it at once for another, leaning the way it goes.
        float calm = still * (1f - fight) * (1f - m.Flourish), roam = still * (1f - fight);
        Dart(time, id, 0.9f + 0.6f * Chance(id, 21), out float dx, out float dz);
        j.X = 0.3f * size * dx * roam;
        j.Z = 0.2f * size * dz * roam;
        j.Yaw = 0.3f * dx * calm;
        j.Roll = -0.18f * dx * roam + 0.05f * Mathf.Sin(time * 3.1f + id);
        j.Pitch = 0.06f * Mathf.Sin(time * 1.9f + id * 0.7f) + 0.1f * dz * roam;
        // Its abdomen swaying out from behind it and back, pulsing as it breathes.
        float sway = 0.5f + 0.5f * Mathf.Sin(time * 0.7f + id * 2.1f);
        j.Swing = c.Straight * Mix(Mix(0.2f, 0.8f, sway), 0.9f, s);
        j.Curl = 0.05f * Mathf.Sin(time * 5.2f + id);
        j.Tip = 0.07f * Mathf.Sin(time * 5.2f + id - 0.9f);
        // Its head turning in jerks.
        Dart(time + 3.7f, id + 5, 0.7f + 0.5f * Chance(id, 22), out float hx, out float hz);
        j.HeadYaw = 0.4f * hx * calm;
        j.HeadRoll = 0.25f * hz * calm;
        j.HeadPitch = 0.1f * hz * calm;
        j.Spread = 0.08f + 0.05f * Mathf.Sin(time * 1.3f + id);
        if (s > 0f)
        {
            // Flying along: its nose down, its abdomen streaming out behind and its legs trailing.
            j.Pitch += 0.3f * s;
            j.Curl -= 0.3f * s;
            j.Tip -= 0.1f * s;
            j.Trail += 0.75f * s;
            j.Tuck += 0.15f * s;
            j.Sweep += 0.08f * s;
            j.Y += 0.03f * size * Mathf.Sin(time * 7f + id) * s;
        }
        if (fight > 0f)
        {
            var st = HovererStriking(in m, time, id, ref feel);
            j.X += st.X * size * fight;
            j.Y += st.Y * size * fight;
            j.Z += st.Z * size * fight;
            j.Pitch = Mix(j.Pitch, st.Pitch, fight);
            j.Roll = Mix(j.Roll, st.Roll, fight);
            j.Curl = Mix(j.Curl, st.Curl, fight);
            j.Tip = Mix(j.Tip, st.Tip, fight);
            j.Swing = Mix(j.Swing, c.Straight * st.Straight, fight);
            j.HeadPitch = Mix(j.HeadPitch, st.Head, fight);
            j.Tuck = Mix(j.Tuck, st.Tuck, fight);
            j.Reach = Mix(j.Reach, st.Reach, fight);
        }
        // A blow that gets through: knocked across the air the way it is struck, tipped over, its wings faltering.
        if (m.Flinch > 0f)
        {
            float f = m.Flinch;
            j.X += 0.45f * size * f * m.FlinchX;
            j.Z += 0.4f * size * f * m.FlinchZ;
            j.Y -= 0.25f * size * f;
            j.Roll -= 0.7f * f * m.FlinchX;
            j.Pitch += 0.5f * f * m.FlinchZ;
            j.Beat *= 1f - 0.65f * f;
            j.Lift += 0.25f * f;
            j.Tuck += 0.7f * f;
            j.Curl += 0.35f * f;
            (feel.Root, feel.RootDamp, feel.Body, feel.BodyDamp) = (15f, 0.45f, 14f, 0.4f);
        }
        // Over a foe it has brought down: up it goes, weaving, its abdomen pumping.
        if (m.Flourish > 0f)
        {
            float f = m.Flourish;
            j.Y += 0.5f * size * f;
            j.Yaw = Mix(j.Yaw, 0.7f * Mathf.Sin(time * 4.4f + id), f);
            j.Roll = Mix(j.Roll, 0.35f * Mathf.Cos(time * 4.4f + id), f);
            j.Pitch = Mix(j.Pitch, -0.25f, f);
            j.Curl = Mix(j.Curl, 0.55f + 0.3f * Mathf.Sin(time * 16f + id), f);
            j.Tip = Mix(j.Tip, 0.4f + 0.2f * Mathf.Sin(time * 16f + id + 1f), f);
            j.Tuck = Mix(j.Tuck, 0.6f, f);
            buzz += 0.2f * f;
        }
        if (m.Death is { } death) DyingHoverer(c, death, id, ref j, ref feel, ref buzz);
        if (!Wings) j.Beat = 0f;
        if (Bend) ExerciseHoverer(c, time, ref j);
    }

    /// <summary>Seconds a dead hoverer hangs before it drops, and that it then takes to reach the ground.</summary>
    private const float DropAfter = 0.18f, DropSeconds = 0.5f;

    /// <summary>
    /// A dying hoverer (see <see cref="Death"/>): knocked back with its wings stopped, it drops spinning, ever
    /// faster, and rolls over as it goes; it lands on its back, bounces, and lies with its wings flat on the ground,
    /// its legs curling up over it, its abdomen laid back, a last buzz or two in its wings.
    /// </summary>
    private static void DyingHoverer(Hoverer c, Death death, int id, ref HovererPose j, ref Feel feel, ref float buzz)
    {
        float t = death.Seconds;
        if (t <= 0f) return;
        feel = new Feel
        {
            Root = 30f, Body = 15f, Head = 9f, Arms = 8f, Legs = 30f,
            RootDamp = 1f, BodyDamp = 0.6f, HeadDamp = 0.5f, ArmsDamp = 0.35f, LegsDamp = 0.8f,
        };
        float side = FallsTo(id), r1 = Chance(id, 1), r2 = Chance(id, 2);
        float size = c.Size;
        float lands = DropAfter + DropSeconds + 0.1f * r1;
        float struck = Ease(Seg(t, 0f, 0.1f));
        float drop = Seg(t, DropAfter, lands);
        drop *= drop;
        float over = Ease(Seg(t, DropAfter, lands - 0.06f)), down = Ease(Seg(t, lands, lands + 0.3f));
        float since = Math.Max(0f, t - lands);
        float bounce = t > lands ? 0.2f * size * MathF.Exp(-since * 7f) * MathF.Abs(MathF.Sin(since * 13f)) : 0f;
        j.X *= 1f - struck;
        j.Z = Mix(j.Z, -0.3f * size, struck);
        j.Y = Mix(Mix(j.Y, 0.12f * size, struck), c.OnBack - c.Height, drop) + bounce;
        // Spinning as it falls, and still where it lands.
        j.Yaw = side * (2.2f + 2f * r2) * (1f - MathF.Exp(-Math.Min(t, lands) * 3f));
        j.Roll = Mix(-0.5f * side * struck, MathF.PI * side, over);
        j.Pitch = Mix(Mix(j.Pitch, -0.4f, struck), 0f, over);
        // Its wings stopped but for a beat now and then; flat on the ground once it is down, a last buzz or two in them.
        float fit = t > lands ? MathF.Exp(-since * 1.6f) * Seg(MathF.Sin(since * 7.5f + id), 0.55f, 0.8f) : 0f;
        buzz = Mix(1f, 0.45f, struck);
        j.Beat = 0.75f * (1f - Ease(Seg(t, 0.04f, lands))) * Seg(MathF.Sin(t * 31f + id), -0.2f, 0.2f) + 0.4f * fit;
        j.Flat = Ease(Seg(t, lands - 0.12f, lands + 0.15f));
        j.Lift = Mix(0.3f * struck, 0f, over);
        j.Sweep = Mix(0.3f * struck, 0.1f, down);
        // Its legs curling up over it, twitching.
        float twitch = t > lands ? 0.12f * MathF.Exp(-since * 2.2f) * MathF.Sin(since * 31f + id) : 0f;
        j.Tuck = Mix(0.35f * struck, 1f, Ease(Seg(t, lands - 0.1f, lands + 0.9f))) + twitch;
        j.Trail = 0f;
        j.Reach = 0f;
        j.Spread = Mix(0.3f * struck, -0.1f, down);
        // Its abdomen, which hangs well down as it is modelled, laid back so that it does not stand straight up over it.
        j.Curl = Mix(0.3f * struck, -0.35f, Ease(Seg(t, DropAfter, lands + 0.5f))) + twitch;
        j.Tip = Mix(0.2f * struck, -0.1f, Ease(Seg(t, DropAfter, lands + 0.5f)));
        j.Swing = c.Straight * Mix(0.4f, 0.7f, r1);
        j.HeadPitch = Mix(-0.3f * struck, 0.3f, down);
        j.HeadYaw = 0.3f * side * down;
        j.HeadRoll = 0.2f * side * down;
    }

    /// <summary>
    /// Looking at a rig (--lab=bend): the hoverer's joints put through their range in turn with its wings held
    /// still, so a badly placed one shows. Its head down, up and round; its abdomen curled under and back, swung
    /// aside, the end of it curled; its wings raised and lowered, swept back, laid level; its legs trailed, drawn
    /// up, the fore ones reaching, all spread; and its body tipped and rolled.
    /// </summary>
    private static void ExerciseHoverer(Hoverer c, float time, ref HovererPose j)
    {
        float t = time % 14f;
        static float Hump(float t, float from, float to) => t <= from || t >= to ? 0f : 0.5f - 0.5f * MathF.Cos(MathF.Tau * (t - from) / (to - from));
        float head = Hump(t, 0f, 2f), curl = Hump(t, 2f, 4f), swing = Hump(t, 4f, 5.5f), wing = Hump(t, 5.5f, 7.5f), sweep = Hump(t, 7.5f, 8.5f), flat = Hump(t, 8.5f, 9.5f);
        float trail = Hump(t, 9.5f, 10.5f), tuck = Hump(t, 10.5f, 11.5f), reach = Hump(t, 11.5f, 12.5f), body = Hump(t, 12.5f, 14f);
        j = default;
        j.HeadPitch = 0.6f * head * MathF.Sin(MathF.Tau * t / 2f);
        j.HeadYaw = 0.6f * head * MathF.Sin(MathF.Tau * t);
        j.HeadRoll = 0.5f * head * MathF.Sin(MathF.Tau * t / 2f);
        j.Curl = 1.1f * curl * MathF.Sin(MathF.Tau * (t - 2f) / 2f) + 0.3f * curl;
        j.Tip = 0.7f * curl;
        j.Swing = c.Straight * swing;
        j.Lift = 0.7f * wing * MathF.Sin(MathF.Tau * (t - 5.5f));
        j.Sweep = 0.6f * sweep;
        j.Flat = flat;
        j.Trail = trail;
        j.Tuck = tuck;
        j.Reach = reach;
        j.Spread = 0.4f * reach;
        j.Pitch = 0.6f * body * MathF.Sin(MathF.Tau * (t - 12.5f) / 1.5f);
        j.Roll = 0.6f * body * MathF.Cos(MathF.Tau * (t - 12.5f) / 1.5f) * body;
    }

    // ---- Drawing it ---------------------------------------------------------------------------------------

    /// <summary>For scripted tests: the hoverers drawn on their bones in the last frame, and the bones they have.</summary>
    public int Hoverers { get; private set; }
    public int HovererBones { get; private set; }

    private int _hoverersNow, _hovererBonesNow;
    private long _hovererBeats, _hovererFlights, _hovererStabs, _hovererFalls, _hovererDown;

    /// <summary>
    /// For scripted tests: <c>hoverer_rigs</c> (the hoverer rigs read), <c>hoverers</c> and <c>hoverer_bones</c>
    /// (those drawn on their bones in the last frame, and their bones), <c>hoverer_beats</c> (the wing beats begun),
    /// <c>hoverer_flights</c> (the frames one was drawn flying along), <c>hoverer_stabs</c> (winding up or landing a
    /// blow), <c>hoverer_falls</c> (dying) and <c>hoverer_down</c> (dead, on the ground).
    /// </summary>
    public string DescribeHoverers() =>
        $"hoverer_rigs={Sculpted.HovererCount} hoverers={Hoverers} hoverer_bones={HovererBones} hoverer_beats={_hovererBeats} " +
        $"hoverer_flights={_hovererFlights} hoverer_stabs={_hovererStabs} hoverer_falls={_hovererFalls} hoverer_down={_hovererDown}";

    /// <summary>A frame begins: the hoverers counted in the last one are those drawn.</summary>
    private void BeginHoverers()
    {
        (Hoverers, HovererBones) = (_hoverersNow, _hovererBonesNow);
        _hoverersNow = _hovererBonesNow = 0;
    }

    private void AddHoverer(Rig rig, Hoverer c, Level level, Vector3 pos, float yaw, Color team, in Motion m, float time, int id)
    {
        if (!_puppets.TryGetValue(id, out var puppet)) _puppets[id] = puppet = new Puppet { Frame = -10, WingPhase = Chance(id, 11) * MathF.Tau };
        bool fresh = puppet.Frame != _frameNo - 1 || puppet.Rig != rig, again = puppet.Frame == _frameNo;
        var want = default(HovererPose);
        var feel = Feel.Alive;
        // In the air nothing stops it dead: it overshoots the place it darts to and comes back; what hangs from it swings.
        (feel.Root, feel.RootDamp, feel.Body, feel.BodyDamp, feel.Arms, feel.ArmsDamp, feel.Head, feel.HeadDamp) = (15f, 0.62f, 16f, 0.6f, 11f, 0.4f, 20f, 0.7f);
        AimHoverer(c, in m, time, id, ref want, ref feel, out float buzz);
        if (fresh)
        {
            // Not drawn last frame (new, or back in view): it takes up its pose as it is.
            puppet.Hoverer = want;
            puppet.HovererVel = default;
            puppet.Rig = rig;
        }
        else if (!again) Follow(puppet, ref want, in feel, _delta);
        puppet.Frame = _frameNo;
        if (!again)
        {
            puppet.WingPhase = Mathf.PosMod(puppet.WingPhase + _delta * MathF.Tau * Buzz * buzz, MathF.Tau);
            // A beat begun: the stroke turning down, while they beat wide enough to see.
            bool downstroke = MathF.Sin(puppet.WingPhase) < 0f;
            if (downstroke && !puppet.WingDown && puppet.Hoverer.Beat > 0.05f) _hovererBeats++;
            puppet.WingDown = downstroke;
            _hoverersNow++;
            _hovererBonesNow += c.Kind.Length;
            if (m.Death != null)
            {
                _hovererFalls++;
                if (puppet.Hoverer.Y < 0.5f * (c.OnBack - c.Height)) _hovererDown++;
            }
            else if (m.Fight > 0.5f && (m.Since < 0.3f || (m.Until > 0f && m.Until < 0.3f))) _hovererStabs++;
            else if (m.Stride > 0.5f && m.Speed > 0.05f) _hovererFlights++;
        }
        // Diving out of harm's way, one in the air rolls right over as it goes.
        float spin = m.Death == null && m.Tumble > 0f ? MathF.Tau * Ease(Math.Clamp(m.Tumble, 0f, 1f)) * FallsTo(id) : 0f;
        PlaceHoverer(rig, c, level, pos, yaw, team, in puppet.Hoverer, puppet.WingPhase, time, id, spin);
    }

    /// <summary>
    /// Writes the parts of hoverer <paramref name="rig"/> in pose <paramref name="j"/> hanging over
    /// <paramref name="pos"/> facing <paramref name="yaw"/>, its wings <paramref name="wingPhase"/> (radians) through
    /// their beat, rolled <paramref name="spin"/> more.
    /// </summary>
    private void PlaceHoverer(Rig rig, Hoverer c, Level level, Vector3 pos, float yaw, Color team, in HovererPose j, float wingPhase, float time, int id, float spin)
    {
        var root = M3.Heading(yaw + j.Yaw);
        int parts = c.Kind.Length;
        Span<M3> turn = stackalloc M3[parts];
        Span<Vector3> joint = stackalloc Vector3[parts];
        var body = M3.Identity;
        body.TurnX(j.Pitch);
        body.TurnZ(j.Roll + spin);
        turn[0] = body;
        // Never under the ground: at the lowest it lies on it.
        joint[0] = c.Joint[0] + new Vector3(j.X, Math.Max(j.Y, c.OnBack - c.Height), j.Z);
        if (c.Abdomen >= 0)
        {
            int p = c.Abdomen;
            var t = body;
            t.TurnY(j.Swing);
            t.TurnX(-j.Curl);
            turn[p] = t;
            joint[p] = joint[0] + body.Of(c.Joint[p] - c.Joint[0]);
            if (c.Sting >= 0)
            {
                int e = c.Sting;
                var end = t;
                end.TurnX(-j.Tip);
                turn[e] = end;
                joint[e] = joint[p] + t.Of(c.Joint[e] - c.Joint[p]);
            }
        }
        if (c.Head >= 0)
        {
            int p = c.Head;
            var t = body;
            t.TurnY(j.HeadYaw);
            t.TurnX(j.HeadPitch);
            t.TurnZ(j.HeadRoll);
            turn[p] = t;
            joint[p] = joint[0] + body.Of(c.Joint[p] - c.Joint[0]);
        }
        // Each wing about the line it grows from the back along: up and down from where it is held.
        for (int k = 0; k < c.Wing.Length; k++)
        {
            int p = c.Wing[k];
            float side = c.WingSide[k];
            float angle = j.Lift - j.Flat * (c.WingRise[k] - 0.1f) + j.Beat * WingStroke * MathF.Sin(wingPhase - c.WingLag[k]);
            var t = body;
            t.TurnY(side * (c.WingBack[k] + j.Sweep));
            t.TurnZ(side * angle);
            t.TurnY(-side * c.WingBack[k]);
            turn[p] = t;
            joint[p] = joint[0] + body.Of(c.Joint[p] - c.Joint[0]);
        }
        // Each leg hanging, swinging in its own time: back as it trails, the fore ones forward as they reach, and drawn up
        // towards the middle of it, the fore ones' shins folded back and the hind ones' forward.
        float tuck = Math.Clamp(j.Tuck, 0f, 1.2f), loose = 1f - Math.Min(1f, tuck);
        for (int k = 0; k < c.Leg.Length; k++)
        {
            int p = c.Leg[k], shin = c.Shin[k];
            float side = c.LegSide[k], along = c.LegAlong[k], fore = Math.Max(0f, -along), hind = Math.Max(0f, along);
            float swing = 0.07f * MathF.Sin(time * 3.1f + id + k * 1.9f) * loose;
            var t = body;
            t.TurnX(j.Trail * (0.75f + 0.25f * hind) - j.Reach * (0.3f + 0.9f * fore) - 0.5f * tuck * along + swing);
            t.TurnZ(side * (j.Spread - 0.3f * tuck));
            turn[p] = t;
            joint[p] = joint[0] + body.Of(c.Joint[p] - c.Joint[0]);
            if (shin < 0) continue;
            var lower = t;
            lower.TurnX(0.5f * j.Trail - 0.5f * j.Reach * fore + 2f * tuck * (along < -0.25f ? -1f : 1f) + 1.5f * swing);
            turn[shin] = lower;
            joint[shin] = joint[p] + t.Of(c.Joint[shin] - c.Joint[p]);
        }
        // Each part about its joint, and, for its skin, how it is turned from the part above it.
        bool tinted = Splay > 0f || Bend;
        for (int p = 0; p < parts; p++)
        {
            var m = root.Times(turn[p]);
            var o = pos + root.Of(joint[p]);
            if (_gore.Any) _stain = StainOf(c.Kind[p] == HovererBone.Head, c.Kind[p] >= HovererBone.Wing, in _gore, _goreOf, p);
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
                WriteSkinned(level.Parts[p], in m, o, tinted ? HovererTint(c, p) : team, q, tinted);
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

    /// <summary>The colours of scripts/rig-hoverer.py's map: the body white, the abdomen grey and its end darker, the head pink, the wings orange and yellow in turn, each leg blue or green and paler below its knee.</summary>
    private static Color HovererTint(Hoverer c, int part)
    {
        switch (c.Kind[part])
        {
            case HovererBone.Body: return new Color(1f, 1f, 1f);
            case HovererBone.Abdomen: return new Color(0.62f, 0.62f, 0.66f);
            case HovererBone.Sting: return new Color(0.4f, 0.4f, 0.46f);
            case HovererBone.Head: return new Color(1f, 0.55f, 0.8f);
        }
        int nth = 0;
        var kind = c.Kind[part] == HovererBone.Lower ? HovererBone.Upper : c.Kind[part];
        for (int p = 0; p < part; p++)
            if (c.Kind[p] == kind) nth++;
        if (c.Kind[part] == HovererBone.Lower) nth--;
        bool even = (nth & 1) == 0;
        if (kind == HovererBone.Wing) return even ? new Color(1f, 0.6f, 0.15f) : new Color(1f, 0.87f, 0.28f);
        if (c.Kind[part] == HovererBone.Upper) return even ? new Color(0.2f, 0.35f, 1f) : new Color(0.15f, 0.65f, 0.15f);
        return even ? new Color(0.35f, 0.82f, 1f) : new Color(0.75f, 0.94f, 0.35f);
    }
}
