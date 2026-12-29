using System;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Keeping casters (issue #729; see "Computer players" in docs/rules.md), from Easy up. Every faction but the Deepfolk starts
// with four casters (mages, or the faction's own: runesmiths, shadow casters, druids, enchanters, marsh shamans,
// gravecallers), but the smart levels never trained more once those fell: casters weigh little at the barracks, and Basic
// magic, which every caster needs to be trained, came late in the order or never. So their spells went with the starting
// casters, and the mana from their shrines, hearth-runes and wellsprings piled up with nobody to spend it.
//
// Now, once its casters have a use (the mana to cast, or a tech of theirs researched), a barracks of its keeps
// CastersWanted of them in the army: 2, and one more for every CasterSoldiers soldiers past twice that, up to 4. While it has fewer,
// a caster weighs CasterWeight at the barracks, enough to come next most times, but only once every CasterRetrainTicks. And
// with the mana in hand but fewer than SpellCasters of its casters left and no Basic magic to train more, Basic magic comes
// in out of turn, as the spells do (see SpellDue).
public sealed partial class AiPlayer
{
    /// <summary>
    /// True (the default): from Easy up it keeps casters in its army and retrains them as they fall (see
    /// <see cref="CastersWanted"/>). False plays as before issue #729, to measure the two against each other.
    /// </summary>
    public bool KeepsCasters { get; set; } = true;

    /// <summary>The fewest and the most casters it keeps in its army once they have a use.</summary>
    public const int CastersLeast = 2, CastersMost = 4;

    /// <summary>It keeps one caster more for every this many soldiers (counting the casters), between <see cref="CastersLeast"/> and <see cref="CastersMost"/>.</summary>
    public const int CasterSoldiers = 8;

    /// <summary>A caster's weight at the barracks while it has fewer than it wants (see <see cref="SmartTrain"/>).</summary>
    public const int CasterWeight = 48;

    /// <summary>
    /// After it trains a caster, this long (ticks) before a caster weighs <see cref="CasterWeight"/> again: where its casters
    /// kept falling, retraining each at once fielded up to twice as many as before and took the push out of its waves, so
    /// fewer matches between computer players ended.
    /// </summary>
    public const int CasterRetrainTicks = 90 * Tps;

    // The tick from which a caster weighs CasterWeight again (see CasterRetrainTicks).
    private long _casterRetrain;

    /// <summary>True if a caster of this type weighs <see cref="CasterWeight"/> at its barracks now: it wants more of them and has not trained one lately.</summary>
    private bool CasterShort(Simulation sim, UnitDef def, int[] mine) =>
        sim.Tick >= _casterRetrain && KeptCaster(sim, def) && SpellCastersOf(sim) < CastersWanted(sim, def, SoldiersIn(mine));

    /// <summary>
    /// True if this is one of the casters it keeps: one its faction starts with (mages, or the faction's own). Healers
    /// share the caster role but cast no spells, and are weighed as before.
    /// </summary>
    private bool KeptCaster(Simulation sim, UnitDef def)
    {
        if (def.Role != UnitRole.Caster) return false;
        foreach (var d in sim.Economy.Faction(Player).StartUnits)
            if (d == def) return true;
        return false;
    }

    /// <summary>Its casters of the kinds it keeps (see <see cref="KeptCaster"/>), with those queued at its barracks.</summary>
    private int SpellCastersOf(Simulation sim)
    {
        int n = 0;
        var u = sim.Units;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == Player && u.Town[i] == 0 && KeptCaster(sim, sim.Content.Units[u.Def[i]])) n++;
        foreach (var b in sim.Buildings.All)
        {
            if (b.Owner != Player || b.Def.Kind != BuildingKind.Barracks) continue;
            foreach (int q in b.Queue)
                if (KeptCaster(sim, sim.Content.Units[q])) n++;
        }
        return n;
    }

    /// <summary>Notes that it has trained a caster (see <see cref="CasterRetrainTicks"/>).</summary>
    private void TrainedCaster(Simulation sim, UnitDef def)
    {
        if (KeptCaster(sim, def)) _casterRetrain = sim.Tick + CasterRetrainTicks;
    }

    /// <summary>
    /// How many casters of this type it wants in its army of <paramref name="soldiers"/>: none at Classic, with
    /// <see cref="KeepsCasters"/> off, for a hero or a caster it cannot train yet, or while they have no use (less than
    /// <see cref="SpellMana"/> mana and no tech of theirs researched); else <see cref="CastersLeast"/> and one more for every
    /// <see cref="CasterSoldiers"/> soldiers, up to <see cref="CastersMost"/>.
    /// </summary>
    public int CastersWanted(Simulation sim, UnitDef caster, int soldiers)
    {
        if (!Smart || !KeepsCasters || !KeptCaster(sim, caster) || TrainedAlone(caster) || !sim.Economy.Unlocked(Player, caster)) return 0;
        if (!CastersUsed(sim, caster)) return 0;
        return Math.Clamp(CastersLeast + (soldiers - CastersLeast * CasterSoldiers) / CasterSoldiers, CastersLeast, CastersMost);
    }

    /// <summary>True if its casters of this type have a use: the mana for a spell, or a tech of theirs it has researched.</summary>
    private bool CastersUsed(Simulation sim, UnitDef caster)
    {
        var econ = sim.Economy;
        if (econ.Player(Player).Mana >= SpellMana) return true;
        foreach (var tech in sim.Content.Techs)
        {
            if (tech.Faction != null && tech.Faction != econ.Faction(Player)) continue;
            foreach (var e in tech.Effects)
                if (e.Unit == caster && econ.HasTech(Player, tech)) return true;
        }
        return false;
    }

    /// <summary>
    /// The tech to research next, out of turn, so that it can train casters again: the first on the way to what its
    /// faction's starting caster needs (Basic magic), once it has fewer than <see cref="SpellCasters"/> of them left and
    /// <see cref="SpellMana"/> mana in hand (or a caster art of theirs to learn, see <see cref="CasterArts"/>). Null for none.
    /// </summary>
    private string? CasterTechDue(Simulation sim)
    {
        if (!KeepsCasters) return null;
        var econ = sim.Economy;
        var faction = econ.Faction(Player);
        foreach (var d in faction.StartUnits)
        {
            if (d.Role != UnitRole.Caster || d.Requires.Count == 0 || econ.Unlocked(Player, d)) continue;
            if (econ.Player(Player).Mana < SpellMana && !TaughtArt(sim, d)) continue;
            int n = 0;
            var u = sim.Units;
            for (int i = 0; i < u.Count && n < SpellCasters; i++)
                if (u.Owner[i] == Player && u.Hp[i] > 0 && sim.Content.Units[u.Def[i]] == d) n++;
            if (n >= SpellCasters) continue;
            foreach (var need in d.Requires)
                if (!econ.HasTech(Player, need) && NextOnTheWay(sim, need, 0) is { } next) return next.Id;
        }
        return null;
    }

    /// <summary>True if one of <see cref="CasterArts"/> of its faction, not yet researched, teaches this caster.</summary>
    private bool TaughtArt(Simulation sim, UnitDef caster)
    {
        var econ = sim.Economy;
        foreach (string id in CasterArts)
        {
            if (!sim.Content.TryGetTech(id, out var tech) || econ.HasTech(Player, tech)) continue;
            if (tech.Faction != null && tech.Faction != econ.Faction(Player)) continue;
            foreach (var e in tech.Effects)
                if (e.Unit == caster) return true;
        }
        return false;
    }
}
