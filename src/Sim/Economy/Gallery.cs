using System.Collections.Generic;

namespace Rts.Sim.Economy;

/// <summary>How far a mine gallery under a wall has got (see <see cref="Gallery"/>).</summary>
public enum GalleryStage : byte
{
    /// <summary>Its sappers dig the way down and the gallery under the wall, propping the wall up as they go.</summary>
    Digging,
    /// <summary>Every prop is in and they are alight: when they burn through, the wall over them comes down.</summary>
    Burning,
}

/// <summary>Why a mine gallery came to an end (see <see cref="EconomySystem.GalleryEnded"/>).</summary>
public enum GalleryEnd : byte
{
    /// <summary>The props burnt through and the wall over them came down.</summary>
    Brought = 0,
    /// <summary>Defenders broke into the gallery and pulled its props: the wall stands.</summary>
    Countermined,
    /// <summary>Water got into the gallery and soaked its props (or put out the fire): the wall stands.</summary>
    Flooded,
    /// <summary>Nobody dug on at it for <see cref="EconomySystem.GalleryIdleTicks"/>: given up, the props left in.</summary>
    Abandoned,
}

/// <summary>
/// One step of digging a mine gallery: a sapper standing in column (<see cref="StandX"/>, <see cref="StandZ"/>) with its
/// feet at <see cref="StandY"/> clears column (<see cref="X"/>, <see cref="Z"/>) from <see cref="Low"/> to
/// <see cref="High"/>, and then, for a step under the wall, sets a prop at <see cref="Prop"/> in place of the ground the
/// wall stands on (-1 for a step of the way down, which has none).
/// </summary>
public sealed class GalleryStep
{
    public int X { get; }
    public int Z { get; }
    public int Low { get; }
    public int High { get; }
    public int Prop { get; }
    public int StandX { get; }
    public int StandY { get; }
    public int StandZ { get; }
    /// <summary>True once the step is dug (and propped).</summary>
    public bool Done { get; internal set; }

    internal GalleryStep(int x, int z, int low, int high, int prop, int standX, int standY, int standZ)
    {
        X = x;
        Z = z;
        Low = low;
        High = high;
        Prop = prop;
        StandX = standX;
        StandY = standY;
        StandZ = standZ;
    }

    /// <summary>True for a step under the wall: one that sets a prop.</summary>
    public bool Under => Prop >= 0;
}

/// <summary>
/// A mine gallery dug under an enemy wall to bring it down (<see cref="UndermineCommand"/>, see
/// <see cref="EconomySystem"/>'s <c>EconomySystem.Galleries.cs</c>): from a mouth on the attackers' side
/// (<see cref="MouthX"/>, <see cref="MouthZ"/>) its sappers dig down a level a column to <see cref="Deep"/>, then on under
/// the wall at that depth, and out to the side under the wall's next columns, taking out the ground the wall stands on
/// and setting timber props (<see cref="BlockType.Prop"/>) in its place. Once every prop is in, they fire them and get out;
/// when the props burn through (<see cref="BurnsAt"/>), the wall over them has nothing under it and falls into the gallery.
/// </summary>
public sealed class Gallery
{
    public int Id { get; }
    public int Owner { get; }
    /// <summary>The wall's owner: the side it is dug against.</summary>
    public int Against { get; }
    /// <summary>The building it was dug at (a wall section, gate or tower).</summary>
    public int Target { get; }
    public int MouthX { get; }
    public int MouthY { get; }
    public int MouthZ { get; }
    /// <summary>The way it runs under the wall, a unit step along x or z.</summary>
    public int DirX { get; }
    public int DirZ { get; }
    /// <summary>The level the gallery's floor is at, under the wall (feet level).</summary>
    public int Deep { get; }
    /// <summary>The steps of digging it, in order: the way down, then each column under the wall and those beside it.</summary>
    public IReadOnlyList<GalleryStep> Steps => _steps;
    public GalleryStage Stage { get; internal set; }
    /// <summary>The tick its props burn through (while <see cref="GalleryStage.Burning"/>).</summary>
    public long BurnsAt { get; internal set; }
    /// <summary>The tick it was fired.</summary>
    public long FiredAt { get; internal set; }
    /// <summary>The last tick a sapper of its owner was at work on it.</summary>
    public long WorkedAt { get; internal set; }
    /// <summary>Players (bits) who have heard it being dug, or seen it fired.</summary>
    public int HeardBy { get; internal set; }

    internal readonly List<GalleryStep> _steps;

    internal Gallery(int id, int owner, int against, int target, int mouthX, int mouthY, int mouthZ, int dirX, int dirZ, int deep,
        List<GalleryStep> steps, long tick)
    {
        Id = id;
        Owner = owner;
        Against = against;
        Target = target;
        MouthX = mouthX;
        MouthY = mouthY;
        MouthZ = mouthZ;
        DirX = dirX;
        DirZ = dirZ;
        Deep = deep;
        _steps = steps;
        WorkedAt = tick;
    }

    /// <summary>Steps done so far.</summary>
    public int StepsDone
    {
        get
        {
            int n = 0;
            foreach (var s in _steps) if (s.Done) n++;
            return n;
        }
    }

    /// <summary>Props set so far, and props it needs in all.</summary>
    public int PropsIn
    {
        get
        {
            int n = 0;
            foreach (var s in _steps) if (s.Under && s.Done) n++;
            return n;
        }
    }

    public int Props
    {
        get
        {
            int n = 0;
            foreach (var s in _steps) if (s.Under) n++;
            return n;
        }
    }

    /// <summary>True once its sappers are under the wall: at least one prop is in.</summary>
    public bool UnderWall => PropsIn > 0;

    /// <summary>True if the player has heard it (see <see cref="HeardBy"/>).</summary>
    public bool Heard(int player) => player is >= 0 and < 31 && (HeardBy & (1 << player)) != 0;

    /// <summary>The middle of the part under the wall: the first step under it (where the wall comes down).</summary>
    public (int X, int Y, int Z) Heart
    {
        get
        {
            foreach (var s in _steps)
                if (s.Under) return (s.X, s.Prop + 1, s.Z);
            return (MouthX, MouthY, MouthZ);
        }
    }

    internal void Mix(ref ulong h)
    {
        void M(ref ulong hh, long v) => hh = (hh ^ (ulong)v) * 1099511628211UL;
        M(ref h, Id);
        M(ref h, Owner);
        M(ref h, Against);
        M(ref h, Target);
        M(ref h, MouthX);
        M(ref h, MouthY);
        M(ref h, MouthZ);
        M(ref h, Deep);
        M(ref h, (int)Stage);
        M(ref h, BurnsAt);
        M(ref h, WorkedAt);
        M(ref h, HeardBy);
        foreach (var s in _steps) M(ref h, s.Done ? 1 : 0);
    }
}
