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
/// pennants and an ensign; the lanterns lit.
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

    private static readonly Dictionary<string, (ArrayMesh[] Parts, int Triangles)?> Built = new();

    public static bool Has(string model) => Ships.ContainsKey(model);

    /// <summary>The boat <paramref name="model"/> as one mesh in metres; null if it has no low-poly look.</summary>
    public static (ArrayMesh[] Parts, int Triangles)? Build(string model)
    {
        if (Built.TryGetValue(model, out var done)) return done;
        if (!Ships.TryGetValue(model, out var s)) return null;
        var ship = new Ship(new LowPolyKit((uint)model.Length * 977u), s.Sink, model == "pirate_sloop" ? Pirate : Plain);
        s.Make(ship);
        var mesh = ship.K.ToMesh(ChunkMesher.BlockSize / 16f, new Vector3(-s.X / 2f, -s.Sink, -s.Z / 2f));
        return Built[model] = mesh == null ? null : (new[] { mesh }, ship.K.Triangles);
    }

    private static Vector3 V(float x, float y, float z) => new(x, y, z);

    /// <summary>A ship being drawn: the kit, its water line and paint, and its hull's lines once laid down.</summary>
    private sealed class Ship
    {
        public readonly LowPolyKit K;
        public readonly int Sink;
        public readonly Paint P;
        public Func<float, float, float> Half = (_, _) => -1;

        public Ship(LowPolyKit k, int sink, Paint p) { K = k; Sink = sink; P = p; }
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
        return Half;
    }

    // ---- rigging -----------------------------------------------------------------------------------------------

    private static void Mast(Ship s, float cx, float z, float y0, float y1, float r, float rake = 0f, params float[] bands)
    {
        var top = V(cx, y1, z - (y1 - y0) * rake);
        s.K.Stick(V(cx, y0, z), top, r, r * 0.75f, Wood, 7, WoodD);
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

    /// <summary>A pennant in the owner's colour streaming aft from a masthead, waving.</summary>
    private static void Pennant(Ship s, float x, float y, float z, float length, float h = 3f)
    {
        const int N = 8;
        for (int k = 0; k < N; k++)
        {
            float a = k / (float)N, b = (k + 1) / (float)N;
            float ya = y + 1.5f * MathF.Sin(a * length * 0.45f), yb = y + 1.5f * MathF.Sin(b * length * 0.45f);
            float ha = h * (1 - a), hb = h * (1 - b);
            float xa = x + 0.8f * MathF.Sin(a * 5f), xb = x + 0.8f * MathF.Sin(b * 5f);
            s.K.TwoSided(V(xa, ya, z - a * length), V(xb, yb, z - b * length), V(xb, yb + hb, z - b * length), V(xa, ya + ha, z - a * length),
                k % 2 == 0 ? Team : TeamDark);
        }
    }

    /// <summary>A flag on its staff, rippling aft: the owner's colour with a gold stripe (or the given colours).</summary>
    private static void Flag(Ship s, float x, float y, float z, float w, float h, Color? cloth = null, Color? stripe = null)
    {
        const int NU = 6, NV = 3;
        var p = new Vector3[NU + 1, NV + 1];
        for (int i = 0; i <= NU; i++)
        for (int j = 0; j <= NV; j++)
        {
            float a = i / (float)NU;
            p[i, j] = V(x + 1.2f * MathF.Sin(a * 4f), y - h + h * j / NV + 1.2f * MathF.Sin(a * 3.5f), z - a * w);
        }
        s.K.Sheet(p, (i, j) => j == 1 ? stripe ?? Gold : cloth ?? (i % 2 == 0 ? Team : TeamDark));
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

    private static void Rudder(Ship s, float cx, float y0, float y1, float zs, float depth = 4f, float thick = 1.5f) =>
        s.K.Block(V(cx - thick / 2, y0, zs - depth), V(cx + thick / 2, y1, zs - 0.5f), Beam, 0.3f, 0.2f);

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
        // The bow: stem, bowsprit and a gilded figurehead.
        s.K.Stick(V(cx, deck - 2, zb - 1), V(cx, deck + 8, zb + 1.5f), 1.5f, 1.2f, Beam, 5);
        Bowsprit(s, cx, V(cx, deck + 6, zb - 8), V(cx, deck + 16, zb + 22));
        s.K.Blob(V(cx, deck + 3, zb + 3), V(2.5f, 4f, 3f), Gold, GoldD);
        s.K.Blob(V(cx, deck + 9, zb + 4), V(2f, 2.4f, 2.2f), Gold, GoldD);
        // Masts, yards and sails.
        Mast(s, cx, 128, deck, deck + 112, 2.2f, 0, deck + 34, deck + 70);
        Mast(s, cx, 64, deck, deck + 122, 2.4f, 0, deck + 34, deck + 76);
        foreach (var (z, sailTop, sailBot, hw) in new[] { (128f, deck + 102, deck + 44, 32f), (64f, deck + 112, deck + 46, 36f) })
        {
            Yard(s, cx, sailTop + 1.5f, z + 3, hw + 2);
            Yard(s, cx, sailBot - 1.5f, z + 3, hw + 4);
            SquareSail(s, cx, z + 3, sailBot, sailTop, hw, 9, new[] { 0.12f, 0.88f }, z == 64 ? 13 : 0);
        }
        // The crow's nest on the main mast.
        s.K.Keg(V(cx, deck + 96, 64), 6.5f, 4f, Beam, BeamD, 10);
        // Shrouds from each masthead to the bulwarks, stays fore and aft.
        foreach (var (z, top) in new[] { (128f, deck + 112f), (64f, deck + 122f) })
            foreach (float dz in new[] { -10f, -3f, 4f })
                foreach (int side in new[] { -1, 1 })
                    Line(s, V(cx, top - 12, z), V(cx + side * (half(z + dz, deck + 5) - 1), deck + 5, z + dz));
        Line(s, V(cx, deck + 108, 128), V(cx, deck + 15, zb + 20));
        Line(s, V(cx, deck + 118, 64), V(cx, deck + 104, 128));
        Line(s, V(cx, deck + 118, 64), V(cx, deck + 14, zs + 4));
        Pennant(s, cx, deck + 113, 128, 26);
        Pennant(s, cx, deck + 123, 64, 32);
        s.K.Stick(V(cx, deck + 13, zs + 6), V(cx, deck + 41, zs + 6), 0.5f, 0.4f, WoodD, 4);
        Flag(s, cx, deck + 40, zs + 5, 18, 11);
        Shields(s, cx, deck + 2, zs + 36, zb - 30, 9, 3);
        foreach (float z in new[] { 40f, 150f })
        {
            s.K.Keg(V(cx, deck, z), 4f, 3.5f, C(150, 104, 60), C(110, 74, 40));
            s.K.Stick(V(cx - 4.5f, deck + 1, z), V(cx + 4.5f, deck + 1, z), 0.4f, 0.4f, IronD, 4);
        }
    }

    private static void FishingBoat(Ship s)
    {
        float cx = 20, zs = 10, zb = 94, deck = s.Sink + 5;
        var half = Hull(s, cx, zs, zb, 15, 0, deck, deck + 4, bow: 0.66f, sternW: 0.7f, open: true);
        foreach (float z in new[] { 34f, 62f })
        {
            float h = half(z, deck) - 1;
            s.K.Block(V(cx - h, deck + 0.5f, z), V(cx + h, deck + 1.6f, z + 3), Beam, 0.2f);
        }
        Mast(s, cx, 60, 3, deck + 84, 1.4f);
        Yard(s, cx, deck + 78, 62, 20);
        Yard(s, cx, deck + 26, 62, 22);
        SquareSail(s, cx, 62, deck + 26, deck + 78, 20, 6, new[] { 0.3f });
        // Patches on the sail.
        s.K.TwoSided(V(cx - 12, deck + 57, 63.5f + 5.2f), V(cx - 6, deck + 57, 63.5f + 5.6f), V(cx - 6, deck + 63, 63.5f + 5.6f), V(cx - 12, deck + 63, 63.5f + 5.2f), C(196, 170, 120));
        Line(s, V(cx, deck + 82, 60), V(cx, deck + 4, zb - 2));
        Line(s, V(cx, deck + 82, 60), V(cx, deck + 4, zs + 2));
        Pennant(s, cx, deck + 85, 60, 14, 2);
        // The fisherman in a yellow sou'wester at the tiller.
        float fz = 22;
        s.K.Stick(V(cx - 3, deck + 2, fz + 6), V(cx - 3, deck + 6, fz), 1.6f, 1.6f, C(70, 64, 60), 5);
        s.K.Stick(V(cx + 3, deck + 2, fz + 6), V(cx + 3, deck + 6, fz), 1.6f, 1.6f, C(70, 64, 60), 5);
        s.K.Blob(V(cx, deck + 13, fz), V(5f, 8f, 4f), Smock, sides: 8);
        s.K.Stick(V(cx + 4, deck + 17, fz), V(cx + 6, deck + 9, fz - 6), 1.5f, 1.3f, Smock, 5);
        s.K.Blob(V(cx, deck + 24, fz), V(3.4f, 3.6f, 3.4f), Skin, sides: 7);
        s.K.Blob(V(cx, deck + 27, fz - 1), V(5f, 1.6f, 5.5f), Sou, sides: 8);
        s.K.Blob(V(cx, deck + 28.5f, fz - 0.5f), V(3f, 1.8f, 3f), Sou, sides: 7);
        Rudder(s, cx, 2, deck + 6, zs, 5, 1.2f);
        s.K.Stick(V(cx, deck + 8, zs - 2), V(cx + 6, deck + 9, fz - 6), 0.6f, 0.5f, WoodD, 4);
        // The basket of fish amidships.
        s.K.Keg(V(cx, 5, 49.5f), 5.5f, 6f, Wicker, C(140, 108, 60), 9);
        s.K.Plate(V(cx, 10.6f, 49.5f), 4.4f, 4.4f, 0.6f, Fish, 8, 0.2f);
        // The net over the starboard side, cork floats along its top.
        for (float z = 30; z < 76; z += 9)
        {
            float ha = half(z, deck + 3), hb = half(z + 9, deck + 3);
            s.K.TwoSided(V(cx + ha + 1, deck + 5, z), V(cx + hb + 1, deck + 5, z + 9), V(cx + hb + 3.5f, 1, z + 9), V(cx + ha + 3.5f, 1, z), Net);
            s.K.Blob(V(cx + ha + 1.5f, deck + 5.3f, z + 4.5f), V(1f, 0.7f, 1f), Cork, sides: 5);
        }
        LanternPost(s, cx - 8, deck, deck + 22, zs + 4);
    }

    private static void Schooner(Ship s)
    {
        float cx = 22, zs = 16, zb = 166, deck = s.Sink + 10;
        var half = Hull(s, cx, zs, zb, 18, 0, deck, deck + 4, bow: 0.55f, sternW: 0.72f);
        Rudder(s, cx, 2, deck + 3, zs);
        Bowsprit(s, cx, V(cx, deck + 3, zb - 4), V(cx, deck + 9.6f, zb + 30), 0.9f);
        const float rake = 0.09f;
        Mast(s, cx, 118, deck, deck + 108, 1.6f, rake, deck + 46);
        Mast(s, cx, 60, deck, deck + 120, 1.8f, rake, deck + 52);
        var fore = V(cx, deck + 108, 118 - 108 * rake);
        var main = V(cx, deck + 120, 60 - 120 * rake);
        foreach (var (z, top, length) in new[] { (118f, fore, 46f), (60f, main, 54f) })
        {
            float boom = deck + 14;
            s.K.Stick(V(cx, boom, z - 1), V(cx, boom, z - length), 0.8f, 0.7f, WoodD, 5);
            float headLuff = top.Y - 18, headLeech = top.Y - 4;
            s.K.Stick(V(cx, headLuff, z - (headLuff - deck) * rake - 1), V(cx, headLeech + 6, z - length + 4), 0.7f, 0.6f, WoodD, 5);
            ForeAftSail(s, cx, z - 2, z - length + 2, boom + 2, headLuff - 1, headLeech + 4, 4, rake, new[] { 0.62f });
        }
        Jib(s, V(cx, fore.Y - 20, fore.Z + 2), V(cx, deck + 6, 122), V(cx, deck + 9, zb + 26), 3);
        Line(s, fore - V(0, 8, 0), V(cx, deck + 9, zb + 28));
        Line(s, main - V(0, 6, 0), fore - V(0, 10, 0));
        foreach (var (z, top) in new[] { (118f, fore), (60f, main) })
            foreach (int side in new[] { -1, 1 })
                Line(s, top - V(0, 20, 0), V(cx + side * (half(z - 6, deck + 4) - 1), deck + 4, z - 6));
        Pennant(s, cx, main.Y + 1, main.Z, 30);
        Pennant(s, cx, fore.Y + 1, fore.Z, 22, 2);
        // The deck crossbow on its swivel post at the bow.
        float bz = 148;
        s.K.Stick(V(cx, deck, bz), V(cx, deck + 8.5f, bz), 2.2f, 1.8f, Beam, 6);
        s.K.Block(V(cx - 2, deck + 8.5f, bz - 10), V(cx + 2, deck + 11.5f, bz + 14), Wood, 0.4f);
        foreach (int side in new[] { -1, 1 })
        {
            s.K.Path(new[] { V(cx + side * 2, deck + 10.5f, bz + 12), V(cx + side * 9, deck + 10.5f, bz + 10.5f), V(cx + side * 16, deck + 10.5f, bz + 4.5f) }, 0.7f, 0.5f, Iron, 4);
            Line(s, V(cx + side * 16, deck + 11, bz + 4), V(cx, deck + 12, bz - 6), C(230, 220, 190));
        }
        s.K.Stick(V(cx, deck + 12.2f, bz - 4), V(cx, deck + 12.2f, bz + 17), 0.5f, 0f, IronL, 4);
        // The cargo amidships under a tarpaulin in the owner's colour.
        Crate(s, V(cx - 7, deck, 78), V(cx - 1, deck + 7, 88));
        Crate(s, V(cx + 1, deck, 80), V(cx + 7, deck + 6, 90));
        s.K.Blob(V(cx - 3, deck + 4, 97), V(4f, 3.2f, 4f), Sack, sides: 7);
        s.K.Blob(V(cx + 4, deck + 4, 99), V(4f, 3.2f, 4f), Sack, sides: 7);
        s.K.Tent(V(cx - 8, deck + 0.3f, 76), V(cx + 8.5f, deck + 14.5f, 86) - V(0, 0, 0), Team, TeamDark, TeamDark);
        LanternPost(s, cx, deck + 4, deck + 18, zs + 2);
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
        // The great mast, yards and sail.
        Mast(s, cx, 112, deck, deck + 150, 3.4f, 0, deck + 46, deck + 90, deck + 124);
        Yard(s, cx, deck + 138.5f, 116, 56);
        Yard(s, cx, deck + 62.5f, 116, 60);
        SquareSail(s, cx, 116, deck + 64, deck + 137, 54, 12, new[] { 0.1f, 0.9f }, 20);
        foreach (float dz in new[] { -16f, -6f, 6f })
            foreach (int side in new[] { -1, 1 })
                Line(s, V(cx, deck + 130, 112), V(cx + side * (half(112 + dz, deck + 7) - 1), deck + 7, 112 + dz));
        Line(s, V(cx, deck + 142, 112), V(cx, deck + 10, zb - 4));
        Line(s, V(cx, deck + 142, 112), V(cx, deck + 26, zs + 8));
        Pennant(s, cx, deck + 151, 112, 44, 4);
        s.K.Stick(V(cx, deck + 24, zs + 10), V(cx, deck + 65, zs + 10), 0.6f, 0.5f, WoodD, 4);
        Flag(s, cx, deck + 64, zs + 9, 28, 17);
        // The bombard on its bed on the foredeck, its mouth over the bow.
        float by = deck + 14, bz0 = 160, bz1 = 232;
        s.K.Block(V(cx - 14, deck, bz0 - 4), V(cx + 14, deck + 5.5f, bz1 - 26), Beam, 0.6f, 0.5f);
        s.K.Stick(V(cx, by, bz0), V(cx, by, bz0 + 14), 9.5f, 9.5f, Iron, 10, IronD);
        s.K.Stick(V(cx, by, bz0 + 14), V(cx, by, bz1), 7.5f, 7.5f, Iron, 10, Dark);
        for (float z = bz0 + 14; z < bz1; z += 12) s.K.Stick(V(cx, by, z), V(cx, by, z + 3), 8.7f, 8.7f, IronL, 10);
        s.K.Blob(V(cx, by, bz0 - 1), V(6f, 6f, 4f), IronD, Iron, 8);
        foreach (var (dx, dy, dz) in new[] { (-24f, 0f, 176f), (-16f, 0f, 176f), (-20f, 0f, 184f), (-20f, 7f, 180f), (24f, 0f, 176f), (16f, 0f, 176f) })
            s.K.Rock(V(cx + dx, deck + 4.2f + dy, dz), V(4.2f, 4.2f, 4.2f), Stone, 0.08f, sides: 7);
        Shields(s, cx, deck + 3, zs + 60, zb - 50, 12, 4);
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
        Rudder(s, cx, 2, deck + 3, zs);
        Bowsprit(s, cx, V(cx, deck + 3, zb - 4), V(cx, deck + 9, zb + 26), 0.9f);
        const float rake = 0.08f;
        Mast(s, cx, 92, deck, deck + 116, 1.8f, rake, deck + 50);
        var top = V(cx, deck + 116, 92 - 116 * rake);
        float boom = deck + 14, length = 70;
        s.K.Stick(V(cx, boom, 91), V(cx, boom, 92 - length), 0.8f, 0.7f, WoodD, 5);
        float headLuff = top.Y - 16, headLeech = top.Y - 6;
        s.K.Stick(V(cx, headLuff, 92 - (headLuff - deck) * rake - 1), V(cx, headLeech + 6, 92 - length + 4), 0.7f, 0.6f, WoodD, 5);
        ForeAftSail(s, cx, 90, 92 - length + 2, boom + 2, headLuff - 1, headLeech + 4, 5, rake, Array.Empty<float>());
        // The bone-white skull and crossed bones on both sides of the black sail.
        float sy = boom + 56, sz = 66;
        foreach (int side in new[] { -1, 1 })
        {
            float x = cx + 3.8f + side * 0.7f;
            var n = V(side, 0, 0);
            s.K.Disc(V(x, sy, sz), n, 11f, 12f, Bone, 9, 0.2f);
            s.K.Disc(V(x, sy - 8f, sz), n, 5f, 6f, Bone, 7, 0.2f);
            s.K.Disc(V(x + side * 0.3f, sy + 1f, sz - 4.5f), n, 3f, 3.2f, Dark, 6, 0.2f);
            s.K.Disc(V(x + side * 0.3f, sy + 1f, sz + 4.5f), n, 3f, 3.2f, Dark, 6, 0.2f);
            s.K.Stick(V(x, sy - 22, sz - 13), V(x, sy - 14, sz + 13), 1.2f, 1.2f, Bone, 4);
            s.K.Stick(V(x, sy - 14, sz - 13), V(x, sy - 22, sz + 13), 1.2f, 1.2f, Bone, 4);
        }
        Jib(s, V(cx, top.Y - 22, top.Z + 2), V(cx, deck + 6, 98), V(cx, deck + 9, zb + 22), 3);
        Line(s, top - V(0, 8, 0), V(cx, deck + 9, zb + 24));
        foreach (int side in new[] { -1, 1 }) Line(s, top - V(0, 20, 0), V(cx + side * (half(84, deck + 4) - 1), deck + 4, 84));
        // The black flag at the masthead, a small skull on it, and a streamer in the holder's colour.
        s.K.Stick(V(cx, top.Y, top.Z), V(cx, top.Y + 16, top.Z), 0.4f, 0.3f, WoodD, 4);
        Flag(s, cx, top.Y + 15, top.Z - 1, 18, 12, Pirate.Sail, Pirate.Sail);
        s.K.Disc(V(cx + 1.5f, top.Y + 9, top.Z - 9), Vector3.Right, 3.2f, 3.2f, Bone, 7, 0.3f);
        s.K.Disc(V(cx - 1.5f, top.Y + 9, top.Z - 9), Vector3.Left, 3.2f, 3.2f, Bone, 7, 0.3f);
        Pennant(s, cx, top.Y + 17, top.Z, 14, 2);
        // The swivel gun on its post at the bow, kegs and a sea chest on deck.
        float gz = 134;
        s.K.Stick(V(cx, deck, gz), V(cx, deck + 7, gz), 2.2f, 1.8f, Beam, 6);
        s.K.Stick(V(cx, deck + 10, gz - 4), V(cx, deck + 10, gz + 14), 2.2f, 1.6f, Iron, 7, Dark);
        foreach (var (kx, kz) in new[] { (-7f, 52f), (6f, 48f), (-6f, 112f) }) s.K.Keg(V(cx + kx, deck, kz), 3.4f, 8f, Wood, IronD);
        s.K.Block(V(cx - 5, deck, 26), V(cx + 5, deck + 6, 34), C(120, 18, 22), 0.4f);
        s.K.Block(V(cx - 5.3f, deck + 6, 25.7f), V(cx + 5.3f, deck + 7.6f, 34.3f), BeamD, 0.4f, 0.3f);
        s.K.Block(V(cx - 1, deck + 3, 25.3f), V(cx + 1, deck + 4.6f, 26), Gold, 0.1f);
        LanternPost(s, cx, deck + 4, deck + 18, zs + 2);
    }
}
