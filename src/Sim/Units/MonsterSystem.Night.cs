using System;

namespace Rts.Sim.Units;

/// <summary>
/// Night hunters (a lair with <see cref="LairDef.Hunt"/>, the werewolves; see "Night hunters" in docs/rules.md). With day
/// and night on, the pack keeps the hours of the moon:
/// <list type="bullet">
/// <item>By day it lies asleep at its den (<see cref="UnitStore.Asleep"/>, as under the Fey's enchanted sleep): it does not
/// stir for whoever walks past, so a den can be crept up on by day and the first blows struck at sleepers. Anything that
/// hurts one of the pack rouses all of it, and it guards its den as any pack does until it has had nobody to fight for
/// <see cref="RouseTicks"/>, then lies down again once all of it is home.</item>
/// <item>At dawn and dusk it is awake and guards its den.</item>
/// <item>By night it hunts: each of the pack with nothing to do goes after the unit nearest the den within the lair's
/// <see cref="LairDef.Hunt"/> blocks (and <see cref="HuntHeight"/> levels) that stands out of the light
/// (<see cref="Lights.Lit"/>: lanterns, lit buildings and lava). The pack shuns the light: one whose quarry steps into the
/// light breaks off and looks for other prey, so a town's lanterns are its shelter and a woodcutter out in the dark forest
/// is fair game. One further than <see cref="LairDef.Hunt"/> plus <see cref="LairDef.Leash"/> from the den goes home.</item>
/// </list>
/// With day and night off the pack guards its den as any pack does.
/// </summary>
public sealed partial class MonsterSystem
{
    /// <summary>Ticks a night-hunting pack roused by day stays awake once it has nobody to fight.</summary>
    public const int RouseTicks = 15 * Simulation.TicksPerSecond;
    /// <summary>Most levels between a night-hunting pack's den and a unit it hunts.</summary>
    public const int HuntHeight = 16;
    // Ticks of sleep a day-sleeping pack is given at each look, more than the looks are apart, so it sleeps on between them.
    private const int SleepTicks = GuardInterval * 2;

    /// <summary>
    /// The pack of a lair that hunts by night, by the time of day (see the top of this file). True if this look is done with
    /// it; false if it guards its den as any pack does.
    /// </summary>
    private bool KeepHours(Lair lair)
    {
        if (!_sim.DayNight) return false;
        var part = _sim.Conditions.Part;
        if (part == DayPart.Day) return Rest(lair);
        if (lair.Sleeping) WakePack(lair);
        if (part != DayPart.Night) return false;
        Hunt(lair);
        return true;
    }

    /// <summary>By day: a sleeping pack sleeps on unless one of it was hurt; an awake one lies down once it is home and calm.</summary>
    private bool Rest(Lair lair)
    {
        var u = U;
        long tick = _sim.Tick;
        if (lair.Sleeping)
        {
            bool roused = false;
            foreach (int id in lair.PackIds)
            {
                int i = u.IndexOf(id);
                if (u.Asleep[i] == 0 || u.Target[i] != 0) roused = true;
            }
            if (roused)
            {
                WakePack(lair);
                lair.RousedUntil = tick + RouseTicks;
                return false;
            }
            foreach (int id in lair.PackIds)
            {
                int i = u.IndexOf(id);
                u.Asleep[i] = Math.Max(u.Asleep[i], SleepTicks);
            }
            return true;
        }
        Fix64 home = Fix64.FromInt(HomeRadius * 2);
        bool calm = true;
        foreach (int id in lair.PackIds)
        {
            int i = u.IndexOf(id);
            if (u.Target[i] != 0)
            {
                lair.RousedUntil = tick + RouseTicks;
                calm = false;
            }
            else if (u.Order[i] != UnitOrder.Idle || DenDistance2(i, lair) > home * home) calm = false;
        }
        if (!calm || tick < lair.RousedUntil) return false;
        lair.Sleeping = true;
        lair.RousedUntil = 0;
        foreach (int id in lair.PackIds)
        {
            int i = u.IndexOf(id);
            u.ClearCombat(i);
            u.Asleep[i] = SleepTicks;
        }
        return true;
    }

    private void WakePack(Lair lair)
    {
        lair.Sleeping = false;
        foreach (int id in lair.PackIds) U.Asleep[U.IndexOf(id)] = 0;
    }

    /// <summary>By night: the pack goes after prey out of the light, breaks off from quarry in it, and goes home from too far.</summary>
    private void Hunt(Lair lair)
    {
        var u = U;
        var def = lair.Monster.Lair!;
        Fix64 reach = Fix64.FromInt(def.Hunt + def.Leash), home = Fix64.FromInt(HomeRadius);
        int prey = -2; // not looked for yet
        _home.Clear();
        foreach (int id in lair.PackIds)
        {
            int i = u.IndexOf(id);
            Fix64 d2 = Distance2(i, lair);
            bool goingHome = u.Order[i] == UnitOrder.Move && !u.FightsOnTheWay(i) && u.OrderX[i] == lair.HomeX && u.OrderZ[i] == lair.HomeZ;
            if (d2 > reach * reach)
            {
                if (u.Target[i] != 0) u.ClearCombat(i);
                if (!goingHome) _home.Add(id);
                continue;
            }
            if (u.Target[i] != 0)
            {
                int t = u.IndexOf(u.Target[i]);
                if (t < 0 || !InLight(t)) continue;
                u.ClearCombat(i); // its quarry stands in the light: it looks for other prey
            }
            else if (u.Order[i] != UnitOrder.Idle && !goingHome) continue;
            if (prey == -2) prey = Prey(lair);
            if (prey >= 0) Attack(i, prey);
            else if (!goingHome && d2 > home * home) _home.Add(id);
        }
        if (_home.Count > 0) _sim.Issue(new MoveCommand(Simulation.WildPlayer, _home.ToArray(), lair.HomeX, lair.HomeZ, lair.HomeY));
    }

    /// <summary>True if unit i stands in the light now (see <see cref="Lights.Lit"/>).</summary>
    public bool InLight(int i) => _sim.Conditions.Lights.Lit(U.X[i].FloorToInt(), U.Z[i].FloorToInt());

    /// <summary>
    /// The unit nearest the den (ties to the lowest id) within a night-hunting lair's <see cref="LairDef.Hunt"/> blocks and
    /// <see cref="HuntHeight"/> levels of it, not wild, beaten, spared or standing in the light; or -1.
    /// </summary>
    private int Prey(Lair lair)
    {
        var u = U;
        int r = lair.Monster.Lair!.Hunt;
        Fix64 r2 = Fix64.FromInt(r) * Fix64.FromInt(r);
        int best = -1;
        Fix64 bestD = Fix64.MaxValue;
        var grid = Players();
        var (x0, z0, x1, z1) = grid.Cells(lair.X - r - 1, lair.Z - r - 1, lair.X + r + 1, lair.Z + r + 1);
        for (int cz = z0; cz <= z1; cz++)
        for (int cx = x0; cx <= x1; cx++)
        for (int j = grid.First(cx, cz); j >= 0; j = grid.Next(j))
        {
            if (u.Subdued[j] || u.Aboard[j] != 0 || Spared(j) || Calls(lair.Monster, j) || Math.Abs(u.Y[j] - lair.Y) > HuntHeight) continue;
            Fix64 d = DenDistance2(j, lair);
            if (d > r2 || InLight(j)) continue;
            if (d < bestD || (d == bestD && u.Id[j] < u.Id[best]))
            {
                best = j;
                bestD = d;
            }
        }
        return best;
    }
}
