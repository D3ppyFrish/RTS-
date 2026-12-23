using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;

namespace Rts.Game;

/// <summary>Townsfolk and their animals (see <see cref="TownLife"/>): where each goes, and how it is drawn.</summary>
public partial class TownLife
{
    private enum Doing : byte { Inside, Walking, Standing, Cheering }

    private sealed class Folk
    {
        public int Id;
        public float X, Z, Y, Yaw;
        public readonly List<int> Path = new();
        public Doing Doing;
        public float Timer, Speed, Phase, Stride, Shown;
        /// <summary>The place it walks to (index into the town's places), or -1 for a spot on the street.</summary>
        public int To = -1, Home = -1;
        /// <summary>Where it goes in when it gets there.</summary>
        public bool GoingIn, Fleeing, Owl;
        /// <summary>A little to the side of the middle of each cell, so folk on one way do not walk in single file.</summary>
        public float SideX, SideZ;
        public float FaceX = float.NaN, FaceZ;
    }

    /// <summary>Folk in or out of their homes until there are <paramref name="want"/> of them.</summary>
    private void Populate(Town t, int want, TownLifeLevel level)
    {
        if (t.Homes.Count == 0) want = 0;
        while (t.Folk.Count > want) t.Folk.RemoveAt(t.Folk.Count - 1);
        while (t.Folk.Count < want)
        {
            var f = new Folk
            {
                Id = -300000 - _nextId++,
                Home = t.Homes[RandInt(t.Homes.Count)],
                Doing = Doing.Inside,
                Timer = Rand() * 6f, // not all out of the door at once
                SideX = (Rand() - 0.5f) * 0.5f,
                SideZ = (Rand() - 0.5f) * 0.5f,
                Owl = Rand() < t.Look.NightOwls,
            };
            t.Folk.Add(f);
        }
        foreach (var f in t.Folk)
            if (f.Home < 0 || f.Home >= t.Places.Count || t.Places[f.Home].Kind is not (PlaceKind.Home or PlaceKind.Hall))
                f.Home = t.Homes.Count > 0 ? t.Homes[RandInt(t.Homes.Count)] : -1;
        int animals = level == TownLifeLevel.Full ? t.Look.Animals.Length : (t.Look.Animals.Length + 1) / 2;
        animals = Math.Min(animals, 2 + t.Homes.Count * 2);
        if (t.Homes.Count == 0) animals = 0;
        while (t.Critters.Count > animals) t.Critters.RemoveAt(t.Critters.Count - 1);
        while (t.Critters.Count < animals)
        {
            var kind = t.Look.Animals[t.Critters.Count];
            int anchor = kind == Beast.Hen ? t.Homes[RandInt(t.Homes.Count)] : t.Places.FindIndex(p => p.Building == t.Hall);
            int door = anchor >= 0 ? Door(t, anchor) : -1;
            if (door < 0) break;
            var c = new Critter { Kind = kind, Id = -400000 - _nextId++, Anchor = anchor, Timer = Rand() * 3f };
            (c.X, c.Z) = CentreOf(t, door);
            c.Y = t.H[door];
            if (kind == Beast.Deer)
            {
                // At the edge of town, grazing.
                int edge = RandomOpenCell(t, t.CX + (Rand() < 0.5f ? -1 : 1) * (Reach - 8), t.CZ + RandInt(13) - 6, 5);
                if (edge >= 0) { (c.X, c.Z) = CentreOf(t, edge); c.Y = t.H[edge]; }
            }
            (c.HomeX, c.HomeZ) = (c.X, c.Z);
            t.Critters.Add(c);
        }
    }

    private (float X, float Z) CentreOf(Town t, int cell) => (t.X0 + cell % N + 0.5f, t.Z0 + cell / N + 0.5f);

    private int CellUnder(Town t, float x, float z) => Cell(t, (int)MathF.Floor(x), (int)MathF.Floor(z)) ?? -1;

    private void StepFolk(Town t, Folk f, float dt, bool night, bool dusk, bool wet)
    {
        // Home at night, all but the night owls (and they too where the faction keeps early hours).
        bool homeTime = night && (!f.Owl || t.Look.AllInAtNight);
        if (t.Raid)
        {
            // Everyone indoors, at a run, to the nearest door.
            if (f.Doing == Doing.Inside) return;
            if (!f.Fleeing)
            {
                f.Fleeing = true;
                f.GoingIn = true;
                int here = CellUnder(t, f.X, f.Z);
                f.To = Nearest(t, here, t.Homes);
                f.Path.Clear();
                if (f.To < 0 || !FindWay(t, here, f.To, -1, f.Path)) { GoIn(f); return; }
                f.Doing = Doing.Walking;
            }
            Walk(t, f, dt, Run);
            return;
        }
        f.Fleeing = false;
        switch (f.Doing)
        {
            case Doing.Inside:
                f.Timer -= dt;
                if (f.Timer > 0f) return;
                if (t.Cheer > 0f) { ComeOut(t, f); Head(t, f, Pick(t.Gathers), goIn: false); return; }
                if (homeTime) { f.Timer = 5f + Rand() * 10f; return; }
                ComeOut(t, f);
                Next(t, f, night);
                return;
            case Doing.Walking:
                if (t.Cheer > 0f && !f.GoingIn && (f.To < 0 || !t.Gathers.Contains(f.To))) { Head(t, f, Pick(t.Gathers), goIn: false); return; }
                if (homeTime && !f.GoingIn) { Head(t, f, f.Home, goIn: true); return; }
                Walk(t, f, dt, t.Cheer > 0f || wet || dusk ? Hurry : Stroll);
                return;
            case Doing.Standing:
            case Doing.Cheering:
                f.Timer -= dt;
                if (t.Cheer > 0f)
                {
                    if (f.Doing != Doing.Cheering && f.To >= 0 && t.Gathers.Contains(f.To)) f.Doing = Doing.Cheering;
                    else if (f.Doing != Doing.Cheering) { Head(t, f, Pick(t.Gathers), goIn: false); return; }
                    // Turned to the hall or market, cheering.
                    return;
                }
                if (f.Doing == Doing.Cheering) { f.Doing = Doing.Standing; f.Timer = Rand() * 3f; }
                if (homeTime) { Head(t, f, f.Home, goIn: true); return; }
                if (f.Timer <= 0f) Next(t, f, night);
                return;
        }
    }

    /// <summary>Where it goes next: by day the market, the well, a fire, a workshop, a neighbour's door, or along the street; by night (an owl) a fire.</summary>
    private void Next(Town t, Folk f, bool night)
    {
        if (night && t.Fires.Count > 0) { Head(t, f, Pick(t.Fires), goIn: false); return; }
        float r = Rand();
        if (r < 0.15f) { Head(t, f, f.Home, goIn: true); return; }
        if (r < 0.3f && t.Homes.Count > 1) { Head(t, f, Pick(t.Homes), goIn: Rand() < 0.4f); return; }
        if (r < 0.85f && t.Spots.Count > 0) { Head(t, f, Pick(t.Spots), goIn: false); return; }
        // A wander along the street.
        int here = CellUnder(t, f.X, f.Z);
        int goal = RandomOpenCell(t, (int)f.X, (int)f.Z, 7);
        f.To = -1;
        f.GoingIn = false;
        if (goal >= 0 && FindWay(t, here, -1, goal, f.Path)) f.Doing = Doing.Walking;
        else Stand(f, 2f + Rand() * 3f);
    }

    private int Pick(List<int> places) => places.Count == 0 ? -1 : places[RandInt(places.Count)];

    private void Head(Town t, Folk f, int place, bool goIn)
    {
        if (place < 0) { Stand(f, 3f); return; }
        int here = CellUnder(t, f.X, f.Z);
        f.To = place;
        f.GoingIn = goIn;
        if (here >= 0 && FindWay(t, here, place, -1, f.Path))
        {
            f.Doing = f.Path.Count == 0 ? Arrive(t, f) : Doing.Walking;
            return;
        }
        // Nowhere to go from here: in it goes (if it can), or it stands.
        if (goIn) GoIn(f);
        else Stand(f, 3f);
    }

    private void Walk(Town t, Folk f, float dt, float speed)
    {
        f.Speed = Mathf.MoveToward(f.Speed, speed, dt * 4f);
        float left = f.Speed * dt;
        while (left > 0f && f.Path.Count > 0)
        {
            int c = f.Path[^1];
            var (cx, cz) = CentreOf(t, c);
            cx += f.SideX;
            cz += f.SideZ;
            float dx = cx - f.X, dz = cz - f.Z, d = MathF.Sqrt(dx * dx + dz * dz);
            if (t.H[c] < 0) { f.Path.Clear(); break; } // built over since
            if (d <= left)
            {
                (f.X, f.Z) = (cx, cz);
                left -= d;
                f.Path.RemoveAt(f.Path.Count - 1);
                continue;
            }
            f.X += dx / d * left;
            f.Z += dz / d * left;
            f.Yaw = Turn(f.Yaw, MathF.Atan2(dx, dz), dt);
            left = 0f;
        }
        if (f.Path.Count == 0) f.Doing = Arrive(t, f);
    }

    private Doing Arrive(Town t, Folk f)
    {
        f.Path.Clear();
        if (f.GoingIn) { GoIn(f); return Doing.Inside; }
        // Face what it came to see: the stall, the well, the fire, or the hall it cheers.
        if (f.To >= 0 && f.To < t.Places.Count)
        {
            var p = t.Places[f.To];
            (f.FaceX, f.FaceZ) = ((p.X0 + p.X1 + 1) * 0.5f, (p.Z0 + p.Z1 + 1) * 0.5f);
        }
        else f.FaceX = float.NaN;
        f.Timer = t.Fires.Contains(f.To) ? 12f + Rand() * 20f : 3f + Rand() * 9f;
        f.Speed = 0f;
        return t.Cheer > 0f && f.To >= 0 && t.Gathers.Contains(f.To) ? Doing.Cheering : Doing.Standing;
    }

    private void Stand(Folk f, float seconds)
    {
        f.Path.Clear();
        f.Doing = Doing.Standing;
        f.Timer = seconds;
        f.FaceX = float.NaN;
        f.Speed = 0f;
    }

    private void GoIn(Folk f)
    {
        f.Path.Clear();
        f.Doing = Doing.Inside;
        f.Timer = 8f + Rand() * 25f;
        f.Speed = 0f;
        f.Shown = 0f;
    }

    private void ComeOut(Town t, Folk f)
    {
        int door = f.Home >= 0 ? Door(t, f.Home) : -1;
        if (door < 0) door = RandomOpenCell(t, t.CX, t.CZ, 6);
        if (door < 0) { f.Timer = 5f; return; }
        (f.X, f.Z) = CentreOf(t, door);
        f.Y = t.H[door];
        var home = t.Places[Math.Max(0, f.Home)];
        f.Yaw = MathF.Atan2(f.X - (home.X0 + home.X1 + 1) * 0.5f, f.Z - (home.Z0 + home.Z1 + 1) * 0.5f);
        f.Doing = Doing.Standing;
        f.Timer = 0.5f;
        f.Path.Clear();
    }

    /// <summary>The place of <paramref name="places"/> nearest cell <paramref name="from"/>, as the crow flies; -1 if none.</summary>
    private int Nearest(Town t, int from, List<int> places)
    {
        if (from < 0) return places.Count > 0 ? places[0] : -1;
        int x = t.X0 + from % N, z = t.Z0 + from / N;
        int best = -1, bestD = int.MaxValue;
        foreach (int k in places)
        {
            var p = t.Places[k];
            int dx = Math.Max(0, Math.Max(p.X0 - x, x - p.X1)), dz = Math.Max(0, Math.Max(p.Z0 - z, z - p.Z1));
            if (dx * dx + dz * dz < bestD) (best, bestD) = (k, dx * dx + dz * dz);
        }
        return best;
    }

    private static float Turn(float yaw, float target, float dt)
    {
        float diff = Mathf.Wrap(target - yaw, -Mathf.Pi, Mathf.Pi);
        return yaw + diff * (1f - MathF.Exp(-dt * 10f));
    }

    private void DrawFolk(Town t, Folk f, float dt)
    {
        float bs = ChunkMesher.BlockSize;
        int cell = CellUnder(t, f.X, f.Z);
        float ground = cell >= 0 && t.H[cell] >= 0 ? t.H[cell] : f.Y;
        f.Y = Mathf.Lerp(f.Y, ground, 1f - MathF.Exp(-dt * 12f));
        bool walking = f.Doing == Doing.Walking && f.Speed > 0.05f;
        f.Stride = Mathf.MoveToward(f.Stride, walking ? 1f : 0f, dt * 5f);
        f.Phase = Mathf.PosMod(f.Phase + f.Speed * dt * Mathf.Tau / _units.StrideBlocks(t.FolkModel), Mathf.Tau);
        if (!walking && !float.IsNaN(f.FaceX)) f.Yaw = Turn(f.Yaw, MathF.Atan2(f.FaceX - f.X, f.FaceZ - f.Z), dt);
        var mo = new DetailedUnits.Motion { Finisher = -1, Since = 100f, Walk = f.Phase, Stride = f.Stride, Speed = f.Speed * bs };
        float hop = 0f;
        if (f.Doing == Doing.Cheering)
        {
            // Arms up and down, now and then a little jump: each in their own time.
            float beat = _time * 3.1f + (f.Id & 31) * 0.7f;
            mo.Flourish = 0.55f + 0.45f * MathF.Sin(beat);
            hop = 0.18f * MathF.Max(0f, MathF.Sin(beat * 0.5f + 1f)) * (((f.Id >> 1) & 1) == 0 ? 1f : 0f);
        }
        var at = new Vector3(f.X * bs, (f.Y + hop) * bs, f.Z * bs);
        _units.Extras.Add(new UnitRenderer.Extra(t.FolkModel, at, f.Yaw, t.Look.Clothes(UnitRenderer.TeamColors[t.Owner & 7], f.Id), mo, f.Id));
    }

    // ---- Animals ---------------------------------------------------------------------------------------------

    private enum Beast : byte { Hen, Dog, Boar, Deer, Pony, Wisp }

    private sealed class Critter
    {
        public Beast Kind;
        public int Id, Anchor;
        public float X, Z, Y, Yaw, HomeX, HomeZ;
        public float TX = float.NaN, TZ;
        public float Timer, Speed, Phase, Stride;
        public bool Hidden;
    }

    private void StepCritter(Town t, Critter c, float dt, bool night)
    {
        bool roost = night && c.Kind is Beast.Hen;
        c.Hidden = roost || (t.Raid && c.Kind is Beast.Pony or Beast.Deer && c.Timer < -2f);
        if (c.Hidden) { c.TX = float.NaN; return; }
        // In a raid hens scatter and the rest bolt about; deer and ponies run off out of sight.
        float pace = c.Kind switch { Beast.Hen => 1.1f, Beast.Dog => 2.2f, Beast.Boar => 1.2f, Beast.Deer => 1.0f, Beast.Pony => 1.0f, _ => 0.8f };
        float range = c.Kind switch { Beast.Hen => 4f, Beast.Dog => 9f, Beast.Deer => 4f, Beast.Wisp => 10f, _ => 6f };
        if (t.Raid) { pace *= 2.6f; range *= 1.5f; }
        c.Timer -= dt;
        if (float.IsNaN(c.TX))
        {
            c.Speed = Mathf.MoveToward(c.Speed, 0f, dt * 6f);
            if (c.Timer > 0f) return;
            // Pick a spot within range of home that it can get to in a straight line.
            float tx = c.HomeX + (Rand() * 2f - 1f) * range, tz = c.HomeZ + (Rand() * 2f - 1f) * range;
            if (c.Kind == Beast.Dog && t.Folk.Count > 0 && Rand() < 0.5f && t.Folk[RandInt(t.Folk.Count)] is { Doing: not Doing.Inside } friend)
                (tx, tz) = (friend.X + 0.8f, friend.Z + 0.6f); // trotting after somebody
            if (Straight(t, c.X, c.Z, tx, tz) || c.Kind == Beast.Wisp) (c.TX, c.TZ) = (tx, tz);
            else c.Timer = 0.3f;
            return;
        }
        c.Speed = Mathf.MoveToward(c.Speed, pace, dt * 5f);
        float dx = c.TX - c.X, dz = c.TZ - c.Z, d = MathF.Sqrt(dx * dx + dz * dz);
        float step = c.Speed * dt;
        if (d <= step || (c.Kind != Beast.Wisp && !Straight(t, c.X, c.Z, c.X + dx / d * 0.6f, c.Z + dz / d * 0.6f)))
        {
            if (d <= step) (c.X, c.Z) = (c.TX, c.TZ);
            c.TX = float.NaN;
            // Hens peck about where they stop, dogs sit a while, the rest graze or stand.
            c.Timer = t.Raid ? Rand() * 0.4f : c.Kind switch { Beast.Hen => 1.5f + Rand() * 3f, Beast.Dog => 3f + Rand() * 8f, _ => 4f + Rand() * 10f };
            return;
        }
        c.X += dx / d * step;
        c.Z += dz / d * step;
        c.Phase = Mathf.PosMod(c.Phase + step * Mathf.Tau / 1.2f, Mathf.Tau);
        c.Yaw = Turn(c.Yaw, MathF.Atan2(dx, dz), dt);
    }

    /// <summary>Whether an animal can trot from one place to another without climbing a wall.</summary>
    private bool Straight(Town t, float x0, float z0, float x1, float z1)
    {
        int prev = CellUnder(t, x0, z0);
        if (prev < 0 || !Open(t, prev)) return false;
        float len = MathF.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0));
        int steps = Math.Max(1, (int)(len * 2f));
        for (int k = 1; k <= steps; k++)
        {
            float u = k / (float)steps;
            int c = CellUnder(t, x0 + (x1 - x0) * u, z0 + (z1 - z0) * u);
            if (c < 0 || !Open(t, c) || Math.Abs(t.H[c] - t.H[prev]) > 1) return false;
            prev = c;
        }
        return true;
    }

    private void DrawCritter(Town t, Critter c)
    {
        float bs = ChunkMesher.BlockSize;
        int cell = CellUnder(t, c.X, c.Z);
        float ground = cell >= 0 && t.H[cell] >= 0 ? t.H[cell] : c.Y;
        c.Y = Mathf.Lerp(c.Y, ground, 0.3f);
        bool moving = !float.IsNaN(c.TX) && c.Speed > 0.05f;
        float tip = 0f, tall = 1f, lift = 0f;
        string model;
        switch (c.Kind)
        {
            case Beast.Hen:
                model = HenModel;
                // Pecking at the ground while it stands, bobbing as it runs.
                if (!moving) tip = 0.75f * MathF.Max(0f, MathF.Sin(_time * 7f + c.Id * 1.3f)) * (MathF.Sin(_time * 0.9f + c.Id) > 0.1f ? 1f : 0f);
                else lift = 0.06f * MathF.Abs(MathF.Sin(_time * 18f + c.Id));
                break;
            case Beast.Dog:
                model = DogModel;
                if (moving) lift = 0.05f * MathF.Abs(MathF.Sin(_time * 14f + c.Id));
                else if (c.Timer > 2f) tall = 0.82f; // sitting
                break;
            case Beast.Wisp:
                model = "wisp";
                lift = 1.1f + 0.25f * MathF.Sin(_time * 1.7f + c.Id);
                break;
            default:
                model = c.Kind switch { Beast.Boar => "boar", Beast.Deer => "deer", _ => "pack_pony" };
                break;
        }
        if (!_units.CanDraw(model)) return;
        c.Stride = moving ? 1f : 0f;
        var mo = new DetailedUnits.Motion { Finisher = -1, Since = 100f, Walk = c.Phase, Stride = c.Stride, Speed = c.Speed * bs };
        var at = new Vector3(c.X * bs, (c.Y + lift) * bs, c.Z * bs);
        _units.Extras.Add(new UnitRenderer.Extra(model, at, c.Yaw, UnitRenderer.TeamColors[t.Owner & 7], mo, c.Id, tip, tall));
    }
}
