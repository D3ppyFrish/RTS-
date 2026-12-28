using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>A bounty posted on a wild monster (see <see cref="BountySystem"/>).</summary>
public sealed class Bounty
{
    /// <summary>The wanted monster's unit id.</summary>
    public int Target { get; internal set; }
    /// <summary>Its unit type (kept, so the board can name it after it is gone).</summary>
    public int Def { get; internal set; }
    /// <summary>The tick it was posted.</summary>
    public long Posted { get; internal set; }
    /// <summary>The gold it was posted at, before the harm it has done since.</summary>
    public int Base { get; internal set; }
    /// <summary>Hit points of the players' units it has struck off, and the players' units it has killed, since the match began.</summary>
    public int Harm { get; internal set; }
    public int Kills { get; internal set; }
    /// <summary>Where it was last seen doing harm (or where it was when posted), and when: the notice's "last seen".</summary>
    public int X { get; internal set; }
    public int Y { get; internal set; }
    public int Z { get; internal set; }
    public long Seen { get; internal set; }

    /// <summary>For a nemesis (see <see cref="NemesisSystem"/>): its rank; 0 for any other monster.</summary>
    public int Rank { get; internal set; }

    /// <summary>
    /// The gold it pays now: its posting plus a share of the harm it has done, up to <see cref="BountySystem.MostGold"/>; for
    /// a nemesis, <see cref="BountySystem.NemesisGold"/> percent more for each rank, up to <see cref="BountySystem.NemesisMost"/> more for each.
    /// </summary>
    public int Gold
    {
        get
        {
            int gold = Base + Harm / BountySystem.HarmPerGold + Kills * BountySystem.GoldPerKill;
            if (Rank <= 0) return Math.Min(BountySystem.MostGold, gold);
            return Math.Min(BountySystem.MostGold + Rank * BountySystem.NemesisMost, gold * (100 + Rank * BountySystem.NemesisGold) / 100);
        }
    }
}

/// <summary>A bounty claimed: who claimed it, on what, where and for how much (for alerts, drawing and the match's story).</summary>
public readonly record struct BountyClaim(long Tick, int Player, int Def, int Gold, int X, int Y, int Z, int Killer);

/// <summary>
/// Bounties on monsters (see "Bounties" under Monsters and taming in docs/rules.md). The wild monsters that menace the
/// players get a price on their heads that everyone sees, and whoever lands the kill takes it, so rivals race for the
/// same prize.
/// <list type="bullet">
/// <item><b>Posted</b> (checked once a second): the leader (the one with the most hit points, ties to the lower id) of a
/// lair's pack as it goes out against a player: on a rampage (the dragon, the hydra), marching its risen dead (a
/// necromancer) or brewing a curse (a witch coven). And any wild monster at all once it has struck
/// <see cref="PostAtHarm"/> hit points off the players' units (a raider out of a gnoll camp or a harpy eyrie, the kraken,
/// a pirate crew's captain, a bandit). Raids are not posted as they set out: they come often, and a bounty on each paid
/// a steady trickle of gold that was enough to change who won the computer players' matches. It is posted at <see cref="BaseGold"/> gold and a share of its hit points
/// (<see cref="GoldPerHp"/>). A city-state's guards are never posted. A growing den (the shade stalkers') has one bounty up at a
/// time: the harm of the rest of its pack goes onto it (issue #665).</item>
/// <item><b>It grows</b> with the harm the monster does to the players' units, posted or not yet: a gold for every
/// <see cref="HarmPerGold"/> hit points it strikes off and <see cref="GoldPerKill"/> for each unit it kills, up to
/// <see cref="MostGold"/>.</item>
/// <item><b>Claimed</b> by the player whose unit kills it (or beats it, for a taming faction): its gold goes into their
/// storage nearest the kill, and every player is told who took it. Killed by the wild, drowned, or gone off the map, the
/// bounty is withdrawn, and everyone is told that too.</item>
/// <item>At most <see cref="MostPosted"/> are up at once. A new one worth more than the cheapest one up takes its place
/// (that one is withdrawn).</item>
/// </list>
/// Armies take a hunt as a goal (<see cref="ArmyGoal.HuntBounties"/>, see <c>ArmySystem.Bounties.cs</c>), and the smart
/// computer players' hunting parties go for a bountied pack first (<c>AiPlayer.Hunt.cs</c>). All numbers are first guesses.
/// </summary>
public sealed class BountySystem
{
    /// <summary>Gold every bounty is posted at, before its share of the monster's hit points.</summary>
    public const int BaseGold = 20;
    /// <summary>A bounty is posted at a gold for each this many of the monster's hit points (on top of <see cref="BaseGold"/>).</summary>
    public const int GoldPerHp = 15;
    /// <summary>A bounty grows a gold for each this many hit points its monster strikes off the players' units.</summary>
    public const int HarmPerGold = 4;
    /// <summary>A bounty grows this much gold for each of the players' units its monster kills.</summary>
    public const int GoldPerKill = 10;
    /// <summary>The most a bounty pays.</summary>
    public const int MostGold = 600;
    /// <summary>Any wild monster that has struck this many hit points off the players' units is posted.</summary>
    public const int PostAtHarm = 120;
    /// <summary>Percent more a nemesis's bounty pays for each rank, and how much past <see cref="MostGold"/> it may go for each.</summary>
    public const int NemesisGold = 50, NemesisMost = 200;
    /// <summary>The most bounties up at once.</summary>
    public const int MostPosted = 5;

    private readonly Simulation _sim;
    // The bounties up now, in the order they were posted.
    private readonly List<Bounty> _posted = new();
    // The harm done by wild monsters not posted (yet), by unit id: hit points struck off, and kills.
    private readonly SortedDictionary<int, (int Harm, int Kills)> _menace = new();
    private readonly List<BountyClaim> _claims = new();
    private readonly int[] _claimed = new int[Simulation.WildPlayer + 1];
    private readonly int[] _gold = new int[Simulation.WildPlayer + 1];

    internal BountySystem(Simulation sim) => _sim = sim;

    private UnitStore U => _sim.Units;

    /// <summary>The bounties up now, in the order they were posted.</summary>
    public IReadOnlyList<Bounty> Posted => _posted;
    /// <summary>The bounties claimed since the match began, in order.</summary>
    public IReadOnlyList<BountyClaim> Claims => _claims;
    /// <summary>Bounties posted, and withdrawn, since the match began.</summary>
    public int PostedCount { get; private set; }
    public int Withdrawn { get; private set; }

    /// <summary>How many bounties the player has claimed, and the gold they took for them.</summary>
    public int ClaimedBy(int player) => (uint)player <= Simulation.WildPlayer ? _claimed[player] : 0;
    public int GoldOf(int player) => (uint)player <= Simulation.WildPlayer ? _gold[player] : 0;

    /// <summary>The bounty on unit <paramref name="id"/>, or null if it has none.</summary>
    public Bounty? On(int id)
    {
        foreach (var b in _posted)
            if (b.Target == id) return b;
        return null;
    }

    /// <summary>True if unit i (an index) can have a bounty: a wild monster, not a city-state's guard nor a tamed one.</summary>
    private bool Wanted(int i) => i >= 0 && U.Owner[i] == Simulation.WildPlayer && U.Town[i] == 0 && !U.Subdued[i];

    /// <summary>Wild monster <paramref name="by"/> (an index) struck <paramref name="hp"/> hit points off player's unit <paramref name="t"/>.</summary>
    internal void Struck(int by, int t, int hp)
    {
        if (hp <= 0 || !Wanted(by) || (uint)U.Owner[t] >= Simulation.WildPlayer || U.Town[t] != 0) return;
        Harm(by, hp, 0, t);
    }

    /// <summary>Wild monster <paramref name="by"/> (an index) killed player's unit <paramref name="t"/>.</summary>
    internal void Killed(int by, int t)
    {
        if (!Wanted(by) || (uint)U.Owner[t] >= Simulation.WildPlayer || U.Town[t] != 0) return;
        Harm(by, 0, 1, t);
    }

    private void Harm(int by, int hp, int kills, int t)
    {
        var u = U;
        if (On(u.Id[by]) is { } b)
        {
            b.Harm += hp;
            b.Kills += kills;
            (b.X, b.Y, b.Z, b.Seen) = (u.X[t].FloorToInt(), u.Y[t], u.Z[t].FloorToInt(), _sim.Tick);
            return;
        }
        int id = u.Id[by];
        // One of a growing den's pack, with a pack-mate posted already: its harm goes onto that one bounty.
        if (DenBounty(id) is { } den)
        {
            den.Harm += hp;
            den.Kills += kills;
            (den.X, den.Y, den.Z, den.Seen) = (u.X[t].FloorToInt(), u.Y[t], u.Z[t].FloorToInt(), _sim.Tick);
            return;
        }
        _menace.TryGetValue(id, out var m);
        _menace[id] = (m.Harm + hp, m.Kills + kills);
    }

    /// <summary>
    /// For one of a growing den's pack (a lair whose pack grows, the shade stalkers'), the bounty already up on another of
    /// that pack, or null. A growing den gets one bounty at a time, which the whole pack's harm feeds: a bounty on each
    /// stalker that grew up flooded the board, 16 to 39 alerts a match, pushed off the packs out marching, and paid a
    /// steady trickle of gold (issue #665).
    /// </summary>
    private Bounty? DenBounty(int id)
    {
        if (_posted.Count == 0) return null;
        foreach (var lair in _sim.Monsters.Lairs)
        {
            if (lair.Cleared || lair.Monster.Lair is not { GrowTicks: > 0 } || !lair.PackIds.Contains(id)) continue;
            foreach (int mate in lair.PackIds)
                if (mate != id && On(mate) is { } b) return b;
            return null;
        }
        return null;
    }

    /// <summary>
    /// Unit d (an index, wild, just dead or beaten) fell to <paramref name="killer"/> (an index, or -1): its bounty, if it has
    /// one, is claimed by the killer's player, or withdrawn if no player's unit got it.
    /// </summary>
    internal void Fell(int d, int killer)
    {
        var u = U;
        int id = u.Id[d];
        _menace.Remove(id);
        if (On(id) is not { } b) return;
        _posted.Remove(b);
        int player = killer >= 0 ? u.Owner[killer] : -1;
        int x = u.X[d].FloorToInt(), y = u.Y[d], z = u.Z[d].FloorToInt();
        if ((uint)player >= Simulation.WildPlayer)
        {
            Withdraw(b, x, y, z);
            return;
        }
        int gold = b.Gold;
        if (_sim.Economy.NearestStorage(player, x, z) is { } store) store.Stock[(int)Good.Gold] += gold;
        _claimed[player]++;
        _gold[player] += gold;
        _claims.Add(new BountyClaim(_sim.Tick, player, b.Def, gold, x, y, z, u.Id[killer]));
        for (int p = 0; p < Simulation.WildPlayer; p++) _sim.Events.BountyClaimed(p, x, y, z, b.Def, player, gold);
    }

    private void Withdraw(Bounty b, int x, int y, int z)
    {
        Withdrawn++;
        for (int p = 0; p < Simulation.WildPlayer; p++) _sim.Events.BountyWithdrawn(p, x, y, z, b.Target, b.Def);
    }

    /// <summary>Once a second: bounties on monsters gone are withdrawn, the harm of the dead forgotten, and new bounties posted.</summary>
    internal void Step()
    {
        if (_sim.Tick % Simulation.TicksPerSecond != 0) return;
        var u = U;
        for (int k = _posted.Count - 1; k >= 0; k--)
        {
            var b = _posted[k];
            int i = u.IndexOf(b.Target);
            if (i >= 0 && Wanted(i)) continue;
            _posted.RemoveAt(k);
            // Tamed (an Orc beat it: it was claimed as it fell), or gone off the map, drowned, sunk: nobody took it.
            if (i < 0 || !u.Subdued[i]) Withdraw(b, b.X, b.Y, b.Z);
        }
        if (_menace.Count > 0)
        {
            List<int>? gone = null, due = null;
            foreach (var (id, m) in _menace)
            {
                int i = u.IndexOf(id);
                if (i < 0 || !Wanted(i)) (gone ??= new()).Add(id);
                else if (m.Harm >= PostAtHarm) (due ??= new()).Add(id);
            }
            if (gone != null) foreach (int id in gone) _menace.Remove(id);
            if (due != null) foreach (int id in due) Post(u.IndexOf(id)); // in id order
        }
        foreach (var lair in _sim.Monsters.Lairs)
        {
            if (lair.Cleared) continue;
            if (lair.Rampage is RampageState.Marching or RampageState.Ravaging) Post(Leader(lair.Pack));
            else if (lair.Coven == CovenState.Brewing) Post(Leader(lair.Pack));
            else if (lair.Marching.Count > 0) Post(Leader(lair.Pack));
        }
    }

    /// <summary>
    /// Wild monster i (an index) became a nemesis or rose a rank (<see cref="NemesisSystem"/>): its bounty, posted now if it
    /// had none, pays for its rank.
    /// </summary>
    internal void Nemesis(int i, int rank)
    {
        if (!Wanted(i)) return;
        int id = U.Id[i];
        if (On(id) == null) Post(i, rank);
        if (On(id) is { } b) b.Rank = rank;
    }

    /// <summary>The one of the units (ids) with the most hit points to its kind (ties to the lower id), or -1: an index.</summary>
    private int Leader(IReadOnlyList<int> ids)
    {
        var u = U;
        int best = -1;
        foreach (int id in ids)
        {
            int i = u.IndexOf(id);
            if (!Wanted(i)) continue;
            if (best < 0) { best = i; continue; }
            int hp = _sim.Content.Units[u.Def[i]].MaxHp, bestHp = _sim.Content.Units[u.Def[best]].MaxHp;
            if (hp > bestHp || hp == bestHp && id < u.Id[best]) best = i;
        }
        return best;
    }

    /// <summary>Posts a bounty on wild monster i (an index), unless it has one, or there is no room for one worth so little.</summary>
    private void Post(int i, int rank = 0)
    {
        if (i < 0) return;
        var u = U;
        int id = u.Id[i];
        if (On(id) != null) return;
        var def = _sim.Content.Units[u.Def[i]];
        _menace.TryGetValue(id, out var m);
        if (rank == 0 && DenBounty(id) is { } den)
        {
            // Its den has one up already (two came due at once): what it did goes onto that one.
            den.Harm += m.Harm;
            den.Kills += m.Kills;
            _menace.Remove(id);
            return;
        }
        var b = new Bounty
        {
            Target = id, Def = def.Index, Posted = _sim.Tick, Base = BaseGold + def.MaxHp / GoldPerHp,
            Harm = m.Harm, Kills = m.Kills, X = u.X[i].FloorToInt(), Y = u.Y[i], Z = u.Z[i].FloorToInt(), Seen = _sim.Tick, Rank = rank,
        };
        if (_posted.Count >= MostPosted)
        {
            // Full: it takes the place of the cheapest one up (the newer of two as cheap), if it is worth more.
            int low = -1;
            for (int k = 0; k < _posted.Count; k++)
                if (low < 0 || _posted[k].Gold <= _posted[low].Gold) low = k;
            if (b.Gold <= _posted[low].Gold) return;
            var dropped = _posted[low];
            _posted.RemoveAt(low);
            Withdraw(dropped, dropped.X, dropped.Y, dropped.Z);
        }
        _menace.Remove(id);
        _posted.Add(b);
        PostedCount++;
        for (int p = 0; p < Simulation.WildPlayer; p++) _sim.Events.BountyPosted(p, b.X, b.Y, b.Z, id, def.Index, b.Gold);
    }

    public ulong ComputeHash()
    {
        ulong h = 14695981039346656037UL;
        void Mix(long v) { h = (h ^ (ulong)v) * 1099511628211UL; }
        Mix(_posted.Count);
        foreach (var b in _posted)
        {
            Mix(b.Target); Mix(b.Def); Mix(b.Posted); Mix(b.Base); Mix(b.Harm); Mix(b.Kills); Mix(b.X); Mix(b.Y); Mix(b.Z); Mix(b.Seen);
            if (b.Rank > 0) Mix(b.Rank);
        }
        Mix(_menace.Count);
        foreach (var (id, m) in _menace) { Mix(id); Mix(m.Harm); Mix(m.Kills); }
        Mix(_claims.Count);
        for (int p = 0; p <= Simulation.WildPlayer; p++) { Mix(_claimed[p]); Mix(_gold[p]); }
        Mix(PostedCount);
        Mix(Withdrawn);
        return h;
    }
}
