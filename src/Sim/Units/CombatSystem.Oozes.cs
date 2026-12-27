using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>What happened to an ooze, for the game to draw (see <see cref="CombatSystem.OozeMoments"/>).</summary>
public enum OozeMoment : byte
{
    /// <summary>It was killed by a blade, a shot or a blow and split into smaller oozes (<see cref="OozeMomentInfo.Pieces"/>).</summary>
    Split,
    /// <summary>Fire or magic burnt it away whole.</summary>
    Burnt,
    /// <summary>It swallowed a unit (<see cref="OozeMomentInfo.Other"/>).</summary>
    Swallowed,
    /// <summary>A unit it had swallowed (<see cref="OozeMomentInfo.Other"/>) fell out of it alive as it died.</summary>
    Freed,
    /// <summary>It digested a unit it had swallowed (<see cref="OozeMomentInfo.Other"/>).</summary>
    Digested,
}

/// <summary>
/// One moment of an ooze's for drawing: when, what, the ooze's id and where it was, the other unit's id (swallowed, freed
/// or digested; 0 for none) and, for a split, the ids of the pieces. Not part of the game state.
/// </summary>
public readonly record struct OozeMomentInfo(long Tick, OozeMoment Kind, int Ooze, Fix64 X, int Y, Fix64 Z, int Other, int[] Pieces);

/// <summary>
/// Oozes (<see cref="UnitDef.Ooze"/>, the great oozes of the swamp pools and what they split into; their pools and raids are
/// in <c>MonsterSystem.Oozes.cs</c>). See "Oozes split and swallow" under Monsters in docs/rules.md.
/// <list type="bullet">
/// <item><b>Splitting</b>: an ooze killed by anything but fire or magic (<see cref="Sears"/>) splits: where it died,
/// <see cref="OozeDef.Pieces"/> of <see cref="OozeDef.Splits"/> well up at full health, on its side and in its lair's pack
/// and raid. So blades only make more of them, smaller each time, and the last are too small to split.</item>
/// <item><b>Burning</b>: fire and magic (a unit that <see cref="UnitDef.Ignites"/>, throws <see cref="UnitDef.Lightning"/>,
/// or is a caster) hurt an ooze <see cref="OozeDef.Burns"/> percent, and an ooze they kill boils away whole.</item>
/// <item><b>Swallowing</b>: an ooze with room (<see cref="OozeDef.Engulf"/>) that strikes a unit whose most hit points are
/// no more than that (no hero, machine, ship, flyer, boss or ooze) swallows it, one at a time
/// (<see cref="UnitStore.Engulfed"/>): sealed inside, it is carried along, does nothing, and nobody can strike it. It is
/// digested, <see cref="OozeDef.Digest"/> percent of its most hit points a second, by the ooze; digested, it is gone and the
/// ooze heals <see cref="OozeDef.Feed"/>. Kill the ooze (or split it) and the swallowed falls out alive where it was.</item>
/// <item><b>Eating through walls</b>: an ooze's blow on a building does <see cref="OozeDef.Corrode"/> percent of what a
/// monster's blow does, and thick walls, gates and towers slow it no more than anything else.</item>
/// </list>
/// Battle sense weighs oozes (<see cref="OozeWeight"/>): shots, fire and magic go for them first, blades leave them to
/// those when there is anything else to fight, and everyone goes for an ooze that holds one of theirs.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Weight (percent of the squared distance) of an ooze for a unit whose blow burns it, or a shooter.</summary>
    public const int OozeWeight = 50;
    /// <summary>Weight of an ooze that splits for a unit fighting hand to hand whose blow does not burn it: it only makes more.</summary>
    public const int BladeOozeWeight = 250;
    /// <summary>Weight of an ooze that holds one of the unit's side: get them out.</summary>
    public const int RescueWeight = 20;
    /// <summary>Ticks an ooze moment is kept in <see cref="OozeMoments"/> for the game to draw.</summary>
    public const int OozeMomentTicks = 3 * Tps;

    /// <summary>Oozes that split since the match began.</summary>
    public int OozesSplit { get; private set; }
    /// <summary>Oozes burnt away whole by fire or magic since the match began.</summary>
    public int OozesBurnt { get; private set; }
    /// <summary>Units swallowed by oozes since the match began.</summary>
    public int UnitsSwallowed { get; private set; }
    /// <summary>Swallowed units that fell out alive since the match began.</summary>
    public int SwallowedFreed { get; private set; }
    /// <summary>Swallowed units digested since the match began.</summary>
    public int SwallowedDigested { get; private set; }

    // The ids of the units swallowed now, ascending.
    private readonly List<int> _swallowed = new();
    // The oozes that split this tick: where, into what, how many, the ooze's id and side.
    private readonly List<(Fix64 X, int Y, Fix64 Z, UnitDef Into, int Pieces, int Ooze, int Owner)> _splitting = new();
    private readonly List<OozeMomentInfo> _oozeMoments = new();

    /// <summary>The ooze moments of the last <see cref="OozeMomentTicks"/> ticks, oldest first, for drawing.</summary>
    public IReadOnlyList<OozeMomentInfo> OozeMoments => _oozeMoments;

    /// <summary>The ids of the units swallowed by oozes now, ascending.</summary>
    public IReadOnlyList<int> Swallowed => _swallowed;

    /// <summary>True if a blow of a unit of this type burns an ooze: fire, lightning, or a caster's magic.</summary>
    public static bool Sears(UnitDef def) => def.Ignites || def.Lightning || def.Role == UnitRole.Caster;

    /// <summary>True if unit i is an ooze that splits when a blade, a shot or a blow kills it.</summary>
    public bool Splits(int i) => (uint)i < (uint)U.Count && Def(i).Ooze?.Splits != null;

    /// <summary>The index of the unit ooze i holds swallowed, or -1.</summary>
    public int Engulfing(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || _swallowed.Count == 0) return -1;
        int id = u.Id[i];
        foreach (int s in _swallowed)
            if (u.IndexOf(s) is var t && t >= 0 && u.Engulfed[t] == id) return t;
        return -1;
    }

    /// <summary>True if unit i is an ooze holding one of player <paramref name="player"/>'s units (or an ally's) swallowed.</summary>
    public bool HoldsOneOf(int i, int player)
    {
        int t = Engulfing(i);
        return t >= 0 && (U.Owner[t] == player || _sim.Allies.Allied(player, U.Owner[t]));
    }

    /// <summary>
    /// Battle sense's weight (percent) for unit i of type <paramref name="def"/> on ooze j (see the class notes); 100 for
    /// anyone else.
    /// </summary>
    private int OozePercent(int i, UnitDef def, int j, UnitDef target)
    {
        if (target.Ooze == null) return 100;
        int w = 100;
        if (_swallowed.Count > 0 && HoldsOneOf(j, U.Owner[i])) w = w * RescueWeight / 100;
        if (def.IsRanged || Sears(def)) w = w * OozeWeight / 100;
        else if (target.Ooze.Splits != null) w = w * BladeOozeWeight / 100;
        return w;
    }

    /// <summary>
    /// Ooze i has struck unit t: if it has room and t is small enough (see the class notes), it swallows t. True if it did.
    /// </summary>
    private bool Engulf(int i, OozeDef ooze, int t)
    {
        var u = U;
        if (ooze.Engulf <= 0 || t < 0 || u.Engulfed[i] != 0 || u.Engulfed[t] != 0 || u.Aboard[t] != 0 || u.Delving[t]) return false;
        if (_pending[t] >= u.Hp[t] || u.Subdued[t] || u.Illusion[t] > 0) return false;
        var def = Def(t);
        if (def.Hero || def.Machine || def.IsBoat || def.Flies || def.Boss != null || def.Colossus != null || def.Ooze != null) return false;
        if (_sim.MaxHpOf(t) > ooze.Engulf || Engulfing(i) >= 0) return false;
        int id = u.Id[t];
        u.Engulfed[t] = u.Id[i];
        int k = _swallowed.BinarySearch(id);
        if (k < 0) _swallowed.Insert(~k, id);
        Seal(t);
        UnitsSwallowed++;
        _oozeMoments.Add(new OozeMomentInfo(_sim.Tick, OozeMoment.Swallowed, u.Id[i], u.X[i], u.Y[i], u.Z[i], id, Array.Empty<int>()));
        _sim.Events.Swallowed(u.Owner[t], u.X[t].FloorToInt(), u.Y[t], u.Z[t].FloorToInt(), id, u.Def[t], u.Def[i]);
        return true;
    }

    /// <summary>Swallowed unit t can do nothing: no order, job, fight or formation.</summary>
    private void Seal(int t)
    {
        var u = U;
        u.ClearJob(t);
        u.ClearCombat(t);
        u.ClearFormation(t);
        u.Order[t] = UnitOrder.Idle;
        u.Target[t] = u.TargetBuilding[t] = 0;
    }

    /// <summary>
    /// Once a tick, before the hits land: each swallowed unit is digested once a second by the ooze that holds it, and one
    /// whose ooze is gone falls out.
    /// </summary>
    private void StepOozes()
    {
        var u = U;
        long tick = _sim.Tick;
        int old = 0;
        while (old < _oozeMoments.Count && _oozeMoments[old].Tick <= tick - OozeMomentTicks) old++;
        _oozeMoments.RemoveRange(0, old);
        if (_swallowed.Count == 0) return;
        for (int k = 0; k < _swallowed.Count; k++)
        {
            int t = u.IndexOf(_swallowed[k]);
            if (t < 0 || u.Engulfed[t] == 0)
            {
                _swallowed.RemoveAt(k--);
                continue;
            }
            int o = u.IndexOf(u.Engulfed[t]);
            if (o < 0 || Def(o).Ooze is not { } ooze)
            {
                LetOut(t, -1);
                k--;
                continue;
            }
            if ((tick + u.Id[t]) % Tps != 0) continue;
            _pending[t] += Math.Max(1, _sim.MaxHpOf(t) * ooze.Digest / 100);
            _hitBy[t] = u.Id[o];
        }
    }

    /// <summary>Swallowed unit t falls out where it is (its ooze, index <paramref name="ooze"/> or -1, died or is gone).</summary>
    private void LetOut(int t, int ooze)
    {
        var u = U;
        u.Engulfed[t] = 0;
        _swallowed.Remove(u.Id[t]);
        Seal(t);
        SwallowedFreed++;
        if (ooze >= 0)
            _oozeMoments.Add(new OozeMomentInfo(_sim.Tick, OozeMoment.Freed, u.Id[ooze], u.X[ooze], u.Y[ooze], u.Z[ooze], u.Id[t], Array.Empty<int>()));
        _sim.Events.SwallowedFreed(u.Owner[t], u.X[t].FloorToInt(), u.Y[t], u.Z[t].FloorToInt(), u.Id[t], u.Def[t]);
    }

    /// <summary>
    /// Unit d died at the hands of unit <paramref name="killer"/> (an index, or -1), before the dead are removed: one
    /// digested feeds its ooze; an ooze lets out whoever it held and splits, unless fire or magic burnt it away.
    /// </summary>
    private void OozeDeath(int d, int killer)
    {
        var u = U;
        if (u.Engulfed[d] != 0)
        {
            int o = u.IndexOf(u.Engulfed[d]);
            if (o >= 0 && u.Hp[o] > 0 && Def(o).Ooze is { } eater)
            {
                u.Hp[o] = Math.Min(_sim.MaxHpOf(o), u.Hp[o] + eater.Feed);
                SwallowedDigested++;
                _oozeMoments.Add(new OozeMomentInfo(_sim.Tick, OozeMoment.Digested, u.Id[o], u.X[o], u.Y[o], u.Z[o], u.Id[d], Array.Empty<int>()));
            }
            u.Engulfed[d] = 0;
            _swallowed.Remove(u.Id[d]);
            return;
        }
        if (Def(d).Ooze is not { } ooze) return;
        int held = Engulfing(d);
        if (held >= 0 && u.Hp[held] > 0) LetOut(held, d);
        if (killer >= 0 && Sears(Def(killer)))
        {
            OozesBurnt++;
            _oozeMoments.Add(new OozeMomentInfo(_sim.Tick, OozeMoment.Burnt, u.Id[d], u.X[d], u.Y[d], u.Z[d], 0, Array.Empty<int>()));
            return;
        }
        if (ooze.Splits == null || u.Illusion[d] > 0) return;
        _splitting.Add((u.X[d], u.Y[d], u.Z[d], ooze.Splits, ooze.Pieces, u.Id[d], u.Owner[d]));
    }

    /// <summary>Once the dead are gone: this tick's split oozes well up as their pieces, in the dead one's lair and raid.</summary>
    private void SplitOozes()
    {
        var u = U;
        foreach (var (x, y, z, into, pieces, ooze, owner) in _splitting)
        {
            var ids = new List<int>(pieces);
            for (int k = 0; k < pieces; k++)
            {
                int id = _sim.SpawnUnit(owner, into.Id, x.FloorToInt(), z.FloorToInt(), y);
                if (id <= 0) continue;
                int c = u.IndexOf(id);
                // The pieces spring apart from where it died, each its own way round (the first towards +x, turning with the id).
                var (ox, oz) = PieceOffset(ooze, k, pieces);
                u.PrevX[c] = x;
                u.PrevZ[c] = z;
                u.X[c] = x + ox;
                u.Z[c] = z + oz;
                ids.Add(id);
            }
            if (ids.Count == 0) continue;
            OozesSplit++;
            _sim.Monsters.Split(ooze, ids);
            _oozeMoments.Add(new OozeMomentInfo(_sim.Tick, OozeMoment.Split, ooze, x, y, z, 0, ids.ToArray()));
        }
        _splitting.Clear();
    }

    /// <summary>How far (blocks) each piece of a split ooze springs from where it died.</summary>
    public static readonly Fix64 PieceSpring = Fix64.FromRatio(2, 5);

    /// <summary>Where piece k of <paramref name="pieces"/> springs to from where ooze <paramref name="ooze"/> (an id) died.</summary>
    private static (Fix64 X, Fix64 Z) PieceOffset(int ooze, int k, int pieces)
    {
        // Eight ways round, a piece every eighth of a turn times 8/pieces, turned by the id.
        int way = (ooze + k * 8 / Math.Max(1, pieces)) & 7;
        int dx = way switch { 0 => 2, 1 => 1, 2 => 0, 3 => -1, 4 => -2, 5 => -1, 6 => 0, _ => 1 };
        int dz = way switch { 0 => 0, 1 => 1, 2 => 2, 3 => 1, 4 => 0, 5 => -1, 6 => -2, _ => -1 };
        return (PieceSpring * dx / 2, PieceSpring * dz / 2);
    }

    /// <summary>
    /// After everyone has moved: each swallowed unit is where its ooze is, and still does nothing (see the class notes).
    /// Called by the movement step.
    /// </summary>
    internal void HoldSwallowed()
    {
        var u = U;
        foreach (int s in _swallowed)
        {
            int t = u.IndexOf(s);
            if (t < 0 || u.Engulfed[t] == 0) continue;
            int o = u.IndexOf(u.Engulfed[t]);
            if (o < 0) continue;
            u.X[t] = u.X[o];
            u.Z[t] = u.Z[o];
            u.Y[t] = u.Y[o];
            if (u.Order[t] != UnitOrder.Idle || u.Job[t] != UnitJob.None || u.Target[t] != 0) Seal(t);
        }
    }

    /// <summary>Folds the oozes' state that is not in the units into the hash: who is swallowed now.</summary>
    private void HashOozes(Action<long> mix)
    {
        mix(_swallowed.Count);
        foreach (int s in _swallowed) mix(s);
    }
}
