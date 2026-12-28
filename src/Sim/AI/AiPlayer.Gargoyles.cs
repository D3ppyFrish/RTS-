using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Computer players and gargoyle roosts (see MonsterSystem.Gargoyles.cs).
// - A roost is stone by day and hunts by night: a hunting party goes for one only by day, and leaves it before nightfall
//   (an hour before dusk, RoostLeaveMinute), so that it never meets the whole roost awake on its own ground.
// - By day its soldiers walk up to the statues; coming that close cracks the roost awake, and the fight is on the
//   party's terms (the gargoyles are slow to crack, and the plain attack-move does not strike at stone, see
//   CombatSystem.FindTarget). At night the town's defence deals with gargoyles out hunting as with any raider.
public sealed partial class AiPlayer
{
    /// <summary>The minute of the day (18:30) after which a hunting party keeps away from a gargoyle roost until morning.</summary>
    public const int RoostLeaveMinute = 18 * 60 + 30;

    /// <summary>True if the lair is a gargoyle roost that is, or will soon be, awake for the night.</summary>
    private static bool RoostAwake(Simulation sim, Lair lair) =>
        lair.Monster.Stone != null && sim.DayNight
        && (sim.Conditions.Part != DayPart.Day || sim.Conditions.Minute >= RoostLeaveMinute);
}
