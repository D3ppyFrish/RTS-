using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The gargoyles: living stone roosting three to a hilltop on the plinths of a broken watch-post. By day a statue that
/// blades barely chip and hammers break, woken by a foe that comes too close or a blow (and then it takes a while to crack
/// awake); by night it glides down on the easiest prey, stooping to knock it flat; at dawn it flies home and turns to stone,
/// and one caught out by the sun is stone where it is. Clearing a roost opens Gargoyle wardens: gargoyles of your own on
/// your towers.
/// </summary>
public class GargoyleTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0, Orcs = 1;

    private static Simulation Flat(int minute, bool dayNight = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(160, 16, 120, 3));
        sim.Fog = false;
        sim.DayNight = dayNight;
        if (dayNight) sim.DayStart = minute;
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static bool Stone(Simulation sim, int id) => sim.Monsters.IsStone(Index(sim, id));

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    private static string Describe(Simulation sim, int id, Rts.Sim.Economy.Building b)
    {
        int i = Index(sim, id);
        var u = sim.Units;
        return $"at {u.X[i]},{u.Y[i]},{u.Z[i]} order {u.Order[i]} to {u.OrderX[i]},{u.OrderZ[i]} target {u.Target[i]} low {u.Low[i]} ground {sim.Movement.GroundUnder(u.X[i].FloorToInt(), u.Z[i].FloorToInt())} tower {b.X}..{b.MaxX},{b.Z}..{b.MaxZ} y {b.Y}";
    }

    private static Lair Roost(Simulation sim, int x = 40, int z = 60) => sim.Monsters.Place(sim.Content.Unit("gargoyle"), x, z)!;

    [Fact]
    public void GargoylesRoostOnTheHillsAndAreLivingStone()
    {
        var db = ContentDb.Default;
        var g = db.Unit("gargoyle");
        Assert.True(g.Flies);
        Assert.NotNull(g.Stone);
        Assert.Equal((25, 150), (g.Stone!.Blades, g.Stone.Crush));
        Assert.False(g.Bleeds);
        Assert.Equal(Biome.Hills, g.Lair!.Biome);
        Assert.True(g.Lair.Perch);
        Assert.Contains(g, db.WildMonsters);
        Assert.NotEmpty(g.Bounty);
        Assert.Same(db.Relic("gargoyle_heart"), g.Lair.PrizeFor(db.Faction("settlers"))!.Relic);
        Assert.Equal(Discovery.Gargoyles, db.Tech("wall_gargoyles").Discovery);
        Assert.True(db.AnyStone);
    }

    [Fact]
    public void AStoneMonsterMustFly()
    {
        var files = ContentTests.Files();
        files["units.json"] = files["units.json"].Replace("\"flies\": { \"height\": 5, \"low\": 35 },", "");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.Contains("a gargoyle \"flies\""));
    }

    /// <summary>A roost is a stump of an old column with a plinth for each of the three, each gargoyle on its plinth and stone.</summary>
    [Fact]
    public void ARoostPutsAStoneGargoyleOnEachPlinth()
    {
        var sim = Flat(10 * 60);
        var lair = Roost(sim);
        Assert.Equal(3, lair.Pack.Count);
        Assert.Equal(3, lair.Perches.Count);
        Assert.Equal(BlockType.StoneBrick, sim.World.Get(lair.X, lair.Y, lair.Z));
        for (int k = 0; k < 3; k++)
        {
            var (px, py, pz) = lair.Perches[k];
            Assert.Equal(BlockType.StoneBrick, sim.World.Get(px, py - 1, pz));
            int i = Index(sim, lair.Pack[k]);
            Assert.Equal((px, py, pz), (sim.Units.X[i].FloorToInt(), sim.Units.Y[i], sim.Units.Z[i].FloorToInt()));
            Assert.True(Stone(sim, lair.Pack[k]));
        }
        sim.Run(10 * Tps);
        Assert.All(lair.Pack, id => Assert.True(Stone(sim, id)));
    }

    /// <summary>
    /// By day a worker can walk right round the roost; one that steps within a few columns of a gargoyle stirs the whole
    /// roost, which is still stone while it cracks and only then flesh.
    /// </summary>
    [Fact]
    public void ByDayAFoeTooCloseCracksTheRoostAwake()
    {
        var sim = Flat(10 * 60);
        var lair = Roost(sim);
        int worker = sim.SpawnUnit(Settlers, "worker", lair.X + 8, lair.Z);
        sim.Run(3 * Tps);
        Assert.All(lair.Pack, id => Assert.True(Stone(sim, id)));
        Assert.All(lair.Pack, id => Assert.Equal(0, sim.Units.Crack[Index(sim, id)]));

        var (px, _, pz) = lair.Perches[0];
        sim.Schedule(sim.Tick, new MoveCommand(Settlers, new[] { worker }, px + 2, pz));
        RunUntil(sim, () => sim.Units.Crack[Index(sim, lair.Pack[0])] > 0, 10 * Tps, "the roost starts cracking");
        Assert.All(lair.Pack, id => Assert.True(sim.Units.Crack[Index(sim, id)] > 0));
        Assert.All(lair.Pack, id => Assert.True(Stone(sim, id)));
        RunUntil(sim, () => lair.Pack.All(id => !Stone(sim, id)), 4 * Tps, "the roost is awake");
        RunUntil(sim, () => lair.Pack.Any(id => sim.Units.Target[Index(sim, id)] == worker) || Index(sim, worker) < 0, 3 * Tps, "a gargoyle goes for the worker");
    }

    /// <summary>In stone, a spear deals a quarter of its blow and a hammer half again; awake, both deal their usual.</summary>
    [Fact]
    public void BladesChipStoneAndHammersBreakIt()
    {
        var sim = Flat(10 * 60);
        var lair = Roost(sim);
        int g = Index(sim, lair.Pack[0]);
        int spear = Index(sim, sim.SpawnUnit(Settlers, "spearman", 10, 10));
        int iron = Index(sim, sim.SpawnUnit(Orcs, "ironshield", 12, 10));
        var spearDef = sim.Content.Unit("spearman");
        var ironDef = sim.Content.Unit("ironshield");
        int stoneSpear = sim.Combat.Damage(spear, spearDef, g), stoneHammer = sim.Combat.Damage(iron, ironDef, g);
        sim.Units.Stone[g] = 0;
        int fleshSpear = sim.Combat.Damage(spear, spearDef, g), fleshHammer = sim.Combat.Damage(iron, ironDef, g);
        Assert.InRange(stoneSpear, Math.Max(1, fleshSpear * 25 / 100 - 1), fleshSpear * 25 / 100 + 1);
        Assert.InRange(stoneHammer, fleshHammer * 150 / 100 - 1, fleshHammer * 150 / 100 + 1);
    }

    /// <summary>A statue mends: a wounded gargoyle in stone gets its hit points back by the second.</summary>
    [Fact]
    public void StoneMends()
    {
        var sim = Flat(10 * 60);
        var lair = Roost(sim);
        int i = Index(sim, lair.Pack[1]);
        sim.Units.Hp[i] = 60;
        sim.Run(5 * Tps + 1);
        Assert.InRange(sim.Units.Hp[i], 60 + 4 * 4, 60 + 4 * 6);
    }

    /// <summary>
    /// A swordsman standing idle by a stone gargoyle does not pick it to fight (it is a statue to him); a worker, whose pick
    /// breaks stone, does, and wakes the roost.
    /// </summary>
    [Fact]
    public void OnlyThoseWhoBreakStonePickAStatueThemselves()
    {
        var sim = Flat(10 * 60);
        var def = sim.Content.Unit("gargoyle");
        int g = sim.SpawnUnit(Simulation.WildPlayer, "gargoyle", 40, 60);
        int gi = Index(sim, g);
        sim.Units.Stone[gi] = 1; // a lone statue, no roost to stir it
        int spear = sim.SpawnUnit(Settlers, "spearman", 44, 60);
        sim.Run(3 * Tps);
        Assert.Equal(0, sim.Units.Target[Index(sim, spear)]);
        Assert.True(Stone(sim, g));
        // An order still attacks it.
        sim.Schedule(sim.Tick, new AttackCommand(Settlers, new[] { spear }, g));
        RunUntil(sim, () => sim.Units.Hp[Index(sim, g)] < def.MaxHp || sim.Units.Crack[Index(sim, g)] > 0, 10 * Tps, "the ordered spearman strikes it");
    }

    /// <summary>
    /// At nightfall the roost cracks awake one after another and glides down on a worker out in the open; the first blow
    /// from the dive is a stoop that knocks the worker down.
    /// </summary>
    [Fact]
    public void ByNightTheRoostHuntsAndStoopsOnItsPrey()
    {
        var sim = Flat(20 * 60 + 58);
        var lair = Roost(sim);
        int worker = sim.SpawnUnit(Settlers, "worker", lair.X + 50, lair.Z);
        sim.Units.Hp[Index(sim, worker)] = 400; // tough enough to watch the dive land
        RunUntil(sim, () => lair.Pack.Any(id => sim.Units.Crack[Index(sim, id)] > 0), 20 * Tps, "nightfall cracks the roost");
        // One after another.
        var cracks = lair.Pack.Select(id => sim.Units.Crack[Index(sim, id)]).ToArray();
        Assert.Equal(cracks.Distinct().Count(), cracks.Length);
        RunUntil(sim, () => sim.Monsters.Stoops > 0, 40 * Tps, "a gargoyle stoops on the worker");
        int w = Index(sim, worker);
        Assert.True(sim.Units.Stunned[w] > 0);
        Assert.True(sim.Units.Hp[w] < 400);
    }

    /// <summary>
    /// The night ends: the roost flies home to its plinths and turns to stone there; one held far off until the sun is up is
    /// turned to stone where it is, out in the open.
    /// </summary>
    [Fact]
    public void AtDawnTheyGoHomeAndOneCaughtOutIsStranded()
    {
        var sim = Flat(4 * 60 + 50);
        var lair = Roost(sim);
        RunUntil(sim, () => lair.Pack.All(id => !Stone(sim, id)), 10 * Tps, "the roost is awake at night");
        // Pin one far away: an endless order it keeps until the sun is up.
        int far = lair.Pack[2];
        RunUntil(sim, () => sim.Conditions.Part == DayPart.Twilight, 20 * Tps, "dawn");
        var (fx, fz) = (lair.X + 40, lair.Z);
        int fi = Index(sim, far);
        sim.Units.X[fi] = Fix64.FromInt(fx);
        sim.Units.Z[fi] = Fix64.FromInt(fz);
        RunUntil(sim, () => !Stone(sim, lair.Pack[0]) == false && !Stone(sim, lair.Pack[1]) == false, 60 * Tps, "the others home and stone");
        for (int k = 0; k < 2; k++)
        {
            int i = Index(sim, lair.Pack[k]);
            var (px, _, pz) = lair.Perches[k];
            Assert.InRange(sim.Units.X[i].FloorToInt(), px - 1, px + 1);
            Assert.InRange(sim.Units.Z[i].FloorToInt(), pz - 1, pz + 1);
        }
        // Keep the third one off its plinth until the sun is up.
        RunUntil(sim, () =>
        {
            int i = Index(sim, far);
            if (!Stone(sim, far))
            {
                sim.Units.X[i] = Fix64.FromInt(fx);
                sim.Units.Z[i] = Fix64.FromInt(fz);
            }
            return Stone(sim, far);
        }, 120 * Tps, "the sun catches the last one out");
        Assert.Equal(DayPart.Day, sim.Conditions.Part);
        Assert.Equal(1, sim.Monsters.Stranded);
        Assert.True(Math.Abs(sim.Units.X[Index(sim, far)].FloorToInt() - fx) <= 2);
    }

    /// <summary>With day and night off the roost is stone for good unless stirred, and it never hunts.</summary>
    [Fact]
    public void WithoutDayAndNightTheyOnlyGuard()
    {
        var sim = Flat(0, dayNight: false);
        var lair = Roost(sim);
        int worker = sim.SpawnUnit(Settlers, "worker", lair.X + 30, lair.Z);
        sim.Run(30 * Tps);
        Assert.All(lair.Pack, id => Assert.True(Stone(sim, id)));
        Assert.Equal(0, sim.Monsters.Stoops);
        Assert.True(Index(sim, worker) >= 0);
    }

    /// <summary>
    /// Clearing a roost pays its reward and a bounty for each, and opens Gargoyle wardens; researched, a stone gargoyle of
    /// the player's own is carved on each finished tower, which wakes when a foe comes near and falls on it.
    /// </summary>
    [Fact]
    public void ClearingARoostOpensWallGargoylesThatGuardTheTowers()
    {
        var sim = Flat(10 * 60);
        var lair = Roost(sim);
        foreach (int id in lair.Pack) sim.Units.Hp[Index(sim, id)] = 5;
        for (int k = 0; k < 3; k++)
        {
            var band = Enumerable.Range(0, 4).Select(n => sim.SpawnUnit(Settlers, "worker", lair.X - 6 + n, lair.Z - 6 + k * 2)).ToArray();
            sim.Schedule(sim.Tick, new AttackCommand(Settlers, band, lair.Pack[k]));
        }
        RunUntil(sim, () => lair.Cleared, 60 * Tps, "the roost is cleared");
        Assert.Equal(Settlers, lair.ClearedBy);
        Assert.True(sim.Economy.Discovered(Settlers, Discovery.Gargoyles));

        var tech = sim.Content.Tech("wall_gargoyles");
        Assert.NotEqual(ResearchResult.NotDiscovered, sim.Economy.CanResearch(Settlers, tech, checkCost: false));
        var tower = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("watchtower"), 100, 30)!;
        sim.Run(2 * Tps);
        Assert.Empty(sim.Monsters.Wardens);
        sim.Economy.Grant(Settlers, tech);
        RunUntil(sim, () => sim.Monsters.Wardens.Count == 1, 2 * Tps, "a warden is carved");
        int warden = sim.Monsters.WardenOf(tower.Id);
        Assert.True(Stone(sim, warden));
        Assert.Equal(Settlers, sim.Units.Owner[Index(sim, warden)]);
        sim.Run(5 * Tps);
        Assert.True(Stone(sim, warden));

        int foe = sim.SpawnUnit(Orcs, "spearman", 101, 37);
        RunUntil(sim, () => sim.Units.Target[Index(sim, warden)] == foe, 15 * Tps, "the warden wakes and goes for the foe");
        sim.Units.Hp[Index(sim, foe)] = 0;
        RunUntil(sim, () => Stone(sim, warden), 40 * Tps, "the warden goes back to stone on its tower: " + Describe(sim, warden, tower));
        int wi = Index(sim, warden);
        Assert.True(tower.ColumnDistance(sim.Units.X[wi].FloorToInt(), sim.Units.Z[wi].FloorToInt()) <= 1);
    }

    /// <summary>
    /// A computer player's hunting party goes for a gargoyle roost only by day, while it is stone: one that starts at
    /// night sends none at it, one that starts in the morning does.
    /// </summary>
    [Theory]
    [InlineData(21 * 60, false)]
    [InlineData(7 * 60, true)]
    public void ComputerPlayersHuntARoostOnlyByDay(int minute, bool hunts)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(256, 16, 256, 3));
        sim.DayNight = true;
        sim.DayStart = minute;
        sim.Map.Starts.Add(new StartArea(0, 24, 4, 128));
        sim.PlaceStartingBuildings();
        var hall = sim.Economy.TownHall(0)!;
        for (int k = 0; k < 16; k++) sim.SpawnUnit(0, "spearman", 20 + k % 8, hall.MaxZ + 2 + k / 8);
        var roost = Roost(sim, 90, 128);
        var ai = new Rts.Sim.AI.AiPlayer(0, 1, Rts.Sim.AI.AiLevel.Easy);
        bool sent = false;
        for (int t = 0; t < Rts.Sim.AI.AiPlayer.HuntTicks + 30 * Tps && !sent; t++)
        {
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
            sent = ai.HuntPartyIds.Count > 0 && ai.HuntLair == roost.Id;
        }
        Assert.Equal(hunts, sent);
    }
}
