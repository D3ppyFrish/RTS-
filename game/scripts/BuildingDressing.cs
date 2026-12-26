using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;

namespace Rts.Game;

/// <summary>
/// What makes each kind of building look like itself (issue #481): the low-poly blocks (see
/// <see cref="LowPolyBuildings"/>) give every hall, house and workshop the same timber walls and roof, so each
/// finished building is dressed with the things of its trade, drawn low-poly round it: a smithy's anvil, ore and a
/// glowing furnace mouth, a storehouse's hoist and crates, a market's striped stalls, a barracks' weapon racks and
/// training dummy, a town hall's banners and flag on its roof, and so on (the recipes are in
/// BuildingDressing.Looks.cs). Sites going up stand in scaffolding.
///
/// A look only: the rules never see any of it, so units walk through it. Each piece stands on a block of the
/// building (one knocked out takes its pieces with it) or on open ground beside it, as the player remembers the
/// world (<see cref="FogOfWar.World"/>), and it is drawn with the terrain's material, so the fog, the height slice
/// and lamplight at night work on it as on the walls. Only with the low-poly buildings.
/// </summary>
public partial class BuildingDressing : Node3D
{
    /// <summary>Dress buildings (--dressing=off turns it off).</summary>
    public static bool On = true;

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private Material _material = null!;

    private sealed class Dressed
    {
        public long Key;
        /// <summary>The dressing's mesh, or for a building drawn as its model one mesh for each level of detail under it.</summary>
        public Node3D? Mesh;
        public int Triangles;
        /// <summary>For a building drawn as its model that is no longer whole, and for a wreck: the model without what has gone (see BuildingDressing.Broken.cs).</summary>
        public Broken? Cut;
        /// <summary>For a building drawn whole that has been hurt: the whole boxes made ahead for it (see <see cref="WarmBoxes"/>).</summary>
        public WholeSet? Warm;
    }

    private readonly Dictionary<int, Dressed> _dressed = new();
    private readonly HashSet<int> _seen = new();

    /// <summary>Buildings dressed and their triangles, for <c>print</c>.</summary>
    public static int Count { get; private set; }
    public static int Triangles { get; private set; }
    public static int Scaffolds { get; private set; }
    /// <summary>Buildings drawn as their sculpted model (see <see cref="BuildingModels"/>), for <c>print</c>.</summary>
    public static int Modelled { get; private set; }

    public void Init(Simulation sim, FogOfWar fog, Material material, Material? broken = null)
    {
        _sim = sim;
        _fog = fog;
        _material = material;
        _brokenMaterial = broken ?? material;
    }

    /// <summary>What a model that is no longer whole is drawn with: from both sides (see <see cref="TerrainMaterials.Broken"/>).</summary>
    private Material _brokenMaterial = null!;

    /// <summary>What keeping the buildings dressed costs a frame, cut models and wrecks with it, for <c>print</c> (<c>dressing_ms</c>, <c>dressing_worst_ms</c>).</summary>
    public FrameCost Cost { get; } = new();

    public void UpdateFrame(float delta = 0f)
    {
        Cost.Begin();
        DressFrame(delta);
        Cost.End();
    }

    private void DressFrame(float delta)
    {
        if (!On || !LowPolyBuildings.On || !ChunkRenderer.LowPoly) return;
        StepLingering(delta);
        _seen.Clear();
        int count = 0, tris = 0, scaffolds = 0, modelledCount = 0, broken = 0;
        foreach (var b in _sim.Buildings.All)
        {
            bool site = b.State == BuildingState.Site && b.Placed > 0;
            if (!b.Active && !site) continue;
            if (b.Look != BuildingLook.Standard && !ReferenceEquals(b.Shape, b.Def)) continue; // a hive mound's look, but for a mound already
            if (!_fog.HasSeen(b.X + b.Def.SizeX / 2, b.Z + b.Def.SizeZ / 2) || _fog.Hidden(b)) continue;
            _seen.Add(b.Id);
            bool modelled = !site && BuildingModels.Shows(_sim, b);
            bool cut = modelled && BuildingModels.Broken(b);
            long key = KeyOf(b, site) * 3 + (cut ? 2 : modelled ? 1 : 0);
            if (!_dressed.TryGetValue(b.Id, out var d)) _dressed[b.Id] = d = new Dressed { Key = key - 1 };
            if (d.Key != key)
            {
                d.Key = key;
                d.Warm = null;
                // No longer whole: the model without the blocks it has lost.
                if (!cut || !Cut(b, d)) Rebuild(b, site, modelled, d);
            }
            // Hurt but whole yet: what it is drawn in once a block goes is made ahead.
            if (modelled && !cut && b.Damage > 0) WarmBoxes(b, d);
            if (d.Mesh != null || d.Cut != null)
            {
                count++;
                tris += d.Triangles;
                if (site) scaffolds++;
                if (modelled) modelledCount++;
                if (d.Cut != null) broken++;
            }
        }
        DrawWrecks(ref count, ref tris, ref modelledCount, ref broken);
        StepWarming(delta);
        // Buildings gone, hidden or no longer seen.
        List<int>? gone = null;
        foreach (var id in _dressed.Keys)
            if (!_seen.Contains(id)) (gone ??= new()).Add(id);
        if (gone != null)
            foreach (var id in gone)
            {
                Drop(_dressed[id], linger: id < 0);
                _dressed.Remove(id);
            }
        (Count, Triangles, Scaffolds, Modelled, BrokenCount) = (count, tris, scaffolds, modelledCount, broken);
    }

    /// <summary>What a building's dressing depends on: when it changes, the dressing is made again.</summary>
    private static long KeyOf(Building b, bool site)
    {
        unchecked
        {
            long k = b.Def.Id.GetHashCode();
            k = k * 31 + b.Owner;
            k = k * 31 + b.X; k = k * 31 + b.Y; k = k * 31 + b.Z;
            k = k * 31 + b.Lost;
            k = k * 31 + (site ? 1000 + b.Placed : 0);
            return k;
        }
    }

    private void Rebuild(Building b, bool site, bool modelled, Dressed d)
    {
        Drop(d);
        d.Triangles = 0;
        var kit = new DressingKit();
        var at = new Place(_fog.World, b, kit);
        if (modelled)
        {
            // The model's meshes, one for each level of detail, shown by distance; made once for every building of the
            // kind and colour (see BuildingModels.MeshOf).
            var holder = new Node3D { Position = new Vector3(b.X, b.Y, b.Z) * ChunkMesher.BlockSize };
            int levels = BuildingModels.Levels;
            for (int level = 0; level < levels; level++)
            {
                var (levelMesh, tris) = BuildingModels.MeshOf(_sim, b, at.Team, level, _material);
                if (levelMesh == null) continue;
                if (level == 0) d.Triangles = tris;
                holder.AddChild(new MeshInstance3D
                {
                    Mesh = levelMesh,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
                    VisibilityRangeBegin = level == 0 ? 0f : BuildingModels.LevelFrom[level],
                    VisibilityRangeEnd = level + 1 < levels ? BuildingModels.LevelFrom[level + 1] : 0f,
                });
            }
            if (holder.GetChildCount() == 0) { holder.Free(); return; }
            d.Mesh = holder;
            AddChild(holder);
            BuildingModels.Warm(_sim, b); // cut up ahead of the first stone that hits it
            return;
        }
        if (site) Scaffold(at, b);
        else Dress(at, b.Def.Id);
        if (kit.Out.Count == 0) return;
        var mesh = LowPolyPieces.ToMesh(kit.Out, new LowPolyMesher.Triangles(), _material);
        if (mesh == null) return;
        d.Triangles = kit.Out.Count / 3;
        d.Mesh = new MeshInstance3D
        {
            Mesh = mesh,
            Position = new Vector3(b.X, b.Y, b.Z) * ChunkMesher.BlockSize,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
        };
        AddChild(d.Mesh);
    }

    /// <summary>
    /// Where a building stands, for its dressing: its size, door and colour, and the world round it, all in blocks
    /// from its corner at its base level (the door is on the +z side, in the middle).
    /// </summary>
    public sealed class Place
    {
        private readonly VoxelWorld _world;
        public readonly Building B;
        public readonly DressingKit K;
        public readonly int W, D, H, DoorX;
        public readonly Color Team, Trim;
        public readonly uint Seed;

        public Place(VoxelWorld world, Building b, DressingKit kit)
        {
            _world = world;
            B = b;
            K = kit;
            W = b.Def.SizeX;
            D = b.Def.SizeZ;
            H = b.Def.WallHeight;
            DoorX = W / 2;
            Team = b.Owner >= 0 ? UnitRenderer.TeamColors[b.Owner & 7] : new Color(0.55f, 0.5f, 0.45f);
            Trim = new Color(0.95f, 0.85f, 0.5f);
            Seed = (uint)b.Id * 2654435761u;
        }

        public BlockType At(int x, int y, int z) => _world.Get(B.X + x, B.Y + y, B.Z + z);

        /// <summary>True if the building's block at (x, y, z) is standing.</summary>
        public bool Has(int x, int y, int z) => BlockInfo.IsSolid(At(x, y, z));

        /// <summary>
        /// The height of open ground at point (x, z) beside the building, from its base level (0 level with it,
        /// -1 a step down), or null where nothing can stand (a wall, water, a drop).
        /// </summary>
        public float? Ground(float x, float z)
        {
            int cx = (int)MathF.Floor(x), cz = (int)MathF.Floor(z);
            for (int dy = 0; dy >= -1; dy--)
            {
                var here = At(cx, dy, cz);
                var below = At(cx, dy - 1, cz);
                if (BlockInfo.IsSolid(here)) return null;
                if (here == BlockType.Water || below == BlockType.Water) return null;
                if (BlockInfo.IsSolid(below)) return dy;
            }
            return null;
        }

        /// <summary>The point (x, z) on the ground beside the building, if there is ground there.</summary>
        public bool Foot(float x, float z, out Vector3 foot)
        {
            var g = Ground(x, z);
            foot = new Vector3(x, g ?? 0, z);
            return g != null;
        }

        /// <summary>
        /// The top of the roof as drawn over the middle of the building (blocks above its base), or -1 if it is gone:
        /// a thatch or tiled roof an odd number of blocks across comes to its peak half a block up its top course, and
        /// a building with a look of its own has its roof drawn steeper (see <see cref="LowPolyBuildings.DrawnRoof"/>).
        /// </summary>
        public float RoofTop()
        {
            int cx = (W - 1) / 2, cz = (D - 1) / 2;
            for (int y = H + Math.Max(W, D); y >= H; y--)
                if (Has(cx, y, cz))
                {
                    var roof = B.Def.Roof;
                    if (roof is not (BlockType.Thatch or BlockType.RoofTile)) return y + 1;
                    float peak = Math.Min(W, D) % 2 == 1 ? y + 0.5f : y + 1;
                    bool styled = BuildingStyles.On && B.Look == BuildingLook.Standard && BuildingStyles.Of(B.Def.Id) != BuildingStyle.Plain;
                    return LowPolyBuildings.DrawnRoof(peak, H, styled);
                }
            return -1;
        }

        /// <summary>A hash for the k-th thing put down, so each building's are a little different.</summary>
        public uint Hash(int k) => DressingKit.Hash(Seed, (uint)k);
    }

    /// <summary>Scaffolding round a site: poles at the corners and along the sides, and boards at each level, up to the work so far.</summary>
    private static void Scaffold(Place p, Building b)
    {
        var blocks = b.Shape.Blocks;
        if (b.Placed <= 0 || blocks.Count == 0) return;
        int top = blocks[Math.Min(b.Placed, blocks.Count) - 1].Y + 1;
        if (top < 1) return;
        int levels = Math.Min(top, p.H);
        float hgt = levels + 0.9f;
        const float off = 0.32f;
        var k = p.K;
        // Poles every two blocks round the outside.
        var poles = new List<Vector3>();
        for (int x = 0; x <= p.W; x += 2)
        {
            poles.Add(new Vector3(Math.Min(x, p.W) + (x == 0 ? -off : x >= p.W ? off : 0), 0, -off));
            poles.Add(new Vector3(Math.Min(x, p.W) + (x == 0 ? -off : x >= p.W ? off : 0), 0, p.D + off));
        }
        for (int z = 2; z < p.D; z += 2)
        {
            poles.Add(new Vector3(-off, 0, z));
            poles.Add(new Vector3(p.W + off, 0, z));
        }
        poles.Add(new Vector3(p.W + off, 0, -off));
        poles.Add(new Vector3(p.W + off, 0, p.D + off));
        foreach (var at in poles)
        {
            var g = p.Ground(at.X, at.Z) ?? 0f;
            k.Rod(new Vector3(at.X, g, at.Z), new Vector3(at.X, hgt, at.Z), 0.05f, 5, DressingKit.Vary(DressingKit.Bark, p.Hash((int)(at.X * 7 + at.Z * 13))));
        }
        // Ledgers and boards at each level, and a brace up each side.
        for (int y = 1; y <= levels; y++)
        {
            float h = y - 0.05f;
            var c = DressingKit.Vary(DressingKit.Wood, p.Hash(100 + y), 0.12f);
            const float bw = 0.14f;
            k.Box(new Vector3(-off - bw, h, -off - bw), new Vector3(p.W + off + bw, h + 0.05f, -off + bw), c);
            k.Box(new Vector3(-off - bw, h, p.D + off - bw), new Vector3(p.W + off + bw, h + 0.05f, p.D + off + bw), c);
            k.Box(new Vector3(-off - bw, h, -off), new Vector3(-off + bw, h + 0.05f, p.D + off), c);
            k.Box(new Vector3(p.W + off - bw, h, -off), new Vector3(p.W + off + bw, h + 0.05f, p.D + off), c);
        }
        k.Beam(new Vector3(-off, 0.1f, -off - 0.05f), new Vector3(Math.Min(p.W, levels + 1f) - off, hgt - 0.2f, -off - 0.05f), 0.06f, DressingKit.Bark);
        k.Beam(new Vector3(p.W + off, 0.1f, p.D + off + 0.05f), new Vector3(p.W - Math.Min(p.W, levels + 1f) + off, hgt - 0.2f, p.D + off + 0.05f), 0.06f, DressingKit.Bark);
        // Timber and stone waiting by the site.
        if (p.Foot(p.W + 0.9f, p.D * 0.3f, out var pile)) k.Logs(pile, 1.3f, false, 2, 0.1f, p.Hash(7));
        if (p.Foot(-0.8f, p.D * 0.6f, out var stones)) k.Heap(stones, 0.35f, DressingKit.Stone, p.Hash(8), 5);
    }
}
