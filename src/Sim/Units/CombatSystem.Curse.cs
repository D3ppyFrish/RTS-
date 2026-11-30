using System;
using Rts.Sim.Content;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>Why a building can or cannot be cursed (see <see cref="CombatSystem.CanCurse(int, Building)"/>).</summary>
public enum CurseResult
{
    Ok,
    /// <summary>The unit cannot curse at all (not a caster of Clan Kage's with Curse of ruin).</summary>
    NoCaster,
    /// <summary>It cursed too lately, or is beaten, running away, aboard a ship or in a pen.</summary>
    NotReady,
    /// <summary>Its player has too little mana.</summary>
    NoMana,
    /// <summary>The building is not a finished one of a rival's that the caster's side knows of.</summary>
    NotRival,
    /// <summary>The building is cursed already.</summary>
    Cursed,
    /// <summary>The building is further from the caster than the range.</summary>
    TooFar,
}

/// <summary>
/// Curse of ruin, Clan Kage's (see "Clan Kage" in docs/rules.md; the design doc's shadow casters who "curse buildings"): a
/// shadow caster whose player has the tech for it (<see cref="TechEffectType.Curse"/>) curses a finished building of a
/// rival's whose nearest column is within <see cref="CurseRules.Range"/> of it (<see cref="CurseCommand"/>), for
/// <see cref="CurseRules.Mana"/> mana. For <see cref="CurseRules.Ticks"/> the building is <b>cursed</b>
/// (<see cref="Building.Cursed"/>):
/// <list type="bullet">
/// <item>every hit on it, from anyone (blows, shots, blasts, fire, a felled tree, lightning), deals
/// <see cref="CurseRules.More"/> percent more (<see cref="CursedDamage"/>, in <c>HitBuildingFrom</c>);</item>
/// <item>its owner cannot repair it (<see cref="EconomySystem.Repairable"/>): workers mending it stop until the curse lifts.</item>
/// </list>
/// A cursed building cannot be cursed again until the curse lifts. The caster waits <see cref="CurseRules.WaitTicks"/>
/// (from the casting) before the next.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Buildings cursed since the match began.</summary>
    public long CursesCast { get; private set; }

    /// <summary>True if unit i, of its type and its player's techs, can curse buildings at all (ready or not).</summary>
    public bool CanCurseAtAll(int i) =>
        (uint)i < (uint)U.Count && U.Town[i] == 0 && U.Owner[i] < Simulation.WildPlayer && U.Illusion[i] == 0
        && _sim.Economy.CanCurse(U.Owner[i], Def(i));

    /// <summary>
    /// True if unit i can curse now (mana aside): it can at all, its last curse is long enough ago, and it is not beaten,
    /// running away, aboard a ship, in a pen or dead.
    /// </summary>
    public bool ReadyToCurse(int i)
    {
        var u = U;
        return CanCurseAtAll(i) && u.CurseWait[i] == 0 && !u.Subdued[i] && u.Rout[i] == 0 && u.Aboard[i] == 0
            && u.Penned[i] == 0 && u.RunStage[i] == 0 && u.Hp[i] > 0;
    }

    /// <summary>
    /// True if building b is one a shadow caster of <paramref name="player"/>'s may curse: a finished building of a rival's
    /// (not a wild one's or a totem) that is not hidden from them.
    /// </summary>
    public bool Curseable(int player, Building b) =>
        b.Active && b.Owner != player && (uint)b.Owner < Simulation.WildPlayer && Hostile(player, b.Owner)
        && b.Def.Kind != BuildingKind.Totem && !_sim.Vision.HiddenFrom(player, b);

    /// <summary>Whether caster i can curse building b now, and if not why.</summary>
    public CurseResult CanCurse(int i, Building b)
    {
        if (!CanCurseAtAll(i)) return CurseResult.NoCaster;
        if (!ReadyToCurse(i)) return CurseResult.NotReady;
        var rules = Rules.Curse;
        int player = U.Owner[i];
        if (_sim.Economy.Player(player).Mana < rules.Mana) return CurseResult.NoMana;
        if (!Curseable(player, b)) return CurseResult.NotRival;
        if (b.Cursed > 0) return CurseResult.Cursed;
        if (b.ColumnDistance(U.X[i].FloorToInt(), U.Z[i].FloorToInt()) > rules.Range) return CurseResult.TooFar;
        return CurseResult.Ok;
    }

    /// <summary>What a hit of <paramref name="damage"/> deals to building b: more while it is cursed.</summary>
    public int CursedDamage(Building b, int damage) =>
        b.Cursed > 0 ? damage + damage * Rules.Curse.More / 100 : damage;

    /// <summary>The ready caster among the units nearest the building curses it (see the top of this file).</summary>
    internal void Apply(CurseCommand c)
    {
        var b = _sim.Buildings.Get(c.Building);
        if (b == null) return;
        var u = U;
        int caster = -1, best = int.MaxValue;
        foreach (int i in _sim.OwnedUnits(c))
        {
            if (CanCurse(i, b) != CurseResult.Ok) continue;
            int d = b.ColumnDistance(u.X[i].FloorToInt(), u.Z[i].FloorToInt());
            if (d < best || d == best && u.Id[i] < u.Id[caster])
            {
                best = d;
                caster = i;
            }
        }
        if (caster < 0) return;
        var rules = Rules.Curse;
        b.Cursed = Math.Max(1, rules.Ticks);
        b.CursePlayer = c.PlayerId;
        _sim.Economy.SpendMana(c.PlayerId, rules.Mana);
        u.CurseWait[caster] = Math.Max(1, rules.WaitTicks);
        _sim.Events.BuildingAttacked(b, c.PlayerId); // its workers mending it stop of themselves (Repairable)
        CursesCast++;
    }

    /// <summary>Each tick, before the fighting: curses run out, and the casters' wait counts down.</summary>
    private void StepCurses()
    {
        foreach (var b in _sim.Buildings.All)
            if (b.Cursed > 0 && --b.Cursed == 0) b.CursePlayer = -1;
        var u = U;
        for (int i = 0; i < u.Count; i++)
            if (u.CurseWait[i] > 0) u.CurseWait[i]--;
    }

    private void HashCurses(Action<long> mix) => mix(CursesCast);
}
