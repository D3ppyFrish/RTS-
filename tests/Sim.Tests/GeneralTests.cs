using System;
using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The general (see "The general" under Armies in docs/rules.md, <c>ArmySystem.General.cs</c>): armies put under it get
/// their goals from the war the player picks, home comes first, and an order of the player's to one of them wins.
/// </summary>
public class GeneralTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation World(out Building hall)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(160, 16, 160, 3));
        sim.Fog = false;
        hall = sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 10, 10)!;
        return sim;
    }

    private static (int X, int Z) Mid(Building b) => ((b.X + b.MaxX) / 2, (b.Z + b.MaxZ) / 2);

    private static Army Form(Simulation sim, int men, int x, int z, int owner = 0, string unit = "spearman")
    {
        var ids = new int[men];
        for (int k = 0; k < men; k++) ids[k] = sim.SpawnUnit(owner, unit, x + k % 3 * 2, z + k / 3 * 2);
        sim.Schedule(sim.Tick, new ArmyCommand(owner, ids, 0));
        sim.Step();
        return sim.Armies.Of(ids[0])!;
    }

    private static void Command(Simulation sim, params Army[] armies)
    {
        sim.Schedule(sim.Tick, new ArmyGeneralCommand(0, armies.Select(a => a.Id).ToArray(), true));
        sim.Step();
    }

    private static void War(Simulation sim, WarStrategy s, int x = 0, int z = 0)
    {
        sim.Schedule(sim.Tick, new GeneralCommand(0, s, x, z));
        sim.Step();
    }

    private static void Foes(Simulation sim, int n, int x, int z, int owner = 1, string unit = "spearman")
    {
        for (int k = 0; k < n; k++) sim.SpawnUnit(owner, unit, x + k % 4 * 2, z + k / 4 * 2);
    }

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}. General says: {sim.Armies.Says(sim.Armies.GeneralOf(0)!)}");
    }

    [Fact]
    public void ArmiesPutUnderTheGeneralAreAppointedToDefendTheLandsAndPostedOverTheTowns()
    {
        var sim = World(out var hall);
        var second = sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 80, 80)!;
        var a = Form(sim, 3, 30, 30);
        var b = Form(sim, 3, 40, 40);
        Command(sim, a, b);
        var g = sim.Armies.GeneralOf(0);
        Assert.NotNull(g);
        Assert.Equal(WarStrategy.Defend, g!.Strategy);
        sim.Run(LookTicks);
        Assert.All(new[] { a, b }, x => Assert.Equal(ArmyGoal.DefendTowns, x.Goal));
        Assert.Equal(new[] { hall.Id, second.Id }.OrderBy(i => i), new[] { a.TaskTarget, b.TaskTarget }.OrderBy(i => i));
        Assert.Equal(GeneralNote.Guarding, g.Note);
        Assert.Contains("2 armies posted over 2 towns", sim.Armies.Says(g));

        // Taken out from under it, an army keeps its goal and the general leaves it alone.
        sim.Schedule(sim.Tick, new ArmyGeneralCommand(0, new[] { b.Id }, false));
        sim.Step();
        Assert.False(b.UnderGeneral);
        Assert.Equal(new[] { a }, sim.Armies.Commanded(0));
        // Dismissed, the general is gone.
        War(sim, WarStrategy.None);
        Assert.Null(sim.Armies.GeneralOf(0));
        Assert.False(a.UnderGeneral);
    }

    private const int LookTicks = ArmySystem.LookSeconds * Tps + 2;

    [Fact]
    public void AnOrderOfThePlayersToAnArmyWinsAndTakesItOutOfTheGeneralsCommand()
    {
        var sim = World(out _);
        var a = Form(sim, 3, 30, 30);
        Command(sim, a);
        sim.Run(LookTicks);
        Assert.Equal(ArmyGoal.DefendTowns, a.Goal);
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, a.Id, ArmyGoal.Hold, 60, 60));
        sim.Step();
        Assert.False(a.UnderGeneral);
        var g = sim.Armies.GeneralOf(0)!;
        Assert.Equal(GeneralNote.NoArmies, g.Note); // none left under it
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.GeneralNews && e.Def == (int)GeneralNote.TookCharge && e.Subject == a.Id);
        sim.Run(5 * LookTicks);
        Assert.Equal(ArmyGoal.Hold, a.Goal);
        Assert.Equal((60, 60), (a.X, a.Z));

        // A charge or a retreat is the player's say too.
        Command(sim, a);
        Assert.True(a.UnderGeneral);
        sim.Schedule(sim.Tick, new ArmyCallCommand(0, a.Id, ArmyCall.Retreat));
        sim.Step();
        Assert.False(a.UnderGeneral);
    }

    [Fact]
    public void ATownTheEnemyOutweighsIsSentHelpFromAnArmyOutRaiding()
    {
        var sim = World(out var hall);
        sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 140, 140);
        var guard = Form(sim, 2, 16, 24);   // at home
        var raider = Form(sim, 8, 70, 60);  // out in the field
        Command(sim, guard, raider);
        War(sim, WarStrategy.WearDown);
        sim.Run(LookTicks);
        Assert.Equal(GeneralTask.Guard, guard.Task);
        Assert.NotEqual(GeneralTask.Reinforce, raider.Task);
        var (hx, hz) = Mid(hall);
        Foes(sim, 4, hx + 6, hz + 8);
        RunUntil(sim, () => raider.Task == GeneralTask.Reinforce, 3 * LookTicks, "help sent to the raided town");
        Assert.Equal(hall.Id, raider.TaskTarget);
        Assert.Equal((ArmyGoal.Hold, hx, hz), (raider.Goal, raider.X, raider.Z));
        var g = sim.Armies.GeneralOf(0)!;
        Assert.Equal(GeneralNote.Reinforcing, g.Note);
        Assert.Contains("outweighed", sim.Armies.Says(g));
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.GeneralNews && e.Def == (int)GeneralNote.Reinforcing && e.Subject == raider.Id);
    }

    [Fact]
    public void AnEnemyTooStrongForThemAllIsMetByEveryArmyTogetherAtTheTown()
    {
        var sim = World(out var hall);
        var a = Form(sim, 2, 60, 20);
        var b = Form(sim, 2, 20, 60);
        Command(sim, a, b);
        sim.Run(LookTicks);
        var (hx, hz) = Mid(hall);
        Foes(sim, 16, hx + 6, hz + 8, unit: "knight");
        RunUntil(sim, () => sim.Armies.GeneralOf(0)!.Note == GeneralNote.Concentrating, 3 * LookTicks, "every army called to the town");
        Assert.All(new[] { a, b }, x => Assert.Equal((ArmyGoal.Hold, hx, hz), (x.Goal, x.X, x.Z)));
    }

    [Fact]
    public void DefendingAnEnemyForceInOurLandsWeOutweighIsDrivenOff()
    {
        var sim = World(out var hall);
        var a = Form(sim, 8, 30, 30);
        Command(sim, a);
        sim.Run(LookTicks);
        var (hx, hz) = Mid(hall);
        Foes(sim, 2, hx + 40, hz + 20); // in our lands, outside the town
        RunUntil(sim, () => a.Task == GeneralTask.StrikeBack, 3 * LookTicks, "sent at the enemy force");
        Assert.Equal(ArmyGoal.Hold, a.Goal);
        Assert.Equal(GeneralNote.StrikingBack, sim.Armies.GeneralOf(0)!.Note);
    }

    [Fact]
    public void WearingThemDownOneArmyGuardsHomeAndTheRestRaidOutlyingBuildingsNotTheirTownHall()
    {
        var sim = World(out var hall);
        var theirHall = sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 130, 130)!;
        var farm = sim.Economy.PlaceFinished(1, sim.Content.Building("house"), 100, 40)!;   // far from their hall
        var close = sim.Economy.PlaceFinished(1, sim.Content.Building("house"), 120, 140)!; // in their town
        var home = Form(sim, 4, 20, 24);
        var raider = Form(sim, 4, 60, 30);
        Command(sim, home, raider);
        War(sim, WarStrategy.WearDown);
        sim.Run(LookTicks);
        Assert.Equal(GeneralTask.Guard, home.Task);
        Assert.Equal(ArmyGoal.DefendTowns, home.Goal);
        Assert.Equal(GeneralTask.Raid, raider.Task);
        Assert.Equal(farm.Id, raider.TaskTarget);
        Assert.Equal(ArmyGoal.AttackTown, raider.Goal);
        var g = sim.Armies.GeneralOf(0)!;
        Assert.Equal(GeneralNote.Raiding, g.Note);
        Assert.Contains("raiding a house", sim.Armies.Says(g));
        _ = (theirHall, close, hall);
    }

    [Fact]
    public void ARaidThatMeetsTooStrongADefenceIsLeftAndTheBuildingAvoided()
    {
        var sim = World(out _);
        sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 140, 140);
        var farm = sim.Economy.PlaceFinished(1, sim.Content.Building("house"), 90, 30)!;
        var raider = Form(sim, 4, 60, 30);
        Command(sim, raider);
        War(sim, WarStrategy.WearDown);
        sim.Run(LookTicks);
        Assert.Equal(farm.Id, raider.TaskTarget);
        // Defenders come out, far too many for it: it falls back outmatched and the general looks elsewhere.
        Foes(sim, 14, 84, 26, unit: "knight");
        RunUntil(sim, () => sim.Armies.GeneralOf(0)!.Avoided.Any(v => v.Building == farm.Id), 40 * Tps, "the raid beaten off");
        Assert.NotEqual(farm.Id, raider.TaskTarget);
    }

    [Fact]
    public void TakingATownTheyGatherThenStrikeTogetherAsOneHostOnceStrongEnough()
    {
        var sim = World(out _);
        var theirs = sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 120, 120)!;
        var (tx, tz) = Mid(theirs);
        var a = Form(sim, 5, 60, 70);
        var b = Form(sim, 5, 70, 60);
        Command(sim, a, b);
        War(sim, WarStrategy.TakeTown, tx, tz);
        sim.Run(LookTicks);
        var g = sim.Armies.GeneralOf(0)!;
        Assert.All(new[] { a, b }, x => Assert.Equal((GeneralTask.Gather, ArmyGoal.Hold), (x.Task, x.Goal)));
        Assert.Equal((g.StageX, g.StageZ), (a.X, a.Z));
        Assert.True(Math.Abs(IntMath.Distance(g.StageX, g.StageZ, tx, tz) - ArmySystem.StageBack) <= 2);
        RunUntil(sim, () => g.Striking, 60 * Tps, "the attack");
        Assert.All(new[] { a, b }, x => Assert.Equal((GeneralTask.Strike, ArmyGoal.AttackTown), (x.Task, x.Goal)));
        Assert.NotEqual(0, g.HostId);
        Assert.Equal(g.HostId, a.Host);
        Assert.Equal(g.HostId, b.Host);
        Assert.Equal(GeneralNote.Attacking, g.Note);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.GeneralNews && e.Def == (int)GeneralNote.Attacking);
    }

    [Fact]
    public void AnArmySentToAttackATownItHasNotSeenGoesThereAndAttacksRatherThanHoldingAtOnce()
    {
        // With fog of war, an attack on a town not scouted yet: nothing of the enemy's is seen there when the order is
        // given, which once made the army hold the place at once and stand idle by the town when it got there.
        var sim = World(out _);
        sim.Fog = true;
        var theirs = sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 120, 120)!;
        var (tx, tz) = Mid(theirs);
        var a = Form(sim, 8, 30, 30);
        Assert.False(sim.Vision.Sees(0, tx, tz));
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, a.Id, ArmyGoal.AttackTown, tx, tz));
        sim.Run(5 * Tps);
        Assert.Equal(ArmyGoal.AttackTown, a.Goal);
        RunUntil(sim, () => sim.Buildings.Get(theirs.Id) is not { } h || h.Health < h.MaxHealth, 120 * Tps, "the town hall hit");
    }

    [Fact]
    public void TakingATownTheyWaitForReinforcementsWhileItsDefenceIsTooStrong()
    {
        var sim = World(out _);
        var theirs = sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 120, 120)!;
        var (tx, tz) = Mid(theirs);
        Foes(sim, 12, tx - 8, tz - 8, unit: "knight");
        var a = Form(sim, 3, 60, 60);
        Command(sim, a);
        War(sim, WarStrategy.TakeTown, tx, tz);
        sim.Run(30 * Tps);
        var g = sim.Armies.GeneralOf(0)!;
        Assert.False(g.Striking);
        Assert.Equal(GeneralNote.BuildingUp, g.Note);
        Assert.Contains("Waiting for reinforcements", sim.Armies.Says(g));
        Assert.Equal(GeneralTask.Gather, a.Task);
        // It waits out of the town's reach, further back than the armies gather to strike.
        Assert.True(IntMath.Distance(g.StageX, g.StageZ, tx, tz) > ArmySystem.StageBack + 10, $"waits at {g.StageX},{g.StageZ}");
    }

    [Fact]
    public void ShortOfTheStrengthItTakesAnArmyWaitsWellBackAndMovesUpOnceStrongEnough()
    {
        // Playtest on the vast map: at more than half the strength but not enough, an army waited at the gathering place
        // 56 columns from the town and was picked off while the reinforcements never came.
        var sim = World(out _);
        var theirs = sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 140, 140)!;
        var (tx, tz) = Mid(theirs);
        Foes(sim, 4, tx - 8, tz - 8, unit: "knight");
        var a = Form(sim, 6, 30, 30);
        Command(sim, a);
        War(sim, WarStrategy.TakeTown, tx, tz);
        var g = sim.Armies.GeneralOf(0)!;
        RunUntil(sim, () => g.Note == GeneralNote.BuildingUp, 30 * Tps, "waiting for reinforcements");
        Assert.True(IntMath.Distance(g.StageX, g.StageZ, tx, tz) > ArmySystem.StageBack + 10, $"waits at {g.StageX},{g.StageZ}");
        // Reinforcements come: strong enough now, they move up to gather and then go in together.
        var b = Form(sim, 10, 34, 30);
        Command(sim, b);
        RunUntil(sim, () => g.Striking, 150 * Tps, "the attack once strong enough");
        Assert.True(IntMath.Distance(g.StageX, g.StageZ, tx, tz) <= ArmySystem.StageBack + 2, $"gathered at {g.StageX},{g.StageZ}");
    }

    [Fact]
    public void AFailingAttackIsPulledBackAndTheNextComesFromAnotherSideThenWearsTheTownDown()
    {
        var sim = World(out _);
        var theirs = sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 120, 120)!;
        var (tx, tz) = Mid(theirs);
        var a = Form(sim, 5, 70, 80);
        var b = Form(sim, 5, 80, 70);
        Command(sim, a, b);
        War(sim, WarStrategy.TakeTown, tx, tz);
        var g = sim.Armies.GeneralOf(0)!;
        RunUntil(sim, () => g.Striking, 60 * Tps, "the attack");
        var first = (g.StageX, g.StageZ);
        // A strong defence turns out at the town: the attack fails.
        Foes(sim, 20, tx - 6, tz - 6, unit: "knight");
        RunUntil(sim, () => g.Tries == 1, 60 * Tps, "the attack called off");
        Assert.False(g.Striking);
        Assert.Equal(WarApproach.OtherSide, g.Approach);
        Assert.True(g.Defence > 0);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.GeneralNews && e.Def == (int)GeneralNote.PullingBack);
        Assert.All(sim.Armies.Commanded(0), x => Assert.Equal(GeneralTask.Gather, x.Task));
        Assert.Equal(0, g.HostId);
        // They fall back out of the town's reach to recover, further than they gathered, not to the next gathering place.
        Assert.True(g.RecoverUntil > sim.Tick);
        long Far2(int x, int z) => (long)(x - tx) * (x - tx) + (long)(z - tz) * (z - tz);
        Assert.True(Far2(g.FallX, g.FallZ) > Far2(first.StageX, first.StageZ), $"falls back to {g.FallX},{g.FallZ}");
        RunUntil(sim, () => g.Note == GeneralNote.Recovering, 4 * LookTicks, "recovering");
        Assert.Contains("fell back out of its reach to recover", sim.Armies.Says(g));
        long until = g.RecoverUntil;
        RunUntil(sim, () => g.RecoverUntil == 0, (ArmySystem.RecoverMostSeconds + 5) * Tps, "the recovery over");
        Assert.True(sim.Tick >= until);
        Assert.NotEqual(first, (g.StageX, g.StageZ));
    }

    [Fact]
    public void ATownWithNothingOfTheEnemysLeftIsTakenAndTheGeneralDefendsAgain()
    {
        var sim = World(out _);
        sim.TestMode = true;
        var theirs = sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 120, 120)!;
        var (tx, tz) = Mid(theirs);
        var a = Form(sim, 3, 60, 60);
        Command(sim, a);
        War(sim, WarStrategy.TakeTown, tx, tz);
        sim.Run(LookTicks);
        var g = sim.Armies.GeneralOf(0)!;
        Assert.Equal(1, g.TownOwner);
        for (int x = theirs.X; x < theirs.X + theirs.Def.SizeX; x++)
        for (int z = theirs.Z; z < theirs.Z + theirs.Def.SizeZ; z++)
            sim.Schedule(sim.Tick, new SandboxDamageCommand(0, x, z, 100000));
        RunUntil(sim, () => sim.Buildings.Get(theirs.Id) == null, 10 * Tps, "their hall falling");
        RunUntil(sim, () => g.Strategy == WarStrategy.Defend, 3 * LookTicks, "the town taken");
        Assert.Equal(WarStrategy.Defend, g.Strategy);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.GeneralNews && e.Def == (int)GeneralNote.TownTaken);
    }

    [Fact]
    public void TheGeneralsWordsCoverEveryNoteAndTheCommandsRoundTripThroughTheLog()
    {
        var sim = World(out _);
        var a = Form(sim, 3, 30, 30);
        Command(sim, a);
        var g = sim.Armies.GeneralOf(0)!;
        foreach (var note in Enum.GetValues<GeneralNote>())
            Assert.False(string.IsNullOrWhiteSpace(sim.Armies.Says(g, note)), note.ToString());
        var log = new CommandLog { Seed = 1, SizeX = 160, SizeY = 16, SizeZ = 160 };
        log.Add(5, new GeneralCommand(0, WarStrategy.TakeTown, 40, 50));
        log.Add(6, new ArmyGeneralCommand(0, new[] { 1, 2 }, true));
        log.Add(7, new ArmyGeneralCommand(0, new[] { 2 }, false));
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(log.Commands.Select(c => c.Command), back.Commands.Select(c => c.Command));
    }

    [Fact]
    public void TheSameWarGivesTheSameHash()
    {
        ulong Play()
        {
            var sim = World(out _);
            var theirs = sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 120, 120)!;
            var (tx, tz) = Mid(theirs);
            var a = Form(sim, 4, 60, 70);
            var b = Form(sim, 4, 70, 60);
            Foes(sim, 4, tx - 6, tz - 6);
            Command(sim, a, b);
            War(sim, WarStrategy.TakeTown, tx, tz);
            sim.Run(40 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
