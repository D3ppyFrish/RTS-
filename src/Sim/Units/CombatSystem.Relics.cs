using System;
using System.Collections.Generic;
using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// The powers of hero relics (see "Hero relics" in docs/rules.md, <see cref="RelicPowerDef"/>, data/relics.json). A hero
/// bears up to <see cref="Simulation.HeroRelicSlots"/> relics, and a hero relic's power changes how it fights:
/// <list type="bullet">
/// <item><b>Quake</b>: a blow of the bearer's that fells an enemy unit shakes the ground round the felled: every other
/// enemy within the radius is struck at the power's percent of the blow (as a splash, no shield stops it) and staggered
/// for its time, as the Dwarves' Staggering blows do (machines, ships, heroes and illusions are struck but not
/// staggered). Then it waits its every.</item>
/// <item><b>Ward</b>: the first blow or shot (not a splash) that would land on the bearer once the ward is ready is turned
/// aside whole, as a shield stops one; then it waits its every.</item>
/// <item><b>Veil</b>: the bearer, and each unit of its side within the radius that is not fighting (no target, and out of
/// the fight for <see cref="VeilQuiet"/>), is hidden as an army lying in wait is: seen only from close by, or by keen eyes
/// (see <see cref="VisionSystem.SeesUnit"/>).</item>
/// <item><b>Thorns</b>: a melee blow (not a splash) that lands on the bearer gives the striker the power's percent of its
/// damage back, at the legs, by the bearer.</item>
/// <item><b>Horn</b>: once ready, when the bearer goes for an enemy unit at least <see cref="HornFrom"/> and at most
/// <see cref="HornTo"/> columns off, it sounds a charge for the power's time, as a war drummer beats one: its side's
/// units within the radius walk the power's speed faster, and the first blow each of them strikes in that time deals the
/// power's percent more. Then it waits its every, counted from the call.</item>
/// </list>
/// All numbers are first guesses for playtesting.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Ticks out of the fight before a unit near a veil bearer is hidden by it.</summary>
    public const int VeilQuiet = 2 * Tps;
    /// <summary>Columns from the bearer within which the foe it goes for must be, at least and at most, for its horn to sound.</summary>
    public const int HornFrom = 3, HornTo = 16;

    /// <summary>Quakes the bearers of relics shook the ground with since the match began.</summary>
    public long QuakesShaken { get; private set; }
    /// <summary>Blows and shots relics' wards turned aside since the match began.</summary>
    public long WardsTurned { get; private set; }
    /// <summary>Melee blows relics' thorns paid back since the match began.</summary>
    public long RelicThorns { get; private set; }
    /// <summary>Charges relics' war horns sounded since the match began.</summary>
    public long HornsSounded { get; private set; }

    /// <summary>A quake on a tick: the felled's place and the radius it shook (for drawing; not part of the state).</summary>
    public readonly record struct Quake(long Tick, int Bearer, Fix64 X, int Y, Fix64 Z, int Radius);
    /// <summary>A ward that turned a blow aside on a tick: the bearer (unit id) and where (for drawing).</summary>
    public readonly record struct WardFlash(long Tick, int Bearer, Fix64 X, int Y, Fix64 Z);

    private readonly List<Quake> _quakes = new();
    private readonly List<WardFlash> _wardFlashes = new();
    // This tick's units (ids, lowest first) hidden by a veil, and its horn bearers sounding a charge.
    private readonly List<int> _relicVeiled = new();
    private readonly List<int> _horning = new();
    private readonly List<int> _quaked = new();

    /// <summary>The quakes of the last <see cref="ShotTicks"/> ticks, oldest first (for drawing).</summary>
    public IReadOnlyList<Quake> Quakes => _quakes;
    /// <summary>The wards that turned a blow aside in the last <see cref="ShotTicks"/> ticks, oldest first (for drawing).</summary>
    public IReadOnlyList<WardFlash> WardFlashes => _wardFlashes;
    /// <summary>Unit ids of the relic bearers sounding a charge now, lowest first.</summary>
    public IReadOnlyList<int> Horning => _horning;

    /// <summary>True if unit i is hidden by a veil relic's bearer near it now.</summary>
    public bool RelicVeiled(int i) => _relicVeiled.Count > 0 && (uint)i < (uint)U.Count && _relicVeiled.BinarySearch(U.Id[i]) >= 0;

    /// <summary>True if bearer t's ward is ready now (it bears one and it has come again).</summary>
    public bool WardReady(int t) => (uint)t < (uint)U.Count && _sim.RelicPower(t, RelicPowerKind.Ward) != null && U.WardReady[t] <= _sim.Tick;

    /// <summary>A blow or shot of unit i's would land on t: true (and the ward spent) if t's ward relic turns it aside.</summary>
    private bool WardTurns(int i, int t)
    {
        var u = U;
        if (!u.BearsAnyRelic(t) || _sim.RelicPower(t, RelicPowerKind.Ward) is not { } p || u.WardReady[t] > _sim.Tick) return false;
        if (u.Owner[i] == u.Owner[t]) return false;
        u.WardReady[t] = _sim.Tick + p.EveryTicks;
        WardsTurned++;
        _wardFlashes.Add(new WardFlash(_sim.Tick, u.Id[t], u.X[t], u.Y[t], u.Z[t]));
        return true;
    }

    /// <summary>Unit i's melee blow dealt this much to t: if t bears thorns, i takes their share back.</summary>
    private void PrickBack(int i, UnitDef def, int t, int damage)
    {
        var u = U;
        if (damage <= 0 || def.IsRanged || def.Machine || !u.BearsAnyRelic(t) || _sim.RelicPower(t, RelicPowerKind.Thorns) is not { } p) return;
        int back = Math.Max(1, damage * p.Percent / 100);
        var part = BodyPart.Legs;
        int dealt = Body.Damage(back, def.Body, part, AttackKind.Pierce, Armour(i, part));
        if (dealt <= 0) return;
        _pending[i] += dealt;
        int w = i * Body.Parts + (int)part;
        u.Wounds[w] = (byte)Math.Min(255, u.Wounds[w] + dealt);
        if (_hitBy[i] == 0) _hitBy[i] = u.Id[t];
        RelicThorns++;
    }

    /// <summary>
    /// Unit i's blow dealt this much to t and fells it: with a quake relic ready, the ground round t shakes (see the
    /// class notes). Returns the damage the others took, for lifesteal.
    /// </summary>
    private int QuakeAt(int i, UnitDef def, int t, int dealt)
    {
        var u = U;
        if (dealt <= 0 || u.Hp[t] - _pending[t] > 0 || !u.BearsAnyRelic(i)) return 0;
        if (_sim.RelicPower(i, RelicPowerKind.Quake) is not { } p || u.QuakeReady[i] > _sim.Tick) return 0;
        u.QuakeReady[i] = _sim.Tick + p.EveryTicks;
        QuakesShaken++;
        _quakes.Add(new Quake(_sim.Tick, u.Id[i], u.X[t], u.Y[t], u.Z[t], p.Radius));
        Near(u.X[t], u.Y[t], u.Z[t], Fix64.FromInt(p.Radius), 2, u.Owner[i], allies: false, _quaked);
        _quaked.Sort((a, b) => u.Id[a].CompareTo(u.Id[b]));
        int total = 0;
        foreach (int j in _quaked)
        {
            if (j == t || u.Hp[j] - _pending[j] <= 0) continue;
            var (part, damage, blocked) = Wound(i, def, j, splash: true, percent: p.Percent);
            total += damage;
            _shots.Add(new Shot(_sim.Tick, u.Id[i], u.X[t], u.Y[t], u.Z[t], u.X[j], u.Y[j], u.Z[j], false, true,
                part, damage, blocked, Target: u.Id[j]));
            if (u.Hp[j] - _pending[j] <= 0 || !Staggerable(j)) continue;
            u.Staggered[j] = Math.Max(u.Staggered[j], p.Ticks);
            u.StaggerFree[j] = Math.Max(u.StaggerFree[j], p.Ticks);
            u.Stunned[j] = Math.Max(u.Stunned[j], p.Ticks);
            u.Cooldown[j] = Math.Max(u.Cooldown[j], p.Ticks);
            Staggers++;
        }
        return total;
    }

    /// <summary>
    /// Once a tick, after the drums: the units hidden by veils this tick, and horn bearers that go for a foe sound their
    /// charge (see the class notes); a charge being sounded arms the units near as a drummer's does.
    /// </summary>
    private void StepRelicPowers()
    {
        var u = U;
        long tick = _sim.Tick;
        _relicVeiled.Clear();
        _horning.Clear();
        int old = 0;
        while (old < _quakes.Count && _quakes[old].Tick <= tick - ShotTicks) old++;
        _quakes.RemoveRange(0, old);
        old = 0;
        while (old < _wardFlashes.Count && _wardFlashes[old].Tick <= tick - ShotTicks) old++;
        _wardFlashes.RemoveRange(0, old);
        for (int i = 0; i < u.Count; i++)
        {
            if (u.HornLeft[i] > 0) u.HornLeft[i]--;
            if (!u.BearsAnyRelic(i) || u.Hp[i] <= 0 || u.Subdued[i] || u.Aboard[i] != 0) continue;
            if (_sim.RelicPower(i, RelicPowerKind.Veil) is { } veil) VeilAround(i, veil);
            if (_sim.RelicPower(i, RelicPowerKind.Horn) is { } horn) SoundHorn(i, horn, tick);
        }
        if (_relicVeiled.Count > 1)
        {
            _relicVeiled.Sort();
            int w = 1;
            for (int k = 1; k < _relicVeiled.Count; k++)
                if (_relicVeiled[k] != _relicVeiled[w - 1]) _relicVeiled[w++] = _relicVeiled[k];
            _relicVeiled.RemoveRange(w, _relicVeiled.Count - w);
        }
    }

    private void VeilAround(int i, RelicPowerDef veil)
    {
        var u = U;
        long tick = _sim.Tick;
        if (u.Rout[i] > 0) return;
        Near(u.X[i], u.Y[i], u.Z[i], Fix64.FromInt(veil.Radius), MoraleHeight, u.Owner[i], allies: true, _quaked);
        foreach (int j in _quaked)
        {
            if (u.Target[j] != 0 || u.TargetBuilding[j] != 0 || tick - u.LastFight[j] < VeilQuiet || u.Aboard[j] != 0) continue;
            if (u.Glowing[j] > 0) continue; // lit up by a spell's glow: nothing hides that
            _relicVeiled.Add(u.Id[j]);
        }
    }

    private void SoundHorn(int i, RelicPowerDef horn, long tick)
    {
        var u = U;
        if (u.HornLeft[i] == 0)
        {
            if (u.Rout[i] > 0 || u.HornReady[i] > tick || u.Target[i] == 0) return;
            int t = u.IndexOf(u.Target[i]);
            if (t < 0 || u.Hp[t] <= 0 || !Hostile(u.Owner[i], u.Owner[t])) return;
            Fix64 dx = u.X[t] - u.X[i], dz = u.Z[t] - u.Z[i];
            Fix64 d2 = dx * dx + dz * dz;
            if (d2 < Fix64.FromInt(HornFrom * HornFrom) || d2 > Fix64.FromInt(HornTo * HornTo)) return;
            u.HornLeft[i] = horn.Ticks;
            u.HornReady[i] = tick + horn.EveryTicks;
            HornsSounded++;
        }
        if (u.Rout[i] > 0)
        {
            u.HornLeft[i] = 0; // a broken bearer stops sounding
            return;
        }
        Fix64 reach = Fix64.FromInt(horn.Radius);
        _charges.Add((u.Owner[i], u.X[i], u.Y[i], u.Z[i], reach, horn.Speed));
        _horning.Add(u.Id[i]);
        int mark = (int)(tick + u.HornLeft[i]);
        Near(u.X[i], u.Y[i], u.Z[i], reach, MoraleHeight, u.Owner[i], allies: true, _quaked);
        foreach (int j in _quaked)
        {
            var jd = Def(j);
            if (!jd.CanAttack || jd.Machine || jd.IsBoat || u.ChargeMark[j] == mark) continue;
            u.ChargeMark[j] = mark;
            u.ChargeLeft[j] = u.HornLeft[i];
            u.ChargeBlow[j] = horn.Percent;
        }
    }
}
