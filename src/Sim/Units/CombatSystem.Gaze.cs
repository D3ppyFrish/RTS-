using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>
/// The basilisk's stare (a unit with <see cref="UnitDef.Gaze"/>; see "Basilisks" in docs/rules.md): it turns soldiers to
/// stone, slowly, and a player who sees it coming can beat it.
/// <list type="bullet">
/// <item><b>The warning.</b> Every <see cref="GazeDef.EveryTicks"/>, fighting or with a foe in front of it, the basilisk
/// fixes its eyes on the foe within its <see cref="GazeDef.Range"/>, in a clear line, that it has to turn least to look at
/// (ties to the lowest id). For <see cref="GazeDef.WarnTicks"/> it rears up and its eyes kindle (drawn, and told to the
/// player whose unit it is): it stands still and does not bite, turning its head to its prey at
/// <see cref="GazeDef.Track"/> degrees a second.</item>
/// <item><b>The stare.</b> For <see cref="GazeDef.StareTicks"/> after that, stone creeps over every foe in its eyes: within
/// its range, inside its cone (<see cref="GazeDef.Cone"/>, about the way its eyes look) and in a clear line from them
/// (<see cref="CombatSystem.ClearLine"/>: hills, walls, houses and tree trunks block it). <see cref="GazeDef.StoneTicks"/>
/// of it turn a unit wholly to stone. Its eyes follow its prey only while the prey is still in them: one that gets out
/// of the cone, behind something or out of range has broken its gaze, and it stares on into nothing.</item>
/// <item><b>Blocking it.</b> A shield-bearer raises its shield against it and the stone creeps at <see cref="ShieldPercent"/>
/// (in a shield wall at <see cref="ShieldWallPercent"/>); and whoever stands behind a shield-bearer of their own side, or
/// behind a statue, out of its eyes (within <see cref="ScreenWidth"/> of the line), is screened. A hero's will slows the
/// stone to <see cref="HeroPercent"/>. Flyers, machines, ships, illusions, the incorporeal, living stone and other
/// basilisks are never stoned. A heavy blow that stuns the basilisk while it stares breaks the stare off.</item>
/// <item><b>The stone creeping.</b> A unit the stone is creeping over (<see cref="UnitStore.Stoning"/>) walks slower, down
/// to <see cref="StoningPace"/> percent as the stone nears its head, and the stone falls back once nothing stares at it,
/// a third as fast as it came.</item>
/// <item><b>A statue</b> (<see cref="UnitStore.Petrified"/>) neither moves nor fights nor bleeds; nobody picks it to fight
/// on their own; blades and arrows deal it <see cref="StatueBlades"/> percent and crushing blows
/// <see cref="StatueCrush"/>. Its friends free it: each of its side standing by it (within <see cref="ChipReach"/>) with
/// nothing else to do chips the stone off it, a worker or a healer twice as fast, and <see cref="GazeDef.FreeTicks"/> of
/// one friend's chipping set it free, with the hit points it had. Killing the basilisk breaks its stone at once: every
/// statue it made comes back to life. A statue nobody frees crumbles after <see cref="GazeDef.HoldTicks"/>, and it dies.</item>
/// <item><b>Seeing it coming</b> (as in <c>CombatSystem.Dodge.cs</c>): a soldier fighting on its own (in an army, or a
/// computer player's) that is in the basilisk's eyes as it starts its warning, sees it and is free to, dives out to the
/// basilisk's side, the side it already stands on, far enough out of its eyes, and fights on from there. Armies and
/// computer players' soldiers with nothing to do go to their own statues nearby (<see cref="FreeCall"/>) and chip them
/// free, <see cref="FreersMost"/> to a statue.</item>
/// </list>
/// The numbers are first guesses for playtesting.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>How far the stone creeps over a unit before it is stone all over (<see cref="UnitStore.Stoning"/>).</summary>
    public const int StoneFull = 10000;
    /// <summary>Pace, in percent of its own, of a unit the stone has crept over all but wholly.</summary>
    public const int StoningPace = 40;
    /// <summary>Percent of the stare's creep on a shield-bearer, its shield raised against the eyes.</summary>
    public const int ShieldPercent = 50;
    /// <summary>Percent of the stare's creep on a shield-bearer in a shield wall.</summary>
    public const int ShieldWallPercent = 25;
    /// <summary>Percent of the stare's creep on a hero.</summary>
    public const int HeroPercent = 50;
    /// <summary>Columns either side of the line from the basilisk's eyes within which a shield-bearer or a statue screens whoever stands behind it.</summary>
    public static readonly Fix64 ScreenWidth = Fix64.FromRatio(3, 5);
    /// <summary>Percent of a slashing or piercing blow's damage a statue takes.</summary>
    public const int StatueBlades = 20;
    /// <summary>Percent of a crushing blow's damage a statue takes.</summary>
    public const int StatueCrush = 150;
    /// <summary>Columns from a statue within which a friend with nothing to do chips at it.</summary>
    public static readonly Fix64 ChipReach = Fix64.FromRatio(17, 10);
    /// <summary>Columns from a statue within which an army's or a computer player's idle soldiers go to free it.</summary>
    public const int FreeCall = 14;
    /// <summary>Most friends sent to free one statue.</summary>
    public const int FreersMost = 2;
    /// <summary>Ticks a change is kept in <see cref="StoneShifts"/> for the game to draw.</summary>
    public const int ShiftTicks = 3 * Tps;
    // The basilisk's eyes are 4096 long; turning goes a degree at a time (cos and sin of a degree, out of 4096).
    private const int GlareLength = 4096, Cos1 = 4095, Sin1 = 71;

    /// <summary>Stares a basilisk started since the match began.</summary>
    public long Stares { get; private set; }
    /// <summary>Stares broken off by a blow that stunned the basilisk, since the match began.</summary>
    public long StaresBroken { get; private set; }
    /// <summary>Units turned wholly to stone since the match began.</summary>
    public long Petrifications { get; private set; }
    /// <summary>Statues chipped free by their friends since the match began.</summary>
    public long StatuesFreed { get; private set; }
    /// <summary>Statues come back to life because their basilisk died, since the match began.</summary>
    public long StoneBroken { get; private set; }
    /// <summary>Statues crumbled (left too long, or broken by blows) since the match began.</summary>
    public long StatuesCrumbled { get; private set; }
    /// <summary>Times a soldier dived out of a basilisk's eyes as it started its warning, since the match began.</summary>
    public long GazesDodged { get; private set; }
    /// <summary>Times a stare's creep was stopped by a shield-bearer or statue in front, since the match began (counted a tick a unit).</summary>
    public long GazeScreened { get; private set; }

    /// <summary>What a <see cref="StoneShift"/> was.</summary>
    public enum ShiftKind : byte
    {
        /// <summary>The unit turned wholly to stone.</summary>
        Petrified,
        /// <summary>A statue was chipped free, or came back to life as its basilisk died: the stone bursts off it.</summary>
        Freed,
        /// <summary>A statue crumbled (it is dead).</summary>
        Crumbled,
        /// <summary>A basilisk started a stare's warning (the unit is the basilisk).</summary>
        Warned,
        /// <summary>A soldier dived out of a basilisk's eyes.</summary>
        Dodged,
    }

    /// <summary>A unit (by id) that turned to stone, was freed or crumbled, at that tick and place (looks only, not part of the state).</summary>
    public readonly record struct StoneShift(int Id, long Tick, ShiftKind Kind, Fix64 X, int Y, Fix64 Z);

    private readonly List<StoneShift> _shifts = new();
    private readonly List<int> _eyes = new();
    private readonly List<int> _screens = new();

    /// <summary>The stone changes of the last <see cref="ShiftTicks"/> ticks, oldest first, for drawing.</summary>
    public IReadOnlyList<StoneShift> StoneShifts => _shifts;

    /// <summary>True if unit i is a statue now, petrified by a basilisk's stare.</summary>
    public bool IsPetrified(int i) => (uint)i < (uint)U.Count && U.Petrified[i] > 0;

    /// <summary>How far the stone has crept over unit i, 0 to 1 in thousandths (1000: a statue).</summary>
    public int StoneOf(int i) => (uint)i < (uint)U.Count ? U.Petrified[i] > 0 ? 1000 : U.Stoning[i] / (StoneFull / 1000) : 0;

    /// <summary>True if basilisk i is warning now (rearing up, its eyes kindling, before the stare).</summary>
    public bool GazeWarning(int i) => (uint)i < (uint)U.Count && Def(i).Gaze is { } g && U.GazeLeft[i] > g.StareTicks;

    /// <summary>True if basilisk i is staring now.</summary>
    public bool Staring(int i) => (uint)i < (uint)U.Count && Def(i).Gaze is { } g && U.GazeLeft[i] > 0 && U.GazeLeft[i] <= g.StareTicks;

    /// <summary>A statue's share of being freed, 0 to 1000 (looks only).</summary>
    public int FreedShare(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Petrified[i] == 0) return 0;
        int by = u.IndexOf(u.PetrifiedBy[i]);
        var gaze = by >= 0 ? Def(by).Gaze : null;
        int need = gaze?.FreeTicks ?? 6 * Tps;
        return Math.Min(1000, u.FreeWork[i] * 1000 / Math.Max(1, need));
    }

    /// <summary>True if unit t can be turned to stone at all.</summary>
    public bool Stoneable(int t)
    {
        var u = U;
        if ((uint)t >= (uint)u.Count || u.Hp[t] <= 0 || u.Aboard[t] != 0 || u.Illusion[t] > 0) return false;
        var def = Def(t);
        return !def.Machine && !def.IsBoat && !def.Flies && def.Incorporeal == 0 && def.Stone == null && def.Gaze == null;
    }

    private void Shift(int i, ShiftKind kind)
    {
        var u = U;
        _shifts.Add(new StoneShift(u.Id[i], _sim.Tick, kind, u.X[i], u.Y[i], u.Z[i]));
    }

    /// <summary>
    /// Each tick: the basilisks' stares (see the top of this file), the stone creeping over and falling back off units,
    /// and the statues held, chipped free, brought back or crumbling.
    /// </summary>
    private void StepGaze()
    {
        var u = U;
        long tick = _sim.Tick;
        int old = 0;
        while (old < _shifts.Count && tick - _shifts[old].Tick > ShiftTicks) old++;
        if (old > 0) _shifts.RemoveRange(0, old);
        if (!_sim.Content.AnyGaze) return;
        for (int i = 0; i < u.Count; i++)
            if (Def(i).Gaze is { } gaze && u.Hp[i] > 0) StepGazer(i, gaze, tick);
        bool call = tick % 10 == 3;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Petrified[i] > 0)
            {
                StepStatue(i, call);
                continue;
            }
            // The stone falls back off a unit nothing stares at, a third as fast as it came.
            if (u.Stoning[i] > 0 && u.StonedAt[i] < tick)
            {
                int by = u.IndexOf(u.PetrifiedBy[i]);
                bool eye = by >= 0 && Def(by).Gaze == null;
                if (eye && tick - u.StonedAt[i] <= EyeLinger) continue; // a basilisk's eye's stone lingers between blows
                int back = by >= 0 && Def(by).Gaze is { } g ? StoneFull / Math.Max(1, 3 * g.StoneTicks) : eye ? StoneFull / EyeFade : StoneFull / (3 * 5 * Tps / 2);
                u.Stoning[i] = Math.Max(0, u.Stoning[i] - Math.Max(1, back));
                if (u.Stoning[i] == 0) u.PetrifiedBy[i] = 0;
            }
        }
    }

    /// <summary>Basilisk i, each tick: turns its head, starts a stare when it is ready, and stares.</summary>
    private void StepGazer(int i, GazeDef gaze, long tick)
    {
        var u = U;
        if (u.GlareX[i] == 0 && u.GlareZ[i] == 0) u.GlareZ[i] = GlareLength;
        bool able = !u.Subdued[i] && u.Rout[i] == 0 && u.Asleep[i] == 0 && u.Frozen[i] == 0 && u.Engulfed[i] == 0 && u.Petrified[i] == 0;
        if (u.GazeLeft[i] > 0)
        {
            // A blow that stunned it (longer than the stare's own hold) breaks the stare off.
            if (!able || u.Stunned[i] > 2)
            {
                EndStare(i, gaze, broken: true);
                return;
            }
            int prey = u.IndexOf(u.GazeAt[i]);
            bool staring = u.GazeLeft[i] <= gaze.StareTicks;
            // Its eyes follow its prey (as fast as Track lets them, 0 for not at all) while it is still in them; one that
            // got out has broken its gaze.
            if (gaze.Track > 0 && prey >= 0 && u.Petrified[prey] == 0 && InEyes(i, gaze, prey))
                TurnGlare(i, u.X[prey] - u.X[i], u.Z[prey] - u.Z[i], gaze.Track, tick);
            if (staring) Stare(i, gaze, tick);
            // It stands still and does not bite while it stares.
            u.Stunned[i] = Math.Max(u.Stunned[i], 2);
            u.Cooldown[i] = Math.Max(u.Cooldown[i], 2);
            if (--u.GazeLeft[i] == 0) EndStare(i, gaze, broken: false);
            return;
        }
        if (u.GazeWait[i] > 0) u.GazeWait[i]--;
        if (!able) return;
        // Not staring: its head turns to what it fights, else the way it walks.
        int t = u.IndexOf(u.Target[i]);
        if (t >= 0) TurnGlare(i, u.X[t] - u.X[i], u.Z[t] - u.Z[i], gaze.Turn, tick);
        else if (u.Order[i] != UnitOrder.Idle)
            TurnGlare(i, Fix64.FromInt(u.OrderX[i]) + Fix64.Half - u.X[i], Fix64.FromInt(u.OrderZ[i]) + Fix64.Half - u.Z[i], gaze.Turn, tick);
        if (u.GazeWait[i] > 0 || (tick + u.Id[i]) % 4 != 0) return;
        int victim = GazeVictim(i, gaze);
        if (victim < 0) return;
        u.GazeAt[i] = u.Id[victim];
        u.GazeLeft[i] = gaze.WarnTicks + gaze.StareTicks;
        Stares++;
        Shift(i, ShiftKind.Warned);
        _sim.Events.Stone(u.Owner[victim], GameEventKind.BasiliskStare, u.X[victim].FloorToInt(), u.Y[victim], u.Z[victim].FloorToInt(), u.Id[victim], u.Def[i]);
        DodgeGaze(i, gaze);
    }

    private void EndStare(int i, GazeDef gaze, bool broken)
    {
        var u = U;
        u.GazeAt[i] = 0;
        u.GazeLeft[i] = 0;
        u.GazeWait[i] = broken ? gaze.EveryTicks / 2 : gaze.EveryTicks;
        if (broken) StaresBroken++;
    }

    /// <summary>
    /// The foe basilisk i stares at next: within its range and a clear line, that can be stoned and is not stone already,
    /// that its eyes have to turn least to (ties to the lowest id); its target first if it is in front of it. Or -1.
    /// </summary>
    private int GazeVictim(int i, GazeDef gaze)
    {
        var u = U;
        Near(u.X[i], u.Y[i], u.Z[i], Fix64.FromInt(gaze.Range), gaze.Range, u.Owner[i], allies: false, _eyes);
        int best = -1;
        long bestDot = long.MinValue;
        foreach (int j in _eyes)
        {
            if (!Hostile(u.Owner[i], u.Owner[j]) || u.Petrified[j] > 0 || !Stoneable(j) || u.Subdued[j] || u.Guise[j] != 0 || Def(j).IsGame) continue;
            if (_sim.Monsters.Spares(i, j)) continue;
            long dot = GlareDot(i, j, out _);
            if (dot < 0) continue; // behind it: it turns to what it fights first
            if (!ClearLine(u.X[i], u.Y[i], u.Z[i], u.X[j], u.Y[j], u.Z[j])) continue;
            if (u.Id[j] == u.Target[i]) dot += GlareLength; // what it fights, if it is in front of it
            if (dot > bestDot || (dot == bestDot && u.Id[j] < u.Id[best]))
            {
                best = j;
                bestDot = dot;
            }
        }
        return best;
    }

    /// <summary>
    /// How straight ahead of basilisk i unit j is: the way to j against the way its eyes look, out of 4096 (4096 dead
    /// ahead, 0 square to the side, below 0 behind it). <paramref name="d2"/> is the squared distance.
    /// </summary>
    private long GlareDot(int i, int j, out Fix64 d2)
    {
        var u = U;
        Fix64 dx = u.X[j] - u.X[i], dz = u.Z[j] - u.Z[i];
        d2 = dx * dx + dz * dz;
        Fix64 d = Fix64.Sqrt(d2);
        if (d < Fix64.FromRatio(1, 8)) return GlareLength;
        return ((dx * u.GlareX[i] + dz * u.GlareZ[i]) / d).FloorToInt();
    }

    /// <summary>True if unit j is in basilisk i's eyes: within its range and cone, and in a clear line.</summary>
    private bool InEyes(int i, GazeDef gaze, int j)
    {
        var u = U;
        long dot = GlareDot(i, j, out var d2);
        Fix64 r = Fix64.FromInt(gaze.Range);
        if (d2 > r * r || Math.Abs(u.Y[j] - u.Y[i]) > gaze.Range) return false;
        if (dot * 100 < (long)gaze.Cone * GlareLength) return false;
        return ClearLine(u.X[i], u.Y[i], u.Z[i], u.X[j], u.Y[j], u.Z[j]);
    }

    /// <summary>
    /// Basilisk i's stare this tick: the stone creeps over every foe in its eyes not screened by a shield-bearer of its
    /// own side or a statue in front of it, and one stoned all over is a statue.
    /// </summary>
    private void Stare(int i, GazeDef gaze, long tick)
    {
        var u = U;
        Near(u.X[i], u.Y[i], u.Z[i], Fix64.FromInt(gaze.Range), gaze.Range, u.Owner[i], allies: true, _screens);
        Near(u.X[i], u.Y[i], u.Z[i], Fix64.FromInt(gaze.Range), gaze.Range, u.Owner[i], allies: false, _eyes);
        foreach (int j in _eyes)
        {
            if (!Hostile(u.Owner[i], u.Owner[j]) || u.Petrified[j] > 0 || !Stoneable(j) || u.Subdued[j] || u.Guise[j] != 0 || Def(j).IsGame) continue;
            if (_sim.Monsters.Spares(i, j)) continue;
            if (!InEyes(i, gaze, j)) continue;
            if (Screened(i, j))
            {
                GazeScreened++;
                continue;
            }
            var def = Def(j);
            int pct = 100;
            if (def.Shield > 0) pct = u.ShieldWall[j] ? ShieldWallPercent : ShieldPercent;
            if (def.Hero) pct = pct * HeroPercent / 100;
            int creep = Math.Max(1, StoneFull * pct / (100 * Math.Max(1, gaze.StoneTicks)));
            u.Stoning[j] = Math.Min(StoneFull, u.Stoning[j] + creep);
            u.StonedAt[j] = tick;
            u.PetrifiedBy[j] = u.Id[i];
            if (u.Stoning[j] >= StoneFull) Petrify(j, i, gaze.HoldTicks);
        }
    }

    /// <summary>
    /// True if unit j, in basilisk i's eyes, is screened from them: a shield-bearer of j's side or a statue stands between
    /// them, within <see cref="ScreenWidth"/> of the line and nearer the basilisk.
    /// </summary>
    private bool Screened(int i, int j)
    {
        var u = U;
        Fix64 lx = u.X[j] - u.X[i], lz = u.Z[j] - u.Z[i];
        Fix64 len2 = lx * lx + lz * lz;
        if (len2 < Fix64.One) return false;
        foreach (var list in new[] { _eyes, _screens })
            foreach (int k in list)
            {
                if (k == j || u.Hp[k] <= 0) continue;
                bool statue = u.Petrified[k] > 0;
                if (!statue && (u.Owner[k] != u.Owner[j] || Def(k).Shield == 0 || u.Rout[k] > 0)) continue;
                Fix64 kx = u.X[k] - u.X[i], kz = u.Z[k] - u.Z[i];
                Fix64 along = kx * lx + kz * lz; // the line's length squared times how far along it k stands
                if (along <= Fix64.Zero || along >= len2) continue;
                Fix64 cross = kx * lz - kz * lx; // the line's length times how far off it k stands
                if (cross * cross > ScreenWidth * ScreenWidth * len2) continue;
                if (Math.Abs(u.Y[k] - u.Y[j]) > 2) continue;
                return true;
            }
        return false;
    }

    /// <summary>
    /// Unit i's blow landed on t: if i bears a basilisk's eye (<see cref="Content.RelicPowerKind.Petrify"/>), the stone
    /// creeps the power's percent of the way over t (half that on a hero), and t is a statue once it is stone all over.
    /// Bosses and colossi shrug it off. A statue of the eye's stands for the power's time and then breaks free by itself
    /// (it never crumbles), sooner if its friends chip it free or the bearer dies; the stone falls back off one it no
    /// longer strikes, as off one a stare has left.
    /// </summary>
    private void StoneBlow(int i, int t)
    {
        var u = U;
        if (!u.BearsAnyRelic(i) || _sim.RelicPower(i, Content.RelicPowerKind.Petrify) is not { } p) return;
        if (u.Hp[t] <= 0 || u.Petrified[t] > 0 || !Stoneable(t) || IsBoss(t) || Def(t).Colossus != null || u.Subdued[t] || u.Guise[t] != 0 || Def(t).IsGame) return;
        if (!Hostile(u.Owner[i], u.Owner[t])) return;
        int creep = StoneFull / 100 * p.Percent * (Def(t).Hero ? HeroPercent : 100) / 100;
        u.Stoning[t] = Math.Min(StoneFull, u.Stoning[t] + Math.Max(1, creep));
        u.StonedAt[t] = _sim.Tick;
        u.PetrifiedBy[t] = u.Id[i];
        EyeBlows++;
        if (u.Stoning[t] >= StoneFull)
        {
            EyeStatues++;
            Petrify(t, i, Math.Max(1, p.Ticks));
        }
    }

    /// <summary>Ticks after a basilisk's eye's last blow before its stone starts to fall back off whom it struck.</summary>
    public const int EyeLinger = 3 * Tps;
    /// <summary>Ticks the stone of a basilisk's eye takes to fall back off wholly once it does.</summary>
    public const int EyeFade = 10 * Tps;

    /// <summary>Blows of a basilisk's eye that landed and crept stone over whom they struck, since the match began.</summary>
    public long EyeBlows { get; private set; }
    /// <summary>Units a basilisk's eye turned wholly to stone, since the match began.</summary>
    public long EyeStatues { get; private set; }
    /// <summary>Statues of a basilisk's eye that broke free by themselves once its time was up, since the match began.</summary>
    public long EyeStatuesWoke { get; private set; }

    /// <summary>Unit j is a statue now, by basilisk i's stare or the blow of i's basilisk's eye, for <paramref name="hold"/> ticks.</summary>
    private void Petrify(int j, int i, int hold)
    {
        var u = U;
        u.ClearCombat(j);
        u.Order[j] = UnitOrder.Idle;
        u.Petrified[j] = hold;
        u.PetrifiedBy[j] = u.Id[i];
        u.Stoning[j] = StoneFull;
        u.FreeWork[j] = 0;
        u.Bleeding[j] = 0; // stone does not bleed
        Hold(j);
        Petrifications++;
        Shift(j, ShiftKind.Petrified);
        _sim.Events.Stone(u.Owner[j], GameEventKind.TurnedToStone, u.X[j].FloorToInt(), u.Y[j], u.Z[j].FloorToInt(), u.Id[j], u.Def[j]);
        // Whatever stared at it looks for someone else.
        for (int k = 0; k < u.Count; k++)
            if (u.Target[k] == u.Id[j]) u.ClearCombat(k);
    }

    // A statue neither moves nor fights: held rooted and asleep (so it does no work either) for another tick.
    private void Hold(int j)
    {
        var u = U;
        u.Stunned[j] = Math.Max(u.Stunned[j], 2);
        u.Cooldown[j] = Math.Max(u.Cooldown[j], 2);
        u.Asleep[j] = Math.Max(u.Asleep[j], 2);
    }

    /// <summary>Statue j is flesh again, with the hit points it had.</summary>
    private void Unpetrify(int j)
    {
        var u = U;
        u.Petrified[j] = 0;
        u.PetrifiedBy[j] = 0;
        u.Stoning[j] = 0;
        u.FreeWork[j] = 0;
        u.Asleep[j] = 0;
        u.Stunned[j] = Math.Min(u.Stunned[j], 1);
        u.Cooldown[j] = Math.Min(u.Cooldown[j], 1);
        Shift(j, ShiftKind.Freed);
    }

    /// <summary>
    /// Statue j, each tick: back to life if its basilisk is dead; chipped at by its friends standing by it, and free once
    /// they have done enough; else a tick nearer crumbling. Every <paramref name="call"/>, an army's or a computer player's
    /// soldiers with nothing to do nearby are sent to free it.
    /// </summary>
    private void StepStatue(int j, bool call)
    {
        var u = U;
        if (u.Hp[j] <= 0) return;
        int by = u.IndexOf(u.PetrifiedBy[j]);
        if (by < 0 || u.Hp[by] <= 0)
        {
            Unpetrify(j); // the basilisk is dead: its stone breaks
            StoneBroken++;
            return;
        }
        var gaze = Def(by).Gaze;
        Hold(j);
        Near(u.X[j], u.Y[j], u.Z[j], ChipReach, 2, u.Owner[j], allies: true, _eyes);
        int work = 0;
        foreach (int k in _eyes)
        {
            if (k == j || u.Owner[k] != u.Owner[j] || !Chipping(k)) continue;
            var def = Def(k);
            work += def.Role == UnitRole.Worker || def.Heal > 0 ? 2 : 1;
        }
        if (work > 0)
        {
            u.FreeWork[j] += work;
            if (u.FreeWork[j] >= (gaze?.FreeTicks ?? 6 * Tps))
            {
                Unpetrify(j);
                StatuesFreed++;
                return;
            }
        }
        if (call) CallFreers(j);
        if (u.Petrified[j] > 1) u.Petrified[j]--;
        else if (u.Petrified[j] == 1 && gaze == null)
        {
            Unpetrify(j); // a basilisk's eye's statue: its time is up and it breaks free
            EyeStatuesWoke++;
        }
        else if (u.Petrified[j] == 1)
        {
            u.Petrified[j] = 1;
            if (u.Hp[j] > 0) Crush(j, u.Hp[j]); // left too long: it crumbles
        }
    }

    /// <summary>True if unit k, standing by a statue of its side, is chipping at it: it is not stone, not fighting, not sent anywhere.</summary>
    private bool Chipping(int k)
    {
        var u = U;
        return u.Hp[k] > 0 && u.Petrified[k] == 0 && u.Order[k] == UnitOrder.Idle && u.Target[k] == 0 && u.TargetBuilding[k] == 0
            && u.Rout[k] == 0 && !u.Subdued[k] && u.Asleep[k] == 0 && u.Aboard[k] == 0 && !Def(k).Machine && !Def(k).IsBoat;
    }

    /// <summary>
    /// Sends up to <see cref="FreersMost"/> of statue j's side (in an army, or a computer player's) with nothing to do,
    /// within <see cref="FreeCall"/> of it, to stand by it and chip it free: the nearest first, ties to the lowest id.
    /// </summary>
    private void CallFreers(int j)
    {
        var u = U;
        int owner = u.Owner[j];
        if (owner >= Simulation.WildPlayer) return;
        bool computer = _sim.Leaders.IsComputer(owner);
        Near(u.X[j], u.Y[j], u.Z[j], Fix64.FromInt(FreeCall), 4, owner, allies: true, _screens);
        int coming = 0;
        Fix64 near2 = ChipReach * ChipReach;
        foreach (int k in _screens)
        {
            if (k == j || u.Owner[k] != owner) continue;
            Fix64 dx = u.X[k] - u.X[j], dz = u.Z[k] - u.Z[j];
            if (dx * dx + dz * dz <= near2 && Chipping(k)) coming++;
            else if (u.Order[k] == UnitOrder.Move && Math.Abs(u.OrderX[k] - u.X[j].FloorToInt()) <= 1 && Math.Abs(u.OrderZ[k] - u.Z[j].FloorToInt()) <= 1) coming++;
        }
        while (coming < FreersMost)
        {
            int best = -1;
            Fix64 bestD = Fix64.MaxValue;
            foreach (int k in _screens)
            {
                if (k == j || u.Owner[k] != owner || !Chipping(k) || !Sensible(k)) continue;
                if (!computer && _sim.Armies.Of(u.Id[k]) == null) continue;
                if (u.Stance[k] == UnitStance.Hold || Def(k).Speed <= Fix64.Zero || Def(k).Role == UnitRole.Worker && !computer) continue;
                Fix64 dx = u.X[k] - u.X[j], dz = u.Z[k] - u.Z[j];
                Fix64 d = dx * dx + dz * dz;
                if (d <= near2) continue;
                if (d < bestD || (d == bestD && u.Id[k] < u.Id[best]))
                {
                    best = k;
                    bestD = d;
                }
            }
            if (best < 0) return;
            int side = coming == 0 ? 1 : -1;
            var (sx, sz, sy) = _sim.StandingGoal(u.X[j].FloorToInt() + side, u.Z[j].FloorToInt(), u.Y[j]);
            _sim.SendUnit(best, sx, sz, sy);
            u.ArriveRadius[best] = Fix64.FromRatio(1, 2);
            coming++;
        }
    }

    /// <summary>
    /// Basilisk i starts its warning: each soldier fighting on its own in its eyes that sees it and is free to dives out
    /// to its side (see the top of this file).
    /// </summary>
    private void DodgeGaze(int i, GazeDef gaze)
    {
        var u = U;
        Near(u.X[i], u.Y[i], u.Z[i], Fix64.FromInt(gaze.Range), gaze.Range, u.Owner[i], allies: false, _diving);
        Fix64 gx = Fix64.FromRatio(u.GlareX[i], GlareLength), gz = Fix64.FromRatio(u.GlareZ[i], GlareLength);
        foreach (int j in _diving)
        {
            if (!Hostile(u.Owner[i], u.Owner[j]) || !Stoneable(j) || u.Petrified[j] > 0 || !InEyes(i, gaze, j)) continue;
            if (!Ready(j) || !_sim.Vision.SeesUnit(u.Owner[j], i)) continue;
            Fix64 dx = u.X[j] - u.X[i], dz = u.Z[j] - u.Z[i];
            Fix64 along = dx * gx + dz * gz;
            // The side it already stands on (by its id if dead ahead), and far enough out to the side to be out of the eyes.
            Fix64 cross = dx * gz - dz * gx;
            int side = cross > Fix64.Zero ? 1 : cross < Fix64.Zero ? -1 : ((u.Id[j] & 1) == 0 ? 1 : -1);
            Fix64 px = gz * side, pz = -gx * side;
            Fix64 outBy = Fix64.Max(Fix64.FromRatio(5, 2), along), back = along * Fix64.FromRatio(3, 10);
            Fix64 ox = px * outBy + gx * back, oz = pz * outBy + gz * back;
            Fix64 len = Fix64.Sqrt(ox * ox + oz * oz);
            if (len < Fix64.One) continue;
            if (!Dive(j, u.X[i], u.Z[i], ox / len, oz / len, len)) continue;
            u.Kite[j] = gaze.WarnTicks + gaze.StareTicks;
            GazesDodged++;
            Shift(j, ShiftKind.Dodged);
        }
    }

    /// <summary>
    /// Turns basilisk i's eyes toward (dx, dz) by this tick's share of <paramref name="degrees"/> a second, a degree at a
    /// time; snaps to it once less than a degree is left.
    /// </summary>
    private void TurnGlare(int i, Fix64 dx, Fix64 dz, int degrees, long tick)
    {
        var u = U;
        Fix64 d = Fix64.Sqrt(dx * dx + dz * dz);
        if (d < Fix64.FromRatio(1, 8) || degrees <= 0) return;
        long tx = (dx * GlareLength / d).FloorToInt(), tz = (dz * GlareLength / d).FloorToInt();
        int steps = (int)(degrees * (tick + 1) / Tps - degrees * tick / Tps);
        long fx = u.GlareX[i], fz = u.GlareZ[i];
        for (int n = 0; n < steps; n++)
        {
            // Within a degree: look straight at it.
            if (fx * tx + fz * tz >= (long)Cos1 * GlareLength)
            {
                fx = tx;
                fz = tz;
                break;
            }
            long cross = fx * tz - fz * tx;
            long s = cross >= 0 ? Sin1 : -Sin1;
            long nx = (fx * Cos1 - fz * s) / GlareLength, nz = (fx * s + fz * Cos1) / GlareLength;
            fx = nx;
            fz = nz;
        }
        long len = IntMath.ISqrt(fx * fx + fz * fz);
        if (len > 0)
        {
            fx = fx * GlareLength / len;
            fz = fz * GlareLength / len;
        }
        u.GlareX[i] = (int)fx;
        u.GlareZ[i] = (int)fz;
    }

    /// <summary>Called as unit j dies (a statue): it crumbles.</summary>
    private void Crumble(int j)
    {
        StatuesCrumbled++;
        Shift(j, ShiftKind.Crumbled);
        _sim.Events.Stone(U.Owner[j], GameEventKind.StatueCrumbled, U.X[j].FloorToInt(), U.Y[j], U.Z[j].FloorToInt(), U.Id[j], U.Def[j]);
    }

    private void HashGaze(Action<long> mix)
    {
        mix(Stares); mix(StaresBroken); mix(Petrifications); mix(StatuesFreed); mix(StoneBroken); mix(StatuesCrumbled); mix(GazesDodged); mix(GazeScreened); mix(EyeBlows); mix(EyeStatues); mix(EyeStatuesWoke);
    }
}
