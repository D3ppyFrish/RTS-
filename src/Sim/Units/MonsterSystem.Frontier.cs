using System;
using System.Collections.Generic;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>
/// The frontier of a map bigger than the default one (the large and vast maps): the land far from every start, where the
/// wild is strongest and the richest ground lies. A lair whose den is out there is an elder lair, its pack half as big
/// again and its reward doubled; and out there lie motherlodes, mounds of gold ore round a crystal spire, each kept by an
/// elder lair of its own. The default map and smaller ones have no frontier, so they play as they always did.
/// </summary>
public sealed partial class MonsterSystem
{
    /// <summary>The frontier is the land at least this many columns from every start.</summary>
    public const int FrontierGap = 360;
    /// <summary>One motherlode for each this many columns of land beyond the default map's area (2 on the large map, 8 on the vast).</summary>
    public const int MotherlodeArea = 216_000;
    /// <summary>The nearest two motherlodes are to each other (columns).</summary>
    public const int MotherlodeGap = 120;
    /// <summary>Columns from a motherlode's middle to its edge: it is 2 * this + 1 across.</summary>
    public const int MotherlodeHalf = 2;
    /// <summary>Columns from a motherlode to the den of the elder lair that keeps it.</summary>
    public const int KeeperReach = 9;
    /// <summary>How much bigger (percent) an elder lair's pack is than its monster's usual one, rounded up.</summary>
    public const int ElderPercent = 50;
    /// <summary>How much more (percent) clearing an elder lair pays than its monster's usual reward.</summary>
    public const int ElderRewardPercent = 100;
    private const int MotherlodeTries = 6000;

    private readonly List<(int X, int Y, int Z)> _motherlodes = new();

    /// <summary>The motherlodes' middle columns, and the level of the ground at the top of each (see <see cref="PlaceFrontier"/>).</summary>
    public IReadOnlyList<(int X, int Y, int Z)> Motherlodes => _motherlodes;

    /// <summary>True on a map bigger than the default one with starts on it: it has a frontier.</summary>
    public bool HasFrontier =>
        (long)World.SizeX * World.SizeZ > (long)RegionGenerator.DefaultSize * RegionGenerator.DefaultSize && _sim.Map.Starts.Count > 0;

    /// <summary>True if column (x, z) is in the frontier: the map has one and the column is <see cref="FrontierGap"/> from every start.</summary>
    public bool InFrontier(int x, int z) => HasFrontier && NearestStart(x, z) >= FrontierGap;

    /// <summary>Columns from (x, z) to the nearest start, or int.MaxValue with none.</summary>
    public int NearestStart(int x, int z)
    {
        int best = int.MaxValue;
        foreach (var s in _sim.Map.Starts) best = Math.Min(best, IntMath.Distance(x, z, s.X, s.Z));
        return best;
    }

    /// <summary>
    /// True if the <paramref name="n"/>-th lair (from 0) of a monster with <paramref name="perMap"/> lairs a 512 map may have
    /// its den at (x, z): any of those the default map would have, anywhere; those past them on a bigger map only in the
    /// frontier. For the monsters that walk on the towns (necromancers, barrow wights), so a bigger map has more of them
    /// out in the wild, not more by the towns.
    /// </summary>
    private bool FrontierOnly(int n, int perMap, int x, int z) =>
        n < WildCount(perMap, (long)RegionGenerator.DefaultSize * RegionGenerator.DefaultSize) || !HasFrontier || InFrontier(x, z);

    /// <summary>
    /// How many of a raiding monster's <paramref name="count"/> camps are put in reach of the starts (see PlaceWild): all of
    /// them up to the default map's count, and on a bigger map as many as each start would get on the default map with two
    /// sides (rounded up, at least one a start). The rest go out to the frontier.
    /// </summary>
    public static int AimedRaidCamps(int perMap, int count, int starts)
    {
        int usual = WildCount(perMap, (long)RegionGenerator.DefaultSize * RegionGenerator.DefaultSize);
        if (count <= usual) return count;
        return Math.Min(count, starts * Math.Max(1, (usual + 1) / 2));
    }

    /// <summary>
    /// Match setup, last of all (so everything else is where it was before the frontier came): on a map with a frontier,
    /// the motherlodes (each with its keepers' lair) from a random stream of the map's seed, then every lair whose den is
    /// in the frontier made an elder lair (see <see cref="MakeElder"/>). Returns the motherlodes' keepers' lairs.
    /// </summary>
    public List<Lair> PlaceFrontier()
    {
        var keepers = new List<Lair>();
        if (!HasFrontier) return keepers;
        long beyond = (long)World.SizeX * World.SizeZ - (long)RegionGenerator.DefaultSize * RegionGenerator.DefaultSize;
        int want = (int)(beyond / MotherlodeArea);
        var rng = new DeterministicRandom(_sim.Seed ^ 0xF20471E5DEADUL);
        for (int t = 0; t < MotherlodeTries && _motherlodes.Count < want; t++)
        {
            int x = rng.Range(0, World.SizeX), z = rng.Range(0, World.SizeZ);
            int dir = rng.Range(0, 4);
            if (!MotherlodeFits(x, z, out int y)) continue;
            var keeper = KeeperFor(_sim.Map.BiomeAt(x, z), rng);
            // The keepers' den, a little way off the lode on one side (the first side, going round, with room for it).
            Lair? lair = null;
            for (int k = 0; k < 4 && lair == null && keeper != null; k++)
            {
                int d = (dir + k) & 3;
                int kx = x + (d == 0 ? KeeperReach : d == 1 ? -KeeperReach : 0), kz = z + (d == 2 ? KeeperReach : d == 3 ? -KeeperReach : 0);
                if (!World.InBounds(kx, 0, kz) || !SiteFits(kx, kz)) continue;
                int ky = Walk.GroundLevel(World, kx, kz);
                if (ky < 0 || Math.Abs(ky - y) > GuardHeight) continue;
                lair = Place(keeper, kx, kz);
            }
            if (lair == null) continue;
            if (lair.Monster.Lair!.Roam > 0) StartRoaming(lair);
            RaiseMotherlode(x, y, z);
            _motherlodes.Add((x, y + 2, z));
            keepers.Add(lair);
        }
        foreach (var lair in _lairs.ToArray())
            if (!lair.Monster.IsGame && InFrontier(lair.X, lair.Z) && CanBeElder(lair.Monster.Lair!) && OnTheLand(lair)) MakeElder(lair);
        return keepers;
    }

    // Nearly level (a block up or down), dry ground in the frontier, away from every lair, town and other motherlode.
    private bool MotherlodeFits(int x, int z, out int y)
    {
        y = -1;
        int r = MotherlodeHalf + 1;
        if (x < r + 1 || z < r + 1 || x >= World.SizeX - r - 1 || z >= World.SizeZ - r - 1) return false;
        if (!InFrontier(x, z) || !WildSiteFits(x, z)) return false;
        if (_sim.Map.BiomeAt(x, z) is Biome.River or Biome.Beach or Biome.Swamp) return false;
        foreach (var m in _motherlodes)
            if (IntMath.Distance(x, z, m.X, m.Z) < MotherlodeGap) return false;
        y = Walk.GroundLevel(World, x, z);
        if (y < 1) return false;
        for (int dz = -r; dz <= r; dz++)
        for (int dx = -r; dx <= r; dx++)
        {
            int g = Walk.GroundLevel(World, x + dx, z + dz);
            if (Math.Abs(g - y) > 1 || !BlockInfo.IsSolid(World.Get(x + dx, g - 1, z + dz))) return false;
            if (World.Get(x + dx, g - 1, z + dz) is BlockType.Water or BlockType.Lava or BlockType.Bog) return false;
        }
        return true;
    }

    // A monster to keep a motherlode in this biome: one whose lairs are spread over it and that keeps plainly to its den
    // (not a raider, burrower, boss and the like), picked by the stream; the grassland's if the biome has none.
    private UnitDef? KeeperFor(Biome biome, DeterministicRandom rng)
    {
        var fits = new List<UnitDef>();
        foreach (var m in _sim.Content.WildMonsters)
            if (m.Lair is { } def && def.Biome == biome && Plain(def) && !m.IsGame) fits.Add(m);
        if (fits.Count == 0 && biome != Biome.Grassland) return KeeperFor(Biome.Grassland, rng);
        return fits.Count == 0 ? null : fits[rng.Range(0, fits.Count)];
    }

    private static bool Plain(LairDef def) =>
        def.Raid == null && def.Burrow == null && def.Guise == null && def.Rampage == null && def.Sea == null && def.Kraken == null && def.Barrow == null
        && def.Waylay == null && def.Necro == null && def.Coven == null && def.Warlord == null && !def.Pass && !def.Cave && !def.Lurk && !def.Perch && def.Pack > 0;

    // Lairs whose packs work in their own ways (lurkers in pools, the necromancers' risen, warlords' warbands, hollows only
    // marked) stay as they are.
    private static bool CanBeElder(LairDef def) =>
        def.Pack > 0 && !def.Lurk && def.Guise == null && def.Necro == null && def.Warlord == null && def.Sea == null && def.Kraken == null && def.Barrow == null;

    // The den is out on the land, not in a cave or the deep caves under it (their packs keep to their chambers).
    private bool OnTheLand(Lair lair) => Math.Abs(Walk.GroundLevel(World, lair.X, lair.Z) - lair.Y) <= GuardHeight;

    /// <summary>
    /// An elder lair: <see cref="ElderPercent"/> more of its monster join the pack (rounded up, at least one), on the pack's
    /// spots round the den after those taken, and clearing it pays <see cref="ElderRewardPercent"/> more.
    /// </summary>
    private void MakeElder(Lair lair)
    {
        var def = lair.Monster.Lair!;
        lair.Elder = true;
        int extra = Math.Max(1, (def.Pack * ElderPercent + 99) / 100), skip = lair.PackIds.Count, seen = 0, added = 0;
        foreach (var (ox, oz) in PackSpots)
        {
            if (added == extra) break;
            int px = lair.X + ox, pz = lair.Z + oz;
            if (!World.InBounds(px, 0, pz)) continue;
            int py = Walk.GroundLevel(World, px, pz);
            if (py < 0 || Math.Abs(py - lair.Y) > GuardHeight) continue;
            if (seen++ < skip) continue;
            int id = _sim.SpawnUnit(Simulation.WildPlayer, lair.Monster.Id, px, pz, py);
            if (id > 0) { lair.PackIds.Add(id); added++; }
        }
    }

    // The motherlode at (x, z) on ground at level y: a mound five columns across, a block high round its edge and two in the
    // middle, of gold ore over two layers of gold ore in the ground (its top seamed with rock), with a crystal spire three
    // blocks tall in its middle and two shards beside it.
    private void RaiseMotherlode(int x, int y, int z)
    {
        for (int dz = -MotherlodeHalf; dz <= MotherlodeHalf; dz++)
        for (int dx = -MotherlodeHalf; dx <= MotherlodeHalf; dx++)
        {
            int bx = x + dx, bz = z + dz;
            bool corner = Math.Abs(dx) == MotherlodeHalf && Math.Abs(dz) == MotherlodeHalf;
            int top = corner ? y - 1 : Math.Max(Math.Abs(dx), Math.Abs(dz)) == MotherlodeHalf ? y : y + 1;
            for (int by = y - 2; by <= top; by++) World.Set(bx, by, bz, BlockType.GoldOre);
            // Its skin is gold seamed with rock, every other column, so it reads as ore and not a sheet of yellow
            // (the playtest's look); the gold under it is all there.
            if (((dx + dz) & 1) != 0) World.Set(bx, top, bz, BlockType.Stone);
            // Nothing stands in the mound or over it but its own spire.
            for (int by = top + 1; by < World.SizeY && by <= top + 8; by++)
                if (World.Get(bx, by, bz) != BlockType.Air && !(dx == 0 && dz == 0)) World.Set(bx, by, bz, BlockType.Air);
        }
        for (int by = y + 2; by <= y + 4; by++) World.Set(x, by, z, BlockType.Crystal);
        // Two shards beside the spire, so it is a cluster of crystal and not a lone stick.
        World.Set(x + 1, y + 2, z, BlockType.Crystal);
        World.Set(x, y + 2, z - 1, BlockType.Crystal);
    }
}
