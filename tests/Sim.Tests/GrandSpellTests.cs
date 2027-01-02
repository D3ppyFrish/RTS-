using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Grand spells (see "Grand spells" in docs/rules.md, <c>Units/GrandSpellSystem.cs</c>): each faction's rare, very costly
/// spell paid in mana, channelled by a caster while everyone is warned, broken if the caster is cut down, then landing.
/// </summary>
public class GrandSpellTests
{
    private const int Ground = 3;
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(string faction, string rival = "settlers", int size = 96)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = false;
        sim.SetFaction(0, faction);
        sim.SetFaction(1, rival);
        sim.GrandSpells.WakeTicks = 0;
        return sim;
    }

    private static int I(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static void Hold(Simulation sim, int player, params int[] ids) =>
        sim.Schedule(sim.Tick, new StanceCommand(player, ids, UnitStance.Hold));

    /// <summary>Gives player 0 the mana for it, works it on (x, z) and runs until just after it lands.</summary>
    private static GrandSpellSystem.Ritual CastAndLand(Simulation sim, int x, int z)
    {
        var def = sim.GrandSpells.SpellOf(0)!;
        sim.Economy.Player(0).Mana = Math.Max(sim.Economy.Player(0).Mana, def.Mana);
        Assert.Equal(GrandSpellResult.Ok, sim.GrandSpells.CanCast(0, x, z));
        sim.Schedule(sim.Tick, new GrandSpellCommand(0, x, z));
        sim.Run(1);
        var r = sim.GrandSpells.RitualOf(0);
        Assert.NotNull(r);
        Assert.False(r!.Landed);
        sim.Run((int)(r.Lands - sim.Tick) + 1);
        Assert.True(r.Landed);
        return r;
    }

    [Fact]
    public void EveryFactionHasAGrandSpellOfItsOwnWorthSavingFor()
    {
        var content = ContentDb.Default;
        var kinds = new List<GrandSpellKind>();
        foreach (var f in content.Factions)
        {
            Assert.NotNull(f.GrandSpell);
            var g = f.GrandSpell!;
            Assert.False(string.IsNullOrEmpty(g.Name), f.Id);
            Assert.False(string.IsNullOrEmpty(g.Description), f.Id);
            Assert.True(g.Mana >= 250, f.Id); // far dearer than any other spell
            Assert.True(g.ChannelTicks >= 3 * Tps, f.Id); // time to see it coming and cut the caster down
            Assert.True(g.WaitTicks >= 120 * Tps, f.Id);
            kinds.Add(g.Kind);
        }
        Assert.Equal(kinds.Count, kinds.Distinct().Count());
        Assert.Equal(GrandSpellKind.Mark, content.Faction("kage").GrandSpell!.Kind);
        Assert.Equal("wild_huntsman", content.Faction("fey").GrandSpell!.Unit);
        Assert.Contains("spitter", content.Faction("deepfolk").GrandSpell!.Casters);
    }

    [Fact]
    public void AGrandSpellNeedsTheMatchAwakeTheManaAndACasterInReach()
    {
        var sim = Flat("settlers");
        sim.GrandSpells.WakeTicks = 30 * Tps;
        var def = sim.GrandSpells.SpellOf(0)!;
        sim.Economy.Player(0).Mana = 0;
        Assert.Equal(GrandSpellResult.Asleep, sim.GrandSpells.CanCast(0));
        sim.Run(30 * Tps);
        Assert.Equal(GrandSpellResult.NoMana, sim.GrandSpells.CanCast(0));
        sim.Economy.Player(0).Mana = def.Mana;
        Assert.Equal(GrandSpellResult.NoCaster, sim.GrandSpells.CanCast(0));
        int mage = sim.SpawnUnit(0, "mage", 20, 20, Stand);
        Assert.Equal(GrandSpellResult.Ok, sim.GrandSpells.CanCast(0));
        Assert.Equal(GrandSpellResult.TooFar, sim.GrandSpells.CanCast(0, 20 + GrandSpellSystem.Reach + 5, 20));
        Assert.Equal(GrandSpellResult.NotSeen, sim.GrandSpells.CanCast(0, -3, 20));
        Assert.Equal(mage, sim.Units.Id[sim.GrandSpells.CasterFor(0, 30, 20)]);
        // A spearman cannot lead it; the Deepfolk's spitters can.
        var deep = Flat("deepfolk");
        deep.SpawnUnit(0, "skitterling", 20, 20, Stand);
        deep.Economy.Player(0).Mana = 1000;
        Assert.Equal(GrandSpellResult.NoCaster, deep.GrandSpells.CanCast(0));
        deep.SpawnUnit(0, "spitter", 22, 20, Stand);
        deep.Economy.Player(0).Mana = 1000;
        Assert.Equal(GrandSpellResult.Ok, deep.GrandSpells.CanCast(0));
    }

    [Fact]
    public void TheCasterChannelsItWhileEveryoneIsWarnedThenItLandsAndWaits()
    {
        var sim = Flat("settlers");
        var def = sim.GrandSpells.SpellOf(0)!;
        int mage = sim.SpawnUnit(0, "mage", 20, 20, Stand);
        sim.Economy.Player(0).Mana = def.Mana + 7;
        sim.Schedule(sim.Tick, new GrandSpellCommand(0, 30, 20));
        sim.Run(1);
        Assert.Equal(7, sim.Economy.Player(0).Mana); // paid at once
        var r = sim.GrandSpells.RitualOf(0)!;
        Assert.Equal(mage, r.Caster);
        Assert.True(sim.GrandSpells.Channelling(I(sim, mage)));
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.GrandSpellComing && e.Player == 1 && e.Subject == 0);
        // Ordered away, it stays: the caster stands and channels.
        sim.Schedule(sim.Tick, new MoveCommand(0, new[] { mage }, 60, 60));
        sim.Run(def.ChannelTicks / 2);
        Assert.Equal(20, sim.Units.X[I(sim, mage)].FloorToInt());
        sim.Run((int)(r.Lands - sim.Tick) + 1);
        Assert.True(r.Landed);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.GrandSpellLanded && e.Player == 0);
        Assert.False(sim.GrandSpells.Channelling(I(sim, mage)));
        sim.Economy.Player(0).Mana = def.Mana;
        Assert.Equal(GrandSpellResult.Waiting, sim.GrandSpells.CanCast(0));
        Assert.True(sim.GrandSpells.WaitLeft(0) > def.WaitTicks - 2 * Tps);
    }

    [Fact]
    public void CuttingTheCasterDownBreaksTheRitualAndHalfTheManaIsLost()
    {
        var sim = Flat("kage");
        var def = sim.GrandSpells.SpellOf(0)!;
        int caster = sim.SpawnUnit(0, "shadow_caster", 20, 20, Stand);
        int foe = sim.SpawnUnit(1, "spearman", 34, 20, Stand);
        sim.Economy.Player(0).Mana = def.Mana;
        sim.Schedule(sim.Tick, new GrandSpellCommand(0, 34, 20));
        sim.Run(2);
        var r = sim.GrandSpells.RitualOf(0)!;
        sim.Units.Asleep[I(sim, caster)] = 40; // put to sleep before it lands
        sim.Run(2);
        Assert.True(r.Broken);
        Assert.Null(sim.GrandSpells.RitualOf(0));
        Assert.Equal(def.Mana / 2, sim.Economy.Player(0).Mana);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.GrandSpellBroken && e.Player == 1);
        Assert.Equal(1, sim.GrandSpells.BrokenCount);
        Assert.Equal(0, sim.GrandSpells.Landings);
        Assert.False(sim.GrandSpells.MarkedBy(I(sim, foe), 0));
    }

    [Fact]
    public void SoldiersGoForAnEnemyCasterChannellingAGrandSpell()
    {
        var sim = Flat("settlers");
        int caster = sim.SpawnUnit(0, "mage", 20, 20, Stand);
        int guard = sim.SpawnUnit(0, "spearman", 22, 20, Stand);
        int archer = sim.SpawnUnit(1, "archer", 26, 20, Stand);
        sim.Economy.Player(0).Mana = 1000;
        sim.Schedule(sim.Tick, new GrandSpellCommand(0, 30, 20));
        sim.Run(1);
        int ia = I(sim, archer), ic = I(sim, caster), ig = I(sim, guard);
        Assert.True(sim.GrandSpells.Exposed(ia, ic));
        Assert.False(sim.GrandSpells.Exposed(ia, ig));
        var def = sim.Content.Units[sim.Units.Def[ia]];
        var d = Fix64.FromInt(36);
        Assert.True(sim.Combat.TargetWeight(ia, def, ic, d) < sim.Combat.TargetWeight(ia, def, ig, d));
    }

    [Fact]
    public void MeteorsFallOverTheRingCrushingTheEnemyWhereTheyLand()
    {
        var sim = Flat("settlers");
        sim.SpawnUnit(0, "mage", 20, 40, Stand);
        int own = sim.SpawnUnit(0, "spearman", 46, 46, Stand);
        var foes = new List<int>();
        for (int k = 0; k < 6; k++) foes.Add(sim.SpawnUnit(1, "spearman", 39 + k, 40 + (k & 1), Stand));
        Hold(sim, 0, own);
        Hold(sim, 1, foes.ToArray());
        int ownHp = sim.Units.Hp[I(sim, own)];
        var r = CastAndLand(sim, 40, 40);
        var def = sim.GrandSpells.SpellOf(0)!;
        Assert.Equal(def.Most, r.Strikes.Count);
        sim.Run(def.Ticks);
        Assert.True(r.Count >= 3); // the first falls on the spot, among them
        Assert.True(foes.Sum(id => I(sim, id) < 0 ? def.Amount : sim.MaxHpOf(I(sim, id)) - sim.Units.Hp[I(sim, id)]) >= def.Amount * 3);
        Assert.True(sim.Units.Hp[I(sim, own)] >= ownHp - 30); // its own are spared the stones
        Assert.True(sim.Combat.Craters > 0);
    }

    [Fact]
    public void TheMarshStormsBoltsRunOnThroughTheWater()
    {
        var sim = Flat("reptilians");
        sim.SpawnUnit(0, "marsh_shaman", 20, 40, Stand);
        var foes = new List<int>();
        for (int k = 0; k < 4; k++)
        {
            // A shallow pool under them: they stand with their feet in the water.
            sim.World.Set(40 + k * 2, Stand, 40, BlockType.Water);
            foes.Add(sim.SpawnUnit(1, "rider", 40 + k * 2, 40, Stand));
        }
        Hold(sim, 1, foes.ToArray());
        var r = CastAndLand(sim, 40, 40);
        var def = sim.GrandSpells.SpellOf(0)!;
        sim.Run(def.Ticks);
        Assert.Equal(def.Most, r.Strikes.Count(s => s.X >= 0));
        Assert.NotEmpty(r.Struck); // run on through the water
        Assert.True(r.Count > def.Most); // more struck than bolts fell
    }

    [Fact]
    public void AcidRainBurnsAndEatsTheArmourOfThoseUnderIt()
    {
        var sim = Flat("deepfolk");
        sim.SpawnUnit(0, "spitter", 20, 40, Stand);
        int foe = sim.SpawnUnit(1, "rider", 40, 40, Stand);
        Hold(sim, 1, foe);
        int hp = sim.Units.Hp[I(sim, foe)];
        var r = CastAndLand(sim, 40, 40);
        sim.Run(3 * Tps);
        Assert.True(sim.Combat.IsCorroded(I(sim, foe)));
        Assert.True(sim.Units.Hp[I(sim, foe)] < hp);
        Assert.Equal(1, r.Count);
    }

    [Fact]
    public void TheOldWoodHoldsTheEnemyOnDryGroundAndThornsCutThem()
    {
        var sim = Flat("elves");
        sim.SpawnUnit(0, "druid", 20, 40, Stand);
        int foe = sim.SpawnUnit(1, "spearman", 40, 40, Stand);
        int hero = sim.SpawnUnit(1, "marshal", 42, 40, Stand);
        int hp = sim.Units.Hp[I(sim, foe)];
        var r = CastAndLand(sim, 40, 40);
        Assert.True(sim.Combat.IsEntangled(I(sim, foe)));
        Assert.False(sim.Combat.IsEntangled(I(sim, hero))); // heroes tear free
        sim.Schedule(sim.Tick, new MoveCommand(1, new[] { foe }, 80, 80));
        sim.Run(3 * Tps);
        Assert.True(Math.Abs(sim.Units.X[I(sim, foe)].FloorToInt() - 40) <= 1); // held where it stood
        Assert.True(sim.Units.Hp[I(sim, foe)] < hp);
        Assert.Equal(1, r.Count);
    }

    [Fact]
    public void TheGreatRuneHalvesWhatItsOwnTake()
    {
        var sim = Flat("dwarves");
        sim.SpawnUnit(0, "runesmith", 20, 40, Stand);
        int own = sim.SpawnUnit(0, "ironshield", 40, 40, Stand);
        int outside = sim.SpawnUnit(0, "ironshield", 70, 40, Stand);
        CastAndLand(sim, 40, 40);
        Assert.Equal(50, sim.GrandSpells.Guard(I(sim, own)));
        Assert.Equal(0, sim.GrandSpells.Guard(I(sim, outside)));
    }

    [Fact]
    public void TheMarkOfAThousandBladesLetsTheClanStrikeTheMarkedHarder()
    {
        var sim = Flat("kage");
        sim.SpawnUnit(0, "shadow_caster", 20, 40, Stand);
        int blade = sim.SpawnUnit(0, "kunoichi", 60, 60, Stand);
        int foe = sim.SpawnUnit(1, "spearman", 40, 40, Stand);
        int ally = sim.SpawnUnit(2, "spearman", 60, 62, Stand);
        var r = CastAndLand(sim, 40, 40);
        Assert.Equal(1, r.Count);
        Assert.True(sim.GrandSpells.MarkedBy(I(sim, foe), 0));
        Assert.Equal(60, sim.GrandSpells.MarkMore(I(sim, blade), I(sim, foe)));
        Assert.Equal(0, sim.GrandSpells.MarkMore(I(sim, ally), I(sim, foe))); // another's blades gain nothing
        Assert.True(sim.GrandSpells.Exposed(I(sim, blade), I(sim, foe)));
        sim.Run(sim.GrandSpells.SpellOf(0)!.Ticks + Tps);
        Assert.False(sim.GrandSpells.Marked(I(sim, foe)));
    }

    [Fact]
    public void TheCallOfTheWildBringsTrollsUpOutOfTheGroundForAWhile()
    {
        var sim = Flat("orcs");
        sim.SpawnUnit(0, "mage", 20, 40, Stand);
        int foe = sim.SpawnUnit(1, "spearman", 40, 40, Stand);
        var r = CastAndLand(sim, 40, 40);
        var def = sim.GrandSpells.SpellOf(0)!;
        Assert.Equal(def.Most, r.Made.Count);
        Assert.All(r.Made, id => Assert.Equal("troll", sim.Content.Units[sim.Units.Def[I(sim, id)]].Id));
        Assert.All(r.Made, id => Assert.Equal(0, sim.Units.Owner[I(sim, id)]));
        sim.Run(def.Ticks + Tps);
        Assert.All(r.Made, id => Assert.True(I(sim, id) < 0)); // gone back
    }

    [Fact]
    public void TheWildHuntRidesOutAndTheEnemyQuails()
    {
        var sim = Flat("fey");
        sim.SpawnUnit(0, "enchanter", 20, 40, Stand);
        int foe = sim.SpawnUnit(1, "spearman", 40, 40, Stand);
        int morale = sim.Units.Morale[I(sim, foe)];
        var r = CastAndLand(sim, 40, 40);
        Assert.Equal(sim.GrandSpells.SpellOf(0)!.Most, r.Made.Count);
        Assert.True(sim.Units.Morale[I(sim, foe)] < morale);
    }

    [Fact]
    public void TheReapingDrainsTheLivingMendsTheDeadAndRaisesThoseItKills()
    {
        var sim = Flat("gravebound");
        sim.SpawnUnit(0, "gravecaller", 20, 40, Stand);
        int dead = sim.SpawnUnit(0, "skeleton", 36, 45, Stand);
        int weak = sim.SpawnUnit(1, "spearman", 40, 40, Stand);
        int strong = sim.SpawnUnit(1, "rider", 42, 40, Stand);
        Hold(sim, 1, weak, strong);
        Hold(sim, 0, dead);
        sim.Units.Hp[I(sim, weak)] = 20;
        sim.Units.Hp[I(sim, dead)] = 10;
        int hp = sim.Units.Hp[I(sim, strong)];
        var r = CastAndLand(sim, 40, 40);
        sim.Run(2);
        Assert.True(I(sim, weak) < 0);
        Assert.Equal(hp - sim.GrandSpells.SpellOf(0)!.Amount, sim.Units.Hp[I(sim, strong)]);
        Assert.True(sim.Units.Hp[I(sim, dead)] > 10);
        Assert.Single(r.Made); // the spearman rose
        Assert.Equal("skeleton", sim.Content.Units[sim.Units.Def[I(sim, r.Made[0])]].Id);
    }

    [Fact]
    public void AutoCastWorksItOnABigFightACasterReaches()
    {
        var sim = Flat("settlers");
        sim.SpawnUnit(0, "mage", 20, 40, Stand);
        sim.Economy.Player(0).Mana = 1000;
        var foes = new List<int>();
        for (int k = 0; k < 8; k++) foes.Add(sim.SpawnUnit(1, "spearman", 34 + k % 4, 38 + k / 4, Stand));
        Hold(sim, 1, foes.ToArray());
        Assert.True(sim.GrandSpells.BestSpot(0, out int x, out int z));
        Assert.InRange(x, 33, 38);
        sim.Schedule(sim.Tick, new GrandSpellAutoCommand(0, true));
        sim.Run(Tps + 1);
        Assert.NotNull(sim.GrandSpells.RitualOf(0));
        // Too small a fight is left alone.
        var quiet = Flat("settlers");
        quiet.SpawnUnit(0, "mage", 20, 40, Stand);
        quiet.SpawnUnit(1, "spearman", 34, 40, Stand);
        quiet.Economy.Player(0).Mana = 1000;
        Assert.False(quiet.GrandSpells.BestSpot(0, out _, out _));
    }

    [Fact]
    public void GrandSpellCommandsRoundTripThroughTheCommandLog()
    {
        var log = new CommandLog();
        log.Add(5, new GrandSpellCommand(1, 12, 34));
        log.Add(6, new GrandSpellAutoCommand(0, true));
        var text = new System.IO.StringWriter();
        log.Write(text);
        var cmds = CommandLog.Parse(text.ToString()).Commands.Select(e => e.Command).ToList();
        Assert.Contains(new GrandSpellCommand(1, 12, 34), cmds);
        Assert.Contains(new GrandSpellAutoCommand(0, true), cmds);
    }

    [Theory]
    [InlineData(AiLevel.Easy)]
    [InlineData(AiLevel.Normal)]
    public void ComputerPlayersWorkTheirGrandSpellOnABigFight(AiLevel level)
    {
        var sim = AiTests.WithStarts(128, (20, 64), (108, 64));
        sim.GrandSpells.WakeTicks = 0;
        sim.Economy.Player(0).Mana = 1000;
        sim.SpawnUnit(0, "mage", 30, 62);
        for (int k = 0; k < 10; k++)
        {
            sim.SpawnUnit(0, "spearman", 38, 58 + k);
            sim.SpawnUnit(1, "spearman", 40, 58 + k);
        }
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { new AiPlayer(0, 1, level) }, log, () => log.Any(c => c is GrandSpellCommand), 3 * Tps);
        Assert.Contains(log, c => c is GrandSpellCommand);
    }

    [Fact]
    public void ComputerPlayersSendFightersToBreakARivalsRitual()
    {
        var sim = AiTests.WithStarts(128, (20, 64), (108, 64));
        sim.GrandSpells.WakeTicks = 0;
        sim.Economy.Player(1).Mana = 1000;
        int caster = sim.SpawnUnit(1, "mage", 60, 64);
        var archers = new List<int>();
        for (int k = 0; k < 4; k++) archers.Add(sim.SpawnUnit(0, "archer", 52, 62 + k));
        sim.Schedule(sim.Tick, new GrandSpellCommand(1, 50, 64));
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { new AiPlayer(0, 1, AiLevel.Normal) }, log,
            () => log.Any(c => c is AttackCommand a && a.Target == caster), 2 * Tps);
        Assert.Contains(log, c => c is AttackCommand a && a.Target == caster);
    }

    [Fact]
    public void ComputerPlayersKeepTheManaForTheirGrandSpellFromSmallerSpells()
    {
        var sim = Flat("kage");
        sim.SpawnUnit(0, "shadow_caster", 20, 20, Stand);
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        sim.Economy.Player(0).Mana = AiPlayer.RichMana + 10;
        Assert.False(ai.ManaToSpare(sim)); // 260 in hand, 250 kept back for the Mark
        sim.Economy.Player(0).Mana = AiPlayer.RichMana + sim.GrandSpells.SpellOf(0)!.Mana;
        Assert.True(ai.ManaToSpare(sim));
    }
}
