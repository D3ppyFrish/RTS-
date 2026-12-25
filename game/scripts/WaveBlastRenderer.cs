using System;
using Godot;
using Rts.Sim;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// Survival's Blasting powder as a look (see <see cref="SurvivalSystem.Blasts"/>): each monster of the waves that bursts
/// as it falls throws out a flash, a ball of fire swelling and dimming, sparks and embers flung out to the burst's reach,
/// and a ring of smoke spreading along the ground. Drawn only where you see. Boxes in one unshaded multimesh, so they glow
/// at night.
/// </summary>
public partial class WaveBlastRenderer : Node3D
{
    private const int FloatsPerInstance = 16;
    private const int Sparks = 18, Puffs = 10;
    private const float Seconds = 1.0f;

    private static readonly Color Flash = new(1f, 0.95f, 0.7f), Fire = new(1f, 0.55f, 0.12f), Ember = new(1f, 0.32f, 0.05f);
    private static readonly Color Smoke = new(0.28f, 0.25f, 0.23f);

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private MultiMesh _boxes = null!;
    private float[] _buffer = Array.Empty<float>();
    private int _count;

    /// <summary>Bursts drawn last frame, for scripted checks.</summary>
    public int Drawn { get; private set; }

    public void Init(Simulation sim, FogOfWar fog)
    {
        _sim = sim;
        _fog = fog;
        var worldBox = new Aabb(new Vector3(-8, -8, -8),
            new Vector3(sim.World.SizeX + 16, sim.World.SizeY + 16, sim.World.SizeZ + 16) * ChunkMesher.BlockSize);
        var material = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        };
        _boxes = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true,
            Mesh = new BoxMesh { Size = Vector3.One },
        };
        AddChild(new MultiMeshInstance3D { Multimesh = _boxes, MaterialOverride = material, CustomAabb = worldBox, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    public void UpdateFrame(float alpha)
    {
        _count = 0;
        Drawn = 0;
        if (_sim.Survival < 0) return;
        float bs = ChunkMesher.BlockSize;
        float now = _sim.Tick + alpha;
        int tps = Simulation.TicksPerSecond;
        foreach (var b in _sim.Waves.Blasts)
        {
            int bx = b.X.FloorToInt(), bz = b.Z.FloorToInt();
            if (!_fog.Sees(bx, bz)) continue;
            float t = (now - b.Tick) / tps;
            if (t < 0f || t > Seconds) continue;
            Drawn++;
            float d = t / Seconds, reach = Math.Max(1, b.Radius) + 0.5f;
            var c = new Vector3(b.X.ToFloat(), b.Y + 0.8f, b.Z.ToFloat());
            uint seed = Hash(bx * 977 + bz, (int)b.Tick);
            // The flash, then the fireball swelling and going dark.
            if (t < 0.12f) Add(c * bs, (1.2f + 6f * t) * bs, 0, 0, Flash, 0.9f);
            float ball = (0.8f + reach * 0.9f * MathF.Sqrt(d)) * bs;
            Add(c * bs, ball, seed * 0.01f, seed * 0.02f, Fire.Lerp(Ember, d), 0.75f * (1f - d));
            Add((c + Vector3.Up * 0.4f) * bs, ball * 0.6f, seed * 0.03f, 0.7f, Flash.Lerp(Fire, d), 0.6f * (1f - d) * (1f - d));
            // Sparks and embers flung out to the burst's reach, falling as they go.
            for (int k = 0; k < Sparks; k++)
            {
                uint r = Hash((int)seed, k);
                float a = (r & 0xFFFF) / 65535f * Mathf.Tau, out_ = reach * (0.6f + ((r >> 16) & 0xFF) / 255f * 0.8f);
                float up = 3f + ((r >> 24) & 0xFF) / 255f * 4f;
                var at = c + new Vector3(Mathf.Cos(a) * out_ * d, up * t - 6f * t * t, Mathf.Sin(a) * out_ * d);
                Add(at * bs, (0.14f + 0.12f * (1f - d)) * bs, a + t * 9f, a, (r & 1) == 0 ? Fire : Ember, 1f - d * 0.7f);
            }
            // A ring of smoke spreading along the ground.
            for (int k = 0; k < Puffs; k++)
            {
                float a = k * Mathf.Tau / Puffs + (seed & 0xFF) * 0.02f;
                float rad = 0.4f + reach * d;
                var at = new Vector3(c.X + Mathf.Cos(a) * rad, b.Y + 0.25f + 0.5f * d, c.Z + Mathf.Sin(a) * rad);
                Add(at * bs, (0.5f + 0.7f * d) * bs, a, a, Smoke, 0.55f * (1f - d));
            }
        }
        if (_boxes.InstanceCount < _count || _boxes.InstanceCount > Math.Max(64, _count * 4))
            _boxes.InstanceCount = Math.Max(64, _count * 2);
        if (_buffer.Length != _boxes.InstanceCount * FloatsPerInstance) Array.Resize(ref _buffer, _boxes.InstanceCount * FloatsPerInstance);
        _boxes.VisibleInstanceCount = _count;
        if (_count > 0) _boxes.Buffer = _buffer;
    }

    private void Add(Vector3 at, float size, float tilt, float yaw, Color col, float a)
    {
        int need = (_count + 1) * FloatsPerInstance;
        if (_buffer.Length < need) Array.Resize(ref _buffer, Math.Max(need, _buffer.Length * 2));
        var basis = (new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, tilt)).Scaled(new Vector3(size, size, size));
        int o = _count * FloatsPerInstance;
        _buffer[o + 0] = basis.X.X; _buffer[o + 1] = basis.Y.X; _buffer[o + 2] = basis.Z.X; _buffer[o + 3] = at.X;
        _buffer[o + 4] = basis.X.Y; _buffer[o + 5] = basis.Y.Y; _buffer[o + 6] = basis.Z.Y; _buffer[o + 7] = at.Y;
        _buffer[o + 8] = basis.X.Z; _buffer[o + 9] = basis.Y.Z; _buffer[o + 10] = basis.Z.Z; _buffer[o + 11] = at.Z;
        _buffer[o + 12] = col.R; _buffer[o + 13] = col.G; _buffer[o + 14] = col.B; _buffer[o + 15] = Math.Clamp(a, 0f, 1f);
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
