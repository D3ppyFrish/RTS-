using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>Where an army in a host stands with a joint attack or with helping an ally (see <c>ArmySystem.Joint.cs</c>).</summary>
public enum JointStep : byte
{
    /// <summary>Not in a joint attack and not helping: it goes about its goal on its own.</summary>
    None = 0,
    /// <summary>Marching to its own side of the town the host attacks together.</summary>
    Closing,
    /// <summary>On its side of the town, waiting for the rest of the host to be on theirs.</summary>
    Waiting,
    /// <summary>The host struck together: it attacks the town from its side.</summary>
    Striking,
    /// <summary>Marching to an army of its host that is losing its fight (<see cref="Army.HelpFor"/>).</summary>
    Helping,
}

/// <summary>Two or more armies of one player that fight as one (see <see cref="ArmySystem"/>, <c>ArmySystem.Joint.cs</c>).</summary>
public sealed class ArmyHost
{
    public int Id { get; internal set; }
    public int Owner { get; internal set; }
    internal readonly List<int> Ids = new();

    /// <summary>Its armies (ids), in ascending order.</summary>
    public IReadOnlyList<int> Armies => Ids;
    /// <summary>The town its armies attack together (the goal's spot, column X, Z), as of its last look.</summary>
    public int X { get; internal set; }
    public int Z { get; internal set; }
    /// <summary>The building its armies attack together (building id), or 0.</summary>
    public int Target { get; internal set; }
    /// <summary>Its armies have struck together at this town: from now on each fights its way in from its side.</summary>
    public bool Struck { get; internal set; }
    /// <summary>When the first of its armies got to its side (tick), or 0.</summary>
    public long WaitFrom { get; internal set; }
    /// <summary>The armies (ids, ascending) its sides were last shared out among.</summary>
    internal readonly List<int> Sided = new();
}

/// <summary>
/// Joint attacks (see "Fighting as one" under Armies in docs/rules.md): the player joins two or more of their armies into a
/// host (<see cref="ArmyHostCommand"/>). An Attack a town goal given to one army of a host goes to all of them; they agree on
/// one building to attack (the first army's pick), each marches to a side of its own round it (<see cref="SideAngle"/>
/// apart, <see cref="SideDistance"/> out), waits there until every army of the host still going about the goal is on its
/// side, and then they strike together, war drums beating. They strike early when a waiting army is set upon, or once
/// the first has waited <see cref="WaitSeconds"/>. Any army of a host that is losing its fight (or has fallen back
/// outmatched) is sent help: the armies of the host within <see cref="HelpReach"/> not at grips themselves march to it,
/// nearest first, until together they outweigh the enemy there by <see cref="ReengagePercent"/>. An army reading the
/// battle counts the armies of its host standing by it as its own, so it does not flee a fight its allies are winning.
/// Like the rest of the army's orders it acts only through the commands a player could give.
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>How far from the middle of the building a host attacks (columns) each army waits on its side.</summary>
    public const int SideDistance = StageDistance + 6;

    /// <summary>Degrees between the sides of a host's two armies; more armies share the arc out in steps of 60.</summary>
    public const int SideAngle = 120;

    /// <summary>An army counts as on its side once its main body is within this many columns of it.</summary>
    public const int SideRadius = 6;

    /// <summary>How long (seconds) after the first army of a host is on its side the rest are waited for at most.</summary>
    public const int WaitSeconds = 45;

    /// <summary>How far (columns) an army of a host marches to help an ally that is losing.</summary>
    public const int HelpReach = 64;

    /// <summary>The share (percent) of a waiting army's main body that, once fighting, gives the host away: it strikes at once.</summary>
    public const int SprungPercent = 25;

    /// <summary>The most sides round a town; a seventh army takes the first army's side.</summary>
    private const int MaxSides = 6;

    // Cosine and sine of the multiples of 30 degrees, times 1024.
    private static readonly int[] Cos30 = { 1024, 887, 512, 0, -512, -887, -1024, -887, -512, 0, 512, 887 };
    private static readonly int[] Sin30 = { 0, 512, 887, 1024, 887, 512, 0, -512, -887, -1024, -887, -512 };

    private readonly List<ArmyHost> _hosts = new();
    private int _nextHost = 1;

    /// <summary>Every host, in ascending id order.</summary>
    public IReadOnlyList<ArmyHost> Hosts => _hosts;

    /// <summary>The host the army is in, or null.</summary>
    public ArmyHost? HostOf(Army a)
    {
        if (a.Host == 0) return null;
        foreach (var h in _hosts) if (h.Id == a.Host) return h;
        return null;
    }

    /// <summary>
    /// Joins the command's armies of the player into one host (two or more; each leaves the host it was in), or takes a
    /// lone army out of its host. A host left with one army is gone.
    /// </summary>
    internal void Apply(ArmyHostCommand c)
    {
        var armies = new List<Army>();
        foreach (int id in c.Armies)
            if (Get(id) is { } a && a.Owner == c.PlayerId && !armies.Contains(a)) armies.Add(a);
        if (armies.Count == 0) return;
        foreach (var a in armies) TakeCharge(a); // the player's own say over an army the general had (ArmySystem.General.cs)
        Join(c.PlayerId, armies);
    }

    /// <summary>The armies leave their hosts and, two or more, form a new one (its id; 0 with fewer than two).</summary>
    private int Join(int owner, List<Army> armies)
    {
        int made = 0;
        foreach (var a in armies) LeaveHost(a);
        if (armies.Count >= 2)
        {
            var h = new ArmyHost { Id = _nextHost++, Owner = owner };
            made = h.Id;
            armies.Sort((p, q) => p.Id.CompareTo(q.Id));
            foreach (var a in armies)
            {
                a.Host = h.Id;
                h.Ids.Add(a.Id);
            }
            _hosts.Add(h);
            // An army of it already attacking a town takes the rest along (the first one's town).
            foreach (var a in armies)
            {
                if (a.Goal != ArmyGoal.AttackTown) continue;
                foreach (var b in armies)
                    if (b != a) SetGoal(b, ArmyGoal.AttackTown, a.X, a.Z, 0, 0);
                break;
            }
        }
        _hosts.RemoveAll(h => h.Ids.Count < 2 && Dissolve(h));
        return made;
    }

    private void LeaveHost(Army a)
    {
        if (HostOf(a) is { } h) h.Ids.Remove(a.Id);
        a.Host = 0;
        a.HelpFor = 0;
        if (a.Joint != JointStep.None) a.Fresh = true;
        a.Joint = JointStep.None;
    }

    private bool Dissolve(ArmyHost h)
    {
        foreach (int id in h.Ids.ToArray())
            if (Get(id) is { } a) LeaveHost(a);
        h.Ids.Clear();
        return true;
    }

    /// <summary>An Attack a town goal given to an army of a host goes to every army of it.</summary>
    private void ShareGoal(Army a)
    {
        if (a.Goal != ArmyGoal.AttackTown || HostOf(a) is not { } h) return;
        foreach (int id in h.Ids)
            if (id != a.Id && Get(id) is { } b) SetGoal(b, ArmyGoal.AttackTown, a.X, a.Z, 0, 0);
    }

    // --- Step --------------------------------------------------------------------------------------

    /// <summary>Once a second for each host (spread over the ticks): the joint attack and help for its armies.</summary>
    private void StepHosts()
    {
        if (_hosts.Count == 0) return;
        long tick = _sim.Tick;
        foreach (var h in _hosts)
        {
            h.Ids.RemoveAll(id => Get(id) == null);
            if (h.Ids.Count < 2) continue;
            if ((tick + h.Id) % Tps != 0) continue;
            Joint(h);
            Help(h);
        }
        _hosts.RemoveAll(h => h.Ids.Count < 2 && Dissolve(h));
    }

    /// <summary>The armies of the host (ascending id) attacking the town its first attacker attacks.</summary>
    private List<Army> Attackers(ArmyHost h)
    {
        var list = new List<Army>();
        Army? lead = null;
        foreach (int id in h.Ids)
        {
            var a = Get(id)!;
            if (a.Goal != ArmyGoal.AttackTown) continue;
            lead ??= a;
            if (a.X == lead.X && a.Z == lead.Z) list.Add(a);
        }
        return list;
    }

    /// <summary>The joint attack: one target, a side each, the wait, and the strike together.</summary>
    private void Joint(ArmyHost h)
    {
        var all = Attackers(h);
        // Armies of the host not in the joint attack are on their own (helping aside).
        foreach (int id in h.Ids)
        {
            var a = Get(id)!;
            if (!all.Contains(a) && a.Joint is JointStep.Closing or JointStep.Waiting or JointStep.Striking) a.Joint = JointStep.None;
        }
        if (all.Count < 2)
        {
            foreach (var a in all)
                if (a.Joint != JointStep.Helping)
                {
                    if (a.Joint is JointStep.Closing or JointStep.Waiting) a.Fresh = true;
                    a.Joint = JointStep.None;
                }
            h.Target = 0;
            h.Struck = false;
            h.WaitFrom = 0;
            h.Sided.Clear();
            return;
        }
        var lead = all[0];
        if (lead.X != h.X || lead.Z != h.Z)
        {
            // A new town to attack: they gather again.
            (h.X, h.Z) = (lead.X, lead.Z);
            h.Struck = false;
            h.WaitFrom = 0;
            h.Sided.Clear();
        }
        var target = PickTarget(lead);
        if (target == null) return; // the town is taken: each holds it (Pursue)
        h.Target = target.Id;
        foreach (var a in all) a.Target = target.Id; // they agree on the one building
        if (h.Struck)
        {
            foreach (var a in all)
                if (a.Joint is JointStep.Closing or JointStep.Waiting or JointStep.None)
                {
                    if (a.Joint != JointStep.None) a.Fresh = true;
                    a.Joint = JointStep.Striking;
                }
            return;
        }
        // Those going about the goal (not falling back, not helping) gather, each on its own side.
        var going = all.FindAll(a => a.State == ArmyState.Advancing && a.Joint != JointStep.Helping && a.Count > 0);
        if (going.Count == 0) return;
        int tx = (target.X + target.MaxX) / 2, tz = (target.Z + target.MaxZ) / 2;
        if (!SameIds(h.Sided, going)) ShareSides(h, going, tx, tz);
        bool ready = true, sprung = false;
        foreach (var a in going)
        {
            if (a.Joint is not (JointStep.Closing or JointStep.Waiting))
            {
                a.Joint = JointStep.Closing;
                a.Fresh = true;
            }
            if (a.Joint == JointStep.Closing && !Far(a.PosX, a.PosZ, a.SideX, a.SideZ, SideRadius)) a.Joint = JointStep.Waiting;
            if (a.Joint == JointStep.Waiting)
            {
                if (h.WaitFrom == 0) h.WaitFrom = _sim.Tick;
                sprung |= SetUpon(a);
            }
            else ready = false;
        }
        bool tired = h.WaitFrom != 0 && _sim.Tick - h.WaitFrom >= WaitSeconds * Tps;
        if (ready || sprung || tired) Strike(h, all);
    }

    /// <summary>True if the ids are the armies', in the same order.</summary>
    private static bool SameIds(List<int> ids, List<Army> armies)
    {
        if (ids.Count != armies.Count) return false;
        for (int k = 0; k < ids.Count; k++)
            if (ids[k] != armies[k].Id) return false;
        return true;
    }

    /// <summary>
    /// Shares the sides round the target (tx, tz) out among the armies: the sides fan out <see cref="SideAngle"/> apart (in
    /// steps of 60 degrees for three or more) round the way the armies come from, and each army takes the side on its own
    /// hand of the others, so none crosses another's way.
    /// </summary>
    private void ShareSides(ArmyHost h, List<Army> going, int tx, int tz)
    {
        h.Sided.Clear();
        foreach (var a in going) h.Sided.Add(a.Id);
        // The way they come from: from the target toward the middle of their main bodies.
        long mx = 0, mz = 0;
        foreach (var a in going) { mx += a.PosX; mz += a.PosZ; }
        mx /= going.Count;
        mz /= going.Count;
        long bx = mx - tx, bz = mz - tz;
        long len = IntMath.ISqrt(bx * bx + bz * bz);
        if (len == 0) (bx, bz, len) = (0, -1, 1);
        // Each army's place across that way (left to right), ties to the lower id.
        var order = new List<(long Across, int Id, Army A)>();
        foreach (var a in going)
        {
            long qx = a.PosX - tx, qz = a.PosZ - tz;
            order.Add((qx * bz - qz * bx, a.Id, a));
        }
        order.Sort((p, q) => p.Across != q.Across ? p.Across.CompareTo(q.Across) : p.Id.CompareTo(q.Id));
        int n = System.Math.Min(order.Count, MaxSides);
        // Offsets in steps of 30 degrees: two armies at -60 and +60; more fan out 60 apart, centred.
        int span = n == 2 ? SideAngle / 60 : n - 1;
        int step = n == 1 ? 0 : 2 * span / (n - 1);
        for (int k = 0; k < order.Count; k++)
        {
            int off = -span + (k % MaxSides) * step;
            int r = ((off % 12) + 12) % 12;
            long c = Cos30[r], s = Sin30[r];
            // Rotate the way by off * 30 degrees (the sign so that the leftmost army takes the leftmost side).
            long rx = (bx * c + bz * s) / 1024, rz = (-bx * s + bz * c) / 1024;
            int sx = (int)System.Math.Clamp(tx + rx * SideDistance / len, 0, _sim.World.SizeX - 1);
            int sz = (int)System.Math.Clamp(tz + rz * SideDistance / len, 0, _sim.World.SizeZ - 1);
            var a = order[k].A;
            (a.SideX, a.SideZ) = Ground(sx, sz);
        }
    }

    /// <summary>The walkable column nearest (x, z), or (x, z) itself with none.</summary>
    private (int X, int Z) Ground(int x, int z)
    {
        var g = _sim.Walkable;
        int n = g.NearestNode(x, z, -1);
        return n < 0 ? (x, z) : (g.ColumnX(n), g.ColumnZ(n));
    }

    /// <summary>True if the waiting army is set upon: at least <see cref="SprungPercent"/> of its main body is fighting.</summary>
    private bool SetUpon(Army a)
    {
        int body = 0, fighting = 0;
        foreach (var m in a.Roll)
        {
            if (!m.InBody || U.IndexOf(m.Id) is var i && i < 0) continue;
            body++;
            if (U.Target[i] != 0) fighting++;
        }
        return body > 0 && fighting * 100 >= body * SprungPercent;
    }

    /// <summary>The host strikes together: every army of the joint attack goes in at once, war drums beating.</summary>
    private void Strike(ArmyHost h, List<Army> all)
    {
        h.Struck = true;
        foreach (var a in all)
        {
            if (a.Joint == JointStep.Helping) continue;
            a.Joint = JointStep.Striking;
            a.Fresh = true;
            // The other armies of the host may not have stepped yet this tick, so their rolls can still hold the fallen.
            var fit = Fit(a);
            fit.RemoveAll(i => i < 0);
            if (fit.Count > 0) Issue(new ChargeCommand(a.Owner, Ids(fit)));
        }
    }

    /// <summary>
    /// For an army in a joint attack that has not struck yet: its main body marches to its side, or waits there, facing the
    /// target, fighting what comes. True if it took the army's orders this step.
    /// </summary>
    private bool Gather(Army a, List<int> body)
    {
        if (a.Goal != ArmyGoal.AttackTown || a.Joint is not (JointStep.Closing or JointStep.Waiting)) return false;
        var target = a.Target != 0 ? _sim.Buildings.Get(a.Target) : null;
        if (target == null) return false;
        int tx = (target.X + target.MaxX) / 2, tz = (target.Z + target.MaxZ) / 2;
        var go = new List<int>();
        foreach (int i in body)
            if (Far(U.X[i].FloorToInt(), U.Z[i].FloorToInt(), a.SideX, a.SideZ, HoldRadius)) go.Add(i);
        if (go.Count > 0) March(a, go, a.SideX, a.SideZ, tx, tz);
        return true;
    }

    // --- Help --------------------------------------------------------------------------------------

    /// <summary>
    /// Sends help to the armies of the host that are losing: for each (in ascending id), the armies of the host free to help
    /// march to it, nearest first, until with it they outweigh the enemy there by <see cref="ReengagePercent"/>. A helper
    /// goes back to its goal once the ally is out of trouble, gone, or out of the host.
    /// </summary>
    private void Help(ArmyHost h)
    {
        // Helpers whose help is no longer needed go back to their goal.
        foreach (int id in h.Ids)
        {
            var a = Get(id)!;
            if (a.Joint != JointStep.Helping) continue;
            var ally = Get(a.HelpFor);
            if (ally == null || ally.Host != h.Id || a.State != ArmyState.Advancing || !InTrouble(ally, out _) && Enemy(a.Owner, ally.PosX, ally.PosZ, out _, out _) == 0)
                StopHelping(a);
        }
        foreach (int id in h.Ids)
        {
            var ally = Get(id)!;
            if (!InTrouble(ally, out long threat)) continue;
            long ours = BodyPower(ally);
            var free = new List<(long D, int Id, Army A)>();
            foreach (int other in h.Ids)
            {
                var b = Get(other)!;
                if (b == ally) continue;
                if (b.Joint == JointStep.Helping && b.HelpFor == ally.Id) { ours += BodyPower(b); continue; }
                if (!FreeToHelp(b)) continue;
                long d = Dist2(b.PosX, b.PosZ, ally.PosX, ally.PosZ);
                if (d > (long)HelpReach * HelpReach) continue;
                free.Add((d, b.Id, b));
            }
            free.Sort((p, q) => p.D != q.D ? p.D.CompareTo(q.D) : p.Id.CompareTo(q.Id));
            foreach (var (_, _, b) in free)
            {
                if (ours * 100 >= threat * ReengagePercent) break;
                b.Joint = JointStep.Helping;
                b.HelpFor = ally.Id;
                b.Fresh = true;
                ours += BodyPower(b);
            }
        }
    }

    /// <summary>
    /// True if the army needs help: it fell back outmatched not long ago (within the regroup wait), or it is fighting with the
    /// enemy at <see cref="LosingPercent"/> of its main body or more. <paramref name="threat"/> is the enemy weight there.
    /// </summary>
    private bool InTrouble(Army a, out long threat)
    {
        threat = 0;
        if (a.Count == 0) return false;
        if (a.State == ArmyState.FallingBack && a.RegroupUntil > _sim.Tick)
        {
            threat = a.Threat;
            return threat > 0;
        }
        if (a.State != ArmyState.Advancing || a.Goal == ArmyGoal.None) return false;
        long ours = BodyPower(a);
        threat = Enemy(a.Owner, a.PosX, a.PosZ, out _, out _);
        return threat > 0 && threat * 100 >= ours * LosingPercent && Fighting(a);
    }

    /// <summary>True if some soldier of the army's main body is fighting.</summary>
    private bool Fighting(Army a)
    {
        foreach (var m in a.Roll)
            if (m.InBody && U.IndexOf(m.Id) is var i && i >= 0 && U.Target[i] != 0) return true;
        return false;
    }

    /// <summary>True if the army can go and help an ally: going about a goal, not in trouble or at grips itself, not already helping, and with soldiers.</summary>
    private bool FreeToHelp(Army b)
    {
        if (b.Count == 0 || b.State != ArmyState.Advancing || b.Joint == JointStep.Helping) return false;
        if (b.Joint == JointStep.Striking || SetUpon(b)) return false; // its own fight first
        return !InTrouble(b, out _);
    }

    private void StopHelping(Army a)
    {
        a.Joint = JointStep.None;
        a.HelpFor = 0;
        a.Fresh = true;
    }

    /// <summary>The weight of the army's main body (see <see cref="Power"/>).</summary>
    private long BodyPower(Army a)
    {
        long p = 0;
        foreach (var m in a.Roll)
            if (m.InBody && U.IndexOf(m.Id) is var i && i >= 0) p += Power(i);
        return p;
    }

    /// <summary>For an army helping an ally: its main body marches on the ally's main body, fighting what it meets.</summary>
    private bool GoHelp(Army a, List<int> body)
    {
        if (a.Joint != JointStep.Helping || Get(a.HelpFor) is not { } ally) return false;
        if (body.Count == 0) return true;
        // Where the ally fights: the enemy round it if there is any, else the ally itself.
        Enemy(a.Owner, ally.PosX, ally.PosZ, out int ex, out int ez);
        March(a, body, ex, ez, ex + ex - a.PosX, ez + ez - a.PosZ);
        return true;
    }

    /// <summary>
    /// The weight of the main bodies of the other armies of the army's host within <see cref="SizeUpRadius"/> of column
    /// (x, z): allies standing by it, which it counts as its own when it reads the battle.
    /// </summary>
    private long Allies(Army a, int x, int z)
    {
        long p = Rescuers(a, x, z); // armies come to its rescue, or the one it came for (ArmySystem.Rescue.cs)
        if (HostOf(a) is not { } h) return p;
        foreach (int id in h.Ids)
        {
            if (id == a.Id || Get(id) is not { } b || b.State != ArmyState.Advancing) continue;
            if (Far(b.PosX, b.PosZ, x, z, SizeUpRadius)) continue;
            p += BodyPower(b);
        }
        return p;
    }

    private void MixHosts(System.Action<long> mix)
    {
        mix(_nextHost);
        mix(_hosts.Count);
        foreach (var h in _hosts)
        {
            mix(h.Id); mix(h.Owner); mix(h.X); mix(h.Z); mix(h.Target); mix(h.Struck ? 1 : 0); mix(h.WaitFrom);
            mix(h.Ids.Count);
            foreach (int id in h.Ids) mix(id);
            mix(h.Sided.Count);
            foreach (int id in h.Sided) mix(id);
        }
    }
}
