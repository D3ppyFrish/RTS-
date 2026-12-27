using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Units;

namespace Rts.Sim.World;

/// <summary>One of the map's old ruins (see <see cref="RegionMap.Ruins"/>) and what was left in it.</summary>
public sealed class AncientRuin
{
    /// <summary>Position in <see cref="RuinSystem.Ruins"/> (and in the map's list).</summary>
    public int Index { get; init; }
    /// <summary>The middle column, and the level of its floor (units stand on the block above).</summary>
    public int X { get; init; }
    public int Y { get; init; }
    public int Z { get; init; }
    /// <summary>What it holds, or null if the data has nothing for it.</summary>
    public RuinFindDef? Find { get; internal set; }
    /// <summary>The player whose units found what it held, or -1 while nobody has.</summary>
    public int SearchedBy { get; internal set; } = -1;
    /// <summary>The tick it was searched, or -1.</summary>
    public long SearchedAt { get; internal set; } = -1;
    /// <summary>The unit (id) that found it, or 0.</summary>
    public int Finder { get; internal set; }
    /// <summary>Ticks of searching done on it by each player's units (see <see cref="RuinSystem.SearchTicks"/>).</summary>
    internal readonly int[] Work = new int[Simulation.WildPlayer + 1];

    public bool Searched => SearchedBy >= 0;

    /// <summary>
    /// A sealed vault in the deep caves (see <see cref="RuinSystem.Vaults"/>), not a ruin on the surface: not an ancient
    /// site, known to a player only once found (see <see cref="RuinSystem.Knows"/>), and guarded.
    /// </summary>
    public bool Deep { get; init; }
    /// <summary>
    /// The lair (id) of the vault's guardians, 0 (a ruin on the surface, or a vault with none), or
    /// <see cref="RuinSystem.Dormant"/> while they have not woken.
    /// </summary>
    public int Guards { get; internal set; }
    /// <summary>
    /// A haunted ruin (see <see cref="RuinSystem.Haunts"/>): its wardfires, three cold braziers round it; empty for a ruin
    /// that is not haunted.
    /// </summary>
    public Wardfire[] Wardfires { get; internal set; } = System.Array.Empty<Wardfire>();
    /// <summary>True for a haunted ruin (one with wardfires).</summary>
    public bool Haunted => Wardfires.Length > 0;
    /// <summary>For a haunted ruin: every wardfire is lit and its dead rise no more.</summary>
    public bool Laid { get; internal set; }
    /// <summary>For a vault: a bit for each player who knows where it is (see <see cref="RuinSystem.Knows"/>).</summary>
    public int KnownBy { get; internal set; }

    /// <summary>As an ancient site (see <see cref="DominionSystem"/>): the player who holds it, or -1.</summary>
    public int Holder { get; internal set; } = -1;
    /// <summary>The tick the holder took it, or -1.</summary>
    public long HeldSince { get; internal set; } = -1;
    /// <summary>The player whose fighting units are taking it, or -1.</summary>
    public int Claimant { get; internal set; } = -1;
    /// <summary>Ticks the claimant has had it to themselves, of <see cref="DominionSystem.ClaimTicks"/>.</summary>
    public int Claim { get; internal set; }
}

/// <summary>
/// Searching the map's old ruins (the design doc's discoveries: the story is told by what the land holds). The map
/// generator puts up the broken walls of old stone halls in the open country (<see cref="RegionGenerator.RuinsPer512"/>
/// for every 512 by 512 blocks). At match start each is given one find from <c>data/ruins.json</c>
/// (<see cref="RuinFindDef"/>), shuffled by the map's seed: goods, a relic, or both, with a line of writing that tells
/// a little of who built them. A find with a relic goes to one ruin at most.
///
/// Any player's units can search a ruin (<see cref="SearchRuinCommand"/>): they walk into it and search, and every
/// tick each one inside (up to <see cref="MaxHands"/> of a player's) adds a tick of work to their player's search of
/// it. The first player to reach <see cref="SearchTicks"/> gets the find: the goods go into their storage nearest the
/// ruin, and the relic to the unit that found it if it can bear one (a fighting unit with none yet), or it is left
/// lying at its feet for one that can (see <see cref="DroppedItemSystem"/>). A ruin is searched once a match; rivals'
/// searches of it are over. An order of any other kind, a fight, running away or being beaten stops a unit
/// searching; work done stays with its player. All numbers are starting guesses to be tuned in playtests.
/// </summary>
public sealed partial class RuinSystem
{
    /// <summary>Ticks of one unit's searching to find what a ruin holds: 12 seconds.</summary>
    public const int SearchTicks = 12 * Simulation.TicksPerSecond;
    /// <summary>Most units of one player whose searching counts each tick: more get in each other's way.</summary>
    public const int MaxHands = 3;
    /// <summary>Columns from a ruin's middle (across) within which a unit searches it: inside its walls.</summary>
    public const int Reach = RegionGenerator.RuinHalf - 1;
    /// <summary>Levels above or below the ruin's floor a searching unit may stand.</summary>
    public const int ReachHeight = 2;

    private readonly Simulation _sim;
    private readonly List<AncientRuin> _ruins = new();
    private readonly List<AncientRuin> _sites = new();
    private readonly List<AncientRuin> _vaults = new();
    // Units searching (in the order they started) and the ruin each searches.
    private readonly List<Searcher> _searchers = new();

    private sealed class Searcher
    {
        public int Id;
        public int Ruin;
        public int Player;
        public int X, Y, Z;
    }

    public RuinSystem(Simulation sim)
    {
        _sim = sim;
    }

    private UnitStore U => _sim.Units;

    /// <summary>The map's ruins, in the map's order, then its sealed vaults (see <see cref="Vaults"/>).</summary>
    public IReadOnlyList<AncientRuin> Ruins => _ruins;

    /// <summary>The old ruins on the surface, in the map's order: the first of <see cref="Ruins"/>, and the ancient sites (see <see cref="DominionSystem"/>).</summary>
    public IReadOnlyList<AncientRuin> Sites => _sites;

    /// <summary>
    /// The sealed vaults in the deep caves (see <see cref="RegionMap.Vaults"/>), after the ruins in <see cref="Ruins"/>:
    /// searched as a ruin is, but each holds one of the finds kept for them (<see cref="RuinFindDef.Deep"/>), is guarded
    /// by a lair of <see cref="Content.ContentDb.VaultGuards"/> and cannot be searched while one of them lives (see
    /// <see cref="Guarded"/>), and is known to a player only once found (see <see cref="Knows"/>).
    /// </summary>
    public IReadOnlyList<AncientRuin> Vaults => _vaults;

    /// <summary>Columns (across) and levels within which a player's unit underground finds a vault.</summary>
    public const int FindReach = 14, FindHeight = 6;

    /// <summary>Vaults are looked for every this many ticks.</summary>
    public const int FindEvery = 8;

    /// <summary>
    /// True if the player knows of the ruin: a ruin on the surface always (they see it as they see the land); a vault once
    /// one of their units underground has come within <see cref="FindReach"/> of it, or the writing in an old ruin they
    /// searched told them of it.
    /// </summary>
    public bool Knows(int player, AncientRuin ruin) =>
        !ruin.Deep || (player >= 0 && player < Simulation.WildPlayer && (ruin.KnownBy & (1 << player)) != 0);

    /// <summary>The vault the lair (id) guards, or null.</summary>
    public AncientRuin? VaultGuardedBy(int lair)
    {
        if (lair == 0) return null;
        foreach (var v in _vaults)
            if (v.Guards == lair) return v;
        return null;
    }

    /// <summary>
    /// True while the vault's guardians are not all dead (always false for a ruin on the surface), and while they still
    /// stand asleep in their niches, not yet woken (<see cref="Dormant"/>).
    /// </summary>
    public bool Guarded(AncientRuin ruin)
    {
        if (ruin.Guards == Dormant) return true;
        if (ruin.Guards == 0 || _sim.Monsters.GetLair(ruin.Guards) is not { Cleared: false } lair) return false;
        if (ruin.Haunted) return true; // its dead rise again until every wardfire burns and the last is beaten
        foreach (int id in lair.Pack)
            if (U.IndexOf(id) is var i and >= 0 && U.Hp[i] > 0 && !U.Subdued[i]) return true;
        return false;
    }

    /// <summary>The ruin (index) the unit (id) is searching, or -1.</summary>
    public int Searching(int id)
    {
        foreach (var s in _searchers)
            if (s.Id == id) return s.Ruin;
        return -1;
    }

    /// <summary>Ticks of searching the player's units have done on the ruin (index), of <see cref="SearchTicks"/>.</summary>
    public int Progress(int player, int ruin) =>
        ruin >= 0 && ruin < _ruins.Count && player >= 0 && player <= Simulation.WildPlayer ? _ruins[ruin].Work[player] : 0;

    /// <summary>The ruin on the surface whose walls stand round column (x, z) (within a block of them), or null.</summary>
    public AncientRuin? At(int x, int z)
    {
        int r = RegionGenerator.RuinHalf + 1;
        foreach (var ruin in _sites)
            if (Math.Abs(x - ruin.X) <= r && Math.Abs(z - ruin.Z) <= r) return ruin;
        return null;
    }

    /// <summary>
    /// The ruin or vault whose walls stand round block (x, y, z): within a block of them across, and from its floor to
    /// <paramref name="above"/> levels over it. Null if none.
    /// </summary>
    public AncientRuin? At(int x, int y, int z, int above = 5)
    {
        int r = RegionGenerator.RuinHalf + 1;
        foreach (var ruin in _ruins)
            if (Math.Abs(x - ruin.X) <= r && Math.Abs(z - ruin.Z) <= r && y >= ruin.Y && y <= ruin.Y + above) return ruin;
        return null;
    }

    public ulong ComputeHash()
    {
        ulong h = 14695981039346656037UL;
        void Mix(long v) { h = (h ^ (ulong)v) * 1099511628211UL; }
        Mix(_ruins.Count);
        foreach (var r in _ruins)
        {
            Mix(r.X); Mix(r.Y); Mix(r.Z); Mix(r.Find?.Index ?? -1); Mix(r.SearchedBy); Mix(r.SearchedAt); Mix(r.Finder);
            if (r.Deep) { Mix(r.Guards); Mix(r.KnownBy); }
            if (r.Haunted)
            {
                Mix(r.Guards); Mix(r.Laid ? 1 : 0);
                foreach (var f in r.Wardfires) { Mix(f.X); Mix(f.Y); Mix(f.Z); Mix(f.Lit ? 1 : 0); Mix(f.LitBy); Mix(f.KindledBy); Mix(f.Kindling); }
            }
            foreach (int w in r.Work) Mix(w);
        }
        Mix(_searchers.Count);
        foreach (var s in _searchers)
        {
            Mix(s.Id); Mix(s.Ruin); Mix(s.Player); Mix(s.X); Mix(s.Y); Mix(s.Z);
        }
        return h;
    }

    // --- Setup -------------------------------------------------------------------------------------

    /// <summary>
    /// Match setup (the simulation calls it when it starts; call it again after adding ruins to the map by hand): a
    /// ruin for each of the map's (<see cref="RegionMap.Ruins"/>), each given a find. The finds are
    /// shuffled by the map's seed and dealt out in turn; one with a relic is dealt once, and when there are more
    /// ruins than finds, the rest go round the finds without one.
    /// </summary>
    public void Place()
    {
        _ruins.Clear();
        _sites.Clear();
        _vaults.Clear();
        _searchers.Clear();
        var finds = _sim.Content.RuinFinds.Where(f => !f.Deep).ToList();
        var rng = new DeterministicRandom(_sim.Map.Seed ^ 0x5E7A1C0FFEEUL);
        for (int k = finds.Count - 1; k > 0; k--)
        {
            int j = rng.Range(0, k + 1);
            (finds[k], finds[j]) = (finds[j], finds[k]);
        }
        finds.RemoveAll(f => f.Haunted);
        var again = finds.FindAll(f => f.Relic == null);
        int n = 0;
        foreach (var (x, y, z) in _sim.Map.Ruins) _ruins.Add(new AncientRuin { Index = n++, X = x, Y = y, Z = z });
        _sites.AddRange(_ruins);
        // The haunted ruins first, on a stream of their own, each given one of the finds kept for them (round again once
        // all are out); the plain finds are dealt to the rest in the map's order, as they would be with no haunted ruin.
        PlaceHaunts(_ruins);
        var haunted = _sim.Content.RuinFinds.Where(f => f.Haunted).ToList();
        var hrng = new DeterministicRandom(_sim.Map.Seed ^ 0x4A07ED5EA1UL);
        for (int k = haunted.Count - 1; k > 0; k--)
        {
            int j = hrng.Range(0, k + 1);
            (haunted[k], haunted[j]) = (haunted[j], haunted[k]);
        }
        int dealt = 0, hn = 0;
        foreach (var ruin in _ruins)
        {
            if (ruin.Haunted) { ruin.Find = haunted[hn++ % haunted.Count]; continue; }
            ruin.Find = dealt < finds.Count ? finds[dealt] : again.Count > 0 ? again[(dealt - finds.Count) % again.Count] : null;
            dealt++;
        }

        // The vaults: the finds kept for them, shuffled on a stream of their own (the ruins' are dealt as they always were),
        // each once while they last, then round again.
        var deep = _sim.Content.RuinFinds.Where(f => f.Deep).ToList();
        var vrng = new DeterministicRandom(_sim.Map.Seed ^ 0x7A017EDBEEFUL);
        for (int k = deep.Count - 1; k > 0; k--)
        {
            int j = vrng.Range(0, k + 1);
            (deep[k], deep[j]) = (deep[j], deep[k]);
        }
        int v = 0;
        foreach (var (x, y, z) in _sim.Map.Vaults)
        {
            var vault = new AncientRuin { Index = n++, X = x, Y = y, Z = z, Find = deep.Count > 0 ? deep[v % deep.Count] : null, Deep = true };
            _ruins.Add(vault);
            _vaults.Add(vault);
            v++;
        }
    }

    /// <summary>
    /// Match setup, once the lairs are placed: a lair of the first of <see cref="Content.ContentDb.VaultGuards"/> in each
    /// vault, its den in the middle of the floor and its pack round it (the vaults' guardians come last of every lair, so
    /// the rest are where they were without them). None if the data has no guardian.
    /// </summary>
    public void PlaceGuards()
    {
        if (_sim.Content.VaultGuards.Count == 0) return;
        foreach (var vault in _vaults) vault.Guards = Dormant;
    }

    /// <summary>
    /// <see cref="AncientRuin.Guards"/> of a vault whose guardians have not woken yet: they step out of the walls (their lair
    /// is placed) the first time a player's unit underground comes within <see cref="FindReach"/> of the vault (see
    /// <see cref="LookForVaults"/>). Until then nothing of theirs is in the match, so a match nobody delves in plays as it
    /// would with no vaults at all, and they cost nothing to step.
    /// </summary>
    public const int Dormant = -1;

    /// <summary>A vault's dormant guardians wake: their lair is placed at the vault (none if there is no room).</summary>
    public void Wake(AncientRuin vault)
    {
        if (vault.Guards != Dormant) return;
        vault.Guards = _sim.Monsters.Place(_sim.Content.VaultGuards[0], vault.X, vault.Z, near: vault.Y + 1) is { } lair ? lair.Id : 0;
    }

    /// <summary>
    /// Every <see cref="FindEvery"/> ticks: a player's unit underground (natural ground over its head, see
    /// <see cref="VisionSystem.Covered"/>) within <see cref="FindReach"/> columns and <see cref="FindHeight"/> levels of a
    /// vault its player does not know of finds it (in vault order, then unit order).
    /// </summary>
    private void LookForVaults()
    {
        if (_vaults.Count == 0 || _sim.Tick % FindEvery != 0) return;
        var u = U;
        foreach (var vault in _vaults)
        {
            int all = (1 << Simulation.WildPlayer) - 1;
            if ((vault.KnownBy & all) == all && vault.Guards != Dormant) continue;
            for (int i = 0; i < u.Count; i++)
            {
                int p = u.Owner[i];
                if (p < 0 || p >= Simulation.WildPlayer || u.Hp[i] <= 0 || u.Town[i] != 0) continue;
                if ((vault.KnownBy & (1 << p)) != 0 && vault.Guards != Dormant) continue;
                if (Math.Abs(u.Y[i] - (vault.Y + 1)) > FindHeight) continue;
                int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
                if (Math.Abs(x - vault.X) > FindReach || Math.Abs(z - vault.Z) > FindReach) continue;
                if (!VisionSystem.Covered(_sim.World, x, u.Y[i], z)) continue;
                Wake(vault);
                Learn(p, vault, told: false);
            }
        }
    }

    /// <summary>The player is told where the vault lies (a story mission's vault stage, see <see cref="CampaignSystem"/>).</summary>
    internal void Reveal(int player, AncientRuin vault) => Learn(player, vault, told: true);

    /// <summary>The player learns where the vault lies (once).</summary>
    private void Learn(int player, AncientRuin vault, bool told)
    {
        if ((vault.KnownBy & (1 << player)) != 0) return;
        vault.KnownBy |= 1 << player;
        _sim.Events.VaultFound(player, vault, told);
    }

    /// <summary>
    /// The writing in a searched ruin on the surface tells its finder of the nearest vault they do not know of yet (ties to
    /// the earlier vault).
    /// </summary>
    private void TellOfVault(int player, AncientRuin ruin)
    {
        AncientRuin? best = null;
        long bestD = long.MaxValue;
        foreach (var vault in _vaults)
        {
            if (Knows(player, vault) || vault.Searched) continue;
            long d = (long)(vault.X - ruin.X) * (vault.X - ruin.X) + (long)(vault.Z - ruin.Z) * (vault.Z - ruin.Z);
            if (d < bestD) (bestD, best) = (d, vault);
        }
        if (best != null) Learn(player, best, told: true);
    }

    // --- Searching ---------------------------------------------------------------------------------

    /// <summary>
    /// True if unit i can search a ruin: a player's unit (not a wild monster, nor a city-state's), not beaten and
    /// not running away.
    /// </summary>
    public bool CanSearch(int i)
    {
        var u = U;
        return i >= 0 && i < u.Count && u.Hp[i] > 0 && u.Owner[i] >= 0 && u.Owner[i] < Simulation.WildPlayer
            && !u.Subdued[i] && u.Rout[i] == 0 && u.Town[i] == 0 && u.Illusion[i] == 0; // an illusion searches and holds nothing
    }

    /// <summary>True if the player can send any of these units (indexes) to search the ruin (index) now.</summary>
    public bool CanUse(int player, int ruin, IEnumerable<int> units)
    {
        if (ruin < 0 || ruin >= _ruins.Count || _ruins[ruin].Searched || !Knows(player, _ruins[ruin]) || Guarded(_ruins[ruin])) return false;
        foreach (int i in units)
            if (i >= 0 && i < U.Count && U.Owner[i] == player && CanSearch(i)) return true;
        return false;
    }

    /// <summary>The player's units that can search walk into the ruin and search it.</summary>
    internal void Apply(SearchRuinCommand c)
    {
        if (c.Ruin < 0 || c.Ruin >= _ruins.Count || _ruins[c.Ruin].Searched) return;
        var ruin = _ruins[c.Ruin];
        if (!Knows(c.PlayerId, ruin) || Guarded(ruin)) return; // a vault nobody told them of, or its guardians (or a haunted ruin's dead) still about
        var u = U;
        foreach (int i in _sim.OwnedUnits(c))
        {
            if (!CanSearch(i)) continue;
            _searchers.RemoveAll(s => s.Id == u.Id[i]);
            if (!Spot(ruin, i, out int sx, out int sy, out int sz)) continue;
            u.ClearJob(i);
            u.ClearCombat(i);
            u.ClearFormation(i);
            _searchers.Add(new Searcher { Id = u.Id[i], Ruin = ruin.Index, Player = c.PlayerId, X = sx, Y = sy, Z = sz });
            if (!InReach(ruin, i)) _sim.SendUnit(i, sx, sz, sy);
            else u.Order[i] = UnitOrder.Idle;
        }
    }

    /// <summary>The player's units among the command's stop searching (they were given another order).</summary>
    internal void Release(UnitsCommand c)
    {
        if (_searchers.Count == 0) return;
        foreach (int i in _sim.OwnedUnits(c))
            _searchers.RemoveAll(s => s.Id == U.Id[i]);
    }

    /// <summary>
    /// Where unit i walks to search the ruin: the open column inside its walls, within a column of its middle,
    /// nearest the unit (so a group spreads over the floor a little).
    /// </summary>
    private bool Spot(AncientRuin ruin, int i, out int x, out int y, out int z)
    {
        var u = U;
        int ux = u.X[i].FloorToInt(), uz = u.Z[i].FloorToInt();
        long best = long.MaxValue;
        x = y = z = -1;
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
        {
            int cx = ruin.X + dx, cz = ruin.Z + dz;
            int cy = Walk.NearestStandLevel(_sim.World, cx, cz, ruin.Y + 1, ReachHeight);
            if (cy < 0) continue;
            long d = (long)(cx - ux) * (cx - ux) + (long)(cz - uz) * (cz - uz);
            if (d >= best) continue;
            best = d;
            (x, y, z) = (cx, cy, cz);
        }
        return best != long.MaxValue;
    }

    /// <summary>Unit i stands inside the ruin's walls.</summary>
    public bool InReach(AncientRuin ruin, int i)
    {
        var u = U;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        return Math.Abs(x - ruin.X) <= Reach && Math.Abs(z - ruin.Z) <= Reach && Math.Abs(u.Y[i] - (ruin.Y + 1)) <= ReachHeight;
    }

    /// <summary>
    /// After the dusk tree: searchers walk into their ruin and search it; one that has another order, is fighting,
    /// can no longer search, or stopped short of the ruin gives up. Each player's searchers inside a ruin (up to
    /// <see cref="MaxHands"/>) add their ticks of work; the first player to reach <see cref="SearchTicks"/> finds
    /// what it holds (in ruin order, then player order, if two get there on the same tick).
    /// </summary>
    public void Step()
    {
        LookForVaults();
        StepHaunts();
        if (_searchers.Count == 0) return;
        var u = U;
        Span<int> hands = stackalloc int[Simulation.WildPlayer + 1];
        for (int r = 0; r < _ruins.Count; r++)
        {
            hands.Clear();
            int first = -1;
            for (int k = 0; k < _searchers.Count; k++)
            {
                var s = _searchers[k];
                if (s.Ruin != r) continue;
                var ruin = _ruins[r];
                int i = u.IndexOf(s.Id);
                bool walking = i >= 0 && u.Order[i] == UnitOrder.Move && u.OrderX[i] == s.X && u.OrderZ[i] == s.Z;
                bool stays = i >= 0 && u.Owner[i] == s.Player && CanSearch(i) && !ruin.Searched && u.Target[i] == 0
                    && u.Job[i] == UnitJob.None && (walking || (u.Order[i] == UnitOrder.Idle && InReach(ruin, i)));
                if (!stays)
                {
                    _searchers.RemoveAt(k--);
                    continue;
                }
                if (walking || hands[s.Player] >= MaxHands || Guarded(ruin)) continue;
                hands[s.Player]++;
                if (++ruin.Work[s.Player] >= SearchTicks && first < 0) first = k;
            }
            if (first >= 0) Found(_ruins[r], _searchers[first]);
        }
    }

    /// <summary>Where (from the ruin's middle) the shades a haunted ruin's find gives (<see cref="RuinFindDef.Shades"/>) stand up.</summary>
    private static readonly (int X, int Z)[] SwornSpots = { (1, 1), (-1, 1), (1, -1), (-1, -1), (2, 0), (-2, 0), (0, 2), (0, -2), (2, 2), (-2, -2), (2, -2), (-2, 2) };

    /// <summary>The searcher's player finds what the ruin holds; every search of it is over.</summary>
    private void Found(AncientRuin ruin, Searcher s)
    {
        var u = U;
        int i = u.IndexOf(s.Id);
        int p = s.Player;
        ruin.SearchedBy = p;
        ruin.SearchedAt = _sim.Tick;
        ruin.Finder = s.Id;
        _searchers.RemoveAll(o => o.Ruin == ruin.Index);
        _sim.Economy.Discover(p, Rts.Sim.Content.Discovery.Ruin);
        if (!ruin.Deep) TellOfVault(p, ruin);
        else ruin.KnownBy |= 1 << p;
        if (ruin.Find is not { } find) return;
        if (find.Goods.Length > 0 && _sim.Economy.NearestStorage(p, ruin.X, ruin.Z) is { } store)
            foreach (var g in find.Goods) store.Stock[(int)g.Good] += g.Amount;
        if (find.Relic is { } relic)
        {
            if (!_sim.GiveRelic(i, relic)) _sim.Items.Drop(relic, u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt(), p);
        }
        // A haunted ruin's dead swear themselves to whoever laid them to rest, and stand up round the finder.
        if (find.Shades > 0 && _sim.Content.HauntGuards.Count > 0)
            for (int k = 0, n = 0; k < SwornSpots.Length && n < find.Shades; k++)
            {
                int sx = ruin.X + SwornSpots[k].X, sz = ruin.Z + SwornSpots[k].Z;
                int sy = Walk.NearestStandLevel(_sim.World, sx, sz, ruin.Y + 1, ReachHeight);
                if (sy < 0) continue;
                if (_sim.SpawnUnit(p, _sim.Content.HauntGuards[0].Id, sx, sz, sy) > 0) n++;
            }
        // Old maps of the deep ways: the finder learns where every vault lies.
        if (find.Vaults)
            foreach (var vault in _vaults) Learn(p, vault, told: true);
        _sim.Events.RuinSearched(p, ruin, s.Id);
    }
}
