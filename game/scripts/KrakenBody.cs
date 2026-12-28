using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game;

/// <summary>
/// One kraken as it moves: eight arms and a mantle, each a chain of points that follow on springs where what it is doing
/// would have them (<see cref="KrakenRenderer"/> says what that is), stiff at the root and slacker towards the tip, so
/// that an arm thrown over cracks like a whip and one at rest is never quite still. Metres, in the world.
/// What it looks like: <c>KrakenSkin.cs</c>.
/// </summary>
public sealed class KrakenBody
{
    /// <summary>Arms, points along one, and how long one is (metres).</summary>
    public const int Arms = 8, Points = 27;
    public const float ArmLength = 9.2f, Step = ArmLength / (Points - 1);
    /// <summary>Points along the mantle: from the skirt between the arms, by the eyes, to the tip of the bag.</summary>
    public const int Ribs = 9;
    /// <summary>How thick an arm is at its root and at its tip (metres, from the middle out).</summary>
    public const float Thick = 0.33f, Thin = 0.035f;
    /// <summary>Where the eyes are along the mantle (one of its <see cref="Ribs"/>).</summary>
    public const int EyeRib = 3;

    /// <summary>What an arm is about.</summary>
    public enum Doing : byte
    {
        /// <summary>Under the water, trailing behind it.</summary>
        Trailing,
        /// <summary>Standing up out of the water, swaying, its tip curled.</summary>
        Standing,
        /// <summary>Round the hull of a boat.</summary>
        Wrapped,
        /// <summary>Round its mast.</summary>
        Masted,
        /// <summary>Thrown down on the water or across a deck.</summary>
        Thrown,
        /// <summary>Lying slack on the water.</summary>
        Limp,
    }

    /// <summary>One arm: its points, the way its suckers face at each, and how fast each is going.</summary>
    public sealed class Arm
    {
        public readonly Vector3[] At = new Vector3[Points], Speed = new Vector3[Points], Inner = new Vector3[Points];
        internal readonly Vector3[] To = new Vector3[Points], ToInner = new Vector3[Points];
        public Doing Doing;
        /// <summary>How hard it is driven (1 as it moves by itself, more as it strikes).</summary>
        public float Drive = 1f;
        /// <summary>How much of it is out of the water (metres), and how wet it still is (0..1).</summary>
        public float Out, Wet;
        /// <summary>How tightly it grips what it is round (0..1), swelling along it.</summary>
        public float Grip;
        /// <summary>Where it comes out of the water.</summary>
        public Vector3 Root;
        /// <summary>Its place on a boat: how far along it (-1..1 of the half), which side it comes over, and how far it slants.</summary>
        public float Along, Side, Slant;
        /// <summary>A steady number of its own (0..1).</summary>
        public float Chance;
        /// <summary>Which of its blows it is at, and whether that one has landed.</summary>
        public int Blow = -1;
        public bool Landed;
    }

    public readonly Arm[] Arm8 = new Arm[Arms];
    public readonly Vector3[] Rib = new Vector3[Ribs], RibSpeed = new Vector3[Ribs];
    private readonly Vector3[] _ribTo = new Vector3[Ribs];
    /// <summary>The way it faces along its mantle's front (where the eyes are), and the way across.</summary>
    public Vector3 Front = Vector3.Back;
    /// <summary>How far its mantle is flattened (1 not at all) as it swims.</summary>
    public float Flat = 1f;
    /// <summary>Its breath: how full the bag is (about 1).</summary>
    public float Full = 1f;
    /// <summary>Whether it has a place yet.</summary>
    public bool Placed;

    private readonly List<Vector3> _path = new(), _pathInner = new();

    public KrakenBody(int id)
    {
        for (int a = 0; a < Arms; a++) Arm8[a] = new Arm { Chance = Chance(id, a + 20) };
    }

    // ---- Where an arm would be -----------------------------------------------------------------------------------

    /// <summary>
    /// An arm standing up out of the water at its root, <paramref name="arm"/>.Out metres of it: it leans
    /// <paramref name="lean"/> (radians) towards <paramref name="to"/>, bends <paramref name="bend"/> more along its length,
    /// and its tip curls <paramref name="curl"/> further, a little out of that plane. The rest of it goes straight down.
    /// </summary>
    public void Stand(Arm arm, Vector3 to, float lean, float bend, float curl, float sway, float time)
    {
        var across = new Vector3(-to.Z, 0f, to.X);
        float below = ArmLength - arm.Out, phase = arm.Chance * 6.28f, spin = arm.Chance < 0.5f ? 1f : -1f;
        var p = arm.Root;
        for (int n = 0; n < Points; n++)
        {
            float s = n * Step;
            if (s <= below)
            {
                arm.To[n] = arm.Root + Vector3.Down * (below - s);
                arm.ToInner[n] = to;
                continue;
            }
            float x = s - below, far = ArmLength - s, share = Math.Min(1f, x / Math.Max(1.5f, arm.Out));
            // A slow wave running out along it, wider towards the tip.
            float wave = sway * share * MathF.Sin(1.15f * x - 1.9f * time + phase);
            float turn = lean + bend * share * share + curl * MathF.Exp(-far / 0.85f) + wave;
            float aside = sway * 1.3f * share * MathF.Sin(0.8f * x - 1.3f * time + 2.1f * phase) + spin * 0.5f * MathF.Exp(-far / 1.1f);
            var way = (Vector3.Up * MathF.Cos(turn) + to * MathF.Sin(turn) + across * MathF.Sin(aside)).Normalized();
            p += way * Math.Min(Step, x);
            arm.To[n] = p;
            arm.ToInner[n] = to * MathF.Cos(turn) - Vector3.Up * MathF.Sin(turn);
        }
    }

    /// <summary>
    /// An arm thrown over: out of the water at its root, over a rail or through the air, down onto <paramref name="target"/>
    /// and on past it, lying there.
    /// </summary>
    public void Throw(Arm arm, Vector3 target, float water, float time)
    {
        var way = target - arm.Root;
        way.Y = 0f;
        float reach = Math.Max(1.2f, way.Length());
        way /= Math.Max(0.01f, way.Length());
        var across = new Vector3(-way.Z, 0f, way.X);
        float deck = Math.Max(target.Y, water + 0.12f), phase = arm.Chance * 6.28f;
        BeginPath();
        AddPath(arm.Root, way);
        AddPath(arm.Root + way * 0.25f + Vector3.Up * (0.75f + 0.6f * (deck - water)), way);
        AddPath((arm.Root + way * (0.36f * reach)) with { Y = deck + 0.72f }, way * 0.5f + Vector3.Down);
        AddPath((arm.Root + way * (0.8f * reach)) with { Y = deck + 0.18f }, Vector3.Down);
        AddPath((arm.Root + way * (reach + 0.5f)) with { Y = deck + 0.08f }, Vector3.Down);
        for (int k = 1; k <= 8; k++)
        {
            float wind = 0.22f * k * MathF.Sin(1.1f * k + phase + 0.8f * time);
            AddPath((arm.Root + way * (reach + 0.5f + 0.9f * k) + across * (0.4f * wind)) with { Y = Math.Max(water + 0.05f, deck + 0.05f - 0.5f * k) }, Vector3.Down);
        }
        Follow(arm);
    }

    /// <summary>An arm lying slack: out from its root along the water in a loose S, <paramref name="deep"/> metres of water over it.</summary>
    public void Lie(Arm arm, Vector3 way, float water, float deep, float time)
    {
        var across = new Vector3(-way.Z, 0f, way.X);
        float below = ArmLength - arm.Out, phase = arm.Chance * 6.28f;
        for (int n = 0; n < Points; n++)
        {
            float s = n * Step, x = Math.Max(0f, s - below);
            float wind = 0.55f * Math.Min(1f, 0.3f * x) * MathF.Sin(0.95f * x + phase + 0.25f * time);
            var p = arm.Root + way * (0.93f * x) + across * wind;
            // It hangs down from where it is fast, then lies along the surface, lifting with the swell.
            p.Y = s < below ? arm.Root.Y - (below - s) : water + 0.03f - deep * MathF.Exp(-0.5f * x) - 0.7f * deep + 0.04f * MathF.Sin(1.3f * time + 0.9f * x + phase);
            arm.To[n] = p;
            arm.ToInner[n] = Vector3.Down;
        }
    }

    /// <summary>
    /// An arm trailing behind it as it swims, off the crown of it at <paramref name="from"/> towards <paramref name="back"/>,
    /// spread <paramref name="spread"/> metres from the rest of them at its widest, never higher than <paramref name="under"/>.
    /// </summary>
    public void Trail(Arm arm, Vector3 from, Vector3 back, float around, float spread, float loose, float under, float time)
    {
        var across = new Vector3(-back.Z, 0f, back.X);
        var out_ = across * MathF.Cos(around) + Vector3.Up * (0.45f * MathF.Sin(around));
        float phase = arm.Chance * 6.28f;
        for (int n = 0; n < Points; n++)
        {
            float s = n * Step, u = s / ArmLength;
            // Out from the others along the first half, in again towards the tips, a wave going back along it.
            float open = 0.42f + spread * MathF.Sin(MathF.PI * Math.Min(1f, 1.15f * u)) + loose * 2.4f * u;
            float wave = (0.1f + 0.5f * u) * 0.5f * MathF.Sin(1.3f * s - 4.2f * time * (1f - 0.7f * loose) + phase);
            arm.To[n] = from + back * (s * (1f - 0.35f * loose)) + out_ * open + across * wave + Vector3.Up * (0.25f * wave * MathF.Cos(phase) - 0.3f * u);
            arm.To[n].Y = Math.Min(arm.To[n].Y, under);
            arm.ToInner[n] = -out_;
        }
    }

    /// <summary>
    /// An arm round the hull lying at <paramref name="lie"/> (its middle at the water line, z ahead): up out of the water on
    /// its side, over the rail, across the deck, and (<paramref name="round"/>, 0..1) down the far side, under the keel and
    /// round again; <paramref name="tight"/> presses it into the planks.
    /// </summary>
    public void Wrap(Arm arm, in Transform3D lie, float length, float beam, float deck, float round, float tight)
    {
        // Round a box with round corners, from below the water on its own side.
        const float bottom = -0.42f;
        float rail = deck + 0.12f, high = 0.5f * (rail - bottom), middle = 0.5f * (rail + bottom), half = 0.5f * beam;
        float along = arm.Along * 0.5f * length;
        // Narrower towards the ends.
        half *= 1f - 0.45f * arm.Along * arm.Along;
        BeginPath();
        float s = 0f;
        Vector3? last = null;
        for (float turn = -0.9f; turn < 11f && s < ArmLength + 1f; turn += 0.12f)
        {
            float r = Radius((ArmLength - arm.Out + s) / ArmLength) * 0.85f + 0.02f - 0.09f * tight;
            float c = MathF.Cos(turn), n = MathF.Sin(turn);
            float x = (half + r) * MathF.Sign(c) * MathF.Pow(MathF.Abs(c), 0.55f), y = middle + (high + r) * MathF.Sign(n) * MathF.Pow(MathF.Abs(n), 0.55f);
            var inner = new Vector3(-c, -n, 0f);
            float z = along + arm.Slant * (turn + 0.9f) / MathF.PI;
            // Just thrown across, the rest of it is still straight out over the far rail.
            if (turn > 1.9f && round < 1f)
            {
                float past = (turn - 1.9f) * 0.8f;
                var straight = new Vector3(-(0.32f * half + past), rail + r + 0.25f * past - 0.04f * past * past, z);
                (x, y) = (Mix(straight.X, x, round), Mix(straight.Y, y, round));
                inner = inner.Lerp(Vector3.Down, 1f - round);
            }
            var p = lie * new Vector3(arm.Side * x, y, z);
            if (last is { } was) s += was.DistanceTo(p);
            last = p;
            AddPath(p, lie.Basis * new Vector3(arm.Side * inner.X, inner.Y, inner.Z));
        }
        Follow(arm);
    }

    /// <summary>An arm over the rail of the hull lying at <paramref name="lie"/>, across the deck to the mast that stands from <paramref name="foot"/> to <paramref name="top"/> (in the hull's own frame), and wound up it, its tip feeling about in the air over whatever it has wound.</summary>
    public void Climb(Arm arm, in Transform3D lie, float beam, float deck, Vector3 foot, Vector3 top, float round, float tight, float time)
    {
        BeginPath();
        void Put(Vector3 p, Vector3 inner, in Transform3D l) => AddPath(l * p, l.Basis * inner);
        float side = arm.Side, half = 0.5f * beam, z = arm.Along * 0.5f * beam + foot.Z;
        Put(new Vector3(side * (half + 0.5f), -0.35f, z), new Vector3(-side, 0f, 0f), lie);
        Put(new Vector3(side * (half + 0.33f), 0.4f * deck, z), new Vector3(-side, 0f, 0f), lie);
        Put(new Vector3(side * (half + 0.12f), deck + 0.42f, z), new Vector3(-0.7f * side, -0.7f, 0f), lie);
        Put(new Vector3(side * 0.55f * half, deck + 0.34f, Mix(z, foot.Z, 0.5f)), Vector3.Down, lie);
        var mast = top - foot;
        float tall = Math.Max(0.5f, mast.Length());
        mast /= tall;
        float s = 2.6f, from = side > 0f ? 0f : MathF.PI, high = 0f, wound = 0f;
        for (float turn = 0.5f; turn < 26f && s < ArmLength + 1f; turn += 0.35f)
        {
            float r = 0.07f + Radius((ArmLength - arm.Out + s) / ArmLength) * (1f - 0.25f * tight);
            float up = deck - foot.Y + 0.3f + 0.105f * turn;
            if (up > 0.93f * tall || s > ArmLength - 1.9f) break;
            (high, wound) = (up, turn);
            var round_ = new Vector3(MathF.Cos(from + turn), 0f, side * MathF.Sin(from + turn));
            var p = foot + mast * up + round_ * r;
            // Not wound yet, it reaches past the mast.
            if (round < 1f) p = p.Lerp(new Vector3(-side * 0.33f * turn, deck + 0.5f + 0.16f * turn, foot.Z + 0.3f), 1f - round);
            Put(p, -round_, lie);
            s += 0.35f * MathF.Sqrt(r * r + 0.105f * 0.105f);
        }
        // The last of it leaves the mast and curls over on itself, opening and closing.
        if (round >= 1f)
        {
            var off = new Vector3(MathF.Cos(from + wound), 0f, side * MathF.Sin(from + wound));
            var go = new Vector3(-off.Z * side, 0f, off.X * side);
            var p = foot + mast * high + off * 0.16f;
            float turned = 0.25f, close = 1f + 0.25f * MathF.Sin(1.7f * time + 6.28f * arm.Chance);
            for (int k = 0; k < 40 && s < ArmLength + 0.6f; k++, s += 0.16f)
            {
                turned += 0.16f * close / (0.62f * MathF.Exp(-0.055f * k));
                p += (go * MathF.Cos(turned) + mast * MathF.Sin(turned) + off * (0.35f + 0.2f * MathF.Sin(1.1f * time))).Normalized() * 0.16f;
                Put(p, mast * MathF.Cos(turned) - go * MathF.Sin(turned), lie);
            }
        }
        Follow(arm);
    }

    private void BeginPath()
    {
        _path.Clear();
        _pathInner.Clear();
    }

    private void AddPath(Vector3 p, Vector3 inner)
    {
        _path.Add(p);
        _pathInner.Add(inner);
    }

    /// <summary>Lays the part of an arm that is out along the path just drawn, a smooth curve through its points, and the rest straight down from where that begins.</summary>
    private void Follow(Arm arm)
    {
        float below = ArmLength - arm.Out;
        int n = 0;
        for (; n < Points && n * Step <= below; n++)
        {
            arm.To[n] = _path[0] + Vector3.Down * (below - n * Step);
            arm.ToInner[n] = _pathInner[0];
        }
        float s = below;
        var last = _path[0];
        for (int k = 0; k + 1 < _path.Count && n < Points; k++)
        {
            Vector3 a = _path[Math.Max(0, k - 1)], b = _path[k], c = _path[k + 1], d = _path[Math.Min(_path.Count - 1, k + 2)];
            int bits = Math.Clamp((int)(b.DistanceTo(c) / 0.08f), 1, 24);
            for (int i = 1; i <= bits && n < Points; i++)
            {
                float t = i / (float)bits;
                var p = b.CubicInterpolate(c, a, d, t);
                float gone = last.DistanceTo(p);
                while (n < Points && s + gone >= n * Step)
                {
                    float share = gone > 1e-5f ? (n * Step - s) / gone : 1f;
                    arm.To[n] = last.Lerp(p, share);
                    arm.ToInner[n] = _pathInner[k].Lerp(_pathInner[k + 1], t);
                    n++;
                }
                s += gone;
                last = p;
            }
        }
        // Longer than the path: it runs on the way that ended.
        var on = _path.Count > 1 ? (_path[^1] - _path[^2]).Normalized() : Vector3.Down;
        for (; n < Points; n++)
        {
            arm.To[n] = last + on * (n * Step - s);
            arm.ToInner[n] = _pathInner[^1];
        }
    }

    // ---- Where the mantle would be -------------------------------------------------------------------------------

    /// <summary>Points along the mantle as it sits up in the water: ahead of its middle and up from the surface (metres).</summary>
    private static readonly (float Ahead, float Up)[] Sitting =
    {
        (0.75f, -1.9f), (0.7f, -1.1f), (0.58f, -0.35f), (0.4f, 0.4f), (0.12f, 1.08f), (-0.35f, 1.75f), (-0.95f, 2.45f), (-1.5f, 3.0f), (-1.85f, 3.3f),
    };

    /// <summary>
    /// The mantle sitting up at <paramref name="at"/> (on the water), facing <paramref name="front"/>, all of it out for
    /// <paramref name="up"/> 1 and all of it under for 0; leaning back <paramref name="back"/> (radians), turned over onto
    /// its side for <paramref name="over"/> 1.
    /// </summary>
    public void Sit(Vector3 at, Vector3 front, float up, float back, float over, float time)
    {
        var across = new Vector3(-front.Z, 0f, front.X);
        float sway = 0.05f * MathF.Sin(0.9f * time), c = MathF.Cos(back), s = MathF.Sin(back);
        for (int n = 0; n < Ribs; n++)
        {
            var (a, u) = Sitting[n];
            (a, u) = (a * c - (u + 1f) * s, (u + 1f) * c + a * s - 1f);
            float side = sway * (u + 1f);
            if (over > 0f)
            {
                // Over about where it meets the water, the bag coming down on it beside it.
                float turn = 1.35f * over, above = u + 0.2f;
                (side, u) = (side * MathF.Cos(turn) + above * MathF.Sin(turn), above * MathF.Cos(turn) - 0.2f + 0.25f * over);
            }
            _ribTo[n] = at + front * a + across * side + Vector3.Up * (u - 4.2f * (1f - up));
        }
        Flatten(1f);
    }

    /// <summary>The mantle swimming under the water at <paramref name="at"/> (its middle), its tip ahead.</summary>
    public void Swim(Vector3 at, Vector3 way, float time)
    {
        var across = new Vector3(-way.Z, 0f, way.X);
        for (int n = 0; n < Ribs; n++)
        {
            float x = Mix(-2.3f, 2.9f, n / (Ribs - 1f));
            _ribTo[n] = at + way * x + across * (0.12f * MathF.Sin(1.7f * time - 0.8f * x)) + Vector3.Up * (0.06f * MathF.Sin(1.1f * time + 0.5f * x));
        }
        Flatten(0.62f);
    }

    private float _flatTo = 1f;
    private void Flatten(float to) => _flatTo = to;

    /// <summary>Shifts where the mantle would be.</summary>
    public void Shift(Vector3 by)
    {
        for (int n = 0; n < Ribs; n++) _ribTo[n] += by;
    }

    // ---- Moving it -----------------------------------------------------------------------------------------------

    /// <summary>How thick an arm is <paramref name="u"/> of the way along it (metres from its middle).</summary>
    public static float Radius(float u) => Thin + (Thick - Thin) * MathF.Pow(1f - Math.Clamp(u, 0f, 1f), 0.86f);

    /// <summary>Everything where it would be at once (it has just come into view).</summary>
    public void Settle()
    {
        foreach (var arm in Arm8)
        {
            Array.Copy(arm.To, arm.At, Points);
            Array.Copy(arm.ToInner, arm.Inner, Points);
            Array.Clear(arm.Speed);
        }
        Array.Copy(_ribTo, Rib, Ribs);
        Array.Clear(RibSpeed);
        Flat = _flatTo;
        Placed = true;
    }

    /// <summary>Moves everything on towards where it would be by <paramref name="dt"/> seconds.</summary>
    public void Move(float dt)
    {
        if (!Placed) { Settle(); return; }
        if (dt <= 0f) return;
        dt = Math.Min(dt, 0.1f);
        int steps = Math.Max(1, (int)MathF.Ceiling(dt * 100f));
        float h = dt / steps;
        for (int k = 0; k < steps; k++)
        {
            foreach (var arm in Arm8) MoveArm(arm, h);
            for (int n = 0; n < Ribs; n++)
            {
                // The bag, all water, wobbles after the head.
                float u = n / (Ribs - 1f), quick = Mix(7.5f, 5f, u), damp = Mix(0.8f, 0.42f, u);
                RibSpeed[n] += ((_ribTo[n] - Rib[n]) * (quick * quick) - RibSpeed[n] * (2f * damp * quick)) * h;
                Rib[n] += RibSpeed[n] * h;
            }
        }
        float on = 1f - MathF.Exp(-9f * dt);
        foreach (var arm in Arm8)
            for (int n = 0; n < Points; n++) arm.Inner[n] = arm.Inner[n].Lerp(arm.ToInner[n], on);
        Flat += (_flatTo - Flat) * (1f - MathF.Exp(-3f * dt));
    }

    private static void MoveArm(Arm arm, float h)
    {
        bool limp = arm.Doing == Doing.Limp;
        for (int n = 0; n < Points; n++)
        {
            float u = n / (Points - 1f);
            float quick = (limp ? Mix(6f, 2.6f, u) : Mix(12f, 6.2f, u)) * arm.Drive, damp = limp ? 0.75f : Mix(0.85f, 0.5f, u);
            arm.Speed[n] += ((arm.To[n] - arm.At[n]) * (quick * quick) - arm.Speed[n] * (2f * damp * quick)) * h;
            // Never so fast that it leaves the picture.
            float fast = arm.Speed[n].LengthSquared();
            if (fast > 40f * 40f) arm.Speed[n] *= 40f / MathF.Sqrt(fast);
            arm.At[n] += arm.Speed[n] * h;
        }
        // No longer and no shorter than it is: each point is pulled along by the one before it.
        for (int n = 1; n < Points; n++)
        {
            var way = arm.At[n] - arm.At[n - 1];
            float is_ = way.Length();
            if (is_ < 1e-4f) continue;
            var by = way * ((Step / is_ - 1f) * 0.75f);
            arm.At[n] += by;
            arm.Speed[n] += by * Math.Min(20f, 0.3f / h);
        }
    }

    /// <summary>Jolts it: everything above the water thrown about, <paramref name="hard"/> metres a second at the tips.</summary>
    public void Jolt(Vector3 way, float hard, int salt)
    {
        for (int a = 0; a < Arms; a++)
        {
            var kick = (way + new Vector3(Chance(salt, a) - 0.5f, Chance(salt, a + 9) - 0.3f, Chance(salt, a + 18) - 0.5f) * 1.6f) * hard;
            for (int n = 0; n < Points; n++)
            {
                float u = n / (Points - 1f);
                Arm8[a].Speed[n] += kick * (u * u);
            }
        }
        for (int n = 0; n < Ribs; n++) RibSpeed[n] += way * (hard * 0.35f * n / Ribs);
    }

    public static float Ease(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    public static float Mix(float a, float b, float t) => a + (b - a) * t;

    /// <summary>A steady number in 0..1 for (a, b).</summary>
    public static float Chance(int a, int b)
    {
        uint h = (uint)a * 2654435761u + (uint)b * 40503u;
        h ^= h >> 15;
        h *= 2246822519u;
        h ^= h >> 13;
        return (h & 0xFFFF) / 65535f;
    }
}
