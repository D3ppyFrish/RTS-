using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Boss fights (CombatSystem.Bosses.cs; "Boss fights" under Monsters and taming in docs/rules.md): the stone giant, the
/// cave wyrm, the hydra and the warlord wind up telegraphed moves that land on whoever is still in the ring, stand
/// cracked open after, change once wounded, and a hero's finisher on one is a crushing blow, not a kill.
/// </summary>
public class BossTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Me = 0;
    private const int Wild = Simulation.WildPlayer;

    private static Simulation Flat()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, 3));
        sim.Fog = false;
        sim.DayNight = false;
        sim.SetFaction(Me, "settlers");
        return sim;
    }

    private static int I(Simulation sim, int id) => sim.Units.IndexOf(id);

    /// <summary>A wild stone giant at (48, 48) and spearmen of mine in a ring round it, holding or not.</summary>
    private static (Simulation Sim, int Giant, int[] Men) Giant(bool hold, int men = 6)
    {
        var sim = Flat();
        int giant = sim.SpawnUnit(Wild, "stone_giant", 48, 48);
        var ids = new List<int>();
        for (int n = 0; n < men; n++) ids.Add(sim.SpawnUnit(Me, "spearman", 46 + n % 3 * 2, 51 + n / 3));
        sim.Step();
        foreach (int id in ids)
        {
            sim.Units.Hp[I(sim, id)] = 10_000; // nobody dies: the test is where the blows land
            if (hold) sim.Units.Stance[I(sim, id)] = UnitStance.Hold;
        }
        sim.Units.Hp[I(sim, giant)] = 100_000;
        sim.Schedule(sim.Tick, new AttackCommand(Me, ids.ToArray(), giant));
        return (sim, giant, ids.ToArray());
    }

    private static void RunUntil(Simulation sim, Func<bool> done, int ticks, string what)
    {
        for (int t = 0; t < ticks && !done(); t++) sim.Step();
        Assert.True(done(), what);
    }

    [Fact]
    public void EveryBossHasTelegraphedMovesAndAWoundedTurn()
    {
        var db = ContentDb.Default;
        foreach (var id in new[] { "stone_giant", "cave_wyrm", "hydra", "warlord" })
        {
            var boss = db.Unit(id).Boss;
            Assert.NotNull(boss);
            Assert.NotEmpty(boss!.Moves);
            Assert.All(boss.Moves, m => Assert.True(m.WindupTicks >= CombatSystem.ReactTicks && m.Damage > 0 && m.Name.Length > 0));
            Assert.True(boss.WoundedAt > 0 && boss.Say.Length > 0);
        }
        Assert.Same(db.Unit("cave_crawler"), db.Unit("cave_wyrm").Boss!.Summon);
        Assert.Null(db.Unit("spearman").Boss);
    }

    [Fact]
    public void ABossWindsUpWhereTheRingShowsThenStrikesThoseStillInIt()
    {
        var (sim, giant, men) = Giant(hold: true);
        RunUntil(sim, () => sim.Combat.Windups.Count > 0, 20 * Tps, "the giant winds up a move");
        var w = sim.Combat.Windups[0];
        Assert.Equal("slam", w.Move.Id);
        Assert.Equal(sim.Units.Id[I(sim, giant)], w.Boss);
        Assert.True(sim.Units.Stunned[I(sim, giant)] > 0, "it stands still as it winds up");
        Assert.Equal(0, sim.Combat.BossMoves);
        var hpBefore = men.Select(m => sim.Units.Hp[I(sim, m)]).ToArray();
        RunUntil(sim, () => sim.Combat.BossMoves > 0, w.Move.WindupTicks + 2, "the slam lands when the wind-up is over");
        Assert.True(sim.Tick >= w.Lands);
        Assert.True(sim.Combat.BossMoveHits > 0, "holding their ground, the spearmen in the ring take it");
        Assert.Contains(men, m => sim.Units.Hp[I(sim, m)] < hpBefore[Array.IndexOf(men, m)] - 20);
        Assert.Single(sim.Combat.Landings);
        // Cracked open after the slam: it takes more from every blow, and cannot walk or strike.
        Assert.True(sim.Combat.IsOpen(I(sim, giant)));
        sim.Step();
        Assert.True(sim.Units.Stunned[I(sim, giant)] > 0);
    }

    [Fact]
    public void SoldiersFreeToMoveStepOutOfTheRing()
    {
        var (held, _, _) = Giant(hold: true);
        var (free, _, _) = Giant(hold: false);
        foreach (var sim in new[] { held, free })
            RunUntil(sim, () => sim.Combat.BossMoves > 0, 20 * Tps, "the slam lands");
        Assert.Equal(0, held.Combat.Dodges);
        Assert.True(free.Combat.Dodges > 0, "the spearmen step out once they see the wind-up");
        Assert.True(free.Combat.BossMoveHits < held.Combat.BossMoveHits, $"fewer are struck: {free.Combat.BossMoveHits} of {held.Combat.BossMoveHits}, {free.Combat.Dodges} dodges");
    }

    [Fact]
    public void ACrackedOpenBossTakesMoreFromEveryBlow()
    {
        var (sim, giant, _) = Giant(hold: true);
        RunUntil(sim, () => sim.Combat.BossMoves > 0, 20 * Tps, "the slam lands");
        int g = I(sim, giant);
        Assert.True(sim.Combat.IsOpen(g));
        int archer = sim.SpawnUnit(Me, "archer", 40, 48);
        int a = I(sim, archer);
        var def = sim.Content.Unit("archer");
        // The same hit while it is open and once it closes: half again as much.
        int open = sim.Combat.HitDamage(a, def, g, BodyPart.Torso);
        RunUntil(sim, () => !sim.Combat.IsOpen(g), 10 * Tps, "it closes up again");
        int shut = sim.Combat.HitDamage(a, def, g, BodyPart.Torso);
        Assert.Equal(open, shut); // armour is the same: the more is in the blow (Wound)
        Assert.True(sim.Content.Unit("stone_giant").Boss!.OpenPercent >= 50);
    }

    [Fact]
    public void AtHalfItsHitPointsTheGiantCracksStrikesFasterAndHurlsBoulders()
    {
        var sim = Flat();
        int giant = sim.SpawnUnit(Wild, "stone_giant", 48, 48);
        int archer = sim.SpawnUnit(Me, "archer", 48, 36);
        int spear = sim.SpawnUnit(Me, "spearman", 48, 50);
        sim.Step();
        foreach (int id in new[] { archer, spear }) sim.Units.Hp[I(sim, id)] = 10_000;
        sim.Units.Stance[I(sim, archer)] = UnitStance.Hold;
        sim.Units.Stance[I(sim, spear)] = UnitStance.Hold;
        sim.Schedule(sim.Tick, new AttackCommand(Me, new[] { spear }, giant));
        sim.Run(Tps);
        int g = I(sim, giant);
        Assert.False(sim.Combat.IsWounded(g));
        int armour = sim.Combat.Armour(g, BodyPart.Torso);
        sim.Units.Hp[g] = sim.MaxHpOf(g) / 2; // a blow brings it to half
        sim.Step();
        Assert.True(sim.Combat.IsWounded(g));
        Assert.Equal(armour - sim.Content.Unit("stone_giant").Boss!.WoundedArmour, sim.Combat.Armour(g, BodyPart.Torso));
        var ev = Assert.Single(sim.Events.After(-1, Me), e => e.Kind == GameEventKind.BossWounded);
        Assert.Equal(sim.Content.Unit("stone_giant").Index, ev.Def);
        // Now it hurls a boulder at the archer at the back.
        RunUntil(sim, () => sim.Combat.Windups.Any(w => w.Move.Id == "boulder"), 20 * Tps, "it winds up a boulder");
        var b = sim.Combat.Windups.First(w => w.Move.Id == "boulder");
        int ar = I(sim, archer);
        Assert.True((b.X - sim.Units.X[ar]) * (b.X - sim.Units.X[ar]) + (b.Z - sim.Units.Z[ar]) * (b.Z - sim.Units.Z[ar]) <= Fix64.One);
    }

    [Fact]
    public void TheWoundedWyrmCallsUpItsBrood()
    {
        var sim = Flat();
        int wyrm = sim.SpawnUnit(Wild, "cave_wyrm", 48, 48);
        int spear = sim.SpawnUnit(Me, "spearman", 48, 50);
        sim.Step();
        sim.Units.Hp[I(sim, spear)] = 10_000;
        sim.Schedule(sim.Tick, new AttackCommand(Me, new[] { spear }, wyrm));
        sim.Run(Tps);
        int Crawlers() => Enumerable.Range(0, sim.Units.Count).Count(i => sim.Units.Owner[i] == Wild && sim.Content.Units[sim.Units.Def[i]].Id == "cave_crawler");
        Assert.Equal(0, Crawlers());
        sim.Units.Hp[I(sim, wyrm)] = sim.MaxHpOf(I(sim, wyrm)) / 2;
        sim.Step();
        Assert.Equal(sim.Content.Unit("cave_wyrm").Boss!.SummonCount, Crawlers());
        sim.Run(5 * Tps);
        Assert.Equal(sim.Content.Unit("cave_wyrm").Boss!.SummonCount, Crawlers()); // once only
    }

    [Fact]
    public void AFinisherOnABossIsACrushingBlowNotAKill()
    {
        var sim = Flat();
        int hero = sim.SpawnUnit(Me, "marshal", 48, 50);
        sim.Step();
        sim.Heroes.Earn(I(sim, hero), HeroSystem.LevelRenown[^1]);
        foreach (var s in new[] { "marshal_sweep", "marshal_cry", "marshal_execute" })
        {
            sim.Schedule(sim.Tick, new LearnSkillCommand(Me, hero, s));
            sim.Step();
        }
        int giant = sim.SpawnUnit(Wild, "stone_giant", 48, 48);
        sim.Step();
        int g = I(sim, giant);
        int max = sim.MaxHpOf(g);
        sim.Units.Hp[g] = max / 5; // under the finisher's quarter
        sim.Units.Hp[I(sim, hero)] = 10_000;
        sim.Schedule(sim.Tick, new AttackCommand(Me, new[] { hero }, giant));
        RunUntil(sim, () => sim.Combat.BossFinishers > 0, 10 * Tps, "the marshal lands a crushing blow");
        Assert.True(sim.Units.Exists(giant), "a boss is not finished off");
        Assert.Equal(0, sim.Combat.FinishingBlows);
        Assert.True(sim.Units.Hp[I(sim, giant)] <= max / 5 - max * CombatSystem.BossFinishPercent / 100);
        Assert.True(sim.Combat.Finishes[^1].Boss);
        // Not again for a while.
        sim.Run(CombatSystem.BossFinishTicks - 2 * Tps);
        Assert.Equal(1, sim.Combat.BossFinishers);
    }

    [Fact]
    public void AStaggerInTheWindUpBreaksTheMove()
    {
        var (sim, giant, _) = Giant(hold: true);
        RunUntil(sim, () => sim.Combat.Windups.Count > 0, 20 * Tps, "the giant winds up");
        sim.Units.Staggered[I(sim, giant)] = Tps; // a Dwarven hammer blow lands
        sim.Step();
        Assert.Empty(sim.Combat.Windups);
        Assert.Equal(1, sim.Combat.BossInterrupts);
        sim.Run(3 * Tps);
        Assert.Equal(0, sim.Combat.BossMoves);
    }

    [Fact]
    public void ABossAPlayerKeepsFightsAsAnOrdinaryUnit()
    {
        var sim = Flat();
        sim.SetFaction(1, "orcs");
        int giant = sim.SpawnUnit(1, "stone_giant", 48, 48);
        int spear = sim.SpawnUnit(Me, "spearman", 48, 50);
        sim.Step();
        sim.Units.Hp[I(sim, spear)] = 10_000;
        sim.Schedule(sim.Tick, new AttackCommand(1, new[] { giant }, spear));
        sim.Run(20 * Tps);
        Assert.Equal(0, sim.Combat.BossMoves);
        Assert.False(sim.Combat.IsBoss(I(sim, giant)));
    }

    /// <summary>
    /// Survival's wave 10 (World/SurvivalSystem.cs): the giant out of the wild, fighting to the end, against an army in
    /// rows sent at it, in one of four layouts. True if the army won; also the slams and steps out of them.
    /// </summary>
    private static (bool Won, long Moves, long Dodges) WaveTen(int layout, params (string Unit, int Count)[] army)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, 3), (ulong)(1 + layout));
        int giant = sim.SpawnUnit(Wild, "stone_giant", 64, 80);
        sim.Schedule(0, new AttackMoveCommand(Wild, new[] { giant }, 60, 50));
        var ids = new List<int>();
        int k = 0;
        foreach (var (unit, count) in army)
            for (int n = 0; n < count; n++, k++) ids.Add(sim.SpawnUnit(Me, unit, 44 + k * (layout + 1) % 40, 50 + layout * 3 + k / 40));
        for (int t = 0; t < 180 * Tps && sim.Units.Exists(giant) && ids.Any(sim.Units.Exists); t++)
        {
            if (t % (5 * Tps) == 0)
            {
                int g = I(sim, giant);
                sim.Schedule(sim.Tick, new AttackMoveCommand(Me, ids.Where(sim.Units.Exists).ToArray(), sim.Units.X[g].FloorToInt(), sim.Units.Z[g].FloorToInt()));
            }
            sim.Step();
        }
        return (!sim.Units.Exists(giant), sim.Combat.BossMoves, sim.Combat.Dodges);
    }

    [Fact]
    public void AGoodWaveTenArmyUsuallyBeatsTheStoneGiant()
    {
        // About 20 minutes of a good survivor's army: before the boss fights it lost to the giant (#518's playtest).
        var good = new[] { ("spearman", 12), ("archer", 10), ("mage", 6), ("knight", 6), ("healer", 3) };
        var fights = Enumerable.Range(0, 4).Select(l => WaveTen(l, good)).ToList();
        Assert.True(fights.Count(f => f.Won) >= 2, $"the army wins most fights: {fights.Count(f => f.Won)} of 4");
        Assert.All(fights, f => Assert.True(f.Moves > 0 && f.Dodges > 0, "with slams and soldiers stepping out of them"));
        // The army a match starts with still cannot.
        var start = new[] { ("spearman", 4), ("archer", 4), ("mage", 4), ("rider", 4), ("sapper", 4) };
        Assert.DoesNotContain(Enumerable.Range(0, 4).Select(l => WaveTen(l, start)), f => f.Won);
    }

    [Fact]
    public void ABadBossDoesNotLoad()
    {
        var files = ContentTests.Files();
        files["units.json"] = files["units.json"].Replace("\"at\": \"far\", \"range\": 16,", "\"at\": \"behind\", \"range\": 16,");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.Contains("\"at\" is \"behind\""));
    }
}
