using System;
using Rts.Sim.Content;

namespace Rts.Sim.AI;

// Survival's boons (World/SurvivalSystem.Boons.cs): a computer survivor picks one of those dealt a second after they are
// dealt, the kind it likes best: what keeps its army standing and its town whole before what pays, and the Gilded
// horde's gamble last.
public sealed partial class AiPlayer
{
    private static readonly SurvivalBoonKind[] BoonLiking =
    {
        SurvivalBoonKind.Storm, SurvivalBoonKind.Muster, SurvivalBoonKind.Grave, SurvivalBoonKind.BloodOath, SurvivalBoonKind.Headsman,
        SurvivalBoonKind.Turncoat, SurvivalBoonKind.Bulwark, SurvivalBoonKind.Burst, SurvivalBoonKind.Hearth, SurvivalBoonKind.Bounty,
        SurvivalBoonKind.Respite, SurvivalBoonKind.Greed,
    };

    /// <summary>The boon it takes of those dealt (by its index in the data), or -1 for none dealt.</summary>
    public static int LikedBoon(Simulation sim)
    {
        int best = -1, rank = int.MaxValue;
        foreach (var b in sim.Waves.Offer)
        {
            int r = Array.IndexOf(BoonLiking, b.Kind) * 4 + Math.Min(3, sim.Waves.Sum(b.Kind, _ => 1)); // a new kind first
            if (r < rank) (rank, best) = (r, b.Index);
        }
        return best;
    }

    private void PickBoon(Simulation sim, Action<Command> issue)
    {
        if (sim.Survival != Player || sim.Waves.Offer.Count == 0 || (sim.Tick + Player) % Simulation.TicksPerSecond != 0) return;
        int boon = LikedBoon(sim);
        if (boon >= 0) issue(new PickBoonCommand(Player, boon));
    }
}
