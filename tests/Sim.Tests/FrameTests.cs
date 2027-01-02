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

        // One more block of its wall, and half of it is gone: what is left of it goes in one.
        var left = bay.Walls.Concat(bay.Eaves).Concat(bay.Carried).Where(k => Stands(sim, b, k) && k != third[2]).ToArray();
        Remove(sim, b, third[2]);
        removed.Add(third[2]);
        sim.Step();
        Assert.Equal(1, sim.Combat.BaysGivenWay);
        Assert.Equal(1, sim.Physics.BaysFolded);
        Assert.Equal(0, Standing(sim, b, bay.Walls.Concat(bay.Eaves).Concat(bay.Carried)));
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

        // The ninth: the rest of it falls in.
        Remove(sim, b, frame.Roof[8]);
        removed.Add(frame.Roof[8]);
        sim.Step();
        Assert.Equal(1, sim.Combat.RoofsGivenWay);
        Assert.Equal(1, sim.Physics.RoofsFallenIn);
        Assert.Equal(0, sim.Combat.BaysGivenWay);
        Assert.Equal(0, Standing(sim, b, frame.Roof));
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
