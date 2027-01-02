using System;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;

namespace Rts.Game;

// Armies lying in ambush (the core's ArmySystem.Ambush.cs and ArmySystem.Waylay.cs), looks only. A soldier hidden in cover
// crouches there, down on one knee, weapon held low, head up and watching, breathing slowly; now and then it peeks round.
// When the ambush is sprung (found or not) every one of them leaps out at once: coiled down, then up and forward off its
// back foot, weapon flung high over its head with a shout, landing into a run, leaves and dirt thrown up where it lay. Each
// goes a beat after the last, so the line bursts out ragged rather than on one frame. Its poses are
// Detail/DetailedUnits.Ambush.cs's and the burst CombatRenderer.Ambush.cs's.
public partial class UnitRenderer
{
    /// <summary>--ambush-looks=off: soldiers lying in wait only sink a little, as they used to.</summary>
    public static bool AmbushLooks { get; set; } = true;

    /// <summary>The longest (seconds) one waits after the ambush is sprung before it leaps: a ragged burst, not a drill.</summary>
    private const float MostLeapLag = 0.35f;

    /// <summary>How high (blocks) a leap out of cover goes, at its top.</summary>
    private const float SpringHeight = 0.55f;

    private float[] _crouchById = new float[1024];
    private int _leapsSeen, _crouchedNow, _crouchedMost;

    /// <summary>Where soldiers leapt out of cover this frame (metres), which way, and how big (a man 1), for the burst of leaves.</summary>
    public readonly System.Collections.Generic.List<(Vector3 At, Vector3 Way, float Size)> AmbushBursts = new();
    // By unit id: the spring it is leaping out for (its tick), and whether its burst of leaves is thrown yet.
    private readonly System.Collections.Generic.Dictionary<int, (long Tick, bool Burst)> _leapt = new();
    private readonly System.Collections.Generic.List<int> _leaptOver = new();

    /// <summary>For scripted tests: soldiers seen to leap out of an ambush so far, and the most drawn crouched in cover at once.</summary>
    public string DescribeAmbush() => $"ambush_leaps={_leapsSeen} ambush_crouched={_crouchedMost}";

    /// <summary>Once a frame, before the units are drawn.</summary>
    private void FindAmbushes()
    {
        AmbushBursts.Clear();
        _crouchedMost = Math.Max(_crouchedMost, _crouchedNow);
        _crouchedNow = 0;
        if (_leapt.Count == 0) return;
        _leaptOver.Clear();
        foreach (var (id, l) in _leapt) if (_sim.Tick - l.Tick > 4 * Simulation.TicksPerSecond || _sim.Tick < l.Tick) _leaptOver.Add(id);
        foreach (int id in _leaptOver) _leapt.Remove(id);
    }

    /// <summary>
    /// Unit i (id <paramref name="id"/>), drawn at (x, y, z) blocks turned <paramref name="yaw"/>: how far it is crouched in cover
    /// (0..1) and how far into its leap out (seconds, 0 for none), lifting it through the leap.
    /// </summary>
    private DetailedUnits.AmbushMotion Ambushed(int i, int id, float delta, float alpha, float x, ref float y, float z, float yaw)
    {
        if (!AmbushLooks) return default;
        if (id >= _crouchById.Length) Array.Resize(ref _crouchById, Math.Max(id + 1, _crouchById.Length * 2));
        bool hidden = _sim.Armies.Hidden(i);
        long sprang = _sim.Armies.SprangAt(i);
        float leap = 0f;
        bool holding = false;
        // Crouched in cover as the ambush is sprung: it leaps out, a beat after the last one.
        if (sprang >= 0 && (!_leapt.TryGetValue(id, out var l0) || l0.Tick != sprang) && _crouchById[id] > 0.3f) _leapt[id] = (sprang, false);
        if (sprang >= 0 && _leapt.TryGetValue(id, out var l) && l.Tick == sprang)
        {
            float lag = MostLeapLag * DetailedUnits.Lot(id, 57);
            float since = (_sim.Tick - 1 - sprang + alpha) / Simulation.TicksPerSecond - lag;
            holding = since < 0f;
            if (since >= 0f && since < DetailedUnits.SpringSeconds)
            {
                leap = Math.Max(1e-3f, since);
                if (!l.Burst)
                {
                    _leapt[id] = (sprang, true);
                    _leapsSeen++;
                    AmbushBursts.Add((new Vector3(x, y, z) * ChunkMesher.BlockSize, new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw)), 1f));
                }
                // Up and forward off its back foot, and down again into a run.
                float up = Mathf.Clamp((leap - DetailedUnits.SpringCoil) / (DetailedUnits.SpringSeconds - DetailedUnits.SpringCoil - 0.12f), 0f, 1f);
                y += SpringHeight * Mathf.Sin(up * Mathf.Pi);
            }
        }
        float want = hidden || holding ? 1f : 0f;
        // Down into cover slowly; out of it in a flash.
        _crouchById[id] = leap > 0f ? Math.Max(0f, _crouchById[id] - delta * 6f) : Mathf.MoveToward(_crouchById[id], want, delta * (want > 0f ? 1.6f : 5f));
        if (_crouchById[id] > 0.5f) _crouchedNow++;
        return new DetailedUnits.AmbushMotion(_crouchById[id], leap);
    }
}
