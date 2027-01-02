using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// Workers out at their posts (see <see cref="FieldRenderer"/> for the farmers, who are drawn out on their rows the same
/// way). By the rules whoever works at a fishing hut, a forester's lodge, a quarry or a mine stands at the building's
/// wall while the work goes on. Drawn, fishers go down to the water's edge beside the hut, foresters walk out to where
/// their next sapling will stand, dig the hole and plant it there as the rules do, and quarrymen and miners stand at the
/// stacked stone and the mouth of the mine. They walk round what is in the way, come back when their load is full, and
/// run back to where the rules have them when they are struck. A look only.
/// </summary>
public partial class FieldRenderer
{
    /// <summary>Whether workers are drawn out at their posts (--posts=off: at the building's wall, where the rules have them).</summary>
    public static bool Posts = true;

    /// <summary>How far (columns) from the middle of a building a post and the way to it may be.</summary>
    private const int PostReach = 18;
    /// <summary>How far (blocks) a planter kneels from where its sapling goes.</summary>
    private const float PlantReach = 1f;
    /// <summary>Seconds one that was struck stays where the rules have it, and how long one with nowhere to go does before it looks again.</summary>
    private const float ShyOf = 8f, LooksAgain = 4f;
    /// <summary>How long before a forester's round is done it puts the spade by and takes up the sapling (seconds).</summary>
    private const float SetsIn = 6.5f;

    private int _mostPosted, _postsTaken, _holesDug;

    /// <summary>For those with no post to go to: the second of the match they look for one again.</summary>
    private readonly Dictionary<int, float> _stays = new();

    private string DescribePosts()
    {
        int posted = 0;
        foreach (var h in Hands.Values) if (h.Posted) posted++;
        return $"at_posts={posted} most_at_posts={_mostPosted} posts_taken={_postsTaken} holes_dug={_holesDug}";
    }

    /// <summary>How near the building (columns) a worker on its way to it makes straight for its post.</summary>
    private const int Nears = 5;

    /// <summary>The building whose post worker i is to be out at, or null: one at work at a fishing hut, a forester's lodge, a quarry or a mine, or nearly there, whom nobody is after.</summary>
    private Building? PostOf(int i)
    {
        var u = _sim.Units;
        if (!Posts || !DetailedUnits.Trades || u.Job[i] != UnitJob.Quarry || u.Phase[i] is not (JobPhase.Working or JobPhase.ToWork) || u.Target[i] != 0 || u.Rout[i] != 0 || u.Asleep[i] != 0) return null;
        if (!_fog.Shows(i) || _sim.Buildings.Get(u.JobTarget[i]) is not { Active: true, Def.Hunts: 0 } b) return null;
        if (u.Phase[i] == JobPhase.ToWork && (u.X[i].FloorToInt() is var x && (x < b.X - Nears || x > b.MaxX + Nears) || u.Z[i].FloorToInt() is var z && (z < b.Z - Nears || z > b.MaxZ + Nears))) return null;
        return _stays.Count > 0 && _stays.TryGetValue(u.Id[i], out float until) && _now < until && until - _now <= LooksAgain ? null : b;
    }

    // The square that ways are looked for in, and for each of its cells the level it is stood at (-1 nowhere, -2 not looked at) and the cell before it.
    private const int Side = 2 * PostReach;
    private readonly int[] _level = new int[Side * Side], _from = new int[Side * Side], _queue = new int[Side * Side];

    /// <summary>
    /// Sets hand h on the shortest way on foot from where it is to a cell that <paramref name="there"/> takes, round
    /// buildings and off the water, no further than <see cref="PostReach"/> from (<paramref name="midX"/>,
    /// <paramref name="midZ"/>). False if there is none.
    /// </summary>
    private bool WayTo(Hand h, int midX, int midZ, Func<int, int, int, bool> there)
    {
        var w = _sim.World;
        int x0 = midX - PostReach, z0 = midZ - PostReach, start = Index(Mathf.FloorToInt(h.X), Mathf.FloorToInt(h.Z));
        if (start < 0) return false;
        Array.Fill(_level, -2);
        int head = 0, tail = 0, found = -1;
        (_queue[tail++], _level[start], _from[start]) = (start, Mathf.RoundToInt(h.Y), -1);
        while (head < tail)
        {
            int c = _queue[head++], cx = x0 + c % Side, cz = z0 + c / Side, cy = _level[c];
            if (there(cx, cy, cz))
            {
                found = c;
                break;
            }
            for (int k = 0; k < 8; k++)
            {
                int dx = k switch { 0 or 4 or 5 => 1, 1 or 6 or 7 => -1, _ => 0 }, dz = k switch { 2 or 4 or 6 => 1, 3 or 5 or 7 => -1, _ => 0 };
                int n = Index(cx + dx, cz + dz);
                if (n < 0 || _level[n] != -2) continue;
                int ny = Level(cx + dx, cz + dz, cy);
                // No cutting corners past a wall.
                if (ny < 0 || dx != 0 && dz != 0 && (Level(cx + dx, cz, cy) < 0 || Level(cx, cz + dz, cy) < 0)) continue;
                (_level[n], _from[n], _queue[tail++]) = (ny, c, n);
            }
        }
        if (found < 0) return false;
        h.Way.Clear();
        for (int c = found; c >= 0; c = _from[c]) h.Way.Add(c == start && h.Way.Count > 0 ? new Vector2(h.X, h.Z) : new Vector2(x0 + c % Side + 0.5f, z0 + c / Side + 0.5f));
        h.Way.Reverse();
        // Straight from corner to corner rather than from cell to cell.
        for (int at = 0; at < h.Way.Count - 2; at++)
        {
            int to = h.Way.Count - 1;
            while (to > at + 1 && !Straight(h.Way[at], h.Way[to])) to--;
            h.Way.RemoveRange(at + 1, to - at - 1);
        }
        if (h.Way.Count > 1) h.Way.RemoveAt(0); // where it stands
        return true;

        int Index(int cx, int cz) => cx < x0 || cz < z0 || cx >= x0 + Side || cz >= z0 + Side || !w.InBounds(cx, 0, cz) ? -1 : (cz - z0) * Side + cx - x0;

        int Level(int cx, int cz, int cy)
        {
            int l = Walk.NearestStandLevel(w, cx, cz, cy, 1);
            return l >= 0 && w.Get(cx, l, cz) != BlockType.Water && _sim.Buildings.AtColumn(cx, cz) == null ? l : -1;
        }

        bool Straight(Vector2 a, Vector2 b)
        {
            int steps = (int)(a.DistanceTo(b) * 3f) + 1;
            var aside = (b - a).Normalized().Orthogonal() * 0.35f;
            for (int k = 0; k <= steps; k++)
                for (int s = -1; s <= 1; s += 2)
                {
                    var p = a.Lerp(b, k / (float)steps) + aside * s;
                    int n = Index(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Y));
                    if (n < 0 || _level[n] < 0) return false;
                }
            return true;
        }
    }

    /// <summary>Whether cell (x, z) is nobody else's post, nor right beside one.</summary>
    private static bool Free(Hand h, int x, int z)
    {
        foreach (var o in Hands.Values)
            if (o != h && o.Posted && Math.Abs(o.PostX - x) < 2 && Math.Abs(o.PostZ - z) < 2) return false;
        return true;
    }

    /// <summary>Whether open water lies beside cell (x, z), two blocks of it straight out and no more than two lower: a place to cast from.</summary>
    private bool ByWater(int x, int y, int z)
    {
        var w = _sim.World;
        for (int k = 0; k < 4; k++)
        {
            int dx = k switch { 0 => 1, 1 => -1, _ => 0 }, dz = k switch { 2 => 1, 3 => -1, _ => 0 };
            if (Water(x + dx, z + dz) && Water(x + 2 * dx, z + 2 * dz)) return true;
        }
        return false;

        bool Water(int cx, int cz)
        {
            if (!w.InBounds(cx, 0, cz)) return false;
            for (int cy = y; cy >= Math.Max(0, y - 2); cy--)
                if (w.Get(cx, cy, cz) is var b && b != BlockType.Air) return b == BlockType.Water;
            return false;
        }
    }

    /// <summary>Where forester i's next sapling goes: of a lodge's foresters, whoever is furthest through its round plants first.</summary>
    private (int X, int Y, int Z)? SpotOf(int i, Building lodge)
    {
        var u = _sim.Units;
        int mine = Through(i);
        List<(int X, int Y, int Z)>? before = null;
        for (int j = 0; j < u.Count; j++)
        {
            if (j == i || u.Job[j] != UnitJob.Quarry || u.JobTarget[j] != lodge.Id || u.Phase[j] is not (JobPhase.Working or JobPhase.ToWork)) continue;
            int theirs = Through(j);
            if (theirs < mine || theirs == mine && j > i) continue;
            if (_sim.Economy.NextPlanting(lodge, before) is { } next) (before ??= new()).Add(next);
        }
        return _sim.Economy.NextPlanting(lodge, before);

        int Through(int of) => _sim.Economy.Round(of, out int done, out _) ? done : -1;
    }

    /// <summary>Sends hand h of worker i to a post by building b, if there is one it can walk to.</summary>
    private bool TakePost(Hand h, int i, Building b)
    {
        int midX = b.X + b.Shape.SizeX / 2, midZ = b.Z + b.Shape.SizeZ / 2, front = b.MaxZ + 1;
        (h.Planted, h.Look) = (_sim.Economy.Saplings.Count, 1f);
        if (b.Def.Plants > 0)
        {
            if (SpotOf(i, b) is not { } spot) return false;
            if (h.Posted && (h.PostX, h.PostZ) == (spot.X, spot.Z)) return true;
            if (!WayTo(h, midX, midZ, (x, y, z) => Math.Abs(x - spot.X) + Math.Abs(z - spot.Z) == 1 && Math.Abs(y - spot.Y) <= 1)) return false;
            (h.PostX, h.PostZ) = (spot.X, spot.Z);
            // On the near side of it, an arm's length off.
            var mark = new Vector2(spot.X + 0.5f, spot.Z + 0.5f);
            h.Way[^1] = mark + (h.Way[^1] - mark).Normalized() * PlantReach;
        }
        else
        {
            // At the water's edge, clear of the hut; at the mouth of a mine; at a quarry by the stone stacked at the corner of its front and along its side.
            bool mine = Array.Exists(b.Def.Works, a => a.Good != Good.Stone);
            if (!WayTo(h, midX, midZ, (x, y, z) => Free(h, x, z) && (
                b.Def.Shore ? (x < b.X - 1 || z < b.Z - 1 || x > b.MaxX + 2 || z > b.MaxZ + 2) && ByWater(x, y, z)
                : z == front ? mine ? Math.Abs(x - midX) <= 2 : x >= midX && x <= b.MaxX
                : !mine && x == b.MaxX + 1 && z > b.Z && z <= b.MaxZ))) return false;
            (h.PostX, h.PostZ) = (Mathf.FloorToInt(h.Way[^1].X), Mathf.FloorToInt(h.Way[^1].Y));
        }
        (h.Posted, h.AtWork) = (true, false);
        _postsTaken++;
        return true;
    }

    /// <summary>
    /// Worker i, drawn as hand h, at its work at building b: sent to its post, walked there and kept at it. False if there
    /// is none for it, and it stays where the rules have it for now.
    /// </summary>
    private bool Post(Hand h, int i, Building b, float delta)
    {
        bool plants = b.Def.Plants > 0;
        // A forester looks where the next one goes whenever a sapling went in, its own or another's, and now and then.
        if (plants) h.Look -= delta;
        if ((!h.Posted || plants && (_sim.Economy.Saplings.Count != h.Planted || h.Look <= 0f)) && !TakePost(h, i, b))
        {
            _stays[h.Id] = _now + LooksAgain;
            return false;
        }
        h.Trade = UnitRenderer.PostTrade(b.Def);
        if (plants && _sim.Economy.Round(i, out int done, out int needed))
        {
            // First the hole, with the spade; the sapling goes in at the end of the round, when the rules plant it.
            bool digs = needed - done > SetsIn * Simulation.TicksPerSecond;
            if (digs) h.Trade = new(Strike.Dig, DetailedUnits.Tool.Spade);
            else if (h.Digs && h.AtWork) _holesDug++;
            h.Digs = digs;
        }
        if (!h.AtWork)
        {
            h.AtWork = Walks(h, WalkPace * delta);
            if (!h.AtWork) return true;
        }
        (h.FaceX, h.FaceZ) = plants ? (h.PostX + 0.5f - h.X, h.PostZ + 0.5f - h.Z)
            : b.Def.Shore ? (0f, 0f) // to the water it casts in (UnitRenderer.Trades.cs)
            : h.PostX > b.MaxX ? (-1f, 0f) : (0f, -1f);
        return true;
    }

    /// <summary>Where forester <paramref name="id"/> sets its sapling (blocks), or null for anyone not out at such a post.</summary>
    public static (float X, float Z)? PlantsAt(int id) =>
        Hands.Count > 0 && Hands.TryGetValue(id, out var h) && h.Posted && h.Planted >= 0 && h.Trade.Style == Strike.Plant ? (h.PostX + 0.5f, h.PostZ + 0.5f) : null;

    /// <summary>Moves h on along its way by <paramref name="left"/> blocks. True once it is at the end of it.</summary>
    private static bool Walks(Hand h, float left)
    {
        while (h.Way.Count > 0)
        {
            float dx = h.Way[0].X - h.X, dz = h.Way[0].Y - h.Z, far = MathF.Sqrt(dx * dx + dz * dz);
            if (far > left)
            {
                (h.X, h.Z) = (h.X + dx / far * left, h.Z + dz / far * left);
                return false;
            }
            (h.X, h.Z, left) = (h.Way[0].X, h.Way[0].Y, left - far);
            h.Way.RemoveAt(0);
        }
        return true;
    }

    /// <summary>Brings h, back from its post, a step nearer to where the rules have its worker, (x, z), round what stands between. False once there is only the straight line left.</summary>
    private bool WalksBack(Hand h, float x, float z, float far, float step, float delta)
    {
        if (far < 1.6f) return h.Back = false;
        h.Look -= delta;
        if (h.Look <= 0f)
        {
            // The worker walks on meanwhile: now and then it looks again.
            h.Look = 0.7f;
            int ux = Mathf.FloorToInt(x), uz = Mathf.FloorToInt(z);
            if (!WayTo(h, Mathf.FloorToInt((x + h.X) * 0.5f), Mathf.FloorToInt((z + h.Z) * 0.5f), (cx, _, cz) => Math.Abs(cx - ux) <= 1 && Math.Abs(cz - uz) <= 1)) h.Way.Clear();
        }
        if (h.Way.Count == 0) return false;
        Walks(h, step);
        return true;
    }

    /// <summary>The level h is drawn at, eased to the ground under it.</summary>
    private void Settle(Hand h, float delta)
    {
        int level = Walk.NearestStandLevel(_sim.World, Mathf.FloorToInt(h.X), Mathf.FloorToInt(h.Z), Mathf.RoundToInt(h.Y), 2);
        if (level >= 0) h.Y = Mathf.MoveToward(h.Y, level, 6f * delta);
    }
}
