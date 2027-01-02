using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Buildings with towers of their own (<see cref="BuildingDef.Parts"/>): the citadel, with a tower at each corner and
/// a great tower through its roof, and the fortress, with a tower either side of its door. A tower stands in columns
/// of its own. Its top can be shot off while the building stands (see <c>CombatSystem.Parts.cs</c>), and when the
/// building falls its towers go over one after another (see <see cref="PhysicsSystem.BringDown"/>).
/// </summary>
public class BuildingPartsTests
{
    private const int Ground = 3; // buildings stand on 4
    private const int Base = Ground + 1;
    private const int Size = 96, Sky = 48;
    private const int Lethal = 100000;

    private static Simulation Flat(ulong seed = 1)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(Size, Sky, Size, Ground), seed);
        sim.TestMode = true;
        return sim;
    }

    private static Building Place(Simulation sim, string def, int x, int z, int owner = 0) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"no room for a {def} at {x}, {z}");

    /// <summary>The building takes a blow of that kind from the middle of column (fromX, fromZ), in test mode, this tick.</summary>
    private static void Hit(Simulation sim, Building b, int damage, HitKind kind, int fromX, int fromZ)
    {
        sim.Schedule(sim.Tick, new SandboxDamageCommand(0, b.X, b.Z, damage, kind, fromX, fromZ));
        sim.Step();
    }

    /// <summary>The building takes a blow that brings it down; what is left of it is the wreck returned.</summary>
    private static Wreck Fell(Simulation sim, Building b, HitKind kind, int fromX, int fromZ)
    {
        int before = sim.Physics.Wrecks.Count;
        Hit(sim, b, Lethal, kind, fromX, fromZ);
        Assert.Null(sim.Buildings.Get(b.Id));
        Assert.Equal(before + 1, sim.Physics.Wrecks.Count);
        return sim.Physics.Wrecks[^1];
    }

    /// <summary>Steps until nothing is falling, going over or waiting to come down; <paramref name="each"/> runs after every tick.</summary>
    private static int ComeDown(Simulation sim, Action? each = null, int maxTicks = 60 * Simulation.TicksPerSecond)
    {
        for (int t = 1; t <= maxTicks; t++)
        {
            sim.Step();
            each?.Invoke();
            if (sim.Physics.Settled) return t;
        }
        throw new Xunit.Sdk.XunitException("it never came to rest");
    }

    private static int Count(Simulation sim, Func<BlockType, bool> which, int x0 = 0, int z0 = 0, int x1 = Size - 1, int z1 = Size - 1)
    {
        int n = 0;
        for (int y = 0; y < Sky; y++)
        for (int z = Math.Max(0, z0); z <= Math.Min(Size - 1, z1); z++)
        for (int x = Math.Max(0, x0); x <= Math.Min(Size - 1, x1); x++)
            if (which(sim.World.Get(x, y, z))) n++;
        return n;
    }

    private static int Rubble(Simulation sim, int x0 = 0, int z0 = 0, int x1 = Size - 1, int z1 = Size - 1) => Count(sim, BlockInfo.IsRubble, x0, z0, x1, z1);

    /// <summary>Built blocks standing on those columns.</summary>
    private static int Standing(Simulation sim, int x0 = 0, int z0 = 0, int x1 = Size - 1, int z1 = Size - 1) => Count(sim, BlockInfo.IsBuilt, x0, z0, x1, z1);

    /// <summary>Notes the towers going over now that were not seen before (the heavy pieces: not the walls folding in), in the order they began.</summary>
    private static void NoteTowers(Simulation sim, List<TopplingSection> seen)
    {
        foreach (var t in sim.Physics.Toppling)
            if (t.Heavy && !t.Penned && !seen.Contains(t)) seen.Add(t);
    }

    /// <summary>True if the piece comes down clear of those columns.</summary>
    private static bool LandsClearOf(TopplingSection t, int x0, int z0, int x1, int z1) =>
        t.LandX1 < x0 || t.LandX0 > x1 || t.LandZ1 < z0 || t.LandZ0 > z1;

    /// <summary>The part of the building the piece is: the one whose columns its blocks stand in.</summary>
    private static BuildingPart PartOf(TopplingSection t, BuildingDef def, int x, int z)
    {
        var part = def.PartAt(t.Blocks[0].X - x, t.Blocks[0].Z - z);
        Assert.NotNull(part);
        Assert.All(t.Blocks, b => Assert.Same(part, def.PartAt(b.X - x, b.Z - z)));
        return part!;
    }

    // --- The shape --------------------------------------------------------------------------------------------

    [Fact]
    public void TheCitadelHasATowerAtEachCornerAndAGreatTowerThroughItsRoof()
    {
        var d = ContentDb.Default.Building("citadel");
        Assert.Equal((13, 13, 9), (d.SizeX, d.SizeZ, d.WallHeight));
        Assert.Equal(5, d.Parts.Count);
        // A tower on each corner: 3 by 3, solid, 14 levels of wall and a roof of two more, free of the walls from their top.
        var corners = new[] { (0, 0), (10, 0), (0, 10), (10, 10) };
        for (int k = 0; k < 4; k++)
        {
            var p = d.Parts[k];
            Assert.Equal((k, corners[k].Item1, corners[k].Item2, 3, 3, 14, true), (p.Index, p.X, p.Z, p.SizeX, p.SizeZ, p.Height, p.Solid));
            Assert.Equal(16, p.Top);
            Assert.Equal(9, d.FreeFrom(p));
            Assert.True(p.Tall(d));
            Assert.False(p.Inner(d));
            Assert.Equal(3 * 3 * 14 + 8 + 1, d.PartBlocks(k).Length);
            // Stone all the way up, under its own roof.
            for (int y = 0; y < 14; y++)
            for (int z = p.Z; z <= p.MaxZ; z++)
            for (int x = p.X; x <= p.MaxX; x++)
                Assert.Equal(BlockType.StoneBrick, d.Blocks[d.BlockAt(x, y, z)].Block);
            Assert.Equal(BlockType.RoofTile, d.Blocks[d.BlockAt(p.X + 1, 15, p.Z + 1)].Block);
            Assert.Equal(-1, d.BlockAt(p.X, 15, p.Z));
        }
        // The great tower in the middle: 5 by 5, hollow, 20 levels and a roof of three. Four columns in from the
        // edge the building's own roof has risen four levels, so it stands free from 13.
        var great = d.Parts[4];
        Assert.Equal((4, 4, 5, 5, 20, false), (great.X, great.Z, great.SizeX, great.SizeZ, great.Height, great.Solid));
        Assert.Equal(23, great.Top);
        Assert.Equal(13, d.FreeFrom(great));
        Assert.True(great.Tall(d));
        Assert.True(great.Inner(d));
        Assert.Equal(16 * 20 + 9 + 16 + 8 + 1, d.PartBlocks(4).Length);
        Assert.Equal(BlockType.Floor, d.Blocks[d.BlockAt(6, 0, 6)].Block);
        for (int y = 1; y < 20; y++) Assert.Equal(-1, d.BlockAt(6, y, 6)); // a shaft, open to its roof
        Assert.Equal(BlockType.StoneBrick, d.Blocks[d.BlockAt(4, 19, 6)].Block);
        Assert.Equal(BlockType.RoofTile, d.Blocks[d.BlockAt(6, 22, 6)].Block);

        // It stands as high as its great tower; its own walls and roof stop where that takes over.
        Assert.Equal(23, d.Height);
        Assert.Equal(13, d.BodyHeight);
        // In a tower's columns the building has the tower's blocks and none of its own; nowhere two blocks in one place.
        var places = new HashSet<(int, int, int)>();
        int inParts = 0;
        for (int k = 0; k < d.Blocks.Count; k++)
        {
            var t = d.Blocks[k];
            Assert.True(places.Add((t.X, t.Y, t.Z)), $"two blocks at {t.X}, {t.Y}, {t.Z}");
            Assert.Equal(k, d.BlockAt(t.X, t.Y, t.Z));
            if (d.PartAt(t.X, t.Z) is not { } p) continue;
            inParts++;
            Assert.Contains(k, d.PartBlocks(p.Index));
            Assert.True(t.Y < p.Top);
        }
        Assert.Equal(4 * 135 + 354, inParts);
        Assert.Equal(inParts, d.Parts.Sum(p => d.PartBlocks(p.Index).Length));
        // The door is where it always is, in the middle of the front.
        Assert.Equal(BlockType.Door, d.Blocks[d.BlockAt(6, 0, 12)].Block);
        Assert.Equal(BlockType.Door, d.Blocks[d.BlockAt(6, 1, 12)].Block);
        // In build order: bottom up, so the towers rise with the walls and go on after the roof is on.
        for (int k = 1; k < d.Blocks.Count; k++) Assert.True(d.Blocks[k].Y >= d.Blocks[k - 1].Y);
    }

    [Fact]
    public void TheFortressHasATowerEitherSideOfItsDoor()
    {
        var d = ContentDb.Default.Building("fortress");
        Assert.Equal((10, 9, 6), (d.SizeX, d.SizeZ, d.WallHeight));
        Assert.Equal(2, d.Parts.Count);
        Assert.Equal((0, 6, 7, 6), (d.Parts[0].X, d.Parts[0].Z, d.Parts[1].X, d.Parts[1].Z));
        foreach (var p in d.Parts)
        {
            Assert.Equal((3, 3, 11, true), (p.SizeX, p.SizeZ, p.Height, p.Solid));
            Assert.Equal(13, p.Top);
            Assert.Equal(6, d.FreeFrom(p));
            Assert.True(p.Tall(d));
            Assert.False(p.Covers(d.SizeX / 2, d.SizeZ - 1));
        }
        Assert.Equal(13, d.Height);
        Assert.Equal(11, d.BodyHeight);
        Assert.Equal(BlockType.Door, d.Blocks[d.BlockAt(5, 0, 8)].Block);
    }

    private static BuildingDef Hall(params BuildingPart[] parts) => new()
    {
        Id = "hall", Name = "Hall", Kind = BuildingKind.TownHall, SizeX = 9, SizeZ = 9, WallHeight = 5,
        Wall = BlockType.StoneBrick, Roof = BlockType.RoofTile, Parts = parts,
    };

    [Fact]
    public void ATowerMakesItsBuildingTougherByWhatStandsOutsideItsWallsAndRoof()
    {
        var plain = Hall();
        var corner = new BuildingPart { X = 0, Z = 0, SizeX = 3, SizeZ = 3, Height = 10, Wall = BlockType.StoneBrick, Roof = BlockType.RoofTile, Solid = true };
        var towered = Hall(corner);
        Assert.Equal(12, towered.Height);
        Assert.Equal(plain.Height, towered.BodyHeight);
        // Hollow or not, a building is as tough as it would be solid. Of the tower, what is inside the box of the
        // walls (five levels) and under the stepped roof over them (the corner rises a level a column) is there
        // already: level 5 all of it, level 6 four of nine, level 7 one. The rest is more: 31 of stone, and its roof,
        // which solid is nine and one on top. Each block's share of the whole is rounded down, so each of the two is
        // short of its solid self by less than one a block.
        int more = 31 * BlockInfo.Toughness(BlockType.StoneBrick) + 10 * BlockInfo.Toughness(BlockType.RoofTile);
        Assert.InRange(towered.Toughness - plain.Toughness, more - towered.Blocks.Count, more + plain.Blocks.Count);
        // A low part (a porch as high as the walls) adds nothing, and is no tower.
        var porch = new BuildingPart { X = 0, Z = 0, SizeX = 3, SizeZ = 3, Height = 5, Wall = BlockType.StoneBrick, Solid = true };
        var low = Hall(porch);
        Assert.False(porch.Tall(low));
        Assert.InRange(low.Toughness, plain.Toughness - low.Blocks.Count, plain.Toughness + plain.Blocks.Count);
        // What makes a tower: it rises well over the roof round it, and is taller than it is wide.
        Assert.True(corner.Tall(towered));
        var squat = new BuildingPart { X = 0, Z = 0, SizeX = 5, SizeZ = 5, Height = 6, Wall = BlockType.StoneBrick, Roof = BlockType.RoofTile, Solid = true };
        Assert.Equal(9, squat.Top);
        Assert.False(squat.Tall(Hall(squat))); // four levels over the walls, but wider than it is high
        var stub = new BuildingPart { X = 0, Z = 0, SizeX = 3, SizeZ = 3, Height = 8, Wall = BlockType.StoneBrick, Solid = true };
        Assert.False(stub.Tall(Hall(stub))); // three levels over the walls
    }

    [Fact]
    public void AHiveShapedCitadelIsOneMoundWithNoTowers()
    {
        var d = ContentDb.Default.Building("citadel");
        var mound = d.Shaped(BuildingLook.Mound);
        Assert.NotSame(d, mound);
        Assert.Empty(mound.Parts);
        Assert.Null(mound.PartAt(0, 0));
        // As high as the citadel's own walls and roof (a mound an odd number of columns across comes to a point one
        // higher): a heap of earth has no spires.
        Assert.InRange(mound.Height, d.BodyHeight, d.BodyHeight + 1);
        Assert.True(mound.Height < d.Height - 8);
        Assert.Equal(mound.Height, mound.BodyHeight);
        Assert.Equal(d.Toughness, mound.Toughness, d.Toughness / 50.0);
        Assert.Same(d, d.Shaped(BuildingLook.Standard));
        Assert.Equal(5, d.Parts.Count);
    }

    [Theory]
    [InlineData("\"parts\": [\n      { \"at\": [0, 0], \"size\": [3, 3], \"height\": 14, \"solid\": true },", "\"parts\": [\n      { \"at\": [11, 0], \"size\": [3, 3], \"height\": 14, \"solid\": true },",
        "building 'citadel', part 1: reaches past the building's footprint of 13 by 13")]
    [InlineData("{ \"at\": [4, 4], \"size\": [5, 5], \"height\": 20 }", "{ \"at\": [4, 8], \"size\": [5, 5], \"height\": 20 }",
        "building 'citadel', part 5: stands on the door, in the middle of the front")]
    [InlineData("{ \"at\": [4, 4], \"size\": [5, 5], \"height\": 20 }", "{ \"at\": [2, 2], \"size\": [5, 5], \"height\": 20 }",
        "building 'citadel', part 5: shares a column with another part")]
    [InlineData("{ \"at\": [4, 4], \"size\": [5, 5], \"height\": 20 }", "{ \"at\": [4, 4], \"size\": [5, 5], \"height\": 25 }",
        "building 'citadel', part 5: \"height\" is 25; it should be from 1 to 24")]
    [InlineData("{ \"at\": [4, 4], \"size\": [5, 5], \"height\": 20 }", "{ \"at\": [4, 4], \"size\": [5, 5] }",
        "building 'citadel', part 5: needs \"height\"")]
    [InlineData("{ \"at\": [4, 4], \"size\": [5, 5], \"height\": 20 }", "{ \"at\": [4, 4], \"size\": [5, 5], \"height\": 20, \"tall\": true }",
        "building 'citadel', part 5: unknown field \"tall\"")]
    [InlineData("{ \"at\": [4, 4], \"size\": [5, 5], \"height\": 20 }", "{ \"at\": [4, -1], \"size\": [5, 5], \"height\": 20 }",
        "building 'citadel', part 5: \"at\" should be [x, z] with each a whole number from 0 to 14")]
    [InlineData("\"kind\": \"tower\", \"size\": [5, 5], \"wallHeight\": 15, \"wall\": \"rampart\",", "\"kind\": \"tower\", \"size\": [5, 5], \"wallHeight\": 15, \"wall\": \"rampart\", \"parts\": [ { \"at\": [0, 0], \"size\": [1, 1], \"height\": 18 } ],",
        "building 'great_tower': \"parts\" are for a building with walls and a roof")]
    [InlineData("\"kind\": \"tower\", \"size\": [5, 5], \"wallHeight\": 15, \"wall\": \"rampart\",", "\"kind\": \"tower\", \"size\": [5, 5], \"wallHeight\": 17, \"wall\": \"rampart\",",
        "building 'great_tower': \"wallHeight\" is 17; it should be from 1 to 16")]
    public void TheLoaderChecksABuildingsParts(string old, string replacement, string message)
    {
        var files = ContentTests.Files();
        ContentTests.Edit(files, "buildings.json", old, replacement);
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.StartsWith("buildings.json: " + message));
    }

    [Fact]
    public void TheTopTiersAreUpgradesOfTheOnesBefore()
    {
        var db = ContentDb.Default;
        foreach (var (from, to) in new[] { ("castle_keep", "citadel"), ("great_barracks", "fortress"), ("stone_tower", "great_tower") })
        {
            var a = db.Building(from);
            var b = db.Building(to);
            Assert.Same(b, a.Upgrade);
            Assert.Same(a, b.UpgradeOf);
            Assert.Null(b.Upgrade);
            Assert.Equal(a.Kind, b.Kind);
            Assert.Equal(a.Trains, b.Trains);
            Assert.True(b.Toughness > a.Toughness);
            Assert.True(b.Height > a.Height);
            Assert.Contains(b.Requires, t => t.Id == "masonry");
        }
        // A town hall and a barracks grow from their middle, two columns a tier as before; a tower stays on its ground.
        Assert.Equal((13, 13), (db.Building("citadel").SizeX, db.Building("citadel").SizeZ));
        Assert.Equal((10, 9), (db.Building("fortress").SizeX, db.Building("fortress").SizeZ));
        Assert.Equal((5, 5, 15), (db.Building("great_tower").SizeX, db.Building("great_tower").SizeZ, db.Building("great_tower").Height));
        // Cut stone is kept to 150 at the mason's yard: nothing may cost more of it than that.
        Assert.All(db.Buildings, b => Assert.True(b.Cost.Where(c => c.Good == Good.CutStone).Sum(c => c.Amount) <= 150, b.Id));
        Assert.Equal(new[] { 25, 40, 60, 90 }, new[] { "town_hall", "great_hall", "castle_keep", "citadel" }.Select(id => db.Building(id).Housing));
    }

    // --- Coming down in stages ----------------------------------------------------------------------------------

    [Fact]
    public void ACitadelBroughtDownLosesItsTowersOneByOneThenItsWallsAndItsGreatTowerLast()
    {
        var sim = Flat();
        var b = Place(sim, "citadel", 40, 40); // x and z 40..52
        var def = b.Def;
        int blocks = Standing(sim);
        Assert.Equal(def.Blocks.Count, blocks);
        var w = Fell(sim, b, HitKind.Blow, 30, 46); // from the west, level with its middle
        Assert.Equal(CollapseStyle.CavedIn, w.Style);
        Assert.Equal(5, w.Towers);
        Assert.Equal(blocks, w.Blocks);
        Assert.Equal(blocks, Standing(sim)); // all of it stands yet

        var towers = new List<TopplingSection>();
        var smashed = new List<Smash>();
        long roofWent = -1;
        int foldingThen = -1, greatTurn = -1;
        // A block of its own roof over the room inside, on the side the blow came from: among the first of it to fall in.
        int roofY = Base + 11;
        Assert.Equal(BlockType.RoofTile, sim.World.Get(42, roofY, 46));
        Assert.Equal(BlockType.Air, sim.World.Get(42, roofY - 1, 46));
        int ticks = ComeDown(sim, () =>
        {
            NoteTowers(sim, towers);
            smashed.AddRange(sim.Physics.Smashes.Where(s => s.Heavy));
            if (roofWent < 0 && sim.World.Get(42, roofY, 46) != BlockType.RoofTile) roofWent = sim.Tick;
            // As the great tower begins to go: the stretches of wall still folding in. And how far over it gets.
            if (towers.Count == 5 && foldingThen < 0) foldingThen = sim.Physics.Toppling.Count(t => !t.Heavy);
            if (towers.Count == 5 && sim.Physics.Toppling.Contains(towers[4])) greatTurn = towers[4].Turn;
        });
        Assert.Equal(5, towers.Count);
        Assert.Equal(5, sim.Physics.TowersFallen);
        Assert.Equal(0, sim.Physics.TopsFallen);
        Assert.All(towers, t => Assert.Equal(w.Id, t.Wreck));
        Assert.All(towers, t => Assert.Equal(w.Source, t.From));

        // The four on the corners first, ten ticks apart, the nearest to the blow first (of two as near, the first in
        // the data): north-west, south-west, north-east, south-east.
        var order = towers.Select(t => PartOf(t, def, 40, 40).Index).ToArray();
        Assert.Equal(new[] { 0, 2, 1, 3, 4 }, order);
        for (int k = 1; k < 4; k++) Assert.Equal(towers[0].Started + k * PhysicsSystem.TowerGap, towers[k].Started);
        // Each goes outwards, clear of the building's own ground: those on the side of the blow along the wall, with
        // the building at their backs, and those on the far side away from the blow.
        Assert.Equal(new[] { (0, -1), (0, 1), (1, 0), (1, 0) }, towers.Take(4).Select(t => (t.DirX, t.DirZ)));
        for (int k = 0; k < 4; k++)
        {
            var t = towers[k];
            Assert.True(LandsClearOf(t, 40, 40, 52, 52), $"tower {order[k]} comes down on the citadel");
            // From a quarter of the way up, as one piece: ten levels of nine and its roof.
            Assert.Equal(9 * 10 + 9, t.Blocks.Count);
            Assert.Equal(Base + 4, t.Level);
            Assert.Equal(PhysicsSystem.TowerTicks + PhysicsSystem.TicksPerLevel * 12, t.Ticks);
        }
        // Its own roof starts to fall in a little after the first tower starts to lean, while towers are still going.
        Assert.InRange(roofWent, towers[0].Started + PhysicsSystem.BodyDelay, towers[3].Started + PhysicsSystem.TowerGap);
        // The great tower goes last. It stands on alone over the ruin until the last of the walls is down, and then
        // goes over whole, away from the blow, across what has fallen: nothing is left standing in its way, so it
        // is well over before it breaks.
        var great = towers[4];
        Assert.True(great.Started > towers[3].Started + PhysicsSystem.TowerGap);
        Assert.True(great.Started > roofWent);
        Assert.Equal(0, foldingThen);
        Assert.True(greatTurn >= PhysicsSystem.FullTurn * 3 / 4, $"the great tower broke up only {greatTurn} of {PhysicsSystem.FullTurn} over");
        Assert.Equal((1, 0), (great.DirX, great.DirZ));
        Assert.Equal(16 * 15 + 25, great.Blocks.Count); // from level 5 up
        Assert.Equal(Base + 5, great.Level);
        Assert.True(great.LandX1 > 52); // it reaches past the citadel's own ground
        // Every one of them came down hard.
        Assert.Equal(5, smashed.Count);
        Assert.Equal(towers.Select(t => t.Id).OrderBy(id => id), smashed.Select(s => s.Piece).OrderBy(id => id));

        // All of it lies as rubble, a block for a block, and nothing of it stands. It took its time.
        Assert.Equal(0, Standing(sim));
        Assert.Equal(blocks, Rubble(sim));
        Assert.True(Rubble(sim, 40, 40, 52, 52) * 2 > blocks); // most of it on its own ground
        Assert.Equal(0, Rubble(sim, 0, 0, 29, Size - 1)); // none of it back toward the blow
        Assert.InRange(ticks, 5 * Simulation.TicksPerSecond, 12 * Simulation.TicksPerSecond);
        Assert.Equal(1, sim.Physics.Collapses[(int)CollapseStyle.CavedIn]);
    }

    [Fact]
    public void ACitadelBlownApartGoesFirstItselfAndItsTowersAfterItTheWayTheBlastWent()
    {
        var sim = Flat();
        var b = Place(sim, "citadel", 40, 40);
        int blocks = Standing(sim);
        var w = Fell(sim, b, HitKind.Blast, 30, 46);
        Assert.Equal(CollapseStyle.Blown, w.Style);
        Assert.Equal(5, w.Towers);
        var towers = new List<TopplingSection>();
        long bodyWent = -1;
        int wallY = Base + 4;
        ComeDown(sim, () =>
        {
            NoteTowers(sim, towers);
            // A block of the far wall: among the last of the building itself to be thrown.
            if (bodyWent < 0 && sim.World.Get(52, wallY, 46) != BlockType.StoneBrick) bodyWent = sim.Tick;
        });
        Assert.Equal(5, towers.Count);
        // Nothing stands in their way now: all go the way the blast went, in quick succession, the great tower last.
        Assert.All(towers, t => Assert.Equal((1, 0), (t.DirX, t.DirZ)));
        Assert.True(towers[0].Started >= bodyWent, $"a tower went at {towers[0].Started}, before the walls were gone at {bodyWent}");
        for (int k = 1; k < 5; k++) Assert.Equal(towers[0].Started + k * PhysicsSystem.TowerRush, towers[k].Started);
        Assert.Equal(4, PartOf(towers[4], b.Def, 40, 40).Index);
        Assert.Equal(0, Standing(sim));
        Assert.Equal(blocks, Rubble(sim));
        Assert.Equal(0, Rubble(sim, 0, 0, 29, Size - 1));
    }

    [Theory]
    [InlineData(HitKind.Blow, 46, 60)] // from the south
    [InlineData(HitKind.Blow, 62, 46)] // from the east
    [InlineData(HitKind.Blow, 33, 33)] // from the north-west, off a corner
    [InlineData(HitKind.Crush, 30, 46)]
    [InlineData(HitKind.Undermine, 46, 30)]
    [InlineData(HitKind.Fire, 30, 46)] // stone does not burn: it comes down like any other
    public void HoweverItIsBroughtDownItsCornerTowersGoOutwardsAndAllOfItEndsAsRubble(HitKind kind, int fromX, int fromZ)
    {
        var sim = Flat();
        var b = Place(sim, "citadel", 40, 40);
        int blocks = Standing(sim);
        var w = Fell(sim, b, kind, fromX, fromZ);
        Assert.NotEqual(CollapseStyle.Burnt, w.Style);
        Assert.NotEqual(CollapseStyle.Toppled, w.Style);
        Assert.Equal(5, w.Towers);
        var towers = new List<TopplingSection>();
        ComeDown(sim, () => NoteTowers(sim, towers));
        Assert.Equal(5, towers.Count);
        Assert.Equal(5, sim.Physics.TowersFallen);
        // The corner towers go before the great tower, each clear of the citadel's own ground.
        for (int k = 0; k < 4; k++)
        {
            Assert.False(PartOf(towers[k], b.Def, 40, 40).Inner(b.Def));
            Assert.True(LandsClearOf(towers[k], 40, 40, 52, 52), $"tower {k} comes down on the citadel");
        }
        Assert.True(PartOf(towers[4], b.Def, 40, 40).Inner(b.Def));
        Assert.True(towers[4].Started > towers[3].Started);
        Assert.Equal(0, Standing(sim));
        Assert.Equal(blocks, Rubble(sim));
    }

    [Fact]
    public void AFortressLosesTheTowersBesideItsDoorAndThenItsWalls()
    {
        var sim = Flat();
        var b = Place(sim, "fortress", 40, 40); // x 40..49, z 40..48, its door in the south face
        int blocks = Standing(sim);
        var w = Fell(sim, b, HitKind.Blow, 44, 58); // from the front, a little nearer its west tower
        Assert.Equal(CollapseStyle.CavedIn, w.Style);
        Assert.Equal(2, w.Towers);
        var towers = new List<TopplingSection>();
        ComeDown(sim, () => NoteTowers(sim, towers));
        Assert.Equal(2, towers.Count);
        // With the hall at their backs they go over sideways, each to its own side.
        Assert.Equal(new[] { (-1, 0), (1, 0) }, towers.Select(t => (t.DirX, t.DirZ)));
        Assert.Equal(towers[0].Started + PhysicsSystem.TowerGap, towers[1].Started);
        Assert.All(towers, t => Assert.True(LandsClearOf(t, 40, 40, 49, 48)));
        Assert.Equal(0, Standing(sim));
        Assert.Equal(blocks, Rubble(sim));
    }

    [Fact]
    public void AGreatTowerGoesOverWholeAndReachesAsFarAsItIsHigh()
    {
        var sim = Flat();
        var tower = Place(sim, "great_tower", 40, 40); // x and z 40..44, fifteen levels
        Assert.Equal(15, tower.Def.Height);
        Assert.Empty(tower.Def.Parts);
        var w = Fell(sim, tower, HitKind.Blow, 30, 42);
        Assert.Equal(CollapseStyle.Toppled, w.Style);
        Assert.Equal(0, w.Towers); // one piece, not a building with towers of its own
        sim.Step();
        var t = Assert.Single(sim.Physics.Toppling);
        Assert.True(t.Heavy);
        Assert.Equal((1, 0), (t.DirX, t.DirZ));
        int levels = 15 - 15 / 4;
        Assert.Equal(25 * levels, t.Blocks.Count);
        Assert.Equal((45, 45 + levels - 1), (t.LandX0, t.LandX1));
        ComeDown(sim);
        Assert.Equal(0, Standing(sim));
        Assert.Equal(25 * 15, Rubble(sim));
        // Its top came down a dozen columns from where it stood.
        Assert.True(Rubble(sim, 45 + levels - 3, 0, Size - 1, Size - 1) > 0);
    }

    [Fact]
    public void ArchersPostedOnAStoneTowerComeUpWithItWhenItIsRaisedIntoAGreatTower()
    {
        var sim = Flat();
        sim.Schedule(0, new SandboxTechCommand(0, 0, "masonry"));
        var store = Place(sim, "storehouse", 10, 10);
        store.Stock[(int)Good.CutStone] = 100;
        store.Stock[(int)Good.Wood] = 40;
        store.Stock[(int)Good.Iron] = 15;
        var tower = Place(sim, "stone_tower", 40, 40);
        var archers = Enumerable.Range(0, 4).Select(k => sim.SpawnUnit(0, "archer", 38 + 2 * k, 47)).ToArray();
        int worker = sim.SpawnUnit(0, "worker", 42, 47);
        int At(int id) => sim.Units.IndexOf(id);
        void Until(Func<bool> done, int seconds, string what)
        {
            for (int t = 0; t < seconds * Simulation.TicksPerSecond && !done(); t++) sim.Step();
            Assert.True(done(), what);
        }
        sim.Schedule(0, new PostCommand(0, archers, tower.Id));
        Until(() => archers.All(id => sim.Economy.WallUnder(At(id)) == tower), 40, "the archers to climb the stone tower");
        Assert.All(archers, id => Assert.Equal(tower.Y + 9, sim.Units.Y[At(id)]));

        // It is raised where it stands, for the great tower's cost, by a worker, and stands as it is meanwhile.
        Assert.Equal(PlaceResult.Ok, sim.Economy.CanUpgrade(tower));
        sim.Schedule(sim.Tick, new UpgradeCommand(0, new[] { worker }, tower.Id));
        sim.Step();
        Assert.Equal("great_tower", tower.Upgrade?.Id);
        Assert.Equal((10, 10, 5), (store.Stock[(int)Good.CutStone], store.Stock[(int)Good.Wood], store.Stock[(int)Good.Iron]));
        Assert.Equal(BlockType.Air, sim.World.Get(42, tower.Y + 9, 42));
        Until(() => tower.Def.Id == "great_tower", 200, "the worker to raise it");
        Assert.Equal((40, 40, 15), (tower.X, tower.Z, tower.Shape.Height));
        for (int x = 40; x <= 44; x++)
        for (int z = 40; z <= 44; z++)
        for (int y = 0; y < 15; y++)
            Assert.Equal(BlockType.Rampart, sim.World.Get(x, tower.Y + y, z));
        // Those on its deck are on the new one, six levels higher, still posted, not shut inside it.
        sim.Run(2);
        Assert.All(archers, id =>
        {
            Assert.Same(tower, sim.Economy.WallUnder(At(id)));
            Assert.Equal(tower.Y + 15, sim.Units.Y[At(id)]);
        });
        Assert.Null(tower.Def.Upgrade);
        Assert.Equal(PlaceResult.Blocked, sim.Economy.CanUpgrade(tower));
    }

    // --- A tower shot off while the building stands -------------------------------------------------------------

    /// <summary>The blocks of a part of the building's shape that are its top: from where it stands free of the walls and roof.</summary>
    private static int[] TopOf(BuildingDef d, BuildingPart p) => d.PartBlocks(p.Index).Where(k => d.Blocks[k].Y >= d.FreeFrom(p)).ToArray();

    /// <summary>Blows from that column knock blocks out of the building until a tower's top goes over; never a third of that tower's top gone before.</summary>
    private static int ShootOff(Simulation sim, Building b, BuildingPart p, int fromX, int fromZ)
    {
        var d = b.Shape;
        var top = TopOf(d, p);
        long all = top.Sum(k => (long)d.BlockToughness(k));
        int was = sim.Combat.TopsShotOff, hits = 0;
        while (sim.Combat.TopsShotOff == was)
        {
            Assert.True(++hits <= 400, "the tower's top never went over");
            long lost = top.Where(b.IsGone).Sum(k => (long)d.BlockToughness(k));
            Assert.True(lost * CombatSystem.TopLostShare < all, "a third of its top was gone and it stood");
            Hit(sim, b, 200, HitKind.Blow, fromX, fromZ);
            Assert.NotNull(sim.Buildings.Get(b.Id));
        }
        return hits;
    }

    [Fact]
    public void ATowersTopGoesOverOnceAThirdOfItIsGoneAndTheBuildingStandsOn()
    {
        var sim = Flat();
        var b = Place(sim, "citadel", 40, 40);
        var d = b.Def;
        var nw = d.Parts[0];
        var top = TopOf(d, nw);
        Assert.Equal(9 * 5 + 9, top.Length); // five levels of nine over the walls, and its roof
        int before = Standing(sim);

        // Blows at the foot of the north-west tower, from the west: they take its nearest columns, top first.
        int hits = ShootOff(sim, b, nw, 37, 41);
        Assert.True(hits > 5, $"it went after {hits} blows");
        Assert.Equal(1, sim.Combat.TopsShotOff);
        Assert.Equal(1, sim.Physics.TopsFallen);
        Assert.Equal(0, sim.Physics.TowersFallen);
        Assert.Empty(sim.Physics.Wrecks);
        Assert.Same(b, sim.Buildings.Get(b.Id));

        // The rest of the top is going over as one heavy piece, as a tower does: of no wreck, a piece of the building.
        var t = Assert.Single(sim.Physics.Toppling);
        Assert.Equal(0, t.Wreck);
        Assert.True(t.Heavy);
        Assert.False(t.Penned);
        Assert.Equal(Base + 9, t.Level);
        Assert.Equal(Base, t.LandY);
        Assert.NotNull(t.From);
        Assert.Same(nw, PartOf(t, d, 40, 40));
        // East is the citadel's own roof and south its west wall: it goes north, off the corner, clear of the building.
        Assert.Equal((0, -1), (t.DirX, t.DirZ));
        Assert.True(LandsClearOf(t, 40, 40, 52, 52));
        // A third of the top had been knocked out, to the block: the piece is what was left of it.
        long all = top.Sum(k => (long)d.BlockToughness(k)), left = t.Blocks.Sum(c => (long)d.BlockToughness(d.BlockAt(c.X - 40, c.Y - Base, c.Z - 40)));
        Assert.True((all - left) * CombatSystem.TopLostShare >= all);
        Assert.True((all - left - d.BlockToughness(top[0])) * CombatSystem.TopLostShare < all);
        // All of the top is gone from the building and counts against it; the tower is a stump level with the walls.
        Assert.All(top, k => Assert.True(b.IsGone(k)));
        for (int y = Base + 9; y < Sky; y++)
        for (int z = 40; z <= 42; z++)
        for (int x = 40; x <= 42; x++)
            Assert.Equal(BlockType.Air, sim.World.Get(x, y, z));
        Assert.Equal(Enumerable.Range(0, d.Blocks.Count).Where(b.IsGone).Sum(k => d.BlockToughness(k)), b.Lost);
        Assert.True(b.Lost * 8 < b.Built, "one tower's top is not an eighth of a citadel");

        // It comes down north of the citadel and lies there as rubble; the citadel stands, less what it has lost.
        int pieces = t.Blocks.Count;
        ComeDown(sim);
        Assert.True(Rubble(sim, 0, 0, Size - 1, 39) * 10 >= pieces * 9, $"{Rubble(sim, 0, 0, Size - 1, 39)} of {pieces} north of it");
        Assert.Same(b, sim.Buildings.Get(b.Id));
        Assert.Equal(before - Enumerable.Range(0, d.Blocks.Count).Count(b.IsGone), Standing(sim));
        Assert.Equal(1, sim.Combat.TopsShotOff);

        // When the citadel falls after that, the stump comes down with the walls: four towers go over, not five.
        var w = Fell(sim, b, HitKind.Blow, 30, 46);
        Assert.Equal(4, w.Towers);
        var towers = new List<TopplingSection>();
        ComeDown(sim, () => NoteTowers(sim, towers));
        Assert.Equal(new[] { 2, 1, 3, 4 }, towers.Select(c => PartOf(c, d, 40, 40).Index));
        Assert.Equal(0, Standing(sim));
    }

    [Fact]
    public void ATopThatLosesItsBlocksToNoBlowGoesOverOutwards()
    {
        var sim = Flat();
        var b = Place(sim, "citadel", 40, 40);
        var d = b.Def;
        var se = d.Parts[3]; // x and z 50..52
        // The ground does not open under a tower's top; but whatever takes a third of it, the rest goes. Three of its
        // nine columns, from the walls' top up:
        for (int y = Base + 9; y < Base + 16; y++)
        for (int z = 50; z <= 52; z++)
            if (sim.World.Get(52, y, z) != BlockType.Air) sim.World.Set(52, y, z, BlockType.Air);
        sim.Step();
        Assert.Equal(1, sim.Combat.TopsShotOff);
        var t = Assert.Single(sim.Physics.Toppling);
        Assert.Same(se, PartOf(t, d, 40, 40));
        Assert.Equal(6 * 6, t.Blocks.Count);
        // As from the citadel's own middle: east or south, off the corner.
        Assert.Contains((t.DirX, t.DirZ), new[] { (1, 0), (0, 1) });
        Assert.True(LandsClearOf(t, 40, 40, 52, 52));
        Assert.Same(b, sim.Buildings.Get(b.Id));
    }

    [Fact]
    public void WhatLiesLooseOnATowersTopGoesOverWithIt()
    {
        var sim = Flat();
        var b = Place(sim, "citadel", 40, 40);
        var d = b.Def;
        var se = d.Parts[3]; // x and z 50..52
        // The top of its north-west column (its roof is lower at the corners than in the middle).
        int roof = Enumerable.Range(0, Sky).Last(y => BlockInfo.IsBuilt(sim.World.Get(50, y, 50)));
        Assert.True(roof >= Base + 9 && TopOf(d, se).Any(k => d.Blocks[k] is var c && (c.X, Base + c.Y, c.Z) == (10, roof, 10)));
        // Rubble on it, at the corner that rises whichever way it goes (east or south, off the citadel's corner).
        sim.World.Set(50, roof + 1, 50, BlockType.StoneRubble);
        sim.World.Set(50, roof + 2, 50, BlockType.StoneRubble);
        for (int y = Base + 9; y <= roof; y++)
        for (int z = 50; z <= 52; z++)
            if (sim.World.Get(52, y, z) != BlockType.Air) sim.World.Set(52, y, z, BlockType.Air);
        sim.Step();
        Assert.Equal(1, sim.Combat.TopsShotOff);
        var t = Assert.Single(sim.Physics.Toppling);
        // The rubble goes with it, and it goes all the way over.
        Assert.Equal(6 * 6 + 2, t.Blocks.Count);
        Assert.Equal(2, t.Blocks.Count(c => c.Block == BlockType.StoneRubble && c.X == 50 && c.Z == 50));
        Assert.Equal(BlockType.Air, sim.World.Get(50, roof + 1, 50));
        Assert.Equal(BlockType.Air, sim.World.Get(50, roof + 2, 50));
        var smashes = new List<Smash>();
        ComeDown(sim, () => smashes.AddRange(sim.Physics.Smashes));
        var smash = Assert.Single(smashes);
        Assert.Equal((t.Id, PhysicsSystem.FullTurn, 6 * 6 + 2), (smash.Piece, smash.Turn, smash.Blocks));
        Assert.Same(b, sim.Buildings.Get(b.Id));
    }

    [Fact]
    public void WhatATowersTopComesDownOnIsCrushedAndWrecked()
    {
        var sim = Flat();
        var b = Place(sim, "citadel", 40, 40);
        // A house north of the north-west tower, where its top will come down, and a soldier of another side beside it.
        var house = Place(sim, "house", 39, 31, owner: 1); // x 39..42, z 31..34
        int far = sim.SpawnUnit(1, "spearman", 60, 60);
        int houseBlocks = Standing(sim, 39, 31, 42, 34);
        ShootOff(sim, b, b.Def.Parts[0], 37, 41);
        var t = Assert.Single(sim.Physics.Toppling);
        Assert.Equal((0, -1), (t.DirX, t.DirZ));
        ComeDown(sim);
        // The house took the weight of it: wrecked, or at the least broken.
        Assert.True(sim.Buildings.Get(house.Id) == null || house.Lost > 0, "the house was not touched");
        Assert.True(Standing(sim, 39, 31, 42, 34) < houseBlocks);
        Assert.True(sim.Units.IndexOf(far) >= 0);
        Assert.Same(b, sim.Buildings.Get(b.Id));
    }

    [Fact]
    public void TheSameBlowsShootOffATowerAndBringACitadelDownTheSameWayEveryTime()
    {
        // The top of its north-west tower (or of its north-east one) is shot off, then a blow brings it down.
        List<ulong> Run(int fromX, HitKind kind = HitKind.Blow, int tower = 0)
        {
            var sim = Flat(seed: 7);
            var b = Place(sim, "citadel", 40, 40);
            Place(sim, "house", 39, 31, owner: 1);
            for (int k = 0; k < 4; k++) sim.SpawnUnit(1, "spearman", 56 + k, 46);
            var hashes = new List<ulong>();
            ShootOff(sim, b, b.Def.Parts[tower], tower == 0 ? 37 : 55, 41);
            for (int k = 0; k < 30; k++) sim.Step();
            Hit(sim, b, Lethal, kind, fromX, 46);
            hashes.Add(sim.StateHash());
            ComeDown(sim, () => hashes.Add(sim.StateHash()));
            return hashes;
        }
        var first = Run(30);
        Assert.Equal(first, Run(30));
        // It gives way where it is most broken, at the tower whose top is gone, whichever side its last blow comes
        // from (CombatSystem.Broken.cs) ...
        Assert.Equal(first, Run(62));
        // ... unless that blow is a blast, which throws it from where the blast came: from the other side, another fall.
        var blown = Run(30, HitKind.Blast);
        Assert.Equal(blown, Run(30, HitKind.Blast));
        Assert.NotEqual(blown, Run(62, HitKind.Blast));
        // And broken at its other tower it is another fall.
        Assert.NotEqual(first, Run(30, tower: 1));
    }
}
