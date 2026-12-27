using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Units;

namespace Rts.Sim.World;

/// <summary>One of a haunted ruin's wardfires (see <see cref="RuinSystem"/>, "Haunted ruins"): a stone brazier outside its walls.</summary>
public sealed class Wardfire
{
    /// <summary>The column it stands in, and the level a unit stands on beside it.</summary>
    public int X { get; init; }
    public int Y { get; init; }
    public int Z { get; init; }
    /// <summary>True once it burns; it is never put out.</summary>
    public bool Lit { get; internal set; }
    /// <summary>The player who lit it, or -1.</summary>
    public int LitBy { get; internal set; } = -1;
    /// <summary>The player whose units are kindling it now, or last did; -1 for none yet.</summary>
    public int KindledBy { get; internal set; } = -1;
    /// <summary>Ticks of kindling <see cref="KindledBy"/>'s units have done, of <see cref="RuinSystem.KindleTicks"/>.</summary>
    public int Kindling { get; internal set; }
}

/// <summary>
/// Haunted ruins: a few of the map's old ruins on the surface (<see cref="HauntsPer512"/> for each 512 by 512 blocks, the
/// fairest between the starts first) are haunted by the restless dead of the people who built them, and hold richer and
/// stranger finds than the rest (<see cref="RuinFindDef.Haunted"/>).
/// <list type="bullet">
/// <item>Three <b>wardfires</b> (<see cref="Wardfire"/>), cold stone braziers, stand round each one outside its walls.</item>
/// <item>The <b>shades</b> (the first of <see cref="ContentDb.HauntGuards"/>) sleep in the stones until a player's unit first
/// comes within <see cref="WakeReach"/> columns, and then rise (as a vault's sentinels wake). Beaten, a shade rises again
/// from the ruin's floor (the lair's <see cref="LairDef.GrowTicks"/>) for as long as any wardfire is dark.</item>
/// <item>A shade has no body to cut: weapons deal it only <see cref="UnitDef.Incorporeal"/> percent, unless it stands in the
/// glow of a lit wardfire (<see cref="WardLight"/> columns) or in other light at night; a caster's blows land whole.</item>
/// <item>A player's unit (any that can search) standing beside a dark wardfire with no other order, even while it fights there, kindles it; after
/// <see cref="KindleTicks"/> of kindling by one player's units it is lit for good. When every wardfire burns the ruin's dead
/// are laid to rest: no more rise, and once the last is beaten the lair is cleared and the ruin can be searched.</item>
/// </list>
/// All numbers are first guesses for playtesting.
/// </summary>
public sealed partial class RuinSystem
{
    /// <summary>Haunted ruins for each 512 by 512 blocks of map (2 on the default map); at most a third of the map's ruins.</summary>
    public const int HauntsPer512 = 1;
    /// <summary>A map narrower than this either way (test and scripted maps) has no haunted ruins, as it has no shadowed wilds.</summary>
    public const int MinHauntMap = 384;
    /// <summary>Least columns from a haunted ruin to any start.</summary>
    public const int HauntStartGap = 90;
    /// <summary>Columns (across) and levels within which a player's unit wakes a haunted ruin's dead.</summary>
    public const int WakeReach = 14, WakeHeight = 6;
    /// <summary>Columns from the ruin's middle to its wardfires.</summary>
    public const int WardfireOut = RegionGenerator.RuinHalf + 3;
    /// <summary>Columns (across, either way) and levels from a wardfire within which a unit kindles it.</summary>
    public const int KindleReach = 1, KindleHeight = 2;
    /// <summary>Ticks of kindling to light a wardfire: 5 seconds.</summary>
    public const int KindleTicks = 5 * Simulation.TicksPerSecond;
    /// <summary>The wardfires are kindled every this many ticks (each look adds this many ticks).</summary>
    public const int KindleEvery = 5;
    /// <summary>Columns round a lit wardfire in which a shade stands bared to blows.</summary>
    public const int WardLight = 6;

    private readonly List<AncientRuin> _haunts = new();

    /// <summary>The haunted ruins, in the map's order (some of <see cref="Sites"/>).</summary>
    public IReadOnlyList<AncientRuin> Haunts => _haunts;

    /// <summary>The haunted ruin whose dead the lair (id) is, or null.</summary>
    public AncientRuin? HauntOf(int lair)
    {
        if (lair == 0) return null;
        foreach (var h in _haunts)
            if (h.Guards == lair) return h;
        return null;
    }

    /// <summary>The wardfires of the haunted ruin still dark (0 for a ruin not haunted).</summary>
    public static int DarkFires(AncientRuin ruin)
    {
        int n = 0;
        foreach (var f in ruin.Wardfires)
            if (!f.Lit) n++;
        return n;
    }

    /// <summary>
    /// True if a shade at column (x, z) is bared to blows: within <see cref="WardLight"/> columns of a lit wardfire, or on
    /// ground lit by a lantern, a fire or lava now (see <see cref="Lights"/>).
    /// </summary>
    public bool Bared(int x, int z)
    {
        foreach (var h in _haunts)
        {
            if (Math.Abs(x - h.X) > WardfireOut + WardLight || Math.Abs(z - h.Z) > WardfireOut + WardLight) continue;
            foreach (var f in h.Wardfires)
                if (f.Lit && (x - f.X) * (x - f.X) + (z - f.Z) * (z - f.Z) <= WardLight * WardLight) return true;
        }
        return _sim.Conditions.Lights.Lit(x, z);
    }

    /// <summary>
    /// Match setup, before the finds are dealt: the haunted ruins, the fairest of the ruins at least
    /// <see cref="HauntStartGap"/> from every start (as near the furthest start as the nearest; ties to the earlier ruin),
    /// each with its three wardfires. None if the data has no haunted find or no monster that haunts.
    /// </summary>
    private void PlaceHaunts(List<AncientRuin> ruins)
    {
        _haunts.Clear();
        var w = _sim.World;
        if (_sim.Content.HauntGuards.Count == 0 || !System.Linq.Enumerable.Any(_sim.Content.RuinFinds, f => f.Haunted) || ruins.Count < 3) return;
        if (w.SizeX < MinHauntMap || w.SizeZ < MinHauntMap) return;
        int want = Math.Min(ruins.Count / 3, Math.Max(1, (int)((long)HauntsPer512 * w.SizeX * w.SizeZ / (512 * 512))));
        var starts = _sim.Map.Starts;
        var ranked = new List<(int Score, int K)>();
        for (int k = 0; k < ruins.Count; k++)
        {
            var r = ruins[k];
            int near = int.MaxValue, far = 0;
            foreach (var s in starts)
            {
                int d = IntMath.Distance(s.X, s.Z, r.X, r.Z);
                near = Math.Min(near, d);
                far = Math.Max(far, d);
            }
            if (starts.Count > 0 && near < HauntStartGap) continue;
            ranked.Add((starts.Count > 1 ? far - near : 0, k));
        }
        ranked.Sort((a, b) => a.Score != b.Score ? a.Score.CompareTo(b.Score) : a.K.CompareTo(b.K));
        var picked = new List<int>();
        foreach (var (_, k) in ranked)
        {
            if (picked.Count == want) break;
            var fires = FireSpots(ruins[k]);
            if (fires.Count < 3) continue;
            ruins[k].Wardfires = fires.ToArray();
            ruins[k].Guards = Dormant;
            picked.Add(k);
        }
        picked.Sort();
        foreach (int k in picked) _haunts.Add(ruins[k]);
    }

    /// <summary>
    /// Haunts a ruin on the surface by hand (tests and scripted runs, after <see cref="Place"/>): its wardfires are set round
    /// it, its dead sleep in it, and it holds the haunted find <paramref name="find"/> (an id; by default the first of them).
    /// False if it is haunted already, searched, a vault, or there is no room round it for three wardfires.
    /// </summary>
    public bool Haunt(AncientRuin ruin, string? find = null)
    {
        if (ruin.Haunted || ruin.Deep || ruin.Searched || _sim.Content.HauntGuards.Count == 0) return false;
        RuinFindDef? def = null;
        foreach (var f in _sim.Content.RuinFinds)
            if (f.Haunted && (find == null || f.Id == find)) { def = f; break; }
        if (def == null) return false;
        var fires = FireSpots(ruin);
        if (fires.Count < 3) return false;
        ruin.Wardfires = fires.ToArray();
        ruin.Guards = Dormant;
        ruin.Find = def;
        int at = 0;
        while (at < _haunts.Count && _haunts[at].Index < ruin.Index) at++;
        _haunts.Insert(at, ruin);
        return true;
    }

    /// <summary>
    /// Where a haunted ruin's wardfires stand: one in front of each of three of its sides (north, then south-east and
    /// south-west), <see cref="WardfireOut"/> from its middle, on the open column nearest that place within two columns
    /// where a unit can stand at about the ruin's floor.
    /// </summary>
    private List<Wardfire> FireSpots(AncientRuin ruin)
    {
        var fires = new List<Wardfire>();
        int o = WardfireOut;
        foreach (var (dx, dz) in new[] { (0, -o), (o, o - 2), (-o, o - 2) })
        {
            int bx = ruin.X + dx, bz = ruin.Z + dz;
            Wardfire? best = null;
            long bestD = long.MaxValue;
            for (int rz = -2; rz <= 2; rz++)
            for (int rx = -2; rx <= 2; rx++)
            {
                int x = bx + rx, z = bz + rz;
                if (!_sim.World.InBounds(x, 0, z)) continue;
                if (Math.Abs(x - ruin.X) <= RegionGenerator.RuinHalf && Math.Abs(z - ruin.Z) <= RegionGenerator.RuinHalf) continue;
                int y = Walk.NearestStandLevel(_sim.World, x, z, ruin.Y + 1, 3);
                if (y < 0) continue;
                long d = (long)rx * rx + (long)rz * rz;
                if (d >= bestD) continue;
                (bestD, best) = (d, new Wardfire { X = x, Y = y, Z = z });
            }
            if (best != null) fires.Add(best);
        }
        return fires;
    }

    /// <summary>A haunted ruin's dead rise: their lair is placed on its floor (none if there is no room).</summary>
    public void WakeHaunt(AncientRuin ruin, int player = -1)
    {
        if (ruin.Guards != Dormant || ruin.Wardfires.Length == 0) return;
        var lair = _sim.Monsters.Place(_sim.Content.HauntGuards[0], ruin.X, ruin.Z, near: ruin.Y + 1);
        ruin.Guards = lair?.Id ?? 0;
        if (lair != null && DarkFires(ruin) == 0) lair.Consecrated = true;
        if (lair != null && player >= 0) _sim.Events.HauntWoken(player, ruin);
    }

    /// <summary>
    /// Every <see cref="FindEvery"/> ticks: a player's unit on the land within <see cref="WakeReach"/> columns of a haunted
    /// ruin whose dead still sleep wakes them (in ruin order, then unit order). Every <see cref="KindleEvery"/> ticks the dark
    /// wardfires are kindled (see <see cref="Kindle"/>).
    /// </summary>
    private void StepHaunts()
    {
        if (_haunts.Count == 0) return;
        var u = U;
        if (_sim.Tick % FindEvery == 0)
            foreach (var ruin in _haunts)
            {
                if (ruin.Guards != Dormant) continue;
                for (int i = 0; i < u.Count; i++)
                {
                    int p = u.Owner[i];
                    if (p < 0 || p >= Simulation.WildPlayer || u.Hp[i] <= 0 || u.Town[i] != 0 || u.Aboard[i] != 0) continue;
                    if (Math.Abs(u.Y[i] - (ruin.Y + 1)) > WakeHeight) continue;
                    if (Math.Abs(u.X[i].FloorToInt() - ruin.X) > WakeReach || Math.Abs(u.Z[i].FloorToInt() - ruin.Z) > WakeReach) continue;
                    WakeHaunt(ruin, p);
                    break;
                }
            }
        if (_sim.Tick % KindleEvery == 0)
            foreach (var ruin in _haunts)
                if (!ruin.Laid && !ruin.Searched) Kindle(ruin);
    }

    /// <summary>
    /// True if unit i stands kindling a dark wardfire of a haunted ruin whose dead still walk (see <see cref="Kindles"/>): it
    /// holds its ground there (<see cref="Units.CombatSystem.Holding"/>), fighting the dead that come to it without chasing
    /// them off, so the fire it was sent to gets lit.
    /// </summary>
    public bool AtDarkFire(int i)
    {
        if (_haunts.Count == 0) return false;
        foreach (var ruin in _haunts)
        {
            if (ruin.Laid || ruin.Searched) continue;
            foreach (var f in ruin.Wardfires)
                if (!f.Lit && Kindles(i, f)) return true;
        }
        return false;
    }

    /// <summary>True if unit i is kindling a wardfire: one that can search, standing beside it (fighting there or not) and given no other order or job.</summary>
    private bool Kindles(int i, Wardfire f)
    {
        var u = U;
        // A unit fighting by the fire still kindles it (holding the fire against the dead is the point); one that walks off after
        // a foe leaves the fire's reach and stops.
        if (!CanSearch(i) || u.TargetBuilding[i] != 0 || u.Job[i] != UnitJob.None) return false;
        if (u.Order[i] != UnitOrder.Idle && !(u.Order[i] == UnitOrder.Move && u.OrderX[i] == f.X && u.OrderZ[i] == f.Z)) return false;
        return Math.Abs(u.X[i].FloorToInt() - f.X) <= KindleReach && Math.Abs(u.Z[i].FloorToInt() - f.Z) <= KindleReach
            && Math.Abs(u.Y[i] - f.Y) <= KindleHeight;
    }

    /// <summary>
    /// The dark wardfires of the ruin: each with units of one or more players kindling it (see <see cref="Kindles"/>) gets
    /// <see cref="KindleEvery"/> ticks of kindling from the player kindling it already if they still are, else from the lowest
    /// player there, whose kindling starts again from nothing. At <see cref="KindleTicks"/> it is lit; with every one lit the
    /// ruin's dead are laid to rest (their lair rises no more, and is cleared once the last is beaten).
    /// </summary>
    private void Kindle(AncientRuin ruin)
    {
        var u = U;
        for (int k = 0; k < ruin.Wardfires.Length; k++)
        {
            var f = ruin.Wardfires[k];
            if (f.Lit) continue;
            int keeps = -1, lowest = -1;
            for (int i = 0; i < u.Count; i++)
            {
                int p = u.Owner[i];
                if (p < 0 || p >= Simulation.WildPlayer || !Kindles(i, f)) continue;
                if (p == f.KindledBy) keeps = p;
                if (lowest < 0 || p < lowest) lowest = p;
            }
            if (lowest < 0) continue;
            if (keeps < 0)
            {
                f.KindledBy = lowest;
                f.Kindling = 0;
            }
            f.Kindling += KindleEvery;
            if (f.Kindling < KindleTicks) continue;
            f.Lit = true;
            f.LitBy = f.KindledBy;
            // Lighting a wardfire with the dead still asleep wakes them all the same.
            if (ruin.Guards == Dormant) WakeHaunt(ruin, f.LitBy);
            int dark = DarkFires(ruin);
            _sim.Events.WardfireLit(f.LitBy, ruin, k, ruin.Wardfires.Length - dark);
            if (dark > 0) continue;
            ruin.Laid = true;
            if (_sim.Monsters.GetLair(ruin.Guards) is { } lair) lair.Consecrated = true;
        }
    }
}
