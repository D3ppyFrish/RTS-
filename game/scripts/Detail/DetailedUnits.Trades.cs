using System;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// The tool for the job. Whatever a worker's model has in its hand, at a trade it takes up what that trade is done with:
/// an axe at a tree, a pick at rock, a spade in earth, a hammer at a building, a hoe, a scythe or a handful of seed in the
/// field, bare hands at a berry bush, a crowbar at what is to come down, a rod by the water, a saw, a mallet and chisel, a
/// trowel and a sapling, a brush, a hunter's bow. It puts the one away behind its hip as it takes out the other, carries the long ones over
/// its shoulder on the way, and works with them as a person would: its hands where they belong on the shaft, the head
/// coming down on what it works at, its whole body behind it (the motions: DetailedUnits.Labours.cs).
///
/// A look only, close up. The rules know a job and how long it takes; far away the old three motions do.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>Whether workers take up the tool for each trade and move as it asks (--trades=off).</summary>
    public static bool Trades = true;

    /// <summary>
    /// What one works with: its model's own tool (<see cref="None"/>), nothing (<see cref="Hands"/>), or one of the tools of
    /// scripts/restyle/machines.py's <c>tools</c>, in its order.
    /// </summary>
    public enum Tool
    {
        None, Hands, Axe, Pick, Hammer, Mallet, Spade, Clod, Hoe, Scythe, Crowbar, Rod, Float, Saw, Chisel, Brush, Trowel, Sapling, Sawhorse, Stone, FishCaught, Bow, Quiver, Sabre, Scabbard,
    }

    private const string ToolModel = "tools";
    private const int ToolCount = (int)Tool.Scabbard - (int)Tool.Axe + 1;

    /// <summary>How long (seconds) it takes to change one tool for another, and how long after its work is done it keeps the last.</summary>
    private const float SwapSeconds = 0.5f, KeepSeconds = 1.6f;

    /// <summary>Where on a tool (up its shaft and out towards its edge, sculpt units from its grip) it meets what it works at.</summary>
    private static Vector2 HeadOf(Tool t) => t switch
    {
        Tool.Axe => new(17.4f, 9.4f),
        Tool.Pick => new(16.6f, 14f),
        Tool.Hammer => new(12.5f, 6.2f),
        Tool.Mallet => new(12.5f, 5.4f),
        Tool.Spade => new(28f, 0.3f),
        Tool.Hoe => new(19.6f, 9.6f),
        Tool.Scythe => new(23f, 12f),
        Tool.Crowbar => new(20.4f, 6f),
        Tool.Rod => new(47f, 0.8f),
        Tool.Saw => new(17f, 6.6f),
        Tool.Brush => new(5.6f, 0f),
        Tool.Trowel => new(13.6f, -0.6f),
        _ => new(4f, 0f),
    };

    /// <summary>One too long to be let hang from the hand: carried over the shoulder.</summary>
    private static bool Shouldered(Tool t) => t is Tool.Axe or Tool.Pick or Tool.Spade or Tool.Hoe or Tool.Scythe or Tool.Crowbar or Tool.Rod;

    /// <summary>What one at work has in its hands, as last drawn.</summary>
    private sealed class TradeState
    {
        public Tool Held;
        /// <summary>How far through changing tools it is (0..1, 0 when it is not), and the seconds since it last had work for the one it has.</summary>
        public float Swap, Idle;
        /// <summary>The stance it is in at its work and how fast each number of it is moving, how far it is in it (0..1), and how far the tool is up on its shoulder when it is not.</summary>
        public Posture At, Vel;
        public float On, Up;
        /// <summary>Its tool as the hands hold it, on its chest: the way its shaft and its edge point, and how far that is so (or it goes as the hand does).</summary>
        public Vector3 Shaft, Edge;
        public float Firm, SlideNow;
        public int Blow = int.MinValue;
        /// <summary>Earth on the spade, and a clod of it in the air.</summary>
        public Vector3 Clod, ClodVel;
        public float ClodAge = 9f, ClodSpin;
        /// <summary>Whether its mallet is for a chisel, not for driving stakes in.</summary>
        public bool Carves;
        /// <summary>The bench it is at: where, which way it faces, and how far up it has come.</summary>
        public Tool Bench;
        public Vector3 BenchAt;
        public float BenchYaw, BenchUp;
        /// <summary>The last few saplings set: where, and the seconds since.</summary>
        public readonly Vector3[] Set = new Vector3[3];
        public readonly float[] SetAge = { 99f, 99f, 99f };
        public int SetNext;
        /// <summary>How far an arrow is out of a hunter's quiver (0..1).</summary>
        public float Nocked;
        public int Frame = -10;
    }

    // What they were seen doing (for scripted tests).
    private int _toolsNow, _toolsOut, _toolSwaps, _clodsThrown, _saplingsSet, _fishLanded, _shoulderedNow, _shoulderedMost;
    private readonly int[] _toolsTaken = new int[ToolCount + 2];
    private readonly int[] _laboured = new int[Enum.GetValues<Strike>().Length];

    /// <summary>
    /// For scripted tests: the workers drawn with a trade's tool in the last frame, the most drawn with one over the
    /// shoulder, the tools changed for others, which were taken up, the strokes of each kind of work seen, and what came of them.
    /// </summary>
    public string DescribeTrades()
    {
        var taken = new System.Text.StringBuilder();
        for (int k = 1; k < _toolsTaken.Length; k++)
            if (_toolsTaken[k] > 0) taken.Append(taken.Length > 0 ? "," : "").Append((Tool)k).Append(':').Append(_toolsTaken[k]);
        var strokes = new System.Text.StringBuilder();
        for (int k = 0; k < _laboured.Length; k++)
            if (_laboured[k] > 0) strokes.Append(strokes.Length > 0 ? "," : "").Append((Strike)k).Append(':').Append(_laboured[k]);
        return $"tools_out={_toolsOut} tools_shouldered={_shoulderedMost} tool_swaps={_toolSwaps} tools_taken={(taken.Length > 0 ? taken : "none")} "
            + $"labours={(strokes.Length > 0 ? strokes : "none")} clods_thrown={_clodsThrown} saplings_set={_saplingsSet} fish_landed={_fishLanded} "
            + $"bows={_bows} bows_slung={_slungMost} arrows_taken={_arrowsTaken}";
    }

    private void BeginTrades()
    {
        (_toolsOut, _toolsNow) = (_toolsNow, 0);
        (_bows, _bowsNow) = (_bowsNow, 0);
        (_slungMost, _slungNow) = (Math.Max(_slungMost, _slungNow), 0);
        (_shoulderedMost, _shoulderedNow) = (Math.Max(_shoulderedMost, _shoulderedNow), 0);
    }

    /// <summary>Whether <paramref name="model"/> has hands to take up a trade's tools with; the old motions do for those without.</summary>
    public bool HasTrades(string model) =>
        Trades && RigOf(model) is { Fours: false, Shambles: false, Skel: { Rider: < 0, HasLegs: true, Chest: >= 0 } sk } && sk.HasArm[0] && sk.HasArm[1]
        && CrewModel(model) != null && RigOf(ToolModel) is { Machine.Loads.Length: ToolCount };

    /// <summary>
    /// Steps what unit <paramref name="id"/> with bones <paramref name="sk"/> has in its hand towards the tool it wants
    /// (<see cref="Motion.Trade"/>). <paramref name="full"/>: its hands are full of what it carries. True if it is not its model's own.
    /// </summary>
    private bool TakesTool(Skel sk, in Motion m, int id, bool full)
    {
        if (!Trades) return false;
        if (!_puppets.TryGetValue(id, out var puppet)) _puppets[id] = puppet = new Puppet { Frame = -10, Phase = Chance(id, 7) * MathF.Tau };
        var s = puppet.Trade;
        if (s == null)
        {
            if (m.Trade == Tool.None) return false;
            s = puppet.Trade = new TradeState();
        }
        if (s.Frame == _frameNo) return s.Held != Tool.None;
        bool fresh = s.Frame < _frameNo - 1 || puppet.Frame < _frameNo - 1;
        s.Frame = _frameNo;
        if (fresh)
        {
            (s.Held, s.Swap, s.Idle, s.On, s.Up) = (m.Death == null && !full ? m.Trade : Tool.None, 0f, 0f, 0f, 1f);
            (s.ClodAge, s.BenchUp, s.Blow) = (9f, 0f, int.MinValue);
            Array.Fill(s.SetAge, 99f);
            if (s.Held != Tool.None) _toolsTaken[(int)s.Held]++;
        }
        else if (m.Death == null && m.Down == null)
        {
            s.Idle = m.Trade != Tool.None ? 0f : s.Idle + _delta;
            // Set upon, it takes what it fights with at once.
            bool fights = m.Trade == Tool.None && m.Fight > 0.05f;
            var wants = full ? Tool.Hands : m.Trade != Tool.None ? m.Trade : s.Idle > KeepSeconds || fights ? Tool.None : s.Held;
            if (s.Swap > 0f || wants != s.Held)
            {
                float was = s.Swap;
                s.Swap += _delta / (fights || full ? 0.24f : SwapSeconds);
                if (was < 0.5f && s.Swap >= 0.5f && wants != s.Held)
                {
                    s.Held = wants;
                    _toolSwaps++;
                    if (wants != Tool.None) _toolsTaken[(int)wants]++;
                }
                if (s.Swap >= 1f) s.Swap = 0f;
            }
        }
        return s.Held != Tool.None || s.Swap > 0f;
    }

    private static bool AtTrade(Puppet puppet, in Motion m) => Trades && puppet.Trade is { } s && (m.Trade != Tool.None || s.Held != Tool.None || s.Swap > 0f || s.On > 0f || s.ClodAge < 1f || s.BenchUp > 0f || s.SetAge[0] < 12f);

    /// <summary>
    /// Puts one at its trade into the stance its work asks for now: its body in the pose it aims for (<paramref name="j"/>),
    /// its hands and its tool in <see cref="TradeState.At"/>.
    /// </summary>
    private void StepTrade(Rig rig, Skel sk, Puppet puppet, in Motion m, float time, int id, bool fresh, bool again, ref Pose j, ref Feel feel)
    {
        var s = puppet.Trade!;
        float dt = _delta, leg = sk.LegLength, side = SideOf(sk.Weapon), still = 1f - Math.Clamp(m.Stride, 0f, 1f);
        float change = MathF.Sin(MathF.PI * Math.Clamp(s.Swap, 0f, 1f));
        bool able = m.Death == null && m.Down == null && !m.Asleep;
        // How far it is in its working stance: as far as its caller has it, and not while it still has the wrong tool in hand
        // or is on its way (but for a hunter, who stalks in it).
        bool labours = able && m.Trade != Tool.None && IsLabour(m.Style);
        float on = labours ? m.Fight * (1f - change) * (s.Held == m.Trade ? 1f : 0f) * (m.Style == Strike.Hunt ? 1f : still) : 0f;
        if (!again) s.On = fresh ? on : Mathf.MoveToward(s.On, on, dt * 9f);
        float f = Ease(s.On);
        if (!again)
        {
            // Over the shoulder while it is about its business; down in its fist when it needs its arms.
            bool shoulder = able && (Shouldered(s.Held) || s.Held == Tool.Bow) && m.Climb.Grip <= 0f && m.Climb.Air <= 0f && m.Swim <= 0f && m.Fright.Panic <= 0f && !m.Snare.Any && !m.Burn.Any
                && m.Tumble <= 0f && (m.Fight <= 0.05f || m.Trade != Tool.None);
            s.Up = Mathf.MoveToward(s.Up, shoulder ? 1f : 0f, dt * 4.5f);
        }
        if (change > 0f)
        {
            // Reaching behind its hip for the other.
            j.Twist += side * 0.34f * change;
            j.Turn -= side * 0.12f * change;
            j.Lean += 0.05f * change;
        }
        if (f <= 0f)
        {
            s.Vel = default;
            return;
        }
        // Straightening up when it is done, it goes on out of the stance it was in.
        float snap = 14f;
        var st = labours ? Labour(in m, id, time, out snap) : s.At;
        if (!again && labours)
        {
            Span<float> at = Posture.Span(ref s.At), vel = Posture.Span(ref s.Vel), to = Posture.Span(ref st);
            if (fresh || s.On <= dt * 9.5f && vel[0] == 0f) (s.At, s.Vel) = (st, default);
            else for (int k = Posture.Body; k < Posture.Count; k++) Spring(ref at[k], ref vel[k], to[k], snap, 0.85f, dt);
            if (m.Blow != s.Blow)
            {
                if (s.Blow != int.MinValue && s.On > 0.9f && Lands(m.Style, m.Blow)) _laboured[(int)m.Style]++;
                s.Blow = m.Blow;
            }
        }
        j.Twist = Mix(j.Twist, side * st.Twist, f);
        j.Lean = Mix(j.Lean, st.Lean * rig.Lean, f);
        j.Roll = Mix(j.Roll, side * st.Roll, f);
        // Its eyes stay on its work however far its shoulders turn.
        j.Turn = Mix(j.Turn, Math.Clamp(side * (st.Turn - 0.9f * st.Twist), -1.25f, 1.25f), f);
        j.Nod = Mix(j.Nod, st.Nod - 0.15f * st.Lean, f);
        j.HipLean = Mix(j.HipLean, st.Hip, f);
        j.HipTwist = Mix(j.HipTwist, side * st.Twist * 0.3f, f);
        float planted = m.Style == Strike.Hunt ? f * still : f;
        float up = 1f - Math.Abs(st.Kneel), feet = st.Feet * leg * planted * up, wide = 0.08f * leg * planted;
        bool leadFree = sk.Lead == 1 - sk.Weapon;
        j.FootAZ += leadFree ? feet * 0.55f : -feet * 0.45f;
        j.FootBZ += leadFree ? -feet * 0.45f : feet * 0.55f;
        j.FootAX += wide;
        j.FootBX += wide;
        j.Y -= 0.34f * leg * st.Crouch * f;
        j.Z += st.Fore * sk.Height * f;
        if (st.Kneel != 0f)
        {
            // Down on the knee of the tool's side (or, below 0, of the other), the other foot planted before it.
            float k = Math.Abs(st.Kneel) * planted;
            if (leadFree == st.Kneel > 0f) { j.FootAZ += 0.36f * leg * k; j.FootBZ -= 0.46f * leg * k; j.FootBY += 0.05f * leg * k; }
            else { j.FootBZ += 0.36f * leg * k; j.FootAZ -= 0.46f * leg * k; j.FootAY += 0.05f * leg * k; }
            j.Y -= 0.50f * leg * k;
            j.Z -= 0.05f * leg * k;
        }
        (feel.Body, feel.BodyDamp) = (Mix(feel.Body, Math.Clamp(snap, 7f, 40f), f), Mix(feel.BodyDamp, 0.85f, f));
        (feel.Root, feel.Head) = (Mix(feel.Root, Math.Clamp(snap, 9f, 34f), f), Mix(feel.Head, Math.Clamp(snap * 0.7f, 6f, 16f), f));
    }

    /// <summary>Where the chest of one with bones <paramref name="sk"/> standing in pose <paramref name="j"/> is in its own frame: as <see cref="PlaceSkel"/> has it, for one alive and on its feet.</summary>
    private static void ChestAt(Skel sk, in Pose j, out M3 chest, out Vector3 waist)
    {
        var hips = M3.Identity;
        hips.TurnX(j.HipLean);
        hips.TurnZ(j.HipRoll);
        hips.TurnY(j.HipTwist);
        var centre = sk.Centre + new Vector3(j.X, j.Y, j.Z);
        float sink = 0f;
        for (int side = 0; side < 2 && sk.HasLegs; side++)
        {
            ref var leg = ref sk.Leg[side];
            if (leg.Upper < 0) continue;
            bool a = side == sk.Lead;
            var from = centre + hips.Of(leg.Root - sk.Centre);
            var to = leg.End + new Vector3(SideOf(side) * (a ? j.FootAX : j.FootBX), a ? j.FootAY : j.FootBY, a ? j.FootAZ : j.FootBZ);
            float flat = new Vector2(to.X - from.X, to.Z - from.Z).LengthSquared(), reach = (leg.L1 + leg.L2) * 0.985f;
            sink = Math.Max(sink, from.Y - (to.Y + MathF.Sqrt(MathF.Max(0f, reach * reach - flat))));
        }
        centre.Y -= Math.Min(sink, 0.5f * sk.LegLength);
        chest = hips;
        chest.TurnX(j.Lean);
        chest.TurnZ(j.Roll);
        chest.TurnY(j.Twist);
        waist = centre + hips.Of(sk.Waist - sk.Centre);
    }

    /// <summary>
    /// Puts the hands of one at its trade where they hold its tool (<see cref="_held"/>, <see cref="_onChest"/>), and works
    /// out which way that points. All of it as if the tool were in the hand on the +x side, and turned round at the end.
    /// </summary>
    private void GripTool(Skel sk, Puppet puppet, in Motion m, in Pose pose)
    {
        var s = puppet.Trade!;
        s.Firm = 0f;
        if (m.Death != null) return;
        const float u = Sculpt.UnitSize;
        float k = SizeFor(sk), q = k * u, side = SideOf(sk.Weapon), arms = sk.ArmLength;
        var busy = puppet.Burden is { } b && Burdened(puppet, in m) ? (Free: b.HoldFree, Weapon: b.HoldWeapon) : default;
        Vector3 Mirror(Vector3 v) => new(v.X * side, v.Y, v.Z);
        var middle = (sk.Arm[0].Root + sk.Arm[1].Root) / 2f;
        middle.X = 0f;
        float f = Ease(s.On), change = Ease(MathF.Sin(MathF.PI * Math.Clamp(s.Swap, 0f, 1f))), carried = Ease(s.Up) * (1f - f);

        // Over its shoulder, as it walks.
        var top = Mirror(sk.ShoulderTop[sk.Weapon]);
        float low = s.Held is Tool.Axe ? 5f : 3f;
        var place = top + new Vector3(0.5f, -8f, 11f) * q;
        var shaft = new Vector3(0.06f, 0.62f, -0.78f).Normalized();
        var edge = Vector3.Right.Cross(shaft).Normalized() * (s.Held is Tool.Hoe or Tool.Scythe ? -1f : 1f);
        float slide = -low;
        Vector3 other = default;
        float grip = 0f;
        // (A bow hangs from the hand at its side.)
        if (s.Held == Tool.Bow) place = Mirror(sk.Arm[sk.Weapon].Root) + new Vector3(2f * q, -0.92f * arms, 2f * q);

        if (f > 0f)
        {
            ref var st = ref s.At;
            ChestAt(sk, in pose, out var chest, out var waist);
            var back = chest.T();
            Vector3 OnChest(Vector3 at) => Mirror(back.Of(Mirror(at) - waist) + sk.Waist);
            var mark = OnChest(new Vector3(st.MarkX * q, st.MarkY * q + m.WorkY, st.MarkZ * q));
            var hand = middle + new Vector3(st.X, st.Y, st.Z) * arms;
            hand = hand.Lerp(mark, Math.Clamp(st.Go, 0f, 1f));
            // The way its shaft points, and its edge: square to that, in the plane it is swung in, turned about the shaft.
            var (sp, cp) = MathF.SinCos(st.Pitch);
            var (sy, cy) = MathF.SinCos(st.Yaw);
            var d = new Vector3(sp * sy, -cp, sp * cy);
            var e = new Vector3(cy, 0f, -sy).Cross(d);
            if (st.Edge != 0f)
            {
                // A bow keeps to its mark, and leans over about the arrow.
                var (se, ce) = MathF.SinCos(st.Edge);
                if (s.Held == Tool.Bow) d = d * ce + e.Cross(d) * se;
                else e = e * ce + d.Cross(e) * se;
            }
            float aim = Math.Clamp(st.Aim, 0f, 1f);
            if (aim > 0.001f && s.Held > Tool.Hands)
            {
                var head = HeadOf(s.Held) * q;
                head.X -= st.Slide * q;
                var to = mark - hand;
                float far = to.Length();
                // A saw goes to and fro through what it cuts; anything else comes down with its head on it.
                bool through = s.Held == Tool.Saw;
                if (through) head.X = MathF.Sqrt(Math.Max(q * q, far * far - head.Y * head.Y));
                var tip = d * head.X + e * head.Y;
                if (far > 1e-4f && tip.LengthSquared() > 1e-8f)
                {
                    var way = to / far;
                    var turn = Quaternion.Identity.Slerp(Arc(tip.Normalized(), way, Vector3.Right), aim);
                    (d, e) = (turn * d, turn * e);
                    if (!through)
                    {
                        // The hand goes in or out so that it reaches, as far as the arm lets it.
                        var goal = hand + way * ((far - tip.Length()) * aim);
                        var shoulder = Mirror(sk.Arm[sk.Weapon].Root);
                        var arm = goal - shoulder;
                        float most = (sk.Arm[sk.Weapon].L1 + sk.Arm[sk.Weapon].L2 + FistAlong * sk.Height) * 0.97f, len = arm.Length();
                        hand = len > most ? shoulder + arm * (most / len) : goal;
                    }
                }
            }
            // The other hand: on the shaft, at a mark of its own, or where the stance has it.
            grip = Math.Clamp(st.Grip, 0f, 1f) * (1f - busy.Free);
            var free = middle + new Vector3(st.FreeX, st.FreeY, st.FreeZ) * arms;
            if (st.FreeGo > 0f) free = free.Lerp(OnChest(new Vector3(st.HoldX * q, st.HoldY * q + m.WorkY, st.HoldZ * q)), Math.Clamp(st.FreeGo, 0f, 1f));
            other = free.Lerp(s.Held == Tool.Bow ? hand - e * (st.Other * q) : hand + d * ((st.Other - st.Slide) * q), grip);
            (place, shaft, edge, slide) = (place.Lerp(hand, f), Swing(shaft, d, f), Swing(edge, e, f), Mix(slide, st.Slide, f));
        }
        if (change > 0f)
        {
            // Behind its hip, where the one goes and the other comes from.
            place = place.Lerp(new Vector3(Math.Abs(sk.Leg[sk.Weapon].Root.X) * 1.25f + 1.5f * q, sk.Centre.Y + 3f * q, sk.BackZ - 1f * q), change);
            (shaft, edge) = (Swing(shaft, new Vector3(-0.25f, 0.85f, -0.35f).Normalized(), change), Swing(edge, new Vector3(0.9f, 0.2f, 0.1f).Normalized(), change));
        }
        if (s.Held == Tool.Bow && f < 1f && change <= 0f)
        {
            // At its side, level, as its arm swings: the stave down and out, the string over the wrist.
            (shaft, edge) = (Swing(new Vector3(-0.10f, -0.10f, 0.99f).Normalized(), shaft, f), Swing(new Vector3(0.42f, -0.90f, -0.05f).Normalized(), edge, f));
            slide *= f;
        }
        s.Firm = Math.Max(Math.Max(f, change), s.Held == Tool.Bow ? Ease(s.Up) : Shouldered(s.Held) ? carried : 0f);
        (s.Shaft, s.Edge) = (Mirror(shaft), Mirror(edge));
        s.SlideNow = slide;
        float hold = Math.Max(Math.Max(f, change), Shouldered(s.Held) ? carried : 0f) * (1f - busy.Weapon);
        int w = sk.Weapon;
        if (hold > 0f) Hand(w, Mirror(place), hold);
        if (f > 0f && busy.Free < 1f) Hand(1 - w, Mirror(other), f * (1f - busy.Free));

        void Hand(int at, Vector3 on, float much)
        {
            if (at == 0) (_held.Hold0, _onChest.At0, _onChest.Share0) = (much, on, 1f);
            else (_held.Hold1, _onChest.At1, _onChest.Share1) = (much, on, 1f);
        }
    }

    /// <summary>A direction part of the way from <paramref name="a"/> round to <paramref name="b"/>.</summary>
    private static Vector3 Swing(Vector3 a, Vector3 b, float t) => t <= 0f ? a : t >= 1f ? b : Quaternion.Identity.Slerp(Arc(a, b, Vector3.Right), t) * a;

    /// <summary>How the tool of one with bones <paramref name="sk"/> lies in its fist when it is just carried: as its model's own does.</summary>
    private static M3 InFist(Skel sk)
    {
        var d = sk.ItemAxis[sk.Weapon].LengthSquared() > 0.25f ? sk.ItemAxis[sk.Weapon].Normalized() : new Vector3(0f, -0.3f, 0.95f).Normalized();
        var e = Across(new Vector3(0f, -0.5f, 1f), d, Vector3.Right);
        return M3.Cols(d.Cross(e), d, e);
    }

    /// <summary>Draws the tool the unit just placed has in its hand, and all that goes with its trade.</summary>
    private void AddTool(Skel sk, Level bearer, Puppet puppet, in Motion m, in Hands hands, Vector3 pos, float yaw, Color team, float time, int id, bool again)
    {
        var s = puppet.Trade!;
        if (!bearer.Skinned || RigOf(ToolModel) is not { Machine: { Loads.Length: ToolCount } c } rig || (bearer.Near ? rig.Levels[0] : rig.Levels[1]) is not { Skinned: true } level) return;
        const float u = Sculpt.UnitSize;
        float k = SizeFor(sk), q = k * u, side = SideOf(sk.Weapon);
        void Draw(Tool t, Vector3 at, in M3 turn, float size, Color tint) => Piece(level, c.Loads[(int)t - (int)Tool.Axe], at, turn, size, tint);
        var root = M3.Heading(yaw);
        float p = Math.Clamp(m.Since / Math.Max(0.1f, m.Period), 0f, 1f), f = Ease(s.On);
        bool works = s.On > 0.5f;
        M3 turn = default;
        var from = hands.Weapon;
        if (s.Held > Tool.Hands)
        {
            // In its grip, or as the fist has it.
            var e = Across(s.Edge, s.Shaft, Vector3.Right);
            var firm = hands.Chest.Times(M3.Cols(s.Shaft.Cross(e), s.Shaft, e));
            turn = Between(hands.Held.Times(InFist(sk)), in firm, s.Firm);
            from -= turn.Of(0f, s.SlideNow * q * s.Firm, 0f);
            Draw(s.Held, from, in turn, k, team);
            if (!again)
            {
                _toolsNow++;
                if (Shouldered(s.Held) && s.Up > 0.9f && s.On <= 0f) _shoulderedNow++;
                var head = HeadOf(s.Held) * q;
                (puppet.Tip, puppet.TipFrame) = (from + turn.Of(0f, head.X, head.Y), _frameNo);
                (puppet.Grip, puppet.Blade) = (from, turn.Of(0f, 1f, 0f));
            }
        }
        else if (works && !again) (puppet.Tip, puppet.TipFrame) = (m.Style == Strike.Pluck && Turn(m.Blow, 2) == 1 ? hands.Free : hands.Weapon, _frameNo);
        if (s.Held == Tool.Spade || s.ClodAge < 1f) Spadeful(s, level, c, in m, works, p, from, in turn, root, k, pos, id, again);
        if (!again && s.On > 0f && IsLabour(m.Style)) s.Carves = m.Style == Strike.Chisel;
        if (s.Held == Tool.Mallet && f > 0f && s.Carves)
        {
            // The chisel, set to the stone.
            var d = root.Of(new Vector3(-0.10f * side, -0.74f, 0.66f)).Normalized();
            var e = Across(root.Of(0f, 0.6f, 0.7f), d, root.Of(1f, 0f, 0f));
            Draw(Tool.Chisel, hands.Free, M3.Cols(d.Cross(e), d, e), k * f, team);
        }
        if (s.Held == Tool.Trowel || s.SetAge[0] < 12f || s.SetAge[1] < 12f || s.SetAge[2] < 12f) Saplings(s, level, c, in m, works, p, in hands, root, k, pos, id, again);
        if (s.Held == Tool.Bow || m.Trade == Tool.Bow) AddBow(sk, level, c, puppet, in m, in hands, in root, from, in turn, k, team, again);
        if (s.Held == Tool.Rod && works) Fishing(s, level, c, in m, p, puppet.Tip, in hands, root, k, pos, time, id, again);
        // What it stands at.
        var bench = m.Trade == Tool.Saw ? Tool.Sawhorse : m.Trade == Tool.Mallet && s.Carves ? Tool.Stone : Tool.None;
        if (!again)
        {
            if (bench != Tool.None && works && s.BenchUp <= 0f) (s.Bench, s.BenchAt, s.BenchYaw) = (bench, pos + root.Of(0f, 0f, (bench == Tool.Sawhorse ? 23f : 18f) * q), yaw);
            bool stays = bench == s.Bench && works;
            s.BenchUp = Mathf.MoveToward(s.BenchUp, stays ? 1f : 0f, _delta * (stays ? 3f : 1.6f));
        }
        if (s.BenchUp > 0f && s.Bench != Tool.None)
        {
            var at = s.BenchAt;
            at.Y = GroundBy(at, pos);
            Draw(s.Bench, at, M3.Heading(s.BenchYaw), k * Mix(0.2f, 1f, Ease(s.BenchUp)), team);
        }
    }

    /// <summary>What a digger has on its spade, from when it is levered out to where it is thrown, and as it flies.</summary>
    private void Spadeful(TradeState s, Level level, Machine c, in Motion m, bool works, float p, Vector3 from, in M3 turn, in M3 root, float k, Vector3 pos, int id, bool again)
    {
        const float u = Sculpt.UnitSize;
        int part = c.Loads[(int)Tool.Clod - (int)Tool.Axe];
        const float lifted = 0.24f, thrown = 0.60f;
        if (s.Held == Tool.Spade && works && p is > lifted and < thrown)
        {
            float size = k * Mathf.SmoothStep(lifted, lifted + 0.08f, p);
            Piece(level, part, from, turn, size, m.Matter);
            // Where it was, for how fast it goes as it leaves.
            var at = from + turn.Of(0f, 19f * k * u, 2.6f * k * u);
            if (!again)
            {
                if (s.ClodAge == 8f) s.ClodVel = s.ClodVel.Lerp((at - s.Clod) / _delta, 0.5f);
                else s.ClodVel = default;
                (s.Clod, s.ClodAge) = (at, 8f);
            }
        }
        else if (s.ClodAge == 8f && !again)
        {
            // Let go: on the way the blade was going, and up a little.
            var away = s.ClodVel.LimitLength(2.2f);
            (s.ClodAge, s.ClodVel, s.ClodSpin) = (0f, away + root.Of(0f, 1.1f, m.Heap ? 1.0f : 0f), 3f + 5f * Chance(id + m.Blow, 5));
            _clodsThrown++;
        }
        if (s.ClodAge >= 1f) return;
        if (!again)
        {
            s.ClodAge += _delta;
            s.ClodVel.Y -= 9.8f * _delta;
            s.Clod += s.ClodVel * _delta;
            float floor = GroundBy(s.Clod, pos) + 2f * u * k;
            if (s.Clod.Y < floor) (s.Clod.Y, s.ClodVel) = (floor, default);
        }
        var over = root;
        over.TurnX(s.ClodSpin * s.ClodAge);
        float shown = k * (1f - Seg(s.ClodAge, 0.55f, 1f));
        if (shown > 0.02f) Piece(level, part, s.Clod - over.Of(0f, 19f * shown * u, 2.6f * shown * u), over, shown, m.Matter.A > 0f ? m.Matter : Earth);
    }

    private static readonly Color Earth = new(0.42f, 0.30f, 0.20f);

    /// <summary>The sapling in a forester's hand, and the ones it has just set.</summary>
    private void Saplings(TradeState s, Level level, Machine c, in Motion m, bool works, float p, in Hands hands, in M3 root, float k, Vector3 pos, int id, bool again)
    {
        const float u = Sculpt.UnitSize, taken = 0.14f, set = 0.50f;
        int part = c.Loads[(int)Tool.Sapling - (int)Tool.Axe];
        if (s.Held == Tool.Trowel && works && m.Style == Strike.Plant)
        {
            if (p is > taken and < set)
                Piece(level, part, hands.Free, root, k * Mathf.SmoothStep(taken, taken + 0.1f, p), Colors.White);
            else if (!again && p >= set && s.SetNext != m.Blow)
            {
                // Out at the spot where the rules plant it, there; else one here and one there.
                bool known = m.WorkAt != Vector3.Zero;
                var at = known ? new Vector3(m.WorkAt.X, pos.Y, m.WorkAt.Z) : hands.Free;
                at.Y = GroundBy(at, pos) + 2.5f * u * k;
                int n = known ? 0 : Turn(m.Blow, 3);
                // A stroke more at the same one only pats it down.
                if (!known || s.SetAge[0] >= 9f || s.Set[0].DistanceSquaredTo(at) > 0.04f)
                {
                    (s.Set[n], s.SetAge[n]) = (at, 0f);
                    _saplingsSet++;
                }
                s.SetNext = m.Blow;
            }
        }
        for (int n = 0; n < 3; n++)
        {
            if (s.SetAge[n] >= 12f) continue;
            if (!again) s.SetAge[n] += _delta;
            // Patted down, it stands; in time it is one with the green about it.
            var turn = M3.Heading(id + n * 2.1f);
            turn.TurnX(0.08f * MathF.Exp(-3f * s.SetAge[n]) * MathF.Sin(20f * s.SetAge[n]));
            Piece(level, part, s.Set[n], turn, k * (1f - Mathf.SmoothStep(9f, 12f, s.SetAge[n])), Colors.White);
        }
    }

    /// <summary>A fisher's line from the tip of its rod: to the float on the water, or with a fish on the end of it swung in to its hand.</summary>
    private void Fishing(TradeState s, Level level, Machine c, in Motion m, float p, Vector3 tip, in Hands hands, in M3 root, float k, Vector3 pos, float time, int id, bool again)
    {
        const float u = Sculpt.UnitSize;
        bool lands = Turn(m.Blow, 4) == 3;
        var water = m.WorkAt != Vector3.Zero ? m.WorkAt : pos + root.Of(0f, -0.05f, 1.5f);
        water += root.Of(0.12f * MathF.Sin(m.Blow / 4 * 2.1f + id), 0f, 0.06f * MathF.Sin(m.Blow / 4 * 3.7f));
        // It bobs; before a bite it is pulled about and under.
        float bite = !lands && Turn(m.Blow, 4) == 2 ? Mathf.SmoothStep(0.55f, 1f, p) : 0f;
        float bob = 0.012f * MathF.Sin(time * 2.6f + id) - bite * 0.05f * (0.5f + 0.5f * MathF.Sin(time * 17f + id));
        var end = water + new Vector3(0f, bob, 0f);
        float hang = 0f;
        if (lands)
        {
            if (p < 0.42f)
            {
                // Out of the water and in to the hand, kicking.
                float t = Mathf.SmoothStep(0.02f, 0.40f, p);
                end = water.Lerp(hands.Free, t) + Vector3.Up * (1.1f * MathF.Sin(MathF.PI * Math.Min(1f, t * 1.15f)) * k);
                hang = 1f;
            }
            else if (p < 0.58f) (end, hang) = (hands.Free, 1f - Seg(p, 0.54f, 0.58f));
            else if (p < 0.88f) end = tip + new Vector3(0f, -0.16f * k, 0f);
            else
            {
                // Cast: out over the water in an arc.
                float t = Seg(p, 0.88f, 1f);
                end = (tip + new Vector3(0f, -0.16f * k, 0f)).Lerp(water, t) + Vector3.Up * (0.35f * MathF.Sin(MathF.PI * t));
            }
            if (!again && s.SetNext != m.Blow && p > 0.42f) (s.SetNext, _fishLanded) = (m.Blow, _fishLanded + 1);
        }
        if (hang > 0f)
        {
            var turn = root;
            turn.TurnZ(0.5f * MathF.Sin(time * 21f + id) * (p < 0.42f ? 1f : 0.35f));
            Piece(level, c.Loads[(int)Tool.FishCaught - (int)Tool.Axe], end, turn, k * hang, Colors.White);
        }
        else Piece(level, c.Loads[(int)Tool.Float - (int)Tool.Axe], end, M3.Heading(id), k, Colors.White);
        if (again || tip == Vector3.Zero) return;
        // The line, slack while nothing pulls at it.
        float slack = lands && p < 0.42f ? 0.02f : 0.16f * (1f - bite);
        var last = tip;
        const int pieces = 5;
        for (int n = 1; n <= pieces; n++)
        {
            float t = n / (float)pieces;
            var next = tip.Lerp(end + Vector3.Up * (hang > 0f ? 0f : 4f * u * k), t) - Vector3.Up * (slack * 4f * t * (1f - t) * 0.5f);
            float len = (next - last).Length();
            if (len > 1e-4f) Shafts.Add(new Loaded((last + next) / 2f, (next - last) / len, len, Shaft.Line));
            last = next;
        }
    }
}
