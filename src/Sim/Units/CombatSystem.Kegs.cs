using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// Powder kegs (<see cref="UnitDef.Keg"/>, the goblins' gadget): a keg bomber goes only at buildings, like a ram,
/// and its first blow at one lights its keg. The keg blows up where it stands: the building it struck takes the keg's
/// damage as a blast (a thick wall, gate or tower topples away from it, see <see cref="Topple"/>), every other enemy
/// building within the keg's reach of the spot on the struck building nearest the bomber takes half as a plain blow,
/// every enemy unit there takes a blow of the bomber's own damage as a splash, the open ground round the bomber is
/// blown out in a crater, trees there catch fire, and the bomber dies in its own blast. Its own side's buildings and units are spared.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Kegs blown up since the match began.</summary>
    public long KegsBlown { get; private set; }

    /// <summary>How many levels above or below the bomber's feet a building or unit can be and still be caught in the blast.</summary>
    public const int KegHeight = 3;

    private readonly List<Building> _blasted = new();

    /// <summary>Unit i, carrying a keg, has struck building b: the keg goes off there, and i dies in the blast.</summary>
    private void Blow(int i, UnitDef def, Building b)
    {
        var u = U;
        var keg = def.Keg!;
        int owner = u.Owner[i], y = u.Y[i];
        Fix64 x = Clamp(u.X[i], b.X, b.MaxX + 1), z = Clamp(u.Z[i], b.Z, b.MaxZ + 1);
        KegsBlown++;
        _shots.Add(new Shot(_sim.Tick, u.Id[i], u.X[i], u.Y[i], u.Z[i], x, b.Y + 1, z, Ranged: false, Splash: true));

        // The buildings in reach, in the store's order (the same in every run), each hit once from the blast.
        _blasted.Clear();
        Fix64 r2 = keg.Radius * keg.Radius;
        foreach (var w in Buildings.All)
        {
            if (w.Planned || !Hostile(owner, w.Owner)) continue;
            if (w.Y > y + KegHeight || w.Y + w.Shape.Height < y - KegHeight) continue;
            Fix64 dx = Clamp(x, w.X, w.MaxX + 1) - x, dz = Clamp(z, w.Z, w.MaxZ + 1) - z;
            if (dx * dx + dz * dz <= r2) _blasted.Add(w);
        }
        foreach (var w in _blasted)
        {
            if (Buildings.Get(w.Id) != w) continue; // brought down with another already
            // The building it was set against takes the whole blast; the others round it half, as plain blows.
            if (w == b) HitBuildingFrom(w, keg.Damage, x, z, owner, undermine: false, blast: true, kind: HitKind.Blast);
            else HitBuildingFrom(w, keg.Damage / 2, x, z, owner, undermine: false, kind: HitKind.Blast);
        }

        // Enemies standing round it.
        Near(x, y, z, keg.Radius, KegHeight, owner, allies: false, _near);
        foreach (int j in _near)
            if (j != i) Wound(i, def, j, splash: true);

        Crater(u.X[i], y, u.Z[i], keg.Crater);
        Kindle(x.FloorToInt(), y, z.FloorToInt(), owner);
        // The bomber goes up with its keg.
        _pending[i] = Math.Max(_pending[i], u.Hp[i]);
        u.ChargeLeft[i] = 0;
    }
}
