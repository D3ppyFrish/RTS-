using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;

namespace Rts.Game;

/// <summary>
/// A town's speciality (see EconomySystem.Specialities.cs) shown at its hall: a tall banner pole beside the hall flying
/// a cloth in the speciality's colour (ember orange for Forge, wheat gold for Farm, sea blue for Trade, blood red for War,
/// violet for Magic), with its sign on top: a glowing ember, a sheaf, a coin, crossed blades or a floating crystal. A
/// renowned town (rank 2) flies a second banner on the hall's other front corner and its signs glow brighter. The cloth
/// ripples in the wind. A look only, drawn where you have seen the hall.
/// </summary>
public partial class SpecialityRenderer : Node3D
{
    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private float _time;

    private sealed class Banner
    {
        public Node3D Root = null!;
        public MeshInstance3D Cloth = null!;
        public StandardMaterial3D ClothMaterial = null!;
        public MeshInstance3D Sign = null!;
        public StandardMaterial3D SignMaterial = null!;
        public Speciality Kind;
    }

    private readonly Dictionary<long, Banner> _banners = new();
    private readonly HashSet<long> _live = new();
    private readonly List<long> _gone = new();

    /// <summary>Banners flying now (for <c>print</c>).</summary>
    public static int Shown { get; private set; }

    public void Init(Simulation sim, FogOfWar fog)
    {
        _sim = sim;
        _fog = fog;
    }

    public void UpdateFrame(float delta)
    {
        _time += delta;
        _live.Clear();
        float s = ChunkMesher.BlockSize;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Def.Kind != BuildingKind.TownHall || !b.Active || b.Speciality == Speciality.None) continue;
            if (!_fog.HasSeen(b.X + b.Def.SizeX / 2, b.Z + b.Def.SizeZ / 2) || _fog.Hidden(b)) continue;
            for (int side = 0; side < b.SpecialityRank && side < 2; side++)
            {
                long key = (long)b.Id * 2 + side;
                _live.Add(key);
                if (!_banners.TryGetValue(key, out var banner) || banner.Kind != b.Speciality)
                {
                    if (banner != null) banner.Root.QueueFree();
                    _banners[key] = banner = Make(b.Speciality);
                }
                float height = b.Shape.Height + 4f;
                // Just outside the hall's front corners (the door side), so it never stands in a wall.
                float x = side == 0 ? b.X - 0.7f : b.MaxX + 1.7f, z = b.MaxZ + 1.7f;
                banner.Root.Position = new Vector3(x, b.Y, z) * s;
                banner.Root.Scale = new Vector3(1f, height / 12f, 1f);
                // The cloth ripples: a slow sway with a quicker flutter on top.
                float phase = _time * 1.7f + b.Id * 0.9f + side * 2.1f;
                banner.Cloth.Rotation = new Vector3(0f, 0.35f * Mathf.Sin(phase) + 0.08f * Mathf.Sin(phase * 3.3f), 0.04f * Mathf.Sin(phase * 2.1f));
                float glow = (b.SpecialityRank >= 2 ? 1.6f : 0.9f) * (0.75f + 0.25f * Mathf.Sin(_time * 2.4f + b.Id));
                banner.SignMaterial.EmissionEnergyMultiplier = glow;
                banner.Sign.Rotation = new Vector3(0f, _time * 0.8f, 0f);
                banner.Sign.Position = new Vector3(0f, (12.6f + 0.15f * Mathf.Sin(_time * 1.9f)) * s, 0f);
            }
        }
        _gone.Clear();
        foreach (var key in _banners.Keys)
            if (!_live.Contains(key)) _gone.Add(key);
        foreach (var key in _gone)
        {
            _banners[key].Root.QueueFree();
            _banners.Remove(key);
        }
        Shown = _banners.Count;
    }

    // A banner 12 blocks tall (scaled to the hall): a dark timber pole, a crossbar, the cloth hanging from it and the sign on top.
    private Banner Make(Speciality kind)
    {
        float s = ChunkMesher.BlockSize;
        var colour = SpecialityLook.Colour(kind);
        var root = new Node3D();
        var wood = new StandardMaterial3D { AlbedoColor = new Color(0.32f, 0.22f, 0.14f), Roughness = 0.9f };
        root.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.09f * s, BottomRadius = 0.13f * s, Height = 12f * s, RadialSegments = 8 },
            MaterialOverride = wood,
            Position = new Vector3(0f, 6f * s, 0f),
        });
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(2.4f, 0.12f, 0.12f) * s },
            MaterialOverride = wood,
            Position = new Vector3(1.1f * s, 11.5f * s, 0f),
        });
        // The cloth hangs from the crossbar, pivoting at the pole so it swings out and back.
        var pivot = new Node3D { Position = new Vector3(0f, 11.45f * s, 0f) };
        root.AddChild(pivot);
        var clothMaterial = new StandardMaterial3D
        {
            AlbedoColor = colour,
            Roughness = 0.8f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Emission = colour * 0.25f,
            EmissionEnabled = true,
        };
        var cloth = new MeshInstance3D
        {
            Mesh = Pennant(s),
            MaterialOverride = clothMaterial,
        };
        pivot.AddChild(cloth);
        var signMaterial = new StandardMaterial3D
        {
            AlbedoColor = colour.Lightened(0.25f),
            EmissionEnabled = true,
            Emission = colour.Lightened(0.35f),
            EmissionEnergyMultiplier = 1f,
            Metallic = kind == Speciality.Trade ? 0.8f : 0f,
            Roughness = 0.4f,
        };
        var sign = new MeshInstance3D { Mesh = SignOf(kind, s), MaterialOverride = signMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        root.AddChild(sign);
        AddChild(root);
        // The cloth node swings, not the pivot: keep the reference to what rotates.
        return new Banner { Root = root, Cloth = cloth, ClothMaterial = clothMaterial, Sign = sign, SignMaterial = signMaterial, Kind = kind };
    }

    // A swallow-tailed cloth 2.2 blocks wide and 3.6 long, hanging down from its top edge, with a slight belly.
    private static ArrayMesh Pennant(float s)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int rows = 6;
        const float w = 2.2f, h = 3.6f, notch = 0.9f;
        for (int r = 0; r < rows; r++)
        {
            float y0 = -h * r / rows, y1 = -h * (r + 1) / rows;
            float b0 = 0.18f * Mathf.Sin(Mathf.Pi * r / rows), b1 = 0.18f * Mathf.Sin(Mathf.Pi * (r + 1) / rows);
            // The last row is cut into two tails.
            float mid0 = r == rows - 1 ? notch : 0f;
            var a = new Vector3(0.15f, y0, b0) * s;
            var b = new Vector3(w, y0, b0) * s;
            var c = new Vector3(w, y1, b1) * s;
            var d = new Vector3(0.15f, y1, b1) * s;
            if (mid0 == 0f)
            {
                st.AddVertex(a); st.AddVertex(b); st.AddVertex(c);
                st.AddVertex(a); st.AddVertex(c); st.AddVertex(d);
            }
            else
            {
                var m0 = new Vector3(w / 2f, y0, b0) * s;
                var m1 = new Vector3(w / 2f, y1 + notch, b1) * s;
                st.AddVertex(a); st.AddVertex(m0); st.AddVertex(m1);
                st.AddVertex(a); st.AddVertex(m1); st.AddVertex(d);
                st.AddVertex(m0); st.AddVertex(b); st.AddVertex(c);
                st.AddVertex(m0); st.AddVertex(c); st.AddVertex(m1);
            }
        }
        st.GenerateNormals();
        return st.Commit();
    }

    // The speciality's sign on top of the pole.
    private static Mesh SignOf(Speciality kind, float s) => kind switch
    {
        Speciality.Forge => new SphereMesh { Radius = 0.42f * s, Height = 0.84f * s, RadialSegments = 8, Rings = 4 }, // an ember
        Speciality.Farm => new CylinderMesh { TopRadius = 0.5f * s, BottomRadius = 0.15f * s, Height = 0.9f * s, RadialSegments = 8 }, // a sheaf
        Speciality.Trade => new CylinderMesh { TopRadius = 0.5f * s, BottomRadius = 0.5f * s, Height = 0.12f * s, RadialSegments = 12 }, // a coin
        Speciality.War => new PrismMesh { Size = new Vector3(0.7f, 1.1f, 0.18f) * s }, // a blade's point
        _ => new PrismMesh { Size = new Vector3(0.6f, 1.2f, 0.6f) * s }, // a crystal
    };
}
