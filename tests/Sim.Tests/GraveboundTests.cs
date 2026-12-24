using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Gravebound, the undead host (see "The Gravebound" in docs/rules.md): their own skeletons, bone archers, grave riders
/// and gravecallers, paid in souls (their mana) and never food; souls harvested from every death near them
/// (<see cref="FactionDef.Souls"/>, <c>EconomySystem.Souls.cs</c>) and trickling from their town halls; their dead never break
/// and run, get no healer's help and mend only at home. Still being made, so not offered at the start (<see cref="FactionDef.Preview"/>).
/// </summary>
public class GraveboundTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int P = 0;

    private static Simulation Flat(int size = 96)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.SetFaction(P, "gravebound");
        sim.SetFaction(1, "settlers");
        sim.SetFaction(2, "orcs");
        return sim;
    }

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    private static int Count(Simulation sim, int owner, string unit)
    {
        int def = sim.Content.Unit(unit).Index, n = 0;
        for (int i = 0; i < sim.Units.Count; i++)
            if (sim.Units.Owner[i] == owner && sim.Units.Def[i] == def) n++;
        return n;
    }

    private static int Hp(Simulation sim, int id) => sim.Units.Exists(id) ? sim.Units.Hp[sim.Units.IndexOf(id)] : 0;

    /// <summary>A unit of <paramref name="owner"/>'s at (x, z) with one hit point left.</summary>
    private static int Dying(Simulation sim, int owner, string unit, int x, int z)
    {
        int id = sim.SpawnUnit(owner, unit, x, z);
        sim.Units.Hp[sim.Units.IndexOf(id)] = 1;
        return id;
    }

    /// <summary>Runs until the unit is dead (at most 10 seconds).</summary>
    private static void UntilDead(Simulation sim, int id)
    {
        for (int t = 0; t < 10 * Tps && sim.Units.Exists(id); t++) sim.Step();
        Assert.False(sim.Units.Exists(id));
    }

    [Fact]
    public void TheGraveboundAreTheNinthFactionStillBeingMade()
    {
        var content = ContentDb.Default;
        var grave = content.Faction("gravebound");
        Assert.Equal(8, grave.Index);
        Assert.True(grave.Preview);
        Assert.All(content.Factions.Where(f => f != grave), f => Assert.False(f.Preview));
        Assert.Equal(new[] { ("spearman", "skeleton"), ("archer", "bone_archer"), ("rider", "grave_rider"), ("mage", "gravecaller"), ("healer", "gravecaller") },
            grave.UnitReplacements.Select(r => (r.From.Id, r.To.Id)));
        Assert.NotNull(grave.Souls);
        foreach (var id in new[] { "skeleton", "bone_archer", "grave_rider", "gravecaller" })
        {
            var u = content.Unit(id);
            Assert.Equal(grave, u.Faction);
            Assert.True(u.Undead);
            Assert.False(u.Bleeds);
            Assert.True(u.Mana > 0);
            Assert.DoesNotContain(u.Cost, c => c.Good == Good.Food); // paid in souls, never food
        }
        // Nobody else harvests souls.
        Assert.All(content.Factions.Where(f => f != grave), f => Assert.Null(f.Souls));
    }

    [Fact]
    public void TheGraveboundStartWithTheirOwnDead()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.SetFaction(1, "gravebound");
        sim.Map.Starts.Add(new StartArea(0, 20, Stand, 30));
        sim.Map.Starts.Add(new StartArea(1, 70, Stand, 30));
        sim.SpawnStartingUnits(12);
        Assert.Equal(0, Count(sim, 1, "spearman") + Count(sim, 1, "archer") + Count(sim, 1, "mage") + Count(sim, 1, "rider"));
        Assert.Equal(Count(sim, 0, "spearman"), Count(sim, 1, "skeleton"));
        Assert.Equal(Count(sim, 0, "archer"), Count(sim, 1, "bone_archer"));
        Assert.Equal(Count(sim, 0, "rider"), Count(sim, 1, "grave_rider"));
        Assert.False(sim.Economy.Unlocked(0, sim.Content.Unit("skeleton")));
        Assert.False(sim.Economy.Unlocked(1, sim.Content.Unit("spearman")));
        Assert.False(sim.Economy.Unlocked(1, sim.Content.Unit("healer")));
    }

    [Fact]
    public void ADeathNearTheGraveboundGivesThemItsSoulWhoeverKilledIt()
    {
        var sim = Flat();
        var rules = sim.Content.Faction("gravebound").Souls!;
        var p = sim.Economy.Player(P);
        sim.SpawnUnit(P, "skeleton", 20, 20); // a watcher of the Gravebound's, out of the fight

        // Settlers and Orcs fight beside it: the Settler's death is the Gravebound's soul.
        int start = p.Mana;
        int victim = Dying(sim, 1, "spearman", 20 + rules.Reach - 1, 22);
        sim.SpawnUnit(2, "spearman", 20 + rules.Reach - 1, 23);
        UntilDead(sim, victim);
        Assert.Equal(start + rules.PerDeath, p.Mana);
        Assert.Equal(1, sim.Economy.SoulsReaped);
        // The Settlers and the Orcs got no souls for it.
        Assert.Equal(EconomySystem.StartingMana, sim.Economy.Player(1).Mana);

        // The same fight beyond the reach of every unit and building of theirs gives nothing.
        start = p.Mana;
        int far = Dying(sim, 1, "spearman", 70, 70);
        sim.SpawnUnit(2, "spearman", 70, 71);
        UntilDead(sim, far);
        Assert.Equal(start, p.Mana);

        // A building of theirs reaps as a unit does.
        var house = Place(sim, P, "house", 50, 50);
        start = p.Mana;
        int byHouse = Dying(sim, 1, "spearman", house.MaxX + rules.Reach, 52);
        sim.SpawnUnit(2, "spearman", house.MaxX + rules.Reach, 53);
        UntilDead(sim, byHouse);
        Assert.Equal(start + rules.PerDeath, p.Mana);
    }

    [Fact]
    public void TheDeadAndTheMachinesHaveNoSoulsToGive()
    {
        var sim = Flat();
        var p = sim.Economy.Player(P);
        sim.SpawnUnit(P, "skeleton", 20, 20);
        int start = p.Mana;
        // One of the Gravebound's own dead falls to an Orc: bones, no soul.
        int bones = Dying(sim, P, "skeleton", 22, 22);
        sim.SpawnUnit(2, "spearman", 22, 23);
        UntilDead(sim, bones);
        Assert.Equal(start, p.Mana);
    }

    [Fact]
    public void AGraveboundTownHallGivesAFewSoulsOfItsOwn()
    {
        var sim = Flat();
        var rules = sim.Content.Faction("gravebound").Souls!;
        Place(sim, P, "town_hall", 20, 20);
        Place(sim, 1, "town_hall", 60, 60); // a Settler's gives the Settlers none
        int start = sim.Economy.Player(P).Mana, settlers = sim.Economy.Player(1).Mana;
        sim.Run(rules.HallTicks * 4);
        Assert.InRange(sim.Economy.Player(P).Mana - start, 4 * rules.Hall - rules.Hall, 4 * rules.Hall);
        Assert.Equal(settlers, sim.Economy.Player(1).Mana);
    }

    [Fact]
    public void SkeletonsArePaidInSoulsAndWoodNotFood()
    {
        var sim = Flat();
        var barracks = Place(sim, P, "barracks", 20, 20);
        var store = Place(sim, P, "storehouse", 10, 10);
        foreach (var g in Goods.All) store.Stock[(int)g] = 500;
        var p = sim.Economy.Player(P);
        var skeleton = sim.Content.Unit("skeleton");

        p.Mana = skeleton.Mana - 1;
        sim.Schedule(sim.Tick, new TrainCommand(P, barracks.Id, "skeleton"));
        sim.Step();
        Assert.Empty(barracks.Queue);

        p.Mana = skeleton.Mana;
        sim.Schedule(sim.Tick, new TrainCommand(P, barracks.Id, "skeleton"));
        sim.Step();
        Assert.Equal(new[] { skeleton.Index }, barracks.Queue);
        Assert.Equal(0, p.Mana);
        Assert.Equal(500, store.Stock[(int)Good.Food]);
        Assert.True(store.Stock[(int)Good.Wood] < 500);
        // They cannot train everyone's spearman.
        p.Mana = 100;
        sim.Schedule(sim.Tick, new TrainCommand(P, barracks.Id, "spearman"));
        sim.Step();
        Assert.Single(barracks.Queue);
    }

    [Fact]
    public void TheDeadNeverBreakAndRun()
    {
        var sim = Flat();
        int skel = sim.SpawnUnit(P, "skeleton", 20, 20);
        int spear = sim.SpawnUnit(1, "spearman", 40, 40);
        var u = sim.Units;
        u.Morale[u.IndexOf(skel)] = 0;
        u.Morale[u.IndexOf(spear)] = 0;
        sim.Run(2 * Tps);
        Assert.Equal(0, u.Rout[u.IndexOf(skel)]);
        Assert.True(u.Rout[u.IndexOf(spear)] > 0); // a living one with no heart left runs
    }

    [Fact]
    public void TheGraveboundsDeadMendOnlyAtHomeAndNoHealerHelpsThem()
    {
        var sim = Flat();
        var rules = sim.Content.Combat;
        var hall = Place(sim, P, "town_hall", 20, 20);
        int max = sim.Content.Unit("skeleton").MaxHp;
        int home = sim.SpawnUnit(P, "skeleton", hall.MaxX + 2, 22);
        int field = sim.SpawnUnit(P, "skeleton", 70, 70);
        int living = sim.SpawnUnit(P, "worker", 72, 72); // their living worker mends in the field as anyone's
        var u = sim.Units;
        u.Hp[u.IndexOf(home)] = max / 2;
        u.Hp[u.IndexOf(field)] = max / 2;
        int wmax = sim.Content.Unit("worker").MaxHp;
        u.Hp[u.IndexOf(living)] = wmax / 2;
        sim.Run(rules.RecoveryDelayTicks + 30 * Tps);
        Assert.True(Hp(sim, home) > max / 2);
        Assert.Equal(max / 2, Hp(sim, field));
        Assert.True(Hp(sim, living) > wmax / 2);
        Assert.False(sim.Combat.Healing(u.IndexOf(field), out _));

        // A healer of their own side (one they captured, say) passes it by for the living.
        int healer = sim.SpawnUnit(P, "healer", 70, 72);
        int hurt = sim.SpawnUnit(P, "worker", 71, 70);
        u.Hp[u.IndexOf(hurt)] = wmax / 2;
        sim.Run(10 * Tps);
        Assert.Equal(max / 2, Hp(sim, field));
        Assert.True(Hp(sim, hurt) > wmax / 2);
        Assert.True(sim.Units.Exists(healer));
    }

    [Fact]
    public void TheGraveboundHaveTheirOwnTechsAndGreatWork()
    {
        var content = ContentDb.Default;
        var grave = content.Faction("gravebound");
        Assert.Equal(new[] { "grave_reaping", "grave_soul_mending", "grave_rise_again", "grave_bone_ward", "grave_black_crown" },
            content.Techs.Where(t => t.Faction == grave).Select(t => t.Id));
        Assert.Equal(grave, content.Building("necropolis").Faction);
        Assert.Equal(BuildingKind.GreatWork, content.Building("necropolis").Kind);
    }

    [Fact]
    public void TheReapingReachesFurther()
    {
        var sim = Flat();
        var rules = sim.Content.Faction("gravebound").Souls!;
        var p = sim.Economy.Player(P);
        sim.SpawnUnit(P, "skeleton", 20, 20);
        int x = 20 + rules.Reach + 3; // beyond the reach, within half again
        int start = p.Mana;
        int a = Dying(sim, 1, "spearman", x, 22);
        sim.SpawnUnit(2, "spearman", x, 23);
        UntilDead(sim, a);
        Assert.Equal(start, p.Mana);

        sim.Economy.Grant(P, sim.Content.Tech("grave_reaping"));
        start = p.Mana;
        int b = Dying(sim, 1, "spearman", x, 26);
        sim.SpawnUnit(2, "spearman", x, 27);
        UntilDead(sim, b);
        Assert.Equal(start + rules.PerDeath, p.Mana);
    }

    [Fact]
    public void GravecallersMendTheDeadForSoulsOnceTheyKnowSoulMending()
    {
        var sim = Flat();
        var u = sim.Units;
        int caller = sim.SpawnUnit(P, "gravecaller", 60, 60);
        int skel = sim.SpawnUnit(P, "skeleton", 62, 60);
        int worker = sim.SpawnUnit(P, "worker", 60, 62); // living: not theirs to mend
        int max = sim.Content.Unit("skeleton").MaxHp, wmax = sim.Content.Unit("worker").MaxHp;
        u.Hp[u.IndexOf(skel)] = max / 2;
        u.Hp[u.IndexOf(worker)] = wmax / 2;
        var p = sim.Economy.Player(P);
        sim.Run(5 * Tps);
        Assert.Equal(max / 2, Hp(sim, skel)); // nothing without the tech

        sim.Economy.Grant(P, sim.Content.Tech("grave_soul_mending"));
        var mend = sim.Economy.SoulMendingOf(P)!;
        p.Mana = 2 * mend.Most; // souls for two mendings
        sim.Run(4 * mend.Ticks);
        Assert.Equal(max / 2 + 2 * mend.Amount, Hp(sim, skel));
        Assert.Equal(0, p.Mana);
        Assert.Equal(2 * mend.Amount, sim.Combat.SoulMended);
        Assert.True(sim.Units.Exists(caller));
    }

    [Fact]
    public void EnemiesSlainNearAGravecallerRiseAgainAsSkeletons()
    {
        var sim = Flat();
        Place(sim, P, "town_hall", 10, 10); // housing
        sim.Economy.Grant(P, sim.Content.Tech("grave_soul_mending"));
        sim.Economy.Grant(P, sim.Content.Tech("grave_rise_again"));
        sim.SpawnUnit(P, "gravecaller", 40, 40);
        int skeletons = Count(sim, P, "skeleton");
        // A Settler's spearman cut down by a skeleton beside the gravecaller rises as one of theirs.
        int foe = Dying(sim, 1, "spearman", 42, 42);
        sim.SpawnUnit(P, "skeleton", 42, 43);
        UntilDead(sim, foe);
        Assert.Equal(skeletons + 2, Count(sim, P, "skeleton"));
        Assert.Equal(1, sim.Combat.RisenAgain);

        // One killed far from any gravecaller stays down, as does a worker.
        int far = Dying(sim, 1, "spearman", 80, 80);
        sim.SpawnUnit(P, "skeleton", 80, 81);
        UntilDead(sim, far);
        int worker = Dying(sim, 1, "worker", 40, 44);
        sim.SpawnUnit(P, "skeleton", 41, 44);
        UntilDead(sim, worker);
        Assert.Equal(1, sim.Combat.RisenAgain);
    }

    [Fact]
    public void TheLichIsAHeroRaisedForSouls()
    {
        var sim = Flat();
        var lich = sim.Content.Unit("lich");
        Assert.True(lich.Hero && lich.Undead && !lich.Bleeds);
        Assert.Equal(sim.Content.Faction("gravebound"), lich.Faction);
        var barracks = Place(sim, P, "barracks", 20, 20);
        var store = Place(sim, P, "storehouse", 10, 10);
        foreach (var g in Goods.All) store.Stock[(int)g] = 500;
        var p = sim.Economy.Player(P);
        p.Mana = 2 * lich.Mana;
        sim.Schedule(sim.Tick, new TrainCommand(P, barracks.Id, "lich"));
        sim.Step();
        Assert.Empty(barracks.Queue); // it needs Soul-mending first
        sim.Economy.Grant(P, sim.Content.Tech("grave_soul_mending"));
        sim.Schedule(sim.Tick, new TrainCommand(P, barracks.Id, "lich"));
        sim.Schedule(sim.Tick, new TrainCommand(P, barracks.Id, "lich")); // one of a kind
        sim.Step();
        Assert.Equal(new[] { lich.Index }, barracks.Queue);
        Assert.Equal(lich.Mana, p.Mana);
    }
}
