using System;
using Godot;

namespace Rts.Game.Detail;

/// <summary>What a bone of a model that hangs in the air on beating wings is (see <see cref="HovererSkeleton"/>).</summary>
public enum HovererBone
{
    /// <summary>The middle of its body, which its wings and legs grow from: the root.</summary>
    Body,
    /// <summary>Its abdomen, hanging from its waist.</summary>
    Abdomen,
    /// <summary>The end of its abdomen, with its sting.</summary>
    Sting,
    /// <summary>Its head, with its feelers and jaws.</summary>
    Head,
    /// <summary>A wing, turning where it grows from the back.</summary>
    Wing,
    /// <summary>A leg down to its knee (or all of a short one).</summary>
    Upper,
    /// <summary>A leg below its knee.</summary>
    Lower,
}

/// <summary>
/// The bones of a model that hangs in the air on beating wings (<c>game/models/lowpoly/*.hoverer.gz</c>, made offline
/// by <c>scripts/rig-hoverer.py</c> from its triangles): the giant hornet. The middle of its body is the root. From it
/// hang its abdomen, which may be in two pieces so it can curl its sting under, its head, its wings, a bone each, and
/// its legs, each of one bone or two. A part is a bone, in the file's order: the body, the abdomen and its end, the
/// head, the wings (those of the -x side first, each side's from the front back), the legs in the same order. As for a
/// rigged person (<see cref="Skeleton"/>), the tool also says how far each corner of each triangle follows the bone
/// above its own, so the skin bends at a joint.
/// </summary>
public sealed class HovererSkeleton
{
    /// <summary>What each part is, and the part above it (-1 for the body).</summary>
    public HovererBone[] Kind = Array.Empty<HovererBone>();
    public int[] Above = Array.Empty<int>();
    /// <summary>The joint each part turns about and its far end, as the model hangs (sculpt units, x and z from its middle, y from the ground).</summary>
    public Vector3[] Joint = Array.Empty<Vector3>(), End = Array.Empty<Vector3>();
    /// <summary>How many wings and legs it has.</summary>
    public int Wings, Legs;
    /// <summary>How high the top of the middle of its body is (sculpt units, from the ground): what it lies on, on its back.</summary>
    public float Back;
}

public static partial class Sculpted
{
    /// <summary>Whether models that hang in the air with rigs of their own are given their bones (--hoverers=off draws them in one piece, as they were).</summary>
    public static bool Hoverers = true;

    /// <summary>Low-poly models that hang in the air given bones as the rigs were made (see <see cref="Limbed"/>).</summary>
    public static int HovererCount { get; private set; }

    /// <summary>
    /// Low-poly model <paramref name="def"/> (<paramref name="name"/>), whose voxel copy is <paramref name="g"/>, with
    /// the bones of its hoverer rig file; null if it has none, or the file does not fit the model.
    /// </summary>
    private static RigDef? Hoverer(string name, RigDef def, ImportSource src, ImportedGrid g)
    {
        if (def.Mesh is not { } files || !src.Path.EndsWith(".vox.gz")) return null;
        string path = src.Path[..^".vox.gz".Length] + ".hoverer.gz";
        if (ReadCrawler(path, 'H') is not { } file) return null;
        if (file.X != g.X || file.Y != g.Y || file.Z != g.Z)
        {
            GD.PrintErr($"Hoverer rig {path} is for a model of another size: make it again with scripts/rig-hoverer.py");
            return null;
        }
        int parts = file.Kind.Length;
        // The body; its abdomen and the end of that; its head; its wings; its legs, a lower bone straight after its upper one.
        if (file.Kind[0] != (int)HovererBone.Body || file.Above[0] != -1) return null;
        int wings = 0, legs = 0, abdomen = -1;
        bool head = false, sting = false;
        for (int p = 1; p < parts; p++)
        {
            switch ((HovererBone)file.Kind[p])
            {
                case HovererBone.Abdomen when abdomen < 0 && !head && wings == 0 && legs == 0 && file.Above[p] == 0:
                    abdomen = p;
                    break;
                case HovererBone.Sting when abdomen == p - 1 && !sting && file.Above[p] == abdomen:
                    sting = true;
                    break;
                case HovererBone.Head when !head && wings == 0 && legs == 0 && file.Above[p] == 0:
                    head = true;
                    break;
                case HovererBone.Wing when legs == 0 && file.Above[p] == 0:
                    wings++;
                    break;
                case HovererBone.Upper when file.Above[p] == 0:
                    legs++;
                    break;
                case HovererBone.Lower when file.Kind[p - 1] == (int)HovererBone.Upper && file.Above[p] == p - 1:
                    break;
                default:
                    return null;
            }
        }
        if (wings < 2) return null;
        var sk = new HovererSkeleton { Kind = new HovererBone[parts], Above = file.Above, Joint = new Vector3[parts], End = new Vector3[parts], Wings = wings, Legs = legs };
        float ox = g.X / 2f, oz = g.Z / 2f;
        for (int p = 0; p < parts; p++)
        {
            sk.Kind[p] = (HovererBone)file.Kind[p];
            sk.Joint[p] = new Vector3(file.Joint[p].X - ox, file.Joint[p].Y - g.Lowest, file.Joint[p].Z - oz);
            sk.End[p] = new Vector3(file.End[p].X - ox, file.End[p].Y - g.Lowest, file.End[p].Z - oz);
        }
        // The file's parts as ours: each bone a part of its own.
        var partOf = new sbyte[parts + 1];
        var own = new bool[parts + 1];
        partOf[0] = NoPart;
        for (int p = 0; p < parts; p++) (partOf[p + 1], own[p + 1]) = ((sbyte)p, true);
        var part = new sbyte[file.Part.Length];
        int top = 0;
        for (int k = 0; k < part.Length; k++)
        {
            part[k] = g.Cells[k] == 0 ? NoPart : partOf[Math.Min((int)file.Part[k], parts)] is var p && p >= 0 ? p : (sbyte)0;
            if (part[k] == 0) top = Math.Max(top, k / g.X % g.Y + 1);
        }
        sk.Back = Math.Max(sk.Joint[0].Y, top - g.Lowest);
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
            Mesh = files, Hoverer = sk,
        };
        rig.Meshes = step => step switch
        {
            1 => SkinnedParts(files.Near, g, file.TrianglePart[0], file.Weight[0], partOf, pivots, own),
            2 => SkinnedParts(files.Middle, g, file.TrianglePart[1], file.Weight[1], partOf, pivots, own),
            _ => null,
        };
        HovererCount++;
        return rig;
    }
}
