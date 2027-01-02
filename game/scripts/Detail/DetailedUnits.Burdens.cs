using System;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// How goods go on foot. A worker (or a raider with its loot) carries what it has where a person would: a log or a bundle
/// of boards on the shoulder with a hand on it, a sack slung behind the shoulder on its cord, a dressed stone or a stack of
/// ingots in both arms, its tool put away. A miner has a basket on its back that fills as it digs and goes back to the
/// face empty. One with wings on its back carries everything before it in its arms.
///
/// Goods are stooped to and lifted, laid by on the ground while the hands are wanted for longer work (a tree to fell, a
/// site to build), thrown off at the store, and dropped where the bearer is struck down. The weight shows in how it
/// walks: leaning away from a log, bent under a sack or a full basket, leaning back against a stone.
///
/// A look only, close up; the rules know only how much of what a unit carries, and far away that is a plain box.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>What one on two legs carries, by how it is carried.</summary>
    public enum Burden { None, Log, Boards, Sack, Basket, Block, Ingots, Game }

    /// <summary>The model of all of them (scripts/restyle/machines.py's burden: the basket, then a part for each of the rest and for what is in the basket).</summary>
    private const string BurdenModel = "burden";

    /// <summary>Which of the model's loads (see <see cref="Machine.Loads"/>) a burden is; for a basket, what is in it.</summary>
    private static int LoadOf(Burden b) => b switch { Burden.Log => 0, Burden.Boards => 1, Burden.Sack => 2, Burden.Basket => 3, Burden.Block => 4, Burden.Ingots => 5, _ => 6 };
    private const int BurdenLoads = 7;

    /// <summary>How long (seconds) it takes to lift something onto the shoulder and to lay it by, and to be rid of one thrown off at the store.</summary>
    private const float LiftSeconds = 0.5f, LaySeconds = 0.42f, ThrownSeconds = 0.55f;

    /// <summary>How long it takes to get a deer up over the shoulders, and how much of that (0..1) it stoops to where the deer fell before it has hold of it.</summary>
    public const float GameSeconds = 1.05f, GameHold = 0.34f;

    /// <summary>How much bigger than one borne a deer is as it lies where it fell.</summary>
    private const float GameFell = 1.45f;

    /// <summary>What one carries, as last drawn.</summary>
    private sealed class BurdenState
    {
        public Burden Kind;
        public Color Color;
        /// <summary>How much of what it can carry that is, how far up off the ground it is (1 carried), and for a basket how far on its back.</summary>
        public float Amount, Up, On;
        /// <summary>Lying on the ground, left alone: where, and the way it lies.</summary>
        public bool Resting;
        public Vector3 Rest;
        public float RestYaw, RestOver;
        /// <summary>How far each hand is on it, and where on it they go, from the bearer's feet in its own frame.</summary>
        public float HoldFree, HoldWeapon;
        public Vector3 GripFree, GripWeapon;
        /// <summary>Seconds since it threw something off.</summary>
        public float Heaved = 9f;
        /// <summary>Where it was last drawn, and how turned.</summary>
        public Vector3 At, Was;
        public M3 Turn = M3.Identity;
        /// <summary>One let go of: thrown off at the store or dropped, and falling.</summary>
        public Loose? Loose;
        public int Frame = -10;
    }

    /// <summary>Goods in the air, or lying where they were dropped.</summary>
    private sealed class Loose
    {
        public Burden Kind;
        public Color Color;
        public float Size, Age, Spin;
        public Vector3 At, Vel, Axis;
        public Quaternion Turn;
        public bool Thrown, Landed;
    }

    // What they were seen doing (for scripted tests).
    private int _burdensNow, _burdens, _lifted, _laidBy, _thrownOff, _letFall;
    private readonly int[] _borne = new int[BurdenLoads + 1];

    /// <summary>
    /// For scripted tests: the goods carried on foot drawn in the last frame; and since the start those lifted, laid by for
    /// a while, thrown off at a store and let fall by one struck down, and how many of each kind were taken up or came into view.
    /// </summary>
    public string DescribeBurdens() =>
        $"burdens={_burdens} burdens_lifted={_lifted} burdens_laid_by={_laidBy} burdens_thrown={_thrownOff} burdens_dropped={_letFall} "
        + $"logs_borne={_borne[1]} boards_borne={_borne[2]} sacks_borne={_borne[3]} baskets_borne={_borne[4]} blocks_borne={_borne[5]} ingots_borne={_borne[6]} deer_borne={_borne[7]}";

    private void BeginBurdens() => (_burdens, _burdensNow) = (_burdensNow, 0);

    /// <summary>Whether <paramref name="model"/> this far (squared, metres) from the camera shows what it carries in its hands and on its back; a plain box does where it does not.</summary>
    public bool Carries(string model, float distanceSquared) =>
        Sculpted.Machines && RigOf(model) is { Skel: { Rider: < 0 } sk } rig && sk.HasArm[0] && sk.HasArm[1] && sk.Chest >= 0
        && LevelAt(rig, distanceSquared) is { Skinned: true } && RigOf(BurdenModel) is { Machine.Loads.Length: BurdenLoads };

    /// <summary>Whether <paramref name="kind"/> is carried in both arms before the body, and whether it is worn on the back.</summary>
    private static bool Before(Skel sk, Burden kind) => kind is Burden.Block or Burden.Ingots || sk.Winged && kind != Burden.None;
    private static bool Worn(Skel sk, Burden kind) => kind == Burden.Basket && !sk.Winged;

    private static bool Burdened(Puppet puppet, in Motion m) =>
        Sculpted.Machines && (m.Burden != Burden.None || puppet.Burden is { } s && (s.Kind != Burden.None || s.Loose != null || s.Heaved < 1f));

    /// <summary>Whether one with bones <paramref name="sk"/> has to put away what is in its hands for what it carries.</summary>
    private bool HandsFull(Skel sk, in Motion m, int id)
    {
        if (!Sculpted.Machines || m.Burden == Burden.None && m.Death == null) return false;
        var s = _puppets.TryGetValue(id, out var puppet) && puppet.Frame >= _frameNo - 1 ? puppet.Burden : null;
        var kind = s?.Kind ?? m.Burden;
        if (kind == Burden.None || Worn(sk, kind) || kind != Burden.Game && !Before(sk, kind) && sk.Item[1 - sk.Weapon] != Held.Rod) return false;
        return s != null ? !s.Resting : !m.LaidBy;
    }

    /// <summary>Whether two rigs are of one model, though one has its hands empty: it goes on from the pose it is in.</summary>
    private static bool Same(Rig? a, Rig b) => a == b || a != null && a.Skel != null && b.Skel != null && a.Model == b.Model;

    /// <summary>What a size the goods are for one of this height (1 for a man).</summary>
    private static float SizeFor(Skel sk) => Math.Clamp(sk.Height / U(0f, 64f, 0f).Y, 0.78f, 1.12f);

    /// <summary>
    /// Where <paramref name="kind"/> is carried, as its bearer stands (metres, in its own frame): where the goods' own
    /// place goes, and where on them its free and its weapon hand are.
    /// </summary>
    private static Vector3 BorneAt(Skel sk, Burden kind, float k, out Vector3 free, out Vector3 weapon)
    {
        const float u = Sculpt.UnitSize;
        float q = k * u;
        int side = 1 - sk.Weapon;
        float x = SideOf(side);
        var top = sk.ShoulderTop[side];
        if (Before(sk, kind))
        {
            // In both arms, against the belly.
            var hold = new Vector3(sk.Waist.X, sk.Waist.Y + 4f * q, sk.BellyZ + 0.5f * u);
            var (at, wide, under, ahead) = kind switch
            {
                Burden.Log or Burden.Boards => (hold + new Vector3(0f, -1f * q, 5.5f * q), 8f, -1.2f, 1f),
                Burden.Sack => (hold + new Vector3(0f, 13f * q, 9f * q), 7f, -19f, 1.5f),
                Burden.Basket => (hold, 8.5f, -3f, 9f),
                Burden.Game => (hold + new Vector3(0f, 1f * q, 9f * q), 9f, -2f, 2f),
                _ => (hold, 8.6f, -4.5f, 6f),
            };
            (free, weapon) = (at + new Vector3(x * wide, under, ahead) * q, at + new Vector3(-x * wide, under, ahead) * q);
            return at;
        }
        switch (kind)
        {
            case Burden.Sack:
                // Behind the shoulder, its cord in the hand before it.
                free = weapon = new Vector3(top.X - x * 2f * q, top.Y - 5f * q, Math.Max(top.Z, sk.Breast.Z) + 4f * q);
                return new Vector3(Mix(sk.Neck.X, top.X, 0.5f), top.Y - 1f * q, sk.BackZ - 7.5f * q);
            case Burden.Game:
                // Over both shoulders behind the neck, a hand on its legs before each.
                var nape = new Vector3(sk.Neck.X, sk.Neck.Y - 3f * q, Math.Min(sk.Neck.Z - 3.5f * q, sk.BackZ + 5f * q));
                (free, weapon) = (nape + new Vector3(x * 10.5f, -10f, 11f) * q, nape + new Vector3(-x * 10.5f, -10f, 11f) * q);
                return nape;
            case Burden.Basket:
                // The hand at the strap.
                free = weapon = new Vector3(Mix(sk.Neck.X, top.X, 0.75f), sk.Neck.Y - 11f * q, sk.Breast.Z + 2.5f * q);
                return new Vector3(sk.Neck.X, Mix(sk.Waist.Y, sk.Neck.Y, 0.45f), sk.BackZ + 0.8f * u);
            default:
                // On the shoulder, clear of the head.
                float half = (kind == Burden.Log ? 4.8f : 4.6f) * q;
                var on = new Vector3(sk.Neck.X + x * Math.Max(Math.Abs(top.X - sk.Neck.X) * 0.95f, sk.HeadSide[side] + half), top.Y - 0.7f * u, top.Z + 1f * u);
                free = weapon = on + new Vector3(x * 2.5f, 0.5f, 11f) * q;
                return on;
        }
    }

    /// <summary>How high its own place is over the ground when <paramref name="kind"/> stands on it, and when it lies there dropped.</summary>
    private static float StandsAt(Burden kind) => kind switch { Burden.Sack => 25.5f, Burden.Basket => 16f, Burden.Block => 6.5f, Burden.Ingots => 6f, Burden.Game => 5f, _ => 0f };

    /// <summary>
    /// Steps what the unit drawn as <paramref name="puppet"/> carries, and bends the pose it aims for
    /// (<paramref name="j"/>) to it.
    /// </summary>
    private void StepBurden(Skel sk, Puppet puppet, in Motion m, Vector3 pos, float yaw, float phase, int id, bool fresh, bool again, ref Pose j, ref Feel feel)
    {
        var s = puppet.Burden ??= new BurdenState();
        // One with nothing to carry till now has it still to lift.
        if (!fresh && s.Frame < _frameNo - 1) (s.Kind, s.Loose, s.Heaved, s.Resting, s.HoldFree, s.HoldWeapon, s.Was) = (Burden.None, null, 9f, false, 0f, 0f, pos);
        s.Frame = _frameNo;
        float k = SizeFor(sk), dt = _delta, x = SideOf(1 - sk.Weapon);
        if (!again && m.Death != null)
        {
            // Struck down: a basket stays on its back, anything else falls out of its hands.
            if (fresh) (s.Kind, s.Loose) = (Burden.None, null);
            if (s.Kind != Burden.None && !Worn(sk, s.Kind))
            {
                LetGo(s, k, thrown: false, (pos - s.Was) / dt * 0.5f + M3.Heading(yaw).Of(x * 0.7f, 0.5f, 0.35f), id);
                _letFall++;
                s.Kind = Burden.None;
            }
            (s.HoldFree, s.HoldWeapon) = (0f, 0f);
            StepLoose(s, k, pos, dt);
            s.Was = pos;
            return;
        }
        if (!again)
        {
            var root = M3.Heading(yaw);
            var before = pos + root.Of(new Vector3(x * 7f, 0f, 15f) * k * Sculpt.UnitSize);
            var wants = m.Burden;
            if (m.Load > 0f) s.Color = m.LoadColor;
            if (fresh)
            {
                bool laid = m.LaidBy && wants != Burden.None && !Worn(sk, wants);
                (s.Kind, s.Amount, s.Up, s.On, s.Resting, s.Loose, s.Heaved) = (wants, m.Load, laid ? 0f : 1f, 1f, laid, null, 9f);
                (s.Rest, s.RestYaw) = (before, yaw + x * 0.5f);
                (s.HoldFree, s.HoldWeapon) = (0f, 0f);
                s.Was = pos;
                if (wants != Burden.None) _borne[(int)wants]++;
            }
            var moved = (pos - s.Was) / dt;
            s.Heaved += dt;
            // Handed over: thrown off, or a basket tipped out and, once there is no more to dig, taken off.
            if (s.Kind != Burden.None && s.Kind != wants)
            {
                if (Worn(sk, s.Kind))
                {
                    if (s.Amount > 0.15f && s.Heaved > 1f) (s.Heaved, _thrownOff) = (0f, _thrownOff + 1);
                    s.On -= dt / 0.2f;
                    if (s.On <= 0f || wants != Burden.None) s.Kind = Burden.None;
                }
                else
                {
                    bool up = s.Up > 0.3f;
                    LetGo(s, k, thrown: true, !up ? Vector3.Zero : moved * 0.4f + (s.Kind == Burden.Game ? root.Of(x * 1.1f, 1.7f, 1.5f) : root.Of(0f, 1.3f, 1.7f)), id);
                    if (up) (s.Heaved, _thrownOff) = (0f, _thrownOff + 1);
                    s.Kind = Burden.None;
                }
            }
            else if (s.Kind == Burden.Basket && m.Load <= 0f && s.Amount > 0.15f && s.Heaved > 1f) (s.Heaved, _thrownOff) = (0f, _thrownOff + 1);
            if (s.Kind == Burden.None && wants != Burden.None)
            {
                (s.Kind, s.Amount, s.Up, s.On, s.Resting) = (wants, wants == Burden.Basket ? 0f : m.Load, 0f, 0f, false);
                // A kill from where it fell.
                (s.Rest, s.RestYaw, s.RestOver) = wants == Burden.Game && m.Hunt.Kill != Vector3.Zero ? (m.Hunt.Kill, m.Hunt.KillYaw, m.Hunt.KillOver) : (before, yaw + x * 0.5f, 0f);
                _borne[(int)wants]++;
                if (!Worn(sk, wants)) _lifted++;
            }
            s.Amount = Mathf.MoveToward(s.Amount, s.Kind == wants ? m.Load : 0f, dt * (m.Load < s.Amount ? 7f : 3f));
            if (Worn(sk, s.Kind))
            {
                (s.Up, s.Resting) = (1f, false);
                if (s.Kind == wants) s.On = Math.Min(1f, s.On + dt / 0.2f);
            }
            else if (s.Kind != Burden.None)
            {
                bool down = m.LaidBy || m.AtWork && Before(sk, s.Kind) && s.Kind != Burden.Log;
                if (down)
                {
                    if (s.Up >= 1f) (s.Rest, s.RestYaw) = (before, yaw + x * 0.5f);
                    s.Up = Math.Max(0f, s.Up - dt / LaySeconds);
                    if (s.Up <= 0f && !s.Resting) (s.Resting, _laidBy) = (true, _laidBy + 1);
                }
                else
                {
                    if (s.Resting) (s.Resting, _lifted) = (false, _lifted + 1);
                    s.Up = Math.Min(1f, s.Up + dt / (s.Kind == Burden.Game ? GameSeconds : LiftSeconds));
                    // Scooped up in passing if it is on its way already.
                    if (s.Up < 1f && s.Kind != Burden.Game) s.Rest = s.Rest.Lerp(before, 1f - MathF.Exp(-9f * dt));
                }
            }
            StepLoose(s, k, pos, dt);
            // Both hands to it as it is lifted and laid down; carried, the free one, or both for what is in its arms.
            bool stooping = s.Kind != Burden.None && !Worn(sk, s.Kind) && !s.Resting && s.Up < 1f, both = Before(sk, s.Kind) || s.Kind == Burden.Game;
            float free = s.Kind == Burden.None || s.Resting ? 0f
                : Worn(sk, s.Kind) ? sk.Item[1 - sk.Weapon] == Held.Nothing && !m.AtWork ? 0.9f * Math.Clamp(m.Stride, 0f, 1f) * Seg(s.Amount, 0.2f, 0.5f) : 0f
                : 1f;
            float weapon = s.Kind == Burden.None || s.Resting || Worn(sk, s.Kind) ? 0f : both ? 1f : stooping && s.Up < 0.7f ? 0.6f : 0f;
            (s.HoldFree, s.HoldWeapon) = (Mathf.MoveToward(s.HoldFree, free, dt * 8f), Mathf.MoveToward(s.HoldWeapon, weapon, dt * 7f));
            s.Was = pos;
        }

        // How it bears it: the pose it would have, bent to the weight.
        float leg = sk.LegLength, walk = Math.Clamp(m.Stride, 0f, 1f);
        if (s.Kind != Burden.None)
        {
            bool worn = Worn(sk, s.Kind), before = Before(sk, s.Kind);
            float up = Ease(s.Up) * (worn ? s.On : 1f), weight = 0.55f + 0.45f * s.Amount, w = up * weight * (1f - 0.6f * m.Fight);
            if (worn)
            {
                j.Lean += (0.04f + 0.20f * s.Amount) * up * (1f - 0.7f * m.Fight);
                j.Nod -= (0.03f + 0.12f * s.Amount) * up * (1f - 0.7f * m.Fight);
                j.Y -= 0.03f * leg * w;
            }
            else if (before)
            {
                // Its back hollowed against the weight, its hips under it, rocking from foot to foot.
                j.Lean -= (0.10f + 0.10f * walk) * w;
                j.Nod += 0.10f * w;
                j.Z += 0.03f * sk.Height * w;
                j.Y -= 0.05f * leg * w;
                j.Roll += 0.05f * MathF.Sin(phase) * walk * w;
            }
            else if (s.Kind == Burden.Game)
            {
                // Bowed under it, its head thrust out from beneath, its feet wide, and a heave from side to side as it goes.
                j.Lean += (0.20f + 0.07f * walk) * w;
                j.Nod -= 0.16f * w;
                j.Y -= 0.07f * leg * w;
                j.FootAX += 0.07f * leg * w;
                j.FootBX += 0.07f * leg * w;
                j.Roll += 0.07f * MathF.Sin(phase) * walk * w;
                j.X += 0.03f * leg * MathF.Sin(phase) * walk * w;
            }
            else if (s.Kind == Burden.Sack)
            {
                j.Lean += 0.20f * w;
                j.Nod -= 0.13f * w;
                j.Twist -= x * 0.10f * w;
                j.Y -= 0.05f * leg * w;
            }
            else
            {
                // Its body thrown out from under the log, its head out of the way.
                j.Roll += x * 0.08f * w;
                j.Tilt += x * 0.13f * w;
                j.Turn -= x * 0.08f * w * walk;
                j.X -= x * 0.05f * leg * w;
                j.Y -= 0.04f * leg * w;
            }
            // Bent down to it.
            float bend = worn || s.Resting ? 0f : s.Kind == Burden.Game ? 1f - Seg(s.Up, GameHold, 0.9f) : 1f - Seg(s.Up, 0.15f, 0.8f);
            if (bend > 0f)
            {
                bend = Ease(bend);
                j.Lean += 0.62f * bend;
                j.HipLean += 0.38f * bend;
                j.Nod -= 0.35f * bend;
                j.Y -= 0.30f * leg * bend * (1f - 0.5f * walk);
                j.Turn *= 1f - bend;
                (feel.Body, feel.Root) = (Math.Max(feel.Body, 22f), Math.Max(feel.Root, 26f));
            }
        }
        // Throwing off what it had: the body goes after it.
        if (s.Heaved < 0.5f)
        {
            float heave = MathF.Sin(MathF.PI * Math.Min(1f, s.Heaved / 0.42f));
            j.Lean += 0.38f * Math.Max(0f, heave);
            j.Y -= 0.05f * leg * Math.Max(0f, heave);
            j.ArmA = Mix(j.ArmA, -1.25f, Math.Max(0f, heave));
            j.ReachA = Mix(j.ReachA, 0.95f, Math.Max(0f, heave));
            (feel.Body, feel.Arms) = (Math.Max(feel.Body, 24f), Math.Max(feel.Arms, 26f));
        }
    }

    /// <summary>Lets go of what <paramref name="s"/> carries, to fly at <paramref name="vel"/>.</summary>
    private static void LetGo(BurdenState s, float k, bool thrown, Vector3 vel, int id) => s.Loose = new Loose
    {
        Kind = s.Kind, Color = s.Color, Size = SizeOf(s.Kind, s.Amount) * k, Thrown = thrown, At = s.At, Vel = vel, Turn = s.Turn.Quat(),
        Axis = s.Turn.Of(1f, 0f, 0f), Spin = thrown ? 4.5f : (Chance(id, 77) - 0.5f) * 5f,
    };

    /// <summary>How big goods of <paramref name="kind"/> are for how much of them there is (0..1).</summary>
    private static float SizeOf(Burden kind, float amount) => kind is Burden.Basket or Burden.Game ? 1f : kind is Burden.Block or Burden.Ingots ? 0.86f + 0.14f * amount : 0.74f + 0.26f * amount;

    /// <summary>Steps the goods it let go of: down onto the ground, where those thrown off at a store are taken in at once.</summary>
    private void StepLoose(BurdenState s, float k, Vector3 pos, float dt)
    {
        if (s.Loose is not { } l) return;
        l.Age += dt;
        if (l.Thrown && l.Age >= ThrownSeconds)
        {
            s.Loose = null;
            return;
        }
        l.Vel.Y -= 9.8f * dt;
        l.At += l.Vel * dt;
        // A sack lands on its side, the rest flat.
        float lies = (l.Kind == Burden.Sack ? 8.5f : l.Kind == Burden.Basket ? 11f : StandsAt(l.Kind)) * Sculpt.UnitSize * l.Size;
        float floor = GroundBy(l.At, pos) + lies;
        if (l.At.Y <= floor)
        {
            l.At.Y = floor;
            l.Landed = true;
            l.Vel = new Vector3(l.Vel.X, Math.Abs(l.Vel.Y) > 0.7f ? -0.22f * l.Vel.Y : 0f, l.Vel.Z) * 0.55f;
            l.Spin *= 0.5f;
        }
        if (!l.Landed)
        {
            if (l.Spin != 0f) l.Turn = new Quaternion(l.Axis.Normalized(), l.Spin * dt) * l.Turn;
            return;
        }
        var ahead = new Basis(l.Turn).Z;
        var flat = M3.Heading(MathF.Atan2(ahead.X, ahead.Z));
        if (l.Kind is Burden.Sack or Burden.Basket) flat.TurnX(MathF.PI / 2f);
        var to = flat.Quat();
        l.Turn = l.Turn.Normalized().Slerp(to, 1f - MathF.Exp(-14f * dt)).Normalized();
    }

    /// <summary>How high the ground is at <paramref name="at"/>, from one who stands on it at <paramref name="pos"/>.</summary>
    private float GroundBy(Vector3 at, Vector3 pos) => pos.Y + (Ground != null ? Math.Clamp(Ground(new Vector3(at.X, pos.Y, at.Z)) - Ground(pos), -1f, 1f) : 0f);

    /// <summary>Puts its hands on what it carries (<see cref="_held"/>, <see cref="_onChest"/>).</summary>
    private void GripBurden(Skel sk, BurdenState s, Vector3 pos, float yaw)
    {
        if (s.HoldFree <= 0f && s.HoldWeapon <= 0f || s.Kind == Burden.None) return;
        BorneAt(sk, s.Kind, SizeFor(sk), out var free, out var weapon);
        var root = M3.Heading(yaw);
        // Where the grips were last frame, as it has moved since; once it is up, on the chest exactly.
        var (a, b) = (pos + root.Of(s.GripFree), pos + root.Of(s.GripWeapon));
        float share = s.GripFree == Vector3.Zero ? 1f : Seg(s.Up, 0.75f, 1f);
        _held = sk.Weapon == 1 ? (a, b, s.HoldFree, s.HoldWeapon) : (b, a, s.HoldWeapon, s.HoldFree);
        _onChest = sk.Weapon == 1 ? (free, weapon, share, share) : (weapon, free, share, share);
    }

    /// <summary>Part of the way from <paramref name="a"/> to <paramref name="b"/>.</summary>
    private static M3 Between(in M3 a, in M3 b, float t) => t <= 0f ? a : t >= 1f ? b : M3.FromQuat(a.Quat().Normalized().Slerp(b.Quat().Normalized(), t));

    /// <summary>
    /// Draws what the unit just placed carries (<paramref name="hands"/>: where its chest and hands are), and what it let
    /// go of.
    /// </summary>
    private void AddBurden(Skel sk, Level bearer, Puppet puppet, in Motion m, in Hands hands, Vector3 pos, float yaw, Color team, bool again)
    {
        var s = puppet.Burden!;
        if (!bearer.Skinned || RigOf(BurdenModel) is not { Machine: { Loads.Length: BurdenLoads } c } rig || (bearer.Near ? rig.Levels[0] : rig.Levels[1]) is not { Skinned: true } level) return;
        float k = SizeFor(sk), u = Sculpt.UnitSize;
        if (s.Loose is { } l)
        {
            float size = l.Size * (l.Thrown ? 1f - Seg(l.Age, 0.62f * ThrownSeconds, ThrownSeconds) : 1f);
            Goods(level, c, l.Kind, l.At, M3.FromQuat(l.Turn.Normalized()), size, l.Size / k, l.Color, team);
        }
        if (s.Kind == Burden.None) return;
        _burdensNow++;
        var kind = s.Kind;
        var root = M3.Heading(yaw);
        int side = 1 - sk.Weapon;
        float x = SideOf(side);
        var chest = hands.Chest;
        var waist = hands.Waist;
        Vector3 On(Vector3 rest) => waist + chest.Of(rest - sk.Waist);
        var at = On(BorneAt(sk, kind, k, out var free, out var weapon));
        bool worn = Worn(sk, kind), before = Before(sk, kind);
        // As it is borne: with the chest it lies on, but not tipped all the way as that bends.
        if (worn && sk.BasketSize > 0f)
        {
            // A basket of its own: only what goes into it.
            Heap(level, c, On(sk.Basket), chest, sk.BasketSize, s.Amount, s.Color);
            (s.At, s.Turn) = (at, chest);
            return;
        }
        var turn = Between(in root, in chest, worn || m.Death != null ? 1f : kind == Burden.Sack ? 0.35f : 0.55f);
        float sway = MathF.Sin(puppet.Phase * 2f) * Math.Clamp(m.Stride, 0f, 1f);
        if (before)
        {
            if (kind is Burden.Log or Burden.Boards) turn.TurnY(MathF.PI / 2f);
            else if (kind == Burden.Basket) turn.TurnY(MathF.PI);
        }
        else if (kind == Burden.Sack)
        {
            // It hangs, and swings with the step.
            turn.TurnX(0.10f + 0.07f * sway);
            turn.TurnZ(0.08f * MathF.Sin(puppet.Phase) * Math.Clamp(m.Stride, 0f, 1f));
        }
        else if (kind is Burden.Log or Burden.Boards)
        {
            turn.TurnY(x * 0.07f);
            turn.TurnX(-0.07f + 0.035f * sway);
        }
        bool game = kind == Burden.Game;
        // Still what fell there (UnitRenderer.Hunters.cs), until it has hold of it.
        if (game && s.Up < GameHold && !s.Resting && m.Hunt.Kill != Vector3.Zero)
        {
            var fell = m.Hunt.Kill;
            if (!again) s.GripFree = s.GripWeapon = root.T().Of(new Vector3(fell.X, GroundBy(fell, pos) + 6f * k * u, fell.Z) - pos);
            return;
        }
        float e = Ease(Seg(s.Up, game ? GameHold : 0.12f, 1f));
        if (e < 1f)
        {
            // On the ground, or on its way between that and there: up before the body, and over onto the shoulder.
            var lies = s.Rest;
            lies.Y = GroundBy(lies, pos) + StandsAt(kind) * u * k * SizeOf(kind, s.Amount);
            float over = MathF.Sin(MathF.PI * e);
            // (A deer, swung up past one shoulder and over the head.)
            at = lies.Lerp(at, e) + (game ? root.Of(x * 7f * over * k * u, 13f * over * k * u, 9f * over * k * u) : root.Of(0f, 3f * over * k * u, 8f * over * k * u));
            var lying = M3.Heading(s.RestYaw);
            if (game)
            {
                // Brought round level before its breast first, legs to the ground, and from there up and over.
                float round = Math.Min(1f, e * 2f);
                lying = M3.Heading(Mathf.LerpAngle(s.RestYaw, yaw, round));
                lying.TurnX(s.RestOver * (1f - 0.7f * round));
                turn = Between(in lying, in turn, Math.Max(0f, e * 2f - 1f));
            }
            else turn = Between(in lying, in turn, e);
        }
        if (!again)
        {
            (s.At, s.Turn) = (at, turn);
            // Where the hands take hold, turned with it.
            var home = BorneAt(sk, kind, k, out _, out _);
            var frame = Between(in root, in turn, before ? 0f : 1f);
            (s.GripFree, s.GripWeapon) = (root.T().Of(at + frame.Of(free - home) - pos), root.T().Of(at + frame.Of((before || game ? weapon : home + new Vector3(0f, 0f, -6f * k * u)) - home) - pos));
        }
        // (A deer as big as it was where it fell, and only as big as a man can bear by the time it is up.)
        if (game && e < 1f) k *= Mix(GameFell, 1f, e);
        Goods(level, c, kind, at, turn, k * (worn ? 0.3f + 0.7f * Math.Clamp(s.On, 0f, 1f) : SizeOf(kind, s.Amount)), s.Amount, s.Color, team);
        if (m.Death != null) return;
        if (kind == Burden.Sack && !before && s.Up > 0.7f)
        {
            // Its cord: from its neck over the shoulder to the fist.
            var over = On(sk.ShoulderTop[side] + new Vector3(-x * 1.5f, 0.6f, -2f) * u);
            var front = On(sk.ShoulderTop[side] + new Vector3(-x * 2f, -0.6f, 4f) * u);
            LeadRope(at + turn.Of(0f, -2f * k * u, 0f), over);
            LeadRope(over, front);
            LeadRope(front, hands.Free);
        }
        else if (worn && s.On >= 1f)
        {
            // Its straps: over each shoulder, down the breast and back under the arm.
            var middle = BorneAt(sk, kind, k, out _, out _);
            for (int i = 0; i < 2; i++)
            {
                float o = SideOf(i);
                var top = sk.ShoulderTop[i];
                float wide = Mix(sk.Neck.X, top.X, 0.62f);
                var rim = On(new Vector3(sk.Neck.X + o * 6f * k * u, middle.Y + 6f * k * u, sk.BackZ - 0.5f * u));
                var over = On(new Vector3(wide, Mix(top.Y, sk.Neck.Y, 0.35f) + 0.8f * u, top.Z));
                var breast = On(new Vector3(wide, sk.Neck.Y - 9f * k * u, sk.Breast.Z + 0.7f * u));
                var under = On(new Vector3(Mix(sk.Neck.X, top.X, 0.95f), middle.Y - 6f * k * u, 0.5f * (sk.Breast.Z + sk.BackZ)));
                var foot = On(new Vector3(sk.Neck.X + o * 6f * k * u, middle.Y - 11f * k * u, sk.BackZ - 0.5f * u));
                LeadRope(rim, over);
                LeadRope(over, breast);
                LeadRope(breast, under);
                LeadRope(under, foot);
            }
        }
    }

    /// <summary>Draws goods of <paramref name="kind"/> of <paramref name="size"/> with their own place at <paramref name="at"/>, turned by <paramref name="turn"/>; a basket with <paramref name="amount"/> in it (0..1).</summary>
    private void Goods(Level level, Machine c, Burden kind, Vector3 at, M3 turn, float size, float amount, Color color, Color team)
    {
        if (size <= 0.01f) return;
        bool basket = kind == Burden.Basket;
        Piece(level, basket ? 0 : c.Loads[LoadOf(kind)], at, turn, size, basket ? team : color);
        if (basket) Heap(level, c, at, turn, size, amount, color);
    }

    /// <summary>Draws what is in a basket, its place at <paramref name="at"/>: low down for a little, heaped over the rim when it is full.</summary>
    private void Heap(Level level, Machine c, Vector3 at, M3 turn, float size, float amount, Color color)
    {
        if (amount <= 0.02f) return;
        Piece(level, c.Loads[LoadOf(Burden.Basket)], at + turn.Of(0f, -9f * size * Sculpt.UnitSize * (1f - Math.Min(1f, amount)), 0f), turn, size, color);
    }

    private void Piece(Level level, int part, Vector3 at, in M3 turn, float size, Color tint)
    {
        var t = M3.Cols(turn.Of(size, 0f, 0f), turn.Of(0f, size, 0f), turn.Of(0f, 0f, size));
        WriteSkinned(level.Parts[part], in t, at, tint, Quaternion.Identity);
        if (level.Shadow != null) WriteSkinned(level.Shadow[part], in t, at, tint, Quaternion.Identity);
    }
}
