using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>The omens of the waking: world events through the middle of the match (see <see cref="OmenSystem"/>, issue #384).</summary>
public class OmenTests
{
    private const int Ground = 8; // flat test worlds: grass at 8, units stand at 9
    private const int P0 = 0, P1 = 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Size = 256; // the heart lies under the middle, (128, 128)

    private static Simulation WithStarts(bool awakening = true, bool dayNight = false, int dayStart = 12 * 60, ulong seed = 1)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(Size, 32, Size, Ground), seed);
        sim.Map.Starts.Add(new StartArea(P0, 24, Ground + 1, 128));
        sim.Map.Starts.Add(new StartArea(P1, 232, Ground + 1, 128));
        sim.PlaceStartingBuildings();
        sim.Awakening = awakening;
        if (dayNight)
        {
            sim.DayNight = true;
            sim.DayStart = dayStart;
        }
        return sim;
    }

    private static OmenDef Def(Simulation sim, OmenKind kind) => sim.Content.Omens.First(o => o.Kind == kind);

    private static int Crystal(Simulation sim, Omen o)
    {
        int n = 0, r = o.Def.Radius + 1;
        for (int x = o.X - r; x <= o.X + r; x++)
        for (int z = o.Z - r; z <= o.Z + r; z++)
        for (int y = 0; y <= Ground; y++)
            if (sim.World.Get(x, y, z) == BlockType.Crystal) n++;
        return n;
    }

    [Fact]
    public void TheOmensAreDataAndTheirBandCampsOutOnlyForAnOmen()
    {
        var db = ContentDb.Default;
        Assert.Equal(new[] { "falling_star", "beasts_flee", "folk_flee", "eclipse" }, db.Omens.Select(o => o.Id));
        var folk = db.Omens.First(o => o.Kind == OmenKind.Refugees);
        Assert.NotNull(folk.Band);
        Assert.True(folk.Band!.Omen);
        Assert.Equal(new[] { "wolf", "boar" }, db.Omens.First(o => o.Kind == OmenKind.Flight).Beasts.Select(u => u.Id));
        Assert.Equal(90 * Tps, db.Omens.First(o => o.Kind == OmenKind.Eclipse).Ticks);
    }

    [Fact]
    public void AnOmensBandMustBeMarkedAndItsBeastsMustHaveALair()
    {
        var files = ContentTests.Files();
        files["bands.json"] = files["bands.json"].Replace("\"omen\": true", "\"omen\": false");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("\"omen\": true", e.Message);

        files = ContentTests.Files();
        files["omens.json"] = files["omens.json"].Replace("[ \"wolf\", \"boar\" ]", "[ \"wolf\", \"spearman\" ]");
        e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("spearman", e.Message);

        files = ContentTests.Files();
        files["omens.json"] = files["omens.json"].Replace("\"seconds\": 90", "\"seconds\": 90, \"crystal\": 4");
        e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("not for a eclipse omen", e.Message);
    }

    [Fact]
    public void OmensComeOnTheClockOnlyWithTheAwakening()
    {
        var sim = WithStarts();
        var off = WithStarts(awakening: false);
        Assert.InRange(sim.Omens.NextAt, OmenSystem.FirstOmenTicks, OmenSystem.FirstOmenTicks + OmenSystem.JitterTicks);
        int ticks = (int)(OmenSystem.FirstOmenTicks + OmenSystem.JitterTicks) + 1;
        sim.Run(ticks);
        off.Run(ticks);
        // Day and night are off, so an eclipse cannot come: another takes its turn.
        Assert.Single(sim.Omens.Past);
        var omen = sim.Omens.Past[0];
        Assert.NotEqual(OmenKind.Eclipse, omen.Def.Kind);
        Assert.InRange(sim.Omens.NextAt - omen.Tick, OmenSystem.OmenGapTicks, OmenSystem.OmenGapTicks + OmenSystem.JitterTicks);
        foreach (int p in new[] { P0, P1 })
            Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.OmenCame && e.Player == p && e.Def == omen.Def.Index && e.Subject == 0);
        Assert.Empty(off.Omens.Past);
        Assert.DoesNotContain(off.Events.All, e => e.Kind == GameEventKind.OmenCame);
    }

    [Fact]
    public void NoOmensComeOnceTheDarkPowerStirs()
    {
        var sim = WithStarts();
        Assert.True(sim.Omens.Coming);
        sim.DarkPower.WakeTo(1);
        Assert.False(sim.Omens.Coming);
    }

    [Fact]
    public void AStarIsSeenFallingThenBlastsACraterAndLeavesCrystal()
    {
        var sim = WithStarts();
        var omen = sim.Omens.Call(Def(sim, OmenKind.Star))!;
        Assert.NotNull(omen);
        Assert.Equal(omen.Def.Crystal, omen.Strength);
        // Away from the starts, the buildings and the heart.
        foreach (var s in sim.Map.Starts) Assert.True(IntMath.Distance(omen.X, omen.Z, s.X, s.Z) >= OmenSystem.StartGap);
        Assert.All(sim.Buildings.All, b => Assert.True(b.ColumnDistance(omen.X, omen.Z) >= OmenSystem.BuildingGap));
        Assert.True(IntMath.Distance(omen.X, omen.Z, sim.DarkPower.HeartX, sim.DarkPower.HeartZ) > AwakeningSystem.HeartReach);
        Assert.Equal(Ground + 1, omen.Y);
        int unit = sim.SpawnUnit(P0, "spearman", omen.X, omen.Z);
        int i = sim.Units.IndexOf(unit), hp = sim.Units.Hp[i];
        // Seen falling: nothing has happened yet.
        sim.Run(OmenSystem.StarFallTicks - 1);
        Assert.False(omen.Landed);
        Assert.Equal(BlockType.Grass, sim.World.Get(omen.X, Ground, omen.Z));
        Assert.Equal(0, Crystal(sim, omen));
        sim.Run(2);
        Assert.True(omen.Landed);
        Assert.True(Walk.GroundLevel(sim.World, omen.X, omen.Z) < Ground - 1, "the crater is deepest in the middle");
        Assert.Equal(omen.Strength, Crystal(sim, omen));
        i = sim.Units.IndexOf(unit);
        Assert.True(i >= 0 && sim.Units.Hp[i] <= hp - omen.Def.Damage + 5, "whoever stands where it lands is hurt");
    }

    [Fact]
    public void EachOmenComesStrongerThanTheOneBefore()
    {
        var sim = WithStarts();
        var star = Def(sim, OmenKind.Star);
        var first = sim.Omens.Call(star)!;
        var second = sim.Omens.Call(star)!;
        Assert.Equal(star.Crystal + star.Grow, second.Strength);
        Assert.True(first.X != second.X || first.Z != second.Z);
        var flight = sim.Omens.Call(Def(sim, OmenKind.Flight))!;
        var wolf = sim.Content.Units.First(u => u.Id == "wolf");
        Assert.Equal(wolf.Lair!.Pack + 2 * flight.Def.Grow, flight.Strength);
    }

    [Fact]
    public void BeastsBurstFromTheHeartAndRunToANewDen()
    {
        var sim = WithStarts();
        int lairs = sim.Monsters.Lairs.Count;
        var omen = sim.Omens.Call(Def(sim, OmenKind.Flight))!;
        Assert.NotNull(omen);
        Assert.Equal(lairs + 1, sim.Monsters.Lairs.Count);
        var lair = sim.Monsters.Lairs.First(l => l.Id == omen.Subject);
        Assert.Equal("wolf", lair.Monster.Id);
        Assert.Equal((omen.X, omen.Z), (lair.X, lair.Z));
        Assert.Equal(omen.Strength, lair.Pack.Count);
        foreach (var s in sim.Map.Starts) Assert.True(IntMath.Distance(lair.X, lair.Z, s.X, s.Z) >= OmenSystem.StartGap);
        var dp = sim.DarkPower;
        int Far()
        {
            int i = sim.Units.IndexOf(lair.Pack[0]);
            return IntMath.Distance(sim.Units.X[i].FloorToInt(), sim.Units.Z[i].FloorToInt(), lair.X, lair.Z);
        }
        int i0 = sim.Units.IndexOf(lair.Pack[0]);
        Assert.True(IntMath.Distance(sim.Units.X[i0].FloorToInt(), sim.Units.Z[i0].FloorToInt(), dp.HeartX, dp.HeartZ) <= 24, "they rise from the Heartscar");
        int before = Far();
        sim.Run(10 * Tps);
        Assert.True(Far() < before, "they run for their new den");
        // The next flight sends the next beast.
        var next = sim.Omens.Call(Def(sim, OmenKind.Flight))!;
        Assert.Equal("boar", sim.Monsters.Lairs.First(l => l.Id == next.Subject).Monster.Id);
    }

    [Fact]
    public void FolkFleeingMakeCampAsABandAnyoneCanTalkRound()
    {
        var sim = WithStarts();
        Assert.DoesNotContain(sim.Bands.Bands, b => b.Def.Omen);
        var omen = sim.Omens.Call(Def(sim, OmenKind.Refugees))!;
        Assert.NotNull(omen);
        var band = sim.Bands.Bands[omen.Subject];
        Assert.Equal("heartland_folk", band.Def.Id);
        Assert.Equal((omen.X, omen.Y, omen.Z), (band.X, band.Y, band.Z));
        int unit = sim.SpawnUnit(P0, "spearman", band.X + 1, band.Z + 1);
        sim.Schedule(sim.Tick, new WelcomeBandCommand(P0, new[] { unit }, band.Index));
        sim.Run(3 * Tps);
        Assert.True(sim.Bands.Progress(P0, band.Index) > 0);
    }

    [Fact]
    public void AnEclipseIsNightForEveryRuleUntilItPasses()
    {
        var sim = WithStarts(dayNight: true);
        Assert.Equal(DayPart.Day, sim.Conditions.Part);
        var omen = sim.Omens.Call(Def(sim, OmenKind.Eclipse))!;
        Assert.NotNull(omen);
        Assert.Equal(-1, omen.X);
        Assert.True(sim.Conditions.Eclipsed);
        Assert.Equal(DayPart.Night, sim.Conditions.Part);
        Assert.False(sim.Conditions.InDaylight(40, Ground + 1, 40));
        Assert.Null(sim.Omens.Call(omen.Def)); // not two at once
        sim.Run(omen.Def.Ticks + 1);
        Assert.False(sim.Conditions.Eclipsed);
        Assert.Equal(DayPart.Day, sim.Conditions.Part);
    }

    [Fact]
    public void NoEclipseAtNightOrWithoutDayAndNight()
    {
        Assert.Null(WithStarts().Omens.Call(Def(WithStarts(), OmenKind.Eclipse)));
        var night = WithStarts(dayNight: true, dayStart: 0);
        Assert.Null(night.Omens.Call(Def(night, OmenKind.Eclipse)));
    }

    [Fact]
    public void TestModeCallsAnOmenAndTheReplayKeepsIt()
    {
        var sim = WithStarts();
        sim.TestMode = true;
        int star = Def(sim, OmenKind.Star).Index;
        sim.Schedule(0, new SandboxOmenCommand(P0, star));
        sim.Run(1);
        Assert.Single(sim.Omens.Past);
        var log = CommandLog.UsualStart(1, 64, 30, 64);
        log.Add(5, new SandboxOmenCommand(P0, star));
        var back = CommandLog.Parse(log.ToString()).Commands.Single().Command;
        Assert.Equal(new SandboxOmenCommand(P0, star), back);
    }

    [Fact]
    public void OmensAreTheSameOnEveryMachine()
    {
        ulong Play()
        {
            var sim = WithStarts(dayNight: true, seed: 7);
            sim.Omens.Call(Def(sim, OmenKind.Star));
            sim.Omens.Call(Def(sim, OmenKind.Flight));
            sim.Omens.Call(Def(sim, OmenKind.Refugees));
            sim.Omens.Call(Def(sim, OmenKind.Eclipse));
            sim.Run(20 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
