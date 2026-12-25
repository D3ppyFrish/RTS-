using System;
using System.Collections.Generic;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>How a tree came to stand full-grown from one tick to the next (see <see cref="SprungTree"/>).</summary>
public enum Sprout : byte
{
    /// <summary>Called up by Grow Forest.</summary>
    Grove,
    /// <summary>Sprung up by other magic: where a treant or an elf fell, round the wildwood queen.</summary>
    Wild,
    /// <summary>A forester's sapling, grown.</summary>
    Sapling,
}

/// <summary>
/// A tree that sprang up in the last few ticks. The rules grow a tree at a stroke; this is noted so that it can be
/// drawn growing: where its trunk stands, and each block of it with what was there before. Not part of the game
/// state (see <see cref="SpellSystem.Sprung"/>).
/// </summary>
public sealed class SprungTree
{
    /// <summary>The tick it grew in.</summary>
    public long Tick { get; internal set; }
    public Sprout How { get; internal set; }
    /// <summary>Whose spell grew it, or -1.</summary>
    public int Owner { get; internal set; } = -1;
    /// <summary>The lowest block of its trunk; of a thick trunk, the corner of it with the lowest x and z.</summary>
    public int X { get; internal set; }
    public int Y { get; internal set; }
    public int Z { get; internal set; }
    /// <summary>Blocks across its trunk (see <see cref="VoxelWorld.TreeScale"/>).</summary>
    public int Size { get; internal set; } = 1;
    /// <summary>The blocks it is made of, bottom up.</summary>
    public List<(int X, int Y, int Z)> Blocks { get; } = new();
    /// <summary>For each block, what was there before the tree: air, leaves pushed aside, the sapling it grew from.</summary>
    public List<BlockType> Was { get; } = new();
}

public sealed partial class SpellSystem
{
    /// <summary>Ticks a tree stays in <see cref="Sprung"/>.</summary>
    public const int SproutTicks = 10;

    /// <summary>How far below the ground a tree stands on its trunk's foot is still noted (a thick trunk reaches down to the ground in each of its columns).</summary>
    private const int SproutFoot = 6;

    private readonly List<SprungTree> _sprung = new();
    private BlockType[] _treeRoom = Array.Empty<BlockType>();
    private (int X0, int Y0, int Z0, int X1, int Y1, int Z1) _treeBox;

    /// <summary>
    /// The trees that sprang up full-grown in the last <see cref="SproutTicks"/> ticks, oldest first, for drawing
    /// them grow. Not part of the game state: nothing in the rules reads it, and it is neither hashed nor saved.
    /// </summary>
    public IReadOnlyList<SprungTree> Sprung => _sprung;

    /// <summary>
    /// Looks at the room a tree about to grow on ground block (x, g, z) may fill, before anything there is changed
    /// for it, so that <see cref="NoteTree"/> can tell which blocks it set.
    /// </summary>
    internal void WatchTree(int x, int g, int z)
    {
        var w = World;
        int s = Math.Clamp(w.TreeScale, 1, Trees.MaxScale);
        var (x0, z0, _) = Trees.Footprint(w, x, z);
        // A usual tree's crown lies within 4 columns of its trunk and under 16 blocks tall; a bigger one is that many times bigger.
        _treeBox = (Math.Max(0, x0 - 4 * s), Math.Max(1, g - SproutFoot), Math.Max(0, z0 - 4 * s),
            Math.Min(w.SizeX - 1, x0 + 5 * s - 1), Math.Min(w.SizeY - 1, g + 16 * s + 1), Math.Min(w.SizeZ - 1, z0 + 5 * s - 1));
        var (bx0, by0, bz0, bx1, by1, bz1) = _treeBox;
        int n = Math.Max(0, bx1 - bx0 + 1) * Math.Max(0, by1 - by0 + 1) * Math.Max(0, bz1 - bz0 + 1);
        if (_treeRoom.Length < n) _treeRoom = new BlockType[n];
        int k = 0;
        for (int y = by0; y <= by1; y++)
        for (int bz = bz0; bz <= bz1; bz++)
        for (int bx = bx0; bx <= bx1; bx++)
            _treeRoom[k++] = w.Get(bx, y, bz);
    }

    /// <summary>
    /// Notes the tree that has just grown on ground block (x, g, z), watched by <see cref="WatchTree"/> before it
    /// did: every block that is a tree's now and was something else.
    /// </summary>
    internal void NoteTree(int x, int g, int z, Sprout how, int owner)
    {
        var w = World;
        var (x0, z0, size) = Trees.Footprint(w, x, z);
        var tree = new SprungTree { Tick = _sim.Tick, How = how, Owner = owner, X = x0, Y = g + 1, Z = z0, Size = size };
        var (bx0, by0, bz0, bx1, by1, bz1) = _treeBox;
        int k = 0;
        for (int y = by0; y <= by1; y++)
        for (int bz = bz0; bz <= bz1; bz++)
        for (int bx = bx0; bx <= bx1; bx++, k++)
        {
            var now = w.Get(bx, y, bz);
            if (now == _treeRoom[k] || !(BlockInfo.IsTrunk(now) || BlockInfo.IsLeaves(now))) continue;
            tree.Blocks.Add((bx, y, bz));
            tree.Was.Add(_treeRoom[k]);
        }
        if (tree.Blocks.Count > 0) _sprung.Add(tree);
    }

    /// <summary>Trees that sprang up too long ago to be drawn growing are forgotten.</summary>
    private void DropOldSprouts()
    {
        int old = 0;
        while (old < _sprung.Count && _sprung[old].Tick <= _sim.Tick - SproutTicks) old++;
        if (old > 0) _sprung.RemoveRange(0, old);
    }
}
