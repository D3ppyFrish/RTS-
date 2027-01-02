using System;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// How a building that falls comes down, by the whole fight and not only by its last blow (see
/// <see cref="World.PhysicsSystem.BringDown"/>, which is told what it fell to and where that came from).
///
/// The last blow is the one that brings it down. If that is a blast or a great weight, its force is what throws the
/// building apart or flattens it: the building falls by that blow, from where it came. That is, if there is force
/// enough in it: blasts (or weights) are what took the most of the building, or the blow itself is heavy for a
/// building of its size (<see cref="HeavyBlow"/>; all that lands of its kind within a second is one blow, see
/// <see cref="BlowSpan"/>). A catapult's stone that finishes a citadel the rams have cut from under does not blow it
/// apart, and the top of its own great tower landing on a citadel shot to pieces does not flatten it. Any other last
/// blow is only the last of many, and so is no blow at all: a building that goes some time after it was last struck,
/// the ground dug or opened from under it. Then:
///
/// <list type="bullet">
/// <item>the building gives way where it is most broken. The middle of the blocks it has lost, each by its
/// toughness (see <see cref="Broken"/>), stands for where the blow came from: the roof falls in from its holes, the
/// walls nearest them go first, a tower goes over away from them, and of a citadel's towers the nearest to them is
/// the first. So a hall battered from the east all the fight and finished by an arrow from the west gives way on
/// the east. One with nothing gone, or broken as much on every side, falls by its last blow;</item>
/// <item>what took the most of it says how (see <see cref="MainHurt"/> and <see cref="Building.TakenBy"/>): one
/// that fire took the most of burns down though a sword finished it, and one that rams and sappers took the most of
/// is cut from under, the wall by its breach folding first and the roof sliding after it
/// (<see cref="HitKind.Undermine"/>), though an arrow finished it. Fire that lands the last blow burns it as ever,
/// and where blasts or weights took the most but did not land the last blow, their force is spent: it falls to the
/// blow that did.</item>
/// </list>
///
/// A tower's top shot off a building that stands on goes by the blow that shot it off (see
/// <c>CombatSystem.Parts.cs</c>), as before.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Most ticks after a blow that a block going is counted as taken by it (see <see cref="Building.GoneBy"/>): what the blow knocked out, and what that held up.</summary>
    public const int TakenTicks = 1;

    /// <summary>
    /// Half blocks the middle of what a building has lost may lie from the building's own middle, each way, and the
    /// building still count as broken as much on every side (see <see cref="Broken"/>).
    /// </summary>
    public const int EvenlyBroken = 1;

    /// <summary>
    /// A blast or a great weight that lands the last blow on a building it has not taken the most of is heavy enough to
    /// throw it apart or flatten it all the same if it deals at least one part in this many of all the building can
    /// bear (<see cref="Building.MaxHealth"/>) at that one blow (<see cref="Building.Force"/>).
    /// </summary>
    public const int HeavyBlow = 8;

    /// <summary>
    /// Ticks from the first of them within which blasts, or great weights, landing on a building are one blow (see
    /// <see cref="Building.Force"/>): a volley's stones, the pieces of a tower coming down on it one after another.
    /// </summary>
    public const int BlowSpan = Simulation.TicksPerSecond;

    /// <summary>
    /// What the building falls to, and where that came from in half blocks (<see cref="int.MinValue"/> for nowhere: its
    /// own middle), for <see cref="World.PhysicsSystem.BringDown"/>: see the class remarks.
    /// </summary>
    public (HitKind Cause, int FromX2, int FromZ2) HowItFalls(Building b)
    {
        // The blow that brings it down has only just landed. One that goes some time after it was last struck (the
        // ground dug or opened from under it) falls to no blow: whatever that one was, its force is long spent.
        bool struck = b.LastHurt >= 0 && _sim.Tick - b.LastHurt <= TakenTicks;
        var last = struck ? b.LastHitKind : HitKind.Blow;
        var main = MainHurt(b);
        bool force = last is HitKind.Blast or HitKind.Crush;
        if (force && (main == last || (long)b.Force * HeavyBlow >= b.MaxHealth)) return (last, b.LastFromX2, b.LastFromZ2);
        // Only the last of many: a blast or a weight without the force for it counts as any blow, and those that took
        // the most but did not land the last blow have spent theirs.
        if (force) last = HitKind.Blow;
        var cause = last == HitKind.Fire ? HitKind.Fire : main is HitKind.Blast or HitKind.Crush ? last : main;
        return Broken(b, out int x2, out int z2) ? (cause, x2, z2) : (cause, b.LastFromX2, b.LastFromZ2);
    }

    /// <summary>
    /// The kind of blow that has taken the most of the building since it was last whole, by the toughness of the
    /// blocks it took (see <see cref="Building.TakenBy"/>); among equals the kind of its last blow, then the first
    /// in <see cref="HitKind"/>. The kind of its last blow if none has taken any.
    /// </summary>
    public static HitKind MainHurt(Building b)
    {
        var main = b.LastHitKind;
        int most = b.TakenBy(main);
        for (int k = 0; k < Building.HitKinds; k++)
            if (b.TakenBy((HitKind)k) > most) (main, most) = ((HitKind)k, b.TakenBy((HitKind)k));
        return main;
    }

    /// <summary>
    /// Where the building is most broken: the middle of the blocks it has lost (knocked out, fallen or dug away, and
    /// not put back), each counted by its toughness, in half blocks. False if it has lost none, or that middle lies
    /// within <see cref="EvenlyBroken"/> of the building's own middle both ways: it is broken as much on every side.
    ///
    /// A house's roof that has fallen in (see <c>CombatSystem.Frames.cs</c>) is gone all over, and says nothing of
    /// where the house is broken: with none of the roof over its room left, that roof is not counted.
    /// </summary>
    public static bool Broken(Building b, out int x2, out int z2)
    {
        (x2, z2) = (int.MinValue, int.MinValue);
        var gone = b.Gone;
        if (gone == null) return false;
        var shape = b.Shape;
        var blocks = shape.Blocks;
        var roof = shape.Frame is { FallsIn: true } frame ? frame : null;
        if (roof != null)
            foreach (int k in roof.Roof)
                if (k >= b.Placed || k >= gone.Length || !gone[k])
                {
                    roof = null; // some of it is still up (or was never built)
                    break;
                }
        long sum = 0, sumX = 0, sumZ = 0;
        for (int k = 0; k < b.Placed && k < gone.Length; k++)
        {
            if (!gone[k] || (roof != null && roof.InRoof(k))) continue;
            int tough = shape.BlockToughness(k);
            sum += tough;
            sumX += (long)tough * (blocks[k].X * 2 + 1);
            sumZ += (long)tough * (blocks[k].Z * 2 + 1);
        }
        if (sum <= 0) return false;
        // Rounded to the nearest half block (the sums are never negative: a block's place is counted from the corner).
        int cx = (int)((sumX * 2 + sum) / (sum * 2)), cz = (int)((sumZ * 2 + sum) / (sum * 2));
        if (Math.Abs(cx - shape.SizeX) <= EvenlyBroken && Math.Abs(cz - shape.SizeZ) <= EvenlyBroken) return false;
        (x2, z2) = (b.X * 2 + cx, b.Z * 2 + cz);
        return true;
    }
}
