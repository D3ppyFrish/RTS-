using System;
using System.Runtime.InteropServices;
using Godot;

namespace Rts.Game.Detail;

// On fire. One that catches fire starts back from it with its arms flung up, looking down at itself. On its feet with
// nothing else to do it beats at the flames with its bare hands, on its chest, its shoulder, its side, its thigh and the
// back of its head, bending to each, and stamps; what it has in its hands it swings about. Running it throws its head back
// and flails. In a fight it fights on, wincing. As the last of it goes out it bends over and coughs, smoking. One that
// burns to death gropes on ahead of itself, goes down on its face and rolls and kicks there until it lies still, its limbs
// drawn up by the heat. Beasts buck and throw their heads with their riders beating at them, and those on many legs
// thrash. What is alight and for how long is UnitRenderer.Burns.cs's, the flames CombatRenderer.Burns.cs's.
public partial class DetailedUnits
{
    /// <summary>
    /// How a unit burns: how hard (<paramref name="Fire"/>, 0..1), the seconds since it caught and since the fire went out
    /// (long, for one still alight), how much it smokes (0..1), and whether water put it out. For the
    /// <paramref name="Dead"/>, <paramref name="Dying"/> is how far (0..1) it is through its last steps.
    /// </summary>
    public readonly record struct Burn(float Fire, float Since, float Out, float Smoke, bool Doused = false, float Dying = 0f, bool Dead = false)
    {
        public bool Any => Fire > 0f || Smoke > 0f;
    }

    /// <summary>How long (seconds) one that catches fire is thrown by it, and one that has put it out coughs after.</summary>
    private const float CatchSeconds = 0.5f, CoughSeconds = 1.5f;

    /// <summary>For scripted tests: slaps at flames so far, and those that kicked about as they burnt to death.</summary>
    private int _pats;
    public string DescribeBurns() => $"flames_beaten={_pats}";

    /// <summary>One slap at the flames: how far through it is (0..1..0: the hand on it at 1), which one, and at what (0 chest, 1 the other shoulder, 2 its side, 3 its thigh, 4 the back of its head).</summary>
    private static (float Near, int N, int At) Pat(int id, float time)
    {
        float every = 0.27f + 0.07f * Chance(id, 62), at = time / every + 9f * Chance(id, 63);
        int n = (int)at;
        float u = at - n;
        int place = (int)(Chance(id, 64 + n * 3) * 6f);
        return (Ease(Seg(u, 0.02f, 0.4f)) * (1f - Ease(Seg(u, 0.52f, 0.95f))), n, place == 5 ? 0 : place);
    }

    /// <summary>The hand of <paramref name="sk"/> (0 or 1) that makes slap <paramref name="n"/>, -1 for one with both full.</summary>
    private static int PatHand(Skel sk, int n)
    {
        int hand = n & 1;
        for (int k = 0; k < 2; k++, hand = 1 - hand)
            if (sk.HasArm[hand] && sk.Item[hand] == Held.Nothing) return hand;
        return -1;
    }

    /// <summary>How free one that burns is to see to that: not in a fight, at work, or running for its life already.</summary>
    private static float FreeToPat(in Motion m) =>
        m.Death != null || m.Down != null || m.Climb.Grip > 0f || m.Tumble > 0f || m.Swim > 0.2f || m.Jelly.Held ? 0f : 1f - Math.Clamp(m.Fight + m.Hold0 + m.Hold1 + m.Flourish + 0.5f * m.Fright.Panic + m.Bound, 0f, 1f);

    /// <summary>The pose of a person on fire, over what it is doing (see the top of this file).</summary>
    private static void BurnSkel(Rig rig, Skel sk, in Motion m, float time, int id, ref Pose j, ref Pose g, ref Feel feel)
    {
        var burn = m.Burn;
        float f = burn.Fire, s = Math.Clamp(m.Stride, 0f, 1f), leg = sk.LegLength, size = rig.Size;
        float wave = MathF.Sin(time * 14f + id * 1.7f), wave2 = MathF.Sin(time * 11.7f + id * 2.9f + 1.3f), shiver = MathF.Sin(time * 37f + id);
        // A shield on its free arm is held edge on or before it, never flat like a tray.
        bool shield = sk.Shield >= 0 && sk.Shield != sk.Weapon;
        ArmAt Free(in ArmAt open, in ArmAt shielded) => shield ? shielded : open;
        if (burn.Dead)
        {
            // Its last steps: blind, its arms out before it, its head back; then its knees give and they sink.
            float d = burn.Dying, up = f * Ease(Seg(burn.Since - 1f, 0f, 0.14f)), give = Ease(Seg(d, 0.62f, 1f));
            float reel = MathF.Sin(time * 5.3f + id);
            j.Lean = Mix(j.Lean, Mix(-0.1f, 0.34f, give) + 0.05f * wave, up);
            j.HipLean = Mix(j.HipLean, 0.06f, up);
            j.Nod = Mix(j.Nod, Mix(-0.5f, 0.1f, give) + 0.06f * wave2, up);
            j.Turn = Mix(j.Turn, 0.3f * reel, up);
            j.Twist = Mix(j.Twist, 0.3f * reel, up);
            j.Roll += 0.14f * reel * up;
            j.X += 0.05f * size * reel * up;
            j.Y -= (0.05f + 0.3f * give) * leg * up;
            Limbs(ref j, Free(ArmAt.Between(new ArmAt(-1.75f + 0.3f * wave, 0.45f, 0f, 0.93f), new ArmAt(-0.8f, 0.4f, 0f, 0.8f), give), new ArmAt(-1.5f + 0.25f * wave, 0.6f, 0.1f, 0.85f, -1.7f, 0.6f)),
                ArmAt.Between(new ArmAt(-1.9f + 0.3f * wave2, 0.55f, 0.05f, 0.92f, -2.3f + 0.4f * wave2), new ArmAt(-0.7f, 0.5f, 0.1f, 0.82f, -0.9f), give), up);
            (feel.Body, feel.Arms, feel.Head) = (Math.Max(feel.Body, 20f), Math.Max(feel.Arms, 24f), Math.Max(feel.Head, 17f));
            return;
        }
        float free = FreeToPat(in m), busy = 1f - free;
        if (f > 0f)
        {
            // Whatever it is at, it cannot keep still.
            float wince = Math.Max(0f, MathF.Sin(time * 5.1f + id * 1.3f)) * f * busy;
            j.Twist += (0.12f * wave * wince + 0.015f * shiver * f) * (0.5f + 0.5f * busy);
            j.Roll += 0.07f * wave2 * wince + 0.01f * shiver * f;
            j.Nod += 0.12f * wave * wince;
            j.Y -= 0.05f * leg * wince;
            float run = s * f * free, stand = (1f - s) * f * free;
            var (near, n, at) = Pat(id, time);
            int hand = PatHand(sk, n);
            float to = hand < 0 ? 0f : SideOf(hand), slap = hand < 0 ? 0f : near;
            if (run > 0f)
            {
                j.Lean = Mix(j.Lean, 0.16f * rig.Lean, run);
                j.Nod = Mix(j.Nod, -0.3f + 0.08f * wave2, run);
                j.Turn += 0.3f * MathF.Sin(time * 4.3f + id) * run;
                j.Twist += 0.2f * wave2 * run;
                j.Roll += 0.07f * wave * run;
                Limbs(ref j, Free(new ArmAt(-2.2f + 0.55f * wave, 0.6f + 0.25f * wave2, 0.1f, 0.88f), new ArmAt(-1.5f + 0.35f * wave, 0.7f, 0.1f, 0.85f, -1.8f, 0.6f)),
                    new ArmAt(-1.7f + 0.6f * wave2, 0.75f + 0.2f * wave, 0.15f, 0.9f, -2.1f + 0.7f * wave2, 0.2f), run);
                g.ArmA *= 1f - 0.8f * run;
                g.ArmB *= 1f - 0.8f * run;
            }
            if (stand > 0f)
            {
                // Bent to where it is hitting, the other shoulder thrown back; stamping from one foot to the other.
                float low = at == 3 ? 1f : 0f, high = at == 4 ? 1f : 0f, side = at == 2 ? 1f : 0f, over = at == 1 ? 1f : 0f;
                float stamp = MathF.Sin(time * 11.5f + id);
                j.Lean = Mix(j.Lean, 0.16f + (0.12f + 0.42f * low - 0.05f * high) * slap, stand);
                j.HipLean = Mix(j.HipLean, 0.05f + 0.12f * low * slap, stand);
                j.Nod = Mix(j.Nod, 0.22f + 0.12f * slap * (1f - high) + 0.25f * high * slap, stand);
                j.Turn = Mix(j.Turn, to * (0.35f * side + 0.2f * low - 0.5f * over) * slap + 0.15f * wave2, stand);
                j.Twist += (-to * (0.2f + 0.25f * over) * slap + 0.22f * MathF.Sin(time * 3.4f + id)) * stand;
                j.HipTwist += 0.25f * MathF.Sin(time * 3.4f + id + 0.6f) * stand;
                j.Roll += (-to * 0.12f * side * slap + 0.05f * stamp) * stand;
                j.X += 0.035f * size * stamp * stand;
                j.Y -= (0.05f + 0.1f * low * slap - 0.03f * MathF.Abs(stamp)) * leg * stand;
                j.FootAY += 0.26f * leg * Math.Max(0f, stamp) * stand;
                j.FootBY += 0.26f * leg * Math.Max(0f, -stamp) * stand;
                (j.FootAX, j.FootBX) = (j.FootAX + 0.08f * leg * stand, j.FootBX + 0.08f * leg * stand);
                // Between slaps the hands are out wide of the flames; a weapon is waved about at arm's length.
                Limbs(ref j, Free(new ArmAt(-1.15f + 0.25f * wave, 0.95f, 0.15f, 0.8f, float.NaN, 0f, 0.2f), new ArmAt(-1.3f + 0.3f * wave, 0.75f + 0.1f * wave2, 0.1f, 0.82f, -1.6f, 0.7f)),
                    new ArmAt(-1.0f + 0.35f * wave2, 1f + 0.1f * wave, 0.2f, 0.85f, -1.3f + 0.5f * wave2, 0.5f), stand);
            }
            // It catches: back from it, its arms up, off its feet for a moment and staring down at itself.
            float start = burn.Since < CatchSeconds ? Ease(Seg(burn.Since, 0f, 0.1f)) * (1f - Ease(Seg(burn.Since, 0.26f, CatchSeconds))) * (0.35f + 0.65f * free) * (m.Death == null ? 1f : 0f) : 0f;
            if (start > 0f)
            {
                j.Lean = Mix(j.Lean, -0.26f, start);
                j.HipLean = Mix(j.HipLean, -0.08f, start);
                j.Nod = Mix(j.Nod, 0.45f, start);
                j.Y += 0.12f * leg * start * (1f - s);
                j.Z -= 0.07f * size * start;
                j.FootAZ -= 0.22f * leg * start * (1f - s);
                Limbs(ref j, Free(new ArmAt(-1.6f, 1.15f, 0.4f, 0.85f), new ArmAt(-1.5f, 1f, 0.35f, 0.85f, -1.8f, 0.9f)), new ArmAt(-1.75f, 1.1f, 0.35f, 0.9f, -2.2f, 0.3f), start * (0.4f + 0.6f * free));
            }
            feel.Body = Mix(feel.Body, 24f, f * free);
            feel.Arms = Mix(feel.Arms, 27f, f * free);
            feel.Head = Mix(feel.Head, 19f, f * free);
            return;
        }
        // Out: bent over with a hand to its chest, its back heaving with the smoke, then up again.
        if (burn.Out >= CoughSeconds) return;
        float cough = Ease(Seg(burn.Out, 0.05f, 0.3f)) * (1f - Ease(Seg(burn.Out, 1.05f, CoughSeconds))) * free * (1f - s);
        if (cough <= 0f) return;
        float hack = MathF.Pow(Math.Max(0f, MathF.Sin(burn.Out * 11f)), 3f);
        j.Lean = Mix(j.Lean, 0.5f + 0.16f * hack, cough);
        j.HipLean = Mix(j.HipLean, 0.14f, cough);
        j.Nod = Mix(j.Nod, 0.2f + 0.2f * hack, cough);
        j.Y -= (0.1f + 0.04f * hack) * leg * cough;
        (j.FootAX, j.FootBX) = (j.FootAX + 0.07f * leg * cough, j.FootBX + 0.07f * leg * cough);
        Limbs(ref j, Free(new ArmAt(-1.0f, -0.05f, -0.35f, 0.55f, float.NaN, 0f, 0.2f), new ArmAt(-0.5f, 0.2f, -0.1f, 0.8f, -0.9f)), new ArmAt(-0.35f, 0.25f, 0f, 0.86f, -0.5f), cough);
        feel.Body = Math.Max(feel.Body, 18f);
    }

    /// <summary>
    /// Brings the bare hands of the unit about to be placed onto the flames on it (<see cref="Pat"/>): the palm on its
    /// chest, its other shoulder, its side, its thigh or the back of its head.
    /// </summary>
    private void PatFlames(Skel sk, in Motion m, Vector3 pos, float time, int id, bool again)
    {
        float s = Math.Clamp(m.Stride, 0f, 1f), much = m.Burn.Fire * FreeToPat(in m) * (1f - 0.35f * s) * Ease(Seg(m.Burn.Since, 0.3f, 0.6f));
        if (much <= 0.01f) return;
        var (near, n, at) = Pat(id, time);
        int hand = PatHand(sk, n);
        if (hand < 0) return;
        if (!again && near > 0.5f && Pat(id, time - _delta) is var (was, wasN, _) && (was <= 0.5f && wasN == n || wasN != n)) _pats++;
        // Running, only what it can reach without bending.
        if (s > 0.5f && at == 3) at = 0;
        float h = sk.Height, x = SideOf(hand), wide = MathF.Abs(sk.Arm[hand].Root.X), top = sk.Arm[hand].Root.Y, front = sk.BellyZ + 0.025f * h;
        var place = at switch
        {
            1 => new Vector3(-0.75f * x * wide, top - 0.01f * h, 0.7f * front),
            2 => new Vector3(1.0f * x * wide, sk.Waist.Y + 0.03f * h, 0.45f * front),
            3 => new Vector3(0.6f * x * wide, sk.Waist.Y - 0.13f * h, front + 0.03f * h),
            4 => new Vector3(0.45f * x * wide, top + 0.13f * h, 0.2f * front),
            _ => new Vector3(0.1f * x * wide, Mix(sk.Waist.Y, top, 0.62f), front),
        };
        if (hand == 0) (_held.At0, _held.Hold0, _onChest.At0) = (pos, near * much, place);
        else (_held.At1, _held.Hold1, _onChest.At1) = (pos, near * much, place);
        (_onChest.Share0, _onChest.Share1) = (1f, 1f);
    }

    /// <summary>
    /// One that burns where it has fallen (<see cref="Burn.Dead"/>), over how it lies: it rolls and kicks for a while, less
    /// and less, and then the heat draws its arms and knees up.
    /// </summary>
    private static void PyreSkel(Skel sk, in Burn burn, in Death death, float time, int id, ref Pose j)
    {
        float t = death.Seconds - StaggerSeconds - FallSeconds;
        if (t <= -0.1f) return;
        float w = burn.Dying >= 1f && burn.Fire > 0f ? Ease(Seg(t, -0.05f, 0.15f)) * (1f - Ease(Seg(t, 0.7f, 1.9f))) : 0f;
        if (w > 0f)
        {
            float kick = MathF.Sin(time * 12f + id), kick2 = MathF.Sin(time * 9.5f + id * 1.9f), rock = MathF.Sin(time * 6.1f + id);
            j.LegA += 0.4f * kick * w;
            j.LegB -= 0.4f * kick * w;
            j.KneeA = Mix(j.KneeA, 0.7f + 0.5f * kick2, w);
            j.KneeB = Mix(j.KneeB, 0.7f - 0.5f * kick2, w);
            j.Roll += 0.3f * rock * w;
            j.Twist += 0.3f * kick2 * w;
            j.Lean += (0.14f + 0.12f * kick) * w;
            j.Nod += 0.25f * kick2 * w;
            j.ArmA += 0.7f * kick2 * w;
            j.ArmB -= 0.7f * kick * w;
            j.ReachA = Mix(j.ReachA, 0.65f + 0.2f * kick, w);
            j.ReachB = Mix(j.ReachB, 0.65f - 0.2f * kick2, w);
        }
        float drawn = Ease(Seg(t, 1.2f, 3.4f));
        if (drawn <= 0f) return;
        j.ReachA = Mix(j.ReachA, 0.5f, drawn);
        j.ReachB = Mix(j.ReachB, 0.55f, drawn);
        j.KneeA = Mix(j.KneeA, 0.75f, drawn);
        j.KneeB = Mix(j.KneeB, 0.5f + 0.3f * Chance(id, 65), drawn);
        j.Lean += 0.08f * drawn;
    }

    /// <summary>A beast on fire, with its rider: it bucks, up in front and then kicking out behind, throws its head and lashes its tail; its rider beats at the flames.</summary>
    private static void BurnBeast(Rig rig, Beast b, in Motion m, float time, int id, ref BeastPose j, ref Feel feel)
    {
        float f = m.Burn.Fire * (1f - 0.75f * m.Fight), s = Math.Clamp(m.Stride, 0f, 1f), leg = b.LegLength, size = rig.Size;
        if (f <= 0f) return;
        var feet = MemoryMarshal.CreateSpan(ref j.FootX0, 12);
        float toss = MathF.Sin(time * 11f + id * 1.3f), toss2 = MathF.Sin(time * 7.7f + id), still = f * (1f - s);
        j.NeckPitch += (-0.16f + 0.26f * toss) * f;
        j.HeadPitch += 0.22f * toss2 * f;
        j.NeckYaw += 0.3f * toss2 * f;
        j.HeadYaw += 0.3f * toss * f;
        j.TailYaw += 0.8f * MathF.Sin(time * 13f + id) * f;
        j.TailPitch += 0.4f * f;
        j.Bend += 0.16f * toss2 * f;
        j.Roll += 0.05f * toss * f;
        // Bucking where it stands: up in front, over, and both hind legs thrown out behind it.
        float u = Mathf.PosMod(time * 1.25f + Chance(id, 66), 1f);
        float up = Bump(Seg(u, 0f, 0.42f)) * still, kick = Bump(Seg(u, 0.46f, 0.92f)) * still;
        if (b.TwoLegged)
        {
            j.Y += 0.1f * leg * MathF.Abs(toss) * still;
            j.Pitch += 0.18f * toss2 * still;
        }
        else
        {
            j.Pitch += -0.42f * up + 0.34f * kick;
            j.Y += 0.07f * size * (up + kick);
            for (int k = 0; k < 2; k++)
            {
                feet[3 * k + 1] += 0.7f * leg * up;
                feet[3 * k + 2] += 0.3f * leg * up;
                feet[3 * k + 7] += 0.75f * leg * kick;
                feet[3 * k + 8] -= 0.65f * leg * kick;
            }
        }
        if (b.Rider >= 0)
        {
            j.RiderPitch += 0.3f * up - 0.25f * kick + 0.12f * toss * f;
            j.RiderRoll += 0.16f * toss2 * f;
            j.RiderYaw += 0.3f * toss * f;
            j.RiderHeadPitch += 0.25f * f;
            j.RiderHeadYaw += 0.4f * toss2 * f;
        }
        (feel.Root, feel.Body) = (Math.Max(feel.Root, 28f), Math.Max(feel.Body, 23f));
    }

    /// <summary>
    /// Where the frame of a machine drawn as <paramref name="model"/> is, so that it burns from end to end: standing at
    /// <paramref name="at"/>, turned by <paramref name="yaw"/>, <paramref name="tall"/> metres high. Null for anything else.
    /// </summary>
    public Tie? Hull(string model, int id, Vector3 at, float yaw, float tall)
    {
        if (RigOf(model)?.Machine is not { } c) return null;
        float front = c.FrontAxle > c.BackAxle ? c.FrontAxle : 0.4f * tall, back = c.FrontAxle > c.BackAxle ? c.BackAxle : -0.4f * tall;
        float wide = c.Track > 0f ? c.Track : 0.3f * tall;
        Vector3 ahead = new(MathF.Sin(yaw), 0f, MathF.Cos(yaw)), aside = new(ahead.Z, 0f, -ahead.X), axle = Vector3.Up * (0.2f * tall), deck = Vector3.Up * (0.5f * tall);
        Vector3 fore = at + ahead * front, hind = at + ahead * back;
        return new Tie(id, default, fore - aside * wide, fore - aside * wide + axle, fore + aside * wide, fore + aside * wide + axle, hind + deck, (fore + hind) * 0.5f + deck, fore + deck,
            (fore + hind) * 0.5f + deck - aside * wide, (fore + hind) * 0.5f + deck + aside * wide, fore + ahead * (0.1f * tall) + deck * 1.5f, ahead, aside, wide, 0.4f * tall, tall, true)
        {
            Foot2 = hind - aside * wide, Knee2 = hind - aside * wide + axle, Foot3 = hind + aside * wide, Knee3 = hind + aside * wide + axle,
        };
    }

    /// <summary>One on many legs on fire: rocking and jerking round on the spot, up on its legs and down again.</summary>
    private static void BurnCrawler(Rig rig, in Motion m, float leg, float time, int id, ref CrawlerPose j)
    {
        float f = m.Burn.Fire * (1f - 0.6f * m.Fight);
        if (f <= 0f) return;
        float jerk = MathF.Sin(time * 13f + id * 1.3f), jerk2 = MathF.Sin(time * 8.3f + id);
        j.Y += 0.2f * leg * jerk * f;
        j.Roll += 0.2f * jerk2 * f;
        j.Pitch += 0.14f * jerk * f;
        j.Sway += 0.35f * jerk2 * f;
        j.Yaw += 0.3f * MathF.Sin(time * 4.1f + id) * f;
        j.HeadYaw += 0.4f * jerk * f;
        j.HeadPitch += 0.2f * jerk2 * f;
        j.AbdomenPitch += (0.2f + 0.3f * jerk) * f;
        j.AbdomenYaw += 0.3f * jerk2 * f;
        j.Spread += 0.35f * f;
        j.ClawLiftL += (0.5f + 0.4f * jerk) * f;
        j.ClawLiftR += (0.5f - 0.4f * jerk) * f;
    }
}
