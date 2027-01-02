using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>
/// A house breaks in stages while it stands. It is carried by its corners and by the stretches of wall between
/// them, its bays, and its roof over the room lies on those (see <see cref="BuildingFrame"/>):
///
/// <list type="bullet">
/// <item>a bay that has lost half of its wall (by the toughness of its blocks above the footing,
/// <see cref="BayLostShare"/>) gives way: what is left of it folds into the building, with the eaves on it, and the
/// roof it carried comes down after it (see <see cref="PhysicsSystem.FoldBay"/>); no more than half of a
/// building's bays go this way (see <see cref="MayGiveWay"/>);</item>
/// <item>a roof over the room that has lost a third of itself (<see cref="RoofLostShare"/>), knocked out or gone with
/// the bays that carried it, falls in, what is left of it, and leaves the shell standing (see
/// <see cref="PhysicsSystem.FallIn"/>).</item>
/// </list>
///
/// Then the shell comes down when the building falls, as ever (see <see cref="PhysicsSystem.BringDown"/>). A part
/// gives way once nothing more is falling, after the tops of towers go (see <c>CombatSystem.Parts.cs</c>) and before
/// anything is brought down.
///
/// What gives way was not knocked out blow by blow, and takes nothing from the building's health: its toughness is
/// owed (<see cref="Building.Unpaid"/>) and does not count toward the building's fall until blows have paid it off, half
/// of every blow from then on (see <see cref="HitBuildingFrom"/>). So a house takes as much to bring down as ever,
/// and at least half of what was built of it is still to come down when it does.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>The share of a bay's wall (one in this many, by toughness) that must be gone for the rest of the bay to fold in.</summary>
    public const int BayLostShare = 2;
    /// <summary>The share of the roof over the room (one in this many, by toughness) that must be gone for the rest of it to fall in.</summary>
    public const int RoofLostShare = 3;

    // Parts of houses that lost a block since they were last looked at: the building's id and the bay's index, or -1 for the roof.
    private readonly List<(int Building, int Part)> _frames = new();
    private readonly List<(int Building, int Part)> _framesNow = new();

    /// <summary>Bays that folded in, and roofs that fell in, while their buildings stood, so far (for the screenshot checks; not part of the state).</summary>
    public int BaysGivenWay { get; private set; }
    public int RoofsGivenWay { get; private set; }

    /// <summary>Block k of the building has just gone: if it was of a bay's wall or of the roof over the room, that part is looked at once nothing more is falling.</summary>
    private void NoteFrame(Building b, int k)
    {
        if (b.Shape.Frame is not { } frame) return;
        int bay = frame.BayOf(k);
        if (bay >= 0) _frames.Add((b.Id, bay));
        else if (frame.FallsIn && frame.InRoof(k)) _frames.Add((b.Id, -1));
    }

    /// <summary>
    /// The parts of houses that lost blocks: each that has lost its share, with something of it still standing, gives
    /// way now, in order of building, the bays before the roof. True if any went: their blocks are gone from the
    /// world and counted against their buildings as <see cref="Building.Unpaid"/>.
    /// </summary>
    private bool GiveWay()
    {
        if (_frames.Count == 0) return false;
        _framesNow.Clear();
        _framesNow.AddRange(_frames);
        _frames.Clear();
        // By building, and the roof (-1) after the bays: what a bay carried is gone before the roof is looked at.
        _framesNow.Sort((a, c) => a.Building != c.Building ? a.Building.CompareTo(c.Building) : (a.Part < 0 ? int.MaxValue : a.Part).CompareTo(c.Part < 0 ? int.MaxValue : c.Part));
        bool any = false;
        var last = (Building: -1, Part: -2);
        foreach (var part in _framesNow)
        {
            if (part == last) continue;
            last = part;
            if (Buildings.Get(part.Building) is not { } b || b.Shape.Frame is not { } frame) continue;
            int before = b.Lost;
            if (part.Part < 0)
            {
                if (!RoofLost(b, frame)) continue;
                var (x2, z2) = RoofBroken(b, frame);
                if (_sim.Physics.FallIn(b, x2, z2, b.LastHitBy, FireHasIt(b)) == 0) continue;
                foreach (int k in frame.Roof) Count(b, k);
                RoofsGivenWay++;
            }
            else
            {
                if (part.Part >= frame.Bays.Count) continue;
                var bay = frame.Bays[part.Part];
                if (!BayLost(b, bay) || !MayGiveWay(b, frame)) continue;
                if (_sim.Physics.FoldBay(b, bay, b.LastFromX2, b.LastFromZ2, b.LastHitBy, FireHasIt(b)) == 0) continue;
                foreach (int k in bay.Walls) Count(b, k);
                foreach (int k in bay.Eaves) Count(b, k);
                foreach (int k in bay.Carried) Count(b, k);
                BaysGivenWay++;
            }
            b.Unpaid += b.Lost - before;
            any = true;
        }
        return any;
    }

    /// <summary>
    /// True if fire has the building as a part of it gives way: a torch was put to it and it is ablaze (see
    /// <c>CombatSystem.Torches.cs</c>), or fire is what struck it just now. That part burns, if it is of timber or
    /// thatch (see <see cref="World.PhysicsSystem.BurnPart"/>), as the whole building burns down when fire has the
    /// last of it (see <see cref="HowItFalls"/>).
    /// </summary>
    private bool FireHasIt(Building b) =>
        b.Ablaze > 0 || (b.LastHitKind == HitKind.Fire && b.LastHurt >= 0 && _sim.Tick - b.LastHurt <= TakenTicks);

    /// <summary>Block k of the building, if it has just gone, counts against it now.</summary>
    private void Count(Building b, int k)
    {
        if (k >= b.Placed) return;
        var t = b.Shape.Blocks[k];
        Lose(b.X + t.X, b.Y + t.Y, b.Z + t.Z);
    }

    /// <summary>True if the bay has lost its share of its wall, by toughness, and something of it (or of the roof it carries) still stands.</summary>
    private bool BayLost(Building b, BuildingBay bay)
    {
        var shape = b.Shape;
        long all = 0, lost = 0;
        foreach (int k in bay.Walls)
        {
            if (k >= b.Placed) continue;
            int tough = shape.BlockToughness(k);
            all += tough;
            if (b.IsGone(k)) lost += tough;
        }
        return all > 0 && lost * BayLostShare >= all && (Stands(b, bay.Walls) || Stands(b, bay.Eaves) || Stands(b, bay.Carried));
    }

    /// <summary>
    /// True if one more bay of the building may give way while it stands: no more than half of its bays do, counting
    /// those that have no wall left whichever way it went. The others are worn down blow by blow and come down with
    /// the building, so there is always a shell left to fall.
    /// </summary>
    private static bool MayGiveWay(Building b, BuildingFrame frame)
    {
        int gone = 0;
        foreach (var bay in frame.Bays)
            if (!Stands(b, bay.Walls)) gone++;
        return (gone + 1) * 2 <= frame.Bays.Count;
    }

    /// <summary>True if the roof over the room has lost its share of itself, by toughness, and something of it still stands.</summary>
    private bool RoofLost(Building b, BuildingFrame frame)
    {
        if (!frame.FallsIn) return false;
        var shape = b.Shape;
        long all = 0, lost = 0;
        bool stands = false;
        foreach (int k in frame.Roof)
        {
            if (k >= b.Placed) continue;
            int tough = shape.BlockToughness(k);
            all += tough;
            if (b.IsGone(k)) lost += tough;
            else stands = true;
        }
        return stands && lost * RoofLostShare >= all;
    }

    /// <summary>True if any of those blocks of the building is placed and not gone.</summary>
    private static bool Stands(Building b, int[] blocks)
    {
        foreach (int k in blocks)
            if (k < b.Placed && !b.IsGone(k)) return true;
        return false;
    }

    /// <summary>Where the roof over the room is most broken: the middle of its blocks that are gone, in half blocks (the last blow's own place if none is).</summary>
    private static (int X2, int Z2) RoofBroken(Building b, BuildingFrame frame)
    {
        var blocks = b.Shape.Blocks;
        long x = 0, z = 0;
        int n = 0;
        foreach (int k in frame.Roof)
        {
            if (k >= b.Placed || !b.IsGone(k)) continue;
            x += blocks[k].X;
            z += blocks[k].Z;
            n++;
        }
        return n == 0 ? (b.LastFromX2, b.LastFromZ2) : (b.X * 2 + (int)((x * 2 + n) / n), b.Z * 2 + (int)((z * 2 + n) / n));
    }
}
