using System.Collections.Generic;
using Rts.Sim.Automation;
using Rts.Sim.Economy;

namespace Rts.Sim;

/// <summary>
/// Scout reports: once a second, each player hears of what their units came upon for the first time (one
/// <see cref="GameEventKind.Sighted"/> event each, see <see cref="Sighting"/>): a rival's town hall, a monster lair
/// that fights (the hydra's as a boss lair; not a herd of deer), a city-state town. What a player can see on the first look (their own start) is
/// known already and not reported. While any of a player's units explores (<see cref="ExploreCommand"/>), every
/// <see cref="SiteCheckTicks"/> the best town site the player knows of (see <see cref="TownSites"/>) is reported too,
/// if it lies at least <see cref="TownSites.SiteGap"/> columns from every site reported to them before.
/// Like the rest of the log it only tells: nothing in the simulation reads it, so it is not in the state hash.
/// </summary>
public sealed partial class EventLog
{
    /// <summary>How often (ticks) exploring scouts report the best town site they know of.</summary>
    public const int SiteCheckTicks = 10 * Simulation.TicksPerSecond;

    // What each player has heard of: player << 40 | kind << 32 | id, sorted.
    private readonly SortedSet<long> _sighted = new();
    // Town sites reported to each player (corner columns), in the order reported.
    private readonly List<(int Player, int X, int Z)> _sitesReported = new();
    private bool _sightingsPrimed;

    private static long SightKey(int player, Sighting kind, int id) => ((long)player << 40) | ((long)kind << 32) | (uint)id;

    /// <summary>True if the player has heard of (or saw from the start) the thing of this kind with this id.</summary>
    public bool HasSighted(int player, Sighting kind, int id) => _sighted.Contains(SightKey(player, kind, id));

    private void StepSightings()
    {
        bool prime = !_sightingsPrimed;
        if (!prime && _sim.Tick % Simulation.TicksPerSecond != 0) return;
        _sightingsPrimed = true;
        var vision = _sim.Vision;
        for (int player = 0; player < Simulation.WildPlayer; player++)
        {
            if (!Plays(player)) continue;
            foreach (var b in _sim.Buildings.All)
            {
                if (b.Def.Kind != BuildingKind.TownHall || b.Planned || (uint)b.Owner >= Simulation.WildPlayer) continue;
                if (b.Owner == player || !_sim.Truces.Hostile(player, b.Owner)) continue;
                int x = b.X + b.Def.SizeX / 2, z = b.Z + b.Def.SizeZ / 2;
                if (vision.At(player, x, z) == Sight.Unseen || vision.HiddenFrom(player, b)) continue;
                Report(player, Sighting.EnemyTown, b.Id, x, b.Y, z, b.Def.Index, prime);
            }
            foreach (var l in _sim.Monsters.Lairs)
            {
                if (l.Cleared || l.Used || !l.Monster.CanAttack || l.Monster.Lair is { Vault: true } || vision.At(player, l.X, l.Z) == Sight.Unseen) continue;
                var kind = l.Monster.Lair?.Rampage != null ? Sighting.BossLair : Sighting.Lair;
                Report(player, kind, l.Id, l.X, l.Y, l.Z, l.Monster.Index, prime);
            }
            foreach (var t in _sim.Cities.Towns)
            {
                if (t.Holder == player || vision.At(player, t.X, t.Z) == Sight.Unseen) continue;
                Report(player, Sighting.CityState, t.Id, t.X, t.Y, t.Z, t.Def.Index, prime);
            }
            if (!prime && _sim.Tick % SiteCheckTicks == 0 && Exploring(player)) ReportSite(player);
        }
    }

    private void Report(int player, Sighting kind, int id, int x, int y, int z, int def, bool quiet)
    {
        if (!_sighted.Add(SightKey(player, kind, id)) || quiet) return;
        Add(player, GameEventKind.Sighted, x, y, z, id, def, (int)kind);
    }

    /// <summary>The best town site the player knows of, if it is new to them.</summary>
    private void ReportSite(int player)
    {
        var best = TownSites.Best(_sim, player, 1);
        if (best.Count == 0) return;
        var site = best[0];
        foreach (var (p, x, z) in _sitesReported)
            if (p == player && System.Math.Abs(x - site.X) < TownSites.SiteGap && System.Math.Abs(z - site.Z) < TownSites.SiteGap) return;
        _sitesReported.Add((player, site.X, site.Z));
        var hall = _sim.Content.Building("town_hall");
        var (mx, mz, my) = _sim.StandingGoal(site.X + hall.SizeX / 2, site.Z + hall.SizeZ / 2, -1);
        Add(player, GameEventKind.Sighted, mx, my, mz, site.Score, -1, (int)Sighting.TownSite);
    }

    /// <summary>True if the player has a unit or a building on the map.</summary>
    private bool Plays(int player)
    {
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == player) return true;
        foreach (var b in _sim.Buildings.All)
            if (b.Owner == player) return true;
        return false;
    }

    /// <summary>True if one of the player's units is exploring.</summary>
    private bool Exploring(int player)
    {
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == player && u.Combat[i] == Units.CombatOrder.Explore) return true;
        return false;
    }
}
