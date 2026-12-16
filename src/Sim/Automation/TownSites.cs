using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Automation;

/// <summary>A good of the land round a town site (see <see cref="TownSites"/>).</summary>
public enum SiteGood : byte
{
    /// <summary>Open level ground for farms and houses.</summary>
    Farmland,
    Wood,
    Stone,
    Iron,
    Coal,
    Gold,
    Crystal,
    Berries,
    Herbs,
    /// <summary>Open water to fish.</summary>
    Fishing,
}

/// <summary>
/// A place for a new town (see <see cref="TownSites"/>): the corner of a town hall's footprint that fits there
/// (<paramref name="X"/>, <paramref name="Z"/>), its score, and the goods round it that count for the most, the
/// best first (open ground last).
/// </summary>
public sealed record TownSite(int X, int Z, int Score, IReadOnlyList<SiteGood> Goods);

/// <summary>
/// Town sites (issue #424): the best places the player knows of for a new town. The player chooses where new towns
/// go (issue #301: the player decides where and why); this reads the ground for them. It only advises: it changes
/// nothing and gives no orders, so it is not part of the match's state.
///
/// A site is scored by the goods within <see cref="Reach"/> columns of its middle, as far as the player knows the
/// ground (with fog of war on, only the columns they have explored): tree columns, bare stone, iron ore, coal,
/// gold and crystal in the top <see cref="Depth"/> blocks of the ground, berry bushes and herb plants, open water
/// and open level ground. Each good counts up to a cap (<see cref="Weights"/>), so one great forest does not beat a
/// mix. The goods within <see cref="Close"/> columns count once more, at half the cap, so a site sits by its goods
/// rather than at the edge of their reach. Distance from the player's own town halls counts against it, beyond
/// <see cref="TownGap"/>.
///
/// A site must hold a town hall, every column of it explored; lie at least <see cref="TownGap"/> columns from each of
/// the player's town halls (finished, a site or a plan), <see cref="RivalGap"/> from every building they know of a
/// player they are not at peace with, and <see cref="LairGap"/> from each lair they have found and not cleared; and
/// keep <see cref="SiteGap"/> columns from the other sites given.
/// </summary>
public static class TownSites
{
    /// <summary>How far round a site's middle its goods count (a square, in columns).</summary>
    public const int Reach = 20;
    /// <summary>How far round a site's middle its goods count once more (see above).</summary>
    public const int Close = 8;
    /// <summary>How many blocks into the ground ore and stone count.</summary>
    public const int Depth = 3;
    /// <summary>The least distance from the player's own town halls: a town reaches 48 columns (see <see cref="AutomationSystem.GovernFar"/>).</summary>
    public const int TownGap = 48;
    /// <summary>The least distance from a building of a rival's the player knows of.</summary>
    public const int RivalGap = 40;
    /// <summary>The least distance from a lair the player has found and not cleared.</summary>
    public const int LairGap = 24;
    /// <summary>The least distance between two sites given.</summary>
    public const int SiteGap = 32;
    /// <summary>The least score a site needs before distance counts against it: more than bare open ground gives (450).</summary>
    public const int MinScore = 600;
    /// <summary>How many sites are given by default.</summary>
    public const int Count = 3;

    /// <summary>Points for each of a good (each column or block of it), and the most of it that counts, by <see cref="SiteGood"/>.</summary>
    public static readonly (int Points, int Cap)[] Weights =
    {
        (1, 300),  // Farmland: open ground columns
        (3, 150),  // Wood: tree columns
        (3, 100),  // Stone: columns with bare stone on top
        (8, 60),   // Iron: ore blocks
        (6, 60),   // Coal: blocks
        (10, 40),  // Gold: ore blocks
        (10, 40),  // Crystal: blocks
        (20, 15),  // Berries: bushes
        (20, 10),  // Herbs: plants
        (2, 100),  // Fishing: open water columns
    };

    /// <summary>A good shows among a site's goods when it gives at least this many points.</summary>
    public const int ShowPoints = 60;

    // Columns are added up in cells of Cell by Cell, and sites are looked at in the middle of each cell.
    private const int Cell = 4;
    private const int Goods = 10;
    // At most this many of the best scored cells (clear of the sites taken) are tried for a town hall that fits.
    private const int Tries = 60;

    /// <summary>The best sites for a new town of <paramref name="player"/>'s, the best first; at most <paramref name="count"/>.</summary>
    public static List<TownSite> Best(Simulation sim, int player, int count = Count)
    {
        var result = new List<TownSite>();
        if (count <= 0) return result;
        var w = sim.World;
        int cellsX = w.SizeX / Cell, cellsZ = w.SizeZ / Cell;
        if (cellsX == 0 || cellsZ == 0) return result;
        bool fog = sim.Fog;

        // What each cell holds, good by good.
        var cells = new int[Goods, cellsX * cellsZ];
        for (int z = 0; z < cellsZ * Cell; z++)
        for (int x = 0; x < cellsX * Cell; x++)
        {
            if (fog && sim.Vision.At(player, x, z) == Sight.Unseen) continue;
            Column(w, x, z, cells, x / Cell + z / Cell * cellsX);
        }

        // Summed up so a square of cells adds up at once: sum[g, (cx, cz)] holds every cell below and left of it.
        int px = cellsX + 1;
        var sum = new int[Goods, px * (cellsZ + 1)];
        for (int g = 0; g < Goods; g++)
        for (int cz = 0; cz < cellsZ; cz++)
        for (int cx = 0; cx < cellsX; cx++)
            sum[g, cx + 1 + (cz + 1) * px] = cells[g, cx + cz * cellsX] + sum[g, cx + (cz + 1) * px]
                + sum[g, cx + 1 + cz * px] - sum[g, cx + cz * px];

        // What the player must keep away from.
        var halls = new List<(int X, int Z)>();
        var rivals = new List<(int X, int Z)>();
        foreach (var b in sim.Buildings.All)
        {
            int mx = b.X + b.Def.SizeX / 2, mz = b.Z + b.Def.SizeZ / 2;
            if (b.Owner == player)
            {
                if (b.Def.Kind == BuildingKind.TownHall) halls.Add((mx, mz));
                continue;
            }
            if (b.Owner == Simulation.WildPlayer || !sim.Truces.Hostile(player, b.Owner)) continue;
            if (fog && (sim.Vision.At(player, mx, mz) == Sight.Unseen || sim.Vision.HiddenFrom(player, b))) continue;
            rivals.Add((mx, mz));
        }
        var lairs = new List<(int X, int Z)>();
        foreach (var l in sim.Monsters.Lairs)
            if (!l.Cleared && (!fog || sim.Vision.At(player, l.X, l.Z) != Sight.Unseen)) lairs.Add((l.X, l.Z));

        // Every cell's score, the best first.
        int r = Reach / Cell, rc = Close / Cell;
        int Sum(int g, int cx, int cz, int rad)
        {
            int x0 = Math.Max(0, cx - rad), z0 = Math.Max(0, cz - rad), x1 = Math.Min(cellsX, cx + rad + 1), z1 = Math.Min(cellsZ, cz + rad + 1);
            return sum[g, x1 + z1 * px] - sum[g, x0 + z1 * px] - sum[g, x1 + z0 * px] + sum[g, x0 + z0 * px];
        }
        var scored = new List<(int Score, int Cell, int Raw)>();
        for (int cz = 0; cz < cellsZ; cz++)
        for (int cx = 0; cx < cellsX; cx++)
        {
            int mx = cx * Cell + Cell / 2, mz = cz * Cell + Cell / 2;
            if (fog && sim.Vision.At(player, mx, mz) == Sight.Unseen) continue;
            if (Near(halls, mx, mz, TownGap) || Near(rivals, mx, mz, RivalGap) || Near(lairs, mx, mz, LairGap)) continue;
            int raw = 0;
            for (int g = 0; g < Goods; g++) raw += Points(g, Sum(g, cx, cz, r)) + Points(g, Sum(g, cx, cz, rc), half: true);
            if (raw < MinScore) continue;
            scored.Add((Farther(raw, halls, mx, mz), cx + cz * cellsX, raw));
        }
        scored.Sort((a, b) => a.Score != b.Score ? b.Score.CompareTo(a.Score) : a.Cell.CompareTo(b.Cell));

        var hall = sim.Content.Building("town_hall");
        var taken = new List<(int X, int Z)>();
        int tries = 0;
        for (int k = 0; k < scored.Count && tries < Tries && result.Count < count; k++)
        {
            var (score, cell, _) = scored[k];
            int cx = cell % cellsX, cz = cell / cellsX;
            int mx = cx * Cell + Cell / 2, mz = cz * Cell + Cell / 2;
            if (Near(taken, mx, mz, SiteGap)) continue;
            tries++;
            if (!Fit(sim, player, hall, mx, mz, fog, out int hx, out int hz)) continue;
            // Where the hall fits, it must still keep its distances.
            int fx = hx + hall.SizeX / 2, fz = hz + hall.SizeZ / 2;
            if (Near(halls, fx, fz, TownGap) || Near(rivals, fx, fz, RivalGap) || Near(lairs, fx, fz, LairGap) || Near(taken, fx, fz, SiteGap)) continue;
            taken.Add((fx, fz));
            var shown = new List<(int Points, SiteGood Good)>();
            for (int g = 0; g < Goods; g++)
            {
                int p = Points(g, Sum(g, cx, cz, r));
                if (p >= ShowPoints) shown.Add((p, (SiteGood)g));
            }
            // Open ground is everywhere: it is named after the goods that are not, the best first.
            shown.Sort((a, b) => (a.Good == SiteGood.Farmland) != (b.Good == SiteGood.Farmland) ? (a.Good == SiteGood.Farmland ? 1 : -1)
                : a.Points != b.Points ? b.Points.CompareTo(a.Points) : a.Good.CompareTo(b.Good));
            var goods = new List<SiteGood>();
            foreach (var s in shown) goods.Add(s.Good);
            result.Add(new TownSite(hx, hz, score, goods));
        }
        return result;
    }

    /// <summary>A good's name as the game shows it.</summary>
    public static string Name(SiteGood g) => g switch
    {
        SiteGood.Farmland => "farmland",
        SiteGood.Wood => "wood",
        SiteGood.Stone => "stone",
        SiteGood.Iron => "iron",
        SiteGood.Coal => "coal",
        SiteGood.Gold => "gold",
        SiteGood.Crystal => "crystal",
        SiteGood.Berries => "berries",
        SiteGood.Herbs => "herbs",
        _ => "fishing",
    };

    /// <summary>The site's goods as the game shows them, at most three, the best first: "iron, wood and stone".</summary>
    public static string Describe(TownSite site)
    {
        int n = Math.Min(3, site.Goods.Count);
        if (n == 0) return "a mix of goods";
        var names = new string[n];
        for (int i = 0; i < n; i++) names[i] = Name(site.Goods[i]);
        return n == 1 ? names[0] : string.Join(", ", names, 0, n - 1) + " and " + names[n - 1];
    }

    /// <summary>What column (x, z) holds, added to cell <paramref name="cell"/>.</summary>
    private static void Column(VoxelWorld w, int x, int z, int[,] cells, int cell)
    {
        bool tree = false;
        for (int y = w.SizeY - 1; y >= 0; y--)
        {
            var b = w.Get(x, y, z);
            if (b == BlockType.Air || BlockInfo.IsLeaves(b)) continue;
            if (BlockInfo.IsTrunk(b)) { tree = true; continue; }
            if (b == BlockType.BerryBush) { cells[(int)SiteGood.Berries, cell]++; continue; }
            if (b == BlockType.Herb) { cells[(int)SiteGood.Herbs, cell]++; continue; }
            if (b == BlockType.Water)
            {
                if (!tree) cells[(int)SiteGood.Fishing, cell]++;
                break;
            }
            // Under a building or a road there is nothing to be had.
            if (BlockInfo.IsBuilt(b)) break;
            if (tree) cells[(int)SiteGood.Wood, cell]++;
            else if (b is BlockType.Grass or BlockType.Soil) cells[(int)SiteGood.Farmland, cell]++;
            if (b is BlockType.Stone or BlockType.LooseRock or BlockType.Scree) cells[(int)SiteGood.Stone, cell]++;
            for (int d = 0; d < Depth && y - d >= 0; d++)
            {
                switch (w.Get(x, y - d, z))
                {
                    case BlockType.IronOre: cells[(int)SiteGood.Iron, cell]++; break;
                    case BlockType.Coal: cells[(int)SiteGood.Coal, cell]++; break;
                    case BlockType.GoldOre: cells[(int)SiteGood.Gold, cell]++; break;
                    case BlockType.Crystal: cells[(int)SiteGood.Crystal, cell]++; break;
                }
            }
            break;
        }
    }

    private static int Points(int good, int amount, bool half = false) =>
        Weights[good].Points * Math.Min(amount, half ? Weights[good].Cap / 2 : Weights[good].Cap);

    // The score with distance counting against it: halved 200 columns beyond the town gap from the nearest hall.
    private static int Farther(int raw, List<(int X, int Z)> halls, int x, int z)
    {
        if (halls.Count == 0) return raw;
        int near = int.MaxValue;
        foreach (var h in halls) near = Math.Min(near, Math.Max(Math.Abs(h.X - x), Math.Abs(h.Z - z)));
        int beyond = Math.Max(0, near - TownGap);
        return (int)((long)raw * 200 / (200 + beyond));
    }

    private static bool Near(List<(int X, int Z)> spots, int x, int z, int gap)
    {
        foreach (var s in spots)
            if (Math.Abs(s.X - x) < gap && Math.Abs(s.Z - z) < gap) return true;
        return false;
    }

    // A town hall's corner near the middle (mx, mz) where it fits on ground the player has explored, the nearest first.
    private static bool Fit(Simulation sim, int player, BuildingDef hall, int mx, int mz, bool fog, out int hx, out int hz)
    {
        for (int ring = 0; ring <= 6; ring += 2)
        for (int dz = -ring; dz <= ring; dz += 2)
        for (int dx = -ring; dx <= ring; dx += 2)
        {
            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != ring) continue;
            hx = mx + dx - hall.SizeX / 2;
            hz = mz + dz - hall.SizeZ / 2;
            if (sim.Economy.CanPlace(player, hall, hx, hz, out _, checkPlayer: false) != PlaceResult.Ok) continue;
            if (fog && !Explored(sim, player, hx, hz, hall)) continue;
            return true;
        }
        hx = hz = -1;
        return false;
    }

    private static bool Explored(Simulation sim, int player, int x, int z, BuildingDef def)
    {
        for (int cz = z; cz < z + def.SizeZ; cz++)
        for (int cx = x; cx < x + def.SizeX; cx++)
            if (sim.Vision.At(player, cx, cz) == Sight.Unseen) return false;
        return true;
    }
}
