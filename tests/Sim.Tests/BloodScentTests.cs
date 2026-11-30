using Rts.Sim.Content;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Reptilians' Blood in the water (see "Blood in the water" in docs/rules.md): once researched, a bleeding enemy
/// within 16 columns of a unit of theirs standing in the water is seen by them through the fog, hidden or not, and their
/// units lying in wait in the water go after it as far as they see (<see cref="TechEffectType.BloodScent"/>,
/// <c>CombatSystem.Scent.cs</c>).
/// </summary>
public class BloodScentTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4 (in a pool at 3)
    private const int Stand = Ground + 1;
    private const int Brood = 0;

    private static Simulation Flat(bool learn = true, bool fog = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 64, Ground));
        sim.Fog = fog;
        sim.SetFaction(Brood, "reptilians");
        if (learn) sim.Economy.Grant(Brood, sim.Content.Tech("reptile_blood_scent"));
        return sim;
    }

    private static void Pool(Simulation sim, int x0, int z0, int x1, int z1)
    {
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
            sim.World.Set(x, Ground, z, BlockType.Water);
    }

    private static int Spawn(Simulation sim, int owner, string unit, int x, int z, bool wet) =>
        sim.SpawnUnit(owner, unit, x, z, wet ? Ground : Stand);

    /// <summary>Gives unit id a bleeding wound on its torso that has long to bleed.</summary>
    private static void Cut(Simulation sim, int id)
    {
        var u = sim.Units;
        int i = u.IndexOf(id), at = i * Body.Parts + (int)BodyPart.Torso;
        u.Wounds[at] = 1;
        u.BleedLeft[at] = 30;
        u.Bleeding[i] |= (byte)(1 << (int)BodyPart.Torso);
    }

    private static void Run(Simulation sim, int ticks)
    {
        for (int t = 0; t < ticks; t++) sim.Step();
    }

    private static bool Sees(Simulation sim, int player, int id) => sim.Vision.SeesUnit(player, sim.Units.IndexOf(id));

    [Fact]
    public void BloodInTheWaterIsAReptilianTechAfterLurkersStrike()
    {
        var tech = ContentDb.Default.Tech("reptile_blood_scent");
        Assert.Equal("Blood in the water", tech.Name);
        Assert.Equal("reptilians", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "reptile_lurkers");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.BloodScent, e.Type);
        Assert.Equal(16, e.Radius);
    }

    [Fact]
    public void ABleedingEnemyNearTheBroodInTheWaterIsSeenThroughTheFog()
    {
        var sim = Flat();
        Pool(sim, 10, 20, 20, 40);
        int guard = Spawn(sim, Brood, "scale_guard", 15, 30, wet: true);
        int foe = Spawn(sim, 1, "spearman", 30, 30, wet: false); // 15 columns off, far past the guard's sight
        sim.Units.Stance[sim.Units.IndexOf(foe)] = UnitStance.Hold;
        Run(sim, 8);
        Assert.False(Sees(sim, Brood, foe)); // whole, it is not scented
        Cut(sim, foe);
        Run(sim, 2);
        Assert.True(sim.Combat.Scents(Brood, sim.Units.IndexOf(foe)));
        Assert.True(Sees(sim, Brood, foe));
        Assert.Equal(1, sim.Combat.Scentings);
        Assert.False(sim.Combat.Scents(1, sim.Units.IndexOf(guard)));
    }

    [Fact]
    public void NoScentFromDryLandFurtherOffOrWithoutTheTech()
    {
        foreach (var (learn, wet, x) in new[] { (false, true, 30), (true, false, 30), (true, true, 34) })
        {
            var sim = Flat(learn);
            Pool(sim, 10, 20, 20, 40);
            Spawn(sim, Brood, "scale_guard", wet ? 15 : 22, 30, wet);
            int foe = Spawn(sim, 1, "spearman", x + (wet ? 0 : 7), 30, wet: false);
            sim.Units.Stance[sim.Units.IndexOf(foe)] = UnitStance.Hold;
            Run(sim, 2);
            Cut(sim, foe);
            Run(sim, 8);
            Assert.False(sim.Combat.Scents(Brood, sim.Units.IndexOf(foe)));
            Assert.False(Sees(sim, Brood, foe));
        }
    }

    [Fact]
    public void ABleedingEnemyLyingHiddenInTheWaterIsScented()
    {
        var sim = Flat();
        Pool(sim, 10, 20, 50, 40);
        sim.SetFaction(1, "reptilians");
        Spawn(sim, Brood, "scale_guard", 15, 30, wet: true);
        int rival = Spawn(sim, 1, "scale_guard", 25, 30, wet: true); // a rival brood lying in the water, 10 off
        sim.Units.Stance[sim.Units.IndexOf(rival)] = UnitStance.Hold;
        Run(sim, 8);
        Assert.True(sim.Combat.Lurking(sim.Units.IndexOf(rival)));
        Assert.False(Sees(sim, Brood, rival));
        Cut(sim, rival);
        Run(sim, 2);
        Assert.True(Sees(sim, Brood, rival));
    }

    [Fact]
    public void UnitsLyingInWaitGoAfterABleedingEnemyFromFurtherOff()
    {
        foreach (bool bleeding in new[] { false, true })
        {
            var sim = Flat(fog: false);
            Pool(sim, 10, 20, 20, 40);
            int guard = Spawn(sim, Brood, "scale_guard", 15, 30, wet: true);
            int foe = Spawn(sim, 1, "spearman", 21, 30, wet: false); // 6 off: in sight, but further than a lurker springs
            sim.Units.Stance[sim.Units.IndexOf(foe)] = UnitStance.Hold;
            Run(sim, 1);
            if (bleeding) Cut(sim, foe);
            Run(sim, 4);
            int g = sim.Units.IndexOf(guard);
            Assert.Equal(bleeding ? foe : 0, sim.Units.Target[g]);
        }
    }

    [Fact]
    public void SameInputsSameHashWithTheScent()
    {
        ulong Play()
        {
            var sim = Flat();
            Pool(sim, 10, 20, 20, 40);
            Spawn(sim, Brood, "scale_guard", 15, 30, wet: true);
            int foe = Spawn(sim, 1, "spearman", 28, 30, wet: false);
            Run(sim, 2);
            Cut(sim, foe);
            Run(sim, 60);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
