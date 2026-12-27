using System;
using Godot;

namespace Rts.Game.Detail;

/// <summary>What a bone of a model that goes on no legs is (see <see cref="SerpentSkeleton"/>).</summary>
public enum SerpentBone
{
    /// <summary>The last of what lies on the ground, where its neck leaves it: the root.</summary>
    Chest,
    /// <summary>A piece of its body behind its chest, on back to the tip of its tail.</summary>
    Body,
    /// <summary>A piece of its neck, on up to its head.</summary>
    Neck,
    /// <summary>Its head, and what grows on it.</summary>
    Head,
    /// <summary>Its lower jaw.</summary>
    Jaw,
}

/// <summary>
/// The bones of a model that goes on no legs (<c>game/models/lowpoly/*.serpent.gz</c>, made offline by
/// <c>scripts/rig-serpent.py</c> from its triangles): the cave wyrm. It is one chain from the tip of its tail to its
/// head. Its chest, the last of it that lies on the ground, is the root: behind it comes its body, piece by piece
/// back to the tail, each hanging from the one in front of it, and up from it its neck, each piece on the one below,
/// then its head and, where the model has a mouth to see, its jaw. A part is a bone, in the file's order: the chest,
/// the body from the chest back, the neck from the chest up, the head, the jaw. As for a rigged person
/// (<see cref="Skeleton"/>), the tool also says how far each corner of each triangle follows the bone above its
/// own, so the skin bends at a joint.
/// </summary>
public sealed class SerpentSkeleton
{
    /// <summary>What each part is, and the part above it (-1 for the chest).</summary>
    public SerpentBone[] Kind = Array.Empty<SerpentBone>();
    public int[] Above = Array.Empty<int>();
    /// <summary>The joint each part turns about and its far end, as the model stands (sculpt units, x and z from its middle, y from the ground).</summary>
    public Vector3[] Joint = Array.Empty<Vector3>(), End = Array.Empty<Vector3>();
    /// <summary>How many pieces of body it has behind its chest, and of neck.</summary>
    public int Bodies, Necks;
    /// <summary>Half the width of what lies on the ground, and how high its back is there (sculpt units): how it lies once it is over on its side.</summary>
    public float Flank, Top;
}

public static partial class Sculpted
{
    /// <summary>Whether models on no legs with rigs of their own are given their bones (--serpents=off draws them in one piece, as they were).</summary>
    public static bool Serpents = true;

    /// <summary>Low-poly models on no legs given bones as the rigs were made (see <see cref="Limbed"/>).</summary>
    public static int SerpentCount { get; private set; }

    /// <summary>
    /// Low-poly model <paramref name="def"/> (<paramref name="name"/>), whose voxel copy is <paramref name="g"/>, with
    /// the bones of its serpent rig file; null if it has none, or the file does not fit the model.
    /// </summary>
    private static RigDef? Serpent(string name, RigDef def, ImportSource src, ImportedGrid g)
    {
        if (def.Mesh is not { } files || !src.Path.EndsWith(".vox.gz")) return null;
        string path = src.Path[..^".vox.gz".Length] + ".serpent.gz";
        if (ReadCrawler(path, 'S') is not { } file) return null;
        if (file.X != g.X || file.Y != g.Y || file.Z != g.Z)
        {
            GD.PrintErr($"Serpent rig {path} is for a model of another size: make it again with scripts/rig-serpent.py");
            return null;
        }
        int parts = file.Kind.Length;
        // The chest; its body, each piece on the one before; its neck the same; its head on the last of the neck; its jaw on its head.
        if (file.Kind[0] != (int)SerpentBone.Chest || file.Above[0] != -1) return null;
        int bodies = 0, necks = 0, head = -1;
        for (int p = 1; p < parts; p++)
        {
            int last = p - 1;
            switch ((SerpentBone)file.Kind[p])
            {
                case SerpentBone.Body when necks == 0 && head < 0 && file.Above[p] == (bodies == 0 ? 0 : last):
                    bodies++;
                    break;
                case SerpentBone.Neck when head < 0 && file.Above[p] == (necks == 0 ? 0 : last):
                    necks++;
                    break;
                case SerpentBone.Head when head < 0 && necks > 0 && file.Above[p] == last:
                    head = p;
                    break;
                case SerpentBone.Jaw when head == last && p == parts - 1 && file.Above[p] == head:
                    break;
                default:
                    return null;
            }
        }
        if (bodies < 2 || head < 0) return null;
        var sk = new SerpentSkeleton { Kind = new SerpentBone[parts], Above = file.Above, Joint = new Vector3[parts], End = new Vector3[parts], Bodies = bodies, Necks = necks };
        float ox = g.X / 2f, oz = g.Z / 2f;
        for (int p = 0; p < parts; p++)
        {
            sk.Kind[p] = (SerpentBone)file.Kind[p];
            sk.Joint[p] = new Vector3(file.Joint[p].X - ox, file.Joint[p].Y - g.Lowest, file.Joint[p].Z - oz);
            sk.End[p] = new Vector3(file.End[p].X - ox, file.End[p].Y - g.Lowest, file.End[p].Z - oz);
        }
        // The file's parts as ours: each bone a part of its own.
        var partOf = new sbyte[parts + 1];
        var own = new bool[parts + 1];
        partOf[0] = NoPart;
        for (int p = 0; p < parts; p++) (partOf[p + 1], own[p + 1]) = ((sbyte)p, true);
        var part = new sbyte[file.Part.Length];
        // How wide what lies on the ground is across its spine (it lies in a curve, so not by the model's own width), and
        // how high its back is: where most of it is, not the spines standing on it.
        var across = new float[parts];
        var tops = new int[g.X * g.Z];
        for (int k = 0; k < part.Length; k++)
        {
            part[k] = g.Cells[k] == 0 ? NoPart : partOf[Math.Min((int)file.Part[k], parts)] is var p && p >= 0 ? p : (sbyte)0;
            if (part[k] < 0 || sk.Kind[part[k]] is not (SerpentBone.Chest or SerpentBone.Body)) continue;
            int x = k % g.X, y = k / g.X % g.Y, z = k / (g.X * g.Y);
            var bone = sk.End[part[k]] - sk.Joint[part[k]];
            var from = new Vector3(x + 0.5f - ox, 0f, z + 0.5f - oz) - sk.Joint[part[k]];
            float along = new Vector2(bone.X, bone.Z).Length();
            if (along > 1e-3f) across[part[k]] = Math.Max(across[part[k]], MathF.Abs(from.X * bone.Z - from.Z * bone.X) / along);
            tops[x + g.X * z] = Math.Max(tops[x + g.X * z], y + 1);
        }
        var backs = new System.Collections.Generic.List<int>();
        foreach (int t in tops)
            if (t > 0) backs.Add(t);
        backs.Sort();
        Array.Sort(across);
        sk.Flank = across[parts - 1 - Math.Min(parts - 1, 2)];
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
            Mesh = files, Serpent = sk,
        };
        rig.Meshes = step => step switch
        {
            1 => SkinnedParts(files.Near, g, file.TrianglePart[0], file.Weight[0], partOf, pivots, own),
            2 => SkinnedParts(files.Middle, g, file.TrianglePart[1], file.Weight[1], partOf, pivots, own),
            _ => null,
        };
        SerpentCount++;
        return rig;
    }
}
