using System;
using System.Collections.Generic;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Skinchangers (MonsterSystem.Skinchangers.cs), at every level. A skinchanger in disguise looks like one of its own
// workers: it does not know one from the rest (it is left out of the raiders it fights, AiPlayer.Raided.cs), but when
// mischief is done in its town it sends up to SearchParty of its idle soldiers to where the skinchanger goes next (the
// storehouse it means to rob, once it has wrecked a workshop; else the spot), once for each act; soldiers standing by the
// storehouse catch it in the act of robbing it, and once unmasked it is a raider like any other.
public sealed partial class AiPlayer
{
    /// <summary>How many soldiers it sends to look where mischief was done.</summary>
    public const int SearchParty = 3;
    /// <summary>How long after mischief (ticks) it still sends soldiers to look.</summary>
    public const int SearchFresh = 20 * Simulation.TicksPerSecond;

    // The tick of the last mischief it sent soldiers to look at.
    private long _searchedMischief = -1;

    /// <summary>Sends soldiers to where mischief was done in its town (see the top of this file).</summary>
    private void SearchForSkinchangers(Simulation sim, Action<Command> issue)
    {
        if (sim.Monsters.LastMischief(Player, SearchFresh) is not var (x, z, tick) || tick == _searchedMischief) return;
        _searchedMischief = tick;
        var u = sim.Units;
        var near = new List<(long D, int Id)>();
        foreach (int id in Soldiers(sim))
        {
            int i = u.IndexOf(id);
            if (i < 0 || u.Order[i] != UnitOrder.Idle || u.Target[i] != 0 || sim.Armies.Of(id) != null) continue;
            if (sim.Content.Units[u.Def[i]].Machine) continue;
            long dx = u.X[i].FloorToInt() - x, dz = u.Z[i].FloorToInt() - z;
            near.Add((dx * dx + dz * dz, id));
        }
        if (near.Count == 0) return;
        near.Sort();
        int n = Math.Min(SearchParty, near.Count);
        var ids = new int[n];
        for (int k = 0; k < n; k++) ids[k] = near[k].Id;
        issue(new AttackMoveCommand(Player, ids, x, z));
        Note(sim, $"sends {n} soldiers to {x},{z} to look for whoever did mischief in its town");
    }
}
