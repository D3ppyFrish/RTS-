using System;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// A tunnel's way under a wall, square across it: dug from a mouth <c>lead</c> columns out on the near side down to
/// <see cref="Deep"/> by the column before the wall (<see cref="Before"/>), on under it at that depth to the column past
/// its far face (<see cref="Past"/>), and up to the surface at the exit <c>rise</c> columns further (<see cref="Exit"/>,
/// feet at <see cref="ExitY"/>). Deep enough that the wall keeps its footing and stands. Shared by computer players'
/// waves (<c>AI/AiPlayer.Tunnels.cs</c>) and armies tunnelling in under their siege plan (<c>ArmySystem.Approach.cs</c>).
/// </summary>
public readonly record struct TunnelCrossing((int X, int Z) Mouth, (int X, int Z) Before, (int X, int Z) Past, (int X, int Z) Exit, int Deep, int ExitY)
{
    /// <summary>
    /// The crossing across building <paramref name="b"/> at (wx, wz), its near face, in direction (dx, dz); null if a
    /// tunnel cannot run there: something else built on the way, the wall more than a few columns thick, no room above
    /// bedrock to run <paramref name="depth"/> under its foot, water at the tunnel's level, the ground at the mouth or the
    /// exit too high for its leg to reach the depth in the columns it has, or either end where <paramref name="keepOff"/>
    /// says not to go.
    /// </summary>
    public static TunnelCrossing? Across(Simulation sim, Building b, int wx, int wz, int dx, int dz, int lead, int rise, int depth,
                                          Func<int, int, bool>? keepOff = null)
    {
        var w = sim.World;
        int deep = b.Y - depth;
        if (deep < 2) return null;
        // The far face: the last of the wall's columns along the line.
        int thick = 0;
        while (sim.Buildings.AtColumn(wx + (thick + 1) * dx, wz + (thick + 1) * dz) == b)
            if (++thick > 4) return null;
        int px = wx + (thick + 1) * dx, pz = wz + (thick + 1) * dz;
        int ex = px + rise * dx, ez = pz + rise * dz;
        int mx = wx - lead * dx, mz = wz - lead * dz;
        if (!w.InBounds(mx, 1, mz) || !w.InBounds(ex, 1, ez)) return null;
        for (int s = -lead; s <= thick + 1 + rise; s++)
        {
            if (s >= 0 && s <= thick) continue;
            int x = wx + s * dx, z = wz + s * dz;
            if (sim.Buildings.AtColumn(x, z) != null) return null;
            for (int y = deep - 1; y <= deep + 1; y++)
                if (w.Get(x, y, z) == BlockType.Water) return null;
        }
        int gm = Walk.GroundLevel(w, mx, mz), ge = Walk.GroundLevel(w, ex, ez);
        // Down from the mouth to the depth by the column before the wall (lead - 1 columns); up from the column past it
        // to the exit (rise columns).
        if (gm < 0 || gm - deep > lead - 1 || gm < b.Y - 1) return null;
        if (ge < 0 || ge - deep > rise || ge < b.Y - 1) return null;
        if (keepOff != null && (keepOff(mx, mz) || keepOff(ex, ez))) return null;
        return new TunnelCrossing((mx, mz), (wx - dx, wz - dz), (px, pz), (ex, ez), deep, ge);
    }
}
