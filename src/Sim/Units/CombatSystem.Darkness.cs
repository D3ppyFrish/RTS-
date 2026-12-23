using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>Why a pall of darkness can or cannot be cast (see <see cref="CombatSystem.CanCastDarkness(int, int, int)"/>).</summary>
public enum DarkResult
{
    Ok,
    /// <summary>The unit cannot cast darkness at all (not a caster of Clan Kage's with Blinding dark).</summary>
    NoCaster,
    /// <summary>It cast too lately, or is beaten, running away, aboard a ship or in a pen.</summary>
    NotReady,
    /// <summary>Its player has too little mana.</summary>
    NoMana,
    /// <summary>The spot is off the map or further from the caster than the range.</summary>
    TooFar,
}

/// <summary>
/// Blinding dark, Clan Kage's (see "Clan Kage" in docs/rules.md): a shadow caster whose player has the tech for it
/// (<see cref="TechEffectType.Darkness"/>) casts a pall of darkness on a spot up to <see cref="DarknessRules.Range"/>
/// columns off (<see cref="DarknessCommand"/>), for <see cref="DarknessRules.Mana"/> mana. For
/// <see cref="DarknessRules.Ticks"/> it hangs there, <see cref="DarknessRules.Radius"/> columns round and
/// <see cref="DarknessRules.Height"/> levels up and down (<see cref="InDarkness"/>). In it:
/// <list type="bullet">
/// <item>a unit hostile to the caster's side is <b>blinded</b> (<see cref="Blinded"/>): it sees no further than
/// <see cref="DarknessRules.Sight"/> columns, through the fog of war too (<see cref="VisionSystem"/>), and picks, keeps
/// and answers no target further off (<see cref="BlindedFrom"/>), so its archers and casters cannot shoot out of it. One
/// ordered to attack someone further off keeps the order and fights again once out of the dark;</item>
/// <item>the caster's side and its allies see as ever: the ratfolk are at home in the dark;</item>
/// <item>it counts as shadow for everyone (<see cref="Shadowed"/>, <see cref="ShadowPercent"/>): the clan is not weakened
/// by daylight in it, and a shadow step can be made to or from it.</item>
/// </list>
/// The caster waits <see cref="DarknessRules.WaitTicks"/> (from the casting) before the next.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>
    /// A pall of darkness: whose it is, its middle (a column and level), the ticks it has left, and when it was cast; and the
    /// columns it reaches if not the usual (<see cref="DarknessRules.Radius"/>; Clan Kage's Night of Blades is wider).
    /// </summary>
    public readonly record struct DarkPall(int Owner, int X, int Y, int Z, int Left, long Cast, int Radius = 0);

    /// <summary>The columns pall p reaches.</summary>
    public int RadiusOf(in DarkPall p) => p.Radius > 0 ? p.Radius : Rules.Darkness.Radius;

    /// <summary>Hangs a pall of darkness of <paramref name="owner"/>'s over (x, y, z) for the ticks, reaching the radius (Night of Blades, <see cref="PowerSystem"/>).</summary>
    internal void HangPall(int owner, int x, int y, int z, int ticks, int radius)
    {
        _palls.Add(new DarkPall(owner, x, y, z, Math.Max(1, ticks), _sim.Tick, radius));
        PallsCast++;
    }

    // The palls hanging now, in the order they were cast.
    private readonly List<DarkPall> _palls = new();

    /// <summary>The palls of darkness hanging now, oldest first (for the game to draw).</summary>
    public IReadOnlyList<DarkPall> Palls => _palls;

    /// <summary>Palls of darkness cast since the match began.</summary>
    public long PallsCast { get; private set; }

    /// <summary>True if unit i, of its type and its player's techs, can cast darkness at all (ready or not).</summary>
    public bool CanDarken(int i) =>
        (uint)i < (uint)U.Count && U.Town[i] == 0 && U.Owner[i] < Simulation.WildPlayer && U.Illusion[i] == 0
        && _sim.Economy.CanDarken(U.Owner[i], Def(i));

    /// <summary>
    /// True if unit i can cast darkness now (mana aside): it can at all, its last pall is long enough ago, and it is not
    /// beaten, running away, aboard a ship, in a pen or dead.
    /// </summary>
    public bool ReadyToDarken(int i)
    {
        var u = U;
        return CanDarken(i) && u.DarkWait[i] == 0 && !u.Subdued[i] && u.Rout[i] == 0 && u.Aboard[i] == 0
            && u.Penned[i] == 0 && u.RunStage[i] == 0 && u.Hp[i] > 0;
    }

    /// <summary>
    /// Whether caster i can cast darkness on column (x, z) now, and if not why; the level the pall would hang at in
    /// <paramref name="y"/>: the ground there, or the caster's own level when the caster is under cover (underground).
    /// </summary>
    public DarkResult CanCastDarkness(int i, int x, int z, out int y)
    {
        y = -1;
        var u = U;
        if (!CanDarken(i)) return DarkResult.NoCaster;
        if (!ReadyToDarken(i)) return DarkResult.NotReady;
        var rules = Rules.Darkness;
        if (_sim.Economy.Player(u.Owner[i]).Mana < rules.Mana) return DarkResult.NoMana;
        var w = _sim.World;
        int cx = u.X[i].FloorToInt(), cz = u.Z[i].FloorToInt();
        long dx = x - cx, dz = z - cz;
        if (x < 0 || z < 0 || x >= w.SizeX || z >= w.SizeZ || dx * dx + dz * dz > (long)rules.Range * rules.Range)
            return DarkResult.TooFar;
        int ground = Walk.GroundLevel(w, x, z);
        y = ground < 1 || VisionSystem.Covered(w, cx, u.Y[i], cz) ? u.Y[i] : ground;
        return DarkResult.Ok;
    }

    /// <summary>Whether caster i can cast darkness on column (x, z) now, and if not why.</summary>
    public DarkResult CanCastDarkness(int i, int x, int z) => CanCastDarkness(i, x, z, out _);

    /// <summary>True if pall p reaches the point (x, y, z), feet at y.</summary>
    private bool Covers(in DarkPall p, Fix64 x, int y, Fix64 z)
    {
        var rules = Rules.Darkness;
        if (Math.Abs(y - p.Y) > rules.Height) return false;
        Fix64 r = Fix64.FromInt(RadiusOf(p));
        Fix64 dx = x - (Fix64.FromInt(p.X) + Fix64.Half), dz = z - (Fix64.FromInt(p.Z) + Fix64.Half);
        if (Fix64.Abs(dx) > r || Fix64.Abs(dz) > r) return false;
        return dx * dx + dz * dz <= r * r;
    }

    /// <summary>True if a pall of darkness, anyone's, hangs over column (x, z) at level y.</summary>
    public bool InDarkness(int x, int y, int z)
    {
        if (_palls.Count == 0) return false;
        Fix64 px = Fix64.FromInt(x) + Fix64.Half, pz = Fix64.FromInt(z) + Fix64.Half;
        foreach (var p in _palls)
            if (Covers(p, px, y, pz)) return true;
        return false;
    }

    /// <summary>
    /// True if unit i is blinded: a pall of darkness cast by a side hostile to its own hangs over it (see the top of this
    /// file). Aboard a ship nobody is.
    /// </summary>
    public bool Blinded(int i)
    {
        if (_palls.Count == 0 || (uint)i >= (uint)U.Count || U.Aboard[i] != 0) return false;
        var u = U;
        foreach (var p in _palls)
            if (Hostile(p.Owner, u.Owner[i]) && Covers(p, u.X[i], u.Y[i], u.Z[i])) return true;
        return false;
    }

    /// <summary>The sight (columns) of a blinded unit (see <see cref="Blinded"/>).</summary>
    public Fix64 BlindSight => Fix64.FromInt(Rules.Darkness.Sight);

    /// <summary>True if unit i is blinded and unit t stands further off than it sees in the dark, so it cannot fight t.</summary>
    public bool BlindedFrom(int i, int t)
    {
        if (_palls.Count == 0 || !Blinded(i)) return false;
        Fix64 s = BlindSight;
        Fix64 dx = U.X[t] - U.X[i], dz = U.Z[t] - U.Z[i];
        if (Fix64.Abs(dx) > s || Fix64.Abs(dz) > s) return true;
        return dx * dx + dz * dz > s * s;
    }

    /// <summary>The ready caster among the units nearest the spot casts a pall of darkness there (see the top of this file).</summary>
    internal void Apply(DarknessCommand c)
    {
        var u = U;
        var rules = Rules.Darkness;
        int caster = -1;
        long best = long.MaxValue;
        foreach (int i in _sim.OwnedUnits(c))
        {
            if (CanCastDarkness(i, c.X, c.Z) != DarkResult.Ok) continue;
            long dx = u.X[i].FloorToInt() - c.X, dz = u.Z[i].FloorToInt() - c.Z, d = dx * dx + dz * dz;
            if (d < best || d == best && u.Id[i] < u.Id[caster])
            {
                best = d;
                caster = i;
            }
        }
        if (caster < 0 || CanCastDarkness(caster, c.X, c.Z, out int y) != DarkResult.Ok) return;
        _palls.Add(new DarkPall(c.PlayerId, c.X, y, c.Z, Math.Max(1, rules.Ticks), _sim.Tick));
        _sim.Economy.SpendMana(c.PlayerId, rules.Mana);
        u.DarkWait[caster] = Math.Max(1, rules.WaitTicks);
        PallsCast++;
    }

    /// <summary>Each tick, before the fighting: the palls lift as their time runs out, and the casters' wait counts down.</summary>
    private void StepDarkness()
    {
        for (int k = _palls.Count - 1; k >= 0; k--)
        {
            var p = _palls[k];
            if (p.Left <= 1) _palls.RemoveAt(k);
            else _palls[k] = p with { Left = p.Left - 1 };
        }
        var u = U;
        for (int i = 0; i < u.Count; i++)
            if (u.DarkWait[i] > 0) u.DarkWait[i]--;
    }

    private void HashDarkness(Action<long> mix)
    {
        mix(_palls.Count);
        foreach (var p in _palls)
        {
            mix(p.Owner); mix(p.X); mix(p.Y); mix(p.Z); mix(p.Left); mix(p.Cast);
            if (p.Radius > 0) mix(p.Radius);
        }
        mix(PallsCast);
    }
}
