using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Dwarves' Avenge the fallen (see "Avenge the fallen" in docs/rules.md): once researched, when a unit of theirs falls,
/// every unit of theirs within 6 columns strikes 25% harder for 10 seconds (<see cref="TechEffectType.Vengeance"/>,
/// <c>CombatSystem.Vengeance.cs</c>).
/// </summary>
public class VengeanceTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Dwarves = 0;
    private const int Foes = 1;

    private static Simulation Flat(bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        sim.SetFaction(Dwarves, "dwarves");
        if (learn) sim.Economy.Grant(Dwarves, sim.Content.Tech("dwarf_vengeance"));
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    [Fact]
    public void AvengeTheFallenIsADwarvesTechAfterTheBookOfGrudges()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, Ground)).Content;
        var tech = db.Tech("dwarf_vengeance");
        Assert.Equal("Avenge the fallen", tech.Name);
        Assert.Equal("dwarves", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "dwarf_grudges");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Vengeance, e.Type);
        Assert.Equal(6, e.Radius);
        Assert.Equal(25, e.Percent);
        Assert.Equal(10 * Tps, e.Ticks);
        Assert.Contains("dwarf_vengeance", AiPlayer.TechOrder);
        Assert.Contains("dwarf_vengeance", AiPlayer.HardTechOrder);
    }

    /// <summary>
    /// A nearly dead unit of the given type and owner at (40, 40) is cut down by an enemy spearman at (40, 38). Round it
    /// stand, all holding: a crossbowman of the same owner close by at (43, 40), one far off at (52, 40), a catapult of
    /// theirs at (40, 44), and an enemy crossbowman at (37, 40). Returns the simulation the moment the victim has died and
    /// the ids of the close, far, catapult and enemy units.
    /// </summary>
    private static (Simulation Sim, int Close, int Far, int Engine, int Foe) Fall(bool learn, string unit = "ironshield", int owner = Dwarves)
    {
        var sim = Flat(learn);
        if (owner != Dwarves) sim.SetFaction(owner, "dwarves");
        int victim = sim.SpawnUnit(owner, unit, 40, 40, Stand);
        int close = sim.SpawnUnit(owner, "crossbowman", 43, 40, Stand);
        int far = sim.SpawnUnit(owner, "crossbowman", 52, 40, Stand);
        int engine = sim.SpawnUnit(owner, "catapult", 40, 44, Stand);
        int killer = sim.SpawnUnit(Foes, "spearman", 40, 38, Stand);
        int foe = sim.SpawnUnit(Foes, "crossbowman", 37, 40, Stand);
        sim.Schedule(0, new StanceCommand(owner, new[] { victim, close, far, engine }, UnitStance.Hold));
        sim.Schedule(0, new StanceCommand(Foes, new[] { foe }, UnitStance.Hold));
        sim.Step();
        sim.Units.Hp[Index(sim, victim)] = 1;
        sim.Schedule(sim.Tick, new AttackCommand(Foes, new[] { killer }, victim));
        for (int t = 0; t < 10 * Tps && Index(sim, victim) >= 0; t++) sim.Step();
        Assert.True(Index(sim, victim) < 0, "the victim did not die");
        return (sim, close, far, engine, foe);
    }

    [Fact]
    public void KinCloseToTheFallenSwearVengeance()
    {
        var (sim, close, far, engine, foe) = Fall(learn: true);
        int c = Index(sim, close);
        Assert.Equal(25, sim.Combat.VengeanceOf(c));
        Assert.InRange(sim.Combat.VengeanceLeft(c), 10 * Tps - 2, 10 * Tps);
        Assert.Equal(0, sim.Combat.VengeanceOf(Index(sim, far))); // 12 columns off
        Assert.Equal(0, sim.Combat.VengeanceOf(Index(sim, engine))); // a machine swears nothing
        Assert.Equal(0, sim.Combat.VengeanceOf(Index(sim, foe))); // nor does the enemy
        Assert.Equal(0, sim.Combat.VengeanceOf(-1));
        Assert.Equal(1, sim.Combat.Avengings);
    }

    [Fact]
    public void AnAvengerStrikesAQuarterHarder()
    {
        var (sim, close, _, _, _) = Fall(learn: true);
        int c = Index(sim, close);
        var def = sim.Content.Unit("crossbowman");
        int avenging = sim.Combat.AttackOf(c, def);
        sim.Units.Avenging[c] = 0;
        sim.Units.AvengeMore[c] = 0;
        int plain = sim.Combat.AttackOf(c, def);
        Assert.True(plain > 0);
        Assert.Equal(plain * 125 / 100, avenging);
    }

    [Fact]
    public void AvengersLandVengefulBlows()
    {
        var (sim, close, _, _, foe) = Fall(learn: true);
        sim.Schedule(sim.Tick, new AttackCommand(Dwarves, new[] { close }, foe));
        for (int t = 0; t < 5 * Tps && sim.Combat.VengefulBlows == 0; t++) sim.Step();
        Assert.True(sim.Combat.VengefulBlows > 0, "the avenger landed no vengeful blow");
    }

    [Fact]
    public void VengeanceCoolsAfterTenSeconds()
    {
        var (sim, close, _, _, _) = Fall(learn: true);
        for (int t = 0; t < 10 * Tps; t++) sim.Step();
        int c = Index(sim, close);
        Assert.Equal(0, sim.Combat.VengeanceOf(c));
        Assert.Equal(0, sim.Units.AvengeMore[c]);
    }

    [Fact]
    public void WithoutTheTechOrForAnotherPlayerNobodyAvenges()
    {
        var (none, close, _, _, _) = Fall(learn: false);
        Assert.Equal(0, none.Combat.VengeanceOf(Index(none, close)));
        Assert.Equal(0, none.Combat.Avengings);

        var (other, otherClose, _, _, _) = Fall(learn: true, owner: 2); // player 2 lacks it
        Assert.Equal(0, other.Combat.VengeanceOf(Index(other, otherClose)));
        Assert.Equal(0, other.Combat.Avengings);
    }

    [Fact]
    public void AFallenMachineIsNotAvenged()
    {
        var (sim, close, _, _, _) = Fall(learn: true, unit: "battering_ram");
        Assert.Equal(0, sim.Combat.VengeanceOf(Index(sim, close)));
        Assert.Equal(0, sim.Combat.Avengings);
    }

    [Fact]
    public void TheVengeanceNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"vengeance\", \"radius\": 6", "\"type\": \"vengeance\", \"radius\": 0");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'dwarf_vengeance', effect 1:", e.Message);
    }
}
