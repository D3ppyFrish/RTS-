using System;

namespace Rts.Sim;

/// <summary>
/// A unit's sight as a cone (issue #305): it sees further ahead, <see cref="ConePercent"/> of its sight, within
/// <see cref="ConeHalfAngle"/> degrees either side of the way it looks, and only <see cref="NearPercent"/> of its sight
/// all round, so it is not blind behind. A unit that has not yet looked any way (fresh from the barracks, never moved)
/// sees its plain sight all round. Buildings, towns and gazes keep round sight. Only what a player sees under fog of
/// war: whom a unit picks to fight still goes by its sight all round (see <see cref="Units.CombatSystem"/>).
/// </summary>
public sealed partial class VisionSystem
{
    /// <summary>How far a unit sees ahead in its cone, as a percentage of its sight.</summary>
    public const int ConePercent = 150;
    /// <summary>
    /// How far a unit sees all round (behind and to the sides), as a percentage of its sight. At half, the Hard computer
    /// player's scouts and soldiers lost sight of whoever came up behind them too often to win its matches in time.
    /// </summary>
    public const int NearPercent = 75;
    /// <summary>Fewest columns a unit sees all round, however short its sight.</summary>
    public const int NearLeast = 2;
    /// <summary>Degrees either side of the way a unit looks that its cone reaches (cos 60° = 1/2: a third of the turn).</summary>
    public const int ConeHalfAngle = 60;
    // (cos ConeHalfAngle)² as a fraction: a column is in the cone if dot ≥ 0 and dot² · ConeDen ≥ d² · l² · ConeNum.
    private const long ConeNum = 1, ConeDen = 4;
    /// <summary>The longer of the two numbers of a unit's look (<see cref="Units.UnitStore.LookX"/>).</summary>
    public const int LookScale = 1024;

    /// <summary>
    /// Works out which way unit i looks now and keeps it (<see cref="Units.UnitStore.LookX"/>): towards its target, or
    /// the way its shield wall faces; else the way it moved this tick; else, standing in formation, the way the
    /// formation faces; else the way it last looked.
    /// </summary>
    internal (int X, int Z) Look(int i)
    {
        var u = _sim.Units;
        Fix64 fx = Fix64.Zero, fz = Fix64.Zero;
        if (u.ShieldWall[i] || u.Target[i] != 0) (fx, fz) = _sim.Combat.Facing(i);
        if (fx == Fix64.Zero && fz == Fix64.Zero) (fx, fz) = (u.X[i] - u.PrevX[i], u.Z[i] - u.PrevZ[i]);
        if (fx == Fix64.Zero && fz == Fix64.Zero && u.Formation[i]) (fx, fz) = (u.FaceX[i], u.FaceZ[i]);
        long rx = fx.Raw, rz = fz.Raw, m = Math.Max(Math.Abs(rx), Math.Abs(rz));
        if (m != 0)
        {
            u.LookX[i] = (int)(rx * LookScale / m);
            u.LookZ[i] = (int)(rz * LookScale / m);
        }
        return (u.LookX[i], u.LookZ[i]);
    }

    /// <summary>
    /// True if column offset (dx, dz) from a unit looking along (lx, lz) is in its cone (the unit's own column is).
    /// </summary>
    public static bool InCone(int dx, int dz, int lx, int lz)
    {
        if (dx == 0 && dz == 0) return true;
        long dot = (long)dx * lx + (long)dz * lz;
        if (dot < 0) return false;
        long d2 = (long)dx * dx + (long)dz * dz, l2 = (long)lx * lx + (long)lz * lz;
        return dot * dot * ConeDen >= d2 * l2 * ConeNum;
    }

    /// <summary>
    /// Columns all round a unit with sight <paramref name="s"/> that it sees whichever way it looks (squared), and those
    /// ahead in its cone (squared).
    /// </summary>
    public static (int Near2, int Far2) ConeReach(Fix64 s)
    {
        var near = Fix64.Max(s * NearPercent / 100, Fix64.FromInt(Math.Min(NearLeast, s.FloorToInt())));
        var far = s * ConePercent / 100;
        return ((near * near).FloorToInt(), (far * far).FloorToInt());
    }
}
