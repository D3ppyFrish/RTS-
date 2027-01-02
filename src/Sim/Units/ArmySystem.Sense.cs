using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>What an army regrouping still waits for before it goes back in (see <see cref="ArmySystem.Regrouping"/>).</summary>
public enum RegroupWait : byte
{
    /// <summary>Nothing: it goes back in.</summary>
    None = 0,
    /// <summary>Its first <see cref="ArmySystem.RegroupSeconds"/> at the rally point.</summary>
    Time,
    /// <summary>Its hurt soldiers to heal.</summary>
    Healing,
    /// <summary>The soldiers being trained to keep it up to strength.</summary>
    Reinforcements,
    /// <summary>Better odds: it is too weak against the enemy it fled even at the odds it would take now.</summary>
    Odds,
}

/// <summary>Why an army that regrouped went back in (see <see cref="ArmySystem.Regrouping"/>).</summary>
public enum BackInWhy : byte
{
    /// <summary>It outweighs the enemy it fled by <see cref="ArmySystem.ReengagePercent"/>.</summary>
    Stronger = 0,
    /// <summary>Its soldiers are healed, and it is at even odds.</summary>
    Healed,
    /// <summary>Reinforcements came, and it is at even odds.</summary>
    Reinforced,
    /// <summary>It waited long enough without a fight, and it is at even odds.</summary>
    Waited,
}

/// <summary>
/// How an army regrouping stands (see <see cref="ArmySystem.Regrouping"/>): its weight (with the armies of its host by it)
/// and the enemy weight it fled from as it reckons it now, the odds it would go back in at (<see cref="Need"/>, percent),
/// whether it goes now, what it still waits for, why it would go, and the ticks left of its first wait and until its
/// patience runs out.
/// </summary>
public readonly record struct RegroupView(long Ours, long Threat, int Need, bool Go, RegroupWait Wait, BackInWhy Why, long WaitLeft, long PatienceLeft);

/// <summary>Where an army that fell back to regroup goes (see <c>ArmySystem.Sense.cs</c>).</summary>
public enum RallyKind : byte
{
    /// <summary>Not regrouping.</summary>
    None = 0,
    /// <summary>One of the player's town halls.</summary>
    Town,
    /// <summary>One of the player's towers.</summary>
    Tower,
    /// <summary>A healer of the player's, not in the army.</summary>
    Healer,
    /// <summary>Nowhere safe to go: straight away from the enemy.</summary>
    Away,
}

/// <summary>
/// Reading the battle (see "Reading the battle" under Armies in docs/rules.md): once a second an army going about its
/// goal sizes up the enemy soldiers its player sees round its main body against its own main body
/// (<see cref="Odds"/>). It falls back to regroup when it is outmatched before the fight (<see cref="OutmatchedPercent"/>)
/// or when the fight is going against it (<see cref="Losing"/>): the enemy has the edge and the army is losing its weight
/// much faster than the enemy is. It falls back in good order, to the nearest safe rally point (a town hall, a tower or
/// a healer of the player's that the enemy is not standing round or in the way of, see <see cref="PickRally"/>), together
/// at the pace of its slowest soldier and keeping its shape, dropping caltrops and smoke behind it. It remembers the
/// weight it fled from (<see cref="Army.Threat"/>), and looks again whenever it sees the place it fled from; it goes out
/// again once it has waited <see cref="RegroupSeconds"/> and its own weight is at least <see cref="ReengagePercent"/> of
/// that, or at even odds (<see cref="EvenPercent"/>) once it is healed, reinforced or has waited <see cref="PatienceSeconds"/>
/// (issue #650, see <see cref="Regrouping"/>). An army the player calls to charge is committed and fights on whatever the
/// odds, until it is given a new goal or called home; and the player can turn reading the battle off for an army
/// (<see cref="ArmySenseCommand"/>). A unit's weight in a fight is its hit points times the damage it deals a second
/// (<see cref="Power"/>).
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>How far (columns) round its main body an army sizes up the enemy.</summary>
    public const int SizeUpRadius = 20;

    /// <summary>The enemy's weight, in percent of the army's main body, at which it is outmatched and falls back.</summary>
    public const int OutmatchedPercent = 200;

    /// <summary>The enemy's weight, in percent of the army's main body, from which a fight going badly counts as lost.</summary>
    public const int LosingPercent = 120;

    /// <summary>The share (percent) of its weight an army must have lost since its last look to count as losing.</summary>
    public const int LossPercent = 15;

    /// <summary>How often (seconds) an army takes stock of the fight, to tell how it is going.</summary>
    public const int StockSeconds = 5;

    /// <summary>How long (seconds) an army that fell back outmatched waits at its rally point before it goes out again.</summary>
    public const int RegroupSeconds = 30;

    /// <summary>The army's weight, in percent of the enemy weight it fled from, at which it goes out again.</summary>
    public const int ReengagePercent = 150;

    /// <summary>
    /// The army's weight, in percent of the enemy weight it fled from, at which it goes out again once it is healed,
    /// reinforced or has waited <see cref="PatienceSeconds"/> (issue #650: at 150% alone, an attacker that had lost a few
    /// soldiers hardly ever went back in).
    /// </summary>
    public const int EvenPercent = 100;

    /// <summary>Its soldiers' hit points, in percent of their most, at which an army regrouping counts as healed.</summary>
    public const int RestedPercent = 85;

    /// <summary>How much (percent) its own weight must have grown since it fell back to count as reinforced.</summary>
    public const int ReinforcedPercent = 25;

    /// <summary>How long (seconds) after it fell back an army regrouping goes out again at even odds whatever else.</summary>
    public const int PatienceSeconds = 90;

    /// <summary>
    /// Every this many seconds it has not seen the place it fled from, an army regrouping reckons the enemy there a tenth
    /// weaker (<see cref="ThreatFadePercent"/>, down to half, <see cref="ThreatFadeMost"/>): they have moved on, spread out or been hurt.
    /// </summary>
    public const int ThreatFadeSeconds = 30;

    /// <summary>How much (percent of the enemy weight it fled) its reckoning fades every <see cref="ThreatFadeSeconds"/> unseen.</summary>
    public const int ThreatFadePercent = 10;

    /// <summary>The most (percent) its reckoning of the enemy fades unseen.</summary>
    public const int ThreatFadeMost = 50;

    /// <summary>How far (columns) an army with nowhere safe to go backs off from the enemy.</summary>
    public const int BackOff = 28;

    /// <summary>A soldier regrouping counts as at the rally point within this many columns of it.</summary>
    public const int RallyRadius = 12;

    /// <summary>A unit's weight in a fight: its hit points times the damage it deals a second; 0 for one that does not fight.</summary>
    public long Power(int i)
    {
        var u = U;
        var def = _sim.Content.Units[u.Def[i]];
        if (!def.CanAttack || def.Role is UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler || def.IsGame) return 0;
        return (long)u.Hp[i] * def.Damage * Simulation.TicksPerSecond / System.Math.Max(1, def.AttackTicks);
    }

    /// <summary>
    /// The weight of the army's main body and of its other soldiers within <see cref="SizeUpRadius"/> of it (riders off
    /// hunting casters, archers kiting: in the fight as much as the enemy it counts there), and the weight of the enemy
    /// soldiers its player sees within <see cref="SizeUpRadius"/> of it (still fighting: not beaten, not running, not aboard a ship).
    /// </summary>
    public (long Ours, long Theirs) Odds(Army a)
    {
        var u = U;
        long ours = 0, r2 = (long)SizeUpRadius * SizeUpRadius;
        foreach (var m in a.Roll)
        {
            int i = u.IndexOf(m.Id);
            if (i < 0 || m.Healing) continue;
            // Its reserve held back behind it is in the fight too, whether it trails close or is on its way round (ArmySystem.Reserve.cs).
            if (m.InBody || m.Reserve || Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), a.PosX, a.PosZ) <= r2) ours += Power(i);
        }
        return (ours, Enemy(a.Owner, a.PosX, a.PosZ, out _, out _));
    }

    /// <summary>
    /// For an army regrouping: the weight of all its soldiers not off healing (the healed and the reinforcements count,
    /// wherever they are), and the enemy weight it fled from as it remembers it.
    /// </summary>
    public (long Ours, long Threat) RegroupOdds(Army a)
    {
        long ours = 0;
        foreach (var m in a.Roll)
            if (!m.Healing && U.IndexOf(m.Id) is var i && i >= 0) ours += Power(i);
        return (ours, a.Threat);
    }

    /// <summary>
    /// The weight of the enemy soldiers the player sees within <see cref="SizeUpRadius"/> of column (x, z) that are still
    /// fighting, and their middle (x, z itself with none).
    /// </summary>
    private long Enemy(int player, int x, int z, out int cx, out int cz) => Enemy(player, x, z, SizeUpRadius, out cx, out cz);

    /// <summary>The same as <see cref="Enemy(int, int, int, out int, out int)"/>, within <paramref name="radius"/> columns.</summary>
    private long Enemy(int player, int x, int z, int radius, out int cx, out int cz)
    {
        var u = U;
        long theirs = 0, sx = 0, sz = 0;
        int n = 0;
        long r2 = (long)radius * radius;
        for (int t = 0; t < u.Count; t++)
        {
            if (u.Hp[t] <= 0 || u.Subdued[t] || u.Rout[t] > 0 || u.Aboard[t] != 0) continue;
            if (u.Owner[t] >= Simulation.WildPlayer || !_sim.Truces.Hostile(player, u.Owner[t])) continue;
            int tx = u.X[t].FloorToInt(), tz = u.Z[t].FloorToInt();
            if (Dist2(tx, tz, x, z) > r2) continue;
            if (!_sim.Vision.SeesUnit(player, t)) continue;
            long p = Power(t);
            if (p == 0) continue;
            theirs += p;
            sx += tx;
            sz += tz;
            n++;
        }
        (cx, cz) = n > 0 ? ((int)(sx / n), (int)(sz / n)) : (x, z);
        return theirs;
    }

    /// <summary>True if the army reads the battle now: it has a goal, the player has not turned it off or called a charge.</summary>
    private static bool Reads(Army a) => a.Goal != ArmyGoal.None && a.ReadsBattle && !a.Committed;

    /// <summary>True if the army is outmatched where it stands, before or in a fight.</summary>
    private static bool Outmatched(long ours, long theirs) => theirs > 0 && theirs * 100 >= ours * OutmatchedPercent;

    /// <summary>
    /// True if the fight is going against the army: the enemy has the edge (<see cref="LosingPercent"/>), and since its last
    /// look the army has lost at least <see cref="LossPercent"/> of its weight and at least twice the share the enemy has.
    /// </summary>
    private static bool Losing(Army a, long ours, long theirs) => Losing(a.StockOurs, a.StockTheirs, ours, theirs);

    /// <summary>
    /// <see cref="Losing(Army, long, long)"/> from the weights at the last look (<paramref name="wasOurs"/>,
    /// <paramref name="wasTheirs"/>) and now.
    /// </summary>
    public static bool Losing(long wasOurs, long wasTheirs, long ours, long theirs)
    {
        if (theirs == 0 || wasOurs <= 0 || theirs * 100 < ours * LosingPercent) return false;
        long lost = wasOurs - ours;
        if (lost * 100 < wasOurs * LossPercent) return false;
        long theirLost = System.Math.Max(0, wasTheirs - theirs);
        return lost * wasTheirs >= 2 * theirLost * wasOurs;
    }

    /// <summary>Takes stock of the fight every <see cref="StockSeconds"/>, for <see cref="Losing"/>.</summary>
    private void TakeStock(Army a, long ours, long theirs)
    {
        if (a.StockTick != 0 && _sim.Tick - a.StockTick < StockSeconds * Simulation.TicksPerSecond) return;
        a.StockTick = _sim.Tick;
        a.StockOurs = ours;
        a.StockTheirs = theirs;
    }

    /// <summary>
    /// Reads the battle for an army going about its goal: true if it fell back to regroup (outmatched, or losing the
    /// fight), false if it fights on.
    /// </summary>
    private bool ReadBattle(Army a, List<int> fit)
    {
        if (!Reads(a)) return false;
        var (ours, theirs) = Odds(a);
        ours += Allies(a, a.PosX, a.PosZ); // the armies of its host standing by it fight with it (ArmySystem.Joint.cs)
        if (Outmatched(ours, theirs) || Losing(a, ours, theirs))
        {
            Regroup(a, fit, theirs);
            return true;
        }
        TakeStock(a, ours, theirs);
        return false;
    }

    /// <summary>
    /// The army falls back to regroup at a rally point (see <see cref="PickRally"/>), remembering the enemy weight it fled
    /// from, until <see cref="Army.RegroupUntil"/> and better odds.
    /// </summary>
    private void Regroup(Army a, List<int> fit, long theirs, RallyKind only = RallyKind.None)
    {
        a.State = ArmyState.FallingBack;
        a.RegroupUntil = _sim.Tick + RegroupSeconds * Simulation.TicksPerSecond;
        a.Regroups++;
        a.Threat = theirs;
        a.FellTick = a.ThreatSeen = _sim.Tick;
        a.FellOurs = RegroupOdds(a).Ours;
        Enemy(a.Owner, a.PosX, a.PosZ, out int ex, out int ez);
        // Where it looks again is the enemy's middle: looking at the spot it stood on, an enemy 15 columns past it out of
        // sight counted as gone, and it went straight back in (issue #650).
        (a.FledX, a.FledZ) = (ex, ez);
        (a.Rally, a.RallyX, a.RallyZ) = PickRally(a, ex, ez, only);
        // Cover the withdrawal: caltrops behind, smoke over the line (only those that have them ready).
        var ids = Ids(fit);
        Issue(new CaltropsCommand(a.Owner, ids));
        Issue(new SmokeCommand(a.Owner, ids));
        Withdraw(a, fit, force: true);
    }

    /// <summary>
    /// One look at an army regrouping: it looks again at the place it fled from if it can see it, and goes out again when
    /// <see cref="Regrouping"/> says so, telling the player why. True if it goes out.
    /// </summary>
    private bool Regrouped(Army a)
    {
        if (_sim.Vision.Sees(a.Owner, a.FledX, a.FledZ))
        {
            a.Threat = Enemy(a.Owner, a.FledX, a.FledZ, out _, out _);
            a.ThreatSeen = _sim.Tick;
        }
        var v = Regrouping(a);
        if (!v.Go) return false;
        int pct = v.Threat == 0 ? 0 : (int)System.Math.Min(999, v.Ours * 100 / v.Threat);
        _sim.Events.ArmyBackIn(a.Owner, a.Id, a.PosX, a.PosZ, v.Why, pct);
        return true;
    }

    /// <summary>
    /// The enemy weight an army regrouping reckons is where it fled: what it last saw there, a tenth less (<see cref="ThreatFadePercent"/>)
    /// for every <see cref="ThreatFadeSeconds"/> it has not seen the place since, down to half (<see cref="ThreatFadeMost"/>).
    /// </summary>
    public long ThreatNow(Army a)
    {
        long unseen = (_sim.Tick - System.Math.Max(a.ThreatSeen, a.FellTick)) / ((long)ThreatFadeSeconds * Simulation.TicksPerSecond);
        long fade = System.Math.Min(ThreatFadeMost, System.Math.Max(0, unseen) * ThreatFadePercent);
        return a.Threat * (100 - fade) / 100;
    }

    /// <summary>
    /// How an army regrouping stands (issue #650). It waits at least <see cref="RegroupSeconds"/>; then it goes back in once
    /// its weight (all its soldiers not off healing, and the armies of its host fighting where it fled or standing by it) is
    /// <see cref="ReengagePercent"/> of the enemy it fled (<see cref="ThreatNow"/>), or <see cref="EvenPercent"/> of it once
    /// it is healed (none off healing, its soldiers at <see cref="RestedPercent"/> of their hit points, and, kept up to
    /// strength, none still training for it), reinforced (its own weight <see cref="ReinforcedPercent"/> more than when it
    /// fell back) or it fell back <see cref="PatienceSeconds"/> ago. An enemy that has gone counts as nothing.
    /// </summary>
    public RegroupView Regrouping(Army a)
    {
        var (own, _) = RegroupOdds(a);
        long ours = own + System.Math.Max(Allies(a, a.FledX, a.FledZ), Allies(a, a.PosX, a.PosZ));
        long threat = ThreatNow(a);
        long tps = Simulation.TicksPerSecond;
        long waitLeft = System.Math.Max(0, a.RegroupUntil - _sim.Tick);
        long patienceLeft = System.Math.Max(0, a.FellTick + PatienceSeconds * tps - _sim.Tick);
        bool training = a.Keep && Manned(a) is var (have, coming) && coming > 0 && have < a.KeptAt;
        bool healed = !training && Rested(a);
        bool reinforced = a.FellOurs > 0 && own * 100 >= a.FellOurs * (100 + ReinforcedPercent);
        bool waited = patienceLeft == 0;
        bool stronger = ours * 100 >= threat * ReengagePercent;
        bool even = ours * 100 >= threat * EvenPercent;
        bool eased = healed || reinforced || waited;
        var why = stronger ? BackInWhy.Stronger : reinforced ? BackInWhy.Reinforced : healed ? BackInWhy.Healed : BackInWhy.Waited;
        bool go = waitLeft == 0 && ours > 0 && (stronger || even && eased);
        var wait = go ? RegroupWait.None
            : waitLeft > 0 ? RegroupWait.Time
            : training ? RegroupWait.Reinforcements
            : !eased && even ? RegroupWait.Healing
            : RegroupWait.Odds;
        return new RegroupView(ours, threat, eased ? EvenPercent : ReengagePercent, go, wait, why, waitLeft, patienceLeft);
    }

    /// <summary>Why an army went back in, for the player.</summary>
    public static string BackInText(BackInWhy why) => why switch
    {
        BackInWhy.Healed => "its soldiers are healed and the odds are even",
        BackInWhy.Reinforced => "reinforcements came and the odds are even",
        BackInWhy.Waited => "it has waited long enough and the odds are even",
        _ => "it is stronger than the enemy it fled",
    };

    /// <summary>True if none of the army's soldiers is off healing and together they have <see cref="RestedPercent"/> of their most hit points.</summary>
    private bool Rested(Army a)
    {
        var u = U;
        long hp = 0, most = 0;
        foreach (var m in a.Roll)
        {
            int i = u.IndexOf(m.Id);
            if (i < 0) continue;
            if (m.Healing) return false;
            hp += u.Hp[i];
            most += _sim.MaxHpOf(i);
        }
        return most > 0 && hp * 100 >= most * RestedPercent;
    }

    /// <summary>
    /// Sends the fit soldiers to the army's rally point without fighting, unless there or on their way already: in its shape,
    /// at the pace of the slowest, if it marches in formation; else each on its own.
    /// </summary>
    private void Withdraw(Army a, List<int> fit, bool force = false)
    {
        var u = U;
        var go = new List<int>();
        foreach (int i in fit)
        {
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if (!Far(x, z, a.RallyX, a.RallyZ, RallyRadius)) continue;
            bool on = u.Order[i] == UnitOrder.Move && !u.FightsOnTheWay(i) && !Far(u.OrderX[i], u.OrderZ[i], a.RallyX, a.RallyZ, RallyRadius);
            if (force || !on) go.Add(i);
        }
        if (go.Count == 0) return;
        if (force && a.Formation && go.Count >= 2) Issue(new FormationMoveCommand(a.Owner, Ids(go), a.RallyX, a.RallyZ, a.RallyX, a.RallyZ));
        else Issue(new MoveCommand(a.Owner, Ids(go), a.RallyX, a.RallyZ));
    }

    /// <summary>
    /// Where the army regroups: the nearest to its main body of the player's finished town halls and towers and its healers
    /// not in the army, leaving out any the enemy is standing round in strength (as much weight as the army's within
    /// <see cref="SizeUpRadius"/>) or that lies past the enemy (its middle within half that of the way there). With none,
    /// the nearest town hall even so; with no town hall either, <see cref="BackOff"/> columns straight away from the enemy.
    /// </summary>
    /// <remarks>
    /// With <paramref name="only"/> (a battle plan's rule, see <c>ArmySystem.Plans.cs</c>) it looks first at rally points of
    /// that kind alone, and at every kind only with none safe.
    /// </remarks>
    private (RallyKind Kind, int X, int Z) PickRally(Army a, int ex, int ez, RallyKind only = RallyKind.None)
    {
        if (only != RallyKind.None && PickRallyOf(a, ex, ez, only) is { } of) return of;
        return PickRallyOf(a, ex, ez, RallyKind.None) ?? Away(a, ex, ez);
    }

    /// <summary>The nearest safe rally point (of kind <paramref name="only"/>, or any with None), or the nearest town hall with any; null with none.</summary>
    private (RallyKind Kind, int X, int Z)? PickRallyOf(Army a, int ex, int ez, RallyKind only)
    {
        var (ours, _) = Odds(a);
        RallyKind best = RallyKind.None;
        int bx = 0, bz = 0;
        long bestD = long.MaxValue;
        void Consider(RallyKind kind, int x, int z)
        {
            long d = Dist2(a.PosX, a.PosZ, x, z);
            if (d >= bestD || PastEnemy(a.PosX, a.PosZ, x, z, ex, ez)) return;
            if (Enemy(a.Owner, x, z, out _, out _) is var there && there > 0 && there >= ours) return;
            (best, bx, bz, bestD) = (kind, x, z, d);
        }
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner != a.Owner || !b.Active) continue;
            var kind = b.Def.Kind switch
            {
                BuildingKind.TownHall => RallyKind.Town,
                BuildingKind.Tower => RallyKind.Tower,
                _ => RallyKind.None,
            };
            if (kind == RallyKind.None || only != RallyKind.None && kind != only || !_sim.Economy.AccessSpot(b, out int x, out int z, out _)) continue;
            Consider(kind, x, z);
        }
        var u = U;
        for (int i = 0; i < u.Count && only is RallyKind.None or RallyKind.Healer; i++)
        {
            if (u.Owner[i] != a.Owner || u.Hp[i] <= 0 || u.Aboard[i] != 0 || u.Subdued[i]) continue;
            var def = _sim.Content.Units[u.Def[i]];
            if (def.Heal == 0 || def.Machine || def.IsBoat || a.Find(u.Id[i]) >= 0) continue;
            Consider(RallyKind.Healer, u.X[i].FloorToInt(), u.Z[i].FloorToInt());
        }
        if (best != RallyKind.None) return (best, bx, bz);
        if (only != RallyKind.None) return null;
        if (Home(a.Owner, a.PosX, a.PosZ) is { } hall && _sim.Economy.AccessSpot(hall, out int hx, out int hz, out _))
            return (RallyKind.Town, hx, hz);
        return null;
    }

    /// <summary>Nowhere to go: <see cref="BackOff"/> columns straight away from the enemy's middle (ex, ez).</summary>
    private (RallyKind Kind, int X, int Z) Away(Army a, int ex, int ez)
    {
        // Nowhere to go: straight away from the enemy.
        long dx = a.PosX - ex, dz = a.PosZ - ez;
        long len = IntMath.ISqrt(dx * dx + dz * dz);
        if (len == 0) (dx, dz, len) = (0, -1, 1);
        int ax = (int)System.Math.Clamp(a.PosX + dx * BackOff / len, 0, _sim.World.SizeX - 1);
        int az = (int)System.Math.Clamp(a.PosZ + dz * BackOff / len, 0, _sim.World.SizeZ - 1);
        return (RallyKind.Away, ax, az);
    }

    /// <summary>True if the enemy's middle (ex, ez) lies in the way from (x0, z0) to (x1, z1): along it, and within half the size-up radius of it.</summary>
    private static bool PastEnemy(int x0, int z0, int x1, int z1, int ex, int ez)
    {
        long dx = x1 - x0, dz = z1 - z0, qx = ex - x0, qz = ez - z0;
        long len2 = dx * dx + dz * dz;
        if (len2 == 0) return false;
        long along = qx * dx + qz * dz;
        if (along <= 0 || along >= len2) return false;
        // Distance from the line, squared: |q x d|^2 / |d|^2.
        long cross = qx * dz - qz * dx;
        long half = SizeUpRadius / 2;
        return cross * cross <= half * half * len2;
    }

    /// <summary>Turns reading the battle on or off for the player's army; off, an army regrouping goes out again at once.</summary>
    internal void Apply(ArmySenseCommand c)
    {
        var a = Get(c.Army);
        if (a == null || a.Owner != c.PlayerId) return;
        a.ReadsBattle = c.On;
        if (!c.On && a.State == ArmyState.FallingBack && a.RegroupUntil > 0) Resume(a);
    }
}
