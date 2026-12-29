using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Keeping casters (issue #729; see "Computer players" in docs/rules.md), from Easy up. Every faction but the Deepfolk starts
// with four casters (mages, or the faction's own: runesmiths, shadow casters, druids, enchanters, marsh shamans,
// gravecallers), but the smart levels never trained more once those fell: casters weigh little at the barracks, and Basic
// magic, which every caster needs to be trained, came late in the order or never. So their spells went with the starting
// casters, and the mana from their shrines, hearth-runes and wellsprings piled up with nobody to spend it.
//
// Now, once its casters have a use (the mana to cast, or a tech of theirs researched), a barracks of its keeps
// CastersWanted of them in the army: 2, and one more for every CasterSoldiers soldiers it has, up to 4. While it has fewer,
// a caster weighs CasterWeight at the barracks, enough to come next most times without filling the army with them. And
// with the mana in hand but fewer than SpellCasters of its casters left and no Basic magic to train more, Basic magic comes
// in out of turn, as the spells do (see SpellDue).
//
// From Normal up its casters in a fight also keep out of reach of the blades (CoverCasters): a caster with a rival melee
// fighter within CoverRadius columns steps back behind the nearest blade of its own between them, or straight away from it
// if there is none, CoverStep columns, at most once every CoverTicks. Ranged troops step back from blades on their own
// (skirmishing, CombatSystem.BattleSense.cs), but casters do not, and the casters went down first in every fight.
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
    /// How many casters of this type it wants in its army of <paramref name="soldiers"/>: none at Classic, with
    /// <see cref="KeepsCasters"/> off, for a hero or a caster it cannot train yet, or while they have no use (less than
    /// <see cref="SpellMana"/> mana and no tech of theirs researched); else <see cref="CastersLeast"/> and one more for every
    /// <see cref="CasterSoldiers"/> soldiers, up to <see cref="CastersMost"/>.
    /// </summary>
    public int CastersWanted(Simulation sim, UnitDef caster, int soldiers)
    {
        if (!Smart || !KeepsCasters || caster.Role != UnitRole.Caster || TrainedAlone(caster) || !sim.Economy.Unlocked(Player, caster)) return 0;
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

    /// <summary>How near (columns) a rival melee fighter comes before one of its casters steps back from it.</summary>
    public const int CoverRadius = 4;

    /// <summary>How far (columns) a caster steps back.</summary>
    public const int CoverStep = 5;

    /// <summary>A caster steps back at most once in this long (ticks).</summary>
    public const int CoverTicks = 3 * Tps;

    /// <summary>How far (columns) from a caster a blade of its own may stand to shelter it.</summary>
    public const int CoverShelter = 8;

    /// <summary>How many times its casters have stepped back out of reach of the blades.</summary>
    public int CasterCovers { get; private set; }

    // When each caster (by id) last stepped back.
    private readonly SortedDictionary<int, long> _covered = new();

    /// <summary>
    /// From Normal up: its casters among <paramref name="ids"/> with a rival melee fighter of <paramref name="enemies"/>
    /// within <see cref="CoverRadius"/> step back behind the nearest blade of their own (see the top of this file). Those it
    /// moves are added to <paramref name="moved"/>, so the fighting leaves them be.
    /// </summary>
    private void CoverCasters(Simulation sim, List<int> ids, List<int> enemies, List<int> moved, Action<Command> issue)
    {
        if (!Skilled || !KeepsCasters) return;
        var u = sim.Units;
        long tick = sim.Tick;
        foreach (int id in ids)
        {
            int i = u.IndexOf(id);
            if (i < 0 || u.Rout[i] > 0 || moved.Contains(id)) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (def.Role != UnitRole.Caster || def.Hero) continue;
            if (_covered.TryGetValue(id, out long last) && tick - last < CoverTicks) continue;
            int cx = u.X[i].FloorToInt(), cz = u.Z[i].FloorToInt();
            int foe = -1;
            long foeD = (long)CoverRadius * CoverRadius + 1;
            foreach (int e in enemies)
            {
                var ed = sim.Content.Units[u.Def[e]];
                if (ed.IsRanged || !ed.CanAttack || ed.BuildingsOnly || u.Rout[e] > 0 || ed.Role is UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler) continue;
                long d = Dist2(cx, cz, u.X[e].FloorToInt(), u.Z[e].FloorToInt());
                if (d < foeD) (foe, foeD) = (e, d);
            }
            if (foe < 0) continue;
            int fx = u.X[foe].FloorToInt(), fz = u.Z[foe].FloorToInt();
            // The nearest blade of its own, if one stands near: the caster goes behind it, away from the foe.
            int shelter = -1;
            long shelterD = (long)CoverShelter * CoverShelter + 1;
            foreach (int oid in ids)
            {
                int o = u.IndexOf(oid);
                if (o < 0 || o == i || u.Rout[o] > 0) continue;
                var od = sim.Content.Units[u.Def[o]];
                if (od.IsRanged || !od.CanAttack || od.Role is UnitRole.Caster or UnitRole.Siege or UnitRole.Sapper || od.Machine) continue;
                long d = Dist2(cx, cz, u.X[o].FloorToInt(), u.Z[o].FloorToInt());
                if (d < shelterD) (shelter, shelterD) = (o, d);
            }
            int ax = shelter >= 0 ? u.X[shelter].FloorToInt() : cx, az = shelter >= 0 ? u.Z[shelter].FloorToInt() : cz;
            long dx = ax - fx, dz = az - fz, len = Math.Max(1, IntMath.ISqrt(dx * dx + dz * dz));
            int step = shelter >= 0 ? CoverStep / 2 + 1 : CoverStep;
            int gx = Math.Clamp(ax + (int)(dx * step / len), 1, sim.World.SizeX - 2);
            int gz = Math.Clamp(az + (int)(dz * step / len), 1, sim.World.SizeZ - 2);
            _covered[id] = tick;
            moved.Add(id);
            issue(new MoveCommand(Player, new[] { id }, gx, gz));
            CasterCovers++;
        }
        if (_covered.Count > 64)
            foreach (int gone in new List<int>(_covered.Keys))
                if (!u.Exists(gone)) _covered.Remove(gone);
    }
}
