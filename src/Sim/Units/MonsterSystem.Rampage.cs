using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// Rampages (a lair with <see cref="LairDef.Rampage"/>, the hydra; see "Roaming bosses" in docs/rules.md): a boss that
/// does not keep to its den but crosses the map to the players' towns in turn.
/// <list type="bullet">
/// <item>Until the rampage's <see cref="RampageDef.FirstTicks"/> it sleeps at its den (<see cref="RampageState.Asleep"/>)
/// and guards it as any pack does.</item>
/// <item>Then it marches (<see cref="RampageState.Marching"/>) on a player's storage, fighting every unit it meets on the
/// way: the first time on the storage nearest its den, after that on the storage nearest it of the next player in turn
/// who has one. The player is told it is coming (<see cref="GameEventKind.BossRampage"/>). A march that takes longer than
/// <see cref="RampageDef.GiveUpTicks"/> is given up.</item>
/// <item>Within <see cref="ArriveReach"/> columns of the storage it ravages the town (<see cref="RampageState.Ravaging"/>)
/// for <see cref="RampageDef.StayTicks"/>: it batters the storage, then the player's building nearest it within
/// <see cref="RavageRange"/>, one after another, turning on any unit that comes at it.</item>
/// <item>Then it goes home (<see cref="RampageState.Returning"/>), fighting on the way, and rests at its den
/// (<see cref="RampageState.Resting"/>), healing as any unit out of the fight does, for <see cref="RampageDef.RestTicks"/>
/// before it sets out on the next town.</item>
/// </list>
/// With nobody's storage on the map it sleeps on. Whoever kills it gets the lair's reward in their storage nearest the den
/// (see <see cref="Clear"/>), and the relic it bears (<see cref="RampageDef.Relic"/>) falls where it died, for any fighting
/// unit to take up. There is one such lair on a map, far from every start (see <see cref="PlaceRoamers"/>).
/// </summary>
public sealed partial class MonsterSystem
{
    /// <summary>Columns from a storage's footprint at which a marching boss has reached the town and starts to smash it.</summary>
    public const int ArriveReach = 6;
    /// <summary>Columns from a ravaging boss within which it looks for the next of the player's buildings to smash.</summary>
    public const int RavageRange = 28;
    /// <summary>Columns from its den within which a returning boss is home.</summary>
    public const int RestReach = HomeRadius * 2;

    private readonly List<int> _rampagers = new();

    /// <summary>A roaming boss's lair is placed: it sleeps until its first rampage, and its pack bears the relic.</summary>
    private void StartRampage(Lair lair, RampageDef rampage)
    {
        lair.Rampage = RampageState.Asleep;
        lair.RampageTick = Math.Max(_sim.Tick + Simulation.TicksPerSecond, rampage.FirstTicks);
        if (rampage.Relic is not { } relic) return;
        foreach (int id in lair.PackIds)
        {
            int i = U.IndexOf(id);
            U.Relic[i] = (short)(relic.Index + 1);
            U.Hp[i] += relic.Hp;
        }
    }

    /// <summary>Seconds after it is roused (in test mode) that a sleeping roaming boss sets out.</summary>
    public const int RouseSeconds = 10;

    /// <summary>A roaming boss asleep before its first rampage sets out <see cref="RouseSeconds"/> from now instead (test mode).</summary>
    public void Rouse(Lair lair)
    {
        if (lair.Monster.Lair!.Rampage == null || lair.Rampage != RampageState.Asleep) return;
        lair.RampageTick = Math.Min(lair.RampageTick, _sim.Tick + RouseSeconds * Simulation.TicksPerSecond);
    }

    /// <summary>
    /// Match setup, after everything else is placed: the roaming bosses' lairs (<see cref="LairDef.Rampage"/>), each
    /// monster's <see cref="LairDef.Count"/> of them on the map whatever its size (none on a map too small for any of its
    /// biome's lairs), spread as <see cref="PlaceWild()"/> spreads the rest and <see cref="WildGap"/> from the herds too.
    /// Returns the lairs placed.
    /// </summary>
    public List<Lair> PlaceRoamers() => PlaceRoamers(dragons: false);

    /// <summary>
    /// Match setup, last of all: the dragons' lairs (<see cref="UnitDef.Dragon"/>), placed as <see cref="PlaceRoamers()"/>
    /// places the other roaming bosses but after every other lair, so the rest lie where they did before dragons came in.
    /// </summary>
    public List<Lair> PlaceDragons() => PlaceRoamers(dragons: true);

    private List<Lair> PlaceRoamers(bool dragons)
    {
        var placed = new List<Lair>();
        var monsters = _sim.Content.WildMonsters;
        long area = (long)World.SizeX * World.SizeZ;
        for (int k = 0; k < monsters.Count; k++)
        {
            var monster = monsters[k];
            var def = monster.Lair!;
            if (def.Rampage == null || (monster.Dragon != null) != dragons || WildCount(def.Count, area) == 0) continue;
            var rng = new DeterministicRandom(_sim.Seed ^ 0x6D7A12C5UL ^ (ulong)(k + 1) * 0x9E3779B97F4A7C15UL);
            for (int n = 0; n < def.Count; n++)
            for (int t = 0; t < WildTries; t++)
            {
                int x = rng.Range(0, World.SizeX), z = rng.Range(0, World.SizeZ);
                if (_sim.Map.BiomeAt(x, z) != def.Biome || !WildSiteFits(x, z) || NearHerd(x, z)) continue;
                if (Place(monster, x, z) is { } lair) placed.Add(lair);
                break;
            }
        }
        return placed;
    }

    /// <summary>Once a second for a roaming boss's lair: drives its rampage (see the top of this file).</summary>
    private void Rampage(Lair lair)
    {
        var rampage = lair.Monster.Lair!.Rampage!;
        var u = U;
        long tick = _sim.Tick;
        int lead = u.IndexOf(lair.PackIds[0]);
        int x = u.X[lead].FloorToInt(), z = u.Z[lead].FloorToInt();
        switch (lair.Rampage)
        {
            case RampageState.Asleep or RampageState.Resting:
                if (tick < lair.RampageTick) return;
                foreach (int id in lair.PackIds)
                    if (u.Target[u.IndexOf(id)] != 0) return; // fighting at its den: not now
                var target = NextTown(lair);
                if (target == null)
                {
                    lair.RampageTick = tick + rampage.RestTicks; // nobody to go after: it sleeps on
                    return;
                }
                lair.Rampage = RampageState.Marching;
                lair.RampagePlayer = target.Owner;
                lair.RampageTarget = target.Id;
                lair.RampageTick = tick + rampage.GiveUpTicks;
                March(lair, target);
                _sim.Events.BossRampage(target.Owner, target, lair);
                return;

            case RampageState.Marching:
            {
                var b = TownTarget(lair);
                if (b == null)
                {
                    // Its storage is down or taken: the same player's next storage, or home.
                    b = StorageNearest(x, z, lair.RampagePlayer);
                    lair.RampageTarget = b?.Id ?? 0;
                }
                if (b == null || tick >= lair.RampageTick)
                {
                    GoHome(lair);
                    return;
                }
                if (b.ColumnDistance(x, z) <= ArriveReach)
                {
                    lair.Rampage = RampageState.Ravaging;
                    lair.RampageTick = tick + rampage.StayTicks;
                    lair.Rampages++;
                    Smash(lair, b);
                    return;
                }
                // Its march was spent on a fight: it goes on.
                _rampagers.Clear();
                foreach (int id in lair.PackIds)
                {
                    int i = u.IndexOf(id);
                    if (u.Target[i] == 0 && u.TargetBuilding[i] == 0 && u.Order[i] == UnitOrder.Idle) _rampagers.Add(id);
                }
                if (_rampagers.Count > 0) _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, _rampagers.ToArray(), Mid(b).X, Mid(b).Z));
                return;
            }

            case RampageState.Ravaging:
            {
                if (tick >= lair.RampageTick)
                {
                    GoHome(lair);
                    return;
                }
                var b = TownTarget(lair);
                if (b == null)
                {
                    b = BuildingNear(x, z, lair.RampagePlayer, RavageRange);
                    lair.RampageTarget = b?.Id ?? 0;
                    if (b == null)
                    {
                        GoHome(lair); // nothing left standing round it
                        return;
                    }
                }
                Smash(lair, b);
                return;
            }

            case RampageState.Returning:
            {
                if (IntMath.Distance(x, z, lair.X, lair.Z) <= RestReach)
                {
                    lair.Rampage = RampageState.Resting;
                    lair.RampageTick = tick + rampage.RestTicks;
                    lair.RampageTarget = 0;
                    return;
                }
                _rampagers.Clear();
                foreach (int id in lair.PackIds)
                {
                    int i = u.IndexOf(id);
                    if (u.Target[i] == 0 && u.TargetBuilding[i] == 0 && u.Order[i] == UnitOrder.Idle) _rampagers.Add(id);
                }
                if (_rampagers.Count > 0) _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, _rampagers.ToArray(), lair.X, lair.Z));
                return;
            }
        }
    }

    /// <summary>
    /// The storage the boss sets out for next: the first time the one nearest its den, after that the one nearest it of
    /// the next player after the last it went for (in player order, round again) who has one; null if nobody has one.
    /// </summary>
    private Building? NextTown(Lair lair)
    {
        int lead = U.IndexOf(lair.PackIds[0]);
        int x = U.X[lead].FloorToInt(), z = U.Z[lead].FloorToInt();
        if (lair.Monster.Dragon != null && lair.Thief < 0 && RichestTown(lair, x, z) is { } hoard) return hoard;
        // A nemesis comes back for the player who hurt it most (NemesisSystem.cs).
        if (_sim.Nemeses.GrudgeOf(lead) is var grudge and >= 0 && StorageNearest(x, z, grudge) is { } owed) return owed;
        if (lair.RampagePlayer < 0) return StorageNearest(lair.X, lair.Z, -1);
        for (int k = 1; k <= Simulation.WildPlayer; k++)
        {
            int p = (lair.RampagePlayer + k) % Simulation.WildPlayer;
            if (StorageNearest(x, z, p) is { } b) return b;
        }
        return null;
    }

    /// <summary>The storage of the player's (any player's for -1) nearest (x, z), ties to the lowest id, or null.</summary>
    private Building? StorageNearest(int x, int z, int player)
    {
        Building? best = null;
        long bestD = long.MaxValue;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner < 0 || b.Owner >= Simulation.WildPlayer || (player >= 0 && b.Owner != player)) continue;
            if (!b.Active || !b.Def.Storage) continue;
            long d = b.CentreDistance2(x, z);
            if (d < bestD || (d == bestD && best != null && b.Id < best.Id)) (bestD, best) = (d, b);
        }
        return best;
    }

    /// <summary>The player's building nearest (x, z) within <paramref name="range"/> columns of its footprint, ties to the lowest id, or null.</summary>
    private Building? BuildingNear(int x, int z, int player, int range)
    {
        Building? best = null;
        long bestD = long.MaxValue;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner != player || b.ColumnDistance(x, z) > range) continue;
            long d = b.CentreDistance2(x, z);
            if (d < bestD || (d == bestD && best != null && b.Id < best.Id)) (bestD, best) = (d, b);
        }
        return best;
    }

    /// <summary>The building the boss is going for or smashing, if it still stands and is still that player's; else null.</summary>
    private Building? TownTarget(Lair lair)
    {
        var b = lair.RampageTarget != 0 ? _sim.Buildings.Get(lair.RampageTarget) : null;
        return b != null && b.Owner == lair.RampagePlayer ? b : null;
    }

    private static (int X, int Z) Mid(Building b) => (b.X + b.Def.SizeX / 2, b.Z + b.Def.SizeZ / 2);

    private void March(Lair lair, Building b) =>
        _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, lair.PackIds.ToArray(), Mid(b).X, Mid(b).Z));

    /// <summary>Those of the pack not fighting a unit nor battering it already batter building b.</summary>
    private void Smash(Lair lair, Building b)
    {
        var u = U;
        _rampagers.Clear();
        foreach (int id in lair.PackIds)
        {
            int i = u.IndexOf(id);
            if (u.Target[i] == 0 && u.TargetBuilding[i] != b.Id) _rampagers.Add(id);
        }
        if (_rampagers.Count > 0) _sim.Issue(new AttackBuildingCommand(Simulation.WildPlayer, _rampagers.ToArray(), b.Id));
    }

    /// <summary>The boss is done with this town (or gave up on it): it heads home, fighting on the way.</summary>
    private void GoHome(Lair lair)
    {
        lair.Rampage = RampageState.Returning;
        lair.RampageTarget = 0;
        _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, lair.PackIds.ToArray(), lair.X, lair.Z));
    }
}
