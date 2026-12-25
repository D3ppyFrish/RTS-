using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.World;

/// <summary>Why a story mission was lost (see <see cref="CampaignSystem.Loss"/>).</summary>
public enum MissionLoss : byte
{
    /// <summary>Not lost.</summary>
    None,
    /// <summary>The player's last town hall fell (with Landfall, their camp before it was finished).</summary>
    TownFell,
    /// <summary>The hero the mission follows fell (<see cref="MissionDef.KeepHero"/>).</summary>
    HeroFell,
    /// <summary>A stage took longer than its <see cref="MissionStageDef.Limit"/>.</summary>
    TimeRanOut,
    /// <summary>The player surrendered.</summary>
    GaveUp,
}

/// <summary>
/// Story missions (a match setting, <see cref="Simulation.Mission"/>; see "Story missions" in docs/rules.md): the campaign
/// of <c>data/missions.json</c> (<see cref="MissionDef"/>), played by <see cref="Player"/> from the west start, alone or
/// against one computer rival in the east.
///
/// <para><b>The start.</b> On the first tick the mission's <see cref="MissionDef.Units"/> are given beside the start and its
/// <see cref="MissionDef.Goods"/> put in the town hall (with Landfall, in the camp), and the first stage starts.</para>
///
/// <para><b>Stages</b> come one after another: each starts by telling its story (<see cref="GameEventKind.MissionLine"/>) and
/// its objective (<see cref="GameEventKind.MissionStage"/>), sends its forces, and is done when its goal is met
/// (checked once a second): its reward goes into the town hall and the next starts. With the last done the mission is won.
/// Winning the match outright (every rival out) wins it too.</para>
///
/// <para><b>Forces</b> are wild monsters, from a bearing round the start <see cref="MissionForceDef.Distance"/> columns out
/// (the nearest spot to it that can be walked to from the start), <see cref="MissionForceDef.Delay"/> seconds into their
/// stage; or lying in wait part of the way to a reach stage's place until the hero comes near (an ambush). They make for
/// the town hall (battering it once within <see cref="BatterRange"/>) or for the hero, fighting everything on the way.</para>
///
/// <para><b>Lost</b>: the player's last town hall falls, the hero falls when the mission keeps them, a stage runs past its
/// limit, or the player surrenders (see <see cref="MissionLoss"/>; <see cref="MatchSystem"/> ends the match).</para>
/// </summary>
public sealed class CampaignSystem
{
    private const int Tps = Simulation.TicksPerSecond;
    /// <summary>The player who plays the mission: the west start.</summary>
    public const int Player = 0;
    /// <summary>Columns from the town hall that a force making for it stops walking and batters it.</summary>
    public const int BatterRange = 10;
    /// <summary>How far round a force's spot it may come out, and a place may be found.</summary>
    private const int Search = 16;

    private static readonly (int X, int Z)[] Bearings = { (0, -10), (7, -7), (10, 0), (7, 7), (0, 10), (-7, 7), (-10, 0), (-7, -7) };

    /// <summary>A force of a stage: where it comes from, whether it has come, and its monsters still in the wild.</summary>
    public sealed class Force
    {
        public required MissionForceDef Def { get; init; }
        /// <summary>The stage it belongs to, and its place in the stage's list.</summary>
        public int Stage { get; init; }
        public int Index { get; init; }
        /// <summary>Where it comes out (or lies in wait), or -1 with nowhere found.</summary>
        public int X { get; internal set; } = -1;
        public int Z { get; internal set; } = -1;
        /// <summary>True once it came out.</summary>
        public bool Came { get; internal set; }
        /// <summary>The tick it came out (its story told), or -1.</summary>
        public long CameAt { get; internal set; } = -1;
        internal readonly List<int> Ids = new();
        /// <summary>Its monsters still in the wild (ids).</summary>
        public IReadOnlyList<int> Monsters => Ids;
    }

    private readonly Simulation _sim;
    private readonly List<Force> _forces = new();
    private int[] _seen = Array.Empty<int>();
    private int _stamp;
    private bool _begun;
    private bool _warbandSet; // the mission's warband given to the warlord (MissionDef.Warband)
    private bool _won;
    private int _warlord;
    private bool _eventSent; // the mission's world event announced (MissionDef.Event)
    private long _soulsAtStart; // the souls the player had gathered as the stage started (MissionGoal.Souls)
    private int _vault = -1; // the vault a vault stage opens (an index into RuinSystem.Vaults), or -1

    public CampaignSystem(Simulation sim) => _sim = sim;

    /// <summary>The mission played, or null for a match that is not one.</summary>
    public MissionDef? Def => _sim.Mission;
    /// <summary>The stage the player is on (an index into <see cref="MissionDef.Stages"/>); the stage count once all are done.</summary>
    public int Stage { get; private set; }
    /// <summary>The stage the player is on, or null once all are done (or before the mission starts).</summary>
    public MissionStageDef? Current => Def is { } d && _begun && Stage < d.Stages.Count ? d.Stages[Stage] : null;
    /// <summary>The tick the current stage started.</summary>
    public long StageStart { get; private set; }
    /// <summary>The hero the mission follows (a unit id), or 0.</summary>
    public int Hero { get; private set; }
    /// <summary>The player's start, which bearings and distances count from.</summary>
    public int StartX { get; private set; } = -1;
    public int StartZ { get; private set; } = -1;
    /// <summary>The current stage's place (a reach stage, a relic stage's foe, a vault stage's vault), or -1.</summary>
    public int PlaceX { get; private set; } = -1;
    public int PlaceZ { get; private set; } = -1;
    /// <summary>The level of the current stage's place underground (a vault), or -1 for one on the land.</summary>
    public int PlaceY { get; private set; } = -1;
    /// <summary>The sealed vault the current stage opens, or null.</summary>
    public AncientRuin? Vault => _vault >= 0 && _vault < _sim.Ruins.Vaults.Count && Current?.Goal == MissionGoal.Vault ? _sim.Ruins.Vaults[_vault] : null;
    /// <summary>Every force sent so far or still to come, in order.</summary>
    public IReadOnlyList<Force> Forces => _forces;
    /// <summary>Why the mission was lost, or <see cref="MissionLoss.None"/>.</summary>
    public MissionLoss Loss => _loss != MissionLoss.None || Def == null || _won || !_sim.Match.Over || _sim.Match.Winner == Player ? _loss
        : _sim.Economy.TownHall(Player) == null ? MissionLoss.TownFell : MissionLoss.GaveUp;
    private MissionLoss _loss;

    /// <summary>True once the mission is won: its last stage done, or the match won outright.</summary>
    public bool Won => Def != null && _loss == MissionLoss.None && (_won || _sim.Match.Over && _sim.Match.Winner == Player);
    /// <summary>True once the mission is lost (see <see cref="Loss"/>), or the match ended with someone else winning.</summary>
    public bool Lost => Def != null && !Won && (_loss != MissionLoss.None || _sim.Match.Over);
    /// <summary>The mission is over, won or lost.</summary>
    public bool Over => Won || Lost;
    /// <summary>Won (the last stage done): the match ends at once (see <see cref="MatchSystem"/>).</summary>
    internal bool Finished => _won && _loss == MissionLoss.None;
    /// <summary>Lost by the mission's own rules (see <see cref="Loss"/>): the match ends at once.</summary>
    internal bool Failed => _loss != MissionLoss.None;

    /// <summary>Ticks left of the current stage: of a hold stage until it is done, else of its limit; -1 with neither.</summary>
    public long TicksLeft
    {
        get
        {
            if (Current is not { } s) return -1;
            long end = s.Goal == MissionGoal.Hold ? StageStart + (long)s.Seconds * Tps : s.Limit > 0 ? StageStart + (long)s.Limit * Tps : -1;
            return end < 0 ? -1 : Math.Max(0, end - _sim.Tick);
        }
    }

    /// <summary>How far the current stage's goal has got and what it needs: (have, need), or (0, 0) for a goal with no count.</summary>
    public (int Have, int Need) Progress()
    {
        if (Current is not { } s) return (0, 0);
        return s.Goal switch
        {
            MissionGoal.Build => (Math.Min(s.Count, Built(s)), s.Count),
            MissionGoal.Army => (Math.Min(s.Count, Soldiers()), s.Count),
            MissionGoal.Defeat => (Math.Max(0, StageForces(Stage, out _) - Left(Stage)), StageForces(Stage, out _)),
            MissionGoal.Souls => ((int)Math.Min(s.Count, Reaped()), s.Count),
            MissionGoal.Cities => (Math.Min(CitiesNeeded(s), Held()), CitiesNeeded(s)),
            _ => (0, 0),
        };
    }

    /// <summary>The monsters of the stage's forces that came, and whether all of them came yet.</summary>
    private int StageForces(int stage, out bool allCame)
    {
        int n = 0;
        allCame = true;
        foreach (var f in _forces)
        {
            if (f.Stage != stage) continue;
            if (!f.Came) allCame = false;
            foreach (var (_, c) in f.Def.Units) n += c;
        }
        return n;
    }

    /// <summary>Monsters of the stage's forces still in the wild.</summary>
    private int Left(int stage)
    {
        int n = 0;
        foreach (var f in _forces)
            if (f.Stage == stage) n += f.Came ? f.Ids.Count : Count(f.Def);
        return n;
    }

    private static int Count(MissionForceDef f)
    {
        int n = 0;
        foreach (var (_, c) in f.Units) n += c;
        return n;
    }

    /// <summary>
    /// Where the player should look for the current stage: its place, the relic lying on the ground, the vault, the
    /// city-state's town nearest not yet held, the warlord or his camp, or the force out nearest; null if nowhere.
    /// </summary>
    public (int X, int Z)? Mark()
    {
        if (Current is not { } s) return null;
        if (s.Goal is MissionGoal.Reach or MissionGoal.Vault && PlaceX >= 0) return (PlaceX, PlaceZ);
        if (s.Goal == MissionGoal.Relic)
        {
            foreach (var item in _sim.Items.Items)
                if (item.Relic == s.Relic) return (item.X, item.Z);
        }
        if (s.Goal == MissionGoal.Cities)
        {
            CityState? best = null;
            long bestD = long.MaxValue;
            foreach (var town in _sim.Cities.Towns)
            {
                if (town.Holder == Player) continue;
                long d = (long)(town.X - StartX) * (town.X - StartX) + (long)(town.Z - StartZ) * (town.Z - StartZ);
                if (d < bestD) (bestD, best) = (d, town);
            }
            if (best != null) return (best.X, best.Z);
        }
        if (s.Goal is MissionGoal.RazeCamp or MissionGoal.SlayWarlord && Warlord() is { } lair)
        {
            int i = _warlord != 0 ? _sim.Units.IndexOf(_warlord) : -1;
            if (s.Goal == MissionGoal.SlayWarlord && i >= 0) return (_sim.Units.X[i].FloorToInt(), _sim.Units.Z[i].FloorToInt());
            return (lair.X, lair.Z);
        }
        foreach (var f in _forces)
            if (f.Came && f.Ids.Count > 0 && _sim.Units.IndexOf(f.Ids[0]) is int k and >= 0)
                return (_sim.Units.X[k].FloorToInt(), _sim.Units.Z[k].FloorToInt());
        if (PlaceX >= 0) return (PlaceX, PlaceZ);
        return null;
    }

    /// <summary>
    /// The story told so far in the current stage (or the victory's, once won), in the order it was said: the stage's lines
    /// whose time has come, and the lines of its forces that came.
    /// </summary>
    public List<MissionLine> Story()
    {
        var said = new List<(long At, int Order, MissionLine Line)>();
        if (Def is not { } def) return new List<MissionLine>();
        if (Won)
        {
            var v = new List<MissionLine>(def.Victory);
            return v;
        }
        if (Current is not { } s) return new List<MissionLine>();
        long now = _sim.Tick;
        for (int k = 0; k < s.Lines.Count; k++)
        {
            long at = StageStart + (long)s.Lines[k].At * Tps;
            if (at <= now) said.Add((at, k, s.Lines[k]));
        }
        foreach (var f in _forces)
        {
            if (f.Stage != Stage || f.CameAt < 0) continue;
            for (int k = 0; k < f.Def.Lines.Count; k++) said.Add((f.CameAt, 1000 * (f.Index + 1) + k, f.Def.Lines[k]));
        }
        said.Sort((a, b) => a.At != b.At ? a.At.CompareTo(b.At) : a.Order.CompareTo(b.Order));
        var lines = new List<MissionLine>(said.Count);
        foreach (var x in said) lines.Add(x.Line);
        return lines;
    }

    /// <summary>
    /// The story line a <see cref="GameEventKind.MissionLine"/> event tells (its stage and line, as <see cref="EventLog"/>
    /// gives them: a stage's own line, 1000 × (force + 1) + line for a force's, or stage -1 for the victory's), or null.
    /// </summary>
    public static MissionLine? LineOf(MissionDef def, int stage, int line)
    {
        if (stage < 0) return line >= 0 && line < def.Victory.Count ? def.Victory[line] : null;
        if (stage >= def.Stages.Count) return null;
        var s = def.Stages[stage];
        if (line < 1000) return line >= 0 && line < s.Lines.Count ? s.Lines[line] : null;
        int f = line / 1000 - 1, k = line % 1000;
        return f < s.Forces.Count && k < s.Forces[f].Lines.Count ? s.Forces[f].Lines[k] : null;
    }

    /// <summary>Souls the player has gathered since the stage started.</summary>
    private long Reaped() => _sim.Economy.Player(Player).SoulsGathered - _soulsAtStart;

    /// <summary>The city-states' towns the player holds.</summary>
    private int Held()
    {
        int n = 0;
        foreach (var town in _sim.Cities.Towns)
            if (town.Holder == Player) n++;
        return n;
    }

    /// <summary>The towns a cities stage needs held: its count, or every town if the map has fewer.</summary>
    private int CitiesNeeded(MissionStageDef s) => Math.Min(s.Count, _sim.Cities.Towns.Count);

    /// <summary>The name a story line's speaker is shown with: the warlord chief's or the rival leader's for "{warlord}" and "{rival}".</summary>
    public string Speaker(MissionLine line)
    {
        if (line.By == "{warlord}")
            return Warlord() is { } lair && MonsterSystem.ChiefOf(lair) is { } chief ? chief.FullName : "The warlord";
        if (line.By == "{rival}")
        {
            int rival = 1 - Player;
            return _sim.Leaders.Of(rival) is { } l ? l.Name : Def?.RivalLeader?.Name ?? "Your rival";
        }
        return line.By;
    }

    /// <summary>The map's warlord's camp, or null if the map has none.</summary>
    public Lair? Warlord()
    {
        foreach (var lair in _sim.Monsters.Warlords) return lair;
        // Before his first step the warlord has not risen at his camp yet.
        foreach (var lair in _sim.Monsters.Lairs)
            if (lair.Monster.Lair?.Warlord != null) return lair;
        return null;
    }

    internal void Step()
    {
        if (Def is not { } def) return;
        if (!_begun) Begin(def);
        if (Over) return;
        // The warlord's warband the mission gives him, once he has risen at his camp.
        if (def.Warband > 0 && !_warbandSet && Warlord() is { } camp && _sim.Monsters.FillWarband(camp, def.Warband)) _warbandSet = true;
        long t = _sim.Tick;
        // The mission's world event, on time (world events are otherwise off in a mission).
        if (def.Event != null && !_eventSent && t >= (long)def.EventAt * Tps)
        {
            _eventSent = true;
            _sim.Happenings.Announce(def.Event);
        }
        if (t % Tps != 0) return;
        int p = Player;
        // Lost?
        if (!_sim.Match.InPlay(p))
        {
            Lose(_sim.Economy.TownHall(p) == null ? MissionLoss.TownFell : MissionLoss.GaveUp);
            return;
        }
        if (_sim.Economy.TownHall(p) == null && !(_sim.Landfall && _sim.Landings.Camp(p) != null))
        {
            Lose(MissionLoss.TownFell);
            return;
        }
        if (def.KeepHero && Hero != 0 && !Alive(Hero))
        {
            Lose(MissionLoss.HeroFell);
            return;
        }
        var stage = def.Stages[Stage];
        if (stage.Limit > 0 && t - StageStart >= (long)stage.Limit * Tps && !Done(stage))
        {
            Lose(MissionLoss.TimeRanOut);
            return;
        }
        Prune();
        Send();
        Drive();
        // Lines said partway through the stage.
        for (int k = 0; k < stage.Lines.Count; k++)
            if (stage.Lines[k].At > 0 && t - StageStart == (long)stage.Lines[k].At * Tps) _sim.Events.MissionLine(p, Stage, k);
        // Done? Then on to the next stage, or won.
        if (!Done(stage)) return;
        if (_sim.Economy.TownHall(p) is { } hall)
            foreach (var g in stage.Reward) hall.Stock[(int)g.Good] += g.Amount;
        _sim.Events.MissionStageDone(p, Stage);
        if (Stage + 1 >= def.Stages.Count)
        {
            Stage = def.Stages.Count;
            _won = true;
            for (int k = 0; k < def.Victory.Count; k++) _sim.Events.MissionLine(p, -1, k);
            return;
        }
        StartStage(Stage + 1);
    }

    private void Lose(MissionLoss loss)
    {
        _loss = loss;
        _sim.Events.MissionLost(Player, (int)loss);
    }

    private bool Alive(int id)
    {
        int i = _sim.Units.IndexOf(id);
        return i >= 0 && _sim.Units.Owner[i] == Player;
    }

    /// <summary>The first tick: the mission's units and goods, and its first stage.</summary>
    private void Begin(MissionDef def)
    {
        _begun = true;
        int p = Player;
        foreach (var s in _sim.Map.Starts)
            if (s.Player == p) (StartX, StartZ) = (s.X, s.Z);
        if (StartX < 0) (StartX, StartZ) = (_sim.World.SizeX / 2, _sim.World.SizeZ / 2);
        var faction = _sim.FactionOf(p);
        int k = 0;
        foreach (var (unit, n) in def.Units)
        {
            var own = faction.Own(unit);
            for (int c = 0; c < n; c++)
            {
                int id = -1;
                // In rows north of the start (the usual units stand to the south).
                for (int tries = 0; id < 0 && tries < 40; tries++, k++)
                {
                    int x = Math.Clamp(StartX - 5 + k % 10, 0, _sim.World.SizeX - 1);
                    int z = Math.Clamp(StartZ - 6 - k / 10, 0, _sim.World.SizeZ - 1);
                    if (_sim.Buildings.At(x, Math.Max(0, Walk.GroundLevel(_sim.World, x, z)), z) != null) continue;
                    id = _sim.SpawnUnit(p, own.Id, x, z);
                }
                k++;
                if (id > 0 && Hero == 0 && def.Hero != null && unit == def.Hero) Hero = id;
            }
        }
        var store = _sim.Economy.TownHall(p) ?? (_sim.Landfall ? _sim.Landings.Camp(p) : null);
        if (store != null)
            foreach (var g in def.Goods) store.Stock[(int)g.Good] += g.Amount;
        foreach (var tech in def.Techs) Grant(p, tech);
        StartStage(0);
    }

    /// <summary>The tech, and every tech it needs first, known to the player.</summary>
    private void Grant(int p, Content.TechDef tech)
    {
        if (_sim.Economy.HasTech(p, tech)) return;
        foreach (var before in tech.Requires) Grant(p, before);
        _sim.Economy.Grant(p, tech);
    }

    private void StartStage(int stage)
    {
        var def = Def!;
        Stage = stage;
        StageStart = _sim.Tick;
        var s = def.Stages[stage];
        (PlaceX, PlaceY, PlaceZ) = (-1, -1, -1);
        _soulsAtStart = _sim.Economy.Player(Player).SoulsGathered;
        _vault = -1;
        if (s.Goal == MissionGoal.Vault && NearestVault() is { } vault)
        {
            // The old writing points the way: the player knows where it lies from the start of the stage.
            _vault = IndexOf(vault);
            _sim.Ruins.Reveal(Player, vault);
            (PlaceX, PlaceY, PlaceZ) = (vault.X, vault.Y + 1, vault.Z);
        }
        if (s.Goal == MissionGoal.Relic && s.Bearing >= 0 && FindSpot(s.Bearing, s.Distance) is { } foe) (PlaceX, PlaceZ) = foe;
        if (s.Goal == MissionGoal.Reach)
        {
            if (s.Bearing < 0) (PlaceX, PlaceZ) = (StartX, StartZ);
            else if (FindSpot(s.Bearing, s.Distance) is { } spot) (PlaceX, PlaceZ) = spot;
            else (PlaceX, PlaceZ) = (StartX, StartZ);
        }
        for (int k = 0; k < s.Forces.Count; k++)
        {
            var fd = s.Forces[k];
            var force = new Force { Def = fd, Stage = stage, Index = k };
            (int X, int Z)? at = fd.Bearing >= 0 ? FindSpot(fd.Bearing, fd.Distance)
                : PlaceX >= 0 ? Near(StartX + (PlaceX - StartX) * fd.Along / 100, StartZ + (PlaceZ - StartZ) * fd.Along / 100) : null;
            if (at is { } a) (force.X, force.Z) = a;
            _forces.Add(force);
        }
        for (int k = 0; k < s.Lines.Count; k++)
            if (s.Lines[k].At == 0) _sim.Events.MissionLine(Player, stage, k); // the rest are said on time (see Step)
        int y = PlaceY >= 0 ? PlaceY : PlaceX >= 0 ? Math.Max(0, Walk.GroundLevel(_sim.World, PlaceX, PlaceZ)) : -1;
        _sim.Events.MissionStage(Player, stage, PlaceX, y, PlaceZ);
    }

    /// <summary>True if the stage's goal is met.</summary>
    private bool Done(MissionStageDef s)
    {
        switch (s.Goal)
        {
            case MissionGoal.Build: return Built(s) >= s.Count;
            case MissionGoal.Army: return Soldiers() >= s.Count;
            case MissionGoal.Defeat:
                StageForces(Stage, out bool all);
                return all && Left(Stage) == 0;
            case MissionGoal.Hold: return _sim.Tick - StageStart >= (long)s.Seconds * Tps;
            case MissionGoal.Reach:
                if (Hero == 0 || _sim.Units.IndexOf(Hero) is not (int i and >= 0)) return false;
                int dx = _sim.Units.X[i].FloorToInt() - PlaceX, dz = _sim.Units.Z[i].FloorToInt() - PlaceZ;
                return dx * dx + dz * dz <= s.Radius * s.Radius;
            case MissionGoal.RazeCamp:
                if (Warlord() is not { } camp) return true; // no warlord on this map: nothing to do
                return camp.Totem == 0 || _sim.Monsters.TotemDown(camp);
            case MissionGoal.SlayWarlord:
                if (Warlord() is not { } lair) return true;
                if (_warlord == 0 && lair.Pack.Count > 0 && _sim.Units.IndexOf(lair.Pack[0]) is int w and >= 0 && _sim.Monsters.IsWarlord(w))
                    _warlord = lair.Pack[0];
                if (_warlord == 0) return lair.Cleared;
                int n = _sim.Units.IndexOf(_warlord);
                return n < 0 || _sim.Units.Owner[n] != Simulation.WildPlayer;
            case MissionGoal.Conquer: return false; // won with the match (see Won)
            case MissionGoal.Souls: return Reaped() >= s.Count;
            case MissionGoal.Cities: return Held() >= CitiesNeeded(s);
            case MissionGoal.Vault:
                if (_vault < 0 || _vault >= _sim.Ruins.Vaults.Count) return true; // no vault on this map: nothing to open
                return _sim.Ruins.Vaults[_vault].SearchedBy == Player;
            case MissionGoal.Relic:
                if (Hero == 0 || _sim.Units.IndexOf(Hero) is not (int h and >= 0) || s.Relic == null) return false;
                return _sim.RelicsOf(h).Contains(s.Relic);
        }
        return false;
    }

    /// <summary>The player's finished buildings of the stage's kind (their faction's own in its place).</summary>
    private int Built(MissionStageDef s)
    {
        var want = _sim.FactionOf(Player).Own(s.Building!);
        int n = 0;
        foreach (var b in _sim.Buildings.All)
            if (b.Owner == Player && b.Active && (b.Def == want || b.Def == s.Building)) n++;
        return n;
    }

    /// <summary>
    /// The player's soldiers alive: every fighting unit, not workers, caravans, carts or ships; or for a stage that names
    /// a unit, the player's units of that type (their faction's own in its place).
    /// </summary>
    private int Soldiers()
    {
        var u = _sim.Units;
        var only = Current?.Unit;
        var own = only != null ? _sim.FactionOf(Player).Own(only) : null;
        int n = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != Player) continue;
            var d = _sim.Content.Units[u.Def[i]];
            if (only != null ? d == only || d == own : d.Role is not (UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler or UnitRole.Boat)) n++;
        }
        return n;
    }

    private int IndexOf(AncientRuin vault)
    {
        for (int k = 0; k < _sim.Ruins.Vaults.Count; k++)
            if (_sim.Ruins.Vaults[k] == vault) return k;
        return -1;
    }

    /// <summary>The sealed vault nearest the start not yet searched, or null if the map has none.</summary>
    private AncientRuin? NearestVault()
    {
        AncientRuin? best = null;
        long bestD = long.MaxValue;
        foreach (var v in _sim.Ruins.Vaults)
        {
            if (v.Searched) continue;
            long d = (long)(v.X - StartX) * (v.X - StartX) + (long)(v.Z - StartZ) * (v.Z - StartZ);
            if (d < bestD) (bestD, best) = (d, v);
        }
        return best;
    }

    /// <summary>Forgets each force's monsters killed or beaten.</summary>
    private void Prune()
    {
        var u = _sim.Units;
        foreach (var f in _forces)
            f.Ids.RemoveAll(id => u.IndexOf(id) is int i && (i < 0 || u.Owner[i] != Simulation.WildPlayer || u.Subdued[i]));
    }

    /// <summary>Sends the forces that are due: their delay passed, or the hero came near where they lie in wait.</summary>
    private void Send()
    {
        foreach (var f in _forces)
        {
            if (f.Came || f.Stage != Stage) continue;
            if (f.Def.Trigger > 0)
            {
                if (f.X < 0 || !Near(f.X, f.Z, f.Def.Trigger)) continue;
            }
            else if (_sim.Tick - StageStart < (long)f.Def.Delay * Tps) continue;
            f.Came = true;
            f.CameAt = _sim.Tick;
            for (int k = 0; k < f.Def.Lines.Count; k++) _sim.Events.MissionLine(Player, f.Stage, 1000 * (f.Index + 1) + k);
            if (f.X < 0) continue; // nowhere to come from: lost in the wild
            Stamp(f.X, f.Z, Search + 4);
            var spots = Spots(f.X, f.Z, Count(f.Def));
            if (spots.Count == 0) continue;
            int next = 0;
            foreach (var (unit, n) in f.Def.Units)
                for (int c = 0; c < n; c++)
                {
                    var (x, y, z) = spots[next++ % spots.Count];
                    int id = _sim.SpawnUnit(Simulation.WildPlayer, unit.Id, x, z, y);
                    if (id > 0) f.Ids.Add(id);
                }
            _sim.Events.MissionForce(Player, f.Stage, f.Index, f.X, spots[0].Y, f.Z, f.Ids.Count);
        }
    }

    /// <summary>True if the hero (or with none, any unit of the player's) is within <paramref name="range"/> columns of (x, z).</summary>
    private bool Near(int x, int z, int range)
    {
        var u = _sim.Units;
        if (Hero != 0)
        {
            int i = u.IndexOf(Hero);
            if (i < 0) return false;
            int dx = u.X[i].FloorToInt() - x, dz = u.Z[i].FloorToInt() - z;
            return dx * dx + dz * dz <= range * range;
        }
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != Player) continue;
            int dx = u.X[i].FloorToInt() - x, dz = u.Z[i].FloorToInt() - z;
            if (dx * dx + dz * dz <= range * range) return true;
        }
        return false;
    }

    /// <summary>Once a second: each force's monsters with nothing to do go on for the hero or the town, and batter the town hall once near it.</summary>
    private void Drive()
    {
        var u = _sim.Units;
        var walk = new List<int>();
        var batter = new List<int>();
        int hero = Hero != 0 && Alive(Hero) ? u.IndexOf(Hero) : -1;
        foreach (var f in _forces)
        {
            if (!f.Came || f.Ids.Count == 0) continue;
            walk.Clear();
            batter.Clear();
            if (f.Def.Target == MissionTarget.Hero && hero >= 0)
            {
                int hx = u.X[hero].FloorToInt(), hz = u.Z[hero].FloorToInt();
                foreach (int id in f.Ids)
                {
                    int i = u.IndexOf(id);
                    if (u.Target[i] != 0 || u.TargetBuilding[i] != 0) continue;
                    // Idle, or walking somewhere the hero has left: after him again.
                    int dx = u.DestX[i] - hx, dz = u.DestZ[i] - hz;
                    if (u.Order[i] == UnitOrder.Idle || dx * dx + dz * dz > 64) walk.Add(id);
                }
                if (walk.Count > 0) _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, walk.ToArray(), hx, hz));
                continue;
            }
            int first = u.IndexOf(f.Ids[0]);
            var goal = Goal(u.X[first].FloorToInt(), u.Z[first].FloorToInt());
            if (goal == null) continue;
            int gx = goal.X + goal.Def.SizeX / 2, gz = goal.Z + goal.Def.SizeZ / 2;
            foreach (int id in f.Ids)
            {
                int i = u.IndexOf(id);
                if (u.Target[i] != 0 || u.TargetBuilding[i] != 0 || u.Order[i] != UnitOrder.Idle) continue;
                if (goal.ColumnDistance(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) <= BatterRange) batter.Add(id);
                else walk.Add(id);
            }
            if (batter.Count > 0) _sim.Issue(new AttackBuildingCommand(Simulation.WildPlayer, batter.ToArray(), goal.Id));
            if (walk.Count > 0) _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, walk.ToArray(), gx, gz));
        }
    }

    /// <summary>The player's town hall nearest (x, z), or with none their building nearest it (not a plan); null if none.</summary>
    private Building? Goal(int x, int z)
    {
        Building? hall = null, any = null;
        long hallD = long.MaxValue, anyD = long.MaxValue;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner != Player || b.State == BuildingState.Planned) continue;
            int mx = b.X + b.Def.SizeX / 2, mz = b.Z + b.Def.SizeZ / 2;
            long d = (long)(mx - x) * (mx - x) + (long)(mz - z) * (mz - z);
            if (b.Def.Kind == BuildingKind.TownHall && (b.Active || b.State == BuildingState.Site) && d < hallD) (hallD, hall) = (d, b);
            if (d < anyD) (anyD, any) = (d, b);
        }
        return hall ?? any;
    }

    /// <summary>
    /// The spot on <paramref name="bearing"/> about <paramref name="distance"/> columns from the start that can be walked to
    /// from it; with none there (the sea, a cliff, the map's edge), the spot as far out on a bearing beside it (one eighth
    /// round either way, clockwise first), so that a far place stays far; and only with none on those either, nearer in.
    /// Null if none at all.
    /// </summary>
    private (int X, int Z)? FindSpot(int bearing, int distance)
    {
        for (int d = distance; d >= 8; d = d * 3 / 4)
            foreach (int b in new[] { bearing, (bearing + 1) % 8, (bearing + 7) % 8 })
            {
                var (bx, bz) = Bearings[b];
                int tx = StartX + bx * d / 10, tz = StartZ + bz * d / 10;
                // Off the map on this bearing: the clamped spot would be nearer than asked, so only the bearing asked takes it.
                if (b != bearing && (tx < 1 || tz < 1 || tx > _sim.World.SizeX - 2 || tz > _sim.World.SizeZ - 2)) continue;
                tx = Math.Clamp(tx, 1, _sim.World.SizeX - 2);
                tz = Math.Clamp(tz, 1, _sim.World.SizeZ - 2);
                if (Near(tx, tz) is { } spot) return spot;
            }
        return null;
    }

    /// <summary>The dry, open column nearest (x, z), within <see cref="Search"/>, that can be walked to from the start; null if none.</summary>
    private (int X, int Z)? Near(int tx, int tz)
    {
        Stamp(tx, tz, Search);
        var w = _sim.World;
        var g = _sim.Walkable;
        int best = -1, bx = 0, bz = 0;
        for (int z = tz - Search; z <= tz + Search; z++)
        for (int x = tx - Search; x <= tx + Search; x++)
        {
            if (!Open(x, z)) continue;
            int d = (x - tx) * (x - tx) + (z - tz) * (z - tz);
            if (best < 0 || d < best) (best, bx, bz) = (d, x, z);
        }
        return best < 0 ? null : (bx, bz);
    }

    private bool Open(int x, int z)
    {
        var w = _sim.World;
        if (!w.InBounds(x, 0, z) || _seen[z * w.SizeX + x] != _stamp) return false;
        int y = Walk.GroundLevel(w, x, z);
        int node = y < 0 ? -1 : _sim.Walkable.Node(x, z, y);
        return node >= 0 && !_sim.Walkable.IsWet(node) && !_sim.Walkable.IsHazard(node) && _sim.Buildings.At(x, y, z) == null;
    }

    /// <summary>
    /// Marks (with <see cref="_stamp"/>) the columns that can be walked to from round the start, within the box from the
    /// start to <paramref name="margin"/> columns past (x, z).
    /// </summary>
    private void Stamp(int tx, int tz, int margin)
    {
        var w = _sim.World;
        var g = _sim.Walkable;
        if (_seen.Length != w.SizeX * w.SizeZ) _seen = new int[w.SizeX * w.SizeZ];
        _stamp++;
        int x0 = Math.Min(StartX, tx) - margin - 8, x1 = Math.Max(StartX, tx) + margin + 8;
        int z0 = Math.Min(StartZ, tz) - margin - 8, z1 = Math.Max(StartZ, tz) + margin + 8;
        var open = new Queue<int>();
        var nodes = new HashSet<int>();
        for (int z = StartZ - 12; z <= StartZ + 12; z++)
        for (int x = StartX - 12; x <= StartX + 12; x++)
        {
            int y = w.InBounds(x, 0, z) ? Walk.GroundLevel(w, x, z) : -1;
            int n = y < 0 ? -1 : g.Node(x, z, y);
            if (n >= 0 && _sim.Buildings.At(x, y, z) == null && nodes.Add(n)) open.Enqueue(n);
        }
        while (open.Count > 0)
        {
            int a = open.Dequeue();
            _seen[g.ColumnZ(a) * w.SizeX + g.ColumnX(a)] = _stamp;
            for (int d = 0; d < 8; d++)
            {
                int b = g.Step(a, d);
                if (b < 0) continue;
                int bx = g.ColumnX(b), bz = g.ColumnZ(b);
                if (bx < x0 || bx > x1 || bz < z0 || bz > z1 || !nodes.Add(b)) continue;
                open.Enqueue(b);
            }
        }
    }

    /// <summary>Dry, open columns round (x, z) that can be walked to from the start, nearest first.</summary>
    private List<(int X, int Y, int Z)> Spots(int cx, int cz, int count)
    {
        var w = _sim.World;
        var spots = new List<(int, int, int)>();
        int want = Math.Max(4, count);
        for (int r = 0; r <= 10 && spots.Count < want; r++)
        for (int dz = -r; dz <= r && spots.Count < want; dz++)
        for (int dx = -r; dx <= r && spots.Count < want; dx++)
        {
            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
            int x = cx + dx, z = cz + dz;
            if (!Open(x, z)) continue;
            spots.Add((x, Walk.GroundLevel(w, x, z), z));
        }
        return spots;
    }

    public ulong ComputeHash()
    {
        ulong h = 0xCBF29CE484222325UL;
        void Mix(long v) { h = (h ^ (ulong)v) * 0x100000001B3UL; }
        Mix(Def?.Index ?? -1); Mix(Stage); Mix(StageStart); Mix(Hero); Mix(PlaceX); Mix(PlaceZ); Mix((int)_loss); Mix(_won ? 1 : 0); Mix(_warlord); Mix(_warbandSet ? 1 : 0);
        Mix(PlaceY); Mix(_eventSent ? 1 : 0); Mix(_soulsAtStart); Mix(_vault);
        foreach (var f in _forces)
        {
            Mix(f.Stage); Mix(f.Index); Mix(f.X); Mix(f.Z); Mix(f.Came ? 1 : 0); Mix(f.CameAt);
            foreach (int id in f.Ids) Mix(id);
        }
        return h;
    }
}
