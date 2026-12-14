using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Clan Kage's plague (see "Clan Kage" in docs/rules.md, <c>Units/CombatSystem.Plague.cs</c>): once researched, a shadow
/// caster's bolt that lands makes the enemy struck sick; the sick lose hit points, pass it on to the units of their own
/// side beside them, get over it and cannot catch it again for a while. A healer cures it; the clan never catches it.
/// </summary>
public class PlagueTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(int size = 64, bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = false;
        sim.SetFaction(0, "kage");
        if (learn) Learn(sim, 0);
        return sim;
    }

    private static void Learn(Simulation sim, int player) => sim.Economy.Grant(player, sim.Content.Tech("kage_plague"));

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static PlagueRules Rules => ContentDb.Default.Combat.Plague;

    /// <summary>Makes the unit sick, as a carrier's blow would.</summary>
    private static void Sicken(Simulation sim, int id) => sim.Units.Plagued[Index(sim, id)] = sim.Content.Combat.Plague.Ticks;

    [Fact]
    public void PlagueIsClanKagesTechForTheirShadowCasters()
    {
        var content = ContentDb.Default;
        var tech = content.Tech("kage_plague");
        Assert.Equal("kage", tech.Faction?.Id);
        Assert.Contains("kage_shadow_step", tech.Requires.Select(t => t.Id));
        Assert.Equal(new[] { "shadow_caster" }, tech.Effects.Where(e => e.Type == TechEffectType.Plague).Select(e => e.Unit!.Id));
        var rules = content.Combat.Plague;
        Assert.Equal((24 * Tps, 1, 2, 4 * Tps, 60 * Tps), (rules.Ticks, rules.Damage, rules.Spread, rules.EveryTicks, rules.ImmuneTicks));

        var sim = Flat(learn: false);
        int caster = sim.SpawnUnit(0, "shadow_caster", 20, 20, Stand);
        int kunoichi = sim.SpawnUnit(0, "kunoichi", 22, 20, Stand);
        var def = sim.Content.Unit("shadow_caster");
        Assert.False(sim.Combat.CarriesPlague(Index(sim, caster), def)); // not before the tech
        Learn(sim, 0);
        Assert.True(sim.Combat.CarriesPlague(Index(sim, caster), def));
        Assert.False(sim.Combat.CarriesPlague(Index(sim, kunoichi), sim.Content.Unit("kunoichi"))); // only the casters' bolts
    }

    /// <summary>
    /// The wild side (monsters and their kin) plays no faction of the data (its index is -1): asking whether its units
    /// are plague-free must say no, not run off the end of the list (it crashed a free-for-all, issue #324).
    /// </summary>
    [Fact]
    public void TheWildSideIsNotPlagueFreeAndAskingDoesNotCrash()
    {
        var sim = Flat();
        Assert.Equal(-1, sim.FactionOf(Simulation.WildPlayer).Index);
        Assert.False(sim.Economy.PlagueFree(Simulation.WildPlayer));
        Assert.True(sim.Economy.PlagueFree(0)); // Clan Kage
        Assert.False(sim.Economy.PlagueFree(1));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACastersBoltMakesTheEnemyStruckSickOnlyWithTheTech(bool learn)
    {
        var sim = Flat(learn: learn);
        sim.SpawnUnit(0, "shadow_caster", 20, 20, Stand);
        int spear = sim.SpawnUnit(1, "spearman", 26, 20, Stand);
        sim.Schedule(0, new StanceCommand(1, new[] { spear }, UnitStance.Hold));
        for (int s = 0; s < 10 * Tps && sim.Combat.PlagueStruck == 0; s++) sim.Run(1);
        int t = Index(sim, spear);
        Assert.Equal(learn, sim.Combat.IsPlagued(t));
        Assert.Equal(learn ? 1 : 0, sim.Combat.PlagueStruck);
    }

    [Fact]
    public void TheSickLoseHitPointsEverySecondUntilTheyAreOverIt()
    {
        var sim = Flat();
        int sick = sim.SpawnUnit(1, "spearman", 20, 20, Stand);
        int well = sim.SpawnUnit(1, "spearman", 40, 20, Stand); // far off: it does not catch it
        Sicken(sim, sick);
        sim.Run(10 * Tps);
        int lost = sim.Units.Hp[Index(sim, well)] - sim.Units.Hp[Index(sim, sick)];
        Assert.InRange(lost, 9 * Rules.Damage, 11 * Rules.Damage);
        Assert.False(sim.Combat.IsPlagued(Index(sim, well)));

        sim.Run(Rules.Ticks - 10 * Tps + 1);
        int i = Index(sim, sick);
        Assert.False(sim.Combat.IsPlagued(i));
        Assert.True(sim.Combat.PlagueImmune(i));
        int hp = sim.Units.Hp[i];
        sim.Run(5 * Tps);
        Assert.True(sim.Units.Hp[Index(sim, sick)] >= hp); // over it: no more lost
    }

    [Fact]
    public void ItCanKill()
    {
        var sim = Flat();
        int worker = sim.SpawnUnit(1, "worker", 20, 20, Stand);
        sim.Units.Hp[Index(sim, worker)] = 3;
        Sicken(sim, worker);
        sim.Run(5 * Tps);
        Assert.True(Index(sim, worker) < 0 || sim.Units.Hp[Index(sim, worker)] <= 0);
    }

    [Fact]
    public void TheSickPassItToTheNearestOfTheirOwnSideBesideThem()
    {
        var sim = Flat();
        int sick = sim.SpawnUnit(1, "spearman", 20, 20, Stand);
        int near = sim.SpawnUnit(1, "spearman", 21, 20, Stand); // nearest, within 2 columns
        int next = sim.SpawnUnit(1, "spearman", 20, 22, Stand); // within 2 columns, further
        int far = sim.SpawnUnit(1, "spearman", 30, 20, Stand); // out of reach
        int rival = sim.SpawnUnit(2, "spearman", 20, 21, Stand); // beside it, but another side's
        sim.Schedule(0, new StanceCommand(1, new[] { sick, near, next, far }, UnitStance.Hold));
        sim.Schedule(0, new StanceCommand(2, new[] { rival }, UnitStance.Hold));
        Sicken(sim, sick);
        for (int s = 0; s <= Rules.EveryTicks && sim.Combat.PlagueCaught == 0; s++) sim.Run(1);
        Assert.Equal(1, sim.Combat.PlagueCaught); // the first pass goes to the nearest
        Assert.True(sim.Combat.IsPlagued(Index(sim, near)));
        Assert.False(sim.Combat.IsPlagued(Index(sim, next)));
        // In time it runs through the whole crowd beside it, but never to the far one nor across to another side.
        sim.Run(4 * Rules.EveryTicks);
        Assert.True(sim.Combat.IsPlagued(Index(sim, next)));
        Assert.False(sim.Combat.IsPlagued(Index(sim, far)));
        Assert.False(sim.Combat.IsPlagued(Index(sim, rival)));
    }

    [Fact]
    public void OneOverItCannotCatchItAgainForAWhile()
    {
        var sim = Flat();
        int a = sim.SpawnUnit(1, "spearman", 20, 20, Stand);
        int b = sim.SpawnUnit(1, "spearman", 40, 20, Stand);
        sim.Schedule(0, new StanceCommand(1, new[] { a, b }, UnitStance.Hold));
        Sicken(sim, a);
        sim.Run(Rules.Ticks + 1);
        Assert.True(sim.Combat.PlagueImmune(Index(sim, a)));
        Assert.False(sim.Combat.Catches(Index(sim, a)));
        sim.Run(Rules.ImmuneTicks);
        Assert.False(sim.Combat.PlagueImmune(Index(sim, a)));
        Assert.True(sim.Combat.Catches(Index(sim, a)));
    }

    [Fact]
    public void ClanKageMachinesAndMonstersNeverCatchIt()
    {
        var sim = Flat(learn: false); // the clan never catches it, researched or not
        int rat = sim.SpawnUnit(0, "kunoichi", 20, 20, Stand);
        int ratWorker = sim.SpawnUnit(0, "worker", 22, 20, Stand);
        int catapult = sim.SpawnUnit(1, "catapult", 30, 20, Stand);
        int wolf = sim.SpawnUnit(Simulation.WildPlayer, "wolf", 40, 40, Stand);
        int spear = sim.SpawnUnit(1, "spearman", 30, 30, Stand);
        Assert.False(sim.Combat.Catches(Index(sim, rat)));
        Assert.False(sim.Combat.Catches(Index(sim, ratWorker)));
        Assert.False(sim.Combat.Catches(Index(sim, catapult)));
        Assert.False(sim.Combat.Catches(Index(sim, wolf)));
        Assert.True(sim.Combat.Catches(Index(sim, spear)));
    }

    [Fact]
    public void AHealerCuresIt()
    {
        var sim = Flat();
        int sick = sim.SpawnUnit(1, "spearman", 20, 20, Stand);
        int healer = sim.SpawnUnit(1, "healer", 24, 20, Stand); // within its reach, out of the sickness's
        sim.Schedule(0, new StanceCommand(1, new[] { sick, healer }, UnitStance.Hold));
        Sicken(sim, sick);
        for (int s = 0; s < 10 * Tps && sim.Combat.PlagueCured == 0; s++) sim.Run(1);
        Assert.Equal(1, sim.Combat.PlagueCured);
        int i = Index(sim, sick);
        Assert.False(sim.Combat.IsPlagued(i));
        Assert.True(sim.Combat.PlagueImmune(i));
    }

    [Fact]
    public void SameInputsGiveTheSameHashWithThePlagueAbout()
    {
        ulong Play()
        {
            var sim = Flat();
            sim.SpawnUnit(0, "shadow_caster", 20, 20, Stand);
            for (int k = 0; k < 6; k++) sim.SpawnUnit(1, "spearman", 26 + k % 3, 20 + k / 3, Stand);
            sim.Run(30 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
