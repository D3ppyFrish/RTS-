using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;
using Rts.Sim.Content;
using Rts.Sim.Units;

namespace Rts.Game;

// Units held where they are, or slowed, by something that has hold of them (the look only): a web, grasping roots, ice, or
// quicksand underfoot. Here each is followed from being caught to coming free, on the match's clock; the pose it fights
// in is Detail/DetailedUnits.Snares.cs's, the silk and the roots round it CombatRenderer.Snares.cs's.
public partial class UnitRenderer
{
    /// <summary>--snares=off: a web shows nothing on whom it holds and the roots only a wobble, as they used to.</summary>
    public static bool Snares { get; set; } = true;

    /// <summary>How deep (blocks) a man sinks into quicksand as he crosses it, and as he stays in it.</summary>
    private const float SandCrossed = 0.45f, SandStuck = 0.85f;

    private sealed class Caught
    {
        public DetailedUnits.SnareKind Kind;
        /// <summary>The tick it was caught, and the tick it came free (-1 for one that has not).</summary>
        public long Began, Freed = -1;
        /// <summary>Seconds until what caught it gets there (a web or a bolt still in the air), how fast it is held, and the seconds since it was caught when it was last drawn.</summary>
        public float Delay, Hold, Since;
        /// <summary>How deep in the sand it is drawn (blocks).</summary>
        public float Depth;
        public long Frame;
    }

    private readonly Dictionary<int, Caught> _caught = new();
    private readonly List<int> _caughtOver = new();
    private readonly List<(DetailedUnits.Tie Tie, float Ground)> _ties = new();
    private readonly List<(int Id, DetailedUnits.Snare Snare, Vector3 At, float Yaw, float Ground, float Tall, bool Beast)> _held = new();
    private long _caughtTick = -1;
    private int _webbed, _rooted, _icedFast, _sanded, _tornFree, _petrified;

    /// <summary>Those caught or come free since <c>Sounds.Snared</c> last asked: where, by what, and whether it came free.</summary>
    public readonly List<(Vector3 At, DetailedUnits.SnareKind Kind, bool Freed)> SnaresHeard = new();

    /// <summary>For scripted tests: units seen caught in a web, by roots, in ice and in quicksand so far, and those that came free of web or roots; those held now.</summary>
    public string DescribeSnares() =>
        $"caught_web={_webbed} caught_roots={_rooted} caught_ice={_icedFast} caught_sand={_sanded} caught_stone={_petrified} torn_free={_tornFree} held_now={_held.Count} {_detail.DescribeSnares()}";

    /// <summary>One of <see cref="DescribeSnares"/>'s counts by a short name, for a script to wait on.</summary>
    public int SnareSeen(string what) => what switch
    {
        "web" => _webbed, "roots" => _rooted, "ice" => _icedFast, "sand" => _sanded, "stone" => _petrified, "free" => _tornFree, _ => _held.Count,
    };

    /// <summary>For scripted input: the unit caught last that is still there (its id), 0 for none.</summary>
    public int SnareLast { get; private set; }

    /// <summary>
    /// What is held this frame, and how high (metres) the ground under it is: where its body is as it was drawn close up,
    /// or as near as can be told from where it stands and how tall it is.
    /// </summary>
    public IReadOnlyList<(DetailedUnits.Tie Tie, float Ground)> Ties()
    {
        _ties.Clear();
        foreach (var (id, snare, at, stands, ground, tall, beast) in _held)
        {
            int k = _detail.Tied.FindIndex(t => t.Id == id);
            if (k >= 0) { _ties.Add((_detail.Tied[k], ground)); continue; }
            _ties.Add((StandIn(id, snare, at, id >= 0 && id < _yawById.Length ? _yawById[id] : stands, tall, beast), ground));
        }
        return _ties;
    }

    /// <summary>Where the body of one drawn too far off to say is, as near as can be told: standing at <paramref name="at"/> (metres), <paramref name="tall"/> metres high, facing <paramref name="yaw"/>.</summary>
    private static DetailedUnits.Tie StandIn(int id, in DetailedUnits.Snare snare, Vector3 at, float yaw, float tall, bool beast)
    {
        Vector3 ahead = new(MathF.Sin(yaw), 0f, MathF.Cos(yaw)), aside = new(ahead.Z, 0f, -ahead.X);
        var up = Vector3.Up * tall;
        if (!beast)
        {
            var leg = aside * (0.1f * tall);
            return new DetailedUnits.Tie(id, snare, at - leg, at - leg + up * 0.25f, at + leg, at + leg + up * 0.25f, at + up * 0.46f, at + up * 0.52f, at + up * 0.7f,
                at - aside * (0.2f * tall) + up * 0.45f, at + aside * (0.2f * tall) + up * 0.45f, at + up * 0.9f, ahead, aside, 0.17f * tall, 0.12f * tall, tall, false);
        }
        // A beast, lying along on a leg at each corner.
        Vector3 front = ahead * (0.3f * tall), wide = aside * (0.15f * tall), knee = up * 0.22f;
        return new DetailedUnits.Tie(id, snare, at + front - wide, at + front - wide + knee, at + front + wide, at + front + wide + knee, at - front + up * 0.5f, at + up * 0.5f, at + front + up * 0.5f,
            at - wide + up * 0.5f, at + wide + up * 0.5f, at + front * 1.6f + up * 0.7f, ahead, aside, 0.17f * tall, 0.2f * tall, tall, true)
        {
            Foot2 = at - front - wide, Knee2 = at - front - wide + knee, Foot3 = at - front + wide, Knee3 = at - front + wide + knee,
        };
    }

    /// <summary>Lets go of those that are gone or free.</summary>
    private void FindSnares()
    {
        _held.Clear();
        // Played back from an earlier tick (a replay rewound): nobody is held that was.
        if (_sim.Tick < _caughtTick) _caught.Clear();
        _caughtTick = _sim.Tick;
        if (_caught.Count == 0) return;
        _caughtOver.Clear();
        foreach (var (id, c) in _caught) if (_sim.Units.IndexOf(id) < 0 || c.Frame < _frame - 600) _caughtOver.Add(id);
        foreach (int id in _caughtOver) _caught.Remove(id);
    }

    /// <summary>What has hold of unit <paramref name="i"/> now, by the rules, and for how many ticks yet.</summary>
    private (DetailedUnits.SnareKind Kind, int Left) HeldBy(int i)
    {
        var u = _sim.Units;
        // Turned to stone by a basilisk's stare (CombatSystem.Gaze.cs): how far its friends have chipped it free stands
        // for how near it is to letting go, so it shudders more as they work.
        if (u.Petrified[i] > 0)
        {
            float freed = _sim.Combat.FreedShare(i) / 1000f;
            return (DetailedUnits.SnareKind.Stone, freed > 0f ? (int)((1f - freed) * 0.9f * Simulation.TicksPerSecond) : 99 * Simulation.TicksPerSecond);
        }
        if (u.Frozen[i] > 0) return (DetailedUnits.SnareKind.Ice, u.Frozen[i]);
        if (u.Entangled[i] > 0) return (DetailedUnits.SnareKind.Roots, u.Entangled[i]);
        if (u.Webbed[i] > 0) return (DetailedUnits.SnareKind.Web, u.Webbed[i]);
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt(), y = u.Y[i] - 1;
        return _sim.World.InBounds(x, y, z) && _sim.World.Get(x, y, z) == BlockType.Quicksand ? (DetailedUnits.SnareKind.Sand, 0) : default;
    }

    /// <summary>
    /// Steps unit <paramref name="i"/> through being caught and coming free, and how far it is drawn down in the sand
    /// (<paramref name="y"/>, blocks); it goes <paramref name="pace"/> blocks a second. One off the ground, aboard or
    /// swallowed (<paramref name="clear"/>) is not held.
    /// </summary>
    private DetailedUnits.Snare StepSnare(int i, int id, UnitDef def, float alpha, float delta, bool clear, float x, ref float y, float z, float pace)
    {
        if (!Snares) return default;
        var (kind, ticks) = clear || def.Machine || def.IsBoat ? default : HeldBy(i);
        if (!_caught.TryGetValue(id, out var c))
        {
            if (kind == DetailedUnits.SnareKind.None) return default;
            _caught[id] = c = new Caught();
        }
        bool seen = c.Frame >= _frame - 2;
        c.Frame = _frame;
        if (kind == DetailedUnits.SnareKind.None)
        {
            if (c.Freed < 0)
            {
                c.Freed = _sim.Tick;
                if (seen && c.Kind is DetailedUnits.SnareKind.Web or DetailedUnits.SnareKind.Roots)
                {
                    _tornFree++;
                    Heard(c.Kind, true);
                }
            }
        }
        else if (kind != c.Kind || c.Freed >= 0)
        {
            // Caught, or caught by something else, or again: a web takes hold as it arrives, not as it is spat.
            (c.Kind, c.Began, c.Freed, c.Hold, c.Since) = (kind, _sim.Tick, -1, 0f, -1f);
            c.Delay = kind is DetailedUnits.SnareKind.Web or DetailedUnits.SnareKind.Roots or DetailedUnits.SnareKind.Ice ? OnItsWay(id) : 0f;
        }
        float since = (_sim.Tick - 1 - c.Began + alpha) / Simulation.TicksPerSecond - c.Delay, freed = c.Freed < 0 ? 99f : (_sim.Tick - c.Freed + alpha) / Simulation.TicksPerSecond;
        if (c.Freed < 0 && since >= 0f && c.Since < 0f)
        {
            SnareLast = id;
            Heard(kind, false);
            switch (kind)
            {
                case DetailedUnits.SnareKind.Web: _webbed++; break;
                case DetailedUnits.SnareKind.Roots: _rooted++; break;
                case DetailedUnits.SnareKind.Ice: _icedFast++; break;
                case DetailedUnits.SnareKind.Stone: _petrified++; break;
                default: _sanded++; break;
            }
        }
        bool holds = c.Freed < 0 && since >= 0f;
        c.Hold = Mathf.MoveToward(c.Hold, holds ? 1f : 0f, delta * (c.Kind, holds) switch
        {
            (DetailedUnits.SnareKind.Ice or DetailedUnits.SnareKind.Stone, _) => 30f, (DetailedUnits.SnareKind.Sand, _) => 2f,
            (DetailedUnits.SnareKind.Web, true) => 6f, (_, true) => 3.6f, _ => 5f,
        });
        // Down into the sand while it is over it, deeper while it stays, and up out of it again.
        string model = _modelByOwnerDef[LookOwner(i) & 7][LookDef(i)];
        float tall = _detail.Tall(model), ground = y;
        float sunk = holds && c.Kind == DetailedUnits.SnareKind.Sand ? (pace > 0.3f ? SandCrossed : SandStuck) * Math.Clamp(tall / 0.97f, 0.4f, 2f) : 0f;
        c.Depth = seen ? Mathf.MoveToward(c.Depth, sunk, delta * (sunk > c.Depth ? 0.55f : 1.8f)) : sunk;
        y -= c.Depth;
        if (c.Freed >= 0 && freed >= DetailedUnits.FreeSeconds && c.Hold <= 0f && c.Depth <= 0f)
        {
            _caught.Remove(id);
            return default;
        }
        if (holds) _detail.CountHeaves(id, Math.Max(0f, c.Since), since);
        c.Since = since;
        var snare = new DetailedUnits.Snare(c.Kind, c.Hold, Math.Max(0f, since), ticks / (float)Simulation.TicksPerSecond, freed);
        float bs = ChunkMesher.BlockSize;
        if (snare.Any) _held.Add((id, snare, new Vector3(x, y, z) * bs, 0f, ground * bs, tall, _detail.OnFourLegs(model)));
        return snare;

        void Heard(DetailedUnits.SnareKind what, bool free)
        {
            if (SnaresHeard.Count < 24) SnaresHeard.Add((new Vector3(x, _sim.Units.Y[i] + 1f, z) * ChunkMesher.BlockSize, what, free));
        }
    }

    /// <summary>Seconds until the shot that has just struck unit <paramref name="id"/> by the rules is drawn getting there; 0 when none is on its way.</summary>
    private float OnItsWay(int id)
    {
        var shots = _sim.Combat.Shots;
        for (int k = shots.Count - 1; k >= 0; k--)
        {
            var shot = shots[k];
            if (shot.Tick < _sim.Tick - 2) break;
            if (shot.Ranged && (shot.Target == id || shot.Web && shot.Target == 0)) return CombatRenderer.Flight(true, shot.Splash) / Simulation.TicksPerSecond;
        }
        return 0f;
    }
}
