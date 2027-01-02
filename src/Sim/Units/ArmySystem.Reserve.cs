using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>What an army's reserve is doing (see <c>ArmySystem.Reserve.cs</c>).</summary>
public enum ReserveStep : byte
{
    /// <summary>No reserve held back: the army is too small, between fights, or does not hold one.</summary>
    None = 0,
    /// <summary>Held back, trailing <see cref="ArmySystem.ReserveTrail"/> columns behind the main body.</summary>
    Trailing,
    /// <summary>Going round the enemy to their flank or rear, without picking a fight.</summary>
    Flanking,
    /// <summary>Falling on the enemy from the flank or rear, drums beating; then it is one with the main body again.</summary>
    Striking,
}

/// <summary>News of an army's reserve, for the player (<see cref="GameEventKind.ArmyReserve"/>).</summary>
public enum ReserveNews : byte
{
    /// <summary>The enemy is drawn into the fight: the reserve sets out round them.</summary>
    Goes = 0,
    /// <summary>It falls on them from the flank or rear.</summary>
    Strikes,
    /// <summary>It was caught on its way round, or took too long, and falls on them where it is.</summary>
    StrikesEarly,
}

/// <summary>
/// The reserve (see "The reserve" under Armies in docs/rules.md): a person's army going about its goal on its own, with at
/// least <see cref="ReserveFrom"/> soldiers in its main body and no enemy round it, holds back <see cref="ReservePercent"/> of
/// them (at least <see cref="LeastReserve"/>): its fastest melee soldiers (riders first), never machines, heroes, colossi,
/// casters, healers or flyers. They trail <see cref="ReserveTrail"/> columns behind the main body, away from the way it is
/// heading (the enemy it sees, or its goal), close enough to count in its odds. Once the enemy is drawn into the fight (a
/// quarter of the main body at grips, <see cref="ReserveEngagedPercent"/>, with the enemy weighing at least
/// <see cref="ReserveCallPercent"/> of the main body) or the main body is worn down in it (below <see cref="ReserveWornPercent"/>
/// of the most it weighed), the reserve goes round to their flank or rear as a rescuer does (the side it gets to soonest
/// without walking through them, the rear let be further) and, once there, falls on them: drums, the enemy round them shaken
/// (<see cref="RearMorale"/>, <see cref="SideMorale"/>), and a charge through their middle. Caught on its way, or not there
/// within <see cref="ReserveFlankSeconds"/>, it falls on them where it is without the shake. With no enemy soldier to turn
/// (the main body fights buildings or a monster), it joins the fight at once. After the blow (<see cref="ReserveStrikeSeconds"/>)
/// it is one with the main body again, and it is held back anew once the army has had no enemy round it for
/// <see cref="ReserveQuietSeconds"/>. It is fair to the side it falls on: rivals who see the fight hear the horn when it sets
/// out, and are told when it strikes. Computer players hold back reserves of their own (<c>AiPlayer.Reserve.cs</c>). The player
/// turns it on or off for an army (<see cref="ArmyReserveCommand"/>). All numbers are first guesses.
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>
    /// Whether a new army holds back a reserve: on, measured first (mirror fights of 16 to 24 soldiers on open ground, 32
    /// matchups of 16 fights each: the side with the reserve won 47 more fights than without it, and lost the most where
    /// riders were a third of both armies).
    /// </summary>
    public const bool ReserveByDefault = true;

    /// <summary>The fewest soldiers in its main body for an army to hold a reserve back.</summary>
    public const int ReserveFrom = 12;

    /// <summary>The share (percent) of its main body held back, and the fewest soldiers that make a reserve.</summary>
    public const int ReservePercent = 25, LeastReserve = 3;

    /// <summary>How far (columns) behind the main body's middle the reserve trails it: within <see cref="SizeUpRadius"/>, so it counts in the army's odds.</summary>
    public const int ReserveTrail = 16;

    /// <summary>The enemy's weight (percent of the main body) and the share of the main body at grips (percent) at which the reserve goes.</summary>
    public const int ReserveCallPercent = 40, ReserveEngagedPercent = 25;

    /// <summary>A soldier goes in the reserve only if it walks at least this share (percent) of the pace of the line (<see cref="LinePace"/>).</summary>
    public const int ReservePacePercent = 125;

    /// <summary>An enemy seen coming that weighs more than this share (percent) of the whole army has the reserve back in the line before the fight.</summary>
    public const int ReserveOutweighedPercent = 110;

    /// <summary>The reserve also goes once the main body, fighting, is worn down below this share (percent) of the most it weighed.</summary>
    public const int ReserveWornPercent = 75;

    /// <summary>How long (seconds) the reserve takes at most to get round the enemy before it falls on them where it is.</summary>
    public const int ReserveFlankSeconds = 25;

    /// <summary>How long (seconds) after it strikes the reserve keeps to its charge before it is one with the main body again.</summary>
    public const int ReserveStrikeSeconds = 6;

    /// <summary>How long (seconds) with no enemy round it before an army holds a new reserve back.</summary>
    public const int ReserveQuietSeconds = 8;

    /// <summary>The share (percent) of the reserve at grips that counts as it being set upon.</summary>
    private const int ReserveCaughtPercent = 34;

    /// <summary>Turns holding back a reserve on or off for the player's army; off, the reserve rejoins the main body at once.</summary>
    internal void Apply(ArmyReserveCommand c)
    {
        var a = Get(c.Army);
        if (a == null || a.Owner != c.PlayerId) return;
        a.HoldsReserve = c.On;
        if (!c.On) EndReserve(a);
    }

    /// <summary>True if the army may hold a reserve: a person's, on, going about a goal of its own with its own judgment.</summary>
    private bool CanHoldReserve(Army a) =>
        a.HoldsReserve && !_sim.Leaders.IsComputer(a.Owner) && a.State == ArmyState.Advancing && !a.Committed
        && a.Goal is not (ArmyGoal.None or ArmyGoal.Ambush or ArmyGoal.Waylay) && a.Joint == JointStep.None && a.RescueFor == 0 && !a.Relieving
        && a.Step == SiegeStep.None;

    /// <summary>The reserve (if any) rejoins the main body.</summary>
    private void EndReserve(Army a)
    {
        if (a.Reserve == ReserveStep.None) return;
        for (int k = 0; k < a.Roll.Count; k++)
        {
            var m = a.Roll[k];
            if (!m.Reserve) continue;
            m.Reserve = false;
            a.Roll[k] = m;
        }
        a.Reserve = ReserveStep.None;
        a.ReserveSince = _sim.Tick;
    }

    /// <summary>
    /// Once a second for an army going about its goal, after its tactics took the soldiers they need: holds a reserve back,
    /// moves it behind the main body, and sends it round the enemy and in when the moment comes (see the class notes). Its
    /// soldiers go into <see cref="_taken"/>, out of the main body's orders.
    /// </summary>
    private void StepReserve(Army a, List<int> fit)
    {
        if (!CanHoldReserve(a)) return;
        var u = U;
        long tick = _sim.Tick;
        // Those sent to heal leave the reserve.
        var held = new List<int>();
        for (int k = 0; k < a.Roll.Count; k++)
        {
            var m = a.Roll[k];
            if (!m.Reserve) continue;
            if (m.Healing || m.RestUntil > 0 || u.IndexOf(m.Id) < 0)
            {
                m.Reserve = false;
                a.Roll[k] = m;
                continue;
            }
            held.Add(u.IndexOf(m.Id));
        }
        if (a.Reserve != ReserveStep.None && held.Count == 0)
        {
            EndReserve(a);
            return;
        }
        long theirs = Enemy(a.Owner, a.PosX, a.PosZ, out int ex, out int ez);
        Heading(a, ex, ez, theirs);
        switch (a.Reserve)
        {
            case ReserveStep.None:
                if (theirs == 0 && !Fighting(a) && tick - a.ReserveSince >= (long)ReserveQuietSeconds * Tps) HoldBack(a, fit);
                return;
            case ReserveStep.Trailing:
                Trail(a, held, theirs, ex, ez);
                break;
            case ReserveStep.Flanking:
                Flank(a, held, ex, ez);
                break;
            case ReserveStep.Striking:
                if (tick - a.ReserveSince >= (long)ReserveStrikeSeconds * Tps)
                {
                    EndReserve(a);
                    return;
                }
                var idle = held.FindAll(Idle);
                if (idle.Count > 0) Issue(new AttackMoveCommand(a.Owner, Ids(idle), a.PosX, a.PosZ));
                break;
        }
        if (a.Reserve == ReserveStep.None) return;
        foreach (int i in held) _taken.Add(u.Id[i]);
    }

    /// <summary>The way the army is heading (1024 a column): at the enemy it sees near, else at its goal's spot while far from it.</summary>
    private void Heading(Army a, int ex, int ez, long theirs)
    {
        int hx, hz;
        if (theirs > 0) (hx, hz) = (ex, ez);
        else if (Enemy(a.Owner, a.PosX, a.PosZ, 2 * SizeUpRadius, out int fx, out int fz) > 0) (hx, hz) = (fx, fz);
        else if (Far(a.PosX, a.PosZ, a.X, a.Z, GatherRadius)) (hx, hz) = (a.X, a.Z);
        else return;
        long dx = hx - a.PosX, dz = hz - a.PosZ;
        long len = IntMath.ISqrt(dx * dx + dz * dz);
        if (len == 0) return;
        (a.HeadDX, a.HeadDZ) = ((int)(dx * 1024 / len), (int)(dz * 1024 / len));
    }

    /// <summary>Holds the reserve back from the main body, if the army is big enough and has soldiers to spare for it.</summary>
    private void HoldBack(Army a, List<int> fit)
    {
        var u = U;
        var pick = new List<int>();
        int body = 0;
        foreach (int i in fit)
        {
            int k = a.Find(u.Id[i]);
            if (k < 0 || !a.Roll[k].InBody || a.Roll[k].RestUntil > 0) continue;
            body++;
            if (_taken.Contains(u.Id[i]) || u.Id[i] == a.Tower) continue;
            var def = _sim.Content.Units[u.Def[i]];
            if (def.Machine || def.OneOfAKind || def.SiegeTower || def.IsBoat || def.Flies || def.Heal > 0
                || def.Role is UnitRole.Caster or UnitRole.Siege or UnitRole.Worker or UnitRole.Flyer || Power(i) == 0) continue;
            pick.Add(i);
        }
        if (body < ReserveFrom) return;
        // Only soldiers faster than the line get round a flank in time: tried with foot, the reserve was still on its way when
        // the main body, a quarter short, lost the fight, and the army lost more fights than it won (see the PR's numbers).
        int line = LinePace(a, fit);
        pick.RemoveAll(i => (_sim.Content.Units[u.Def[i]].Speed * 100).FloorToInt() * 100 < line * ReservePacePercent);
        int n = Math.Min(pick.Count, Math.Max(LeastReserve, body * ReservePercent / 100));
        if (n < LeastReserve) return;
        // Melee before shots, the fastest first (riders get round a flank soonest), ties to the lower id.
        pick.Sort((p, q) =>
        {
            var dp = _sim.Content.Units[u.Def[p]];
            var dq = _sim.Content.Units[u.Def[q]];
            if (dp.IsRanged != dq.IsRanged) return dp.IsRanged ? 1 : -1;
            if (dp.Speed != dq.Speed) return dq.Speed.CompareTo(dp.Speed);
            return u.Id[p].CompareTo(u.Id[q]);
        });
        for (int j = 0; j < n; j++)
        {
            int k = a.Find(u.Id[pick[j]]);
            var m = a.Roll[k];
            m.Reserve = true;
            m.InBody = false;
            a.Roll[k] = m;
        }
        a.Reserve = ReserveStep.Trailing;
        a.ReserveSince = _sim.Tick;
        a.ReservePeak = BodyPower(a);
        (a.ReserveX, a.ReserveZ) = TrailSpot(a);
        var go = pick.GetRange(0, n);
        Issue(new MoveCommand(a.Owner, Ids(go), a.ReserveX, a.ReserveZ));
        foreach (int i in go) _taken.Add(u.Id[i]);
    }

    /// <summary>The pace (hundredths of a column a second) most of the army's main body walks at: the middle of their paces.</summary>
    private int LinePace(Army a, List<int> fit)
    {
        var paces = new List<int>();
        foreach (int i in fit)
            if (a.InBody(U.Id[i]) && !_sim.Content.Units[U.Def[i]].Machine) paces.Add((_sim.Content.Units[U.Def[i]].Speed * 100).FloorToInt());
        if (paces.Count == 0) return 0;
        paces.Sort();
        return paces[paces.Count / 2];
    }

    /// <summary>
    /// True if the enemy its player sees within twice <see cref="SizeUpRadius"/> of the main body weighs more than
    /// <see cref="ReserveOutweighedPercent"/> of the whole army (reserve and all).
    /// </summary>
    private bool Outweighed(Army a)
    {
        long theirs = Enemy(a.Owner, a.PosX, a.PosZ, 2 * SizeUpRadius, out _, out _);
        if (theirs == 0) return false;
        long ours = 0;
        foreach (var m in a.Roll)
            if ((m.InBody || m.Reserve) && !m.Healing && U.IndexOf(m.Id) is var i && i >= 0) ours += Power(i);
        return theirs * 100 > ours * ReserveOutweighedPercent;
    }

    /// <summary>The spot the reserve trails to: <see cref="ReserveTrail"/> columns behind the main body's middle, on walkable ground.</summary>
    private (int X, int Z) TrailSpot(Army a)
    {
        if (a.HeadDX == 0 && a.HeadDZ == 0) return Ground(a.PosX, a.PosZ);
        int x = Math.Clamp(a.PosX - a.HeadDX * ReserveTrail / 1024, 1, _sim.World.SizeX - 2);
        int z = Math.Clamp(a.PosZ - a.HeadDZ * ReserveTrail / 1024, 1, _sim.World.SizeZ - 2);
        return Ground(x, z);
    }

    private (int X, int Z) Ground((int X, int Z) at) => Ground(at.X, at.Z);

    /// <summary>The middle of the soldiers (indexes).</summary>
    private (int X, int Z) Middle(List<int> idx)
    {
        long sx = 0, sz = 0;
        foreach (int i in idx) { sx += U.X[i].FloorToInt(); sz += U.Z[i].FloorToInt(); }
        return idx.Count == 0 ? (0, 0) : ((int)(sx / idx.Count), (int)(sz / idx.Count));
    }

    /// <summary>True if at least <see cref="ReserveCaughtPercent"/> of the soldiers (indexes) are at grips.</summary>
    private bool Caught(List<int> idx)
    {
        int n = 0;
        foreach (int i in idx) if (U.Target[i] != 0) n++;
        return idx.Count > 0 && n * 100 >= idx.Count * ReserveCaughtPercent;
    }

    /// <summary>
    /// The reserve trailing: it keeps behind the main body, and sets out round the enemy once they are drawn into the fight or
    /// the main body is worn down in it; with nobody to turn but buildings or a monster, or set upon itself, it joins the fight.
    /// </summary>
    private void Trail(Army a, List<int> held, long theirs, int ex, int ez)
    {
        var u = U;
        int bodyN = 0, atGrips = 0;
        foreach (var m in a.Roll)
        {
            if (!m.InBody || u.IndexOf(m.Id) is var i && i < 0) continue;
            bodyN++;
            if (u.Target[i] != 0) atGrips++;
        }
        long body = BodyPower(a);
        bool fighting = atGrips > 0;
        if (!fighting) a.ReservePeak = Math.Max(a.ReservePeak, body);
        bool engaged = theirs > 0 && theirs * 100 >= body * ReserveCallPercent && atGrips * 100 >= bodyN * ReserveEngagedPercent;
        bool worn = fighting && theirs > 0 && body * 100 < a.ReservePeak * ReserveWornPercent;
        if (theirs == 0 && Outweighed(a))
        {
            // A stronger enemy coming: it needs every blade in the line, not a quarter of them out of it.
            EndReserve(a);
            return;
        }
        if (engaged || worn)
        {
            SetOut(a, held, ex, ez);
            return;
        }
        if (fighting && theirs == 0 || Caught(held))
        {
            // Nothing to turn (buildings, a monster), or caught itself: into the fight with the rest.
            EndReserve(a);
            return;
        }
        var (tx, tz) = TrailSpot(a);
        bool moved = Far(tx, tz, a.ReserveX, a.ReserveZ, 3);
        if (moved) (a.ReserveX, a.ReserveZ) = (tx, tz);
        var go = new List<int>();
        foreach (int i in held)
        {
            if (u.Target[i] != 0) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if (!Far(x, z, a.ReserveX, a.ReserveZ, HoldRadius)) continue;
            if (moved || Idle(i) || Far(u.DestX[i], u.DestZ[i], a.ReserveX, a.ReserveZ, 3)) go.Add(i);
        }
        if (go.Count > 0) Issue(new MoveCommand(a.Owner, Ids(go), a.ReserveX, a.ReserveZ));
    }

    /// <summary>The reserve sets out round the enemy (their middle ex, ez): it picks the side and tells its player and the rivals who see.</summary>
    private void SetOut(Army a, List<int> held, int ex, int ez)
    {
        var (rx, rz) = Middle(held);
        // The enemy's front faces the main body: from it to them. Mixed up in one melee, it is reckoned across the reserve's way in.
        long dx = ex - a.PosX, dz = ez - a.PosZ;
        if (dx * dx + dz * dz < MixedUp * MixedUp) (dx, dz) = (rz - ez, ex - rx);
        long len = IntMath.ISqrt(dx * dx + dz * dz);
        if (len == 0) (dx, dz, len) = (0, 1, 1);
        (a.ReserveFaceDX, a.ReserveFaceDZ) = ((int)(dx * 1024 / len), (int)(dz * 1024 / len));
        a.ReserveFlank = PickFlank(rx, rz, a.ReserveFaceDX, a.ReserveFaceDZ, ex, ez);
        (a.ReserveX, a.ReserveZ) = Ground(FlankSpot(a.ReserveFaceDX, a.ReserveFaceDZ, a.ReserveFlank, ex, ez));
        a.Reserve = ReserveStep.Flanking;
        a.ReserveSince = _sim.Tick;
        a.ReserveEta = EtaOf(held, rx, rz, a.ReserveX, a.ReserveZ);
        _sim.Events.ArmyReserve(a.Owner, a.Id, ex, ez, ReserveNews.Goes, a.ReserveFlank, held.Count);
        for (int p = 0; p < Simulation.WildPlayer; p++)
            if (Rival(a.Owner, p) && _sim.Vision.At(p, ex, ez) == Sight.Visible)
                _sim.Events.EnemyReliefHorn(p, a.Owner, a.Id, ex, ez);
        RoundTo(a, held, ex, ez);
    }

    /// <summary>When (seconds) the soldiers (indexes) at (x, z) would get to (tx, tz), at the pace of the slowest (see <see cref="Eta"/>).</summary>
    private int EtaOf(List<int> idx, int x, int z, int tx, int tz)
    {
        long slowest = long.MaxValue;
        foreach (int i in idx) slowest = Math.Min(slowest, (_sim.Content.Units[U.Def[i]].Speed * 100).FloorToInt());
        if (slowest == long.MaxValue) return int.MaxValue;
        long d = IntMath.ISqrt(Dist2(x, z, tx, tz));
        return (int)Math.Min(int.MaxValue / 2, d * WayPercent / Math.Max(1, slowest));
    }

    /// <summary>Orders the reserve to its spot round the enemy: a line across the way to them if the army marches in formation, without picking a fight.</summary>
    private void RoundTo(Army a, List<int> held, int ex, int ez)
    {
        if (a.Formation && held.Count >= 2)
        {
            long dx = ex - a.ReserveX, dz = ez - a.ReserveZ;
            long len = IntMath.ISqrt(dx * dx + dz * dz);
            if (len == 0) (dx, dz, len) = (0, 1, 1);
            int half = Math.Max(1, held.Count * 3 / 8);
            int px = (int)(-dz * half / len), pz = (int)(dx * half / len);
            int mx = _sim.World.SizeX - 1, mz = _sim.World.SizeZ - 1;
            Issue(new FormationMoveCommand(a.Owner, Ids(held), Math.Clamp(a.ReserveX + px, 0, mx), Math.Clamp(a.ReserveZ + pz, 0, mz),
                Math.Clamp(a.ReserveX - px, 0, mx), Math.Clamp(a.ReserveZ - pz, 0, mz)));
        }
        else Issue(new MoveCommand(a.Owner, Ids(held), a.ReserveX, a.ReserveZ));
    }

    /// <summary>The reserve going round: it follows the enemy as they move, and falls on them once there, caught, or too long on the way.</summary>
    private void Flank(Army a, List<int> held, int ex, int ez)
    {
        var (rx, rz) = Middle(held);
        if (Enemy(a.Owner, a.PosX, a.PosZ, out _, out _) == 0 && Enemy(a.Owner, rx, rz, out ex, out ez) == 0)
        {
            EndReserve(a); // the enemy is gone (beaten, or run): back to the main body
            return;
        }
        bool caught = Caught(held);
        bool there = !Far(rx, rz, a.ReserveX, a.ReserveZ, FlankRadius);
        bool late = _sim.Tick - a.ReserveSince >= (long)ReserveFlankSeconds * Tps;
        if (there || caught || late)
        {
            Strike(a, held, rx, rz, ex, ez, shake: there && !caught);
            return;
        }
        var spot = Ground(FlankSpot(a.ReserveFaceDX, a.ReserveFaceDZ, a.ReserveFlank, ex, ez));
        if (Far(spot.X, spot.Z, a.ReserveX, a.ReserveZ, FlankRadius))
        {
            (a.ReserveX, a.ReserveZ) = spot;
            RoundTo(a, held, ex, ez);
            return;
        }
        var idle = held.FindAll(Idle);
        if (idle.Count > 0) Issue(new MoveCommand(a.Owner, Ids(idle), a.ReserveX, a.ReserveZ));
    }

    /// <summary>The reserve falls on the enemy: drums, the shake of a blow from the flank or rear, and a charge through their middle.</summary>
    private void Strike(Army a, List<int> held, int rx, int rz, int ex, int ez, bool shake)
    {
        a.Reserve = ReserveStep.Striking;
        a.ReserveSince = _sim.Tick;
        a.ReserveStrikes++;
        if (shake) Shake(a.Owner, a.ReserveFlank, ex, ez);
        _sim.Events.ArmyReserve(a.Owner, a.Id, ex, ez, shake ? ReserveNews.Strikes : ReserveNews.StrikesEarly, a.ReserveFlank, held.Count);
        for (int p = 0; p < Simulation.WildPlayer; p++)
            if (Rival(a.Owner, p) && _sim.Vision.At(p, ex, ez) == Sight.Visible)
                _sim.Events.EnemyFlankStrike(p, a.Owner, a.Id, ex, ez, a.ReserveFlank);
        var ids = Ids(held);
        Issue(new ChargeCommand(a.Owner, ids));
        int tx = Math.Clamp(ex + (ex - rx) / 2, 0, _sim.World.SizeX - 1), tz = Math.Clamp(ez + (ez - rz) / 2, 0, _sim.World.SizeZ - 1);
        Issue(new AttackMoveCommand(a.Owner, ids, tx, tz));
    }

    /// <summary>What the army's reserve is doing, for its panel ("" with none).</summary>
    public string ReserveText(Army a)
    {
        int n = a.ReserveCount;
        string side = a.ReserveFlank switch { FlankSide.Rear => "rear", FlankSide.Left => "left flank", _ => "right flank" };
        long left = Math.Max(0, a.ReserveEta - (_sim.Tick - a.ReserveSince) / Tps);
        return a.Reserve switch
        {
            ReserveStep.Trailing => $"Reserve: {n} held back behind the line, to strike once the enemy is drawn in",
            ReserveStep.Flanking => $"Reserve: {n} going round the enemy's {side}" + (left > 0 ? $", there in about {left}s" : ""),
            ReserveStep.Striking => $"Reserve: {n} fall on the enemy {FlankWords(a.ReserveFlank)}",
            _ => !a.HoldsReserve ? "" : !CanHoldReserve(a) ? "Reserve: none held back (not going about its goal on its own)"
                : a.Count < ReserveFrom ? $"Reserve: none held back (it takes {ReserveFrom} soldiers)" : "Reserve: held back again once the fight is over",
        };
    }

    private static void MixReserve(Army a, Action<long> mix)
    {
        mix(a.HoldsReserve ? 1 : 0); mix((int)a.Reserve); mix((int)a.ReserveFlank); mix(a.ReserveX); mix(a.ReserveZ); mix(a.ReserveEta);
        mix(a.ReserveStrikes); mix(a.ReserveFaceDX); mix(a.ReserveFaceDZ); mix(a.HeadDX); mix(a.HeadDZ); mix(a.ReserveSince); mix(a.ReservePeak);
        foreach (var m in a.Roll) if (m.Reserve) mix(m.Id);
    }
}
