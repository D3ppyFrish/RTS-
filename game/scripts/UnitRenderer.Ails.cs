using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;
using Rts.Sim.Content;
using Rts.Sim.Units;

namespace Rts.Game;

// What ails a unit, for its body to show (Detail/DetailedUnits.Ails.cs): knocked off balance by a hammer, a quake or the
// blow that sets up a combo (UnitStore.Staggered, Reeling), winded after a forced march (Winded), sick with poison or the
// plague (Poisoned, Plagued), cold-blooded in the cold (CombatSystem.Chilled) and blinded by a pall of darkness
// (CombatSystem.Blinded). The rules say who is; when it began, which way it was knocked and how it comes and goes is the
// look's own. The breath, the coughs and the dust are CombatRenderer.Ails.cs's.
public partial class UnitRenderer
{
    /// <summary>Set by <c>--ails=off</c>: those off balance only sway about, and the rest show nothing.</summary>
    public static bool Ails { get; set; } = true;

    /// <summary>What of one that ails is to be drawn or heard: thrown off balance, a breath let out, a cough, a shiver's breath in the cold.</summary>
    public enum AilMoment { Reeled, Breath, Cough, Cold }

    private struct Ailing
    {
        public int Frame;
        public long Tick;
        /// <summary>Seconds since it was knocked off balance (0 for not), and which way, in its own frame.</summary>
        public float Reel, WayX, WayZ;
        /// <summary>How winded, sick, cold and blinded it is shown (0..1), and what the rules had to say of it when last asked.</summary>
        public float Winded, Sick, Cold, Blind;
        public bool IsCold, IsBlind;
    }

    private Ailing[] _ailById = new Ailing[256];
    private int _reeled, _breaths, _coughs, _reelingNow, _windedNow, _sickNow, _coldNow, _blindNow;

    /// <summary>This frame's moments: what, whose (its id), where its feet are, which way it faces or was knocked, and how big it is.</summary>
    public readonly List<(AilMoment What, int Id, Vector3 At, Vector3 Way, float Size)> AilMoments = new();
    /// <summary>The same for the ear, until Sounds.cs has taken them.</summary>
    public readonly List<(AilMoment What, Vector3 At, float Size)> AilsHeard = new();

    /// <summary>For scripted tests: units knocked off balance, breaths let out by the winded and coughs of the sick drawn so far, and how many are at each now.</summary>
    public string DescribeAils() =>
        $"reeled={_reeled} winded_breaths={_breaths} coughs={_coughs} reeling_now={_reelingNow} winded_now={_windedNow} sick_now={_sickNow} shivering_now={_coldNow} groping_now={_blindNow}";

    /// <summary>One of <see cref="DescribeAils"/>'s counts by a short name, for a script to wait on.</summary>
    public int AilSeen(string what) => what switch
    {
        "breath" => _breaths, "cough" => _coughs, "reeling" => _reelingNow, "winded" => _windedNow, "sick" => _sickNow, "cold" => _coldNow, "blind" => _blindNow, _ => _reeled,
    };

    /// <summary>Before the units are drawn: nothing seen of any yet this frame.</summary>
    private void FindAils()
    {
        AilMoments.Clear();
        (_reelingNow, _windedNow, _sickNow, _coldNow, _blindNow) = (0, 0, 0, 0, 0);
    }

    /// <summary>What ails unit <paramref name="i"/>, standing at <paramref name="at"/> (metres) and facing <paramref name="yaw"/>, moved on by <paramref name="delta"/> seconds.</summary>
    private void AilMotion(int i, int id, UnitDef def, string model, Vector3 at, float yaw, float delta, float alpha, bool busy, ref DetailedUnits.Motion mo)
    {
        mo.Ail = default;
        if (!Ails || !_detail.Ails(model)) return;
        if (id >= _ailById.Length) Array.Resize(ref _ailById, Math.Max(id + 1, _ailById.Length * 2));
        ref var a = ref _ailById[id];
        var u = _sim.Units;
        bool first = a.Frame < _frame - 2 || _sim.Tick < a.Tick;
        if (first) a = default;
        if (first || _sim.Tick != a.Tick) (a.IsCold, a.IsBlind) = (_sim.Combat.Chilled(i), _sim.Combat.Blinded(i));
        (a.Frame, a.Tick) = (_frame, _sim.Tick);
        // (Whoever is on the ground, asleep, on a ladder or held fast in ice has no feet to sway on; a boss is never put out of its stride so.)
        int off = busy || def.Boss != null ? 0 : Math.Max(u.Staggered[i], u.Reeling[i]);
        float size = _detail.HeightOf(model) / 0.97f;
        if (off <= 0) a.Reel = 0f;
        else
        {
            if (a.Reel <= 0f)
            {
                // The way the blow that did it goes, or straight back.
                var way = new Vector2(mo.FlinchX, mo.FlinchZ);
                way = mo.Flinch > 0f && way.LengthSquared() > 0.01f ? way.Normalized() : new Vector2(0f, -1f);
                (a.WayX, a.WayZ) = (way.X, way.Y);
                if (!first)
                {
                    _reeled++;
                    var back = new Vector3(way.X * Mathf.Cos(yaw) + way.Y * Mathf.Sin(yaw), 0f, -way.X * Mathf.Sin(yaw) + way.Y * Mathf.Cos(yaw));
                    AilMoments.Add((AilMoment.Reeled, id, at, back, size));
                    if (AilsHeard.Count < 32) AilsHeard.Add((AilMoment.Reeled, at, size));
                }
            }
            a.Reel += delta;
        }
        bool lively = def.Bleeds && !busy;
        a.Winded = Mathf.MoveToward(a.Winded, lively && u.Winded[i] > 0 ? Math.Min(1f, u.Winded[i] / 30f) : 0f, first ? 1f : delta * 1.6f);
        a.Sick = Mathf.MoveToward(a.Sick, lively && (u.Poisoned[i] > 0 || u.Plagued[i] > 0) ? 1f : 0f, first ? 1f : delta * 1.4f);
        a.Cold = Mathf.MoveToward(a.Cold, lively && a.IsCold ? 1f : 0f, first ? 1f : delta * 0.8f);
        a.Blind = Mathf.MoveToward(a.Blind, !busy && a.IsBlind ? 1f : 0f, first ? 1f : delta * 2.5f);
        float left = off > 0 ? Math.Max(0.001f, (off - alpha) / Simulation.TicksPerSecond) : 0f;
        mo.Ail = new DetailedUnits.Ail(a.Reel, left, a.WayX, a.WayZ, Mathf.SmoothStep(0f, 1f, a.Winded), Mathf.SmoothStep(0f, 1f, a.Sick), Mathf.SmoothStep(0f, 1f, a.Cold), Mathf.SmoothStep(0f, 1f, a.Blind));
        if (!mo.Ail.Any) return;
        if (a.Reel > 0f) _reelingNow++;
        if (a.Winded > 0.5f) _windedNow++;
        if (a.Sick > 0.5f) _sickNow++;
        if (a.Cold > 0.5f) _coldNow++;
        if (a.Blind > 0.5f) _blindNow++;
        var ahead = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
        if (a.Winded > 0.5f && DetailedUnits.BreathesOut(_time - delta, _time, id)) { _breaths++; AilMoments.Add((AilMoment.Breath, id, at, ahead, size)); }
        else if (a.Cold > 0.5f && DetailedUnits.BreathesOut(0.5f * (_time - delta), 0.5f * _time, id)) AilMoments.Add((AilMoment.Cold, id, at, ahead, size));
        if (a.Sick > 0.5f && DetailedUnits.Coughing(_time - delta, id).Hack < 0.5f && DetailedUnits.Coughing(_time, id).Hack >= 0.5f)
        {
            _coughs++;
            AilMoments.Add((AilMoment.Cough, id, at, ahead, size));
            if (AilsHeard.Count < 32) AilsHeard.Add((AilMoment.Cough, at, size));
        }
    }

    /// <summary>A model in the lab put through it (<c>--lab=ail:MODELS</c>): the first in the row off balance, the next winded, sick, cold and blinded.</summary>
    private void LabAil(float t, int k, ref DetailedUnits.Motion mo)
    {
        const float Loop = 8f, Off = 1.5f;
        float u = Mathf.PosMod(t, Loop) - 0.8f;
        int kind = k % 5;
        // It stands for the first half and goes for the second.
        mo.Stride = kind == 0 ? 0f : Mathf.SmoothStep(4f, 4.4f, u);
        mo.Speed = LabSpeed * mo.Stride * (kind == 1 ? 0.7f : kind == 4 ? 0.5f : 0.8f);
        if (!Ails) return;
        float on = Math.Clamp(u / 0.6f, 0f, 1f);
        if (kind == 0)
        {
            float v = Mathf.PosMod(u, 0.5f * Loop);
            if (u > 0f && v < Off) mo.Ail = new DetailedUnits.Ail(Math.Max(0.001f, v), Off - v, u < 0.5f * Loop ? 0f : 0.8f, u < 0.5f * Loop ? -1f : -0.6f, 0f, 0f, 0f, 0f);
            return;
        }
        mo.Ail = new DetailedUnits.Ail(0f, 0f, 0f, 0f, kind == 1 ? on : 0f, kind == 2 ? on : 0f, kind == 3 ? on : 0f, kind == 4 ? on : 0f);
    }
}
