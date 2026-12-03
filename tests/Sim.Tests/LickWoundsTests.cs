using Rts.Sim.Content;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Clan Kage's Lick their wounds (see "Lick their wounds" in docs/rules.md): once researched, a unit of theirs that is
/// hiding (standing still with camouflage) heals 2% of its most hit points a second at once, without waiting out the
/// recovery delay (<see cref="TechEffectType.LickWounds"/>, <c>CombatSystem.LickWounds.cs</c>).
/// </summary>
public class LickWoundsTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Kage = 0, Settlers = 1;

    private static Simulation Flat(bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        sim.SetFaction(Kage, "kage");
        if (learn) sim.Economy.Grant(Kage, sim.Content.Tech("kage_lick_wounds"));
        return sim;
    }

    /// <summary>Spawns a unit far from anyone's town, lets it settle a tick, then sets its hit points to the given percent of its most.</summary>
    private static int Hurt(Simulation sim, int owner, string unit, int percent, int x = 40)
    {
        int id = sim.SpawnUnit(owner, unit, x, 40, Stand);
        sim.Step();
        int i = sim.Units.IndexOf(id);
        sim.Units.Hp[i] = sim.MaxHpOf(i) * percent / 100;
        return i;
    }

    /// <summary>Hit points unit i gets back over the given seconds, kept just out of a fight all along (never resting).</summary>
    private static int HealedFresh(Simulation sim, int i, int seconds)
    {
        int id = sim.Units.Id[i];
        int was = sim.Units.Hp[i];
        for (int t = 0; t < seconds * Tps; t++)
        {
            sim.Units.LastFight[sim.Units.IndexOf(id)] = sim.Tick;
            sim.Step();
        }
        return sim.Units.Hp[sim.Units.IndexOf(id)] - was;
    }

    [Fact]
    public void LickTheirWoundsIsAKageTechAfterStrikeFromTheShadows()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, Ground)).Content;
        var tech = db.Tech("kage_lick_wounds");
        Assert.Equal("Lick their wounds", tech.Name);
        Assert.Equal("kage", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "kage_shadow_strike");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.LickWounds, e.Type);
        Assert.Equal(2, e.Percent);
    }

    [Fact]
    public void AHidingKunoichiHealsAtOnce()
    {
        var sim = Flat();
        int i = Hurt(sim, Kage, "kunoichi", 20);
        Assert.True(sim.Combat.Hiding(i));
        Assert.Equal(2, sim.Combat.LickOf(i));
        Assert.True(sim.Combat.LickingWounds(i));
        int max = sim.MaxHpOf(i);
        int healed = HealedFresh(sim, i, 10);
        // 2% of its most hit points a second, for 10 seconds (a whole hit point or so either way for the spread).
        int expected = max * 2 * 10 / 100;
        Assert.InRange(healed, expected - 2, expected + 1);
        Assert.Equal(healed, sim.Combat.WoundsLicked);
    }

    [Fact]
    public void WithoutTheTechAHidingUnitWaitsOutTheFight()
    {
        var sim = Flat(learn: false);
        int i = Hurt(sim, Kage, "kunoichi", 20);
        Assert.True(sim.Combat.Hiding(i));
        Assert.Equal(0, sim.Combat.LickOf(i));
        Assert.Equal(0, HealedFresh(sim, i, 5));
    }

    [Fact]
    public void AWalkingUnitDoesNotLickItsWounds()
    {
        var sim = Flat();
        int i = Hurt(sim, Kage, "shinobi", 20);
        int id = sim.Units.Id[i];
        sim.Schedule(sim.Tick, new MoveCommand(Kage, new[] { id }, 90, 40, Stand));
        sim.Step();
        i = sim.Units.IndexOf(id);
        Assert.False(sim.Combat.Hiding(i));
        Assert.Equal(0, sim.Combat.LickOf(i));
        Assert.Equal(0, HealedFresh(sim, i, 3));
    }

    [Fact]
    public void UnitsThatCannotHideAndOtherPlayersAreNotHealed()
    {
        var sim = Flat();
        // A shuriken thrower has no camouflage, so it never hides.
        int thrower = Hurt(sim, Kage, "shuriken_thrower", 50);
        Assert.False(sim.Combat.Hiding(thrower));
        Assert.Equal(0, sim.Combat.LickOf(thrower));
        // Another side's kunoichi (they took the clan's units in test mode) has no such tech.
        Assert.Equal(0, sim.Combat.LickOf(Hurt(sim, Settlers, "kunoichi", 50, 70)));
    }

    [Fact]
    public void TheLickNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"lick_wounds\", \"percent\": 2", "\"type\": \"lick_wounds\", \"percent\": 0");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'kage_lick_wounds', effect 1:", e.Message);
    }
}
