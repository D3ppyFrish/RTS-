using System;
using Godot;
using Rts.Game.Detail;

namespace Rts.Game;

// Those an ooze has swallowed (the core's CombatSystem.Oozes.cs): drawn where the ooze has them (OozeRenderer.cs), dropped
// to the ground as it bursts or is made to let go, and left dripping green for a while.
public partial class UnitRenderer
{
    /// <summary>The oozes as drawn, which say where in them each of the swallowed is.</summary>
    public OozeRenderer? Oozes { get; set; }

    /// <summary>Seconds one let out of an ooze stays green with slime.</summary>
    private const float SlimedSeconds = 7f;

    // How slimed each unit is (seconds left), how high over the ground it was let go (metres) and how long ago (seconds), by unit id.
    private float[] _slimedById = new float[1024], _spiltFrom = new float[1024], _spiltFor = new float[1024];
    private Vector2[] _spiltAt = new Vector2[1024];

    /// <summary>
    /// Where unit <paramref name="id"/> is drawn (in blocks), one inside an ooze now or let out of one a little while ago:
    /// <paramref name="inside"/> for one an ooze drawn holds.
    /// </summary>
    private void Swallowed(int id, bool swallowed, float delta, ref float x, ref float y, ref float z, ref float yaw, ref float sick, out DetailedUnits.JellyMotion inside)
    {
        inside = default;
        if (id >= _slimedById.Length)
        {
            int n = Math.Max(id + 1, _yawById.Length);
            Array.Resize(ref _slimedById, n);
            Array.Resize(ref _spiltFrom, n);
            Array.Resize(ref _spiltFor, n);
            Array.Resize(ref _spiltAt, n);
        }
        float bs = Rts.Game.ChunkMesher.BlockSize;
        if (swallowed)
        {
            _slimedById[id] = SlimedSeconds;
            _spiltFor[id] = 0f;
            _spiltFrom[id] = 0f;
            if (Oozes != null && Oozes.Inside(id, out inside))
            {
                yaw += inside.Since * 0.22f;
                var off = inside.Middle / bs - new Vector3(x, y, z);
                (_spiltFrom[id], _spiltAt[id]) = (Math.Max(0f, off.Y - 0.4f), new Vector2(off.X, off.Z));
                (x, y, z) = (x + off.X, y + off.Y, z + off.Z);
                if (sick == 0f) sick = 0.12f;
            }
            else
            {
                yaw += _time * 0.8f + id;
                y += 0.55f + 0.1f * Mathf.Sin(_time * 1.7f + id);
                if (sick == 0f) sick = 0.45f;
            }
            return;
        }
        _slimedById[id] -= delta;
        // Out it slides with the slime: down onto the ground, from where it was afloat to where the match has it.
        float t = _spiltFor[id] += delta, fallen = 0.5f * 9f / bs * t * t, over = 1f - Mathf.SmoothStep(0f, 0.45f, t);
        if (_spiltFrom[id] > fallen) y += _spiltFrom[id] - fallen;
        (x, z) = (x + _spiltAt[id].X * over, z + _spiltAt[id].Y * over);
        if (sick == 0f) sick = 0.4f * Math.Clamp(_slimedById[id] / (0.6f * SlimedSeconds), 0f, 1f);
    }
}
