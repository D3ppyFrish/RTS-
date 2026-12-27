using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Witch covens: three witches round a cauldron in the forest who brew a curse on a player's army near them or else their
/// nearest town; the ritual breaks if they are hurt enough or lose a witch; a cursed army is hexed (weaker blows, slower
/// feet), a cursed town hexes the player's units in it and rots its food; killing the coven lifts every curse.
/// </summary>
public class CovenTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0;

    private static Simulation Flat()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(160, 16, 96, 3));
        sim.Fog = false;
        sim.TestMode = true;
        sim.DayNight = false;
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    private static Lair Coven(Simulation sim, int x, int z, bool now = true)
    {
        var lair = sim.Monsters.Place(sim.Content.Unit("witch"), x, z)!;
        if (now) sim.Monsters.RouseCoven(lair);
        return lair;
    }

    private static CovenDef Def(Lair lair) => lair.Monster.Lair!.Coven!;

    private static int[] Soldiers(Simulation sim, int n, int x, int z) =>
        Enumerable.Range(0, n).Select(k => sim.SpawnUnit(Settlers, "spearman", x + k % 4, z + k / 4)).ToArray();

    [Fact]
    public void CovensKeepTheirCauldronsInTheForest()
    {
        var db = ContentDb.Default;
        var witch = db.Unit("witch");
        Assert.Equal(UnitRole.Monster, witch.Role);
        Assert.True(witch.IsRanged);
        var lair = witch.Lair!;
        Assert.Equal(Biome.Forest, lair.Biome);
        Assert.Equal(3, lair.Pack);
        var def = lair.Coven!;
        Assert.Equal((600 * Tps, 300 * Tps, 160, 20 * Tps, 120), (def.FirstTicks, def.EveryTicks, def.Range, def.CastTicks, def.Break));
        Assert.Equal((120 * Tps, 25, 75, 14, 6), (def.HexTicks, def.Cut, def.Pace, def.Radius, def.Army));
        Assert.Equal((3, 10 * Tps), (def.Rot, def.RotTicks));
        // Its den's prize, for either faction: the hag's charm.
        Assert.True(lair.Den);
        Assert.Same(db.Relic("hag_charm"), lair.PrizeFor(db.Faction("settlers"))!.Relic);
        Assert.Same(db.Relic("hag_charm"), lair.PrizeFor(db.Faction("orcs"))!.Relic);
        Assert.Contains(witch, db.WildMonsters);
        Assert.All(db.WildMonsters.Where(u => u != witch), u => Assert.Null(u.Lair!.Coven));
    }

    [Fact]
    public void ACovenDoesNotGrowOrRaid()
    {
        var files = ContentTests.Files();
        files["units.json"] = files["units.json"].Replace("\"reward\": { \"gold\": 150, \"crystal\": 30, \"food\": 80 }, \"biome\": \"forest\",",
            "\"reward\": { \"gold\": 150, \"crystal\": 30, \"food\": 80 }, \"biome\": \"forest\", \"grow\": 30, \"growTo\": 5,");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.Contains("a witch coven (\"coven\") does not \"grow\""));
    }

    /// <summary>A match on the default map has covens in the forest, away from the starts, with their three witches.</summary>
    [Fact]
    public void TheMapHasCovensInTheForest()
    {
        var sim = new Simulation(1234, RegionGenerator.DefaultSize, RegionGenerator.DefaultHeight, RegionGenerator.DefaultSize);
        sim.SetUpUsualStart();
        var covens = sim.Monsters.Lairs.Where(l => l.Monster.Id == "witch").ToList();
        Assert.NotEmpty(covens);
        Assert.All(covens, l =>
        {
            Assert.Equal(3, l.Pack.Count);
            Assert.Equal(Biome.Forest, sim.Map.BiomeAt(l.X, l.Z));
            Assert.Equal(CovenState.Home, l.Coven);
            Assert.Equal(Def(l).FirstTicks, l.CovenTick);
            foreach (var s in sim.Map.Starts)
                Assert.True(IntMath.Distance(l.X, l.Z, s.X, s.Z) >= MonsterSystem.StartGap); // deep in the forest
        });
    }

    /// <summary>Before its first ritual's time, or with nobody in reach, the coven brews nothing.</summary>
    [Fact]
    public void WithNobodyInReachTheCovenBrewsNothing()
    {
        var sim = Flat();
        var lair = Coven(sim, 30, 48);
        sim.Run(30 * Tps);
        Assert.Equal(CovenState.Home, lair.Coven);
        var late = Flat();
        late.Economy.PlaceFinished(Settlers, late.Content.Building("town_hall"), 120, 44);
        var waiting = Coven(late, 30, 48, now: false);
        late.Run(30 * Tps);
        Assert.Equal(CovenState.Home, waiting.Coven);
        Assert.Equal(0, waiting.Curses);
    }

    /// <summary>
    /// With only a town in reach the coven curses it: its owner hears the brewing at once, the curse lands after the cast,
    /// hexes the owner's units by the storage (weaker blows, slower feet) and rots its food, and lifts when its time is up.
    /// </summary>
    [Fact]
    public void ACurseOnATownHexesItsFolkAndRotsItsFood()
    {
        var sim = Flat();
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 120, 44)!;
        hall.Stock[(int)Good.Food] = 1000;
        int worker = sim.SpawnUnit(Settlers, "worker", 118, 50);
        int far = sim.SpawnUnit(Settlers, "spearman", 60, 10);
        var lair = Coven(sim, 30, 48);
        RunUntil(sim, () => lair.Coven == CovenState.Brewing, 2 * Tps, "the coven brews");
        Assert.False(lair.HexArmy);
        Assert.Equal(hall.Id, lair.HexTarget);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.CurseBrewing && e.Player == Settlers && e.Subject == lair.Id && e.Detail == 0);
        Assert.True(sim.Monsters.BrewsAgainst(lair, Settlers));
        RunUntil(sim, () => lair.Curses == 1, Def(lair).CastTicks + 2 * Tps, "the curse lands");
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.CurseLanded && e.Player == Settlers && e.Detail == -1);
        Assert.True(sim.Monsters.CursesTownOf(lair, Settlers));
        sim.Run(2 * Tps);
        int w = Index(sim, worker);
        Assert.True(sim.Monsters.IsHexed(w));
        Assert.False(sim.Monsters.IsHexed(Index(sim, far)));
        Assert.Equal(75, sim.Monsters.HexedBlow(w, 100));
        Assert.Equal(1, sim.Monsters.HexedBlow(w, 1));
        RunUntil(sim, () => hall.Stock[(int)Good.Food] < 1000, 12 * Tps, "the food rots");
        Assert.Equal(1000 - hall.Stock[(int)Good.Food], lair.Rotted);
        Assert.Equal(30, lair.Rotted);
        RunUntil(sim, () => lair.CurseUntil == 0, Def(lair).HexTicks + 2 * Tps, "the curse wears off");
        Assert.InRange(lair.Rotted, 280, 320);
        sim.Run(MonsterSystem.TownHexTicks + Tps);
        Assert.False(sim.Monsters.IsHexed(Index(sim, worker)));
        Assert.Equal(CovenState.Home, lair.Coven);
    }

    /// <summary>A hexed unit walks slower: three quarters of its pace.</summary>
    [Fact]
    public void AHexedUnitWalksSlower()
    {
        long Walked(bool hex)
        {
            var sim = Flat();
            int id = sim.SpawnUnit(Settlers, "spearman", 20, 40);
            if (hex)
            {
                int i = Index(sim, id);
                (sim.Units.HexUntil[i], sim.Units.HexCut[i], sim.Units.HexPace[i]) = (100000, 25, 75);
            }
            sim.Schedule(0, new MoveCommand(Settlers, new[] { id }, 140, 40));
            sim.Run(10 * Tps);
            return sim.Units.X[Index(sim, id)].FloorToInt() - 20;
        }
        long plain = Walked(false), hexed = Walked(true);
        Assert.InRange(hexed * 100, plain * 65, plain * 85);
    }

    /// <summary>An army of six or more near the coven is cursed rather than the town: every one of them is hexed for the curse's time.</summary>
    [Fact]
    public void ACovenCursesAnArmyThatComesNear()
    {
        var sim = Flat();
        sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 120, 44);
        var men = Soldiers(sim, 8, 60, 46);
        var lair = Coven(sim, 30, 48);
        RunUntil(sim, () => lair.Coven == CovenState.Brewing, 2 * Tps, "the coven brews");
        Assert.True(lair.HexArmy);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.CurseBrewing && e.Detail == 1);
        RunUntil(sim, () => lair.Curses == 1, Def(lair).CastTicks + 2 * Tps, "the curse lands");
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.CurseLanded && e.Player == Settlers && e.Detail == 8);
        Assert.All(men, id => Assert.True(sim.Monsters.IsHexed(Index(sim, id))));
        Assert.Equal(0, lair.CurseUntil);
        Assert.Equal(8, lair.Hexed);
    }

    /// <summary>Hurt enough while they brew, the witches' ritual breaks: no curse lands, and they brew again only after a while.</summary>
    [Fact]
    public void HurtingTheWitchesBreaksTheRitual()
    {
        var sim = Flat();
        sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 120, 44);
        var lair = Coven(sim, 30, 48);
        RunUntil(sim, () => lair.Coven == CovenState.Brewing, 2 * Tps, "the coven brews");
        foreach (int id in lair.Pack) sim.Units.Hp[Index(sim, id)] -= 45; // 135 of the 120 that break it
        RunUntil(sim, () => lair.Coven == CovenState.Home, 2 * Tps, "the ritual breaks");
        Assert.Equal(1, lair.Broken);
        Assert.Equal(0, lair.Curses);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.CurseBroken && e.Player == Settlers && e.Subject == lair.Id);
        Assert.True(lair.CovenTick >= sim.Tick + Def(lair).EveryTicks - 2 * Tps);
        sim.Run(Def(lair).CastTicks + 2 * Tps);
        Assert.Equal(0, lair.Curses);
    }

    /// <summary>A witch killed while they brew breaks the ritual too.</summary>
    [Fact]
    public void KillingAWitchBreaksTheRitual()
    {
        var sim = Flat();
        sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 120, 44);
        var lair = Coven(sim, 30, 48);
        RunUntil(sim, () => lair.Coven == CovenState.Brewing, 2 * Tps, "the coven brews");
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(Settlers, new[] { lair.Pack[0] }, SandboxAction.Kill));
        RunUntil(sim, () => lair.Coven == CovenState.Home, 3 * Tps, "the ritual breaks");
        Assert.Equal(1, lair.Broken);
        Assert.Equal(2, lair.Pack.Count);
    }

    /// <summary>Killing every witch clears the coven and lifts its curses at once, on the town and on the army.</summary>
    [Fact]
    public void KillingTheCovenLiftsItsCurses()
    {
        var sim = Flat();
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 120, 44)!;
        int worker = sim.SpawnUnit(Settlers, "worker", 118, 50);
        var lair = Coven(sim, 30, 48);
        RunUntil(sim, () => lair.Curses == 1, Def(lair).CastTicks + 3 * Tps, "the curse lands");
        sim.Run(2 * Tps);
        Assert.True(sim.Monsters.IsHexed(Index(sim, worker)));
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(Settlers, lair.Pack.ToArray(), SandboxAction.Kill));
        RunUntil(sim, () => lair.Cleared, 3 * Tps, "the coven is cleared");
        Assert.False(sim.Monsters.IsHexed(Index(sim, worker)));
        Assert.Equal(0, lair.CurseUntil);
        Assert.False(sim.Monsters.CursesTownOf(lair, Settlers));
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.CurseLifted && e.Player == Settlers && e.Subject == lair.Id);
        Assert.Equal(hall.Id, sim.Economy.NearestStorage(Settlers, 30, 48)!.Id);
    }

    /// <summary>An army clearing the lairs goes for a coven brewing a curse on its player before a nearer lair, even unseen.</summary>
    [Fact]
    public void AnArmyClearingTheLairsGoesToBreakTheRitualFirst()
    {
        var sim = Flat();
        sim.Fog = true;
        sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 120, 44);
        var men = Soldiers(sim, 4, 96, 46);
        foreach (int id in men) sim.Units.Hp[Index(sim, id)] = 100000;
        sim.Schedule(sim.Tick, new ArmyCommand(Settlers, men, 0));
        sim.Step();
        var army = Assert.Single(sim.Armies.All.Where(a => a.Owner == Settlers));
        var wolves = sim.Monsters.Place(sim.Content.Unit("wolf"), 110, 30)!;
        var lair = Coven(sim, 60, 48);
        sim.Schedule(sim.Tick, new ArmyGoalCommand(Settlers, army.Id, ArmyGoal.ClearLairs, 98, 46, 0, 0));
        RunUntil(sim, () => lair.Coven == CovenState.Brewing, 3 * Tps, "the coven brews");
        RunUntil(sim, () => army.Target == lair.Id, 3 * Tps, "the army goes after the coven");
        Assert.NotEqual(wolves.Id, army.Target);
        RunUntil(sim, () => lair.Coven == CovenState.Home, Def(lair).CastTicks + 2 * Tps, "the ritual is over");
        Assert.Equal(1, lair.Broken);
        Assert.Equal(0, lair.Curses);
    }

    /// <summary>An army defending the towns, with no raid on, marches out to break a coven's ritual near its post.</summary>
    [Fact]
    public void AnArmyDefendingTheTownsMarchesOnACovenBrewingACurse()
    {
        var sim = Flat();
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 120, 44)!;
        var men = Soldiers(sim, 4, 100, 46);
        foreach (int id in men) sim.Units.Hp[Index(sim, id)] = 100000;
        sim.Schedule(sim.Tick, new ArmyCommand(Settlers, men, 0));
        sim.Step();
        var army = Assert.Single(sim.Armies.All.Where(a => a.Owner == Settlers));
        sim.Schedule(sim.Tick, new ArmyGoalCommand(Settlers, army.Id, ArmyGoal.DefendTowns, 100, 46, 0, 0));
        sim.Step();
        var lair = Coven(sim, 40, 48);
        RunUntil(sim, () => lair.Coven == CovenState.Brewing, 3 * Tps, "the coven brews");
        RunUntil(sim, () => army.Target == hall.Id, 3 * Tps, "the army answers");
        RunUntil(sim, () => lair.Coven == CovenState.Home, Def(lair).CastTicks + 2 * Tps, "the ritual is over");
        Assert.Equal(1, lair.Broken);
    }

    /// <summary>A computer player cursed by a coven knows of it and hunts it first.</summary>
    [Fact]
    public void AComputerPlayerHuntsTheCovenThatCursesIt()
    {
        var sim = Flat();
        sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 120, 44);
        var ai = new AiPlayer(Settlers, 1, AiLevel.Normal);
        var lair = Coven(sim, 30, 48);
        RunUntil(sim, () => lair.Coven == CovenState.Brewing, 3 * Tps, "the coven brews");
        ai.Think(sim, c => sim.Schedule(sim.Tick, c));
        Assert.Contains(lair.Id, ai.RaidedBy);
    }

    /// <summary>The same coven and the same inputs give the same state.</summary>
    [Fact]
    public void ACovenIsDeterministic()
    {
        ulong Play()
        {
            var sim = Flat();
            sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 120, 44);
            Soldiers(sim, 7, 70, 40);
            Coven(sim, 30, 48);
            sim.Run(40 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
