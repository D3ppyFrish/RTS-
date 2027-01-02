using System;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

// Harpies' talons (the core's CombatSystem.Talons.cs): where the harpy carrying one off and the one it carries are drawn,
// and how far each is into the grab, the carry, the fall and the landing, for DetailedUnits.Talons.cs to pose. The one
// carried swings under the harpy like a weight on a rope, trailing behind as it flies and swinging on after it turns;
// falling, it turns over slowly as it goes. A flyer shot down spins as it plummets (Plummet).
public partial class UnitRenderer
{
    // By unit id: how far it is carrying one (0..1), held (0..1) and falling (0..1); seconds since the grab; its swing
    // (blocks, x and z) and how fast that swings.
    private float[] _carryById = new float[1024], _heldById = new float[1024], _plungeById = new float[1024], _heldFor = new float[1024];
    private Vector2[] _swingById = new Vector2[1024], _swingVel = new Vector2[1024];

    /// <summary>Most seen at once in the last frame, for scripted checks: carrying, held, falling, landing.</summary>
    public int TalonsCarrying { get; private set; }
    public int TalonsHeld { get; private set; }
    public int TalonsFalling { get; private set; }
    public int TalonsLanding { get; private set; }
    /// <summary>For scripted tests: the most drawn at once carrying, held, falling and landing.</summary>
    public string DescribeTalons() => $"talons_carrying={TalonsCarrying} talons_held={TalonsHeld} talons_falling={TalonsFalling} talons_landing={TalonsLanding}";
    private int _talonsFrame = -1, _carryingNow, _heldNow, _fallingNow, _landingNow;

    /// <summary>
    /// Unit i (id <paramref name="id"/>), drawn at (x, y, z) blocks turned <paramref name="yaw"/>: if it carries one off, is
    /// carried, is falling from talons or landing from a fall, moves it as the talons have it and says how far into each
    /// it is.
    /// </summary>
    private void Taloned(int i, int id, float delta, float alpha, ref float x, ref float y, ref float z, ref float yaw, out DetailedUnits.TalonMotion talons)
    {
        talons = DetailedUnits.TalonMotion.None;
        var u = _sim.Units;
        if (id >= _carryById.Length)
        {
            int n = Math.Max(id + 1, _carryById.Length * 2);
            Array.Resize(ref _carryById, n);
            Array.Resize(ref _heldById, n);
            Array.Resize(ref _plungeById, n);
            Array.Resize(ref _heldFor, n);
            Array.Resize(ref _swingById, n);
            Array.Resize(ref _swingVel, n);
        }
        int frame = _frame; // this renderer's own frames: a call into the engine for every unit costs (scripted runs draw only some frames)
        if (frame != _talonsFrame)
        {
            (TalonsCarrying, TalonsHeld, TalonsFalling, TalonsLanding) = (Math.Max(TalonsCarrying, _carryingNow), Math.Max(TalonsHeld, _heldNow), Math.Max(TalonsFalling, _fallingNow), Math.Max(TalonsLanding, _landingNow));
            (_talonsFrame, _carryingNow, _heldNow, _fallingNow, _landingNow) = (frame, 0, 0, 0, 0);
        }
        bool carrying = u.Clutch[i] != 0, held = u.Clutched[i] != 0, falling = u.Plunge[i] > 0;
        // Nearly everyone, nearly always: nothing to do with talons, nor just now.
        if (!carrying && !held && !falling && _carryById[id] == 0f && _heldById[id] <= 0f && _plungeById[id] <= 0f && _sim.Combat.TalonMoments.Count == 0)
        {
            _heldFor[id] = 0f;
            _swingById[id] = _swingVel[id] = Vector2.Zero;
            return;
        }
        float ease = 1f - Mathf.Exp(-delta * 10f);
        _carryById[id] = Mathf.Lerp(_carryById[id], carrying ? 1f : 0f, ease);
        if (!carrying && _carryById[id] < 1e-3f) _carryById[id] = 0f;
        _heldById[id] = held ? Math.Min(1f, _heldById[id] + delta * 6f) : Math.Max(0f, _heldById[id] - delta * 5f);
        _plungeById[id] = falling ? Math.Min(1f, _plungeById[id] + delta * 8f) : Math.Max(0f, _plungeById[id] - delta * 6f);
        _heldFor[id] = held ? _heldFor[id] + delta : 0f;
        float landed = LandedFor(u.Id[i], alpha);
        if (_carryById[id] < 0.01f && _heldById[id] <= 0f && _plungeById[id] <= 0f && landed <= 0f)
        {
            _swingById[id] = _swingVel[id] = Vector2.Zero;
            return;
        }
        if (carrying) _carryingNow++;
        if (held) _heldNow++;
        if (falling) _fallingNow++;
        if (landed > 0f) _landingNow++;
        if (held && _sim.Combat.CarrierOf(i) is var o and >= 0)
        {
            // A weight on a rope under the harpy: it trails behind the way the harpy flies, and swings on as it turns.
            float vx = (u.X[o] - u.PrevX[o]).ToFloat() * Simulation.TicksPerSecond, vz = (u.Z[o] - u.PrevZ[o]).ToFloat() * Simulation.TicksPerSecond;
            var want = new Vector2(-vx, -vz) * 0.12f;
            ref var sw = ref _swingById[id];
            ref var sv = ref _swingVel[id];
            sv += ((want - sw) * 26f - sv * 2.2f) * delta;
            sw += sv * delta;
            sw = sw.LimitLength(0.9f);
            float reach = Mathf.SmoothStep(0f, 0.6f, _heldFor[id]); // still on the ground as the talons close
            x += sw.X * reach;
            z += sw.Y * reach;
            // Tipped along the swing, hanging from the shoulders.
            y -= 0.12f * sw.Length() * reach;
        }
        else _swingById[id] = _swingVel[id] *= 0.9f;
        if (falling) yaw += _time * 2.4f * _plungeById[id];
        float life = Math.Clamp(u.Hp[i] / (float)Math.Max(1, _sim.MaxHpOf(i)), 0f, 1f);
        talons = new DetailedUnits.TalonMotion(_carryById[id], _heldById[id], _plungeById[id], landed, life, _heldFor[id]);
    }

    /// <summary>Seconds since unit <paramref name="id"/> landed from a fall out of talons, 0 if not within a landing's time.</summary>
    private float LandedFor(int id, float alpha)
    {
        var moments = _sim.Combat.TalonMoments;
        float now = _sim.Tick - 1 + alpha;
        for (int k = moments.Count - 1; k >= 0; k--)
        {
            var m = moments[k];
            if (m.Prey != id || m.Kind is not (TalonMoment.Landed or TalonMoment.Splash)) continue;
            float age = (now - m.Tick) / Simulation.TicksPerSecond;
            return age >= 0f && age < DetailedUnits.TalonLandSeconds ? Math.Max(1e-3f, age) : 0f;
        }
        return 0f;
    }

    /// <summary>
    /// A flyer shot down out of the air (<see cref="Corpse.Drop"/>): how far round it has spun as it plummets (radians),
    /// <paramref name="dropT"/> seconds into the fall, spinning faster as it goes and stopping where it hits the ground.
    /// </summary>
    private static float Plummet(Corpse c, float dropT)
    {
        if (c.Drop <= 0.5f || dropT <= 0f) return 0f;
        float lands = Mathf.Sqrt(2f * c.Drop / 19.6f), t = Math.Min(dropT, lands);
        float way = (c.Death.Id & 1) == 0 ? 1f : -1f;
        return way * (3f * t + 6f * t * t);
    }
}
