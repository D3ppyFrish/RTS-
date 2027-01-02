using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// A house breaks in stages while it stands (see <c>CombatSystem.Frames.cs</c>, <see cref="BuildingFrame"/>): a
/// stretch of wall between two corners (a bay) that has lost half of itself folds into the building with the roof it
/// carried; a roof over the room that has lost a third of itself falls in and leaves the shell; no more than half of
/// a building's bays go this way, so there is a shell left to come down when the building falls. What gives way costs
/// the building nothing: it takes as much to bring down, and to repair, as ever.
/// </summary>
public class FrameTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3; // buildings stand on 4
    private const int Size = 64, Sky = 32;
    private const int Lethal = 10000000;

    private static Simulation Flat(ulong seed = 1)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(Size, Sky, Size, Ground), seed);
        sim.TestMode = true;
        return sim;
    }

    private static Building Place(Simulation sim, string def, int x = 24, int z = 24, int owner = 0) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"no room for a {def} at {x}, {z}");

    /// <summary>The building takes a blow of that kind from the middle of column (fromX, fromZ), in test mode, this tick.</summary>
    private static void Hit(Simulation sim, Building b, int damage, HitKind kind, int fromX, int fromZ)
    {
        sim.Schedule(sim.Tick, new SandboxDamageCommand(0, b.X, b.Z, damage, kind, fromX, fromZ));
        sim.Step();
    }

    private static bool Stands(Simulation sim, Building b, int k)
    {
        var t = b.Shape.Blocks[k];
        return sim.World.Get(b.X + t.X, b.Y + t.Y, b.Z + t.Z) == t.Block;
    }

    private static int Standing(Simulation sim, Building b, IEnumerable<int> blocks) => blocks.Count(k => Stands(sim, b, k));

    private static long Tough(Building b, IEnumerable<int> blocks) => blocks.Sum(k => (long)b.Shape.BlockToughness(k));

    /// <summary>The block is taken out of the world as it stands (no blow, nothing flying): it counts against its building next tick.</summary>
    private static void Remove(Simulation sim, Building b, int k)
    {
        var t = b.Shape.Blocks[k];
        sim.World.Set(b.X + t.X, b.Y + t.Y, b.Z + t.Z, BlockType.Air);
    }

    /// <summary>Takes out the bay's columns <paramref name="from"/> to <paramref name="to"/> (places along its side) from the eaves down to the footing.</summary>
    private static List<int> RemoveColumns(Simulation sim, Building b, BuildingBay bay, int from, int to)
    {
        var blocks = b.Shape.Blocks;
        var removed = new List<int>();
        foreach (int k in bay.Walls.Concat(bay.Eaves))
        {
            int along = bay.Side is 0 or 2 ? blocks[k].X : blocks[k].Z;
            if (along < from || along > to) continue;
            Remove(sim, b, k);
            removed.Add(k);
        }
        return removed;
    }

    /// <summary>Steps until nothing is falling, going over or waiting to come down.</summary>
    private static void ComeDown(Simulation sim, int maxTicks = 40 * Tps)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            sim.Step();
            if (sim.Physics.Settled) return;
        }
        throw new Xunit.Sdk.XunitException("it never came to rest");
    }

    private static int Rubble(Simulation sim, int x0 = 0, int z0 = 0, int x1 = Size - 1, int z1 = Size - 1)
    {
        int n = 0;
        for (int y = 0; y < Sky; y++)
        for (int z = Math.Max(0, z0); z <= Math.Min(Size - 1, z1); z++)
        for (int x = Math.Max(0, x0); x <= Math.Min(Size - 1, x1); x++)
            if (BlockInfo.IsRubble(sim.World.Get(x, y, z))) n++;
        return n;
    }

    private static int RubbleOn(Simulation sim, Building b) => Rubble(sim, b.X, b.Z, b.X + b.Shape.SizeX - 1, b.Z + b.Shape.SizeZ - 1);

    private static BuildingBay BayOn(Building b, int side) => b.Shape.Frame!.Bays.First(bay => bay.Side == side);

    // ---- How a house stands up ----

    [Theory]
    [InlineData("town_hall", "0:1-5 1:1-5 2:1-5 3:1-5", 25)]
    [InlineData("storehouse", "0:1-3 1:1-3 2:1-3 3:1-3", 9)]
    [InlineData("large_house", "0:1-4 1:1-4 2:1-4 3:1-4", 16)]
    [InlineData("barracks", "0:1-4 1:1-3 2:1-4 3:1-3", 12)]
    [InlineData("great_hall", "0:1-3 0:4-7 1:1-3 1:4-7 2:1-3 2:4-7 3:1-3 3:4-7", 49)]
    [InlineData("castle_keep", "0:1-4 0:5-9 1:1-4 1:5-9 2:1-4 2:5-9 3:1-4 3:5-9", 81)]
    [InlineData("citadel", "0:3-5 0:6-9 1:3-5 1:6-9 2:3-5 2:6-9 3:3-5 3:6-9", 80)]
    [InlineData("house", "", 4)]
    public void AHouseIsCarriedByTheStretchesOfWallBetweenItsCorners(string id, string bays, int roof)
    {
        var def = Flat().Content.Building(id);
        var frame = def.Frame;
        Assert.NotNull(frame);
        Assert.Equal(bays, string.Join(" ", frame!.Bays.Select(b => $"{b.Side}:{b.From}-{b.To}")));
        Assert.Equal(roof, frame.Roof.Count);
        // A roof of a few blocks is too small to fall in as one.
        Assert.Equal(roof >= BuildingFrame.MinRoof, frame.FallsIn);
    }

    [Fact]
    public void ABayIsItsWallTheEavesOnItAndTheRoofNearestIt()
    {
        var def = Flat().Content.Building("town_hall");
        var blocks = def.Blocks;
        var west = def.Frame!.Bays.Single(b => b.Side == 3);
        // Five columns of wall three high over the footing, the eaves on them, and of the roof over the room the
        // wedge nearer the west wall than any other: three columns in the first row, one in the second.
        Assert.Equal(15, west.Walls.Length);
        Assert.All(west.Walls, k => Assert.True(blocks[k].X == 0 && blocks[k].Z is >= 1 and <= 5 && blocks[k].Y is >= 1 and <= 3));
        Assert.Equal(5, west.Eaves.Length);
        Assert.All(west.Eaves, k => Assert.True(blocks[k].X == 0 && blocks[k].Z is >= 1 and <= 5 && blocks[k].Y == def.WallHeight));
        Assert.Equal(new[] { (1, 2), (1, 3), (1, 4), (2, 3) }, west.Carried.Select(k => (blocks[k].X, blocks[k].Z)).OrderBy(c => c).ToArray());
        Assert.Equal((1, 0), (west.DirX, west.DirZ));
    }

    [Fact]
    public void EveryHousesFrameIsOfItsOwnBlocksEachInOnePlace()
    {
        var content = Flat().Content;
        int framed = 0, withBays = 0;
        foreach (var def in content.Buildings)
        {
            var frame = def.Frame;
            // A field, a wall, a gate, a tower, a totem, a light, a bridge and a mound of earth are no house: nothing of
            // them gives way early.
            bool house = !def.IsRampart && !def.Mound && def.Kind is not (BuildingKind.Farm or BuildingKind.Orchard or BuildingKind.Pen
                or BuildingKind.Totem or BuildingKind.Light or BuildingKind.Bridge);
            Assert.True(house == (frame != null), def.Id);
            if (frame == null) continue;
            framed++;
            if (frame.Bays.Count > 0) withBays++;
            var blocks = def.Blocks;
            int sx = def.SizeX, sz = def.SizeZ;
            var taken = new HashSet<int>();
            for (int i = 0; i < frame.Bays.Count; i++)
            {
                var bay = frame.Bays[i];
                Assert.Equal(i, bay.Index);
                int wide = bay.To - bay.From + 1;
                Assert.InRange(wide, BuildingFrame.MinBay, BuildingFrame.MaxBay);
                Assert.True(def.WallHeight >= BuildingFrame.MinWall, def.Id);
                // Never a corner, never a column of a tower of its own.
                Assert.True(bay.From >= 1 && bay.To <= (bay.Side is 0 or 2 ? sx : sz) - 2, def.Id);
                for (int along = bay.From; along <= bay.To; along++)
                {
                    var (x, z) = bay.Column(def, along);
                    Assert.True(x == 0 || z == 0 || x == sx - 1 || z == sz - 1, def.Id);
                    Assert.Null(def.PartAt(x, z));
                }
                Assert.Equal(wide * (def.WallHeight - 1), bay.Walls.Length);
                Assert.Equal(wide, bay.Eaves.Length);
                foreach (int k in bay.Walls)
                {
                    Assert.True(blocks[k].Y >= 1 && blocks[k].Y < def.WallHeight, def.Id);
                    Assert.Equal(i, frame.BayOf(k));
                }
                foreach (int k in bay.Eaves) Assert.Equal(def.WallHeight, blocks[k].Y);
                foreach (int k in bay.Carried)
                {
                    Assert.True(frame.InRoof(k), def.Id);
                    Assert.Equal(-1, frame.BayOf(k));
                }
                // No block is of two bays.
                foreach (int k in bay.Walls.Concat(bay.Eaves).Concat(bay.Carried)) Assert.True(taken.Add(k), def.Id);
            }
            // The roof over the room: every block from the eaves' level up over a column inside the walls that is no tower's.
            var roof = Enumerable.Range(0, blocks.Count).Where(k => blocks[k].Y >= def.WallHeight && blocks[k].X > 0 && blocks[k].Z > 0
                && blocks[k].X < sx - 1 && blocks[k].Z < sz - 1 && def.PartAt(blocks[k].X, blocks[k].Z) == null).ToArray();
            Assert.Equal(roof, frame.Roof);
            Assert.All(Enumerable.Range(0, blocks.Count), k => Assert.Equal(roof.Contains(k), frame.InRoof(k)));
        }
        Assert.True(framed >= 20, $"{framed} houses");
        Assert.True(withBays >= 12, $"{withBays} houses with bays");
    }

    // ---- A bay gives way ----

    [Fact]
    public void ABayThatHasLostHalfItsWallFoldsInWithTheRoofItCarried()
    {
        var sim = Flat();
        var b = Place(sim, "town_hall");
        var bay = BayOn(b, 3);
        int whole = b.Placed;
        // Two of its five columns gone from the eaves down to the footing, and the top of a third: 7 of its 15 wall blocks.
        var removed = RemoveColumns(sim, b, bay, 1, 2);
        var third = bay.Walls.Concat(bay.Eaves).Where(k => b.Shape.Blocks[k].Z == 3).OrderByDescending(k => b.Shape.Blocks[k].Y).ToArray();
        Remove(sim, b, third[0]);
        Remove(sim, b, third[1]);
        removed.Add(third[0]);
        removed.Add(third[1]);
        for (int t = 0; t < 3 * Tps; t++) sim.Step();
        // Less than half of it: it stands as it is, hurt by what is gone of it.
        Assert.Equal(0, sim.Combat.BaysGivenWay);
        Assert.Equal(0, b.Unpaid);
        Assert.Equal(b.MaxHealth - Tough(b, removed), b.Health);
        Assert.Equal(15 - 7, Standing(sim, b, bay.Walls));
        Assert.Equal(4, Standing(sim, b, bay.Carried));
        Assert.Equal((0, false), (b.Shape.Frame!.Breached(b), b.Shape.Frame.RoofDown(b)));

        // One more block of its wall, and half of it is gone: what is left of it goes in one.
        var left = bay.Walls.Concat(bay.Eaves).Concat(bay.Carried).Where(k => Stands(sim, b, k) && k != third[2]).ToArray();
        Remove(sim, b, third[2]);
        removed.Add(third[2]);
        sim.Step();
        Assert.Equal(1, sim.Combat.BaysGivenWay);
        Assert.Equal(1, sim.Physics.BaysFolded);
        Assert.Equal(0, Standing(sim, b, bay.Walls.Concat(bay.Eaves).Concat(bay.Carried)));
        // The building's panel says so: one wall breached, the roof still up.
        Assert.Equal((1, false), (b.Shape.Frame.Breached(b), b.Shape.Frame.RoofDown(b)));
        // It folds into the building: the wall goes over eastwards, and the roof it carried hangs a moment and drops.
        Assert.NotEmpty(sim.Physics.Toppling);
        Assert.All(sim.Physics.Toppling, t => Assert.Equal((1, 0), (t.DirX, t.DirZ)));
        Assert.Contains(sim.Physics.Falling, s => s.Started > sim.Tick);
        var gave = Assert.Single(sim.Physics.GaveWay);
        Assert.Equal((b.Id, false, 1, 0, left.Length), (gave.Building, gave.Roof, gave.DirX, gave.DirZ, gave.Blocks));
        // The rest of the building stands: the footing under the bay, the corners, the other walls and the rest of the roof.
        Assert.NotNull(sim.Buildings.Get(b.Id));
        Assert.Equal(whole - removed.Count - left.Length, Standing(sim, b, Enumerable.Range(0, whole)));
        // It cost the building nothing: what gave way is owed, and its health is what the blocks taken out left it.
        Assert.Equal((int)Tough(b, left), b.Unpaid);
        Assert.Equal(b.MaxHealth - Tough(b, removed), b.Health);

        // All of it comes down on the building's own ground, every block of it as rubble.
        ComeDown(sim);
        Assert.Empty(sim.Physics.GaveWay);
        Assert.Equal(left.Length, Rubble(sim));
        Assert.Equal(left.Length, RubbleOn(sim, b));
        Assert.Equal(b.MaxHealth - Tough(b, removed), b.Health);
        Assert.Equal(1, sim.Combat.BaysGivenWay);
    }

    [Fact]
    public void TheWallThatStandsLongestGoesLast()
    {
        // A long side is more than one bay: each folds by itself, and the stretch nearer the last blow first.
        var sim = Flat();
        var b = Place(sim, "great_hall");
        var bays = b.Shape.Frame!.Bays.Where(bay => bay.Side == 3).ToArray();
        Assert.Equal(2, bays.Length);
        RemoveColumns(sim, b, bays[0], 1, 2);
        sim.Step();
        Assert.Equal(1, sim.Combat.BaysGivenWay);
        Assert.Equal(0, Standing(sim, b, bays[0].Walls));
        // The bay beside it stands whole.
        Assert.Equal(bays[1].Walls.Length, Standing(sim, b, bays[1].Walls));
        Assert.Equal(bays[1].Carried.Length, Standing(sim, b, bays[1].Carried));
    }

    [Fact]
    public void NoMoreThanHalfOfItsBaysGiveWay()
    {
        var sim = Flat();
        var b = Place(sim, "town_hall");
        // The west wall, then the east: each folds once three of its five columns are gone.
        foreach (int side in new[] { 3, 1 })
        {
            RemoveColumns(sim, b, BayOn(b, side), 1, 3);
            sim.Step();
            ComeDown(sim);
        }
        Assert.Equal(2, sim.Combat.BaysGivenWay);
        // The north wall has lost as much, and stands as it is: two of four is as many as go while the hall stands.
        var north = BayOn(b, 0);
        RemoveColumns(sim, b, north, 1, 3);
        for (int t = 0; t < 2 * Tps; t++) sim.Step();
        Assert.Equal(2, sim.Combat.BaysGivenWay);
        Assert.Equal(6, Standing(sim, b, north.Walls));
        Assert.Equal(2, Standing(sim, b, north.Eaves));
        Assert.NotNull(sim.Buildings.Get(b.Id));
        // So there is a shell left to fall: the south wall whole, what is left of the north one, and the corners.
        Hit(sim, b, Lethal, HitKind.Blow, b.X - 6, b.Z + 3);
        Assert.Null(sim.Buildings.Get(b.Id));
        var wreck = sim.Physics.Wrecks[^1];
        Assert.Equal(CollapseStyle.CavedIn, wreck.Style);
        Assert.True(wreck.Blocks >= 60, $"{wreck.Blocks} blocks stood");
    }

    [Fact]
    public void ABayOfAWallThatIsAllGoneCountsAsGoneToo()
    {
        // Worn away block by block with nothing left to fold, a bay is as gone as one that gave way.
        var sim = Flat();
        var b = Place(sim, "town_hall");
        foreach (int side in new[] { 3, 1 })
        {
            var bay = BayOn(b, side);
            foreach (int k in bay.Walls.Concat(bay.Eaves).Concat(bay.Carried)) Remove(sim, b, k);
        }
        sim.Step();
        Assert.Equal(0, sim.Combat.BaysGivenWay);
        RemoveColumns(sim, b, BayOn(b, 0), 1, 3);
        for (int t = 0; t < Tps; t++) sim.Step();
        Assert.Equal(0, sim.Combat.BaysGivenWay);
        Assert.Equal(6, Standing(sim, b, BayOn(b, 0).Walls));
    }

    // ---- The roof falls in ----

    [Fact]
    public void ARoofThatHasLostAThirdOfItselfFallsIn()
    {
        var sim = Flat();
        var b = Place(sim, "town_hall");
        var frame = b.Shape.Frame!;
        var blocks = b.Shape.Blocks;
        int whole = b.Placed;
        // Eight of the 25 blocks over the room: not yet a third.
        var removed = frame.Roof.Take(8).ToList();
        foreach (int k in removed) Remove(sim, b, k);
        for (int t = 0; t < 3 * Tps; t++) sim.Step();
        Assert.Equal(0, sim.Combat.RoofsGivenWay);
        Assert.Equal(17, Standing(sim, b, frame.Roof));
        Assert.False(frame.RoofDown(b));

        // The ninth: the rest of it falls in.
        Remove(sim, b, frame.Roof[8]);
        removed.Add(frame.Roof[8]);
        sim.Step();
        Assert.Equal(1, sim.Combat.RoofsGivenWay);
        Assert.Equal(1, sim.Physics.RoofsFallenIn);
        Assert.Equal(0, sim.Combat.BaysGivenWay);
        Assert.Equal(0, Standing(sim, b, frame.Roof));
        Assert.Equal((0, true), (frame.Breached(b), frame.RoofDown(b)));
        Assert.NotEmpty(sim.Physics.Falling);
        Assert.Empty(sim.Physics.Toppling);
        var gave = Assert.Single(sim.Physics.GaveWay);
        Assert.Equal((b.Id, true, 16), (gave.Building, gave.Roof, gave.Blocks));
        // The shell stands: every wall, the eaves on them and the chimney.
        Assert.NotNull(sim.Buildings.Get(b.Id));
        Assert.Equal(whole - 25, Standing(sim, b, Enumerable.Range(0, whole)));
        Assert.All(Enumerable.Range(0, whole).Where(k => blocks[k].X is 0 or 6 || blocks[k].Z is 0 or 6), k => Assert.True(Stands(sim, b, k)));
        Assert.Equal((int)Tough(b, frame.Roof.Skip(9)), b.Unpaid);
        Assert.Equal(b.MaxHealth - Tough(b, removed), b.Health);

        // It comes down inside the walls.
        ComeDown(sim);
        Assert.Equal(16, Rubble(sim));
        Assert.Equal(16, RubbleOn(sim, b));
    }

    [Fact]
    public void TheRoofGoesWithTheBaysThatCarriedIt()
    {
        // Two bays take eight blocks of the roof with them; one more out of it, and the rest falls in.
        var sim = Flat();
        var b = Place(sim, "town_hall");
        var frame = b.Shape.Frame!;
        foreach (int side in new[] { 3, 0 })
        {
            RemoveColumns(sim, b, BayOn(b, side), 1, 3);
            sim.Step();
        }
        Assert.Equal(2, sim.Combat.BaysGivenWay);
        Assert.Equal(0, sim.Combat.RoofsGivenWay);
        Assert.Equal(17, Standing(sim, b, frame.Roof));
        Remove(sim, b, frame.Roof.First(k => Stands(sim, b, k)));
        sim.Step();
        Assert.Equal(1, sim.Combat.RoofsGivenWay);
        Assert.Equal(0, Standing(sim, b, frame.Roof));
    }

    [Fact]
    public void ASmallHouseBreaksBlockByBlockAsEver()
    {
        // A house four columns square has no stretch of wall between its corners long enough to fold, and a roof of
        // four blocks over its room: nothing of it gives way before it falls.
        var sim = Flat();
        var b = Place(sim, "house");
        int id = b.Id, dealt = 0;
        while (sim.Buildings.Get(id) != null)
        {
            Assert.True(dealt < 10 * b.MaxHealth);
            Hit(sim, b, 20, HitKind.Blow, b.X - 4, b.Z + 2);
            dealt += 20;
            Assert.Equal(0, b.Unpaid);
        }
        Assert.Equal(0, sim.Combat.BaysGivenWay + sim.Combat.RoofsGivenWay);
        Assert.Equal(0, sim.Physics.BaysFolded + sim.Physics.RoofsFallenIn);
    }

    [Theory]
    [InlineData("stone_tower")]
    [InlineData("watchtower")]
    [InlineData("stone_wall")]
    public void TowersAndWallsDoNotBreakInStages(string def)
    {
        var sim = Flat();
        var b = Place(sim, def);
        Assert.Null(b.Shape.Frame);
        int id = b.Id;
        for (int hits = 0; hits < 400 && sim.Buildings.Get(id) != null; hits++) Hit(sim, b, 50, HitKind.Blow, b.X - 4, b.Z + 1);
        Assert.Equal(0, sim.Combat.BaysGivenWay + sim.Combat.RoofsGivenWay);
    }

    // ---- What it costs ----

    [Theory]
    [InlineData("town_hall", "blow", 40)]
    [InlineData("town_hall", "fire", 40)]
    [InlineData("great_hall", "blow", 60)]
    [InlineData("storehouse", "blow", 30)]
    [InlineData("barracks", "blow", 30)]
    public void AHouseTakesAsMuchToBringDownAsEver(string def, string how, int damage)
    {
        // Blows from the west (fire from its middle), one after another: every one takes its own damage from the
        // building's health and no more, whatever gives way on the way, and it falls when its health is spent.
        var kind = Enum.Parse<HitKind>(how, true);
        var sim = Flat();
        var b = Place(sim, def);
        int id = b.Id, most = b.MaxHealth, dealt = 0;
        int fromX = kind == HitKind.Fire ? b.X + b.Shape.SizeX / 2 : b.X - 4, fromZ = b.Z + b.Shape.SizeZ / 2;
        while (sim.Buildings.Get(id) != null)
        {
            Assert.True(dealt < most);
            Hit(sim, b, damage, kind, fromX, fromZ);
            dealt += damage;
            if (sim.Buildings.Get(id) != null) Assert.Equal(most - dealt, b.Health);
        }
        Assert.InRange(dealt, most, most + damage);
        // And on the way a wall of it folded in and its roof fell in.
        Assert.True(sim.Combat.BaysGivenWay >= 1, "no bay gave way");
        Assert.Equal(1, sim.Combat.RoofsGivenWay);
        // A shell was left to fall: not a heap of footings.
        var wreck = sim.Physics.Wrecks[^1];
        Assert.Equal(kind == HitKind.Fire ? CollapseStyle.Burnt : CollapseStyle.CavedIn, wreck.Style);
        Assert.True(wreck.Blocks * 3 >= b.Shape.Blocks.Count, $"{wreck.Blocks} of {b.Shape.Blocks.Count} blocks stood");
    }

    [Fact]
    public void HalfOfEveryBlowPaysForWhatGaveWay()
    {
        var sim = Flat();
        var b = Place(sim, "town_hall");
        var removed = RemoveColumns(sim, b, BayOn(b, 3), 1, 3);
        sim.Step();
        ComeDown(sim);
        int owed = b.Unpaid, health = b.Health, lost = b.Lost;
        Assert.True(owed > 100, $"{owed} owed");
        // A blow of 60: 30 of it pays off what gave way, and 30 is left to knock blocks out with.
        Hit(sim, b, 60, HitKind.Blow, b.X - 4, b.Z + 3);
        Assert.Equal(owed - 30, b.Unpaid);
        Assert.Equal(health - 60, b.Health);
        Assert.Equal(30, b.Lost - lost + b.Damage);
        // Until it is paid off: then all of a blow goes into the building.
        while (b.Unpaid > 0) Hit(sim, b, 60, HitKind.Blow, b.X - 4, b.Z + 3);
        (health, lost) = (b.Health, b.Lost);
        int pool = b.Damage;
        Hit(sim, b, 60, HitKind.Blow, b.X - 4, b.Z + 3);
        Assert.Equal(0, b.Unpaid);
        Assert.Equal(health - 60, b.Health);
        Assert.Equal(60, b.Lost - lost + b.Damage - pool);
    }

    [Fact]
    public void WhatGaveWayIsPutBackForNothingMore()
    {
        // A hall hacked at from the west until its west wall has folded in: mending it whole costs the share of its
        // price for the damage it took, and the wall that gave way goes back up with it.
        var sim = Flat();
        var store = Place(sim, "storehouse", 4, 4);
        for (int g = 0; g < store.Stock.Length; g++) store.Stock[g] = 5000;
        var b = Place(sim, "town_hall", 30, 30);
        var whole = new Dictionary<(int, int, int), BlockType>();
        foreach (var t in b.Shape.Blocks) whole[(b.X + t.X, b.Y + t.Y, b.Z + t.Z)] = t.Block;
        int dealt = 0;
        while (sim.Combat.BaysGivenWay == 0 || dealt < 800)
        {
            Assert.True(dealt < b.MaxHealth / 2);
            Hit(sim, b, 40, HitKind.Blow, b.X - 4, b.Z + 3);
            dealt += 40;
        }
        ComeDown(sim);
        Assert.Equal(1, sim.Combat.BaysGivenWay);
        Assert.True(b.Unpaid > 0);
        Assert.Equal(b.MaxHealth - dealt, b.Health);
        var before = sim.Economy.Stockpile(0).ToArray();
        var workers = Enumerable.Range(0, 4).Select(i => sim.SpawnUnit(0, "worker", 27, 30 + i)).ToArray();
        sim.Schedule(sim.Tick, new RepairCommand(0, workers, b.Id));
        for (int t = 0; b.Damaged; t++)
        {
            Assert.True(t < 400 * Tps, "the hall was never repaired whole");
            sim.Step();
        }
        Assert.Equal((0, 0, 0), (b.Lost, b.Damage, b.Unpaid));
        Assert.Equal(b.MaxHealth, b.Health);
        Assert.All(whole, kv => Assert.Equal(kv.Value, sim.World.Get(kv.Key.Item1, kv.Key.Item2, kv.Key.Item3)));
        var after = sim.Economy.Stockpile(0);
        foreach (var c in b.Def.Cost)
            Assert.Equal(c.Amount * (long)dealt / (2L * b.MaxHealth), before[(int)c.Good] - after[(int)c.Good]);
    }

    // ---- The shell ----

    [Fact]
    public void AShellWithoutARoofFoldsInWhenItFalls()
    {
        var sim = Flat();
        var b = Place(sim, "town_hall");
        foreach (int k in b.Shape.Frame!.Roof.Take(9)) Remove(sim, b, k);
        sim.Step();
        Assert.Equal(1, sim.Combat.RoofsGivenWay);
        ComeDown(sim);
        Hit(sim, b, Lethal, HitKind.Blow, b.X - 6, b.Z + 3);
        Assert.Null(sim.Buildings.Get(b.Id));
        // Its walls fold in, side after side: it does not sink down where it stands as a heap of earth does.
        var wreck = sim.Physics.Wrecks[^1];
        Assert.Equal(CollapseStyle.CavedIn, wreck.Style);
        int folded = 0;
        for (int t = 0; t < 40 * Tps && !sim.Physics.Settled; t++)
        {
            sim.Step();
            folded = Math.Max(folded, sim.Physics.Toppling.Count);
        }
        Assert.True(sim.Physics.Settled);
        Assert.True(folded >= 2, $"{folded} stretches of wall going over at once");
    }

    [Fact]
    public void AHouseCutFromUnderLosesTheWallOverTheBreach()
    {
        // Rams and sappers take the foot of the wall: what stood on it drops, and once half the bay is down the rest folds.
        var sim = Flat();
        var b = Place(sim, "town_hall");
        int id = b.Id, dealt = 0;
        while (sim.Combat.BaysGivenWay == 0)
        {
            Assert.True(dealt < b.MaxHealth);
            Hit(sim, b, 40, HitKind.Undermine, b.X - 4, b.Z + 3);
            dealt += 40;
            Assert.NotNull(sim.Buildings.Get(id));
        }
        Assert.Equal(0, Standing(sim, b, BayOn(b, 3).Walls));
        Assert.True(b.Unpaid > 0);
    }

    [Fact]
    public void AHallWithAWallFoldedInComesDownFromThatSideWhicheverSideItsLastBlowComesFrom()
    {
        var sim = Flat();
        var b = Place(sim, "town_hall"); // x and z 24..30: its middle is 55 in half blocks, both ways
        int id = b.Id;
        while (sim.Combat.BaysGivenWay == 0)
        {
            Hit(sim, b, 40, HitKind.Blow, b.X + 12, b.Z + 3); // from the east
            Assert.NotNull(sim.Buildings.Get(id));
        }
        ComeDown(sim);
        Assert.Equal(0, Standing(sim, b, BayOn(b, 1).Walls));
        Assert.True(CombatSystem.Broken(b, out int x2, out int z2));
        Assert.True(x2 > 55 + 4, $"most broken at {x2}"); // where the east wall stood
        Assert.InRange(z2, 55 - 3, 55 + 3);

        Hit(sim, b, Lethal, HitKind.Blow, b.X - 6, b.Z + 3); // the last blow, from the west
        Assert.Null(sim.Buildings.Get(id));
        var wreck = sim.Physics.Wrecks[^1];
        Assert.Equal(CollapseStyle.CavedIn, wreck.Style);
        Assert.Equal((x2, z2), (wreck.FromX2, wreck.FromZ2));
        var walls = new List<(int Id, long Started, int DirX, int DirZ)>();
        for (int t = 0; t < 40 * Tps && !sim.Physics.Settled; t++)
        {
            sim.Step();
            foreach (var p in sim.Physics.Toppling)
                if (!walls.Any(w => w.Id == p.Id)) walls.Add((p.Id, p.Started, p.DirX, p.DirZ));
        }
        Assert.True(sim.Physics.Settled);
        // The east wall is down already: nothing is left of it to fold in (its corners go with the walls beside it).
        Assert.DoesNotContain(walls, p => p.DirX < 0);
        // The walls on either side of the breach go first, the north one and then the south one, and the west wall,
        // where the last blow came from, last.
        var north = walls.Where(p => p.DirZ > 0).ToList();
        var south = walls.Where(p => p.DirZ < 0).ToList();
        var west = walls.Where(p => p.DirX > 0).ToList();
        Assert.True(north.Count > 0 && south.Count > 0 && west.Count > 0, $"{north.Count} north, {south.Count} south, {west.Count} west");
        Assert.True(north.Max(p => p.Started) <= south.Min(p => p.Started), "the north wall before the south one");
        Assert.True(south.Max(p => p.Started) < west.Min(p => p.Started), "the west wall last");
    }

    [Fact]
    public void ABuildingThatGrowsOwesNothingForWhatGaveWayInTheOldOne()
    {
        var sim = Flat();
        var hall = Place(sim, "town_hall", 4, 4);
        for (int g = 0; g < hall.Stock.Length; g++) hall.Stock[g] = 500;
        var store = Place(sim, "storehouse", 30, 30);
        int dealt = 0;
        while (sim.Combat.BaysGivenWay == 0)
        {
            Assert.True(dealt < store.MaxHealth);
            Hit(sim, store, 20, HitKind.Blow, 42, 32); // from the east
            dealt += 20;
        }
        ComeDown(sim);
        Assert.True(store.Unpaid > 0);
        Assert.Equal(store.MaxHealth - dealt, store.Health);

        int worker = sim.SpawnUnit(0, "worker", 28, 37);
        sim.Schedule(sim.Tick, new UpgradeCommand(0, new[] { worker }, store.Id));
        for (int t = 0; t < 300 * Tps && store.Def.Id != "warehouse"; t++) sim.Step();
        Assert.Equal("warehouse", store.Def.Id);
        // The warehouse stands whole: nothing of it has given way, and it takes all of its own health to bring down.
        Assert.Equal(0, store.Unpaid);
        Assert.False(store.Damaged);
        Assert.Equal(store.MaxHealth, store.Health);
        Assert.All(store.Shape.Frame!.Bays, bay => Assert.Equal(bay.Walls.Length, Standing(sim, store, bay.Walls)));
        int before = store.Health;
        Hit(sim, store, 30, HitKind.Blow, 44, 33);
        Assert.Equal(before - 30, store.Health);
    }

    // ---- The same every time ----

    [Fact]
    public void BreakingInStagesReplaysTheSame()
    {
        ulong Play()
        {
            var sim = Flat(7);
            var b = Place(sim, "great_hall");
            var other = Place(sim, "town_hall", 44, 24);
            int id = b.Id;
            for (int hits = 0; hits < 90; hits++)
            {
                if (sim.Buildings.Get(id) != null) Hit(sim, b, 60, HitKind.Blow, b.X - 4, b.Z + 4);
                if (sim.Buildings.Get(other.Id) != null) Hit(sim, other, 40, HitKind.Fire, other.X + 3, other.Z + 3);
            }
            Assert.True(sim.Combat.BaysGivenWay >= 2 && sim.Combat.RoofsGivenWay >= 2);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }

    // ---- Fire takes timber and thatch its own way ----

    /// <summary>Fire at the building from the east, a blow a tick, until a part of it gives way.</summary>
    private static void BurnUntilItGives(Simulation sim, Building b, HitKind kind = HitKind.Fire, int most = 600)
    {
        int bays = sim.Combat.BaysGivenWay, roofs = sim.Combat.RoofsGivenWay;
        for (int n = 0; n < most; n++)
        {
            Assert.NotNull(sim.Buildings.Get(b.Id));
            Hit(sim, b, 10, kind, b.MaxX + 6, b.Z + b.Shape.SizeZ / 2);
            if (sim.Combat.BaysGivenWay != bays || sim.Combat.RoofsGivenWay != roofs) return;
        }
        throw new Xunit.Sdk.XunitException("nothing gave way");
    }

    private static int Count(Simulation sim, BlockType block)
    {
        int n = 0;
        for (int y = 0; y < Sky; y++)
        for (int z = 0; z < Size; z++)
        for (int x = 0; x < Size; x++)
            if (sim.World.Get(x, y, z) == block) n++;
        return n;
    }

    /// <summary>Steps until nothing falls any more; returns how many blocks burnt away on the way.</summary>
    private static int BurnOut(Simulation sim)
    {
        int burnt = 0;
        for (int t = 0; t < 40 * Tps; t++)
        {
            sim.Step();
            burnt += sim.Physics.BurntOut.Count;
            if (sim.Physics.Settled) return burnt;
        }
        throw new Xunit.Sdk.XunitException("it never came to rest");
    }

    [Fact]
    public void ATimberWallThatGivesWayInAFireBurnsDownWhereItStands()
    {
        var sim = Flat();
        var b = Place(sim, "large_house");
        var bay = BayOn(b, 1); // the east wall, where the fire is
        BurnUntilItGives(sim, b);
        Assert.Equal((1, 0), (sim.Combat.BaysGivenWay, sim.Combat.RoofsGivenWay));
        Assert.Equal((1, 1), (sim.Physics.BaysFolded, sim.Physics.PartsBurnt));
        var gave = Assert.Single(sim.Physics.GaveWay);
        Assert.True(gave.Burnt);
        Assert.False(gave.Roof);
        Assert.Equal((b.Id, 0, 0, BlockType.Planks), (gave.Building, gave.DirX, gave.DirZ, gave.Block));
        // All of the bay is gone from the world at once, and none of it folds: nothing goes over.
        Assert.Equal(0, Standing(sim, b, bay.Walls.Concat(bay.Eaves).Concat(bay.Carried)));
        Assert.Empty(sim.Physics.Toppling);
        // Every block of it has a turn of its own: those that burn away, and those that fall charred.
        var mine = sim.Physics.Falling.Where(s => s.BurnsAway || s.Charred).ToArray();
        int burning = mine.Where(s => s.BurnsAway).Sum(s => s.Blocks.Count), charred = mine.Count(s => s.Charred);
        Assert.Equal(gave.Blocks, burning + charred);
        Assert.All(mine.Where(s => s.Charred), s => Assert.Single(s.Blocks));
        Assert.True(burning >= charred && charred > 0, $"{burning} burn away, {charred} fall charred");
        // The fire works down it from the top, a level every BurnTicks, each block at a moment of its own after that.
        long gaveAt = sim.Tick - 1;
        int top = mine.Max(s => s.Blocks.Max(c => c.Y));
        Assert.All(mine, s => Assert.All(s.Blocks, c =>
            Assert.InRange(s.Started - gaveAt - (top - c.Y) * PhysicsSystem.BurnTicks, 0, PhysicsSystem.BurnJitter - 1)));
        Assert.True(top - mine.Min(s => s.Blocks.Min(c => c.Y)) >= 3);
        // What falls is thrown into the room (westwards), and stays on the building's own ground.
        Assert.All(mine.Where(s => s.Charred), s => Assert.True(s.VelX <= 0 && s.Penned, $"{s.VelX}"));
        Assert.Contains(mine, s => s.Charred && s.VelX == -PhysicsSystem.CharredPush);
        // It costs the building nothing, as a wall that folds costs nothing.
        Assert.True(b.Unpaid > 0);
        int health = b.Health;

        int coalBefore = Count(sim, BlockType.CoalRubble);
        int burnt = BurnOut(sim);
        Assert.Equal(burning, burnt);
        Assert.Equal(charred, Count(sim, BlockType.CoalRubble) - coalBefore);
        Assert.Equal(health, b.Health);
        // The charcoal lies inside the walls.
        for (int y = 0; y < Sky; y++)
        for (int z = 0; z < Size; z++)
        for (int x = 0; x < Size; x++)
            if (sim.World.Get(x, y, z) == BlockType.CoalRubble)
                Assert.True(x >= b.X && x <= b.MaxX && z >= b.Z && z <= b.MaxZ, $"charcoal at {x}, {y}, {z}");
    }

    [Fact]
    public void AThatchRoofThatGivesWayInAFireBurnsThrough()
    {
        var sim = Flat();
        var b = Place(sim, "large_house");
        var frame = b.Shape.Frame!;
        BurnUntilItGives(sim, b);
        BurnOut(sim);
        Assert.Equal(0, sim.Combat.RoofsGivenWay);
        BurnUntilItGives(sim, b);
        Assert.Equal((1, 1), (sim.Combat.BaysGivenWay, sim.Combat.RoofsGivenWay));
        Assert.Equal((1, 2), (sim.Physics.RoofsFallenIn, sim.Physics.PartsBurnt));
        var gave = sim.Physics.GaveWay.Single(g => g.Roof);
        Assert.True(gave.Burnt);
        Assert.Equal(BlockType.Thatch, gave.Block);
        Assert.Equal(0, Standing(sim, b, frame.Roof));
        // It burns through from where it broke, block after block: no chunks fall in, and not all of it goes at once.
        var mine = sim.Physics.Falling.Where(s => s.BurnsAway || s.Charred).ToArray();
        Assert.Equal(gave.Blocks, mine.Where(s => s.BurnsAway).Sum(s => s.Blocks.Count) + mine.Count(s => s.Charred));
        Assert.True(mine.Select(s => s.Started).Distinct().Count() > 1);
        // What hangs waiting for the fire does not move, and is still there to be seen.
        for (int t = 0; t < PhysicsSystem.BurnJitter; t++)
        {
            Assert.All(sim.Physics.Falling.Where(s => s.Started > sim.Tick), s => Assert.Equal((0, 0, 0), (s.PosX, s.PosY, s.PosZ)));
            sim.Step();
        }
        BurnOut(sim);
        Assert.NotNull(sim.Buildings.Get(b.Id));
    }

    [Fact]
    public void AFireCrossesARoofFromWhereItIsMostBroken()
    {
        var sim = Flat();
        var b = Place(sim, "large_house");
        var frame = b.Shape.Frame!;
        var blocks = b.Shape.Blocks;
        Hit(sim, b, 1, HitKind.Fire, b.X - 4, b.Z + 3); // fire has it: too light a lick to knock anything out
        Assert.Equal(0, b.Lost);
        // The west end of its roof gone: a third of it and a little more.
        var gone = frame.Roof.OrderBy(k => blocks[k].X).ThenBy(k => blocks[k].Z).Take(frame.Roof.Count / 3 + 1).ToArray();
        foreach (int k in gone) Remove(sim, b, k);
        sim.Step();
        Assert.Equal((1, 1), (sim.Combat.RoofsGivenWay, sim.Physics.PartsBurnt));
        long gaveAt = sim.Tick - 1;
        // Where it is most broken: the middle of what is gone of it, in half blocks.
        int n = gone.Length;
        int x2 = b.X * 2 + (gone.Sum(k => blocks[k].X) * 2 + n) / n, z2 = b.Z * 2 + (gone.Sum(k => blocks[k].Z) * 2 + n) / n;
        int Off(SectionBlock c) => Math.Max(Math.Abs(c.X * 2 + 1 - x2), Math.Abs(c.Z * 2 + 1 - z2));
        var mine = sim.Physics.Falling.Where(s => s.BurnsAway || s.Charred).ToArray();
        Assert.Equal(frame.Roof.Count - n, mine.Sum(s => s.Blocks.Count));
        int nearest = mine.Min(s => s.Blocks.Min(Off)), furthest = mine.Max(s => s.Blocks.Max(Off));
        // The fire takes FireRun ticks a column from there, and each block goes at a moment of its own after it comes.
        Assert.All(mine, s => Assert.All(s.Blocks, c =>
            Assert.InRange(s.Started - gaveAt - (Off(c) - nearest) * PhysicsSystem.FireRun / 2, 0, PhysicsSystem.BurnJitter - 1)));
        Assert.True(furthest - nearest >= 4, $"{nearest} to {furthest}"); // two columns and more to cross
        // So the far end of the roof is still up when the near end has gone.
        var far = mine.Where(s => s.Blocks.All(c => Off(c) == furthest)).ToArray();
        Assert.NotEmpty(far);
        Assert.All(far, s => Assert.True(s.Started >= gaveAt + 2 * PhysicsSystem.FireRun));
    }

    [Fact]
    public void TilesAndStoneGiveWayInAFireAsToAnyBlow()
    {
        // A town hall's walls are timber and its roof tile: in a fire the wall burns, and the roof falls in as ever.
        var sim = Flat();
        var hall = Place(sim, "town_hall");
        BurnUntilItGives(sim, hall);
        Assert.Equal((1, 0, 1), (sim.Combat.BaysGivenWay, sim.Combat.RoofsGivenWay, sim.Physics.PartsBurnt));
        Assert.True(sim.Physics.GaveWay.Single().Burnt);
        // The tiles that bay carried are no timber: they fall as they are, straight down, and lie as stone.
        Assert.Contains(sim.Physics.Falling, s => !s.BurnsAway && !s.Charred && s.Blocks.Any(c => c.Block == BlockType.RoofTile));
        BurnOut(sim);
        while (sim.Combat.RoofsGivenWay == 0) BurnUntilItGives(sim, hall);
        BurnOut(sim);
        Assert.Equal(1, sim.Combat.RoofsGivenWay);
        Assert.Equal(1, sim.Physics.RoofsFallenIn);
        Assert.Equal(sim.Combat.BaysGivenWay, sim.Physics.PartsBurnt); // every bay burnt; the roof did not

        // A keep is stone all through: its wall folds in a fire as it does under a ram.
        var other = Flat();
        var keep = Place(other, "castle_keep");
        BurnUntilItGives(other, keep, most: 2000);
        Assert.Equal((1, 0, 0), (other.Combat.BaysGivenWay, other.Combat.RoofsGivenWay, other.Physics.PartsBurnt));
        var gave = Assert.Single(other.Physics.GaveWay);
        Assert.False(gave.Burnt);
        Assert.Equal((-1, 0), (gave.DirX, gave.DirZ));
        Assert.NotEmpty(other.Physics.Toppling);
        Assert.DoesNotContain(other.Physics.Falling, s => s.BurnsAway || s.Charred);
    }

    [Fact]
    public void OnlyFireBurnsAPartAndABuildingAblazeBurnsWhateverBreaksIt()
    {
        // The same house under an axe: its wall folds.
        var sim = Flat();
        var b = Place(sim, "large_house");
        BurnUntilItGives(sim, b, HitKind.Blow);
        Assert.Equal((1, 0), (sim.Combat.BaysGivenWay, sim.Physics.PartsBurnt));
        Assert.False(sim.Physics.GaveWay.Single().Burnt);
        Assert.NotEmpty(sim.Physics.Toppling);
        // And its thatch falls in, in chunks, as tiles would.
        while (sim.Combat.RoofsGivenWay == 0) BurnUntilItGives(sim, b, HitKind.Blow);
        Assert.Equal(0, sim.Physics.PartsBurnt);
        Assert.False(sim.Physics.GaveWay.Single(g => g.Roof).Burnt);
        Assert.DoesNotContain(sim.Physics.Falling, s => s.BurnsAway || s.Charred);
        Assert.Contains(sim.Physics.Falling, s => s.Blocks.Count > 1 && s.Blocks.All(c => c.Block == BlockType.Thatch));

        // Set alight by a raider first, it burns where the axe breaks it.
        var lit = Flat();
        lit.Fog = false;
        var house = Place(lit, "large_house", 24, 24, owner: 1);
        int raider = lit.SpawnUnit(0, "spearman", 20, 27, Ground + 1);
        lit.Schedule(lit.Tick, new AttackBuildingCommand(0, new[] { raider }, house.Id));
        for (int t = 0; house.Ablaze <= 0; t++)
        {
            Assert.True(t < 60 * Tps, "the house was never set alight");
            lit.Step();
        }
        lit.Schedule(lit.Tick, new SandboxUnitsCommand(0, new[] { raider }, SandboxAction.Remove));
        lit.Step();
        Assert.Equal(0, lit.Combat.BaysGivenWay);
        BurnUntilItGives(lit, house, HitKind.Blow);
        Assert.True(house.Ablaze > 0);
        Assert.Equal((1, 1), (lit.Combat.BaysGivenWay, lit.Physics.PartsBurnt));
        Assert.True(lit.Physics.GaveWay.Single(g => !g.Roof).Burnt);
        Assert.Empty(lit.Physics.Toppling);
    }

    [Fact]
    public void AFireLongOutBurnsNothing()
    {
        // Scorched once, then left alone for longer than a fight is remembered: the axe that breaks it later folds it.
        var sim = Flat();
        var b = Place(sim, "large_house");
        Hit(sim, b, 10, HitKind.Fire, b.MaxX + 6, b.Z + 3);
        for (int t = 0; t <= CombatSystem.TakenTicks; t++) sim.Step();
        // The wall taken out from under it, no blow struck: fire was the last thing to hurt it, but long ago.
        RemoveColumns(sim, b, BayOn(b, 1), 1, 4);
        sim.Step();
        Assert.Equal((1, 0), (sim.Combat.BaysGivenWay, sim.Physics.PartsBurnt));

        // The same, the fire only just out: what is left of that side burns.
        var hot = Flat();
        var h = Place(hot, "large_house");
        Hit(hot, h, 10, HitKind.Fire, h.MaxX + 6, h.Z + 3);
        RemoveColumns(hot, h, BayOn(h, 1), 1, 2);
        hot.Step();
        Assert.Equal((1, 1), (hot.Combat.BaysGivenWay, hot.Physics.PartsBurnt));
    }

    // ---- How it goes ----

    [Fact]
    public void ALongWallFoldsFromWhereItBroke()
    {
        // The hall's west wall, five columns between its corners, its upper half gone all along: what is left folds in
        // two stretches, the one by the blow at once and the other a moment after.
        var sim = Flat();
        var b = Place(sim, "town_hall");
        var bay = BayOn(b, 3);
        var blocks = b.Shape.Blocks;
        Hit(sim, b, 1, HitKind.Blow, b.X - 4, b.Z); // a touch at its north end: that is where it breaks
        int top = bay.Walls.Max(k => blocks[k].Y);
        foreach (int k in bay.Walls.Where(k => blocks[k].Y == top)) Remove(sim, b, k);
        var second = bay.Walls.Where(k => blocks[k].Y == top - 1).OrderBy(k => blocks[k].Z).ToArray();
        Remove(sim, b, second[0]);
        Remove(sim, b, second[1]);
        sim.Step();
        Assert.Equal(0, sim.Combat.BaysGivenWay);
        Remove(sim, b, second[2]);
        sim.Step();
        Assert.Equal(1, sim.Combat.BaysGivenWay);
        var panels = sim.Physics.Toppling.OrderBy(t => t.Blocks.Min(c => c.Z)).ToArray();
        Assert.Equal(2, panels.Length);
        Assert.True(panels[0].Blocks.Max(c => c.Z) < panels[1].Blocks.Min(c => c.Z));
        long first = panels[0].Started;
        Assert.Equal(2, panels[1].Started - first);
        // Broken at its south end instead, the south stretch goes first.
        var other = Flat();
        var o = Place(other, "town_hall");
        Hit(other, o, 1, HitKind.Blow, o.X - 4, o.MaxZ);
        foreach (int k in bay.Walls.Where(k => blocks[k].Y == top)) Remove(other, o, k);
        foreach (int k in second.Take(3)) Remove(other, o, k);
        other.Step();
        Assert.Equal(1, other.Combat.BaysGivenWay);
        panels = other.Physics.Toppling.OrderBy(t => t.Blocks.Min(c => c.Z)).ToArray();
        Assert.Equal(2, panels.Length);
        Assert.True(panels[0].Started > panels[1].Started);
    }

    [Fact]
    public void WhatHangsDoesNotMoveBeforeItsTurn()
    {
        // The roof a bay carried hangs a moment after the wall under it has gone: until then it is where it was.
        var sim = Flat();
        var b = Place(sim, "town_hall");
        RemoveColumns(sim, b, BayOn(b, 3), 1, 3);
        sim.Step();
        Assert.Equal(1, sim.Combat.BaysGivenWay);
        var hanging = sim.Physics.Falling.Where(s => s.Started > sim.Tick).ToArray();
        var roof = Assert.Single(hanging);
        Assert.Equal(sim.Tick - 1 + PhysicsSystem.CarriedDelay, roof.Started);
        while (sim.Tick < roof.Started)
        {
            Assert.Equal((0, 0, 0), (roof.PosX, roof.PosY, roof.PosZ));
            Assert.Equal(0, roof.VelY);
            sim.Step();
        }
        // Then it drops, sliding toward the gap (westwards).
        for (int t = 0; t < 4; t++) sim.Step();
        Assert.True(roof.PosY < 0 && roof.PosX < 0, $"{roof.PosX}, {roof.PosY}");
    }

    [Fact]
    public void ARoofFallenInSaysNothingOfWhereTheHouseIsBroken()
    {
        var sim = Flat();
        var b = Place(sim, "town_hall");
        var frame = b.Shape.Frame!;
        var blocks = b.Shape.Blocks;
        foreach (int k in frame.Roof.Take(9)) Remove(sim, b, k);
        sim.Step();
        ComeDown(sim);
        Assert.Equal(1, sim.Combat.RoofsGivenWay);
        // The roof is gone all over: the hall is broken nowhere in particular.
        Assert.False(CombatSystem.Broken(b, out _, out _));
        // The top of its east wall gone too: that is where it is broken, though the roof was many times as much.
        int east = Enumerable.Range(0, b.Placed).Where(k => blocks[k].X == 6 && blocks[k].Z == 3 && Stands(sim, b, k)).OrderByDescending(k => blocks[k].Y).First();
        Remove(sim, b, east);
        sim.Step();
        Assert.True(CombatSystem.Broken(b, out int x2, out int z2));
        Assert.Equal((b.X * 2 + 13, b.Z * 2 + 7), (x2, z2));
        // With some of the roof still up, the roof counts: a hole in it is a place the house is broken.
        var other = Flat();
        var o = Place(other, "town_hall");
        int corner = frame.Roof.OrderBy(k => blocks[k].X + blocks[k].Z).First();
        Remove(other, o, corner);
        other.Step();
        Assert.True(CombatSystem.Broken(o, out x2, out z2));
        Assert.True(x2 < o.X * 2 + 7 && z2 < o.Z * 2 + 7);
    }

    [Fact]
    public void WhatABuildingOwesIsPartOfTheState()
    {
        // Two matches alike, a bay folded in each; then three light blows, none enough to knock a block out: in one
        // half of each goes to what is owed, in the other the blows are too light to pay anything. The damage
        // waiting in the building is the same; what it owes is not.
        ulong Play(int[] blows, out int damage, out int owed)
        {
            var sim = Flat();
            var b = Place(sim, "town_hall");
            RemoveColumns(sim, b, BayOn(b, 3), 1, 3);
            sim.Step();
            ComeDown(sim);
            while (sim.Tick < 200) sim.Step();
            int before = b.Unpaid;
            foreach (int blow in blows) Hit(sim, b, blow, HitKind.Blow, b.X - 4, b.Z + 3);
            (damage, owed) = (b.Damage, before - b.Unpaid);
            return sim.StateHash();
        }
        ulong a = Play(new[] { 2, 2, 1 }, out int damageA, out int paidA);
        ulong c = Play(new[] { 1, 1, 1 }, out int damageC, out int paidC);
        Assert.Equal((3, 2), (damageA, paidA));
        Assert.Equal((3, 0), (damageC, paidC));
        Assert.NotEqual(a, c);
        Assert.Equal(a, Play(new[] { 2, 2, 1 }, out _, out _));
    }

    [Fact]
    public void BurningInStagesReplaysTheSame()
    {
        ulong Play()
        {
            var sim = Flat(7);
            var house = Place(sim, "large_house");
            var hall = Place(sim, "town_hall", 44, 24);
            for (int hits = 0; hits < 140; hits++)
            {
                if (sim.Buildings.Get(house.Id) != null) Hit(sim, house, 10, HitKind.Fire, house.MaxX + 6, house.Z + 3);
                if (sim.Buildings.Get(hall.Id) != null) Hit(sim, hall, 30, HitKind.Fire, hall.X + 3, hall.MaxZ + 6);
            }
            Assert.True(sim.Physics.PartsBurnt >= 3, $"{sim.Physics.PartsBurnt} parts burnt");
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }

    [Fact]
    public void WhatIsOwedAndWhatHangsArePartOfTheState()
    {
        // Two matches alike but for a bay that gave way in one and was knocked out block by block in the other.
        var a = Flat();
        var b = Flat();
        var hallA = Place(a, "town_hall");
        var hallB = Place(b, "town_hall");
        RemoveColumns(a, hallA, BayOn(hallA, 3), 1, 3);
        var bay = BayOn(hallB, 3);
        foreach (int k in bay.Walls.Concat(bay.Eaves).Concat(bay.Carried)) Remove(b, hallB, k);
        a.Step();
        b.Step();
        Assert.Equal(1, a.Combat.BaysGivenWay);
        Assert.Equal(0, b.Combat.BaysGivenWay);
        Assert.NotEqual(a.StateHash(), b.StateHash());
    }
}
