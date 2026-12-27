using System;
using System.Collections.Generic;
using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// Seeing it coming (see "Seeing it coming" under Combat in docs/rules.md): a soldier fighting on its own (in an army,
/// or a computer player's) that sees harm about to come down on it dives out of the way, and a soldier stepping out of
/// harm (here, a boss's ring, a big shot's splash, boiling oil) dives: for <see cref="DiveTicks"/> it goes at
/// <see cref="DivePace"/> percent of its pace (<see cref="UnitStore.Dived"/>, drawn as a roll).
/// <list type="bullet">
/// <item><b>Powers</b>: an enemy's faction power that strikes (not a banner or the forest) called down round it. It
/// reacts <see cref="ReactTicks"/> after the call, only if its side sees the spot.</item>
/// <item><b>Powder kegs</b>: an enemy keg bomber within <see cref="KegWarn"/> columns of the building it runs at: the
/// soldiers round the spot it will blow at, that see the bomber, get clear of the blast.</item>
/// <item><b>Oozes</b>: an ooze closing in on a soldier small enough for it to swallow (within <see cref="OozeWarn"/> of its
/// reach), or about to strike it again (<see cref="ScatterTicks"/> before its blow): the soldier dives back out of its reach,
/// even from a melee.</item>
/// </list>
/// It stays beatable: only a soldier that is alert (in a fight, or in an army) dodges these; one standing about is taken
/// by surprise. It must be free to step out (<see cref="FreeToDodge"/>: never when holding ground, in a shield wall, on
/// a wall, on the hold stance or walking where it was sent), not at work, not locked in a melee of its own (but an ooze's
/// prey), and rested from its last dive (<see cref="DiveRestTicks"/>); and it goes only if it can get clear before the
/// harm lands at its pace, so a slow unit stands and takes it. All is worked out from the state of the tick. The numbers
/// are first guesses for playtesting.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Ticks a dive lasts: the burst of pace (and the roll the game draws).</summary>
    public const int DiveTicks = Tps / 2;

    /// <summary>Pace while diving, in percent of the unit's own.</summary>
    public const int DivePace = 160;

    /// <summary>Ticks after a dive before a soldier dives out of a power, keg or ooze again.</summary>
    public const int DiveRestTicks = 4 * Tps;

    /// <summary>Ticks after a power is called before the soldiers under it react.</summary>
    public const int PowerReactTicks = Tps;

    /// <summary>Columns of a keg bomber from the building it runs at within which the soldiers round it dive clear.</summary>
    public const int KegWarn = 3;

    /// <summary>Columns outside an ooze's reach within which its prey sees it coming.</summary>
    public static readonly Fix64 OozeWarn = Fix64.FromRatio(3, 2);

    /// <summary>Columns beyond the edge of harm a diving soldier goes to.</summary>
    public const int DiveMargin = 2;

    /// <summary>Times a soldier dived out of harm (any kind, the old step-outs included), since the match began.</summary>
    public long Dives { get; private set; }

    /// <summary>Times a soldier dived out from under an enemy's power, since the match began.</summary>
    public long PowersDodged { get; private set; }

    /// <summary>Times a soldier dived clear of a powder keg about to blow, since the match began.</summary>
    public long KegsDodged { get; private set; }

    /// <summary>Times a soldier dived out of an ooze's reach as it was about to swallow it, since the match began.</summary>
    public long OozesDodged { get; private set; }

    private readonly List<int> _diving = new();

    /// <summary>True if unit i is in a dive now (see the class notes).</summary>
    public bool Diving(int i)
    {
        var u = U;
        return (uint)i < (uint)u.Count && u.Dived[i] > 0 && _sim.Tick - u.Dived[i] < DiveTicks;
    }

    /// <summary>The pace, in percent of its own, unit i goes at in a dive; 0 if it is not diving.</summary>
    public int DiveOf(int i) => Diving(i) ? DivePace : 0;

    /// <summary>Sends unit j out of harm like <see cref="StepOut"/>, diving. True if it went.</summary>
    private bool Dive(int j, Fix64 cx, Fix64 cz, Fix64 nx, Fix64 nz, Fix64 reach)
    {
        if (!StepOut(j, cx, cz, nx, nz, reach)) return false;
        U.Dived[j] = _sim.Tick;
        Dives++;
        return true;
    }

    /// <summary>True if unit j may dive out of a power, keg or ooze now (see the class notes; not the ooze's melee rule).</summary>
    private bool Ready(int j)
    {
        var u = U;
        if (!FreeToDodge(j) || u.Job[j] != UnitJob.None || u.Engulfed[j] != 0) return false;
        if (u.Dived[j] > 0 && _sim.Tick - u.Dived[j] < DiveRestTicks) return false;
        // Alert: in a fight, or one of an army. One standing about is taken by surprise.
        return u.Target[j] != 0 || u.TargetBuilding[j] != 0 || _sim.Armies.Of(u.Id[j]) != null;
    }

    /// <summary>True if unit j can cover <paramref name="need"/> columns in <paramref name="left"/> ticks at its pace, diving.</summary>
    private bool InTime(int j, Fix64 need, long left)
    {
        if (need <= Fix64.Zero) return true;
        var pace = _sim.Economy.SpeedPerTick(U.Owner[j], Def(j));
        long ticks = Math.Min(left, 100000) + (long)DiveTicks * (DivePace - 100) / 100;
        return pace * Fix64.FromInt((int)ticks) >= need;
    }

    /// <summary>The way out from (cx, cz) for unit j: straight away, or any way if it stands right on the spot.</summary>
    private (Fix64 Nx, Fix64 Nz, Fix64 Len) Away(int j, Fix64 cx, Fix64 cz)
    {
        var u = U;
        Fix64 dx = u.X[j] - cx, dz = u.Z[j] - cz;
        Fix64 len = Fix64.Sqrt(dx * dx + dz * dz);
        if (len < Fix64.FromRatio(1, 4)) return ((u.Id[j] & 1) == 0 ? Fix64.One : -Fix64.One, Fix64.Zero, Fix64.Zero);
        return (dx / len, dz / len, len);
    }

    /// <summary>Every other tick: soldiers diving out of powers, kegs and oozes they see coming (see the class notes).</summary>
    private void StepDodges(long tick)
    {
        if ((tick & 1) != 0) return;
        if (_sim.Powers.Calls.Count > 0) DodgePowers(tick);
        var u = U;
        for (int m = 0; m < u.Count; m++)
        {
            if (u.Hp[m] <= 0) continue;
            var def = Def(m);
            if (def.Keg != null && u.TargetBuilding[m] != 0) DodgeKeg(m, def.Keg);
            else if (def.Ooze is { Engulf: > 0 } ooze && u.Target[m] != 0) DodgeOoze(m, def, ooze);
        }
    }

    /// <summary>True if an enemy power of this kind strikes whoever stands under it (worth getting out from under).</summary>
    public static bool Strikes(PowerKind kind) => kind is not (PowerKind.Legends or PowerKind.Forest);

    private void DodgePowers(long tick)
    {
        var u = U;
        foreach (var c in _sim.Powers.Calls)
        {
            if (c.Landed || !Strikes(c.Kind)) continue;
            long left = c.Lands - tick, seen = tick - c.Called;
            if (left <= 0 || seen < PowerReactTicks) continue;
            int reach = Math.Max(c.Radius, c.Kind == PowerKind.Quake ? PowerSystem.CrackHalf : 0) + 1;
            Fix64 cx = Fix64.FromInt(c.X) + Fix64.Half, cz = Fix64.FromInt(c.Z) + Fix64.Half;
            Near(cx, c.Y, cz, Fix64.FromInt(reach), PowerSystem.Height, c.Owner, allies: false, _diving);
            foreach (int j in _diving)
            {
                if (!Ready(j) || Locked(j) || (_sim.Fog && !_sim.Vision.Sees(u.Owner[j], c.X, c.Z))) continue;
                var (nx, nz, len) = Away(j, cx, cz);
                Fix64 run = Fix64.FromInt(reach + DiveMargin);
                if (!InTime(j, run - len, left) || !Dive(j, cx, cz, nx, nz, run)) continue;
                u.Kite[j] = (int)Math.Min(left + 2, int.MaxValue);
                PowersDodged++;
            }
        }
    }

    private void DodgeKeg(int m, KegDef keg)
    {
        var u = U;
        var b = Buildings.Get(u.TargetBuilding[m]);
        if (b == null) return;
        Fix64 gx = Gap(u.X[m], b.X, b.MaxX + 1), gz = Gap(u.Z[m], b.Z, b.MaxZ + 1);
        Fix64 gap = Fix64.Sqrt(gx * gx + gz * gz), warn = Fix64.FromInt(KegWarn);
        if (gx > warn || gz > warn || gap > warn) return;
        // Where it will blow: the spot on the building nearest it.
        Fix64 cx = Clamp(u.X[m], b.X, b.MaxX + 1), cz = Clamp(u.Z[m], b.Z, b.MaxZ + 1);
        var pace = Def(m).SpeedPerTick;
        long left = pace > Fix64.Zero ? Math.Max(1, (gap / pace).FloorToInt()) : 1;
        Near(cx, u.Y[m], cz, keg.Radius + Fix64.Half, KegHeight, u.Owner[m], allies: false, _diving);
        foreach (int j in _diving)
        {
            if (!Ready(j) || Locked(j) || !_sim.Vision.SeesUnit(u.Owner[j], m)) continue;
            var (nx, nz, len) = Away(j, cx, cz);
            Fix64 run = keg.Radius + Fix64.FromInt(DiveMargin);
            if (!InTime(j, run - len, left) || !Dive(j, cx, cz, nx, nz, run)) continue;
            u.Kite[j] = (int)left + 4;
            KegsDodged++;
        }
    }

    private void DodgeOoze(int m, UnitDef def, OozeDef ooze)
    {
        var u = U;
        int cd = u.Cooldown[m];
        if (cd > ScatterTicks || u.Engulfed[m] != 0 || Engulfing(m) >= 0) return;
        int t = u.IndexOf(u.Target[m]);
        // Closing in (it strikes as soon as it is in reach), or in reach and about to strike again.
        if (t < 0 || u.Engulfed[t] != 0 || _sim.MaxHpOf(t) > ooze.Engulf || !Within(m, t, Reach(m, def, t) + OozeWarn)) return;
        if (!Ready(t)) return;
        var (nx, nz, _) = Away(t, u.X[m], u.Z[m]);
        if (!Dive(t, u.X[m], u.Z[m], nx, nz, Reach(m, def, t) + Fix64.FromInt(DiveMargin))) return;
        u.Kite[t] = Math.Max(cd, DiveTicks) + 4;
        OozesDodged++;
    }

    private void HashDodges(Action<long> mix)
    {
        mix(Dives);
        mix(PowersDodged);
        mix(KegsDodged);
        mix(OozesDodged);
    }
}
