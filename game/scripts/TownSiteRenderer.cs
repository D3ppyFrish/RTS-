using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Automation;

namespace Rts.Game;

/// <summary>
/// Marks the best places you know of for a new town (issue #424, see <see cref="TownSites"/>) while the build tool
/// places a town hall or the empire panel is open: a tall pale gold beacon over the middle of each site, a ring of
/// the town hall's size on the ground there, and a label over it with its rank and goods ("Town site 1: iron, wood
/// and stone"). The beacons go when neither is open.
/// </summary>
public partial class TownSiteRenderer : Node3D
{
    private static readonly Color Gold = new(1f, 0.86f, 0.42f);
    private const float BeaconHeight = 22f; // blocks

    private Simulation _sim = null!;
    private readonly List<(MeshInstance3D Beacon, MeshInstance3D Ring, Label3D Label)> _marks = new();
    private bool _shown;
    private float _time;

    /// <summary>Sites marked now (for the screenshot checks).</summary>
    public int Shown { get; private set; }

    public void Init(Simulation sim) => _sim = sim;

    public void UpdateFrame(PlayerControl control, float delta)
    {
        _time += delta;
        if (!control.ShowsTownSites)
        {
            if (_shown)
            {
                foreach (var m in _marks) m.Beacon.Visible = m.Ring.Visible = m.Label.Visible = false;
                control.TownSitesHidden();
                _shown = false;
                Shown = 0;
            }
            return;
        }
        _shown = true;
        var sites = control.TownSitesNow();
        while (_marks.Count < sites.Count) _marks.Add(MakeMark());
        float s = ChunkMesher.BlockSize;
        var hall = _sim.Content.Building("town_hall");
        float glow = 0.5f + 0.5f * Mathf.Sin(_time * 2.5f);
        for (int i = 0; i < _marks.Count; i++)
        {
            var (beacon, ring, label) = _marks[i];
            bool on = i < sites.Count;
            beacon.Visible = ring.Visible = label.Visible = on;
            if (!on) continue;
            var site = sites[i];
            float mx = site.X + hall.SizeX / 2f, mz = site.Z + hall.SizeZ / 2f;
            int ground = Rts.Sim.Units.Walk.GroundLevel(_sim.World, site.X + hall.SizeX / 2, site.Z + hall.SizeZ / 2); // under any leaves
            beacon.Position = new Vector3(mx, ground + BeaconHeight / 2f, mz) * s;
            ring.Position = new Vector3(mx, ground + 0.08f, mz) * s;
            ring.Scale = new Vector3(hall.SizeX, 1f, hall.SizeZ);
            ((StandardMaterial3D)beacon.MaterialOverride).AlbedoColor = new Color(Gold, 0.22f + 0.12f * glow);
            label.Position = new Vector3(mx, ground + BeaconHeight + 1.5f, mz) * s;
            label.Text = $"Town site {i + 1}: {TownSites.Describe(site)}";
        }
        Shown = sites.Count;
    }

    private (MeshInstance3D, MeshInstance3D, Label3D) MakeMark()
    {
        float s = ChunkMesher.BlockSize;
        var beacon = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.6f * s, BottomRadius = 1.1f * s, Height = BeaconHeight * s, RadialSegments = 12 },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                AlbedoColor = new Color(Gold, 0.3f),
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        // A flat frame of the town hall's footprint (scaled to it), drawn over the ground.
        var ring = new MeshInstance3D
        {
            Mesh = Frame(s),
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                AlbedoColor = new Color(Gold, 0.85f),
                NoDepthTest = true,
                RenderPriority = 5,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        var label = new Label3D
        {
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            PixelSize = 0.07f * s, // about 3 blocks tall: read from the usual camera
            FontSize = 44,
            OutlineSize = 12,
            Modulate = new Color(1f, 0.93f, 0.7f),
            NoDepthTest = true,
            Visible = false,
        };
        AddChild(beacon);
        AddChild(ring);
        AddChild(label);
        return (beacon, ring, label);
    }

    // The outline of a 1 by 1 square, a tenth thick, flat on the ground; scaled to the footprint.
    private static ArrayMesh Frame(float s)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const float t = 0.1f;
        void Quad(float x0, float z0, float x1, float z1)
        {
            var a = new Vector3(x0 - 0.5f, 0, z0 - 0.5f) * s;
            var b = new Vector3(x1 - 0.5f, 0, z0 - 0.5f) * s;
            var c = new Vector3(x1 - 0.5f, 0, z1 - 0.5f) * s;
            var d = new Vector3(x0 - 0.5f, 0, z1 - 0.5f) * s;
            st.AddVertex(a); st.AddVertex(b); st.AddVertex(c);
            st.AddVertex(a); st.AddVertex(c); st.AddVertex(d);
        }
        Quad(0, 0, 1, t);
        Quad(0, 1 - t, 1, 1);
        Quad(0, t, t, 1 - t);
        Quad(1 - t, t, 1, 1 - t);
        return st.Commit();
    }
}
