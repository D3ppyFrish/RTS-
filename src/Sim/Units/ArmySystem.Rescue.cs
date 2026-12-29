using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>Where an army stands with coming to the rescue of another of its player's armies (see <c>ArmySystem.Rescue.cs</c>).</summary>
public enum RescueStep : byte
{
    /// <summary>Not answering a call: it goes about its goal.</summary>
    None = 0,
    /// <summary>Marching round, without picking a fight, to the enemy's flank or rear (<see cref="Army.FlankX"/>, <see cref="Army.FlankZ"/>).</summary>
    Flanking,
    /// <summary>On the enemy's flank, waiting for the army it came for, which fell back, to go back in.</summary>
    Waiting,
    /// <summary>Falling on the enemy from its flank or rear.</summary>
    Striking,
}

/// <summary>Which way a rescuer comes at the enemy (see <c>ArmySystem.Rescue.cs</c>).</summary>
public enum FlankSide : byte
{
    /// <summary>From behind: the far side of the enemy from the army it came for.</summary>
    Rear = 0,
    /// <summary>From one side, across the enemy's front.</summary>
    Left,
    Right,
    /// <summary>Straight at it: a monster has no flank to turn (it does not break), so a rescuer goes right at it.</summary>
    Straight,
}

/// <summary>Why an army calls for help (see <c>ArmySystem.Rescue.cs</c>).</summary>
public enum CallWhy : byte
{
    /// <summary>It is not calling.</summary>
    None = 0,
    /// <summary>Fighting a stronger enemy, and it will fall back if it goes on like this.</summary>
    Losing,
    /// <summary>Fighting a stronger enemy, and it will not fall back (it does not read the battle, was called to charge, or its plan holds).</summary>
    Pinned,
    /// <summary>It fell back outmatched and waits to go back in.</summary>
    FellBack,
    /// <summary>
    /// At grips with a wild monster (a nemesis, gargoyles out hunting) and losing, by how the fight goes (it loses its soldiers
    /// faster than it wears the monster down). An army does not fall back from a monster, so this is the only way it gets help.
    /// </summary>
    Beast,
}

/// <summary>What came of an army's call for help.</summary>
public enum CallAnswer : byte
{
    /// <summary>It has not called.</summary>
    None = 0,
    /// <summary>Armies are coming.</summary>
    Coming,
    /// <summary>No army of its player is free to come, near enough and with its own judgment and Answers calls on.</summary>
    NoneFree,
    /// <summary>Armies could come, but none would get there before it is beaten.</summary>
    TooLate,
    /// <summary>All the armies that could get there in time would still not be a match for the enemy.</summary>
    TooWeak,
}

/// <summary>
/// Calls for help (see "Calls for help" under Armies in docs/rules.md): an army of a person's (not a computer player's) that is
/// losing a fight, pinned in one, or has fallen back outmatched, calls for help, and its player's other armies weigh it. Each
/// that is free (going about its goal with its own judgment, Answers calls on, not fighting, in trouble, lying in wait,
/// defending or in another army's host or joint attack) and within <see cref="RescueReach"/> reckons when it would get there
/// (<see cref="Eta"/>) and how long the army calling will last; those in time, soonest first, go until with the army calling
/// they would weigh <see cref="ArmySystem.ReengagePercent"/> of the enemy, and none go if even all of them would not be a match
/// (<see cref="ArmySystem.EvenPercent"/>). A rescuer marches round to the enemy's rear or a flank without picking a fight
/// (<see cref="PickFlank"/>), then falls on them, shaking them (<see cref="RearMorale"/>, <see cref="SideMorale"/>); and once the
/// army it came for is out of trouble with no enemy left round it, it takes up its own goal again. Like the rest of the army's
/// orders it acts only through the commands a player could give.
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>How far (columns) an army answers another's call for help.</summary>
    public const int RescueReach = 96;

    /// <summary>How far past the enemy's middle (columns) a rescuer comes round to, at their rear or flank.</summary>
    public const int FlankDistance = 12;

    /// <summary>A rescuer counts as round the enemy once its main body is within this many columns of its flank spot.</summary>
    public const int FlankRadius = 6;

    /// <summary>How far (columns) a rear is let be further than a flank and still chosen: from behind is the better blow.</summary>
    public const int RearBonus = 12;

    /// <summary>The morale every enemy round the fight loses when a rescuer falls on them from the rear, and from a flank.</summary>
    public const int RearMorale = 20, SideMorale = 10;

    /// <summary>How far (columns) round their middle the enemy feels a rescuer's blow from the flank.</summary>
    public const int FlankShakeRadius = 10;

    /// <summary>How long (seconds) a rescuer keeps at it at most before it goes back to its own goal.</summary>
    public const int RescueSeconds = 150;

    /// <summary>How long (seconds) at least between two calls for help an army makes heard, unless the answer changes.</summary>
    public const int CallGapSeconds = 30;

    /// <summary>Within this many columns of each other, the middles of an army and the enemy it fights are mixed up in one melee.</summary>
    private const int MixedUp = 3;

    /// <summary>How long an army in a fight lasts, in percent of its hit points over the enemy's damage a second.</summary>
    public const int LastsPercent = 200;

    /// <summary>A way is longer than the straight line by about this much (percent), for when a rescuer gets there.</summary>
    private const int WayPercent = 125;

    /// <summary>Turns answering calls for help on or off for the player's army; off, an army on its way to a rescue goes back to its goal.</summary>
    internal void Apply(ArmyAnswerCommand c)
    {
        var a = Get(c.Army);
        if (a == null || a.Owner != c.PlayerId) return;
        a.AnswersCalls = c.On;
        if (!c.On) StopRescue(a);
    }

    /// <summary>Once a second for each person's armies (spread over the ticks): rescuers done go home, armies in trouble call for help.</summary>
    private void StepRescues()
    {
        long tick = _sim.Tick;
        for (int p = 0; p < Simulation.WildPlayer; p++)
        {
            if ((tick + p * 5) % Tps != 0 || _sim.Leaders.IsComputer(p) || !_armies.Exists(a => a.Owner == p)) continue;
            Release(p);
            Calls(p);
        }
    }

    /// <summary>Rescuers of the player's whose work is over, or that cannot go on, take up their own goal again.</summary>
    private void Release(int player)
    {
        foreach (var a in _armies)
        {
            if (a.Owner != player || a.RescueFor == 0) continue;
            var ally = Get(a.RescueFor);
            if (ally == null || ally.Count == 0 || a.State != ArmyState.Advancing || a.Count == 0
                || _sim.Tick - a.RescueSince > (long)RescueSeconds * Tps)
            {
                StopRescue(a);
                continue;
            }
            if (a.RescueBeast != 0)
            {
                // A monster: over once it is dead, or gone off (home to its den) away from both of them.
                int t = U.IndexOf(a.RescueBeast);
                bool over = t < 0 || U.Hp[t] <= 0;
                if (!over)
                {
                    int bx = U.X[t].FloorToInt(), bz = U.Z[t].FloorToInt();
                    over = Far(bx, bz, ally.PosX, ally.PosZ, SizeUpRadius * 2) && Far(bx, bz, a.PosX, a.PosZ, SizeUpRadius * 2);
                }
                if (!over) continue;
                if (a.Rescue == RescueStep.Striking) _sim.Events.ArmyRescued(player, ally.Id, a.Id, a.PosX, a.PosZ, FlankSide.Straight);
                StopRescue(a);
                continue;
            }
            var (sx, sz) = RescueSpot(ally);
            bool clear = ally.State == ArmyState.Advancing && !InTrouble(ally, out _)
                         && Enemy(player, sx, sz, out _, out _) == 0 && Enemy(player, a.PosX, a.PosZ, out _, out _) == 0;
            // An ally regrouping that has nothing left to go back in against is safe too.
            bool gone = ally.State == ArmyState.FallingBack && ThreatNow(ally) == 0;
            if (!clear && !gone)
            {
                a.RescueClear = 0;
                continue;
            }
            // Beaten off enemies come back: it stands by the army it came for a while first.
            if (a.Rescue == RescueStep.Striking && clear)
            {
                if (a.RescueClear == 0) a.RescueClear = _sim.Tick;
                if (_sim.Tick - a.RescueClear < (long)QuietSeconds * Tps) continue;
            }
            if (a.Rescue == RescueStep.Striking) _sim.Events.ArmyRescued(player, ally.Id, a.Id, a.PosX, a.PosZ, a.Flank);
            StopRescue(a);
        }
    }

    /// <summary>Each army of the player in trouble (ascending id) calls, and the armies free to come weigh whether to.</summary>
    private void Calls(int player)
    {
        foreach (var ally in _armies)
        {
            if (ally.Owner != player) continue;
            var why = CallFor(ally, out long threat);
            if (why == CallWhy.None)
            {
                ally.Calling = CallWhy.None;
                continue;
            }
            Weigh(ally, why, threat);
        }
    }

    /// <summary>Why the army calls for help now (None if it does not), and the enemy weight it faces.</summary>
    private CallWhy CallFor(Army a, out long threat)
    {
        threat = 0;
        a.Beast = 0;
        if (a.Count == 0 || a.Goal == ArmyGoal.None) return CallWhy.None;
        if (a.State == ArmyState.FallingBack && a.RegroupUntil > 0)
        {
            threat = ThreatNow(a);
            return threat > 0 ? CallWhy.FellBack : CallWhy.None;
        }
        if (a.Goal == ArmyGoal.Ambush && a.Ambush != AmbushStep.Sprung) return CallWhy.None; // it keeps hidden
        if (!InTrouble(a, out threat))
        {
            // The enemy weight above counts players' soldiers only: a monster it is at grips with is weighed on its own. A
            // rescuer does not call about the monster it was sent at: it was weighed with the army it came for.
            int beast = a.RescueFor != 0 ? -1 : BeastTrouble(a);
            a.Beast = beast >= 0 ? U.Id[beast] : 0;
            return beast >= 0 ? CallWhy.Beast : CallWhy.None;
        }
        bool pinned = !a.ReadsBattle || a.Committed || a.Rules.Count > 0;
        return pinned ? CallWhy.Pinned : CallWhy.Losing;
    }

    /// <summary>Where the fight an army calls about is: the enemy round it, or where it fled from.</summary>
    private static (int X, int Z) RescueSpot(Army ally) =>
        ally.State == ArmyState.FallingBack ? (ally.FledX, ally.FledZ) : (ally.PosX, ally.PosZ);

    /// <summary>
    /// Weighs a call: the armies free to come (<see cref="FreeToRescue"/>), soonest there first, go if they get there before the
    /// army calling is beaten and, with it, would be a match for the enemy (see the class summary). Tells the player.
    /// </summary>
    private void Weigh(Army ally, CallWhy why, long threat)
    {
        if (why == CallWhy.Beast)
        {
            WeighBeast(ally);
            return;
        }
        var (sx, sz) = RescueSpot(ally);
        // Who is already coming, and how much the army calling weighs.
        long allyWeight = why == CallWhy.FellBack ? RegroupOdds(ally).Ours : BodyPower(ally);
        long coming = 0;
        var already = new List<Army>();
        foreach (var b in _armies)
            if (b.RescueFor == ally.Id) { coming += BodyPower(b); already.Add(b); }
        // How long it will last where it stands (a fallen-back army is not being beaten now).
        long lasts = long.MaxValue;
        if (why != CallWhy.FellBack)
        {
            long dps = EnemyDps(ally.Owner, sx, sz);
            // Twice what its hit points over their damage say: it hits back, and the enemy thins as it fights.
            lasts = dps <= 0 ? long.MaxValue : BodyHp(ally) * LastsPercent / (100 * dps);
        }
        var free = new List<(int Eta, int Id, Army B)>();
        bool any = false;
        foreach (var b in _armies)
        {
            if (!FreeToRescue(b, ally)) continue;
            any = true;
            int eta = Eta(b, sx, sz);
            if (eta >= lasts) continue;
            free.Add((eta, b.Id, b));
        }
        free.Sort((p, q) => p.Eta != q.Eta ? p.Eta.CompareTo(q.Eta) : p.Id.CompareTo(q.Id));
        // What the army calling will still weigh when the last of them gets there (beaten down evenly until then).
        long AllyAt(int eta) => lasts == long.MaxValue ? allyWeight : allyWeight * System.Math.Max(0, lasts - eta) / System.Math.Max(1, lasts);
        var send = new List<(int Eta, Army B)>();
        long ours = coming;
        int last = 0;
        foreach (var (eta, _, b) in free)
        {
            if (AllyAt(last) + ours > 0 && (AllyAt(last) + ours) * 100 >= threat * ReengagePercent) break;
            send.Add((eta, b));
            ours += BodyPower(b);
            last = System.Math.Max(last, eta);
        }
        bool match = (AllyAt(last) + ours) * 100 >= threat * EvenPercent;
        Answer(ally, why, send, match, any, free.Count, already.Count);
    }

    /// <summary>Sends the armies chosen (if they would be a match), and tells the player what came of the call.</summary>
    private void Answer(Army ally, CallWhy why, List<(int Eta, Army B)> send, bool match, bool any, int freeCount, int alreadyCount)
    {
        CallAnswer answer;
        if (send.Count > 0 && match)
        {
            answer = CallAnswer.Coming;
            foreach (var (eta, b) in send) StartRescue(b, ally, eta);
        }
        else if (alreadyCount > 0) answer = CallAnswer.Coming;
        else answer = !any ? CallAnswer.NoneFree : freeCount == 0 ? CallAnswer.TooLate : CallAnswer.TooWeak;
        // Heard once a call, and again when armies set out or the answer changes. A call made again soon after the last was
        // heard, with the same answer (a fight that comes and goes, as a monster's does), is not heard again.
        bool lately = ally.CalledTick != 0 && _sim.Tick - ally.CalledTick < (long)CallGapSeconds * Tps;
        bool heard = send.Count > 0 && match || answer != ally.Answer || ally.Calling == CallWhy.None && !lately;
        ally.Calling = why;
        if (!heard) { ally.Answer = answer; return; }
        ally.Answer = answer;
        ally.CalledTick = _sim.Tick;
        // Who leads the way (soonest there) and how many are coming in all.
        Army? lead = null;
        int leadEta = int.MaxValue, count = 0;
        foreach (var b in _armies)
        {
            if (b.RescueFor != ally.Id) continue;
            count++;
            if (b.RescueEta < leadEta) (lead, leadEta) = (b, b.RescueEta);
        }
        _sim.Events.ArmyCallsHelp(ally.Owner, ally.Id, ally.PosX, ally.PosZ, why, answer, lead?.Id ?? 0, count,
            lead == null ? 0 : System.Math.Max(0, lead.RescueEta - (int)((_sim.Tick - lead.RescueSince) / Tps)));
    }

    /// <summary>How long (seconds) an army at grips with a monster watches how the fight goes before it reckons it up again.</summary>
    public const int BeastWatchSeconds = 4;

    /// <summary>
    /// The monster the army is at grips with and is losing to (an index), or -1. The monster is the biggest wild one its player
    /// sees within <see cref="SizeUpRadius"/> of it, fighting one of the player's units or fought by one of the army's main body
    /// (not a statue, a town's guard or game). A monster's armour, sweeping blows and moves make any weighing of it by its card
    /// lie, so the army watches how the fight goes instead: from <see cref="BeastWatchSeconds"/> into the fight on, it reckons
    /// from the hit points its soldiers lost and those the monster lost since the fight began how long it lasts (<see cref="Army.BeastLasts"/>) and how long the
    /// monster does (<see cref="Army.BeastKill"/>). It is losing if it goes down first, or hurts the monster not at all while
    /// losing soldiers (a flyer out of its reach).
    /// </summary>
    private int BeastTrouble(Army a)
    {
        int beast = BeastAtGrips(a);
        long tick = _sim.Tick;
        if (beast < 0)
        {
            // A lull (the monster pulled back to its den a moment) does not end the watch; a longer one does.
            if (tick - a.BeastWatch > 2L * BeastWatchSeconds * Tps) a.BeastWatch = 0;
            return -1;
        }
        var u = U;
        long ours = AliveHp(a), theirs = u.Hp[beast];
        if (a.BeastWatch == 0 || a.BeastWatched != u.Id[beast])
        {
            (a.BeastWatch, a.BeastWatched, a.BeastOurs, a.BeastTheirs) = (tick, u.Id[beast], ours, theirs);
            (a.BeastLasts, a.BeastKill) = (long.MaxValue, long.MaxValue);
            return -1;
        }
        long seconds = (tick - a.BeastWatch) / Tps;
        if (seconds >= BeastWatchSeconds)
        {
            // Over the whole fight so far: a single crushing blow or a lull is not the way it goes.
            long lost = System.Math.Max(0, a.BeastOurs - ours), hurt = a.BeastTheirs - theirs;
            a.BeastLasts = lost == 0 ? long.MaxValue : ours * seconds / lost;
            a.BeastKill = hurt <= 0 ? long.MaxValue : theirs * seconds / hurt;
        }
        return a.BeastLasts != long.MaxValue && a.BeastLasts < a.BeastKill ? beast : -1;
    }

    /// <summary>The hit points of all the army's soldiers alive (those off healing are hurt, not lost).</summary>
    private long AliveHp(Army a)
    {
        long hp = 0;
        foreach (var m in a.Roll)
            if (U.IndexOf(m.Id) is var i && i >= 0) hp += U.Hp[i];
        return hp;
    }

    /// <summary>
    /// The wild monster the army is at grips with (an index), or -1 (see <see cref="BeastTrouble"/>): the one it watches while
    /// that one is still at grips with it, else the biggest.
    /// </summary>
    private int BeastAtGrips(Army a)
    {
        if (a.Count == 0 || a.State != ArmyState.Advancing || a.Goal == ArmyGoal.None || !Fighting(a)) return -1;
        var u = U;
        _beastTargets.Clear();
        foreach (var m in a.Roll)
            if (m.InBody && u.IndexOf(m.Id) is var i && i >= 0 && u.Target[i] != 0) _beastTargets.Add(u.Target[i]);
        int best = -1;
        long r2 = (long)SizeUpRadius * SizeUpRadius;
        for (int t = 0; t < u.Count; t++)
        {
            if (u.Owner[t] != Simulation.WildPlayer || u.Hp[t] <= 0 || u.Town[t] != 0 || u.Subdued[t] || u.Aboard[t] != 0 || u.Delving[t]) continue;
            var def = _sim.Content.Units[u.Def[t]];
            if (!def.CanAttack || def.IsGame || _sim.Monsters.IsStone(t)) continue;
            if (Dist2(u.X[t].FloorToInt(), u.Z[t].FloorToInt(), a.PosX, a.PosZ) > r2) continue;
            bool grips = _beastTargets.Contains(u.Id[t]);
            if (!grips && u.Target[t] != 0 && u.IndexOf(u.Target[t]) is var v && v >= 0 && u.Owner[v] == a.Owner) grips = true;
            if (!grips || !_sim.Vision.SeesUnit(a.Owner, t)) continue;
            if (u.Id[t] == a.BeastWatched) return t; // the one it is watching, while it is still at grips with it
            if (best >= 0 && (u.Hp[t] < u.Hp[best] || u.Hp[t] == u.Hp[best] && u.Id[t] > u.Id[best])) continue;
            best = t;
        }
        return best;
    }

    private readonly List<int> _beastTargets = new();

    /// <summary>
    /// Weighs a call about a monster (<see cref="CallWhy.Beast"/>), from how the fight is going (<see cref="BeastTrouble"/>):
    /// the armies free to come that get there before the army calling is beaten, soonest first, go until with it they would
    /// win by <see cref="ReengagePercent"/>; none go if even all of them would not (<see cref="EvenPercent"/>). With them it
    /// hurts the monster faster by its weight with theirs over its own (both what is left when the last of them gets there),
    /// and lasts longer by their hit points, the monster's blows the same. A monster it cannot hurt at all (a flyer out of
    /// reach) is weighed by blows instead (<see cref="Weigh(IReadOnlyList{Army}, int)"/>).
    /// </summary>
    private void WeighBeast(Army ally)
    {
        int beast = U.IndexOf(ally.Beast);
        if (beast < 0) return;
        var (sx, sz) = (U.X[beast].FloorToInt(), U.Z[beast].FloorToInt());
        var group = new List<Army> { ally };
        foreach (var b in _armies)
            if (b.RescueFor == ally.Id) group.Add(b);
        int alreadyCount = group.Count - 1;
        long lasts = ally.BeastLasts, kill = ally.BeastKill;
        var free = new List<(int Eta, int Id, Army B)>();
        bool any = false;
        foreach (var b in _armies)
        {
            if (!FreeToRescue(b, ally)) continue;
            any = true;
            int eta = Eta(b, sx, sz);
            if (eta >= lasts) continue;
            free.Add((eta, b.Id, b));
        }
        free.Sort((p, q) => p.Eta != q.Eta ? p.Eta.CompareTo(q.Eta) : p.Id.CompareTo(q.Id));
        long allyHp = AliveHp(ally), allyPower = BodyPower(ally);
        int last = 0;
        // How it would go (percent: how long they last over how long the monster does) with the group, the last there at eta.
        long Odds()
        {
            long helpHp = 0, helpPower = 0;
            for (int k = 1; k < group.Count; k++) { helpHp += BodyHp(group[k]); helpPower += BodyPower(group[k]); }
            if (kill == long.MaxValue)
            {
                var w = Weigh(group, beast);
                return w.Why != HuntWhy.Weighed ? 0 : w.Theirs <= 0 ? 9999 : w.Ours * 100 / w.Theirs;
            }
            long left = System.Math.Max(0, lasts - last); // of the army calling, in seconds of the fight
            long hpThen = allyHp * left / System.Math.Max(1, lasts), powerThen = allyPower * left / System.Math.Max(1, lasts);
            long monsterLeft = System.Math.Max(1, kill - last); // seconds of its blows on the monster, alone
            long killThen = monsterLeft * System.Math.Max(1, allyPower) / System.Math.Max(1, powerThen + helpPower);
            long lastThen = (hpThen + helpHp) * lasts / System.Math.Max(1, allyHp);
            return lastThen * 100 / System.Math.Max(1, killThen);
        }
        var send = new List<(int Eta, Army B)>();
        foreach (var (eta, _, b) in free)
        {
            if (group.Count > 1 && Odds() >= ReengagePercent) break;
            group.Add(b);
            send.Add((eta, b));
            last = System.Math.Max(last, eta);
        }
        Answer(ally, CallWhy.Beast, send, group.Count > 1 && Odds() >= EvenPercent, any, free.Count, alreadyCount);
    }

    /// <summary>
    /// True if army <paramref name="b"/> can come to <paramref name="ally"/>'s rescue: its player's, with soldiers, Answers calls
    /// and its own judgment on (not a Manual army, not called to charge), going about a goal, not fighting, set upon or in trouble
    /// itself, not lying in wait, not seeing off a raid on a town or caravan, not in a siege, a joint attack or another rescue, not
    /// in the ally's host (its host helps it, see <c>ArmySystem.Joint.cs</c>), and within <see cref="RescueReach"/>.
    /// </summary>
    private bool FreeToRescue(Army b, Army ally)
    {
        if (b == ally || b.Owner != ally.Owner || b.Count == 0 || !b.AnswersCalls || !b.ReadsBattle || b.Committed) return false;
        if (b.State != ArmyState.Advancing || b.RescueFor != 0 || b.Relieving || b.Joint != JointStep.None || b.Step != SiegeStep.None) return false;
        if (b.Host != 0 && b.Host == ally.Host) return false;
        if (b.Goal == ArmyGoal.Ambush || b.Goal is ArmyGoal.DefendTowns or ArmyGoal.GuardCaravans && b.Target != 0) return false;
        var (sx, sz) = RescueSpot(ally);
        if (Far(b.PosX, b.PosZ, sx, sz, RescueReach)) return false;
        return !Fighting(b) && !SetUpon(b) && !InTrouble(b, out _);
    }

    /// <summary>
    /// When (seconds from now) the army's main body would get to column (x, z): the way, about <see cref="WayPercent"/> of the
    /// straight line, at the pace of its slowest soldier.
    /// </summary>
    public int Eta(Army a, int x, int z)
    {
        var u = U;
        long slowest = long.MaxValue;
        foreach (var m in a.Roll)
        {
            if (!m.InBody || u.IndexOf(m.Id) is var i && i < 0) continue;
            long cps = (_sim.Content.Units[u.Def[i]].Speed * 100).FloorToInt(); // hundredths of a column a second
            slowest = System.Math.Min(slowest, cps);
        }
        if (slowest == long.MaxValue) return int.MaxValue;
        long d = IntMath.ISqrt(Dist2(a.PosX, a.PosZ, x, z));
        return (int)System.Math.Min(int.MaxValue / 2, d * WayPercent / System.Math.Max(1, slowest));
    }

    /// <summary>The hit points of the army's main body.</summary>
    private long BodyHp(Army a)
    {
        long hp = 0;
        foreach (var m in a.Roll)
            if (m.InBody && U.IndexOf(m.Id) is var i && i >= 0) hp += U.Hp[i];
        return hp;
    }

    /// <summary>The damage a second the enemy soldiers the player sees within <see cref="SizeUpRadius"/> of column (x, z) deal, all together.</summary>
    private long EnemyDps(int player, int x, int z)
    {
        var u = U;
        long dps = 0, r2 = (long)SizeUpRadius * SizeUpRadius;
        for (int t = 0; t < u.Count; t++)
        {
            if (u.Hp[t] <= 0 || u.Subdued[t] || u.Rout[t] > 0 || u.Aboard[t] != 0) continue;
            if (u.Owner[t] >= Simulation.WildPlayer || !_sim.Truces.Hostile(player, u.Owner[t])) continue;
            if (Dist2(u.X[t].FloorToInt(), u.Z[t].FloorToInt(), x, z) > r2 || !_sim.Vision.SeesUnit(player, t)) continue;
            if (Power(t) == 0) continue;
            var def = _sim.Content.Units[u.Def[t]];
            dps += (long)def.Damage * Tps / System.Math.Max(1, def.AttackTicks);
        }
        return dps;
    }

    private void StartRescue(Army b, Army ally, int eta)
    {
        b.RescueFor = ally.Id;
        b.RescueSince = _sim.Tick;
        b.RescueEta = eta;
        if (ally.Beast != 0 && U.IndexOf(ally.Beast) is var t && t >= 0)
        {
            // A monster has no flank to turn: straight at it.
            b.RescueBeast = ally.Beast;
            b.Flank = FlankSide.Straight;
            (b.FlankX, b.FlankZ) = (U.X[t].FloorToInt(), U.Z[t].FloorToInt());
            b.Rescue = RescueStep.Flanking;
            b.Fresh = true;
            return;
        }
        b.RescueBeast = 0;
        var (sx, sz) = RescueSpot(ally);
        Enemy(b.Owner, sx, sz, out int ex, out int ez);
        // The enemy's front faces the army it fights: from it to them. With the two mixed up in one melee, whichever way the
        // rescuer comes it takes them in the flank: their front is reckoned across its way in.
        long dx = ex - ally.PosX, dz = ez - ally.PosZ;
        if (dx * dx + dz * dz < MixedUp * MixedUp) (dx, dz) = (b.PosZ - ez, ex - b.PosX);
        long len = IntMath.ISqrt(dx * dx + dz * dz);
        if (len == 0) (dx, dz, len) = (0, 1, 1);
        (b.FaceDX, b.FaceDZ) = ((int)(dx * 1024 / len), (int)(dz * 1024 / len));
        b.Flank = PickFlank(b, ex, ez);
        (b.FlankX, b.FlankZ) = FlankSpot(b, b.Flank, ex, ez);
        b.Rescue = RescueStep.Flanking;
        b.Fresh = true;
    }

    private void StopRescue(Army a)
    {
        if (a.RescueFor == 0) return;
        a.RescueFor = 0;
        a.RescueBeast = 0;
        a.Rescue = RescueStep.None;
        a.RescueClear = 0;
        a.Fresh = true;
    }

    /// <summary>
    /// The way the rescuer comes at the enemy, their middle (ex, ez): from the rear (the far side of them from the army it comes
    /// for) or a flank, whichever it gets to soonest without walking through them, the rear let be <see cref="RearBonus"/>
    /// columns further. With every way through them, the nearest.
    /// </summary>
    private FlankSide PickFlank(Army b, int ex, int ez) => PickFlank(b.PosX, b.PosZ, b.FaceDX, b.FaceDZ, ex, ez);

    /// <summary><see cref="PickFlank(Army, int, int)"/> for whoever comes from (x, z), the enemy's front facing (faceDX, faceDZ) (1024 a column).</summary>
    private FlankSide PickFlank(int x, int z, int faceDX, int faceDZ, int ex, int ez)
    {
        FlankSide best = FlankSide.Rear, nearest = FlankSide.Rear;
        long bestD = long.MaxValue, nearestD = long.MaxValue;
        foreach (var side in new[] { FlankSide.Rear, FlankSide.Left, FlankSide.Right })
        {
            var (fx, fz) = FlankSpot(faceDX, faceDZ, side, ex, ez);
            long d = IntMath.ISqrt(Dist2(x, z, fx, fz)) - (side == FlankSide.Rear ? RearBonus : 0);
            if (d < nearestD) (nearest, nearestD) = (side, d);
            if (PastEnemy(x, z, fx, fz, ex, ez) || d >= bestD) continue;
            (best, bestD) = (side, d);
        }
        return bestD == long.MaxValue ? nearest : best;
    }

    /// <summary>
    /// The spot <see cref="FlankDistance"/> columns past the enemy's middle (ex, ez) on that side, the enemy's front facing the
    /// way the rescuer took it to face when it set out (<see cref="Army.FaceDX"/>).
    /// </summary>
    private (int X, int Z) FlankSpot(Army b, FlankSide side, int ex, int ez) => FlankSpot(b.FaceDX, b.FaceDZ, side, ex, ez);

    /// <summary><see cref="FlankSpot(Army, FlankSide, int, int)"/> with the enemy's front facing (faceDX, faceDZ) (1024 a column).</summary>
    private (int X, int Z) FlankSpot(int faceDX, int faceDZ, FlankSide side, int ex, int ez)
    {
        long dx = faceDX, dz = faceDZ;
        var (ox, oz) = side switch
        {
            FlankSide.Left => (-dz, dx),
            FlankSide.Right => (dz, -dx),
            _ => (dx, dz),
        };
        int x = (int)System.Math.Clamp(ex + ox * FlankDistance / 1024, 0, _sim.World.SizeX - 1);
        int z = (int)System.Math.Clamp(ez + oz * FlankDistance / 1024, 0, _sim.World.SizeZ - 1);
        return (x, z);
    }

    /// <summary>
    /// For an army answering a call: round to the enemy's flank or rear without picking a fight, waiting there for an ally that
    /// fell back to go back in, then falling on them. True while it is rescuing (its goal waits).
    /// </summary>
    private bool GoRescue(Army a, List<int> body)
    {
        if (a.RescueFor == 0 || Get(a.RescueFor) is not { } ally) return false;
        if (a.RescueBeast != 0) return GoRescueBeast(a, ally, body);
        var (sx, sz) = RescueSpot(ally);
        Enemy(a.Owner, sx, sz, out int ex, out int ez);
        if (a.Rescue != RescueStep.Striking)
        {
            var (fx, fz) = FlankSpot(a, a.Flank, ex, ez);
            // The enemy moved on: after them, round to where their flank is now.
            if (Far(fx, fz, a.FlankX, a.FlankZ, FlankRadius)) { (a.FlankX, a.FlankZ) = (fx, fz); body = BodyAll(a); }
            bool there = !Far(a.PosX, a.PosZ, a.FlankX, a.FlankZ, FlankRadius);
            bool caught = SetUpon(a);
            if (there && ally.State == ArmyState.FallingBack && !caught)
            {
                // Round them: it waits on their flank for the army it came for to go back in.
                if (a.Rescue != RescueStep.Waiting) { a.Rescue = RescueStep.Waiting; body = BodyAll(a); }
                var go = new List<int>();
                foreach (int i in body)
                    if (Far(U.X[i].FloorToInt(), U.Z[i].FloorToInt(), a.FlankX, a.FlankZ, HoldRadius)) go.Add(i);
                if (go.Count > 0) Issue(new MoveCommand(a.Owner, Ids(go), a.FlankX, a.FlankZ));
                return true;
            }
            if (there || caught)
            {
                // It falls on them: the enemy round the fight, taken from behind or the side, is shaken (unless it was caught first).
                a.Rescue = RescueStep.Striking;
                if (!caught) Shake(a, ex, ez);
                _sim.Events.ArmyFlankStrike(a.Owner, a.Id, ally.Id, ex, ez, a.Flank);
                body = BodyAll(a);
            }
            else
            {
                if (a.Rescue == RescueStep.Waiting) a.Rescue = RescueStep.Flanking;
                if (body.Count == 0) return true;
                if (a.Formation && body.Count >= 2)
                {
                    // A line across the way to the enemy, marching without picking a fight.
                    long dx = ex - a.FlankX, dz = ez - a.FlankZ;
                    long len = IntMath.ISqrt(dx * dx + dz * dz);
                    if (len == 0) (dx, dz, len) = (0, 1, 1);
                    int half = System.Math.Max(1, body.Count * 3 / 8);
                    int px = (int)(-dz * half / len), pz = (int)(dx * half / len);
                    int mx = _sim.World.SizeX - 1, mz = _sim.World.SizeZ - 1;
                    Issue(new FormationMoveCommand(a.Owner, Ids(body), System.Math.Clamp(a.FlankX + px, 0, mx), System.Math.Clamp(a.FlankZ + pz, 0, mz),
                        System.Math.Clamp(a.FlankX - px, 0, mx), System.Math.Clamp(a.FlankZ - pz, 0, mz)));
                }
                else Issue(new MoveCommand(a.Owner, Ids(body), a.FlankX, a.FlankZ));
                return true;
            }
        }
        if (body.Count > 0) March(a, body, ex, ez, ex + ex - a.PosX, ez + ez - a.PosZ);
        return true;
    }

    /// <summary>
    /// For an army answering a call about a monster: it marches on the monster, fighting what it meets, and falls on it once
    /// within <see cref="SizeUpRadius"/> (the horn, as for a blow from the flank; a monster is not shaken). True while it is
    /// rescuing.
    /// </summary>
    private bool GoRescueBeast(Army a, Army ally, List<int> body)
    {
        int t = U.IndexOf(a.RescueBeast);
        if (t < 0 || U.Hp[t] <= 0) return true; // gone: Release sends it back to its goal
        int bx = U.X[t].FloorToInt(), bz = U.Z[t].FloorToInt();
        (a.FlankX, a.FlankZ) = (bx, bz);
        if (a.Rescue != RescueStep.Striking && (!Far(a.PosX, a.PosZ, bx, bz, SizeUpRadius) || SetUpon(a)))
        {
            a.Rescue = RescueStep.Striking;
            _sim.Events.ArmyFlankStrike(a.Owner, a.Id, ally.Id, bx, bz, FlankSide.Straight);
            body = BodyAll(a);
        }
        if (body.Count > 0) March(a, body, bx, bz, bx + bx - a.PosX, bz + bz - a.PosZ);
        return true;
    }

    /// <summary>Every soldier of the army's main body not off healing (indexes), for orders given to all at once.</summary>
    private List<int> BodyAll(Army a)
    {
        var all = new List<int>();
        foreach (var m in a.Roll)
            if (m.InBody && !m.Healing && U.IndexOf(m.Id) is var i && i >= 0 && !_taken.Contains(m.Id)) all.Add(i);
        return all;
    }

    /// <summary>The enemy within <see cref="FlankShakeRadius"/> of their middle loses morale to a blow from the flank or rear.</summary>
    private void Shake(Army a, int ex, int ez) => Shake(a.Owner, a.Flank, ex, ez);

    /// <summary>The same for a blow by <paramref name="owner"/>'s soldiers from <paramref name="side"/>.</summary>
    private void Shake(int owner, FlankSide side, int ex, int ez)
    {
        var u = U;
        var hit = new List<int>();
        long r2 = (long)FlankShakeRadius * FlankShakeRadius;
        for (int t = 0; t < u.Count; t++)
        {
            if (u.Hp[t] <= 0 || u.Owner[t] >= Simulation.WildPlayer || !_sim.Truces.Hostile(owner, u.Owner[t])) continue;
            if (Dist2(u.X[t].FloorToInt(), u.Z[t].FloorToInt(), ex, ez) <= r2) hit.Add(t);
        }
        if (hit.Count > 0) _sim.Combat.ShakeAmbushed(hit, side == FlankSide.Rear ? RearMorale : SideMorale);
    }

    /// <summary>
    /// The weight an army counts as fighting with it beside its own because of rescues: for a rescuer, the army it came for
    /// and the other rescuers of it (sent because together they are a match); for an army rescued, its rescuers within
    /// <see cref="SizeUpRadius"/> of column (x, z).
    /// </summary>
    private long Rescuers(Army a, int x, int z)
    {
        long p = 0;
        if (a.Relieving) return Relieved(a); // its player's soldiers at the fight it came to relieve (ArmySystem.Relief.cs)
        if (a.RescueFor != 0 && Get(a.RescueFor) is { } ally)
        {
            p += ally.State == ArmyState.FallingBack ? RegroupOdds(ally).Ours : BodyPower(ally);
            foreach (var b in _armies)
                if (b != a && b.RescueFor == ally.Id) p += BodyPower(b);
            return p;
        }
        foreach (var b in _armies)
        {
            if (b.RescueFor != a.Id || b.State != ArmyState.Advancing || Far(b.PosX, b.PosZ, x, z, SizeUpRadius)) continue;
            p += BodyPower(b);
        }
        return p;
    }

    /// <summary>The armies (ascending id) on their way to the army's rescue, or at it.</summary>
    public List<Army> RescuersOf(Army a)
    {
        var list = new List<Army>();
        foreach (var b in _armies)
            if (b.RescueFor == a.Id) list.Add(b);
        return list;
    }

    /// <summary>The words for a side a rescuer comes at the enemy from.</summary>
    public static string FlankWords(FlankSide side) => side switch
    {
        FlankSide.Rear => "from the rear",
        FlankSide.Straight => "head on",
        _ => "from the flank",
    };

    /// <summary>Why an army calls for help, for the player.</summary>
    public static string CallText(CallWhy why) => why switch
    {
        CallWhy.Pinned => "is pinned down by a stronger enemy",
        CallWhy.FellBack => "fell back outmatched",
        CallWhy.Beast => "is losing its fight with a monster",
        _ => "is losing its fight",
    };

    private void MixRescues(System.Action<long> mix)
    {
        foreach (var a in _armies)
        {
            mix(a.AnswersCalls ? 1 : 0); mix(a.RescueFor); mix((int)a.Rescue); mix((int)a.Flank); mix(a.FlankX); mix(a.FlankZ); mix(a.FaceDX); mix(a.FaceDZ);
            mix(a.RescueEta); mix(a.RescueClear); mix(a.RescueSince); mix((int)a.Calling); mix((int)a.Answer); mix(a.CalledTick); mix(a.Beast); mix(a.RescueBeast); mix(a.BeastWatch); mix(a.BeastWatched); mix(a.BeastOurs); mix(a.BeastTheirs); mix(a.BeastLasts); mix(a.BeastKill);
        }
    }
}
