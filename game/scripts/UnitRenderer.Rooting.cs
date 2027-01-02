using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

// Units that take root where they stand their ground (treants: the core's CombatSystem.TakenRoot), followed from stamping
// their feet in to pulling them up again (the look only). The pose is Detail/DetailedUnits.Rooting.cs's, the roots
// CombatRenderer.Rooting.cs's.
public partial class UnitRenderer
{
    /// <summary>--rooting=off: a treant that has taken root only stands there, as it used to.</summary>
    public static bool Rooting { get; set; } = true;

    /// <summary>How long (seconds) one takes to put its roots down and to tear them up again, how long it stands with nobody to fight before it settles, and takes over that.</summary>
    private const float RootsIn = 1.5f, RootsOut = 0.3f, SettlesAfter = 1.6f, SettlesIn = 2.4f;

    private sealed class Rooter
    {
        public float Rooted, Settled, Calm;
        public bool Down;
        public long Frame;
    }

    private readonly Dictionary<int, Rooter> _rooters = new();
    private readonly List<int> _rootersOver = new();
    private readonly List<(int Id, Vector3 At, float Yaw, float Ground, float Tall, float Rooted, float Settled, bool Hurt)> _planted = new();
    private readonly List<(DetailedUnits.Tie Body, float Ground, float Rooted, float Settled, bool Hurt)> _plantedNow = new();
    private int _tookRoot, _tornUp, _settledMost;

    /// <summary>Those that began to take root or tore their roots up since <c>Sounds.TakingRoot</c> last asked.</summary>
    public readonly List<(Vector3 At, bool Up)> RootsHeard = new();

    /// <summary>For scripted tests: units drawn putting their roots down and tearing them up so far, those rooted now, and the most stood like trees at once.</summary>
    public string DescribeRooting() => $"took_root={_tookRoot} roots_torn={_tornUp} rooted_now={_planted.Count} like_trees={_settledMost}";

    /// <summary>For scripted input: the unit that took root last (its id), 0 for none.</summary>
    public int RootLast { get; private set; }

    /// <summary>
    /// Those that have taken root, or are about it: where the body of each is as it was drawn close up (or as near as can
    /// be told), how high (metres) the ground under it is, and whether it is hurt and mending.
    /// </summary>
    public IReadOnlyList<(DetailedUnits.Tie Body, float Ground, float Rooted, float Settled, bool Hurt)> PlantedNow()
    {
        _plantedNow.Clear();
        foreach (var (id, at, yaw, ground, tall, rooted, settled, hurt) in _planted)
        {
            int k = _detail.TakenRoot.FindIndex(t => t.Id == id);
            _plantedNow.Add((k >= 0 ? _detail.TakenRoot[k] : StandIn(id, default, at, yaw, tall, false), ground, rooted, settled, hurt));
        }
        return _plantedNow;
    }

    private void FindRooters()
    {
        _planted.Clear();
        if (_rooters.Count == 0) return;
        _rootersOver.Clear();
        foreach (var (id, r) in _rooters) if (_sim.Units.IndexOf(id) < 0 || r.Frame < _frame - 120) _rootersOver.Add(id);
        foreach (int id in _rootersOver) _rooters.Remove(id);
    }

    /// <summary>Steps unit <paramref name="i"/>, one of those that take root, through it: <paramref name="held"/> while something else has hold of it, or it does not stand on the ground.</summary>
    private void RootMotion(int i, int id, UnitDef def, string model, Vector3 at, float yaw, float pace, float delta, bool held, bool drawnBefore, ref DetailedUnits.Motion mo)
    {
        (mo.Rooted, mo.Settled) = (0f, 0f);
        if (!Rooting || def.Rooted <= 0) return;
        bool stands = !held && pace < 0.05f && _sim.Combat.TakenRoot(i);
        if (!_rooters.TryGetValue(id, out var r))
        {
            if (!stands) return;
            // One that has been watched all along takes root now, for the first time.
            _rooters[id] = r = new Rooter { Frame = drawnBefore ? _frame - 1 : _frame - 1000 };
        }
        bool seen = r.Frame >= _frame - 3;
        r.Frame = _frame;
        // One that comes into view stood there already.
        if (!seen) (r.Rooted, r.Settled, r.Calm, r.Down) = stands ? (1f, mo.Fight > 0f ? 0f : 1f, SettlesAfter, true) : (0f, 0f, 0f, false);
        if (stands && !r.Down)
        {
            r.Down = true;
            _tookRoot++;
            RootLast = id;
            RootsHeard.Add((at, false));
        }
        else if (!stands && r.Down)
        {
            r.Down = false;
            if (r.Rooted > 0.5f)
            {
                _tornUp++;
                RootsHeard.Add((at, true));
            }
        }
        r.Rooted = Mathf.MoveToward(r.Rooted, stands ? 1f : 0f, delta / (stands ? RootsIn : RootsOut));
        r.Calm = stands && mo.Fight <= 0f && mo.Flinch <= 0f ? r.Calm + delta : 0f;
        r.Settled = Mathf.MoveToward(r.Settled, r.Calm > SettlesAfter ? 1f : 0f, delta / (r.Calm > 0f ? SettlesIn : 0.35f));
        if (r.Rooted <= 0f) return;
        (mo.Rooted, mo.Settled) = (r.Rooted, Mathf.SmoothStep(0f, 1f, r.Settled));
        _planted.Add((id, at, yaw, GroundNear(at), _detail.Tall(model), r.Rooted, mo.Settled, _sim.Units.Hp[i] < _sim.MaxHpOf(i)));
        if (r.Settled >= 1f)
        {
            int trees = 0;
            foreach (var other in _rooters.Values) if (other.Settled >= 1f && other.Frame >= _frame - 1) trees++;
            _settledMost = Math.Max(_settledMost, trees);
        }
    }

    /// <summary>For the lab (--lab=root): walks up, takes root, settles, is hit at and fights, and walks off.</summary>
    private void LabRoot(float t, in Poser p, int k, ref DetailedUnits.Motion mo)
    {
        const float All = 15f;
        float u = Mathf.PosMod(t, All);
        mo.Stride = 1f - Mathf.SmoothStep(1f, 1.3f, u) + Mathf.SmoothStep(14f, 14.2f, u);
        mo.Speed = LabSpeed * mo.Stride;
        mo.Rooted = Math.Clamp((u - 1.6f) / RootsIn, 0f, 1f) * (1f - Math.Clamp((u - 13.8f) / RootsOut, 0f, 1f));
        mo.Settled = Mathf.SmoothStep(4f, 6.4f, u) * (1f - Mathf.SmoothStep(10f, 10.35f, u));
        mo.Fight = Mathf.SmoothStep(10f, 10.3f, u) * (1f - Mathf.SmoothStep(13.3f, 13.6f, u));
        if (!Rooting) (mo.Rooted, mo.Settled) = (0f, 0f);
        if (mo.Rooted > 0f) _planted.Add((-1000 - k, p.At, p.Yaw, p.At.Y, _detail.Tall(p.Model), mo.Rooted, mo.Settled, true));
    }
}
