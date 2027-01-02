using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>Where an army attacking a town stands with getting in (see <c>ArmySystem.Siege.cs</c>).</summary>
public enum SiegeStep : byte
{
    /// <summary>Not near a town, not attacking one, or the siege plan is off.</summary>
    None = 0,
    /// <summary>Near the town, with a way in on foot (no wall, a gap, a way round, a ladder up): it simply attacks.</summary>
    WayIn,
    /// <summary>Walled out: breaking through the wall section or gate it picked (<see cref="Army.Breach"/>).</summary>
    Breaching,
    /// <summary>Walled out, with a ladder or a siege tower's bridge of its own up: its soldiers climb over while the breach goes on.</summary>
    Escalade,
    /// <summary>The way in just opened (the breach fell, or a way was found): the whole army pours through at the town.</summary>
    Pouring,
}

/// <summary>
/// The siege plan (an army attacking a town, <see cref="Army.Siege"/>): once the army is within <see cref="SiegeReach"/> of
/// the building it is attacking, it looks (every <see cref="WalledSeconds"/>, or when the ground changes) whether its main
/// body can walk to it at all. With a way in (no wall, a gap, a way round, an open ladder) it attacks as ever. Walled out,
/// it works out how to get in with what it has, instead of every soldier milling at the wall on its own:
/// <list type="bullet">
/// <item>It picks one breach (<see cref="PickBreach"/>): the wall section or gate of the town's owner the player has seen
/// and can get at from outside, with the shortest way through it to the target, the most damaged first, a gate first when
/// it has rams, and away from enemy towers.</item>
/// <item>Its rams, sappers and siege soldiers and its melee break that one breach together; its catapults first shoot the
/// enemy towers that cover the breach, then the breach itself, backing off from soldiers in their dead ground.</item>
/// <item>A few melee soldiers (<see cref="ScreenSoldiers"/>) screen the engines from enemy soldiers that come at them.</item>
/// <item>Its archers and casters stand covering the breach from <see cref="CoverDistance"/> back, shooting defenders on the
/// wall, rather than plinking at stone.</item>
/// <item>Its siege towers roll up to a wall section beside the breach and lower their bridges; with no tower and no ram,
/// its sappers raise a ladder by the breach (<see cref="ArmyLadders"/> at most). Once a bridge or ladder of its own is up,
/// its idle melee climb over and on at the target, while the breach goes on.</item>
/// <item>When the breach falls and the target can be walked to, the whole army is sent at it at once (it pours through).</item>
/// </list>
/// It acts only through the commands a player could give, and only on soldiers with nothing to do (and the whole army
/// when the plan changes), like the rest of the army's orders. On for a new army; <see cref="ArmySiegeCommand"/> turns it
/// off, and the army attacks the town as before. All numbers are first guesses.
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>Columns from its target within which an army attacking a town looks at how to get in.</summary>
    public const int SiegeReach = 32;
    /// <summary>How often (seconds) it looks again whether it can walk to the target, if the ground has not changed.</summary>
    public const int WalledSeconds = 3;
    /// <summary>How far round the army and its target (columns) the look for a way in goes.</summary>
    private const int WalledMargin = 16;
    /// <summary>The most places the look for a way in visits before it gives up and takes the way as open.</summary>
    private const int WalledNodes = 60_000;
    /// <summary>How far round its target (columns) it looks for a wall section or gate to break.</summary>
    public const int BreachReach = TownRadius;
    /// <summary>An enemy tower this close to a wall section (columns) covers it: the section counts as further off by <see cref="TowerPenalty"/>.</summary>
    public const int TowerCover = 8, TowerPenalty = 10;
    /// <summary>With rams, a gate counts as this many columns nearer than it is: a ram breaks it twice as fast.</summary>
    public const int GateBonus = 12;
    /// <summary>A section's damage, in percent of its full health, counts as this many columns nearer for every 10 percent lost.</summary>
    public const int DamageColumnsPer10 = 2;
    /// <summary>Enemy soldiers this close (columns) to one of its siege machines are fought by up to <see cref="ScreenSoldiers"/> of its melee.</summary>
    public const int ScreenRadius = 9, ScreenSoldiers = 4;
    /// <summary>A catapult shoots enemy towers within this many columns past its range, if they are within <see cref="TowerCover"/> of the breach.</summary>
    public const int SiegeLook = 4;
    /// <summary>A catapult with an enemy soldier in its dead ground backs off this many columns.</summary>
    public const int SiegeBackOff = 8;
    /// <summary>Its archers and casters stand this many columns back from the breach (less if their range is shorter).</summary>
    public const int CoverDistance = 7;
    /// <summary>Ladders it raises at most in one siege, and how many sappers raise each.</summary>
    public const int ArmyLadders = 2, LadderSappers = 2;
    /// <summary>A ladder not up after this long (or thrown down) is given up; another may be raised after <see cref="LadderAgainSeconds"/>.</summary>
    public const int LadderGiveUpSeconds = 40, LadderAgainSeconds = 15;
    /// <summary>How long (seconds) the army shows that it is pouring through once the way opens.</summary>
    public const int PourSeconds = 10;
    /// <summary>How far (columns) from the breach a siege tower looks for a wall section to roll up to.</summary>
    public const int TowerReach = 6;

    /// <summary>Turns the siege plan on or off for the player's army; off, it attacks a town as before.</summary>
    internal void Apply(ArmySiegeCommand c)
    {
        var a = Get(c.Army);
        if (a == null || a.Owner != c.PlayerId || a.Siege == c.On) return;
        a.Siege = c.On;
        EndSiege(a);
        a.Fresh = true;
    }

    /// <summary>Forgets the siege: a new goal, the plan turned off, or nothing left to attack.</summary>
    private static void EndSiege(Army a, bool keepWay = false)
    {
        a.Step = SiegeStep.None;
        a.Breach = 0;
        a.UnreachedIds.Clear();
        a.Tower = 0;
        a.LadderX = a.LadderZ = -1;
        a.LadderAt = 0;
        a.LaddersRaised = 0;
        a.PourUntil = 0;
        a.WalledTick = -1;
        if (!keepWay) ForgetWay(a);
    }

    /// <summary>
    /// The siege plan for an army attacking a town (see the top of this file): true if it gave the main body's idle soldiers
    /// (indexes) their orders; false if the army simply attacks <paramref name="target"/> as ever (far off, a way in, the plan off).
    /// </summary>
    private bool Besiege(Army a, Building target, List<int> body)
    {
        // Bombarding, it waits further back, out of the towers' reach (ArmySystem.Approach.cs).
        int reach = SiegeReach + (a.Using == SiegeApproach.Bombard ? BombardStandOff : 0);
        int far = target.ColumnDistance(a.PosX, a.PosZ);
        if (!a.Siege || far > reach)
        {
            if (a.Step != SiegeStep.None) EndSiege(a, keepWay: true);
            // The way in it picked is kept while it stays near (its main body's middle wanders in and out of reach).
            if ((!a.Siege || far > reach + WayMargin) && a.Using != SiegeApproach.Auto) ForgetWay(a);
            return false;
        }
        long tick = _sim.Tick;
        bool walled = Walled(a, target);
        if (!walled)
        {
            if (a.Step is SiegeStep.Breaching or SiegeStep.Escalade)
            {
                // The way is open: everyone, not only the idle, goes for the target at once.
                a.Step = SiegeStep.Pouring;
                a.PourUntil = tick + PourSeconds * Tps;
                a.Fresh = true;
            }
            else if (a.Step != SiegeStep.Pouring || tick >= a.PourUntil) a.Step = SiegeStep.WayIn;
            a.Breach = 0;
            // Walled out again later (an inner wall), the way in it takes there is watched afresh (ArmySystem.Approach.cs).
            a.WayTick = tick;
            if (a.Dig == TunnelDig.Open) LoseTunnel(a, 0);
            return false;
        }

        var u = U;
        var kit = KitOf(a);
        bool rams = kit.Rams;

        var breach = a.Breach != 0 && _sim.Buildings.Get(a.Breach) is { } kept && !kept.Planned && kept.Owner == target.Owner ? kept
            : PickBreach(a, target, rams, a.Approach == SiegeApproach.Auto);
        if (breach != null && breach.Id == a.Breach && Unreachable(a, breach, tick))
        {
            // Nobody has struck it in all this while (rubble heaped or craters dug at its foot, nowhere to stand by it): another.
            a.UnreachedIds.Add(breach.Id);
            breach = PickBreach(a, target, rams, a.Approach == SiegeApproach.Auto);
        }
        if (breach == null)
        {
            // Walled out with nothing it knows of to break: attack as before, and let each soldier find its own way.
            a.Step = SiegeStep.WayIn;
            a.Breach = 0;
            return false;
        }
        if (breach.Id != a.Breach || a.Step is SiegeStep.None or SiegeStep.WayIn or SiegeStep.Pouring)
        {
            // A new breach (the last fell into a thick wall, or the siege starts): the whole army takes its place.
            if (a.Step != SiegeStep.Escalade) a.Step = SiegeStep.Breaching;
            a.Breach = breach.Id;
            a.BreachSince = tick;
            a.Fresh = true;
        }

        // How it means to get in (ArmySystem.Approach.cs): break through, over the wall, under it, or the towers first.
        var way = Way(a, target, breach, kit, body);
        bool bombard = way == SiegeApproach.Bombard, under = way == SiegeApproach.Tunnel, climbing = way == SiegeApproach.Escalade;
        bool mining = way == SiegeApproach.Undermine;
        if (under) StepTunnel(a, breach, body);
        if (mining) StepMine(a, breach, body);

        // A ladder or a siege tower's bridge of the army's own, up: the melee climb over.
        var over = bombard || under || mining ? null : Escalade(a, breach, kit.Tower, body, climbing);
        a.Step = over != null ? SiegeStep.Escalade : SiegeStep.Breaching;

        int bx = (breach.X + breach.MaxX) / 2, bz = (breach.Z + breach.MaxZ) / 2;
        int tx = (target.X + target.MaxX) / 2, tz = (target.Z + target.MaxZ) / 2;
        // Where the army waits while it does not break the wall: out of the towers' reach while bombarding, by the tunnel's
        // mouth while tunnelling, at the foot of the wall while going over it.
        var (wx, wz) = bombard ? Stage(a.PosX, a.PosZ, bx, bz, BombardStandOff)
            : under && a.Crossing is { } cr ? Stage(a.PosX, a.PosZ, cr.Mouth.X, cr.Mouth.Z, WaitBack)
            : mining ? Stage(a.PosX, a.PosZ, bx, bz, MineWaitBack)
            : Stage(a.PosX, a.PosZ, bx, bz, WaitBack);
        (wx, wz) = (Math.Clamp(wx, 0, _sim.World.SizeX - 1), Math.Clamp(wz, 0, _sim.World.SizeZ - 1));
        var wait = new List<int>();
        var towers = bombard ? CoveringTowers(a, breach) : null;
        var threats = new List<int>();
        var hit = new List<int>();
        var shots = new SortedDictionary<int, List<int>>();
        var climb = new List<int>();
        var onward = new List<int>();
        var melee = new List<int>();
        // Its siege machines, busy or not: catapults pick their mark afresh, and any machine with a foe at it calls the screen.
        foreach (var m in a.Roll)
        {
            if (!m.InBody) continue;
            int i = u.IndexOf(m.Id);
            var def = _sim.Content.Units[u.Def[i]];
            if (!def.Machine) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if (!def.IsRanged)
            {
                int near = NearestFoe(a.Owner, x, z, ScreenRadius);
                if (near >= 0 && !threats.Contains(near)) threats.Add(near);
                continue;
            }
            // A catapult: out of its dead ground first, then the towers covering the breach, then the breach.
            int close = NearestFoe(a.Owner, x, z, def.MinRange.FloorToInt() + 2);
            if (close >= 0)
            {
                if (!threats.Contains(close)) threats.Add(close);
                if (u.Order[i] != UnitOrder.Move)
                {
                    var (ax, az) = Stage(2 * x - u.X[close].FloorToInt(), 2 * z - u.Z[close].FloorToInt(), x, z, SiegeBackOff);
                    Issue(new MoveCommand(a.Owner, new[] { m.Id }, Math.Clamp(ax, 0, _sim.World.SizeX - 1), Math.Clamp(az, 0, _sim.World.SizeZ - 1)));
                }
                continue;
            }
            int foe = NearestFoe(a.Owner, x, z, ScreenRadius);
            if (foe >= 0 && !threats.Contains(foe)) threats.Add(foe);
            // Bombarding, it goes for the covering tower nearest it, however far; otherwise one within reach first.
            int goal = bombard && Nearest(towers!, x, z) is { } aim ? aim.Id : CoveringTower(a, breach, x, z, def.Range.FloorToInt() + SiegeLook)?.Id ?? breach.Id;
            if (bombard && _sim.Buildings.Get(goal) is { } mark && mark.ColumnDistance(x, z) > def.Range.FloorToInt() - 1)
            {
                // Out of range of a tower behind the wall it cannot walk to: it rolls up to just inside its range first.
                if (u.Order[i] != UnitOrder.Move)
                {
                    var (rx, rz) = Stage(x, z, (mark.X + mark.MaxX) / 2, (mark.Z + mark.MaxZ) / 2, Math.Max(1, def.Range.FloorToInt() - 2));
                    Issue(new MoveCommand(a.Owner, new[] { m.Id }, Math.Clamp(rx, 0, _sim.World.SizeX - 1), Math.Clamp(rz, 0, _sim.World.SizeZ - 1)));
                }
                continue;
            }
            if (u.TargetBuilding[i] == goal && u.Combat[i] == CombatOrder.Attack) continue;
            if (!shots.TryGetValue(goal, out var list)) shots[goal] = list = new List<int>();
            list.Add(m.Id);
        }
        foreach (int i in body)
        {
            int id = u.Id[i];
            var def = _sim.Content.Units[u.Def[i]];
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if (def.SiegeTower || id == a.Tower || def.Machine && def.IsRanged) continue; // see Escalade, and above
            if (_sim.Economy.WallUnder(i) is { } top && _sim.Truces.Hostile(a.Owner, top.Owner))
            {
                // Up on their wall (over a ladder, a bridge or a ramp): on at the target, climbing down inside.
                onward.Add(i);
                continue;
            }
            if (def.Machine || def.Role is UnitRole.Sapper || def.Role is UnitRole.Siege)
            {
                // Rams, sappers and siege soldiers break the breach (sappers raising a ladder are busy, see Escalade);
                // bombarding, they wait out of the towers' reach; undermining, out from under the wall that is coming down.
                if (bombard || mining) wait.Add(i);
                else if (u.TargetBuilding[i] != breach.Id) hit.Add(i);
                continue;
            }
            if (def.IsRanged && bombard)
            {
                wait.Add(i);
                continue;
            }
            if (def.IsRanged)
            {
                // Archers and casters cover the breach from behind, shooting whoever stands on the wall.
                int back = Math.Max(2, Math.Min(CoverDistance, def.Range.FloorToInt() - 1));
                var (cx, cz) = Stage(a.PosX, a.PosZ, bx, bz, back);
                if (Far(x, z, cx, cz, 2)) Issue(new AttackMoveCommand(a.Owner, new[] { id }, Math.Clamp(cx, 0, _sim.World.SizeX - 1), Math.Clamp(cz, 0, _sim.World.SizeZ - 1)));
                continue;
            }
            melee.Add(i);
        }
        foreach (var (goal, list) in shots) Issue(new AttackBuildingCommand(a.Owner, list.ToArray(), goal));

        // The screen: melee already fighting a threat stay on it, then the nearest idle ones go for the first.
        if (threats.Count > 0)
        {
            int screening = 0;
            foreach (var m in a.Roll)
            {
                if (!m.InBody) continue;
                int i = u.IndexOf(m.Id);
                int t = u.Target[i] != 0 ? u.IndexOf(u.Target[i]) : -1;
                if (t >= 0 && threats.Contains(t)) screening++;
            }
            int fx = u.X[threats[0]].FloorToInt(), fz = u.Z[threats[0]].FloorToInt();
            melee.Sort((p, q) =>
            {
                int c = Dist2(u.X[p].FloorToInt(), u.Z[p].FloorToInt(), fx, fz).CompareTo(Dist2(u.X[q].FloorToInt(), u.Z[q].FloorToInt(), fx, fz));
                return c != 0 ? c : u.Id[p].CompareTo(u.Id[q]);
            });
            int send = Math.Min(Math.Max(0, ScreenSoldiers - screening), melee.Count);
            if (send > 0)
            {
                Issue(new AttackCommand(a.Owner, Ids(melee.GetRange(0, send)), u.Id[threats[0]]));
                melee.RemoveRange(0, send);
            }
        }
        foreach (int i in melee)
        {
            if (over != null) climb.Add(i);
            else if (bombard || under || climbing || mining) wait.Add(i);
            else if (u.TargetBuilding[i] != breach.Id) hit.Add(i);
        }
        if (hit.Count > 0) Issue(new AttackBuildingCommand(a.Owner, Ids(hit), breach.Id));
        wait.RemoveAll(i => !Far(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), wx, wz, 3));
        if (wait.Count > 0) Issue(new AttackMoveCommand(a.Owner, Ids(wait), wx, wz));
        if (climb.Count > 0 && over is var (fx2, fz2, top2)) Issue(new MoveCommand(a.Owner, Ids(climb), fx2, fz2, top2));
        if (onward.Count > 0) Issue(new AttackMoveCommand(a.Owner, Ids(onward), tx, tz));
        return true;
    }

    /// <summary>
    /// True if the army's main body cannot walk to the target: no way on foot from where the soldier nearest its middle
    /// stands to a column beside the target, within <see cref="WalledMargin"/> round the two (someone else's gates are
    /// shut). Looked at again every <see cref="WalledSeconds"/>, or at once when the ground changes or the target does.
    /// </summary>
    private bool Walled(Army a, Building target)
    {
        var g = _sim.Walkable;
        long tick = _sim.Tick;
        if (a.WalledTick >= 0 && a.WalledTarget == target.Id && a.WalledVersion == g.Version && tick - a.WalledTick < WalledSeconds * Tps)
            return a.WalledResult;
        a.WalledTick = tick;
        a.WalledTarget = target.Id;
        a.WalledVersion = g.Version;
        a.WalledResult = false;

        var u = U;
        int start = -1;
        long best = long.MaxValue;
        foreach (var m in a.Roll)
        {
            if (!m.InBody) continue;
            int i = u.IndexOf(m.Id);
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            long d = Dist2(x, z, a.PosX, a.PosZ);
            if (d >= best) continue;
            int node = g.NearestNode(x, z, u.Y[i]);
            if (node < 0) continue;
            (best, start) = (d, node);
        }
        if (start < 0) return false;
        int x0 = Math.Max(0, Math.Min(a.PosX, target.X) - WalledMargin), x1 = Math.Min(g.SizeX - 1, Math.Max(a.PosX, target.MaxX) + WalledMargin);
        int z0 = Math.Max(0, Math.Min(a.PosZ, target.Z) - WalledMargin), z1 = Math.Min(g.SizeZ - 1, Math.Max(a.PosZ, target.MaxZ) + WalledMargin);
        var seen = new HashSet<int> { start };
        var open = new Queue<int>();
        open.Enqueue(start);
        while (open.Count > 0)
        {
            int n = open.Dequeue();
            int cx = g.ColumnX(n), cz = g.ColumnZ(n);
            if (target.ColumnDistance(cx, cz) <= 1 && !target.Covers(cx, cz)) return false;
            for (int d = 0; d < 8; d++)
            {
                int s = g.Step(n, d);
                if (s < 0 || seen.Contains(s)) continue;
                int sx = g.ColumnX(s), sz = g.ColumnZ(s);
                if (sx < x0 || sx > x1 || sz < z0 || sz > z1) continue;
                if (g.Gated(sx, sz) && _sim.Buildings.GateOwner(sx, sz) is var owner && owner >= 0 && owner != a.Owner) continue;
                seen.Add(s);
                if (seen.Count > WalledNodes) return false; // too far to tell: as open, and each soldier finds its own way
                open.Enqueue(s);
            }
        }
        a.WalledResult = true;
        return true;
    }

    /// <summary>
    /// The wall section or gate to break: of the target's owner, within <see cref="BreachReach"/> of the target, seen by the
    /// player and one the main body can get at from its side (see <see cref="CombatSystem.Exposed"/>; with none, any). The
    /// shortest way from the main body through it to the target wins, where every 10 percent of its health lost counts
    /// <see cref="DamageColumnsPer10"/> columns nearer, a gate <see cref="GateBonus"/> nearer when the army has rams, and
    /// each enemy tower within <see cref="TowerCover"/> of it <see cref="TowerPenalty"/> further; ties to the straighter way
    /// (the least squared distance from the main body to it and from it to the target), then the lower id.
    /// Null if there is none.
    /// </summary>
    public Building? PickBreach(Army a, Building target, bool rams, bool defenders = false)
    {
        // Picking by itself (ArmySystem.Approach.cs), it counts the defenders it sees on and by each section, and goes round to a weaker one.
        var foes = defenders ? Defenders(a, target) : null;
        Building? best = null;
        bool bestExposed = false;
        long bestCost = long.MaxValue, bestAhead = long.MaxValue;
        foreach (var w in _sim.Buildings.All)
        {
            if (!w.Def.IsWall || w.Planned || w.Owner != target.Owner || target.ColumnDistance(w.X, w.Z) > BreachReach || a.UnreachedIds.Contains(w.Id)) continue;
            if (_sim.Vision.At(a.Owner, w.X, w.Z) == Sight.Unseen) continue;
            int d = w.ColumnDistance(a.PosX, a.PosZ);
            bool exposed = _sim.Combat.Exposed(w, a.PosX, a.PosZ, d);
            if (bestExposed && !exposed) continue;
            long cost = 10L * (d + target.ColumnDistance(w.X, w.Z));
            int lost = w.MaxHealth <= 0 ? 0 : 100 - w.Health * 100 / w.MaxHealth;
            cost -= lost * DamageColumnsPer10;
            if (rams && w.Def.Kind == BuildingKind.Gate) cost -= 10L * GateBonus;
            foreach (var t in _sim.Buildings.All)
                if (t.Def.Kind == BuildingKind.Tower && !t.Planned && t.Owner == w.Owner && t.ColumnDistance(w.X, w.Z) <= TowerCover) cost += 10L * TowerPenalty;
            if (foes != null)
                foreach (var (fx, fz) in foes)
                    if (w.ColumnDistance(fx, fz) <= DefenderReach) cost += 10L * DefenderColumns;
            // Ties to the straighter way (not round a corner), then the lower id.
            long ahead = Dist2(w.X, w.Z, a.PosX, a.PosZ) + target.CentreDistance2(w.X, w.Z);
            if (exposed == bestExposed && (cost != bestCost ? cost > bestCost : ahead != bestAhead ? ahead > bestAhead : best != null && w.Id > best.Id)) continue;
            (best, bestExposed, bestCost, bestAhead) = (w, exposed, cost, ahead);
        }
        return best;
    }

    /// <summary>How long (seconds) an army breaking through goes without any of its soldiers getting to its breach before it gives that section up for another.</summary>
    public const int UnreachedSeconds = 30;

    /// <summary>
    /// True if the army has broken at <paramref name="breach"/> (with nothing else to do: not bombarding, tunnelling or
    /// climbing) for <see cref="UnreachedSeconds"/> and none of its soldiers sent at it has stood by it in that while (within
    /// 2 columns): they cannot get at it.
    /// </summary>
    private bool Unreachable(Army a, Building breach, long tick)
    {
        var u = U;
        foreach (var m in a.Roll)
        {
            int i = u.IndexOf(m.Id);
            if (i >= 0 && u.TargetBuilding[i] == breach.Id && breach.ColumnDistance(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) <= 2)
            {
                a.BreachReached = tick;
                return false;
            }
        }
        if (a.Using is SiegeApproach.Bombard or SiegeApproach.Tunnel or SiegeApproach.Escalade || a.Step == SiegeStep.Escalade) return false;
        return tick - Math.Max(a.BreachSince, a.BreachReached) >= UnreachedSeconds * (long)Tps;
    }

    /// <summary>Where the enemy soldiers the player sees within <see cref="BreachReach"/> + <see cref="DefenderReach"/> of the target stand (columns).</summary>
    private List<(int X, int Z)> Defenders(Army a, Building target)
    {
        var u = U;
        var list = new List<(int X, int Z)>();
        int r = BreachReach + DefenderReach;
        for (int t = 0; t < u.Count; t++)
        {
            if (u.Hp[t] <= 0 || u.Aboard[t] != 0 || u.Subdued[t] || u.Rout[t] > 0 || u.Owner[t] != target.Owner) continue;
            var def = _sim.Content.Units[u.Def[t]];
            if (!def.CanAttack || def.Role == UnitRole.Worker || def.IsGame) continue;
            int x = u.X[t].FloorToInt(), z = u.Z[t].FloorToInt();
            if (target.ColumnDistance(x, z) > r || !_sim.Vision.SeesUnit(a.Owner, t)) continue;
            list.Add((x, z));
        }
        return list;
    }

    /// <summary>The building of <paramref name="list"/> nearest (x, z) (ties to the lower id); null if the list is empty.</summary>
    private static Building? Nearest(List<Building> list, int x, int z)
    {
        Building? best = null;
        long bestD = long.MaxValue;
        foreach (var b in list)
        {
            long d = b.CentreDistance2(x, z);
            if (d > bestD || d == bestD && best != null && b.Id > best.Id) continue;
            (best, bestD) = (b, d);
        }
        return best;
    }

    /// <summary>The enemy tower within <paramref name="reach"/> of (x, z) and <see cref="TowerCover"/> of the breach that the player has seen, nearest (x, z); null if none.</summary>
    private Building? CoveringTower(Army a, Building breach, int x, int z, int reach)
    {
        Building? best = null;
        long bestD = long.MaxValue;
        foreach (var t in _sim.Buildings.All)
        {
            if (t.Def.Kind != BuildingKind.Tower || t.Planned || !_sim.Truces.Hostile(a.Owner, t.Owner)) continue;
            if (t.ColumnDistance(breach.X, breach.Z) > TowerCover || t.ColumnDistance(x, z) > reach) continue;
            if (_sim.Vision.At(a.Owner, (t.X + t.MaxX) / 2, (t.Z + t.MaxZ) / 2) == Sight.Unseen) continue;
            long d = t.CentreDistance2(x, z);
            if (d >= bestD) continue;
            (best, bestD) = (t, d);
        }
        return best;
    }

    /// <summary>
    /// Ladders and siege towers: a siege tower of the army rolls up to a wall section near the breach; with no tower and no
    /// ram, up to <see cref="LadderSappers"/> idle sappers raise a ladder against one. Returns the face column and top level
    /// of a ladder or bridge of the army's own that is up, for its melee to climb; null if none is.
    /// </summary>
    private (int X, int Z, int Top)? Escalade(Army a, Building breach, int tower, List<int> body, bool climbing = false)
    {
        var u = U;
        var econ = _sim.Economy;
        long tick = _sim.Tick;
        if (tower != 0)
        {
            a.Tower = tower;
            if (econ.TowerLadder(tower) is { } bridge) return (bridge.FaceX, bridge.FaceZ, bridge.Top);
            int i = u.IndexOf(tower);
            if (u.Order[i] == UnitOrder.Idle && econ.TowerDeploying(tower) == 0)
            {
                int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
                var wall = TowerWall(a, breach, x, z) ?? breach;
                if (wall.ColumnDistance(x, z) > 1) Issue(new MoveCommand(a.Owner, new[] { tower }, wall.X, wall.Z));
            }
            return null;
        }
        a.Tower = 0;

        if (a.LadderX >= 0)
        {
            Ladder? ladder = null;
            foreach (var l in econ.Ladders)
                if (l.Owner == a.Owner && l.X == a.LadderX && l.Z == a.LadderZ) ladder = l;
            if (ladder != null)
            {
                if (ladder.Done) return (ladder.FaceX, ladder.FaceZ, ladder.Top);
                if (tick - a.LadderAt <= LadderGiveUpSeconds * Tps) return null;
            }
            else if (tick - a.LadderAt <= 2 * Tps) return null; // just ordered: the sappers are on their way
            // Thrown down, never raised, or too slow: another may go up in a while.
            a.LadderX = a.LadderZ = -1;
            a.LadderAt = tick + LadderAgainSeconds * Tps;
            return null;
        }
        // Going over the wall (ArmySystem.Approach.cs) it raises more, rams or not.
        if (a.LaddersRaised >= (climbing ? EscaladeLadders : ArmyLadders) || tick < a.LadderAt) return null;
        // Rams break the way in sooner: sappers raise a ladder only without one.
        if (!climbing)
            foreach (var m in a.Roll)
                if (m.InBody && _sim.Content.Units[u.Def[u.IndexOf(m.Id)]].Ram) return null;
        var sappers = new List<int>();
        foreach (int i in body)
            if (_sim.Content.Units[u.Def[i]].Role == UnitRole.Sapper && u.Rout[i] == 0) sappers.Add(i);
        if (sappers.Count == 0 || !LadderSpot(a, breach, out int x1, out int z1, out int x2, out int z2)) return null;
        sappers.Sort((p, q) =>
        {
            int c = Dist2(u.X[p].FloorToInt(), u.Z[p].FloorToInt(), x1, z1).CompareTo(Dist2(u.X[q].FloorToInt(), u.Z[q].FloorToInt(), x1, z1));
            return c != 0 ? c : u.Id[p].CompareTo(u.Id[q]);
        });
        var crew = sappers.GetRange(0, Math.Min(LadderSappers, sappers.Count));
        Issue(new LadderCommand(a.Owner, Ids(crew), x1, z1, x2, z2));
        foreach (int i in crew) body.Remove(i); // busy raising it this step
        (a.LadderX, a.LadderZ, a.LadderAt) = (x1, z1, tick);
        a.LaddersRaised++;
        return null;
    }

    /// <summary>The wall section (not a gate) of the breach's owner within <see cref="TowerReach"/> of the breach that a siege tower at (x, z) can get at, nearest it; null if none.</summary>
    private Building? TowerWall(Army a, Building breach, int x, int z)
    {
        Building? best = null;
        long bestD = long.MaxValue;
        foreach (var w in _sim.Buildings.All)
        {
            if (w.Def.Kind != BuildingKind.Wall || w.Planned || w.Owner != breach.Owner || w.ColumnDistance(breach.X, breach.Z) > TowerReach) continue;
            int d = w.ColumnDistance(x, z);
            if (!_sim.Combat.Exposed(w, x, z, d)) continue;
            long dd = w.CentreDistance2(x, z);
            if (dd >= bestD) continue;
            (best, bestD) = (w, dd);
        }
        return best;
    }

    /// <summary>
    /// Where its sappers raise a ladder: against a wall section of the breach's owner within <see cref="TowerReach"/> of the
    /// breach (not a gate), from the side of it nearest the army's main body. (x1, z1) is the foot, (x2, z2) the section.
    /// </summary>
    private bool LadderSpot(Army a, Building breach, out int x1, out int z1, out int x2, out int z2)
    {
        x1 = z1 = x2 = z2 = -1;
        var econ = _sim.Economy;
        long best = long.MaxValue;
        foreach (var w in _sim.Buildings.All)
        {
            if (w.Def.Kind != BuildingKind.Wall || w.Planned || w.Owner != breach.Owner || w.ColumnDistance(breach.X, breach.Z) > TowerReach) continue;
            foreach (var (dx, dz) in LadderSides)
            {
                int fx = w.X + dx, fz = w.Z + dz;
                if (!OnMap(fx, fz) || _sim.Buildings.AtColumn(fx, fz) != null) continue;
                long d = Dist2(fx, fz, a.PosX, a.PosZ);
                if (d >= best || econ.PlanLadder(fx, fz, w.X, w.Z, out int foot) < 0) continue;
                // A gap dug in under the section: a step into it goes in there, not up the ladder.
                if (Walk.CanStand(_sim.World, w.X, foot, w.Z) || Walk.CanStand(_sim.World, w.X, foot + 1, w.Z)) continue;
                (best, x1, z1, x2, z2) = (d, fx, fz, w.X, w.Z);
            }
        }
        return best != long.MaxValue;
    }

    private static readonly (int X, int Z)[] LadderSides = { (-1, 0), (1, 0), (0, -1), (0, 1) };

    /// <summary>The enemy soldier (index) the player sees within r columns of (x, z), nearest it (ties to the lower id); -1 if none.</summary>
    private int NearestFoe(int player, int x, int z, int r)
    {
        var u = U;
        int best = -1;
        long bestD = (long)r * r + 1;
        for (int t = 0; t < u.Count; t++)
        {
            if (u.Hp[t] <= 0 || u.Aboard[t] != 0 || u.Subdued[t] || u.Rout[t] > 0 || !_sim.Truces.Hostile(player, u.Owner[t])) continue;
            var def = _sim.Content.Units[u.Def[t]];
            if (!def.CanAttack || def.Role == UnitRole.Worker || def.IsGame) continue;
            long d = Dist2(u.X[t].FloorToInt(), u.Z[t].FloorToInt(), x, z);
            if (d > bestD || d == bestD && best >= 0 && u.Id[t] > u.Id[best] || !_sim.Vision.SeesUnit(player, t)) continue;
            best = t;
            bestD = d;
        }
        return best;
    }
}
