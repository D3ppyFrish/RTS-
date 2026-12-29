using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Economy;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Computer players keeping casters (issue #729, <c>AiPlayer.Casters.cs</c>): from Easy up, once its casters have a use it
/// keeps <see cref="AiPlayer.CastersWanted"/> of them in its army and retrains them as they fall, brings in Basic magic to
/// train them when its starting ones are gone, and from Normal up its casters step back from the blades in a fight.
/// </summary>
public class AiCasterTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4

    /// <summary>A flat world with player 0's <paramref name="faction"/> start (its town hall, rich in goods) at (40, 40) and its first two techs.</summary>
    private static Simulation Town(string faction, string caster, int casters, int mana)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, Ground));
        sim.SetFaction(0, faction);
        sim.Map.Starts.Add(new StartArea(0, 40, Ground + 1, 40));
        sim.PlaceStartingBuildings();
        var hall = sim.Economy.TownHall(0)!;
        foreach (var g in new[] { Good.Food, Good.Wood, Good.Stone, Good.Iron }) hall.Stock[(int)g] = 800;
        foreach (var id in AiPlayer.TechOrder.Take(AiPlayer.DiscoveriesAfter)) sim.Economy.Grant(0, sim.Content.Tech(id));
        sim.Economy.Player(0).Mana = mana;
        for (int n = 0; n < casters; n++) sim.SpawnUnit(0, caster, hall.X + 6 + n, hall.Z + 6);
        return sim;
    }

    private static string? FirstResearch(Simulation sim, AiPlayer ai)
    {
        for (int t = 0; t < 20 * Tps; t++)
        {
            string? got = null;
            ai.Think(sim, c =>
            {
                if (c is ResearchCommand r) got ??= r.Tech;
                sim.Schedule(sim.Tick, c);
            });
            if (got != null) return got;
            sim.Step();
        }
        return null;
    }

    [Fact]
    public void WithItsCastersGoneAndManaBankedItResearchesBasicMagicToTrainMore()
    {
        foreach (var level in new[] { AiLevel.Easy, AiLevel.Normal, AiLevel.Hard })
        {
            Assert.Equal("basic_magic", FirstResearch(Town("kage", "shadow_caster", 0, 2 * AiPlayer.SpellMana), new AiPlayer(0, 1, level)));
            Assert.Equal("basic_magic", FirstResearch(Town("dwarves", "runesmith", AiPlayer.SpellCasters - 1, 2 * AiPlayer.SpellMana), new AiPlayer(0, 1, level)));
        }
        // Without the mana it keeps to its order; nor does Classic, nor one told not to keep casters.
        Assert.NotEqual("basic_magic", FirstResearch(Town("kage", "shadow_caster", 0, AiPlayer.SpellMana - 1), new AiPlayer(0, 1, AiLevel.Hard)));
        Assert.NotEqual("basic_magic", FirstResearch(Town("kage", "shadow_caster", 0, 2 * AiPlayer.SpellMana), new AiPlayer(0, 1, AiLevel.Classic)));
        Assert.NotEqual("basic_magic", FirstResearch(Town("kage", "shadow_caster", 0, 2 * AiPlayer.SpellMana), new AiPlayer(0, 1, AiLevel.Hard) { KeepsCasters = false }));
    }

    [Fact]
    public void TheElvesBringInBasicMagicForTheirDruidsWhateverTheirMana()
    {
        // Grasping roots cost no mana: with their druids gone the Elves still want more, for the roots.
        Assert.Equal("basic_magic", FirstResearch(Town("elves", "druid", 0, 0), new AiPlayer(0, 1, AiLevel.Hard)));
    }

    [Fact]
    public void ItWantsTwoToFourCastersByTheSizeOfItsArmy()
    {
        var sim = Town("kage", "shadow_caster", 0, 2 * AiPlayer.SpellMana);
        sim.Economy.Grant(0, sim.Content.Tech("basic_magic"));
        var caster = sim.Content.Unit("shadow_caster");
        var ai = new AiPlayer(0, 1, AiLevel.Hard);
        Assert.Equal(AiPlayer.CastersLeast, ai.CastersWanted(sim, caster, 0));
        Assert.Equal(AiPlayer.CastersLeast, ai.CastersWanted(sim, caster, 2 * AiPlayer.CasterSoldiers + AiPlayer.CasterSoldiers - 1));
        Assert.Equal(AiPlayer.CastersLeast + 1, ai.CastersWanted(sim, caster, 3 * AiPlayer.CasterSoldiers));
        Assert.Equal(AiPlayer.CastersMost, ai.CastersWanted(sim, caster, 100));
        // None for a unit that is no caster, or at Classic, or before Basic magic lets it train them.
        Assert.Equal(0, ai.CastersWanted(sim, sim.Content.Unit("kunoichi"), 100));
        Assert.Equal(0, new AiPlayer(0, 1, AiLevel.Classic).CastersWanted(sim, caster, 100));
        Assert.Equal(0, ai.CastersWanted(Town("kage", "shadow_caster", 0, 2 * AiPlayer.SpellMana), caster, 100));
    }

    [Fact]
    public void CastersHaveAUseWithTheManaOrATechOfTheirs()
    {
        var sim = Town("kage", "shadow_caster", 0, 0);
        sim.Economy.Grant(0, sim.Content.Tech("basic_magic"));
        var caster = sim.Content.Unit("shadow_caster");
        var ai = new AiPlayer(0, 1, AiLevel.Hard);
        Assert.Equal(0, ai.CastersWanted(sim, caster, 20)); // no mana, no spell: they are soldiers like any other
        sim.Economy.Grant(0, sim.Content.Tech("kage_shadow_step"));
        Assert.Equal(AiPlayer.CastersLeast, ai.CastersWanted(sim, caster, 20));
    }

    [Fact]
    public void TheBarracksTrainsCastersFirstWhileItHasTooFew()
    {
        var sim = Town("kage", "shadow_caster", 0, 2 * AiPlayer.SpellMana);
        sim.Economy.Grant(0, sim.Content.Tech("basic_magic"));
        var caster = sim.Content.Unit("shadow_caster");
        var ai = new AiPlayer(0, 1, AiLevel.Hard);
        Assert.Equal(AiPlayer.CasterWeight, ai.TrainWeight(sim, caster));
        foreach (var id in new[] { "kunoichi", "shinobi", "shuriken_thrower" })
            Assert.True(ai.TrainWeight(sim, sim.Content.Unit(id)) < AiPlayer.CasterWeight, id);

        // With as many as it wants, a caster weighs as any unit does again.
        var hall = sim.Economy.TownHall(0)!;
        for (int n = 0; n < AiPlayer.CastersLeast; n++) sim.SpawnUnit(0, "shadow_caster", hall.X + 6 + n, hall.Z + 6);
        Assert.True(ai.TrainWeight(sim, caster) < AiPlayer.CasterWeight);
        // And one that is told not to keep casters weighs them as before.
        var before = Town("kage", "shadow_caster", 0, 2 * AiPlayer.SpellMana);
        before.Economy.Grant(0, before.Content.Tech("basic_magic"));
        Assert.True(new AiPlayer(0, 1, AiLevel.Hard) { KeepsCasters = false }.TrainWeight(before, caster) < AiPlayer.CasterWeight);
    }

    /// <summary>Its town with a caster at home and a rival swordsman coming at it, played for a few seconds.</summary>
    private static (Simulation Sim, AiPlayer Ai, int Caster, int Foe) Raided(bool keeps)
    {
        var sim = Town("settlers", "mage", 0, 0);
        var hall = sim.Economy.TownHall(0)!;
        int x = hall.MaxX + 6, z = hall.MaxZ + 6;
        int caster = sim.SpawnUnit(0, "mage", x, z);
        for (int n = 0; n < 3; n++) sim.SpawnUnit(0, "spearman", x - 4 - n, z - 4);
        int foe = sim.SpawnUnit(1, "spearman", x + 2, z + 1);
        var ai = new AiPlayer(0, 1, AiLevel.Hard) { KeepsCasters = keeps };
        for (int t = 0; t < 6 * Tps; t++)
        {
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        return (sim, ai, caster, foe);
    }

    [Fact]
    public void ItsCastersStepBackFromTheBlades()
    {
        var (_, ai, _, _) = Raided(keeps: true);
        Assert.True(ai.CasterCovers > 0);
        var (_, before, _, _) = Raided(keeps: false);
        Assert.Equal(0, before.CasterCovers);
    }
}
