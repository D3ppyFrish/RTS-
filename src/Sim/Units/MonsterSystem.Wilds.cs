using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>
/// The living wilds (see "Living wilds" in docs/rules.md): the monsters' lairs are not only camps waiting for soldiers.
/// <list type="bullet">
/// <item><b>Feuds</b>: a monster's <see cref="LairDef.Rivals"/> are the kinds it fights over the land. A pack at home goes
/// after a rival that comes within its guard radius (and a little more) as it would a player's unit, if it is at full
/// strength and has not fought one in the last <see cref="FeudRestSeconds"/>, and a monster
/// struck by a rival turns on it, even from a player's unit it was chasing.</item>
/// <item><b>Hunting and feeding</b>: wild game among the rivals is prey, hunted while the pack is below its fed size
/// (<see cref="FedSize"/>). Each rival or prey a pack kills feeds it: one more of its monster is born at the den, up to
/// that size, so a pack left alone in good hunting ground grows.</item>
/// <item><b>Taking dens</b>: a lair emptied by a rival kind's pack is the victors' now. Half of the pack that took it (at
/// least one) moves into the den, a lair of their own that roams, feeds and spreads as theirs do.</item>
/// <item><b>New tenants</b>: a cleared den left for <see cref="ResettleSeconds"/>, with no building of
/// anyone's within <see cref="SpreadBuildingGap"/> and nobody of theirs near, gets a new pack from the nearest lair
/// in reach of a monster that spreads through that biome. Use the den or build by it to keep the land calm.</item>
/// <item><b>Riled packs</b>: a pack struck by a player's unit chases for <see cref="RileSeconds"/> after the last blow, up to
/// <see cref="RileLeash"/> from home rather than its leash, and goes after whoever it sees out there before it goes
/// home. Strike one and run, and it can be led into a rival kind's den or a rival player's outpost.</item>
/// </list>
/// Nothing here raises an alert: all of it is seen on the map, as packs that fight, grow, walk off to new dens and give
/// chase.
/// </summary>
public sealed partial class MonsterSystem
{
    /// <summary>Seconds a pack struck by a player's unit stays riled after the last blow (see <see cref="Riled"/>).</summary>
    public const int RileSeconds = 15;
    /// <summary>How far from home (columns) a riled pack gives chase, instead of its leash.</summary>
    public const int RileLeash = 56;
    /// <summary>Columns beyond its guard radius a pack at home notices a rival kind (it smells them from further off).</summary>
    public const int FeudReach = 4;
    /// <summary>Seconds a pack that fought a feud out licks its wounds before it picks a fight with a rival kind again.</summary>
    public const int FeudRestSeconds = 120;
    /// <summary>Seconds a cleared den is left before a new pack may move into it (see <see cref="Resettle"/>).</summary>
    public const int ResettleSeconds = 300;
    /// <summary>The furthest (columns) a lair sends a pack to move into a cleared den.</summary>
    public const int ResettleRange = 96;
    /// <summary>A player's unit this near (columns) a cleared den keeps a new pack from moving in.</summary>
    public const int ResettleWatch = 16;
    /// <summary>Ticks between looks at the cleared dens for new tenants.</summary>
    private const int ResettleEvery = 10 * Simulation.TicksPerSecond;

    // Lairs whose packs killed a rival or prey this tick (by lair id, one entry a kill), fed at the next step: a birth
    // cannot happen inside the fighting that killed it.
    private readonly List<int> _fed = new();

    /// <summary>True if the lair's pack was struck by a player's unit in the last <see cref="RileSeconds"/>.</summary>
    public bool Riled(Lair lair) => lair.RiledUntil > _sim.Tick;

    /// <summary>The most a pack grows to by feeding on its rivals and prey: half as many again as it starts with.</summary>
    public static int FedSize(LairDef def) => def.Pack + (def.Pack + 1) / 2;

    /// <summary>True if monster kind <paramref name="a"/> names <paramref name="b"/> among its <see cref="LairDef.Rivals"/>.</summary>
    public static bool Names(UnitDef a, UnitDef b)
    {
        if (a.Lair is not { } l) return false;
        foreach (var r in l.Rivals)
            if (r == b) return true;
        return false;
    }

    /// <summary>
    /// True if wild units i and t are of kinds at feud (either names the other a rival): both wild, of no city-state,
    /// not beaten, not under the ground and not in disguise. Such a pair fight each other though both are the wild side's.
    /// </summary>
    public bool Feuds(int i, int t)
    {
        var u = U;
        if (i < 0 || t < 0 || i == t || !IsWild(i) || !IsWild(t)) return false;
        if (u.Town[i] != 0 || u.Town[t] != 0 || u.Subdued[i] || u.Subdued[t] || u.Delving[i] || u.Delving[t] || u.Guise[i] != 0 || u.Guise[t] != 0 || u.Posing[i] > 0 || u.Posing[t] > 0) return false;
        var a = Def(i);
        var b = Def(t);
        return a != b && (Names(a, b) || Names(b, a));
    }

    /// <summary>
    /// A lair can settle a den of another's (see <see cref="TakeOver"/> and <see cref="Resettle"/>): a plain pack spread
    /// across the map, with no totem, raids, pools, pass, cave, rampage, hours to keep or other ways of its own.
    /// </summary>
    public static bool Settles(UnitDef monster) =>
        !monster.IsGame && monster.Lair is { Biome: not null, Totem: null, Raid: null, Lurk: false, Pass: false, Cave: false, Perch: false, Rampage: null,
            Necro: null, Coven: null, Warlord: null, Barrow: null, Waylay: null, Sea: null, Kraken: null, Hunt: 0, Burrow: null, Guise: null, DuskTree: false, Vault: false } && monster.Dragon == null;

    /// <summary>
    /// Each tick, for a lair with a pack: one of it struck by a player's unit riles the pack; one struck by a rival kind
    /// turns on it, unless it is already fighting a rival.
    /// </summary>
    private void Rile(Lair lair)
    {
        var u = U;
        foreach (int id in lair.PackIds)
        {
            int i = u.IndexOf(id);
            if (u.HitBy[i] == 0 || u.Town[i] != 0) continue;
            int j = u.IndexOf(u.HitBy[i]);
            if (j < 0) continue;
            if (!IsWild(j)) lair.RiledUntil = _sim.Tick + RileSeconds * Simulation.TicksPerSecond;
            else if (u.Target[i] != u.Id[j] && Feuds(i, j))
            {
                int t = u.Target[i] != 0 ? u.IndexOf(u.Target[i]) : -1;
                if (t < 0 || !IsWild(t)) Attack(i, j);
            }
        }
    }

    /// <summary>
    /// The rival nearest where the lair's pack is at home (ties to the lowest id), within its guard radius and
    /// <see cref="FeudReach"/> more and <see cref="GuardHeight"/> levels: a wild unit of a kind the lair's monster names
    /// among its rivals, wild game only while the pack is below its <see cref="FedSize"/>, any other only while the pack
    /// is at full strength and not resting from its last feud (<see cref="FeudRestSeconds"/>). -1 for none.
    /// </summary>
    private int Rival(Lair lair)
    {
        var def = lair.Monster.Lair!;
        if (def.Rivals.Count == 0 || lair.PackIds.Count == 0) return -1;
        bool hungry = lair.PackIds.Count < FedSize(def);
        // Picking a fight takes a pack at full strength that is not licking its wounds; a hungry one still hunts.
        bool spoiling = lair.Feuding || (lair.PackIds.Count >= def.Pack && _sim.Tick >= lair.NextFeud);
        if (!spoiling && !hungry) return -1;
        var u = U;
        int g = def.Guard + FeudReach;
        Fix64 r2 = Fix64.FromInt(g) * Fix64.FromInt(g);
        int best = -1;
        Fix64 bestD = Fix64.MaxValue;
        int me = u.IndexOf(lair.PackIds[0]);
        var grid = Wild();
        var (x0, z0, x1, z1) = grid.Cells(lair.HomeX - g - 1, lair.HomeZ - g - 1, lair.HomeX + g + 1, lair.HomeZ + g + 1);
        for (int cz = z0; cz <= z1; cz++)
        for (int cx = x0; cx <= x1; cx++)
        for (int j = grid.First(cx, cz); j >= 0; j = grid.Next(j))
        {
            var dj = Def(j);
            if (!Names(lair.Monster, dj) || (dj.IsGame ? !hungry : !spoiling) || Math.Abs(u.Y[j] - lair.HomeY) > GuardHeight) continue;
            if (!Feuds(me, j) || Submerged(j)) continue;
            Fix64 d = Distance2(j, lair);
            if (d > r2) continue;
            if (d < bestD || (d == bestD && u.Id[j] < u.Id[best]))
            {
                best = j;
                bestD = d;
            }
        }
        return best;
    }

    /// <summary>The pack's feud is fought out: it picks no new one for <see cref="FeudRestSeconds"/>.</summary>
    private void EndFeud(Lair lair)
    {
        lair.Feuding = false;
        lair.NextFeud = _sim.Tick + FeudRestSeconds * Simulation.TicksPerSecond;
    }

    // The wild side's units by where they stand, built at most once a tick when a pack first looks for a rival (as
    // Players() is for intruders). Units born later in the tick are only missed until the next.
    private CoarseGrid? _wildGrid;
    private long _wildTick = -1;
    private Func<int, bool>? _isWild;

    private CoarseGrid Wild()
    {
        _wildGrid ??= new CoarseGrid(World.SizeX, World.SizeZ);
        if (_wildTick != _sim.Tick)
        {
            _isWild ??= j => IsWild(j) && U.Town[j] == 0 && !U.Subdued[j];
            _wildGrid.Build(U, _isWild);
            _wildTick = _sim.Tick;
        }
        return _wildGrid;
    }

    /// <summary>
    /// A wild unit <paramref name="killer"/> killed wild unit <paramref name="dead"/> (in this tick's fighting): the dead
    /// one's lair remembers who emptied it (for <see cref="TakeOver"/>), and a kill of a rival or prey feeds the killer's
    /// lair at the next step.
    /// </summary>
    private void KilledInTheWild(int dead, int killer)
    {
        var killerLair = LairOfUnit(U.Id[killer]);
        int deadId = U.Id[dead];
        foreach (var lair in _lairs)
            if (!lair.Cleared && lair.PackIds.Contains(deadId)) lair.LastBeatenByLair = killerLair?.Id ?? 0;
        if (killerLair == null || killerLair.Cleared) return;
        var a = Def(killer);
        var b = Def(dead);
        if (a != b && (Names(a, b) || Names(b, a))) _fed.Add(killerLair.Id);
    }

    /// <summary>The lair (not a herd) whose pack the unit is in, or null.</summary>
    private Lair? LairOfUnit(int id)
    {
        foreach (var lair in _lairs)
            if (lair.PackIds.Contains(id)) return lair;
        return null;
    }

    /// <summary>
    /// The kills of rivals and prey since the last step feed their packs: for each, one more of the lair's monster is
    /// born at its den while the pack is below its <see cref="FedSize"/> (a pack that grows on its own, see
    /// <see cref="LairDef.GrowTicks"/>, only counts the kill).
    /// </summary>
    private void Feed()
    {
        foreach (int id in _fed)
        {
            if (GetLair(id) is not { Cleared: false } lair) continue;
            lair.Kills++;
            var def = lair.Monster.Lair!;
            if (def.GrowTicks > 0 || lair.PackIds.Count >= FedSize(def)) continue;
            Birth(lair);
        }
        _fed.Clear();
    }

    /// <summary>One more of the lair's monster is born on the ground by its den (as <see cref="Grow"/> does). False if there is no room.</summary>
    private bool Birth(Lair lair)
    {
        for (int k = 0; k < PackSpots.Length; k++)
        {
            var (ox, oz) = PackSpots[(lair.PackIds.Count + k) % PackSpots.Length];
            int px = lair.X + ox, pz = lair.Z + oz;
            if (!World.InBounds(px, 0, pz)) continue;
            int py = Walk.GroundLevel(World, px, pz);
            if (py < 0 || Math.Abs(py - lair.Y) > GuardHeight) continue;
            int id = _sim.SpawnUnit(Simulation.WildPlayer, lair.Monster.Id, px, pz, py);
            if (id <= 0) continue;
            lair.PackIds.Add(id);
            return true;
        }
        return false;
    }

    /// <summary>
    /// The lair was emptied by the wild side itself: if the last of it fell to a pack of a kind that settles dens
    /// (<see cref="Settles"/>), half of that pack (at least one, and it keeps at least one) moves into the den, now a lair
    /// of theirs, and the old den is gone (used up by them).
    /// </summary>
    private void TakeOver(Lair lair)
    {
        if (lair.Used || lair.LastBeatenByLair == 0 || GetLair(lair.LastBeatenByLair) is not { Cleared: false } taker) return;
        if (!Settles(taker.Monster) || taker.PackIds.Count < 2 || lair.Monster.Lair!.Biome == null) return;
        var def = taker.Monster.Lair!;
        var moved = new Lair(_nextId++, taker.Monster, lair.X, lair.Y, lair.Z) { Parent = taker.Id };
        int move = taker.PackIds.Count / 2;
        for (int k = 0; k < move; k++)
        {
            int id = taker.PackIds[^1];
            taker.PackIds.RemoveAt(taker.PackIds.Count - 1);
            taker.TrackerIds.Remove(id);
            moved.PackIds.Add(id);
        }
        Settle(moved, def);
        lair.Used = true;
        lair.UsedBy = Simulation.WildPlayer;
        lair.TakenBy = moved.Id;
    }

    /// <summary>A new lair's pack sets up at its den: it grows, roams and spreads as its monster's do, and walks to the den.</summary>
    private void Settle(Lair lair, LairDef def)
    {
        if (def.GrowTicks > 0) lair.NextBirth = _sim.Tick + def.GrowTicks;
        if (def.Roam > 0) StartRoaming(lair);
        StartSpreading(lair);
        _founded.Add(lair);
        _sim.Issue(new MoveCommand(Simulation.WildPlayer, lair.PackIds.ToArray(), lair.X, lair.Z, lair.Y));
    }

    /// <summary>
    /// Every <see cref="ResettleEvery"/> ticks: a den cleared (by a player or by the wild) at least <see cref="ResettleSeconds"/> ago and has not
    /// used, with no building within <see cref="SpreadBuildingGap"/>, no start within <see cref="WildStartGap"/> and no
    /// player's unit within <see cref="ResettleWatch"/>, gets a new tenant: the nearest lair (ties to the lowest id) within
    /// <see cref="ResettleRange"/> of a monster that spreads (<see cref="LairDef.SpreadTicks"/>) through the den's biome and
    /// settles dens, at full strength, not fighting, and with fewer than its <see cref="SpreadCap"/> standing, has a pack
    /// born at its den as when it spreads, which walks to the cleared den and makes it its own.
    /// </summary>
    private void Resettle()
    {
        long tick = _sim.Tick;
        long wait = (long)ResettleSeconds * Simulation.TicksPerSecond;
        var u = U;
        foreach (var den in _lairs)
        {
            if (!den.Cleared || den.Used || den.PackIds.Count > 0 || tick - den.ClearedAt < wait) continue;
            var ddef = den.Monster.Lair!;
            if (ddef.Biome == null || ddef.DuskTree || ddef.Vault) continue;
            if (!Unwatched(den)) continue;
            var biome = _sim.Map.BiomeAt(den.X, den.Z);
            Lair? best = null;
            int bestD = int.MaxValue;
            foreach (var c in _lairs)
            {
                var cdef = c.Monster.Lair!;
                if (c.Cleared || cdef.SpreadTicks == 0 || cdef.Biome != biome || !Settles(c.Monster) || c.PackIds.Count < cdef.Pack) continue;
                int d = IntMath.Distance(c.X, c.Z, den.X, den.Z);
                if (d > ResettleRange || d >= bestD) continue;
                bool fighting = false;
                foreach (int id in c.PackIds)
                    if (u.Target[u.IndexOf(id)] != 0) { fighting = true; break; }
                if (fighting || Standing(c.Monster) >= SpreadCap(c.Monster)) continue;
                best = c;
                bestD = d;
            }
            if (best == null) continue;
            if (Found(best, den.X, den.Y, den.Z) is not { } tenant) continue;
            den.Used = true;
            den.UsedBy = Simulation.WildPlayer;
            den.TakenBy = tenant.Id;
        }
    }

    /// <summary>True if nobody holds the ground round the den: no building near, no start near, and no player's unit near.</summary>
    private bool Unwatched(Lair den)
    {
        foreach (var s in _sim.Map.Starts)
            if (IntMath.Distance(den.X, den.Z, s.X, s.Z) < WildStartGap) return false;
        foreach (var b in _sim.Buildings.All)
            if (b.ColumnDistance(den.X, den.Z) < SpreadBuildingGap) return false;
        var u = U;
        var grid = Players();
        int r = ResettleWatch;
        Fix64 r2 = Fix64.FromInt(r * r);
        var (x0, z0, x1, z1) = grid.Cells(den.X - r - 1, den.Z - r - 1, den.X + r + 1, den.Z + r + 1);
        for (int cz = z0; cz <= z1; cz++)
        for (int cx = x0; cx <= x1; cx++)
        for (int j = grid.First(cx, cz); j >= 0; j = grid.Next(j))
            if (DenDistance2(j, den) <= r2) return false;
        return true;
    }

    /// <summary>The lair (not a herd) whose pack wild unit i is in, or null.</summary>
    public Lair? PackOf(int i) => i >= 0 && IsWild(i) ? LairOfUnit(U.Id[i]) : null;

    /// <summary>The lair that took over or moved into this den (see <see cref="Lair.TakenBy"/>), or null.</summary>
    public Lair? Tenant(Lair den) => den.TakenBy != 0 ? GetLair(den.TakenBy) : null;
}
