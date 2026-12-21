using Godot;

namespace Rts.Game;

/// <summary>
/// Models still laid out in boxes (the totems over the city-states' and the wild lairs' poles) drawn in the low-poly look
/// (<see cref="ChunkRenderer.LowPoly"/>): each box as a block with its upright edges cut back (<see cref="LowPolyKit.Block"/>),
/// flat-shaded, so a carved pole and its head read as hewn faces rather than voxels; a box laid over another is drawn a
/// hair larger so its paint shows. Boxes keep their voxel extents, so a band still stacks on the band under it.
/// </summary>
public static partial class UnitModels
{
    /// <summary>Model <paramref name="model"/> in the low-poly look, or its voxels where it has none (or the voxel looks are on).</summary>
    public static ArrayMesh BuildCarved(string model)
    {
        if (!ChunkRenderer.LowPoly || Make(model) is not { Cut: false, Boxes.Count: > 0 } b || IsBoat(model)) return Build(model);
        return LowPoly(b) ?? Build(model);
    }

    private static ArrayMesh? LowPoly(Builder b)
    {
        var k = new LowPolyKit((uint)b.Boxes.Count);
        for (int i = 0; i < b.Boxes.Count; i++)
        {
            var (lo, hi, c) = b.Boxes[i];
            float grow = 0.03f * i;
            var a = new Vector3(lo.X, lo.Y, lo.Z) - new Vector3(grow, grow * 0.5f, grow);
            var z = new Vector3(hi.X + 1, hi.Y + 1, hi.Z + 1) + new Vector3(grow, grow * 0.5f, grow);
            float thin = Mathf.Min(z.X - a.X, z.Z - a.Z);
            k.Block(a, z, c, thin >= 3f ? 0.9f : thin >= 2f ? 0.45f : 0.2f);
        }
        return k.ToMesh(VoxelSize);
    }
}
