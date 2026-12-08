using System;
using System.Collections.Generic;

namespace Rts.Sim;

/// <summary>
/// Forests screen sight (issue #314), as a grown orchard does: a unit or building sees only <see cref="ScreenDepth"/>
/// columns of trees in along each line, and nothing further, unless it looks down over them. A column counts as
/// trees when the top block in it is a tree's (a trunk or its crown, see <see cref="BlockInfo.IsTrunk"/> and
/// <see cref="BlockInfo.IsLeaves"/>) and that top is not below the viewer's eyes (one over the level it stands on).
/// Trees along a line add up, so a thin wood hides what is far behind it too.
/// <para>
/// A line's count is worked out ring by ring out from the viewer: a column's count is its own (1 for trees, else 0)
/// added to that of the column one ring nearer on its line (rounded to the nearest column), so every column
/// in sight costs one step, in whole numbers.
/// </para>
/// </summary>
public sealed partial class VisionSystem
{
    // Per column (x + z * SizeX), the level of its top block if that is a tree's, else -1; null until the first look
    // with fog of war on. Columns whose blocks changed since are noted and worked out again at the next look.
    private short[]? _canopy;
    private bool[] _stale = Array.Empty<bool>();
    private readonly List<int> _staleList = new();
    // Trees counted along the line to each column of the box (_thX0, _thZ0) _thW wide, while one Stamp runs.
    private int[] _through = Array.Empty<int>();
    private int _thX0, _thZ0, _thW;

    private void OnBlockChanged(int x, int y, int z)
    {
        if (_canopy is null) return;
        int i = x + z * _sizeX;
        if (_stale[i]) return;
        _stale[i] = true;
        _staleList.Add(i);
    }

    /// <summary>Brings the trees' tops up to date before a look.</summary>
    private void RefreshCanopy()
    {
        if (_canopy is null)
        {
            _canopy = new short[_sizeX * _sizeZ];
            _stale = new bool[_sizeX * _sizeZ];
            for (int z = 0; z < _sizeZ; z++)
            for (int x = 0; x < _sizeX; x++)
                _canopy[x + z * _sizeX] = CanopyTop(x, z);
            return;
        }
        foreach (int i in _staleList)
        {
            _stale[i] = false;
            _canopy[i] = CanopyTop(i % _sizeX, i / _sizeX);
        }
        _staleList.Clear();
    }

    /// <summary>The level of column (x, z)'s top block if it is a tree's (trunk or crown), else -1.</summary>
    private short CanopyTop(int x, int z)
    {
        var w = _sim.World;
        int cs = VoxelWorld.ChunkSize, cx = x / cs, cz = z / cs;
        for (int y = w.SizeY - 1; y >= 0; y--)
        {
            if (!w.IsChunkAllocated(cx, y / cs, cz)) { y = y / cs * cs; continue; } // empty air
            var b = w.Get(x, y, z);
            if (b == BlockType.Air) continue;
            return BlockInfo.IsLeaves(b) || BlockInfo.IsTrunk(b) ? (short)y : (short)-1;
        }
        return -1;
    }

    /// <summary>
    /// True if trees screen column (x, z) from the viewer: the top of trees in it, or of a tree on a column of the
    /// tree-filled stretch looked through, reaches its eyes (see <see cref="ScreenDepth"/>). Only after
    /// <see cref="TreesNear"/> said true, for a column of the box it was given.
    /// </summary>
    private bool InTrees(int x, int z) => _through[(x - _thX0) + (z - _thZ0) * _thW] > ScreenDepth;

    /// <summary>
    /// Counts the trees along the viewer's lines of sight to every column of the box (x0, z0)-(x1, z1) (cut to the
    /// map), which holds the viewer. False (and nothing counted) if no trees there reach its eyes.
    /// </summary>
    private bool TreesNear(int x0, int z0, int x1, int z1)
    {
        if (_viewer is not { } v || _canopy is null) return false;
        x0 = Math.Max(0, x0); z0 = Math.Max(0, z0);
        x1 = Math.Min(_sizeX - 1, x1); z1 = Math.Min(_sizeZ - 1, z1);
        if (v.X < x0 || v.X > x1 || v.Z < z0 || v.Z > z1) return false;
        int eye = v.Y + 1;
        bool any = false;
        for (int z = z0; z <= z1 && !any; z++)
            for (int x = x0; x <= x1; x++)
                if (_canopy[x + z * _sizeX] >= eye) { any = true; break; }
        if (!any) return false;

        _thX0 = x0; _thZ0 = z0; _thW = x1 - x0 + 1;
        int size = _thW * (z1 - z0 + 1);
        if (_through.Length < size) _through = new int[Math.Max(size, 2 * _through.Length)];
        _through[(v.X - x0) + (v.Z - z0) * _thW] = 0; // its own column is not counted
        int rings = Math.Max(Math.Max(v.X - x0, x1 - v.X), Math.Max(v.Z - z0, z1 - v.Z));
        for (int m = 1; m <= rings; m++)
        {
            for (int dz = -m; dz <= m; dz++)
            {
                int z = v.Z + dz;
                if (z < z0 || z > z1) continue;
                bool edge = dz == -m || dz == m;
                for (int dx = -m; dx <= m; dx += edge ? 1 : 2 * m)
                {
                    int x = v.X + dx;
                    if (x < x0 || x > x1) continue;
                    // The column one ring nearer on the line (it lies between the viewer and this one, so in the box).
                    int px = v.X + Nearer(dx, m), pz = v.Z + Nearer(dz, m);
                    int own = _canopy[x + z * _sizeX] >= eye ? 1 : 0;
                    _through[(x - x0) + (z - z0) * _thW] = _through[(px - x0) + (pz - z0) * _thW] + own;
                }
            }
        }
        return true;
    }

    /// <summary>d * (m - 1) / m rounded to the nearest whole number (halves away from zero).</summary>
    private static int Nearer(int d, int m)
    {
        int n = d * (m - 1);
        return (2 * n + Math.Sign(n) * m) / (2 * m);
    }
}
