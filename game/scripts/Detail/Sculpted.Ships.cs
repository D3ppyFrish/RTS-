using System;
using Godot;

namespace Rts.Game.Detail;

/// <summary>What a part of a ship is (see <see cref="ShipParts"/>).</summary>
public enum ShipBone
{
    /// <summary>The hull and all that is fixed to it, which everything else is carried by: the root.</summary>
    Hull,
    /// <summary>The rudder, and the tiller it is turned by if it has one, turning about its post.</summary>
    Rudder,
    /// <summary>A ship's wheel, turning on its axle.</summary>
    Wheel,
    /// <summary>A mast with its crow's nest and rigging: it stands, until the ship goes down.</summary>
    Mast,
    /// <summary>A yard, swung round its mast to the wind, that a square sail's foot is made fast to.</summary>
    Yard,
    /// <summary>The yard at a square sail's head, hoisted up the mast to set it.</summary>
    TopYard,
    /// <summary>A square sail: hauled up from its foot (its end is its head) and filling forward.</summary>
    Sail,
    /// <summary>The boom at the foot of a fore-and-aft sail, swinging out to either side of its mast.</summary>
    Boom,
    /// <summary>The gaff at its head, hoisted to set it.</summary>
    Gaff,
    /// <summary>A fore-and-aft sail (its end is its head) bellied out to the side its end's x says, there while the wind fills it that way.</summary>
    LugSail,
    /// <summary>A headsail on a stay, bellied as a <see cref="LugSail"/> is.</summary>
    Jib,
    /// <summary>A length of a flag or a pennant, hinged on the one before it.</summary>
    Cloth,
    /// <summary>A gun, thrown back along its bed as it fires.</summary>
    Gun,
    /// <summary>The next ball for it, there while someone carries it.</summary>
    Ball,
    /// <summary>A fishing net, let down over the side (its end) and hauled in.</summary>
    Net,
    /// <summary>A fish in the net as it comes up, flapping.</summary>
    Catch,
    /// <summary>What comes up and floats where a ship went down.</summary>
    Flotsam,
}

/// <summary>What one of a ship's crew sees to (see <see cref="ShipParts.Posts"/>).</summary>
public enum ShipPost
{
    /// <summary>At the wheel, or the tiller.</summary>
    Helm,
    /// <summary>At the foot of a mast, hauling its yard up and letting it down.</summary>
    Halyard,
    /// <summary>In the crow's nest.</summary>
    Lookout,
    /// <summary>Behind a gun, firing it.</summary>
    Gunner,
    /// <summary>Seeing to its shot.</summary>
    Loader,
    /// <summary>At a fishing net.</summary>
    Net,
}

/// <summary>
/// The parts of a ship that sails (built in code with their meshes: <see cref="LowPolyShips"/>), each stiff and whole,
/// and where its crew stand. Everything in metres in the ship's own frame: x across, y up from the water line, z ahead
/// of its middle. How they move: <c>DetailedUnits.Ships.cs</c>.
/// </summary>
public sealed class ShipParts
{
    /// <summary>What each part is, and the part that carries it (-1 for the hull).</summary>
    public ShipBone[] Kind = Array.Empty<ShipBone>();
    public int[] Above = Array.Empty<int>();
    /// <summary>The point each part turns about, and its far end.</summary>
    public Vector3[] Joint = Array.Empty<Vector3>(), End = Array.Empty<Vector3>();
    /// <summary>
    /// Its crew: what each sees to, where its feet are and which way it faces (radians), what its hands are at, and the
    /// part that carries it.
    /// </summary>
    public (ShipPost Post, Vector3 At, float Yaw, Vector3 Hold, int On)[] Posts = Array.Empty<(ShipPost, Vector3, float, Vector3, int)>();
    /// <summary>How long and how wide its hull is, how high its deck, and how far its highest mast reaches.</summary>
    public float Length, Beam, Deck, Tall;
}

public static partial class Sculpted
{
    /// <summary>Whether ships are drawn with moving parts and a crew (--sailing=off draws them in one piece).</summary>
    public static bool Sailing = true;

    /// <summary>The lit glass of a ship's lanterns (LAMP in scripts/restyle/ships.py).</summary>
    private static readonly Color ShipLamp = Color.Color8(255, 214, 120);

    /// <summary>How far from the camera (metres) a ship is still drawn in all its parts: it is many times a man's size.</summary>
    private const float ShipReach = 110f;

    /// <summary>
    /// A ship (scripts/restyle/ships.py): an imported model in voxels a sixteenth of a block across (<paramref name="scale"/>
    /// sculpt units each), its hull's lowest <paramref name="sink"/> voxels under the water line, keeping its owner's
    /// colour and lighting its <paramref name="lit"/> palette colours (lanterns). In the low-poly look it is drawn in
    /// faces instead (<see cref="LowPolyShips"/>) in all but the far distance, its rigging, rudder and guns parts of their own.
    /// </summary>
    private static RigDef ShipImportedRig(string name, string path, int sink, int scale = 2, params Color[] lit)
    {
        var ship = Sailing && ChunkRenderer.LowPoly ? LowPolyShips.PartsOf(name) : null;
        int parts = ship?.Kind.Length ?? 1;
        var roles = new Role[parts];
        for (int p = 0; p < parts; p++) roles[p] = p == 0 ? Role.Body : Role.Fixed;
        return new RigDef
        {
            Roles = roles, Pivots = new Vector3[parts],
            Build = step =>
            {
                var g = Prepared(path, null, lit.Length > 0 ? lit : null, false, true);
                var grids = new FineGrid[parts];
                // Far out the whole ship is one piece: the hull's.
                for (int p = 1; p < parts; p++) grids[p] = new Sculpt(step, 0, 0, 0, 1, 1, 1).Grid;
                grids[0] = g == null ? new Sculpt(step, 0, 0, 0, 1, 1, 1).Grid : Fill(g, step, null, 1, scale, sink)[0];
                return grids;
            },
            StrideBlocks = 4f, Bob = 0f, Far = true, Ship = ship, Reach = ship != null ? ShipReach : float.NaN,
            Meshes = step => step <= 2 && ChunkRenderer.LowPoly ? LowPolyShips.Build(name, whole: ship == null) : null,
        };
    }
}
