using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

// The hive's own ways as units drawn (the look only): one that has come up out of the ground and strikes harder for it (the
// core's UnitStore.BurstLeft) is flung out of it, and one that molts (UnitStore.Molting) climbs out of its old shell, which
// is left standing behind it for a while and then crumbles. Both go by the match's clock. How they move is
// Detail/DetailedUnits.Hive.cs's, the earth and the scraps of shell CombatRenderer.Hive.cs's.
public partial class UnitRenderer
{
    /// <summary>--hive=off: one that bursts out of the ground only walks out of it, and one that molts only shudders and goes pale, as they used to.</summary>
    public static bool Hive { get; set; } = true;

    /// <summary>How long (seconds) an empty shell is left once whoever wore it is out of it, and takes to crumble; and how many there are at most.</summary>
    private const float ShellStays = 24f, ShellCrumbles = 5f;
    private const int MostShells = 64;
    /// <summary>How long after one another (seconds, at most) those that come up at once are flung out.</summary>
    private const float SprungApart = 0.26f;

    private sealed class Husk
    {
        public int Wearer, Serial;
        public string Model = "";
        public Vector3 At;
        public float Yaw, Size;
        public Color Team;
        /// <summary>The tick the molt began, and the ticks it takes.</summary>
        public long Began;
        public int Ticks;
        /// <summary>Whether whoever wore it has got out of it, or died in it.</summary>
        public bool Out;
        public bool Crumbles;
    }

    private readonly List<Husk> _husks = new();
    private readonly Dictionary<int, long> _sprang = new();
    private readonly List<int> _sprangOver = new();
    /// <summary>The brood a power called up (by id): the tick it was first there.</summary>
    private readonly Dictionary<int, long> _called = new();
    private int _shellsShed, _hiveSprang, _shellSerial;

    public enum HiveMoment { Sprang, Split, Out, Crumbled }

    /// <summary>What the hive did this frame that throws something about: where, how big it is (metres high), and which way it faces.</summary>
    public readonly List<(HiveMoment What, Vector3 At, float Size, float Yaw)> HiveMoments = new();

    /// <summary>The same since <c>Sounds.Hive</c> last asked.</summary>
    public readonly List<(HiveMoment What, Vector3 At)> HiveHeard = new();

    /// <summary>For scripted tests: those drawn bursting up out of the ground, the shells split so far and the empty ones standing about now.</summary>
    public string DescribeHive() => $"hive_sprang={_hiveSprang} shells_shed={_shellsShed} shells_now={_husks.Count} {_detail.DescribeHive()}";

    /// <summary>For scripted input: where the last shell to split stands (metres), or null.</summary>
    public Vector3? ShellLast => _husks.Count > 0 ? _husks[^1].At : null;

    private void HiveMoments_Add(HiveMoment what, Vector3 at, float size, float yaw)
    {
        HiveMoments.Add((what, at, size, yaw));
        HiveHeard.Add((what, at));
    }

    /// <summary>What unit i of the hive, drawn as <paramref name="model"/> at <paramref name="at"/> (metres), is at; a step back from where it stands while it gets out of its shell.</summary>
    private void HiveMotion(int i, int id, float alpha, string model, float yaw, Color team, ref Vector3 at, ref DetailedUnits.Motion mo)
    {
        (mo.Sprung, mo.Molt) = (0f, 0f);
        var u = _sim.Units;
        // A hive's brood called up by its power bursts out the same way (UnitRenderer.Arrivals.cs saw it come).
        bool called = _called.Count > 0 && _called.ContainsKey(id);
        if (!Hive || u.BurstLeft[i] <= 0 && u.Molting[i] <= 0 && u.Soft[i] <= 0 && !called) return;
        if (!_detail.Sheds(model)) return;
        long tick = _sim.Tick;
        if ((u.BurstLeft[i] > 0 || called) && u.Molting[i] <= 0)
        {
            long up = u.BurstLeft[i] > 0 ? tick - (CombatSystem.BurstSeconds * Simulation.TicksPerSecond - u.BurstLeft[i]) : _called[id];
            float since = (tick - up - 1 + alpha) / Simulation.TicksPerSecond - SprungApart * ((id * 7919 & 15) / 15f);
            if (since > 0f && since < DetailedUnits.SprungSeconds)
            {
                mo.Sprung = since;
                if (!_sprang.TryGetValue(id, out long was) || was != up)
                {
                    _sprang[id] = up;
                    if (since < 0.4f)
                    {
                        _hiveSprang++;
                        HiveMoments_Add(HiveMoment.Sprang, at, _detail.Tall(model), yaw);
                    }
                }
            }
        }
        if (u.Molting[i] > 0)
        {
            int ticks = Math.Max(1, _sim.Content.Combat.Molt.Ticks);
            float p = Math.Clamp((ticks - u.Molting[i] + alpha) / ticks, 0.0001f, 1f), seconds = ticks / (float)Simulation.TicksPerSecond;
            float room = _detail.ShedRoom(model), back = DetailedUnits.MoltBack(p);
            var ahead = new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw));
            var home = at;
            mo.Molt = p;
            at -= ahead * (room * back);
            // On its own feet back a step, and forward again out of the shell.
            if (p < DetailedUnits.MoltSet) (mo.Stride, mo.Speed) = (0.8f, -room / (DetailedUnits.MoltSet * seconds));
            else if (p > DetailedUnits.MoltFree && p < DetailedUnits.MoltOut)
                (mo.Stride, mo.Speed) = (0.8f, room / ((DetailedUnits.MoltOut - DetailedUnits.MoltFree) * seconds));
            else mo.Stride = 0f;
            mo.Fight = 0f;
            long began = tick - (ticks - u.Molting[i]);
            if (p > DetailedUnits.MoltSplit && !_husks.Exists(h => h.Wearer == id && Math.Abs(h.Began - began) < 4))
            {
                if (_husks.Count >= MostShells) _husks.RemoveAt(0);
                var stands = home - ahead * room;
                stands.Y = GroundNear(stands);
                var husk = new Husk { Wearer = id, Serial = _shellSerial++, Model = model, At = stands, Yaw = yaw, Team = team, Began = began, Ticks = ticks, Size = _detail.Tall(model) };
                _husks.Add(husk);
                _shellsShed++;
                if (p < DetailedUnits.MoltSplit + 0.03f) HiveMoments_Add(HiveMoment.Split, stands, husk.Size, yaw);
            }
            if (back > 0f) at.Y = Mathf.Lerp(at.Y, GroundNear(at), back);
        }
        // The colours of the new shell come through as it hardens.
        float soft = u.Molting[i] > 0 ? mo.Molt > DetailedUnits.MoltSplit ? 1f : 0f
            : u.Soft[i] > 0 ? Math.Clamp((u.Soft[i] - alpha) / Math.Max(1, _sim.Content.Combat.Molt.SoftTicks), 0.02f, 1f) : 0f;
        if (soft > 0f) mo.Wash = DetailShader.Fresh + Math.Clamp(MathF.Pow(soft, 0.7f), 0.01f, 0.99f);
        else if (mo.Molt > 0f) mo.Wash = 0f;
    }

    /// <summary>The empty shells left about, as they stand and as they go.</summary>
    private void DrawHusks(float alpha, bool detailed, Vector3 eye)
    {
        if (_husks.Count == 0) return;
        const float bs = ChunkMesher.BlockSize;
        double now = _sim.Tick - 1 + (double)alpha;
        for (int k = _husks.Count - 1; k >= 0; k--)
        {
            var h = _husks[k];
            float p = Math.Min(1f, (float)((now - h.Began) / h.Ticks));
            float age = (float)(now - h.Began - DetailedUnits.MoltOut * h.Ticks) / Simulation.TicksPerSecond;
            float split = (float)(now - h.Began - DetailedUnits.MoltSplit * h.Ticks) / Simulation.TicksPerSecond;
            // (Gone too if the match is played back from before it.)
            if (age > ShellStays + ShellCrumbles || split < -0.5f) { _husks.RemoveAt(k); continue; }
            if (!h.Out)
            {
                int i = _sim.Units.IndexOf(h.Wearer);
                bool dead = i < 0 || _sim.Units.Molting[i] <= 0;
                if (p >= DetailedUnits.MoltFree || dead)
                {
                    h.Out = true;
                    if (!dead && p < DetailedUnits.MoltOut) HiveMoments_Add(HiveMoment.Out, h.At, h.Size, h.Yaw);
                    if (dead) h.Began = Math.Min(h.Began, (long)now - (long)(DetailedUnits.MoltOut * h.Ticks));
                }
            }
            float crumbled = Math.Clamp((age - ShellStays) / ShellCrumbles, 0f, 1f);
            if (!detailed || !InView(h.At) || !_fog.Sees(Mathf.FloorToInt(h.At.X / bs), Mathf.FloorToInt(h.At.Z / bs))) continue;
            if (crumbled > 0f && !h.Crumbles)
            {
                h.Crumbles = true;
                HiveMoments_Add(HiveMoment.Crumbled, h.At, h.Size, h.Yaw);
            }
            var mo = new DetailedUnits.Motion
            {
                Finisher = -1, Since = 100f, Molt = h.Out && p < DetailedUnits.MoltFree ? 1f : p, Shell = Math.Max(0.001f, split), Crumbled = crumbled,
                Wash = DetailShader.Husk + 0.98f * crumbled + 0.005f,
            };
            _detail.Add(h.Model, h.At, h.At.DistanceSquaredTo(eye), h.Yaw, h.Team, in mo, _time, int.MinValue / 2 + h.Serial);
        }
        if (_sprang.Count > 400)
        {
            _sprangOver.Clear();
            foreach (var (id, up) in _sprang) if (up < _sim.Tick - 10 * Simulation.TicksPerSecond || up > _sim.Tick) _sprangOver.Add(id);
            foreach (int id in _sprangOver) _sprang.Remove(id);
        }
    }

    /// <summary>For the lab (--lab=hive): flung up out of the ground, and then out of its shell in ten seconds, the shell beside it.</summary>
    private void LabHive(float t, in Poser p, int k, ref DetailedUnits.Motion mo)
    {
        const float Up = 1.2f, Molts = 3.6f, For = 12f, All = 20f;
        float u = Mathf.PosMod(t, All);
        int round = (int)MathF.Floor(t / All);
        if (u > Up && u < Up + DetailedUnits.SprungSeconds)
        {
            mo.Sprung = u - Up;
            if (!_labSprang.Contains(k)) { _labSprang.Add(k); HiveMoments_Add(HiveMoment.Sprang, p.At, _detail.Tall(p.Model), p.Yaw); }
        }
        else _labSprang.Remove(k);
        if (u > Molts)
        {
            float q = (u - Molts) / For;
            if (q < 1f) mo.Molt = Math.Max(q, 0.0001f);
            if (q > DetailedUnits.MoltSplit) mo.Wash = DetailShader.Fresh + Math.Clamp(q < 1f ? 0.99f : 1f - (u - Molts - For) / 3f, 0.01f, 0.99f);
            var ahead = new Vector3(MathF.Sin(p.Yaw), 0f, MathF.Cos(p.Yaw)) * _detail.ShedRoom(p.Model);
            _labShove = -ahead * DetailedUnits.MoltBack(q);
            if (q < DetailedUnits.MoltSet) (mo.Stride, mo.Speed) = (0.8f, -ahead.Length() / (DetailedUnits.MoltSet * For));
            if (q > DetailedUnits.MoltSplit)
            {
                float gone = Math.Clamp((u - Molts - For * 0.95f) / 3f, 0f, 1f);
                var shell = new DetailedUnits.Motion { Finisher = -1, Since = 100f, Molt = Math.Min(1f, q), Shell = 1f, Crumbled = gone, Wash = DetailShader.Husk + 0.98f * gone + 0.005f };
                var at = p.At - ahead;
                _detail.Add(p.Model, at, 1f, p.Yaw, p.Team, in shell, _time, int.MinValue / 2 - 1 - k - 1000 * (round & 1));
            }
        }
    }

    private readonly HashSet<int> _labSprang = new();
    /// <summary>How far (metres) off its place the lab's model in hand is drawn.</summary>
    private Vector3 _labShove;
}
