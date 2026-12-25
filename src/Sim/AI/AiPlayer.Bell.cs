using System;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// The watch bell (the Settlers' Watch bell), at every level. When enemies it sees in its town (within the bell's reach of
// its town hall) are at least BellEnemies and outnumber its own soldiers there, it rings the hall's bell: its workers
// defend the town until the call ends, then go back to work.
public sealed partial class AiPlayer
{
    /// <summary>It rings the bell only for at least this many enemies in its town.</summary>
    public const int BellEnemies = 3;

    /// <summary>Rings its town hall's bell when the town is overrun (see the top of this file).</summary>
    private void Bell(Simulation sim, Building hall, Action<Command> issue)
    {
        var bell = sim.Economy.TownBell(Player);
        if (bell == null || !sim.Combat.CanRing(Player, hall)) return;
        var u = sim.Units;
        int enemies = 0, mine = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || u.Subdued[i] || u.Aboard[i] != 0 || u.Guise[i] != 0) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (!def.CanAttack || def.IsGame || def.Role is UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler) continue;
            if (hall.ColumnDistance(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) > bell.Radius) continue;
            int owner = u.Owner[i];
            if (owner == Player) mine++;
            else if ((owner == Simulation.WildPlayer ? u.Town[i] == 0 : Rival(owner)) && sim.Vision.SeesUnit(Player, i)) enemies++;
        }
        if (enemies < BellEnemies || enemies <= mine) return;
        issue(new RingBellCommand(Player, hall.Id));
        Note(sim, $"rings the watch bell: {enemies} enemies in its town against {mine} soldiers");
    }
}
