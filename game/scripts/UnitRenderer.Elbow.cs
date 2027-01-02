using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// Elbow room (look only). The rules keep every unit, a man or a horse or a giant, the same short way from the next, so
/// those in a fight would be drawn standing inside one another. Near the camera each is drawn a little off its place
/// instead, by as much as its body and those about it need (<see cref="DetailedUnits.BodyOf"/>): men shoulder to
/// shoulder, foes a weapon's length apart, a horse's length clear of the next one. They shove each other by their
/// weight, stay on the ground they stand on, and keep within reach of whoever they fight. One that has to make room
/// does it on its feet: it takes a step or two (<see cref="DetailedUnits.Motion.Way"/>) and then stands, rather than
/// drifting. Nothing of it reaches the rules; a click, a health bar, a shot and a wound go by where a unit is drawn
/// (<see cref="ShiftOf"/>).
/// </summary>
public partial class UnitRenderer
{
    /// <summary>--elbows=off: units drawn just where the rules have them, in and through each other.</summary>
    public static bool Elbows { get; set; } = true;

    /// <summary>How far one is drawn from its place (blocks) and how fast that changes, where that should come to, and whether it is stepping there.</summary>
    private struct Shove
    {
        public float X, Z, VX, VZ, ToX, ToZ;
        public long Tick;
        public int Frame;
        public bool Stepping;
    }

    /// <summary>One near the camera, as it takes up room this tick (blocks): where the rules have it, how far off it is pushed, the way it faces, its body, how easily it is moved (0 not at all) and how far at most, and how many stand close by.</summary>
    private struct Standing
    {
        public int I, Id, Owner, Level, Foe, Near;
        public float X, Z, OX, OZ, FaceX, FaceZ, Front, Rear, Half, Most, Give, Limit;
        public bool Person, Fights;
    }

    private static Shove[] _shoveById = new Shove[1024];
    private Standing[] _standing = new Standing[256];
    private int _standingCount;
    private int[] _byX = new int[256];
    private float[] _leftX = new float[256];
    private readonly List<(int A, int B, float Apart, float Reach)> _crowding = new();
    private long _shovedTick = -1;
    private int _elbowed, _elbowedMost, _stepsAside, _footwork;
    private double _overlap, _overlapDrawn;

    /// <summary>Blocks: metres of a body's size are turned to these.</summary>
    private const float PerMetre = 1f / ChunkMesher.BlockSize;
    /// <summary>How far from the camera (metres) bodies make room for each other, and over how much of that it fades out.</summary>
    private const float ElbowDistance = 46f, ElbowFade = 8f;
    /// <summary>
    /// How much more than their bodies take (blocks) is kept between friends marching or standing, friends with their
    /// weapons up, foes on foot, and foes where a beast is one of the two.
    /// </summary>
    private const float FriendGap = -0.04f, FightGap = 0.3f, FoeGap = 0.6f, BeastGap = 0.25f;
    /// <summary>How far past touching (blocks) one may be pushed from the foe it strikes: no further than its weapon goes.</summary>
    private const float FightReach = 0.95f;
    /// <summary>How much further apart (blocks) than they need to be two may stand and still be looked at: others may shove them together.</summary>
    private const float Slack = 0.3f;
    private const int ElbowRounds = 6;
    /// <summary>How often two fighting each other step round one another (ticks), and how far at most (radians).</summary>
    private const uint CircleTicks = 44;
    private const float CircleFar = 1.25f;

    /// <summary>For <c>print</c>: units drawn off their place to make room now and the most at once, steps taken to do it, how often one was drawn going sideways or backwards, and how deep the bodies near the camera have stood in each other by the rules and as drawn (blocks, every pair and tick together).</summary>
    public string DescribeElbows() => string.Create(System.Globalization.CultureInfo.InvariantCulture,
        $"elbowed={_elbowed} most_elbowed={_elbowedMost} steps_aside={_stepsAside} footwork={_footwork} bodies_overlap={_overlap:0.0} drawn_overlap={_overlapDrawn:0.0}");

    private static Vector3 ElbowOf(int id) => id < _shoveById.Length ? new Vector3(_shoveById[id].X, 0f, _shoveById[id].Z) : Vector3.Zero;

    /// <summary>How fast one is stepping out of the way (blocks a second).</summary>
    private static Vector2 ElbowPace(int id) => id < _shoveById.Length ? new Vector2(_shoveById[id].VX, _shoveById[id].VZ) : Vector2.Zero;

    private Vector2[] _wayById = new Vector2[1024];

    /// <summary>
    /// Which way unit <paramref name="id"/>'s feet go under it, going that way over the ground (blocks a second) and drawn
    /// facing <paramref name="yaw"/>: radians from straight ahead towards its +x side. It comes round smoothly and stays
    /// as it was while it stands.
    /// </summary>
    private float WayOf(int id, Vector2 going, float yaw, float delta)
    {
        if (id >= _wayById.Length) Array.Resize(ref _wayById, Math.Max(id + 1, _wayById.Length * 2));
        ref var way = ref _wayById[id];
        if (going.LengthSquared() > 0.02f)
        {
            float s = MathF.Sin(yaw), c = MathF.Cos(yaw);
            var to = new Vector2(going.X * c - going.Y * s, going.X * s + going.Y * c).Normalized();
            way = way == Vector2.Zero ? to : way.Lerp(to, 1f - MathF.Exp(-delta * 14f));
        }
        return way == Vector2.Zero ? 0f : MathF.Atan2(way.X, way.Y);
    }

    /// <summary>Works out, once a tick, how far off its place each unit near the camera has to stand, and moves each that way.</summary>
    private void FindElbowRoom(Vector3 eye, bool near, float delta)
    {
        if (!Elbows || !near)
        {
            if (_elbowed > 0) Array.Clear(_shoveById);
            (_elbowed, _shovedTick) = (0, -1);
            return;
        }
        if (_sim.Tick != _shovedTick)
        {
            _shovedTick = _sim.Tick;
            GatherStanding(eye);
            FindCrowding();
            Circle();
            MakeRoom();
        }
        _elbowed = 0;
        for (int k = 0; k < _standingCount; k++)
        {
            ref var s = ref _shoveById[_standing[k].Id];
            StepAside(ref s, _sim.Units, _standing[k].I, delta);
            if (s.X * s.X + s.Z * s.Z > 0.0025f) _elbowed++;
        }
        _elbowedMost = Math.Max(_elbowedMost, _elbowed);
    }

    /// <summary>One making room: it stands until it is a good way from where it should be, then steps there and stands again. On the move it just bears that way.</summary>
    private void StepAside(ref Shove s, UnitStore u, int i, float delta)
    {
        if (i >= u.Count || delta <= 0f) return;
        bool walking = u.X[i] != u.PrevX[i] || u.Z[i] != u.PrevZ[i];
        float dx = s.ToX - s.X, dz = s.ToZ - s.Z, far = MathF.Sqrt(dx * dx + dz * dz);
        if (!s.Stepping && (walking ? far > 0.02f : far > 0.13f && !MidBlow(u, i)))
        {
            s.Stepping = true;
            if (!walking) _stepsAside++;
        }
        if (!s.Stepping)
        {
            (s.VX, s.VZ) = (0f, 0f);
            return;
        }
        // A spring, no faster than a quick step; an engine is shoved over slowly.
        const float omega = 7f;
        float most = _sim.Content.Units[u.Def[i]].Machine ? 0.9f : 2.6f;
        for (float left = Math.Min(delta, 0.25f); left > 0f; left -= 0.02f)
        {
            float dt = Math.Min(left, 0.02f);
            s.VX += (omega * omega * (s.ToX - s.X) - 2f * omega * s.VX) * dt;
            s.VZ += (omega * omega * (s.ToZ - s.Z) - 2f * omega * s.VZ) * dt;
            float v = MathF.Sqrt(s.VX * s.VX + s.VZ * s.VZ);
            if (v > most) (s.VX, s.VZ) = (s.VX * most / v, s.VZ * most / v);
            (s.X, s.Z) = (s.X + s.VX * dt, s.Z + s.VZ * dt);
        }
        if (far < 0.025f && s.VX * s.VX + s.VZ * s.VZ < 0.01f) (s.Stepping, s.VX, s.VZ) = (false, 0f, 0f);
    }

    /// <summary>Whether its blow is just about to land or has just landed: nobody picks that moment to step aside.</summary>
    private bool MidBlow(UnitStore u, int i)
    {
        int left = u.Cooldown[i], beat = _sim.Content.Units[u.Def[i]].AttackTicks;
        return u.Target[i] != 0 && left > 0 && (left < 7 || left > beat - 5);
    }

    /// <summary>
    /// Two on foot with eyes for nobody but each other do not stand rooted: every couple of seconds they step round one
    /// another, a good way with room about them and hardly at all in the press.
    /// </summary>
    private void Circle()
    {
        foreach (var (ka, kb, _, reach) in _crowding)
        {
            ref var a = ref _standing[ka];
            ref var b = ref _standing[kb];
            if (reach == 0f || a.Foe != b.Id || b.Foe != a.Id || !a.Person || !b.Person || a.Give <= 0f || b.Give <= 0f) continue;
            uint seed = (uint)Math.Min(a.Id, b.Id) * 2654435761u ^ (uint)Math.Max(a.Id, b.Id) * 40503u;
            // A few steps one way round and a few back, no two quite the same.
            uint beat = (uint)((_sim.Tick + seed % 997u) / CircleTicks), step = beat % 6u;
            float round = (step < 3u ? step : 6u - step) / 1.5f - 1f + 0.5f * (Chance(seed + beat * 7919u) - 0.5f);
            float turn = CircleFar * round / (1f + 0.8f * (a.Near + b.Near - 2));
            float mx = 0.5f * (a.X + b.X), mz = 0.5f * (a.Z + b.Z), dx = b.X - mx, dz = b.Z - mz, s = MathF.Sin(turn), c = MathF.Cos(turn);
            (float rx, float rz) = (dx * c + dz * s, dz * c - dx * s);
            (a.OX, a.OZ, b.OX, b.OZ) = (mx - rx - a.X, mz - rz - a.Z, mx + rx - b.X, mz + rz - b.Z);
        }

        static float Chance(uint h)
        {
            h ^= h >> 16; h *= 0x7FEB352Du; h ^= h >> 15; h *= 0x846CA68Bu; h ^= h >> 16;
            return (h & 0xFFFF) / 65536f;
        }
    }

    private void GatherStanding(Vector3 eye)
    {
        var u = _sim.Units;
        var defs = _sim.Content.Units;
        _standingCount = 0;
        for (int i = 0; i < u.Count; i++)
        {
            var def = defs[u.Def[i]];
            int id = u.Id[i];
            if (id >= _shoveById.Length) Array.Resize(ref _shoveById, Math.Max(id + 1, _shoveById.Length * 2));
            float x = u.X[i].ToFloat(), z = u.Z[i].ToFloat();
            float ex = x * ChunkMesher.BlockSize - eye.X, ey = u.Y[i] * ChunkMesher.BlockSize - eye.Y, ez = z * ChunkMesher.BlockSize - eye.Z;
            float away = ex * ex + ey * ey + ez * ez;
            ref var s = ref _shoveById[id];
            if (away > ElbowDistance * ElbowDistance || !_fog.Shows(i) || def.IsBoat || def.Ooze != null || def.Mimic != null || def.Lair?.Kraken != null || u.Aboard[i] != 0 || u.Engulfed[i] != 0
                || u.Delving[i] || u.Burrowed[i] || _sim.Combat.Aloft(i) || u.Posing[i] > 0)
            {
                s = default;
                continue;
            }
            var body = _detail.BodyOf(_modelByOwnerDef[LookOwner(i) & 7][LookDef(i)]);
            float yaw = id < _yawById.Length ? _yawById[id] : 0f;
            // Out of sight a while, or just come: it is where it has to be from the first.
            bool fresh = s.Tick < _sim.Tick - 8;
            if (fresh) s = default;
            var st = new Standing
            {
                I = i, Id = id, Owner = u.Owner[i], Level = u.Y[i], X = x, Z = z, OX = s.ToX * 0.94f, OZ = s.ToZ * 0.94f,
                FaceX = MathF.Sin(yaw), FaceZ = MathF.Cos(yaw), Front = body.Front * PerMetre, Rear = body.Rear * PerMetre, Half = body.Half * PerMetre, Most = body.Most * PerMetre,
                Person = body.Front == body.Rear, Foe = u.Target[i], Fights = u.Target[i] != 0 && u.Cooldown[i] > 0,
            };
            s.Tick = _sim.Tick;
            s.Frame = fresh ? _frame : s.Frame;
            // A siege tower (its bridge lies on the wall), and a boss or a colossus (its rings on the ground say where its blows land), stands where it is, and men make way for it.
            bool rooted = def.SiegeTower || def.Boss != null;
            bool held = rooted || u.Stunned[i] > 0 || u.Asleep[i] > 0 || u.Petrified[i] > 0 || u.Frozen[i] > 0 || u.Webbed[i] > 0 || u.Entangled[i] > 0 || u.Staggered[i] > 0
                || u.Molting[i] > 0 || u.Clutched[i] != 0 || u.Plunge[i] > 0 || _climbs.ContainsKey(id) || Lagging.ContainsKey(id) || FieldRenderer.ShiftOf(id) != Vector3.Zero || _sim.Economy.WallUnder(i) != null;
            float size = MathF.Max(0.2f, st.Half * (st.Front - st.Rear + 2f * st.Half));
            st.Give = held ? 0f : Math.Min(1.5f, 0.3f / size);
            st.Limit = (u.Job[i] != UnitJob.None && u.X[i] == u.PrevX[i] && u.Z[i] == u.PrevZ[i] ? 0.35f : st.Person ? 1.25f : 1.35f)
                * Math.Clamp((ElbowDistance - MathF.Sqrt(away)) / ElbowFade, 0f, 1f);
            if (rooted) (st.OX, st.OZ) = (0f, 0f);
            else if (held) (st.OX, st.OZ, st.Limit) = (s.ToX, s.ToZ, 1.5f); // it stays where it was caught
            if (_standingCount == _standing.Length) Array.Resize(ref _standing, _standing.Length * 2);
            _standing[_standingCount++] = st;
        }
    }

    /// <summary>Who stands near enough to whom to be in the way, swept along x.</summary>
    private void FindCrowding()
    {
        _crowding.Clear();
        int n = _standingCount;
        if (_byX.Length < n) (_byX, _leftX) = (new int[_standing.Length], new float[_standing.Length]);
        for (int k = 0; k < n; k++) (_byX[k], _leftX[k]) = (k, _standing[k].X + _standing[k].OX - _standing[k].Most - 0.5f * (Slack + FightReach));
        Array.Sort(_leftX, _byX, 0, n);
        for (int p = 0; p < n; p++)
        {
            ref var a = ref _standing[_byX[p]];
            float right = a.X + a.OX + a.Most + 0.5f * (Slack + FightReach);
            for (int q = p + 1; q < n && _leftX[q] < right; q++)
            {
                ref var b = ref _standing[_byX[q]];
                float dx = b.X + b.OX - a.X - a.OX, dz = b.Z + b.OZ - a.Z - a.OZ, near = a.Most + b.Most + Slack, d2 = dx * dx + dz * dz;
                if (d2 > (near + FightReach) * (near + FightReach) || Math.Abs(a.Level - b.Level) > 2 || a.Give + b.Give <= 0f) continue;
                bool striking = (a.Foe == b.Id && InClose(a.I)) || (b.Foe == a.Id && InClose(b.I));
                bool foes = striking || a.Owner != b.Owner && _sim.Truces.Hostile(a.Owner, b.Owner);
                float gap = foes ? a.Person && b.Person ? FoeGap : BeastGap : a.Person && b.Person && a.Fights && b.Fights ? FightGap : FriendGap;
                if (!striking && d2 > (near + gap) * (near + gap)) continue;
                float apart = a.Half + b.Half + gap;
                a.Near++;
                b.Near++;
                _crowding.Add((_byX[p], _byX[q], apart, striking ? a.Half + b.Half + FightReach : 0f));
            }
        }
    }

    /// <summary>Whether unit i fights in close and stands at the one it strikes.</summary>
    private bool InClose(int i)
    {
        var u = _sim.Units;
        var def = _sim.Content.Units[u.Def[i]];
        if (def.IsRanged || u.IndexOf(u.Target[i]) is not (int t and >= 0)) return false;
        float dx = (u.X[t] - u.X[i]).ToFloat(), dz = (u.Z[t] - u.Z[i]).ToFloat(), reach = def.Range.ToFloat() + 0.3f;
        return dx * dx + dz * dz < reach * reach;
    }

    /// <summary>Pushes those in each other's way apart, a few rounds of every pair in turn, each keeping to its ground.</summary>
    private void MakeRoom()
    {
        _overlap += Overlap();
        for (int round = 0; round < ElbowRounds; round++)
        {
            foreach (var (ka, kb, apart, reach) in _crowding)
            {
                ref var a = ref _standing[ka];
                ref var b = ref _standing[kb];
                // Most are clear of each other: two men, as far apart as their middles, are seen to be at a glance.
                if (reach == 0f && a.Person && b.Person)
                {
                    float dx = b.X + b.OX - a.X - a.OX, dz = b.Z + b.OZ - a.Z - a.OZ;
                    if (dx * dx + dz * dz >= apart * apart) continue;
                }
                float far = Between(in a, in b, out float nx, out float nz);
                float by = far < apart ? apart - far : reach > apart && far > reach ? 0.35f * (reach - far) : 0f;
                if (by == 0f) continue;
                by *= 0.7f / (a.Give + b.Give);
                (a.OX, a.OZ) = (a.OX - nx * by * a.Give, a.OZ - nz * by * a.Give);
                (b.OX, b.OZ) = (b.OX + nx * by * b.Give, b.OZ + nz * by * b.Give);
            }
            if (round is not (2 or ElbowRounds - 1)) continue;
            for (int k = 0; k < _standingCount; k++) KeepToGround(ref _standing[k]);
        }
        _overlapDrawn += Overlap();
        for (int k = 0; k < _standingCount; k++)
        {
            ref var st = ref _standing[k];
            ref var s = ref _shoveById[st.Id];
            (s.ToX, s.ToZ) = (st.OX, st.OZ);
            if (s.Frame == _frame) (s.X, s.Z, s.VX, s.VZ) = (s.ToX, s.ToZ, 0f, 0f);
        }

        float Overlap()
        {
            float deep = 0f;
            foreach (var (ka, kb, _, _) in _crowding) deep += Math.Max(0f, _standing[ka].Half + _standing[kb].Half - Between(in _standing[ka], in _standing[kb], out _, out _));
            return deep;
        }
    }

    /// <summary>How far apart the lines along two bodies are (blocks), and the way from the first to the second where they are nearest.</summary>
    private static float Between(in Standing a, in Standing b, out float nx, out float nz)
    {
        float ax = a.X + a.OX, az = a.Z + a.OZ, bx = b.X + b.OX, bz = b.Z + b.OZ;
        float la = a.Front - a.Rear, lb = b.Front - b.Rear;
        // From each rear end, along its line.
        float ox = bx + b.FaceX * b.Rear - ax - a.FaceX * a.Rear, oz = bz + b.FaceZ * b.Rear - az - a.FaceZ * a.Rear;
        float along = a.FaceX * b.FaceX + a.FaceZ * b.FaceZ, da = a.FaceX * ox + a.FaceZ * oz, db = b.FaceX * ox + b.FaceZ * oz;
        float cross = 1f - along * along;
        float s = la <= 0f ? 0f : cross > 1e-4f ? Math.Clamp((da - along * db) / cross, 0f, la) : 0.5f * la;
        float t = lb <= 0f ? 0f : Math.Clamp(along * s - db, 0f, lb);
        if (la > 0f) s = Math.Clamp(along * t + da, 0f, la);
        nx = ox + b.FaceX * t - a.FaceX * s;
        nz = oz + b.FaceZ * t - a.FaceZ * s;
        float far = MathF.Sqrt(nx * nx + nz * nz);
        if (far > 0.05f)
        {
            (nx, nz) = (nx / far, nz / far);
            return far;
        }
        // One through the other: apart by their middles, or any way at all.
        (nx, nz) = (bx - ax, bz - az);
        float mid = MathF.Sqrt(nx * nx + nz * nz);
        if (mid > 0.05f) (nx, nz) = (nx / mid, nz / mid);
        else
        {
            float turn = (a.Id * 7 + b.Id * 13) % 63 * 0.1f;
            (nx, nz) = (MathF.Sin(turn), MathF.Cos(turn));
        }
        return 0f;
    }

    /// <summary>No further off than it may be, and not into a wall, up or down a step or off an edge.</summary>
    private void KeepToGround(ref Standing s)
    {
        float far = MathF.Sqrt(s.OX * s.OX + s.OZ * s.OZ);
        if (far > s.Limit) (s.OX, s.OZ) = (s.OX * s.Limit / far, s.OZ * s.Limit / far);
        if (far < 1e-4f || Level(s.X + s.OX, s.Z + s.OZ, in s)) return;
        // Along one side of it, if not both.
        int hx = Mathf.FloorToInt(s.X), hz = Mathf.FloorToInt(s.Z);
        float kx = Math.Clamp(s.X + s.OX, hx + 0.05f, hx + 0.95f) - s.X, kz = Math.Clamp(s.Z + s.OZ, hz + 0.05f, hz + 0.95f) - s.Z;
        if (Level(s.X + kx, s.Z + s.OZ, in s)) s.OX = kx;
        else if (Level(s.X + s.OX, s.Z + kz, in s)) s.OZ = kz;
        else (s.OX, s.OZ) = (kx, kz);
    }

    /// <summary>Whether there is ground to stand on as high as its own at (x, z), and halfway there.</summary>
    private bool Level(float x, float z, in Standing s)
    {
        int hx = Mathf.FloorToInt(s.X), hz = Mathf.FloorToInt(s.Z), cx = Mathf.FloorToInt(x), cz = Mathf.FloorToInt(z);
        return Stand(cx, cz, s.Level) && (Math.Abs(cx - hx) + Math.Abs(cz - hz) < 2 || Stand(Mathf.FloorToInt((x + s.X) / 2f), Mathf.FloorToInt((z + s.Z) / 2f), s.Level));

        bool Stand(int tx, int tz, int level) =>
            tx == hx && tz == hz || _sim.World.InBounds(tx, level, tz) && Walk.CanStand(_sim.World, tx, level, tz);
    }
}
