using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;

namespace Rts.Game;

/// <summary>How a building's timber walls are finished (see <see cref="BuildingStyles"/>).</summary>
public enum WallFinish : byte
{
    /// <summary>Boards in three shades (the plain look).</summary>
    Boards,
    /// <summary>Whitewashed plaster in a dark timber frame with braces: half-timbering.</summary>
    Plaster,
    /// <summary>Round logs laid one on another, like a cabin.</summary>
    Logs,
    /// <summary>Boards weathered silver-grey by the sea and the rain.</summary>
    Weathered,
    /// <summary>Boards stained near black.</summary>
    Stained,
}

/// <summary>The colours of a building's thatch or tiles.</summary>
public enum RoofPalette : byte
{
    Standard,
    /// <summary>Old thatch, darker, going green with moss.</summary>
    MossyThatch,
    /// <summary>Blue-grey slates (for tiled roofs).</summary>
    Slate,
    /// <summary>Copper gone green (for tiled roofs).</summary>
    Copper,
    /// <summary>Pale yellow-brown tiles.</summary>
    Ochre,
    /// <summary>Near-black glazed tiles.</summary>
    Black,
}

/// <summary>
/// The look of one building's walls and roof: its finish, its roof's colours and form. A gable roof runs its ridge
/// the whole length of the building along <see cref="GableAlongX"/> (x) or z, with upright gable ends, where the rules'
/// stepped roof steps in from all four sides (a hip roof).
/// </summary>
public readonly record struct BuildingStyle(WallFinish Finish, RoofPalette Roof, bool Gable, bool GableAlongX)
{
    public static readonly BuildingStyle Plain = new(WallFinish.Boards, RoofPalette.Standard, false, false);
}

/// <summary>
/// Which building each block belongs to, for the low-poly walls and roofs (<see cref="LowPolyBuildings"/>), so each
/// kind of building can have its own finish and roof (issue #481): half-timbered houses and halls under gable
/// roofs, log-built barracks and lodges, barn-roofed storehouses gable end on to the street, slate, copper and
/// ochre tiles, mossy thatch. The rules lay every building the same way; this is a look only.
///
/// Kept from the main thread (<see cref="Update"/>) and read by the chunk meshers on their threads: the map is
/// built anew whenever the buildings change and swapped in whole, and the chunks of a building whose look changed
/// are drawn again.
/// </summary>
public static class BuildingStyles
{
    /// <summary>Give buildings their own looks (--styles=off draws them all plain).</summary>
    public static bool On = true;

    /// <summary>A building as the meshers see it: its footprint, base, wall height and look.</summary>
    /// <param name="Modelled">Drawn as its sculpted model (see <see cref="BuildingModels"/>): its blocks are left out.</param>
    public readonly record struct Entry(int X, int Y, int Z, int W, int D, int H, BlockType Roof, BuildingStyle Style, bool Modelled = false)
    {
        /// <summary>Whether a gable roof's ridge runs along x: along the longer side, or as the style says on a square one.</summary>
        public bool AlongX => W != D ? W > D : Style.GableAlongX;

        /// <summary>Courses of roof the rules lay (see <see cref="BuildingDef.BuildTemplate"/>).</summary>
        public int Layers => (Math.Min(W, D) + 1) / 2;
    }

    private static Dictionary<long, Entry> _columns = new();
    private static HashSet<long> _gableChunks = new();
    private static long _key = long.MinValue;
    private static readonly Dictionary<int, Entry> _byId = new();

    private static long Column(int x, int z) => ((long)x << 32) | (uint)z;

    /// <summary>
    /// Whether the block at (x, y, z) belongs to a building drawn as its model (see <see cref="BuildingModels"/>),
    /// so it is left out of the chunk.
    /// </summary>
    public static bool Modelled(int x, int y, int z) =>
        At(x, z, out var e) && e.Modelled && y >= e.Y && y <= e.Y + e.H + Math.Max(e.W, e.D) + 1;

    /// <summary>The building over column (x, z), if any (only ones with a look of their own).</summary>
    public static bool At(int x, int z, out Entry e)
    {
        e = default;
        return On && _columns.TryGetValue(Column(x, z), out e);
    }

    /// <summary>
    /// Whether chunk (cx, cy, cz) holds any of a gable roof, so it is drawn even if every block of its own there is
    /// the gable's filling (see <see cref="LowPolyBuildings"/>).
    /// </summary>
    public static bool GableIn(int cx, int cy, int cz) => On && _gableChunks.Contains(ChunkKey(cx, cy, cz));

    private static long ChunkKey(int cx, int cy, int cz) => ((long)(cx & 0xFFFFF) << 40) | ((long)(cy & 0xFFFFF) << 20) | (uint)(cz & 0xFFFFF);

    /// <summary>The look of a kind of building, by its id in data/buildings.json.</summary>
    public static BuildingStyle Of(string id) => id switch
    {
        "house" => new(WallFinish.Plaster, RoofPalette.Standard, true, true),
        "large_house" => new(WallFinish.Plaster, RoofPalette.MossyThatch, true, true),
        "manor" => new(WallFinish.Plaster, RoofPalette.Slate, false, false),
        "town_hall" => new(WallFinish.Plaster, RoofPalette.Standard, true, true),
        "great_hall" => new(WallFinish.Plaster, RoofPalette.Standard, false, false),
        "castle_keep" => new(WallFinish.Boards, RoofPalette.Slate, false, false),
        "citadel" => new(WallFinish.Boards, RoofPalette.Slate, false, false),
        "storehouse" => new(WallFinish.Boards, RoofPalette.Ochre, true, false),
        "warehouse" => new(WallFinish.Stained, RoofPalette.Standard, true, false),
        "barracks" => new(WallFinish.Logs, RoofPalette.Slate, true, true),
        "great_barracks" => new(WallFinish.Logs, RoofPalette.Slate, false, false),
        "fortress" => new(WallFinish.Logs, RoofPalette.Standard, false, false),
        "siege_workshop" => new(WallFinish.Stained, RoofPalette.MossyThatch, true, false),
        "dock" => new(WallFinish.Weathered, RoofPalette.Standard, true, false),
        "sawmill" => new(WallFinish.Logs, RoofPalette.Standard, true, true),
        "mason_yard" => new(WallFinish.Boards, RoofPalette.Ochre, true, true),
        "shrine" => new(WallFinish.Boards, RoofPalette.Copper, false, false),
        "sanctum" => new(WallFinish.Boards, RoofPalette.Copper, false, false),
        "quarry" => new(WallFinish.Weathered, RoofPalette.MossyThatch, true, true),
        "fishing_hut" => new(WallFinish.Weathered, RoofPalette.Standard, true, true),
        "forester_lodge" => new(WallFinish.Logs, RoofPalette.MossyThatch, true, true),
        "hunting_lodge" => new(WallFinish.Logs, RoofPalette.Standard, true, false),
        "listening_post" => new(WallFinish.Logs, RoofPalette.MossyThatch, true, true),
        "field_hospital" => new(WallFinish.Plaster, RoofPalette.Standard, true, true),
        "market" => new(WallFinish.Plaster, RoofPalette.Standard, true, false),
        "crystal_lens" => new(WallFinish.Boards, RoofPalette.Copper, false, false),
        "wolf_lodge" => new(WallFinish.Logs, RoofPalette.MossyThatch, true, false),
        "hall_of_legends" => new(WallFinish.Boards, RoofPalette.Copper, false, false),
        "moonless_shrine" => new(WallFinish.Stained, RoofPalette.Black, true, true),
        _ => BuildingStyle.Plain,
    };

    /// <summary>
    /// Rebuilds the map when the buildings change, and has <paramref name="markDirty"/> draw again the chunks (by
    /// chunk coordinates) of each building that came, went or changed.
    /// </summary>
    public static void Update(Simulation sim, Action<int, int, int> markDirty)
    {
        if (!On) return;
        long key = 17;
        foreach (var b in sim.Buildings.All)
        {
            unchecked
            {
                key = key * 31 + b.Id;
                key = key * 31 + b.X * 7919 + b.Z * 104729 + b.Y;
                key = key * 31 + b.Def.Id.GetHashCode();
                key = key * 31 + (int)b.Look;
                key = key * 31 + (BuildingModels.Shows(sim, b) ? 1 : 0);
            }
        }
        // What still stands of a building that has fallen keeps its look until the last of it is down.
        foreach (var w in sim.Physics.Wrecks)
            unchecked { key = key * 31 + w.Id * 7919 + 13; }
        if (key == _key) return;
        _key = key;
        var now = new Dictionary<int, Entry>();
        var columns = new Dictionary<long, Entry>();
        var gables = new HashSet<long>();
        foreach (var b in sim.Buildings.All)
        {
            bool modelled = BuildingModels.Shows(sim, b);
            if (b.Look != BuildingLook.Standard && !modelled) continue;
            var style = Of(b.Def.Id);
            if (style == BuildingStyle.Plain && !modelled) continue;
            var e = new Entry(b.X, b.Y, b.Z, b.Def.SizeX, b.Def.SizeZ, b.Def.WallHeight, b.Def.Roof, style, modelled);
            now[b.Id] = e;
            if (style.Gable && !modelled) Chunks(e, (cx, cy, cz) => gables.Add(ChunkKey(cx, cy, cz)));
            for (int z = b.Z; z < b.Z + e.D; z++)
            for (int x = b.X; x < b.X + e.W; x++)
                columns[Column(x, z)] = e;
        }
        foreach (var w in sim.Physics.Wrecks)
        {
            var src = w.Source;
            if (now.ContainsKey(src.Building)) continue;
            bool modelled = BuildingModels.PartsOf(sim, src) != null;
            if (src.Look != BuildingLook.Standard && !modelled) continue;
            var style = Of(src.Def.Id);
            if (style == BuildingStyle.Plain && !modelled) continue;
            // Under the building's own id, so the chunks it stood in are not drawn again for nothing as it falls.
            var e = new Entry(src.X, src.Y, src.Z, src.Def.SizeX, src.Def.SizeZ, src.Def.WallHeight, src.Def.Roof, style, modelled);
            now[src.Building] = e;
            if (style.Gable && !modelled) Chunks(e, (cx, cy, cz) => gables.Add(ChunkKey(cx, cy, cz)));
            for (int z = src.Z; z < src.Z + e.D; z++)
            for (int x = src.X; x < src.X + e.W; x++)
                columns.TryAdd(Column(x, z), e);
        }
        _columns = columns;
        _gableChunks = gables;
        // Draw again what changed: buildings gone, new, or not as they were.
        foreach (var (id, e) in _byId)
            if (!now.TryGetValue(id, out var was) || was != e) Dirty(e, markDirty);
        foreach (var (id, e) in now)
            if (!_byId.TryGetValue(id, out var was) || was != e) Dirty(e, markDirty);
        _byId.Clear();
        foreach (var (id, e) in now) _byId[id] = e;
    }

    private static void Dirty(Entry e, Action<int, int, int> markDirty) => Chunks(e, markDirty);

    private static void Chunks(Entry e, Action<int, int, int> each)
    {
        int s = VoxelWorld.ChunkSize;
        int top = e.Y + e.H + Math.Max(e.W, e.D) + 1;
        for (int cy = Math.Max(0, e.Y - 1) / s; cy <= top / s; cy++)
        for (int cz = Math.Max(0, e.Z - 1) / s; cz <= (e.Z + e.D) / s; cz++)
        for (int cx = Math.Max(0, e.X - 1) / s; cx <= (e.X + e.W) / s; cx++)
            each(cx, cy, cz);
    }

    /// <summary>Forgets every building (a new match).</summary>
    public static void Clear()
    {
        _columns = new();
        _gableChunks = new();
        _byId.Clear();
        _key = long.MinValue;
    }

    // --- Colours -------------------------------------------------------------------------------------------

    public static readonly Color PlasterColour = new(0.88f, 0.84f, 0.74f);
    public static readonly Color FrameColour = new(0.26f, 0.17f, 0.11f);
    public static readonly Color[] LogShades = { new(0.5f, 0.36f, 0.22f), new(0.45f, 0.31f, 0.19f), new(0.55f, 0.4f, 0.25f) };
    public static readonly Color[] WeatheredShades = { new(0.56f, 0.54f, 0.5f), new(0.5f, 0.48f, 0.45f), new(0.62f, 0.6f, 0.55f) };
    public static readonly Color[] StainedShades = { new(0.24f, 0.17f, 0.13f), new(0.2f, 0.14f, 0.11f), new(0.28f, 0.2f, 0.15f) };
}
