using System;
using System.Runtime.InteropServices;
using Godot;

namespace Rts.Game.Detail;

// What ails a unit, in its body. Knocked off balance (a dwarf's hammer, a relic's quake, the blow that sets up a combo) it
// is thrown back a step, sways about over feet that go out one after the other to catch it, its head rolling and its
// weapon trailing, and shakes itself clear at the end. Winded after a forced march it stands bent over with a hand on its
// knee, its whole back heaving, and walks as if through mud. Sick with poison or the plague it goes about stooped, and
// every few seconds a fit of coughing doubles it up, its hand to its mouth. One with cold blood in the cold hunches its
// shoulders, hugs itself and shivers. Blinded by a pall of darkness it gropes about before it with its free hand, its face
// turned to every sound, in short careful steps. Beasts and those on many legs do as much of it as they can. What each is
// at is UnitRenderer.Ails.cs's say, the breath and what is coughed up CombatRenderer.Ails.cs's.
public partial class DetailedUnits
{
    /// <summary>
    /// What ails a unit: knocked off balance (the seconds since, 0 for not; the seconds until it is steady again; and
    /// which way it was knocked in its own frame), and how winded, sick, cold and blinded it is (0..1 each).
    /// </summary>
    public record struct Ail(float Reel, float Left, float WayX, float WayZ, float Winded, float Sick, float Cold, float Blind)
    {
        public readonly bool Any => Reel > 0f || Winded + Sick + Cold + Blind > 0f;
    }

    /// <summary>Whether <paramref name="model"/> has the bones to show what ails it: a person on its feet, a beast, one on many legs.</summary>
    public bool Ails(string model) => RigOf(model) is { } rig && (rig.Beast != null || rig.Crawler != null || !rig.Fours && rig.Skel is { HasLegs: true });

    /// <summary>How long (seconds) one takes to be steady again: the last of being off balance.</summary>
    public const float SteadySeconds = 0.3f;
    /// <summary>Breaths a second of one that is winded, and how many seconds a fit of coughing lasts.</summary>
    private const float BreathsPerSecond = 1.35f, FitSeconds = 1.15f;

    /// <summary>How far out (-1) or in (1) the breath of a winded unit is at <paramref name="time"/>: in quickly, out slowly.</summary>
    private static float Breath(float time, int id)
    {
        float u = Mathf.PosMod(time * BreathsPerSecond + Chance(id, 41), 1f);
        return u < 0.4f ? Mix(-1f, 1f, Ease(u / 0.4f)) : Mix(1f, -1f, Ease((u - 0.4f) / 0.6f));
    }

    /// <summary>Whether a winded unit began to breathe out between <paramref name="was"/> and <paramref name="time"/>.</summary>
    public static bool BreathesOut(float was, float time, int id)
    {
        float a = was * BreathsPerSecond + Chance(id, 41) - 0.4f, b = time * BreathsPerSecond + Chance(id, 41) - 0.4f;
        return MathF.Floor(b) > MathF.Floor(a);
    }

    /// <summary>How far into a fit of coughing a sick unit is (0..1; 0 for none), and how hard it is coughing just now (0..1).</summary>
    public static (float Fit, float Hack) Coughing(float time, int id)
    {
        float every = 3.4f + 2.2f * Chance(id, 42), into = Mathf.PosMod(time + Chance(id, 43) * every, every);
        if (into >= FitSeconds) return (0f, 0f);
        float fit = Ease(Seg(into, 0f, 0.16f)) * (1f - Ease(Seg(into, 0.8f, FitSeconds)));
        // Three coughs, the first the hardest.
        float hack = Bump(Seg(into, 0.12f, 0.36f)) + 0.8f * Bump(Seg(into, 0.38f, 0.6f)) + 0.65f * Bump(Seg(into, 0.62f, 0.86f));
        return (fit, Math.Min(1f, hack));
    }

    /// <summary>How far to its side and forward one off balance sways, and how far its head hangs after it (each -1..1), <paramref name="t"/> seconds after it was knocked.</summary>
    private static (float Side, float Fore, float HeadSide, float HeadFore) Swaying(float t, int id)
    {
        // Round and round over its feet, the way it goes its own, a little uneven.
        float dir = Chance(id, 44) < 0.5f ? -1f : 1f, a = dir * (t * 6.4f + 0.5f * MathF.Sin(t * 3.1f + id)) + MathF.Tau * Chance(id, 45);
        float head = a - dir * 0.95f;
        return (MathF.Sin(a), MathF.Cos(a), MathF.Sin(head), MathF.Cos(head));
    }

    /// <summary>How far one off balance is thrown back by the knock (0..1), and how far it is swaying (0..1).</summary>
    private static (float Thrown, float Loose) Reeling(in Ail ail)
    {
        float t = ail.Reel, l = ail.Left;
        float thrown = Ease(Seg(t, 0f, 0.09f)) * (1f - Ease(Seg(t, 0.2f, 0.46f)));
        float loose = Ease(Seg(t, 0.08f, 0.34f)) * Ease(Seg(l, 0.05f, SteadySeconds));
        return (thrown, loose);
    }

    /// <summary>What ails a person, over what it is doing (see the top of this file).</summary>
    private static void AilSkel(Rig rig, Skel sk, in Motion m, float time, int id, float still, ref Pose j, ref Pose g, ref Feel feel)
    {
        var ail = m.Ail;
        float leg = sk.LegLength, size = rig.Size;
        // (With its hands full of a blow, a shield or a load it goes on with that.)
        float hands = Math.Clamp(1f - m.Fight - m.Guard - m.Hold0 - m.Hold1, 0f, 1f);
        bool shieldFree = sk.Shield >= 0 && sk.Shield != sk.Weapon;
        if (ail.Winded > 0f)
        {
            float w = ail.Winded, breath = Breath(time, id), rest = w * still * hands, go = w * (1f - still);
            // Its back going up and down with every breath, at a stand bent right over its knees.
            j.Lean += (0.46f * hands + 0.1f - 0.11f * breath) * rest + (0.2f - 0.06f * breath) * go;
            j.HipLean += 0.18f * rest;
            j.Y -= (0.09f - 0.018f * breath) * leg * rest;
            j.Nod += (0.02f - 0.2f * breath) * w + 0.14f * go;
            j.FootAX += SideOf(0) * 0.09f * leg * rest;
            j.FootBX += SideOf(1) * 0.09f * leg * rest;
            // A hand on its knee, the other leaning on what it holds.
            Limbs(ref j, shieldFree ? new ArmAt(-0.15f, 0.2f, 0f, 0.94f) : new ArmAt(-0.62f + 0.03f * breath, 0.16f, -0.05f, 0.78f, float.NaN, 0f, 0.35f),
                new ArmAt(-0.55f + 0.03f * breath, 0.24f, 0f, 0.82f, -0.35f, 0f, 0.3f), 0.92f * rest);
            // Dragging itself along: its arms hanging, its feet hardly off the ground.
            Limbs(ref j, new ArmAt(-0.12f, 0.1f, 0f, 0.96f), new ArmAt(-0.16f, 0.14f, 0f, 0.94f, -0.5f), 0.6f * go * hands);
            g.FootAY *= 1f - 0.45f * go;
            g.FootBY *= 1f - 0.45f * go;
            g.ArmA *= 1f - 0.4f * go;
            j.Roll += 0.07f * MathF.Sin(time * 2.3f + id) * go;
        }
        if (ail.Sick > 0f)
        {
            float s = ail.Sick * (0.35f + 0.65f * hands);
            var (fit, hack) = Coughing(time, id);
            float queasy = MathF.Sin(time * 1.3f + id * 0.9f);
            j.Lean += (0.13f + 0.03f * queasy) * s;
            j.Nod += 0.14f * s;
            j.Tilt += 0.09f * queasy * s;
            j.Roll += 0.05f * queasy * s;
            if (fit > 0f)
            {
                // Doubled up, thrown forward by each cough, its fist to its mouth and the other arm round its belly.
                float f = fit * s;
                j.Lean += (0.36f + 0.2f * hack) * f;
                j.HipLean += 0.1f * f;
                j.Nod += (0.05f + 0.3f * hack) * f;
                j.Y -= (0.07f + 0.03f * hack) * leg * f;
                j.Twist += SideOf(sk.Weapon) * 0.12f * f;
                if (!shieldFree) Limbs(ref j, new ArmAt(-1.6f - 0.1f * hack, -0.12f, -0.75f, 0.5f, float.NaN, 0f, 0.5f), new ArmAt(-0.55f, 0.16f, -0.35f, 0.72f, -0.5f), 0.9f * f * hands);
                (feel.Body, feel.Head, feel.HeadDamp) = (Math.Max(feel.Body, 26f), Math.Max(feel.Head, 22f), 0.55f);
            }
        }
        if (ail.Cold > 0f)
        {
            // Its head between its shoulders, its arms about itself, shaking in bouts.
            float c = ail.Cold, bout = 0.45f + 0.55f * Math.Clamp(MathF.Sin(time * 1.7f + id * 2.1f) * 1.6f, 0f, 1f), shake = MathF.Sin(time * 37f + id * 2.3f) * bout;
            j.Lean += 0.15f * c;
            j.Nod += 0.13f * c;
            j.Y -= 0.05f * leg * c * still;
            j.Twist += 0.02f * shake * c;
            j.Roll += 0.016f * shake * c;
            j.Tilt += 0.025f * shake * c;
            Limbs(ref j, shieldFree ? new ArmAt(-0.75f, 0f, -0.4f, 0.6f) : new ArmAt(-0.95f + 0.03f * shake, -0.1f, -0.85f, 0.5f, float.NaN, 0f, 0.3f),
                new ArmAt(-0.7f + 0.03f * shake, 0.04f, -0.4f, 0.6f, -2.9f, 0.1f, 0.2f), 0.8f * c * hands * (0.45f + 0.55f * still));
            g.ArmA *= 1f - 0.6f * c;
        }
        if (ail.Blind > 0f)
        {
            // Its free hand out before it, feeling this way and that; its ear to whatever that was.
            float b = ail.Blind, sweep = MathF.Sin(time * 1.9f + id * 1.3f), listen = MathF.Sin(time * 0.9f + id * 0.7f) + 0.5f * MathF.Sin(time * 2.3f + id);
            j.Lean += (0.05f + 0.1f * (1f - still)) * b;
            j.Turn += 0.42f * listen * b;
            j.Tilt += 0.16f * MathF.Sin(time * 0.9f + id * 0.7f + 0.6f) * b;
            j.Twist += SideOf(1 - sk.Weapon) * -0.16f * b + 0.14f * sweep * b;
            j.Y -= 0.05f * leg * b;
            Limbs(ref j, shieldFree ? new ArmAt(-1.15f, 0.15f + 0.3f * sweep, -0.2f, 0.8f) : new ArmAt(-1.42f + 0.12f * MathF.Sin(time * 2.7f + id), 0.12f + 0.42f * sweep, 0f, 0.97f),
                // What it holds feeling along the ground before it.
                new ArmAt(-0.72f, 0.3f - 0.34f * sweep * SideOf(sk.Weapon), 0f, 0.86f, -0.92f, -0.3f * sweep * SideOf(sk.Weapon)), 0.9f * b * hands);
            g.FootAY *= 1f - 0.3f * b;
            g.FootBY *= 1f - 0.3f * b;
        }
        if (ail.Reel > 0f)
        {
            var (thrown, loose) = Reeling(in ail);
            var (side, fore, headSide, headFore) = Swaying(ail.Reel, id);
            // Back a step from the blow, its arms flung out.
            j.Lean += 0.34f * thrown * ail.WayZ;
            j.Roll -= 0.3f * thrown * ail.WayX;
            j.Nod -= 0.36f * thrown * (ail.WayZ <= 0.2f ? 1f : -0.6f);
            j.X += 0.1f * size * thrown * ail.WayX;
            j.Z += 0.1f * size * thrown * ail.WayZ;
            Limbs(ref j, new ArmAt(-1.25f, 1.15f, 0f, 0.92f), new ArmAt(-1f, 1.05f, 0f, 0.92f, -1.2f, 0.4f), 0.85f * thrown);
            // Over its feet and back again, the head after the body.
            j.X += 0.09f * leg * side * loose;
            j.Z += 0.07f * leg * fore * loose;
            j.Roll -= 0.2f * side * loose;
            j.HipRoll += 0.08f * side * loose;
            j.Lean += (0.12f + 0.15f * fore) * loose;
            j.Tilt -= 0.34f * headSide * loose;
            j.Nod += (0.2f + 0.24f * headFore) * loose;
            j.Turn += 0.2f * headFore * loose;
            j.Y -= 0.07f * leg * loose;
            // The foot on the side it goes over to put out to catch it, the other after it.
            float a = Math.Max(0f, side * SideOf(0)), b = Math.Max(0f, side * SideOf(1)), lift = 1f - MathF.Abs(side);
            j.FootAX += SideOf(0) * (0.07f + 0.2f * a) * leg * loose;
            j.FootBX += SideOf(1) * (0.07f + 0.2f * b) * leg * loose;
            j.FootAZ += 0.16f * fore * leg * loose;
            j.FootBZ -= 0.16f * fore * leg * loose;
            j.FootAY += 0.13f * lift * (fore * SideOf(0) > 0f ? 1f : 0f) * leg * loose;
            j.FootBY += 0.13f * lift * (fore * SideOf(1) > 0f ? 1f : 0f) * leg * loose;
            // Half of them put a hand to their head; the rest hold it out for balance. The weapon trails.
            var free = shieldFree || Chance(id, 46) < 0.5f ? new ArmAt(-0.45f + 0.3f * fore, 0.85f - 0.3f * side * SideOf(1 - sk.Weapon), 0f, 0.92f) : new ArmAt(-2.25f, 0.3f, -0.75f, 0.52f, float.NaN, 0f, 0.55f);
            Limbs(ref j, free, new ArmAt(-0.05f + 0.2f * fore, 0.4f - 0.2f * side * SideOf(sk.Weapon), 0f, 0.97f, -0.25f + 0.3f * fore, 0.2f), 0.92f * loose);
            // Its head shaken clear.
            float clear = Bump(Seg(ail.Left, 0f, SteadySeconds + 0.12f));
            j.Turn += 0.42f * MathF.Sin(ail.Left * 34f) * clear;
            j.Nod += 0.1f * clear;
            float soft = Math.Max(thrown, loose);
            (feel.Body, feel.BodyDamp) = (Mix(feel.Body, thrown > 0.3f ? 26f : 12f, soft), Mix(feel.BodyDamp, 0.6f, soft));
            (feel.Head, feel.HeadDamp) = (Mix(feel.Head, thrown > 0.3f ? 20f : 9f, soft), Mix(feel.HeadDamp, 0.42f, soft));
            (feel.Arms, feel.ArmsDamp) = (Mix(feel.Arms, 14f, soft), Mix(feel.ArmsDamp, 0.55f, soft));
        }
    }

    /// <summary>What ails a beast, and whoever rides it: its legs splayed under it and its head swinging as it reels, its neck hung and its flanks heaving, its head shaken.</summary>
    private static void AilBeast(Rig rig, Beast b, in Motion m, float time, int id, ref BeastPose j, ref Feel feel)
    {
        var ail = m.Ail;
        float leg = b.LegLength, size = rig.Size, still = 1f - Math.Clamp(m.Stride, 0f, 1f), calm = 1f - Math.Clamp(m.Fight, 0f, 1f);
        var feet = MemoryMarshal.CreateSpan(ref j.FootX0, 12);
        if (ail.Winded > 0f)
        {
            float w = ail.Winded * (0.5f + 0.5f * calm), breath = Breath(time, id);
            j.NeckPitch += (b.Upright ? 0.24f : 0.34f + 0.05f * breath) * w * (0.6f + 0.4f * still);
            j.HeadPitch += (0.1f - 0.1f * breath) * w;
            j.Y -= (0.02f - 0.012f * breath) * size * w;
            j.Pitch += 0.012f * breath * w;
            j.TailPitch -= 0.15f * w;
            if (b.Rider >= 0) (j.RiderPitch, j.RiderHeadPitch) = (j.RiderPitch + (0.24f - 0.05f * breath) * w, j.RiderHeadPitch + 0.16f * w);
        }
        if (ail.Sick > 0f)
        {
            var (fit, hack) = Coughing(time, id);
            float s = ail.Sick * (0.4f + 0.6f * calm);
            j.NeckPitch += (0.16f + 0.26f * fit + 0.12f * hack) * s;
            j.HeadPitch += (0.08f + 0.24f * hack) * s;
            j.HeadRoll += 0.08f * MathF.Sin(time * 1.3f + id) * s;
            j.Y -= 0.02f * size * hack * s;
            if (b.Rider >= 0) (j.RiderPitch, j.RiderHeadPitch) = (j.RiderPitch + (0.12f + 0.24f * fit + 0.12f * hack) * s, j.RiderHeadPitch + (0.1f + 0.2f * hack) * s);
        }
        if (ail.Cold > 0f)
        {
            float shake = MathF.Sin(time * 37f + id * 2.3f) * (0.45f + 0.55f * Math.Clamp(MathF.Sin(time * 1.7f + id) * 1.6f, 0f, 1f)) * ail.Cold;
            j.NeckPitch += 0.16f * ail.Cold * calm;
            j.Roll += 0.012f * shake;
            j.HeadRoll += 0.03f * shake;
            j.TailPitch -= 0.25f * ail.Cold;
            if (b.Rider >= 0) (j.RiderPitch, j.RiderRoll) = (j.RiderPitch + 0.2f * ail.Cold, j.RiderRoll + 0.02f * shake);
        }
        if (ail.Blind > 0f)
        {
            float listen = MathF.Sin(time * 0.9f + id * 0.7f) + 0.5f * MathF.Sin(time * 2.3f + id);
            j.NeckYaw += 0.3f * listen * ail.Blind;
            j.HeadYaw += 0.3f * listen * ail.Blind;
            j.NeckPitch -= 0.1f * ail.Blind;
            if (b.Rider >= 0) j.RiderHeadYaw -= 0.5f * listen * ail.Blind;
        }
        if (ail.Reel <= 0f) return;
        var (thrown, loose) = Reeling(in ail);
        var (side, fore, headSide, headFore) = Swaying(ail.Reel, id);
        j.X += (0.12f * thrown * ail.WayX + 0.04f * side * loose) * size;
        j.Z += (0.12f * thrown * ail.WayZ + 0.03f * fore * loose) * size;
        j.Roll -= 0.24f * thrown * ail.WayX + 0.13f * side * loose;
        j.Pitch += -0.1f * thrown + 0.05f * fore * loose;
        j.Y -= 0.07f * leg * loose;
        j.Bend += 0.16f * side * loose;
        j.NeckPitch += -0.2f * thrown + (0.24f + 0.16f * headFore) * loose;
        j.NeckYaw += 0.34f * headSide * loose;
        j.HeadRoll += 0.3f * headSide * loose;
        j.HeadPitch += 0.14f * headFore * loose;
        j.TailYaw -= 0.4f * headSide * loose;
        for (int k = b.TwoLegged ? 2 : 0; k < 4; k++)
        {
            // Its feet out to the sides to stay up, one stepped after another.
            float to = (k & 1) == 0 ? -1f : 1f;
            feet[3 * k] += to * (0.1f + 0.1f * Math.Max(0f, side * to)) * leg * loose;
            feet[3 * k + 1] += 0.16f * leg * Math.Max(0f, MathF.Sin(ail.Reel * 11f + k * 1.9f) - 0.4f) * loose;
        }
        if (b.Rider >= 0)
        {
            j.RiderRoll += 0.26f * side * loose - 0.3f * thrown * ail.WayX;
            j.RiderPitch += (0.14f + 0.2f * fore) * loose - 0.3f * thrown;
            j.RiderHeadPitch += 0.26f * headFore * loose;
        }
        (feel.Body, feel.Head, feel.HeadDamp) = (Mix(feel.Body, 13f, loose), Mix(feel.Head, 9f, loose), Mix(feel.HeadDamp, 0.45f, loose));
    }

    /// <summary>What ails one on many legs: its body rocking over legs that slip out from under it, or sunk between them, heaving or twitching.</summary>
    private static void AilCrawler(Rig rig, in Motion m, float leg, float time, int id, ref CrawlerPose j, ref Feel feel)
    {
        var ail = m.Ail;
        float size = rig.Size, calm = 1f - Math.Clamp(m.Fight, 0f, 1f);
        if (ail.Winded > 0f) j.Y -= (0.12f - 0.05f * Breath(time, id)) * leg * ail.Winded * calm;
        if (ail.Sick > 0f)
        {
            var (fit, hack) = Coughing(time, id);
            j.Y -= (0.05f + 0.12f * hack) * leg * ail.Sick;
            j.HeadPitch += (0.12f + 0.3f * hack + 0.1f * fit) * ail.Sick * calm;
            j.Roll += 0.05f * MathF.Sin(time * 1.3f + id) * ail.Sick;
        }
        if (ail.Cold > 0f) j.Roll += 0.014f * MathF.Sin(time * 37f + id) * ail.Cold;
        if (ail.Blind > 0f) j.HeadYaw += 0.4f * (MathF.Sin(time * 0.9f + id * 0.7f) + 0.5f * MathF.Sin(time * 2.3f + id)) * ail.Blind;
        if (ail.Reel <= 0f) return;
        var (thrown, loose) = Reeling(in ail);
        var (side, fore, headSide, headFore) = Swaying(ail.Reel, id);
        j.X += (0.14f * thrown * ail.WayX + 0.05f * side * loose) * size;
        j.Z += (0.14f * thrown * ail.WayZ + 0.04f * fore * loose) * size;
        j.Roll -= 0.26f * thrown * ail.WayX + 0.16f * side * loose;
        j.Y -= 0.16f * leg * loose * (0.7f + 0.3f * fore);
        j.Sway += 0.2f * side * loose;
        j.HeadYaw += 0.36f * headSide * loose;
        j.HeadPitch += 0.22f * headFore * loose;
        j.AbdomenYaw -= 0.35f * headSide * loose;
        (feel.Body, feel.Head) = (Mix(feel.Body, 13f, loose), Mix(feel.Head, 9f, loose));
    }
}
