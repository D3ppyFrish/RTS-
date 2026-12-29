using System;
using System.Collections.Generic;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>
/// Gargoyles (a monster with <see cref="UnitDef.Stone"/>; see "Gargoyles" in docs/rules.md): living stone that roosts on the
/// broken plinths of an old watch-post on the hilltops (<see cref="LairDef.Perch"/>), one gargoyle on each plinth.
/// <list type="bullet">
/// <item><b>By day it is stone</b> (<see cref="UnitStore.Stone"/>): a statue that neither moves nor fights, and that blades
/// and arrows barely chip (<see cref="StoneDef.Blades"/> percent) while hammers, clubs and siege stones break it
/// (<see cref="StoneDef.Crush"/> percent). Stone mends (<see cref="StoneDef.Mend"/> hit points a second). Nobody picks a
/// statue to fight on their own but those whose blows crush (<see cref="CombatSystem"/>); an order still attacks one.</item>
/// <item><b>It cracks awake</b> (<see cref="UnitStore.Crack"/>, <see cref="StoneDef.CrackTicks"/>) when night falls, one
/// after another round the roost, or by day when a foe comes within <see cref="StoneDef.Wake"/> columns of one or anything
/// hurts one: then the whole roost cracks. While it cracks it is still stone, so a band with hammers that walks up to a
/// roost by day gets its first blows in for free.</item>
/// <item><b>By night it hunts</b>: each with nothing to do glides down on the easiest prey within
/// <see cref="StoneDef.Prowl"/> columns of the roost, workers and stragglers before soldiers in company (as the harpies
/// weigh their prey), and unlike the werewolves it does not shun the light. It strikes by stooping: its first blow from a
/// dive deals <see cref="StoneDef.Dive"/> percent more and knocks its prey down (<see cref="StoneDef.DownTicks"/>); then it
/// stays down on the ground, where swords reach it, for its <see cref="FlightDef.LowTicks"/>, and climbs away.</item>
/// <item><b>At dawn it flies home</b> to its plinth and turns to stone there. One still out when the sun is up turns to
/// stone wherever it is, stranded out in the open until the next nightfall: that is the time to break it.</item>
/// <item>Roused by day, the roost guards its plinths as any pack guards its den, then goes back to stone once it has had
/// nobody to fight for <see cref="RouseTicks"/>.</item>
/// </list>
/// Killing one pays its <see cref="UnitDef.Bounty"/>; clearing a roost pays its reward and opens a discovery tech
/// (<see cref="Content.Discovery.Gargoyles"/>) that carves <b>wall wardens</b> on the player's towers: one gargoyle of
/// their own on each finished tower, up to <see cref="WardensMost"/>, stone by day, waking when a foe comes within
/// <see cref="WardWake"/> columns of its tower or night falls, falling on foes within <see cref="WardReach"/> of it and
/// flying back to its tower to turn to stone again.
/// </summary>
public sealed partial class MonsterSystem
{
    /// <summary>The most wall wardens a player has, one on each finished tower.</summary>
    public const int WardensMost = 8;
    /// <summary>Columns round its tower within which a foe stirs a wall warden by day.</summary>
    public const int WardWake = 8;
    /// <summary>Columns round its tower within which a wall warden goes after foes; one further off goes home.</summary>
    public const int WardReach = 16;
    /// <summary>Levels above or below its tower within which a wall warden sees a foe.</summary>
    public const int WardHeight = 12;
    /// <summary>The unit a wall warden is (<c>data/units.json</c>).</summary>
    public const string WardenUnit = "warden_gargoyle";
    /// <summary>Ticks between one gargoyle of a roost cracking awake at nightfall and the next.</summary>
    public const int RippleTicks = 7;
    // Ticks of sleep a statue is kept in each tick, so the sleep never runs out while it is stone.
    private const int StoneSleep = 4;

    // Where a roost's plinths stand round its den: apart, so each gargoyle has its own.
    private static readonly (int X, int Z)[] PerchOffsets = { (2, 0), (-1, 2), (-1, -2), (-2, 0), (1, 2), (1, -2), (2, 2), (-2, -2) };

    // The wall wardens (tower id, unit id), by tower id.
    private readonly List<(int Tower, int Unit)> _wardens = new();
    private readonly List<int> _foes = new();

    /// <summary>The wall wardens: each (tower, gargoyle) by tower id.</summary>
    public IReadOnlyList<(int Tower, int Unit)> Wardens => _wardens;
    /// <summary>Blows struck by gargoyles stooping from a dive since the match began.</summary>
    public long Stoops { get; private set; }
    /// <summary>Gargoyles turned to stone out in the open at sunrise, away from their plinths, since the match began.</summary>
    public long Stranded { get; private set; }

    /// <summary>
    /// Looks only, not part of the state: what has turned to stone or cracked awake, and the stoops landed, in the last
    /// <see cref="ChangeTicks"/> ticks, for the game to draw the dust and chips of (oldest first).
    /// </summary>
    public IReadOnlyList<StoneChange> Changes => _changes;
    private readonly List<StoneChange> _changes = new();

    /// <summary>A unit (by id) that turned to stone, cracked awake, or was struck by a stoop, at that tick and place.</summary>
    public readonly record struct StoneChange(int Id, long Tick, StoneChangeKind Kind, Fix64 X, int Y, Fix64 Z);
    /// <summary>Ticks a change is kept in <see cref="Changes"/>.</summary>
    public const int ChangeTicks = 4 * Simulation.TicksPerSecond;

    private void Note(int i, StoneChangeKind kind)
    {
        if (_sim.Tick == 0) return; // placed at the start: nothing to see
        var u = U;
        _changes.Add(new StoneChange(u.Id[i], _sim.Tick, kind, u.X[i], u.Y[i], u.Z[i]));
    }

    /// <summary>True if unit i is stone now (a gargoyle by day, or one cracking awake).</summary>
    public bool IsStone(int i) => (uint)i < (uint)U.Count && U.Stone[i] > 0;

    /// <summary>
    /// Match setup, last of all and only with day and night on: the gargoyle roosts (a monster with <see cref="UnitDef.Stone"/>),
    /// spread as <see cref="PlaceWild()"/> spreads the rest and put up on the hilltop as an eyrie is (<see cref="LairDef.Perch"/>).
    /// Returns the lairs placed.
    /// </summary>
    public List<Lair> PlaceRoosts() => PlaceWild(raiders: false, roosts: true);

    /// <summary>
    /// A roost's ruin: the stump of an old column on the den, and round it a plinth for each of the pack, a block of dressed
    /// stone on the ground (<see cref="Lair.Perches"/>), low enough that a sword reaches whoever stands on it.
    /// </summary>
    private void RaisePlinths(Lair lair)
    {
        var w = World;
        for (int y = lair.Y; y < Math.Min(lair.Y + 3, w.SizeY - 1); y++) w.Set(lair.X, y, lair.Z, BlockType.StoneBrick);
        int want = lair.Monster.Lair!.Pack;
        foreach (var (ox, oz) in PerchOffsets)
        {
            if (lair.PerchSpots.Count == want) break;
            int x = lair.X + ox, z = lair.Z + oz;
            if (!w.InBounds(x, 0, z)) continue;
            int y = Walk.GroundLevel(w, x, z);
            if (y < 1 || y + 3 >= w.SizeY || Math.Abs(y - lair.Y) > 2) continue;
            if (w.Get(x, y - 1, z) is BlockType.Water or BlockType.Lava or BlockType.Bog or BlockType.Quicksand) continue;
            w.Set(x, y, z, BlockType.StoneBrick);
            lair.PerchSpots.Add((x, y + 1, z));
        }
    }

    /// <summary>A roost's pack: a gargoyle on each plinth (or by the den if it has none), stone from the start.</summary>
    private Lair Perched(Lair lair, UnitDef monster)
    {
        if (lair.PerchSpots.Count == 0) lair.PerchSpots.Add((lair.X + 1, Walk.GroundLevel(World, lair.X + 1, lair.Z), lair.Z));
        foreach (var (x, y, z) in lair.PerchSpots)
        {
            int id = _sim.SpawnUnit(Simulation.WildPlayer, monster.Id, x, z, y);
            if (id <= 0) continue;
            lair.PackIds.Add(id);
            Petrify(U.IndexOf(id));
        }
        _lairs.Add(lair);
        return lair;
    }

    /// <summary>Unit i turns to stone where it is: it stops whatever it was doing and stands as a statue.</summary>
    private void Petrify(int i)
    {
        var u = U;
        u.ClearCombat(i);
        u.Order[i] = UnitOrder.Idle;
        u.Low[i] = 0;
        u.Stone[i] = 1;
        u.Crack[i] = 0;
        Note(i, StoneChangeKind.Petrified);
        u.Asleep[i] = Math.Max(u.Asleep[i], StoneSleep);
    }

    /// <summary>Unit i starts to crack awake, if it is stone and not cracking already; <paramref name="extra"/> ticks later than usual.</summary>
    private void StartCrack(int i, int extra = 0)
    {
        var u = U;
        if (u.Stone[i] == 0 || u.Crack[i] > 0) return;
        u.Crack[i] = (Def(i).Stone?.CrackTicks ?? 1) + extra;
    }

    /// <summary>
    /// Stone unit i was hurt: it starts to crack awake, and a wild one's whole roost with it (the combat system calls this
    /// in place of waking a sleeper).
    /// </summary>
    internal void Disturb(int i)
    {
        if (!IsWild(i))
        {
            StartCrack(i);
            return;
        }
        int id = U.Id[i];
        foreach (var lair in _lairs)
            if (lair.Monster.Stone != null && lair.PackIds.Contains(id))
            {
                CrackRoost(lair);
                return;
            }
        StartCrack(i);
    }

    private void CrackRoost(Lair lair, int ripple = 0)
    {
        for (int k = 0; k < lair.PackIds.Count; k++)
        {
            int i = U.IndexOf(lair.PackIds[k]);
            if (i >= 0) StartCrack(i, ripple * k);
        }
    }

    /// <summary>
    /// Each tick: a gargoyle cracking awake counts down and is flesh again at the end of it; a statue sleeps on and mends.
    /// One that is beaten, or no longer the wild side's or a wall warden, is flesh at once.
    /// </summary>
    private void StepStone()
    {
        var u = U;
        long tick = _sim.Tick;
        int old = 0;
        while (old < _changes.Count && tick - _changes[old].Tick > ChangeTicks) old++;
        if (old > 0) _changes.RemoveRange(0, old);
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Stone[i] == 0) continue;
            var def = Def(i);
            if (u.Subdued[i] || u.Hp[i] <= 0 || def.Stone == null || (!IsWild(i) && def.Id != WardenUnit))
            {
                u.Stone[i] = u.Crack[i] = 0;
                u.Asleep[i] = 0;
                continue;
            }
            if (u.Crack[i] > 0 && --u.Crack[i] == 0)
            {
                u.Stone[i] = 0;
                u.Asleep[i] = 0;
                Note(i, StoneChangeKind.Woke);
                continue;
            }
            u.Asleep[i] = Math.Max(u.Asleep[i], StoneSleep);
            if (u.Crack[i] == 0 && def.Stone.Mend > 0 && (tick + u.Id[i]) % Simulation.TicksPerSecond == 0)
                u.Hp[i] = Math.Min(_sim.MaxHpOf(i), u.Hp[i] + def.Stone.Mend);
        }
        if (tick % Simulation.TicksPerSecond == 7) CarveWardens();
        if (_wardens.Count > 0 && tick % GuardInterval == 1) KeepWardens();
    }

    /// <summary>True if it is night now, with day and night on.</summary>
    private bool Night => _sim.DayNight && _sim.Conditions.Part == DayPart.Night;

    /// <summary>
    /// A roost's pack, by the time of day (see the top of this file). Always true: the roost is driven here, not by the
    /// plain guarding.
    /// </summary>
    private bool KeepRoost(Lair lair, StoneDef stone)
    {
        var u = U;
        long tick = _sim.Tick;
        bool night = Night, sunUp = _sim.DayNight ? _sim.Conditions.Part == DayPart.Day : true;
        bool dawn = false; // the night just ended: the pack makes for home
        if (night && !lair.RoostNight)
        {
            lair.RoostNight = true;
            CrackRoost(lair, RippleTicks); // nightfall: the roost cracks awake, one after another
        }
        else if (!night && lair.RoostNight)
        {
            if (sunUp) lair.RoostNight = false;
            dawn = true;
        }
        var def = lair.Monster.Lair!;
        Fix64 leash = Fix64.FromInt(def.Guard + def.Leash), prowl = Fix64.FromInt(stone.Prowl + def.Leash);
        int prey = -2, intruder = -2;
        for (int k = 0; k < lair.PackIds.Count; k++)
        {
            int id = lair.PackIds[k];
            int i = u.IndexOf(id);
            if (i < 0) continue;
            var (px, py, pz) = lair.PerchSpots[Math.Min(k, lair.PerchSpots.Count - 1)];
            if (u.Stone[i] > 0)
            {
                // A statue: stirred by a foe that comes too near (not at night: then it is cracking awake already).
                if (u.Crack[i] == 0 && !night && stone.Wake > 0 && FoeNear(i, stone.Wake)) CrackRoost(lair);
                continue;
            }
            Fix64 d2 = RoostDistance2(i, lair);
            if (dawn)
            {
                // The night is over: home to its plinth, and stone there; caught out by the sun, stone where it is.
                if (AtPerch(i, px, pz)) Petrify(i);
                else if (sunUp)
                {
                    Petrify(i);
                    Stranded++;
                }
                else FlyHome(i, px, py, pz);
                continue;
            }
            if (u.Target[i] != 0)
            {
                // Fighting: too far from the roost, it gives up and flies home.
                if (d2 > (night ? prowl * prowl : leash * leash))
                {
                    u.ClearCombat(i);
                    FlyHome(i, px, py, pz);
                }
                else if (!night) lair.RousedUntil = tick + RouseTicks;
                continue;
            }
            if (u.Order[i] != UnitOrder.Idle && !HeadedFor(i, px, pz)) continue; // chasing something it spotted itself
            if (night)
            {
                if (prey == -2) prey = RoostPrey(lair, stone);
                if (prey >= 0) Attack(i, prey);
                else if (!AtPerch(i, px, pz)) FlyHome(i, px, py, pz);
                continue;
            }
            // Roused by day: it guards its plinths, then goes back to stone once it has been calm for a while.
            if (intruder == -2) intruder = Intruder(lair);
            if (intruder >= 0)
            {
                Attack(i, intruder);
                lair.RousedUntil = tick + RouseTicks;
            }
            else if (!AtPerch(i, px, pz)) FlyHome(i, px, py, pz);
            else if (tick >= lair.RousedUntil) Petrify(i);
        }
        return true;
    }

    /// <summary>Squared distance from unit i to its roost's den.</summary>
    private Fix64 RoostDistance2(int i, Lair lair)
    {
        Fix64 dx = U.X[i] - Fix64.FromInt(lair.X), dz = U.Z[i] - Fix64.FromInt(lair.Z);
        return dx * dx + dz * dz;
    }

    /// <summary>True if flyer i has come down on column (x, z) (or the next one) with nothing to do.</summary>
    private bool AtPerch(int i, int x, int z)
    {
        var u = U;
        return u.Order[i] == UnitOrder.Idle && u.Target[i] == 0 && u.Low[i] == 0
            && Math.Abs(u.X[i].FloorToInt() - x) <= 1 && Math.Abs(u.Z[i].FloorToInt() - z) <= 1
            && u.Y[i] <= _sim.Movement.GroundUnder(u.X[i].FloorToInt(), u.Z[i].FloorToInt());
    }

    private bool HeadedFor(int i, int x, int z) => U.Order[i] == UnitOrder.Move && U.OrderX[i] == x && U.OrderZ[i] == z;

    /// <summary>Flyer i flies to its perch at (x, z) and comes down on it, fighting nobody on the way.</summary>
    private void FlyHome(int i, int x, int y, int z)
    {
        var u = U;
        if (HeadedFor(i, x, z)) return;
        u.ClearCombat(i);
        u.Order[i] = UnitOrder.Move;
        u.OrderX[i] = x;
        u.OrderZ[i] = z;
        u.ClearFormation(i);
        u.ArriveRadius[i] = Fix64.FromRatio(3, 10);
        u.Blocked[i] = 0;
        u.Field[i] = 0;
    }

    /// <summary>True if a foe of unit i's side (not beaten) stands within <paramref name="r"/> columns and <see cref="GuardHeight"/> levels of it.</summary>
    private bool FoeNear(int i, int r)
    {
        var u = U;
        _sim.Combat.Near(u.X[i], u.Y[i], u.Z[i], Fix64.FromInt(r), GuardHeight, u.Owner[i], allies: false, _foes);
        foreach (int j in _foes)
            if (!u.Subdued[j] && u.Hp[j] > 0 && !(IsWild(i) && IsWild(j)) && !(IsWild(i) && Spared(j))) return true;
        return false;
    }

    /// <summary>
    /// The prey a roost's pack goes after by night: the unit within its <see cref="StoneDef.Prowl"/> of the den and
    /// <see cref="HuntHeight"/> levels of it, not wild, beaten, spared or aboard, that weighs least as a wild flyer weighs
    /// its prey (workers, carts and stragglers before soldiers in company; ties to the lowest id); or -1.
    /// </summary>
    private int RoostPrey(Lair lair, StoneDef stone)
    {
        var u = U;
        int r = stone.Prowl;
        Fix64 r2 = Fix64.FromInt(r) * Fix64.FromInt(r);
        int best = -1;
        Fix64 bestW = Fix64.MaxValue;
        var grid = Players();
        var (x0, z0, x1, z1) = grid.Cells(lair.X - r - 1, lair.Z - r - 1, lair.X + r + 1, lair.Z + r + 1);
        for (int cz = z0; cz <= z1; cz++)
        for (int cx = x0; cx <= x1; cx++)
        for (int j = grid.First(cx, cz); j >= 0; j = grid.Next(j))
        {
            if (u.Subdued[j] || u.Aboard[j] != 0 || u.Hp[j] <= 0 || Spared(j) || Calls(lair.Monster, j) || Math.Abs(u.Y[j] - lair.Y) > HuntHeight) continue;
            if (u.Guise[j] != 0 || Def(j).IsGame) continue;
            Fix64 d = RoostDistance2(j, lair);
            if (d > r2) continue;
            Fix64 w = _sim.Combat.PreyWeight(j, d);
            if (w < bestW || (w == bestW && u.Id[j] < u.Id[best]))
            {
                best = j;
                bestW = w;
            }
        }
        return best;
    }

    /// <summary>
    /// Gargoyle i strikes unit t: true if the blow is a stoop, its first from a dive (it is not held low after an earlier
    /// blow), so it lands harder (<see cref="StoneDef.Dive"/>).
    /// </summary>
    internal static bool Stooping(UnitStore u, int i, UnitDef def) => def.Stone is { Dive: > 0 } && def.Flight != null && u.Low[i] == 0 && u.Stone[i] == 0;

    /// <summary>Gargoyle i's stoop has landed on unit t: t is knocked down (<see cref="StoneDef.DownTicks"/>).</summary>
    internal void Stooped(int i, UnitDef def, int t)
    {
        Stoops++;
        if (t >= 0) Note(t, StoneChangeKind.Stoop);
        if (def.Stone is not { DownTicks: > 0 } stone || t < 0 || !_sim.Combat.Staggerable(t)) return;
        U.Stunned[t] = Math.Max(U.Stunned[t], stone.DownTicks);
        _sim.Combat.NoteDown(t, stone.DownTicks, U.X[i], U.Z[i]);
    }

    // --- Wall wardens --------------------------------------------------------------------------------------

    /// <summary>
    /// Once a second: each player with the wall wardens (<see cref="Content.TechEffectType.WallGargoyles"/>) gets one carved on
    /// each finished tower of theirs without one, in building order, up to <see cref="WardensMost"/>; a warden whose tower is
    /// gone, or that died, is forgotten (one that lives on is a plain gargoyle of its side from then on).
    /// </summary>
    private void CarveWardens()
    {
        var u = U;
        _wardens.RemoveAll(w => u.IndexOf(w.Unit) < 0 || _sim.Buildings.Get(w.Tower) is not { Active: true } b || b.Owner != u.Owner[u.IndexOf(w.Unit)]);
        if (!_sim.Content.TryGetUnit(WardenUnit, out var warden)) return;
        for (int p = 0; p < Simulation.WildPlayer; p++)
        {
            if (!_sim.Economy.HasWallGargoyles(p)) continue;
            int have = 0;
            foreach (var w in _wardens)
                if (u.Owner[u.IndexOf(w.Unit)] == p) have++;
            foreach (var b in _sim.Buildings.All)
            {
                if (have >= WardensMost) break;
                if (b.Owner != p || !b.Active || !b.Def.IsTower || WardenOf(b.Id) >= 0) continue;
                int x = (b.X + b.MaxX) / 2, z = (b.Z + b.MaxZ) / 2;
                int id = _sim.SpawnUnit(p, warden.Id, x, z, _sim.Movement.GroundUnder(x, z));
                if (id <= 0) continue;
                _wardens.Insert(~SearchWarden(b.Id), (b.Id, id));
                Petrify(u.IndexOf(id));
                have++;
            }
        }
    }

    private int SearchWarden(int tower)
    {
        int lo = 0, hi = _wardens.Count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            int c = _wardens[mid].Tower.CompareTo(tower);
            if (c == 0) return mid;
            if (c < 0) lo = mid + 1;
            else hi = mid - 1;
        }
        return ~lo;
    }

    /// <summary>The wall warden carved on tower <paramref name="tower"/> (a unit id), or -1.</summary>
    public int WardenOf(int tower)
    {
        int k = SearchWarden(tower);
        return k >= 0 ? _wardens[k].Unit : -1;
    }

    /// <summary>
    /// Every <see cref="GuardInterval"/> ticks: each wall warden by the time of day. A statue cracks awake at nightfall or
    /// when a foe comes within <see cref="WardWake"/> of its tower. Awake, it falls on the nearest foe within
    /// <see cref="WardReach"/> of its tower, gives up one that gets further off, and with nobody to fight flies back to its
    /// tower, and turns to stone there unless it is night. One its owner sent off on an order is let be until it is done.
    /// </summary>
    private void KeepWardens()
    {
        var u = U;
        bool night = Night;
        foreach (var (tower, id) in _wardens)
        {
            int i = u.IndexOf(id);
            if (i < 0 || _sim.Buildings.Get(tower) is not { } b) continue;
            int x = (b.X + b.MaxX) / 2, z = (b.Z + b.MaxZ) / 2;
            int top = _sim.Movement.GroundUnder(x, z);
            if (u.Stone[i] > 0)
            {
                if (u.Crack[i] == 0 && (night || NearestFoe(i, x, top, z, WardWake) >= 0)) StartCrack(i);
                continue;
            }
            if (u.Target[i] != 0)
            {
                int t = u.IndexOf(u.Target[i]);
                if (t < 0 || u.Hp[t] <= 0 || u.Subdued[t] || b.ColumnDistance(u.X[t].FloorToInt(), u.Z[t].FloorToInt()) > WardReach)
                {
                    u.ClearCombat(i);
                    FlyHome(i, x, top, z);
                }
                continue;
            }
            if (u.Order[i] != UnitOrder.Idle && !HeadedFor(i, x, z)) continue;
            int foe = NearestFoe(i, x, top, z, WardReach);
            if (foe >= 0) Attack(i, foe);
            else if (!AtPerch(i, x, z)) FlyHome(i, x, top, z);
            else if (!night) Petrify(i);
        }
    }

    /// <summary>The foe of unit i's side (not beaten) nearest column (x, z) within <paramref name="r"/> columns and <see cref="WardHeight"/> levels of level y (ties to the lowest id), or -1.</summary>
    private int NearestFoe(int i, int x, int y, int z, int r)
    {
        var u = U;
        _sim.Combat.Near(Fix64.FromInt(x) + Fix64.Half, y, Fix64.FromInt(z) + Fix64.Half, Fix64.FromInt(r), WardHeight, u.Owner[i], allies: false, _foes);
        int best = -1;
        Fix64 bestD = Fix64.MaxValue;
        foreach (int j in _foes)
        {
            if (u.Subdued[j] || u.Hp[j] <= 0 || u.Guise[j] != 0 || Def(j).IsGame) continue;
            Fix64 dx = u.X[j] - Fix64.FromInt(x), dz = u.Z[j] - Fix64.FromInt(z);
            Fix64 d = dx * dx + dz * dz;
            if (d < bestD || (d == bestD && u.Id[j] < u.Id[best]))
            {
                best = j;
                bestD = d;
            }
        }
        return best;
    }
}

/// <summary>What a <see cref="MonsterSystem.StoneChange"/> was.</summary>
public enum StoneChangeKind : byte
{
    /// <summary>A gargoyle turned to stone.</summary>
    Petrified,
    /// <summary>A gargoyle cracked awake out of its stone.</summary>
    Woke,
    /// <summary>A gargoyle's stoop landed: the unit is the one struck, the place where.</summary>
    Stoop,
}
