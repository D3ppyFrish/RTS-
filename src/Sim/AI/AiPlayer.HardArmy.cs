using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// The Hard level's army (issue #2). It shares what it knows with the other smart levels (Look), and their
// scouting of the enemy, formation marches, focus fire, healing at home and sieges; what is its own is here:
// exploring the ground round its town, defending every building it has, picking its fights by the worth of
// the armies, falling back from a fight it is losing, and sending reinforcements after a wave.
public sealed partial class AiPlayer
{
    /// <summary>Hard: the fewest soldiers it sends as a wave.</summary>
    public const int HardWave = 12;
    /// <summary>
    /// Hard: a wave sets out only when its worth (see <see cref="Power"/>) is at least this share (percent) of
    /// the enemy army it knows of: the defender heals at home and gets its new soldiers at once, so an even
    /// fight at their door is a lost one.
    /// </summary>
    public const int HardEdgePercent = 150;
    /// <summary>
    /// Hard: a wave leaves this share (percent) of the soldiers at home behind (at least <see cref="LeastGuard"/>);
    /// more for a faction it plays balanced (see <see cref="KeepGuardPercent"/>).
    /// </summary>
    public const int HardGuardPercent = 15;
    /// <summary>Hard: soldiers trained while a wave is out follow it in groups of this many.</summary>
    public const int JoinSize = 8;
    /// <summary>
    /// Hard: a wave in a fight falls back when its worth is below this share (percent) of the enemy soldiers
    /// it sees within <see cref="OutmatchedRadius"/> columns of its middle.
    /// </summary>
    public const int LosingPercent = 60;
    /// <summary>
    /// Hard: a wave that is out comes back to defend only when the enemy soldiers at its buildings are worth
    /// more than this share (percent) of its soldiers at home, and then only if it is still within
    /// <see cref="RecallRadius"/> columns of home or the enemies are by a town hall: a raider at a far
    /// storehouse is for those at home.
    /// </summary>
    public const int RecallPercent = 80;
    /// <summary>
    /// Hard: a wave already within <see cref="PressOnNear"/> columns of an enemy building it knows of, when that
    /// building is at least <see cref="PressOnFar"/> columns from its own town hall, is not called home: the walk back
    /// across a large map (<see cref="World.RegionGenerator.LargeSize"/>) takes longer than the fight at home, so it
    /// races the enemy instead, at the enemy's town. The default map's towns are about 520 columns apart.
    /// </summary>
    public const int PressOnFar = 620, PressOnNear = 64;
    /// <summary>
    /// Hard: enemies it sees this close (columns) to a town hall of its own, or to any other building of its
    /// own, are met by its soldiers at home, in formation (melee in front, ranged behind, at the pace of the
    /// slowest) so that they arrive together. Out by a far building it weighs the enemy soldiers it has seen
    /// within <see cref="ForceRadius"/> columns in the last <see cref="ForceTicks"/>: a force worth at least
    /// <see cref="HoldPercent"/> percent of its own is waited for in a line <see cref="HoldRadius"/> columns
    /// out from the town hall, where its new soldiers come out; a few raiders are met by a party worth
    /// <see cref="PartyPercent"/> percent of them, and the rest stay.
    /// </summary>
    public const int HardHallRadius = 26, HardDefendRadius = 14, HoldPercent = 50, HoldRadius = 10, ForceRadius = 40,
        ForceTicks = 10 * Tps, PartyPercent = 300;
    /// <summary>
    /// Hard: what it takes the enemy army to be worth: what it has seen of it lately, and at least what a
    /// player starts with (a scout is chased off by the fastest few and never sees the rest), and for
    /// <see cref="BeatenTicks"/> after a wave of its own was beaten, what that wave was worth when it set
    /// out. Before a wave sets out its scout has a look at their town, unless one did in the last
    /// <see cref="LookTicks"/>: the wave waits for what the scout sees.
    /// </summary>
    public const int BeatenTicks = 6 * 60 * Tps, LookTicks = 3 * 60 * Tps;
    /// <summary>
    /// Hard: one of its soldiers explores the ground round its town it has never seen, by the points of a
    /// grid this many columns apart out to this far from its town hall: that is how it finds trees, lairs
    /// and towns.
    /// </summary>
    public const int ExploreGrid = 28, ExploreReach = 112;
    /// <summary>Hard: the explorer gives a point up after this many ticks; one hurt comes home, and another sets out this long after.</summary>
    public const int ExploreGiveUpTicks = 60 * Tps, ExploreAgainTicks = 60 * Tps;

    // The explorer (unit id, 0 if none), where it is going and since when, the points it has been to or given
    // up on, and when the next may set out.
    private int _explorer;
    private (int X, int Z)? _exploreGoal;
    private long _exploreSent, _exploreAt;
    private int _exploreStops;
    private readonly List<(int X, int Z)> _explored = new();
    // Soldiers on their way to join the wave.
    private readonly List<int> _joining = new();
    // What its soldiers were worth at the start: what it takes an enemy it has not seen lately to have at least.
    private long _startPower;
    // When it last saw enemy soldiers at its buildings.
    private long _alarm = long.MinValue / 2;
    // Where it last sent its defenders in formation, and when.
    private (int X, int Z)? _defendPoint;
    private long _defendTick;
    // What the wave out was worth when it set out, and the worth of the last wave that was beaten and when.
    /// <summary>
    /// How many soldiers its last wave (or joint attack) left at home as its guard. Soldiers trained while it is out go
    /// after it only from beyond this many at home while two or more rivals are in (<see cref="StayHome"/>): the guard was a share of those at home when
    /// the wave left, and reckoned again as a share of those few it went too, so that a joint attack's reinforcements
    /// took all but two of the guard as soon as one more soldier was trained, and a counter-raid found the town empty.
    /// </summary>
    private int _guardLeft;

    private long _waveWorth, _beaten, _beatenAt = long.MinValue / 2;
    // It would attack, but for a look at their town first: the scout goes (see ScoutStep). When the last look ended.
    private bool _wantLook;
    // The look it wants is the late one that checks whether a beaten rival still has an army (AiPlayer.Finish.cs).
    private bool _finishLook;
    private long _lookDone = long.MinValue / 2;

    /// <summary>
    /// Hard: its soldiers at home gather beside its town hall (where <see cref="Rally"/> puts them with no
    /// enemy to face), not out in front of it toward the enemy as the other levels' do. Out in front they met
    /// a raid before the town saw it, a few at a time as each caught sight of it; beside the town hall they
    /// heal as at home, the place never moves, and raiders come up against the town and all of them at once.
    /// It builds nothing within this many columns of the place (see <see cref="Room"/>): a house going up
    /// where soldiers stand pushes them aside, into whatever hole the levelled ground leaves beside it.
    /// </summary>
    public const int RallyClear = 8;

    /// <summary>Where soldiers at home gather: Hard's beside its town hall (see <see cref="RallyClear"/>), the others' toward the enemy (see <see cref="Rally"/>).</summary>
    private (int X, int Z) RallyAt(Simulation sim, Building hall, (int X, int Z)? enemy) => Rally(sim, hall, Hard ? null : enemy);

    /// <summary>Hard: where its soldiers at home gather, the middle of the ground it keeps clear for them (see <see cref="RallyClear"/>); null without a town hall.</summary>
    public (int X, int Z)? GatheringGround(Simulation sim) =>
        Hard && sim.Economy.TownHall(Player) is { } hall ? Rally(sim, hall, null) : null;

    /// <summary>Hard: its soldiers that can go where they are sent (see <see cref="ShutIn"/>).</summary>
    private List<int> Able(Simulation sim)
    {
        var list = Soldiers(sim);
        list.RemoveAll(id => ShutIn(sim, sim.Units.IndexOf(id)));
        return list;
    }

    /// <summary>What Hard takes the enemy army to be worth (see <see cref="BeatenTicks"/>).</summary>
    private long Reckon(Simulation sim) => Reckon(sim, -1); // AiPlayer.Finish.cs
    private readonly List<(long Tick, string Text)> _journal = new();

    /// <summary>
    /// What it decided and when, in words: a diary for match reports (see the match runner's --story). It is
    /// not part of the game and nothing reads it back.
    /// </summary>
    public IReadOnlyList<(long Tick, string Text)> Journal => _journal;

    private void Note(Simulation sim, string text) => _journal.Add((sim.Tick, text));

    /// <summary>The unit exploring round its town now (0 if none).</summary>
    public int Explorer => _exploreGoal != null ? _explorer : 0;

    /// <summary>Soldiers on their way to join the wave that is out, by id.</summary>
    public IReadOnlyList<int> Joining => _joining;

    private void HardArmy(Simulation sim, Building hall, Action<Command> issue)
    {
        long clock = Clock();
        Look(sim);
        Lap("army: look", ref clock); // within "army" (AiPlayer.Timings.cs)
        Tame(sim, issue);
        Pens(sim, hall, issue);
        LeaveArmies(sim, issue); // soldiers of a joint attack that is over (AiPlayer.Joint.cs)

        var u = sim.Units;
        var (hx, hz) = Middle(hall);
        _wave.RemoveAll(id => !u.Exists(id));
        _joining.RemoveAll(id => !u.Exists(id));
        CountLosses(sim); // who its wave's losses fell to (AiPlayer.Finish.cs)
        SeenTheirTown(sim); // late on, a rival's town seen by any of its own counts as a look (AiPlayer.Finish.cs)
        KeepHomeParty(sim); // soldiers sent back from the wave to fight a raid stay home while it lasts (AiPlayer.HomeParty.cs)
        ReserveStep(sim, hall, issue); // the reserve following its wave (AiPlayer.Reserve.cs)
        var home = Able(sim);
        home.RemoveAll(_wave.Contains);
        home.RemoveAll(_joining.Contains);
        home.Remove(_denRunner); // on its way to a den (AiPlayer.Dens.cs)
        home.Remove(_itemRunner); // on its way to a dropped item (AiPlayer.Items.cs)
        home.Remove(_bandRunner); // on its way to a lost band (AiPlayer.Bands.cs)
        home.RemoveAll(CounterDigger); // digging in to an enemy mine under its wall (AiPlayer.Mines.cs)
        // Help for a party or its wave losing a fight, from those at home (AiPlayer.Relief.cs): first, before a party that is
        // outweighed breaks off and comes home, so that the enemy it fled is beaten off too.
        ReliefStep(sim, hall, home, Math.Max(LeastGuard, home.Count * HomeGuardPercent(sim, home) / 100), issue);
        QueenGrove(sim, hall, home, issue); // the Elves' queen growing the woods back by the town (AiPlayer.Wildwood.cs)
        var engines = HoldEngines(sim, home); // not sent on parties: they wait for a wave
        TotemStep(sim, home, issue);
        home.RemoveAll(_totemParty.Contains);
        Hire(sim, issue);
        Companies(sim, hall, issue); // mercenary companies (AiPlayer.Companies.cs)
        Mend(sim, hall, issue);
        RuinStep(sim, hall, home, HomeGuardPercent(sim, home), issue);
        ChestStep(sim, hall, home, HomeGuardPercent(sim, home), issue); // treasure chests (AiPlayer.Chests.cs)
        ScoutStep(sim, hall, home, issue);
        Explore(sim, hall, home, issue);
        DragonStep(sim, hall, home, issue); // a dragon over the town (AiPlayer.Dragon.cs)
        KrakenStep(sim, home, issue); // a kraken holding one of its ships (AiPlayer.Kraken.cs)
        OozeStep(sim, home, issue); // an ooze holding one of its units (AiPlayer.Oozes.cs)
        LocustStep(sim, hall, home, issue); // smudge fires, early harvests and firebrands against locusts (AiPlayer.Locusts.cs)
        HarpyStep(sim, home, issue); // a harpy carrying one of its soldiers off (AiPlayer.Harpies.cs)
        HuntStep(sim, hall, home, HomeGuardPercent(sim, home), issue);
        DelveStep(sim, hall, home, HomeGuardPercent(sim, home), issue);
        EventStep(sim, hall, home, HomeGuardPercent(sim, home), issue); // world events (AiPlayer.WorldEvents.cs)
        DenStep(sim, hall, home, issue);
        ItemStep(sim, hall, home, issue);
        BandStep(sim, hall, home, issue);
        DuskTreeStep(sim, hall, home, HomeGuardPercent(sim, home), issue);
        Groves(sim, hall, home, issue);
        BeastStep(sim, hall, home, issue); // druids winning beasts over with food (AiPlayer.Befriend.cs)
        SiteStep(sim, hall, home, HomeGuardPercent(sim, home), issue);
        HallGuardStep(sim, hall, home, HomeGuardPercent(sim, home), issue); // the guard at its own great work's hall (AiPlayer.Ascend.cs)
        GreatWorkStep(sim, hall, home, HomeGuardPercent(sim, home), issue);
        LayAmbush(sim, hall, home, issue); // a party lying in wait on the way rivals come (AiPlayer.Ambush.cs)
        home.AddRange(engines);
        Fleet(sim, hall, home, issue);
        ForayStep(sim, hall, home, issue); // a foray party out at a weakly guarded building (AiPlayer.Forays.cs)
        AllyStep(sim, hall, home, issue); // answering its allies' calls, helping them on its own (AiPlayer.Allies.cs)
        PushStep(sim, home, issue); // its final push once far ahead (AiPlayer.FinalPush.cs)

        // Defence: enemies it sees by any of its buildings are met by everyone at home, and by the wave too
        // when those at home are not enough.
        bool defending = false;
        if (Threat(sim, out int tx, out int tz, out long threat))
        {
            defending = true;
            if (threat > 0) Say(sim, LeaderMoment.Defend, issue);
            if (Doing != "defend" && threat > 0) Note(sim, $"defends its town against soldiers worth {threat / 1000}k at {tx},{tz} with {home.Count} at home worth {PowerOf(sim, home) / 1000}k");
            Doing = "defend";
            if (threat > 0) _alarm = sim.Tick;
            // The wave comes back only for a force those at home cannot see off, and from far away only for a town hall.
            // Making its final push, only a rival's force at a town hall calls it back (AiPlayer.FinalPush.cs).
            if (_wave.Count > 0 && _waveLair == 0 && (Pushing ? PushRecall(sim, home, tx, tz) : threat * 100 > PowerOf(sim, home) * RecallPercent
                && (WaveNear(sim, hx, hz, RecallRadius) || ByHall(sim, tx, tz))) && !PressesOn(sim, hx, hz)
                && !SendHomeParty(sim, home, tx, tz, threat, issue)) // a party out of the wave may be enough (AiPlayer.HomeParty.cs)
            {
                Note(sim, $"calls its wave of {_wave.Count} home to help");
                home.AddRange(_wave);
                home.AddRange(_joining);
                _joining.Clear();
                EndWave();
            }
            // A joint attack still near home comes back for the same (AiPlayer.Joint.cs).
            RecallJoint(sim, hall, Pushing ? PushRecall(sim, home, tx, tz) : threat * 100 > PowerOf(sim, home) * RecallPercent || ByHall(sim, tx, tz), issue);
            // Archers on its wall near the enemies stay up there and shoot; the rest go to meet them.
            var afoot = home.FindAll(id => !(u.IndexOf(id) is >= 0 and var p && Posted(sim, p)
                && Dist2(u.X[p].FloorToInt(), u.Z[p].FloorToInt(), tx, tz) <= (long)KeepPostHold * KeepPostHold));
            // Soldiers holding their field works let a force coming their way come on to them (AiPlayer.FieldWorks.cs):
            // without this the defence called the diggers off at once, and almost no work was ever finished.
            if (sim.Combat.Works.Count > 0) afoot.RemoveAll(id => HoldsWorkAgainst(sim, id, tx, tz));
            Defend(sim, hall, afoot, tx, tz, threat, issue);
            Micro(sim, home, issue);
            // Only soldiers keep it from gathering a wave: a rival's worker, scout or trading caravan by its buildings (a
            // trade partner's caravans call at its town hall for good, and are spared) held back every wave for 20
            // minutes of a free-for-all (issue #614).
            if (_wave.Count == 0 && !JointOut && threat > 0) return;
        }
        else _defendPoint = null;

        if (JointOut)
        {
            // The armies of a joint attack fight on their own; those at home follow it only while there is no fight at home (AiPlayer.Joint.cs).
            JointStep(sim, hall, defending ? new List<int>() : home, issue);
            return;
        }

        if (_wave.Count > 0)
        {
            if (_waveLair == 0)
            {
                Doing = _stage != null ? "march" : "attack";
                Withdraw(sim, hall, issue);
                if (_wave.Count == 0)
                {
                    Note(sim, "its wave is beaten: the last of it are dead or gone home hurt");
                    Say(sim, LeaderMoment.Beaten, issue);
                    (_beaten, _beatenAt) = (BeatenWorth(_waveWorth), sim.Tick);
                    EndWave();
                    return;
                }
                if (_wave.Count * 100 < _waveSize * RetreatPercent)
                {
                    Note(sim, $"its wave is beaten: the {_wave.Count} left of {_waveSize} come home");
                    Say(sim, LeaderMoment.Beaten, issue);
                    (_beaten, _beatenAt) = (BeatenWorth(_waveWorth), sim.Tick);
                    FallBack(sim, hall, issue);
                    return;
                }
                if (!Pushing && (Outmatched(sim) || Losing(sim))) // making its final push it fights on (AiPlayer.FinalPush.cs)
                {
                    Note(sim, $"pulls its wave of {_wave.Count} back from a fight it is losing");
                    (_beaten, _beatenAt) = (BeatenWorth(_waveWorth), sim.Tick);
                    FallBack(sim, hall, issue);
                    return;
                }
                RotateWave(sim, issue); // swapping out the wounded at the front (AiPlayer.Rotation.cs)
                Micro(sim, _wave, issue);
                Reinforce(sim, home, issue);
                if (TollWave(sim, issue) || IceCross(sim, issue) || Ferry(sim, issue) || ShadowStepWave(sim, issue) || Marching(sim, issue) || Seeking(sim, hall, issue) || BreakThrough(sim, issue)) return;
            }
            else Doing = "lair";
            StepWave(sim, hall, issue);
            return;
        }
        if (_joining.Count > 0)
        {
            home.AddRange(_joining); // the wave is over: they are soldiers at home again
            _joining.Clear();
        }

        // A wave sets out when it is clearly stronger than the enemy army it knows of.
        Doing = "gather";
        home.RemoveAll(_mending.Contains);
        var enemyHall = WeakestHall(sim, hx, hz); // the least guarded town hall it knows of (AiPlayer.Forays.cs)
        int guard = Math.Max(LeastGuard, home.Count * HomeGuardPercent(sim, home) / 100);
        int ready = home.Count - guard;
        var target = enemyHall ?? KnownBuilding(hx, hz);
        var goal = target is { } t ? (t.AX, t.AZ) : SearchGoal(sim, hx, hz, hx, hz);
        _wantLook = _finishLook = false;
        // A schemer's opening: their army seen away from the town it would hit (AiPlayer.Leader.cs).
        bool opening = target is { } ot && Opening(sim, ot.X, ot.Z, ot.Owner);
        // A warlord who hunts it, beaten off or back at his camp, is followed there first (AiPlayer.Warlord.cs).
        if (StrikeWarlord(sim, home, guard, issue)) return;
        _nearWave = NearWave(sim, Reckon(sim, ReckonOwner(sim, target?.Owner ?? -1)) * EdgePercent(opening) / 100); // AiPlayer.Warlord.cs
        bool gazed = false; // its crystal lens has just given its wave the look it waited for
        if (goal is var (ex, ez) && ready >= LeastHardWave)
        {
            home.Sort((a, b) =>
            {
                int ia = u.IndexOf(a), ib = u.IndexOf(b);
                // Catapults always go with the wave: they are no use at home, and the wave is what screens them.
                int c = EngineAt(sim, ib).CompareTo(EngineAt(sim, ia));
                // So do its heroes that fight hand to hand: they lead it, and meet the rival's heroes there (hero duels).
                if (c == 0) c = LeadsWave(sim, ib).CompareTo(LeadsWave(sim, ia));
                if (c == 0) c = Dist2(u.X[ia].FloorToInt(), u.Z[ia].FloorToInt(), ex, ez).CompareTo(Dist2(u.X[ib].FloorToInt(), u.Z[ib].FloorToInt(), ex, ez));
                return c != 0 ? c : a.CompareTo(b);
            });
            var wave = home.GetRange(0, ready);
            TakeMiners(sim, home, wave); // a crew of sappers goes with it, to undermine a thick wall (AiPlayer.Mines.cs)
            // In a free-for-all it weighs the army of the rival it would hit, not every rival's (AiPlayer.Finish.cs).
            int against = ReckonOwner(sim, target?.Owner ?? -1);
            long mine = PowerOf(sim, wave), seen = EnemyPower(against), theirs = Reckon(sim, against);
            bool tired = OutOfPatience(sim, opening, mine * 100 >= theirs * HardEdgePercent); // a schemer done waiting
            // Held at home only by the starting army it takes an unseen rival to have: late on, a look at their town first.
            if (mine * 100 < theirs * EdgePercent(opening, tired) && WantsFinishLook(sim, mine, against, EdgePercent(opening, tired))) _wantLook = _finishLook = true;
            if (mine * 100 >= theirs * EdgePercent(opening, tired) && !WeatherHolds(sim, wave, (ex, ez), mine, theirs) && !MoonHolds(sim, mine, theirs))
            {
                // A look at their town first, unless it has just had one: a scout that has got to where their
                // soldiers gather, or been chased off on the way, has seen more of them than one that has only
                // just caught sight of the town.
                bool looked = !sim.Fog || sim.Tick - _lookDone <= LookTicks;
                // Its crystal lens gives it that look at once: the wave sets out when it next thinks, with their town in sight.
                if (!looked && GazeAt(sim, ex, ez, issue)) (_lookDone, gazed) = (sim.Tick, true);
                else if (!looked) _wantLook = true;
                else
                {
                    Note(sim, $"sends a wave of {wave.Count} (worth {mine / 1000}k; it has seen {seen / 1000}k of theirs and reckons with {theirs / 1000}k)"
                        + (target is { } tt ? $" at their {tt.Kind} at {tt.X},{tt.Z}" : " to where it guesses their town is"));
                    // A big wave on a building it knows of holds back a reserve that follows it, for the wave (or the joint
                    // attack or siege army it becomes) to call on (AiPlayer.Reserve.cs).
                    int held = HoldReserve(sim, wave, ex, ez, target?.Id ?? 0);
                    // A big wave on a town it can walk to is split into a joint attack (AiPlayer.Joint.cs).
                    if (!LaunchJoint(sim, wave, target?.Id ?? 0, issue, held)) Launch(sim, wave, (ex, ez), target?.Id ?? 0, issue);
                    WaveSent();
                    _nearWave = false;
                    ResetLosses();
                    _waveWorth = mine;
                    _guardLeft = guard;
                    return;
                }
            }
        }
        // Its guard held back (monsters raiding it), or too few to spare a wave yet: late on, the look that tells whether a
        // rival it has not seen for long still has an army goes anyway, weighing all its soldiers at home (AiPlayer.Finish.cs).
        // On CI seed 3 a warlord's raids kept the guard at all of them, minute after minute, and Hard never looked again.
        if (!_wantLook && goal != null && ready < LeastHardWave && home.Count >= LeastHardWave)
        {
            int against = ReckonOwner(sim, target?.Owner ?? -1);
            long all = PowerOf(sim, home);
            if (all * 100 < Reckon(sim, against) * EdgePercent(opening) && WantsFinishLook(sim, all, against, EdgePercent(opening))) _wantLook = _finishLook = true;
        }
        // Not strong enough for their town: a foray party at a building of theirs away from their army. A wave that waits
        // only for a look at their town keeps its soldiers until it has had it: a party of its fastest used to leave the
        // moment the scout caught sight of their town, seconds before the wave it was taken from set out, and crossed the
        // map alone.
        if (!_wantLook && !gazed) SendForay(sim, hall, home, issue);
        if (sim.Tick % (5 * ArmyTicks) < ArmyTicks)
        {
            PostGuard(sim, home, goal ?? (sim.World.SizeX / 2, sim.World.SizeZ / 2), issue);
            RallyHome(sim, hall, enemyHall, home, issue);
        }
    }

    /// <summary>
    /// Sends its soldiers at home against the enemies at (tx, tz) (see <see cref="HardHallRadius"/>): all of
    /// them when the enemies are by a town hall of its own; by a far building, all of them to a line by the
    /// town hall if the force is a real one, or a party big enough for a few raiders.
    /// </summary>
    private void Defend(Simulation sim, Building hall, List<int> home, int tx, int tz, long seen, Action<Command> issue)
    {
        var u = sim.Units;
        var (hx, hz) = Middle(hall);
        var who = home;
        var point = (X: tx, Z: tz);
        if (!ByHall(sim, tx, tz))
        {
            long force = 0;
            foreach (var sp in _spotted.Values)
                if (sim.Tick - sp.Tick <= ForceTicks && Dist2(sp.X, sp.Z, tx, tz) <= (long)ForceRadius * ForceRadius) force += sp.Power;
            // A big raid by monsters (a warlord's warband) is a real force however few of it are in sight yet: weighed
            // whole, and waited for in line like a rival's, not met by a party sized to the first of it to show
            // (AiPlayer.Raided.cs).
            if (BigRaid && _raidPower * 100 >= PowerOf(sim, home) * HoldPercent) force = Math.Max(force, _raidPower);
            if (force * 100 >= PowerOf(sim, home) * HoldPercent) point = Toward(hx, hz, tx, tz, HoldRadius, sim.World);
            else
            {
                // Monsters raiding it are not among the rival soldiers it has spotted: the party is sized to what it sees
                // by its buildings too, so raiders at a far storehouse are met by enough to see them off (AiPlayer.Raided.cs).
                if (_raiders.Count > 0) force = Math.Max(force, seen);
                // A party for the raiders: the nearest soldiers, until they are worth enough (three at least).
                who = new List<int>(home);
                who.Sort((a, b) =>
                {
                    int ia = u.IndexOf(a), ib = u.IndexOf(b);
                    int c = Dist2(u.X[ia].FloorToInt(), u.Z[ia].FloorToInt(), tx, tz).CompareTo(Dist2(u.X[ib].FloorToInt(), u.Z[ib].FloorToInt(), tx, tz));
                    return c != 0 ? c : a.CompareTo(b);
                });
                long worth = 0;
                int n = 0;
                while (n < who.Count && (n < 3 || worth * 100 < force * PartyPercent))
                    worth += PowerOf(sim, who.GetRange(n++, 1));
                who.RemoveRange(n, who.Count - n);
            }
        }
        // In formation when it first sends them, or the enemy has moved on; after that the ones standing about go again.
        if (_defendPoint is not var (px, pz) || Dist2(px, pz, point.X, point.Z) > 12 * 12 || sim.Tick - _defendTick > 20 * Tps)
        {
            _defendPoint = point;
            _defendTick = sim.Tick;
            var free = NotFighting(sim, who);
            if (free.Count == 0) return;
            long dx = point.X - hx, dz = point.Z - hz;
            long len = IntMath.ISqrt(dx * dx + dz * dz);
            long half = Math.Max(3, free.Count / 4);
            var w = sim.World;
            if (len == 0 || free.Count < 3)
            {
                issue(new AttackMoveCommand(Player, free.ToArray(), point.X, point.Z));
                return;
            }
            int x1 = Math.Clamp(point.X - (int)(dz * half / len), 1, w.SizeX - 2), z1 = Math.Clamp(point.Z + (int)(dx * half / len), 1, w.SizeZ - 2);
            int x2 = Math.Clamp(point.X + (int)(dz * half / len), 1, w.SizeX - 2), z2 = Math.Clamp(point.Z - (int)(dx * half / len), 1, w.SizeZ - 2);
            if (x1 == x2 && z1 == z2) issue(new AttackMoveCommand(Player, free.ToArray(), point.X, point.Z));
            else issue(new FormationMoveCommand(Player, free.ToArray(), x1, z1, x2, z2, Attack: true));
            return;
        }
        if (sim.Tick % (3 * ArmyTicks) >= ArmyTicks) return;
        var idle = Unordered(sim, who, point.X, point.Z);
        idle.RemoveAll(id => u.Order[u.IndexOf(id)] != UnitOrder.Idle);
        if (idle.Count > 0) issue(new AttackMoveCommand(Player, idle.ToArray(), point.X, point.Z));
    }

    /// <summary>
    /// True if column (x, z) is within <see cref="HardHallRadius"/> columns of a finished town hall of its own,
    /// or of where its soldiers gather (see <see cref="GatheringGround"/>).
    /// </summary>
    /// <summary>True if the wave is to press on rather than come home: see <see cref="PressOnFar"/>.</summary>
    private bool PressesOn(Simulation sim, int hx, int hz)
    {
        var u = sim.Units;
        foreach (int id in _wave)
        {
            int i = u.IndexOf(id);
            if (i < 0) continue;
            // The enemy building it knows nearest the wave's first soldier: the town it is at, if any.
            if (KnownBuilding(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) is not { } near) return false;
            return Dist2(hx, hz, near.X, near.Z) >= (long)PressOnFar * PressOnFar && WaveNear(sim, near.X, near.Z, PressOnNear);
        }
        return false;
    }

    private bool ByHall(Simulation sim, int x, int z)
    {
        if (GatheringGround(sim) is var (gx, gz) && Dist2(x, z, gx, gz) <= (long)HardHallRadius * HardHallRadius) return true;
        foreach (var b in sim.Buildings.All)
        {
            if (b.Owner != Player || !b.Active || b.Def.Kind != BuildingKind.TownHall) continue;
            var (mx, mz) = Middle(b);
            if (Dist2(x, z, mx, mz) <= (long)HardHallRadius * HardHallRadius) return true;
        }
        return false;
    }

    /// <summary>
    /// True if it sees enemies by its buildings: within <see cref="HardHallRadius"/> columns of a town hall of
    /// its own or of where its soldiers gather (enemies that come at them there are met by all of them
    /// together, not one by one as each catches sight of them), or <see cref="HardDefendRadius"/> of any
    /// other building. Gives where the one nearest a building is, and the worth of the soldiers among them.
    /// </summary>
    // Of what Threat found last, the worth of a rival's soldiers alone (not monsters raiding it).
    private long _threatRivals;

    private bool Threat(Simulation sim, out int tx, out int tz, out long power)
    {
        (tx, tz, power) = (0, 0, 0);
        _threatRivals = 0;
        var u = sim.Units;
        long best = long.MaxValue;
        var mine = new List<(int X, int Z, long R2)>();
        foreach (var b in sim.Buildings.All)
        {
            if (b.Owner != Player || b.Planned || b.Def.IsWall) continue;
            var (mx, mz) = Middle(b);
            if (b.Def.Kind != BuildingKind.TownHall && Outpost(mx, mz)) continue; // a walled town does not go out that far
            long r = b.Def.Kind == BuildingKind.TownHall ? HardHallRadius : HardDefendRadius;
            mine.Add((mx, mz, r * r));
        }
        if (GatheringGround(sim) is var (gx, gz)) mine.Add((gx, gz, (long)HardHallRadius * HardHallRadius));
        for (int i = 0; i < u.Count; i++)
        {
            if (!RaidFoe(sim, i) || u.Subdued[i] || u.Town[i] != 0) continue; // monsters raiding it too (AiPlayer.Raided.cs)
            if (!sim.Vision.SeesUnit(Player, i)) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            long near = long.MaxValue;
            foreach (var (mx, mz, r2) in mine)
            {
                long d = Dist2(x, z, mx, mz);
                if (d <= r2 && d < near) near = d;
            }
            if (near == long.MaxValue) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (def.CanAttack && def.Role is not (UnitRole.Worker or UnitRole.Trader))
            {
                long p = Power(def, u.Hp[i]);
                power += p;
                if (Rival(u.Owner[i])) _threatRivals += p;
            }
            if (near < best) (best, tx, tz) = (near, x, z);
        }
        return best != long.MaxValue;
    }

    /// <summary>
    /// True if the wave is in a fight it is losing: the enemy soldiers it sees round it are worth much more
    /// than it is (see <see cref="LosingPercent"/>). <see cref="Outmatched"/> is the same before the fight
    /// starts, at a wider margin.
    /// </summary>
    private bool Losing(Simulation sim)
    {
        var u = sim.Units;
        var (cx, cz) = Centroid(sim, _wave);
        long theirs = 0;
        int n = 0;
        long r2 = (long)OutmatchedRadius * OutmatchedRadius;
        for (int i = 0; i < u.Count; i++)
        {
            int owner = u.Owner[i];
            if (!Rival(owner) || u.Subdued[i] || u.Town[i] != 0) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (!def.CanAttack || def.Role is UnitRole.Worker or UnitRole.Trader) continue;
            if (Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), cx, cz) > r2 || !sim.Vision.SeesUnit(Player, i)) continue;
            theirs += Power(def, u.Hp[i]);
            n++;
        }
        return n >= 3 && PowerOf(sim, _wave) * 100 < theirs * LosingPercent;
    }

    /// <summary>The wave comes home; the hurt among it go to heal.</summary>
    private void FallBack(Simulation sim, Building hall, Action<Command> issue)
    {
        var u = sim.Units;
        var (hx, hz) = Middle(hall);
        var (rx, rz) = RallyAt(sim, hall, Spot(EnemyHall(sim, hx, hz)));
        _wave.AddRange(_joining);
        _joining.Clear();
        issue(new MoveCommand(Player, _wave.ToArray(), rx, rz));
        foreach (int id in _wave)
            if (Hurt(sim, u.IndexOf(id), HealedPercent) && !_mending.Contains(id)) _mending.Add(id);
        EndWave();
        Doing = "fall back";
    }

    /// <summary>
    /// While a wave or a joint attack is out: how many of the soldiers at home (<paramref name="ready"/>, the hurt left
    /// out) stay there, the rest free to go after it. With two or more rivals still in, never fewer than the guard the
    /// wave left (<see cref="_guardLeft"/>): another rival can fall on the town while the wave is away. Against one
    /// rival the guard is reckoned again as a share of those at home, so the soldiers trained since go to the wave:
    /// kept whole there, a guard left by a big wave held every soldier trained after it at home while the wave was
    /// worn away, and Hard lost to Classic or never finished it off (the AI matches of seeds 4 and 5). Making its
    /// final push it holds nothing back (AiPlayer.FinalPush.cs).
    /// </summary>
    private int StayHome(Simulation sim, List<int> ready)
    {
        int percent = HomeGuardPercent(sim, ready);
        int kept = Pushing || RivalsInPlay(sim) < 2 ? 0 : _guardLeft;
        return Math.Max(kept, Math.Max(LeastGuard, ready.Count * percent / 100));
    }

    /// <summary>
    /// While a wave is out, the soldiers trained since follow it in groups of <see cref="JoinSize"/>: they
    /// walk to where the wave is, fighting what they meet, and are part of it once they get there. With the wave
    /// across the water, ships lift them over to it first (see <see cref="Lift"/>).
    /// </summary>
    private void Reinforce(Simulation sim, List<int> home, Action<Command> issue)
    {
        var u = sim.Units;
        var (cx, cz) = Centroid(sim, _wave);
        // Those that have caught up are part of the wave.
        for (int k = _joining.Count - 1; k >= 0; k--)
        {
            int i = u.IndexOf(_joining[k]);
            if (u.Aboard[i] != 0 || Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), cx, cz) > 16L * 16) continue;
            _wave.Add(_joining[k]);
            _waveSize++;
            _waveWorth += Power(sim.Content.Units[u.Def[i]], u.Hp[i]);
            _joining.RemoveAt(k);
        }
        var ready = new List<int>(home);
        ready.RemoveAll(_mending.Contains);
        ready.RemoveAll(_homeParty.Contains); // sent back to fight a raid (AiPlayer.HomeParty.cs)
        // Its heroes that fight hand to hand join first, so one trained after the wave set out still goes to lead it.
        ready.Sort((a, b) =>
        {
            int c = LeadsWave(sim, u.IndexOf(b)).CompareTo(LeadsWave(sim, u.IndexOf(a)));
            return c != 0 ? c : a.CompareTo(b);
        });
        int guard = StayHome(sim, ready);
        if (ready.Count - guard >= JoinSizeFor(sim, cx, cz)) _joining.AddRange(ready.GetRange(0, ready.Count - guard));
        // Across the water from the wave, they go by ship (see Lift).
        Lift(sim, issue);
        if (_joining.Count == 0 || sim.Tick % (5 * ArmyTicks) >= ArmyTicks) return;
        var go = Unordered(sim, _joining, cx, cz);
        go.RemoveAll(id => Lifted(sim, id));
        if (go.Count > 0) issue(new AttackMoveCommand(Player, go.ToArray(), cx, cz));
    }

    /// <summary>
    /// One soldier (its fastest at home that is not the scout) explores round its town: it walks to the
    /// nearest point of the <see cref="ExploreGrid"/> grid within <see cref="ExploreReach"/> of its town hall
    /// that it has never seen, then the next, until there is none left. Hurt, it comes home to heal, and
    /// another sets out a while later. The explorer is taken out of <paramref name="home"/>.
    /// </summary>
    private void Explore(Simulation sim, Building hall, List<int> home, Action<Command> issue)
    {
        var u = sim.Units;
        long tick = sim.Tick;
        if (_explorer != 0 && !u.Exists(_explorer))
        {
            Note(sim, "loses the soldier exploring round its town");
            _explorer = 0;
            _exploreGoal = null;
            _exploreAt = tick + ExploreAgainTicks;
        }
        if (_explorer != 0 && (_explorer == _scout || ShutIn(sim, u.IndexOf(_explorer))))
        {
            _explorer = 0; // the scout was picked from those at home too; one shut in where it stands goes nowhere
            _exploreGoal = null;
        }
        if (_exploreGoal is var (gx, gz))
        {
            int i = u.IndexOf(_explorer);
            home.Remove(_explorer);
            bool seen = sim.Vision.At(Player, gx, gz) != Sight.Unseen;
            bool hurt = Hurt(sim, i, ScoutHurtPercent);
            if (u.Order[i] == UnitOrder.Idle && u.Rout[i] == 0) _exploreStops++;
            if (!seen && !hurt && tick - _exploreSent <= ExploreGiveUpTicks && _exploreStops <= 3)
            {
                if (u.Order[i] == UnitOrder.Idle && u.Rout[i] == 0) issue(new MoveCommand(Player, new[] { _explorer }, gx, gz));
                return;
            }
            if (!seen) _explored.Add((gx, gz));
            _exploreGoal = null;
            if (hurt)
            {
                SendHome(sim, hall, _explorer, issue);
                if (!_mending.Contains(_explorer)) _mending.Add(_explorer);
                _explorer = 0;
                _exploreAt = tick + ExploreAgainTicks;
                return;
            }
        }
        if (tick < _exploreAt) return;
        int from = _explorer != 0 ? u.IndexOf(_explorer) : -1;
        var (hx, hz) = Middle(hall);
        var goal = ExploreGoal(sim, hx, hz, from >= 0 ? u.X[from].FloorToInt() : hx, from >= 0 ? u.Z[from].FloorToInt() : hz);
        if (goal != null && (_explorer != 0 || (_explorer = PickExplorer(sim, home)) != 0))
        {
            home.Remove(_explorer);
            _exploreGoal = goal;
            _exploreSent = tick;
            _exploreStops = 0;
            issue(new MoveCommand(Player, new[] { _explorer }, goal.Value.X, goal.Value.Z));
            return;
        }
        if (_explorer != 0)
        {
            SendHome(sim, hall, _explorer, issue); // nothing left to look at: a soldier like the others again
            _explorer = 0;
        }
    }

    /// <summary>The fastest soldier at home that is not hurt, mending or the scout (ties to the lowest id), or 0.</summary>
    private int PickExplorer(Simulation sim, List<int> home)
    {
        var u = sim.Units;
        int best = 0;
        Fix64 bestSpeed = Fix64.Zero;
        foreach (int id in home)
        {
            int i = u.IndexOf(id);
            if (i < 0 || id == _scout || _mending.Contains(id) || Hurt(sim, i, HealedPercent) || ShutIn(sim, i)) continue;
            var speed = sim.Content.Units[u.Def[i]].Speed;
            if (best == 0 || speed > bestSpeed) (best, bestSpeed) = (id, speed);
        }
        return best;
    }

    /// <summary>
    /// The point of the exploring grid (see <see cref="Explore"/>) it has never seen or been sent to that is
    /// nearest (x, z), or null when it has seen them all.
    /// </summary>
    private (int X, int Z)? ExploreGoal(Simulation sim, int hx, int hz, int x, int z)
    {
        var w = sim.World;
        (int X, int Z)? best = null;
        long bestD = long.MaxValue;
        for (int dz = -ExploreReach; dz <= ExploreReach; dz += ExploreGrid)
        for (int dx = -ExploreReach; dx <= ExploreReach; dx += ExploreGrid)
        {
            int px = hx + dx, pz = hz + dz;
            if (px < 2 || pz < 2 || px >= w.SizeX - 2 || pz >= w.SizeZ - 2) continue;
            if (sim.Vision.At(Player, px, pz) != Sight.Unseen || _explored.Contains((px, pz))) continue;
            // Near home first, then what is near where it stands.
            long d = Dist2(px, pz, hx, hz) * 2 + Dist2(px, pz, x, z);
            if (d < bestD) (bestD, best) = (d, (px, pz));
        }
        return best;
    }
}
