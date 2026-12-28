using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// How ships sail (see <see cref="ShipParts"/>). Like the siege engines they are stiff parts turned and slid on one
/// another, stepped from frame to frame (<see cref="ShipState"/>).
///
/// Sent off, a ship's yards are hauled up and its sails fill; left lying, they are let down again. They swing to the wind
/// (the same that blows the clouds, the smoke and the trees: <see cref="Wind"/>), square ones round their mast, those on a
/// boom out to the side it blows to, with a gybe when it comes over the stern; they flap as they go up and as they come
/// across. Flags and pennants stream with the wind there is on deck, hang when there is little of it, and are never still.
/// The hull rides the swell, a small boat livelier than a big one, sits back on its stern as it gathers way, heels to
/// the wind and out of its turns, and its rudder and wheel go over with them. The deck is worked by a crew of its owner's
/// workers (<see cref="ShipPost"/>): one at the helm, one at each halyard hand over hand, one looking out from the crow's
/// nest, a fisher casting a net and hauling it in, gunners at a gun. The bombard is thrown back along its bed as it fires and
/// the whole ship with it; they load it at the muzzle and heave it forward again.
///
/// Sunk, a ship lurches, its sails come down with a run and a mast goes over the side, and it goes down by the head or by the
/// stern, its crew thrown into the water, leaving planks and barrels bobbing where it was.
///
/// Those aboard who are units of the rules stand on its deck as it tilts (<see cref="TiltOf"/>). A look only: the rules
/// have a boat at a point, on level water.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>The wind: the way it blows to in the world (x, z), as long as it is strong (0 calm to 1 a gale).</summary>
    public Vector2 Wind = new(0.3f, 0.1f);

    /// <summary>What a ship is up to, as last drawn.</summary>
    private sealed class ShipState
    {
        /// <summary>The heading it had, how fast it turns (radians a second), and how fast it goes (metres a second), a little behind.</summary>
        public float Yaw, Rate, Way;
        /// <summary>How it lies on the water: nose down and its +x side up (radians), how far it is thrown ahead of its place (metres), and how far through the swell it is.</summary>
        public float Pitch, PitchVel, Roll, RollVel, Surge, SurgeVel, Swell;
        public float Rudder;
        /// <summary>
        /// How far its sails are set (0..1), how full a square one is and how far one on a boom bellies out to the +x side
        /// (negative to the other), how its yards are braced and its booms stand (radians), and the side its booms are out on.
        /// </summary>
        public float Set, Fill, FillVel, Belly, BellyVel, Brace, BraceVel, Boom, BoomVel, Side = 1f;
        /// <summary>Which way its flags stream (radians from straight astern) and how they droop, and how far round the hands at the halyards are.</summary>
        public float Flag, Droop, Haul;
        /// <summary>Seconds since it last moved, and whether its sails are being set or let down.</summary>
        public float Still = 10f;
        public bool Setting, Letting;
        /// <summary>The blow last counted, and how hard it was last rocked by one it took.</summary>
        public int Blow = -1;
        public float Flinch;
        /// <summary>How far through casting its net and hauling it in it is (seconds), and whether it was last seen in the water.</summary>
        public float Net;
        public bool NetOut;
        public int Casts;
        public float Fired;
        public CrewState[] Crew = Array.Empty<CrewState>();
        /// <summary>Its crew as it goes down.</summary>
        public Overboard[] Thrown = Array.Empty<Overboard>();
        public bool Sunk, Broken;
    }

    /// <summary>
    /// Someone thrown off a ship's deck: when they leave it (seconds after it was sunk, or they were struck down), where
    /// from in the world and how they fly, and how long (seconds) they swim before they go under.
    /// </summary>
    private struct Overboard
    {
        public float Off, Swims;
        public Vector3 From, Fly;
        public bool Gone;
    }

    // ---- What they were seen doing (for scripted tests), and what others draw of them ----------------------------

    private int _shipsNow, _ships, _handsNow, _hands, _sailsSet, _sailsFurled, _gybes, _gunKicks, _ballsLoaded, _netsCast, _netsHauled, _shipsDown, _mastsBroken, _overboard;

    /// <summary>
    /// For scripted tests: the ships with moving parts drawn in the last frame and the crew aboard; and since the start
    /// sails set and furled, booms gone across, guns kicked back, balls loaded, nets cast and hauled in, ships gone down,
    /// masts broken and hands thrown overboard.
    /// </summary>
    public string DescribeShips() =>
        $"ships_drawn={_ships} ship_hands={_hands} sails_set={_sailsSet} sails_furled={_sailsFurled} sails_gybed={_gybes} guns_kicked={_gunKicks} balls_loaded={_ballsLoaded} " +
        $"nets_cast={_netsCast} nets_hauled={_netsHauled} ships_foundered={_shipsDown} masts_broken={_mastsBroken} hands_overboard={_overboard}";

    /// <summary>A crew too far from the camera to be drawn in detail, for whoever draws the plain models.</summary>
    public readonly List<(string Model, Vector3 At, float Yaw)> FarCrew = new();

    /// <summary>Those of a crew who went into the water since last frame: where, and how hard (0..1).</summary>
    public readonly List<(Vector3 At, float Hard)> Plunges = new();

    /// <summary>The ships going down this frame: the middle of each at the water line, its heading, its length and width, seconds since it was sunk, and how much of its hull is still up (0..1).</summary>
    public readonly List<(int Id, Vector3 At, float Yaw, float Length, float Beam, float Seconds, float Up)> Foundering = new();

    // How each ship's deck lay when it was last drawn, by unit id. Static, as where those aboard are drawn is (UnitRenderer.DeckOffset).
    private static readonly Dictionary<int, (float Pitch, float Roll, float Surge)> Tilts = new();

    /// <summary>How the deck of boat <paramref name="id"/> lies as last drawn: nose down, its +x side up (radians), and how far it is thrown ahead of its place (metres).</summary>
    public static (float Pitch, float Roll, float Surge) TiltOf(int id) => Tilts.TryGetValue(id, out var tilt) ? tilt : default;

    // Where each ship was last drawn: its middle at the water line, tilted as it lay, and its parts.
    private static readonly Dictionary<int, (Transform3D Lie, ShipParts Parts)> Berths = new();

    /// <summary>How boat <paramref name="id"/> lies as last drawn (from its own frame, its middle at the water line and z ahead, to the world), and its parts; null if it is not one that sails, or was not drawn.</summary>
    public static (Transform3D Lie, ShipParts Parts)? BerthOf(int id) => Berths.TryGetValue(id, out var berth) ? berth : null;

    /// <summary>Whether <paramref name="model"/> is a ship that sails.</summary>
    public bool IsShip(string model) => RigOf(model)?.Ship != null;

    /// <summary>How long a ship is, stem to stern (metres).</summary>
    public float ShipLength(string model) => RigOf(model)?.Ship?.Length ?? 0f;

    private void BeginShips()
    {
        (_ships, _hands) = (_shipsNow, _handsNow);
        _shipsNow = _handsNow = 0;
        FarCrew.Clear();
        Plunges.Clear();
        Foundering.Clear();
        if (_frameNo % 512 != 0) return;
        _oldTilts.Clear();
        foreach (int id in Tilts.Keys) if (!_puppets.ContainsKey(id)) _oldTilts.Add(id);
        foreach (int id in _oldTilts)
        {
            Tilts.Remove(id);
            Berths.Remove(id);
        }
    }
    private readonly List<int> _oldTilts = new();

    // ---- How they go ---------------------------------------------------------------------------------------------

    /// <summary>How long (seconds) sails take to be hauled up and let down, and how long a ship lies before they are.</summary>
    private const float SetSeconds = 2.4f, FurlSeconds = 1.9f, LieBefore = 2.2f;
    /// <summary>How much of its height a sail let down still takes up on its yard or its boom.</summary>
    private const float Bundle = 0.09f;

    /// <summary>Seconds from casting a net to casting it again, and when in that it is thrown, down in the water, and hauled up out of it.</summary>
    private const float NetEvery = 7.5f, NetThrown = 1.1f, NetDown = 1.75f, NetUp = 4.4f;

    /// <summary>
    /// The bombard, seconds after a shot for one that fires every six: when the crew are up again, the next ball is off the
    /// pile, at the muzzle and in; when they start to heave the gun forward and have it there.
    /// </summary>
    private const float DuckTo = 0.75f, BallUp = 1.35f, BallAt = 2.65f, BallIn = 3.2f, HeaveFrom = 3.75f, HeaveTo = 5.1f;
    /// <summary>How far (metres) the bombard is thrown back, and how many heaves bring it forward again.</summary>
    private const float Kick = 0.34f;
    private const int Heaves = 3;

    /// <summary>How far back (metres) a gun is <paramref name="t"/> seconds after its shot.</summary>
    private static float Kicked(float t, bool heavy)
    {
        if (!heavy) return 0.09f * MathF.Exp(-7f * t) * Math.Min(1f, t * 30f);
        if (t < 0.14f) return Kick * (1f - (1f - t / 0.14f) * (1f - t / 0.14f));
        if (t < HeaveFrom) return Kick - 0.03f * MathF.Exp(-6f * (t - 0.14f)) * MathF.Sin(20f * (t - 0.14f));
        return Kick * (1f - Ratchet((t - HeaveFrom) / (HeaveTo - HeaveFrom), Heaves));
    }

    private void AddShip(Rig rig, ShipParts c, Level level, Vector3 pos, float yaw, Color team, in Motion m, float distanceSquared, float time, int id)
    {
        if (!_puppets.TryGetValue(id, out var puppet)) _puppets[id] = puppet = new Puppet { Frame = -10 };
        bool fresh = puppet.Frame != _frameNo - 1 || puppet.Rig != rig || puppet.Ship == null, again = puppet.Frame == _frameNo;
        var s = puppet.Ship ??= new ShipState { Swell = Chance(id, 2) * MathF.Tau, Net = Chance(id, 3) * NetEvery };
        puppet.Rig = rig;
        float dt = again ? 0f : _delta;
        bool netWas = s.NetOut;
        if (!again) StepShip(c, s, yaw, in m, time, id, fresh, dt);
        puppet.Frame = _frameNo;
        _shipsNow++;

        var heading = M3.Heading(yaw);
        var root = heading;
        var where = pos;
        float dead = m.Death is { } d ? Math.Max(0f, d.Seconds) : -1f;
        float pitch = s.Pitch, roll = s.Roll;
        if (dead >= 0f)
        {
            var (down, over, under, along) = Founders(c, dead, id, in m);
            pitch += down;
            roll += over;
            where += heading.Of(0f, -under, along);
            Foundering.Add((id, pos, yaw, c.Length, c.Beam, dead, Math.Clamp(1f - under / (c.Deck + 0.35f * c.Length * MathF.Abs(MathF.Sin(down))), 0f, 1f)));
        }
        where += heading.Of(0f, 0f, s.Surge);
        root.TurnX(pitch);
        root.TurnZ(roll);
        Tilts[id] = (pitch, roll, s.Surge);
        Berths[id] = (new Transform3D(new Basis(new Vector3(root.Xx, root.Yx, root.Zx), new Vector3(root.Xy, root.Yy, root.Zy), new Vector3(root.Xz, root.Yz, root.Zz)), where), c);

        int parts = c.Kind.Length;
        Span<M3> turn = stackalloc M3[parts];
        Span<Vector3> at = stackalloc Vector3[parts];
        Span<bool> gone = stackalloc bool[parts];
        PoseShip(c, s, in m, dead, time, id, turn, at, gone);
        if (s.NetOut && !netWas && !fresh)
        {
            // It slaps down on the water beside the boat.
            int net = PartOf(c, ShipBone.Net);
            for (int side = -1; side <= 1; side++)
                Plunges.Add(((where + root.Of(at[net] + new Vector3(10f * ShipVoxel, 0f, 11f * side * ShipVoxel))) with { Y = pos.Y }, 0.35f));
        }
        // A flash and a shot come from the gun's mouth.
        for (int p = 1; p < parts; p++)
            if (c.Kind[p] == ShipBone.Gun) (puppet.Tip, puppet.TipFrame) = (where + root.Of(at[p] + turn[p].Of(c.End[p] - c.Joint[p])), _frameNo);

        // Far out the whole of it is one piece.
        bool whole = level.Parts.Length > 1 && level.Meshes[1].GetSurfaceCount() == 0;
        if (!whole && AddHands(c, s, turn, at, pos, where, root, heading, yaw, team, in m, distanceSquared, time, id, fresh, again, dt, dead) is { } ball)
            for (int p = 1; p < parts; p++)
                if (c.Kind[p] == ShipBone.Ball) (at[p], gone[p]) = (ball, false);

        for (int p = 0; p < parts; p++)
        {
            if (gone[p] || whole && p > 0) continue;
            M3 t;
            Vector3 o;
            if (c.Kind[p] == ShipBone.Flotsam)
            {
                // Left on the water where it was.
                if (dead < 0f) continue;
                if (!Afloat(c, p, dead, time, id, out t, out o)) continue;
                (t, o) = (heading.Times(t), pos + heading.Of(o));
            }
            else (t, o) = (root.Times(turn[p]), where + root.Of(at[p]));
            Write(level.Parts[p], t.Xx, t.Xy, t.Xz, o.X, t.Yx, t.Yy, t.Yz, o.Y, t.Zx, t.Zy, t.Zz, o.Z, team);
            if (level.Shadow != null) Write(level.Shadow[p], t.Xx, t.Xy, t.Xz, o.X, t.Yx, t.Yy, t.Yz, o.Y, t.Zx, t.Zy, t.Zz, o.Z, team);
        }
    }

    /// <summary>Steps ship <paramref name="c"/> on by <paramref name="dt"/> seconds; one just come into view (<paramref name="fresh"/>) is as it would be by now.</summary>
    private void StepShip(ShipParts c, ShipState s, float yaw, in Motion m, float time, int id, bool fresh, float dt)
    {
        float strong = Math.Clamp(Wind.Length(), 0f, 1f), blows = 0.4f + 0.6f * strong;
        var to = Wind.LengthSquared() > 1e-6f ? Wind.Normalized() : new Vector2(0f, 1f);
        // The wind as it is felt aboard: across to its +x side, and from astern.
        float across = to.X * MathF.Cos(yaw) - to.Y * MathF.Sin(yaw), astern = to.X * MathF.Sin(yaw) + to.Y * MathF.Cos(yaw);
        if (m.Death != null)
        {
            if (!s.Sunk) _shipsDown++;
            s.Sunk = true;
            // Its sails come down with a run.
            if (m.Death.Value.Seconds > 0.5f) s.Set = Mathf.MoveToward(s.Set, 0f, dt / 0.7f);
            s.Fill = Mathf.MoveToward(s.Fill, 0.3f, dt);
            s.Belly = Mathf.MoveToward(s.Belly, 0.3f * s.Side, dt * 2f);
            s.Haul += dt * 9f;
            if (dt > 0f)
            {
                Spring(ref s.Pitch, ref s.PitchVel, 0f, 2.5f, 0.3f, dt);
                Spring(ref s.Roll, ref s.RollVel, 0f, 2.2f, 0.25f, dt);
                Spring(ref s.Surge, ref s.SurgeVel, 0f, 2f, 1f, dt);
            }
            return;
        }
        s.Sunk = s.Broken = false;
        if (s.Thrown.Length > 0) s.Thrown = Array.Empty<Overboard>();

        bool goes = m.Speed > 0.08f;
        s.Still = goes ? 0f : s.Still + dt;
        bool set = goes || !fresh && s.Still < LieBefore;
        float turned = fresh || dt <= 0f ? 0f : Mathf.Wrap(yaw - s.Yaw, -MathF.PI, MathF.PI) / dt;
        s.Yaw = yaw;
        if (fresh)
        {
            (s.Set, s.Way, s.Rate, s.Still) = (set ? 1f : 0f, m.Speed, 0f, goes ? 0f : 10f);
            s.Side = across >= 0f ? 1f : -1f;
        }
        float lag = m.Speed - s.Way, soft = 1f - MathF.Exp(-1.6f * dt);
        s.Way += lag * soft;
        s.Rate += (Math.Clamp(turned, -3f, 3f) - s.Rate) * (1f - MathF.Exp(-6f * dt));

        // The sails go up and come down.
        float was = s.Set;
        s.Set = Mathf.MoveToward(s.Set, set ? 1f : 0f, dt / (set ? SetSeconds : FurlSeconds));
        (s.Setting, s.Letting) = (s.Set > was, s.Set < was);
        if (!fresh && was < 1f && s.Set >= 1f) _sailsSet++;
        if (!fresh && was > 0f && s.Set <= 0f) _sailsFurled++;
        if (s.Setting || s.Letting) s.Haul += dt * (s.Setting ? 7.5f : -9f);

        // Out to the side the wind blows to; not across again for a wind from dead astern or dead ahead.
        if (MathF.Abs(across) > 0.2f && MathF.Sign(across) != MathF.Sign(s.Side))
        {
            s.Side = MathF.Sign(across);
            if (!fresh && s.Set > 0.5f) _gybes++;
        }
        float gust = 0.09f * MathF.Sin(time * 0.9f + id) + 0.05f * MathF.Sin(time * 2.3f + 1.7f * id);
        float full = s.Set < 0.25f ? 0.3f : blows * (0.72f + 0.3f * Math.Min(1f, m.Speed / 1.4f)) + gust;
        // Slack as it goes up and as it comes across: it flaps.
        float slack = Math.Clamp(1.2f - 1.1f * s.Set, 0f, 1f) * Math.Min(1f, 6f * s.Set);
        float flap = 0.32f * slack * MathF.Sin(time * 15f + id) + 0.16f * slack * MathF.Sin(time * 23f + 2f * id);
        float brace = 0.55f * across * Mix(0.35f, 1f, s.Set), boom = -s.Side * Mix(0.05f, Mix(0.2f, 0.95f, 0.5f + 0.5f * astern), s.Set);
        if (fresh) (s.Fill, s.Belly, s.Brace, s.Boom, s.FillVel, s.BellyVel, s.BraceVel, s.BoomVel) = (full, full * s.Side, brace, boom, 0f, 0f, 0f, 0f);
        else
        {
            Spring(ref s.Fill, ref s.FillVel, full + flap, 9f, 0.35f, dt);
            Spring(ref s.Belly, ref s.BellyVel, full * s.Side + flap, 7f, 0.4f, dt);
            Spring(ref s.Brace, ref s.BraceVel, brace, 2.2f, 0.7f, dt);
            Spring(ref s.Boom, ref s.BoomVel, boom, 2.6f, 0.45f, dt);
        }

        // The flags: the wind there is, less the way the ship makes itself.
        float windX = across * blows * 3f, windZ = astern * blows * 3f - m.Speed, air = MathF.Sqrt(windX * windX + windZ * windZ);
        float flag = MathF.Atan2(-windX, -windZ), droop = 1.15f * MathF.Exp(-1.1f * air);
        float quick = fresh ? 1f : 1f - MathF.Exp(-2.6f * dt);
        s.Flag += Mathf.Wrap(flag - s.Flag, -MathF.PI, MathF.PI) * quick;
        s.Droop += (droop - s.Droop) * quick;

        // The hull: the swell, quicker for a boat that goes to meet it; back on its stern as it gathers way; over with the wind and out of its turns.
        float big = Math.Max(1f, c.Length), small = 1f / MathF.Sqrt(big);
        s.Swell += dt * MathF.Tau / (2f + 0.36f * big) * (1f + 0.25f * m.Speed);
        float sea = 0.6f + 0.9f * strong;
        float pitch = sea * small * (0.062f * MathF.Sin(s.Swell) + 0.03f * MathF.Sin(1.7f * s.Swell + id)) - 0.022f * Math.Min(2f, s.Way) - 0.07f * Math.Clamp(lag, -1.2f, 1.2f);
        float roll = sea * small * (0.085f * MathF.Sin(0.73f * s.Swell + 2f * id) + 0.035f * MathF.Sin(1.9f * s.Swell))
            - 0.07f * across * s.Set * blows * Math.Min(1f, 2.6f / big + 0.25f) + Math.Clamp(0.11f * s.Rate * Math.Min(2.5f, m.Speed), -0.2f, 0.2f);
        // In a kraken's arms it is dragged down on the side it is held from, and wrung.
        var haul = KrakenRenderer.Haul(id, yaw);
        pitch += haul.Pitch;
        roll += haul.Roll;
        if (fresh) (s.Pitch, s.PitchVel, s.Roll, s.RollVel, s.Surge, s.SurgeVel) = (pitch, 0f, roll, 0f, 0f, 0f);

        bool struck = m.Blow != s.Blow && m.Since < 0.3f && s.Blow >= 0;
        s.Blow = m.Blow;
        bool heavy = Heavy(c);
        if (struck && Guns(c))
        {
            _gunKicks++;
            s.PitchVel -= heavy ? 0.34f : 0.05f;
            s.SurgeVel -= heavy ? 0.9f : 0.05f;
            s.RollVel += heavy ? 0.12f * (Chance(id, m.Blow) - 0.5f) : 0f;
        }
        float since = m.Since * Paced(m.Period, 6f);
        if (heavy && !fresh && s.Fired < BallIn && since >= BallIn && since < BallIn + 1f) _ballsLoaded++;
        s.Fired = since;
        // Struck itself, it is rocked by it.
        if (m.Flinch > s.Flinch + 0.25f && !fresh)
        {
            s.RollVel += 0.4f * m.FlinchX * m.Flinch * small;
            s.PitchVel += 0.25f * m.FlinchZ * m.Flinch * small;
        }
        s.Flinch = m.Flinch;
        if (!fresh && dt > 0f)
        {
            Spring(ref s.Pitch, ref s.PitchVel, pitch, 4.5f, 0.32f, dt);
            Spring(ref s.Roll, ref s.RollVel, roll, 3.2f, 0.3f, dt);
            Spring(ref s.Surge, ref s.SurgeVel, 0f, 2.4f, 0.9f, dt);
        }
        float rudder = -Math.Clamp(0.55f * s.Rate, -0.65f, 0.65f) + (goes ? 0.035f * MathF.Sin(time * 0.8f + id) : 0f);
        s.Rudder += (rudder - s.Rudder) * (fresh ? 1f : 1f - MathF.Exp(-7f * dt));

        // The net.
        if (m.AtWork)
        {
            s.Net += dt;
            if (s.Net >= NetEvery) (s.Net, s.Casts) = (s.Net - NetEvery, s.Casts + 1);
            bool wet = s.Net is >= NetDown and < NetUp;
            if (wet && !s.NetOut) _netsCast++;
            if (!wet && s.NetOut) _netsHauled++;
            s.NetOut = wet;
        }
        else (s.Net, s.NetOut) = (0f, false);
    }

    /// <summary>Whether ship <paramref name="c"/> has a gun, and whether that is one that has to be loaded at its mouth and heaved forward again.</summary>
    private static bool Guns(ShipParts c) => Array.IndexOf(c.Kind, ShipBone.Gun) >= 0;
    private static bool Heavy(ShipParts c) => Array.IndexOf(c.Kind, ShipBone.Ball) >= 0;

    // ---- Going down ----------------------------------------------------------------------------------------------

    /// <summary>Seconds a ship takes to go under, and when its mast breaks.</summary>
    public const float FounderSeconds = 9f;
    private const float MastBreaks = 1.1f;

    /// <summary>
    /// How a ship lies <paramref name="t"/> seconds after it was sunk: how far down by the head (or, negative, by the
    /// stern) and how far its +x side is up (radians), how deep it is under where it floated and how far it has slid
    /// along (metres). The end with the deeper water under it goes first; where it is shallow it goes no steeper than the
    /// bed lets it, and lies there on its side a while.
    /// </summary>
    private static (float Down, float Over, float Under, float Along) Founders(ShipParts c, float t, int id, in Motion m)
    {
        float side = Chance(id, 5) < 0.5f ? -1f : 1f, end = Chance(id, 8) < 0.5f ? -1f : 1f;
        // The lurch as it is holed, then over and down, faster and faster.
        float lurch = 0.13f * (1f - MathF.Exp(-4f * t) * MathF.Cos(5f * t));
        if (m.Dragged)
        {
            // Heaved at twice, a little lower each time, then down in one go, masts and all, on the side the arms pull from.
            float heave = 0.2f * Ease(Math.Clamp((t - 0.1f) / 0.2f, 0f, 1f)) + 0.28f * Ease(Math.Clamp((t - 0.75f) / 0.2f, 0f, 1f));
            float gone = Math.Max(0f, (t - 1.25f) / (KrakenRenderer.DragSeconds - 1.25f));
            return (0f, 0f, heave + (c.Tall + 0.6f) * gone * gone, 0f);
        }
        if (MathF.Abs(m.WaterFore - m.WaterAft) > 0.4f) end = MathF.Sign(m.WaterFore - m.WaterAft);
        float deep = Math.Max(0f, end > 0f ? m.WaterFore : m.WaterAft);
        float steep = MathF.Asin(Math.Clamp((deep + 0.4f * c.Deck) / (0.5f * c.Length), 0.1f, 0.66f)), lies = 0.42f + 0.35f * (0.72f - steep);
        float u = Math.Clamp(t / FounderSeconds, 0f, 1.3f);
        float down = end * (0.05f * lurch + steep * Ease(Math.Clamp((t - 1.2f) / 5.5f, 0f, 1f)));
        float over = side * (lurch + lies * Ease(Math.Clamp((t - 0.6f) / 5f, 0f, 1f)));
        // Deep enough by the end that neither its masts nor the end that stands up are left.
        float tall = Math.Max(c.Tall * MathF.Cos(steep) * MathF.Cos(lies + 0.13f), 0.5f * c.Length * MathF.Sin(steep) + 0.8f * c.Deck) + 0.35f;
        float room = Math.Min(1f, deep / tall), soon = Math.Min(0.16f, 0.5f * room);
        float under = tall * (soon * u + (1f - soon) * MathF.Pow(u, 2.3f + 2.5f * (1f - room)));
        return (down, over, under, end * 0.4f * under);
    }

    /// <summary>Where a piece of wreckage floats (in the ship's heading, metres from where it lay); false while it is not up yet.</summary>
    private static bool Afloat(ShipParts c, int p, float t, float time, int id, out M3 turn, out Vector3 at)
    {
        float up = 2.6f + 3.2f * Chance(id, p + 80);
        (turn, at) = (M3.Identity, c.Joint[p]);
        if (t < up) return false;
        // It shoots up out of the water and settles, turning slowly as it drifts away; after a while it goes under too.
        float s = t - up, leap = 0.32f * MathF.Exp(-2.2f * s) * MathF.Cos(6f * s) - 0.32f * MathF.Exp(-7f * s);
        float bob = 0.018f * MathF.Sin(time * 1.9f + p * 2.1f + id), sinks = Math.Max(0f, t - 12.4f - 0.6f * Chance(id, p + 90));
        at.Y = leap + bob - 0.012f - 0.3f * sinks * sinks;
        float drift = 0.5f * (1f - MathF.Exp(-0.35f * s));
        at.X += drift * (Chance(id, p + 100) - 0.5f) * 2.4f;
        at.Z += drift * (Chance(id, p + 110) - 0.5f) * 2.4f;
        turn.TurnY(6f * Chance(id, p + 120) + 0.25f * s * (Chance(id, p + 130) - 0.5f));
        turn.TurnZ(0.12f * MathF.Sin(time * 1.5f + p) + 1.2f * MathF.Exp(-3f * s) * (Chance(id, p + 140) - 0.5f));
        turn.TurnX(0.1f * MathF.Sin(time * 1.3f + 2f * p) + 1.4f * MathF.Exp(-2.5f * s) * (Chance(id, p + 150) - 0.5f));
        return true;
    }

    // ---- Where everything on it is -------------------------------------------------------------------------------

    /// <summary>Squeezes what <paramref name="t"/> turns to <paramref name="k"/> of its height, what leans aft (or ahead) <paramref name="slope"/> for each metre up staying on that slope.</summary>
    private static void Furl(ref M3 t, float k, float slope)
    {
        float z = slope * (k - 1f);
        (t.Xy, t.Yy, t.Zy) = (t.Xy * k + t.Xz * z, t.Yy * k + t.Yz * z, t.Zy * k + t.Zz * z);
    }

    /// <summary>
    /// Where every part of ship <paramref name="c"/> is (<paramref name="turn"/>, <paramref name="at"/>: turned and about its
    /// joint, in the ship's own frame), and which are not there (<paramref name="gone"/>); <paramref name="dead"/> seconds
    /// after it was sunk, or less than 0.
    /// </summary>
    private void PoseShip(ShipParts c, ShipState s, in Motion m, float dead, float time, int id, Span<M3> turn, Span<Vector3> at, Span<bool> gone)
    {
        (turn[0], at[0]) = (M3.Identity, c.Joint[0]);
        float k = Mix(Bundle, 1f, Ease(s.Set)), rest = 1f - k;
        bool heavy = Heavy(c);
        int breaks = dead > MastBreaks ? Array.LastIndexOf(c.Kind, ShipBone.Mast) : -1;
        if (breaks >= 0 && !s.Broken)
        {
            s.Broken = true;
            _mastsBroken++;
        }
        for (int p = 1; p < c.Kind.Length; p++)
        {
            int up = c.Above[p];
            var t = turn[up];
            var o = at[up] + turn[up].Of(c.Joint[p] - c.Joint[up]);
            var end = c.End[p] - c.Joint[p];
            switch (c.Kind[p])
            {
                case ShipBone.Rudder:
                    t.TurnY(s.Rudder);
                    break;
                case ShipBone.Wheel:
                    t.TurnZ(7f * s.Rudder);
                    break;
                case ShipBone.Mast:
                    if (p != breaks) break;
                    // It goes at the deck, over the low side, and hangs there in its rigging.
                    float over = Toppled((dead - MastBreaks) * 0.62f, 1.25f);
                    t.TurnY(0.4f * (Chance(id, 12) - 0.5f) * Math.Min(1f, dead - MastBreaks));
                    t.TurnZ((Chance(id, 5) < 0.5f ? -1f : 1f) * over);
                    break;
                case ShipBone.Yard:
                    t.TurnY(s.Brace);
                    t.TurnZ(0.02f * MathF.Sin(time * 1.1f + id + p) - 0.35f * s.Roll);
                    break;
                case ShipBone.TopYard:
                    // Down onto the sail bundled on the lower one.
                    o += turn[up].Of(0f, -rest * (c.Joint[p].Y - c.Joint[up].Y - 3f * ShipVoxel), 0f);
                    t.TurnZ(rest * 0.03f);
                    break;
                case ShipBone.Sail:
                    Furl(ref t, k, end.Z / end.Y);
                    Deepen(ref t, Mix(0.45f, 1f, s.Set) * Math.Max(0.05f, s.Fill));
                    break;
                case ShipBone.Boom:
                {
                    // About its mast, which may lean.
                    float rake = Rake(c, p);
                    t.TurnX(-rake);
                    t.TurnY(s.Boom + 0.03f * MathF.Sin(time * 1.3f + id));
                    t.TurnX(rake);
                    break;
                }
                case ShipBone.Gaff:
                {
                    float slope = (c.Joint[p].Z - c.Joint[up].Z) / (c.Joint[p].Y - c.Joint[up].Y), drop = rest * (c.Joint[p].Y - c.Joint[up].Y - 2f * ShipVoxel);
                    o -= turn[up].Of(0f, drop, drop * slope);
                    // Down along the boom, no longer peaked up.
                    t.TurnX(-rest * MathF.Atan2(end.Y, -end.Z));
                    // It sags off to leeward more than the boom does.
                    t.TurnY(0.14f * s.Belly * s.Set * -1f);
                    break;
                }
                case ShipBone.LugSail:
                case ShipBone.Jib:
                    if (c.End[p].X > 0f != s.Belly >= 0f) { gone[p] = true; break; }
                    if (c.Kind[p] == ShipBone.Jib && s.Set < 0.02f) { gone[p] = true; break; }
                    Furl(ref t, k, end.Z / end.Y);
                    Widen(ref t, Mix(0.6f, 1f, s.Set) * Math.Max(0.06f, MathF.Abs(s.Belly)));
                    break;
                case ShipBone.Cloth:
                    if (c.Kind[up] != ShipBone.Cloth)
                    {
                        // From its hoist: down the wind, whatever carries it, and hanging when there is little.
                        t.TurnY(s.Flag + 0.12f * MathF.Sin(time * 2.1f + id + p));
                        t.TurnX(-0.45f * s.Droop + 0.05f * MathF.Sin(time * 3.1f + p));
                    }
                    else
                    {
                        // A wave running out along it.
                        float lively = 0.12f + 0.24f * (1f - Math.Min(1f, s.Droop));
                        t.TurnY(lively * MathF.Sin(time * 8.5f - 1.35f * p + id));
                        t.TurnX(-0.4f * s.Droop + 0.4f * lively * MathF.Sin(time * 6.1f - 1.1f * p));
                    }
                    break;
                case ShipBone.Gun:
                    o -= turn[up].Of(0f, 0f, Kicked(m.Since * (heavy ? Paced(m.Period, 6f) : 1f), heavy));
                    break;
                case ShipBone.Ball:
                    gone[p] = true;
                    break;
                case ShipBone.Net:
                {
                    var (swing, length) = NetAt(s.Net, m.AtWork, time);
                    t.TurnZ(swing);
                    Shorten(ref t, length);
                    break;
                }
                case ShipBone.Catch:
                {
                    // In it from when it starts coming up until it is over the rail, one or two getting away.
                    if (!m.AtWork || dead >= 0f || s.Net < NetUp - 0.9f || Chance(id * 7 + s.Casts, 90 + p) < 0.25f) { gone[p] = true; break; }
                    // As big as it is, however far the net is let down, throwing itself about.
                    t = M3.Identity;
                    float flap = MathF.Sin(time * 17f + p * 2.1f) * Math.Max(0f, MathF.Sin(time * 2.3f + p * 1.7f));
                    t.TurnY(0.5f * flap);
                    t.TurnX(0.35f * flap);
                    break;
                }
            }
            turn[p] = t;
            at[p] = o;
        }
    }

    /// <summary>Stretches what <paramref name="t"/> turns ahead, and across.</summary>
    private static void Deepen(ref M3 t, float k) => (t.Xz, t.Yz, t.Zz) = (t.Xz * k, t.Yz * k, t.Zz * k);
    private static void Widen(ref M3 t, float k) => (t.Xx, t.Yx, t.Zx) = (t.Xx * k, t.Yx * k, t.Zx * k);

    /// <summary>One of a ship's file voxels in metres.</summary>
    private const float ShipVoxel = ChunkMesher.BlockSize / 16f;

    /// <summary>How far aft (radians) the mast that boom <paramref name="p"/> swings about leans: its gaff is up the mast from it.</summary>
    private static float Rake(ShipParts c, int p)
    {
        for (int g = p + 1; g < c.Kind.Length; g++)
            if (c.Above[g] == p && c.Kind[g] == ShipBone.Gaff) return MathF.Atan2(c.Joint[p].Z - c.Joint[g].Z, c.Joint[g].Y - c.Joint[p].Y);
        return 0f;
    }

    /// <summary>How far out over the side a net swings from hanging down it (radians), and how much of it is over (0..1), <paramref name="t"/> seconds into a cast.</summary>
    private static (float Swing, float Length) NetAt(float t, bool working, float time)
    {
        if (!working) return (0.04f + 0.03f * MathF.Sin(time * 1.2f), 0.75f);
        if (t < NetThrown)
        {
            // Gathered up, swung back over the rail ...
            float u = Ease(t / NetThrown);
            return (Mix(0.1f, -0.35f, u), Mix(0.55f, 0.4f, u));
        }
        if (t < NetDown)
        {
            // ... and flung out, spreading as it flies and falls.
            float u = (t - NetThrown) / (NetDown - NetThrown);
            return (u < 0.4f ? Mix(-0.35f, 1.7f, Ease(u / 0.4f)) : Mix(1.7f, 0.35f, (u - 0.4f) / 0.6f * ((u - 0.4f) / 0.6f)), Mix(0.4f, 1.5f, Math.Min(1f, u * 2f)));
        }
        if (t < NetUp - 0.9f) return (0.3f + 0.08f * MathF.Sin(t * 5f), 1.55f + 0.1f * MathF.Sin(t * 3f));
        // Hauled in hand over hand.
        float h = Ratchet(Math.Clamp((t - NetUp + 0.9f) / (NetEvery - NetUp + 0.4f), 0f, 1f), 5);
        return (Mix(0.3f, 0.1f, h) + 0.05f * MathF.Sin(t * 9f) * (1f - h), Mix(1.55f, 0.55f, h));
    }

    // ---- Its crew ------------------------------------------------------------------------------------------------

    /// <summary>Where a point as modelled on part <paramref name="p"/> of a ship is now, in the ship's frame.</summary>
    private static Vector3 On(ShipParts c, Span<M3> turn, Span<Vector3> at, int p, Vector3 point) => at[p] + turn[p].Of(point - c.Joint[p]);

    private static int PartOf(ShipParts c, ShipBone kind) => Math.Max(0, Array.IndexOf(c.Kind, kind));

    /// <summary>
    /// Steps and draws a ship's crew, the ship itself at <paramref name="where"/> turned by <paramref name="root"/> and floating
    /// (or having floated) at <paramref name="pos"/>. Gives back where the ball one of them carries is, in the ship's frame, if one does.
    /// </summary>
    private Vector3? AddHands(ShipParts c, ShipState s, Span<M3> turn, Span<Vector3> at, Vector3 pos, Vector3 where, M3 root, M3 heading, float yaw, Color team,
        in Motion m, float distanceSquared, float time, int id, bool fresh, bool again, float dt, float dead)
    {
        if (!Crews || m.Crew == null || CrewModel(m.Crew) is not { } model) return null;
        int count = c.Posts.Length;
        if (s.Crew.Length != count) (s.Crew, fresh) = (new CrewState[count], true);
        if (dead >= 0f)
        {
            Abandon(c, s, turn, at, model, pos, where, root, heading, yaw, team, in m, distanceSquared, time, id, dt, dead);
            return null;
        }
        Vector3? ball = null;
        for (int k = 0; k < count; k++)
        {
            ref var one = ref s.Crew[k];
            var place = PostOf(c, s, turn, at, in m, time, id, k, out bool carries);
            if (fresh) Settle(ref one, in place);
            else if (!again) StepCrew(ref one, in place, dt);
            _handsNow++;
            if (fresh || !one.Met) one.Was = one.At;
            if (!again && dt > 0f)
            {
                var went = one.At - one.Was;
                went.Y = 0f;
                one.Speed = fresh ? 0f : Mathf.Lerp(one.Speed, Math.Min(3f, went.Length() / dt), 1f - MathF.Exp(-12f * dt));
            }
            (one.Was, one.Met) = (one.At, true);
            var feet = where + root.Of(one.At);
            var mo = new Motion
            {
                Since = 100f, Finisher = -1, Speed = one.Speed, Stride = Mathf.SmoothStep(0.04f, 0.3f, one.Speed),
                Hold0 = one.Hold0, Hold1 = one.Hold1, Held0 = where + root.Of(one.Hand0), Held1 = where + root.Of(one.Hand1),
                Stoop = one.Stoop, Crouch = one.Crouch, Shift = one.Shift, Wash = m.Wash,
            };
            if (m.Flinch > 0f) (mo.Flinch, mo.FlinchX, mo.FlinchZ) = (0.5f * m.Flinch, m.FlinchX, m.FlinchZ);
            if (!Add(model, feet, distanceSquared, yaw + one.Yaw, team, in mo, time, With(id, k))) FarCrew.Add((m.Crew, feet, yaw + one.Yaw));
            if (carries && one.Hold0 > 0.6f) ball = (one.Hand0 + one.Hand1) / 2f;
        }
        return ball;
    }

    /// <summary>The crew of a ship going down: thrown off its deck as it heels, into the water, where some swim for a while.</summary>
    private void Abandon(ShipParts c, ShipState s, Span<M3> turn, Span<Vector3> at, string model, Vector3 pos, Vector3 where, M3 root, M3 heading, float yaw, Color team, in Motion m,
        float distanceSquared, float time, int id, float dt, float dead)
    {
        int count = s.Crew.Length;
        if (s.Thrown.Length != count)
        {
            s.Thrown = new Overboard[count];
            for (int k = 0; k < count; k++) s.Thrown[k] = new Overboard { Off = 0.35f + 0.45f * k + 0.5f * Chance(id, 30 + k), Swims = SwimsFor(id, k) };
        }
        float low = Chance(id, 5) < 0.5f ? 1f : -1f;
        for (int k = 0; k < count; k++)
        {
            ref var one = ref s.Crew[k];
            ref var b = ref s.Thrown[k];
            if (!one.Met) continue;
            _handsNow++;
            var mo = new Motion { Since = 100f, Finisher = -1, Wash = m.Wash };
            // One up a mast clings to it as it goes over, and is shaken off when it is well down.
            var (_, stands, _, _, on) = c.Posts[k];
            bool aloft = stands.Y > c.Deck + 1f;
            if (aloft && !b.Gone)
            {
                one.At = On(c, turn, at, on, stands);
                b.Off = one.At.Y < 0.62f * stands.Y || dead > 4f ? dead : dead + 1f;
            }
            var feet = where + root.Of(one.At);
            float face = yaw + one.Yaw;
            if (!b.Gone)
            {
                // Staggering on the deck as it goes from under them.
                (mo.Flinch, mo.FlinchX, mo.FlinchZ) = (0.75f + 0.2f * MathF.Sin(time * 9f + k), low, 0.4f * MathF.Sin(time * 5f + k));
                mo.Crouch = 0.3f;
                if (aloft)
                {
                    (mo.Hold0, mo.Hold1) = (1f, 1f);
                    mo.Held0 = where + root.Of(On(c, turn, at, on, Clung(c, on, stands, 0.62f)));
                    mo.Held1 = where + root.Of(On(c, turn, at, on, Clung(c, on, stands, 0.8f)));
                }
                if (dead >= b.Off)
                {
                    b.Gone = true;
                    b.From = feet;
                    b.Fly = heading.Of(low * (1.1f + 1.1f * Chance(id, 60 + k)) - 0.25f * one.At.X, 1.5f + 0.9f * Chance(id, 70 + k), 1.6f * (Chance(id, 75 + k) - 0.5f));
                    // Off a falling mast with the speed it had.
                    if (aloft && dt > 0f) b.Fly = (0.8f * (feet - one.Was) / dt).LimitLength(5f) + new Vector3(0f, 0.6f, 0f);
                    _overboard++;
                }
                if (aloft) one.Was = feet;
            }
            else if (!Overside(in b, dead - b.Off, pos.Y, With(id, k), ref mo, out feet, out face)) continue;
            Add(model, feet, distanceSquared, face, team, in mo, time, With(id, k));
        }
    }

    /// <summary>Where on its mast one standing at <paramref name="stands"/> takes hold, <paramref name="up"/> metres over their feet.</summary>
    private static Vector3 Clung(ShipParts c, int mast, Vector3 stands, float up)
    {
        float y = stands.Y + up, share = (y - c.Joint[mast].Y) / Math.Max(0.1f, c.End[mast].Y - c.Joint[mast].Y);
        return c.Joint[mast].Lerp(c.End[mast], share) with { Y = y };
    }

    /// <summary>How long (seconds) one thrown into the water swims before going under; some never do.</summary>
    private static float SwimsFor(int id, int k) => Chance(id, 40 + k) < 0.45f ? 0f : 1.6f + 3f * Chance(id, 50 + k);

    /// <summary>
    /// Where one thrown overboard is <paramref name="t"/> seconds after leaving the deck, the water at <paramref name="surface"/>
    /// (metres), and what they do there (<paramref name="mo"/>): flung through the air, under with a splash, and up again
    /// to swim for it as long as they can. False once they are gone.
    /// </summary>
    private bool Overside(in Overboard b, float t, float surface, int id, ref Motion mo, out Vector3 feet, out float face)
    {
        const float fall = 7.5f, deep = 0.95f;
        face = MathF.Atan2(b.Fly.X, b.Fly.Z);
        float lands = (b.Fly.Y + MathF.Sqrt(Math.Max(0f, b.Fly.Y * b.Fly.Y + 2f * fall * (b.From.Y - surface + 0.35f)))) / fall;
        if (t < lands)
        {
            feet = b.From + b.Fly * t + new Vector3(0f, -0.5f * fall * t * t, 0f);
            if (Chance(id, 80) < 0.5f) mo.Tumble = Math.Clamp(0.05f + 0.9f * t / lands, 0f, 0.95f);
            else (mo.Flinch, mo.FlinchZ, mo.Flourish) = (1f, -1f, 0.6f);
            return true;
        }
        var way = new Vector3(b.Fly.X, 0f, b.Fly.Z);
        feet = b.From + way * lands;
        if (t - _delta < lands) Plunges.Add((feet with { Y = surface }, 0.9f));
        t -= lands;
        // Under, up again, and away as far as they get.
        float swims = Math.Min(t, b.Swims), gone = t - b.Swims - 0.35f;
        if (way.LengthSquared() > 1e-6f) feet += way.Normalized() * (0.42f * swims + 0.3f * (1f - MathF.Exp(-3f * t)));
        feet.Y = surface - deep - 0.55f * MathF.Exp(-3.5f * t);
        (mo.Water, mo.Swim, mo.Speed, mo.Stride) = (deep, 1f, 0.42f, 1f);
        if (gone > 0f)
        {
            mo.Death = new Death(gone, true, false, false);
            feet.Y -= 0.3f * gone;
        }
        return gone < 4f;
    }

    /// <summary>
    /// Draws one who was aboard a boat, struck down on its deck or gone down with it, going over the side: they stood at
    /// <paramref name="from"/> (metres), the water is at <paramref name="surface"/>, <paramref name="away"/> is the way off
    /// the deck, <paramref name="since"/> the seconds since, and <paramref name="alive"/> whether they can swim for it.
    /// Gives back where they are; false if they are too far off to be drawn in detail.
    /// </summary>
    public bool AddOverboard(string model, Vector3 from, float surface, Vector3 away, bool alive, float distanceSquared, float yaw, Color team, in Motion m, float time, int id, float since, out Vector3 feet)
    {
        var b = new Overboard
        {
            Off = alive ? 0.2f + 1.1f * Chance(id, 30) : 0.22f, Swims = alive ? SwimsFor(id, 0) : 0f, From = from,
            Fly = away * (0.9f + 0.9f * Chance(id, 60)) + new Vector3(0f, (alive ? 1.4f : 0.7f) + 0.8f * Chance(id, 70), 0f),
        };
        var mo = m;
        (mo.Death, mo.Fight, mo.Hold0, mo.Hold1) = (null, 0f, 0f, 0f);
        feet = from;
        float t = since - b.Off, face = yaw;
        if (t < 0f) (mo.Flinch, mo.FlinchX, mo.FlinchZ) = (1f, away.X * MathF.Cos(yaw) - away.Z * MathF.Sin(yaw), away.X * MathF.Sin(yaw) + away.Z * MathF.Cos(yaw));
        else
        {
            if (t - _delta < 0f) _overboard++;
            if (!Overside(in b, t, surface, id, ref mo, out feet, out face)) return true;
        }
        return Add(model, feet, distanceSquared, face, team, in mo, time, id);
    }

    /// <summary>
    /// Where the one at post <paramref name="k"/> of ship <paramref name="c"/> should be and what its hands should be at, by what
    /// the ship is doing; <paramref name="carries"/> if that is carrying a ball.
    /// </summary>
    private static CrewPlace PostOf(ShipParts c, ShipState s, Span<M3> turn, Span<Vector3> at, in Motion m, float time, int id, int k, out bool carries)
    {
        carries = false;
        var (post, stands, facing, hold, on) = c.Posts[k];
        var place = new CrewPlace { At = On(c, turn, at, on, stands), Yaw = facing };
        const float v = ShipVoxel;
        switch (post)
        {
            case ShipPost.Helm:
            {
                int wheel = Array.IndexOf(c.Kind, ShipBone.Wheel);
                if (wheel >= 0)
                {
                    // Hand over hand round the rim as it turns: each holds a spoke as far as it goes and reaches for the next.
                    float r = c.End[wheel].Y - c.Joint[wheel].Y, over = -7f * s.Rudder;
                    var hub = at[wheel];
                    Vector3 Rim(float a) => hub + new Vector3(MathF.Sin(a) * r, MathF.Cos(a) * r, -0.02f);
                    place.Take(Rim(-1.05f + Mathf.Wrap(over, -0.42f, 0.42f)), Rim(1.05f + Mathf.Wrap(over + 0.42f, -0.42f, 0.42f)));
                    place.Stoop = 0.1f + 0.1f * MathF.Abs(s.Rudder);
                    place.At.X += 0.1f * s.Rudder;
                }
                else
                {
                    int rudder = PartOf(c, ShipBone.Rudder);
                    var tiller = On(c, turn, at, rudder, hold);
                    (place.Hand1, place.Hold1) = (tiller, 1f);
                    // His weight goes with it.
                    place.At.X += 0.35f * (tiller.X - hold.X);
                    place.Stoop = 0.12f + 0.15f * MathF.Abs(s.Rudder);
                    place.Yaw += 0.12f * MathF.Sin(time * 0.3f + id);
                }
                break;
            }
            case ShipPost.Halyard:
            {
                float side = MathF.Cos(facing);
                if (s.Setting || s.Letting)
                {
                    // Hand over hand down the rope, their whole weight on it; paying it out, the other way.
                    float ph = s.Haul + k * 1.9f, a = MathF.Sin(ph), b = MathF.Sin(ph + MathF.PI);
                    place.Take(hold + new Vector3(-0.02f * side, 0.17f * a, 0f), hold + new Vector3(0.02f * side, 0.17f * b, 0f));
                    place.Stoop = 0.16f - 0.2f * MathF.Abs(a);
                    place.Crouch = 0.12f + 0.3f * MathF.Abs(a);
                    place.Shift = -0.05f;
                }
                else
                {
                    // Standing by it, a hand on the rope.
                    place.Yaw += 0.5f * MathF.Sin(0.21f * time + id + k);
                    (place.Hand1, place.Hold1) = (hold - new Vector3(0f, 5f * v, 0f), 0.9f);
                }
                break;
            }
            case ShipPost.Lookout:
            {
                float look = 1.1f * MathF.Sin(0.27f * time + id) + 0.5f * MathF.Sin(0.71f * time + 2f * id);
                place.Yaw += look;
                var turned = M3.Heading(place.Yaw);
                // A hand up against the light, now and then.
                if (MathF.Sin(0.33f * time + 1.3f * id) > -0.2f)
                {
                    (place.Hand1, place.Hold1) = (place.At + turned.Of(1.5f * v, 28.5f * v, 5.5f * v), 1f);
                    place.Stoop = 0.12f;
                }
                break;
            }
            case ShipPost.Gunner:
            {
                int gun = PartOf(c, ShipBone.Gun);
                if (Heavy(c)) return Bombardier(c, turn, at, gun, in m, place);
                // At the breech of a swivel gun, or a crossbow on its post: laying it, rocked by the shot.
                var breech = On(c, turn, at, gun, hold);
                place.Take(breech + new Vector3(-2.2f * v, 0f, 0f), breech + new Vector3(2.2f * v, 0f, 0f), 1f);
                place.Stoop = 0.22f + 0.1f * m.Fight;
                place.Crouch = 0.1f + 0.12f * m.Fight;
                place.Shift = -0.06f * MathF.Exp(-6f * m.Since);
                break;
            }
            case ShipPost.Loader:
                return Loader(c, s, turn, at, in m, place, hold, out carries);
            case ShipPost.Net:
                return Netter(c, s, turn, at, in m, place, hold, time);
        }
        return place;
    }

    /// <summary>The one behind the bombard: ducks from its blast, heaves it forward again, and puts the match to it.</summary>
    private static CrewPlace Bombardier(ShipParts c, Span<M3> turn, Span<Vector3> at, int gun, in Motion m, CrewPlace place)
    {
        const float v = ShipVoxel;
        float t = m.Since * Paced(m.Period, 6f);
        if (t < DuckTo)
        {
            // Hands over the ears.
            Cover(ref place, t);
            return place;
        }
        if (t is > HeaveFrom - 0.55f and < HeaveTo + 0.2f)
        {
            // Shoulder to it: the breech goes away before the hands.
            var breech = On(c, turn, at, gun, c.Joint[gun]);
            float heave = Mathf.PosMod((t - HeaveFrom) / (HeaveTo - HeaveFrom) * Heaves, 1f), pull = t > HeaveFrom && t < HeaveTo ? Ease(Math.Min(1f, heave / PullShare)) : 0f;
            place.At = new Vector3(breech.X, place.At.Y, breech.Z - 17f * v);
            place.Take(breech + new Vector3(-5f * v, 2f * v, -4f * v), breech + new Vector3(5f * v, 2f * v, -4f * v));
            (place.Stoop, place.Crouch, place.Shift) = (Mix(0.45f, 0.75f, pull), Mix(0.45f, 0.2f, pull), Mix(-3f, 4f, pull) * v);
            return place;
        }
        if (m.Fight > 0.5f && m.Until > 0f && m.Until < 0.9f)
        {
            // The match, at arm's length onto the touch hole, leaning away from it.
            float down = Ease(1f - Math.Clamp((m.Until - 0.05f) / 0.5f, 0f, 1f));
            var hole = On(c, turn, at, gun, c.Joint[gun] + new Vector3(-1f * v, 10f * v, 5f * v));
            (place.Hand1, place.Hold1) = (place.At + new Vector3(4f * v, 34f * v, 9f * v), 1f);
            place.Hand1 = place.Hand1.Lerp(hole, down);
            place.Stoop = 0.3f * down;
            place.Shift = -3f * v * down;
        }
        return place;
    }

    /// <summary>Ducked down, both hands over the ears, <paramref name="t"/> seconds after a shot.</summary>
    private static void Cover(ref CrewPlace place, float t)
    {
        const float v = ShipVoxel;
        float duck = t < DuckTo - 0.3f ? 1f : Math.Max(0f, (DuckTo - t) / 0.3f);
        var facing = M3.Heading(place.Yaw);
        float low = 9f * v * duck;
        place.Take(place.At + facing.Of(-4.5f * v, 27f * v - low, 5f * v * duck), place.At + facing.Of(4.5f * v, 27f * v - low, 5f * v * duck), duck);
        place.Stoop = 0.5f * duck;
        place.Crouch = 0.6f * duck;
    }

    /// <summary>The one who sees to the bombard's balls: from the pile to the muzzle, in, and then a shoulder to the gun.</summary>
    private static CrewPlace Loader(ShipParts c, ShipState s, Span<M3> turn, Span<Vector3> at, in Motion m, CrewPlace place, Vector3 pile, out bool carries)
    {
        carries = false;
        const float v = ShipVoxel;
        float t = m.Since * Paced(m.Period, 6f);
        int gun = PartOf(c, ShipBone.Gun);
        var grip = new Vector3(4.6f * v, 0f, 0f);
        if (t < DuckTo)
        {
            Cover(ref place, t);
            return place;
        }
        if (t < BallUp)
        {
            // Down over the pile for the next one.
            place.Take(pile - grip, pile + grip);
            (place.Stoop, place.Crouch) = (0.6f, 0.45f);
            return place;
        }
        // The ball goes in at the mouth of the gun, thrown back as it is.
        var mouth = On(c, turn, at, gun, c.End[gun]);
        float beside = MathF.Sign(place.At.X - mouth.X);
        if (t < BallIn + 0.25f)
        {
            carries = t < BallIn;
            float up = Ease(Math.Clamp((t - BallUp) / 0.4f, 0f, 1f)), in_ = Ease(Math.Clamp((t - BallAt) / (BallIn - BallAt), 0f, 1f));
            var stand = new Vector3(mouth.X + beside * 17f * v, place.At.Y, mouth.Z + 1f * v);
            place.At = t < BallUp + 0.25f ? place.At : stand;
            place.Yaw = t < BallUp + 0.25f ? 0f : -beside * MathF.PI / 2f;
            // Held against the belly, wherever along the way that is.
            var facing = M3.Heading(s.Crew.Length > 0 ? s.Crew[^1].Yaw : place.Yaw);
            var body = s.Crew.Length > 0 && s.Crew[^1].Met ? s.Crew[^1].At : place.At;
            var held = pile.Lerp(body + facing.Of(0f, 14f * v, 8.5f * v), up).Lerp(mouth + new Vector3(0f, 0f, 1f * v), in_);
            held.Y += 5f * v * MathF.Sin(MathF.PI * in_);
            var wide = facing.Of(grip);
            place.Take(held - wide, held + wide, carries ? 1f : 0f);
            (place.Stoop, place.Crouch, place.Shift) = (Mix(0.55f * (1f - up) - 0.1f * up, 0.45f, in_), 0.4f * (1f - up) + 0.1f, 4f * v * in_);
            return place;
        }
        if (t < HeaveTo + 0.2f)
        {
            // Beside the barrel, heaving at its iron bands.
            var band = On(c, turn, at, gun, c.Joint[gun] + new Vector3(beside * 8.5f * v, 2f * v, 40f * v));
            float heave = Mathf.PosMod((t - HeaveFrom) / (HeaveTo - HeaveFrom) * Heaves, 1f), pull = t > HeaveFrom && t < HeaveTo ? Ease(Math.Min(1f, heave / PullShare)) : 0f;
            place.At = new Vector3(band.X + beside * 8f * v, place.At.Y, band.Z - 13f * v);
            place.Yaw = -0.25f * beside;
            place.Take(band + new Vector3(0f, 1f * v, -3f * v), band + new Vector3(beside * 2f * v, 3f * v, 1f * v));
            (place.Stoop, place.Crouch, place.Shift) = (Mix(0.35f, 0.6f, pull), Mix(0.45f, 0.2f, pull), Mix(-3f, 4f, pull) * v);
        }
        return place;
    }

    /// <summary>The fisher at the net: gathers it up, flings it out over the side and hauls it in again; with the boat under way, a hand on the rail.</summary>
    private static CrewPlace Netter(ShipParts c, ShipState s, Span<M3> turn, Span<Vector3> at, in Motion m, CrewPlace place, Vector3 rail, float time)
    {
        const float v = ShipVoxel;
        var along = new Vector3(0f, 0f, 5f * v);
        // Facing over the side, -x of its own is ahead.
        if (!m.AtWork)
        {
            place.Take(rail + along, rail - along, 0.9f);
            place.Stoop = 0.3f;
            place.Yaw += 0.3f * MathF.Sin(time * 0.4f);
            return place;
        }
        float t = s.Net;
        if (t < NetThrown)
        {
            // Gathering it in both arms, turning away with it for the throw.
            float u = Ease(t / NetThrown);
            var held = rail.Lerp(place.At + new Vector3(3f * v, 19f * v, -7f * v), u);
            place.Take(held + 0.7f * along, held - 0.7f * along);
            place.Yaw += 0.7f * u;
            (place.Stoop, place.Crouch, place.Shift) = (0.45f * (1f - u), 0.25f * u, -3f * v * u);
        }
        else if (t < NetDown + 0.2f)
        {
            // Both arms flung out after it.
            float u = Ease(Math.Clamp((t - NetThrown) / 0.28f, 0f, 1f)), after = Math.Clamp((t - NetThrown - 0.35f) / 0.4f, 0f, 1f);
            var held = (place.At + new Vector3(3f * v, 19f * v, -7f * v)).Lerp(rail + new Vector3(9f * v, 15f * v, 0f), u).Lerp(rail + new Vector3(3f * v, 3f * v, 0f), after);
            place.Take(held + along, held - along);
            place.Yaw += 0.7f * (1f - u);
            (place.Stoop, place.Crouch, place.Shift) = (0.35f * u, 0.12f, 4f * v * u);
        }
        else if (t < NetUp - 0.9f)
        {
            // Waiting on it, bent over the rail, a tug now and then.
            float tug = Math.Max(0f, MathF.Sin(t * 3.4f));
            place.Take(rail + along + Vector3.Up * (2f * v * tug), rail - along);
            place.Stoop = 0.55f - 0.12f * tug;
        }
        else
        {
            // Hand over hand, leaning back on each pull.
            float x = (t - NetUp + 0.9f) / (NetEvery - NetUp + 0.4f) * 5f, a = MathF.Sin(x * MathF.PI), b = -a;
            var in_ = new Vector3(-5f * v, 5f * v, 0f);
            place.Take(rail + along + in_ * (0.5f + 0.5f * a), rail - along + in_ * (0.5f + 0.5f * b));
            (place.Stoop, place.Crouch, place.Shift) = (0.4f - 0.3f * MathF.Abs(a), 0.15f + 0.2f * MathF.Abs(a), -4f * v * MathF.Abs(a));
        }
        return place;
    }
}
