using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Computer players and their casters' spells (<see cref="AiPlayer.CasterSpells"/>): from Easy up, a spell tech comes in
/// after its first two techs once it has <see cref="AiPlayer.SpellCasters"/> casters for it and
/// <see cref="AiPlayer.SpellMana"/> mana, and its enchanters step up to a bunch just out of range to sleep it.
/// </summary>
public class AiSpellResearchTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4

    /// <summary>A flat world with player 0's Fey start (its town hall, rich in goods) at (40, 40), its first two techs and Glamour.</summary>
    private static Simulation FeyTown(int enchanters, int mana)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, Ground));
        sim.SetFaction(0, "fey");
        sim.Map.Starts.Add(new StartArea(0, 40, Ground + 1, 40));
        sim.PlaceStartingBuildings();
        var hall = sim.Economy.TownHall(0)!;
        foreach (var g in new[] { Good.Food, Good.Wood, Good.Stone, Good.Iron }) hall.Stock[(int)g] = 800;
        foreach (var id in AiPlayer.TechOrder.Take(AiPlayer.DiscoveriesAfter).Append("fey_glamour")) sim.Economy.Grant(0, sim.Content.Tech(id));
        sim.Economy.Player(0).Mana = mana;
        for (int n = 0; n < enchanters; n++) sim.SpawnUnit(0, "enchanter", hall.X + 6 + n, hall.Z + 6);
        return sim;
    }

    private static string? FirstResearch(Simulation sim, AiLevel level)
    {
        var ai = new AiPlayer(0, 1, level);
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
    public void EverySpellInTheListIsAFactionTechThatTeachesAUnit()
    {
        var content = ContentDb.Default;
        foreach (var id in AiPlayer.CasterSpells)
        {
            var tech = content.Tech(id);
            Assert.NotNull(tech.Faction);
            Assert.Contains(tech.Effects, e => e.Unit != null);
        }
    }

    [Fact]
    public void WithEnchantersAndManaTheFeyResearchEnchantedSleepNext()
    {
        foreach (var level in new[] { AiLevel.Easy, AiLevel.Normal, AiLevel.Hard })
            Assert.Equal("fey_slumber", FirstResearch(FeyTown(AiPlayer.SpellCasters, 2 * AiPlayer.SpellMana), level));
    }

    [Fact]
    public void WithoutTheCastersOrTheManaItKeepsToItsOrder()
    {
        foreach (var level in new[] { AiLevel.Normal, AiLevel.Hard })
        {
            Assert.NotEqual("fey_slumber", FirstResearch(FeyTown(AiPlayer.SpellCasters - 1, 2 * AiPlayer.SpellMana), level));
            Assert.NotEqual("fey_slumber", FirstResearch(FeyTown(AiPlayer.SpellCasters, AiPlayer.SpellMana - 1), level));
        }
        // Classic goes down its order as it always has.
        Assert.NotEqual("fey_slumber", FirstResearch(FeyTown(AiPlayer.SpellCasters, 2 * AiPlayer.SpellMana), AiLevel.Classic));
    }

    [Fact]
    public void TheFeyLearnGlamourFirstOnceTheyHaveEnchanters()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, Ground));
        sim.SetFaction(0, "fey");
        sim.Map.Starts.Add(new StartArea(0, 40, Ground + 1, 40));
        sim.PlaceStartingBuildings();
        var hall = sim.Economy.TownHall(0)!;
        foreach (var g in new[] { Good.Food, Good.Wood, Good.Stone, Good.Iron }) hall.Stock[(int)g] = 800;
        foreach (var id in AiPlayer.TechOrder.Take(AiPlayer.DiscoveriesAfter)) sim.Economy.Grant(0, sim.Content.Tech(id));
        sim.Economy.Player(0).Mana = 2 * AiPlayer.SpellMana;
        for (int n = 0; n < AiPlayer.SpellCasters; n++) sim.SpawnUnit(0, "enchanter", hall.X + 6 + n, hall.Z + 6);
        // Enchanted sleep needs Glamour first: Glamour comes in, not the sleep it cannot research yet.
        Assert.Equal("fey_glamour", FirstResearch(sim, AiLevel.Hard));
    }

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

    [Fact]
    public void CastersWithoutBasicMagicBringItInFirstThenTheirSpell()
    {
        // Computer players start with their casters but no Basic magic, which every spell below needs: it comes in first.
        // (The Dwarves' runes need their Grudges too, which come first in the data.)
        Assert.Equal("dwarf_grudges", FirstResearch(Town("dwarves", "runesmith", AiPlayer.SpellCasters, 2 * AiPlayer.SpellMana), AiLevel.Hard));
        var early = Town("dwarves", "runesmith", AiPlayer.SpellCasters, 2 * AiPlayer.SpellMana);
        early.Economy.Grant(0, early.Content.Tech("dwarf_grudges"));
        Assert.Equal("basic_magic", FirstResearch(early, AiLevel.Hard));
        Assert.Equal("basic_magic", FirstResearch(Town("kage", "shadow_caster", AiPlayer.SpellCasters, 2 * AiPlayer.SpellMana), AiLevel.Normal));

        // With it, the Dwarves' runes come next (their Grudges came early in the order).
        var dwarves = Town("dwarves", "runesmith", AiPlayer.SpellCasters, 2 * AiPlayer.SpellMana);
        foreach (var id in new[] { "basic_magic", "dwarf_grudges" }) dwarves.Economy.Grant(0, dwarves.Content.Tech(id));
        Assert.Equal("dwarf_wards", FirstResearch(dwarves, AiLevel.Hard));

        // Clan Kage go Shadow step, Blinding darkness, Curse of ruin, one after the other.
        var kage = Town("kage", "shadow_caster", AiPlayer.SpellCasters, 2 * AiPlayer.SpellMana);
        kage.Economy.Grant(0, kage.Content.Tech("basic_magic"));
        Assert.Equal("kage_shadow_step", FirstResearch(kage, AiLevel.Hard));
        kage.Economy.Grant(0, kage.Content.Tech("kage_shadow_step"));
        Assert.Equal("kage_darkness", FirstResearch(kage, AiLevel.Hard));

        // Too few casters, or no mana for the spells: Basic magic waits its turn in the order.
        Assert.NotEqual("basic_magic", FirstResearch(Town("kage", "shadow_caster", AiPlayer.SpellCasters - 1, 2 * AiPlayer.SpellMana), AiLevel.Hard));
        Assert.NotEqual("basic_magic", FirstResearch(Town("kage", "shadow_caster", AiPlayer.SpellCasters, AiPlayer.SpellMana - 1), AiLevel.Hard));
    }

    [Fact]
    public void TheElvesBringInGraspingRootsWhateverTheirMana()
    {
        // The roots ride on every druid's bolt and cost no mana: with druids it comes in, even with none in hand.
        var elves = Town("elves", "druid", AiPlayer.SpellCasters, 0);
        foreach (var id in new[] { "basic_magic", "elf_thornwood" }) elves.Economy.Grant(0, elves.Content.Tech(id));
        Assert.Equal("elf_roots", FirstResearch(elves, AiLevel.Hard));
        Assert.NotEqual("elf_roots", FirstResearch(Town("elves", "druid", AiPlayer.SpellCasters - 1, 0), AiLevel.Hard));
    }
}
