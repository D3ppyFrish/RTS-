using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;
using Rts.Game.Detail;

namespace Rts.Game;

/// <summary>How a blow in close is drawn: getting through to the one struck, or stopped on the way.</summary>
public enum MeetKind : byte
{
    /// <summary>It lands on the one struck.</summary>
    Through,
    /// <summary>Warded off with the weapon.</summary>
    Parried,
    /// <summary>Caught on the shield.</summary>
    Shielded,
    /// <summary>The two fighters' blows met each other in the air.</summary>
    Clashed,
}

/// <summary>
/// One blow in close as it is drawn (see <see cref="UnitRenderer.MeetingOf"/>): who strikes whom (unit ids) with
/// which blow of theirs, the tick it was worked out on, the tick it is due to land and the tick it did (-1 until
/// then), where the weapons meet, where the striker's weapon hand is as they do and, for a blow warded off, where
/// the warding hand goes (in the world, metres), whether steel meets steel there, and whether nothing more is to be
/// seen or heard of it (the second of two blows that met each other, or a parry the rules gave a duellist, which the duel draws).
/// </summary>
public struct Meeting
{
    public MeetKind Kind;
    public int Attacker, Target, Blow;
    public long Decided, Due, Lands;
    public Vector3 Point, Grip, Hand;
    public bool Sparks, Quiet;
    /// <summary>It was stopped: it draws no blood and does not rock the one struck.</summary>
    public readonly bool Stopped => Kind != MeetKind.Through;
}

/// <summary>
/// Melee that looks like melee (look only: the rules deal every blow as they always did). A blow in close between two
/// fighters on their feet or in the saddle is drawn either getting through, as before, or stopped: warded off with the weapon, caught
/// on the shield, or met in the air by the other's own blow, both weapons brought to one point and thrown back off
/// it, with sparks where steel meets steel and a dull knock where it does not. Which it is is settled a quarter of a
/// second before the blow lands, from what the rules already say (who strikes whom and when, who faces whom, who is
/// about to die), so the one struck has time to bring its weapon or its shield to the place; a blow the rules say a
/// shield stopped is always drawn stopped, and one that kills always gets through.
/// </summary>
public partial class UnitRenderer
{
    /// <summary>Whether blows in close are drawn meeting weapons and shields (<c>--parries=off</c>: every one gets through, as before).</summary>
    public static bool Parries = true;

    /// <summary>The unit renderer of the match being played, for the effects and the sounds to ask about a blow.</summary>
    public static UnitRenderer? Live { get; private set; }

    /// <summary>What a unit strikes and wards with, for whether sparks fly where it meets another.</summary>
    private enum Weapon : byte
    {
        /// <summary>Nothing held: claws, teeth, fists.</summary>
        None,
        /// <summary>Wood, bone or stone all through: staffs, clubs.</summary>
        Wood,
        /// <summary>A steel head on a wooden shaft: spears, axes, hammers, picks. It strikes with steel and wards with wood.</summary>
        Hafted,
        /// <summary>Steel all along: swords and knives.</summary>
        Blade,
    }

    /// <summary>
    /// What a unit type's weapon is made of: by how it strikes (a cut is a sword's, a thrust a spear's, a blow a club's
    /// or a staff's), but for those whose model shows otherwise.
    /// </summary>
    private static Weapon WeaponOf(UnitDef def) => def.Id switch
    {
        "werewolf" or "harpy" or "dragon" or "gargoyle" or "gargoyle_stone" => Weapon.None,
        // The swamp brood's blades are toothed with stone and bone.
        "scale_guard" or "swamp_king" or "bone_colossus" => Weapon.Wood,
        // The horselords' swords, and the lances of those whose blows the rules count as cuts.
        "horselord" or "dune_captain" => Weapon.Blade,
        "rider" or "raptor_rider" => Weapon.Hafted,
        // Axes, glaives, hammers, maces and picks.
        "orc_warchief" or "gnoll" or "glade_warden" or "ironshield" or "dwarf_thane" or "oath_captain" or "battle_priest"
            or "sapper" or "tunneller" or "demolisher" or "breachmaster" => Weapon.Hafted,
        _ => def.Attack switch { AttackKind.Slash => Weapon.Blade, AttackKind.Pierce => Weapon.Hafted, _ => Weapon.Wood },
    };

    /// <summary>Whether a unit type's shield is steel (the knights', the dwarves', the mercenaries in plate) and not wood or hide.</summary>
    private static bool SteelShield(UnitDef def) =>
        def.Id is "knight" or "marshal" or "raven_captain" or "raven_shield" or "oath_knight" or "ironshield" or "dwarf_thane";

    private static bool SteelEdge(Weapon w) => w is Weapon.Hafted or Weapon.Blade;

    /// <summary>Ticks ahead of a blow that it is settled how it is met, so the one struck can be seen to move for it.</summary>
    private const int AheadTicks = 5;
    /// <summary>Ticks a blow may be drawn early by, to meet a foe's blow that lands that much sooner.</summary>
    private const int LeadTicks = 6;
    /// <summary>Ticks after which a blow that was settled and never struck is forgotten.</summary>
    private const int StaleTicks = 14;
    /// <summary>
    /// Of the blows that could be: how many two fighters' swings coming at once meet each other, how many a shield
    /// the rules count catches beyond those the rules stop, how many a shield only the model has, and how many a weapon wards off.
    /// </summary>
    private const float ClashChance = 0.66f, ShieldChance = 0.45f, BareShieldChance = 0.6f, ParryChance = 0.6f;
    /// <summary>A blow worth this share of the struck one's life or more is twice as hard to stop.</summary>
    private const float HeavyShare = 0.34f;
    /// <summary>Seconds a weapon stays knocked back by a blow it stops.</summary>
    private const float KnockSeconds = 0.32f;
    /// <summary>Seconds before it lands that a blow is let go (see <c>DetailedUnits.Striking</c>): a stopped one is brought onto its place from then.</summary>
    private const float SwingSeconds = 0.07f;

    /// <summary>Per attacker's id: its next blow in close, or its latest.</summary>
    private readonly Dictionary<int, Meeting> _meetings = new();
    /// <summary>Per id of a unit warding or raising its shield: the attacker whose blow that is for.</summary>
    private readonly Dictionary<int, int> _warders = new();
    /// <summary>The blows that have landed, by tick, attacker and target, for as long as the rules keep them.</summary>
    private readonly Dictionary<(long Tick, int Attacker, int Target), Meeting> _landed = new();
    /// <summary>
    /// Per id of a unit whose blow meets its foe's in the air a little before its own would land: the blow (as
    /// counted) and the tick the two meet on. It is drawn landing then.
    /// </summary>
    private readonly Dictionary<int, (int Blow, long Tick)> _leads = new();
    private readonly List<(long, int, int)> _oldLanded = new();
    private readonly List<int> _oldIds = new();
    private int _through, _parried, _shielded, _clashed, _steel, _wood, _wards;

    /// <summary>
    /// For <c>print</c>: blows in close drawn getting through, warded off with a weapon, caught on a shield and met by
    /// the other's blow; of those stopped, how many struck sparks (steel on steel) and how many only knocked; and the
    /// units seen warding with their weapon this frame.
    /// </summary>
    public string DescribeMelee() =>
        $"blows_through={_through} blows_parried={_parried} blows_shielded={_shielded} blows_clashed={_clashed} " +
        $"clash_sparks={_steel} clash_knocks={_wood} warding={_wards}";

    private static float Roll(int id, int blow, int salt)
    {
        uint h = (uint)id * 2654435761u ^ (uint)blow * 40503u ^ (uint)salt * 0x9E3779B9u;
        h ^= h >> 16; h *= 0x7FEB352Du; h ^= h >> 15; h *= 0x846CA68Bu; h ^= h >> 16;
        return (h & 0xFFFFFF) / 16777216f;
    }

    /// <summary>Where unit i's feet are as drawn (metres), or as the rules have it if it is not drawn close up.</summary>
    private Vector3 FeetOf(int i)
    {
        var u = _sim.Units;
        int id = u.Id[i];
        float bs = ChunkMesher.BlockSize;
        if (id < _drawnById.Length && _drawnById[id].Seen && _drawnById[id].Detailed >= _frame - 2)
            return new Vector3(_drawnById[id].X, _drawnById[id].Y, _drawnById[id].Z) * bs;
        return new Vector3(u.X[i].ToFloat(), u.Y[i], u.Z[i].ToFloat()) * bs;
    }

    /// <summary>What unit i fights with, if it is a fighter on two legs or a rider with arms of its own, and not a boss, a colossus, a flyer or a machine.</summary>
    private bool FighterAt(int i, out DetailedUnits.Fighter f)
    {
        var def = _sim.Content.Units[_sim.Units.Def[i]];
        f = default;
        if (def.Flies || def.Machine || def.IsBoat || def.Boss != null || def.Colossus != null) return false;
        return DetailedUnits.FighterOf(_modelByOwnerDef[LookOwner(i) & 7][LookDef(i)], out f);
    }

    /// <summary>Whether unit i fights from the saddle with a weapon in its hand, or is a centaur.</summary>
    private bool MountedAt(int i) =>
        Sculpted.Rigs.TryGetValue(_modelByOwnerDef[LookOwner(i) & 7][LookDef(i)], out var def) && def.Beast is { } beast
        && (beast.Rider != RiderBlow.None || beast.Upright);

    /// <summary>Whether unit i can do anything about a blow: on its feet, awake, its wits about it, not running.</summary>
    private bool Able(int i)
    {
        var u = _sim.Units;
        return u.Stunned[i] == 0 && u.Reeling[i] == 0 && u.Asleep[i] == 0 && u.Rout[i] == 0 && u.Frozen[i] == 0 && u.Staggered[i] == 0 && u.Molting[i] == 0
            && !u.Delving[i] && !u.Burrowed[i] && u.Aboard[i] == 0 && u.Illusion[i] == 0;
    }

    /// <summary>
    /// Settles how the blow unit i is about to strike unit t in close (its <paramref name="blow"/>th, due on tick
    /// <paramref name="due"/>) is met. <paramref name="late"/>: it has landed already with nothing settled, so
    /// nothing can be brought to it that is not there: only a shield already up catches it.
    /// </summary>
    private Meeting Decide(int i, int t, int blow, long due, bool late)
    {
        var u = _sim.Units;
        var defs = _sim.Content.Units;
        long now = _sim.Tick - 1;
        int ida = u.Id[i], idd = u.Id[t];
        var m = new Meeting { Kind = MeetKind.Through, Attacker = ida, Target = idd, Blow = blow, Decided = now, Due = due, Lands = -1 };
        if (!Parries) return m;
        UnitDef da = defs[u.Def[i]], dd = defs[u.Def[t]];
        if (da.IsRanged || da.Splash > Fix64.Zero) return m;
        var wa = WeaponOf(da);
        // With a weapon in a hand of its own, its blow can be brought to a place; one drawn in a single piece (--rider-arms=off) strikes as it strikes, and only a shield put in its way stops it.
        bool foot = FighterAt(i, out var fa) && fa.Rod;
        if (wa == Weapon.None || !foot && !MountedAt(i) || !FighterAt(t, out var fd) || !(fd.Rod || fd.Shield)) return m;
        if (!Able(t) || !_sim.Combat.FromFront(i, t)) return m;
        // A blow that looks like the last is the last.
        if (!late && u.Hp[t] <= da.Damage) return m;
        float ease = da.Damage >= HeavyShare * _sim.MaxHpOf(t) ? 0.5f : 1f;
        var wd = WeaponOf(dd);
        int a = (int)(due - now), d = u.Cooldown[t];
        Room(idd);
        bool striking = u.Target[t] != 0 && d > 0;
        // The other's own blow coming at the same moment: the two meet.
        bool mutual = !late && foot && fd.Rod && wd != Weapon.None && u.Target[t] == ida && !dd.IsRanged && dd.Splash <= Fix64.Zero && striking
            && d - a >= -2 && d - a <= LeadTicks && Able(i)
            && !(_meetings.TryGetValue(idd, out var theirs) && theirs.Lands < 0 && theirs.Blow == _blowById[idd] + 1)
            && !_leads.ContainsKey(ida) && !_leads.ContainsKey(idd);
        if (mutual && Roll(ida, blow, 1) < ClashChance * ease) m.Kind = MeetKind.Clashed;
        else if (fd.Shield && (!late || dd.Shield > 0) && Roll(ida, blow, 2) < (dd.Shield > 0 ? ShieldChance : BareShieldChance) * ease)
            m.Kind = MeetKind.Shielded;
        else if (!late && foot && !fd.Shield && fd.Rod && wd != Weapon.None && !_warders.ContainsKey(idd)
            // Free to: its own blow neither landing about then nor just struck.
            && (!striking || d > a + 2) && now - _hitTickById[idd] + a >= 6
            && Roll(ida, blow, 3) < ParryChance * ease)
            m.Kind = MeetKind.Parried;
        if (m.Kind == MeetKind.Through) return m;
        Place(ref m, i, t, in fa, in fd, out _);
        m.Sparks = m.Kind switch
        {
            MeetKind.Shielded => SteelEdge(wa) && SteelShield(dd),
            MeetKind.Parried => SteelEdge(wa) && wd == Weapon.Blade,
            _ => SteelEdge(wa) && wd == Weapon.Blade || SteelEdge(wd) && wa == Weapon.Blade,
        };
        return m;
    }

    /// <summary>
    /// The stroke unit i's blow is, as <c>DetailedUnits.Strokes</c> deals them: 0 a cut from its weapon's side, 1 a
    /// backhand, 2 from above; 3 a thrust. A rider's (<c>DetailedUnits.SaddleBlows</c>) are the same by what it holds.
    /// </summary>
    private int StrokeOf(int i, in DetailedUnits.Fighter f, int id, int blow) =>
        (f.Mounted ? f.Lance : _strikeOfDef[_sim.Units.Def[i]] == Strike.Thrust) ? 3 : (blow + id) % 3;

    /// <summary>
    /// The way a weapon points as its blow is stopped, for one facing <paramref name="ahead"/> with its weapon on its
    /// <paramref name="side"/>: up and forward and across the way the cut travels, so that two of them, or one and
    /// an upright ward, are seen to cross. A thrust that is met is beaten up and across the same way: two spears
    /// stand crossed between their bearers and neither runs on through the other.
    /// </summary>
    private static Vector3 StrikeLine(int stroke, Vector3 ahead, Vector3 side) => (stroke switch
    {
        0 => ahead * 0.62f + Vector3.Up * 0.62f - side * 0.45f,
        1 => ahead * 0.62f + Vector3.Up * 0.62f + side * 0.45f,
        2 => ahead * 0.56f + Vector3.Up * 0.83f,
        _ => ahead * 0.72f + Vector3.Up * 0.56f - side * 0.4f,
    }).Normalized();

    /// <summary>The line of a stopped blow, tipped down by as much as the one that strikes it is above its foe (<paramref name="over"/>, in its own heights; negative: up at a rider).</summary>
    private static Vector3 Sloped(Vector3 line, float over) =>
        Math.Abs(over) < 0.05f ? line : (line - Vector3.Up * Math.Clamp(1.1f * over, -0.5f, 0.8f)).Normalized();

    /// <summary>
    /// A weapon hand kept where the arm of a fighter standing at <paramref name="feet"/>, facing
    /// <paramref name="ahead"/> with its weapon on its <paramref name="side"/>, can hold it: before its chest, or
    /// drawn back beside its hip on the weapon's side and never through its body, between its belt and the top of
    /// its head, within reach of its shoulder.
    /// </summary>
    private static Vector3 WithinReach(Vector3 hand, in DetailedUnits.Fighter f, Vector3 feet, Vector3 ahead, Vector3 side)
    {
        float before = (hand - feet).Dot(ahead), least = 0.11f * f.Height;
        if (before < least)
        {
            float beside = f.ShoulderOut + 0.04f * f.Height, away = (hand - feet).Dot(side), rear = -0.1f * f.Height;
            if (away < beside) hand += side * (beside - away);
            if (before < rear) hand += ahead * (rear - before);
        }
        hand.Y = Math.Clamp(hand.Y, feet.Y + 0.42f * f.Height, feet.Y + 1.12f * f.Height);
        var shoulder = feet + Vector3.Up * f.ShoulderUp + side * f.ShoulderOut;
        var from = hand - shoulder;
        float span = from.Length(), most = 0.92f * f.Arm;
        return span > most && span > 1e-4f ? shoulder + from * (most / span) : hand;
    }

    /// <summary>
    /// Where on unit t's shield a blow is caught: where its shield arm's fist is drawn, as far as the shield is up,
    /// and before its chest until then.
    /// </summary>
    private Vector3 ShieldFace(int t, Vector3 pd, Vector3 back, Vector3 side, float height)
    {
        var guess = pd + back * (0.27f * height) + Vector3.Up * (0.64f * height) - side * (0.06f * height);
        int id = _sim.Units.Id[t];
        float up = id < _guardById.Length ? Math.Clamp(_guardById[id], 0f, 1f) : 0f;
        if (up <= 0f || !_detail.OffHand(id, out var fist)) return guess;
        return guess.Lerp(fist + back * (0.045f * height) - Vector3.Up * (0.02f * height), up);
    }

    /// <summary>
    /// Where the weapons of a blow that is stopped meet (<see cref="Meeting.Point"/>), where the striker's weapon
    /// hand is as they do, so that the point is part way along its weapon (<see cref="Meeting.Grip"/>), and for one
    /// warded off with the weapon where the warding hand goes so that its blade crosses that point
    /// (<see cref="Meeting.Hand"/>): worked out from where the two stand, how tall they are and how far they reach,
    /// and from which stroke the blow is. For two blows that meet each other, the other's hand is given back as
    /// <paramref name="theirGrip"/>. Close up the weapons stand steep and cross high; with room they lie flatter.
    /// </summary>
    private void Place(ref Meeting m, int i, int t, in DetailedUnits.Fighter fa, in DetailedUnits.Fighter fd, out Vector3 theirGrip)
    {
        var u = _sim.Units;
        theirGrip = default;
        Vector3 pa = FeetOf(i), pd = FeetOf(t);
        var apart = new Vector3(pd.X - pa.X, 0f, pd.Z - pa.Z);
        if (!fa.Rod)
        {
            // Struck from the saddle: the shield is where the blow is caught, and the rider's arm is its own.
            var toIt = apart.LengthSquared() > 1e-6f ? apart.Normalized() : new Vector3(0f, 0f, 1f);
            m.Point = m.Grip = ShieldFace(t, pd, -toIt, new Vector3(-toIt.Z, 0f, toIt.X) * fd.Side, fd.Height);
            return;
        }
        float gap = apart.Length();
        // The way the attacker faces, its own right, and the same for the one struck, taken as facing it.
        var ahead = gap > 1e-3f ? apart / gap : new Vector3(0f, 0f, 1f);
        var right = new Vector3(ahead.Z, 0f, -ahead.X);
        Vector3 back = -ahead, sideA = right * fa.Side, sideD = -right * fd.Side;
        float ha = fa.Height, hd = fd.Height;
        // One in the saddle stands that much higher, and sits nearer its foe or further off than its mount's middle.
        pa += Vector3.Up * fa.Lift + ahead * fa.Ahead;
        pd += Vector3.Up * fd.Lift + back * fd.Ahead;
        gap = Math.Max(0.25f * (ha + hd) / 2f, gap - fa.Ahead - fd.Ahead);
        // How far the attacker is above the one it strikes, in its own heights: a blow from the saddle comes down, one at a rider goes up.
        float over = (pa.Y - pd.Y) / Math.Max(0.1f, ha);
        int stroke = StrokeOf(i, in fa, m.Attacker, m.Blow);
        // The side of the attacker the blow comes in on: its weapon's for a cut, the other for a backhand.
        float from = stroke == 0 ? 1f : stroke == 1 ? -1f : 0f;
        bool thrust = stroke == 3;
        var line = Sloped(StrikeLine(stroke, ahead, sideA), over);
        Vector3 p;
        float share;
        switch (m.Kind)
        {
            case MeetKind.Shielded:
                // On the shield's face: a cut with the far end of the blade, coming in flatter; a thrust point first.
                p = ShieldFace(t, pd, back, sideD, hd);
                line = thrust ? (ahead * 0.97f + Vector3.Up * 0.1f).Normalized() : (line + ahead * 0.4f - Vector3.Up * 0.25f).Normalized();
                share = thrust ? 0.94f : 0.8f;
                break;
            case MeetKind.Clashed:
            {
                // Between them, nearer the one with the shorter reach, at the height the stroke comes in at.
                float reachA = 0.5f * fa.Arm + 0.6f * fa.Reach, reachD = 0.5f * fd.Arm + 0.6f * fd.Reach;
                float along = Math.Clamp(gap * reachA / Math.Max(1e-3f, reachA + reachD), Math.Min(0.2f * ha, 0.5f * gap), Math.Max(0.5f * gap, gap - 0.2f * hd));
                float high = stroke switch { 0 => 0.9f, 1 => 0.84f, 2 => 1.02f, _ => 0.86f } * 0.5f * (ha + hd);
                p = pa + ahead * along + Vector3.Up * (0.5f * (pd.Y - pa.Y) + high) + sideA * (from * 0.05f * ha);
                share = thrust ? 0.62f : 0.55f;
                break;
            }
            default:
            {
                // Before the one struck, on the side the stroke comes from; a thrust is turned out past its flank.
                float before = Math.Clamp(0.45f * gap, 0.2f * hd, 0.36f * hd);
                float high = stroke switch { 0 => 0.86f, 1 => 0.8f, 2 => 1.12f, _ => 0.66f } * hd;
                // From above whichever way it is swung; at a rider, at its belt.
                if (over > 0.25f) high = Math.Max(high, (thrust ? 0.85f : 1.06f) * hd);
                else if (over < -0.25f) high = Math.Min(high, 0.68f * hd);
                p = pd + back * before + sideA * (thrust ? Math.Max(0.2f * hd, fa.ShoulderOut + 0.07f * ha) : from * 0.12f * hd) + Vector3.Up * high;
                if (thrust) line = Sloped((ahead * 0.95f + sideA * 0.12f + Vector3.Up * 0.2f).Normalized(), over);
                share = thrust ? 0.74f : 0.68f;
                break;
            }
        }
        // The striker's hand back along its weapon from there, where its arm can hold it; the point part way along
        // the weapon, neither past its end nor so near the hand that the rest of it runs on through the one struck.
        var grip = WithinReach(p - line * (share * fa.Reach), fa, pa, ahead, sideA);
        var out2 = p - grip;
        float far = out2.Length(), most = 0.95f * fa.Reach, least = Math.Min(share, 0.5f) * fa.Reach;
        if (far > most && m.Kind == MeetKind.Shielded)
        {
            // The shield is where it is: the hand goes out to it.
            grip = WithinReach(p - out2 * (most / far), fa, pa, ahead, sideA);
            out2 = p - grip;
            far = out2.Length();
        }
        if (far > most) p = grip + out2 * (most / far);
        else if (far < least && far > 1e-4f && m.Kind != MeetKind.Shielded) p = grip + out2 * (least / far);
        (m.Point, m.Grip) = (p, grip);
        if (m.Kind == MeetKind.Clashed)
        {
            // The other's blow comes up to the same point from its side.
            int theirs = StrokeOf(t, in fd, m.Target, _blowById[m.Target] + 1);
            theirGrip = WithinReach(p - Sloped(StrikeLine(theirs, back, sideD), -over) * ((theirs == 3 ? 0.62f : 0.55f) * fd.Reach), fd, pd, back, sideD);
            return;
        }
        if (m.Kind != MeetKind.Parried) return;
        // The warding blade: across and over the head for a blow from above, upright on the side a cut comes in on,
        // slanted across to beat a thrust aside.
        Vector3 ward;
        if (stroke == 2 || over > 0.25f && !thrust) ward = -sideD * 0.9f + Vector3.Up * 0.3f + back * 0.2f;
        else if (thrust)
        {
            // Point down and out across the spear, sweeping it off the way it is already going.
            float across = (p - pd).Dot(sideD) >= 0f ? 1f : -1f;
            ward = sideD * (across * 0.45f) - Vector3.Up * 0.6f + back * 0.55f;
        }
        else ward = Vector3.Up * 0.95f + back * 0.2f + sideA * (from * 0.12f);
        m.Hand = WithinReach(p - ward.Normalized() * Math.Max(0.1f * hd, 0.42f * fd.Reach), fd, pd, back, sideD);
    }

    /// <summary>
    /// Works out again where a blow that is settled and has not landed meets what stops it, as the two of them and a
    /// shield coming up move: both of two blows that meet each other from the one that settled it.
    /// </summary>
    private void Replace(int i, int id, ref Meeting m)
    {
        if (m.Lands >= 0 || !m.Stopped || m.Kind == MeetKind.Clashed && m.Quiet && _meetings.TryGetValue(m.Target, out var first) && first.Kind == MeetKind.Clashed && !first.Quiet) return;
        var u = _sim.Units;
        int t = u.IndexOf(m.Target);
        if (t < 0 || !FighterAt(t, out var fd)) return;
        if (!FighterAt(i, out var fa)) fa = default;
        Place(ref m, i, t, in fa, in fd, out var theirGrip);
        _meetings[id] = m;
        if (m.Kind == MeetKind.Clashed && _meetings.TryGetValue(m.Target, out var other) && other.Kind == MeetKind.Clashed && other.Target == id && other.Lands < 0)
            _meetings[m.Target] = other with { Point = m.Point, Grip = theirGrip };
    }

    /// <summary>
    /// Settles, for every unit about to strike another in close, how that blow is met (see <see cref="Decide"/>),
    /// and forgets what is over.
    /// </summary>
    private void FindMeetings()
    {
        Live = this;
        long now = _sim.Tick - 1;
        _wards = 0;
        if ((_frame & 63) == 0) Forget(now);
        if (!Parries) return;
        var u = _sim.Units;
        var defs = _sim.Content.Units;
        for (int i = 0; i < u.Count; i++)
        {
            int c = u.Cooldown[i];
            if (c <= 0 || c > AheadTicks || u.Target[i] == 0) continue;
            var def = defs[u.Def[i]];
            if (def.IsRanged) continue;
            int t = u.IndexOf(u.Target[i]);
            if (t < 0) continue;
            float dx = (u.X[t] - u.X[i]).ToFloat(), dz = (u.Z[t] - u.Z[i]).ToFloat(), reach = def.Range.ToFloat() + 0.75f;
            if (dx * dx + dz * dz > reach * reach || Math.Abs(u.Y[t] - u.Y[i]) > 1) continue;
            int id = u.Id[i];
            Room(id);
            int blow = _blowById[id] + 1;
            if (_meetings.TryGetValue(id, out var had) && had.Lands < 0 && had.Blow == blow && had.Target == u.Target[i]) continue;
            var m = Decide(i, t, blow, now + c, late: false);
            if (m.Kind == MeetKind.Clashed)
            {
                // The other's blow is the same meeting: the two land together, on the earlier one's tick.
                int idd = m.Target, d = u.Cooldown[t];
                long meet = now + Math.Min(c, d);
                m.Due = meet;
                _meetings[idd] = m with { Attacker = idd, Target = id, Blow = _blowById[idd] + 1, Quiet = true };
                _meetings[id] = m;
                Replace(i, id, ref m);
                if (d > c) _leads[idd] = (_blowById[idd] + 1, meet);
                else if (c > d) _leads[id] = (blow, meet);
            }
            else if (m.Stopped) _warders[m.Target] = id;
            _meetings[id] = m;
        }
    }

    /// <summary>Played back from the start again (a replay wound back): nothing settled holds.</summary>
    private void ForgetMeetings()
    {
        _meetings.Clear();
        _warders.Clear();
        _landed.Clear();
        _leads.Clear();
    }

    private void Forget(long now)
    {
        var u = _sim.Units;
        _oldLanded.Clear();
        foreach (var key in _landed.Keys)
            if (now - key.Tick > CombatSystem.ShotTicks + 2) _oldLanded.Add(key);
        foreach (var key in _oldLanded) _landed.Remove(key);
        _oldIds.Clear();
        foreach (var (id, m) in _meetings)
            if (u.IndexOf(id) < 0 || m.Lands < 0 && now - m.Decided > StaleTicks) _oldIds.Add(id);
        foreach (int id in _oldIds) _meetings.Remove(id);
        _oldIds.Clear();
        foreach (var (id, by) in _warders)
            if (!_meetings.TryGetValue(by, out var m) || m.Target != id || m.Lands >= 0 && now - m.Lands > StaleTicks) _oldIds.Add(id);
        foreach (int id in _oldIds) _warders.Remove(id);
        _oldIds.Clear();
        foreach (var (id, lead) in _leads)
            if (now - lead.Tick > StaleTicks) _oldIds.Add(id);
        foreach (int id in _oldIds) _leads.Remove(id);
    }

    /// <summary>
    /// How the blow <paramref name="s"/> the rules recorded is drawn (see <see cref="Meeting"/>): as it was settled
    /// before it landed, or, with nothing settled, as getting through, unless a shield stopped it. The rules have the
    /// last word: a blow that killed got through, and one a shield stopped is stopped.
    /// </summary>
    public Meeting MeetingOf(in Shot s)
    {
        if (s.Ranged || s.Splash || s.Web || s.Dropped || s.Attacker <= 0 || s.Target <= 0) return default;
        var key = (s.Tick, s.Attacker, s.Target);
        if (_landed.TryGetValue(key, out var m)) return m;
        var u = _sim.Units;
        int i = u.IndexOf(s.Attacker), t = u.IndexOf(s.Target);
        Room(Math.Max(s.Attacker, s.Target));
        bool settled = _meetings.TryGetValue(s.Attacker, out m) && m.Lands < 0 && m.Target == s.Target && s.Tick - m.Decided <= StaleTicks;
        if (!settled)
        {
            int blow = _hitTickById[s.Attacker] >= s.Tick ? _blowById[s.Attacker] : _blowById[s.Attacker] + 1;
            m = i >= 0 && t >= 0 ? Decide(i, t, blow, s.Tick, late: true)
                : new Meeting { Attacker = s.Attacker, Target = s.Target, Blow = blow, Decided = s.Tick, Due = s.Tick };
        }
        m.Lands = s.Tick;
        if (t < 0 && !s.Blocked) m.Kind = MeetKind.Through;
        else if (s.Blocked && m.Kind == MeetKind.Through && Parries && i >= 0 && t >= 0
            && FighterAt(t, out var fd) && (fd.Shield || fd.Rod) && (FighterAt(i, out var fa) && fa.Rod || fd.Shield && MountedAt(i)))
        {
            if (!FighterAt(i, out fa)) fa = default;
            // Stopped by the rules with nothing settled: on the shield, or by the weapon if it has none (a duel's parry, a relic's ward).
            var defs = _sim.Content.Units;
            UnitDef da = defs[u.Def[i]], dd = defs[u.Def[t]];
            m.Kind = fd.Shield ? MeetKind.Shielded : MeetKind.Parried;
            Place(ref m, i, t, in fa, in fd, out _);
            m.Sparks = SteelEdge(WeaponOf(da)) && (fd.Shield ? SteelShield(dd) : WeaponOf(dd) == Weapon.Blade);
            if (!fd.Shield) _warders[s.Target] = s.Attacker;
        }
        // A combo move's blow (a finisher, a pincer's, a charge checked on a spear: CombatSystem.Combos.cs) is the
        // combo's to draw (CombatRenderer.Teamwork.cs): it gets through, whatever was settled for it.
        if (m.Stopped && !s.Blocked && ComboBlow(s))
        {
            if (m.Kind == MeetKind.Clashed && _meetings.TryGetValue(s.Target, out var twin) && twin.Kind == MeetKind.Clashed && twin.Target == s.Attacker && twin.Lands < 0)
                _meetings.Remove(s.Target);
            _leads.Remove(s.Attacker);
            _leads.Remove(s.Target);
            if (_warders.TryGetValue(s.Target, out int warding) && warding == s.Attacker) _warders.Remove(s.Target);
            m.Kind = MeetKind.Through;
        }
        // A parry the rules gave a duellist is the duel's to draw (CombatRenderer.Duels.cs), where these blades cross.
        if (s.Blocked && m.Stopped && i >= 0 && t >= 0 && _sim.Combat.DuelFoe(t) == i) m.Quiet = true;
        _meetings[s.Attacker] = m;
        _landed[key] = m;
        switch (m.Kind)
        {
            case MeetKind.Parried: _parried++; break;
            case MeetKind.Shielded: _shielded++; break;
            case MeetKind.Clashed: _clashed++; break;
            default: _through++; break;
        }
        if (m.Stopped && !m.Quiet)
        {
            if (m.Sparks) _steel++;
            else _wood++;
        }
        return m;
    }

    /// <summary>Whether the blow the rules recorded was a combo move's: a finisher, a pincer's, or a charge a spearman checked.</summary>
    private bool ComboBlow(in Shot s)
    {
        foreach (var c in _sim.Combat.Combos)
            if (c.Tick == s.Tick && (c.Kind is ComboKind.Finisher or ComboKind.Pincer or ComboKind.ChargeImpact ? c.By == s.Attacker && c.Target == s.Target
                : c.Kind == ComboKind.SpearCheck && c.By == s.Target && c.Target == s.Attacker)) return true;
        return false;
    }

    /// <summary>
    /// Adds to what unit i (id <paramref name="id"/>) is doing how its blows in close are met and what it does about
    /// its foe's: its next or latest blow stopped and where, its weapon brought across to ward, its shield called up,
    /// and a blow that meets its foe's in the air drawn landing when the two meet.
    /// </summary>
    private void Meet(int i, int id, ref DetailedUnits.Motion mo, float alpha, bool striking)
    {
        (mo.Stopped, mo.Meet, mo.HandTo, mo.Ward, mo.Knock) = (0, 0f, 0f, 0f, 0f);
        if (!Parries) return;
        const float Tps = Simulation.TicksPerSecond;
        long now = _sim.Tick - 1;
        if (striking && _meetings.TryGetValue(id, out var m) && m.Stopped)
        {
            // When it is drawn landing: two blows that meet land together, whichever the rules land first.
            long lands = m.Kind == MeetKind.Clashed ? (m.Lands >= 0 ? Math.Min(m.Lands, m.Due) : m.Due <= now ? m.Due : -1) : m.Lands;
            bool mine = m.Lands >= 0 ? m.Blow == _blowById[id] : m.Blow == _blowById[id] + 1;
            if (mine && lands < 0)
            {
                // The blow comes down onto the place: hand and blade brought to it as the swing is let go, no sooner.
                Replace(i, id, ref m);
                float until = Math.Max(0f, (m.Due - now - alpha) / Tps);
                mo.Stopped = m.Blow + 1;
                mo.Meet = mo.HandTo = until <= SwingSeconds ? 1f : 0f;
                (mo.MeetAt, mo.HandAt) = (m.Point, m.Grip);
            }
            else if (mine)
            {
                // Held there a moment, then let go as it is thrown back.
                float since = (now - lands + alpha) / Tps;
                mo.Stopped = m.Blow + 1;
                mo.Meet = mo.HandTo = 1f - Mathf.SmoothStep(0.05f, 0.13f, since);
                (mo.MeetAt, mo.HandAt) = (m.Point, m.Grip);
            }
        }
        if (striking && _leads.TryGetValue(id, out var lead))
        {
            int struck = _blowById[id];
            if (struck > lead.Blow || struck < lead.Blow - 1) _leads.Remove(id);
            else if (lead.Tick > now)
            {
                // Hurried to meet the other's blow.
                float until = Math.Max(0f, (lead.Tick - now - alpha) / Tps);
                if (struck == lead.Blow - 1) mo.Until = mo.Until > 0f ? Math.Min(mo.Until, until) : until;
            }
            else
            {
                // Met already: drawn as struck then, the next a whole swing away.
                mo.Since = Math.Max(0f, (now - lead.Tick + alpha) / Tps);
                if (struck == lead.Blow - 1)
                {
                    mo.Blow = lead.Blow;
                    mo.Until = Math.Max(mo.Until, Math.Max(0.3f, mo.Period) - mo.Since);
                    if (mo.Finisher == lead.Blow) mo.Finisher = -1;
                }
            }
        }
        if (!_warders.TryGetValue(id, out int by) || !_meetings.TryGetValue(by, out var w) || w.Target != id) return;
        float coming = w.Lands < 0 ? Math.Max(0f, (w.Due - now - alpha) / Tps) : 0f;
        float after = w.Lands < 0 ? -1f : (now - w.Lands + alpha) / Tps;
        if (w.Lands < 0 && now - w.Decided > StaleTicks || after > 0.6f)
        {
            _warders.Remove(id);
            return;
        }
        if (w.Kind == MeetKind.Shielded)
        {
            // The shield called up for it, whether or not the rules know of the shield.
            if (after < 0.3f)
            {
                if (id >= _threatById.Length) Array.Resize(ref _threatById, Math.Max(id + 1, _threatById.Length * 2));
                _threatById[id] = _frame;
            }
            return;
        }
        if (w.Kind != MeetKind.Parried) return;
        float up = w.Lands < 0 ? 1f - Mathf.SmoothStep(0.05f, 0.24f, coming) : 1f - Mathf.SmoothStep(0.14f, 0.4f, after);
        // Its own blow coming: the ward lets go for it.
        if (striking && mo.Until > 0f) up *= Mathf.SmoothStep(0.05f, 0.2f, mo.Until);
        if (up <= 0f) return;
        mo.Ward = up;
        mo.Knock = after >= 0f ? Envelope(after, KnockSeconds) : 0f;
        if (up >= mo.HandTo) (mo.HandTo, mo.HandAt) = (up, w.Hand);
        if (up >= mo.Meet) (mo.Meet, mo.MeetAt) = (up, w.Point);
        _wards++;
    }
}
