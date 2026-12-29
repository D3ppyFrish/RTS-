using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Relief (Normal and Hard; see "Relief" under Winning and computer players in docs/rules.md): a computer player saves its own
// parties and waves as a person's armies answer each other's calls for help (ArmySystem.Rescue.cs). Once a second it looks for
// a group of its out in the field (the wave, a foray, a hunting, ruin, totem, event or delving party, its ambush once sprung,
// a feint) that is at grips with rival soldiers it sees weighing CallPercent of it or more. That group calls, and it weighs
// who could come: its home reserve (soldiers at home beyond the guard it keeps) and, at Hard, a foray party that is not
// fighting. Each soldier or party within reach (ReliefReach at Normal, ReliefReachHard at Hard) works out when it would get
// there. Unlike a person's rescuer it need not get there before the group is beaten: computer parties break off a fight that
// outweighs them (a foray comes home, an ambush army falls back), so the relief also goes to beat off an enemy the group fled.
// The group counts beside it only for what it will have left when the relief gets there (worn down evenly over twice its hit
// points over the enemy's blows a second), and nothing once it would be beaten. Soonest first, they go until with that they
// would weigh ArmySystem.ReengagePercent of the enemy; if even all of them would not be a match (ArmySystem.EvenPercent), none
// go. Those sent are formed into an army and given the fight
// (ArmyReliefCommand): it marches round the enemy's flank or rear and falls on them, as a person's rescuer does, and every
// rival who sees the fight hears its horn. When the relief is done it comes home (or back into the wave it saved).
//
// The town is never emptied: Normal keeps its whole guard, Hard half of it and never fewer than LeastGuard; no soldier at home
// goes while an enemy is near the town away from the fight; only as many go as the fight needs; and after a relief the next
// waits ReliefAgainTicks.
public sealed partial class AiPlayer
{
    /// <summary>A group calls for help once the rival soldiers round it weigh this share (percent) of it or more.</summary>
    public const int CallPercent = 120;

    /// <summary>How far (columns) from the fight a soldier or party may be and still be sent: at Normal, and at Hard.</summary>
    public const int ReliefReach = 64, ReliefReachHard = 96;

    /// <summary>The fewest soldiers a group needs to call for help, and a relief needs to set out.</summary>
    public const int LeastCaller = 3, LeastRelief = 2;

    /// <summary>After a relief is over, the next sets out no sooner than this (ticks).</summary>
    public const int ReliefAgainTicks = 30 * Tps;

    /// <summary>A relief out longer than this (ticks) comes home whatever (the army system also ends it sooner).</summary>
    public const int ReliefOutTicks = ArmySystem.RescueSeconds * Tps + 10 * Tps;

    // The soldiers being formed into the relief army, the army once formed, the fight (column X, Z), which group it went to
    // save, when it set out and when the next may.
    private readonly List<int> _reliefForming = new();
    private int _reliefArmy;
    private (int X, int Z) _reliefAt;
    private string _reliefFor = "";
    private bool _reliefStruck;
    private long _reliefSent, _reliefNext, _reliefWhyAt = -ReliefAgainTicks;

    /// <summary>Reliefs it has sent out.</summary>
    public int Reliefs { get; private set; }

    /// <summary>The army (id) out to the relief of one of its groups, or 0.</summary>
    public int ReliefArmy => _reliefArmy;

    /// <summary>True while a relief of its is out (or being formed).</summary>
    public bool ReliefOut => _reliefArmy != 0 || _reliefForming.Count > 0;

    /// <summary>True if the unit (id) is in its relief, or being formed into it.</summary>
    private bool InRelief(Simulation sim, int id)
    {
        if (_reliefForming.Count > 0 && _reliefForming.Contains(id)) return true;
        return _reliefArmy != 0 && sim.Armies.Of(id) is { } a && a.Id == _reliefArmy;
    }

    /// <summary>
    /// Once a second, from Normal up: its relief is formed and sent, watched while it is out, or (none out) its groups in the
    /// field are looked over and one losing gets help from <paramref name="home"/> (which loses those it sends) or a party.
    /// </summary>
    private void ReliefStep(Simulation sim, Building hall, List<int> home, int guard, Action<Command> issue)
    {
        if (!Skilled) return;
        var u = sim.Units;
        var armies = sim.Armies;
        if (_reliefForming.Count > 0)
        {
            Army? a = null;
            foreach (int id in _reliefForming)
                if (u.Exists(id) && armies.Of(id) is { } found && found.Owner == Player) { a = found; break; }
            _reliefForming.Clear();
            if (a == null)
            {
                _reliefNext = sim.Tick + ReliefAgainTicks;
                return;
            }
            _reliefArmy = a.Id;
            var (fx, fz) = _reliefAt;
            // In formation and aggressive; it reads the battle, counting the group it came for as its own.
            issue(new ArmySetupCommand(Player, a.Id, true, UnitStance.Aggressive, 0));
            issue(new ArmyGoalCommand(Player, a.Id, ArmyGoal.Hold, fx, fz));
            issue(new ArmyReliefCommand(Player, a.Id, fx, fz));
            return;
        }
        if (_reliefArmy != 0)
        {
            var a = armies.Get(_reliefArmy);
            // Given a tick or two for its orders to land: once it is no longer on relief, its work is over.
            bool over = a == null || a.Count == 0 || sim.Tick - _reliefSent > ReliefOutTicks
                        || !a.Relieving && sim.Tick - _reliefSent > 3 * ArmyTicks;
            if (over) EndRelief(sim, hall, issue);
            else if (a is { Rescue: RescueStep.Striking } && !_reliefStruck)
            {
                _reliefStruck = true;
                Note(sim, $"its relief falls on the enemy {ArmySystem.FlankWords(a.Flank)}");
            }
            return;
        }
        if (sim.Tick < _reliefNext) return;
        foreach (var (name, group) in Callers(sim))
        {
            // A wave with its reserve behind it calls sooner, in an even fight, and the reserve goes if with it the wave would
            // be near a match: its blow on the flank does the rest (AiPlayer.Reserve.cs).
            bool reserve = name is "wave" or "joint attack" && _reserve.Count >= LeastRelief;
            if (!Losing(sim, group, reserve ? ReserveCallPercent : CallPercent, out long threat, out long dps, out int fx, out int fz))
            {
                // Worn down at the building it went for by what it does not see as a fight (towers, walls, shooters out of
                // sight): the reserve goes in on the building's side (AiPlayer.Reserve.cs).
                // Weighed as if the enemy matched the wave and the reserve together, so that it is the reserve that goes.
                if (!reserve || !_reserveWorn) continue;
                (fx, fz) = _reserveAt;
                threat = PowerOf(sim, group) + PowerOf(sim, _reserve);
                dps = 0;
            }
            // A wave so outweighed that it falls back this second takes its reserve home with it, rather than sending it in.
            if (reserve && PowerOf(sim, group) * 100 < threat * LosingPercent) continue;
            string? why = SendRelief(sim, hall, home, guard, name, group, threat, dps, fx, fz, issue, reserve ? ReserveMatchPercent : ArmySystem.EvenPercent);
            if (why == null) return;
            if (sim.Tick - _reliefWhyAt >= ReliefAgainTicks)
            {
                _reliefWhyAt = sim.Tick;
                Note(sim, $"its {name} is losing at {fx},{fz}, but no relief goes: {why}");
            }
        }
    }

    /// <summary>Its groups out in the field that may call for help (living soldiers by id, at least <see cref="LeastCaller"/>).</summary>
    private List<(string Name, List<int> Ids)> Callers(Simulation sim)
    {
        var list = new List<(string, List<int>)>();
        var u = sim.Units;
        void Add(string name, IEnumerable<int> ids)
        {
            var live = new List<int>();
            foreach (int id in ids)
                if (u.IndexOf(id) is var i && i >= 0 && u.Hp[i] > 0 && u.Owner[i] == Player) live.Add(id);
            if (live.Count >= LeastCaller) list.Add((name, live));
        }
        if (_waveLair == 0 && !JointOut) Add("wave", _wave);
        // A joint attack (or siege army) calls on its reserve only: its armies help each other (ArmySystem.Joint.cs).
        // Each of its armies on its own: they come at the town from different sides, so the middle of them all is in neither fight.
        if (JointOut && _reserve.Count >= LeastRelief)
            foreach (int id in _joint)
                if (sim.Armies.Get(id) is { } joint) Add("joint attack", joint.Members);
        Add("foray party", _foray);
        Add("hunting party", _huntParty);
        Add("ruin party", _ruinParty);
        Add("totem party", _totemParty);
        Add("event party", _eventParty);
        Add("delving party", _delveParty);
        if (sim.Armies.Get(_ambushArmy) is { Ambush: AmbushStep.Sprung } amb) Add("ambush", amb.Members);
        if (sim.Armies.Get(_feint) is { } feint) Add("feint", feint.Members);
        return list;
    }

    /// <summary>
    /// True if the group is at grips with rival soldiers it sees (one within <see cref="EngagedRadius"/> of its middle) weighing
    /// <paramref name="callPercent"/> of it or more (<see cref="CallPercent"/>, or <see cref="ReserveCallPercent"/> for a wave with its reserve) within <see cref="ArmySystem.SizeUpRadius"/>: their weight, their blows a
    /// second, and where they stand (their middle).
    /// </summary>
    private bool Losing(Simulation sim, List<int> group, int callPercent, out long threat, out long dps, out int fx, out int fz)
    {
        var u = sim.Units;
        var (cx, cz) = Centroid(sim, group);
        threat = dps = 0;
        long sx = 0, sz = 0;
        int n = 0;
        bool engaged = false;
        long r2 = (long)ArmySystem.SizeUpRadius * ArmySystem.SizeUpRadius;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || u.Subdued[i] || u.Rout[i] > 0 || u.Aboard[i] != 0 || !Rival(u.Owner[i])) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (!def.CanAttack || def.Role is UnitRole.Worker or UnitRole.Trader) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            long d2 = Dist2(x, z, cx, cz);
            if (d2 > r2 || !sim.Vision.SeesUnit(Player, i)) continue;
            threat += Power(def, u.Hp[i]);
            dps += (long)def.Damage * Tps / Math.Max(1, def.AttackTicks);
            sx += x; sz += z; n++;
            if (d2 <= (long)EngagedRadius * EngagedRadius) engaged = true;
        }
        (fx, fz) = n > 0 ? ((int)(sx / n), (int)(sz / n)) : (cx, cz);
        if (!engaged || threat == 0) return false;
        return threat * 100 >= PowerOf(sim, group) * callPercent;
    }

    /// <summary>
    /// Weighs the group's call (see the file's head): sends what is in time and enough, formed into an army, or nothing. Null
    /// if a relief set out, else why none did.
    /// </summary>
    private string? SendRelief(Simulation sim, Building hall, List<int> home, int guard, string name, List<int> group, long threat, long dps,
        int fx, int fz, Action<Command> issue, int matchPercent)
    {
        var u = sim.Units;
        int reach = Level >= AiLevel.Hard ? ReliefReachHard : ReliefReach;
        long groupHp = 0;
        foreach (int id in group) if (u.IndexOf(id) is var i && i >= 0) groupHp += u.Hp[i];
        long lasts = dps <= 0 ? long.MaxValue : groupHp * ArmySystem.LastsPercent / (100 * dps);
        long groupPower = PowerOf(sim, group);
        // Who could come: soldiers at home beyond the guard it keeps (none while an enemy is near the town), and at Hard a foray
        // party out that is not fighting, as one.
        var (hx, hz) = Middle(hall);
        var free = new List<(int Eta, int Key, List<int> Ids)>();
        int keep = Level >= AiLevel.Hard ? Math.Max(LeastGuard, guard / 2) : Math.Max(LeastGuard, guard);
        int spare = home.Count - keep;
        bool elsewhere = EnemyAtTownElsewhere(sim, hx, hz, fx, fz);
        // A joint attack is sent help from home by JointReinforce, not by relief: its call is for its reserve.
        if (spare > 0 && !elsewhere && name != "joint attack")
        {
            foreach (int id in home)
            {
                int i = u.IndexOf(id);
                if (i < 0 || EngineAt(sim, i) || Hurt(sim, i, HealedPercent)) continue;
                if (Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), fx, fz) > (long)reach * reach) continue;
                free.Add((EtaOf(sim, new List<int> { id }, fx, fz), id, new List<int> { id }));
            }
        }
        if (Level >= AiLevel.Hard && name is not ("foray party" or "joint attack") && _foray.Count >= LeastRelief)
        {
            var (px, pz) = Centroid(sim, _foray);
            if (Dist2(px, pz, fx, fz) <= (long)reach * reach && NearestEnemy(sim, px, pz, ArmySystem.SizeUpRadius, soldiersOnly: true) < 0)
            {
                free.Add((EtaOf(sim, _foray, fx, fz), -1, new List<int>(_foray)));
            }
        }
        // The reserve following its wave (AiPlayer.Reserve.cs) answers the wave's call first, whatever is at home.
        if (name is "wave" or "joint attack" && _reserve.Count >= LeastRelief)
            free.Add((EtaOf(sim, _reserve, fx, fz), -2, new List<int>(_reserve)));
        free.Sort((p, q) => p.Eta != q.Eta ? p.Eta.CompareTo(q.Eta) : p.Key.CompareTo(q.Key));
        // Soonest first, until with the group (worn down evenly until the last of them gets there) they would win.
        long GroupAt(int eta) => lasts == long.MaxValue ? groupPower : groupPower * Math.Max(0, lasts - eta) / Math.Max(1, lasts);
        var send = new List<int>();
        long ours = 0;
        int last = 0, fromHome = 0;
        bool fromForay = false, fromReserve = false;
        foreach (var (eta, key, ids) in free)
        {
            if ((GroupAt(last) + ours) * 100 >= threat * ArmySystem.ReengagePercent) break;
            if (key >= 0 && fromHome >= spare) continue;
            send.AddRange(ids);
            ours += PowerOf(sim, ids);
            last = Math.Max(last, eta);
            if (key >= 0) fromHome++;
            else if (key == -1) fromForay = true;
            else fromReserve = true;
        }
        if (free.Count == 0) return elsewhere ? "an enemy is at its town" : spare <= 0 ? $"none to spare at home ({home.Count} there, {keep} kept)" : $"none near enough ({spare} to spare at home, {(int)IntMath.ISqrt(Dist2(hx, hz, fx, fz))} columns from its town hall)";
        if (send.Count < LeastRelief || (GroupAt(last) + ours) * 100 < threat * matchPercent) return "those that could come would be no match";
        home.RemoveAll(send.Contains);
        if (fromForay) _foray.Clear();
        if (fromReserve) _reserve.Clear();
        _reliefForming.AddRange(send);
        _reliefAt = (fx, fz);
        _reliefFor = name;
        _reliefSent = sim.Tick;
        _reliefStruck = false;
        Reliefs++;
        issue(new ArmyCommand(Player, send.ToArray(), 0));
        Note(sim, $"its {name} is losing at {fx},{fz}: sends {send.Count} to its relief" + (fromForay ? " (its foray party among them)" : "") + (fromReserve ? " (its reserve among them)" : "") +
                  $", there in about {last}s");
        return null;
    }

    /// <summary>
    /// True if a rival soldier it sees stands within <see cref="DefendRadius"/> of its town hall (hx, hz) away from the fight at
    /// (fx, fz) (further than <see cref="ArmySystem.SizeUpRadius"/> from it): those at home stay for that one. A fight by the
    /// town itself does not keep them in, for going to it is defending the town.
    /// </summary>
    private bool EnemyAtTownElsewhere(Simulation sim, int hx, int hz, int fx, int fz)
    {
        var u = sim.Units;
        long r2 = (long)DefendRadius * DefendRadius, f2 = (long)ArmySystem.SizeUpRadius * ArmySystem.SizeUpRadius;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || u.Subdued[i] || !Rival(u.Owner[i]) || !sim.Content.Units[u.Def[i]].CanAttack) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if (Dist2(x, z, hx, hz) <= r2 && Dist2(x, z, fx, fz) > f2 && sim.Vision.SeesUnit(Player, i)) return true;
        }
        return false;
    }

    /// <summary>
    /// When (seconds from now) the soldiers would all get to column (x, z): the way, about a quarter longer than the straight
    /// line, at the pace of the slowest (as <see cref="ArmySystem.Eta"/> reckons it for an army).
    /// </summary>
    private static int EtaOf(Simulation sim, List<int> ids, int x, int z)
    {
        var u = sim.Units;
        int worst = 0;
        foreach (int id in ids)
        {
            int i = u.IndexOf(id);
            if (i < 0) continue;
            long cps = Math.Max(1, (sim.Content.Units[u.Def[i]].Speed * 100).FloorToInt());
            long d = IntMath.ISqrt(Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), x, z));
            worst = (int)Math.Max(worst, Math.Min(int.MaxValue / 2, d * 125 / cps));
        }
        return worst;
    }

    /// <summary>The relief is over: its army is let go, and its soldiers go back into the wave it saved, or home.</summary>
    private void EndRelief(Simulation sim, Building hall, Action<Command> issue)
    {
        var u = sim.Units;
        var ids = new List<int>();
        if (sim.Armies.Get(_reliefArmy) is { } a) ids.AddRange(a.Members);
        ids.RemoveAll(id => !u.Exists(id));
        _reliefArmy = 0;
        _reliefNext = sim.Tick + ReliefAgainTicks;
        if (ids.Count == 0)
        {
            Note(sim, $"its relief of its {_reliefFor} is beaten");
            return;
        }
        issue(new ArmyCommand(Player, ids.ToArray(), -1));
        if (_reliefFor == "joint attack" && _joint.Count > 0 && sim.Armies.Get(_joint[0]) != null)
        {
            issue(new ArmyCommand(Player, ids.ToArray(), _joint[0]));
            Note(sim, $"its relief joins its joint attack ({ids.Count})");
            return;
        }
        if (_reliefFor == "wave" && _wave.Count > 0)
        {
            _wave.AddRange(ids);
            Note(sim, $"its relief joins its wave ({ids.Count})");
            return;
        }
        var (rx, rz) = RallyAt(sim, hall, null);
        issue(new MoveCommand(Player, ids.ToArray(), rx, rz));
        Note(sim, $"its relief of its {_reliefFor} is done and comes home ({ids.Count})");
    }
}
