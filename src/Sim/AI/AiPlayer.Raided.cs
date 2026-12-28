using System;
using System.Collections.Generic;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Raided by monsters (the gnolls' war camps, see "raid" on a lair and MonsterSystem.Raids.cs), at every level. The
// raiders a camp sends at its storehouses are enemies to it like a rival's soldiers: its defence meets them by its
// buildings (NearestEnemy, and Threat for Hard) and takes back what they carry. A camp that has raided it is known to
// it from then on, wherever it lies (the raiders' trail leads home), and its hunting parties go for that camp before
// any other lair it can beat (AiPlayer.Hunt.cs), so the raids stop and the hoard comes back. Other monsters stay
// neutral to it, as before: only those out raiding it now count.
//
// A big raid (one worth a starting army or more: a warlord's warband hunting it above all) is a force to reckon with,
// not a few raiders. While one is out against it Hard keeps soldiers at home worth RaidGuardPercent of the raiders
// whenever a party or a wave would leave (HomeGuardPercent), and its defence waits for the whole of it in line by the
// town hall, however few of the raiders are in sight yet (Defend). Before this a warlord who goes for whoever walks
// alone took its foray, its hunting party, the two armies of its attack on the road and the soldiers sent after them a
// few at a time, and then its town with the handful left there: 81 soldiers in eight minutes, for none of his. A few
// gnolls at a storehouse are met as before.
public sealed partial class AiPlayer
{
    /// <summary>
    /// Hard: the soldiers a party or a wave leaves at home while a big raid is out against it (see <see cref="BigRaid"/>)
    /// are worth at least this share (percent) of the raiders (and never fewer than the usual guard).
    /// </summary>
    public const int RaidGuardPercent = 150;

    // The monsters out raiding it now, by id, sorted; refreshed at the start of every Think.
    private readonly List<int> _raiders = new();

    // What the monsters out raiding it now are worth together (those that fight).
    private long _raidPower;

    /// <summary>What the monsters out raiding it now are worth together (see <see cref="Power"/>).</summary>
    public long RaidPower => _raidPower;

    /// <summary>True while the monsters out raiding it are a force to reckon with: worth what it started with, or more.</summary>
    public bool BigRaid => _raidPower > 0 && _raidPower >= _startPower;

    /// <summary>
    /// The share (percent) of the soldiers in <paramref name="home"/> that it takes to be worth
    /// <see cref="RaidGuardPercent"/> of a big raid out against it now: 0 with none out, 100 if all of them are not enough.
    /// </summary>
    private int RaidGuardShare(Simulation sim, List<int> home)
    {
        if (!BigRaid || home.Count == 0) return 0;
        long mine = PowerOf(sim, home);
        return mine <= 0 ? 100 : (int)Math.Min(100, (_raidPower * RaidGuardPercent + mine - 1) / mine);
    }

    // The lairs that have sent a raid at it, by id, in the order they first did.
    private readonly List<int> _raidedBy = new();

    /// <summary>The lairs that have raided it (by id), in the order they first did; its hunting parties go for these first.</summary>
    public IReadOnlyList<int> RaidedBy => _raidedBy;

    /// <summary>Refreshes the raiders out against it, and notes any lair raiding it for the first time.</summary>
    private void SeeRaiders(Simulation sim)
    {
        _raiders.Clear();
        foreach (var lair in sim.Monsters.Lairs)
        {
            // A necromancer's dead marching on it count as raiders too, and his lair is hunted first (MonsterSystem.Necromancers.cs).
            bool marching = lair.MarchPlayer == Player && lair.Marching.Count > 0;
            // A warlord out hunting it, and his warband, count as raiders too, and his camp is hunted first (MonsterSystem.Warlord.cs).
            // Only while he is out hunting it: fleeing or going home he is no raid to hold its soldiers back for (AiPlayer.Warlord.cs).
            bool hunted = HuntedBy(lair);
            // A witch coven brewing a curse on it, or whose curse lies on its town, is hunted first: breaking the ritual or
            // killing the witches lifts it (MonsterSystem.Covens.cs). Its witches stay at their cauldron, so none count as raiders.
            if ((sim.Monsters.BrewsAgainst(lair, Player) || sim.Monsters.CursesTownOf(lair, Player)) && !_raidedBy.Contains(lair.Id))
            {
                _raidedBy.Add(lair.Id);
                Note(sim, $"is cursed by the {lair.Monster.Name} coven at {lair.X},{lair.Z}");
            }
            if ((lair.RaidPlayer != Player || lair.Raiders.Count == 0) && !marching && !hunted) continue;
            if (hunted)
            {
                _raiders.AddRange(lair.Pack);
                _raiders.AddRange(lair.Band);
            }
            else if (lair.Monster.Lair?.Guise != null)
            {
                // A skinchanger in disguise looks like one of its own workers: only one unmasked is a raider to it.
                int had = _raiders.Count;
                foreach (int id in lair.Raiders)
                    if (sim.Units.IndexOf(id) is var at && at >= 0 && sim.Units.Guise[at] == 0) _raiders.Add(id);
                if (_raiders.Count == had) continue; // none unmasked: it knows of no raid
            }
            else _raiders.AddRange(marching ? lair.Marching : lair.Raiders);
            // A camp that raids from under the ground (the rockmaws, MonsterSystem.Burrows.cs): the storage it comes for
            // wants a listening post by it, to drive the burrowers up before they burst (AiPlayer.Listening.cs).
            if (lair.Monster.Lair?.Burrow != null && lair.RaidPlayer == Player && lair.RaidTarget != 0
                && sim.Buildings.Get(lair.RaidTarget) is { } raided && raided.Owner == Player)
                _burrowedAt = raided.Id;
            if (!_raidedBy.Contains(lair.Id))
            {
                _raidedBy.Add(lair.Id);
                Note(sim, $"is raided by the {lair.Monster.Name} camp at {lair.X},{lair.Z}");
            }
        }
        // In Survival every wave of the wild is out to raze its town (World/SurvivalSystem.cs): its monsters are raiders too,
        // met by the defence like any other (they come from no lair to hunt).
        if (sim.Survival == Player)
            foreach (var wave in sim.Waves.Out) _raiders.AddRange(wave.Monsters);
        if (_raiders.Count > 1) _raiders.Sort();
        _raidPower = 0;
        foreach (int id in _raiders)
        {
            int i = sim.Units.IndexOf(id);
            if (i < 0) continue;
            var def = sim.Content.Units[sim.Units.Def[i]];
            if (def.CanAttack) _raidPower += Power(def, sim.Units.Hp[i]);
        }
    }

    /// <summary>True if unit i is a monster out raiding it now (see <see cref="SeeRaiders"/>).</summary>
    private bool RaidingUs(Simulation sim, int i) =>
        _raiders.Count > 0 && sim.Units.Owner[i] == Simulation.WildPlayer && _raiders.BinarySearch(sim.Units.Id[i]) >= 0;

    /// <summary>True if unit i is one it fights by its town: a rival's, or a monster out raiding it.</summary>
    private bool RaidFoe(Simulation sim, int i) => Rival(sim.Units.Owner[i]) || RaidingUs(sim, i);

    /// <summary>True if a witch coven is brewing a curse on it now (see <c>MonsterSystem.Covens.cs</c>).</summary>
    private bool Brewed(Simulation sim)
    {
        foreach (var lair in sim.Monsters.Lairs)
            if (sim.Monsters.BrewsAgainst(lair, Player)) return true;
        return false;
    }

    /// <summary>True if the lair has raided it and still stands (see <see cref="RaidedBy"/>).</summary>
    private bool Raider(Lair lair) => !lair.Cleared && _raidedBy.Contains(lair.Id);
}
