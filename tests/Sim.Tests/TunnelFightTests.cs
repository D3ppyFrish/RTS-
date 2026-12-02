using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Dwarves' Tunnel fighters (see "Tunnel fighters" in docs/rules.md): once researched, every blow and shot of their
/// units standing underground that lands on an enemy unit deals 30% more (<see cref="TechEffectType.TunnelFight"/>,
/// <c>CombatSystem.TunnelFight.cs</c>).
/// </summary>
public class TunnelFightTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0, Dwarves = 1;

    private static Simulation Flat(bool tech)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.Fog = false;
        sim.SetFaction(Dwarves, "dwarves");
        if (tech) sim.Economy.Grant(Dwarves, sim.Content.Tech("dwarf_tunnel_fighters"));
        return sim;
    }

    /// <summary>A roof of stone over the columns x0..x1 on row z, three blocks over the ground they stand on.</summary>
    private static void Roof(Simulation sim, int x0, int x1, int z, BlockType block = BlockType.Stone)
    {
        for (int x = x0; x <= x1; x++)
            for (int dz = -1; dz <= 1; dz++)
                sim.World.Set(x, Stand + 3, z + dz, block);
    }

    [Fact]
    public void TunnelFightersIsADwarvesTech()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("dwarf_tunnel_fighters");
        Assert.Equal("Tunnel fighters", tech.Name);
        Assert.Equal("dwarves", tech.Faction?.Id);
        Assert.Contains(db.Tech("dwarf_grudges"), tech.Requires);
        Assert.Contains(db.Tech("sapping"), tech.Requires);
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.TunnelFight, e.Type);
        Assert.Equal(30, e.Percent);
        Assert.Contains("dwarf_tunnel_fighters", AiPlayer.TechOrder);
        Assert.Contains("dwarf_tunnel_fighters", AiPlayer.HardTechOrder);

        var sim = Flat(tech: false);
        Assert.Equal(0, sim.Economy.TunnelFightPercent(Dwarves));
        sim.Economy.Grant(Dwarves, sim.Content.Tech("dwarf_tunnel_fighters"));
        Assert.Equal(30, sim.Economy.TunnelFightPercent(Dwarves));
        Assert.Equal(0, sim.Economy.TunnelFightPercent(Settlers)); // only the player who researched it
    }

    [Fact]
    public void OnlyUnitsWithRockOverTheirHeadsFightHarder()
    {
        var sim = Flat(tech: true);
        int open = sim.SpawnUnit(Dwarves, "ironshield", 10, 30, Stand);
        int roofed = sim.SpawnUnit(Dwarves, "ironshield", 20, 30, Stand);
        int leafy = sim.SpawnUnit(Dwarves, "ironshield", 30, 30, Stand);
        int rival = sim.SpawnUnit(Settlers, "spearman", 40, 30, Stand);
        int cart = sim.SpawnUnit(Dwarves, "catapult", 50, 30, Stand);
        Roof(sim, 20, 20, 30);
        Roof(sim, 30, 30, 30, BlockType.Leaves); // the leaves of a tree are no roof
        Roof(sim, 40, 40, 30);
        Roof(sim, 50, 50, 30);
        sim.Run(1);
        var u = sim.Units;
        Assert.Equal(0, sim.Combat.TunnelFightOf(u.IndexOf(open)));
        Assert.Equal(30, sim.Combat.TunnelFightOf(u.IndexOf(roofed)));
        Assert.True(sim.Combat.FightsUnderground(u.IndexOf(roofed)));
        Assert.False(sim.Combat.FightsUnderground(u.IndexOf(leafy)));
        Assert.Equal(0, sim.Combat.TunnelFightOf(u.IndexOf(leafy)));
        Assert.True(sim.Combat.FightsUnderground(u.IndexOf(rival)));
        Assert.Equal(0, sim.Combat.TunnelFightOf(u.IndexOf(rival))); // the rival has no Tunnel fighters
        Assert.Equal(0, sim.Combat.TunnelFightOf(u.IndexOf(cart))); // machines gain nothing

        var plain = Flat(tech: false);
        int p = plain.SpawnUnit(Dwarves, "ironshield", 20, 30, Stand);
        Roof(plain, 20, 20, 30);
        plain.Run(1);
        Assert.Equal(0, plain.Combat.TunnelFightOf(plain.Units.IndexOf(p)));
    }

    /// <summary>Hit points an ironshield takes off a tough spearman in a few seconds, with or without a roof over them.</summary>
    private static (int Dealt, long Hits) Fight(bool tech, bool roofed)
    {
        var sim = Flat(tech);
        int foeId = sim.SpawnUnit(Settlers, "spearman", 31, 30, Stand);
        int dwarfId = sim.SpawnUnit(Dwarves, "ironshield", 30, 30, Stand);
        if (roofed) Roof(sim, 28, 33, 30);
        sim.Schedule(0, new StanceCommand(Settlers, new[] { foeId }, UnitStance.Hold));
        sim.Schedule(0, new StanceCommand(Dwarves, new[] { dwarfId }, UnitStance.Hold));
        sim.Step();
        var u = sim.Units;
        int f = u.IndexOf(foeId), d = u.IndexOf(dwarfId);
        u.Hp[f] = 10_000; // it outlasts the test, so every blow counts
        u.Morale[f] = 1000;
        u.Hp[d] = 10_000;
        sim.Schedule(sim.Tick, new AttackCommand(Dwarves, new[] { dwarfId }, foeId));
        sim.Run(8 * Tps);
        return (10_000 - u.Hp[u.IndexOf(foeId)], sim.Combat.TunnelHits);
    }

    [Fact]
    public void UndergroundTheirBlowsLandHarder()
    {
        var (plain, none) = Fight(tech: false, roofed: true);
        var (tunnel, hits) = Fight(tech: true, roofed: true);
        Assert.Equal(0, none);
        Assert.True(hits > 0);
        Assert.True(plain > 0);
        Assert.True(tunnel > plain * 12 / 10, $"underground {tunnel}, plain {plain}");

        // Out in the open the tech changes nothing.
        var (openPlain, _) = Fight(tech: false, roofed: false);
        var (open, openHits) = Fight(tech: true, roofed: false);
        Assert.Equal(0, openHits);
        Assert.Equal(openPlain, open);
    }

    [Fact]
    public void TheTunnelFightNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"tunnel_fight\", \"percent\": 30", "\"type\": \"tunnel_fight\", \"percent\": 0");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'dwarf_tunnel_fighters', effect 1:", e.Message);
    }

    [Fact]
    public void TunnelFightMatchesAreTheSameEveryTime()
    {
        ulong Run()
        {
            var sim = Flat(tech: true);
            Roof(sim, 20, 40, 30);
            int a = sim.SpawnUnit(Dwarves, "ironshield", 22, 30, Stand);
            int b = sim.SpawnUnit(Settlers, "spearman", 38, 30, Stand);
            sim.Schedule(0, new AttackCommand(Dwarves, new[] { a }, b));
            sim.Run(15 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }
}
