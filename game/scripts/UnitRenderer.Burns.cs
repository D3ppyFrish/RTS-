using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Game;

// Units on fire (the look only: what the fire takes off them is the rules'): those standing in burning oil, by burning
// trees or by lava, and those struck by a fire pot, the dragon or a boss's move that burns. Here each is followed from
// catching fire to the last of the smoke, on the match's clock: it burns on for a while once it is out of the fire, goes
// out at once in water, and keeps the soot. One that burns to death runs blind for a few steps first. How it moves is
// Detail/DetailedUnits.Burns.cs's, the flames on it CombatRenderer.Burns.cs's.
public partial class UnitRenderer
{
    /// <summary>--burns=off: fire shows nothing on whom it burns, as it used to.</summary>
    public static bool Burns { get; set; } = true;

    /// <summary>How long (seconds) one burns on once nothing feeds it any more, at least and at most.</summary>
    private const float BurnsOn = 1.3f, BurnsOnAtMost = 2.3f;
    /// <summary>How scorched (0..1) one gets that lives through it, and how long (seconds) it stays black before that wears off.</summary>
    private const float Scorched = 0.26f, SootStays = 6f;
    /// <summary>Seconds the dead burn on where they lie, and one burning to death stumbles about first, at least and at most.</summary>
    private const float PyreSeconds = 3.6f, StumbleSeconds = 0.75f, StumbleAtMost = 1.25f;
    /// <summary>How fast (blocks a second) one stumbles, burning to death.</summary>
    private const float StumblePace = 1.5f;

    private sealed class Alight
    {
        /// <summary>The tick it caught, and the last tick anything set it alight.</summary>
        public long Began, Fed;
        /// <summary>How hard it burns, how scorched it is and how much it smokes (each 0..1), and the seconds it has been out.</summary>
        public float Fire, Char, Smoke, Out;
        public bool Burning, Doused;
        public long Frame;
    }

    /// <summary>One on fire (or smoking) as it is drawn: its body, how it burns, how high (metres) the ground under it is, and which way it goes and how fast (metres a second).</summary>
    public readonly record struct Blaze(DetailedUnits.Tie Tie, DetailedUnits.Burn Burn, float Ground, Vector3 Way);

    private readonly Dictionary<int, Alight> _alight = new();
    private readonly List<int> _burntOut = new();
    /// <summary>Those a shot or a blast of fire has struck, by the tick it is seen to get to them.</summary>
    private readonly Dictionary<int, long> _litAt = new();
    private readonly List<(int Id, DetailedUnits.Burn Burn, Vector3 At, float Yaw, float Ground, float Tall, bool Beast, Vector3 Way, string Model)> _burning = new();
    private readonly List<Blaze> _blazes = new();
    private long _burnTick = -1;
    private bool _burnStep;
    private int _caughtFire, _wentOut, _dousedInWater, _burntDead, _mostAlight;

    public enum BurnSound { Caught, Doused, Out }

    /// <summary>Those that caught fire or went out since <c>Sounds.Burnt</c> last asked: where, how big it is (1 a man), whether it has a voice to cry out with, and what happened.</summary>
    public readonly List<(Vector3 At, float Size, bool Voice, BurnSound What)> BurnsHeard = new();

    /// <summary>For scripted tests: units seen catching fire, those that put it out, those that water put out and those that burnt to death so far; those alight now, and the most at once.</summary>
    public string DescribeBurns()
    {
        int now = 0;
        foreach (var b in _burning) if (b.Burn.Fire > 0f) now++;
        return $"caught_fire={_caughtFire} burnt_out={_wentOut} doused={_dousedInWater} burnt_dead={_burntDead} alight={now} most_alight={_mostAlight} {_detail.DescribeBurns()}";
    }

    /// <summary>One of <see cref="DescribeBurns"/>'s counts by a short name, for a script to wait on.</summary>
    public int BurnSeen(string what) => what switch { "caught" => _caughtFire, "out" => _wentOut, "doused" => _dousedInWater, "dead" => _burntDead, _ => _burning.Count };

    /// <summary>For scripted input: the unit that caught fire last (its id), 0 for none, and where the one that burnt to death last was (metres).</summary>
    public int BurnLast { get; private set; }
    public Vector3? BurntAt { get; private set; }

    /// <summary>How loud the crackle of those on fire is round <paramref name="focus"/> (metres), the nearer and more the louder.</summary>
    public float FlamesNear(Vector3 focus, float range)
    {
        float sum = 0f;
        foreach (var b in _burning)
        {
            float d = new Vector2(b.At.X - focus.X, b.At.Z - focus.Z).Length();
            if (d < range) sum += (1f - d / range) * b.Burn.Fire * 0.8f;
        }
        return sum;
    }

    /// <summary>Those on fire or smoking this frame, living and dead.</summary>
    public IReadOnlyList<Blaze> Blazes()
    {
        _blazes.Clear();
        foreach (var (id, burn, at, stands, ground, tall, beast, way, model) in _burning)
        {
            int k = _detail.Tied.FindIndex(t => t.Id == id);
            // (The dead too far off to tell lie along the ground.)
            bool lies = burn.Dead && burn.Dying >= 1f;
            float yaw = !burn.Dead && id >= 0 && id < _yawById.Length ? _yawById[id] : stands, high = lies ? 0.4f * tall : tall;
            var tie = k >= 0 ? _detail.Tied[k] : _detail.Hull(model, id, at, yaw, high) ?? StandIn(id, default, at, yaw, high, beast || lies);
            _blazes.Add(new Blaze(tie, burn, ground, way));
        }
        return _blazes;
    }

    /// <summary>Forgets those that are gone or cold, and finds whom fire has struck since the last tick drawn.</summary>
    private void FindBurns()
    {
        _burning.Clear();
        long tick = _sim.Tick;
        if (tick < _burnTick)
        {
            // Played back from an earlier tick (a replay rewound).
            _alight.Clear();
            _litAt.Clear();
            _burnTick = tick;
        }
        _burnStep = tick != _burnTick;
        if (!_burnStep || !Burns) { _burnTick = tick; return; }
        var u = _sim.Units;
        if (_alight.Count > 0)
        {
            _burntOut.Clear();
            foreach (var (id, c) in _alight) if (u.IndexOf(id) < 0 || c.Frame < _frame - 900) _burntOut.Add(id);
            foreach (int id in _burntOut) _alight.Remove(id);
        }
        if (_litAt.Count > 0)
        {
            _burntOut.Clear();
            foreach (var (id, at) in _litAt) if (at < tick - 2 * Simulation.TicksPerSecond) _burntOut.Add(id);
            foreach (int id in _burntOut) _litAt.Remove(id);
        }
        // (What was done in the tick the match stood at last time carries that tick.)
        var shots = _sim.Combat.Shots;
        for (int k = shots.Count - 1; k >= 0 && shots[k].Tick >= _burnTick; k--)
        {
            var shot = shots[k];
            if (shot.Blocked || shot.Attacker <= 0 || u.IndexOf(shot.Attacker) is not (int by and >= 0)) continue;
            var def = _sim.Content.Units[u.Def[by]];
            if (!def.Ignites) continue;
            long lands = shot.Tick + (long)CombatRenderer.Flight(shot.Ranged, shot.Splash);
            if (shot.Target != 0) _litAt[shot.Target] = lands;
            if (shot.Splash) LightRound(shot.ToX.ToFloat(), shot.ToZ.ToFloat(), def.Splash.ToFloat(), u.Owner[by], lands);
        }
        foreach (var l in _sim.Combat.Landings)
            if (l.Tick >= _burnTick && l.Move.Burns > 0)
                LightRound(l.X.ToFloat(), l.Z.ToFloat(), l.Move.Radius.ToFloat(), u.IndexOf(l.Boss) is int b and >= 0 ? u.Owner[b] : -1, l.Tick);
        _burnTick = tick;
    }

    /// <summary>Whoever is no friend of <paramref name="owner"/> within <paramref name="radius"/> blocks of a burst of fire at (x, z) catches it as it lands.</summary>
    private void LightRound(float x, float z, float radius, int owner, long lands)
    {
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
        {
            float dx = u.X[i].ToFloat() - x, dz = u.Z[i].ToFloat() - z;
            if (dx * dx + dz * dz <= radius * radius && u.Owner[i] != owner) _litAt[u.Id[i]] = lands;
        }
    }

    /// <summary>Whether fire takes hold of one like <paramref name="def"/>: not of the dragon, a shade, or what is made of stone.</summary>
    private static bool TakesFire(UnitDef def) =>
        def.Dragon == null && def.Incorporeal == 0 && def.Stone == null && def.Ooze == null && !def.IsBoat && (def.Bleeds || def.Undead || def.FallsAsTree || def.Machine);

    /// <summary>Whether something feeds the fire on unit <paramref name="i"/> this tick.</summary>
    private bool InFire(int i, int id, UnitDef def, bool alight)
    {
        if (_litAt.TryGetValue(id, out long at) && _sim.Tick >= at)
        {
            _litAt.Remove(id);
            return true;
        }
        if (_sim.Combat.InBurningOil(i)) return true;
        var u = _sim.Units;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt(), y = u.Y[i];
        if (_sim.Fire.HeatAt(x, y, z) > 0) return true;
        // (Lava is looked for now and then: it does not come and go.)
        return !def.CaveWise && (alight || ((_sim.Tick + id) & 3) == 0) && ByLava(x, y, z);
    }

    /// <summary>
    /// Whether lava burns one with its feet at (x, y, z): as <see cref="HazardSystem.DamageAt(VoxelWorld, int, int, int, bool)"/>
    /// has it, lava beside its feet or under them, looked for straight away rather than by the damage with and without it.
    /// </summary>
    private bool ByLava(int x, int y, int z)
    {
        var w = _sim.World;
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
            if (w.Get(x + dx, y, z + dz) == BlockType.Lava || w.Get(x + dx, y - 1, z + dz) == BlockType.Lava) return true;
        return false;
    }

    /// <summary>
    /// Steps unit <paramref name="i"/>, drawn at x, y, z (blocks) and going <paramref name="pace"/> blocks a second, through
    /// being on fire, and says what colour that leaves it (<paramref name="wash"/>, 0 for its own). One aboard, swallowed or up in the
    /// air (<paramref name="clear"/>) catches nothing, but burns on.
    /// </summary>
    private DetailedUnits.Burn StepBurn(int i, int id, UnitDef def, float alpha, float delta, bool clear, float x, float y, float z, float pace, out float wash)
    {
        wash = 0f;
        if (!Burns) return default;
        bool has = _alight.TryGetValue(id, out var c);
        if (_burnStep && !clear && TakesFire(def) && InFire(i, id, def, has && c!.Burning) && !InWaterAt(i))
        {
            if (!has) _alight[id] = c = new Alight();
            has = true;
            if (!c!.Burning)
            {
                (c.Burning, c.Doused, c.Began, c.Out) = (true, false, _sim.Tick, 0f);
                _caughtFire++;
                BurnLast = id;
                Heard(BurnSound.Caught);
            }
            c.Fed = _sim.Tick;
        }
        if (!has) return default;
        bool seen = c!.Frame >= _frame - 2;
        c.Frame = _frame;
        if (c.Burning)
        {
            bool wet = InWaterAt(i);
            float on = Mathf.Lerp(BurnsOn, BurnsOnAtMost, DetailedUnits.Lot(id, 60)) * (_sim.Conditions.Weather is Weather.Rain or Weather.Storm ? 0.55f : 1f);
            if (wet || _sim.Tick - c.Fed > on * Simulation.TicksPerSecond)
            {
                (c.Burning, c.Doused, c.Out) = (false, wet, 0f);
                if (wet) _dousedInWater++;
                else _wentOut++;
                if (seen) Heard(wet ? BurnSound.Doused : BurnSound.Out);
            }
        }
        else c.Out += delta;
        c.Fire = Mathf.MoveToward(c.Fire, c.Burning ? 1f : 0f, delta * (c.Burning ? 2.6f : c.Doused ? 9f : 1.6f));
        c.Smoke = c.Burning ? Mathf.MoveToward(c.Smoke, 1f, delta * 2f) : Mathf.MoveToward(c.Smoke, 0f, delta * 0.4f);
        if (c.Burning) c.Char = Math.Max(c.Char, Mathf.MoveToward(c.Char, Scorched, delta * 0.12f));
        else if (c.Out > SootStays) c.Char = Mathf.MoveToward(c.Char, 0f, delta * 0.05f);
        if (c.Fire <= 0f && c.Smoke <= 0f && c.Char <= 0f)
        {
            _alight.Remove(id);
            return default;
        }
        if (c.Char > 0f) wash = (c.Fire > 0f && !c.Doused ? DetailShader.Burning : DetailShader.Charred) + c.Char;
        var burn = new DetailedUnits.Burn(c.Fire, (_sim.Tick - 1 - c.Began + alpha) / Simulation.TicksPerSecond, c.Burning ? 99f : c.Out, c.Smoke, c.Doused);
        if (burn.Any)
        {
            string model = _modelByOwnerDef[LookOwner(i) & 7][LookDef(i)];
            float yaw = id < _yawById.Length ? _yawById[id] : 0f, bs = ChunkMesher.BlockSize;
            AddBurning(id, burn, new Vector3(x, y, z) * bs, yaw, model, new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw)) * (Math.Min(pace, 9f) * bs));
        }
        return burn;

        void Heard(BurnSound what)
        {
            if (BurnsHeard.Count < 32) BurnsHeard.Add((new Vector3(x, y + 1f, z) * ChunkMesher.BlockSize, _detail.Tall(_modelByOwnerDef[LookOwner(i) & 7][LookDef(i)]) / 0.97f, def.Bleeds && !def.Machine, what));
        }
    }

    private bool InWaterAt(int i)
    {
        var u = _sim.Units;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt(), y = u.Y[i];
        return _sim.World.InBounds(x, y, z) && _sim.World.Get(x, y, z) == BlockType.Water;
    }

    private void AddBurning(int id, in DetailedUnits.Burn burn, Vector3 at, float yaw, string model, Vector3 way)
    {
        _burning.Add((id, burn, at, yaw, at.Y, _detail.Tall(model), _detail.OnFourLegs(model), way, model));
        _mostAlight = Math.Max(_mostAlight, _burning.Count);
    }

    /// <summary>
    /// One struck down while it was on fire, or by fire: it burns on where it lies until there is nothing but a black
    /// shape left. One on two legs that the fire itself has killed runs blind for a few steps first, as far as the ground
    /// before it lets it.
    /// </summary>
    private void DieBurning(Corpse c, UnitDef def)
    {
        if (!Burns || c.Boat || c.Overboard || !TakesFire(def)) return;
        var d = c.Death;
        int x = d.X.FloorToInt(), z = d.Z.FloorToInt();
        bool alight = _alight.Remove(d.Id, out var was) && was!.Fire > 0.2f;
        // The fire itself: no blow of anyone's (burning oil's dead are the pourer's).
        bool burnt = d.Part == null && !d.Bled && (alight || _sim.Fire.HeatAt(x, d.Y, z) > 0 || !def.CaveWise && ByLava(x, d.Y, z)), byFire = burnt;
        if (d.Killer != 0)
        {
            // A fire pot, the dragon, or the burst of a boss's fire.
            int by = _sim.Units.IndexOf(d.Killer);
            byFire |= by >= 0 && _sim.Content.Units[_sim.Units.Def[by]].Ignites;
            foreach (var l in _sim.Combat.Landings)
                if (l.Boss == d.Killer && l.Move.Burns > 0 && Math.Abs(l.Tick - d.Tick) <= 1) (byFire, burnt) = (true, false);
        }
        if (_sim.World.InBounds(x, d.Y, z) && _sim.World.Get(x, d.Y, z) == BlockType.Water) return;
        if (!alight && !byFire) return;
        _burntDead++;
        BurntAt = new Vector3(c.X, c.Y, c.Z) * ChunkMesher.BlockSize;
        (c.Burns, c.Char) = (true, was?.Char ?? 0f);
        c.Was.Burn = default;
        c.Stay = Math.Max(c.Stay, PyreSeconds + 3f);
        // Blown off its feet, lying down already, on four legs or carried up a ladder, it falls as anyone does.
        if (!burnt || c.Side || c.Wreck || c.Past > 0f || c.Reel > 0f || c.Slow != 1f || c.Drop > 0.3f || def.Boss != null) return;
        c.Reel = Mathf.Lerp(StumbleSeconds, StumbleAtMost, DetailedUnits.Lot(d.Id, 61));
        c.Stay += c.Reel;
        c.Forward = true;
        (c.PushX, c.PushZ, c.Turn) = (0f, 0f, 0f);
        c.Stumbles = true;
        float way = c.Yaw, sin = MathF.Sin(way), cos = MathF.Cos(way), far = StumblePace * c.Reel;
        for (float s = 0.25f; s <= far; s += 0.25f)
        {
            int cx = (int)MathF.Floor(c.X + sin * (s + 0.3f)), cz = (int)MathF.Floor(c.Z + cos * (s + 0.3f));
            if (d.Y < 1 || !_sim.World.InBounds(cx, d.Y + 1, cz) || !BlockInfo.CanStandOn(_sim.World.Get(cx, d.Y - 1, cz))
                || BlockInfo.IsSolid(_sim.World.Get(cx, d.Y, cz)) || BlockInfo.IsSolid(_sim.World.Get(cx, d.Y + 1, cz))) break;
            c.Stumble = s;
        }
    }

    /// <summary>How one burning where it fell is drawn, <paramref name="t"/> seconds after it was struck down: its steps before it goes down, its flames and its colour.</summary>
    private void Pyre(Corpse c, float t, Vector3 ground, ref DetailedUnits.Motion mo, ref float yaw)
    {
        if (!c.Burns) return;
        float lies = Math.Max(0f, t - c.Reel), left = 1f - Mathf.SmoothStep(PyreSeconds - 1.2f, PyreSeconds, lies);
        float black = Mathf.Lerp(c.Char + 0.2f * Math.Clamp(t, 0f, c.Reel), 1f, Mathf.SmoothStep(0f, PyreSeconds - 0.4f, lies));
        float smoke = left > 0f ? 1f : Math.Max(0f, 1f - (lies - PyreSeconds) / 3f), stage = c.Stumbles ? Math.Clamp(t / c.Reel, 0f, 1f) : 1f;
        var way = Vector3.Zero;
        if (c.Stumbles && t > 0f && t < c.Reel)
        {
            float pace = c.Stumble / c.Reel * StumbleSlows(stage, slope: true);
            yaw += 0.35f * MathF.Sin(t * 5.3f + c.Death.Id) * (1f - stage);
            (mo.Speed, mo.Stride, mo.Fight, mo.Water) = (pace, Math.Clamp(pace / 0.9f, 0f, 1f), 0f, 0f);
            mo.Walk += 4f * c.Stumble * StumbleSlows(stage);
            way = new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw)) * (pace * ChunkMesher.BlockSize);
        }
        mo.Burn = new DetailedUnits.Burn(left, 1f + Math.Max(0f, t), 99f, smoke, false, stage, true);
        mo.Wash = (left > 0f ? DetailShader.Burning : DetailShader.Charred) + Math.Clamp(black, 0.01f, 1f);
        if (mo.Burn.Any && t > 0f) AddBurning(c.Death.Id, mo.Burn, ground, yaw, c.Model, way);
    }

    /// <summary>How far through its steps one that stumbles is, <paramref name="f"/> (0..1) through the time it has for them: slower and slower; with <paramref name="slope"/>, how fast it is going against its pace on the whole.</summary>
    private static float StumbleSlows(float f, bool slope = false) => slope ? 1.5f * (1f - f * f) : 1.5f * (f - f * f * f / 3f);
}
