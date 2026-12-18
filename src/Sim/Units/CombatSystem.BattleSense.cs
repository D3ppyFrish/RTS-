namespace Rts.Sim.Units;

/// <summary>
/// Battle sense (see "Battle sense" in docs/rules.md): how a player's soldier picks whom to fight on its own. It does
/// not simply take the nearest enemy it sees; it weighs each by how near it is (<see cref="TargetWeight"/>): an enemy it
/// can hit from where it stands, one its role is strong against and one nearly dead count as nearer, and one that
/// cannot fight back (a worker, a caravan) or has broken and runs as further, so soldiers fight soldiers first, finish the wounded and go for
/// the enemies they beat. A soldier chasing a target out of its reach turns on an enemy it can hit now
/// (<see cref="BetterTarget"/>) instead of walking past it. Wild monsters keep to the nearest. All is worked out from
/// the state of the tick, so there is nothing to keep.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Weight (percent of the squared distance) of an enemy unit i can hit from where it stands.</summary>
    public const int InReachWeight = 25;

    /// <summary>Weight of an enemy whose role unit i's role is strong against (see <c>data/roles.json</c>).</summary>
    public const int StrongWeight = 50;

    /// <summary>Weight of an enemy down to a third of its hit points or less: finish it off.</summary>
    public const int WoundedWeight = 50;

    /// <summary>Weight of an enemy that cannot fight back (a worker, a caravan, a cart): soldiers fight soldiers first.</summary>
    public const int HarmlessWeight = 300;

    /// <summary>Weight of an enemy that has broken and runs: let it go and fight those still fighting.</summary>
    public const int RoutingWeight = 400;

    /// <summary>True if unit i weighs its targets (a player's unit), false if it takes the nearest (wild monsters).</summary>
    private bool Sensible(int i) => U.Owner[i] < Simulation.WildPlayer && U.Town[i] == 0;

    /// <summary>
    /// The squared distance d from unit i to enemy j, weighed for battle sense: lower is a better target. Weights
    /// multiply, so a wounded enemy i is strong against, within its reach, counts as very near indeed.
    /// </summary>
    public Fix64 TargetWeight(int i, UnitDef def, int j, Fix64 d)
    {
        var u = U;
        var target = Def(j);
        int w = 100;
        Fix64 reach = Reach(i, def, j);
        if (d <= reach * reach && (def.IsRanged || System.Math.Abs(u.Y[i] - u.Y[j]) <= MeleeHeight)) w = w * InReachWeight / 100;
        if (Rules.StrongAgainst(def.Role, target.Role)) w = w * StrongWeight / 100;
        if (u.Rout[j] > 0) w = w * RoutingWeight / 100;
        else if (u.Hp[j] * 3 <= _sim.MaxHpOf(j)) w = w * WoundedWeight / 100;
        if (!target.CanAttack || target.Role is UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler) w = w * HarmlessWeight / 100;
        return w == 100 ? d : d * w / 100;
    }

    /// <summary>
    /// For a unit chasing target t it cannot reach yet: an enemy it can hit from where it stands, worth turning on
    /// instead (the best by <see cref="TargetWeight"/>), or -1. Only on its own fights (not an attack order, a guard
    /// or holding its ground), a few times a second.
    /// </summary>
    private int BetterTarget(int i, UnitDef def, int t)
    {
        var u = U;
        if (!Sensible(i) || (_sim.Tick + u.Id[i]) % AcquireInterval != 0) return -1;
        if (u.Combat[i] is CombatOrder.Attack or CombatOrder.Guard || HoldsGround(i, u.Combat[i])) return -1;
        if (Within(i, t, Reach(i, def, t)) && (def.IsRanged || System.Math.Abs(u.Y[i] - u.Y[t]) <= MeleeHeight)) return -1;
        int n = Nearest(i, def);
        if (n < 0 || n == t || TooClose(i, def, n)) return -1;
        int dy = u.Y[i] - u.Y[n];
        if (!def.IsRanged && System.Math.Abs(dy) > MeleeHeight) return -1;
        return Within(i, n, Reach(i, def, n)) ? n : -1;
    }
}
