using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>How an army walled out of the town it attacks means to get in (see <c>ArmySystem.Approach.cs</c>).</summary>
public enum SiegeApproach : byte
{
    /// <summary>The player leaves it to the army: it picks a way by what it has and sees, and tries another when one fails.</summary>
    Auto = 0,
    /// <summary>Break through one wall section or gate (the siege plan as it always was: ladders and siege towers help on the side).</summary>
    Breach,
    /// <summary>Over the wall: ladders and siege towers first, its soldiers waiting at the foot to climb rather than hacking stone.</summary>
    Escalade,
    /// <summary>Under the wall: a sapper digs a tunnel beneath it, deep enough that it stands, and the army goes through.</summary>
    Tunnel,
    /// <summary>Silence the towers first: the army holds back out of their reach while its catapults bring down the towers covering the breach.</summary>
    Bombard,
    /// <summary>Bring the wall down from below: its sappers dig a mine gallery under it, prop it, fire the props and the wall falls (see <c>ArmySystem.Undermine.cs</c>).</summary>
    Undermine,
}

/// <summary>Why an army goes about its way in as it does, or why it gave one up (see <c>ArmySystem.Approach.cs</c>).</summary>
public enum SiegeWhy : byte
{
    None = 0,
    /// <summary>Breach: nothing better to hand, the weakest way through.</summary>
    Weakest,
    /// <summary>Breach: a section already battered.</summary>
    Damaged,
    /// <summary>Breach: rams, and a gate to use them on.</summary>
    RamsAtGate,
    /// <summary>Bombard: enemy towers cover the way in, and it has catapults.</summary>
    TowersCover,
    /// <summary>Breach (after bombarding): the towers covering the way in are down.</summary>
    TowersDown,
    /// <summary>Escalade: it has a siege tower.</summary>
    SiegeTower,
    /// <summary>Escalade: sappers to raise ladders and no rams.</summary>
    Ladders,
    /// <summary>Tunnel: it has sappers that burrow.</summary>
    Burrowers,
    /// <summary>Tunnel: other ways failed, and it has sappers to dig.</summary>
    Dig,
    /// <summary>The player chose this way.</summary>
    Chosen,
    /// <summary>The player's way cannot be done: no catapults to bombard with.</summary>
    NoCatapults,
    /// <summary>The player's way cannot be done (or failed): no sappers or siege tower to get over.</summary>
    NoClimbers,
    /// <summary>The player's way cannot be done (or failed): no sappers to dig.</summary>
    NoDiggers,
    /// <summary>Tunnel failed: nowhere to dig under (water, bedrock, buildings or too thick a wall).</summary>
    NoCrossing,
    /// <summary>Breach failed: the wall barely gave while the army bled.</summary>
    BreachHeld,
    /// <summary>Escalade failed: its ladders were thrown down or never got up.</summary>
    LaddersDown,
    /// <summary>Tunnel failed: its tunnels were lost.</summary>
    TunnelLost,
    /// <summary>Bombard failed: its catapults were lost before the towers fell.</summary>
    CatapultsLost,
    /// <summary>Any way: it took too long without getting in.</summary>
    TooSlow,
    /// <summary>Every way it has was tried: it starts again with a breach.</summary>
    AllTried,
    /// <summary>Undermine: a thick stone wall, and sappers to mine under it.</summary>
    Mine,
    /// <summary>Undermine failed: its galleries were broken into, flooded or lost.</summary>
    MineLost,
}

/// <summary>How far an army's tunnel under a wall has got (see <c>ArmySystem.Approach.cs</c>).</summary>
public enum TunnelDig : byte { None = 0, ToMouth, Down, Under, Up, Open }

/// <summary>
/// The army's way in (<see cref="Army.Approach"/>, <see cref="Army.Using"/>), on top of the siege plan (<c>ArmySystem.Siege.cs</c>):
/// once it is walled out and has picked its breach, it decides how to get in, says why, and changes its mind when that fails.
/// <list type="bullet">
/// <item><b>Bombard</b>: with catapults and enemy towers covering the breach (<see cref="TowerCover"/>), its catapults bring
/// those towers down first, from as far as they shoot, while the rest of the army waits <see cref="BombardStandOff"/> back
/// from the breach, screening them. With the towers down it breaks through.</item>
/// <item><b>Escalade</b>: with a siege tower, or sappers and no rams, it goes over the wall: the tower rolls up, or its sappers
/// raise up to <see cref="EscaladeLadders"/> ladders, and its melee wait at the foot of the wall and climb as soon as one is up.</item>
/// <item><b>Tunnel</b>: with burrowers (or once other ways failed, any sapper) a sapper digs under the wall nearest the breach,
/// <see cref="TunnelDepth"/> under its foot so that it stands; once the tunnel is through, the army can walk in and pours
/// through. Its melee wait by the mouth; its rams keep at the breach.</item>
/// <item><b>Breach</b>: otherwise it breaks one section or gate, as the siege plan always did. Picking that section by itself,
/// it also counts the defenders it sees on and by each section (<see cref="DefenderColumns"/>), going round to a weaker one.</item>
/// </list>
/// Left to itself (<see cref="SiegeApproach.Auto"/>) it gives a way up when it fails and tries the next it can do: a breach
/// that lost under a tenth of its health in <see cref="BreachTrySeconds"/> while the army lost a quarter of its weight
/// (<see cref="BreachLossPercent"/>); ladders all thrown down, or no sapper left; tunnels lost; catapults lost; or any way that
/// has not got it in after <see cref="WaySeconds"/>. Each change is told to the player (<see cref="GameEventKind.ArmySiegeChange"/>).
/// When every way was tried it starts again with a breach. A way the player chose (<see cref="ArmySiegeApproachCommand"/>) is
/// kept: when it fails the army says so and tries it again, and one it cannot do at all (no catapults, no sappers) it breaks
/// through instead, saying why. All numbers are first guesses.
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>Columns back from the breach its army waits at while its catapults bring down the towers.</summary>
    public const int BombardStandOff = 20;
    /// <summary>Ladders an army going over the wall raises at most in one siege.</summary>
    public const int EscaladeLadders = 4;
    /// <summary>Each enemy soldier seen within this many columns of a wall section makes it count <see cref="DefenderColumns"/> further when the army picks its own breach.</summary>
    public const int DefenderReach = 3, DefenderColumns = 3;
    /// <summary>A breach is given up when it lost less than <see cref="BreachGivePercent"/> of its health in this many seconds while the army lost <see cref="BreachLossPercent"/> of its weight.</summary>
    public const int BreachTrySeconds = 30, BreachGivePercent = 10, BreachLossPercent = 25;
    /// <summary>Any way in that has not got the army in after this many seconds is given up (left to itself).</summary>
    public const int WaySeconds = 150;
    /// <summary>Tunnels: how far out the mouth is dug, how far past the wall it comes up, how deep under the wall's foot it runs, how many a way may start, the wait after one is lost and how long a leg may take.</summary>
    public const int TunnelLead = 5, TunnelRise = 4, TunnelDepth = 3, ArmyTunnels = 2, TunnelAgainSeconds = 20, TunnelLegSeconds = 90;
    /// <summary>An army that picked its way in keeps it while its main body stays within this many columns past the siege's reach.</summary>
    public const int WayMargin = 16;
    /// <summary>Its melee wait this many columns back from the foot of the wall while going over or under it.</summary>
    private const int WaitBack = 4;

    /// <summary>The player picks how their army gets into a walled town (<see cref="SiegeApproach.Auto"/> leaves it to the army).</summary>
    internal void Apply(ArmySiegeApproachCommand c)
    {
        var a = Get(c.Army);
        if (a == null || a.Owner != c.PlayerId || a.Approach == c.Approach || !Enum.IsDefined(c.Approach)) return;
        a.Approach = c.Approach;
        ForgetWay(a);
        a.Fresh = true;
    }

    /// <summary>Forgets the way in: a new siege, or the player's choice changed.</summary>
    private static void ForgetWay(Army a)
    {
        a.Using = SiegeApproach.Auto;
        a.Why = SiegeWhy.None;
        a.Dropped = SiegeApproach.Auto;
        a.DroppedWhy = SiegeWhy.None;
        a.Tried = 0;
        a.WayTick = a.WayWeight = 0;
        a.WayBreach = a.WayBreachHp = 0;
        a.LaddersRaised = 0;
        LoseTunnel(a, 0);
        a.TunnelsDug = 0;
        LoseMine(a, 0);
        a.MinesDug = 0;
    }

    /// <summary>What an army brings to a siege: its rams, catapults, siege tower, sappers and burrowers.</summary>
    private readonly record struct SiegeKit(bool Rams, int Catapults, int Tower, int Sappers, int Burrowers);

    private SiegeKit KitOf(Army a)
    {
        var u = U;
        bool rams = false;
        int tower = 0, catapults = 0, sappers = 0, burrowers = 0;
        foreach (var m in a.Roll)
        {
            if (m.Healing) continue;
            int i = u.IndexOf(m.Id);
            var def = _sim.Content.Units[u.Def[i]];
            rams |= def.Ram && m.InBody;
            // A siege tower is slow: it is set to the wall wherever it is, in the main body or still rolling up.
            if (def.SiegeTower && (tower == 0 || m.Id == a.Tower)) tower = m.Id;
            if (def.Machine && def.IsRanged) catapults++;
            if (def.Role == UnitRole.Sapper)
            {
                sappers++;
                if (def.Burst > 0) burrowers++;
            }
        }
        return new SiegeKit(rams, catapults, tower, sappers, burrowers);
    }

    private static int Bit(SiegeApproach w) => 1 << (int)w;

    /// <summary>
    /// The way in for this step: picks one when the siege starts, watches how it goes, and changes it (left to the army) when
    /// it fails. Returns the way it goes about now.
    /// </summary>
    private SiegeApproach Way(Army a, Building target, Building breach, SiegeKit kit, List<int> body)
    {
        long tick = _sim.Tick;
        if (a.Using == SiegeApproach.Auto) TakeUp(a, target, breach, kit, body, PickWay(a, target, breach, kit));
        if (breach.Id != a.WayBreach)
        {
            // A new breach (the last fell into a thick wall): its watch starts again.
            a.WayBreach = breach.Id;
            a.WayBreachHp = breach.Health;
        }
        var failed = Failing(a, target, breach, kit, body, tick);
        if (failed == SiegeWhy.None) return a.Using;
        if (failed == SiegeWhy.TowersDown)
        {
            // Not a failure: the towers are down, on to the next way (a breach, as a rule).
            a.Tried |= Bit(SiegeApproach.Bombard);
            var next = a.Approach == SiegeApproach.Auto ? PickWay(a, target, breach, kit) : (Way: SiegeApproach.Breach, Why: SiegeWhy.TowersDown);
            TakeUp(a, target, breach, kit, body, (next.Way, SiegeWhy.TowersDown));
            return a.Using;
        }
        if (a.Approach != SiegeApproach.Auto)
        {
            // The player's way: kept, and tried afresh, but the army says it failed.
            a.DroppedWhy = failed;
            a.Dropped = a.Using;
            StartWatch(a, breach, body);
            if (a.Using == SiegeApproach.Escalade) a.LaddersRaised = 0;
            if (a.Using == SiegeApproach.Tunnel) a.TunnelsDug = 0;
            if (a.Using == SiegeApproach.Undermine) a.MinesDug = 0;
            return a.Using;
        }
        var was = a.Using;
        a.Tried |= Bit(was);
        a.Dropped = was;
        a.DroppedWhy = failed;
        a.Changes++;
        TakeUp(a, target, breach, kit, body, PickWay(a, target, breach, kit));
        _sim.Events.ArmySiegeChange(a.Owner, a.Id, a.PosX, a.PosZ, a.Using, was, failed);
        return a.Using;
    }

    /// <summary>Takes up a way in: its watch starts, and the whole army takes its place.</summary>
    private void TakeUp(Army a, Building target, Building breach, SiegeKit kit, List<int> body, (SiegeApproach Way, SiegeWhy Why) pick)
    {
        if (pick.Way != SiegeApproach.Tunnel) LoseTunnel(a, 0);
        if (pick.Way != SiegeApproach.Undermine) LoseMine(a, 0);
        a.MinesDug = 0;
        a.Using = pick.Way;
        a.Why = pick.Why;
        a.LaddersRaised = 0;
        a.TunnelsDug = 0;
        if (pick.Way != SiegeApproach.Escalade && pick.Way != SiegeApproach.Breach) { a.LadderX = a.LadderZ = -1; a.LadderAt = 0; }
        StartWatch(a, breach, body);
        a.Fresh = true;
    }

    private void StartWatch(Army a, Building breach, List<int> body)
    {
        a.WayTick = _sim.Tick;
        a.WayWeight = BodyWeight(a);
        a.WayBreach = breach.Id;
        a.WayBreachHp = breach.Health;
    }

    /// <summary>The weight (see <see cref="Power"/>) of the army's soldiers not off healing.</summary>
    private long BodyWeight(Army a)
    {
        long w = 0;
        foreach (var m in a.Roll)
            if (!m.Healing && U.IndexOf(m.Id) is var i && i >= 0) w += Power(i);
        return w;
    }

    /// <summary>
    /// The way in to take (see the top of this file): the player's if they chose one and it can be done, otherwise the first
    /// of bombard, siege tower, burrowers, rams at a gate, ladders, a breach, a tunnel dug by plain sappers, ladders with rams
    /// that it has the means for and has not given up yet in this siege.
    /// </summary>
    private (SiegeApproach Way, SiegeWhy Why) PickWay(Army a, Building target, Building breach, SiegeKit kit)
    {
        int covering = CoveringTowers(a, breach).Count;
        switch (a.Approach)
        {
            case SiegeApproach.Breach: return (SiegeApproach.Breach, SiegeWhy.Chosen);
            case SiegeApproach.Bombard:
                if (kit.Catapults == 0) return (SiegeApproach.Breach, SiegeWhy.NoCatapults);
                return covering > 0 ? (SiegeApproach.Bombard, SiegeWhy.Chosen) : (SiegeApproach.Breach, SiegeWhy.TowersDown);
            case SiegeApproach.Escalade:
                return kit.Tower != 0 || kit.Sappers > 0 ? (SiegeApproach.Escalade, SiegeWhy.Chosen) : (SiegeApproach.Breach, SiegeWhy.NoClimbers);
            case SiegeApproach.Tunnel:
                if (kit.Sappers == 0) return (SiegeApproach.Breach, SiegeWhy.NoDiggers);
                return FindCrossing(a, breach) != null ? (SiegeApproach.Tunnel, SiegeWhy.Chosen) : (SiegeApproach.Breach, SiegeWhy.NoCrossing);
            case SiegeApproach.Undermine:
                if (kit.Sappers == 0) return (SiegeApproach.Breach, SiegeWhy.NoDiggers);
                return MineFor(a, breach) != null ? (SiegeApproach.Undermine, SiegeWhy.Chosen) : (SiegeApproach.Breach, SiegeWhy.NoCrossing);
        }
        bool Open(SiegeApproach w) => (a.Tried & Bit(w)) == 0;
        if (Open(SiegeApproach.Bombard) && kit.Catapults > 0 && covering > 0) return (SiegeApproach.Bombard, SiegeWhy.TowersCover);
        if (Open(SiegeApproach.Escalade) && kit.Tower != 0) return (SiegeApproach.Escalade, SiegeWhy.SiegeTower);
        if (Open(SiegeApproach.Tunnel) && kit.Burrowers > 0 && FindCrossing(a, breach) != null) return (SiegeApproach.Tunnel, SiegeWhy.Burrowers);
        if (Open(SiegeApproach.Breach) && kit.Rams && breach.Def.Kind == BuildingKind.Gate) return (SiegeApproach.Breach, SiegeWhy.RamsAtGate);
        // A thick stone wall that rams and blades get little done against: its sappers bring a stretch of it down from below.
        if (Open(SiegeApproach.Undermine) && kit.Sappers > 0 && SuitsMine(breach) && MineFor(a, breach) != null) return (SiegeApproach.Undermine, SiegeWhy.Mine);
        if (Open(SiegeApproach.Escalade) && kit.Sappers > 0 && !kit.Rams) return (SiegeApproach.Escalade, SiegeWhy.Ladders);
        if (Open(SiegeApproach.Breach))
            return (SiegeApproach.Breach, breach.MaxHealth > 0 && breach.Health * 10 < breach.MaxHealth * 9 ? SiegeWhy.Damaged : SiegeWhy.Weakest);
        if (Open(SiegeApproach.Tunnel) && kit.Sappers > 0 && FindCrossing(a, breach) != null) return (SiegeApproach.Tunnel, SiegeWhy.Dig);
        if (Open(SiegeApproach.Escalade) && (kit.Sappers > 0 || kit.Tower != 0)) return (SiegeApproach.Escalade, SiegeWhy.Ladders);
        // Every way it has was tried: start again, with a breach.
        a.Tried = 0;
        return (SiegeApproach.Breach, SiegeWhy.AllTried);
    }

    /// <summary>Why the way in it goes about is failing this step (<see cref="SiegeWhy.TowersDown"/>: bombarding is done); None while it goes on.</summary>
    private SiegeWhy Failing(Army a, Building target, Building breach, SiegeKit kit, List<int> body, long tick)
    {
        long since = tick - a.WayTick;
        switch (a.Using)
        {
            case SiegeApproach.Bombard:
                if (CoveringTowers(a, breach).Count == 0) return SiegeWhy.TowersDown;
                if (kit.Catapults == 0) return SiegeWhy.CatapultsLost;
                break;
            case SiegeApproach.Escalade:
                if (kit.Tower != 0) break; // a siege tower is never thrown down: it gets there in the end
                if (kit.Sappers == 0 && a.LadderX < 0) return SiegeWhy.NoClimbers;
                if (a.LaddersRaised >= EscaladeLadders && a.LadderX < 0 && tick >= a.LadderAt) return SiegeWhy.LaddersDown;
                break;
            case SiegeApproach.Tunnel:
                if (a.Dig is TunnelDig.None or TunnelDig.ToMouth && kit.Sappers == 0) return SiegeWhy.NoDiggers;
                if (a.Dig == TunnelDig.None && a.TunnelsDug >= ArmyTunnels && tick >= a.DigAt) return SiegeWhy.TunnelLost;
                if (a.Dig == TunnelDig.None && tick >= a.DigAt && FindCrossing(a, breach) == null) return SiegeWhy.NoCrossing;
                break;
            case SiegeApproach.Undermine:
                if (a.Mine == 0 && kit.Sappers == 0) return SiegeWhy.NoDiggers;
                if (a.Mine == 0 && a.MinesDug >= ArmyMines && tick >= a.MineAt) return SiegeWhy.MineLost;
                if (a.Mine == 0 && tick >= a.MineAt && MineFor(a, breach) == null) return SiegeWhy.NoCrossing;
                break;
            case SiegeApproach.Breach:
                if (since >= BreachTrySeconds * Tps && breach.Id == a.WayBreach && breach.MaxHealth > 0
                    && (long)(a.WayBreachHp - breach.Health) * 100 < (long)breach.MaxHealth * BreachGivePercent
                    && BodyWeight(a) * 100 <= a.WayWeight * (100 - BreachLossPercent))
                    return SiegeWhy.BreachHeld;
                break;
        }
        // Too long at it without getting in (a breach slowly going down is still going: only one that bleeds is given up).
        if (a.Using != SiegeApproach.Breach && since >= WaySeconds * Tps) return SiegeWhy.TooSlow;
        return SiegeWhy.None;
    }

    /// <summary>The enemy towers within <see cref="TowerCover"/> of the breach that the player has seen.</summary>
    private List<Building> CoveringTowers(Army a, Building breach)
    {
        var list = new List<Building>();
        foreach (var t in _sim.Buildings.All)
        {
            if (t.Def.Kind != BuildingKind.Tower || t.Planned || !_sim.Truces.Hostile(a.Owner, t.Owner)) continue;
            if (t.ColumnDistance(breach.X, breach.Z) > TowerCover) continue;
            if (_sim.Vision.At(a.Owner, (t.X + t.MaxX) / 2, (t.Z + t.MaxZ) / 2) == Sight.Unseen) continue;
            list.Add(t);
        }
        return list;
    }

    // --- Tunnelling under the wall -------------------------------------------------------------------

    /// <summary>
    /// Where the army tunnels under the wall: across a wall section, gate or tower of the breach's owner within
    /// <see cref="TowerReach"/> of the breach, square to it, from its near face, with the mouth nearest the army's main body.
    /// Null if none will do.
    /// </summary>
    private TunnelCrossing? FindCrossing(Army a, Building breach)
    {
        TunnelCrossing? best = null;
        long bestD = long.MaxValue;
        foreach (var b in _sim.Buildings.All)
        {
            if (!b.Def.IsRampart || b.Planned || b.Owner != breach.Owner || b.ColumnDistance(breach.X, breach.Z) > TowerReach) continue;
            for (int wx = b.X; wx <= b.MaxX; wx++)
            for (int wz = b.Z; wz <= b.MaxZ; wz++)
            for (int d = 0; d < 4; d++)
            {
                int dx = d == 0 ? 1 : d == 1 ? -1 : 0, dz = d == 2 ? 1 : d == 3 ? -1 : 0;
                // (wx, wz) is on the near face: the column before it, on the army's side, is not the wall's.
                if (_sim.Buildings.AtColumn(wx - dx, wz - dz) == b) continue;
                int mx = wx - TunnelLead * dx, mz = wz - TunnelLead * dz;
                long dd = Dist2(mx, mz, a.PosX, a.PosZ);
                // The mouth on the army's side: nearer the army than the wall is.
                if (dd >= bestD || dd >= Dist2(wx, wz, a.PosX, a.PosZ)) continue;
                if (TunnelCrossing.Across(_sim, b, wx, wz, dx, dz, TunnelLead, TunnelRise, TunnelDepth) is not { } c) continue;
                (best, bestD) = (c, dd);
            }
        }
        return best;
    }

    /// <summary>The tunnel given up: no digger, another may be started from <paramref name="again"/> on.</summary>
    private static void LoseTunnel(Army a, long again)
    {
        a.Dig = TunnelDig.None;
        a.Digger = 0;
        a.Crossing = null;
        a.DigAt = again;
    }

    /// <summary>
    /// The tunnel under way: a sapper (a burrower first) walks to the mouth and digs in three legs, down, under the wall and up
    /// on the far side. Takes the digger out of <paramref name="body"/> while it is at it. Once it is up, the walk graph joins
    /// the two sides and the siege plan sees a way in: the army pours through.
    /// </summary>
    private void StepTunnel(Army a, Building breach, List<int> body)
    {
        var u = U;
        long tick = _sim.Tick;
        if (a.Dig == TunnelDig.Open) return;
        if (a.Dig == TunnelDig.None)
        {
            if (a.TunnelsDug >= ArmyTunnels || tick < a.DigAt) return;
            if (FindCrossing(a, breach) is not { } c) return;
            int digger = -1;
            long near = long.MaxValue;
            bool burrower = false;
            foreach (int i in body)
            {
                var def = _sim.Content.Units[u.Def[i]];
                if (def.Role != UnitRole.Sapper || u.Rout[i] > 0) continue;
                bool b = def.Burst > 0;
                long d = Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), c.Mouth.X, c.Mouth.Z);
                if (burrower && !b || burrower == b && d >= near) continue;
                (digger, near, burrower) = (i, d, b);
            }
            if (digger < 0) return;
            a.Crossing = c;
            a.Digger = u.Id[digger];
            a.Dig = TunnelDig.ToMouth;
            a.DigAt = tick;
            a.TunnelsDug++;
            Issue(new MoveCommand(a.Owner, new[] { a.Digger }, c.Mouth.X, c.Mouth.Z));
            body.Remove(digger);
            return;
        }
        var cr = a.Crossing!.Value;
        int k = u.IndexOf(a.Digger);
        if (k < 0 || u.Hp[k] <= 0 || tick - a.DigAt > TunnelLegSeconds * Tps)
        {
            LoseTunnel(a, tick + TunnelAgainSeconds * Tps);
            return;
        }
        body.Remove(k);
        int x = u.X[k].FloorToInt(), z = u.Z[k].FloorToInt();
        bool digging = u.Job[k] == UnitJob.Tunnel;
        switch (a.Dig)
        {
            case TunnelDig.ToMouth:
                if (Math.Abs(x - cr.Mouth.X) + Math.Abs(z - cr.Mouth.Z) > 1)
                {
                    // Pushed off on the way, or stopped to fight: sent on again.
                    if (u.Order[k] == UnitOrder.Idle && u.Target[k] == 0) Issue(new MoveCommand(a.Owner, new[] { a.Digger }, cr.Mouth.X, cr.Mouth.Z));
                    return;
                }
                Leg(a, TunnelDig.Down, cr.Before, cr.Deep);
                return;
            case TunnelDig.Down:
                if (digging) return;
                if ((x, z) != cr.Before) break;
                Leg(a, TunnelDig.Under, cr.Past, cr.Deep);
                return;
            case TunnelDig.Under:
                if (digging) return;
                if ((x, z) != cr.Past) break;
                Leg(a, TunnelDig.Up, cr.Exit, cr.ExitY);
                return;
            case TunnelDig.Up:
                if (digging) return;
                if ((x, z) != cr.Exit || u.Y[k] != cr.ExitY) break;
                // Through: the walk graph now joins the two sides, and the siege plan finds the way in.
                a.Dig = TunnelDig.Open;
                a.Digger = 0;
                return;
        }
        // The leg stopped short (water, bedrock, a building in the way): this crossing is given up.
        LoseTunnel(a, tick + TunnelAgainSeconds * Tps);
    }

    private void Leg(Army a, TunnelDig next, (int X, int Z) to, int y)
    {
        Issue(new TunnelCommand(a.Owner, new[] { a.Digger }, to.X, y, to.Z));
        a.Dig = next;
        a.DigAt = _sim.Tick;
    }

    /// <summary>The way in in plain words, for the army panel: what it does, and why (or why it changed its way).</summary>
    public static string WaySays(Army a)
    {
        string way = a.Using switch
        {
            SiegeApproach.Breach => "breaking through",
            SiegeApproach.Escalade => "going over the wall",
            SiegeApproach.Tunnel => a.Dig switch
            {
                TunnelDig.ToMouth => "tunnelling under the wall (the sapper on its way to the mouth)",
                TunnelDig.Down or TunnelDig.Under or TunnelDig.Up => "tunnelling under the wall (digging)",
                TunnelDig.Open => "tunnelling under the wall (through)",
                _ => "tunnelling under the wall",
            },
            SiegeApproach.Bombard => "silencing the towers first",
            SiegeApproach.Undermine => a.Mine != 0 ? "undermining the wall (its sappers mining under it)" : "undermining the wall",
            _ => "",
        };
        if (way == "") return "";
        string why = a.Why switch
        {
            SiegeWhy.Weakest => "the weakest way through it can see",
            SiegeWhy.Damaged => "that part of the wall is already battered",
            SiegeWhy.RamsAtGate => "its rams break a gate twice as fast",
            SiegeWhy.TowersCover => "towers cover the way in and it has catapults",
            SiegeWhy.TowersDown => "the towers covering the way in are down",
            SiegeWhy.SiegeTower => "it has a siege tower",
            SiegeWhy.Ladders => "its sappers can raise ladders and it has no rams",
            SiegeWhy.Burrowers => "its burrowers can dig under the wall",
            SiegeWhy.Dig => "the other ways failed and its sappers can dig",
            SiegeWhy.Chosen => "your choice",
            SiegeWhy.NoCatapults => "it has no catapults to bombard with",
            SiegeWhy.NoClimbers => "it has no sappers or siege tower to get over",
            SiegeWhy.NoDiggers => "it has no sappers to dig",
            SiegeWhy.NoCrossing => "there is nowhere to dig under the wall",
            SiegeWhy.AllTried => "every way it has was tried, so it starts again",
            SiegeWhy.Mine => "a thick stone wall, and its sappers can bring it down from below",
            _ => "",
        };
        string s = why == "" ? way : $"{way}: {why}";
        if (a.DroppedWhy != SiegeWhy.None)
            s += a.Approach == SiegeApproach.Auto || a.Dropped != a.Using
                ? $" (gave up {WayName(a.Dropped)}: {DropText(a.DroppedWhy)})"
                : $" ({DropText(a.DroppedWhy)}; trying again as you chose)";
        return s;
    }

    /// <summary>The way in by name, as the panel and alerts say it.</summary>
    public static string WayName(SiegeApproach w) => w switch
    {
        SiegeApproach.Breach => "breaking through",
        SiegeApproach.Escalade => "going over the wall",
        SiegeApproach.Tunnel => "tunnelling under",
        SiegeApproach.Bombard => "silencing the towers",
        SiegeApproach.Undermine => "undermining the wall",
        _ => "its own choice",
    };

    /// <summary>Why a way in failed, in plain words.</summary>
    public static string DropText(SiegeWhy why) => why switch
    {
        SiegeWhy.BreachHeld => "the wall held while it bled",
        SiegeWhy.LaddersDown => "its ladders were thrown down",
        SiegeWhy.TunnelLost => "its tunnels were lost",
        SiegeWhy.MineLost => "its mines were broken into or flooded",
        SiegeWhy.NoCrossing => "nowhere to dig under the wall",
        SiegeWhy.CatapultsLost => "its catapults were lost",
        SiegeWhy.NoClimbers => "no one left to raise ladders",
        SiegeWhy.NoDiggers => "no sappers left to dig",
        SiegeWhy.TooSlow => "too long without getting in",
        _ => "it did not work",
    };
}
