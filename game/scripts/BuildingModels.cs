using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;

namespace Rts.Game;

/// <summary>
/// Sculpted building models (issue #481): a kind of building with a model in <c>game/models/buildings</c> (made in
/// Blender by <c>scripts/restyle/buildings.py</c>) is drawn as that model once it is finished, in place of
/// its low-poly blocks: a fat thatch sagging along its ridge, bowed timbers, a leaning chimney, shutters in the
/// owner's colour. The blocks come back while it is a site and while it is taken down. One with blocks knocked out of
/// it, and one coming down, keeps its model, cut up by its blocks and drawn without what has gone (see
/// <c>BuildingModels.Parts.cs</c>), so the damage shows where it is and the building still looks like itself.
///
/// A look only, as the dressing is (see <see cref="BuildingDressing"/>, which draws the model): the rules still see
/// the blocks. <see cref="BuildingStyles"/> marks the modelled buildings so the chunk meshers leave out their blocks.
///
/// MSHC: "MSHC", an int32 triangle count, then per corner three float32 (x, y up, z in blocks from the building's
/// corner at its base level) and four bytes R, G, B, A: A 255 a plain colour, A 0 the owner's colour (R its shade),
/// A 128 glass that lights up at night,
/// A 160 fire that always glows (a furnace's mouth, a forge). Corners go counter-clockwise seen from outside.
/// </summary>
public static partial class BuildingModels
{
    /// <summary>Draw the models (--models=off keeps every building in blocks).</summary>
    public static bool On = true;

    /// <summary>How far the owner's colour on a model is drawn toward grey.</summary>
    private const float TeamMute = 0.45f;

    private sealed record Model(Vector3[] Corners, Color[] Colours)
    {
        /// <summary>The coarser versions, by level (see <see cref="Coarse"/>), made when first wanted.</summary>
        public readonly Model?[] Levels = new Model?[LevelCell.Length];
        /// <summary>How high it stands over each half block of its ground (see <see cref="RoofAt"/>), made when first wanted.</summary>
        public Dictionary<(int X, int Z), float>? Tops;
    }

    /// <summary>
    /// Levels of detail (issue #481's models in big towns): a model further than <see cref="LevelFrom"/>[k] metres from the
    /// camera is drawn with its corners snapped to a grid of <see cref="LevelCell"/>[k] blocks, the triangles that
    /// fold away left out. Half a cell is at most a pixel or two from that far, so the look is the same; the shingles,
    /// planks and stones of a roof or wall merge into it. Level 0 is the model as made. --model-lod=off draws every
    /// model as made.
    /// </summary>
    public static readonly float[] LevelFrom = { 0f, 80f, 160f };
    private static readonly float[] LevelCell = { 0f, 0.25f, 0.5f };
    public static bool Lod = true;
    public static int Levels => Lod ? LevelFrom.Length : 1;

    // Meshes made, shared by every building of a kind and owner's colour: (model, colour, level).
    private static readonly Dictionary<(string Model, Color Team, int Level), (ArrayMesh? Mesh, int Triangles)> _meshes = new();

    /// <summary>Kinds of mesh made and shared so far, for <c>print</c> and the benchmark.</summary>
    public static int SharedMeshes { get { lock (_lock) return _meshes.Count; } }

    private static readonly Dictionary<string, Model?> _models = new();
    private static readonly object _lock = new();

    /// <summary>
    /// Whether <paramref name="b"/> is drawn as its model: finished, in its own shape (not one of the Deepfolk's
    /// hive mounds, unless it was a mound already, as a great work in the shape of a mound is), with a model. One
    /// with blocks knocked out of it is drawn as the model with those blocks' share of it gone (see
    /// <see cref="Broken"/>), so the damage shows where it is and the building still looks like itself.
    /// </summary>
    public static bool Shows(Simulation sim, Building b) =>
        On && BuildingDressing.On && BuildingStyles.On && LowPolyBuildings.On && ChunkRenderer.LowPoly && b.Active && !b.Salvaging
        && ReferenceEquals(b.Shape, b.Def) && ModelOf(sim, b) != null;

    /// <summary>
    /// Whether <paramref name="b"/>, drawn as its model (see <see cref="Shows"/>), is drawn cut up by its blocks (see
    /// <see cref="Parts"/>) rather than as the model whole: once any block of it has gone.
    /// </summary>
    public static bool Broken(Building b) => AlwaysCut || b.Lost > 0;

    /// <summary>
    /// Draw every model cut up by its blocks, a whole building's too (--models=cut): a picture taken so shows what
    /// the cutting leaves out or adds, set beside the same picture of the models whole.
    /// </summary>
    public static bool AlwaysCut;

    /// <summary>
    /// Cut the models up as they were sculpted, with nothing done to make a cut-up model look like the whole one
    /// (--models=cut-keep): the skin nobody can see while a building is whole kept, every triangle drawn from
    /// behind too, and the room closed off wherever skin stands round it. A picture taken so, set beside one with
    /// --models=cut, shows what those three leave out.
    /// </summary>
    public static bool AsSculpted;

    /// <summary>
    /// The model <paramref name="b"/> is drawn as: its owner's faction's own (<c>ID.FACTION.msh.gz</c>, the Elves'
    /// house grown of living wood, the Dwarves' cut into stone) if there is one, else the kind's (<c>ID.msh.gz</c>).
    /// </summary>
    private static Model? ModelOf(Simulation sim, Building b) => NameOf(sim, b) is { } name ? Get(name) : null;

    /// <summary>The file name (without its extension) of the model <paramref name="b"/> is drawn as, or null if none.</summary>
    private static string? NameOf(Simulation sim, Building b) => NameOf(sim, b.Def, b.Owner);

    private static string? NameOf(Simulation sim, BuildingDef def, int owner)
    {
        string faction = owner >= 0 ? sim.FactionOf(owner).Id : "";
        if (faction.Length > 0 && Get($"{def.Id}.{faction}") != null) return $"{def.Id}.{faction}";
        return Get(def.Id) != null ? def.Id : null;
    }

    /// <summary>
    /// The mesh of <paramref name="building"/>'s model at a level of detail, in its owner's colour <paramref name="team"/>,
    /// with its triangle count: made once for each model, colour and level, and shared (null if there is no model).
    /// </summary>
    public static (ArrayMesh? Mesh, int Triangles) MeshOf(Simulation sim, Building building, Color team, int level, Material material)
    {
        if (NameOf(sim, building) is not { } name) return (null, 0);
        var key = (name, team, level);
        lock (_lock)
            if (_meshes.TryGetValue(key, out var made)) return made;
        var m = Get(name)!;
        if (level > 0) m = Coarse(m, level);
        var kit = new DressingKit();
        Draw(kit, m, team);
        var mesh = kit.Out.Count > 0 ? LowPolyPieces.ToMesh(kit.Out, new LowPolyMesher.Triangles(), material) : null;
        var result = (mesh, kit.Out.Count / 3);
        lock (_lock) _meshes[key] = result;
        return result;
    }

    /// <summary>
    /// Model m at level of detail <paramref name="level"/>: every corner snapped to the level's grid, the triangles
    /// that fold flat onto a line or a point left out, and of those that come out the same (the same corners, wound the
    /// same way) only the first kept. The colours stay each triangle's own.
    /// </summary>
    private static Model Coarse(Model m, int level)
    {
        lock (_lock)
            if (m.Levels[level] is { } done) return done;
        float cell = LevelCell[level];
        var corners = new List<Vector3>(m.Corners.Length / 2);
        var colours = new List<Color>(m.Corners.Length / 2);
        var seen = new HashSet<(Vector3I, Vector3I, Vector3I)>();
        Vector3I Snap(Vector3 v) => new(Mathf.RoundToInt(v.X / cell), Mathf.RoundToInt(v.Y / cell), Mathf.RoundToInt(v.Z / cell));
        var c = m.Corners;
        for (int i = 0; i + 2 < c.Length; i += 3)
        {
            var (a, b, d) = (Snap(c[i]), Snap(c[i + 1]), Snap(c[i + 2]));
            if (a == b || b == d || a == d) continue;
            // Flat onto a line: no area left.
            var cross = ((Vector3)(b - a)).Cross((Vector3)(d - a));
            if (cross.LengthSquared() < 1e-6f) continue;
            // The same triangle wound the same way, whichever corner it starts from.
            var key = Smallest(a, b, d);
            if (!seen.Add(key)) continue;
            corners.Add((Vector3)a * cell); corners.Add((Vector3)b * cell); corners.Add((Vector3)d * cell);
            for (int k = 0; k < 3; k++) colours.Add(m.Colours[i + k]);
        }
        var coarse = new Model(corners.ToArray(), colours.ToArray());
        lock (_lock) m.Levels[level] = coarse;
        return coarse;
    }

    /// <summary>
    /// How high over its floor, in blocks, the roof of <paramref name="b"/>'s model is at a point <paramref name="x"/>,
    /// <paramref name="z"/> columns in from its corner, or null if it is not drawn as a model: where flames stand on it.
    /// A chimney or a finial there does not count, being narrower than what is round it.
    /// </summary>
    public static float? RoofAt(Simulation sim, Building b, float x, float z)
    {
        if (!Shows(sim, b) || ModelOf(sim, b) is not { } m) return null;
        var tops = m.Tops ??= TopsOf(m);
        Span<float> round = stackalloc float[9];
        int n = 0;
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
            if (tops.TryGetValue((Mathf.FloorToInt(x * 2f) + dx, Mathf.FloorToInt(z * 2f) + dz), out float top)) round[n++] = top;
        if (n == 0) return null;
        round = round[..n];
        round.Sort();
        return round[n / 2];
    }

    // The highest the model's triangles are over the middle of each half block they cover.
    private static Dictionary<(int X, int Z), float> TopsOf(Model m)
    {
        var tops = new Dictionary<(int X, int Z), float>();
        var c = m.Corners;
        for (int i = 0; i + 2 < c.Length; i += 3)
        {
            var (a, b, d) = (c[i], c[i + 1], c[i + 2]);
            float area = (b.X - a.X) * (d.Z - a.Z) - (d.X - a.X) * (b.Z - a.Z);
            if (Mathf.Abs(area) < 1e-5f) continue;
            int x0 = Mathf.CeilToInt(Mathf.Min(a.X, Mathf.Min(b.X, d.X)) * 2f - 0.5f), x1 = Mathf.FloorToInt(Mathf.Max(a.X, Mathf.Max(b.X, d.X)) * 2f - 0.5f);
            int z0 = Mathf.CeilToInt(Mathf.Min(a.Z, Mathf.Min(b.Z, d.Z)) * 2f - 0.5f), z1 = Mathf.FloorToInt(Mathf.Max(a.Z, Mathf.Max(b.Z, d.Z)) * 2f - 0.5f);
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                float px = x * 0.5f + 0.25f - a.X, pz = z * 0.5f + 0.25f - a.Z;
                float u = (px * (d.Z - a.Z) - (d.X - a.X) * pz) / area, v = ((b.X - a.X) * pz - px * (b.Z - a.Z)) / area;
                if (u < 0f || v < 0f || u + v > 1f) continue;
                float y = a.Y + u * (b.Y - a.Y) + v * (d.Y - a.Y);
                if (!tops.TryGetValue((x, z), out float top) || y > top) tops[(x, z)] = y;
            }
        }
        return tops;
    }

    // The triangle's corners turned round (keeping its winding) to start from the least.
    private static (Vector3I, Vector3I, Vector3I) Smallest(Vector3I a, Vector3I b, Vector3I c)
    {
        static bool Less(Vector3I p, Vector3I q) => p.X != q.X ? p.X < q.X : p.Y != q.Y ? p.Y < q.Y : p.Z < q.Z;
        if (Less(b, a) && !Less(c, b)) return (b, c, a);
        if (Less(c, a) && Less(c, b)) return (c, a, b);
        return (a, b, c);
    }

    /// <summary>Kinds of building with a model, for <c>print</c>.</summary>
    public static int Kinds
    {
        get
        {
            lock (_lock)
            {
                int n = 0;
                foreach (var m in _models.Values) if (m != null) n++;
                return n;
            }
        }
    }

    private static Model? Get(string id)
    {
        lock (_lock)
        {
            if (_models.TryGetValue(id, out var m)) return m;
            m = Load($"res://models/buildings/{id}.msh.gz");
            _models[id] = m;
            return m;
        }
    }

    private static Model? Load(string path)
    {
        if (!Godot.FileAccess.FileExists(path)) return null;
        var bytes = Godot.FileAccess.GetFileAsBytes(path);
        if (bytes.Length == 0) return null;
        byte[] data;
        using (var gz = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress))
        using (var all = new MemoryStream())
        {
            gz.CopyTo(all);
            data = all.ToArray();
        }
        if (data.Length < 8 || data[0] != 'M' || data[1] != 'S' || data[2] != 'H' || data[3] != 'C')
        {
            GD.PrintErr($"Building model {path} is not an MSHC file");
            return null;
        }
        int n = BitConverter.ToInt32(data, 4) * 3;
        const int corner = 16;
        if (n <= 0 || data.Length < 8 + n * corner) return null;
        var corners = new Vector3[n];
        var colours = new Color[n];
        for (int i = 0; i < n; i++)
        {
            int o = 8 + i * corner;
            corners[i] = new Vector3(BitConverter.ToSingle(data, o), BitConverter.ToSingle(data, o + 4), BitConverter.ToSingle(data, o + 8));
            colours[i] = Color.Color8(data[o + 12], data[o + 13], data[o + 14], data[o + 15]);
        }
        return new Model(corners, colours);
    }

    /// <summary>Adds the model of <paramref name="building"/> (see <see cref="ModelOf"/>) to <paramref name="kit"/>, its owner's colour <paramref name="team"/>.</summary>
    public static void Draw(DressingKit kit, Simulation sim, Building building, Color team)
    {
        if (ModelOf(sim, building) is { } m) Draw(kit, m, team);
    }

    private static void Draw(DressingKit kit, Model m, Color team)
    {
        team = Muted(team);
        var c = m.Corners;
        for (int i = 0; i + 2 < c.Length; i += 3)
        {
            var (a, b, d) = (c[i], c[i + 1], c[i + 2]);
            var outward = (b - a).Cross(d - a);
            var raw = m.Colours[i];
            var col = raw.A8 switch
            {
                0 => new Color(team.R * raw.R, team.G * raw.R, team.B * raw.R),
                128 => DressingKit.NightGlow(new Color(raw.R, raw.G, raw.B)),
                160 => DressingKit.Glow(new Color(raw.R, raw.G, raw.B)),
                _ => new Color(raw.R, raw.G, raw.B),
            };
            kit.Tri(a, b, d, outward, col);
        }
    }
}
