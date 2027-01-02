using System;
using Godot;
using Rts.Game.Detail;

namespace Rts.Game;

// Basilisks (the core's CombatSystem.Gaze.cs) on the units: how far the stone is drawn up one caught in a stare, which
// follows the rules' creep smoothly rather than in its ticks' steps, all at once as it turns to a statue and off at a
// stroke as the stone bursts off it; and how far a basilisk is reared up to stare. Looks only.
public partial class UnitRenderer
{
    private float[] _stoneById = new float[1024], _glareById = new float[1024];

    /// <summary>How far stone is drawn up unit <paramref name="i"/> (0..1; 1 a statue), eased after the rules' value.</summary>
    private float StoneShown(int i, int id, float delta)
    {
        if (id >= _stoneById.Length)
        {
            Array.Resize(ref _stoneById, Math.Max(id + 1, _stoneById.Length * 2));
            Array.Resize(ref _glareById, _stoneById.Length);
        }
        float want = _sim.Combat.StoneOf(i) / 1000f, was = _stoneById[id];
        float now = want >= 1f ? 1f : want < was - 0.25f ? want : Mathf.MoveToward(was, want, delta * (want > was ? 1.2f : 0.6f));
        _stoneById[id] = now;
        return now <= 0.002f ? 0f : now;
    }

    /// <summary>How far basilisk <paramref name="i"/> is reared up to stare (0..1), and how hard it holds it.</summary>
    private (float Glare, float Stare) GlareOf(int i, int id, float delta)
    {
        if (id >= _glareById.Length) StoneShown(i, id, 0f);
        bool stare = _sim.Combat.Staring(i), warn = _sim.Combat.GazeWarning(i);
        float g = Mathf.MoveToward(_glareById[id], stare || warn ? 1f : 0f, delta * (stare || warn ? 2.2f : 1.4f));
        _glareById[id] = g;
        return (g, stare ? 1f : 0f);
    }

    /// <summary>The basilisks seen rearing to stare (DetailedUnits.Basilisk.cs), for <c>print</c>.</summary>
    public string DescribeGlares() => _detail.DescribeGlares();
}
