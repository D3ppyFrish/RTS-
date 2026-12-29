using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// Draws the oozes (see <c>CombatSystem.Oozes.cs</c>) as jelly rather than as models: each a <see cref="JellyBody"/>, a heap
/// of lobes that creeps, reaches, slaps and swallows, in one smooth skin you can see into (<see cref="JellyHeap"/>). In it
/// float its dark heart, bubbles going up, and the bones of what it ate; whoever it holds struggles in the middle of it
/// (<see cref="Inside"/>: UnitRenderer draws them there). This says what each is doing from what the match says, and draws
/// what comes of it: the slime it leaves on the ground (<see cref="SlimeFilm"/>), the drops that fly when it is struck, split
/// or burst, the pools they well up out of. The steam and embers of one boiling away are <c>CombatRenderer.Oozes.cs</c>'s.
/// Only what you see is drawn. Look only: it reads the core and changes nothing.
/// </summary>
public partial class OozeRenderer : Node3D
{
    private static readonly Color Green = new(0.70f, 0.92f, 0.44f), Yellow = new(0.80f, 0.88f, 0.44f);
    private static readonly Color Heart = new(0.10f, 0.24f, 0.07f), Bubble = new(0.62f, 0.95f, 0.45f), Bone = new(0.86f, 0.82f, 0.68f);
    /// <summary>The most skins made anew in a frame: with more in sight, those further off take turns.</summary>
    private const int MostFresh = 10;
    private const int MostDrops = 700;

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private readonly SlimeFilm _film = new();
    private Batch _balls = null!, _bones = null!, _skulls = null!;
    private ShaderMaterial _bits = null!;
    private float _time;
    private double _then = double.NegativeInfinity;
    private uint _dice = 0x2545F491u;
    private long _frame;

    private readonly Dictionary<int, Ooze> _oozes = new();
    private readonly List<Ooze> _dying = new();
    private readonly List<JellyHeap> _heaps = new();
    private readonly Dictionary<int, Pool> _pools = new();
    private readonly List<JellyHeap> _work = new();
    private readonly List<Drop> _drops = new();
    private readonly List<int> _gone = new();
    private readonly Dictionary<int, DetailedUnits.JellyMotion> _held = new();
    private readonly HashSet<int> _eaten = new();
    private int _drawn, _skins, _splitsNow, _burnsNow, _swallowsNow;
    private int _splits, _burns, _bursts, _swallows, _slaps, _leaps, _waves, _gashes, _dents, _belches, _thrown;

    /// <summary>One ooze as drawn: its body, what it was last seen doing, and what floats in it.</summary>
    private sealed class Ooze
    {
        public JellyBody Body = null!;
        public JellyBody.Doing Doing;
        public Color Colour;
        public int Bones, Skulls, FoeId;
        public long Seen;
        public float Laid, Looked = 99f, Hurt, Dripped, Own;
        public Vector3 LaidAt, FoeAt;
        public bool Struck;
        public JellyHeap? Heap;
        public int Holds;
    }

    private struct Drop
    {
        public Vector3 At, Speed;
        public float Size, Age;
        public Color Colour;
    }

    /// <summary>One shape, drawn many times over.</summary>
    private sealed class Batch
    {
        private const int Floats = 16; // 12 transform + 4 colour
        private readonly MultiMesh _mesh;
        private float[] _buffer = new float[64 * Floats];
        public int Count;

        public Batch(Node3D owner, Mesh shape, Material look, Aabb box)
        {
            _mesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = shape };
            owner.AddChild(new MultiMeshInstance3D { Multimesh = _mesh, MaterialOverride = look, CustomAabb = box, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }

        /// <summary>One at <paramref name="at"/>, its sides along x, y and z; the colour's alpha: 1 solid, 0 a bubble.</summary>
        public void Add(Vector3 at, Vector3 x, Vector3 y, Vector3 z, Color c)
        {
            if (_buffer.Length < (Count + 1) * Floats) Array.Resize(ref _buffer, _buffer.Length * 2);
            int o = Count++ * Floats;
            var b = _buffer;
            (b[o], b[o + 1], b[o + 2], b[o + 3]) = (x.X, y.X, z.X, at.X);
            (b[o + 4], b[o + 5], b[o + 6], b[o + 7]) = (x.Y, y.Y, z.Y, at.Y);
            (b[o + 8], b[o + 9], b[o + 10], b[o + 11]) = (x.Z, y.Z, z.Z, at.Z);
            (b[o + 12], b[o + 13], b[o + 14], b[o + 15]) = (c.R, c.G, c.B, c.A);
        }

        public void Ball(Vector3 at, float size, Color c) => Add(at, new Vector3(size, 0, 0), new Vector3(0, size, 0), new Vector3(0, 0, size), c);

        public void Send()
        {
            int room = _buffer.Length / Floats;
            if (_mesh.InstanceCount != room) _mesh.InstanceCount = room;
            _mesh.VisibleInstanceCount = Count;
            if (Count > 0) _mesh.Buffer = _buffer;
        }
    }

    private const string BitCode = @"
shader_type spatial;
uniform float slice_y = 100000.0;
varying float v_y;
vec3 linear_of(vec3 c) { return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878); }
void vertex() { v_y = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y; }
void fragment() {
    if (v_y > slice_y) discard;
    vec3 c = linear_of(COLOR.rgb);
    float edge = pow(1.0 - clamp(dot(normalize(NORMAL), VIEW), 0.0, 1.0), 2.0), clear = 1.0 - COLOR.a;
    // A bubble or a drop: dark in the middle, bright round its edge.
    ALBEDO = mix(c, c * mix(0.45, 1.5, edge), clear);
    EMISSION = c * edge * 0.35 * clear;
    ROUGHNESS = mix(0.45, 0.08, clear);
    SPECULAR = 0.6;
}
";

    public void Init(Simulation sim, FogOfWar fog)
    {
        _sim = sim;
        _fog = fog;
        var box = new Aabb(new Vector3(-8, -8, -8), new Vector3(sim.World.SizeX + 16, sim.World.SizeY + 16, sim.World.SizeZ + 16) * ChunkMesher.BlockSize);
        _bits = new ShaderMaterial { Shader = new Shader { Code = BitCode } };
        _balls = new Batch(this, new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 12, Rings = 7 }, _bits, box);
        _bones = new Batch(this, BoneShape(), _bits, box);
        _skulls = new Batch(this, SkullShape(), _bits, box);
        _film.Ground = LandAt;
        AddChild(_film);
    }

    public void SetSlice(float y)
    {
        _bits.SetShaderParameter("slice_y", y);
        JellyHeap.Look.SetShaderParameter("slice_y", y);
        _film.SetSlice(y);
    }

    /// <summary>What is drawn now and has been drawn so far, for scripted checks.</summary>
    public string Describe()
    {
        var c = _sim.Combat;
        return $"oozes_drawn={_drawn} ooze_splits={c.OozesSplit} ooze_burnt={c.OozesBurnt} swallowed={c.Swallowed.Count} swallowed_total={c.UnitsSwallowed} "
            + $"swallowed_freed={c.SwallowedFreed} swallowed_digested={c.SwallowedDigested} splits_drawn={_splitsNow} burns_drawn={_burnsNow} slime={_film.Slimed} "
            + $"jelly_skins={_skins} ooze_partings={_splits} ooze_boils={_burns} ooze_bursts={_bursts} ooze_swallows={_swallows} ooze_slaps={_slaps} ooze_leaps={_leaps} ooze_waves={_waves} "
            + $"ooze_gashes={_gashes} ooze_dents={_dents} ooze_belches={_belches} ooze_drops={_thrown} ooze_pools_drawn={_poolsDrawn} ooze_pools_broken={_poolsBroken}";
    }

    /// <summary>The radius (metres) of the ball an ooze of this kind would make, by its hit points: a great ooze as tall as a man.</summary>
    public static float SizeOf(UnitDef def) => def.MaxHp >= 200 ? 0.6f : def.MaxHp >= 80 ? 0.38f : 0.22f;

    /// <summary>Whether unit <paramref name="id"/> is drawn inside an ooze now, and how.</summary>
    public bool Inside(int id, out DetailedUnits.JellyMotion held) => _held.TryGetValue(id, out held);

    /// <summary>Whether unit <paramref name="id"/>, now dead, was digested: nothing of it is left to fall.</summary>
    public bool Digested(int id)
    {
        foreach (var m in _sim.Combat.OozeMoments)
            if (m.Kind == OozeMoment.Digested && m.Other == id) return true;
        return false;
    }

    /// <summary>Those boiling away now: where (metres, on the ground), how long ago it began, how big, and a number of its own.</summary>
    public IEnumerable<(Vector3 At, float Age, float Size, int Id)> Boiling
    {
        get
        {
            foreach (var o in _dying)
                if (o.Body.Ends == JellyBody.Ending.Boiled) yield return (o.Body.Middle with { Y = o.Body.Floor }, o.Body.EndAge, o.Body.R, o.Body.Id);
        }
    }

    private float Dice()
    {
        _dice ^= _dice << 13;
        _dice ^= _dice >> 17;
        _dice ^= _dice << 5;
        return (_dice & 0xFFFFFF) / 16777216f;
    }

    private Vector3 Anywhere() => new(2f * Dice() - 1f, 2f * Dice() - 1f, 2f * Dice() - 1f);

    /// <summary>The height (metres) of the land as drawn at a place, up to two steps higher or lower than <paramref name="near"/>.</summary>
    private float LandAt(float x, float z, float near)
    {
        float bs = ChunkMesher.BlockSize;
        int cx = Mathf.FloorToInt(x / bs), cz = Mathf.FloorToInt(z / bs), level = Mathf.RoundToInt(near / bs);
        int top = _sim.World.InBounds(cx, 0, cz) ? _sim.World.SurfaceHeight(cx, cz) + 1 : level;
        if (Math.Abs(top - level) > 1) top = level;
        return (top + (ChunkRenderer.LowPoly ? LowPolyMesher.SwellAt(x / bs, z / bs) : ChunkRenderer.GroundDrop(x / bs, top, z / bs))) * bs;
    }

    /// <summary>Draws them <paramref name="alpha"/> of the way to the next tick; <paramref name="delta"/>: seconds of the match since the last frame.</summary>
    public void UpdateFrame(float delta, float alpha)
    {
        _time += delta;
        _frame++;
        _drawn = _skins = 0;
        _balls.Count = _bones.Count = _skulls.Count = 0;
        double now = _sim.Tick - 1 + (double)alpha;
        if (now < _then - 2) Forget(); // a replay taken back
        Watch(alpha);
        Moments(now);
        Hits(now);
        _then = now;

        var eye = GetViewport()?.GetCamera3D()?.GlobalPosition ?? Vector3.Zero;
        float step = Math.Min(delta, 0.12f);
        foreach (var o in _oozes.Values) if (o.Seen == _frame) o.Body.Step(in o.Doing, step, LandAt);
        for (int k = _dying.Count - 1; k >= 0; k--)
        {
            var o = _dying[k];
            o.Body.Step(in o.Doing, step, LandAt);
            if (o.Body.EndAge > (o.Body.Ends == JellyBody.Ending.Boiled ? JellyBody.BoilSeconds : JellyBody.BurstSeconds)) _dying.RemoveAt(k);
        }
        Prey(eye);
        Cover(eye, step);
        foreach (var o in _oozes.Values)
        {
            if (o.Seen != _frame) continue;
            _drawn++;
            Within(o);
            Leave(o, delta);
        }
        foreach (var o in _dying) Within(o);
        Fly(delta);
        _film.UpdateFrame(delta);
        _balls.Send();
        _bones.Send();
        _skulls.Send();
        Tidy();
    }

    private void Forget()
    {
        _oozes.Clear();
        _dying.Clear();
        _drops.Clear();
        _held.Clear();
        _film.Clear();
        _then = double.NegativeInfinity;
    }

    // ---- what they do -----------------------------------------------------------------------------------------------

    // What each is at: where, going where, and whom it strikes.
    private void Watch(float alpha)
    {
        float bs = ChunkMesher.BlockSize;
        var u = _sim.Units;
        var defs = _sim.Content.Units;
        for (int i = 0; i < u.Count; i++)
        {
            var def = defs[u.Def[i]];
            if (def.Ooze == null || !_fog.Shows(i)) continue;
            var o = Of(u.Id[i], def);
            bool fresh = o.Seen < _frame - 1;
            o.Seen = _frame;
            var at = PlaceOf(i, alpha);
            ref var d = ref o.Doing;
            d.Feet = at;
            d.Speed = new Vector3((u.X[i] - u.PrevX[i]).ToFloat(), 0f, (u.Z[i] - u.PrevZ[i]).ToFloat()) * Simulation.TicksPerSecond * bs;
            d.Face = Vector3.Zero;
            (d.Fights, d.Gulps) = (false, false);
            int cool = u.Cooldown[i];
            d.Since = cool > 0 ? (def.AttackTicks - cool + alpha) / Simulation.TicksPerSecond : 99f;
            d.Until = cool > 0 ? Math.Max(0f, (cool - alpha) / Simulation.TicksPerSecond) : 99f;
            if (d.Since < 0f) d.Since = 99f;
            int foe = u.Target[i] != 0 ? u.IndexOf(u.Target[i]) : -1;
            o.FoeId = 0;
            if (foe >= 0 && u.Engulfed[foe] == 0)
            {
                (d.Foe, d.FoeTall, o.FoeId, o.FoeAt) = (PlaceOf(foe, alpha), TallOf(defs[u.Def[foe]]), u.Id[foe], PlaceOf(foe, alpha));
                d.Gulps = _sim.Combat.Engulfing(i) < 0 && Fits(foe, def);
            }
            else if (u.TargetBuilding[i] != 0 && _sim.Buildings.Get(u.TargetBuilding[i]) is { } wall)
            {
                // The nearest of the wall to it, as high as it reaches.
                d.Foe = new Vector3(Math.Clamp(at.X, wall.X * bs, (wall.MaxX + 1) * bs), at.Y, Math.Clamp(at.Z, wall.Z * bs, (wall.MaxZ + 1) * bs));
                d.FoeTall = 1.5f;
                foe = 0;
            }
            else foe = -1;
            if (foe >= 0)
            {
                var to = (d.Foe - at) with { Y = 0f };
                float far = to.Length();
                d.Fights = far < (def.Range.ToFloat() + 1.1f) * bs;
                if (far > 0.05f && far < 3f) d.Face = to / far;
            }
            else if (d.Since < JellyBody.DrawBack && d.Foe == Vector3.Zero) d.Since = 99f;
            int held = _sim.Combat.Engulfing(i);
            (d.Holds, d.Life) = (held >= 0, held >= 0 ? Math.Clamp(u.Hp[held] / (float)Math.Max(1, _sim.MaxHpOf(held)), 0f, 1f) : 0f);
            o.Holds = held >= 0 ? u.Id[held] : 0;
            if (fresh && held >= 0) o.Body.SwallowAge = 99f;
            // Who is about, looked for now and then.
            o.Looked += 1f / 60f;
            if (o.Looked > 0.7f)
            {
                o.Looked = 0f;
                d.Near = Nearest(i, at, 2.4f);
            }
            // A blow seen landing.
            if (d.Since < 0.2f && !o.Struck && d.Foe != Vector3.Zero)
            {
                o.Struck = true;
                Slap(o);
            }
            else if (d.Since > 0.3f) o.Struck = false;
        }
    }

    private Vector3 PlaceOf(int i, float alpha)
    {
        var u = _sim.Units;
        float x = Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), alpha), z = Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), alpha);
        return new Vector3(x, Mathf.Lerp(u.PrevY[i], u.Y[i], alpha) + ChunkRenderer.GroundDrop(x, u.Y[i], z), z) * ChunkMesher.BlockSize;
    }

    private Ooze Of(int id, UnitDef def)
    {
        if (_oozes.TryGetValue(id, out var o)) return o;
        float r = SizeOf(def);
        o = new Ooze
        {
            Body = new JellyBody(id, r), Colour = r > 0.3f ? Green : Yellow, Own = (id * 0.618f) % 1f,
            Bones = r > 0.45f ? 3 : r > 0.3f ? 1 : 0, Skulls = r > 0.45f ? 1 : 0,
        };
        return _oozes[id] = o;
    }

    private static float TallOf(UnitDef def) => def.Ooze != null ? 0.7f : def.Role == UnitRole.Cavalry ? 1.3f : 0.95f;

    /// <summary>Whether an ooze of this kind would swallow unit <paramref name="t"/> if it struck it: as <c>CombatSystem.Engulf</c> has it.</summary>
    private bool Fits(int t, UnitDef by)
    {
        var def = _sim.Content.Units[_sim.Units.Def[t]];
        return by.Ooze!.Engulf > 0 && !(def.Hero || def.Machine || def.IsBoat || def.Flies || def.Boss != null || def.Colossus != null || def.Ooze != null)
            && _sim.MaxHpOf(t) <= by.Ooze.Engulf;
    }

    private Vector3? Nearest(int i, Vector3 at, float reach)
    {
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize, best = reach * reach;
        Vector3? found = null;
        for (int k = 0; k < u.Count; k++)
        {
            if (k == i || u.Owner[k] == u.Owner[i] || u.Engulfed[k] != 0) continue;
            float dx = u.X[k].ToFloat() * bs - at.X, dz = u.Z[k].ToFloat() * bs - at.Z, far = dx * dx + dz * dz;
            if (far < best) (best, found) = (far, new Vector3(at.X + dx, at.Y, at.Z + dz));
        }
        return found;
    }

    // It has struck: spatter where the arm comes down.
    private void Slap(Ooze o)
    {
        if (o.Body.R < 0.28f) _leaps++;
        else if (o.Doing.Gulps) _waves++;
        else _slaps++;
        var at = o.Doing.Foe + Vector3.Up * Math.Min(o.Doing.FoeTall * 0.6f, o.Body.Tall * 1.2f);
        Throw(at, o.Doing.Face * 0.8f + Vector3.Up * 0.6f, o.Body.R > 0.45f ? 10 : 6, 1.3f, 0.028f + 0.02f * o.Body.R, o.Colour);
    }

    // What has become of them since the last frame.
    private void Moments(double now)
    {
        _splitsNow = _burnsNow = _swallowsNow = 0;
        var u = _sim.Units;
        foreach (var m in _sim.Combat.OozeMoments)
        {
            float t = (float)(now - m.Tick) / Simulation.TicksPerSecond;
            if (m.Kind == OozeMoment.Split && t < JellyBody.PartSeconds) _splitsNow++;
            if (m.Kind == OozeMoment.Burnt && t < JellyBody.BoilSeconds) _burnsNow++;
            if (m.Kind == OozeMoment.Swallowed && t < JellyBody.SwallowSeconds) _swallowsNow++;
            if (m.Tick <= _then || m.Tick > now || !_oozes.TryGetValue(m.Ooze, out var o)) continue;
            var body = o.Body;
            var mid = body.Middle;
            bool seen = o.Seen >= _frame - 2;
            switch (m.Kind)
            {
                case OozeMoment.Swallowed when seen:
                    // From where they stood as they were last drawn: the rules have them in the middle of it at once.
                    int prey = u.IndexOf(m.Other);
                    body.SwallowFrom = o.FoeId == m.Other || prey < 0 ? o.FoeAt : new Vector3(u.PrevX[prey].ToFloat(), 0f, u.PrevZ[prey].ToFloat()) * ChunkMesher.BlockSize;
                    body.SwallowFrom.Y = LandAt(body.SwallowFrom.X, body.SwallowFrom.Z, o.Doing.Feet.Y);
                    body.SwallowAge = t;
                    _swallows++;
                    Throw(body.SwallowFrom + Vector3.Up * 0.5f, Vector3.Up * 0.8f, 12, 1.5f, 0.035f, o.Colour);
                    break;
                case OozeMoment.Digested:
                    // Picked clean: its bones are one more lot adrift in there, and up comes the last of its breath.
                    o.Skulls = Math.Min(3, o.Skulls + 1);
                    o.Bones = Math.Min(8, o.Bones + 4);
                    body.BurpAge = 0f;
                    _belches++;
                    break;
                case OozeMoment.Freed when seen:
                    Throw(mid, Vector3.Up * 1.2f, 22, 2.1f, 0.045f, o.Colour);
                    break;
                case OozeMoment.Split:
                    Part(o, m, seen);
                    break;
                case OozeMoment.Burnt:
                    End(o, JellyBody.Ending.Boiled, seen);
                    break;
            }
        }
        // Killed, and neither split nor burnt: it bursts.
        foreach (var f in _sim.Combat.Deaths)
        {
            if (f.Tick <= _then || f.Tick > now || !_oozes.TryGetValue(f.Id, out var o)) continue;
            if (_sim.Content.Units[f.Def].Ooze is { } kind && kind.Splits == null) End(o, JellyBody.Ending.Burst, o.Seen >= _frame - 2);
        }
    }

    private void Part(Ooze whole, in OozeMomentInfo m, bool seen)
    {
        var u = _sim.Units;
        _oozes.Remove(whole.Body.Id);
        if (!seen) return;
        _splits++;
        Ooze? first = null;
        var mid = whole.Body.Middle;
        for (int k = 0; k < m.Pieces.Length; k++)
        {
            int i = u.IndexOf(m.Pieces[k]);
            if (i < 0) continue;
            var o = Of(m.Pieces[k], _sim.Content.Units[u.Def[i]]);
            var side = new Vector3((u.X[i] - m.X).ToFloat(), 0f, (u.Z[i] - m.Z).ToFloat());
            side = side.LengthSquared() > 1e-4f ? side.Normalized() : new Vector3(MathF.Cos(k * Mathf.Pi), 0f, 0f);
            o.Body.ComeOutOf(whole.Body, side);
            // What floated in it goes to one or the other.
            (o.Bones, o.Skulls) = ((whole.Bones + k) / m.Pieces.Length, (whole.Skulls + k) / m.Pieces.Length);
            if (first == null) first = o;
            else if (k == 1) (first.Body.Twin, o.Body.Twin) = (o.Body, first.Body);
        }
        Throw(mid, Vector3.Up * 1.1f, whole.Body.R > 0.45f ? 34 : 22, 2.3f, 0.05f, whole.Colour);
        _film.Lay(mid with { Y = whole.Body.Floor }, 1.25f * whole.Body.R, 0.95f);
    }

    private void End(Ooze o, JellyBody.Ending how, bool seen)
    {
        _oozes.Remove(o.Body.Id);
        if (!seen) return;
        (o.Body.Ends, o.Body.EndAge, o.Doing.Speed, o.Doing.Fights, o.Doing.Holds) = (how, 0f, Vector3.Zero, false, false);
        _dying.Add(o);
        var floor = o.Body.Middle with { Y = o.Body.Floor };
        if (how == JellyBody.Ending.Burst)
        {
            _bursts++;
            Throw(o.Body.Middle, Vector3.Up * 1.2f, 16, 1.9f, 0.032f, o.Colour);
            _film.Lay(floor, 1.6f * o.Body.R, 1.1f);
        }
        else
        {
            _burns++;
            _film.Lay(floor, 1.45f * o.Body.R, 1.2f, 1f);
        }
    }

    // Blows and shots into them, as they arrive.
    private void Hits(double now)
    {
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        foreach (var s in _sim.Combat.Shots)
        {
            if (s.Target == 0 || s.Damage <= 0 || !_oozes.TryGetValue(s.Target, out var o) || o.Seen != _frame) continue;
            double lands = s.Tick + CombatRenderer.Flight(s.Ranged, s.Splash);
            if (lands <= _then || lands > now) continue;
            int by = u.IndexOf(s.Attacker), i = u.IndexOf(s.Target);
            var def = by >= 0 ? _sim.Content.Units[u.Def[by]] : null;
            bool blade = !s.Ranged && def is { Attack: AttackKind.Slash };
            float power = Math.Clamp(3f * s.Damage / Math.Max(1f, i >= 0 ? _sim.MaxHpOf(i) : 100f), 0.15f, 1f);
            var from = new Vector3(s.FromX.ToFloat(), s.FromY, s.FromZ.ToFloat()) * bs;
            o.Body.Struck(from, (0.35f + 0.5f * Dice()) * o.Body.Tall, power, blade, (int)(s.Tick * 31 + s.Attacker));
            if (blade) _gashes++;
            else _dents++;
            if (def != null && CombatSystem.Sears(def)) o.Hurt = 1f;
            var dir = ((o.Body.Middle - from) with { Y = 0f }).Normalized();
            var at = o.Body.Middle - dir * o.Body.R;
            Throw(at, (s.Ranged ? -dir : new Vector3(-dir.Z, 0f, dir.X) * (Dice() < 0.5f ? -1f : 1f) - dir * 0.4f) * 1.1f + Vector3.Up * 0.8f, 4 + (int)(8 * power), 1.2f, 0.022f + 0.018f * power, o.Colour);
        }
    }

    // Whoever is in one: where they are to be drawn.
    private void Prey(Vector3 eye)
    {
        _held.Clear();
        foreach (var o in _oozes.Values)
        {
            if (o.Seen != _frame || o.Holds == 0) continue;
            var b = o.Body;
            float t = b.SwallowAge, go = Mathf.SmoothStep(0.22f, 0.95f, t);
            var stood = b.SwallowFrom + Vector3.Up * 0.5f;
            // Adrift: turned slowly over, drawn up and let sink again.
            var rest = b.Middle + new Vector3(0.05f * MathF.Sin(_time * 0.9f + o.Own * 9f), 0.03f + 0.05f * MathF.Sin(_time * 1.3f + o.Own * 5f), 0.05f * MathF.Cos(_time * 0.7f + o.Own * 7f)) * (b.R / 0.6f);
            // Nearer the side of it that is looked at, or little of them would be seen through it.
            var near = (eye - rest) with { Y = 0f };
            if (near.LengthSquared() > 0.01f) rest += near.Normalized() * 0.24f * b.R;
            _held[o.Holds] = new DetailedUnits.JellyMotion(true, t < JellyBody.SwallowSeconds ? stood.Lerp(rest, go) : rest, t < JellyBody.SwallowSeconds ? go : 1f, o.Doing.Life, t);
        }
    }

    // ---- their skins ------------------------------------------------------------------------------------------------

    private JellyHeap HeapFor(ref int used)
    {
        if (used == _heaps.Count) _heaps.Add(new JellyHeap(this));
        return _heaps[used++];
    }

    private void Cover(Vector3 eye, float step)
    {
        int used = 0;
        _work.Clear();
        var all = new List<(float Far, Ooze O)>();
        foreach (var o in _oozes.Values)
            if (o.Seen == _frame) all.Add((o.Body.Middle.DistanceTo(eye), o));
        foreach (var o in _dying) all.Add((o.Body.Middle.DistanceTo(eye), o));
        all.Sort((a, b) => a.Far != b.Far ? a.Far.CompareTo(b.Far) : a.O.Body.Id.CompareTo(b.O.Body.Id));
        foreach (var (far, o) in all)
        {
            var b = o.Body;
            // Halves still hanging together are one skin, the first one's.
            bool joined = b.Twin != null && b.PartAge < JellyBody.PartSeconds && _oozes.TryGetValue(b.Twin.Id, out var other) && other.Body == b.Twin && other.Seen == _frame;
            if (joined && b.Id > b.Twin!.Id) continue;
            var heap = HeapFor(ref used);
            heap.Fresh = used <= MostFresh || (used + _frame) % (1 + used / MostFresh) == 0 || o.Heap != heap;
            o.Heap = heap;
            if (!heap.Fresh) continue;
            heap.Skin.Clear();
            b.PutInto(heap.Skin);
            if (joined) b.Twin!.PutInto(heap.Skin);
            if (o.Holds != 0 && b.SwallowAge > 0.8f && b.Ends == JellyBody.Ending.None) Struggle(o, heap.Skin);
            heap.Colour = b.Swell > 0f ? o.Colour.Lerp(o.Colour.Lightened(0.12f), b.Swell) : o.Colour;
            heap.Cooked = b.Cooked;
            heap.Held = o.Holds != 0 && b.Ends == JellyBody.Ending.None ? Mathf.SmoothStep(0.25f, 1.1f, b.SwallowAge) : 0f;
            heap.Cell = Math.Clamp(b.R * 0.082f, 0.026f, 0.05f);
            heap.Cell = Math.Max(heap.Cell, Math.Min(0.14f, far * 0.0019f));
            _work.Add(heap);
        }
        for (int k = used; k < _heaps.Count; k++) _heaps[k].Hide();
        Pools(eye, step);
        // Each is worked out by itself, side by side; only handing them over is for this thread.
        if (_work.Count == 1) _work[0].Skin.Make(_work[0].Cell);
        else if (_work.Count > 1) Parallel.ForEach(_work, h => h.Skin.Make(h.Cell));
        foreach (var h in _work) h.Send();
        _skins = _work.Count;
    }

    /// <summary>Seconds from one shove of whoever is inside against the skin to the next.</summary>
    private const float ShoveSeconds = 0.62f;

    // A knee, an elbow, a face pushed out against the skin from inside, weaker and seldomer as the life goes out of them.
    private void Struggle(Ooze o, JellySkin skin)
    {
        var b = o.Body;
        float life = o.Doing.Life, r = Math.Max(b.R * 1.1f, 0.5f);
        for (int k = 0; k < 2; k++)
        {
            float beat = _time / ShoveSeconds + 0.5f * k + o.Own;
            int n = (int)MathF.Floor(beat);
            uint h = Hash(b.Id + k * 977, n);
            if ((h & 255) / 255f > 0.35f + 0.6f * life) continue;
            float t = beat - n, out_ = MathF.Sin(MathF.Pow(t, 0.6f) * Mathf.Pi) * (0.35f + 0.65f * life);
            float a = ((h >> 8) & 1023) / 1023f * Mathf.Tau, up = -0.35f + 1.1f * ((h >> 18) & 255) / 255f;
            var way = new Vector3(MathF.Cos(a), up, MathF.Sin(a)).Normalized();
            skin.Rope(b.Middle + way * 0.35f * r, b.Middle + way * (0.7f + 0.42f * out_) * r, 0.16f * r, (0.12f + 0.1f * out_) * r);
        }
    }

    /// <summary>One of the pools as it is drawn: its slime, what had been knocked out of its bank last frame, and how long ago it was broken open (below 0: it stands).</summary>
    private sealed class Pool
    {
        public required JellyHeap Slime;
        public int Hurt;
        public float Broken = -1f, Slosh, Laid = -1f;
    }

    /// <summary>Which ways the slime runs out over a pool's bank, between its boulders (see <c>ooze_pool</c> in scripts/restyle/buildings.py), and seconds a broken pool takes to run out.</summary>
    private static readonly float[] RunsOut = { 1.55f, 3.87f, 0f };
    private const float EmptySeconds = 1.5f;

    // The pools they well up out of: slime filling the hollow of the bank, heaving and blistering, running out between the
    // boulders and down over the mud, and now and then an arm of it put up to feel about. Struck, it slops over; broken open,
    // it runs out and is gone.
    private void Pools(Vector3 eye, float delta)
    {
        float bs = ChunkMesher.BlockSize;
        foreach (var lair in _sim.Monsters.Lairs)
        {
            if (lair.Monster.Ooze == null) continue;
            bool seen = _fog.Sees(lair.X, lair.Z);
            if (!_pools.TryGetValue(lair.Id, out var pool))
            {
                if (!seen || lair.Cleared) continue;
                _pools[lair.Id] = pool = new Pool { Slime = new JellyHeap(this) };
            }
            var totem = _sim.Monsters.TotemOf(lair);
            bool stands = !lair.Cleared && totem is { Active: true };
            // In its bank of mud it fills the hollow; where that is not drawn (blocks), it lies on the ground.
            float full = totem != null && BuildingModels.Shows(_sim, totem) ? 0.74f : pool.Broken >= 0f ? 0.5f : 0.1f;
            var foot = new Vector3(lair.X + 0.5f, lair.Y, lair.Z + 0.5f) * bs;
            var mid = foot + Vector3.Up * full * bs;
            if (!stands && pool.Broken < 0f)
            {
                pool.Broken = 0f;
                if (seen)
                {
                    Throw(mid, Vector3.Up * 2.2f, 26, 1.9f, 0.075f, Green);
                    _film.Lay(foot, 1.5f, 1.3f);
                    _poolsBroken++;
                }
            }
            if (pool.Broken >= 0f) pool.Broken += delta;
            float far = mid.DistanceTo(eye), ebb = pool.Broken < 0f ? 0f : Math.Min(1f, pool.Broken / EmptySeconds);
            if (!seen || far > 90f || ebb >= 1f)
            {
                pool.Slime.Hide();
                continue;
            }
            int hurt = totem == null ? 0 : totem.Lost * 1000 + totem.Damage;
            if (hurt > pool.Hurt && stands)
            {
                pool.Slosh = 1f;
                Throw(mid + Vector3.Up * 0.05f, Vector3.Up * 1.5f, 4, 0.9f, 0.045f, Green);
            }
            (pool.Hurt, pool.Slosh) = (hurt, pool.Slosh * MathF.Exp(-2.2f * delta));
            if (stands && _time - pool.Laid > 2.5f)
            {
                // The ground round it never dries.
                pool.Laid = _time;
                foreach (float a in RunsOut)
                    _film.Lay(foot + new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * 2.35f * bs, 0.42f, 0.95f);
                _film.Lay(foot + new Vector3(-1.5f, 0f, 1.9f) * bs, 0.3f, 0.7f);
            }
            if (far > 40f && (_frame & 1) == 0) continue;
            _poolsDrawn = Math.Max(_poolsDrawn, 1);
            var skin = pool.Slime.Skin;
            skin.Clear();
            int id = lair.Id;
            float heave = 0.045f + 0.1f * pool.Slosh, quick = 1f + 3f * pool.Slosh, wide = 1f + 0.9f * Mathf.SmoothStep(0f, 1f, ebb), low = -0.42f * Mathf.SmoothStep(0f, 1f, ebb) * full * bs, thin = 1f - 0.75f * ebb * ebb;
            for (int k = 0; k < 13; k++)
            {
                float a = k * 2.4f, out_ = 0.115f * MathF.Sqrt(k) * wide, beat = _time * (0.9f + 0.13f * (k % 5)) * quick + k * 1.7f + id;
                skin.Ball(mid + new Vector3(MathF.Cos(a) * out_, low - 0.03f + heave * MathF.Sin(beat), MathF.Sin(a) * out_), (0.17f + 0.02f * MathF.Sin(beat * 0.7f)) * thin);
            }
            for (int k = 0; k < 5 && ebb == 0f; k++)
            {
                // A blister: swelling up out of it, faster and faster, and gone.
                float beat = _time * (0.42f + 0.06f * k) + k * 0.37f + id * 0.3f, t = beat - MathF.Floor(beat);
                uint h = Hash(id * 7 + k, (int)MathF.Floor(beat));
                float a = (h & 1023) / 1023f * Mathf.Tau, out_ = 0.34f * MathF.Sqrt(((h >> 10) & 255) / 255f), size = (0.05f + 0.1f * t * t) * (0.7f + 0.5f * ((h >> 18) & 255) / 255f);
                skin.Ball(mid + new Vector3(MathF.Cos(a) * out_, 0.08f + 0.12f * t, MathF.Sin(a) * out_), size);
            }
            if (full > 0.6f)
                foreach (float a in RunsOut)
                {
                    // Over the lip, down the bank and out over the ground, thicker lumps of it sliding down as they come.
                    var way = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
                    var aside = new Vector3(-way.Z, 0f, way.X);
                    Vector3 Down(float t, float off = 0f) => foot + aside * off + (t < 0.3f ? way * Mathf.Lerp(0.8f, 1.38f, t / 0.3f) + Vector3.Up * Mathf.Lerp(0.66f, 0.78f, t / 0.3f)
                        : way * Mathf.Lerp(1.38f, 2.25f, (t - 0.3f) / 0.7f) + Vector3.Up * (0.78f - 0.78f * MathF.Pow((t - 0.3f) / 0.7f, 0.85f))) * bs;
                    for (int k = -1; k <= 1; k += 2)
                    {
                        // Two streams side by side, wandering, so that it lies broad and flat.
                        float wander = 0.03f * MathF.Sin(_time * 0.4f + 2f * k + a);
                        skin.Rope(Down(0f, 0.05f * k), Down(0.3f, 0.055f * k), 0.1f, 0.075f);
                        skin.On(Down(0.65f, 0.07f * k + wander), 0.06f);
                        skin.On(Down(1f, 0.13f * k), 0.045f);
                    }
                    for (int k = 0; k < 2; k++)
                    {
                        float t = Mathf.PosMod(_time * 0.11f + 0.5f * k + a, 1f), size = MathF.Sin(Math.Min(1f, t * 1.15f) * Mathf.Pi);
                        skin.Ball(Down(t, 0.05f * MathF.Sin(9f * t + 3f * k)), 0.03f + 0.075f * size);
                    }
                }
            float turn = Mathf.PosMod(_time + id * 3f, 7f);
            if (turn < 2.6f && ebb == 0f)
            {
                float o = MathF.Pow(MathF.Sin(turn / 2.6f * Mathf.Pi), 0.7f), a = Hash(id, (int)((_time + id * 3f) / 7f)) % 628 / 100f;
                var way = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
                var from = mid + way * 0.1f;
                var bend = from + Vector3.Up * 0.42f * o + way * 0.06f * MathF.Sin(_time * 2.2f);
                var tip = bend + Vector3.Up * 0.18f * o + (way * MathF.Sin(_time * 1.6f + 1f) + new Vector3(-way.Z, 0f, way.X) * MathF.Cos(_time * 1.9f)) * 0.2f * o;
                skin.Rope(from, bend, 0.13f, 0.075f);
                skin.On(tip, 0.05f);
                skin.Ball(tip, 0.07f * o);
            }
            (pool.Slime.Colour, pool.Slime.Cooked, pool.Slime.Cell) = (Green, 0f, Math.Max(0.04f, far * 0.0019f));
            _work.Add(pool.Slime);
        }
    }

    private int _poolsDrawn, _poolsBroken;

    // ---- what floats in them ----------------------------------------------------------------------------------------

    private void Within(Ooze o)
    {
        var b = o.Body;
        float r = b.R * (1f + 0.25f * b.Swell), left = b.Ends == JellyBody.Ending.None ? 1f : Math.Max(0f, 1f - 1.8f * b.EndAge / (b.Ends == JellyBody.Ending.Burst ? JellyBody.BurstSeconds : JellyBody.BoilSeconds));
        var mid = b.Middle;
        float own = o.Own * 20f;
        // Its heart: a dark knot that beats, pushed aside by whoever is in there with it.
        if (left > 0f)
        {
            float beat = MathF.Pow(0.5f + 0.5f * MathF.Sin(_time * 3.1f + own), 6f), size = (0.2f + 0.035f * beat) * b.R * left;
            var at = mid + new Vector3(0.12f * MathF.Sin(_time * 0.9f + own), -0.04f + 0.06f * MathF.Sin(_time * 1.2f + own), 0.12f * MathF.Cos(_time * 0.7f + own)) * r - b.Way * 0.4f * b.Swell * r;
            _balls.Ball(at, size, Heart);
            for (int k = 0; k < 4; k++)
            {
                float a = k * 1.7f + own + _time * 0.4f;
                _balls.Ball(at + new Vector3(MathF.Cos(a), MathF.Sin(a * 1.3f) * 0.8f, MathF.Sin(a)) * size * 0.72f, size * (0.52f + 0.1f * MathF.Sin(_time * 3.1f + k)), Heart);
            }
        }
        // Bubbles, wobbling up through it.
        int bubbles = b.R > 0.45f ? 9 : b.R > 0.3f ? 6 : 3;
        for (int k = 0; k < bubbles && left > 0f; k++)
        {
            float beat = _time * (0.22f + 0.05f * (k % 4)) * (1f + 5f * b.Cooked) + k * 0.31f + o.Own, t = beat - MathF.Floor(beat);
            float a = k * 2.4f + own, out_ = (0.25f + 0.35f * ((k * 7 % 5) / 4f)) * r * MathF.Sin(Math.Clamp(t * 1.2f + 0.2f, 0f, 1f) * Mathf.Pi * 0.8f);
            var at = mid + new Vector3(MathF.Cos(a) * out_ + 0.03f * r * MathF.Sin(_time * 5f + k), (-0.42f + 0.95f * t) * b.Tall * 0.62f, MathF.Sin(a) * out_);
            _balls.Ball(at, (0.03f + 0.045f * ((k * 5 % 4) / 3f)) * r * (0.5f + 0.8f * t) * left, Bubble with { A = 0f });
        }
        // The bones of what it ate, turning over.
        float full = b.Ends == JellyBody.Ending.Boiled ? 1f : Math.Max(left, 0.4f);
        for (int k = 0; k < o.Bones + o.Skulls; k++)
        {
            bool skull = k >= o.Bones;
            float a = k * 2.1f + own + _time * (0.12f + 0.03f * (k % 3)), out_ = (0.28f + 0.08f * (k % 3)) * r;
            float y = (-0.04f + 0.17f * MathF.Sin(k * 1.9f + own + _time * 0.35f)) * b.Tall;
            var at = mid + new Vector3(MathF.Cos(a) * out_, y, MathF.Sin(a) * out_);
            // Let go, they fall.
            if (b.Ends != JellyBody.Ending.None) at.Y = Math.Max(b.Floor + 0.03f, at.Y - 3f * b.EndAge * b.EndAge);
            var turn = new Basis(new Vector3(MathF.Sin(k * 3f + 1f), 0.6f, MathF.Cos(k * 5f)).Normalized(), a * 1.7f + _time * 0.3f);
            float size = skull ? 0.105f : 0.15f + 0.04f * (k % 3);
            size *= Math.Min(1f, b.R / 0.42f) * full;
            (skull ? _skulls : _bones).Add(at, turn.X * size, turn.Y * size, turn.Z * size, Bone);
        }
    }

    /// <summary>A bone about a metre long: a shaft with two knobs at each end.</summary>
    private static ArrayMesh BoneShape()
    {
        var skin = new JellySkin();
        skin.Rope(new Vector3(0, -0.4f, 0), new Vector3(0, 0.4f, 0), 0.085f, 0.085f);
        foreach (float y in new[] { -0.45f, 0.45f })
            foreach (float x in new[] { -0.1f, 0.1f }) skin.Ball(new Vector3(x, y, 0.02f), 0.13f);
        return Solid(skin, 0.075f);
    }

    /// <summary>A skull about two metres high (it is drawn a tenth of that): a dome, a jaw, and holes for its eyes and nose.</summary>
    private static ArrayMesh SkullShape()
    {
        var skin = new JellySkin();
        skin.Ball(new Vector3(0f, 0.25f, -0.1f), 0.72f);
        skin.Ball(new Vector3(0f, 0.1f, 0.2f), 0.5f);
        skin.Rope(new Vector3(-0.2f, -0.45f, 0.38f), new Vector3(0.2f, -0.45f, 0.38f), 0.26f, 0.26f);
        foreach (float x in new[] { -0.3f, 0.3f }) skin.Cut(new Vector3(x, 0.08f, 0.62f), new Vector3(x, 0.06f, 1.05f), 0.24f, 1.6f);
        skin.Cut(new Vector3(0f, -0.2f, 0.75f), new Vector3(0f, -0.3f, 1.0f), 0.12f, 1.5f);
        skin.Cut(new Vector3(-0.3f, -0.42f, 0.75f), new Vector3(0.3f, -0.42f, 0.75f), 0.06f, 0.9f);
        return Solid(skin, 0.13f);
    }

    private static ArrayMesh Solid(JellySkin skin, float cell)
    {
        skin.Make(cell);
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = skin.At[..skin.Corners];
        arrays[(int)Mesh.ArrayType.Normal] = skin.Normal[..skin.Corners];
        arrays[(int)Mesh.ArrayType.Index] = skin.Faces[..skin.Indices];
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    // ---- what they leave --------------------------------------------------------------------------------------------

    private void Leave(Ooze o, float delta)
    {
        var b = o.Body;
        var at = o.Doing.Feet with { Y = b.Floor };
        o.Laid += delta;
        if (at.DistanceSquaredTo(o.LaidAt) > 0.09f * b.R || o.Laid > 2.5f)
        {
            _film.Lay(at, 0.85f * b.R, 0.55f);
            (o.Laid, o.LaidAt) = (0f, at);
        }
        // Seared, it steams and spits; a raised arm drips.
        o.Hurt = Math.Max(0f, o.Hurt - delta * 1.2f);
        o.Dripped += delta * (b.ArmIsOut ? 9f : 0f);
        if (o.Dripped > 1f)
        {
            o.Dripped = Dice() * 0.5f;
            Throw(b.Tip, Vector3.Zero, 1, 0.3f, 0.024f, o.Colour);
        }
    }

    /// <summary>Drops thrown from <paramref name="at"/>, going <paramref name="way"/> (metres a second) and <paramref name="wide"/> every way about that.</summary>
    private void Throw(Vector3 at, Vector3 way, int n, float wide, float size, Color colour)
    {
        for (int k = 0; k < n && _drops.Count < MostDrops; k++)
        {
            var off = Anywhere();
            _drops.Add(new Drop
            {
                At = at + off * 0.12f, Speed = way * (0.5f + Dice()) + new Vector3(off.X, 0.55f * Math.Abs(off.Y) + 0.2f, off.Z) * wide,
                Size = size * (0.45f + 0.9f * Dice()), Colour = colour,
            });
            _thrown++;
        }
    }

    private void Fly(float delta)
    {
        float dt = Math.Min(delta, 0.1f);
        for (int k = _drops.Count - 1; k >= 0; k--)
        {
            var d = _drops[k];
            d.Speed.Y -= 9.8f * dt;
            d.At += d.Speed * dt;
            d.Age += dt;
            float land = LandAt(d.At.X, d.At.Z, d.At.Y);
            if (d.Age > 3f || (d.Speed.Y < 0f && d.At.Y < land + 0.4f * d.Size))
            {
                // It lands, and is a spot.
                if (d.Age <= 3f) _film.Lay(d.At with { Y = land }, 0.055f + 1.7f * d.Size, 0.75f);
                _drops[k] = _drops[^1];
                _drops.RemoveAt(_drops.Count - 1);
                continue;
            }
            _drops[k] = d;
            // Drawn out along the way it flies, wobbling.
            float fast = d.Speed.Length(), longer = 1f + Math.Min(0.9f, 0.16f * fast), wobble = 1f + 0.14f * MathF.Sin(d.Age * 31f + k);
            var y = fast > 0.05f ? d.Speed / fast : Vector3.Up;
            var x = Math.Abs(y.Y) < 0.95f ? y.Cross(Vector3.Up).Normalized() : Vector3.Right;
            float thin = d.Size * wobble / MathF.Sqrt(longer);
            _balls.Add(d.At, x * thin, y * d.Size * longer, x.Cross(y) * thin, d.Colour with { A = 0f });
        }
    }

    // Those no longer in the match, or long out of sight, are forgotten.
    private void Tidy()
    {
        if (_frame % 30 != 0 || _oozes.Count == 0) return;
        _gone.Clear();
        foreach (var (id, o) in _oozes)
            if (_sim.Units.IndexOf(id) < 0 || _frame - o.Seen > 600) _gone.Add(id);
        foreach (int id in _gone) _oozes.Remove(id);
    }

    private static uint Hash(int a, int b)
    {
        uint h = (uint)a * 0x9E3779B1u ^ (uint)b * 0x85EBCA77u;
        h ^= h >> 15;
        h *= 0xC2B2AE3Du;
        return h ^ (h >> 13);
    }
}
