using System;
using System.Collections.Generic;

namespace Rts.Sim.AI;

// Mana to spare (issue #734), at every level. Clan Kage and the Fey banked 600 to 900 mana a match: their casters' spells
// waited for a fight shaped just right. With at least RichMana in hand a player is "rich" in mana, and its casters spend
// it more freely:
// - a pall of darkness goes on a single rival shooter, or on a crowd of RichDarkCrowd rival soldiers of any kind (it counts
//   as shadow, so the clan fights there as at night);
// - a curse goes on a rival building with even one of its fighters at it;
// - an enchanted sleep catches RichSleepLeast rival soldiers rather than SleepLeast;
// - an enchanter weaves its illusions with a rival soldier within RichGlamourClose columns rather than GlamourClose;
// - a caster with a target for its spell a little out of range (CastStep columns past it) steps up to the edge of its
//   range, at most once every CastStepTicks, as enchanters already did for a sleep;
// - at the smart levels' barracks, a unit paid in mana (the Fey's wisps, sprites and wild huntsmen; not casters, which it
//   keeps a set number of) weighs RichManaPercent.
public sealed partial class AiPlayer
{
    /// <summary>
    /// True (the default): with <see cref="RichMana"/> in hand its casters spend mana more freely (see the top of this file).
    /// False plays as before issue #734, to measure the two against each other.
    /// </summary>
    public bool SpendsSpareMana { get; set; } = true;

    /// <summary>Mana in hand from which it counts as rich in mana.</summary>
    public const int RichMana = 250;

    /// <summary>Fewest rival soldiers of any kind a pall must catch, rich in mana, when it catches no shooter.</summary>
    public const int RichDarkCrowd = 3;

    /// <summary>Fewest rival soldiers a sleep must catch, rich in mana.</summary>
    public const int RichSleepLeast = 2;

    /// <summary>A ready enchanter, rich in mana, weaves its illusions with a rival soldier this close (columns).</summary>
    public const int RichGlamourClose = 16;

    /// <summary>The weight at the barracks of a unit paid in mana while rich in mana (percent).</summary>
    public const int RichManaPercent = 150;

    /// <summary>Columns past its range a ready caster, rich in mana, looks for a target to step up to.</summary>
    public const int CastStep = 12, CastStepTicks = 3 * Tps;
    private readonly SortedDictionary<int, long> _castStep = new();

    /// <summary>Times its casters stepped up to cast a pall or a curse (see <see cref="SleepSteps"/> for sleeps).</summary>
    public int CastSteps { get; private set; }

    /// <summary>Weavings of illusions its enchanters made.</summary>
    public int GlamoursCast { get; private set; }

    /// <summary>True if it has mana to spare (see the top of this file), what it keeps back for its grand spell aside (AiPlayer.GrandSpells.cs).</summary>
    /// <summary>True if it has mana to spare now (for tests).</summary>
    public bool ManaToSpare(Simulation sim) => ManaRich(sim);

    private bool ManaRich(Simulation sim) => SpendsSpareMana && sim.Economy.Player(Player).Mana - GrandReserve(sim) >= RichMana;

    /// <summary>True while caster <paramref name="id"/> is stepping up to cast a pall or a curse: no other errand takes it off it.</summary>
    private bool SteppingToCast(Simulation sim, int id) => _castStep.TryGetValue(id, out long at) && sim.Tick - at < CastStepTicks;

    /// <summary>
    /// Has caster i, whose spell reaches <paramref name="range"/> columns, step up towards (tx, tz) to within its range
    /// less 2, unless it stepped up within <see cref="CastStepTicks"/>; true if it did.
    /// </summary>
    private bool StepUpToCast(Simulation sim, int i, int range, int tx, int tz, Action<Command> issue)
    {
        var u = sim.Units;
        if (sim.Tick - _castStep.GetValueOrDefault(u.Id[i], long.MinValue / 2) < CastStepTicks) return false;
        _castStep[u.Id[i]] = sim.Tick;
        int cx = u.X[i].FloorToInt(), cz = u.Z[i].FloorToInt();
        long dx = cx - tx, dz = cz - tz, d = Math.Max(1, IntMath.ISqrt(dx * dx + dz * dz));
        int keep = Math.Max(1, range - 2);
        issue(new MoveCommand(Player, new[] { u.Id[i] }, tx + (int)(dx * keep / d), tz + (int)(dz * keep / d)));
        CastSteps++;
        return true;
    }
}
