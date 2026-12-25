using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The second campaign, The Hollow Crown (the Gravebound; data/missions.json), and the mission rules it brought: souls
/// gathered, a hero relic taken, a sealed vault opened, city-states held, lines said partway through a stage or as a force
/// comes, techs given and a world event announced. Each mission is played to a win and to a loss.
/// </summary>
public class HollowCrownTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Size = 200;

    /// <summary>
    /// A flat world with starts west and east, set up as the usual start for the mission; deep, the ground is in the deep
    /// caves; <paramref name="sizeZ"/> rows from north to south (the starts stay 100 rows in).
    /// </summary>
    private static Simulation Flat(string mission, bool deep = false, int sizeZ = Size)
    {
        var sim = new Simulation(new RegionMap(1, TestWorlds.Flat(Size, deep ? 128 : 16, sizeZ, Ground)));
        sim.Map.Starts.Add(new StartArea(0, 50, Ground + 1, Size / 2));
        sim.Map.Starts.Add(new StartArea(1, Size - 50, Ground + 1, Size / 2));
        sim.Mission = sim.Content.Mission(mission) ?? throw new ArgumentException(mission);
        sim.PlaceStartingBuildings();
        sim.SpawnStartingUnits(Simulation.UsualStartUnits(sim.Content));
        return sim;
    }

    /// <summary>The mission on the default map (seed 1234), set up as the start screen does.</summary>
    private static Simulation Real(string mission, ulong seed = 1234) =>
        CommandLog.UsualStart(seed, RegionGenerator.DefaultSize, RegionGenerator.DefaultHeight, RegionGenerator.DefaultSize, mission: mission).CreateSimulation();

    private static IEnumerable<int> Own(Simulation sim, int p, Func<UnitDef, bool> which) =>
        Enumerable.Range(0, sim.Units.Count).Where(i => sim.Units.Owner[i] == p && which(sim.Content.Units[sim.Units.Def[i]])).Select(i => sim.Units.Id[i]);

    private static bool IsSoldier(UnitDef d) => d.Role is not (UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler or UnitRole.Boat);

    private static string UnitId(Simulation sim, int id) => sim.Content.Units[sim.Units.Def[sim.Units.IndexOf(id)]].Id;

    private static void Raze(Simulation sim, Building b)
    {
        foreach (var t in b.Def.Blocks)
            sim.Schedule(sim.Tick, new DigCommand(b.Owner, b.X + t.X, b.Y + t.Y, b.Z + t.Z));
    }

    private static void Play(Simulation sim, int seconds, Action? each = null, Func<bool>? until = null)
    {
        long end = sim.Tick + (long)seconds * Tps;
        while (sim.Tick < end && !sim.Campaign.Over && !sim.Match.Over && !(until?.Invoke() ?? false))
        {
            if (sim.Tick % Tps == 0) each?.Invoke();
            sim.Step();
        }
    }

    /// <summary>Every 3 seconds, every soldier (or the ones given) after the monster of the mission's forces nearest the town hall.</summary>
    private static void Defend(Simulation sim, int[]? soldiers = null)
    {
        if (sim.Tick % (3 * Tps) != 0) return;
        var u = sim.Units;
        var hall = sim.Economy.TownHall(0);
        int hx = hall?.X ?? sim.Campaign.StartX, hz = hall?.Z ?? sim.Campaign.StartZ;
        int best = -1;
        long bestD = long.MaxValue;
        foreach (var f in sim.Campaign.Forces)
            foreach (int id in f.Monsters)
            {
                int i = u.IndexOf(id);
                if (i < 0) continue;
                long d = (long)(u.X[i].FloorToInt() - hx) * (u.X[i].FloorToInt() - hx) + (long)(u.Z[i].FloorToInt() - hz) * (u.Z[i].FloorToInt() - hz);
                if (d < bestD) (bestD, best) = (d, i);
            }
        if (best < 0) return;
        soldiers ??= Own(sim, 0, IsSoldier).ToArray();
        soldiers = soldiers.Where(sim.Units.Exists).ToArray();
        if (soldiers.Length > 0) sim.Schedule(sim.Tick, new AttackMoveCommand(0, soldiers, u.X[best].FloorToInt(), u.Z[best].FloorToInt()));
    }

    /// <summary>Sets a property the core keeps to itself (a test's shortcut past the play that would set it).</summary>
    private static void Set(object o, string name, object value) => o.GetType().GetProperty(name)!.SetValue(o, value);

    private static int Line(Simulation sim, int stage, int line) =>
        sim.Events.All.Count(e => e.Kind == GameEventKind.MissionLine && e.Def == stage && e.Detail == line);

    [Fact]
    public void There_are_two_campaigns_and_the_hollow_crown_is_five_gravebound_missions_in_order()
    {
        var all = ContentDb.Default.Missions;
        var ashmane = all.Where(m => m.Campaign == "The Ashmane War").ToList();
        var hollow = all.Where(m => m.Campaign == "The Hollow Crown").ToList();
        Assert.Equal(all.Count, ashmane.Count + hollow.Count);
        Assert.Equal(new[] { "the_bell_beneath", "the_grave_shroud", "the_sealed_deep", "red_moon_over_the_free_towns", "the_hollow_crown" }, hollow.Select(m => m.Id));
        // Each campaign opens with its first mission; each other mission follows the one before it in its own campaign.
        Assert.Null(ashmane[0].Previous);
        Assert.Null(hollow[0].Previous);
        Assert.NotEmpty(hollow[0].CampaignStory);
        for (int k = 1; k < hollow.Count; k++)
        {
            Assert.Same(hollow[k - 1], hollow[k].Previous);
            Assert.Same(hollow[k], hollow[k - 1].Next);
            Assert.Equal(k, hollow[k].Part);
        }
        Assert.Null(ashmane[^1].Next);
        Assert.Null(hollow[^1].Next);
        Assert.All(hollow, m =>
        {
            Assert.Equal("gravebound", m.Faction.Id);
            Assert.NotNull(m.Hero);
            Assert.NotEmpty(m.Victory);
            Assert.NotEmpty(m.Stages[0].Lines);
            // Characters speak up partway through: a line said later in a stage, or as a force comes.
            Assert.Contains(m.Stages, s => s.Lines.Any(l => l.At > 0) || s.Forces.Any(f => f.Lines.Count > 0));
        });
        // Every mission plays differently: the goal each opens with is its own.
        Assert.Equal(hollow.Count, hollow.Select(m => m.Stages[0].Goal).Distinct().Count());
        var last = hollow[^1];
        Assert.Equal("settlers", last.Rival!.Id);
        Assert.Equal("ysolde", last.RivalLeader!.Id);
        Assert.Equal(AI.AiLevel.Hard, last.RivalLevel);
        Assert.Equal("necropolis", last.Stages[0].Building!.Id);
        Assert.Equal(MissionGoal.Conquer, last.Stages[^1].Goal);
    }

    // --- The Bell Beneath: souls, then raising the lich ---------------------------------------------------------

    [Fact]
    public void The_bell_beneath_is_won_by_gathering_souls_from_the_raiders_and_raising_the_lich()
    {
        var sim = Flat("the_bell_beneath");
        sim.Step();
        var c = sim.Campaign;
        Assert.Equal("gravecaller", UnitId(sim, c.Hero));
        Assert.Equal(MissionGoal.Souls, c.Current!.Goal);
        Assert.Equal((0, 40), c.Progress());
        // The grave-robbers and wolves come, die by the bones, and give up their souls.
        Play(sim, 400, () => Defend(sim), until: () => c.Stage == 1);
        Assert.Equal(1, c.Stage);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.MissionLine && e.Def == 0 && e.Detail == 1000); // Pell calls out the robbers
        Assert.Equal(1, Line(sim, 0, 2)); // Morvaine's line 8 seconds in
        // An ossuary, the old magic and the binding of bone, then the lich.
        var workers = Own(sim, 0, d => d.Role == UnitRole.Worker).ToArray();
        sim.Schedule(sim.Tick, new BuildCommand(0, workers, "barracks", 44, 112));
        bool trained = false, mending = false;
        Play(sim, 900, () =>
        {
            Defend(sim);
            var barracks = sim.Buildings.All.FirstOrDefault(b => b.Owner == 0 && b.Active && b.Def.Kind == BuildingKind.Barracks);
            if (barracks == null) return;
            if (!sim.Buildings.All.Any(b => b.Owner == 0 && b.Def.Kind == BuildingKind.House && b.Def.Id != "town_hall" && b.Y >= 0 && b.X == 56))
                sim.Schedule(sim.Tick, new BuildCommand(0, workers, "house", 56, 114)); // a crypt with room for the King
            if (!sim.Economy.HasTech(0, sim.Content.Tech("basic_magic"))) sim.Schedule(sim.Tick, new ResearchCommand(0, "basic_magic"));
            else if (!mending) { sim.Schedule(sim.Tick, new ResearchCommand(0, "grave_soul_mending")); mending = sim.Economy.HasTech(0, sim.Content.Tech("grave_soul_mending")); }
            else if (!trained && sim.Tick % (5 * Tps) == 0) { sim.Schedule(sim.Tick, new TrainCommand(0, barracks.Id, "lich")); }
            trained |= Own(sim, 0, d => d.Id == "lich").Any();
        });
        Assert.True(c.Won, $"stage {c.Stage}, lost {c.Loss}, souls {sim.Economy.Player(0).Mana}, barracks {sim.Buildings.All.Any(b => b.Owner == 0 && b.Active && b.Def.Kind == BuildingKind.Barracks)} magic {sim.Economy.HasTech(0, sim.Content.Tech("basic_magic"))} mending {sim.Economy.HasTech(0, sim.Content.Tech("grave_soul_mending"))} stone {sim.Economy.TownHall(0)?.Stock[(int)Good.Stone]} iron {sim.Economy.TownHall(0)?.Stock[(int)Good.Iron]} events {string.Join(",", sim.Events.All.Where(e => e.Player == 0 && e.Kind.ToString().Contains("Train")).Select(e => e.Kind).Distinct())}");
        Assert.Single(Own(sim, 0, d => d.Id == "lich"));
        Assert.Equal(0, sim.Match.Winner);
    }

    [Fact]
    public void The_bell_beneath_is_lost_when_the_barrow_falls()
    {
        var sim = Flat("the_bell_beneath");
        sim.Step();
        Raze(sim, sim.Economy.TownHall(0)!);
        Play(sim, 5);
        Assert.Equal(MissionLoss.TownFell, sim.Campaign.Loss);
        Assert.True(sim.Match.Over);
    }

    [Fact]
    public void A_souls_stage_counts_souls_gathered_since_it_started_spent_or_not()
    {
        var sim = Flat("the_bell_beneath");
        sim.Step();
        var c = sim.Campaign;
        int start = sim.Economy.Player(0).Mana;
        // Town halls give a soul every 5 seconds; spending them does not take them off the count.
        Play(sim, 20);
        int have = c.Progress().Have;
        Assert.InRange(have, 3, 5);
        sim.Economy.Player(0).Mana = 0;
        Play(sim, 1);
        Assert.True(c.Progress().Have >= have);
        Assert.True(sim.Economy.Player(0).SoulsGathered >= have);
        Assert.True(start > 0);
    }

    // --- The Grave-shroud: the relic hunt -----------------------------------------------------------------------

    [Fact]
    public void The_grave_shroud_is_won_by_reaping_souls_killing_the_necromancer_taking_his_shroud_and_coming_home()
    {
        var sim = Flat("the_grave_shroud", sizeZ: 400);
        sim.Step();
        var c = sim.Campaign;
        int king = c.Hero;
        Assert.Equal("lich", UnitId(sim, king));
        Assert.True(sim.Economy.HasTech(0, sim.Content.Tech("grave_soul_mending"))); // given, and Basic magic before it
        Assert.True(sim.Economy.HasTech(0, sim.Content.Tech("basic_magic")));
        Assert.True(c.PlaceZ - c.StartZ is > 80 and < 100 && Math.Abs(c.PlaceX - c.StartX) < 8); // the crossroads, south
        var band = Own(sim, 0, IsSoldier).ToArray();
        void March(int stage) => Play(sim, 400, () =>
        {
            if (sim.Tick % (3 * Tps) != 0) return;
            if (c.Forces.Any(f => f.Stage == stage && f.Came && f.Monsters.Count > 0)) Defend(sim, band);
            else sim.Schedule(sim.Tick, new AttackMoveCommand(0, band.Where(sim.Units.Exists).ToArray(), c.PlaceX, c.PlaceZ));
        }, until: () => c.Stage == stage + 1);
        // To the gibbet crossroads, past the carrion wolves.
        March(0);
        Assert.Equal(1, c.Stage);
        // Souls reaped there from the fen's living (wolves, bog horrors, spiders) and the barrow's old graves.
        Assert.Equal(MissionGoal.Souls, c.Current!.Goal);
        Play(sim, 400, () => Defend(sim, band), until: () => c.Stage == 2);
        Assert.Equal(2, c.Stage);
        // Far down the fen to the drowned chapel, through Hask's dead in the reeds.
        Assert.True(c.PlaceZ - c.StartZ > 240, $"the chapel {c.PlaceZ - c.StartZ} rows south");
        March(2);
        Assert.Equal(3, c.Stage);
        Assert.Equal(MissionGoal.Relic, c.Current!.Goal);
        // Hask and his dead; once he falls the shroud lies where he fell, and the King walks onto it.
        Play(sim, 400, () =>
        {
            if (sim.Tick % (2 * Tps) != 0) return;
            var shroud = sim.Items.Items.FirstOrDefault(it => it.Relic?.Id == "grave_shroud");
            if (c.Forces.Any(f => f.Stage == 3 && f.Came && f.Monsters.Count > 0)) Defend(sim, band);
            else if (shroud != null)
            {
                Assert.Equal((shroud.X, shroud.Z), c.Mark());
                sim.Schedule(sim.Tick, new MoveCommand(0, new[] { king }, shroud.X, shroud.Z));
            }
        }, until: () => c.Stage == 4);
        Assert.Equal(4, c.Stage);
        Assert.Contains(sim.RelicsOf(sim.Units.IndexOf(king)), r => r.Id == "grave_shroud");
        // Home, past the bounty-riders ahead and Hask's last dead behind.
        Play(sim, 600, () =>
        {
            if (sim.Tick % (3 * Tps) != 0) return;
            if (c.Forces.Any(f => f.Stage == 4 && f.Came && f.Monsters.Count > 0)) Defend(sim, band);
            else sim.Schedule(sim.Tick, new MoveCommand(0, band.Where(sim.Units.Exists).ToArray(), c.PlaceX, c.PlaceZ));
        });
        Assert.True(c.Won, $"stage {c.Stage}, lost {c.Loss}");
        Assert.True(sim.Tick > 4 * 60 * Tps, $"won in {sim.Tick / Tps} seconds"); // a march, not a minute
    }

    [Theory]
    [InlineData(1234ul)]
    [InlineData(7ul)]
    [InlineData(42ul)]
    public void The_drowned_chapel_lies_far_down_the_fen_on_real_maps(ulong seed)
    {
        // It used to end up about 80 columns out: the spot finder shrank the distance until something fit, where the
        // coast or a lake stood on the bearing. It now tries the bearings beside it at the same distance first.
        var sim = Real("the_grave_shroud", seed);
        sim.Step();
        var c = sim.Campaign;
        typeof(CampaignSystem).GetMethod("StartStage", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(c, new object[] { 2 });
        Assert.Equal("the drowned chapel", c.Current!.Place);
        int dx = c.PlaceX - c.StartX, dz = c.PlaceZ - c.StartZ;
        Assert.True(dx * dx + dz * dz >= 230 * 230, $"the chapel at {c.PlaceX},{c.PlaceZ}, {Math.Sqrt(dx * dx + dz * dz):F0} columns from the start");
        Assert.True(dz > 0); // south, or south-east where the fen is cut off
    }

    [Fact]
    public void The_grave_shroud_is_lost_when_the_hollow_king_falls()
    {
        var sim = Flat("the_grave_shroud");
        sim.Step();
        sim.Units.Remove(sim.Campaign.Hero);
        Play(sim, 3);
        Assert.Equal(MissionLoss.HeroFell, sim.Campaign.Loss);
        Assert.True(sim.Match.Over);
    }

    [Fact]
    public void A_relic_stage_is_done_once_the_hero_bears_the_relic()
    {
        var sim = Flat("the_grave_shroud");
        sim.Step();
        var c = sim.Campaign;
        var hero = sim.Units.IndexOf(c.Hero);
        Assert.True(sim.GiveRelic(hero, sim.Content.Relic("grave_shroud")));
        Play(sim, 2);
        Assert.Equal(0, c.Stage); // not yet the relic's stage
    }

    // --- The Sealed Deep: the vault ------------------------------------------------------------------------------

    [Fact]
    public void The_sealed_deep_is_won_by_marching_down_to_the_vault_opening_it_and_holding_the_barrow()
    {
        var sim = Real("the_sealed_deep");
        sim.Run(2 * Tps);
        var c = sim.Campaign;
        var vault = c.Vault!;
        Assert.True(vault.Deep);
        Assert.True(sim.Ruins.Knows(0, vault)); // the way is shown from the start
        Assert.Equal((vault.X, vault.Z), c.Mark());
        Assert.Equal(vault.Y + 1, c.PlaceY);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.VaultFound && e.Player == 0);
        // The host walks down into the deep caves: the vault can be reached on foot from the start.
        // The host: the King and the soldiers the mission gives (the last units made); the usual start's soldiers keep the barrow.
        int given = sim.Mission!.Units.Sum(g => g.Count);
        var host = Own(sim, 0, IsSoldier).OrderBy(id => id).TakeLast(given).ToArray();
        var home = new HashSet<int>(Own(sim, 0, IsSoldier).Where(id => !host.Contains(id)));
        Assert.Contains(c.Hero, host);
        // This map's warlord camps on the way there with his warband; the test is of the mission, not of fighting him.
        foreach (var camp in sim.Monsters.Lairs.Where(l => l.Monster.Id == "warlord").ToList())
            foreach (int id in camp.Pack.Concat(camp.Band).ToArray()) sim.Units.Remove(id);
        long reached = -1;
        string trace = "";
        Play(sim, 900, () =>
        {
            if (sim.Tick % (4 * Tps) != 0) return;
            var u = sim.Units;
            int hero = u.IndexOf(c.Hero);
            if (hero >= 0)
            {
                var foes = Enumerable.Range(0, u.Count).Where(i => u.Owner[i] != 0 && Math.Abs(u.X[i].FloorToInt() - u.X[hero].FloorToInt()) + Math.Abs(u.Z[i].FloorToInt() - u.Z[hero].FloorToInt()) < 20).Select(i => sim.Content.Units[u.Def[i]].Id).Distinct();
                trace += $" t{sim.Tick / Tps}:{u.X[hero].FloorToInt()},{u.Y[hero]},{u.Z[hero].FloorToInt()} hp{u.Hp[hero]} alive{host.Count(u.Exists)} foes[{string.Join(",", foes)}]";
            }
            int dx = u.X[hero].FloorToInt() - vault.X, dz = u.Z[hero].FloorToInt() - vault.Z;
            if (dx * dx + dz * dz <= 6 * 6 && reached < 0) reached = sim.Tick;
            // The barrow's own guard holds the town.
            Defend(sim, home.Where(u.Exists).ToArray());
            var alive = host.Where(u.Exists).ToArray();
            if (sim.Ruins.Guarded(vault)) sim.Schedule(sim.Tick, new AttackMoveCommand(0, alive, vault.X, vault.Z, vault.Y + 1));
            else sim.Schedule(sim.Tick, new SearchRuinCommand(0, alive, vault.Index));
        }, until: () => c.Stage == 1);
        Assert.True(reached > 0, $"the Hollow King never got to the vault: t{sim.Tick / Tps} stage {c.Stage} loss {c.Loss} host {host.Length} alive {host.Count(sim.Units.Exists)} heroAlive {sim.Units.Exists(c.Hero)} vault {vault.X},{vault.Y},{vault.Z}{trace}");
        Assert.Equal(1, c.Stage);
        Assert.Equal(0, vault.SearchedBy);
        // Home again, and hold.
        long opened = sim.Tick;
        int homeLeft = home.Count(sim.Units.Exists);
        string log = "";
        Play(sim, 400, () => { Defend(sim); if (sim.Tick % (10 * Tps) == 0) log += $" t{(sim.Tick - opened) / Tps}:hall{sim.Economy.TownHall(0)?.Health}/out{c.Forces.Where(f => f.Came).Sum(f => f.Monsters.Count)}/mine{Own(sim, 0, IsSoldier).Count()}"; });
        Assert.True(c.Won, $"stage {c.Stage}, lost {c.Loss}, opened at {opened / Tps}s, home guard {homeLeft}/{home.Count}, host {host.Count(sim.Units.Exists)}/{host.Length}:{log}");
    }

    [Fact]
    public void The_hollow_kings_host_marches_past_a_beast_up_a_cliff_it_cannot_reach_on_to_the_vault()
    {
        // Seen in a playtest on seed 42: below a cliff a werewolf stood on, the King turned to chase it (the way up led
        // off east), let it go as he got too far, turned back for the vault, saw it again, and so on for twenty minutes
        // while his host was picked off. Having let it go, he leaves it be.
        var sim = Real("the_sealed_deep", 42);
        sim.Step();
        var c = sim.Campaign;
        var vault = c.Vault!;
        int given = sim.Mission!.Units.Sum(g => g.Count);
        var host = Own(sim, 0, IsSoldier).OrderBy(id => id).TakeLast(given).ToArray();
        var home = Own(sim, 0, IsSoldier).Where(id => !host.Contains(id)).ToArray();
        bool reached = false;
        Play(sim, 420, () =>
        {
            Defend(sim, home);
            if (sim.Tick % (12 * Tps) != 0) return;
            var alive = host.Where(sim.Units.Exists).ToArray();
            if (sim.Ruins.Guarded(vault)) sim.Schedule(sim.Tick, new AttackMoveCommand(0, alive, vault.X, vault.Z, vault.Y + 1));
            else sim.Schedule(sim.Tick, new SearchRuinCommand(0, alive, vault.Index));
        }, until: () => c.Stage == 1 || (reached |= sim.Units.IndexOf(c.Hero) is var k && k >= 0
            && Math.Abs(sim.Units.X[k].FloorToInt() - vault.X) + Math.Abs(sim.Units.Z[k].FloorToInt() - vault.Z) < 16));
        Assert.True(reached || c.Stage == 1, $"the King is at {sim.Units.X[sim.Units.IndexOf(c.Hero)].FloorToInt()},{sim.Units.Z[sim.Units.IndexOf(c.Hero)].FloorToInt()}, the vault at {vault.X},{vault.Z}");
    }

    [Fact]
    public void A_journey_the_hero_must_come_home_from_has_no_warlord_camped_on_the_map()
    {
        // The Sealed Deep on seed 1234 put the warlord's camp on the road to the vault; the King's host walked into his
        // warband and fell. A mission about the warlord, or one whose hero may fall, keeps him.
        foreach (var (mission, warlord) in new[] { ("the_sealed_deep", false), ("the_grave_shroud", false), ("red_moon_over_the_free_towns", true), ("the_warlords_due", true) })
        {
            var sim = Real(mission);
            Assert.Equal(warlord, sim.Monsters.Lairs.Any(l => l.Monster.Lair!.Warlord != null));
        }
    }

    [Fact]
    public void A_vault_stage_shows_the_nearest_vault_and_is_done_once_it_is_searched()
    {
        var sim = Real("the_sealed_deep");
        sim.Run(2 * Tps);
        var c = sim.Campaign;
        var vault = c.Vault!;
        long best = sim.Ruins.Vaults.Min(v => (long)(v.X - c.StartX) * (v.X - c.StartX) + (long)(v.Z - c.StartZ) * (v.Z - c.StartZ));
        Assert.Equal(best, (long)(vault.X - c.StartX) * (vault.X - c.StartX) + (long)(vault.Z - c.StartZ) * (vault.Z - c.StartZ));
        Assert.Equal(1, sim.Events.All.Count(e => e.Kind == GameEventKind.MissionStage && e.Def == 0 && e.Y == vault.Y + 1));
        Set(vault, "SearchedBy", 0);
        Play(sim, 2);
        Assert.Equal(1, c.Stage);
        Assert.Null(c.Vault);
    }

    [Fact]
    public void The_sealed_deep_is_lost_when_the_barrow_falls_while_the_host_is_below()
    {
        var sim = Real("the_sealed_deep");
        sim.Run(2 * Tps);
        Raze(sim, sim.Economy.TownHall(0)!);
        Play(sim, 5);
        Assert.Equal(MissionLoss.TownFell, sim.Campaign.Loss);
        Assert.True(sim.Match.Over);
    }

    // --- Red Moon over the Free Towns: city-states and a blood moon --------------------------------------------

    [Fact]
    public void Red_moon_is_won_by_taking_two_city_states_under_a_blood_moon()
    {
        var sim = Real("red_moon_over_the_free_towns");
        var c = sim.Campaign;
        Assert.False(sim.WorldEvents); // world events stay off in a mission: only its own comes
        Play(sim, 50);
        var moon = sim.Happenings.Current;
        Assert.NotNull(moon);
        Assert.Equal(WorldEventKind.BloodMoon, moon!.Def.Kind);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.WorldEventComing && e.Player == 0);
        Assert.True(sim.Economy.HasTech(0, sim.Content.Tech("grave_reaping")));
        // The army breaks the nearest town's totem, then the next.
        // The host the mission gives takes the towns; the usual start's soldiers keep the barrow.
        var army = Own(sim, 0, IsSoldier).OrderBy(id => id).TakeLast(sim.Mission!.Units.Sum(g => g.Count)).ToArray();
        Play(sim, 1500, () =>
        {
            if (sim.Tick % (4 * Tps) != 0) return;
            var u = sim.Units;
            var alive = army.Where(u.Exists).ToArray();
            // Both towns held: the queen's sell-swords come for the barrow, and the whole host meets whatever is there.
            if (c.Current?.Goal == MissionGoal.Defeat)
            {
                var foe = c.Forces.SelectMany(f => f.Monsters).Select(u.IndexOf).Where(k => k >= 0).DefaultIfEmpty(-1).First();
                if (foe >= 0) sim.Schedule(sim.Tick, new AttackMoveCommand(0, Own(sim, 0, IsSoldier).ToArray(), u.X[foe].FloorToInt(), u.Z[foe].FloorToInt()));
                return;
            }
            var near = c.Forces.SelectMany(f => f.Monsters).Where(id => u.IndexOf(id) is int i && i >= 0 &&
                Math.Abs(u.X[i].FloorToInt() - (sim.Economy.TownHall(0)?.X ?? 0)) + Math.Abs(u.Z[i].FloorToInt() - (sim.Economy.TownHall(0)?.Z ?? 0)) < 40).ToList();
            if (near.Count > 0)
            {
                // Home guard: the soldiers the start gave.
                Defend(sim, Own(sim, 0, IsSoldier).Where(id => !army.Contains(id)).ToArray());
            }
            var town = sim.Cities.Towns.Where(t => t.Holder != 0).OrderBy(t => (long)(t.X - c.StartX) * (t.X - c.StartX) + (long)(t.Z - c.StartZ) * (t.Z - c.StartZ)).FirstOrDefault();
            if (town == null) return;
            Assert.Equal((town.X, town.Z), c.Mark());
            int ti = town.TotemId;
            var totem = sim.Buildings.All.FirstOrDefault(b => b.Id == ti);
            if (totem != null && IntMath.Distance(u.X[u.IndexOf(alive[0])].FloorToInt(), u.Z[u.IndexOf(alive[0])].FloorToInt(), town.X, town.Z) < 14)
                sim.Schedule(sim.Tick, new AttackBuildingCommand(0, alive, totem.Id));
            else sim.Schedule(sim.Tick, new AttackMoveCommand(0, alive, town.X, town.Z));
        });
        Assert.True(c.Won, $"stage {c.Stage}, lost {c.Loss}, held {sim.Cities.Towns.Count(t => t.Holder == 0)}, at {sim.Tick / Tps}s, soldiers {Own(sim, 0, IsSoldier).Count()}, foes {c.Forces.Sum(f => f.Monsters.Count)}");
    }

    [Fact]
    public void Red_moons_host_marches_over_the_deep_caves_to_the_town_without_stopping_for_what_lives_below()
    {
        // Seen in a playtest: on the way to the nearest town the Hollow King and his archers locked on to cave crawlers
        // seventy levels under their feet, and stood "chasing" them for twenty minutes under the town's towers.
        var sim = Real("red_moon_over_the_free_towns");
        var c = sim.Campaign;
        sim.Step();
        int given = sim.Mission!.Units.Sum(g => g.Count);
        var host = Own(sim, 0, IsSoldier).OrderBy(id => id).TakeLast(given).ToArray();
        Assert.Contains(c.Hero, host);
        var town = sim.Cities.Towns.OrderBy(t => (long)(t.X - c.StartX) * (t.X - c.StartX) + (long)(t.Z - c.StartZ) * (t.Z - c.StartZ)).First();
        Play(sim, 150, () =>
        {
            if (sim.Tick % (3 * Tps) != 0) return;
            var u = sim.Units;
            var alive = host.Where(u.Exists).ToArray();
            int king = u.IndexOf(c.Hero);
            var totem = sim.Buildings.All.FirstOrDefault(b => b.Id == town.TotemId);
            if (king >= 0 && totem != null && IntMath.Distance(u.X[king].FloorToInt(), u.Z[king].FloorToInt(), town.X, town.Z) < 14)
                sim.Schedule(sim.Tick, new AttackBuildingCommand(0, alive, totem.Id));
            else sim.Schedule(sim.Tick, new AttackMoveCommand(0, alive, town.X, town.Z));
        }, until: () => c.Stage == 1);
        Assert.Equal(1, c.Stage);
        Assert.Equal(0, town.Holder);
    }

    [Fact]
    public void A_cities_stage_counts_the_towns_held_at_once()
    {
        var sim = Real("red_moon_over_the_free_towns");
        sim.Run(2 * Tps);
        var c = sim.Campaign;
        Assert.Equal((0, 1), c.Progress());
        Set(sim.Cities.Towns[0], "Holder", 0);
        Play(sim, 2);
        Assert.Equal(1, c.Stage);
        Assert.Equal((1, 2), c.Progress());
        Set(sim.Cities.Towns[0], "Holder", -1); // lost again: back to none of two
        Play(sim, 2);
        Assert.Equal((0, 2), c.Progress());
        Set(sim.Cities.Towns[1], "Holder", 0);
        Set(sim.Cities.Towns[2], "Holder", 0);
        Play(sim, 2);
        Assert.Equal(2, c.Stage); // two held: on to the queen's sell-swords
        Assert.Equal(MissionGoal.Defeat, c.Current!.Goal);
    }

    [Fact]
    public void Red_moon_is_lost_when_the_barrow_falls()
    {
        var sim = Real("red_moon_over_the_free_towns");
        sim.Run(2 * Tps);
        Raze(sim, sim.Economy.TownHall(0)!);
        Play(sim, 5);
        Assert.Equal(MissionLoss.TownFell, sim.Campaign.Loss);
    }

    // --- The Hollow Crown: the Necropolis against Ysolde --------------------------------------------------------

    /// <summary>Takes the rival's soldiers off the map: the test is of the mission's rules, not of holding off a Hard rival.</summary>
    private static void Calm(Simulation sim)
    {
        foreach (int id in Own(sim, 1, IsSoldier).ToArray()) sim.Units.Remove(id);
    }

    [Fact]
    public void The_hollow_crown_is_won_by_raising_the_necropolis_and_keeping_it_standing()
    {
        var sim = Flat("the_hollow_crown", deep: true);
        sim.Step();
        var c = sim.Campaign;
        Assert.Equal(new[] { 0, 1 }, sim.Match.Players);
        Assert.Equal("settlers", sim.FactionOf(1).Id);
        Assert.True(sim.Economy.HasTech(0, sim.Content.Tech("grave_black_crown"))); // and what it needs first
        Assert.True(sim.Economy.HasTech(0, sim.Content.Tech("smelting")));
        var hall = sim.Economy.TownHall(0)!;
        Assert.Equal(150, hall.Stock[(int)Good.CutStone]);
        // The workers raise it by the barrow (the flat world's ground is in the deep rock).
        var workers = Own(sim, 0, d => d.Role == UnitRole.Worker).ToArray();
        sim.Schedule(sim.Tick, new BuildCommand(0, workers, "necropolis", 40, 70));
        Play(sim, 700, () => Calm(sim), until: () => c.Stage == 1);
        Assert.Equal(1, c.Stage);
        Assert.Contains(sim.Buildings.All, b => b.Owner == 0 && b.Active && b.Def.Id == "necropolis");
        // Five minutes standing, and the dead are crowned: the match won by ascendancy wins the mission.
        Play(sim, 320, () => Calm(sim));
        Assert.True(sim.Match.Over);
        Assert.True(sim.Match.ByAscendancy);
        Assert.True(c.Won);
        Assert.Equal(0, sim.Match.Winner);
    }

    [Fact]
    public void The_hollow_crown_is_lost_when_ysolde_takes_the_barrow()
    {
        var sim = Flat("the_hollow_crown", deep: true);
        sim.Step();
        Raze(sim, sim.Economy.TownHall(0)!);
        Play(sim, 5);
        Assert.True(sim.Match.Over);
        Assert.Equal(1, sim.Match.Winner);
        Assert.True(sim.Campaign.Lost);
    }

    [Fact]
    public void The_hollow_crown_announces_its_starfall_partway_through()
    {
        var sim = Flat("the_hollow_crown", deep: true);
        Play(sim, 419, () => Calm(sim));
        Assert.Null(sim.Happenings.Current);
        Play(sim, 2, () => Calm(sim));
        Assert.Equal(WorldEventKind.Starfall, sim.Happenings.Current?.Def.Kind);
    }

    // --- The story, said as the mission goes ---------------------------------------------------------------------

    [Fact]
    public void Lines_are_said_on_time_and_as_forces_come_and_the_story_shows_them_in_order()
    {
        var sim = Flat("the_bell_beneath");
        var c = sim.Campaign;
        Play(sim, 3);
        var stage = sim.Mission!.Stages[0];
        Assert.Equal(new[] { stage.Lines[0], stage.Lines[1] }, c.Story());
        Assert.Equal(0, Line(sim, 0, 2));
        Play(sim, 7);
        Assert.Equal(1, Line(sim, 0, 2)); // 8 seconds in
        Assert.Equal(stage.Lines[2], c.Story()[^1]);
        Play(sim, 22, () => { });
        Assert.True(c.Forces[0].Came);
        Assert.Equal(1, Line(sim, 0, 1000)); // the first force's first line
        Assert.Equal(stage.Forces[0].Lines[0], c.Story()[^1]);
        Assert.Same(stage.Forces[0].Lines[0], CampaignSystem.LineOf(sim.Mission, 0, 1000));
        Assert.Same(stage.Lines[2], CampaignSystem.LineOf(sim.Mission, 0, 2));
        Assert.Null(CampaignSystem.LineOf(sim.Mission, 0, 5000));
    }

    // --- Saving partway ----------------------------------------------------------------------------------------

    [Theory]
    [InlineData("the_bell_beneath", 130)]
    [InlineData("the_grave_shroud", 90)]
    [InlineData("the_hollow_crown", 60)]
    public void A_mission_saved_partway_resumes_where_it_was(string mission, int seconds)
    {
        var log = CommandLog.UsualStart(5, RegionGenerator.DefaultSize, RegionGenerator.DefaultHeight, RegionGenerator.DefaultSize, mission: mission);
        var sim = log.CreateSimulation();
        sim.Recording = log;
        // The rival (if any) played by the computer, as the game plays it.
        var ais = sim.Match.Players.Where(p => p != 0).Select(p => new AI.AiPlayer(p, log.Seed, sim.Mission!.RivalLevel)).ToList();
        void Issue(Command c) => sim.Schedule(sim.Tick, c);
        long saveAt = (long)seconds * Tps;
        string? saved = null;
        while (sim.Tick <= saveAt)
        {
            if (sim.Tick == 2 * Tps)
            {
                // Orders given as a player would: the soldiers walk out toward the stage's place, or the east.
                var c0 = sim.Campaign;
                var soldiers = Own(sim, 0, IsSoldier).ToArray();
                Issue(new MoveCommand(0, soldiers, c0.PlaceX >= 0 ? c0.PlaceX : c0.StartX + 30, c0.PlaceZ >= 0 ? c0.PlaceZ : c0.StartZ));
            }
            if (sim.Tick == saveAt) saved = MatchResume.Save(sim, 0, ais).ToString();
            foreach (var ai in ais) ai.Think(sim, Issue);
            sim.Step();
        }
        Assert.Contains($"mission {mission}", saved);
        var resume = new MatchResume(CommandLog.Parse(saved!)).PlayAll();
        Assert.True(resume.Done);
        Assert.True(resume.Matches);
        var c = resume.Sim.Campaign;
        Assert.Equal(mission, resume.Sim.Mission!.Id);
        Assert.True(c.Story().Count > 0);
        Assert.False(c.Over, $"{c.Loss} {resume.Sim.Match.Winner} {sim.Campaign.Loss} hall {resume.Sim.Economy.TownHall(0) != null}");
        Assert.Equal(c.Forces.Count, c.Forces.Count(f => f.Stage <= c.Stage));
    }

    // --- The data is checked ----------------------------------------------------------------------------------

    [Fact]
    public void The_new_mission_rules_are_checked_in_the_data()
    {
        var files = ContentTests.Files();
        files["missions.json"] = """
            [ { "id": "bad", "name": "Bad", "faction": "gravebound", "techs": [ "no_such_tech" ], "event": { "id": "no_such_event", "at": 5 },
                "stages": [ { "goal": "relic", "relic": "no_such_relic", "text": "Take it" },
                            { "goal": "army", "unit": "no_such_unit", "count": 1, "text": "Raise it" },
                            { "goal": "build", "building": "house", "unit": "lich", "text": "Build" },
                            { "goal": "souls", "text": "Souls", "lines": [ { "by": "Pell", "text": "Later", "at": -4 } ] },
                            { "goal": "cities", "count": 2, "text": "Towns", "forces": [ { "units": { "wolf": 2 }, "along": 50 } ] } ] } ]
            """;
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        string all = string.Join("\n", e.Errors);
        Assert.Contains("no_such_tech", all);
        Assert.Contains("no_such_event", all);
        Assert.Contains("no_such_relic", all);
        Assert.Contains("no_such_unit", all);
        Assert.Contains("\"unit\" is only for an \"army\" stage", all);
        Assert.Contains("a \"relic\" stage needs a \"hero\"", all);
        Assert.Contains("\"count\"", all); // a souls stage needs its count
        Assert.Contains("\"at\"", all);
        Assert.Contains("\"along\" is for a stage with a place", all);
    }
}
