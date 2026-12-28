using System;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// How the siege engines work (see <see cref="MachineParts"/>). Nothing here bends: a machine is a frame that other
/// stiff parts turn, slide and hang on, so instead of a pose followed on springs each has a little mechanism of its
/// own (<see cref="MachineState"/>), stepped from frame to frame.
///
/// All of them roll: every wheel turns by the ground that goes by under it, the inner ones slower or backwards as the
/// machine turns, and the frame jolts along on them. A catapult's arm lies wound down with a stone in its cup; let go,
/// it slams up into its bolster as the stone leaves, shudders there, and kicks the frame up behind; then the windlass
/// hauls it down again pull by pull, its ropes stretched from drum to arm, and the next stone goes in. A ram's log
/// swings on its chains, always level: drawn back in two heaves, run home into the gate as the blow lands, thrown
/// back off it. A siege tower's storeys wind up out of one another to the height of the wall it has come to and its
/// bridge drops on its chains, bouncing where it lands; when the tower goes, the bridge comes up and the storeys go
/// down again. A machine that is destroyed comes apart: its wheels fall away, the ram's chains part, the tower goes
/// over sideways. Its crew work it all by hand (see <c>DetailedUnits.Crew.cs</c>).
/// A look only: the rules know when it strikes and where its bridge is, and nothing of how.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>A machine's parts, ready to move (metres, in its own frame as modelled).</summary>
    private sealed class Machine
    {
        public MachineBone[] Kind = Array.Empty<MachineBone>();
        public int[] Above = Array.Empty<int>();
        public Vector3[] Joint = Array.Empty<Vector3>(), End = Array.Empty<Vector3>();
        /// <summary>The parts there is one of, -1 for none.</summary>
        public int Arm = -1, Stone = -1, Drum = -1, Log = -1, Bridge = -1;
        /// <summary>How many storeys slide up out of its foot, and how high (metres) its top floor is with them all down.</summary>
        public int Storeys;
        public float Floor;
        /// <summary>How far ahead of its middle its front and back axles are, and how far out its wheels.</summary>
        public float FrontAxle, BackAxle, Track;
        /// <summary>How long the chains are its log hangs on.</summary>
        public float Hang;
        /// <summary>How far ahead of its middle a ram's log strikes.</summary>
        public float Nose;
        /// <summary>The pieces of what a cart can carry, two for each kind of <see cref="Cargo"/> (one, for a pack on a beast's back); none for anything else.</summary>
        public int[] Loads = Array.Empty<int>();
        /// <summary>Whether it is a cart, drawn by an ox.</summary>
        public bool Cart => Loads.Length > 0 && Track > 0f;
    }

    /// <summary>What a machine is up to, as last drawn.</summary>
    private sealed class MachineState
    {
        /// <summary>How far round the wheels of the -x and the +x side have turned (radians), and the heading they last turned at.</summary>
        public float WheelL, WheelR, Yaw;
        /// <summary>A catapult's arm (radians up from lying wound down) and a ram's log (radians its chains swing, forward from hanging straight).</summary>
        public float Arm, ArmVel, Swing, SwingVel;
        /// <summary>How far the windlass is wound (radians).</summary>
        public float Drum;
        /// <summary>A siege tower: how high its top floor is wound up (metres over all the way down), how far down its bridge is (radians from upright).</summary>
        public float Raise, Bridge, BridgeVel;
        public bool Raising;
        /// <summary>How it stands on the ground under it: nose down, its +x side up (radians), and up from where the rules have it (metres).</summary>
        public float Slope, Bank, Up;
        /// <summary>How far back it is held (metres) from where the rules have it, so that a ram's head comes up against the wall and not through it.</summary>
        public float Back;
        /// <summary>The blow and the wheel's turn last counted.</summary>
        public int Blow = -1, Turns;
        public bool Lowered, Wrecked;
        public CrewState[] Crew = Array.Empty<CrewState>();
        /// <summary>
        /// A cart (see <c>DetailedUnits.Carts.cs</c>): where its axle was last and the way it faced (in the world), how far its
        /// shafts tip it nose down, how far its ox leads it into a turn and the heading it had last (radians); how far each piece
        /// of its load is in its bed (0..1), and in what colour.
        /// </summary>
        public Vector3 CartAt;
        public float CartYaw, Pitch, Lead, TurnedFrom;
        public float[] Laid = Array.Empty<float>();
        public Color LoadColor;
    }

    private static Machine MakeMachine(MachineParts s)
    {
        const float u = Sculpt.UnitSize;
        int parts = s.Kind.Length;
        var c = new Machine { Kind = s.Kind, Above = s.Above, Joint = new Vector3[parts], End = new Vector3[parts], FrontAxle = float.MinValue, BackAxle = float.MaxValue };
        for (int p = 0; p < parts; p++)
        {
            (c.Joint[p], c.End[p]) = (s.Joint[p] * u, s.End[p] * u);
            switch (s.Kind[p])
            {
                case MachineBone.Arm: c.Arm = p; break;
                case MachineBone.Stone: c.Stone = p; break;
                case MachineBone.Drum: c.Drum = p; break;
                case MachineBone.Log: c.Log = p; break;
                case MachineBone.Bridge: c.Bridge = p; break;
                case MachineBone.Chain: c.Hang = c.Joint[p].Y - c.End[p].Y; break;
                case MachineBone.Storey:
                    c.Storeys++;
                    c.Floor = c.End[p].Y;
                    break;
                case MachineBone.Wheel:
                    c.FrontAxle = Math.Max(c.FrontAxle, c.Joint[p].Z);
                    c.BackAxle = Math.Min(c.BackAxle, c.Joint[p].Z);
                    c.Track = Math.Max(c.Track, Math.Abs(c.Joint[p].X));
                    break;
                case MachineBone.Load: c.Loads = [.. c.Loads, p]; break;
            }
        }
        if (c.FrontAxle < c.BackAxle) c.FrontAxle = c.BackAxle = 0f;
        if (c.Log >= 0) c.Nose = c.End[c.Log].Z + c.Hang * MathF.Sin(RamHit) + 2f * u;
        return c;
    }

    // ---- A catapult's shot, in seconds since the last one, for one that shoots every five (see Paced) ------------

    /// <summary>How far up its arm is when it meets the bolster (radians).</summary>
    private const float ArmStop = 1.53f;
    /// <summary>How long before the shot its arm is let go: it is up as the stone leaves.</summary>
    private const float ArmSwing = 0.15f;
    /// <summary>When the crew take the handspikes after a shot, when the arm is all the way down again, and when the next stone is in its cup.</summary>
    private const float WindFrom = 0.95f, WindTo = 3.1f, LoadAt = 3.65f;
    /// <summary>When the loader has the next stone out of the rack, and starts to lift it to the cup.</summary>
    private const float StoneOut = 1.55f, StoneUp = 3.15f;
    /// <summary>How many pulls at the windlass bring the arm down, and how far each turns it (a quarter turn: the next handspike comes to hand).</summary>
    private const int WindPulls = 5;
    private const float PullTurn = MathF.PI / 2f;
    /// <summary>How far from upright, towards the crew, a handspike is as they take hold of it (radians).</summary>
    private const float SpikeAt = 0.3f;

    /// <summary>How much faster than one that shoots every five seconds a machine goes about it.</summary>
    private static float Paced(float period, float usual) => period <= 0f ? 1f : Math.Clamp(usual / period, 0.8f, 3f);

    /// <summary>How far down (0..1) the windlass has the arm, <paramref name="p"/> (0..1) of the way through winding: a pull, a breath, and the next.</summary>
    private static float Ratchet(float p, int pulls)
    {
        if (p <= 0f) return 0f;
        if (p >= 1f) return 1f;
        float x = p * pulls, k = MathF.Floor(x);
        return (k + Ease(Math.Min(1f, (x - k) / PullShare))) / pulls;
    }

    /// <summary>How much of each pull's time the pull takes; the rest is reaching for the next handspike.</summary>
    private const float PullShare = 0.62f;

    /// <summary>Whether its arm has been let go and is on its way up to the shot, and how far through that it is.</summary>
    private static bool Loosed(in Motion m, out float up)
    {
        up = 0f;
        if (m.Until <= 0f || m.Until >= ArmSwing || m.Fight < 0.5f || m.Since < 0.4f) return false;
        up = 1f - m.Until / ArmSwing;
        return true;
    }

    /// <summary>How far up a catapult's arm is (radians).</summary>
    private static float ThrowAt(in Motion m)
    {
        if (Loosed(in m, out float up)) return ArmStop * up * up;
        float s = m.Since * Paced(m.Period, 5f);
        if (s < WindFrom) return ArmStop - 0.2f * MathF.Exp(-5f * s) * MathF.Abs(MathF.Sin(17f * s));
        return ArmStop * (1f - Ratchet((s - WindFrom) / (WindTo - WindFrom), WindPulls));
    }

    // ---- A ram's blow --------------------------------------------------------------------------------------------

    /// <summary>How far forward of hanging straight its log is as it strikes, and how far back the crew draw it (radians its chains swing).</summary>
    private const float RamHit = 0.24f, RamBack = 0.46f;
    /// <summary>How long the crew take to run it home.</summary>
    private const float RamRun = 0.42f;

    /// <summary>How far its log swings (radians, forward), a blow landing every <see cref="Motion.Period"/>.</summary>
    private static float SwingAt(in Motion m, float time, int id)
    {
        float idle = 0.02f * MathF.Sin(time * 1.7f + id) + 0.05f * m.Stride * MathF.Sin(time * 2.6f + id);
        if (m.Fight <= 0f) return idle;
        float s = m.Since, swing;
        float period = Math.Max(1.2f, m.Period), run = Math.Min(RamRun, 0.25f * period);
        if (m.Until > 0f && m.Until < run && s > 0.3f)
        {
            float u = 1f - m.Until / run;
            swing = Mix(-RamBack, RamHit, u * u * (1.6f - 0.6f * u));
        }
        else if (s < period)
        {
            // Thrown back off what it struck, then drawn back in two heaves and held there.
            float off = s / 0.5f, heave = (s - 0.5f) / Math.Max(0.4f, period - run - 0.9f);
            swing = off < 1f ? Mix(RamHit, -0.16f, 1f - (1f - off) * (1f - off))
                : Mix(-0.16f, -RamBack, Math.Clamp(Ratchet(Math.Min(heave, 1f), 2) + 0.12f * MathF.Sin(MathF.Tau * Math.Clamp(heave * 2f, 0f, 2f)) * (1f - Math.Clamp(heave, 0f, 1f)), 0f, 1f));
        }
        else swing = -0.6f * RamBack;
        return Mix(idle, swing, Ease(Math.Clamp(m.Fight, 0f, 1f)));
    }

    // ---- What they were seen doing (for scripted tests) ----------------------------------------------------------

    private int _machinesNow, _machines, _crewNow, _crew, _wheelTurns, _armShots, _logBlows, _storeysRaised, _bridgesDown, _windings, _machineWrecks;

    /// <summary>
    /// For scripted tests: the machines with moving parts, those drawn in the last frame and the crew at them; and
    /// since the start whole turns of a wheel, arms let fly, logs run home, pulls at a windlass, storeys wound up to
    /// a wall, bridges dropped and machines come apart.
    /// </summary>
    public string DescribeMachines() =>
        $"machine_rigs={Sculpted.MachineCount} machines={_machines} machine_crew={_crew} wheel_turns={_wheelTurns} arm_shots={_armShots} " +
        $"log_blows={_logBlows} winding_pulls={_windings} storeys_raised={_storeysRaised} bridges_dropped={_bridgesDown} machine_wrecks={_machineWrecks}";

    private void BeginMachines()
    {
        (_machines, _crew) = (_machinesNow, _crewNow);
        _machinesNow = _crewNow = 0;
    }

    // ---- Moving them ---------------------------------------------------------------------------------------------

    private void AddMachine(Rig rig, Machine c, Level level, Vector3 pos, float yaw, Color team, in Motion m, float distanceSquared, float time, int id)
    {
        if (!_puppets.TryGetValue(id, out var puppet)) _puppets[id] = puppet = new Puppet { Frame = -10 };
        bool fresh = puppet.Frame != _frameNo - 1 || puppet.Rig != rig || puppet.Machine == null, again = puppet.Frame == _frameNo;
        var s = puppet.Machine ??= new MachineState { WheelL = Chance(id, 3) * MathF.Tau, WheelR = Chance(id, 4) * MathF.Tau };
        puppet.Rig = rig;
        float dt = again ? 0f : _delta;
        if (!again)
        {
            // Stopped where its log just reaches the wall; one with a little way to go yet stands closer up as it strikes.
            float back = m.Room > 0f && m.Death == null ? Math.Max(c.Nose - m.Room, -0.35f * m.Fight) : 0f, held = s.Back;
            if (m.Room > 0f || m.Death == null) s.Back = fresh ? back : Mix(back, held, MathF.Exp(-7f * dt));
            StepMachine(c, s, yaw, in m, time, id, fresh, dt, held - s.Back);
        }
        puppet.Frame = _frameNo;
        _machinesNow++;
        pos -= M3.Heading(yaw).Of(0f, 0f, s.Back);
        if (c.Cart)
        {
            StepLoad(c, s, in m, fresh, dt);
            DrawnByOx(c, s, ref pos, ref yaw, team, in m, distanceSquared, time, id, fresh, dt);
        }

        int parts = c.Kind.Length;
        Span<M3> turn = stackalloc M3[parts];
        Span<Vector3> at = stackalloc Vector3[parts];
        Span<bool> gone = stackalloc bool[parts];
        PoseMachine(c, s, in m, time, id, turn, at, gone, out var stoneFrom);
        var root = M3.Heading(yaw);
        var where = pos;
        if (Ground is { } ground)
        {
            // Standing on the ground as it lies under its four corners, not level on a slope.
            float ahead = c.FrontAxle - c.BackAxle;
            float fl = ground(pos + root.Of(-c.Track, 0f, c.FrontAxle)), fr = ground(pos + root.Of(c.Track, 0f, c.FrontAxle));
            float bl = ground(pos + root.Of(-c.Track, 0f, c.BackAxle)), br = ground(pos + root.Of(c.Track, 0f, c.BackAxle));
            float front = (fl + fr) / 2f, back = (bl + br) / 2f, here = ground(pos);
            float up = ahead > 0f ? Mix(back, front, -c.BackAxle / ahead) - here : 0f;
            float slope = ahead > 0f ? Math.Clamp((back - front) / ahead, -0.4f, 0.4f) : 0f, bank = Math.Clamp((fr + br - fl - bl) / (4f * c.Track), -0.25f, 0.25f);
            // A tower stands plumb at its wall: only its wheels feel the ground.
            if (c.Storeys > 0) (slope, bank) = (slope * 0.3f, bank * 0.3f);
            float keep = fresh ? 0f : MathF.Exp(-8f * dt);
            (s.Slope, s.Bank, s.Up) = (Mix(slope, s.Slope, keep), Mix(bank, s.Bank, keep), Mix(up, s.Up, keep));
            root.TurnX(s.Slope);
            root.TurnZ(s.Bank);
            where.Y += s.Up;
        }
        // A cart hangs between its wheels and the yoke; its ox down, it tips no longer.
        if (c.Cart) root.TurnX(s.Pitch * (m.Death is { } fell ? MathF.Exp(-4f * Math.Max(0f, fell.Seconds)) : 1f));
        if (m.Death is { } death && c.Storeys > 0) Overturn(death.Seconds, c, id, ref root, ref where);

        // Where its stone leaves it: over the bolster, the arm all the way up.
        if (c.Arm >= 0)
        {
            var up = M3.Identity;
            up.TurnX(ArmStop);
            puppet.Tip = pos + root.Of(c.Joint[c.Arm] + up.Of((c.Stone >= 0 ? c.Joint[c.Stone] : c.End[c.Arm]) - c.Joint[c.Arm]));
            puppet.TipFrame = _frameNo;
        }

        var stoneAt = AddCrew(c, s, turn, at, where, root, yaw, team, in m, distanceSquared, time, id, fresh, again, dt);
        if (c.Stone >= 0 && stoneAt is { } carried)
        {
            // In its loader's hands, on its way from the rack to the cup.
            at[c.Stone] = carried;
            gone[c.Stone] = false;
        }
        else if (stoneFrom) gone[c.Stone] = true;

        for (int p = 0; p < parts; p++)
        {
            if (gone[p]) continue;
            var t = root.Times(turn[p]);
            var o = where + root.Of(at[p]);
            // What a cart carries is in its own colour, not its owner's.
            var dye = c.Kind[p] == MachineBone.Load ? s.LoadColor : team;
            if (level.Skinned)
            {
                bool tinted = Splay > 0f || Bend;
                WriteSkinned(level.Parts[p], in t, o, tinted ? MachineTint(c.Kind[p], p) : dye, Quaternion.Identity, tinted);
                if (level.Shadow != null) WriteSkinned(level.Shadow[p], in t, o, team, Quaternion.Identity);
            }
            else
            {
                var pivot = rig.Pivots[p];
                o -= t.Of(pivot.X, pivot.Y, pivot.Z);
                Write(level.Parts[p], t.Xx, t.Xy, t.Xz, o.X, t.Yx, t.Yy, t.Yz, o.Y, t.Zx, t.Zy, t.Zz, o.Z, dye);
                if (level.Shadow != null) Write(level.Shadow[p], t.Xx, t.Xy, t.Xz, o.X, t.Yx, t.Yy, t.Yz, o.Y, t.Zx, t.Zy, t.Zz, o.Z, team);
            }
        }
    }

    /// <summary>Steps machine <paramref name="c"/>'s mechanism on by <paramref name="dt"/> seconds; one just come into view (<paramref name="fresh"/>) is as it would be by now; <paramref name="more"/> (metres) is how much further it went than the rules have it.</summary>
    private void StepMachine(Machine c, MachineState s, float yaw, in Motion m, float time, int id, bool fresh, float dt, float more)
    {
        if (m.Death != null)
        {
            if (!s.Wrecked) _machineWrecks++;
            s.Wrecked = true;
            // Its storeys come down with a run, one inside the other.
            s.Raise = Math.Max(0f, s.Raise - dt * (1f + 6f * m.Death.Value.Seconds));
            return;
        }
        s.Wrecked = false;
        // Its wheels: the ground that goes by, less on the inside of a turn.
        float turned = fresh ? 0f : Mathf.Wrap(yaw - s.Yaw, -MathF.PI, MathF.PI);
        s.Yaw = yaw;
        float radius = 0.2f;
        for (int p = 0; p < c.Kind.Length; p++)
            if (c.Kind[p] == MachineBone.Wheel) { radius = c.End[p].Y - c.Joint[p].Y; break; }
        float along = m.Speed * dt + (fresh ? 0f : more);
        s.WheelL += (along + c.Track * turned) / radius;
        s.WheelR += (along - c.Track * turned) / radius;
        int turns = (int)MathF.Floor(s.WheelL / MathF.Tau);
        if (!fresh) _wheelTurns += Math.Abs(turns - s.Turns);
        s.Turns = turns;

        bool struck = m.Blow != s.Blow && m.Since < 0.3f && s.Blow >= 0;
        s.Blow = m.Blow;
        if (c.Arm >= 0)
        {
            float to = ThrowAt(in m);
            if (fresh) (s.Arm, s.ArmVel) = (to, 0f);
            else Spring(ref s.Arm, ref s.ArmVel, to, 70f, 1f, dt);
            if (struck) _armShots++;
            // The windlass turns with the arm it hauls down, and stays where it is as that flies up without it.
            float w = (m.Since * Paced(m.Period, 5f) - WindFrom) / (WindTo - WindFrom), was = s.Drum;
            s.Drum = SpikeAt + PullTurn * WindPulls * Ratchet(w, WindPulls);
            if (!fresh && s.Drum > was && MathF.Floor((s.Drum - SpikeAt) / PullTurn - 0.5f) > MathF.Floor((was - SpikeAt) / PullTurn - 0.5f)) _windings++;
        }
        if (c.Log >= 0)
        {
            float to = SwingAt(in m, time, id);
            if (fresh) (s.Swing, s.SwingVel) = (to, 0f);
            else Spring(ref s.Swing, ref s.SwingVel, to, m.Fight > 0f ? 45f : 8f, 0.9f, dt);
            if (struck) _logBlows++;
        }
        if (c.Storeys > 0) StepTower(c, s, in m, fresh, dt);
    }

    /// <summary>How high (metres, over all the way down) a siege tower that is not at a wall carries its top floor, and the most each storey slides out of the one below.</summary>
    private const float RollingRaise = 34f * Sculpt.UnitSize, StoreyLift = 60f * Sculpt.UnitSize;

    /// <summary>How much of the time it takes to let its bridge down a siege tower winds its storeys up for: the bridge drops in the rest.</summary>
    private const float WindShare = 0.76f;

    private void StepTower(Machine c, MachineState s, in Motion m, bool fresh, float dt)
    {
        // At a wall, its top floor is wound up level with the top; one lower than the tower is stepped down to.
        float raise = m.Reach > 0f ? Math.Max(0f, m.Reach - c.Floor) : RollingRaise;
        float level = MathF.PI / 2f;
        if (m.Reach > 0f && m.Reach < c.Floor)
            level += MathF.Asin(Math.Clamp((c.Floor - m.Reach) / Math.Max(0.1f, c.End[c.Bridge].Y - c.Joint[c.Bridge].Y), 0f, 0.95f));
        bool down = m.Reach > 0f && m.Lower >= WindShare;
        if (fresh)
        {
            (s.Raise, s.Bridge, s.BridgeVel, s.Raising, s.Lowered) = (raise, down ? level : 0f, 0f, false, down);
            return;
        }
        float before = s.Raise;
        // The storeys are up by the time the bridge goes: as fast as that needs, and never slower than a steady wind.
        float left = m.Reach > 0f && m.Lower < WindShare ? (WindShare - m.Lower) * DeploySeconds : 0.25f;
        float rate = Math.Max(0.35f, m.Reach > 0f ? Math.Abs(raise - s.Raise) / Math.Max(0.15f, left) : 0f);
        s.Raise = Mathf.MoveToward(s.Raise, raise, rate * dt);
        bool raising = Math.Abs(s.Raise - raise) > 0.004f;
        if (s.Raising && !raising && m.Reach > 0f) _storeysRaised++;
        s.Raising = raising;
        if (raising) s.Drum += Math.Sign(s.Raise - before) * dt * WindPullsPerSecond * PullTurn;
        if (raising && Mathf.PosMod(s.Drum, PullTurn) < dt * WindPullsPerSecond * PullTurn) _windings++;
        if (down)
        {
            // Let go, it falls on its hinge, and bounces where it lands.
            s.BridgeVel += (2.5f + 11f * MathF.Sin(Math.Clamp(s.Bridge, 0f, MathF.PI))) * dt;
            s.Bridge += s.BridgeVel * dt;
            if (s.Bridge >= level)
            {
                if (!s.Lowered) _bridgesDown++;
                s.Lowered = true;
                s.Bridge = level;
                s.BridgeVel = s.BridgeVel > 0.6f ? -0.24f * s.BridgeVel : 0f;
            }
        }
        else
        {
            s.Lowered = false;
            s.BridgeVel = 0f;
            s.Bridge = Mathf.MoveToward(s.Bridge, 0f, 2.2f * dt);
        }
    }

    /// <summary>Seconds a siege tower takes to let its bridge down (the core's TowerDeployTicks).</summary>
    private const float DeploySeconds = Rts.Sim.Economy.EconomySystem.TowerDeployTicks / (float)Rts.Sim.Simulation.TicksPerSecond;
    private const float WindPullsPerSecond = 2.3f;

    /// <summary>
    /// Where every part of <paramref name="c"/> is (<paramref name="turn"/>, <paramref name="at"/>: turned and about its
    /// joint, in the machine's own frame), and which are not there (<paramref name="gone"/>);
    /// <paramref name="noStone"/> if its cup is empty.
    /// </summary>
    private static void PoseMachine(Machine c, MachineState s, in Motion m, float time, int id, Span<M3> turn, Span<Vector3> at, Span<bool> gone, out bool noStone)
    {
        noStone = false;
        float dead = m.Death is { } d ? Math.Max(0f, d.Seconds) : 0f;
        // The frame: jolting along on its wheels, rocked by its own blows and by those it takes.
        float roll = Math.Min(1f, m.Speed / 0.5f) * m.Stride;
        float pitch = roll * 0.012f * MathF.Sin(s.WheelL * 1.7f), tilt = roll * 0.012f * MathF.Sin(s.WheelR * 1.3f + 1f);
        float lift = roll * 0.006f * MathF.Abs(MathF.Sin(s.WheelL * 2.3f)), ahead = 0f;
        if (c.Arm >= 0 && m.Since < 2f)
        {
            // The arm slams into its bolster: the frame is thrown forward and up behind, drops back and rocks.
            float a = m.Since;
            pitch += 0.13f * MathF.Sin(Math.Min(a * 10.5f, MathF.PI)) * (a < 0.3f ? 1f : 0f) - (a >= 0.3f ? 0.028f * MathF.Exp(-5f * (a - 0.3f)) * MathF.Sin((a - 0.3f) * 16f) : 0f);
            ahead += 0.06f * MathF.Exp(-3f * a) * MathF.Sin(Math.Min(a * 7f, MathF.PI));
        }
        if (c.Log >= 0 && m.Fight > 0f && m.Since < 1.2f)
        {
            float a = m.Since;
            pitch -= 0.03f * m.Fight * MathF.Exp(-6f * a) * MathF.Sin(a * 19f);
            ahead -= 0.05f * m.Fight * MathF.Exp(-5f * a) * MathF.Sin(Math.Min(a * 9f, MathF.PI));
        }
        if (m.Flinch > 0f)
        {
            tilt -= 0.05f * m.Flinch * m.FlinchX;
            pitch += 0.03f * m.Flinch * m.FlinchZ;
        }
        if (dead > 0f && c.Storeys == 0)
        {
            // Destroyed, its frame drops off its wheels, lands hard on one corner and lies there.
            float side = Chance(id, 5) < 0.5f ? -1f : 1f, fall = Math.Min(1f, dead / 0.4f), bounce = dead > 0.4f ? 0.25f * MathF.Exp(-6f * (dead - 0.4f)) * MathF.Abs(MathF.Sin(13f * (dead - 0.4f))) : 0f;
            float down = fall * fall - bounce;
            lift -= down * (c.Joint[0].Y - 0.05f);
            tilt += side * 0.13f * down;
            pitch += (Chance(id, 6) - 0.4f) * 0.12f * down;
        }
        var frame = M3.Identity;
        frame.TurnX(pitch);
        frame.TurnZ(tilt);
        // Tipped about the axle it goes up on: its wheels stay on the ground.
        var about = new Vector3(0f, 0f, pitch > 0f ? c.FrontAxle : c.BackAxle);
        turn[0] = frame;
        at[0] = about + frame.Of(c.Joint[0] - about) + new Vector3(0f, lift, ahead);

        // The storeys share the climb between them; past what they have, each of the two in the middle is stretched.
        float each = 0f, more = 0f;
        if (c.Storeys > 0)
        {
            each = Math.Min(StoreyLift, s.Raise / c.Storeys);
            more = Math.Max(0f, s.Raise - StoreyLift * c.Storeys) / Math.Max(1, c.Storeys - 1);
        }
        int storey = 0, piece = 0;
        for (int p = 1; p < c.Kind.Length; p++)
        {
            int up = c.Above[p];
            var t = turn[up];
            var from = c.Joint[p] - c.Joint[up];
            var o = at[up] + turn[up].Of(from);
            switch (c.Kind[p])
            {
                case MachineBone.Wheel:
                {
                    float side = c.Joint[p].X < 0f ? -1f : 1f, r = c.End[p].Y - c.Joint[p].Y;
                    if (dead > 0f && c.Storeys == 0)
                    {
                        // It comes off its axle, runs on a little and falls flat.
                        float over = Ease(Math.Clamp((dead - 0.1f - 0.25f * Chance(id, p)) / 0.7f, 0f, 1f)), go = 1f - MathF.Exp(-2.5f * dead);
                        t = M3.Identity;
                        t.TurnY((Chance(id, p + 20) - 0.5f) * 1.6f * go);
                        t.TurnZ(-side * 1.47f * over);
                        t.TurnX((side < 0f ? s.WheelL : s.WheelR) + go * 2f);
                        o = c.Joint[p] + new Vector3(side * (0.1f + 0.35f * Chance(id, p + 40)) * go, 0f, (Chance(id, p + 60) - 0.4f) * 0.6f * go);
                        o.Y = Mix(r, 0.05f, over);
                    }
                    else t.TurnX(side < 0f ? s.WheelL : s.WheelR);
                    break;
                }
                case MachineBone.Arm:
                    t.TurnX(dead > 0f ? s.Arm * Math.Max(0f, 1f - dead * dead * 5f) : s.Arm);
                    break;
                case MachineBone.Stone:
                    // Gone with the shot, until the next is in.
                    noStone = m.Since * Paced(m.Period, 5f) < LoadAt;
                    if (dead > 0f)
                    {
                        var rolled = new Vector3(0.35f + 0.3f * Chance(id, 9), 0f, -0.5f) * (1f - MathF.Exp(-2f * dead));
                        o += rolled;
                        o.Y = Math.Max(0.1f, o.Y - 4.9f * dead * dead);
                    }
                    break;
                case MachineBone.Drum:
                    t.TurnX(-s.Drum);
                    break;
                case MachineBone.Log:
                {
                    // Level however far it swings: its chains are all of a length.
                    float a = s.Swing;
                    o += frame.Of(0f, c.Hang * (1f - MathF.Cos(a)), c.Hang * MathF.Sin(a));
                    if (dead > 0f)
                    {
                        // The chains part, first one end and then the other.
                        float fall = Math.Max(0f, dead - 0.12f), low = 0.16f;
                        float drop = Math.Min(o.Y - low, 4.9f * fall * fall);
                        o.Y -= drop;
                        t = M3.Identity;
                        t.TurnY(0.16f * Math.Min(1f, dead));
                        t.TurnX(0.22f * MathF.Sin(Math.Min(1f, fall / 0.35f) * MathF.PI));
                    }
                    break;
                }
                case MachineBone.Chain:
                    t.TurnX(dead > 0f ? 0.3f * MathF.Exp(-dead) * MathF.Sin(6f * dead + p) : -s.Swing);
                    if (dead > 0.12f) Shorten(ref t, 0.55f);
                    break;
                case MachineBone.Storey:
                    storey++;
                    o += turn[up].Of(0f, each + (storey > 1 ? more : 0f), 0f);
                    if (more > 0f && storey < c.Storeys)
                    {
                        float tall = c.End[p].Y - c.Joint[p].Y;
                        t = frame;
                        Shorten(ref t, (tall + more) / tall);
                    }
                    else t = frame;
                    break;
                case MachineBone.Bridge:
                    t.TurnX(s.Bridge);
                    break;
                case MachineBone.Flag:
                {
                    // Streaming out behind it, snapping in the wind and more so as it goes.
                    float wind = 0.22f + 0.2f * roll;
                    t.TurnY(wind * MathF.Sin(time * 3.4f + id) + 0.5f * wind * MathF.Sin(time * 7.9f + id * 1.7f) + 0.35f * (1f - roll));
                    break;
                }
                case MachineBone.Load:
                {
                    int k = piece++;
                    float laid = k < s.Laid.Length ? s.Laid[k] : 0f;
                    if (laid <= 0f) { gone[p] = true; break; }
                    if (dead > 0f)
                    {
                        // Shot out of the bed as that drops, over the side it went down on, and lying where it fell.
                        float go = 1f - MathF.Exp(-3.2f * dead), side = Chance(id, 5) < 0.5f ? -1f : 1f;
                        t = M3.Identity;
                        t.TurnY((Chance(id, p + 70) - 0.5f) * 1.1f * go);
                        t.TurnZ(-side * (k % 2 == 0 ? 0.35f : 0.8f) * MathF.Sin(MathF.PI * Math.Min(1f, dead / 0.7f)));
                        o += new Vector3(side * (k % 2 == 0 ? 0.5f : 0.62f), 0f, 0.1f - 0.45f * (k % 2)) * go;
                        o.Y = Math.Max(0.02f, o.Y + 0.25f * MathF.Sin(MathF.PI * Math.Min(1f, dead / 0.5f)) - 4.9f * dead * dead);
                        break;
                    }
                    // Jolted about a little as it goes.
                    o.Y += roll * 0.01f * MathF.Abs(MathF.Sin(s.WheelL * 3.1f + k));
                    Lay(laid, ref t, ref o);
                    break;
                }
                case MachineBone.Rope:
                {
                    // Stretched from where it is made fast to whatever moves: the arm, or the bridge.
                    int to = c.Bridge >= 0 ? c.Bridge : c.Arm;
                    if (to < 0) break;
                    if (dead > 0.1f) { gone[p] = true; break; }
                    var end = at[to] + turn[to].Of(c.End[p] - c.Joint[to]);
                    float reach = 1f;
                    if (c.Arm >= 0)
                    {
                        // Slipped off as the arm is let go, and made fast to it again to wind it down.
                        float since = m.Since * Paced(m.Period, 5f);
                        if (Loosed(in m, out _) || since < WindFrom - 0.3f) { gone[p] = true; break; }
                        reach = Math.Clamp((since - (WindFrom - 0.3f)) / 0.25f, 0.05f, 1f);
                    }
                    t = Stretched(c.End[p] - c.Joint[p], (end - o) * reach);
                    break;
                }
            }
            turn[p] = t;
            at[p] = o;
        }
    }

    /// <summary>Squeezes or stretches what <paramref name="t"/> turns along its own height.</summary>
    private static void Shorten(ref M3 t, float k) => (t.Xy, t.Yy, t.Zy) = (t.Xy * k, t.Yy * k, t.Zy * k);

    /// <summary>The turn and stretch that lay a rope modelled along <paramref name="was"/> along <paramref name="now"/>.</summary>
    private static M3 Stretched(Vector3 was, Vector3 now)
    {
        float l0 = was.Length(), l1 = now.Length();
        if (l0 < 1e-4f || l1 < 1e-4f) return M3.Identity;
        var along = was / l0;
        var turn = M3.FromQuat(Arc(along, now / l1, Vector3.Right));
        float more = l1 / l0 - 1f;
        return M3.Cols(turn.Of(Vector3.Right + along * (more * along.X)), turn.Of(Vector3.Up + along * (more * along.Y)), turn.Of(Vector3.Back + along * (more * along.Z)));
    }

    /// <summary>A siege tower brought down goes over onto its side, slowly for its height, about the wheels on that side.</summary>
    private static void Overturn(float dead, Machine c, int id, ref M3 root, ref Vector3 where)
    {
        float over = Toppled(Math.Max(0f, dead - 0.15f) * 0.5f, 1.5f);
        if (over <= 0f) return;
        float side = Chance(id, 5) < 0.5f ? -1f : 1f;
        var hinge = new Vector3(side * c.Track, 0f, 0f);
        var heading = root;
        root.TurnZ(-side * over);
        where += heading.Of(hinge) - root.Of(hinge);
    }

    private static Color MachineTint(MachineBone kind, int part) => kind switch
    {
        MachineBone.Frame => new Color(1f, 1f, 1f),
        MachineBone.Wheel => (part & 1) == 0 ? new Color(0.3f, 0.45f, 1f) : new Color(0.3f, 0.85f, 1f),
        MachineBone.Arm or MachineBone.Log => new Color(1f, 0.6f, 0.15f),
        MachineBone.Stone => new Color(0.7f, 0.3f, 0.9f),
        MachineBone.Drum => new Color(0.3f, 0.85f, 0.3f),
        MachineBone.Rope or MachineBone.Chain => new Color(1f, 0.95f, 0.3f),
        MachineBone.Storey => new Color(0.55f + 0.1f * (part % 4), 0.55f, 0.6f),
        MachineBone.Bridge => new Color(1f, 0.55f, 0.8f),
        MachineBone.Load => new Color(0.8f, 0.75f, 0.3f + 0.1f * (part % 6)),
        _ => new Color(1f, 0.3f, 0.3f),
    };
}
