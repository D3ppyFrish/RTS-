using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Game;

// What a soldier does between blows and after them, for its body to show (Detail/DetailedUnits.Chores.cs). The rules say
// where it is and what it has been sent to do: once out of the fight it ties up its wounds, and the linen stays on until they
// have healed; sent against a timber building nobody defends it comes with a lit torch in its hand, and throws it as the
// rules set the roof alight (CombatSystem.Torches.cs); it kicks in the door of a storehouse it takes, holds the fire to a wood
// it kindles, goes over an old ruin stone by stone and holds up what it finds; posted on a wall it gets down behind the
// battlements between its shots. Left with nothing to do for a while, soldiers stand easy: they talk to one another, put an
// edge on a blade, have a drink, stretch, look out; picked by the player, they come to attention at once. Look only: nothing
// here is known to the rules. What goes with it, the linen, the torches, the dust, is CombatRenderer.Chores.cs's.
public partial class UnitRenderer
{
    /// <summary>Set by <c>--chores=off</c>: soldiers only stand, march and fight.</summary>
    public static bool Chores { get; set; } = true;

    /// <summary>Whether the player has picked this unit (by id): whoever is stands to attention.</summary>
    public Func<int, bool>? Picked { get; set; }

    /// <summary>What of that is to be drawn or heard: a torch leaving the hand and coming down (for the ear only), a door kicked, a stone thrown aside, the dust brushed off, the linen pulled tight, something found, a heave at a chest's lid.</summary>
    public enum ChoreMoment { Hurled, Landed, Kicked, StoneTossed, Brushed, Tied, Found, Heaved }

    /// <summary>What one at its ease is doing.</summary>
    private enum Pastime : byte { None, Talk, Listen, Whet, Drink, Stretch, Watch, Wave }

    private struct Doing
    {
        public int Frame;
        /// <summary>Seconds it has had nothing to do.</summary>
        public float Still;
        public float Bind, Wound;
        public BodyPart Part;
        public bool Binds;
        /// <summary>A bit for each <see cref="BodyPart"/> that has linen on it, and how much each has (0..1, in the same order).</summary>
        public byte Bound;
        public Vector4 Linen;
        public float Torch, Hurl, Wait;
        /// <summary>The building the torch is for, and where on it that is to land.</summary>
        public int Mark;
        public Vector3 To;
        public float Kindle, KickAt, Kick, Search, SearchAt, Found, Pry, PryAt, PryTurn, Near, Duck, Watch, Stretch;
        /// <summary>From where it stands by the rules to where it kneels at a chest's lid (metres).</summary>
        public Vector3 PryGo;
        public Pastime Act;
        public float Timer, For, Turn;
        public int With;
        public DetailedUnits.Leisure Now;
    }

    private Doing[] _doingById = new Doing[256];
    private readonly List<int> _finders = new();
    private readonly HashSet<int> _pried = new();
    private int _heaves, _pryingNow;
    private int _boundUp, _torchesThrown, _doorsKicked, _stonesTurned, _findsShown, _pastimes, _toAttention;
    private int _bindingNow, _bandagedNow, _bandagedMost, _torchesNow, _torchesMost, _duckingNow, _duckingMost, _atEaseNow, _atEaseMost, _searchingNow, _searchingMost;

    /// <summary>This frame's moments: what, whose (its id), where its feet are, which way it faces, what it is aimed at, and how big it is.</summary>
    public readonly List<(ChoreMoment What, int Id, Vector3 At, Vector3 Way, Vector3 To, float Size)> ChoreMoments = new();
    /// <summary>The same for the ear, until Sounds.cs has taken them.</summary>
    public readonly List<(ChoreMoment What, Vector3 At, float Size)> ChoresHeard = new();
    /// <summary>Those with something in their free hand this frame: a lit torch (how high it burns, how fast its bearer goes, and how long it has been throwing it; whether it is in the hand for the weapon), a stone, linen for a wound in <c>Part</c>, a flask, a find.</summary>
    public readonly List<(HeldThing What, int Id, float Much, Vector3 Way, Vector3 Going, BodyPart Part, float Size, float Hurl, bool Weapon)> HeldThings = new();
    /// <summary>When (seconds, by the renderer's clock) the first torch thrown at a building comes down on it: its fire shows from then.</summary>
    private readonly Dictionary<int, float> _torchLands = new();
    private readonly List<(float When, Vector3 At)> _torchesUp = new();

    public enum HeldThing { Torch, Stone, Linen, Flask, Find }

    /// <summary>For scripted tests: what has been seen of it so far, and the most at it at once.</summary>
    public string DescribeChores() =>
        $"wounds_bound={_boundUp} bandaged={_bandagedMost} bandaged_now={_bandagedNow} torches_in_hand={_torchesMost} torches_thrown={_torchesThrown} doors_kicked={_doorsKicked} ruins_searched_by={_searchingMost} "
        + $"stones_turned={_stonesTurned} finds_held_up={_findsShown} chest_heaves={_heaves} ducked={_duckingMost} at_ease={_atEaseMost} at_ease_now={_atEaseNow} pastimes={_pastimes} to_attention={_toAttention}";

    /// <summary>One of <see cref="DescribeChores"/>'s counts by a short name, for a script to wait on.</summary>
    public int ChoreSeen(string what) => what switch
    {
        "binding" => _bindingNow, "bound" => _boundUp, "bandaged" => _bandagedNow, "torches" => _torchesNow, "thrown" => _torchesThrown, "kicked" => _doorsKicked, "searching" => _searchingNow, "stones" => _stonesTurned,
        "found" => _findsShown, "prying" => _pryingNow, "ducking" => _duckingNow, "ease" => _atEaseNow, "attention" => _toAttention, _ => 0,
    };

    /// <summary>The unit furthest into it now (its index), for a script's camera: binding, torch, hurl, kick, search, found, duck, ease.</summary>
    public int ChoreUnit(string what)
    {
        var u = _sim.Units;
        var (best, most) = (-1, 0.2f);
        for (int i = 0; i < u.Count; i++)
        {
            int id = u.Id[i];
            if (id >= _doingById.Length || _doingById[id].Frame < _frame - 2) continue;
            ref var d = ref _doingById[id];
            float far = what switch
            {
                "bind" => d.Bind, "bandaged" => d.Bound != 0 && d.Bind <= 0f ? 1f : 0f, "torch" => d.Torch, "hurl" => d.Hurl > 0f ? 1f : 0f, "kick" => d.KickAt, "search" => d.Search,
                "found" => d.Found, "pry" => d.Pry, "duck" => d.Duck, "ease" => d.Act != Pastime.None ? d.Timer : 0f, _ => string.Equals(d.Act.ToString(), what, StringComparison.OrdinalIgnoreCase) ? d.Timer : 0f,
            };
            if (far > most) (best, most) = (i, far);
        }
        return best;
    }

    /// <summary>Before the units are drawn: nothing seen of any yet this frame, and who has just found what a ruin held.</summary>
    private void FindChores()
    {
        ChoreMoments.Clear();
        HeldThings.Clear();
        (_bindingNow, _bandagedNow, _torchesNow, _duckingNow, _atEaseNow, _searchingNow, _pryingNow) = (0, 0, 0, 0, 0, 0, 0);
        _finders.Clear();
        _pried.Clear();
        if (!Chores) return;
        for (int k = _torchesUp.Count - 1; k >= 0; k--)
            if (_time >= _torchesUp[k].When)
            {
                if (ChoresHeard.Count < 32) ChoresHeard.Add((ChoreMoment.Landed, _torchesUp[k].At, 1f));
                _torchesUp.RemoveAt(k);
            }
        if (_torchLands.Count > 0 && _frame % 64 == 0)
            foreach (var (b, lands) in new List<KeyValuePair<int, float>>(_torchLands))
                if (_time > lands + 30f || _time < lands - 30f) _torchLands.Remove(b);
        foreach (var ruin in _sim.Ruins.Ruins)
            if (ruin.Searched && _sim.Tick - ruin.SearchedAt < 3.4 * Simulation.TicksPerSecond) _finders.Add(ruin.Finder);
        foreach (var mo in _sim.Monsters.ChestMoments)
            if (mo.Kind == ChestMomentKind.Opened && _sim.Tick - mo.Tick < 3.4 * Simulation.TicksPerSecond) _finders.Add(mo.Other);
    }

    private void Holds(HeldThing what, int id, float much, Vector3 way, float size, Vector3 going = default, BodyPart part = default, float hurl = 0f, bool weapon = false)
    {
        if (HeldThings.Count < 400) HeldThings.Add((what, id, much, way, going, part, size, hurl, weapon));
    }

    /// <summary>
    /// Whether <paramref name="b"/>, alight by the rules, is not to be seen burning yet: the torch that lit it is still in the air,
    /// or the one that lit the building it caught from, its fire having got across in the same breath.
    /// </summary>
    public bool TorchInAir(Building b)
    {
        if (_torchLands.TryGetValue(b.Id, out float lands)) return _time < lands;
        if (_torchLands.Count == 0 || CombatSystem.BurnSeconds * Simulation.TicksPerSecond - b.Ablaze > 3 * Simulation.TicksPerSecond) return false;
        foreach (var (id, down) in _torchLands)
            if (_time < down + 1.1f && _sim.Buildings.Get(id) is { } from && b.ColumnDistance((from.X + from.MaxX) / 2, (from.Z + from.MaxZ) / 2) < 8) return true;
        return false;
    }

    private void Chored(ChoreMoment what, int id, Vector3 at, Vector3 way, Vector3 to, float size, bool heard = true)
    {
        if (ChoreMoments.Count < 64) ChoreMoments.Add((what, id, at, way, to, size));
        if (heard && ChoresHeard.Count < 32) ChoresHeard.Add((what, at, size));
    }

    /// <summary>
    /// What unit <paramref name="i"/>, standing at <paramref name="at"/> (metres, a step nearer to what it works at), does between blows, moved on by
    /// <paramref name="delta"/> seconds. <paramref name="busy"/>: on the ground, on a ladder, held fast, running for its life.
    /// </summary>
    private void ChoreMotion(int i, int id, UnitDef def, string model, ref Vector3 at, ref float yaw, float pace, float fight, float delta, float alpha, bool busy, ref DetailedUnits.Motion mo)
    {
        mo.Chore = default;
        mo.Leisure = default;
        var u = _sim.Units;
        if (!Chores || def.Machine || def.Stone != null || u.Owner[i] < 0 || (u.Owner[i] >= Simulation.WildPlayer && u.Town[i] == 0) || !_detail.HasChores(model)) return;
        if (id >= _doingById.Length) Array.Resize(ref _doingById, Math.Max(id + 1, _doingById.Length * 2));
        ref var d = ref _doingById[id];
        bool first = d.Frame < _frame - 2;
        if (first) d = default;
        d.Frame = _frame;
        float size = _detail.HeightOf(model) / 0.97f, now = (_sim.Tick - 1 + alpha) / Simulation.TicksPerSecond;
        var ahead = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
        bool stands = !busy && pace < 0.05f && mo.Wade <= 0f && mo.Swim <= 0f && Cheering?.Invoke(u.Owner[i]) != true;
        bool idle = stands && fight < 0.05f && u.Order[i] == UnitOrder.Idle && u.Job[i] == UnitJob.None && u.Target[i] == 0 && u.TargetBuilding[i] == 0;
        d.Still = idle ? d.Still + delta : 0f;

        bool binding = BindUp(i, id, def, model, at, ahead, size, delta, first, idle, ref d, ref mo);
        Torches(i, id, def, at, ahead, size, delta, stands, busy, ref d, ref mo);

        // A storehouse taken: its door kicked in, one after another of those who came for it.
        bool kicks = stands && u.Job[i] == UnitJob.Capture && u.Phase[i] == JobPhase.Working;
        d.KickAt = Mathf.MoveToward(d.KickAt, kicks ? 1f : 0f, delta * 4f);
        if (d.KickAt > 0f)
        {
            const float beat = 1.9f;
            float was = d.Kick;
            d.Kick = Mathf.PosMod(now + id * 0.618f, beat) - 0.7f;
            if (kicks && was < 0f && d.Kick >= 0f && d.Kick - was < 0.5f)
            {
                _doorsKicked++;
                Chored(ChoreMoment.Kicked, id, at, ahead, at + ahead * (0.34f * size) + Vector3.Up * (0.36f * size), size);
            }
        }

        d.Kindle = Mathf.MoveToward(d.Kindle, stands && u.Job[i] == UnitJob.Kindle && u.Phase[i] == JobPhase.Working ? 1f : 0f, delta * 3f);
        if (d.Kindle > 0f) Holds(HeldThing.Torch, id, Math.Min(1f, d.Kindle * 2f), ahead, size, hurl: -1f);

        Searches(i, id, model, at, ahead, size, now, delta, idle && !binding, ref d);
        Pries(i, id, ref at, size, now, delta, stands && fight < 0.05f && !binding, ref yaw, ref d);

        // On a wall, a bow or a crossbow in hand: down behind the stones with it while it is loaded, and up for the shot.
        bool ducks = stands && def.IsRanged && fight > 0.5f && mo.Period > 1.1f && mo.Until > 0.72f && mo.Since > 0.22f && _sim.Economy.WallUnder(i) is { Def.Walkway: true };
        d.Duck = Mathf.MoveToward(d.Duck, ducks ? 1f : 0f, delta * (ducks ? 4f : 5f));
        if (d.Duck > 0.5f) _duckingMost = Math.Max(_duckingMost, ++_duckingNow);

        Ease(i, id, def, model, at, size, delta, idle && !binding && d.Search <= 0f && d.Found <= 0f && d.Pry <= 0f && d.Torch <= 0f, ref yaw, ref d);

        if (d.Hurl > 0f) mo.Fight *= 0.25f;
        mo.Leisure = d.Now;
        mo.Chore = new DetailedUnits.Chore
        {
            Bind = d.Bind, Wound = d.Wound, Part = d.Part, Torch = d.Torch, Hurl = d.Hurl, Kindle = d.Kindle, Kick = d.Kick, KickAt = d.KickAt,
            Search = d.Search, SearchAt = d.SearchAt, Found = d.Found, Pry = d.Pry, PryAt = d.PryAt, Duck = d.Duck, Watch = d.Watch, Stretch = d.Stretch,
        };
    }

    // ---- Wounds --------------------------------------------------------------------------------------------

    private const float BindSeconds = 2.7f, TieSeconds = 0.75f;

    /// <summary>Its wounds tied up once the fighting is over, the worst of them first; true while it is at it.</summary>
    private bool BindUp(int i, int id, UnitDef def, string model, Vector3 at, Vector3 ahead, float size, float delta, bool first, bool idle, ref Doing d, ref DetailedUnits.Motion mo)
    {
        if (!def.Bleeds || !DetailedUnits.Wounds) return false;
        var u = _sim.Units;
        int max = Math.Max(1, _sim.MaxHpOf(i));
        long quiet = _sim.Tick - u.LastFight[i];
        // While a wound bleeds it is not bound, as the rules have it: not before it clots, or its side knows field dressings.
        bool dressings = _sim.Economy.BindTicks(u.Owner[i]) > 0;
        int worst = -1, deep = max / 11;
        for (int p = 0; p < Body.Parts; p++)
        {
            var part = (BodyPart)p;
            int wound = u.Wound(i, part);
            bool on = (d.Bound & (1 << p)) != 0;
            // Healed, the linen comes off; cut open again, it is no use any more.
            if (on && (wound * 40 < max || (u.IsBleeding(i, part) && quiet < 20))) d.Bound &= (byte)~(1 << p);
            else if (!on && wound > deep && (dressings || !u.IsBleeding(i, part)))
            {
                if (first && quiet > 12 * Simulation.TicksPerSecond) d.Bound |= (byte)(1 << p); // tied up before it came into view
                else (worst, deep) = (p, wound);
            }
        }
        if (d.Binds && (!idle || quiet < 20)) d.Binds = false; // called away from it
        else if (!d.Binds && d.Bind <= 0f && worst >= 0 && idle && quiet > 3 * Simulation.TicksPerSecond && d.Still > 0.8f + (id * 37 % 23) * 0.1f)
            (d.Binds, d.Part, d.Wound) = (true, (BodyPart)worst, 0f);
        d.Bind = Mathf.MoveToward(d.Bind, d.Binds ? 1f : 0f, delta * 2.4f);
        if (d.Bind > 0.5f) _bindingNow++;
        if (d.Binds && d.Bind > 0.8f)
        {
            float was = d.Wound;
            d.Wound += delta / (was < 1f ? BindSeconds : TieSeconds);
            if (was < 1f && d.Wound >= 1f)
            {
                d.Bound |= (byte)(1 << (int)d.Part);
                _boundUp++;
                Chored(ChoreMoment.Tied, id, at, ahead, at, size);
            }
            // Another of its wounds to see to: on with that, still on its knee.
            if (d.Wound >= 2f) (d.Part, d.Wound, d.Binds) = worst >= 0 ? ((BodyPart)worst, 0f, true) : (d.Part, 2f, false);
        }
        if (d.Bind > 0.5f && d.Wound < 1.3f) Holds(HeldThing.Linen, id, Math.Clamp(d.Wound, 0f, 1f), ahead, size, part: d.Part, weapon: _detail.WorksWithWeaponHand(model, id, d.Part == BodyPart.Arms));
        for (int p = 0; p < Body.Parts; p++)
        {
            float to = (d.Bound & (1 << p)) != 0 ? 1f : d.Binds && (int)d.Part == p ? Math.Min(1f, d.Wound) : 0f;
            d.Linen[p] = first ? to : Mathf.MoveToward(d.Linen[p], to, delta * (to > d.Linen[p] ? 3f : 0.6f));
            mo.Gore.Band((BodyPart)p, d.Linen[p]);
        }
        if (d.Bound != 0) _bandagedMost = Math.Max(_bandagedMost, ++_bandagedNow);
        return d.Bind > 0f;
    }

    // ---- Torches -------------------------------------------------------------------------------------------

    /// <summary>How far off (columns) soldiers light their torches, and how near they stand to throw them.</summary>
    private const float TorchesLitAt = 20f, TorchReach = 7f;

    /// <summary>A torch in the hand of one sent to burn a building, thrown as the rules set that alight.</summary>
    private void Torches(int i, int id, UnitDef def, Vector3 at, Vector3 ahead, float size, float delta, bool stands, bool busy, ref Doing d, ref DetailedUnits.Motion mo)
    {
        var u = _sim.Units;
        bool burns = u.Job[i] == UnitJob.Burn;
        int mark = burns ? u.JobTarget[i] : u.TargetBuilding[i];
        bool wants = false;
        if (!busy && mark != 0 && !def.IsRanged && u.Illusion[i] == 0 && u.Target[i] == 0 && mo.Swim <= 0f && _sim.Buildings.Get(mark) is { } b)
        {
            float x = at.X / ChunkMesher.BlockSize, z = at.Z / ChunkMesher.BlockSize;
            float away = new Vector2(x - Math.Clamp(x, b.X, b.MaxX + 1), z - Math.Clamp(z, b.Z, b.MaxZ + 1)).Length();
            bool lit = b.Ablaze > 0 && b.AblazeBy == u.Owner[i];
            float age = lit ? CombatSystem.BurnSeconds - b.Ablaze / (float)Simulation.TicksPerSecond : 99f;
            wants = away < TorchesLitAt && (burns || (_sim.Combat.Torchable(u.Owner[i], b) && !_sim.Combat.Defended(b)));
            if (d.Hurl <= 0f && away < TorchReach)
            {
                // The first as the roof catches, the others with a torch left just after it; who burns a storehouse goes on.
                bool throws = burns ? stands && u.Phase[i] == JobPhase.Working && d.Torch >= 1f && (d.Wait -= delta) <= 0f : age < 1.6f && (d.Torch > 0.5f || away < 2.5f) && ((age < 0.5f && !_torchLands.ContainsKey(mark)) || (d.Wait -= delta) <= 0f);
                if (throws)
                {
                    (d.Hurl, d.Mark, d.Torch) = (0.001f, mark, 1f);
                    bool lights = !burns && !_torchLands.ContainsKey(mark);
                    d.To = TorchSpot(b, id, lights);
                    if (lights) _torchLands[mark] = _time + DetailedUnits.HurlRelease + TorchFlight(at.DistanceTo(d.To));
                    d.Wait = burns ? 1.2f + 1.6f * Chance(id, _torchesThrown) : 0f;
                }
            }
            if (lit && d.Torch > 0f && d.Hurl <= 0f && age < 1.6f && away < TorchReach) wants = true; // it is thrown yet
        }
        if (d.Hurl > 0f)
        {
            float was = d.Hurl;
            d.Hurl += delta;
            if (busy) (d.Hurl, d.Torch) = (0f, 0f);
            else if (was < DetailedUnits.HurlRelease && d.Hurl >= DetailedUnits.HurlRelease)
            {
                d.Torch = 0f;
                _torchesThrown++;
                Chored(ChoreMoment.Hurled, id, at, ahead, d.To, size);
                _torchesUp.Add((_time + TorchFlight(at.DistanceTo(d.To)), d.To));
            }
            else if (d.Hurl >= DetailedUnits.HurlTime) d.Hurl = 0f;
        }
        else
        {
            if (!wants) d.Wait = 0.7f * Chance(id, 91);
            d.Torch = busy ? 0f : Mathf.MoveToward(d.Torch, wants ? 1f : 0f, delta * (wants ? 2f : 4f));
        }
        if (d.Torch <= 0f) return;
        _torchesMost = Math.Max(_torchesMost, ++_torchesNow);
        Holds(HeldThing.Torch, id, d.Torch, ahead, size, ahead * (mo.Speed * mo.Stride), hurl: d.Hurl);
    }

    /// <summary>Seconds a torch is in the air over a throw of so many metres.</summary>
    public static float TorchFlight(float far) => 0.42f + 0.07f * far;

    private static float Chance(int id, int k)
    {
        uint h = (uint)(id * 73856093 ^ k * 19349663);
        h = (h ^ (h >> 15)) * 0x85EBCA6Bu;
        return ((h ^ (h >> 13)) & 0xFFFF) / 65536f;
    }

    /// <summary>Where on a building a torch comes down (metres): at the corner its fire starts from (see Ambience.AddBuildingFire), or anywhere on its roof.</summary>
    private Vector3 TorchSpot(Building b, int id, bool corner)
    {
        var def = b.Def;
        float x = corner ? b.Id % 2 * (def.SizeX - 1) + 0.5f : 0.5f + Chance(id, _torchesThrown + 11) * (def.SizeX - 1f);
        float z = corner ? b.Id / 2 % 2 * (def.SizeZ - 1) + 0.5f : 0.5f + Chance(id, _torchesThrown + 12) * (def.SizeZ - 1f);
        float y = BuildingModels.RoofAt(_sim, b, x, z) ?? def.Height;
        return new Vector3(b.X + x, b.Y + y, b.Z + z) * ChunkMesher.BlockSize;
    }

    // ---- Ruins --------------------------------------------------------------------------------------------

    /// <summary>An old ruin gone over, and what was in it held up.</summary>
    private void Searches(int i, int id, string model, Vector3 at, Vector3 ahead, float size, float now, float delta, bool idle, ref Doing d)
    {
        bool found = _finders.Count > 0 && _finders.Contains(id) && idle;
        int ruin = idle && !found ? _sim.Ruins.Searching(id) : -1;
        bool searches = ruin >= 0 && _sim.Ruins.InReach(_sim.Ruins.Ruins[ruin], i);
        if (found && d.Found <= 0f)
        {
            _findsShown++;
            Chored(ChoreMoment.Found, id, at, ahead, at, size);
        }
        d.Found = Mathf.MoveToward(d.Found, found ? 1f : 0f, delta * 2.6f);
        if (d.Found > 0.35f) Holds(HeldThing.Find, id, d.Found, ahead, size, weapon: _detail.WorksWithWeaponHand(model, id, false));
        d.Search = Mathf.MoveToward(d.Search, searches ? 1f : 0f, delta * 2.5f);
        if (d.Search <= 0f) return;
        _searchingMost = Math.Max(_searchingMost, ++_searchingNow);
        float was = d.SearchAt, at_ = Mathf.PosMod(now + Chance(id, 41) * DetailedUnits.SearchRound, DetailedUnits.SearchRound);
        d.SearchAt = at_;
        if (d.Search < 0.9f) return;
        if (at_ > DetailedUnits.SearchLift - 0.15f && at_ < DetailedUnits.SearchToss) Holds(HeldThing.Stone, id, 1f, ahead, size, weapon: _detail.WorksWithWeaponHand(model, id, false));
        if (was < DetailedUnits.SearchToss && at_ >= DetailedUnits.SearchToss && at_ - was < 0.5f)
        {
            _stonesTurned++;
            Chored(ChoreMoment.StoneTossed, id, at, ahead, at, size);
        }
        // Each stroke of the hand over the ground, one way and the other (see DetailedUnits.ChoreSkel).
        const float brush = MathF.PI / 7.5f;
        if (at_ > DetailedUnits.SearchToss + 0.8f && at_ < DetailedUnits.SearchStand - 0.2f && (int)(at_ / brush) != (int)(was / brush)) Chored(ChoreMoment.Brushed, id, at, ahead, at, size, heard: false);
    }

    // ---- Chests -------------------------------------------------------------------------------------------

    /// <summary>How far from the middle of a chest one kneels to have its hands on the lid (metres, for one of a man's size).</summary>
    private const float LidFrom = 0.50f;

    /// <summary>A treasure chest's lid heaved at by one of those sent to open it, the others standing by.</summary>
    private void Pries(int i, int id, ref Vector3 at, float size, float now, float delta, bool may, ref float yaw, ref Doing d)
    {
        bool pries = false;
        int k = may && _sim.Units.Order[i] == UnitOrder.Idle && d.Found <= 0f ? _sim.Monsters.OpeningChest(i) : -1;
        if (k >= 0 && k < _sim.Monsters.Chests.Count && !_pried.Contains(k))
        {
            var (cx, _, cz) = _sim.Monsters.ChestAt(_sim.Monsters.Chests[k]);
            var to = new Vector3(cx.ToFloat() * ChunkMesher.BlockSize - at.X, 0f, cz.ToFloat() * ChunkMesher.BlockSize - at.Z);
            if (to.Length() < 2.2f * ChunkMesher.BlockSize)
            {
                pries = true;
                _pried.Add(k);
                if (to.Length() > 0.1f) (d.PryTurn, d.PryGo) = (Mathf.Wrap(MathF.Atan2(to.X, to.Z) - yaw, -MathF.PI, MathF.PI), to.Normalized() * (to.Length() - LidFrom * size));
            }
        }
        // Up to the lid as it goes down on its knee, and there until it is off.
        d.Near = may ? Mathf.MoveToward(d.Near, pries || d.Found > 0f ? 1f : 0f, delta * (pries ? 2.6f : 1.1f)) : Mathf.MoveToward(d.Near, 0f, delta * 3f);
        if (d.Near > 0f) at += d.PryGo * Mathf.SmoothStep(0f, 1f, d.Near);
        d.Pry = Mathf.MoveToward(d.Pry, pries ? 1f : 0f, delta * 3.2f);
        if (d.Pry <= 0f) return;
        yaw += d.PryTurn * Mathf.SmoothStep(0f, 1f, Math.Min(1f, d.Pry * 1.4f));
        _pryingNow++;
        float was = d.PryAt;
        d.PryAt = Mathf.PosMod(now + Chance(id, 61), DetailedUnits.PryRound);
        if (d.Pry > 0.8f && was < DetailedUnits.PryHeave && d.PryAt >= DetailedUnits.PryHeave)
        {
            _heaves++;
            Chored(ChoreMoment.Heaved, id, at, new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw)), at, size);
        }
    }

    // ---- Standing easy -------------------------------------------------------------------------------------

    /// <summary>How long (seconds) soldiers stand before they stand easy.</summary>
    private const float EasyAfter = 7f;

    /// <summary>One thing after another to pass the time, with a good while of plain standing between them.</summary>
    private void Ease(int i, int id, UnitDef def, string model, Vector3 at, float size, float delta, bool idle, ref float yaw, ref Doing d)
    {
        var u = _sim.Units;
        bool picked = Picked?.Invoke(id) == true;
        if (d.Act != Pastime.None)
        {
            d.Timer += delta;
            if (!idle || picked || d.Timer > d.For)
            {
                if (picked && idle) _toAttention++;
                (d.Act, d.Timer, d.For) = (Pastime.None, 0f, picked ? 6f : 5f + 10f * Chance(id, _pastimes));
            }
        }
        else if (idle && !picked)
        {
            d.Timer += delta;
            if (d.Still > EasyAfter && d.Timer > d.For)
            {
                if (d.For <= 0f) (d.Timer, d.For) = (0f, 0.5f + 9f * Chance(id, 51)); // not all of them at once
                else PickPastime(i, id, def, model, ref d);
            }
        }
        else d.Timer = 0f;
        // Whom it talks to, or listens to: turned to them, unless they have gone.
        var want = new DetailedUnits.Leisure();
        float turn = 0f, watch = 0f, stretch = 0f;
        if (d.Act is Pastime.Talk or Pastime.Listen)
        {
            int j = u.IndexOf(d.With);
            if (j < 0 || d.With >= _doingById.Length || _doingById[d.With].Act is not (Pastime.Talk or Pastime.Listen) || _doingById[d.With].With != id) d.Timer = d.For + 1f;
            else
            {
                float dx = (u.X[j] - u.X[i]).ToFloat(), dz = (u.Z[j] - u.Z[i]).ToFloat();
                float off = Mathf.Wrap(MathF.Atan2(dx, dz) - yaw, -MathF.PI, MathF.PI);
                turn = Math.Clamp(off, -1.1f, 1.1f);
                want.Look = Math.Clamp(off - d.Turn, -0.9f, 0.9f);
                // One has the word for the first half of it, the other for the second.
                bool speaks = d.Act == Pastime.Talk == (d.Timer < d.For * 0.5f);
                (want.Talk, want.Listen) = speaks ? (1f, 0f) : (0f, 1f);
            }
        }
        else if (d.Act == Pastime.Whet) want.Whet = 1f;
        else if (d.Act == Pastime.Drink) (want.Cup, want.Sip) = (1f, Mathf.PosMod(d.Timer, 2.6f) is > 0.7f and < 1.9f ? 1f : 0f);
        else if (d.Act == Pastime.Wave) want.Wave = d.Timer < d.For - 0.4f ? 1f : 0f;
        else if (d.Act == Pastime.Watch) watch = 1f;
        else if (d.Act == Pastime.Stretch) stretch = Mathf.SmoothStep(0f, 1.1f, d.Timer) * (1f - Mathf.SmoothStep(d.For - 0.7f, d.For, d.Timer));
        float step = delta * (idle && !picked ? 2.6f : 6f);
        d.Now.Towards(in want, step);
        d.Watch = Mathf.MoveToward(d.Watch, watch, step);
        d.Stretch = d.Act == Pastime.Stretch ? stretch : Mathf.MoveToward(d.Stretch, 0f, step);
        d.Turn = Mathf.MoveToward(d.Turn, turn, step * 0.8f);
        yaw += Mathf.SmoothStep(0f, 1f, MathF.Abs(d.Turn) / 1.1f) * 1.1f * MathF.Sign(d.Turn);
        if (d.Now.Cup > 0.4f) Holds(HeldThing.Flask, id, d.Now.Sip, new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw)), size);
        if (d.Act != Pastime.None) _atEaseMost = Math.Max(_atEaseMost, ++_atEaseNow);
    }

    private void PickPastime(int i, int id, UnitDef def, string model, ref Doing d)
    {
        var u = _sim.Units;
        _pastimes++;
        float r = Chance(id, 1000 + _pastimes);
        _detail.HandsOf(model, out bool free, out bool blade);
        bool worker = def.Role == UnitRole.Worker, wall = _sim.Economy.WallUnder(i) != null;
        d.Timer = 0f;
        d.With = 0;
        if (worker && r < 0.55f && free) (d.Act, d.For) = (Pastime.Wave, 2.4f); // nothing to do: it lets you know
        else if (wall && r < 0.75f) (d.Act, d.For) = (Pastime.Watch, 7f + 5f * r);
        else if (r < 0.5f && Company(i, id) is var other and > 0)
        {
            (d.Act, d.For, d.With) = (Pastime.Talk, 7f + 8f * r, other);
            ref var o = ref _doingById[other];
            (o.Act, o.Timer, o.For, o.With) = (Pastime.Listen, 0f, d.For, id);
        }
        else if (r < 0.66f && blade && free) (d.Act, d.For) = (Pastime.Whet, 5f + 4f * r);
        else if (r < 0.78f && free) (d.Act, d.For) = (Pastime.Drink, 5.2f);
        else if (r < 0.9f) (d.Act, d.For) = (Pastime.Stretch, 2.8f);
        else (d.Act, d.For) = (Pastime.Watch, 6f);
    }

    /// <summary>The nearest of its own side with nothing to do either, close enough to talk to (its id), or 0.</summary>
    private int Company(int i, int id)
    {
        var u = _sim.Units;
        float best = 3.2f * 3.2f, x = u.X[i].ToFloat(), z = u.Z[i].ToFloat();
        int who = 0;
        for (int j = 0; j < u.Count; j++)
        {
            if (j == i || u.Owner[j] != u.Owner[i] || Math.Abs(u.Y[j] - u.Y[i]) > 1) continue;
            float dx = u.X[j].ToFloat() - x, dz = u.Z[j].ToFloat() - z, d2 = dx * dx + dz * dz;
            if (d2 >= best || d2 < 0.3f) continue;
            int other = u.Id[j];
            if (other >= _doingById.Length) continue;
            ref var o = ref _doingById[other];
            if (o.Frame < _frame - 2 || o.Act != Pastime.None || o.Still < 2f || o.Bind > 0f || o.Search > 0f || Picked?.Invoke(other) == true) continue;
            (best, who) = (d2, other);
        }
        return who;
    }

    /// <summary>A model in the lab put through it (<c>--lab=chores:MODELS</c>): one thing after another, the next in the row a thing further on.</summary>
    private void LabChore(float t, int k, string model, Vector3 at, float yaw, ref DetailedUnits.Motion mo)
    {
        const float each = 5.6f;
        int n = ((int)(t / each) + k) % 12, id = -1000 - k;
        float u = Mathf.PosMod(t, each), on = Mathf.SmoothStep(0.2f, 0.6f, u) * (1f - Mathf.SmoothStep(each - 0.5f, each - 0.1f, u));
        if (!Chores) return;
        var ahead = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
        ref var c = ref mo.Chore;
        if (n < 4)
        {
            (c.Bind, c.Part) = (on, (BodyPart)n);
            c.Wound = u < 0.6f ? 0f : Math.Min(2f, u < 0.6f + BindSeconds ? (u - 0.6f) / BindSeconds : 1f + (u - 0.6f - BindSeconds) / TieSeconds);
            mo.Gore.Raise((BodyPart)n, 0.7f);
            mo.Gore.Band((BodyPart)n, Math.Min(1f, c.Wound));
            if (on > 0.5f && c.Wound < 1.3f) Holds(HeldThing.Linen, id, Math.Min(1f, c.Wound), ahead, 1f, part: c.Part, weapon: _detail.WorksWithWeaponHand(model, id, c.Part == BodyPart.Arms));
        }
        else if (n == 4)
        {
            c.Torch = u < 2.5f ? Math.Min(1f, u * 2f) : 0f;
            c.Hurl = u is > 2f and < 2f + DetailedUnits.HurlTime ? u - 2f : 0f;
            if (u < 2f + DetailedUnits.HurlRelease) Holds(HeldThing.Torch, id, c.Torch, ahead, 1f, hurl: c.Hurl);
            else if (u - (float)GetProcessDeltaTime() < 2f + DetailedUnits.HurlRelease) Chored(ChoreMoment.Hurled, id, at, ahead, at + ahead * 2.5f + Vector3.Up * 0.8f, 1f);
        }
        else if (n == 5) { c.Kindle = on; Holds(HeldThing.Torch, id, on, ahead, 1f, hurl: -1f); }
        else if (n == 6) (c.KickAt, c.Kick) = (on, Mathf.PosMod(u, 1.9f) - 0.7f);
        else if (n == 7)
        {
            (c.Search, c.SearchAt) = (Math.Min(1f, u * 3f), u);
            if (u is > DetailedUnits.SearchLift - 0.15f and < DetailedUnits.SearchToss) Holds(HeldThing.Stone, id, 1f, ahead, 1f, weapon: _detail.WorksWithWeaponHand(model, id, false));
        }
        else if (n == 8)
        {
            (c.Found, c.Duck) = (u < 2.6f ? on : 0f, u > 3f ? Mathf.SmoothStep(3f, 3.3f, u) * (1f - Mathf.SmoothStep(4.6f, 4.9f, u)) : 0f);
            if (c.Found > 0.35f) Holds(HeldThing.Find, id, c.Found, ahead, 1f, weapon: _detail.WorksWithWeaponHand(model, id, false));
        }
        else if (n == 9) c.Watch = on;
        else if (n == 10) (c.Pry, c.PryAt) = (on, Mathf.PosMod(u, DetailedUnits.PryRound));
        else c.Stretch = on;
        mo.Until = 0f;
    }
}
