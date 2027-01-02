using System;
using System.Collections.Generic;
using Rts.Sim.Units;

namespace Rts.Sim.Economy;

/// <summary>
/// Mine galleries (<see cref="UndermineCommand"/>, <see cref="Gallery"/>): sappers bring an enemy wall down from below.
/// <list type="bullet">
/// <item><b>Digging</b>: from a mouth <see cref="GalleryLead"/> columns out from the wall's face they dig down a level a column
/// to <see cref="GalleryDepth"/> under the wall's foot, then on under the wall's columns along the line and out to each side
/// (<see cref="GalleryWidth"/>), slower than a plain tunnel (<see cref="GalleryDigPercent"/>). Under the wall they take out the
/// ground it stands on and set a timber prop (<see cref="BlockType.Prop"/>) in its place, <see cref="PropWood"/> wood and
/// <see cref="PropTicks"/> of work each, so the wall stands on the props.</item>
/// <item><b>Firing</b>: with every prop in they set them alight and walk back out to the mouth. After
/// <see cref="PropBurnTicks"/> the props burn through: the wall over them has nothing under it and falls into the gallery
/// (counted as undermined, see <see cref="HitKind.Undermine"/>), leaving a breach as wide as the gallery.</item>
/// <item><b>Signs</b>: the wall's owner hears it being dug (an alert, <see cref="GameEventKind.GalleryHeard"/>) once a unit of
/// theirs is near enough to hear the diggers or a listening post of theirs hears them (<see cref="VisionSystem.Hears"/>),
/// and everyone sees smoke pour from the ground when it is fired (<see cref="GameEventKind.GalleryFired"/>).</item>
/// <item><b>Counters</b>: an enemy of its owner standing anywhere in the dug gallery before it is fired (dug in from their own
/// side, or walked down through the mouth) breaks into it: the props are pulled and the ground rammed back in their place, and
/// the wall stands (<see cref="GalleryEnd.Countermined"/>). Water in the gallery soaks the props, or puts the fire out
/// (<see cref="GalleryEnd.Flooded"/>). Killing its sappers stops the work; a gallery nobody has dug at for
/// <see cref="GalleryIdleTicks"/> is given up (its props left in), and sappers sent at the same wall again take it up.</item>
/// </list>
/// All the numbers are first guesses for playtesting.
/// </summary>
public sealed partial class EconomySystem
{
    /// <summary>Columns out from the wall's face where the gallery's mouth is dug.</summary>
    public const int GalleryLead = 5;
    /// <summary>Levels under the wall's foot the gallery's floor is at: room for a sapper (2) under the props (1).</summary>
    public const int GalleryDepth = 3;
    /// <summary>Columns of wall out to each side of the line the gallery runs along that are undermined too.</summary>
    public const int GalleryWidth = 1;
    /// <summary>Most columns of wall along the line (a stone wall with its facings is 3).</summary>
    public const int GalleryThick = 5;
    /// <summary>Wood each prop costs, taken as it goes in.</summary>
    public const int PropWood = 4;
    /// <summary>Ticks of work (at a sapper's plain work speed) to set each prop.</summary>
    public const int PropTicks = 3 * Tps;
    /// <summary>Digging the gallery takes this many percent of the time a plain tunnel takes, shoring as they go.</summary>
    public const int GalleryDigPercent = 300;
    /// <summary>Ticks the fired props burn before they give way.</summary>
    public const int PropBurnTicks = 12 * Tps;
    /// <summary>A gallery nobody has dug at for this long is given up.</summary>
    public const int GalleryIdleTicks = 90 * Tps;
    /// <summary>Columns back past the mouth the crew walks to once the props are fired.</summary>
    public const int FireBack = 3;
    /// <summary>Most sappers at work on one gallery.</summary>
    public const int GalleryCrew = 3;

    private readonly List<Gallery> _galleries = new();
    private int _nextGallery = 1;

    /// <summary>The mine galleries being dug or burning, oldest first.</summary>
    public IReadOnlyList<Gallery> Galleries => _galleries;

    /// <summary>How each gallery that came to an end did (gallery id, owner, how), for the AI and the tests; the last 32.</summary>
    public IReadOnlyList<(int Id, int Owner, int Against, GalleryEnd End)> GalleryEnds => _galleryEnds;
    private readonly List<(int Id, int Owner, int Against, GalleryEnd End)> _galleryEnds = new();

    /// <summary>Walls brought down by mines so far (for the match stats and the screenshot checks).</summary>
    public int GalleriesBrought { get; private set; }

    public Gallery? GalleryById(int id)
    {
        foreach (var g in _galleries)
            if (g.Id == id) return g;
        return null;
    }

    /// <summary>How the gallery with this id ended, if it has (see <see cref="GalleryEnds"/>).</summary>
    public GalleryEnd? GalleryEnded(int id)
    {
        foreach (var e in _galleryEnds)
            if (e.Id == id) return e.End;
        return null;
    }

    /// <summary>The gallery of <paramref name="owner"/>'s under building <paramref name="b"/> (or dug at it), or null.</summary>
    public Gallery? GalleryUnder(int owner, Building b)
    {
        foreach (var g in _galleries)
        {
            if (g.Owner != owner) continue;
            if (g.Target == b.Id) return g;
            foreach (var s in g._steps)
                if (s.Under && b.Covers(s.X, s.Z)) return g;
        }
        return null;
    }

    /// <summary>True if the building can be undermined by <paramref name="player"/>: a finished wall section, gate or tower of a side hostile to them.</summary>
    public bool Underminable(int player, Building b) =>
        b.Def.IsRampart && !b.Planned && b.State != BuildingState.Site && _sim.Truces.Hostile(player, b.Owner);

    /// <summary>The level the building's lowest block in column (x, z) is at (it may reach under the ground), or -1.</summary>
    private int FootOf(Building b, int x, int z)
    {
        int y = b.Y;
        if (!BlockInfo.IsBuilt(World.Get(x, y, z)) || Buildings.At(x, y, z) != b) return -1;
        while (y > 1 && BlockInfo.IsBuilt(World.Get(x, y - 1, z)) && Buildings.At(x, y - 1, z) == b) y--;
        return y;
    }

    /// <summary>
    /// Plans a gallery under building <paramref name="b"/> from (fx, fz), its near face, in direction (dx, dz): the wall's
    /// columns along the line (walls, gates and towers of the same owner, at most <see cref="GalleryThick"/>), the way down from
    /// a mouth <see cref="GalleryLead"/> columns out, and the columns beside the line under the wall. Null if it cannot be dug:
    /// a building or water on the way down, the mouth too high or too low for the way down to reach the gallery's depth, or no
    /// room above bedrock.
    /// </summary>
    public Gallery? PlanGallery(int owner, Building b, int fx, int fz, int dx, int dz)
    {
        var w = World;
        // The wall's columns along the line, and their feet.
        var line = new List<(int X, int Z, int Foot)>();
        for (int s = 0; s < GalleryThick; s++)
        {
            int x = fx + s * dx, z = fz + s * dz;
            if (Buildings.AtColumn(x, z) is not { } on || on.Owner != b.Owner || !on.Def.IsRampart || on.Planned) break;
            int foot = FootOf(on, x, z);
            if (foot < 0) break;
            line.Add((x, z, foot));
        }
        if (line.Count == 0) return null;
        int low = int.MaxValue;
        foreach (var c in line) low = Math.Min(low, c.Foot);
        int deep = low - GalleryDepth;
        if (deep < 2) return null;
        int mx = fx - GalleryLead * dx, mz = fz - GalleryLead * dz;
        if (!w.InBounds(mx, 1, mz) || mx < 1 || mz < 1 || mx > w.SizeX - 2 || mz > w.SizeZ - 2) return null;
        int gm = Walk.GroundLevel(w, mx, mz);
        if (gm < deep || gm - deep > GalleryLead - 1) return null;
        // The way down: feet a level lower each column until the gallery's depth.
        var feet = new int[GalleryLead];
        feet[0] = gm;
        for (int s = 1; s < GalleryLead; s++) feet[s] = Math.Max(deep, feet[s - 1] - 1);
        if (feet[GalleryLead - 1] != deep) return null;
        var steps = new List<GalleryStep>();
        for (int s = 0; s < GalleryLead; s++)
        {
            int x = mx + s * dx, z = mz + s * dz;
            if (Buildings.AtColumn(x, z) != null) return null;
            if (s == 0) continue; // the mouth: stood on, not dug
            int top = Math.Max(feet[s - 1], feet[s]) + 1;
            for (int y = feet[s] - 1; y <= top; y++)
                if (w.Get(x, y, z) is BlockType.Water or BlockType.Bedrock or BlockType.Lava) return null;
            steps.Add(new GalleryStep(x, z, feet[s], top, -1, x - dx, feet[s - 1], z - dz));
        }
        int px = -dz, pz = dx; // across the line
        int sx = fx - dx, sz = fz - dz, sy = deep;
        foreach (var c in line)
        {
            if (!Shorable(c.X, c.Z, deep, c.Foot)) return null;
            steps.Add(new GalleryStep(c.X, c.Z, deep, c.Foot - 2, c.Foot - 1, sx, sy, sz));
            for (int side = -GalleryWidth; side <= GalleryWidth; side++)
            {
                if (side == 0) continue;
                int ox = c.X + side * px, oz = c.Z + side * pz;
                if (Buildings.AtColumn(ox, oz) is not { } by || by.Owner != b.Owner || !by.Def.IsRampart || by.Planned) continue;
                int foot = FootOf(by, ox, oz);
                // Out to the side only from beside it, and only one step out: further sideways would need the one between dug.
                if (foot < 0 || Math.Abs(side) > 1 || !Shorable(ox, oz, deep, foot)) continue;
                steps.Add(new GalleryStep(ox, oz, deep, foot - 2, foot - 1, c.X, deep, c.Z));
            }
            (sx, sz) = (c.X, c.Z);
        }
        return new Gallery(_nextGallery, owner, b.Owner, b.Id, mx, gm, mz, dx, dz, deep, steps, _sim.Tick);
    }

    /// <summary>True if column (x, z) can be dug from <paramref name="deep"/> up to under a wall whose foot is at <paramref name="foot"/>: nothing in it that cannot be dug, no water.</summary>
    private bool Shorable(int x, int z, int deep, int foot)
    {
        if (foot - 1 < deep + 2) return false;
        for (int y = deep - 1; y < foot; y++)
        {
            var t = World.Get(x, y, z);
            if (t is BlockType.Water or BlockType.Bedrock or BlockType.Lava || (y >= deep && BlockInfo.IsBuilt(t))) return false;
        }
        return true;
    }

    /// <summary>
    /// The best gallery under building <paramref name="b"/> for sappers at (cx, cz): of every face of it that a gallery can
    /// be dug in from (the face of the wall it is part of: facings in front of a core count), the one whose mouth is nearest
    /// them (and on their side of the wall). Null if none will do.
    /// </summary>
    public Gallery? BestGallery(int owner, Building b, int cx, int cz)
    {
        Gallery? best = null;
        long bestD = long.MaxValue;
        for (int wx = b.X; wx <= b.MaxX; wx++)
        for (int wz = b.Z; wz <= b.MaxZ; wz++)
        for (int d = 0; d < 4; d++)
        {
            int dx = d == 0 ? 1 : d == 1 ? -1 : 0, dz = d == 2 ? 1 : d == 3 ? -1 : 0;
            // Back out from (wx, wz) to the near face along the line: a wall's core has its facings before it.
            int fx = wx, fz = wz;
            for (int s = 1; s < GalleryThick && Buildings.AtColumn(fx - dx, fz - dz) is { } before && before.Def.IsRampart
                 && before.Owner == b.Owner && !before.Planned; s++)
                (fx, fz) = (fx - dx, fz - dz);
            if (Buildings.AtColumn(fx - dx, fz - dz) is { } beyond && beyond.Def.IsRampart && beyond.Owner == b.Owner) continue;
            int mx = fx - GalleryLead * dx, mz = fz - GalleryLead * dz;
            long dd = (long)(mx - cx) * (mx - cx) + (long)(mz - cz) * (mz - cz);
            long dw = (long)(fx - cx) * (fx - cx) + (long)(fz - cz) * (fz - cz);
            if (dd >= bestD || dd > dw) continue;
            if (PlanGallery(owner, b, fx, fz, dx, dz) is not { } g) continue;
            (best, bestD) = (g, dd);
        }
        return best;
    }

    internal void Apply(UndermineCommand c)
    {
        var units = OwnedUnits(c);
        units.RemoveAll(i => Content.Units[U.Def[i]].Role != UnitRole.Sapper || U.Rout[i] > 0);
        if (units.Count == 0) return;
        if (Buildings.AtColumn(c.X, c.Z) is not { } b || !Underminable(c.PlayerId, b)) return;
        var g = GalleryUnder(c.PlayerId, b);
        if (g == null || g.Stage != GalleryStage.Digging)
        {
            long sx = 0, sz = 0;
            foreach (int i in units) { sx += U.X[i].FloorToInt(); sz += U.Z[i].FloorToInt(); }
            g = BestGallery(c.PlayerId, b, (int)(sx / units.Count), (int)(sz / units.Count));
            if (g == null) return;
            _nextGallery++;
            _galleries.Add(g);
        }
        g.WorkedAt = _sim.Tick;
        int crew = Crew(g);
        foreach (int i in units)
        {
            if (U.Job[i] == UnitJob.Undermine && U.JobTarget[i] == g.Id) continue;
            if (crew >= GalleryCrew) break;
            StartJob(i, UnitJob.Undermine, g.Id);
            SetPhase(i, JobPhase.ToWork);
            crew++;
        }
    }

    /// <summary>Sappers at work on gallery g.</summary>
    public int Crew(Gallery g)
    {
        int n = 0;
        for (int i = 0; i < U.Count; i++)
            if (U.Job[i] == UnitJob.Undermine && U.JobTarget[i] == g.Id) n++;
        return n;
    }

    /// <summary>True if step s can be taken up: the column its digger stands in is open (it is dug, or is the mouth).</summary>
    private bool Ready(Gallery g, int k)
    {
        var s = g._steps[k];
        if (s.Done) return false;
        // The step that dug the column it stands in must be done.
        for (int j = 0; j < k; j++)
        {
            var t = g._steps[j];
            if (t.X == s.StandX && t.Z == s.StandZ) return t.Done;
        }
        return true; // stands at the mouth
    }

    /// <summary>The step unit i is to work at: the first undone one that is ready and that no other sapper of the crew has taken.</summary>
    private int StepFor(Gallery g, int i)
    {
        int first = -1;
        for (int k = 0; k < g._steps.Count; k++)
        {
            if (!Ready(g, k)) continue;
            if (first < 0) first = k;
            bool taken = false;
            for (int j = 0; j < U.Count && !taken; j++)
                taken = j != i && U.Job[j] == UnitJob.Undermine && U.JobTarget[j] == g.Id && U.JobX[j] == k + 1;
            if (!taken) return k;
        }
        return first;
    }

    private void StepUndermine(int i)
    {
        var u = U;
        var g = GalleryById(u.JobTarget[i]);
        if (g == null || g.Stage != GalleryStage.Digging)
        {
            EndJob(i);
            return;
        }
        if (u.Phase[i] == JobPhase.Wait)
        {
            if (--u.JobTimer[i] > 0) return;
            SetPhase(i, JobPhase.ToWork);
        }
        int k = u.JobX[i] - 1;
        if (k < 0 || k >= g._steps.Count || g._steps[k].Done || u.Phase[i] == JobPhase.ToWork && !Ready(g, k))
        {
            k = StepFor(g, i);
            if (k < 0)
            {
                Wait(i); // the others are on the last steps: it waits its turn
                return;
            }
            u.JobX[i] = k + 1;
            SetPhase(i, JobPhase.ToWork);
        }
        var s = g._steps[k];
        int ux = u.X[i].FloorToInt(), uz = u.Z[i].FloorToInt();
        bool there = ux == s.StandX && uz == s.StandZ && u.Y[i] == s.StandY;
        if (u.Phase[i] == JobPhase.ToWork)
        {
            switch (Approach(i, there))
            {
                case Travel.Arrived:
                    u.JobMisses[i] = 0;
                    SetPhase(i, JobPhase.Working);
                    return;
                case Travel.NeedSpot:
                    if (Math.Abs(ux - s.StandX) + Math.Abs(uz - s.StandZ) == 1 && Walk.TryStep(World, ux, uz, u.Y[i], s.StandX, s.StandZ, out _))
                    {
                        // A short straight step into the column just dug; no flow field needed.
                        u.ClearFormation(i);
                        u.Order[i] = UnitOrder.Move;
                        u.OrderX[i] = s.StandX;
                        u.OrderZ[i] = s.StandZ;
                        u.Group[i] = 0;
                        u.ArriveRadius[i] = Fix64.FromRatio(3, 10);
                        u.Blocked[i] = 0;
                        u.Field[i] = 0;
                    }
                    else _sim.SendUnit(i, s.StandX, s.StandZ, s.StandY);
                    return;
                case Travel.Walking:
                    return;
            }
            if (++u.JobMisses[i] < MaxMisses) Wait(i);
            else EndJob(i);
            return;
        }

        // Working.
        if (!there)
        {
            SetPhase(i, JobPhase.ToWork);
            return;
        }
        g.WorkedAt = _sim.Tick;
        for (int y = s.Low; y <= s.High; y++)
        {
            var block = World.Get(s.X, y, s.Z);
            if (block == BlockType.Air) continue;
            if (block == BlockType.Water) return; // the gallery floods (StepGalleries)
            if (!CombatSystem.Tunnelable(block))
            {
                // Something it cannot dig in the way (bedrock, a building's block): the gallery can go no further.
                EndGallery(g, GalleryEnd.Abandoned);
                return;
            }
            int ticks = CombatSystem.DigTicks(block) * GalleryDigPercent / 100;
            ticks = Math.Max(1, ticks * 100 / Content.Units[u.Def[i]].WorkPercent * 100 / (100 + _sim.Combat.UndermineOf(i)));
            if (++u.JobTimer[i] < ticks) return;
            u.JobTimer[i] = 0;
            World.Set(s.X, y, s.Z, BlockType.Air);
            return;
        }
        if (s.Under && World.Get(s.X, s.Prop, s.Z) != BlockType.Prop)
        {
            var under = World.Get(s.X, s.Prop, s.Z);
            if (BlockInfo.IsBuilt(under))
            {
                EndGallery(g, GalleryEnd.Abandoned);
                return;
            }
            if (++u.JobTimer[i] < ByWork(i, PropTicks)) return;
            u.JobTimer[i] = 0;
            if (Take(u.Owner[i], Good.Wood, PropWood, (s.X, s.Z)) < PropWood)
            {
                Wait(i); // no wood left: it waits for some
                return;
            }
            Player(u.Owner[i]).Spent[(int)Good.Wood] += PropWood;
            // The ground the wall stands on is swapped for the prop at once: the wall never stands on nothing.
            World.Set(s.X, s.Prop, s.Z, BlockType.Prop);
        }
        s.Done = true;
        u.JobX[i] = 0;
        SetPhase(i, JobPhase.ToWork);
        foreach (var t in g._steps)
            if (!t.Done) return;
        Fire(g);
    }

    /// <summary>Every prop is in: they are set alight, and the crew walks back out past the mouth, clear of the smoke.</summary>
    private void Fire(Gallery g)
    {
        g.Stage = GalleryStage.Burning;
        g.FiredAt = _sim.Tick;
        g.BurnsAt = _sim.Tick + PropBurnTicks;
        for (int i = 0; i < U.Count; i++)
        {
            if (U.Job[i] != UnitJob.Undermine || U.JobTarget[i] != g.Id) continue;
            EndJob(i);
            int bx = g.MouthX - FireBack * g.DirX, bz = g.MouthZ - FireBack * g.DirZ;
            if (World.InBounds(bx, 1, bz) && Buildings.AtColumn(bx, bz) == null) _sim.SendUnit(i, bx, bz, Walk.GroundLevel(World, bx, bz));
            else _sim.SendUnit(i, g.MouthX, g.MouthZ, g.MouthY);
        }
        var (hx, hy, hz) = g.Heart;
        _sim.Events.GalleryFired(g.Owner, g, hx, hy, hz);
        // Smoke pours from the ground over it: the wall's owner, and anyone else hostile to the miners, is warned.
        for (int p = 0; p < Simulation.WildPlayer; p++)
        {
            if (p == g.Owner || !_sim.Truces.Hostile(p, g.Owner)) continue;
            if (p != g.Against && (!_sim.Match.InPlay(p) || !g.Heard(p) && !_sim.Vision.Sees(p, hx, hz))) continue;
            g.HeardBy |= 1 << p;
            _sim.Events.GalleryFired(p, g, hx, hy, hz);
        }
    }

    /// <summary>
    /// Once a tick: a gallery whose props have burnt through brings the wall down; one with water in it, or (before it is
    /// fired) an enemy of its owner in it, is spoiled; one nobody has dug at for <see cref="GalleryIdleTicks"/> is given up.
    /// Twice a second the wall's owner listens for it.
    /// </summary>
    private void StepGalleries()
    {
        if (_galleries.Count == 0) return;
        bool look = _sim.Tick % (Tps / 2) == 0;
        for (int k = _galleries.Count - 1; k >= 0; k--)
        {
            var g = _galleries[k];
            if (g.Stage == GalleryStage.Burning && _sim.Tick >= g.BurnsAt)
            {
                BringDown(g);
                continue;
            }
            if (!look) continue;
            if (Wet(g))
            {
                EndGallery(g, GalleryEnd.Flooded);
                continue;
            }
            if (g.Stage == GalleryStage.Digging)
            {
                if (BrokenInto(g))
                {
                    EndGallery(g, GalleryEnd.Countermined);
                    continue;
                }
                if (_sim.Tick - g.WorkedAt > GalleryIdleTicks)
                {
                    EndGallery(g, GalleryEnd.Abandoned);
                    continue;
                }
                Listen(g);
            }
        }
    }

    /// <summary>True if water stands in any dug column of the gallery.</summary>
    private bool Wet(Gallery g)
    {
        foreach (var s in g._steps)
        {
            if (!s.Done && World.Get(s.X, s.Low, s.Z) != BlockType.Water) continue;
            for (int y = s.Low; y <= s.High; y++)
                if (World.Get(s.X, y, s.Z) == BlockType.Water) return true;
        }
        return false;
    }

    /// <summary>True if a unit hostile to its owner (not a machine) stands in a dug column of the gallery, down in it.</summary>
    private bool BrokenInto(Gallery g)
    {
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || !_sim.Truces.Hostile(u.Owner[i], g.Owner)) continue;
            if (Content.Units[u.Def[i]].Machine || Content.Units[u.Def[i]].Flight != null) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if (Math.Abs(x - g.MouthX) > GalleryLead + GalleryThick + 2 || Math.Abs(z - g.MouthZ) > GalleryLead + GalleryThick + 2) continue;
            foreach (var s in g._steps)
                if (s.Done && s.X == x && s.Z == z && u.Y[i] >= s.Low && u.Y[i] <= s.High) return true;
        }
        return false;
    }

    /// <summary>The wall's owner (and anyone else hostile to the miners) hears the digging once the miners are under the wall, if near enough to hear it.</summary>
    private void Listen(Gallery g)
    {
        if (!g.UnderWall) return;
        var (hx, hy, hz) = g.Heart;
        for (int p = 0; p < Simulation.WildPlayer; p++)
        {
            if (p == g.Owner || g.Heard(p) || !_sim.Truces.Hostile(p, g.Owner)) continue;
            if (p != g.Against && (!_sim.Match.InPlay(p) || !_sim.Vision.Sees(p, hx, hz))) continue;
            if (!_sim.Vision.Hears(p, hx, hz)) continue;
            g.HeardBy |= 1 << p;
            _sim.Events.GalleryHeard(p, g, hx, hy, hz);
        }
    }

    /// <summary>The props have burnt through: they are gone, and the wall over them falls into the gallery, undermined.</summary>
    private void BringDown(Gallery g)
    {
        foreach (var s in g._steps)
        {
            if (!s.Under) continue;
            if (Buildings.At(s.X, s.Prop + 1, s.Z) is { } b)
            {
                b.LastHitKind = HitKind.Undermine;
                b.LastHitBy = g.Owner;
                b.LastHit = _sim.Tick;
                b.LastHurt = _sim.Tick;
                b.LastFromX2 = (s.X - g.DirX) * 2 + 1;
                b.LastFromZ2 = (s.Z - g.DirZ) * 2 + 1;
            }
        }
        foreach (var s in g._steps)
            if (s.Under && World.Get(s.X, s.Prop, s.Z) == BlockType.Prop) World.Set(s.X, s.Prop, s.Z, BlockType.Air);
        GalleriesBrought++;
        EndGallery(g, GalleryEnd.Brought);
    }

    /// <summary>The gallery comes to an end: spoiled props are rammed back to earth; its crew stops; both sides are told.</summary>
    private void EndGallery(Gallery g, GalleryEnd end)
    {
        if (end is GalleryEnd.Countermined or GalleryEnd.Flooded)
            foreach (var s in g._steps)
                if (s.Under && World.Get(s.X, s.Prop, s.Z) == BlockType.Prop) World.Set(s.X, s.Prop, s.Z, BlockType.Soil);
        for (int i = 0; i < U.Count; i++)
            if (U.Job[i] == UnitJob.Undermine && U.JobTarget[i] == g.Id) EndJob(i);
        _galleries.Remove(g);
        _galleryEnds.Add((g.Id, g.Owner, g.Against, end));
        if (_galleryEnds.Count > 32) _galleryEnds.RemoveAt(0);
        var (hx, hy, hz) = g.Heart;
        _sim.Events.GalleryEnded(g.Owner, g, end, hx, hy, hz);
        if (end != GalleryEnd.Abandoned && (g.Heard(g.Against) || end != GalleryEnd.Brought))
            _sim.Events.GalleryEnded(g.Against, g, end, hx, hy, hz);
    }

    private void MixGalleries(ref ulong h)
    {
        if (_galleries.Count == 0 && GalleriesBrought == 0) return; // matches without mines hash as before
        foreach (var g in _galleries) g.Mix(ref h);
        h = (h ^ (ulong)GalleriesBrought) * 1099511628211UL;
    }
}
