using System;
using System.Collections.Generic;

namespace Rts.Sim.Economy;

/// <summary>What a zone painted for a governor in Zones mode is for (issue #326, see <see cref="ZoneCommand"/>).</summary>
public enum ZoneKind : byte
{
    /// <summary>No zone: painting it rubs zones out.</summary>
    None,
    /// <summary>Houses.</summary>
    Homes,
    /// <summary>Farms and orchards.</summary>
    Farms,
    /// <summary>Storehouses, quarries, mines, smelters, workshops and everything else that is not a home, farm or for war.</summary>
    Industry,
    /// <summary>Barracks, towers and the other buildings of war.</summary>
    Military,
    /// <summary>A wall: the governor lays one along the zone, with a gate in the middle of a long one.</summary>
    Wall,
    /// <summary>Nothing is built here, in Zones mode or On.</summary>
    KeepClear,
}

/// <summary>A zone a player painted: columns [X1, X2] by [Z1, Z2].</summary>
public readonly record struct Zone(int Owner, ZoneKind Kind, int X1, int Z1, int X2, int Z2)
{
    /// <summary>Most columns on a side of one zone.</summary>
    public const int MaxSide = 64;
    /// <summary>Most zones a player has painted at once; more are refused until some are rubbed out.</summary>
    public const int MaxPerPlayer = 128;

    public bool Contains(int x, int z) => x >= X1 && x <= X2 && z >= Z1 && z <= Z2;

    /// <summary>The columns of a wall zone, in order: along its longer side, through its middle.</summary>
    public List<(int X, int Z)> WallLine()
    {
        var cols = new List<(int, int)>();
        if (X2 - X1 >= Z2 - Z1)
            for (int x = X1; x <= X2; x++) cols.Add((x, (Z1 + Z2) / 2));
        else
            for (int z = Z1; z <= Z2; z++) cols.Add(((X1 + X2) / 2, z));
        return cols;
    }
}

/// <summary>
/// Governor zones (issue #326, <see cref="ZoneCommand"/>): each player paints zones for their governors in
/// Zones mode. A column's zone is the last painted over it (a <see cref="ZoneKind.None"/> zone rubs out
/// what was under it); an older zone a newer one covers wholly is dropped.
/// </summary>
public sealed partial class EconomySystem
{
    // In the order they were painted, so the last over a column wins.
    private readonly List<Zone> _zones = new();

    /// <summary>Every player's zones, oldest first.</summary>
    public IReadOnlyList<Zone> Zones => _zones;

    internal void Apply(ZoneCommand c)
    {
        int p = c.PlayerId;
        if (!HasPlayer(p) || !Enum.IsDefined(c.Kind)) return;
        int x1 = Math.Max(0, Math.Min(c.X1, c.X2)), x2 = Math.Min(World.SizeX - 1, Math.Max(c.X1, c.X2));
        int z1 = Math.Max(0, Math.Min(c.Z1, c.Z2)), z2 = Math.Min(World.SizeZ - 1, Math.Max(c.Z1, c.Z2));
        if (x1 > x2 || z1 > z2 || x2 - x1 >= Zone.MaxSide || z2 - z1 >= Zone.MaxSide) return;
        var zone = new Zone(p, c.Kind, x1, z1, x2, z2);
        _zones.RemoveAll(o => o.Owner == p && o.X1 >= x1 && o.X2 <= x2 && o.Z1 >= z1 && o.Z2 <= z2);
        if (c.Kind == ZoneKind.None && !Under(p, x1, z1, x2, z2)) return; // nothing left under it to rub out
        int count = 0;
        foreach (var o in _zones)
            if (o.Owner == p) count++;
        if (count >= Zone.MaxPerPlayer) return;
        _zones.Add(zone);
    }

    /// <summary>True if a zone of the player's overlaps columns [x1, x2] by [z1, z2].</summary>
    private bool Under(int p, int x1, int z1, int x2, int z2)
    {
        foreach (var o in _zones)
            if (o.Owner == p && o.X1 <= x2 && o.X2 >= x1 && o.Z1 <= z2 && o.Z2 >= z1) return true;
        return false;
    }

    /// <summary>The kind of the player's zone on column (x, z), or <see cref="ZoneKind.None"/>.</summary>
    public ZoneKind ZoneAt(int p, int x, int z)
    {
        for (int k = _zones.Count - 1; k >= 0; k--)
        {
            var o = _zones[k];
            if (o.Owner == p && o.Contains(x, z)) return o.Kind;
        }
        return ZoneKind.None;
    }

    /// <summary>True if the player has a zone of that kind anywhere.</summary>
    public bool HasZone(int p, ZoneKind kind)
    {
        foreach (var o in _zones)
            if (o.Owner == p && o.Kind == kind) return true;
        return false;
    }

    /// <summary>The kind of zone a building of that kind goes in.</summary>
    public static ZoneKind ZoneFor(BuildingKind kind) => kind switch
    {
        BuildingKind.House => ZoneKind.Homes,
        BuildingKind.Farm or BuildingKind.Orchard => ZoneKind.Farms,
        BuildingKind.Wall or BuildingKind.Gate => ZoneKind.Wall,
        BuildingKind.Barracks or BuildingKind.Tower or BuildingKind.ListeningPost => ZoneKind.Military,
        _ => ZoneKind.Industry,
    };

    private void MixZones(ref ulong h)
    {
        h = (h ^ (ulong)_zones.Count) * 1099511628211UL;
        foreach (var o in _zones)
        {
            h = (h ^ (ulong)o.Owner) * 1099511628211UL;
            h = (h ^ (ulong)o.Kind) * 1099511628211UL;
            h = (h ^ (ulong)o.X1) * 1099511628211UL;
            h = (h ^ (ulong)o.Z1) * 1099511628211UL;
            h = (h ^ (ulong)o.X2) * 1099511628211UL;
            h = (h ^ (ulong)o.Z2) * 1099511628211UL;
        }
    }
}
