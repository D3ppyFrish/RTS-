using System;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Befriending beasts (Friends of the wood, the Elves' tech, see MonsterSystem.Befriend.cs), from Normal up. Friends of the
// wood is in its tech order after the Elves' other techs (after Heartwood); it can research it once it has Beast lore. Once it has the tech, every
// MonsterSystem.AutoTicks it looks for the beast it would befriend (MonsterSystem.BeastToBefriend: the calm beast it
// sees nearest its town halls, with the food for it and BeastReserve more) and sends its nearest free worker to win it over. The beast then
// joins its soldiers as any tamed beast does. Its other work leaves a coaxing worker be (see Free).
public sealed partial class AiPlayer
{
    /// <summary>Food it keeps after paying for a beast: more than automatic workers keep, so its army is fed first.</summary>
    public const int BeastReserve = 200;

    /// <summary>Beasts it sent a worker to win over this match.</summary>
    public int BeastsSought { get; private set; }
    // When it next looks for a beast to befriend.
    private long _beastAt;

    /// <summary>A worker of its sent to befriend a beast, from Normal up (see the notes at the top).</summary>
    private void BeastStep(Simulation sim, Action<Command> issue)
    {
        if (!Skilled || sim.Tick < _beastAt || sim.Monsters.BefriendMost(Player) <= 0) return;
        _beastAt = sim.Tick + MonsterSystem.AutoTicks;
        int beast = sim.Monsters.BeastToBefriend(Player, BeastReserve);
        if (beast < 0) return;
        var u = sim.Units;
        int worker = -1;
        Fix64 best = Fix64.MaxValue;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != Player || !sim.Monsters.CanCoax(i) || u.Held[i] || u.CarryAmount[i] > 0) continue;
            int id = u.Id[i];
            if (_passMiners.Contains(id) || _masons.Contains(id) || id == _stonecutter || AtHall(id)) continue;
            Fix64 dx = u.X[i] - u.X[beast], dz = u.Z[i] - u.Z[beast];
            Fix64 d = dx * dx + dz * dz;
            if (d < best) { best = d; worker = i; }
        }
        if (worker < 0) return;
        BeastsSought++;
        Note(sim, $"sends a worker to win over a {sim.Content.Units[u.Def[beast]].Name.ToLowerInvariant()}");
        issue(new BefriendCommand(Player, new[] { u.Id[worker] }, u.Id[beast]));
    }

    /// <summary>True if its worker i is free for other work: not winning a beast over.</summary>
    private static bool Free(Simulation sim, int i) => !sim.Monsters.Coaxes(sim.Units.Id[i]);
}
