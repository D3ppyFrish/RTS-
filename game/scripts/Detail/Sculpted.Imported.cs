using System;
using System.IO;
using System.IO.Compression;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// Models made outside the game (Meshy AI, with textures), turned into voxels offline by
/// <c>scripts/import-model.py</c> and saved gzipped in <c>game/models/*.vox.gz</c>: "VOXC", three int32 sizes in
/// sculpt units (a thirty-second of a block), an int32 colour count and three bytes per colour, then one byte per
/// voxel (0 empty, else a colour), x varying fastest, then y, then z. The colours come from the model's own
/// texture, so an imported model is shown as made, with the same levels of detail as the sculpted ones.
/// </summary>
public static partial class Sculpted
{
    internal sealed class ImportedGrid
    {
        public int X, Y, Z, Lowest;
        public FineMaterial[] Palette = Array.Empty<FineMaterial>();
        public byte[] Cells = Array.Empty<byte>();
        public byte At(int x, int y, int z) =>
            x < 0 || y < 0 || z < 0 || x >= X || y >= Y || z >= Z ? (byte)0 : Cells[x + X * (y + Y * z)];
    }

    private static ImportedGrid? ReadImported(string path)
    {
        var bytes = Godot.FileAccess.GetFileAsBytes(path);
        if (bytes.Length == 0)
        {
            GD.PrintErr($"Imported model {path} could not be read");
            return null;
        }
        using var gz = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
        using var all = new MemoryStream();
        gz.CopyTo(all);
        var data = all.ToArray();
        if (data.Length < 20 || data[0] != 'V' || data[1] != 'O' || data[2] != 'X' || data[3] != 'C')
        {
            GD.PrintErr($"Imported model {path} is not a VOXC file");
            return null;
        }
        var g = new ImportedGrid { X = BitConverter.ToInt32(data, 4), Y = BitConverter.ToInt32(data, 8), Z = BitConverter.ToInt32(data, 12) };
        int n = BitConverter.ToInt32(data, 16);
        g.Palette = new FineMaterial[n + 1];
        for (int k = 0; k < n; k++)
            g.Palette[k + 1] = new FineMaterial(Color.Color8(data[20 + 3 * k], data[21 + 3 * k], data[22 + 3 * k]));
        g.Cells = data.AsSpan(20 + 3 * n, g.X * g.Y * g.Z).ToArray();
        g.Lowest = g.Y;
        for (int i = 0; i < g.Cells.Length; i++)
            if (g.Cells[i] != 0) g.Lowest = Math.Min(g.Lowest, i / g.X % g.Y);
        return g;
    }

    /// <summary>
    /// An imported model as one part (it stands still and breathes), at a step, from <paramref name="path"/>.
    /// <paramref name="glows"/> are boxes in the file's own voxels (x0, y0, z0, x1, y1, z1, inclusive) painted
    /// with a glowing material, for eyes and the like the model's texture can only give as a colour.
    /// </summary>
    private static FineGrid[] Imported(string path, int step, (int X0, int Y0, int Z0, int X1, int Y1, int Z1, FineMaterial M)[]? glows = null,
        Color[]? lit = null, bool hover = false, bool team = false)
    {
        var g = Prepared(path, glows, lit, hover, team);
        return g == null ? new[] { new Sculpt(step, 0, 0, 0, 1, 1, 1).Grid } : Fill(g, step, null, 1);
    }

    /// <summary>
    /// An imported model read from <paramref name="path"/> and made ready to fill: <paramref name="glows"/> are boxes
    /// in the file's own voxels (x0, y0, z0, x1, y1, z1, inclusive) painted with a glowing material, for eyes and the
    /// like the model's texture can only give as a colour; <paramref name="lit"/> palette colours glow wherever they are.
    /// </summary>
    internal static ImportedGrid? Prepared(string path, (int X0, int Y0, int Z0, int X1, int Y1, int Z1, FineMaterial M)[]? glows = null,
        Color[]? lit = null, bool hover = false, bool team = true)
    {
        var g = ReadImported(path);
        if (g == null) return null;
        // Magenta palette colours (green 0, red equal to blue) are drawn in the owner's colour, red giving the shade.
        if (team)
            for (int k = 1; k < g.Palette.Length; k++)
            {
                var c = g.Palette[k].Colour;
                if (c.G8 == 0 && c.R8 == c.B8 && c.R8 > 0) g.Palette[k] = new FineMaterial(new Color(c.R, 0, 0, 0));
            }
        // A flier keeps the empty space under it in the file (y 0 is the ground), so it floats over the ground.
        if (hover) g.Lowest = 0;
        // Palette colours that glow, wherever they are (a crystal of any shape, where a box would not fit).
        if (lit != null)
            for (int k = 1; k < g.Palette.Length; k++)
                foreach (var l in lit)
                    if (g.Palette[k].Colour.ToRgba32() == l.ToRgba32()) g.Palette[k] = new FineMaterial(l, Surface.Glow);
        if (glows != null && glows.Length > 0)
        {
            int first = g.Palette.Length;
            var palette = new FineMaterial[first + glows.Length];
            Array.Copy(g.Palette, palette, first);
            for (int k = 0; k < glows.Length; k++)
            {
                var b = glows[k];
                palette[first + k] = b.M;
                for (int z = b.Z0; z <= b.Z1; z++)
                for (int y = b.Y0; y <= b.Y1; y++)
                for (int x = b.X0; x <= b.X1; x++)
                    if (x >= 0 && y >= 0 && z >= 0 && x < g.X && y < g.Y && z < g.Z)
                        g.Cells[x + g.X * (y + g.Y * z)] = (byte)(first + k);
            }
            g.Palette = palette;
        }
        return g;
    }

    /// <summary>
    /// Model <paramref name="g"/> in voxels <paramref name="step"/> sculpt units across, as <paramref name="parts"/>
    /// grids: each voxel goes in the part <paramref name="part"/> gives the file's voxel at its centre (all in one
    /// without it). Every part spans the whole model, so they share its coordinates.
    /// </summary>
    /// <remarks>A file voxel is <paramref name="scale"/> sculpt units across (the ships are made at a sixteenth of a block,
    /// scale 2), and the model's lowest <paramref name="sink"/> file voxels go below its feet (a ship's hull under the
    /// water line).</remarks>
    internal static FineGrid[] Fill(ImportedGrid g, int step, sbyte[]? part, int parts, int scale = 1, int sink = 0)
    {
        float hx = g.X * scale / 2f, hz = g.Z * scale / 2f;
        var grids = new FineGrid[parts];
        var codes = new byte[parts][];
        for (int p = 0; p < parts; p++)
        {
            grids[p] = new Sculpt(step, -hx, -sink * scale, -hz, hx, (g.Y - g.Lowest - sink) * scale, hz).Grid;
            codes[p] = new byte[g.Palette.Length];
            for (int k = 1; k < codes[p].Length; k++) codes[p][k] = grids[p].Of(g.Palette[k]);
        }
        var grid = grids[0];
        // Each voxel takes the colour at its centre, as a shape would fill it.
        for (int y = grid.Y0; y < grid.Y0 + grid.NY; y++)
        for (int z = grid.Z0; z < grid.Z0 + grid.NZ; z++)
        for (int x = grid.X0; x < grid.X0 + grid.NX; x++)
        {
            int lx = (int)MathF.Floor(((x + 0.5f) * step + hx) / scale);
            int ly = (int)MathF.Floor((y + 0.5f) * step / scale) + g.Lowest + sink;
            int lz = (int)MathF.Floor(((z + 0.5f) * step + hz) / scale);
            byte c = g.At(lx, ly, lz);
            if (c == 0 || c >= g.Palette.Length) continue;
            int p = part == null ? 0 : part[lx + g.X * (ly + g.Y * lz)];
            if (p < 0 || p >= parts) continue;
            grids[p].Set(x, y, z, codes[p][c]);
        }
        return grids;
    }

    private static RigDef ImportedRig(string path, float stride = 1.2f, float bob = 1f,
        params (int, int, int, int, int, int, FineMaterial)[] glows) => new()
    {
        Roles = new[] { Role.Body }, Pivots = new[] { Vector3.Zero }, Build = step => Imported(path, step, glows),
        StrideBlocks = stride, Bob = bob, Far = true, Source = new ImportSource(path, glows, null),
    };

    /// <summary>An imported model whose <paramref name="lit"/> palette colours glow.</summary>
    private static RigDef LitImportedRig(string path, params Color[] lit) => LitImportedRig(path, 1.2f, 1f, lit);

    private static RigDef LitImportedRig(string path, float stride, float bob, params Color[] lit) => new()
    {
        Roles = new[] { Role.Body }, Pivots = new[] { Vector3.Zero }, Build = step => Imported(path, step, null, lit),
        StrideBlocks = stride, Bob = bob, Far = true, Source = new ImportSource(path, null, lit),
    };

    /// <summary>
    /// An imported model that keeps its owner's colour in the voxels painted magenta (see <see cref="Imported"/>): a
    /// machine on wheels (the siege engines) rolls without bobbing; a beast of burden walks with a <paramref name="bob"/>
    /// and lights its <paramref name="lit"/> palette colours.
    /// </summary>
    private static RigDef TeamImportedRig(string path, float stride = 1.2f, float bob = 0f, params Color[] lit) => new()
    {
        Roles = new[] { Role.Body }, Pivots = new[] { Vector3.Zero },
        Build = step => Imported(path, step, null, lit.Length > 0 ? lit : null, team: true),
        StrideBlocks = stride, Bob = bob, Far = true,
    };

    /// <summary>
    /// A ship (scripts/restyle/ships.py): an imported model in voxels a sixteenth of a block across (<paramref name="scale"/>
    /// sculpt units each), its hull's lowest <paramref name="sink"/> voxels under the water line, keeping its owner's
    /// colour and lighting its <paramref name="lit"/> palette colours (lanterns). It neither walks nor bobs here: the
    /// renderer rocks it on the water.
    /// </summary>
    /// <summary>The lit glass of a ship's lanterns (LAMP in scripts/restyle/ships.py).</summary>
    private static readonly Color ShipLamp = Color.Color8(255, 214, 120);

    private static RigDef ShipImportedRig(string path, int sink, int scale = 2, params Color[] lit) => new()
    {
        Roles = new[] { Role.Body }, Pivots = new[] { Vector3.Zero },
        Build = step =>
        {
            var g = Prepared(path, null, lit.Length > 0 ? lit : null, false, true);
            return g == null ? new[] { new Sculpt(step, 0, 0, 0, 1, 1, 1).Grid } : Fill(g, step, null, 1, scale, sink);
        },
        StrideBlocks = 4f, Bob = 0f, Far = true,
    };

    /// <summary>An imported flier (the giant hornet): drawn off the ground as high as the file has it, bobbing as it buzzes.</summary>
    private static RigDef HoverImportedRig(string path, params Color[] lit) => new()
    {
        Roles = new[] { Role.Body }, Pivots = new[] { Vector3.Zero }, Build = step => Imported(path, step, null, lit, hover: true),
        StrideBlocks = 1.2f, Bob = 2f, Far = true,
    };
}
