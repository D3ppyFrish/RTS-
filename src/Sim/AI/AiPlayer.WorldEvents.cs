using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Sim.AI;

/// <summary>
/// World events (see <see cref="WorldEventSystem"/>) as the smart levels play them.
/// <list type="bullet">
/// <item><b>A great starfall</b> (Normal and up): if the marked spot is within <see cref="EventReach"/> of its town hall and
/// no more than <see cref="EventNearPercent"/> as far from it as from the nearest rival's, it sends an event party of spare
/// soldiers to stand just off the crater (out of the blast) while the star falls, and once it has landed onto the crater
/// to hold it, with workers digging the lode, the nearest blocks first (more the further it is from storage, see
/// <see cref="Diggers"/>). Easy and up keep
/// their units out of the blast: any of theirs inside the marked circle as it falls walk out of it.</item>
/// <item><b>A great migration</b> (Normal and up): while the herd passes within <see cref="EventReach"/> of its town hall,
/// an event party big enough for <see cref="HerdOddsPercent"/> of a band waits on its way (off perilous ground), goes to
/// meet the elk as they come and goes after them, one at a time (see <see cref="KeepHunting"/>).</item>
/// <item><b>A travelling fair</b> (Normal and up): within the same reach and fairness, a party of
/// <see cref="FairParty"/> goes to the camp; while one of its units is there it trades a lot every look for each offer it
/// can pay for twice over and whose goods it has less than <see cref="FairWants"/> of.</item>
/// <item><b>A blood moon</b> (Easy and up): its hunting parties weigh the packs half again as strong and no new hunting
/// party sets out unless it outweighs them so; from Normal up a new wave waits at home until the moon sets, unless it is
/// twice as strong as the enemy it knows of.</item>
/// </list>
/// The party is taken from those at home, as a hunting party is, and comes home when the event is over.
/// </summary>
public sealed partial class AiPlayer
{
    /// <summary>Furthest (columns) from its town hall that an event's spot draws a party.</summary>
    public const int EventReach = 400;
    /// <summary>It goes only where the spot is no more than this share (percent) as far from it as from the nearest rival hall.</summary>
    public const int EventNearPercent = 130;
    /// <summary>Most soldiers in an event party.</summary>
    public const int EventPartyMost = 10;
    /// <summary>Workers it keeps digging a fallen star's lode when storage is near it.</summary>
    public const int StarDiggers = 4;
    /// <summary>Most workers it keeps digging a fallen star's lode, however far from storage it fell.</summary>
    public const int StarDiggersMost = 10;
    /// <summary>Another digger for each this many columns from the crater to its nearest storage.</summary>
    public const int StarDiggerSpan = 40;
    /// <summary>It sends no more than this share (percent) of its workers to dig a fallen star's lode.</summary>
    public const int StarDiggerShare = 25;
    /// <summary>An event party goes at the herd only worth this share (percent) of the elk nearest it.</summary>
    public const int HerdOddsPercent = 125;
    /// <summary>Elk counted as one bunch round the nearest (columns).</summary>
    public const int HerdBunch = 10;
    /// <summary>Soldiers it sends to a travelling fair.</summary>
    public const int FairParty = 3;
    /// <summary>It buys a good at the fair while it has less than this of it.</summary>
    public const int FairWants = 300;

    private readonly List<int> _eventParty = new();
    private readonly List<int> _starDiggers = new();
    private int _eventFor = -1;
    /// <summary>The fallen star whose lode its diggers are on, during the event and after it while ore is left.</summary>
    private WorldEvent? _star;
    private long _starTended = long.MinValue / 2;
    private long _eventIssued = long.MinValue / 2;

    /// <summary>Its event party out now (by id).</summary>
    public IReadOnlyList<int> EventPartyIds => _eventParty;
    /// <summary>Workers it sent to dig a fallen star's lode (by id).</summary>
    public IReadOnlyList<int> StarDiggerIds => _starDiggers;
    /// <summary>Lots it has traded at travelling fairs.</summary>
    public int FairLots { get; private set; }
    /// <summary>Event parties it has sent.</summary>
    public int EventParties { get; private set; }

    /// <summary>True while a blood moon is on: hunting parties weigh packs half again as strong.</summary>
    private static bool MoonUp(Simulation sim) => sim.Happenings.MonsterDamagePercent > 0;

    /// <summary>From Normal up: true if a new wave worth <paramref name="mine"/> waits at home for the blood moon to set.</summary>
    private bool MoonHolds(Simulation sim, long mine, long theirs)
    {
        if (!Skilled || !MoonUp(sim) || mine > 2 * theirs) return false;
        if (Level >= AiLevel.Hard && sim.Tick % (10 * Tps) < ArmyTicks) Note(sim, "holds its wave at home under the blood moon");
        return true;
    }

    /// <summary>
    /// True if the spot is one to go to: within <see cref="EventReach"/> of its hall and not much further from it than
    /// from the nearest rival's town hall.
    /// </summary>
    private bool WorthGoing(Simulation sim, Building hall, int x, int z)
    {
        var (hx, hz) = Middle(hall);
        int mine = IntMath.Distance(hx, hz, x, z);
        if (mine > EventReach) return false;
        int theirs = int.MaxValue;
        for (int p = 0; p < Simulation.WildPlayer; p++)
        {
            if (!Rival(p) || sim.Economy.TownHall(p) is not { } rival) continue;
            var (rx, rz) = Middle(rival);
            theirs = Math.Min(theirs, IntMath.Distance(rx, rz, x, z));
        }
        return theirs == int.MaxValue || (long)mine * 100 <= (long)theirs * EventNearPercent;
    }

    /// <summary>The world event now, as it plays it: see the class notes. The party is taken out of <paramref name="home"/>.</summary>
    private void EventStep(Simulation sim, Building hall, List<int> home, int guardPercent, Action<Command> issue)
    {
        var u = sim.Units;
        _eventParty.RemoveAll(id => !u.Exists(id));
        _starDiggers.RemoveAll(id => !u.Exists(id));
        var e = sim.Happenings.Current;
        // The ore a fallen star leaves stays in its crater once the event is over: its diggers there dig on until it is
        // all out, then go back to their work.
        if (_star != null && _star != e)
        {
            var (hx, hz) = Middle(hall);
            if (_starDiggers.Count > 0 && LodeBlock(sim, _star, hx, hz, claimed: true) != null)
            {
                if (sim.Tick - _starTended >= 5 * Tps)
                {
                    _starTended = sim.Tick;
                    TendDiggers(sim, _star, hx, hz, more: false, issue);
                }
            }
            else
            {
                if (_starDiggers.Count > 0)
                {
                    issue(new StopCommand(Player, _starDiggers.ToArray()));
                    issue(new AutomateCommand(Player, _starDiggers.ToArray(), true));
                    _starDiggers.Clear();
                }
                _star = null;
            }
        }
        if (e == null || e.Index != _eventFor && _eventFor >= 0)
        {
            if (_eventParty.Count > 0 || _starDiggers.Count > 0 && _star == null) EndEvent(sim, hall, issue, keepDiggers: _star != null);
            _eventFor = -1;
            if (e == null) return;
        }
        if (e.Def.Kind == WorldEventKind.Starfall && e.Phase == WorldEventPhase.Coming) ClearBlast(sim, e, issue);
        // A wreck is its warships' to fight over (see WatchTheSea), not a party's on foot.
        if (!Skilled || e.Def.Kind is WorldEventKind.BloodMoon or WorldEventKind.Wreck) return;
        home.RemoveAll(_eventParty.Contains);
        if (_eventParty.Count == 0 && _eventFor != e.Index) Gather(sim, hall, home, guardPercent, e, issue);
        if (_eventParty.Count == 0 && _starDiggers.Count == 0) return;
        switch (e.Def.Kind)
        {
            case WorldEventKind.Starfall: KeepStar(sim, hall, e, issue); break;
            case WorldEventKind.Migration: KeepHunting(sim, hall, e, issue); break;
            case WorldEventKind.Fair: KeepFair(sim, e, issue); break;
        }
    }

    /// <summary>A party for the event sets out, if it is worth going to and it has the soldiers to spare.</summary>
    private void Gather(Simulation sim, Building hall, List<int> home, int guardPercent, WorldEvent e, Action<Command> issue)
    {
        var u = sim.Units;
        var (hx, hz) = Middle(hall);
        // Not while its town is under attack: those it would send are needed at home.
        if (NearestEnemy(sim, hx, hz, 2 * DefendRadius, soldiersOnly: true) >= 0) return;
        int x = e.X, z = e.Z;
        if (e.Def.Kind == WorldEventKind.Migration)
        {
            (x, z) = Intercept(sim, e, hx, hz);
            if (IntMath.Distance(x, z, hx, hz) > EventReach || e.Came >= e.Def.Count && e.HerdPastMiddle && NearestElk(sim, e, hx, hz, EventReach) == null) return;
        }
        else if (!WorthGoing(sim, hall, x, z)) return;
        var ready = new List<int>(home);
        ready.RemoveAll(_mending.Contains);
        ready.RemoveAll(id => Hurt(sim, u.IndexOf(id), HealedPercent));
        ready.RemoveAll(id => LeadsWave(sim, u.IndexOf(id))); // its champion is kept for the waves and the town's defence (hero duels)
        int guard = Math.Max(LeastGuard, home.Count * guardPercent / 100);
        int spare = Math.Min(ready.Count - guard, e.Def.Kind == WorldEventKind.Fair ? FairParty : EventPartyMost);
        if (spare < (e.Def.Kind == WorldEventKind.Fair ? 1 : LeastHunt)) return;
        SortNearest(sim, ready, x, z);
        if (e.Def.Kind == WorldEventKind.Migration)
        {
            // Enough for one band of the herd (it comes on in bands, see WorldEventSystem.BandSize).
            long herd = Power(e.Def.Beast!, e.Def.Beast!.MaxHp) * WorldEventSystem.BandSize;
            long worth = 0;
            foreach (int id in ready)
            {
                if (_eventParty.Count >= spare) break;
                if (_eventParty.Count >= LeastHunt && worth * 100 >= herd * HerdOddsPercent) break;
                _eventParty.Add(id);
                worth += PowerOf(sim, [id]);
            }
            if (worth * 100 < herd * HerdOddsPercent)
            {
                _eventParty.Clear();
                return;
            }
        }
        else _eventParty.AddRange(ready.GetRange(0, spare));
        home.RemoveAll(_eventParty.Contains);
        _eventFor = e.Index;
        EventParties++;
        string what = e.Def.Kind switch
        {
            WorldEventKind.Starfall => "where the star falls",
            WorldEventKind.Migration => "meet the herd",
            _ => "the travelling fair",
        };
        Note(sim, $"sends a party of {_eventParty.Count} to {what} at {x},{z}");
        _eventIssued = long.MinValue / 2;
    }

    /// <summary>Easy and up: its units inside the circle a star will strike walk out of it before it lands.</summary>
    private void ClearBlast(Simulation sim, WorldEvent e, Action<Command> issue)
    {
        if (!Smart || sim.Tick % ArmyTicks != 0) return;
        var u = sim.Units;
        int r = e.Def.Radius + 3;
        var out_ = new List<int>();
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != Player || u.Aboard[i] != 0) continue;
            if (IntMath.Distance(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), e.X, e.Z) <= r) out_.Add(u.Id[i]);
        }
        if (out_.Count == 0 || sim.Economy.TownHall(Player) is not { } hall) return;
        var (hx, hz) = Middle(hall);
        var (sx, sz) = Off(e.X, e.Z, hx, hz, r + 4);
        issue(new MoveCommand(Player, out_.ToArray(), sx, sz));
    }

    /// <summary>A spot <paramref name="d"/> columns from (x, z) toward (tx, tz).</summary>
    private static (int X, int Z) Off(int x, int z, int tx, int tz, int d)
    {
        long dx = tx - x, dz = tz - z;
        long len = Math.Max(1, IntMath.ISqrt(dx * dx + dz * dz));
        return (x + (int)(dx * d / len), z + (int)(dz * d / len));
    }

    /// <summary>The starfall: wait off the crater while it falls, then hold the crater and dig the lode.</summary>
    private void KeepStar(Simulation sim, Building hall, WorldEvent e, Action<Command> issue)
    {
        if (sim.Tick - _eventIssued < 5 * Tps) return;
        _eventIssued = sim.Tick;
        var (hx, hz) = Middle(hall);
        if (!e.Landed)
        {
            var (sx, sz) = Off(e.X, e.Z, hx, hz, e.Def.Radius + 6);
            if (_eventParty.Count > 0) issue(new MoveCommand(Player, _eventParty.ToArray(), sx, sz));
            return;
        }
        if (_eventParty.Count > 0) issue(new AttackMoveCommand(Player, _eventParty.ToArray(), e.X, e.Z));
        _star = e;
        TendDiggers(sim, e, hx, hz, more: true, issue);
    }

    /// <summary>
    /// Its diggers on the fallen star's lode, every few seconds; with <paramref name="more"/>, more are sent while it has
    /// fewer than <see cref="Diggers"/>.
    /// </summary>
    private void TendDiggers(Simulation sim, WorldEvent e, int hx, int hz, bool more, Action<Command> issue)
    {
        // Diggers walk out to the crater first (a far block is no job to start from home), then dig the lode, the
        // block nearest each first. Those turned to other work, and all of them once it is dug out, go back to their
        // automatic work.
        var u = sim.Units;
        var release = new List<int>();
        var walk = new List<int>();
        var dig = new List<int>();
        // Not into a crater held by a stronger enemy: workers sent there only die.
        int hold = e.Def.Radius + HoldReach;
        bool held = EnemyPowerNear(sim, e.X, e.Z, hold) > PowerNear(sim, _eventParty, e.X, e.Z, hold);
        if (held && _starDiggers.Count > 0) Note(sim, "keeps its workers off the fallen star's crater: their soldiers hold it");
        bool any = !held && LodeBlock(sim, e, hx, hz, claimed: true) != null;
        foreach (int id in _starDiggers)
        {
            int i = u.IndexOf(id);
            if (i < 0) continue;
            if (held)
            {
                release.Add(id);
                continue;
            }
            if (u.Job[i] == UnitJob.Gather && Lode(u.JobBlock[i])) continue; // digging, or taking what it dug home
            if (u.Job[i] != UnitJob.None || !any) release.Add(id);
            else if (IntMath.Distance(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), e.X, e.Z) > e.Def.Radius + DigFrom) walk.Add(id);
            else dig.Add(id);
        }
        if (release.Count > 0)
        {
            issue(new AutomateCommand(Player, release.ToArray(), true));
            _starDiggers.RemoveAll(release.Contains);
        }
        if (walk.Count > 0)
        {
            var (wx, wz) = Off(e.X, e.Z, hx, hz, e.Def.Radius);
            issue(new MoveCommand(Player, walk.ToArray(), wx, wz));
        }
        foreach (int id in dig)
        {
            int i = u.IndexOf(id);
            if (LodeBlock(sim, e, u.X[i].FloorToInt(), u.Z[i].FloorToInt()) is var (dx, dy, dz))
                issue(new GatherCommand(Player, [id], dx, dy, dz));
        }
        int want = Diggers(sim, e) - _starDiggers.Count;
        if (!more || want <= 0 || !any) return;
        var (cx, cz) = (e.X, e.Z);
        var near = new List<(int Rank, long D, int Id)>();
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != Player || sim.Content.Units[u.Def[i]].Role != UnitRole.Worker || u.Rout[i] > 0 || _starDiggers.Contains(u.Id[i])) continue;
            if (_passMiners.Contains(u.Id[i]) || _woodSent.Contains(u.Id[i]) || _charcoalers.Contains(u.Id[i]) || AtHall(u.Id[i])) continue;
            bool idle = u.Job[i] == UnitJob.None && u.Order[i] == UnitOrder.Idle && !u.Held[i] && Free(sim, i);
            bool common = u.Job[i] == UnitJob.Gather && u.JobBlock[i] is BlockType.Stone or BlockType.Wood && u.CarryAmount[i] == 0;
            if (!idle && !common) continue;
            near.Add((idle ? 0 : 1, Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), cx, cz), u.Id[i]));
        }
        if (near.Count == 0) return;
        near.Sort((a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : a.D != b.D ? a.D.CompareTo(b.D) : a.Id.CompareTo(b.Id));
        var ids = new List<int>();
        for (int k = 0; k < Math.Min(want, near.Count); k++) ids.Add(near[k].Id);
        // Off automatic work while they dig, or the town's automation takes them straight back; out to the crater.
        issue(new AutomateCommand(Player, ids.ToArray(), false));
        issue(new StopCommand(Player, ids.ToArray()));
        var (ox, oz) = Off(e.X, e.Z, hx, hz, e.Def.Radius);
        issue(new MoveCommand(Player, ids.ToArray(), ox, oz));
        _starDiggers.AddRange(ids);
        Note(sim, $"sends {ids.Count} worker{(ids.Count == 1 ? "" : "s")} to dig the fallen star's lode");
    }

    /// <summary>
    /// Workers it keeps on a fallen star's lode: <see cref="StarDiggers"/>, and one more for each
    /// <see cref="StarDiggerSpan"/> columns the ore has to go to its nearest storage (each load is five blocks, and a far
    /// crater's loads spend most of the time on the road), up to <see cref="StarDiggersMost"/> and no more than
    /// <see cref="StarDiggerShare"/> of its workers.
    /// </summary>
    private int Diggers(Simulation sim, WorldEvent e)
    {
        int far = sim.Economy.NearestStorage(Player, e.X, e.Z) is { } s ? s.ColumnDistance(e.X, e.Z) : 0;
        int want = Math.Min(StarDiggersMost, StarDiggers + far / StarDiggerSpan);
        return Math.Max(Math.Min(StarDiggers, Workers(sim)), Math.Min(want, Workers(sim) * StarDiggerShare / 100));
    }

    /// <summary>Columns beyond the crater's edge within which soldiers count as holding it.</summary>
    public const int HoldReach = 12;

    /// <summary>The power of the enemy soldiers it sees within <paramref name="r"/> columns of (x, z).</summary>
    private long EnemyPowerNear(Simulation sim, int x, int z, int r)
    {
        var u = sim.Units;
        long sum = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (!RaidFoe(sim, i) || u.Subdued[i] || u.Owner[i] == Simulation.WildPlayer) continue;
            if (Smart && !sim.Vision.SeesUnit(Player, i)) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (!def.CanAttack || def.Role is UnitRole.Worker or UnitRole.Trader) continue;
            if (Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), x, z) > (long)r * r) continue;
            sum += Power(def, u.Hp[i]);
        }
        return sum;
    }

    /// <summary>The power of those of <paramref name="ids"/> within <paramref name="r"/> columns of (x, z).</summary>
    private static long PowerNear(Simulation sim, List<int> ids, int x, int z, int r)
    {
        var u = sim.Units;
        long sum = 0;
        foreach (int id in ids)
        {
            int i = u.IndexOf(id);
            if (i < 0 || Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), x, z) > (long)r * r) continue;
            sum += Power(sim.Content.Units[u.Def[i]], u.Hp[i]);
        }
        return sum;
    }

    /// <summary>Columns beyond the crater's edge from which a digger starts on the lode (further, it walks there first).</summary>
    public const int DigFrom = 6;

    private static bool Lode(BlockType b) => b is BlockType.GoldOre or BlockType.Crystal or BlockType.IronOre;

    /// <summary>
    /// The block of the lode still in the ground that is nearest (x, z) and nobody is on (or, with
    /// <paramref name="claimed"/>, any still in the ground); or null.
    /// </summary>
    private static (int X, int Y, int Z)? LodeBlock(Simulation sim, WorldEvent e, int x, int z, bool claimed = false)
    {
        (int, int, int)? best = null;
        long bestD = long.MaxValue;
        foreach (var (bx, by, bz, b) in e.Lode)
        {
            if (sim.World.Get(bx, by, bz) != b || !claimed && sim.Economy.Claimed(bx, by, bz)) continue;
            long d = Dist2(bx, bz, x, z);
            if (d < bestD) (bestD, best) = (d, (bx, by, bz));
        }
        return best;
    }

    /// <summary>Columns round its party within which it goes after the herd's elk.</summary>
    public const int HerdLook = 14;

    /// <summary>
    /// Where on the herd's way, from the middle toward either edge, it passes nearest (hx, hz) on ground that is not
    /// <see cref="Perilous"/> (the nearest of all if every spot is): the hunters wait there rather than chase a herd
    /// that walks nearly as fast as they do. The middle of the land is the shadowed wilds and lairs lie along the way,
    /// and a party left standing in them is picked off long before the herd comes.
    /// </summary>
    private (int X, int Z) Intercept(Simulation sim, WorldEvent e, int hx, int hz)
    {
        (int X, int Z) best = (e.X, e.Z), safe = (-1, -1);
        long bestD = Dist2(e.X, e.Z, hx, hz), safeD = long.MaxValue;
        if (!Perilous(sim, e.X, e.Z)) (safe, safeD) = (best, bestD);
        foreach (var (ex, ez) in new[] { (e.FromX, e.FromZ), (e.ToX, e.ToZ) })
            for (int k = 1; k <= 16; k++)
            {
                int x = e.X + (ex - e.X) * k / 16, z = e.Z + (ez - e.Z) * k / 16;
                long d = Dist2(x, z, hx, hz);
                if (d < bestD) (bestD, best) = (d, (x, z));
                if (d < safeD && !Perilous(sim, x, z)) (safeD, safe) = (d, (x, z));
            }
        return safeD < long.MaxValue ? safe : best;
    }

    /// <summary>Columns beyond a lair's guard within which it keeps an event party from waiting.</summary>
    public const int LairMargin = 12;

    /// <summary>
    /// True if column (x, z) is no place for an event party to wait: in the shadowed wilds, or near a lair whose monsters
    /// are still about (one it has seen).
    /// </summary>
    private bool Perilous(Simulation sim, int x, int z)
    {
        if (sim.Map.BiomeAt(x, z) == Biome.Wilds) return true;
        foreach (var lair in sim.Monsters.Lairs)
        {
            if (lair.Cleared || lair.Monster.IsGame || !LairKnown(sim, lair)) continue;
            long r = (lair.Monster.Lair?.Guard ?? 0) + LairMargin;
            if (Dist2(x, z, lair.X, lair.Z) <= r * r) return true;
        }
        return false;
    }

    /// <summary>
    /// The migration: until the herd comes on, the party waits on its way where it passes nearest the hall. Once elk are
    /// within <see cref="EventReach"/> of the hall it goes to meet the one nearest it (the herd strays from its line round
    /// woods and water, so waiting on the line alone misses it), and goes after the elk that come within
    /// <see cref="HerdLook"/>; it breaks off if what it has left is worth less than the bunch it fights, and comes home once
    /// the whole herd has come on, is past the middle of its way and none of it is left within reach.
    /// </summary>
    private void KeepHunting(Simulation sim, Building hall, WorldEvent e, Action<Command> issue)
    {
        if (sim.Tick - _eventIssued < 2 * Tps) return;
        _eventIssued = sim.Tick;
        var (hx, hz) = Middle(hall);
        var u = sim.Units;
        long cx = 0, cz = 0;
        foreach (int id in _eventParty)
        {
            int i = u.IndexOf(id);
            cx += u.X[i].FloorToInt();
            cz += u.Z[i].FloorToInt();
        }
        int px = (int)(cx / _eventParty.Count), pz = (int)(cz / _eventParty.Count);
        // Too few left (picked off on the way) to take on a band: home.
        long band = Power(e.Def.Beast!, e.Def.Beast!.MaxHp) * WorldEventSystem.BandSize;
        if (_eventParty.Count < LeastHunt || PowerOf(sim, _eventParty) * 100 < band * BreakOffPercent / 2)
        {
            Note(sim, $"its party of {_eventParty.Count} is too weak now for the herd and comes home");
            EndEvent(sim, hall, issue, keepDiggers: _star != null);
            return;
        }
        if (NearestElk(sim, e, px, pz, HerdLook) is { } elk)
        {
            var bunch = Bunch(sim, e, u.X[elk].FloorToInt(), u.Z[elk].FloorToInt());
            long herd = PowerOf(sim, bunch), worth = PowerOf(sim, _eventParty);
            if (worth * 100 < herd * BreakOffPercent)
            {
                Note(sim, $"its party of {_eventParty.Count} breaks off from the herd: {worth / 1000}k left against {herd / 1000}k ({bunch.Count} elk)");
                EndEvent(sim, hall, issue, keepDiggers: _star != null);
                return;
            }
            issue(new AttackCommand(Player, _eventParty.ToArray(), u.Id[elk]));
            return;
        }
        // None at hand: go to meet the nearest of those within reach of home and not far off where it waits (deep in the
        // wild the lairs pick a party off before it gets there), else wait for the herd, or come home once all of it has
        // come on and none is left within reach. It walks ready to fight: rivals come to the same ground.
        var (wx, wz) = Intercept(sim, e, hx, hz);
        if (NearestElk(sim, e, wx, wz, MeetReach, (hx, hz)) is { } far && !Perilous(sim, u.X[far].FloorToInt(), u.Z[far].FloorToInt()))
        {
            issue(new AttackMoveCommand(Player, _eventParty.ToArray(), u.X[far].FloorToInt(), u.Z[far].FloorToInt()));
            return;
        }
        if (e.On && e.Came >= e.Def.Count && e.HerdPastMiddle && NearestElk(sim, e, hx, hz, EventReach) == null)
        {
            EndEvent(sim, hall, issue, keepDiggers: _star != null);
            return;
        }
        issue(new AttackMoveCommand(Player, _eventParty.ToArray(), wx, wz));
    }

    /// <summary>Columns round where it waits for the herd within which its party goes to meet the elk.</summary>
    public const int MeetReach = 200;

    /// <summary>
    /// The elk of the herd nearest (x, z) within <paramref name="reach"/> columns, as an index; or null. With
    /// <paramref name="home"/>, only those within <see cref="EventReach"/> of it.
    /// </summary>
    private static int? NearestElk(Simulation sim, WorldEvent e, int x, int z, int reach, (int X, int Z)? home = null)
    {
        var u = sim.Units;
        int? best = null;
        long bestD = (long)reach * reach + 1;
        foreach (int id in e.Herd)
        {
            int i = u.IndexOf(id);
            if (i < 0) continue;
            if (home is var (hx, hz) && Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), hx, hz) > (long)EventReach * EventReach) continue;
            long d = Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), x, z);
            if (d < bestD) (bestD, best) = (d, i);
        }
        return best;
    }

    /// <summary>The elk within <see cref="HerdBunch"/> columns of (x, z), by id.</summary>
    private static List<int> Bunch(Simulation sim, WorldEvent e, int x, int z)
    {
        var u = sim.Units;
        var list = new List<int>();
        foreach (int id in e.Herd)
        {
            int i = u.IndexOf(id);
            if (i >= 0 && Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), x, z) <= (long)HerdBunch * HerdBunch) list.Add(id);
        }
        return list;
    }

    /// <summary>The fair: the party goes to the camp, and once there it trades what it can spare for what it lacks.</summary>
    private void KeepFair(Simulation sim, WorldEvent e, Action<Command> issue)
    {
        if (sim.Tick - _eventIssued >= 5 * Tps && _eventParty.Count > 0)
        {
            _eventIssued = sim.Tick;
            issue(new MoveCommand(Player, _eventParty.ToArray(), e.X, e.Z));
        }
        if (!e.On || sim.Tick % ArmyTicks != 0) return;
        for (int k = 0; k < e.Def.Offers.Length; k++)
        {
            var o = e.Def.Offers[k];
            if (sim.Happenings.CheckFair(Player, k) != FairResult.Ok) continue;
            if (sim.Economy.Stock(Player, o.Give.Good) < 2 * o.Give.Amount || sim.Economy.Stock(Player, o.Get.Good) >= FairWants) continue;
            issue(new FairTradeCommand(Player, k));
            FairLots++;
            Note(sim, $"trades {o.Give.Amount} {o.Give.Good} for {o.Get.Amount} {o.Get.Good} at the travelling fair");
        }
    }

    /// <summary>
    /// The event is over for it: the party comes home, the hurt to heal; the diggers go back to their work, unless
    /// <paramref name="keepDiggers"/> (a fallen star's ore is left to dig).
    /// </summary>
    private void EndEvent(Simulation sim, Building hall, Action<Command> issue, bool keepDiggers = false)
    {
        var u = sim.Units;
        foreach (int id in _eventParty)
            if (Hurt(sim, u.IndexOf(id), HealedPercent) && !_mending.Contains(id)) _mending.Add(id);
        if (_eventParty.Count > 0)
        {
            var (rx, rz) = RallyAt(sim, hall, null);
            issue(new MoveCommand(Player, _eventParty.ToArray(), rx, rz));
        }
        _eventParty.Clear();
        if (keepDiggers) return;
        if (_starDiggers.Count > 0)
        {
            issue(new StopCommand(Player, _starDiggers.ToArray()));
            issue(new AutomateCommand(Player, _starDiggers.ToArray(), true));
        }
        _starDiggers.Clear();
    }
}
