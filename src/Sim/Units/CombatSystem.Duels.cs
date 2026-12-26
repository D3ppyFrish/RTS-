using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>How a hero duel ended (see <see cref="CombatSystem.DuelEnd"/>).</summary>
public enum DuelOutcome : byte
{
    /// <summary>One of the two fell: the other won.</summary>
    Fell,
    /// <summary>One of the two walked out of it on its player's order, or broke and ran: the other won.</summary>
    Yielded,
    /// <summary>Neither fell in <see cref="CombatSystem.DuelTicks"/>: they parted, and nobody won.</summary>
    Drawn,
}

/// <summary>
/// Hero duels (see "Hero duels" in docs/rules.md): when two enemy heroes meet in a fight, one can call the other out to
/// a duel, a short one-on-one in a ring the soldiers round them leave clear.
/// <list type="bullet">
/// <item><b>Calling out</b> (<see cref="StepChallenges"/>, twice a second): a player's melee hero fighting on its own with
/// hero tactics (not Off) and not hurt weighs each enemy melee hero within <see cref="ChallengeRadius"/> columns that it sees,
/// one-on-one (hit points times damage a second, as <see cref="Might"/>), and calls out the one it beats most if it beats it by its
/// boldness's mark (<see cref="ChallengePercent"/>); a hero whose side is losing the fight round it gambles on less
/// (<see cref="DesperatePercent"/>).</item>
/// <item><b>Answering</b>: the one called out takes it up if it is a match by its own mark (<see cref="AcceptPercent"/>,
/// lower than the calling out: a refusal costs), more readily with its side losing, and only when it is the stronger with its
/// side clearly winning (no need to risk itself then). A refusal shames its side round it (<see cref="RefuseMorale"/>
/// less morale) and heartens the other side's; neither hero is called out or calls out again for <see cref="RestTicks"/>.</item>
/// <item><b>The duel</b>: the two square off for <see cref="SquareTicks"/>, then fight only each other, and nobody else
/// fights them: no unit picks either as a target, and the players' soldiers in the ring (<see cref="RingRadius"/> columns
/// round the middle between them) step out of it. Each blow one lands on the other may be parried (<see cref="ParryPercent"/>),
/// and a blow that leaves the other at or under <see cref="FinishPercent"/> of its hit points is the finishing move: it
/// kills it outright, heroes and all. Orders their side's armies or hero tactics give them wait; a move or stop order of
/// the player's walks the hero out of it, yielding. A duel with no winner after <see cref="DuelTicks"/> is drawn.</item>
/// <item><b>What it is worth</b>: the winner takes heart and <see cref="WinRenown"/> renown; its side round the ring
/// (<see cref="CheerRadius"/> columns) takes <see cref="WinMorale"/> morale and the loser's side loses as much (less for a
/// yield, <see cref="YieldMorale"/>), so a duel can break the losing side's soldiers.</item>
/// </list>
/// Ranged heroes, casters and the Master Builder do not duel; neither do monsters. All numbers are first guesses for playtesting.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>
    /// Columns within which a hero calls out an enemy hero: across the fight, not only blade to blade (it was 10, and in long
    /// computer matches rival heroes in the same battle were seldom that close), the two striding to meet in the ring.
    /// </summary>
    public const int ChallengeRadius = 18;

    /// <summary>
    /// Columns within which a hero free to duel, fighting on its own, goes to meet a rival hero it sees and would call out but
    /// that stands further off than <see cref="ChallengeRadius"/>: it makes for it through the fight (issue #613: rival heroes in
    /// the same battle seldom came within the challenge radius by themselves, so duels were rare).
    /// </summary>
    public const int SeekRadius = 40;

    /// <summary>Columns round the middle between the two that their duel's ring takes.</summary>
    public const int RingRadius = 4;

    /// <summary>Columns round the ring within which each side takes heart, or loses it, as a duel ends or is refused.</summary>
    public const int CheerRadius = 16;

    /// <summary>Ticks the two square off before the first blow.</summary>
    public const int SquareTicks = Tps * 3 / 2;

    /// <summary>Ticks a duel lasts at most: then it is drawn.</summary>
    public const int DuelTicks = 40 * Tps;

    /// <summary>Ticks a hero that refused, or fought a duel, is neither called out nor calls out.</summary>
    public const int RestTicks = 20 * Tps;

    /// <summary>Percent of a duelist's blows on the other that are parried.</summary>
    public const int ParryPercent = 30;

    /// <summary>Hit points (percent) at or under which a blow in a duel is the finishing move.</summary>
    public const int FinishPercent = 15;

    /// <summary>Renown the winner of a duel earns (half for a yield).</summary>
    public const int WinRenown = 120;

    /// <summary>Morale the winner's side takes, and the loser's side loses, as a duel is won by a fall.</summary>
    public const int WinMorale = 30;

    /// <summary>Morale each side takes or loses as a duel is won by a yield.</summary>
    public const int YieldMorale = 20;

    /// <summary>Morale the refuser's side loses, and the challenger's takes, as a duel is refused.</summary>
    public const int RefuseMorale = 10;

    /// <summary>
    /// How much (percent of the other's might) the hero needs to call it out, by its boldness. A Steady hero calls out an
    /// equal (it was 110, Cautious 150 and Bold 90: the champions are near equals, so only the orc warchief, the strongest,
    /// ever called anyone out, issue #613).
    /// </summary>
    public static int ChallengePercent(HeroBoldness b) => b switch
    {
        HeroBoldness.Cautious => 130,
        HeroBoldness.Bold => 70,
        _ => 90,
    };

    /// <summary>How much (percent of the other's might) the hero needs to take a duel up, by its boldness.</summary>
    public static int AcceptPercent(HeroBoldness b) => b switch
    {
        HeroBoldness.Cautious => 100,
        HeroBoldness.Bold => 55,
        _ => 75,
    };

    /// <summary>Percent less a hero needs, to call out or to take up a duel, when its side is losing the fight round it.</summary>
    public const int DesperatePercent = 25;

    /// <summary>A duel being fought: the two heroes (unit ids; <see cref="A"/> called out <see cref="B"/>), their sides, where its ring is and when it began.</summary>
    public readonly record struct DuelInfo(int A, int B, int OwnerA, int OwnerB, Fix64 X, int Y, Fix64 Z, long Began)
    {
        /// <summary>The tick the two may strike from: before it they square off.</summary>
        public long Fights => Began + SquareTicks;
    }

    /// <summary>A hero calling another out (for drawing; not part of the state): taken up or refused.</summary>
    public readonly record struct Challenge(long Tick, int By, int To, bool Taken, Fix64 X, int Y, Fix64 Z);

    /// <summary>A duel that ended (for drawing; not part of the state): the winner and the loser (0 if drawn), and how.</summary>
    public readonly record struct DuelEnd(long Tick, int Winner, int Loser, DuelOutcome Outcome, Fix64 X, int Y, Fix64 Z);

    private readonly List<DuelInfo> _duels = new();
    // By hero id: the tick it may duel again.
    private readonly SortedDictionary<int, long> _duelRest = new();
    private readonly List<Challenge> _challenges = new();
    private readonly List<DuelEnd> _duelEnds = new();
    private readonly List<int> _duelNear = new();
    private readonly List<int> _restDone = new();

    /// <summary>The duels being fought now, oldest first.</summary>
    public IReadOnlyList<DuelInfo> Duels => _duels;

    /// <summary>Ticks a challenge or a duel's end stays in <see cref="Challenges"/> and <see cref="DuelEnds"/>.</summary>
    public const int DuelShownTicks = 3 * Tps;

    /// <summary>The challenges of the last <see cref="DuelShownTicks"/>, oldest first.</summary>
    public IReadOnlyList<Challenge> Challenges => _challenges;

    /// <summary>The duels that ended in the last <see cref="DuelShownTicks"/>, oldest first.</summary>
    public IReadOnlyList<DuelEnd> DuelEnds => _duelEnds;

    /// <summary>Duels fought (taken up) since the match began.</summary>
    public long DuelsFought { get; private set; }
    /// <summary>Duels refused since the match began.</summary>
    public long DuelsRefused { get; private set; }
    /// <summary>Duels won by a fall, by a yield, and drawn, since the match began.</summary>
    public long DuelFalls { get; private set; }
    public long DuelYields { get; private set; }
    public long DuelDraws { get; private set; }
    /// <summary>Blows parried in duels since the match began.</summary>
    public long Parries { get; private set; }
    /// <summary>Finishing moves that ended duels since the match began.</summary>
    public long DuelFinishers { get; private set; }
    /// <summary>Times a hero set out to meet a rival hero further off than the challenge radius (see <see cref="SeekRadius"/>) since the match began.</summary>
    public long DuelSeeks { get; private set; }
    /// <summary>Times a soldier stepped out of a duel's ring since the match began.</summary>
    public long RingClears { get; private set; }

    /// <summary>The index in <see cref="Duels"/> of the duel unit id <paramref name="id"/> fights, or -1.</summary>
    private int DuelIndex(int id)
    {
        for (int k = 0; k < _duels.Count; k++)
            if (_duels[k].A == id || _duels[k].B == id) return k;
        return -1;
    }

    /// <summary>True if unit i is fighting a duel now.</summary>
    public bool InDuel(int i) => _duels.Count > 0 && (uint)i < (uint)U.Count && DuelIndex(U.Id[i]) >= 0;

    /// <summary>The index of unit i's foe in its duel, or -1 if it fights none.</summary>
    public int DuelFoe(int i)
    {
        if (_duels.Count == 0 || (uint)i >= (uint)U.Count) return -1;
        int k = DuelIndex(U.Id[i]);
        if (k < 0) return -1;
        var d = _duels[k];
        return U.IndexOf(d.A == U.Id[i] ? d.B : d.A);
    }

    /// <summary>True if unit i may not fight unit t because of a duel: one of them duels, and not the other.</summary>
    private bool DuelBars(int i, int t)
    {
        if (_duels.Count == 0) return false;
        var u = U;
        int a = DuelIndex(u.Id[i]), b = DuelIndex(u.Id[t]);
        return (a >= 0 || b >= 0) && a != b;
    }

    /// <summary>True if units i and t fight each other in a duel, and are past squaring off.</summary>
    private bool Dueling(int i, int t)
    {
        if (_duels.Count == 0) return false;
        int k = DuelIndex(U.Id[i]);
        return k >= 0 && k == DuelIndex(U.Id[t]) && _sim.Tick >= _duels[k].Fights;
    }

    /// <summary>True if unit i can fight a duel at all: a player's living melee hero, on its feet, tactics on, free and rested.</summary>
    private bool CanDuel(int i)
    {
        var u = U;
        if (u.Hp[i] <= 0 || !_sim.Heroes.IsHero(i) || u.Boldness[i] == HeroBoldness.Off) return false;
        var def = Def(i);
        if (def.IsRanged || def.Flies || def.IsBoat || def.Machine || def.Role is UnitRole.Worker or UnitRole.Caster) return false;
        if (u.Aboard[i] != 0 || u.Rout[i] > 0 || u.Subdued[i] || u.Asleep[i] > 0 || u.Frozen[i] > 0 || u.Molting[i] > 0
            || u.Delving[i] || u.Guise[i] != 0 || u.Penned[i] != 0 || u.RunStage[i] != 0 || u.PatchingUp[i] || u.Job[i] != UnitJob.None) return false;
        if (u.Rejoin[i] != 0 || Hurt(i) || InDuel(i)) return false;
        return !(_duelRest.TryGetValue(u.Id[i], out long rest) && rest > _sim.Tick);
    }

    /// <summary>Ahead of the units' blows: duels ending, the rings cleared, and heroes calling each other out.</summary>
    private void StepDuels()
    {
        long tick = _sim.Tick;
        int old = 0;
        while (old < _challenges.Count && _challenges[old].Tick <= tick - DuelShownTicks) old++;
        _challenges.RemoveRange(0, old);
        old = 0;
        while (old < _duelEnds.Count && _duelEnds[old].Tick <= tick - DuelShownTicks) old++;
        _duelEnds.RemoveRange(0, old);
        if (_duelRest.Count > 0 && tick % Tps == 0)
        {
            _restDone.Clear();
            foreach (var (id, until) in _duelRest)
                if (until <= tick) _restDone.Add(id);
            foreach (int id in _restDone) _duelRest.Remove(id);
        }
        for (int k = _duels.Count - 1; k >= 0; k--) CheckDuel(k);
        for (int k = 0; k < _duels.Count; k++) ClearRing(k);
        StepChallenges();
    }

    /// <summary>Duel k goes on, or ends: a fall, a yield (the hero broke, was taken out of it) or the time running out.</summary>
    private void CheckDuel(int k)
    {
        var u = U;
        var d = _duels[k];
        int a = u.IndexOf(d.A), b = u.IndexOf(d.B);
        bool aUp = a >= 0 && u.Hp[a] > 0, bUp = b >= 0 && u.Hp[b] > 0;
        if (!aUp && !bUp) { EndDuel(k, 0, 0, DuelOutcome.Drawn); return; }
        if (!aUp) { EndDuel(k, d.B, d.A, DuelOutcome.Fell); return; }
        if (!bUp) { EndDuel(k, d.A, d.B, DuelOutcome.Fell); return; }
        if (OutOfDuel(a)) { EndDuel(k, d.B, d.A, DuelOutcome.Yielded); return; }
        if (OutOfDuel(b)) { EndDuel(k, d.A, d.B, DuelOutcome.Yielded); return; }
        if (!Hostile(u.Owner[a], u.Owner[b]) || _sim.Tick - d.Began >= DuelTicks) { EndDuel(k, 0, 0, DuelOutcome.Drawn); return; }
        // The ring follows the two as they circle each other.
        _duels[k] = d with { X = (u.X[a] + u.X[b]) / 2, Z = (u.Z[a] + u.Z[b]) / 2, Y = Math.Min(u.Y[a], u.Y[b]) };
    }

    /// <summary>True if duelist i can fight no longer: it broke and ran, was taken aboard, fell asleep, was frozen or beaten.</summary>
    private bool OutOfDuel(int i)
    {
        var u = U;
        return u.Rout[i] > 0 || u.Aboard[i] != 0 || u.Subdued[i] || u.Asleep[i] > 0 || u.Frozen[i] > 0 || u.Penned[i] != 0 || u.Owner[i] >= Simulation.WildPlayer;
    }

    /// <summary>Ends duel k: the winner (unit id, 0 for none) and its side take heart, the loser's side loses it.</summary>
    private void EndDuel(int k, int winner, int loser, DuelOutcome how)
    {
        var u = U;
        var d = _duels[k];
        _duels.RemoveAt(k);
        long tick = _sim.Tick;
        foreach (int id in new[] { d.A, d.B })
        {
            _duelRest[id] = tick + RestTicks;
            int i = u.IndexOf(id);
            if (i < 0 || u.Hp[i] <= 0) continue;
            // Back to fighting on its own, the duel's chasing dropped.
            if (u.Target[i] == (id == d.A ? d.B : d.A)) u.Target[i] = 0;
            if (u.Order[i] == UnitOrder.Chase) Halt(i);
        }
        _duelEnds.Add(new DuelEnd(tick, winner, loser, how, d.X, d.Y, d.Z));
        switch (how)
        {
            case DuelOutcome.Fell: DuelFalls++; break;
            case DuelOutcome.Yielded: DuelYields++; break;
            default: DuelDraws++; break;
        }
        int defA = DefOf(d.A, -1), defB = DefOf(d.B, -1);
        if (how == DuelOutcome.Drawn)
        {
            _sim.Events.DuelEnded(d.OwnerA, d.X, d.Y, d.Z, d.A, defA, defB, 2);
            _sim.Events.DuelEnded(d.OwnerB, d.X, d.Y, d.Z, d.B, defB, defA, 2);
            return;
        }
        int wOwner = winner == d.A ? d.OwnerA : d.OwnerB, lOwner = winner == d.A ? d.OwnerB : d.OwnerA;
        int w = u.IndexOf(winner);
        if (w >= 0 && u.Hp[w] > 0)
        {
            u.Morale[w] = Math.Max(u.Morale[w], MaxMorale);
            _sim.Heroes.Earn(w, how == DuelOutcome.Fell ? WinRenown : WinRenown / 2);
        }
        int swing = how == DuelOutcome.Fell ? WinMorale : YieldMorale;
        Hearten(d.X, d.Y, d.Z, wOwner, swing, winner);
        Hearten(d.X, d.Y, d.Z, lOwner, -swing, loser);
        int wDef = winner == d.A ? defA : defB, lDef = winner == d.A ? defB : defA;
        int code = how == DuelOutcome.Fell ? 0 : 3;
        _sim.Events.DuelEnded(wOwner, d.X, d.Y, d.Z, winner, wDef, lDef, code);
        _sim.Events.DuelEnded(lOwner, d.X, d.Y, d.Z, loser, lDef, wDef, code + 1);
    }

    private int DefOf(int id, int none)
    {
        int i = U.IndexOf(id);
        return i >= 0 ? U.Def[i] : _lastDefs.TryGetValue(id, out int def) ? def : none;
    }

    // The duelists' unit types, by id, so a duel's end can name one that fell (they are kept while it is fought).
    private readonly SortedDictionary<int, int> _lastDefs = new();

    /// <summary>The side of <paramref name="owner"/> (and its allies) within <see cref="CheerRadius"/> of (x, z) takes <paramref name="amount"/> morale (or loses it), but not unit id <paramref name="not"/>.</summary>
    private void Hearten(Fix64 x, int y, Fix64 z, int owner, int amount, int not)
    {
        if (owner < 0 || owner >= Simulation.WildPlayer || amount == 0) return;
        var u = U;
        Near(x, y, z, Fix64.FromInt(CheerRadius), MoraleHeight * 2, owner, allies: true, _duelNear);
        foreach (int j in _duelNear)
        {
            if (u.Id[j] == not || u.Hp[j] <= 0 || !Frightened(j) && amount < 0) continue;
            u.Morale[j] = Math.Clamp(u.Morale[j] + amount, 0, MaxMorale);
        }
    }

    /// <summary>
    /// Every few ticks the players' soldiers standing in duel k's ring, free to (as from a boss's ring), step out of it,
    /// straight away from its middle.
    /// </summary>
    private void ClearRing(int k)
    {
        long tick = _sim.Tick;
        if ((tick + k) % 4 != 0) return;
        var u = U;
        var d = _duels[k];
        Fix64 r = Fix64.FromInt(RingRadius);
        for (int side = 0; side < 2; side++)
        {
            Near(d.X, d.Y, d.Z, r + Fix64.Half, MoveHeight, side == 0 ? d.OwnerA : d.OwnerB, allies: true, _duelNear);
            foreach (int j in _duelNear)
            {
                if (u.Id[j] == d.A || u.Id[j] == d.B || InDuel(j) || !FreeToDodge(j)) continue;
                Fix64 dx = u.X[j] - d.X, dz = u.Z[j] - d.Z;
                Fix64 len = Fix64.Sqrt(dx * dx + dz * dz);
                if (len < Fix64.Half) (dx, dz, len) = ((u.Id[j] & 1) == 0 ? Fix64.One : -Fix64.One, Fix64.Zero, Fix64.One);
                if (!StepOut(j, d.X, d.Z, dx / len, dz / len, r + DodgeMargin)) continue;
                u.Kite[j] = Tps;
                u.Target[j] = 0;
                RingClears++;
            }
        }
    }

    /// <summary>Twice a second: each hero free to duel looks for an enemy hero to call out (see the class notes).</summary>
    private void StepChallenges()
    {
        if (_sim.Tick % TacticsTicks != 0) return;
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            if (!CanDuel(i) || !(OwnFight(i) || u.Combat[i] == CombatOrder.Attack)) continue;
            int owner = u.Owner[i];
            Near(u.X[i], u.Y[i], u.Z[i], Fix64.FromInt(SeekRadius), MeleeSearchHeight, owner, allies: false, _duelNear);
            int best = -1, far = -1;
            long bestOdds = 0, farOdds = 0;
            long mine = Might(i);
            if (mine <= 0) continue;
            var challenge = Fix64.FromInt(ChallengeRadius);
            foreach (int j in _duelNear)
            {
                if (u.Owner[j] >= Simulation.WildPlayer || !CanDuel(j) || !_sim.Vision.SeesUnit(owner, j)) continue;
                // Walking off on a plain move it does not hear the call.
                if (u.Order[j] == UnitOrder.Move && !u.FightsOnTheWay(j)) continue;
                long theirs = Math.Max(1, Might(j));
                long odds = mine * 100 / theirs;
                if (Within(i, j, challenge))
                {
                    if (odds > bestOdds || (odds == bestOdds && best >= 0 && u.Id[j] < u.Id[best])) (best, bestOdds) = (j, odds);
                }
                else if (odds > farOdds || (odds == farOdds && far >= 0 && u.Id[j] < u.Id[far])) (far, farOdds) = (j, odds);
            }
            if (best >= 0)
            {
                int need = ChallengePercent(u.Boldness[i]);
                if (Losing(i, best)) need -= DesperatePercent;
                if (bestOdds >= need) CallOut(i, best);
                continue;
            }
            if (far >= 0) Seek(i, far, farOdds);
        }
    }

    /// <summary>
    /// Hero i, fighting on its own with no rival hero within <see cref="ChallengeRadius"/>, sees hero j further off (within
    /// <see cref="SeekRadius"/>): if it would call j out, it makes for it, fighting through whoever stands in its way, to call
    /// it out once near enough. An attack order of its player's, a guard or holding its ground keeps it where it was told.
    /// </summary>
    private void Seek(int i, int j, long odds)
    {
        var u = U;
        if (!OwnFight(i) || u.Target[i] == u.Id[j]) return;
        int need = ChallengePercent(u.Boldness[i]);
        if (Losing(i, j)) need -= DesperatePercent;
        if (odds < need) return;
        // Already at a rival hero (or a boss) of its own choosing: it fights that one out first.
        if (u.Target[i] != 0 && u.IndexOf(u.Target[i]) is var t && t >= 0 && Def(t).Hero) return;
        u.Target[i] = u.Id[j];
        u.TargetBuilding[i] = 0;
        u.ChaseRetry[i] = 0;
        DuelSeeks++;
    }

    /// <summary>
    /// True if hero i keeps after rival hero t beyond its sight because it goes to meet it for a duel (see <see cref="Seek"/>):
    /// both still free to duel, i fighting on its own, t seen and within <see cref="SeekRadius"/>.
    /// </summary>
    private bool SeeksDuel(int i, int t)
    {
        var u = U;
        if (!_sim.Heroes.IsHero(t) || !_sim.Heroes.IsHero(i) || u.Owner[t] >= Simulation.WildPlayer) return false;
        return Within(i, t, Fix64.FromInt(SeekRadius)) && OwnFight(i) && CanDuel(i) && CanDuel(t) && _sim.Vision.SeesUnit(u.Owner[i], t);
    }

    /// <summary>True if hero i's side round it is losing the fight with hero j's: under two thirds of its might.</summary>
    private bool Losing(int i, int j) => SideMight(i) * 3 < SideMight(j) * 2;

    /// <summary>True if called-out hero j takes up hero i's call (see the class notes).</summary>
    public bool Accepts(int j, int i)
    {
        long mine = Might(j), theirs = Math.Max(1, Might(i));
        long odds = mine * 100 / theirs;
        int need = AcceptPercent(U.Boldness[j]);
        if (Losing(j, i)) need -= DesperatePercent;
        // Its side well ahead: it need not risk itself, unless it is the stronger.
        else if (SideMight(j) >= SideMight(i) * 2) need = Math.Max(need, 100);
        return odds >= need;
    }

    /// <summary>Hero i calls out hero j: a duel begins, or j refuses.</summary>
    private void CallOut(int i, int j)
    {
        var u = U;
        long tick = _sim.Tick;
        Fix64 x = (u.X[i] + u.X[j]) / 2, z = (u.Z[i] + u.Z[j]) / 2;
        int y = Math.Min(u.Y[i], u.Y[j]);
        bool taken = Accepts(j, i);
        _challenges.Add(new Challenge(tick, u.Id[i], u.Id[j], taken, x, y, z));
        if (!taken)
        {
            DuelsRefused++;
            _duelRest[u.Id[i]] = tick + RestTicks;
            _duelRest[u.Id[j]] = tick + RestTicks;
            Hearten(x, y, z, u.Owner[i], RefuseMorale, 0);
            Hearten(x, y, z, u.Owner[j], -RefuseMorale, 0);
            _sim.Events.DuelRefused(u.Owner[i], x, y, z, u.Id[i], u.Def[i], u.Def[j], 0);
            _sim.Events.DuelRefused(u.Owner[j], x, y, z, u.Id[j], u.Def[j], u.Def[i], 1);
            return;
        }
        DuelsFought++;
        _duels.Add(new DuelInfo(u.Id[i], u.Id[j], u.Owner[i], u.Owner[j], x, y, z, tick));
        _lastDefs[u.Id[i]] = u.Def[i];
        _lastDefs[u.Id[j]] = u.Def[j];
        while (_lastDefs.Count > 64) _lastDefs.Remove(First(_lastDefs));
        foreach (int k in new[] { i, j })
        {
            u.Target[k] = u.Id[k == i ? j : i];
            u.TargetBuilding[k] = u.BreachFor[k] = 0;
            u.Kite[k] = 0;
        }
        _sim.Events.DuelBegun(u.Owner[i], x, y, z, u.Id[i], u.Def[i], u.Def[j]);
        _sim.Events.DuelBegun(u.Owner[j], x, y, z, u.Id[j], u.Def[j], u.Def[i]);
    }

    private static int First(SortedDictionary<int, int> d)
    {
        foreach (var (k, _) in d) return k;
        return 0;
    }

    /// <summary>
    /// Duelist i's turn in the units' step: it goes for its foe alone, whatever it was told (orders wait), squaring off
    /// before the first blow. True if it is a duelist (and so has had its turn).
    /// </summary>
    private bool StepDuelist(int i)
    {
        int foe = DuelFoe(i);
        if (foe < 0) return false;
        var u = U;
        var def = Def(i);
        int k = DuelIndex(u.Id[i]);
        bool squaring = _sim.Tick < _duels[k].Fights;
        u.Target[i] = u.Id[foe];
        u.TargetBuilding[i] = u.BreachFor[i] = 0;
        u.Kite[i] = 0;
        u.ChaseRetry[i] = 0;
        if (InReach(i, def, foe, null))
        {
            if (u.Order[i] != UnitOrder.Idle) Halt(i);
            if (!squaring && u.Cooldown[i] == 0 && _pending[foe] < u.Hp[foe] && Hit(i, def, foe, null))
                u.Cooldown[i] = BossPace(i, def.AttackTicks);
        }
        else Chase(i, foe, null);
        return true;
    }

    /// <summary>Whether a duelist's blow on its foe is parried (rolled like a shield's block).</summary>
    private bool Parried(int i, int t)
    {
        if (!Dueling(i, t)) return false;
        var u = U;
        bool parried = DeterministicRandom.Hash((int)(_sim.Tick & 0x7FFFFFFF), u.Id[i] * 31337 ^ u.Id[t], _sim.Seed ^ 0xD0E1UL) % 100 < ParryPercent;
        if (parried) Parries++;
        return parried;
    }

    /// <summary>The damage of duelist i's blow on its foe t after the finishing move: one that leaves t at or under <see cref="FinishPercent"/> kills it.</summary>
    private int DuelFinish(int i, int t, int damage)
    {
        if (damage <= 0 || !Dueling(i, t)) return damage;
        var u = U;
        int left = u.Hp[t] - _pending[t] - damage;
        if ((long)left * 100 > (long)_sim.MaxHpOf(t) * FinishPercent) return damage;
        DuelFinishers++;
        _finishes.Add(new Finish(_sim.Tick, u.Id[i], u.Id[t], u.X[t], u.Y[t], u.Z[t], Duel: true));
        return damage + Math.Max(0, left);
    }

    /// <summary>The player gave its units an order of its own (a move or a stop): its heroes among them in a duel walk out of it, yielding.</summary>
    internal void Yield(UnitsCommand c)
    {
        if (_duels.Count == 0) return;
        var u = U;
        foreach (int id in c.Units)
        {
            int i = u.IndexOf(id);
            if (i < 0 || u.Owner[i] != c.PlayerId) continue;
            int k = DuelIndex(id);
            if (k < 0) continue;
            var d = _duels[k];
            EndDuel(k, d.A == id ? d.B : d.A, id, DuelOutcome.Yielded);
        }
    }

    private void HashDuels(Action<long> mix)
    {
        mix(_duels.Count);
        foreach (var d in _duels) { mix(d.A); mix(d.B); mix(d.X.Raw); mix(d.Z.Raw); mix(d.Began); }
        mix(_duelRest.Count);
        foreach (var (id, until) in _duelRest) { mix(id); mix(until); }
        mix(DuelsFought); mix(DuelsRefused); mix(Parries);
    }
}
