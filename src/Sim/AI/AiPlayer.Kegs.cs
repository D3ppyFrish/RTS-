using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Goblin keg bombers at the smart levels (Easy and up). Holding the goblins' town, it hires keg bombers ahead of its
// other mercenaries while it knows of an enemy wall or gate (see KnowsWalls) and has fewer than KegsWanted; otherwise
// it leaves them be, since a bomber does nothing but blow up a building. A bomber is kept like a siege engine: never
// sent on a party or kept as a guard, always taken along by the next wave, and, once the wave is within SiegeReach of
// its target, sent at the nearest enemy gate within RamLook, else the nearest wall, else the target itself (see
// Bombard), with the wave's soldiers screening it.
public sealed partial class AiPlayer
{
    /// <summary>Keg bombers it keeps while it knows of an enemy wall or gate.</summary>
    public const int KegsWanted = 3;

    /// <summary>A unit that carries a powder keg (a goblin keg bomber).</summary>
    private static bool Bomber(UnitDef def) => def.Keg != null;

    /// <summary>Its keg bombers.</summary>
    public int Bombers(Simulation sim)
    {
        int n = 0;
        var u = sim.Units;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == Player && Bomber(sim.Content.Units[u.Def[i]])) n++;
        return n;
    }

    /// <summary>True if it wants another keg bomber: it knows of an enemy wall or gate and has fewer than <see cref="KegsWanted"/>.</summary>
    public bool WantsBomber(Simulation sim) => Smart && Bombers(sim) < KegsWanted && KnowsWalls(sim);
}
