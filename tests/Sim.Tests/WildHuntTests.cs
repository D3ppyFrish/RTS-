using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Wild Hunt, the Fey's wild huntsmen (see "The Fey" in docs/rules.md): the Fey's cavalry, paid in mana, whose
/// blows bewitch whoever they strike (<see cref="UnitDef.Bewitch"/>, <c>CombatSystem.Bewitch.cs</c>).
/// </summary>
public class WildHuntTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0, Fey = 1;

    private static Simulation Flat(int size = 96)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = false;
        sim.SetFaction(Fey, "fey");
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    [Fact]
    public void WildHuntsmenAreTheFeysCavalryPaidInManaAndNeedTheWildHunt()
    {
        var db = ContentDb.Default;
        var hunt = db.Unit("wild_huntsman");
        Assert.Equal("fey", hunt.Faction!.Id);
        Assert.Equal(UnitRole.Cavalry, hunt.Role);
        Assert.Equal((40, 3 * Tps), (hunt.Bewitch!.Percent, hunt.Bewitch.Ticks));
        Assert.True(hunt.Mana > 0);
        Assert.False(hunt.InStart);
        Assert.Equal("barracks", hunt.TrainedAt!.Id);
        var tech = db.Tech("fey_wild_hunt");
        Assert.Equal("fey", tech.Faction!.Id);
        Assert.Contains(tech, hunt.Requires);
        Assert.True(hunt.Speed > db.Unit("sprite").Speed);
        Assert.Contains("fey_wild_hunt", AiPlayer.TechOrder);
        Assert.Contains("fey_wild_hunt", AiPlayer.HardTechOrder);

        var sim = Flat();
        var hall = sim.Economy.PlaceFinished(Fey, sim.Content.Building("town_hall"), 4, 4)!;
        var barracks = sim.Economy.PlaceFinished(Fey, sim.Content.Building("barracks"), 20, 4)!;
        foreach (var g in Goods.All) hall.Stock[(int)g] = 500;
        hunt = sim.Content.Unit("wild_huntsman");
        Assert.False(sim.Economy.Unlocked(Fey, hunt));
        sim.Economy.Grant(Fey, sim.Content.Tech("fey_wild_hunt"));
        Assert.True(sim.Economy.Unlocked(Fey, hunt));
        Assert.False(sim.Economy.Unlocked(Settlers, hunt)); // the Fey's own

        // No mana, no huntsman; with it, one is queued and the mana taken.
        var p = sim.Economy.Player(Fey);
        p.Mana = hunt.Mana - 1;
        sim.Schedule(sim.Tick, new TrainCommand(Fey, barracks.Id, "wild_huntsman"));
        sim.Run(2);
        Assert.Empty(barracks.Queue);
        p.Mana = hunt.Mana;
        sim.Schedule(sim.Tick, new TrainCommand(Fey, barracks.Id, "wild_huntsman"));
        sim.Run(2);
        Assert.Equal(0, p.Mana);
        RunUntil(sim, () => Enumerable.Range(0, sim.Units.Count).Any(i => sim.Units.Def[i] == hunt.Index), 40 * Tps, "the huntsman's training");
    }

    /// <summary>
    /// A huntsman's blow bewitches the struck: its own blows deal 40% less while it holds, a fresh blow starting the time
    /// again, and 3 seconds after the last it strikes as hard as ever.
    /// </summary>
    [Fact]
    public void ABlowBewitchesTheStruckAndItWearsOff()
    {
        var sim = Flat();
        int hunt = sim.SpawnUnit(Fey, "wild_huntsman", 40, 40);
        int spearman = sim.SpawnUnit(Settlers, "spearman", 42, 40);
        int dummy = sim.SpawnUnit(Fey, "sprite", 80, 80); // far off: only its kind is read
        sim.Units.Hp[Index(sim, spearman)] = 10000; // lives through the blows
        var spear = sim.Content.Unit("spearman");
        int full = sim.Combat.Damage(Index(sim, spearman), spear, Index(sim, dummy));
        sim.Schedule(0, new AttackCommand(Fey, new[] { hunt }, spearman));
        RunUntil(sim, () => sim.Combat.IsBewitched(Index(sim, spearman)), 10 * Tps, "the huntsman strikes the spearman");
        Assert.Equal(40, sim.Units.BewitchCut[Index(sim, spearman)]);
        Assert.True(sim.Combat.Bewitchings > 0);
        Assert.False(sim.Combat.IsBewitched(Index(sim, hunt)));
        Assert.False(sim.Combat.IsHobbled(Index(sim, spearman))); // a charm, not a bite

        int weak = sim.Combat.Damage(Index(sim, spearman), spear, Index(sim, dummy));
        Assert.True(weak < full, $"bewitched {weak}, full {full}");
        Assert.Equal(Math.Max(1, spear.Damage * 60 / 100), sim.Combat.AttackOf(Index(sim, spearman), spear));

        // The huntsman gone, the bewitching wears off after its time and the spearman strikes as hard as ever.
        sim.Units.RemoveAt(Index(sim, hunt));
        sim.Units.Bewitched[Index(sim, spearman)] = 3 * Tps;
        sim.Run(3 * Tps - 1);
        Assert.True(sim.Combat.IsBewitched(Index(sim, spearman)));
        sim.Run(1);
        Assert.False(sim.Combat.IsBewitched(Index(sim, spearman)));
        Assert.Equal(0, sim.Units.BewitchCut[Index(sim, spearman)]);
        Assert.Equal(full, sim.Combat.Damage(Index(sim, spearman), spear, Index(sim, dummy)));
    }

    /// <summary>A bewitched unit's blows on buildings are weaker too, and never less than 1.</summary>
    [Fact]
    public void BewitchedBlowsAreWeakerAtBuildingsAndAtLeastOne()
    {
        var sim = Flat();
        int archer = sim.SpawnUnit(Settlers, "archer", 40, 40);
        var def = sim.Content.Unit("archer");
        int i = Index(sim, archer);
        int full = sim.Combat.AttackOf(i, def);
        sim.Units.Bewitched[i] = 3 * Tps;
        sim.Units.BewitchCut[i] = 40;
        Assert.Equal(Math.Max(1, full * 60 / 100), sim.Combat.AttackOf(i, def));
        sim.Units.BewitchCut[i] = 90;
        Assert.Equal(Math.Max(1, full * 10 / 100), sim.Combat.AttackOf(i, def));
        Assert.True(sim.Combat.Bewitched(i, 1) == 1);
    }

    /// <summary>Machines are not bewitched, nor huntsmen by one another's blows.</summary>
    [Fact]
    public void MachinesAndHuntsmenAreNotBewitched()
    {
        var sim = Flat();
        int hunt = sim.SpawnUnit(Fey, "wild_huntsman", 40, 40);
        int catapult = sim.SpawnUnit(Settlers, "catapult", 42, 40);
        sim.Units.Hp[Index(sim, catapult)] = 10000;
        int hp = sim.Units.Hp[Index(sim, catapult)];
        sim.Schedule(0, new AttackCommand(Fey, new[] { hunt }, catapult));
        RunUntil(sim, () => sim.Units.Hp[Index(sim, catapult)] < hp, 10 * Tps, "the huntsman strikes the catapult");
        sim.Step();
        Assert.False(sim.Combat.IsBewitched(Index(sim, catapult)));
        Assert.Equal(0, sim.Combat.Bewitchings);
        Assert.False(sim.Combat.CanBewitch(sim.Content.Unit("wild_huntsman")));
        Assert.True(sim.Combat.CanBewitch(sim.Content.Unit("rider")));
    }

    /// <summary>The bewitching is part of the state: two runs with the same blows hash the same, a run without differs.</summary>
    [Fact]
    public void BewitchingIsInTheHash()
    {
        Simulation Run(bool charm)
        {
            var sim = Flat();
            int hunt = sim.SpawnUnit(Fey, "wild_huntsman", 40, 40);
            int worker = sim.SpawnUnit(Settlers, "worker", 60, 40);
            sim.Run(2);
            if (charm) { sim.Units.Bewitched[Index(sim, worker)] = 3 * Tps; sim.Units.BewitchCut[Index(sim, worker)] = 40; }
            return sim;
        }
        Assert.Equal(Run(true).Units.ComputeHash(), Run(true).Units.ComputeHash());
        Assert.NotEqual(Run(true).Units.ComputeHash(), Run(false).Units.ComputeHash());
    }
}
