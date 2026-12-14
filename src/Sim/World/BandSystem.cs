using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Units;

namespace Rts.Sim.World;

/// <summary>One of the lost bands camped out in the wild (see <see cref="BandSystem.Bands"/>).</summary>
public sealed class LostBand
{
    /// <summary>Position in <see cref="BandSystem.Bands"/>.</summary>
    public int Index { get; init; }
    /// <summary>The camp's middle (its fire), and the level a unit standing there has its feet at.</summary>
    public int X { get; init; }
    public int Y { get; init; }
    public int Z { get; init; }
    /// <summary>Who they are.</summary>
    public required BandDef Def { get; init; }
    /// <summary>The player they joined, or -1 while they wait.</summary>
    public int JoinedBy { get; internal set; } = -1;
    /// <summary>The tick they joined, or -1.</summary>
    public long JoinedAt { get; internal set; } = -1;
    /// <summary>Ticks each player's units have spent talking them round (see <see cref="BandSystem.TalkTicks"/>).</summary>
    internal readonly int[] Work = new int[Simulation.WildPlayer + 1];
    /// <summary>Players already told they need more room for the band (once each).</summary>
    internal readonly bool[] ToldNoRoom = new bool[Simulation.WildPlayer + 1];

    public bool Joined => JoinedBy >= 0;
}

/// <summary>
/// The lost bands: people driven from their homes (a burned village, a flooded mine, a wood gone grey) who sit by a
/// fire out in the open country, waiting for a town to take them in, each with a line of what drove them out, so the
/// land tells its story. A usual match puts <see cref="BandsPer512"/> camps for every 512 by 512 blocks of map on
/// open grassland, far from every start (<see cref="Place"/>), each given one band from
/// <c>data/bands.json</c> (<see cref="BandDef"/>), shuffled by the map's seed.
///
/// Any player's units (<see cref="WelcomeBandCommand"/>) walk to the camp and talk the band round: every tick the
/// player has a unit standing at the fire (within <see cref="Reach"/>) adds a tick to their talk with it. At
/// <see cref="TalkTicks"/> the band is willing, and joins the player as soon as they have room in their houses for all
/// of it (<see cref="BandDef.Workers"/>, workers of the player's own faction, standing round the fire) with a unit
/// still there; it brings its goods into the player's storage nearest the camp. The first player to have it gets it,
/// once a match. Until then, a player without room is told once that the band waits for room. An order of any other
/// kind, a fight, running away or being beaten stops a unit talking; talk done stays with its player. All numbers are
/// first guesses for playtesting.
/// </summary>
public sealed class BandSystem
{
    /// <summary>Camps for every 512 by 512 blocks of map.</summary>
    public const int BandsPer512 = 2;
    /// <summary>Smallest map (blocks across) that has camps: test and scripted maps have none.</summary>
    public const int MinMapSize = 256;
    /// <summary>Nearest a camp is to a start (columns).</summary>
    public const int StartGap = 96;
    /// <summary>Nearest a camp is to another camp (columns).</summary>
    public const int BandGap = 128;
    /// <summary>Nearest a camp is to a lair, a herd, a city-state's town or an old ruin (columns).</summary>
    public const int FeatureGap = 32;
    /// <summary>Columns of open, fairly level ground round the fire a camp needs on each side.</summary>
    public const int CampHalf = 2;
    /// <summary>Columns round the fire with no tree standing in them, so the camp is in the open.</summary>
    public const int ClearRadius = 6;
    /// <summary>Ticks of a player's units at the fire for the band to be willing: 6 seconds.</summary>
    public const int TalkTicks = 6 * Simulation.TicksPerSecond;
    /// <summary>Columns from the fire within which a unit talks to the band.</summary>
    public const int Reach = 3;
    /// <summary>Levels above or below the camp a talking unit may stand.</summary>
    public const int ReachHeight = 2;
    private const int Tries = 400;

    private readonly Simulation _sim;
    private readonly List<LostBand> _bands = new();
    // Units sent to a band (in the order they were sent) and the band each was sent to.
    private readonly List<Talker> _talkers = new();

    private sealed class Talker
    {
        public int Id;
        public int Band;
        public int Player;
        public int X, Y, Z;
    }

    public BandSystem(Simulation sim)
    {
        _sim = sim;
    }

    private UnitStore U => _sim.Units;

    /// <summary>The map's camps, in the order they were placed.</summary>
    public IReadOnlyList<LostBand> Bands => _bands;

    /// <summary>The band (index) the unit (id) was sent to talk round, or -1.</summary>
    public int Talking(int id)
    {
        foreach (var t in _talkers)
            if (t.Id == id) return t.Band;
        return -1;
    }

    /// <summary>Ticks the player's units have talked to the band (index), of <see cref="TalkTicks"/>.</summary>
    public int Progress(int player, int band) =>
        band >= 0 && band < _bands.Count && player >= 0 && player <= Simulation.WildPlayer ? _bands[band].Work[player] : 0;

    /// <summary>The band still waiting whose camp is at column (x, z) (within a column of it), or null.</summary>
    public LostBand? At(int x, int z)
    {
        foreach (var b in _bands)
            if (!b.Joined && Math.Abs(x - b.X) <= CampHalf + 1 && Math.Abs(z - b.Z) <= CampHalf + 1) return b;
        return null;
    }

    /// <summary>True if the player has room in their houses for the whole band.</summary>
    public bool HasRoom(int player, LostBand band) =>
        _sim.Economy.Population(player) + band.Def.Workers <= _sim.Economy.Housing(player);

    public ulong ComputeHash()
    {
        ulong h = 14695981039346656037UL;
        void Mix(long v) { h = (h ^ (ulong)v) * 1099511628211UL; }
        Mix(_bands.Count);
        foreach (var b in _bands)
        {
            Mix(b.X); Mix(b.Y); Mix(b.Z); Mix(b.Def.Index); Mix(b.JoinedBy); Mix(b.JoinedAt);
            foreach (int w in b.Work) Mix(w);
            foreach (bool t in b.ToldNoRoom) Mix(t ? 1 : 0);
        }
        Mix(_talkers.Count);
        foreach (var t in _talkers)
        {
            Mix(t.Id); Mix(t.Band); Mix(t.Player); Mix(t.X); Mix(t.Y); Mix(t.Z);
        }
        return h;
    }

    // --- Setup -------------------------------------------------------------------------------------

    /// <summary>
    /// Match setup (the usual start, after the lairs, towns and herds): <see cref="BandsPer512"/> camps for every 512
    /// by 512 blocks of map, on open grassland (no tree within <see cref="ClearRadius"/>), at least <see cref="StartGap"/> from every start,
    /// <see cref="BandGap"/> from each other and <see cref="FeatureGap"/> from the lairs, herds, towns and ruins, on
    /// open ground level to a block round the fire. The spots and the bands come from a random stream of their own;
    /// the bands are dealt out in turn and go round again once each is out. A map smaller than
    /// <see cref="MinMapSize"/> across has none. Returns the camps placed.
    /// </summary>
    public List<LostBand> Place()
    {
        var placed = new List<LostBand>();
        var world = _sim.World;
        if (_sim.Content.Bands.Count == 0 || world.SizeX < MinMapSize || world.SizeZ < MinMapSize) return placed;
        // Bands only an omen brings (see OmenSystem) are not put out at the start.
        var defs = new List<BandDef>();
        foreach (var d in _sim.Content.Bands)
            if (!d.Omen) defs.Add(d);
        if (defs.Count == 0) return placed;
        var rng = new DeterministicRandom(_sim.Map.Seed ^ 0xB4D5CA3F1EUL);
        for (int k = defs.Count - 1; k > 0; k--)
        {
            int j = rng.Range(0, k + 1);
            (defs[k], defs[j]) = (defs[j], defs[k]);
        }
        int want = (int)((long)BandsPer512 * world.SizeX * world.SizeZ / (512L * 512L));
        for (int t = 0; t < want * Tries && placed.Count < want; t++)
        {
            int x = rng.Range(CampHalf + 1, world.SizeX - CampHalf - 1), z = rng.Range(CampHalf + 1, world.SizeZ - CampHalf - 1);
            if (!Fits(x, z, out int y)) continue;
            placed.Add(Add(x, y, z, defs[_bands.Count % defs.Count]));
        }
        return placed;
    }

    /// <summary>
    /// An omen's band (see <see cref="OmenSystem"/>): a camp for it on open ground that fits as a camp at match start
    /// does, but on any map size and any biome the camp's ground allows (open, level and dry), at least
    /// <paramref name="startGap"/> from every start and <paramref name="buildingGap"/> from every building, tried at
    /// spots drawn from the salt. Null if none fits.
    /// </summary>
    public LostBand? PlaceOmen(BandDef def, int startGap, int buildingGap, ulong salt)
    {
        var world = _sim.World;
        var rng = new DeterministicRandom(_sim.Seed ^ salt);
        for (int t = 0; t < Tries; t++)
        {
            int x = rng.Range(CampHalf + 1, world.SizeX - CampHalf - 1), z = rng.Range(CampHalf + 1, world.SizeZ - CampHalf - 1);
            if (!Fits(x, z, out int y, anyBiome: true, startGap: startGap)) continue;
            bool near = false;
            foreach (var b in _sim.Buildings.All)
                if (b.ColumnDistance(x, z) < buildingGap) { near = true; break; }
            if (near || (_sim.Awakening && _sim.DarkPower.Corrupt(x, z))) continue;
            return Add(x, y, z, def);
        }
        return null;
    }

    /// <summary>Puts a band's camp at (x, z), standing at level y (match setup and tests).</summary>
    public LostBand Add(int x, int y, int z, BandDef def)
    {
        var band = new LostBand { Index = _bands.Count, X = x, Y = y, Z = z, Def = def };
        _bands.Add(band);
        return band;
    }

    private bool Fits(int x, int z, out int y, bool anyBiome = false, int startGap = StartGap)
    {
        y = -1;
        var map = _sim.Map;
        if (!anyBiome && map.BiomeAt(x, z) != Biome.Grassland) return false;
        foreach (var s in map.Starts)
            if (IntMath.Distance(x, z, s.X, s.Z) < startGap) return false;
        foreach (var b in _bands)
            if (IntMath.Distance(x, z, b.X, b.Z) < BandGap) return false;
        foreach (var r in map.Ruins)
            if (IntMath.Distance(x, z, r.X, r.Z) < FeatureGap) return false;
        foreach (var l in _sim.Monsters.Lairs)
            if (IntMath.Distance(x, z, l.X, l.Z) < FeatureGap) return false;
        foreach (var l in _sim.Monsters.Herds)
            if (IntMath.Distance(x, z, l.X, l.Z) < FeatureGap) return false;
        foreach (var town in _sim.Cities.Towns)
            if (IntMath.Distance(x, z, town.X, town.Z) < FeatureGap) return false;
        var w = _sim.World;
        int g = Walk.GroundLevel(w, x, z);
        if (g < 0) return false;
        for (int dz = -CampHalf; dz <= CampHalf; dz++)
        for (int dx = -CampHalf; dx <= CampHalf; dx++)
        {
            int cx = x + dx, cz = z + dz;
            int cy = Walk.NearestStandLevel(w, cx, cz, g, 1);
            if (cy < 0 || cy != Walk.GroundLevel(w, cx, cz)) return false; // under a tree's crown, or a cliff
            if (w.Get(cx, cy - 1, cz) is BlockType.Water or BlockType.Lava or BlockType.Bog or BlockType.Quicksand) return false;
            if (HazardSystem.IsHazard(w, cx, cy, cz)) return false;
        }
        // In the open, so the camp shows from above: no tree within ClearRadius columns.
        for (int dz = -ClearRadius; dz <= ClearRadius; dz++)
        for (int dx = -ClearRadius; dx <= ClearRadius; dx++)
        {
            int cx = x + dx, cz = z + dz;
            if (!w.InBounds(cx, 0, cz)) return false;
            int top = w.SurfaceHeight(cx, cz);
            if (top < 0 || w.Get(cx, top, cz) is var b && (BlockInfo.IsLeaves(b) || BlockInfo.IsTrunk(b) || BlockInfo.IsDuskTree(b))) return false;
        }
        y = g;
        return true;
    }

    // --- Talking them round ------------------------------------------------------------------------

    /// <summary>
    /// True if unit i can talk to a band: a player's unit (not a wild monster, nor a city-state's), not beaten, not
    /// running away and not an illusion.
    /// </summary>
    public bool CanTalk(int i)
    {
        var u = U;
        return i >= 0 && i < u.Count && u.Hp[i] > 0 && u.Owner[i] >= 0 && u.Owner[i] < Simulation.WildPlayer
            && !u.Subdued[i] && u.Rout[i] == 0 && u.Town[i] == 0 && u.Illusion[i] == 0 && u.Aboard[i] == 0;
    }

    /// <summary>True if the player can send any of these units (indexes) to the band (index) now.</summary>
    public bool CanUse(int player, int band, IEnumerable<int> units)
    {
        if (band < 0 || band >= _bands.Count || _bands[band].Joined) return false;
        foreach (int i in units)
            if (i >= 0 && i < U.Count && U.Owner[i] == player && CanTalk(i)) return true;
        return false;
    }

    /// <summary>The player's units that can talk walk to the band's fire and talk it round.</summary>
    internal void Apply(WelcomeBandCommand c)
    {
        if (c.Band < 0 || c.Band >= _bands.Count || _bands[c.Band].Joined) return;
        var band = _bands[c.Band];
        var u = U;
        foreach (int i in _sim.OwnedUnits(c))
        {
            if (!CanTalk(i)) continue;
            _talkers.RemoveAll(t => t.Id == u.Id[i]);
            if (!Spot(band, i, out int sx, out int sy, out int sz)) continue;
            u.ClearJob(i);
            u.ClearCombat(i);
            u.ClearFormation(i);
            _talkers.Add(new Talker { Id = u.Id[i], Band = band.Index, Player = c.PlayerId, X = sx, Y = sy, Z = sz });
            if (!InReach(band, i)) _sim.SendUnit(i, sx, sz, sy);
            else u.Order[i] = UnitOrder.Idle;
        }
    }

    /// <summary>The player's units among the command's stop talking (they were given another order).</summary>
    internal void Release(UnitsCommand c)
    {
        if (_talkers.Count == 0) return;
        foreach (int i in _sim.OwnedUnits(c))
            _talkers.RemoveAll(t => t.Id == U.Id[i]);
    }

    /// <summary>Where unit i walks to: the open column beside the fire (a column off it) nearest the unit.</summary>
    private bool Spot(LostBand band, int i, out int x, out int y, out int z)
    {
        var u = U;
        int ux = u.X[i].FloorToInt(), uz = u.Z[i].FloorToInt();
        long best = long.MaxValue;
        x = y = z = -1;
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
        {
            if (dx == 0 && dz == 0) continue; // nobody stands in the fire
            int cx = band.X + dx, cz = band.Z + dz;
            int cy = Walk.NearestStandLevel(_sim.World, cx, cz, band.Y, ReachHeight);
            if (cy < 0) continue;
            long d = (long)(cx - ux) * (cx - ux) + (long)(cz - uz) * (cz - uz);
            if (d >= best) continue;
            best = d;
            (x, y, z) = (cx, cy, cz);
        }
        return best != long.MaxValue;
    }

    /// <summary>Unit i stands by the band's fire.</summary>
    public bool InReach(LostBand band, int i)
    {
        var u = U;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        return Math.Abs(x - band.X) <= Reach && Math.Abs(z - band.Z) <= Reach && Math.Abs(u.Y[i] - band.Y) <= ReachHeight;
    }

    /// <summary>
    /// After the ruins: talkers walk to their band; one that has another order, is fighting, can no longer talk, or
    /// stopped short gives up. Each player with a talker at the fire adds a tick to their talk; once it reaches
    /// <see cref="TalkTicks"/> the band joins them if they have room for all of it (in band order, then the order the
    /// talkers were sent, if two could have it on the same tick).
    /// </summary>
    public void Step()
    {
        if (_talkers.Count == 0) return;
        var u = U;
        Span<bool> talked = stackalloc bool[Simulation.WildPlayer + 1];
        for (int b = 0; b < _bands.Count; b++)
        {
            talked.Clear();
            var band = _bands[b];
            int joiner = -1;
            for (int k = 0; k < _talkers.Count; k++)
            {
                var t = _talkers[k];
                if (t.Band != b) continue;
                int i = u.IndexOf(t.Id);
                bool walking = i >= 0 && u.Order[i] == UnitOrder.Move && u.OrderX[i] == t.X && u.OrderZ[i] == t.Z;
                bool stays = i >= 0 && u.Owner[i] == t.Player && CanTalk(i) && !band.Joined && u.Target[i] == 0
                    && u.Job[i] == UnitJob.None && (walking || (u.Order[i] == UnitOrder.Idle && InReach(band, i)));
                if (!stays)
                {
                    _talkers.RemoveAt(k--);
                    continue;
                }
                if (walking || talked[t.Player]) continue;
                talked[t.Player] = true;
                if (band.Work[t.Player] < TalkTicks) band.Work[t.Player]++;
                if (band.Work[t.Player] < TalkTicks || joiner >= 0) continue;
                if (HasRoom(t.Player, band)) joiner = k;
                else if (!band.ToldNoRoom[t.Player])
                {
                    band.ToldNoRoom[t.Player] = true;
                    _sim.Events.BandNeedsRoom(t.Player, band);
                }
            }
            if (joiner >= 0) Join(band, _talkers[joiner]);
        }
    }

    /// <summary>The band joins the talker's player: its workers stand up round the fire, its goods go to storage.</summary>
    private void Join(LostBand band, Talker t)
    {
        int p = t.Player;
        band.JoinedBy = p;
        band.JoinedAt = _sim.Tick;
        _talkers.RemoveAll(o => o.Band == band.Index);
        var worker = _sim.FactionOf(p).Own(_sim.Content.Unit("worker"));
        var u = U;
        int placed = 0;
        for (int ring = 1; ring <= CampHalf + 2 && placed < band.Def.Workers; ring++)
        for (int dz = -ring; dz <= ring && placed < band.Def.Workers; dz++)
        for (int dx = -ring; dx <= ring && placed < band.Def.Workers; dx++)
        {
            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != ring) continue;
            int y = Walk.NearestStandLevel(_sim.World, band.X + dx, band.Z + dz, band.Y, ReachHeight);
            if (y < 0) continue;
            int id = _sim.SpawnUnit(p, worker.Id, band.X + dx, band.Z + dz, y);
            if (id < 0) continue;
            u.Auto[u.IndexOf(id)] = _sim.Economy.AutoWorkers(p);
            placed++;
        }
        if (band.Def.Goods.Length > 0 && _sim.Economy.NearestStorage(p, band.X, band.Z) is { } store)
            foreach (var g in band.Def.Goods) store.Stock[(int)g.Good] += g.Amount;
        _sim.Events.BandJoined(p, band, t.Id);
    }
}
