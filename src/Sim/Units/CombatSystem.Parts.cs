using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>
/// The towers of a building that has towers of its own (<see cref="BuildingDef.Parts"/>: a citadel's corner towers
/// and great tower, a fortress's two) can be shot off it while it stands. A tower's top is what of it stands
/// free of the building's walls and roof (from <see cref="BuildingDef.FreeFrom"/> up). When a blow leaves a third
/// of the top gone (by the toughness of its blocks, <see cref="TopLostShare"/>), the rest of the top goes over as one
/// piece, as a tower does (see <see cref="PhysicsSystem.ToppleTop"/>): away from the blow where there is room, onto
/// the building's own roof if that is the way, crushing whoever and wrecking whatever it lands on. The building
/// stands on, the tower a stump level with the roof; what went over counts against the building like any other
/// block it loses, so it may be what brings the rest down (see <see cref="PhysicsSystem.BringDown"/>, where the towers
/// that still stand go over one after another).
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>The share of a tower's top (one in this many, by toughness) that must be gone for the rest of the top to go over.</summary>
    public const int TopLostShare = 3;

    // Towers that lost a block of their top since they were last looked at: the building's id and the part's index.
    private readonly List<(int Building, int Part)> _tops = new();

    /// <summary>Tops of towers shot off buildings that stood on, so far (for the screenshot checks; not part of the state).</summary>
    public int TopsShotOff { get; private set; }

    /// <summary>Block k of the building has just gone: if it was of a tower's top, the tower is looked at once nothing more is falling.</summary>
    private void NoteTop(Building b, int k)
    {
        var shape = b.Shape;
        if (shape.Parts.Count == 0) return;
        var t = shape.Blocks[k];
        if (shape.PartAt(t.X, t.Z) is { } p && t.Y >= shape.FreeFrom(p) && p.Tall(shape)) _tops.Add((b.Id, p.Index));
    }

    /// <summary>
    /// The towers that lost blocks of their tops: each whose top is a third gone, with enough of it standing to go
    /// over (<see cref="PhysicsSystem.HeavyBlocks"/>), loses the rest of it now, in order of building and part. True
    /// if any went: their blocks are gone from the world, to be counted against their buildings like any others.
    /// </summary>
    private bool ToppleTops()
    {
        if (_tops.Count == 0) return false;
        _tops.Sort();
        bool any = false;
        var last = (Building: -1, Part: -1);
        foreach (var top in _tops)
        {
            if (top == last) continue;
            last = top;
            if (Buildings.Get(top.Building) is not { } b || top.Part >= b.Shape.Parts.Count) continue;
            var p = b.Shape.Parts[top.Part];
            if (!TopLost(b, p) || !_sim.Physics.ToppleTop(b, p, b.LastFromX2, b.LastFromZ2, b.LastHitBy)) continue;
            TopsShotOff++;
            any = true;
        }
        _tops.Clear();
        return any;
    }

    /// <summary>True if a third of the tower's top is gone, by toughness, and enough of it still stands to go over.</summary>
    private static bool TopLost(Building b, BuildingPart p)
    {
        var shape = b.Shape;
        int free = shape.FreeFrom(p), standing = 0;
        long all = 0, lost = 0;
        foreach (int k in shape.PartBlocks(p.Index))
        {
            if (k >= b.Placed || shape.Blocks[k].Y < free) continue;
            int tough = shape.BlockToughness(k);
            all += tough;
            if (b.IsGone(k)) lost += tough;
            else standing++;
        }
        return standing >= PhysicsSystem.HeavyBlocks && lost * TopLostShare >= all;
    }
}
