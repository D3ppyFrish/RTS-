using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// Barrows (a lair with <see cref="LairDef.Barrow"/>, the barrow wights; see "Barrow wights" in docs/rules.md): burial
/// mounds of the old dead out in the wild, whose dead walk.
/// <list type="bullet">
/// <item>With day and night on, by day the pack lies still in its barrow (asleep, as the werewolves sleep at their den,
/// see <see cref="Rest"/>), and anything that hurts one rouses all of it. The sun burns a wight caught out by day
/// (<see cref="SunBurn"/> hit points a second, further than <see cref="BarrowShade"/> columns from its barrow).</item>
/// <item>At dawn and dusk the pack guards its barrow, and those still out walk home.</item>
/// <item>By night, from the barrow's <see cref="BarrowDef.FirstTicks"/>, each wight with nothing to do walks on the
/// players' storage nearest the barrow within its <see cref="BarrowDef.Range"/> (attack-moving, so it fights whoever it
/// meets) and batters it once within <see cref="ArriveReach"/>; one knocked down or taken sends them on to the next. The
/// player is told the first time a night's walk comes for them (<see cref="GameEventKind.LairRaid"/>).</item>
/// <item>The barrow raises a new wight every <see cref="LairDef.GrowTicks"/> up to <see cref="LairDef.GrowTo"/>, even once
/// every one is dead, so killing them never clears it. <b>The rite does</b>: a player's unit that heals
/// (<see cref="UnitDef.Heal"/>: healers, battle priests, druids) standing within <see cref="RiteReach"/> columns of the
/// barrow for <see cref="BarrowDef.RiteTicks"/> without a break lays it to rest. The rite's first words rouse the pack.
/// Laid to rest, the barrow is cleared (its reward to the rite's player, even one that tames monsters, since the undead
/// cannot be tamed, see <see cref="UnitDef.Undead"/>) and every wight of it crumbles wherever it is.</item>
/// </list>
/// With day and night off the pack guards its barrow day and night as any pack does, rising again as above.
/// </summary>
public sealed partial class MonsterSystem
{
    /// <summary>Columns from a barrow within which a unit that heals says the rite.</summary>
    public const int RiteReach = 4;
    /// <summary>Columns from its barrow within which a wight is in its shade by day and the sun does not burn it.</summary>
    public const int BarrowShade = HomeRadius * 2;
    /// <summary>Hit points a second the sun burns from a wight caught out by day.</summary>
    public const int SunBurn = 3;

    private readonly List<int> _walkers = new();
    private readonly List<int> _battering = new();

    /// <summary>
    /// Match setup, after the pirate coves: the barrows (<see cref="LairDef.Barrow"/>), <see cref="LairDef.Count"/> of each
    /// monster's for each 512 by 512 blocks of map (<see cref="WildCount"/>), spread as <see cref="PlaceWild()"/> spreads the
    /// rest and <see cref="WildGap"/> from the herds too. Their dead rise at the barrow's first step (see
    /// <see cref="Lair.Unrisen"/>). Returns the lairs placed.
    /// </summary>
    public List<Lair> PlaceBarrows()
    {
        var placed = new List<Lair>();
        var monsters = _sim.Content.WildMonsters;
        long area = (long)World.SizeX * World.SizeZ;
        for (int k = 0; k < monsters.Count; k++)
        {
            var monster = monsters[k];
            var def = monster.Lair!;
            if (def.Barrow == null) continue;
            int count = WildCount(def.Count, area);
            var rng = new DeterministicRandom(_sim.Seed ^ 0x8A2207B3UL ^ (ulong)(k + 1) * 0x9E3779B97F4A7C15UL);
            for (int n = 0; n < count; n++)
            for (int t = 0; t < WildTries; t++)
            {
                int x = rng.Range(0, World.SizeX), z = rng.Range(0, World.SizeZ);
                if (_sim.Map.BiomeAt(x, z) != def.Biome || !WildSiteFits(x, z) || NearHerd(x, z)) continue;
                if (!FrontierOnly(n, def.Count, x, z)) continue; // past the default map's count, only out in the frontier
                if (Place(monster, x, z, pack: false) is { } lair)
                {
                    lair.Unrisen = true;
                    placed.Add(lair);
                }
                break;
            }
        }
        return placed;
    }

    /// <summary>A barrow placed with the map raises its pack round it, as <see cref="Place"/> would have.</summary>
    private void Rise(Lair lair)
    {
        lair.Unrisen = false;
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
        // A necromancer placed with the map rises with his guard of the dead (see MonsterSystem.Necromancers.cs).
        if (def.Necro is { } necro) RaiseGuards(lair, necro);
        // A warlord placed with the map rises with his first recruits (see MonsterSystem.Warlord.cs).
        if (def.Warlord is { } warlord) StartWarlord(lair, warlord);
    }

    /// <summary>Once a second for a barrow not yet laid to rest: the rite said at it, and the sun on its dead.</summary>
    private void Barrow(Lair lair, BarrowDef barrow)
    {
        var u = U;
        // The sun burns a wight caught out by day, away from its barrow's shade.
        if (_sim.DayNight && _sim.Conditions.Part == DayPart.Day)
            foreach (int id in lair.PackIds)
            {
                int i = u.IndexOf(id);
                if (DenDistance2(i, lair) > Fix64.FromInt(BarrowShade * BarrowShade)
                    && _sim.Conditions.InDaylight(u.X[i].FloorToInt(), u.Y[i] + 1, u.Z[i].FloorToInt()))
                    _sim.Combat.Crush(i, SunBurn);
            }

        int priest = RiteSayer(lair);
        if (priest < 0)
        {
            lair.Rite = 0; // the rite is broken off
            lair.RiteBy = -1;
            return;
        }
        int p = u.Owner[priest];
        if (p != lair.RiteBy)
        {
            // The first words of the rite: the dead stir.
            lair.RiteBy = p;
            lair.Rite = 0;
            if (lair.Sleeping) WakePack(lair);
        }
        lair.RousedUntil = _sim.Tick + RouseTicks;
        lair.Rite += Simulation.TicksPerSecond;
        if (lair.Rite < barrow.RiteTicks) return;
        // Laid to rest: the barrow is cleared (see Step) and every one of its dead crumbles.
        lair.Consecrated = true;
        foreach (int id in lair.PackIds) _sim.Combat.Crush(u.IndexOf(id), Math.Max(1, u.Hp[u.IndexOf(id)]));
    }

    /// <summary>
    /// The unit saying the rite at the barrow: of the players' units that heal (<see cref="UnitDef.Heal"/>) within
    /// <see cref="RiteReach"/> columns and <see cref="GuardHeight"/> levels of it, not beaten or aboard, one of the player
    /// saying it already if they still have one there, else the nearest (ties to the lowest id); or -1.
    /// </summary>
    public int RiteSayer(Lair lair)
    {
        var u = U;
        int best = -1, bestKeeps = 0;
        long bestD = long.MaxValue;
        var grid = Players();
        var (x0, z0, x1, z1) = grid.Cells(lair.X - RiteReach - 1, lair.Z - RiteReach - 1, lair.X + RiteReach + 1, lair.Z + RiteReach + 1);
        for (int cz = z0; cz <= z1; cz++)
        for (int cx = x0; cx <= x1; cx++)
        for (int j = grid.First(cx, cz); j >= 0; j = grid.Next(j))
        {
            if (u.Subdued[j] || u.Aboard[j] != 0 || u.Hp[j] <= 0 || u.Owner[j] < 0 || u.Owner[j] >= Simulation.WildPlayer) continue;
            if (Def(j).Heal <= 0 || Math.Abs(u.Y[j] - lair.Y) > GuardHeight) continue;
            int dx = u.X[j].FloorToInt() - lair.X, dz = u.Z[j].FloorToInt() - lair.Z;
            if (Math.Abs(dx) > RiteReach || Math.Abs(dz) > RiteReach) continue;
            long d = (long)dx * dx + (long)dz * dz;
            int keeps = u.Owner[j] == lair.RiteBy ? 1 : 0;
            if (best < 0 || keeps > bestKeeps || (keeps == bestKeeps && (d < bestD || (d == bestD && u.Id[j] < u.Id[best]))))
                (best, bestKeeps, bestD) = (j, keeps, d);
        }
        return best;
    }

    /// <summary>
    /// The pack of a barrow, by the time of day (see the top of this file). True if this look is done with it; false if it
    /// guards its barrow as any pack does.
    /// </summary>
    private bool KeepBarrowHours(Lair lair, BarrowDef barrow)
    {
        if (!_sim.DayNight) return false;
        var part = _sim.Conditions.Part;
        if (part != DayPart.Night || _sim.Tick < lair.WalkFrom) lair.WalkTarget = 0;
        if (part == DayPart.Day) return Rest(lair);
        if (lair.Sleeping) WakePack(lair);
        if (part != DayPart.Night || _sim.Tick < lair.WalkFrom) return false;
        return WalkOnTown(lair, barrow);
    }

    /// <summary>By night: the pack walks on the town nearest the barrow and batters its storage. False if there is none in reach.</summary>
    private bool WalkOnTown(Lair lair, BarrowDef barrow)
    {
        var u = U;
        var b = lair.WalkTarget != 0 ? _sim.Buildings.Get(lair.WalkTarget) : null;
        if (b == null || b.Owner != lair.WalkPlayer || !b.Active || !b.Def.Storage)
        {
            bool fresh = lair.WalkTarget == 0;
            b = StorageNearest(lair.X, lair.Z, -1);
            if (b == null || b.ColumnDistance(lair.X, lair.Z) > barrow.Range)
            {
                lair.WalkTarget = 0;
                return false;
            }
            lair.WalkTarget = b.Id;
            if (fresh || b.Owner != lair.WalkPlayer)
            {
                lair.Walks++;
                _sim.Events.LairRaid(b.Owner, b, lair, lair.PackIds.Count);
            }
            lair.WalkPlayer = b.Owner;
        }
        var (mx, mz) = Mid(b);
        _walkers.Clear();
        _battering.Clear();
        foreach (int id in lair.PackIds)
        {
            int i = u.IndexOf(id);
            if (u.Target[i] != 0 || u.TargetBuilding[i] == b.Id) continue; // fighting, or battering it already
            bool goingHome = u.Order[i] == UnitOrder.Move && !u.FightsOnTheWay(i) && u.OrderX[i] == lair.HomeX && u.OrderZ[i] == lair.HomeZ;
            bool headed = u.Order[i] == UnitOrder.Move && u.FightsOnTheWay(i) && u.OrderX[i] == mx && u.OrderZ[i] == mz;
            if (u.TargetBuilding[i] != 0 || (u.Order[i] != UnitOrder.Idle && !goingHome && !headed)) continue;
            if (b.ColumnDistance(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) <= ArriveReach) _battering.Add(id);
            else if (!headed) _walkers.Add(id);
        }
        if (_walkers.Count > 0) _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, _walkers.ToArray(), mx, mz));
        if (_battering.Count > 0) _sim.Issue(new AttackBuildingCommand(Simulation.WildPlayer, _battering.ToArray(), b.Id));
        return true;
    }

    /// <summary>A barrow's dead walk from tonight on, not only from its first walk's time (test mode).</summary>
    public void RouseBarrow(Lair lair)
    {
        if (lair.Monster.Lair!.Barrow != null) lair.WalkFrom = Math.Min(lair.WalkFrom, _sim.Tick);
    }

    /// <summary>True if unit i is one of a barrow's dead walking on a town tonight.</summary>
    public bool WalkingDead(int i)
    {
        if (!IsWild(i)) return false;
        int id = U.Id[i];
        foreach (var lair in _lairs)
            if (lair.WalkTarget != 0 && lair.PackIds.Contains(id)) return true;
        return false;
    }
}
