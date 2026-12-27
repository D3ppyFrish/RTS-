using Rts.Sim.Economy;

namespace Rts.Sim.Units;

// Armies against the witch covens (see MonsterSystem.Covens.cs and "Witch covens" in docs/rules.md). An army clearing the
// lairs takes on a coven brewing a curse on its player before any other lair in reach, even one it has not seen (the
// player was told where it is), to break the ritual (LairToClear). An army defending the towns, with every town clear,
// marches out on a coven brewing a curse on its player within CovenReach of its post and comes back once the ritual is
// over, broken or cast (CovenThreat).
public sealed partial class ArmySystem
{
    /// <summary>How far from its post (columns) an army defending the towns goes to break a coven's ritual.</summary>
    public const int CovenReach = 80;

    /// <summary>
    /// For an army defending the towns with every town clear: a coven brewing a curse on the player whose cauldron is within
    /// <see cref="CovenReach"/> of the army's post (the nearest its main body, ties to the lower id), as the player's town
    /// hall nearest it and the witch nearest the main body to march at; null with none.
    /// </summary>
    private (Building Hall, int Raider)? CovenThreat(Army a)
    {
        var u = U;
        Lair? coven = null;
        long covenD = long.MaxValue;
        foreach (var lair in _sim.Monsters.Lairs)
        {
            if (!_sim.Monsters.BrewsAgainst(lair, a.Owner) || Far(lair.X, lair.Z, a.X, a.Z, CovenReach)) continue;
            long d = Dist2(lair.X, lair.Z, a.PosX, a.PosZ);
            if (d > covenD || d == covenD && coven != null && lair.Id > coven.Id) continue;
            (coven, covenD) = (lair, d);
        }
        if (coven == null) return null;
        int witch = -1;
        long witchD = long.MaxValue;
        foreach (int id in coven.Pack)
        {
            int i = u.IndexOf(id);
            if (i < 0 || u.Hp[i] <= 0) continue;
            long d = Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), a.PosX, a.PosZ);
            if (d > witchD || d == witchD && id > u.Id[witch]) continue;
            (witch, witchD) = (i, d);
        }
        Building? hall = null;
        long hallD = long.MaxValue;
        foreach (var b in _sim.Buildings.All)
        {
            if (!b.Active || b.Owner != a.Owner || b.Def.Kind != BuildingKind.TownHall) continue;
            long d = b.CentreDistance2(coven.X, coven.Z);
            if (d < hallD || d == hallD && hall != null && b.Id < hall.Id) (hall, hallD) = (b, d);
        }
        return witch < 0 || hall == null ? null : (hall, witch);
    }
}
