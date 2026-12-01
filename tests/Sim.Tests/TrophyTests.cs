using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Orcs' Grisly trophies (see "Grisly trophies" in docs/rules.md): once researched, an enemy unit an Orc kills costs
/// its friends near it half as much morale again as a death would (<see cref="TechEffectType.Trophies"/>,
/// <c>CombatSystem.Trophies.cs</c>).
/// </summary>
public class TrophyTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Orcs = 0;
    private const int Foes = 1;

    private static Simulation Flat(bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        sim.SetFaction(Orcs, "orcs");
        if (learn) sim.Economy.Grant(Orcs, sim.Content.Tech("orc_trophies"));
        return sim;
    }

    [Fact]
    public void GrislyTrophiesIsAnOrcsTechAfterWarDrums()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, Ground)).Content;
        var tech = db.Tech("orc_trophies");
        Assert.Equal("Grisly trophies", tech.Name);
        Assert.Equal("orcs", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "orc_war_drums");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Trophies, e.Type);
        Assert.Equal(50, e.Percent);
    }

    /// <summary>
    /// An Orc spearman cuts down a nearly dead enemy spearman with three of its friends standing by (holding their ground
    /// out of reach). Returns the morale each friend lost to the death, and the trophies taken.
    /// </summary>
    private static (int[] Lost, long Trophies) Kill(bool learn, int killerOwner = Orcs)
    {
        var sim = Flat(learn);
        int victim = sim.SpawnUnit(Foes, "spearman", 40, 40, Stand);
        var friends = new[]
        {
            sim.SpawnUnit(Foes, "spearman", 40, 45, Stand),
            sim.SpawnUnit(Foes, "spearman", 36, 44, Stand),
            sim.SpawnUnit(Foes, "spearman", 44, 44, Stand),
        };
        var all = new[] { victim, friends[0], friends[1], friends[2] };
        sim.Schedule(0, new StanceCommand(Foes, all, UnitStance.Hold));
        int orc = sim.SpawnUnit(killerOwner, "spearman", 40, 38, Stand);
        sim.Step();
        int o = sim.Units.IndexOf(orc);
        sim.Units.Hp[o] = 10_000; // nothing the victim does matters
        sim.Units.Hp[sim.Units.IndexOf(victim)] = 1;
        sim.Schedule(sim.Tick, new AttackCommand(killerOwner, new[] { orc }, victim));
        for (int t = 0; t < 10 * Tps && sim.Units.IndexOf(victim) >= 0; t++)
        {
            foreach (int f in friends) sim.Units.Morale[sim.Units.IndexOf(f)] = CombatSystem.MaxMorale;
            sim.Step();
        }
        Assert.True(sim.Units.IndexOf(victim) < 0, "the victim did not die");
        var lost = new int[friends.Length];
        for (int k = 0; k < friends.Length; k++) lost[k] = CombatSystem.MaxMorale - sim.Units.Morale[sim.Units.IndexOf(friends[k])];
        return (lost, sim.Combat.TrophiesTaken);
    }

    [Fact]
    public void AKillByAnOrcShakesTheDeadsFriendsHalfAsMuchAgain()
    {
        var (plain, none) = Kill(learn: false);
        var (trophy, taken) = Kill(learn: true);
        Assert.Equal(0, none);
        Assert.Equal(1, taken);
        for (int k = 0; k < plain.Length; k++)
        {
            Assert.True(plain[k] > 0, $"friend {k} lost no morale");
            // A second's recovery may land in the same tick; the loss is half as much again, give or take that point.
            Assert.InRange(trophy[k], plain[k] * 150 / 100 - 1, plain[k] * 150 / 100 + 1);
        }
    }

    [Fact]
    public void AnotherFactionsKillsTakeNoTrophies()
    {
        // The tech is the Orcs' (player 0); the same kill by player 2, who lacks it, shakes the friends as any death does.
        var (plain, _) = Kill(learn: false);
        var (other, taken) = Kill(learn: true, killerOwner: 2);
        Assert.Equal(0, taken);
        Assert.Equal(plain, other);
    }

    [Fact]
    public void NoTrophyFromYourOwnOrAWildBeast()
    {
        var sim = Flat();
        int a = sim.SpawnUnit(Orcs, "spearman", 40, 40, Stand);
        int b = sim.SpawnUnit(Orcs, "spearman", 42, 40, Stand);
        int c = sim.SpawnUnit(Foes, "spearman", 44, 40, Stand);
        sim.Step();
        int ia = sim.Units.IndexOf(a), ib = sim.Units.IndexOf(b), ic = sim.Units.IndexOf(c);
        Assert.Equal(0, sim.Combat.TrophyOf(ib, ia));
        Assert.Equal(50, sim.Combat.TrophyOf(ic, ia));
        Assert.Equal(0, sim.Combat.TrophyOf(ic, -1));
        Assert.Equal(0, sim.Combat.TrophyOf(ia, ic)); // the foe has no such tech
    }

    [Fact]
    public void TheTrophyNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"trophies\", \"percent\": 50", "\"type\": \"trophies\", \"percent\": 0");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'orc_trophies', effect 1:", e.Message);
    }
}
