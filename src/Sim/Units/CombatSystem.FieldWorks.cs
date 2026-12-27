using System;
using System.Collections.Generic;
using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>The kinds of field works a soldier can throw up where it stands (see <c>CombatSystem.FieldWorks.cs</c>).</summary>
public enum FieldWorkKind : byte
{
    /// <summary>A row of sharpened stakes slanted at the enemy, a pace in front: riders and beasts that run onto them are stopped and hurt.</summary>
    Stakes,
    /// <summary>A trench dug where the soldier stands, its earth heaped into a bank in front: cover from shots, a ditch for the enemy.</summary>
    Trench,
    /// <summary>A barricade of posts and wicker a pace in front: cover from shots and blows for those behind it.</summary>
    Barricade,
    /// <summary>A small camp: a tent and a fire inside a ring of stakes, where its side rests as at home.</summary>
    Camp,
}

/// <summary>
/// Field works (see "Field works" in docs/rules.md): every faction's foot soldiers can dig in where they stand
/// (<see cref="DigInCommand"/>), throwing up a work of their own facing the enemy: a row of stakes, a trench, a barricade
/// or a camp (<see cref="FieldWorkKind"/>). The soldier stops and works at it for the kind's time
/// (<see cref="FieldWorkRules"/>); while it fights, the work waits; if it walks off or is given another order, the work
/// is left half done, and crumbles in <see cref="LeftTicks"/> unless one of its side digs in by it again. A finished
/// work stands for <see cref="FieldWorkRules.LastTicks"/>:
/// <list type="bullet">
/// <item>stakes stop a hostile rider or beast that runs onto them: it loses the stake damage (no armour stops it), any
/// charge it was on is broken and it struggles free at the stake pace; foot pick their way through slowly;</item>
/// <item>a unit of the side standing in its trench, or behind its barricade, takes less from shots and blasts (and
/// behind a barricade from blows too); hostile units crossing either are slowed;</item>
/// <item>the side's units in a camp rest there as at home (<see cref="AtHome"/>).</item>
/// </list>
/// Hostile units standing in a work wear it down, a hit point a second each, stakes lose more for every rider they stop,
/// and a work with none left is gone. A player has at most <see cref="FieldWorkRules.Most"/> at once, the oldest giving
/// way. Armies adapting to the enemy dig in on their own (<see cref="ArmyTactic.DigIn"/>), and so do computer players.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>
    /// A field work: its id, whose, its kind, the soldier building it (an id, 0 once nobody is), its middle and the way it
    /// faces (a direction of length <see cref="FaceLength"/>), where the builder stands, the ticks of work in it and needed,
    /// its hit points, the ticks it has left and the tick it was begun.
    /// </summary>
    public readonly record struct FieldWork(int Id, int Owner, FieldWorkKind Kind, int By, Fix64 X, int Y, Fix64 Z, int Dx, int Dz,
        Fix64 Sx, Fix64 Sz, int Built, int Need, int Hp, int Left, long Begun)
    {
        /// <summary>True once the work is done and does what it is for.</summary>
        public bool Finished => Built >= Need;

        /// <summary>How far along it is, 0 to 1000.</summary>
        public int Progress => Need <= 0 ? 1000 : (int)Math.Min(1000L, Built * 1000L / Need);
    }

    /// <summary>The length of a work's facing (see <see cref="FieldWork.Dx"/>).</summary>
    public const int FaceLength = 16;

    /// <summary>Ticks a work left half done stands before it crumbles, unless one of its side takes it up again.</summary>
    public const int LeftTicks = 30 * Tps;

    /// <summary>How far (columns) a soldier may stray from where it stood to work before its work is left.</summary>
    public const int WorkStray = 1;

    // The works standing and going up, in the order they were begun.
    private readonly List<FieldWork> _works = new();
    private int _nextWork = 1;

    /// <summary>The field works standing and going up now, oldest first (for the game to draw).</summary>
    public IReadOnlyList<FieldWork> Works => _works;

    /// <summary>Works begun, works finished, riders and beasts stopped by stakes, and shots and blows cover took the edge off, since the match began.</summary>
    public long WorksBegun { get; private set; }

    /// <inheritdoc cref="WorksBegun"/>
    public long WorksFinished { get; private set; }

    /// <inheritdoc cref="WorksBegun"/>
    public long StakeStops { get; private set; }

    /// <inheritdoc cref="WorksBegun"/>
    public long CoveredHits { get; private set; }

    private FieldWorkRules WorkRules => Rules.FieldWorks;

    /// <summary>Ticks of work a work of this kind needs.</summary>
    public int WorkTicks(FieldWorkKind kind) => kind switch
    {
        FieldWorkKind.Stakes => WorkRules.StakesTicks,
        FieldWorkKind.Trench => WorkRules.TrenchTicks,
        FieldWorkKind.Barricade => WorkRules.BarricadeTicks,
        _ => WorkRules.CampTicks,
    };

    /// <summary>
    /// True if unit i is of a kind that digs in at all: a player's foot soldier that fights (no rider, flyer, machine,
    /// ship, worker, caravan or colossus, no illusion), not in a town's guard.
    /// </summary>
    public bool CanDig(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0) return false;
        var def = Def(i);
        if (!def.CanAttack || def.Machine || def.IsBoat || def.Flies || def.Colossus != null || def.BuildingsOnly) return false;
        return def.Role is UnitRole.LineInfantry or UnitRole.HeavyInfantry or UnitRole.Ranged or UnitRole.Sapper or UnitRole.Caster;
    }

    /// <summary>True if unit i can dig in now: it digs, it is alive, not beaten or running, aboard, penned or asleep.</summary>
    public bool ReadyToDig(int i)
    {
        var u = U;
        return CanDig(i) && u.Hp[i] > 0 && !u.Subdued[i] && u.Aboard[i] == 0 && u.Penned[i] == 0 && u.Rout[i] == 0 && u.Asleep[i] == 0;
    }

    /// <summary>The work unit <paramref name="id"/> is building now (index in <see cref="Works"/>), or -1.</summary>
    public int Digging(int id)
    {
        if (id == 0) return -1;
        for (int w = 0; w < _works.Count; w++)
            if (_works[w].By == id && !_works[w].Finished) return w;
        return -1;
    }

    /// <summary>
    /// True if a work of the player's (finished or going up) has its middle within <paramref name="radius"/> columns of
    /// column (x, z): of <paramref name="kind"/>, or with null of any kind but a camp.
    /// </summary>
    public bool WorkNear(int owner, int x, int z, int radius, FieldWorkKind? kind)
    {
        Fix64 r = Fix64.FromInt(radius), fx = Fix64.FromInt(x) + Fix64.Half, fz = Fix64.FromInt(z) + Fix64.Half;
        foreach (var w in _works)
        {
            if (w.Owner != owner || (kind == null ? w.Kind == FieldWorkKind.Camp : w.Kind != kind)) continue;
            Fix64 dx = w.X - fx, dz = w.Z - fz;
            if (Fix64.Abs(dx) <= r && Fix64.Abs(dz) <= r && dx * dx + dz * dz <= r * r) return true;
        }
        return false;
    }

    /// <summary>
    /// The work that suits an enemy of this weight: stakes when riders are much of it (<see cref="ArmySystem.BracePercent"/>),
    /// a trench when it is mostly shooters (<see cref="TrenchPercent"/>), a barricade otherwise.
    /// </summary>
    public static FieldWorkKind SuitedWork(long total, long riders, long ranged)
    {
        if (total > 0 && riders * 100 >= total * ArmySystem.BracePercent) return FieldWorkKind.Stakes;
        if (total > 0 && ranged * 100 >= total * TrenchPercent) return FieldWorkKind.Trench;
        return FieldWorkKind.Barricade;
    }

    /// <summary>The share (percent) of the enemy's weight in shooters at which a trench suits best.</summary>
    public const int TrenchPercent = 40;

    /// <summary>
    /// The ready soldiers among the units dig in where they stand, each throwing up a work of the command's kind facing
    /// (FaceX, FaceZ). One standing by a work of its side's of that kind left half done takes it up again; one with a
    /// finished work of that kind of its side's right where it would put its own has nothing to do.
    /// </summary>
    internal void Apply(DigInCommand c)
    {
        var u = U;
        var kind = c.Kind;
        foreach (int i in _sim.OwnedUnits(c))
        {
            if (!ReadyToDig(i)) continue;
            int id = u.Id[i];
            if (Digging(id) >= 0) continue; // at it already
            // Facing: from where it stands to the spot given, or on along the way it faces now with no spot.
            long dx = c.FaceX - u.X[i].FloorToInt(), dz = c.FaceZ - u.Z[i].FloorToInt();
            long len = IntMath.ISqrt(dx * dx + dz * dz);
            int fx = len == 0 ? 0 : (int)(dx * FaceLength / len), fz = len == 0 ? FaceLength : (int)(dz * FaceLength / len);
            if (fx == 0 && fz == 0) fz = FaceLength;
            Fix64 ahead = kind switch { FieldWorkKind.Stakes => Fix64.FromRatio(3, 2), FieldWorkKind.Barricade => Fix64.One, _ => Fix64.Zero };
            Fix64 wx = u.X[i] + ahead * fx / FaceLength, wz = u.Z[i] + ahead * fz / FaceLength;
            int y = u.Y[i];
            // A half-done work of its side's of this kind by it: it takes that up again.
            int left = -1;
            bool done = false;
            for (int w = 0; w < _works.Count; w++)
            {
                var o = _works[w];
                if (o.Owner != u.Owner[i] || o.Kind != kind || Math.Abs(o.Y - y) > 1) continue;
                if (Fix64.Abs(o.X - wx) > Fix64.One || Fix64.Abs(o.Z - wz) > Fix64.One) continue;
                if (o.Finished) done = true;
                else if (o.By == 0 && left < 0) left = w;
            }
            if (done && left < 0) continue;
            Settle(i);
            if (left >= 0)
            {
                var o = _works[left];
                _works[left] = o with { By = id, Sx = u.X[i], Sz = u.Z[i], Left = WorkRules.LastTicks };
                continue;
            }
            int need = Math.Max(1, WorkTicks(kind));
            _works.Add(new FieldWork(_nextWork++, u.Owner[i], kind, id, wx, y, wz, fx, fz, u.X[i], u.Z[i], 0, need,
                WorkRules.Hp, WorkRules.LastTicks, _sim.Tick));
            WorksBegun++;
            Crowded(u.Owner[i]);
        }
    }

    /// <summary>Unit i stops where it stands to work, as a stop order would leave it.</summary>
    private void Settle(int i)
    {
        var u = U;
        u.ClearFormation(i);
        u.Order[i] = UnitOrder.Idle;
        u.Blocked[i] = 0;
        u.Field[i] = 0;
        u.ClearJob(i);
        u.ClearCombat(i);
    }

    /// <summary>The player's oldest works give way until it has no more than <see cref="FieldWorkRules.Most"/>.</summary>
    private void Crowded(int owner)
    {
        int n = 0;
        foreach (var w in _works)
            if (w.Owner == owner) n++;
        for (int k = 0; k < _works.Count && n > WorkRules.Most; )
        {
            if (_works[k].Owner == owner)
            {
                _works.RemoveAt(k);
                n--;
            }
            else k++;
        }
    }

    /// <summary>
    /// Where the point (x, z) lies against work w, in its own frame: how far ahead of the middle along its facing and how
    /// far across it (columns).
    /// </summary>
    private static (Fix64 Along, Fix64 Across) InFrame(in FieldWork w, Fix64 x, Fix64 z)
    {
        Fix64 rx = x - w.X, rz = z - w.Z;
        return ((rx * w.Dx + rz * w.Dz) / FaceLength, (rz * w.Dx - rx * w.Dz) / FaceLength);
    }

    // How far a work reaches across its facing and along it, each way from its middle (columns).
    private static readonly Fix64 HalfWide = Fix64.FromRatio(3, 2), HalfDeep = Fix64.FromRatio(3, 4), TrenchDeep = Fix64.One,
        BehindBarricade = Fix64.FromInt(2);

    /// <summary>True if the point (x, y, z) is on finished work w: over its ground, a level up or down.</summary>
    private bool OnWork(in FieldWork w, Fix64 x, int y, Fix64 z)
    {
        if (Math.Abs(y - w.Y) > 1) return false;
        if (w.Kind == FieldWorkKind.Camp)
        {
            Fix64 r = Fix64.FromInt(WorkRules.CampRadius), dx = x - w.X, dz = z - w.Z;
            return Fix64.Abs(dx) <= r && Fix64.Abs(dz) <= r && dx * dx + dz * dz <= r * r;
        }
        if (Fix64.Abs(x - w.X) > Fix64.FromInt(3) || Fix64.Abs(z - w.Z) > Fix64.FromInt(3)) return false;
        var (along, across) = InFrame(w, x, z);
        Fix64 deep = w.Kind == FieldWorkKind.Trench ? TrenchDeep : HalfDeep;
        return Fix64.Abs(across) <= HalfWide && Fix64.Abs(along) <= deep;
    }

    /// <summary>
    /// True if unit i of the work's side has its cover: standing in its trench, or in it or up to
    /// <see cref="BehindBarricade"/> columns behind its barricade.
    /// </summary>
    private bool CoveredBy(in FieldWork w, int i)
    {
        var u = U;
        if (!w.Finished || w.Owner != u.Owner[i] || Math.Abs(u.Y[i] - w.Y) > 1) return false;
        if (w.Kind == FieldWorkKind.Trench) return OnWork(w, u.X[i], u.Y[i], u.Z[i]);
        if (w.Kind != FieldWorkKind.Barricade) return false;
        if (Fix64.Abs(u.X[i] - w.X) > Fix64.FromInt(4) || Fix64.Abs(u.Z[i] - w.Z) > Fix64.FromInt(4)) return false;
        var (along, across) = InFrame(w, u.X[i], u.Z[i]);
        return Fix64.Abs(across) <= HalfWide && along <= HalfDeep && along >= -BehindBarricade;
    }

    /// <summary>The best cover unit i has from its side's finished works: a trench, a barricade, or null for none.</summary>
    public FieldWorkKind? CoverOf(int i)
    {
        if (_works.Count == 0 || (uint)i >= (uint)U.Count) return null;
        FieldWorkKind? best = null;
        foreach (var w in _works)
        {
            if (!CoveredBy(w, i)) continue;
            if (w.Kind == FieldWorkKind.Trench) return FieldWorkKind.Trench; // the better cover from shots
            best = FieldWorkKind.Barricade;
        }
        return best;
    }

    /// <summary>True if unit i rests in one of its side's finished camps (see <see cref="AtHome"/>).</summary>
    public bool InFieldCamp(int i)
    {
        if (_works.Count == 0 || (uint)i >= (uint)U.Count) return false;
        var u = U;
        foreach (var w in _works)
            if (w.Kind == FieldWorkKind.Camp && w.Finished && w.Owner == u.Owner[i] && OnWork(w, u.X[i], u.Y[i], u.Z[i])) return true;
        return false;
    }

    /// <summary>
    /// The damage of a hit on unit t after its cover (from <see cref="Wound"/>): in its trench, a shot or blast takes
    /// <see cref="FieldWorkRules.TrenchCover"/> percent less; behind its barricade, a shot or blast
    /// <see cref="FieldWorkRules.BarricadeCover"/> and a blow <see cref="FieldWorkRules.BarricadeGuard"/> percent less.
    /// </summary>
    private int Entrenched(UnitDef def, int t, int damage, bool splash)
    {
        if (_works.Count == 0 || damage <= 0) return damage;
        var cover = CoverOf(t);
        if (cover == null) return damage;
        bool shot = splash || def.IsRanged;
        int percent = cover == FieldWorkKind.Trench ? (shot ? WorkRules.TrenchCover : 0)
            : shot ? WorkRules.BarricadeCover : WorkRules.BarricadeGuard;
        if (percent <= 0) return damage;
        CoveredHits++;
        return Math.Max(1, damage * (100 - percent) / 100);
    }

    /// <summary>
    /// Each tick, after the grid is built: the works going up get a tick of work from their builders (none while it fights,
    /// and a builder that strays or takes another order leaves its work); finished works stop and slow the hostile units
    /// on them and are worn down by them; works crumble with time.
    /// </summary>
    private void StepWorks()
    {
        if (_works.Count == 0) return;
        var u = U;
        var rules = WorkRules;
        long tick = _sim.Tick;
        Fix64 stray = Fix64.FromInt(WorkStray);
        for (int k = 0; k < _works.Count; k++)
        {
            var w = _works[k];
            if (w.Finished || w.By == 0) continue;
            int b = u.IndexOf(w.By);
            if (b < 0 || u.Hp[b] <= 0 || u.Order[b] != UnitOrder.Idle || u.Job[b] != UnitJob.None || u.Rout[b] > 0
                || Fix64.Abs(u.X[b] - w.Sx) > stray || Fix64.Abs(u.Z[b] - w.Sz) > stray)
            {
                _works[k] = w with { By = 0, Left = Math.Min(w.Left, LeftTicks) }; // left half done
                continue;
            }
            if (u.Target[b] != 0 || u.TargetBuilding[b] != 0 || u.Asleep[b] > 0 || u.Stunned[b] > 0) continue; // fighting: it waits
            int built = w.Built + 1;
            _works[k] = w with { Built = built, By = built >= w.Need ? 0 : w.By };
            if (built >= w.Need) WorksFinished++;
        }
        // The hostile units on finished works, spread over ticks by id.
        for (int i = 0; i < u.Count; i++)
        {
            if (!Treads(i)) continue;
            var def = Def(i);
            bool rider = def.Role is UnitRole.Cavalry or UnitRole.Monster && !def.Flies && def.Boss == null;
            // Riders are looked at every tick, so a fast one cannot cross the stakes between looks; the rest every 4.
            int every = rider ? 1 : 4;
            if ((tick + u.Id[i]) % every != 0) continue;
            for (int k = 0; k < _works.Count; k++)
            {
                var w = _works[k];
                if (!w.Finished || w.Kind == FieldWorkKind.Camp || !Hostile(u.Owner[i], w.Owner) || !OnWork(w, u.X[i], u.Y[i], u.Z[i])) continue;
                int wear = (tick + u.Id[i]) % Tps < every ? 1 : 0; // a hit point a second
                if (w.Kind == FieldWorkKind.Stakes && rider)
                {
                    // Not stopped in the last second: it runs onto the stakes.
                    if (u.Hobbled[i] <= rules.StakeHobbleTicks - Tps)
                    {
                        _bled[i] += rules.StakeDamage;
                        u.Cutter[i] = 0;
                        u.ChargeLeft[i] = 0;
                        u.GoreRun[i] = Fix64.Zero;
                        Slow(i, rules.StakePace, rules.StakeHobbleTicks);
                        wear += rules.StakeWear;
                        StakeStops++;
                    }
                }
                else
                {
                    int pace = w.Kind switch
                    {
                        FieldWorkKind.Stakes => rules.StakeFootPace,
                        FieldWorkKind.Trench => rules.TrenchPace,
                        _ => rules.BarricadePace,
                    };
                    Slow(i, pace, every + 2);
                }
                if (wear > 0) _works[k] = w with { Hp = w.Hp - wear };
                break;
            }
        }
        for (int k = _works.Count - 1; k >= 0; k--)
        {
            var w = _works[k];
            if (w.Hp <= 0 || w.Left <= 1) _works.RemoveAt(k);
            else _works[k] = w with { Left = w.Left - 1 };
        }
    }

    /// <summary>Unit i moves at no more than <paramref name="pace"/> percent for at least <paramref name="ticks"/> ticks.</summary>
    private void Slow(int i, int pace, int ticks)
    {
        var u = U;
        u.HobblePace[i] = u.Hobbled[i] > 0 ? Math.Min(u.HobblePace[i], pace) : pace;
        u.Hobbled[i] = Math.Max(u.Hobbled[i], ticks);
    }

    private void HashWorks(Action<long> mix)
    {
        mix(_works.Count);
        foreach (var w in _works)
        {
            mix(w.Id); mix(w.Owner); mix((int)w.Kind); mix(w.By); mix(w.X.Raw); mix(w.Y); mix(w.Z.Raw); mix(w.Dx); mix(w.Dz);
            mix(w.Sx.Raw); mix(w.Sz.Raw); mix(w.Built); mix(w.Need); mix(w.Hp); mix(w.Left); mix(w.Begun);
        }
        mix(_nextWork);
        mix(WorksBegun);
        mix(WorksFinished);
        mix(StakeStops);
        mix(CoveredHits);
    }
}
