using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;

namespace Rts.Game;

/// <summary>
/// The boats in the low-poly look (<see cref="ChunkRenderer.LowPoly"/>): the troop ship, the fishing boat, the schooner,
/// the bombard ship and the pirates' sloop drawn in flat-shaded faces (<see cref="LowPolyKit"/>) instead of their voxel
/// sculpts, to the same plan as those (scripts/restyle/ships.py): the same hull lines, deck height, masts, sails and
/// fittings in the same places, so those aboard still stand on the deck (<see cref="UnitModels.DeckHeight"/>) and far
/// out, where the voxel sculpt takes over, nothing jumps. A lofted hull with tarred bottom, planked sides, a wale in the
/// owner's colour and a rail; sails as billowing sheets banded and badged in the owner's colour; masts, yards, rigging,
/// pennants and an ensign; the lanterns lit. What moves on a ship under way is a part of its own (<see cref="ShipParts"/>):
/// the rudder and wheel, masts, yards, booms and gaffs, sails, flags, guns and nets, and where its crew stand.
///
/// Built in the sculpt's file voxels (a sixteenth of a block, x across, y up, z to the bow) and moved so the middle of
/// the file is at x = z = 0 and the water line (its SINK) at y = 0, as <see cref="Sculpted"/> places the voxels.
/// </summary>
public static class LowPolyShips
{
    /// <summary>
    /// A colour as ships.py paints it, its browns toned down as scripts/meshy-lowpoly.py tones the low-poly units': the
    /// detail shader makes strong colours richer still, and oiled planks would come out orange.
    /// </summary>
    private static Color C(int r, int g, int b)
    {
        var c = Color.Color8((byte)r, (byte)g, (byte)b);
        if (c.H < 0.11f && c.S > 0.3f) c = Color.FromHsv(c.H, c.S * 0.62f, c.V * 0.92f);
        return c;
    }

    private static readonly Color Team = new(1f, 0, 0, 0), TeamDark = new(0.75f, 0, 0, 0);
    private static readonly Color Wood = C(128, 84, 44), WoodD = C(88, 56, 30), Beam = C(106, 70, 38), BeamD = C(74, 48, 26);
    private static readonly Color Iron = C(104, 108, 118), IronD = C(70, 72, 80), IronL = C(146, 150, 160), RopeD = C(132, 106, 66);
    private static readonly Color Rope = C(176, 146, 96), Stone = C(132, 128, 120), Gold = C(230, 184, 56), GoldD = C(170, 122, 30);
    private static readonly Color Lamp = C(255, 214, 120), Glass = C(60, 52, 40), Dark = C(30, 26, 24);
    private static readonly Color Skin = C(214, 160, 118), Smock = C(92, 112, 128), Fish = C(196, 208, 214), Net = C(150, 128, 90);
    private static readonly Color Wicker = C(186, 150, 92), Sack = C(190, 160, 110), Cork = C(200, 90, 40), Sou = C(226, 186, 52);
    private static readonly Color Bone = C(230, 222, 198), PirRed = C(168, 30, 32);

    /// <summary>A ship's colours: planked hull (and a darker strake), tarred bottom, deck, sail and its seams.</summary>
    private sealed record Paint(Color Hull, Color HullD, Color Tar, Color Deck, Color DeckD, Color Sail, Color SailD);

    private static readonly Paint Plain = new(C(122, 78, 42), C(86, 54, 28), C(52, 40, 32), C(150, 112, 70), C(128, 94, 58), C(232, 222, 196), C(204, 192, 164));
    private static readonly Paint Pirate = new(C(62, 48, 40), C(40, 30, 26), C(36, 28, 22), C(150, 116, 74), C(124, 94, 58), C(44, 40, 42), C(30, 28, 30));

    /// <summary>The voxel sculpt's size and water line, as scripts/restyle/ships.py makes it.</summary>
    private static readonly Dictionary<string, (int X, int Z, int Sink, Action<Ship> Make)> Ships = new()
    {
        ["ship"] = (64, 190, 12, TroopShip),
        ["fishing_boat"] = (40, 104, 7, FishingBoat),
        ["schooner"] = (44, 200, 10, Schooner),
        ["bombard_ship"] = (104, 270, 14, BombardShip),
        ["pirate_sloop"] = (40, 184, 9, PirateSloop),
    };

    private static readonly Dictionary<(string, bool), (ArrayMesh[] Parts, int Triangles)?> Built = new();
    private static readonly Dictionary<string, Ship> Laid = new();

    public static bool Has(string model) => Ships.ContainsKey(model);

    /// <summary>Metres to one of the sculpt's file voxels.</summary>
    private const float Voxel = ChunkMesher.BlockSize / 16f;

    /// <summary>The boat <paramref name="model"/> laid down: in its parts, or all of it as one piece (<paramref name="whole"/>).</summary>
    private static Ship? Lay(string model, bool whole)
    {
        if (!Ships.TryGetValue(model, out var s)) return null;
        if (!whole && Laid.TryGetValue(model, out var ship)) return ship;
        ship = new Ship(new LowPolyKit((uint)model.Length * 977u), s.Sink, model == "pirate_sloop" ? Pirate : Plain, whole, new Vector3(s.X / 2f, s.Sink, s.Z / 2f));
        s.Make(ship);
        if (!whole) Laid[model] = ship;
        return ship;
    }

    /// <summary>
    /// The boat <paramref name="model"/> as meshes in metres, one for each of its <see cref="PartsOf"/> about that part's own
    /// joint, or as one mesh (<paramref name="whole"/>); null if it has no low-poly look.
    /// </summary>
    public static (ArrayMesh[] Parts, int Triangles)? Build(string model, bool whole = false)
    {
        if (Built.TryGetValue((model, whole), out var done)) return done;
        if (Lay(model, whole) is not { } ship) return null;
        var parts = new ArrayMesh[ship.Pieces.Count];
        int triangles = 0;
        for (int p = 0; p < parts.Length; p++)
        {
            var piece = ship.Pieces[p];
            parts[p] = piece.K.ToMesh(Voxel, -piece.Joint) ?? new ArrayMesh();
            triangles += piece.K.Triangles;
        }
        return Built[(model, whole)] = (parts, triangles);
    }

    /// <summary>The parts of the boat <paramref name="model"/> and where its crew stand, in metres from its middle at the water line; null if it has none.</summary>
    public static ShipParts? PartsOf(string model)
    {
        if (Lay(model, false) is not { } ship) return null;
        int n = ship.Pieces.Count;
        var parts = new ShipParts
        {
            Kind = new ShipBone[n], Above = new int[n], Joint = new Vector3[n], End = new Vector3[n],
            Posts = new (ShipPost, Vector3, float, Vector3, int)[ship.Posts.Count],
            Length = ship.Length * Voxel, Beam = ship.Beam * Voxel, Deck = (ship.Deck - ship.Sink) * Voxel, Tall = ship.Tall * Voxel,
        };
        Vector3 At(Vector3 v) => (v - ship.Middle) * Voxel;
        for (int p = 0; p < n; p++)
        {
            var piece = ship.Pieces[p];
            (parts.Kind[p], parts.Above[p], parts.Joint[p], parts.End[p]) = (piece.Kind, piece.Above, At(piece.Joint), At(piece.End));
            // The side a sail bellies out to is a side, not a place.
            if (piece.Kind is ShipBone.LugSail or ShipBone.Jib) parts.End[p].X = piece.End.X;
        }
        for (int k = 0; k < parts.Posts.Length; k++)
        {
            var (post, at, yaw, hold, on) = ship.Posts[k];
            parts.Posts[k] = (post, At(at), yaw, At(hold), on);
        }
        return parts;
    }

    private static Vector3 V(float x, float y, float z) => new(x, y, z);

    /// <summary>One part of a ship being drawn: what it is, the part that carries it, the point it turns about, its far end and its shape.</summary>
    private sealed record Piece(ShipBone Kind, int Above, Vector3 Joint, Vector3 End, LowPolyKit K);

    /// <summary>A ship being drawn: its parts and crew so far, its water line and paint, and its hull's lines once laid down.</summary>
    private sealed class Ship
    {
        /// <summary>What is being drawn into: the hull, or the part under way (<see cref="Part"/>).</summary>
        public LowPolyKit K;
        public readonly int Sink;
        public readonly Paint P;
        public readonly bool Whole;
        public readonly Vector3 Middle;
        public readonly List<Piece> Pieces = new();
        public readonly List<(ShipPost Post, Vector3 At, float Yaw, Vector3 Hold, int On)> Posts = new();
        public Func<float, float, float> Half = (_, _) => -1;
        public float Length, Beam, Deck, Tall;

        public Ship(LowPolyKit k, int sink, Paint p, bool whole, Vector3 middle)
        {
            (K, Sink, P, Whole, Middle) = (k, sink, p, whole, middle);
            Pieces.Add(new Piece(ShipBone.Hull, -1, middle, middle, k));
        }

        /// <summary>
        /// Draws a part that moves by itself, carried by part <paramref name="above"/> and turning about <paramref name="joint"/>;
        /// gives back its number. In a ship made whole it is drawn into the hull with the rest.
        /// </summary>
        public int Part(ShipBone kind, int above, Vector3 joint, Vector3 end, Action draw)
        {
            if (Whole)
            {
                // What comes up only as it sinks, the ball in a gunner's hands, the fish in the net and the other side of each sail are not there.
                if (kind is not (ShipBone.Flotsam or ShipBone.Ball or ShipBone.Catch) && !(kind is ShipBone.LugSail or ShipBone.Jib && end.X < 0f)) draw();
                return 0;
            }
            var hull = K;
            K = new LowPolyKit((uint)(Pieces.Count * 131 + 17));
            int p = Pieces.Count;
            Pieces.Add(new Piece(kind, above, joint, end, K));
            draw();
            K = hull;
            return p;
        }

        public void Post(ShipPost post, Vector3 at, float yaw, Vector3 hold, int on = 0) => Posts.Add((post, at, yaw, hold, on));
    }

    // ---- the hull ----------------------------------------------------------------------------------------------

    /// <summary>
    /// A planked hull along z from the stern <paramref name="zs"/> to the bow <paramref name="zb"/>, as ships.py's
    /// hull(): <paramref name="w"/> from the middle at its widest, its keel at <paramref name="keel"/>, the deck's top
    /// at <paramref name="deck"/> and the rail at <paramref name="rail"/>; the bow pointed over the last part past
    /// <paramref name="bow"/> of its length, the stern cut square at <paramref name="sternW"/> of the width, the sides
    /// tucked in to <paramref name="tuck"/> at the keel. Returns its half width at (z, y).
    /// </summary>
    private static Func<float, float, float> Hull(Ship s, float cx, float zs, float zb, float w, float keel, float deck, float rail,
        float bow = 0.62f, float sternW = 0.82f, float tuck = 0.45f, bool wale = true, bool open = false, bool decked = true, Color? wood = null)
    {
        float L = zb - zs;
        float KeelAt(float u) => u > bow ? keel + (u - bow) / (1 - bow) * (deck - keel) * 0.7f : keel;
        float Plan(float u) => u > bow ? MathF.Sqrt(Math.Max(0f, 1 - MathF.Pow((u - bow) / (1 - bow), 2))) : u < 0.12f ? sternW + (1 - sternW) * u / 0.12f : 1f;
        float Half(float z, float y)
        {
            float u = (z - zs) / L;
            if (u < 0 || u > 1) return -1;
            float t = (y - keel) / Math.Max(1f, rail - keel);
            return w * Plan(u) * (tuck + (1 - tuck) * MathF.Sqrt(Math.Clamp(t, 0f, 1f)));
        }
        var hull = wood ?? s.P.Hull;
        var hullD = s.P.HullD;
        // Stations along the hull, closer together toward the bow, where it curves most.
        var us = new List<float>();
        foreach (float u in new[] { 0f, 0.04f, 0.12f, 0.25f, 0.4f, 0.52f })
            if (u < bow) us.Add(u);
        for (int i = 0; i <= 7; i++) us.Add(bow + (1 - bow) * (1 - MathF.Pow(1 - i / 7f, 1.6f)) * 0.995f);
        us.Add(1f);
        float[] ts = { 0f, 0.12f, 0.3f, 0.5f, 0.68f, 0.84f, 1f };
        int n = ts.Length;
        var rows = new List<(Vector3[] L, Vector3[] R, float Z)>();
        foreach (float u in us)
        {
            float z = zs + u * L, k0 = KeelAt(u);
            var l = new Vector3[n];
            var r = new Vector3[n];
            for (int j = 0; j < n; j++)
            {
                float y = k0 + (rail - k0) * ts[j];
                float h = u >= 1f ? 0f : Half(z, y);
                l[j] = V(cx - h, y, z);
                r[j] = V(cx + h, y, z);
            }
            rows.Add((l, r, z));
        }
        // The sides: tarred under the water line, a darker strake every other, the wale in the owner's colour under the rail.
        Color Band(float y0, float y1, int j)
        {
            float mid = (y0 + y1) / 2f;
            if (mid < s.Sink + 0.5f) return s.P.Tar;
            if (wale && mid > rail - 5f && mid < rail - 1.5f) return Team;
            return j % 2 == 0 ? hull : hullD;
        }
        for (int i = 0; i + 1 < rows.Count; i++)
        {
            var (a, ar, za) = rows[i];
            var (b, br, zb2) = rows[i + 1];
            var axis = V(cx, (keel + rail) / 2f, (za + zb2) / 2f);
            for (int j = 0; j + 1 < n; j++)
            {
                var col = Band(a[j].Y, a[j + 1].Y, j);
                var inL = V(cx, (a[j].Y + a[j + 1].Y) / 2f, (za + zb2) / 2f);
                s.K.Tri(a[j], a[j + 1], b[j + 1], col, inL); s.K.Tri(a[j], b[j + 1], b[j], col, inL);
                s.K.Tri(ar[j], ar[j + 1], br[j + 1], col, inL); s.K.Tri(ar[j], br[j + 1], br[j], col, inL);
            }
            // The keel's underside.
            s.K.Tri(a[0], ar[0], br[0], s.P.Tar, axis + V(0, 5, 0)); s.K.Tri(a[0], br[0], b[0], s.P.Tar, axis + V(0, 5, 0));
            // The bulwarks' inside from the deck up, and the rail along their top.
            float inset = 1.6f;
            Vector3 In(Vector3 p, float side) => V(p.X - side * inset, p.Y, p.Z);
            var la = V(cx - Math.Max(0, Half(za, deck) - inset), deck, za);
            var lb = V(cx - Math.Max(0, Half(zb2, deck) - inset), deck, zb2);
            if (Half(za, deck) > inset && Half(zb2, deck) > inset)
            {
                var ra = V(cx + Half(za, deck) - inset, deck, za);
                var rb = V(cx + Half(zb2, deck) - inset, deck, zb2);
                var tl = In(a[n - 1], -1); var tlb = In(b[n - 1], -1);
                var tr = In(ar[n - 1], 1); var trb = In(br[n - 1], 1);
                var farL = V(cx - 1000, deck, (za + zb2) / 2); var farR = V(cx + 1000, deck, (za + zb2) / 2);
                s.K.Tri(la, tl, tlb, hullD, farL); s.K.Tri(la, tlb, lb, hullD, farL);
                s.K.Tri(ra, tr, trb, hullD, farR); s.K.Tri(ra, trb, rb, hullD, farR);
                var under = V(cx, rail - 10, (za + zb2) / 2);
                s.K.Tri(a[n - 1], tl, tlb, BeamD, under); s.K.Tri(a[n - 1], tlb, b[n - 1], BeamD, under);
                s.K.Tri(ar[n - 1], tr, trb, BeamD, under); s.K.Tri(ar[n - 1], trb, br[n - 1], BeamD, under);
                if (decked)
                {
                    float dy = open ? keel + 4.5f : deck;
                    var dl = V(la.X, dy, za); var dlb = V(lb.X, dy, zb2); var dr = V(ra.X, dy, za); var drb = V(rb.X, dy, zb2);
                    if (open)
                    {
                        float ha = Math.Max(0, Half(za, dy) - inset), hb = Math.Max(0, Half(zb2, dy) - inset);
                        dl = V(cx - ha, dy, za); dlb = V(cx - hb, dy, zb2); dr = V(cx + ha, dy, za); drb = V(cx + hb, dy, zb2);
                        // An open boat's inside: its sides down to the bottom boards.
                        s.K.Tri(dl, la, lb, hullD, farL); s.K.Tri(dl, lb, dlb, hullD, farL);
                        s.K.Tri(dr, ra, rb, hullD, farR); s.K.Tri(dr, rb, drb, hullD, farR);
                    }
                    var below = V(cx, dy - 10, (za + zb2) / 2);
                    float mx = (dl.X + dr.X) / 2, mxb = (dlb.X + drb.X) / 2;
                    // Deck planks: two runs of colour either side of the middle, so the planks show.
                    s.K.Tri(dl, V(mx, dy, za), V(mxb, dy, zb2), s.P.Deck, below); s.K.Tri(dl, V(mxb, dy, zb2), dlb, s.P.Deck, below);
                    s.K.Tri(V(mx, dy, za), dr, drb, s.P.DeckD, below); s.K.Tri(V(mx, dy, za), drb, V(mxb, dy, zb2), s.P.DeckD, below);
                }
            }
        }
        // The square stern.
        var (sl, sr, _) = rows[0];
        var ring = new Vector3[2 * n];
        for (int j = 0; j < n; j++) { ring[j] = sl[j]; ring[2 * n - 1 - j] = sr[j]; }
        s.K.Cap(ring, V(cx, (keel + rail) / 2f, zs + 10), hullD);
        s.Half = Half;
        if (s.Length <= 0f) (s.Length, s.Beam, s.Deck) = (L, 2f * w, deck);
        return Half;
    }

    // ---- rigging -----------------------------------------------------------------------------------------------

    private static void Mast(Ship s, float cx, float z, float y0, float y1, float r, float rake = 0f, params float[] bands)
    {
        var top = V(cx, y1, z - (y1 - y0) * rake);
        s.K.Stick(V(cx, y0, z), top, r, r * 0.75f, Wood, 7, WoodD);
        s.Tall = Math.Max(s.Tall, y1 - s.Sink);
        foreach (float b in bands)
        {
            var p = V(cx, b, z - (b - y0) * rake);
            s.K.Stick(p, p + V(0, 1.6f, -1.6f * rake), r * 1.15f, r * 1.1f, IronD, 7);
        }
    }

    private static void Yard(Ship s, float cx, float y, float z, float half) =>
        s.K.Stick(V(cx - half, y, z), V(cx + half, y, z), 0.9f, 0.9f, Wood, 6, WoodD);

    private static void Line(Ship s, Vector3 a, Vector3 b, Color? c = null) => s.K.Stick(a, b, 0.32f, 0.32f, c ?? RopeD, 3);

    /// <summary>A square sail as ships.py's square_sail: hung between yards, billowing forward, banded and badged.</summary>
    private static void SquareSail(Ship s, float cx, float z, float y0, float y1, float halfW, float bulge, float[] bands, float badge = 0f)
    {
        const int NU = 8, NV = 12;
        var p = new Vector3[NU + 1, NV + 1];
        float Off(float fx, float fy) => bulge * (1 - fx * fx) * MathF.Sin(MathF.PI * Math.Min(1f, fy * 0.85f + 0.15f));
        for (int i = 0; i <= NU; i++)
        for (int j = 0; j <= NV; j++)
        {
            float fx = i / (float)NU * 2 - 1, fy = j / (float)NV;
            p[i, j] = V(cx + fx * halfW, y0 + (y1 - y0) * fy, z + 1 + Off(fx, fy));
        }
        s.K.Sheet(p, (i, j) =>
        {
            float down = 1 - (j + 0.5f) / NV;
            foreach (float b in bands) if (MathF.Abs(down - b) < 0.5f / NV) return Team;
            return i % 2 == 0 ? s.P.Sail : s.P.SailD;
        });
        if (badge > 0)
        {
            float ym = (y0 + y1) / 2f, zf = z + 1 + Off(0, 0.5f);
            s.K.Disc(V(cx, ym, zf + 0.35f), Vector3.Back, badge, badge, Gold, 12, 0.3f);
            s.K.Disc(V(cx, ym, zf + 0.6f), Vector3.Back, badge - 1.6f, badge - 1.6f, Team, 12, 0.3f);
        }
    }

    /// <summary>
    /// A square sail with its two yards, carried by part <paramref name="mast"/> at <paramref name="zMast"/>: the lower
    /// yard swings round the mast with the sail on it, the upper one is hoisted up the mast to set it.
    /// </summary>
    private static int SquareRig(Ship s, int mast, float cx, float zMast, float z, float y0, float y1, float halfW, float halfTop, float halfFoot, float bulge,
        float[] bands, float badge = 0f, Action? patch = null)
    {
        int yard = s.Part(ShipBone.Yard, mast, V(cx, y0 - 1.5f, zMast), V(cx + halfFoot, y0 - 1.5f, z), () => Yard(s, cx, y0 - 1.5f, z, halfFoot));
        s.Part(ShipBone.Sail, yard, V(cx, y0, z + 1), V(cx, y1, z + 1), () =>
        {
            SquareSail(s, cx, z, y0, y1, halfW, bulge, bands, badge);
            patch?.Invoke();
        });
        s.Part(ShipBone.TopYard, yard, V(cx, y1 + 1.5f, z), V(cx + halfTop, y1 + 1.5f, z), () => Yard(s, cx, y1 + 1.5f, z, halfTop));
        return yard;
    }

    /// <summary>
    /// A fore-and-aft sail with its boom and gaff, carried by part <paramref name="mast"/>: the boom swings out about the mast
    /// with the sail on it, made twice over, bellied out to either side; <paramref name="badge"/> draws what is on it, on a sail
    /// bellied out to the side given.
    /// </summary>
    private static int GaffRig(Ship s, int mast, float cx, float z, float length, float boom, float deck, float headLuff, float headLeech, float bulge, float rake,
        float[] bands, Action<int>? badge = null)
    {
        float luff = z - (boom - deck) * rake;
        int spar = s.Part(ShipBone.Boom, mast, V(cx, boom, luff), V(cx, boom, z - length), () =>
            s.K.Stick(V(cx, boom, luff - 1), V(cx, boom, z - length), 0.8f, 0.7f, WoodD, 5));
        foreach (int side in new[] { 1, -1 })
            s.Part(ShipBone.LugSail, spar, V(cx, boom + 2, luff), V(side, headLuff, z - (headLuff - deck) * rake), () =>
            {
                ForeAftSail(s, cx, luff - 2, z - length + 2, boom + 2, headLuff - 1, headLeech + 4, side * bulge, rake, bands);
                badge?.Invoke(side);
            });
        float at = z - (headLuff - deck) * rake;
        s.Part(ShipBone.Gaff, spar, V(cx, headLuff, at), V(cx, headLeech + 6, z - length + 4), () =>
            s.K.Stick(V(cx, headLuff, at - 1), V(cx, headLeech + 6, z - length + 4), 0.7f, 0.6f, WoodD, 5));
        return spar;
    }

    /// <summary>A headsail between three points, carried by part <paramref name="mast"/>, made for either side.</summary>
    private static void HeadSail(Ship s, int mast, Vector3 top, Vector3 footA, Vector3 footB, float bulge)
    {
        foreach (int side in new[] { 1, -1 })
            s.Part(ShipBone.Jib, mast, footB, V(side, top.Y, top.Z), () => Jib(s, top, footA, footB, side * bulge));
    }

    /// <summary>A ship's wheel on its stand, turning about its hub.</summary>
    private static void Wheel(Ship s, Vector3 hub, float r, float foot)
    {
        foreach (int side in new[] { -1, 1 })
            s.K.Stick(V(hub.X + side * 2.6f, foot, hub.Z + 2.5f), V(hub.X + side * 1.2f, hub.Y + 1, hub.Z + 2.5f), 1.1f, 0.9f, Beam, 5, BeamD);
        s.Part(ShipBone.Wheel, 0, hub, hub + V(0, r, 0), () =>
        {
            const int N = 8;
            var rim = new Vector3[N + 1];
            for (int k = 0; k <= N; k++) rim[k] = hub + V(MathF.Sin(k * MathF.Tau / N), MathF.Cos(k * MathF.Tau / N), 0) * r;
            s.K.Path(rim, 0.8f, 0.8f, Wood, 5);
            for (int k = 0; k < N; k++)
            {
                var way = (rim[k] - hub) / r;
                s.K.Stick(hub, hub + way * (r + 2.6f), 0.45f, 0.55f, k == 0 ? Gold : WoodD, 4);
            }
            s.K.Stick(hub - V(0, 0, 1.2f), hub + V(0, 0, 1.6f), 1.5f, 1.5f, IronL, 6);
        });
    }

    /// <summary>What floats up where it went down: planks out of its sides, a keg and a crate.</summary>
    private static void Wreckage(Ship s, float cx, float zs, float zb, float w)
    {
        float y = s.Sink, L = zb - zs;
        var bits = new List<(Vector3 At, Action<Vector3> Draw)>
        {
            (V(cx - 0.8f * w, y, zs + 0.3f * L), at => s.K.Block(at + V(-2.2f, -0.6f, -11), at + V(2.2f, 0.7f, 11), s.P.Hull, 0.3f, rough: 0.1f)),
            (V(cx + 0.7f * w, y, zs + 0.55f * L), at => s.K.Block(at + V(-1.8f, -0.6f, -8), at + V(1.8f, 0.6f, 8), s.P.HullD, 0.3f, rough: 0.1f)),
            (V(cx - 0.3f * w, y, zs + 0.72f * L), at => s.K.Keg(at + V(0, -2.5f, 0), 3.2f, 6f, Wood, IronD)),
            (V(cx + 0.4f * w, y, zs + 0.2f * L), at => Crate(s, at + V(-3, -2.2f, -3), at + V(3, 2.6f, 3))),
            (V(cx + 0.1f * w, y, zs + 0.45f * L), at =>
            {
                // A broken spar with a rag of sail still on it.
                s.K.Stick(at + V(-13, 0, 0), at + V(12, 0.4f, 2), 0.9f, 0.7f, Wood, 6, WoodD);
                s.K.TwoSided(at + V(-9, 0.6f, 0), at + V(7, 0.6f, 1), at + V(5, 0.2f, 10), at + V(-6, 0.3f, 8), s.P.Sail);
            }),
        };
        foreach (var (at, draw) in bits) s.Part(ShipBone.Flotsam, 0, at, at, () => draw(at));
    }

    /// <summary>A fore-and-aft sail in the plane x = cx (ships.py's fore_aft_sail): luff on the mast, leech aft, bellied to one side.</summary>
    private static void ForeAftSail(Ship s, float cx, float zLuff, float zLeech, float yFoot, float yHeadLuff, float yHeadLeech, float bulge,
        float rake, float[] bands)
    {
        const int NU = 8, NV = 10;
        var p = new Vector3[NU + 1, NV + 1];
        for (int i = 0; i <= NU; i++)
        for (int j = 0; j <= NV; j++)
        {
            float t = i / (float)NU, fy = j / (float)NV;
            float head = yHeadLuff + (yHeadLeech - yHeadLuff) * t;
            float y = yFoot + (head - yFoot) * fy;
            float luff = zLuff - (y - yFoot) * rake;
            float z = luff + (zLeech - luff) * t;
            float off = bulge * MathF.Sin(MathF.PI * t) * MathF.Sin(MathF.PI * Math.Min(1f, 0.2f + fy * 0.8f));
            p[i, j] = V(cx + off, y, z);
        }
        s.K.Sheet(p, (i, j) =>
        {
            float fy = (j + 0.5f) / NV;
            foreach (float b in bands) if (MathF.Abs(fy - b) < 0.5f / NV) return Team;
            return i % 2 == 0 ? s.P.Sail : s.P.SailD;
        });
    }

    /// <summary>A triangular headsail between three points, bellied out to one side.</summary>
    private static void Jib(Ship s, Vector3 top, Vector3 footA, Vector3 footB, float bulge)
    {
        var mid = (top + footA + footB) / 3f + V(bulge, 0, 0);
        var mAB = (footA + footB) / 2f + V(bulge * 0.4f, 0, 0);
        var mTA = (top + footA) / 2f + V(bulge * 0.3f, 0, 0);
        var mTB = (top + footB) / 2f + V(bulge * 0.5f, 0, 0);
        s.K.TwoSided(top, mTA, mid, s.P.Sail); s.K.TwoSided(top, mid, mTB, s.P.SailD);
        s.K.TwoSided(mTA, footA, mAB, s.P.Sail); s.K.TwoSided(mTA, mAB, mid, s.P.SailD);
        s.K.TwoSided(mid, mAB, footB, s.P.Sail); s.K.TwoSided(mid, footB, mTB, s.P.SailD);
    }

    /// <summary>A pennant in the owner's colour streaming aft from a masthead, waving: a chain of lengths, carried by part <paramref name="on"/>.</summary>
    private static void Pennant(Ship s, int on, float x, float y, float z, float length, float h = 3f)
    {
        const int N = 8, Lengths = 4;
        for (int c = 0; c < Lengths; c++)
        {
            int from = c * N / Lengths;
            float at = z - from / (float)N * length;
            on = s.Part(ShipBone.Cloth, on, V(x, y, at), V(x, y, z - (from + N / Lengths) / (float)N * length), () =>
            {
                for (int k = from; k < from + N / Lengths; k++)
                {
                    float a = k / (float)N, b = (k + 1) / (float)N;
                    float ya = y + 1.5f * MathF.Sin(a * length * 0.45f), yb = y + 1.5f * MathF.Sin(b * length * 0.45f);
                    float ha = h * (1 - a), hb = h * (1 - b);
                    s.K.TwoSided(V(x, ya, z - a * length), V(x, yb, z - b * length), V(x, yb + hb, z - b * length), V(x, ya + ha, z - a * length),
                        k % 2 == 0 ? Team : TeamDark);
                }
            });
        }
    }

    /// <summary>
    /// A flag on its staff, rippling: the owner's colour with a gold stripe (or the given colours), a chain of lengths, carried by
    /// part <paramref name="on"/>; <paramref name="badge"/> draws what is on it, on the length in its middle.
    /// </summary>
    private static void Flag(Ship s, int on, float x, float y, float z, float w, float h, Color? cloth = null, Color? stripe = null, Action? badge = null)
    {
        const int NU = 6, NV = 3, Lengths = 3;
        for (int c = 0; c < Lengths; c++)
        {
            int from = c * NU / Lengths, n = NU / Lengths, length = c;
            on = s.Part(ShipBone.Cloth, on, V(x, y, z - from / (float)NU * w), V(x, y, z - (from + n) / (float)NU * w), () =>
            {
                var p = new Vector3[n + 1, NV + 1];
                for (int i = 0; i <= n; i++)
                for (int j = 0; j <= NV; j++)
                {
                    float a = (from + i) / (float)NU;
                    p[i, j] = V(x, y - h + h * j / NV + 1.2f * MathF.Sin(a * 3.5f), z - a * w);
                }
                s.K.Sheet(p, (i, j) => j == 1 ? stripe ?? Gold : cloth ?? ((from + i) % 2 == 0 ? Team : TeamDark));
                if (length == 1) badge?.Invoke();
            });
        }
    }

    /// <summary>A ship's lantern: an iron cage round a lit glass, a ring on top.</summary>
    private static void Lantern(Ship s, float x, float y, float z)
    {
        s.K.Block(V(x - 2.4f, y, z - 2.4f), V(x + 2.4f, y + 1f, z + 2.4f), IronD, 0.4f);
        s.K.Block(V(x - 2.4f, y + 5f, z - 2.4f), V(x + 2.4f, y + 6f, z + 2.4f), IronD, 0.4f, 0.6f);
        s.K.Block(V(x - 1.7f, y + 1f, z - 1.7f), V(x + 1.7f, y + 5f, z + 1.7f), Lamp, 0.5f, surface: Surface.Glow);
        s.K.Stick(V(x, y + 6f, z), V(x, y + 8f, z), 0.4f, 0.4f, IronD, 4);
    }

    /// <summary>A post up to a lantern at its top.</summary>
    private static void LanternPost(Ship s, float x, float y0, float y1, float z)
    {
        s.K.Stick(V(x, y0, z), V(x, y1, z), 0.6f, 0.5f, IronD, 5);
        Lantern(s, x, y1, z);
    }

    /// <summary>Round shields hung along both bulwarks, every other one in the owner's colour, an iron boss in each.</summary>
    private static void Shields(Ship s, float cx, float y, float zs, float zb, float every, float r)
    {
        int n = 0;
        for (float z = zs; z < zb; z += every, n++)
        {
            float h = s.Half(z, y);
            if (h <= 0) continue;
            foreach (int side in new[] { -1, 1 })
            {
                var c = V(cx + side * (h + 0.6f), y, z);
                var nrm = V(side, 0, 0);
                s.K.Disc(c, nrm, r, r, IronD, 10, 0.4f);
                s.K.Disc(c + nrm * 0.4f, nrm, r - 0.8f, r - 0.8f, n % 2 == 0 ? Team : Wood, 10, 0.3f);
                s.K.Blob(c + nrm * 0.8f, V(0.9f, 0.9f, 0.9f), IronL, sides: 5);
            }
        }
    }

    /// <summary>The rudder on the stern, and the <paramref name="tiller"/> that turns it, from its head to where a hand holds it, if it has one.</summary>
    private static void Rudder(Ship s, float cx, float y0, float y1, float zs, float depth = 4f, float thick = 1.5f, Vector3? tiller = null) =>
        s.Part(ShipBone.Rudder, 0, V(cx, y0, zs - 0.5f), tiller ?? V(cx, y1, zs - 0.5f), () =>
        {
            s.K.Block(V(cx - thick / 2, y0, zs - depth), V(cx + thick / 2, y1, zs - 0.5f), Beam, 0.3f, 0.2f);
            if (tiller is { } hand) s.K.Stick(V(cx, y1 - 0.6f, zs - 1.5f), hand, 0.8f, 0.55f, WoodD, 5);
        });

    private static void Bowsprit(Ship s, float cx, Vector3 from, Vector3 to, float r = 1f) =>
        s.K.Stick(from, to, r, r * 0.6f, WoodD, 6);

    private static void Crate(Ship s, Vector3 lo, Vector3 hi)
    {
        s.K.Block(lo, hi, Wood, 0.3f);
        s.K.Block(lo + V(-0.15f, hi.Y - lo.Y - 0.8f, -0.15f), hi + V(0.15f, 0.1f, 0.15f), BeamD, 0.3f);
    }

    // ---- the ships ---------------------------------------------------------------------------------------------

    private static void TroopShip(Ship s)
    {
        float cx = 32, zs = 18, zb = 176, deck = s.Sink + 10;
        var half = Hull(s, cx, zs, zb, 26, 0, deck, deck + 5);
        // The sterncastle: a raised deck over the stern, its windows lit.
        Hull(s, cx, zs, zs + 30, 24, deck, deck + 9, deck + 13, bow: 0.95f, wale: false, tuck: 1f);
        s.Half = half;
        for (float x = cx - 14; x <= cx + 14; x += 7)
        {
            s.K.Block(V(x, deck + 3, zs - 1.2f), V(x + 4, deck + 7, zs + 0.5f), Glass, 0.2f);
            s.K.Block(V(x + 0.8f, deck + 3.8f, zs - 1.5f), V(x + 3.2f, deck + 6.2f, zs), Lamp, 0.2f, surface: Surface.Glow);
        }
        Rudder(s, cx, 2, deck + 4, zs);
        LanternPost(s, cx, deck + 13, deck + 22, zs + 1);
        // The helm on the sterncastle.
        var hub = V(cx, deck + 23, 42);
        Wheel(s, hub, 6.5f, deck + 9);
        s.Post(ShipPost.Helm, V(cx, deck + 9, 32.5f), 0f, hub);
        // The bow: stem, bowsprit and a gilded figurehead.
        s.K.Stick(V(cx, deck - 2, zb - 1), V(cx, deck + 8, zb + 1.5f), 1.5f, 1.2f, Beam, 5);
        Bowsprit(s, cx, V(cx, deck + 6, zb - 8), V(cx, deck + 16, zb + 22));
        s.K.Blob(V(cx, deck + 3, zb + 3), V(2.5f, 4f, 3f), Gold, GoldD);
        s.K.Blob(V(cx, deck + 9, zb + 4), V(2f, 2.4f, 2.2f), Gold, GoldD);
        // Masts, yards and sails: shrouds from each masthead to the bulwarks, stays fore and aft.
        foreach (var (z, mastTop, sailTop, sailBot, hw) in new[] { (128f, deck + 112, deck + 102, deck + 44, 32f), (64f, deck + 122, deck + 112, deck + 46, 36f) })
        {
            bool main = z == 64;
            int mast = s.Part(ShipBone.Mast, 0, V(cx, deck, z), V(cx, mastTop, z), () =>
            {
                Mast(s, cx, z, deck, mastTop, main ? 2.4f : 2.2f, 0, deck + 34, deck + (main ? 76 : 70));
                // The crow's nest on the main mast.
                if (main) s.K.Keg(V(cx, deck + 91, 64), 8f, 8f, Beam, BeamD, 10);
                foreach (float dz in new[] { -10f, -3f, 4f })
                    foreach (int side in new[] { -1, 1 })
                        Line(s, V(cx, mastTop - 12, z), V(cx + side * (half(z + dz, deck + 5) - 1), deck + 5, z + dz));
                if (main)
                {
                    Line(s, V(cx, deck + 118, 64), V(cx, deck + 104, 128));
                    Line(s, V(cx, deck + 118, 64), V(cx, deck + 14, zs + 4));
                }
                else Line(s, V(cx, deck + 108, 128), V(cx, deck + 15, zb + 20));
                // The halyard its yard is hauled up by.
                Line(s, V(cx, mastTop - 5, z - 2.5f), V(cx, deck + 3, z - 5), Rope);
            });
            SquareRig(s, mast, cx, z, z + 3, sailBot, sailTop, hw, hw + 2, hw + 4, 9, new[] { 0.12f, 0.88f }, main ? 13 : 0);
            Pennant(s, mast, cx, mastTop + 1, z, main ? 32 : 26);
            s.Post(ShipPost.Halyard, V(cx, deck, z - 13), 0f, V(cx, deck + 24, z - 5));
            if (main) s.Post(ShipPost.Lookout, V(cx, deck + 91.5f, 60), 0f, V(cx, deck + 99, 72), mast);
        }
        s.K.Stick(V(cx, deck + 9, zs + 6), V(cx, deck + 45, zs + 6), 0.5f, 0.4f, WoodD, 4);
        Flag(s, 0, cx, deck + 45, zs + 5, 18, 11);
        Shields(s, cx, deck + 2, zs + 36, zb - 30, 9, 3);
        s.K.Keg(V(cx, deck, 150), 4f, 3.5f, C(150, 104, 60), C(110, 74, 40));
        s.K.Stick(V(cx - 4.5f, deck + 1, 150), V(cx + 4.5f, deck + 1, 150), 0.4f, 0.4f, IronD, 4);
        Wreckage(s, cx, zs, zb, 26);
    }

    private static void FishingBoat(Ship s)
    {
        float cx = 20, zs = 10, zb = 94, deck = s.Sink + 5;
        var half = Hull(s, cx, zs, zb, 15, 0, deck, deck + 4, bow: 0.66f, sternW: 0.7f, open: true);
        foreach (float z in new[] { 32f, 62f })
        {
            float h = half(z, deck) - 1;
            s.K.Block(V(cx - h, deck + 0.5f, z), V(cx + h, deck + 1.6f, z + 3), Beam, 0.2f);
        }
        int mast = s.Part(ShipBone.Mast, 0, V(cx, 3, 60), V(cx, deck + 84, 60), () =>
        {
            Mast(s, cx, 60, 3, deck + 84, 1.4f);
            Line(s, V(cx, deck + 82, 60), V(cx, deck + 4, zb - 2));
            Line(s, V(cx, deck + 82, 60), V(cx, deck + 4, zs + 2));
        });
        SquareRig(s, mast, cx, 60, 62, deck + 27.5f, deck + 76.5f, 20, 20, 22, 6, new[] { 0.3f }, 0f, () =>
            // Patches on the sail.
            s.K.TwoSided(V(cx - 12, deck + 57, 63.5f + 5.2f), V(cx - 6, deck + 57, 63.5f + 5.6f), V(cx - 6, deck + 63, 63.5f + 5.6f), V(cx - 12, deck + 63, 63.5f + 5.2f), C(196, 170, 120)));
        Pennant(s, mast, cx, deck + 85, 60, 14, 2);
        if (s.Whole)
        {
            // The fisherman in a yellow sou'wester at the tiller, for a boat with nobody else in it.
            float fz = 22;
            s.K.Stick(V(cx - 3, deck + 2, fz + 6), V(cx - 3, deck + 6, fz), 1.6f, 1.6f, C(70, 64, 60), 5);
            s.K.Stick(V(cx + 3, deck + 2, fz + 6), V(cx + 3, deck + 6, fz), 1.6f, 1.6f, C(70, 64, 60), 5);
            s.K.Blob(V(cx, deck + 13, fz), V(5f, 8f, 4f), Smock, sides: 8);
            s.K.Stick(V(cx + 4, deck + 17, fz), V(cx + 6, deck + 9, fz - 6), 1.5f, 1.3f, Smock, 5);
            s.K.Blob(V(cx, deck + 24, fz), V(3.4f, 3.6f, 3.4f), Skin, sides: 7);
            s.K.Blob(V(cx, deck + 27, fz - 1), V(5f, 1.6f, 5.5f), Sou, sides: 8);
            s.K.Blob(V(cx, deck + 28.5f, fz - 0.5f), V(3f, 1.8f, 3f), Sou, sides: 7);
        }
        // One at the tiller, one at the net.
        var hand = V(cx + 3, deck + 10, zs + 16);
        Rudder(s, cx, 2, deck + 8, zs, 5, 1.2f, hand);
        s.Post(ShipPost.Helm, V(cx - 4, 5, zs + 13), 0.15f, hand);
        // The basket of fish amidships.
        s.K.Keg(V(cx - 3, 5, 50.5f), 5.5f, 6f, Wicker, C(140, 108, 60), 9);
        s.K.Plate(V(cx - 3, 10.6f, 50.5f), 4.4f, 4.4f, 0.6f, Fish, 8, 0.2f);
        // The net over the starboard side, cork floats along its top.
        float rail = cx + half(44, deck + 3) + 1;
        // A mesh knotted slantwise between a head rope over the rail and a foot rope hung with weights, bagging out as it hangs.
        const int across = 9, down = 5;
        Vector3 Knot(int i, int j)
        {
            float z = 25 + 36f * i / across, v = (float)j / down;
            return V(cx + half(z, deck + 3) + 1 + 2.5f * v + 3.5f * MathF.Sin(v * MathF.PI) * MathF.Sin(MathF.PI * i / across), Mathf.Lerp(deck + 5, 1, v) - 1.2f * MathF.Sin(MathF.PI * i / across) * v, z);
        }
        int net = s.Part(ShipBone.Net, 0, V(rail, deck + 5, 43), V(rail + 2.5f, 1, 43), () =>
        {
            void Strand(Vector3 a, Vector3 b, float wide)
            {
                var side = new Vector3(0f, b.Z - a.Z, a.Y - b.Y).Normalized() * wide / 2f;
                s.K.TwoSided(a - side, a + side, b + side, b - side, Net);
            }
            for (int i = 0; i < across; i++)
            for (int j = 0; j < down; j++)
            {
                Strand(Knot(i, j), Knot(i + 1, j + 1), 0.62f);
                Strand(Knot(i + 1, j), Knot(i, j + 1), 0.62f);
            }
            for (int i = 0; i < across; i++)
            {
                s.K.Stick(Knot(i, 0), Knot(i + 1, 0), 0.5f, 0.5f, RopeD, 4);
                s.K.Stick(Knot(i, down), Knot(i + 1, down), 0.45f, 0.45f, RopeD, 4);
                if (i % 2 == 0) s.K.Blob(Knot(i, 0).Lerp(Knot(i + 1, 0), 0.5f) + V(0.6f, 0.4f, 0), V(1.3f, 1f, 1.5f), Cork, sides: 5);
                if (i > 0) s.K.Rock(Knot(i, down) - V(0, 0.7f, 0), V(0.8f, 0.9f, 0.8f), Stone, 0.1f, sides: 5);
            }
        });
        // The fish that come up in it, low down where it bags.
        for (int f = 0; f < 5; f++)
        {
            int i = 1 + f * 2 - f / 4, j = f % 2 == 0 ? 4 : 3;
            var at = Knot(i, j).Lerp(Knot(i + 1, j), 0.5f) - V(0.6f, 0, 0);
            float dips = f % 2 == 0 ? 0.5f : -0.6f;
            s.Part(ShipBone.Catch, net, at, at, () =>
            {
                var along = V(0.1f, MathF.Sin(dips), MathF.Cos(dips));
                var up = V(0, along.Z, -along.Y);
                Vector3[] Round(float t, float tall, float thick) =>
                    new[] { at + along * t + up * tall, at + along * t + V(thick, 0, 0), at + along * t - up * tall, at + along * t - V(thick, 0, 0) };
                s.K.Loft(new[] { Round(-2.4f, 0.35f, 0.2f), Round(-0.8f, 1.15f, 0.7f), Round(1f, 1.2f, 0.75f), Round(2.6f, 0.3f, 0.25f) }, _ => Fish, true, true, Fish, Fish);
                s.K.TwoSided(at - along * 2.2f, at - along * 3.8f + up * 1.3f, at - along * 3.8f - up * 1.3f, C(150, 168, 180));
            });
        }
        s.Post(ShipPost.Net, V(cx + 5, 5, 42), MathF.PI / 2f, V(rail, deck + 5.5f, 42));
        LanternPost(s, cx - 8, deck, deck + 22, zs + 4);
        Wreckage(s, cx, zs, zb, 13);
    }

    private static void Schooner(Ship s)
    {
        float cx = 22, zs = 16, zb = 166, deck = s.Sink + 10;
        var half = Hull(s, cx, zs, zb, 18, 0, deck, deck + 4, bow: 0.55f, sternW: 0.72f);
        Rudder(s, cx, 2, deck + 3, zs);
        var hub = V(cx, deck + 14, 38);
        Wheel(s, hub, 6f, deck);
        s.Post(ShipPost.Helm, V(cx, deck, 28.5f), 0f, hub);
        Bowsprit(s, cx, V(cx, deck + 3, zb - 4), V(cx, deck + 9.6f, zb + 30), 0.9f);
        const float rake = 0.09f;
        var fore = V(cx, deck + 108, 118 - 108 * rake);
        var main = V(cx, deck + 120, 60 - 120 * rake);
        int foremast = 0;
        foreach (var (z, top, length) in new[] { (118f, fore, 46f), (60f, main, 54f) })
        {
            bool aft = z == 60;
            int mast = s.Part(ShipBone.Mast, 0, V(cx, deck, z), top, () =>
            {
                Mast(s, cx, z, deck, top.Y, aft ? 1.8f : 1.6f, rake, deck + (aft ? 52 : 46));
                foreach (int side in new[] { -1, 1 })
                    Line(s, top - V(0, 20, 0), V(cx + side * (half(z - 6, deck + 4) - 1), deck + 4, z - 6));
                if (aft) Line(s, main - V(0, 6, 0), fore - V(0, 10, 0));
                else Line(s, fore - V(0, 8, 0), V(cx, deck + 9, zb + 28));
                // The halyard its gaff is hauled up by, before the mast.
                Line(s, top - V(0, 12, -1.5f), V(cx, deck + 3, z + 5), Rope);
            });
            if (!aft) foremast = mast;
            // The booms swing over the heads of those on deck.
            GaffRig(s, mast, cx, z, length, deck + 34, deck, top.Y - 18, top.Y - 4, 5, rake, new[] { 0.62f });
            Pennant(s, mast, cx, top.Y + 1, top.Z, aft ? 30 : 22, aft ? 3 : 2);
        }
        s.Post(ShipPost.Halyard, V(cx, deck, 73), MathF.PI, V(cx, deck + 24, 65));
        HeadSail(s, foremast, V(cx, fore.Y - 20, fore.Z + 2), V(cx, deck + 6, 122), V(cx, deck + 9, zb + 26), 4);
        // The deck crossbow on its swivel post at the bow.
        float bz = 148;
        s.K.Stick(V(cx, deck, bz), V(cx, deck + 8.5f, bz), 2.2f, 1.8f, Beam, 6);
        s.Part(ShipBone.Gun, 0, V(cx, deck + 10, bz), V(cx, deck + 12.2f, bz + 17), () =>
        {
            s.K.Block(V(cx - 2, deck + 8.5f, bz - 10), V(cx + 2, deck + 11.5f, bz + 14), Wood, 0.4f);
            foreach (int side in new[] { -1, 1 })
            {
                s.K.Path(new[] { V(cx + side * 2, deck + 10.5f, bz + 12), V(cx + side * 9, deck + 10.5f, bz + 10.5f), V(cx + side * 16, deck + 10.5f, bz + 4.5f) }, 0.7f, 0.5f, Iron, 4);
                Line(s, V(cx + side * 16, deck + 11, bz + 4), V(cx, deck + 12, bz - 6), C(230, 220, 190));
            }
            s.K.Stick(V(cx, deck + 12.2f, bz - 4), V(cx, deck + 12.2f, bz + 17), 0.5f, 0f, IronL, 4);
        });
        s.Post(ShipPost.Gunner, V(cx, deck, bz - 17), 0f, V(cx, deck + 11, bz - 10));
        // The cargo amidships under a tarpaulin in the owner's colour.
        Crate(s, V(cx - 7, deck, 82), V(cx - 1, deck + 7, 92));
        Crate(s, V(cx + 1, deck, 84), V(cx + 7, deck + 6, 94));
        s.K.Blob(V(cx - 3, deck + 4, 101), V(4f, 3.2f, 4f), Sack, sides: 7);
        s.K.Blob(V(cx + 4, deck + 4, 103), V(4f, 3.2f, 4f), Sack, sides: 7);
        s.K.Tent(V(cx - 8, deck + 0.3f, 80), V(cx + 8.5f, deck + 14.5f, 90), Team, TeamDark, TeamDark);
        LanternPost(s, cx, deck + 4, deck + 18, zs + 2);
        Wreckage(s, cx, zs, zb, 18);
    }

    private static void BombardShip(Ship s)
    {
        float cx = 52, zs = 22, zb = 250, deck = s.Sink + 16;
        var half = Hull(s, cx, zs, zb, 44, 0, deck, deck + 7, bow: 0.7f, sternW: 0.88f, tuck: 0.55f);
        // Iron bands round the hull.
        for (float z = zs + 20; z < zb - 30; z += 34)
            foreach (int side in new[] { -1, 1 })
            {
                var pts = new List<Vector3>();
                for (float y = s.Sink; y <= deck + 6; y += 4) pts.Add(V(cx + side * (half(z, y) + 0.3f), y, z));
                s.K.Path(pts, 0.8f, 0.8f, IronD, 4);
            }
        // The iron ram at the bow.
        s.K.Stick(V(cx, s.Sink + 0.5f, zb - 8), V(cx, s.Sink + 0.5f, zb + 12), 6f, 0.5f, Iron, 6, IronL);
        // The sterncastle: two storeys over the stern, lit windows behind.
        Hull(s, cx, zs, zs + 56, 42, deck, deck + 18, deck + 24, bow: 0.95f, wale: false, tuck: 1f);
        s.Half = half;
        for (float x = cx - 28; x <= cx + 28; x += 10)
        {
            s.K.Block(V(x, deck + 6, zs - 1.2f), V(x + 6, deck + 13, zs + 0.5f), Glass, 0.2f);
            s.K.Block(V(x + 1, deck + 7, zs - 1.5f), V(x + 5, deck + 12, zs), Lamp, 0.2f, surface: Surface.Glow);
        }
        Rudder(s, cx, 2, deck + 8, zs, 6, 3);
        foreach (int side in new[] { -1, 1 }) LanternPost(s, cx + side * 30, deck + 24, deck + 32, zs + 2);
        var hub = V(cx, deck + 33, 66);
        Wheel(s, hub, 7f, deck + 18);
        s.Post(ShipPost.Helm, V(cx, deck + 18, 56), 0f, hub);
        // The great mast, yards and sail.
        int mast = s.Part(ShipBone.Mast, 0, V(cx, deck, 112), V(cx, deck + 150, 112), () =>
        {
            Mast(s, cx, 112, deck, deck + 150, 3.4f, 0, deck + 46, deck + 90, deck + 124);
            foreach (float dz in new[] { -16f, -6f, 6f })
                foreach (int side in new[] { -1, 1 })
                    Line(s, V(cx, deck + 130, 112), V(cx + side * (half(112 + dz, deck + 7) - 1), deck + 7, 112 + dz));
            Line(s, V(cx, deck + 142, 112), V(cx, deck + 10, zb - 4));
            Line(s, V(cx, deck + 142, 112), V(cx, deck + 26, zs + 8));
            foreach (int side in new[] { -1, 1 }) Line(s, V(cx + side * 2, deck + 141, 109), V(cx + side * 9, deck + 3, 105), Rope);
        });
        SquareRig(s, mast, cx, 112, 116, deck + 64, deck + 137, 54, 56, 60, 12, new[] { 0.1f, 0.9f }, 20);
        Pennant(s, mast, cx, deck + 151, 112, 44, 4);
        foreach (int side in new[] { -1, 1 }) s.Post(ShipPost.Halyard, V(cx + side * 9, deck, 97), 0f, V(cx + side * 9, deck + 24, 105));
        s.K.Stick(V(cx, deck + 18, zs + 10), V(cx, deck + 65, zs + 10), 0.6f, 0.5f, WoodD, 4);
        Flag(s, 0, cx, deck + 64, zs + 9, 28, 17);
        // The bombard on its bed on the foredeck, its mouth over the bow.
        float by = deck + 14, bz0 = 160, bz1 = 232;
        s.K.Block(V(cx - 14, deck, bz0 - 12), V(cx + 14, deck + 5.5f, bz1 - 26), Beam, 0.6f, 0.5f);
        foreach (int side in new[] { -1, 1 }) s.K.Block(V(cx + side * 9 - 1.6f, deck + 5.3f, bz0 - 11), V(cx + side * 9 + 1.6f, deck + 7.2f, bz1 - 28), BeamD, 0.3f);
        s.Part(ShipBone.Gun, 0, V(cx, by, bz0), V(cx, by, bz1), () =>
        {
            // The sledge it slides on.
            s.K.Block(V(cx - 7.5f, deck + 5.6f, bz0 + 1), V(cx + 7.5f, deck + 8.5f, bz0 + 40), Wood, 0.5f, 0.2f);
            s.K.Stick(V(cx, by, bz0), V(cx, by, bz0 + 14), 9.5f, 9.5f, Iron, 10, IronD);
            s.K.Stick(V(cx, by, bz0 + 14), V(cx, by, bz1), 7.5f, 7.5f, Iron, 10, Dark);
            for (float z = bz0 + 14; z < bz1; z += 12) s.K.Stick(V(cx, by, z), V(cx, by, z + 3), 8.7f, 8.7f, IronL, 10);
            s.K.Blob(V(cx, by, bz0 - 1), V(6f, 6f, 4f), IronD, Iron, 8);
        });
        foreach (var (dx, dy, dz) in new[] { (-24f, 0f, 176f), (-16f, 0f, 176f), (-20f, 0f, 184f), (-20f, 7f, 180f), (24f, 0f, 176f), (24f, 0f, 185f) })
            s.K.Rock(V(cx + dx, deck + 4.2f + dy, dz), V(4.2f, 4.2f, 4.2f), Stone, 0.08f, sides: 7);
        var ball = V(cx + 24, deck + 10.5f, 180);
        s.Part(ShipBone.Ball, 0, ball, ball, () => s.K.Rock(ball, V(4.2f, 4.2f, 4.2f), Stone, 0.08f, sides: 7));
        s.Post(ShipPost.Gunner, V(cx - 5, deck, bz0 - 20), 0f, V(cx, by + 9, bz0 + 6));
        s.Post(ShipPost.Loader, V(cx + 20, deck, 168), 0f, ball);
        Shields(s, cx, deck + 3, zs + 60, zb - 50, 12, 4);
        Wreckage(s, cx, zs, zb, 44);
    }

    private static void PirateSloop(Ship s)
    {
        float cx = 20, zs = 14, zb = 150, deck = s.Sink + 10;
        var half = Hull(s, cx, zs, zb, 16, 0, deck, deck + 4, bow: 0.58f, sternW: 0.74f, wale: false);
        // A red wale along both sides.
        var left = new List<Vector3>();
        var right = new List<Vector3>();
        for (float z = zs + 1; z <= zb - 2; z += 8)
        {
            float h = half(z, deck + 2);
            if (h <= 0) continue;
            left.Add(V(cx - h - 0.2f, deck + 2, z)); right.Add(V(cx + h + 0.2f, deck + 2, z));
        }
        s.K.Path(left, 0.7f, 0.5f, PirRed, 4);
        s.K.Path(right, 0.7f, 0.5f, PirRed, 4);
        var hand = V(cx + 2, deck + 14, zs + 16);
        Rudder(s, cx, 2, deck + 10, zs, tiller: hand);
        s.Post(ShipPost.Helm, V(cx - 5, deck, zs + 13), 0.1f, hand);
        Bowsprit(s, cx, V(cx, deck + 3, zb - 4), V(cx, deck + 9, zb + 26), 0.9f);
        const float rake = 0.08f;
        var top = V(cx, deck + 116, 92 - 116 * rake);
        int mast = s.Part(ShipBone.Mast, 0, V(cx, deck, 92), top, () =>
        {
            Mast(s, cx, 92, deck, deck + 116, 1.8f, rake, deck + 50);
            Line(s, top - V(0, 8, 0), V(cx, deck + 9, zb + 24));
            foreach (int side in new[] { -1, 1 }) Line(s, top - V(0, 20, 0), V(cx + side * (half(84, deck + 4) - 1), deck + 4, 84));
            Line(s, top - V(0, 11, -1.5f), V(cx, deck + 3, 97), Rope);
            // The staff over the masthead.
            s.K.Stick(V(cx, top.Y, top.Z), V(cx, top.Y + 16, top.Z), 0.4f, 0.3f, WoodD, 4);
        });
        // The bone-white skull and crossed bones on both sides of the black sail.
        GaffRig(s, mast, cx, 92, 70, deck + 34, deck, top.Y - 16, top.Y - 6, 5, rake, Array.Empty<float>(), belly =>
        {
            float sy = deck + 74, sz = 62;
            foreach (int side in new[] { -1, 1 })
            {
                float x = cx + belly * 4.3f + side * 0.9f;
                var n = V(side, 0, 0);
                s.K.Disc(V(x, sy, sz), n, 11f, 12f, Bone, 9, 0.2f);
                s.K.Disc(V(x, sy - 8f, sz), n, 5f, 6f, Bone, 7, 0.2f);
                s.K.Disc(V(x + side * 0.3f, sy + 1f, sz - 4.5f), n, 3f, 3.2f, Dark, 6, 0.2f);
                s.K.Disc(V(x + side * 0.3f, sy + 1f, sz + 4.5f), n, 3f, 3.2f, Dark, 6, 0.2f);
                s.K.Stick(V(x, sy - 22, sz - 13), V(x, sy - 14, sz + 13), 1.2f, 1.2f, Bone, 4);
                s.K.Stick(V(x, sy - 14, sz - 13), V(x, sy - 22, sz + 13), 1.2f, 1.2f, Bone, 4);
            }
        });
        HeadSail(s, mast, V(cx, top.Y - 22, top.Z + 2), V(cx, deck + 6, 98), V(cx, deck + 9, zb + 22), 4);
        // The black flag at the masthead, a small skull on it, and a streamer in the holder's colour.
        Flag(s, mast, cx, top.Y + 15, top.Z - 1, 18, 12, Pirate.Sail, Pirate.Sail, () =>
        {
            s.K.Disc(V(cx + 0.4f, top.Y + 9.8f, top.Z - 10), Vector3.Right, 3.2f, 3.2f, Bone, 7, 0.3f);
            s.K.Disc(V(cx - 0.4f, top.Y + 9.8f, top.Z - 10), Vector3.Left, 3.2f, 3.2f, Bone, 7, 0.3f);
        });
        Pennant(s, mast, cx, top.Y + 17, top.Z, 14, 2);
        // The swivel gun on its post at the bow, kegs and a sea chest on deck.
        float gz = 134;
        s.K.Stick(V(cx, deck, gz), V(cx, deck + 7, gz), 2.2f, 1.8f, Beam, 6);
        s.Part(ShipBone.Gun, 0, V(cx, deck + 10, gz), V(cx, deck + 10, gz + 14), () =>
        {
            s.K.Stick(V(cx, deck + 10, gz - 4), V(cx, deck + 10, gz + 14), 2.2f, 1.6f, Iron, 7, Dark);
            s.K.Stick(V(cx, deck + 10, gz - 4), V(cx, deck + 11.5f, gz - 9), 0.6f, 0.6f, IronD, 4);
        });
        s.Post(ShipPost.Gunner, V(cx, deck, gz - 16), 0f, V(cx, deck + 11.5f, gz - 9));
        foreach (var (kx, kz) in new[] { (-7f, 52f), (6f, 48f), (-8f, 108f) }) s.K.Keg(V(cx + kx, deck, kz), 3.4f, 8f, Wood, IronD);
        s.K.Block(V(cx - 5, deck, 60), V(cx + 5, deck + 6, 68), C(120, 18, 22), 0.4f);
        s.K.Block(V(cx - 5.3f, deck + 6, 59.7f), V(cx + 5.3f, deck + 7.6f, 68.3f), BeamD, 0.4f, 0.3f);
        s.K.Block(V(cx - 1, deck + 3, 59.3f), V(cx + 1, deck + 4.6f, 60), Gold, 0.1f);
        LanternPost(s, cx, deck + 4, deck + 18, zs + 2);
        Wreckage(s, cx, zs, zb, 16);
    }
}
