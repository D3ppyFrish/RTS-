using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Automation;

/// <summary>
/// One of a player's towns as the empire panel shows it (issue #328, see <see cref="AutomationSystem.Towns"/>):
/// its town hall and governor, the people and housing in it, the food in its stores, and what it is building
/// and training.
/// </summary>
public sealed record TownReport(
    Building Hall,
    GovernorFocus Focus,
    GovernorMode Mode,
    int People,
    int Housing,
    int Food,
    IReadOnlyList<BuildingDef> Sites,
    BuildingDef? Upgrading,
    IReadOnlyList<UnitDef> Training);

/// <summary>
/// The empire (issue #328): every town of a player's, and a governor for each new one.
///
/// A town is a finished town hall of the player's. Everything of theirs within <see cref="GovernFar"/> columns
/// of a hall belongs to that town; something in reach of two halls belongs to the nearer (the lower id when
/// both are as near). The player chooses where new towns go (the governor never founds one), and a town hall
/// they finish building gets a governor of its own (<see cref="GovernorFocus.Growth"/>, mode
/// <see cref="GovernorMode.On"/>) when they already have a governor in another town hall: a player who runs
/// their towns themselves, as computer players do, gets none.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>The focus a newly built town hall's governor starts with.</summary>
    public const GovernorFocus NewTownFocus = GovernorFocus.Growth;

    /// <summary>A town hall of the player's was just finished: it gets a governor if they govern another town (see above).</summary>
    internal void HallBuilt(Building hall)
    {
        if (hall.Def.Kind != BuildingKind.TownHall || hall.Governor != GovernorFocus.None) return;
        bool governs = false;
        foreach (var b in Buildings.All)
            if (b != hall && b.Owner == hall.Owner && b.Def.Kind == BuildingKind.TownHall && b.Governor != GovernorFocus.None)
            {
                governs = true;
                break;
            }
        if (!governs) return;
        hall.Governor = NewTownFocus;
        hall.GovernorMode = GovernorMode.On;
    }

    /// <summary>The player's towns, one for each finished town hall of theirs, in hall id order (see above).</summary>
    public List<TownReport> Towns(int player)
    {
        var halls = new List<Building>();
        foreach (var b in Buildings.All)
            if (b.Owner == player && b.Def.Kind == BuildingKind.TownHall && b.Active) halls.Add(b);
        int n = halls.Count;
        var people = new int[n];
        var housing = new int[n];
        var food = new int[n];
        var sites = new List<BuildingDef>[n];
        var training = new List<UnitDef>[n];
        for (int k = 0; k < n; k++)
        {
            sites[k] = new List<BuildingDef>();
            training[k] = new List<UnitDef>();
        }
        if (n == 0) return new List<TownReport>();

        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != player || u.Town[i] != 0 || u.Illusion[i] != 0) continue;
            int k = TownOf(halls, u.X[i].FloorToInt(), u.Z[i].FloorToInt());
            if (k >= 0) people[k]++;
        }
        foreach (var b in Buildings.All)
        {
            if (b.Owner != player || b.Planned) continue;
            int k = TownOf(halls, (b.X + b.MaxX) / 2, (b.Z + b.MaxZ) / 2);
            if (k < 0) continue;
            if (b.State == BuildingState.Site)
            {
                sites[k].Add(b.Def);
                continue;
            }
            if (!b.Active) continue;
            housing[k] += Economy.HousingOf(b);
            if (b.Def.Storage) food[k] += b.Stock[(int)Good.Food];
            foreach (int q in b.Queue) training[k].Add(_sim.Content.Units[q]);
        }

        var towns = new List<TownReport>(n);
        for (int k = 0; k < n; k++)
        {
            var h = halls[k];
            towns.Add(new TownReport(h, h.Governor, h.GovernorMode, people[k], housing[k], food[k], sites[k], h.Upgrade, training[k]));
        }
        return towns;
    }

    /// <summary>The index in <paramref name="halls"/> of the town (x, z) belongs to, or -1 for none.</summary>
    private static int TownOf(List<Building> halls, int x, int z)
    {
        long reach = 4L * GovernFar * GovernFar;
        int best = -1;
        long bestD = long.MaxValue;
        for (int k = 0; k < halls.Count; k++)
        {
            long d = halls[k].CentreDistance2(x, z);
            if (d <= reach && d < bestD)
            {
                best = k;
                bestD = d;
            }
        }
        return best;
    }
}
