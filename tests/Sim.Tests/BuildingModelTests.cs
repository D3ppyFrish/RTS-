using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The sculpted building models (game/models/buildings/NAME.msh.gz, written by scripts/restyle/buildings.py) are made
/// of closed pieces: a beam, a log, a wheel, a roof tile. The game takes a triangle's front from the order of its
/// corners, so a piece wound inside out shows its far inner faces while its building is whole and turns dark the
/// moment the building is damaged, when both sides of its skin are drawn. No piece of any model may be inside out.
/// </summary>
public class BuildingModelTests
{
    /// <summary>A model's corners, three to a triangle, in the file's order.</summary>
    private sealed record Model(string Name, (float X, float Y, float Z)[] Corners)
    {
        public int Triangles => Corners.Length / 3;
    }

    /// <summary>A closed piece whose faces look inward: where it is and how much room it would hold.</summary>
    private sealed record InsideOut(int First, int Count, double Volume, (float X, float Y, float Z) Low, (float X, float Y, float Z) High)
    {
        public override string ToString() => FormattableString.Invariant(
            $"triangles {First} to {First + Count - 1} (volume {Volume:0.######}) from {Low.X:0.##}, {Low.Y:0.##}, {Low.Z:0.##} to {High.X:0.##}, {High.Y:0.##}, {High.Z:0.##}");
    }

    private static string ModelFolder()
    {
        var dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "RTS.sln"))) dir = Path.GetDirectoryName(dir) ?? throw new InvalidOperationException("no repository root");
        return Path.Combine(dir, "game", "models", "buildings");
    }

    private static Model Read(string path)
    {
        using var file = File.OpenRead(path);
        using var unzipped = new GZipStream(file, CompressionMode.Decompress);
        using var all = new MemoryStream();
        unzipped.CopyTo(all);
        var data = all.ToArray();
        Assert.True(data.Length >= 8 && data[0] == 'M' && data[1] == 'S' && data[2] == 'H' && data[3] == 'C', $"{path} is not a model");
        int triangles = BitConverter.ToInt32(data, 4);
        Assert.Equal(8 + triangles * 48, data.Length);
        var corners = new (float, float, float)[triangles * 3];
        for (int i = 0; i < corners.Length; i++)
        {
            int at = 8 + i * 16;
            corners[i] = (BitConverter.ToSingle(data, at), BitConverter.ToSingle(data, at + 4), BitConverter.ToSingle(data, at + 8));
        }
        return new Model(Path.GetFileName(path), corners);
    }

    /// <summary>
    /// The model's closed pieces that are wound inside out. Corners that lie at one place count as one; what hangs
    /// together by them is taken apart, in the file's order, wherever every edge so far has found its partner running
    /// the other way (pieces that only touch, a tent's hides edge to edge, are written one after the other). A piece
    /// is inside out when its volume, taken by its triangles' winding, is below zero. Sheets that close nothing are
    /// left alone: they have no inside.
    /// </summary>
    private static List<InsideOut> InsideOutPieces(Model model)
    {
        int n = model.Triangles;
        var ids = new Dictionary<(long, long, long), int>();
        var corner = new int[n * 3];
        for (int i = 0; i < corner.Length; i++)
        {
            var (x, y, z) = model.Corners[i];
            var key = ((long)Math.Round(x * 2000.0), (long)Math.Round(y * 2000.0), (long)Math.Round(z * 2000.0));
            if (!ids.TryGetValue(key, out int id)) ids[key] = id = ids.Count;
            corner[i] = id;
        }
        var parent = new int[ids.Count];
        for (int i = 0; i < parent.Length; i++) parent[i] = i;
        int Find(int a)
        {
            while (parent[a] != a) a = parent[a] = parent[parent[a]];
            return a;
        }
        for (int t = 0; t < n; t++)
        {
            int a = Find(corner[t * 3]);
            parent[Find(corner[t * 3 + 1])] = a;
            parent[Find(corner[t * 3 + 2])] = a;
        }
        var groups = new SortedDictionary<int, List<int>>();
        for (int t = 0; t < n; t++)
        {
            int root = Find(corner[t * 3]);
            if (!groups.TryGetValue(root, out var list)) groups[root] = list = new List<int>();
            list.Add(t);
        }

        var found = new List<InsideOut>();
        var open = new Dictionary<(int, int), int>();
        var run = new List<int>();
        foreach (var group in groups.Values)
        {
            open.Clear();
            run.Clear();
            foreach (int t in group)
            {
                run.Add(t);
                for (int k = 0; k < 3; k++)
                {
                    int u = corner[t * 3 + k], v = corner[t * 3 + (k + 1) % 3];
                    if (u == v) continue;
                    if (open.TryGetValue((v, u), out int waiting))
                    {
                        if (waiting == 1) open.Remove((v, u));
                        else open[(v, u)] = waiting - 1;
                    }
                    else open[(u, v)] = open.GetValueOrDefault((u, v)) + 1;
                }
                if (open.Count > 0) continue;
                var piece = Measure(model, run);
                if (piece != null) found.Add(piece);
                run.Clear();
            }
        }
        found.Sort((a, b) => a.First.CompareTo(b.First));
        return found;
    }

    /// <summary>The piece as an inside-out one if it is: its volume about its own middle, by its triangles' winding.</summary>
    private static InsideOut? Measure(Model model, List<int> triangles)
    {
        double mx = 0, my = 0, mz = 0;
        float lx = float.MaxValue, ly = float.MaxValue, lz = float.MaxValue, hx = float.MinValue, hy = float.MinValue, hz = float.MinValue;
        foreach (int t in triangles)
            for (int k = 0; k < 3; k++)
            {
                var (x, y, z) = model.Corners[t * 3 + k];
                mx += x; my += y; mz += z;
                lx = Math.Min(lx, x); ly = Math.Min(ly, y); lz = Math.Min(lz, z);
                hx = Math.Max(hx, x); hy = Math.Max(hy, y); hz = Math.Max(hz, z);
            }
        int count = triangles.Count * 3;
        mx /= count; my /= count; mz /= count;
        double six = 0;
        foreach (int t in triangles)
        {
            var a = model.Corners[t * 3];
            var b = model.Corners[t * 3 + 1];
            var c = model.Corners[t * 3 + 2];
            double ax = a.X - mx, ay = a.Y - my, az = a.Z - mz;
            double bx = b.X - mx, by = b.Y - my, bz = b.Z - mz;
            double cx = c.X - mx, cy = c.Y - my, cz = c.Z - mz;
            six += ax * (by * cz - bz * cy) + ay * (bz * cx - bx * cz) + az * (bx * cy - by * cx);
        }
        double volume = six / 6;
        return volume < -1e-6 ? new InsideOut(triangles[0], triangles.Count, volume, (lx, ly, lz), (hx, hy, hz)) : null;
    }

    /// <summary>A box's twelve triangles, its faces looking out of it (or into it).</summary>
    private static List<(float, float, float)> Box(float x0, float y0, float z0, float x1, float y1, float z1, bool insideOut = false)
    {
        var p = new (float, float, float)[]
        {
            (x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1),
        };
        int[][] faces = { new[] { 1, 2, 6, 5 }, new[] { 0, 4, 7, 3 }, new[] { 3, 7, 6, 2 }, new[] { 0, 1, 5, 4 }, new[] { 4, 5, 6, 7 }, new[] { 0, 3, 2, 1 } };
        var corners = new List<(float, float, float)>();
        foreach (var f in faces)
            foreach (var (a, b, c) in new[] { (f[0], f[1], f[2]), (f[0], f[2], f[3]) })
            {
                corners.Add(p[a]);
                corners.Add(p[insideOut ? c : b]);
                corners.Add(p[insideOut ? b : c]);
            }
        return corners;
    }

    [Fact]
    public void NoBuildingModelHasAPieceWoundInsideOut()
    {
        var files = Directory.GetFiles(ModelFolder(), "*.msh.gz");
        Array.Sort(files, StringComparer.Ordinal);
        Assert.True(files.Length >= 60, $"only {files.Length} building models found in {ModelFolder()}");
        var wrong = new List<string>();
        int triangles = 0;
        foreach (var file in files)
        {
            var model = Read(file);
            triangles += model.Triangles;
            foreach (var piece in InsideOutPieces(model)) wrong.Add($"{model.Name}: {piece}");
        }
        Assert.True(triangles > 100_000, $"the models hold only {triangles} triangles");
        Assert.True(wrong.Count == 0,
            $"{wrong.Count} pieces of the building models are wound inside out (scripts/restyle/buildings.py turns every piece out in turn_out; a model made another way must do the same):\n" + string.Join("\n", wrong.Take(40)));
    }

    [Fact]
    public void APieceWoundInsideOutIsFound()
    {
        // A box whose faces look out is as it should be.
        Assert.Empty(InsideOutPieces(new Model("box", Box(0, 0, 0, 2, 1, 3).ToArray())));

        // The same box with every triangle turned over is found, with where it is.
        var turned = InsideOutPieces(new Model("turned", Box(0, 0, 0, 2, 1, 3, insideOut: true).ToArray()));
        var one = Assert.Single(turned);
        Assert.Equal(0, one.First);
        Assert.Equal(12, one.Count);
        Assert.Equal(-6.0, one.Volume, 6);
        Assert.Equal((0f, 0f, 0f), one.Low);
        Assert.Equal((2f, 1f, 3f), one.High);
    }

    [Fact]
    public void APieceInsideOutIsFoundAmongPiecesThatTouchIt()
    {
        // Three plates edge to edge, as a tent's hides are, the middle one inside out: they share corners and whole
        // edges, and the two that are right hold more than the one that is wrong, so only taking them apart finds it.
        var corners = new List<(float, float, float)>();
        corners.AddRange(Box(0, 0, 0, 2, 2, 0.1f));
        corners.AddRange(Box(2, 0, 0, 3, 2, 0.1f, insideOut: true));
        corners.AddRange(Box(3, 0, 0, 5, 2, 0.1f));
        var found = InsideOutPieces(new Model("plates", corners.ToArray()));
        var one = Assert.Single(found);
        Assert.Equal(12, one.First);
        Assert.Equal(12, one.Count);
        Assert.Equal((2f, 0f, 0f), one.Low);

        // A piece far from the others, and one inside another, are found too.
        corners.AddRange(Box(10, 0, 0, 11, 1, 1, insideOut: true));
        corners.AddRange(Box(0.5f, 0.5f, 0.02f, 1, 1, 0.08f, insideOut: true));
        found = InsideOutPieces(new Model("more", corners.ToArray()));
        Assert.Equal(new[] { 12, 36, 48 }, found.Select(p => p.First));
    }

    [Fact]
    public void ASheetThatClosesNothingHasNoInside()
    {
        // One side of a box is no piece: whichever way it is wound, nothing is said about it.
        var sheet = Box(0, 0, 0, 1, 1, 1).Take(6).ToArray();
        Assert.Empty(InsideOutPieces(new Model("sheet", sheet)));
        var turned = Box(0, 0, 0, 1, 1, 1, insideOut: true).Take(6).ToArray();
        Assert.Empty(InsideOutPieces(new Model("turned sheet", turned)));
    }
}
