using Rts.Sim.Content;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Elves' Woodland stride (see "Woodland stride" in docs/rules.md): once researched, a unit of theirs within 3 columns
/// of a tree trunk moves a third faster (<see cref="TechEffectType.Stride"/>, <c>CombatSystem.Stride.cs</c>).
/// </summary>
public class StrideTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Elves = 0, Settlers = 1;
    private const int Lane = 30; // the units walk along this row, trees three columns to the side

    private static Simulation Flat(bool stride, bool trees = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 64, Ground));
        sim.SetFaction(Elves, "elves");
        if (trees)
            for (int x = 6; x <= 90; x += 6)
                Assert.True(Trees.Grow(sim.World, x, Ground, Lane - 3, 5, 0, TreeKind.Broadleaf, (ulong)x));
        if (stride) sim.Economy.Grant(Elves, sim.Content.Tech("elf_stride"));
        return sim;
    }

    /// <summary>How far (whole columns) a unit of this type walks east along the lane in two seconds.</summary>
    private static int Walked(bool stride, bool trees = true, int player = Elves, string unit = "glade_warden")
    {
        var sim = Flat(stride, trees);
        int id = sim.SpawnUnit(player, unit, 8, Lane, Stand);
        sim.Schedule(0, new MoveCommand(player, new[] { id }, 90, Lane, Stand));
        sim.Run(2 * Tps);
        return sim.Units.X[sim.Units.IndexOf(id)].FloorToInt() - 8;
    }

    [Fact]
    public void WoodlandStrideIsAnElvesTech()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, Ground)).Content;
        var tech = db.Tech("elf_stride");
        Assert.Equal("Woodland stride", tech.Name);
        Assert.Equal("elves", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "elf_veil");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Stride, e.Type);
        Assert.Equal(3, e.Radius);
        Assert.Equal(33, e.Percent);
    }

    [Fact]
    public void AUnitByTheTreesWalksAThirdFasterWithWoodlandStride()
    {
        int plain = Walked(stride: false), striding = Walked(stride: true);
        Assert.True(plain >= 6, $"walked {plain}");
        Assert.InRange(striding, plain * 125 / 100, plain * 140 / 100 + 1);
    }

    [Fact]
    public void StrideNeedsTheTreesTheTechAndAnElf()
    {
        int plain = Walked(stride: false);
        Assert.Equal(plain, Walked(stride: true, trees: false)); // in the open it walks as anyone does

        // Another player's units by the same trees walk as ever.
        int spear = Walked(stride: false, player: Settlers, unit: "spearman");
        Assert.Equal(spear, Walked(stride: true, player: Settlers, unit: "spearman"));

        // Siege machines do not stride.
        Assert.Equal(Walked(stride: false, unit: "catapult"), Walked(stride: true, unit: "catapult"));
    }

    [Fact]
    public void StridingIsWorkedOutFromWhereTheUnitStands()
    {
        var sim = Flat(stride: true);
        int near = sim.SpawnUnit(Elves, "elf_archer", 30, Lane, Stand); // three columns from the trunks at row 27
        int far = sim.SpawnUnit(Elves, "elf_archer", 30, Lane + 1, Stand); // four
        int foe = sim.SpawnUnit(Settlers, "spearman", 30, Lane - 1, Stand);
        sim.Run(1);
        Assert.True(sim.Combat.Striding(sim.Units.IndexOf(near)));
        Assert.Equal(33, sim.Combat.StrideOf(sim.Units.IndexOf(near)));
        Assert.False(sim.Combat.Striding(sim.Units.IndexOf(far)));
        Assert.False(sim.Combat.Striding(sim.Units.IndexOf(foe)));
    }

    [Fact]
    public void WoodlandStrideMatchesAreTheSameEveryTime()
    {
        ulong Run()
        {
            var sim = Flat(stride: true);
            sim.Map.Starts.Add(new StartArea(Elves, 20, Stand, 40));
            sim.Map.Starts.Add(new StartArea(Settlers, 70, Stand, 40));
            sim.SpawnStartingUnits(12);
            int w = sim.SpawnUnit(Elves, "glade_warden", 10, Lane, Stand);
            sim.Schedule(0, new MoveCommand(Elves, new[] { w }, 70, Lane, Stand));
            sim.Run(20 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }
}
