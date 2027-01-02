using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Sim.Cinematics;

/// <summary>The scenes of the intro film, in the order they play (see <see cref="IntroFilm"/>).</summary>
public enum IntroScene
{
    /// <summary>Dawn: the Settlers' ships come in off the sea, beach, and their people go ashore to raise a camp.</summary>
    Landfall,
    /// <summary>The peoples already there, one after another, each before its own hall.</summary>
    Orcs, Elves, Dwarves, Deepfolk, Fey, Gravebound,
    /// <summary>The Settlers' fortress city, raised on the mountain over their landing.</summary>
    Town,
    /// <summary>The Settlers' army marching out in its ranks.</summary>
    March,
    /// <summary>The Settlers and the Orcs meet in the field: the charge, the lines, the grand spells.</summary>
    Battle,
    /// <summary>Night over the Heartscar: the dark power wakes, and its beasts claw up out of the ground.</summary>
    Dark,
    /// <summary>The game's name over the last of it.</summary>
    Title,
}

/// <summary>A scene of the film: when it plays (ticks of the film's match), and the hour its light is set to as it starts.</summary>
public readonly record struct IntroShot(IntroScene Scene, long Start, long End, int Minute, Weather Weather = Weather.Clear);

/// <summary>
/// The intro film (see "Intro film" in docs/rules.md): a short staged match the game plays and films before the start
/// screen. It is a real match on a generated map, with a side for each of seven peoples, set up and directed here so
/// that it plays the same every time: the Settlers land by ship at dawn (the Landfall start), the other peoples stand
/// before their halls, the camp grows into a town, its army marches out and meets the Orcs' in the field, where both
/// work their grand spells, and at night the dark power wakes under the Heartscar. Everything in it happens by the
/// game's own rules; the film only sets the stage and gives the orders a player could (<see cref="Direct"/>, called
/// before each tick), in test mode, whose commands set the hour and finish the camp. The game's part is the camera,
/// the words and the music (<c>game/scripts/IntroCinematic.cs</c>), which ask where each scene is (<see cref="Focus"/>).
/// </summary>
public sealed class IntroFilm
{
    /// <summary>The map the film is staged on: picked for its coast, its open fields and how its starts lie.</summary>
    public const ulong Seed = 7;
    public const int Size = 384;
    /// <summary>The peoples in it, a side each, in the order of the map's starts. The Settlers land; the Orcs fight them.</summary>
    public static readonly string[] Factions = { "settlers", "orcs", "elves", "dwarves", "deepfolk", "fey", "gravebound" };
    public const int Settlers = 0, Orcs = 1;

    private const int S = Simulation.TicksPerSecond;

    /// <summary>Ticks into the battle that the Settlers work their Meteor Storm, and that its first stones land (its channel later).</summary>
    public const int MeteorsCastAfter = 4 * S, MeteorsLandAfter = MeteorsCastAfter + 4 * S;

    /// <summary>The scenes, one after another from tick 0.</summary>
    public static readonly IReadOnlyList<IntroShot> Shots = MakeShots();

    /// <summary>The tick the film ends on.</summary>
    public static long End => Shots[^1].End;

    private static IntroShot[] MakeShots()
    {
        // Seconds each scene lasts, and the hour it is lit by (minutes into the day).
        (IntroScene Scene, int Seconds10, int Minute, Weather Weather)[] plan =
        {
            (IntroScene.Landfall, 105, 5 * 60 + 50, Weather.Clear),
            (IntroScene.Orcs, 52, 8 * 60, Weather.Clear),
            (IntroScene.Elves, 34, 10 * 60 + 30, Weather.Clear),
            (IntroScene.Dwarves, 34, 13 * 60, Weather.Clear),
            (IntroScene.Deepfolk, 34, 16 * 60, Weather.Clear),
            (IntroScene.Fey, 34, 19 * 60, Weather.Clear),
            (IntroScene.Gravebound, 34, 22 * 60 + 30, Weather.Fog),
            (IntroScene.Town, 70, 7 * 60 + 20, Weather.Clear),
            (IntroScene.March, 60, 17 * 60, Weather.Clear),
            (IntroScene.Battle, 150, 17 * 60 + 40, Weather.Clear),
            (IntroScene.Dark, 85, 22 * 60 + 40, Weather.Fog),
            (IntroScene.Title, 65, 22 * 60 + 50, Weather.Fog),
        };
        var shots = new IntroShot[plan.Length];
        long at = 0;
        for (int k = 0; k < plan.Length; k++)
        {
            long end = at + plan[k].Seconds10 * S / 10;
            shots[k] = new IntroShot(plan[k].Scene, at, end, plan[k].Minute, plan[k].Weather);
            at = end;
        }
        return shots;
    }

    /// <summary>The shot of a scene.</summary>
    public static IntroShot Shot(IntroScene scene)
    {
        foreach (var s in Shots)
            if (s.Scene == scene) return s;
        throw new ArgumentOutOfRangeException(nameof(scene));
    }

    /// <summary>The scene playing at a tick (the last one from the end on).</summary>
    public static IntroShot ShotAt(long tick)
    {
        foreach (var s in Shots)
            if (tick < s.End) return s;
        return Shots[^1];
    }

    /// <summary>The film's match.</summary>
    public Simulation Sim { get; }

    /// <summary>The people who came in the Settlers' ships.</summary>
    public IReadOnlyList<int> Landing => _landing;
    /// <summary>The Settlers' army and the Orcs' host, as they were mustered (the fallen stay in the lists).</summary>
    public IReadOnlyList<int> Army => _army;
    public IReadOnlyList<int> Host => _host;
    /// <summary>The middle of the field the armies meet on.</summary>
    public (int X, int Z) Field { get; private set; }
    /// <summary>How uneven and wooded the field is (0 for a bare plain).</summary>
    public long FieldRoughness { get; private set; } = -1;
    /// <summary>Which way the Settlers march to it: one step east or west, north or south.</summary>
    public (int X, int Z) MarchWay { get; private set; }
    /// <summary>The shore the ships beach on.</summary>
    public (int X, int Z) Beach { get; private set; }
    /// <summary>Buildings of the Settlers' town once it has grown: the harbour village round the camp's hall and the city on the mountain (walls, gates and towers not counted).</summary>
    public int TownBuildings { get; private set; }
    /// <summary>Where the Settlers' camp stands, by the shore.</summary>
    public (int X, int Z) Camp { get; private set; }
    /// <summary>The mountain the Settlers build their fortress city on: the middle of its summit, and the level of the summit's ground.</summary>
    public (int X, int Y, int Z) Mountain { get; private set; }
    /// <summary>The city's walls and gates (columns of them), and its towers, once it has grown.</summary>
    public int CityWalls { get; private set; }
    public int CityTowers { get; private set; }

    private readonly List<int> _landing = new();
    private readonly List<int> _army = new();
    private readonly List<int> _host = new();
    private readonly List<int>[] _parade = new List<int>[Simulation.WildPlayer];
    private readonly List<int>[] _court = new List<int>[Simulation.WildPlayer];
    private bool _townUp;

    public IntroFilm(ContentDb? content = null)
    {
        content ??= ContentDb.Default;
        Sim = new Simulation(Seed, Size, RegionGenerator.DefaultHeight, Size, content, RegionGenerator.DefaultTreeScale, Factions.Length)
        {
            Fog = false,
            DayNight = true,
            TestMode = true,
            Awakening = true,
            // The Settlers' camp keeps them in the match until their hall stands.
            Landfall = true,
            DayStart = Shots[0].Minute,
        };
        for (int p = 0; p < Factions.Length; p++)
        {
            Sim.SetFaction(p, Factions[p]);
            _parade[p] = new List<int>();
            _court[p] = new List<int>();
        }
        Stage();
    }

    /// <summary>The film as the game plays it: each tick directed, then stepped, to the end.</summary>
    public ReplayPlayback Playback() => new(Sim, End, Direct);

    private StartArea StartOf(int player)
    {
        foreach (var s in Sim.Map.Starts)
            if (s.Player == player) return s;
        throw new InvalidOperationException($"The film's map has no start for player {player}");
    }

    // ---- The stage, set before the first tick ----

    private void Stage()
    {
        var hall = Sim.Content.Building("town_hall");
        // The Settlers come by sea: their camp a site at their start, they and their ships out on the water.
        var home = StartOf(Settlers);
        Camp = (home.X, home.Z);
        RaiseMountain(home);
        Sim.Landings.PlaceCamp(home, hall);
        Sim.Match.Join(Settlers);
        var spots = new List<(int X, int Z)>();
        int party = Simulation.UsualStartUnits(Sim.Content);
        for (int k = 0; spots.Count < party && k < party * 4; k++)
        {
            int x = Math.Clamp(home.X - 5 + k % 10, 0, Sim.World.SizeX - 1);
            int z = Math.Clamp(home.Z + 4 + k / 10, 0, Sim.World.SizeZ - 1);
            if (Walk.GroundLevel(Sim.World, x, z) >= 0) spots.Add((x, z));
        }
        if (Sim.Landings.Arrive(home, Sim.FactionOf(Settlers).StartUnits, party, spots) is { } landed) _landing.AddRange(landed);
        Beach = NearestShore(home);

        // Everyone else is there already: a hall, a few buildings round it, their soldiers drawn up before it.
        for (int p = 1; p < Factions.Length; p++)
        {
            var start = StartOf(p);
            var b = Sim.Economy.PlaceFinished(p, hall, start.X - hall.SizeX / 2, start.Z - hall.SizeZ / 2);
            if (b == null) continue;
            foreach (var g in EconomySystem.StartingGoods) b.Stock[(int)g.Good] += g.Amount * 4;
            Sim.Match.Join(p);
            Grow(p, start, CourtBuildings);
            OpenView(start);
            Muster(p, start);
            Sim.Economy.Player(p).Mana = 1000;
        }
        Sim.Economy.Player(Settlers).Mana = 1000;
        PickField();
    }

    private static readonly string[] CourtBuildings =
        { "house", "house", "barracks", "house", "storehouse", "watchtower", "house", "shrine", "farm", "large_house", "house", "campfire", "campfire" };

    // The harbour village round the camp's hall, at the mountain's foot.
    private static readonly string[] HarbourBuildings =
        { "house", "storehouse", "house", "farm", "house", "sawmill", "large_house", "well", "farm", "house", "orchard", "torch", "torch", "campfire" };

    // The upper town, round the citadel inside the inner wall.
    private static readonly string[] UpperTown =
        { "great_barracks", "manor", "warehouse", "sanctum", "large_house", "foundry", "manor", "market", "large_house", "large_house", "shrine", "large_house", "house", "house" };

    // The lower town, between the two walls.
    private static readonly string[] LowerTown =
    {
        "barracks", "house", "large_house", "house", "market", "house", "smelter", "large_house", "house", "storehouse", "house", "mason_yard",
        "large_house", "house", "shrine", "house", "house", "siege_workshop", "large_house", "house", "well", "house", "field_hospital", "house",
        "large_house", "house", "house", "storehouse", "house", "large_house", "house", "house", "house", "house", "house", "house",
    };

    // ---- The mountain and the city on it ----

    // The mountain, in columns from its middle: the summit the citadel stands on, a crag down to the upper town's
    // terrace, a cliff down to the lower town's, and the slope to the land. Heights are blocks over the land.
    private const int SummitEdge = 105, UpperEdge = 260, LowerEdge = 420, Foot = 460; // tenths of a column
    private const int UpperFrom = 120, LowerFrom = 290;
    private const int SummitUp = 18, UpperUp = 13, LowerUp = 7;
    // The walls: the inner round the upper town, the outer round the lower (columns from the middle).
    private const int InnerWall = 23, OuterWall = 39;
    // The peak behind the city, north of the summit: how far, how high over the land, and how wide at its foot.
    private const int PeakBack = 27, PeakUp = 40, PeakFoot = 23;
    // Half the width of the road up from the south, in columns.
    private const int RoadHalf = 2;

    private int _land; // the level of the land at the mountain's foot

    // Tenths of a column from the mountain's middle.
    private int Far10(int x, int z)
    {
        long dx = x - Mountain.X, dz = z - Mountain.Z;
        return (int)IntMath.ISqrt(100 * (dx * dx + dz * dz));
    }

    private static int Terraces(int d)
    {
        if (d <= SummitEdge) return SummitUp;
        if (d < UpperFrom) return SummitUp - (d - SummitEdge) * (SummitUp - UpperUp) / (UpperFrom - SummitEdge);
        if (d <= UpperEdge) return UpperUp;
        if (d < LowerFrom) return UpperUp - (d - UpperEdge) * (UpperUp - LowerUp) / (LowerFrom - UpperEdge);
        if (d <= LowerEdge) return LowerUp;
        if (d < Foot) return LowerUp - (d - LowerEdge) * LowerUp / (Foot - LowerEdge);
        return 0;
    }

    // The road up from the south, a step a column: how high it is this many columns south of the middle.
    private static int RoadUp(int dz)
    {
        int d = dz * 10;
        if (d <= SummitEdge) return SummitUp;
        int up = SummitUp - (dz - SummitEdge / 10);
        if (up > UpperUp) return up;
        if (d <= UpperEdge) return UpperUp;
        up = UpperUp - (dz - UpperEdge / 10);
        if (up > LowerUp) return up;
        if (d <= LowerEdge) return LowerUp;
        return Math.Max(0, LowerUp - (dz - LowerEdge / 10));
    }

    private bool OnRoad(int x, int z) => Math.Abs(x - Mountain.X) <= RoadHalf && z > Mountain.Z;

    // How high over the land the mountain stands in a column (0 off it).
    private int MountainUp(int x, int z)
    {
        if (OnRoad(x, z)) return RoadUp(z - Mountain.Z);
        int up = Terraces(Far10(x, z));
        // The peak: a cone of bare rock, rough, over the city's back.
        long px = x - Mountain.X, pz = z - (Mountain.Z - PeakBack);
        int far = (int)IntMath.ISqrt(100 * (px * px + pz * pz));
        if (far < PeakFoot * 10)
        {
            int rough = (int)((uint)(x * 73856093 ^ z * 19349663) >> 7) % 3;
            int peak = PeakUp - far * PeakUp / (PeakFoot * 10) + (far > 15 ? rough - 1 : 0);
            if (peak > up) up = peak;
        }
        return up;
    }

    /// <summary>
    /// The mountain, raised south of the landing before the film starts: rock heaped up over the land in two
    /// terraces and a summit, a peak behind them, and a road cut up to the summit from the south. The sea is left as
    /// it is, so on the west the mountain stands over it as a cliff.
    /// </summary>
    private void RaiseMountain(StartArea home)
    {
        var w = Sim.World;
        _land = Walk.GroundLevel(w, home.X, home.Z);
        int cx = home.X - 9, cz = home.Z + 54;
        Mountain = (cx, _land + SummitUp, cz);
        int reach = Foot / 10 + 10;
        for (int z = cz - PeakBack - PeakFoot; z <= cz + reach; z++)
        for (int x = cx - reach; x <= cx + reach; x++)
        {
            if (x < 2 || z < 2 || x >= w.SizeX - 2 || z >= w.SizeZ - 2) continue;
            int up = MountainUp(x, z);
            if (up <= 0 || Sim.Boats.Navigable(x, z)) continue;
            FellAt(x, z);
            int g = Walk.GroundLevel(w, x, z);
            int top = _land + up;
            if (g < 0 || top <= g) continue;
            // Grass on the terraces and the summit, bare rock on the cliffs, the slopes and the peak.
            int d = Far10(x, z);
            bool level = up == SummitUp && d <= SummitEdge || up == UpperUp && d <= UpperEdge || up == LowerUp && d <= LowerEdge;
            for (int y = g - 1; y < top - 1; y++) w.Set(x, y, z, BlockType.Stone);
            w.Set(x, top - 1, z, level && !OnRoad(x, z) ? BlockType.Grass : BlockType.Stone);
        }
    }

    // The sixteen ways round, in thousandths: east, then on round by the south.
    private static readonly (int X, int Z)[] Ways =
    {
        (1000, 0), (924, 383), (707, 707), (383, 924), (0, 1000), (-383, 924), (-707, 707), (-924, 383),
        (-1000, 0), (-924, -383), (-707, -707), (-383, -924), (0, -1000), (383, -924), (707, -707), (924, -383),
    };

    /// <summary>
    /// The fortress city, all at once: the citadel on the summit, the two walls with their gates on the road and
    /// their towers, the upper town inside the inner wall and the lower town between the two. Returns how many
    /// buildings went up, walls, gates and towers aside.
    /// </summary>
    private int BuildCity()
    {
        var w = Sim.World;
        var (cx, _, cz) = Mountain;
        int built = 0;
        var citadel = Sim.Content.Building("citadel");
        if (Sim.Economy.PlaceFinished(Settlers, citadel, cx - citadel.SizeX / 2, cz - citadel.SizeZ / 2) != null) built++;

        // The road, paved from the citadel's door down to the land.
        for (int z = cz + citadel.SizeZ / 2 + 2; z <= cz + Foot / 10 + 8; z++)
        for (int x = cx - RoadHalf; x <= cx + RoadHalf; x++)
        {
            int g = Walk.GroundLevel(w, x, z);
            if (g > 1 && Sim.Buildings.AtColumn(x, z) == null && BlockInfo.IsSolid(w.Get(x, g - 1, z))) w.Set(x, g - 1, z, BlockType.Road);
        }

        // The walls: every column a ring's width from the middle, gates where the road goes through.
        var wall = Sim.Content.Building("stone_wall");
        var gate = Sim.Content.Building("stone_gate");
        foreach (int ring in new[] { InnerWall, OuterWall })
        {
            for (int z = cz - ring - 1; z <= cz + ring + 1; z++)
            for (int x = cx - ring - 1; x <= cx + ring + 1; x++)
            {
                int d = Far10(x, z);
                if (d < ring * 10 - 5 || d >= ring * 10 + 5) continue;
                if (Sim.Economy.PlaceFinished(Settlers, OnRoad(x, z) ? gate : wall, x, z) != null) CityWalls++;
            }
            // The towers: two by the gate, and the rest round the ring (more of them on the longer wall), great towers within.
            var tower = Sim.Content.Building(ring == InnerWall ? "great_tower" : "stone_tower");
            int h = tower.SizeX / 2;
            foreach (int side in new[] { -1, 1 })
                if (Sim.Economy.PlaceFinished(Settlers, tower, cx + side * (RoadHalf + 1 + h) - h, cz + ring - h) != null) CityTowers++;
            for (int k = 0; k < Ways.Length; k += ring == InnerWall ? 2 : 1)
            {
                if (k == 4) continue; // the gate
                int tx = cx + Ways[k].X * ring / 1000, tz = cz + Ways[k].Z * ring / 1000;
                if (Sim.Economy.PlaceFinished(Settlers, tower, tx - h, tz - h) != null) CityTowers++;
            }
        }

        built += Fill(UpperTown, UpperFrom + 15, InnerWall * 10 - 20, UpperUp);
        built += Fill(LowerTown, LowerFrom + 15, OuterWall * 10 - 20, LowerUp);
        return built;
    }

    // The buildings one after another round a terrace, from the gate round by the east: each on the first level
    // ground past the last that takes it whole, between so many tenths of a column from the middle.
    private int Fill(string[] buildings, int from, int to, int up)
    {
        var w = Sim.World;
        var (cx, _, cz) = Mountain;
        int mid = (from + to) / 20, built = 0;
        // The places to try: round the terrace's middle line, a column or so apart.
        var places = new List<(int X, int Z)>();
        for (int k = 0; k < Ways.Length; k++)
        {
            var a = Ways[(k + 4) % Ways.Length];
            var b = Ways[(k + 5) % Ways.Length];
            int steps = Math.Max(1, mid * 2 / 5);
            for (int n = 0; n < steps; n++)
                places.Add((cx + (a.X * (steps - n) + b.X * n) * mid / (1000 * steps), cz + (a.Z * (steps - n) + b.Z * n) * mid / (1000 * steps)));
        }
        int at = 2;
        foreach (string id in buildings)
        {
            var def = Sim.Content.Building(id);
            for (int n = at; n < places.Count; n++)
            {
                // In and out a little from the middle line, so the streets are not a ring.
                foreach (int shift in new[] { 0, 1, -1, 2, -2 })
                {
                    int px = places[n].X + (places[n].X - cx) * shift / mid, pz = places[n].Z + (places[n].Z - cz) * shift / mid;
                    int x = px - def.SizeX / 2, z = pz - def.SizeZ / 2;
                    if (!Fits(x, z, def.SizeX, def.SizeZ, from, to, up)) continue;
                    if (Sim.Economy.PlaceFinished(Settlers, def, x, z) == null) continue;
                    built++;
                    at = n + 1;
                    goto next;
                }
            }
            next: ;
        }
        return built;
    }

    // Level ground of the terrace under all of it and a column round it, clear of the road and of every other building.
    private bool Fits(int x, int z, int sx, int sz, int from, int to, int up)
    {
        var w = Sim.World;
        for (int dz = -1; dz <= sz; dz++)
        for (int dx = -1; dx <= sx; dx++)
        {
            int px = x + dx, pz = z + dz;
            int d = Far10(px, pz);
            if (d < from || d > to) return false;
            if (Math.Abs(px - Mountain.X) <= RoadHalf + 1 && pz > Mountain.Z) return false;
            if (Sim.Buildings.AtColumn(px, pz) != null || Walk.GroundLevel(w, px, pz) != _land + up) return false;
        }
        return true;
    }

    /// <summary>
    /// Buildings of the player's round their hall at the start, finished: each on the nearest ground to the hall that
    /// takes it, a lane's width from the others, and none on the parade ground south of the hall. Returns how many went up.
    /// </summary>
    private int Grow(int player, StartArea start, string[] buildings)
    {
        var faction = Sim.FactionOf(player);
        int built = 0;
        foreach (string id in buildings)
        {
            var def = faction.Own(Sim.Content.Building(id));
            bool placed = false;
            for (int r = 6; r <= 34 && !placed; r++)
            for (int k = 0; k < 8 * r && !placed; k++)
            {
                // Round the ring r out, starting at a corner that differs from building to building so the town is not a square.
                int kk = (k + built * 7 * r / 3) % (8 * r);
                int side = kk / (2 * r), along = kk % (2 * r) - r;
                int dx = side == 0 ? along : side == 1 ? r : side == 2 ? -along : -r;
                int dz = side == 0 ? -r : side == 1 ? along : side == 2 ? r : -along;
                int x = start.X + dx - def.SizeX / 2, z = start.Z + dz - def.SizeZ / 2;
                // The parade ground: south of the hall, where its soldiers stand and the camera looks from.
                if (dz > 2 && Math.Abs(dx) < 16) continue;
                if (!Clear(x - 2, z - 2, def.SizeX + 4, def.SizeZ + 4, start.Y)) continue;
                placed = Sim.Economy.PlaceFinished(player, def, x, z) != null;
            }
            if (placed) built++;
        }
        return built;
    }

    /// <summary>
    /// Fells the trees south of a hall, in a fan widening away from it: the parade ground and the ground the camera
    /// looks over it from, so that no crown stands between the two.
    /// </summary>
    private void OpenView(StartArea start)
    {
        var w = Sim.World;
        for (int dz = 2; dz <= 66; dz++)
        {
            int half = 14 + dz * 13 / 20;
            for (int dx = -half; dx <= half; dx++)
            {
                FellAt(start.X + dx, start.Z + dz);
            }
        }
    }

    // The trees and bushes of a column gone, the ground left as it is.
    private void FellAt(int x, int z)
    {
        var w = Sim.World;
        if (!w.InBounds(x, 0, z)) return;
        for (int y = w.SizeY - 1; y >= 0; y--)
        {
            var b = w.Get(x, y, z);
            if (MapEditor.IsTree(b) || BlockInfo.IsBush(b)) w.Set(x, y, z, BlockType.Air);
            else if (BlockInfo.IsSolid(b)) break;
        }
    }

    // Level dry ground with no building on or beside it.
    private bool Clear(int x, int z, int sx, int sz, int level)
    {
        var w = Sim.World;
        if (x < 2 || z < 2 || x + sx >= w.SizeX - 2 || z + sz >= w.SizeZ - 2) return false;
        for (int dz = 0; dz < sz; dz++)
        for (int dx = 0; dx < sx; dx++)
        {
            if (Sim.Buildings.AtColumn(x + dx, z + dz) != null) return false;
            int g = Walk.GroundLevel(w, x + dx, z + dz);
            if (g < 0 || Math.Abs(g - level) > 2 || Sim.Boats.Navigable(x + dx, z + dz)) return false;
        }
        return true;
    }

    /// <summary>What each people draws up before its hall: its soldiers in ranks (<see cref="_court"/>), and those who pass in front (<see cref="_parade"/>).</summary>
    private static readonly (string Unit, int Count)[][] Courts =
    {
        Array.Empty<(string, int)>(),
        new[] { ("spearman", 14), ("archer", 8), ("war_drummer", 2), ("orc_warchief", 1) },
        new[] { ("glade_warden", 10), ("elf_archer", 12), ("druid", 3), ("elf_blademaster", 1) },
        new[] { ("ironshield", 14), ("crossbowman", 8), ("runesmith", 2), ("dwarf_thane", 1) },
        new[] { ("skitterling", 22), ("spitter", 10), ("brood_champion", 1) },
        new[] { ("sprite", 14), ("wisp", 10), ("enchanter", 3), ("thorn_knight", 1) },
        new[] { ("skeleton", 16), ("bone_archer", 8), ("gravecaller", 2), ("death_knight", 1) },
    };

    private static readonly (string Unit, int Count)[][] Parades =
    {
        Array.Empty<(string, int)>(),
        new[] { ("war_mammoth", 1), ("wolf_rider", 6), ("tusker", 3) },
        new[] { ("elder_treant", 1), ("treant", 3) },
        new[] { ("rune_golem", 1) },
        new[] { ("brood_mother", 1), ("burrower", 4) },
        new[] { ("erlking", 1), ("wild_huntsman", 5) },
        new[] { ("bone_colossus", 1), ("grave_rider", 6) },
    };

    private void Muster(int player, StartArea start)
    {
        // The ranks: south of the hall, eleven to a rank two columns apart, the first rank furthest from it.
        int n = 0;
        foreach (var (unit, count) in Courts[player])
            for (int k = 0; k < count; k++, n++)
            {
                int x = start.X - 10 + n % 11 * 2, z = start.Z + 14 - n / 11 * 2;
                int id = Spawn(player, unit, x, z);
                if (id > 0) _court[player].Add(id);
            }
        // Those who pass: off to the west of the ranks, to walk east along their front once their scene starts.
        n = 0;
        foreach (var (unit, count) in Parades[player])
            for (int k = 0; k < count; k++, n++)
            {
                int id = Spawn(player, unit, start.X + Inland(start) * (22 + n / 2 * 3), start.Z + 17 + n % 2 * 3);
                if (id > 0) _parade[player].Add(id);
            }
    }

    // Which way inland lies from a start on the coast: +1 east, -1 west (toward the middle of the map).
    private int Inland(StartArea start) => start.X < Sim.World.SizeX / 2 ? 1 : -1;

    private int Spawn(int player, string unit, int x, int z)
    {
        if (!Sim.World.InBounds(x, 0, z) || Sim.Buildings.AtColumn(x, z) != null) return -1;
        int id = Sim.SpawnUnit(player, unit, x, z);
        if (id > 0) Sim.Units.AutoCast[Sim.Units.IndexOf(id)] = true;
        return id;
    }

    private (int X, int Z) NearestShore(StartArea start)
    {
        // Where the ships are bound: the column they were told to beach at is not kept, so the shore is found as they found it.
        long best = long.MaxValue;
        (int, int) at = (start.X, start.Z);
        foreach (int id in _landing)
        {
            int i = Sim.Units.IndexOf(id);
            if (i < 0) continue;
            int x = Sim.Units.X[i].FloorToInt(), z = Sim.Units.Z[i].FloorToInt();
            // From the ships toward the start, the first column of land.
            for (int k = 0; k <= 128; k++)
            {
                int px = x + (start.X - x) * k / 128, pz = z + (start.Z - z) * k / 128;
                if (Sim.Boats.Navigable(px, pz)) continue;
                long d = (long)(px - start.X) * (px - start.X) + (long)(pz - start.Z) * (pz - start.Z);
                if (d < best) (best, at) = (d, (px, pz));
                break;
            }
            break;
        }
        return at;
    }

    /// <summary>
    /// The field: the most level open ground within reach of the Settlers' start, wide enough for two armies, with the
    /// way from the town to it and on across it running along one of the compass' four ways.
    /// </summary>
    private void PickField()
    {
        var home = StartOf(Settlers);
        long best = long.MaxValue;
        Field = (home.X, home.Z);
        MarchWay = (1, 0);
        foreach (var (wx, wz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
        for (int far = 60; far <= 120; far += 6)
        for (int off = -48; off <= 48; off += 6)
        {
            int cx = home.X + wx * far - wz * off, cz = home.Z + wz * far + wx * off;
            long rough = Roughness(cx, cz, wx, wz);
            if (rough < 0) continue;
            long score = rough + far + Math.Abs(off);
            FieldRoughness = score < best ? rough : FieldRoughness;
            if (score < best) (best, Field, MarchWay) = (score, (cx, cz), (wx, wz));
        }
        // An open field: the woods on it and round it felled, so both armies and the camera's way to them are clear.
        for (int a = -70; a <= 70; a++)
        for (int c = -72; c <= 72; c++)
            FellAt(Field.X + MarchWay.X * a - MarchWay.Z * c, Field.Z + MarchWay.Z * a + MarchWay.X * c);
    }

    // How uneven the ground is over the field round (cx, cz), 64 columns along the march and 28 across; -1 if any of it is
    // water, off the map, built on or near someone's hall.
    private long Roughness(int cx, int cz, int wx, int wz)
    {
        var w = Sim.World;
        int g0 = Walk.GroundLevel(w, cx, cz);
        if (g0 < 0) return -1;
        long rough = 0;
        for (int a = -48; a <= 36; a += 2)
        for (int c = -14; c <= 14; c += 2)
        {
            int x = cx + wx * a - wz * c, z = cz + wz * a + wx * c;
            if (x < 8 || z < 8 || x >= w.SizeX - 8 || z >= w.SizeZ - 8) return -1;
            int g = Walk.GroundLevel(w, x, z);
            if (Sim.Boats.Navigable(x, z) || Sim.Buildings.AtColumn(x, z) != null) return -1;
            // A trunk, or a tree in the way, counts a little (the field's woods are felled): open ground is the better stage.
            if (g < 0) { rough += 2; continue; }
            rough += Math.Abs(g - g0);
            if (w.SurfaceHeight(x, z) > g + 2) rough += 2;
        }
        foreach (var s in Sim.Map.Starts)
            if (Math.Abs(s.X - cx) < 44 && Math.Abs(s.Z - cz) < 44) return -1;
        // No old ruin on it: its stones would stand between the armies.
        foreach (var r in Sim.Ruins.Sites)
        {
            int a = (r.X - cx) * wx + (r.Z - cz) * wz, c = (r.Z - cz) * wx - (r.X - cx) * wz;
            if (a > -56 && a < 44 && Math.Abs(c) < 24) return -1;
        }
        return rough;
    }

    // ---- The direction, tick by tick ----

    /// <summary>
    /// Before each tick of the film: what happens now. The hour is set as each scene starts, and the scenes' orders
    /// given on the ticks they are due.
    /// </summary>
    public void Direct()
    {
        long t = Sim.Tick;
        foreach (var shot in Shots)
        {
            if (t != shot.Start) continue;
            if (t > 0) Sim.Enqueue(t, new SandboxTimeCommand(Settlers, shot.Minute));
            Sim.Enqueue(t, new SandboxWeatherCommand(Settlers, shot.Weather, 24));
            // The peoples: those who pass walk east along the front of the ranks.
            int p = shot.Scene - IntroScene.Orcs + 1;
            if (p >= 1 && p < Factions.Length && _parade[p].Count > 0)
            {
                var start = StartOf(p);
                Sim.Enqueue(t, new MoveCommand(p, Alive(_parade[p]), start.X - Inland(start) * 30, start.Z + 18));
            }
        }

        // While the peoples are shown, the camp goes up and grows into the town.
        var peoples = Shot(IntroScene.Orcs);
        if (t == peoples.Start) Sim.Enqueue(t, new SandboxCheatCommand(Settlers, Settlers, SandboxCheat.InstantBuild, true));
        if (t == peoples.Start + 2 * S && !_townUp)
        {
            _townUp = true;
            var home = StartOf(Settlers);
            TownBuildings = 1 + Grow(Settlers, home, HarbourBuildings) + BuildCity();
            Sim.Enqueue(t, new SandboxCheatCommand(Settlers, Settlers, SandboxCheat.InstantBuild, false));
            Sim.Enqueue(t, new SandboxGoodsCommand(Settlers, Settlers, 400));
            Sim.Enqueue(t, new AutomateAllCommand(Settlers, true));
            // More hands for the town, and the army by its gate, in ranks facing the field.
            for (int k = 0; k < 14; k++) Spawn(Settlers, "worker", home.X - 8 + k % 7 * 3, home.Z + 6 + k / 7 * 2);
            MusterArmies();
        }

        var march = Shot(IntroScene.March);
        var battle = Shot(IntroScene.Battle);
        var (fx, fz) = Field;
        var (wx, wz) = MarchWay;
        // The march: the army steps off a little before its scene, in formation, toward a line past the field's middle, so the two lines meet on it.
        if (t == march.Start - 2 * S)
            Sim.Enqueue(t, new FormationMoveCommand(Settlers, Alive(_army), fx + wx * 8 + wz * 12, fz + wz * 8 - wx * 12, fx + wx * 8 - wz * 12, fz + wz * 8 + wx * 12, Attack: true));
        // The host comes on to meet it.
        if (t == battle.Start - 4 * S)
            Sim.Enqueue(t, new FormationMoveCommand(Orcs, Alive(_host), fx - wx * 8 - wz * 12, fz - wz * 8 + wx * 12, fx - wx * 8 + wz * 12, fz - wz * 8 - wx * 12, Attack: true));
        // The grand spells: the Settlers' meteors on the host's ranks, the Orcs' trolls up under the army's.
        if (t == battle.Start)
        {
            // Both sides' grand spells awake and ready, with the mana for them.
            Sim.Enqueue(t, new SandboxTechCommand(Settlers, Settlers, "grand"));
            Sim.Enqueue(t, new SandboxTechCommand(Settlers, Orcs, "grand"));
        }
        if (t == battle.Start + MeteorsCastAfter) Sim.Enqueue(t, new GrandSpellCommand(Settlers, fx + wx * 7, fz + wz * 7));
        if (t == battle.Start + 6 * S) Sim.Enqueue(t, new GrandSpellCommand(Orcs, fx - wx * 7, fz - wz * 7));

        // The dark power wakes, all at once.
        var dark = Shot(IntroScene.Dark);
        if (t == dark.Start + S) Sim.DarkPower.WakeTo(AwakeningSystem.Stages);
        // Lightning out of a clear night sky onto the Heartscar as it wakes, and again under the title.
        var heart = Focus(IntroScene.Dark);
        for (int k = 0; k < Bolts.Length; k++)
            if (t == dark.Start + Bolts[k].After)
                Sim.Enqueue(t, new SandboxLightningCommand(Settlers, heart.X + Bolts[k].X, heart.Z + Bolts[k].Z));
    }

    // The bolts over the heart: ticks after the dark scene starts, and where from the heart.
    private static readonly (int After, int X, int Z)[] Bolts =
        { (S, 0, 0), (S + 12, -14, 9), (4 * S, 11, -12), (7 * S, -6, -16), (10 * S, 16, 6), (12 * S + 10, -12, -4) };

    private static readonly (string Unit, int Count)[] ArmyUnits =
        { ("knight", 12), ("spearman", 12), ("lancer", 6), ("longbowman", 12), ("battle_mage", 3), ("healer", 2), ("iron_colossus", 1) };

    private static readonly (string Unit, int Count)[] HostUnits =
        { ("spearman", 16), ("giant_rider", 3), ("wolf_rider", 8), ("tusker", 4), ("archer", 10), ("mage", 3), ("war_drummer", 2), ("orc_warchief", 1), ("war_mammoth", 1) };

    private void MusterArmies()
    {
        var (fx, fz) = Field;
        var (wx, wz) = MarchWay;
        Line(Settlers, ArmyUnits, fx - wx * 46, fz - wz * 46, wx, wz, _army);
        Line(Orcs, HostUnits, fx + wx * 34, fz + wz * 34, -wx, -wz, _host);
    }

    // Ranks of twelve across the march, two columns apart, the first rank at (x, z) and the rest behind it.
    private void Line(int player, (string Unit, int Count)[] units, int x, int z, int wx, int wz, List<int> into)
    {
        var faction = Sim.FactionOf(player);
        int n = 0;
        foreach (var (unit, count) in units)
            for (int k = 0; k < count; k++, n++)
            {
                int across = -11 + n % 12 * 2, back = n / 12 * 2;
                int id = Spawn(player, faction.Own(Sim.Content.Unit(unit)).Id, x - wx * back - wz * across, z - wz * back + wx * across);
                if (id > 0) into.Add(id);
            }
    }

    private int[] Alive(List<int> ids)
    {
        var alive = new List<int>();
        foreach (int id in ids)
            if (Sim.Units.IndexOf(id) >= 0) alive.Add(id);
        return alive.ToArray();
    }

    // ---- Where to look ----

    /// <summary>
    /// The block a scene is about, now: its people's hall, the beach, the middle of the marching army, the place
    /// between the two armies, the heart of the land.
    /// </summary>
    public (int X, int Y, int Z) Focus(IntroScene scene)
    {
        switch (scene)
        {
            case IntroScene.Landfall:
                return Middle(_landing) ?? At(Beach.X, Beach.Z);
            case IntroScene.Town:
                return Mountain;
            case IntroScene.March:
                return Middle(_army) ?? At(Field.X, Field.Z);
            case IntroScene.Battle:
            {
                var a = Middle(_army);
                var h = Middle(_host);
                if (a == null || h == null) return a ?? h ?? At(Field.X, Field.Z);
                return ((a.Value.X + h.Value.X) / 2, Math.Max(a.Value.Y, h.Value.Y), (a.Value.Z + h.Value.Z) / 2);
            }
            case IntroScene.Dark:
            case IntroScene.Title:
                return At(Sim.DarkPower.HeartX, Sim.DarkPower.HeartZ);
            default:
            {
                var s = StartOf(scene - IntroScene.Orcs + 1);
                return (s.X, s.Y, s.Z);
            }
        }
    }

    private (int X, int Y, int Z) At(int x, int z) => (x, Math.Max(0, Walk.GroundLevel(Sim.World, x, z)), z);

    private (int X, int Y, int Z)? Middle(List<int> ids)
    {
        long x = 0, y = 0, z = 0;
        int n = 0;
        var u = Sim.Units;
        foreach (int id in ids)
        {
            int i = u.IndexOf(id);
            if (i < 0) continue;
            x += u.X[i].FloorToInt();
            y += u.Y[i];
            z += u.Z[i].FloorToInt();
            n++;
        }
        return n == 0 ? null : ((int)(x / n), (int)(y / n), (int)(z / n));
    }

    /// <summary>The middle of the Orcs' host now (the field's, with none of it left).</summary>
    public (int X, int Y, int Z) HostMiddle() => Middle(_host) ?? At(Field.X, Field.Z);

    /// <summary>How many of the ids are still alive.</summary>
    public int Left(IReadOnlyList<int> ids)
    {
        int n = 0;
        foreach (int id in ids)
            if (Sim.Units.IndexOf(id) >= 0) n++;
        return n;
    }
}
