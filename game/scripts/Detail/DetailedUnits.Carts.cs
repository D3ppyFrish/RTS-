using System;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// How goods go by cart and on the backs of beasts. A cart is a machine (see <see cref="MachineParts"/>) that an ox
/// draws: the ox is a beast on its own bones, the ends of its yoke hold up the cart's shafts, and the cart follows them,
/// so it nods along with the ox's step, swings after it round a corner and tips with the ground between the two. What
/// it carries lies in its bed: logs, a heap of stone or ore, sacks and a barrel, half of it for half a load, dropped in
/// piece by piece as it is taken on and shot out as it is brought down. A mule and a pony have it roped on a pack frame.
///
/// Somebody leads every ox, mule and pony: one of its owner's own people, walking at its head with its rope in hand,
/// going round it as it turns, and standing by it with a hand on the rope while it waits. Like a siege engine's crew
/// (see <see cref="AddCrew"/>) they are a look only and nothing apart from the beast: the rules have the one unit.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>What a cart carries, by how it lies in the bed (scripts/restyle/machines.py's cart has two parts for each, in this order).</summary>
    public enum Cargo { None, Logs, Stone, Sacks }

    /// <summary>The model that draws a cart.</summary>
    private const string Ox = "ox";

    /// <summary>
    /// How far ahead of a cart's axle (metres) the unit's own place is, and how far ahead of that its ox stands: the unit
    /// is in the middle of the two of them, so they turn about where it is.
    /// </summary>
    private static readonly float CartBehind = 37f * Sculpt.UnitSize, OxAhead = 32f * Sculpt.UnitSize;

    /// <summary>The middle of the ox's yoke in the ox's own frame, and of the shafts' ends in the cart's (as the models are made).</summary>
    private static readonly Vector3 Yoke = U(0f, 46.5f, 9f), Hitch = U(0f, 46.5f, 78f);

    /// <summary>How long (seconds) a piece of a cart's load takes to fall into its bed, from how high (metres).</summary>
    private const float LandSeconds = 0.3f, DropFrom = 0.4f;

    // What they were seen doing (for scripted tests).
    private int _cartsNow, _carts, _leadersNow, _leaders, _ropesNow, _ropes, _packsNow, _packs, _loadsDropped, _loadsShot;

    /// <summary>
    /// For scripted tests: the carts drawn in the last frame behind their oxen, the beasts with goods on their backs, those
    /// who led a beast and the ropes they led it by; and since the start the pieces of a load dropped into a cart or onto a
    /// back, and those gone out of one or off it.
    /// </summary>
    public string DescribeCarts() => $"ox_carts={_carts} packs_on={_packs} beast_leaders={_leaders} lead_ropes={_ropes} loads_dropped={_loadsDropped} loads_shot={_loadsShot}";

    private void BeginCarts()
    {
        (_carts, _packs, _leaders, _ropes) = (_cartsNow, _packsNow, _leadersNow, _ropesNow);
        _cartsNow = _packsNow = _leadersNow = _ropesNow = 0;
    }

    /// <summary>Who one that is no unit of the rules' is to <see cref="Add"/>: the <paramref name="place"/>th (0..7) of those with unit <paramref name="id"/>.</summary>
    private static int With(int id, int place) => -1_000_000_000 + id * 8 + place;

    /// <summary>The places among those with a unit (see <see cref="With"/>) of a cart's ox and of whoever leads a beast.</summary>
    private const int OxPlace = 7, LeadPlace = 6;

    /// <summary>
    /// Draws the ox of cart <paramref name="c"/> and brings <paramref name="pos"/> and <paramref name="yaw"/> from the unit's to
    /// the cart's: its axle at the length of its shafts behind the ox's yoke, on the ground there.
    /// </summary>
    private void DrawnByOx(Machine c, MachineState s, ref Vector3 pos, ref float yaw, Color team, in Motion m, float distanceSquared, float time, int id, bool fresh, float dt)
    {
        _cartsNow++;
        var root = M3.Heading(yaw);
        float height = pos.Y, level = Ground?.Invoke(pos) ?? 0f;
        Vector3 On(Vector3 at)
        {
            at.Y = height + (Ground != null ? Math.Clamp(Ground(new Vector3(at.X, height, at.Z)) - level, -0.8f, 0.8f) : 0f);
            return at;
        }
        // The ox goes into a turn a little ahead of the cart.
        float turning = fresh || dt <= 0f ? 0f : Math.Clamp(Mathf.Wrap(yaw - s.TurnedFrom, -MathF.PI, MathF.PI) / dt * 0.16f, -0.24f, 0.24f);
        if (dt > 0f || fresh) (s.TurnedFrom, s.Lead) = (yaw, fresh ? 0f : Mathf.Lerp(s.Lead, turning, 1f - MathF.Exp(-6f * dt)));
        var ox = m;
        (ox.Fight, ox.Until, ox.Since, ox.Cargo) = (0f, 0f, 100f, Cargo.None);
        int oxId = With(id, OxPlace);
        Add(Ox, On(pos + root.Of(0f, 0f, OxAhead)), distanceSquared, yaw + s.Lead, team, in ox, time, oxId);

        if (m.Death != null && !fresh)
        {
            // Its ox down, it stays where it stood.
            (pos, yaw) = (s.CartAt, s.CartYaw);
            return;
        }
        var behind = pos - root.Of(0f, 0f, CartBehind);
        var yoke = _puppets.TryGetValue(oxId, out var beast) && beast.Frame == _frameNo && m.Death == null ? beast.Yoke : behind + root.Of(Hitch);
        var along = yoke - behind;
        yaw = MathF.Atan2(along.X, along.Z);
        var back = yoke - M3.Heading(yaw).Of(0f, 0f, Hitch.Z);
        pos = On(back);
        // Its shafts are as high as the yoke holds them.
        s.Pitch = MathF.Asin(Math.Clamp((Hitch.Y - c.Joint[0].Y - (yoke.Y - pos.Y - c.Joint[0].Y)) / Hitch.Z, -0.5f, 0.5f));
        (s.CartAt, s.CartYaw) = (pos, yaw);
    }

    /// <summary>
    /// Steps what lies in cart <paramref name="c"/>'s bed: the pieces of <see cref="Motion.Cargo"/> that
    /// <see cref="Motion.Load"/> comes to fall in one after the other, the rest go.
    /// </summary>
    private void StepLoad(Machine c, MachineState s, in Motion m, bool fresh, float dt)
    {
        if (s.Laid.Length != c.Loads.Length) (s.Laid, fresh) = (new float[c.Loads.Length], true);
        // One struck down goes with what it had.
        if (m.Death != null) return;
        if (m.Cargo != Cargo.None) s.LoadColor = m.LoadColor;
        for (int k = 0; k < s.Laid.Length; k++)
        {
            bool there = (int)m.Cargo == k / 2 + 1 && m.Load > (k % 2 == 0 ? 0f : 0.5f);
            float was = s.Laid[k];
            if (fresh) s.Laid[k] = there ? 1f : 0f;
            // The upper half lands on the lower.
            else if (there && (k % 2 == 0 || s.Laid[k - 1] > 0.6f)) s.Laid[k] = Math.Min(1f, was + dt / LandSeconds);
            else if (!there) s.Laid[k] = Math.Max(0f, was - dt / 0.16f);
            if (fresh) continue;
            if (was < 1f && s.Laid[k] >= 1f) _loadsDropped++;
            if (was > 0f && s.Laid[k] <= 0f) _loadsShot++;
        }
    }

    /// <summary>How piece <paramref name="k"/> of a load <paramref name="laid"/> (0..1) of the way in lies: up over the bed and still falling, or squashed a little as it lands.</summary>
    private static void Lay(float laid, ref M3 turn, ref Vector3 at)
    {
        if (laid >= 1f) return;
        float fall = 1f - laid * laid;
        at.Y += DropFrom * fall;
        turn.TurnX(0.25f * fall);
        // There at once, but grown out of nothing over its first moments, so it does not wink into the air.
        float grown = Math.Min(1f, 0.35f + laid * 4f);
        turn = M3.Cols(turn.Of(new Vector3(grown, 0f, 0f)), turn.Of(new Vector3(0f, grown, 0f)), turn.Of(new Vector3(0f, 0f, grown)));
    }

    /// <summary>The model of what is roped on a beast's back (scripts/restyle/machines.py's pack, a part for each kind of <see cref="Cargo"/>).</summary>
    private const string PackModel = "pack";

    /// <summary>What a beast has on its back, as last drawn: what it is, in what colour, and how far on it is (0..1).</summary>
    private sealed class PackState
    {
        public Cargo Cargo;
        public Color Color;
        public float Laid;
        public int Frame = -10;
    }

    /// <summary>
    /// Steps and draws the pack on the back of the beast just drawn as <paramref name="puppet"/>: dropped on as it is taken
    /// up and gone as it is handed over, and in between part of its back.
    /// </summary>
    private void AddPack(Puppet puppet, Color team, in Motion m, float distanceSquared)
    {
        if (!Sculpted.Machines || RigOf(PackModel) is not { Machine: { } c } rig || LevelAt(rig, distanceSquared) is not { Skinned: true } level) return;
        var s = puppet.Pack ??= new PackState();
        bool fresh = s.Frame < _frameNo - 1, again = s.Frame == _frameNo;
        s.Frame = _frameNo;
        bool on = m.Cargo != Cargo.None && (s.Cargo == m.Cargo || s.Laid <= 0f || fresh);
        if (on) (s.Cargo, s.Color) = (m.Cargo, m.LoadColor);
        if (m.Death == null && !again)
        {
            float was = s.Laid;
            s.Laid = fresh ? on ? 1f : 0f : on ? Math.Min(1f, was + _delta / LandSeconds) : Math.Max(0f, was - _delta / 0.16f);
            if (!fresh && was < 1f && s.Laid >= 1f) _loadsDropped++;
            if (!fresh && was > 0f && s.Laid <= 0f) _loadsShot++;
        }
        if (s.Laid <= 0f || s.Cargo == Cargo.None) return;
        _packsNow++;
        foreach (int p in stackalloc int[] { 0, c.Loads[(int)s.Cargo - 1] })
        {
            var t = M3.Identity;
            var o = c.Joint[p];
            Lay(s.Laid, ref t, ref o);
            t = puppet.BackTurn.Times(t);
            o = puppet.Back + puppet.BackTurn.Of(o);
            WriteSkinned(level.Parts[p], in t, o, p == 0 ? team : s.Color, Quaternion.Identity);
            if (level.Shadow != null) WriteSkinned(level.Shadow[p], in t, o, p == 0 ? team : s.Color, Quaternion.Identity);
        }
    }

    /// <summary>One who leads a beast, as last drawn: where they stand (in the world), the way they face, how fast they go.</summary>
    private sealed class LeadState
    {
        public Vector3 At, Hand, Stand;
        public float Yaw, Speed, Hold;
        public int Frame = -10;
    }

    /// <summary>Whether a <paramref name="model"/> has people of its owner's with it: a siege engine's crew, or whoever leads a beast of burden.</summary>
    public bool TakesPeople(string model) => model is Ox or "cart" or "caravan" or "pack_pony" || RigOf(model)?.Machine != null;

    /// <summary>
    /// Where whoever leads beast <paramref name="b"/> walks, from its middle: on its left, clear of its shoulder, their hand a
    /// little ahead of its nose.
    /// </summary>
    private static Vector3 LeadStand(Beast b) => new(b.Flank + 11f * Sculpt.UnitSize, 0f, b.Nose.Z + 3f * Sculpt.UnitSize);

    /// <summary>Where whoever leads a beast of <paramref name="model"/> stands when it is too far off to be drawn in full, in blocks across and ahead of its middle; null for nobody.</summary>
    public Vector2? LeadStand(string model)
    {
        bool cart = model == "cart";
        if (!Crews || RigOf(cart ? Ox : model)?.Beast is not { } b) return null;
        var at = LeadStand(b) + new Vector3(0f, 0f, cart ? OxAhead : 0f);
        return new Vector2(at.X, at.Z) / ChunkMesher.BlockSize;
    }

    /// <summary>
    /// Steps and draws one of <see cref="Motion.Crew"/> leading beast <paramref name="b"/>, which was just drawn as
    /// <paramref name="puppet"/>. They keep their own feet on the ground: they go to their place at its head at a walk or
    /// a run, not swept round with it.
    /// </summary>
    private void AddLeader(Beast b, Puppet puppet, Vector3 pos, float yaw, Color team, in Motion m, float distanceSquared, float time, int id)
    {
        if (!Crews || m.Crew == null || CrewModel(m.Crew) is not { } model) return;
        var s = puppet.Lead ??= new LeadState();
        bool fresh = s.Frame != _frameNo - 1 && s.Frame != _frameNo, again = s.Frame == _frameNo;
        s.Frame = _frameNo;
        float dt = again ? 0f : _delta;
        float dead = m.Death is { } d ? Math.Max(0f, d.Seconds) : -1f;
        var root = M3.Heading(yaw);
        var stand = pos + root.Of(LeadStand(b));
        stand.Y = pos.Y;
        if (fresh) (s.At, s.Yaw, s.Speed, s.Hold) = (stand, yaw, m.Speed, 1f);
        if (dead < 0f && !again)
        {
            var way = stand - s.At;
            way.Y = 0f;
            float far = way.Length();
            if (far > 3f) (s.At, far) = (stand, 0f);
            // As fast as the beast and a little faster to catch up; easing in as they come to their place.
            float go = Math.Min(far, dt * Math.Min(m.Speed + 1.6f, 0.05f + m.Speed * 0.6f + 7f * far));
            if (far > 1e-4f) s.At += way * (go / far);
            s.At.Y = pos.Y;
            // A beast walking on the spot (the lab) is led on the spot.
            float pace = m.Speed > 0.05f && stand.DistanceSquaredTo(s.Stand) < 1e-10f ? m.Speed : dt > 0f ? go / dt : 0f;
            s.Speed = Mathf.Lerp(s.Speed, pace, 1f - MathF.Exp(-12f * dt));
            // Facing the way they go; waiting, half turned to the beast.
            float face = s.Speed > 0.35f && far > 1e-4f ? MathF.Atan2(way.X, way.Z) : yaw - 0.75f * (1f - Math.Clamp(m.Stride, 0f, 1f));
            if (m.Stride > 0.6f && far < 0.25f) face = yaw;
            s.Yaw += Mathf.Wrap(face - s.Yaw, -MathF.PI, MathF.PI) * (1f - MathF.Exp(-9f * dt));
        }
        s.Stand = stand;
        _leadersNow++;
        var feet = s.At;
        if (Ground != null) feet.Y += Math.Clamp(Ground(new Vector3(feet.X, pos.Y, feet.Z)) - Ground(pos), -1f, 1f);

        // The rope: from the beast's jaw to their near hand, held out to it.
        var jaw = puppet.Mouth;
        var near = M3.Heading(s.Yaw).Of(U(-13f, 30f, 7f)) + feet;
        var hand = near.Lerp(jaw, 0.22f);
        float reach = Mathf.SmoothStep(1.15f, 0.8f, (jaw - near).Length());
        s.Hold = dead >= 0f ? 0f : Mathf.MoveToward(s.Hold, reach, dt * 5f);
        s.Hand = fresh ? hand : s.Hand.Lerp(hand, 1f - MathF.Exp(-20f * dt));
        var mo = new Motion
        {
            Since = 100f, Finisher = -1, Speed = dead >= 0f ? 0f : s.Speed, Stride = dead >= 0f ? 0f : Mathf.SmoothStep(0.05f, 0.35f, s.Speed),
            Held0 = s.Hand, Hold0 = s.Hold, Wash = m.Wash,
        };
        if (m.Flinch > 0f) (mo.Flinch, mo.FlinchX, mo.FlinchZ) = (0.5f * m.Flinch, m.FlinchX, m.FlinchZ);
        if (dead >= 0f)
        {
            float falls = dead - 0.15f - 0.25f * Chance(id, 31);
            if (falls >= 0f) mo.Death = new Death(falls, Chance(id, 41) < 0.4f, Chance(id, 51) < 0.3f, false);
            else (mo.Flinch, mo.FlinchZ) = (0.8f, -1f);
        }
        // Not one of a machine's crew: a beast that is a cart's ox is itself one of those with the cart.
        int leadId = id > -500_000_000 ? With(id, LeadPlace) : id - OxPlace + LeadPlace;
        Add(model, feet, distanceSquared, s.Yaw, team, in mo, time, leadId);
        if (s.Hold < 0.3f || dead >= 0f || !_puppets.TryGetValue(leadId, out var lead) || lead.HandsFrame != _frameNo) return;
        var fist = lead.Fist.DistanceSquaredTo(s.Hand) < lead.Free.DistanceSquaredTo(s.Hand) ? lead.Fist : lead.Free;
        _ropesNow++;
        // Slack between the two, the less the further apart they are, and an end hanging from the hand.
        float apart = fist.DistanceTo(jaw), slack = 0.28f * Math.Max(0f, 1f - apart / 0.9f) + 0.015f;
        var was = jaw;
        for (int k = 1; k <= RopePieces; k++)
        {
            float t = k / (float)RopePieces;
            var on = jaw.Lerp(fist, t);
            on.Y -= slack * 4f * t * (1f - t);
            LeadRope(was, on);
            was = on;
        }
        float sway = 0.09f * MathF.Sin(time * 5f + id) * Math.Min(1f, s.Speed);
        LeadRope(fist, fist + M3.Heading(s.Yaw).Of(-0.02f, -0.17f, sway));
    }

    /// <summary>How many straight pieces a hanging rope is drawn in.</summary>
    private const int RopePieces = 5;

    /// <summary>A stretch of rope from <paramref name="a"/> to <paramref name="b"/>.</summary>
    private void LeadRope(Vector3 a, Vector3 b)
    {
        var d = b - a;
        float length = d.Length();
        if (length > 1e-4f) Shafts.Add(new Loaded((a + b) * 0.5f, d / length, length, Shaft.Rope));
    }
}
