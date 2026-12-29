using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>What an army (or a computer player's wave) does about a toll town on its way (see <see cref="ArmySystem.ChooseToll"/>).</summary>
public enum TollChoice : byte
{
    /// <summary>Nothing to choose: no toll town on the way, or its own (or an ally's, paid as it goes) bridge.</summary>
    None,
    /// <summary>It marches on and pays the toll as each soldier comes onto the toll ground.</summary>
    Pay,
    /// <summary>It storms the town: breaks its standing stone and takes the bridge, then marches on free.</summary>
    Fight,
    /// <summary>It marches round the toll ground, as round a lair (see <see cref="ArmySystem.Perils"/>).</summary>
    GoRound,
}

/// <summary>
/// Pay, fight or go round (see "Armies at the troll bridge" in docs/rules.md): an army on the march that comes within
/// <see cref="TollWatch"/> columns of a toll town's ground on its way (the straight way to where it is going passes within
/// it, or it is already by it) chooses once what to do about it (<see cref="ChooseToll"/>), and keeps that choice for the rest of its march:
/// <list type="bullet">
/// <item><b>Fight</b> when it is strong enough to take the town (<see cref="FightOdds"/> times the guards, reckoned as hit
/// points times blows a second; trolls healing out of the daylight count twice over unless the army brings fire): it breaks
/// the standing stone, lighting firebrands first for those who can carry one if the trolls heal (one wood each), and once
/// the town is its player's, marches on free, the toll now coming to them.</item>
/// <item><b>Pay</b> when the toll for every soldier of it is no more than a <see cref="PayShare"/>th of its player's gold,
/// and it is not at feud with the town: it marches on and the toll is taken as it goes.</item>
/// <item><b>Go round</b> otherwise: the toll ground becomes one of its player's dangers (<see cref="Perils"/>) for
/// <see cref="ShunSeconds"/>, so this army and the rest plan their way round it.</item>
/// </list>
/// A bridge its player holds costs nothing; one an ally holds is paid for (or gone round), never fought. The computer
/// players' waves choose the same way (AiPlayer.Tolls.cs). The choice is part of the state hash.
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>How far (columns) beyond the edge of a toll town's danger an army on its way there chooses.</summary>
    public const int TollWatch = 24;
    /// <summary>It fights when its strength is this many times the guards'.</summary>
    public const int FightOdds = 3;
    /// <summary>It pays when the whole toll is no more than its player's gold over this.</summary>
    public const int PayShare = 4;
    /// <summary>Seconds the toll ground stays a danger to a player once one of their armies chose to go round.</summary>
    public const int ShunSeconds = 300;

    // The toll towns players' armies chose to go round, and until when (tick): (owner, town id, until), in the order chosen.
    private readonly List<(int Owner, int Town, long Until)> _shun = new();

    /// <summary>Times its player's armies chose each way (pay, fight, go round) at a toll town, since the match began.</summary>
    public int TollsPaid { get; private set; }
    public int TollsFought { get; private set; }
    public int TollsGoneRound { get; private set; }

    /// <summary>
    /// The danger round a toll town's ground: from the middle of its square and bridge, out past both, its guards' reach and
    /// <see cref="PerilMargin"/>.
    /// </summary>
    public static Peril TollPeril(CityState town)
    {
        int x0 = town.X, z0 = town.Z, x1 = town.X, z1 = town.Z;
        if (town.HasBridge)
        {
            x0 = Math.Min(x0, town.BridgeX0); z0 = Math.Min(z0, town.BridgeZ0);
            x1 = Math.Max(x1, town.BridgeX1); z1 = Math.Max(z1, town.BridgeZ1);
        }
        int half = (Math.Max(x1 - x0, z1 - z0) + 1) / 2;
        return new Peril((x0 + x1) / 2, (z0 + z1) / 2, half + CityStateSystem.TownRadius + town.Def.GuardReach + PerilMargin);
    }

    /// <summary>True if the player chose to go round the town lately (its ground is one of their dangers).</summary>
    public bool Shuns(int player, CityState town)
    {
        foreach (var s in _shun)
            if (s.Owner == player && s.Town == town.Id && s.Until > _sim.Tick) return true;
        return false;
    }

    /// <summary>
    /// The toll town (not the player's own) that a march from (fx, fz) to (tx, tz) comes to next, within
    /// <see cref="TollWatch"/> of its danger's edge: one whose danger the straight way passes within, or that the march stands
    /// by already; the nearest such. Null for none (or with the goal itself inside it).
    /// </summary>
    public CityState? TollAhead(int player, int fx, int fz, int tx, int tz)
    {
        CityState? best = null;
        long bestD = long.MaxValue;
        foreach (var town in _sim.Cities.Towns)
        {
            if (!town.Toll || town.Holder == player) continue;
            var p = TollPeril(town);
            if (!Far(tx, tz, p.X, p.Z, p.R)) continue; // going there
            long d = Dist2(fx, fz, p.X, p.Z);
            if (d > (long)(p.R + TollWatch) * (p.R + TollWatch)) continue;
            bool by = Math.Min(town.ColumnDistance(fx, fz), town.BridgeDistance(fx, fz)) <= town.Def.GuardReach + 6;
            if (!by && !Crosses(fx, fz, tx, tz, p)) continue;
            if (d >= bestD) continue;
            (best, bestD) = (town, d);
        }
        return best;
    }

    /// <summary>
    /// What the player's units (indexes) should do about the toll town on their way (see the class notes): fight it when
    /// strong enough, pay when the gold allows and there is no feud, otherwise go round.
    /// </summary>
    public TollChoice ChooseToll(int player, IReadOnlyList<int> units, CityState town)
    {
        if (!town.Toll || town.Holder == player || units.Count == 0) return TollChoice.None;
        var u = U;
        bool ally = town.Holder >= 0 && !_sim.Truces.Hostile(player, town.Holder);
        int gold = _sim.Economy.Stock(player, Good.Gold);
        int toll = units.Count * town.Def.TollGold;
        bool feud = town.FeudWith(player) > 0;
        if (ally) return toll * PayShare <= gold ? TollChoice.Pay : TollChoice.GoRound;

        long hp = 0, blows = 0;
        bool fire = false;
        int bearers = 0;
        foreach (int i in units)
        {
            if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0) continue;
            var def = _sim.Content.Units[u.Def[i]];
            if (def.Damage <= 0) continue;
            hp += u.Hp[i];
            blows += BlowsOf(def);
            if (CombatSystem.Sears(def)) fire = true;
            if (CombatSystem.CanBearBrand(def)) bearers++;
        }
        if (!fire && bearers > 0 && _sim.Fire.CanKindle && _sim.Economy.Stock(player, Good.Wood) >= bearers * CombatSystem.BrandWood) fire = true;

        long ghp = 0, gblows = 0;
        bool heals = false;
        foreach (int id in town.Guards)
        {
            int g = u.IndexOf(id);
            if (g < 0) continue;
            var def = _sim.Content.Units[u.Def[g]];
            ghp += u.Hp[g];
            gblows += BlowsOf(def);
            if (def.Regen > 0 && (!def.NightRegen || !_sim.Conditions.InDaylight(u.X[g].FloorToInt(), u.Y[g], u.Z[g].FloorToInt()))) heals = true;
        }
        if (heals && !fire) ghp *= 2;
        if (hp * blows >= FightOdds * ghp * gblows) return TollChoice.Fight;
        if (!feud && toll * PayShare <= gold) return TollChoice.Pay;
        return TollChoice.GoRound;
    }

    /// <summary>A unit's blows a second, in hundredths of damage: its damage over its time between blows.</summary>
    private static long BlowsOf(UnitDef def) => (long)def.Damage * Tps * 100 / Math.Max(1, def.AttackTicks);

    /// <summary>
    /// Once a second for an army on the march: the toll town on its way and its choice about it (see the class notes). True
    /// while it is storming the town (its soldiers have their orders for it), so its goal waits.
    /// </summary>
    private bool TollStep(Army a, List<int> fit, List<int> body, bool fresh)
    {
        _shun.RemoveAll(s => s.Until <= _sim.Tick);
        if (a.State != ArmyState.Advancing || a.Goal is ArmyGoal.None or ArmyGoal.DefendTowns)
        {
            a.TollTown = 0;
            return false;
        }
        var (tx, tz) = a.Goal == ArmyGoal.Hold || a.Goal == ArmyGoal.Ambush ? (a.StandX, a.StandZ) : (a.X, a.Z);
        // Storming a town keeps it the town on its way until it is taken.
        CityState? town = a.Toll == TollChoice.Fight && a.TollTown != 0 ? _sim.Cities.Get(a.TollTown) : null;
        town ??= TollAhead(a.Owner, a.PosX, a.PosZ, tx, tz);
        // No toll town ahead: the last one it chose about is remembered for the rest of this march, so an army whose way
        // wavers round the town's edge (or that comes back by it) keeps its choice and does not announce it again.
        if (town == null) return false;
        if (a.TollTown != town.Id)
        {
            a.TollTown = town.Id;
            a.TollLit = false;
            a.Toll = ChooseToll(a.Owner, fit, town);
            switch (a.Toll)
            {
                case TollChoice.Pay: TollsPaid++; break;
                case TollChoice.Fight: TollsFought++; break;
                case TollChoice.GoRound:
                    TollsGoneRound++;
                    if (!Shuns(a.Owner, town)) _shun.Add((a.Owner, town.Id, _sim.Tick + ShunSeconds * Tps)); // planned round from here on
                    a.Fresh = true; // every soldier's march planned again, round it
                    break;
            }
            if (a.Toll != TollChoice.None) _sim.Events.ArmyToll(a, town, a.Toll, fit.Count * town.Def.TollGold);
        }
        if (a.Toll != TollChoice.Fight) return false;
        if (town.Holder == a.Owner || _sim.Cities.Totem(town) is not { } totem)
        {
            // Taken (or its stone down and not yet up again): on with its goal, free.
            a.Toll = TollChoice.None;
            a.Fresh = true;
            return false;
        }
        var u = U;
        if (!a.TollLit)
        {
            a.TollLit = true;
            bool heals = false;
            foreach (int id in town.Guards)
                if (u.IndexOf(id) is var g && g >= 0 && _sim.Content.Units[u.Def[g]] is { Regen: > 0, SearTicks: > 0 }) heals = true;
            if (heals)
            {
                var brands = new List<int>();
                foreach (int i in fit)
                    if (CombatSystem.CanBearBrand(_sim.Content.Units[u.Def[i]]) && !_sim.Combat.Brand(i)) brands.Add(i);
                if (brands.Count > 0) Issue(new FirebrandCommand(a.Owner, Ids(brands)));
            }
        }
        var go = new List<int>();
        foreach (int i in fit)
            if (fresh || Idle(i) || u.TargetBuilding[i] != totem.Id && u.Target[i] == 0) go.Add(i);
        if (go.Count > 0) Issue(new AttackBuildingCommand(a.Owner, Ids(go), totem.Id));
        return true;
    }

    /// <summary>The toll grounds the player chose to go round, as dangers (see <see cref="Perils"/>).</summary>
    private void AddShunned(int player, List<Peril> list)
    {
        foreach (var s in _shun)
            if (s.Owner == player && s.Until > _sim.Tick && _sim.Cities.Get(s.Town) is { } town) list.Add(TollPeril(town));
    }

    private void MixTolls(Action<long> mix)
    {
        mix(_shun.Count);
        foreach (var s in _shun) { mix(s.Owner); mix(s.Town); mix(s.Until); }
        foreach (var a in _armies) { mix(a.TollTown); mix((int)a.Toll); mix(a.TollLit ? 1 : 0); }
        mix(TollsPaid); mix(TollsFought); mix(TollsGoneRound);
    }
}
