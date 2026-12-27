using System;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Heroes and colossi trained at a barracks or siege workshop (Clan Kage's master ninja, paid for in clan honour; the Reptilians' swamp king), at every
// level. Honour comes on its own as its waves kill rival workers and casters, its saboteurs sabotage and its scouts find
// rival town halls. It trains no such hero by the usual weights (see Train and Weight); instead, a barracks that can
// train one trains it as soon as the player has it unlocked, the honour (if any) and the goods for it and has none living
// or queued, before anything else there. The hero then fights in the army as any soldier does (and for itself, see
// hero tactics).
public sealed partial class AiPlayer
{
    /// <summary>
    /// The hero (or other unit costing honour) that barracks b should train now, if any: unlocked, a hero the player
    /// has none of (living or queued), with the honour (and mana) for it in hand and its goods affordable.
    /// </summary>
    private UnitDef? HonourHero(Simulation sim, Building b)
    {
        var econ = sim.Economy;
        bool honour = econ.HonourOf(Player) != null;
        foreach (string id in b.Def.Trains)
        {
            if (!sim.Content.TryGetUnit(id, out var d) || !TrainedAlone(d) || !econ.Unlocked(Player, d)) continue;
            if (d.Honour > 0 && !honour) continue;
            if (d.Colossus != null && Soldiers(sim).Count < ColossusArmy) continue; // a colossus goes with an army, not instead of one
            if (!econ.HasHonour(Player, d.Honour) || (d.OneOfAKind && econ.HeroTaken(Player, d)) || !Affordable(sim, d.Cost)
                || d.Mana > econ.Player(Player).Mana) continue; // the lich is raised for souls (mana) too
            return d;
        }
        return null;
    }

    /// <summary>Trains the hero costing honour at barracks b if it should (see <see cref="HonourHero"/>); true if it did.</summary>
    private bool TrainHonourHero(Simulation sim, Building b, Action<Command> issue)
    {
        if (HonourHero(sim, b) is not { } hero) return false;
        issue(new TrainCommand(Player, b.Id, hero.Id));
        if (Hard) Spend(hero.Cost);
        Note(sim, hero.Honour > 0 ? $"trains its {hero.Name.ToLowerInvariant()} for honour" : $"trains its {hero.Name.ToLowerInvariant()}");
        return true;
    }

    /// <summary>Soldiers it has before it trains its faction's colossus (see <see cref="HonourHero"/>).</summary>
    public const int ColossusArmy = 10;
    /// <summary>Soldiers it has before it holds back other training to save up for its colossus (see <see cref="SavingFor"/>): its army keeps growing until then.</summary>
    public const int ColossusSaving = 24;

    /// <summary>True for a unit it trains on its own (see <see cref="TrainHonourHero"/>), not by the usual weights: one costing honour, a hero or a colossus.</summary>
    private static bool TrainedAlone(UnitDef d) => d.Honour > 0 || d.OneOfAKind;

    // The colossus it is saving up for, worked out once a tick (see SavingFor).
    private long _savingTick = -1;
    private UnitDef? _saving;

    /// <summary>
    /// Its champion (a melee hero, one of a kind) once it is unlocked, it has none and a barracks of its own trains it; else its
    /// faction's colossus once it is unlocked, it has none (living or queued) and an army of <see cref="ColossusSaving"/>
    /// soldiers; while it cannot yet pay for it: it saves up for it (see <see cref="HeldBack"/>). Null otherwise.
    /// </summary>
    public UnitDef? SavingUpFor(Simulation sim) => SavingFor(sim);

    /// <summary>See <see cref="SavingUpFor"/>.</summary>
    private UnitDef? SavingFor(Simulation sim)
    {
        if (_savingTick == sim.Tick) return _saving;
        _savingTick = sim.Tick;
        _saving = null;
        var econ = sim.Economy;
        // Its champion first (a hero that fights hand to hand), once a barracks of its own can train it: soldiers and the
        // rest spent every log and sack as it came in, so many never had its goods in hand at once (issue #613).
        foreach (var d in sim.Content.Units)
        {
            if (!d.Hero || !d.OneOfAKind || d.Colossus != null || d.Honour > 0 || !LeadsWaveDef(d) || !econ.Unlocked(Player, d)
                || econ.HeroTaken(Player, d) || !CanTrainAt(sim, d)) continue;
            if (Affordable(sim, d.Cost) && d.Mana <= econ.Player(Player).Mana) continue; // it can pay: trained when the barracks next looks
            _saving = d;
            return _saving;
        }
        foreach (var d in sim.Content.Units)
        {
            if (d.Colossus == null || !econ.Unlocked(Player, d) || econ.HeroTaken(Player, d)) continue;
            if (Affordable(sim, d.Cost) && d.Mana <= econ.Player(Player).Mana) break; // it can pay: nothing to save
            if (Soldiers(sim).Count >= ColossusSaving) _saving = d;
            break;
        }
        return _saving;
    }

    /// <summary>True if a finished barracks (or other building) of its own trains unit type d.</summary>
    private bool CanTrainAt(Simulation sim, UnitDef d)
    {
        foreach (var b in sim.Buildings.All)
            if (b.Owner == Player && b.Active && Array.IndexOf(b.Def.Trains, d.Id) >= 0) return true;
        return false;
    }

    /// <summary>
    /// True for a unit it does not train while it saves up for its colossus (<see cref="SavingFor"/>): one that would spend
    /// a good (or mana) the colossus still needs more of. Without this its iron, mana and food all went on soldiers and no
    /// computer player ever had enough in hand at once for a colossus.
    /// </summary>
    private bool HeldBack(Simulation sim, UnitDef d)
    {
        if (SavingFor(sim) is not { } saving || d == saving) return false;
        var econ = sim.Economy;
        if (d.Mana > 0 && saving.Mana > econ.Player(Player).Mana) return true;
        var stock = econ.Stockpile(Player);
        foreach (var c in d.Cost)
            foreach (var need in saving.Cost)
                if (need.Good == c.Good && stock[(int)c.Good] < need.Amount) return true;
        return false;
    }
}
