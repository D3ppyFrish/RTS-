using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The sealed vaults in the deep caves (see <see cref="RuinSystem.Vaults"/>, <c>RegionGenerator.Vaults.cs</c>): built in
/// the lower level's chambers, holding the finds kept for them, guarded by vault sentinels, known only once found from
/// underground or told of by a ruin's writing, and delved by computer players.
/// </summary>
public class VaultTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Roof = 9;   // the rock laid over the test cave
    private const int Tps = Simulation.TicksPerSecond;
    private const int P0 = 0, P1 = 1;
    private const int VaultX = 48, VaultZ = 48, RuinX = 20, RuinZ = 76;

    private static readonly Lazy<RegionMap> DefaultMap = new(() =>
        RegionGenerator.Generate(1234, RegionGenerator.DefaultSize, RegionGenerator.DefaultHeight, RegionGenerator.DefaultSize));

    // --- The map ---------------------------------------------------------------------------------

    [Fact]
    public void TheDefaultMapHasSealedVaultsInTheLowerDeepCaves()
    {
        var map = DefaultMap.Value;
        var w = map.World;
        int deep = RegionGenerator.DeepLayers(w.SizeY);
        Assert.Equal(4, map.Vaults.Count);
        foreach (var (x, y, z) in map.Vaults)
        {
            // In the lower level, well under the land and far from every start.
            Assert.InRange(y, 2, deep / 2);
            Assert.True(Walk.GroundLevel(w, x, z) > y + 20);
            foreach (var s in map.Starts) Assert.True(IntMath.Distance(x, z, s.X, s.Z) >= 110 * w.SizeX / 512, $"vault at {x},{z} too near a start");
            // A floor of stone brick, open over it to stand on, walls of stone brick round it with one doorway three wide.
            Assert.Equal(BlockType.StoneBrick, w.Get(x, y, z));
            Assert.Equal(BlockType.Air, w.Get(x, y + 1, z));
            Assert.Equal(BlockType.Air, w.Get(x, y + 2, z));
            int r = RegionGenerator.VaultHalf, wall = 0, gaps = 0;
            for (int d = -r; d <= r; d++)
            foreach (var (wx, wz) in new[] { (x + d, z - r), (x + d, z + r), (x - r, z + d), (x + r, z + d) })
            {
                if (w.Get(wx, y + 1, wz) == BlockType.StoneBrick) wall++;
                else gaps++;
            }
            Assert.Equal(3, gaps);
            Assert.Contains(BlockType.Crystal, new[] { w.Get(x - r, y + 1 + RegionGenerator.VaultWall, z - r), w.Get(x + r, y + 1 + RegionGenerator.VaultWall, z + r) });
            // The altar of gold, and the rock round the vault rich with gold and crystal.
            int gold = 0;
            for (int dz = -16; dz <= 16; dz++)
            for (int dx = -16; dx <= 16; dx++)
            for (int dy = 0; dy <= 11; dy++)
                if (w.Get(x + dx, y + dy, z + dz) == BlockType.GoldOre) gold++;
            Assert.True(gold >= 20, $"only {gold} gold ore round the vault at {x},{z}");
        }
        // Spread out over the map.
        for (int a = 0; a < map.Vaults.Count; a++)
        for (int b = a + 1; b < map.Vaults.Count; b++)
            Assert.True(IntMath.Distance(map.Vaults[a].X, map.Vaults[a].Z, map.Vaults[b].X, map.Vaults[b].Z) >= 150 * w.SizeX / 512);
        // No vaults without deep caves.
        Assert.Empty(RegionGenerator.Generate(7, 256, 64, 256).Vaults);
    }

    [Fact]
    public void AVaultsFloorIsReachedOnFootFromTheLand()
    {
        var map = DefaultMap.Value;
        var w = map.World;
        var (x, y, z) = map.Vaults[0];
        // Walk out from the vault's floor until we stand under the open sky.
        var seen = new HashSet<long>();
        var queue = new Queue<(int X, int Y, int Z)>();
        queue.Enqueue((x, y + 1, z));
        seen.Add(((long)x * w.SizeY + y + 1) * w.SizeZ + z);
        bool out_ = false;
        while (queue.Count > 0 && !out_ && seen.Count < 3_000_000)
        {
            var (cx, cy, cz) = queue.Dequeue();
            if (!VisionSystem.Covered(w, cx, cy, cz)) out_ = true;
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int nx = cx + dx, nz = cz + dz;
                if (!w.InBounds(nx, 0, nz) || !Walk.TryStep(w, cx, cz, cy, nx, nz, out int ny)) continue;
                if (seen.Add(((long)nx * w.SizeY + ny) * w.SizeZ + nz)) queue.Enqueue((nx, ny, nz));
            }
        }
        Assert.True(out_, "no way on foot from the vault up to the open");
    }

    [Fact]
    public void TheVaultsAreSavedWithTheMap()
    {
        var map = RegionGenerator.Generate(3, 384, RegionGenerator.DefaultHeight, 384);
        Assert.NotEmpty(map.Vaults);
        using var ms = new MemoryStream();
        map.Save(ms);
        ms.Position = 0;
        var loaded = RegionMap.Load(ms);
        Assert.Equal(map.Vaults, loaded.Vaults);
    }

    [Fact]
    public void OnTheDefaultMapEachVaultHoldsADeepFindAndHasItsSentinels()
    {
        var sim = new Simulation(DefaultMap.Value);
        Assert.Equal(sim.Map.Ruins.Count, sim.Ruins.Sites.Count);
        Assert.Equal(sim.Map.Vaults.Count, sim.Ruins.Vaults.Count);
        Assert.All(sim.Ruins.Sites, r => Assert.False(r.Deep || r.Find!.Deep));
        Assert.All(sim.Ruins.Vaults, v => Assert.True(v.Deep && v.Find!.Deep));
        Assert.Equal(sim.Ruins.Vaults.Count, sim.Ruins.Vaults.Select(v => v.Find!.Id).Distinct().Count());
        Assert.Single(sim.Ruins.Vaults, v => v.Find!.Relic?.Id == "deepking_hammer");
        sim.Ruins.PlaceGuards();
        // Asleep in their niches at first: nothing of theirs in the match, but the vaults count as guarded.
        Assert.DoesNotContain(sim.Monsters.Lairs, l => l.Monster.Lair is { Vault: true });
        foreach (var v in sim.Ruins.Vaults)
        {
            Assert.Equal(RuinSystem.Dormant, v.Guards);
            Assert.True(sim.Ruins.Guarded(v));
            sim.Ruins.Wake(v);
            var lair = sim.Monsters.GetLair(v.Guards)!;
            Assert.Equal("vault_sentinel", lair.Monster.Id);
            Assert.Equal(2, lair.Pack.Count);
            Assert.True(sim.Ruins.Guarded(v));
            foreach (int id in lair.Pack) Assert.InRange(sim.Units.Y[sim.Units.IndexOf(id)], v.Y + 1, v.Y + 2);
        }
    }

    // --- The rules -------------------------------------------------------------------------------

    private static Dictionary<string, string> Files()
    {
        var files = new Dictionary<string, string>();
        foreach (var f in ContentLoader.Files) files[f] = ContentLoader.EmbeddedText(f)!;
        return files;
    }

    /// <summary>
    /// A flat world with a ruin on the land, a stone roof over the middle (a cave), a vault under it and a town hall for
    /// each player. The vault's sentinels are placed when <paramref name="guarded"/>.
    /// </summary>
    private static Simulation WithVault(bool guarded = true)
    {
        var content = ContentLoader.Load(Files());
        var w = TestWorlds.Flat(96, 16, 96, Ground);
        for (int z = 24; z <= 72; z++)
        for (int x = 24; x <= 72; x++)
        {
            w.Set(x, Roof, z, BlockType.Stone);
            w.Set(x, Roof + 1, z, BlockType.Grass);
        }
        var map = new RegionMap(1, w);
        map.Ruins.Add((RuinX, Ground, RuinZ));
        map.Vaults.Add((VaultX, Ground, VaultZ));
        var sim = new Simulation(map, content);
        sim.Economy.PlaceFinished(P0, sim.Content.Building("town_hall"), 6, 6);
        sim.Economy.PlaceFinished(P1, sim.Content.Building("town_hall"), 84, 84);
        if (guarded) sim.Ruins.PlaceGuards();
        return sim;
    }

    private static AncientRuin TheVault(Simulation sim) => sim.Ruins.Vaults[0];

    private static int Spawn(Simulation sim, int owner, string unit, int x, int z) => sim.SpawnUnit(owner, unit, x, z, Ground + 1);

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static void Run(Simulation sim, int ticks)
    {
        for (int t = 0; t < ticks; t++) sim.Step();
    }

    private static int RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return t;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
        return maxTicks;
    }

    [Fact]
    public void AVaultIsNotAnAncientSite()
    {
        var sim = WithVault();
        Assert.Equal(2, sim.Ruins.Ruins.Count);
        Assert.Single(sim.Ruins.Sites);
        Assert.Single(sim.Ruins.Vaults);
        Assert.Equal(1, sim.Ruins.Vaults[0].Index);
        // The column search finds the ruin on the land only; by level, the vault too.
        Assert.Null(sim.Ruins.At(VaultX, VaultZ));
        Assert.Same(TheVault(sim), sim.Ruins.At(VaultX, Ground + 1, VaultZ));
        Assert.Null(sim.Ruins.At(VaultX, Roof + 2, VaultZ));
    }

    [Fact]
    public void AVaultIsUnknownUntilAUnitUndergroundComesNear()
    {
        var sim = WithVault();
        var vault = TheVault(sim);
        Assert.False(sim.Ruins.Knows(P0, vault));
        // A unit on the land over it does not find it.
        sim.SpawnUnit(P0, "spearman", VaultX, VaultZ, Roof + 2);
        Run(sim, 4 * RuinSystem.FindEvery);
        Assert.False(sim.Ruins.Knows(P0, vault));
        // Nor one far off in the cave; one within reach in the cave does.
        int far = Spawn(sim, P0, "spearman", VaultX + RuinSystem.FindReach + 6, VaultZ);
        Run(sim, 4 * RuinSystem.FindEvery);
        Assert.False(sim.Ruins.Knows(P0, vault));
        sim.Units.X[Index(sim, far)] = Fix64.FromInt(VaultX + RuinSystem.FindReach - 2);
        RunUntil(sim, () => sim.Ruins.Knows(P0, vault), 4 * RuinSystem.FindEvery, "the vault found");
        Assert.False(sim.Ruins.Knows(P1, vault));
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.VaultFound && e.Player == P0 && e.Def == vault.Index && e.Detail == 0);
        // The vault's first-time hint is for the finder only.
        var hint = Rts.Sim.Tutorial.Hints.Find("vaults")!;
        Assert.True(Rts.Sim.Tutorial.Hints.Due(sim, P0, hint, out _));
        Assert.False(Rts.Sim.Tutorial.Hints.Due(sim, P1, hint, out _));
    }

    [Fact]
    public void SearchingARuinTellsOfTheNearestVault()
    {
        var sim = WithVault();
        var ruin = sim.Ruins.Sites[0];
        int a = Spawn(sim, P1, "spearman", RuinX, RuinZ - 6);
        sim.Schedule(sim.Tick, new SearchRuinCommand(P1, [a], ruin.Index));
        RunUntil(sim, () => ruin.Searched, 60 * Tps, "the ruin searched");
        Assert.True(sim.Ruins.Knows(P1, TheVault(sim)));
        Assert.False(sim.Ruins.Knows(P0, TheVault(sim)));
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.VaultFound && e.Player == P1 && e.Detail == 1);
    }

    [Fact]
    public void AVaultCannotBeSearchedWhileItsSentinelsStandOrBeforeItIsKnown()
    {
        var sim = WithVault();
        var vault = TheVault(sim);
        int a = Spawn(sim, P0, "knight", VaultX - 2, VaultZ - 12);
        // Not known yet: the order does nothing.
        Assert.False(sim.Ruins.CanUse(P0, vault.Index, [Index(sim, a)]));
        RunUntil(sim, () => sim.Ruins.Knows(P0, vault), 4 * RuinSystem.FindEvery, "the vault found");
        // Known, but guarded.
        Assert.True(sim.Ruins.Guarded(vault));
        Assert.False(sim.Ruins.CanUse(P0, vault.Index, [Index(sim, a)]));
        sim.Schedule(sim.Tick, new SearchRuinCommand(P0, [a], vault.Index));
        Run(sim, 2);
        Assert.Equal(-1, sim.Ruins.Searching(a));
        // The sentinels fall: the vault opens.
        var lair = sim.Monsters.GetLair(vault.Guards)!;
        foreach (int id in lair.Pack.ToList()) sim.Units.Hp[Index(sim, id)] = 0;
        Run(sim, 2);
        Assert.False(sim.Ruins.Guarded(vault));
        Assert.True(sim.Ruins.CanUse(P0, vault.Index, [Index(sim, a)]));
    }

    [Fact]
    public void TheSentinelsSleepUntilAUnitComesNearUnderground()
    {
        var sim = WithVault();
        var vault = TheVault(sim);
        Assert.Equal(RuinSystem.Dormant, vault.Guards);
        // Told of it by a ruin's writing far off: still asleep.
        var ruin = sim.Ruins.Sites[0];
        int a = Spawn(sim, P1, "spearman", RuinX, RuinZ - 6);
        sim.Schedule(sim.Tick, new SearchRuinCommand(P1, [a], ruin.Index));
        RunUntil(sim, () => ruin.Searched, 60 * Tps, "the ruin searched");
        Assert.True(sim.Ruins.Knows(P1, vault));
        Assert.Equal(RuinSystem.Dormant, vault.Guards);
        Assert.DoesNotContain(sim.Monsters.Lairs, l => l.Monster.Lair is { Vault: true });
        // The player who knows of it comes near: they wake, two of them, and stand guard.
        Spawn(sim, P1, "spearman", VaultX, VaultZ - 12);
        RunUntil(sim, () => vault.Guards != RuinSystem.Dormant, 4 * RuinSystem.FindEvery, "the sentinels woken");
        var lair = sim.Monsters.GetLair(vault.Guards)!;
        Assert.Equal("vault_sentinel", lair.Monster.Id);
        Assert.Equal(2, lair.Pack.Count);
        Assert.True(sim.Ruins.Guarded(vault));
    }

    [Fact]
    public void BeatingTheSentinelsAndSearchingTheVaultGivesItsFind()
    {
        var sim = WithVault();
        var vault = TheVault(sim);
        var knights = new List<int>();
        for (int k = 0; k < 4; k++) knights.Add(Spawn(sim, P0, "knight", VaultX - 2 + k, VaultZ - 10));
        RunUntil(sim, () => vault.Guards > 0, 4 * RuinSystem.FindEvery, "the sentinels woken");
        var lair = sim.Monsters.GetLair(vault.Guards)!;
        foreach (int id in lair.Pack) sim.Units.Hp[Index(sim, id)] = 1;
        sim.Schedule(sim.Tick, new AttackMoveCommand(P0, knights.ToArray(), VaultX, VaultZ, Ground + 1));
        RunUntil(sim, () => !sim.Ruins.Guarded(vault), 60 * Tps, "the sentinels beaten");
        Assert.True(sim.Ruins.Knows(P0, vault));
        var store = sim.Economy.NearestStorage(P0, VaultX, VaultZ)!;
        var find = vault.Find!;
        var before = find.Goods.Select(g => store.Stock[(int)g.Good]).ToArray();
        var alive = knights.Where(sim.Units.Exists).ToArray();
        sim.Schedule(sim.Tick, new SearchRuinCommand(P0, alive, vault.Index));
        RunUntil(sim, () => vault.Searched, 60 * Tps, "the vault searched");
        Assert.Equal(P0, vault.SearchedBy);
        for (int k = 0; k < find.Goods.Length; k++)
            Assert.Equal(before[k] + find.Goods[k].Amount, store.Stock[(int)find.Goods[k].Good]);
    }

    [Fact]
    public void AComputerPlayerDelvesAVaultItKnowsOf()
    {
        var sim = WithVault();
        var vault = TheVault(sim);
        var ai = new AiPlayer(P0, 1, AiLevel.Normal);
        var soldiers = new List<int>();
        for (int k = 0; k < 12; k++) soldiers.Add(Spawn(sim, P0, "knight", 10 + k % 4, 14 + k / 4));
        // Told of it (as a ruin's writing would).
        int scout = Spawn(sim, P0, "spearman", VaultX, VaultZ - 10);
        RunUntil(sim, () => sim.Ruins.Knows(P0, vault), 4 * RuinSystem.FindEvery, "the vault found");
        sim.Units.Hp[Index(sim, scout)] = 0;
        // Sent at the match's twelfth minute (tick it on without the AI first), then searched once the sentinels fall.
        while (sim.Tick < AiPlayer.DelveTicks - Tps) sim.Step();
        for (int t = 0; t < 8 * 60 * Tps && !vault.Searched; t++)
        {
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        Assert.True(ai.VaultsSearched == 1 || vault.SearchedBy == P0, $"vault searched by {vault.SearchedBy}; journal: {string.Join(" | ", ai.Journal.Select(j => j.Text).TakeLast(8))}");
        Assert.Equal(P0, vault.SearchedBy);
    }

    [Fact]
    public void HardDelvesOnlyWithAWavesWorthToSpareBesides()
    {
        // The same 12 knights a Normal player delves with: Hard keeps them for a wave.
        var sim = WithVault();
        var vault = TheVault(sim);
        var ai = new AiPlayer(P0, 1, AiLevel.Hard);
        for (int k = 0; k < 12; k++) Spawn(sim, P0, "knight", 10 + k % 4, 14 + k / 4);
        int scout = Spawn(sim, P0, "spearman", VaultX, VaultZ - 10);
        RunUntil(sim, () => sim.Ruins.Knows(P0, vault), 4 * RuinSystem.FindEvery, "the vault found");
        sim.Units.Hp[Index(sim, scout)] = 0;
        while (sim.Tick < AiPlayer.DelveTicks - Tps) sim.Step();
        for (int t = 0; t < 2 * 60 * Tps; t++)
        {
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        Assert.DoesNotContain(ai.Journal, j => j.Text.StartsWith("sends a delving party"));
        Assert.Equal(-1, ai.DelveTarget);
    }

    [Fact]
    public void ContentKeepsTheVaultGuardsAndFindsApart()
    {
        var db = ContentLoader.Load(Files());
        Assert.Single(db.VaultGuards);
        Assert.Equal("vault_sentinel", db.VaultGuards[0].Id);
        Assert.DoesNotContain(db.VaultGuards[0], db.LairMonsters);
        Assert.DoesNotContain(db.VaultGuards[0], db.WildMonsters);
        Assert.DoesNotContain(db.VaultGuards[0], db.CavernMonsters);
        Assert.True(db.RuinFinds.Count(f => f.Deep) >= 4);
        var files = Files();
        files["units.json"] = files["units.json"].Replace("\"vault\": true }", "\"vault\": true, \"biome\": \"hills\" }");
        Assert.Throws<ContentException>(() => ContentLoader.Load(files));
    }
}
