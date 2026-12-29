using System;
using System.Collections.Generic;
using Rts.Sim.Units;
using Rts.Sim.Economy;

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
    private bool EmptyLook(Simulation sim) => sim.Tick >= PushFromTick && (sim.Tick - _emptyLookAt <= LookTicks || Pushing && _pushOnLook);

    // Its final push began on a look that found their town unguarded: that look holds for as long as the push lasts (what
    // it sees of their soldiers still counts). Before, the push ended LookTicks later for no news at all, the starting army
    // it takes an unseen rival to have coming back into the reckoning (CI seed 3).
    private bool _pushOnLook;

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
    /// Hard, late in the match: any of its own that sees a rival's town hall now (its caravans trading there, a foray, a
    /// hunting party passing) is as good a look as its scout's (see <see cref="LookedUnchased"/>). Before, only the scout's
    /// look counted, and with the scout mauled by the wild on its way every time, Hard reckoned with the rival's starting
    /// army for ten minutes while its own caravans stood in their empty town (CI seed 3, issue #614).
    /// </summary>
    private void SeenTheirTown(Simulation sim)
    {
        if (!Hard || !sim.Fog || sim.Tick < PushFromTick || EmptyLook(sim)) return;
        foreach (var b in sim.Buildings.All)
        {
            if (b.Def.Kind != BuildingKind.TownHall || b.Planned || !b.Active || !Rival(b.Owner)) continue;
            var (mx, mz) = Middle(b);
            if (!sim.Vision.Sees(Player, mx, mz)) continue;
            _emptyLookAt = sim.Tick;
            Note(sim, $"sees their town hall at {mx},{mz} and soldiers of theirs worth {EnemyPower(-1) / 1000}k");
            return;
        }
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

    /// <summary>In a free-for-all, the ground this far (columns) round each guess at a rival's town is searched before any other.</summary>
    public const int GuessArea = 96;

    /// <summary>
    /// Where to look next for the rivals' towns in a free-for-all, knowing of none of their buildings (see SearchGoal):
    /// the point of the scout grid it has never seen (or given up on) within <see cref="GuessArea"/> of a guess at a
    /// rival's town, round the guesses in turn, nearest the guess and (x, z). Null with one rival left, or with all that
    /// ground seen. A town hall stands some way off the point across the map from its own, out of sight of a wave that
    /// only looked at that point; before, the wave went on to search the ground round the last town it razed, near its
    /// own, and in one free-for-all walked about there for fifteen minutes with two hundred soldiers.
    /// </summary>
    private (int X, int Z)? AroundGuesses(Simulation sim, List<(int X, int Z)> guesses, int x, int z)
    {
        if (!Hard || !FreeForAll(sim)) return null;
        var w = sim.World;
        long r2 = (long)GuessArea * GuessArea;
        // A hidden village is not seen from afar: there a place is done only once it has been gone to (see WaveLooked).
        bool hidden = RivalHides(sim);
        // The near ground round every guess first, then the rest: a town hall stands within a few columns of the
        // point across the map from its own, and the ground round a guess whose owner is out (by another's hand, so
        // unknown to it) took the wave ten minutes to search before it went on to the next (issue #614, seed 2).
        for (int pass = 0; pass < 2; pass++)
        foreach (var g in guesses)
        {
            long reach = pass == 0 ? r2 / 4 : r2;
            (int X, int Z)? best = null;
            long bestD = long.MaxValue;
            for (int gz = ScoutGrid / 2; gz < w.SizeZ; gz += ScoutGrid)
            for (int gx = ScoutGrid / 2; gx < w.SizeX; gx += ScoutGrid)
            {
                long dg = Dist2(g.X, g.Z, gx, gz);
                if (dg > reach || _scouted.Contains((gx, gz)) || !hidden && sim.Vision.At(Player, gx, gz) != Sight.Unseen) continue;
                long d = 2 * dg + Dist2(x, z, gx, gz);
                if (d < bestD) (bestD, best) = (d, (gx, gz));
            }
            if (best != null) return best;
        }
        return null;
    }

    // Who owned the enemy building it last saw (see _lastFoe), and where the town halls it knew of and has forgotten (razed,
    // taken, their owner out) stood, with whose they were.
    private int _lastFoeOwner = -1;
    private readonly List<(int X, int Z, int Owner)> _goneTowns = new();

    /// <summary>A rival's town hall it knew of is forgotten: where it stood is kept (see <see cref="LiveGuesses"/>).</summary>
    private void KnewTown(Foe hall)
    {
        if (Hard && !_goneTowns.Contains((hall.X, hall.Z, hall.Owner))) _goneTowns.Add((hall.X, hall.Z, hall.Owner));
    }

    /// <summary>True if the match began with two or more rivals: a free-for-all, however many of them are left.</summary>
    private bool FreeForAll(Simulation sim)
    {
        int n = 0;
        // Not by Rival: a side beaten out of the match is at peace with everyone (MatchSystem), and was a rival all the same.
        foreach (int p in sim.Match.Players)
            if (p != Player && !sim.Allies.Allied(Player, p)) n++;
        return n >= 2;
    }

    /// <summary>
    /// Where it last saw an enemy building, the place its search for the rest starts from. Hard: none if that building's
    /// owner is out of the match. Before, with one rival left, its waves and scout searched the ground round the town
    /// of the rival it had just razed, across the map from the last one, for half an hour (seed 1 of ai-ffa, issue #614).
    /// </summary>
    private (int X, int Z)? LastFoe(Simulation sim) =>
        Hard && _lastFoeOwner >= 0 && sim.Match.Players.Count > 0 && !sim.Match.InPlay(_lastFoeOwner) ? null : _lastFoe;

    /// <summary>
    /// Hard, in a free-for-all: its guesses at a rival's town (see HallGuesses) less those within <see cref="GuessArea"/>
    /// of the town hall of a rival out of the match. That guess was that rival's town: the rivals left are elsewhere.
    /// All of them if none is left.
    /// </summary>
    private List<(int X, int Z)> LiveGuesses(Simulation sim, List<(int X, int Z)> guesses)
    {
        if (!Hard || _goneTowns.Count == 0 || !FreeForAll(sim) || sim.Match.Players.Count == 0) return guesses;
        long r2 = (long)GuessArea * GuessArea;
        var live = guesses.FindAll(g => !_goneTowns.Exists(t => !sim.Match.InPlay(t.Owner) && Dist2(t.X, t.Z, g.X, g.Z) <= r2));
        return live.Count > 0 ? live : guesses;
    }

    /// <summary>Hard looking for a rival's hidden village (see RivalHides): a place is looked at only by going there.</summary>
    private bool HiddenSearch(Simulation sim) => Hard && RivalHides(sim);

    /// <summary>
    /// Hard, its wave looking for a hidden village: true once it has looked at the place (gx, gz), its middle at (cx, cz):
    /// within <see cref="HiddenLook"/> of it, or most of the wave stopped within <see cref="ScoutGrid"/> and
    /// <see cref="LookShort"/> of it (it is sent short of the place, and may get no nearer). The place is then done (and
    /// every place of the scout grid the wave's middle passes as near), as its scout's are. Before, only its scout's passing
    /// counted: a wave sent to a place it had seen from afar took it as looked at, was sent there again at once as not done,
    /// and on seed 4 of ai-ffa stood there for the last eight minutes of the match (issue #614).
    /// </summary>
    private bool WaveLooked(Simulation sim, int gx, int gz, int cx, int cz)
    {
        PassBy(cx, cz);
        if (_scouted.Contains((gx, gz))) return true;
        long d2 = Dist2(cx, cz, gx, gz);
        bool there = d2 <= (long)HiddenLook * HiddenLook;
        if (!there && d2 <= (long)(ScoutGrid + LookShort) * (ScoutGrid + LookShort))
        {
            var idle = NotFighting(sim, _wave);
            idle.RemoveAll(id => sim.Units.Order[sim.Units.IndexOf(id)] != UnitOrder.Idle);
            there = 2 * idle.Count > _wave.Count;
        }
        if (there) _scouted.Add((gx, gz));
        return there;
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
