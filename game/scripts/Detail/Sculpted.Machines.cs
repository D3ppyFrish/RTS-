using System;
using Godot;

namespace Rts.Game.Detail;

/// <summary>What a part of a machine is (see <see cref="MachineParts"/>), in the order of scripts/restyle/machines.py's KINDS.</summary>
public enum MachineBone
{
    /// <summary>What everything else is carried by: the root.</summary>
    Frame,
    /// <summary>A wheel, turning about its axle as the ground goes by.</summary>
    Wheel,
    /// <summary>A catapult's throwing arm, turning in its bundle of twisted rope.</summary>
    Arm,
    /// <summary>The stone in the arm's cup, gone while the arm is empty.</summary>
    Stone,
    /// <summary>A windlass, with handspikes to turn it by.</summary>
    Drum,
    /// <summary>A rope or a chain between two moving things, stretched from one to the other.</summary>
    Rope,
    /// <summary>A ram's log, hung on its chains.</summary>
    Log,
    /// <summary>A pair of the chains it hangs on.</summary>
    Chain,
    /// <summary>A storey of a siege tower, sliding up out of the one below.</summary>
    Storey,
    /// <summary>A siege tower's bridge, turning on its hinge from upright to lying on a wall.</summary>
    Bridge,
    /// <summary>A pennant, flying from its pole.</summary>
    Flag,
    /// <summary>A piece of what a cart carries, there while it carries it (see <c>DetailedUnits.Carts.cs</c>).</summary>
    Load,
}

/// <summary>
/// The parts of a machine that moves (<c>game/models/lowpoly/*.machine.gz</c>, made with the model itself by
/// <c>scripts/restyle/machines.py</c>): the catapult, the battering ram, the siege tower and the cart. Every part is stiff and
/// whole, unlike a creature's, whose skin bends at its joints; the frame is the root and each other part is carried
/// by one that comes before it.
/// </summary>
public sealed class MachineParts
{
    /// <summary>What each part is, and the part that carries it (-1 for the frame).</summary>
    public MachineBone[] Kind = Array.Empty<MachineBone>();
    public int[] Above = Array.Empty<int>();
    /// <summary>The point each part turns about and its far end, as modelled (sculpt units, x and z from its middle, y from the ground).</summary>
    public Vector3[] Joint = Array.Empty<Vector3>(), End = Array.Empty<Vector3>();
}

public static partial class Sculpted
{
    /// <summary>Whether machines are given their moving parts (--machines=off draws them in one piece).</summary>
    public static bool Machines = true;

    /// <summary>Machines given moving parts as the rigs were made (see <see cref="Limbed"/>).</summary>
    public static int MachineCount { get; private set; }

    /// <summary>
    /// Low-poly model <paramref name="def"/>, whose voxel copy is <paramref name="g"/>, with the parts of its machine
    /// file; null if it has none, or the file does not fit the model.
    /// </summary>
    private static RigDef? Machine(RigDef def, ImportSource src, ImportedGrid g)
    {
        if (def.Mesh is not { } files || !src.Path.EndsWith(".vox.gz")) return null;
        string path = src.Path[..^".vox.gz".Length] + ".machine.gz";
        if (ReadCrawler(path, 'M') is not { } file) return null;
        if (file.X != g.X || file.Y != g.Y || file.Z != g.Z)
        {
            GD.PrintErr($"Machine {path} is for a model of another size: make it again with scripts/restyle/machines.py");
            return null;
        }
        int parts = file.Kind.Length;
        if (file.Kind[0] != (int)MachineBone.Frame || file.Above[0] != -1) return null;
        for (int p = 1; p < parts; p++)
            if (file.Kind[p] <= (int)MachineBone.Frame || file.Kind[p] > (int)MachineBone.Load || file.Above[p] < 0 || file.Above[p] >= p) return null;
        var mp = new MachineParts { Kind = new MachineBone[parts], Above = file.Above, Joint = new Vector3[parts], End = new Vector3[parts] };
        float ox = g.X / 2f, oz = g.Z / 2f;
        for (int p = 0; p < parts; p++)
        {
            mp.Kind[p] = (MachineBone)file.Kind[p];
            mp.Joint[p] = new Vector3(file.Joint[p].X - ox, file.Joint[p].Y - g.Lowest, file.Joint[p].Z - oz);
            mp.End[p] = new Vector3(file.End[p].X - ox, file.End[p].Y - g.Lowest, file.End[p].Z - oz);
        }
        // The file's parts as ours: each a part of its own.
        var partOf = new sbyte[parts + 1];
        var own = new bool[parts + 1];
        partOf[0] = NoPart;
        for (int p = 0; p < parts; p++) (partOf[p + 1], own[p + 1]) = ((sbyte)p, true);
        var part = new sbyte[file.Part.Length];
        for (int k = 0; k < part.Length; k++)
            part[k] = g.Cells[k] == 0 ? NoPart : partOf[Math.Min((int)file.Part[k], parts)] is var p && p >= 0 ? p : (sbyte)0;
        var pivots = new Vector3[parts];
        var roles = new Role[parts];
        for (int p = 0; p < parts; p++) (pivots[p], roles[p]) = (mp.Joint[p], p == 0 ? Role.Body : Role.Fixed);
        var rig = new RigDef
        {
            Roles = roles, Pivots = pivots, Build = step => Fill(g, step, part, parts),
            Scenery = def.Scenery, StrideBlocks = def.StrideBlocks, Bob = 0f, Far = def.Far, Source = src,
            Mesh = files, Machine = mp,
        };
        rig.Meshes = step => step switch
        {
            1 => SkinnedParts(files.Near, g, file.TrianglePart[0], file.Weight[0], partOf, pivots, own),
            2 => SkinnedParts(files.Middle, g, file.TrianglePart[1], file.Weight[1], partOf, pivots, own),
            _ => null,
        };
        MachineCount++;
        return rig;
    }
}
