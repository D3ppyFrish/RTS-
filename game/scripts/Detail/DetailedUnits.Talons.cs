using System;
using Godot;

namespace Rts.Game.Detail;

// Harpies' talons (the core's CombatSystem.Talons.cs) in the bodies of the harpy and of the soldier it snatches.
// The harpy carrying: its legs thrust down and forward, locked round its prey's shoulders, its body pulled upright by the
// weight, its wings beating wider and harder, labouring. The one carried: hauled up by the shoulders, both arms thrown
// up to grip at the talons, kicking and twisting, the kicks slower as it tires and the life goes out of it. Let go, it
// falls flailing: arms windmilling out wide, legs running in the air, the body tipping back. Landing, it is crushed down
// onto bent knees by the impact, reels, and comes up again (or lies where it fell, if the fall killed it). Where each of
// them is, and when, is UnitRenderer.Talons.cs's.
public partial class DetailedUnits
{
    /// <summary>
    /// In a harpy's talons (see the file notes): how far it is carrying one off (0..1, the harpy), how far it hangs in them
    /// (0..1, the one carried), how far into a fall it is (0..1), seconds since it landed from one (0 for none), how much
    /// life is left in it (0..1), and seconds since the grab.
    /// </summary>
    public record struct TalonMotion(float Carry, float Held, float Plunge, float Thud, float Life, float Since)
    {
        public readonly bool Any => Carry > 0f || Held > 0f || Plunge > 0f || Thud > 0f && Thud < TalonLandSeconds;
        public static TalonMotion None => new(0f, 0f, 0f, 0f, 1f, 0f);
    }

    /// <summary>Seconds a landing from a fall takes: the crush down onto its knees and the getting up again.</summary>
    public const float TalonLandSeconds = 0.9f;

    public partial struct Motion
    {
        /// <summary>A harpy carrying one off, or one in its talons, falling from them or landing (see <c>DetailedUnits.Talons.cs</c>).</summary>
        public TalonMotion Talons;
    }

    /// <summary>How hard one carried still struggles (0..1): fiercely at first, less as it tires and is hurt.</summary>
    private static float Thrash(in TalonMotion g) => Math.Clamp((0.45f + 0.55f * g.Life) * (1f - 0.35f * Mathf.SmoothStep(0.5f, 3.5f, g.Since)), 0.15f, 1f);

    /// <summary>The talons' pose, for a rigged unit, over whatever else it was doing.</summary>
    private static void TalonsSkel(Skel sk, Rig rig, in Motion m, float time, int id, ref Pose j, ref Feel feel)
    {
        var g = m.Talons;
        float leg = sk.LegLength, size = rig.Size, own = Chance(id, 11) * 6f;
        if (g.Carry > 0f)
        {
            // Labouring under the weight: legs down and forward round its prey, body pulled upright, wings beating wide.
            float k = Math.Clamp(g.Carry, 0f, 1f), beat = MathF.Sin(time * MathF.Tau * 3.1f + id * 1.7f);
            j.FootAY = Mix(j.FootAY, -0.05f * leg, k);
            j.FootBY = Mix(j.FootBY, -0.05f * leg, k);
            j.FootAZ = Mix(j.FootAZ, 0.28f * leg, k);
            j.FootBZ = Mix(j.FootBZ, 0.24f * leg, k);
            j.FootAX = Mix(j.FootAX, 0.1f * leg, k);
            j.FootBX = Mix(j.FootBX, -0.1f * leg, k);
            j.Lean = Mix(j.Lean, 0.12f + 0.08f * beat, k);
            j.HipLean = Mix(j.HipLean, -0.25f, k);
            j.Nod = Mix(j.Nod, -0.5f + 0.12f * beat, k);
            j.SpreadA += 0.3f * beat * k;
            j.SpreadB += 0.3f * beat * k;
            j.Y += 0.04f * size * beat * k;
            feel.Legs = Math.Max(feel.Legs, 50f);
        }
        if (g.Held > 0f)
        {
            float k = Math.Clamp(g.Held, 0f, 1f), fight = Thrash(in g), clock = time * (1.4f + 1.6f * fight) + own;
            // Both arms up over its head, gripping at the talons, wrenching at them in turn.
            float wa = MathF.Sin(clock * 2.3f), wb = MathF.Sin(clock * 2.3f + 2.1f);
            var gripA = new ArmAt(-2.75f + 0.25f * wa * fight, 0.32f + 0.12f * wa * fight, 0.05f, 0.78f + 0.12f * wa);
            var gripB = new ArmAt(-2.7f + 0.25f * wb * fight, 0.36f + 0.12f * wb * fight, 0.05f, 0.8f + 0.12f * wb);
            SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, gripA, k);
            SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, gripB, k);
            // Off its feet, the legs hanging and kicking: one drawn up as the other kicks out.
            j.Loose = Mix(j.Loose, 1f, k);
            float la = MathF.Sin(clock * 3.4f), lb = MathF.Sin(clock * 3.4f + 2.6f);
            j.LegA = Mix(j.LegA, -0.25f - 0.55f * Math.Max(0f, la) * fight + 0.2f * la * fight, k);
            j.LegB = Mix(j.LegB, -0.15f - 0.55f * Math.Max(0f, lb) * fight + 0.2f * lb * fight, k);
            j.KneeA = Mix(j.KneeA, 0.25f + 0.75f * Math.Max(0f, la) * fight, k);
            j.KneeB = Mix(j.KneeB, 0.2f + 0.75f * Math.Max(0f, lb) * fight, k);
            j.LegSpread = Mix(j.LegSpread, 0.12f + 0.1f * fight * MathF.Sin(clock * 1.7f), k);
            // Twisting in the grip, head thrown back to look up at what has it, the body swinging under it.
            j.Twist = Mix(j.Twist, 0.35f * MathF.Sin(clock * 1.3f) * fight, k);
            j.HipTwist = Mix(j.HipTwist, -0.3f * MathF.Sin(clock * 1.3f + 0.6f) * fight, k);
            j.Roll = Mix(j.Roll, 0.12f * MathF.Sin(clock * 1.9f) * fight, k);
            j.Lean = Mix(j.Lean, -0.18f + 0.12f * la * fight, k);
            j.Nod = Mix(j.Nod, -0.55f + 0.15f * wb * fight, k);
            j.Yaw += 0.25f * MathF.Sin(time * 1.1f + own) * k;
            feel.Arms = Math.Max(feel.Arms, 30f);
            feel.Legs = Math.Max(feel.Legs, 30f);
            (feel.BodyDamp, feel.LegsDamp) = (0.55f, 0.6f);
        }
        if (g.Plunge > 0f)
        {
            // Falling: arms windmilling out wide, legs running in the air, tipping back.
            float k = Math.Clamp(g.Plunge, 0f, 1f), clock = time * 9f + own;
            float a = MathF.Sin(clock), b = MathF.Sin(clock + 2.4f);
            var flailA = new ArmAt(-1.6f + 1.1f * a, 1.25f + 0.25f * b, 0.2f * a, 0.95f);
            var flailB = new ArmAt(-1.6f + 1.1f * b, 1.25f + 0.25f * a, 0.2f * b, 0.95f);
            SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, flailA, k);
            SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, flailB, k);
            j.Loose = Mix(j.Loose, 1f, k);
            j.LegA = Mix(j.LegA, -0.6f * a, k);
            j.LegB = Mix(j.LegB, 0.6f * a, k);
            j.KneeA = Mix(j.KneeA, 0.5f + 0.4f * b, k);
            j.KneeB = Mix(j.KneeB, 0.5f - 0.4f * b, k);
            j.LegSpread = Mix(j.LegSpread, 0.3f, k);
            j.Lean = Mix(j.Lean, -0.45f, k);
            j.Nod = Mix(j.Nod, -0.35f, k);
            feel.Arms = Math.Max(feel.Arms, 45f);
            feel.Legs = Math.Max(feel.Legs, 45f);
        }
        if (g.Thud > 0f && g.Thud < TalonLandSeconds && m.Death == null)
        {
            // The landing: crushed down onto bent knees and forward, a hand down to the ground, and slowly up again.
            float t = g.Thud / TalonLandSeconds, k = t < 0.12f ? Ease(t / 0.12f) : 1f - Ease(Seg(t, 0.35f, 1f));
            j.Y -= 0.3f * leg * k;
            j.FootAZ = Mix(j.FootAZ, 0.12f * leg, k);
            j.FootBZ = Mix(j.FootBZ, -0.1f * leg, k);
            j.FootAX = Mix(j.FootAX, 0.08f * leg, k);
            j.FootBX = Mix(j.FootBX, -0.08f * leg, k);
            j.Lean = Mix(j.Lean, 0.65f, k);
            j.Nod = Mix(j.Nod, 0.3f, k);
            var brace = new ArmAt(-0.55f, 0.5f, 0.1f, 0.95f);
            SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, brace, k);
            feel.Legs = Math.Max(feel.Legs, 70f);
            feel.Body = Math.Max(feel.Body, 40f);
        }
    }

    /// <summary>The same for a unit drawn in parts on the older rig (<see cref="Joints"/>).</summary>
    private static void Talons(Rig rig, in Motion m, float time, int id, ref Joints j, ref Feel feel)
    {
        var g = m.Talons;
        float own = Chance(id, 11) * 6f;
        if (g.Held > 0f)
        {
            float k = Math.Clamp(g.Held, 0f, 1f), fight = Thrash(in g), clock = time * (1.4f + 1.6f * fight) + own;
            float la = MathF.Sin(clock * 3.4f), lb = MathF.Sin(clock * 3.4f + 2.6f);
            j.ArmA = Mix(j.ArmA, -2.7f + 0.25f * MathF.Sin(clock * 2.3f) * fight, k);
            j.ArmB = Mix(j.ArmB, -2.7f + 0.25f * MathF.Sin(clock * 2.3f + 2.1f) * fight, k);
            j.SpreadA = Mix(j.SpreadA, 0.3f, k);
            j.SpreadB = Mix(j.SpreadB, 0.3f, k);
            j.LegA = Mix(j.LegA, -0.6f * Math.Max(0f, la) * fight, k);
            j.LegB = Mix(j.LegB, -0.6f * Math.Max(0f, lb) * fight, k);
            j.Twist = Mix(j.Twist, 0.35f * MathF.Sin(clock * 1.3f) * fight, k);
            j.Nod = Mix(j.Nod, -0.5f, k);
        }
        if (g.Plunge > 0f)
        {
            float k = Math.Clamp(g.Plunge, 0f, 1f), a = MathF.Sin(time * 9f + own);
            j.ArmA = Mix(j.ArmA, -1.6f + 1.1f * a, k);
            j.ArmB = Mix(j.ArmB, -1.6f - 1.1f * a, k);
            j.SpreadA = Mix(j.SpreadA, 1.2f, k);
            j.SpreadB = Mix(j.SpreadB, 1.2f, k);
            j.LegA = Mix(j.LegA, -0.6f * a, k);
            j.LegB = Mix(j.LegB, 0.6f * a, k);
            j.Lean = Mix(j.Lean, -0.4f, k);
        }
        if (g.Thud > 0f && g.Thud < TalonLandSeconds && m.Death == null)
        {
            float t = g.Thud / TalonLandSeconds, k = t < 0.12f ? Ease(t / 0.12f) : 1f - Ease(Seg(t, 0.35f, 1f));
            j.Y -= 0.18f * rig.Size * k;
            j.LegA = Mix(j.LegA, -0.9f, k);
            j.LegB = Mix(j.LegB, 0.4f, k);
            j.Lean = Mix(j.Lean, 0.6f, k);
        }
        feel.Arms = Math.Max(feel.Arms, 30f);
    }
}
