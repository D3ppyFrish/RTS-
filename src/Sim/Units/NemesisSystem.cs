using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>A big wild monster that lived through a fight with the players and remembers it (see <see cref="NemesisSystem"/>).</summary>
public sealed class Nemesis
{
    /// <summary>The monster's unit id.</summary>
    public int Target { get; internal set; }
    /// <summary>Its unit type (kept, so it can be named after it is gone).</summary>
    public int Def { get; internal set; }
    /// <summary>The lair it belongs to (an id), or 0.</summary>
    public int Lair { get; internal set; }
    /// <summary>Its rank, 1 to <see cref="NemesisSystem.MaxRank"/>: one for each fight it lived through, up to the most.</summary>
    public int Rank { get; internal set; }
    /// <summary>Which of <see cref="NemesisSystem.Names"/> it bears.</summary>
    public int Name { get; internal set; }
    /// <summary>The kind of troops that hurt it most in the last fight it lived through: it is ready for them now.</summary>
    public WarbandFoe Scar { get; internal set; }
    /// <summary>The player whose units hurt it most in the last fight it lived through: the one it comes back for.</summary>
    public int Grudge { get; internal set; }
    /// <summary>Fights it lived through (it keeps counting past the highest rank).</summary>
    public int Fights { get; internal set; }
    /// <summary>The tick it became a nemesis, and the tick it last rose (or relearned).</summary>
    public long Since { get; internal set; }
    public long Rose { get; internal set; }
    /// <summary>What it is doing about its grudge.</summary>
    public VendettaState Vendetta { get; internal set; }
    /// <summary>At home: the tick it may next set out. Out: the tick it gives up and goes home.</summary>
    public long VendettaTick { get; internal set; }
    /// <summary>The building (an id) it is going for or battering on its vendetta, or 0.</summary>
    public int VendettaTarget { get; internal set; }
    /// <summary>Times it set out on a vendetta.</summary>
    public int Vendettas { get; internal set; }
}

/// <summary>What a nemesis is doing about its grudge (see <see cref="NemesisSystem"/>).</summary>
public enum VendettaState : byte
{
    /// <summary>At its den, licking its wounds and guarding it as its pack does.</summary>
    Home,
    /// <summary>Out for the player it bears the grudge against, fighting whatever it meets on the way.</summary>
    Out,
    /// <summary>Going home: its vendetta done or given up, fighting on the way.</summary>
    Returning,
    /// <summary>Hurt badly on its vendetta: running home, fighting nobody, to come back stronger.</summary>
    Fleeing,
}

/// <summary>
/// Nemeses (see "Nemeses" under Monsters and taming in docs/rules.md): a big wild monster of a lair (at least
/// <see cref="BigHp"/> hit points; not the warlord, who keeps his own score, nor the kraken) that lives through a real fight
/// with the players remembers it, and comes back stronger.
/// <list type="bullet">
/// <item><b>A fight</b> on it (a monster of a lair's pack) lasts while the players' units keep hurting it; it is over once nothing has for
/// <see cref="FightOverTicks"/>. If it took at least <see cref="ScarPercent"/> of its hit points and still lives, it lived
/// through it: it rises a rank (up to <see cref="MaxRank"/>), and the first time it gets a name (<see cref="Names"/>).</item>
/// <item><b>Stronger</b>: each rank, <see cref="RankHp"/> percent more hit points, <see cref="RankAttack"/> percent harder
/// blows, and <see cref="RankGuard"/> percent less from every hit.</item>
/// <item><b>It learns</b> from the fight it lived through: the kind of troops that hurt it most (foot, bowmen and casters, or
/// riders) is its scar. It takes <see cref="ScarGuard"/> percent less from them, strikes them <see cref="ScarEdge"/> percent
/// harder, and goes for the nearest of them within <see cref="ScarReach"/> columns first. Each fight it lives through
/// teaches it again.</item>
/// <item><b>A bigger bounty</b>: it is posted at once (<see cref="BountySystem"/>), its bounty <see cref="BountySystem.NemesisGold"/>
/// percent richer for each rank and allowed past the usual most.</item>
/// <item><b>It comes back</b> for the player who hurt it most (its grudge): a plain lair's nemesis, healed to
/// <see cref="ReadyPercent"/> percent at its den <see cref="RestTicks"/> after it got home, sets out alone at that player's
/// storage nearest its den, fighting what it meets, batters what it reaches, and goes home after
/// <see cref="OutTicks"/>. Hurt below <see cref="FleePercent"/> on the way, short of the highest rank, it runs home fighting
/// nobody (to come back stronger). A roaming boss's next rampage goes for that player.</item>
/// </list>
/// Whoever kills it takes its bounty as for any wanted monster. All numbers are first guesses.
/// </summary>
public sealed class NemesisSystem
{
    /// <summary>A lair's monster needs at least this many hit points to its kind to become a nemesis.</summary>
    public const int BigHp = 300;
    /// <summary>A fight is over once nothing of the players' has hurt the monster for this many ticks.</summary>
    public const int FightOverTicks = 15 * Simulation.TicksPerSecond;
    /// <summary>The share of its hit points (percent) a monster must lose in a fight to remember it.</summary>
    public const int ScarPercent = 25;
    /// <summary>The highest rank.</summary>
    public const int MaxRank = 3;
    /// <summary>Percent more hit points, harder blows, and less from every hit for each rank.</summary>
    public const int RankHp = 10, RankAttack = 10, RankGuard = 5;
    /// <summary>Percent less a nemesis takes from the kind of troops it is scarred by, and percent harder it strikes them.</summary>
    public const int ScarGuard = 25, ScarEdge = 20;
    /// <summary>The most percent less a nemesis takes from a hit.</summary>
    public const int GuardMost = 45;
    /// <summary>Columns within which a fighting nemesis goes for the kind of troops that scarred it first.</summary>
    public const int ScarReach = 8;
    /// <summary>Ticks after it gets home before a nemesis may set out on its vendetta.</summary>
    public const int RestTicks = 150 * Simulation.TicksPerSecond;
    /// <summary>Percent of its hit points a nemesis must be back to before it sets out.</summary>
    public const int ReadyPercent = 80;
    /// <summary>Ticks a vendetta lasts before the nemesis goes home.</summary>
    public const int OutTicks = 180 * Simulation.TicksPerSecond;
    /// <summary>Percent of its hit points below which a nemesis short of the highest rank runs home from its vendetta.</summary>
    public const int FleePercent = 30;
    /// <summary>Columns from its den within which a nemesis going home is home.</summary>
    public const int HomeReach = 8;
    /// <summary>Columns from a building it reached within which a nemesis on its vendetta looks for the next of the player's to batter.</summary>
    public const int BatterRange = 20;
    /// <summary>Columns from the footprint of its target at which a nemesis on its vendetta has got there.</summary>
    public const int ArriveReach = 5;

    /// <summary>The names a nemesis takes, the first that no other nemesis bears from a pick by its id.</summary>
    public static readonly string[] Names =
    {
        "Gorrath", "Ulvmaw", "Skarrok", "Hrothgul", "Murkfang", "Grimhide", "Vargul", "Thrakka",
        "Bonegnaw", "Krosh", "Drevna", "Ashmaw", "Grulk", "Morrowbane", "Kethra", "Sorrowtooth",
    };

    private sealed class Fight
    {
        public readonly int[] ByPlayer = new int[Simulation.WildPlayer];
        public readonly int[] ByFoe = new int[4];
        public int Taken;
        public long Last;
    }

    private readonly Simulation _sim;
    // The nemeses alive, in the order they rose.
    private readonly List<Nemesis> _nemeses = new();
    // Fights going on on the big monsters, by unit id.
    private readonly SortedDictionary<int, Fight> _fights = new();
    private readonly List<int> _done = new();
    private readonly List<int> _near = new();

    internal NemesisSystem(Simulation sim) => _sim = sim;

    private UnitStore U => _sim.Units;

    /// <summary>The nemeses alive, in the order they rose.</summary>
    public IReadOnlyList<Nemesis> All => _nemeses;
    /// <summary>True if any monster has become a nemesis this match (the fighting asks about them only then).</summary>
    public bool Any { get; private set; }
    /// <summary>Monsters that became nemeses, ranks they rose after that, nemeses slain, and vendettas since the match began.</summary>
    public int Risen { get; private set; }
    public int RanksRisen { get; private set; }
    public int Slain { get; private set; }
    public int VendettasSent { get; private set; }

    /// <summary>The nemesis unit <paramref name="id"/> is, or null.</summary>
    public Nemesis? Of(int id)
    {
        if (!Any) return null;
        foreach (var n in _nemeses)
            if (n.Target == id) return n;
        return null;
    }

    /// <summary>The nemesis unit i (an index) is, or null.</summary>
    public Nemesis? At(int i) => Any && (uint)i < (uint)U.Count ? Of(U.Id[i]) : null;

    /// <summary>A nemesis's full name: "Gorrath the Arrow-Scarred", "Gorrath Twice-Scarred", "Gorrath the Unbroken".</summary>
    public static string NameOf(Nemesis n)
    {
        string name = Names[n.Name % Names.Length];
        return n.Rank switch
        {
            <= 1 => $"{name} the {ScarWord(n.Scar)}-Scarred",
            2 => $"{name} Twice-Scarred",
            _ => $"{name} the Unbroken",
        };
    }

    /// <summary>The word for what left a scar ("Arrow" for bowmen and casters).</summary>
    public static string ScarWord(WarbandFoe foe) => foe switch
    {
        WarbandFoe.Ranged => "Arrow",
        WarbandFoe.Riders => "Hoof",
        _ => "Spear",
    };

    /// <summary>True if unit type def is big enough, and of a lair, to become a nemesis.</summary>
    public static bool Big(UnitDef def) =>
        def.MaxHp >= BigHp && def.Lair is { } l && l.Warlord == null && l.Kraken == null && !def.IsBoat;

    /// <summary>True if unit i can become (or stay) a nemesis: a wild monster big enough, not a town's, not tamed nor an illusion.</summary>
    private bool Eligible(int i)
    {
        var u = U;
        return u.Owner[i] == Simulation.WildPlayer && u.Town[i] == 0 && !u.Subdued[i] && u.Illusion[i] == 0 && Big(_sim.Content.Units[u.Def[i]]);
    }

    /// <summary>Extra hit points nemesis unit i has for its rank (0 for anyone else).</summary>
    public int ExtraHp(int i)
    {
        if (At(i) is not { } n) return 0;
        return _sim.Content.Units[U.Def[i]].MaxHp * n.Rank * RankHp / 100;
    }

    /// <summary>Percent less a nemesis of rank <paramref name="rank"/> scarred by <paramref name="scar"/> takes from a hit by a unit of type <paramref name="by"/>.</summary>
    public static int GuardAgainst(int rank, WarbandFoe scar, UnitDef by) =>
        Math.Min(GuardMost, rank * RankGuard + (scar != WarbandFoe.None && MonsterSystem.FoeOf(by) == scar ? ScarGuard : 0));

    /// <summary>Percent harder a nemesis of rank <paramref name="rank"/> scarred by <paramref name="scar"/> strikes a unit of type <paramref name="on"/>.</summary>
    public static int EdgeOn(int rank, WarbandFoe scar, UnitDef on) =>
        rank * RankAttack + (scar != WarbandFoe.None && MonsterSystem.FoeOf(on) == scar ? ScarEdge : 0);

    /// <summary>
    /// What a nemesis is worth in percent of a plain monster of its kind, weighed by a computer player's hunting party: its
    /// harder blows over the share of each blow it still takes, counting half its scar's edge and guard (the party is not
    /// all of the kind that scarred it).
    /// </summary>
    public static int WorthPercent(Nemesis n)
    {
        int edge = n.Rank * RankAttack + ScarEdge / 2, guard = Math.Min(GuardMost, n.Rank * RankGuard + ScarGuard / 2);
        return (100 + edge) * 100 / (100 - guard);
    }

    /// <summary>
    /// Percent more (or, negative, less) a hit by unit i (of type <paramref name="def"/>) does to unit t (of type
    /// <paramref name="target"/>) for a nemesis: less on a nemesis from a player's unit, more by a nemesis on one; 0 else.
    /// </summary>
    internal int Edge(int i, UnitDef def, int t, UnitDef target)
    {
        var u = U;
        int edge = 0;
        if (u.Owner[t] == Simulation.WildPlayer && u.Owner[i] < Simulation.WildPlayer && Of(u.Id[t]) is { } hit)
            edge -= GuardAgainst(hit.Rank, hit.Scar, def);
        if (u.Owner[i] == Simulation.WildPlayer && u.Owner[t] < Simulation.WildPlayer && Of(u.Id[i]) is { } by)
            edge += EdgeOn(by.Rank, by.Scar, target);
        return edge;
    }

    /// <summary>True if nemesis unit <paramref name="id"/> is away from its den on its vendetta: its lair does not call it home.</summary>
    internal bool Away(int id)
    {
        if (!Any) return false;
        var n = Of(id);
        return n != null && n.Vendetta != VendettaState.Home;
    }

    /// <summary>The player nemesis unit i (an index) bears a grudge against, or -1.</summary>
    public int GrudgeOf(int i) => At(i)?.Grudge ?? -1;

    /// <summary>Player's unit i struck <paramref name="hp"/> hit points off wild unit t: counted on the fight on t, if t is big enough.</summary>
    internal void Struck(int i, int t, int hp)
    {
        var u = U;
        if (hp <= 0 || u.Owner[t] != Simulation.WildPlayer || (uint)u.Owner[i] >= Simulation.WildPlayer) return;
        if (_sim.Content.Units[u.Def[t]].MaxHp < BigHp || !Eligible(t)) return;
        int id = u.Id[t];
        if (!_fights.TryGetValue(id, out var f)) _fights[id] = f = new Fight();
        f.Taken += hp;
        f.ByPlayer[u.Owner[i]] += hp;
        f.ByFoe[(int)MonsterSystem.FoeOf(_sim.Content.Units[u.Def[i]])] += hp;
        f.Last = _sim.Tick;
        // Set upon at its den, it stays to see the fight out and lick its wounds before it sets out on its vendetta.
        if (Of(id) is { Vendetta: VendettaState.Home } n && n.VendettaTick < _sim.Tick + RestTicks) n.VendettaTick = _sim.Tick + RestTicks;
    }

    /// <summary>Unit d (an index, just dead or beaten) fell: a nemesis is no more.</summary>
    internal void Fell(int d)
    {
        int id = U.Id[d];
        _fights.Remove(id);
        if (Of(id) is not { } n) return;
        _nemeses.Remove(n);
        Slain++;
    }

    /// <summary>Once a second: fights that are over are weighed, nemeses gone are forgotten, and the nemeses go about their grudges.</summary>
    internal void Step()
    {
        if (_sim.Tick % Simulation.TicksPerSecond != 0) return;
        var u = U;
        for (int k = _nemeses.Count - 1; k >= 0; k--)
        {
            int i = u.IndexOf(_nemeses[k].Target);
            if (i >= 0 && Eligible(i)) continue;
            _nemeses.RemoveAt(k); // tamed, gone off the map, drowned
        }
        if (_fights.Count > 0)
        {
            _done.Clear();
            foreach (var (id, f) in _fights)
            {
                int i = u.IndexOf(id);
                if (i < 0 || !Eligible(i) || u.Hp[i] <= 0) { _done.Add(id); continue; }
                if (_sim.Tick - f.Last < FightOverTicks) continue;
                _done.Add(id);
                if ((long)f.Taken * 100 >= (long)_sim.Content.Units[u.Def[i]].MaxHp * ScarPercent) Survived(i, f);
            }
            foreach (int id in _done) _fights.Remove(id);
        }
        foreach (var n in _nemeses)
        {
            int i = u.IndexOf(n.Target);
            GoFor(n, i);
            Drive(n, i);
        }
    }

    /// <summary>Monster i lived through fight f: it becomes a nemesis, or rises a rank, and learns what hurt it.</summary>
    private void Survived(int i, Fight f)
    {
        var u = U;
        int grudge = 0, scar = 1;
        for (int p = 1; p < f.ByPlayer.Length; p++)
            if (f.ByPlayer[p] > f.ByPlayer[grudge]) grudge = p;
        for (int k = 2; k < f.ByFoe.Length; k++)
            if (f.ByFoe[k] > f.ByFoe[scar]) scar = k;
        var n = Of(u.Id[i]);
        bool rose;
        if (n == null)
        {
            // Only a lair's own beast: a wave's or an event's monster has no den to lick its wounds in.
            if (LairOf(u.Id[i]) is not { } lair) return;
            n = new Nemesis
            {
                Target = u.Id[i], Def = u.Def[i], Lair = lair.Id, Rank = 1, Name = PickName(u.Id[i]),
                Since = _sim.Tick, VendettaTick = _sim.Tick + RestTicks,
            };
            _nemeses.Add(n);
            Any = true;
            Risen++;
            rose = true;
        }
        else
        {
            rose = n.Rank < MaxRank;
            if (rose)
            {
                n.Rank++;
                RanksRisen++;
            }
        }
        n.Scar = (WarbandFoe)scar;
        n.Grudge = grudge;
        n.Fights++;
        n.Rose = _sim.Tick;
        // Its new rank's hit points come as wounds to heal: it is no better off now, only once it has licked them.
        _sim.Bounties.Nemesis(i, n.Rank);
        int x = u.X[i].FloorToInt(), y = u.Y[i], z = u.Z[i].FloorToInt();
        for (int p = 0; p < Simulation.WildPlayer; p++) _sim.Events.NemesisRose(p, x, y, z, n.Target, n.Def, n.Rank * 16 + n.Grudge * 2 + (rose ? 1 : 0));
    }

    /// <summary>The first of the names no nemesis alive bears, from a pick by the unit's id and the map's seed.</summary>
    private int PickName(int id)
    {
        int start = (int)((((ulong)(uint)id * 2654435761UL) ^ _sim.Seed) % (ulong)Names.Length);
        for (int k = 0; k < Names.Length; k++)
        {
            int pick = (start + k) % Names.Length;
            bool taken = false;
            foreach (var n in _nemeses)
                if (n.Name == pick) taken = true;
            if (!taken) return pick;
        }
        return start;
    }

    /// <summary>The lair whose pack unit <paramref name="id"/> is in, or null.</summary>
    private Lair? LairOf(int id)
    {
        foreach (var lair in _sim.Monsters.Lairs)
            if (!lair.Cleared && lair.PackIds.Contains(id)) return lair;
        return null;
    }

    /// <summary>
    /// True if the lair is a plain one whose nemesis goes out on a vendetta: on open ground, not a roaming boss's (its
    /// rampages go for the grudge instead), nor one with ways of its own (raids, the dead, curses, ambushes, the deep, a
    /// vault, a haunt, the dusk tree, pools, burrows, stone).
    /// </summary>
    public static bool Vengeful(UnitDef monster) =>
        monster.Lair is { } l && l.Rampage == null && l.Raid == null && l.Necro == null && l.Coven == null && l.Barrow == null
        && l.Waylay == null && l.Warlord == null && l.Kraken == null && !l.Vault && !l.Haunt && !l.DuskTree && !l.Lurk
        && l.Cavern == CavernSpot.None && l.Hunt == 0 && l.Burrow == null && monster.Stone == null && monster.Flight == null;

    /// <summary>A fighting nemesis goes for the nearest of the kind of troops that scarred it within <see cref="ScarReach"/>, if it is not on one already.</summary>
    private void GoFor(Nemesis n, int i)
    {
        var u = U;
        if (n.Scar == WarbandFoe.None || n.Vendetta == VendettaState.Fleeing || u.Target[i] == 0) return;
        int at = u.IndexOf(u.Target[i]);
        if (at >= 0 && MonsterSystem.FoeOf(_sim.Content.Units[u.Def[at]]) == n.Scar) return;
        _sim.Combat.Near(u.X[i], u.Y[i], u.Z[i], Fix64.FromInt(ScarReach), CombatSystem.MoraleHeight, Simulation.WildPlayer, allies: false, _near);
        int best = -1;
        Fix64 bestD = Fix64.Zero;
        foreach (int j in _near)
        {
            if (u.Hp[j] <= 0 || (uint)u.Owner[j] >= Simulation.WildPlayer || u.Aboard[j] != 0 || u.Delving[j]) continue;
            var def = _sim.Content.Units[u.Def[j]];
            if (MonsterSystem.FoeOf(def) != n.Scar || def.Flight != null && !_sim.Content.Units[u.Def[i]].IsRanged) continue;
            if (!_sim.Vision.SeesUnit(Simulation.WildPlayer, j)) continue;
            Fix64 dx = u.X[j] - u.X[i], dz = u.Z[j] - u.Z[i], d = dx * dx + dz * dz;
            if (best < 0 || d < bestD || d == bestD && u.Id[j] < u.Id[best]) (best, bestD) = (j, d);
        }
        if (best >= 0) _sim.Issue(new AttackCommand(Simulation.WildPlayer, new[] { n.Target }, u.Id[best]));
    }

    /// <summary>A nemesis about its grudge: sets out once rested, goes on, batters what it reaches, runs, comes home (see the top).</summary>
    private void Drive(Nemesis n, int i)
    {
        var u = U;
        var def = _sim.Content.Units[u.Def[i]];
        var lair = n.Lair != 0 ? _sim.Monsters.GetLair(n.Lair) : null;
        if (lair == null || lair.Cleared || !Vengeful(def))
        {
            n.Vendetta = VendettaState.Home;
            return;
        }
        long tick = _sim.Tick;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        int max = _sim.MaxHpOf(i);
        switch (n.Vendetta)
        {
            case VendettaState.Home:
            {
                if (tick < n.VendettaTick || u.Target[i] != 0 || (long)u.Hp[i] * 100 < (long)max * ReadyPercent) return;
                if (StorageNearest(lair.X, lair.Z, n.Grudge) is not { } b)
                {
                    n.VendettaTick = tick + RestTicks;
                    return;
                }
                n.Vendetta = VendettaState.Out;
                n.VendettaTarget = b.Id;
                n.VendettaTick = tick + OutTicks;
                n.Vendettas++;
                VendettasSent++;
                Mid(b, out int bx, out int bz);
                _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, new[] { n.Target }, bx, bz));
                _sim.Events.NemesisVendetta(n.Grudge, bx, b.Y, bz, n.Target, n.Def, n.Rank);
                return;
            }
            case VendettaState.Out:
            {
                if (n.Rank < MaxRank && (long)u.Hp[i] * 100 < (long)max * FleePercent)
                {
                    n.Vendetta = VendettaState.Fleeing;
                    _sim.Issue(new MoveCommand(Simulation.WildPlayer, new[] { n.Target }, lair.HomeX, lair.HomeZ, lair.HomeY));
                    return;
                }
                var b = n.VendettaTarget != 0 ? _sim.Buildings.Get(n.VendettaTarget) : null;
                if (b == null || b.Owner != n.Grudge)
                {
                    b = BuildingNear(x, z, n.Grudge, BatterRange) ?? StorageNearest(x, z, n.Grudge);
                    n.VendettaTarget = b?.Id ?? 0;
                }
                if (b == null || tick >= n.VendettaTick)
                {
                    GoHome(n, lair);
                    return;
                }
                if (u.Target[i] != 0) return; // at grips with someone on the way
                if (b.ColumnDistance(x, z) <= ArriveReach)
                {
                    if (u.TargetBuilding[i] != b.Id) _sim.Issue(new AttackBuildingCommand(Simulation.WildPlayer, new[] { n.Target }, b.Id));
                    return;
                }
                if (u.Order[i] == UnitOrder.Idle)
                {
                    Mid(b, out int bx, out int bz);
                    _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, new[] { n.Target }, bx, bz));
                }
                return;
            }
            case VendettaState.Returning:
            case VendettaState.Fleeing:
            {
                if (IntMath.Distance(x, z, lair.X, lair.Z) <= HomeReach)
                {
                    n.Vendetta = VendettaState.Home;
                    n.VendettaTarget = 0;
                    n.VendettaTick = tick + RestTicks;
                    return;
                }
                if (u.Order[i] == UnitOrder.Idle && u.Target[i] == 0)
                {
                    if (n.Vendetta == VendettaState.Fleeing)
                        _sim.Issue(new MoveCommand(Simulation.WildPlayer, new[] { n.Target }, lair.HomeX, lair.HomeZ, lair.HomeY));
                    else _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, new[] { n.Target }, lair.HomeX, lair.HomeZ));
                }
                return;
            }
        }
    }

    private void GoHome(Nemesis n, Lair lair)
    {
        n.Vendetta = VendettaState.Returning;
        n.VendettaTarget = 0;
        _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, new[] { n.Target }, lair.HomeX, lair.HomeZ));
    }

    private static void Mid(Building b, out int x, out int z) => (x, z) = (b.X + b.Def.SizeX / 2, b.Z + b.Def.SizeZ / 2);

    /// <summary>The player's storage nearest (x, z), ties to the lowest id, or null.</summary>
    private Building? StorageNearest(int x, int z, int player)
    {
        Building? best = null;
        long bestD = long.MaxValue;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner != player || !b.Active || !b.Def.Storage) continue;
            long d = b.CentreDistance2(x, z);
            if (d < bestD || (d == bestD && best != null && b.Id < best.Id)) (bestD, best) = (d, b);
        }
        return best;
    }

    /// <summary>The player's building nearest (x, z) within <paramref name="range"/> columns of its footprint, ties to the lowest id, or null.</summary>
    private Building? BuildingNear(int x, int z, int player, int range)
    {
        Building? best = null;
        long bestD = long.MaxValue;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner != player || b.ColumnDistance(x, z) > range) continue;
            long d = b.CentreDistance2(x, z);
            if (d < bestD || (d == bestD && best != null && b.Id < best.Id)) (bestD, best) = (d, b);
        }
        return best;
    }

    public ulong ComputeHash()
    {
        ulong h = 14695981039346656037UL;
        void Mix(long v) { h = (h ^ (ulong)v) * 1099511628211UL; }
        Mix(_nemeses.Count);
        foreach (var n in _nemeses)
        {
            Mix(n.Target); Mix(n.Def); Mix(n.Lair); Mix(n.Rank); Mix(n.Name); Mix((int)n.Scar); Mix(n.Grudge); Mix(n.Fights);
            Mix(n.Since); Mix(n.Rose); Mix((int)n.Vendetta); Mix(n.VendettaTick); Mix(n.VendettaTarget); Mix(n.Vendettas);
        }
        Mix(_fights.Count);
        foreach (var (id, f) in _fights)
        {
            Mix(id); Mix(f.Taken); Mix(f.Last);
            foreach (int v in f.ByPlayer) Mix(v);
            foreach (int v in f.ByFoe) Mix(v);
        }
        Mix(Risen); Mix(RanksRisen); Mix(Slain); Mix(VendettasSent);
        return h;
    }
}
