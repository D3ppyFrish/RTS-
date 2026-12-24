using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Sim.AI;

// The Elves' Wildwood queen at home (UnitDef.Greening: trees spring up round her while she stands still). From Normal up,
// while its wood is below GroveWoodPlenty and no enemy is near its town (for Hard, none for AlarmTicks), its queen does
// not wait at the rally point: she stands at a spot by the town (QueenSpot: between QueenFrom and QueenTo columns from
// its town hall, clear of its wall line, its quarry, lairs and the Heartscar, with the most room for trees, farthest from
// the enemy among those) and the wood springs up round her for its wood cutters, who find the trees by themselves. She is kept out of the soldiers at home while she does, so she neither rallies nor goes out with a wave;
// once wood is plentiful again, or enemies come, she is a soldier like any other, fighting (and growing a wood round
// her people wherever she stops) as every hero does.
public sealed partial class AiPlayer
{
    /// <summary>Ticks between looks for a new spot for the queen's grove: 2 minutes.</summary>
    public const int QueenSpotTicks = 2 * 60 * Tps;

    /// <summary>The queen standing at the grove by the town now (0 if none), and the times she was sent there.</summary>
    public int QueenTending { get; private set; }
    public int QueenGroves { get; private set; }

    /// <summary>True if unit (id) is out with a hunting, ruin or delving party or a garrison: the queen there is left to it.</summary>
    private bool InParty(int id)
    {
        if (_huntParty.Contains(id) || _ruinParty.Contains(id) || _delveParty.Contains(id)) return true;
        foreach (var g in _garrisons)
            if (g.Ids.Contains(id)) return true;
        return false;
    }

    private (int X, int Z)? _queenSpot;
    private long _queenSpotAt;

    /// <summary>
    /// From Normal up: the queen among those at home goes to (or stays at) her grove spot by the town while its wood is
    /// short and it is at peace; she is then taken out of <paramref name="home"/> (see the top of this file).
    /// </summary>
    private void QueenGrove(Simulation sim, Building hall, List<int> home, Action<Command> issue)
    {
        int tending = QueenTending;
        QueenTending = 0;
        if (!Skilled || !hall.Active) return;
        var u = sim.Units;
        int queen = -1;
        foreach (int id in home)
        {
            int i = u.IndexOf(id);
            if (i >= 0 && sim.Content.Units[u.Def[i]].Greening != null && !InParty(id)) queen = i;
        }
        // At her grove she may stand beyond the town's reach and so not be counted at home: she is still tending it.
        if (queen < 0 && tending != 0 && u.IndexOf(tending) is var wi and >= 0 && u.Hp[wi] > 0 && !InParty(tending)) queen = wi;
        if (queen < 0 || u.Aboard[queen] != 0 || u.Job[queen] != UnitJob.None || u.Rout[queen] > 0) return;
        if (sim.Economy.Stock(Player, Good.Wood) >= GroveWoodPlenty || (Hard && sim.Tick - _alarm <= AlarmTicks)) return;
        var (hx, hz) = Middle(hall);
        if (NearestEnemy(sim, hx, hz, DefendRadius, soldiersOnly: false) >= 0) return;
        if (u.Hp[queen] * 100 < sim.Content.Units[u.Def[queen]].MaxHp * 50) return; // hurt: home to mend first

        if (_queenSpot == null || sim.Tick >= _queenSpotAt)
        {
            _queenSpotAt = sim.Tick + QueenSpotTicks;
            var was = _queenSpot;
            _queenSpot = QueenSpot(sim, hx, hz);
            if (_queenSpot is var (nx, nz) && _queenSpot != was)
            {
                QueenGroves++;
                Note(sim, $"has its {sim.Content.Units[u.Def[queen]].Name.ToLowerInvariant()} grow the woods back at {nx},{nz}: wood is short");
            }
        }
        if (_queenSpot is not var (sx, sz)) return;
        int id0 = u.Id[queen];
        home.Remove(id0);
        QueenTending = id0;
        int qx = u.X[queen].FloorToInt(), qz = u.Z[queen].FloorToInt();
        bool there = Dist2(qx, qz, sx, sz) <= 2 * 2;
        bool headed = u.Order[queen] == UnitOrder.Move && Dist2(u.OrderX[queen], u.OrderZ[queen], sx, sz) <= 2 * 2;
        if (!there && !headed) issue(new MoveCommand(Player, new[] { id0 }, sx, sz));
    }
    /// <summary>Columns from the town hall's middle (nearest and farthest) where the queen grows the woods back.</summary>
    public const int QueenFrom = 14, QueenTo = 34;
    /// <summary>Fewest tree squares with room round a spot for the queen to be sent there.</summary>
    public const int QueenRoomLeast = 6;

    /// <summary>
    /// Where the queen stands to grow the woods back by the town hall's middle (hx, hz): the spot between
    /// <see cref="QueenFrom"/> and <see cref="QueenTo"/> columns out (every 4) with the most tree squares with room within
    /// her reach, at least <see cref="QueenRoomLeast"/>, clear of its wall line, quarry, lairs and the Heartscar; the
    /// farthest from the enemy town it knows of breaks ties. Null if there is none.
    /// </summary>
    private (int X, int Z)? QueenSpot(Simulation sim, int hx, int hz)
    {
        var w = sim.World;
        var g = sim.Content.Units.First(d => d.Greening != null).Greening!;
        int s = Math.Clamp(w.TreeScale, 1, Trees.MaxScale), r = g.Radius;
        var enemy = EnemyHall(sim, hx, hz);
        (int, int)? best = null;
        long bestScore = -1;
        for (int dz = -QueenTo; dz <= QueenTo; dz += 4)
        for (int dx = -QueenTo; dx <= QueenTo; dx += 4)
        {
            long d2 = (long)dx * dx + (long)dz * dz;
            if (d2 < (long)QueenFrom * QueenFrom || d2 > (long)QueenTo * QueenTo) continue;
            int cx = hx + dx, cz = hz + dz;
            if (cx - r < 2 || cz - r < 2 || cx + r > w.SizeX - 3 || cz + r > w.SizeZ - 3) continue;
            if (!ClearOfWall(cx - r, cz - r, cx + r, cz + r, 2)) continue;
            if (_quarry is var (qx1, qz1, qx2, qz2, _) && cx - r <= qx2 + 3 && cx + r >= qx1 - 3 && cz - r <= qz2 + 3 && cz + r >= qz1 - 3) continue;
            if (NearLair(sim, cx, cz) || KeepsOff(sim, cx - r, cz - r, cx + r, cz + r)) continue;
            int y = Walk.GroundLevel(w, cx, cz);
            if (!Walk.CanStand(w, cx, y, cz) || sim.Buildings.AtColumn(cx, cz) != null) continue;
            int room = 0;
            for (int sz = (cz - r) / s * s; sz <= cz + r; sz += s)
            for (int sx = (cx - r) / s * s; sx <= cx + r; sx += s)
            {
                long ex = sx - cx, ez = sz - cz;
                if (ex * ex + ez * ez > (long)r * r || ex * ex + ez * ez < 9) continue;
                int gy = Walk.GroundLevel(w, sx, sz);
                if (Math.Abs(gy - y) > 3 || sim.Buildings.AtColumn(sx, sz) != null) continue;
                var under = w.Get(sx, gy - 1, sz);
                if ((under == BlockType.Grass || under == BlockType.Soil) && w.Get(sx, gy, sz) == BlockType.Air) room++;
            }
            if (room < QueenRoomLeast) continue;
            long score = (long)room * 1_000_000 + (enemy is { } e ? Math.Min(999_999, Dist2(cx, cz, e.X, e.Z)) : 0);
            if (score > bestScore) (bestScore, best) = (score, (cx, cz));
        }
        return best;
    }
}
