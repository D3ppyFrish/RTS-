using System;
using System.Collections.Generic;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>What happened to one in a flyer's talons (see <c>CombatSystem.Talons.cs</c>), for the game to draw.</summary>
public enum TalonMoment : byte
{
    /// <summary>The flyer struck a soldier alone and snatched it up off its feet.</summary>
    Grab,
    /// <summary>Shot (or struck down, stunned, killed) while carrying, the flyer lost its grip: its prey falls from where it is.</summary>
    Shot,
    /// <summary>The flyer let its prey go, high up, on purpose.</summary>
    Drop,
    /// <summary>One let go hit the ground: <see cref="TalonMomentInfo.Levels"/> it fell, <see cref="TalonMomentInfo.Hurt"/> it lost.</summary>
    Landed,
    /// <summary>One let go fell into water, unhurt.</summary>
    Splash,
}

/// <summary>A moment of the talons: when, what, the flyer and its prey (ids), where the prey was, how far it fell and was hurt.</summary>
public readonly record struct TalonMomentInfo(long Tick, TalonMoment Kind, int Flyer, int Prey, Fix64 X, int Y, Fix64 Z, int Levels, int Hurt);

/// <summary>
/// Talons (a flyer with <see cref="FlightDef.Lift"/>: the harpies; see "Harpies" in docs/rules.md). A wild flyer diving on a
/// soldier on foot that has nobody of its side within <see cref="StragglerRadius"/> (a straggler: it weighs those first,
/// see <see cref="PreyWeight"/>) and is light enough (<see cref="LiftDef.Most"/> hit points at most; no rider, engine, hero,
/// boss, flyer or ship) snatches it up off its feet as its blow lands (<see cref="UnitStore.Clutch"/>,
/// <see cref="UnitStore.Clutched"/>). Carrying it, the flyer fights nobody, climbs <see cref="LiftDef.Rise"/> levels over its
/// flying height and makes for its eyrie (or away from the soldier's side) at <see cref="LiftDef.Pace"/> percent of its pace,
/// the soldier dangling under it, kicking, doing nothing and out of everyone's reach.
/// <list type="bullet">
/// <item><b>The drop</b>: after <see cref="LiftDef.CarryTicks"/>, or once it gets where it was going, it lets go. The soldier
/// falls (<see cref="UnitStore.Plunge"/>), faster and faster, up to <see cref="PlungeMost"/> levels a tick, and when it lands
/// it loses <see cref="LiftDef.Fall"/> hit points for each level it fell beyond <see cref="SafeFall"/>, by the flyer's hand;
/// into water it lands unhurt. The flyer then dives on it again, alone and hurt where it landed.</item>
/// <item><b>Shooting it down</b>: hurt by <see cref="LiftDef.LetGo"/> hit points while it carries one (or killed, stunned,
/// put to sleep, frozen, brought down), it loses its grip and the soldier falls from wherever it is: low, just after the grab,
/// that is no fall at all. So archers near shoot the one carrying their side's soldier first (<see cref="CarrierWeight"/>),
/// and blades near one still low go at it (<see cref="CarrierMeleeWeight"/>).</item>
/// <item><b>Bunching up</b>: a soldier with company is never snatched, only raked. Armies with judgment close ranks and turn
/// their shots on the flyers (<c>ArmySystem.Talons.cs</c>), and computer players do the same (<c>AiPlayer.Harpies.cs</c>).</item>
/// </list>
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Levels a unit falls without harm: it steps down three blocks walking.</summary>
    public const int SafeFall = 3;
    /// <summary>Most levels one let go falls in a tick, falling fastest.</summary>
    public const int PlungeMost = 3;
    /// <summary>Levels under its flyer one carried hangs (its feet), where the flyer is high enough.</summary>
    public const int DangleLevels = 2;
    /// <summary>Battle sense's weight (percent) of a flyer carrying one of a shooter's side off: shoot it down first.</summary>
    public const int CarrierWeight = 15;
    /// <summary>The same for one fighting hand to hand: worth going at while it is still low enough to strike.</summary>
    public const int CarrierMeleeWeight = 40;
    /// <summary>Ticks a talon moment is kept in <see cref="TalonMoments"/> for the game to draw.</summary>
    public const int TalonMomentTicks = 3 * Tps;

    /// <summary>Soldiers snatched up into the air since the match began.</summary>
    public int SoldiersSnatched { get; private set; }
    /// <summary>Soldiers let go because the flyer carrying them was hurt (shot), killed or stopped, since the match began.</summary>
    public int SnatchesShotDown { get; private set; }
    /// <summary>Soldiers dropped from a height on purpose since the match began.</summary>
    public int SoldiersDropped { get; private set; }
    /// <summary>Soldiers killed by their fall since the match began.</summary>
    public int KilledByFalls { get; private set; }

    // The ids of the units in a flyer's talons or falling from them now, ascending.
    private readonly List<int> _taloned = new();
    // Falls that landed in the movement after the last combat step: who, by whom (the flyer's id) and the harm.
    private readonly List<(int Id, int By, int Damage)> _falls = new();
    private readonly List<TalonMomentInfo> _talonMoments = new();
    private readonly List<int> _alongside = new();

    /// <summary>The talon moments of the last <see cref="TalonMomentTicks"/> ticks, oldest first, for drawing.</summary>
    public IReadOnlyList<TalonMomentInfo> TalonMoments => _talonMoments;

    /// <summary>The ids of the units in a flyer's talons, or falling from them, now (ascending).</summary>
    public IReadOnlyList<int> Taloned => _taloned;

    /// <summary>True if unit i is up in a flyer's talons or falling from them: it does nothing, and nobody can reach it.</summary>
    public bool InTalons(int i) => (uint)i < (uint)U.Count && (U.Clutched[i] != 0 || U.Plunge[i] > 0);

    /// <summary>The index of the flyer carrying unit i off, or -1.</summary>
    public int CarrierOf(int i) => (uint)i < (uint)U.Count && U.Clutched[i] != 0 ? U.IndexOf(U.Clutched[i]) : -1;

    /// <summary>The index of the unit flyer i carries off in its talons, or -1.</summary>
    public int CarriedBy(int i) => (uint)i < (uint)U.Count && U.Clutch[i] != 0 ? U.IndexOf(U.Clutch[i]) : -1;

    /// <summary>True if flyer i carries off one of player <paramref name="player"/>'s units (or an ally's).</summary>
    public bool CarriesOneOf(int i, int player)
    {
        int t = CarriedBy(i);
        return t >= 0 && (U.Owner[t] == player || _sim.Allies.Allied(player, U.Owner[t]));
    }

    /// <summary>
    /// True if unit t is prey flyer i's talons can lift (see the class notes): a soldier on foot, light enough, not already
    /// held, and with nobody of its side within <see cref="StragglerRadius"/>.
    /// </summary>
    public bool Liftable(int i, LiftDef lift, int t)
    {
        var u = U;
        if (t < 0 || u.Clutch[i] != 0 || InTalons(t) || u.Clutch[t] != 0 || u.Aboard[t] != 0 || u.Delving[t] || u.Engulfed[t] != 0) return false;
        if (u.Subdued[t] || u.Illusion[t] > 0 || u.Penned[t] != 0 || u.RunStage[t] != 0 || u.Owner[t] >= Simulation.WildPlayer) return false;
        var def = Def(t);
        if (!def.CanAttack || def.Role is UnitRole.Worker or UnitRole.Hauler or UnitRole.Trader or UnitRole.Cavalry or UnitRole.Siege or UnitRole.Monster) return false;
        if (def.Hero || def.Machine || def.IsBoat || def.Flies || def.Boss != null || def.Colossus != null || def.Ooze != null) return false;
        if (_sim.MaxHpOf(t) > lift.Most) return false;
        Near(u.X[t], u.Y[t], u.Z[t], Fix64.FromInt(StragglerRadius), MeleeSearchHeight, u.Owner[t], allies: true, _alongside);
        foreach (int k in _alongside)
            if (k != t && !InTalons(k)) return false;
        return true;
    }

    /// <summary>
    /// Flyer i's blow from a dive has landed on unit t: if t is prey it can lift (see <see cref="Liftable"/>) and the blow
    /// does not kill it, it snatches t up and makes off with it. True if it did.
    /// </summary>
    private bool Lift(int i, LiftDef lift, int t)
    {
        var u = U;
        if (_pending[t] >= u.Hp[t] || !Liftable(i, lift, t)) return false;
        Seal(t);
        u.Clutched[t] = u.Id[i];
        int k = _taloned.BinarySearch(u.Id[t]);
        if (k < 0) _taloned.Insert(~k, u.Id[t]);
        u.Clutch[i] = u.Id[t];
        u.ClutchLeft[i] = lift.CarryTicks;
        u.ClutchHp[i] = u.Hp[i];
        u.Low[i] = 0; // up and away at once, not down on the ground a moment as after another blow
        u.Target[i] = 0;
        SoldiersSnatched++;
        _talonMoments.Add(new TalonMomentInfo(_sim.Tick, TalonMoment.Grab, u.Id[i], u.Id[t], u.X[t], u.Y[t], u.Z[t], 0, 0));
        _sim.Events.Snatched(u.Owner[t], u.X[t].FloorToInt(), u.Y[t], u.Z[t].FloorToInt(), u.Id[t], u.Def[t], u.Def[i]);
        var (gx, gz) = MakeOff(i, t);
        _sim.Issue(new MoveCommand(u.Owner[i], new[] { u.Id[i] }, gx, gz));
        return true;
    }

    /// <summary>
    /// Where flyer i makes for with unit t in its talons: its eyrie, if it has one and is not there already; otherwise straight away from t's side
    /// near it (the way it was flying, if none), a dozen columns off.
    /// </summary>
    private (int X, int Z) MakeOff(int i, int t)
    {
        var u = U;
        var w = _sim.World;
        const int Off = 12;
        // Home to its eyrie, unless it is there already (caught by the eyrie itself): then it would let go at once, and
        // the soldier be snatched again and again a few levels up; it carries him off away from his side instead.
        if (_sim.Monsters.PackOf(i) is { } lair)
        {
            long hx = lair.HomeX - u.X[i].FloorToInt(), hz = lair.HomeZ - u.Z[i].FloorToInt();
            if (hx * hx + hz * hz > (long)Off * Off) return (lair.HomeX, lair.HomeZ);
        }
        Near(u.X[t], u.Y[t], u.Z[t], Fix64.FromInt(3 * StragglerRadius), MeleeSearchHeight, u.Owner[t], allies: true, _alongside);
        Fix64 ax = Fix64.Zero, az = Fix64.Zero;
        int n = 0;
        foreach (int k in _alongside)
        {
            if (k == t || InTalons(k)) continue;
            ax += u.X[k];
            az += u.Z[k];
            n++;
        }
        Fix64 dx, dz;
        if (n > 0) (dx, dz) = (u.X[i] - ax / n, u.Z[i] - az / n);
        else (dx, dz) = (u.X[i] - u.PrevX[i], u.Z[i] - u.PrevZ[i]);
        Fix64 len = Fix64.Abs(dx) + Fix64.Abs(dz);
        if (len <= Fix64.FromRatio(1, 64)) (dx, dz, len) = (Fix64.One, Fix64.Zero, Fix64.One);
        int x = Math.Clamp((u.X[i] + dx * Off / len).FloorToInt(), 0, w.SizeX - 1);
        int z = Math.Clamp((u.Z[i] + dz * Off / len).FloorToInt(), 0, w.SizeZ - 1);
        return (x, z);
    }

    /// <summary>
    /// Once a tick, before the blows: the falls that landed hurt, and each flyer carrying one off lets go once its time is
    /// up, it got where it was going, or it was hurt enough, killed or stopped (see the class notes).
    /// </summary>
    private void StepTalons()
    {
        var u = U;
        long tick = _sim.Tick;
        int old = 0;
        while (old < _talonMoments.Count && _talonMoments[old].Tick <= tick - TalonMomentTicks) old++;
        _talonMoments.RemoveRange(0, old);
        foreach (var (id, by, damage) in _falls)
        {
            int c = u.IndexOf(id);
            if (c < 0) continue;
            _pending[c] += damage;
            if (_pending[c] >= u.Hp[c]) KilledByFalls++;
            if (u.IndexOf(by) >= 0) _hitBy[c] = by;
        }
        _falls.Clear();
        if (_taloned.Count == 0) return;
        for (int k = 0; k < _taloned.Count; k++)
        {
            int t = u.IndexOf(_taloned[k]);
            if (t < 0 || !InTalons(t))
            {
                _taloned.RemoveAt(k--);
                continue;
            }
            if (u.Clutched[t] == 0) continue; // falling: the movement has it
            int o = u.IndexOf(u.Clutched[t]);
            var lift = o >= 0 ? Def(o).Flight?.Lift : null;
            if (o < 0 || lift == null || u.Hp[o] <= 0 || u.Clutch[o] != u.Id[t])
            {
                LetGo(o, t, TalonMoment.Shot, lift);
                continue;
            }
            bool stopped = u.Stunned[o] > 0 || u.Asleep[o] > 0 || u.Frozen[o] > 0 || u.Subdued[o] || u.Webbed[o] > 0 || Grounded(o);
            if (stopped || u.ClutchHp[o] - u.Hp[o] >= lift.LetGo)
            {
                LetGo(o, t, TalonMoment.Shot, lift);
                continue;
            }
            if (--u.ClutchLeft[o] <= 0 || u.Order[o] == UnitOrder.Idle) LetGo(o, t, TalonMoment.Drop, lift);
        }
    }

    /// <summary>
    /// Flyer o (an index, or -1 if it is gone) lets go of unit t: t starts to fall from where it hangs. Dropped on purpose,
    /// the flyer turns to dive on it where it lands.
    /// </summary>
    private void LetGo(int o, int t, TalonMoment why, LiftDef? lift)
    {
        var u = U;
        u.Clutched[t] = 0;
        u.Plunge[t] = 1;
        u.PlungeFrom[t] = u.Y[t];
        u.PlungeBy[t] = o >= 0 ? u.Id[o] : 0;
        u.PlungeHurt[t] = lift?.Fall ?? FallHurtOf(t);
        if (why == TalonMoment.Shot) SnatchesShotDown++;
        else SoldiersDropped++;
        _talonMoments.Add(new TalonMomentInfo(_sim.Tick, why, o >= 0 ? u.Id[o] : 0, u.Id[t], u.X[t], u.Y[t], u.Z[t], 0, 0));
        if (o < 0) return;
        u.Clutch[o] = u.ClutchLeft[o] = u.ClutchHp[o] = 0;
        if (why == TalonMoment.Drop && u.Hp[o] > 0)
        {
            u.Order[o] = UnitOrder.Idle;
            u.Target[o] = u.Id[t]; // and after it, alone and hurt where it lands
        }
    }

    /// <summary>The fall harm of the flyers that lift (the first in the data): for one whose flyer is gone.</summary>
    private int FallHurtOf(int t)
    {
        foreach (var def in _sim.Content.Units)
            if (def.Flight?.Lift is { } lift) return lift.Fall;
        _ = t;
        return 0;
    }

    /// <summary>
    /// After everyone has moved: each one in a flyer's talons hangs under it where it flew (<see cref="DangleLevels"/> down,
    /// never in the ground), and each one let go falls, faster each tick, until it lands (see the class notes). Called by
    /// the movement step.
    /// </summary>
    internal void HoldTalons()
    {
        if (_taloned.Count == 0) return;
        var u = U;
        var w = _sim.World;
        var move = _sim.Movement;
        foreach (int s in _taloned)
        {
            int t = u.IndexOf(s);
            if (t < 0) continue;
            if (u.Clutched[t] != 0)
            {
                int o = u.IndexOf(u.Clutched[t]);
                if (o < 0) continue;
                u.X[t] = u.X[o];
                u.Z[t] = u.Z[o];
                int floor = move.GroundUnder(u.X[t].FloorToInt(), u.Z[t].FloorToInt());
                u.Y[t] = Math.Max(floor, u.Y[o] - DangleLevels);
                if (u.Order[t] != UnitOrder.Idle || u.Job[t] != UnitJob.None || u.Target[t] != 0) Seal(t);
                continue;
            }
            if (u.Plunge[t] <= 0) continue;
            int x = u.X[t].FloorToInt(), z = u.Z[t].FloorToInt();
            int land = Landing(w, x, u.Y[t], z);
            int step = Math.Min(PlungeMost, 1 + (u.Plunge[t] - 1) / 3);
            u.Plunge[t]++;
            if (u.Y[t] - step > land)
            {
                u.Y[t] -= step;
                continue;
            }
            u.Y[t] = land;
            Land(t, x, z, w);
        }
        _taloned.RemoveAll(s => u.IndexOf(s) is var t && (t < 0 || !InTalons(t)));
    }

    /// <summary>The level one falling at (x, y, z) lands on: the first over anything that is not air below it.</summary>
    private static int Landing(VoxelWorld w, int x, int y, int z)
    {
        for (int ly = Math.Min(y, w.SizeY - 1); ly >= 1; ly--)
            if (w.Get(x, ly - 1, z) != BlockType.Air) return ly;
        return 1;
    }

    /// <summary>Unit t, falling, has landed at (x, its level, z): into water unhurt, onto anything else hurt by the height.</summary>
    private void Land(int t, int x, int z, VoxelWorld w)
    {
        var u = U;
        int levels = Math.Max(0, u.PlungeFrom[t] - u.Y[t]);
        bool water = w.Get(x, u.Y[t] - 1, z) == BlockType.Water;
        int hurt = water ? 0 : Math.Max(0, levels - SafeFall) * u.PlungeHurt[t];
        if (hurt > 0) _falls.Add((u.Id[t], u.PlungeBy[t], hurt));
        _talonMoments.Add(new TalonMomentInfo(_sim.Tick, water ? TalonMoment.Splash : TalonMoment.Landed, u.PlungeBy[t], u.Id[t], u.X[t], u.Y[t], u.Z[t], levels, hurt));
        u.Plunge[t] = u.PlungeFrom[t] = u.PlungeBy[t] = u.PlungeHurt[t] = 0;
    }

    /// <summary>Folds the talons' state that is not in the units into the hash: who is held or falling, and falls to land.</summary>
    private void HashTalons(Action<long> mix)
    {
        mix(_taloned.Count);
        foreach (int s in _taloned) mix(s);
        mix(_falls.Count);
        foreach (var (id, by, damage) in _falls) { mix(id); mix(by); mix(damage); }
    }
}
