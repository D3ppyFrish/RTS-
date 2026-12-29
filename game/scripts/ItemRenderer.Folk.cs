using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// The people at the camps out in the wild: a mercenary company round its fire, a lost band at theirs, a quest giver by
/// the lantern, the merchants of a stranded wagon and the folk of a travelling fair. Look only: the rules know the
/// camps, not who sits at them. They are drawn as units are, on their models' own bones, and pass the time: sat on logs
/// they warm their hands, drink, talk to whoever sits beside them and put an edge on their blades; the captain walks up and
/// down before the tent, one goes round on watch, and by night half of them turn in. Someone of yours coming near is
/// looked at, called over with a wave and talked to; a giver whose quest you take shows you the way with an arm, and a
/// company whose captain has fallen sits and stands with bowed heads. At a fair the keepers cry their wares, a juggler
/// keeps three balls in the air and visitors go from stall to stall. (--camp-folk=off leaves the camps empty.)
/// </summary>
public partial class ItemRenderer
{
    /// <summary>Whether the camps have anybody in them (--camp-folk=off).</summary>
    public static bool CampFolk = true;

    /// <summary>How near (blocks) one of yours is noticed by those at a camp, and spoken to rather than waved at.</summary>
    private const float Notice = 15f, Speaking = 6f;
    /// <summary>Blocks a second they walk at.</summary>
    private const float Amble = 1.7f;

    private enum Part : byte { Captain, Sitter, Talker, Watch, Rider, Warmer, Giver, Keeper, Juggler, Visitor, Onlooker }
    private enum Pastime : byte { Gaze, Warm, Drink, Whet, Talk, Listen, Look }

    private sealed class Folk
    {
        public int Id;
        public string Model = "";
        public Color Clothes;
        public Part Part;
        /// <summary>Where they are and belong, in blocks from the middle of the camp; which way they face there (radians, NaN: the middle).</summary>
        public Vector2 At, Home;
        public float HomeYaw = float.NaN;
        /// <summary>Where they sleep, if they have a place to, and where they go to and fro.</summary>
        public Vector2? Bed;
        public Vector2[] Rounds = Array.Empty<Vector2>();
        public int Next;
        public bool Seat, FreeHand, Blade;
        public Folk? Beside;
        public Pastime Doing;
        public float Timer, Yaw, Speed, Stride, Phase, Asleep, Cheer, Seen;
        public DetailedUnits.Leisure Now;
    }

    private sealed class Camp
    {
        public readonly List<Folk> People = new();
        /// <summary>What the people were made for: made anew when it changes.</summary>
        public int Key = int.MinValue;
        public Vector3 Middle;
        /// <summary>Blocks from its middle nobody walks into: the fire, or a fair's heap of crates.</summary>
        public float Clear = 1.35f;
        /// <summary>One of yours near it, in blocks from its middle, and how long there has been.</summary>
        public Vector2? Guest;
        public float Scan, GuestFor;
        public bool Mourning, Eager, Rise;
        /// <summary>Seconds left of a giver showing the way, and which way.</summary>
        public float Show, ShowYaw;
        public bool Taken, Done;
        public readonly List<Node3D> Things = new();
        /// <summary>Whether its logs and bedrolls show just now.</summary>
        public bool Shown;
    }

    private readonly Dictionary<int, Camp> _peopled = new();
    private readonly Random _folkRandom = new(20261229);
    private int _nextFolk;
    private float _folkTime;
    private MultiMesh? _cups, _balls;
    private readonly List<(Vector3 At, float Yaw, float Tip)> _cupsNow = new();
    private readonly List<(Vector3 At, Color Colour)> _ballsNow = new();
    private readonly Dictionary<int, (Vector3 Weapon, Vector3 Free)> _tossers = new();
    private int _folkDrawn, _folkSat, _folkTalking, _folkAsleep, _folkWalking, _folkWaving, _folkBowed, _folkPointed;

    private float Rand() => (float)_folkRandom.NextDouble();

    /// <summary>What the people at the camps are at, for the scripted checks.</summary>
    public string DescribeFolk() =>
        $"camp_folk={_folkDrawn} folk_sat={_folkSat} folk_talking={_folkTalking} folk_asleep={_folkAsleep} folk_walking={_folkWalking} " +
        $"folk_waving={_folkWaving} folk_bowed={_folkBowed} folk_pointed={_folkPointed} folk_cups={_cupsNow.Count} folk_juggled={_ballsNow.Count} " +
        $"wagons_at={string.Join(";", _sim.Quests.Quests.Where(q => q.Def.Kind == QuestKind.Caravan).Select(q => $"{q.GoalX},{q.GoalZ}"))}";

    /// <summary>
    /// Moves the people at every camp you have seen on by <paramref name="dt"/> seconds of game time and hands them to the
    /// unit renderer for this frame. Call after the townsfolk and before the units are drawn.
    /// </summary>
    public void AddFolk(float dt, UnitRenderer units)
    {
        _folkDrawn = _folkSat = _folkTalking = _folkAsleep = _folkWalking = _folkWaving = _folkBowed = 0;
        _cupsNow.Clear();
        _ballsNow.Clear();
        if (!CampFolk || _sim == null) return;
        dt = Math.Clamp(dt, 0f, 0.25f);
        _folkTime += dt;
        float s = ChunkMesher.BlockSize;
        int me = PlayerControl.LocalPlayer;
        foreach (var camp in _peopled.Values) camp.Shown = false;
        for (int k = 0; k < _sim.Mercs.Companies.Count; k++)
        {
            var co = _sim.Mercs.Companies[k];
            bool home = co.State is CompanyState.Camped or CompanyState.Broken;
            if (co.Y * s > _sliceY || !_fog.HasSeen(co.X, co.Z)) continue;
            if (!home)
            {
                // Their tents stay while they are away, and what lies about them.
                if (_peopled.TryGetValue(1000 + k, out var left)) left.Shown = true;
                continue;
            }
            int at = co.State == CompanyState.Camped ? co.AtCamp + 1 : co.AtCamp;
            var camp = CampAt(1000 + k, co.X, co.Y, co.Z, (at << 1) | (co.State == CompanyState.Broken ? 1 : 0), out bool fresh);
            if (fresh) Muster(camp, co, units);
            camp.Mourning = co.State == CompanyState.Broken;
            camp.Eager = !camp.Mourning;
            StepCamp(camp, dt, units);
        }
        foreach (var band in _sim.Bands.Bands)
        {
            if (band.Joined || band.Y * s > _sliceY || !_fog.HasSeen(band.X, band.Z)) continue;
            var camp = CampAt(2000 + band.Index, band.X, band.Y, band.Z, band.Def.Workers, out bool fresh);
            if (fresh) Wanderers(camp, band, units);
            camp.Eager = camp.Rise = true;
            StepCamp(camp, dt, units);
        }
        foreach (var q in _sim.Quests.Quests)
        {
            if (q.Y * s <= _sliceY && _fog.HasSeen(q.X, q.Z))
            {
                var camp = CampAt(3000 + q.Index, q.X, q.Y, q.Z, 0, out bool fresh);
                bool mine = q.Has(me);
                if (fresh) (camp.Taken, camp.Done) = (mine, !q.Open);
                if (fresh) Giver(camp, q, units);
                camp.Eager = q.Open && !mine;
                if (mine && !camp.Taken && q.Open)
                {
                    var (gx, _, gz) = _sim.Quests.Goal(q, me);
                    (camp.Show, camp.ShowYaw) = (7f, MathF.Atan2(gx - q.X, gz - q.Z));
                    _folkPointed++;
                }
                if (!q.Open && !camp.Done && q.DoneBy == me) foreach (var f in camp.People) f.Cheer = 5f;
                (camp.Taken, camp.Done) = (mine, !q.Open);
                camp.Show = Math.Max(0f, camp.Show - dt);
                StepCamp(camp, dt, units);
            }
            if (q.Def.Kind != QuestKind.Caravan || q.GoalY * s > _sliceY || !_fog.HasSeen(q.GoalX, q.GoalZ)) continue;
            if (!q.Open)
            {
                // Gone; the wagon stands until you look away from it, unless you saw them off yourself.
                if (_peopled.TryGetValue(4000 + q.Index, out var left)) left.Shown = !_fog.Sees(q.GoalX, q.GoalZ) && q.DoneBy != me;
            }
            else
            {
                var camp = CampAt(4000 + q.Index, q.GoalX, q.GoalY, q.GoalZ, 0, out bool fresh);
                if (fresh) Stranded(camp, q, units);
                camp.Eager = camp.Rise = true;
                camp.Mourning = camp.Guest == null;
                StepCamp(camp, dt, units);
            }
        }
        if (_sim.Happenings.Current is { X: >= 0 } we && we.Def.Kind == WorldEventKind.Fair && we.On && we.Y * s <= _sliceY)
        {
            var camp = CampAt(5000, we.X, we.Y, we.Z, we.Index, out bool fresh);
            if (fresh) Fair(camp, units);
            camp.Eager = true;
            StepCamp(camp, dt, units);
        }
        foreach (var camp in _peopled.Values)
            foreach (var t in camp.Things) t.Visible = camp.Shown;
        DrawThings();
    }

    /// <summary>The camp of that number, its people taken away if it has moved or they are no longer those it had.</summary>
    private Camp CampAt(int number, int x, int y, int z, int key, out bool fresh)
    {
        if (!_peopled.TryGetValue(number, out var camp)) _peopled[number] = camp = new Camp();
        float s = ChunkMesher.BlockSize;
        var middle = new Vector3((x + 0.5f) * s, y * s, (z + 0.5f) * s);
        fresh = camp.Key != key || camp.Middle != middle;
        camp.Shown = true;
        if (!fresh) return camp;
        foreach (var t in camp.Things) t.QueueFree();
        camp.Things.Clear();
        camp.People.Clear();
        (camp.Key, camp.Middle, camp.Guest, camp.Scan) = (key, middle, null, 0f);
        return camp;
    }

    private Folk Settle(Camp camp, Part part, string model, Color clothes, Vector2 home, UnitRenderer units, float yaw = float.NaN)
    {
        string plain = model.Split('+')[0]; // "+bare": with nothing in their hands
        if (!units.CanDraw(plain)) model = plain = "worker";
        units.AddModel(model, UnitModels.Build(plain)); // for those too far off to be drawn on their bones
        bool bones = units.HandsOf(model, out bool free, out bool blade);
        var f = new Folk
        {
            Id = -700000 - _nextFolk++, Part = bones ? part : Part.Rider, Model = model, Clothes = clothes, At = home, Home = home, HomeYaw = yaw,
            FreeHand = free, Blade = blade, Timer = 1f + 5f * Rand(), Next = 0,
        };
        f.Yaw = HomeYaw(f);
        camp.People.Add(f);
        return f;
    }

    private static float HomeYaw(Folk f) => float.IsNaN(f.HomeYaw) ? MathF.Atan2(-f.Home.X, -f.Home.Y) : f.HomeYaw;

    private static Vector2 Round(float degrees, float r) => new Vector2(MathF.Cos(Mathf.DegToRad(degrees)), MathF.Sin(Mathf.DegToRad(degrees))) * r;

    /// <summary>A log to sit on, <paramref name="degrees"/> round the fire; two can sit on it, beside each other.</summary>
    private (Vector2, Vector2) Log(Camp camp, float degrees, float r, float seat, UnitRenderer units)
    {
        float s = ChunkMesher.BlockSize, a = Mathf.DegToRad(degrees);
        var at = Round(degrees, r);
        var along = new Vector2(-MathF.Sin(a), MathF.Cos(a));
        var place = camp.Middle + new Vector3(at.X * s, 0f, at.Y * s);
        place.Y = units.LandNear(place);
        var log = new Node3D { Position = place, Rotation = new Vector3(0f, -a, 0f) }; // its length lies along its own z
        float thick = seat * 0.5f;
        log.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = thick * 0.95f, BottomRadius = thick * 1.08f, Height = 2.3f * s, RadialSegments = 8, Rings = 1 },
            MaterialOverride = Matte(new Color(0.34f, 0.23f, 0.14f)),
            Position = new Vector3(0f, thick, 0f),
            Rotation = new Vector3(MathF.PI / 2f, 0f, 0f),
        });
        foreach (float end in new[] { -1f, 1f })
            log.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = thick * 0.86f, BottomRadius = thick * 0.86f, Height = 0.02f * s, RadialSegments = 8, Rings = 1 },
                MaterialOverride = Matte(new Color(0.72f, 0.56f, 0.36f)),
                Position = new Vector3(0f, thick, end * 1.155f * s),
                Rotation = new Vector3(MathF.PI / 2f, 0f, 0f),
            });
        AddChild(log);
        camp.Things.Add(log);
        return (at - along * 0.58f, at + along * 0.58f);
    }

    /// <summary>A bedroll whose foot is at <paramref name="at"/>, its head away from the fire.</summary>
    private void Bedroll(Camp camp, Vector2 at, Color colour, UnitRenderer units)
    {
        float s = ChunkMesher.BlockSize;
        var way = at.Normalized();
        var mid = at + way * 1.1f;
        var place = camp.Middle + new Vector3(mid.X * s, 0f, mid.Y * s);
        // Laid along the ground, whichever way that slopes.
        var out_ = new Vector3(way.X, 0f, way.Y) * (1.25f * s);
        float head = units.LandNear(place + out_), foot = units.LandNear(place - out_);
        place.Y = Math.Max(0.5f * (head + foot), units.LandNear(place)) + 0.03f * s;
        var roll = new Node3D { Position = place, Rotation = new Vector3(-MathF.Atan2(head - foot, 2.5f * s), MathF.Atan2(way.X, way.Y), 0f) };
        Box(roll, new Vector3(1.05f * s, 0.10f * s, 2.5f * s), new Vector3(0f, 0.05f * s, 0f), colour);
        Box(roll, new Vector3(0.85f * s, 0.18f * s, 0.42f * s), new Vector3(0f, 0.12f * s, 1.0f * s), colour.Lightened(0.35f));
        AddChild(roll);
        camp.Things.Add(roll);
    }

    /// <summary>Pairs those who sit on the same log: they talk to each other.</summary>
    private static void Pair(Folk a, Folk b) => (a.Beside, b.Beside) = (b, a);

    /// <summary>
    /// A company at its camp: the captain before the big tent (unless they mourn one), most of the rest on logs round the
    /// fire, two standing in talk and one on watch round the camp; riders keep to their saddles in a ring.
    /// </summary>
    private void Muster(Camp camp, MercCompany co, UnitRenderer units)
    {
        var colour = CompanyColour(co);
        var models = new List<string>();
        for (int k = 0; k < co.Def.Troops.Length; k++)
            for (int n = 0; n < co.StrengthOf(k); n++) models.Add(co.Def.Troops[k].Unit.Model);
        if (co.State == CompanyState.Camped)
        {
            var captain = Settle(camp, Part.Captain, co.Def.Leader.Model, colour, new Vector2(0.4f, -2.7f), units);
            captain.Rounds = new[] { new Vector2(0.4f, -2.7f), new Vector2(2.7f, -2.0f) };
        }
        bool ride = models.Count > 0 && !units.HandsOf(models[0], out _, out _);
        if (ride)
        {
            for (int k = 0; k < models.Count; k++)
                Settle(camp, Part.Rider, models[k], colour, Round(200f - 220f * (k + 0.5f) / models.Count, 3.9f), units);
            return;
        }
        // Not all of one kind together: every other one from the far end.
        var order = new List<string>();
        for (int a = 0, b = models.Count - 1; a <= b; a++, b--)
        {
            order.Add(models[a]);
            if (b > a) order.Add(models[b]);
        }
        int at = 0;
        if (order.Count >= 5)
        {
            var watch = Settle(camp, Part.Watch, order[at++], colour, Round(150f, 5.3f), units);
            watch.Rounds = new[] { Round(150f, 5.3f), Round(112f, 5.5f), Round(68f, 5.5f), Round(30f, 5.3f) };
            // Those in long skirts keep to their feet: they have no lap to show sat down.
            order.Sort(at, order.Count - at, Comparer<string>.Create((a, b) => Skirted(b).CompareTo(Skirted(a))));
            if (order.Count >= 7 || Skirted(order[at]))
                Pair(Settle(camp, Part.Talker, order[at++], colour, new Vector2(-2.9f, -1.0f), units, MathF.Atan2(1.0f, -1.1f)),
                    Settle(camp, Part.Talker, order[at++], colour, new Vector2(-1.9f, -2.1f), units, MathF.Atan2(-1.0f, 1.1f)));
        }
        float seat = 0f;
        for (int k = at; k < order.Count; k++) seat = Math.Max(seat, units.SeatOf(order[k]));
        Sit(camp, order.GetRange(at, order.Count - at), new[] { 90f, 152f, 28f }, 2.5f, seat, colour,
            new[] { Round(121f, 3.3f), Round(59f, 3.3f), Round(2f, 3.4f) }, units);
    }

    private static bool Skirted(string model) => model is "healer" or "oath_sister";

    /// <summary>
    /// Sits <paramref name="models"/> down two to a log round the fire, the logs <paramref name="degrees"/> round it; every
    /// other one has one of <paramref name="beds"/> to turn in to by night.
    /// </summary>
    private void Sit(Camp camp, List<string> models, float[] degrees, float r, float seat, Color clothes, Vector2[] beds, UnitRenderer units, Color[]? each = null)
    {
        Folk? left = null;
        (Vector2 A, Vector2 B) log = default;
        for (int k = 0; k < models.Count && k / 2 < degrees.Length; k++)
        {
            if (k % 2 == 0) log = Log(camp, degrees[k / 2], r, seat, units);
            var f = Settle(camp, Part.Sitter, models[k], each?[k % each.Length] ?? clothes, k % 2 == 0 ? log.A : log.B, units);
            if (f.Part != Part.Sitter) continue;
            f.Seat = true;
            f.Now.Sit = 1f;
            if (k % 2 == 0) left = f;
            else if (left != null) Pair(left, f);
            if (k % 2 == 0 && k / 2 < beds.Length)
            {
                f.Bed = beds[k / 2];
                Bedroll(camp, beds[k / 2], (each?[k % each.Length] ?? clothes).Darkened(0.35f), units);
            }
        }
    }

    private static readonly Color[] Homespun =
    {
        new(0.55f, 0.42f, 0.26f), new(0.36f, 0.45f, 0.30f), new(0.42f, 0.36f, 0.45f), new(0.62f, 0.50f, 0.34f), new(0.30f, 0.40f, 0.48f),
    };

    /// <summary>A lost band: its folk round their little fire, one of them up on their feet beside it.</summary>
    private void Wanderers(Camp camp, LostBand band, UnitRenderer units)
    {
        string model = band.Def.Id == "pilgrims" ? "seer+bare" : "worker+bare";
        int n = band.Def.Workers;
        var each = new Color[Homespun.Length];
        for (int k = 0; k < each.Length; k++) each[k] = Homespun[(k + band.Index) % Homespun.Length];
        int seated = n >= 4 ? n - 1 : n;
        var models = new List<string>();
        for (int k = 0; k < seated; k++) models.Add(model);
        Sit(camp, models, new[] { 92f, 14f, 170f }, 2.2f, units.SeatOf(model), each[0], new[] { Round(60f, 2.6f), Round(135f, 2.6f) }, units, each);
        if (n >= 4) Settle(camp, Part.Warmer, model, each[(n - 1) % each.Length], Round(-88f, 1.5f), units);
    }

    /// <summary>What each giver looks like, by quest: their model and the colour of their clothes.</summary>
    private static (string Model, Color Clothes) LookOf(QuestDef q) => q.Id switch
    {
        "howling_hollow" => ("pathfinder", new Color(0.52f, 0.40f, 0.24f)),
        "goring_wood" => ("ranger", new Color(0.30f, 0.42f, 0.24f)),
        "giants_toll" => ("foreman", new Color(0.50f, 0.30f, 0.20f)),
        "drowned_lights" => ("healer", new Color(0.32f, 0.36f, 0.44f)),
        "robbers_road" => ("militia", new Color(0.44f, 0.40f, 0.30f)),
        "lost_caravan" => ("siege_engineer", new Color(0.18f, 0.46f, 0.46f)),
        "salt_wagon" => ("master_builder", new Color(0.60f, 0.44f, 0.18f)),
        "wardens_horn" => ("knight", new Color(0.36f, 0.38f, 0.40f)),
        "pilgrims_sunwheel" => ("seer", new Color(0.72f, 0.58f, 0.30f)),
        _ => ("healer", new Color(0.36f, 0.30f, 0.42f)),
    };

    private void Giver(Camp camp, Quest q, UnitRenderer units)
    {
        var (model, clothes) = LookOf(q.Def);
        camp.Clear = 0f;
        var giver = Settle(camp, Part.Giver, model, clothes, Vector2.Zero, units, 0.6f * q.Index);
        // A few steps this way and that, never far from the lantern.
        float a = 60f - Mathf.RadToDeg(0.6f * q.Index);
        giver.Rounds = new[] { Vector2.Zero, Round(a, 1.3f), Vector2.Zero, Round(a + 80f, 1.1f) };
    }

    /// <summary>The merchants of a stranded wagon, sat by it with their heads in their hands until somebody comes.</summary>
    private void Stranded(Camp camp, Quest q, UnitRenderer units)
    {
        var (model, clothes) = LookOf(q.Def);
        camp.Clear = 0f;
        float turn = 0.9f + q.Index; // as the wagon is turned: its wheels to its +z
        var front = new Vector2(MathF.Sin(turn), MathF.Cos(turn));
        float degrees = Mathf.RadToDeg(MathF.Atan2(front.Y, front.X));
        var (a, b) = Log(camp, degrees, 2.9f, units.SeatOf("worker+bare"), units);
        foreach (var (at, who, wears) in new[] { (a, model == "worker" ? "worker+bare" : model + "+bare", clothes), (b, "worker+bare", Homespun[q.Index % Homespun.Length]) })
        {
            var f = Settle(camp, Part.Sitter, who, wears, at, units, turn);
            (f.Seat, f.Now.Sit) = (f.Part == Part.Sitter, 1f);
        }
        Pair(camp.People[0], camp.People[1]);
    }

    /// <summary>A travelling fair: a keeper at each pavilion, a juggler with a ring of onlookers, and visitors going from one to the next.</summary>
    private void Fair(Camp camp, UnitRenderer units)
    {
        camp.Clear = 2.7f;
        string[] keepers = { "dwarves/worker+bare", "elves/worker+bare", "worker+bare" };
        string[] visitors = { "worker+bare", "healer+bare", "elves/worker+bare", "worker+bare", "fey/worker+bare", "dwarves/worker+bare" };
        var stalls = new List<Vector2>();
        for (int k = 0; k < 3; k++)
        {
            float a = Mathf.RadToDeg(k * Mathf.Tau / 3f + 0.4f), r = k == 0 ? 3.9f : 4.6f; // as MakeFair has the pavilions
            Settle(camp, Part.Keeper, keepers[k], new[] { new Color(0.78f, 0.2f, 0.18f), new Color(0.2f, 0.42f, 0.72f), new Color(0.86f, 0.66f, 0.18f) }[k],
                Round(a + 14f, r + 0.4f), units);
            stalls.Add(Round(a - 12f, r - 0.5f));
        }
        float ring = 83f;
        var juggler = Settle(camp, Part.Juggler, "worker+bare", new Color(0.62f, 0.24f, 0.55f), Round(ring, 6.6f), units);
        for (int k = 0; k < 3; k++)
        {
            var at = Round(ring - 24f + 24f * k, 4.2f);
            var to = juggler.Home - at;
            Settle(camp, Part.Onlooker, visitors[(k * 2 + 1) % visitors.Length], Homespun[(k + 2) % Homespun.Length], at, units, MathF.Atan2(to.X, to.Y));
        }
        for (int k = 0; k < 4; k++)
        {
            var v = Settle(camp, Part.Visitor, visitors[k], Homespun[k % Homespun.Length], stalls[k % 3] + new Vector2(0.4f * k - 0.6f, 0.3f), units);
            v.Next = k;
            v.Rounds = new[] { stalls[0] + Jitter(), stalls[1] + Jitter(), Round(ring + 40f, 5.4f) + Jitter(), stalls[2] + Jitter(), Round(ring + 170f, 6f) + Jitter() };
        }
        Vector2 Jitter() => new(1.4f * (Rand() - 0.5f), 1.4f * (Rand() - 0.5f));
    }

    // ---- What they do ----------------------------------------------------------------------------------------

    /// <summary>One of yours nearest the camp, in blocks from its middle, if near enough to be noticed.</summary>
    private Vector2? FindGuest(Camp camp)
    {
        var u = _sim.Units;
        float s = ChunkMesher.BlockSize, mx = camp.Middle.X / s, mz = camp.Middle.Z / s, best = Notice * Notice;
        Vector2? guest = null;
        int me = PlayerControl.LocalPlayer;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != me) continue;
            float x = u.X[i].ToFloat() - mx, z = u.Z[i].ToFloat() - mz, d = x * x + z * z;
            if (d >= best || MathF.Abs(u.Y[i] - camp.Middle.Y / s) > 6f) continue;
            (guest, best) = (new Vector2(x, z), d);
        }
        return guest;
    }

    private void StepCamp(Camp camp, float dt, UnitRenderer units)
    {
        camp.Scan -= dt;
        if (camp.Scan <= 0f)
        {
            camp.Scan = 0.25f;
            camp.Guest = FindGuest(camp);
        }
        camp.GuestFor = camp.Guest != null ? camp.GuestFor + dt : 0f;
        bool night = _sim.DayNight && _sim.Conditions.Part == DayPart.Night;
        foreach (var f in camp.People) StepFolk(camp, f, dt, night, units);
    }

    private void StepFolk(Camp camp, Folk f, float dt, bool night, UnitRenderer units)
    {
        float s = ChunkMesher.BlockSize;
        var want = new DetailedUnits.Leisure();
        var goal = f.Home;
        float face = HomeYaw(f);
        bool sleep = false, still = false; // still: they stay where they are just now
        var guest = camp.Guest;
        // Those with nothing to say to a stranger look at one who has just come, and now and then after.
        f.Seen = guest == null ? 0f : f.Seen + dt;
        bool looks = guest != null && !camp.Mourning && (f.Seen % 9f) < 2.6f + (f.Id & 3) * 0.5f;
        float away = guest is { } g0 ? (g0 - f.At).Length() : 99f;
        f.Timer -= dt;
        switch (f.Part)
        {
            case Part.Sitter:
            {
                if (camp.Rise && guest != null)
                {
                    // Up on their feet to meet them, the first of them doing the talking.
                    still = true;
                    face = Towards(f, guest.Value);
                    bool speaks = f == camp.People[0];
                    if (speaks && away > Speaking) want.Wave = Calls(f);
                    else if (speaks) want.Talk = 1f;
                    else want.Listen = 1f;
                    break;
                }
                if (night && f.Bed is { } bed)
                {
                    goal = bed;
                    // Side on to the bedroll: they go down onto their -x side, along it.
                    face = MathF.Atan2(bed.Y, -bed.X);
                    sleep = (f.At - bed).LengthSquared() < 0.02f && MathF.Abs(Mathf.Wrap(face - f.Yaw, -MathF.PI, MathF.PI)) < 0.15f;
                    break;
                }
                want.Sit = f.Seat && (f.At - f.Home).LengthSquared() < 0.02f ? 1f : 0f;
                if (camp.Mourning)
                {
                    want.Bow = 1f;
                    break;
                }
                if (f.Timer <= 0f) Choose(f, night);
                Pass(f, ref want);
                if (looks && f.Doing is not Pastime.Talk) want.Look = Aside(f, guest!.Value);
                break;
            }
            case Part.Warmer:
                if (guest != null)
                {
                    face = Towards(f, guest.Value);
                    want.Listen = 1f;
                    break;
                }
                if (f.Timer <= 0f) (f.Doing, f.Timer) = (Rand() < 0.65f ? Pastime.Warm : Pastime.Gaze, 4f + 5f * Rand());
                Pass(f, ref want);
                break;
            case Part.Talker:
                if (camp.Mourning)
                {
                    want.Bow = 1f;
                    break;
                }
                // Turn and turn about.
                if (f.Timer <= 0f && f.Beside is { } other)
                {
                    bool says = f.Doing != Pastime.Talk;
                    float for_ = 3f + 4f * Rand();
                    (f.Doing, other.Doing) = (says ? Pastime.Talk : Pastime.Listen, says ? Pastime.Listen : Pastime.Talk);
                    f.Timer = other.Timer = for_;
                }
                Pass(f, ref want);
                want.Look = looks ? Aside(f, guest!.Value) : 0f;
                break;
            case Part.Captain:
                if (guest != null)
                {
                    still = true;
                    face = Towards(f, guest.Value);
                    if (away > Speaking + 2f) want.Wave = Calls(f);
                    else want.Talk = 1f;
                    break;
                }
                Wander(f, 5f, 9f, ref goal);
                if (Arrived(f, goal)) face = f.Next % 2 == 0 ? HomeYaw(f) : MathF.Atan2(-f.At.X, -f.At.Y);
                break;
            case Part.Watch:
                Wander(f, 3f, 6f, ref goal);
                // Stood still, they look out from the camp.
                if (Arrived(f, goal)) face = MathF.Atan2(f.At.X, f.At.Y);
                if (camp.Mourning) want.Bow = 0.6f;
                else if (looks) want.Look = Aside(f, guest!.Value);
                break;
            case Part.Giver:
                if (camp.Show > 0f)
                {
                    still = true;
                    face = camp.ShowYaw;
                    want.Point = camp.Show > 0.6f ? 1f : 0f;
                    break;
                }
                if (guest != null && camp.Eager)
                {
                    still = true;
                    face = Towards(f, guest.Value);
                    if (away > Speaking) want.Wave = Calls(f);
                    else want.Talk = 1f;
                    break;
                }
                if (night) break;
                Wander(f, 6f, 12f, ref goal);
                if (looks) want.Look = Aside(f, guest!.Value);
                break;
            case Part.Keeper:
                // Crying their wares: a wave to the crowd, a word with whoever is there.
                if (guest is { } buyer && away < 9f) face = Towards(f, buyer);
                if (f.Timer <= 0f) (f.Doing, f.Timer) = (Rand() < 0.4f ? Pastime.Look : Rand() < 0.7f ? Pastime.Talk : Pastime.Gaze, 2.5f + 4f * Rand());
                want.Talk = f.Doing == Pastime.Talk ? 1f : 0f;
                want.Wave = f.Doing == Pastime.Look ? 1f : 0f;
                break;
            case Part.Juggler:
                want.Toss = 1f;
                break;
            case Part.Onlooker:
                if (f.Timer <= 0f)
                {
                    f.Timer = 4f + 8f * Rand();
                    if (Rand() < 0.35f) f.Cheer = 2.2f;
                }
                want.Listen = 0.6f;
                break;
            case Part.Visitor:
                Wander(f, 5f, 11f, ref goal);
                if (Arrived(f, goal))
                {
                    // At a stall they look at the wares, hands going; elsewhere at whatever there is.
                    bool stall = f.Next % f.Rounds.Length is not (2 or 4);
                    face = stall ? MathF.Atan2(f.At.X, f.At.Y) : MathF.Atan2(-f.At.X, -f.At.Y);
                    if (stall && MathF.Sin(_folkTime * 0.7f + f.Id) > 0f) want.Talk = 1f;
                    else if (!stall && f.FreeHand) (want.Cup, want.Sip) = (1f, SipAt(f));
                }
                break;
        }

        // Walking: up from the seat or the bed first.
        var way = still ? Vector2.Zero : goal - f.At;
        float far = way.Length(), pace = 0f;
        bool up = f.Now.Sit < 0.12f && f.Asleep <= 0f;
        if (far > 0.05f) want.Sit = 0f;
        if (far > 0.05f && up)
        {
            // Round the fire, not through it.
            if (camp.Clear > 0f && f.At.Length() < camp.Clear + 0.35f && f.At.Dot(way) < 0f)
            {
                var side = new Vector2(-f.At.Y, f.At.X).Normalized();
                way = (side.Dot(way) >= 0f ? side : -side) + f.At.Normalized() * 0.35f;
            }
            pace = Math.Min(Amble, 0.35f + far * 2.2f);
            var step = way.Normalized() * Math.Min(far, pace * dt);
            f.At += step;
            face = MathF.Atan2(way.X, way.Y);
        }
        else if (far <= 0.05f && !still) f.At = goal;
        f.Speed = Mathf.Lerp(f.Speed, pace, 1f - MathF.Exp(-9f * dt));
        f.Stride = Mathf.MoveToward(f.Stride, pace > 0f ? 1f : 0f, dt * 4f);
        f.Phase = Mathf.PosMod(f.Phase + f.Speed * dt * Mathf.Tau / units.StrideBlocks(f.Model), Mathf.Tau);
        float diff = Mathf.Wrap(face - f.Yaw, -MathF.PI, MathF.PI);
        // Sat down they turn only their heads: they get round on their seat as far as it lets them.
        f.Yaw += diff * (1f - MathF.Exp(-dt * (f.Now.Sit > 0.5f ? 2.5f : 6f)));
        f.Asleep = sleep ? f.Asleep + dt : Math.Max(0f, Math.Min(f.Asleep, DetailedUnits.StaggerSeconds + DetailedUnits.FallSeconds + 0.8f) - dt * 0.9f);
        f.Now.Towards(in want, dt * 2.4f);
        f.Cheer = Math.Max(0f, f.Cheer - dt);

        // On a log they sit back on it; up on their feet they stand clear of it.
        var offset = f.At;
        if (f.Seat && (f.At - f.Home).LengthSquared() < 0.02f) offset += new Vector2(MathF.Sin(HomeYaw(f)), MathF.Cos(HomeYaw(f))) * (0.55f * (1f - f.Now.Sit));
        var at = camp.Middle + new Vector3(offset.X * s, 0f, offset.Y * s);
        at.Y = units.LandNear(at);
        var mo = new DetailedUnits.Motion { Finisher = -1, Since = 100f, Walk = f.Phase, Stride = f.Stride, Speed = f.Speed * s, Leisure = f.Now };
        if (f.Cheer > 0f)
        {
            float beat = _folkTime * 3.1f + (f.Id & 31) * 0.7f;
            mo.Flourish = Math.Min(1f, f.Cheer * 2f) * (0.55f + 0.45f * MathF.Sin(beat));
        }
        if (f.Asleep > 0f)
        {
            mo.Asleep = true;
            mo.Leisure = default;
            mo.Death = new DetailedUnits.Death(f.Asleep, false, true, false);
        }
        units.Extras.Add(new UnitRenderer.Extra(f.Model, at, f.Yaw, f.Clothes, mo, f.Id));

        _folkDrawn++;
        if (f.Now.Sit > 0.5f) _folkSat++;
        if (f.Now.Talk > 0.5f) _folkTalking++;
        if (f.Asleep > 0f) _folkAsleep++;
        if (f.Stride > 0.5f) _folkWalking++;
        if (f.Now.Wave > 0.5f) _folkWaving++;
        if (f.Now.Bow > 0.5f) _folkBowed++;
        if (f.Now.Cup > 0.45f && units.Fists(f.Id, out _, out var hand)) _cupsNow.Add((hand, f.Yaw, f.Now.Sip));
        if (f.Now.Toss > 0.9f && units.Fists(f.Id, out var right, out var left)) Juggle(f.Id, right, left, dt, units);
    }

    private static bool Arrived(Folk f, Vector2 goal) => (goal - f.At).LengthSquared() < 0.02f;

    /// <summary>On to the next of the places they go between, once they have stood at this one a while.</summary>
    private void Wander(Folk f, float least, float most, ref Vector2 goal)
    {
        if (f.Rounds.Length == 0) return;
        goal = f.Rounds[f.Next % f.Rounds.Length];
        if (!Arrived(f, goal)) f.Timer = Math.Max(f.Timer, least + (most - least) * Rand());
        else if (f.Timer <= 0f) f.Next++;
    }

    private static float Towards(Folk f, Vector2 to) => MathF.Atan2(to.X - f.At.X, to.Y - f.At.Y);

    /// <summary>How far they turn their head to see <paramref name="to"/>, as far as a neck goes.</summary>
    private static float Aside(Folk f, Vector2 to) => Math.Clamp(Mathf.Wrap(Towards(f, to) - f.Yaw, -MathF.PI, MathF.PI), -1.05f, 1.05f);

    /// <summary>Waving someone over: a while on, a while off.</summary>
    private float Calls(Folk f) => Mathf.PosMod(_folkTime + (f.Id & 7) * 0.4f, 4.6f) < 2.9f ? 1f : 0f;

    /// <summary>The cup lifted for a mouthful every so often.</summary>
    private float SipAt(Folk f) => Mathf.PosMod(_folkTime + (f.Id & 15) * 0.37f, 4.2f) < 1.1f ? 1f : 0f;

    /// <summary>What one sat at the fire does next; one who turns to talk takes whoever sits beside them with them.</summary>
    private void Choose(Folk f, bool night)
    {
        float r = Rand();
        f.Timer = 4f + 6f * Rand();
        f.Doing = r < 0.28f ? Pastime.Warm : r < 0.48f && f.FreeHand ? Pastime.Drink : r < 0.66f && f.Blade && !night ? Pastime.Whet : r < 0.90f ? Pastime.Talk : Pastime.Gaze;
        if (f.Doing != Pastime.Talk) return;
        if (f.Beside is not { Part: Part.Sitter, Asleep: <= 0f } other || other.Now.Sit < 0.5f)
        {
            f.Doing = Pastime.Warm;
            return;
        }
        (other.Doing, other.Timer) = (Pastime.Listen, f.Timer + 0.2f + Rand());
    }

    /// <summary>What they are doing, in their hands and head.</summary>
    private void Pass(Folk f, ref DetailedUnits.Leisure want)
    {
        switch (f.Doing)
        {
            case Pastime.Warm: want.Warm = 1f; break;
            case Pastime.Drink: (want.Cup, want.Sip) = (1f, SipAt(f)); break;
            case Pastime.Whet: want.Whet = 1f; break;
            case Pastime.Talk or Pastime.Listen:
                if (f.Doing == Pastime.Talk) want.Talk = 1f;
                else want.Listen = 1f;
                if (f.Seat && f.Beside != null) want.Look = Aside(f, f.Beside.At) * 0.8f;
                break;
        }
    }

    // ---- What is in their hands ------------------------------------------------------------------------------

    private static readonly Color[] BallColours = { new(0.86f, 0.22f, 0.16f), new(0.95f, 0.78f, 0.22f), new(0.24f, 0.52f, 0.86f) };

    /// <summary>
    /// Three balls thrown from hand to hand in turn, one every <see cref="DetailedUnits.TossBeat"/>: each is two beats in the
    /// air and one in the hand that caught it (see <see cref="DetailedUnits.Leisure.Toss"/>).
    /// </summary>
    private void Juggle(int id, Vector3 weapon, Vector3 free, float dt, UnitRenderer units)
    {
        // Where the hands are on the whole: what the balls are thrown to and from.
        if (!_tossers.TryGetValue(id, out var rest) || rest.Free.DistanceSquaredTo(free) > 0.25f) rest = (weapon, free);
        float ease = 1f - MathF.Exp(-dt * 2f);
        _tossers[id] = rest = (rest.Weapon.Lerp(weapon, ease), rest.Free.Lerp(free, ease));
        float beats = units.MotionTime / DetailedUnits.TossBeat;
        for (int b = 0; b < 3; b++)
        {
            float x = (beats - b) / 3f;
            int n = Mathf.FloorToInt(x);
            float since = (x - n) * 3f;
            bool fromFree = Mathf.PosMod(b + 3 * n, 2) == 0;
            var (nowFrom, restFrom) = fromFree ? (free, rest.Free) : (weapon, rest.Weapon);
            var (nowTo, restTo) = fromFree ? (weapon, rest.Weapon) : (free, rest.Free);
            Vector3 at;
            if (since >= 2f) at = nowTo;
            else
            {
                float p = since / 2f;
                at = nowFrom.Lerp(restFrom, Math.Min(1f, p * 3f)).Lerp(restTo.Lerp(nowTo, Math.Clamp(p * 3f - 2f, 0f, 1f)), p) + new Vector3(0f, 2.2f * p * (1f - p), 0f);
            }
            _ballsNow.Add((at + new Vector3(0f, 0.05f, 0f), BallColours[b]));
        }
    }

    private void DrawThings()
    {
        float s = ChunkMesher.BlockSize;
        _cups ??= Many(new CylinderMesh { TopRadius = 0.105f * s, BottomRadius = 0.085f * s, Height = 0.24f * s, RadialSegments = 8, Rings = 1 }, new Color(0.62f, 0.44f, 0.26f));
        _balls ??= Many(new SphereMesh { Radius = 0.11f * s, Height = 0.22f * s, RadialSegments = 8, Rings = 4 }, Colors.White);
        Fit(_cups, _cupsNow.Count);
        for (int k = 0; k < _cupsNow.Count; k++)
        {
            var (at, yaw, tip) = _cupsNow[k];
            var turn = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, -1.0f * tip);
            _cups.SetInstanceTransform(k, new Transform3D(turn, at + turn * new Vector3(0f, 0.05f * s, 0.05f * s)));
            _cups.SetInstanceColor(k, Colors.White);
        }
        Fit(_balls, _ballsNow.Count);
        for (int k = 0; k < _ballsNow.Count; k++)
        {
            _balls.SetInstanceTransform(k, new Transform3D(Basis.Identity, _ballsNow[k].At));
            _balls.SetInstanceColor(k, _ballsNow[k].Colour);
        }
    }

    private MultiMesh Many(PrimitiveMesh mesh, Color colour)
    {
        mesh.Material = new StandardMaterial3D { AlbedoColor = colour, VertexColorUseAsAlbedo = true, Roughness = 0.85f };
        var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh, InstanceCount = 16, VisibleInstanceCount = 0 };
        AddChild(new MultiMeshInstance3D { Multimesh = many, CustomAabb = new Aabb(new Vector3(-1e4f, -1e3f, -1e4f), new Vector3(2e4f, 2e3f, 2e4f)) });
        return many;
    }

    private static void Fit(MultiMesh many, int count)
    {
        if (many.InstanceCount < count) many.InstanceCount = Math.Max(count, many.InstanceCount * 2);
        many.VisibleInstanceCount = count;
    }
}
