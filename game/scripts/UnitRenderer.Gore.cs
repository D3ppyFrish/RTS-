using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;
using Rts.Sim.Content;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// Blood on the living and the dead, and how the wounded carry themselves, as they are seen (drawn by
/// <c>Detail/DetailedUnits.Gore.cs</c>). The rules keep how badly each part of a body is wounded and which wounds bleed;
/// from that a part soaks through as it is wounded and is clean again some time after it has healed, sooner in water. A
/// blow in close that draws blood reddens what it was struck with and spatters whoever struck it, until it wears off.
/// Look only: nothing here is known to the rules.
/// </summary>
public partial class UnitRenderer
{
    /// <summary>Seconds for a weapon to come clean again, and for blood to go from a body once its wounds have closed.</summary>
    private const float BladeSeconds = 40f, SkinSeconds = 24f;

    // By unit id: the blood on it, how it is hurt (leg, body, arm, all of it), the tick of the last blow that reddened its
    // weapon, and how much blood blows since it was last drawn have put on it (its weapon, itself).
    private DetailedUnits.Gore[] _goreById = new DetailedUnits.Gore[256];
    private Vector4[] _hurtById = new Vector4[256];
    private long[] _redTickById = new long[256];

    private void GoreRoom(int id)
    {
        if (id < _goreById.Length) return;
        int size = Math.Max(id + 1, _goreById.Length * 2);
        Array.Resize(ref _goreById, size);
        Array.Resize(ref _hurtById, size);
        Array.Resize(ref _redTickById, size);
    }

    /// <summary>A blow in close has got through: if its target bleeds, whoever struck it comes away with blood on its weapon and a little on itself.</summary>
    private void Redden(in Shot shot)
    {
        if (!DetailedUnits.Wounds || shot.Attacker <= 0 || shot.Ranged || shot.Splash) return;
        GoreRoom(Math.Max(shot.Attacker, shot.Target));
        if (shot.Tick <= _redTickById[shot.Attacker]) return;
        int target = _sim.Units.IndexOf(shot.Target);
        bool killed = target < 0;
        int def = killed ? DefOfDead(shot.Target) : _sim.Units.Def[target];
        if (def < 0 || !_sim.Content.Units[def].Bleeds) return;
        _redTickById[shot.Attacker] = shot.Tick;
        ref var gore = ref _goreById[shot.Attacker];
        gore.Blade = Math.Min(1f, gore.Blade + (killed ? 0.55f : 0.34f));
        gore.Spatter = Math.Min(1f, gore.Spatter + (killed ? 0.34f : 0.12f));
    }

    private int DefOfDead(int id)
    {
        foreach (var d in _sim.Combat.Deaths) if (d.Id == id) return d.Def;
        return -1;
    }

    /// <summary>The blood on unit <paramref name="i"/> and how it is hurt, moved on by <paramref name="delta"/> seconds (or as they are at once, if it has only now come into view).</summary>
    private void GoreMotion(int i, int id, UnitDef def, float delta, bool atOnce, ref DetailedUnits.Motion mo)
    {
        if (!DetailedUnits.Wounds) return;
        GoreRoom(id);
        ref var gore = ref _goreById[id];
        float washed = mo.Wade > 0f || mo.Swim > 0f ? 6f : 1f;
        gore.Blade = Math.Max(0f, gore.Blade - delta * washed / BladeSeconds);
        gore.Spatter = Math.Max(0f, gore.Spatter - delta * washed / SkinSeconds * 0.6f);
        if (def.Bleeds)
        {
            var u = _sim.Units;
            int max = Math.Max(1, _sim.MaxHpOf(i));
            gore.Open = u.Bleeding[i];
            Soak(ref gore.Head, BodyPart.Head);
            Soak(ref gore.Torso, BodyPart.Torso);
            Soak(ref gore.Arms, BodyPart.Arms);
            Soak(ref gore.Legs, BodyPart.Legs);
            // How it carries that: a leg, its body, an arm, and how near its end it is.
            var hurt = new Vector4(Pain(BodyPart.Legs), Pain(BodyPart.Torso), Pain(BodyPart.Arms), Mathf.SmoothStep(0.5f, 0.12f, u.Hp[i] / (float)max));
            ref var now = ref _hurtById[id];
            now = atOnce ? hurt : now.Lerp(hurt, 1f - MathF.Exp(-delta * 3f));
            (mo.Lame, mo.Gut, mo.Maimed, mo.Weak) = (now.X, now.Y, now.Z, now.W);

            void Soak(ref float blood, BodyPart part)
            {
                float goal = Math.Min(1f, u.Wound(i, part) * 2.6f / max);
                if (u.IsBleeding(i, part)) goal = Math.Max(0.42f, goal);
                if (atOnce) blood = Math.Max(blood, goal);
                else if (blood < goal) blood = Mathf.MoveToward(blood, goal, delta * 1.6f);
                else blood = Mathf.MoveToward(blood, goal, delta * washed / SkinSeconds);
            }
            float Pain(BodyPart part) => Mathf.SmoothStep(0.10f, 0.42f, u.Wound(i, part) / (float)max);
        }
        mo.Gore = gore;
    }

    /// <summary>The blood on a body: what it had, and more where it was struck down, spreading from the blow.</summary>
    private void GoreOfDead(Corpse c, float t, ref DetailedUnits.Motion mo)
    {
        if (!DetailedUnits.Wounds) return;
        var d = c.Death;
        if (d.Id < _goreById.Length) mo.Gore = _goreById[d.Id];
        mo.Gore.Open = 0;
        if (!_sim.Content.Units[d.Def].Bleeds || t < 0f) return;
        float soak = 1f - MathF.Exp(-t * 2.2f);
        mo.Gore.Raise(d.Part ?? BodyPart.Torso, Mathf.Lerp(0.45f, 0.95f, soak));
        if (c.HeadOff || d.Bled) mo.Gore.Raise(BodyPart.Torso, 0.9f * soak);
    }

    /// <summary>Where a wound of unit <paramref name="id"/> is on its body as it is drawn; false for one not drawn close up.</summary>
    public bool TryWound(int id, BodyPart part, out Vector3 at) => _detail.TryWound(id, part, out at);

    /// <summary>The necks of those whose heads were struck off, drawn this frame: whose, where, which way it points, and how long ago (seconds).</summary>
    public List<(int Id, Vector3 At, Vector3 Way, float Since)> Stumps => _detail.Stumps;

    /// <summary>Whether unit <paramref name="id"/> stands in water: what drips from it leaves no spot.</summary>
    public bool WadesDeep(int id)
    {
        foreach (var wet in InWater) if (wet.Id == id && wet.Depth > 0f) return true;
        return false;
    }

    /// <summary>For scripted tests: see <see cref="DetailedUnits.DescribeGore"/>.</summary>
    public string DescribeGore() => _detail.DescribeGore();
    /// <inheritdoc cref="DetailedUnits.WoundsSeen"/>
    public int WoundsSeen(string what) => _detail.WoundsSeen(what);
}
