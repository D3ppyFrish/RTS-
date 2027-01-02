using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Mana to spare (issue #734, <c>AI/AiPlayer.Surplus.cs</c>): with <see cref="AiPlayer.RichMana"/> in hand, Clan Kage's and
/// the Fey's computer players cast their spells on smaller targets, and step up to cast them.
/// </summary>
public class SurplusTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static (Simulation Sim, Building Hall) Start(string faction, int mana, params string[] techs)
    {
        var sim = AiTests.WithStarts(128, (30, 48));
        sim.SetFaction(0, faction);
        foreach (string t in techs) sim.Economy.Grant(0, sim.Content.Tech(t));
        sim.Economy.Player(0).Mana = mana;
        return (sim, sim.Economy.TownHall(0)!);
    }

    private static List<Command> Play(Simulation sim, AiPlayer ai, Func<List<Command>, bool> done, int ticks)
    {
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { ai }, log, () => done(log), ticks);
        return log;
    }

    [Fact]
    public void WithManaToSpareAPallGoesOnASingleShooter()
    {
        foreach (var (mana, spends, cast) in new[] { (AiPlayer.RichMana, true, true), (200, true, false), (AiPlayer.RichMana, false, false) })
        {
            var (sim, hall) = Start("kage", mana, "kage_darkness");
            int caster = sim.SpawnUnit(0, "shadow_caster", hall.X + 30, hall.Z);
            sim.SpawnUnit(1, "archer", hall.X + 38, hall.Z);
            var ai = new AiPlayer(0, 1, AiLevel.Hard) { SpendsSpareMana = spends };
            var log = Play(sim, ai, l => l.OfType<DarknessCommand>().Any(), 3 * Tps);
            var dark = log.OfType<DarknessCommand>().FirstOrDefault();
            Assert.True(cast == (dark != null), $"mana {mana}, spends {spends}: {string.Join("; ", ai.Journal.Select(j => j.Item2))}");
            if (dark != null) Assert.Equal(new[] { caster }, dark.Units);
        }
    }

    [Fact]
    public void WithManaToSpareAPallGoesOnACrowdOfRivalSoldiers()
    {
        foreach (var (mana, cast) in new[] { (AiPlayer.RichMana, true), (100, false) })
        {
            var (sim, hall) = Start("kage", mana, "kage_darkness");
            sim.SpawnUnit(0, "shadow_caster", hall.X + 30, hall.Z);
            for (int n = 0; n < AiPlayer.RichDarkCrowd; n++) sim.SpawnUnit(1, "spearman", hall.X + 38, hall.Z - 1 + n);
            var ai = new AiPlayer(0, 1, AiLevel.Normal);
            var log = Play(sim, ai, l => l.OfType<DarknessCommand>().Any(), 3 * Tps);
            var dark = log.OfType<DarknessCommand>().FirstOrDefault();
            Assert.Equal(cast, dark != null);
            if (dark != null) Assert.True(Math.Abs(dark.X - (hall.X + 38)) <= 1, "on the spearmen");
        }
    }

    [Fact]
    public void WithManaToSpareACasterStepsUpToShootersJustOutOfRangeAndDarkensThem()
    {
        var (sim, hall) = Start("kage", 400, "kage_darkness");
        var rules = sim.Content.Combat.Darkness;
        int caster = sim.SpawnUnit(0, "shadow_caster", hall.X + 30, hall.Z);
        int far = hall.X + 30 + rules.Range + AiPlayer.CastStep / 2;
        for (int n = 0; n < 2; n++) sim.SpawnUnit(1, "archer", far, hall.Z + n);
        var ai = new AiPlayer(0, 1, AiLevel.Hard);
        var log = Play(sim, ai, l => l.OfType<DarknessCommand>().Any(), 15 * Tps);
        Assert.Contains(log, c => c is MoveCommand m && m.Units.SequenceEqual(new[] { caster }) && m.X > hall.X + 30);
        Assert.True(ai.CastSteps >= 1);
        var dark = log.OfType<DarknessCommand>().FirstOrDefault();
        Assert.True(dark != null, "a pall cast once it got there");
        Assert.True(Math.Abs(dark!.X - far) <= 2, "on the archers");
    }

    [Fact]
    public void WithManaToSpareACurseGoesOnABuildingOneFighterStandsAt()
    {
        foreach (var (mana, cast) in new[] { (AiPlayer.RichMana, true), (100, false) })
        {
            var (sim, hall) = Start("kage", mana, "kage_curse");
            var store = sim.Economy.PlaceFinished(1, sim.Content.Building("storehouse"), hall.X + 34, hall.Z)!;
            sim.SpawnUnit(0, "shadow_caster", hall.X + 28, hall.Z + 2);
            sim.SpawnUnit(0, "kunoichi", store.X - 1, store.Z);
            var ai = new AiPlayer(0, 1, AiLevel.Hard);
            var log = Play(sim, ai, l => l.OfType<CurseCommand>().Any(), 3 * Tps);
            var curse = log.OfType<CurseCommand>().FirstOrDefault();
            Assert.Equal(cast, curse != null);
            if (curse != null) Assert.Equal(store.Id, curse.Building);
        }
    }

    [Fact]
    public void WithManaToSpareASleepCatchesTwoRivalSoldiers()
    {
        foreach (var (mana, cast) in new[] { (AiPlayer.RichMana, true), (200, false) })
        {
            var (sim, hall) = Start("fey", mana, "fey_slumber");
            sim.SpawnUnit(0, "enchanter", hall.X + 30, hall.Z);
            for (int n = 0; n < AiPlayer.RichSleepLeast; n++) sim.SpawnUnit(1, "spearman", hall.X + 38, hall.Z + n);
            var ai = new AiPlayer(0, 1, AiLevel.Normal);
            var log = Play(sim, ai, l => l.OfType<SlumberCommand>().Any(), 3 * Tps);
            Assert.Equal(cast, log.OfType<SlumberCommand>().Any());
        }
    }

    [Fact]
    public void WithManaToSpareIllusionsAreWovenAtARivalFurtherOff()
    {
        int off = (AiPlayer.GlamourClose + AiPlayer.RichGlamourClose) / 2;
        foreach (var (mana, cast) in new[] { (AiPlayer.RichMana, true), (100, false) })
        {
            var (sim, hall) = Start("fey", mana, "fey_glamour");
            sim.SpawnUnit(0, "enchanter", hall.X + 30, hall.Z);
            sim.SpawnUnit(1, "spearman", hall.X + 30 + off, hall.Z);
            var ai = new AiPlayer(0, 1, AiLevel.Normal);
            var log = Play(sim, ai, l => l.OfType<GlamourCommand>().Any(), Tps);
            Assert.Equal(cast, log.OfType<GlamourCommand>().Any());
            Assert.Equal(cast ? 1 : 0, ai.GlamoursCast);
        }
    }

    [Fact]
    public void WithManaToSpareTheBarracksLeansOnUnitsPaidInMana()
    {
        var (sim, _) = Start("fey", 100);
        var ai = new AiPlayer(0, 1, AiLevel.Hard);
        var wisp = sim.Content.Unit("wisp");
        long poor = ai.TrainWeight(sim, wisp);
        Assert.True(poor > 0);
        sim.Economy.Player(0).Mana = AiPlayer.RichMana;
        Assert.Equal(Math.Max(1, poor * AiPlayer.RichManaPercent / 100), ai.TrainWeight(sim, wisp));
        ai.SpendsSpareMana = false;
        Assert.Equal(poor, ai.TrainWeight(sim, wisp));
    }
}
