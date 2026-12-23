using System;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// Draws the burrowers under the ground (see <c>MonsterSystem.Burrows.cs</c>): the trail of churned earth they heave up
/// over themselves, clods heaped along each column they went under, settling over <see cref="MonsterSystem.ChurnSeconds"/>;
/// a heaving mound over the head of each one you know of, rocking as it chews on; and, where one bursts up, a spray of clods
/// and rock flung out of the crater and a ring of dust (a smaller puff where a listening post drove one up). Only the
/// columns you see are drawn, and the heads you see, hear or feel. Look only: it reads the core and changes nothing.
/// </summary>
public partial class BurrowRenderer : Node3D
{
    private const int FloatsPerInstance = 16; // 12 transform + 4 colour
    private const int ClodsPerColumn = 3;
    private const int SprayClods = 22;
    private const float SpraySeconds = 1.4f;

    private static readonly Color Earth = new(0.36f, 0.25f, 0.15f), EarthDark = new(0.25f, 0.17f, 0.1f);
    private static readonly Color EarthPale = new(0.47f, 0.36f, 0.24f), Rock = new(0.45f, 0.44f, 0.42f);
    private static readonly Color Dust = new(0.62f, 0.54f, 0.42f);

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private MultiMesh _clods = null!;
    private float[] _buffer = Array.Empty<float>();
    private int _count;
    private float _time;

    public void Init(Simulation sim, FogOfWar fog)
    {
        _sim = sim;
        _fog = fog;
        var worldBox = new Aabb(new Vector3(-8, -8, -8),
            new Vector3(sim.World.SizeX + 16, sim.World.SizeY + 16, sim.World.SizeZ + 16) * ChunkMesher.BlockSize);
        var material = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.95f };
        _clods = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true,
            Mesh = new BoxMesh { Size = Vector3.One },
        };
        AddChild(new MultiMeshInstance3D { Multimesh = _clods, MaterialOverride = material, CustomAabb = worldBox });
    }

    /// <summary>What is drawn now, for scripted checks: clods along the trails, mounds over heads, bursts showing.</summary>
    public string Describe()
    {
        var m = _sim.Monsters;
        int heads = 0, under = 0;
        foreach (var d in m.Delves)
        {
            if (!d.Under) continue;
            under++;
            int i = _sim.Units.IndexOf(d.Id);
            if (i >= 0 && _fog.Shows(i)) heads++;
        }
        return $"burrowers_under={under} burrow_heads={heads} churn={m.Churn.Count} burrow_clods={_count} bursts={m.Bursts} driven_up={m.DrivenUp}";
    }

    public void UpdateFrame(float delta, float alpha)
    {
        _time += delta;
        _count = 0;
        var m = _sim.Monsters;
        float bs = ChunkMesher.BlockSize;
        float now = _sim.Tick + alpha;
        int tps = Simulation.TicksPerSecond;

        // The trail: each column it went under heaped with clods, settling as it ages.
        foreach (var (x, z, tick) in m.Churn)
        {
            if (!_fog.Sees(x, z)) continue;
            float age = (now - tick) / tps;
            float fresh = 1f - Math.Clamp(age / MonsterSystem.ChurnSeconds, 0f, 1f);
            if (fresh <= 0f) continue;
            float ground = Ground(x + 0.5f, z + 0.5f);
            uint h = Hash(x, z);
            for (int k = 0; k < ClodsPerColumn; k++)
            {
                uint r = Hash((int)h, k);
                float ox = ((r & 0xFF) / 255f - 0.5f) * 0.9f, oz = (((r >> 8) & 0xFF) / 255f - 0.5f) * 0.9f;
                float size = (0.28f + ((r >> 16) & 0xFF) / 255f * 0.3f) * (0.45f + 0.55f * fresh);
                float lift = size * 0.35f * fresh;
                var col = (r >> 24) % 3 == 0 ? EarthDark : (r >> 24) % 3 == 1 ? Earth : EarthPale;
                Add(new Vector3(x + 0.5f + ox, ground + lift - size * 0.25f, z + 0.5f + oz) * bs, size * bs,
                    0.35f * size * fresh, (r & 0x3FF) / 163f, col.Lerp(EarthDark, 1f - fresh));
            }
        }

        // The heads: a mound heaving and rocking over each burrower you know of, a few clods spilling off it.
        var u = _sim.Units;
        foreach (var d in m.Delves)
        {
            if (!d.Under) continue;
            int i = u.IndexOf(d.Id);
            if (i < 0 || !_fog.Shows(i)) continue;
            float x = Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), alpha), z = Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), alpha);
            float ground = Ground(x, z);
            float heave = 0.5f + 0.5f * Mathf.Sin(_time * 7f + d.Id);
            for (int k = 0; k < 7; k++)
            {
                float a = k * 0.9f + _time * 1.3f, rad = k == 0 ? 0f : 0.55f;
                float s = k == 0 ? 1.15f + 0.2f * heave : 0.55f + 0.12f * Mathf.Sin(_time * 9f + k);
                var at = new Vector3(x + Mathf.Cos(a) * rad, ground - s * (k == 0 ? 0.45f : 0.3f) + (k == 0 ? 0.15f * heave : 0f), z + Mathf.Sin(a) * rad);
                Add(at * bs, s * bs, 0.3f * Mathf.Sin(_time * 5f + k), a, k % 2 == 0 ? Earth : EarthPale);
            }
            // Clods tossed up off the front of it.
            for (int k = 0; k < 3; k++)
            {
                float t = (_time * 1.7f + k / 3f + d.Id * 0.13f) % 1f;
                float a = d.Id * 1.7f + k * 2.1f;
                var at = new Vector3(x + Mathf.Cos(a) * (0.3f + t * 0.9f), ground + 0.4f + 1.6f * t - 2.4f * t * t, z + Mathf.Sin(a) * (0.3f + t * 0.9f));
                Add(at * bs, 0.22f * bs, t * 6f, a, EarthDark);
            }
        }

        // Bursts: clods and rock flung out of the crater, then a ring of dust spreading and settling.
        foreach (var (x, y, z, tick, burst) in m.Ups)
        {
            if (!_fog.Sees(x, z)) continue;
            float t = (now - tick) / tps;
            if (t < 0f || t > SpraySeconds + 0.8f) continue;
            float cx = x + 0.5f, cz = z + 0.5f;
            int n = burst ? SprayClods : 8;
            float power = burst ? 1f : 0.45f;
            for (int k = 0; k < n && t <= SpraySeconds; k++)
            {
                uint r = Hash(x * 31 + (int)tick, k);
                float a = (r & 0xFFFF) / 65535f * Mathf.Tau, out_ = (1.5f + ((r >> 16) & 0xFF) / 255f * 2.5f) * power;
                float up = (5f + ((r >> 24) & 0xFF) / 255f * 5f) * power;
                float h = y + up * t - 9.8f * t * t;
                float g = y + ChunkRenderer.GroundDrop(cx, y, cz);
                if (h < g - 0.2f) continue; // landed
                var at = new Vector3(cx + Mathf.Cos(a) * out_ * t, h, cz + Mathf.Sin(a) * out_ * t);
                float s = (0.25f + ((r >> 8) & 0xFF) / 255f * 0.35f) * (burst ? 1f : 0.7f);
                Add(at * bs, s * bs, t * 8f + a, a, (r & 3) == 0 ? Rock : (r & 3) == 1 ? EarthPale : Earth);
            }
            // The dust ring.
            float d = Math.Clamp(t / (SpraySeconds + 0.8f), 0f, 1f);
            int puffs = burst ? 14 : 7;
            for (int k = 0; k < puffs; k++)
            {
                float a = k * Mathf.Tau / puffs + tick * 0.1f;
                float rad = (0.8f + 3.2f * d) * power + 0.4f;
                float s = (0.9f + 1.4f * d) * (1f - d * 0.6f) * (burst ? 1f : 0.7f);
                var at = new Vector3(cx + Mathf.Cos(a) * rad, y + 0.3f + 0.6f * d, cz + Mathf.Sin(a) * rad);
                Add(at * bs, s * bs, a, a, Dust.Lerp(Earth, 0.3f * (1f - d)));
            }
        }

        if (_clods.InstanceCount < _count || _clods.InstanceCount > Math.Max(64, _count * 4))
            _clods.InstanceCount = Math.Max(64, _count * 2);
        if (_buffer.Length != _clods.InstanceCount * FloatsPerInstance) Array.Resize(ref _buffer, _clods.InstanceCount * FloatsPerInstance);
        _clods.VisibleInstanceCount = _count;
        if (_count > 0) _clods.Buffer = _buffer;
    }

    // The ground's top (blocks) at (x, z), as it is drawn.
    private float Ground(float x, float z)
    {
        int cx = Math.Clamp((int)MathF.Floor(x), 0, _sim.World.SizeX - 1), cz = Math.Clamp((int)MathF.Floor(z), 0, _sim.World.SizeZ - 1);
        int top = _sim.World.SurfaceHeight(cx, cz) + 1;
        return top + ChunkRenderer.GroundDrop(x, top, z);
    }

    private void Add(Vector3 at, float size, float tilt, float yaw, Color col)
    {
        int need = (_count + 1) * FloatsPerInstance;
        if (_buffer.Length < need) Array.Resize(ref _buffer, Math.Max(need, _buffer.Length * 2));
        var basis = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, tilt);
        basis = basis.Scaled(new Vector3(size, size * 0.8f, size));
        int o = _count * FloatsPerInstance;
        _buffer[o + 0] = basis.X.X; _buffer[o + 1] = basis.Y.X; _buffer[o + 2] = basis.Z.X; _buffer[o + 3] = at.X;
        _buffer[o + 4] = basis.X.Y; _buffer[o + 5] = basis.Y.Y; _buffer[o + 6] = basis.Z.Y; _buffer[o + 7] = at.Y;
        _buffer[o + 8] = basis.X.Z; _buffer[o + 9] = basis.Y.Z; _buffer[o + 10] = basis.Z.Z; _buffer[o + 11] = at.Z;
        _buffer[o + 12] = col.R; _buffer[o + 13] = col.G; _buffer[o + 14] = col.B; _buffer[o + 15] = 1f;
        _count++;
    }

    private static uint Hash(int a, int b)
    {
        uint h = (uint)a * 0x9E3779B1u ^ (uint)b * 0x85EBCA77u;
        h ^= h >> 15;
        h *= 0xC2B2AE3Du;
        return h ^ (h >> 13);
    }
}
