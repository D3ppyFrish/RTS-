using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// Makes towns look lived in: townsfolk stroll between their homes, the market, the well, the shrine and the fires,
/// stop to stand about, and the faction's animals wander the streets (hens and a dog in a Settler town, boars and a
/// hound among the Orcs, ponies among the Dwarves, deer at the edge of an Elf town, wisps over a Fey one). Goods pile
/// up outside busy workshops and storehouses as their stock grows (TownLife.Goods.cs). The mood shows: when a town is
/// raided its folk run indoors and the hens scatter, when the raid is beaten off (or an enemy town falls) they come out
/// and gather at the hall to cheer, and at night most go home, a few staying out round the fires. Each faction keeps
/// its own hours (TownLife.Looks.cs): Orcs and Dwarves stay up late, Reptilians and Clan Kage are all in by dark.
///
/// A look only: none of it is in the simulation, so it changes no rule, no checksum and nothing a click selects
/// (folk and animals are drawn by <see cref="UnitRenderer"/> as extras, never as units). It runs on the frame's time,
/// scaled by the game's speed so it stops when paused, with its own random numbers. Folk show only where the player
/// sees now. The Town life option (<see cref="GameSettings.TownLife"/>) turns it down or off.
/// </summary>
public partial class TownLife : Node3D
{
    /// <summary>Cells across the square each town's folk walk in, centred on its hall.</summary>
    private const int N = 64;
    /// <summary>How far (columns) from a hall its town's buildings are.</summary>
    private const int Reach = 31;
    /// <summary>Blocks a second: strolling, hurrying (rain or dusk) and running from a raid.</summary>
    private const float Stroll = 1.25f, Hurry = 2.2f, Run = 3.8f;
    /// <summary>Seconds a town stays raided after the last sign of enemies, and that its folk cheer after.</summary>
    private const float RaidLinger = 6f, CheerSeconds = 24f;

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private UnitRenderer _units = null!;
    private readonly List<Town> _towns = new();
    private readonly Dictionary<int, Town> _byHall = new();
    private uint _seed = 0x5EED1234u;
    private float _scan, _enemyScan;
    private long _lastEventSeq;
    private int _nextId = 1;
    private float _time;
    private int _buildingsSeen = -1;

    /// <summary>For <c>print</c> and the benchmark: folk out now, animals, goods pieces, towns, and the cost.</summary>
    public int FolkOut { get; private set; }
    public int FolkInside { get; private set; }
    public int AnimalsShown { get; private set; }
    public int TownCount => _towns.Count;
    public int Raided { get; private set; }
    public int Cheering { get; private set; }
    private double _ms;
    private int _frames;
    public double AverageMs => _frames == 0 ? 0 : _ms / _frames;

    public void Init(Simulation sim, FogOfWar fog, UnitRenderer units)
    {
        _sim = sim;
        _fog = fog;
        _units = units;
        _lastEventSeq = sim.Events.NextSeq - 1;
        MakeModels();
        MakeCraftModels();
    }

    // ---- Towns ------------------------------------------------------------------------------------------------

    private enum PlaceKind : byte { Home, Hall, Market, Well, Fire, Shrine, Store, Workshop, Farm, Pen }

    private readonly record struct Place(int Building, int X0, int Z0, int X1, int Z1, PlaceKind Kind);

    private sealed class Town
    {
        public int Hall, Owner;
        public required FactionDef Faction;
        public required Look Look;
        public string FolkModel = "worker";
        public int X0, Z0, CX, CZ, Y;
        /// <summary>The level folk stand at in each cell, or -1 where they cannot.</summary>
        public readonly short[] H = new short[N * N];
        public readonly List<Place> Places = new();
        public readonly List<int> Homes = new(), Spots = new(), Fires = new(), Gathers = new();
        public readonly List<Folk> Folk = new();
        public readonly List<Critter> Critters = new();
        public long Key;
        public int Housing;
        public float RaidLeft, Cheer;
        public bool Raid, WasRaided, Seen;
        public bool Alive;
    }

    /// <summary>Finds the towns (one per hall the player has seen) and what stands in each, every few seconds.</summary>
    private void Scan()
    {
        foreach (var t in _towns) t.Alive = false;
        var w = _fog.World;
        foreach (var b in _sim.Buildings.All)
        {
            if (!b.Active || b.Def.Kind != BuildingKind.TownHall || b.Owner < 0 || b.Owner >= Simulation.WildPlayer) continue;
            int cx = b.X + b.Def.SizeX / 2, cz = b.Z + b.Def.SizeZ / 2;
            if (!_fog.HasSeen(cx, cz) || _fog.Hidden(b)) continue;
            if (!_byHall.TryGetValue(b.Id, out var town))
            {
                var faction = _sim.Economy.Faction(b.Owner);
                town = new Town { Hall = b.Id, Owner = b.Owner, Faction = faction, Look = LookOf(faction.Id) };
                town.FolkModel = UnitModels.ForFaction("worker", faction.Id);
                if (!_units.CanDraw(town.FolkModel)) town.FolkModel = "worker";
                _byHall[b.Id] = town;
                _towns.Add(town);
            }
            town.Alive = true;
            town.Owner = b.Owner;
            town.CX = cx;
            town.CZ = cz;
            town.Y = b.Y;
            town.X0 = Math.Clamp(cx - N / 2, 0, Math.Max(0, w.SizeX - N));
            town.Z0 = Math.Clamp(cz - N / 2, 0, Math.Max(0, w.SizeZ - N));
        }
        for (int k = _towns.Count - 1; k >= 0; k--)
        {
            var t = _towns[k];
            if (t.Alive) continue;
            _byHall.Remove(t.Hall);
            _towns.RemoveAt(k);
        }
        foreach (var t in _towns) t.Places.Clear();
        // Each building goes with the nearest hall of its owner within reach.
        foreach (var b in _sim.Buildings.All)
        {
            if (!b.Active || b.Owner < 0 || b.Owner >= Simulation.WildPlayer) continue;
            if (KindOf(b) is not { } kind) continue;
            int bx = b.X + b.Def.SizeX / 2, bz = b.Z + b.Def.SizeZ / 2;
            Town? best = null;
            int bestD = Reach * Reach + 1;
            foreach (var t in _towns)
            {
                if (t.Owner != b.Owner) continue;
                int d = (t.CX - bx) * (t.CX - bx) + (t.CZ - bz) * (t.CZ - bz);
                if (d < bestD) (best, bestD) = (t, d);
            }
            if (best == null || b.X < best.X0 || b.Z < best.Z0 || b.MaxX >= best.X0 + N || b.MaxZ >= best.Z0 + N) continue;
            if (kind == PlaceKind.Hall && b.Id != best.Hall) kind = PlaceKind.Home;
            best.Places.Add(new Place(b.Id, b.X, b.Z, b.MaxX, b.MaxZ, kind));
        }
        foreach (var t in _towns) Refresh(t);
    }

    private static PlaceKind? KindOf(Building b)
    {
        var d = b.Def;
        switch (d.Kind)
        {
            case BuildingKind.TownHall: return PlaceKind.Hall;
            case BuildingKind.Market: return PlaceKind.Market;
            case BuildingKind.Shrine: return PlaceKind.Shrine;
            case BuildingKind.Farm or BuildingKind.Orchard: return PlaceKind.Farm;
            case BuildingKind.Pen: return PlaceKind.Pen;
            case BuildingKind.Light: return d.Id == "well" ? PlaceKind.Well : d.Id == "torch" ? null : PlaceKind.Fire;
            case BuildingKind.Smelter or BuildingKind.Workshop or BuildingKind.Quarry or BuildingKind.Barracks: return PlaceKind.Workshop;
        }
        if (d.Housing > 0) return PlaceKind.Home;
        if (d.Storage) return PlaceKind.Store;
        return null;
    }

    /// <summary>The town's walking grid and its lists of places, made again when what stands in it changes.</summary>
    private void Refresh(Town t)
    {
        long key = t.X0 * 7919L + t.Z0;
        foreach (var p in t.Places) key = unchecked(key * 31 + p.Building * 17 + p.X0 * 3 + p.Z0);
        if (key == t.Key) return;
        t.Key = key;
        var w = _fog.World;
        for (int z = 0; z < N; z++)
            for (int x = 0; x < N; x++)
            {
                int wx = t.X0 + x, wz = t.Z0 + z;
                int y = wx < w.SizeX && wz < w.SizeZ ? Rts.Sim.Units.Walk.NearestStandLevel(w, wx, wz, t.Y, 5) : -1;
                t.H[z * N + x] = (short)y;
            }
        // Folk keep off building footprints (but walk over fields and through pens).
        foreach (var p in t.Places)
        {
            if (p.Kind is PlaceKind.Farm or PlaceKind.Pen) continue;
            for (int z = p.Z0; z <= p.Z1; z++)
                for (int x = p.X0; x <= p.X1; x++)
                    if (Cell(t, x, z) is int c and >= 0) t.H[c] = -1;
        }
        // Nor through a craftsman's bench (TownLife.Crafts.cs).
        foreach (var p in t.Places)
        {
            if (p.Kind is not (PlaceKind.Workshop or PlaceKind.Shrine) || _sim.Buildings.Get(p.Building) is not { } shop || CraftOf(shop) is not { } craft
                || !BenchOf(t, p, shop, craft.Craft, out int x, out int z)) continue;
            int before = craft.Craft is Craft.Stoke or Craft.Pray ? -1 : 1;
            if (Cell(t, x, z) is int stands) t.H[stands] = -1;
            if (Cell(t, x, z + before) is int bench) t.H[bench] = -1;
        }
        t.Homes.Clear(); t.Spots.Clear(); t.Fires.Clear(); t.Gathers.Clear();
        t.Housing = 0;
        for (int k = 0; k < t.Places.Count; k++)
        {
            var p = t.Places[k];
            var b = _sim.Buildings.Get(p.Building);
            switch (p.Kind)
            {
                case PlaceKind.Home:
                    t.Homes.Add(k);
                    t.Housing += b?.Def.Housing ?? 5;
                    break;
                case PlaceKind.Hall:
                    t.Homes.Add(k);
                    t.Spots.Add(k);
                    t.Fires.Add(k);
                    t.Gathers.Add(k);
                    t.Housing += 5;
                    break;
                case PlaceKind.Market:
                    t.Spots.Add(k); t.Spots.Add(k); // the busiest place in town
                    t.Gathers.Add(k);
                    break;
                case PlaceKind.Well or PlaceKind.Shrine:
                    t.Spots.Add(k);
                    break;
                case PlaceKind.Fire:
                    t.Spots.Add(k);
                    t.Fires.Add(k);
                    break;
                case PlaceKind.Store or PlaceKind.Workshop or PlaceKind.Farm or PlaceKind.Pen:
                    t.Spots.Add(k);
                    break;
            }
        }
        // Folk whose way now runs through a new building find another.
        foreach (var f in t.Folk) f.Path.Clear();
    }

    private static int? Cell(Town t, int x, int z)
    {
        int lx = x - t.X0, lz = z - t.Z0;
        return lx < 0 || lz < 0 || lx >= N || lz >= N ? null : lz * N + lx;
    }

    // ---- Mood ------------------------------------------------------------------------------------------------

    /// <summary>Whether enemies are at each town (a building hit lately, the governor's alarm, or fighters near), and the cheering after.</summary>
    private void Moods(float dt, bool scanEnemies)
    {
        long tick = _sim.Tick;
        if (scanEnemies)
        {
            foreach (var t in _towns) t.Seen = false;
            var u = _sim.Units;
            var defs = _sim.Content.Units;
            int r2 = (Reach - 4) * (Reach - 4);
            for (int i = 0; i < u.Count; i++)
            {
                var def = defs[u.Def[i]];
                if (!def.CanAttack || def.Role == UnitRole.Worker || def.IsTrader) continue;
                // Wild beasts lying at a den nearby are no raid until they go for somebody.
                if (u.Owner[i] == Simulation.WildPlayer && u.Target[i] == 0) continue;
                int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
                foreach (var t in _towns)
                {
                    if (t.Seen || !_sim.Truces.Hostile(u.Owner[i], t.Owner)) continue;
                    if ((x - t.CX) * (x - t.CX) + (z - t.CZ) * (z - t.CZ) <= r2) t.Seen = true;
                }
            }
            foreach (var t in _towns)
            {
                if (_sim.Buildings.Get(t.Hall) is { } hall && hall.AlarmUntil > tick) t.Seen = true;
                foreach (var p in t.Places)
                    if (_sim.Buildings.Get(p.Building) is { LastHit: >= 0 } b && b.LastHitBy != t.Owner
                        && tick - b.LastHit < 5 * Simulation.TicksPerSecond) t.Seen = true;
                if (t.Seen) t.RaidLeft = RaidLinger;
            }
        }
        // An enemy town taken or burned, or a city-state won: every town of the player's cheers.
        bool won = false;
        foreach (var e in _sim.Events.After(_lastEventSeq, PlayerControl.LocalPlayer))
            if (e.Kind is GameEventKind.EnemyTownHallDestroyed or GameEventKind.EnemyTownHallTaken or GameEventKind.TownConquered) won = true;
        _lastEventSeq = _sim.Events.NextSeq - 1;
        int raided = 0, cheering = 0;
        foreach (var t in _towns)
        {
            t.RaidLeft = Math.Max(0f, t.RaidLeft - dt);
            bool raid = t.RaidLeft > 0f;
            if (raid) t.WasRaided = true;
            else if (t.WasRaided)
            {
                // Beaten off: out they come to cheer.
                t.WasRaided = false;
                t.Cheer = CheerSeconds;
            }
            if (won && t.Owner == PlayerControl.LocalPlayer && !raid) t.Cheer = CheerSeconds;
            t.Raid = raid;
            if (raid) t.Cheer = 0f;
            t.Cheer = Math.Max(0f, t.Cheer - dt);
            if (raid) raided++;
            if (t.Cheer > 0f) cheering++;
        }
        (Raided, Cheering) = (raided, cheering);
    }

    // ---- The frame -------------------------------------------------------------------------------------------

    /// <summary>
    /// Moves the folk and animals on by <paramref name="dt"/> seconds of game time (0 while paused) and hands them,
    /// and the goods piles, to the unit renderer for this frame. Call before the units are drawn.
    /// </summary>
    public void UpdateFrame(float dt, float realDelta)
    {
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        _units.Extras.Clear();
        var level = GameSettings.TownLife;
        if (level == TownLifeLevel.Off || _sim == null)
        {
            (FolkOut, FolkInside, AnimalsShown, GoodsShown) = (0, 0, 0, 0);
            EndCrafts();
            return;
        }
        dt = Math.Clamp(dt, 0f, 0.25f);
        _time += dt;
        _scan -= realDelta;
        _enemyScan -= realDelta;
        // Every few seconds, and at once when a building goes up or comes down.
        if (_scan <= 0f || _sim.Buildings.Count != _buildingsSeen)
        {
            _scan = 3f;
            _buildingsSeen = _sim.Buildings.Count;
            Scan();
        }
        bool scanEnemies = _enemyScan <= 0f;
        if (scanEnemies) _enemyScan = 0.5f;
        Moods(dt, scanEnemies);
        var cond = _sim.Conditions;
        bool night = _sim.DayNight && cond.Part == DayPart.Night;
        bool dusk = _sim.DayNight && cond.Part != DayPart.Day && !night;
        bool wet = cond.Weather is Weather.Rain or Weather.Storm;
        int folkOut = 0, inside = 0, animals = 0;
        int budget = level == TownLifeLevel.Full ? 160 : 48;
        foreach (var t in _towns)
        {
            int want = Math.Min(level == TownLifeLevel.Full ? 32 : 10, (t.Housing * (level == TownLifeLevel.Full ? 2 : 1) + 4) / 5);
            want = Math.Min(want, budget);
            budget -= want;
            Populate(t, want, level);
            foreach (var f in t.Folk)
            {
                StepFolk(t, f, dt, night, dusk, wet);
                if (f.Doing == Doing.Inside) { inside++; continue; }
                if (!_fog.Sees((int)f.X, (int)f.Z)) continue;
                DrawFolk(t, f, dt);
                folkOut++;
            }
            foreach (var c in t.Critters)
            {
                StepCritter(t, c, dt, night);
                if (c.Hidden || !_fog.Sees((int)c.X, (int)c.Z)) continue;
                DrawCritter(t, c);
                animals++;
            }
        }
        StepCrafts(dt);
        DrawGoods(level);
        (FolkOut, FolkInside, AnimalsShown) = (folkOut, inside, animals);
        _ms += (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        _frames++;
    }

    public string Describe() =>
        $"life_towns={_towns.Count} life_places={(_towns.Count > 0 ? _towns[0].Places.Count : 0)} life_hall={(_towns.Count > 0 ? $"{_towns[0].CX},{_towns[0].CZ}" : "-")} folk_out={FolkOut} folk_inside={FolkInside} " +
        $"town_animals={AnimalsShown} goods_piles={GoodsShown} towns_raided={Raided} towns_cheering={Cheering} {DescribeCrafts()} town_life_ms={AverageMs:F3}";

    // ---- Random numbers (the look's own, never the simulation's) --------------------------------------------

    private float Rand()
    {
        _seed ^= _seed << 13;
        _seed ^= _seed >> 17;
        _seed ^= _seed << 5;
        return (_seed & 0xFFFFFF) / (float)0x1000000;
    }

    private int RandInt(int n) => n <= 0 ? 0 : Math.Min(n - 1, (int)(Rand() * n));

    // ---- Ways through town -----------------------------------------------------------------------------------

    private readonly int[] _from = new int[N * N];
    private readonly int[] _queue = new int[N * N];
    private readonly int[] _mark = new int[N * N];
    private int _markNo;

    private static readonly (int X, int Z)[] Steps = { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1) };

    private static bool Open(Town t, int c) => t.H[c] >= 0;

    /// <summary>
    /// The way (cells, last first) from cell <paramref name="start"/> to a cell beside place <paramref name="place"/>
    /// (or to cell <paramref name="goal"/> when place is -1), over cells no more than a block apart in height; empty if none.
    /// </summary>
    private bool FindWay(Town t, int start, int place, int goal, List<int> path)
    {
        path.Clear();
        if (start < 0 || start >= N * N) return false;
        if (++_markNo == int.MaxValue) { Array.Clear(_mark); _markNo = 1; }
        int head = 0, tail = 0;
        _queue[tail++] = start;
        _mark[start] = _markNo;
        _from[start] = -1;
        Place p = place >= 0 ? t.Places[place] : default;
        int found = -1;
        while (head < tail)
        {
            int c = _queue[head++];
            int cx = c % N, cz = c / N;
            if (place >= 0 ? Beside(t, p, cx, cz) : c == goal) { found = c; break; }
            foreach (var (sx, sz) in Steps)
            {
                int nx = cx + sx, nz = cz + sz;
                if (nx < 0 || nz < 0 || nx >= N || nz >= N) continue;
                int n = nz * N + nx;
                if (_mark[n] == _markNo || !Open(t, n) || Math.Abs(t.H[n] - t.H[c]) > 1) continue;
                // No cutting corners past a wall.
                if (sx != 0 && sz != 0 && (!Open(t, cz * N + nx) || !Open(t, nz * N + cx))) continue;
                _mark[n] = _markNo;
                _from[n] = c;
                _queue[tail++] = n;
            }
        }
        if (found < 0) return false;
        for (int c = found; c != -1 && c != start; c = _from[c]) path.Add(c);
        return true;
    }

    private static bool Beside(Town t, in Place p, int lx, int lz)
    {
        int x = lx + t.X0, z = lz + t.Z0;
        if (p.Kind is PlaceKind.Farm or PlaceKind.Pen) return x >= p.X0 && x <= p.X1 && z >= p.Z0 && z <= p.Z1;
        return x >= p.X0 - 1 && x <= p.X1 + 1 && z >= p.Z0 - 1 && z <= p.Z1 + 1;
    }

    /// <summary>An open cell beside a place, to step out of its door; -1 if none.</summary>
    private int Door(Town t, int place)
    {
        var p = t.Places[place];
        int best = -1;
        float bestScore = float.MaxValue;
        for (int z = p.Z0 - 1; z <= p.Z1 + 1; z++)
            for (int x = p.X0 - 1; x <= p.X1 + 1; x++)
            {
                if (x >= p.X0 && x <= p.X1 && z >= p.Z0 && z <= p.Z1) continue;
                if (Cell(t, x, z) is not int c || !Open(t, c)) continue;
                // The side facing the middle of town, give or take.
                float score = (x - t.CX) * (x - t.CX) + (z - t.CZ) * (z - t.CZ) + Rand() * 40f;
                if (score < bestScore) (best, bestScore) = (c, score);
            }
        return best;
    }

    private int RandomOpenCell(Town t, int cx, int cz, int radius)
    {
        for (int tries = 0; tries < 12; tries++)
        {
            int x = cx + RandInt(radius * 2 + 1) - radius, z = cz + RandInt(radius * 2 + 1) - radius;
            if (Cell(t, x, z) is int c && Open(t, c)) return c;
        }
        return -1;
    }
}
