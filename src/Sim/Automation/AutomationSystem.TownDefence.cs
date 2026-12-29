using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Automation;

/// <summary>
/// Town defence: a governor looks after its town's safety as well as its building, on every look (see
/// AutomationSystem.Governor.cs), unless the player turned it off for that hall (<see cref="TownDefenceCommand"/>).
/// It only ever uses soldiers the player can spare (see <see cref="Spare"/>): fighting units of theirs standing idle
/// with no order, not in an army, not a hero, not held in place, not drawn up in a formation.
///
/// 1. It keeps a town guard (see CombatSystem.Guard.cs): while fewer than <see cref="GuardTarget"/> soldiers guard
///    the hall, it hands it the spare soldiers standing in the town (within <see cref="GovernRadius"/> columns of the
///    hall), nearest first. The town guard mans the town's towers and walks rounds of it as before.
/// 2. It raises the alarm when it sees fighting enemies coming (any unit of a side at war with the player that fights,
///    within <see cref="AlarmReach"/> columns of the hall, that the player can see): for <see cref="AlarmTicks"/> the
///    town guard walking its rounds gathers on the side of the town the nearest of them comes from (see
///    CombatSystem.TownWatch.cs), so it meets them together instead of one by one.
/// 3. When the enemies it sees outweigh the player's fighting units in the town (a unit's weight is its hit points
///    times the damage it deals a second, as armies size up a fight: <see cref="ArmySystem.Power"/>), it calls for
///    help, at most once every <see cref="HelpTicks"/>: the spare soldiers within <see cref="HelpReach"/> columns of
///    the hall, nearest first, until the town's side outweighs the enemy by half again, attack-move to the nearest
///    enemy, and the player gets an alert (<see cref="GameEventKind.TownNeedsHelp"/>), also when nobody was near to
///    send. Still outweighed with every spare soldier sent, it calls the player's allies to help the town too (see
///    <see cref="CallAllies"/>). Armies set to defend the towns answer raids on their own (see ArmySystem.cs). Once
///    the alarm is over, the soldiers it called go back to where they stood (AutomationSystem.GovernorRaids.cs).
/// 4. When an ooze has swallowed one of the player's units within <see cref="AlarmReach"/> of the hall (see
///    CombatSystem.Oozes.cs), it sends up to <see cref="RescueParty"/> spare soldiers within <see cref="HelpReach"/> to
///    cut it out, shooters and casters first (blades only split the ooze), less those of the player's already on it.
/// 5. With Watch bell it rings the hall's bell when the town's workers can turn a raid its soldiers alone would lose
///    (AutomationSystem.GovernorRaids.cs).
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>How far (columns from the hall) a governor watches for enemies coming at its town.</summary>
    public const int AlarmReach = GovernRadius + 16;

    /// <summary>How long (ticks) the alarm lasts after the governor last saw an enemy coming.</summary>
    public const int AlarmTicks = 10 * Tps;

    /// <summary>How far (columns from the hall) a governor sends for spare soldiers when its town is outmatched.</summary>
    public const int HelpReach = 64;

    /// <summary>Ticks between a governor's calls for help.</summary>
    public const int HelpTicks = 30 * Tps;

    /// <summary>The town guard a governor keeps, by focus.</summary>
    public static int GuardTarget(GovernorFocus focus) => focus switch
    {
        GovernorFocus.Growth => 4,
        GovernorFocus.Army => 4,
        GovernorFocus.Defence => 8,
        _ => 0,
    };

    internal void Apply(TownDefenceCommand c)
    {
        var b = Buildings.Get(c.Building);
        if (b == null || b.Owner != c.PlayerId || b.Def.Kind != BuildingKind.TownHall || b.Planned) return;
        b.TownDefenceOff = !c.On;
        if (!c.On) b.AlarmUntil = 0;
    }

    /// <summary>The governor of <paramref name="hall"/> looks after its town's defence (see the top of this file).</summary>
    private void DefendTown(Building hall, GovernorFocus focus, int cx, int cz)
    {
        if (hall.TownDefenceOff) return;
        int p = hall.Owner;
        long tick = _sim.Tick;
        int enemy = Oncoming(hall, p, out long theirs);
        if (enemy >= 0)
        {
            hall.AlarmX = U.X[enemy].FloorToInt();
            hall.AlarmZ = U.Z[enemy].FloorToInt();
            hall.AlarmUntil = tick + AlarmTicks;
        }

        StandDown(hall, p); // help called earlier goes back once the alarm is over (AutomationSystem.GovernorRaids.cs)
        KeepTownGuard(hall, focus, p, cx, cz);
        if (_sim.Combat.Swallowed.Count > 0) Rescue(hall, p);

        if (enemy < 0) return;
        RingIfOverrun(hall, p); // the watch bell (AutomationSystem.GovernorRaids.cs)
        long ours = Defenders(hall, p);
        if (theirs <= ours || hall.HelpCalled != 0 && tick - hall.HelpCalled < HelpTicks) return;
        hall.HelpCalled = tick;
        int sent = SendHelp(hall, p, ours, theirs, out long after);
        if (after < theirs) CallAllies(hall, p, cx, cz);
        int percent = ours > 0 ? (int)Math.Min(100_000, theirs * 100 / ours) : 0;
        _sim.Events.TownNeedsHelp(hall, hall.AlarmX, hall.AlarmZ, sent, percent);
    }

    /// <summary>
    /// True if unit i is a soldier of player p they can spare: it fights, is no hero, stands idle with no order (not on
    /// guard, patrol or scouting), is not in an army, not held in place, not drawn up in a formation, not called to arms,
    /// running away or aboard a ship.
    /// </summary>
    private bool Spare(int i, int p)
    {
        var u = U;
        if (u.Owner[i] != p || u.Hp[i] <= 0) return false;
        var def = _sim.Content.Units[u.Def[i]];
        if (!Fights(def.Role) || !def.CanAttack || def.Hero) return false;
        if (!Idle(i) || u.Held[i] || u.Stance[i] == UnitStance.Hold || u.Formation[i] || u.Called[i] > 0
            || u.Aboard[i] != 0 || u.Illusion[i] != 0 || u.Subdued[i]) return false;
        return _sim.Armies.Of(u.Id[i]) == null;
    }

    /// <summary>Hands the town guard the spare soldiers in the town, nearest the hall first, while it is short of <see cref="GuardTarget"/>.</summary>
    private void KeepTownGuard(Building hall, GovernorFocus focus, int p, int cx, int cz)
    {
        int want = GuardTarget(focus) - _sim.Combat.TownGuardCount(hall);
        if (want <= 0) return;
        var u = U;
        var near = new List<(long D, int Id)>();
        for (int i = 0; i < u.Count; i++)
        {
            if (!Spare(i, p)) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if (!InSettlement(x, z, cx, cz)) continue;
            long dx = x - cx, dz = z - cz;
            near.Add((dx * dx + dz * dz, u.Id[i]));
        }
        if (near.Count == 0) return;
        near.Sort();
        int n = Math.Min(want, near.Count);
        var ids = new int[n];
        for (int k = 0; k < n; k++) ids[k] = near[k].Id;
        Issue(new GuardCommand(p, ids, 0, hall.Id));
    }

    /// <summary>
    /// The fighting enemy nearest the hall (ties to the lowest id) within <see cref="AlarmReach"/> columns of it that
    /// player p can see, or -1; <paramref name="theirs"/> is the weight of all such enemies. A beaten monster, a
    /// neutral city-state's guards, game animals and units aboard ships are left out.
    /// </summary>
    private int Oncoming(Building hall, int p, out long theirs)
    {
        var u = U;
        theirs = 0;
        int best = -1, bestD = int.MaxValue;
        for (int t = 0; t < u.Count; t++)
        {
            int d = hall.ColumnDistance(u.X[t].FloorToInt(), u.Z[t].FloorToInt());
            if (d > AlarmReach || !Threatens(t, p)) continue; // nor a skinchanger in disguise
            theirs += _sim.Armies.Power(t);
            if (d < bestD || d == bestD && u.Id[t] < u.Id[best])
            {
                best = t;
                bestD = d;
            }
        }
        return best;
    }

    /// <summary>The weight of player p's fighting units in the town (within <see cref="GovernRadius"/> columns of the hall).</summary>
    private long Defenders(Building hall, int p)
    {
        var u = U;
        long ours = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != p || u.Hp[i] <= 0 || u.Aboard[i] != 0) continue;
            if (hall.ColumnDistance(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) > GovernRadius) continue;
            ours += _sim.Armies.Power(i);
        }
        return ours;
    }

    /// <summary>
    /// Sends spare soldiers within <see cref="HelpReach"/> of the hall, nearest first, to the alarm until the town's
    /// side outweighs the enemy by half again. Returns how many it sent.
    /// </summary>
    private int SendHelp(Building hall, int p, long ours, long theirs, out long after)
    {
        var u = U;
        var near = new List<(int D, int Id, int I)>();
        for (int i = 0; i < u.Count; i++)
        {
            if (!Spare(i, p)) continue;
            int d = hall.ColumnDistance(u.X[i].FloorToInt(), u.Z[i].FloorToInt());
            if (d <= HelpReach) near.Add((d, u.Id[i], i));
        }
        near.Sort();
        var ids = new List<int>();
        long need = theirs + theirs / 2;
        foreach (var (_, id, i) in near)
        {
            if (ours > need) break;
            ids.Add(id);
            NoteHelper(hall, i);
            ours += _sim.Armies.Power(i);
        }
        if (ids.Count > 0) Issue(new AttackMoveCommand(p, ids.ToArray(), hall.AlarmX, hall.AlarmZ));
        after = ours;
        return ids.Count;
    }

    /// <summary>The most soldiers a governor sends at an ooze holding one of the town's own swallowed.</summary>
    public const int RescueParty = 4;

    /// <summary>Sends spare soldiers at each ooze near the hall that holds one of player p's units swallowed (see the class notes).</summary>
    private void Rescue(Building hall, int p)
    {
        var u = U;
        var c = _sim.Combat;
        foreach (int s in c.Swallowed)
        {
            int t = u.IndexOf(s);
            if (t < 0 || u.Owner[t] != p || u.IndexOf(u.Engulfed[t]) is not (>= 0 and var o)) continue;
            int ox = u.X[o].FloorToInt(), oz = u.Z[o].FloorToInt();
            if (hall.ColumnDistance(ox, oz) > AlarmReach) continue;
            int on = 0;
            for (int i = 0; i < u.Count; i++)
                if (u.Owner[i] == p && u.Target[i] == u.Id[o]) on++;
            if (on >= RescueParty) continue;
            var near = new List<(int Shoots, long D, int Id)>();
            for (int i = 0; i < u.Count; i++)
            {
                if (!Spare(i, p)) continue;
                int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
                if (hall.ColumnDistance(x, z) > HelpReach) continue;
                var def = _sim.Content.Units[u.Def[i]];
                long dx = x - ox, dz = z - oz;
                near.Add((def.IsRanged || CombatSystem.Sears(def) ? 0 : 1, dx * dx + dz * dz, u.Id[i]));
            }
            if (near.Count == 0) continue;
            near.Sort();
            int n = Math.Min(RescueParty - on, near.Count);
            var ids = new int[n];
            for (int k = 0; k < n; k++) ids[k] = near[k].Id;
            Issue(new AttackCommand(p, ids, u.Id[o]));
        }
    }

    /// <summary>Ticks between a governor's calls on the player's allies to help its town.</summary>
    public const int AllyHelpTicks = 2 * 60 * Tps;

    /// <summary>
    /// The town still outmatched with every spare soldier sent: the governor calls the player's allies to help it, as the
    /// player would from the Allies menu (an <see cref="AllyCallCommand"/> to every ally), unless a call for help went to
    /// them in the last <see cref="AllyHelpTicks"/>.
    /// </summary>
    private void CallAllies(Building hall, int p, int cx, int cz)
    {
        var allies = _sim.Allies.AlliesOf(p);
        if (allies.Count == 0) return;
        foreach (int a in allies)
            if (_sim.Allies.Latest(p, a, AllyCallKind.Help) is { } last && _sim.Tick - last.Tick < AllyHelpTicks) return;
        Issue(new AllyCallCommand(p, -1, AllyCallKind.Help, cx, cz));
    }
}
