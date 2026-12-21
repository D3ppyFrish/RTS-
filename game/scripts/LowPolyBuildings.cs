using System;
using Godot;
using Rts.Sim;

namespace Rts.Game;

/// <summary>
/// The low-poly look of the town's common buildings, to go with the low-poly ground, trees and units (see
/// <see cref="ChunkRenderer.LowPoly"/>): timber walls (<see cref="BlockType.Planks"/>), doors, and thatch and
/// tiled roofs are drawn as a few flat-shaded faces each instead of fine voxels. The rules still run on whole
/// blocks; only how they are drawn changes, so a building still goes up course by course, burns and is
/// knocked apart block by block, and the shapes below follow whatever blocks are left.
///
/// <list type="bullet">
/// <item>Roofs: the stepped roof the rules lay (each course a block in from the one under it) is drawn as true
/// slopes. Each top corner of a roof block is high (the top of the block) where roof goes on above it, or the
/// roof runs on level all round it, and low (its foot) otherwise, and the top is split so that hips and ridges
/// fold the right way. The bottom course overhangs the walls a little, with a slanted soffit under it, and the
/// thatch or tiles are shaded a facet at a time.</item>
/// <item>Timber walls: boards in three bands of shade, posts at the corners and at every other block, a sill
/// and a top beam, and on the outside (not the room's side) windows with shutters and glass that lights up at
/// night (<see cref="ChunkMesher.WindowMark"/>).</item>
/// <item>Doors: a plank door set back in a timber frame, with iron bands.</item>
/// </list>
///
/// Bridges, floors, ladders, living walls and hive mouths are in LowPolyBuildings.More.cs. Anything else still uses fine voxels (<see cref="Rts.Sim.Meshing.StructureMesher"/>).
/// Thread-safe and touches no Godot objects but plain structs.
/// </summary>
public static partial class LowPolyBuildings
{
    /// <summary>Draw these buildings low-poly (--buildings=voxel turns it off). Only with the low-poly ground.</summary>
    public static bool On = true;

    private const int S = VoxelWorld.ChunkSize, P = VoxelWorld.PaddedSize;

    /// <summary>How far a roof's bottom course reaches out past the wall under it, and drops (blocks).</summary>
    private const float Overhang = 0.28f;

    /// <summary>How far a roof's corners are nudged up or down (blocks), so a roof is not one flat sheet.</summary>
    private const float RoofJitter = 0.015f;

    /// <summary>Blocks drawn here rather than in fine voxels.</summary>
    public static bool IsLowPoly(BlockType t) => t is BlockType.Planks or BlockType.Door or BlockType.Thatch or BlockType.RoofTile
        or BlockType.StoneBrick or BlockType.Rampart or BlockType.Palisade or BlockType.Trestle or BlockType.Gate
        or BlockType.Floor or BlockType.Ladder or BlockType.Livewood;

    private static bool IsRoof(BlockType t) => t is BlockType.Thatch or BlockType.RoofTile;
    private static bool IsTimberWall(BlockType t) => t is BlockType.Planks or BlockType.Door;

    private static int Pad(int x, int y, int z) => ((y + 1) * P + (z + 1)) * P + (x + 1);

    /// <summary>True if the padded chunk has any blocks of its own (not its border) drawn here.</summary>
    public static bool Has(ReadOnlySpan<BlockType> padded)
    {
        for (int y = 0; y < S; y++)
        for (int z = 0; z < S; z++)
        for (int x = 0; x < S; x++)
            if (IsLowPoly(padded[Pad(x, y, z)])) return true;
        return false;
    }

    /// <summary>Copies a padded chunk into <paramref name="dest"/> with every block drawn here made air.</summary>
    public static void Strip(ReadOnlySpan<BlockType> padded, Span<BlockType> dest)
    {
        for (int i = 0; i < padded.Length; i++)
            dest[i] = IsLowPoly(padded[i]) ? BlockType.Air : padded[i];
    }

    // Horizontal sides, numbered as quad faces: 0 +X, 1 -X, 4 +Z, 5 -Z (as StructureDetail has them).
    private static readonly int[] Sides = { 0, 1, 4, 5 };
    private static int DX(int d) => d == 0 ? 1 : d == 1 ? -1 : 0;
    private static int DZ(int d) => d == 4 ? 1 : d == 5 ? -1 : 0;

    /// <summary>
    /// Appends the flat-shaded triangles of chunk (cx, cy, cz)'s low-poly building blocks to
    /// <paramref name="output"/>, in chunk-local metres, from its padded copy.
    /// </summary>
    /// <remarks>
    /// <paramref name="draw"/>, if given, says which blocks (by their place in the world) to draw: the rest still
    /// shape their neighbours (a building ghost's blocks already put up, see <see cref="GhostRenderer"/>).
    /// </remarks>
    public static void Build(ReadOnlySpan<BlockType> padded, int cx, int cy, int cz, LowPolyMesher.Triangles output,
        Func<int, int, int, bool>? draw = null, bool styled = false)
    {
        var at = new Chunk(padded, cx * S, cy * S, cz * S, output, styled);
        for (int y = 0; y < S; y++)
        for (int z = 0; z < S; z++)
        for (int x = 0; x < S; x++)
        {
            var b = padded[Pad(x, y, z)];
            if (!IsLowPoly(b)) continue;
            if (draw != null && !draw(cx * S + x, cy * S + y, cz * S + z)) continue;
            if (at.Styled && BuildingStyles.Modelled(at.Wx + x, at.Wy + y, at.Wz + z)) continue;
            switch (b)
            {
                case BlockType.Thatch or BlockType.RoofTile: Roof(ref at, x, y, z, b); break;
                case BlockType.Door when InHive(ref at, x, y, z): HiveMouth(ref at, x, y, z); break;
                case BlockType.Door: Door(ref at, x, y, z); break;
                case BlockType.Planks when IsDeck(ref at, x, y, z): Deck(ref at, x, y, z); break;
                case BlockType.Planks: Wall(ref at, x, y, z); break;
                case BlockType.Floor: FloorBoards(ref at, x, y, z); break;
                case BlockType.Ladder: Rungs(ref at, x, y, z); break;
                case BlockType.Livewood: Livewood(ref at, x, y, z); break;
                case BlockType.StoneBrick: Stone(ref at, x, y, z); break;
                case BlockType.Rampart: Rampart(ref at, x, y, z); break;
                case BlockType.Palisade: Stakes(ref at, x, y, z); break;
                case BlockType.Trestle: Trestle(ref at, x, y, z); break;
                case BlockType.Gate: Gate(ref at, x, y, z); break;
            }
        }
        if (at.Styled && BuildingStyles.GableIn(cx, cy, cz))
            for (int z = 0; z < S; z++)
            for (int x = 0; x < S; x++)
            {
                if (!BuildingStyles.At(at.Wx + x, at.Wz + z, out var e) || !e.Style.Gable || e.Modelled) continue;
                for (int y = 0; y < S; y++)
                    if (Filled(ref at, x, y, z, out var roof)) Roof(ref at, x, y, z, roof);
            }
    }

    /// <summary>The chunk being built and where its triangles go.</summary>
    private ref struct Chunk
    {
        public readonly ReadOnlySpan<BlockType> Padded;
        public readonly int Wx, Wy, Wz;
        public readonly LowPolyMesher.Triangles Out;
        /// <summary>Whether buildings are drawn in their own looks (<see cref="BuildingStyles"/>): the world's chunks, not ghosts.</summary>
        public readonly bool Styled;
        /// <summary>Whether this is a chunk of the world (roofs drawn in rows), not a ghost or falling pieces.</summary>
        public readonly bool World;

        public Chunk(ReadOnlySpan<BlockType> padded, int wx, int wy, int wz, LowPolyMesher.Triangles output, bool world = false)
        {
            Padded = padded; Wx = wx; Wy = wy; Wz = wz; Out = output; World = world; Styled = world && BuildingStyles.On;
        }

        public BlockType At(int x, int y, int z) => Padded[Pad(x, y, z)];
        public bool Solid(int x, int y, int z) => BlockInfo.IsSolid(Padded[Pad(x, y, z)]);
    }

    // --- Roofs -------------------------------------------------------------------------------------------

    private static void Roof(ref Chunk c, int x, int y, int z, BlockType self)
    {
        // The four top corners, (0,0), (1,0), (0,1), (1,1) in (x, z) across the block.
        Span<Vector3> top = stackalloc Vector3[4];
        Span<bool> high = stackalloc bool[4];
        Span<bool> pushedX = stackalloc bool[4];
        Span<bool> pushedZ = stackalloc bool[4];
        Span<Vector3> atWall = stackalloc Vector3[4];
        // A gable-roofed building's roof (see LowPolyBuildings.Styles.cs).
        bool styled = StyleAt(ref c, x, z, out var style);
        bool g = styled && style.Style.Gable && c.Wy + y >= style.Y + style.H;
        var palette = styled ? style.Style.Roof : RoofPalette.Standard;
        for (int k = 0; k < 4; k++)
        {
            int ox = k & 1, oz = k >> 1;
            int dx = ox == 1 ? 1 : -1, dz = oz == 1 ? 1 : -1;
            // High where anything stands on the block or the blocks round that corner, or the roof runs on level
            // all round it (the middle of a top course).
            bool h = RoofSolid(ref c, g, x, y + 1, z) || RoofSolid(ref c, g, x + dx, y + 1, z) || RoofSolid(ref c, g, x, y + 1, z + dz)
                || RoofSolid(ref c, g, x + dx, y + 1, z + dz)
                || (RoofOn(ref c, g, x + dx, y, z) && RoofOn(ref c, g, x, y, z + dz) && RoofOn(ref c, g, x + dx, y, z + dz));
            high[k] = h;
            var p = new Vector3(x + ox, y + (h ? 1 : 0), z + oz);
            // The eaves: a low corner of a course that stands on a wall reaches out over the side it is open to.
            bool eaves = !h && RoofSolid(ref c, g, x, y - 1, z);
            bool px = eaves && !RoofSolid(ref c, g, x + dx, y, z) && !RoofSolid(ref c, g, x + dx, y - 1, z);
            bool pz = eaves && !RoofSolid(ref c, g, x, y, z + dz) && !RoofSolid(ref c, g, x, y - 1, z + dz);
            // At a gable end the roof reaches out level along the ridge instead of dropping.
            bool endX = g && GableEnd(ref c, style, x, z, dx > 0 ? 0 : 1) && !RoofSolid(ref c, g, x + dx, y, z);
            bool endZ = g && GableEnd(ref c, style, x, z, dz > 0 ? 4 : 5) && !RoofSolid(ref c, g, x, y, z + dz);
            if (endX) px = false;
            if (endZ) pz = false;
            pushedX[k] = px; pushedZ[k] = pz;
            if (px) p.X += dx * Overhang;
            if (pz) p.Z += dz * Overhang;
            if (px || pz) p.Y -= Overhang;
            else
            {
                uint hash = LowPolyMesher.Hash(c.Wx + x + ox, c.Wy + (int)p.Y, c.Wz + z + oz);
                p.Y += ((hash & 0xFF) / 255f - 0.5f) * 2f * RoofJitter;
            }
            atWall[k] = new Vector3(x + ox, Mathf.Max(p.Y, y), z + oz);
            if (endX) p.X += dx * GableOut;
            if (endZ) p.Z += dz * GableOut;
            top[k] = p;
        }
        // A styled building's roof is drawn steeper than the blocks it stands on (see Pitch).
        float roofBase = styled ? style.Y + style.H - c.Wy : float.NaN;
        if (styled)
            for (int k = 0; k < 4; k++)
            {
                top[k] = Steep(top[k], roofBase);
                atWall[k] = Steep(atWall[k], roofBase);
            }

        uint seed = LowPolyMesher.Hash(c.Wx + x, c.Wy + y, c.Wz + z);
        // The top: split along the diagonal through the odd corner out, so a hip or valley folds along it.
        int highs = 0;
        for (int k = 0; k < 4; k++) if (high[k]) highs++;
        bool alongMain; // the diagonal (0,0)-(1,1)
        if (highs == 1 || highs == 3)
        {
            bool odd = highs == 1;
            alongMain = high[0] == odd || high[3] == odd;
        }
        else alongMain = true;
        // (Its top course may stand over the room, on nothing: the rules lay each course as only the ring the next does not cover.)
        bool summit = highs == 0 && !RoofSolid(ref c, g, x, y + 1, z)
            && !pushedX[0] && !pushedX[1] && !pushedX[2] && !pushedX[3] && !pushedZ[0] && !pushedZ[1] && !pushedZ[2] && !pushedZ[3];
        if (summit)
        {
            // The top course of a roof an odd number of blocks across: a ridge (or a point) half a block up, so the
            // roof comes to a peak instead of a flat strip.
            Summit(ref c, g, style, x, y, z, top, atWall, self, seed, palette, roofBase);
            if (!RoofSolid(ref c, g, x, y - 1, z))
                Quad(c.Out, new Vector3(x, y, z), new Vector3(x + 1, y, z), new Vector3(x + 1, y, z + 1), new Vector3(x, y, z + 1),
                    Vector3.Down, Shaded(Soffit(self), seed, 0.05f));
            return;
        }
        if (highs > 0 || !RoofSolid(ref c, g, x, y + 1, z))
        {
            if (alongMain)
            {
                RoofTri(ref c, top[0], top[1], top[3], self, seed, palette);
                RoofTri(ref c, top[0], top[3], top[2], self, seed >> 8, palette);
            }
            else
            {
                RoofTri(ref c, top[0], top[1], top[2], self, seed, palette);
                RoofTri(ref c, top[1], top[3], top[2], self, seed >> 8, palette);
            }
            if (!RoofSolid(ref c, g, x, y + 1, z)) RidgeCaps(ref c, g, x, y, z, high, top, self, palette);
        }

        // The sides: open sides up to the corners' heights, or under the eaves a soffit back to the wall.
        foreach (int d in Sides)
        {
            int dx = DX(d), dz = DZ(d);
            if (RoofSolid(ref c, g, x + dx, y, z + dz)) continue;
            var (k1, k2) = SideCorners(d);
            var out3 = new Vector3(dx, 0, dz);
            var b1 = Steep(BottomCorner(x, y, z, k1), roofBase);
            var b2 = Steep(BottomCorner(x, y, z, k2), roofBase);
            if (g && GableEnd(ref c, style, x, z, d))
            {
                GableFace(ref c, style, x, y, z, d, b1, b2, atWall[k1], atWall[k2], top[k1], top[k2], self, seed);
                continue;
            }
            bool p1 = d < 2 ? pushedX[k1] : pushedZ[k1], p2 = d < 2 ? pushedX[k2] : pushedZ[k2];
            var under = Shaded(Soffit(self), seed, 0.06f);
            if (p1 && p2)
            {
                Quad(c.Out, top[k1], top[k2], b2, b1, out3 + Vector3.Down, under);
                if (c.World) Fascia(ref c, top[k1], top[k2], out3, self, seed);
                continue;
            }
            var col = Shaded(Gable(self), seed >> 4, 0.08f);
            Quad(c.Out, b1, b2, top[k2], top[k1], out3, col);
        }
        if (!RoofSolid(ref c, g, x, y - 1, z))
            Quad(c.Out, new Vector3(x, y, z), new Vector3(x + 1, y, z), new Vector3(x + 1, y, z + 1), new Vector3(x, y, z + 1),
                Vector3.Down, Shaded(Soffit(self), seed, 0.05f));
    }

    /// <summary>The two top corners (see <see cref="Roof"/>) along side <paramref name="d"/>.</summary>
    private static (int, int) SideCorners(int d) => d switch
    {
        0 => (1, 3),
        1 => (0, 2),
        4 => (2, 3),
        _ => (0, 1),
    };

    private static Vector3 BottomCorner(int x, int y, int z, int k) => new(x + (k & 1), y, z + (k >> 1));

    private static void RoofTri(ref Chunk c, Vector3 a, Vector3 b, Vector3 d, BlockType roof, uint hash, RoofPalette palette = RoofPalette.Standard)
    {
        if (!c.World)
        {
            // Building ghosts and falling pieces: one colour a facet.
            var plain = Shaded(RoofColour(roof, hash, palette), hash >> 12, 0.04f);
            Tri(c.Out, a, b, d, Vector3.Up, plain);
            return;
        }
        RoofRows(ref c, a, b, d, roof, palette);
    }

    private static Color RoofColour(BlockType roof, uint hash)
    {
        int pick = (int)(hash % 5);
        if (roof == BlockType.StoneBrick)
            return pick < 3 ? new Color(0.42f, 0.43f, 0.46f) : new Color(0.36f, 0.37f, 0.4f);
        if (roof == BlockType.RoofTile)
            return pick switch
            {
                0 or 1 => new Color(0.6f, 0.29f, 0.21f),
                2 or 3 => new Color(0.55f, 0.26f, 0.19f),
                _ => new Color(0.65f, 0.34f, 0.24f),
            };
        return pick switch
        {
            0 or 1 => new Color(0.74f, 0.61f, 0.33f),
            2 or 3 => new Color(0.67f, 0.54f, 0.28f),
            _ => new Color(0.8f, 0.69f, 0.41f),
        };
    }

    private static Color Soffit(BlockType roof) =>
        roof == BlockType.StoneBrick ? new Color(0.3f, 0.3f, 0.31f) : roof == BlockType.RoofTile ? new Color(0.36f, 0.24f, 0.15f) : new Color(0.52f, 0.42f, 0.24f);

    private static Color Gable(BlockType roof) =>
        roof == BlockType.StoneBrick ? new Color(0.5f, 0.49f, 0.46f) : roof == BlockType.RoofTile ? new Color(0.55f, 0.26f, 0.18f) : new Color(0.7f, 0.58f, 0.31f);

    // --- Timber walls ------------------------------------------------------------------------------------

    private static readonly Color Timber = new(0.36f, 0.23f, 0.13f);
    private static readonly Color TimberDark = new(0.27f, 0.17f, 0.1f);
    private static readonly Color[] Boards = { new(0.58f, 0.42f, 0.26f), new(0.51f, 0.36f, 0.21f), new(0.64f, 0.48f, 0.3f) };
    private static readonly Color Glass = new(0.14f, 0.2f, 0.28f);
    private static readonly Color ShutterColour = new(0.27f, 0.4f, 0.34f);
    private static readonly Color Iron = new(0.22f, 0.22f, 0.24f);
    private static readonly Color DoorA = new(0.42f, 0.27f, 0.14f), DoorB = new(0.35f, 0.22f, 0.11f);

    /// <summary>
    /// Whether side <paramref name="d"/> of a wall block faces into a building's room rather than out: there is
    /// floor below the open space beside it.
    /// </summary>
    private static bool Inside(ref Chunk c, int x, int y, int z, int d)
    {
        int nx = x + DX(d), nz = z + DZ(d);
        // Down through the open room (as far as the chunk's copy reaches) to its floor.
        for (int k = 0; k <= 6 && y - k >= -1; k++)
        {
            var b = c.At(nx, y - k, nz);
            if (b == BlockType.Floor) return true;
            if (b != BlockType.Air) return false;
        }
        return false;
    }

    private static void Wall(ref Chunk c, int x, int y, int z)
    {
        int wx = c.Wx + x, wy = c.Wy + y, wz = c.Wz + z;
        bool below = IsTimberWall(c.At(x, y - 1, z)), above = IsTimberWall(c.At(x, y + 1, z));
        var finish = StyleAt(ref c, x, z, out var style) ? style.Style.Finish : WallFinish.Boards;
        var shades = ShadesOf(finish);
        int open = 0;
        foreach (int d in Sides)
            if (!c.Solid(x + DX(d), y, z + DZ(d))) open++;
        // The top of a wooden wall or gate standing free (a house's has a roof on it, a lone post has none): a deck
        // of boards half a block down between parapets of boards with gaps to shoot through.
        bool deck = !c.Solid(x, y + 1, z) && open is > 0 and < 4;
        float vt = deck ? 0.5f : 1f;
        foreach (int d in Sides)
        {
            int dx = DX(d), dz = DZ(d);
            if (c.Solid(x + dx, y, z + dz)) continue;
            var f = new Face(x, y, z, d);
            if (Inside(ref c, x, y, z, d))
            {
                f.Rect(c.Out, 0, 1, 0, 1, 0, Shaded(shades[1], LowPolyMesher.Hash(wx, wy, wz) ^ (uint)d, 0.05f) * 0.85f);
                continue;
            }
            int gu = d < 2 ? wz : wx;
            // A window where the voxel look has one: a middle course with wall either side, every other block.
            var (ta, tb) = d < 2 ? (4, 5) : (0, 1);
            // In a building's wall the room's side is open too: only the sides open to the outside count.
            int outside = 0;
            foreach (int e in Sides)
                if (!c.Solid(x + DX(e), y, z + DZ(e)) && !Inside(ref c, x, y, z, e)) outside++;
            bool window = (open == 1 || outside == 1) && below && c.At(x, y + 1, z) == BlockType.Planks && BlockInfo.IsSolid(c.At(x, y - 1, z))
                && c.At(x + DX(ta), y, z + DZ(ta)) == BlockType.Planks && c.At(x + DX(tb), y, z + DZ(tb)) == BlockType.Planks
                && ((gu + wy) & 1) == 0;
            if (window)
            {
                // Boards round the opening, the glass set back, a frame, a bar across, and shutters either side.
                const float u0 = 0.3f, u1 = 0.7f, v0 = 0.28f, v1 = 0.74f, back = 0.1f;
                var board = BoardColour(wy, 1, gu, d, shades);
                f.Rect(c.Out, 0, 1, 0, v0, 0, board);
                f.Rect(c.Out, 0, 1, v1, 1, 0, BoardColour(wy, 2, gu, d, shades));
                f.Rect(c.Out, 0, u0, v0, v1, 0, board);
                f.Rect(c.Out, u1, 1, v0, v1, 0, board);
                f.Recess(c.Out, u0, u1, v0, v1, back, Shaded(Timber, (uint)gu, 0.05f) * 0.7f);
                var glass = Glass;
                glass.A = ChunkMesher.WindowMark;
                f.Rect(c.Out, u0, u1, v0, v1, -back, glass);
                f.Box(c.Out, u0 - 0.05f, u1 + 0.05f, v0 - 0.06f, v0, -0.02f, 0.07f, Timber); // sill
                f.Box(c.Out, u0 - 0.05f, u1 + 0.05f, v1, v1 + 0.05f, -0.02f, 0.05f, Timber);
                f.Box(c.Out, u0, u1, 0.49f, 0.53f, -back, -back + 0.03f, TimberDark);
                f.Box(c.Out, 0.5f - 0.02f, 0.5f + 0.02f, v0, v1, -back, -back + 0.03f, TimberDark);
                var shutter = ShutterOf(finish, style);
                f.Box(c.Out, u0 - 0.2f, u0 - 0.03f, v0, v1, 0f, 0.035f, shutter);
                f.Box(c.Out, u1 + 0.03f, u1 + 0.2f, v0, v1, 0f, 0.035f, shutter);
                if (finish == WallFinish.Plaster) f.Box(c.Out, 0, 0.09f, 0, vt, 0, 0.04f, BuildingStyles.FrameColour);
            }
            else if (finish == WallFinish.Plaster) PlasterFace(ref c, f, gu, wy, d, vt, below, above);
            else if (finish == WallFinish.Logs) LogFace(ref c, f, gu, wy, d, vt);
            else
            {
                // Boards in three bands of shade.
                for (int band = 0; band < 3; band++)
                    f.Rect(c.Out, 0, 1, band / 3f * vt, (band + 1) / 3f * vt, 0, BoardColour(wy, band, gu, d, shades));
            }
            // The frame: a post at every other block, a sill under the bottom course, a beam along the top.
            var timber = finish == WallFinish.Plaster ? BuildingStyles.FrameColour : Timber;
            if ((gu & 1) == 0 && finish is not (WallFinish.Plaster or WallFinish.Logs)) f.Box(c.Out, 0, 0.1f, 0, vt, 0, 0.04f, Timber);
            if (!below) f.Box(c.Out, 0, 1, 0, 0.13f, 0, 0.05f, timber);
            if (!above) f.Box(c.Out, 0, 1, vt - 0.13f, vt, 0, 0.05f, timber);
        }
        // Corner posts where two outer sides meet.
        for (int k = 0; k < 4; k++)
        {
            int dx = (k & 1) == 1 ? 1 : -1, dz = (k >> 1) == 1 ? 1 : -1;
            if (c.Solid(x + dx, y, z) || c.Solid(x, y, z + dz)) continue;
            float x0 = dx > 0 ? x + 0.85f : x - 0.06f, x1 = dx > 0 ? x + 1.06f : x + 0.15f;
            float z0 = dz > 0 ? z + 0.85f : z - 0.06f, z1 = dz > 0 ? z + 1.06f : z + 0.15f;
            var post = finish == WallFinish.Plaster ? BuildingStyles.FrameColour : finish == WallFinish.Logs ? BuildingStyles.LogShades[1] * 0.85f : TimberDark;
            BoxAt(c.Out, new Vector3(x0, y, z0), new Vector3(x1, y + vt, z1), post, !c.Solid(x, y - 1, z), !IsTimberWall(c.At(x, y + 1, z)));
        }
        var plain = Shaded(shades[0], LowPolyMesher.Hash(wx, wy, wz), 0.05f);
        if (deck)
        {
            // Deck boards running along the wall, two to a block.
            bool alongX = c.Solid(x + 1, y, z) || c.Solid(x - 1, y, z);
            for (int k = 0; k < 2; k++)
            {
                var col = Shaded(Boards[(int)((LowPolyMesher.Hash(wx, wy, wz + k) >> 2) % 3)], LowPolyMesher.Hash(wx, wz, k), 0.05f) * 0.92f;
                float a = k * 0.5f, b = a + 0.5f, h = y + vt;
                if (alongX) Quad(c.Out, new Vector3(x, h, z + a), new Vector3(x + 1, h, z + a), new Vector3(x + 1, h, z + b), new Vector3(x, h, z + b), Vector3.Up, col);
                else Quad(c.Out, new Vector3(x + a, h, z), new Vector3(x + b, h, z), new Vector3(x + b, h, z + 1), new Vector3(x + a, h, z + 1), Vector3.Up, col);
            }
            Battlements(ref c, x, y, z, 0.125f, 0.625f, true);
        }
        else if (!c.Solid(x, y + 1, z))
            Quad(c.Out, new Vector3(x, y + 1, z), new Vector3(x + 1, y + 1, z), new Vector3(x + 1, y + 1, z + 1), new Vector3(x, y + 1, z + 1), Vector3.Up, plain);
        if (!c.Solid(x, y - 1, z))
            Quad(c.Out, new Vector3(x, y, z), new Vector3(x + 1, y, z), new Vector3(x + 1, y, z + 1), new Vector3(x, y, z + 1), Vector3.Down, plain * 0.8f);
    }

    /// <summary>A band of boards: each band of each block a little different, staggered course to course.</summary>
    private static Color BoardColour(int wy, int band, int gu, int d, Color[]? shades = null)
    {
        uint h = LowPolyMesher.Hash(wy * 3 + band, (gu + band * 5) >> 1, d >> 1);
        return Shaded((shades ?? Boards)[h % 3], h >> 8, 0.04f);
    }

    // --- Doors -------------------------------------------------------------------------------------------

    private static void Door(ref Chunk c, int x, int y, int z)
    {
        int wx = c.Wx + x, wy = c.Wy + y, wz = c.Wz + z;
        // The side it faces: an open side, the one with its back to a wall if there is one (as the voxel look picks).
        int face = -1;
        foreach (int d in Sides)
            if (!c.Solid(x + DX(d), y, z + DZ(d)) && (face < 0 || c.Solid(x - DX(d), y, z - DZ(d)))) face = d;
        bool bottom = c.At(x, y - 1, z) != BlockType.Door, top = c.At(x, y + 1, z) != BlockType.Door;
        foreach (int d in Sides)
        {
            if (c.Solid(x + DX(d), y, z + DZ(d))) continue;
            var f = new Face(x, y, z, d);
            if (d != face)
            {
                f.Rect(c.Out, 0, 1, 0, 1, 0, DoorB * 0.9f);
                continue;
            }
            const float back = 0.07f, jamb = 0.14f;
            // Planks of the door, set back, in two shades.
            for (int i = 0; i < 4; i++)
            {
                float a = jamb + (1 - 2 * jamb) * i / 4f, b = jamb + (1 - 2 * jamb) * (i + 1) / 4f;
                f.Rect(c.Out, a, b, 0, top ? 0.86f : 1f, -back, Shaded((i & 1) == 0 ? DoorA : DoorB, LowPolyMesher.Hash(wx, wy, wz + i), 0.05f));
            }
            // The frame round it, as deep as the door is set back, so the opening has sides.
            f.Box(c.Out, 0, jamb, 0, 1, -back, 0.05f, Timber);
            f.Box(c.Out, 1 - jamb, 1, 0, 1, -back, 0.05f, Timber);
            if (top) f.Box(c.Out, 0, 1, 0.86f, 1, -back, 0.06f, Timber);
            // Iron bands across, and a ring for a handle.
            f.Box(c.Out, jamb, 1 - jamb, bottom ? 0.3f : 0.45f, bottom ? 0.36f : 0.51f, -back, -back + 0.025f, Iron);
            if (bottom) f.Box(c.Out, 0.64f, 0.7f, 0.78f, 0.86f, -back, -back + 0.05f, new Color(0.5f, 0.5f, 0.53f));
        }
        if (!c.Solid(x, y + 1, z))
            Quad(c.Out, new Vector3(x, y + 1, z), new Vector3(x + 1, y + 1, z), new Vector3(x + 1, y + 1, z + 1), new Vector3(x, y + 1, z + 1), Vector3.Up, Timber);
    }

    // --- Shapes ------------------------------------------------------------------------------------------

    /// <summary>
    /// One side of a block, for laying things on it: u runs along it (0..1), v up it (0..1), and an offset out
    /// from it (blocks; negative is into the block).
    /// </summary>
    private readonly struct Face
    {
        private readonly Vector3 _origin, _u, _v, _n;

        public Face(int x, int y, int z, int d)
        {
            _n = new Vector3(DX(d), 0, DZ(d));
            _u = d < 2 ? new Vector3(0, 0, 1) : new Vector3(1, 0, 0);
            _v = Vector3.Up;
            _origin = new Vector3(x + 0.5f, y, z + 0.5f) + _n * 0.5f - _u * 0.5f;
        }

        /// <summary>A level face: the top of block (x, y, z) raised to <paramref name="height"/> (blocks over its foot), u along x and v along z.</summary>
        public Face(int x, int y, int z, float height)
        {
            _n = Vector3.Up;
            _u = new Vector3(1, 0, 0);
            _v = new Vector3(0, 0, 1);
            _origin = new Vector3(x, y + height, z);
        }

        private Vector3 At(float u, float v, float off) => _origin + _u * u + _v * v + _n * off;

        public void Rect(LowPolyMesher.Triangles o, float u0, float u1, float v0, float v1, float off, Color col) =>
            Quad(o, At(u0, v0, off), At(u1, v0, off), At(u1, v1, off), At(u0, v1, off), _n, col);

        /// <summary>A box standing out of the side from <paramref name="off0"/> to <paramref name="off1"/>: its front and four edges.</summary>
        public void Box(LowPolyMesher.Triangles o, float u0, float u1, float v0, float v1, float off0, float off1, Color col)
        {
            Rect(o, u0, u1, v0, v1, off1, col);
            var edge = col * 0.92f;
            edge.A = col.A;
            Quad(o, At(u0, v1, off0), At(u1, v1, off0), At(u1, v1, off1), At(u0, v1, off1), _v, edge);
            Quad(o, At(u0, v0, off0), At(u1, v0, off0), At(u1, v0, off1), At(u0, v0, off1), -_v, edge);
            Quad(o, At(u0, v0, off0), At(u0, v1, off0), At(u0, v1, off1), At(u0, v0, off1), -_u, edge);
            Quad(o, At(u1, v0, off0), At(u1, v1, off0), At(u1, v1, off1), At(u1, v0, off1), _u, edge);
        }

        /// <summary>
        /// A dressed stone: a block standing <paramref name="height"/> out of the side over (u0..u1, v0..v1), less a
        /// mortar joint of <paramref name="gap"/> round it, with its edges bevelled at 45 degrees.
        /// </summary>
        public void Pillow(LowPolyMesher.Triangles o, float u0, float u1, float v0, float v1, float gap, float height, Color col)
        {
            float a0 = u0 + gap, a1 = u1 - gap, b0 = v0 + gap, b1 = v1 - gap;
            float c0 = a0 + height, c1 = a1 - height, d0 = b0 + height, d1 = b1 - height;
            if (c1 <= c0 || d1 <= d0) { Rect(o, u0, u1, v0, v1, 0, col); return; }
            Rect(o, c0, c1, d0, d1, height, col);
            var edge = col * 0.9f;
            edge.A = col.A;
            Quad(o, At(a0, b1, 0), At(a1, b1, 0), At(c1, d1, height), At(c0, d1, height), _n + _v, edge);
            Quad(o, At(a0, b0, 0), At(a1, b0, 0), At(c1, d0, height), At(c0, d0, height), _n - _v, edge * 0.92f);
            Quad(o, At(a0, b0, 0), At(a0, b1, 0), At(c0, d1, height), At(c0, d0, height), _n - _u, edge);
            Quad(o, At(a1, b0, 0), At(a1, b1, 0), At(c1, d1, height), At(c1, d0, height), _n + _u, edge);
        }

        /// <summary>
        /// A slanted bar across the side from (u0, v0) to (u1, v1), <paramref name="width"/> high, standing out from
        /// <paramref name="off0"/> to <paramref name="off1"/>: a brace.
        /// </summary>
        public void Slant(LowPolyMesher.Triangles o, float u0, float v0, float u1, float v1, float width, float off0, float off1, Color col)
        {
            float h = width / 2;
            Quad(o, At(u0, v0 - h, off1), At(u1, v1 - h, off1), At(u1, v1 + h, off1), At(u0, v0 + h, off1), _n, col);
            var edge = col * 0.9f;
            edge.A = col.A;
            var along = (_u * (u1 - u0) + _v * (v1 - v0)).Normalized();
            var up = _n.Cross(along);
            if (up.Dot(_v) < 0) up = -up;
            Quad(o, At(u0, v0 + h, off0), At(u1, v1 + h, off0), At(u1, v1 + h, off1), At(u0, v0 + h, off1), up, edge);
            Quad(o, At(u0, v0 - h, off0), At(u1, v1 - h, off0), At(u1, v1 - h, off1), At(u0, v0 - h, off1), -up, edge * 0.9f);
        }

        /// <summary>A round log lying along the side over (u0..u1, v0..v1), standing <paramref name="depth"/> out at its middle: two bevelled faces.</summary>
        public void Log(LowPolyMesher.Triangles o, float u0, float u1, float v0, float v1, float depth, Color col)
        {
            float m = (v0 + v1) / 2;
            var upper = col * 1.04f;
            upper.A = col.A;
            var lower = col * 0.82f;
            lower.A = col.A;
            Quad(o, At(u0, m, depth), At(u1, m, depth), At(u1, v1, 0), At(u0, v1, 0), _n + _v, upper);
            Quad(o, At(u0, v0, 0), At(u1, v0, 0), At(u1, m, depth), At(u0, m, depth), _n - _v * 0.6f, lower);
        }

        /// <summary>The four sides of an opening cut <paramref name="depth"/> into the side, facing into it.</summary>
        public void Recess(LowPolyMesher.Triangles o, float u0, float u1, float v0, float v1, float depth, Color col)
        {
            Quad(o, At(u0, v1, 0), At(u1, v1, 0), At(u1, v1, -depth), At(u0, v1, -depth), -_v, col);
            Quad(o, At(u0, v0, 0), At(u1, v0, 0), At(u1, v0, -depth), At(u0, v0, -depth), _v, col * 1.15f);
            Quad(o, At(u0, v0, 0), At(u0, v1, 0), At(u0, v1, -depth), At(u0, v0, -depth), _u, col);
            Quad(o, At(u1, v0, 0), At(u1, v1, 0), At(u1, v1, -depth), At(u1, v0, -depth), -_u, col);
        }
    }

    /// <summary>An upright box from <paramref name="min"/> to <paramref name="max"/> (blocks): its four sides, and its ends if asked.</summary>
    private static void BoxAt(LowPolyMesher.Triangles o, Vector3 min, Vector3 max, Color col, bool bottom, bool top)
    {
        Vector3 C(int i) => new((i & 1) == 0 ? min.X : max.X, (i & 4) == 0 ? min.Y : max.Y, (i & 2) == 0 ? min.Z : max.Z);
        Quad(o, C(1), C(3), C(7), C(5), Vector3.Right, col);
        Quad(o, C(0), C(2), C(6), C(4), Vector3.Left, col);
        Quad(o, C(2), C(3), C(7), C(6), Vector3.Back, col * 0.95f);
        Quad(o, C(0), C(1), C(5), C(4), Vector3.Forward, col * 0.95f);
        if (top) Quad(o, C(4), C(5), C(7), C(6), Vector3.Up, col);
        if (bottom) Quad(o, C(0), C(1), C(3), C(2), Vector3.Down, col);
    }

    private static Color Shaded(Color c, uint hash, float spread)
    {
        float s = 1f + ((hash & 0xFF) / 255f - 0.5f) * 2f * spread;
        return new Color(c.R * s, c.G * s, c.B * s, LowPolyMesher.SmoothMark);
    }

    private static void Quad(LowPolyMesher.Triangles o, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Color col)
    {
        Tri(o, a, b, c, outward, col);
        Tri(o, a, c, d, outward, col);
    }

    /// <summary>One triangle (chunk-local blocks), wound to face <paramref name="outward"/>.</summary>
    private static void Tri(LowPolyMesher.Triangles o, Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Color col)
    {
        var cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-8f) return;
        // Godot draws clockwise triangles (seen from the front) as front faces.
        if (cross.Dot(outward) > 0) { (b, c) = (c, b); cross = -cross; }
        if (col.A >= 1f) col.A = LowPolyMesher.SmoothMark;
        o.Add(a * ChunkMesher.BlockSize, b * ChunkMesher.BlockSize, c * ChunkMesher.BlockSize, (-cross).Normalized(), col);
    }
}
