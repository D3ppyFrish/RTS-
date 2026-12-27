using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Hard's final push (issue #597): once it is far ahead it stops playing for safety and goes to finish the match. Its
// waves and joint attacks used to come home at every alarm (monsters raiding its town counted as an attack), give up a
// town after six minutes, or fall back from the last defenders of a town hall; in long matches a side with four times
// the enemy's soldiers went on like that for twenty minutes and nobody won. While it pushes:
// - a wave or joint attack out is called home only by a rival's soldiers at a town hall of its own, worth more than
//   those at home (never by monsters raiding it: its guard and the soldiers it trains see to those);
// - its wave does not fall back from a fight it reads as losing, and keeps looking for their town however long that takes;
// - its joint attack does not give up on a town for taking nothing for long, and its armies charge once they are near
//   the town they attack: they fight on whatever the odds (ArmySystem's charge call), with their charge abilities used;
// - its leader tells its rivals it is coming for them (LeaderMoment.Push).
// It stops pushing when its edge is gone (below PushEndPercent), and may push again later.
public sealed partial class AiPlayer
{
    /// <summary>
    /// Hard pushes once its soldiers are worth at least this share (percent) of the enemy army it reckons with (see
    /// <see cref="Reckon"/>, and at least the most of it it has seen at once in the last <see cref="PeakTicks"/>), it has at least <see cref="PushLeast"/> of them, and the match is <see cref="PushFrom"/>
    /// ticks old; it stops once that share falls below <see cref="PushEndPercent"/>.
    /// </summary>
    public const int PushPercent = 250, PushEndPercent = 110, PushLeast = 40;

    /// <summary>No final push before this tick: the opening is for building up, whatever the scout saw.</summary>
    public const int PushFrom = 20 * 60 * Tps;

    /// <summary>The tick from which it may push (<see cref="PushFrom"/>; sooner in tests).</summary>
    public long PushFromTick { get; set; } = PushFrom;

    /// <summary>Pushing, an army of its joint attack this near (columns) the town it attacks is called to charge.</summary>
    public const int PushCharge = 40;

    /// <summary>The most of the enemy army it has seen at once counts against a push for this long (ticks).</summary>
    public const int PeakTicks = 10 * 60 * Tps;

    // The most of the enemy army it has seen at once lately, and when.
    private long _seenPeak, _seenPeakAt;
    // Pushing now, and since when (-1 if not); the armies of its joint attack called to charge, by id, with the town (column X) they charged.
    private long _pushSince = -1;
    private readonly List<(int Army, int X, int Z)> _charged = new();

    /// <summary>True while Hard is making its final push (see the top of this file).</summary>
    public bool Pushing => _pushSince >= 0;

    /// <summary>
    /// Hard: starts or ends its final push by what its soldiers (at home, in a wave or in a joint attack) are worth
    /// against the enemy army it reckons with.
    /// </summary>
    private void PushStep(Simulation sim, List<int> home, Action<Command> issue)
    {
        if (!Hard) return;
        var all = new List<int>(home);
        foreach (int id in _wave) if (!all.Contains(id)) all.Add(id);
        foreach (int id in _joining) if (!all.Contains(id)) all.Add(id);
        foreach (int id in JointMembers(sim)) if (!all.Contains(id)) all.Add(id);
        foreach (var g in _forming) foreach (int id in g) if (sim.Units.Exists(id) && !all.Contains(id)) all.Add(id);
        // The most of their army it has seen at once lately counts too: under the fog what it remembers now may be only
        // the few it last caught sight of.
        long seen = EnemyPower(-1);
        if (seen >= _seenPeak || sim.Tick - _seenPeakAt > PeakTicks) (_seenPeak, _seenPeakAt) = (seen, sim.Tick);
        // In a free-for-all, against the rival whose town it would hit, not all of them (AiPlayer.Finish.cs).
        var (hx, hz) = sim.Economy.TownHall(Player) is { } hall ? Middle(hall) : (0, 0);
        int against = ReckonOwner(sim, WeakestHall(sim, hx, hz)?.Owner ?? -1);
        // Pushing on one rival, it goes on weighing itself against that rival while it is still in, whichever town is
        // the least guarded now: another rival's town drawing level in guard, or none known for a moment, must not
        // weigh the push against a different (or every) army and end it (issue #614).
        if (Pushing && _pushOn >= 0 && against != _pushOn && Rival(_pushOn) && SeveralRivals(sim) && HasKnownHall(_pushOn)) against = _pushOn;
        long mine = PowerOf(sim, all), theirs = Math.Max(1, Math.Max(Reckon(sim, against), SeenPeak(sim, against)));
        if (!Pushing)
        {
            // Far enough ahead of a beaten rival, it pushes with fewer (FinishLeast, FinishPercent).
            bool enough = all.Count >= PushLeast || all.Count >= FinishLeast && mine * 100 >= theirs * FinishPercent;
            if (sim.Tick < PushFromTick || !enough || mine * 100 < theirs * PushPercent) return;
            _pushSince = sim.Tick;
            _pushOn = against;
            _pushes++;
            Note(sim, $"is far ahead ({all.Count} soldiers worth {mine / 1000}k against the {theirs / 1000}k of theirs it reckons with) and makes its final push");
            Say(sim, LeaderMoment.Push, issue);
            return;
        }
        if (mine * 100 >= theirs * PushEndPercent) return;
        Note(sim, $"has lost its edge ({mine / 1000}k against {theirs / 1000}k) and ends its final push");
        _pushSince = -1;
        _pushOn = -1;
        _charged.Clear();
    }

    // The rival its final push weighs itself against (-1 for every rival, or not pushing).
    private int _pushOn = -1;

    private bool HasKnownHall(int owner)
    {
        foreach (var k in _known.Values)
            if (k.Kind == Rts.Sim.Economy.BuildingKind.TownHall && k.Active && k.Owner == owner) return true;
        return false;
    }

    private int _pushes;

    /// <summary>How many final pushes it has begun.</summary>
    public int Pushes => _pushes;

    /// <summary>
    /// Pushing: true if the enemies by its buildings are enough to call a wave home, for that: a rival's soldiers by a
    /// town hall of its own, worth more than those at home (monsters raiding it are left to the guard).
    /// </summary>
    private bool PushRecall(Simulation sim, List<int> home, int tx, int tz) =>
        _threatRivals * 100 > PowerOf(sim, home) * RecallPercent && ByHall(sim, tx, tz);

    /// <summary>
    /// Pushing: the armies of its joint attack near the town they attack are called to charge, once for each town (a
    /// new goal ends a charge, see ArmySystem.SetGoal).
    /// </summary>
    private void PushCharges(Simulation sim, Action<Command> issue)
    {
        if (!Pushing) return;
        var (tx, tz) = _jointAt;
        _charged.RemoveAll(c => sim.Armies.Get(c.Army) == null || (c.X, c.Z) != (tx, tz));
        foreach (int id in JointIds())
        {
            if (sim.Armies.Get(id) is not { } a || a.Count == 0 || a.Goal != ArmyGoal.AttackTown) continue;
            if (_charged.Exists(c => c.Army == id)) continue;
            if (Dist2(a.PosX, a.PosZ, tx, tz) > (long)PushCharge * PushCharge) continue;
            _charged.Add((id, tx, tz));
            if (_charged.Count == 1) Note(sim, $"its joint attack charges their town at {tx},{tz}");
            issue(new ArmyCallCommand(Player, id, ArmyCall.Charge));
        }
    }
}
