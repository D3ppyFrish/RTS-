using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>Why a rune of warding can or cannot be carved (see <see cref="CombatSystem.CanCarveWard(int, int, int)"/>).</summary>
public enum WardResult
{
    Ok,
    /// <summary>The unit cannot carve runes at all (not a runesmith of a player with Runes of warding).</summary>
    NoCarver,
    /// <summary>It carved too lately, or is beaten, running away, aboard a ship or in a pen.</summary>
    NotReady,
    /// <summary>Its player has too little mana.</summary>
    NoMana,
    /// <summary>The spot is off the map or further from the runesmith than the range.</summary>
    TooFar,
}

/// <summary>
/// Runes of warding, the Dwarves' (see "The Dwarves" in docs/rules.md): a runesmith whose player has the tech for it
/// (<see cref="TechEffectType.Ward"/>) carves a rune of warding on a spot up to <see cref="WardRules.Range"/> columns off
/// (<see cref="WardCommand"/>), for <see cref="WardRules.Mana"/> mana. For <see cref="WardRules.Ticks"/> it glows there,
/// <see cref="WardRules.Radius"/> columns round and <see cref="WardRules.Height"/> levels up and down. Every blow and shot
/// that lands on a unit of the carver's side, or of a side at peace with it, standing on it deals
/// <see cref="WardRules.Cut"/> percent less (<see cref="Warded(int)"/>), after armour and shields. Runes do not add up: a
/// unit standing on two is warded once. Enemies standing on it are not warded. The runesmith waits
/// <see cref="WardRules.WaitTicks"/> (from the carving) before the next.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>A rune of warding: whose it is, its middle (a column and level), the ticks it has left, and when it was carved.</summary>
    public readonly record struct WardRune(int Owner, int X, int Y, int Z, int Left, long Carved);

    // The runes glowing now, in the order they were carved.
    private readonly List<WardRune> _runes = new();

    /// <summary>The runes of warding glowing now, oldest first (for the game to draw).</summary>
    public IReadOnlyList<WardRune> Runes => _runes;

    /// <summary>Runes of warding carved since the match began.</summary>
    public long RunesCarved { get; private set; }

    /// <summary>Blows that dealt less for a rune of warding since the match began.</summary>
    public long WardedBlows { get; private set; }

    /// <summary>Hit points runes of warding have kept off since the match began.</summary>
    public long WardedDamage { get; private set; }

    /// <summary>True if unit i, of its type and its player's techs, can carve runes of warding at all (ready or not).</summary>
    public bool CanWard(int i) =>
        (uint)i < (uint)U.Count && U.Town[i] == 0 && U.Owner[i] < Simulation.WildPlayer && U.Illusion[i] == 0
        && _sim.Economy.CanWard(U.Owner[i], Def(i));

    /// <summary>
    /// True if unit i can carve a rune now (mana aside): it can at all, its last rune is long enough ago, and it is not
    /// beaten, running away, aboard a ship, in a pen or dead.
    /// </summary>
    public bool ReadyToWard(int i)
    {
        var u = U;
        return CanWard(i) && u.WardWait[i] == 0 && !u.Subdued[i] && u.Rout[i] == 0 && u.Aboard[i] == 0
            && u.Penned[i] == 0 && u.RunStage[i] == 0 && u.Hp[i] > 0;
    }

    /// <summary>
    /// Whether runesmith i can carve a rune on column (x, z) now, and if not why; the level the rune would glow at in
    /// <paramref name="y"/>: the ground there, or the runesmith's own level when it is under cover (underground).
    /// </summary>
    public WardResult CanCarveWard(int i, int x, int z, out int y)
    {
        y = -1;
        var u = U;
        if (!CanWard(i)) return WardResult.NoCarver;
        if (!ReadyToWard(i)) return WardResult.NotReady;
        var rules = Rules.Ward;
        if (_sim.Economy.Player(u.Owner[i]).Mana < rules.Mana) return WardResult.NoMana;
        var w = _sim.World;
        int cx = u.X[i].FloorToInt(), cz = u.Z[i].FloorToInt();
        long dx = x - cx, dz = z - cz;
        if (x < 0 || z < 0 || x >= w.SizeX || z >= w.SizeZ || dx * dx + dz * dz > (long)rules.Range * rules.Range)
            return WardResult.TooFar;
        int ground = Walk.GroundLevel(w, x, z);
        y = ground < 1 || VisionSystem.Covered(w, cx, u.Y[i], cz) ? u.Y[i] : ground;
        return WardResult.Ok;
    }

    /// <summary>Whether runesmith i can carve a rune on column (x, z) now, and if not why.</summary>
    public WardResult CanCarveWard(int i, int x, int z) => CanCarveWard(i, x, z, out _);

    /// <summary>True if rune r reaches the point (x, y, z), feet at y.</summary>
    private bool Covers(in WardRune r, Fix64 x, int y, Fix64 z)
    {
        var rules = Rules.Ward;
        if (Math.Abs(y - r.Y) > rules.Height) return false;
        Fix64 rad = Fix64.FromInt(rules.Radius);
        Fix64 dx = x - (Fix64.FromInt(r.X) + Fix64.Half), dz = z - (Fix64.FromInt(r.Z) + Fix64.Half);
        if (Fix64.Abs(dx) > rad || Fix64.Abs(dz) > rad) return false;
        return dx * dx + dz * dz <= rad * rad;
    }

    /// <summary>True if a rune of warding, anyone's, glows under column (x, z) at level y.</summary>
    public bool OnRune(int x, int y, int z)
    {
        if (_runes.Count == 0) return false;
        Fix64 px = Fix64.FromInt(x) + Fix64.Half, pz = Fix64.FromInt(z) + Fix64.Half;
        foreach (var r in _runes)
            if (Covers(r, px, y, pz)) return true;
        return false;
    }

    /// <summary>
    /// True if unit i is warded: it stands on a rune of warding carved by its own side or a side at peace with it (see the
    /// top of this file). Aboard a ship, and for wild monsters, nobody is.
    /// </summary>
    public bool Warded(int i)
    {
        if (_runes.Count == 0 || (uint)i >= (uint)U.Count || U.Aboard[i] != 0) return false;
        var u = U;
        if (u.Owner[i] >= Simulation.WildPlayer) return false;
        foreach (var r in _runes)
            if (!Hostile(r.Owner, u.Owner[i]) && Covers(r, u.X[i], u.Y[i], u.Z[i])) return true;
        return false;
    }

    /// <summary>The damage of a blow landing on unit t, less the rune's cut if t is warded (at least 1 of a blow that dealt any).</summary>
    private int Warded(int t, int damage)
    {
        if (damage <= 0 || _runes.Count == 0 || !Warded(t)) return damage;
        int left = Math.Max(1, damage * (100 - Rules.Ward.Cut) / 100);
        if (left < damage)
        {
            WardedBlows++;
            WardedDamage += damage - left;
        }
        return left;
    }

    /// <summary>The ready runesmith among the units nearest the spot carves a rune of warding there (see the top of this file).</summary>
    internal void Apply(WardCommand c)
    {
        var u = U;
        var rules = Rules.Ward;
        int carver = -1;
        long best = long.MaxValue;
        foreach (int i in _sim.OwnedUnits(c))
        {
            if (CanCarveWard(i, c.X, c.Z) != WardResult.Ok) continue;
            long dx = u.X[i].FloorToInt() - c.X, dz = u.Z[i].FloorToInt() - c.Z, d = dx * dx + dz * dz;
            if (d < best || d == best && u.Id[i] < u.Id[carver])
            {
                best = d;
                carver = i;
            }
        }
        if (carver < 0 || CanCarveWard(carver, c.X, c.Z, out int y) != WardResult.Ok) return;
        _runes.Add(new WardRune(c.PlayerId, c.X, y, c.Z, Math.Max(1, rules.Ticks), _sim.Tick));
        _sim.Economy.SpendMana(c.PlayerId, rules.Mana);
        u.WardWait[carver] = Math.Max(1, rules.WaitTicks);
        RunesCarved++;
    }

    /// <summary>Each tick, before the fighting: the runes fade as their time runs out, and the runesmiths' wait counts down.</summary>
    private void StepWards()
    {
        for (int k = _runes.Count - 1; k >= 0; k--)
        {
            var r = _runes[k];
            if (r.Left <= 1) _runes.RemoveAt(k);
            else _runes[k] = r with { Left = r.Left - 1 };
        }
        var u = U;
        for (int i = 0; i < u.Count; i++)
            if (u.WardWait[i] > 0) u.WardWait[i]--;
    }

    private void HashWards(Action<long> mix)
    {
        mix(_runes.Count);
        foreach (var r in _runes)
        {
            mix(r.Owner); mix(r.X); mix(r.Y); mix(r.Z); mix(r.Left); mix(r.Carved);
        }
        mix(RunesCarved);
        mix(WardedBlows);
    }
}
