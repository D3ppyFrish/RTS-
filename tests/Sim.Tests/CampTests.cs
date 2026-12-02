using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Settlers' Camp followers (see "Camp followers" in docs/rules.md): once researched, their units out of the fight
/// within 8 columns of one of their carts heal as at home (<see cref="TechEffectType.CampFollowers"/>,
/// <see cref="CombatSystem.InCamp"/>).
/// </summary>
public class CampTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;
    // Players are given the factions in data order.
    private const int Settlers = 0, Orcs = 1;

    private static Simulation Flat(bool learn = true)
    {
        var sim = new Simulation(new RegionMap(1, TestWorlds.Flat(96, 16, 96, Ground)));
        sim.Fog = false;
        if (learn) sim.Economy.Grant(Settlers, sim.Content.Tech("settler_camp"));
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);
    private static int Hp(Simulation sim, int id) => sim.Units.Hp[Index(sim, id)];

    private static int Hurt(Simulation sim, int owner, string unit, int x, int z)
    {
        int id = sim.SpawnUnit(owner, unit, x, z);
        sim.Units.Hp[Index(sim, id)] = sim.Content.Unit(unit).MaxHp / 2;
        return id;
    }

    [Fact]
    public void CampFollowersIsASettlersTechAfterForcedMarch()
    {
        var tech = ContentDb.Default.Tech("settler_camp");
        Assert.Equal("Camp followers", tech.Name);
        Assert.Equal("settlers", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "settler_march");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.CampFollowers, e.Type);
        Assert.Equal(8, e.Radius);
    }

    [Fact]
    public void AWoundedSoldierBesideACartHealsAsAtHome()
    {
        var sim = Flat();
        var rules = sim.Content.Combat;
        int max = sim.Content.Unit("spearman").MaxHp;
        sim.SpawnUnit(Settlers, "cart", 40, 40);
        int near = Hurt(sim, Settlers, "spearman", 46, 40);
        int far = Hurt(sim, Settlers, "spearman", 70, 70);
        Assert.True(sim.Combat.InCamp(Index(sim, near)));
        Assert.False(sim.Combat.InCamp(Index(sim, far)));

        sim.Run(rules.RecoveryDelayTicks + Tps);
        Assert.True(sim.Combat.Healing(Index(sim, near), out bool home) && home);
        Assert.True(sim.Combat.Healing(Index(sim, far), out bool farHome) && !farHome);
        int nearBefore = Hp(sim, near), farBefore = Hp(sim, far);
        sim.Run(20 * Tps);
        int fast = Hp(sim, near) - nearBefore, slow = Hp(sim, far) - farBefore;
        Assert.True(fast >= (Fix64.FromInt(max) * rules.HomeRecoveryPercent * 20 / 100).FloorToInt() - 1);
        Assert.True(fast > 4 * slow);
    }

    [Fact]
    public void WithoutTheTechACartIsNoCamp()
    {
        var sim = Flat(learn: false);
        sim.SpawnUnit(Settlers, "cart", 40, 40);
        int near = Hurt(sim, Settlers, "spearman", 44, 40);
        Assert.False(sim.Combat.InCamp(Index(sim, near)));
        sim.Run(sim.Content.Combat.RecoveryDelayTicks + Tps);
        Assert.True(sim.Combat.Healing(Index(sim, near), out bool home) && !home);
    }

    [Fact]
    public void TheCampReachesEightColumnsAndFourLevels()
    {
        var sim = Flat();
        sim.SpawnUnit(Settlers, "cart", 40, 40);
        int eight = sim.SpawnUnit(Settlers, "spearman", 48, 40);
        int nine = sim.SpawnUnit(Settlers, "spearman", 40, 49);
        int corner = sim.SpawnUnit(Settlers, "spearman", 46, 46); // 8.5 columns off
        Assert.True(sim.Combat.InCamp(Index(sim, eight)));
        Assert.False(sim.Combat.InCamp(Index(sim, nine)));
        Assert.False(sim.Combat.InCamp(Index(sim, corner)));
        sim.Units.Y[Index(sim, eight)] += CombatSystem.MoraleHeight + 1;
        Assert.False(sim.Combat.InCamp(Index(sim, eight)));
    }

    [Fact]
    public void OnlyTheOwnersCartsAndNotPackPoniesMakeACamp()
    {
        var sim = Flat();
        sim.SpawnUnit(Orcs, "cart", 40, 40);
        sim.SpawnUnit(Settlers, "pack_pony", 60, 60);
        int byRivalCart = sim.SpawnUnit(Settlers, "spearman", 43, 40);
        int byPony = sim.SpawnUnit(Settlers, "spearman", 63, 60);
        Assert.False(sim.Combat.InCamp(Index(sim, byRivalCart)));
        Assert.False(sim.Combat.InCamp(Index(sim, byPony)));

        // A rival's soldier beside a Settlers cart heals only as in the field.
        var other = Flat();
        other.SpawnUnit(Settlers, "cart", 40, 40);
        int rival = Hurt(other, Orcs, "spearman", 43, 40);
        Assert.False(other.Combat.InCamp(Index(other, rival)));
    }

    [Fact]
    public void ACartKilledEndsTheCamp()
    {
        var sim = Flat();
        int cart = sim.SpawnUnit(Settlers, "cart", 40, 40);
        int soldier = sim.SpawnUnit(Settlers, "spearman", 44, 40);
        Assert.True(sim.Combat.InCamp(Index(sim, soldier)));
        sim.Units.Hp[Index(sim, cart)] = 0;
        Assert.False(sim.Combat.InCamp(Index(sim, soldier)));
    }

    [Fact]
    public void ComputerPlayersResearchItAfterMentors()
    {
        foreach (var order in new[] { AiPlayer.TechOrder, AiPlayer.HardTechOrder })
        {
            var list = order.ToList();
            Assert.Contains("settler_camp", list);
            Assert.True(list.IndexOf("settler_camp") > list.IndexOf("settler_mentors"));
        }
    }
}
