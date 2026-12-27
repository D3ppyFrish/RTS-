namespace Rts.Sim.Units;

/// <summary>
/// Riders on rough ground (see "Terrain" under Combat in docs/rules.md): a horse needs open ground to fight from. A rider
/// (the cavalry role, not a flyer) standing on rough ground (<see cref="RoughAt"/>: with its feet in water, or on the
/// swamp's mud and bog) strikes at <see cref="RoughPercent"/> of its blow. So riders keep to firm ground, spearmen
/// and archers can stand in the bog against them, and armies that choose their ground (<c>ArmySystem.Terrain.cs</c>)
/// keep their riders out of it and draw the enemy's riders into it.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Percent of its blow a rider deals standing on rough ground.</summary>
    public const int RoughPercent = 75;

    /// <summary>
    /// True if the ground a unit stands on at feet level (x, y, z) is rough for a rider: water at its feet, or the swamp's mud,
    /// bog or quicksand under them. (Woods were tried too, but Hard's riders fight through forests so often that it slowed
    /// its wars past the 40-minute check in <c>scripts/ai-matches.sh</c>.)
    /// </summary>
    public bool RoughAt(int x, int y, int z)
    {
        var w = _sim.World;
        if (w.Get(x, y, z) == BlockType.Water) return true;
        return y > 0 && w.Get(x, y - 1, z) is BlockType.Mud or BlockType.Bog or BlockType.Quicksand;
    }

    /// <summary>True if unit i stands on rough ground (see <see cref="RoughAt"/>).</summary>
    public bool InRough(int i)
    {
        var u = U;
        return (uint)i < (uint)u.Count && RoughAt(u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt());
    }

    /// <summary>True if a unit of this kind fights worse on rough ground: a rider that walks (not a flyer, not a boat).</summary>
    public static bool Horsed(UnitDef def) => def.Role == UnitRole.Cavalry && !def.Flies && !def.IsBoat;

    /// <summary>Unit i's attack, cut to <see cref="RoughPercent"/> if it is a rider on rough ground (see the class notes).</summary>
    private int RoughBlow(int i, UnitDef def, int attack) =>
        Horsed(def) && InRough(i) ? System.Math.Max(1, attack * RoughPercent / 100) : attack;
}
