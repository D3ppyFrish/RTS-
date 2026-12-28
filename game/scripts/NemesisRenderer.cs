using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// Nemeses in the world (see NemesisSystem in the core). Each nemesis you can see wears its scars: a claw mark of glowing
/// ember-red slashes across its body for each rank, on the side turned to the camera, smouldering as if freshly torn. Its
/// name hangs over its head in blood red ("GORRATH THE ARROW-SCARRED") under the bounty's coin, and a dark red ring of menace
/// lies on the ground round it, beating slowly, faster and brighter while it is out on its vendetta. When it rises (or
/// first becomes a nemesis) a red shock ring bursts out from it, a red flash lights it, its scars flare white-hot and
/// "NEMESIS" rises over it. A look only.
/// </summary>
public partial class NemesisRenderer : Node3D
{
    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private float _time;

    private sealed class Marker
    {
        public Node3D Root = null!;
        public Node3D Scars = null!;
        public readonly List<MeshInstance3D> Slashes = new();
        public MeshInstance3D Ring = null!, Shock = null!;
        public Label3D Name = null!, Title = null!, Rise = null!;
        public OmniLight3D Glow = null!;
        public string Text = "";
        public int Rank = -1;
        public bool Placed;
    }

    private readonly Dictionary<int, Marker> _markers = new();
    private readonly HashSet<int> _live = new();
    private readonly List<int> _gone = new();
    private BoxMesh _slash = null!;
    private StandardMaterial3D _ember = null!, _rim = null!, _ringMat = null!, _shockMat = null!;
    private Mesh _ringMesh = null!;

    /// <summary>Nemeses drawn now (for <c>print</c>).</summary>
    public static int Shown { get; private set; }

    /// <summary>Seconds the burst of a nemesis rising lasts.</summary>
    private const float RiseTime = 2.6f;

    private static readonly Color Blood = new(0.86f, 0.1f, 0.06f);
    // White-hot at the heart, so the marks read on a red or orange hide too.
    private static readonly Color Ember = new(1f, 0.78f, 0.35f);

    public void Init(Simulation sim, FogOfWar fog)
    {
        _sim = sim;
        _fog = fog;
        float s = ChunkMesher.BlockSize;
        _slash = new BoxMesh { Size = new Vector3(0.12f, 1f, 0.06f) * s };
        _ember = new StandardMaterial3D
        {
            AlbedoColor = Ember,
            EmissionEnabled = true,
            Emission = Ember,
            EmissionEnergyMultiplier = 2.2f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            // Drawn over the body: the marks sit on its near side, turned to the camera, and its own blocks would hide them.
            NoDepthTest = true,
            RenderPriority = 1,
        };
        // Round each mark a raw red wound, under the hot heart of it.
        _rim = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.55f, 0.02f, 0.02f),
            EmissionEnabled = true,
            Emission = new Color(0.7f, 0.04f, 0.02f),
            EmissionEnergyMultiplier = 1f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            NoDepthTest = true,
            RenderPriority = 0,
        };
        _ringMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.7f, 0.05f, 0.03f, 0.55f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = true,
            Emission = Blood,
            EmissionEnergyMultiplier = 0.8f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        _shockMat = (StandardMaterial3D)_ringMat.Duplicate();
        _shockMat.AlbedoColor = new Color(1f, 0.3f, 0.15f, 0.9f);
        _ringMesh = SelectionRenderer.Ring(0.82f, 1f, 48);
    }

    public void UpdateFrame(float delta)
    {
        _time += delta;
        float s = ChunkMesher.BlockSize;
        var u = _sim.Units;
        var camera = GetViewport().GetCamera3D();
        _live.Clear();
        foreach (var n in _sim.Nemeses.All)
        {
            int i = u.IndexOf(n.Target);
            if (i < 0 || u.Delving[i]) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if (!_fog.Sees(x, z) || !_sim.Vision.SeesUnit(PlayerControl.LocalPlayer, i)) continue;
            _live.Add(n.Target);
            if (!_markers.TryGetValue(n.Target, out var m)) _markers[n.Target] = m = MakeMarker();
            var def = _sim.Content.Units[u.Def[i]];
            // As the bounty's coin: bigger beasts stand taller, and a flyer is up in the air.
            float tall = 2.6f + Math.Min(4f, def.MaxHp / 600f);
            float air = def.Flight != null ? 6f : 0f;
            var at = new Vector3(u.X[i].ToFloat(), u.Y[i], u.Z[i].ToFloat()) * s;
            m.Root.Position = !m.Placed ? at : m.Root.Position.Lerp(at, Math.Min(1f, delta * 10f));
            m.Placed = true;

            string text = NemesisSystem.NameOf(n).ToUpperInvariant();
            if (m.Text != text) m.Name.Text = m.Text = text;
            if (m.Rank != n.Rank) SetRank(m, n.Rank, def, tall);
            // Under the bounty's coin and price, over its head.
            m.Name.Position = new Vector3(0f, (tall + air - 0.55f) * s, 0f);
            m.Title.Position = new Vector3(0f, (tall + air - 1.1f) * s, 0f);

            // The scars face the camera, on the near side of its body, at its middle.
            var toCam = camera != null ? camera.GlobalPosition - m.Root.GlobalPosition : Vector3.Back;
            toCam.Y = 0;
            float yaw = toCam.LengthSquared() > 1e-4f ? Mathf.Atan2(toCam.X, toCam.Z) : 0f;
            m.Scars.Rotation = new Vector3(0f, yaw, 0f);
            m.Scars.Position = new Vector3(0f, (tall * 0.5f + air) * s, 0f);

            // How long ago it rose: the burst.
            float since = (_sim.Tick - n.Rose) / (float)Simulation.TicksPerSecond;
            float rise = since >= 0 && since < RiseTime ? since / RiseTime : -1f;
            bool out_ = n.Vendetta is VendettaState.Out;
            float beat = 0.5f + 0.5f * Mathf.Sin(_time * (out_ ? 6f : 2.2f) + n.Target);
            float flare = rise >= 0 ? (1f - rise) * (1f - rise) : 0f;
            _ember.EmissionEnergyMultiplier = 1.6f + 1.4f * beat;
            m.Scars.Scale = Vector3.One * (1f + 0.5f * flare);
            var emberNow = Ember.Lerp(Colors.White, flare * 0.8f);
            _ember.AlbedoColor = emberNow;

            float radius = (1.2f + tall * 0.28f) * s;
            m.Ring.Scale = new Vector3(radius, 1f, radius) * (1f + 0.06f * beat);
            m.Ring.Position = new Vector3(0f, 0.08f * s, 0f);
            var ringColour = new Color(0.75f, 0.05f, 0.03f, (out_ ? 0.45f : 0.28f) + 0.25f * beat);
            ((StandardMaterial3D)m.Ring.MaterialOverride).AlbedoColor = ringColour;
            m.Glow.LightEnergy = (out_ ? 1.4f : 0.7f) + 0.6f * beat + 7f * flare;
            m.Glow.Position = new Vector3(0f, (tall * 0.6f + air) * s, 0f);

            m.Shock.Visible = rise >= 0;
            m.Rise.Visible = rise >= 0;
            if (rise >= 0)
            {
                float grow = radius * (1f + 5f * Mathf.Sqrt(rise));
                m.Shock.Scale = new Vector3(grow, 1f, grow);
                m.Shock.Position = new Vector3(0f, 0.12f * s, 0f);
                ((StandardMaterial3D)m.Shock.MaterialOverride).AlbedoColor = new Color(1f, 0.28f, 0.12f, 0.9f * (1f - rise));
                m.Rise.Text = n.Rank > 1 && n.Fights > 1 ? $"NEMESIS RISES: RANK {n.Rank}" : "NEMESIS";
                m.Rise.Position = new Vector3(0f, (tall + air + 3f + 3f * Mathf.Sqrt(rise)) * s, 0f);
                float pop = rise < 0.1f ? 0.5f + 5f * rise : 1f;
                m.Rise.Scale = Vector3.One * pop;
                m.Rise.Modulate = new Color(1f, 0.25f, 0.12f, Mathf.Clamp((1f - rise) * 3f, 0f, 1f));
            }
        }
        _gone.Clear();
        foreach (var id in _markers.Keys)
            if (!_live.Contains(id)) _gone.Add(id);
        foreach (var id in _gone)
        {
            _markers[id].Root.QueueFree();
            _markers.Remove(id);
        }
        Shown = _markers.Count;
    }

    /// <summary>Lays a claw mark of three slashes on its body for each rank, the newest across the others.</summary>
    private void SetRank(Marker m, int rank, UnitDef def, float tall)
    {
        m.Rank = rank;
        foreach (var slash in m.Slashes) slash.QueueFree();
        m.Slashes.Clear();
        float s = ChunkMesher.BlockSize;
        float body = 0.6f + tall * 0.2f; // how far out from its middle its near side is
        float length = 1.1f + tall * 0.18f;
        for (int r = 0; r < rank; r++)
        {
            // Each rank's mark is torn at its own angle and place, so three ranks read as three wounds.
            float angle = r switch { 0 => 0.6f, 1 => -0.7f, _ => 1.2f };
            float ox = r switch { 0 => -0.15f, 1 => 0.3f, _ => 0f }, oy = r switch { 0 => 0.15f, 1 => -0.25f, _ => 0.35f };
            for (int k = 0; k < 3; k++)
            {
                var slash = new MeshInstance3D
                {
                    Mesh = _slash,
                    MaterialOverride = _ember,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                };
                float off = (k - 1) * 0.42f;
                var side = new Vector3(Mathf.Cos(angle), -Mathf.Sin(angle), 0f) * off;
                slash.Position = (new Vector3(ox, oy, body) + side) * s;
                slash.Rotation = new Vector3(0f, 0f, angle);
                slash.Scale = new Vector3(1f, length * (k == 1 ? 1f : 0.8f), 1f);
                var rim = new MeshInstance3D
                {
                    Mesh = _slash,
                    MaterialOverride = _rim,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    Position = slash.Position - new Vector3(0f, 0f, 0.04f * s),
                    Rotation = slash.Rotation,
                    Scale = new Vector3(2f, slash.Scale.Y * 1.06f, 1f),
                };
                m.Scars.AddChild(rim);
                m.Slashes.Add(rim);
                m.Scars.AddChild(slash);
                m.Slashes.Add(slash);
            }
        }
        m.Title.Text = $"NEMESIS  {new string('/', rank * 3)}";
    }

    private Marker MakeMarker()
    {
        float s = ChunkMesher.BlockSize;
        var root = new Node3D();
        var scars = new Node3D();
        root.AddChild(scars);
        Label3D Label(int size, float pixel, Color colour) => new()
        {
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            PixelSize = pixel * s,
            FontSize = size,
            OutlineSize = 14,
            NoDepthTest = true,
            Modulate = colour,
            OutlineModulate = new Color(0.12f, 0.01f, 0.0f),
        };
        var name = Label(54, 0.009f, new Color(1f, 0.2f, 0.12f));
        var title = Label(34, 0.008f, new Color(1f, 0.55f, 0.3f));
        var rise = Label(72, 0.012f, new Color(1f, 0.25f, 0.12f));
        rise.Visible = false;
        root.AddChild(name);
        root.AddChild(title);
        root.AddChild(rise);
        var ring = new MeshInstance3D { Mesh = _ringMesh, MaterialOverride = (Material)_ringMat.Duplicate(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        var shock = new MeshInstance3D { Mesh = _ringMesh, MaterialOverride = (Material)_shockMat.Duplicate(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        root.AddChild(ring);
        root.AddChild(shock);
        var glow = new OmniLight3D { LightColor = new Color(1f, 0.2f, 0.08f), LightEnergy = 1f, OmniRange = 7f * s, ShadowEnabled = false };
        root.AddChild(glow);
        AddChild(root);
        return new Marker { Root = root, Scars = scars, Ring = ring, Shock = shock, Name = name, Title = title, Rise = rise, Glow = glow };
    }
}
