using System;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// The watch bell (the Settlers' Watch bell, <see cref="Content.TechEffectType.TownBell"/>): a finished town hall of a
/// player with the tech rings its bell (<see cref="RingBellCommand"/>). Every worker of theirs within the bell's
/// <see cref="Content.TechEffect.Radius"/> columns of the hall is called to arms (<see cref="UnitStore.Called"/>) for its
/// <see cref="Content.TechEffect.Ticks"/>: it drops its job (keeping what it carries) and guards the hall as town guard
/// does (see <c>CombatSystem.Guard.cs</c>), going after the enemies its player sees in the town, and with nobody to fight
/// it gathers at the hall. While called, its blows deal the bell's <see cref="Content.TechEffect.Percent"/> more and it
/// does not break; a worker that was running away rallies. When the call ends, it stops where it is, and an automatic
/// worker goes back to work by itself. A worker the player gives another order to is no longer called. The hall's bell
/// then rests <see cref="Content.TechEffect.Wait"/> ticks, counted from the ringing (<see cref="Building.BellWait"/>).
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>True if the player can ring building b's bell now: they have the tech, it is their finished town hall and its bell rests not.</summary>
    public bool CanRing(int player, Building? b) =>
        b != null && b.Owner == player && b.Active && b.Def.Kind == BuildingKind.TownHall && b.BellWait == 0
        && _sim.Economy.TownBell(player) != null;

    /// <summary>True if unit i is a worker called to arms by a watch bell now.</summary>
    public bool CalledToArms(int i) => (uint)i < (uint)U.Count && U.Called[i] > 0;

    /// <summary>The player's workers called to arms by that hall's bell now.</summary>
    public int CalledCount(Building hall)
    {
        var u = U;
        int n = 0;
        for (int i = 0; i < u.Count; i++)
            if (u.Called[i] > 0 && u.GuardBuilding[i] == hall.Id && u.Owner[i] == hall.Owner) n++;
        return n;
    }

    /// <summary>The hall rings its bell: the player's workers near it are called to arms (see the top of this file).</summary>
    internal void Apply(RingBellCommand c)
    {
        var b = Buildings.Get(c.Building);
        if (!CanRing(c.PlayerId, b)) return;
        var bell = _sim.Economy.TownBell(c.PlayerId)!;
        b!.BellWait = bell.Wait;
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != c.PlayerId || u.Hp[i] <= 0 || u.Subdued[i] || u.Aboard[i] != 0) continue;
            var def = Def(i);
            if (def.Role != UnitRole.Worker || !def.CanAttack) continue;
            if (b.ColumnDistance(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) > bell.Radius) continue;
            if (u.Rout[i] > 0)
            {
                u.Rout[i] = 0; // the bell rallies a worker running away
                u.Morale[i] = Math.Max(u.Morale[i], RallyMorale);
            }
            u.ClearJob(i);
            u.ClearCombat(i);
            u.ClearFormation(i);
            u.Combat[i] = CombatOrder.Guard;
            u.GuardBuilding[i] = b.Id;
            u.Called[i] = bell.Ticks;
            Halt(i);
            Follow(i, now: true);
        }
    }

    /// <summary>
    /// Once a tick, before the units act: the halls' bells rest, and the calls to arms count down. A call ends when its
    /// time is up (the worker stops where it is) or once the worker no longer guards a hall (another order, the hall lost).
    /// </summary>
    private void StepBells()
    {
        foreach (var b in Buildings.All)
            if (b.BellWait > 0) b.BellWait--;
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Called[i] == 0) continue;
            if (u.Combat[i] != CombatOrder.Guard || u.GuardBuilding[i] == 0 || u.GuardUnit[i] != 0)
            {
                u.Called[i] = 0;
                continue;
            }
            if (--u.Called[i] > 0) continue;
            u.ClearCombat(i);
            Halt(i);
        }
    }

    /// <summary>Unit i's attack <paramref name="attack"/>, that many percent more while it is called to arms by its player's bell.</summary>
    private int Belled(int i, int attack) =>
        U.Called[i] > 0 && _sim.Economy.TownBell(U.Owner[i]) is { } bell ? attack * (100 + bell.Percent) / 100 : attack;
}
