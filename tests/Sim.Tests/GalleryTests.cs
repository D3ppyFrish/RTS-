using System;
using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Mine galleries: sappers undermining an enemy wall, propping it, firing the props and bringing it down.</summary>
public class GalleryTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 8; // deep enough to dig under: buildings stand on 9
    private const int Base = Ground + 1;
    private const int Front = 29, Core = 30, Back = 31; // player 0's stone wall three columns thick along x, facing -z

    private static Simulation Walled()
    {
        var w = TestWorlds.Flat(64, 24, 64, Ground);
        var sim = TestWorlds.Sim(w);
        for (int x = 1; x < 63; x++)
        {
            Place(sim, 0, "stone_facing", x, Front);
            Place(sim, 0, "stone_wall", x, Core);
            Place(sim, 0, "stone_facing", x, Back);
        }
        sim.Economy.PlaceFinished(1, sim.Content.Building("storehouse"), 30, 6)!.Stock[(int)Good.Wood] = 200;
        return sim;
    }

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"no room for a {def} at {x}, {z}");

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    private static int[] Sappers(Simulation sim, int n, int owner = 1, int z = 20) =>
        Enumerable.Range(0, n).Select(k => sim.SpawnUnit(owner, "sapper", 29 + k, z)).ToArray();

    private static bool WallAt(Simulation sim, int x, int z) => sim.Buildings.AtColumn(x, z) != null;

    private static int Count(Simulation sim, BlockType t)
    {
        int n = 0;
        for (int x = 20; x < 40; x++)
        for (int z = 20; z < 40; z++)
        for (int y = 0; y < sim.World.SizeY; y++)
            if (sim.World.Get(x, y, z) == t) n++;
        return n;
    }

    [Fact]
    public void SappersPropTheWallFireThePropsAndBringItDown()
    {
        var sim = Walled();
        var crew = Sappers(sim, 2);
        long wood = sim.Economy.Player(1).Spent[(int)Good.Wood];
        sim.Schedule(sim.Tick, new UndermineCommand(1, crew, 30, Front));
        sim.Step();
        var g = Assert.Single(sim.Economy.Galleries);
        Assert.Equal(GalleryStage.Digging, g.Stage);
        // Under the three columns of the line and one either side of each: nine props.
        Assert.Equal(9, g.Props);
        Assert.Equal(Base - EconomySystem.GalleryDepth, g.Deep);
        Assert.Equal((30, 29 - EconomySystem.GalleryLead), (g.MouthX, g.MouthZ));

        // While they dig and prop, the wall stands on the props.
        RunUntil(sim, () => g.PropsIn >= 4, 120 * Tps, "four props in");
        Assert.True(WallAt(sim, 30, Front) && WallAt(sim, 30, Core));
        Assert.Equal(BlockType.Prop, sim.World.Get(30, Base - 1, Front));
        Assert.True(Count(sim, BlockType.Prop) >= 4);

        RunUntil(sim, () => g.Stage == GalleryStage.Burning, 180 * Tps, "the props fired");
        Assert.Equal(9 * EconomySystem.PropWood, sim.Economy.Player(1).Spent[(int)Good.Wood] - wood);
        Assert.True(WallAt(sim, 30, Core)); // still up while they burn
        int fired = sim.Events.All.Count(e => e.Kind == GameEventKind.GalleryFired && e.Player == 0);
        Assert.Equal(1, fired); // the wall's owner sees the smoke

        RunUntil(sim, () => sim.Economy.Galleries.Count == 0, EconomySystem.PropBurnTicks + 2 * Tps, "the props to burn through");
        Assert.Equal(GalleryEnd.Brought, sim.Economy.GalleryEnded(g.Id));
        sim.Run(5 * Tps);
        // The wall over the gallery is down, three columns wide, through all three columns of it; its neighbours stand.
        foreach (int x in new[] { 29, 30, 31 })
        foreach (int z in new[] { Front, Core, Back })
            Assert.False(WallAt(sim, x, z), $"wall still at {x},{z}");
        Assert.True(WallAt(sim, 27, Core) && WallAt(sim, 33, Core));
        Assert.Equal(0, Count(sim, BlockType.Prop));
        Assert.Equal(1, sim.Economy.GalleriesBrought);

        // The breach can be walked through.
        int spear = sim.SpawnUnit(1, "spearman", 30, 22);
        sim.Schedule(sim.Tick, new MoveCommand(1, new[] { spear }, 30, 40));
        RunUntil(sim, () => sim.Units.Z[sim.Units.IndexOf(spear)].FloorToInt() >= 38, 40 * Tps, "a spearman walks in through the breach");
    }

    [Fact]
    public void DefendersBreakingIntoTheGallerySpoilIt()
    {
        var sim = Walled();
        var crew = Sappers(sim, 1);
        sim.Schedule(sim.Tick, new UndermineCommand(1, crew, 30, Front));
        sim.Step();
        var g = Assert.Single(sim.Economy.Galleries);
        RunUntil(sim, () => g.PropsIn >= 2, 120 * Tps, "two props in");
        // A defender's sapper digs in from inside the town to the gallery's far end under the wall.
        int digger = sim.SpawnUnit(0, "sapper", 30, 37);
        sim.Schedule(sim.Tick, new TunnelCommand(0, new[] { digger }, 30, g.Deep, Front));
        RunUntil(sim, () => sim.Economy.Galleries.Count == 0, 120 * Tps, "the gallery broken into");
        Assert.Equal(GalleryEnd.Countermined, sim.Economy.GalleryEnded(g.Id));
        sim.Run(3 * Tps);
        Assert.Equal(0, Count(sim, BlockType.Prop));
        Assert.True(WallAt(sim, 30, Front) && WallAt(sim, 30, Core) && WallAt(sim, 30, Back));
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.GalleryEnded && e.Player == 1 && e.Detail == (int)GalleryEnd.Countermined);
    }

    [Fact]
    public void AListeningDefenderHearsTheDigging()
    {
        var sim = Walled();
        // A spearman of the wall's owner stands just inside, over the gallery.
        sim.SpawnUnit(0, "spearman", 30, 33);
        var crew = Sappers(sim, 2);
        sim.Schedule(sim.Tick, new UndermineCommand(1, crew, 30, Front));
        sim.Step();
        var g = Assert.Single(sim.Economy.Galleries);
        RunUntil(sim, () => g.Heard(0), 150 * Tps, "the digging to be heard");
        Assert.True(g.UnderWall);
        Assert.Single(sim.Events.All, e => e.Kind == GameEventKind.GalleryHeard && e.Player == 0);
    }

    [Fact]
    public void WaterInTheGallerySoaksTheProps()
    {
        var sim = Walled();
        var crew = Sappers(sim, 2);
        sim.Schedule(sim.Tick, new UndermineCommand(1, crew, 30, Front));
        sim.Step();
        var g = Assert.Single(sim.Economy.Galleries);
        RunUntil(sim, () => g.PropsIn >= 1, 120 * Tps, "a prop in");
        var s = g.Steps.First(t => t.Under && t.Done);
        sim.World.Set(s.X, s.Low, s.Z, BlockType.Water);
        RunUntil(sim, () => sim.Economy.Galleries.Count == 0, 2 * Tps, "the gallery flooded");
        Assert.Equal(GalleryEnd.Flooded, sim.Economy.GalleryEnded(g.Id));
        Assert.Equal(0, Count(sim, BlockType.Prop));
        sim.Run(2 * Tps);
        Assert.True(WallAt(sim, s.X, s.Z));
    }

    [Fact]
    public void SentAtTheWallsCoreTheyDigInFromItsNearFace()
    {
        // The core stands behind its facing: the gallery still starts at the facing on the sappers' side and runs under all three.
        var sim = Walled();
        var crew = Sappers(sim, 2);
        sim.Schedule(sim.Tick, new UndermineCommand(1, crew, 30, Core));
        sim.Step();
        var g = Assert.Single(sim.Economy.Galleries);
        Assert.Equal((30, Front - EconomySystem.GalleryLead), (g.MouthX, g.MouthZ));
        Assert.Equal(9, g.Props);
        // From the far side, the near face is the back facing.
        var other = Walled();
        var behind = Sappers(other, 2, z: 40);
        other.Schedule(other.Tick, new UndermineCommand(1, behind, 30, Core));
        other.Step();
        Assert.Equal((30, Back + EconomySystem.GalleryLead), (Assert.Single(other.Economy.Galleries).MouthX, other.Economy.Galleries[0].MouthZ));
    }

    [Fact]
    public void OnlySappersUndermineAndOnlyEnemyWalls()
    {
        var sim = Walled();
        int spear = sim.SpawnUnit(1, "spearman", 30, 20);
        sim.Schedule(sim.Tick, new UndermineCommand(1, new[] { spear }, 30, Front));
        var own = Sappers(sim, 1, owner: 0, z: 20);
        sim.Schedule(sim.Tick, new UndermineCommand(0, own, 30, Front));
        sim.Step();
        Assert.Empty(sim.Economy.Galleries);
    }

    [Fact]
    public void SameMineSameHash()
    {
        ulong Run()
        {
            var sim = Walled();
            var crew = Sappers(sim, 3);
            sim.Schedule(1, new UndermineCommand(1, crew, 30, Front));
            sim.Run(90 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }
}
