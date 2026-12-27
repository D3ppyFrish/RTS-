using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game.Detail;

/// <summary>What a bone of a model that goes on many legs is (see <see cref="CrawlerSkeleton"/>).</summary>
public enum CrawlerBone
{
    /// <summary>The body its legs are on: the root.</summary>
    Body,
    /// <summary>What hangs behind its waist.</summary>
    Abdomen,
    /// <summary>Its head, feelers and jaws and all.</summary>
    Head,
    /// <summary>A claw on its arm (a crab's).</summary>
    Claw,
    /// <summary>A leg from the body to its middle joint.</summary>
    Upper,
    /// <summary>A leg from its middle joint to its foot.</summary>
    Lower,
}

/// <summary>How a model on many legs strikes: what its blows look like (<see cref="DetailedUnits"/>).</summary>
public enum CrawlerBlow
{
    /// <summary>Draws back low and darts in behind its jaws: the ants.</summary>
    Bite,
    /// <summary>Rears back on its hind legs and throws its head forward: what spits.</summary>
    Spit,
    /// <summary>Rears with its front legs high and brings them down on its foe: a spider.</summary>
    Stab,
    /// <summary>Lifts its claws wide and snaps them shut in front of it, one and then the other: a crab.</summary>
    Pinch,
    /// <summary>Heaves its head up and hammers it down: jaws made for breaking rock.</summary>
    Hammer,
}

/// <summary>
/// The bones of a model that goes on many legs (<c>game/models/lowpoly/*.crawler.gz</c>, made offline by
/// <c>scripts/rig-crawler.py</c> from its triangles): an ant, a spider, a crab. Its body carries its legs, however
/// many the model turns out to have on each side, each an upper and a lower bone with a joint between them, so a
/// foot can be put where the ground is and the leg folds to reach it; behind its waist hangs its abdomen and in
/// front of its neck its head, where it has them, and a crab's claws are a bone each. A part is a bone, in the
/// file's order: the body first, a leg's lower bone straight after its upper one, the legs of the -x side before
/// those of the +x side and each side's from the front back (the model faces +z). As for a rigged person
/// (<see cref="Skeleton"/>), the tool also says how far each corner of each triangle follows the bone above its
/// own, so the skin bends at a joint.
/// </summary>
public sealed class CrawlerSkeleton
{
    /// <summary>What each part is, and the part above it (-1 for the body).</summary>
    public CrawlerBone[] Kind = Array.Empty<CrawlerBone>();
    public int[] Above = Array.Empty<int>();
    /// <summary>The joint each part turns about and its far end, as the model stands (sculpt units, x and z from its middle, y from its feet).</summary>
    public Vector3[] Joint = Array.Empty<Vector3>(), End = Array.Empty<Vector3>();
    /// <summary>How high its back is (the bulk of it, not a spine standing up from it), and half the width of its body without its legs (sculpt units): how it lies once it is over on its back.</summary>
    public float Top, Flank;
    public CrawlerBlow Blow;
}

public static partial class Sculpted
{
    /// <summary>How each model on many legs strikes (a bite without).</summary>
    private static readonly Dictionary<string, CrawlerBlow> CrawlerWays = new()
    {
        ["spitter"] = CrawlerBlow.Spit,
        ["burrower"] = CrawlerBlow.Hammer,
        ["giant_spider"] = CrawlerBlow.Stab,
        ["giant_crab"] = CrawlerBlow.Pinch,
    };

    /// <summary>Whether models on many legs with rigs of their own are given their bones (--crawlers=off draws them in one piece, as they were).</summary>
    public static bool Crawlers = true;

    /// <summary>Low-poly models on many legs given bones as the rigs were made (see <see cref="Limbed"/>).</summary>
    public static int CrawlerCount { get; private set; }

    /// <summary>The most bones a crawler rig may have: a body, an abdomen, a head, two claws and twenty legs (the cave crawler's).</summary>
    private const int MostCrawlerBones = 48;

    /// <summary>A crawler's rig file as read (see <see cref="CrawlerSkeleton"/>): parts are numbered from 1 in the order of its bones, 0 for none.</summary>
    private sealed class CrawlerFile
    {
        public int[] Kind = Array.Empty<int>(), Above = Array.Empty<int>();
        public Vector3[] Joint = Array.Empty<Vector3>(), End = Array.Empty<Vector3>();
        public int X, Y, Z;
        public byte[] Part = Array.Empty<byte>();
        public byte[][] TrianglePart = new byte[2][], Weight = new byte[2][];
    }

    /// <summary>
    /// The crawler rig file at <paramref name="path"/>: "RIGL", version 1, the height and the length (file voxels),
    /// its bones (a kind, the place in the list of the bone above it, its joint and its far end), a part for every
    /// voxel of the voxel copy, and for the triangles close up and further out, in their files' order, a part each
    /// and a weight a corner. Null if there is none. (A serpent's rig, see <see cref="SerpentSkeleton"/>, is laid out
    /// the same with <paramref name="letter"/> 'S' in place of the 'L'.)
    /// </summary>
    private static CrawlerFile? ReadCrawler(string path, char letter = 'L')
    {
        if (!Godot.FileAccess.FileExists(path)) return null;
        var d = Unzipped(path);
        if (d == null || d.Length < 32 || d[0] != 'R' || d[1] != 'I' || d[2] != 'G' || d[3] != letter || BitConverter.ToInt32(d, 4) != 1)
        {
            GD.PrintErr($"Rig {path} is not a RIG{letter} file of version 1");
            return null;
        }
        int o = 16; // past the height and the length: the joints say as much
        float F() { float v = BitConverter.ToSingle(d, o); o += 4; return v; }
        int I() { int v = BitConverter.ToInt32(d, o); o += 4; return v; }
        Vector3 V() => new(F(), F(), F());
        int bones = I();
        if (bones < 1 || bones > MostCrawlerBones || o + bones * 32 + 12 > d.Length) return null;
        var r = new CrawlerFile { Kind = new int[bones], Above = new int[bones], Joint = new Vector3[bones], End = new Vector3[bones] };
        for (int k = 0; k < bones; k++) (r.Kind[k], r.Above[k], r.Joint[k], r.End[k]) = (I(), I(), V(), V());
        r.X = I(); r.Y = I(); r.Z = I();
        int cells = r.X * r.Y * r.Z;
        if (cells <= 0 || o + cells > d.Length) return null;
        r.Part = d.AsSpan(o, cells).ToArray();
        o += cells;
        for (int m = 0; m < 2; m++)
        {
            if (o + 4 > d.Length) return null;
            int n = I();
            if (n < 0 || o + 4 * n > d.Length) return null;
            r.TrianglePart[m] = d.AsSpan(o, n).ToArray();
            r.Weight[m] = d.AsSpan(o + n, 3 * n).ToArray();
            o += 4 * n;
        }
        return r;
    }

    /// <summary>
    /// Low-poly model <paramref name="def"/> (<paramref name="name"/>), whose voxel copy is <paramref name="g"/>, with
    /// the bones of its crawler rig file; null if it has none, or the file does not fit the model.
    /// </summary>
    private static RigDef? Crawler(string name, RigDef def, ImportSource src, ImportedGrid g)
    {
        if (def.Mesh is not { } files || !src.Path.EndsWith(".vox.gz")) return null;
        string path = src.Path[..^".vox.gz".Length] + ".crawler.gz";
        if (ReadCrawler(path) is not { } file) return null;
        if (file.X != g.X || file.Y != g.Y || file.Z != g.Z)
        {
            GD.PrintErr($"Crawler rig {path} is for a model of another size: make it again with scripts/rig-crawler.py");
            return null;
        }
        int parts = file.Kind.Length;
        // The body first, every other bone under one that comes before it, a lower leg straight after its upper one.
        if (file.Kind[0] != (int)CrawlerBone.Body || file.Above[0] != -1) return null;
        int legs = 0;
        for (int p = 1; p < parts; p++)
        {
            if (file.Kind[p] <= (int)CrawlerBone.Body || file.Kind[p] > (int)CrawlerBone.Lower || file.Above[p] < 0 || file.Above[p] >= p) return null;
            if (file.Kind[p] == (int)CrawlerBone.Lower && (file.Above[p] != p - 1 || file.Kind[p - 1] != (int)CrawlerBone.Upper)) return null;
            if (file.Kind[p] == (int)CrawlerBone.Upper && (p + 1 >= parts || file.Kind[p + 1] != (int)CrawlerBone.Lower)) return null;
            if (file.Kind[p] == (int)CrawlerBone.Upper) legs++;
        }
        // One leg a side at the least: the brood mother drags herself along on two arms that end in three toes each.
        if (legs < 2) return null;
        var sk = new CrawlerSkeleton
        {
            Kind = new CrawlerBone[parts], Above = file.Above, Joint = new Vector3[parts], End = new Vector3[parts],
            Blow = CrawlerWays.GetValueOrDefault(name[(name.LastIndexOf('/') + 1)..]),
        };
        float ox = g.X / 2f, oz = g.Z / 2f;
        for (int p = 0; p < parts; p++)
        {
            sk.Kind[p] = (CrawlerBone)file.Kind[p];
            sk.Joint[p] = new Vector3(file.Joint[p].X - ox, file.Joint[p].Y - g.Lowest, file.Joint[p].Z - oz);
            sk.End[p] = new Vector3(file.End[p].X - ox, file.End[p].Y - g.Lowest, file.End[p].Z - oz);
        }
        // The file's parts as ours: each bone a part of its own.
        var partOf = new sbyte[parts + 1];
        var own = new bool[parts + 1];
        partOf[0] = NoPart;
        for (int p = 0; p < parts; p++) (partOf[p + 1], own[p + 1]) = ((sbyte)p, true);
        var part = new sbyte[file.Part.Length];
        // Its body's width, and how high its back is: where most of it is (seven columns in ten are no higher), so a
        // dead one on its back lies on the bulk of it, with a spine or a raised tip of its abdomen pressed into the ground.
        int lowX = g.X, highX = -1;
        var tops = new int[g.X * g.Z];
        for (int k = 0; k < part.Length; k++)
        {
            part[k] = g.Cells[k] == 0 ? NoPart : partOf[Math.Min((int)file.Part[k], parts)] is var p && p >= 0 ? p : (sbyte)0;
            if (part[k] < 0 || sk.Kind[part[k]] is not (CrawlerBone.Body or CrawlerBone.Abdomen)) continue;
            int x = k % g.X, y = k / g.X % g.Y, z = k / (g.X * g.Y);
            (lowX, highX) = (Math.Min(lowX, x), Math.Max(highX, x));
            tops[x + g.X * z] = Math.Max(tops[x + g.X * z], y + 1);
        }
        var backs = new List<int>();
        foreach (int t in tops)
            if (t > 0) backs.Add(t);
        backs.Sort();
        sk.Flank = Math.Max(0f, (highX - lowX + 1) / 2f);
        sk.Top = backs.Count > 0 ? Math.Max(0f, backs[backs.Count * 7 / 10] - g.Lowest) : 0f;
        var pivots = new Vector3[parts];
        var roles = new Role[parts];
        for (int p = 0; p < parts; p++)
        {
            pivots[p] = sk.Joint[p];
            roles[p] = p == 0 ? Role.Body : Role.Fixed;
        }
        var rig = new RigDef
        {
            Roles = roles, Pivots = pivots, Build = step => Fill(g, step, part, parts),
            Scenery = def.Scenery, StrideBlocks = def.StrideBlocks, Bob = def.Bob, Far = def.Far, Source = src,
            Mesh = files, Crawler = sk,
        };
        rig.Meshes = step => step switch
        {
            1 => SkinnedParts(files.Near, g, file.TrianglePart[0], file.Weight[0], partOf, pivots, own),
            2 => SkinnedParts(files.Middle, g, file.TrianglePart[1], file.Weight[1], partOf, pivots, own),
            _ => null,
        };
        CrawlerCount++;
        return rig;
    }
}
