using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>
/// Relief (see "Relief" under Armies in docs/rules.md): an army sent to the rescue of a fight at a spot rather than of another
/// army (<see cref="ArmyReliefCommand"/>). It is how a computer player saves one of its parties or its wave, which are not
/// armies: it forms the soldiers it sends into an army and gives it the fight. The army goes as a rescuer does (see
/// <c>ArmySystem.Rescue.cs</c>): round the enemy's flank or rear without picking a fight, then falls on them, shaking them
/// (<see cref="RearMorale"/>, <see cref="SideMorale"/>), and it counts its player's soldiers fighting there as its own when it
/// reads the battle. It is done once there has been no enemy round the fight for <see cref="QuietSeconds"/>, after
/// <see cref="RescueSeconds"/>, or when the enemy is gone before it gets there.
///
/// It is fair to the side it falls on: every rival who sees the fight hears the horn when the relief sets out
/// (<see cref="GameEventKind.EnemyReliefHorn"/>), is told when it first comes into their sight on its way
/// (<see cref="GameEventKind.EnemyReliefSighted"/>), and when it strikes (<see cref="GameEventKind.EnemyFlankStrike"/>).
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>Sends the player's army to the relief of the fight at (x, z), or (x below 0) calls it off.</summary>
    internal void Apply(ArmyReliefCommand c)
    {
        var a = Get(c.Army);
        if (a == null || a.Owner != c.PlayerId || a.Count == 0) return;
        if (c.X < 0)
        {
            StopRelief(a);
            return;
        }
        if (a.RescueFor != 0 || a.Relieving || a.Joint != JointStep.None || a.Step != SiegeStep.None) return;
        int x = System.Math.Clamp(c.X, 0, _sim.World.SizeX - 1), z = System.Math.Clamp(c.Z, 0, _sim.World.SizeZ - 1);
        if (Enemy(a.Owner, x, z, out int ex, out int ez) == 0) return; // no enemy there it sees
        a.Relieving = true;
        (a.ReliefX, a.ReliefZ) = (x, z);
        a.ReliefSeen = 0;
        a.RescueSince = _sim.Tick;
        a.RescueEta = Eta(a, x, z);
        a.RescueClear = 0;
        // The enemy's front faces its player's soldiers at the fight: from them to the enemy. Mixed up in one melee, it is
        // reckoned across the relief's way in (see StartRescue).
        long dx = ex - x, dz = ez - z;
        if (dx * dx + dz * dz < MixedUp * MixedUp) (dx, dz) = (a.PosZ - ez, ex - a.PosX);
        long len = IntMath.ISqrt(dx * dx + dz * dz);
        if (len == 0) (dx, dz, len) = (0, 1, 1);
        (a.FaceDX, a.FaceDZ) = ((int)(dx * 1024 / len), (int)(dz * 1024 / len));
        a.Flank = PickFlank(a, ex, ez);
        (a.FlankX, a.FlankZ) = FlankSpot(a, a.Flank, ex, ez);
        a.Rescue = RescueStep.Flanking;
        a.Fresh = true;
        for (int p = 0; p < Simulation.WildPlayer; p++)
            if (Rival(a.Owner, p) && _sim.Vision.At(p, x, z) == Sight.Visible)
                _sim.Events.EnemyReliefHorn(p, a.Owner, a.Id, x, z);
    }

    /// <summary>True if player <paramref name="p"/> is at war with <paramref name="owner"/> (and is not it).</summary>
    private bool Rival(int owner, int p) => p != owner && p < Simulation.WildPlayer && _sim.Truces.Hostile(owner, p);

    private void StopRelief(Army a)
    {
        if (!a.Relieving) return;
        a.Relieving = false;
        a.Rescue = RescueStep.None;
        a.RescueClear = 0;
        a.Fresh = true;
    }

    /// <summary>Once a second for every player's armies on relief: those whose work is over, or that cannot go on, stop.</summary>
    private void ReleaseReliefs()
    {
        long tick = _sim.Tick;
        foreach (var a in _armies)
        {
            if (!a.Relieving || (tick + a.Id) % Tps != 0) continue;
            if (a.Count == 0 || a.State != ArmyState.Advancing || tick - a.RescueSince > (long)RescueSeconds * Tps)
            {
                StopRelief(a);
                continue;
            }
            bool clear = Enemy(a.Owner, a.ReliefX, a.ReliefZ, out _, out _) == 0 && Enemy(a.Owner, a.PosX, a.PosZ, out _, out _) == 0;
            if (!clear)
            {
                a.RescueClear = 0;
                continue;
            }
            // The enemy gone before it got there: nothing to do. Beaten off: it stands by a while, for they come back.
            if (a.Rescue == RescueStep.Striking)
            {
                if (a.RescueClear == 0) a.RescueClear = tick;
                if (tick - a.RescueClear < (long)QuietSeconds * Tps) continue;
            }
            StopRelief(a);
        }
    }

    /// <summary>
    /// For an army on relief: round to the enemy's flank or rear without picking a fight, then falling on them (see
    /// <see cref="GoRescue"/>). The spot follows the fight. True while it is on relief (its goal waits).
    /// </summary>
    private bool GoRelief(Army a, List<int> body)
    {
        if (!a.Relieving) return false;
        if (Enemy(a.Owner, a.ReliefX, a.ReliefZ, out int ex, out int ez) > 0) (a.ReliefX, a.ReliefZ) = (ex, ez);
        if (a.Rescue != RescueStep.Striking)
        {
            var (fx, fz) = FlankSpot(a, a.Flank, ex, ez);
            if (Far(fx, fz, a.FlankX, a.FlankZ, FlankRadius)) { (a.FlankX, a.FlankZ) = (fx, fz); body = BodyAll(a); }
            Sighted(a);
            bool there = !Far(a.PosX, a.PosZ, a.FlankX, a.FlankZ, FlankRadius);
            bool caught = SetUpon(a);
            if (!there && !caught)
            {
                if (body.Count > 0) Issue(new MoveCommand(a.Owner, Ids(body), a.FlankX, a.FlankZ));
                return true;
            }
            a.Rescue = RescueStep.Striking;
            if (!caught) Shake(a, ex, ez);
            _sim.Events.ArmyFlankStrike(a.Owner, a.Id, 0, ex, ez, a.Flank);
            for (int p = 0; p < Simulation.WildPlayer; p++)
                if (Rival(a.Owner, p) && _sim.Vision.At(p, ex, ez) == Sight.Visible)
                    _sim.Events.EnemyFlankStrike(p, a.Owner, a.Id, ex, ez, a.Flank);
            body = BodyAll(a);
        }
        if (body.Count > 0) March(a, body, ex, ez, ex + ex - a.PosX, ez + ez - a.PosZ);
        return true;
    }

    /// <summary>Tells each rival who sees a soldier of the relief on its way, once each, that it is coming.</summary>
    private void Sighted(Army a)
    {
        for (int p = 0; p < Simulation.WildPlayer; p++)
        {
            if (p >= 64 || (a.ReliefSeen & (1L << p)) != 0 || !Rival(a.Owner, p)) continue;
            foreach (var m in a.Roll)
            {
                if (!m.InBody || U.IndexOf(m.Id) is var i && i < 0 || !_sim.Vision.SeesUnit(p, i)) continue;
                a.ReliefSeen |= 1L << p;
                _sim.Events.EnemyReliefSighted(p, a.Owner, a.Id, a.PosX, a.PosZ, a.ReliefX, a.ReliefZ);
                break;
            }
        }
    }

    /// <summary>
    /// The weight of its player's soldiers (not its own) fighting within <see cref="SizeUpRadius"/> of the fight an army on
    /// relief came for: it counts them as its own when it reads the battle, as a rescuer counts the army it came for.
    /// </summary>
    private long Relieved(Army a)
    {
        var u = U;
        long p = 0, r2 = (long)SizeUpRadius * SizeUpRadius;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != a.Owner || u.Hp[i] <= 0 || a.Find(u.Id[i]) >= 0) continue;
            if (Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), a.ReliefX, a.ReliefZ) > r2) continue;
            p += Power(i);
        }
        return p;
    }

    private void MixReliefs(System.Action<long> mix)
    {
        foreach (var a in _armies)
        {
            mix(a.Relieving ? 1 : 0); mix(a.ReliefX); mix(a.ReliefZ); mix(a.ReliefSeen);
        }
    }
}
