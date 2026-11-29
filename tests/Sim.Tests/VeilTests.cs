using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Elves' Forest veil (see "The Elves" in docs/rules.md): once researched, a unit of theirs standing still within 2
/// columns of a tree trunk is hidden, as a shinobi is (<see cref="TechEffectType.Veil"/>, <c>CombatSystem.Veil.cs</c>).
/// </summary>
public class VeilTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Elves = 0, Settlers = 1;

    private static Simulation Flat(bool veil, bool tree = true, int size = 64)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = true;
        sim.SetFaction(Elves, "elves");
        if (tree) Assert.True(Trees.Grow(sim.World, 28, Ground, 30, 5, 0, TreeKind.Broadleaf, 1));
        if (veil) sim.Economy.Grant(Elves, sim.Content.Tech("elf_veil"));
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    [Fact]
    public void ForestVeilIsAnElvesTech()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, Ground)).Content;
        var veil = db.Tech("elf_veil");
        Assert.Equal("Forest veil", veil.Name);
        Assert.Equal("elves", veil.Faction?.Id);
        Assert.Contains(veil.Requires, t => t.Id == "archery");
        var e = Assert.Single(veil.Effects);
        Assert.Equal(TechEffectType.Veil, e.Type);
        Assert.Equal(2, e.Radius);
    }

    [Fact]
    public void AUnitStandingStillByATreeIsHiddenWithForestVeil()
    {
        var sim = Flat(veil: true);
        int warden = sim.SpawnUnit(Elves, "glade_warden", 30, 30, Stand); // two columns from the trunk at 28
        sim.Schedule(0, new StanceCommand(Elves, new[] { warden }, UnitStance.Hold));
        int spear = sim.SpawnUnit(Settlers, "spearman", 36, 30, Stand); // well within sight both ways
        sim.Run(Tps);
        int w = Index(sim, warden);
        Assert.True(sim.Combat.Hiding(w));
        Assert.True(sim.Combat.HidingInWoods(w));
        Assert.True(sim.Combat.Lurking(w));
        Assert.False(sim.Vision.SeesUnit(Settlers, w));
        Assert.Equal(0, sim.Units.Target[Index(sim, spear)]); // nobody goes after it from further off

        // Walking, it shows; stopped again by the tree, it hides again.
        sim.Schedule(sim.Tick, new MoveCommand(Elves, new[] { warden }, 30, 10, Stand));
        sim.Run(3);
        w = Index(sim, warden);
        Assert.False(sim.Combat.Hiding(w));
        Assert.True(sim.Vision.SeesUnit(Settlers, w));
        sim.Schedule(sim.Tick, new StopCommand(Elves, new[] { warden }));
        sim.Run(3);
        Assert.True(sim.Combat.Hiding(Index(sim, warden)));
    }

    [Fact]
    public void WithoutTheTechOrTheTreesNobodyIsHidden()
    {
        foreach (var (veil, tree) in new[] { (false, true), (true, false) })
        {
            var sim = Flat(veil, tree);
            int warden = sim.SpawnUnit(Elves, "glade_warden", 30, 30, Stand);
            sim.Schedule(0, new StanceCommand(Elves, new[] { warden }, UnitStance.Hold));
            sim.SpawnUnit(Settlers, "spearman", 36, 30, Stand);
            sim.Run(Tps);
            int w = Index(sim, warden);
            Assert.False(sim.Combat.Hiding(w));
            Assert.True(sim.Vision.SeesUnit(Settlers, w));
        }

        // Too far from the trunk (three columns), the veil does not reach.
        var far = Flat(veil: true);
        int f = far.SpawnUnit(Elves, "glade_warden", 31, 30, Stand);
        far.Schedule(0, new StanceCommand(Elves, new[] { f }, UnitStance.Hold));
        far.SpawnUnit(Settlers, "spearman", 37, 30, Stand);
        far.Run(Tps);
        Assert.False(far.Combat.Hiding(Index(far, f)));

        // The veil is the Elves': another player's units by the same tree are seen.
        var other = Flat(veil: true);
        int s = other.SpawnUnit(Settlers, "spearman", 30, 30, Stand);
        other.Schedule(0, new StanceCommand(Settlers, new[] { s }, UnitStance.Hold));
        other.SpawnUnit(Elves, "glade_warden", 36, 30, Stand);
        other.Run(3);
        Assert.False(other.Combat.Hiding(Index(other, s)));
    }

    [Fact]
    public void AVeiledArcherShootsWhatSheSeesAndShowsAsSheDoes()
    {
        var sim = Flat(veil: true);
        int archer = sim.SpawnUnit(Elves, "elf_archer", 30, 30, Stand);
        sim.Run(Tps);
        Assert.True(sim.Combat.Hiding(Index(sim, archer)));
        int spear = sim.SpawnUnit(Settlers, "spearman", 40, 30, Stand); // within her reach
        sim.Run(Tps);
        int a = Index(sim, archer);
        Assert.Equal(spear, sim.Units.Target[a]);
        Assert.False(sim.Combat.Hiding(a));
        Assert.True(sim.Vision.SeesUnit(Settlers, a));
    }

    [Fact]
    public void ForestVeilMatchesAreTheSameEveryTime()
    {
        ulong Run()
        {
            var sim = Flat(veil: true, size: 96);
            sim.Map.Starts.Add(new StartArea(Elves, 20, Stand, 40));
            sim.Map.Starts.Add(new StartArea(Settlers, 70, Stand, 40));
            sim.SpawnStartingUnits(12);
            sim.SpawnUnit(Elves, "elf_archer", 30, 30, Stand);
            sim.SpawnUnit(Elves, "glade_warden", 29, 32, Stand);
            sim.SpawnUnit(Settlers, "spearman", 45, 30, Stand);
            sim.Run(20 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }
}
