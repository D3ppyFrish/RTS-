using System;
using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Nemeses (Units/NemesisSystem.cs): a big monster of a lair that lives through a real fight with the players gets a name,
/// grows stronger, learns what hurt it, carries a bigger bounty and comes back for the player who hurt it most.
/// </summary>
public class NemesisTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Wild = Simulation.WildPlayer;

    private static int I(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    private static (Simulation Sim, Building Hall, int Giant) GiantDen()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(160, 16, 160, 3));
        var hall = sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 10, 10)!;
        var lair = sim.Monsters.Place(sim.Content.Unit("stone_giant"), 110, 110)!;
        return (sim, hall, lair.Pack[0]);
    }

    /// <summary>Archers of player 0 shoot the giant until it has lost <paramref name="percent"/> of its hit points, then are taken off the field.</summary>
    private static void HurtWithArchers(Simulation sim, int giant, int percent, int owner = 0)
    {
        var archers = Enumerable.Range(0, 8).Select(k => sim.SpawnUnit(owner, "archer", 98 + k % 4 * 2, 100 + k / 4 * 2)).ToArray();
        foreach (int id in archers) sim.Units.Hp[I(sim, id)] = 100000;
        sim.Schedule(sim.Tick, new AttackCommand(owner, archers, giant));
        int max = sim.MaxHpOf(I(sim, giant));
        RunUntil(sim, () => sim.Units.Hp[I(sim, giant)] * 100 <= max * (100 - percent), 240 * Tps, "the archers wear the giant down");
        foreach (int id in archers)
            if (I(sim, id) is var j and >= 0) sim.Units.RemoveAt(j);
    }

    [Fact]
    public void AGiantThatLivesThroughARealFightBecomesANamedNemesisScarredByWhatHurtIt()
    {
        var (sim, _, giant) = GiantDen();
        int plainMax = sim.MaxHpOf(I(sim, giant));
        HurtWithArchers(sim, giant, 40);
        Assert.Null(sim.Nemeses.Of(giant)); // the fight is not over yet
        RunUntil(sim, () => sim.Nemeses.Of(giant) != null, NemesisSystem.FightOverTicks + 2 * Tps, "the giant remembers the fight");

        var n = sim.Nemeses.Of(giant)!;
        Assert.Equal(1, n.Rank);
        Assert.Equal(WarbandFoe.Ranged, n.Scar);
        Assert.Equal(0, n.Grudge);
        Assert.EndsWith("the Arrow-Scarred", NemesisSystem.NameOf(n));
        Assert.Equal(plainMax + plainMax * NemesisSystem.RankHp / 100, sim.MaxHpOf(I(sim, giant)));
        Assert.Contains(sim.Events.After(-1, 0), e => e.Kind == GameEventKind.NemesisRose && e.Subject == giant);

        // Its bounty is up at once, and richer for its rank.
        var b = sim.Bounties.On(giant)!;
        Assert.Equal(1, b.Rank);
        int plain = b.Base + b.Harm / BountySystem.HarmPerGold + b.Kills * BountySystem.GoldPerKill;
        Assert.Equal(Math.Min(BountySystem.MostGold + BountySystem.NemesisMost, plain * (100 + BountySystem.NemesisGold) / 100), b.Gold);
    }

    [Fact]
    public void ALightScuffleIsForgotten()
    {
        var (sim, _, giant) = GiantDen();
        HurtWithArchers(sim, giant, 10);
        sim.Run(NemesisSystem.FightOverTicks + 2 * Tps);
        Assert.Null(sim.Nemeses.Of(giant));
        Assert.Equal(0, sim.Nemeses.Risen);
    }

    [Fact]
    public void ANemesisTakesLessFromTheTroopsThatScarredItAndStrikesThemHarder()
    {
        var (sim, _, giant) = GiantDen();
        int plainGiant = sim.SpawnUnit(Wild, "stone_giant", 20, 150);
        int archer = sim.SpawnUnit(0, "archer", 150, 20), spear = sim.SpawnUnit(0, "spearman", 152, 20);
        var c = sim.Content;
        int onPlain = sim.Combat.Damage(I(sim, archer), c.Unit("archer"), I(sim, plainGiant));
        int spearOnPlain = sim.Combat.Damage(I(sim, spear), c.Unit("spearman"), I(sim, plainGiant));
        int giantOnArcher = sim.Combat.Damage(I(sim, plainGiant), c.Unit("stone_giant"), I(sim, archer));

        HurtWithArchers(sim, giant, 40);
        RunUntil(sim, () => sim.Nemeses.Of(giant) != null, NemesisSystem.FightOverTicks + 2 * Tps, "the giant remembers the fight");
        int g = I(sim, giant);
        int onNemesis = sim.Combat.Damage(I(sim, archer), c.Unit("archer"), g);
        int spearOnNemesis = sim.Combat.Damage(I(sim, spear), c.Unit("spearman"), g);
        int nemesisOnArcher = sim.Combat.Damage(g, c.Unit("stone_giant"), I(sim, archer));
        Assert.True(onNemesis < spearOnNemesis * onPlain / spearOnPlain, $"arrows {onNemesis} of {onPlain}, spears {spearOnNemesis} of {spearOnPlain}");
        Assert.True(spearOnNemesis <= spearOnPlain, "every blow is a little less, if any");
        Assert.True(nemesisOnArcher > giantOnArcher, $"{nemesisOnArcher} on an archer, a plain giant {giantOnArcher}");
    }

    [Fact]
    public void ItRisesARankForEachFightItLivesThroughUpToTheHighestAndThenItsKillerTakesItsBounty()
    {
        var (sim, hall, giant) = GiantDen();
        for (int fight = 1; fight <= NemesisSystem.MaxRank + 1; fight++)
        {
            sim.Units.Hp[I(sim, giant)] = sim.MaxHpOf(I(sim, giant));
            HurtWithArchers(sim, giant, 40);
            int want = Math.Min(fight, NemesisSystem.MaxRank), fights = fight;
            RunUntil(sim, () => sim.Nemeses.Of(giant) is { } n && n.Fights == fights, NemesisSystem.FightOverTicks + 2 * Tps,
                $"fight {fight} remembered (fights {sim.Nemeses.Of(giant)?.Fights}, hp {sim.Units.Hp[I(sim, giant)]} of {sim.MaxHpOf(I(sim, giant))})");
            Assert.Equal(want, sim.Nemeses.Of(giant)!.Rank);
        }
        Assert.EndsWith("the Unbroken", NemesisSystem.NameOf(sim.Nemeses.Of(giant)!));
        Assert.Equal(NemesisSystem.MaxRank, sim.Bounties.On(giant)!.Rank);

        int before = hall.Stock[(int)Good.Gold];
        int gold = sim.Bounties.On(giant)!.Gold;
        Assert.True(gold > BountySystem.MostGold / 2, $"a rich bounty: {gold}");
        sim.Units.StopBleeding(I(sim, giant));
        sim.Units.Hp[I(sim, giant)] = 30;
        int gx = sim.Units.X[I(sim, giant)].FloorToInt(), gz = sim.Units.Z[I(sim, giant)].FloorToInt();
        var archers = Enumerable.Range(0, 4).Select(k => sim.SpawnUnit(0, "archer", gx - 6 + k * 2, gz - 6)).ToArray();
        sim.Schedule(sim.Tick, new AttackCommand(0, archers, giant));
        RunUntil(sim, () => !sim.Units.Exists(giant), 30 * Tps, "the nemesis falls");
        Assert.Empty(sim.Nemeses.All);
        Assert.Equal(1, sim.Nemeses.Slain);
        var claim = Assert.Single(sim.Bounties.Claims);
        Assert.Equal(0, claim.Player);
        Assert.True(claim.Gold >= gold, $"{claim.Gold} of {gold}");
    }

    [Fact]
    public void RestedAndHealedItComesBackForThePlayerWhoHurtItMostAndGoesHomeAfter()
    {
        var (sim, hall, giant) = GiantDen();
        HurtWithArchers(sim, giant, 40);
        RunUntil(sim, () => sim.Nemeses.Of(giant) != null, NemesisSystem.FightOverTicks + 2 * Tps, "the giant remembers the fight");
        var n = sim.Nemeses.Of(giant)!;
        Assert.Equal(VendettaState.Home, n.Vendetta);
        sim.Units.Hp[I(sim, giant)] = sim.MaxHpOf(I(sim, giant)); // licked its wounds
        RunUntil(sim, () => n.Vendetta == VendettaState.Out, NemesisSystem.RestTicks + 5 * Tps, "it sets out for its grudge");
        Assert.Equal(hall.Id, n.VendettaTarget);
        Assert.Contains(sim.Events.After(-1, 0), e => e.Kind == GameEventKind.NemesisVendetta && e.Subject == giant);

        // It walks right off its den, far past the leash, to the town hall.
        RunUntil(sim, () => hall.ColumnDistance(sim.Units.X[I(sim, giant)].FloorToInt(), sim.Units.Z[I(sim, giant)].FloorToInt()) <= NemesisSystem.ArriveReach + 1,
            NemesisSystem.OutTicks, "it reaches the town");
        RunUntil(sim, () => hall.Health < hall.MaxHealth, 20 * Tps, "it batters the town hall");
        RunUntil(sim, () => n.Vendetta == VendettaState.Returning, NemesisSystem.OutTicks, "its vendetta ends");
        RunUntil(sim, () => n.Vendetta == VendettaState.Home, 200 * Tps, "it goes home");
        Assert.Equal(1, n.Vendettas);
    }

    [Fact]
    public void HurtBadlyOnItsVendettaItRunsHomeToComeBackStronger()
    {
        var (sim, hall, giant) = GiantDen();
        HurtWithArchers(sim, giant, 40);
        RunUntil(sim, () => sim.Nemeses.Of(giant) != null, NemesisSystem.FightOverTicks + 2 * Tps, "the giant remembers the fight");
        var n = sim.Nemeses.Of(giant)!;
        sim.Units.Hp[I(sim, giant)] = sim.MaxHpOf(I(sim, giant));
        RunUntil(sim, () => n.Vendetta == VendettaState.Out, NemesisSystem.RestTicks + 5 * Tps, "it sets out for its grudge");
        sim.Run(5 * Tps);
        sim.Units.Hp[I(sim, giant)] = sim.MaxHpOf(I(sim, giant)) * (NemesisSystem.FleePercent - 5) / 100;
        RunUntil(sim, () => n.Vendetta == VendettaState.Fleeing, 3 * Tps, "it runs for home");
        RunUntil(sim, () => n.Vendetta == VendettaState.Home, 200 * Tps, "it gets home");
    }

    [Fact]
    public void AnArmyWeighsANemesisAsHarderToBeatAndSaysWhy()
    {
        var (sim, _, giant) = GiantDen();
        int plain = sim.SpawnUnit(Wild, "stone_giant", 150, 20);
        var men = Enumerable.Range(0, 30).Select(k => sim.SpawnUnit(0, k % 2 == 0 ? "archer" : "spearman", 20 + k % 6 * 2, 40 + k / 6 * 2)).ToArray();
        sim.Schedule(sim.Tick, new ArmyCommand(0, men, 0));
        sim.Step();
        var army = sim.Armies.All.Last();
        HurtWithArchers(sim, giant, 40, owner: 1);
        RunUntil(sim, () => sim.Nemeses.Of(giant) != null, NemesisSystem.FightOverTicks + 2 * Tps, "the giant remembers the fight");
        int g = I(sim, giant), p = I(sim, plain);
        sim.Units.Hp[g] = sim.Units.Hp[p]; // as hale as the plain one
        int vsNemesis = sim.Armies.Weigh(army, g).Percent, vsPlain = sim.Armies.Weigh(army, p).Percent;
        Assert.True(vsNemesis < vsPlain * 3 / 4, $"{vsNemesis}% against the nemesis, {vsPlain}% against a plain giant");

        // Hunting the bounties, the army's panel says why it leaves the nemesis be.
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.HuntBounties, 100, 100));
        sim.Step();
        var note = sim.Armies.HuntReport(army).Single(x => x.Bounty.Target == giant);
        Assert.Equal(vsNemesis >= ArmySystem.BountyOdds ? HuntWhy.CanBeat : HuntWhy.TooStrong, note.Why);
        Assert.Equal(ArmySystem.BountyOdds, note.Needed);
    }

    [Fact]
    public void SmallMonstersAndTheWarlordNeverBecomeNemeses()
    {
        var c = TestWorlds.Sim(TestWorlds.Flat(32, 8, 32, 3)).Content;
        Assert.False(NemesisSystem.Big(c.Unit("wolf")));
        Assert.False(NemesisSystem.Big(c.Unit("warlord")));
        Assert.True(NemesisSystem.Big(c.Unit("stone_giant")));
        Assert.True(NemesisSystem.Vengeful(c.Unit("stone_giant")));
        Assert.False(NemesisSystem.Vengeful(c.Unit("hydra"))); // its rampages go for the grudge instead
    }

    /// <summary>
    /// Set upon at its den once it is rested, a nemesis stays to see the fight out and lick its wounds before it sets out: it
    /// does not walk off past the army that is fighting it.
    /// </summary>
    [Fact]
    public void SetUponAtItsDenItStaysHomeUntilRestedAgain()
    {
        var (sim, _, giant) = GiantDen();
        HurtWithArchers(sim, giant, 40);
        RunUntil(sim, () => sim.Nemeses.Of(giant) != null, NemesisSystem.FightOverTicks + 2 * Tps, "the giant remembers the fight");
        var n = sim.Nemeses.Of(giant)!;
        sim.Run(NemesisSystem.RestTicks - 10 * Tps); // nearly rested
        sim.Units.Hp[I(sim, giant)] = sim.MaxHpOf(I(sim, giant));
        HurtWithArchers(sim, giant, 10); // a scuffle at its den, too light to scar it
        long struck = sim.Tick;
        Assert.True(n.VendettaTick >= struck + NemesisSystem.RestTicks - 240 * Tps, $"it rests again: may set out at {n.VendettaTick}, struck at {struck}");
        sim.Units.Hp[I(sim, giant)] = sim.MaxHpOf(I(sim, giant));
        sim.Run(30 * Tps);
        Assert.Equal(VendettaState.Home, n.Vendetta);
    }

    /// <summary>
    /// An army clearing the lairs weighs a nemesis with its scars, as a bounty's monster is weighed, and leaves its den be if it
    /// cannot beat it; the same army takes on a plain giant's den.
    /// </summary>
    [Fact]
    public void AnArmyClearingTheLairsLeavesANemesisItCannotBeat()
    {
        foreach (bool nemesis in new[] { true, false })
        {
            var (sim, _, giant) = GiantDen();
            if (nemesis)
            {
                HurtWithArchers(sim, giant, 40);
                RunUntil(sim, () => sim.Nemeses.Of(giant) != null, NemesisSystem.FightOverTicks + 2 * Tps, "the giant remembers the fight");
            }
            sim.Units.StopBleeding(I(sim, giant));
            sim.Units.Hp[I(sim, giant)] = sim.MaxHpOf(I(sim, giant));
            var men = Enumerable.Range(0, 16).Select(k => sim.SpawnUnit(0, k % 3 == 0 ? "archer" : "spearman", 90 + k % 4 * 2, 94 + k / 4 * 2)).ToArray();
            sim.Schedule(sim.Tick, new ArmyCommand(0, men, 0));
            sim.Step();
            var army = sim.Armies.Of(men[0])!;
            if (nemesis) Assert.False(sim.Armies.CanBeat(army, I(sim, giant)));
            sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.ClearLairs, 92, 96));
            sim.Run(5 * Tps);
            var lair = sim.Monsters.Lairs.Single(l => l.Pack.Contains(giant));
            Assert.Equal(nemesis ? 0 : lair.Id, army.Target);
        }
    }
}
