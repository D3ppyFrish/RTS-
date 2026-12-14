using System;
using Rts.Sim.Economy;

namespace Rts.Sim.Tutorial;

/// <summary>The steps of the tutorial, in the order they are taken (see <see cref="TutorialGuide"/>).</summary>
public enum TutorialStep : byte
{
    /// <summary>Move, turn or zoom the camera (the game says when).</summary>
    LookAround,
    /// <summary>Select one of your workers (the game says when).</summary>
    SelectWorkers,
    /// <summary>Gather <see cref="TutorialGuide.WoodGoal"/> wood.</summary>
    GatherWood,
    /// <summary>Finish a house.</summary>
    BuildHouse,
    /// <summary>Start researching a tech (or finish one): farms need Farming.</summary>
    Research,
    /// <summary>Have one more worker than at the start.</summary>
    TrainWorker,
    /// <summary>Finish a farm.</summary>
    BuildFarm,
    /// <summary>Finish a barracks.</summary>
    BuildBarracks,
    /// <summary>Have <see cref="TutorialGuide.SoldierGoal"/> more soldiers than at the start.</summary>
    TrainSoldiers,
    /// <summary>See a rival's town hall.</summary>
    FindRival,
    /// <summary>Kill <see cref="TutorialGuide.KillGoal"/> enemy units.</summary>
    WinFight,
    /// <summary>Win the match.</summary>
    Win,
    /// <summary>Every step is done.</summary>
    Done,
}

/// <summary>
/// The tutorial (a guided first match): a row of steps that teaches the game one thing at a time, from moving the
/// camera to winning, each checked off once the match shows it done, in order. It only reads the match, so it changes
/// nothing that happens and is no part of the state hash. What the player starts with (buildings, workers, soldiers,
/// wood gathered, techs and kills) is taken when it is made, and a step asks for more than that, so the starting town
/// hall and the starting soldiers do not count. Two steps are about the player's screen, not the match: the game tells
/// <see cref="Update"/> when the camera moved and when a worker is selected. A step can be skipped. The steps go by
/// building kind and unit role, so they work for every faction.
/// </summary>
public sealed class TutorialGuide
{
    /// <summary>Wood to gather for <see cref="TutorialStep.GatherWood"/>.</summary>
    public const int WoodGoal = 20;
    /// <summary>Soldiers to train for <see cref="TutorialStep.TrainSoldiers"/>.</summary>
    public const int SoldierGoal = 3;
    /// <summary>Enemies to kill for <see cref="TutorialStep.WinFight"/>.</summary>
    public const int KillGoal = 3;
    /// <summary>The steps to take, <see cref="TutorialStep.Done"/> left out.</summary>
    public const int StepCount = (int)TutorialStep.Done;

    private readonly Simulation _sim;
    private readonly int _wood, _workers, _soldiers, _techs, _kills;
    private readonly int[] _buildings = new int[Enum.GetValues<BuildingKind>().Length];
    private readonly bool[] _skipped = new bool[StepCount];

    public TutorialGuide(Simulation sim, int player)
    {
        _sim = sim;
        Player = player;
        var start = sim.Stats.Take(player);
        _workers = start.Workers;
        _soldiers = start.Soldiers;
        _techs = start.Techs;
        _kills = start.Kills;
        _wood = sim.Economy.Player(player).Gathered[(int)Good.Wood];
        foreach (var b in sim.Buildings.All)
            if (b.Owner == player && b.Active) _buildings[(int)b.Def.Kind]++;
    }

    /// <summary>The player taking the tutorial.</summary>
    public int Player { get; }

    /// <summary>The step to take now, or <see cref="TutorialStep.Done"/>.</summary>
    public TutorialStep Step { get; private set; }

    /// <summary>True once every step is done.</summary>
    public bool Finished => Step == TutorialStep.Done;

    /// <summary>True if the step was skipped rather than done.</summary>
    public bool Skipped(TutorialStep step) => step < TutorialStep.Done && _skipped[(int)step];

    /// <summary>
    /// Checks the step to take now against the match and moves on past every step that is done, in order.
    /// <paramref name="cameraMoved"/> is whether the player has moved the camera, <paramref name="workerSelected"/> whether
    /// one of their workers is selected now. Returns true if it moved on.
    /// </summary>
    public bool Update(bool cameraMoved, bool workerSelected)
    {
        var before = Step;
        while (Step < TutorialStep.Done && IsDone(Step, cameraMoved, workerSelected)) Step++;
        return Step != before;
    }

    /// <summary>Skips the step to take now (the next one is checked at the next <see cref="Update"/>).</summary>
    public void Skip()
    {
        if (Step >= TutorialStep.Done) return;
        _skipped[(int)Step] = true;
        Step++;
    }

    /// <summary>
    /// How far along the step is: how much is done and how much it asks for (0 of 1 or 1 of 1 for a step that is not
    /// counted), for the step to take now or any other.
    /// </summary>
    public (int Have, int Need) Progress(TutorialStep step)
    {
        switch (step)
        {
            case TutorialStep.GatherWood:
                return (Math.Clamp(_sim.Economy.Player(Player).Gathered[(int)Good.Wood] - _wood, 0, WoodGoal), WoodGoal);
            case TutorialStep.TrainSoldiers:
                return (Math.Clamp(_sim.Stats.Take(Player).Soldiers - _soldiers, 0, SoldierGoal), SoldierGoal);
            case TutorialStep.WinFight:
                return (Math.Clamp(_sim.Combat.Kills(Player) - _kills, 0, KillGoal), KillGoal);
            default:
                return (step < Step || IsDone(step, false, false) ? 1 : 0, 1);
        }
    }

    private bool IsDone(TutorialStep step, bool cameraMoved, bool workerSelected)
    {
        switch (step)
        {
            case TutorialStep.LookAround: return cameraMoved;
            case TutorialStep.SelectWorkers: return workerSelected;
            case TutorialStep.BuildHouse: return Built(BuildingKind.House);
            case TutorialStep.BuildFarm: return Built(BuildingKind.Farm);
            case TutorialStep.BuildBarracks: return Built(BuildingKind.Barracks);
            case TutorialStep.TrainWorker: return _sim.Stats.Take(Player).Workers > _workers;
            case TutorialStep.Research:
                return _sim.Economy.Researching(Player) != null || _sim.Stats.Take(Player).Techs > _techs;
            case TutorialStep.FindRival: return RivalHallSeen();
            case TutorialStep.Win: return _sim.Match.Over && _sim.Match.Winner == Player;
            case TutorialStep.GatherWood:
            case TutorialStep.TrainSoldiers:
            case TutorialStep.WinFight:
                var (have, need) = Progress(step);
                return have >= need;
            default: return false;
        }
    }

    /// <summary>True if the player has more finished buildings of the kind than at the start.</summary>
    private bool Built(BuildingKind kind)
    {
        int n = 0;
        foreach (var b in _sim.Buildings.All)
            if (b.Owner == Player && b.Active && b.Def.Kind == kind) n++;
        return n > _buildings[(int)kind];
    }

    /// <summary>True if the player has ever seen the middle of a town hall of another player in the match.</summary>
    private bool RivalHallSeen()
    {
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner == Player || b.Owner < 0 || b.Def.Kind != BuildingKind.TownHall || !_sim.Match.InPlay(b.Owner)) continue;
            if (_sim.Vision.At(Player, b.X + b.Def.SizeX / 2, b.Z + b.Def.SizeZ / 2) != Sight.Unseen) return true;
        }
        return false;
    }
}
