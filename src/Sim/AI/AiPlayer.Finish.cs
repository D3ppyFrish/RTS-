using System;
using System.Collections.Generic;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Hard finishes a beaten rival (issue #614). Its final push (AiPlayer.FinalPush.cs) made it finish the war against
// one rival on the default map, but a side far ahead still left beaten rivals alone for twenty minutes and more:
// - In a free-for-all it weighed every rival's army against a wave on the weakest one, so with another big side
//   about, the weak one was never worth a wave. Now a wave, and a push, on a rival weighs that rival's army alone
//   (what it has seen of it, and at least a starting army); its home guard is what keeps the others off.
// - Under the fog it never takes a rival to have less than a starting army, however long it is since it saw one: a
//   rival down to one soldier still counted as twenty. Late in the match (from PushFrom) a look at their town that
//   gets there unchased, with nothing much seen there, sets that aside for LookTicks: it reckons with what it saw.
//   It sends a scout for that look when the starting army is all that keeps its wave at home.
// - On the large map its waves were worn down by the wild on the way (packs of shade stalkers and the like) and it
//   took a wave beaten like that as worth of the rival's army for BeatenTicks after. Now only the share of its losses
//   that the rival's soldiers made counts.
// - Far ahead of a beaten rival it makes its final push with fewer soldiers than PushLeast: FinishLeast, when they are
//   worth FinishPercent of the rival's army.
// - On the large map it sent soldiers after its attack eight at a time, the width of the map through the wild, and the
//   packs on the way ate them one party after another. To an attack further than PressOnFar from its town hall they
//   now go FarJoinSize at least at a time, enough to fight their way through.
public sealed partial class AiPlayer
{
    /// <summary>The fewest soldiers it sends after a wave or joint attack fighting further than <see cref="PressOnFar"/> columns from its town hall.</summary>
    public const int FarJoinSize = 3 * JoinSize;

    /// <summary>The fewest soldiers it sends at a time after an attack at column (x, z): see <see cref="FarJoinSize"/>.</summary>
    private int JoinSizeFor(Simulation sim, int x, int z) =>
        sim.Economy.TownHall(Player) is { } hall && Dist2(Middle(hall).X, Middle(hall).Z, x, z) > (long)PressOnFar * PressOnFar ? FarJoinSize : JoinSize;

    /// <summary>Hard pushes with as few as this many soldiers when they are worth <see cref="FinishPercent"/> of the rival's army.</summary>
    public const int FinishLeast = 24, FinishPercent = 2 * PushPercent;

    // When its last look at a rival's town got there unchased (see EmptyLook), and when its scout was last lost or chased off.
    private long _emptyLookAt = long.MinValue / 2, _scoutChasedAt = long.MinValue / 2;
    // The members of its wave or joint attack out, with who last fought them (the wild or a rival), and its losses
    // since the wave set out: to the wild, and to rivals (or nobody it saw).
    private readonly SortedDictionary<int, bool> _fought = new();
    private int _lostToWild, _lostToRivals;
    // The most of each rival's army it has seen at once lately, and when (free-for-alls; see PushStep).
    private readonly SortedDictionary<int, (long Peak, long At)> _rivalPeaks = new();

    /// <summary>True while a fresh look at a rival's town found it unguarded, late in the match (see the top of this file).</summary>
    private bool EmptyLook(Simulation sim) => sim.Tick >= PushFromTick && sim.Tick - _emptyLookAt <= LookTicks;

    /// <summary>True if more than one rival is still in play: a free-for-all with several sides left.</summary>
    private bool SeveralRivals(Simulation sim) => RivalsInPlay(sim) >= 2;

    /// <summary>
    /// What Hard takes the army of <paramref name="owner"/> (-1: of every rival) to be worth: what it has seen of it, at
    /// least a starting army unless a fresh look found their town empty, and a beaten wave's worth for a while after.
    /// </summary>
    private long Reckon(Simulation sim, int owner)
    {
        long theirs = EnemyPower(owner);
        if (!EmptyLook(sim)) theirs = Math.Max(theirs, _startPower);
        if (sim.Tick - _beatenAt <= BeatenTicks) theirs = Math.Max(theirs, _beaten);
        return theirs;
    }

    /// <summary>The rival a wave or push weighs itself against: in a free-for-all the owner of the town it would hit, else every rival (-1).</summary>
    private int ReckonOwner(Simulation sim, int target) => target >= 0 && SeveralRivals(sim) ? target : -1;

    /// <summary>What Hard takes the army of every rival to be worth now (see <see cref="Reckon(Simulation, int)"/>).</summary>
    public long ReckonWith(Simulation sim) => Reckon(sim, -1);

    /// <summary>What Hard takes the army of one rival to be worth now (see <see cref="Reckon(Simulation, int)"/>).</summary>
    public long ReckonWith(Simulation sim, int owner) => Reckon(sim, owner);

    /// <summary>
    /// Hard: notes who fights the soldiers of its wave or joint attack, and counts those of them lost (gone since the last
    /// think) by who fought them last.
    /// </summary>
    private void CountLosses(Simulation sim)
    {
        var u = sim.Units;
        List<int>? gone = null;
        foreach (var (id, wild) in _fought)
        {
            if (u.Exists(id)) continue;
            (gone ??= new List<int>()).Add(id);
            if (wild) _lostToWild++;
            else _lostToRivals++;
        }
        if (gone != null) foreach (int id in gone) _fought.Remove(id);
        void Note(int id)
        {
            int i = u.IndexOf(id);
            if (i < 0) return;
            int by = u.HitBy[i] != 0 ? u.HitBy[i] : u.Target[i];
            int j = by != 0 ? u.IndexOf(by) : -1;
            bool wild = j >= 0 ? u.Owner[j] == Simulation.WildPlayer : _fought.TryGetValue(id, out bool was) && was;
            _fought[id] = wild;
        }
        foreach (int id in _wave) Note(id);
        foreach (int id in _joining) Note(id);
        if (JointOut) foreach (int id in JointMembers(sim)) Note(id);
    }

    /// <summary>A new wave or joint attack sets out: its losses are counted afresh.</summary>
    private void ResetLosses()
    {
        _fought.Clear();
        _lostToWild = _lostToRivals = 0;
    }

    /// <summary>What a beaten wave worth <paramref name="worth"/> says of the rival's army: only the share of its losses the rival made.</summary>
    private long BeatenWorth(long worth)
    {
        int lost = _lostToWild + _lostToRivals;
        return lost == 0 ? worth : worth * _lostToRivals / lost;
    }

    /// <summary>
    /// Hard, late in the match: its scout has got to their town unchased. With little of theirs seen there it reckons with
    /// what it saw rather than a starting army, for <see cref="LookTicks"/> (see the top of this file).
    /// </summary>
    private void LookedUnchased(Simulation sim)
    {
        if (!Hard || sim.Tick < PushFromTick) return;
        _emptyLookAt = sim.Tick;
        Note(sim, $"its scout gets a look at their town unchased and sees soldiers worth {EnemyPower(-1) / 1000}k");
    }

    /// <summary>
    /// Hard, late in the match: true if its wave is held at home only by the starting army it takes an unseen rival to
    /// have, and it has not had a look lately (nor had its scout chased off in twice that): it wants one (its scout goes,
    /// see ScoutStep).
    /// </summary>
    private bool WantsFinishLook(Simulation sim, long mine, int owner, int edge)
    {
        if (!Hard || !sim.Fog || sim.Tick < PushFromTick || EmptyLook(sim) || sim.Tick - _lookDone <= LookTicks) return false;
        // A scout chased off lately says their town is guarded: no look for that again so soon.
        if (sim.Tick - _scoutChasedAt <= 2 * LookTicks) return false;
        long seen = EnemyPower(owner);
        if (sim.Tick - _beatenAt <= BeatenTicks) seen = Math.Max(seen, _beaten);
        return mine * 100 >= Math.Max(1, seen) * edge;
    }

    /// <summary>The most of a rival's army (-1: of all of them) it has seen at once lately (see <see cref="PeakTicks"/>).</summary>
    private long SeenPeak(Simulation sim, int owner)
    {
        if (owner < 0) return _seenPeak;
        long seen = EnemyPower(owner);
        if (!_rivalPeaks.TryGetValue(owner, out var p) || seen >= p.Peak || sim.Tick - p.At > PeakTicks) _rivalPeaks[owner] = p = (seen, sim.Tick);
        return p.Peak;
    }
}
