using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Strike = Rts.Game.Detail.Strike;

namespace Rts.Game;

/// <summary>
/// Hunters on the hunt, close up (the poses: DetailedUnits.Hunting.cs). Each is followed through it: what it stalks and
/// how near that is, how long it has still to take aim, when its arrow went, and the deer it shot, which it stoops to
/// where it fell and carries off over its shoulders in place of the body lying there.
///
/// The rules send a hunter on the very tick its arrow goes and the tick it gets to its kill. Drawn, it stands a moment
/// each time, and goes after where the rules have it, the way that went, a little faster until it is there again.
/// A look only: read from the match, never written to it.
/// </summary>
public partial class UnitRenderer
{
    /// <summary>--hunters=off: hunters with nothing in hand for their trade, their kill gone into a sack.</summary>
    public static bool Hunting = true;

    /// <summary>How close (blocks) a hunter is to its game when it is bent lowest, and how far off when it begins to bend.</summary>
    private const float CreepNear = 8.5f, CreepFrom = 15f;

    /// <summary>How long (seconds) it keeps its place after its shot and to get the deer up, and how much faster (as a share) it goes until it has made that up.</summary>
    private const float ShotHold = 0.5f, KillHold = DetailedUnits.GameSeconds, MakesUp = 0.45f;

    /// <summary>How near (blocks) a hunter goes to the middle of its kill to take it up, how fast (blocks a second), and how far at most out of its way.</summary>
    private const float KillReach = 0.8f, KillSteps = 3.2f, KillWay = 2f;

    private sealed class Hunter
    {
        /// <summary>The game it is after or has shot (a unit's id), and where that is or fell (blocks).</summary>
        public int Prey;
        public Vector2 At;
        /// <summary>When (match seconds) it set out after that, when it shot it, when it got to it, and when it is right by it and bends to it.</summary>
        public double Since, Shot = -99, Got = -99, Bends = -99;
        public bool Stalking, Fetching, Knee, Cleared;
        /// <summary>The seconds to its shot while it takes aim.</summary>
        public float ToShot = DetailedUnits.Hunt.Never, Creep;
        /// <summary>Where the kill lies (metres), the way a deer borne off from there is turned, and how far over onto its side it is.</summary>
        public Vector3 Kill;
        public float KillYaw, KillOver;
        /// <summary>Where the rules have had it since it began to stand still, how long it is still to, and how far behind them it is (seconds).</summary>
        public readonly List<(double When, Vector3 At)> Path = new();
        public double Last;
        public float Hold, Behind;
        /// <summary>How far (blocks) it is drawn from there, up to its kill: the rules have that where it stood, and it has fallen a way off.</summary>
        public Vector2 Step;
        public int Frame;
    }

    private readonly Dictionary<int, Hunter> _hunters = new();
    private static readonly Dictionary<int, Vector3> Lagging = new();
    private int _stalks, _huntShots, _killsLifted, _huntersKnelt, _crept;
    private float _mostBehind;

    /// <summary>For scripted tests: the hunters seen to set out after game, to bend low near it, to go down on a knee, to loose an arrow and to take up their kill, and the longest one was behind where the rules had it (seconds).</summary>
    public string DescribeHunters() => $"stalks={_stalks} stalkers_crept={_crept} hunters_knelt={_huntersKnelt} hunters_shot={_huntShots} kills_lifted={_killsLifted} "
        + string.Create(System.Globalization.CultureInfo.InvariantCulture, $"hunters_behind={_mostBehind:0.0}");

    /// <summary>One of <see cref="DescribeHunters"/>'s counts by a short name, or how many are at it now, for a script to wait on.</summary>
    public int HuntSeen(string what)
    {
        switch (what)
        {
            case "shot": return _huntShots;
            case "lifted": return _killsLifted;
            case "knelt": return _huntersKnelt;
            case "crept": return _crept;
        }
        return HunterAt(what) >= 0 ? 1 : 0;
    }

    /// <summary>A hunter at <paramref name="what"/> now (its index; stalking, near, aiming, drawing, carrying), or -1, for a script's camera.</summary>
    public int HunterAt(string what)
    {
        foreach (var (id, h) in _hunters)
        {
            int i = _sim.Units.IndexOf(id);
            if (i >= 0 && what switch
                {
                    "stalking" => h.Stalking, "near" => h.Stalking && h.Creep > 0.5f, "aiming" => h.ToShot < DetailedUnits.Hunt.Never, "drawing" => h.ToShot < 2.2f,
                    "fetching" => h.Fetching, "carrying" => h.Got > 0 && _sim.Units.CarryAmount[i] > 0, _ => false,
                }) return i;
        }
        return -1;
    }

    /// <summary>
    /// Follows unit i, if it works a hunter's lodge, through its hunt, and puts it at (x, z) (blocks) where it is drawn:
    /// behind where the rules have it for a while after it has stood still. Null for one that hunts nothing.
    /// </summary>
    private Hunter? StepHunter(int i, int id, float alpha, ref float x, ref float z, ref float pace, out float rise)
    {
        rise = 0f;
        var u = _sim.Units;
        if (!Hunting || !DetailedUnits.Trades || u.Job[i] != UnitJob.Quarry || !_sim.Economy.Hunts(i, out _) || !Handy(_modelByOwnerDef[LookOwner(i) & 7][LookDef(i)]))
        {
            if (_hunters.Remove(id)) Lagging.Remove(id);
            return null;
        }
        if (!_hunters.TryGetValue(id, out var h)) _hunters[id] = h = new Hunter();
        double now = (_sim.Tick - 1 + (double)alpha) / Simulation.TicksPerSecond;
        if (h.Frame < _frame - 2)
        {
            h.Path.Clear();
            (h.Hold, h.Behind) = (0f, 0f);
        }
        h.Frame = _frame;
        bool stalks = _sim.Economy.Stalks(i, out int prey, out int aimed, out int needed), fetches = _sim.Economy.FetchesKill(i);
        if (stalks)
        {
            if (!h.Stalking || h.Prey != prey)
            {
                (h.Prey, h.Since, h.Creep, h.Cleared, h.Kill) = (prey, now, 0f, false, Vector3.Zero);
                // Every other one from the knee.
                h.Knee = ((id * 7 + prey * 13) & 1) == 0;
                _stalks++;
            }
            if (u.IndexOf(prey) is int p and >= 0)
            {
                h.At = new Vector2(Mathf.Lerp(u.PrevX[p].ToFloat(), u.X[p].ToFloat(), alpha), Mathf.Lerp(u.PrevZ[p].ToFloat(), u.Z[p].ToFloat(), alpha));
                float creep = Math.Clamp((CreepFrom - h.At.DistanceTo(new Vector2(x, z))) / (CreepFrom - CreepNear), 0f, 1f);
                if (h.Creep <= 0.8f && creep > 0.8f) _crept++;
                h.Creep = creep;
            }
            bool aims = aimed > 0;
            if (aims && h.ToShot >= DetailedUnits.Hunt.Never) _huntersKnelt++;
            h.ToShot = aims ? Math.Max(0f, (needed - aimed + 1 - alpha) / Simulation.TicksPerSecond) : DetailedUnits.Hunt.Never;
        }
        else
        {
            h.ToShot = DetailedUnits.Hunt.Never;
            if (fetches && h.Stalking)
            {
                // Its arrow is gone. (Seen late, in a run that does not draw every frame: when it went is known.)
                h.Shot = now;
                foreach (var d in _sim.Combat.Deaths)
                    if (d.Id == h.Prey && d.Killer == id) h.Shot = Math.Min(now, d.Tick / (double)Simulation.TicksPerSecond);
                _huntShots++;
                if (now - h.Shot < 0.2) Stand(h, ShotHold, now, x, u, i, alpha, z);
            }
            else if (!fetches && h.Fetching && u.CarryAmount[i] > 0)
            {
                h.Got = h.Bends = now;
                _killsLifted++;
                foreach (var c in _corpses)
                    if (c.Death.Id == h.Prey)
                    {
                        const float bs = ChunkMesher.BlockSize;
                        // (The middle of it as it lies, over on its side, where that is drawn.)
                        h.At = _detail.MiddleOf(h.Prey, out var lies) ? new Vector2(lies.X, lies.Z) / bs : new Vector2(c.X + c.PushX, c.Z + c.PushZ);
                        h.Kill = new Vector3(h.At.X, c.Y, h.At.Y) * bs;
                        // Borne with its head at the bearer's +x side, its back to the rear.
                        (h.KillYaw, h.KillOver) = (c.Yaw + c.Turn - MathF.PI / 2f, DetailedUnits.FallsTo(h.Prey) * 1.45f);
                        float way = Math.Clamp(h.At.DistanceTo(new Vector2(x, z)) - KillReach, 0f, KillWay) / KillSteps;
                        h.Bends = now + way;
                        Stand(h, KillHold + way, now, x, u, i, alpha, z);
                        break;
                    }
            }
        }
        // What it shot lies there until it has come for it.
        if (fetches)
            foreach (var c in _corpses)
                if (c.Death.Id == h.Prey) c.Stay = Math.Max(c.Stay, SinceDeath(c.Death, alpha) + 1.5f);
        (h.Stalking, h.Fetching) = (stalks, fetches);
        // The body is off the ground once it is on its shoulders' way.
        if (!h.Cleared && h.Got > 0 && h.Kill != Vector3.Zero && now - h.Bends >= DetailedUnits.GameSeconds * DetailedUnits.GameHold)
        {
            h.Cleared = true;
            _corpses.RemoveAll(c => c.Death.Id == h.Prey);
        }
        Linger(h, id, now, u, i, alpha, ref x, ref z, ref pace, ref rise);
        return h;
    }

    /// <summary>The lab's hunters (--lab=hunt:MODELS): off after something, bent low, waiting, the shot, the deer got up and borne off, and thrown down; every other one shoots from the knee.</summary>
    private static void LabHunt(float t, int k, Vector3 at, float yaw, float pace, ref DetailedUnits.Motion mo)
    {
        const float each = 16f, aims = 4.2f, shot = 8.2f, got = 9.6f, off = 10.8f, home = 14.6f;
        float u = Mathf.PosMod(t, each);
        mo.Trade = DetailedUnits.Tool.Bow;
        mo.Hunt = new DetailedUnits.Hunt
        {
            Stalk = u - 0.6f, Creep = Mathf.SmoothStep(1.8f, 3.2f, u), Knee = (k & 1) == 1,
            ToShot = u is > aims and < shot ? shot - u : DetailedUnits.Hunt.Never, Loosed = u < shot ? DetailedUnits.Hunt.Never : u - shot,
        };
        if (u > 0.6f && u < shot + DetailedUnits.LoosedSeconds) (mo.Style, mo.Period, mo.Since, mo.Fight) = (Strike.Hunt, 2f, 0f, Mathf.SmoothStep(0.6f, 0.8f, u) * (1f - Mathf.SmoothStep(shot + 0.55f, shot + 0.75f, u)));
        mo.Stride = Mathf.SmoothStep(1f, 1.3f, u) * (1f - Mathf.SmoothStep(aims - 0.3f, aims, u)) + Mathf.SmoothStep(off, off + 0.3f, u) * (1f - Mathf.SmoothStep(home - 0.3f, home, u));
        mo.Walk = Mathf.PosMod(t * pace, Mathf.Tau);
        mo.Speed = LabSpeed * mo.Stride;
        if (u is < got or > home) return;
        (mo.Burden, mo.Load) = (DetailedUnits.Burden.Game, 1f);
        if (u > got + 0.5f) return;
        (mo.Hunt.Kill, mo.Hunt.KillYaw, mo.Hunt.KillOver) = (at + new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw)) * 0.45f, yaw, 1.45f);
    }

    private static void Stand(Hunter h, float seconds, double now, float x, UnitStore u, int i, float alpha, float z)
    {
        if (h.Behind <= 0f && h.Hold <= 0f)
        {
            h.Path.Clear();
            h.Path.Add((now, new Vector3(x, Mathf.Lerp(u.PrevY[i], u.Y[i], alpha), z)));
            h.Last = now;
        }
        h.Hold += seconds;
    }

    /// <summary>Puts a hunter that stood still where it is by now on the way the rules have gone since.</summary>
    private void Linger(Hunter h, int id, double now, UnitStore u, int i, float alpha, ref float x, ref float z, ref float pace, ref float rise)
    {
        // Anything that moves it at a stroke, or sets upon it, has it where the rules do.
        bool off = h.Hold <= 0f && h.Behind <= 0f || Math.Abs(u.Y[i] - u.PrevY[i]) > 1 || u.Aboard[i] != 0 || u.Rout[i] > 0 || now < h.Last;
        if (off)
        {
            (h.Hold, h.Behind, h.Step) = (0f, 0f, Vector2.Zero);
            h.Path.Clear();
            Lagging.Remove(id);
            return;
        }
        float dt = (float)(now - h.Last), stood = Math.Min(h.Hold, dt);
        h.Last = now;
        h.Hold -= stood;
        h.Behind = Math.Max(0f, h.Behind + stood - (dt - stood) * MakesUp);
        _mostBehind = Math.Max(_mostBehind, h.Behind);
        float y = Mathf.Lerp(u.PrevY[i], u.Y[i], alpha);
        var here = new Vector3(x, y, z);
        h.Path.Add((now, here));
        double then = now - h.Behind;
        int k = h.Path.Count - 1;
        while (k > 0 && h.Path[k - 1].When > then) k--;
        if (k > 1) h.Path.RemoveRange(0, k - 1);
        var (b, to) = h.Path[Math.Min(k, h.Path.Count - 1)];
        var at = to;
        if (k > 0)
        {
            var (a, from) = h.Path[0];
            at = b > a ? from.Lerp(to, (float)Math.Clamp((then - a) / (b - a), 0.0, 1.0)) : to;
        }
        pace = h.Hold > 0f ? 0f : pace * (1f + MakesUp);
        // The last of the way to its kill, and off from there again as it goes.
        var aside = Vector2.Zero;
        if (h.Hold > 0f && h.Got >= h.Shot && h.Kill != Vector3.Zero)
        {
            aside = h.At - new Vector2(at.X, at.Z);
            float far = aside.Length();
            aside = far > KillReach ? aside * (Math.Min(far - KillReach, KillWay) / far) : Vector2.Zero;
            if (h.Step.DistanceTo(aside) > 0.02f) pace = KillSteps;
        }
        h.Step = h.Step.MoveToward(aside, dt * KillSteps);
        (at.X, at.Z) = (at.X + h.Step.X, at.Z + h.Step.Y);
        (x, z, rise) = (at.X, at.Z, at.Y - y);
        Lagging[id] = at - here;
    }

    /// <summary>What hunter <paramref name="h"/> (unit i) is at, as its body shows it.</summary>
    private DetailedUnits.Hunt HuntOf(Hunter h, float alpha)
    {
        double now = (_sim.Tick - 1 + (double)alpha) / Simulation.TicksPerSecond;
        float loosed = (float)(now - h.Shot);
        return new DetailedUnits.Hunt
        {
            Stalk = h.Stalking ? (float)(now - h.Since) : DetailedUnits.Hunt.Never,
            Creep = h.Creep,
            ToShot = h.ToShot,
            Loosed = h.Stalking || loosed < 0f ? DetailedUnits.Hunt.Never : loosed,
            Knee = h.Knee,
            Kill = h.Kill,
            KillYaw = h.KillYaw,
            KillOver = h.KillOver,
        };
    }

    /// <summary>Whether hunter <paramref name="h"/>, with a deer to its name by the rules, is drawn right by it yet, to take it up.</summary>
    private bool AtKill(Hunter h, float alpha) => h.Hold <= 0f || (_sim.Tick - 1 + (double)alpha) / Simulation.TicksPerSecond >= h.Bends;

    /// <summary>Whether hunter <paramref name="h"/> is after its game, or has just let go of its arrow: its bow up, not carried.</summary>
    private bool Hunts(Hunter h, float alpha) => h.Stalking || h.Fetching && (_sim.Tick - 1 + (double)alpha) / Simulation.TicksPerSecond - h.Shot < DetailedUnits.LoosedSeconds;

    /// <summary>Which way a hunter at (x, z) faces: to its game once that is near or shot, to its kill as it stoops to it; null to go the way it goes.</summary>
    private static (float X, float Z)? HuntFacing(Hunter h, float x, float z, bool hunts) =>
        hunts && (h.Creep > 0.35f || !h.Stalking) || h.Hold > 0f ? (h.At.X - x, h.At.Y - z) : null;
}
