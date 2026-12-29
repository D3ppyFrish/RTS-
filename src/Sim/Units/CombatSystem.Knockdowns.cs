using System;
using System.Collections.Generic;
using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// A unit knocked off its feet on <see cref="Tick"/>, kept for a few ticks so the game can draw it go down: which one
/// (its id), for how many ticks it is down, where the blow came from (<see cref="FromX"/>, <see cref="FromZ"/>), and
/// the boss's move that did it, if it was one. Not part of the game state: how long a unit still lies there is
/// <see cref="UnitStore.Stunned"/>.
/// </summary>
public readonly record struct Knockdown(long Tick, int Unit, int Ticks, Fix64 FromX, Fix64 FromZ, BossMoveDef? Move = null);

/// <summary>
/// Units knocked down: by a gore, a stampede, a boss's or a colossus's blow, a rockmaw bursting up, a gargoyle's stoop
/// or a faction power. All of them mean the same, neither walking nor striking for a while (<see cref="KnockDown"/>);
/// each rule keeps its own say on whom it throws down and for how long.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Ticks a knockdown stays in <see cref="Knockdowns"/>.</summary>
    public const int KnockdownTicks = 10;

    private readonly List<Knockdown> _knockdowns = new();

    /// <summary>The units knocked down in the last <see cref="KnockdownTicks"/> ticks, oldest first, for drawing.</summary>
    public IReadOnlyList<Knockdown> Knockdowns => _knockdowns;

    /// <summary>Unit <paramref name="j"/> is knocked off its feet for <paramref name="ticks"/> by something at a spot: until then it neither walks nor strikes.</summary>
    internal void KnockDown(int j, int ticks, Fix64 fromX, Fix64 fromZ, BossMoveDef? move = null)
    {
        if (ticks <= 0) return;
        var u = U;
        u.Stunned[j] = Math.Max(u.Stunned[j], ticks);
        u.Cooldown[j] = Math.Max(u.Cooldown[j], ticks);
        NoteDown(j, ticks, fromX, fromZ, move);
    }

    /// <summary>Notes for drawing that unit <paramref name="j"/> was knocked down (see <see cref="Knockdowns"/>), changing nothing.</summary>
    internal void NoteDown(int j, int ticks, Fix64 fromX, Fix64 fromZ, BossMoveDef? move = null) =>
        _knockdowns.Add(new Knockdown(_sim.Tick, U.Id[j], ticks, fromX, fromZ, move));

    private void DropOldKnockdowns(long tick)
    {
        int old = 0;
        while (old < _knockdowns.Count && _knockdowns[old].Tick <= tick - KnockdownTicks) old++;
        _knockdowns.RemoveRange(0, old);
    }
}
