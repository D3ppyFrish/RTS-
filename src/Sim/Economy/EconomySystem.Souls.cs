using System;
using Rts.Sim.Content;

namespace Rts.Sim.Economy;

/// <summary>
/// The Gravebound's harvest of souls (see "The Gravebound" in docs/rules.md): a faction trait (<see cref="FactionDef.Souls"/>),
/// not a tech. Their soldiers are paid in souls, which are their mana (<see cref="PlayerEconomy.Mana"/>): the same pool their
/// spells spend, filled by the dying instead of by feeding a town.
/// <list type="bullet">
/// <item>Every unit that dies within <see cref="SoulRules.Reach"/> columns of one of a Gravebound player's living units or
/// finished buildings, whoever killed it and whoever it served (a rival's, the wild's, their own living workers), gives that
/// player <see cref="SoulRules.PerDeath"/> souls, a hero <see cref="SoulRules.Hero"/>. Only a body with life in it has a soul:
/// one that bleeds (not the dead themselves, a machine, a ship or a golem); an illusion fades and gives none.</item>
/// <item>Each finished town hall of theirs gives <see cref="SoulRules.Hall"/> every <see cref="SoulRules.HallTicks"/>: the old
/// graves under it, so a host that has not fought yet can still raise a few.</item>
/// </list>
/// Mana is part of the state hash, so the harvest is too.
/// </summary>
public sealed partial class EconomySystem
{
    /// <summary>Souls harvested from the dying since the match began, by every Gravebound player together.</summary>
    public long SoulsHarvested { get; private set; }

    /// <summary>Deaths that gave souls since the match began (once for each player who harvested it).</summary>
    public long SoulsReaped { get; private set; }

    /// <summary>The player's faction's harvest of souls, or null if it harvests none.</summary>
    public SoulRules? SoulsOf(int player) => (uint)player < Simulation.WildPlayer ? Faction(player).Souls : null;

    /// <summary>True if any player harvests souls (most matches have none, and skip the look).</summary>
    private bool AnySouls()
    {
        for (int p = 0; p < _players.Count && p < Simulation.WildPlayer; p++)
            if (Faction(p).Souls != null) return true;
        return false;
    }

    /// <summary>
    /// Unit <paramref name="dead"/> died (called before the dead are removed): each Gravebound player with a living unit or
    /// a finished building within reach of it harvests its soul.
    /// </summary>
    internal void HarvestSouls(int dead)
    {
        if (!AnySouls()) return;
        var u = U;
        var def = Content.Units[u.Def[dead]];
        if (!def.Bleeds || def.Undead || u.Illusion[dead] > 0) return;
        int x = u.X[dead].FloorToInt(), z = u.Z[dead].FloorToInt();
        for (int p = 0; p < _players.Count && p < Simulation.WildPlayer; p++)
        {
            if (Faction(p).Souls is not { } rules || !Near(p, dead, x, z, rules.Reach * (100 + ReapPercent(p)) / 100)) continue;
            int n = def.Hero ? rules.Hero : rules.PerDeath;
            if (n <= 0) continue;
            Player(p).Mana += n;
            Player(p).SoulsGathered += n;
            SoulsHarvested += n;
            SoulsReaped++;
        }
    }

    /// <summary>True if player p has a living unit (but <paramref name="dead"/>) or a finished building within reach of (x, z).</summary>
    private bool Near(int p, int dead, int x, int z, int reach)
    {
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            if (i == dead || u.Owner[i] != p || u.Hp[i] <= 0 || u.Illusion[i] > 0) continue;
            if (Math.Max(Math.Abs(u.X[i].FloorToInt() - x), Math.Abs(u.Z[i].FloorToInt() - z)) <= reach) return true;
        }
        foreach (var b in Buildings.All)
            if (b.Owner == p && b.Active && b.ColumnDistance(x, z) <= reach) return true;
        return false;
    }

    /// <summary>Every tick: each finished town hall of a Gravebound player's gives its souls when its time comes.</summary>
    private void StepSouls()
    {
        if (!AnySouls()) return;
        foreach (var b in Buildings.All)
        {
            if (b.Def.Kind != BuildingKind.TownHall || !b.Active || SoulsOf(b.Owner) is not { Hall: > 0 } rules) continue;
            if (_sim.Tick % rules.HallTicks != 0) continue;
            Player(b.Owner).Mana += rules.Hall;
            Player(b.Owner).SoulsGathered += rules.Hall;
        }
    }
}
