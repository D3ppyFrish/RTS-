using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>Where a soldier swapped out of the line catches its breath (see <c>ArmySystem.Rotation.cs</c>).</summary>
public enum RestKind
{
    None,
    /// <summary>A few columns behind the line: the enemy's blows fall on the fresh soldier that took its place.</summary>
    Breather,
    /// <summary>Behind a healer of its side in sight, to be healed.</summary>
    Healer,
    /// <summary>In reach of its side's field hospital, to mend there.</summary>
    Hospital,
}

/// <summary>One change of places in the line: the wounded soldier steps back to (X, Z, Y), the fresh one steps in at its foe (unit indexes; Foe an id).</summary>
public readonly record struct LineSwap(int Wounded, int Fresh, int Foe, int X, int Z, int Y, RestKind Kind);

/// <summary>
/// Swapping out the wounded (see "Swapping out the wounded" under Armies in docs/rules.md): in a long fight an army
/// (<see cref="Army.Rotates"/>, on for a new army) changes places in its line. A melee soldier at the front, in the fight
/// and down to <see cref="RotatePercent"/> of its hit points (not yet badly hurt, which sends it out of the army to heal as
/// before), steps back when a fresh soldier of the army (at least <see cref="FreshPercent"/>, out of the fight for
/// <see cref="FreshQuietTicks"/>) stands within <see cref="SwapReach"/> columns of it: the fresh one steps into the gap and
/// takes on its foe, and the wounded one walks back behind a healer of its side in sight, else into the reach of its side's
/// field hospital within <see cref="HospitalReach"/> columns, else <see cref="StepBack"/> columns behind the line for a
/// breather. It rests there, out of the army's orders, until it is back to <see cref="FreshPercent"/>, its rest is up
/// (<see cref="HealRestTicks"/> by a healer or hospital, <see cref="BreatherTicks"/> for a breather), the enemy reaches it,
/// or the army stops going about its goal; then it rejoins the line, and does not step back again for
/// <see cref="SwapGapTicks"/>. At most <see cref="MaxSwaps"/> pairs change places a second, so it reads as a line
/// changing places, not a rout. An army bracing for a charge holds its ranks (no swaps). The player can turn it off for an
/// army (<see cref="ArmyRotateCommand"/>); computer players from Easy up swap the wounded of their waves the same way
/// (<c>AiPlayer.Rotation.cs</c>). Like the rest, it acts only through the commands a player could give. All numbers are
/// first guesses.
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>A soldier in the fight down to this many percent of its hit points steps back when a fresh one can take its place.</summary>
    public const int RotatePercent = 50;

    /// <summary>A soldier with at least this many percent of its hit points is fresh enough to step in; one resting is rested at it.</summary>
    public const int FreshPercent = 80;

    /// <summary>How far from the wounded soldier (columns) the fresh one taking its place may stand.</summary>
    public const int SwapReach = 10;

    /// <summary>How far behind the line (columns, away from its foe) a soldier with no healer or hospital near steps back.</summary>
    public const int StepBack = 6;

    /// <summary>How far (columns) a wounded soldier walks to its side's field hospital.</summary>
    public const int HospitalReach = 24;

    /// <summary>How long (ticks) a soldier rests by a healer or a field hospital at most.</summary>
    public const int HealRestTicks = 30 * Tps;

    /// <summary>How long (ticks) a soldier with neither near takes a breather behind the line.</summary>
    public const int BreatherTicks = 8 * Tps;

    /// <summary>Ticks after rejoining the line before a soldier steps back again.</summary>
    public const int SwapGapTicks = 10 * Tps;

    /// <summary>Ticks without striking or being struck before a soldier counts as fresh (not in the fight).</summary>
    public const int FreshQuietTicks = 3 * Tps;

    /// <summary>A soldier counts as in the fight if it struck or was struck within this many ticks.</summary>
    public const int FightingTicks = 2 * Tps;

    /// <summary>The most pairs of an army (or a computer player's wave) that change places a second.</summary>
    public const int MaxSwaps = 2;

    /// <summary>Marks the player's soldiers stepped back behind the line or back in it (a computer player's wave).</summary>
    internal void Apply(StepBackCommand c)
    {
        foreach (int id in c.Ids)
        {
            int i = U.IndexOf(id);
            if (i >= 0 && U.Owner[i] == c.PlayerId) U.SteppedBack[i] = c.On;
        }
    }

    /// <summary>Turns swapping out the wounded on or off for the player's army; off, those resting rejoin the line at once.</summary>
    internal void Apply(ArmyRotateCommand c)
    {
        var a = Get(c.Army);
        if (a == null || a.Owner != c.PlayerId) return;
        a.Rotates = c.On;
        if (c.On) return;
        for (int k = 0; k < a.Roll.Count; k++)
        {
            var m = a.Roll[k];
            if (m.RestUntil > 0 && U.IndexOf(m.Id) is var i and >= 0) U.SteppedBack[i] = false;
            m.RestUntil = 0;
            m.Rest = RestKind.None;
            a.Roll[k] = m;
        }
    }

    /// <summary>
    /// Ends the rest of the army's soldiers who are rested (see the class notes); called from the army's look at its
    /// soldiers before the hurt are sent to heal. A soldier badly hurt meanwhile stops resting and heals as any.
    /// </summary>
    private void EndRests(Army a)
    {
        var u = U;
        long tick = _sim.Tick;
        for (int k = 0; k < a.Roll.Count; k++)
        {
            var m = a.Roll[k];
            if (m.RestUntil == 0) continue;
            int i = u.IndexOf(m.Id);
            if (m.Healing || !a.Rotates || a.State != ArmyState.Advancing || _sim.Combat.Hurt(i) || Rested(i, m.RestUntil, m.Rest))
            {
                u.SteppedBack[i] = false;
                m.RestUntil = 0;
                m.Rest = RestKind.None;
                m.NextSwap = tick + SwapGapTicks;
                a.Roll[k] = m;
            }
        }
    }

    /// <summary>
    /// Swapping out the wounded for the army (see the class notes), after its tactics took the soldiers they need: those
    /// resting are kept out of its orders (into <see cref="_taken"/>), and the wounded at the front change places with fresh soldiers.
    /// </summary>
    private void Rotate(Army a, List<int> fit, bool braced)
    {
        var u = U;
        foreach (var m in a.Roll)
        {
            if (m.RestUntil == 0) continue;
            _taken.Add(m.Id);
            KeepBack(u.IndexOf(m.Id));
        }
        if (!a.Rotates || braced || a.State != ArmyState.Advancing || a.Goal == ArmyGoal.None) return;
        _line.Clear();
        long tick = _sim.Tick;
        foreach (int i in fit)
        {
            int k = a.Find(u.Id[i]);
            if (k < 0 || !a.Roll[k].InBody || a.Roll[k].NextSwap > tick || _taken.Contains(u.Id[i])) continue;
            _line.Add(i);
        }
        var swaps = PickSwaps(_line, MaxSwaps);
        foreach (var s in swaps)
        {
            IssueSwap(a.Owner, s, Issue);
            int k = a.Find(u.Id[s.Wounded]);
            var m = a.Roll[k];
            m.RestUntil = tick + (s.Kind == RestKind.Breather ? BreatherTicks : HealRestTicks);
            m.Rest = s.Kind;
            a.Roll[k] = m;
            _taken.Add(u.Id[s.Wounded]);
            _taken.Add(u.Id[s.Fresh]);
            a.Swaps++;
        }
    }

    private readonly List<int> _line = new();

    /// <summary>
    /// The changes of places to make in a line (unit indexes of one side, in a set order): its wounded at the front, the
    /// most hurt first, each with the fresh soldier nearest it within <see cref="SwapReach"/> (ties to the lower id), at
    /// most <paramref name="max"/> pairs. Shared by armies and computer players' waves.
    /// </summary>
    internal List<LineSwap> PickSwaps(List<int> line, int max)
    {
        var u = U;
        var swaps = new List<LineSwap>();
        var wounded = new List<(int I, int Foe, long Share)>();
        var fresh = new List<int>();
        foreach (int i in line)
        {
            if (i < 0 || !_sim.Combat.CanStepBack(i)) continue;
            int foe = FoeAtHand(i);
            long share = (long)u.Hp[i] * 1000 / Math.Max(1, _sim.MaxHpOf(i));
            if (foe >= 0 && share * 100 <= RotatePercent * 1000L && !_sim.Combat.Hurt(i)) wounded.Add((i, foe, share));
            else if (foe < 0 && Fresh(i)) fresh.Add(i);
        }
        if (wounded.Count == 0 || fresh.Count == 0) return swaps;
        wounded.Sort((p, q) => p.Share != q.Share ? p.Share.CompareTo(q.Share) : u.Id[p.I].CompareTo(u.Id[q.I]));
        foreach (var (w, foe, _) in wounded)
        {
            if (swaps.Count >= max || fresh.Count == 0) break;
            int best = -1;
            long bestD = (long)SwapReach * SwapReach + 1;
            int wx = u.X[w].FloorToInt(), wz = u.Z[w].FloorToInt();
            foreach (int f in fresh)
            {
                long d = Dist2(wx, wz, u.X[f].FloorToInt(), u.Z[f].FloorToInt());
                if (d < bestD || (d == bestD && best >= 0 && u.Id[f] < u.Id[best]))
                {
                    best = f;
                    bestD = d;
                }
            }
            if (best < 0) continue;
            var (x, z, y, kind) = RestSpot(w, foe);
            if (x < 0) continue;
            fresh.Remove(best);
            swaps.Add(new LineSwap(w, best, u.Id[foe], x, z, y, kind));
        }
        return swaps;
    }

    /// <summary>Gives the orders of a change of places: the fresh soldier at the foe, the wounded one back to its rest.</summary>
    internal void IssueSwap(int owner, LineSwap s, Action<Command> issue)
    {
        var u = U;
        issue(new AttackCommand(owner, new[] { u.Id[s.Fresh] }, s.Foe));
        issue(new MoveCommand(owner, new[] { u.Id[s.Wounded] }, s.X, s.Z, s.Y));
        issue(new StepBackCommand(owner, new[] { u.Id[s.Wounded] }, true));
    }

    /// <summary>A soldier resting that has got to its place (nothing to do) chases nobody from there.</summary>
    internal void KeepBack(int i)
    {
        if (i >= 0 && Idle(i)) U.SteppedBack[i] = true;
    }

    /// <summary>True if soldier (index) has got to its rest and is not yet marked as stepped back (a computer player's wave).</summary>
    internal bool WantsKeepBack(int i) => i >= 0 && Idle(i) && !U.SteppedBack[i];

    /// <summary>
    /// True if soldier i, resting since its swap until tick <paramref name="until"/>, is done: back to
    /// <see cref="FreshPercent"/>, its rest up, or struck where it rests (the enemy reached it).
    /// </summary>
    internal bool Rested(int i, long until, RestKind kind)
    {
        var u = U;
        long tick = _sim.Tick;
        if (i < 0 || tick >= until || u.Hp[i] * 100 >= _sim.MaxHpOf(i) * FreshPercent) return true;
        if (u.Combat[i] != CombatOrder.Auto || u.Job[i] != UnitJob.None || u.Rout[i] > 0) return true; // the player's order, a job or a rout
        long rest = kind == RestKind.Breather ? BreatherTicks : HealRestTicks;
        bool walking = u.Order[i] == UnitOrder.Move && !u.FightsOnTheWay(i);
        // Struck again after it got to its place (not as it turned away from the line): it fights where it is.
        return !walking && tick - (until - rest) > FightingTicks && u.LastFight[i] != 0 && tick - u.LastFight[i] <= Tps;
    }

    /// <summary>The enemy unit (index) soldier i is in the fight with at close quarters, or -1.</summary>
    private int FoeAtHand(int i)
    {
        var u = U;
        if (u.LastFight[i] == 0 || _sim.Tick - u.LastFight[i] > FightingTicks) return -1;
        int reach = 3;
        foreach (int id in new[] { u.Target[i], u.HitBy[i] })
        {
            if (id == 0 || u.IndexOf(id) is not (var f and >= 0) || u.Hp[f] <= 0 || u.Owner[f] == u.Owner[i]) continue;
            if (Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), u.X[f].FloorToInt(), u.Z[f].FloorToInt()) <= reach * reach) return f;
        }
        return -1;
    }

    /// <summary>True if soldier i is fresh enough to step into the line: whole enough, out of the fight, and free to.</summary>
    private bool Fresh(int i)
    {
        var u = U;
        if (u.Hp[i] * 100 < _sim.MaxHpOf(i) * FreshPercent || u.Rout[i] > 0 || u.Job[i] != UnitJob.None || u.PatchingUp[i]) return false;
        if (u.LastFight[i] != 0 && _sim.Tick - u.LastFight[i] < FreshQuietTicks) return false;
        return !(u.Order[i] == UnitOrder.Move && !u.FightsOnTheWay(i)); // walking somewhere on an order of its own
    }

    /// <summary>Where wounded soldier i (fighting <paramref name="foe"/>) goes to rest, and what is there; X -1 for nowhere.</summary>
    private (int X, int Z, int Y, RestKind Kind) RestSpot(int i, int foe)
    {
        var u = U;
        int h = _sim.Combat.FieldHealer(i);
        if (h >= 0)
        {
            var (hx, hz, hy) = _sim.Combat.BehindHealer(h, foe);
            return (hx, hz, hy, RestKind.Healer);
        }
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        if (Hospital(u.Owner[i], x, z) is { } b && _sim.Economy.AccessSpot(b, out int bx, out int bz, out int by))
            return (bx, bz, by, RestKind.Hospital);
        Fix64 dx = u.X[i] - u.X[foe], dz = u.Z[i] - u.Z[foe];
        Fix64 len = Fix64.Sqrt(dx * dx + dz * dz);
        if (len <= Fix64.Zero) return (-1, -1, -1, RestKind.None);
        int gx = (u.X[i] + dx * StepBack / len).FloorToInt(), gz = (u.Z[i] + dz * StepBack / len).FloorToInt();
        gx = Math.Clamp(gx, 0, _sim.World.SizeX - 1);
        gz = Math.Clamp(gz, 0, _sim.World.SizeZ - 1);
        var (sx, sz, sy) = _sim.StandingGoal(gx, gz, u.Y[i]);
        return (sx, sz, sy, RestKind.Breather);
    }

    /// <summary>The player's finished field hospital nearest column (x, z) within <see cref="HospitalReach"/> (ties to the lower id), or null.</summary>
    private Building? Hospital(int player, int x, int z)
    {
        Building? best = null;
        long bestD = (long)HospitalReach * HospitalReach + 1;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner != player || !b.Active || b.Def.Kind != BuildingKind.Infirmary) continue;
            long d = b.CentreDistance2(x, z);
            if (d >= bestD) continue;
            best = b;
            bestD = d;
        }
        return best;
    }
}
