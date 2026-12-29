using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The early match for Clan Kage and the Fey: the Fey's wellspring (mana from their town halls from the start), Clan
/// Kage's bounty (honour for each wild lair they clear), and what their computer players research first (see "Clan
/// Kage" and "The Fey" in docs/rules.md, <c>AI/AiPlayer.Brood.cs</c>).
/// </summary>
public class EarlyFactionTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(string a, string b, int size = 96)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = false;
        sim.SetFaction(0, a);
        sim.SetFaction(1, b);
        return sim;
    }

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.True(done(), $"not done after {maxTicks} ticks: {what}");
    }

    [Fact]
    public void TheFeysTownHallsWellUpManaFromTheStart()
    {
        var rules = ContentDb.Default.Faction("fey").Wellspring;
        Assert.NotNull(rules);
        Assert.Equal(1, rules!.Mana);
        Assert.Equal(3 * Tps, rules.Ticks);
        Assert.Null(ContentDb.Default.Faction("settlers").Wellspring);
        // Their mana is their army: wisps and enchanters cost at least as much mana as half their food.
        foreach (var id in new[] { "wisp", "enchanter" })
        {
            var def = ContentDb.Default.Unit(id);
            Assert.True(def.Mana * 2 >= def.Cost.Where(g => g.Good == Good.Food).Sum(g => g.Amount) && def.Mana >= 15, id);
        }

        var sim = Flat("fey", "settlers");
        Place(sim, 0, "town_hall", 10, 10);
        Place(sim, 0, "town_hall", 10, 60); // each hall wells up
        Place(sim, 1, "town_hall", 70, 40);
        int fey = sim.Economy.Player(0).Mana, settlers = sim.Economy.Player(1).Mana;
        for (int t = 0; t < 30 * Tps; t++) sim.Step();
        Assert.Equal(fey + 2 * 10, sim.Economy.Player(0).Mana); // 1 mana every 3 seconds, from each of two halls
        Assert.Equal(settlers, sim.Economy.Player(1).Mana);      // nobody else's
    }

    [Fact]
    public void TheDwarvesAndClanKageHallsWellUpALittleManaForTheirCasters()
    {
        // The Dwarves' hearth-runes and Clan Kage's hidden shrine: a quarter of a crystal shrine's mana, from the start,
        // so their runesmiths and shadow casters have a rune or a darkness to cast before any crystal comes home.
        foreach (var id in new[] { "dwarves", "kage" })
        {
            var rules = ContentDb.Default.Faction(id).Wellspring;
            Assert.NotNull(rules);
            Assert.Equal(1, rules!.Mana);
            Assert.Equal(4 * Tps, rules.Ticks);
        }
        foreach (var id in new[] { "settlers", "orcs", "elves", "deepfolk", "reptilians" })
            Assert.Null(ContentDb.Default.Faction(id).Wellspring);

        var sim = Flat("dwarves", "kage");
        Place(sim, 0, "town_hall", 10, 10);
        Place(sim, 1, "town_hall", 70, 40);
        int dwarves = sim.Economy.Player(0).Mana, kage = sim.Economy.Player(1).Mana;
        for (int t = 0; t < 60 * Tps; t++) sim.Step();
        Assert.Equal(dwarves + 15, sim.Economy.Player(0).Mana); // 1 mana every 4 seconds
        Assert.Equal(kage + 15, sim.Economy.Player(1).Mana);
    }

    [Fact]
    public void ClanKageEarnsABountyOfHonourForEachLairItClears()
    {
        Assert.Equal(15, ContentDb.Default.Faction("kage").Honour!.Bounty);
        // The master ninja costs no iron: he comes as soon as the clan has the honour for him.
        Assert.DoesNotContain(ContentDb.Default.Unit("master_ninja").Cost, g => g.Good == Good.Iron);
        Assert.Equal(0, ContentDb.Default.Faction("settlers").Honour?.Bounty ?? 0);

        var sim = Flat("kage", "settlers");
        Place(sim, 0, "town_hall", 6, 6);
        var lair = sim.Monsters.Place(sim.Content.Unit("wolf"), 60, 60) ?? throw new InvalidOperationException("no ground for the den");
        var blades = Enumerable.Range(0, 8).Select(k => sim.SpawnUnit(0, "kunoichi", 36 + k % 4, 58 + k / 4, Stand)).ToArray();
        sim.Schedule(0, new AttackMoveCommand(0, blades, 60, 60));
        RunUntil(sim, () => lair.Cleared, 90 * Tps, "the clan clears the lair");

        Assert.Equal(0, lair.ClearedBy);
        Assert.Equal(15, sim.Economy.Honour(0)); // wolves are no assassination: the bounty alone
    }

    [Fact]
    public void ClanKageAndTheFeyLeaveOutResearchThatDoesNothingAndStartTheirOwnEarly()
    {
        var sim = Flat("kage", "fey");
        var kage = new AiPlayer(0, 1, AiLevel.Hard);
        var fey = new AiPlayer(1, 1, AiLevel.Hard);
        var horses = sim.Content.Tech("horse_breeding");
        Assert.True(kage.HasNoUse(sim, horses));  // the shinobi stands in for the rider
        Assert.True(fey.HasNoUse(sim, horses));   // and the sprite
        Assert.False(kage.HasNoUse(sim, sim.Content.Tech("archery"))); // the shuriken thrower needs it
        Assert.False(kage.HasNoUse(sim, sim.Content.Tech("kage_shadow_strike")));
        // The Fey's night techs do nothing with day and night off, unless they open more.
        Assert.False(fey.HasNoUse(sim, sim.Content.Tech("fey_moonlight"))); // the Erlking, their colossus, needs it
        Assert.True(fey.HasNoUse(sim, sim.Content.Tech("fey_will_o_wisp")));
        Assert.False(fey.HasNoUse(sim, sim.Content.Tech("fey_mischief")));
        sim.DayNight = true;
        Assert.False(fey.HasNoUse(sim, sim.Content.Tech("fey_will_o_wisp")));

        // Glamour is the Fey's own magic: it needs no Basic magic.
        Assert.Empty(sim.Content.Tech("fey_glamour").Requires);
        // Their first own techs come right after Lurkers' strike, in both orders.
        foreach (var order in new[] { AiPlayer.HardTechOrder, AiPlayer.TechOrder })
        {
            int lurkers = Array.IndexOf(order, "reptile_lurkers");
            Assert.Equal(lurkers + 1, Array.IndexOf(order, "kage_shadow_strike"));
            Assert.Equal(lurkers + 2, Array.IndexOf(order, "fey_glamour"));
            Assert.Equal(order.Length, order.Distinct().Count());
        }
    }
}
