using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game;

/// <summary>
/// One smooth skin drawn round a heap of balls and ropes that run together where they are close, as drops of anything thick
/// do (<see cref="JellyBody"/> says where they are). Each pulls the skin out round itself, the pull fading to nothing at
/// <see cref="Reach"/> times its radius; where the pulls add up to <see cref="Level"/> is the skin. So a lobe that is pushed
/// out of the heap swells out of its side, thins to a neck and comes off as a drop, with no joint to be seen, and a cut
/// (<see cref="Cut"/>, a rope that pushes the skin away) opens and closes the same way.
///
/// The pulls are added up on a grid round the heap; each cell the skin goes through gets a corner of it, moved exactly onto
/// the skin afterwards, so it does not crawl or shimmer as the heap moves over the grid. Nothing here talks to the engine but
/// for its vectors: skins can be made on other threads. Metres, in the world.
/// </summary>
public sealed class JellySkin
{
    /// <summary>How far out a ball pulls, in its own radius.</summary>
    public const float Reach = 1.95f;
    /// <summary>How strong the pull is at the skin: a ball by itself has its skin at its own radius.</summary>
    public const float Level = (1f - 1f / (Reach * Reach)) * (1f - 1f / (Reach * Reach)) * (1f - 1f / (Reach * Reach));
    /// <summary>The most points of the grid one skin is made with: a bigger heap gets a coarser grid.</summary>
    private const int MostPoints = 90_000;

    private struct Blob
    {
        public Vector3 A, Along;
        public float Over; // one over the square of its length, 0 for a ball
        public float Ra, Rb, Sign;
        /// <summary>Whether the one put in before it, and the one after, are the next lengths of the same rope.</summary>
        public bool Before, After;
    }

    private readonly List<Blob> _blobs = new();
    private float[] _pull = Array.Empty<float>();
    private int[] _corner = Array.Empty<int>();
    private int _nx, _ny, _nz;
    private float _cell;
    private Vector3 _origin;

    /// <summary>The skin as last made: its corners, which way each faces, how thick the heap is there (x, metres), and its triangles.</summary>
    public Vector3[] At = Array.Empty<Vector3>(), Normal = Array.Empty<Vector3>();
    public float[] Thick = Array.Empty<float>();
    public int[] Faces = Array.Empty<int>();
    public int Corners, Indices;

    public int Blobs => _blobs.Count;

    public void Clear() => _blobs.Clear();

    public void Ball(Vector3 at, float radius) => Rope(at, at, radius, radius);

    /// <summary>A rope from <paramref name="a"/> to <paramref name="b"/>, as thick at each end as is said.</summary>
    public void Rope(Vector3 a, Vector3 b, float ra, float rb) => Add(a, b, ra, rb, 1f);

    /// <summary>One more length of the rope put in last, on from its end: no thicker where the two meet than either is.</summary>
    public void On(Vector3 to, float radius)
    {
        if (_blobs.Count == 0) return;
        var last = _blobs[^1];
        int n = _blobs.Count;
        Add(last.A + last.Along, to, last.Rb, radius, 1f);
        if (_blobs.Count == n) return;
        var next = _blobs[^1];
        (last.After, next.Before) = (true, true);
        (_blobs[^2], _blobs[^1]) = (last, next);
    }

    /// <summary>A gash along the line from <paramref name="a"/> to <paramref name="b"/>.</summary>
    public void Cut(Vector3 a, Vector3 b, float radius, float strength = 1f) => Add(a, b, radius, radius, -strength);

    private void Add(Vector3 a, Vector3 b, float ra, float rb, float sign)
    {
        if (Math.Max(ra, rb) < 0.004f || !a.IsFinite() || !b.IsFinite()) return;
        var along = b - a;
        float length = along.LengthSquared();
        _blobs.Add(new Blob { A = a, Along = along, Over = length > 1e-8f ? 1f / length : 0f, Ra = Math.Max(0.004f, ra), Rb = Math.Max(0.004f, rb), Sign = sign });
    }

    /// <summary>Makes the skin round what has been put in since <see cref="Clear"/>, on a grid of cells <paramref name="cell"/> metres wide.</summary>
    public void Make(float cell)
    {
        Corners = Indices = 0;
        Vector3 lo = new(float.MaxValue, float.MaxValue, float.MaxValue), hi = -lo;
        foreach (var b in _blobs)
        {
            if (b.Sign < 0f) continue;
            var end = b.A + b.Along;
            float r = Reach * Math.Max(b.Ra, b.Rb);
            lo = lo.Min(b.A.Min(end) - Vector3.One * r);
            hi = hi.Max(b.A.Max(end) + Vector3.One * r);
        }
        if (lo.X > hi.X) return;
        var size = hi - lo;
        float volume = size.X * size.Y * size.Z;
        _cell = Math.Max(cell, MathF.Cbrt(volume / MostPoints) * 1.05f);
        (_nx, _ny, _nz) = ((int)(size.X / _cell) + 2, (int)(size.Y / _cell) + 2, (int)(size.Z / _cell) + 2);
        _origin = lo;
        int points = _nx * _ny * _nz;
        if (_pull.Length < points) (_pull, _corner) = (new float[points + points / 2], new int[points + points / 2]);
        Array.Clear(_pull, 0, points);
        for (int k = 0; k < _blobs.Count; k++) Splat(k);
        FindCorners();
        FindFaces();
    }

    /// <summary>How far out of <paramref name="b"/> a place is that lies so from its beginning: the square of its share of the way its pull reaches.</summary>
    private static float Out(in Blob b, float dx, float dy, float dz)
    {
        float t = (dx * b.Along.X + dy * b.Along.Y + dz * b.Along.Z) * b.Over;
        t = t < 0f ? 0f : t > 1f ? 1f : t;
        float ex = dx - b.Along.X * t, ey = dy - b.Along.Y * t, ez = dz - b.Along.Z * t, r = Reach * (b.Ra + (b.Rb - b.Ra) * t);
        return (ex * ex + ey * ey + ez * ez) / (r * r);
    }

    // Of a rope of many lengths only the nearest pulls at any one place, or it would be thicker at every joint.
    private bool Nearer(int k, in Blob b, float dx, float dy, float dz, float q) =>
        (b.Before && _blobs[k - 1] is var p && Out(in p, dx + b.A.X - p.A.X, dy + b.A.Y - p.A.Y, dz + b.A.Z - p.A.Z) <= q)
        || (b.After && _blobs[k + 1] is var n && Out(in n, dx + b.A.X - n.A.X, dy + b.A.Y - n.A.Y, dz + b.A.Z - n.A.Z) < q);

    private void Splat(int k)
    {
        var b = _blobs[k];
        var end = b.A + b.Along;
        float most = Reach * Math.Max(b.Ra, b.Rb);
        Vector3 lo = (b.A.Min(end) - Vector3.One * most - _origin) / _cell, hi = (b.A.Max(end) + Vector3.One * most - _origin) / _cell;
        int x0 = Math.Max(0, (int)MathF.Ceiling(lo.X)), x1 = Math.Min(_nx - 1, (int)hi.X);
        int y0 = Math.Max(0, (int)MathF.Ceiling(lo.Y)), y1 = Math.Min(_ny - 1, (int)hi.Y);
        int z0 = Math.Max(0, (int)MathF.Ceiling(lo.Z)), z1 = Math.Min(_nz - 1, (int)hi.Z);
        bool ball = b.Over == 0f, joined = b.Before || b.After;
        float over = 1f / (Reach * Reach * b.Ra * b.Ra);
        for (int z = z0; z <= z1; z++)
            for (int y = y0; y <= y1; y++)
            {
                float dy = _origin.Y + y * _cell - b.A.Y, dz = _origin.Z + z * _cell - b.A.Z;
                int row = (z * _ny + y) * _nx;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = _origin.X + x * _cell - b.A.X, q;
                    q = ball ? (dx * dx + dy * dy + dz * dz) * over : Out(in b, dx, dy, dz);
                    if (q >= 1f || (joined && Nearer(k, in b, dx, dy, dz, q))) continue;
                    float w = 1f - q;
                    _pull[row + x] += b.Sign * w * w * w;
                }
            }
    }

    // A corner of the skin in every cell it goes through: the middle of where it crosses the cell's edges, then moved onto it.
    private void FindCorners()
    {
        int sx = 1, sy = _nx, sz = _nx * _ny;
        Span<int> step = stackalloc int[8] { 0, sx, sy, sx + sy, sz, sx + sz, sy + sz, sx + sy + sz };
        Span<float> f = stackalloc float[8];
        for (int z = 0; z + 1 < _nz; z++)
            for (int y = 0; y + 1 < _ny; y++)
            {
                int i = (z * _ny + y) * _nx;
                for (int x = 0; x + 1 < _nx; x++, i++)
                {
                    int inside = 0;
                    for (int k = 0; k < 8; k++)
                    {
                        f[k] = _pull[i + step[k]];
                        if (f[k] > Level) inside |= 1 << k;
                    }
                    if (inside is 0 or 255) continue;
                    float px = 0f, py = 0f, pz = 0f;
                    int n = 0;
                    for (int a = 0; a < 8; a++)
                        for (int bit = 1; bit < 8; bit <<= 1)
                        {
                            int b = a | bit;
                            if (b == a || ((inside >> a) & 1) == ((inside >> b) & 1)) continue;
                            float t = (Level - f[a]) / (f[b] - f[a]);
                            px += (a & 1) + (bit == 1 ? t : 0f);
                            py += ((a >> 1) & 1) + (bit == 2 ? t : 0f);
                            pz += ((a >> 2) & 1) + (bit == 4 ? t : 0f);
                            n++;
                        }
                    _corner[i] = AddCorner(_origin + new Vector3(x + px / n, y + py / n, z + pz / n) * _cell);
                }
            }
    }

    private int AddCorner(Vector3 p)
    {
        if (Corners == At.Length)
        {
            int more = Math.Max(1024, At.Length * 2);
            Array.Resize(ref At, more);
            Array.Resize(ref Normal, more);
            Array.Resize(ref Thick, more);
        }
        float pull = PullAt(p, out var way, out _);
        float steep = way.LengthSquared();
        if (steep > 1e-9f)
        {
            // One step straight down the slope of the pull brings it onto the skin.
            var move = way * ((Level - pull) / steep);
            float far = move.Length(), most = 0.75f * _cell;
            p += far > most ? move * (most / far) : move;
            PullAt(p, out way, out float thick);
            Thick[Corners] = thick;
            steep = way.LengthSquared();
        }
        At[Corners] = p;
        Normal[Corners] = steep > 1e-9f ? way * (-1f / MathF.Sqrt(steep)) : Vector3.Up;
        return Corners++;
    }

    /// <summary>The pull at <paramref name="p"/>, which way it grows, and how thick (metres across) what pulls there is.</summary>
    private float PullAt(Vector3 p, out Vector3 way, out float thick)
    {
        float pull = 0f, all = 0f, wide = 0f;
        way = Vector3.Zero;
        for (int k = 0; k < _blobs.Count; k++)
        {
            var b = _blobs[k];
            Vector3 off = p - b.A, d = off;
            float t = b.Over == 0f ? 0f : Math.Clamp(d.Dot(b.Along) * b.Over, 0f, 1f);
            if (t > 0f) d -= b.Along * t;
            float r = b.Ra + (b.Rb - b.Ra) * t, over = 1f / (Reach * Reach * r * r), q = d.LengthSquared() * over;
            if (q >= 1f || ((b.Before || b.After) && Nearer(k, in b, off.X, off.Y, off.Z, q))) continue;
            float w = 1f - q, ww = w * w;
            pull += b.Sign * ww * w;
            way += d * (-6f * b.Sign * over * ww);
            if (b.Sign < 0f) continue;
            all += ww * w;
            wide += ww * w * r;
        }
        thick = all > 0f ? 2f * wide / all : 0f;
        return pull;
    }

    // Two triangles across every edge of the grid that the skin crosses, between the corners in the four cells round it.
    private void FindFaces()
    {
        int sx = 1, sy = _nx, sz = _nx * _ny;
        for (int z = 1; z + 1 < _nz; z++)
            for (int y = 1; y + 1 < _ny; y++)
            {
                int i = (z * _ny + y) * _nx + 1;
                for (int x = 1; x + 1 < _nx; x++, i++)
                {
                    bool here = _pull[i] > Level;
                    if (here != _pull[i + sx] > Level) Quad(here, _corner[i - sy - sz], _corner[i - sz], _corner[i - sy], _corner[i]);
                    if (here != _pull[i + sy] > Level) Quad(here, _corner[i - sz - sx], _corner[i - sx], _corner[i - sz], _corner[i]);
                    if (here != _pull[i + sz] > Level) Quad(here, _corner[i - sx - sy], _corner[i - sy], _corner[i - sx], _corner[i]);
                }
            }
    }

    // The four go round as a, b, d, c, seen from the end of the edge they are round.
    private void Quad(bool from, int a, int b, int c, int d)
    {
        if (Indices + 6 > Faces.Length) Array.Resize(ref Faces, Math.Max(6144, Faces.Length * 2));
        if (!from) (b, c) = (c, b);
        // Seen from outside they go round clockwise. Split along the shorter way across.
        bool other = At[a].DistanceSquaredTo(At[d]) > At[b].DistanceSquaredTo(At[c]);
        var f = Faces;
        int i = Indices;
        if (other) (f[i], f[i + 1], f[i + 2], f[i + 3], f[i + 4], f[i + 5]) = (a, c, b, b, c, d);
        else (f[i], f[i + 1], f[i + 2], f[i + 3], f[i + 4], f[i + 5]) = (a, c, d, a, d, b);
        Indices += 6;
    }
}
