using System;
using System.Collections.Generic;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Swapping out the wounded (see "Swapping out the wounded" under Armies in docs/rules.md), from Easy up: in a long fight
// the wave changes places in its line as a player's army does (ArmySystem.Rotation.cs, the same choice of who and where).
// A soldier swapped out stays in the wave (it still counts toward its strength) but the wave's attack orders pass it by
// (RestingOut, from the issue wrapper) until it is rested; a move of the whole wave (falling back, marching on) ends its
// rest and takes it along.
public sealed partial class AiPlayer
{
    // Its soldiers resting behind the line: id, until when (tick) and where, in the order they stepped back.
    private readonly List<(int Id, long Until, RestKind Kind)> _resting = new();
    // Soldiers back from a rest and the tick before which they do not step back again.
    private readonly List<(int Id, long Next)> _rested = new();

    /// <summary>How many of its soldiers rest behind the line now, swapped out of it.</summary>
    public int RestingOut => _resting.Count;

    /// <summary>How many times two of its soldiers have changed places in the line.</summary>
    public int LineSwaps { get; private set; }

    /// <summary>True if soldier (id) rests behind the line, swapped out of it.</summary>
    public bool RestsOut(int id)
    {
        foreach (var r in _resting) if (r.Id == id) return true;
        return false;
    }

    /// <summary>Ends the rest of those rested or gone from the wave, keeps the rest back, and swaps the wave's wounded at the front.</summary>
    private void RotateWave(Simulation sim, Action<Command> issue)
    {
        var u = sim.Units;
        long tick = sim.Tick;
        _rested.RemoveAll(r => r.Next <= tick || !u.Exists(r.Id));
        for (int k = _resting.Count - 1; k >= 0; k--)
        {
            var (id, until, kind) = _resting[k];
            int i = u.IndexOf(id);
            if (i >= 0 && _wave.Contains(id) && !sim.Combat.Hurt(i) && !sim.Armies.Rested(i, until, kind))
            {
                if (sim.Armies.WantsKeepBack(i)) issue(new StepBackCommand(Player, new[] { id }, true));
                continue;
            }
            _resting.RemoveAt(k);
            if (i < 0) continue;
            if (u.SteppedBack[i]) issue(new StepBackCommand(Player, new[] { id }, false));
            _rested.Add((id, tick + ArmySystem.SwapGapTicks));
        }
        if (_wave.Count < 2) return;
        var line = new List<int>(_wave.Count);
        foreach (int id in _wave)
        {
            if (_engines.Contains(id) || _shield.Contains(id) || Crewed(id) || RestsOut(id) || Cooling(id)) continue;
            line.Add(u.IndexOf(id));
        }
        foreach (var s in sim.Armies.PickSwaps(line, ArmySystem.MaxSwaps))
        {
            sim.Armies.IssueSwap(Player, s, issue);
            _resting.Add((u.Id[s.Wounded], tick + (s.Kind == RestKind.Breather ? ArmySystem.BreatherTicks : ArmySystem.HealRestTicks), s.Kind));
            LineSwaps++;
        }
    }

    private bool Cooling(int id)
    {
        foreach (var r in _rested) if (r.Id == id) return true;
        return false;
    }

    /// <summary>
    /// The wave's orders with its soldiers resting behind the line taken out of its attacks (null if none is left), or a move
    /// that takes them along ending their rest.
    /// </summary>
    private Command? SpareResting(Command c)
    {
        if (_resting.Count == 0 || c is not UnitsCommand uc) return c;
        bool any = false;
        foreach (int id in uc.Units) if (RestsOut(id)) { any = true; break; }
        if (!any) return c;
        if (c is MoveCommand)
        {
            _resting.RemoveAll(r => Array.IndexOf(uc.Units, r.Id) >= 0);
            return c;
        }
        var kept = new List<int>(uc.Units.Length);
        foreach (int id in uc.Units) if (!RestsOut(id)) kept.Add(id);
        return kept.Count == 0 ? null : uc with { Units = kept.ToArray() };
    }
}
