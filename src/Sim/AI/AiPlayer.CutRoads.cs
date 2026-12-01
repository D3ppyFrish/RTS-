using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Cut roads (Clan Kage's road cutters, see "Clan Kage" in docs/rules.md), at the smart levels (Easy and up). A wave out
// against a rival with a ready cutter in it that is not fighting looks for a rival road it sees within CutLook columns of
// that cutter: a road column within CutRoadNear columns of a building of a rival's it knows of (so its supply roads, not
// the open country's) and further than that from every building of its own, where a cut would tear up at least
// CutRoadLeast road blocks and no rival soldier it sees stands within the cut's guard and 2. It sends that one cutter to
// the column where a cut tears up the most, then the nearest. The rest of the wave goes on; the cutter is left to it (the
// wave's orders pass it by) until the cut is done, it is called off, or CutGiveUpTicks pass. One cutter out at a time.
public sealed partial class AiPlayer
{
    /// <summary>Furthest (columns) a cutter of the wave may be from a road to be sent to cut it.</summary>
    public const int CutLook = 16;

    /// <summary>Columns from a rival's building within which a road is the rival's to cut.</summary>
    public const int CutRoadNear = 12;

    /// <summary>Fewest road blocks a cut must tear up to be worth sending a cutter for.</summary>
    public const int CutRoadLeast = 3;

    /// <summary>How long (ticks) a cut may take before the cutter gives up and goes back to the wave.</summary>
    public const int CutGiveUpTicks = 30 * Simulation.TicksPerSecond;

    private int _cutter;
    private long _cutSent;

    /// <summary>The cutter out tearing up a rival road for it now (by id), or 0.</summary>
    public int Cutter => _cutter;

    /// <summary>Cutters it has sent out (for the tests and the match runner's trace).</summary>
    public int CuttersSent { get; private set; }

    /// <summary>Follows its cutter, or sends one from the wave at a rival road worth cutting.</summary>
    private void CutRoads(Simulation sim, Action<Command> issue)
    {
        var u = sim.Units;
        var econ = sim.Economy;
        if (_cutter != 0)
        {
            int s = u.IndexOf(_cutter);
            bool over = s < 0 || u.Job[s] != UnitJob.CutRoad || sim.Tick - _cutSent > CutGiveUpTicks;
            if (!over) return;
            Note(sim, s >= 0 && u.CutWait[s] > 0 ? "its cutter tore up a road" : "its cutter gives up");
            if (s >= 0 && u.Job[s] == UnitJob.CutRoad) issue(new StopCommand(Player, new[] { _cutter }));
            _cutter = 0;
            return;
        }
        if (_waveLair != 0 || _wave.Count == 0) return;
        var free = NotFighting(sim, _wave);
        free.RemoveAll(id => !econ.ReadyToCutRoads(u.IndexOf(id)) || _raidParty.Contains(id) || id == _saboteur);
        if (free.Count == 0) return;

        // The buildings that say whose a road is: the rivals' it knows of, and its own.
        List<Building>? rivals = null, own = null;
        foreach (var b in sim.Buildings.All)
        {
            if (b.Owner == Player) (own ??= new()).Add(b);
            else if (Rival(b.Owner) && !sim.Vision.HiddenFrom(Player, b)) (rivals ??= new()).Add(b);
        }
        if (rivals == null) return;

        int guard = sim.Content.Combat.CutRoads.Guard + 2;
        int bestId = 0, bestX = 0, bestZ = 0, bestCount = 0;
        long bestD = long.MaxValue;
        var w = sim.World;
        foreach (int id in free)
        {
            int i = u.IndexOf(id);
            int ux = u.X[i].FloorToInt(), uz = u.Z[i].FloorToInt();
            for (int z = uz - CutLook; z <= uz + CutLook; z++)
            for (int x = ux - CutLook; x <= ux + CutLook; x++)
            {
                if (!w.InBounds(x, 0, z)) continue;
                int y = econ.RoadLevel(x, z, u.Y[i], 8);
                if (y < 0 || !sim.Vision.Sees(Player, x, z)) continue;
                long d = Dist2(ux, uz, x, z);
                if (d > (long)CutLook * CutLook) continue;
                if (!Near(rivals, x, z) || Near(own, x, z)) continue;
                int count = econ.RoadsAround(x, z, y);
                if (count < CutRoadLeast || count < bestCount || count == bestCount && d >= bestD) continue;
                if (NearestEnemy(sim, x, z, guard, soldiersOnly: true) >= 0) continue;
                (bestId, bestX, bestZ, bestCount, bestD) = (id, x, z, count, d);
            }
        }
        if (bestId == 0) return;
        _cutter = bestId;
        _cutSent = sim.Tick;
        CuttersSent++;
        issue(new CutRoadCommand(Player, new[] { bestId }, bestX, bestZ));
        Note(sim, $"sends a cutter to tear up the road at {bestX},{bestZ}");
    }

    /// <summary>True if one of the buildings stands within <see cref="CutRoadNear"/> columns of column (x, z).</summary>
    private static bool Near(List<Building>? buildings, int x, int z)
    {
        if (buildings == null) return false;
        foreach (var b in buildings)
            if (b.ColumnDistance(x, z) <= CutRoadNear) return true;
        return false;
    }
}
