using System.Linq;
using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Replay;

/// <summary>
/// A stress match for measuring how the game keeps up with a big late game: a test mode match from the usual
/// start where every player at once gets a big town of finished buildings round its town hall (houses,
/// storehouses, barracks, workshops and great buildings, in its faction's own looks) with its workers on
/// automatic, and an army of its faction's soldiers by a battlefield in the middle of the starts, all
/// attack-moving into it, sent in again whenever they stand idle. The output is a plain command log, so the
/// match replays anywhere: in the match runner (<c>--battle</c>) to time the rules, and in the game
/// (<c>--scenario</c> with <c>--benchmark</c>) to time the drawing.
/// </summary>
public static class BattleBench
{
    /// <summary>The buildings of each town, in the order they are put up (each a faction's own where it has one).</summary>
    private static readonly string[] TownBuildings =
    {
        "house", "house", "storehouse", "barracks", "house", "house", "market", "sawmill", "house", "house",
        "foundry", "mason_yard", "large_house", "large_house", "warehouse", "barracks", "house", "house",
        "siege_workshop", "storehouse", "manor", "great_hall", "house", "house", "smelter", "forester_lodge",
        "hunting_lodge", "shrine", "great_barracks", "large_house", "house", "house",
    };

    /// <summary>Ticks between orders sending idle soldiers back into the battle.</summary>
    private const int ResendTicks = 5 * Simulation.TicksPerSecond;

    /// <param name="soldiers">Soldiers each player sends into the battle.</param>
    /// <param name="factions">Each player's faction (the default: the factions in data order).</param>
    public static CommandLog Generate(ulong seed, int sizeX, int sizeY, int sizeZ, long ticks, int players = 6,
        int soldiers = 80, IReadOnlyList<string?>? factions = null) => Generate(seed, sizeX, sizeY, sizeZ, ticks, out _, out _, out _, players, soldiers, factions);

    /// <summary>As <see cref="Generate(ulong, int, int, int, long, int, int, IReadOnlyList{string})"/>, and says how many buildings the towns got, soldiers the armies, and the battlefield's column.</summary>
    public static CommandLog Generate(ulong seed, int sizeX, int sizeY, int sizeZ, long ticks, out int buildings, out int army,
        out (int X, int Z) field, int players = 6,
        int soldiers = 80, IReadOnlyList<string?>? factions = null)
    {
        if (players < 2 || players > World.RegionGenerator.MaxStarts) throw new ArgumentOutOfRangeException(nameof(players));
        var content = ContentDb.Default;
        if (factions == null)
        {
            var all = new List<string?>();
            for (int p = 0; p < players; p++) all.Add(content.Factions[p % content.Factions.Count].Id);
            factions = all;
        }
        var log = CommandLog.UsualStart(seed, sizeX, sizeY, sizeZ, testMode: true, factions: factions, players: players);
        var sim = log.CreateSimulation();
        sim.Recording = log;

        // The battlefield: the middle of the starts.
        long sx = 0, sz = 0;
        int n = 0;
        foreach (var s in sim.Map.Starts)
            if (sim.Match.Players.Contains(s.Player)) { sx += s.X; sz += s.Z; n++; }
        int fx = (int)(sx / Math.Max(1, n)), fz = (int)(sz / Math.Max(1, n));
        field = (fx, fz);

        // Towns: each building tried on spots spiralling out from the town hall, a street's gap between them.
        foreach (var s in sim.Map.Starts)
        {
            if (!sim.Match.Players.Contains(s.Player)) continue;
            var faction = sim.FactionOf(s.Player);
            int ring = 0, side = 0, step = 0;
            foreach (var id in TownBuildings)
            {
                if (!content.TryGetBuilding(id, out var def)) continue;
                def = faction.Own(def);
                if (def.Faction != null && def.Faction != faction) continue;
                for (int tries = 0; tries < 64; tries++)
                {
                    var (x, z) = Spot(s.X, s.Z, ref ring, ref side, ref step);
                    int before = sim.Buildings.All.Count;
                    Issue(sim, new SandboxBuildingCommand(s.Player, s.Player, def.Id, x - def.SizeX / 2, z - def.SizeZ / 2));
                    if (sim.Buildings.All.Count > before) break;
                }
            }
            Issue(sim, new AutomateAllCommand(s.Player, true));
        }
        buildings = sim.Buildings.All.Count(b => b.Owner >= 0 && b.Owner < Simulation.WildPlayer && b.Active);
        army = 0;

        // Armies: each player's soldiers 28 columns out from the battlefield towards its start.
        var armies = new List<int>[Simulation.WildPlayer];
        foreach (var s in sim.Map.Starts)
        {
            if (!sim.Match.Players.Contains(s.Player)) continue;
            var kinds = Soldiers(content, sim.FactionOf(s.Player));
            if (kinds.Count == 0) continue;
            long dx = s.X - fx, dz = s.Z - fz, len = Math.Max(1, ISqrt(dx * dx + dz * dz));
            int ax = fx + (int)(dx * 28 / len), az = fz + (int)(dz * 28 / len);
            int before = sim.Units.Count;
            int left = soldiers, k = 0;
            while (left > 0)
            {
                int count = Math.Min(left, 10);
                Issue(sim, new SandboxUnitCommand(s.Player, s.Player, kinds[k++ % kinds.Count].Id, ax, az, count));
                left -= count;
            }
            var ids = new List<int>();
            for (int i = before; i < sim.Units.Count; i++) if (sim.Units.Owner[i] == s.Player) ids.Add(sim.Units.Id[i]);
            armies[s.Player] = ids;
            army += ids.Count;
            if (ids.Count > 0) Issue(sim, new AttackMoveCommand(s.Player, ids.ToArray(), fx, fz));
        }

        while (sim.Tick < ticks)
        {
            if (sim.Tick % ResendTicks == 0)
                for (int p = 0; p < armies.Length; p++)
                {
                    if (armies[p] == null) continue;
                    var idle = new List<int>();
                    foreach (int id in armies[p])
                    {
                        int i = sim.Units.IndexOf(id);
                        if (i >= 0 && sim.Units.Hp[i] > 0 && sim.Units.Order[i] == UnitOrder.Idle) idle.Add(id);
                    }
                    if (idle.Count > 0) sim.Schedule(sim.Tick, new AttackMoveCommand(p, idle.ToArray(), fx, fz));
                }
            sim.Step();
        }
        log.Ticks = ticks;
        return log;
    }

    /// <summary>The kinds of soldier <paramref name="faction"/> trains in its buildings, in data order (no heroes or siege).</summary>
    private static List<UnitDef> Soldiers(ContentDb content, FactionDef faction)
    {
        var seen = new SortedSet<int>();
        foreach (var b in content.Buildings)
        {
            if (b.Faction != null && b.Faction != faction) continue;
            if (faction.Replaces(b)) continue;
            foreach (var t in b.Trains)
            {
                if (!content.TryGetUnit(t, out var u)) continue;
                u = faction.Own(u);
                if (!u.CanAttack || u.Hero || u.Role is UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler or UnitRole.Boat or UnitRole.Siege or UnitRole.Monster) continue;
                seen.Add(u.Index);
            }
        }
        var list = new List<UnitDef>();
        foreach (int i in seen) list.Add(content.Units[i]);
        return list;
    }

    /// <summary>The next spot round (cx, cz), walking out ring by ring nine columns apart.</summary>
    private static (int X, int Z) Spot(int cx, int cz, ref int ring, ref int side, ref int step)
    {
        const int gap = 9;
        if (ring == 0) { ring = 1; side = 0; step = 0; }
        int len = 2 * ring;
        int x, z;
        switch (side)
        {
            case 0: x = -ring + step; z = -ring; break;
            case 1: x = ring; z = -ring + step; break;
            case 2: x = ring - step; z = ring; break;
            default: x = -ring; z = ring - step; break;
        }
        if (++step >= len) { step = 0; if (++side >= 4) { side = 0; ring++; } }
        return (cx + x * gap, cz + z * gap);
    }

    private static long ISqrt(long v)
    {
        long r = 0;
        while ((r + 1) * (r + 1) <= v) r++;
        return r;
    }

    private static void Issue(Simulation sim, Command c)
    {
        sim.Schedule(sim.Tick, c);
        sim.Step();
    }
}
