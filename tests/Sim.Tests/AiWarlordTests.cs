using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Hard against a warlord who hunts it (AiPlayer.Warlord.cs): his warband holds its soldiers at home only while he is
/// out hunting it, and once he is beaten off its wave follows him to his camp.
/// </summary>
public class AiWarlordTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3;
    private const int HallX = 24, HallZ = 128;

    private static (Simulation Sim, Lair Camp) Hunted(int spearmen, int x, int z)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(256, 16, 256, Ground));
        sim.Map.Starts.Add(new StartArea(0, HallX, Ground + 1, HallZ));
        sim.Map.Starts.Add(new StartArea(1, 256 - HallX, Ground + 1, HallZ));
        sim.PlaceStartingBuildings();
        var hall = sim.Economy.TownHall(0)!;
        for (int k = 0; k < spearmen; k++) sim.SpawnUnit(0, "spearman", HallX - 4 + k % 8, hall.MaxZ + 2 + k / 8);
        var camp = sim.Monsters.Place(sim.Content.Unit("warlord"), x, z)!;
        sim.Monsters.RouseWarlord(camp);
        return (sim, camp);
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

    private static string Journal(AiPlayer ai) => string.Join("\n", ai.Journal.Select(j => $"{j.Tick / Tps}s {j.Text}"));

    /// <summary>
    /// He hunts it with his warband and is met at home by many times his worth: while he is out hunting it his warband is
    /// a big raid, but beaten off and fleeing he is none, and its wave then follows him to his camp and clears it.
    /// </summary>
    [Fact]
    public void ABeatenOffWarlordIsFollowedToHisCamp()
    {
        var (sim, camp) = Hunted(20, HallX + 60, HallZ + 100);
        var ai = new AiPlayer(0, 1, AiLevel.Hard) { JointAttacks = false };
        Assert.True(Play(sim, ai, () => camp.Warlord == WarlordState.Hunting, (MonsterSystem.RouseSeconds + 2) * Tps), "the warlord to set out");
        var hall = sim.Economy.TownHall(0)!;
        for (int k = 0; k < 56; k++) sim.SpawnUnit(0, "spearman", HallX - 4 + k % 8, hall.MaxZ + 5 + k / 8);
        Play(sim, ai, () => false, 2);
        Assert.True(ai.BigRaid, $"his warband is worth {ai.RaidPower}");

        bool fled = false, heldWhileFleeing = false;
        bool struck = Play(sim, ai, () =>
        {
            if (camp.Warlord == WarlordState.Fleeing)
            {
                fled = true;
                heldWhileFleeing |= ai.BigRaid;
            }
            return ai.WarlordStrikes > 0;
        }, 5 * 60 * Tps);
        Assert.True(struck, $"its wave to follow him: {camp.Warlord}, fled {fled}\n{Journal(ai)}");
        Assert.False(heldWhileFleeing, "his warband held its soldiers back while he fled");
        Assert.Contains(ai.Journal, j => j.Text.StartsWith("strikes at the"));
        Assert.True(Play(sim, ai, () => camp.Cleared, AiPlayer.WarlordStrikeTicks), $"the camp to be cleared: pack {camp.Pack.Count}, band {camp.Band.Count}\n{Journal(ai)}");
        Assert.Equal(0, camp.ClearedBy);
    }

    /// <summary>
    /// A wave is not sent at a warlord's camp it does not outweigh: with only a dozen spearmen at home and his warband
    /// unbroken at the camp, it never strikes there.
    /// </summary>
    [Fact]
    public void AWarlordItCannotBeatIsLeftAtHisCamp()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(256, 16, 256, Ground));
        sim.Map.Starts.Add(new StartArea(0, HallX, Ground + 1, HallZ));
        sim.Map.Starts.Add(new StartArea(1, 256 - HallX, Ground + 1, HallZ));
        sim.PlaceStartingBuildings();
        var hall = sim.Economy.TownHall(0)!;
        for (int k = 0; k < 14; k++) sim.SpawnUnit(0, "spearman", HallX - 4 + k % 8, hall.MaxZ + 2 + k / 8);
        sim.Monsters.Place(sim.Content.Unit("warlord"), HallX + 60, HallZ + 100);
        var ai = new AiPlayer(0, 1, AiLevel.Hard) { JointAttacks = false };
        Play(sim, ai, () => false, 60 * Tps);
        Assert.Equal(0, ai.WarlordStrikes); // he has never hunted it: his camp is not one it follows anyone to
    }
}
