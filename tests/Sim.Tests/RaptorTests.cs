using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Raptor pens, the Reptilians' raptor riders (see "The Reptilians" in docs/rules.md): the brood's cavalry, whose
/// raptors' bites hobble whoever they catch (<see cref="UnitDef.Hobble"/>, <c>CombatSystem.Webs.cs</c>).
/// </summary>
public class RaptorTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0, Brood = 1;

    private static Simulation Flat(int size = 96)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = false;
        sim.SetFaction(Brood, "reptilians");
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

    /// <summary>How far (blocks along x) unit id walks east in the given ticks.</summary>
    private static Fix64 Walked(Simulation sim, int id, int owner, int ticks)
    {
        var x = sim.Units.X[Index(sim, id)];
        sim.Schedule(sim.Tick, new MoveCommand(owner, new[] { id }, 94, sim.Units.Z[Index(sim, id)].FloorToInt()));
        sim.Run(ticks);
        return sim.Units.X[Index(sim, id)] - x;
    }

    [Fact]
    public void RaptorRidersAreTheBroodsCavalryAndNeedRaptorPens()
    {
        var db = ContentDb.Default;
        var raptor = db.Unit("raptor_rider");
        Assert.Equal("reptilians", raptor.Faction!.Id);
        Assert.Equal(UnitRole.Cavalry, raptor.Role);
        Assert.True(raptor.Amphibious && raptor.ColdBlooded && raptor.Regen > 0);
        Assert.Equal((50, 2 * Tps), (raptor.Hobble!.Pace, raptor.Hobble.Ticks));
        Assert.Null(raptor.Web);
        Assert.False(raptor.InStart);
        Assert.Equal("barracks", raptor.TrainedAt!.Id);
        var pens = db.Tech("reptile_raptors");
        Assert.Equal("reptilians", pens.Faction!.Id);
        Assert.Contains(pens, raptor.Requires);
        Assert.True(raptor.Speed > db.Unit("scale_guard").Speed);
        Assert.Contains("reptile_raptors", AiPlayer.TechOrder);
        Assert.Contains("reptile_raptors", AiPlayer.HardTechOrder);

        var sim = Flat();
        var hall = sim.Economy.PlaceFinished(Brood, sim.Content.Building("town_hall"), 4, 4)!;
        var barracks = sim.Economy.PlaceFinished(Brood, sim.Content.Building("barracks"), 20, 4)!;
        foreach (var g in Goods.All) hall.Stock[(int)g] = 500;
        raptor = sim.Content.Unit("raptor_rider");
        Assert.False(sim.Economy.Unlocked(Brood, raptor));
        sim.Economy.Grant(Brood, sim.Content.Tech("reptile_raptors"));
        Assert.True(sim.Economy.Unlocked(Brood, raptor));
        Assert.False(sim.Economy.Unlocked(Settlers, raptor)); // the brood's own
        sim.Schedule(0, new TrainCommand(Brood, barracks.Id, "raptor_rider"));
        RunUntil(sim, () => Enumerable.Range(0, sim.Units.Count).Any(i => sim.Units.Def[i] == raptor.Index), 40 * Tps, "the raptor rider's training");
    }

    /// <summary>
    /// A raptor's bite hobbles the bitten: it walks at half its pace while the bite holds, a fresh bite starting the time
    /// again, and after 2 seconds it walks as fast as ever.
    /// </summary>
    [Fact]
    public void ABiteHobblesTheBittenAndItWearsOff()
    {
        var sim = Flat();
        int raptor = sim.SpawnUnit(Brood, "raptor_rider", 40, 40);
        int worker = sim.SpawnUnit(Settlers, "worker", 42, 40);
        sim.Units.Hp[Index(sim, worker)] = 10000; // lives through the bites
        sim.Schedule(0, new AttackCommand(Brood, new[] { raptor }, worker));
        RunUntil(sim, () => sim.Combat.IsHobbled(Index(sim, worker)), 10 * Tps, "the raptor bites the worker");
        Assert.Equal(50, sim.Units.HobblePace[Index(sim, worker)]);
        Assert.True(sim.Combat.Hobbles > 0);
        Assert.False(sim.Combat.IsWebbed(Index(sim, worker))); // a bite, not a web
        Assert.False(sim.Combat.IsHobbled(Index(sim, raptor)));

        // The raptor gone, the hobbled worker walks off at half the pace of one free.
        sim.Units.RemoveAt(Index(sim, raptor));
        int free = sim.SpawnUnit(Settlers, "worker", 30, 20);
        sim.Units.Hobbled[Index(sim, worker)] = 2 * Tps; // a full bite, to measure a whole second inside it
        var slow = Walked(sim, worker, Settlers, Tps);
        var fast = Walked(sim, free, Settlers, Tps);
        Assert.True(slow > Fix64.Zero && slow * 10 < fast * 6, $"hobbled {slow}, free {fast}");

        RunUntil(sim, () => !sim.Combat.IsHobbled(Index(sim, worker)), 2 * Tps, "the bite wears off");
        Assert.Equal(0, sim.Units.HobblePace[Index(sim, worker)]);
        var after = Walked(sim, worker, Settlers, Tps);
        Assert.True(after * 10 >= fast * 9, $"after the bite {after}, free {fast}");
    }

    /// <summary>Silk knives cut webs, not bites: a player with them is hobbled all the same. Machines are not hobbled.</summary>
    [Fact]
    public void SilkKnivesDoNotHelpAndMachinesAreNotHobbled()
    {
        var sim = Flat();
        sim.Economy.Grant(Settlers, sim.Content.Tech("silk_knives"));
        int raptor = sim.SpawnUnit(Brood, "raptor_rider", 40, 40);
        int spearman = sim.SpawnUnit(Settlers, "spearman", 42, 40);
        sim.Units.Hp[Index(sim, spearman)] = 10000;
        sim.Schedule(0, new AttackCommand(Brood, new[] { raptor }, spearman));
        RunUntil(sim, () => sim.Combat.IsHobbled(Index(sim, spearman)), 10 * Tps, "the raptor hobbles a spearman with silk knives");

        var yard = Flat();
        int r2 = yard.SpawnUnit(Brood, "raptor_rider", 40, 40);
        int catapult = yard.SpawnUnit(Settlers, "catapult", 42, 40);
        yard.Units.Hp[Index(yard, catapult)] = 10000;
        int hp = yard.Units.Hp[Index(yard, catapult)];
        yard.Schedule(0, new AttackCommand(Brood, new[] { r2 }, catapult));
        RunUntil(yard, () => yard.Units.Hp[Index(yard, catapult)] < hp, 10 * Tps, "the raptor bites the catapult");
        yard.Step();
        Assert.False(yard.Combat.IsHobbled(Index(yard, catapult)));
        Assert.Equal(0, yard.Combat.Hobbles);
    }

    /// <summary>The hobble is part of the state: two runs with the same bites hash the same, a run without differs.</summary>
    [Fact]
    public void HobblingIsInTheHash()
    {
        Simulation Run(bool bite)
        {
            var sim = Flat();
            int raptor = sim.SpawnUnit(Brood, "raptor_rider", 40, 40);
            int worker = sim.SpawnUnit(Settlers, "worker", 42, 40);
            sim.Units.Hp[Index(sim, worker)] = 10000;
            sim.Run(2);
            if (bite) sim.Units.Hobbled[Index(sim, worker)] = 2 * Tps;
            return sim;
        }
        Assert.Equal(Run(true).Units.ComputeHash(), Run(true).Units.ComputeHash());
        Assert.NotEqual(Run(true).Units.ComputeHash(), Run(false).Units.ComputeHash());
    }
}
