using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>What a skinchanger in disguise is doing (see <c>MonsterSystem.Skinchangers.cs</c>).</summary>
public enum GuiseState : byte
{
    /// <summary>Walking to the building of its next act, looking like a worker of theirs.</summary>
    Walking,
    /// <summary>Standing at the building, at its mischief (<see cref="Impostor.Timer"/> ticks left).</summary>
    Working,
    /// <summary>Its mischief done (or the raid over), slipping away home still in disguise.</summary>
    Leaving,
    /// <summary>Unmasked: in its own shape, fighting whoever caught it or running home with what it stole.</summary>
    Unmasked,
}

/// <summary>What a skinchanger in disguise did to a building (<see cref="GameEventKind.Mischief"/>'s detail).</summary>
public enum MischiefKind : byte
{
    /// <summary>It wrecked a workshop's works: the building stands idle a while, and some of the goods in it are spoiled.</summary>
    Wrecked,
    /// <summary>It stole from a storage, and is making off with the goods.</summary>
    Stole,
}

/// <summary>A skinchanger out on a raid (see <c>MonsterSystem.Skinchangers.cs</c>), by its unit id.</summary>
public sealed class Impostor
{
    /// <summary>The monster (unit id).</summary>
    public int Id { get; internal set; }
    /// <summary>The lair whose raid it is on (lair id).</summary>
    public int Lair { get; internal set; }
    /// <summary>The player whose worker it poses as.</summary>
    public int Player { get; internal set; }
    public GuiseState State { get; internal set; }
    /// <summary>Acts of mischief it has done on this raid.</summary>
    public int Acts { get; internal set; }
    /// <summary>The building it is going to or working at (an id), or 0.</summary>
    public int Building { get; internal set; }
    /// <summary>Ticks of work left at its mischief, while <see cref="GuiseState.Working"/>.</summary>
    public int Timer { get; internal set; }
    /// <summary>Ticks it has been watched by a soldier of theirs (see <see cref="GuiseDef.WatchTicks"/>).</summary>
    public int Watched { get; internal set; }
    /// <summary>The tick until which it is caught in the act by any of theirs near (see <see cref="GuiseDef.CaughtTicks"/>), or 0.</summary>
    public long CaughtUntil { get; internal set; }
    /// <summary>True once its player has been told of a stranger walking in from the wilds on this raid.</summary>
    public bool Seen { get; internal set; }
    // Its hit points at the last look: any loss unmasks it.
    internal int Hp;
}

/// <summary>
/// Skinchangers (<see cref="LairDef.Guise"/>; see "Skinchangers walk in as one of yours" in docs/rules.md): a lair whose
/// raiders go in disguise sends them at a player's storage as a raid does, but each takes the shape of a worker of that
/// player's at the den (<see cref="UnitStore.Guise"/>) and walks into their town as one of theirs, through their own gates.
/// Nobody picks a unit in disguise to fight on their own, and it fights nobody; a unit ordered to attack it still does.
/// In the town it does <see cref="GuiseDef.Acts"/> acts of mischief, each standing <see cref="GuiseDef.WorkTicks"/> at the
/// building: first it wrecks the works of the workshop nearest the storage that no soldier of theirs stands by (it stands
/// idle <see cref="GuiseDef.StallTicks"/>, as one sabotaged does, and <see cref="GuiseDef.Spoil"/> percent of each good in
/// it is spoiled), and last it steals <see cref="RaidDef.Carry"/> of what the storage holds most of and slips away home
/// with it, still in disguise. It is unmasked:
/// <list type="bullet">
/// <item>by any blow, shot or other harm (<see cref="GameEventKind.Unmasked"/> detail 2);</item>
/// <item>by a soldier of theirs who keeps within <see cref="GuiseDef.Spot"/> columns of it for <see cref="GuiseDef.WatchTicks"/>
/// all told (a guard or one on patrol watches twice as hard; the count falls back while nobody watches), detail 0;</item>
/// <item>caught in the act: for <see cref="GuiseDef.CaughtTicks"/> after each act, by any soldier of theirs within twice
/// <see cref="GuiseDef.Spot"/>, detail 1.</item>
/// </list>
/// Unmasked, it is a monster like any other: it turns on whoever caught it, or runs home if it carries goods (killed, it
/// pays them back as any raider). Each act raises the hue and cry in a governed town (<see cref="Building.SearchUntil"/>):
/// the town guard searches round where it was done. The player sees a worker walking in from the wilds that they never
/// trained (<see cref="GameEventKind.StrangerSeen"/>) once they see it further than <see cref="GuiseDef.Town"/> columns
/// from the storage it goes for.
/// </summary>
public sealed partial class MonsterSystem
{
    /// <summary>Ticks between two looks round a skinchanger in disguise for soldiers watching it.</summary>
    public const int WatchEvery = 5;
    /// <summary>How long (ticks) the hue and cry after a skinchanger's mischief lasts in a governed town.</summary>
    public const int SearchTicks = 30 * Simulation.TicksPerSecond;

    // The skinchangers out on raids, by unit id (ascending).
    private readonly List<Impostor> _impostors = new();
    private readonly List<int> _watchers = new();
    // Each player's last mischief done to them: (player, column, tick), newest last; one entry a player.
    private readonly List<(int Player, int X, int Z, long Tick)> _mischief = new();

    /// <summary>The skinchangers out on raids now (in disguise or unmasked), by unit id.</summary>
    public IReadOnlyList<Impostor> Impostors => _impostors;

    /// <summary>Acts of mischief skinchangers have done since the match began.</summary>
    public int Mischiefs { get; private set; }
    /// <summary>Skinchangers unmasked since the match began.</summary>
    public int Unmaskings { get; private set; }

    private static bool Guises(Lair lair) => lair.Monster.Lair!.Guise != null;

    private int FindImpostor(int id)
    {
        int lo = 0, hi = _impostors.Count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2, m = _impostors[mid].Id;
            if (m == id) return mid;
            if (m < id) lo = mid + 1;
            else hi = mid - 1;
        }
        return ~lo;
    }

    /// <summary>The skinchanger with unit id <paramref name="id"/> out on a raid, or null.</summary>
    public Impostor? ImpostorOf(int id) => _impostors.Count > 0 && FindImpostor(id) is var k && k >= 0 ? _impostors[k] : null;

    /// <summary>The player unit i poses as a worker of, or -1 if it is in its own shape.</summary>
    public int GuiseOf(int i) => (uint)i < (uint)U.Count && U.Guise[i] != 0 ? U.Guise[i] - 1 : -1;

    /// <summary>
    /// The last mischief skinchangers did to the player within <paramref name="ticks"/>, or null: the column the skinchanger
    /// is bound for next (the storage it means to rob, while it has not; else the spot of the mischief) and the tick, for
    /// computer players sending soldiers to lie in wait there (AiPlayer.Skinchangers.cs).
    /// </summary>
    public (int X, int Z, long Tick)? LastMischief(int player, int ticks)
    {
        foreach (var m in _mischief)
            if (m.Player == player && _sim.Tick - m.Tick <= ticks) return (m.X, m.Z, m.Tick);
        return null;
    }

    /// <summary>Raider id of the lair takes the shape of a worker of <paramref name="player"/>'s where it stands, and sets off.</summary>
    private void Disguise(Lair lair, int id, int player)
    {
        int i = U.IndexOf(id);
        if (i < 0) return;
        int k = FindImpostor(id);
        if (k >= 0) _impostors.RemoveAt(k);
        else k = ~k;
        _impostors.Insert(k, new Impostor { Id = id, Lair = lair.Id, Player = player, Hp = U.Hp[i] });
        Still(i);
        U.Guise[i] = (byte)(player + 1);
    }

    /// <summary>Skinchanger i in disguise is unmasked (how: 0 watched, 1 caught in the act, 2 struck), turning on unit <paramref name="by"/> if it is not laden.</summary>
    private void Unmask(Lair lair, Impostor imp, int i, int how, int by)
    {
        var u = U;
        u.Guise[i] = 0;
        imp.State = GuiseState.Unmasked;
        imp.Watched = 0;
        Unmaskings++;
        Still(i);
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        _sim.Events.Unmasked(imp.Player, x, u.Y[i], z, lair, how);
        if (by >= 0 && LoadOf(lair, imp.Id) < 0 && u.Hp[by] > 0)
        {
            u.Combat[i] = CombatOrder.Attack;
            u.Target[i] = u.Id[by];
        }
    }

    /// <summary>Every tick while skinchangers are out: forgets those gone, works their mischief, and looks for who watches them.</summary>
    private void StepImpostors()
    {
        var u = U;
        long tick = _sim.Tick;
        for (int k = 0; k < _impostors.Count; k++)
        {
            var imp = _impostors[k];
            int i = u.IndexOf(imp.Id);
            var lair = LairById(imp.Lair);
            if (i < 0 || !IsWild(i) || u.Hp[i] <= 0 || lair == null || !lair.RaiderIds.Contains(imp.Id))
            {
                if (i >= 0) u.Guise[i] = 0;
                _impostors.RemoveAt(k--);
                continue;
            }
            if (imp.State == GuiseState.Unmasked) continue;
            var def = lair.Monster.Lair!.Guise!;
            // Any harm at all, and the shape slips.
            if (u.Hp[i] < imp.Hp)
            {
                int by = u.HitBy[i] != 0 ? u.IndexOf(u.HitBy[i]) : -1;
                Unmask(lair, imp, i, 2, by);
                continue;
            }
            imp.Hp = u.Hp[i];
            if (imp.State == GuiseState.Working && --imp.Timer <= 0) Act(lair, def, imp, i);
            if ((tick + imp.Id) % WatchEvery == 0) Watch(lair, def, imp, i);
        }
    }

    // Soldiers of the player skinchanger i poses for, near it: they watch it, and unmask it once they have watched long
    // enough, or at once right after an act.
    private void Watch(Lair lair, GuiseDef def, Impostor imp, int i)
    {
        var u = U;
        bool caught = imp.CaughtUntil > _sim.Tick;
        Fix64 r = Fix64.FromInt(caught ? def.Spot * 2 : def.Spot);
        _sim.Combat.Allies(u.X[i], u.Y[i], u.Z[i], r, 3, imp.Player, _watchers);
        int watcher = -1, weight = 0;
        foreach (int j in _watchers)
        {
            if (u.Hp[j] <= 0 || u.Aboard[j] != 0 || u.Subdued[j] || !Soldier(j)) continue;
            int w = u.Combat[j] is CombatOrder.Guard or CombatOrder.Patrol ? 2 : 1;
            if (w > weight || w == weight && u.Id[j] < u.Id[watcher]) (watcher, weight) = (j, w);
        }
        if (watcher >= 0 && caught && _sim.Vision.SeesUnit(imp.Player, i))
        {
            Unmask(lair, imp, i, 1, watcher);
            return;
        }
        imp.Watched = watcher >= 0 ? imp.Watched + WatchEvery * weight : Math.Max(0, imp.Watched - WatchEvery / 2);
        if (imp.Watched >= def.WatchTicks)
        {
            Unmask(lair, imp, i, 0, watcher);
            return;
        }
        // A worker of theirs walking in from the wilds that they never trained: they wonder who it is.
        if (!imp.Seen && imp.State == GuiseState.Walking && lair.RaidTarget != 0 && _sim.Buildings.Get(lair.RaidTarget) is { } store
            && store.ColumnDistance(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) > def.Town && _sim.Vision.SeesUnit(imp.Player, i))
        {
            imp.Seen = true;
            _sim.Events.StrangerSeen(imp.Player, u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt(), lair);
        }
    }

    /// <summary>Skinchanger i's mischief at its building is done: the workshop is wrecked, or the storage robbed.</summary>
    private void Act(Lair lair, GuiseDef def, Impostor imp, int i)
    {
        var u = U;
        var b = _sim.Buildings.Get(imp.Building);
        imp.State = GuiseState.Walking;
        if (b == null || !b.Active || b.Owner != imp.Player) return; // gone or taken while it worked: it finds another
        bool steal = b.Def.Storage && b.Id == lair.RaidTarget;
        MischiefKind kind;
        if (steal)
        {
            var good = MostHeld(b);
            int n = Math.Min(lair.Monster.Lair!.Raid!.Carry, b.Stock[(int)good]);
            if (n > 0)
            {
                b.Stock[(int)good] -= n;
                int at = SearchLoad(lair, imp.Id);
                if (at >= 0) lair.LoadList[at] = (imp.Id, good, lair.LoadList[at].Amount + n);
                else lair.LoadList.Insert(~at, (imp.Id, good, n));
            }
            kind = MischiefKind.Stole;
            imp.State = GuiseState.Leaving;
        }
        else
        {
            b.Sabotaged = Math.Max(b.Sabotaged, def.StallTicks);
            for (int g = 0; g < b.Stock.Length; g++) b.Stock[g] -= b.Stock[g] * def.Spoil / 100;
            kind = MischiefKind.Wrecked;
        }
        imp.Acts++;
        imp.Building = 0;
        if (imp.Acts >= def.Acts) imp.State = GuiseState.Leaving;
        imp.CaughtUntil = _sim.Tick + def.CaughtTicks;
        Mischiefs++;
        _sim.Events.Mischief(b, lair, kind);
        int bx = b.X + b.Def.SizeX / 2, bz = b.Z + b.Def.SizeZ / 2;
        // Where it is bound next, for those who look (AiPlayer.Skinchangers): the storage it means to rob, while it
        // still has that to do; else the spot of the mischief.
        int lx = bx, lz = bz;
        if (imp.State != GuiseState.Leaving && _sim.Buildings.Get(lair.RaidTarget) is { Active: true } store && store.Owner == imp.Player)
            (lx, lz) = (store.X + store.Def.SizeX / 2, store.Z + store.Def.SizeZ / 2);
        _mischief.RemoveAll(m => m.Player == imp.Player);
        _mischief.Add((imp.Player, lx, lz, _sim.Tick));
        HueAndCry(imp.Player, bx, bz);
    }

    // A governed town hall of the player's within its governor's reach of column (x, z) (the nearest, then lowest id) raises
    // the hue and cry there: its town guard searches round it.
    private void HueAndCry(int player, int x, int z)
    {
        Building? best = null;
        int bestD = int.MaxValue;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner != player || b.Def.Kind != BuildingKind.TownHall || !b.Active) continue;
            if (b.Governor == GovernorFocus.None || b.TownDefenceOff) continue;
            int d = b.ColumnDistance(x, z);
            if (d > Automation.AutomationSystem.GovernRadius || d >= bestD) continue;
            (best, bestD) = (b, d);
        }
        if (best == null) return;
        best.SearchX = x;
        best.SearchZ = z;
        best.SearchUntil = _sim.Tick + SearchTicks;
    }

    /// <summary>
    /// The workshop of the player's a skinchanger wrecks next: a finished building of theirs that works (not a storage,
    /// house, wall, gate, tower, light, bridge or totem), not idle already, with no soldier of theirs within
    /// <see cref="GuiseDef.Spot"/> + 2 columns of it, nearest the storage (ties to the lowest id); null if there is none
    /// within the town's reach (<see cref="GuiseDef.Town"/> columns of the storage).
    /// </summary>
    private Building? Workshop(GuiseDef def, int player, Building store)
    {
        Building? best = null;
        long bestD = long.MaxValue, reach = 4L * def.Town * def.Town;
        int sx = store.X + store.Def.SizeX / 2, sz = store.Z + store.Def.SizeZ / 2;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner != player || !b.Active || b.Sabotaged > 0 || b.Def.Storage || b.Def.IsRampart || b.Def.IsBridge) continue;
            if (b.Def.Kind is BuildingKind.House or BuildingKind.Wall or BuildingKind.Gate or BuildingKind.Tower or BuildingKind.Light
                or BuildingKind.Totem or BuildingKind.Bridge or BuildingKind.Storehouse) continue;
            long d = b.CentreDistance2(sx, sz);
            if (d > reach || d > bestD || d == bestD && best != null && b.Id > best.Id) continue;
            if (Guarded(b, player, def.Spot + 2)) continue;
            (best, bestD) = (b, d);
        }
        return best;
    }

    // True if a soldier of the player stands within r columns of building b.
    private bool Guarded(Building b, int player, int r)
    {
        var u = U;
        for (int j = 0; j < u.Count; j++)
        {
            if (u.Owner[j] != player || !Soldier(j)) continue;
            if (b.ColumnDistance(u.X[j].FloorToInt(), u.Z[j].FloorToInt()) <= r) return true;
        }
        return false;
    }

    /// <summary>
    /// Called once a second for a lair whose raiders go in disguise, with its raid out (in place of the walking raid's
    /// drive, MonsterSystem.Raids.cs): each skinchanger goes on with its mischief, slips away, or, unmasked, fights or runs.
    /// </summary>
    private void DriveGuise(Lair lair, RaidDef raid)
    {
        var u = U;
        var def = lair.Monster.Lair!.Guise!;
        var target = lair.RaidTarget != 0 ? _sim.Buildings.Get(lair.RaidTarget) : null;
        if (target == null || target.Owner != lair.RaidPlayer || !target.Active)
        {
            int first = u.IndexOf(lair.RaiderIds[0]);
            target = RaidTargetNear(lair, raid, u.X[first].FloorToInt(), u.Z[first].FloorToInt(), lair.RaidPlayer);
            lair.RaidTarget = target?.Id ?? 0;
        }
        bool givenUp = target == null || _sim.Tick >= lair.RaidEnds;
        Fix64 home = Fix64.FromInt(HomeRadius);
        _raidHome.Clear();
        for (int k = 0; k < lair.RaiderIds.Count; k++)
        {
            int id = lair.RaiderIds[k];
            int i = u.IndexOf(id);
            var imp = ImpostorOf(id);
            int load = LoadOf(lair, id);
            bool leaving = imp == null || imp.State == GuiseState.Leaving || givenUp
                || imp.State == GuiseState.Unmasked && (load >= 0 || u.Target[i] == 0);
            if (leaving)
            {
                if (Distance2(i, lair) <= home * home)
                {
                    // Home: what it stole goes on the hoard, and it is itself again, guarding the hollow.
                    if (load >= 0)
                    {
                        var (_, g, n) = lair.LoadList[load];
                        lair.Hoard[(int)g] += n;
                        lair.LoadList.RemoveAt(load);
                    }
                    u.Guise[i] = 0;
                    if (FindImpostor(id) is var at && at >= 0) _impostors.RemoveAt(at);
                    lair.RaiderIds.RemoveAt(k--);
                    continue;
                }
                if (imp != null && imp.State != GuiseState.Unmasked)
                {
                    // Still in disguise: it walks home as a worker would, by its side's gates.
                    imp.State = GuiseState.Leaving;
                    if (!(u.Order[i] == UnitOrder.Move && u.OrderX[i] == lair.HomeX && u.OrderZ[i] == lair.HomeZ))
                        _sim.SendUnit(i, lair.HomeX, lair.HomeZ, lair.HomeY);
                    continue;
                }
                bool headed = u.Order[i] == UnitOrder.Move && u.OrderX[i] == lair.HomeX && u.OrderZ[i] == lair.HomeZ;
                if (!headed) _raidHome.Add(id);
                continue;
            }
            if (imp!.State is GuiseState.Unmasked or GuiseState.Working) continue; // fighting whoever caught it, or at its mischief
            // Walking: to the workshop it wrecks first, then the storage it robs.
            var b = imp.Building != 0 ? _sim.Buildings.Get(imp.Building) : null;
            if (b == null || !b.Active || b.Owner != imp.Player || b.Sabotaged > 0 && b != target)
            {
                b = imp.Acts + 1 < def.Acts ? Workshop(def, imp.Player, target!) ?? target : target;
                imp.Building = b!.Id;
            }
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if (b.ColumnDistance(x, z) <= StealReach)
            {
                imp.State = GuiseState.Working;
                imp.Timer = def.WorkTicks;
                Still(i);
                continue;
            }
            var (gx, gz) = (b.X + b.Def.SizeX / 2, b.Z + b.Def.SizeZ / 2);
            if (u.Order[i] == UnitOrder.Move && u.OrderX[i] == gx && u.OrderZ[i] == gz) continue; // on its way
            _sim.SendUnit(i, gx, gz, b.Y);
            u.ArriveRadius[i] = Fix64.FromInt(StealReach);
        }
        if (_raidHome.Count > 0) _sim.Issue(new MoveCommand(Simulation.WildPlayer, _raidHome.ToArray(), lair.HomeX, lair.HomeZ, lair.HomeY));
    }

    // The skin hollows marked at match setup that are not in the world yet: the wild monster (its index in
    // ContentDb.WildMonsters), the den's column and the tick it comes with its first skinchanger.
    private readonly List<(int Monster, int X, int Z, long At)> _hollows = new();

    /// <summary>
    /// The skin hollows marked at match setup that are not in the world yet: (x, z) the den's column and the tick its first
    /// skinchanger comes home and the hollow with it. Until then nothing of it is in the world, so a match is played as it
    /// would be without it (no building, no unit to shift the others' ids).
    /// </summary>
    public IEnumerable<(int X, int Z, long At)> ComingHollows => _hollows.Select(h => (h.X, h.Z, h.At));

    // The hollows whose tick has come are placed empty (their totem raised, unless someone has built by it since: then it
    // never comes) and their first skinchanger comes home at once.
    private void ComeHome(long tick)
    {
        for (int n = 0; n < _hollows.Count; n++)
        {
            var (k, x, z, at) = _hollows[n];
            if (tick < at) continue;
            _hollows.RemoveAt(n--);
            if (BuiltBy(x, z) || Place(_sim.Content.WildMonsters[k], x, z, pack: false) is not { } lair) continue;
            lair.NextBirth = tick;
        }
    }

    // True if a building or a town stands within BuildingGap of column (x, z).
    private bool BuiltBy(int x, int z)
    {
        foreach (var b in _sim.Buildings.All)
            if (b.ColumnDistance(x, z) <= BuildingGap) return true;
        foreach (var town in _sim.Cities.Towns)
            if (!town.Deep && town.ColumnDistance(x, z) <= BuildingGap) return true;
        return false;
    }

    private void HashImpostors(Action<long> mix)
    {
        if (_hollows.Count > 0)
        {
            mix(_hollows.Count);
            foreach (var (k, x, z, at) in _hollows) { mix(k); mix(x); mix(z); mix(at); }
        }
        mix(_impostors.Count);
        foreach (var m in _impostors)
        {
            mix(m.Id); mix(m.Lair); mix(m.Player); mix((int)m.State); mix(m.Acts); mix(m.Building); mix(m.Timer);
            mix(m.Watched); mix(m.CaughtUntil); mix(m.Seen ? 1 : 0); mix(m.Hp);
        }
        mix(_mischief.Count);
        foreach (var (p, x, z, t) in _mischief) { mix(p); mix(x); mix(z); mix(t); }
        mix(Mischiefs); mix(Unmaskings);
    }
}
