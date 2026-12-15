using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>The encyclopedia's pages, built from the data (issue #412).</summary>
public class CodexTests
{
    private static readonly ContentDb Db = ContentDb.Default;

    [Fact]
    public void EveryUnitBuildingAndTechHasAPage()
    {
        var units = Codex.Entries(Db, CodexSection.Units).Select(e => e.Id)
            .Concat(Codex.Entries(Db, CodexSection.Wilds).Select(e => e.Id)).ToHashSet();
        Assert.All(Db.Units, u => Assert.Contains(u.Id, units));
        var buildings = Codex.Entries(Db, CodexSection.Buildings).Select(e => e.Id).ToHashSet();
        Assert.All(Db.Buildings.Where(Codex.IsPlayerBuilding), b => Assert.Contains(b.Id, buildings));
        Assert.Equal(Db.Techs.Select(t => t.Id), Codex.Entries(Db, CodexSection.Techs).Select(e => e.Id));
        foreach (var section in new[] { CodexSection.Units, CodexSection.Buildings, CodexSection.Techs, CodexSection.Wilds })
            Assert.All(Codex.Entries(Db, section), e =>
            {
                Assert.False(string.IsNullOrWhiteSpace(e.Name));
                Assert.False(string.IsNullOrWhiteSpace(e.Summary));
                Assert.NotEmpty(e.Facts);
            });
    }

    [Fact]
    public void MonstersAreInTheWildsNotTheUnits()
    {
        var units = Codex.Entries(Db, CodexSection.Units);
        var wilds = Codex.Entries(Db, CodexSection.Wilds);
        Assert.DoesNotContain(units, e => e.Id == "wolf");
        Assert.Contains(wilds, e => e.Id == "wolf");
        Assert.All(wilds, e => Assert.Equal(UnitRole.Monster, e.Role));
        Assert.Contains("for clearing the lair", Codex.Find(Db, CodexSection.Wilds, "wolf")!.Fact("Reward")!.Text);
    }

    [Fact]
    public void AFactionsListHasItsOwnUnitsInPlaceOfThoseItReplaces()
    {
        var deep = Db.Faction("deepfolk");
        var units = Codex.Entries(Db, CodexSection.Units, deep).Select(e => e.Id).ToList();
        Assert.Contains("skitterling", units);
        Assert.Contains("worker", units);
        Assert.DoesNotContain("spearman", units);
        Assert.DoesNotContain("knight", units); // a Settler form
        var buildings = Codex.Entries(Db, CodexSection.Buildings, deep).Select(e => e.Id).ToList();
        Assert.Contains("brood_chamber", buildings);
        Assert.DoesNotContain("barracks", buildings);

        var settlers = Db.Faction("settlers");
        var theirs = Codex.Entries(Db, CodexSection.Units, settlers).Select(e => e.Id).ToList();
        Assert.Contains("spearman", theirs);
        Assert.Contains("knight", theirs);
        Assert.DoesNotContain("skitterling", theirs);
        Assert.All(Codex.Entries(Db, CodexSection.Techs, settlers), e => Assert.True(e.Faction == null || e.Faction == settlers));
        Assert.All(Db.Units.Where(u => Codex.IsPlayerUnit(u) && Codex.Has(settlers, u)), u => Assert.Contains(u.Id, theirs));
    }

    [Fact]
    public void CountersFollowTheRoleTable()
    {
        var spear = Codex.Find(Db, CodexSection.Units, "spearman")!;
        var rules = Db.Combat;
        Assert.True(rules.StrongAgainst(UnitRole.LineInfantry, UnitRole.Cavalry));
        Assert.Contains("cavalry", spear.Fact("Strong against")!.Text, System.StringComparison.OrdinalIgnoreCase);
        Assert.True(rules.StrongAgainst(UnitRole.Ranged, UnitRole.LineInfantry));
        Assert.Contains("ranged units", spear.Fact("Weak against")!.Text, System.StringComparison.OrdinalIgnoreCase);
        var sapper = Codex.Find(Db, CodexSection.Units, "sapper")!;
        Assert.Equal(rules.StrongAgainstStructures(UnitRole.Sapper), sapper.Fact("Strong against")?.Text.Contains("buildings") == true);
        Assert.Null(Codex.Find(Db, CodexSection.Units, "caravan")!.Fact("Strong against"));
    }

    [Fact]
    public void ATechsUnlocksAreWhatNameItAndItsNeedsAreLinks()
    {
        foreach (var t in Db.Techs)
        {
            var page = Codex.Find(Db, CodexSection.Techs, t.Id)!;
            var unlocks = page.Fact("Unlocks")?.Links.Select(l => l.Name).ToList() ?? new();
            Assert.Equal(Db.UnlockedBy(t), unlocks);
            var leads = page.Fact("Leads to")?.Links.Select(l => l.Id).ToList() ?? new();
            Assert.Equal(Db.LeadsTo(t).Select(x => x.Id), leads);
            var needs = page.Fact("Needs")?.Links.Select(l => l.Id).ToList() ?? new();
            Assert.Equal(t.Requires.Select(x => x.Id), needs);
        }
    }

    [Fact]
    public void EveryLinkOpensAPage()
    {
        foreach (var section in new[] { CodexSection.Units, CodexSection.Buildings, CodexSection.Techs, CodexSection.Wilds })
            foreach (var e in Codex.Entries(Db, section))
                foreach (var f in e.Facts)
                    foreach (var l in f.Links)
                    {
                        var target = Codex.Find(Db, l.Section, l.Id);
                        Assert.NotNull(target);
                        Assert.Equal(l.Section, target!.Section);
                    }
    }

    [Fact]
    public void AUnitsPageSaysWhereItIsTrainedAndWhatItBecomes()
    {
        var archer = Codex.Find(Db, CodexSection.Units, "archer")!;
        Assert.Equal("barracks", archer.Fact("Trained at")!.Links.Single().Id);
        Assert.Contains(archer.Fact("Evolves into")!.Links, l => l.Id == "longbowman");
        Assert.Equal("archer", Codex.Find(Db, CodexSection.Units, "longbowman")!.Fact("Evolves from")!.Links.Single().Id);
        Assert.Contains("hired from the", Codex.Find(Db, CodexSection.Units, "troll")!.Summary);
        Assert.Contains(Codex.Find(Db, CodexSection.Units, "wolf_rider")!.Fact("Rides")!.Links, l => l.Id == "wolf");
        var skitter = Codex.Find(Db, CodexSection.Units, "skitterling")!;
        Assert.Contains("hatch at a time", skitter.Fact("Cost")!.Text);
    }

    [Fact]
    public void ABuildingsPageListsWhatItTrainsAndItsUpgrades()
    {
        var barracks = Codex.Find(Db, CodexSection.Buildings, "barracks")!;
        Assert.Contains(barracks.Fact("Trains")!.Links, l => l.Id == "spearman");
        var withUpgrade = Db.Buildings.First(b => b.Upgrade != null);
        var page = Codex.Find(Db, CodexSection.Buildings, withUpgrade.Id)!;
        Assert.Equal(withUpgrade.Upgrade!.Id, page.Fact("Upgrades to")!.Links.Single().Id);
        Assert.Equal(withUpgrade.Id, Codex.Find(Db, CodexSection.Buildings, withUpgrade.Upgrade.Id)!.Fact("Upgraded from")!.Links.Single().Id);
        Assert.NotNull(Codex.Find(Db, CodexSection.Buildings, "house")!.Fact("Houses"));
        Assert.All(Codex.Entries(Db, CodexSection.Buildings), e => Assert.False(string.IsNullOrEmpty(e.Description), e.Id));
    }

    [Fact]
    public void SearchMatchesEveryWordAnywhereOnThePage()
    {
        var spear = Codex.Find(Db, CodexSection.Units, "spearman")!;
        Assert.True(Codex.Matches(spear, ""));
        Assert.True(Codex.Matches(spear, "SPEAR"));
        Assert.True(Codex.Matches(spear, "barracks line infantry"));
        Assert.False(Codex.Matches(spear, "spear dragon"));
        Assert.False(Codex.Matches(spear, "cavalry")); // it is strong against them, but is not one
        Assert.True(Codex.Matches(Codex.Find(Db, CodexSection.Units, "rider")!, "cavalry"));
    }

    [Fact]
    public void NumbersReadAsAPersonWouldWriteThem()
    {
        Assert.Equal("0.8 s", Codex.Seconds(16));
        Assert.Equal("20 s", Codex.Seconds(400));
        Assert.Equal("0.05 s", Codex.Seconds(1));
        Assert.Equal("1.25", Codex.Number(Fix64.FromRatio(5, 4)));
        Assert.Equal("6", Codex.Number(Fix64.FromInt(6)));
        Assert.Equal("Listening post", Codex.KindName(Economy.BuildingKind.ListeningPost));
    }
}
