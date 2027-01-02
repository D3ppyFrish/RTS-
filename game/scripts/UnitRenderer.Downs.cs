using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;
using Rts.Game.Sound;
using Rts.Sim;
using Rts.Sim.Content;
using Rts.Sim.Units;

namespace Rts.Game;

// Knocked off their feet (the look only). The rules knock a unit down for a while by gores, stampedes, bosses' slams and
// the like (CombatSystem.Knockdowns): it neither walks nor strikes until UnitStore.Stunned runs out. Here it goes down as
// it is struck, thrown a little off the ground and away from the blow, turning so that it falls along it, onto its back or,
// struck from behind, its face; lies there; and starts to get up in time to be on its feet as the rules let it go. The
// poses are Detail/DetailedUnits.Downs.cs's, the dust and the thud where it lands CombatRenderer.Downs.cs's and Sounds.cs's.
public partial class UnitRenderer
{
    /// <summary>--downs=off: units knocked down stand where they are until it is over, as they used to.</summary>
    public static bool Downs { get; set; } = true;

    /// <summary>In the lab (--lab=down, --lab-down=SECONDS): how long each is down.</summary>
    public static float LabDown { get; set; } = 1.8f;

    /// <summary>Seconds after the rules let it go that a unit is quite upright: its last step out of the crouch is already on its way.</summary>
    private const float UpLate = 0.14f;

    /// <summary>How high (blocks) a man is thrown off the ground as he goes down.</summary>
    private const float DownHop = 0.3f;

    internal sealed class KnockedOver
    {
        public long Tick;
        /// <summary>Seconds it takes to hit the ground, and to get up again.</summary>
        public float Fall, Rises;
        /// <summary>Away from the blow (a unit's length), how far (blocks) it is thrown that way and how high off the ground.</summary>
        public float WayX, WayZ, Far, Hop;
        /// <summary>The way it faced as it was struck, and how far it turns to fall along the blow.</summary>
        public float Yaw, Turn;
        public bool Forward, Side, GetsUp, Landed, Steel;
        /// <summary>How far (seconds, a dead man's time: see DetailedUnits.Toppled) it had gone over already as it was struck, and has now.</summary>
        public float From, Seconds;
        /// <summary>When (seconds since it was struck) it began to get up, less than 0 for one still lying there.</summary>
        public float Up = -1f;
        /// <summary>Struck again as it was getting up: when (seconds since it was first struck), and how far up it was then, 0 for one that was not.</summary>
        public float Sank, SankFrom;
        /// <summary>How far through getting up it is (0..1), and the way it was last drawn facing.</summary>
        public float Rise, Faces;
    }

    private readonly Dictionary<int, KnockedOver> _downs = new();
    private readonly List<int> _downsOver = new();
    private long _downSeen = -1;
    private int _downCount, _downBacks, _downFaces, _downBeasts, _gotUp, _killedDown;

    /// <summary>Those that hit the ground this frame: where (metres), which way they went over, and how big they are (a man 1).</summary>
    public readonly List<(Vector3 At, Vector3 Way, float Size)> DownLandings = new();

    /// <summary>The same, for <c>Sounds.Downed</c> to take: where, how big and whether in plate or mail.</summary>
    public readonly List<(Vector3 At, float Size, bool Steel)> DownsHeard = new();

    /// <summary>For scripted tests: units knocked off their feet so far, onto their backs, their faces and (beasts and riders) their sides; those lying there now; those up again, and those killed where they lay.</summary>
    public string DescribeDowns() =>
        $"knocked_flat={_downCount} flat_on_back={_downBacks} flat_on_face={_downFaces} flat_on_side={_downBeasts} flat_now={_downs.Count} got_up={_gotUp} killed_lying={_killedDown}";

    /// <summary>One of <see cref="DescribeDowns"/>'s counts by a short name, for a script to wait on.</summary>
    public int DownsSeen(string what) => what switch
    {
        "back" => _downBacks, "face" => _downFaces, "side" => _downBeasts, "up" => _gotUp, "killed" => _killedDown, "now" => _downs.Count, _ => _downCount,
    };

    /// <summary>For scripted input: the unit knocked down last that is still there (its id), 0 for none.</summary>
    public int DownLast { get; private set; }

    /// <summary>How fast (of the whole way up, a second) one struck again as it gets up sinks back to the ground.</summary>
    private const float SinkPace = 2.6f;

    private const float DownLand = DetailedUnits.StaggerSeconds + DetailedUnits.FallSeconds;

    /// <summary>Takes on the units knocked down since the last frame, and lets go of those that are gone.</summary>
    private void FindDowns()
    {
        DownLandings.Clear();
        var noted = _sim.Combat.Knockdowns;
        // Played back from an earlier tick (a replay rewound): nobody is down that was.
        if (_sim.Tick <= _downSeen)
        {
            _downSeen = -1;
            _downs.Clear();
        }
        if (noted.Count > 0 && noted[^1].Tick > _downSeen)
        {
            foreach (var k in noted) if (k.Tick > _downSeen) Fell(in k);
            _downSeen = noted[^1].Tick;
        }
        if (_downs.Count == 0) return;
        _downsOver.Clear();
        foreach (int id in _downs.Keys) if (_sim.Units.IndexOf(id) < 0) _downsOver.Add(id);
        foreach (int id in _downsOver) _downs.Remove(id);
    }

    private void Fell(in Knockdown k)
    {
        var u = _sim.Units;
        int i = u.IndexOf(k.Unit);
        if (i < 0 || k.Unit >= _yawById.Length) return;
        DownLast = k.Unit;
        if (!Downs) return;
        var def = _sim.Content.Units[u.Def[i]];
        string model = _modelByOwnerDef[LookOwner(i) & 7][LookDef(i)];
        // Not those that keep their feet, have none, or have a look of their own for it; nor one held where it stands by hands
        // or roots out of the ground, however long the rules hold it.
        if (def.Machine || def.IsBoat || def.SiegeTower || IsEngine(def) || IsCart(def) || def.Ooze != null || def.Mimic != null || def.Incorporeal > 0 || def.Lair?.Burrow != null
            || def.Lair?.Kraken != null || def.Dragon != null || u.Aboard[i] != 0 || u.Engulfed[i] != 0 || u.Asleep[i] > 0 || u.Stone[i] > 0 || _climbs.ContainsKey(k.Unit)
            || k.Move is { } move && DetailedUnits.LookOf(move.Id, 3) is MoveLook.Drag or MoveLook.Roots) return;
        if (def.Flies && (u.Y[i] > _sim.Movement.GroundUnder(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) || (k.Unit < _flyById.Length && _flyById[k.Unit] > 0.3f))) return;
        float total = k.Ticks / (float)Simulation.TicksPerSecond;
        if (_downs.TryGetValue(k.Unit, out var had))
        {
            // Struck again as it lies there: it stays down, as long as the rules now hold it; one getting up sinks back, one
            // nearly on its feet goes over again.
            if (had.Rise < 0.7f)
            {
                if (had.Rise > 0f) (had.Up, had.Sank, had.SankFrom) = (-1f, (k.Tick - had.Tick) / (float)Simulation.TicksPerSecond, had.Rise);
                return;
            }
            _downs.Remove(k.Unit);
        }
        float x = u.X[i].ToFloat(), z = u.Z[i].ToFloat(), wx = x - k.FromX.ToFloat(), wz = z - k.FromZ.ToFloat(), far = MathF.Sqrt(wx * wx + wz * wz), yaw = _yawById[k.Unit];
        (wx, wz) = far > 0.05f ? (wx / far, wz / far) : (-MathF.Sin(yaw), -MathF.Cos(yaw));
        bool forward = MathF.Sin(yaw) * wx + MathF.Cos(yaw) * wz > 0f;
        bool side = FallsOnItsSide(u.Def[i], model), gets = !side && _detail.GetsUp(model);
        float tall = Math.Max(0.5f, _detail.Tall(model)), size = tall / 0.97f, light = 1f / Math.Max(1f, size);
        var d = new KnockedOver
        {
            Tick = k.Tick, WayX = wx, WayZ = wz, Yaw = yaw, Forward = forward, Side = side, GetsUp = gets, Faces = yaw,
            // A tall one takes longer to come down, but nobody is still falling when it is time to get up.
            Fall = Math.Clamp(0.4f * total, 0.2f, 0.36f * MathF.Sqrt(Math.Max(1f, size))),
            Rises = Math.Clamp(0.5f * total, 0.36f, 0.95f) + UpLate,
            Far = 0.35f * light, Hop = (total > 0.7f ? DownHop : 0.7f * DownHop) * light,
            From = 0.05f, Steel = Sounds.ArmourOf(def, BodyPart.Torso) != ArmourSound.Flesh,
        };
        d.Turn = side ? 0f : Math.Clamp(Mathf.Wrap((forward ? MathF.Atan2(wx, wz) : MathF.Atan2(-wx, -wz)) - yaw, -MathF.PI, MathF.PI), -1.2f, 1.2f);
        // Something solid behind it: it goes down where it stands.
        int cx = (int)MathF.Floor(x + wx * 0.9f), cz = (int)MathF.Floor(z + wz * 0.9f);
        bool Solid(int y) => !_sim.World.InBounds(cx, y, cz) || BlockInfo.IsSolid(_sim.World.Get(cx, y, cz));
        if (Solid(u.Y[i]) || Solid(u.Y[i] + 1)) d.Far = 0f;
        _downs[k.Unit] = d;
        _downCount++;
        if (side || !gets) _downBeasts++;
        else if (forward) _downFaces++;
        else _downBacks++;
    }

    /// <summary>
    /// Steps unit <paramref name="i"/>, if it is knocked down, through its fall, lying there and getting up, and moves where it
    /// is drawn (<paramref name="x"/>, <paramref name="z"/>, blocks) with it. Gives back how it is, null for one on its feet.
    /// </summary>
    private KnockedOver? StepDown(int i, int id, float alpha, ref float x, ref float z)
    {
        if (_downs.Count == 0 || !_downs.TryGetValue(id, out var d)) return null;
        float since = Math.Max(0f, (_sim.Tick - 1 - d.Tick + alpha) / Simulation.TicksPerSecond);
        float left = Math.Max(0f, (_sim.Units.Stunned[i] - alpha) / Simulation.TicksPerSecond);
        // On the match's clock, so that nobody gets up while it is paused.
        if (d.SankFrom > 0f)
        {
            d.Rise = Math.Max(0f, d.SankFrom - Math.Max(0f, since - d.Sank) * SinkPace);
            if (d.Rise <= 0f) d.SankFrom = 0f;
        }
        else if (d.Up < 0f && since > d.Fall + 0.06f && left < d.Rises - UpLate) d.Up = since;
        if (d.Up >= 0f) d.Rise = Math.Clamp((since - d.Up) / d.Rises, 0f, 1f);
        if (d.Rise >= 1f || _sim.Units.Asleep[i] > 0 || _sim.Units.Engulfed[i] != 0)
        {
            _downs.Remove(id);
            _gotUp++;
            return null;
        }
        d.Seconds = Falling(since, d.Fall, d.From);
        float thrown = Math.Min(1f, since / d.Fall), back = Mathf.SmoothStep(0.3f, 1f, d.Rise);
        thrown = d.Far * (1f - (1f - thrown) * (1f - thrown)) * (1f - back);
        (x, z) = (x + d.WayX * thrown, z + d.WayZ * thrown);
        return d;
    }

    /// <summary>
    /// How far into its fall (seconds, a dead man's time) one is <paramref name="since"/> seconds after it was struck: the
    /// dead sag and go over ever faster, but this one is thrown, and is on its way over from the start.
    /// </summary>
    private static float Falling(float since, float fall, float from = 0.05f) =>
        since < fall ? Mathf.Lerp(from, DownLand, MathF.Pow(Math.Max(0f, since / fall), 0.4f)) : DownLand + since - fall;

    /// <summary>How high (blocks) one knocked down is off the ground, and the way it is drawn facing when it would face <paramref name="yaw"/>.</summary>
    private float DownFacing(KnockedOver d, float alpha, ref float yaw)
    {
        float t = Math.Clamp((_sim.Tick - 1 - d.Tick + alpha) / Simulation.TicksPerSecond / d.Fall, 0f, 1f);
        yaw = d.Faces = Mathf.LerpAngle(d.Yaw + d.Turn * Mathf.SmoothStep(0f, 0.9f, t), yaw, Mathf.SmoothStep(0.4f, 1f, d.Rise));
        return d.Hop * 4f * t * (1f - t);
    }

    /// <summary>Tells the pose of one knocked down, drawn at <paramref name="at"/>, and notes it when it hits the ground.</summary>
    private void DownMotion(KnockedOver d, ref DetailedUnits.Motion mo)
    {
        mo.Death = DownDeath(d);
        mo.Down = new DetailedUnits.Downed(Math.Max(0f, d.Seconds - DownLand), d.GetsUp ? d.Rise : 0f);
        (mo.Tumble, mo.Flourish, mo.Jolt, mo.Ward) = (0f, 0f, 0f, 0f);
    }

    /// <summary>How far it has gone over: one with no legs to get up on comes up the way it went down.</summary>
    private static DetailedUnits.Death DownDeath(KnockedOver d) =>
        new(d.GetsUp || d.Rise <= 0f ? d.Seconds : DownLand * (1f - Mathf.SmoothStep(0f, 1f, d.Rise)), d.Forward, d.Side, false);

    /// <summary>How far over the plain model of one knocked down is tipped (radians, forwards positive), for those drawn far off.</summary>
    private static float DownTip(KnockedOver d)
    {
        var lay = DownDeath(d);
        float over = DetailedUnits.Toppled(lay.Seconds, lay.Lie) * (d.GetsUp ? 1f - Mathf.SmoothStep(0f, 1f, d.Rise) : 1f);
        return d.Forward ? over : -over;
    }

    /// <summary>Notes the landing of one knocked down, drawn at <paramref name="at"/> (metres), once.</summary>
    private void DownLands(KnockedOver d, string model, Vector3 at)
    {
        if (d.Landed || d.Seconds < DownLand) return;
        d.Landed = true;
        float tall = Math.Max(0.5f, _detail.Tall(model));
        DownLandings.Add((at, new Vector3(d.WayX, 0f, d.WayZ), tall / 0.97f));
        if (DownsHeard.Count < 24) DownsHeard.Add((at, tall / 0.97f, d.Steel));
    }

    /// <summary>One killed as it lay knocked down, or as it got up, stays down: its body falls back from where it had got to.</summary>
    private void DieLying(Corpse c)
    {
        if (!_downs.Remove(c.Death.Id, out var d)) return;
        // Nearly on its feet, it falls as anyone does.
        if (d.Rise > 0.7f || c.Overboard) return;
        _killedDown++;
        (c.Down, c.Past) = (d, d.GetsUp || d.Rise <= 0f ? d.Seconds : DownDeath(d).Seconds);
        (c.Forward, c.Side, c.HeadOff, c.Turn, c.Hop) = (d.Forward, d.Side, false, 0f, 0f);
        c.Yaw = d.Faces;
        (c.PushX, c.PushZ) = (c.PushX * 0.25f, c.PushZ * 0.25f);
    }

    /// <summary>Sinks back what a body had got up again when it was killed, <paramref name="t"/> seconds on.</summary>
    private static void SinkBack(Corpse c, float t, ref DetailedUnits.Motion mo)
    {
        mo.Down = null;
        if (c.Down is not { GetsUp: true, Rise: > 0f } d) return;
        float rise = d.Rise - Math.Max(0f, t) * SinkPace;
        if (rise > 0f) mo.Down = new DetailedUnits.Downed(0f, rise);
    }
}
