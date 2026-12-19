using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Veteran ranks (see "Veteran ranks" in docs/rules.md, <c>CombatSystem.Veterancy.cs</c>): every faction's soldiers earn
/// valour in battle and rise through Veteran, Elite and Champion, striking harder and taking less at each rank.
/// </summary>
public class RankTests
{
    private const int Ground = 3;
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Me = 0, Rival = 1;

    private static Simulation Flat(string faction = "orcs")
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.Fog = false;
        sim.DayNight = false;
        sim.SetFaction(Me, faction);
        sim.SetFaction(Rival, faction);
        return sim;
    }

    private static int Spawn(Simulation sim, int owner, string unit, int x, int z)
    {
        int id = sim.SpawnUnit(owner, unit, x, z, Stand);
        sim.Step();
        return sim.Units.IndexOf(id);
    }

    [Fact]
    public void RanksComeAtTheirValour()
    {
        Assert.Equal(0, CombatSystem.RankFor(0));
        Assert.Equal(0, CombatSystem.RankFor(119));
        Assert.Equal(1, CombatSystem.RankFor(120));
        Assert.Equal(2, CombatSystem.RankFor(320));
        Assert.Equal(3, CombatSystem.RankFor(700));
        Assert.Equal(3, CombatSystem.RankFor(CombatSystem.MaxValor));
        Assert.Equal(3, CombatSystem.MaxRank);
        Assert.Equal(CombatSystem.MaxRank + 1, CombatSystem.RankNames.Length);
        Assert.Equal("Champion", CombatSystem.RankNames[3]);
    }

    [Fact]
    public void OnlySoldiersRank()
    {
        var sim = Flat();
        int spear = Spawn(sim, Me, "spearman", 10, 10);
        Assert.True(sim.Combat.Soldier(spear));
        Assert.True(sim.Combat.Soldier(Spawn(sim, Me, "archer", 12, 10)));
        int worker = Spawn(sim, Me, "worker", 14, 10);
        Assert.False(sim.Combat.Soldier(worker));
        Assert.False(sim.Combat.Soldier(Spawn(sim, Me, "catapult", 16, 10)));
        sim.Combat.AddValor(worker, 1000);
        Assert.Equal(0, sim.Units.Valor[worker]);
        Assert.Equal(0, sim.Combat.RankOf(worker));
        Assert.Equal(-1, sim.Combat.NextRankValor(worker));

        Assert.Equal(120, sim.Combat.NextRankValor(spear));
        sim.Combat.AddValor(spear, 700);
        Assert.Equal(-1, sim.Combat.NextRankValor(spear)); // a Champion has no rank to go
    }

    [Fact]
    public void FightingAndKillingEarnValour()
    {
        var sim = Flat();
        int mine = sim.SpawnUnit(Me, "spearman", 30, 30, Stand);
        int foe = sim.SpawnUnit(Rival, "spearman", 31, 30, Stand);
        sim.Step();
        int m = sim.Units.IndexOf(mine);
        sim.Units.Hp[m] = 10_000; // it wins
        int foeHp = sim.Units.Hp[sim.Units.IndexOf(foe)];
        sim.Schedule(sim.Tick, new AttackCommand(Me, new[] { mine }, foe));
        for (int t = 0; t < 30 * Tps && sim.Units.IndexOf(foe) >= 0; t++) sim.Step();
        Assert.True(sim.Units.IndexOf(foe) < 0, "the foe falls");
        m = sim.Units.IndexOf(mine);
        // Every hit point it took off, and the kill; no more for blows on a foe already doomed.
        Assert.Equal(foeHp + CombatSystem.ValorPerKill, sim.Units.Valor[m]);
    }

    [Fact]
    public void ARankStrikesHarder()
    {
        var sim = Flat();
        int s = Spawn(sim, Me, "spearman", 10, 10);
        var def = sim.Content.Units[sim.Units.Def[s]];
        int plain = sim.Combat.AttackOf(s, def);
        sim.Units.Valor[s] = 120;
        Assert.Equal(plain * 105 / 100, sim.Combat.AttackOf(s, def));
        sim.Units.Valor[s] = 700;
        Assert.Equal(plain * 115 / 100, sim.Combat.AttackOf(s, def));
    }

    /// <summary>Hit points a Champion archer takes off a spearman of the given valour holding its ground out of reach.</summary>
    private static int Shot(int valor)
    {
        var sim = Flat();
        int targetId = sim.SpawnUnit(Me, "spearman", 30, 30, Stand);
        sim.Schedule(0, new StanceCommand(Me, new[] { targetId }, UnitStance.Hold));
        int archerId = sim.SpawnUnit(Rival, "archer", 36, 30, Stand);
        sim.Step();
        int t = sim.Units.IndexOf(targetId), a = sim.Units.IndexOf(archerId);
        sim.Units.Hp[t] = sim.Units.Hp[a] = 10_000;
        sim.Units.Morale[t] = sim.Units.Morale[a] = 1000;
        sim.Units.Valor[t] = valor;
        sim.Units.Valor[a] = 700; // already a Champion, so its shots do not grow during the test
        sim.Schedule(sim.Tick, new AttackCommand(Rival, new[] { archerId }, targetId));
        sim.Run(8 * Tps);
        return 10_000 - sim.Units.Hp[sim.Units.IndexOf(targetId)];
    }

    [Fact]
    public void ARankTakesLess()
    {
        int recruit = Shot(0), champion = Shot(700);
        Assert.True(recruit > 0);
        Assert.True(champion < recruit * 95 / 100, $"champion {champion}, recruit {recruit}");
        Assert.True(champion > recruit * 70 / 100, $"champion {champion}, recruit {recruit}");
    }

    [Fact]
    public void ARiseIsNotedAndTakesHeart()
    {
        var sim = Flat();
        int s = Spawn(sim, Me, "spearman", 10, 10);
        sim.Units.Morale[s] = 5;
        sim.Combat.AddValor(s, 100);
        Assert.Equal(0, sim.Combat.RankOf(s));
        Assert.Equal(5, sim.Units.Morale[s]);
        sim.Combat.AddValor(s, 30);
        Assert.Equal(1, sim.Combat.RankOf(s));
        Assert.Equal(CombatSystem.MaxMorale, sim.Units.Morale[s]);
        Assert.Equal(1, sim.Combat.Promotions);
        var p = Assert.Single(sim.Combat.Promoted);
        Assert.Equal(sim.Units.Id[s], p.Id);
        Assert.Equal(1, p.Rank);
        var e = Assert.Single(sim.Events.All, x => x.Kind == GameEventKind.UnitPromoted);
        Assert.Equal(Me, e.Player);
        Assert.Equal(sim.Units.Id[s], e.Subject);
        Assert.Equal(1, e.Detail);
        sim.Combat.AddValor(s, 1000); // straight to Champion: one rise, to the rank it reached
        Assert.Equal(3, sim.Combat.RankOf(s));
        Assert.Equal(2, sim.Combat.Promotions);
    }

    [Fact]
    public void EveryFactionsSoldiersRank()
    {
        foreach (var faction in new[] { "orcs", "deepfolk", "elves", "dwarves", "reptilians", "kage", "fey" })
        {
            var sim = Flat(faction);
            int found = -1;
            foreach (var def in sim.Content.Units)
                if (def.CanAttack && def.Role == UnitRole.LineInfantry && def.Faction?.Id == faction && def.EvolvesFrom == null)
                {
                    found = Spawn(sim, Me, def.Id, 10, 10);
                    break;
                }
            Assert.True(found >= 0, faction);
            Assert.True(sim.Combat.Soldier(found), faction);
        }
    }

    [Fact]
    public void RankedMatchesAreTheSameEveryTime()
    {
        ulong Run()
        {
            var sim = Flat();
            sim.Map.Starts.Add(new StartArea(Me, 24, Stand, 30));
            sim.Map.Starts.Add(new StartArea(Rival, 46, Stand, 30));
            sim.SpawnStartingUnits(12);
            sim.Run(20 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }
}
