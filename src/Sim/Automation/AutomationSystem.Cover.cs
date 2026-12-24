using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Automation;

/// <summary>
/// Take cover (<see cref="TakeCoverCommand"/>, issue #439): a player's automatic workers keep out of harm's way. Once
/// a second (at the same turn as its look for work) an automatic worker of theirs that the player is not holding, that
/// is not aboard a ship, not running away and not called to arms by a bell, looks for danger: an enemy fighter the
/// player can see within <see cref="DangerRadius"/> columns and <see cref="DangerHeight"/> levels of it (see
/// <see cref="IsDanger"/>). Finding one, it drops its job (keeping what it carries) and walks to the nearest finished
/// storage building of theirs (a town hall, a storehouse) with no danger within <see cref="DangerRadius"/> columns of
/// it, and waits there: it is <em>taking cover</em>. Once no danger has been near it, nor near the place it ran from,
/// for <see cref="AllClearTicks"/>, it goes back to work on its own; after <see cref="MaxCoverTicks"/> it goes back once
/// none has been near it alone, and keeps away from the place it ran from for a while. If its shelter comes under attack it moves on to
/// the next safe one (at most once every <see cref="ReshelterTicks"/>); with nowhere safe to go it stays and does as
/// it would have done anyway. Any order of the player's to it ends its cover, and a worker the player sends to work
/// keeps at that work whatever danger comes, until it is done and looks for work of its own again.
///
/// While take cover is on, automation also sends no worker into danger: no site, farm, smelter, storehouse or quarry
/// with a danger within <see cref="DangerRadius"/> columns of it, and nothing to gather within that of one.
///
/// Who is taking cover, and since when, is automation's own bookkeeping like the rest of it: it only decides which
/// commands are given. Whether a player has take cover on is part of the state (it is on from the start).
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>Columns an enemy fighter must be within (either way) of a worker or a place for it to be in danger.</summary>
    public const int DangerRadius = 10;
    /// <summary>Levels up or down an enemy may be and still count (one deep in a cave below does not).</summary>
    public const int DangerHeight = 6;
    /// <summary>Ticks without a danger near a worker taking cover (and near where it ran from) before it goes back to work.</summary>
    public const int AllClearTicks = 10 * Tps;
    /// <summary>
    /// Longest a worker waits under cover for the place it ran from to be clear (a den whose beasts went home there,
    /// say): after this it goes back to work once no danger is near it, keeping away from that place for
    /// <see cref="AvoidTicks"/>.
    /// </summary>
    public const int MaxCoverTicks = 60 * Tps;
    /// <summary>Least ticks between a worker's moves from one shelter to another.</summary>
    public const int ReshelterTicks = 3 * Tps;

    /// <summary>A worker taking cover: where it ran from, the shelter it ran to, and when danger was last near.</summary>
    private sealed class Cover
    {
        public int FromX, FromZ, Shelter;
        public long Since, Moved, LastDanger, LastNear;
    }

    // By worker id.
    private readonly Dictionary<int, Cover> _cover = new();
    // Each player's dangers (enemy fighters they see: column and level) as of _dangerTick; null until looked at.
    private readonly List<List<(int X, int Y, int Z)>?> _dangers = new();
    private long _dangerTick = -1;
    // Set while automation itself sends a worker to cover, so the command does not end that cover.
    private bool _sheltering;
    // Set while automation gives any command, so an order of the player's can be told apart from its own.
    private bool _issuing;
    // Workers (by id) the player sent to work: they stay at it whatever danger comes, until it is done.
    private readonly HashSet<int> _braving = new();

    /// <summary>True if the player's automatic workers take cover (see <see cref="TakeCoverCommand"/>; on from the start).</summary>
    public bool TakesCover(int player) => Economy.HasPlayer(player) && Economy.Player(player).TakeCover;

    /// <summary>True if the worker (by id) is taking cover now; its shelter's id is in <paramref name="shelter"/>.</summary>
    public bool TakingCover(int id, out int shelter)
    {
        shelter = _cover.TryGetValue(id, out var c) ? c.Shelter : 0;
        return shelter != 0;
    }

    /// <summary>Turns take cover on or off for the player; off sends every worker of theirs taking cover back to work.</summary>
    internal void Apply(TakeCoverCommand c)
    {
        if (!Economy.HasPlayer(c.PlayerId)) return;
        Economy.Player(c.PlayerId).TakeCover = c.On;
        if (c.On || !Enabled) return;
        var u = U;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == c.PlayerId && _cover.ContainsKey(u.Id[i])) EndCover(i);
    }

    /// <summary>
    /// True if unit t is a danger to the player's workers: an enemy of theirs (no truce) that is up, not aboard a ship and
    /// not beaten, that can fight (it deals damage and is no worker, caravan, cart or wild game), and is not a neutral
    /// city-state's guard, who leaves workers alone. A wild monster counts only while it is going after something (a
    /// pack at home by its den is left be, or nobody would work near a den). Whether the player sees it is apart.
    /// </summary>
    private bool IsDanger(int player, int t)
    {
        var u = U;
        if (u.Hp[t] <= 0 || u.Aboard[t] != 0 || u.Subdued[t] || u.Owner[t] == player || !_sim.Truces.Hostile(player, u.Owner[t])) return false;
        if (u.Owner[t] == Simulation.WildPlayer && (u.Town[t] != 0 || u.Target[t] == 0 && u.TargetBuilding[t] == 0))
            return false; // a neutral city-state's guard, or a beast going after nothing
        var def = _sim.Content.Units[u.Def[t]];
        return def.Damage > 0 && !def.IsGame && def.Role is not (UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler);
    }

    /// <summary>The player's dangers this tick (see <see cref="IsDanger"/>) that they see, found once a tick when first asked.</summary>
    private List<(int X, int Y, int Z)> Dangers(int player)
    {
        long tick = _sim.Tick;
        if (_dangerTick != tick)
        {
            _dangerTick = tick;
            foreach (var list in _dangers) list?.Clear();
            for (int k = 0; k < _dangers.Count; k++) _dangers[k] = null;
        }
        while (_dangers.Count <= player) _dangers.Add(null);
        if (_dangers[player] is { } known) return known;
        var found = new List<(int X, int Y, int Z)>();
        var u = U;
        foreach (int t in Fighters())
            if (IsDanger(player, t) && _sim.Vision.SeesUnit(player, t))
                found.Add((u.X[t].FloorToInt(), u.Y[t], u.Z[t].FloorToInt()));
        _dangers[player] = found;
        return found;
    }

    // The units this tick that may be a danger to someone (see IsDanger, but for whose), in index order.
    private readonly List<int> _fighters = new();
    private long _fightersTick = -1;

    private List<int> Fighters()
    {
        if (_fightersTick == _sim.Tick) return _fighters;
        _fightersTick = _sim.Tick;
        _fighters.Clear();
        var u = U;
        for (int t = 0; t < u.Count; t++)
        {
            if (u.Hp[t] <= 0 || u.Aboard[t] != 0 || u.Subdued[t] || u.Guise[t] != 0) continue; // a skinchanger in disguise looks like nobody's danger
            var def = _sim.Content.Units[u.Def[t]];
            if (def.Damage > 0 && !def.IsGame && def.Role is not (UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler)) _fighters.Add(t);
        }
        return _fighters;
    }

    // Each player's dangers by cell of DangerCell by DangerCell columns, as of _dangerGridBuilt: the indices into
    // Dangers(player) of those in each cell. Only looked up, never iterated, so its order is no matter.
    private const int DangerShift = 4;
    private readonly List<Dictionary<long, List<int>>> _dangerGrid = new();
    private readonly List<long> _dangerGridBuilt = new(); // the tick each player's grid was filed for
    private readonly Stack<List<int>> _dangerCellPool = new();

    private Dictionary<long, List<int>> DangerGrid(int player)
    {
        long tick = _sim.Tick;
        while (_dangerGrid.Count <= player)
        {
            _dangerGrid.Add(new Dictionary<long, List<int>>());
            _dangerGridBuilt.Add(-1);
        }
        var grid = _dangerGrid[player];
        if (_dangerGridBuilt[player] == tick) return grid;
        _dangerGridBuilt[player] = tick;
        // The grid and its cells' lists are kept from tick to tick and filled again: only looked up, never walked.
        foreach (var cell in grid.Values)
        {
            cell.Clear();
            _dangerCellPool.Push(cell);
        }
        grid.Clear();
        var list = Dangers(player);
        for (int k = 0; k < list.Count; k++)
        {
            long cell = CellKey(list[k].X >> DangerShift, list[k].Z >> DangerShift);
            if (!grid.TryGetValue(cell, out var inCell))
                grid[cell] = inCell = _dangerCellPool.Count > 0 ? _dangerCellPool.Pop() : new List<int>();
            inCell.Add(k);
        }
        return grid;
    }

    private static long CellKey(int cx, int cz) => ((long)cz << 32) ^ (uint)cx;

    /// <summary>
    /// True if any of the player's dangers in the cells over columns x0..x1, z0..z1 passes <paramref name="near"/>
    /// (all of those near enough are in them).
    /// </summary>
    private bool AnyDanger<T>(int player, int x0, int x1, int z0, int z1, T near) where T : struct, INear
    {
        var list = Dangers(player);
        if (list.Count == 0) return false;
        if (list.Count <= 8)
        {
            foreach (var d in list) if (near.Near(d)) return true;
            return false;
        }
        var grid = DangerGrid(player);
        for (int cz = z0 >> DangerShift; cz <= z1 >> DangerShift; cz++)
        for (int cx = x0 >> DangerShift; cx <= x1 >> DangerShift; cx++)
        {
            if (!grid.TryGetValue(CellKey(cx, cz), out var inCell)) continue;
            foreach (int k in inCell) if (near.Near(list[k])) return true;
        }
        return false;
    }

    private interface INear { bool Near((int X, int Y, int Z) d); }

    private readonly record struct NearSpot(int X, int Y, int Z) : INear
    {
        public bool Near((int X, int Y, int Z) d) => Math.Abs(d.X - X) <= DangerRadius && Math.Abs(d.Z - Z) <= DangerRadius && Math.Abs(d.Y - Y) <= DangerHeight;
    }

    private readonly record struct NearBuilding(Building B) : INear
    {
        public bool Near((int X, int Y, int Z) d) =>
            B.ColumnDistance(d.X, d.Z) <= DangerRadius && d.Y >= B.Y - DangerHeight && d.Y <= B.Y + B.Def.Height + DangerHeight;
    }

    /// <summary>True if a danger the player sees is within <see cref="DangerRadius"/> columns and <see cref="DangerHeight"/> levels of (x, y, z).</summary>
    private bool DangerNear(int player, int x, int y, int z) =>
        AnyDanger(player, x - DangerRadius, x + DangerRadius, z - DangerRadius, z + DangerRadius,
            new NearSpot(x, y, z));

    /// <summary>True if a danger the player sees is within <see cref="DangerRadius"/> columns of building b (any level).</summary>
    private bool DangerNear(int player, Building b) =>
        AnyDanger(player, b.X - DangerRadius, b.MaxX + DangerRadius, b.Z - DangerRadius, b.MaxZ + DangerRadius,
            new NearBuilding(b));

    /// <summary>True if work at building b is in danger for the player's automatic workers (take cover on and a danger near it).</summary>
    private bool Unsafe(int player, Building b) => Economy.Player(player).TakeCover && DangerNear(player, b);

    /// <summary>True if gathering at (x, y, z) is in danger for the player's automatic workers.</summary>
    private bool Unsafe(int player, int x, int y, int z) => Economy.Player(player).TakeCover && DangerNear(player, x, y, z);

    /// <summary>
    /// Worker i's turn to look for danger (once a second): send it to cover, move it on from a shelter under attack, or
    /// send it back to work once all is clear. True if it is taking cover (and so looks for no work this turn).
    /// </summary>
    private bool StepCover(int i, long tick)
    {
        var u = U;
        int id = u.Id[i], owner = u.Owner[i];
        bool covering = _cover.TryGetValue(id, out var cover);
        // Called to arms or routing, it takes no orders now: its cover waits, to end once it is itself again.
        if (covering && (u.Called[i] > 0 || u.Rout[i] != 0)) return true;
        if (!Economy.HasPlayer(owner) || !Economy.Player(owner).TakeCover || !IsWorker(i) || u.Aboard[i] != 0
            || u.Called[i] > 0 || u.Rout[i] != 0 || u.Held[i] && !covering || _braving.Contains(id))
        {
            // Its cover ends, and so does the hold its run to shelter put on it.
            if (covering) StopCovering(i);
            return false;
        }
        int x = u.X[i].FloorToInt(), y = u.Y[i], z = u.Z[i].FloorToInt();
        bool near = DangerNear(owner, x, y, z);
        if (covering)
        {
            if (near) cover!.LastNear = tick;
            if (near || DangerNear(owner, cover!.FromX, y, cover.FromZ)) cover!.LastDanger = tick;
            var shelter = Buildings.Get(cover!.Shelter);
            bool lost = shelter == null || shelter.Owner != owner || !shelter.Active;
            bool clear = tick - cover.LastDanger >= AllClearTicks
                         || tick - cover.Since >= MaxCoverTicks && tick - cover.LastNear >= AllClearTicks;
            if (!lost && clear)
            {
                // Waited out, with danger still where it ran from: it keeps away from there for a while.
                if (tick - cover.LastDanger < AllClearTicks) KeepAway(id, cover.FromX, cover.FromZ, tick);
                EndCover(i);
                return false;
            }
            if ((lost || near && DangerNear(owner, shelter!)) && tick - cover.Moved >= ReshelterTicks)
            {
                if (Shelter(owner, x, z, lost ? 0 : shelter!.Id) is { } next) Send(i, next, cover);
                else if (lost) { EndCover(i); return false; }
            }
            return true;
        }
        if (!near) return false;
        var refuge = Shelter(owner, x, z, 0);
        if (refuge == null || refuge.ColumnDistance(x, z) <= 1) return false; // nowhere safe, or already there
        cover = new Cover { FromX = x, FromZ = z, Since = tick, LastDanger = tick, LastNear = tick };
        if (!Send(i, refuge, cover)) return false;
        _cover[id] = cover;
        return true;
    }

    /// <summary>Sends worker i to shelter b, noting it in its cover. False if there is nowhere to stand by b.</summary>
    private bool Send(int i, Building b, Cover cover)
    {
        if (!Economy.AccessSpot(b, out int sx, out int sz, out int sy)) return false;
        cover.Shelter = b.Id;
        cover.Moved = _sim.Tick;
        _sheltering = true;
        try { Issue(new MoveCommand(U.Owner[i], new[] { U.Id[i] }, sx, sz, sy)); }
        finally { _sheltering = false; }
        return true;
    }

    /// <summary>The worker (by id) keeps away from the ground round (x, z) for <see cref="AvoidTicks"/>, as after a failed job.</summary>
    private void KeepAway(int id, int x, int z, long tick)
    {
        if (!_misses.TryGetValue(id, out var m)) _misses[id] = m = new Misses();
        if (m.Areas.Count >= MaxAvoidedAreas) m.Areas.RemoveAt(0);
        m.Areas.Add((x, z, tick + AvoidTicks));
    }

    /// <summary>Worker i's cover is over: automation takes it over again at its next turn.</summary>
    private void EndCover(int i)
    {
        if (U.Order[i] == UnitOrder.Move) Issue(new StopCommand(U.Owner[i], new[] { U.Id[i] }));
        StopCovering(i);
    }

    /// <summary>Ends worker i's cover where it is, handing it back to automation (no longer held by its run to shelter).</summary>
    private void StopCovering(int i)
    {
        _cover.Remove(U.Id[i]);
        // Handed back to automation the way a player would, so a replay of the commands ends the same.
        Issue(new AutomateCommand(U.Owner[i], new[] { U.Id[i] }, true));
    }

    /// <summary>
    /// The player's finished storage building nearest to (x, z) with no danger near it (ties to the lower id), leaving out
    /// <paramref name="not"/> (a building id, or 0), or null if there is none.
    /// </summary>
    private Building? Shelter(int player, int x, int z, int not)
    {
        Building? best = null;
        long bestD = long.MaxValue;
        foreach (var b in Buildings.All)
        {
            if (b.Owner != player || !b.Active || !b.Def.Storage || b.Id == not) continue;
            long d = b.CentreDistance2(x, z);
            if (d > bestD || d == bestD && b.Id > best!.Id || DangerNear(player, b)) continue;
            best = b;
            bestD = d;
        }
        return best;
    }
}
