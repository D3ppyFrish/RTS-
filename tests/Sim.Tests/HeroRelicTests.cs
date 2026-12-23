using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Sandbox;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Hero relics (see "Hero relics" in docs/rules.md): heroes bear up to three relics, hero relics go only to heroes,
/// each hero relic's power changes how its bearer fights, and bosses drop them where they fall, once a match.
/// </summary>
public class HeroRelicTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0, Orcs = 1;

    private static Simulation Flat(int size = 64)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, 3));
        sim.TestMode = true;
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static void Give(Simulation sim, int id, string relic) =>
        Assert.True(sim.GiveRelic(Index(sim, id), sim.Content.Relic(relic)), $"{relic} not taken");

    private static void Hold(Simulation sim, int player, params int[] ids) =>
        sim.Schedule(sim.Tick, new StanceCommand(player, ids, UnitStance.Hold));

    /// <summary>The relic left lying at (x, z), dropped by a wild unit that bore it and was killed there.</summary>
    private static void Lay(Simulation sim, string relic, int x, int z)
    {
        int bearer = sim.SpawnUnit(Simulation.WildPlayer, "spearman", x, z);
        sim.Units.Relic[Index(sim, bearer)] = (short)(sim.Content.Relic(relic).Index + 1);
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(0, new[] { bearer }, SandboxAction.Kill));
        for (int t = 0; t < 2 * Tps && sim.Units.Exists(bearer); t++) sim.Step();
        Assert.False(sim.Units.Exists(bearer));
    }

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks)
    {
        for (int t = 0; t < maxTicks && !done(); t++) sim.Step();
    }

    [Fact]
    public void HeroRelicsAreReadFromTheData()
    {
        var db = ContentLoader.LoadEmbedded();
        var hammer = db.Relic("earthsplitter");
        Assert.True(hammer.Hero);
        Assert.Equal(RelicPowerKind.Quake, hammer.Power!.Kind);
        Assert.Equal(3, hammer.Power.Radius);
        Assert.Equal(Tps * 3 / 2, hammer.Power.Ticks);
        Assert.Same(db.Unit("stone_giant"), hammer.DropsFrom);
        Assert.Equal(RelicPowerKind.Ward, db.Relic("wyrmscale_aegis").Power!.Kind);
        Assert.Equal(RelicPowerKind.Thorns, db.Relic("hydra_hauberk").Power!.Kind);
        Assert.Equal(RelicPowerKind.Horn, db.Relic("warlords_horn").Power!.Kind);
        Assert.Equal(RelicPowerKind.Veil, db.Relic("grave_shroud").Power!.Kind);
        Assert.False(db.Relic("giant_heart").Hero);
        Assert.Null(db.Relic("giant_heart").Power);
    }

    [Fact]
    public void APowerNeedsAHeroRelic()
    {
        var files = ContentTests.Files();
        ContentTests.Edit(files, "relics.json", "\"id\": \"giant_heart\", ", "\"id\": \"giant_heart\", \"power\": { \"kind\": \"ward\" }, ");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("only for a hero relic", e.Message);
    }

    [Fact]
    public void AHeroBearsThreeRelicsAndASoldierOne()
    {
        var sim = Flat();
        int hero = sim.SpawnUnit(Settlers, "marshal", 20, 20);
        int spear = sim.SpawnUnit(Settlers, "spearman", 24, 20);
        int h = Index(sim, hero), s = Index(sim, spear);
        Assert.Equal(Simulation.HeroRelicSlots, sim.RelicSlotsOf(h));
        Assert.Equal(1, sim.RelicSlotsOf(s));
        Assert.False(sim.CanBear(s, sim.Content.Relic("earthsplitter")));

        int hp = sim.MaxHpOf(h);
        Give(sim, hero, "giant_heart");
        Give(sim, hero, "earthsplitter");
        Give(sim, hero, "wyrmscale_aegis");
        Assert.False(sim.CanBear(h, sim.Content.Relic("crab_shell"))); // all three slots taken
        Assert.Equal(3, sim.RelicsOf(h).Count);
        Assert.Equal(hp + 150 + 30, sim.MaxHpOf(h));
        Assert.Equal(3 + 1, sim.RelicArmour(h));
        Assert.Equal(4, sim.RelicDamage(h));
        Assert.NotNull(sim.RelicPower(h, RelicPowerKind.Quake));
        Assert.NotNull(sim.RelicPower(h, RelicPowerKind.Ward));
        Assert.Null(sim.RelicPower(h, RelicPowerKind.Veil));

        Give(sim, spear, "crab_shell");
        Assert.False(sim.CanBear(s, sim.Content.Relic("bog_lantern")));
    }

    [Fact]
    public void AFallenHeroDropsEveryRelicAndOnlyAHeroTakesAHeroRelicUp()
    {
        var sim = Flat();
        int hero = sim.SpawnUnit(Settlers, "marshal", 20, 20);
        Give(sim, hero, "giant_heart");
        Give(sim, hero, "earthsplitter");
        sim.Step();
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(0, new[] { hero }, SandboxAction.Kill));
        RunUntil(sim, () => !sim.Units.Exists(hero), 2 * Tps);
        Assert.Equal(2, sim.Items.Items.Count);
        var at = sim.Items.Items[0];

        // A soldier walking over them takes up the plain relic and leaves the hero relic lying.
        int spear = sim.SpawnUnit(Orcs, "spearman", at.X, at.Z);
        sim.Step();
        Assert.Same(sim.Content.Relic("giant_heart"), sim.RelicOf(Index(sim, spear)));
        var left = Assert.Single(sim.Items.Items);
        Assert.Equal("earthsplitter", left.Relic!.Id);

        int marshal = sim.SpawnUnit(Orcs, "marshal", at.X, at.Z);
        sim.Step();
        Assert.Empty(sim.Items.Items);
        Assert.True(sim.Bears(Index(sim, marshal), sim.Content.Relic("earthsplitter")));
    }

    [Fact]
    public void AFellingBlowWithTheHammerShakesTheGroundAndStaggersThoseNear()
    {
        var sim = Flat();
        int hero = sim.SpawnUnit(Settlers, "marshal", 20, 20);
        Give(sim, hero, "earthsplitter");
        int foe = sim.SpawnUnit(Orcs, "spearman", 21, 20);
        int by1 = sim.SpawnUnit(Orcs, "spearman", 22, 21);
        int by2 = sim.SpawnUnit(Orcs, "spearman", 22, 19);
        Hold(sim, Orcs, foe, by1, by2);
        sim.Step();
        sim.Units.Hp[Index(sim, foe)] = 1;
        sim.Schedule(sim.Tick, new AttackCommand(Settlers, new[] { hero }, foe));
        RunUntil(sim, () => sim.Combat.QuakesShaken > 0, 10 * Tps);
        Assert.Equal(1, sim.Combat.QuakesShaken);
        Assert.Single(sim.Combat.Quakes);
        sim.Step();
        Assert.False(sim.Units.Exists(foe));
        foreach (int by in new[] { by1, by2 })
        {
            int b = Index(sim, by);
            Assert.True(sim.Units.Hp[b] < sim.MaxHpOf(b), "struck by the quake");
            Assert.True(sim.Combat.IsStaggered(b), "staggered by the quake");
        }
    }

    [Fact]
    public void WithoutTheHammerTheGroundStaysStill()
    {
        var sim = Flat();
        int hero = sim.SpawnUnit(Settlers, "marshal", 20, 20);
        int foe = sim.SpawnUnit(Orcs, "spearman", 21, 20);
        int by = sim.SpawnUnit(Orcs, "spearman", 22, 21);
        Hold(sim, Orcs, foe, by);
        sim.Step();
        sim.Units.Hp[Index(sim, foe)] = 1;
        sim.Schedule(sim.Tick, new AttackCommand(Settlers, new[] { hero }, foe));
        RunUntil(sim, () => !sim.Units.Exists(foe), 10 * Tps);
        Assert.False(sim.Units.Exists(foe));
        Assert.Equal(0, sim.Combat.QuakesShaken);
        Assert.False(sim.Combat.IsStaggered(Index(sim, by)));
    }

    [Fact]
    public void TheAegisTurnsABlowAsideAndThenWaits()
    {
        var sim = Flat();
        int hero = sim.SpawnUnit(Settlers, "marshal", 20, 20);
        Give(sim, hero, "wyrmscale_aegis");
        Hold(sim, Settlers, hero);
        int foe = sim.SpawnUnit(Orcs, "spearman", 21, 20);
        sim.Step();
        sim.Units.Hp[Index(sim, foe)] = 100000; // lasts the whole test
        int h = Index(sim, hero);
        Assert.True(sim.Combat.WardReady(h));
        RunUntil(sim, () => sim.Combat.WardsTurned > 0, 10 * Tps);
        Assert.Equal(1, sim.Combat.WardsTurned);
        Assert.False(sim.Combat.WardReady(Index(sim, hero)));
        // It comes again after its wait: in 12 seconds of blows it turns at most three aside (every 5 seconds).
        for (int t = 0; t < 12 * Tps; t++) sim.Step();
        Assert.InRange(sim.Combat.WardsTurned, 2, 3);
    }

    [Fact]
    public void TheHauberkCutsWhoeverStrikesItsBearerUpClose()
    {
        var sim = Flat();
        int hero = sim.SpawnUnit(Settlers, "marshal", 20, 20);
        Give(sim, hero, "hydra_hauberk");
        Hold(sim, Settlers, hero);
        int foe = sim.SpawnUnit(Orcs, "spearman", 21, 20);
        sim.Step();
        RunUntil(sim, () => sim.Combat.RelicThorns > 0, 10 * Tps);
        Assert.True(sim.Combat.RelicThorns > 0);
    }

    [Fact]
    public void ThoseByTheShroudAreHiddenUntilTheyFight()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, 3));
        sim.Fog = true;
        int hero = sim.SpawnUnit(Settlers, "marshal", 30, 30);
        int spear = sim.SpawnUnit(Settlers, "spearman", 32, 30);
        int lone = sim.SpawnUnit(Settlers, "spearman", 30, 50);
        Hold(sim, Settlers, hero, spear, lone);
        int foe = sim.SpawnUnit(Orcs, "spearman", 37, 30);
        int foe2 = sim.SpawnUnit(Orcs, "spearman", 37, 50);
        Hold(sim, Orcs, foe, foe2);
        for (int t = 0; t < 3 * Tps; t++) sim.Step();
        int s = Index(sim, spear);
        Assert.True(sim.Vision.SeesUnit(Orcs, s), "seen without the shroud");

        Give(sim, hero, "grave_shroud");
        for (int t = 0; t < Tps; t++) sim.Step();
        s = Index(sim, spear);
        Assert.True(sim.Combat.RelicVeiled(s));
        Assert.True(sim.Combat.RelicVeiled(Index(sim, hero)));
        Assert.False(sim.Vision.SeesUnit(Orcs, s));
        Assert.False(sim.Vision.SeesUnit(Orcs, Index(sim, hero)));
        // The spearman far from the shroud is seen as before.
        Assert.False(sim.Combat.RelicVeiled(Index(sim, lone)));
        Assert.True(sim.Vision.SeesUnit(Orcs, Index(sim, lone)));
    }

    [Fact]
    public void GoingForAFoeTheHornSoundsAChargeForThoseNear()
    {
        var sim = Flat();
        int hero = sim.SpawnUnit(Settlers, "marshal", 20, 20);
        Give(sim, hero, "warlords_horn");
        int spear = sim.SpawnUnit(Settlers, "spearman", 22, 21);
        int far = sim.SpawnUnit(Settlers, "spearman", 20, 50);
        int foe = sim.SpawnUnit(Orcs, "spearman", 30, 20);
        Hold(sim, Orcs, foe);
        sim.Step();
        Assert.Equal(0, sim.Combat.HornsSounded);
        sim.Schedule(sim.Tick, new AttackCommand(Settlers, new[] { hero }, foe));
        RunUntil(sim, () => sim.Combat.HornsSounded > 0, 3 * Tps);
        Assert.Equal(1, sim.Combat.HornsSounded);
        sim.Step();
        Assert.Contains(hero, sim.Combat.Horning);
        Assert.True(sim.Combat.Charged(Index(sim, spear)));
        Assert.True(sim.Combat.ChargeOf(Index(sim, spear)) > 0);
        Assert.False(sim.Combat.Charged(Index(sim, far)));
        // It does not sound again until its wait is over.
        for (int t = 0; t < 10 * Tps; t++) sim.Step();
        Assert.Equal(1, sim.Combat.HornsSounded);
    }

    [Fact]
    public void ABossDropsItsHeroRelicWhereItFallsOnceAMatch()
    {
        var sim = Flat();
        int giant = sim.SpawnUnit(Simulation.WildPlayer, "stone_giant", 30, 30);
        sim.Step();
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(0, new[] { giant }, SandboxAction.Kill));
        RunUntil(sim, () => !sim.Units.Exists(giant), 2 * Tps);
        var item = Assert.Single(sim.Items.Items, it => it.Relic?.Id == "earthsplitter");
        Assert.InRange(item.X, 28, 32);
        Assert.True(sim.Items.HasFallen(sim.Content.Relic("earthsplitter")));

        int again = sim.SpawnUnit(Simulation.WildPlayer, "stone_giant", 40, 40);
        sim.Step();
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(0, new[] { again }, SandboxAction.Kill));
        RunUntil(sim, () => !sim.Units.Exists(again), 2 * Tps);
        Assert.Single(sim.Items.Items, it => it.Relic?.Id == "earthsplitter");
    }

    [Fact]
    public void AHeroOfAPlayerWhoLetsTheGameChooseFetchesARelicItSees()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, 3));
        sim.Fog = true;
        sim.TestMode = true;
        int hero = sim.SpawnUnit(Settlers, "marshal", 30, 30);
        int other = sim.SpawnUnit(Settlers, "marshal", 80, 80);
        Lay(sim, "earthsplitter", 36, 31);
        for (int t = 0; t < 3 * Tps; t++) sim.Step();
        Assert.Single(sim.Items.Items); // not without Auto skills

        sim.Schedule(sim.Tick, new AutoSkillsCommand(Settlers, true));
        RunUntil(sim, () => sim.Items.Items.Count == 0, 20 * Tps);
        Assert.Empty(sim.Items.Items);
        Assert.True(sim.Bears(Index(sim, hero), sim.Content.Relic("earthsplitter")));
        Assert.False(sim.BearsRelic(Index(sim, other)));
    }

    [Fact]
    public void AHeroLeavesARelicAloneWhileEnemiesStandByIt()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, 3));
        sim.Fog = true;
        sim.TestMode = true;
        sim.SpawnUnit(Settlers, "marshal", 30, 30);
        Lay(sim, "earthsplitter", 36, 31);
        int foe = sim.SpawnUnit(Orcs, "spearman", 40, 33);
        Hold(sim, Orcs, foe);
        var given = new List<(long Tick, Command Command)>();
        sim.Automation.Record = given;
        sim.Schedule(sim.Tick, new AutoSkillsCommand(Settlers, true));
        for (int t = 0; t < 4 * Tps; t++) sim.Step();
        Assert.DoesNotContain(given, g => g.Command is MoveCommand);
    }

    [Fact]
    public void AComputerPlayerSendsItsHeroForAHeroRelic()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(256, 32, 256, 3));
        sim.Fog = true;
        sim.TestMode = true;
        sim.SetFaction(0, "settlers");
        sim.SetFaction(1, "orcs");
        sim.Map.Starts.Add(new Rts.Sim.World.StartArea(0, 60, 4, 128));
        sim.Map.Starts.Add(new Rts.Sim.World.StartArea(1, 230, 4, 128));
        sim.PlaceStartingBuildings();
        sim.SpawnStartingUnits(24);
        int hero = sim.SpawnUnit(Settlers, "marshal", 64, 124);
        Lay(sim, "wyrmscale_aegis", 90, 128);
        int scout = sim.SpawnUnit(Settlers, "worker", 86, 128);
        sim.Run(2);
        var ai = new Rts.Sim.AI.AiPlayer(Settlers, 1, Rts.Sim.AI.AiLevel.Normal);
        void Play(int ticks)
        {
            for (int t = 0; t < ticks && sim.Items.Items.Count > 0; t++)
            {
                ai.Think(sim, c => sim.Schedule(sim.Tick, c));
                sim.Step();
            }
        }
        Play(1);
        sim.Units.Remove(scout);
        Play(2 * 60 * Tps);
        Assert.Empty(sim.Items.Items);
        Assert.True(sim.Bears(Index(sim, hero), sim.Content.Relic("wyrmscale_aegis")));
    }

    [Fact]
    public void TheSameFightGivesTheSameHash()
    {
        ulong Run()
        {
            var sim = Flat();
            int hero = sim.SpawnUnit(Settlers, "marshal", 20, 20);
            Give(sim, hero, "earthsplitter");
            Give(sim, hero, "hydra_hauberk");
            Give(sim, hero, "warlords_horn");
            for (int k = 0; k < 4; k++) sim.SpawnUnit(Orcs, "spearman", 28 + k % 2, 18 + k);
            for (int t = 0; t < 20 * Tps; t++) sim.Step();
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }
}
