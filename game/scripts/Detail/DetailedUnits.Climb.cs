using System;
using Godot;

namespace Rts.Game.Detail;

// Climbing: hand over hand up the rails of a ladder, a siege tower's timbers or a bare face, the feet going up rung after
// rung under it, over the edge at the top on its hands and a knee, and back first over it on the way down; in the air, a
// jump down off a ledge, and the landing, sunk down on bent knees. Where it is on its way is worked out by UnitRenderer
// (UnitRenderer.Climbs.cs); here is what its body does there. What it holds stays put while it holds it: each hand and
// foot takes its place by how high the climber is in the world, so none of them slides however fast it goes.
public partial class DetailedUnits
{
    /// <summary>A unit on its way up or down something (see <see cref="Motion.Climb"/>).</summary>
    public struct ClimbMotion
    {
        /// <summary>How far its hands and feet are on what it climbs (0..1).</summary>
        public float Grip;
        /// <summary>How high its feet are (in the world, metres), and how fast it goes up or, negative, down (metres a second).</summary>
        public float At, Pace;
        /// <summary>How far ahead of its middle what its hands hold is (metres), how high the edge it goes over is (in the world, metres), and whether there are rails to hold rather than a bare face.</summary>
        public float Ahead, Edge;
        public bool Rails;
        /// <summary>How far through going over the edge it is (0 not yet, 1 up).</summary>
        public float Over;
        /// <summary>How far off its feet it is, jumping down (0..1), and how much of a landing it still has to get up from (0..1).</summary>
        public float Air, Landed;
        /// <summary>How far down it ducks, on its way out under a lintel too low for it (0..1).</summary>
        public float Duck;
    }

    /// <summary>Whether <paramref name="model"/> climbs with hands and feet: a person, on bones, on two legs.</summary>
    public bool Climbs(string model) => ClimbsWith(RigOf(model)) != null;

    private static Skel? ClimbsWith(Rig? rig) =>
        rig is { Skel: { HasLegs: true } sk, Fours: false } && sk.HasArm[0] && sk.HasArm[1] ? sk : null;

    /// <summary>How tall <paramref name="model"/> stands (metres); a man's height for one that is not on bones.</summary>
    public float HeightOf(string model) => RigOf(model)?.Skel?.Height ?? 0.97f;

    /// <summary>How far <paramref name="model"/>'s middle keeps from what it climbs (metres).</summary>
    public float ClimbRoom(string model) => RigOf(model)?.Skel is { } sk ? Math.Clamp(Math.Max(0.19f * sk.Height, sk.BellyZ + 0.06f * sk.Height), 0.1f, 0.6f) : 0.2f;

    /// <summary>
    /// Where a hand or a foot is <paramref name="u"/> cycles up a climb, over the climber's feet: held still in the world
    /// for the first <paramref name="hold"/> of the cycle (so falling behind it from <paramref name="top"/>, as it goes up
    /// <paramref name="cycle"/> a cycle), then let go and brought up to the next hold; and how far off the face it is on
    /// the way (0..1).
    /// </summary>
    private static (float Up, float Off) Hold(float u, float cycle, float hold, float top)
    {
        u -= MathF.Floor(u);
        if (u < hold) return (top - u * cycle, 0f);
        float t = (u - hold) / (1f - hold), low = top - hold * cycle;
        return (Mathf.Lerp(low, top, Mathf.SmoothStep(0f, 1f, t)), MathF.Sin(MathF.PI * t));
    }

    /// <summary>How far up (its feet's height, metres) a whole cycle of both hands takes it, and the share of it each holds on for: longer reaches the faster it goes.</summary>
    private static (float Cycle, float Hold) ClimbGait(Skel sk, float pace)
    {
        float fast = Mathf.SmoothStep(0.5f, 1.8f, MathF.Abs(pace));
        return (sk.Height * Mix(0.46f, 0.8f, fast), Mix(0.62f, 0.4f, fast));
    }

    /// <summary>The pose of one climbing, jumping down or landing, over whatever else it is doing.</summary>
    private static void ClimbSkel(Skel sk, in Motion m, ref Pose j, ref Pose g, ref Feel feel)
    {
        ref readonly var c = ref m.Climb;
        float leg = sk.LegLength, h = sk.Height, wside = SideOf(sk.Weapon);
        float k = Math.Clamp(c.Grip, 0f, 1f);
        if (k > 0f)
        {
            // What the walk and the fight put into it, gone.
            Quiet(ref j, k);
            var (cycle, hold) = ClimbGait(sk, c.Pace);
            float u = c.At / cycle, on = k * (1f - Mathf.SmoothStep(0f, 0.45f, c.Over));
            // Hand and foot on opposite sides go up together.
            bool leads = sk.Lead == sk.Weapon;
            var a = Hold(u + (leads ? 0f : 0.5f), cycle, hold, 0.27f * h);
            var b = Hold(u + (leads ? 0.5f : 0f), cycle, hold, 0.27f * h);
            float ahead = Math.Max(0.05f, c.Ahead - 0.05f * h);
            (g.FootAY, g.FootAZ, g.FootAX) = ((a.Up + 0.02f * h) * on, (ahead * (1f - 0.55f * a.Off)) * on, -0.35f * sk.Stance * on);
            (g.FootBY, g.FootBZ, g.FootBX) = ((b.Up + 0.02f * h) * on, (ahead * (1f - 0.55f * b.Off)) * on, -0.35f * sk.Stance * on);
            // Its weight goes from side to side under the hand that holds, the shoulder on the reaching side going up.
            float side = MathF.Cos(MathF.Tau * (u + 0.5f - 0.5f * hold)) * wside * on;
            g.X = 0.035f * h * side;
            g.Twist = 0.16f * side;
            g.HipTwist = -0.12f * side;
            g.Roll = 0.1f * side;
            g.HipRoll = -0.08f * side;
            // Hips out a little, chest to the wall, its eyes on the way it is going.
            j.Lean = Mix(j.Lean, 0.12f, on);
            j.HipLean = Mix(j.HipLean, 0.04f, on);
            j.Z -= 0.02f * h * on;
            j.Nod = Mix(j.Nod, c.Pace < -0.2f ? 0.35f : -0.5f, on);
            j.Turn = Mix(j.Turn, c.Pace < -0.2f ? 0.5f * wside : 0f, on);
            // Up over the edge: down on its hands, one knee drawn up onto it, and up off it.
            if (c.Over > 0f)
            {
                float over = MathF.Sin(MathF.PI * Math.Clamp(c.Over, 0f, 1f));
                j.Lean += 0.6f * over;
                j.HipLean += 0.35f * over;
                j.Nod -= 0.5f * over;
                j.Y -= 0.32f * leg * over;
                j.FootAY += 0.42f * leg * over;
                j.FootAZ += 0.35f * leg * over;
                j.FootBZ -= 0.3f * leg * over;
                j.FootBY += 0.1f * leg * over;
            }
            // What is in its weapon hand points up past its shoulder, out of its way.
            var hang = new ArmAt(-2.5f, 0.2f, 0f, 0.8f, sk.Item[sk.Weapon] == Held.Rod ? -3.3f : float.NaN, 0.25f, 0.25f);
            SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, hang, k);
            SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, new ArmAt(-2.5f, 0.2f, 0f, 0.8f, float.NaN, 0f, 0.25f), k);
            Stiffen(ref feel);
        }
        if (c.Air > 0f)
        {
            // Off its feet: arms flung up and out for balance, knees drawn up, looking where it will land.
            float f = c.Air * (1f - k);
            Quiet(ref j, 0.7f * f);
            var flung = new ArmAt(-1.5f, 0.95f, 0.15f, 0.85f, float.NaN, 0f, 0.3f);
            SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, flung, f);
            SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, flung, f);
            j.FootAY += 0.44f * leg * f;
            j.FootAZ += 0.3f * leg * f;
            j.FootBY += 0.34f * leg * f;
            j.FootBZ -= 0.34f * leg * f;
            j.Lean = Mix(j.Lean, 0.22f, f);
            j.Nod = Mix(j.Nod, 0.4f, f);
            Stiffen(ref feel);
        }
        if (c.Landed > 0f)
        {
            // Down: the knees take it, a hand to the ground after a long one, and it comes up again.
            float d = MathF.Sin(MathF.PI * Math.Min(1f, 1.35f * c.Landed)) * Math.Min(1f, c.Landed + 0.35f);
            j.Y -= 0.42f * leg * d;
            j.HipLean += 0.3f * d;
            j.Lean += 0.42f * d;
            j.Nod -= 0.35f * d;
            j.FootAZ += 0.18f * leg * d;
            j.FootBZ -= 0.16f * leg * d;
            j.ArmA = Mix(j.ArmA, -0.5f, 0.7f * d);
            j.SpreadA = Mix(j.SpreadA, 0.6f, 0.7f * d);
            j.SpreadB = Mix(j.SpreadB, 0.6f, 0.5f * d);
            feel.Root = Math.Max(feel.Root, 40f);
        }
    }

    /// <summary>Takes <paramref name="k"/> of what a pose has beyond standing straight out of it.</summary>
    private static void Quiet(ref Pose j, float k)
    {
        float keep = 1f - Math.Clamp(k, 0f, 1f);
        (j.Lean, j.Twist, j.Roll, j.HipLean, j.HipTwist, j.HipRoll) = (j.Lean * keep, j.Twist * keep, j.Roll * keep, j.HipLean * keep, j.HipTwist * keep, j.HipRoll * keep);
        (j.FootAX, j.FootAY, j.FootAZ, j.FootBX, j.FootBY, j.FootBZ) = (j.FootAX * keep, j.FootAY * keep, j.FootAZ * keep, j.FootBX * keep, j.FootBY * keep, j.FootBZ * keep);
        (j.X, j.Y, j.Z, j.Yaw) = (j.X * keep, j.Y * keep, j.Z * keep, j.Yaw * keep);
        (j.Nod, j.Turn, j.Tilt) = (j.Nod * keep, j.Turn * keep, j.Tilt * keep);
        (j.Parry, j.Meet) = (j.Parry * keep, j.Meet * keep);
    }

    /// <summary>Puts a climber's hands where they hold on (<see cref="_held"/>), for one standing at <paramref name="pos"/> turned <paramref name="yaw"/>.</summary>
    private void GripFace(Skel sk, in ClimbMotion c, Vector3 pos, float yaw)
    {
        float k = c.Grip * (1f - Mathf.SmoothStep(0.55f, 0.9f, c.Over));
        if (k <= 0f) return;
        var (cycle, hold) = ClimbGait(sk, c.Pace);
        float u = c.At / cycle, h = sk.Height;
        var root = M3.Heading(yaw);
        Span<Vector3> at = stackalloc Vector3[2];
        for (int side = 0; side < 2; side++)
        {
            var (up, off) = Hold(u + (side == sk.Weapon ? 0f : 0.5f), cycle, hold, 1.1f * h);
            // The rails are as far apart as a ladder's are; on a bare face its hands go to either side of its shoulders.
            float out_ = c.Rails ? Math.Max(0.155f, 0.13f * h) : 0.2f * h, ahead = c.Ahead * (1f - 0.35f * off);
            // Nothing to hold above the edge: its hands go over it, and it pushes down on them as it comes up.
            float over = pos.Y + up - c.Edge - (c.Rails ? 0.06f : 0f);
            if (over > 0f)
            {
                up -= over;
                ahead += Math.Min(over, 0.16f * h);
            }
            at[side] = pos + root.Of(new Vector3(SideOf(side) * out_, up, ahead));
        }
        (_held.At0, _held.At1) = (_held.Hold0 > 0f ? _held.At0.Lerp(at[0], k) : at[0], _held.Hold1 > 0f ? _held.At1.Lerp(at[1], k) : at[1]);
        (_held.Hold0, _held.Hold1) = (Math.Max(_held.Hold0, k), Math.Max(_held.Hold1, k));
        (_onChest.Share0, _onChest.Share1) = (_onChest.Share0 * (1f - k), _onChest.Share1 * (1f - k));
    }
}
