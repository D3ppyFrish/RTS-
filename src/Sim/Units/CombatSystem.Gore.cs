using System;

namespace Rts.Sim.Units;

/// <summary>
/// The Orcs' beast mounts (see "Beast mounts" in docs/rules.md): each beast an Orc rides gives its rider the beast's
/// own strength. A wolf gives speed, a stone giant its stone hide (both data only), and a boar its charge: the tusker
/// (<see cref="UnitDef.Gore"/>) gores.
/// <para>
/// A goring unit keeps count of the columns it runs (<see cref="UnitStore.GoreRun"/>, looked at once a tick before
/// anyone strikes). Standing still for more than <see cref="GoreRest"/> ticks, or striking any blow, starts the count
/// again. Once the count reaches the gore's <see cref="GoreDef.Run"/>, the unit is charging (<see cref="Charging"/>):
/// its next blow at a unit that is not shielded from it gores, dealing <see cref="GoreDef.Blow"/> percent more and
/// knocking the unit struck down for <see cref="GoreDef.DownTicks"/> (it neither walks nor strikes), as a stampeding
/// beast does. Machines and ships are not knocked down. So a tusker that rides in from a run hits hardest, and one
/// left standing in a melee is only a rider: pull it out and send it in again.
/// </para>
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>A goring unit that stands still for more than this many ticks has lost its run.</summary>
    public const int GoreRest = Simulation.TicksPerSecond / 2;

    /// <summary>Goring blows struck since the match began.</summary>
    public long Gores { get; private set; }

    /// <summary>True if unit i gores and has run far enough that its next blow at a unit gores it.</summary>
    public bool Charging(int i)
    {
        var u = U;
        return (uint)i < (uint)u.Count && Def(i).Gore is { } gore && u.GoreRun[i] >= gore.Run;
    }

    /// <summary>
    /// Once a tick, before anyone strikes: each goring unit adds the columns it went since the last look to its run
    /// (the longer of the two ways, so a diagonal step counts as one), or, if it has not moved, counts the ticks it has
    /// stood still and loses its run once that is more than <see cref="GoreRest"/>. A unit aboard a ship, penned,
    /// stunned or broken and running away runs nothing.
    /// </summary>
    private void StepGore()
    {
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            if (Def(i).Gore == null) continue;
            Fix64 dx = Fix64.Abs(u.X[i] - u.GoreX[i]), dz = Fix64.Abs(u.Z[i] - u.GoreZ[i]);
            u.GoreX[i] = u.X[i];
            u.GoreZ[i] = u.Z[i];
            if (u.Aboard[i] != 0 || u.Penned[i] != 0 || u.Stunned[i] > 0 || u.Rout[i] > 0 || u.Subdued[i])
            {
                u.GoreRun[i] = Fix64.Zero;
                u.GoreStill[i] = 0;
                continue;
            }
            Fix64 step = dx > dz ? dx : dz;
            if (step > Fix64.Zero)
            {
                // A jump (a shadow step, a fairy path, put ashore) is not a run: count at most a sprint's step.
                u.GoreRun[i] += step > Fix64.One ? Fix64.One : step;
                u.GoreStill[i] = 0;
            }
            else if (++u.GoreStill[i] > GoreRest) u.GoreRun[i] = Fix64.Zero;
        }
    }

    /// <summary>
    /// Unit i strikes a blow (from <see cref="Hit"/>): the percent more it lands if it was charging (see
    /// <see cref="Charging"/>), else 0. Either way its run starts again.
    /// </summary>
    private int GoreBlow(int i, UnitDef def)
    {
        if (def.Gore is not { } gore) return 0;
        int blow = U.GoreRun[i] >= gore.Run ? gore.Blow : 0;
        U.GoreRun[i] = Fix64.Zero;
        return blow;
    }

    /// <summary>Unit t is gored by unit i (see the top of this file): knocked down for the gore's time, unless it is a machine or a ship.</summary>
    private void Gored(int i, UnitDef def, int t)
    {
        Gores++;
        var target = Def(t);
        int down = def.Gore!.DownTicks;
        if (down == 0 || target.Machine || target.IsBoat) return;
        var u = U;
        u.Stunned[t] = Math.Max(u.Stunned[t], down);
        u.Cooldown[t] = Math.Max(u.Cooldown[t], down);
    }
}
