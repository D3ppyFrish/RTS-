using System;
using Rts.Sim.AI;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Elemental combos (see "Elemental combos" in docs/rules.md, <c>CombatSystem.Elements.cs</c>): lightning runs through
/// water, an ice bridge freezes the enemies wading where it forms, a heavy blow shatters the frozen, and fire melts ice.
/// </summary>
public class ElementTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int P = 0, Enemy = 1;
    // A shallow river, one block deep, from z 28 to 33 across the map: units wade it with their feet at level 3.
    private const int RiverZ1 = 28, RiverZ2 = 33;

    private static Simulation River(int size = 64, int z1 = RiverZ1, int z2 = RiverZ2)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = false;
        for (int x = 0; x < size; x++)
        for (int z = z1; z <= z2; z++)
            sim.World.Set(x, Ground, z, BlockType.Water);
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    /// <summary>A unit wading in the river at (x, z), holding its ground, too tough to die here.</summary>
    private static int Wader(Simulation sim, int owner, string unit, int x, int z, int hp = 10000)
    {
        int id = sim.SpawnUnit(owner, unit, x, z, Ground);
        int i = Index(sim, id);
        sim.Units.Hp[i] = hp;
        sim.Units.Stance[i] = UnitStance.Hold;
        return id;
    }

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    [Fact]
    public void TheMagesBlastsAreChargedWithLightning()
    {
        var db = Content.ContentDb.Default;
        Assert.True(db.Unit("mage").Lightning);
        Assert.True(db.Unit("battle_mage").Lightning);
        Assert.True(db.Unit("archmage").Lightning);
        Assert.False(db.Unit("archer").Lightning);
        Assert.True(CombatSystem.Shatters(db.Unit("knight"))); // heavy infantry
        Assert.True(CombatSystem.Shatters(db.Unit("ogre_brute"))); // crushing blows
        Assert.False(CombatSystem.Shatters(db.Unit("archer")));
    }

    /// <summary>A mage's blast on an enemy wading runs through the water to the other enemies in it, but not to one on the bank.</summary>
    [Fact]
    public void LightningRunsThroughTheWaterToEveryEnemyWadingNearby()
    {
        var sim = River();
        int mage = sim.SpawnUnit(P, "mage", 30, 22);
        int struck = Wader(sim, Enemy, "spearman", 30, 29);
        int wet = Wader(sim, Enemy, "spearman", 33, 30); // 3 columns off, in the water
        int far = Wader(sim, Enemy, "spearman", 38, 30); // 8 off: out of reach of the charge
        int dry = sim.SpawnUnit(Enemy, "spearman", 32, 26); // on the bank, 3 off
        sim.Units.Hp[Index(sim, dry)] = 10000;
        sim.Units.Stance[Index(sim, dry)] = UnitStance.Hold;
        sim.Schedule(0, new AttackCommand(P, new[] { mage }, struck));
        RunUntil(sim, () => sim.Combat.Conducted > 0, 20 * Tps, "the blast ran through the water");
        sim.Step();
        Assert.Equal(1, sim.Combat.Conducted);
        Assert.True(sim.Units.Hp[Index(sim, wet)] < 10000, "the one wading beside it was struck");
        Assert.Equal(10000, sim.Units.Hp[Index(sim, far)]);
        Assert.Equal(10000, sim.Units.Hp[Index(sim, dry)]);
        var r = Assert.Single(sim.Combat.Reactions, x => x.Kind == ReactionKind.Conduct);
        Assert.Equal(wet, r.Unit);
    }

    /// <summary>The charge stuns them for a moment: they neither walk nor strike.</summary>
    [Fact]
    public void TheChargeJoltsThoseInTheWater()
    {
        var sim = River();
        int mage = sim.SpawnUnit(P, "mage", 30, 22);
        int struck = Wader(sim, Enemy, "spearman", 30, 29);
        int wet = Wader(sim, Enemy, "spearman", 32, 30);
        sim.Schedule(0, new AttackCommand(P, new[] { mage }, struck));
        RunUntil(sim, () => sim.Combat.Conducted > 0, 20 * Tps, "the blast ran through the water");
        int w = Index(sim, wet);
        Assert.True(sim.Units.Stunned[w] > 0);
        Assert.True(sim.Units.Cooldown[w] > Tps / 2);
    }

    /// <summary>A storm's bolt striking the water runs through it to everyone wading round it, whoever they are.</summary>
    [Fact]
    public void ABoltStrikingTheRiverShocksEveryoneWadingNearIt()
    {
        var sim = River(z1: 15, z2: 45); // a broad shallow lake: no bank within the bolt's reach to draw it
        int near = Wader(sim, P, "spearman", 34, 30, hp: 100);
        int enemy = Wader(sim, Enemy, "spearman", 26, 31, hp: 100);
        int far = Wader(sim, P, "spearman", 45, 30, hp: 100);
        var s = sim.Lightning.StrikeAt(30, 30);
        Assert.NotNull(s);
        sim.Step();
        Assert.Equal(100 - CombatSystem.StrikeDamage, sim.Units.Hp[Index(sim, near)]);
        Assert.Equal(100 - CombatSystem.StrikeDamage, sim.Units.Hp[Index(sim, enemy)]);
        Assert.Equal(100, sim.Units.Hp[Index(sim, far)]);
        Assert.Equal(2, sim.Combat.Conducted);
    }

    /// <summary>On dry ground nothing carries a bolt on.</summary>
    [Fact]
    public void ABoltOnDryGroundRunsNowhere()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        int a = sim.SpawnUnit(P, "spearman", 34, 30);
        sim.Lightning.StrikeAt(30, 30);
        sim.Step();
        Assert.Equal(0, sim.Combat.Conducted);
        Assert.Equal(sim.MaxHpOf(Index(sim, a)), sim.Units.Hp[Index(sim, a)]);
    }

    /// <summary>An ice bridge frozen over the river where enemies wade freezes them fast; the caster's own are lifted onto it free.</summary>
    [Fact]
    public void AnIceBridgeFreezesTheEnemiesWadingWhereItForms()
    {
        var sim = River();
        int mage = sim.SpawnUnit(P, "mage", 30, 24);
        int foe = Wader(sim, Enemy, "spearman", 30, 30);
        int friend = Wader(sim, P, "spearman", 31, 31);
        int beside = Wader(sim, Enemy, "spearman", 36, 30); // wading, but where no ice forms
        sim.Schedule(0, new IceBridgeCommand(P, new[] { mage }, 30, 26, 30, 35));
        sim.Step();
        int f = Index(sim, foe);
        Assert.True(sim.Combat.IsFrozen(f));
        Assert.Equal(Stand, sim.Units.Y[f]);
        Assert.Equal(BlockType.Ice, sim.World.Get(30, Ground, 30));
        Assert.False(sim.Combat.IsFrozen(Index(sim, friend)));
        Assert.Equal(Stand, sim.Units.Y[Index(sim, friend)]);
        Assert.False(sim.Combat.IsFrozen(Index(sim, beside)));
        Assert.Equal(1, sim.Combat.FrozenFast);
        // The mage walks off, so its blasts do not shatter the ice before the time is up.
        int m = Index(sim, mage);
        (sim.Units.X[m], sim.Units.Z[m]) = (Fix64.FromInt(5), Fix64.FromInt(5));
        Assert.Equal(1, sim.Spells.FrozenIn);

        // Frozen, it neither walks nor strikes, then goes free.
        var (x, z) = (sim.Units.X[f], sim.Units.Z[f]);
        sim.Schedule(sim.Tick, new MoveCommand(Enemy, new[] { foe }, 30, 40));
        for (int t = 0; t < CombatSystem.FreezeTicks - 2 * Tps; t++)
        {
            sim.Step();
            f = Index(sim, foe);
            Assert.True(sim.Combat.IsFrozen(f), $"tick {t}: y {sim.Units.Y[f]} x {sim.Units.X[f]} z {sim.Units.Z[f]} under {sim.World.Get(sim.Units.X[f].FloorToInt(), sim.Units.Y[f] - 1, sim.Units.Z[f].FloorToInt())}");
        }
        Assert.True(sim.Combat.IsFrozen(f));
        Assert.Equal((x, z), (sim.Units.X[f], sim.Units.Z[f]));
        sim.Run(3 * Tps);
        Assert.False(sim.Combat.IsFrozen(Index(sim, foe)));
    }

    /// <summary>A heavy blow on the frozen shatters the ice round it: twice the damage, and it is free.</summary>
    [Fact]
    public void AHeavyBlowShattersTheFrozenForDoubleDamage()
    {
        int Blow(bool frozen, out Simulation sim, out int foe)
        {
            sim = River();
            int mage = sim.SpawnUnit(P, "mage", 30, 24);
            foe = Wader(sim, Enemy, "archer", 30, 29);
            if (frozen)
            {
                sim.Schedule(0, new IceBridgeCommand(P, new[] { mage }, 30, 26, 30, 35));
                sim.Step();
                Assert.True(sim.Combat.IsFrozen(Index(sim, foe)));
            }
            int knight = sim.SpawnUnit(P, "knight", 30, 28, frozen ? Stand : Ground);
            sim.Schedule(sim.Tick, new AttackCommand(P, new[] { knight }, foe));
            var s = sim;
            int id = foe;
            RunUntil(s, () => s.Units.Hp[s.Units.IndexOf(id)] < 10000, 10 * Tps, "the knight struck");
            return 10000 - sim.Units.Hp[Index(sim, foe)];
        }
        int plain = Blow(false, out var dry, out _);
        int shattering = Blow(true, out var sim, out int frozenFoe);
        Assert.Equal(0, dry.Combat.Shattered);
        Assert.Equal(1, sim.Combat.Shattered);
        Assert.False(sim.Combat.IsFrozen(Index(sim, frozenFoe)));
        Assert.InRange(shattering * 10, plain * 16, plain * 25); // twice as hard, give or take where it lands
        Assert.Contains(sim.Combat.Reactions, r => r.Kind == ReactionKind.Shatter && r.Unit == frozenFoe);
    }

    /// <summary>A fire pot landing on an ice bridge melts it there: the enemy crossing falls in, and the frozen go free.</summary>
    [Fact]
    public void FireMeltsTheIceUnderThoseOnIt()
    {
        var sim = River();
        int mage = sim.SpawnUnit(P, "mage", 30, 24);
        int foe = Wader(sim, Enemy, "spearman", 30, 30);
        sim.Schedule(0, new IceBridgeCommand(P, new[] { mage }, 30, 26, 30, 35));
        sim.Step();
        Assert.True(sim.Combat.IsFrozen(Index(sim, foe)));
        int pots = sim.SpawnUnit(P, "siege_engineer", 30, 23);
        sim.Schedule(sim.Tick, new AttackCommand(P, new[] { pots }, foe));
        RunUntil(sim, () => sim.Combat.Melted > 0, 20 * Tps, "the fire pot melted the ice");
        sim.Step();
        int f = Index(sim, foe);
        Assert.NotEqual(BlockType.Ice, sim.World.Get(30, Ground, 30));
        Assert.Equal(BlockType.Water, sim.World.Get(30, Ground, 30));
        Assert.Equal(Ground, sim.Units.Y[f]); // back down wading
        Assert.False(sim.Combat.IsFrozen(f));
        Assert.True(sim.Spells.IceBridges.Count == 0 || sim.Spells.IceBridges[0].Blocks.Count < 18);
    }

    /// <summary>Battle sense counts an enemy it can set off a combo on as nearer: a mage shoots the one in the water.</summary>
    [Fact]
    public void SoldiersLookForTheCombos()
    {
        var sim = River();
        int mage = sim.SpawnUnit(P, "mage", 30, 24);
        int knight = sim.SpawnUnit(P, "knight", 10, 10);
        int wet = Wader(sim, Enemy, "spearman", 31, 29);
        int dry = sim.SpawnUnit(Enemy, "spearman", 30, 26);
        int m = Index(sim, mage), k = Index(sim, knight);
        var mageDef = sim.Content.Units[sim.Units.Def[m]];
        Assert.True(sim.Combat.Combo(m, mageDef, Index(sim, wet)));
        Assert.False(sim.Combat.Combo(m, mageDef, Index(sim, dry)));
        var d = Fix64.FromInt(25);
        Assert.True(sim.Combat.TargetWeight(m, mageDef, Index(sim, wet), d) < sim.Combat.TargetWeight(m, mageDef, Index(sim, dry), d));
        var knightDef = sim.Content.Units[sim.Units.Def[k]];
        Assert.False(sim.Combat.Combo(k, knightDef, Index(sim, wet)));
        sim.Units.Frozen[Index(sim, wet)] = 10;
        Assert.True(sim.Combat.Combo(k, knightDef, Index(sim, wet)));
    }

    /// <summary>Auto-cast: a mage freezes the river under the enemies wading it.</summary>
    [Fact]
    public void AutoCastMagesFreezeEnemiesWadingTheRiver()
    {
        var sim = River();
        sim.Economy.Player(P).Mana = 200;
        int mage = sim.SpawnUnit(P, "mage", 30, 22);
        sim.Units.AutoCast[Index(sim, mage)] = true;
        sim.Units.Stance[Index(sim, mage)] = UnitStance.Hold;
        for (int k = 0; k < 3; k++) Wader(sim, Enemy, "spearman", 29 + k, 30);
        RunUntil(sim, () => sim.Combat.FrozenFast >= 2, 5 * Tps, "the mage froze them");
        Assert.Single(sim.Spells.IceBridges);
    }

    /// <summary>Computer players from Normal up freeze the enemies wading near their mages too.</summary>
    [Fact]
    public void ComputerMagesFreezeEnemiesWadingTheRiver()
    {
        var sim = River();
        sim.Economy.Player(P).Mana = 200;
        var ai = new AiPlayer(P, 1, AiLevel.Normal);
        int mage = sim.SpawnUnit(P, "mage", 30, 22);
        int[] foes = new int[3];
        for (int k = 0; k < 3; k++) foes[k] = Wader(sim, Enemy, "spearman", 29 + k, 30);
        var idx = new System.Collections.Generic.List<int>();
        foreach (int id in foes) idx.Add(Index(sim, id));
        var sent = new System.Collections.Generic.List<Command>();
        ai.IceTraps(sim, new System.Collections.Generic.List<int> { mage }, idx, new System.Collections.Generic.List<int>(), sent.Add);
        var c = Assert.IsType<IceBridgeCommand>(Assert.Single(sent));
        sim.Schedule(sim.Tick, c);
        sim.Step();
        Assert.True(sim.Combat.FrozenFast >= 2);
        Assert.Equal(1, ai.IceTrapsCast);
    }
}
