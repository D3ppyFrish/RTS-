using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Computer players raided by a gnolls' war camp (AiPlayer.Raided.cs): the raiders are enemies to its defence like a
/// rival's soldiers, the camp is known to it from the first raid, and its hunting parties go for that camp while its
/// raiders are out, when the few left at home are worth little.
/// </summary>
public class AiRaidedTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3;
    private const int HallX = 24, HallZ = 128;

    private static Simulation WithSpearmen(int count, bool rival = false)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(256, 16, 256, Ground));
        sim.Map.Starts.Add(new StartArea(0, HallX, Ground + 1, HallZ));
        if (rival) sim.Map.Starts.Add(new StartArea(1, 256 - HallX, Ground + 1, HallZ));
        sim.PlaceStartingBuildings();
        var hall = sim.Economy.TownHall(0)!;
        for (int k = 0; k < count; k++) sim.SpawnUnit(0, "spearman", HallX - 4 + k % 8, hall.MaxZ + 2 + k / 8);
        return sim;
    }

    private static bool Play(Simulation sim, AiPlayer ai, Func<bool> done, int maxTicks)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return true;
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        return done();
    }

    /// <summary>
    /// Twelve spearmen cannot take on a full camp of seven gnolls, so no party goes for it before it raids. On the
    /// fifteenth minute four gnolls come at the town hall: they are met at the hall and cut down, the camp is known to be
    /// the raider's, and with only three left at home a party goes and clears it, hoard and all.
    /// </summary>
    [Theory]
    [InlineData(AiLevel.Normal)]
    [InlineData(AiLevel.Hard)]
    public void ARaidIsFoughtOffAndTheCampThatSentItCleared(AiLevel level)
    {
        var sim = WithSpearmen(12);
        var hall = sim.Economy.TownHall(0)!;
        var lair = sim.Monsters.Place(sim.Content.Unit("gnoll"), HallX + 110, HallZ + 20)!;
        var ai = new AiPlayer(0, 1, level);

        Assert.True(Play(sim, ai, () => lair.Raiders.Count > 0, 902 * Tps), "the camp to raid");
        Assert.Equal(7, lair.Pack.Count);
        Assert.Equal(0, ai.Hunts);
        Assert.NotEqual(lair.Id, ai.HuntLair);
        var raiders = lair.Raiders.ToArray();
        int food = hall.Stock[(int)Good.Food];

        Play(sim, ai, () => false, 1);
        Assert.Equal(new[] { lair.Id }, ai.RaidedBy);
        bool sent = false;
        bool done = Play(sim, ai, () => (sent |= ai.HuntLair == lair.Id) && lair.Cleared, 6 * 60 * Tps);
        Assert.True(done, string.Join("\n", ai.Journal.Select(j => $"{j.Tick / Tps}s {j.Text}")) + $"\npack {lair.Pack.Count} raiders {lair.Raiders.Count} sent {sent}");
        Assert.All(raiders, id => Assert.True(sim.Units.IndexOf(id) < 0));
        Assert.Equal(0, lair.ClearedBy);
        Assert.InRange(hall.Stock[(int)Good.Food], food - 25, int.MaxValue);
    }
    /// <summary>
    /// In Survival the waves of the wild come from no lair, but they are out to raze its town all the same: once a wave is
    /// by its buildings Hard defends against it as against raiders, and sees it off with the hall standing.
    /// </summary>
    [Fact]
    public void ASurvivalWaveIsMetAsRaiders()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(256, 16, 256, Ground));
        sim.Survival = 0;
        sim.Map.Starts.Add(new StartArea(0, HallX + 100, Ground + 1, HallZ));
        sim.Map.Starts.Add(new StartArea(1, HallX + 200, Ground + 1, HallZ));
        sim.PlaceStartingBuildings();
        var hall = sim.Economy.TownHall(0)!;
        for (int k = 0; k < 12; k++) sim.SpawnUnit(0, "spearman", hall.X - 4 + k % 8, hall.MaxZ + 2 + k / 8);
        var ai = new AiPlayer(0, 1, AiLevel.Hard);

        Assert.True(Play(sim, ai, () => sim.Waves.Out.Count > 0, (int)SurvivalSystem.FirstWaveTicks + Tps), "the first wave");
        var wave = sim.Waves.Out[0];
        bool defended = false;
        bool beaten = Play(sim, ai, () => (defended |= ai.Doing == "defend") && sim.Waves.Beaten > 0, 3 * 60 * Tps);
        Assert.True(defended, "it defends against the wave");
        Assert.True(beaten, string.Join("\n", ai.Journal.Select(j => $"{j.Tick / Tps}s {j.Text}")));
        Assert.All(wave.Monsters, id => Assert.True(sim.Units.IndexOf(id) < 0));
        Assert.NotNull(sim.Economy.TownHall(0));
    }

    /// <summary>A match with Hard's town at the west end, a rival's town hall at the east end and a roused warlord's camp at (x, z).</summary>
    private static (Simulation Sim, Lair Camp) Hunted(int spearmen, int x, int z)
    {
        var sim = WithSpearmen(spearmen, rival: true);
        var camp = sim.Monsters.Place(sim.Content.Unit("warlord"), x, z)!;
        sim.Monsters.RouseWarlord(camp);
        return (sim, camp);
    }

    /// <summary>
    /// A warlord out hunting it is a force to reckon with. With soldiers enough for a wave at its rival, Hard sends
    /// none while his warband is out: nearly all of them are the guard it takes to be worth half again as much as it, and
    /// they meet him together at home. Once he has been seen off a wave sets out, after him to his camp first
    /// (AiPlayer.Warlord.cs) or at its rival.
    /// </summary>
    [Fact]
    public void WhileAWarbandHuntsItHardKeepsItsSoldiersAtHome()
    {
        var (sim, camp) = Hunted(20, HallX + 60, HallZ + 100);
        var ai = new AiPlayer(0, 1, AiLevel.Hard) { JointAttacks = false };
        Play(sim, ai, () => false, 2);
        Assert.Equal(0, ai.RaidPower); // mustering at his camp, he is nobody's raider
        Assert.False(ai.BigRaid);
        Assert.True(ai.GuardPercentNow(sim) < 50);

        Assert.True(Play(sim, ai, () => camp.Warlord == WarlordState.Hunting, (MonsterSystem.RouseSeconds + 2) * Tps), "the warlord to set out");
        Assert.Equal(0, camp.Rival);
        var hall = sim.Economy.TownHall(0)!;
        for (int k = 0; k < 36; k++) sim.SpawnUnit(0, "spearman", HallX - 4 + k % 8, hall.MaxZ + 5 + k / 8);
        Play(sim, ai, () => false, 2);
        Assert.Equal(new[] { camp.Id }, ai.RaidedBy);
        Assert.True(ai.BigRaid, $"his warband is worth {ai.RaidPower}");
        Assert.True(ai.GuardPercentNow(sim) >= 80, $"the guard is {ai.GuardPercentNow(sim)}% of those at home");

        // He comes, is met by all of them and runs for his camp: nobody was sent anywhere meanwhile.
        bool home = Play(sim, ai, () =>
        {
            if (ai.BigRaid) Assert.Equal((0, 0, 0), (ai.Waves, ai.Forays, ai.Hunts));
            return !ai.BigRaid && camp.Warlord == WarlordState.Mustering;
        }, 3 * 60 * Tps);
        Assert.True(home, $"the warlord to be seen off: {camp.Warlord}, his warband worth {ai.RaidPower}");
        Assert.True(Play(sim, ai, () => ai.Waves == 1 || ai.WarlordStrikes == 1, 100 * Tps), $"doing {ai.Doing}, the guard {ai.GuardPercentNow(sim)}%\n"
            + string.Join("\n", ai.Journal.Where(j => !j.Text.StartsWith("finds an enemy")).Select(j => $"{j.Tick / Tps}s {j.Text}")));
    }

    /// <summary>
    /// A warlord who goes for the storage comes at a storehouse of Hard's outside its wall, forty-five columns from its
    /// town hall. A few raiders there would be met by a party worth three times what it sees of them, or by everyone if
    /// that takes everyone; a warband worth more than half its army is weighed whole from the first of it to show, and
    /// waited for by everyone in line by the town hall, as a rival's army would be.
    /// </summary>
    [Fact]
    public void AWarbandAtAFarStorehouseIsWaitedForByTheTownHall()
    {
        // The chief is dealt by where the camp stands: a place whose chief burns storehouses.
        Simulation? sim = null;
        Lair? camp = null;
        for (int k = 0; k < 24 && camp == null; k++)
        {
            var (s, c) = Hunted(30, HallX + 120 + k, HallZ + 100);
            if (MonsterSystem.ChiefOf(c)!.Prey == WarlordPrey.Town) (sim, camp) = (s, c);
        }
        Assert.NotNull(camp);
        var hall = sim!.Economy.TownHall(0)!;
        var store = sim.Economy.PlaceFinished(0, sim.Content.Building("storehouse"), HallX + 34, HallZ + 32)!;
        var ai = new AiPlayer(0, 1, AiLevel.Hard) { JointAttacks = false };
        var u = sim.Units;
        var (hx, hz) = (hall.X + hall.Def.SizeX / 2, hall.Z + hall.Def.SizeZ / 2);
        Assert.True(IntMath.Distance(store.X, store.Z, hx, hz) > AiPlayer.HardHallRadius + AiPlayer.HardDefendRadius); // not by the town hall
        bool ByStore() => camp!.Pack.Concat(camp.Band).Any(id => u.IndexOf(id) is >= 0 and var i
            && store.ColumnDistance(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) <= AiPlayer.HardDefendRadius / 2);
        bool came = Play(sim, ai, () => ai.Doing == "defend" && ByStore(), 90 * Tps);
        Assert.True(came, $"the warband to come at the storehouse: {camp!.Warlord}, hunting player {camp.Rival}, Hard doing {ai.Doing}");
        Assert.Equal(0, camp!.Rival);
        Assert.True(ai.BigRaid);
        int furthest = 0;
        Play(sim, ai, () =>
        {
            for (int i = 0; i < u.Count; i++)
                if (u.Owner[i] == 0 && sim.Content.Units[u.Def[i]].Id == "spearman")
                    furthest = Math.Max(furthest, IntMath.Distance(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), hx, hz));
            return camp.Prey != -store.Id; // he is done with the storehouse
        }, 15 * Tps);
        Assert.True(furthest <= AiPlayer.HardHallRadius, $"a spearman went {furthest} columns from the town hall");
    }
}
