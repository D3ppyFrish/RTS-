using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Units;

namespace Rts.Sim.World;

/// <summary>One omen that came (see <see cref="OmenSystem.Past"/>).</summary>
public sealed class Omen
{
    /// <summary>Position in <see cref="OmenSystem.Past"/>.</summary>
    public int Index { get; init; }
    public required OmenDef Def { get; init; }
    /// <summary>The tick it came.</summary>
    public long Tick { get; init; }
    /// <summary>
    /// Where it is: where a star falls, where a fleeing pack makes its den, where folk fleeing make camp; -1 for an
    /// eclipse, which is everywhere.
    /// </summary>
    public int X { get; init; } = -1;
    public int Y { get; init; } = -1;
    public int Z { get; init; } = -1;
    /// <summary>How strong it came: a star's crystal blocks, a fleeing pack's beasts, a camp's workers, an eclipse's seconds.</summary>
    public int Strength { get; init; }
    /// <summary>A star: the tick it lands (it is seen falling until then); -1 for any other omen.</summary>
    public long LandsAt { get; init; } = -1;
    /// <summary>A star: true once it has landed.</summary>
    public bool Landed { get; internal set; }
    /// <summary>A flight: the new lair's id; a band: the band's index in <see cref="BandSystem.Bands"/>; otherwise -1.</summary>
    public int Subject { get; init; } = -1;
}

/// <summary>
/// The omens of the waking, the design doc's "world events that escalate as the dark power wakes": with the Awakening
/// on (<see cref="Simulation.Awakening"/>), from <see cref="FirstOmenTicks"/> into the match until the dark power's
/// warning, an omen comes every <see cref="OmenGapTicks"/> or so (up to <see cref="JitterTicks"/> later, by the map's
/// seed), told to every player with a line of the land's story. They fill the long middle of the match before the
/// dark power wakes, and each comes stronger than the one before (<see cref="OmenDef.Grow"/> for each omen before it).
///
/// <para>The omens are data (<c>data/omens.json</c>, <see cref="OmenDef"/>), dealt in an order shuffled by the map's
/// seed and round again once each has come; one that cannot come now (an eclipse with day and night off or not by day,
/// no ground for it) gives way to the next. What each kind does:</para>
/// <list type="bullet">
/// <item><b>A falling star</b> (<see cref="OmenKind.Star"/>) is seen falling for <see cref="StarFallTicks"/> onto open
/// ground away from the starts and buildings, then blasts a crater (<see cref="OmenDef.Radius"/>, deepest in the
/// middle), hurting everyone in it (<see cref="OmenDef.Damage"/>, by no one), and leaves crystal in its floor, nearest
/// the middle first.</item>
/// <item><b>Beasts flee the heart</b> (<see cref="OmenKind.Flight"/>): a pack of the next monster in
/// <see cref="OmenDef.Beasts"/> bursts up out of the Heartscar and runs out to a new den of its own in open country
/// (<see cref="MonsterSystem.Flee"/>), a lair to clear like any other.</item>
/// <item><b>Folk fleeing the heart</b> (<see cref="OmenKind.Refugees"/>) make camp in the open country as a new lost
/// band (<see cref="OmenDef.Band"/>, <see cref="BandSystem.PlaceOmen"/>) that anyone can talk round.</item>
/// <item><b>An eclipse</b> (<see cref="OmenKind.Eclipse"/>): by day, the sun goes dark for a while and every rule counts
/// it as night (<see cref="Conditions.Eclipse"/>).</item>
/// </list>
/// All numbers are first guesses for playtesting.
/// </summary>
public sealed class OmenSystem
{
    private const int Tps = Simulation.TicksPerSecond;
    /// <summary>Ticks into the match that the first omen comes, at the earliest: 12 minutes.</summary>
    public const long FirstOmenTicks = 12L * 60 * Tps;
    /// <summary>Ticks from one omen to the next, at the least: 7 minutes.</summary>
    public const long OmenGapTicks = 7L * 60 * Tps;
    /// <summary>Ticks an omen may come later than that, by the map's seed: up to 2 minutes.</summary>
    public const long JitterTicks = 2L * 60 * Tps;
    /// <summary>Ticks a star is seen falling before it lands: 3 seconds.</summary>
    public const int StarFallTicks = 3 * Tps;
    /// <summary>Nearest a star, a fleeing pack's den or a fleeing band's camp comes to a start (columns).</summary>
    public const int StartGap = 64;
    /// <summary>Nearest a star or a fleeing band's camp comes to anyone's building (columns).</summary>
    public const int BuildingGap = 24;
    /// <summary>Nearest a fleeing pack makes its den to the heart (columns), so it runs out into the land.</summary>
    public const int FleeFromHeart = 64;
    /// <summary>Columns round where a star lands with no tree standing (so none is left hanging over the crater).</summary>
    public const int StarClear = 3;
    /// <summary>Spots tried for an omen's place before it gives way to the next omen.</summary>
    private const int Tries = 400;

    private readonly Simulation _sim;
    private readonly List<Omen> _past = new();
    private readonly List<OmenDef> _order = new();
    private int _next;

    public OmenSystem(Simulation sim)
    {
        _sim = sim;
        _order.AddRange(sim.Content.Omens);
        var rng = new DeterministicRandom(sim.Seed ^ 0x0E3E5A7B1C9D2F41UL);
        for (int k = _order.Count - 1; k > 0; k--)
        {
            int j = rng.Range(0, k + 1);
            (_order[k], _order[j]) = (_order[j], _order[k]);
        }
        NextAt = FirstOmenTicks + Jitter(0);
    }

    /// <summary>The omens that came, in order.</summary>
    public IReadOnlyList<Omen> Past => _past;

    /// <summary>The tick the next omen comes, if the dark power has not begun to wake by then.</summary>
    public long NextAt { get; private set; }

    /// <summary>The omens in the order they are dealt (shuffled by the map's seed).</summary>
    public IReadOnlyList<OmenDef> Order => _order;

    /// <summary>True while omens still come: the Awakening is on and the dark power has not yet stirred (its warning).</summary>
    public bool Coming
    {
        get
        {
            if (!_sim.Awakening || _sim.Match.Over) return false;
            var dp = _sim.DarkPower;
            return dp.Stage == 0 && _sim.Tick < dp.NextStageAt - AwakeningSystem.WarnTicks;
        }
    }

    private long Jitter(int n) => (long)(DeterministicRandom.Hash(n, 0x0E, _sim.Seed ^ 0x7A11E5UL) % (ulong)(JitterTicks + 1));

    public ulong ComputeHash()
    {
        ulong h = 0xC0FFEE0E3E5A7B1CUL;
        void Mix(long v) { h = (h ^ (ulong)v) * 0x100000001B3UL; }
        Mix(NextAt); Mix(_next); Mix(_past.Count);
        foreach (var o in _past)
        {
            Mix(o.Def.Index); Mix(o.Tick); Mix(o.X); Mix(o.Y); Mix(o.Z); Mix(o.Strength); Mix(o.LandsAt); Mix(o.Landed ? 1 : 0); Mix(o.Subject);
        }
        return h;
    }

    /// <summary>After the dark power, before the fighting: falling stars land, and the next omen comes on time.</summary>
    internal void Step()
    {
        long t = _sim.Tick;
        foreach (var o in _past)
            if (o.LandsAt >= 0 && !o.Landed && t >= o.LandsAt) Land(o);
        if (!Coming || t < NextAt || _order.Count == 0) return;
        for (int k = 0; k < _order.Count; k++)
        {
            var def = _order[_next];
            _next = (_next + 1) % _order.Count;
            if (Call(def) != null) break;
        }
        NextAt = t + OmenGapTicks + Jitter(_past.Count);
    }

    /// <summary>
    /// The omen comes now, whatever the clock (the clock calls it; so do test mode and screenshots). Null if it cannot
    /// come now: an eclipse with day and night off or not by day, or no ground for it.
    /// </summary>
    public Omen? Call(OmenDef def)
    {
        int n = _past.Count;
        int grow = def.Grow * n;
        Omen? omen = def.Kind switch
        {
            OmenKind.Star => Star(def, grow),
            OmenKind.Flight => Flight(def, grow),
            OmenKind.Refugees => Refugees(def),
            _ => Eclipse(def),
        };
        if (omen == null) return null;
        _past.Add(omen);
        foreach (int p in Players()) _sim.Events.OmenCame(p, omen);
        return omen;
    }

    /// <summary>The omen with the id, or null.</summary>
    public OmenDef? Find(string id)
    {
        foreach (var d in _sim.Content.Omens)
            if (d.Id == id) return d;
        return null;
    }

    // --- A falling star ----------------------------------------------------------------------------

    private Omen? Star(OmenDef def, int grow)
    {
        var (found, x, y, z) = Place(0x57A2UL, StarFits);
        if (!found) return null;
        return new Omen
        {
            Index = _past.Count, Def = def, Tick = _sim.Tick, X = x, Y = y, Z = z, Strength = def.Crystal + grow,
            LandsAt = _sim.Tick + StarFallTicks,
        };
    }

    private bool StarFits(int x, int z)
    {
        var w = _sim.World;
        int r = StarClear + 4, edge = Math.Min(24, Math.Min(w.SizeX, w.SizeZ) / 8);
        if (x < edge || z < edge || x >= w.SizeX - edge || z >= w.SizeZ - edge) return false;
        if (!Away(x, z, StartGap, BuildingGap)) return false;
        var dp = _sim.DarkPower;
        if (IntMath.Distance(x, z, dp.HeartX, dp.HeartZ) <= AwakeningSystem.HeartReach + 8) return false;
        int g = Walk.GroundLevel(w, x, z);
        if (g < 2 || w.Get(x, g - 1, z) is BlockType.Water or BlockType.Lava or BlockType.Ice) return false;
        foreach (var town in _sim.Cities.Towns)
            if (town.ColumnDistance(x, z) < BuildingGap) return false;
        for (int dz = -r; dz <= r; dz++)
        for (int dx = -r; dx <= r; dx++)
        {
            int cx = x + dx, cz = z + dz;
            int top = w.SurfaceHeight(cx, cz);
            if (top < 0) return false;
            var b = w.Get(cx, top, cz);
            if (BlockInfo.IsLeaves(b) || BlockInfo.IsTrunk(b) || BlockInfo.IsDuskTree(b)) return false;
            if (Math.Abs(dx) <= 3 && Math.Abs(dz) <= 3 && w.Get(cx, top, cz) is BlockType.Water or BlockType.Lava) return false;
        }
        return true;
    }

    /// <summary>
    /// The star lands: a crater of its radius, a block deep at its edge and deeper toward the middle; everyone within it
    /// hurt; crystal in its floor, the columns nearest the middle first (a second layer under the first if there is more
    /// crystal than floor).
    /// </summary>
    private void Land(Omen o)
    {
        o.Landed = true;
        var w = _sim.World;
        int r = o.Def.Radius;
        var floor = new List<(int D, int X, int Y, int Z)>();
        for (int dz = -r; dz <= r; dz++)
        for (int dx = -r; dx <= r; dx++)
        {
            int x = o.X + dx, z = o.Z + dz;
            int d = IntMath.Distance(x, z, o.X, o.Z);
            if (d > r || !w.InBounds(x, 0, z)) continue;
            int g = Walk.GroundLevel(w, x, z);
            if (g < 2) continue;
            int depth = 1 + (r - d) / 2 + (d == 0 ? 1 : 0);
            int bottom = Math.Max(1, g - depth);
            for (int y = g + 2; y >= bottom; y--)
            {
                if (!w.InBounds(x, y, z) || _sim.Buildings.At(x, y, z) != null) continue;
                var b = w.Get(x, y, z);
                if (b != BlockType.Air && b != BlockType.Bedrock) w.Set(x, y, z, BlockType.Air);
            }
            floor.Add((d, x, bottom - 1, z));
        }
        floor.Sort((a, b) => a.D != b.D ? a.D.CompareTo(b.D) : a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z));
        int left = o.Strength;
        for (int layer = 0; layer < 3 && left > 0 && floor.Count > 0; layer++)
            foreach (var (_, x, y, z) in floor)
            {
                if (left == 0) break;
                int fy = y - layer;
                if (fy < 1 || w.Get(x, fy, z) is BlockType.Air or BlockType.Bedrock) continue;
                w.Set(x, fy, z, BlockType.Crystal);
                left--;
            }
        // Everyone in the crater is hurt (by no one).
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || u.Aboard[i] != 0) continue;
            int ux = u.X[i].FloorToInt(), uz = u.Z[i].FloorToInt();
            if (IntMath.Distance(ux, uz, o.X, o.Z) > r + 1 || Math.Abs(u.Y[i] - o.Y) > r + 2) continue;
            _sim.Combat.Crush(i, o.Def.Damage);
        }
    }

    // --- Beasts flee the heart ---------------------------------------------------------------------

    private Omen? Flight(OmenDef def, int grow)
    {
        if (def.Beasts.Length == 0) return null;
        int flights = 0;
        foreach (var o in _past)
            if (o.Def.Kind == OmenKind.Flight) flights++;
        var monster = def.Beasts[flights % def.Beasts.Length];
        int pack = monster.Lair!.Pack + grow;
        var dp = _sim.DarkPower;
        int far = Math.Min(FleeFromHeart, Math.Min(_sim.World.SizeX, _sim.World.SizeZ) / 4);
        var (found, x, y, z) = Place(0xF1EEUL + (ulong)flights,
            (cx, cz) => IntMath.Distance(cx, cz, dp.HeartX, dp.HeartZ) >= far && _sim.Monsters.FleeDenFits(cx, cz, StartGap));
        if (!found) return null;
        var rise = dp.Spots(pack * 2);
        var lair = _sim.Monsters.Flee(monster, pack, rise, x, y, z);
        if (lair == null) return null;
        return new Omen { Index = _past.Count, Def = def, Tick = _sim.Tick, X = x, Y = y, Z = z, Strength = lair.Pack.Count, Subject = lair.Id };
    }

    // --- Folk fleeing the heart --------------------------------------------------------------------

    private Omen? Refugees(OmenDef def)
    {
        if (def.Band == null) return null;
        var band = _sim.Bands.PlaceOmen(def.Band, StartGap, BuildingGap, 0xBA4DUL + (ulong)_past.Count * 0x9E3779B1UL);
        if (band == null) return null;
        return new Omen { Index = _past.Count, Def = def, Tick = _sim.Tick, X = band.X, Y = band.Y, Z = band.Z, Strength = def.Band.Workers, Subject = band.Index };
    }

    // --- An eclipse --------------------------------------------------------------------------------

    private Omen? Eclipse(OmenDef def)
    {
        var c = _sim.Conditions;
        if (!_sim.DayNight || c.Eclipsed || Conditions.PartAt(c.Minute) != DayPart.Day) return null;
        c.Eclipse(def.Ticks);
        return new Omen { Index = _past.Count, Def = def, Tick = _sim.Tick, Strength = def.Ticks / Tps };
    }

    // --- Helpers -----------------------------------------------------------------------------------

    /// <summary>A column that fits, tried at spots drawn from the map's seed, the salt and the omens so far; its ground level.</summary>
    private (bool Found, int X, int Y, int Z) Place(ulong salt, Func<int, int, bool> fits)
    {
        var w = _sim.World;
        var rng = new DeterministicRandom(_sim.Seed ^ salt ^ (ulong)(_past.Count + 1) * 0xD1B54A32D192ED03UL);
        for (int t = 0; t < Tries; t++)
        {
            int x = rng.Range(0, w.SizeX), z = rng.Range(0, w.SizeZ);
            if (!fits(x, z)) continue;
            int y = Walk.GroundLevel(w, x, z);
            if (y < 0) continue;
            return (true, x, y, z);
        }
        return (false, -1, -1, -1);
    }

    /// <summary>True if (x, z) is <paramref name="startGap"/> from every start and <paramref name="buildingGap"/> from every building.</summary>
    private bool Away(int x, int z, int startGap, int buildingGap)
    {
        foreach (var s in _sim.Map.Starts)
            if (IntMath.Distance(x, z, s.X, s.Z) < startGap) return false;
        foreach (var b in _sim.Buildings.All)
            if (b.ColumnDistance(x, z) < buildingGap) return false;
        return true;
    }

    /// <summary>The players told of omens: those still in the match (with no match, everyone with a town hall).</summary>
    private List<int> Players()
    {
        var list = new List<int>();
        var match = _sim.Match;
        for (int p = 0; p < Simulation.WildPlayer; p++)
            if (match.Players.Count > 0 ? match.InPlay(p) : _sim.Economy.TownHall(p) != null) list.Add(p);
        return list;
    }
}
