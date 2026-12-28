using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// The bosses' telegraphed moves as their bodies and what they throw show them (the core's <c>CombatSystem.Windups</c>
/// and <c>Landings</c>): which boss is in which move now, how long until it lands or since, and where. The poses are
/// <c>Detail/DetailedUnits.Moves.cs</c>'s, what flies is drawn by <c>CombatRenderer.Bosses.cs</c>.
/// </summary>
public partial class UnitRenderer
{
    /// <summary>
    /// A boss's move, wound up or landed: unit <see cref="Id"/>, what it looks like, the seconds since it landed (negative
    /// before that) and that it takes to wind up, the seconds it leaves the boss cracked open, where it lands (metres)
    /// and how far round that it reaches (metres).
    /// </summary>
    public readonly record struct Act(int Id, MoveLook Look, int Kind, float Since, float WindFor, float Spent, Vector3 At, float Radius);

    private readonly List<Act> _acts = new();

    /// <summary>The moves bosses are in this frame (and those of the lab's row), for drawing what they throw.</summary>
    public IReadOnlyList<Act> Acts => _acts;

    /// <summary>The last move each boss landed: the core forgets one sooner than the boss has got over it.</summary>
    private readonly Dictionary<int, (long Tick, BossMoveDef Move, Vector3 At)> _landedMoves = new();
    private readonly List<int> _overMoves = new();

    private static int KindOf(BossAim at) => at switch { BossAim.Self => 1, BossAim.Foe => 2, _ => 3 };

    /// <summary>Finds the moves bosses are in now (see <see cref="Acts"/>).</summary>
    private void FindActs(float alpha)
    {
        _acts.Clear();
        var combat = _sim.Combat;
        float bs = ChunkMesher.BlockSize, now = _sim.Tick - 1 + alpha;
        foreach (var l in combat.Landings)
            if (!_landedMoves.TryGetValue(l.Boss, out var last) || last.Tick < l.Tick)
                _landedMoves[l.Boss] = (l.Tick, l.Move, new Vector3(l.X.ToFloat(), l.Y, l.Z.ToFloat()) * bs);
        foreach (var (id, l) in _landedMoves)
        {
            float since = (now - l.Tick) / Simulation.TicksPerSecond, spent = l.Move.ExposedTicks / (float)Simulation.TicksPerSecond;
            if (since < 0f || since > Math.Max(ActSeconds, DetailedUnits.MoveOver(spent))) { _overMoves.Add(id); continue; }
            _acts.Add(ActOf(id, l.Move, since, l.At));
        }
        foreach (int id in _overMoves) _landedMoves.Remove(id);
        _overMoves.Clear();
        foreach (var w in combat.Windups)
            _acts.Add(ActOf(w.Boss, w.Move, Math.Min(-0.001f, (now - w.Lands) / Simulation.TicksPerSecond), new Vector3(w.X.ToFloat(), w.Y, w.Z.ToFloat()) * bs));
    }

    /// <summary>Seconds after it lands that something of what a move throws is still to be seen.</summary>
    private const float ActSeconds = 1.6f;

    private static Act ActOf(int id, BossMoveDef move, float since, Vector3 at) => new(id, DetailedUnits.LookOf(move.Id, KindOf(move.At)), KindOf(move.At),
        since, move.WindupTicks / (float)Simulation.TicksPerSecond, move.ExposedTicks / (float)Simulation.TicksPerSecond, at, move.Radius.ToFloat() * ChunkMesher.BlockSize);

    /// <summary>
    /// The telegraphed move boss <paramref name="id"/> is winding up, and the last it landed, for its body to show
    /// (<see cref="DetailedUnits.Motion.Move"/>).
    /// </summary>
    private void BossMove(int id, ref DetailedUnits.Motion mo)
    {
        (mo.Move, mo.Wind, mo.Look, mo.LandedMove, mo.Landed, mo.LandedLook) = (0, 0f, MoveLook.None, 0, 0f, MoveLook.None);
        foreach (var act in _acts)
            if (act.Id == id) Show(in act, ref mo);
    }

    private static void Show(in Act act, ref DetailedUnits.Motion mo)
    {
        mo.WindFor = act.WindFor;
        if (act.Since < 0f) (mo.Move, mo.Look, mo.Wind) = (act.Kind, act.Look, Math.Clamp(1f + act.Since / Math.Max(0.05f, act.WindFor), 0.001f, 1f));
        else (mo.LandedMove, mo.LandedLook, mo.Landed, mo.Spent) = (act.Kind, act.Look, act.Since, act.Spent);
    }

    /// <summary>Where boss <paramref name="id"/> looks for its move (metres), if it is in one that lands on a foe: it turns to that and not to the one it fights.</summary>
    private bool MoveFacing(int id, out Vector3 at)
    {
        at = default;
        bool found = false;
        foreach (var act in _acts)
            if (act.Id == id && act.Kind != 1 && act.Since < 0.4f) (at, found) = (act.At, true);
        return found;
    }

    /// <summary>
    /// A boss of the lab's row (--lab=moves:MODELS) going through its own moves from the data, one after another, each
    /// wound up for as long as it is in a match and got over before the next: the move it is in at <paramref name="t"/>
    /// seconds, and the round of them it is on.
    /// </summary>
    private (Act? Now, int Round) LabMove(in Poser p, int id, BossMoveDef[] moves, float t)
    {
        const float Stand = 0.7f;
        static float Takes(BossMoveDef m) => Stand + m.WindupTicks / (float)Simulation.TicksPerSecond
            + Math.Max(ActSeconds, DetailedUnits.MoveOver(m.ExposedTicks / (float)Simulation.TicksPerSecond)) + 0.3f;
        float all = 0f;
        foreach (var m in moves) all += Takes(m);
        int round = (int)MathF.Floor(t / all);
        float u = t - round * all;
        foreach (var m in moves)
        {
            float takes = Takes(m);
            if (u >= takes) { u -= takes; continue; }
            float wind = m.WindupTicks / (float)Simulation.TicksPerSecond, since = u - Stand - wind;
            if (u < Stand) return (null, round);
            // Its foe in front of it, those at the back as far as a boss is from them in most fights.
            float off = m.At switch { BossAim.Self => 0f, BossAim.Foe => m.Range.ToFloat() > 4f ? 0.6f * m.Range.ToFloat() : Math.Min(3.5f, m.Range.ToFloat()), _ => Math.Min(9f, m.Range.ToFloat()) } * ChunkMesher.BlockSize;
            var at = p.At + new Vector3(MathF.Sin(p.Yaw), 0f, MathF.Cos(p.Yaw)) * off;
            int cx = (int)MathF.Floor(at.X / ChunkMesher.BlockSize), cz = (int)MathF.Floor(at.Z / ChunkMesher.BlockSize);
            if (off > 0f && _sim.World.InBounds(cx, 0, cz)) at.Y = (_sim.World.SurfaceHeight(cx, cz) + 1) * ChunkMesher.BlockSize;
            return (ActOf(id, m, since == 0f ? 0.001f : since, at), round);
        }
        return (null, round);
    }

    /// <summary>Both fists of unit <paramref name="id"/>, the front of its face, and the middle of its breast, as drawn; false for one not drawn on its bones.</summary>
    public bool Fists(int id, out Vector3 weapon, out Vector3 free) => _detail.Fists(id, out weapon, out free);
    public bool MouthOf(int id, out Vector3 at) => _detail.MouthOf(id, out at);
    public bool BreastOf(int id, out Vector3 at) => _detail.BreastOf(id, out at);

    /// <summary>The mouths of unit <paramref name="id"/>, a beast or a crawler (three of the hydra's), and the top of what a beast carries on its back, as drawn; none for one not drawn on its bones.</summary>
    public int Mouths(int id, Span<Vector3> at) => _detail.Mouths(id, at);
    public bool PerchOf(int id, out Vector3 at) => _detail.PerchOf(id, out at);

    /// <summary>For scripted tests: the moves bosses have been drawn in and how many of each, by how they look.</summary>
    public string DescribeMoves() => _detail.DescribeMoves();
}
