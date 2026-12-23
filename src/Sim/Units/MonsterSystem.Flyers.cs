using System;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>
/// The wild flyers' lairs (the harpies' eyries; how they fly is in <c>UnitMovement.Flight.cs</c>, how they fight in
/// <c>CombatSystem.Flight.cs</c>). An eyrie is put on high ground (<see cref="LairDef.Perch"/>): from where it would go, it
/// climbs to the highest ground within <see cref="PerchRadius"/>, again and again until it is on top. A harpy that strikes
/// a worker or a cart carrying goods (<see cref="FlightDef.Snatch"/>) snatches up to its lair's raid's
/// <see cref="RaidDef.Carry"/> of the load and flies it home to the hoard as a raider does (see <c>MonsterSystem.Raids.cs</c>):
/// shoot it down on the way to get the load back.
/// </summary>
public sealed partial class MonsterSystem
{
    /// <summary>Columns round an eyrie (see <see cref="LairDef.Perch"/>) whose ground it climbs to, each step up.</summary>
    public const int PerchRadius = 6;
    /// <summary>Most steps up an eyrie climbs from where it would be put.</summary>
    private const int PerchClimbs = 8;

    /// <summary>
    /// Moves (x, z) up onto the highest ground near it, in the biome: the highest column within <see cref="PerchRadius"/>
    /// (ties to the first, row by row), again until no higher ground is near. True if the top still fits a lair (and, for
    /// a raiding lair put for start <paramref name="aim"/>, is still in its reach).
    /// </summary>
    private bool Perch(ref int x, ref int z, Biome biome, int aim, RaidDef? raid)
    {
        for (int step = 0; step < PerchClimbs; step++)
        {
            int best = Walk.GroundLevel(World, x, z), bx = x, bz = z;
            for (int dz = -PerchRadius; dz <= PerchRadius; dz++)
            for (int dx = -PerchRadius; dx <= PerchRadius; dx++)
            {
                int cx = x + dx, cz = z + dz;
                if (!World.InBounds(cx, 0, cz) || _sim.Map.BiomeAt(cx, cz) != biome) continue;
                int y = Walk.GroundLevel(World, cx, cz);
                if (y > best) (best, bx, bz) = (y, cx, cz);
            }
            if (bx == x && bz == z) break;
            (x, z) = (bx, bz);
        }
        if (!WildSiteFits(x, z)) return false;
        return aim < 0 || raid == null || InRaidReach(x, z, aim, raid);
    }

    /// <summary>
    /// Wild flyer i has struck unit t: if it snatches (<see cref="FlightDef.Snatch"/>), carries nothing yet, and t is a
    /// worker or a cart with goods on it, it takes up to its lair's raid's carry of them and makes for home with them as a
    /// raider. True if it took any.
    /// </summary>
    internal bool Snatch(int i, int t)
    {
        var u = U;
        if (!IsWild(i) || u.Town[i] != 0 || t < 0 || u.CarryAmount[t] <= 0) return false;
        if (Def(t).Role is not (UnitRole.Worker or UnitRole.Hauler)) return false;
        int id = u.Id[i];
        foreach (var lair in _lairs)
        {
            if (lair.Cleared || lair.Monster.Lair!.Raid is not { } raid || !lair.PackIds.Contains(id)) continue;
            if (LoadOf(lair, id) >= 0) return false; // its claws are full
            int n = Math.Min(raid.Carry, u.CarryAmount[t]);
            var good = u.Carry[t];
            u.CarryAmount[t] -= n;
            lair.LoadList.Insert(~SearchLoad(lair, id), (id, good, n));
            if (!lair.RaiderIds.Contains(id)) lair.RaiderIds.Add(id);
            if (lair.RaidEnds == 0) lair.RaidEnds = _sim.Tick + raid.GiveUpTicks;
            lair.Snatched++;
            _sim.Issue(new MoveCommand(Simulation.WildPlayer, new[] { id }, lair.HomeX, lair.HomeZ, lair.HomeY));
            return true;
        }
        return false;
    }
}
