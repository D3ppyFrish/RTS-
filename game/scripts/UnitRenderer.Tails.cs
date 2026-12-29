using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;

namespace Rts.Game;

/// <summary>
/// The lizardfolk's shed tails as they are seen (the rules: <c>CombatSystem.ShedTail.cs</c>): the moment a tail comes off, how
/// much of it has grown back since, and the tail left behind (<c>Detail/DetailedUnits.Tails.cs</c>). Look only.
/// </summary>
public partial class UnitRenderer
{
    /// <summary>A tail torn off this frame: its owner, where it was torn off (metres), the way it lay, and the match time (ticks).</summary>
    public readonly record struct TornTail(int Id, Vector3 At, Vector3 Way, double When);

    /// <summary>The tails torn off this frame by units drawn close up, for the blood (see <c>CombatRenderer.Tails.cs</c>).</summary>
    public List<TornTail> TornTails { get; } = new();

    /// <summary>By unit id: the ticks its tail still had to grow when it was last drawn, and the frame that was.</summary>
    private int[] _tailWaitById = new int[256];
    private int[] _tailSeenById = new int[256];

    /// <summary>
    /// How much of unit <paramref name="i"/>'s tail there is, and, in the moment it sheds it, the tail left behind where it
    /// was: before the unit itself is drawn, so that what comes off is the tail as it was last seen.
    /// </summary>
    private void TailMotion(int i, int id, float yaw, float alpha, Color team, ref DetailedUnits.Motion mo)
    {
        var u = _sim.Units;
        int wait = u.TailWait[i];
        if (id >= _tailWaitById.Length)
        {
            Array.Resize(ref _tailWaitById, Math.Max(id + 1, _tailWaitById.Length * 2));
            Array.Resize(ref _tailSeenById, _tailWaitById.Length);
        }
        int before = _tailWaitById[id];
        bool seen = _tailSeenById[id] >= _frame - 2;
        (_tailWaitById[id], _tailSeenById[id]) = (wait, _frame);
        if (wait <= 0) return;
        int whole = Math.Max(wait, _sim.Economy.ShedTail(u.Owner[i])?.Wait ?? wait);
        if (seen && wait > before && DetailedUnits.Tails)
        {
            // Thrown on a little the way its owner darts off.
            var push = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw)) * (0.5f * Math.Clamp(mo.Speed, 0f, 2f));
            if (_detail.DropTail(id, team, push, out var at, out var way)) TornTails.Add(new TornTail(id, at, way, _sim.Tick - 1 + (double)alpha));
        }
        // Raw for the first third of it; a stump for a while, then growing, the last of it slowly.
        float grown = 1f - Math.Clamp((wait - alpha) / whole, 0f, 1f);
        mo.TailLost = Math.Max(0.001f, 1f - Mathf.SmoothStep(0.12f, 1f, grown));
        mo.TailRaw = 1f - Mathf.SmoothStep(0.1f, 0.4f, grown);
    }
}
