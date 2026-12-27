using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>What a player does with a prisoner (see <see cref="PrisonerSystem"/> and <see cref="PrisonerCommand"/>).</summary>
public enum PrisonerChoice : byte
{
    /// <summary>
    /// It goes home and its side pays the ransom (<see cref="PrisonerSystem.Ransom"/>) to its captor. The captor can ask for
    /// it, and the prisoner's own side can buy it back; nothing happens if they cannot pay.
    /// </summary>
    Ransom,
    /// <summary>Its captor puts it to work at the town hall: it brings in wood and stone (<see cref="PrisonerSystem.WorkYield"/>).</summary>
    Work,
    /// <summary>Its captor wins it over: after <see cref="PrisonerSystem.WinOverTicks"/> held at the town hall it fights for them.</summary>
    WinOver,
    /// <summary>Its captor lets it go home for nothing.</summary>
    Release,
}

/// <summary>Where a prisoner is (see <see cref="PrisonerSystem"/>).</summary>
public enum PrisonerStage : byte
{
    /// <summary>On its knees where it gave up, its weapon thrown down and its hands up, for <see cref="PrisonerSystem.YieldTicks"/>.</summary>
    Yielding,
    /// <summary>Marched off, hands bound, to its captor's nearest town hall.</summary>
    Marching,
    /// <summary>At the town hall, waiting for its captor's choice.</summary>
    Held,
    /// <summary>Put to work at the town hall.</summary>
    Working,
    /// <summary>At the town hall, being won over.</summary>
    WinningOver,
}

/// <summary>
/// A prisoner: the unit (an id), the player it fought for, the player who took it, where it is, the ticks it has been
/// there (<see cref="PrisonerStage.Yielding"/>, <see cref="PrisonerStage.Marching"/>, <see cref="PrisonerStage.Held"/>,
/// <see cref="PrisonerStage.Working"/>) or still has to go (<see cref="PrisonerStage.WinningOver"/>), the town hall it is
/// taken to (a building id) and what its captor chose for it before it got there (<see cref="Choice"/> null for nothing yet).
/// </summary>
public sealed class Prisoner
{
    public int Id { get; internal init; }
    public int From { get; internal init; }
    public int Captor { get; internal init; }
    public PrisonerStage Stage { get; internal set; }
    public int Ticks { get; internal set; }
    public int Hall { get; internal set; }
    public PrisonerChoice? Choice { get; internal set; }
    /// <summary>The tick it gave up on.</summary>
    public long Taken { get; internal init; }
}

/// <summary>
/// Prisoners of war (rules in <c>docs/rules.md</c>, "Prisoners and ransom"). A soldier that has broken and is running away
/// (<see cref="UnitStore.Rout"/>) does not die of the blow that would kill it: it throws down its weapon and gives up to the
/// side that struck it (<see cref="Yields"/>), as long as that side has a town hall and holds fewer than
/// <see cref="MostHeld"/> prisoners. Heroes, the undead, machines, monsters, boats, flyers, bearers of relics, hired
/// companies and city-state guards never give up. A prisoner is its captor's now, lying low as a beaten monster does
/// (<see cref="UnitStore.Subdued"/>: no orders, no fighting, nobody goes after it on their own), and does not count against
/// its captor's housing.
///
/// It kneels a moment where it gave up, then is marched, hands bound, to its captor's nearest town hall. There its captor
/// chooses (<see cref="PrisonerCommand"/>): ransom it home (its side pays <see cref="Ransom"/>), put it to work (wood and
/// stone for the captor), win it over (it fights for the captor after <see cref="WinOverTicks"/>), or let it go. One left
/// waiting <see cref="DecideTicks"/> is put to work. Its own side can buy it back at the same price at any time.
///
/// A prisoner with one of its own side's fighters within <see cref="RescueRange"/> and none of its captor's within
/// <see cref="GuardRange"/> is rescued: it is back on its own side and runs home, broken, until it rallies. A soldier gives
/// up only once in a match: the next time it fights to the death, so a fight never goes round and round. Idle fighters of its side that are left
/// to fight on their own walk to a prisoner they are within <see cref="RescueSight"/> of. A captor with no town hall left
/// lets all its prisoners go. All numbers are first guesses for playtesting.
/// </summary>
public sealed class PrisonerSystem
{
    private const int Tps = Simulation.TicksPerSecond;

    /// <summary>Ticks a prisoner kneels where it gave up before it is marched off.</summary>
    public const int YieldTicks = 2 * Tps;
    /// <summary>Most prisoners a player holds at once; past that, a broken soldier dies of its blow as ever.</summary>
    public const int MostHeld = 12;
    /// <summary>A marching prisoner this near (columns) its captor's town hall is there, held.</summary>
    public const int HoldRadius = 6;
    /// <summary>A prisoner walks at this percentage of its pace, hands bound (so its own side can catch it up).</summary>
    public const int MarchPace = 60;
    /// <summary>A prisoner still marching after this long is held where it is (it found no way to the town hall).</summary>
    public const int MarchTicks = 120 * Tps;
    /// <summary>A held prisoner its captor has not chosen for in this long is put to work.</summary>
    public const int DecideTicks = 30 * Tps;
    /// <summary>A prisoner at work brings in this much wood or stone (by turns) every <see cref="WorkTicks"/>.</summary>
    public const int WorkYield = 2, WorkTicks = 6 * Tps;
    /// <summary>Ticks of being held at the town hall it takes to win a prisoner over.</summary>
    public const int WinOverTicks = 45 * Tps;
    /// <summary>The ransom is this percentage of what the soldier cost to train, and this much more for each veteran rank.</summary>
    public const int RansomPercent = 50, RansomPerRank = 25;
    /// <summary>A fighter of its own side this near (columns) frees a prisoner, unless one of its captor's is within <see cref="GuardRange"/>.</summary>
    public const int RescueRange = 3, GuardRange = 6;
    /// <summary>Idle fighters of the prisoner's side within this many columns go to free it.</summary>
    public const int RescueSight = 14;
    /// <summary>Most levels between a prisoner and a unit that frees or guards it.</summary>
    public const int Height = 4;
    /// <summary>Ticks between looks at the guards round each prisoner (spread over prisoners by id).</summary>
    public const int LookTicks = 10;
    /// <summary>The hit points a prisoner is left with, in percent of its most (at least 1).</summary>
    public const int HpPercent = 10;

    private readonly Simulation _sim;
    // By unit id, in id order.
    private readonly List<Prisoner> _prisoners = new();
    private readonly List<(int Unit, int Captor, int By)> _yielding = new();
    /// <summary>The units (ids) giving up this tick, to whom, and the unit (an id) whose blow they gave up to.</summary>
    internal IReadOnlyList<(int Unit, int Captor, int By)> Yielding => _yielding;
    private int _takingBy;
    // Every unit that has ever given up (ids, sorted).
    private readonly List<int> _gaveUp = new(); // the unit (an id) whose blow the prisoner being taken gave up to

    public PrisonerSystem(Simulation sim)
    {
        _sim = sim;
    }

    private UnitStore U => _sim.Units;

    /// <summary>
    /// The soldiers who gave up in the last <see cref="CombatSystem.DeathTicks"/> ticks, oldest first, as if they had
    /// fallen to whoever struck them (for battle reports; not part of the state).
    /// </summary>
    public IReadOnlyList<Fallen> Captures => _captures;
    private readonly List<Fallen> _captures = new();

    /// <summary>The prisoners, by unit id.</summary>
    public IReadOnlyList<Prisoner> All => _prisoners;

    /// <summary>
    /// False for fights where nobody gives up (for tests that measure something else; matches always have prisoners,
    /// so it is not in the command log).
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Prisoners taken since the match began, rescued, ransomed home, let go and won over.</summary>
    public int Taken { get; private set; }
    public int Rescued { get; private set; }
    public int Ransomed { get; private set; }
    public int Released { get; private set; }
    public int WonOver { get; private set; }
    /// <summary>Wood and stone prisoners at work have brought in.</summary>
    public int Worked { get; private set; }

    /// <summary>The prisoner unit <paramref name="id"/> is, or null if it is none.</summary>
    public Prisoner? Of(int id)
    {
        int k = Find(id);
        return k >= 0 ? _prisoners[k] : null;
    }

    /// <summary>True if unit index i is a prisoner.</summary>
    public bool IsPrisoner(int i) => _prisoners.Count > 0 && U.Subdued[i] && Find(U.Id[i]) >= 0;

    /// <summary>How many prisoners the player holds.</summary>
    public int Held(int player)
    {
        int n = 0;
        foreach (var p in _prisoners)
            if (p.Captor == player) n++;
        return n;
    }

    /// <summary>How many of the player's units are someone's prisoners.</summary>
    public int Captured(int player)
    {
        int n = 0;
        foreach (var p in _prisoners)
            if (p.From == player) n++;
        return n;
    }

    private int Find(int id)
    {
        int lo = 0, hi = _prisoners.Count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            int c = _prisoners[mid].Id.CompareTo(id);
            if (c == 0) return mid;
            if (c < 0) lo = mid + 1;
            else hi = mid - 1;
        }
        return -1;
    }

    // ---- Giving up ----------------------------------------------------------------------------------

    /// <summary>True if unit i's side could ever give it up: a soldier that is not a hero, undead, a machine, a boat or a flyer.</summary>
    public bool CanYield(int i)
    {
        var def = _sim.Content.Units[U.Def[i]];
        return def.Role is UnitRole.LineInfantry or UnitRole.HeavyInfantry or UnitRole.Ranged or UnitRole.Cavalry or UnitRole.Sapper or UnitRole.Caster
            && !def.Hero && !def.Undead && !def.Machine && !def.IsBoat && !def.Flies;
    }

    /// <summary>
    /// True if the blow of unit <paramref name="byId"/> (an id) that would kill unit i makes it give up instead (see the
    /// top of this class); counted, so the captor's limit holds across the tick's other blows. Called while the tick's
    /// hits land: the prisoner is taken once they all have (<see cref="TakeYielded"/>).
    /// </summary>
    internal bool Yields(int i, int byId)
    {
        var u = U;
        int by = u.IndexOf(byId);
        if (!Enabled || by < 0 || u.Rout[i] == 0 || u.Subdued[i] || !CanYield(i)) return false;
        int from = u.Owner[i], captor = u.Owner[by];
        if (from < 0 || from >= Simulation.WildPlayer || captor < 0 || captor >= Simulation.WildPlayer || !_sim.Truces.Hostile(from, captor)) return false;
        if (u.Town[i] != 0 || u.Company[i] != 0 || u.Illusion[i] != 0 || u.Aboard[i] != 0 || u.Guise[i] != 0 || u.BearsAnyRelic(i)) return false;
        if (u.Subdued[by] || u.Illusion[by] != 0) return false;
        if (_sim.FactionOf(captor).Souls != null) return false; // the Gravebound take no prisoners: they reap the dead
        if (_gaveUp.BinarySearch(u.Id[i]) >= 0) return false; // a soldier gives up only once: the next time it fights to the death
        int pending = 0;
        foreach (var y in _yielding)
            if (y.Captor == captor) pending++;
        if (Held(captor) + pending >= MostHeld || _sim.Economy.TownHall(captor) == null) return false;
        _yielding.Add((u.Id[i], captor, byId));
        return true;
    }

    /// <summary>The units that gave up this tick are taken prisoner (after the tick's hits have all landed).</summary>
    internal void TakeYielded()
    {
        if (_yielding.Count == 0) return;
        foreach (var (id, captor, by) in _yielding)
        {
            int i = U.IndexOf(id);
            _takingBy = by;
            if (i >= 0 && U.Hp[i] > 0) Take(i, captor);
        }
        _yielding.Clear();
    }

    /// <summary>Unit i gives up to the player: it is theirs now, lying low, kneeling where it is.</summary>
    private void Take(int i, int captor)
    {
        var u = U;
        int from = u.Owner[i];
        var p = new Prisoner { Id = u.Id[i], From = from, Captor = captor, Stage = PrisonerStage.Yielding, Taken = _sim.Tick };
        int at = 0;
        while (at < _prisoners.Count && _prisoners[at].Id < p.Id) at++;
        _prisoners.Insert(at, p);
        int once = _gaveUp.BinarySearch(p.Id);
        if (once < 0) _gaveUp.Insert(~once, p.Id);
        u.Owner[i] = captor;
        u.Subdued[i] = true;
        u.Hp[i] = Math.Max(1, Math.Min(u.Hp[i], _sim.MaxHpOf(i) * HpPercent / 100));
        u.StopBleeding(i); // bound up by its captors, or it would bleed out on the way
        Still(i);
        u.Morale[i] = 0;
        Taken++;
        _captures.RemoveAll(f => f.Tick < _sim.Tick - CombatSystem.DeathTicks);
        _captures.Add(new Fallen(_sim.Tick, p.Id, u.Def[i], from, u.X[i], u.Y[i], u.Z[i], _takingBy, u.X[i], u.Z[i], false, null, false));
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        _sim.Events.Prisoner(from, GameEventKind.SoldierCaptured, x, u.Y[i], z, p.Id, u.Def[i], captor);
        _sim.Events.Prisoner(captor, GameEventKind.PrisonerTaken, x, u.Y[i], z, p.Id, u.Def[i], from);
    }

    /// <summary>Unit i stops whatever it was doing and stands where it is.</summary>
    private void Still(int i)
    {
        var u = U;
        u.ClearJob(i);
        u.ClearCombat(i);
        u.ClearFormation(i);
        u.Order[i] = UnitOrder.Idle;
        u.OrderX[i] = u.OrderZ[i] = 0;
        u.Group[i] = 0;
        u.Blocked[i] = 0;
        u.Field[i] = 0;
        u.Cooldown[i] = u.Rout[i] = u.HitBy[i] = 0;
        u.Stance[i] = UnitStance.Aggressive;
        u.Auto[i] = u.Held[i] = false;
    }

    // ---- Each tick ----------------------------------------------------------------------------------

    internal void Step()
    {
        if (_prisoners.Count == 0) return;
        var u = U;
        long tick = _sim.Tick;
        for (int k = 0; k < _prisoners.Count; k++)
        {
            var p = _prisoners[k];
            int i = u.IndexOf(p.Id);
            // Dead, or no longer its captor's (a test mode swap, say): it is no prisoner any more.
            if (i < 0 || u.Owner[i] != p.Captor || !u.Subdued[i])
            {
                _prisoners.RemoveAt(k--);
                continue;
            }
            p.Ticks++;
            if ((tick + p.Id) % LookTicks == 0)
            {
                if (Rescue(p, i))
                {
                    k--;
                    continue;
                }
                CallRescuers(p, i);
            }
            if (Stage(p, i)) k--;
        }
    }

    /// <summary>Moves prisoner p (unit index i) on through its stages; true if it is no prisoner any more.</summary>
    private bool Stage(Prisoner p, int i)
    {
        var u = U;
        switch (p.Stage)
        {
            case PrisonerStage.Yielding:
                if (p.Ticks >= YieldTicks) March(p, i);
                return false;
            case PrisonerStage.Marching:
            {
                var hall = HallFor(p, i);
                if (hall == null) return Free(p, i, PrisonerEnd.Released);
                int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
                if (hall.ColumnDistance(x, z) <= HoldRadius || p.Ticks >= MarchTicks)
                {
                    Halt(i);
                    p.Stage = PrisonerStage.Held;
                    p.Ticks = 0;
                    if (p.Choice is { } chosen) return Choose(p, i, chosen, p.Captor);
                    return false;
                }
                // Walking there; sent again now and then in case its way was blocked.
                if (u.Order[i] == UnitOrder.Idle || p.Ticks % (5 * Tps) == 0) Send(i, hall);
                return false;
            }
            case PrisonerStage.Held:
                if (_sim.Buildings.Get(p.Hall) is not { Active: true } && HallFor(p, i) == null) return Free(p, i, PrisonerEnd.Released);
                if (p.Ticks >= DecideTicks)
                {
                    p.Stage = PrisonerStage.Working;
                    p.Ticks = 0;
                }
                return false;
            case PrisonerStage.Working:
            {
                var hall = _sim.Buildings.Get(p.Hall);
                if (hall is not { Active: true } || hall.Owner != p.Captor)
                {
                    if ((hall = HallFor(p, i)) == null) return Free(p, i, PrisonerEnd.Released);
                    p.Stage = PrisonerStage.Marching; // to the next town hall, to be put to work there
                    p.Choice = PrisonerChoice.Work;
                    p.Ticks = 0;
                    Send(i, hall);
                    return false;
                }
                if (p.Ticks % WorkTicks == 0)
                {
                    var good = p.Ticks / WorkTicks % 2 == 1 ? Good.Wood : Good.Stone;
                    if (_sim.Economy.NearestStorage(p.Captor, (hall.X + hall.MaxX) / 2, (hall.Z + hall.MaxZ) / 2) is { } store)
                    {
                        store.Stock[(int)good] += WorkYield;
                        Worked += WorkYield;
                    }
                }
                return false;
            }
            case PrisonerStage.WinningOver:
                if (p.Ticks < WinOverTicks) return false;
                return Free(p, i, PrisonerEnd.WonOver);
        }
        return false;
    }

    /// <summary>Prisoner p (unit index i) is marched off to its captor's nearest town hall.</summary>
    private void March(Prisoner p, int i)
    {
        p.Stage = PrisonerStage.Marching;
        p.Ticks = 0;
        if (HallFor(p, i) is { } hall) Send(i, hall);
    }

    /// <summary>The captor's town hall prisoner p (unit index i) is taken to: the one it was going to, or the nearest; null if none is left.</summary>
    private Building? HallFor(Prisoner p, int i)
    {
        if (_sim.Buildings.Get(p.Hall) is { Active: true } b && b.Owner == p.Captor && b.Def.Kind == BuildingKind.TownHall) return b;
        var u = U;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        Building? best = null;
        long bestD = long.MaxValue;
        foreach (var h in _sim.Buildings.All)
        {
            if (h.Owner != p.Captor || !h.Active || h.Def.Kind != BuildingKind.TownHall) continue;
            long d = h.CentreDistance2(x, z);
            if (d < bestD)
            {
                bestD = d;
                best = h;
            }
        }
        p.Hall = best?.Id ?? 0;
        return best;
    }

    private void Send(int i, Building hall)
    {
        if (_sim.Economy.AccessSpot(hall, out int x, out int z, out int y)) _sim.SendUnit(i, x, z, y);
    }

    private void Halt(int i)
    {
        var u = U;
        u.Order[i] = UnitOrder.Idle;
        u.Blocked[i] = 0;
        u.Field[i] = 0;
    }

    // ---- Rescue -------------------------------------------------------------------------------------

    /// <summary>A unit that frees or guards a prisoner: alive, on its feet, not a prisoner or a beaten beast, and able to fight.</summary>
    private bool Fighter(int j)
    {
        var u = U;
        if (u.Hp[j] <= 0 || u.Subdued[j] || u.Rout[j] > 0 || u.Aboard[j] != 0 || u.Illusion[j] != 0) return false;
        var def = _sim.Content.Units[u.Def[j]];
        return def.CanAttack && def.Role != UnitRole.Worker && !def.IsBoat;
    }

    private bool Near(int i, int j, int columns)
    {
        var u = U;
        if (Math.Abs(u.Y[j] - u.Y[i]) > Height) return false;
        Fix64 dx = u.X[j] - u.X[i], dz = u.Z[j] - u.Z[i];
        return dx * dx + dz * dz <= Fix64.FromInt(columns * columns);
    }

    /// <summary>Prisoner p (unit index i) is freed if one of its own side's fighters is by it and none of its captor's is near.</summary>
    private bool Rescue(Prisoner p, int i)
    {
        var u = U;
        int rescuer = -1;
        for (int j = 0; j < u.Count; j++)
        {
            if (j == i || !Fighter(j)) continue;
            if (u.Owner[j] == p.Captor && Near(i, j, GuardRange)) return false;
            if (rescuer < 0 && u.Owner[j] == p.From && Near(i, j, RescueRange)) rescuer = j;
        }
        if (rescuer < 0) return false;
        Free(p, i, PrisonerEnd.Rescued);
        return true;
    }

    /// <summary>Idle fighters of prisoner p's side, left to fight on their own, walk over to free it.</summary>
    private void CallRescuers(Prisoner p, int i)
    {
        if ((_sim.Tick / LookTicks + p.Id) % 2 != 0) return; // every other look is enough
        var u = U;
        for (int j = 0; j < u.Count; j++)
        {
            if (u.Owner[j] != p.From || !Fighter(j) || !Near(i, j, RescueSight)) continue;
            if (u.Order[j] != UnitOrder.Idle || u.Combat[j] != CombatOrder.Auto || u.Target[j] != 0 || u.TargetBuilding[j] != 0
                || u.Job[j] != UnitJob.None || u.Stance[j] == UnitStance.Hold || u.Penned[j] != 0 || u.Town[j] != 0) continue;
            _sim.SendUnit(j, u.X[i].FloorToInt(), u.Z[i].FloorToInt(), u.Y[i]);
        }
    }

    // ---- Choices ------------------------------------------------------------------------------------

    private enum PrisonerEnd { Rescued, Ransomed, Released, WonOver }

    /// <summary>
    /// The ransom for unit i: <see cref="RansomPercent"/> of what it cost to train, and <see cref="RansomPerRank"/> more
    /// for each of its veteran ranks, each good rounded up.
    /// </summary>
    public GoodAmount[] Ransom(int i)
    {
        var cost = _sim.Content.Units[U.Def[i]].Cost;
        int percent = RansomPercent + RansomPerRank * _sim.Combat.RankOf(i);
        var price = new GoodAmount[cost.Length];
        for (int k = 0; k < cost.Length; k++) price[k] = new GoodAmount(cost[k].Good, (cost[k].Amount * percent + 99) / 100);
        return price;
    }

    /// <summary>True if prisoner p's own side could pay its ransom now.</summary>
    public bool CanRansom(Prisoner p)
    {
        int i = U.IndexOf(p.Id);
        return i >= 0 && p.Stage != PrisonerStage.Yielding && (_sim.Match.Players.Count == 0 || _sim.Match.InPlay(p.From))
            && _sim.Economy.CanAfford(p.From, Ransom(i));
    }

    /// <summary>The player's choices for the prisoners among the command's units, in the command's order (see <see cref="PrisonerChoice"/>).</summary>
    internal void Apply(PrisonerCommand c)
    {
        if (!Enum.IsDefined(c.Choice) || _prisoners.Count == 0) return;
        var seen = new HashSet<int>();
        foreach (int id in c.Units)
        {
            int k = Find(id);
            int i = U.IndexOf(id);
            if (k < 0 || i < 0 || !seen.Add(id)) continue;
            var p = _prisoners[k];
            if (c.PlayerId != p.Captor && !(c.PlayerId == p.From && c.Choice == PrisonerChoice.Ransom)) continue;
            Choose(p, i, c.Choice, c.PlayerId);
        }
    }

    /// <summary>Carries out a choice for prisoner p (unit index i) by the player; true if it is no prisoner any more.</summary>
    private bool Choose(Prisoner p, int i, PrisonerChoice choice, int player)
    {
        if (p.Stage == PrisonerStage.Yielding) return false; // it is still on its knees
        switch (choice)
        {
            case PrisonerChoice.Ransom:
                if (!CanRansom(p)) return false;
                var price = Ransom(i);
                var hall = _sim.Buildings.Get(p.Hall);
                int hx = hall != null ? (hall.X + hall.MaxX) / 2 : U.X[i].FloorToInt(), hz = hall != null ? (hall.Z + hall.MaxZ) / 2 : U.Z[i].FloorToInt();
                if (!_sim.Economy.TrySpend(p.From, price, U.X[i].FloorToInt(), U.Z[i].FloorToInt())) return false;
                if (_sim.Economy.NearestStorage(p.Captor, hx, hz) is { } store)
                    foreach (var g in price) store.Stock[(int)g.Good] += g.Amount;
                return Free(p, i, PrisonerEnd.Ransomed);
            case PrisonerChoice.Release:
                return Free(p, i, PrisonerEnd.Released);
            case PrisonerChoice.Work:
            case PrisonerChoice.WinOver:
                if (p.Stage == PrisonerStage.Marching)
                {
                    p.Choice = choice; // carried out when it gets there
                    return false;
                }
                var stage = choice == PrisonerChoice.Work ? PrisonerStage.Working : PrisonerStage.WinningOver;
                if (p.Stage == stage) return false;
                p.Stage = stage;
                p.Ticks = 0;
                p.Choice = null;
                return false;
        }
        return false;
    }

    /// <summary>Prisoner p (unit index i) is no prisoner any more: back on its own side (going home), or won over to its captor's.</summary>
    private bool Free(Prisoner p, int i, PrisonerEnd end)
    {
        var u = U;
        _prisoners.RemoveAt(Find(p.Id));
        u.Subdued[i] = false;
        Halt(i);
        u.Morale[i] = Math.Max(u.Morale[i], CombatSystem.RallyMorale);
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        if (end == PrisonerEnd.WonOver)
        {
            u.Hp[i] = Math.Max(u.Hp[i], _sim.MaxHpOf(i) / 2);
            WonOver++;
            _sim.Events.Prisoner(p.Captor, GameEventKind.PrisonerWonOver, x, u.Y[i], z, p.Id, u.Def[i], p.From);
            _sim.Events.Prisoner(p.From, GameEventKind.PrisonerTurned, x, u.Y[i], z, p.Id, u.Def[i], p.Captor);
            return true;
        }
        u.Owner[i] = p.From;
        var kind = end switch
        {
            PrisonerEnd.Rescued => GameEventKind.PrisonerRescued,
            PrisonerEnd.Ransomed => GameEventKind.PrisonerRansomed,
            _ => GameEventKind.PrisonerReleased,
        };
        if (end == PrisonerEnd.Rescued) Rescued++;
        else if (end == PrisonerEnd.Ransomed) Ransomed++;
        else Released++;
        _sim.Events.Prisoner(p.From, kind, x, u.Y[i], z, p.Id, u.Def[i], p.Captor);
        _sim.Events.Prisoner(p.Captor, kind, x, u.Y[i], z, p.Id, u.Def[i], p.From);
        // Home it goes; one freed in the field runs for it, too shaken to fight until it rallies.
        if (end == PrisonerEnd.Rescued)
        {
            u.Rout[i] = CombatSystem.RoutTicks;
            u.Morale[i] = 0;
        }
        if (_sim.Economy.TownHall(p.From) is { } home)
        {
            Building best = home;
            long bestD = long.MaxValue;
            foreach (var h in _sim.Buildings.All)
                if (h.Owner == p.From && h.Active && h.Def.Kind == BuildingKind.TownHall && h.CentreDistance2(x, z) < bestD)
                {
                    bestD = h.CentreDistance2(x, z);
                    best = h;
                }
            Send(i, best);
        }
        return true;
    }

    public ulong ComputeHash()
    {
        ulong h = 1469598103934665603UL;
        void Mix(long v) { h = (h ^ (ulong)v) * 1099511628211UL; }
        Mix(_prisoners.Count);
        foreach (var p in _prisoners)
        {
            Mix(p.Id); Mix(p.From); Mix(p.Captor); Mix((int)p.Stage); Mix(p.Ticks); Mix(p.Hall); Mix(p.Choice is { } c ? (int)c + 1 : 0); Mix(p.Taken);
        }
        Mix(_gaveUp.Count);
        foreach (int id in _gaveUp) Mix(id);
        Mix(Taken); Mix(Rescued); Mix(Ransomed); Mix(Released); Mix(WonOver); Mix(Worked);
        return h;
    }
}
