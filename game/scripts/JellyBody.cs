using System;
using Godot;

namespace Rts.Game;

/// <summary>
/// One ooze as a body with no bones: a heap of lobes on springs that a skin is drawn round (<see cref="JellySkin"/>).
///
/// It goes along as slime does: the lobes ride round and round on a belt from the back over the top and down in front, those
/// under it still on the ground, the front reaching out and the rest drawn in after it, a foot spreading round its edge that
/// trails behind. Standing about it slumps and heaves, and now and then feels its way towards something with a finger of
/// itself. Everything is a place each lobe aims for; the springs do the wobble.
///
/// It strikes with an arm drawn up out of its top that whips over and slaps down on its foe, sticks, sags and is drawn back
/// in (the smallest throws its whole self); one it can swallow it rears up over in a wave, and once it has them it flows on
/// top of them and closes over their head. A blow dents it and sends a shiver through it, a blade leaves a gash that runs
/// shut. Split, it comes apart as two heaps with strands between them that thin and snap; killed for good it bursts, or
/// boils down to a crust.
///
/// Metres, in the world. Looks only: <see cref="OozeRenderer"/> says what it does from what the match says.
/// </summary>
public sealed class JellyBody
{
    /// <summary>What it is doing now, as <see cref="OozeRenderer"/> reads it from the match.</summary>
    public struct Doing
    {
        /// <summary>Where it stands, how fast it goes and which way it faces (a unit length along the ground).</summary>
        public Vector3 Feet, Speed, Face;
        /// <summary>Whether it has a foe within its reach: where (its feet), how tall, and whether it would swallow it.</summary>
        public bool Fights, Gulps;
        public Vector3 Foe;
        public float FoeTall;
        /// <summary>Seconds since its last blow landed (large if none has) and until the next can.</summary>
        public float Since, Until;
        /// <summary>Someone near it that it feels its way towards while it has nothing to do.</summary>
        public Vector3? Near;
        /// <summary>Whether it holds someone, and how much life (0..1) is left in them.</summary>
        public bool Holds;
        public float Life;
    }

    /// <summary>How it comes to its end.</summary>
    public enum Ending { None, Burst, Boiled }

    private struct Lobe
    {
        public Vector3 At, Vel;
        public float Size, SizeVel;
        /// <summary>Where on the belt it rides (0..1 round) and how far out to its side (-1..1); for the foot, which way round it lies.</summary>
        public float Way, Lane;
        /// <summary>A number of its own that no two share.</summary>
        public float Own;
    }

    private const int ArmParts = 6, Arms = 3, Lips = 8;
    private const float Under = 0.42f; // how much of the belt lies on the ground
    /// <summary>Seconds a strike is drawn up before it lands, and hangs on and is drawn back after.</summary>
    public const float DrawUp = 0.55f, Whip = 0.13f, DrawBack = 0.65f;
    /// <summary>Seconds it takes to flow over whoever it swallows, and a split one's halves hang together.</summary>
    public const float SwallowSeconds = 1.0f, PartSeconds = 0.8f;
    /// <summary>Seconds it takes to burst or to boil away.</summary>
    public const float BurstSeconds = 0.7f, BoilSeconds = 2.3f;

    public readonly int Id;
    /// <summary>The radius of the ball it would make (metres).</summary>
    public readonly float R;
    private readonly Lobe[] _belt, _foot;
    private Lobe _core;
    private readonly Vector3[,] _arm = new Vector3[Arms, ArmParts];
    private readonly Vector3[,] _armVel = new Vector3[Arms, ArmParts];
    private float _armOut, _armFat;
    private bool _wave;

    private Vector3 _way = Vector3.Forward; // which way it goes
    private float _flow, _surge, _time;
    private float _reach, _fast, _length;
    private float _swell;
    private bool _placed;

    // The gash a blade left: from where to where (about its middle), and how long ago.
    private Vector3 _cutFrom, _cutTo;
    private float _cutAge = 99f, _cutWide;
    // The finger it feels with: which way, and how far through putting it out and drawing it in it is.
    private Vector3 _feel = Vector3.Right;
    private float _feelAge = 99f, _feelWait = 1.5f;

    /// <summary>Where its middle is (metres), how tall it stands, and the ground under it.</summary>
    public Vector3 Middle { get; private set; }
    public float Tall { get; private set; }
    public float Floor { get; private set; }
    /// <summary>Which way it goes.</summary>
    public Vector3 Way => _way;
    /// <summary>Where the end of its arm is, and whether it is out.</summary>
    public Vector3 Tip => _arm[0, ArmParts - 1];
    public bool ArmIsOut => _armOut > 0.05f;

    /// <summary>Who it swallows: seconds since it struck them, and from where (metres) they went in; large when no one.</summary>
    public float SwallowAge = 99f;
    public Vector3 SwallowFrom;

    /// <summary>The other half of the ooze it came from, and seconds since they parted.</summary>
    public JellyBody? Twin;
    public float PartAge = 99f;
    /// <summary>How it ends and how long ago it began to.</summary>
    public Ending Ends;
    public float EndAge;
    /// <summary>How far what is left of one burnt has fallen in to ash (0..1).</summary>
    private float Crumbled => Ends == Ending.Boiled ? Mathf.SmoothStep(0.68f, 1f, EndAge / BoilSeconds) : 0f;

    /// <summary>How far it is cooked through by fire (0 green, 1 a black crust).</summary>
    public float Cooked => Ends == Ending.Boiled ? Mathf.SmoothStep(0f, 1f, EndAge / (BoilSeconds * 0.8f)) : 0f;
    /// <summary>A shiver running through it (0..1), dying away.</summary>
    public float Shiver { get; private set; }
    /// <summary>How much bigger than itself it is swollen round whoever it holds (0..1).</summary>
    public float Swell => _swell;
    /// <summary>The bubble that swells out of its top once it has digested someone: seconds since, large for none.</summary>
    public float BurpAge = 99f;

    private float Radius => Mathf.Lerp(R, Math.Max(R * 1.1f, 0.5f), _swell);

    public JellyBody(int id, float r)
    {
        (Id, R) = (id, r);
        // Three rows side by side on the belt, the middle one the longest. The smaller it is the fewer.
        int mid = r > 0.45f ? 6 : r > 0.28f ? 5 : 4, side = r > 0.45f ? 4 : r > 0.28f ? 3 : 2;
        _belt = new Lobe[mid + 2 * side];
        for (int k = 0; k < _belt.Length; k++)
        {
            int row = k < mid ? 0 : k < mid + side ? 1 : 2, n = row == 0 ? mid : side, at = row == 0 ? k : row == 1 ? k - mid : k - mid - side;
            _belt[k] = new Lobe { Way = (at + 0.33f * row) / n, Lane = row == 0 ? 0f : row == 1 ? -1f : 1f, Own = Rand(id, k), Size = 0.36f * r };
        }
        _foot = new Lobe[r > 0.28f ? 9 : 7];
        for (int k = 0; k < _foot.Length; k++) _foot[k] = new Lobe { Way = k * Mathf.Tau / _foot.Length, Own = Rand(id, 40 + k), Size = 0.24f * r };
        _core = new Lobe { Size = 0.6f * r, Own = Rand(id, 77) };
        (_flow, _time) = (Rand(id, 5), 20f * Rand(id, 6));
    }

    private static float Rand(int a, int b)
    {
        uint h = (uint)a * 0x9E3779B1u ^ (uint)b * 0x85EBCA77u;
        h ^= h >> 15;
        h *= 0xC2B2AE3Du;
        h ^= h >> 13;
        return (h & 0xFFFF) / 65536f;
    }

    private static float Ease(float t) => Mathf.SmoothStep(0f, 1f, t);

    /// <summary>Its lobes gathered out of those of the ooze it was half of, on its own side of it.</summary>
    public void ComeOutOf(JellyBody whole, Vector3 side)
    {
        void Take(ref Lobe l, int k, int n)
        {
            // Its own half of the other's belt, spread through it, going the way it went.
            ref readonly var from = ref whole._belt[k * whole._belt.Length / Math.Max(1, n)];
            var off = from.At - whole.Middle;
            float across = off.Dot(side);
            l.At = whole.Middle + off + side * (Math.Abs(across) - across) * 0.9f;
            l.Vel = from.Vel + side * 0.9f + Vector3.Up * 0.5f;
            l.Size = Math.Max(l.Size, from.Size * 0.85f);
        }
        for (int k = 0; k < _belt.Length; k++) Take(ref _belt[k], k, _belt.Length);
        for (int k = 0; k < _foot.Length; k++)
        {
            ref var l = ref _foot[k];
            ref readonly var from = ref whole._foot[k * whole._foot.Length / _foot.Length];
            float across = (from.At - whole.Middle).Dot(side);
            (l.At, l.Vel, l.Size) = (from.At + side * (Math.Abs(across) - across), Vector3.Zero, from.Size);
        }
        (_core.At, _core.Vel, _core.Size) = (whole.Middle + side * 0.35f * whole.R, side * 1.2f, 0.62f * whole.R);
        (_way, _placed, Middle, Floor, Tall, PartAge) = (whole._way, true, _core.At, whole.Floor, whole.Tall, 0f);
        Shiver = 1f;
    }

    /// <summary>A blow or a shot into it from <paramref name="from"/> at <paramref name="height"/> over its floor: dented, shivering, and gashed if it was a blade's.</summary>
    public void Struck(Vector3 from, float height, float power, bool blade, int seed)
    {
        var dir = (Middle - from) with { Y = 0f };
        dir = dir.LengthSquared() > 1e-5f ? dir.Normalized() : _way;
        var at = Middle - dir * Radius * 0.8f;
        at.Y = Floor + Math.Clamp(height, 0.15f * Tall, 0.85f * Tall);
        float push = (1.6f + 2.4f * power) * Math.Min(1f, 0.35f / R + 0.3f);
        void Hit(ref Lobe l)
        {
            float near = Math.Max(0f, 1f - l.At.DistanceTo(at) / (1.5f * Radius));
            l.Vel += dir * push * (0.25f + 1.4f * near) + new Vector3(0f, push * (0.35f - near) * 0.8f, 0f);
            l.SizeVel -= near * push * 0.4f * R;
        }
        for (int k = 0; k < _belt.Length; k++) Hit(ref _belt[k]);
        Hit(ref _core);
        Shiver = Math.Min(1f, Shiver + 0.35f + 0.5f * power);
        if (!blade) return;
        // Slantwise down across the side it came from.
        var side = new Vector3(-dir.Z, 0f, dir.X);
        float slant = Rand(seed, 3) < 0.5f ? 1f : -1f;
        _cutFrom = at - Middle + side * slant * 0.65f * Radius + Vector3.Up * 0.35f * Tall;
        _cutTo = at - Middle - side * slant * 0.6f * Radius - Vector3.Up * 0.25f * Tall;
        (_cutAge, _cutWide) = (0f, (0.13f + 0.09f * power) * Radius);
    }

    /// <summary>Knocked loose all over, as it is hit by fire or lands from something.</summary>
    public void Shake(float how) => Shiver = Math.Min(1f, Shiver + how);

    /// <summary>
    /// Moves it on by <paramref name="dt"/> seconds. <paramref name="ground"/>: the height (metres) of the land as drawn at a
    /// place, near enough to the level it stands on.
    /// </summary>
    public void Step(in Doing d, float dt, Func<float, float, float, float> ground)
    {
        if (dt <= 0f && _placed) return;
        int steps = Math.Clamp((int)MathF.Ceiling(dt * 75f), 1, 8);
        float h = Math.Min(dt / steps, 0.03f);
        for (int s = 0; s < steps; s++) Move(in d, h, ground);
    }

    private void Move(in Doing d, float dt, Func<float, float, float, float> ground)
    {
        _time += dt;
        var speed = d.Speed with { Y = 0f };
        float pace = speed.Length();
        _fast = Mathf.MoveToward(_fast, Math.Min(1f, pace / 0.9f), dt * 3f);
        // It turns the way it goes, or to its foe.
        var want = pace > 0.12f ? speed / pace : d.Face.LengthSquared() > 0.1f ? d.Face : _way;
        float turn = Math.Min(1f, dt * 5f);
        var way = (_way * (1f - turn) + want * turn) with { Y = 0f };
        if (way.LengthSquared() > 1e-4f) _way = way.Normalized();
        var side = new Vector3(_way.Z, 0f, -_way.X);
        _swell = Mathf.MoveToward(_swell, d.Holds ? 1f : 0f, dt * (d.Holds ? 2.2f : 1.4f));
        Shiver = Math.Max(0f, Shiver - dt * 1.6f);
        _cutAge += dt;
        SwallowAge += dt;
        PartAge += dt;
        BurpAge += dt;
        if (Ends != Ending.None) EndAge += dt;

        float r = Radius;
        var feet = d.Feet;
        // Flowing onto whoever it has struck to swallow, then back to where the rules have it.
        if (SwallowAge < SwallowSeconds)
        {
            float on = SwallowAge < 0.3f ? Ease(SwallowAge / 0.3f) : 1f - Ease((SwallowAge - 0.45f) / (SwallowSeconds - 0.45f));
            feet += (SwallowFrom - d.Feet) with { Y = 0f } * (0.8f * on);
        }
        Floor = ground(feet.X, feet.Z, feet.Y);
        feet.Y = Floor;

        // Drawn out long and low, then heaped up, once for every body length it goes.
        float length = 0.7f * r;
        _flow = Mathf.PosMod(_flow + (pace + 0.05f * r) * dt * Under / (2f * length), 1f);
        _surge += (pace * 2.6f / r + 1.1f) * dt;
        float heave = 0.5f + 0.5f * MathF.Sin(_surge), going = _fast;
        float lunge = 0f, up = 0f; // leaning into a blow, and rearing before it
        float leapY = 0f;
        Strike(in d, dt, r, feet, ref lunge, ref up, ref leapY, ref feet);

        float stretch = 1f + going * (0.5f * heave - 0.1f) + 0.16f * _reach;
        float tall = (1.42f + 0.16f * _swell) * r * (1f - going * (0.3f * heave - 0.04f)) * (1f + 0.3f * up - 0.18f * Math.Max(0f, lunge)) * (1f + 0.045f * MathF.Sin(_time * 1.3f));
        float wide = 0.5f * r / MathF.Sqrt(stretch) * (1f - 0.1f * up);
        if (Ends == Ending.Burst)
        {
            // It lets go all at once: up a little, then down flat and out in all directions.
            float e = Math.Clamp(EndAge / 0.3f, 0f, 1f);
            (tall, stretch, wide) = (tall * Math.Max(0.1f, 1f - e * 1.1f), stretch * (1f + 1.1f * e), wide * (1f + 1.5f * e));
        }
        else if (Ends == Ending.Boiled)
        {
            float e = Ease(EndAge / BoilSeconds);
            (tall, stretch, wide) = (tall * (1f - 0.7f * e) * (1f - 0.8f * Crumbled), stretch * (1f - 0.12f * e), wide * (1f - 0.12f * e));
        }
        Tall = Mathf.Lerp(Tall <= 0f ? tall : Tall, tall, Math.Min(1f, dt * 12f));
        _length = length *= stretch;
        if (!_placed) for (int k = 0; k < Arms; k++) for (int n = 0; n < ArmParts; n++) _arm[k, n] = feet + Vector3.Up * tall * 0.6f;

        // Heavier, slower: the great one rolls where the least one shivers.
        float omega = Math.Clamp(6.2f / MathF.Sqrt(R), 7.5f, 14.5f), damp = 0.36f;
        var carried = speed * 0.85f;
        for (int k = 0; k < _belt.Length; k++)
        {
            ref var l = ref _belt[k];
            float p = Mathf.PosMod(_flow + l.Way, 1f), size = 0.43f * r * (l.Lane == 0f ? 1f : 0.9f) * (1f + 0.12f * MathF.Sin(_time * (1.1f + l.Own) + 9f * l.Own));
            float top = Math.Max(size * 0.5f, tall * (l.Lane == 0f ? 1f : 0.74f) - size * 1.12f), low = 0.3f * r * Math.Min(1f, tall / r);
            float y, z;
            if (p < Under) (z, y) = (length * (1f - 2f * p / Under), low);
            else
            {
                float a = Mathf.Pi * (1f - (p - Under) / (1f - Under));
                (z, y) = (length * MathF.Cos(a), low + (top - low) * MathF.Pow(Math.Max(0f, MathF.Sin(a)), 0.8f));
            }
            float high = y / Math.Max(0.01f, tall);
            z += (lunge * 0.5f - 0.32f * up + going * (0.26f * heave - 0.1f)) * r * high; // the top leans into it
            float x = l.Lane * wide * (1f - 0.25f * high * high);
            // Slow lumps wandering about in it while it does nothing.
            float idle = (0.13f - 0.06f * going) * r;
            x += idle * MathF.Sin(_time * (0.9f + 0.7f * l.Own) + 30f * l.Own);
            y += idle * 0.8f * MathF.Sin(_time * (1.2f + 0.5f * l.Own) + 50f * l.Own);
            z += idle * MathF.Sin(_time * (0.8f + 0.6f * l.Own) + 70f * l.Own);
            Boil(ref size, ref y, l.Own, r);
            if (Ends == Ending.Burst) size *= Math.Max(0.12f, 1f - 1.15f * EndAge / BurstSeconds);
            var to = feet + side * x + _way * z + Vector3.Up * (y + leapY);
            Pull(ref l, to, size, carried, omega * (0.85f + 0.4f * l.Own), damp, dt, ground, 0.22f);
        }
        // The heart of it, that everything hangs on.
        {
            float size = (0.7f + 0.06f * _swell) * r * (Ends == Ending.Burst ? Math.Max(0.05f, 1f - 1.6f * EndAge / BurstSeconds) : 1f), y = 0.46f * tall;
            Boil(ref size, ref y, _core.Own, r);
            var to = feet + Vector3.Up * (y + leapY) + _way * (0.12f * lunge - 0.08f * up) * r;
            Pull(ref _core, to, size, carried, omega * 1.25f, 0.5f, dt, ground, 0.3f);
        }
        // Its foot: spread round its edge on the ground, lagging behind it and reaching ahead of it by turns.
        for (int k = 0; k < _foot.Length; k++)
        {
            ref var l = ref _foot[k];
            float a = l.Way + 0.25f * MathF.Sin(_time * 0.6f + 20f * l.Own), ahead = MathF.Cos(a), across = MathF.Sin(a);
            float out_ = 0.96f + 0.08f * MathF.Sin(_time * (0.9f + 0.6f * l.Own) + 40f * l.Own);
            float reach = going * Math.Max(0f, ahead) * (0.55f * Math.Max(0f, MathF.Sin(_surge + (across > 0f ? 0f : 2.2f) - 0.6f)));
            float trail = going * Math.Max(0f, -ahead) * 0.55f;
            float z = ahead * (length + 0.24f * r) * (out_ + reach + trail), x = across * (wide + 0.42f * r) * out_ * (1f - 0.35f * trail - 0.25f * reach);
            float size = (0.31f + 0.05f * l.Own + 0.06f * Math.Max(0f, lunge)) * r * (1f - 0.3f * trail);
            if (Ends == Ending.Burst)
            {
                float e = Math.Clamp(EndAge / 0.35f, 0f, 1f);
                (x, z, size) = (x * (1f + 0.9f * e * (0.6f + 0.8f * l.Own)), z * (1f + 0.9f * e * (0.6f + 0.8f * l.Own)), size * Math.Max(0.1f, 1.1f - 0.9f * EndAge / BurstSeconds));
            }
            else if (Ends == Ending.Boiled) (x, z) = (x * (1f - 0.25f * Ease(EndAge / BoilSeconds)), z * (1f - 0.25f * Ease(EndAge / BoilSeconds)));
            float air = leapY > 0.05f ? leapY + 0.12f * r : 0f;
            var to = feet + side * x + _way * z + Vector3.Up * (0.02f + air);
            Pull(ref l, to, size, carried * (0.6f + 0.4f * Math.Max(0f, ahead)), omega * (0.7f + 0.3f * l.Own), 0.75f, dt, ground, -0.02f);
        }
        Middle = _core.At;
        Feel(in d, dt);
        _placed = true;
    }

    // Boiling: each lump swells and collapses on its own beat, faster and faster.
    private void Boil(ref float size, ref float y, float own, float r)
    {
        if (Ends != Ending.Boiled) return;
        float t = EndAge / BoilSeconds, left = MathF.Pow(Math.Max(0f, 1f - t), 0.55f);
        float pop = MathF.Pow(Mathf.PosMod(EndAge * (2.6f + 1.8f * own) + own * 7f, 1f), 2f);
        size *= (1f - 0.55f * Crumbled) * (0.3f + 0.7f * left) * (0.82f + 0.5f * pop * (1f - t));
        y += 0.24f * r * pop * (1f - t);
    }

    private void Pull(ref Lobe l, Vector3 to, float size, Vector3 carried, float omega, float damp, float dt, Func<float, float, float, float> ground, float over)
    {
        if (!_placed) (l.At, l.Vel, l.Size, l.SizeVel) = (to, carried, size, 0f);
        // Struck, it goes slack for a moment, and shakes the longer.
        damp *= 1f - 0.45f * Shiver;
        l.Vel += ((to - l.At) * omega * omega - (l.Vel - carried) * (2f * damp * omega)) * dt;
        l.At += l.Vel * dt;
        float so = omega * 1.3f;
        l.SizeVel += ((size - l.Size) * so * so - l.SizeVel * (0.9f * so)) * dt;
        l.Size = Math.Max(0.01f, l.Size + l.SizeVel * dt);
        float least = ground(l.At.X, l.At.Z, Floor) + over * l.Size;
        if (l.At.Y < least)
        {
            l.At.Y = least;
            if (l.Vel.Y < 0f) l.Vel.Y *= -0.25f;
        }
    }

    // ---- striking ----------------------------------------------------------------------------------------------------

    private void Strike(in Doing d, float dt, float r, Vector3 feet, ref float lunge, ref float up, ref float leapY, ref Vector3 stands)
    {
        // Seconds from the blow: before it as it is drawn up, after it as it is drawn back.
        float t = d.Since < DrawBack ? d.Since : d.Fights && d.Until < DrawUp ? -d.Until : float.NaN;
        if (Ends != Ending.None || SwallowAge < SwallowSeconds) t = float.NaN;
        bool leaps = R < 0.28f;
        if (float.IsNaN(t))
        {
            _armOut = Mathf.MoveToward(_armOut, 0f, dt * 6f);
            _reach = Mathf.MoveToward(_reach, 0f, dt * 3f);
            if (_armOut > 0f && !leaps) DrawArm(feet + Vector3.Up * 0.7f * Tall + _way * 0.4f * r, feet + Vector3.Up * 0.6f * Tall + _way * 0.3f * r, r, dt, 0f);
            return;
        }
        if (t < 0f) _wave = d.Gulps;
        var foe = d.Foe + Vector3.Up * Math.Min(d.FoeTall * 0.62f, 1.3f * Tall);
        var to = (foe - feet) with { Y = 0f };
        float far = to.Length();
        up = t < 0f ? Ease((t + DrawUp) / (DrawUp - Whip)) * (1f - Ease((t + Whip) / Whip)) : 0f;
        lunge = t < 0f ? MathF.Pow(Math.Max(0f, 1f + t / Whip), 1.5f) : MathF.Exp(-t * 6f) * MathF.Cos(t * 9f);
        if (leaps)
        {
            // Too small for an arm: it squats and throws itself at them, slaps against them and drops back.
            float go = t < 0f ? Ease((t + 0.2f) / 0.2f) : Math.Max(0f, 1f - t / 0.4f);
            float hit = Math.Min(foe.Y - Floor, 0.55f);
            stands += to * (0.8f * go);
            leapY = t < 0f ? hit * MathF.Sin(go * Mathf.Pi * 0.5f) : hit * Math.Max(0f, 1f - MathF.Pow(t / 0.36f, 2f)) ;
            up = t < 0f ? -0.9f * Ease((t + DrawUp) / 0.3f) * (1f - go) : 0f;
            _armOut = 0f;
            return;
        }
        // Out of the front of its top: up and back over itself, over in an arc, down onto the foe, and drawn in again.
        var root = feet + Vector3.Up * 0.62f * Tall + _way * 0.42f * r;
        var high = feet + Vector3.Up * (Tall + (_wave ? 0.55f : 0.85f) * r) - _way * (_wave ? 0.1f : 0.45f) * r;
        var land = _wave ? foe + _way * 0.12f : foe - (far > 0.05f ? to / far : _way) * 0.1f;
        Vector3 tip;
        float fat = 1f;
        if (t < -Whip) tip = root.Lerp(high, Ease((t + DrawUp) / (DrawUp - Whip)));
        else if (t < 0f)
        {
            float e = MathF.Pow(1f + t / Whip, 1.5f);
            var over = high.Lerp(land, 0.55f) + Vector3.Up * 0.45f * r;
            tip = high.Lerp(over, e).Lerp(over.Lerp(land, e), e);
        }
        else if (t < 0.15f)
        {
            tip = land - Vector3.Up * t * 0.8f;
            fat = 1f + 0.7f * MathF.Sin(t / 0.15f * Mathf.Pi * 0.6f);
        }
        else
        {
            float e = Ease((t - 0.15f) / (DrawBack - 0.2f));
            tip = (land - Vector3.Up * 0.12f).Lerp(root, e) - Vector3.Up * 0.3f * r * MathF.Sin(e * Mathf.Pi);
            fat = 1.4f - 0.5f * e;
        }
        _armOut = t < 0f ? Math.Min(1f, _armOut + dt * 5f) : t < 0.25f ? 1f : Math.Max(0f, 1f - (t - 0.25f) / (DrawBack - 0.25f));
        _armFat = Mathf.Lerp(_armFat, fat, Math.Min(1f, dt * 30f));
        _reach = Mathf.MoveToward(_reach, t is > -Whip and < 0.2f ? 1f : 0f, dt * 6f);
        float slack = t < 0f ? 0.5f : 0.25f - 0.6f * Math.Max(0f, t - 0.15f); // the bow of it, sagging as it is drawn back
        DrawArm(root, tip, r, dt, slack);
    }

    private void DrawArm(Vector3 root, Vector3 tip, float r, float dt, float slack)
    {
        var side = new Vector3(_way.Z, 0f, -_way.X);
        int arms = _wave ? Arms : 1;
        for (int a = 0; a < Arms; a++)
        {
            float off = a == 0 ? 0f : a == 1 ? 1f : -1f;
            var from = root + side * off * 0.34f * r;
            var to = a < arms ? tip + side * off * 0.3f * r : from;
            var bend = from.Lerp(to, 0.45f) + Vector3.Up * slack * (0.3f * r + 0.5f * from.DistanceTo(to));
            for (int n = 0; n < ArmParts; n++)
            {
                float f = (n + 1f) / ArmParts;
                var at = from.Lerp(bend, f).Lerp(bend.Lerp(to, f), f);
                // The further out, the later it comes after: a whip.
                float omega = 46f - 16f * f;
                ref var p = ref _arm[a, n];
                ref var v = ref _armVel[a, n];
                v += ((at - p) * omega * omega - v * (1.25f * omega)) * dt;
                p += v * dt;
                if (p.Y < Floor + 0.04f) p.Y = Floor + 0.04f;
            }
        }
    }

    // Standing about: a finger put out towards whoever is near, waved about, and drawn in again.
    private void Feel(in Doing d, float dt)
    {
        _feelAge += dt;
        bool busy = _fast > 0.35f || d.Since < 1f || d.Fights || d.Holds || Ends != Ending.None || PartAge < 2f;
        if (busy && _feelAge < 0.9f) _feelAge = Math.Max(_feelAge, 0.9f); // drawn in at once
        if (busy || _feelAge < FeelSeconds) return;
        _feelWait -= dt;
        if (_feelWait > 0f) return;
        int n = (int)(_time * 10f);
        _feelWait = 0.8f + 2.5f * Rand(Id, n);
        _feelAge = 0f;
        float a = Mathf.Tau * Rand(Id, n + 1);
        _feel = d.Near is { } who ? ((who - Middle) with { Y = 0f }).Normalized().Rotated(Vector3.Up, 0.7f * (Rand(Id, n + 2) - 0.5f)) : new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
    }

    private const float FeelSeconds = 2.1f;

    // ---- its skin ----------------------------------------------------------------------------------------------------

    /// <summary>Puts all of it, as it is now, into <paramref name="skin"/>.</summary>
    public void PutInto(JellySkin skin)
    {
        float r = Radius;
        var mid = _core.At;
        skin.Ball(mid, _core.Size);
        // What it rests on, low down from end to end of it: no light shows between its lobes under it.
        float bed = Floor + 0.3f * r, lie = 0.45f * r * Math.Max(0.4f, Math.Min(1.2f, _length / (0.7f * r)));
        if (Ends == Ending.None && mid.Y < Floor + 1.2f * r)
            skin.Rope(new Vector3(mid.X, bed, mid.Z) - _way * lie, new Vector3(mid.X, bed, mid.Z) + _way * lie, 0.5f * r, 0.5f * r);
        foreach (ref readonly var l in _belt.AsSpan())
        {
            skin.Ball(l.At, l.Size);
            // One flung far out hangs on by a neck.
            float far = l.At.DistanceTo(mid);
            if (far > 1.25f * r && Ends == Ending.None) skin.Rope(mid, l.At, 0.2f * r, 0.6f * l.Size);
        }
        foreach (ref readonly var l in _foot.AsSpan())
        {
            skin.Ball(l.At, l.Size);
            if (l.At.DistanceTo(mid) > 1.3f * r && Ends == Ending.None) skin.Rope(new Vector3(mid.X, l.At.Y + 0.1f * r, mid.Z), l.At, 0.2f * r, 0.7f * l.Size);
        }
        if (_armOut > 0.03f)
        {
            float root = (_wave ? 0.3f : 0.27f) * r * _armOut, end = (_wave ? 0.24f : 0.17f) * r * _armOut;
            for (int a = 0; a < (_wave ? Arms : 1); a++)
            {
                skin.Rope(mid.Lerp(_arm[a, 0], 0.6f), _arm[a, 0], root, Mathf.Lerp(root, end, 1f / ArmParts));
                for (int n = 1; n < ArmParts; n++) skin.On(_arm[a, n], Mathf.Lerp(root, end, (n + 1f) / ArmParts));
                // The fist at the end of it.
                skin.Ball(_arm[a, ArmParts - 1], (_wave ? 0.22f : 0.24f) * r * _armOut * Math.Max(0.6f, _armFat));
            }
        }
        if (_feelAge < FeelSeconds && EndAge < 0.25f)
        {
            float o = MathF.Sin(Math.Clamp(_feelAge / FeelSeconds, 0f, 1f) * Mathf.Pi) * (1f - EndAge / 0.25f);
            o = MathF.Pow(o, 0.7f);
            var from = mid + _feel * 0.45f * r + Vector3.Up * 0.05f * r;
            var side = new Vector3(_feel.Z, 0f, -_feel.X);
            var bend = from + _feel * 0.6f * r * o + Vector3.Up * (0.1f + 0.3f * o) * r;
            var tip = from + _feel * (0.4f + 1.05f * o) * r + Vector3.Up * (0.35f * o + 0.14f * MathF.Sin(_feelAge * 6f)) * r + side * 0.22f * r * MathF.Sin(_feelAge * 4.3f) * o;
            skin.Rope(from, bend, 0.28f * r, 0.19f * r);
            skin.On(bend.Lerp(tip, 0.5f) + Vector3.Up * 0.05f * r * o, 0.155f * r);
            skin.On(tip, 0.125f * r);
            skin.Ball(tip, 0.11f * r * o);
        }
        if (SwallowAge < SwallowSeconds && Ends == Ending.None)
        {
            // Lips drawn up round whoever it has: a ring that climbs, leans in and shuts over their head.
            float rise = Ease((SwallowAge - 0.03f) / 0.3f), shut = Ease((SwallowAge - 0.2f) / 0.28f), gone = Ease((SwallowAge - 0.5f) / 0.45f);
            var round = SwallowFrom.Lerp(mid with { Y = Floor }, Ease((SwallowAge - 0.45f) / 0.5f));
            float high = 1.08f * Math.Max(0.75f, Math.Min(1f, Tall / 0.8f)), wideAt = 0.36f + 0.08f * (1f - rise);
            for (int k = 0; k < Lips; k++)
            {
                float a = k * Mathf.Tau / Lips + 0.3f * Rand(Id, 60 + k), late = 0.85f + 0.3f * Rand(Id, 70 + k);
                var out_ = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
                float y = high * Math.Min(1f, rise * late), size = (0.17f + 0.04f * shut) * (1f - gone);
                if (size < 0.02f) continue;
                var foot = round + out_ * wideAt + Vector3.Up * 0.06f;
                var brim = round + out_ * wideAt * (1.05f - 0.95f * shut) + Vector3.Up * (0.08f + y * (1f - 0.55f * gone));
                skin.Rope(foot, foot.Lerp(brim, 0.55f) + out_ * 0.1f * (1f - gone), size, size * 0.95f);
                skin.On(brim, size * 0.72f);
            }
        }
        if (BurpAge < BurpSeconds)
        {
            float t = BurpAge / BurpSeconds;
            skin.Ball(mid + Vector3.Up * (0.25f + 0.5f * Ease(t)) * Tall, (0.12f + 0.42f * t * t) * r);
        }
        if (_cutAge < CutSeconds && Ends == Ending.None)
        {
            float open = MathF.Sin(MathF.Pow(_cutAge / CutSeconds, 0.45f) * Mathf.Pi);
            if (open > 0.03f) skin.Cut(mid + _cutFrom, mid + _cutTo, _cutWide * (0.5f + 0.6f * open), 1.1f * open);
        }
        // Strands to its other half: sagging, thinning, each snapping in its own time (put in once, by the first of the two).
        if (Twin is { } twin && PartAge < PartSeconds && Id < twin.Id)
            for (int k = 0; k < 4; k++)
            {
                float snap = 0.3f + 0.45f * Rand(Id, 80 + k), t = PartAge / snap;
                float along = (k - 1.5f) * 0.38f * R, y = 0.25f + 0.55f * Rand(Id, 90 + k);
                var apart = (twin._core.At - _core.At) with { Y = 0f };
                var cross = apart.LengthSquared() > 1e-5f ? new Vector3(-apart.Z, 0f, apart.X).Normalized() : _way;
                Vector3 a = _core.At + cross * along, b = twin._core.At + cross * along * 0.8f;
                (a.Y, b.Y) = (Floor + y * Tall, twin.Floor + y * twin.Tall);
                float thick = (0.42f + 0.2f * Rand(Id, 95 + k)) * R * MathF.Pow(Math.Max(0f, 1f - 0.8f * Math.Min(1f, t)), 1.4f);
                var low = a.Lerp(b, 0.5f) - Vector3.Up * (0.1f + 0.35f * Math.Min(1f, t)) * y * Tall;
                if (t < 1f)
                {
                    skin.Rope(a, low, thick * 1.35f, thick * 0.75f);
                    skin.On(b, thick * 1.35f);
                }
                else
                {
                    // Snapped: each end drawn back into its own.
                    float back = Math.Min(1f, (PartAge - snap) / 0.18f);
                    if (back >= 1f) continue;
                    skin.Rope(a, a.Lerp(low, 0.85f * (1f - back)), thick * 1.2f, thick * 0.6f);
                    skin.Rope(b, b.Lerp(low, 0.85f * (1f - back)), thick * 1.2f, thick * 0.6f);
                }
            }
    }

    /// <summary>Seconds a gash takes to run shut, and a belch to come up and burst.</summary>
    private const float CutSeconds = 0.8f;
    public const float BurpSeconds = 0.55f;

    /// <summary>Whoever it swallows pushes at it from inside: a bump at <paramref name="at"/>, that far out.</summary>
    public static void Bump(JellySkin skin, Vector3 at, float size) => skin.Ball(at, size);
}
