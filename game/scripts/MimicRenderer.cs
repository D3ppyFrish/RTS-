using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// Draws the treasure chests out in the wilds and the mimics posing as them (see <c>MonsterSystem.Mimics.cs</c>): an iron-bound
/// chest of dark wood with a gold lock plate, built of boxes so its lid swings on its hinge. A real chest and a mimic posing look
/// the same, but for the tell: now and then a mimic's lid lifts a hair, as if it breathed, and the tip of a tongue shows in the
/// gap. One your side has looked over and found out shows two ember eyes in that gap all the time.
/// <para>Awake, the chest has teeth: rows of fangs on the rim and under the lid, a red maw, a long tongue lolling and swinging,
/// yellow eyes inside the lid, and four stubby legs it scuttles on in hops. Its moments: springing, the lid flies open and it
/// leaps at its prey; striking, the lid gapes wide and slams shut; its first bite a chomp with a spray of red; struck, it
/// quivers; shutting its lid again, it settles down on its spot; dying, it flops over on its side, lid hanging and tongue
/// limp, and its hoard bursts out of it in coins and crystal. A real chest opened swings its lid back in a fountain of coins and
/// stands open and empty a while. Only what you see is drawn. Look only: it reads the core and changes nothing.</para>
/// </summary>
public partial class MimicRenderer : Node3D
{
    private const int FloatsPerInstance = 16; // 12 transform + 4 colour
    private const float W = 0.92f, D = 0.62f, BodyH = 0.46f, LidH = 0.2f;
    private const float SpringSeconds = 0.6f, BiteSeconds = 0.5f, DieSeconds = 0.8f, OpenSeconds = 0.55f, CoinSeconds = 1.6f;
    private const float OpenLingerSeconds = 40f, CorpseSeconds = 14f;

    private static readonly Color Wood = new(0.46f, 0.28f, 0.14f), WoodDark = new(0.3f, 0.17f, 0.08f), WoodLight = new(0.56f, 0.36f, 0.18f);
    private static readonly Color Iron = new(0.2f, 0.2f, 0.23f), Gold = new(0.96f, 0.74f, 0.22f), Maw = new(0.32f, 0.03f, 0.06f);
    private static readonly Color Tongue = new(0.86f, 0.3f, 0.38f), Tooth = new(0.95f, 0.92f, 0.8f), Leg = new(0.26f, 0.14f, 0.1f);
    private static readonly Color EyeYellow = new(1f, 0.82f, 0.18f), Ember = new(1f, 0.32f, 0.08f), Coin = new(1f, 0.82f, 0.3f);
    private static readonly Color Crystal = new(0.45f, 0.8f, 1f), Blood = new(0.6f, 0.02f, 0.04f), Dust = new(0.55f, 0.48f, 0.38f);

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private MultiMesh _solid = null!, _glow = null!;
    private float[] _solidBuf = Array.Empty<float>(), _glowBuf = Array.Empty<float>();
    private int _solidCount, _glowCount;
    private float _time;
    private int _chestsDrawn, _awakeDrawn, _breathing, _eyes, _moments;

    // Per mimic id: its yaw, the quiver from blows, its hop phase, the last hit points seen, and where it was last drawn.
    private readonly Dictionary<int, Body> _bodies = new();
    // Per chest index: where its mimic was last drawn and which way it faced (for its corpse).
    private readonly Dictionary<int, (Vector3 At, float Yaw)> _last = new();

    private struct Body
    {
        public float Yaw, Quiver, QuiverV, Phase;
        public int Hp;
        public bool Seen;
    }

    public void Init(Simulation sim, FogOfWar fog)
    {
        _sim = sim;
        _fog = fog;
        var worldBox = new Aabb(new Vector3(-8, -8, -8),
            new Vector3(sim.World.SizeX + 16, sim.World.SizeY + 16, sim.World.SizeZ + 16) * ChunkMesher.BlockSize);
        var solidMat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.75f };
        _solid = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = new BoxMesh { Size = Vector3.One } };
        AddChild(new MultiMeshInstance3D { Multimesh = _solid, MaterialOverride = solidMat, CustomAabb = worldBox });
        var glowMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        };
        _glow = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = new BoxMesh { Size = Vector3.One } };
        AddChild(new MultiMeshInstance3D { Multimesh = _glow, MaterialOverride = glowMat, CustomAabb = worldBox, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    /// <summary>What is drawn now, for scripted checks.</summary>
    public string Describe()
    {
        var m = _sim.Monsters;
        int known = 0, shut = 0;
        foreach (var c in m.Chests)
        {
            if (c.IsMimic && c.Knows(PlayerControl.LocalPlayer)) known++;
            if (m.LooksShut(c)) shut++;
        }
        return $"chests={m.Chests.Count} chests_shut={shut} chests_drawn={_chestsDrawn} mimics_awake_drawn={_awakeDrawn} mimic_breaths={_breathing} "
            + $"mimic_eyes={_eyes} chest_moments={_moments} chests_opened={m.ChestsOpened} mimics_sprung={m.MimicsSprung} mimic_bites={m.MimicBites} mimics_known={known}";
    }

    public void UpdateFrame(float delta, float alpha)
    {
        _time += delta;
        _solidCount = _glowCount = 0;
        _chestsDrawn = _awakeDrawn = _breathing = _eyes = _moments = 0;
        var mon = _sim.Monsters;
        if (mon.Chests.Count == 0)
        {
            Flush(_solid, ref _solidBuf, 0);
            Flush(_glow, ref _glowBuf, 0);
            return;
        }
        var u = _sim.Units;
        int me = PlayerControl.LocalPlayer;
        // The moments of the last few seconds, by chest.
        var sprung = new Dictionary<int, float>();
        var bit = new Dictionary<int, float>();
        var shut = new Dictionary<int, float>();
        foreach (var mo in mon.ChestMoments)
        {
            float t = (_sim.Tick - mo.Tick + alpha) / Simulation.TicksPerSecond;
            switch (mo.Kind)
            {
                case ChestMomentKind.Sprung: sprung[mo.Chest] = t; break;
                case ChestMomentKind.Bite: bit[mo.Chest] = t; break;
                case ChestMomentKind.Shut: shut[mo.Chest] = t; break;
            }
            if (t < 1.5f) _moments++;
        }

        foreach (var chest in mon.Chests)
        {
            if (chest.Opened)
            {
                DrawOpened(chest, alpha);
                continue;
            }
            int i = chest.IsMimic ? u.IndexOf(chest.Mimic) : -1;
            bool posing = !chest.IsMimic || (i >= 0 && u.Posing[i] > 0);
            if (posing)
            {
                var (fx, fy, fz) = mon.ChestAt(chest);
                if (!_fog.HasSeen(fx.FloorToInt(), fz.FloorToInt())) continue;
                float x = fx.ToFloat(), z = fz.ToFloat();
                float y = fy + ChunkRenderer.GroundDrop(x, fy, z);
                float yaw = chest.Facing * Mathf.Pi * 0.5f;
                float lid = 0f;
                bool eyes = false, tongue = false;
                float settle = 0f;
                if (chest.IsMimic)
                {
                    // The tell: now and then the lid lifts a hair, as if it breathed, and a tongue tip shows.
                    float period = 7f + chest.Mimic % 5;
                    float ph = Mathf.PosMod(_time + chest.Mimic * 1.37f, period);
                    if (ph < 0.8f)
                    {
                        lid = 0.14f * Mathf.Sin(ph / 0.8f * Mathf.Pi);
                        tongue = ph > 0.2f && ph < 0.6f;
                        _breathing++;
                    }
                    // Found out: ember eyes watch out of the gap.
                    if (chest.Knows(me))
                    {
                        lid = Math.Max(lid, 0.06f);
                        eyes = true;
                        _eyes++;
                    }
                    if (_bodies.TryGetValue(chest.Mimic, out var b)) yaw = b.Yaw;
                    // Just shut its lid: it settles down with a little bounce.
                    if (shut.TryGetValue(chest.Index, out float st) && st < 0.5f) settle = 0.08f * Mathf.Sin(st / 0.5f * Mathf.Pi * 2f) * (1f - st / 0.5f);
                }
                var origin = new Vector3(x, y + Math.Max(0f, settle), z);
                DrawChest(origin, Basis(yaw, 0f, 0f), lid, false, eyes, tongue ? 0.08f : 0f, 0f, chest.Mimic);
                // A glint off the lock now and then, real or not.
                float g = Mathf.PosMod(_time * 0.5f + chest.Index * 0.71f, 4f);
                if (g < 0.25f && _fog.Sees(fx.FloorToInt(), fz.FloorToInt()))
                    AddGlow(origin + Basis(yaw, 0f, 0f) * new Vector3(0.12f, BodyH * 0.8f, D * 0.5f + 0.03f), Vector3.One * (0.06f + 0.1f * Mathf.Sin(g / 0.25f * Mathf.Pi)), Coin, 0.9f);
                _chestsDrawn++;
                continue;
            }
            if (i >= 0 && _fog.Shows(i)) DrawAwake(chest, i, alpha, delta, sprung, bit);
        }
        // Forget the mimics gone.
        if (_bodies.Count > 0 && (_sim.Tick & 63) == 0)
        {
            var gone = new List<int>();
            foreach (var key in _bodies.Keys)
                if (u.IndexOf(key) < 0) gone.Add(key);
            foreach (int key in gone) _bodies.Remove(key);
        }
        Flush(_solid, ref _solidBuf, _solidCount);
        Flush(_glow, ref _glowBuf, _glowCount);
    }

    // A mimic awake: hopping on its legs, the lid gaping and slamming as it bites, the tongue swinging.
    private void DrawAwake(TreasureChest chest, int i, float alpha, float delta, Dictionary<int, float> sprung, Dictionary<int, float> bit)
    {
        var u = _sim.Units;
        var def = _sim.Content.Units[u.Def[i]];
        int id = u.Id[i];
        _bodies.TryGetValue(id, out var body);
        if (!body.Seen) body.Yaw = chest.Facing * Mathf.Pi * 0.5f;
        float px = u.PrevX[i].ToFloat(), pz = u.PrevZ[i].ToFloat(), cx = u.X[i].ToFloat(), cz = u.Z[i].ToFloat();
        float x = Mathf.Lerp(px, cx, alpha), z = Mathf.Lerp(pz, cz, alpha);
        float y = Mathf.Lerp(u.PrevY[i], u.Y[i], alpha) + ChunkRenderer.GroundDrop(x, u.Y[i], z);
        float vx = (cx - px) * Simulation.TicksPerSecond, vz = (cz - pz) * Simulation.TicksPerSecond;
        float speed = Mathf.Sqrt(vx * vx + vz * vz);
        // Facing: its foe, else the way it goes.
        float want = body.Yaw;
        int foe = u.Target[i] != 0 ? u.IndexOf(u.Target[i]) : -1;
        if (foe >= 0)
        {
            float dx = u.X[foe].ToFloat() - x, dz = u.Z[foe].ToFloat() - z;
            if (dx * dx + dz * dz > 1e-4f) want = Mathf.Atan2(dx, dz);
        }
        else if (speed > 0.1f) want = Mathf.Atan2(vx, vz);
        body.Yaw = Mathf.LerpAngle(body.Yaw, want, Math.Min(1f, delta * 10f));
        // Struck, it quivers.
        if (body.Seen && u.Hp[i] < body.Hp) body.QuiverV += 7f;
        body.Hp = u.Hp[i];
        body.QuiverV += (-80f * body.Quiver - 8f * body.QuiverV) * delta;
        body.Quiver += body.QuiverV * delta;
        // It scuttles in hops.
        body.Phase += delta * (speed > 0.1f ? 4f + speed * 3f : 1.4f);
        float hop = speed > 0.1f ? 0.2f * Math.Abs(Mathf.Sin(body.Phase)) : 0f;
        // The lid: breathing open, gaping before a bite, slamming shut as it lands.
        float lid = 0.5f + 0.08f * Mathf.Sin(_time * 3f + id);
        float lunge = 0f;
        if (foe >= 0 && u.Cooldown[i] > 0)
        {
            float since = (def.AttackTicks - u.Cooldown[i] + alpha) / Simulation.TicksPerSecond;
            if (since < 0.1f) { lid = Mathf.Lerp(1.5f, 0.02f, since / 0.1f); lunge = 1f; }
            else if (since < 0.4f) { lid = Mathf.Lerp(0.02f, 0.5f, (since - 0.1f) / 0.3f); lunge = 1f - (since - 0.1f) / 0.3f; }
            else if (u.Cooldown[i] < 5) { float k = 1f - u.Cooldown[i] / 5f; lid = Mathf.Lerp(0.5f, 1.5f, k); lunge = -0.3f * k; }
        }
        float tilt = 0.1f * lunge;
        // Springing: the lid flies open and it leaps at its prey.
        if (sprung.TryGetValue(chest.Index, out float st) && st < SpringSeconds)
        {
            float k = st / SpringSeconds;
            lid = Math.Max(lid, 2.1f * (1f - (1f - k) * (1f - k)) - 0.6f * k * k);
            hop = Math.Max(hop, 0.7f * Mathf.Sin(Mathf.Clamp(k * 1.4f, 0f, 1f) * Mathf.Pi));
            lunge = Math.Max(lunge, 1.2f * Mathf.Sin(k * Mathf.Pi));
            tilt = -0.35f * Mathf.Sin(k * Mathf.Pi);
            Burst(new Vector3(x, y + 0.1f, z), st, id, 8, Dust, 1.4f, 0.12f);
        }
        // The first bite: a chomp, and a spray of red where it closes.
        if (bit.TryGetValue(chest.Index, out float bt) && bt < BiteSeconds)
        {
            lid = Math.Min(lid, 0.02f + 0.9f * Mathf.Clamp((bt - 0.15f) / 0.35f, 0f, 1f));
            lunge = Math.Max(lunge, 0.6f);
            var fwd = new Vector3(Mathf.Sin(body.Yaw), 0f, Mathf.Cos(body.Yaw));
            Burst(new Vector3(x, y + 0.5f, z) + fwd * 0.7f, bt, id + 99, 10, Blood, 1.6f, 0.08f, glow: false);
        }
        var face = new Vector3(Mathf.Sin(body.Yaw), 0f, Mathf.Cos(body.Yaw));
        float squash = 0.06f * body.Quiver;
        var origin = new Vector3(x, y + 0.16f + hop, z) + face * 0.25f * lunge;
        var frame = Basis(body.Yaw, tilt, 0.05f * body.Quiver).Scaled(new Vector3(1f + squash, 1f - squash, 1f + squash));
        DrawChest(origin, frame, lid, true, true, 0.25f + 0.2f * Math.Max(0f, lid - 0.4f), body.Phase, id, legs: true, legLift: hop);
        _last[chest.Index] = (origin - new Vector3(0, 0.16f + hop, 0), body.Yaw);
        body.Seen = true;
        _bodies[id] = body;
        _awakeDrawn++;
        _chestsDrawn++;
    }

    // An opened chest: a real one swung open in a fountain of coins, standing empty a while; a dead mimic flopped on its side,
    // its hoard bursting out of it, sinking away.
    private void DrawOpened(TreasureChest chest, float alpha)
    {
        if (chest.OpenedAt < 0) return;
        float t = (_sim.Tick - chest.OpenedAt + alpha) / Simulation.TicksPerSecond;
        Vector3 at;
        float yaw;
        if (_last.TryGetValue(chest.Index, out var last)) (at, yaw) = last;
        else
        {
            var (fx, fy, fz) = _sim.Monsters.ChestAt(chest);
            at = new Vector3(fx.ToFloat(), fy + ChunkRenderer.GroundDrop(fx.ToFloat(), fy, fz.ToFloat()), fz.ToFloat());
            yaw = chest.Facing * Mathf.Pi * 0.5f;
        }
        if (!_fog.HasSeen((int)at.X, (int)at.Z)) return;
        bool seen = _fog.Sees((int)at.X, (int)at.Z);
        if (!chest.IsMimic)
        {
            if (t > OpenLingerSeconds) return;
            float k = Math.Min(1f, t / OpenSeconds);
            float lid = 1.95f * (1f - (1f - k) * (1f - k) * (1f - k)) + 0.12f * Mathf.Sin(Math.Min(1f, t / 0.9f) * Mathf.Pi * 3f) * (1f - Math.Min(1f, t / 0.9f));
            float sink = t > OpenLingerSeconds - 3f ? (t - (OpenLingerSeconds - 3f)) / 3f * (BodyH + 0.1f) : 0f;
            DrawChest(at - new Vector3(0, sink, 0), Basis(yaw, 0f, 0f), lid, false, false, 0f, 0f, chest.Index, empty: true);
            if (seen)
            {
                Fountain(at + new Vector3(0, BodyH, 0), t, chest.Index, 14, false);
                if (t < 1.2f) AddGlow(at + new Vector3(0, BodyH + 0.3f + 0.4f * t, 0), Vector3.One * (0.5f + 0.4f * t), new Color(1f, 0.85f, 0.4f), 0.45f * (1f - t / 1.2f));
            }
            _chestsDrawn++;
            return;
        }
        if (t > CorpseSeconds) return;
        // Dying: it rears, then flops over on its side, lid hanging open and tongue limp.
        float d = Math.Min(1f, t / DieSeconds);
        float roll = 1.25f * (d * d * (3f - 2f * d)) + 0.1f * Mathf.Sin(Math.Min(1f, t / 1.4f) * Mathf.Pi * 4f) * (1f - Math.Min(1f, t / 1.4f));
        float rear = 0.35f * Mathf.Sin(Math.Min(1f, t / 0.35f) * Mathf.Pi);
        float sinkC = t > CorpseSeconds - 4f ? (t - (CorpseSeconds - 4f)) / 4f * 0.7f : 0f;
        var origin = at + new Vector3(0, rear - sinkC, 0);
        DrawChest(origin, Basis(yaw, -0.2f * rear, roll), 1.1f + 0.6f * d, true, false, 0.5f, 0f, chest.Index + 7, legs: true, legLift: 0f, dead: true);
        if (seen)
        {
            Fountain(at + new Vector3(0, 0.4f, 0), t - 0.3f, chest.Index + 31, 26, true);
            Burst(at + new Vector3(0, 0.2f, 0), t, chest.Index, 10, Dust, 1.2f, 0.14f, glow: false);
        }
        _chestsDrawn++;
    }

    /// <summary>
    /// The chest at <paramref name="origin"/> (its bottom's middle), turned by <paramref name="frame"/>, the lid open
    /// <paramref name="lid"/> radians; with teeth, maw and eyes for a mimic awake; a tongue out <paramref name="tongue"/> blocks.
    /// </summary>
    private void DrawChest(Vector3 origin, Basis frame, float lid, bool teeth, bool eyes, float tongue, float phase, int seed,
        bool legs = false, float legLift = 0f, bool empty = false, bool dead = false)
    {
        // The body: planks, dark at the corners, iron bands round it, a gold lock plate at the front.
        Part(origin, frame, new Vector3(0, BodyH * 0.5f, 0), new Vector3(W, BodyH, D), Wood);
        Part(origin, frame, new Vector3(0, BodyH * 0.5f, D * 0.5f + 0.005f), new Vector3(W * 0.98f, 0.02f, 0.01f), WoodDark); // a plank seam
        foreach (float sx in new[] { -1f, 1f })
        {
            Part(origin, frame, new Vector3(sx * (W * 0.5f - 0.03f), BodyH * 0.5f, 0), new Vector3(0.07f, BodyH + 0.01f, D + 0.02f), Iron);
            Part(origin, frame, new Vector3(sx * W * 0.22f, BodyH * 0.5f, 0), new Vector3(0.05f, BodyH + 0.01f, D + 0.015f), Iron);
        }
        Part(origin, frame, new Vector3(0, 0.03f, 0), new Vector3(W + 0.02f, 0.06f, D + 0.02f), WoodDark); // the foot
        // Inside, seen when the lid is up: the maw of a mimic, the boards of an empty chest.
        if (lid > 0.03f)
            Part(origin, frame, new Vector3(0, BodyH - 0.02f, 0), new Vector3(W - 0.1f, 0.03f, D - 0.1f), teeth ? Maw : empty ? WoodDark : Gold);
        if (teeth)
        {
            // Fangs along the rim, pointing up.
            for (int k = 0; k < 6; k++)
            {
                float tx = -W * 0.38f + k * W * 0.152f;
                float h = 0.09f + 0.03f * ((k + seed) % 2);
                Part(origin, frame, new Vector3(tx, BodyH + h * 0.5f, D * 0.5f - 0.05f), new Vector3(0.06f, h, 0.05f), Tooth);
            }
            Part(origin, frame, new Vector3(-W * 0.44f, BodyH + 0.05f, 0f), new Vector3(0.04f, 0.08f, 0.05f), Tooth);
            Part(origin, frame, new Vector3(W * 0.44f, BodyH + 0.05f, 0f), new Vector3(0.04f, 0.08f, 0.05f), Tooth);
        }
        // Legs: stubby, hopping in turn as it scuttles; splayed and still once dead.
        if (legs)
            for (int k = 0; k < 4; k++)
            {
                float lx = (k % 2 == 0 ? -1f : 1f) * (W * 0.36f), lz = (k < 2 ? 1f : -1f) * (D * 0.3f);
                float swing = dead ? 0.5f : 0.08f * Mathf.Sin(phase * 2f + k * Mathf.Pi * 0.5f);
                float len = 0.2f + legLift * 0.5f;
                Part(origin, frame, new Vector3(lx * (dead ? 1.15f : 1f), -len * 0.5f + 0.02f, lz + swing), new Vector3(0.09f, len, 0.09f), Leg);
                Part(origin, frame, new Vector3(lx * (dead ? 1.15f : 1f), -len + 0.03f, lz + swing + 0.03f), new Vector3(0.11f, 0.05f, 0.14f), Leg);
            }
        // The tongue: from inside the front, swinging and curling out over the rim.
        if (tongue > 0f && (lid > 0.04f || dead))
        {
            int segs = 4;
            var p = new Vector3(0, BodyH - 0.02f, D * 0.2f);
            for (int k = 0; k < segs; k++)
            {
                float a = -0.4f - k * (dead ? 0.55f : 0.35f) + (dead ? 0f : 0.25f * Mathf.Sin(_time * 4.5f + k * 0.9f + seed));
                float sway = dead ? 0f : 0.06f * Mathf.Sin(_time * 3.2f + k + seed);
                var step = new Vector3(sway, Mathf.Sin(a), Mathf.Cos(a)) * (tongue / segs * 1.6f);
                var mid = p + step * 0.5f;
                Part(origin, frame, mid, new Vector3(0.14f - k * 0.015f, 0.05f, step.Length() + 0.03f), Tongue,
                    yaw: Mathf.Atan2(step.X, step.Z), pitch: -Mathf.Atan2(step.Y, new Vector2(step.X, step.Z).Length()));
                p += step;
            }
        }
        // The lid, on its hinge at the back of the top.
        var hinge = new Vector3(0, BodyH, -D * 0.5f);
        var lidFrame = frame * new Basis(Vector3.Right, -lid);
        var lo = origin + frame * hinge;
        Part(lo, lidFrame, new Vector3(0, LidH * 0.4f, D * 0.5f), new Vector3(W + 0.01f, LidH * 0.8f, D + 0.01f), WoodLight);
        Part(lo, lidFrame, new Vector3(0, LidH * 0.95f, D * 0.5f), new Vector3(W - 0.02f, LidH * 0.3f, D * 0.7f), Wood); // the rounded top
        foreach (float sx in new[] { -1f, 1f })
        {
            Part(lo, lidFrame, new Vector3(sx * (W * 0.5f - 0.03f), LidH * 0.55f, D * 0.5f), new Vector3(0.07f, LidH * 1.1f + 0.01f, D + 0.03f), Iron);
            Part(lo, lidFrame, new Vector3(sx * W * 0.22f, LidH * 0.55f, D * 0.5f), new Vector3(0.05f, LidH * 1.1f + 0.01f, D + 0.025f), Iron);
        }
        // The lock plate and hasp on the lid's front edge.
        Part(lo, lidFrame, new Vector3(0, LidH * 0.15f, D + 0.015f), new Vector3(0.16f, 0.17f, 0.03f), Gold);
        Part(lo, lidFrame, new Vector3(0, LidH * 0.02f, D + 0.03f), new Vector3(0.04f, 0.06f, 0.02f), Iron);
        if (teeth)
        {
            // Fangs under the lid's front edge, pointing down, and the maw's roof.
            Part(lo, lidFrame, new Vector3(0, 0.005f, D * 0.5f), new Vector3(W - 0.1f, 0.02f, D - 0.1f), Maw);
            for (int k = 0; k < 6; k++)
            {
                float tx = -W * 0.38f + k * W * 0.152f + W * 0.076f * ((seed & 1) == 0 ? 0.5f : -0.5f);
                float h = 0.08f + 0.03f * ((k + seed + 1) % 2);
                Part(lo, lidFrame, new Vector3(tx, -h * 0.5f, D - 0.05f), new Vector3(0.06f, h, 0.05f), Tooth);
            }
        }
        if (eyes)
        {
            // Eyes inside the lid: yellow when awake and staring, embers watching out of the gap while it poses.
            var c = teeth ? EyeYellow : Ember;
            float blink = Mathf.PosMod(_time + seed * 0.53f, 3.7f) < 0.12f ? 0.2f : 1f;
            foreach (float sx in new[] { -1f, 1f })
            {
                var e = new Vector3(sx * W * 0.2f, -0.02f, D * 0.62f);
                AddGlow(lo + lidFrame * e, new Vector3(0.11f, 0.07f * blink, 0.05f), c, 1f, frame: lidFrame);
                if (teeth) Part(lo, lidFrame, e + new Vector3(0, -0.012f, 0.02f), new Vector3(0.04f, 0.04f * blink, 0.02f), new Color(0.05f, 0.02f, 0.02f));
            }
        }
    }

    // A fountain of coins (and crystal, for a mimic's hoard) out of (at), arcing out and landing in a scatter that glints and fades.
    private void Fountain(Vector3 at, float t, int seed, int n, bool hoard)
    {
        if (t < 0f || t > CoinSeconds + 2f) return;
        for (int k = 0; k < n; k++)
        {
            uint h = Hash(seed, k);
            float delay = (h & 0xFF) / 255f * 0.5f;
            float tt = t - delay;
            if (tt < 0f) continue;
            float a = ((h >> 8) & 0xFFFF) / 65535f * Mathf.Tau;
            float out_ = 0.6f + ((h >> 24) & 0xFF) / 255f * 1.3f;
            float up = 3.2f + ((h >> 4) & 0xF) / 15f * 2f;
            float land = (up + Mathf.Sqrt(up * up + 2f * 9.8f * 0.4f)) / 9.8f;
            float ft = Math.Min(tt, land);
            float hgt = Math.Max(-0.38f, up * ft - 4.9f * ft * ft);
            var p = new Vector3(at.X + Mathf.Cos(a) * out_ * ft, at.Y + hgt, at.Z + Mathf.Sin(a) * out_ * ft);
            bool crystal = hoard && k % 4 == 0;
            float fade = tt > land + 1.5f ? 1f - (tt - land - 1.5f) / 0.5f : 1f;
            if (fade <= 0f) continue;
            float spin = tt * 9f + k;
            var size = crystal ? new Vector3(0.09f, 0.14f, 0.09f) : new Vector3(0.1f, 0.025f + 0.04f * Math.Abs(Mathf.Sin(spin)), 0.1f);
            AddGlow(p, size, crystal ? Crystal : Coin, 0.95f * fade);
        }
    }

    // Bits flung out of (at): dust, splinters, blood.
    private void Burst(Vector3 at, float t, int seed, int n, Color col, float power, float size, bool glow = false)
    {
        if (t < 0f || t > 0.9f) return;
        for (int k = 0; k < n; k++)
        {
            uint h = Hash(seed, k + 200);
            float a = (h & 0xFFFF) / 65535f * Mathf.Tau, out_ = (0.8f + ((h >> 16) & 0xFF) / 255f * 1.6f) * power;
            float up = (1.2f + ((h >> 24) & 0xFF) / 255f * 2.2f) * power;
            float hgt = up * t - 6f * t * t;
            if (hgt < -0.1f) continue;
            var p = new Vector3(at.X + Mathf.Cos(a) * out_ * t, at.Y + hgt, at.Z + Mathf.Sin(a) * out_ * t);
            var s = Vector3.One * size * (1f - t * 0.6f);
            if (glow) AddGlow(p, s, col, 1f - t);
            else Part(p, Godot.Basis.Identity, Vector3.Zero, s, col);
        }
    }

    private static Basis Basis(float yaw, float pitch, float roll) =>
        new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, pitch) * new Basis(Vector3.Back, roll);

    // A box of the chest: at local (centre) in the frame from origin, of the size given, optionally turned within the frame.
    private void Part(Vector3 origin, Basis frame, Vector3 centre, Vector3 size, Color col, float yaw = 0f, float pitch = 0f)
    {
        var b = frame;
        if (yaw != 0f || pitch != 0f) b = b * new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, pitch);
        Add(ref _solidBuf, ref _solidCount, origin + frame * centre, b * Godot.Basis.FromScale(size), col);
    }

    private void AddGlow(Vector3 at, Vector3 size, Color col, float a, Basis? frame = null)
    {
        col.A = a;
        Add(ref _glowBuf, ref _glowCount, at, (frame ?? Godot.Basis.Identity) * Godot.Basis.FromScale(size), col);
    }

    private static void Add(ref float[] buf, ref int count, Vector3 at, Basis basis, Color col)
    {
        float bs = ChunkMesher.BlockSize;
        int need = (count + 1) * FloatsPerInstance;
        if (buf.Length < need) Array.Resize(ref buf, Math.Max(need, buf.Length * 2));
        int o = count * FloatsPerInstance;
        buf[o + 0] = basis.X.X * bs; buf[o + 1] = basis.Y.X * bs; buf[o + 2] = basis.Z.X * bs; buf[o + 3] = at.X * bs;
        buf[o + 4] = basis.X.Y * bs; buf[o + 5] = basis.Y.Y * bs; buf[o + 6] = basis.Z.Y * bs; buf[o + 7] = at.Y * bs;
        buf[o + 8] = basis.X.Z * bs; buf[o + 9] = basis.Y.Z * bs; buf[o + 10] = basis.Z.Z * bs; buf[o + 11] = at.Z * bs;
        buf[o + 12] = col.R; buf[o + 13] = col.G; buf[o + 14] = col.B; buf[o + 15] = col.A;
        count++;
    }

    private static void Flush(MultiMesh mm, ref float[] buf, int count)
    {
        if (mm.InstanceCount < count || mm.InstanceCount > Math.Max(64, count * 4))
            mm.InstanceCount = Math.Max(64, count * 2);
        if (buf.Length != mm.InstanceCount * FloatsPerInstance) Array.Resize(ref buf, mm.InstanceCount * FloatsPerInstance);
        mm.VisibleInstanceCount = count;
        if (count > 0) mm.Buffer = buf;
    }

    private static uint Hash(int a, int b)
    {
        uint h = (uint)a * 0x9E3779B1u ^ (uint)b * 0x85EBCA77u;
        h ^= h >> 15;
        h *= 0xC2B2AE3Du;
        return h ^ (h >> 13);
    }
}
