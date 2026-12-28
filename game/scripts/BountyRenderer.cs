using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// Bounties in the world (see BountySystem in the core). Over each wanted monster you can see hangs a gold coin, turning
/// and bobbing, with its price under it ("WANTED 412"), so a hunter can pick out the prize in a crowd. When a bounty is
/// claimed a burst of gold coins flies up where the monster fell, catching the light as they tumble and fall back, a gold
/// flash lights the ground and the sum rises over the spot ("+412 gold"). A look only.
/// </summary>
public partial class BountyRenderer : Node3D
{
    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private float _time;
    private int _claims;

    private sealed class Marker
    {
        public Node3D Root = null!;
        public MeshInstance3D Coin = null!;
        public Label3D Label = null!;
        public int Gold = -1;
    }

    private sealed class Coin
    {
        public MeshInstance3D Mesh = null!;
        public Vector3 Velocity, Spin;
    }

    private sealed class Burst
    {
        public Node3D Root = null!;
        public readonly List<Coin> Coins = new();
        public OmniLight3D Light = null!;
        public Label3D Label = null!;
        public float Age;
        public float FloorY;
    }

    private readonly Dictionary<int, Marker> _markers = new();
    private readonly HashSet<int> _live = new();
    private readonly List<int> _gone = new();
    private readonly List<Burst> _bursts = new();
    private CylinderMesh _coinMesh = null!;
    private StandardMaterial3D _gold = null!;

    /// <summary>Wanted markers shown now, and claim bursts flying (for <c>print</c>).</summary>
    public static int MarkersShown { get; private set; }
    public static int BurstsFlying { get; private set; }

    /// <summary>How long a claim's burst lasts (seconds).</summary>
    private const float BurstTime = 3.2f;

    public void Init(Simulation sim, FogOfWar fog)
    {
        _sim = sim;
        _fog = fog;
        _claims = sim.Bounties.Claims.Count;
        float s = ChunkMesher.BlockSize;
        _coinMesh = new CylinderMesh { TopRadius = 0.55f * s, BottomRadius = 0.55f * s, Height = 0.14f * s, RadialSegments = 16 };
        _gold = new StandardMaterial3D
        {
            AlbedoColor = new Color(1f, 0.78f, 0.22f),
            Metallic = 0.9f,
            Roughness = 0.25f,
            EmissionEnabled = true,
            Emission = new Color(0.9f, 0.6f, 0.1f),
            EmissionEnergyMultiplier = 0.6f,
        };
    }

    public void UpdateFrame(float delta)
    {
        _time += delta;
        float s = ChunkMesher.BlockSize;
        var u = _sim.Units;
        _live.Clear();
        foreach (var b in _sim.Bounties.Posted)
        {
            int i = u.IndexOf(b.Target);
            if (i < 0 || u.Delving[i]) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if (!_fog.Sees(x, z) || !_sim.Vision.SeesUnit(PlayerControl.LocalPlayer, i)) continue;
            _live.Add(b.Target);
            if (!_markers.TryGetValue(b.Target, out var m)) _markers[b.Target] = m = MakeMarker();
            var def = _sim.Content.Units[u.Def[i]];
            // Above its head: bigger beasts stand taller, and a flyer is up in the air.
            float lift = 2.6f + Math.Min(4f, def.MaxHp / 600f) + (def.Flight != null ? 6f : 0f);
            var at = new Vector3(u.X[i].ToFloat(), u.Y[i] + lift, u.Z[i].ToFloat()) * s;
            // It follows the beast smoothly between the simulation's steps.
            m.Root.Position = m.Gold < 0 ? at : m.Root.Position.Lerp(at, Math.Min(1f, delta * 10f));
            if (m.Gold != b.Gold)
            {
                m.Gold = b.Gold;
                m.Label.Text = $"WANTED {b.Gold}";
            }
            // Its face turned to the side, then spun about the upright so it flashes as it turns.
            m.Coin.Basis = new Basis(Vector3.Up, _time * 2.4f) * new Basis(Vector3.Right, Mathf.Pi / 2);
            m.Coin.Position = new Vector3(0f, (0.9f + 0.15f * Mathf.Sin(_time * 2.2f + b.Target)) * s, 0f);
        }
        _gone.Clear();
        foreach (var id in _markers.Keys)
            if (!_live.Contains(id)) _gone.Add(id);
        foreach (var id in _gone)
        {
            _markers[id].Root.QueueFree();
            _markers.Remove(id);
        }
        MarkersShown = _markers.Count;

        var claims = _sim.Bounties.Claims;
        for (; _claims < claims.Count; _claims++)
        {
            var c = claims[_claims];
            if (c.Player == PlayerControl.LocalPlayer || _fog.Sees(c.X, c.Z)) _bursts.Add(MakeBurst(c));
        }
        for (int k = _bursts.Count - 1; k >= 0; k--)
        {
            var burst = _bursts[k];
            burst.Age += delta;
            if (burst.Age >= BurstTime)
            {
                burst.Root.QueueFree();
                _bursts.RemoveAt(k);
                continue;
            }
            foreach (var coin in burst.Coins)
            {
                coin.Velocity.Y -= 22f * s * delta;
                var p = coin.Mesh.Position + coin.Velocity * delta;
                if (p.Y < burst.FloorY)
                {
                    // They bounce once or twice on the ground, losing most of their speed, and settle.
                    p.Y = burst.FloorY;
                    coin.Velocity = new Vector3(coin.Velocity.X * 0.5f, -coin.Velocity.Y * 0.35f, coin.Velocity.Z * 0.5f);
                    coin.Spin *= 0.6f;
                }
                coin.Mesh.Position = p;
                coin.Mesh.Rotation += coin.Spin * delta;
            }
            float t = burst.Age / BurstTime;
            burst.Light.LightEnergy = 6f * Mathf.Max(0f, 1f - burst.Age / 0.8f);
            burst.Label.Position = new Vector3(0f, (3f + 3.5f * Mathf.Sqrt(t)) * s, 0f);
            burst.Label.Modulate = new Color(1f, 0.85f, 0.3f, Mathf.Clamp((1f - t) * 3f, 0f, 1f));
            float pop = burst.Age < 0.25f ? 0.6f + 1.6f * burst.Age : 1f;
            burst.Label.Scale = new Vector3(pop, pop, pop);
        }
        BurstsFlying = _bursts.Count;
    }

    // A coin over the beast and its price under it, both drawn over everything so the prize shows in a crowd.
    private Marker MakeMarker()
    {
        float s = ChunkMesher.BlockSize;
        var root = new Node3D();
        var coin = new MeshInstance3D { Mesh = _coinMesh, MaterialOverride = _gold, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        root.AddChild(coin);
        var label = new Label3D
        {
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            PixelSize = 0.009f * s,
            FontSize = 52,
            OutlineSize = 12,
            NoDepthTest = true,
            Modulate = new Color(1f, 0.84f, 0.3f),
            OutlineModulate = new Color(0.22f, 0.1f, 0.02f),
            Position = new Vector3(0f, 0f, 0f),
        };
        root.AddChild(label);
        AddChild(root);
        return new Marker { Root = root, Coin = coin, Label = label };
    }

    // Thirty coins thrown up and out from where the monster fell, a gold flash, and the sum rising over the spot.
    private Burst MakeBurst(BountyClaim c)
    {
        float s = ChunkMesher.BlockSize;
        var root = new Node3D { Position = new Vector3(c.X + 0.5f, c.Y, c.Z + 0.5f) * s };
        AddChild(root);
        var burst = new Burst { Root = root, FloorY = 0.1f * s };
        var rng = new Random(c.Killer * 7919 + (int)c.Tick);
        for (int k = 0; k < 30; k++)
        {
            float a = (float)(rng.NextDouble() * Math.PI * 2), out_ = (float)(2 + rng.NextDouble() * 4), up = (float)(9 + rng.NextDouble() * 7);
            var mesh = new MeshInstance3D
            {
                Mesh = _coinMesh,
                MaterialOverride = _gold,
                Position = new Vector3(0f, 1.2f * s, 0f),
                Scale = Vector3.One * (0.55f + (float)rng.NextDouble() * 0.35f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            root.AddChild(mesh);
            burst.Coins.Add(new Coin
            {
                Mesh = mesh,
                Velocity = new Vector3(Mathf.Cos(a) * out_, up, Mathf.Sin(a) * out_) * s,
                Spin = new Vector3((float)rng.NextDouble() * 14 - 7, (float)rng.NextDouble() * 14 - 7, (float)rng.NextDouble() * 14 - 7),
            });
        }
        burst.Light = new OmniLight3D { LightColor = new Color(1f, 0.78f, 0.3f), LightEnergy = 6f, OmniRange = 9f * s, Position = new Vector3(0f, 2f * s, 0f) };
        root.AddChild(burst.Light);
        bool mine = c.Player == PlayerControl.LocalPlayer;
        burst.Label = new Label3D
        {
            Text = mine ? $"+{c.Gold} gold" : $"{c.Gold} gold",
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            PixelSize = 0.012f * s,
            FontSize = mine ? 64 : 44,
            OutlineSize = 16,
            NoDepthTest = true,
            Modulate = new Color(1f, 0.85f, 0.3f),
            OutlineModulate = new Color(0.25f, 0.1f, 0.02f),
            Position = new Vector3(0f, 3f * s, 0f),
        };
        root.AddChild(burst.Label);
        return burst;
    }
}
