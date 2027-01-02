using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Where the newest features meet (the playtest of undermining, harpies' talons, grand spells and the highlights reel): a
/// caster snatched up while channelling, the highlights noting each of them.
/// </summary>
public class NewFeaturePlaytestTests
{
    private const int Ground = 3;
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(string faction, int size = 96)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 40, size, Ground));
        sim.Fog = false;
        sim.SetFaction(0, faction);
        sim.SetFaction(1, "settlers");
        sim.GrandSpells.WakeTicks = 0;
        return sim;
    }

    private static int I(Simulation sim, int id) => sim.Units.IndexOf(id);

    [Fact]
    public void ACasterSnatchedUpWhileChannellingBreaksTheRitual()
    {
        var sim = Flat("settlers");
        int mage = sim.SpawnUnit(0, "mage", 40, 40, Stand);
        int harpy = sim.SpawnUnit(Simulation.WildPlayer, "harpy", 40, 30);
        sim.Economy.Player(0).Mana = 1000;
        sim.Schedule(sim.Tick, new GrandSpellCommand(0, 55, 40));
        sim.Run(1);
        var r = sim.GrandSpells.RitualOf(0)!;
        Assert.NotNull(r);
        for (int t = 0; t < 30 * Tps && !r.Broken && !r.Landed; t++) sim.Step();
        Assert.True(sim.Combat.SoldiersSnatched > 0 || r.Landed, "harpy snatched the mage");
        Assert.True(r.Broken, $"landed={r.Landed} snatched={sim.Combat.SoldiersSnatched}");
    }

    [Fact]
    public void AGrandSpellIsWatchedAsItIsChannelledAndIsAHighlightWhenItLands()
    {
        var sim = Flat("settlers");
        var rec = new HighlightRecorder(sim);
        var dir = new ActionDirector(sim);
        sim.SpawnUnit(0, "mage", 30, 40, Stand);
        for (int k = 0; k < 6; k++) sim.SpawnUnit(1, "spearman", 48 + k % 3 * 2, 40 + k / 3 * 2, Stand);
        sim.Economy.Player(0).Mana = 1000;
        sim.Schedule(sim.Tick, new GrandSpellCommand(0, 50, 41));
        sim.Run(2);
        var shot = dir.Find().First();
        Assert.Equal(ActionKind.GrandSpell, shot.Kind);
        Assert.Equal("Grand spell: Meteor Storm", dir.Caption(shot));
        for (int t = 0; t < 12 * Tps; t++) { sim.Step(); rec.Tick(); }
        var r = sim.GrandSpells;
        Assert.Equal(1, r.Landings);
        var h = Assert.Single(rec.Reel(), x => x.Kind == HighlightKind.GrandSpell);
        Assert.Equal("The Settlers work Meteor Storm", h.Caption);
    }

    [Fact]
    public void ASoldierCarriedOffByAHarpyIsWatchedAndNoted()
    {
        var sim = Flat("settlers");
        var rec = new HighlightRecorder(sim);
        var dir = new ActionDirector(sim);
        sim.SpawnUnit(Simulation.WildPlayer, "harpy", 40, 30);
        int spear = sim.SpawnUnit(0, "spearman", 40, 40);
        bool seen = false;
        for (int t = 0; t < 30 * Tps && !seen; t++)
        {
            sim.Step();
            rec.Tick();
            if (sim.Units.Clutched[I(sim, spear)] != 0 && dir.Find().FirstOrDefault() is { Kind: ActionKind.Snatch } s)
            {
                seen = true;
                Assert.Equal("A spearman carried off by a harpy", dir.Caption(s));
            }
        }
        Assert.True(seen);
        sim.Run(1);
        for (int t = 0; t < 6 * Tps; t++) { sim.Step(); rec.Tick(); }
        Assert.Contains(rec.Reel(), h => h.Kind == HighlightKind.Snatch);
    }

    [Fact]
    public void AWallBroughtDownByAMineIsToldAsUndermined()
    {
        const int Ground = 8, Front = 29, Core = 30, Back = 31;
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 24, 64, Ground));
        for (int x = 1; x < 63; x++)
        {
            sim.Economy.PlaceFinished(0, sim.Content.Building("stone_facing"), x, Front);
            sim.Economy.PlaceFinished(0, sim.Content.Building("stone_wall"), x, Core);
            sim.Economy.PlaceFinished(0, sim.Content.Building("stone_facing"), x, Back);
        }
        sim.Economy.PlaceFinished(1, sim.Content.Building("storehouse"), 30, 6)!.Stock[(int)Good.Wood] = 200;
        var rec = new HighlightRecorder(sim);
        var dir = new ActionDirector(sim);
        var crew = Enumerable.Range(0, 3).Select(k => sim.SpawnUnit(1, "sapper", 29 + k, 20)).ToArray();
        sim.Schedule(sim.Tick, new UndermineCommand(1, crew, 30, Front));
        bool watched = false;
        for (int t = 0; t < 300 * Tps && sim.Economy.GalleriesBrought == 0; t++)
        {
            sim.Step();
            rec.Tick();
            if (!watched && sim.Economy.Galleries.Count == 1 && sim.Economy.Galleries[0].Stage == GalleryStage.Burning)
                watched = dir.Find().Any(s => s.Kind == ActionKind.Mine);
        }
        Assert.True(watched);
        Assert.Equal(1, sim.Economy.GalleriesBrought);
        for (int t = 0; t < 8 * Tps; t++) { sim.Step(); rec.Tick(); }
        var h = Assert.Single(rec.Reel(), x => x.Kind == HighlightKind.WallsDown);
        Assert.EndsWith("walls are undermined", h.Caption);
    }

    /// <summary>
    /// A soldier caught alone by the eyrie itself is carried off for the whole carry, high up, not let go at once because the
    /// harpy is already home (which juggled him from harpy to harpy a few levels up, a snatch alert each time).
    /// </summary>
    [Fact]
    public void ASoldierSnatchedAtTheEyrieIsCarriedOffNotDroppedAtOnce()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 40, 96, Ground));
        sim.Fog = false;
        var lair = sim.Monsters.Place(sim.Content.Unit("harpy"), 60, 48)!;
        sim.Run(Tps);
        int spear = sim.SpawnUnit(0, "spearman", 62, 52);
        var lift = sim.Content.Unit("harpy").Flight!.Lift!;
        long grabbed = -1, dropped = -1;
        for (int t = 0; t < 40 * Tps && dropped < 0; t++)
        {
            sim.Step();
            int s = I(sim, spear);
            if (s < 0) break;
            if (grabbed < 0 && sim.Units.Clutched[s] != 0) grabbed = sim.Tick;
            if (grabbed >= 0 && sim.Units.Clutched[s] == 0) dropped = sim.Tick;
        }
        Assert.True(grabbed >= 0, "snatched");
        Assert.True(dropped - grabbed >= lift.CarryTicks / 2, $"carried only {dropped - grabbed} ticks");
    }

    /// <summary>Acid rain falls on those in the open, not on soldiers down in a tunnel under the ring (as in a mine gallery).</summary>
    [Fact]
    public void AcidRainDoesNotReachThoseUnderground()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 40, 96, 10));
        sim.Fog = false;
        sim.SetFaction(0, "deepfolk");
        sim.SetFaction(1, "settlers");
        sim.GrandSpells.WakeTicks = 0;
        // A tunnel two high, three levels under the ground, across the ring.
        for (int x = 40; x <= 60; x++)
        for (int y = 8; y <= 9; y++)
            sim.World.Set(x, y, 50, BlockType.Air);
        sim.SpawnUnit(0, "spitter", 30, 40, 11);
        var above = Enumerable.Range(0, 6).Select(k => sim.SpawnUnit(1, "spearman", 46 + k * 2, 48, 11)).ToArray();
        var below = Enumerable.Range(0, 6).Select(k => sim.SpawnUnit(1, "spearman", 46 + k * 2, 50, 8)).ToArray();
        foreach (var ids in new[] { above, below }) sim.Schedule(sim.Tick, new StanceCommand(1, ids, UnitStance.Hold));
        sim.Economy.Player(0).Mana = 1000;
        sim.Schedule(sim.Tick, new GrandSpellCommand(0, 50, 49));
        sim.Run(15 * Tps);
        Assert.Equal(1, sim.GrandSpells.Landings);
        int full = sim.MaxHpOf(I(sim, below[0]));
        Assert.Contains(above, id => I(sim, id) < 0 || sim.Units.Hp[I(sim, id)] < full);
        Assert.All(below, id => Assert.Equal(full, sim.Units.Hp[I(sim, id)]));
    }
}
