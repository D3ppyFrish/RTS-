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
/// How a building comes down when it falls (see <see cref="PhysicsSystem.BringDown"/>): it is gone at once, and what
/// stands of it comes down over the next seconds the way it was brought down. Hacked or shot down it caves in on its
/// own ground, the roof first from where the blow came and the walls folding in after it; a blast blows it apart away
/// from the blast; fire burns it down to charcoal; a great weight flattens it; a mound slumps; and a tower goes over
/// whole, away from the blow, onto whoever and whatever stands there.
/// </summary>
public class CollapseTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3; // buildings stand on 4
    private const int Base = Ground + 1;
    private const int Size = 64, Sky = 24;
    private const int Lethal = 100000;

    private static Simulation Flat(ulong seed = 1, Action<VoxelWorld>? land = null)
    {
        var w = TestWorlds.Flat(Size, Sky, Size, Ground);
        land?.Invoke(w);
        var sim = TestWorlds.Sim(w, seed);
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
    private static int ComeDown(Simulation sim, Action? each = null, int maxTicks = 40 * Tps)
    {
        for (int t = 1; t <= maxTicks; t++)
        {
            sim.Step();
            each?.Invoke();
            if (sim.Physics.Settled) return t;
        }
        throw new Xunit.Sdk.XunitException("it never came to rest");
    }

    private static int Count(Simulation sim, Func<BlockType, bool> which, int x0 = 0, int z0 = 0, int x1 = Size - 1, int z1 = Size - 1, int y0 = 0)
    {
        int n = 0;
        for (int y = y0; y < Sky; y++)
        for (int z = Math.Max(0, z0); z <= Math.Min(Size - 1, z1); z++)
        for (int x = Math.Max(0, x0); x <= Math.Min(Size - 1, x1); x++)
            if (which(sim.World.Get(x, y, z))) n++;
        return n;
    }

    private static int Rubble(Simulation sim, int x0 = 0, int z0 = 0, int x1 = Size - 1, int z1 = Size - 1) => Count(sim, BlockInfo.IsRubble, x0, z0, x1, z1);

    /// <summary>Built blocks standing on those columns.</summary>
    private static int Standing(Simulation sim, int x0 = 0, int z0 = 0, int x1 = Size - 1, int z1 = Size - 1) => Count(sim, BlockInfo.IsBuilt, x0, z0, x1, z1);

    private static int On(Simulation sim, Building b, Func<BlockType, bool> which) => Count(sim, which, b.X, b.Z, b.MaxX, b.MaxZ);

    /// <summary>The blocks of a building as they stand, by where they are.</summary>
    private static Dictionary<(int X, int Y, int Z), BlockType> BlocksOf(Simulation sim, Building b)
    {
        var blocks = new Dictionary<(int, int, int), BlockType>();
        for (int y = b.Y; y < Sky; y++)
        for (int z = b.Z; z <= b.MaxZ; z++)
        for (int x = b.X; x <= b.MaxX; x++)
            if (sim.World.Get(x, y, z) is var t && BlockInfo.IsBuilt(t)) blocks[(x, y, z)] = t;
        return blocks;
    }

    /// <summary>The tick each of those blocks left its place, noted as the wreck comes down (call after every tick).</summary>
    private static void NoteGone(Simulation sim, Dictionary<(int X, int Y, int Z), BlockType> blocks, Dictionary<(int X, int Y, int Z), long> gone)
    {
        foreach (var (at, block) in blocks)
            if (!gone.ContainsKey(at) && sim.World.Get(at.X, at.Y, at.Z) != block) gone[at] = sim.Tick;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static int Hp(Simulation sim, int id) => Index(sim, id) is var i && i >= 0 ? sim.Units.Hp[i] : 0;

    // --- What hurt it, and when it falls ------------------------------------------------------------------

    [Fact]
    public void ABuildingRemembersWhatHurtItLastAndFromWhere()
    {
        var sim = Flat();
        var hall = Place(sim, "town_hall", 20, 20);
        Assert.Equal(-1, hall.LastHurt);
        Assert.Equal((int.MinValue, int.MinValue), (hall.LastFromX2, hall.LastFromZ2));
        foreach (var (kind, x, z) in new[] { (HitKind.Blow, 17, 23), (HitKind.Blast, 30, 21), (HitKind.Fire, 23, 15), (HitKind.Crush, 22, 30), (HitKind.Undermine, 16, 16) })
        {
            long tick = sim.Tick;
            Hit(sim, hall, 40, kind, x, z);
            Assert.Equal(kind, hall.LastHitKind);
            Assert.Equal((x * 2 + 1, z * 2 + 1), (hall.LastFromX2, hall.LastFromZ2)); // the middle of the column, in half blocks
            Assert.Equal(tick, hall.LastHurt);
        }
        // Where it came from left out: from the column to the west of the one named, a plain blow.
        sim.Schedule(sim.Tick, new SandboxDamageCommand(0, 22, 22, 40));
        sim.Step();
        Assert.Equal(HitKind.Blow, hall.LastHitKind);
        Assert.Equal((21 * 2 + 1, 22 * 2 + 1), (hall.LastFromX2, hall.LastFromZ2));
        // A kind that is none, or damage of none, does nothing.
        long hurt = hall.LastHurt;
        sim.Schedule(sim.Tick, new SandboxDamageCommand(0, 22, 22, 40, (HitKind)99, 17, 23));
        sim.Schedule(sim.Tick, new SandboxDamageCommand(0, 22, 22, 0, HitKind.Fire, 17, 23));
        sim.Step();
        Assert.Equal(hurt, hall.LastHurt);
        Assert.Equal(HitKind.Blow, hall.LastHitKind);
        Assert.Same(hall, sim.Buildings.Get(hall.Id)); // 240 of its 3315: it stands
        Assert.Equal(hall.MaxHealth - 240, hall.Health);
    }

    [Theory]
    [InlineData("spearman", HitKind.Blow)]
    [InlineData("archer", HitKind.Blow)]
    [InlineData("mage", HitKind.Blow)]
    [InlineData("sapper", HitKind.Undermine)]
    [InlineData("battering_ram", HitKind.Undermine)]
    [InlineData("catapult", HitKind.Blast)]
    [InlineData("siege_engineer", HitKind.Blast)] // its fire too, but the blast is what brings a building down
    [InlineData("battle_mage", HitKind.Blast)]
    [InlineData("bombard_ship", HitKind.Blast)]
    [InlineData("ogre_hurler", HitKind.Blast)]
    [InlineData("dragon", HitKind.Fire)] // a boss too, but it burns what it brings down
    [InlineData("stone_giant", HitKind.Crush)]
    [InlineData("hydra", HitKind.Crush)]
    [InlineData("iron_colossus", HitKind.Crush)]
    [InlineData("war_mammoth", HitKind.Crush)]
    public void WhatAUnitsBlowIsToABuildingGoesByWhatTheUnitIs(string unit, HitKind kind)
    {
        var def = Rts.Sim.Content.ContentDb.Default.Unit(unit);
        // Sappers and rams work at its foot (as CombatSystem's strikes on buildings say).
        Assert.Equal(kind, CombatSystem.KindOfBlow(def, def.Role == UnitRole.Sapper || def.Ram));
    }

    [Fact]
    public void ABuildingStandsUntilItHasLostHalfOfWhatWasBuiltThenAllOfItComesDown()
    {
        var sim = Flat();
        var house = Place(sim, "house", 20, 20);
        int blocks = Standing(sim);
        Assert.Equal(house.Built / 2, house.MaxHealth);
        // One point short of what it can bear: it stands, with blocks knocked out of it and counted at once.
        Hit(sim, house, house.MaxHealth - 1, HitKind.Blow, 17, 22);
        Assert.Same(house, sim.Buildings.Get(house.Id));
        Assert.Equal(1, house.Health);
        Assert.Equal(house.MaxHealth - 1, house.Lost + house.Damage);
        Assert.True(house.Lost > 0);
        Assert.Empty(sim.Physics.Wrecks);
        int left = Standing(sim);
        Assert.True(left < blocks, "blocks were knocked out of it");
        // What was knocked out flies off as pieces of the house, not of a wreck.
        Assert.NotEmpty(sim.Physics.Falling);
        Assert.All(sim.Physics.Falling, f =>
        {
            Assert.Equal(house.Id, f.From?.Building);
            Assert.Equal(0, f.From!.Wreck);
            Assert.False(f.Penned);
        });
        ComeDown(sim);
        Assert.Equal(left, Standing(sim)); // nothing more came off it
        // The last point: it is gone at once, and every block of it that still stood is a wreck's.
        Hit(sim, house, 1, HitKind.Blow, 17, 22);
        Assert.Null(sim.Buildings.Get(house.Id));
        var w = Assert.Single(sim.Physics.Wrecks);
        Assert.Equal(left, w.Blocks);
        Assert.Equal(left, Standing(sim)); // the blow went into bringing it down, not into knocking out more
        ComeDown(sim);
        Assert.Equal(0, Standing(sim));
        Assert.Equal(blocks, Rubble(sim)); // every block of it lies as rubble somewhere
    }

    [Fact]
    public void ABuildingThatFallsIsGoneAtOnceAndWhatStandsOfItComesDownOverTheNextSeconds()
    {
        var sim = Flat();
        var house = Place(sim, "house", 20, 20);
        var was = BlocksOf(sim, house);
        long tick = sim.Tick;
        var w = Fell(sim, house, HitKind.Blow, 17, 22);
        // Gone, with its place on the map...
        Assert.Null(sim.Buildings.AtColumn(21, 21));
        Assert.DoesNotContain(house, sim.Buildings.All);
        // ...and what it was is the wreck's.
        Assert.Same(house.Def, w.Def);
        Assert.Equal(0, w.Owner);
        Assert.Equal((20, Base, 20, 23, 23), (w.X, w.Y, w.Z, w.MaxX, w.MaxZ));
        Assert.Equal(house.Shape.Height, w.Height);
        Assert.Equal(HitKind.Blow, w.Cause);
        Assert.Equal((17 * 2 + 1, 22 * 2 + 1), (w.FromX2, w.FromZ2));
        Assert.Equal(-1, w.By); // its own side's blow, in test mode: no one's
        Assert.Equal(tick, w.Started);
        Assert.Equal(new PieceSource(house.Id, house.Def, house.Look, 0, 20, Base, 20, true, w.Id), w.Source);
        Assert.Equal(was.Count, w.Blocks);
        Assert.Equal(0, w.Done);
        Assert.Equal(1, sim.Physics.Collapses[(int)w.Style]);
        Assert.False(sim.Physics.Settled);
        // Every block of it stands on, nobody's, until its turn.
        var standing = new List<WreckBlock>();
        w.Standing(standing);
        Assert.Equal(was.Count, standing.Count);
        Assert.All(standing, c => Assert.Equal(c.Block, was[(c.X, c.Y, c.Z)]));
        Assert.All(was, kv => Assert.Equal(kv.Value, sim.World.Get(kv.Key.X, kv.Key.Y, kv.Key.Z)));

        int done = 0, most = was.Count, stages = 0;
        int ticks = ComeDown(sim, () =>
        {
            Assert.True(w.Done >= done, "a wreck's moves only ever go forward");
            if (w.Done > done) stages++;
            done = w.Done;
            standing.Clear();
            w.Standing(standing);
            Assert.True(standing.Count <= most);
            most = standing.Count;
        });
        Assert.Equal(0, most);
        Assert.True(stages >= 4, $"it came down in {stages} stages");
        Assert.InRange(ticks, Tps, 6 * Tps); // seconds, not one tick and not a minute
        Assert.True(sim.Tick > w.Ends);
        Assert.Empty(sim.Physics.Wrecks);
        Assert.Equal(0, Standing(sim));
        Assert.Equal(was.Count, Rubble(sim));
    }

    [Fact]
    public void ASiteWithNothingStandingIsWreckedByAnyHitAndAHalfBuiltOneFallsAsWhatStands()
    {
        var sim = Flat();
        var hall = Place(sim, "town_hall", 8, 8);
        hall.Stock[(int)Good.Wood] = 200;
        var workers = new[] { sim.SpawnUnit(0, "worker", 20, 20), sim.SpawnUnit(0, "worker", 21, 20) };
        sim.Schedule(sim.Tick, new BuildCommand(0, new[] { workers[0] }, "house", 30, 30));
        sim.Schedule(sim.Tick, new BuildCommand(0, new[] { workers[1] }, "house", 40, 30));
        sim.Step();
        var house = sim.Content.Building("house");
        var sites = sim.Buildings.All.Where(b => b.Def == house).OrderBy(b => b.X).ToArray();
        Assert.Equal(2, sites.Length);
        // Nothing of the second stands yet: any hit wrecks it, and there is nothing to come down.
        Assert.Equal(0, sites[1].Placed);
        Hit(sim, sites[1], 1, HitKind.Blow, 38, 31);
        Assert.Null(sim.Buildings.Get(sites[1].Id));
        Assert.Empty(sim.Physics.Wrecks);
        // The first, some way up: what stands of it comes down, as pieces of a building never finished.
        var site = sites[0];
        for (int t = 0; t < 200 * Tps && site.Placed < house.Blocks.Count / 2; t++) sim.Step();
        Assert.False(site.Active);
        int standing = On(sim, site, BlockInfo.IsBuilt);
        Assert.True(standing > 0);
        var w = Fell(sim, site, HitKind.Blow, 27, 31);
        Assert.False(w.Source.Finished);
        Assert.Equal(standing, w.Blocks);
        ComeDown(sim);
        Assert.Equal(0, On(sim, site, BlockInfo.IsBuilt));
    }

    // --- Caving in --------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(HitKind.Blow)]
    [InlineData(HitKind.Undermine)]
    [InlineData(HitKind.Crush)]
    [InlineData(HitKind.Fire)]
    public void WhatIsNotBlownApartComesDownOnItsOwnGroundAndHurtsNothingRoundIt(HitKind kind)
    {
        var sim = Flat();
        var house = Place(sim, "large_house", 28, 28); // x and z 28..33
        // Houses a lane away on every side, and soldiers holding their ground hard against its walls all round.
        var round = new[] { Place(sim, "house", 23, 29), Place(sim, "house", 35, 29), Place(sim, "house", 29, 23), Place(sim, "house", 29, 35) };
        var guards = new List<int>();
        for (int k = 28; k <= 33; k++)
        {
            guards.Add(sim.SpawnUnit(0, "spearman", 27, k));
            guards.Add(sim.SpawnUnit(0, "spearman", 34, k));
            guards.Add(sim.SpawnUnit(0, "spearman", k, 27));
            guards.Add(sim.SpawnUnit(0, "spearman", k, 34));
        }
        sim.Schedule(sim.Tick, new StanceCommand(0, guards.ToArray(), UnitStance.Hold));
        sim.Step();
        int hp = sim.Content.Unit("spearman").MaxHp;
        var w = Fell(sim, house, kind, 20, 31);
        Assert.NotEqual(CollapseStyle.Blown, w.Style);
        Assert.NotEqual(CollapseStyle.Toppled, w.Style);
        ComeDown(sim, () => Assert.All(sim.Physics.Falling, f =>
        {
            // Every piece of it is held to its ground, and so is rubble of it that comes loose again.
            Assert.True(f.Penned);
            Assert.Equal((28, 28, 33, 33), (f.PenX0, f.PenZ0, f.PenX1, f.PenZ1));
            foreach (var b in f.Blocks)
                Assert.True(b.X + f.OffX >= 28 && b.X + f.OffX <= 33 && b.Z + f.OffZ >= 28 && b.Z + f.OffZ <= 33, "a piece outside its walls");
        }));
        Assert.Equal(0, Standing(sim, 28, 28, 33, 33));
        int inside = Rubble(sim, 28, 28, 33, 33);
        Assert.True(inside > 0);
        Assert.Equal(inside, Rubble(sim)); // none of it outside
        Assert.All(round, b =>
        {
            Assert.Same(b, sim.Buildings.Get(b.Id));
            Assert.False(b.Damaged);
            Assert.Equal(-1, b.LastHurt);
        });
        Assert.All(guards, id => Assert.Equal(hp, Hp(sim, id)));
    }

    [Theory]
    [InlineData(14, 23, 1, 0)] // struck from the west
    [InlineData(32, 23, -1, 0)] // from the east
    [InlineData(23, 14, 0, 1)] // from the north
    [InlineData(23, 32, 0, -1)] // from the south
    public void ACaveInStartsWhereTheBlowCameRoofFirstThenTheWallsNearestFirstAndTheFarSideLast(int fromX, int fromZ, int dx, int dz)
    {
        var sim = Flat();
        var hall = Place(sim, "town_hall", 20, 20); // x and z 20..26
        var was = BlocksOf(sim, hall);
        var w = Fell(sim, hall, HitKind.Blow, fromX, fromZ);
        Assert.Equal(CollapseStyle.CavedIn, w.Style);

        var gone = new Dictionary<(int X, int Y, int Z), long>();
        var walls = new List<(int Id, long Started, int DirX, int DirZ)>();
        long firstPiece = -1, firstWall = -1;
        ComeDown(sim, () =>
        {
            NoteGone(sim, was, gone);
            if (firstPiece < 0 && sim.Physics.Falling.Count > 0) firstPiece = sim.Tick;
            foreach (var t in sim.Physics.Toppling)
            {
                if (walls.Any(p => p.Id == t.Id)) continue;
                if (firstWall < 0) firstWall = sim.Tick;
                walls.Add((t.Id, t.Started, t.DirX, t.DirZ));
                // A stretch of wall folding in: part of this wreck, light, held to its ground, at most four columns
                // of one side, going over inwards.
                Assert.Equal(w.Id, t.Wreck);
                Assert.False(t.Heavy);
                Assert.True(t.Penned);
                Assert.Equal((20, 20, 26, 26), (t.PenX0, t.PenZ0, t.PenX1, t.PenZ1));
                Assert.Equal(1, Math.Abs(t.DirX) + Math.Abs(t.DirZ));
                Assert.InRange(t.Blocks.Select(b => (b.X, b.Z)).Distinct().Count(), 1, PhysicsSystem.PanelWidth);
                Assert.All(t.Blocks, b => Assert.True(t.DirX > 0 ? b.X == 20 : t.DirX < 0 ? b.X == 26 : t.DirZ > 0 ? b.Z == 20 : b.Z == 26, "not on the side it folds in from"));
                int levels = t.Blocks.Max(b => b.Y) - t.Blocks.Min(b => b.Y) + 1;
                Assert.Equal(PhysicsSystem.PanelTicks + PhysicsSystem.TicksPerLevel * levels, t.Ticks);
            }
        });

        // The roof first: something of it was falling before any wall began to go.
        Assert.True(firstPiece > 0 && firstWall > firstPiece, $"first piece at {firstPiece}, first wall at {firstWall}");
        Assert.True(firstWall - w.Started >= PhysicsSystem.PanelDelay);
        // The roof over the room (the columns inside the walls) goes in chunks three columns wide (counted from the
        // building's corner), in a wave from where the blow came in: the chunks nearer the blow are all gone before
        // any of those beyond.
        var roof = gone.Where(kv => kv.Key.Y > Base && kv.Key.X > 20 && kv.Key.X < 26 && kv.Key.Z > 20 && kv.Key.Z < 26).ToList();
        Assert.True(roof.Count >= 20, $"{roof.Count} blocks of roof");
        int Row((int X, int Y, int Z) at) => (dx != 0 ? at.X - 20 : at.Z - 20) / 3; // 0 or 1 over the room
        int nearRow = dx + dz > 0 ? 0 : 1;
        var near = roof.Where(kv => Row(kv.Key) == nearRow).Select(kv => kv.Value).ToList();
        var far = roof.Where(kv => Row(kv.Key) != nearRow).Select(kv => kv.Value).ToList();
        Assert.NotEmpty(near);
        Assert.NotEmpty(far);
        Assert.True(near.Max() < far.Min(), $"near side gone by {near.Max()}, far side from {far.Min()}");
        // The walls: all four sides, the one the blow came from first and the one across from it last.
        Assert.Equal(4, walls.Select(p => (p.DirX, p.DirZ)).Distinct().Count());
        long first = walls.Min(p => p.Started), last = walls.Max(p => p.Started);
        Assert.All(walls.Where(p => p.Started == first), p => Assert.Equal((dx, dz), (p.DirX, p.DirZ)));
        Assert.All(walls.Where(p => p.Started == last), p => Assert.Equal((-dx, -dz), (p.DirX, p.DirZ)));
        long sides = walls.Where(p => (p.DirX, p.DirZ) != (dx, dz) && (p.DirX, p.DirZ) != (-dx, -dz)).Min(p => p.Started);
        Assert.True(walls.Where(p => (p.DirX, p.DirZ) == (dx, dz)).Max(p => p.Started) < sides, "the near wall before the sides");
        Assert.True(walls.Where(p => (p.DirX, p.DirZ) == (-dx, -dz)).Min(p => p.Started) > walls.Where(p => (p.DirX, p.DirZ) != (-dx, -dz)).Max(p => p.Started), "the far wall after the rest");
        // What stood at its foot turned to rubble where it was, last of all.
        long foot = gone.Where(kv => kv.Key.Y == Base).Min(kv => kv.Value);
        Assert.True(foot > gone.Where(kv => kv.Key.Y > Base).Max(kv => kv.Value));
        Assert.Equal(sim.Physics.Toppled, walls.Count);
        Assert.Equal(was.Count, Rubble(sim, 20, 20, 26, 26));
    }

    [Theory]
    [InlineData(14, 23, 0, 1)] // struck from the west: over to the south, along its wall
    [InlineData(32, 23, -1, 0)] // from the east: away from the blow
    [InlineData(23, 14, 0, 1)] // from the north: away from the blow
    [InlineData(23, 32, -1, 0)] // from the south: never outwards, so west
    public void AChimneyStandsAMomentLongerAndGoesOverInwardsLast(int fromX, int fromZ, int dx, int dz)
    {
        var sim = Flat();
        var house = Place(sim, "large_house", 20, 20); // x and z 20..25, its chimney at the north-east corner
        Assert.True(house.Shape.Chimney);
        var w = Fell(sim, house, HitKind.Blow, fromX, fromZ);
        Assert.Equal(CollapseStyle.CavedIn, w.Style);
        var seen = new List<TopplingSection>();
        ComeDown(sim, () =>
        {
            foreach (var t in sim.Physics.Toppling)
                if (!seen.Contains(t)) seen.Add(t);
        });
        var last = seen.OrderBy(t => t.Started).ThenBy(t => t.Id).Last();
        Assert.All(last.Blocks, b => Assert.Equal((25, 20), (b.X, b.Z)));
        Assert.Equal((dx, dz), (last.DirX, last.DirZ));
        Assert.True(last.Started > seen.Where(t => t != last).Max(t => t.Started), "the chimney went with a wall");
        Assert.True(last.Blocks.Max(b => b.Y) > Base + house.Def.WallHeight, "it stood higher than the walls");
        Assert.Equal(0, Standing(sim));
    }

    // --- By the whole fight (CombatSystem.Broken.cs) ----------------------------------------------------------

    /// <summary>
    /// Blows of that kind from the middle of that column, a hundred points at a time, until the building has lost that
    /// many hundredths of what was built. It stands.
    /// </summary>
    private static void Batter(Simulation sim, Building b, HitKind kind, int fromX, int fromZ, int percent)
    {
        for (int hits = 0; b.Lost * 100L < (long)b.Built * percent; hits++)
        {
            Assert.True(hits < 2000, "it never lost that much");
            Hit(sim, b, 100, kind, fromX, fromZ);
            Assert.Same(b, sim.Buildings.Get(b.Id));
        }
    }

    /// <summary>The walls that fold in as the wreck comes down, in the order they start: which way each goes, and when.</summary>
    private static List<(int Id, long Started, int DirX, int DirZ)> WallsOf(Simulation sim, Action? each = null)
    {
        var walls = new List<(int Id, long Started, int DirX, int DirZ)>();
        ComeDown(sim, () =>
        {
            each?.Invoke();
            foreach (var t in sim.Physics.Toppling)
                if (!walls.Any(p => p.Id == t.Id)) walls.Add((t.Id, t.Started, t.DirX, t.DirZ));
        });
        return walls;
    }

    [Fact]
    public void AHallGivesWayWhereItIsMostBrokenWhicheverSideItsLastBlowComesFrom()
    {
        // Battered from the east all the fight, and finished by one blow from the west.
        var sim = Flat();
        var hall = Place(sim, "town_hall", 20, 20); // x and z 20..26: its middle is 47 in half blocks, both ways
        Assert.False(CombatSystem.Broken(hall, out _, out _)); // whole
        Batter(sim, hall, HitKind.Blow, 32, 23, 6); // short of what folds the east wall in while the hall stands (FrameTests)
        Assert.Equal(0, sim.Combat.BaysGivenWay);
        Assert.True(CombatSystem.Broken(hall, out int x2, out int z2));
        Assert.True(x2 > 47 + 4, $"most broken at {x2}"); // well into its east half
        Assert.InRange(z2, 47 - 3, 47 + 3);
        // The east wall is breached in the middle and stands to either side of that: there is something of it to fold in.
        Assert.Equal(0, Standing(sim, 26, 23, 26, 23));
        Assert.True(Standing(sim, 26, 21, 26, 21) > 1 && Standing(sim, 26, 25, 26, 25) > 1);
        var w = Fell(sim, hall, HitKind.Blow, 14, 23);
        Assert.Equal(CollapseStyle.CavedIn, w.Style);
        Assert.Equal(HitKind.Blow, w.Cause);
        Assert.Equal((x2, z2), (w.FromX2, w.FromZ2));
        var walls = WallsOf(sim);
        // The east wall folds in first (to the west), and the west wall, where the last blow came from, last.
        long first = walls.Min(p => p.Started), last = walls.Max(p => p.Started);
        Assert.All(walls.Where(p => p.Started == first), p => Assert.Equal((-1, 0), (p.DirX, p.DirZ)));
        Assert.All(walls.Where(p => p.Started == last), p => Assert.Equal((1, 0), (p.DirX, p.DirZ)));
        Assert.True(walls.Where(p => p.DirX < 0).Max(p => p.Started) < walls.Where(p => p.DirX >= 0).Min(p => p.Started), "the east wall before the rest");

        // A hall with nothing gone falls by its last blow, as ever: from the west.
        var whole = Flat();
        var other = Place(whole, "town_hall", 20, 20);
        var byBlow = Fell(whole, other, HitKind.Blow, 14, 23);
        Assert.Equal((14 * 2 + 1, 23 * 2 + 1), (byBlow.FromX2, byBlow.FromZ2));
        var order = WallsOf(whole);
        Assert.All(order.Where(p => p.Started == order.Min(q => q.Started)), p => Assert.Equal((1, 0), (p.DirX, p.DirZ)));
    }

    [Fact]
    public void AHallBrokenAsMuchOnEverySideFallsByItsLastBlow()
    {
        var sim = Flat();
        var hall = Place(sim, "town_hall", 20, 20);
        Batter(sim, hall, HitKind.Blow, 32, 23, 6); // from the east
        Batter(sim, hall, HitKind.Blow, 14, 23, 12); // and as much again from the west
        Assert.Equal(0, sim.Combat.BaysGivenWay); // neither wall has folded in (FrameTests): each is breached as much
        Assert.True(hall.Lost > 0);
        Assert.False(CombatSystem.Broken(hall, out _, out _), "it is broken more on one side");
        Assert.Equal((HitKind.Blow, 14 * 2 + 1, 23 * 2 + 1), sim.Combat.HowItFalls(hall));
        var w = Fell(sim, hall, HitKind.Blow, 23, 14); // the last blow, from the north
        Assert.Equal((23 * 2 + 1, 14 * 2 + 1), (w.FromX2, w.FromZ2));
        var walls = WallsOf(sim);
        Assert.All(walls.Where(p => p.Started == walls.Min(q => q.Started)), p => Assert.Equal((0, 1), (p.DirX, p.DirZ))); // the north wall first
    }

    [Fact]
    public void ATowerGoesOverAwayFromWhereItIsMostBrokenUnlessABlastLandsTheLastBlow()
    {
        // Hacked at from the east, then one blow from the west: over to the west, away from its broken side (and not
        // to the east, onto those who broke it).
        var sim = Flat();
        var tower = Place(sim, "stone_tower", 28, 28); // x and z 28..32
        Batter(sim, tower, HitKind.Blow, 40, 30, 12);
        Assert.True(CombatSystem.Broken(tower, out int x2, out _));
        Assert.True(x2 > 61, $"most broken at {x2}"); // east of its middle
        var w = Fell(sim, tower, HitKind.Blow, 20, 30);
        Assert.Equal(CollapseStyle.Toppled, w.Style);
        sim.Step();
        Assert.Equal((-1, 0), (w.DirX, w.DirZ));
        // And all the way over, for all the rubble of the fight lying on it and against it: it breaks up as it lies.
        var smashes = new List<Smash>();
        ComeDown(sim, () => smashes.AddRange(sim.Physics.Smashes));
        var smash = Assert.Single(smashes, p => p.Heavy);
        Assert.Equal(PhysicsSystem.FullTurn, smash.Turn);
        Assert.True(smash.X < 28, $"it broke up at {smash.X}"); // west of where it stood
        Assert.Equal(0, Standing(sim));

        // The same tower, but a blast lands the last blow: its force is what sends the tower over, away from the blast.
        var blasted = Flat();
        var second = Place(blasted, "stone_tower", 28, 28);
        Batter(blasted, second, HitKind.Blow, 40, 30, 12);
        var byBlast = Fell(blasted, second, HitKind.Blast, 20, 30);
        Assert.Equal(CollapseStyle.Toppled, byBlast.Style);
        Assert.Equal((20 * 2 + 1, 30 * 2 + 1), (byBlast.FromX2, byBlast.FromZ2));
        blasted.Step();
        // Not back toward the blast: to the east, or, with the rubble of the fight heaped against its east face, to a side.
        Assert.NotEqual((0, 0), (byBlast.DirX, byBlast.DirZ));
        Assert.NotEqual((-1, 0), (byBlast.DirX, byBlast.DirZ));
    }

    [Theory]
    [InlineData(HitKind.Fire, HitKind.Blow, HitKind.Fire, CollapseStyle.Burnt)] // fire took the most of it: it burns down though a blow finished it
    [InlineData(HitKind.Fire, HitKind.Undermine, HitKind.Fire, CollapseStyle.Burnt)]
    [InlineData(HitKind.Undermine, HitKind.Blow, HitKind.Undermine, CollapseStyle.CavedIn)] // rams and sappers: cut from under
    [InlineData(HitKind.Blow, HitKind.Undermine, HitKind.Blow, CollapseStyle.CavedIn)] // blows took the most: a plain cave-in, though a ram finished it
    [InlineData(HitKind.Blast, HitKind.Blow, HitKind.Blow, CollapseStyle.CavedIn)] // the blasts' force is spent: it falls to the blow
    [InlineData(HitKind.Crush, HitKind.Undermine, HitKind.Undermine, CollapseStyle.CavedIn)]
    [InlineData(HitKind.Blow, HitKind.Blast, HitKind.Blast, CollapseStyle.Blown)] // a blast that lands the last blow throws it apart
    [InlineData(HitKind.Fire, HitKind.Blast, HitKind.Blast, CollapseStyle.Blown)]
    [InlineData(HitKind.Blow, HitKind.Crush, HitKind.Crush, CollapseStyle.Flattened)] // and a great weight flattens it
    [InlineData(HitKind.Blow, HitKind.Fire, HitKind.Fire, CollapseStyle.Burnt)] // fire that lands the last blow burns it, as ever
    [InlineData(HitKind.Undermine, HitKind.Fire, HitKind.Fire, CollapseStyle.Burnt)]
    public void WhatTookTheMostOfABuildingSaysHowItFallsUnlessABlastOrAWeightLandsTheLastBlow(HitKind most, HitKind last, HitKind cause, CollapseStyle style)
    {
        var sim = Flat();
        var house = Place(sim, "house", 20, 20); // x and z 20..23: planks and thatch, all of it burns
        Batter(sim, house, most, 28, 22, 30); // from the east
        // All it has lost, that kind of blow took: the blocks knocked out and what they held up.
        Assert.Equal(house.Lost, house.TakenBy(most));
        Assert.Equal(house.Lost, Enum.GetValues<HitKind>().Sum(house.TakenBy));
        Assert.Equal(most, CombatSystem.MainHurt(house));
        Assert.True(CombatSystem.Broken(house, out int x2, out int z2));
        Assert.True(x2 > 44, $"most broken at {x2}");
        Hit(sim, house, 1, last, 14, 22); // a scratch of the other kind, from the west: the last blow, and it took nothing
        Assert.Equal(most, CombatSystem.MainHurt(house));
        bool force = last is HitKind.Blast or HitKind.Crush;
        // Were it to fall now, it would fall by the fight, where it is most broken: a scratch of a blast or of a weight
        // has no force to throw it anywhere (see ABlastOrAWeightTooLightForTheBuildingIsOnlyTheLastStraw).
        Assert.Equal((force ? most : cause, x2, z2), sim.Combat.HowItFalls(house));
        var w = Fell(sim, house, last, 14, 22); // hard enough to bring down any house at a blow
        Assert.Equal(cause, w.Cause);
        Assert.Equal(style, w.Style);
        // A blast or a weight throws it from where that blow came; any other blow finds it where it is most broken.
        Assert.Equal(force ? (14 * 2 + 1, 22 * 2 + 1) : (x2, z2), (w.FromX2, w.FromZ2));
    }

    [Theory]
    [InlineData(HitKind.Blast, CollapseStyle.Blown)]
    [InlineData(HitKind.Crush, CollapseStyle.Flattened)]
    public void ABlastOrAWeightTooLightForTheBuildingIsOnlyTheLastStraw(HitKind kind, CollapseStyle style)
    {
        // A town hall that rams (or blows of that kind) from the east have all but brought down: less left in it
        // than an eighth of what it could bear.
        (Simulation Sim, Building Hall) Battered(HitKind by)
        {
            var sim = Flat();
            var hall = Place(sim, "town_hall", 20, 20); // x and z 20..26
            int light = hall.MaxHealth / CombatSystem.HeavyBlow;
            for (int hits = 0; hall.Health >= light; hits++)
            {
                Assert.True(hits < 2000, "it never lost that much");
                Hit(sim, hall, 20, by, 32, 23);
                Assert.Same(hall, sim.Buildings.Get(hall.Id));
            }
            ComeDown(sim);
            Assert.Equal(by, CombatSystem.MainHurt(hall));
            return (sim, hall);
        }
        Wreck Finish(Simulation sim, Building hall, int damage)
        {
            Hit(sim, hall, damage, kind, 12, 23); // from the west
            Assert.Null(sim.Buildings.Get(hall.Id));
            return sim.Physics.Wrecks[^1];
        }

        // Just enough of a blast (or a weight) to finish what the rams began: the last straw. The hall comes down as
        // they left it, cut from under on the east.
        var (sim1, hall1) = Battered(HitKind.Undermine);
        Assert.True(CombatSystem.Broken(hall1, out int x2, out int z2));
        Assert.True(x2 > 20 * 2 + 7);
        Assert.True((long)hall1.Health * CombatSystem.HeavyBlow < hall1.MaxHealth);
        var straw = Finish(sim1, hall1, hall1.Health);
        Assert.Equal(kind, hall1.LastHitKind);
        Assert.Equal((HitKind.Undermine, CollapseStyle.CavedIn), (straw.Cause, straw.Style));
        Assert.Equal((x2, z2), (straw.FromX2, straw.FromZ2));

        // A heavy one throws the same hall apart (or flattens it), from where it came.
        var (sim2, hall2) = Battered(HitKind.Undermine);
        var heavy = Finish(sim2, hall2, hall2.MaxHealth / CombatSystem.HeavyBlow + 1);
        Assert.Equal((kind, style), (heavy.Cause, heavy.Style));
        Assert.Equal((12 * 2 + 1, 23 * 2 + 1), (heavy.FromX2, heavy.FromZ2));

        // And where blows of that kind took the most of it, the last of them needs no weight of its own.
        var (sim3, hall3) = Battered(kind);
        var last = Finish(sim3, hall3, hall3.Health);
        Assert.Equal((kind, style), (last.Cause, last.Style));
        Assert.Equal((12 * 2 + 1, 23 * 2 + 1), (last.FromX2, last.FromZ2));
    }

    /// <summary>
    /// Blasts, or weights, that land together are one blow: all that lands within a second of the first of them
    /// (<see cref="CombatSystem.BlowSpan"/>), whatever other blows land between them. A volley of three stones, each
    /// too light for the hall, throws it apart, where the same three stones a little further apart do not. So do the
    /// pieces of a tower coming down on it one after another.
    /// </summary>
    [Theory]
    [InlineData(HitKind.Blast, CollapseStyle.Blown)]
    [InlineData(HitKind.Crush, CollapseStyle.Flattened)]
    public void BlastsOrWeightsThatLandTogetherAreOneBlow(HitKind kind, CollapseStyle style)
    {
        // A town hall the rams have left with less than three such blows in it, each a twentieth of what it could
        // bear; the third brings it down. Between them, that many ticks go by (and a sword lands, if asked).
        (Wreck Wreck, Building Hall) Finished(int between, bool swords)
        {
            var sim = Flat();
            var hall = Place(sim, "town_hall", 20, 20); // x and z 20..26
            int each = hall.MaxHealth / 20;
            Assert.True((long)each * 2 * CombatSystem.HeavyBlow < hall.MaxHealth, "two of them are still light for it");
            Assert.True((long)each * 3 * CombatSystem.HeavyBlow >= hall.MaxHealth, "three of them are heavy for it");
            for (int hits = 0; hall.Health > each * 3 - 10; hits++)
            {
                Assert.True(hits < 2000, "it never lost that much");
                Hit(sim, hall, 20, HitKind.Undermine, 32, 23); // from the east
                Assert.Same(hall, sim.Buildings.Get(hall.Id));
            }
            ComeDown(sim);
            Assert.True(hall.Health > each * 2);
            for (int n = 1; n <= 3; n++)
            {
                Hit(sim, hall, each, kind, 12, 23); // from the west
                if (n == 3) break;
                Assert.Same(hall, sim.Buildings.Get(hall.Id));
                for (int t = 0; t < between; t++)
                {
                    if (swords && t == 0) Hit(sim, hall, 1, HitKind.Blow, 23, 12);
                    else sim.Step();
                }
            }
            Assert.Null(sim.Buildings.Get(hall.Id));
            return (sim.Physics.Wrecks[^1], hall);
        }

        // One after another, a tick apart: one blow, and heavy.
        var (volley, hall1) = Finished(0, swords: false);
        Assert.Equal((kind, style), (volley.Cause, volley.Style));
        Assert.Equal((12 * 2 + 1, 23 * 2 + 1), (volley.FromX2, volley.FromZ2));
        Assert.Equal(hall1.MaxHealth / 20 * 3, hall1.Force);
        Assert.Equal(kind, hall1.ForceKind);

        // The third lands a second to the tick after the first: still the same blow, though swords land in between.
        int span = CombatSystem.BlowSpan;
        Assert.Equal(0, span % 2);
        var (spread, hall2) = Finished(span / 2 - 1, swords: true);
        Assert.Equal(hall2.ForceSince + span, hall2.LastHurt);
        Assert.Equal((kind, style), (spread.Cause, spread.Style));

        // A tick later than that it is a blow of its own, too light for the hall: only the last straw. The hall falls
        // as the rams left it, cut from under on the east.
        var (late, hall3) = Finished(span / 2, swords: false);
        Assert.Equal(hall3.ForceSince, hall3.LastHurt);
        Assert.Equal(hall3.MaxHealth / 20, hall3.Force);
        Assert.Equal((HitKind.Undermine, CollapseStyle.CavedIn), (late.Cause, late.Style));
        Assert.True(late.FromX2 > 20 * 2 + 7);
    }

    /// <summary>
    /// The blow that brings a building down has only just landed. One that goes some time after it was last struck,
    /// the ground dug from under it, falls to no blow: the blast that shook it then has long spent its force, and it
    /// caves in where it is most broken.
    /// </summary>
    [Fact]
    public void ABuildingThatGoesSomeTimeAfterItsLastBlowFallsToNoBlow()
    {
        var sim = Flat();
        var hall = Place(sim, "town_hall", 20, 20); // x and z 20..26
        Hit(sim, hall, hall.MaxHealth / 6, HitKind.Blast, 12, 23); // a great blast from the west, and it stands
        Assert.Same(hall, sim.Buildings.Get(hall.Id));
        ComeDown(sim);
        for (int t = 0; t < 5 * Tps; t++) sim.Step();
        Assert.Equal(HitKind.Blast, hall.LastHitKind);
        Assert.Equal(HitKind.Blast, CombatSystem.MainHurt(hall));
        Assert.True((long)hall.Force * CombatSystem.HeavyBlow >= hall.MaxHealth);
        // Had a blow felled it then, it would have been that blast. Now none has.
        Assert.Equal(HitKind.Blow, sim.Combat.HowItFalls(hall).Cause);

        // The ground is dug from under it, column after column from the east, until it goes.
        int wrecks = sim.Physics.Wrecks.Count;
        for (int x = 26; x >= 20; x--)
        for (int z = 20; z <= 26 && sim.Buildings.Get(hall.Id) != null; z++)
        {
            sim.World.Set(x, Ground, z, BlockType.Air);
            sim.Step();
        }
        Assert.Null(sim.Buildings.Get(hall.Id));
        Assert.Equal(wrecks + 1, sim.Physics.Wrecks.Count);
        var w = sim.Physics.Wrecks[^1];
        Assert.Equal((HitKind.Blow, CollapseStyle.CavedIn), (w.Cause, w.Style));
        Assert.True(w.FromX2 != 12 * 2 + 1, "not from where the blast came");
    }

    [Fact]
    public void ABuildingCutFromUnderLosesTheWallByItsBreachFirstAndItsRoofSlidesAfterIt()
    {
        (Wreck Wreck, long FirstPiece, List<(int Id, long Started, int DirX, int DirZ)> Walls, int East, int West) Fall(HitKind kind)
        {
            var sim = Flat();
            var hall = Place(sim, "town_hall", 20, 20); // x and z 20..26
            var w = Fell(sim, hall, kind, 32, 23); // from the east
            long firstPiece = -1;
            var walls = WallsOf(sim, () =>
            {
                if (firstPiece < 0 && sim.Physics.Falling.Count > 0) firstPiece = sim.Tick;
            });
            Assert.Equal(0, Standing(sim));
            return (w, firstPiece, walls, Rubble(sim, 24, 20, 26, 26), Rubble(sim, 20, 20, 22, 26));
        }

        var cut = Fall(HitKind.Undermine);
        Assert.Equal(CollapseStyle.CavedIn, cut.Wreck.Style);
        Assert.Equal(HitKind.Undermine, cut.Wreck.Cause);
        // The wall by the breach (the east wall, folding in to the west) starts first, before anything of the roof falls.
        long first = cut.Walls.Min(p => p.Started);
        Assert.All(cut.Walls.Where(p => p.Started == first), p => Assert.Equal((-1, 0), (p.DirX, p.DirZ)));
        Assert.True(first < cut.FirstPiece, $"first wall at {first}, first of the roof at {cut.FirstPiece}");
        Assert.True(cut.FirstPiece - cut.Wreck.Started >= PhysicsSystem.UndercutLead, $"the roof went after {cut.FirstPiece - cut.Wreck.Started} ticks");
        // Its stretches go one after another from the breach (struck at the middle: the middle stretch leads).
        var east = cut.Walls.Where(p => p.DirX < 0).ToList();
        Assert.True(east.Count >= 2);
        Assert.True(east.Max(p => p.Started) < cut.FirstPiece + PhysicsSystem.PanelDelay);
        // The other three walls fold in after the roof has begun to go, the far wall last.
        var others = cut.Walls.Where(p => p.DirX >= 0).ToList();
        Assert.Equal(3, others.Select(p => (p.DirX, p.DirZ)).Distinct().Count());
        Assert.True(others.Min(p => p.Started) >= cut.Wreck.Started + PhysicsSystem.UndercutLead + PhysicsSystem.PanelDelay);
        Assert.All(cut.Walls.Where(p => p.Started == cut.Walls.Max(q => q.Started)), p => Assert.Equal((1, 0), (p.DirX, p.DirZ)));

        // The same hall hacked down from the same side caves in the other way about: the roof first.
        var caved = Fall(HitKind.Blow);
        Assert.Equal(HitKind.Blow, caved.Wreck.Cause);
        Assert.True(caved.FirstPiece < caved.Walls.Min(p => p.Started));
        // And the roof of the one cut from under slid toward the gap: more of it lies by the breach.
        Assert.True(cut.East - cut.West > caved.East - caved.West, $"cut from under: {cut.East} east, {cut.West} west; caved in: {caved.East} east, {caved.West} west");
    }

    [Fact]
    public void ABuildingKeepsCountOfWhatEachKindOfBlowTookAndARepairPutsItBack()
    {
        var sim = Flat();
        var hall = Place(sim, "town_hall", 4, 4);
        for (int g = 0; g < hall.Stock.Length; g++) hall.Stock[g] = 500;
        var house = Place(sim, "large_house", 30, 30); // x and z 30..35
        Assert.All(Enum.GetValues<HitKind>(), k => Assert.Equal(0, house.TakenBy(k)));

        Batter(sim, house, HitKind.Blow, 40, 32, 2); // from the east: a few blocks off the top of its wall
        Assert.Equal(0, sim.Combat.BaysGivenWay);
        int byBlows = house.TakenBy(HitKind.Blow);
        Assert.Equal(house.Lost, byBlows);
        // A ram at its west foot: each block it knocks out takes the column over it too, and all of that is the ram's.
        Batter(sim, house, HitKind.Undermine, 24, 32, 35);
        int byRams = house.TakenBy(HitKind.Undermine);
        Assert.Equal(byBlows, house.TakenBy(HitKind.Blow));
        Assert.Equal(house.Lost, byBlows + byRams);
        Assert.True(byRams > byBlows);
        Assert.Equal(HitKind.Undermine, CombatSystem.MainHurt(house));
        Assert.True(CombatSystem.Broken(house, out int x2, out _));
        Assert.True(x2 < 66, $"most broken at {x2}"); // west of its middle

        // A block that goes some other way, long after the last blow, is no blow's: it counts as lost all the same.
        for (int t = 0; t < 5; t++) sim.Step();
        int k = Enumerable.Range(0, house.Placed).First(j => !house.IsGone(j) && house.Shape.Blocks[j].Y > 0
            && Enumerable.Range(0, house.Placed).All(o => house.Shape.Blocks[o].X != house.Shape.Blocks[j].X
                || house.Shape.Blocks[o].Z != house.Shape.Blocks[j].Z || house.Shape.Blocks[o].Y <= house.Shape.Blocks[j].Y)); // the top of its column
        var top = house.Shape.Blocks[k];
        int lost = house.Lost;
        sim.World.Set(house.X + top.X, house.Y + top.Y, house.Z + top.Z, BlockType.Air);
        sim.Step();
        Assert.True(house.IsGone(k));
        Assert.True(house.Lost > lost);
        Assert.Equal(byBlows + byRams, Enum.GetValues<HitKind>().Sum(house.TakenBy));

        // Repaired whole, it has forgotten all of it, and it falls by its last blow again.
        var workers = Enumerable.Range(0, 4).Select(i => sim.SpawnUnit(0, "worker", 28, 30 + i)).ToArray();
        sim.Schedule(sim.Tick, new RepairCommand(0, workers, house.Id));
        int taken = byBlows + byRams;
        bool less = false;
        for (int t = 0; t < 600 * Tps && house.Damaged; t++)
        {
            sim.Step();
            int now = Enum.GetValues<HitKind>().Sum(house.TakenBy);
            Assert.True(now <= taken, "a repair made it more");
            less |= now < taken && now > 0;
            taken = now;
        }
        Assert.False(house.Damaged);
        Assert.True(less, "what the blows took never went down block by block");
        Assert.All(Enum.GetValues<HitKind>(), kind => Assert.Equal(0, house.TakenBy(kind)));
        Assert.False(CombatSystem.Broken(house, out _, out _));
        Assert.Equal((HitKind.Blow, 40 * 2 + 1, 33 * 2 + 1), sim.Combat.HowItFalls(Scratch(sim, house, HitKind.Blow, 40, 33)));
    }

    /// <summary>The building takes one point from a blow of that kind from the middle of that column; it is returned.</summary>
    /// <summary>
    /// Only what a building stands on lets it fall. Leaves of a tree's crown cleared out of its room as it is put up
    /// held nothing up (halls used to start a match with tiles of the roof gone wherever a big tree stood beside
    /// them), and neither does rubble carted out of the room. The ground dug from under its floor does: the floor
    /// over the hole and the roof over that drop.
    /// </summary>
    [Fact]
    public void WhatIsClearedOutOfABuildingsRoomHoldsUpNothingOfIt()
    {
        var sim = Flat(land: w =>
        {
            // A tree just east of where the hall goes, its crown over the hall's east side and down into its room.
            for (int y = Base; y < Base + 9; y++) w.Set(28, y, 23, BlockType.Wood);
            for (int y = Base + 2; y < Base + 10; y++)
            for (int z = 19; z <= 27; z++)
            for (int x = 22; x <= 32; x++)
                if (w.Get(x, y, z) == BlockType.Air) w.Set(x, y, z, BlockType.Leaves);
        });
        var hall = Place(sim, "town_hall", 20, 20); // x and z 20..26
        int roofOver(int x, int z) => Enumerable.Range(0, hall.Placed).Count(k => hall.Shape.Blocks[k].X == x - hall.X
            && hall.Shape.Blocks[k].Z == z - hall.Z && hall.Shape.Blocks[k].Y > 1 && !hall.IsGone(k));
        Assert.True(roofOver(24, 23) > 0 && roofOver(23, 23) > 0);
        for (int t = 0; t < 2 * Tps; t++) sim.Step();
        Assert.False(hall.Damaged);
        Assert.Empty(sim.Physics.Falling);

        // Rubble lying in its room, under the roof, is carted out.
        sim.World.Set(24, Base + 1, 23, BlockType.Rubble);
        sim.Step();
        sim.World.Set(24, Base + 1, 23, BlockType.Air);
        for (int t = 0; t < 2 * Tps; t++) sim.Step();
        Assert.False(hall.Damaged);
        Assert.Empty(sim.Physics.Falling);

        // The ground is dug from under its floor, one column of it: the floor there and the roof over it drop.
        int roof = roofOver(23, 23);
        sim.World.Set(23, Base - 1, 23, BlockType.Air);
        sim.Step();
        Assert.True(hall.Damaged);
        Assert.Equal(0, roofOver(23, 23));
        Assert.Equal(roof, Enumerable.Range(0, hall.Placed).Count(k => hall.IsGone(k) && hall.Shape.Blocks[k].Y > 1));
    }

    /// <summary>
    /// A damaged building that grows into its next tier stands whole: what the blows took of the old one is forgotten
    /// with it, and the blows on the new one are counted afresh, by its own blocks.
    /// </summary>
    [Fact]
    public void ABuildingThatGrowsHasForgottenWhatBlowsTookOfTheOldOne()
    {
        var sim = Flat();
        var hall = Place(sim, "town_hall", 4, 4);
        for (int g = 0; g < hall.Stock.Length; g++) hall.Stock[g] = 500;
        var house = Place(sim, "house", 30, 30);
        Batter(sim, house, HitKind.Blow, 40, 32, 20); // from the east
        int byBlows = house.TakenBy(HitKind.Blow);
        Assert.True(byBlows > 0);
        if (!sim.Physics.Settled) ComeDown(sim);

        int worker = sim.SpawnUnit(0, "worker", 28, 36);
        sim.Schedule(sim.Tick, new UpgradeCommand(0, new[] { worker }, house.Id));
        for (int t = 0; t < 200 * Tps && house.Def.Id != "large_house"; t++) sim.Step();
        Assert.Equal("large_house", house.Def.Id);
        Assert.False(house.Damaged);
        Assert.All(Enum.GetValues<HitKind>(), kind => Assert.Equal(0, house.TakenBy(kind)));
        Assert.False(CombatSystem.Broken(house, out _, out _));

        Batter(sim, house, HitKind.Undermine, 24, 32, 10); // a ram at its west foot
        Assert.True(house.Lost > 0);
        Assert.Equal(house.Lost, house.TakenBy(HitKind.Undermine));
        Assert.Equal(0, house.TakenBy(HitKind.Blow));
    }

    private static Building Scratch(Simulation sim, Building b, HitKind kind, int fromX, int fromZ)
    {
        Hit(sim, b, 1, kind, fromX, fromZ);
        return b;
    }

    // --- Blown apart ------------------------------------------------------------------------------------------

    [Fact]
    public void ABlastBlowsABuildingApartUpAndAwayFromTheBlast()
    {
        var sim = Flat();
        var hall = Place(sim, "town_hall", 28, 28); // x and z 28..34
        var was = BlocksOf(sim, hall);
        var w = Fell(sim, hall, HitKind.Blast, 22, 31); // from the west
        Assert.Equal(CollapseStyle.Blown, w.Style);
        var gone = new Dictionary<(int X, int Y, int Z), long>();
        var pieces = new HashSet<int>();
        int thrown = 0;
        ComeDown(sim, () =>
        {
            NoteGone(sim, was, gone);
            foreach (var f in sim.Physics.Falling)
            {
                if (f.Generation > 0 || f.From == null || !pieces.Add(f.Id)) continue;
                // Thrown up, and never back toward the blast; nothing holds it to the building's ground.
                Assert.True(f.VelY > 0, $"a piece starting off at {f.VelY}");
                Assert.True(f.VelX >= 0, $"a piece thrown toward the blast at {f.VelX}");
                Assert.False(f.Penned);
                Assert.Equal(w.Id, f.From.Wreck);
                if (f.VelX > 0) thrown++;
            }
        });
        Assert.True(pieces.Count >= 9, $"{pieces.Count} pieces");
        Assert.True(thrown * 2 >= pieces.Count, $"{thrown} of {pieces.Count} thrown clear");
        // The side nearest the blast goes first, the far side after it, a column a tick; the foot last.
        var above = gone.Where(kv => kv.Key.Y > Base).ToList();
        Assert.True(above.Where(kv => kv.Key.X <= 30).Max(kv => kv.Value) <= above.Where(kv => kv.Key.X >= 34).Min(kv => kv.Value));
        Assert.True(above.Min(kv => kv.Value) < above.Max(kv => kv.Value));
        Assert.True(gone.Where(kv => kv.Key.Y == Base).Min(kv => kv.Value) > above.Max(kv => kv.Value));
        // All of it lies somewhere, much of it beyond the building on the side away from the blast.
        Assert.Equal(0, Standing(sim));
        Assert.Equal(was.Count, Rubble(sim));
        int beyond = Rubble(sim, 35, 0, Size - 1, Size - 1), before = Rubble(sim, 0, 0, 27, Size - 1);
        Assert.True(beyond >= 15, $"{beyond} beyond it");
        Assert.True(beyond > 4 * before, $"{beyond} beyond it, {before} before it");
        Assert.True(Rubble(sim, 28, 28, 34, 34) < was.Count);
    }

    // --- Burnt down -------------------------------------------------------------------------------------------

    [Fact]
    public void ATimberBuildingThatFireBringsDownBurnsFromTheRoofLeavingCharcoal()
    {
        var sim = Flat();
        var house = Place(sim, "house", 20, 20); // planks and thatch: all of it burns
        var was = BlocksOf(sim, house);
        Assert.All(was.Values, t => Assert.True(FireSystem.Flammable(t)));
        var w = Fell(sim, house, HitKind.Fire, 17, 22);
        Assert.Equal(CollapseStyle.Burnt, w.Style);
        var gone = new Dictionary<(int X, int Y, int Z), long>();
        var burnt = new List<BurntBlock>();
        int charred = 0;
        int ticks = ComeDown(sim, () =>
        {
            NoteGone(sim, was, gone);
            burnt.AddRange(sim.Physics.BurntOut);
            foreach (var l in sim.Physics.Landings)
            {
                if (!l.Charred) continue;
                charred++;
                Assert.True(l.Building);
                Assert.True(FireSystem.Flammable(l.Of));
            }
            Assert.All(sim.Physics.Falling, f => Assert.True(f.Penned));
        });
        // Each block that burned away was one of its own, where it stood, and is in no heap.
        Assert.All(burnt, b => Assert.Equal(b.Block, was[(b.X, b.Y, b.Z)]));
        Assert.Equal(burnt.Count, burnt.Select(b => (b.X, b.Y, b.Z)).Distinct().Count());
        // Two blocks in three burn away, the third falls as charcoal: nothing else is left of it.
        int coal = Count(sim, t => t == BlockType.CoalRubble);
        Assert.Equal(coal, Rubble(sim));
        Assert.Equal(was.Count, burnt.Count + coal);
        Assert.InRange(coal, was.Count / 6, was.Count / 2);
        Assert.True(charred > 0);
        Assert.Equal(coal, Rubble(sim, 20, 20, 23, 23)); // on its own ground
        Assert.Equal(0, Standing(sim));
        // From the roof down, a level every eight ticks or so: the top is gone before the foot starts.
        int top = was.Keys.Max(at => at.Y);
        Assert.True(gone.Where(kv => kv.Key.Y == top).Max(kv => kv.Value) < gone.Where(kv => kv.Key.Y == Base).Min(kv => kv.Value));
        Assert.True(gone.Where(kv => kv.Key.Y >= top - 1).Select(kv => kv.Value).Average() < gone.Where(kv => kv.Key.Y is > Base and <= Base + 1).Select(kv => kv.Value).Average());
        Assert.InRange(ticks, 2 * Tps, 5 * Tps); // slower than a cave-in: it burns
    }

    [Fact]
    public void FireLeavesTheStoneOfATimberBuildingAndCavesInOneWithLittleToBurn()
    {
        // Timber on a stone footing under thatch: the stone falls as it is, the rest burns.
        var sim = Flat();
        var house = Place(sim, "large_house", 20, 20);
        var was = BlocksOf(sim, house);
        int stone = was.Values.Count(t => !FireSystem.Flammable(t));
        Assert.True(stone > 0 && stone * 2 < was.Count);
        var w = Fell(sim, house, HitKind.Fire, 17, 23);
        Assert.Equal(CollapseStyle.Burnt, w.Style);
        int burnt = 0;
        ComeDown(sim, () => burnt += sim.Physics.BurntOut.Count);
        int coal = Count(sim, t => t == BlockType.CoalRubble);
        Assert.Equal(stone, Rubble(sim) - coal);
        Assert.Equal(0, Count(sim, t => t == BlockType.WoodRubble));
        Assert.Equal(was.Count, burnt + coal + stone);
        Assert.Equal(Rubble(sim), Rubble(sim, 20, 20, 25, 25));

        // A smelter is stone but for its door: fire that brings it down has nothing to burn, and it caves in.
        var other = Flat();
        var smelter = Place(other, "smelter", 20, 20);
        int blocks = BlocksOf(other, smelter).Count;
        var caved = Fell(other, smelter, HitKind.Fire, 17, 21);
        Assert.Equal(CollapseStyle.CavedIn, caved.Style);
        int burned = 0;
        ComeDown(other, () => burned += other.Physics.BurntOut.Count);
        Assert.Equal(0, burned);
        Assert.Equal(0, Count(other, t => t == BlockType.CoalRubble));
        Assert.Equal(blocks, Rubble(other));
    }

    [Fact]
    public void AForestFireAndLightningBurnABuildingDown()
    {
        // Trees alight hard against a house scorch it: fire is what hurt it, and what brings it down.
        var sim = Flat();
        var house = Place(sim, "house", 22, 18);
        TestWorlds.Tree(sim.World, 20, 20, 5);
        for (int y = Ground + 1; y <= Ground + 7; y++)
        for (int dz = -2; dz <= 2; dz++)
        for (int dx = -2; dx <= 2; dx++)
            sim.Fire.Ignite(20 + dx, y, 20 + dz, 0);
        for (int t = 0; t < 30 * Tps && house.LastHurt < 0; t++) sim.Step();
        Assert.True(house.LastHurt >= 0, "the fire never scorched it");
        Assert.Equal(HitKind.Fire, house.LastHitKind);

        // Lightning: each bolt on it is fire too, and the fourth brings a house down burning.
        var storm = Flat();
        var struck = Place(storm, "house", 30, 30);
        for (int bolt = 0; bolt < 6 && storm.Buildings.Get(struck.Id) != null; bolt++)
        {
            storm.Schedule(storm.Tick, new SandboxLightningCommand(0, 31, 31));
            storm.Run(2);
            if (storm.Buildings.Get(struck.Id) != null) Assert.Equal(HitKind.Fire, struck.LastHitKind);
        }
        Assert.Null(storm.Buildings.Get(struck.Id));
        Assert.Equal(1, storm.Physics.Collapses[(int)CollapseStyle.Burnt]);
        ComeDown(storm);
    }

    [Fact]
    public void RaidersWhoBurnAStorehouseBurnItDownFromItsOwnMiddle()
    {
        var sim = Flat();
        var store = Place(sim, "storehouse", 10, 10);
        var ids = new[] { sim.SpawnUnit(1, "spearman", 20, 12), sim.SpawnUnit(1, "rider", 21, 12) };
        sim.Schedule(sim.Tick, new BurnCommand(1, ids, store.Id));
        for (int t = 0; t < 60 * Tps && sim.Buildings.Get(store.Id) != null; t++) sim.Step();
        Assert.Null(sim.Buildings.Get(store.Id));
        var w = Assert.Single(sim.Physics.Wrecks);
        Assert.Equal(CollapseStyle.Burnt, w.Style);
        Assert.Equal(HitKind.Fire, w.Cause);
        Assert.Equal(1, w.By);
        Assert.Equal((10 * 2 + 5, 10 * 2 + 5), (w.FromX2, w.FromZ2)); // no blow brought it down: its own middle
        int hp = ids.Sum(id => Hp(sim, id));
        ComeDown(sim);
        Assert.Equal(hp, ids.Sum(id => Hp(sim, id))); // they stand beside it unhurt
        Assert.True(Count(sim, t => t == BlockType.CoalRubble) > 0);
        Assert.Equal(Rubble(sim), Rubble(sim, 10, 10, 14, 14));
    }

    // --- Flattened, and slumping ------------------------------------------------------------------------------

    [Fact]
    public void AGreatWeightFlattensABuildingAtOnce()
    {
        var sim = Flat();
        var hall = Place(sim, "town_hall", 20, 20);
        int blocks = BlocksOf(sim, hall).Count;
        var w = Fell(sim, hall, HitKind.Crush, 17, 23);
        Assert.Equal(CollapseStyle.Flattened, w.Style);
        Assert.Equal(1 + PhysicsSystem.StumpDelay, w.Ends - w.Started);
        var pieces = new HashSet<int>();
        int landed = 0, ticks = 0;
        ticks = ComeDown(sim, () =>
        {
            ticks++;
            Assert.Empty(sim.Physics.Toppling);
            // All of it above its foot lets go on the first tick: nothing waits its turn.
            if (ticks == 1) Assert.Equal(0, Count(sim, BlockInfo.IsBuilt, 20, 20, 26, 26, Base + 1));
            landed += sim.Physics.Landings.Count(l => l.Building);
            foreach (var f in sim.Physics.Falling)
            {
                if (f.Generation > 0 || f.From == null || !pieces.Add(f.Id)) continue;
                Assert.True(f.VelY <= -PhysicsSystem.FlattenSpeed, $"a piece starting off at {f.VelY}"); // driven down
                Assert.True(f.Penned);
            }
        });
        // What had something under it came down as it let go; the roof over the room was driven down after it.
        Assert.NotEmpty(pieces);
        Assert.True(landed >= 9, $"{landed} pieces landed");
        Assert.True(ticks <= Tps, $"{ticks} ticks");
        Assert.Equal(blocks, Rubble(sim, 20, 20, 26, 26));
        Assert.Equal(blocks, Rubble(sim));

        // The same hall hacked down takes three times as long or more.
        var other = Flat();
        Fell(other, Place(other, "town_hall", 20, 20), HitKind.Blow, 17, 23);
        Assert.True(ComeDown(other) >= 3 * ticks);
    }

    [Fact]
    public void AMoundSlumpsFromTheTopDown()
    {
        var sim = Flat();
        var mound = Place(sim, "brood_chamber", 20, 20);
        Assert.True(mound.Shape.Mound);
        var was = BlocksOf(sim, mound);
        var w = Fell(sim, mound, HitKind.Blow, 17, 22);
        Assert.Equal(CollapseStyle.Slumped, w.Style);
        var gone = new Dictionary<(int X, int Y, int Z), long>();
        ComeDown(sim, () =>
        {
            NoteGone(sim, was, gone);
            Assert.Empty(sim.Physics.Toppling);
            Assert.All(sim.Physics.Falling, f => Assert.True(f.Penned));
        });
        // A level at a time: all of each level has let go before any of the level under it.
        int top = was.Keys.Max(at => at.Y);
        Assert.True(top >= Base + 3);
        for (int y = top; y > Base; y--)
        {
            var level = gone.Where(kv => kv.Key.Y == y).Select(kv => kv.Value).ToList();
            var under = gone.Where(kv => kv.Key.Y == y - 1).Select(kv => kv.Value).ToList();
            if (level.Count == 0 || under.Count == 0) continue;
            Assert.True(level.Max() <= under.Min(), $"level {y} went by {level.Max()}, the one under it from {under.Min()}");
            if (y - 1 > Base) Assert.InRange(under.Min() - level.Min(), 1, PhysicsSystem.SlumpTicks + 2);
        }
        Assert.Equal(was.Count, Rubble(sim, mound.X, mound.Z, mound.MaxX, mound.MaxZ));
        Assert.Equal(was.Count, Rubble(sim));
    }

    [Fact]
    public void ABuildingTooSmallToCaveInSlumpsAndALowOneTurnsToRubbleWhereItStands()
    {
        var sim = Flat();
        var post = Place(sim, "listening_post", 20, 20); // two columns by two
        int blocks = BlocksOf(sim, post).Count;
        var w = Fell(sim, post, HitKind.Blow, 17, 20);
        Assert.Equal(CollapseStyle.Slumped, w.Style);
        ComeDown(sim, () => Assert.Empty(sim.Physics.Toppling));
        Assert.Equal(blocks, Rubble(sim, 20, 20, 21, 21));

        // A well is one level: nothing of it falls at all, whatever brought it down.
        foreach (var kind in new[] { HitKind.Blow, HitKind.Blast, HitKind.Crush, HitKind.Fire })
        {
            var other = Flat();
            var well = Place(other, "well", 30, 30);
            var low = Fell(other, well, kind, 27, 30);
            Assert.Equal(CollapseStyle.Slumped, low.Style);
            Assert.Equal(1 + PhysicsSystem.StumpDelay, low.Ends - low.Started);
            ComeDown(other, () => Assert.Empty(other.Physics.Falling));
            Assert.Equal(4, Rubble(other, 30, 30, 31, 31));
            Assert.Equal(4, Rubble(other));
            for (int z = 30; z <= 31; z++)
            for (int x = 30; x <= 31; x++)
                Assert.True(BlockInfo.IsRubble(other.World.Get(x, Base, z)));
        }
    }

    // --- Towers going over ------------------------------------------------------------------------------------

    [Theory]
    [InlineData(20, 30, 1, 0)] // struck from the west: over to the east
    [InlineData(40, 30, -1, 0)]
    [InlineData(30, 20, 0, 1)]
    [InlineData(30, 40, 0, -1)]
    [InlineData(18, 27, 1, 0)] // from the west and a little north: the way that is more
    [InlineData(27, 18, 0, 1)]
    [InlineData(41, 33, -1, 0)]
    public void ATowerGoesOverWholeAwayFromTheBlowAndBreaksUpWhereItLands(int fromX, int fromZ, int dx, int dz)
    {
        var sim = Flat();
        var tower = Place(sim, "stone_tower", 28, 28); // x and z 28..32, nine levels
        var was = BlocksOf(sim, tower);
        var w = Fell(sim, tower, HitKind.Blow, fromX, fromZ);
        Assert.Equal(CollapseStyle.Toppled, w.Style);
        Assert.Equal((0, 0), (w.DirX, w.DirZ)); // not yet going
        sim.Step();
        Assert.Equal((dx, dz), (w.DirX, w.DirZ));
        var t = Assert.Single(sim.Physics.Toppling);
        // All of it from a quarter of the way up, as one heavy piece, turning about the foot of its face on that side.
        int hinge = Base + 9 / 4, levels = 9 - 9 / 4;
        Assert.Equal(w.Id, t.Wreck);
        Assert.True(t.Heavy);
        Assert.False(t.Penned);
        Assert.Equal((dx, dz), (t.DirX, t.DirZ));
        Assert.Equal(25 * levels, t.Blocks.Count);
        Assert.Equal(hinge, t.Blocks.Min(b => b.Y));
        Assert.Equal(hinge, t.Level);
        Assert.Equal(dx > 0 || dz > 0 ? 33 : 28, t.Plane);
        Assert.Equal(PhysicsSystem.TowerTicks + PhysicsSystem.TicksPerLevel * levels, t.Ticks);
        Assert.Equal(w.Source, t.From);
        // Where it will lie: as far out from its foot as it is high, as wide as it is.
        var strip = dx > 0 ? (33, 28, 33 + levels - 1, 32) : dx < 0 ? (28 - levels, 28, 27, 32) : dz > 0 ? (28, 33, 32, 33 + levels - 1) : (28, 28 - levels, 32, 27);
        Assert.Equal(strip, (t.LandX0, t.LandZ0, t.LandX1, t.LandZ1));
        Assert.Equal(Base, t.LandY);
        // Its lane: from where it stands to there and further on the way it falls, a column wider each side.
        const int margin = PhysicsSystem.LaneMargin, ahead = PhysicsSystem.LaneAhead;
        var lane = dx > 0 ? (28, 28 - margin, 33 + levels - 1 + ahead, 32 + margin) : dx < 0 ? (28 - levels - ahead, 28 - margin, 32, 32 + margin)
            : dz > 0 ? (28 - margin, 28, 32 + margin, 33 + levels - 1 + ahead) : (28 - margin, 28 - levels - ahead, 32 + margin, 32);
        Assert.Equal(lane, (t.LaneX0, t.LaneZ0, t.LaneX1, t.LaneZ1));
        // Its blocks are out of the world while it turns; what is under it still stands.
        Assert.All(t.Blocks, b => Assert.Equal(BlockType.Air, sim.World.Get(b.X, b.Y, b.Z)));
        Assert.Equal(was.Count - t.Blocks.Count, Standing(sim));

        var smashes = new List<Smash>();
        int flying = 0;
        ComeDown(sim, () =>
        {
            smashes.AddRange(sim.Physics.Smashes);
            // The pieces it breaks into fly on, and bounce, but never out of the lane.
            foreach (var f in sim.Physics.Falling)
            {
                if (!f.Lane) continue;
                flying++;
                Assert.True(f.Toppled && f.Wrecks && f.Penned);
                Assert.Equal(lane, (f.PenX0, f.PenZ0, f.PenX1, f.PenZ1));
                Assert.Equal((dx, dz), (f.TiltX, f.TiltZ));
                Assert.All(f.Blocks, b => Assert.True(b.X + f.OffX >= lane.Item1 && b.X + f.OffX <= lane.Item3 && b.Z + f.OffZ >= lane.Item2 && b.Z + f.OffZ <= lane.Item4,
                    $"a piece at {b.X + f.OffX}, {b.Z + f.OffZ}, out of the lane"));
            }
        });
        Assert.True(flying > 0);
        // Nothing in its way: it came all the way round, and broke up as it lay.
        var smash = Assert.Single(smashes);
        Assert.Equal(t.Id, smash.Piece);
        Assert.True(smash.Heavy);
        Assert.Equal((dx, dz), (smash.DirX, smash.DirZ));
        Assert.Equal(PhysicsSystem.FullTurn, smash.Turn);
        Assert.Equal((t.Blocks.Count, levels, 5), (smash.Blocks, smash.Length, smash.Width));
        Assert.Equal(BlockType.Rampart, smash.Of);
        Assert.Equal((t.Plane, t.Level), (smash.Plane, smash.Level));
        Assert.Equal(1, sim.Physics.Toppled);
        Assert.Equal(1, sim.Physics.Collapses[(int)CollapseStyle.Toppled]);
        // All of it lies as rubble: what stood under the hinge on its own ground, the rest in the lane, but for
        // what slid off the heap there (a few columns at most), and none of it back toward the blow.
        Assert.Equal(0, Standing(sim));
        Assert.Equal(was.Count, Rubble(sim));
        Assert.Equal(25 * (9 / 4), Rubble(sim, 28, 28, 32, 32));
        int inLane = Rubble(sim, lane.Item1, lane.Item2, lane.Item3, lane.Item4) - Rubble(sim, 28, 28, 32, 32);
        Assert.True(inLane * 10 >= t.Blocks.Count * 9, $"{inLane} of {t.Blocks.Count} in the lane");
        const int slid = PhysicsSystem.MaxSlides;
        Assert.Equal(was.Count, Rubble(sim, lane.Item1 - slid, lane.Item2 - slid, lane.Item3 + slid, lane.Item4 + slid));
        // Most of it where the tower lay down, the rest thrown on past its top.
        Assert.True(Rubble(sim, strip.Item1, strip.Item2, strip.Item3, strip.Item4) * 2 > t.Blocks.Count);
        int back = dx > 0 ? Rubble(sim, 0, 0, 27, Size - 1) : dx < 0 ? Rubble(sim, 33, 0, Size - 1, Size - 1) : dz > 0 ? Rubble(sim, 0, 0, Size - 1, 27) : Rubble(sim, 0, 33, Size - 1, Size - 1);
        Assert.Equal(0, back);
    }

    [Fact]
    public void ATowerGoesOverSlowlyAtFirstAndThenFast()
    {
        const int ticks = 38;
        Assert.Equal(0, PhysicsSystem.TurnAt(0, ticks));
        Assert.Equal(0, PhysicsSystem.TurnAt(-3, ticks));
        Assert.Equal(PhysicsSystem.FullTurn, PhysicsSystem.TurnAt(ticks, ticks));
        Assert.Equal(PhysicsSystem.FullTurn, PhysicsSystem.TurnAt(ticks + 5, ticks));
        int step = 0;
        for (int age = 1; age <= ticks; age++)
        {
            int now = PhysicsSystem.TurnAt(age, ticks) - PhysicsSystem.TurnAt(age - 1, ticks);
            Assert.True(now >= step, $"it slowed at {age}"); // faster and faster
            step = now;
        }
        // Halfway through its time it is not a fifth of the way over.
        Assert.InRange(PhysicsSystem.TurnAt(ticks / 2, ticks), PhysicsSystem.FullTurn / 8, PhysicsSystem.FullTurn / 5);

        // A falling tower follows that, tick for tick, and remembers where it was a tick ago.
        var sim = Flat();
        Fell(sim, Place(sim, "stone_tower", 28, 28), HitKind.Blow, 20, 30);
        sim.Step();
        var t = Assert.Single(sim.Physics.Toppling);
        Assert.Equal(ticks, t.Ticks);
        int before = t.Turn, seen = 0;
        while (sim.Physics.Toppling.Count > 0)
        {
            sim.Step();
            if (sim.Physics.Toppling.Count == 0) break;
            Assert.Equal(PhysicsSystem.TurnAt((int)(sim.Tick - 1 - t.Started), t.Ticks), t.Turn);
            Assert.Equal(before, t.PrevTurn);
            before = t.Turn;
            seen++;
        }
        Assert.Equal(ticks - 1, seen); // turning for every tick of its time but the last, when it lands
    }

    [Theory]
    [InlineData("watchtower", HitKind.Blast)]
    [InlineData("watchtower", HitKind.Undermine)]
    [InlineData("stone_tower", HitKind.Fire)] // stone does not burn: it goes over like any other
    [InlineData("stone_tower", HitKind.Crush)]
    [InlineData("lightning_rod", HitKind.Blow)] // anything twice as high as it is wide
    public void AnythingTallGoesOverWhateverBroughtItDown(string def, HitKind kind)
    {
        var sim = Flat();
        var b = Place(sim, def, 28, 28);
        int blocks = BlocksOf(sim, b).Count;
        var w = Fell(sim, b, kind, 20, 28 + b.Def.SizeZ / 2);
        Assert.Equal(CollapseStyle.Toppled, w.Style);
        sim.Step();
        var t = Assert.Single(sim.Physics.Toppling);
        Assert.Equal((1, 0), (t.DirX, t.DirZ));
        Assert.Equal(t.Blocks.Count >= PhysicsSystem.HeavyBlocks, t.Heavy);
        Assert.Equal(def != "lightning_rod", t.Heavy); // a pole is no weight to speak of
        ComeDown(sim);
        Assert.Equal(blocks, Rubble(sim));
        Assert.True(Rubble(sim, b.MaxX + 1, 0, Size - 1, Size - 1) * 2 > blocks);

        // But a timber tower that fire brings down burns down where it stands.
        if (def != "watchtower") return;
        var other = Flat();
        var burnt = Fell(other, Place(other, def, 28, 28), HitKind.Fire, 20, 29);
        Assert.Equal(CollapseStyle.Burnt, burnt.Style);
        ComeDown(other, () => Assert.Empty(other.Physics.Toppling));
        Assert.Equal(Rubble(other), Rubble(other, 28, 28, 30, 30));
    }

    [Fact]
    public void ATowerWithNoRoomToGoOverAwayFromTheBlowGoesToOneSideOrBackAndHemmedInSlumps()
    {
        // Rock as high as the tower, hard against it, on the sides named.
        static Action<VoxelWorld> Rock(bool east, bool north, bool south, bool west) => w =>
        {
            if (east) TestWorlds.Box(w, 33, Base, 28, 33, Base + 10, 32, BlockType.Stone);
            if (west) TestWorlds.Box(w, 27, Base, 28, 27, Base + 10, 32, BlockType.Stone);
            if (north) TestWorlds.Box(w, 28, Base, 27, 32, Base + 10, 27, BlockType.Stone);
            if (south) TestWorlds.Box(w, 28, Base, 33, 32, Base + 10, 33, BlockType.Stone);
        };
        (Simulation Sim, Wreck Wreck, int Blocks) Go(Action<VoxelWorld> land)
        {
            var sim = Flat(land: land);
            var tower = Place(sim, "stone_tower", 28, 28);
            int blocks = BlocksOf(sim, tower).Count;
            var w = Fell(sim, tower, HitKind.Blow, 20, 30); // from the west: it would go east
            sim.Step();
            return (sim, w, blocks);
        }

        // The east shut: to one side or the other.
        var (sim1, w1, _) = Go(Rock(east: true, north: false, south: false, west: false));
        Assert.Equal(CollapseStyle.Toppled, w1.Style);
        Assert.Equal(0, w1.DirX);
        Assert.Equal(1, Math.Abs(w1.DirZ));
        Assert.Equal((0, w1.DirZ), (Assert.Single(sim1.Physics.Toppling).DirX, sim1.Physics.Toppling[0].DirZ));

        // The east and one side shut: the other side.
        var (_, w2, _) = Go(Rock(east: true, north: true, south: false, west: false));
        Assert.Equal((0, 1), (w2.DirX, w2.DirZ));
        var (_, w3, _) = Go(Rock(east: true, north: false, south: true, west: false));
        Assert.Equal((0, -1), (w3.DirX, w3.DirZ));

        // Only the way back open: back toward the blow.
        var (sim4, w4, blocks4) = Go(Rock(east: true, north: true, south: true, west: false));
        Assert.Equal((-1, 0), (w4.DirX, w4.DirZ));
        ComeDown(sim4);
        Assert.Equal(blocks4, Rubble(sim4));
        Assert.True(Rubble(sim4, 0, 0, 27, Size - 1) > blocks4 / 2);

        // Shut in on every side: it slumps where it stands, onto its own ground.
        var (sim5, w5, blocks5) = Go(Rock(east: true, north: true, south: true, west: true));
        Assert.Equal(CollapseStyle.Slumped, w5.Style);
        Assert.Equal((0, 0), (w5.DirX, w5.DirZ));
        Assert.Empty(sim5.Physics.Toppling);
        ComeDown(sim5, () => Assert.Empty(sim5.Physics.Toppling));
        Assert.Equal(0, sim5.Physics.Toppled);
        Assert.Equal(blocks5, Rubble(sim5, 28, 28, 32, 32));
        Assert.Equal(blocks5, Rubble(sim5));
    }

    [Fact]
    public void ATowerStruckFromItsOwnMiddleGoesOverOneWayTheSameEveryTime()
    {
        (int, int) Way(ulong seed)
        {
            var sim = Flat(seed);
            var w = Fell(sim, Place(sim, "stone_tower", 28, 28), HitKind.Blow, 30, 30); // its middle column
            Assert.Equal((28 * 2 + 5, 28 * 2 + 5), (w.FromX2, w.FromZ2));
            sim.Step();
            Assert.Single(sim.Physics.Toppling);
            return (w.DirX, w.DirZ);
        }
        var way = Way(1);
        Assert.Equal(1, Math.Abs(way.Item1) + Math.Abs(way.Item2)); // one of the four sides
        Assert.Equal(way, Way(1));
        // Not always the same side: other matches send it other ways.
        Assert.Contains(Enumerable.Range(2, 12).Select(seed => Way((ulong)seed)), other => other != way);
    }

    [Theory]
    [InlineData(0)] // the tower's own side
    [InlineData(1)] // those who brought it down
    public void AFallingTowerCrushesThoseWhoHoldTheirGroundUnderItAndTheRestStepOut(int owner)
    {
        var sim = Flat();
        var tower = Place(sim, "stone_tower", 28, 28); // it will lie on x 33..39, z 28..32
        // Soldiers holding their ground where it will land, and others standing free beside them.
        var holding = new[] { sim.SpawnUnit(owner, "spearman", 35, 29), sim.SpawnUnit(owner, "spearman", 36, 30), sim.SpawnUnit(owner, "spearman", 37, 31) };
        // Free soldiers in its lane: under where it will lie, beside that, past where its top will come down, and
        // hard against the side of its foot.
        var free = new[]
        {
            sim.SpawnUnit(owner, "spearman", 35, 31), sim.SpawnUnit(owner, "spearman", 36, 28), sim.SpawnUnit(owner, "spearman", 37, 29),
            sim.SpawnUnit(owner, "spearman", 34, 27), sim.SpawnUnit(owner, "spearman", 38, 33), sim.SpawnUnit(owner, "spearman", 42, 30),
            sim.SpawnUnit(owner, "spearman", 30, 27), sim.SpawnUnit(owner, "spearman", 31, 33), sim.SpawnUnit(owner, "archer", 38, 32),
        };
        // Out of its lane: a column past each side of it and past its end, and behind the tower, where the blow came from.
        var clear = new[]
        {
            sim.SpawnUnit(owner, "spearman", 36, 26), sim.SpawnUnit(owner, "spearman", 39, 34), sim.SpawnUnit(owner, "spearman", 44, 30),
            sim.SpawnUnit(owner, "spearman", 27, 30), sim.SpawnUnit(owner, "spearman", 27, 28), sim.SpawnUnit(owner, "spearman", 29, 34),
        };
        sim.Schedule(sim.Tick, new StanceCommand(owner, holding, UnitStance.Hold));
        sim.Step();
        int hp = sim.Content.Unit("spearman").MaxHp, archerHp = sim.Content.Unit("archer").MaxHp;
        Fell(sim, tower, HitKind.Blow, 20, 30);
        sim.Step();
        var t = Assert.Single(sim.Physics.Toppling);
        Assert.Equal((28, 27, 39 + PhysicsSystem.LaneAhead, 33), (t.LaneX0, t.LaneZ0, t.LaneX1, t.LaneZ1));
        (int X, int Z) At(int id) => Index(sim, id) is var i && i >= 0 ? (sim.Units.X[i].FloorToInt(), sim.Units.Z[i].FloorToInt()) : (-1, -1);
        bool InLane(int id) => At(id) is var (x, z) && x >= t.LaneX0 && x <= t.LaneX1 && z >= t.LaneZ0 && z <= t.LaneZ1;
        Assert.All(holding.Concat(free), id => Assert.True(InLane(id)));
        Assert.All(clear, id => Assert.False(InLane(id)));
        var stood = clear.ToDictionary(id => id, At);
        bool landed = false;
        ComeDown(sim, () =>
        {
            if (landed || sim.Physics.Smashes.Count == 0) return;
            landed = true;
            // As it breaks up over them: those free to have stepped out sideways, to the first column past the lane; the
            // rest stand where they stood, and so do those it was never going to reach.
            Assert.All(free, id => Assert.True(At(id).Z == t.LaneZ0 - 1 || At(id).Z == t.LaneZ1 + 1, $"a free soldier at {At(id)}"));
            Assert.All(holding, id => Assert.True(InLane(id), "a soldier holding its ground left it"));
            Assert.All(clear, id => Assert.Equal(stood[id], At(id)));
        });
        Assert.True(landed);
        Assert.Equal(free.Length, sim.Combat.TowerDodges);
        // Out of the lane is out of its way: not one piece of it lands on them.
        Assert.All(free.Take(8), id => Assert.Equal(hp, Hp(sim, id)));
        Assert.Equal(archerHp, Hp(sim, free[8]));
        Assert.All(clear, id => Assert.Equal(hp, Hp(sim, id)));
        // Crushed: each of the others took a tower's weight, which is more than falling rubble's.
        Assert.True(PhysicsSystem.ToppleCrush > PhysicsSystem.CrushDamage);
        Assert.All(holding, id => Assert.True(Hp(sim, id) <= hp - PhysicsSystem.ToppleCrush, $"left with {Hp(sim, id)} of {hp}"));
    }

    [Fact]
    public void ThoseStandingOnATowerGoOverWithIt()
    {
        var sim = Flat();
        var tower = Place(sim, "stone_tower", 28, 28);
        int top = tower.Y + 9; // where those posted on it stand
        var up = new[] { sim.SpawnUnit(0, "archer", 29, 29, top), sim.SpawnUnit(0, "archer", 31, 30, top) };
        int below = sim.SpawnUnit(0, "archer", 27, 30); // at its foot, on the side the blow comes from
        int hp = sim.Content.Unit("archer").MaxHp;
        Assert.All(up, id => Assert.Equal(top, sim.Units.Y[Index(sim, id)]));
        Fell(sim, tower, HitKind.Blow, 20, 30);
        Assert.Equal(0, sim.Physics.Riders);
        sim.Step(); // it starts to go
        Assert.Equal(2, sim.Physics.Riders);
        Assert.All(up, id => Assert.True(Hp(sim, id) <= Math.Max(0, hp - PhysicsSystem.RideFall), $"left with {Hp(sim, id)} of {hp}"));
        ComeDown(sim);
        Assert.Equal(2, sim.Physics.Riders); // once each
        Assert.Equal(hp, Hp(sim, below));
    }

    [Fact]
    public void WhatLiesLooseOnATowerGoesOverWithIt()
    {
        var sim = Flat();
        var tower = Place(sim, "stone_tower", 28, 28); // x and z 28..32, its top at Base + 8
        int blocks = BlocksOf(sim, tower).Count;
        // Rubble lying on its roof (as the blocks knocked out of a tower in a fight lie on what is left of it): two
        // heaped at its east edge, one at its west.
        var loose = new[] { (32, Base + 9, 30), (32, Base + 10, 30), (28, Base + 9, 29) };
        foreach (var (x, y, z) in loose) sim.World.Set(x, y, z, BlockType.StoneRubble);
        sim.Step();
        Assert.All(loose, c => Assert.Equal(BlockType.StoneRubble, sim.World.Get(c.Item1, c.Item2, c.Item3)));

        // Struck from the east it goes over to the west: its east edge rises as it turns, under what lies on it.
        var w = Fell(sim, tower, HitKind.Blow, 40, 30);
        sim.Step();
        Assert.Equal((-1, 0), (w.DirX, w.DirZ));
        var t = Assert.Single(sim.Physics.Toppling);
        // The rubble is part of the piece, and gone from where it lay.
        int levels = 9 - 9 / 4;
        Assert.Equal(25 * levels + loose.Length, t.Blocks.Count);
        Assert.All(loose, c => Assert.Contains(t.Blocks, b => (b.X, b.Y, b.Z) == c && b.Block == BlockType.StoneRubble));
        Assert.All(loose, c => Assert.Equal(BlockType.Air, sim.World.Get(c.Item1, c.Item2, c.Item3)));
        // The tower turns about the same line as one with nothing on it, and nothing stops it: all the way over.
        Assert.Equal((28, Base + 9 / 4), (t.Plane, t.Level));
        var smashes = new List<Smash>();
        ComeDown(sim, () => smashes.AddRange(sim.Physics.Smashes));
        var smash = Assert.Single(smashes);
        Assert.Equal(PhysicsSystem.FullTurn, smash.Turn);
        Assert.Equal(t.Blocks.Count, smash.Blocks);
        // All of it lies as rubble, what lay on it too; none of that where the tower stood.
        Assert.Equal(0, Standing(sim));
        Assert.Equal(blocks + loose.Length, Rubble(sim));
        Assert.Equal(25 * (9 / 4), Rubble(sim, 28, 28, 32, 32));
    }

    [Fact]
    public void ATowerGoesOverThroughLooseRubbleAndBreaksUpOnAHeapOfIt()
    {
        // Rubble heaped against its east face, a block thick and five high: two levels over the line the tower turns about.
        var sim = Flat();
        var tower = Place(sim, "stone_tower", 28, 28); // x and z 28..32
        int blocks = BlocksOf(sim, tower).Count;
        var bank = new List<(int X, int Y, int Z)>();
        for (int z = 28; z <= 32; z++)
        for (int y = Base; y < Base + 5; y++)
            bank.Add((33, y, z));
        foreach (var (x, y, z) in bank) sim.World.Set(x, y, z, BlockType.StoneRubble);
        sim.Step();
        // Struck from the west it goes east all the same, through the bank and all the way over: loose rubble does
        // not hem a tower in, nor stop it.
        var w = Fell(sim, tower, HitKind.Blow, 20, 30);
        sim.Step();
        Assert.Equal((1, 0), (w.DirX, w.DirZ));
        var smashes = new List<Smash>();
        ComeDown(sim, () => smashes.AddRange(sim.Physics.Smashes));
        Assert.Equal(PhysicsSystem.FullTurn, Assert.Single(smashes).Turn);
        // The bank lies where it lay, under what came down on it.
        Assert.All(bank, c => Assert.True(BlockInfo.IsRubble(sim.World.Get(c.X, c.Y, c.Z))));
        Assert.Equal(blocks + bank.Count, Rubble(sim));
        Assert.Equal(0, Standing(sim));

        // A heap of it as long as the tower is high, five deep: the tower comes down into it and breaks up there, short
        // of lying flat, once a quarter of it is in the heap.
        var other = Flat();
        var second = Place(other, "stone_tower", 28, 28);
        for (int z = 28; z <= 32; z++)
        for (int x = 33; x <= 39; x++)
        for (int y = Base; y < Base + 5; y++)
            other.World.Set(x, y, z, BlockType.StoneRubble);
        other.Step();
        var onto = Fell(other, second, HitKind.Blow, 20, 30);
        other.Step();
        Assert.Equal((1, 0), (onto.DirX, onto.DirZ));
        var t = Assert.Single(other.Physics.Toppling);
        int most = 0;
        smashes.Clear();
        ComeDown(other, () =>
        {
            smashes.AddRange(other.Physics.Smashes);
            if (other.Physics.Toppling.Contains(t)) most = Math.Max(most, t.Turn);
        });
        var smash = Assert.Single(smashes);
        Assert.InRange(smash.Turn, PhysicsSystem.ClearTurn, PhysicsSystem.FullTurn - 1);
        Assert.True(smash.Turn >= most);
        Assert.Equal(blocks + 7 * 5 * 5, Rubble(other));
        Assert.Equal(0, Standing(other));
    }

    /// <summary>
    /// A tower brought down in a real fight goes all the way over. Hacked at, rammed or shot at, it is knocked to
    /// pieces block by block before it goes: rubble of its own lies on what is left of it, and the blocks the last
    /// blows knocked out are still in the air as it starts to go, and land in its way. Neither stops it. (They used
    /// to: a tower that soldiers or engines had brought down broke up where it stood after a few degrees, and only
    /// one felled at a single blow ever went over.)
    /// </summary>
    [Theory]
    [InlineData("watchtower", "spearman", 8, "", 0)]
    [InlineData("stone_tower", "spearman", 6, "battering_ram", 2)]
    [InlineData("stone_tower", "spearman", 6, "catapult", 2)]
    [InlineData("great_tower", "knight", 8, "catapult", 4)]
    public void ATowerBroughtDownInARealFightGoesAllTheWayOver(string def, string unit, int count, string engine, int engines)
    {
        var sim = Flat();
        var tower = Place(sim, def, 24, 28, owner: 1);
        var ids = Enumerable.Range(0, count).Select(k => sim.SpawnUnit(0, unit, tower.MaxX + 3, tower.Z + k % (tower.MaxZ - tower.Z + 1))).ToList();
        for (int k = 0; k < engines; k++) ids.Add(sim.SpawnUnit(0, engine, tower.MaxX + (engine == "catapult" ? 12 : 4), tower.Z + 2 * k));
        sim.Schedule(sim.Tick, new AttackBuildingCommand(0, ids.ToArray(), tower.Id));

        var went = new Dictionary<int, TopplingSection>();
        var smashes = new List<Smash>();
        bool hacked = false;
        for (int t = 0; t < 20 * 60 * Tps && (sim.Buildings.Get(tower.Id) != null || !sim.Physics.Settled); t++)
        {
            sim.Step();
            // It is taken apart before it falls: this is no tower felled whole at a blow.
            if (sim.Buildings.Get(tower.Id) != null && tower.Lost * 8 >= tower.Built) hacked = true;
            foreach (var p in sim.Physics.Toppling)
                if (!p.Penned) went[p.Id] = p;
            smashes.AddRange(sim.Physics.Smashes);
        }
        Assert.Null(sim.Buildings.Get(tower.Id));
        Assert.True(hacked, "it was not knocked to pieces first");
        var w = sim.Physics.Wrecks.Count > 0 ? sim.Physics.Wrecks[^1] : null;
        Assert.Null(w); // all of it is down
        var piece = Assert.Single(went.Values);
        var smash = Assert.Single(smashes, m => m.Piece == piece.Id);
        Assert.Equal(PhysicsSystem.FullTurn, smash.Turn);
        Assert.Equal(0, Standing(sim, tower.X, tower.Z, tower.MaxX, tower.MaxZ));
    }

    [Fact]
    public void ABuildingCutFromUnderWhoseWallByTheBreachIsAlreadyOutDoesNotWaitForIt()
    {
        var sim = Flat();
        var hall = Place(sim, "town_hall", 20, 20); // x and z 20..26
        int EastWall() => Count(sim, BlockInfo.IsBuilt, 26, 20, 26, 26, Base + 1);
        Assert.True(EastWall() > 0);
        // Rams at its east wall until nothing of that wall stands: each block they knock out of its foot brings down
        // the wall over it.
        for (int hits = 0; EastWall() > 0; hits++)
        {
            Assert.True(hits < 400, "its east wall never went");
            Hit(sim, hall, 100, HitKind.Undermine, 32, 23);
            Assert.Same(hall, sim.Buildings.Get(hall.Id));
        }
        ComeDown(sim);
        Assert.Equal(HitKind.Undermine, CombatSystem.MainHurt(hall));

        // One more brings it down, cut from under; there is no wall by the breach left to go first, and the roof
        // comes down at once (a whole one waits UndercutLead for its wall: see the test above).
        var w = Fell(sim, hall, HitKind.Undermine, 32, 23);
        Assert.Equal(CollapseStyle.CavedIn, w.Style);
        Assert.Equal(HitKind.Undermine, w.Cause);
        long firstPiece = -1;
        var walls = WallsOf(sim, () =>
        {
            if (firstPiece < 0 && sim.Physics.Falling.Count > 0) firstPiece = sim.Tick;
        });
        Assert.True(firstPiece >= 0, "nothing of its roof fell");
        Assert.True(firstPiece - w.Started <= 3, $"the roof went after {firstPiece - w.Started} ticks");
        // No wall folds in from the east: the three others do, after the roof has begun to go.
        Assert.DoesNotContain(walls, p => p.DirX < 0);
        Assert.Equal(3, walls.Select(p => (p.DirX, p.DirZ)).Distinct().Count());
        Assert.True(walls.Min(p => p.Started) >= w.Started + PhysicsSystem.PanelDelay);
        Assert.Equal(0, Standing(sim));
    }

    [Fact]
    public void AFallingTowerWrecksWhatItLandsOnAndThatFallsFlattened()
    {
        var sim = Flat();
        var tower = Place(sim, "stone_tower", 20, 28); // it will lie on x 25..31, z 28..32
        var house = Place(sim, "house", 27, 28);
        var far = Place(sim, "house", 40, 28); // beyond its reach
        int towerBlocks = BlocksOf(sim, tower).Count, houseBlocks = BlocksOf(sim, house).Count;
        Fell(sim, tower, HitKind.Blow, 12, 30);
        var smashes = new List<Smash>();
        long houseFell = -1;
        ComeDown(sim, () =>
        {
            smashes.AddRange(sim.Physics.Smashes);
            if (houseFell < 0 && sim.Buildings.Get(house.Id) == null) houseFell = sim.Tick;
        });
        // It met the house on its way round and broke up short of lying flat.
        var smash = Assert.Single(smashes, s => s.Heavy);
        Assert.True(smash.Turn < PhysicsSystem.FullTurn, $"it turned {smash.Turn}");
        // The house took the weight of what landed on it, as a crushing blow from where that came down, and fell flat.
        Assert.True(houseFell > 0, "the house stands");
        Assert.True(sim.Combat.DebrisHits >= 1);
        Assert.Equal(HitKind.Crush, house.LastHitKind);
        Assert.Equal(1, sim.Physics.Collapses[(int)CollapseStyle.Toppled]);
        Assert.Equal(1, sim.Physics.Collapses[(int)CollapseStyle.Flattened]);
        Assert.InRange(house.LastFromX2 / 2, 25, 32);
        // The blocks spent on it left no rubble: less lies about than the two were made of.
        Assert.Equal(0, Standing(sim, 0, 0, 34, Size - 1));
        int rubble = Rubble(sim);
        Assert.True(rubble < towerBlocks + houseBlocks, $"{rubble} of {towerBlocks + houseBlocks}");
        Assert.True(rubble > towerBlocks);
        Assert.False(far.Damaged);
    }

    [Fact]
    public void ALightTowerDamagesAStrongBuildingItFallsAgainstWithoutBringingItDown()
    {
        var sim = Flat();
        var tower = Place(sim, "watchtower", 22, 30); // timber, 3 by 3: it will lie on x 25..30, z 30..32
        var hall = Place(sim, "town_hall", 27, 27);
        int tough = BlockInfo.Toughness(BlockType.Trestle), blocks = BlocksOf(sim, tower).Count;
        Fell(sim, tower, HitKind.Blow, 14, 31);
        ComeDown(sim);
        Assert.Same(hall, sim.Buildings.Get(hall.Id));
        Assert.True(hall.Damaged);
        Assert.Equal(HitKind.Crush, hall.LastHitKind);
        Assert.True(sim.Combat.DebrisHits >= 1);
        // Each block of the tower that came down on it cost it that block's toughness, and no more than all of them.
        int cost = hall.MaxHealth - hall.Health;
        Assert.True(cost >= tough && cost % tough == 0, $"it lost {cost}");
        Assert.True(cost <= tough * blocks);
        Assert.Equal(1, sim.Physics.Collapses.Sum());
    }

    // --- Who brought it down, in a fight -----------------------------------------------------------------------

    [Fact]
    public void SoldiersHackingAHouseDownCaveItInFromTheirSideUnhurt()
    {
        var sim = Flat();
        sim.Combat.Torching = false; // no torches: the blows alone bring it down (see the next test for a house ablaze)
        var house = Place(sim, "house", 30, 30);
        var spears = Enumerable.Range(0, 6).Select(k => sim.SpawnUnit(1, "spearman", 28 - k / 4, 30 + k % 4)).ToArray(); // to its west
        sim.Schedule(sim.Tick, new AttackBuildingCommand(1, spears, house.Id));
        for (int t = 0; t < 200 * Tps && sim.Buildings.Get(house.Id) != null; t++) sim.Step();
        Assert.Null(sim.Buildings.Get(house.Id));
        var w = Assert.Single(sim.Physics.Wrecks);
        Assert.Equal(CollapseStyle.CavedIn, w.Style);
        Assert.Equal(HitKind.Blow, w.Cause);
        Assert.Equal(1, w.By);
        Assert.True(w.FromX2 < 30 * 2 + 4, $"it gave way at {w.FromX2}"); // where they broke it: its west half (x 30..33)
        int hp = spears.Sum(id => Hp(sim, id));
        var walls = new List<(long Started, int DirX)>();
        ComeDown(sim, () =>
        {
            Assert.All(sim.Physics.Falling.Where(f => f.From?.Wreck == w.Id), f => Assert.Equal(1, f.By));
            foreach (var t in sim.Physics.Toppling)
            {
                Assert.Equal(1, t.By);
                if (!walls.Contains((t.Started, t.DirX))) walls.Add((t.Started, t.DirX));
            }
        });
        if (walls.Any(p => p.DirX > 0)) Assert.Equal(walls.Min(p => p.Started), walls.Where(p => p.DirX > 0).Min(p => p.Started)); // their side first
        Assert.Equal(hp, spears.Sum(id => Hp(sim, id)));
    }

    /// <summary>
    /// Soldiers hacking at a timber house nobody defends put a torch to it with their first blow (CombatSystem.Torches.cs):
    /// it burns down under their spears, whichever of the fire and the spears has the last of it, and it is theirs to
    /// have brought down. Ablaze, a blast still throws it apart and a great weight still flattens it.
    /// </summary>
    [Fact]
    public void AHouseAblazeBurnsDownWhicheverBlowComesLast()
    {
        var sim = Flat();
        var house = Place(sim, "house", 30, 30);
        var spears = Enumerable.Range(0, 6).Select(k => sim.SpawnUnit(1, "spearman", 28 - k / 4, 30 + k % 4)).ToArray();
        sim.Schedule(sim.Tick, new AttackBuildingCommand(1, spears, house.Id));
        bool ablaze = false, struck = false;
        for (int t = 0; t < 200 * Tps && sim.Buildings.Get(house.Id) != null; t++)
        {
            sim.Step();
            struck |= house.Damaged && house.LastHitKind == HitKind.Blow;
            ablaze |= house.Ablaze > 0;
            Assert.Equal(ablaze, struck); // from the first blow that lands
        }
        Assert.True(ablaze);
        Assert.Null(sim.Buildings.Get(house.Id));
        var w = Assert.Single(sim.Physics.Wrecks);
        Assert.Equal(CollapseStyle.Burnt, w.Style);
        Assert.Equal(HitKind.Fire, w.Cause);
        Assert.Equal(1, w.By);
        ComeDown(sim);
        Assert.Equal(0, Standing(sim));
        Assert.True(On(sim, house, b => b == BlockType.CoalRubble) > 0); // charcoal left on its ground

        foreach (var (kind, style) in new[]
        {
            (HitKind.Blow, CollapseStyle.Burnt), (HitKind.Undermine, CollapseStyle.Burnt), (HitKind.Fire, CollapseStyle.Burnt),
            (HitKind.Blast, CollapseStyle.Blown), (HitKind.Crush, CollapseStyle.Flattened),
        })
        {
            sim = Flat();
            house = Place(sim, "house", 30, 30);
            int torch = sim.SpawnUnit(1, "spearman", 28, 31);
            sim.Schedule(sim.Tick, new AttackBuildingCommand(1, new[] { torch }, house.Id));
            for (int t = 0; t < 30 * Tps && house.Ablaze == 0; t++) sim.Step();
            sim.Schedule(sim.Tick, new SandboxUnitsCommand(0, new[] { torch }, SandboxAction.Remove));
            sim.Step();
            Assert.True(house.Ablaze > 0);
            Assert.Equal(style, Fell(sim, house, kind, 26, 32).Style);
            // And one not ablaze goes by the blow alone.
            var other = Place(sim, "house", 50, 30);
            Assert.Equal(kind == HitKind.Fire, Fell(sim, other, kind, 46, 32).Style == CollapseStyle.Burnt);
        }
    }

    [Theory]
    [InlineData("siege_engineer", 2, CollapseStyle.Blown, HitKind.Blast)]
    [InlineData("sapper", 4, CollapseStyle.CavedIn, HitKind.Undermine)]
    [InlineData("iron_colossus", 1, CollapseStyle.Flattened, HitKind.Crush)]
    public void WhatBringsAHouseDownDecidesHowItFalls(string unit, int count, CollapseStyle style, HitKind cause)
    {
        var sim = Flat();
        sim.Combat.Torching = false; // no torches: what each of them does to it alone
        var house = Place(sim, "house", 30, 30);
        var ids = Enumerable.Range(0, count).Select(k => sim.SpawnUnit(1, unit, 22, 30 + k)).ToArray();
        Assert.All(ids, id => Assert.True(id > 0));
        sim.Schedule(sim.Tick, new AttackBuildingCommand(1, ids, house.Id));
        for (int t = 0; t < 300 * Tps && sim.Buildings.Get(house.Id) != null; t++) sim.Step();
        Assert.Null(sim.Buildings.Get(house.Id));
        var w = Assert.Single(sim.Physics.Wrecks);
        Assert.Equal(cause, w.Cause);
        Assert.Equal(style, w.Style);
        Assert.Equal(1, w.By);
        ComeDown(sim);
        Assert.Equal(0, Standing(sim));
    }

    [Fact]
    public void WallsAndBridgesCrumbleAsTheyAlwaysDid()
    {
        var sim = Flat();
        var walls = Enumerable.Range(0, 4).Select(k => Place(sim, "stone_wall", 30 + k, 30)).ToArray();
        // A wall stands until blows have knocked half of it out, block by block from the top; then the rest goes.
        int stood = Standing(sim, 31, 30, 31, 30);
        Assert.True(stood >= 2);
        Hit(sim, walls[1], (walls[1].Built + 1) / 2, HitKind.Blow, 31, 26);
        Assert.Null(sim.Buildings.Get(walls[1].Id));
        Assert.Equal(0, Standing(sim, 31, 30, 31, 30));
        // No wreck, no staging: its pieces are pushed out and spread at once.
        Assert.Empty(sim.Physics.Wrecks);
        Assert.Empty(sim.Physics.Toppling);
        Assert.Equal(1, sim.Physics.Collapses[(int)CollapseStyle.Crumbled]);
        Assert.Equal(1, sim.Physics.Collapses.Sum());
        Assert.NotEmpty(sim.Physics.Falling);
        Assert.All(sim.Physics.Falling, f =>
        {
            Assert.False(f.Penned);
            Assert.Equal(walls[1].Id, f.From?.Building);
            Assert.Equal(0, f.From!.Wreck);
        });
        ComeDown(sim, maxTicks: 10 * Tps);
        Assert.Equal(0, Standing(sim, 31, 30, 31, 30));
        Assert.Same(walls[0], sim.Buildings.Get(walls[0].Id));
        Assert.Same(walls[3], sim.Buildings.Get(walls[3].Id));
    }

    // --- Pieces, landings, and the same every time ------------------------------------------------------------

    [Theory]
    [InlineData("town_hall", HitKind.Blow)]
    [InlineData("town_hall", HitKind.Blast)]
    [InlineData("stone_tower", HitKind.Blow)]
    [InlineData("large_house", HitKind.Fire)]
    public void EveryPieceKeepsWhatItCameOffAndWhereEachBlockOfItStood(string def, HitKind kind)
    {
        var sim = Flat();
        var b = Place(sim, def, 28, 28);
        var was = BlocksOf(sim, b);
        var w = Fell(sim, b, kind, 20, 30);
        int pieces = 0, broken = 0;
        ComeDown(sim, () =>
        {
            var homes = new HashSet<(int, int, int)>();
            void Check(SectionBlock block)
            {
                Assert.True(was.TryGetValue((block.HomeX, block.HomeY, block.HomeZ), out var stood), "a block from nowhere");
                Assert.Equal(stood, block.Block);
                Assert.True(homes.Add((block.HomeX, block.HomeY, block.HomeZ)), "one block in two pieces");
            }
            foreach (var f in sim.Physics.Falling)
            {
                if (f.From == null)
                {
                    Assert.All(f.Blocks, block => Assert.True(BlockInfo.IsRubble(block.Block))); // rubble come loose again
                    continue;
                }
                Assert.Equal(w.Source, f.From);
                pieces++;
                if (f.Generation > 0) broken++;
                foreach (var block in f.Blocks) Check(block);
            }
            foreach (var t in sim.Physics.Toppling)
            {
                Assert.Equal(w.Source, t.From);
                foreach (var block in t.Blocks)
                {
                    Check(block);
                    Assert.Equal((block.X, block.Y, block.Z), (block.HomeX, block.HomeY, block.HomeZ)); // it stood where it is
                }
            }
        });
        Assert.True(pieces > 0);
        if (def == "stone_tower") Assert.True(broken > 0, "no piece of the tower broke up further");
    }

    [Fact]
    public void ALandingSaysWhatCameDownAndHowHard()
    {
        // A house caving in: pieces of a building, timber and thatch, each coming down at some speed.
        var sim = Flat();
        Fell(sim, Place(sim, "house", 20, 20), HitKind.Blow, 17, 22);
        var landings = new List<Landing>();
        ComeDown(sim, () => landings.AddRange(sim.Physics.Landings));
        Assert.NotEmpty(landings);
        Assert.All(landings, l =>
        {
            Assert.True(l.Building);
            Assert.False(l.Charred);
            Assert.True(l.Of is BlockType.Planks or BlockType.Thatch or BlockType.Door, $"made of {l.Of}");
            Assert.True(l.Speed > 0);
            Assert.True(l.Blocks > 0);
        });
        Assert.Contains(landings, l => l.Of == BlockType.Thatch);
        Assert.Contains(landings, l => l.Of == BlockType.Planks);

        // A ledge of rock undermined: ground, not a building, and faster the further it falls.
        var w = TestWorlds.Flat(32, 16, 32, Ground);
        TestWorlds.Box(w, 10, 4, 10, 10, 8, 10, BlockType.Stone);
        TestWorlds.Box(w, 11, 8, 10, 14, 8, 10, BlockType.Stone);
        var rock = TestWorlds.Sim(w);
        rock.Schedule(0, new DigCommand(0, 10, 4, 10));
        var fell = new List<Landing>();
        for (int t = 0; t < 10 * Tps; t++)
        {
            rock.Step();
            fell.AddRange(rock.Physics.Landings);
        }
        Assert.NotEmpty(fell);
        Assert.All(fell, l =>
        {
            Assert.False(l.Building);
            Assert.False(l.Charred);
            Assert.True(l.Of is BlockType.Stone or BlockType.StoneRubble, $"made of {l.Of}");
        });
    }

    [Theory]
    [InlineData("town_hall", HitKind.Blow, true)]
    [InlineData("town_hall", HitKind.Blast, true)]
    [InlineData("town_hall", HitKind.Fire, false)]
    [InlineData("town_hall", HitKind.Crush, false)]
    [InlineData("brood_chamber", HitKind.Undermine, false)]
    [InlineData("stone_tower", HitKind.Blow, true)]
    public void TheSameBlowBringsABuildingDownTheSameWayEveryTime(string def, HitKind kind, bool sided)
    {
        List<ulong> Run(int fromX)
        {
            var sim = Flat(seed: 7);
            var b = Place(sim, def, 28, 28);
            Place(sim, "house", 36, 28);
            for (int k = 0; k < 4; k++) sim.SpawnUnit(1, "spearman", 34 + k, 34);
            var hashes = new List<ulong>();
            Hit(sim, b, Lethal, kind, fromX, 30);
            hashes.Add(sim.StateHash());
            ComeDown(sim, () => hashes.Add(sim.StateHash()));
            return hashes;
        }
        var first = Run(20);
        Assert.Equal(first, Run(20));
        // Where the blow came from matters to what caves in, is blown apart or goes over: from the other side it is
        // another fall. What burns down, is flattened or slumps comes down the same wherever it was struck from.
        if (sided) Assert.NotEqual(first, Run(40));
        else Assert.Equal(first, Run(40));
    }

    [Fact]
    public void TestModeDamageOfAKindIsSavedAndReplaysTheSame()
    {
        // In a log: the plain form as it always was, the kind and where it came from only when they are given.
        var text = CommandLog.UsualStart(1, 64, 32, 64, testMode: true);
        text.Add(5, new SandboxDamageCommand(0, 20, 21, 300));
        text.Add(6, new SandboxDamageCommand(0, 20, 21, 300, HitKind.Fire, 18, 22));
        text.Add(7, new SandboxDamageCommand(0, 20, 21, 300, HitKind.Blast));
        string written = text.ToString();
        Assert.Contains("5 sandbox-damage 0 20 21 300\n", written.Replace("\r\n", "\n") + "\n");
        Assert.Contains("6 sandbox-damage 0 20 21 300 Fire 18 22", written);
        var back = CommandLog.Parse(written).Commands.Select(c => c.Command).ToArray();
        Assert.Equal(new Command[]
        {
            new SandboxDamageCommand(0, 20, 21, 300),
            new SandboxDamageCommand(0, 20, 21, 300, HitKind.Fire, 18, 22),
            new SandboxDamageCommand(0, 20, 21, 300, HitKind.Blast),
        }, back);

        // A match in which buildings are brought down every way replays to the same state.
        var log = CommandLog.UsualStart(3, 96, 32, 96, testMode: true);
        var probe = log.CreateSimulation();
        string[] defs = { "house", "town_hall", "stone_tower", "storehouse", "house" };
        // Somewhere each of them fits, well apart: found on a copy of the map.
        var spots = new List<(int X, int Z)>();
        for (int z = 8; z < 84 && spots.Count < 5; z += 12)
        for (int x = 8; x < 84 && spots.Count < 5; x += 20)
            if (probe.Economy.PlaceFinished(0, probe.Content.Building(defs[spots.Count]), x, z) != null) spots.Add((x, z));
        Assert.Equal(5, spots.Count);

        var sim = log.CreateSimulation();
        sim.Recording = log;
        void Issue(Command c) => sim.Schedule(sim.Tick, c);
        for (int k = 0; k < 5; k++) Issue(new SandboxBuildingCommand(0, 0, defs[k], spots[k].X, spots[k].Z));
        sim.Run(5);
        Assert.Equal(5, sim.Buildings.All.Count(b => b.Owner == 0 && spots.Contains((b.X, b.Z))));
        var kinds = new[] { HitKind.Blow, HitKind.Blast, HitKind.Undermine, HitKind.Fire, HitKind.Crush };
        for (int k = 0; k < 5; k++)
        {
            Issue(new SandboxDamageCommand(0, spots[k].X, spots[k].Z, Lethal, kinds[k], spots[k].X - 3, spots[k].Z + 1));
            sim.Run(7);
        }
        Assert.Equal(5, sim.Physics.Collapses.Sum());
        sim.Run(8 * Tps);

        var copy = CommandLog.Parse(log.ToString());
        Assert.Equal(log.Commands, copy.Commands);
        MatchReplay.Run(copy, 60, out var again);
        Assert.Equal(sim.Tick, again.Tick);
        Assert.Equal(sim.StateHash(), again.StateHash());
        Assert.Equal(sim.Physics.Collapses, again.Physics.Collapses);
    }
}
