using System;
using System.Collections.Generic;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>Where an army setting an ambush stands with it (see <c>ArmySystem.Ambush.cs</c>).</summary>
public enum AmbushStep : byte
{
    /// <summary>Not setting an ambush.</summary>
    None = 0,
    /// <summary>On its way to the cover by the trap, each soldier to a covered column of its own.</summary>
    Hiding,
    /// <summary>Lying in wait in cover, hidden and holding its fire, for the enemy to come well into the trap.</summary>
    Waiting,
    /// <summary>Sprung: it strikes the enemy in the trap together, and fights there until the trap is quiet again.</summary>
    Sprung,
    /// <summary>Found and outmatched: slipping away, without fighting, to other cover further from whoever found it.</summary>
    Slipping,
}

/// <summary>
/// Setting an ambush (see "Armies" in docs/rules.md, <see cref="ArmyGoal.Ambush"/>): the player picks the trap, a spot on a road,
/// in a pass or anywhere the enemy will come by. The army looks for cover near it (woods, bushes, or behind a rise in the ground,
/// <see cref="Covered"/>), each soldier takes a covered column of its own (<see cref="PickHides"/>), and it lies in wait there,
/// hidden and holding its fire: an enemy sees a soldier lying in cover only from close by (<see cref="VisionSystem.SpotSubmerged"/>
/// columns), or from <see cref="KeenSpot"/> with keen eyes (<see cref="Keen"/>: riders, flyers, heroes and far-sighted scouts).
/// Once the enemy is well inside the trap it strikes together, each soldier's first blow harder for the surprise
/// (<see cref="SurprisePercent"/>) and the enemy in the trap shaken (<see cref="SurpriseMorale"/>). An enemy too strong for it
/// is let pass. Found by the enemy, it fights, or slips away if it is outmatched and its battle plan (or, with none, its own
/// judgment) says to fall back. Once the trap is quiet again it goes back into cover and waits for the next.
/// Like the rest of the army's orders it acts through the commands a player could give. All numbers are first guesses.
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>How far from the trap's spot (columns) an enemy counts as in the trap.</summary>
    public const int TrapRadius = 8;
    /// <summary>How near the trap's spot (columns) an enemy must come before the ambush is sprung: well inside the trap.</summary>
    public const int TrapInside = 4;
    /// <summary>How far from the trap's spot (columns, each way) an army looks for cover to lie in.</summary>
    public const int HideReach = 14;
    /// <summary>The nearest to the trap's spot (columns) an army lies in wait: off the road, not on it.</summary>
    public const int HideGap = 4;
    /// <summary>How far round the middle of its cover (columns, each way) an army's soldiers spread out to lie in it.</summary>
    public const int HideSpread = 3;
    /// <summary>How far (columns) a unit with keen eyes (<see cref="Keen"/>) spots soldiers lying in cover.</summary>
    public const int KeenSpot = 8;
    /// <summary>A unit sees far enough to have keen eyes with this much sight or more.</summary>
    public const int KeenSight = 12;
    /// <summary>How much harder (percent) each soldier's first blow out of the ambush is.</summary>
    public const int SurprisePercent = 50;
    /// <summary>The morale every enemy in the trap loses as the ambush is sprung on it.</summary>
    public const int SurpriseMorale = 30;
    /// <summary>How long (seconds) after the ambush is sprung a soldier's first blow still counts as a surprise.</summary>
    public const int SurpriseSeconds = 30;
    /// <summary>How long (seconds) the trap is quiet, with no enemy round it, before a sprung army goes back into cover.</summary>
    public const int QuietSeconds = 8;
    /// <summary>How near one of its soldiers (columns) an army lying in wait hears an enemy it does not see.</summary>
    public const int HearRadius = 10;
    /// <summary>How near one of its soldiers (columns) an enemy may come before the army strikes rather than be stumbled on.</summary>
    public const int AlertRadius = 4;
    /// <summary>An army slipping away looks for cover at least this far (columns) from whoever found it.</summary>
    public const int SlipGap = 12;
    /// <summary>The longest (seconds) an army takes to get into cover before it lies in wait where it is.</summary>
    public const int HideSeconds = 30;

    // How many armies lie in wait now (counted after every step), so the questions below cost nothing without one.
    private int _lying;

    /// <summary>True if any army is lying in wait now, so some soldiers may be hidden in cover.</summary>
    public bool AnyLying => _lying > 0;

    /// <summary>True if a unit of this kind has keen eyes and spots an ambush from further: a rider, a flyer, a hero or a far-sighted scout.</summary>
    public static bool Keen(UnitDef def) => def.Hero || def.Flies || def.Role == UnitRole.Cavalry || def.Sight >= Fix64.FromInt(KeenSight);

    /// <summary>
    /// True if unit i is a soldier of an army lying in wait, in cover and standing still: other players see it only from close
    /// by, or from <see cref="KeenSpot"/> with keen eyes, and nobody goes for it on their own from further.
    /// </summary>
    public bool Hidden(int i)
    {
        if (_lying == 0 || (uint)i >= (uint)U.Count) return false;
        var u = U;
        if (u.Order[i] != UnitOrder.Idle || u.Target[i] != 0 || u.Glowing[i] > 0) return false;
        int id = u.Id[i];
        foreach (var a in _armies)
            if (a.Ambush == AmbushStep.Waiting && a.Hidden.BinarySearch(id) >= 0) return true;
        return false;
    }

    /// <summary>True if unit i is a soldier of an army lying in wait: it holds its fire, going for nobody on its own.</summary>
    public bool HoldsFire(int i)
    {
        if (_lying == 0 || (uint)i >= (uint)U.Count) return false;
        int id = U.Id[i];
        foreach (var a in _armies)
            if (a.Ambush == AmbushStep.Waiting && a.Lying.BinarySearch(id) >= 0) return true;
        return false;
    }

    private void CountLying()
    {
        _lying = 0;
        foreach (var a in _armies) if (a.Ambush == AmbushStep.Waiting) _lying++;
    }

    /// <summary>The goal is set: an ambush picks its cover now and makes for it; any other goal forgets the ambush.</summary>
    private void SetAmbush(Army a)
    {
        a.Lying.Clear();
        a.Hidden.Clear();
        a.Spotter = 0;
        a.LetPass = 0;
        if (!Ambushes(a))
        {
            a.Ambush = AmbushStep.None;
            a.Hides.Clear();
            return;
        }
        a.Ambush = AmbushStep.Hiding;
        a.AmbushTick = _sim.Tick;
        if (a.Goal == ArmyGoal.Waylay) SetWaylay(a); // it lays its own trap (ArmySystem.Waylay.cs)
        PickHides(a, -1, -1);
        CountLying();
    }

    /// <summary>
    /// True if column (x, z), for a soldier standing at level y, is in cover from the trap at (fx, fz): woods or bushes round it
    /// (a trunk, leaves or a bush at its height in two or more of its own column and the eight round it, or leaves over its head),
    /// or a rise in the ground between it and the trap (natural ground over its knees one or two columns toward the trap).
    /// </summary>
    public bool Covered(int x, int y, int z, int fx, int fz)
    {
        var w = _sim.World;
        int leafy = 0;
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
        {
            int cx = x + dx, cz = z + dz;
            if ((uint)cx >= (uint)w.SizeX || (uint)cz >= (uint)w.SizeZ) continue;
            for (int k = y; k <= y + 2; k++)
            {
                var b = w.Get(cx, k, cz);
                if (!BlockInfo.IsTrunk(b) && !BlockInfo.IsLeaves(b) && !BlockInfo.IsBush(b)) continue;
                leafy++;
                break;
            }
        }
        if (leafy >= 2) return true;
        for (int k = y + 2; k <= y + 5; k++)
            if (BlockInfo.IsLeaves(w.Get(x, k, z))) return true;
        int sx = Math.Sign(fx - x), sz = Math.Sign(fz - z);
        if (sx == 0 && sz == 0) return false;
        for (int s = 1; s <= 2; s++)
        {
            int cx = x + sx * s, cz = z + sz * s;
            if ((uint)cx >= (uint)w.SizeX || (uint)cz >= (uint)w.SizeZ) break;
            var b = w.Get(cx, y + 1, cz);
            if (BlockInfo.IsSolid(b) && !BlockInfo.IsBuilt(b) && !BlockInfo.IsTrunk(b) && !BlockInfo.IsLeaves(b)) return true;
        }
        return false;
    }

    private readonly List<int> _cover = new();

    /// <summary>
    /// Picks the army's cover by its trap: over ground its soldiers can walk to from the trap within <see cref="HideReach"/>
    /// columns each way, the covered columns (<see cref="Covered"/>), dry and safe, at least <see cref="HideGap"/> from the
    /// trap's spot (and, slipping away, at least <see cref="SlipGap"/> from (awayX, awayZ)). The middle of its cover is the covered
    /// column with the most covered columns within <see cref="HideSpread"/> of it, less a column for each column it lies from the
    /// trap, so it lies close enough to strike; its soldiers lie on the covered columns round that middle, nearest first. With no
    /// cover at all it lies on the trap's best ground, in plain sight. False if it found no cover.
    /// </summary>
    private bool PickHides(Army a, int awayX, int awayZ)
    {
        var g = _sim.Walkable;
        _cover.Clear();
        int start = g.NearestNode(a.X, a.Z, -1);
        if (start >= 0)
        {
            _groundSeen.Clear();
            _groundOpen.Clear();
            _groundSeen.Add(start);
            _groundOpen.Enqueue(start);
            while (_groundOpen.Count > 0)
            {
                int n = _groundOpen.Dequeue();
                for (int d = 0; d < 8; d++)
                {
                    int m = g.Step(n, d);
                    if (m < 0) continue;
                    int mx = g.ColumnX(m), mz = g.ColumnZ(m);
                    if (Math.Abs(mx - a.X) > HideReach || Math.Abs(mz - a.Z) > HideReach) continue;
                    if (_groundSeen.Add(m)) _groundOpen.Enqueue(m);
                }
                if (g.IsWet(n) || g.IsHazard(n) || g.InGateAt(n)) continue;
                int x = g.ColumnX(n), z = g.ColumnZ(n);
                if (!Far(x, z, a.X, a.Z, HideGap - 1)) continue;
                if (awayX >= 0 && !Far(x, z, awayX, awayZ, SlipGap)) continue;
                if (!Covered(x, g.Level(n), z, a.X, a.Z)) continue;
                _cover.Add(z << 16 | x);
            }
            _cover.Sort();
        }
        a.Hides.Clear();
        if (_cover.Count == 0)
        {
            if (awayX >= 0) return false;
            (a.HideX, a.HideZ) = GoodGround(a.X, a.Z);
            return false;
        }
        int best = -1;
        long bestScore = long.MinValue;
        foreach (int c in _cover)
        {
            int x = c & 0xFFFF, z = c >> 16, near = 0;
            foreach (int o in _cover)
                if (Math.Abs((o & 0xFFFF) - x) <= HideSpread && Math.Abs((o >> 16) - z) <= HideSpread) near++;
            long score = near * 4L - IntMath.ISqrt(Dist2(x, z, a.X, a.Z));
            if (score <= bestScore) continue;
            bestScore = score;
            best = c;
        }
        (a.HideX, a.HideZ) = (best & 0xFFFF, best >> 16);
        foreach (int o in _cover)
            if (Math.Abs((o & 0xFFFF) - a.HideX) <= HideSpread && Math.Abs((o >> 16) - a.HideZ) <= HideSpread) a.Hides.Add(o);
        int hx = a.HideX, hz = a.HideZ;
        a.Hides.Sort((p, q) =>
        {
            int c = Dist2(p & 0xFFFF, p >> 16, hx, hz).CompareTo(Dist2(q & 0xFFFF, q >> 16, hx, hz));
            return c != 0 ? c : p.CompareTo(q);
        });
        return true;
    }

    /// <summary>The column (x, z) the army's k-th fit soldier lies on: a covered column of its own, or the middle of its cover.</summary>
    private static (int X, int Z) HideOf(Army a, int k) =>
        a.Hides.Count == 0 ? (a.HideX, a.HideZ) : (a.Hides[k % a.Hides.Count] & 0xFFFF, a.Hides[k % a.Hides.Count] >> 16);

    /// <summary>
    /// One look at an army setting an ambush that has not sprung it: on its way into cover, lying in wait, or slipping away.
    /// True: the army has had its orders for this step (it neither reads the battle nor adapts while it lies hidden).
    /// </summary>
    private bool StepAmbush(Army a, List<int> fit)
    {
        var u = U;
        long tick = _sim.Tick;
        switch (a.Ambush)
        {
            case AmbushStep.Hiding:
            case AmbushStep.Slipping:
            {
                // Set upon on its way into cover: the ambush is off, and it fights (it slips away only once lying in wait).
                bool fighting = false;
                foreach (int i in fit) fighting |= u.Target[i] != 0;
                if (fighting)
                {
                    _inTrap.Clear();
                    var look = LookAtTrap(a, fit, _inTrap);
                    _sim.Events.ArmyAmbush(a.Owner, a.Id, a.X, a.Z, look.Inside, ArmyAmbushNews.Found);
                    Spring(a, fit, look, surprise: false);
                    return true;
                }
                bool fresh = a.Fresh;
                a.Fresh = false;
                bool there = true;
                for (int k = 0; k < fit.Count; k++)
                {
                    int i = fit[k];
                    var (hx, hz) = HideOf(a, k);
                    bool far = Far(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), hx, hz, 1);
                    there &= !far;
                    if (!far || !(fresh || Idle(i))) continue;
                    // Each to its own covered column, quietly: it picks no fight on the way (it still answers one that hits it).
                    Issue(new MoveCommand(a.Owner, new[] { u.Id[i] }, hx, hz));
                }
                if (there || tick - a.AmbushTick >= HideSeconds * Tps) LieInWait(a, fit);
                return true;
            }
            case AmbushStep.Waiting:
                return Wait(a, fit);
        }
        return false;
    }

    private void LieInWait(Army a, List<int> fit)
    {
        a.Ambush = AmbushStep.Waiting;
        a.AmbushTick = _sim.Tick;
        a.AmbushHp = HpOf(fit);
        Mark(a, fit);
        CountLying();
    }

    private int HpOf(List<int> fit)
    {
        int hp = 0;
        foreach (int i in fit) hp += U.Hp[i];
        return hp;
    }

    /// <summary>Notes which of the army's fit soldiers lie in wait (all of them) and which are hidden in cover now.</summary>
    private void Mark(Army a, List<int> fit)
    {
        var u = U;
        a.Lying.Clear();
        a.Hidden.Clear();
        foreach (int i in fit)
        {
            a.Lying.Add(u.Id[i]);
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if (Covered(x, u.Y[i], z, a.X, a.Z)) a.Hidden.Add(u.Id[i]);
        }
        a.Lying.Sort();
        a.Hidden.Sort();
    }

    /// <summary>What an army lying in wait knows of the enemy round its trap at one look.</summary>
    private struct TrapLook
    {
        public long Weight;   // the enemy soldiers' weight within SizeUpRadius of the trap or of the army
        public int Near;      // enemy units round the trap (within SizeUpRadius)
        public int Inside;    // of them, those in the trap (within TrapRadius)
        public int Deep;      // of them, those well inside (within TrapInside)
        public int Close;     // enemy units within AlertRadius of one of its soldiers
        public long Sx, Sz;   // the sum of where those in the trap stand
    }

    /// <summary>
    /// The enemy round the army's trap that it knows of: the units its player sees, or that it hears within <see cref="HearRadius"/>
    /// of one of its soldiers, hostile to it (wild monsters too), not beaten, running, aboard a ship or wild game.
    /// </summary>
    private TrapLook LookAtTrap(Army a, List<int> fit, List<int>? inside)
    {
        var u = U;
        var look = new TrapLook();
        long reach2 = (long)SizeUpRadius * SizeUpRadius;
        for (int t = 0; t < u.Count; t++)
        {
            if (u.Hp[t] <= 0 || u.Subdued[t] || u.Rout[t] > 0 || u.Aboard[t] != 0) continue;
            if (!_sim.Truces.Hostile(a.Owner, u.Owner[t])) continue;
            var def = _sim.Content.Units[u.Def[t]];
            if (def.IsGame || u.Town[t] != 0 && u.Owner[t] == Simulation.WildPlayer) continue;
            int tx = u.X[t].FloorToInt(), tz = u.Z[t].FloorToInt();
            long d2 = Dist2(tx, tz, a.X, a.Z);
            bool round = d2 <= reach2 || !Far(tx, tz, a.PosX, a.PosZ, SizeUpRadius);
            if (!round) continue;
            long near2 = long.MaxValue;
            foreach (int i in fit) near2 = Math.Min(near2, Dist2(tx, tz, u.X[i].FloorToInt(), u.Z[i].FloorToInt()));
            if (!_sim.Vision.SeesUnit(a.Owner, t) && near2 > (long)HearRadius * HearRadius) continue;
            look.Weight += Power(t);
            if (near2 <= (long)AlertRadius * AlertRadius) look.Close++;
            if (d2 > reach2) continue;
            look.Near++;
            if (d2 > (long)TrapRadius * TrapRadius) continue;
            look.Inside++;
            look.Sx += tx;
            look.Sz += tz;
            inside?.Add(t);
            if (d2 <= (long)TrapInside * TrapInside) look.Deep++;
        }
        return look;
    }

    /// <summary>
    /// The player whose unit sees one of the army's soldiers lying in wait, and that unit (index; the one of theirs nearest it),
    /// or (-1, -1) while nobody has found it.
    /// </summary>
    private (int Player, int Spotter) FoundBy(Army a, List<int> fit)
    {
        var u = U;
        if (_sim.Fog)
        {
            for (int p = 0; p < Simulation.WildPlayer; p++)
            {
                if (!_sim.Truces.Hostile(a.Owner, p)) continue;
                foreach (int i in fit)
                    if (_sim.Vision.SeesUnit(p, i)) return (p, NearestOf(p, u.X[i].FloorToInt(), u.Z[i].FloorToInt()));
            }
            return (-1, -1);
        }
        // With fog of war off everything is in sight: a soldier in cover is found as it would be with it on, from close by or
        // by keen eyes, and one in the open by any enemy within its sight.
        for (int t = 0; t < u.Count; t++)
        {
            int p = u.Owner[t];
            if (p >= Simulation.WildPlayer || u.Hp[t] <= 0 || !_sim.Truces.Hostile(a.Owner, p)) continue;
            var def = _sim.Content.Units[u.Def[t]];
            long close = Keen(def) ? (long)KeenSpot * KeenSpot : (long)VisionSystem.SpotSubmerged * VisionSystem.SpotSubmerged;
            long sight = (long)def.Sight.FloorToInt() * def.Sight.FloorToInt();
            int tx = u.X[t].FloorToInt(), tz = u.Z[t].FloorToInt();
            foreach (int i in fit)
            {
                long d = Dist2(tx, tz, u.X[i].FloorToInt(), u.Z[i].FloorToInt());
                if (d <= (Hidden(i) ? close : sight)) return (p, t);
            }
        }
        return (-1, -1);
    }

    /// <summary>The player's unit (index) nearest column (x, z), or -1.</summary>
    private int NearestOf(int player, int x, int z)
    {
        var u = U;
        int best = -1;
        long bestD = long.MaxValue;
        for (int t = 0; t < u.Count; t++)
        {
            if (u.Owner[t] != player || u.Hp[t] <= 0) continue;
            long d = Dist2(u.X[t].FloorToInt(), u.Z[t].FloorToInt(), x, z);
            if (d >= bestD) continue;
            best = t;
            bestD = d;
        }
        return best;
    }

    /// <summary>
    /// True if the army strikes an enemy of this weight rather than let it pass, or slip away once found: it does unless that
    /// enemy outnumbers it (<see cref="OutnumberedPercent"/>, counting the armies of its host by it). Outnumbered, its battle plan
    /// decides: the plan's rule for being outnumbered, if it has one (a fall-back slips away, anything else fights), otherwise
    /// any fall-back rule in it; with no plan, its own judgment (it slips away while it reads the battle). Called to charge, it fights.
    /// </summary>
    private bool Strikes(Army a, long theirs)
    {
        long ours = 0;
        foreach (var m in a.Roll)
            if (!m.Healing && U.IndexOf(m.Id) is var i && i >= 0) ours += Power(i);
        ours += Allies(a, a.PosX, a.PosZ);
        if (theirs == 0 || theirs * 100 < ours * OutnumberedPercent || a.Committed) return true;
        if (a.Rules.Count == 0) return !a.ReadsBattle;
        foreach (var r in a.Rules)
            if (r.When == BattleWhen.Outnumbered) return !IsFallBack(r.Do);
        return !FallsBack(a);
    }

    private readonly List<int> _inTrap = new();

    /// <summary>One look at an army lying in wait (see the class notes).</summary>
    private bool Wait(Army a, List<int> fit)
    {
        var u = U;
        Mark(a, fit); // a reinforcement joins the ambush, a soldier that moved out of cover shows
        // A soldier that strayed or came out to it goes back to its covered column.
        for (int k = 0; k < fit.Count; k++)
        {
            int i = fit[k];
            var (hx, hz) = HideOf(a, k);
            if (Idle(i) && Far(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), hx, hz, 2))
                Issue(new MoveCommand(a.Owner, new[] { u.Id[i] }, hx, hz));
        }
        _inTrap.Clear();
        var look = LookAtTrap(a, fit, _inTrap);
        int hp = HpOf(fit);
        bool struck = hp < a.AmbushHp;
        foreach (int i in fit) struck |= u.Target[i] != 0;
        a.AmbushHp = hp;
        var (by, spotter) = FoundBy(a, fit);
        if (by >= 0 || struck)
        {
            a.Spotter = spotter >= 0 ? u.Id[spotter] : 0;
            if (by >= 0 && spotter >= 0)
            {
                _sim.Events.AmbushFound(by, a.Owner, a.Id, u.X[spotter].FloorToInt(), u.Z[spotter].FloorToInt(), fit.Count);
                LearnTrap(by, a.Owner, a.X, a.Z); // the finder remembers where it lay (ArmySystem.Lessons.cs)
                if (a.Goal == ArmyGoal.Waylay) Spend(a); // found here: the next trap lies elsewhere (ArmySystem.Waylay.cs)
            }
            if (Strikes(a, look.Weight))
            {
                // Found, it fights; set upon unseen, it still has the surprise.
                _sim.Events.ArmyAmbush(a.Owner, a.Id, a.X, a.Z, look.Inside, by >= 0 ? ArmyAmbushNews.Found : ArmyAmbushNews.Sprung);
                Spring(a, fit, look, surprise: by < 0);
            }
            else Slip(a, fit, spotter);
            return true;
        }
        // Well inside the trap: most of the enemy round it is in it, one well inside, or one about to stumble on its soldiers.
        bool deep = look.Inside > 0 && (look.Deep > 0 && look.Inside * 100 >= look.Near * 60 || look.Close > 0);
        if (!deep)
        {
            if (look.Inside == 0) a.LetPass = 0;
            // Waylaying, with nobody round: it may move its trap (ArmySystem.Waylay.cs).
            if (look.Near == 0 && look.Close == 0 && (_sim.Tick + a.Id * 7) % (WaylayLookSeconds * Tps) < Tps) Rethink(a, true);
            return true;
        }
        if (!Strikes(a, look.Weight))
        {
            // Too strong for it: it lets them pass and keeps hidden.
            if (a.LetPass == 0) _sim.Events.ArmyAmbush(a.Owner, a.Id, a.X, a.Z, look.Inside, ArmyAmbushNews.LetPass);
            a.LetPass = look.Inside;
            return true;
        }
        Spring(a, fit, look, surprise: true);
        _sim.Events.ArmyAmbush(a.Owner, a.Id, a.X, a.Z, look.Inside, ArmyAmbushNews.Sprung);
        return true;
    }

    /// <summary>
    /// The ambush is sprung: every soldier goes for the enemy in the trap together, war drums beating. With the surprise, each
    /// one's first blow within <see cref="SurpriseSeconds"/> is <see cref="SurprisePercent"/> harder and the enemy in the trap
    /// loses <see cref="SurpriseMorale"/> morale.
    /// </summary>
    private void Spring(Army a, List<int> fit, TrapLook look, bool surprise)
    {
        var u = U;
        a.Ambush = AmbushStep.Sprung;
        a.AmbushTick = _sim.Tick;
        a.Lying.Clear();
        a.Hidden.Clear();
        a.LetPass = 0;
        a.Springs++;
        CountLying();
        var ids = Ids(fit);
        NoteSpring(a); // they leap out of cover together, found or not (the look, ArmySystem.Waylay.cs)
        if (surprise)
        {
            _sim.Combat.PrimeAmbush(ids, _sim.Tick + SurpriseSeconds * Tps);
            _sim.Combat.ShakeAmbushed(_inTrap, SurpriseMorale);
            a.Surprises++;
            // Each side caught in it remembers where (ArmySystem.Lessons.cs).
            int caught = 0;
            foreach (int t in _inTrap)
            {
                int o = u.Owner[t];
                if ((uint)o >= Simulation.WildPlayer || (caught & 1 << o) != 0) continue;
                caught |= 1 << o;
                LearnTrap(o, a.Owner, a.X, a.Z);
            }
        }
        Issue(new ChargeCommand(a.Owner, ids));
        if (_inTrap.Count == 0)
        {
            Issue(new AttackMoveCommand(a.Owner, ids, a.X, a.Z));
            return;
        }
        // Each soldier falls on the enemy in the trap nearest it, and runs it down if it keeps walking.
        foreach (int i in fit)
        {
            int best = -1;
            long bestD = long.MaxValue;
            foreach (int t in _inTrap)
            {
                long d = Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), u.X[t].FloorToInt(), u.Z[t].FloorToInt());
                if (d >= bestD) continue;
                best = t;
                bestD = d;
            }
            Issue(new AttackCommand(a.Owner, new[] { u.Id[i] }, u.Id[best]));
        }
    }

    /// <summary>Found and outmatched: the army slips away to other cover further from whoever found it, or with none, falls back to regroup.</summary>
    private void Slip(Army a, List<int> fit, int spotter)
    {
        var u = U;
        a.Lying.Clear();
        a.Hidden.Clear();
        int sx = spotter >= 0 ? u.X[spotter].FloorToInt() : a.PosX, sz = spotter >= 0 ? u.Z[spotter].FloorToInt() : a.PosZ;
        _sim.Events.ArmyAmbush(a.Owner, a.Id, a.X, a.Z, 0, ArmyAmbushNews.Slipping);
        if (PickHides(a, sx, sz))
        {
            a.Ambush = AmbushStep.Slipping;
            a.AmbushTick = _sim.Tick;
            a.Fresh = true;
            a.Slips++;
            CountLying();
            StepAmbush(a, fit);
            return;
        }
        // Nowhere to hide from them: it falls back as reading the battle does, and sets the trap again once it is back.
        PickHides(a, -1, -1);
        a.Ambush = AmbushStep.Hiding;
        a.Slips++;
        CountLying();
        Regroup(a, fit, Enemy(a.Owner, a.PosX, a.PosZ, out _, out _));
    }

    /// <summary>
    /// An army whose ambush is sprung, at its goal: its idle soldiers go for the enemy round the trap; once the trap has been
    /// quiet for <see cref="QuietSeconds"/> it goes back into cover.
    /// </summary>
    private void PursueAmbush(Army a, List<int> body)
    {
        var u = U;
        var fit = Fit(a);
        var look = LookAtTrap(a, fit, null);
        if (look.Weight > 0 || look.Near > 0) a.AmbushTick = _sim.Tick;
        else if (_sim.Tick - a.AmbushTick >= QuietSeconds * Tps)
        {
            if (Rethink(a, false)) return; // waylaying: found or learned here, it lays its trap elsewhere (ArmySystem.Waylay.cs)
            a.Ambush = AmbushStep.Hiding;
            a.AmbushTick = _sim.Tick;
            a.Fresh = true;
            PickHides(a, -1, -1);
            return;
        }
        if (body.Count == 0) return;
        // The nearest enemy it knows of round the trap.
        int best = -1;
        long bestD = long.MaxValue;
        for (int t = 0; t < u.Count; t++)
        {
            if (u.Hp[t] <= 0 || u.Subdued[t] || u.Aboard[t] != 0 || !_sim.Truces.Hostile(a.Owner, u.Owner[t])) continue;
            if (_sim.Content.Units[u.Def[t]].IsGame) continue;
            int tx = u.X[t].FloorToInt(), tz = u.Z[t].FloorToInt();
            if (Far(tx, tz, a.X, a.Z, SizeUpRadius) || !_sim.Vision.SeesUnit(a.Owner, t)) continue;
            long d = Dist2(tx, tz, a.PosX, a.PosZ);
            if (d >= bestD) continue;
            best = t;
            bestD = d;
        }
        if (best >= 0)
        {
            int bx = u.X[best].FloorToInt(), bz = u.Z[best].FloorToInt();
            March(a, body, bx, bz, bx + bx - a.PosX, bz + bz - a.PosZ);
        }
    }
}

/// <summary>What an <see cref="GameEventKind.ArmyAmbush"/> tells the player of their army's ambush.</summary>
public enum ArmyAmbushNews : byte
{
    /// <summary>It sprang its ambush on the enemy in the trap.</summary>
    Sprung = 0,
    /// <summary>The enemy coming into the trap was too strong for it: it let them pass, hidden.</summary>
    LetPass,
    /// <summary>The enemy found it: it fights.</summary>
    Found,
    /// <summary>The enemy found it and it was outmatched: it slips away.</summary>
    Slipping,
    /// <summary>Waylaying, it moved its trap (the event's count is the <see cref="WaylayMove"/>, why).</summary>
    Moved,
}
