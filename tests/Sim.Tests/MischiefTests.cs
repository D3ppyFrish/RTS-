using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Fey's Mischief (see "Mischief" in docs/rules.md): once researched, a sprite's blow that lands on an enemy unit
/// fighting another unit deals 50% more (<see cref="TechEffectType.Mischief"/>, <c>CombatSystem.Mischief.cs</c>).
/// </summary>
public class MischiefTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;
    private const int Fey = 0, Rival = 1;

    private static Simulation Flat(bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.Fog = false;
        sim.SetFaction(Fey, "fey");
        if (learn) sim.Economy.Grant(Fey, sim.Content.Tech("fey_mischief"));
        return sim;
    }

    private static int Spawn(Simulation sim, int owner, string unit, int x, int z)
    {
        int id = sim.SpawnUnit(owner, unit, x, z);
        sim.Step();
        return sim.Units.IndexOf(id);
    }

    [Fact]
    public void MischiefIsAFeyTechForTheirSprites()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("fey_mischief");
        Assert.Equal("Mischief", tech.Name);
        Assert.Equal("fey", tech.Faction?.Id);
        Assert.Contains(db.Tech("fey_glamour"), tech.Requires);
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Mischief, e.Type);
        Assert.Equal(50, e.Percent);
        Assert.Equal("sprite", e.Unit!.Id);
        Assert.Contains("fey_mischief", AiPlayer.TechOrder);
        Assert.Contains("fey_mischief", AiPlayer.HardTechOrder);

        var sim = Flat(learn: false);
        var sprite = sim.Content.Unit("sprite");
        Assert.Equal(0, sim.Economy.MischiefOf(Fey, sprite));
        sim.Economy.Grant(Fey, sim.Content.Tech("fey_mischief"));
        Assert.Equal(50, sim.Economy.MischiefOf(Fey, sprite));
        Assert.Equal(0, sim.Economy.MischiefOf(Fey, sim.Content.Unit("wisp"))); // only the sprites
        Assert.Equal(0, sim.Economy.MischiefOf(Rival, sprite)); // only the player who researched it
    }

    [Fact]
    public void OnlyAFoeFightingSomeoneElseIsCaughtOffGuard()
    {
        var sim = Flat();
        int sprite = Spawn(sim, Fey, "sprite", 20, 30);
        int other = Spawn(sim, Fey, "sprite", 22, 30);
        int wisp = Spawn(sim, Fey, "wisp", 20, 26);
        int foe = Spawn(sim, Rival, "spearman", 21, 30);
        var u = sim.Units;

        u.Target[foe] = 0;
        Assert.Equal(0, sim.Combat.MischiefOf(sprite, foe)); // fighting nobody
        u.Target[foe] = u.Id[sprite];
        Assert.Equal(0, sim.Combat.MischiefOf(sprite, foe)); // fighting the striker itself
        Assert.Equal(50, sim.Combat.MischiefOf(other, foe)); // the other sprite comes at it from the side
        Assert.Equal(0, sim.Combat.MischiefOf(wisp, foe)); // a shot, not a blow
        Assert.Equal(0, sim.Combat.MischiefOf(foe, sprite)); // the rival has no Mischief
        Assert.Equal(0, sim.Combat.MischiefOf(sprite, other)); // its own side

        var plain = Flat(learn: false);
        int s1 = Spawn(plain, Fey, "sprite", 20, 30);
        int s2 = Spawn(plain, Fey, "sprite", 22, 30);
        int f = Spawn(plain, Rival, "spearman", 21, 30);
        plain.Units.Target[f] = plain.Units.Id[s1];
        Assert.Equal(0, plain.Combat.MischiefOf(s2, f));
    }

    /// <summary>
    /// Hit points a sprite takes off a tough spearman in a few seconds, the spearman held fighting a decoy sprite (kept
    /// asleep each tick, so only the striker's blows count) or the striker itself.
    /// </summary>
    private static (int Dealt, long Mischiefs) Flank(bool learn, bool decoy)
    {
        var sim = Flat(learn);
        int foeId = sim.SpawnUnit(Rival, "spearman", 30, 30);
        int strikerId = sim.SpawnUnit(Fey, "sprite", 29, 30);
        int decoyId = sim.SpawnUnit(Fey, "sprite", 31, 30);
        sim.Schedule(0, new StanceCommand(Rival, new[] { foeId }, UnitStance.Hold));
        sim.Schedule(0, new StanceCommand(Fey, new[] { strikerId, decoyId }, UnitStance.Hold));
        sim.Step();
        var u = sim.Units;
        int f = u.IndexOf(foeId), d = u.IndexOf(decoyId), s = u.IndexOf(strikerId);
        u.Hp[f] = 10_000; // it outlasts the test, so every blow counts
        u.Morale[f] = 1000;
        u.Hp[d] = u.Hp[s] = 10_000; // nobody falls
        sim.Schedule(sim.Tick, new AttackCommand(Fey, new[] { strikerId }, foeId));
        sim.Schedule(sim.Tick, new AttackCommand(Rival, new[] { foeId }, decoy ? decoyId : strikerId));
        for (int k = 0; k < 6 * Tps; k++)
        {
            u.Asleep[u.IndexOf(decoyId)] = Tps; // the decoy only draws the foe's eye: kept from striking it
            sim.Step();
        }
        f = u.IndexOf(foeId);
        return (10_000 - u.Hp[f], sim.Combat.Mischiefs);
    }

    [Fact]
    public void ASpriteStrikesHarderAtAFoeLookingElsewhere()
    {
        var (plain, none) = Flank(learn: false, decoy: true);
        var (sly, mischiefs) = Flank(learn: true, decoy: true);
        Assert.Equal(0, none);
        Assert.True(mischiefs > 0);
        Assert.True(plain > 0);
        Assert.True(sly > plain * 13 / 10, $"sly {sly}, plain {plain}");

        var (facePlain, _) = Flank(learn: false, decoy: false);
        var (face, faceMischiefs) = Flank(learn: true, decoy: false);
        Assert.Equal(0, faceMischiefs);
        Assert.Equal(facePlain, face);
    }

    [Fact]
    public void TheMischiefNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"unit\": \"sprite\", \"percent\": 50", "\"unit\": \"sprite\", \"percent\": 0");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'fey_mischief', effect 1:", e.Message);
    }
}
