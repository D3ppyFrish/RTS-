using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Units;

namespace Rts.Sim;

/// <summary>How a battle went for a player (see <see cref="BattleReport.Outcome"/>).</summary>
public enum BattleOutcome : byte
{
    Won,
    Lost,
    /// <summary>Neither side came out clearly ahead.</summary>
    Draw,
}

/// <summary>Units of one type lost in a battle.</summary>
public readonly record struct BattleLoss(int Def, int Count);

/// <summary>
/// A unit that stood out in a battle: the valour it earned there (a point for each hit point it took off an enemy and
/// <see cref="CombatSystem.ValorPerKill"/> for each kill), its kills, its veteran rank before and after, and whether it
/// is a hero and lived.
/// </summary>
public readonly record struct BattleStandout(int Id, int Def, int Owner, int Kills, int Valor, int RankBefore, int RankAfter, bool Hero, bool Alive);

/// <summary>What one of the army's choices in a battle was (see <see cref="ArmyNote"/>).</summary>
public enum ArmyNoteKind : byte
{
    /// <summary>A rule of its battle plan started to act (<see cref="ArmyNote.Rule"/> is its number from 0, When and Do what it says).</summary>
    Rule,
    /// <summary>It read the battle as lost and fell back to regroup on its own judgment (no plan rule).</summary>
    FellBack,
    /// <summary>It was fit again and went back in.</summary>
    WentBackIn,
    /// <summary>It changed how it fights to suit the enemy (<see cref="ArmyNote.Tactic"/>).</summary>
    Tactic,
    /// <summary>It started training a new kind to replace its losses (<see cref="ArmyNote.Def"/>, against <see cref="ArmyNote.Foe"/>).</summary>
    Counter,
}

/// <summary>Something an army's automation decided in a battle, and when.</summary>
public readonly record struct ArmyNote(long Tick, int Army, ArmyNoteKind Kind, int Rule = -1, BattleWhen When = default, BattleDo Do = default,
    ArmyTactic Tactic = ArmyTactic.None, int Def = -1, UnitRole Foe = UnitRole.Worker);

/// <summary>
/// One of the player's armies in a battle: how it was set up as it went in (its plan, whether it adapts, reads the battle and
/// trains counters), how many of its soldiers fought and how many fell.
/// </summary>
public readonly record struct BattleArmy(int Army, BattlePlan Plan, bool Adapts, bool ReadsBattle, bool Counters, int Fought, int Lost);

/// <summary>What a piece of advice after a battle says (see <see cref="BattleAdvice"/>).</summary>
public enum BattleAdviceKind : byte
{
    /// <summary>Turn on Counter for <see cref="BattleAdvice.Army"/>: it trains what beats <see cref="BattleAdvice.Foe"/>.</summary>
    CounterOn,
    /// <summary>Train <see cref="BattleAdvice.Unit"/> at <see cref="BattleAdvice.Building"/>: it beats <see cref="BattleAdvice.Foe"/>.</summary>
    TrainCounter,
    /// <summary>Give <see cref="BattleAdvice.Army"/> the Cautious battle plan: it fought on with no plan and was beaten.</summary>
    CautiousPlan,
    /// <summary>Turn adapting on for <see cref="BattleAdvice.Army"/>: the enemy had riders, archers or area attacks it could have answered.</summary>
    AdaptOn,
    /// <summary>The soldiers fought outside any army: put them in one (no single control does it; text only).</summary>
    FormArmy,
}

/// <summary>
/// A suggestion after a battle. <see cref="BattleAdviceKind.FormArmy"/> is text only; the rest can be applied with a click
/// (<see cref="BattleReports.Commands"/>). <see cref="Count"/> is how many of the player's units the foe killed.
/// </summary>
public readonly record struct BattleAdvice(BattleAdviceKind Kind, int Army = 0, int Building = 0, int Unit = -1, UnitRole Foe = UnitRole.Worker, int Count = 0);

/// <summary>A battle as one player saw it (see <see cref="BattleReports"/>).</summary>
public sealed class BattleReport
{
    /// <summary>The report's number for its player, from 1.</summary>
    public int Number { get; init; }
    public int Player { get; init; }
    public long Start { get; init; }
    public long End { get; init; }
    /// <summary>The middle of the ground the battle was fought over.</summary>
    public int X { get; init; }
    public int Y { get; init; }
    public int Z { get; init; }
    public BattleOutcome Outcome { get; init; }
    /// <summary>The sides that fought the player there, by player number (<see cref="Simulation.WildPlayer"/> for monsters and the wild).</summary>
    public IReadOnlyList<int> Foes { get; init; } = Array.Empty<int>();
    /// <summary>The player's own units that fought, and those of the sides that fought them.</summary>
    public int Fought { get; init; }
    public int EnemyFought { get; init; }
    /// <summary>The player's own units lost, by type, most first.</summary>
    public IReadOnlyList<BattleLoss> Lost { get; init; } = Array.Empty<BattleLoss>();
    /// <summary>The enemy's units lost there (to anyone), by type, most first.</summary>
    public IReadOnlyList<BattleLoss> Killed { get; init; } = Array.Empty<BattleLoss>();
    /// <summary>Allies' units lost there, all together.</summary>
    public int AlliesLost { get; init; }
    /// <summary>The player's units that stood out (at most <see cref="BattleReports.MaxStandouts"/>, heroes that fought always among them), best first.</summary>
    public IReadOnlyList<BattleStandout> Standouts { get; init; } = Array.Empty<BattleStandout>();
    /// <summary>The enemy unit that killed most of the player's, or null if none killed two.</summary>
    public BattleStandout? Bane { get; init; }
    /// <summary>The enemy role that did most of the killing (<see cref="BaneKills"/> of the player's losses), or Worker if no one role did.</summary>
    public UnitRole BaneRole { get; init; } = UnitRole.Worker;
    public int BaneKills { get; init; }
    /// <summary>The player's armies in the battle.</summary>
    public IReadOnlyList<BattleArmy> Armies { get; init; } = Array.Empty<BattleArmy>();
    /// <summary>What the armies' automation decided, in order.</summary>
    public IReadOnlyList<ArmyNote> Notes { get; init; } = Array.Empty<ArmyNote>();
    /// <summary>At most <see cref="BattleReports.MaxAdvice"/> suggestions, most useful first.</summary>
    public IReadOnlyList<BattleAdvice> Advice { get; init; } = Array.Empty<BattleAdvice>();

    public int LostCount => Sum(Lost);
    public int KilledCount => Sum(Killed);

    private static int Sum(IReadOnlyList<BattleLoss> list)
    {
        int n = 0;
        foreach (var l in list) n += l.Count;
        return n;
    }
}

/// <summary>
/// Battle reports (see "Battle reports" in docs/rules.md): it watches the fighting and, when a battle is over, writes each
/// player who fought in it a <see cref="BattleReport"/>: who won, the losses on both sides, the units that stood out, what
/// the player's armies decided and why, and a suggestion or two. Like <see cref="MatchStats"/> it only reads the game:
/// nothing it keeps changes what happens, so it is not part of the state hash, and a replay builds the same reports again.
/// <para>
/// Once a second every unit that hit or was hit in the last second (<see cref="UnitStore.LastFight"/>), and every unit that
/// died, joins the battle whose ground (the box round everything in it, <see cref="JoinRadius"/> wider) it is on, or starts a
/// new one. A battle is over once <see cref="QuietSeconds"/> pass with no one in it fighting, or the match ends. Skirmishes
/// are left out: a battle is reported only if at least <see cref="MinUnits"/> units of two hostile sides fought in it and at
/// least <see cref="MinDeaths"/> died. Game animals and illusions are never counted.
/// </para>
/// <para>
/// The side that holds the field wins: units of it still alive on the ground, not running. If both or neither hold it, the
/// side that lost fewer hit points' worth of units by <see cref="ClearPercent"/> wins, otherwise it is a draw.
/// </para>
/// </summary>
public sealed class BattleReports
{
    private const int Tps = Simulation.TicksPerSecond;

    /// <summary>Columns round a battle's ground in which more fighting is part of it.</summary>
    public const int JoinRadius = 20;

    /// <summary>Seconds with no one fighting after which a battle is over.</summary>
    public const int QuietSeconds = 12;

    /// <summary>The fewest units of both sides that must fight for a battle to be reported.</summary>
    public const int MinUnits = 6;

    /// <summary>The fewest deaths for a battle to be reported.</summary>
    public const int MinDeaths = 3;

    /// <summary>How much more (percent) one side must lose than the other, in hit points' worth of units, for the other to win when the field is held by both or neither.</summary>
    public const int ClearPercent = 150;

    /// <summary>The most standouts a report names.</summary>
    public const int MaxStandouts = 4;

    /// <summary>The most suggestions a report makes.</summary>
    public const int MaxAdvice = 2;

    /// <summary>The share (percent) of the player's losses one enemy role must have dealt to count as what beat them.</summary>
    public const int BanePercent = 40;

    /// <summary>The most notes kept for one army in one battle.</summary>
    public const int MaxNotes = 8;

    /// <summary>The most reports kept for each player; older ones drop off.</summary>
    public const int MaxKept = 30;

    /// <summary>How many units of the counter kind a Train suggestion queues.</summary>
    public const int TrainCount = 3;

    private sealed class Part
    {
        public int Owner, Def, Valor0, ValorNow, Rank0, RankNow, Kills;
        public bool Dead, Hero;
        /// <summary>The kills it made of each player's units, by player (for a bane).</summary>
        public readonly int[] KillsOf = new int[Simulation.WildPlayer + 1];
    }

    private sealed class Watch
    {
        public int Army, Owner, Acting = -1;
        public ArmyState State;
        public ArmyTactic Tactics;
        public int CounterDef = -1;
        public BattleArmy Setup;
        public int Notes;
        /// <summary>Everyone seen in the army while the battle went on (the dead leave its roll).</summary>
        public readonly SortedSet<int> Members = new();
    }

    private sealed class Battle
    {
        public long Start, Last;
        public int MinX, MaxX, MinZ, MaxZ, Y;
        public readonly SortedDictionary<int, Part> Parts = new();
        public readonly SortedDictionary<int, Watch> Armies = new();
        public readonly List<ArmyNote> Notes = new();
        /// <summary>The dead: (owner, type, killer's owner, killer's type) with -1 for no killer.</summary>
        public readonly List<(int Owner, int Def, int KillerOwner, int KillerDef)> Deaths = new();

        public bool On(int x, int z) =>
            x >= MinX - JoinRadius && x <= MaxX + JoinRadius && z >= MinZ - JoinRadius && z <= MaxZ + JoinRadius;

        public void Take(int x, int y, int z)
        {
            if (x < MinX) MinX = x;
            if (x > MaxX) MaxX = x;
            if (z < MinZ) MinZ = z;
            if (z > MaxZ) MaxZ = z;
            Y = y;
        }
    }

    private readonly Simulation _sim;
    private readonly List<Battle> _open = new();
    private readonly List<BattleReport>[] _reports = new List<BattleReport>[Simulation.WildPlayer];
    private readonly int[] _numbers = new int[Simulation.WildPlayer];
    private long _deathsTo = -1;

    public BattleReports(Simulation sim)
    {
        _sim = sim;
        for (int p = 0; p < _reports.Length; p++) _reports[p] = new List<BattleReport>();
    }

    /// <summary>The player's reports, oldest first (the last <see cref="MaxKept"/>).</summary>
    public IReadOnlyList<BattleReport> Of(int player) =>
        (uint)player < Simulation.WildPlayer ? _reports[player] : Array.Empty<BattleReport>();

    /// <summary>The player's report by its number, or null if it is gone or never was.</summary>
    public BattleReport? Get(int player, int number)
    {
        foreach (var r in Of(player))
            if (r.Number == number) return r;
        return null;
    }

    /// <summary>Battles going on now (for tests).</summary>
    public int Open => _open.Count;

    /// <summary>
    /// The commands that carry out a suggestion for its player: Counter or adapting turned on, the Cautious plan, or
    /// <see cref="TrainCount"/> of the counter kind queued. None for one that is text only.
    /// </summary>
    public Command[] Commands(int player, BattleAdvice a)
    {
        switch (a.Kind)
        {
            case BattleAdviceKind.CounterOn: return new Command[] { new ArmyCounterCommand(player, a.Army, true) };
            case BattleAdviceKind.CautiousPlan: return new Command[] { new ArmyPlanCommand(player, a.Army, BattlePlan.Cautious, Array.Empty<BattleRule>()) };
            case BattleAdviceKind.AdaptOn: return new Command[] { new ArmyTacticsCommand(player, a.Army, true) };
            case BattleAdviceKind.TrainCounter:
                if ((uint)a.Unit >= (uint)_sim.Content.Units.Count) return Array.Empty<Command>();
                var list = new Command[TrainCount];
                for (int k = 0; k < list.Length; k++) list[k] = new TrainCommand(player, a.Building, _sim.Content.Units[a.Unit].Id);
                return list;
            default: return Array.Empty<Command>();
        }
    }

    /// <summary>After the match statistics: notes the tick's dead, and once a second the fighting, the armies and the battles that are over.</summary>
    internal void Step()
    {
        long tick = _sim.Tick;
        TakeDeaths(tick);
        bool over = _sim.Match.Over;
        if (tick % Tps != 0 && !over) return;
        if (tick % Tps == 0) TakeFighting(tick);
        for (int k = 0; k < _open.Count; k++)
        {
            var b = _open[k];
            if (!over && b.Last > tick - (long)QuietSeconds * Tps) continue;
            _open.RemoveAt(k--);
            Finish(b, tick);
        }
    }

    private bool Counted(int i)
    {
        var u = _sim.Units;
        return u.Illusion[i] <= 0 && !_sim.Content.Units[u.Def[i]].IsGame;
    }

    private Battle At(int x, int y, int z, long tick)
    {
        foreach (var b in _open)
            if (b.On(x, z)) return b;
        var nb = new Battle { Start = tick, Last = tick, MinX = x, MaxX = x, MinZ = z, MaxZ = z, Y = y };
        _open.Add(nb);
        return nb;
    }

    private Part Join(Battle b, int i)
    {
        var u = _sim.Units;
        int id = u.Id[i];
        if (!b.Parts.TryGetValue(id, out var p))
        {
            var def = _sim.Content.Units[u.Def[i]];
            p = new Part
            {
                Owner = u.Owner[i], Def = u.Def[i], Valor0 = u.Valor[i], ValorNow = u.Valor[i], Hero = def.Hero,
                Rank0 = _sim.Combat.RankOf(i),
            };
            p.RankNow = p.Rank0;
            b.Parts[id] = p;
        }
        return p;
    }

    /// <summary>
    /// The dead of this tick (each once), into the battle on their ground. Soldiers who gave up and were taken prisoner
    /// (<see cref="Units.PrisonerSystem.Captures"/>) count as fallen too: they are out of the fight, beaten by whoever took them.
    /// </summary>
    private void TakeDeaths(long tick)
    {
        var deaths = _sim.Combat.Deaths;
        if (deaths.Count > 0 && deaths[^1].Tick > _deathsTo)
        {
            int k = deaths.Count;
            while (k > 0 && deaths[k - 1].Tick > _deathsTo) k--;
            for (; k < deaths.Count; k++) TakeFallen(deaths[k], tick);
            _deathsTo = deaths[^1].Tick;
        }
        var taken = _sim.Prisoners.Captures;
        if (taken.Count > 0 && taken[^1].Tick > _takenTo)
        {
            int k = taken.Count;
            while (k > 0 && taken[k - 1].Tick > _takenTo) k--;
            for (; k < taken.Count; k++) TakeFallen(taken[k], tick);
            _takenTo = taken[^1].Tick;
        }
    }

    private long _takenTo = -1;

    private void TakeFallen(Units.Fallen f, long tick)
    {
        var u = _sim.Units;
        var content = _sim.Content;
        if (content.Units[f.Def].IsGame) return;
        int x = f.X.FloorToInt(), z = f.Z.FloorToInt();
        var b = At(x, f.Y, z, tick);
        b.Take(x, f.Y, z);
        b.Last = tick;
        if (!b.Parts.TryGetValue(f.Id, out var p))
        {
            p = new Part { Owner = f.Owner, Def = f.Def, Hero = content.Units[f.Def].Hero };
            b.Parts[f.Id] = p;
        }
        p.Dead = true;
        int killerOwner = -1, killerDef = -1;
        int ki = f.Killer != 0 ? u.IndexOf(f.Killer) : -1;
        if (ki >= 0 && Counted(ki))
        {
            var kp = Join(b, ki);
            killerOwner = kp.Owner;
            killerDef = kp.Def;
        }
        else if (f.Killer != 0 && b.Parts.TryGetValue(f.Killer, out var gone))
        {
            killerOwner = gone.Owner;
            killerDef = gone.Def;
        }
        if (killerOwner >= 0 && killerOwner != f.Owner && b.Parts.TryGetValue(f.Killer, out var killer))
        {
            killer.Kills++;
            if ((uint)f.Owner <= Simulation.WildPlayer) killer.KillsOf[f.Owner]++;
        }
        b.Deaths.Add((f.Owner, f.Def, killerOwner, killerDef));
    }

    /// <summary>Once a second: everyone who fought in the last second joins the battle on their ground; then the armies in each are watched.</summary>
    private void TakeFighting(long tick)
    {
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || u.LastFight[i] <= 0 || u.LastFight[i] < tick - Tps || !Counted(i)) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            var b = At(x, u.Y[i], z, tick);
            b.Take(x, u.Y[i], z);
            b.Last = tick;
            var p = Join(b, i);
            p.ValorNow = u.Valor[i];
            p.RankNow = _sim.Combat.RankOf(i);
        }
        foreach (var b in _open) WatchArmies(b, tick);
    }

    /// <summary>The armies with soldiers in the battle: notes what their automation decides.</summary>
    private void WatchArmies(Battle b, long tick)
    {
        foreach (var a in _sim.Armies.All)
        {
            if ((uint)a.Owner >= Simulation.WildPlayer) continue;
            if (!b.Armies.TryGetValue(a.Id, out var w))
            {
                bool inIt = false;
                foreach (int id in a.Members)
                    if (b.Parts.ContainsKey(id)) { inIt = true; break; }
                if (!inIt) continue;
                w = new Watch
                {
                    Army = a.Id, Owner = a.Owner, State = a.State, Tactics = a.Tactics, CounterDef = a.CounterDef,
                    Setup = new BattleArmy(a.Id, a.Plan, a.Adapts, a.ReadsBattle, a.Counters, 0, 0),
                };
                b.Armies[a.Id] = w;
                foreach (int id in a.Members) w.Members.Add(id);
                // What it was already doing as it came in counts too.
                if (a.Acting >= 0) Note(b, w, Rule(tick, a));
                foreach (var t in Tactics(a.Tactics)) Note(b, w, new ArmyNote(tick, a.Id, ArmyNoteKind.Tactic, Tactic: t));
                w.Acting = a.Acting;
                continue;
            }
            foreach (int id in a.Members) w.Members.Add(id);
            if (a.Acting != w.Acting && a.Acting >= 0) Note(b, w, Rule(tick, a));
            if (a.State != w.State)
            {
                if (a.State == ArmyState.FallingBack && !(ArmySystem.ActingRule(a) is { } r && r.Do is BattleDo.FallBackTower or BattleDo.FallBackTown or BattleDo.Regroup))
                    Note(b, w, new ArmyNote(tick, a.Id, ArmyNoteKind.FellBack));
                else if (w.State == ArmyState.FallingBack && a.State == ArmyState.Advancing)
                    Note(b, w, new ArmyNote(tick, a.Id, ArmyNoteKind.WentBackIn));
            }
            foreach (var t in Tactics(a.Tactics & ~w.Tactics)) Note(b, w, new ArmyNote(tick, a.Id, ArmyNoteKind.Tactic, Tactic: t));
            if (a.CounterDef != w.CounterDef && a.CounterDef >= 0)
                Note(b, w, new ArmyNote(tick, a.Id, ArmyNoteKind.Counter, Def: a.CounterDef, Foe: a.CounterFoe));
            w.Acting = a.Acting;
            w.State = a.State;
            w.Tactics = a.Tactics;
            w.CounterDef = a.CounterDef;
        }
    }

    private static ArmyNote Rule(long tick, Army a)
    {
        var r = a.PlanRules[a.Acting];
        return new ArmyNote(tick, a.Id, ArmyNoteKind.Rule, a.Acting, r.When, r.Do);
    }

    private static IEnumerable<ArmyTactic> Tactics(ArmyTactic set)
    {
        for (int bit = 1; bit <= (int)ArmyTactic.OpenGround; bit <<= 1)
            if (((int)set & bit) != 0) yield return (ArmyTactic)bit;
    }

    private static void Note(Battle b, Watch w, ArmyNote n)
    {
        if (w.Notes >= MaxNotes) return;
        w.Notes++;
        b.Notes.Add(n);
    }

    /// <summary>A battle is over: a report for each player of the match who fought in it, if it was big enough.</summary>
    private void Finish(Battle b, long tick)
    {
        var owners = new SortedSet<int>();
        foreach (var p in b.Parts.Values) owners.Add(p.Owner);
        if (b.Parts.Count < MinUnits || b.Deaths.Count < MinDeaths) return;
        foreach (int player in owners)
        {
            if ((uint)player >= Simulation.WildPlayer) continue;
            var foes = new List<int>();
            foreach (int o in owners)
                if (o != player && _sim.Truces.Hostile(player, o)) foes.Add(o);
            if (foes.Count == 0) continue;
            var report = Write(b, player, foes, tick);
            var list = _reports[player];
            list.Add(report);
            if (list.Count > MaxKept) list.RemoveAt(0);
            _sim.Events.BattleReported(report);
        }
    }

    private BattleReport Write(Battle b, int player, List<int> foes, long tick)
    {
        var content = _sim.Content;
        var u = _sim.Units;
        bool Foe(int owner) => foes.Contains(owner);
        int fought = 0, enemyFought = 0, alliesLost = 0;
        foreach (var p in b.Parts.Values)
        {
            if (p.Owner == player) fought++;
            else if (Foe(p.Owner)) enemyFought++;
        }
        var lost = new SortedDictionary<int, int>();
        var killed = new SortedDictionary<int, int>();
        long lostWeight = 0, killedWeight = 0;
        var byRole = new int[CombatRules.RoleCount];
        foreach (var d in b.Deaths)
        {
            int hp = content.Units[d.Def].MaxHp;
            if (d.Owner == player)
            {
                lost[d.Def] = lost.GetValueOrDefault(d.Def) + 1;
                lostWeight += hp;
                if (d.KillerDef >= 0 && Foe(d.KillerOwner)) byRole[(int)content.Units[d.KillerDef].Role]++;
            }
            else if (Foe(d.Owner))
            {
                killed[d.Def] = killed.GetValueOrDefault(d.Def) + 1;
                killedWeight += hp;
            }
            else
            {
                alliesLost++;
                lostWeight += hp;
            }
        }

        // Who holds the field: units still alive on the battle's ground and not running.
        bool ours = false, theirs = false;
        foreach (var (id, p) in b.Parts)
        {
            if (p.Dead) continue;
            int i = u.IndexOf(id);
            if (i < 0 || u.Hp[i] <= 0 || u.Rout[i] > 0 || !b.On(u.X[i].FloorToInt(), u.Z[i].FloorToInt())) continue;
            if (Foe(p.Owner)) theirs = true;
            else if (!_sim.Truces.Hostile(player, p.Owner)) ours = true;
        }
        BattleOutcome outcome;
        if (ours != theirs) outcome = ours ? BattleOutcome.Won : BattleOutcome.Lost;
        else if (lostWeight * 100 >= killedWeight * ClearPercent && lostWeight > 0) outcome = BattleOutcome.Lost;
        else if (killedWeight * 100 >= lostWeight * ClearPercent && killedWeight > 0) outcome = BattleOutcome.Won;
        else outcome = BattleOutcome.Draw;

        // The standouts: the player's units by valour earned there, then kills; heroes that fought always.
        var mine = new List<BattleStandout>();
        BattleStandout? bane = null;
        foreach (var (id, p) in b.Parts)
        {
            if (p.Owner == player)
            {
                int valor = Math.Max(0, p.ValorNow - p.Valor0);
                if (valor > 0 || p.Kills > 0 || p.Hero)
                    mine.Add(new BattleStandout(id, p.Def, p.Owner, p.Kills, valor, p.Rank0, Math.Max(p.Rank0, p.RankNow), p.Hero, !p.Dead && u.IndexOf(id) >= 0));
            }
            else if (Foe(p.Owner) && p.KillsOf[player] >= 2 && (bane == null || p.KillsOf[player] > bane.Value.Kills))
                bane = new BattleStandout(id, p.Def, p.Owner, p.KillsOf[player], 0, p.Rank0, p.RankNow, p.Hero, !p.Dead && u.IndexOf(id) >= 0);
        }
        mine.Sort((x, y) => y.Valor != x.Valor ? y.Valor.CompareTo(x.Valor) : y.Kills != x.Kills ? y.Kills.CompareTo(x.Kills) : x.Id.CompareTo(y.Id));
        var standouts = new List<BattleStandout>();
        foreach (var s in mine)
            if (s.Hero && standouts.Count < MaxStandouts) standouts.Add(s);
        foreach (var s in mine)
            if (!s.Hero && standouts.Count < MaxStandouts && (s.Valor > 0 || s.Kills > 0)) standouts.Add(s);
        standouts.Sort((x, y) => y.Valor != x.Valor ? y.Valor.CompareTo(x.Valor) : x.Id.CompareTo(y.Id));

        // What beat them: one enemy role that did most of the killing.
        int lostCount = 0;
        foreach (int n in lost.Values) lostCount += n;
        var baneRole = UnitRole.Worker;
        int baneKills = 0;
        for (int r = 0; r < byRole.Length; r++)
            if (byRole[r] > baneKills) (baneRole, baneKills) = ((UnitRole)r, byRole[r]);
        if (baneKills < 2 || baneKills * 100 < lostCount * BanePercent) (baneRole, baneKills) = (UnitRole.Worker, 0);

        // The player's armies there, with what each lost.
        var armies = new List<BattleArmy>();
        var notes = new List<ArmyNote>();
        foreach (var w in b.Armies.Values)
        {
            if (w.Owner != player) continue;
            int inArmy = 0, fell = 0;
            foreach (int id in w.Members)
                if (b.Parts.TryGetValue(id, out var p))
                {
                    inArmy++;
                    if (p.Dead) fell++;
                }
            armies.Add(w.Setup with { Fought = inArmy, Lost = fell });
        }
        foreach (var n in b.Notes)
            if (b.Armies.TryGetValue(n.Army, out var w) && w.Owner == player) notes.Add(n);

        var killedList = Sorted(killed);
        var report = new BattleReport
        {
            Number = ++_numbers[player], Player = player, Start = b.Start, End = b.Last, X = (b.MinX + b.MaxX) / 2, Y = b.Y,
            Z = (b.MinZ + b.MaxZ) / 2, Outcome = outcome, Foes = foes, Fought = fought, EnemyFought = enemyFought,
            Lost = Sorted(lost), Killed = killedList, AlliesLost = alliesLost, Standouts = standouts, Bane = bane,
            BaneRole = baneRole, BaneKills = baneKills, Armies = armies, Notes = notes,
            Advice = Advise(b, player, outcome, baneRole, baneKills, lostCount, armies),
        };
        return report;
    }

    private static List<BattleLoss> Sorted(SortedDictionary<int, int> counts)
    {
        var list = new List<BattleLoss>();
        foreach (var (def, n) in counts) list.Add(new BattleLoss(def, n));
        list.Sort((x, y) => y.Count != x.Count ? y.Count.CompareTo(x.Count) : x.Def.CompareTo(y.Def));
        return list;
    }

    /// <summary>A suggestion or two after the battle, most useful first.</summary>
    private List<BattleAdvice> Advise(Battle b, int player, BattleOutcome outcome, UnitRole bane, int baneKills, int lostCount, List<BattleArmy> armies)
    {
        var advice = new List<BattleAdvice>();
        var content = _sim.Content;
        Army? Live(BattleArmy ba) => _sim.Armies.Get(ba.Army) is { } a && a.Owner == player && a.Count > 0 ? a : null;

        // One enemy role did most of the killing: train what beats it, by Counter on an army there or by hand.
        if (bane != UnitRole.Worker)
        {
            Army? counterless = null;
            foreach (var ba in armies)
                if (Live(ba) is { } a && !a.Counters) { counterless = a; break; }
            if (counterless != null)
                advice.Add(new BattleAdvice(BattleAdviceKind.CounterOn, counterless.Id, Foe: bane, Count: baneKills));
            else if (CounterKind(player, bane) is var (building, unit) && unit >= 0)
                advice.Add(new BattleAdvice(BattleAdviceKind.TrainCounter, Building: building, Unit: unit, Foe: bane, Count: baneKills));
        }
        // An army with no plan that fought on and was beaten: the Cautious plan falls back in time.
        if (outcome == BattleOutcome.Lost)
            foreach (var ba in armies)
                if (ba.Plan == BattlePlan.None && ba.Lost * 2 >= Math.Max(1, ba.Fought) && Live(ba) != null)
                {
                    advice.Add(new BattleAdvice(BattleAdviceKind.CautiousPlan, ba.Army));
                    break;
                }
        // An army that does not adapt met riders, archers or area attacks it could have answered.
        if (outcome != BattleOutcome.Won && EnemyHad(b, player))
            foreach (var ba in armies)
                if (!ba.Adapts && Live(ba) != null)
                {
                    advice.Add(new BattleAdvice(BattleAdviceKind.AdaptOn, ba.Army));
                    break;
                }
        // Soldiers that fought and fell outside any army.
        if (armies.Count == 0 && lostCount >= MinDeaths && outcome != BattleOutcome.Won)
            advice.Add(new BattleAdvice(BattleAdviceKind.FormArmy));
        if (advice.Count > MaxAdvice) advice.RemoveRange(MaxAdvice, advice.Count - MaxAdvice);
        return advice;
    }

    /// <summary>True if the player's foes there had riders, archers or units that hit an area.</summary>
    private bool EnemyHad(Battle b, int player)
    {
        var content = _sim.Content;
        foreach (var p in b.Parts.Values)
        {
            if (!_sim.Truces.Hostile(player, p.Owner)) continue;
            var def = content.Units[p.Def];
            if (def.Role is UnitRole.Cavalry or UnitRole.Ranged or UnitRole.Siege or UnitRole.Caster) return true;
        }
        return false;
    }

    /// <summary>
    /// The first of the player's finished buildings (by id) that can train a soldier strong against the role, and that
    /// soldier's type: no hero, nothing paid in honour, unlocked. (0, -1) if none.
    /// </summary>
    private (int Building, int Unit) CounterKind(int player, UnitRole foe)
    {
        var economy = _sim.Economy;
        var combat = _sim.Content.Combat;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner != player || !b.Active || b.Planned || economy.Faction(player).Replaces(b.Def)) continue;
            foreach (var id in b.Def.Trains)
            {
                if (!_sim.Content.TryGetUnit(id, out var def) || def.Hero || def.Honour > 0 || def.IsBoat) continue;
                if (def.Role is UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler || !def.CanAttack) continue;
                if (!economy.Unlocked(player, def) || !combat.StrongAgainst(def.Role, foe)) continue;
                return (b.Id, def.Index);
            }
        }
        return (0, -1);
    }
}
