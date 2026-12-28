using System;
using System.Runtime.InteropServices;
using Godot;
using Rts.Sim;

namespace Rts.Game;

/// <summary>
/// See-through tree canopies over units (issue #311): where a unit you can see stands, the leaves that would hide it
/// from the camera are drawn see-through, so units in the woods can be seen (and clicked: picking is by where a unit
/// is drawn on screen, not by what is in front of it). The terrain shaders (<see cref="TerrainMaterials"/>) read this
/// mask: a window of columns around where the camera looks, each texel the height of the feet (blocks, plus one) of a
/// unit standing in or near that column, or 0 for none. A leaf follows the view ray on from itself, and fades where
/// the ray passes through a unit there. Only the look: nothing of the rules.
/// </summary>
public sealed class CanopyMask
{
    /// <summary>How many columns the window is on a side, centred on where the camera looks.</summary>
    public const int Size = 256;

    private readonly Simulation _sim;
    private readonly FogOfWar _fog;
    private readonly HeightSlice _slice;
    private readonly float[] _feet = new float[Size * Size];
    private readonly float[] _last = new float[Size * Size];
    private readonly Image _image;
    private Vector2I _origin = new(int.MinValue, int.MinValue);

    public CanopyMask(Simulation sim, FogOfWar fog, HeightSlice slice)
    {
        (_sim, _fog, _slice) = (sim, fog, slice);
        _image = Image.CreateFromData(Size, Size, false, Image.Format.Rf, MemoryMarshal.AsBytes(_feet.AsSpan()).ToArray());
        Texture = ImageTexture.CreateFromImage(_image);
    }

    public ImageTexture Texture { get; }

    /// <summary>The column at the window's corner.</summary>
    public Vector2I Origin => _origin;

    /// <summary>Marks where the units you see stand this frame, in a window around <paramref name="focus"/> (metres). True if the mask changed.</summary>
    public bool Update(Vector3 focus, float alpha)
    {
        var origin = new Vector2I(
            (int)MathF.Floor(focus.X / ChunkMesher.BlockSize) - Size / 2,
            (int)MathF.Floor(focus.Z / ChunkMesher.BlockSize) - Size / 2);
        Array.Clear(_feet);
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Aboard[i] != 0 || !_fog.Shows(i) || !_slice.Shows(u.Y[i])) continue;
            float x = Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), alpha);
            float z = Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), alpha);
            float y = Mathf.Lerp(u.PrevY[i], u.Y[i], alpha) + UnitRenderer.DeckOffset(_sim, i);
            var shift = UnitRenderer.ShiftAt(_sim, i); // on a ladder (UnitRenderer.Climbs.cs); DeckOffset has its height
            (x, z) = (x + shift.X, z + shift.Z);
            int cx = (int)MathF.Floor(x) - origin.X, cz = (int)MathF.Floor(z) - origin.Y;
            // The columns within 2 of the unit's (corners cut), so the clearing is wider than the unit.
            for (int dz = -2; dz <= 2; dz++)
            for (int dx = -2; dx <= 2; dx++)
            {
                if (dx * dx + dz * dz > 5) continue;
                int tx = cx + dx, tz = cz + dz;
                if (tx < 0 || tz < 0 || tx >= Size || tz >= Size) continue;
                ref float f = ref _feet[tz * Size + tx];
                // The lowest unit in a column: leaves are above it either way.
                f = f == 0 ? y + 1 : MathF.Min(f, y + 1);
            }
        }
        if (origin == _origin && _feet.AsSpan().SequenceEqual(_last)) return false;
        _origin = origin;
        _feet.CopyTo(_last, 0);
        _image.SetData(Size, Size, false, Image.Format.Rf, MemoryMarshal.AsBytes(_feet.AsSpan()).ToArray());
        Texture.Update(_image);
        return true;
    }
}
