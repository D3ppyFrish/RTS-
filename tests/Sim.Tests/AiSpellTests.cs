using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Computer players and terrain magic: mages opening chasms under bunched enemies, and a shrine for mana.</summary>
public class AiSpellTests
{
    private const int Tps = Simulation.TicksPerSecond;

    /// <summary>A computer player's town with two mages before it, and enemy spearmen standing bunched in a row ahead.</summary>
    private static (Simulation Sim, int[] Mages, int[] Enemies) Field(int enemies)
    {
        var sim = AiTests.WithStarts(96, (30, 48));
        var hall = sim.Economy.TownHall(0)!;
        var mages = new[] { sim.SpawnUnit(0, "mage", hall.X + 2, hall.MaxZ + 4), sim.SpawnUnit(0, "mage", hall.X + 4, hall.MaxZ + 4) };
        var foes = Enumerable.Range(0, enemies).Select(k => sim.SpawnUnit(1, "spearman", hall.X + 1 + k, hall.MaxZ + 13)).ToArray();
        sim.Schedule(0, new StanceCommand(1, foes, UnitStance.Hold));
        return (sim, mages, foes);
    }

    [Theory]
    [InlineData(AiLevel.Normal)]
    [InlineData(AiLevel.Hard)]
    public void MagesOpenAChasmUnderBunchedEnemies(AiLevel level)
    {
        var (sim, mages, foes) = Field(4);
        var ai = new AiPlayer(0, 1, level);
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { ai }, log, () => sim.Spells.Chasms.Count > 0, 10 * Tps);
        var cast = log.OfType<ChasmCommand>().FirstOrDefault();
        Assert.True(cast != null, $"{level}: a chasm under the enemy");
        Assert.All(cast!.Units, id => Assert.Contains(id, mages));
        Assert.Single(sim.Spells.Chasms);
        Assert.Equal(0, sim.Spells.Chasms[0].Owner);
        // Those it caught are down in it, below the ground they stood on.
        var u = sim.Units;
        int down = foes.Count(id => u.Exists(id) && u.Y[u.IndexOf(id)] < 4);
        Assert.True(down >= AiPlayer.ChasmLeast, $"{level}: {down} enemies in the chasm");
        Assert.All(mages.Where(u.Exists), id => Assert.True(u.Y[u.IndexOf(id)] >= 4, "its own mages stay out of it"));
        Assert.True(sim.Economy.Player(0).Mana < EconomySystem.StartingMana, "it paid mana");
    }

    [Fact]
    public void NoChasmForTooFewEnemies()
    {
        var (sim, _, _) = Field(AiPlayer.ChasmLeast - 1);
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { ai }, log, () => false, 6 * Tps);
        Assert.DoesNotContain(log, c => c is ChasmCommand);
        Assert.Empty(sim.Spells.Chasms);
    }

    [Fact]
    public void NoChasmWithoutTheMana()
    {
        var (sim, _, _) = Field(4);
        sim.Economy.Player(0).Mana = SpellSystem.ManaCost(Spell.Chasm) - 1;
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { ai }, log, () => false, 6 * Tps);
        Assert.DoesNotContain(log, c => c is ChasmCommand);
    }

    [Fact]
    public void EasyMagesCastNothing()
    {
        var (sim, _, _) = Field(4);
        var ai = new AiPlayer(0, 1, AiLevel.Easy);
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { ai }, log, () => false, 6 * Tps);
        Assert.DoesNotContain(log, c => c is ChasmCommand);
    }

    [Theory]
    [InlineData(AiLevel.Easy)]
    [InlineData(AiLevel.Hard)]
    public void OnceItCanBuildOneItLaysOutAShrineWithOrWithoutCrystal(AiLevel level)
    {
        // Issue #749: a shrine draws mana from the ground with no crystal, so it no longer waits for crystal that its
        // workers seldom bring home from the deep (the Settlers, Orcs, Elves, Reptilians and Deepfolk never had more
        // than their starting 50 mana, and never cast their grand spell).
        var sim = AiTests.WithStarts(96, (30, 48));
        var hall = sim.Economy.TownHall(0)!;
        hall.Stock[(int)Good.Stone] += 300;
        hall.Stock[(int)Good.Wood] += 300;
        hall.Stock[(int)Good.Food] += 300;
        Assert.Equal(0, sim.Economy.Stock(0, Good.Crystal));
        var ai = new AiPlayer(0, 1, level);
        bool Shrine() => sim.Buildings.All.Any(b => b.Owner == 0 && b.Def.Kind == BuildingKind.Shrine);
        AiTests.PlayLogged(sim, new[] { ai }, new List<Command>(), Shrine, 20 * Tps);
        Assert.False(Shrine(), $"{level}: no shrine before it knows basic magic");
        sim.Economy.Grant(0, sim.Content.Tech("basic_magic"));
        Assert.True(AiTests.PlayLogged(sim, new[] { ai }, new List<Command>(), Shrine, 60 * Tps), $"{level}: a shrine without crystal");
        Assert.Single(sim.Buildings.All, b => b.Owner == 0 && b.Def.Kind == BuildingKind.Shrine);
    }

    [Fact]
    public void HardBringsInBasicMagicEarlyForItsShrine()
    {
        // Issue #749: behind some 30 faction techs, Hard's Settlers had not reached it after 27 minutes.
        Assert.Equal(2, System.Array.IndexOf(AiPlayer.HardTechOrder, "basic_magic"));
        Assert.True(AiPlayer.ShrineRoom >= AiPlayer.HardTownRadius, "room for it anywhere in its town");
    }

    /// <summary>
    /// A computer player's town with two mages and two archers before it, and enemy soldiers 15 columns ahead
    /// marching on them: too few, and too spread out, for a chasm.
    /// </summary>
    private static (Simulation Sim, int[] Mages, int[] Enemies) Charge(string enemy, int count)
    {
        var sim = AiTests.WithStarts(96, (30, 48));
        var hall = sim.Economy.TownHall(0)!;
        int x = hall.X + 3, z = hall.MaxZ + 4;
        var mages = new[] { sim.SpawnUnit(0, "mage", x - 1, z), sim.SpawnUnit(0, "mage", x + 1, z) };
        sim.SpawnUnit(0, "archer", x - 3, z);
        sim.SpawnUnit(0, "archer", x + 3, z);
        var foes = Enumerable.Range(0, count).Select(k => sim.SpawnUnit(1, enemy, x - 3 + 6 * k, z + 15 + k)).ToArray();
        sim.Schedule(0, new AttackMoveCommand(1, foes, x, z));
        sim.Step(); // on their way
        return (sim, mages, foes);
    }

    [Theory]
    [InlineData(AiLevel.Normal)]
    [InlineData(AiLevel.Hard)]
    public void MagesRaiseAnEarthWallBeforeACharge(AiLevel level)
    {
        var (sim, mages, _) = Charge("spearman", 2);
        var ai = new AiPlayer(0, 1, level);
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { ai }, log, () => sim.Spells.Walls.Count > 0, 10 * Tps);
        var cast = log.OfType<EarthWallCommand>().FirstOrDefault();
        Assert.True(cast != null, $"{level}: an earth wall before the charge");
        Assert.All(cast!.Units, id => Assert.Contains(id, mages));
        Assert.DoesNotContain(log, c => c is ChasmCommand);
        Assert.Equal(1, ai.WallsRaised);
        // Square to the way they come (along z): a line along x, between the mages and the chargers.
        Assert.Equal(cast.Z1, cast.Z2);
        var hall = sim.Economy.TownHall(0)!;
        int z = hall.MaxZ + 4;
        Assert.InRange(cast.Z1, z + 1, z + 14);
        Assert.True(sim.Spells.Walls.Count > 0, $"{level}: the wall rose");
        Assert.True(sim.Economy.Player(0).Mana < EconomySystem.StartingMana, "it paid mana");
    }

    [Fact]
    public void NoEarthWallWhileItsOwnBladesStandBeforeItsShooters()
    {
        var (sim, _, _) = Charge("spearman", 2);
        var hall = sim.Economy.TownHall(0)!;
        int x = hall.X + 3, z = hall.MaxZ + 4;
        sim.SpawnUnit(0, "spearman", x, z + 3); // a blade in front meets the charge: a wall would cut it off (CastSense)
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { ai }, log, () => false, 6 * Tps);
        Assert.DoesNotContain(log, c => c is EarthWallCommand);
    }

    [Fact]
    public void NoEarthWallForALoneCharger()
    {
        var (sim, _, _) = Charge("spearman", AiPlayer.WallLeast - 1);
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { ai }, log, () => false, 6 * Tps);
        Assert.DoesNotContain(log, c => c is EarthWallCommand);
    }

    [Fact]
    public void NoEarthWallBeforeEnemiesStandingStill()
    {
        var (sim, _, _) = Field(AiPlayer.ChasmLeast - 1);
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { ai }, log, () => false, 6 * Tps);
        Assert.DoesNotContain(log, c => c is EarthWallCommand);
    }

    [Fact]
    public void NoEarthWallAgainstArchers()
    {
        var (sim, _, _) = Charge("archer", 3);
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { ai }, log, () => false, 6 * Tps);
        Assert.DoesNotContain(log, c => c is EarthWallCommand);
    }

    [Fact]
    public void NoEarthWallWithoutTheMana()
    {
        var (sim, _, _) = Charge("spearman", 2);
        sim.Economy.Player(0).Mana = SpellSystem.ManaCost(Spell.EarthWall) - 1;
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { ai }, log, () => false, 6 * Tps);
        Assert.DoesNotContain(log, c => c is EarthWallCommand);
    }

    [Fact]
    public void EasyMagesRaiseNoEarthWall()
    {
        var (sim, _, _) = Charge("spearman", 2);
        var ai = new AiPlayer(0, 1, AiLevel.Easy);
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { ai }, log, () => false, 6 * Tps);
        Assert.DoesNotContain(log, c => c is EarthWallCommand);
    }

    /// <summary>
    /// A computer player's town with two marsh shamans before it, and enemy soldiers standing in a row ahead (and,
    /// when asked, one of its own workers standing in that row between them, out of their reach).
    /// </summary>
    private static (Simulation Sim, int[] Shamans, int[] Enemies) Marsh(string enemy, int count, bool worker = false, bool wide = false)
    {
        var sim = AiTests.WithStarts(96, (30, 48));
        var hall = sim.Economy.TownHall(0)!;
        var shamans = new[] { sim.SpawnUnit(0, "marsh_shaman", hall.X + 2, hall.MaxZ + 4), sim.SpawnUnit(0, "marsh_shaman", hall.X + 4, hall.MaxZ + 4) };
        var foes = Enumerable.Range(0, count).Select(k => sim.SpawnUnit(1, enemy, hall.X + 1 + (worker || wide ? 6 : 2) * k, hall.MaxZ + 12)).ToArray();
        sim.Schedule(0, new StanceCommand(1, foes, UnitStance.Hold));
        if (worker)
        {
            int w = sim.SpawnUnit(0, "worker", hall.X + 4, hall.MaxZ + 12);
            sim.Schedule(0, new StanceCommand(0, new[] { w }, UnitStance.Hold));
            sim.Schedule(0, new TakeCoverCommand(0, false)); // it stays standing between them (issue #439)
        }
        return (sim, shamans, foes);
    }

    [Theory]
    [InlineData(AiLevel.Normal)]
    [InlineData(AiLevel.Hard)]
    public void ShamansFloodTheGroundUnderEnemySoldiers(AiLevel level)
    {
        var (sim, shamans, foes) = Marsh("spearman", 3);
        var ai = new AiPlayer(0, 1, level);
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { ai }, log, () => sim.Spells.Floods.Count > 0, 10 * Tps);
        var cast = log.OfType<FloodCommand>().FirstOrDefault();
        Assert.True(cast != null, $"{level}: a flood under the enemy");
        Assert.All(cast!.Units, id => Assert.Contains(id, shamans));
        Assert.Single(sim.Spells.Floods);
        Assert.Equal(0, sim.Spells.Floods[0].Owner);
        Assert.Equal(1, ai.FloodsCast);
        sim.Run(Tps);
        var u = sim.Units;
        int wading = foes.Count(id => u.Exists(id) && sim.Combat.InWater(u.IndexOf(id)));
        Assert.True(wading >= AiPlayer.FloodLeast, $"{level}: {wading} enemies wading");
        Assert.True(sim.Economy.Player(0).Mana < EconomySystem.StartingMana, "it paid mana");
    }

    [Fact]
    public void NoFloodForALoneEnemy()
    {
        var (sim, _, _) = Marsh("spearman", AiPlayer.FloodLeast - 1);
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { ai }, log, () => false, 6 * Tps);
        Assert.DoesNotContain(log, c => c is FloodCommand);
        Assert.Empty(sim.Spells.Floods);
    }

    [Fact]
    public void NoFloodUnderEnemiesAtHomeInTheWater()
    {
        var (sim, _, _) = Marsh("scale_guard", 3);
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { ai }, log, () => false, 6 * Tps);
        Assert.DoesNotContain(log, c => c is FloodCommand);
    }

    [Fact]
    public void NoFloodOverItsOwnWorker()
    {
        // Without the worker, the same two enemies are flooded...
        var (open, _, _) = Marsh("spearman", 2, wide: true);
        var log = new List<Command>();
        AiTests.PlayLogged(open, new[] { new AiPlayer(0, 1, AiLevel.Normal) }, log, () => open.Spells.Floods.Count > 0, 6 * Tps);
        Assert.Contains(log, c => c is FloodCommand);
        // ...but not with its own worker standing between them.
        var (sim, _, _) = Marsh("spearman", 2, worker: true);
        log.Clear();
        AiTests.PlayLogged(sim, new[] { new AiPlayer(0, 1, AiLevel.Normal) }, log, () => false, 6 * Tps);
        Assert.DoesNotContain(log, c => c is FloodCommand);
    }

    [Fact]
    public void NoFloodWithoutTheMana()
    {
        var (sim, _, _) = Marsh("spearman", 3);
        sim.Economy.Player(0).Mana = SpellSystem.ManaCost(Spell.Flood) - 1;
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { ai }, log, () => false, 6 * Tps);
        Assert.DoesNotContain(log, c => c is FloodCommand);
    }

    [Fact]
    public void EasyShamansFloodNothing()
    {
        var (sim, _, _) = Marsh("spearman", 3);
        var ai = new AiPlayer(0, 1, AiLevel.Easy);
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { ai }, log, () => false, 6 * Tps);
        Assert.DoesNotContain(log, c => c is FloodCommand);
    }
}
