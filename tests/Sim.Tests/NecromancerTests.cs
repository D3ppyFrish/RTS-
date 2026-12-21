using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Necromancers: a sorcerer of the dead in a ring of grave-stones in the swamp, with a guard of the dead. He walks out to
/// the place near his lair where most blood was spilled, raises its dead (a body's worth of blood each) and sends them on
/// the nearest town; hurt, he flees home; killed, every one of his dead falls.
/// </summary>
public class NecromancerTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0;

    private static Simulation Flat()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(160, 16, 96, 3));
        sim.Fog = false;
        sim.TestMode = true;
        sim.DayNight = false;
        return sim;
    }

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

    private static Lair Necromancer(Simulation sim, int x, int z, bool now = true)
    {
        var lair = sim.Monsters.Place(sim.Content.Unit("necromancer"), x, z)!;
        if (now) sim.Monsters.RouseNecromancer(lair);
        return lair;
    }

    /// <summary>Bodies' worth of blood spilled round (x, z), one pool a column apart along the row.</summary>
    private static void Battlefield(Simulation sim, int x, int z, int bodies)
    {
        for (int k = 0; k < bodies; k++)
        {
            int bx = x + k % 4 - 1, bz = z + k / 4;
            int y = Walk.GroundLevel(sim.World, bx, bz);
            sim.Blood.Spill(bx, y - 1, bz, BloodSystem.Pool, 0);
        }
    }

    private static int Stand(Simulation sim, int id) => sim.Units.X[Index(sim, id)].FloorToInt();

    [Fact]
    public void NecromancersKeepTheirLairsInTheSwamp()
    {
        var db = ContentDb.Default;
        var necro = db.Unit("necromancer");
        Assert.Equal(UnitRole.Monster, necro.Role);
        Assert.True(necro.Undead);
        Assert.False(necro.Bleeds);
        var lair = necro.Lair!;
        Assert.Equal(Biome.Swamp, lair.Biome);
        Assert.Equal(1, lair.Pack);
        Assert.Equal(0, lair.GrowTicks);
        var def = lair.Necro!;
        Assert.Equal((480 * Tps, 120 * Tps, 160, 480, 8), (def.FirstTicks, def.EveryTicks, def.Range, def.Blood, def.Field));
        Assert.Equal((6 * Tps, 6, 12, 2, 160), (def.CastTicks, def.Party, def.Most, def.Guards, def.March));
        var risen = db.Unit("risen_dead");
        Assert.Same(risen, def.Risen);
        Assert.True(risen.Undead);
        Assert.False(risen.Bleeds);
        Assert.Null(risen.Lair);
        Assert.Contains(necro, db.WildMonsters);
        Assert.DoesNotContain(risen, db.WildMonsters);
        Assert.Same(db.Relic("necro_staff"), lair.PrizeFor(db.Faction("settlers"))!.Relic);
        Assert.All(db.WildMonsters.Where(u => u != necro), u => Assert.Null(u.Lair!.Necro));
    }

    [Fact]
    public void ANecromancerIsAloneAndRaisesWhatIsAMonster()
    {
        var files = ContentTests.Files();
        files["units.json"] = files["units.json"].Replace("\"pack\": 1, \"guard\": 10, \"leash\": 16, \"reward\": { \"gold\": 180", "\"pack\": 2, \"guard\": 10, \"leash\": 16, \"reward\": { \"gold\": 180");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.Contains("unit 'necromancer', lair: a necromancer's lair (\"necro\") is the necromancer alone"));

        files = ContentTests.Files();
        files["units.json"] = files["units.json"].Replace("\"risen\": \"risen_dead\"", "\"risen\": \"wolf\"");
        e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.Contains("a necromancer's \"risen\" is \"wolf\": the dead he raises are monsters with no \"lair\""));
    }

    /// <summary>A match on the default map has necromancers in the swamp, risen with their guard at the first step.</summary>
    [Fact]
    public void TheMapHasNecromancersWhoRiseAtTheFirstStep()
    {
        var sim = new Simulation(1234, RegionGenerator.DefaultSize, RegionGenerator.DefaultHeight, RegionGenerator.DefaultSize);
        sim.SetUpUsualStart();
        var lairs = sim.Monsters.Lairs.Where(l => l.Monster.Id == "necromancer").ToList();
        Assert.NotEmpty(lairs);
        Assert.All(lairs, l => Assert.Empty(l.Pack));
        sim.Step();
        Assert.All(lairs, l =>
        {
            Assert.Single(l.Pack);
            Assert.Equal(2, l.Risen.Count);
            Assert.Empty(l.Marching);
            Assert.Equal(Biome.Swamp, sim.Map.BiomeAt(l.X, l.Z));
            foreach (var s in sim.Map.Starts)
                Assert.True(IntMath.Distance(l.X, l.Z, s.X, s.Z) >= MonsterSystem.WildStartGap);
        });
    }

    /// <summary>With no battlefield near, or too little blood on it, he stays home with his guard.</summary>
    [Fact]
    public void WithNoBattlefieldHeStaysHome()
    {
        var sim = Flat();
        var lair = Necromancer(sim, 30, 48);
        Assert.Equal(2, lair.Risen.Count);
        Battlefield(sim, 70, 48, 2); // two bodies' worth: not enough
        sim.Run(30 * Tps);
        Assert.Equal(NecroState.Home, lair.Necro);
        Assert.Equal(0, lair.Raisings);
        Assert.False(sim.Monsters.FindField(lair, lair.Monster.Lair!.Necro!, out _, out _, out _));
        // Nor before his first raising's time, however much blood there is.
        var late = Flat();
        var waiting = Necromancer(late, 30, 48, now: false);
        Battlefield(late, 70, 48, 6);
        late.Run(30 * Tps);
        Assert.Equal(NecroState.Home, waiting.Necro);
    }

    /// <summary>
    /// He walks to the battlefield with his guard, raises one of the dead for each body's worth of blood there (his guard
    /// being whole, all of them march), the blood is gone, the town's owner hears of it, and the dead batter its hall.
    /// </summary>
    [Fact]
    public void HeRaisesTheDeadOfABattlefieldAndSendsThemOnTheTown()
    {
        var sim = Flat();
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 130, 44)!;
        var lair = Necromancer(sim, 30, 48);
        Battlefield(sim, 70, 48, 4);
        RunUntil(sim, () => lair.Necro == NecroState.Going, 3 * Tps, "he sets out");
        Assert.InRange(lair.FieldX, 69, 72);
        Assert.Equal(48, lair.FieldZ);
        RunUntil(sim, () => lair.Necro == NecroState.Raising, 30 * Tps, "he raises the dead");
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.DeadRaised && e.Player == Settlers && e.Subject == lair.Id && e.Detail == 0);
        // His guard came with him.
        RunUntil(sim, () => lair.Raisings == 1, 8 * Tps, "the dead rise");
        Assert.All(lair.Risen.Take(2), id => Assert.True(Math.Abs(Stand(sim, id) - 70) <= 8, $"guard at {Stand(sim, id)}, order {sim.Units.Order[Index(sim, id)]}"));
        Assert.Equal(4, lair.Raised);
        Assert.Equal(6, lair.Risen.Count);
        Assert.Equal(4, lair.Marching.Count);
        Assert.Equal(0, sim.Monsters.BloodAround(70, 48, 8));
        RunUntil(sim, () => lair.MarchTarget == hall.Id, 2 * Tps, "the dead set out");
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.DeadRaised && e.Player == Settlers && e.Detail == 4);
        Assert.All(lair.Marching, id => Assert.True(sim.Monsters.RaisedDead(Index(sim, id), out bool m) && m));
        int hp = hall.Health;
        RunUntil(sim, () => hall.Health < hp, 60 * Tps, "the dead batter the town hall");
        // He went home, and his guard with him.
        RunUntil(sim, () => lair.Necro == NecroState.Home, 40 * Tps, "he is home again");
        Assert.True(Math.Abs(Stand(sim, lair.Pack[0]) - 30) <= MonsterSystem.HomeRadius + 1);
    }

    /// <summary>The dead do not bleed: their fall leaves no blood, so no field of theirs rises again.</summary>
    [Fact]
    public void TheDeadLeaveNoBlood()
    {
        var sim = Flat();
        var lair = Necromancer(sim, 30, 48);
        sim.Step();
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(Settlers, lair.Risen.ToArray(), SandboxAction.Kill));
        sim.Run(2 * Tps);
        Assert.Empty(lair.Risen);
        Assert.Equal(0, sim.Blood.Count);
        Assert.False(lair.Cleared);
    }

    /// <summary>He raises the heavier of two battlefields, no more than a party at a time and no more than most standing.</summary>
    [Fact]
    public void HeTakesTheBloodiestFieldAndRaisesNoMoreThanHisMost()
    {
        var sim = Flat();
        var lair = Necromancer(sim, 30, 48);
        Battlefield(sim, 60, 20, 4);
        Battlefield(sim, 64, 76, 12);
        RunUntil(sim, () => lair.Necro == NecroState.Going, 3 * Tps, "he sets out");
        Assert.InRange(lair.FieldZ, 70, 82);
        RunUntil(sim, () => lair.Raisings == 1, 60 * Tps, "the dead rise");
        Assert.Equal(6, lair.Raised); // a party at a time
        RunUntil(sim, () => lair.Necro == NecroState.Home, 60 * Tps, "home again");
        sim.Monsters.RouseNecromancer(lair);
        RunUntil(sim, () => lair.Raisings == 2, 120 * Tps, "the first field rises");
        Assert.Equal(12, lair.Risen.Count); // his most: 2 guards and 10 risen
        Assert.Equal(10, lair.Raised);
    }

    /// <summary>Hurt to half on his way, he gives up the raising and flees home.</summary>
    [Fact]
    public void HurtHeFleesHome()
    {
        var sim = Flat();
        var lair = Necromancer(sim, 30, 48);
        Battlefield(sim, 80, 48, 4);
        RunUntil(sim, () => lair.Necro == NecroState.Going, 3 * Tps, "he sets out");
        sim.Run(3 * Tps);
        int n = Index(sim, lair.Pack[0]);
        sim.Units.Hp[n] = sim.MaxHpOf(n) / 2;
        RunUntil(sim, () => lair.Necro == NecroState.Returning, 2 * Tps, "he flees");
        RunUntil(sim, () => lair.Necro == NecroState.Home, 30 * Tps, "he is home");
        Assert.Equal(0, lair.Raisings);
        Assert.True(sim.Monsters.BloodAround(80, 48, 8) >= 4 * BloodSystem.Pool);
    }

    /// <summary>Killing the necromancer clears the lair, pays its reward, and every one of his dead falls.</summary>
    [Fact]
    public void KillingHimFellsAllHisDead()
    {
        var sim = Flat();
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 130, 44)!;
        Array.Clear(hall.Stock);
        var lair = Necromancer(sim, 30, 48);
        Battlefield(sim, 70, 48, 4);
        RunUntil(sim, () => lair.Raisings == 1, 40 * Tps, "the dead rise");
        var dead = lair.Risen.ToArray();
        Assert.Equal(6, dead.Length);
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(Settlers, new[] { lair.Pack[0] }, SandboxAction.Kill));
        RunUntil(sim, () => lair.Cleared, 3 * Tps, "the lair is cleared");
        sim.Run(2 * Tps);
        Assert.All(dead, id => Assert.True(Index(sim, id) < 0));
        Assert.Empty(lair.Risen);
    }
}
