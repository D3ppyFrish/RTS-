using System.Linq;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The match's highlights (<c>Highlights.cs</c>, "Highlights" in docs/playing.md): the best moments noted as the match is
/// played, picked for the reel at its end, and noting them changes nothing.
/// </summary>
public class HighlightTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation World()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(160, 16, 160, 3));
        sim.Fog = false;
        sim.DayNight = false;
        sim.TestMode = true;
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 10, 10);
        sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 140, 140);
        return sim;
    }

    private static int[] Spawn(Simulation sim, int owner, int n, string kind, int x, int z)
    {
        var ids = new int[n];
        for (int k = 0; k < n; k++) ids[k] = sim.SpawnUnit(owner, kind, x + k % 3 * 2, z + k / 3 * 2);
        return ids;
    }

    private static void Clash(Simulation sim, int n, int x, int z)
    {
        var a = Spawn(sim, 0, n, "spearman", x - 5, z);
        var b = Spawn(sim, 1, n, "spearman", x + 5, z);
        sim.Schedule(sim.Tick, new AttackMoveCommand(0, a, x + 7, z));
        sim.Schedule(sim.Tick, new AttackMoveCommand(1, b, x - 7, z));
    }

    private static void Run(Simulation sim, HighlightRecorder? rec, int seconds)
    {
        for (int t = 0; t < seconds * Tps; t++)
        {
            sim.Step();
            rec?.Tick();
        }
    }

    [Fact]
    public void AQuietMatchHasNoHighlights()
    {
        var sim = World();
        var rec = new HighlightRecorder(sim);
        Spawn(sim, 0, 4, "spearman", 40, 40);
        Run(sim, rec, 20);
        Assert.Empty(rec.Reel());
    }

    [Fact]
    public void ABattleIsNotedWithAClipAroundItsHeight()
    {
        var sim = World();
        var rec = new HighlightRecorder(sim);
        Run(sim, rec, 10);
        Clash(sim, 9, 80, 80);
        Run(sim, rec, 40);
        var reel = rec.Reel();
        var battle = Assert.Single(reel);
        Assert.Equal(HighlightKind.Battle, battle.Kind);
        Assert.InRange(battle.X, 65, 95);
        Assert.InRange(battle.Z, 70, 90);
        Assert.InRange(battle.Peak, battle.ClipStart, battle.ClipEnd);
        Assert.InRange(battle.ClipEnd - battle.ClipStart, HighlightRecorder.MinClipSeconds * Tps, HighlightRecorder.MaxClipSeconds * Tps);
        Assert.True(battle.ClipStart >= 10 * Tps, "the clip starts once the fight is coming, not at the start of the match");
        Assert.StartsWith("Battle: ", battle.Caption);
    }

    [Fact]
    public void ABossSlainIsTheMomentsHeight()
    {
        var sim = World();
        var rec = new HighlightRecorder(sim);
        int giant = sim.SpawnUnit(Simulation.WildPlayer, "stone_giant", 80, 80);
        var men = Spawn(sim, 0, 9, "spearman", 70, 80);
        sim.Schedule(sim.Tick, new AttackCommand(0, men, giant));
        Run(sim, rec, 12);
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(0, new[] { giant }, SandboxAction.Kill));
        long killed = sim.Tick;
        Run(sim, rec, 10);
        var slain = Assert.Single(rec.Reel(), h => h.Kind == HighlightKind.BossSlain);
        Assert.InRange(slain.Peak, killed, killed + 2 * Tps);
        Assert.Contains("Stone giant", slain.Caption);
        Assert.True(slain.Score >= HighlightRecorder.SlainBonus);
    }

    [Fact]
    public void WallsBroughtDownAreAHighlight()
    {
        var sim = World();
        var rec = new HighlightRecorder(sim);
        var barrier = sim.Content.Building("barrier");
        for (int z = 76; z <= 84; z++) sim.Economy.PlaceFinished(1, barrier, 80, z);
        Run(sim, rec, 2);
        for (int z = 76; z <= 84; z++) sim.Schedule(sim.Tick, new SandboxDamageCommand(0, 80, z, 100000));
        Run(sim, rec, 6);
        var down = Assert.Single(rec.Reel(), h => h.Kind == HighlightKind.WallsDown);
        Assert.EndsWith("walls are broken", down.Caption);
        Assert.True(down.Score > HighlightRecorder.WallBonus, "more than one piece down counts for more");
    }

    [Fact]
    public void TheReelPicksTheBestFewApartInTimeInOrder()
    {
        var sim = World();
        var rec = new HighlightRecorder(sim);
        // Eight fights one after another, each in a new place, the later ones bigger.
        for (int k = 0; k < 8; k++)
        {
            Clash(sim, 3 + k, 30 + k % 4 * 30, 40 + k / 4 * 60);
            Run(sim, rec, 30);
        }
        var reel = rec.Reel(4);
        Assert.Equal(4, reel.Count);
        for (int i = 1; i < reel.Count; i++)
            Assert.True(reel[i].ClipStart >= reel[i - 1].ClipEnd + HighlightRecorder.GapSeconds * Tps, "clips in order and apart");
        // The biggest fights made it in.
        var all = rec.Reel(8);
        var best = all.OrderByDescending(h => h.Score).Take(4).Select(h => h.Peak).OrderBy(p => p);
        Assert.Equal(best, reel.Select(h => h.Peak));
    }

    [Fact]
    public void NotingTheHighlightsChangesNothing()
    {
        ulong Play(bool noted)
        {
            var sim = World();
            var rec = noted ? new HighlightRecorder(sim) : null;
            Clash(sim, 8, 60, 60);
            int giant = sim.SpawnUnit(Simulation.WildPlayer, "stone_giant", 110, 110);
            var men = Spawn(sim, 0, 6, "spearman", 100, 110);
            sim.Schedule(sim.Tick, new AttackCommand(0, men, giant));
            Run(sim, rec, 40);
            if (noted) Assert.NotEmpty(rec!.Reel());
            return sim.StateHash();
        }
        Assert.Equal(Play(false), Play(true));
    }
}
