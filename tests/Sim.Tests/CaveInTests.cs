using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Dwarves' Bring down the roof (see "Bring down the roof" in docs/rules.md, <c>Units/CombatSystem.CaveIn.cs</c>): a
/// sapper knocks the props out from under the roof of a tunnel or cave near it, and the rock comes down on whoever is under it.
/// </summary>
public class CaveInTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Clan = 0;
    private const int Foes = 1;
    private const int Row = 20; // the tunnel runs along z = 20

    /// <summary>A hill of stone 6 high over flat ground, with a tunnel 2 high through it along z = <see cref="Row"/>.</summary>
    private static Simulation Hill(bool learn = true)
    {
        var w = TestWorlds.Flat(64, 20, 64, Ground);
        TestWorlds.Box(w, 10, Stand, 10, 50, Stand + 5, 30, BlockType.Stone);
        TestWorlds.Box(w, 10, Stand, Row, 50, Stand + 1, Row, BlockType.Air);
        var sim = TestWorlds.Sim(w);
        sim.Fog = false;
        sim.SetFaction(Clan, "dwarves");
        if (learn) Learn(sim);
        return sim;
    }

    private static void Learn(Simulation sim) => sim.Economy.Grant(Clan, sim.Content.Tech("dwarf_cave_in"));

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    [Fact]
    public void BringDownTheRoofIsTheDwarvesTechForTheirSappers()
    {
        var content = ContentDb.Default;
        var tech = content.Tech("dwarf_cave_in");
        Assert.Equal("Bring down the roof", tech.Name);
        Assert.Equal("dwarves", tech.Faction?.Id);
        Assert.Contains("dwarf_grudges", tech.Requires.Select(r => r.Id));
        Assert.Contains("sapping", tech.Requires.Select(r => r.Id));
        Assert.Equal(new[] { "sapper" }, tech.Effects.Where(e => e.Type == TechEffectType.CaveIn).Select(e => e.Unit!.Id));
        var rules = content.Combat.CaveIn;
        Assert.Equal((8, 2, 4, 2, 60 * Tps), (rules.Range, rules.Radius, rules.Reach, rules.Depth, rules.WaitTicks));
        Assert.Contains("dwarf_cave_in", AiPlayer.TechOrder);
        Assert.Contains("dwarf_cave_in", AiPlayer.HardTechOrder);

        var sim = Hill(learn: false);
        int sapper = sim.SpawnUnit(Clan, "sapper", 18, Row, Stand);
        int worker = sim.SpawnUnit(Clan, "worker", 17, Row, Stand);
        Assert.False(sim.Combat.CanBringDown(Index(sim, sapper))); // not before the tech
        Assert.Equal(CaveInResult.NoSapper, sim.Combat.CanCaveIn(Index(sim, sapper), 24, Row));
        Learn(sim);
        Assert.True(sim.Combat.ReadyToCaveIn(Index(sim, sapper)));
        Assert.False(sim.Combat.CanBringDown(Index(sim, worker))); // only sappers
        int other = sim.SpawnUnit(Foes, "sapper", 40, Row, Stand);
        Assert.False(sim.Combat.CanBringDown(Index(sim, other))); // only the player who researched it
    }

    [Fact]
    public void TheRoofComesDownOnTheEnemyInTheTunnelAndChokesIt()
    {
        var sim = Hill();
        int sapper = sim.SpawnUnit(Clan, "sapper", 18, Row, Stand);
        int foe = sim.SpawnUnit(Foes, "worker", 24, Row, Stand);
        int hp = sim.Units.Hp[Index(sim, foe)];
        int sapperHp = sim.Units.Hp[Index(sim, sapper)];
        sim.Step();
        Assert.Equal(CaveInResult.Ok, sim.Combat.CanCaveIn(Index(sim, sapper), 24, Row));
        sim.Schedule(sim.Tick, new CaveInCommand(Clan, new[] { sapper }, 24, Row));
        sim.Step();
        Assert.Equal(1, sim.Combat.RoofsBrought);
        Assert.Equal(10, sim.Combat.RoofBlocks); // 5 columns of the tunnel within 2 of the middle, 2 blocks each
        Assert.Equal(60 * Tps, sim.Units.CaveWait[Index(sim, sapper)] + 1);
        sim.Run(5 * Tps);
        int f = Index(sim, foe);
        Assert.True(f < 0 || sim.Units.Hp[f] < hp, "the enemy under the roof is crushed");
        // The tunnel is choked where the roof came down, and open where it did not.
        Assert.True(BlockInfo.IsSolid(sim.World.Get(24, Stand, Row)), $"choked: {sim.World.Get(24, Stand, Row)}");
        Assert.Equal(BlockType.Air, sim.World.Get(30, Stand, Row));
        // The sapper, standing clear, is unhurt.
        int s = Index(sim, sapper);
        Assert.Equal(sapperHp, sim.Units.Hp[s]);
        Assert.Equal(CaveInResult.NotReady, sim.Combat.CanCaveIn(s, 32, Row));
    }

    [Fact]
    public void ItNeedsARoofInRangeAndTheSapperClearOfIt()
    {
        var sim = Hill();
        int sapper = sim.SpawnUnit(Clan, "sapper", 18, Row, Stand);
        sim.Step();
        int i = Index(sim, sapper);
        Assert.Equal(CaveInResult.TooFar, sim.Combat.CanCaveIn(i, 30, Row));
        Assert.Equal(CaveInResult.TooClose, sim.Combat.CanCaveIn(i, 19, Row)); // it would stand under it
        Assert.Equal(CaveInResult.NoRoof, sim.Combat.CanCaveIn(i, 24, 25)); // solid rock, no tunnel there

        // Out in the open there is no roof to bring down.
        var open = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        open.SetFaction(Clan, "dwarves");
        Learn(open);
        int s = open.SpawnUnit(Clan, "sapper", 18, Row, Stand);
        open.Step();
        Assert.Equal(CaveInResult.NoRoof, open.Combat.CanCaveIn(Index(open, s), 24, Row));
        open.Schedule(open.Tick, new CaveInCommand(Clan, new[] { s }, 24, Row));
        open.Step();
        Assert.Equal(0, open.Combat.RoofsBrought);
    }

    [Fact]
    public void AHighCaveRoofStaysUp()
    {
        var w = TestWorlds.Flat(64, 24, 64, Ground);
        TestWorlds.Box(w, 10, Stand, 10, 50, Stand + 10, 30, BlockType.Stone);
        TestWorlds.Box(w, 12, Stand, 12, 48, Stand + 5, 28, BlockType.Air); // a cave 6 high: its roof is past the reach
        var sim = TestWorlds.Sim(w);
        sim.SetFaction(Clan, "dwarves");
        Learn(sim);
        int s = sim.SpawnUnit(Clan, "sapper", 18, Row, Stand);
        sim.Step();
        Assert.Equal(CaveInResult.NoRoof, sim.Combat.CanCaveIn(Index(sim, s), 24, Row));
    }

    [Fact]
    public void ACaveInIsLoggedAndReplays()
    {
        var log = new CommandLog();
        log.Add(12, new CaveInCommand(Clan, new[] { 7, 9 }, 24, Row));
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(new CaveInCommand(Clan, new[] { 7, 9 }, 24, Row), back.Commands.Single().Command);
    }

    [Fact]
    public void TheSameCaveInGivesTheSameHash()
    {
        ulong Play()
        {
            var sim = Hill();
            int sapper = sim.SpawnUnit(Clan, "sapper", 18, Row, Stand);
            sim.SpawnUnit(Foes, "worker", 24, Row, Stand);
            sim.Schedule(1, new CaveInCommand(Clan, new[] { sapper }, 24, Row));
            sim.Run(5 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }

    [Fact]
    public void ComputerPlayersBringTheRoofDownOnRivalsInATunnelButNotOnTheirOwn()
    {
        foreach (var level in new[] { AiLevel.Classic, AiLevel.Normal, AiLevel.Hard })
        foreach (bool ownThere in new[] { false, true })
        {
            var sim = AiTests.WithStarts(96, (24, 48));
            sim.Fog = false;
            sim.SetFaction(Clan, "dwarves");
            Learn(sim);
            TestWorlds.Box(sim.World, 60, Stand, 40, 92, Stand + 5, 56, BlockType.Stone);
            TestWorlds.Box(sim.World, 60, Stand, 48, 92, Stand + 1, 48, BlockType.Air);
            int sapper = sim.SpawnUnit(Clan, "sapper", 64, 48, Stand);
            sim.SpawnUnit(Foes, "worker", 70, 48, Stand);
            sim.SpawnUnit(Foes, "worker", 71, 48, Stand);
            if (ownThere) sim.SpawnUnit(Clan, "worker", 72, 48, Stand);
            var ai = new AiPlayer(Clan, 1, level);
            var log = new System.Collections.Generic.List<Command>();
            AiTests.PlayLogged(sim, new[] { ai }, log, () => log.OfType<CaveInCommand>().Any(), 5 * Tps);
            var cave = log.OfType<CaveInCommand>().FirstOrDefault();
            if (ownThere)
            {
                Assert.True(cave == null, $"{level}: no roof brought down on its own worker");
                continue;
            }
            Assert.True(cave != null, $"{level}: a roof brought down");
            Assert.Equal(new[] { sapper }, cave!.Units);
            Assert.InRange(cave.X, 69, 72);
            sim.Run(2);
            Assert.Equal(1, sim.Combat.RoofsBrought);
            Assert.Equal(1, ai.RoofsBrought);
        }
    }
}
