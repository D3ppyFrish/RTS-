using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;
using Rts.Game.Detail;
using static Rts.Game.KrakenBody;

namespace Rts.Game;

/// <summary>
/// Draws the krakens (see <c>MonsterSystem.Kraken.cs</c>) in place of their unit model, each a <see cref="KrakenBody"/>
/// moving under its <see cref="KrakenSkin"/>. What the rules say it is doing is turned into what its arms and its mantle do:
/// <list type="bullet">
/// <item>Under the water (asleep, hunting, resting) it swims as a squid does, mantle first, its arms trailing, spread and
/// snapped together at every stroke, the rings on its skin glowing faintly up through the water.</item>
/// <item>Rising: a whirl of foam closes round the prey as the time runs out; the arms break the surface one after
/// another round it, tips first, and stand swaying over it, its mantle heaves up behind them, and they rear back before
/// they close.</item>
/// <item>Gripping: they are thrown over the deck, slide down the far side, round the keel and round again, and one winds
/// up the mast. It squeezes in long pulls, muscle running along the arms, the boat heeling over to it lower at
/// each (<see cref="Hold"/>, <see cref="Haul"/>), while the two arms left free rear back and come down on whoever comes
/// to help, in time with the rules' blows.</item>
/// <item>Dragged under: it heaves at the boat twice, the mast goes, and it takes it down in one go.</item>
/// <item>Thrashing: it recoils, arms flung wide in a cloud of ink if it was beaten off, then beats the water white.</item>
/// <item>Killed: it stiffens, its arms fall slack on the water one by one, its mantle rolls over, the colour goes out of
/// it, and it floats there a while before it sinks, turning slowly, for the last time.</item>
/// </list>
/// Only a look: the simulation does not know about it.
/// </summary>
public partial class KrakenRenderer : Node3D
{
    /// <summary>Seconds a boat dragged under is drawn going down in the arms.</summary>
    public const float DragSeconds = 3f;
    /// <summary>Seconds from one pull at a boat it holds to the next.</summary>
    private const float PullEvery = 1.7f;
    /// <summary>Seconds a dead one floats before it starts to sink, and until nothing is left to see.</summary>
    private const float FloatsFor = 7f, DeadFor = 14f;
    /// <summary>Seconds before the arms close that they rear back, and before a free arm's blow that it does.</summary>
    private const float Rears = 0.55f, WindUp = 0.75f;
    private const float Bs = ChunkMesher.BlockSize;

    private enum Act : byte { Deep, Rising, Gripping, Dragging, Thrashing, Diving, Dying }

    private const string PoolCode = @"
shader_type spatial;
render_mode blend_mix, cull_disabled, depth_draw_never, shadows_disabled;
uniform float slice_y = 100000.0;
// How far the ring has closed, how plain it is to see, and whether it is a warning (0) or the hole a boat went down by (1).
uniform float closing = 0.0;
uniform float strength = 1.0;
uniform float whirl = 0.0;
varying float v_world_y;
float hash(vec2 p) {
    vec3 q = fract(vec3(p.xyx) * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}
float noise(vec2 p) {
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}
void vertex() { v_world_y = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y; }
void fragment() {
    if (v_world_y > slice_y) discard;
    // 1 is where the arms stand.
    vec2 d = (UV * 2.0 - 1.0) * 1.35;
    float r = length(d), spin = TIME * (0.5 + 1.1 * closing);
    // The same point of the water, carried round: faster the nearer the middle.
    float turn = spin / max(r, 0.25);
    vec2 q = mat2(vec2(cos(turn), sin(turn)), vec2(-sin(turn), cos(turn))) * d;
    float n = 0.6 * noise(q * 5.0) + 0.4 * noise(q * 11.0 + 4.0);
    // Arms of foam winding in to the middle.
    float a = atan(d.y, d.x);
    float wound = sin(a * 4.0 + 6.0 * log(max(r, 0.02)) + spin * 3.4 + 1.5 * n);
    float arms = smoothstep(0.35, 0.95, wound * 0.75 + n * 0.45) * smoothstep(0.04, 0.22, r) * smoothstep(1.02, 0.7, r);
    // The ring the arms stand in: churned foam, heavier as it closes.
    float wide = mix(0.045, 0.1, closing);
    float rim = smoothstep(wide * 1.6, wide * 0.3, abs(r - 1.0 + 0.05 * (n - 0.5))) * (0.35 + 0.9 * n) * (1.0 - whirl);
    // A second ring drawing in: when it reaches the middle they close.
    float at = mix(0.98, 0.12, closing);
    float soon = smoothstep(0.055, 0.015, abs(r - at)) * (0.65 + 0.35 * sin(a * 24.0 + spin * 8.0)) * (1.0 - whirl);
    // The water dark over what is coming up, or down the hole of the whirl.
    float hole = smoothstep(1.0, 0.1, r) * mix(0.35 + 0.35 * closing, 0.75, whirl);
    float foam = clamp(max(arms * mix(0.35 + 0.45 * closing, 0.95, whirl), rim), 0.0, 1.0);
    vec3 red = vec3(0.95, 0.20, 0.12), white = vec3(0.80, 0.88, 0.94);
    vec3 c = mix(vec3(0.004, 0.012, 0.025), mix(white, red, 0.6 * rim * (1.0 - whirl)), foam);
    float alpha = max(foam * 0.9, hole);
    c = mix(c, red, soon);
    alpha = max(alpha, soon * 0.85);
    EMISSION = red * (soon * 0.5 + 0.22 * rim * (1.0 - whirl) * (0.6 + 0.4 * sin(TIME * (5.0 + 9.0 * closing))));
    ALBEDO = c;
    ALPHA = clamp(alpha * strength * smoothstep(1.34, 1.15, r), 0.0, 1.0);
    ROUGHNESS = 0.5;
}
";

    /// <summary>What one kraken (by unit id) looks like now.</summary>
    private sealed class Look
    {
        public int Id, Unit;
        public KrakenBody Body = null!;
        public KrakenSkin Skin = null!;
        public MeshInstance3D Pool = null!;
        public ShaderMaterial PoolLook = null!;
        public Act Act;
        /// <summary>Seconds it has been at that, and at all.</summary>
        public float T, Age;
        /// <summary>Where its mantle sits (on the water), the way it faces and the way it swims.</summary>
        public Vector3 Place, Front = Vector3.Back, Way = Vector3.Back;
        /// <summary>How far its mantle is up out of the water (0..1).</summary>
        public float Up;
        public float Water;
        /// <summary>The middle of the ring its arms stand in, and how wide that is (metres).</summary>
        public Vector3 Ring;
        public float Radius;
        /// <summary>The boat in its arms (a unit id), or the one it is taking down.</summary>
        public int Held;
        public bool Masted;
        public int Hp;
        public float Hurt, Swims, Whirl, Churn;
        /// <summary>How much further down than it swims it still is (metres), after going under.</summary>
        public float Sunk;
        public Vector3 WhirlAt;
        /// <summary>Which of the rules' lashes comes next, and where it falls.</summary>
        public int Lash = -1;
        public Vector3 LashAt;
        public bool Inked, Shown, WasIn;
        public readonly float[] Foam = new float[Arms], Ripple = new float[Arms], Drops = new float[Arms];
        public readonly bool[] Broke = new bool[Arms];
    }

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private SplashRenderer _water = null!;
    private readonly Dictionary<int, Look> _looks = new();
    private readonly List<int> _over = new();
    private readonly HashSet<int> _done = new();
    private readonly RandomNumberGenerator _random = new();
    private static readonly Dictionary<int, (float Down, Vector2 Pull, float Wring)> Holds = new();
    private float _slice = 100000f, _time;
    private readonly FrameCost _cost = new();
    private int _breached, _wraps, _masts, _pulls, _lashes, _slaps, _inked, _dragged, _died, _limp;

    /// <summary>The renderer the game draws with.</summary>
    public static KrakenRenderer? Current { get; private set; }

    /// <summary>For the scripted <c>print</c>: krakens drawn, arms that broke the surface, arms thrown round hulls and masts, pulls at a boat, lashes and slaps come down, clouds of ink, boats taken under, krakens killed and arms gone slack, and what drawing them took.</summary>
    public string Describe()
    {
        int up = 0;
        foreach (var l in _looks.Values) if (l.Shown) up++;
        return $"krakens_drawn={up} kraken_arms={_breached} kraken_wraps={_wraps} kraken_masts={_masts} kraken_pulls={_pulls} kraken_lashed={_lashes} kraken_slaps={_slaps} kraken_ink={_inked} kraken_drags={_dragged} kraken_deaths={_died} kraken_slack={_limp} {_cost.Take("kraken")}";
    }

    public void Init(Simulation sim, FogOfWar fog, SplashRenderer water)
    {
        (_sim, _fog, _water) = (sim, fog, water);
        _random.Seed = 5;
        Holds.Clear();
        Current = this;
    }

    public override void _ExitTree()
    {
        if (Current != this) return;
        Current = null;
        Holds.Clear();
    }

    /// <summary>Cuts away everything above world height <paramref name="y"/> (metres).</summary>
    public void SetSlice(float y)
    {
        _slice = y;
        foreach (var l in _looks.Values)
        {
            l.Skin.SetSlice(y);
            l.PoolLook.SetShaderParameter("slice_y", y);
        }
    }

    /// <summary>How far down (blocks; negative) a boat held in a kraken's arms is pulled: a little at first, lower with every pull. 0 for a boat nobody holds.</summary>
    public static float Hold(Simulation sim, int i) => Holds.Count > 0 && Holds.TryGetValue(sim.Units.Id[i], out var h) ? h.Down : 0f;

    /// <summary>How far a boat held in a kraken's arms, heading <paramref name="yaw"/>, is heeled over (nose down, its +x side up: radians).</summary>
    public static (float Pitch, float Roll) Haul(int id, float yaw)
    {
        if (Holds.Count == 0 || !Holds.TryGetValue(id, out var h)) return default;
        float s = MathF.Sin(yaw), c = MathF.Cos(yaw);
        return (h.Pull.X * s + h.Pull.Y * c + 0.4f * h.Wring, -1.4f * (h.Pull.X * c - h.Pull.Y * s) + h.Wring);
    }

    /// <summary>Whether the boat that was unit <paramref name="id"/> went down in a kraken's arms.</summary>
    public static bool DraggedDown(Simulation sim, int id)
    {
        foreach (var d in sim.Monsters.DraggedUnder) if (d.Boat == id) return true;
        return false;
    }

    private float R(float from, float to) => _random.RandfRange(from, to);
    private static Vector3 Level(Vector3 v) => new(v.X, 0f, v.Z);
    private static float Toward(float a, float b, float by) => Mathf.MoveToward(a, b, by);

    public void UpdateFrame(float alpha, float delta)
    {
        _time += delta;
        var krakens = _sim.Monsters.Krakens;
        Holds.Clear();
        if (krakens.Count == 0 && _looks.Count == 0) return;
        _cost.Begin();
        var u = _sim.Units;
        foreach (var k in krakens)
        {
            if (_done.Contains(k.Unit)) continue;
            int i = u.IndexOf(k.Unit);
            bool dead = k.Done || i < 0 || u.Hp[i] <= 0;
            if (!_looks.TryGetValue(k.Unit, out var l))
            {
                if (dead) { _done.Add(k.Unit); continue; }
                _looks[k.Unit] = l = Make(k.Unit);
            }
            Step(l, k, i, dead, alpha, delta);
        }
        _over.Clear();
        foreach (var (id, l) in _looks) if (l.Act == Act.Dying && l.T > DeadFor) _over.Add(id);
        foreach (int id in _over)
        {
            _looks[id].Skin.QueueFree();
            _looks[id].Pool.QueueFree();
            _looks.Remove(id);
            _done.Add(id);
        }
        _cost.End();
    }

    private Look Make(int id)
    {
        var l = new Look { Id = id, Unit = id, Body = new KrakenBody(id), Skin = new KrakenSkin(id), PoolLook = new ShaderMaterial { Shader = _poolShader ??= new Shader { Code = PoolCode }, RenderPriority = 10 } };
        l.Pool = new MeshInstance3D { Mesh = new PlaneMesh { Size = Vector2.One * 2f }, MaterialOverride = l.PoolLook, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(l.Skin);
        AddChild(l.Pool);
        l.Skin.SetSlice(_slice);
        l.PoolLook.SetShaderParameter("slice_y", _slice);
        return l;
    }
    private static Shader? _poolShader;

    // ---- What it is doing ----------------------------------------------------------------------------------------

    private void Step(Look l, Kraken k, int i, bool dead, float alpha, float delta)
    {
        var u = _sim.Units;
        var def = k.Lair.Monster.Lair!.Kraken!;
        var at = l.Place;
        float speed = 0f;
        if (i >= 0)
        {
            l.Water = (u.Y[i] - LowPolyMesher.WaterDrop) * Bs;
            at = new Vector3(Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), alpha) * Bs, l.Water, Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), alpha) * Bs);
            var gone = new Vector3((u.X[i] - u.PrevX[i]).ToFloat(), 0f, (u.Z[i] - u.PrevZ[i]).ToFloat());
            speed = gone.Length() * Bs * Simulation.TicksPerSecond;
            var way = speed > 0.05f ? gone.Normalized() : l.Way;
            // It comes about in a curve.
            l.Way = Level(l.Way.Lerp(way, 1f - MathF.Exp(-3f * delta)));
            l.Way = l.Way.LengthSquared() > 1e-3f ? l.Way.Normalized() : way;
        }
        l.Age += delta;
        float since = (_sim.Tick - k.Since + alpha) / Simulation.TicksPerSecond;

        // From one thing to the next.
        var act = l.Act;
        if (dead) act = Act.Dying;
        else if (l.Held != 0 && k.Gripped != l.Held && l.Act == Act.Gripping && DraggedDown(_sim, l.Held)) act = Act.Dragging;
        else if (l.Act == Act.Dragging && l.T < DragSeconds && k.State != KrakenState.Rising) act = Act.Dragging;
        else act = k.State switch
        {
            KrakenState.Rising => Act.Rising,
            KrakenState.Gripping => Act.Gripping,
            KrakenState.Thrashing => Act.Thrashing,
            _ => l.Act is Act.Deep or Act.Dragging || l.Act == Act.Diving && l.T > 2.6f || !l.Body.Placed ? Act.Deep : Act.Diving,
        };
        if (act == Act.Dying && l.Act != Act.Dying && (l.Act == Act.Deep || !l.Body.Placed)) l.T = l.Up = 0f; // killed where nobody saw it: it comes up to float
        if (act != l.Act || l.Age <= delta)
        {
            var was = l.Act;
            (l.Act, l.T) = (act, 0f);
            Begin(l, k, was, at);
        }
        else l.T += delta;
        // The rules' clock where what it does is over at a set time.
        if (act is Act.Rising or Act.Gripping or Act.Thrashing) l.T = since;

        bool seen = _fog.Sees((int)MathF.Floor(l.Ring.X / Bs), (int)MathF.Floor(l.Ring.Z / Bs)) && act != Act.Deep || i >= 0 && _fog.Shows(i) || act == Act.Dying && _fog.Sees((int)MathF.Floor(l.Place.X / Bs), (int)MathF.Floor(l.Place.Z / Bs));
        if (!seen) l.Body.Placed = false;
        l.Shown = seen;

        // Struck: it flinches, pale for a moment.
        if (i >= 0)
        {
            int hp = u.Hp[i];
            if (hp < l.Hp - 2 && act is not (Act.Deep or Act.Diving) && seen)
            {
                float hard = Math.Clamp((l.Hp - hp) / 60f, 0.25f, 1f);
                if (l.Hurt < 0.5f)
                {
                    l.Body.Jolt(-l.Front * 0.4f + Vector3.Up * 0.3f, 2.4f * hard, _sim.Units.Hp[i]);
                    _water.Blooded(l.Place + new Vector3(R(-1f, 1f), 0.012f, R(-1f, 1f)) * 1.3f, 0.4f, 1.6f, 6f, 0.7f);
                }
                l.Hurt = Math.Max(l.Hurt, hard);
            }
            l.Hp = hp;
        }
        l.Hurt = Math.Max(0f, l.Hurt - 2.4f * delta);

        // Out of sight in the deep there is nothing to work out.
        if (!seen && act == Act.Deep)
        {
            l.Skin.Visible = l.Pool.Visible = false;
            l.Ring = at;
            return;
        }
        float swim = 0f;
        switch (act)
        {
            case Act.Deep: Deep(l, at, speed, delta); swim = 1f; break;
            case Act.Rising: Rising(l, def, delta); break;
            case Act.Gripping: Gripping(l, k, def, i, alpha, delta); break;
            case Act.Dragging: Dragging(l, delta); break;
            case Act.Thrashing: Thrashing(l, def, delta); break;
            case Act.Diving: Diving(l, at, delta); break;
            case Act.Dying: Dying(l, delta); break;
        }
        // Swimming, its eyes are on top; up in the water, ahead.
        var front = swim > 0f ? Vector3.Up : l.Front;
        l.Body.Front = l.Body.Placed ? l.Body.Front.Lerp(front, 1f - MathF.Exp(-2.6f * delta)).Normalized() : front;
        l.Body.Full = 1f + 0.05f * MathF.Sin(1.35f * _time + l.Id) + 0.12f * l.Hurt;

        l.Skin.Visible = seen;
        Pool(l, def, seen);
        if (!seen) return;
        l.Body.Move(delta);
        Splashes(l, delta);
        Face(l, k, i, delta);
        // Away from the camera it moves on, but nothing of it is made.
        if (InView(l.Place.Lerp(l.Ring, 0.5f), ArmLength + 3f)) l.Skin.Cover(l.Body, delta, _time);
    }

    /// <summary>Whether the camera may see anything within <paramref name="wide"/> metres of <paramref name="at"/>.</summary>
    private bool InView(Vector3 at, float wide)
    {
        if (GetViewport().GetCamera3D() is not { } camera) return true;
        foreach (var side in camera.GetFrustum()) if (side.DistanceTo(at) > wide) return false;
        return true;
    }

    /// <summary>What it does the moment it turns to something else.</summary>
    private void Begin(Look l, Kraken k, Act was, Vector3 at)
    {
        switch (l.Act)
        {
            case Act.Deep:
                // Gone from sight down there: it comes back up into view swimming.
                if (was != Act.Deep) (l.Sunk, l.Up, l.Body.Placed) = (4.5f, 0f, false);
                break;
            case Act.Rising:
                l.Ring = new Vector3(k.RiseX.ToFloat() * Bs, l.Water, k.RiseZ.ToFloat() * Bs);
                Stand(l, at, l.Ring, l.Radius + 0.4f);
                l.Up = 0f;
                l.Inked = false;
                Array.Clear(l.Broke);
                break;
            case Act.Gripping:
                l.Held = k.Gripped;
                if (Boat(l.Held) is { } boat) TakeHold(l, boat, at);
                l.Lash = -1;
                break;
            case Act.Dragging:
                _dragged++;
                l.WhirlAt = Boat(l.Held) is { } sunk ? sunk.Lie.Origin with { Y = l.Water } : l.Ring;
                break;
            case Act.Thrashing:
                foreach (var arm in l.Body.Arm8) (arm.Blow, arm.Landed) = (-1, false);
                // Beaten off a boat it held, it lets go in a cloud of ink.
                if (was == Act.Gripping) Squirt(l);
                l.Held = 0;
                if (was is Act.Deep or Act.Diving) Stand(l, at, l.Ring, 2.6f);
                break;
            case Act.Diving:
                if (was == Act.Gripping) Squirt(l);
                l.Held = 0;
                break;
            case Act.Dying:
                _died++;
                l.Held = 0;
                if (was is Act.Deep) l.Place = l.Ring = at with { Y = l.Water };
                l.Body.Jolt(Vector3.Up * 0.6f, 5f, l.Id);
                break;
        }
    }

    private void Squirt(Look l)
    {
        if (l.Inked) return;
        l.Inked = true;
        _inked++;
        var on = l.Place + Vector3.Up * 0.012f;
        for (int n = 0; n < 26; n++)
        {
            float a = n * MathF.Tau / 13f + R(-0.3f, 0.3f);
            var out_ = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
            // Out in jets first, then rolling on by itself.
            _water.Squirt(on + out_ * R(0.3f, 1.4f), out_ * (n < 13 ? R(1.8f, 3.2f) : R(0.4f, 1.4f)), R(0.6f, 1.1f), R(1.8f, 3.6f), 13f, 0.92f);
        }
    }

    /// <summary>Picks where its mantle sits to reach <paramref name="over"/> from: <paramref name="off"/> metres away at least, on the side it came from, or else where there is water.</summary>
    private void Stand(Look l, Vector3 at, Vector3 over, float off)
    {
        var from = Level(at - over);
        from = from.LengthSquared() > 0.05f ? from.Normalized() : -l.Way;
        off = Math.Max(off, Level(at - over).Length());
        for (int n = 0; n < 13; n++)
        {
            float a = (n + 1) / 2 * (n % 2 == 0 ? 1f : -1f) * MathF.PI / 6f;
            var way = from.Rotated(Vector3.Up, a);
            var place = over + way * off;
            if (!Wet(place) || !Wet(place + way * 1.4f) || !Wet(place + way.Cross(Vector3.Up) * 1.2f) || !Wet(place - way.Cross(Vector3.Up) * 1.2f)) continue;
            (l.Place, l.Front) = (place with { Y = l.Water }, -way);
            return;
        }
        (l.Place, l.Front) = ((over + from * off) with { Y = l.Water }, -from);
    }

    private bool Wet(Vector3 at) => _sim.Boats.Surface((int)MathF.Floor(at.X / Bs), (int)MathF.Floor(at.Z / Bs)) >= 0;

    // ---- The boat it holds ---------------------------------------------------------------------------------------

    /// <summary>A boat as its arms find it: how it lies, its length, width and deck, and its mast.</summary>
    private readonly record struct Hull(Transform3D Lie, float Length, float Beam, float Deck, Vector3 Foot, Vector3 Top, bool HasMast);

    private Hull? Boat(int id)
    {
        if (DetailedUnits.BerthOf(id) is { } berth)
        {
            var c = berth.Parts;
            int mast = Array.IndexOf(c.Kind, ShipBone.Mast);
            return new Hull(berth.Lie, c.Length, c.Beam, c.Deck, mast >= 0 ? c.Joint[mast] : default, mast >= 0 ? c.End[mast] : default, mast >= 0);
        }
        // Drawn in one piece: as big as its model.
        var u = _sim.Units;
        int i = u.IndexOf(id);
        if (i < 0) return null;
        string model = _sim.Content.Units[u.Def[i]].Model;
        if (!Sizes.TryGetValue(model, out var size)) Sizes[model] = size = UnitModels.Build(model).GetAabb().Size;
        float fx = u.FaceX[i].ToFloat(), fz = u.FaceZ[i].ToFloat(), yaw = MathF.Atan2(fx, fz);
        var at = new Vector3(u.X[i].ToFloat() * Bs, (u.Y[i] - LowPolyMesher.WaterDrop) * Bs, u.Z[i].ToFloat() * Bs);
        return new Hull(new Transform3D(new Basis(Vector3.Up, yaw), at), Math.Max(size.X, size.Z), Math.Min(size.X, size.Z), UnitModels.DeckHeight(model) * Bs, default, default, false);
    }
    private static readonly Dictionary<string, Vector3> Sizes = new();

    /// <summary>Shares its arms out: two by its mantle stay free, one takes the mast, the rest go round the hull side by side, each over the side it stands on.</summary>
    private void TakeHold(Look l, in Hull boat, Vector3 at)
    {
        var middle = boat.Lie.Origin with { Y = l.Water };
        // Far enough off for the hull to lie before it.
        var way = Level(l.Place - middle);
        way = way.LengthSquared() > 0.05f ? way.Normalized() : -l.Front;
        float reach = 0.5f * (MathF.Abs(way.Dot(boat.Lie.Basis.Z)) * boat.Length + MathF.Abs(way.Dot(boat.Lie.Basis.X)) * boat.Beam) + 1.75f;
        Stand(l, l.Place, middle, reach);
        way = -l.Front;
        var back = boat.Lie.AffineInverse();
        var order = new List<(float Near, int Arm)>();
        for (int a = 0; a < Arms; a++) order.Add((-Level(l.Body.Arm8[a].Root - middle).Normalized().Dot(way), a));
        order.Sort();
        foreach (var arm in l.Body.Arm8) (arm.Doing, arm.Blow, arm.Landed) = (Doing.Standing, -1, false);
        // As many round it as it has room for.
        int round = Math.Clamp((int)MathF.Round(boat.Length / 1.15f), 2, 5);
        var rest = new List<(float Z, float X, int Arm)>();
        for (int n = 2; n < Arms; n++)
        {
            var p = back * l.Body.Arm8[order[n].Arm].Root;
            rest.Add((p.Z, p.X, order[n].Arm));
        }
        l.Masted = boat.HasMast;
        if (boat.HasMast)
        {
            int best = 0;
            for (int n = 1; n < rest.Count; n++) if (MathF.Abs(rest[n].Z - boat.Foot.Z) < MathF.Abs(rest[best].Z - boat.Foot.Z)) best = n;
            var arm = l.Body.Arm8[rest[best].Arm];
            (arm.Doing, arm.Side, arm.Along) = (Doing.Masted, rest[best].X >= 0f ? 1f : -1f, 0.25f);
            rest.RemoveAt(best);
            _masts++;
        }
        // Too many for a small boat: those furthest off stay up.
        rest.Sort((a, b) => MathF.Abs(a.X).CompareTo(MathF.Abs(b.X)));
        while (rest.Count > round) rest.RemoveAt(rest.Count - 1);
        rest.Sort();
        for (int n = 0; n < rest.Count; n++)
        {
            var arm = l.Body.Arm8[rest[n].Arm];
            float along = rest.Count == 1 ? 0f : Mix(-0.72f, 0.72f, n / (rest.Count - 1f));
            (arm.Doing, arm.Side, arm.Along, arm.Slant) = (Doing.Wrapped, rest[n].X >= 0f ? 1f : -1f, along, along > 0f ? -0.24f : 0.24f);
            _wraps++;
        }
    }

    /// <summary>How hard it pulls, <paramref name="t"/> seconds into its grip (0..1): a long heave, and slack.</summary>
    private static float Pull(float t)
    {
        float p = t / PullEvery % 1f;
        return p < 0.55f ? Ease(p / 0.55f) : 1f - Ease((p - 0.55f) / 0.45f);
    }

    /// <summary>Its arms round the boat it has, <paramref name="t"/> seconds since they closed on it.</summary>
    private void Hug(Look l, in Hull boat, float t, float tight)
    {
        float round = Ease((t - 0.2f) / 0.45f);
        foreach (var arm in l.Body.Arm8)
        {
            if (arm.Doing is not (Doing.Wrapped or Doing.Masted)) continue;
            arm.Drive = t < 0.7f ? 1.9f : 1.35f;
            arm.Out = Mix(arm.Out, Mix(6.6f, 8.7f, Ease(t / 3f)), 0.2f);
            arm.Grip = Ease(t / 0.8f) * (0.35f + 0.65f * tight);
            arm.Root = (boat.Lie * new Vector3(arm.Side * (0.5f * boat.Beam + 0.3f), 0f, arm.Doing == Doing.Masted ? boat.Foot.Z : arm.Along * 0.5f * boat.Length)) with { Y = l.Water };
            if (arm.Doing == Doing.Masted) l.Body.Climb(arm, boat.Lie, boat.Beam, boat.Deck, boat.Foot, boat.Top, Ease((t - 0.25f) / 0.8f), tight, _time);
            else l.Body.Wrap(arm, boat.Lie, boat.Length, boat.Beam, boat.Deck, round, tight);
        }
    }

    // ---- What its arms do ----------------------------------------------------------------------------------------

    /// <summary>Under the water, on its way or lying in its deep.</summary>
    private void Deep(Look l, Vector3 at, float speed, float delta)
    {
        float going = Math.Clamp(speed / 2.5f, 0f, 1f);
        l.Swims += delta / Mix(3.4f, 1.5f, going);
        // Arms opening slowly, then snapped together: each stroke throws it ahead.
        float beat = l.Swims % 1f, open = beat < 0.68f ? Ease(beat / 0.68f) : 1f - Ease((beat - 0.68f) / 0.32f);
        float surge = going * 0.35f * MathF.Sin(MathF.Tau * (beat - 0.05f));
        l.Up = 0f;
        // It catches up with where it is after going down somewhere else.
        l.Sunk = Toward(l.Sunk, 0f, 1.1f * delta);
        var to = at with { Y = l.Water - 1.05f - l.Sunk } + l.Way * surge;
        if (l.Body.Placed) l.Place = l.Place.Lerp(to, 1f - MathF.Exp(-Mix(1.2f, 7f, Ease(l.T / 2f)) * delta));
        else l.Place = l.Sunk > 1f ? l.Place with { Y = to.Y } : to;
        l.Ring = at;
        l.Body.Swim(l.Place, l.Way, _time);
        var crown = l.Place - l.Way * 1.9f + Vector3.Down * 0.15f;
        for (int a = 0; a < Arms; a++)
        {
            var arm = l.Body.Arm8[a];
            (arm.Doing, arm.Drive, arm.Out, arm.Grip, arm.Wet) = (Doing.Trailing, Mix(0.55f, 0.8f, going), 0f, 0f, 0f);
            arm.Root = crown;
            l.Body.Trail(arm, crown, -l.Way, (a + 0.5f) * MathF.Tau / Arms, 0.35f + (0.5f + 0.6f * going) * open, 1f - going, l.Water - 0.4f, _time);
        }
        l.Front = l.Way;
    }

    /// <summary>The arm's place in the ring, and the order they come up in.</summary>
    private static (Vector3 Out, int Turn) InRing(Look l, int a)
    {
        float turn = a * MathF.Tau / Arms + l.Id * 0.31f;
        return (new Vector3(MathF.Cos(turn), 0f, MathF.Sin(turn)), a * 3 % Arms);
    }

    private void Rising(Look l, KrakenDef def, float delta)
    {
        l.Radius = def.Radius * Bs;
        float all = def.RiseTicks / (float)Simulation.TicksPerSecond, left = all - l.T;
        float rear = Ease((Rears - left) / (0.7f * Rears));
        for (int a = 0; a < Arms; a++)
        {
            var arm = l.Body.Arm8[a];
            var (out_, turn) = InRing(l, a);
            arm.Root = l.Ring + out_ * (0.97f * l.Radius);
            float up = Ease((l.T - 0.12f - 0.1f * turn) / 1.05f);
            (arm.Doing, arm.Drive, arm.Grip, arm.Out) = (Doing.Standing, Mix(1f, 1.5f, rear), 0f, up * (6f + 0.9f * arm.Chance));
            // Leaning in over what they are round, curled; then back, opening, before they come down.
            l.Body.Stand(arm, -out_, Mix(-0.12f, -0.62f, rear), Mix(0.95f, 0.2f, rear), Mix(3.4f, 1.3f, rear), 0.17f, _time);
        }
        l.Up = Toward(l.Up, l.T > 0.8f ? 1f : 0f, delta * 0.85f);
        l.Body.Sit(l.Place, l.Front, Ease(l.Up), 0.1f + 0.22f * rear, 0f, _time);
    }

    private void Gripping(Look l, Kraken k, KrakenDef def, int i, float alpha, float delta)
    {
        if (Boat(l.Held) is not { } boat) return;
        float t = l.T, pull = Pull(t) * Ease(t / 1.2f), share = Math.Clamp(t * Simulation.TicksPerSecond / Math.Max(1, def.GripTicks), 0f, 1f);
        if ((int)(t / PullEvery) != (int)((t - delta) / PullEvery)) _pulls++;
        Hug(l, boat, t, pull);
        var to = Level(l.Place - boat.Lie.Origin).Normalized();
        // Heeled over to it, lower at every pull, and wrung a little all the time.
        float hard = Ease(t / 0.6f) * (0.045f + 0.075f * share + 0.065f * pull);
        Holds[l.Held] = (-(0.08f + 0.42f * share * share + 0.13f * pull) * Ease(t / 0.5f), new Vector2(to.X, to.Z) * hard, 0.02f * MathF.Sin(17f * _time) * pull);

        Lashing(l, k, def, i, alpha, delta);
        l.Up = Toward(l.Up, 1f, delta * 1.2f);
        l.Body.Sit(l.Place, l.Front, Ease(l.Up) + 0.04f * pull, 0.08f + 0.16f * pull, 0f, _time);
    }

    /// <summary>The two arms left free: up and swaying, until the rules' next lash is due; then one rears back and comes down as it lands.</summary>
    private void Lashing(Look l, Kraken k, KrakenDef def, int i, float alpha, float delta)
    {
        float every = Math.Max(1, def.LashTicks) / (float)Simulation.TicksPerSecond;
        int next = (int)(l.T / every);
        float until = (next + 1) * every - l.T, since = l.T - next * every;
        if (next != l.Lash)
        {
            // It has just come down (or it has only just closed on the boat).
            if (l.Lash >= 0) Slap(l, l.LashAt, true);
            l.Lash = next;
        }
        if (until > 0.12f || l.LashAt == Vector3.Zero) l.LashAt = LashSpot(l, i, def);
        int free = 0;
        var side = new Vector3(-l.Front.Z, 0f, l.Front.X);
        for (int a = 0; a < Arms; a++)
        {
            var arm = l.Body.Arm8[a];
            if (arm.Doing is Doing.Wrapped or Doing.Masted) continue;
            float which = free % 2 == 0 ? 1f : -1f;
            bool near = free < 2, mine = near && (next & 1) == free, lately = near && (next & 1) != free && next > 0;
            if (near)
            {
                // By its mantle, one either side.
                var root = l.Place + l.Front * 0.5f + side * (1.55f * which);
                arm.Root = arm.Root.Lerp(root, 1f - MathF.Exp(-4f * delta));
            }
            free++;
            (arm.Doing, arm.Drive, arm.Grip) = (Doing.Standing, 1f, 0f);
            arm.Out = Toward(arm.Out, 6.8f, 3f * delta);
            var to = Level(l.LashAt - arm.Root).Normalized();
            if (mine && until < 0.2f || lately && since < 0.4f)
            {
                arm.Doing = Doing.Thrown;
                arm.Drive = since < 0.4f && !mine ? 1.6f : 2.6f;
                l.Body.Throw(arm, l.LashAt, l.Water, _time);
                continue;
            }
            float wind = mine ? Ease((WindUp - until) / (0.6f * WindUp)) : 0f;
            arm.Drive = 1f + 0.6f * wind;
            var lean = near ? to : Level(l.Ring - arm.Root).Normalized();
            l.Body.Stand(arm, lean, Mix(0.12f, -0.85f, wind), Mix(0.55f, -0.35f, wind), Mix(3.1f, -1.2f, wind), 0.3f, _time);
        }
    }

    /// <summary>Where its free arm comes down next: on the nearest boat the rules would lash (not the one it holds), or else on the water beside it.</summary>
    private Vector3 LashSpot(Look l, int i, KrakenDef def)
    {
        var u = _sim.Units;
        int best = -1;
        float near = def.LashReach * def.LashReach;
        for (int j = 0; j < u.Count; j++)
        {
            int p = u.Owner[j];
            if (u.Id[j] == l.Held || p < 0 || p >= Simulation.WildPlayer || u.Hp[j] <= 0 || !_sim.Content.Units[u.Def[j]].IsBoat || !_sim.Truces.Hostile(Simulation.WildPlayer, p)) continue;
            float dx = (u.X[j] - u.X[i]).ToFloat(), dz = (u.Z[j] - u.Z[i]).ToFloat(), d = dx * dx + dz * dz;
            if (d <= near) (best, near) = (j, d);
        }
        if (best >= 0 && Boat(u.Id[best]) is { } boat) return boat.Lie * new Vector3(0f, boat.Deck, 0.2f * boat.Length);
        var side = new Vector3(-l.Front.Z, 0f, l.Front.X) * ((l.Lash & 1) == 0 ? -1f : 1f);
        return (l.Place + side * 4.2f + l.Front * 0.6f) with { Y = l.Water };
    }

    /// <summary>An arm coming down: on a deck, or flat on the water.</summary>
    private void Slap(Look l, Vector3 at, bool lash)
    {
        if (lash) _lashes++;
        else _slaps++;
        if (!l.Shown) return;
        var on = at with { Y = l.Water + 0.015f };
        _water.Burst(on, 0.5f, 1.2f, 26, 0.034f);
        var way = Level(at - l.Place);
        if (way.LengthSquared() > 0.1f) _water.Burst(on + way.Normalized() * 1.5f, 0.35f, 0.8f, 14, 0.026f);
    }

    private void Dragging(Look l, float delta)
    {
        float t = l.T, heave = Math.Max(Bump((t - 0.1f) / 0.45f), Bump((t - 0.75f) / 0.45f)), down = Ease((t - 1.15f) / 1.5f);
        if (Boat(l.Held) is { } boat)
        {
            Hug(l, boat, 9f, Math.Max(heave, down));
            var to = Level(l.Place - boat.Lie.Origin).Normalized();
            Holds[l.Held] = (0f, new Vector2(to.X, to.Z) * (0.16f + 0.1f * heave + 0.5f * down), 0.03f * MathF.Sin(19f * _time) * (1f - down));
        }
        foreach (var arm in l.Body.Arm8)
        {
            if (arm.Doing is Doing.Wrapped or Doing.Masted) continue;
            // The free ones come down over it as it goes.
            (arm.Doing, arm.Drive) = (Doing.Standing, 1.2f);
            arm.Out = Mix(6.8f, 0f, Ease((t - 1.3f) / 1.4f));
            l.Body.Stand(arm, Level(l.WhirlAt - arm.Root).Normalized(), Mix(0.05f, 0.6f, down), 0.9f, 2.6f, 0.25f, _time);
        }
        l.Up = Toward(l.Up, t < 1.2f ? 1f : 0f, delta * 0.75f);
        l.Body.Sit(l.Place + l.Front * (0.5f * down), l.Front, Ease(l.Up), 0.1f + 0.3f * heave - 0.25f * down, 0f, _time);
    }

    private static float Bump(float t) => t is <= 0f or >= 1f ? 0f : MathF.Sin(MathF.PI * t);

    /// <summary>Beating the water after a miss or after being beaten off.</summary>
    private void Thrashing(Look l, KrakenDef def, float delta)
    {
        float all = def.ThrashTicks / (float)Simulation.TicksPerSecond, t = l.T, ends = Ease((t - (all - 0.9f)) / 0.9f);
        float wide = 1f - Ease((t - 0.55f) / 0.35f);
        for (int a = 0; a < Arms; a++)
        {
            var arm = l.Body.Arm8[a];
            var (out_, turn) = InRing(l, a);
            var root = l.Place + out_ * 1.3f;
            arm.Root = arm.Root.Lerp(root, 1f - MathF.Exp(-5f * delta));
            arm.Grip = 0f;
            arm.Out = Toward(arm.Out, Mix(7f, 0f, ends), 9f * delta);
            // Each beats to its own time.
            float every = 1.15f + 0.45f * arm.Chance, beat = (t - 0.5f) / every + arm.Chance;
            int blow = (int)MathF.Floor(beat);
            float p = beat - blow;
            if (blow != arm.Blow) (arm.Blow, arm.Landed) = (blow, false);
            if (wide > 0.3f || ends > 0.1f)
            {
                // Flung wide open.
                (arm.Doing, arm.Drive) = (Doing.Standing, Mix(1f, 1.8f, wide));
                l.Body.Stand(arm, out_, Mix(0.15f, 0.5f, wide), Mix(0.5f, 0.25f, wide), Mix(2.8f, -0.9f, wide), Mix(0.25f, 0.4f, wide), 1.7f * _time);
                continue;
            }
            var way = out_.Rotated(Vector3.Up, 1.1f * (Chance(l.Id + blow * 7, a) - 0.5f));
            if (p is > 0.52f and < 0.86f)
            {
                (arm.Doing, arm.Drive) = (Doing.Thrown, p < 0.68f ? 2.6f : 1.4f);
                var target = (l.Place + way * 4.4f) with { Y = l.Water };
                l.Body.Throw(arm, target, l.Water, _time);
                if (p > 0.63f && !arm.Landed)
                {
                    arm.Landed = true;
                    Slap(l, target, false);
                }
                continue;
            }
            float wind = p >= 0.86f ? 0f : Ease(p / 0.4f);
            (arm.Doing, arm.Drive) = (Doing.Standing, 1.4f);
            l.Body.Stand(arm, way, Mix(0.25f, -0.6f, wind), Mix(0.4f, -0.35f, wind), Mix(1.8f, -1.2f, wind), 0.3f, 1.5f * _time);
        }
        l.Up = Toward(l.Up, ends > 0.3f ? 0f : 1f, delta * 1.3f);
        l.Body.Sit(l.Place, l.Front.Rotated(Vector3.Up, 0.2f * (1f - wide) * MathF.Sin(3.1f * t)), Ease(l.Up) + 0.1f * wide, 0.12f + 0.4f * wide + 0.12f * MathF.Sin(5.3f * t) * (1f - wide), 0f, _time);
    }

    /// <summary>Going under: the mantle first, its arms after it, the last of them waving.</summary>
    private void Diving(Look l, Vector3 at, float delta)
    {
        for (int a = 0; a < Arms; a++)
        {
            var arm = l.Body.Arm8[a];
            var (out_, turn) = InRing(l, a);
            arm.Root = arm.Root.Lerp(l.Place + out_ * 1.1f, 1f - MathF.Exp(-3f * delta));
            (arm.Doing, arm.Drive, arm.Grip) = (Doing.Standing, 1.1f, 0f);
            arm.Out = Toward(arm.Out, 0f, delta * (l.T > 0.1f * turn ? 5f : 0f));
            l.Body.Stand(arm, out_, 0.12f, 0.4f, 2.8f, 0.3f, 1.4f * _time);
        }
        l.Up = Toward(l.Up, 0f, delta * 0.9f);
        l.Body.Sit(l.Place, l.Front, Ease(l.Up), -0.1f, 0f, _time);
    }

    /// <summary>Killed.</summary>
    private void Dying(Look l, float delta)
    {
        float t = l.T, sinks = Math.Max(0f, t - FloatsFor), under = 0.16f * sinks * sinks, slow = 0.09f * sinks;
        // Turning slowly as it goes down.
        l.Front = l.Front.Rotated(Vector3.Up, slow * delta);
        for (int a = 0; a < Arms; a++)
        {
            var arm = l.Body.Arm8[a];
            var (out_, turn) = InRing(l, a);
            arm.Root = arm.Root.Lerp(l.Place + out_.Rotated(Vector3.Up, 0.05f * sinks * sinks) * 1.05f, 1f - MathF.Exp(-1.6f * delta)) with { Y = l.Water - under };
            arm.Grip = 0f;
            float falls = 0.75f + 0.2f * turn;
            if (t < falls)
            {
                // Stiff, straight up, shaking.
                (arm.Doing, arm.Drive) = (Doing.Standing, 1.7f);
                arm.Out = Toward(arm.Out, 7f, 9f * delta);
                l.Body.Stand(arm, out_, 0.12f, 0.15f, 0.5f, 0.22f, 9f * _time);
                continue;
            }
            if (arm.Doing != Doing.Limp)
            {
                (arm.Doing, arm.Landed) = (Doing.Limp, false);
                _limp++;
            }
            arm.Drive = Mix(1.5f, 1f, Ease((t - falls) / 1.2f));
            if (!arm.Landed && t > falls + 0.62f)
            {
                arm.Landed = true;
                if (l.Shown) _water.Burst((arm.Root + out_ * 4f) with { Y = l.Water + 0.015f }, 0.45f, 0.8f, 16, 0.028f);
            }
            l.Body.Lie(arm, out_.Rotated(Vector3.Up, 0.5f * (arm.Chance - 0.5f)), l.Water - 0.9f * under, 0.5f * Ease(sinks / 2f), _time);
        }
        l.Up = Toward(l.Up, 1f, delta * 0.8f);
        float over = Ease((t - 0.9f) / 1.9f);
        l.Body.Sit(l.Place + Vector3.Down * (under + 0.25f * over), l.Front, Mix(Ease(l.Up) + 0.06f * Bump(t / 0.9f), 0.9f, over), Mix(-0.05f, 0.2f, over), over, 0.4f * _time);
    }

    // ---- Its face, and the water round it ------------------------------------------------------------------------

    private void Face(Look l, Kraken k, int i, float delta)
    {
        var skin = l.Skin;
        float open = 1f, wide = 0.3f, anger = 0.35f, glow = 0.12f, gone = 0f, calm = 1f - MathF.Exp(-6f * delta);
        var looks = l.Ring;
        switch (l.Act)
        {
            case Act.Deep: (glow, looks, anger) = (0.35f, l.Place + l.Way * 4f + Vector3.Up * 3f, 0.6f); break;
            case Act.Rising: (glow, anger) = (0.55f, 0.8f); break;
            case Act.Gripping:
                (glow, anger, wide) = (0.5f + 0.5f * Pull(l.T), 1f, 0.12f);
                if (Boat(l.Held) is { } boat) looks = boat.Lie.Origin + Vector3.Up * boat.Deck;
                // An eye for where the next blow goes.
                float until = MathF.IEEERemainder(l.T, def_(k)) * -1f;
                if (until is > 0f and < 0.9f) looks = l.LashAt;
                break;
            case Act.Dragging: (glow, anger, wide) = (1f, 1f, 0.12f); looks = l.WhirlAt; break;
            case Act.Thrashing: (glow, anger, wide) = (0.7f, 0.9f, 0.5f); looks = l.Place + l.Front * 6f; break;
            case Act.Dying:
                (glow, anger, looks) = (Math.Max(0f, 1f - l.T) * (MathF.Sin(40f * l.T) > 0f ? 1f : 0.2f), 0f, l.Place + l.Front * 6f + Vector3.Up * 2f);
                (open, wide, gone) = (Mix(1.15f, 0.42f, Ease((l.T - 1.6f) / 2.2f)), Mix(0.1f, 1f, Ease((l.T - 0.6f) / 1.5f)), Ease((l.T - 1f) / 3.5f));
                break;
        }
        if (l.Act != Act.Dying)
        {
            // Blinking now and then, and shut tight as it is struck.
            float blink = Mathf.PosMod(_time + l.Id * 0.37f, 4.6f);
            if (blink < 0.22f) open = MathF.Abs(blink - 0.11f) / 0.11f;
            open = Math.Min(open, 1f - 0.9f * Math.Min(1f, 1.6f * l.Hurt));
            skin.Open += (open - skin.Open) * (1f - MathF.Exp(-28f * delta));
        }
        else skin.Open += (open - skin.Open) * calm;
        skin.Wide += (wide - skin.Wide) * calm;
        skin.Anger += (anger - skin.Anger) * calm;
        skin.Glow += (glow - skin.Glow) * calm;
        skin.Hurt = l.Hurt;
        skin.Gone = gone;
        skin.Looks = looks;

        static float def_(Kraken k) => Math.Max(1, k.Lair.Monster.Lair!.Kraken!.LashTicks) / (float)Simulation.TicksPerSecond;
    }

    /// <summary>The ring it warns with as it rises, and the whirl left where a boat (or it) went down.</summary>
    private void Pool(Look l, KrakenDef def, bool seen)
    {
        float strong = 0f, closing = 0f, whirl = 0f, wide = def.Radius * Bs;
        var at = l.Ring;
        if (l.Act == Act.Rising)
        {
            closing = Math.Clamp(l.T * Simulation.TicksPerSecond / Math.Max(1, def.RiseTicks), 0f, 1f);
            strong = Ease(l.T / 0.35f);
        }
        else if (l.Act == Act.Gripping && l.T < 0.4f) (strong, closing) = (1f - Ease(l.T / 0.4f), 1f);
        else if (l.Act == Act.Dragging && l.T > 0.9f) (strong, whirl, closing, at, wide) = (Ease((l.T - 0.9f) / 1.2f), 1f, 1f, l.WhirlAt, 0.8f * wide);
        if (whirl > 0f) l.Whirl = 1f;
        else if (l.Whirl > 0f)
        {
            // It closes over by itself.
            l.Whirl -= (float)GetProcessDeltaTime() / 2.2f;
            if (strong <= 0f) (strong, whirl, closing, at, wide) = (Ease(l.Whirl), 1f, 0.6f, l.WhirlAt, 0.8f * wide);
        }
        l.Pool.Visible = seen && strong > 0.01f;
        if (!l.Pool.Visible) return;
        l.Pool.Transform = new Transform3D(Basis.FromScale(new Vector3(1.35f * wide, 1f, 1.35f * wide)), at with { Y = l.Water + 0.035f });
        l.PoolLook.SetShaderParameter("closing", closing);
        l.PoolLook.SetShaderParameter("strength", strong);
        l.PoolLook.SetShaderParameter("whirl", whirl);
    }

    /// <summary>The water where its arms and its mantle go through it: thrown up as they break it, churned round them, running off them.</summary>
    private void Splashes(Look l, float delta)
    {
        if (l.Act == Act.Deep || delta <= 0f) return;
        float top = l.Water + 0.012f;
        bool slack = l.Act == Act.Dying && l.T > 2.5f;
        for (int a = 0; a < Arms; a++)
        {
            var arm = l.Body.Arm8[a];
            // Where it comes out of the water, going along it from the root.
            int out_ = -1;
            for (int n = 1; n < Points; n++)
                if (arm.At[n - 1].Y <= l.Water && arm.At[n].Y > l.Water) { out_ = n; break; }
            if (out_ < 0)
            {
                arm.Wet = 0f;
                l.Broke[a] = false;
                continue;
            }
            Vector3 lo = arm.At[out_ - 1], hi = arm.At[out_];
            var at = lo.Lerp(hi, (l.Water - lo.Y) / Math.Max(1e-4f, hi.Y - lo.Y)) with { Y = top };
            float thick = Radius((out_ - 1) / (Points - 1f));
            if (!l.Broke[a])
            {
                l.Broke[a] = true;
                arm.Wet = 1f;
                if (l.Act == Act.Rising)
                {
                    _breached++;
                    _water.Burst(at, 0.4f, 0.9f, 18, 0.03f);
                }
            }
            if (slack) continue;
            l.Foam[a] -= delta;
            if (l.Foam[a] <= 0f)
            {
                l.Foam[a] = R(0.09f, 0.18f);
                float turn = R(0f, MathF.Tau);
                var way = new Vector3(MathF.Cos(turn), 0f, MathF.Sin(turn));
                _water.Churn(at + way * thick, way * R(0.05f, 0.25f), 1.2f, 0.13f, 0.25f, 0.65f);
            }
            l.Ripple[a] -= delta;
            if (l.Ripple[a] <= 0f)
            {
                l.Ripple[a] = R(0.45f, 0.8f);
                _water.Ripple(at, 1.1f * thick, 0.9f, 1.6f, 0.55f);
            }
            // Water off whatever of it is up: streaming at first, then a drip.
            arm.Wet = Math.Max(0.06f, arm.Wet - 0.45f * delta);
            l.Drops[a] += delta * 70f * arm.Wet * arm.Wet;
            while (l.Drops[a] >= 1f)
            {
                l.Drops[a] -= 1f;
                int n = out_ + (int)(R(0f, 0.999f) * (Points - out_));
                float r = Radius(n / (Points - 1f)), turn = R(0f, MathF.Tau);
                if (arm.At[n].Y < l.Water + 0.1f) continue;
                _water.Shed(arm.At[n] + new Vector3(MathF.Cos(turn) * r, -0.6f * r, MathF.Sin(turn) * r), arm.Speed[n] * 0.35f, R(0.014f, 0.032f), top);
            }
        }
        // Round the mantle, wherever it is through the surface.
        var ribs = l.Body.Rib;
        for (int n = 1; n < Ribs; n++)
        {
            if (ribs[n - 1].Y > l.Water || ribs[n].Y <= l.Water) continue;
            l.Churn += delta * (slack ? 5f : l.Up is > 0.03f and < 0.97f ? 60f : 16f);
            var middle = ribs[n - 1].Lerp(ribs[n], (l.Water - ribs[n - 1].Y) / Math.Max(1e-4f, ribs[n].Y - ribs[n - 1].Y)) with { Y = top };
            while (l.Churn >= 1f)
            {
                l.Churn -= 1f;
                float turn = R(0f, MathF.Tau);
                var way = new Vector3(MathF.Cos(turn), 0f, MathF.Sin(turn));
                _water.Churn(middle + way * R(1.05f, 1.35f), way * R(0.1f, 0.4f), 1.5f, 0.2f, 0.4f, 0.6f);
                if (l.Up < 0.97f && !slack) _water.Shed(middle + way * R(0.4f, 1.2f) + Vector3.Up * R(0.2f, 1.6f), way * R(0.1f, 0.5f), R(0.016f, 0.036f), top);
                if (R(0f, 1f) < 0.12f) _water.Ripple(middle, 1.2f, 1.8f, 2.2f, 0.5f);
            }
            break;
        }
    }
}
