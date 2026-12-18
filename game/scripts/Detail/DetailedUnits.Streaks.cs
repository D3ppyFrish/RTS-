using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// The streak a weapon leaves in the air as it cuts (rigged units only: a streak needs to know where the blade is,
/// see <see cref="Skeleton"/>). While the far end of the thing in a fighting unit's weapon hand moves fast, where it
/// was is remembered for a moment, and a pale ribbon is drawn through those places, from partway up the blade to its
/// end, fading from the blade back. A sword's cut, an axe's chop and a staff's sweep so show the arc they went
/// through even at a frame rate that catches only two or three places of it; a thrust, going along its own line,
/// leaves next to nothing. The ribbon is light added to what is behind it, so it reads as a glint, not a thing.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>Whether streaks are drawn (--streaks=off).</summary>
    public static bool Streaks = true;

    /// <summary>Seconds a place of a streak lasts.</summary>
    private const float StreakSeconds = 0.16f;
    /// <summary>The slowest a blade's end goes to leave a streak, in body heights a second.</summary>
    private const float StreakSpeed = 8f;
    /// <summary>Where along the thing, from the grip (0) to its end (1), the ribbon's inner edge is: most of a blade, the head of a staff.</summary>
    private const float StreakInner = 0.4f, StreakInnerCast = 0.72f;
    private const int StreakPlaces = 12, StreakSteps = 4;

    /// <summary>The places a weapon has just been, newest first.</summary>
    private sealed class Streak
    {
        public readonly Vector3[] Grip = new Vector3[StreakPlaces], Dir = new Vector3[StreakPlaces];
        public readonly float[] Age = new float[StreakPlaces];
        /// <summary>Whether a place is the first of its cut: nothing joins it to the place before.</summary>
        public readonly bool[] First = new bool[StreakPlaces];
        public int Count;
        public float Reach, Inner;
        public Color Tint;
        /// <summary>Where the weapon was the frame before, and whether that frame added a place.</summary>
        public Vector3 LastGrip, LastDir;
        public bool Live, Listed;
        public int Frame = -10;
    }

    private readonly List<Streak> _streaks = new();
    private ImmediateMesh? _streakMesh;
    private MeshInstance3D? _streakNode;

    /// <summary>The streaks drawn last frame (for <c>print</c> and the benchmark).</summary>
    public int StreaksDrawn { get; private set; }

    /// <summary>The colour of the streak a blow of <paramref name="style"/> leaves: steel's pale glint, a spell's cold light.</summary>
    private static Color StreakTint(Strike style) => style == Strike.Cast ? new Color(0.62f, 0.86f, 1f) : new Color(1f, 0.98f, 0.92f);

    /// <summary>
    /// Notes where a fighting unit's weapon is this frame: held at <paramref name="grip"/>, pointing along
    /// <paramref name="dir"/>, <paramref name="reach"/> metres long, the unit <paramref name="height"/> metres tall.
    /// </summary>
    private void Streaking(Puppet puppet, in Motion m, Vector3 grip, Vector3 dir, float reach, float height, bool fresh)
    {
        var s = puppet.Streak ??= new Streak();
        bool follows = !fresh && s.Frame == _frameNo - 1;
        // Blows only: not work, not a bow or a crossbow (nothing swung), not the dying.
        bool blow = m.Fight > 0.5f && m.Death == null && m.Style is Strike.Swing or Strike.Thrust or Strike.Throw or Strike.Cast or Strike.Jab;
        bool fast = false;
        if (follows && blow)
        {
            float moved = (grip + dir * reach - (s.LastGrip + s.LastDir * reach)).Length();
            fast = moved > StreakSpeed * height * _delta;
        }
        if (fast)
        {
            // A cut begins where the blade was the frame before.
            if (!s.Live) Push(s, s.LastGrip, s.LastDir, 0f, true);
            Push(s, grip, dir, 0f, false);
            (s.Reach, s.Inner, s.Tint) = (reach, m.Style == Strike.Cast ? StreakInnerCast : StreakInner, StreakTint(m.Style));
            if (!s.Listed)
            {
                s.Listed = true;
                _streaks.Add(s);
            }
        }
        (s.LastGrip, s.LastDir, s.Live, s.Frame) = (grip, dir, fast, _frameNo);
    }

    private static void Push(Streak s, Vector3 grip, Vector3 dir, float age, bool first)
    {
        int n = Math.Min(s.Count, StreakPlaces - 1);
        for (int k = n; k > 0; k--) (s.Grip[k], s.Dir[k], s.Age[k], s.First[k]) = (s.Grip[k - 1], s.Dir[k - 1], s.Age[k - 1], s.First[k - 1]);
        (s.Grip[0], s.Dir[0], s.Age[0], s.First[0]) = (grip, dir, age, first);
        s.Count = n + 1;
    }

    /// <summary>Ages the streaks by a frame and draws what is left of them.</summary>
    private void DrawStreaks()
    {
        StreaksDrawn = 0;
        if (_streaks.Count == 0 && _streakMesh == null) return;
        if (_streakMesh == null)
        {
            _streakMesh = new ImmediateMesh();
            var material = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled, DisableReceiveShadows = true,
            };
            _streakNode = new MeshInstance3D
            {
                Mesh = _streakMesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = _box,
            };
            AddChild(_streakNode);
        }
        _streakMesh.ClearSurfaces();
        bool begun = false;
        for (int i = _streaks.Count - 1; i >= 0; i--)
        {
            var s = _streaks[i];
            // Older by a frame, but for the places put in this frame; the oldest gone once they have faded out.
            bool added = s.Live && s.Frame == _frameNo;
            for (int k = added ? 1 : 0; k < s.Count; k++) s.Age[k] += _delta;
            while (s.Count > 0 && s.Age[s.Count - 1] >= StreakSeconds) s.Count--;
            if (s.Count < 2 || !Streaks)
            {
                if (s.Count == 0 || !Streaks)
                {
                    (s.Count, s.Listed) = (0, false);
                    _streaks[i] = _streaks[^1];
                    _streaks.RemoveAt(_streaks.Count - 1);
                }
                continue;
            }
            for (int k = 0; k + 1 < s.Count; k++)
            {
                // A place that began a cut is not joined to the cut before it.
                if (s.First[k]) continue;
                if (!begun)
                {
                    _streakMesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
                    begun = true;
                }
                Ribbon(s, k);
            }
            StreaksDrawn++;
        }
        if (begun) _streakMesh.SurfaceEnd();
        _streakNode!.Visible = begun;
    }

    /// <summary>
    /// The ribbon between place <paramref name="k"/> of a streak and the one before it, in a few steps, the blade
    /// turned evenly from the one to the other so the ribbon follows the arc it went through, not the chord.
    /// </summary>
    private void Ribbon(Streak s, int k)
    {
        var mesh = _streakMesh!;
        Vector3 g0 = s.Grip[k], g1 = s.Grip[k + 1], d0 = s.Dir[k], d1 = s.Dir[k + 1];
        float a0 = s.Age[k], a1 = s.Age[k + 1];
        float angle = MathF.Acos(Math.Clamp(d0.Dot(d1), -1f, 1f));
        float sin = MathF.Sin(angle);
        Vector3 inner = default, outer = default;
        Color cin = default, cout = default;
        for (int step = 0; step <= StreakSteps; step++)
        {
            float t = step / (float)StreakSteps;
            var dir = sin > 1e-3f ? (d0 * MathF.Sin((1f - t) * angle) + d1 * MathF.Sin(t * angle)) / sin : d0.Lerp(d1, t).Normalized();
            var grip = g0.Lerp(g1, t);
            // Brightest at the blade and along its end, gone by the time it has lasted.
            float left = Math.Max(0f, 1f - Mix(a0, a1, t) / StreakSeconds);
            float alpha = left * left * 0.7f;
            var nin = grip + dir * (s.Reach * s.Inner);
            var nout = grip + dir * (s.Reach * 1.02f);
            var ncin = new Color(s.Tint.R, s.Tint.G, s.Tint.B, alpha * 0.12f);
            var ncout = new Color(s.Tint.R, s.Tint.G, s.Tint.B, alpha);
            if (step > 0)
            {
                mesh.SurfaceSetColor(cin); mesh.SurfaceAddVertex(inner);
                mesh.SurfaceSetColor(cout); mesh.SurfaceAddVertex(outer);
                mesh.SurfaceSetColor(ncout); mesh.SurfaceAddVertex(nout);
                mesh.SurfaceSetColor(cin); mesh.SurfaceAddVertex(inner);
                mesh.SurfaceSetColor(ncout); mesh.SurfaceAddVertex(nout);
                mesh.SurfaceSetColor(ncin); mesh.SurfaceAddVertex(nin);
            }
            (inner, outer, cin, cout) = (nin, nout, ncin, ncout);
        }
    }
}
