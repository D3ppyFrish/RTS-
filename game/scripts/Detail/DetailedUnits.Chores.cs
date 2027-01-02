using System;
using Godot;
using Rts.Sim.Units;

namespace Rts.Game.Detail;

/// <summary>
/// What soldiers do between blows and after them, for those on two legs: a wound tied up on one knee, a torch carried to a
/// house and thrown onto its roof, a storehouse's door kicked in, a wood set alight, an old ruin gone over stone by stone, a
/// chest pried open, the find held up; on a wall, down behind the battlements between one shot and the next, or a hand over the eyes looking out.
/// Which of them one is at, and how far, comes from its caller (<c>UnitRenderer.Chores.cs</c>); what goes with it, the linen,
/// the torch, the dust, is drawn by <c>CombatRenderer.Chores.cs</c>.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>What a soldier has to do besides fighting (see <see cref="Motion.Chore"/>), each 0 to 1 unless it says so.</summary>
    public struct Chore
    {
        /// <summary>Down on one knee, tying up a wound; how far through winding the linen round it it is (0..1, and on to 2 as it pulls the knot tight); and where the wound is.</summary>
        public float Bind, Wound;
        public BodyPart Part;
        /// <summary>A lit torch held up in its free hand.</summary>
        public float Torch;
        /// <summary>The seconds since it began to throw that torch, 0 for one that does not.</summary>
        public float Hurl;
        /// <summary>The torch held down to what it sets alight.</summary>
        public float Kindle;
        /// <summary>The seconds to (below 0) or since a kick at a door, and how far it is at kicking at all.</summary>
        public float Kick, KickAt;
        /// <summary>Going over a ruin, and the seconds into its round of that (see <see cref="SearchRound"/>).</summary>
        public float Search, SearchAt;
        /// <summary>What it has found, held up.</summary>
        public float Found;
        /// <summary>On a knee at a treasure chest, heaving at its lid, and the seconds into one heave (see <see cref="PryRound"/>).</summary>
        public float Pry, PryAt;
        /// <summary>Down behind the battlements.</summary>
        public float Duck;
        /// <summary>A hand over its eyes, looking out.</summary>
        public float Watch;
        /// <summary>Both arms stretched and its back with them.</summary>
        public float Stretch;

        /// <summary>How far its weapon is stuck in the ground beside it, both hands wanted for what it is at.</summary>
        public readonly float Laid => Math.Min(1f, Bind + Search + Found + Pry);

        public readonly bool Any => Bind + Torch + Kindle + KickAt + Search + Found + Pry + Duck + Watch + Stretch + Hurl > 0f;
    }

    /// <summary>Seconds from the start of a throw to the torch leaving the hand, and to the arm being down again.</summary>
    public const float HurlRelease = 0.5f, HurlTime = 1.0f;

    /// <summary>Seconds of one round of searching: a stone heaved up and thrown aside (<see cref="SearchLift"/> to <see cref="SearchToss"/>), the ground brushed clear until <see cref="SearchStand"/>, and a look round.</summary>
    public const float SearchRound = 5.6f, SearchLift = 0.75f, SearchToss = 1.55f, SearchStand = 4.1f;

    /// <summary>Seconds from one heave at a chest's lid to the next, and when in it its weight comes onto it.</summary>
    public const float PryRound = 0.72f, PryHeave = 0.24f;

    /// <summary>Turns of linen a second, as a wound is bound.</summary>
    private const float WindsPerSecond = 1.25f;

    /// <summary>Whether <paramref name="model"/> has the bones for it: two legs and a free arm.</summary>
    public bool HasChores(string model) => RigOf(model) is { Fours: false, Tail: false, Skel: { HasLegs: true, Rider: < 0 } sk } && sk.HasArm[0] && sk.HasArm[1];

    /// <summary>Down on the knee of its weapon's side, the other foot planted before it.</summary>
    private static void OneKnee(Skel sk, float k, ref Pose j)
    {
        float leg = sk.LegLength;
        if (sk.Lead == 1 - sk.Weapon) { j.FootAZ += 0.34f * leg * k; j.FootBZ -= 0.44f * leg * k; j.FootBY += 0.05f * leg * k; }
        else { j.FootBZ += 0.34f * leg * k; j.FootAZ -= 0.44f * leg * k; j.FootAY += 0.05f * leg * k; }
        j.Y -= 0.48f * leg * k;
        j.Z -= 0.05f * leg * k;
        j.HipLean += 0.06f * k;
        j.X *= 1f - k;
        j.HipRoll *= 1f - 0.8f * k;
    }

    private static void FreeArm(ref Pose j, in ArmAt at, float w) =>
        SetArm(ref j.ArmA, ref j.SpreadA, ref j.SweepA, ref j.ReachA, ref j.ElbowA, ref j.AimA, ref j.BladeA, ref j.YawA, at, w);

    private static void WeaponArm(ref Pose j, in ArmAt at, float w) =>
        SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, at, w);

    /// <summary>Whether what one does with its hands now wants the weapon out of them.</summary>
    private static bool LaysBy(Rig rig, Skel sk, in Motion m) => m.Chore.Laid > 0f && m.Death == null && m.Down == null && !rig.Bare && rig.Skel != null && sk.Item[sk.Weapon] == Held.Rod && Sculpted.Rigs.ContainsKey(rig.Model);

    /// <summary>
    /// The hand that one of <paramref name="sk"/> does such things with (0 left, 1 right): its free one; for one with a shield on that
    /// arm its weapon hand, the weapon laid by; and for a wound in an arm, the other arm's.
    /// </summary>
    private static int WorkSide(Skel sk, int id, bool arm) => arm ? 1 - HurtSide(id, BodyPart.Arms) : sk.Item[1 - sk.Weapon] == Held.Shield ? sk.Weapon : 1 - sk.Weapon;

    /// <summary>Whether unit <paramref name="id"/>, of <paramref name="model"/>, has what it works with (the linen for a wound in an arm: <paramref name="arm"/>) in its weapon hand.</summary>
    public bool WorksWithWeaponHand(string model, int id, bool arm) => RigOf(model)?.Skel is { } sk && WorkSide(sk, id, arm) == sk.Weapon;

    private static void Arm(ref Pose j, Skel sk, int side, in ArmAt at, float w)
    {
        if (side == sk.Weapon) WeaponArm(ref j, at, w);
        else FreeArm(ref j, at, w);
    }

    /// <summary>
    /// The weapon of one with its hands full of something else (<see cref="Chore.Laid"/>): out of its fist and into the ground beside
    /// it, a blade or a bow on its tip, a spear or a staff on its butt; and back again as it gets up.
    /// </summary>
    private void AddLaid(Rig rig, Skel sk, Level level, in Chore c, in Hands hands, Vector3 grip, Vector3 pos, float yaw, Color team, int id)
    {
        if (RigOf(rig.Model + JustHeld) is not { } held || sk.Arm[sk.Weapon].Hand is not (>= 0 and var part)) return;
        var laid = level.Near ? held.Levels[0] : held.Levels[1];
        if (!laid.Skinned) return;
        var root = M3.Heading(yaw);
        float x = SideOf(sk.Weapon), h = sk.Height;
        bool up = Long(sk);
        var dir = root.Of(new Vector3(0.10f * x, up ? 1f : -1f, up ? -0.06f : 0.05f)).Normalized();
        var at = pos + root.Of(0.27f * h * x, 0f, 0.13f * h) - dir * (up ? -held.Butt + 0.02f * h : 0.88f * sk.ItemReach[sk.Weapon]);
        var turn = M3.FromQuat(Arc(root.Of(sk.ItemAxis[sk.Weapon]).Normalized(), dir, root.Of(1f, 0f, 0f))).Times(root);
        float w = Ease(Seg(c.Laid, 0.15f, 0.75f));
        var o = grip.Lerp(at, w);
        turn = Between(in hands.Held, in turn, w);
        var (stain, wash) = (_stain, _wash);
        if (_gore.Any) _stain = StainOf(sk.BoneOf[part], sk, in _gore, id);
        WriteSkinned(laid.Parts[part], in turn, o, team, Quaternion.Identity);
        if (laid.Shadow != null) WriteSkinned(laid.Shadow[part], in turn, o, team, Quaternion.Identity);
        (_stain, _wash) = (stain, wash);
    }

    private static void ChoreSkel(Skel sk, Rig rig, in Motion m, float time, int id, ref Pose j, ref Feel feel)
    {
        ref readonly var c = ref m.Chore;
        float leg = sk.LegLength, side = SideOf(sk.Weapon);
        bool armed = sk.Item[sk.Weapon] == Held.Rod && !rig.Bare, pole = armed && Long(sk), shield = sk.Item[1 - sk.Weapon] == Held.Shield;
        int hand = WorkSide(sk, id, false);
        float way = SideOf(hand);
        if (c.Duck > 0f)
        {
            // Knees bent deep, its back to the stones, its head kept under the top of them; up again for the shot.
            float d = Ease(c.Duck);
            j.Y -= 0.44f * leg * d;
            j.HipLean += 0.10f * d;
            j.Lean += 0.30f * d;
            j.Nod -= 0.12f * d;
            j.FootAZ += 0.16f * leg * d;
            j.FootBZ -= 0.16f * leg * d;
            j.FootAX += 0.06f * leg * d;
            j.FootBX += 0.06f * leg * d;
            (feel.Root, feel.Body) = (Math.Max(feel.Root, 15f), Math.Max(feel.Body, 15f));
        }
        if (c.Watch > 0f)
        {
            // From one side right round to the other, and a while at each.
            float w = Ease(c.Watch), look = MathF.Sin(time * 0.45f + id * 1.9f);
            look = MathF.Sign(look) * MathF.Pow(MathF.Abs(look), 0.45f);
            if (sk.Item[1 - sk.Weapon] != Held.Shield) FreeArm(ref j, new ArmAt(-2.25f, 0.42f, -0.72f, 0.60f, float.NaN, 0f, 0.55f), w);
            if (pole) WeaponArm(ref j, new ArmAt(-0.95f, 0.30f, 0.05f, 0.72f, -MathF.PI + 0.05f, 0.05f, 0.2f), w);
            j.Twist += 0.22f * look * w;
            j.Turn = Mix(j.Turn, 0.55f * look, w);
            j.Lean += 0.09f * w;
            j.Nod = Mix(j.Nod, -0.08f, w);
        }
        if (c.Stretch > 0f)
        {
            // Arms up and out, its back bent after them, a shake at the top of it.
            float s = Ease(c.Stretch), shake = 0.03f * MathF.Sin(time * 31f) * Smooth(0.8f, 1f, c.Stretch);
            if (sk.Item[1 - sk.Weapon] != Held.Shield) FreeArm(ref j, new ArmAt(-2.85f + shake, 0.55f, 0.20f, 0.98f, float.NaN, 0f, 0.1f), s);
            WeaponArm(ref j, new ArmAt(-2.55f - shake, 0.60f, 0.15f, 0.96f, armed ? -2.9f : float.NaN, 0.3f, 0.1f), s);
            j.Lean = Mix(j.Lean, -0.24f, s);
            j.HipLean -= 0.07f * s;
            j.Nod = Mix(j.Nod, -0.38f, s);
            j.Roll += 0.07f * MathF.Sin(time * 1.3f + id) * s;
            j.Y += 0.02f * leg * s;
        }
        if (c.Torch > 0f && c.Hurl <= 0f)
        {
            // Held up before its shoulder, clear of its face, as steady as its stride lets it.
            float t = Ease(c.Torch);
            FreeArm(ref j, new ArmAt(-1.45f + 0.05f * MathF.Sin(time * 3.1f + id), 0.42f, -0.05f, 0.66f, float.NaN, 0f, 0.35f), t);
        }
        if (c.Hurl > 0f && c.Hurl < HurlTime)
        {
            float t = c.Hurl, on = Smooth(0f, 0.12f, t) * (1f - Smooth(HurlTime - 0.25f, HurlTime, t));
            // Back behind the ear, the whole body turned after it; then the step, the shoulders, and last of all the arm.
            float back = Ease(Seg(t, 0f, 0.34f)), step = Ease(Seg(t, 0.28f, HurlRelease)), over = Ease(Seg(t, 0.38f, HurlRelease + 0.03f)), down = Ease(Seg(t, HurlRelease + 0.02f, HurlRelease + 0.26f));
            var at = ArmAt.Between(new ArmAt(-1.45f, 0.42f, -0.05f, 0.66f, float.NaN, 0f, 0.35f), new ArmAt(-2.75f, 0.62f, 0.75f, 0.74f, float.NaN, 0f, 0.5f), back);
            at = ArmAt.Between(at, new ArmAt(-2.05f, 0.12f, -0.12f, 1.0f, float.NaN, 0f, 0f), over);
            at = ArmAt.Between(at, new ArmAt(-0.55f, 0.02f, -0.70f, 0.86f, float.NaN, 0f, 0.1f), down);
            FreeArm(ref j, at, on);
            WeaponArm(ref j, new ArmAt(-1.05f + 0.55f * over, 0.45f, 0.1f + 0.3f * over, 0.72f), 0.7f * on);
            float turned = 0.62f * back - 1.15f * over;
            j.Twist = Mix(j.Twist, -side * turned, on);
            j.Turn = Mix(j.Turn, side * turned * 0.8f, on);
            j.Lean = Mix(j.Lean, -0.20f * back + 0.50f * over, on);
            j.Nod = Mix(j.Nod, -0.18f + 0.05f * over, on);
            j.HipTwist -= side * 0.25f * turned * on;
            bool leadFree = sk.Lead == 1 - sk.Weapon;
            // Off the foot under the throwing arm, onto the other.
            float fore = (-0.10f * back + 0.52f * step) * leg * on, lift = 0.14f * leg * MathF.Sin(MathF.PI * step) * on;
            if (leadFree) { j.FootBZ += fore; j.FootBY += lift; j.FootAZ -= 0.22f * leg * step * on; }
            else { j.FootAZ += fore; j.FootAY += lift; j.FootBZ -= 0.22f * leg * step * on; }
            j.Y -= 0.07f * leg * step * on;
            j.Z += 0.10f * leg * (step - 0.5f * back) * on;
            (feel.Body, feel.Arms, feel.Root) = (Math.Max(feel.Body, 24f), Math.Max(feel.Arms, 34f), Math.Max(feel.Root, 20f));
        }
        if (c.Kindle > 0f)
        {
            // Down on one knee with the fire held in under it, its face turned from the heat.
            float k = Ease(c.Kindle), poke = MathF.Sin(time * 1.9f + id);
            OneKnee(sk, k, ref j);
            FreeArm(ref j, new ArmAt(-1.18f + 0.07f * poke, 0.04f, -0.10f, 0.94f + 0.05f * poke, float.NaN, 0f, 0f), k);
            j.Lean += 0.26f * k;
            j.Turn = Mix(j.Turn, side * 0.42f, 0.7f * k);
            j.Nod += 0.10f * k;
        }
        if (c.KickAt > 0f)
        {
            // The knee up to its chest, the heel driven out through the door, its arms thrown wide to keep it standing.
            float w = Ease(c.KickAt), t = c.Kick;
            float knee = Ease(Seg(t, -0.42f, -0.14f)), out_ = Ease(Seg(t, -0.13f, 0f)), home = Ease(Seg(t, 0.16f, 0.52f));
            float up = (knee - home) * w, far = (out_ * (1f - home)) * w;
            bool leadFree = sk.Lead == 1 - sk.Weapon;
            float y = (0.34f * knee + 0.24f * out_) * (1f - home) * leg * w, z = (0.20f * knee + 0.62f * out_) * (1f - home) * leg * w;
            if (leadFree) { j.FootBY += y; j.FootBZ += z; } else { j.FootAY += y; j.FootAZ += z; }
            j.Lean = Mix(j.Lean, 0.10f - 0.42f * far - 0.06f * up, w);
            j.HipLean -= 0.16f * far;
            j.Z += 0.10f * leg * far;
            j.X -= side * 0.07f * leg * up;
            j.Twist -= side * 0.34f * far;
            j.Nod = Mix(j.Nod, 0.12f, w);
            FreeArm(ref j, new ArmAt(-0.95f - 0.25f * up, 0.45f + 0.45f * up, 0f, 0.72f), 0.8f * w);
            WeaponArm(ref j, new ArmAt(-0.75f + 0.5f * up, 0.35f + 0.55f * up, 0.25f * up, 0.76f), 0.8f * w);
            (feel.Root, feel.Body) = (Math.Max(feel.Root, 30f), Math.Max(feel.Body, 24f));
        }
        if (c.Search > 0f)
        {
            float w = Ease(c.Search), t = c.SearchAt;
            // A stone taken hold of, heaved up off the ground and thrown aside.
            float down = Ease(Seg(t, 0f, 0.5f)), heave = Ease(Seg(t, SearchLift, SearchToss - 0.18f)), cast = Ease(Seg(t, SearchToss - 0.18f, SearchToss + 0.16f));
            float stoops = (down - 0.55f * heave) * (1f - Ease(Seg(t, SearchToss, SearchToss + 0.35f)));
            float kneels = Ease(Seg(t, SearchToss + 0.25f, SearchToss + 0.75f)) * (1f - Ease(Seg(t, SearchStand - 0.15f, SearchStand + 0.4f)));
            float looks = Ease(Seg(t, SearchStand + 0.2f, SearchStand + 0.5f)) * (1f - Ease(Seg(t, SearchRound - 0.35f, SearchRound)));
            j.Y -= 0.46f * leg * stoops * w;
            j.Lean += 0.66f * stoops * w;
            j.HipLean += 0.34f * stoops * w;
            j.Nod -= 0.10f * stoops * w;
            j.FootAX += 0.10f * leg * stoops * w;
            j.FootBX += 0.10f * leg * stoops * w;
            float holds = Smooth(0f, 0.35f, t) * (1f - Smooth(SearchToss + 0.1f, SearchToss + 0.45f, t)) * w;
            if (holds > 0f)
            {
                var low = new ArmAt(-0.92f, 0.06f, -0.14f, 0.97f, float.NaN, 0f, 0f);
                var high = new ArmAt(-1.25f, 0.10f, -0.16f, 0.72f, float.NaN, 0f, 0.25f);
                var away = new ArmAt(-1.45f, 0.95f, 0.15f, 0.95f, float.NaN, 0f, 0f);
                var arm = ArmAt.Between(ArmAt.Between(low, high, heave), away, cast);
                Arm(ref j, sk, hand, arm, holds);
                if (!shield && !armed) Arm(ref j, sk, 1 - hand, arm with { Spread = arm.Spread * (1f - 1.6f * cast) }, holds);
                j.Twist += way * (0.75f * cast - 0.18f * heave) * holds;
                j.Turn += way * 0.3f * cast * holds;
            }
            if (kneels > 0f)
            {
                // On its knee, sweeping the dust off what was under it, its nose almost to the ground.
                float k = kneels * w, sweep = MathF.Sin(t * 7.5f);
                OneKnee(sk, k, ref j);
                j.Lean += 0.50f * k;
                j.Nod += 0.22f * k;
                j.Turn *= 1f - k;
                Arm(ref j, sk, hand, new ArmAt(-0.98f, 0.10f + 0.24f * sweep, -0.10f + 0.20f * sweep, 0.93f, float.NaN, 0f, 0f), k);
                j.Twist += way * 0.10f * sweep * k;
            }
            if (looks > 0f)
            {
                // Nothing: up again, a hand to the back of its neck, a look about for the next.
                float l = looks * w;
                Arm(ref j, sk, hand, new ArmAt(-2.55f, 0.50f, 0.25f, 0.52f, float.NaN, 0f, 0.8f), l);
                j.Turn = Mix(j.Turn, 0.65f * MathF.Sin((t - SearchStand) * 3.4f), l);
                j.Nod += 0.10f * l;
            }
            (feel.Body, feel.BodyDamp) = (Math.Clamp(feel.Body, 12f, 16f), Math.Max(feel.BodyDamp, 0.9f));
        }
        if (c.Pry > 0f)
        {
            // Both hands at the lid, its back into it: a heave, the shoulders up round its ears, and hold of it again.
            float w = Ease(c.Pry), heave = Ease(Seg(c.PryAt, PryHeave, PryHeave + 0.13f)) * (1f - Ease(Seg(c.PryAt, PryHeave + 0.25f, PryRound)));
            var arm = ArmAt.Between(new ArmAt(-0.96f, 0.05f, -0.20f, 0.95f, float.NaN, 0f, 0f), new ArmAt(-1.22f, 0.08f, -0.20f, 0.80f, float.NaN, 0f, 0.15f), heave);
            OneKnee(sk, w, ref j);
            Arm(ref j, sk, hand, arm, w);
            if (!shield) Arm(ref j, sk, 1 - hand, arm, w);
            j.Lean += (0.46f - 0.30f * heave) * w;
            j.HipLean += (0.10f - 0.08f * heave) * w;
            j.Y += 0.05f * leg * heave * w;
            j.Nod = Mix(j.Nod, 0.16f - 0.26f * heave, w);
            j.Turn *= 1f - w;
            (feel.Body, feel.Arms) = (Math.Max(feel.Body, 20f), Math.Max(feel.Arms, 24f));
        }
        if (c.Bind > 0f) Binding(sk, in m, time, id, ref j, ref feel);
        if (c.Found > 0f)
        {
            // Up over its head for all of them to see, and a shake of it.
            float f = Ease(c.Found), shake = MathF.Sin(time * 9f + id);
            Arm(ref j, sk, hand, new ArmAt(-2.95f + 0.05f * shake, 0.16f, 0.05f, 0.99f, float.NaN, 0f, 0f), f);
            j.Lean = Mix(j.Lean, -0.14f, f);
            j.Nod = Mix(j.Nod, -0.46f, f);
            j.Turn *= 1f - f;
            j.Twist += way * 0.16f * f;
            j.Y += 0.03f * leg * f;
        }
    }

    /// <summary>
    /// On one knee over a wound: the linen wound round it with the free hand, round and round, then pulled tight with a jerk.
    /// The hurt leg is the one put forward, a hurt arm is held across the knee, and for its head or its body both the hand
    /// and the linen go right round.
    /// </summary>
    private static void Binding(Skel sk, in Motion m, float time, int id, ref Pose j, ref Feel feel)
    {
        ref readonly var c = ref m.Chore;
        int hand = WorkSide(sk, id, c.Part == BodyPart.Arms);
        float w = Ease(c.Bind), leg = sk.LegLength, side = -SideOf(hand);
        float winds = Smooth(0f, 0.06f, c.Wound) * (1f - Smooth(0.94f, 1f, c.Wound)), tug = MathF.Sin(MathF.PI * Seg(c.Wound, 1f, 1.75f));
        var (sin, cos) = MathF.SinCos(time * MathF.Tau * WindsPerSecond);
        (sin, cos) = (sin * winds, cos * winds);
        OneKnee(sk, w, ref j);
        ArmAt to, pulled;
        // The other hand steadies it: on the knee, or with a shield on that arm, let down beside it.
        bool shield = sk.Item[1 - hand] == Held.Shield;
        var rest = shield ? new ArmAt(-0.42f, 0.42f, 0.05f, 0.90f, float.NaN, 0f, 0f) : new ArmAt(-0.85f, 0.10f, -0.25f, 0.84f, float.NaN, 0f, 0.1f);
        switch (c.Part)
        {
            case BodyPart.Head:
                to = new ArmAt(-2.30f + 0.16f * sin, 0.30f + 0.42f * cos, -0.55f + 0.50f * cos, 0.60f, float.NaN, 0f, 0.6f);
                pulled = new ArmAt(-2.05f, 0.85f, 0.1f, 0.80f, float.NaN, 0f, 0.3f);
                j.Lean += 0.12f * w;
                j.Nod = Mix(j.Nod, 0.30f, w);
                break;
            case BodyPart.Torso:
                to = new ArmAt(-0.72f + 0.10f * sin, 0.10f + 0.45f * cos, -0.55f + 0.85f * cos, 0.58f, float.NaN, 0f, 0.5f);
                pulled = new ArmAt(-0.85f, 0.80f, 0.15f, 0.78f, float.NaN, 0f, 0.2f);
                j.Lean += 0.08f * w;
                j.Nod = Mix(j.Nod, 0.48f, w);
                j.Twist += side * 0.16f * cos * w;
                break;
            case BodyPart.Arms:
                // The hurt arm out before it over the knee, the other going round it.
                rest = new ArmAt(-1.02f, 0.02f, -0.22f, 0.74f, float.NaN, 0f, 0.15f);
                to = new ArmAt(-1.02f + 0.20f * sin, 0.02f + 0.10f * cos, -0.52f + 0.10f * cos, 0.72f + 0.10f * cos, float.NaN, 0f, 0.3f);
                pulled = new ArmAt(-1.30f, 0.62f, 0f, 0.84f, float.NaN, 0f, 0.2f);
                j.Lean += 0.16f * w;
                j.Nod = Mix(j.Nod, 0.40f, w);
                j.Turn = Mix(j.Turn, side * 0.30f, w);
                break;
            default:
                // The thigh of the leg put forward.
                to = new ArmAt(-0.90f + 0.18f * sin, -0.02f + 0.20f * cos, -0.16f + 0.14f * cos, 0.84f - 0.05f * sin, float.NaN, 0f, 0.1f);
                pulled = new ArmAt(-1.05f, 0.62f, 0.05f, 0.92f, float.NaN, 0f, 0f);
                j.Lean += 0.34f * w;
                j.Nod = Mix(j.Nod, 0.42f, w);
                break;
        }
        j.Turn *= 1f - 0.6f * w * (c.Part == BodyPart.Arms ? 0f : 1f);
        Arm(ref j, sk, hand, ArmAt.Between(to, pulled, tug), w);
        Arm(ref j, sk, 1 - hand, rest, w);
        // The jerk goes through all of it, and its head goes back with the pain.
        j.Twist -= side * 0.20f * tug * w;
        j.Lean -= 0.10f * tug * w;
        j.Nod -= 0.34f * tug * w;
        (feel.Arms, feel.Body, feel.BodyDamp) = (Mix(feel.Arms, 18f, w), Mix(feel.Body, 12f, w), Math.Max(feel.BodyDamp, 0.9f));
    }
}
