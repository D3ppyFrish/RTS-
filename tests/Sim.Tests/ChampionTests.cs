using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The champions (see "Champions" in docs/rules.md): a melee hero for each faction that had none it could send into a
/// duel, so that every faction has a hero that duels. Each is one of a kind, trained at its faction's barracks once its
/// first war tech is in, and the computer players train it as they do the swamp king.
/// </summary>
public class ChampionTests
{
    private const int Ground = 3;
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;

    /// <summary>Each champion: its faction, the building that trains it and the tech it needs.</summary>
    public static readonly (string Id, string Faction, string At, string Tech)[] Champions =
    {
        ("orc_warchief", "orcs", "barracks", "orc_war_drums"),
        ("brood_champion", "deepfolk", "brood_chamber", "deep_chitin"),
        ("elf_blademaster", "elves", "barracks", "elf_thornwood"),
        ("dwarf_thane", "dwarves", "barracks", "dwarf_grudges"),
        ("thorn_knight", "fey", "barracks", "fey_wild_hunt"),
        ("death_knight", "gravebound", "barracks", "grave_reaping"),
    };

    public static IEnumerable<object[]> ChampionIds => Champions.Select(c => new object[] { c.Id });

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    /// <summary>True if a unit of this type can fight a duel (CombatSystem.CanDuel): a hero that fights hand to hand.</summary>
    private static bool Duels(UnitDef d) =>
        d.Hero && !d.IsRanged && !d.Flies && !d.IsBoat && !d.Machine && d.Role is not (UnitRole.Worker or UnitRole.Caster);

    [Fact]
    public void EveryFactionHasAHeroThatDuels()
    {
        var db = ContentDb.Default;
        foreach (var f in db.Factions)
            Assert.True(db.Units.Any(d => d.Faction == f && Duels(d)), $"{f.Id} has a hero that duels");
    }

    [Theory]
    [MemberData(nameof(ChampionIds))]
    public void EachChampionIsAMeleeHeroWithSkillsAtEveryLevel(string id)
    {
        var db = ContentDb.Default;
        var (_, faction, at, tech) = Champions.Single(c => c.Id == id);
        var d = db.Unit(id);
        Assert.True(Duels(d));
        Assert.True(d.OneOfAKind);
        Assert.Equal(faction, d.Faction?.Id);
        Assert.Contains(id, db.Building(at).Trains);
        Assert.Equal(new[] { tech }, d.Requires.Select(t => t.Id));
        Assert.True(d.Rally > Fix64.Zero);
        for (int level = 2; level <= 4; level++)
            Assert.True(db.HeroSkills.Count(s => s.Hero == d && s.Level == level) >= 2, $"{id}: two skills to pick from at level {level}");
    }

    [Theory]
    [MemberData(nameof(ChampionIds))]
    public void EachChampionIsTrainedAfterItsTechOneAtATime(string id)
    {
        var (_, faction, at, tech) = Champions.Single(c => c.Id == id);
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.SetFaction(0, faction);
        var hall = Place(sim, 0, "town_hall", 10, 10);
        foreach (var g in new[] { Good.Food, Good.Wood, Good.Stone, Good.Iron }) hall.Stock[(int)g] = 1000;
        sim.Economy.Player(0).Mana = 1000;
        var barracks = Place(sim, 0, at, 24, 10);
        var champion = sim.Content.Unit(id);
        Assert.False(sim.Economy.Unlocked(0, champion));
        sim.Schedule(0, new TrainCommand(0, barracks.Id, id));
        sim.Step();
        Assert.Empty(barracks.Queue);

        sim.Economy.Grant(0, sim.Content.Tech(tech));
        sim.Schedule(sim.Tick, new TrainCommand(0, barracks.Id, id));
        sim.Schedule(sim.Tick, new TrainCommand(0, barracks.Id, id)); // one of a kind
        sim.Step();
        Assert.Single(barracks.Queue);
        for (int t = 0; t < 60 * Tps && barracks.Queue.Count > 0; t++) sim.Step();
        Assert.True(sim.Evolution.HasHero(0, champion));
        sim.Schedule(sim.Tick, new TrainCommand(0, barracks.Id, id));
        sim.Step();
        Assert.Empty(barracks.Queue); // while one lives
    }

    /// <summary>Any two champions of rival factions that meet, bold, call each other out and fight a duel.</summary>
    [Fact]
    public void RivalChampionsMeetingInAFightDuel()
    {
        var ids = Champions.Select(c => c.Id).Append("marshal").Append("swamp_king").Append("master_ninja").ToArray();
        for (int k = 0; k < ids.Length; k++)
        {
            string a = ids[k], b = ids[(k + 1) % ids.Length];
            var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
            sim.Fog = false;
            sim.DayNight = false;
            sim.SetFaction(0, sim.Content.Unit(a).Faction!.Id);
            sim.SetFaction(1, sim.Content.Unit(b).Faction!.Id);
            int x = sim.SpawnUnit(0, a, 20, 30, Stand);
            int y = sim.SpawnUnit(1, b, 26, 30, Stand);
            sim.Schedule(sim.Tick, new HeroBoldnessCommand(0, new[] { x }, HeroBoldness.Bold));
            sim.Schedule(sim.Tick, new HeroBoldnessCommand(1, new[] { y }, HeroBoldness.Bold));
            for (int t = 0; t < 5 * Tps && sim.Combat.Duels.Count == 0; t++) sim.Step();
            var d = Assert.Single(sim.Combat.Duels);
            Assert.Equal(new[] { x, y }.OrderBy(v => v), new[] { d.A, d.B }.OrderBy(v => v));
        }
    }

    /// <summary>A hero calls out a rival hero across the fight, not only blade to blade (CombatSystem.ChallengeRadius), and the two meet in the ring.</summary>
    [Fact]
    public void AHeroCallsOutARivalAcrossTheFight()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.Fog = false;
        sim.DayNight = false;
        sim.SetFaction(0, "orcs");
        sim.SetFaction(1, "dwarves");
        int x = sim.SpawnUnit(0, "orc_warchief", 16, 30, Stand);
        int y = sim.SpawnUnit(1, "dwarf_thane", 32, 30, Stand); // 16 columns off
        sim.Schedule(sim.Tick, new HeroBoldnessCommand(0, new[] { x }, HeroBoldness.Bold));
        sim.Schedule(sim.Tick, new HeroBoldnessCommand(1, new[] { y }, HeroBoldness.Bold));
        sim.Schedule(sim.Tick, new AttackCommand(0, new[] { x }, y));
        // Within a second, before the warchief has walked to within 10 columns.
        for (int t = 0; t < Tps && sim.Combat.Duels.Count == 0; t++) sim.Step();
        Assert.Single(sim.Combat.Duels);
        for (int t = 0; t < 6 * Tps; t++) sim.Step();
        int a = sim.Units.IndexOf(x), b = sim.Units.IndexOf(y);
        if (a >= 0 && b >= 0) Assert.True(Fix64.Abs(sim.Units.X[a] - sim.Units.X[b]) <= Fix64.FromInt(3), "the two met");
    }

    /// <summary>
    /// A computer player's wave takes its melee hero along even when it stands furthest back, where the soldiers left at home
    /// are picked from (AiPlayer.LeadsWave), so rival heroes meet in the fighting.
    /// </summary>
    [Theory]
    [InlineData(AiLevel.Normal)]
    public void AComputerWaveTakesItsChampionAlong(AiLevel level)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, Ground));
        sim.SetFaction(1, "orcs");
        sim.Map.Starts.Add(new StartArea(0, 24, Ground + 1, 64));
        sim.Map.Starts.Add(new StartArea(1, 100, Ground + 1, 64));
        sim.PlaceStartingBuildings();
        for (int k = 0; k < 16; k++) sim.SpawnUnit(1, "spearman", 90 + k % 8, 56 + k / 8, Stand);
        int chief = sim.SpawnUnit(1, "orc_warchief", 116, 76, Stand); // well back: the furthest from the enemy
        var ai = new AiPlayer(1, 7, level);
        bool Out()
        {
            for (int t = 0; t < 20 * 60 * Tps; t++)
            {
                if (ai.Waves > 0) return true;
                ai.Think(sim, c => sim.Schedule(sim.Tick, c));
                sim.Step();
            }
            return false;
        }
        Assert.True(Out(), "a wave sets out");
        Assert.Contains(chief, ai.Wave);
    }

    /// <summary>A Hard computer player of each champion's faction, with its barracks and the tech, trains the champion once.</summary>
    [Theory]
    [MemberData(nameof(ChampionIds))]
    public void AHardComputerPlayerTrainsItsChampionOnceItCan(string id)
    {
        var (_, faction, at, tech) = Champions.Single(c => c.Id == id);
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, Ground));
        sim.SetFaction(0, faction);
        sim.Map.Starts.Add(new StartArea(0, 24, Ground + 1, 64));
        sim.Map.Starts.Add(new StartArea(1, 104, Ground + 1, 64));
        sim.PlaceStartingBuildings();
        var hall = sim.Economy.TownHall(0)!;
        foreach (var g in new[] { Good.Food, Good.Wood, Good.Stone, Good.Iron }) hall.Stock[(int)g] = 2000;
        sim.Economy.Player(0).Mana = 1000;
        Place(sim, 0, at, 24, 80);
        var champion = sim.Content.Unit(id);
        var ai = new AiPlayer(0, 1, AiLevel.Hard);
        var log = new List<Command>();
        void Think(int ticks)
        {
            for (int t = 0; t < ticks; t++)
            {
                ai.Think(sim, c =>
                {
                    log.Add(c);
                    sim.Schedule(sim.Tick, c);
                });
                sim.Step();
            }
        }
        sim.Economy.Grant(0, sim.Content.Tech(tech));
        Think(80 * Tps);
        Assert.True(sim.Evolution.HasHero(0, champion), $"{id} trained");
        Assert.Single(log, c => c is TrainCommand t && t.Unit == id);
    }
    /// <summary>
    /// Each champion (and the swamp king) is paid for in goods a town has from its first days: food, wood and stone, not iron,
    /// which needs Smelting and came so late that computer Orcs, Elves and Fey often never had the iron for theirs (issue #613).
    /// </summary>
    [Theory]
    [MemberData(nameof(ChampionIds))]
    [InlineData("swamp_king")]
    public void EachChampionCostsOnlyWhatATownHasWithoutSmelting(string id)
    {
        var def = ContentDb.Default.Unit(id);
        var basic = new[] { Good.Food, Good.Wood, Good.Stone };
        Assert.NotEmpty(def.Cost);
        foreach (var c in def.Cost) Assert.Contains(c.Good, basic);
    }

    /// <summary>
    /// A computer player sends no champion on a hunting party: it is kept for the waves and the town's defence, where it meets
    /// the rival's heroes (issue #613: swamp kings fell at bandit camps before they ever met the blademaster).
    /// </summary>
    [Theory]
    [InlineData(AiLevel.Normal)]
    [InlineData(AiLevel.Hard)]
    public void AComputerPlayerKeepsItsChampionOutOfHuntingParties(AiLevel level)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(256, 16, 256, Ground));
        sim.SetFaction(0, "orcs");
        sim.Map.Starts.Add(new StartArea(0, 24, Stand, 128));
        sim.PlaceStartingBuildings();
        var hall = sim.Economy.TownHall(0)!;
        for (int k = 0; k < 10; k++) sim.SpawnUnit(0, "spearman", 20 + k % 8, hall.MaxZ + 2 + k / 8, Stand);
        // The champion stands nearest the den: picked first, were it not kept back.
        int chief = sim.SpawnUnit(0, "orc_warchief", 30, hall.MaxZ + 6, Stand);
        var lair = sim.Monsters.Place(sim.Content.Unit("boar"), 60, 200) ?? throw new InvalidOperationException("no ground for the den");
        var ai = new AiPlayer(0, 1, level);
        bool sent = false;
        for (int t = 0; t < AiPlayer.HuntTicks + 30 * Tps && !sent; t++)
        {
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
            sent = ai.HuntPartyIds.Count > 0;
        }
        Assert.True(sent, "a hunting party sets out");
        Assert.Equal(lair.Id, ai.HuntLair);
        Assert.DoesNotContain(chief, ai.HuntPartyIds);
    }
    /// <summary>
    /// A hero fighting on its own goes to meet a rival hero it sees further off than the challenge radius, within
    /// <see cref="CombatSystem.SeekRadius"/>, and calls it out once near (issue #613); one further off still it lets be.
    /// </summary>
    [Theory]
    [InlineData(34, true)]
    [InlineData(CombatSystem.SeekRadius + 8, false)]
    public void AHeroGoesToMeetARivalHeroItSeesAcrossTheField(int apart, bool meets)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 64, Ground));
        sim.Fog = false;
        sim.DayNight = false;
        sim.SetFaction(0, "orcs");
        sim.SetFaction(1, "elves");
        int x = sim.SpawnUnit(0, "orc_warchief", 20, 30, Stand);
        int y = sim.SpawnUnit(1, "elf_blademaster", 20 + apart, 30, Stand);
        sim.Schedule(sim.Tick, new HeroBoldnessCommand(0, new[] { x }, HeroBoldness.Bold));
        sim.Schedule(sim.Tick, new HeroBoldnessCommand(1, new[] { y }, HeroBoldness.Bold));
        for (int t = 0; t < 20 * Tps && sim.Combat.DuelsFought == 0; t++) sim.Step();
        if (!meets)
        {
            Assert.Equal(0, sim.Combat.DuelsFought);
            Assert.Equal(0, sim.Combat.DuelSeeks);
            return;
        }
        Assert.True(sim.Combat.DuelSeeks > 0, "a hero set out to meet the other");
        Assert.Equal(1, sim.Combat.DuelsFought);
    }
    /// <summary>
    /// A computer player that can train its champion but has not the goods for it saves up: it trains no soldier that would
    /// spend what the champion still needs, then trains the champion once the goods are in (issue #613: Orcs with War drums
    /// spent every log on soldiers and went whole matches without their warchief).
    /// </summary>
    [Theory]
    [InlineData(AiLevel.Normal)]
    [InlineData(AiLevel.Hard)]
    public void AComputerPlayerSavesUpForItsChampion(AiLevel level)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, Ground));
        sim.SetFaction(0, "orcs");
        sim.Map.Starts.Add(new StartArea(0, 24, Stand, 64));
        sim.Map.Starts.Add(new StartArea(1, 104, Stand, 64));
        sim.PlaceStartingBuildings();
        var hall = sim.Economy.TownHall(0)!;
        foreach (var g in new[] { Good.Food, Good.Stone, Good.Iron }) hall.Stock[(int)g] = 2000;
        hall.Stock[(int)Good.Wood] = 0;
        Place(sim, 0, "barracks", 24, 80);
        sim.Economy.Grant(0, sim.Content.Tech("orc_war_drums"));
        var chief = sim.Content.Unit("orc_warchief");
        var ai = new AiPlayer(0, 1, level);
        var log = new List<Command>();
        void Think(int ticks)
        {
            for (int t = 0; t < ticks; t++)
            {
                ai.Think(sim, c =>
                {
                    log.Add(c);
                    sim.Schedule(sim.Tick, c);
                });
                sim.Step();
            }
        }
        Think(20 * Tps);
        Assert.Same(chief, ai.SavingUpFor(sim));
        Assert.DoesNotContain(log, c => c is TrainCommand t && sim.Content.Unit(t.Unit).Cost.Any(g => g.Good == Good.Wood));
        hall.Stock[(int)Good.Wood] = 500;
        Think(40 * Tps);
        Assert.True(sim.Evolution.HasHero(0, chief), "the warchief trained");
        Assert.Null(ai.SavingUpFor(sim));
    }
}
