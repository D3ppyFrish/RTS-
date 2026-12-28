using System;
using Godot;

namespace Rts.Game.Detail;

/// <summary>What a piece of a rockmaw is (see <see cref="MawParts"/>).</summary>
public enum MawBone
{
    /// <summary>A ring of its body, each hinged on the one ahead of it.</summary>
    Ring,
    /// <summary>The plate of rock on a ring's back, hinged at its front edge.</summary>
    Plate,
    /// <summary>The collar and the gullet: all the head it has.</summary>
    Head,
    /// <summary>One of the five jaws round its mouth (its side is where round the mouth, radians).</summary>
    Jaw,
    /// <summary>A ring of teeth in its gullet, turning (its side is which way).</summary>
    Teeth,
    /// <summary>The upper arm of a digging claw, and the claw on it from the elbow.</summary>
    Arm, Claw,
    /// <summary>One of its stub legs.</summary>
    Leg,
    Tail,
    /// <summary>A feeler on its lip (its side is where round the mouth, radians).</summary>
    Feeler,
}

/// <summary>
/// The pieces of a rockmaw (built in code: <see cref="LowPolyMaw"/>), each stiff and drawn about its own joint, in metres:
/// x to its left, y up, z ahead. How they move: <c>DetailedUnits.Maws.cs</c>.
/// </summary>
public sealed class MawParts
{
    /// <summary>What each piece is, the piece that carries it (-1 for the first ring), where on that its joint is, and its side (+1 or -1) or its place round the mouth.</summary>
    public MawBone[] Kind = Array.Empty<MawBone>();
    public int[] Above = Array.Empty<int>();
    public Vector3[] Joint = Array.Empty<Vector3>();
    public float[] Side = Array.Empty<float>();
    /// <summary>How many rings its body has and how long one is; how high the middle of it lies over the ground, and how wide it is, at each end of them.</summary>
    public int Rings;
    public float Link;
    public float[] High = Array.Empty<float>(), Wide = Array.Empty<float>();
    /// <summary>How far its shut mouth reaches ahead of the first ring, and its tail behind the last; how long an arm, a claw and a leg are.</summary>
    public float Head, Tail, Arm, Claw, Leg;
}

public static partial class Sculpted
{
    /// <summary>Whether rockmaws are drawn in pieces that move (--maws=off draws the plain block model, as before).</summary>
    public static bool Maws = true;

    /// <summary>How far from the camera (metres) a rockmaw is still drawn in all its pieces: it is the size of two or three men.</summary>
    private const float MawReach = 70f;

    /// <summary>The rockmaw: there in the low-poly look only, its plain model drawn otherwise and far off.</summary>
    private static RigDef MawRig()
    {
        var maw = LowPolyMaw.Parts;
        int parts = maw.Kind.Length;
        var roles = new Role[parts];
        for (int p = 0; p < parts; p++) roles[p] = p == 0 ? Role.Body : Role.Fixed;
        return new RigDef
        {
            Roles = roles, Pivots = new Vector3[parts],
            Build = step =>
            {
                var grids = new FineGrid[parts];
                for (int p = 0; p < parts; p++) grids[p] = new Sculpt(step, 0, 0, 0, 1, 1, 1).Grid;
                return grids;
            },
            StrideBlocks = 1.5f, Bob = 0f, Far = false, Maw = maw, Reach = MawReach,
            Meshes = _ => LowPolyMaw.Build(),
        };
    }
}
