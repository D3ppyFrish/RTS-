using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The warlord: a named raider chief in a war camp who musters a warband, hunts a rival, runs home when beaten and comes
/// back stronger, ready for the troops that beat him, until he is cornered and killed for a bounty.
/// </summary>
public class WarlordTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0;

    private static Simulation Flat()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(200, 16, 96, 3));
        sim.Fog = false;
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

    private static int Warlord(Lair lair) => lair.Pack[0];

    [Fact]
    public void TheWarlordKeepsAWarCampInTheGrassland()
    {
        var db = ContentDb.Default;
        var lord = db.Unit("warlord");
        Assert.Equal(UnitRole.Monster, lord.Role);
        var lair = lord.Lair!;
        Assert.Equal(Biome.Grassland, lair.Biome);
        Assert.Equal(1, lair.Pack);
        Assert.Equal("war_camp", lair.Totem!.Id);
        var war = lair.Warlord!;
        Assert.Equal((1200 * Tps, 150 * Tps, 30 * Tps, 6, 3, 15), (war.FirstTicks, war.RestTicks, war.MusterTicks, war.Band, war.Grow, war.Most));
        Assert.Equal((30, 3, 300 * Tps, 35, 10, 50), (war.Flee, war.Escapes, war.GiveUpTicks, war.Prepared, war.Hardened, war.Bounty));
        Assert.Same(db.Relic("warlord_crown"), war.Relic);
        Assert.Equal(new[] { "marauder", "marauder_shield", "marauder_pike", "marauder_bow" }, new[] { war.Axe.Id, war.Shield.Id, war.Pike.Id, war.Bow.Id });
        Assert.Same(war.Shield, war.Against(WarbandFoe.Ranged));
        Assert.Same(war.Pike, war.Against(WarbandFoe.Riders));
        Assert.Same(war.Bow, war.Against(WarbandFoe.Foot));
        Assert.Equal(3, war.Chiefs.Count);
        Assert.Equal(new[] { WarlordPrey.Stragglers, WarlordPrey.Army, WarlordPrey.Town }, war.Chiefs.Select(c => c.Prey));
        foreach (var c in war.Chiefs)
            foreach (var m in Enum.GetValues<WarlordMoment>()) Assert.NotEmpty(c.Taunts[(int)m]);
        // Only one warlord's camp, whatever the map's size.
        Assert.Equal(1, lair.Count);
        Assert.Equal(WarbandFoe.Riders, MonsterSystem.FoeOf(db.Unit("rider")));
        Assert.Equal(WarbandFoe.Ranged, MonsterSystem.FoeOf(db.Unit("archer")));
        Assert.Equal(WarbandFoe.Ranged, MonsterSystem.FoeOf(db.Unit("mage")));
        Assert.Equal(WarbandFoe.Foot, MonsterSystem.FoeOf(db.Unit("knight")));
    }

    [Fact]
    public void AWarlordWithNoChiefsDoesNotLoad()
    {
        var files = ContentTests.Files();
        int at = files["units.json"].IndexOf("\"chiefs\": [", StringComparison.Ordinal);
        int end = files["units.json"].IndexOf("] } },\n    \"boss\"", at, StringComparison.Ordinal); // the chiefs' end, then the warlord's and the lair's
        files["units.json"] = files["units.json"][..at] + "\"chiefs\": [" + files["units.json"][end..];
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.Contains("needs \"chiefs\""));
    }

    [Fact]
    public void TheWarlordMustersAWarbandAndHuntsTheNearestTown()
    {
        var sim = Flat();
        var near = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 20, 40)!;
        sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 20, 80);
        var lair = sim.Monsters.Place(sim.Content.Unit("warlord"), 150, 48)!;
        int lord = Warlord(lair);
        Assert.Same(sim.Content.Relic("warlord_crown"), sim.RelicOf(Index(sim, lord)));
        Assert.Equal(800 + 50, sim.Units.Hp[Index(sim, lord)]);
        Assert.Equal(3, lair.Band.Count);
        Assert.NotNull(MonsterSystem.ChiefOf(lair));
        Assert.Equal(WarlordState.Mustering, lair.Warlord);

        sim.Run(300 * Tps);
        Assert.Equal(6, lair.Band.Count); // mustered up to his first warband, no more
        Assert.Equal(WarlordState.Mustering, lair.Warlord);
        RunUntil(sim, () => lair.Warlord == WarlordState.Hunting, (1200 - 300 + 10) * Tps, "the warlord sets out");
        Assert.Equal(Settlers, lair.Rival);
        var taunt = Assert.Single(sim.Events.All, ev => ev.Kind == GameEventKind.WarlordTaunt);
        Assert.Equal((Settlers, lair.Id, (int)WarlordMoment.Hunt), (taunt.Player, taunt.Subject, taunt.Detail / 100));
        Assert.StartsWith(MonsterSystem.ChiefOf(lair)!.FullName + ":", sim.Monsters.TauntText(taunt));

        // He makes for the rival's town with his warband by him.
        int x0 = sim.Units.X[Index(sim, lord)].FloorToInt();
        sim.Run(20 * Tps);
        Assert.True(sim.Units.X[Index(sim, lord)].FloorToInt() < x0 - 20);
        Assert.All(lair.Band, id => Assert.InRange(Math.Abs(sim.Units.X[Index(sim, id)].FloorToInt() - sim.Units.X[Index(sim, lord)].FloorToInt()), 0, 12));
        Assert.True(near.Owner == Settlers);
    }

    /// <summary>
    /// Hurt to his flee mark he runs home, and gets away: he is harder to hurt, his warband grows and is ready for the troops
    /// that struck it most, his new recruits are the ones trained against them, and he hunts whoever beat him.
    /// </summary>
    [Fact]
    public void BeatenHeRunsHomeAndComesBackReadyForWhatBeatHim()
    {
        var sim = Flat();
        sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 20, 40);
        sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 20, 80);
        var lair = sim.Monsters.Place(sim.Content.Unit("warlord"), 150, 48)!;
        sim.Monsters.RouseWarlord(lair);
        RunUntil(sim, () => lair.Warlord == WarlordState.Hunting, (MonsterSystem.RouseSeconds + 2) * Tps, "the warlord sets out");
        sim.Run(5 * Tps);
        int lord = Index(sim, Warlord(lair));
        // Player 1's riders gave him a beating.
        lair.Tally[(int)WarbandFoe.Riders] = 30;
        lair.Tally[(int)WarbandFoe.Foot] = 5;
        sim.Units.Hp[lord] = sim.MaxHpOf(lord) / 5;
        int rider = sim.SpawnUnit(1, "rider", sim.Units.X[lord].FloorToInt() - 3, sim.Units.Z[lord].FloorToInt());
        RunUntil(sim, () => lair.Warlord == WarlordState.Fleeing, 3 * Tps, "the warlord runs");
        Assert.Contains(sim.Events.All, ev => ev.Kind == GameEventKind.WarlordTaunt && ev.Detail / 100 == (int)WarlordMoment.Flee);
        sim.Units.Hp[Index(sim, rider)] = 0; // out of the way: he gets home
        RunUntil(sim, () => lair.Warlord == WarlordState.Mustering, 60 * Tps, "the warlord gets home");
        Assert.Equal(1, lair.Escapes);
        Assert.Equal(WarbandFoe.Riders, lair.Prepared);
        Assert.Equal(1, lair.Rival); // whoever hurt him last
        Assert.Contains(sim.Events.All, ev => ev.Kind == GameEventKind.WarlordTaunt && ev.Detail / 100 == (int)WarlordMoment.Escaped && ev.Player == 1);
        Assert.Equal(9, MonsterSystem.WarbandCap(lair, lair.Monster.Lair!.Warlord!));

        // Riders hurt him and his warband far less now, and his new pikemen strike riders harder.
        int knight = sim.SpawnUnit(1, "knight", 10, 10);
        rider = sim.SpawnUnit(1, "rider", 12, 10);
        lord = Index(sim, Warlord(lair));
        var riderDef = sim.Content.Unit("rider");
        var knightDef = sim.Content.Unit("knight");
        Assert.Equal(-(10 + 35), sim.Monsters.WarbandEdge(Index(sim, rider), riderDef, lord, sim.Content.Unit("warlord")));
        Assert.Equal(-10, sim.Monsters.WarbandEdge(Index(sim, knight), knightDef, lord, sim.Content.Unit("warlord")));
        int before = lair.Band.Count;
        RunUntil(sim, () => lair.Band.Count >= before + 2, 70 * Tps, "new recruits join");
        var pike = sim.Content.Unit("marauder_pike");
        Assert.Contains(lair.Band, id => sim.Units.Def[Index(sim, id)] == pike.Index);
        int p = Index(sim, lair.Band.First(id => sim.Units.Def[Index(sim, id)] == pike.Index));
        Assert.Equal(MonsterSystem.TrainedEdge, sim.Monsters.WarbandEdge(p, pike, Index(sim, rider), riderDef));
        Assert.Equal(0, sim.Monsters.WarbandEdge(p, pike, Index(sim, knight), knightDef));

        // His next hunt goes after player 1, and he says he is ready for their riders.
        RunUntil(sim, () => lair.Warlord == WarlordState.Hunting, 200 * Tps, "the warlord sets out again");
        var back = sim.Events.All.Last(ev => ev.Kind == GameEventKind.WarlordTaunt);
        Assert.Equal((1, (int)WarlordMoment.Return), (back.Player, back.Detail / 100));
        Assert.Contains("riders", sim.Monsters.TauntText(back));
    }

    [Fact]
    public void HitsOnHisWarbandAreCountedByWhatStruckThem()
    {
        var sim = Flat();
        var lair = sim.Monsters.Place(sim.Content.Unit("warlord"), 100, 48)!;
        int m = Index(sim, lair.Band[0]);
        sim.SpawnUnit(Settlers, "archer", sim.Units.X[m].FloorToInt() - 5, sim.Units.Z[m].FloorToInt());
        RunUntil(sim, () => lair.Tally[(int)WarbandFoe.Ranged] > 0, 20 * Tps, "a shot on the warband is counted");
        Assert.Equal(Settlers, lair.HurtBy);
    }

    /// <summary>With his camp knocked down he has nowhere to run: hurt, he makes a last stand, and killed he pays his bounty.</summary>
    [Fact]
    public void WithHisCampDownHeIsCorneredAndKilledForHisBounty()
    {
        var sim = Flat();
        sim.TestMode = true;
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 20, 40)!;
        var lair = sim.Monsters.Place(sim.Content.Unit("warlord"), 150, 48)!;
        sim.Monsters.RouseWarlord(lair);
        RunUntil(sim, () => lair.Warlord == WarlordState.Hunting, (MonsterSystem.RouseSeconds + 2) * Tps, "the warlord sets out");
        // The camp goes down.
        for (int k = 0; k < 40 && !sim.Monsters.TotemDown(lair); k++)
        {
            sim.Schedule(sim.Tick, new SandboxDamageCommand(Settlers, lair.X, lair.Z, 100000));
            sim.Step();
        }
        Assert.True(sim.Monsters.TotemDown(lair));
        Assert.False(lair.Cleared); // knocking the camp down does not clear it: only killing him does
        Assert.False(sim.Monsters.CanFlee(lair));
        int lord = Index(sim, Warlord(lair));
        sim.Units.Hp[lord] = sim.MaxHpOf(lord) / 5;
        RunUntil(sim, () => lair.LastStand, 3 * Tps, "the warlord is cornered");
        Assert.Equal(WarlordState.Hunting, lair.Warlord);
        Assert.Contains(sim.Events.All, ev => ev.Kind == GameEventKind.WarlordTaunt && ev.Detail / 100 == (int)WarlordMoment.Cornered);

        int gold = hall.Stock[(int)Economy.Good.Gold];
        int knight = sim.SpawnUnit(Settlers, "knight", sim.Units.X[lord].FloorToInt() + 1, sim.Units.Z[lord].FloorToInt());
        sim.Units.Hp[lord] = 2;
        RunUntil(sim, () => lair.Cleared, 20 * Tps, "the warlord falls");
        Assert.Equal(Settlers, lair.ClearedBy);
        Assert.Equal(300, hall.Stock[(int)Economy.Good.Gold] - gold); // no escapes: the plain reward
        Assert.Contains(sim.Events.All, ev => ev.Kind == GameEventKind.WarlordTaunt && ev.Detail / 100 == (int)WarlordMoment.Fallen);
        // His war-crown falls where he died (and the knight standing there may take it up at once).
        Assert.True(sim.Items.Items.Any(it => it.Relic?.Id == "warlord_crown") || sim.RelicOf(Index(sim, knight))?.Id == "warlord_crown");
    }

    [Fact]
    public void EachEscapeRaisesHisBounty()
    {
        var sim = Flat();
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 20, 40)!;
        var lair = sim.Monsters.Place(sim.Content.Unit("warlord"), 150, 48)!;
        sim.Monsters.RouseWarlord(lair);
        for (int k = 0; k < 2; k++)
        {
            RunUntil(sim, () => lair.Warlord == WarlordState.Hunting, 400 * Tps, "the warlord sets out");
            sim.Run(2 * Tps);
            int n = Index(sim, Warlord(lair));
            sim.Units.Hp[n] = sim.MaxHpOf(n) / 5;
            RunUntil(sim, () => lair.Warlord == WarlordState.Mustering, 120 * Tps, "he gets home");
        }
        Assert.Equal(2, lair.Escapes);
        int gold = hall.Stock[(int)Economy.Good.Gold];
        int lord = Index(sim, Warlord(lair));
        sim.SpawnUnit(Settlers, "knight", sim.Units.X[lord].FloorToInt() + 1, sim.Units.Z[lord].FloorToInt());
        sim.Units.Hp[lord] = 2;
        RunUntil(sim, () => lair.Cleared, 20 * Tps, "the warlord falls");
        Assert.Equal(300 + 300 * 50 * 2 / 100, hall.Stock[(int)Economy.Good.Gold] - gold);
        // His warband is left guarding the camp.
        Assert.Empty(lair.Band);
        Assert.NotEmpty(lair.Pack);
    }

    [Fact]
    public void OrcsCannotTameTheWarlordOrHisWarband()
    {
        var sim = Flat();
        sim.TestMode = true;
        var lair = sim.Monsters.Place(sim.Content.Unit("warlord"), 100, 48)!;
        int lord = Index(sim, Warlord(lair)), band = Index(sim, lair.Band[0]);
        Assert.True(sim.Monsters.IsWarlord(lord));
        Assert.False(sim.Monsters.IsWarlord(band));
        Assert.Same(lair, sim.Monsters.WarlordLair(band));
        sim.Schedule(sim.Tick, new SandboxCheatCommand(1, 1, SandboxCheat.Invulnerable, true));
        foreach (int id in lair.Band) sim.Units.Hp[Index(sim, id)] = 1;
        for (int k = 0; k < 6; k++) sim.SpawnUnit(1, "spearman", 96, 44 + 2 * k);
        RunUntil(sim, () => lair.Band.Count == 0, 60 * Tps, "the orcs cut down the warband");
        var recruits = new[] { "marauder", "marauder_shield", "marauder_pike", "marauder_bow" }.Select(id => sim.Content.Unit(id).Index).ToArray();
        Assert.DoesNotContain(Enumerable.Range(0, sim.Units.Count),
            i => recruits.Contains(sim.Units.Def[i]) && (sim.Units.Owner[i] == 1 || sim.Units.Subdued[i]));
    }

    [Fact]
    public void OneWarlordIsPlacedWithTheMap()
    {
        var sim = new Simulation(1234, RegionGenerator.DefaultSize, RegionGenerator.DefaultHeight, RegionGenerator.DefaultSize);
        sim.PlaceStartingBuildings();
        sim.SpawnStartingUnits(24);
        sim.SpawnLairs();
        sim.SpawnCities();
        var camps = sim.Monsters.Lairs.Where(l => l.Monster.Lair!.Warlord != null).ToList();
        Assert.Single(camps);
        Assert.Empty(camps[0].Pack); // he rises at the first step
        sim.Step();
        Assert.Single(camps[0].Pack);
        Assert.Equal(3, camps[0].Band.Count);
        Assert.Equal(Biome.Grassland, sim.Map.BiomeAt(camps[0].X, camps[0].Z));
    }

    [Fact]
    public void Survival_has_no_warlord_since_its_waves_are_the_hunters_there()
    {
        // In Survival the warlord's first hunt (10 minutes) fell on the only player during the first boss wave, and
        // every playtest run fell to the two together.
        var sim = new Simulation(1234, RegionGenerator.DefaultSize, RegionGenerator.DefaultHeight, RegionGenerator.DefaultSize);
        sim.Survival = 0;
        sim.PlaceStartingBuildings();
        sim.SpawnStartingUnits(24);
        sim.SpawnLairs();
        sim.SpawnCities();
        Assert.DoesNotContain(sim.Monsters.Lairs, l => l.Monster.Lair!.Warlord != null);
        Assert.False(sim.Monsters.AnyWarlord);
    }
}
