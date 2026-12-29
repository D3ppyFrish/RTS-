using System;
using System.Runtime.InteropServices;
using Godot;

namespace Rts.Game.Detail;

// Losing its nerve (the core's routs: a unit whose morale runs out breaks, runs for home or away from the enemy for a few
// seconds, and rallies). Before it breaks it wavers: leaning away, its weapon unsteady, glancing about for a way out. It
// breaks all at once, thrown back on its heels with its hands up, and runs for its life, each in its own way: arms
// flailing over its head, head down and arms pumping, or bent double with an arm or its shield over its head; all of them
// look back over a shoulder every few steps, and stumble now and then. With nowhere to run it cowers where it is, down on
// its haunches, its arms over its head, shaking. Rallying, it stands bent over to get its breath, then straightens up and
// lifts its weapon. A horse rears as it breaks, then bolts with its neck stretched out, its rider flat along it. What each
// is at is UnitRenderer.Panic.cs's say.
public partial class DetailedUnits
{
    /// <summary>
    /// How frightened a unit is: how near to breaking it is (<paramref name="Waver"/>, 0..1), how far it is run off with
    /// (<paramref name="Panic"/>, 0..1), the seconds since it broke, and the seconds since it rallied (long, for one that
    /// has not).
    /// </summary>
    public readonly record struct Fright(float Waver, float Panic, float Broke, float Rallied)
    {
        public bool Any => Waver > 0f || Panic > 0f || Rallied < RallySeconds;
    }

    /// <summary>How long (seconds) one that breaks is thrown back on its heels, and a horse on its hind legs, and how long one takes to pull itself together again.</summary>
    public const float RecoilSeconds = 0.42f, RearSeconds = 0.72f, RallySeconds = 1.5f;

    /// <summary>The ways of running for its life.</summary>
    private enum Flight { Flail, Sprint, Cover }

    /// <summary>A number between 0 and 1 that is a unit's own, a different one for each <paramref name="salt"/>.</summary>
    public static float Lot(int id, int salt) => Chance(id, salt);

    /// <summary>For scripted tests: how many times one running looked back over its shoulder, and stumbled.</summary>
    private int _looksBack, _stumbles, _rears;
    public string DescribePanic() => $"looks_back={_looksBack} stumbles={_stumbles} rears={_rears}";

    private static Flight FlightOf(Skel sk, int id)
    {
        float r = Chance(id, 31);
        // One with a shield on its arm would sooner be behind it.
        return r < (sk.Shield >= 0 ? 0.5f : 0.3f) ? Flight.Cover : r < 0.68f ? Flight.Flail : Flight.Sprint;
    }

    /// <summary>
    /// How far round one running looks back (-1..1: over which shoulder, and how far through the look) and how far into a
    /// stumble it is (0..1), <paramref name="broke"/> seconds after it broke.
    /// </summary>
    private static (float Look, float Trip) Running(int id, float broke)
    {
        float t = broke - 0.8f;
        if (t < 0f) return (0f, 0f);
        float every = 1.7f + 1.3f * Chance(id, 32), into = t + Chance(id, 33) * every * 0.7f;
        int n = (int)(into / every);
        into -= n * every;
        float look = Ease(Seg(into, 0f, 0.18f)) * (1f - Ease(Seg(into, 0.42f, 0.66f)));
        bool left = Chance(id, 34 + n * 7) < 0.5f;
        // Not every one, and not while it looks at the ground it is about to fall on.
        float trips = 2.6f + 2.4f * Chance(id, 35), at = t + Chance(id, 36) * trips;
        int k = (int)(at / trips);
        float trip = Chance(id, 37 + k * 5) < 0.55f ? Bump(Seg(at - k * trips, 0f, 0.55f)) : 0f;
        return ((left ? -look : look) * (1f - trip), trip);
    }

    /// <summary>Up from nothing and back to it as <paramref name="u"/> goes from 0 to 1, quicker up than down.</summary>
    private static float Bump(float u) => u <= 0f || u >= 1f ? 0f : MathF.Sin(MathF.PI * MathF.Pow(u, 0.7f));

    /// <summary>How the legs of one running for its life go: more of a run than its speed makes it, in quicker, shorter strides.</summary>
    private static (float Stride, float Contact, float Run) Bolting(Skel sk, in (float Stride, float Contact, float Run) gait, float panic)
    {
        float run = Mix(gait.Run, Math.Max(gait.Run, 0.9f), panic);
        return (Mix(gait.Stride, Math.Max(gait.Stride, sk.LegLength * 2f), panic), Mix(gait.Contact, 0.34f, panic), run);
    }

    /// <summary>The pose of a person who is losing or has lost its nerve, over what it is doing (see the top of this file).</summary>
    private static void PanicSkel(Rig rig, Skel sk, in Motion m, float time, int id, ref Pose j, ref Pose g, ref Feel feel)
    {
        var fright = m.Fright;
        float s = Math.Clamp(m.Stride, 0f, 1f), leg = sk.LegLength, size = rig.Size;
        float off = SideOf(1 - sk.Weapon);
        bool shieldFree = sk.Shield >= 0 && sk.Shield != sk.Weapon;
        // Every one shakes in its own time.
        float shiver = MathF.Sin(time * 31f + id * 2.3f), tremble = MathF.Sin(time * 23f + id * 1.1f);

        // About to break: back on its heels, its chin tucked, eyes to either side of it, what it holds shaking.
        if (fright.Waver > 0f)
        {
            float w = fright.Waver, dart = MathF.Sin(time * 2.7f + id * 1.9f) + 0.7f * MathF.Sin(time * 4.3f + id);
            j.Lean -= 0.13f * w;
            j.HipLean -= 0.05f * w;
            j.Z -= 0.05f * size * w;
            j.Y -= 0.05f * leg * w * (1f - s);
            j.Turn += 0.38f * dart * w * (1f - 0.6f * m.Fight);
            j.Nod += 0.06f * w;
            j.ArmA += (0.05f * shiver - 0.18f) * w;
            j.ArmB += 0.05f * tremble * w;
            j.SweepB += 0.05f * shiver * w;
            j.Roll += 0.012f * shiver * w;
        }

        float p = fright.Panic;
        if (p > 0f)
        {
            float t = fright.Broke, run = s * p, stands = (1f - s) * p;
            // It breaks: rocked back, both hands flung up, its mouth to the sky.
            float recoil = t < RecoilSeconds ? Ease(Seg(t, 0f, 0.13f)) * (1f - Ease(Seg(t, 0.24f, RecoilSeconds))) * p : 0f;
            var (look, trip) = Running(id, t);
            look *= s;
            trip *= run;
            var way = FlightOf(sk, id);
            float wave = MathF.Sin(time * 13f + id * 1.7f), wave2 = MathF.Sin(time * 11.3f + id * 2.9f + 1.3f);
            // Leaning far out over its feet; bent double under its arms.
            float bent = way == Flight.Cover ? 0.5f : way == Flight.Sprint ? 0.34f : 0.12f;
            j.Lean = Mix(j.Lean, bent * rig.Lean, run);
            j.HipLean = Mix(j.HipLean, 0.12f * rig.Lean, run);
            j.Nod = Mix(j.Nod, way == Flight.Flail ? -0.18f : 0.05f, run);
            j.Tilt += 0.06f * wave2 * run;
            j.Roll += 0.05f * wave * run;
            switch (way)
            {
                case Flight.Flail:
                    // Both arms up and waving, each on a beat of its own.
                    Limbs(ref j, new ArmAt(-2.5f + 0.42f * wave, 0.5f + 0.22f * wave2, 0.1f, 0.9f), new ArmAt(-2.35f + 0.4f * wave2, 0.45f + 0.2f * wave, 0.1f, 0.88f, -2.7f + 0.5f * wave2), run * (1f - look * look));
                    break;
                case Flight.Sprint:
                    // Elbows bent, fists going; what it holds trailing low behind it.
                    Limbs(ref j, new ArmAt(-0.25f, 0.24f, 0.1f, 0.62f, float.NaN, 0f, 0.2f), new ArmAt(0.35f, 0.32f, 0f, 0.8f), 0.75f * run);
                    g.ArmA *= 1f + 0.5f * run;
                    break;
                default:
                    // An arm over its head, or its shield; the other tucked in.
                    // (The shield turned to what is after it, up and behind.)
                    var over = shieldFree ? new ArmAt(-2.95f + 0.08f * wave, 0.1f, -0.35f, 0.78f, -3.9f) : new ArmAt(-2.95f + 0.1f * wave, 0.1f, -0.6f, 0.62f, float.NaN, 0f, 0.6f);
                    Limbs(ref j, over, new ArmAt(-0.7f, 0.2f, -0.2f, 0.68f), run);
                    g.ArmA *= 1f - 0.8f * run;
                    j.Nod += 0.1f * run;
                    break;
            }
            // Over its shoulder: the head round as far as it goes and the chest after it, the arm on that side out of the way.
            if (look != 0f)
            {
                float l = MathF.Abs(look), to = MathF.Sign(look);
                j.Turn = Mix(j.Turn, 1.15f * to, l);
                j.Twist = Mix(j.Twist, 0.55f * to, l);
                j.HipTwist = Mix(j.HipTwist, 0.12f * to, l);
                j.Nod = Mix(j.Nod, -0.1f, l);
                j.Roll += 0.12f * to * l;
                if (way == Flight.Cover) j.Lean = Mix(j.Lean, 0.3f * rig.Lean, l);
            }
            // Its toe catches: pitched forward, its arms thrown out before it, all but down, and on again.
            if (trip > 0f)
            {
                j.Lean += 0.55f * trip;
                j.HipLean += 0.14f * trip;
                j.Y -= 0.24f * leg * trip;
                j.Z += 0.07f * size * trip;
                j.Nod -= 0.4f * trip;
                Limbs(ref j, new ArmAt(-1.35f, 0.75f, 0f, 0.95f), new ArmAt(-1.1f, 0.8f, 0.1f, 0.93f), 0.85f * trip);
            }
            // Nowhere to run: down on its haunches, its head between its knees and its arms over it, shaking.
            if (stands > 0f)
            {
                float c = stands * Ease(Seg(t, 0.3f, 0.75f)), peep = Ease(Seg(MathF.Sin(time * 0.9f + id * 2.7f), 0.72f, 0.92f));
                j.Y -= 0.56f * leg * c;
                j.Z -= 0.16f * leg * c;
                j.FootAZ = Mix(j.FootAZ, 0.16f * leg, c);
                j.FootBZ = Mix(j.FootBZ, -0.12f * leg, c);
                (j.FootAX, j.FootBX) = (Mix(j.FootAX, 0.02f * leg, c), Mix(j.FootBX, 0.02f * leg, c));
                j.Lean = Mix(j.Lean, 0.72f - 0.2f * peep, c);
                j.HipLean = Mix(j.HipLean, 0.3f, c);
                j.Twist = Mix(j.Twist, 0.12f * off, c);
                j.Nod = Mix(j.Nod, 0.3f - 0.75f * peep, c);
                j.Turn = Mix(j.Turn, 0.5f * peep * MathF.Sign(MathF.Sin(time * 0.31f + id)), c);
                var hide = shieldFree ? new ArmAt(-2.7f + 0.3f * peep, 0.1f, -0.4f, 0.74f, -3.3f) : new ArmAt(-3f + 0.35f * peep, 0.12f, -0.62f, 0.62f, float.NaN, 0f, 0.5f);
                Limbs(ref j, hide, new ArmAt(-2.8f + 0.4f * peep, 0.2f, -0.5f, 0.6f, -1.2f, 0f, 0.5f), c);
                j.Roll += 0.022f * shiver * c;
                j.Lean += 0.02f * tremble * c;
                j.X += 0.006f * size * shiver * c;
                j.Nod += 0.03f * tremble * c;
            }
            if (recoil > 0f)
            {
                j.Lean = Mix(j.Lean, -0.42f, recoil);
                j.HipLean = Mix(j.HipLean, -0.12f, recoil);
                j.Nod = Mix(j.Nod, -0.35f, recoil);
                j.Turn = Mix(j.Turn, 0f, recoil);
                j.Twist = Mix(j.Twist, 0f, recoil);
                j.Z -= 0.08f * size * recoil;
                j.Y -= 0.1f * leg * recoil;
                j.FootAZ -= 0.3f * leg * recoil * (1f - s);
                Limbs(ref j, new ArmAt(-2.15f, 0.85f, 0.1f, 0.9f), new ArmAt(-1.95f, 0.95f, 0.1f, 0.9f), recoil);
            }
            feel.Body = Mix(feel.Body, 21f, p);
            feel.Arms = Mix(feel.Arms, 24f, p);
            feel.Head = Mix(feel.Head, 17f, p);
        }

        // Pulling itself together: bent over, a hand on its knee, its back heaving; then up, and its weapon after it. One
        // that is off again at once has no time to; one in a fight gets on with that.
        if (fright.Rallied < RallySeconds)
        {
            float t = fright.Rallied, free = (1f - m.Fight) * (1f - m.Flourish) * (1f - p), stop = free * (1f - s);
            float spent = Ease(Seg(t, 0f, 0.2f)) * (1f - Ease(Seg(t, 0.55f, 0.85f))) * stop;
            float raised = Ease(Seg(t, 0.72f, 0.95f)) * (1f - Ease(Seg(t, 1.22f, RallySeconds))) * free;
            if (spent > 0f)
            {
                float heave = MathF.Sin(t * 13f);
                j.Lean = Mix(j.Lean, 0.6f + 0.07f * heave, spent);
                j.HipLean = Mix(j.HipLean, 0.2f, spent);
                j.Y -= 0.14f * leg * spent;
                j.Nod = Mix(j.Nod, 0.05f - 0.06f * heave, spent);
                (j.FootAX, j.FootBX) = (j.FootAX + 0.08f * leg * spent, j.FootBX + 0.08f * leg * spent);
                Limbs(ref j, new ArmAt(-0.62f, 0.2f, -0.05f, 0.8f), new ArmAt(-0.35f, 0.25f, 0f, 0.85f), spent);
            }
            if (raised > 0f)
            {
                float shake = MathF.Sin(t * 26f);
                j.Lean = Mix(j.Lean, -0.12f, raised);
                j.Nod = Mix(j.Nod, -0.24f, raised);
                Limbs(ref j, new ArmAt(-0.55f, 0.5f, 0.1f, 0.75f, float.NaN, 0f, 0.3f), new ArmAt(-2.75f + 0.05f * shake, 0.3f, 0.1f, 0.96f, -3.1f + 0.08f * shake, 0.1f), raised);
            }
        }
    }

    /// <summary>Brings both arms of <paramref name="j"/> that far (<paramref name="f"/>, 0..1) to where they are given: its free one, then its weapon arm.</summary>
    private static void Limbs(ref Pose j, in ArmAt a, in ArmAt b, float f)
    {
        if (f <= 0f) return;
        SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, a, f);
        SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, b, f);
    }

    /// <summary>
    /// A beast and its rider with their nerve gone: up on its hind legs as it breaks, the rider hanging on round its neck;
    /// then flat out, its neck stretched low and its ears back, the rider down along it and looking behind; held where it
    /// is, dancing on the spot and throwing its head. About to break, it backs and tosses.
    /// </summary>
    private static void PanicBeast(Rig rig, Beast b, in Motion m, float time, int id, ref BeastPose j, ref Feel feel)
    {
        var fright = m.Fright;
        float s = Math.Clamp(m.Stride, 0f, 1f), leg = b.LegLength, size = rig.Size;
        var feet = MemoryMarshal.CreateSpan(ref j.FootX0, 12);
        float toss = MathF.Sin(time * 7.3f + id * 1.7f), toss2 = MathF.Sin(time * 4.9f + id);
        float p = fright.Panic, t = fright.Broke;
        // Skittish: as it wavers, and as it stands there with nowhere to go.
        float skit = Math.Max(0.55f * fright.Waver * (1f - 0.7f * m.Fight), p * (1f - s) * Ease(Seg(t, 0.4f, 0.9f)));
        if (skit > 0f)
        {
            j.NeckPitch += (-0.22f + 0.2f * toss) * skit;
            j.HeadPitch += 0.24f * toss * skit;
            j.NeckYaw += 0.3f * toss2 * skit;
            j.HeadYaw += 0.25f * toss2 * skit;
            j.Bend += 0.12f * toss2 * skit;
            j.TailPitch += 0.35f * skit;
            j.TailYaw += 0.4f * MathF.Sin(time * 6f + id) * skit;
            j.Y -= 0.05f * leg * skit;
            // Its feet will not stay still, one after another.
            for (int k = b.TwoLegged ? 2 : 0; k < 4; k++)
            {
                float up = Math.Max(0f, MathF.Sin(time * 9f + id + k * 1.571f));
                feet[3 * k + 1] += 0.24f * leg * up * skit * (1f - s);
            }
            if (b.Rider >= 0)
            {
                j.RiderPitch += (0.18f - 0.1f * toss) * skit;
                j.RiderHeadYaw += 0.5f * toss2 * skit;
            }
        }
        if (p > 0f)
        {
            float bolt = p * s * Ease(Seg(t, 0.45f, 0.9f));
            var (look, _) = Running(id, t);
            look *= bolt;
            if (b.Upright)
            {
                // A centaur's own body: bent forward into the run, and round to see what is behind it.
                j.NeckPitch = Mix(j.NeckPitch, 0.42f, bolt);
                j.NeckYaw += 0.6f * look;
                j.HeadYaw += 0.8f * look;
                j.HeadPitch = Mix(j.HeadPitch, -0.25f, bolt);
            }
            else
            {
                j.NeckPitch = Mix(j.NeckPitch, 0.3f + 0.05f * toss, bolt);
                j.HeadPitch = Mix(j.HeadPitch, -0.36f + 0.06f * toss, bolt);
            }
            j.Pitch += 0.04f * bolt;
            j.TailPitch += 0.45f * bolt;
            if (b.Rider >= 0)
            {
                j.RiderPitch = Mix(j.RiderPitch, 0.62f, bolt);
                j.RiderHeadPitch = Mix(j.RiderHeadPitch, -0.4f, bolt);
                j.RiderYaw += 0.5f * look;
                j.RiderHeadYaw += 0.95f * look;
            }
            // One on two legs throws itself back; the rest go up on their hind legs.
            float up = t < RearSeconds ? Ease(Seg(t, 0f, 0.24f)) * (1f - Ease(Seg(t, 0.42f, RearSeconds))) * p : 0f;
            if (up > 0f)
            {
                j.Pitch = Mix(j.Pitch, b.TwoLegged ? -0.35f : -0.72f, up);
                j.Y += (b.TwoLegged ? 0.02f : 0.12f) * size * up;
                j.NeckPitch = Mix(j.NeckPitch, b.Upright ? 0.5f : 0.1f, up);
                j.HeadPitch = Mix(j.HeadPitch, -0.3f + 0.15f * toss, up);
                j.TailPitch += 0.6f * up;
                for (int k = b.TwoLegged ? 2 : 0; k < 2; k++)
                {
                    feet[3 * k + 1] += (1f + 0.2f * MathF.Sin(time * 15f + k * 2.1f)) * leg * up;
                    feet[3 * k + 2] += (0.45f + 0.12f * MathF.Sin(time * 15f + k * 2.1f + 1f)) * leg * up;
                }
                if (b.Rider >= 0)
                {
                    j.RiderPitch = Mix(j.RiderPitch, 0.55f, up);
                    j.RiderHeadPitch = Mix(j.RiderHeadPitch, -0.3f, up);
                    j.RiderRoll += 0.16f * SideOf(id & 1) * up;
                }
                (feel.Root, feel.Body) = (Math.Max(feel.Root, 30f), Math.Max(feel.Body, 24f));
            }
        }
        // Rallied: its rider sits up and turns it back, the beast blowing.
        if (fright.Rallied < RallySeconds)
        {
            float t2 = fright.Rallied, free = (1f - m.Fight) * (1f - p);
            float blow = Ease(Seg(t2, 0f, 0.25f)) * (1f - Ease(Seg(t2, 0.8f, 1.2f))) * free, tall = Ease(Seg(t2, 0.6f, 0.9f)) * (1f - Ease(Seg(t2, 1.2f, RallySeconds))) * free;
            j.NeckPitch += (0.12f + 0.12f * MathF.Sin(t2 * 16f)) * blow;
            j.HeadPitch += 0.16f * MathF.Sin(t2 * 16f + 0.8f) * blow;
            if (b.Rider >= 0)
            {
                j.RiderPitch = Mix(j.RiderPitch, -0.14f, tall);
                j.RiderHeadPitch = Mix(j.RiderHeadPitch, -0.22f, tall);
            }
        }
    }

    /// <summary>One on many legs with its nerve gone: it starts back with its front legs up, then goes flat to the ground, jinking from side to side; held, it draws its legs in.</summary>
    private static void PanicCrawler(Rig rig, in Motion m, float leg, float time, int id, ref CrawlerPose j, ref Feel feel)
    {
        var fright = m.Fright;
        float s = Math.Clamp(m.Stride, 0f, 1f), size = rig.Size, p = fright.Panic, t = fright.Broke;
        float shiver = MathF.Sin(time * 34f + id * 2.1f);
        if (fright.Waver > 0f)
        {
            float w = fright.Waver * (1f - 0.5f * m.Fight);
            j.Z -= 0.06f * size * w;
            j.Pitch -= 0.08f * w;
            j.HeadYaw += 0.3f * MathF.Sin(time * 3.3f + id) * w;
            j.Roll += 0.015f * shiver * w;
        }
        if (p <= 0f) return;
        float bolt = p * s, held = p * (1f - s) * Ease(Seg(t, 0.35f, 0.7f));
        j.Y -= 0.22f * leg * (bolt + held);
        j.Sway += 0.22f * MathF.Sin(time * 9f + id) * bolt;
        j.Roll += 0.07f * MathF.Sin(time * 9f + id + 0.8f) * bolt;
        j.AbdomenPitch += 0.25f * bolt - 0.3f * held;
        j.AbdomenYaw += 0.25f * MathF.Sin(time * 9f + id - 1.2f) * bolt;
        j.HeadPitch = Mix(j.HeadPitch, 0.15f, bolt + held);
        j.Spread += 0.25f * bolt - 0.3f * held;
        j.ClawLiftL += 0.5f * held;
        j.ClawLiftR += 0.5f * held;
        (j.ClawSwingL, j.ClawSwingR) = (j.ClawSwingL + 0.4f * held, j.ClawSwingR + 0.4f * held);
        j.Roll += 0.02f * shiver * held;
        float recoil = t < RecoilSeconds ? Ease(Seg(t, 0f, 0.12f)) * (1f - Ease(Seg(t, 0.22f, RecoilSeconds))) * p : 0f;
        if (recoil <= 0f) return;
        j.Pitch = Mix(j.Pitch, -0.4f, recoil);
        j.Z -= 0.14f * size * recoil;
        j.FrontLift = Mix(j.FrontLift, 0.9f, recoil);
        j.Spread += 0.4f * recoil;
        j.ClawLiftL = Mix(j.ClawLiftL, 1f, recoil);
        j.ClawLiftR = Mix(j.ClawLiftR, 1f, recoil);
        feel.Body = Math.Max(feel.Body, 24f);
    }

    /// <summary>Counts what one running is seen to do, by where it was in it last frame (<paramref name="was"/>) and is now, both seconds since it broke.</summary>
    public void CountPanic(string model, int id, float was, float now, bool runs)
    {
        if (was <= 0f && now > 0f && RigOf(model)?.Beast != null) _rears++;
        if (!runs || RigOf(model)?.Skel == null) return;
        var (a, trip) = Running(id, was);
        var (b, trips) = Running(id, now);
        if (MathF.Abs(a) < 0.5f && MathF.Abs(b) >= 0.5f) _looksBack++;
        if (trip < 0.5f && trips >= 0.5f) _stumbles++;
    }
}
