using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>
/// The oozes' pools (a lair whose monster is an ooze, <see cref="UnitDef.Ooze"/>: the great oozes of the swamps; how they
/// split, swallow and burn is in <c>CombatSystem.Oozes.cs</c>). A pool raids as the gnolls' war camps do
/// (<c>MonsterSystem.Raids.cs</c>), creeping slowly at the nearest storage and eating through whatever stands in the way.
/// It is placed last of all (<see cref="PlaceOozes"/>), so every other lair is where it was before oozes came. The pieces
/// of an ooze that splits join its pool's pack, and its raid if it was on one (<see cref="Split"/>).
/// </summary>
public sealed partial class MonsterSystem
{
    /// <summary>
    /// The ooze <paramref name="ooze"/> (an id, just dead) split into <paramref name="pieces"/> (ids): they join the pack of
    /// its lair, and the raid it was on.
    /// </summary>
    internal void Split(int ooze, List<int> pieces)
    {
        foreach (var lair in _lairs)
        {
            if (!lair.PackIds.Contains(ooze)) continue;
            lair.PackIds.AddRange(pieces);
            if (lair.RaiderIds.Contains(ooze)) lair.RaiderIds.AddRange(pieces);
            return;
        }
    }
}
