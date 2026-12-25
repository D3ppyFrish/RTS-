using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Automation;

/// <summary>
/// Governors building the player's chosen blueprints (<see cref="GovernorBlueprintsCommand"/>): once a governed town has
/// nothing more pressing to put up (the houses and farms it needs and what its focus asks for come first), its governor
/// lays the next of the chosen blueprints it has built fewest of in this town, up to <see cref="GovernorBlueprintRepeats"/>
/// of each, on the nearest ground round the hall where every building fits (turned whichever way fits), clear of roads
/// and, in Zones mode, of ground kept clear. The blueprint is then built as any (see EconomySystem.Blueprints.cs), keeping
/// the player's reserve, and the governor waits on it, spending on nothing else it would choose, until it is done.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>How many of each chosen blueprint a governor lays in its town.</summary>
    public const int GovernorBlueprintRepeats = 2;
    /// <summary>Columns from the hall's middle a governor's blueprint is looked for, nearest first, in steps of this.</summary>
    public const int BlueprintRingStep = 4;
    /// <summary>The nearest a governor's blueprint's middle is put to the hall's.</summary>
    public const int BlueprintRingMin = 10;

    // By player: the blueprints its governors may build, in order.
    private readonly SortedDictionary<int, Blueprint[]> _governorBlueprints = new();
    // Blueprints laid by each hall's governor, by (hall, name), in the order laid; only looked up and counted.
    private readonly List<(int Hall, string Name)> _laid = new();

    /// <summary>The blueprints the player's governors may build, in order (none if not set).</summary>
    public IReadOnlyList<Blueprint> GovernorBlueprints(int player) =>
        _governorBlueprints.TryGetValue(player, out var list) ? list : Array.Empty<Blueprint>();

    internal void Apply(GovernorBlueprintsCommand c)
    {
        var list = new List<Blueprint>();
        foreach (var bp in c.Blueprints)
            if (bp.Pieces.Count is > 0 and <= Blueprint.MaxPieces && list.Count < 16) list.Add(bp);
        if (list.Count == 0) _governorBlueprints.Remove(c.PlayerId);
        else _governorBlueprints[c.PlayerId] = list.ToArray();
    }

    /// <summary>
    /// The hall's governor's blueprint: the name of the one it is building, or of one it has just laid; null if it has
    /// none to build now.
    /// </summary>
    private string? GovernorBlueprint(int p, Building hall, GovernorMode mode, int cx, int cz)
    {
        foreach (var o in Economy.Blueprints)
            if (o.Hall == hall.Id) return o.Name; // still building it
        if (!_governorBlueprints.TryGetValue(p, out var chosen)) return null;
        Blueprint? next = null;
        int fewest = GovernorBlueprintRepeats;
        foreach (var bp in chosen)
        {
            int n = 0;
            foreach (var (h, name) in _laid)
                if (h == hall.Id && name == bp.Name) n++;
            if (n < fewest) (next, fewest) = (bp, n);
        }
        if (next == null) return null;
        // It starts once the first of it can be paid for, keeping the reserve.
        var first = FirstToBuild(p, next);
        if (first == null || !Economy.CanAffordKeeping(p, first.Cost)) return null;
        if (BlueprintRoom(p, next, mode, cx, cz) is not { } spot) return null;
        _laid.Add((hall.Id, next.Name));
        Issue(new BlueprintCommand(p, Array.Empty<int>(), next, spot.X, spot.Z, spot.Turns, hall.Id));
        return next.Name;
    }

    /// <summary>The building of the blueprint that is started first wherever it goes (its lowest rank), or null.</summary>
    private BuildingDef? FirstToBuild(int p, Blueprint bp)
    {
        BuildingDef? best = null;
        foreach (var piece in bp.Pieces)
        {
            if (!_sim.Content.TryGetBuilding(piece.Building, out var d)) continue;
            d = Economy.Faction(p).Own(d);
            if (best == null || EconomySystem.BuildRank(d) < EconomySystem.BuildRank(best)) best = d;
        }
        return best;
    }

    /// <summary>The nearest spot round the hall's middle (cx, cz) where the whole blueprint fits, and its turn; null if none.</summary>
    private (int X, int Z, int Turns)? BlueprintRoom(int p, Blueprint bp, GovernorMode mode, int cx, int cz)
    {
        for (int r = BlueprintRingMin; r <= GovernRadius; r += BlueprintRingStep)
        for (int k = 0; k < 8 * r; k += BlueprintRingStep)
        {
            // Round the square ring of radius r, from its north-west corner clockwise.
            int side = k / (2 * r), along = k % (2 * r);
            var (x, z) = side switch
            {
                0 => (cx - r + along, cz - r),
                1 => (cx + r, cz - r + along),
                2 => (cx + r - along, cz + r),
                _ => (cx - r, cz + r - along),
            };
            for (int turns = 0; turns < 4; turns++)
            {
                var spots = Economy.LayOut(p, bp, x, z, turns, quick: true);
                if (spots.Count == 0 || !spots.TrueForAll(s => s.Fits && s.Result != PlaceResult.Locked) || spots.Count < Known(bp)) continue;
                if (spots.Exists(s => OnRoad(s.X, s.Z, s.X + s.Def.SizeX - 1, s.Z + s.Def.SizeZ - 1)
                                      || mode == GovernorMode.Zones && Economy.ZoneAt(p, s.X + s.Def.SizeX / 2, s.Z + s.Def.SizeZ / 2) == ZoneKind.KeepClear))
                    continue;
                return (x, z, turns);
            }
        }
        return null;
    }

    /// <summary>The blueprint's buildings of known ids.</summary>
    private int Known(Blueprint bp)
    {
        int n = 0;
        foreach (var piece in bp.Pieces)
            if (_sim.Content.TryGetBuilding(piece.Building, out _)) n++;
        return n;
    }
}
