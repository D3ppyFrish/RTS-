using System;
using System.Collections.Generic;

namespace Rts.Sim.Economy;

/// <summary>
/// A stretch of a house's wall between two corners (or a corner and a tower) that stands or gives way as one: its
/// wall blocks above the footing in columns <see cref="From"/> to <see cref="To"/> along side <see cref="Side"/>, the
/// eaves on them, and the part of the roof over the room that it carries (see <see cref="BuildingFrame"/>).
/// </summary>
public sealed class BuildingBay
{
    /// <summary>Position in <see cref="BuildingFrame.Bays"/>.</summary>
    public int Index { get; init; }
    /// <summary>The side it is on: 0 north (z = 0), 1 east, 2 south (the front, with the door), 3 west (x = 0).</summary>
    public int Side { get; init; }
    /// <summary>Its first and last column along the side: x for the north and south sides, z for the east and west.</summary>
    public int From { get; init; }
    public int To { get; init; }
    /// <summary>The way into the building from it: the way it folds.</summary>
    public int DirX => Side == 1 ? -1 : Side == 3 ? 1 : 0;
    public int DirZ => Side == 0 ? 1 : Side == 2 ? -1 : 0;
    /// <summary>The indices in <see cref="BuildingDef.Blocks"/> of its wall: every block of its columns above the footing and below the eaves, in build order.</summary>
    public required int[] Walls { get; init; }
    /// <summary>The indices of the eaves on it: the roof's lowest course, which lies on the wall.</summary>
    public required int[] Eaves { get; init; }
    /// <summary>The indices of the roof blocks over the room that it carries: those nearer its side than any other, in its columns along the side.</summary>
    public required int[] Carried { get; init; }

    /// <summary>The column of the footprint at place <paramref name="along"/> of its side.</summary>
    public (int X, int Z) Column(BuildingDef of, int along) => Side switch
    {
        0 => (along, 0),
        1 => (of.SizeX - 1, along),
        2 => (along, of.SizeZ - 1),
        _ => (0, along),
    };
}

/// <summary>
/// How a house stands up: a building made as a floor, walls round the edge and a stepped roof over the room inside
/// (see <see cref="BuildingDef.Framed"/>) is carried by its corners and by the stretches of wall between them, its
/// <see cref="Bays"/>, and its <see cref="Roof"/> over the room lies on those. So it can break in stages while it
/// stands (see <c>Units/CombatSystem.Frames.cs</c>): a bay that has lost enough of itself folds in with the roof it
/// carried, and a roof that has lost enough of itself falls in whole, leaving the shell.
///
/// The corners are posts: they go block by block, and with the rest when the building falls. A side has bays where
/// at least <see cref="MinBay"/> columns lie between its corners (or between a corner and a tower of the building's
/// own, see <see cref="BuildingDef.Parts"/>, whose columns are no bay's), in even stretches of at most
/// <see cref="MaxBay"/> columns, and only where the walls rise at least <see cref="MinWall"/> levels: two over the
/// footing, which stays where it lies as a sill.
/// </summary>
public sealed class BuildingFrame
{
    /// <summary>The fewest columns a bay is wide.</summary>
    public const int MinBay = 3;
    /// <summary>The most columns a bay is wide: a longer run of wall is more than one bay.</summary>
    public const int MaxBay = 6;
    /// <summary>The fewest levels of wall (with the footing) a building with bays has.</summary>
    public const int MinWall = 3;
    /// <summary>The fewest blocks the roof over the room has for it to fall in as one (see <see cref="FallsIn"/>).</summary>
    public const int MinRoof = 6;

    public IReadOnlyList<BuildingBay> Bays { get; }
    /// <summary>The indices in <see cref="BuildingDef.Blocks"/> of the roof over the room: the roof block of every column inside the walls, in build order.</summary>
    public IReadOnlyList<int> Roof { get; }
    /// <summary>True if the roof over the room is big enough to fall in as one.</summary>
    public bool FallsIn => Roof.Count >= MinRoof;

    // For each block of the template: 1 + the bay whose wall it is of, or 0; and whether it is of the roof over the room.
    private readonly byte[] _bayOf;
    private readonly bool[] _inRoof;

    /// <summary>The bay block k of the template is a wall block of, or -1: its eaves and the roof it carries are not its wall.</summary>
    public int BayOf(int k) => k >= 0 && k < _bayOf.Length ? _bayOf[k] - 1 : -1;

    /// <summary>True if block k of the template is of the roof over the room.</summary>
    public bool InRoof(int k) => k >= 0 && k < _inRoof.Length && _inRoof[k];

    /// <summary>
    /// How many bays of <paramref name="b"/>, a finished building with this frame, have nothing of their wall left
    /// standing: folded in, burnt down, or knocked out block by block. (For the building's panel; nothing the rules read.)
    /// </summary>
    public int Breached(Building b)
    {
        int breached = 0;
        foreach (var bay in Bays)
            if (NoneStands(b, bay.Walls)) breached++;
        return breached;
    }

    /// <summary>True if <paramref name="b"/>, a finished building with this frame, had a roof over the room big enough to fall in and nothing of it stands.</summary>
    public bool RoofDown(Building b) => FallsIn && NoneStands(b, Roof);

    private static bool NoneStands(Building b, IReadOnlyList<int> blocks)
    {
        foreach (int k in blocks)
            if (k >= b.Placed || !b.IsGone(k)) return false;
        return blocks.Count > 0;
    }

    internal BuildingFrame(BuildingDef def)
    {
        var blocks = def.Blocks;
        int sx = def.SizeX, sz = def.SizeZ, wall = def.WallHeight;
        _bayOf = new byte[blocks.Count];
        _inRoof = new bool[blocks.Count];
        var roof = new List<int>();
        for (int k = 0; k < blocks.Count; k++)
        {
            var t = blocks[k];
            if (t.Y < wall || t.X <= 0 || t.Z <= 0 || t.X >= sx - 1 || t.Z >= sz - 1 || def.PartAt(t.X, t.Z) != null) continue;
            roof.Add(k);
            _inRoof[k] = true;
        }
        Roof = roof;

        var bays = new List<BuildingBay>();
        if (wall >= MinWall)
            for (int side = 0; side < 4; side++)
            {
                int n = side is 0 or 2 ? sx : sz, from = -1;
                for (int i = 1; i <= n - 1; i++)
                {
                    var (x, z) = Place(def, side, i);
                    if (i < n - 1 && def.PartAt(x, z) == null)
                    {
                        if (from < 0) from = i;
                        continue;
                    }
                    if (from < 0) continue;
                    // Columns from..i-1 lie side by side between two posts: in even stretches of at most MaxBay.
                    int count = i - from, stretches = count < MinBay ? 0 : (count + MaxBay - 1) / MaxBay;
                    for (int p = 0; p < stretches; p++)
                        bays.Add(Bay(def, bays.Count, side, from + count * p / stretches, from + count * (p + 1) / stretches - 1));
                    from = -1;
                }
            }
        Bays = bays;
        foreach (var bay in bays)
            foreach (int k in bay.Walls) _bayOf[k] = (byte)(bay.Index + 1);
    }

    private static (int X, int Z) Place(BuildingDef def, int side, int along) => side switch
    {
        0 => (along, 0),
        1 => (def.SizeX - 1, along),
        2 => (along, def.SizeZ - 1),
        _ => (0, along),
    };

    private static BuildingBay Bay(BuildingDef def, int index, int side, int from, int to)
    {
        var blocks = def.Blocks;
        int sx = def.SizeX, sz = def.SizeZ, wall = def.WallHeight;
        var walls = new List<int>();
        var eaves = new List<int>();
        var carried = new List<int>();
        Span<int> far = stackalloc int[4];
        for (int k = 0; k < blocks.Count; k++)
        {
            var t = blocks[k];
            if (t.Y < 1 || def.PartAt(t.X, t.Z) != null) continue;
            int along = side is 0 or 2 ? t.X : t.Z;
            if (along < from || along > to) continue;
            // How far in from each side the column lies: north, east, south, west.
            (far[0], far[1], far[2], far[3]) = (t.Z, sx - 1 - t.X, sz - 1 - t.Z, t.X);
            if (far[side] == 0)
            {
                if (t.Y < wall) walls.Add(k);
                else if (t.Y == wall) eaves.Add(k);
                continue;
            }
            if (t.Y < wall) continue;
            bool nearest = true;
            for (int other = 0; other < 4; other++)
                if (other != side && far[other] <= far[side]) nearest = false;
            if (nearest) carried.Add(k);
        }
        return new BuildingBay { Index = index, Side = side, From = from, To = to, Walls = walls.ToArray(), Eaves = eaves.ToArray(), Carried = carried.ToArray() };
    }
}
