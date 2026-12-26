using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Befriending beasts (Friends of the wood, the Elves' tech, see MonsterSystem.Befriend.cs), from Normal up. Friends of the
// wood is in its tech order after the Elves' other techs (after Heartwood). Once it has the tech, every
// MonsterSystem.AutoTicks it looks for the beast it would befriend (MonsterSystem.BeastToBefriend: the calm beast it sees
// nearest its town halls, with the food for it and BeastReserve more) and sends its nearest druid at home (one in no wave,
// on no errand) to win it over, while no enemy is near the town hall. The druid is kept out of the soldiers at home until
// it is done, so no other order calls it off. The beast then joins its soldiers as any tamed beast does.
public sealed partial class AiPlayer
{
    /// <summary>Food it keeps after paying for a beast: more than automatic befriending keeps, so its army is fed first.</summary>
    public const int BeastReserve = 200;

    /// <summary>Beasts it sent a druid to win over this match.</summary>
    public int BeastsSought { get; private set; }
    // When it next looks for a beast to befriend, and the druid it sent (an id, 0 for none).
    private long _beastAt;
    private int _beastDruid;

    /// <summary>A druid at home sent to befriend a beast, from Normal up (see the notes at the top).</summary>
    private void BeastStep(Simulation sim, Building hall, List<int> home, Action<Command> issue)
    {
        if (_beastDruid != 0)
        {
            if (sim.Units.Exists(_beastDruid) && sim.Monsters.CoaxingBy(_beastDruid) != null) home.Remove(_beastDruid);
            else _beastDruid = 0;
        }
        if (!Skilled || !hall.Active || _beastDruid != 0 || sim.Tick < _beastAt || sim.Monsters.BefriendMost(Player) <= 0) return;
        _beastAt = sim.Tick + MonsterSystem.AutoTicks;
        var (hx, hz) = Middle(hall);
        if (NearestEnemy(sim, hx, hz, DefendRadius, soldiersOnly: true) >= 0) return;
        int beast = sim.Monsters.BeastToBefriend(Player, BeastReserve);
        if (beast < 0) return;
        var u = sim.Units;
        int druid = -1;
        Fix64 best = Fix64.MaxValue;
        foreach (int id in home)
        {
            int i = u.IndexOf(id);
            if (i < 0 || !sim.Monsters.CanCoax(i) || u.Job[i] != UnitJob.None || sim.Spells.Casting(id) || _mending.Contains(id)) continue;
            Fix64 dx = u.X[i] - u.X[beast], dz = u.Z[i] - u.Z[beast];
            Fix64 d = dx * dx + dz * dz;
            if (d < best) { best = d; druid = i; }
        }
        if (druid < 0) return;
        BeastsSought++;
        _beastDruid = u.Id[druid];
        home.Remove(_beastDruid);
        Note(sim, $"sends a druid to win over a {sim.Content.Units[u.Def[beast]].Name.ToLowerInvariant()}");
        issue(new BefriendCommand(Player, new[] { _beastDruid }, u.Id[beast]));
    }
}
