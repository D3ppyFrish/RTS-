using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Sim.AI;

// Ascendancy of its own (see AscendancySystem), from Normal up: a long match is one it can win by its great work too.
//
// - From AscendTicks into the match (HardAscendTicks for Hard), with nothing being researched, it researches its
//   faction's final tech, and before it whatever that still needs (the first missing one of those, deepest first),
//   saving up for each.
// - Once the final tech is being researched (or is done), it picks a hall in the deep caves: the chamber nearest its
//   town hall within AscendReach that it has seen, on the upper level (no lava), with no crawler nest it has not cleared
//   within NestRoom, no city-state's town in it and away from the heart and the corrupted ground. In that chamber it
//   looks for the 7 by 7 floor (within HallSearch columns of the chamber's middle and HallDrop levels under it) that
//   takes the fewest blocks dug to stand clear: solid ground under every column, nothing but natural ground, rock, ore
//   and mushrooms where the great work stands, and open cave over the two levels diggers on the floor reach (round it
//   too, as high as a unit, for its builders to stand on), and no water or lava within three columns. A chamber with no such floor is left alone for the match.
// - HallDiggers of its workers (taken off automation) dig the hall out as a room under the rock (a dig area with a top,
//   see DigAreaCommand.Top), after putting up a storehouse in the chamber by it (so that what they dig is not carried up
//   to the town), a column wider than the great work all round, the dig area's stair along a row outside
//   that. It
//   gives up on a chamber when the hall is still not clear after DigGiveUpTicks or two dig areas.
// - It lays out a mason's yard if it has none, and keeps a worker cutting stone there while it has less cut stone than
//   the great work takes. It saves up for the great work (every good of its price kept in hand), so its market buys
//   the crystal and gold it lacks, and a mountain pass's gold seams are mined for it (see PassGood). While it waits,
//   the diggers dig crystal, then gold, from the chamber round the hall (within MaterialReach) while it is short of them.
// - With the tech and the goods it lays the great work out on the hall's floor with its diggers, who build it (topped
//   up if any fall), and once it stands they go back to being automatic.
// - A guard of HallGuard soldiers (Hard HardHallGuard) stands by the hall from the moment it is dug until the great work
//   is gone, taken from those at home that it can spare beyond the guard, and sent back whenever they wander off.
// Easy and the classic level never build great works.
public sealed partial class AiPlayer
{
    /// <summary>Ticks into the match before Normal goes for a great work of its own (Hard: <see cref="HardAscendTicks"/>).</summary>
    public const int AscendTicks = 25 * 60 * Tps, HardAscendTicks = 20 * 60 * Tps;
    /// <summary>Columns from its town hall to the farthest chamber it digs its hall in.</summary>
    public const int AscendReach = 240;
    /// <summary>Workers that dig out the hall and build the great work.</summary>
    public const int HallDiggers = 4;
    /// <summary>Soldiers that guard the hall (Normal), and at Hard.</summary>
    public const int HallGuard = 6, HardHallGuard = 8;
    /// <summary>Columns from a chamber's middle in which it looks for a floor for the hall, and levels under its middle.</summary>
    public const int HallSearch = 16, HallDrop = 10;
    /// <summary>Columns round a chamber's middle in which an uncleared lair, or a city-state's town, rules the chamber out.</summary>
    public const int NestRoom = 40;
    /// <summary>Ticks after it starts digging a hall that it gives up on the chamber if the hall is not clear yet.</summary>
    public const int DigGiveUpTicks = 10 * 60 * Tps;
    /// <summary>Columns round the hall in which its diggers look for crystal and gold while it saves up.</summary>
    public const int MaterialReach = 24;
    /// <summary>Ticks after marking out a dig area, or sending its diggers to a seam, before it looks at how they do.</summary>
    public const int HallSettleTicks = 10 * Tps;
    /// <summary>Columns from the hall's middle within which it puts up a storehouse in the chamber.</summary>
    public const int HallStoreReach = 20;

    private sealed class Hall
    {
        public int Chamber, X, Z, Floor, Top, Digs;
        public long DugFrom, LastDig;
        public bool Dug;
        // Its storehouse in the chamber: 0 before it looks for room, -1 if it found none (or could not pay).
        public int Store;
        public long GatheredAt = long.MinValue;
    }

    /// <summary>The tick it goes for a great work from; -1 (the default) for its level's (<see cref="AscendTicks"/>, <see cref="HardAscendTicks"/>).</summary>
    public long AscendFrom { get; set; } = -1;

    private Hall? _hall;
    private readonly List<int> _hallDiggers = new();
    private readonly List<int> _hallGuard = new();
    private readonly List<int> _badChambers = new();
    private readonly List<(int X, int Y, int Z)> _seamsTried = new();
    private int _hallCutter;
    private long _cutterAt = long.MinValue;

    /// <summary>The floor it has picked for its great work (the corner column and the level it stands at), if any.</summary>
    public (int X, int Z, int Floor)? HallFloor => _hall is { } h ? (h.X, h.Z, h.Floor) : null;
    /// <summary>True once its hall is dug out and clear for the great work.</summary>
    public bool HallDug => _hall?.Dug ?? false;
    /// <summary>Workers digging out its hall or building its great work, by id.</summary>
    public IReadOnlyList<int> HallDiggerIds => _hallDiggers;
    /// <summary>Soldiers guarding its hall, by id.</summary>
    public IReadOnlyList<int> HallGuardIds => _hallGuard;
    /// <summary>Great works it has laid out.</summary>
    public int GreatWorksLaid { get; private set; }

    /// <summary>True for a worker it keeps at the hall or cutting stone for it (no other job takes it).</summary>
    private bool AtHall(int id) => _hallDiggers.Contains(id) || (id != 0 && id == _hallCutter);

    /// <summary>Its faction's great work, or null.</summary>
    private BuildingDef? GreatWorkDef(Simulation sim)
    {
        var faction = sim.FactionOf(Player);
        foreach (var d in sim.Content.Buildings)
            if (d.Kind == BuildingKind.GreatWork && d.Faction == faction) return d;
        return null;
    }

    /// <summary>The first tech the great work still needs, deepest first (the final tech last), or null once all are done.</summary>
    private TechDef? NextAscendTech(Simulation sim, TechDef tech)
    {
        if (sim.Economy.HasTech(Player, tech)) return null;
        foreach (var r in tech.Requires)
            if (NextAscendTech(sim, r) is { } t) return t;
        return tech;
    }

    /// <summary>True once it goes for a great work of its own (Normal and Hard, from its time on, on a map with deep caves).</summary>
    private bool Ascending(Simulation sim, Building hall) =>
        Skilled && hall.Active && sim.Tick >= (AscendFrom >= 0 ? AscendFrom : Hard ? HardAscendTicks : AscendTicks) && sim.Map.Deeps.Count > 0;

    /// <summary>
    /// Its research for its great work, before anything else it researches: the final tech, and what it needs first
    /// (saving up for it while its town is calm). True if it researches or saves up for one now: nothing else is researched.
    /// </summary>
    private bool AscendResearch(Simulation sim, Building hall, bool calm, Action<Command> issue)
    {
        if (!Ascending(sim, hall) || GreatWorkDef(sim) is not { Requires.Count: > 0 } def) return false;
        var econ = sim.Economy;
        var final = def.Requires[0];
        if (econ.Researching(Player) == null && NextAscendTech(sim, final) is { } next)
        {
            var r = econ.CanResearch(Player, next);
            if (r == ResearchResult.Ok && Affordable(sim, next.Cost))
            {
                issue(new ResearchCommand(Player, next.Id));
                Spend(next.Cost);
                Note(sim, next == final ? $"researches {next.Name}, for its great work" : $"researches {next.Name}, on the way to its great work");
                return true;
            }
            if (r is ResearchResult.Ok or ResearchResult.CannotAfford)
            {
                if (calm) Save(next.Cost);
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Once its hall is dug out and the great work not laid yet, its cost is kept back from the start of each look at
    /// the economy, so that what comes before <see cref="Ascend"/> does not spend it.
    /// </summary>
    private void KeepForHall(Simulation sim)
    {
        if (_hall is not { Dug: true } || GreatWorkDef(sim) is not { } def) return;
        foreach (var b in sim.Buildings.All)
            if (b.Owner == Player && b.Def.Kind == BuildingKind.GreatWork) return;
        Save(def.Cost);
    }

    /// <summary>Normal and Hard: its own great work (see the top of this file). Called with the economy, before its market.</summary>
    private void Ascend(Simulation sim, Building hall, bool calm, Action<Command> issue)
    {
        var u = sim.Units;
        _hallDiggers.RemoveAll(id => !u.Exists(id));
        if (!Ascending(sim, hall) || GreatWorkDef(sim) is not { Requires.Count: > 0 } def) return;
        var final = def.Requires[0];
        var econ = sim.Economy;

        bool committed = econ.HasTech(Player, final) || econ.Researching(Player) == final;
        if (!committed) return;

        Building? work = null;
        foreach (var b in sim.Buildings.All)
            if (b.Owner == Player && b.Def.Kind == BuildingKind.GreatWork) work = b;
        if (work != null && work.Active)
        {
            // It stands: the diggers go back to their usual work.
            ReleaseHallWorkers(sim, "its great work stands", issue);
            return;
        }

        if (_hall == null)
        {
            if (work != null || !calm) return;
            _hall = FindHall(sim, def, hall);
            if (_hall == null) return;
            Note(sim, $"picks a hall for its great work in the deep caves at {_hall.X},{_hall.Floor},{_hall.Z}");
        }
        var h = _hall;
        CutStoneFor(sim, hall, def, work == null, issue);

        // Diggers, topped up as they fall.
        if (_hallDiggers.Count < HallDiggers)
        {
            var more = SpareWorkers(sim, HallDiggers - _hallDiggers.Count);
            if (more.Count > 0)
            {
                issue(new AutomateCommand(Player, more.ToArray(), false));
                _hallDiggers.AddRange(more);
                // Digging: they join the dig. Otherwise they are given work below.
                if (!h.Dug && h.DugFrom > 0) issue(DigHallCommand(def, h, more));
            }
        }
        if (_hallDiggers.Count == 0) return;

        if (work != null)
        {
            // The site: its diggers build it.
            _scratch.Clear();
            foreach (int id in _hallDiggers)
                if (u.IndexOf(id) is var i and >= 0 && !(u.Job[i] == UnitJob.Build && u.JobTarget[i] == work.Id)) _scratch.Add(id);
            if (_scratch.Count > 0) issue(new WorkCommand(Player, _scratch.ToArray(), work.Id));
            return;
        }

        if (!h.Dug)
        {
            if (HallStore(sim, def, h, issue)) return;
            DigHall(sim, def, h, issue);
            return;
        }

        // Dug out: lay the great work out once it has the tech and the goods; meanwhile dig crystal and gold nearby.
        // Its cost was kept back first thing (KeepForHall), ahead of anything else it saves for: the stock is enough.
        var stock = econ.Stockpile(Player);
        bool lay = econ.HasTech(Player, final);
        foreach (var g in def.Cost) lay &= stock[(int)g.Good] >= g.Amount;
        if (lay)
        {
            issue(new BuildCommand(Player, _hallDiggers.ToArray(), def.Id, h.X, h.Z, h.Floor));
            Spend(def.Cost);
            GreatWorksLaid++;
            Note(sim, $"lays out its {def.Name} in the deep caves at {h.X},{h.Floor},{h.Z}");
            return;
        }
        GatherForHall(sim, def, h, issue); // its cost already kept back (KeepForHall)
    }

    /// <summary>
    /// Digging the hall out: the dig area is marked once, and again if its diggers have stopped (every block they could
    /// get to is gone) while the hall is not clear yet; after two, or <see cref="DigGiveUpTicks"/>, the chamber is given up.
    /// </summary>
    private void DigHall(Simulation sim, BuildingDef def, Hall h, Action<Command> issue)
    {
        var econ = sim.Economy;
        var fit = econ.CanPlace(Player, def, h.X, h.Z, out int y, checkPlayer: false, level: h.Floor);
        if (fit == PlaceResult.Ok && y == h.Floor)
        {
            h.Dug = true;
            Note(sim, $"has its hall dug out at {h.X},{h.Floor},{h.Z}");
            return;
        }
        var u = sim.Units;
        bool digging = false;
        foreach (int id in _hallDiggers)
            if (u.IndexOf(id) is var i and >= 0 && u.Job[i] == UnitJob.Dig) digging = true;
        if (digging || h.LastDig > 0 && sim.Tick - h.LastDig < HallSettleTicks) return;
        if (h.Digs >= 2 || (h.DugFrom > 0 && sim.Tick - h.DugFrom > DigGiveUpTicks))
        {
            Note(sim, $"gives up on the hall at {h.X},{h.Floor},{h.Z}: it cannot be dug clear ({fit} at level {y})");
            _badChambers.Add(h.Chamber);
            _hall = null;
            ReleaseHallWorkers(sim, "its hall is given up", issue);
            return;
        }
        if (h.DugFrom == 0) h.DugFrom = sim.Tick;
        h.LastDig = sim.Tick;
        h.Digs++;
        issue(DigHallCommand(def, h, _hallDiggers));
        Note(sim, $"sends {_hallDiggers.Count} workers to dig out a hall for its great work at {h.X},{h.Floor},{h.Z}");
    }

    /// <summary>
    /// The dig area for the hall: the great work's ground and a column round it, so that its builders have level floor to
    /// stand on beside it whichever side they come to; and on the far side a row more, with a column more on each end
    /// so that the dig area is longer that way, for the stair it leaves along its first row (see <see cref="DigArea"/>).
    /// </summary>
    private DigAreaCommand DigHallCommand(BuildingDef def, Hall h, List<int> diggers) =>
        new(Player, diggers.ToArray(), h.X - 2, h.Z - 2, h.X + def.SizeX + 1, h.Z + def.SizeZ, h.Floor, h.Top);

    /// <summary>
    /// Before the hall is dug: a storehouse in the chamber near it (nearest the hall's middle, within
    /// <see cref="HallStoreReach"/>, clear of the dig), which its diggers put up first, so that what they dig and the crystal
    /// and gold they find go into storage there rather than up to the town. True while they are putting it up. With no
    /// room for one, or nothing to pay for it, they dig without.
    /// </summary>
    private bool HallStore(Simulation sim, BuildingDef def, Hall h, Action<Command> issue)
    {
        if (h.Store < 0) return false;
        var store = h.Store > 0 ? sim.Buildings.Get(h.Store) : null;
        if (store != null && store.Owner == Player)
        {
            if (store.Active) return false;
            _scratch.Clear();
            var u = sim.Units;
            foreach (int id in _hallDiggers)
                if (u.IndexOf(id) is var i and >= 0 && !(u.Job[i] == UnitJob.Build && u.JobTarget[i] == store.Id)) _scratch.Add(id);
            if (_scratch.Count > 0) issue(new WorkCommand(Player, _scratch.ToArray(), store.Id));
            return true;
        }
        if (h.Store > 0)
        {
            h.Store = -1; // it went (or was never laid out): dig without
            return false;
        }
        // Laid out last look: find it.
        int mx = h.X + def.SizeX / 2, mz = h.Z + def.SizeZ / 2;
        foreach (var b in sim.Buildings.All)
            if (b.Owner == Player && b.Def.Kind == BuildingKind.Storehouse && Math.Abs(b.Y - h.Floor) <= 3
                && Dist2(b.X + b.Def.SizeX / 2, b.Z + b.Def.SizeZ / 2, mx, mz) <= (long)HallStoreReach * HallStoreReach)
            {
                h.Store = b.Id;
                return !b.Active;
            }
        var def2 = FirstBuilding(sim, BuildingKind.Storehouse);
        if (def2 == null || !Affordable(sim, def2.Cost))
        {
            h.Store = -1;
            return false;
        }
        var econ = sim.Economy;
        int bx = 0, bz = 0;
        long best = long.MaxValue;
        for (int z = mz - HallStoreReach; z <= mz + HallStoreReach; z++)
        for (int x = mx - HallStoreReach; x <= mx + HallStoreReach; x++)
        {
            // Clear of the dig and a column round it.
            if (x <= h.X + def.SizeX + 2 && x + def2.SizeX - 1 >= h.X - 3 && z <= h.Z + def.SizeZ + 1 && z + def2.SizeZ - 1 >= h.Z - 3) continue;
            long d = Dist2(x + def2.SizeX / 2, z + def2.SizeZ / 2, mx, mz);
            if (d >= best || econ.CanPlace(Player, def2, x, z, out int y, level: h.Floor) != PlaceResult.Ok || Math.Abs(y - h.Floor) > 2) continue;
            (best, bx, bz) = (d, x, z);
        }
        if (best == long.MaxValue)
        {
            h.Store = -1;
            return false;
        }
        issue(new BuildCommand(Player, _hallDiggers.ToArray(), def2.Id, bx, bz, h.Floor));
        Spend(def2.Cost);
        Note(sim, $"puts up a storehouse by its hall in the deep caves at {bx},{h.Floor},{bz}");
        return true;
    }

    /// <summary>
    /// While it is short of the great work's crystal (then gold), its idle diggers dig the nearest seam round the hall
    /// they can get at, one they have not been sent to before.
    /// </summary>
    private void GatherForHall(Simulation sim, BuildingDef def, Hall h, Action<Command> issue)
    {
        if (sim.Tick - h.GatheredAt < HallSettleTicks) return;
        var u = sim.Units;
        _scratch.Clear();
        foreach (int id in _hallDiggers)
            if (u.IndexOf(id) is var i and >= 0 && u.Job[i] == UnitJob.None && u.Order[i] == UnitOrder.Idle) _scratch.Add(id);
        if (_scratch.Count == 0) return;
        var stock = sim.Economy.Stockpile(Player);
        foreach (var (good, block) in new[] { (Good.Crystal, BlockType.Crystal), (Good.Gold, BlockType.GoldOre) })
        {
            if (stock[(int)good] >= Price(def.Cost, good)) continue;
            if (NearestSeam(sim, h, block) is not var (x, y, z)) continue;
            issue(new GatherCommand(Player, _scratch.ToArray(), x, y, z));
            _seamsTried.Add((x, y, z));
            h.GatheredAt = sim.Tick;
            Note(sim, $"sends its hall diggers for {good.ToString().ToLowerInvariant()} at {x},{y},{z}");
            return;
        }
    }

    /// <summary>
    /// The block of the kind nearest the hall's middle, within <see cref="MaterialReach"/>, open to the air on a side or
    /// above, low enough to reach from the floor round it, and not one its diggers were sent to before.
    /// </summary>
    private (int X, int Y, int Z)? NearestSeam(Simulation sim, Hall h, BlockType kind)
    {
        var w = sim.World;
        int mx = h.X + 3, mz = h.Z + 3;
        (int, int, int)? best = null;
        long bestD = long.MaxValue;
        for (int y = Math.Max(1, h.Floor - 2); y <= Math.Min(w.SizeY - 2, h.Floor + 2); y++)
        for (int z = Math.Max(1, mz - MaterialReach); z <= Math.Min(w.SizeZ - 2, mz + MaterialReach); z++)
        for (int x = Math.Max(1, mx - MaterialReach); x <= Math.Min(w.SizeX - 2, mx + MaterialReach); x++)
        {
            if (w.Get(x, y, z) != kind || _seamsTried.Contains((x, y, z))) continue;
            if (w.Get(x + 1, y, z) != BlockType.Air && w.Get(x - 1, y, z) != BlockType.Air && w.Get(x, y, z + 1) != BlockType.Air
                && w.Get(x, y, z - 1) != BlockType.Air && w.Get(x, y + 1, z) != BlockType.Air) continue;
            long d = Dist2(x, z, mx, mz) + (long)(y - h.Floor) * (y - h.Floor);
            if (d < bestD) (bestD, best) = (d, (x, y, z));
        }
        return best;
    }

    /// <summary>
    /// A mason's yard if it has none, and a worker of its own cutting stone there while it has less cut stone than the
    /// great work takes and the great work is not laid out yet (none while Hard's stone towers keep one there).
    /// </summary>
    private void CutStoneFor(Simulation sim, Building hall, BuildingDef def, bool wanted, Action<Command> issue)
    {
        var u = sim.Units;
        int need = Price(def.Cost, Good.CutStone);
        if (need == 0) return;
        var mason = Making(sim, Good.CutStone);
        if (mason == null) return;
        Building? yard = null;
        bool any = false;
        foreach (var b in sim.Buildings.All)
            if (b.Owner == Player && b.Def.Kind == BuildingKind.Workshop && b.Def.Makes == Good.CutStone)
            {
                any = true;
                if (b.Active) yard ??= b;
            }
        if (!any && wanted)
        {
            if (Affordable(sim, mason.Cost)) Note(sim, $"lays out a {mason.Name.ToLowerInvariant()} for its great work's cut stone");
            if (Hard) Want(sim, mason, hall, HardTownRadius, true, issue);
            else if (Affordable(sim, mason.Cost)) PlaceNear(sim, mason, Middle(hall), Automation.AutomationSystem.PlanRadius, issue);
            else Save(mason.Cost);
            return;
        }
        if (_hallCutter != 0 && sim.Tick - _cutterAt >= HallSettleTicks && (u.IndexOf(_hallCutter) is var c && (c < 0 || yard == null || u.JobTarget[c] != yard.Id)))
            _hallCutter = 0;
        bool want = wanted && yard != null && _stonecutter == 0 && sim.Economy.Stock(Player, Good.CutStone) < need;
        if (want && _hallCutter == 0 && sim.Tick - _cutterAt >= HallSettleTicks)
        {
            _cutterAt = sim.Tick;
            // A worker already at the yard (an automatic one, there for now) is kept on there.
            for (int k = 0; k < u.Count; k++)
                if (u.Owner[k] == Player && u.JobTarget[k] == yard!.Id && sim.Content.Units[u.Def[k]].Role == UnitRole.Worker && u.Job[k] != UnitJob.Build)
                {
                    _hallCutter = u.Id[k];
                    issue(new AutomateCommand(Player, new[] { _hallCutter }, false));
                    Note(sim, "keeps a worker cutting stone for its great work");
                    return;
                }
            var more = SpareWorkers(sim, 1);
            if (more.Count == 0) return;
            issue(new AutomateCommand(Player, more.ToArray(), false));
            issue(new WorkCommand(Player, more.ToArray(), yard!.Id));
            _hallCutter = more[0];
            Note(sim, "sets a worker to cutting stone for its great work");
        }
        else if (!want && _hallCutter != 0)
        {
            Free(new[] { _hallCutter }, issue);
            _hallCutter = 0;
        }
    }

    /// <summary>Its hall diggers and stone cutter go back to being automatic.</summary>
    private void ReleaseHallWorkers(Simulation sim, string why, Action<Command> issue)
    {
        if (_hallCutter != 0) _hallDiggers.Add(_hallCutter);
        _hallCutter = 0;
        if (_hallDiggers.Count == 0) return;
        Free(_hallDiggers.ToArray(), issue);
        Note(sim, $"lets its hall workers go: {why}");
        _hallDiggers.Clear();
    }

    /// <summary>The hall for its great work: see the top of this file. Null if no chamber in reach has one.</summary>
    private Hall? FindHall(Simulation sim, BuildingDef def, Building town)
    {
        var map = sim.Map;
        var (hx, hz) = Middle(town);
        int clear = Math.Max(def.Shaped(sim.Economy.LookOf(Player)).Height, Walk.Clearance);
        if (clear - 1 > DigArea.MaxDepth) return null;
        int lower = RegionGenerator.DeepLayers(sim.World.SizeY) / 2;
        var order = new List<(long D, int K)>();
        for (int k = 0; k < map.Deeps.Count; k++)
        {
            var (cx, cy, cz) = map.Deeps[k];
            long d = Dist2(hx, hz, cx, cz);
            if (_badChambers.Contains(k) || cy < lower || d > (long)AscendReach * AscendReach || !ChamberOpen(sim, cx, cy, cz)) continue;
            order.Add((d, k));
        }
        order.Sort();
        foreach (var (_, k) in order)
        {
            var found = HallIn(sim, def, clear, k);
            if (found != null) return found;
            _badChambers.Add(k);
        }
        return null;
    }

    /// <summary>
    /// A chamber it would dig its hall in: seen, no lair it has not cleared and no city-state's town within
    /// <see cref="NestRoom"/>, and away from the heart and the corrupted ground.
    /// </summary>
    private bool ChamberOpen(Simulation sim, int cx, int cy, int cz)
    {
        if (sim.Vision.At(Player, cx, cz) == Sight.Unseen) return false;
        long room = (long)NestRoom * NestRoom;
        foreach (var lair in sim.Monsters.Lairs)
            if (!lair.Cleared && Math.Abs(lair.Y - cy) <= DigArea.MaxDepth && Dist2(cx, cz, lair.X, lair.Z) <= room) return false;
        foreach (var town in sim.Cities.Towns)
            if (Math.Abs(town.Y - cy) <= DigArea.MaxDepth && Dist2(cx, cz, town.X, town.Z) <= room) return false;
        int r = HallSearch + 4;
        return !KeepsOff(sim, cx - r, cz - r, cx + r, cz + r) && !NearHeart(sim, cx - r, cz - r, cx + r, cz + r, cy - HallDrop);
    }

    /// <summary>The floor in the chamber that takes the fewest blocks dug (ties to the one nearest its middle), or null.</summary>
    private Hall? HallIn(Simulation sim, BuildingDef def, int clear, int chamber)
    {
        var (cx, cy, cz) = sim.Map.Deeps[chamber];
        var econ = sim.Economy;
        Hall? best = null;
        int bestCost = int.MaxValue;
        long bestD = long.MaxValue;
        int most = def.SizeX * def.SizeZ * clear * 2 / 3; // mostly open cave, not a room cut out of the rock
        for (int f = cy; f >= Math.Max(2, cy - HallDrop); f--)
        {
            if (!econ.DeepGround(f) || f + clear >= sim.World.SizeY - 1) continue;
            for (int z = cz - HallSearch - def.SizeZ / 2; z <= cz + HallSearch - def.SizeZ / 2; z += 2)
            for (int x = cx - HallSearch - def.SizeX / 2; x <= cx + HallSearch - def.SizeX / 2; x += 2)
            {
                int cost = HallCost(sim.World, x, z, def.SizeX, def.SizeZ, f, clear);
                if (cost < 0 || cost > most) continue;
                long d = Dist2(x + def.SizeX / 2, z + def.SizeZ / 2, cx, cz);
                if (cost > bestCost || cost == bestCost && d >= bestD) continue;
                (bestCost, bestD) = (cost, d);
                best = new Hall { Chamber = chamber, X = x, Z = z, Floor = f, Top = f + Walk.Clearance };
            }
        }
        return best;
    }

    /// <summary>
    /// Blocks to dig for a great work with its corner at (x, z) to stand at level <paramref name="f"/> with
    /// <paramref name="clear"/> levels open over it, or -1 if it cannot be dug clear there: every column of it and of the
    /// ring round it needs ground to stand on at f - 1 and nothing but natural ground, rock, ore and trees or mushrooms from
    /// f up (in the ring, as high as a unit); over the great work, nothing but open cave (or a mushroom's stem and cap,
    /// felled by its foot) higher than diggers on the floor reach (<see cref="Walk.Clearance"/> over it); and no water
    /// or lava may lie within three columns.
    /// </summary>
    private static int HallCost(VoxelWorld w, int x, int z, int sx, int sz, int f, int clear)
    {
        if (x - 4 < 1 || z - 4 < 1 || x + sx + 3 > w.SizeX - 2 || z + sz + 3 > w.SizeZ - 2) return -1;
        int cost = 0;
        for (int cz = z - 1; cz <= z + sz; cz++)
        for (int cx = x - 1; cx <= x + sx; cx++)
        {
            var under = w.Get(cx, f - 1, cz);
            if (!BlockInfo.CanStandOn(under) || BlockInfo.IsBuilt(under)) return -1;
            // The ring round it only needs room for its builders to stand.
            bool ring = cx < x || cx >= x + sx || cz < z || cz >= z + sz;
            for (int y = f; y < f + (ring ? Walk.Clearance : clear); y++)
            {
                var b = w.Get(cx, y, cz);
                if (b == BlockType.Air || BlockInfo.IsLeaves(b)) continue;
                if (!Harvest.CanGather(b) || BlockInfo.IsBuilt(w.Get(cx, y + 1, cz))) return -1;
                if (BlockInfo.IsTrunk(b))
                {
                    // A trunk (a giant mushroom's stem) is felled by its foot, which must be in reach.
                    int foot = y;
                    while (foot > f - 1 && BlockInfo.IsTrunk(w.Get(cx, foot - 1, cz))) foot--;
                    if (foot < f || foot > f + Walk.Clearance) return -1;
                    if (foot == y) cost++;
                    continue;
                }
                // Diggers standing on the floor reach no higher than this: over it, it must be open.
                if (y > f + Walk.Clearance) return -1;
                cost++;
            }
        }
        for (int cz = z - 3; cz < z + sz + 3; cz++)
        for (int cx = x - 3; cx < x + sx + 3; cx++)
        {
            if (cx >= x && cx < x + sx && cz >= z && cz < z + sz) continue;
            for (int y = f - 1; y < f + clear; y++)
                if (w.Get(cx, y, cz) is BlockType.Water or BlockType.Lava) return -1;
        }
        return cost;
    }

    /// <summary>
    /// The guard at its hall (see the top of this file), taken out of <paramref name="home"/>: from the moment the hall is
    /// dug until its great work is gone.
    /// </summary>
    private void HallGuardStep(Simulation sim, Building hall, List<int> home, int guardPercent, Action<Command> issue)
    {
        var u = sim.Units;
        _hallGuard.RemoveAll(id => !u.Exists(id));
        (int X, int Y, int Z)? at = null;
        foreach (var b in sim.Buildings.All)
            if (b.Owner == Player && b.Def.Kind == BuildingKind.GreatWork && !b.Planned) at = (b.X + b.Def.SizeX / 2, b.Y, b.Z - 1);
        // In the dug ring before its front, not on the work itself: a spot inside it is no place to stand once it is up.
        if (at == null && _hall is { Dug: true } h) at = (h.X + 3, h.Floor, h.Z - 1);
        if (at is not var (gx, gy, gz))
        {
            if (_hallGuard.Count > 0)
            {
                var (rx, rz) = RallyAt(sim, hall, null);
                issue(new MoveCommand(Player, _hallGuard.ToArray(), rx, rz));
                Note(sim, "its hall's guard comes home");
                _hallGuard.Clear();
            }
            return;
        }
        home.RemoveAll(_hallGuard.Contains);
        int want = Hard ? HardHallGuard : HallGuard;
        var (hx, hz) = Middle(hall);
        if (_hallGuard.Count < want && NearestEnemy(sim, hx, hz, 2 * DefendRadius, soldiersOnly: true) < 0)
        {
            var ready = new List<int>(home);
            ready.RemoveAll(_mending.Contains);
            ready.RemoveAll(id => id == _scout || id == _explorer || Hurt(sim, u.IndexOf(id), HealedPercent));
            int guard = Math.Max(LeastGuard, home.Count * guardPercent / 100);
            int n = Math.Min(want - _hallGuard.Count, ready.Count - guard);
            if (n > 0)
            {
                SortNearest(sim, ready, gx, gz);
                var sent = ready.GetRange(0, n);
                _hallGuard.AddRange(sent);
                home.RemoveAll(sent.Contains);
                issue(new AttackMoveCommand(Player, sent.ToArray(), gx, gz, gy));
                Note(sim, $"sends {n} to guard its hall in the deep caves");
            }
        }
        // Any that wandered off are sent back.
        if (sim.Tick % (5 * ArmyTicks) >= ArmyTicks) return;
        _scratch.Clear();
        foreach (int id in Unordered(sim, _hallGuard, gx, gz))
            if (u.IndexOf(id) is var i and >= 0 && Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), gx, gz) > 8 * 8) _scratch.Add(id);
        if (_scratch.Count > 0) issue(new AttackMoveCommand(Player, _scratch.ToArray(), gx, gz, gy));
    }
}
