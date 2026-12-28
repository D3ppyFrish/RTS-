using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Haunted ruins (see <c>World/RuinSystem.Haunts.cs</c>): some of the old ruins are haunted by restless shades that rise when
/// someone comes near, shrug off weapons out of the light, rise again while a wardfire is dark, and guard richer finds.
/// </summary>
public class HauntTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;
    private const int P0 = 0, P1 = 1;
    private const int RuinX = 48, RuinZ = 48;

    private static readonly Lazy<Simulation> DefaultSim = new(() => new Simulation(1234, RegionGenerator.DefaultSize, RegionGenerator.DefaultHeight, RegionGenerator.DefaultSize));

    private static Dictionary<string, string> Files()
    {
        var files = new Dictionary<string, string>();
        foreach (var f in ContentLoader.Files) files[f] = ContentLoader.EmbeddedText(f)!;
        return files;
    }

    /// <summary>
    /// A flat world with three ruins, the first (in the middle) haunted by hand, holding <paramref name="find"/> (a haunted
    /// find's id, the sworn dead by default), and a town hall for each player.
    /// </summary>
    private static Simulation WithHaunt(string? find = null)
    {
        var map = new RegionMap(1, TestWorlds.Flat(128, 16, 128, Ground));
        map.Ruins.Add((RuinX, Ground, RuinZ));
        map.Ruins.Add((16, Ground, 112));
        map.Ruins.Add((112, Ground, 16));
        var sim = new Simulation(map) { TestMode = true };
        Assert.Empty(sim.Ruins.Haunts); // a map this small has none of its own
        Assert.True(sim.Ruins.Haunt(sim.Ruins.Sites[0], find ?? "sworn_dead"));
        sim.Economy.PlaceFinished(P0, sim.Content.Building("town_hall"), 8, 8);
        sim.Economy.PlaceFinished(P1, sim.Content.Building("town_hall"), 112, 112);
        return sim;
    }

    private static AncientRuin TheHaunt(Simulation sim) => sim.Ruins.Haunts[0];

    private static int Spawn(Simulation sim, int owner, string unit, int x, int z) => sim.SpawnUnit(owner, unit, x, z, Ground + 1);

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    /// <summary>The units (ids) die at the next step (test mode's kill).</summary>
    private static void Kill(Simulation sim, params int[] ids)
    {
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(P0, ids, SandboxAction.Kill));
        sim.Step();
    }

    private static Lair Dead(Simulation sim, AncientRuin ruin) => sim.Monsters.GetLair(ruin.Guards)!;

    /// <summary>Wakes the haunt with a unit of P0's walked up to it, then takes that unit away.</summary>
    private static Lair Wake(Simulation sim)
    {
        var ruin = TheHaunt(sim);
        int scout = Spawn(sim, P0, "spearman", RuinX, RuinZ - RuinSystem.WakeReach + 1);
        RunUntil(sim, () => ruin.Guards != RuinSystem.Dormant, 4 * RuinSystem.FindEvery, "the dead woken");
        Kill(sim, scout);
        return Dead(sim, ruin);
    }

    /// <summary>Puts a unit of P0's at each wardfire, standing still, and runs until they are all lit.</summary>
    private static void LightAll(Simulation sim, string unit = "knight")
    {
        var ruin = TheHaunt(sim);
        foreach (var f in ruin.Wardfires) sim.SpawnUnit(P0, unit, f.X, f.Z, f.Y);
        RunUntil(sim, () => ruin.Laid, RuinSystem.KindleTicks * 4 + 10 * Tps, "every wardfire lit");
    }

    // --- The map ---------------------------------------------------------------------------------

    [Fact]
    public void TheDefaultMapHasTwoHauntedRuinsFarFromTheStartsHoldingTheirOwnFinds()
    {
        var sim = DefaultSim.Value;
        var haunts = sim.Ruins.Haunts;
        Assert.Equal(2, haunts.Count);
        foreach (var h in haunts)
        {
            Assert.True(h.Haunted);
            Assert.Contains(h, sim.Ruins.Sites);
            Assert.Equal(RuinSystem.Dormant, h.Guards);
            Assert.True(h.Find!.Haunted, $"the haunted ruin holds {h.Find.Id}");
            foreach (var s in sim.Map.Starts) Assert.True(IntMath.Distance(h.X, h.Z, s.X, s.Z) >= RuinSystem.HauntStartGap);
            Assert.Equal(3, h.Wardfires.Length);
            foreach (var f in h.Wardfires)
            {
                // Outside the walls, on ground a unit stands on.
                Assert.True(Math.Abs(f.X - h.X) > RegionGenerator.RuinHalf || Math.Abs(f.Z - h.Z) > RegionGenerator.RuinHalf);
                Assert.True(Walk.CanStand(sim.World, f.X, f.Y, f.Z), $"wardfire at {f.X},{f.Y},{f.Z}");
                Assert.False(f.Lit);
            }
        }
        Assert.NotEqual(haunts[0].Find, haunts[1].Find);
        // The plain ruins hold only plain finds, and the circlet is still out there.
        foreach (var r in sim.Ruins.Sites.Where(r => !r.Haunted)) Assert.False(r.Find!.Haunted);
        Assert.Contains(sim.Ruins.Sites, r => r.Find?.Relic?.Id == "sunstone_circlet");
        // The dead are not in the match until someone goes there.
        Assert.DoesNotContain(sim.Monsters.Lairs, l => l.Monster.Lair!.Haunt);
    }

    [Fact]
    public void ContentKeepsTheShadesAndHauntedFindsApart()
    {
        var db = ContentLoader.Load(Files());
        Assert.Single(db.HauntGuards);
        var shade = db.HauntGuards[0];
        Assert.Equal("restless_shade", shade.Id);
        Assert.True(shade.Undead);
        Assert.Equal(30, shade.Incorporeal);
        Assert.DoesNotContain(shade, db.LairMonsters);
        Assert.DoesNotContain(shade, db.WildMonsters);
        Assert.Equal(3, db.RuinFinds.Count(f => f.Haunted));
        Assert.Contains(db.RuinFinds, f => f.Haunted && f.Shades == 3);
        Assert.Contains(db.RuinFinds, f => f.Haunted && f.Vaults);
        var files = Files();
        files["units.json"] = files["units.json"].Replace("\"haunt\": true }", "\"haunt\": true, \"biome\": \"hills\" }");
        Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        files = Files();
        files["ruins.json"] = files["ruins.json"].Replace("\"haunted\": true, \"shades\": 3", "\"shades\": 3");
        Assert.Throws<ContentException>(() => ContentLoader.Load(files));
    }

    // --- Waking ----------------------------------------------------------------------------------

    [Fact]
    public void TheDeadRiseWhenAUnitComesNearAndTheRuinCannotBeSearched()
    {
        var sim = WithHaunt();
        var ruin = TheHaunt(sim);
        int far = Spawn(sim, P0, "spearman", RuinX, RuinZ - RuinSystem.WakeReach - 6);
        for (int t = 0; t < 2 * Tps; t++) sim.Step();
        Assert.Equal(RuinSystem.Dormant, ruin.Guards);
        Assert.True(sim.Ruins.Guarded(ruin));
        Kill(sim, far);
        var lair = Wake(sim);
        Assert.True(lair.Monster.Lair!.Haunt);
        Assert.Equal(4, lair.Pack.Count);
        Assert.Same(ruin, sim.Ruins.HauntOf(lair.Id));
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.HauntWoken && e.Player == P0 && e.Def == ruin.Index);
        // Nobody searches it while they walk.
        int searcher = Spawn(sim, P1, "spearman", RuinX + 20, RuinZ);
        Assert.False(sim.Ruins.CanUse(P1, ruin.Index, [Index(sim, searcher)]));
    }

    // --- How the shades fight --------------------------------------------------------------------

    [Fact]
    public void WeaponsPassThroughAShadeOutOfTheLightButNotACastersOrInAWardfiresGlow()
    {
        var sim = WithHaunt();
        var lair = Wake(sim);
        int shade = Index(sim, lair.Pack[0]);
        int knight = Index(sim, Spawn(sim, P0, "knight", RuinX + 30, RuinZ + 30));
        int mage = Index(sim, Spawn(sim, P0, "mage", RuinX + 31, RuinZ + 30));
        var kdef = sim.Content.Units[sim.Units.Def[knight]];
        var mdef = sim.Content.Units[sim.Units.Def[mage]];
        // Put the shade in the ruin's middle, far from any wardfire's glow.
        sim.Units.X[shade] = Fix64.FromInt(RuinX) + Fix64.Half;
        sim.Units.Z[shade] = Fix64.FromInt(RuinZ) + Fix64.Half;
        Assert.False(sim.Ruins.Bared(RuinX, RuinZ));
        int dark = sim.Combat.Damage(knight, kdef, shade);
        int cast = sim.Combat.Damage(mage, mdef, shade);
        // Lit, the wardfire's glow bares a shade by it.
        var f = TheHaunt(sim).Wardfires[0];
        f.GetType().GetProperty("Lit")!.SetValue(f, true);
        sim.Units.X[shade] = Fix64.FromInt(f.X) + Fix64.Half;
        sim.Units.Z[shade] = Fix64.FromInt(f.Z + 2) + Fix64.Half;
        Assert.True(sim.Ruins.Bared(f.X, f.Z + 2));
        int bared = sim.Combat.Damage(knight, kdef, shade);
        Assert.True(dark * 100 <= bared * 35, $"out of the light {dark}, in it {bared}");
        Assert.True(cast > sim.Combat.Damage(mage, mdef, shade) * 9 / 10, "a caster's blow lands whole either way");
    }

    // --- The wardfires ---------------------------------------------------------------------------

    [Fact]
    public void AUnitStandingByAWardfireLightsItAndTheFallenRiseAgainUntilAllBurn()
    {
        var sim = WithHaunt();
        var ruin = TheHaunt(sim);
        var lair = Wake(sim);
        // Kill one: it rises again while the fires are dark.
        int victim = lair.Pack[0];
        Kill(sim, victim);
        RunUntil(sim, () => lair.Pack.Count == 3, 4 * Tps, "the shade gone");
        RunUntil(sim, () => lair.Pack.Count == 4, lair.Monster.Lair!.GrowTicks + 2 * Tps, "the shade risen again");
        // Kill them all: the lair is not cleared.
        Kill(sim, lair.Pack.ToArray());
        for (int t = 0; t < 2 * Tps; t++) sim.Step();
        Assert.False(lair.Cleared);
        Assert.True(sim.Ruins.Guarded(ruin));
        // One wardfire lit by a worker standing at it for five seconds.
        var f = ruin.Wardfires[0];
        int worker = sim.SpawnUnit(P1, "worker", f.X, f.Z, f.Y);
        RunUntil(sim, () => f.Lit, RuinSystem.KindleTicks + 3 * Tps, "the wardfire lit");
        Assert.Equal(P1, f.LitBy);
        Assert.False(ruin.Laid);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.WardfireLit && e.Player == P1 && e.Detail == 1);
        Kill(sim, worker);
    }

    [Fact]
    public void AKnightAtADarkWardfireHoldsItsGroundAgainstTheDeadAndLightsIt()
    {
        var sim = WithHaunt();
        var ruin = TheHaunt(sim);
        var lair = Wake(sim);
        var f = ruin.Wardfires[0];
        int knight = sim.SpawnUnit(P0, "knight", f.X, f.Z, f.Y);
        sim.Step();
        int k = Index(sim, knight);
        Assert.True(sim.Ruins.AtDarkFire(k), "kindling the fire");
        Assert.True(sim.Combat.Holding(k), "holding its ground there");
        // The dead come at it; it fights them from the fire instead of chasing them off, and lights it.
        RunUntil(sim, () => f.Lit || Index(sim, knight) < 0, RuinSystem.KindleTicks + 3 * Tps, "the wardfire lit");
        Assert.True(f.Lit, "the knight lit the fire it held");
        Assert.Equal(P0, f.LitBy);
        int at = Index(sim, knight);
        if (at >= 0) Assert.False(sim.Ruins.AtDarkFire(at), "with its fire lit it holds no longer");
    }

    [Fact]
    public void WithEveryWardfireLitTheDeadRiseNoMoreAndTheRuinIsSearched()
    {
        var sim = WithHaunt("reliquary");
        var ruin = TheHaunt(sim);
        var lair = Wake(sim);
        // Out of reach of the dead while the fires are lit: they are far off on the other side of the map.
        foreach (int id in lair.Pack) { int i = Index(sim, id); sim.Units.X[i] = Fix64.FromInt(120); sim.Units.Z[i] = Fix64.FromInt(120); }
        LightAll(sim);
        Assert.True(lair.Consecrated);
        Kill(sim, lair.Pack.ToArray());
        RunUntil(sim, () => lair.Cleared, 3 * Tps, "the dead cleared");
        for (int t = 0; t < lair.Monster.Lair!.GrowTicks + Tps; t++) sim.Step();
        Assert.Empty(lair.Pack);
        Assert.False(sim.Ruins.Guarded(ruin));
        // Searched as any ruin is, for the lantern.
        int knight = Spawn(sim, P0, "knight", RuinX - 10, RuinZ);
        sim.Schedule(sim.Tick, new SearchRuinCommand(P0, [knight], ruin.Index));
        RunUntil(sim, () => ruin.Searched, RuinSystem.SearchTicks + 20 * Tps, "the ruin searched");
        Assert.Equal(P0, ruin.SearchedBy);
        Assert.Equal("wraithlight_lantern", sim.RelicOf(Index(sim, knight))?.Id);
    }

    [Fact]
    public void TheSwornDeadStandUpForTheFinder()
    {
        var sim = WithHaunt("sworn_dead");
        var ruin = TheHaunt(sim);
        var lair = Wake(sim);
        Kill(sim, lair.Pack.ToArray());
        LightAll(sim);
        RunUntil(sim, () => lair.Cleared, 3 * Tps, "the dead cleared");
        int shadesBefore = Shades(sim, P0);
        int knight = Spawn(sim, P0, "knight", RuinX - 10, RuinZ);
        sim.Schedule(sim.Tick, new SearchRuinCommand(P0, [knight], ruin.Index));
        RunUntil(sim, () => ruin.Searched, RuinSystem.SearchTicks + 20 * Tps, "the ruin searched");
        Assert.Equal(shadesBefore + 3, Shades(sim, P0));
    }

    private static int Shades(Simulation sim, int player)
    {
        int n = 0;
        for (int i = 0; i < sim.Units.Count; i++)
            if (sim.Units.Owner[i] == player && sim.Units.Hp[i] > 0 && sim.Content.Units[sim.Units.Def[i]].Id == "restless_shade") n++;
        return n;
    }

    // --- Computer players and armies -------------------------------------------------------------

    [Fact]
    public void AComputerPlayerLaysAHauntedRuinToRestAndSearchesIt()
    {
        var sim = WithHaunt();
        var ruin = TheHaunt(sim);
        var ai = new AiPlayer(P0, 1, AiLevel.Normal);
        for (int k = 0; k < 16; k++) Spawn(sim, P0, "knight", 10 + k % 4, 14 + k / 4);
        // It has seen the ruin (a scout stood by it), and the dead are up.
        Wake(sim);
        while (sim.Tick < AiPlayer.DelveTicks - Tps) sim.Step();
        for (int t = 0; t < 8 * 60 * Tps && !ruin.Searched; t++)
        {
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        Assert.True(ruin.Laid, $"journal: {string.Join(" | ", ai.Journal.Select(j => j.Text).TakeLast(8))}");
        Assert.Equal(P0, ruin.SearchedBy);
        Assert.All(ruin.Wardfires, f => Assert.Equal(P0, f.LitBy));
    }

    [Fact]
    public void AnArmyClearingTheLairsLightsTheWardfires()
    {
        var sim = WithHaunt();
        var ruin = TheHaunt(sim);
        Wake(sim);
        var ids = new List<int>();
        for (int k = 0; k < 14; k++) ids.Add(Spawn(sim, P0, "knight", RuinX - 20 + k % 4, RuinZ - 20 + k / 4));
        sim.Schedule(sim.Tick, new ArmyCommand(P0, ids.ToArray(), 0));
        sim.Step();
        var army = sim.Armies.All.First(a => a.Owner == P0);
        sim.Schedule(sim.Tick, new ArmyGoalCommand(P0, army.Id, ArmyGoal.ClearLairs, RuinX - 16, RuinZ - 16));
        RunUntil(sim, () => ruin.Laid, 4 * 60 * Tps, "every wardfire lit by the army");
        Assert.True(sim.Armies.Kindlers >= 3);
        RunUntil(sim, () => !sim.Ruins.Guarded(ruin), 3 * 60 * Tps, "the dead cleared by the army");
    }

    /// <summary>
    /// A delving party sent with some of it standing by a dark wardfire already: those are left at the fire, the rest sent at
    /// the dead, and the party is kept whole. (Taking them out of the party while going through it threw, and stopped the
    /// match.)
    /// </summary>
    [Fact]
    public void ADelvingPartySentWithSomeAtAWardfireKeepsThemInTheParty()
    {
        var sim = WithHaunt();
        var ruin = TheHaunt(sim);
        var fire = ruin.Wardfires[0];
        var ai = new AiPlayer(P0, 1, AiLevel.Normal);
        // A rival too strong to send a wave at: the soldiers spare go delving.
        for (int k = 0; k < 60; k++) Spawn(sim, P1, "knight", 100 + k % 10, 104 + k / 10);
        // Knights at home, and (once delving is due) four standing by the first wardfire, seeing the ruin.
        for (int k = 0; k < 30; k++) Spawn(sim, P0, "knight", 10 + k % 6, 14 + k / 6);
        while (sim.Tick < AiPlayer.DelveTicks - Tps) sim.Step();
        var atFire = Enumerable.Range(0, 4).Select(k => Spawn(sim, P0, "knight", fire.X + k % 2, fire.Z + k / 2)).ToArray();
        for (int t = 0; t < 30 * Tps && ai.DelveTarget < 0; t++)
        {
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        Assert.True(ai.DelveTarget >= 0, string.Join(" | ", ai.Journal.Select(j => j.Text).TakeLast(8)));
        int sent = ai.DelvePartyIds.Count;
        Assert.True(ai.DelvePartyIds.Any(atFire.Contains), $"party {string.Join(',', ai.DelvePartyIds)}, at the fire {string.Join(',', atFire)}: " + string.Join(",", atFire.Select(id => sim.Units.IndexOf(id) is var i && i >= 0 ? $"{sim.Units.X[i]},{sim.Units.Z[i]} t{sim.Units.Target[i]}" : "dead")) + $" fire {fire.X},{fire.Z}");
        sim.Step();
        Assert.Equal(sent, ai.DelvePartyIds.Count);
    }
}
