using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The trolls of the troll bridge heal unless burned, and armies choose what to do at a toll town on their way (see
/// "Searing and firebrands" and "Armies at the troll bridge" in docs/rules.md, <c>CombatSystem.Searing.cs</c>,
/// <c>ArmySystem.Tolls.cs</c>, <c>AiPlayer.Tolls.cs</c>).
/// </summary>
public class TrollTollTests
{
    private const int Ground = 3;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0, Orcs = 1;
    private const int TownX = 131, TownZ = 79;

    private static Simulation Flat(int size = 160) => TestWorlds.Sim(TestWorlds.Flat(size, 24, size, Ground));

    private static Building Hall(Simulation sim, int owner, int x = 8, int z = 76, int gold = 0, int wood = 0, int food = 0)
    {
        var b = sim.Economy.PlaceFinished(owner, sim.Content.Building("town_hall"), x, z) ?? throw new InvalidOperationException("no room");
        b.Stock[(int)Good.Gold] = gold;
        b.Stock[(int)Good.Wood] = wood;
        b.Stock[(int)Good.Food] = food;
        return b;
    }

    private static CityState Bridge(Simulation sim) =>
        sim.Cities.Place(sim.Content.CityState("trolls"), TownX, TownZ) ?? throw new InvalidOperationException("no ground for the town");

    private static void Do(Simulation sim, Command c)
    {
        sim.Schedule(sim.Tick, c);
        sim.Step();
    }

    private static int[] Squad(Simulation sim, int owner, int n, int x, int z, string unit = "spearman") =>
        Enumerable.Range(0, n).Select(k => sim.SpawnUnit(owner, unit, x + k % 6, z + k / 6)).ToArray();

    private static List<int> Indexes(Simulation sim, int[] ids) => ids.Select(id => sim.Units.IndexOf(id)).ToList();

    [Fact]
    public void TrollsAreSearedForTenSeconds()
    {
        var troll = ContentDb.Default.Unit("troll");
        Assert.Equal(10 * Tps, troll.SearTicks);
        Assert.All(ContentDb.Default.Units.Where(u => u != troll), u => Assert.Equal(0, u.SearTicks));
    }

    /// <summary>
    /// A firebrand costs a wood and burns a minute; a troll struck by its bearer stops regenerating for ten seconds after the
    /// last blow, then heals again. A worker, a mage or a catapult gets none.
    /// </summary>
    [Fact]
    public void AFirebrandsBlowStopsATrollsWoundsClosing()
    {
        var sim = Flat(64);
        var hall = Hall(sim, Settlers, 44, 44, wood: 5);
        int troll = sim.SpawnUnit(Orcs, "troll", 30, 30);
        int spear = sim.SpawnUnit(Settlers, "spearman", 28, 30);
        int worker = sim.SpawnUnit(Settlers, "worker", 20, 20);
        int mage = sim.SpawnUnit(Settlers, "mage", 21, 20);
        Do(sim, new FirebrandCommand(Settlers, new[] { spear, worker, mage }));
        var u = sim.Units;
        Assert.True(sim.Combat.Brand(u.IndexOf(spear)));
        Assert.False(sim.Combat.Brand(u.IndexOf(worker)));
        Assert.False(sim.Combat.Brand(u.IndexOf(mage)));
        Assert.Equal(4, hall.Stock[(int)Good.Wood]);
        Do(sim, new FirebrandCommand(Settlers, new[] { spear })); // already lit: nothing paid
        Assert.Equal(4, hall.Stock[(int)Good.Wood]);

        Do(sim, new AttackCommand(Settlers, new[] { spear }, troll));
        for (int t = 0; t < 20 * Tps && !sim.Combat.Seared(u.IndexOf(troll)); t++) sim.Step();
        Assert.True(sim.Combat.Seared(u.IndexOf(troll)), "the blow sears the troll");
        sim.Units.Remove(spear);
        sim.Step();
        int i = u.IndexOf(troll);
        Assert.InRange(sim.Combat.SearedFor(i), 1, 10 * Tps);
        u.Hp[i] = 100;
        // While seared, no regeneration (kept in the fight, so no resting either).
        int left = sim.Combat.SearedFor(i);
        for (int t = 0; t < left - Tps; t++)
        {
            u.LastFight[u.IndexOf(troll)] = sim.Tick;
            sim.Step();
        }
        Assert.True(u.Hp[u.IndexOf(troll)] <= 100, "no regeneration while seared"); // (it may still bleed)
        int was = u.Hp[u.IndexOf(troll)];
        // Ten seconds after the blow it heals again.
        for (int t = 0; t < 5 * Tps; t++)
        {
            u.LastFight[u.IndexOf(troll)] = sim.Tick;
            sim.Step();
        }
        Assert.False(sim.Combat.Seared(u.IndexOf(troll)));
        Assert.True(u.Hp[u.IndexOf(troll)] > was, "healing again");
    }

    /// <summary>A firebrand goes out after a minute; none is lit without wood or in the rain.</summary>
    [Fact]
    public void FirebrandsBurnOutAndNeedWoodAndDryWeather()
    {
        var sim = Flat(64);
        Hall(sim, Settlers, 44, 44, wood: 1);
        int a = sim.SpawnUnit(Settlers, "spearman", 20, 20);
        int b = sim.SpawnUnit(Settlers, "spearman", 22, 20);
        Do(sim, new FirebrandCommand(Settlers, new[] { a, b }));
        Assert.True(sim.Combat.Brand(sim.Units.IndexOf(a)));
        Assert.False(sim.Combat.Brand(sim.Units.IndexOf(b))); // the wood ran out
        Assert.Equal(1, sim.Combat.BrandsOf(Settlers));
        sim.Run(CombatSystem.BrandSeconds * Tps);
        Assert.False(sim.Combat.Brand(sim.Units.IndexOf(a)));

        var wet = Flat(64);
        wet.DayNight = true;
        wet.Conditions.SetWeather(Weather.Rain, 2L * Conditions.DayTicks, Weather.Rain);
        Hall(wet, Settlers, 44, 44, wood: 10);
        int c = wet.SpawnUnit(Settlers, "spearman", 20, 20);
        Do(wet, new FirebrandCommand(Settlers, new[] { c }));
        Assert.False(wet.Combat.Brand(wet.Units.IndexOf(c)));
    }

    /// <summary>
    /// The choice at a toll town: twenty spearmen storm the four trolls by day, or at night with wood for firebrands, but at
    /// night without fire they pay if the gold allows and otherwise go round; four pay; with no gold they go round; at feud
    /// they cannot pay. An ally's bridge is never fought, and one's own costs nothing.
    /// </summary>
    [Fact]
    public void ArmiesWeighTheTrollsAgainstTheToll()
    {
        var sim = Flat();
        sim.DayNight = true;
        sim.DayStart = 12 * 60; // noon: trolls in the open do not heal
        var hall = Hall(sim, Settlers, gold: 200);
        var town = Bridge(sim);
        var big = Indexes(sim, Squad(sim, Settlers, 20, 20, 20));
        var small = Indexes(sim, Squad(sim, Settlers, 4, 20, 40));
        var armies = sim.Armies;
        Assert.Equal(TollChoice.Fight, armies.ChooseToll(Settlers, big, town)); // by day the trolls do not heal
        Assert.Equal(TollChoice.Pay, armies.ChooseToll(Settlers, small, town));
        hall.Stock[(int)Good.Gold] = 10;
        Assert.Equal(TollChoice.GoRound, armies.ChooseToll(Settlers, small, town));

        var night = Flat();
        night.DayNight = true;
        night.DayStart = 60;
        var nhall = Hall(night, Settlers, gold: 0);
        var ntown = Bridge(night);
        var nbig = Indexes(night, Squad(night, Settlers, 20, 20, 20));
        Assert.Equal(TollChoice.GoRound, night.Armies.ChooseToll(Settlers, nbig, ntown)); // the trolls heal: twice the foe
        nhall.Stock[(int)Good.Gold] = 1000;
        Assert.Equal(TollChoice.Pay, night.Armies.ChooseToll(Settlers, nbig, ntown));
        nhall.Stock[(int)Good.Wood] = 20;
        Assert.Equal(TollChoice.Fight, night.Armies.ChooseToll(Settlers, nbig, ntown)); // firebrands for all
    }

    /// <summary>
    /// An army sent past the troll bridge, too small to storm it and too poor to pay, plans its way round the toll ground:
    /// the bridge is one of its player's dangers and it is never fought.
    /// </summary>
    [Fact]
    public void APoorArmyGoesRoundTheTollGround()
    {
        var sim = Flat(200);
        Hall(sim, Settlers, 8, 96);
        var town = sim.Cities.Place(sim.Content.CityState("trolls"), 100, 100)!;
        var ids = Squad(sim, Settlers, 6, 30, 100);
        Do(sim, new ArmyCommand(Settlers, ids, 0));
        var a = sim.Armies.Of(ids[0])!;
        Do(sim, new ArmyGoalCommand(Settlers, a.Id, ArmyGoal.Hold, 175, 100));
        var peril = ArmySystem.TollPeril(town);
        for (int t = 0; t < 60 * Tps && a.TollTown == 0; t++) sim.Step();
        Assert.Equal(town.Id, a.TollTown);
        Assert.Equal(TollChoice.GoRound, a.Toll);
        Assert.True(sim.Armies.Shuns(Settlers, town));
        Assert.Contains(sim.Armies.Perils(Settlers), p => p == peril);
        var alert = Assert.Single(sim.Events.All, e => e.Kind == GameEventKind.ArmyToll);
        Assert.Equal((Settlers, a.Id, (int)TollChoice.GoRound), (alert.Player, alert.Subject, alert.Detail / 100000));
        sim.Run(2 * Tps);
        Assert.True(a.ViaX >= 0, "a waypoint round the toll ground");
        Assert.True((long)(a.ViaX - peril.X) * (a.ViaX - peril.X) + (long)(a.ViaZ - peril.Z) * (a.ViaZ - peril.Z) > (long)peril.R * peril.R);
        Assert.Equal(0, town.FeudWith(Settlers));
    }

    /// <summary>
    /// A strong army on its way past the troll bridge storms it: it breaks the stone, the town is its player's, and it
    /// marches on to where it was going.
    /// </summary>
    [Fact]
    public void AStrongArmyStormsTheBridgeAndMarchesOn()
    {
        var sim = Flat(200);
        Hall(sim, Settlers, 8, 96);
        var town = sim.Cities.Place(sim.Content.CityState("trolls"), 100, 100)!;
        var ids = Squad(sim, Settlers, 40, 50, 96);
        Do(sim, new ArmyCommand(Settlers, ids, 0));
        var a = sim.Armies.Of(ids[0])!;
        Do(sim, new ArmyGoalCommand(Settlers, a.Id, ArmyGoal.Hold, 175, 100));
        for (int t = 0; t < 30 * Tps && a.TollTown == 0; t++) sim.Step();
        Assert.Equal(TollChoice.Fight, a.Toll);
        for (int t = 0; t < 180 * Tps && town.Holder != Settlers; t++) sim.Step();
        Assert.Equal(Settlers, town.Holder);
        Assert.Equal(1, sim.Armies.TollsFought);
        for (int t = 0; t < 120 * Tps && (long)(a.PosX - a.StandX) * (a.PosX - a.StandX) + (long)(a.PosZ - a.StandZ) * (a.PosZ - a.StandZ) > 12 * 12; t++)
            sim.Step();
        Assert.True(a.PosX > 150, $"marched on (at {a.PosX},{a.PosZ})");
    }

    /// <summary>Searing, firebrands and the armies' toll choices are in the state hash.</summary>
    [Fact]
    public void SearingAndTollsAreInTheHash()
    {
        var a = Flat(64);
        var b = Flat(64);
        foreach (var s in new[] { a, b }) { Hall(s, Settlers, 44, 44, wood: 5); s.SpawnUnit(Settlers, "spearman", 20, 20); }
        Assert.Equal(a.StateHash(), b.StateHash());
        Do(a, new FirebrandCommand(Settlers, new[] { a.Units.Id[a.Units.Count - 1] }));
        b.Step();
        Assert.NotEqual(a.StateHash(), b.StateHash());
    }
}
