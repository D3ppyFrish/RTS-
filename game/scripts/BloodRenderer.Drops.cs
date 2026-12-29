using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// Blood in the air: what drips and spurts from open wounds. Each drop leaves the wound itself, where it is on the body as
/// it stands that moment (<see cref="UnitRenderer.TryWound"/>), goes on with the speed its owner had, falls, and leaves a
/// spot on the ground that dries away. A bad wound spurts now and then, in time with a heart, and so does the neck of one
/// whose head was struck off, until it runs dry. A look only, on the match's clock: the blood the rules know of
/// (<c>BloodSystem</c>) are the stains.
/// </summary>
public partial class BloodRenderer
{
    private const int MostDrops = 700, MostSpots = 500;
    private const float Gravity = 9.8f, SpotSeconds = 9f;
    /// <summary>Drops a second from a wound that bleeds.</summary>
    private const float DripsASecond = 5f;
    /// <summary>Seconds between a bad wound's spurts, how long one lasts, and drops a second in it.</summary>
    private const float SpurtEvery = 1.7f, SpurtSeconds = 0.22f, SpurtDrops = 42f;
    /// <summary>How long a neck goes on spurting, and how far apart its beats are.</summary>
    private const float NeckSeconds = 2.6f, NeckBeat = 0.42f;

    private struct Falling
    {
        public Vector3 At, Speed;
        public float Size, Age;
        /// <summary>The level of the ground its owner stands on (blocks), and whether that is under water.</summary>
        public int Level;
        public bool Wet;
    }

    private readonly List<Falling> _falling = new();
    private readonly List<(Vector3 At, float Size, float Turn, float Age)> _spots = new();
    private MultiMesh _spotMesh = null!;
    private float[] _spotBuffer = Array.Empty<float>();
    private float[] _dripDue = new float[256];
    private double _clock = double.MinValue;
    private Random _chance = new(7);
    private long _dropsFallen, _spurts, _necks;
    private int _mostDrops, _lastNeck;

    /// <summary>For scripted tests: drops in the air now and the most there have been, all that have fallen, spurts of bad wounds, necks that spurted, and spots on the ground.</summary>
    public string DescribeDrops() => $"blood_drops={_falling.Count} most_blood_drops={_mostDrops} blood_fallen={_dropsFallen} blood_spurts={_spurts} necks_spurting={_necks} blood_spots={_spots.Count}";

    /// <summary>Necks that have spurted so far, and spurts of bad wounds (see <c>untilwound</c> in <c>InputScript.cs</c>).</summary>
    public long NecksSpurting => _necks;
    public long Spurts => _spurts;

    private float Any(float from, float to) => from + (to - from) * _chance.NextSingle();

    private void StepDrops(float alpha, UnitRenderer units, Vector3 eye)
    {
        double now = (_sim.Tick - 1 + (double)alpha) / Simulation.TicksPerSecond;
        if (now < _clock) { _falling.Clear(); _spots.Clear(); } // a replay rewound
        float dt = (float)Math.Clamp(now - _clock, 0.0, 0.1);
        _clock = now;
        if (dt > 0f)
        {
            Fall(dt);
            Drip(alpha, dt, (float)(now % 1000.0), units, eye);
            foreach (var (id, at, way, since) in units.Stumps)
            {
                if (since > NeckSeconds) continue;
                if (id != _lastNeck && since < 0.5f) (_lastNeck, _necks) = (id, _necks + 1);
                // In time with its last heartbeats, each weaker than the one before.
                float left = 1f - since / NeckSeconds, beat = since % NeckBeat / NeckBeat;
                float due = (beat < 0.45f ? 110f : 22f) * left * dt;
                for (int n = (int)(due + _chance.NextSingle()); n > 0; n--)
                    Drop(at, way * Any(0.8f, 1.9f) * (0.35f + 0.65f * left) * (1f - 0.5f * beat) + new Vector3(Any(-0.32f, 0.32f), Any(0f, 0.3f), Any(-0.32f, 0.32f)), Any(0.012f, 0.026f), LevelUnder(at), false);
            }
        }
        _mostDrops = Math.Max(_mostDrops, _falling.Count);
        DrawDrops(eye);
    }

    private int LevelUnder(Vector3 at)
    {
        float bs = ChunkMesher.BlockSize;
        int x = Math.Clamp(Mathf.FloorToInt(at.X / bs), 0, _sim.World.SizeX - 1), z = Math.Clamp(Mathf.FloorToInt(at.Z / bs), 0, _sim.World.SizeZ - 1);
        return _sim.World.SurfaceHeight(x, z) + 1;
    }

    private void Drop(Vector3 at, Vector3 speed, float size, int level, bool wet)
    {
        if (_falling.Count >= MostDrops) return;
        _falling.Add(new Falling { At = at, Speed = speed, Size = size, Level = level, Wet = wet });
    }

    /// <summary>What drips and spurts from everyone in sight who bleeds, <paramref name="dt"/> seconds on.</summary>
    private void Drip(float alpha, float dt, float clock, UnitRenderer units, Vector3 eye)
    {
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Bleeding[i] == 0 || !_fog.Shows(i)) continue;
            int id = u.Id[i];
            if (id >= _dripDue.Length) Array.Resize(ref _dripDue, Math.Max(id + 1, _dripDue.Length * 2));
            float x = Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), alpha);
            float z = Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), alpha);
            if (eye.DistanceSquaredTo(new Vector3(x * bs, u.Y[i] * bs, z * bs)) > 70f * 70f) continue;
            float y = SpellRenderer.Carried(x, z, u.Y[i], Mathf.Lerp(u.PrevY[i], u.Y[i], alpha) + ChunkRenderer.GroundDrop(x, u.Y[i], z));
            var shift = UnitRenderer.ShiftAt(_sim, i); // on a ladder, or falling (UnitRenderer.Climbs.cs)
            (x, y, z) = (x + shift.X, y + shift.Y, z + shift.Z);
            var going = new Vector3((u.X[i] - u.PrevX[i]).ToFloat(), 0f, (u.Z[i] - u.PrevZ[i]).ToFloat()) * (bs * Simulation.TicksPerSecond * 0.6f);
            int max = Math.Max(1, _sim.MaxHpOf(i));
            _dripDue[id] += dt;
            for (int p = 0; p < Body.Parts; p++)
            {
                var part = (BodyPart)p;
                if (!u.IsBleeding(i, part)) continue;
                if (!units.TryWound(id, part, out var from))
                    from = new Vector3(x, y + (part == BodyPart.Head ? 1.6f : part == BodyPart.Legs ? 0.55f : 1.1f), z) * bs;
                bool wet = units.WadesDeep(id);
                float due = DripsASecond * dt;
                // A bad one spurts, on a beat of its owner's own.
                float beat = (clock + id * 0.37f + p * 0.61f) % SpurtEvery;
                bool bad = u.Wound(i, part) * 5 > max;
                if (bad && beat < SpurtSeconds)
                {
                    if (beat < dt) _spurts++;
                    due += SpurtDrops * dt;
                }
                for (int n = (int)(due + _chance.NextSingle()); n > 0; n--)
                {
                    bool spurt = bad && beat < SpurtSeconds;
                    float a = spurt ? id * 2.4f + p + Any(-0.35f, 0.35f) : Any(0f, Mathf.Tau), out_ = spurt ? Any(0.5f, 1.1f) * (1f - beat / SpurtSeconds * 0.5f) : Any(0f, 0.12f);
                    var side = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    Drop(from + side * 0.03f, going + side * out_ + Vector3.Up * (spurt ? Any(0.5f, 1.0f) : 0f), Any(0.010f, 0.021f), u.Y[i], wet);
                }
            }
        }
    }

    /// <summary>Moves every drop on; one that reaches the ground leaves a spot there.</summary>
    private void Fall(float dt)
    {
        float bs = ChunkMesher.BlockSize;
        for (int k = _falling.Count - 1; k >= 0; k--)
        {
            var d = _falling[k];
            d.Speed.Y -= Gravity * dt;
            d.At += d.Speed * dt;
            d.Age += dt;
            float ground = (d.Level + ChunkRenderer.GroundDrop(d.At.X / bs, d.Level, d.At.Z / bs)) * bs + 0.012f;
            if (d.At.Y > ground && d.Age < 4f)
            {
                _falling[k] = d;
                continue;
            }
            _dropsFallen++;
            if (!d.Wet)
            {
                if (_spots.Count >= MostSpots) _spots.RemoveAt(0);
                _spots.Add((new Vector3(d.At.X, ground, d.At.Z), d.Size * Any(2.6f, 5f), Any(0f, Mathf.Tau), 0f));
            }
            _falling[k] = _falling[^1];
            _falling.RemoveAt(_falling.Count - 1);
        }
        for (int k = _spots.Count - 1; k >= 0; k--)
        {
            var s = _spots[k];
            s.Age += dt;
            if (s.Age < SpotSeconds) _spots[k] = s; else _spots.RemoveAt(k);
        }
    }

    private void DrawDrops(Vector3 eye)
    {
        _dropCount = 0;
        Reserve(ref _dropBuffer, _drops, _falling.Count);
        foreach (var d in _falling)
        {
            // Drawn out along the way it goes, the faster the longer; and never too small to be seen from high up.
            float speed = d.Speed.Length(), size = d.Size * Math.Clamp(d.At.DistanceTo(eye) / 9f, 1f, 2.4f);
            var along = speed > 0.05f ? d.Speed / speed : Vector3.Down;
            var across = Math.Abs(along.Y) > 0.95f ? along.Cross(Vector3.Right).Normalized() : along.Cross(Vector3.Up).Normalized();
            var other = across.Cross(along);
            Write(_dropBuffer, _dropCount++, across * size, along * (size * (1.2f + 0.9f * speed)), other * size, d.At, Drops);
        }
        RenderingServer.MultimeshSetBuffer(_drops.GetRid(), _dropBuffer);
        _drops.VisibleInstanceCount = _dropCount;
        int spots = 0;
        Reserve(ref _spotBuffer, _spotMesh, _spots.Count);
        foreach (var s in _spots)
        {
            float size = s.Size * Math.Min(1f, 0.55f + s.Age * 5f), c = Mathf.Cos(s.Turn) * size, n = Mathf.Sin(s.Turn) * size;
            var color = Fresh.Lerp(Dried, Math.Min(1f, s.Age / 4f));
            color.A = 0.9f * (1f - Mathf.SmoothStep(SpotSeconds * 0.55f, SpotSeconds, s.Age));
            // The splat faces +Z as it is made: laid flat, facing up.
            Write(_spotBuffer, spots++, new Vector3(c, 0f, n), new Vector3(n, 0f, -c), Vector3.Up * size, s.At, color);
        }
        RenderingServer.MultimeshSetBuffer(_spotMesh.GetRid(), _spotBuffer);
        _spotMesh.VisibleInstanceCount = spots;
    }

    /// <summary>A drop: a long six-sided gem, 1 across and 1 long either way, thick in front (+Y) and drawn out behind.</summary>
    private static ArrayMesh Tear()
    {
        const int Sides = 5;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetColor(Colors.White);
        Vector3 Rim(int k) => new(Mathf.Cos(k * Mathf.Tau / Sides) * 0.5f, 0.12f, Mathf.Sin(k * Mathf.Tau / Sides) * 0.5f);
        void Face(Vector3 a, Vector3 b, Vector3 c)
        {
            st.SetNormal((b - a).Cross(c - a).Normalized() * ((b - a).Cross(c - a).Dot(a + b + c) < 0f ? -1f : 1f));
            st.AddVertex(a);
            st.AddVertex(b);
            st.AddVertex(c);
        }
        for (int k = 0; k < Sides; k++)
        {
            Face(Rim(k), Rim(k + 1), new Vector3(0f, 0.55f, 0f));
            Face(Rim(k + 1), Rim(k), new Vector3(0f, -1.1f, 0f));
        }
        return st.Commit();
    }
}
