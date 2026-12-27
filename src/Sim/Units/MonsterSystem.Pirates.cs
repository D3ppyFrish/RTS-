using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>What a pirate cove's ship is doing (see <see cref="MonsterSystem"/>, "Pirates").</summary>
public enum CoveState : byte
{
    /// <summary>At its berth by the cove, waiting for the next raid.</summary>
    Docked,
    /// <summary>At its berth, the raiding party walking aboard.</summary>
    Boarding,
    /// <summary>Out after a player's boat, to sink it with its gun and take half its cargo.</summary>
    Hunting,
    /// <summary>Sailing for the water by a player's storage, to put the raiders ashore there.</summary>
    Landing,
    /// <summary>Lying off the shore while the raiders it landed rob the storage and walk back aboard.</summary>
    Ashore,
    /// <summary>Sailing home to its berth with whoever and whatever is aboard.</summary>
    Returning,
}

/// <summary>A pirate cove: a lair with <see cref="LairDef.Sea"/>, its berth on the water and the ship that lies there.</summary>
public sealed class Cove
{
    internal Cove(int lair, int berthX, int berthZ)
    {
        Lair = lair;
        BerthX = berthX;
        BerthZ = berthZ;
    }

    /// <summary>The lair (its id) whose pirates these are.</summary>
    public int Lair { get; }
    /// <summary>The water column the ship lies at by the cove, beside the shore so the pirates walk aboard there.</summary>
    public int BerthX { get; }
    public int BerthZ { get; }
    /// <summary>The cove's ship (a unit id), or 0 while it has none (sunk, and not yet built again, or handed over).</summary>
    public int Ship { get; internal set; }
    /// <summary>What the ship is doing.</summary>
    public CoveState State { get; internal set; }
    /// <summary>The tick the ship next sets out (while docked), or 0 while out.</summary>
    public long NextRaid { get; internal set; }
    /// <summary>The tick a lost ship is ready at the berth again, or 0.</summary>
    public long NextShip { get; internal set; }
    /// <summary>The tick the raid out gives up and the ship turns for home, or 0.</summary>
    public long RaidEnds { get; internal set; }
    /// <summary>The tick the boarding party stops waiting for whoever is not aboard yet.</summary>
    internal long BoardBy;
    /// <summary>
    /// The crew and the ship have come: a cove placed with the map is manned at its first step, so that the units
    /// spawned while a match is set up (a test-mode battle, say) keep the ids they would have without pirates.
    /// </summary>
    public bool Manned { get; internal set; }
    /// <summary>The boat (a unit id) the ship hunts now, or 0.</summary>
    public int TargetBoat { get; internal set; }
    /// <summary>The boat (a unit id) the ship has gone alongside to board, or 0: once its raiders take it, it is stripped and scuttled.</summary>
    public int Prize { get; internal set; }
    /// <summary>Prizes its raiders took by boarding, stripped and scuttled.</summary>
    public int PrizesTaken { get; internal set; }
    /// <summary>The storage building (an id) the raiders are landed at or go for now, or 0.</summary>
    public int TargetStore { get; internal set; }
    /// <summary>Raids the ship came home from.</summary>
    public int Raids { get; internal set; }
    /// <summary>The cove fell, and its ship went to whoever cleared it (or was lost): nothing more happens here.</summary>
    public bool Done { get; internal set; }
    // Seconds the ship has lain off the shore with the raiders still aboard, unable to land them.
    internal int Stuck;
    // The last boat (a unit id) the ship went alongside to board: it boards each boat once, and after that uses its gun.
    internal int Tried;
}

/// <summary>
/// Pirates (<see cref="LairDef.Sea"/>): a cove on the coast whose ship raids by sea.
///
/// <list type="bullet">
/// <item><b>The cove</b> (<see cref="PlaceCoves"/>): placed last of all, on the shore of open water joined to at least
/// <see cref="MinSea"/> columns of it, with a berth within <see cref="CoveShore"/> columns of the den from which its pirates
/// walk aboard; the cove's own ship lies there. A map with no such water has no cove.</item>
/// <item><b>Setting out</b>: from the raid's first tick, and every <see cref="SeaRaidDef.EveryTicks"/> after the ship comes
/// home, a cove more than <see cref="SeaRaidDef.Party"/> strong, not fighting, with prey in reach sends that many of its
/// pack (the newest) aboard. Those not aboard within <see cref="BoardSeconds"/> stay home.</item>
/// <item><b>Prey</b>: any player's boat within <see cref="SeaRaidDef.Range"/> columns of the den that the ship can sail to,
/// nearest by water first: the ship goes after it and sinks it with its gun, taking half its cargo into its hold (plunder at
/// sea, see <see cref="CombatSystem.SeaPlunderOf"/>), then goes after the next while its hold has room. With no boat in reach,
/// the storage nearest the den within range that has water the ship reaches within <see cref="LandingReach"/> columns: it
/// sails there and puts the raiders ashore. Each that reaches the storage carries off up to <see cref="SeaRaidDef.Carry"/> of
/// the good it holds most of (as the gnolls do, see "Raids") and walks back aboard; one that finds it empty batters it.</item>
/// <item><b>Boarding</b>: a boat with a deck (seats) the ship goes after that boarding wins against
/// (<see cref="BoatSystem.BoardingWins"/>: the raiders aboard have half again the crew's hit points, so an empty deck always)
/// it grapples instead of shooting, once a boat (one with no deck, a fishing boat, it still sinks with its gun); its raiders
/// cross and fight the crew on its own deck. A prize they take is stripped (its goods into the ship's hold, as much as fits,
/// the rest lost), the raiders come back aboard (if the ship lies within <see cref="PrizeReach"/> blocks of it, and has room)
/// and it is scuttled: whoever is still aboard goes down with it. A grapple that comes to nothing (cast off, or given up)
/// falls back on the gun.</item>
/// <item><b>Home</b>: once every raider still alive is back aboard, or the raid has lasted <see cref="SeaRaidDef.GiveUpTicks"/>
/// (those still ashore <see cref="StrandSeconds"/> after that are left behind), the ship sails to its berth; what it and the
/// raiders carry goes on the cove's <see cref="Lair.Hoard"/>, and the raiders are put ashore to guard the cove again.</item>
/// <item><b>Lost ship</b>: a ship sunk drowns whoever is aboard; one taken by boarders is the boarders' own. The cove has a
/// new one at its berth <see cref="SeaRaidDef.RebuildTicks"/> later while the cove stands.</item>
/// <item><b>The prize</b>: knocking the cove's lookout down (its totem) clears it as any lair (its reward and hoard, see
/// <see cref="Lair"/>), and its ship, once nobody of the wild side is aboard (it sails home first and puts them ashore), is
/// the player's who cleared it.</item>
/// </list>
/// All numbers are first guesses for playtesting.
/// </summary>
public sealed partial class MonsterSystem
{
    /// <summary>The fewest columns of open water joined to a cove's berth: a pond is no place for pirates.</summary>
    public const int MinSea = 600;
    /// <summary>Columns from a cove's den its berth may be.</summary>
    public const int CoveShore = 8;
    /// <summary>Columns from a storage's middle the water the ship lands raiders from may be.</summary>
    public const int LandingReach = BoatSystem.UnloadReach;
    /// <summary>Seconds the boarding party waits at the berth for the last of it to come aboard.</summary>
    public const int BoardSeconds = 45;
    /// <summary>Seconds a cove with nothing in reach waits before it looks for prey again.</summary>
    public const int PreyWait = 30;
    /// <summary>Seconds past the raid's end that the ship waits for raiders still ashore before it leaves without them.</summary>
    public const int StrandSeconds = 45;
    /// <summary>Seconds the ship lies off a shore unable to land its raiders before it gives up and goes home.</summary>
    public const int StuckSeconds = 5;
    /// <summary>Blocks (either way) from a prize its raiders took within which the ship takes them back aboard before scuttling it.</summary>
    public const int PrizeReach = 10;
    /// <summary>Columns from its berth (either way) within which the ship is home.</summary>
    public const int BerthReach = 2;

    private readonly List<Cove> _coves = new();

    /// <summary>Boats pirate raiders took by boarding (and scuttled) since the match began.</summary>
    public long PrizesTaken { get; private set; }
    private readonly List<int> _coveIds = new(), _coveBoard = new(), _coveBatter = new(), _coveWalk = new();

    /// <summary>Every pirate cove, in the order they were placed.</summary>
    public IReadOnlyList<Cove> Coves => _coves;

    /// <summary>The cove of lair <paramref name="lair"/>, or null if it is not one.</summary>
    public Cove? CoveOf(Lair lair)
    {
        foreach (var c in _coves)
            if (c.Lair == lair.Id) return c;
        return null;
    }

    /// <summary>
    /// Match setup, after everything else (so nothing placed before pirates came moves): the pirate coves, for each
    /// monster with <see cref="LairDef.Sea"/> in data order, <see cref="LairDef.Count"/> of them for each 512 by 512 blocks
    /// of map (<see cref="WildCount"/>), spread as <see cref="PlaceWild()"/> spreads the rest but on a shore where
    /// <see cref="CoveSite"/> finds a berth: on the monster's <see cref="LairDef.Biome"/> if it can, else on any shore. A
    /// map with no open water big enough gets none. Returns the lairs placed.
    /// </summary>
    public List<Lair> PlaceCoves()
    {
        var placed = new List<Lair>();
        var monsters = _sim.Content.WildMonsters;
        long area = (long)World.SizeX * World.SizeZ;
        for (int k = 0; k < monsters.Count; k++)
        {
            var monster = monsters[k];
            if (monster.Lair!.Sea == null) continue;
            int count = WildCount(monster.Lair.Count, area);
            var rng = new DeterministicRandom(_sim.Seed ^ 0x51A7E5C0UL ^ (ulong)(k + 1) * 0x9E3779B97F4A7C15UL);
            // Big waters already found (a column of each) and small ones passed over, so each is flooded only once.
            var seas = new List<int[]>();
            for (int n = 0; n < count; n++)
            for (int t = 0; t < 2 * WildTries; t++)
            {
                int x = rng.Range(0, World.SizeX), z = rng.Range(0, World.SizeZ);
                if (t < WildTries && _sim.Map.BiomeAt(x, z) != monster.Lair.Biome) continue;
                if (!WildSiteFits(x, z) || NearHerd(x, z) || !CoveSite(x, z, out int bx, out int bz)) continue;
                if (PlaceCove(monster, x, z, bx, bz, man: false) is { } lair) placed.Add(lair);
                break;
            }
        }
        return placed;
    }

    /// <summary>
    /// True if a cove's den can go at column (x, z): open water within <see cref="CoveShore"/> columns, joined to at least
    /// <see cref="MinSea"/> columns of water, from which a unit walks aboard onto the shore; (bx, bz) is the nearest such
    /// column (then in a fixed order).
    /// </summary>
    public bool CoveSite(int x, int z, out int bx, out int bz)
    {
        bx = bz = -1;
        var boats = _sim.Boats;
        int best = int.MaxValue;
        for (int dz = -CoveShore; dz <= CoveShore; dz++)
        for (int dx = -CoveShore; dx <= CoveShore; dx++)
        {
            int d = dx * dx + dz * dz, cx = x + dx, cz = z + dz;
            if (d > CoveShore * CoveShore || d >= best || !boats.Navigable(cx, cz)) continue;
            if (!boats.Ashore(cx, cz, out _, out _, out _)) continue;
            (best, bx, bz) = (d, cx, cz);
        }
        return bx >= 0 && SeaSize(bx, bz) >= MinSea;
    }

    // How many columns of water a boat at (x, z) can sail to, counting up to MinSea.
    private int SeaSize(int x, int z)
    {
        var ways = _sim.Boats.WaysTo(x, z);
        if (ways == null) return 0;
        return ways.CountUpTo(MinSea);
    }

    /// <summary>
    /// A pirate cove of the monster with its den at (x, z) and its ship at the berth (bx, bz) (see <see cref="Place"/>);
    /// null if the lair cannot go there. Its pack and ship come at once, or with <paramref name="man"/> false at the
    /// cove's first step (see <see cref="Cove.Manned"/>).
    /// </summary>
    public Lair? PlaceCove(UnitDef monster, int x, int z, int bx, int bz, bool man = true)
    {
        if (monster.Lair?.Sea is null) throw new ArgumentException($"'{monster.Id}' keeps no cove", nameof(monster));
        if (Place(monster, x, z, pack: false) is not { } lair) return null;
        var sea = monster.Lair.Sea;
        var cove = new Cove(lair.Id, bx, bz) { NextRaid = Math.Max(_sim.Tick + sea.EveryTicks, sea.FirstTicks) };
        _coves.Add(cove);
        if (man) Man(cove, lair);
        return lair;
    }

    // The cove's pack round its den (as Place puts a lair's) and its ship at the berth.
    private void Man(Cove cove, Lair lair)
    {
        var def = lair.Monster.Lair!;
        foreach (var (ox, oz) in PackSpots)
        {
            if (lair.PackIds.Count == def.Pack) break;
            int px = lair.X + ox, pz = lair.Z + oz;
            if (!World.InBounds(px, 0, pz)) continue;
            int py = Walk.GroundLevel(World, px, pz);
            if (py < 0 || Math.Abs(py - lair.Y) > GuardHeight) continue;
            int id = _sim.SpawnUnit(Simulation.WildPlayer, lair.Monster.Id, px, pz, py);
            if (id > 0) lair.PackIds.Add(id);
        }
        LaunchShip(cove, def.Sea!);
        cove.Manned = true;
    }

    /// <summary>Seconds after it is called (in test mode) that a docked cove's ship sets out, if it has the crew and prey for it.</summary>
    public const int CallSeconds = 2;

    /// <summary>A docked cove's ship sets out <see cref="CallSeconds"/> from now instead of at its time (test mode).</summary>
    public void CallRaid(Cove cove)
    {
        if (cove.Done || cove.State != CoveState.Docked) return;
        long at = _sim.Tick + CallSeconds * Simulation.TicksPerSecond;
        if (cove.NextRaid == 0 || cove.NextRaid > at) cove.NextRaid = at;
    }

    // The cove's ship put in at its berth.
    private void LaunchShip(Cove cove, SeaRaidDef sea)
    {
        cove.Ship = _sim.SpawnUnit(Simulation.WildPlayer, sea.Ship.Id, cove.BerthX, cove.BerthZ);
        cove.NextShip = 0;
        cove.State = CoveState.Docked;
    }

    // Once a second for each cove (spread over coves by their lairs' ids).
    private void StepCoves()
    {
        long tick = _sim.Tick;
        foreach (var cove in _coves)
        {
            if (cove.Done || (tick + cove.Lair) % Simulation.TicksPerSecond != 0) continue;
            if (GetLair(cove.Lair) is { } lair) StepCove(cove, lair);
        }
    }

    private void StepCove(Cove cove, Lair lair)
    {
        if (!cove.Manned)
        {
            if (lair.Cleared) cove.Manned = true; // taken before its crew came: given up as any other
            else Man(cove, lair);
            return;
        }
        var u = U;
        var sea = lair.Monster.Lair!.Sea!;
        long tick = _sim.Tick;
        int s = cove.Ship != 0 ? u.IndexOf(cove.Ship) : -1;
        if (cove.Ship != 0 && (s < 0 || u.Owner[s] != Simulation.WildPlayer))
        {
            // Sunk (whoever was aboard went down with it) or taken by boarders: the raid is over.
            cove.Ship = 0;
            s = -1;
            cove.NextShip = tick + sea.RebuildTicks;
            EndRaid(cove, lair);
        }
        lair.RaiderIds.RemoveAll(id => u.IndexOf(id) is var i && (i < 0 || !IsWild(i)));
        lair.LoadList.RemoveAll(l => u.IndexOf(l.Id) is var i && (i < 0 || !IsWild(i)));
        if (lair.Cleared)
        {
            Surrender(cove, lair, s);
            return;
        }
        if (s < 0)
        {
            if (cove.NextShip > 0 && tick >= cove.NextShip && _sim.Boats.Navigable(cove.BerthX, cove.BerthZ)) LaunchShip(cove, sea);
            return;
        }
        if (cove.Prize != 0) StepPrize(cove, lair, sea, s);
        // Every raider gone (killed, or left ashore): the ship comes home.
        if (cove.State is CoveState.Hunting or CoveState.Landing or CoveState.Ashore && lair.RaiderIds.Count == 0 && u.CarryAmount[s] == 0)
            cove.State = CoveState.Returning;
        switch (cove.State)
        {
            case CoveState.Docked: Docked(cove, lair, sea, s); break;
            case CoveState.Boarding: Boarding(cove, lair, sea, s); break;
            case CoveState.Hunting: Hunting(cove, lair, sea, s); break;
            case CoveState.Landing: Landing(cove, lair, sea, s); break;
            case CoveState.Ashore: RaidAshore(cove, lair, sea, s); break;
            case CoveState.Returning: Returning(cove, lair, sea, s); break;
        }
    }

    // The raid is over: those still out are plain guards again (they keep what they carry till they fall, see Raids).
    private void EndRaid(Cove cove, Lair lair)
    {
        lair.RaiderIds.Clear();
        cove.State = CoveState.Docked;
        cove.TargetBoat = cove.TargetStore = 0;
        cove.Prize = 0;
        cove.RaidEnds = 0;
        cove.Stuck = 0;
        if (cove.NextRaid == 0) cove.NextRaid = _sim.Tick + lair.Monster.Lair!.Sea!.EveryTicks;
    }

    private void Docked(Cove cove, Lair lair, SeaRaidDef sea, int s)
    {
        var u = U;
        if (u.Target[s] != 0) return; // its gun is busy
        if (!AtBerth(cove, s))
        {
            if (u.Order[s] == UnitOrder.Idle) _sim.SendUnit(s, cove.BerthX, cove.BerthZ, -1);
            return;
        }
        if (_sim.Tick < cove.NextRaid || lair.PackIds.Count <= sea.Party) return;
        foreach (int id in lair.PackIds)
            if (u.Target[u.IndexOf(id)] != 0) return; // fighting at home: not now
        if (PreyBoat(cove, lair, sea, s) < 0 && PreyStore(cove, lair, sea, -1) == null)
        {
            cove.NextRaid = _sim.Tick + PreyWait * Simulation.TicksPerSecond;
            return;
        }
        cove.NextRaid = 0;
        for (int k = lair.PackIds.Count - sea.Party; k < lair.PackIds.Count; k++) lair.RaiderIds.Add(lair.PackIds[k]);
        cove.State = CoveState.Boarding;
        cove.BoardBy = _sim.Tick + BoardSeconds * Simulation.TicksPerSecond;
        _sim.Issue(new BoardCommand(Simulation.WildPlayer, lair.RaiderIds.ToArray(), cove.Ship));
    }

    private void Boarding(Cove cove, Lair lair, SeaRaidDef sea, int s)
    {
        var u = U;
        int aboard = 0, coming = 0;
        foreach (int id in lair.RaiderIds)
        {
            int i = u.IndexOf(id);
            if (u.Aboard[i] == cove.Ship) aboard++;
            else if (u.Job[i] == UnitJob.Board) coming++;
        }
        if (coming > 0 && _sim.Tick < cove.BoardBy) return;
        // Whoever did not make it aboard stays home.
        lair.RaiderIds.RemoveAll(id => u.Aboard[u.IndexOf(id)] != cove.Ship);
        if (aboard == 0)
        {
            EndRaid(cove, lair);
            cove.NextRaid = _sim.Tick + PreyWait * Simulation.TicksPerSecond;
            return;
        }
        cove.RaidEnds = _sim.Tick + sea.GiveUpTicks;
        NextPrey(cove, lair, sea, s);
    }

    // The ship picks its next prey: a boat in reach, else a storage to land at, else home.
    private void NextPrey(Cove cove, Lair lair, SeaRaidDef sea, int s)
    {
        var u = U;
        cove.TargetBoat = 0;
        cove.TargetStore = 0;
        bool room = u.CarryAmount[s] < sea.Ship.Carry;
        int boat = room ? PreyBoat(cove, lair, sea, s) : -1;
        if (boat >= 0)
        {
            cove.TargetBoat = u.Id[boat];
            cove.State = CoveState.Hunting;
            Engage(cove, s, boat);
            return;
        }
        if (lair.RaiderIds.Count > 0 && PreyStore(cove, lair, sea, -1) is { } store)
        {
            cove.TargetStore = store.Id;
            cove.State = CoveState.Landing;
            cove.Stuck = 0;
            _sim.Issue(new MoveCommand(Simulation.WildPlayer, new[] { cove.Ship }, store.X + store.Def.SizeX / 2, store.Z + store.Def.SizeZ / 2));
            _sim.Events.LairRaid(store.Owner, store, lair, lair.RaiderIds.Count);
            return;
        }
        cove.State = CoveState.Returning;
    }

    /// <summary>
    /// The player's boat the cove's ship (unit s) goes after: within the raid's range of the den, one the ship can sail to,
    /// nearest it by water (ties to the lowest id); -1 if none.
    /// </summary>
    private int PreyBoat(Cove cove, Lair lair, SeaRaidDef sea, int s)
    {
        var u = U;
        var ways = _sim.Boats.WaysTo(u.X[s].FloorToInt(), u.Z[s].FloorToInt());
        if (ways == null) return -1;
        int best = -1, bestD = int.MaxValue, sx = World.SizeX;
        long range2 = (long)sea.Range * sea.Range;
        for (int j = 0; j < u.Count; j++)
        {
            int p = u.Owner[j];
            if (p < 0 || p >= Simulation.WildPlayer || u.Hp[j] <= 0 || !Def(j).IsBoat || !_sim.Truces.Hostile(Simulation.WildPlayer, p)) continue;
            int x = u.X[j].FloorToInt(), z = u.Z[j].FloorToInt();
            if ((long)(x - lair.X) * (x - lair.X) + (long)(z - lair.Z) * (z - lair.Z) > range2) continue;
            if (!World.InBounds(x, 0, z)) continue;
            int d = ways[z * sx + x];
            if (d < 0 || d > bestD || (d == bestD && best >= 0 && u.Id[j] > u.Id[best])) continue;
            (best, bestD) = (j, d);
        }
        return best;
    }

    /// <summary>
    /// The storage the cove's raiders are landed at: a player's (only <paramref name="player"/>'s, if one is given) within the
    /// raid's range of the den, with water the cove's ship reaches within <see cref="LandingReach"/> columns of its middle;
    /// the nearest the den (ties to the lowest id). Null if none.
    /// </summary>
    private Building? PreyStore(Cove cove, Lair lair, SeaRaidDef sea, int player)
    {
        var ways = _sim.Boats.WaysTo(cove.BerthX, cove.BerthZ);
        if (ways == null) return null;
        Building? best = null;
        long bestD = long.MaxValue, range2 = 4L * sea.Range * sea.Range; // CentreDistance2 is in half blocks
        int sx = World.SizeX;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner < 0 || b.Owner >= Simulation.WildPlayer || (player >= 0 && b.Owner != player)) continue;
            if (!b.Active || !b.Def.Storage) continue;
            long d = b.CentreDistance2(lair.X, lair.Z);
            if (d > range2 || d > bestD || (d == bestD && best != null && b.Id > best.Id)) continue;
            int mx = b.X + b.Def.SizeX / 2, mz = b.Z + b.Def.SizeZ / 2;
            bool landing = false;
            for (int dz = -LandingReach; dz <= LandingReach && !landing; dz++)
            for (int dx = -LandingReach; dx <= LandingReach && !landing; dx++)
            {
                int x = mx + dx, z = mz + dz;
                if (!World.InBounds(x, 0, z) || ways[z * sx + x] < 0) continue;
                landing = _sim.Boats.Ashore(x, z, out _, out _, out _);
            }
            if (landing) (bestD, best) = (d, b);
        }
        return best;
    }

    private void Hunting(Cove cove, Lair lair, SeaRaidDef sea, int s)
    {
        var u = U;
        int t = cove.TargetBoat != 0 ? u.IndexOf(cove.TargetBoat) : -1;
        if (_sim.Tick >= cove.RaidEnds) { cove.State = CoveState.Returning; return; }
        if (t < 0 || u.Owner[t] == Simulation.WildPlayer || u.Hp[t] <= 0)
        {
            NextPrey(cove, lair, sea, s);
            return;
        }
        // Alongside it, or closing to board: let be.
        if (u.Job[s] == UnitJob.Grapple && u.JobTarget[s] == cove.TargetBoat) return;
        // Lost hold of it (it sailed out of reach, the gun picked another, or the grapple came to nothing): after it again.
        if (u.Target[s] != cove.TargetBoat) Engage(cove, s, t);
    }

    // The ship goes for boat t: alongside to board it the first time boarding wins against it (a boat with a deck), else with its gun.
    private void Engage(Cove cove, int s, int t)
    {
        var u = U;
        if (Def(t).Seats > 0 && cove.Prize != u.Id[t] && cove.Tried != u.Id[t] && _sim.Boats.BoardingWins(s, t))
        {
            cove.Tried = cove.Prize = u.Id[t];
            _sim.Issue(new GrappleCommand(Simulation.WildPlayer, new[] { cove.Ship }, u.Id[t]));
            return;
        }
        _sim.Issue(new AttackCommand(Simulation.WildPlayer, new[] { cove.Ship }, u.Id[t]));
    }

    /// <summary>
    /// The boat the cove's raiders boarded: once they have taken it (it is the wild side's), it is stripped and scuttled
    /// (see the top of this file); gone, or no longer boarded by anyone of the cove's, it is let be.
    /// </summary>
    private void StepPrize(Cove cove, Lair lair, SeaRaidDef sea, int s)
    {
        var u = U;
        int p = u.IndexOf(cove.Prize);
        if (p < 0 || u.Hp[p] <= 0) { cove.Prize = 0; return; }
        if (u.Owner[p] != Simulation.WildPlayer)
        {
            // Still the player's: let be once the ship is no longer after it and none of the raiders is on its deck.
            if (u.Job[s] == UnitJob.Grapple && u.JobTarget[s] == cove.Prize) return;
            for (int j = 0; j < u.Count; j++)
                if (u.Aboard[j] == cove.Prize && IsWild(j) && u.Hp[j] > 0) return;
            cove.Prize = 0;
            return;
        }
        // Taken: its goods into the hold (as much as fits, only more of the same good if the hold has some), the raiders
        // back aboard, and down it goes.
        if (u.CarryAmount[p] > 0 && (u.CarryAmount[s] == 0 || u.Carry[s] == u.Carry[p]))
        {
            int take = Math.Min(u.CarryAmount[p], sea.Ship.Carry - u.CarryAmount[s]);
            if (take > 0)
            {
                u.Carry[s] = u.Carry[p];
                u.CarryAmount[s] += take;
            }
        }
        u.CarryAmount[p] = 0;
        if (Fix64.Abs(u.X[p] - u.X[s]) <= Fix64.FromInt(PrizeReach) && Fix64.Abs(u.Z[p] - u.Z[s]) <= Fix64.FromInt(PrizeReach))
            _sim.Boats.Recall(p, s);
        cove.PrizesTaken++;
        PrizesTaken++;
        cove.Prize = 0;
        _sim.Combat.Crush(p, Math.Max(1, u.Hp[p]));
    }

    private void Landing(Cove cove, Lair lair, SeaRaidDef sea, int s)
    {
        var u = U;
        var store = cove.TargetStore != 0 ? _sim.Buildings.Get(cove.TargetStore) : null;
        bool anyAboard = false;
        foreach (int id in lair.RaiderIds) anyAboard |= u.Aboard[u.IndexOf(id)] == cove.Ship;
        if (!anyAboard)
        {
            // Ashore: they go for the storage.
            cove.State = CoveState.Ashore;
            RaidAshore(cove, lair, sea, s);
            return;
        }
        if (_sim.Tick >= cove.RaidEnds || store == null || !store.Active || store.Owner >= Simulation.WildPlayer)
        {
            cove.State = CoveState.Returning;
            return;
        }
        if (u.Job[s] == UnitJob.Land) return; // on its way in
        // Stopped with them still aboard: put them ashore where it lies, and give up if that does not work either.
        if (++cove.Stuck > StuckSeconds) { cove.State = CoveState.Returning; return; }
        if (cove.Stuck == 1) _sim.Issue(new MoveCommand(Simulation.WildPlayer, new[] { cove.Ship }, store.X + store.Def.SizeX / 2, store.Z + store.Def.SizeZ / 2));
        else _sim.Issue(new UnloadCommand(Simulation.WildPlayer, new[] { cove.Ship }));
    }

    // Ashore by a storage: each raider robs it, or batters it once it is bare, and walks back aboard with its load.
    private void RaidAshore(Cove cove, Lair lair, SeaRaidDef sea, int s)
    {
        var u = U;
        long tick = _sim.Tick;
        var store = cove.TargetStore != 0 ? _sim.Buildings.Get(cove.TargetStore) : null;
        if (store != null && (!store.Active || store.Owner >= Simulation.WildPlayer || store.Owner < 0)) store = null;
        if (store == null && tick < cove.RaidEnds && cove.TargetStore != 0)
        {
            // Its storage is down or taken: the same player's next one in reach of where they landed, if there is one.
            int first = u.IndexOf(lair.RaiderIds[0]);
            var old = _sim.Buildings.Get(cove.TargetStore);
            store = NearStore(u.X[first].FloorToInt(), u.Z[first].FloorToInt(), old?.Owner ?? -1, sea.Range);
            cove.TargetStore = store?.Id ?? 0;
        }
        bool givenUp = store == null || tick >= cove.RaidEnds;
        if (tick >= cove.RaidEnds + StrandSeconds * Simulation.TicksPerSecond)
            lair.RaiderIds.RemoveAll(id => u.Aboard[u.IndexOf(id)] != cove.Ship); // left behind
        _coveBoard.Clear();
        _coveBatter.Clear();
        _coveWalk.Clear();
        int aboard = 0;
        foreach (int id in lair.RaiderIds)
        {
            int i = u.IndexOf(id);
            if (u.Aboard[i] == cove.Ship) { aboard++; continue; }
            bool laden = LoadOf(lair, id) >= 0;
            if (laden || givenUp)
            {
                if (u.Job[i] != UnitJob.Board || u.JobTarget[i] != cove.Ship) _coveBoard.Add(id);
                continue;
            }
            if (u.Target[i] != 0) continue; // fighting someone on the way
            if (store!.ColumnDistance(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) <= StealReach)
            {
                var good = MostHeld(store);
                int n = Math.Min(sea.Carry, store.Stock[(int)good]);
                if (n > 0)
                {
                    store.Stock[(int)good] -= n;
                    lair.LoadList.Insert(~SearchLoad(lair, id), (id, good, n));
                    _coveBoard.Add(id);
                }
                else if (u.TargetBuilding[i] != store.Id) _coveBatter.Add(id);
                continue;
            }
            if (u.TargetBuilding[i] != 0 || u.Order[i] != UnitOrder.Idle) continue; // on its way
            _coveWalk.Add(id);
        }
        if (lair.RaiderIds.Count > 0 && aboard == lair.RaiderIds.Count)
        {
            cove.State = CoveState.Returning;
            Returning(cove, lair, sea, s);
            return;
        }
        if (_coveBoard.Count > 0) _sim.Issue(new BoardCommand(Simulation.WildPlayer, _coveBoard.ToArray(), cove.Ship));
        if (_coveBatter.Count > 0) _sim.Issue(new AttackBuildingCommand(Simulation.WildPlayer, _coveBatter.ToArray(), store!.Id));
        if (_coveWalk.Count > 0)
            _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, _coveWalk.ToArray(), store!.X + store.Def.SizeX / 2, store.Z + store.Def.SizeZ / 2));
    }

    // The player's (any player's, if -1) storage nearest (x, z) within range columns, or null.
    private Building? NearStore(int x, int z, int player, int range)
    {
        Building? best = null;
        long bestD = 4L * range * range + 1;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner < 0 || b.Owner >= Simulation.WildPlayer || (player >= 0 && b.Owner != player) || !b.Active || !b.Def.Storage) continue;
            long d = b.CentreDistance2(x, z);
            if (d < bestD || (d == bestD && best != null && b.Id < best.Id)) (bestD, best) = (d, b);
        }
        return best;
    }

    private void Returning(Cove cove, Lair lair, SeaRaidDef sea, int s)
    {
        var u = U;
        if (!AtBerth(cove, s))
        {
            bool headed = u.Order[s] == UnitOrder.Move && u.OrderX[s] == cove.BerthX && u.OrderZ[s] == cove.BerthZ;
            if (!headed) _sim.Issue(new MoveCommand(Simulation.WildPlayer, new[] { cove.Ship }, cove.BerthX, cove.BerthZ));
            return;
        }
        // Home: the plunder goes on the hoard and the raiders ashore to guard the cove.
        if (u.CarryAmount[s] > 0)
        {
            lair.Hoard[(int)u.Carry[s]] += u.CarryAmount[s];
            u.CarryAmount[s] = 0;
        }
        foreach (int id in lair.RaiderIds)
        {
            int at = LoadOf(lair, id);
            if (at < 0) continue;
            var (_, g, n) = lair.LoadList[at];
            lair.Hoard[(int)g] += n;
            lair.LoadList.RemoveAt(at);
        }
        _sim.Issue(new UnloadCommand(Simulation.WildPlayer, new[] { cove.Ship }));
        cove.Raids++;
        cove.NextRaid = _sim.Tick + sea.EveryTicks;
        EndRaid(cove, lair);
    }

    private bool AtBerth(Cove cove, int s) =>
        Math.Abs(U.X[s].FloorToInt() - cove.BerthX) <= BerthReach && Math.Abs(U.Z[s].FloorToInt() - cove.BerthZ) <= BerthReach;

    // The cove fell: its ship sails home and puts the pirates aboard ashore, then strikes its colours to whoever cleared it.
    private void Surrender(Cove cove, Lair lair, int s)
    {
        var u = U;
        if (s < 0) { cove.Done = true; return; }
        int id = u.Id[s];
        bool crewed = false;
        for (int j = 0; j < u.Count && !crewed; j++) crewed = u.Aboard[j] == id && IsWild(j);
        if (crewed)
        {
            if (!AtBerth(cove, s))
            {
                bool headed = u.Order[s] == UnitOrder.Move && u.OrderX[s] == cove.BerthX && u.OrderZ[s] == cove.BerthZ;
                if (!headed) _sim.Issue(new MoveCommand(Simulation.WildPlayer, new[] { cove.Ship }, cove.BerthX, cove.BerthZ));
            }
            else if (u.Job[s] != UnitJob.Land) _sim.Issue(new UnloadCommand(Simulation.WildPlayer, new[] { cove.Ship }));
            return;
        }
        int p = lair.ClearedBy;
        cove.Done = true;
        cove.Ship = 0;
        if (p < 0 || p >= Simulation.WildPlayer) return;
        u.Owner[s] = p;
        u.ClearJob(s);
        u.ClearCombat(s);
        u.ClearFormation(s);
        u.Order[s] = UnitOrder.Idle;
        u.Group[s] = 0;
        u.Blocked[s] = 0;
        u.Field[s] = 0;
        u.HitBy[s] = 0;
        _sim.Events.BoatTaken(s, p, Simulation.WildPlayer);
    }

    private void MixCoves(Action<long> mix)
    {
        mix(_coves.Count);
        foreach (var c in _coves)
        {
            mix(c.Lair); mix(c.BerthX); mix(c.BerthZ); mix(c.Ship); mix((int)c.State); mix(c.NextRaid); mix(c.NextShip);
            mix(c.RaidEnds); mix(c.BoardBy); mix(c.TargetBoat); mix(c.TargetStore); mix(c.Raids); mix(c.Done ? 1 : 0); mix(c.Stuck); mix(c.Manned ? 1 : 0);
            mix(c.Prize); mix(c.Tried); mix(c.PrizesTaken);
        }
    }
}
