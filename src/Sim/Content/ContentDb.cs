using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Content;

/// <summary>
/// All content definitions (factions, techs, buildings, units, city-states and relics, and the combat role table), each list in
/// data file order, which gives every definition its stable index. Loaded from the JSON files in <c>data/</c> by
/// <see cref="ContentLoader"/>, which checks them first; read-only once loaded.
/// </summary>
public sealed class ContentDb
{
    private static readonly Lazy<ContentDb> s_default = new(ContentLoader.LoadEmbedded);

    private readonly List<UnitDef> _units = new();
    private readonly Dictionary<string, UnitDef> _unitsById = new(StringComparer.Ordinal);
    private readonly List<BuildingDef> _buildings = new();
    private readonly Dictionary<string, BuildingDef> _buildingsById = new(StringComparer.Ordinal);
    private readonly List<TechDef> _techs = new();
    private readonly Dictionary<string, TechDef> _techsById = new(StringComparer.Ordinal);
    private readonly List<FactionDef> _factions = new();
    private readonly Dictionary<string, FactionDef> _factionsById = new(StringComparer.Ordinal);
    private readonly List<CityStateDef> _cityStates = new();
    private readonly Dictionary<string, CityStateDef> _cityStatesById = new(StringComparer.Ordinal);
    private readonly List<RelicDef> _relics = new();
    private readonly Dictionary<string, RelicDef> _relicsById = new(StringComparer.Ordinal);
    private readonly List<RuinFindDef> _ruinFinds = new();
    private readonly List<BandDef> _bands = new();
    private readonly List<CompanyDef> _companies = new();
    private readonly List<OmenDef> _omens = new();
    private readonly List<WorldEventDef> _worldEvents = new();
    private readonly List<WaveDef> _waves = new();
    private readonly List<QuestDef> _quests = new();
    private readonly List<AchievementDef> _achievements = new();
    private readonly List<HeroSkillDef> _heroSkills = new();
    private readonly List<LeaderDef> _leaders = new();
    private readonly List<MissionDef> _missions = new();
    private readonly List<ConquestRegionDef> _regions = new();
    private readonly List<BoonDef> _boons = new();
    private readonly List<ConquestTwistDef> _twists = new();
    private readonly List<BlueprintDef> _blueprints = new();
    private readonly List<SurvivalBoonDef> _survivalBoons = new();
    private readonly List<WaveTwistDef> _waveTwists = new();

    internal ContentDb() { }

    /// <summary>The game's own data, built into the core from <c>data/*.json</c>. Loaded and checked on first use.</summary>
    public static ContentDb Default => s_default.Value;

    public IReadOnlyList<UnitDef> Units => _units;
    /// <summary>
    /// The unit types that are trained at a building, except caravans, carts and ships, in data order.
    /// Not forms units evolve into, monsters, mercenaries, or other units that only come about in play.
    /// </summary>
    public IReadOnlyList<UnitDef> BaseUnits { get; internal set; } = Array.Empty<UnitDef>();
    /// <summary>
    /// The base units matches start with, in data order: <see cref="BaseUnits"/> but those marked
    /// <c>"start": false</c> (the healer, issue #42), which are only trained, and those of one faction. Each
    /// faction's own list, with its own units in place of those it replaces, is <see cref="FactionDef.StartUnits"/>.
    /// </summary>
    public IReadOnlyList<UnitDef> StartUnits { get; internal set; } = Array.Empty<UnitDef>();
    /// <summary>The monsters that keep a lair on the way from every start (<see cref="LairDef.AtStarts"/>), in data order.</summary>
    public IReadOnlyList<UnitDef> LairMonsters { get; internal set; } = Array.Empty<UnitDef>();
    /// <summary>The monsters whose lairs are spread across the map (a lair with a <c>biome</c> and <c>count</c>), in data order.</summary>
    public IReadOnlyList<UnitDef> WildMonsters { get; internal set; } = Array.Empty<UnitDef>();
    /// <summary>True if any unit is living stone (<see cref="UnitDef.Stone"/>, the gargoyles).</summary>
    public bool AnyStone { get; internal set; }
    /// <summary>True if any unit has a stare that turns to stone (<see cref="UnitDef.Gaze"/>, the basilisks).</summary>
    public bool AnyGaze { get; internal set; }
    /// <summary>The mimics (<see cref="UnitDef.Mimic"/>), in data order: the first places the treasure chests (MonsterSystem.Mimics.cs).</summary>
    public IReadOnlyList<UnitDef> Mimics { get; internal set; } = Array.Empty<UnitDef>();
    /// <summary>The monsters whose lairs are in the map's cavern (a lair with <c>cavern</c>), in data order.</summary>
    public IReadOnlyList<UnitDef> CavernMonsters { get; internal set; } = Array.Empty<UnitDef>();
    /// <summary>The wild game whose herds are spread across the map (a unit with <c>game</c>), in data order (see <see cref="Units.MonsterSystem.PlaceHerds"/>).</summary>
    public IReadOnlyList<UnitDef> GameAnimals { get; internal set; } = Array.Empty<UnitDef>();
    /// <summary>The monster that guards the map's dusk tree (a lair with <c>duskTree</c>), or null if none does.</summary>
    public UnitDef? DuskWarden { get; internal set; }
    /// <summary>The monsters that guard the sealed vaults in the deep caves (a lair with <c>vault</c>), in data order (see <see cref="World.RuinSystem"/>).</summary>
    public IReadOnlyList<UnitDef> VaultGuards { get; internal set; } = Array.Empty<UnitDef>();
    /// <summary>The monsters that haunt the haunted ruins (a lair with <c>haunt</c>), in data order (see <see cref="World.RuinSystem"/>).</summary>
    public IReadOnlyList<UnitDef> HauntGuards { get; internal set; } = Array.Empty<UnitDef>();
    public IReadOnlyList<BuildingDef> Buildings => _buildings;
    public IReadOnlyList<TechDef> Techs => _techs;
    public IReadOnlyList<FactionDef> Factions => _factions;
    /// <summary>The city-states every match has a town of (see <see cref="Economy.CityStateSystem"/>).</summary>
    public IReadOnlyList<CityStateDef> CityStates => _cityStates;
    /// <summary>The relics units can take up as monster lairs' prizes (see <see cref="RelicDef"/>).</summary>
    public IReadOnlyList<RelicDef> Relics => _relics;
    /// <summary>What the map's old ruins hold, one find to a ruin (see <see cref="RuinFindDef"/>, <see cref="World.RuinSystem"/>).</summary>
    public IReadOnlyList<RuinFindDef> RuinFinds => _ruinFinds;
    /// <summary>The lost bands camped out in the wild, one to a camp (see <see cref="BandDef"/>, <see cref="World.BandSystem"/>).</summary>
    public IReadOnlyList<BandDef> Bands => _bands;
    /// <summary>The mercenary companies camped out in the wild, for hire (see <see cref="CompanyDef"/>, <see cref="Units.MercenarySystem"/>).</summary>
    public IReadOnlyList<CompanyDef> Companies => _companies;
    /// <summary>The omens of the waking, in the data's order (see <see cref="OmenDef"/>, <see cref="World.OmenSystem"/>).</summary>
    public IReadOnlyList<OmenDef> Omens => _omens;
    /// <summary>The world events, in the data's order (see <see cref="WorldEventDef"/>, <see cref="World.WorldEventSystem"/>).</summary>
    public IReadOnlyList<WorldEventDef> WorldEvents => _worldEvents;
    /// <summary>The waves of Survival, in the data's order (see <see cref="WaveDef"/>, <see cref="World.SurvivalSystem"/>).</summary>
    public IReadOnlyList<WaveDef> Waves => _waves;
    /// <summary>The quests given by people out in the wild (see <see cref="QuestDef"/>, <see cref="World.QuestSystem"/>).</summary>
    public IReadOnlyList<QuestDef> Quests => _quests;
    /// <summary>The achievements, in the data's order (see <see cref="AchievementDef"/>, <see cref="Achievements"/>).</summary>
    public IReadOnlyList<AchievementDef> Achievements => _achievements;
    /// <summary>The skills heroes learn as they level, in the data's order (see <see cref="HeroSkillDef"/>, <see cref="Units.HeroSystem"/>).</summary>
    public IReadOnlyList<HeroSkillDef> HeroSkills => _heroSkills;
    /// <summary>The computer players' leaders, in the data's order (see <see cref="LeaderDef"/>, <see cref="LeaderSystem"/>).</summary>
    public IReadOnlyList<LeaderDef> Leaders => _leaders;

    /// <summary>The story missions of the campaign, in its order (see <see cref="MissionDef"/>, <see cref="World.CampaignSystem"/>).</summary>
    public IReadOnlyList<MissionDef> Missions => _missions;

    /// <summary>The regions of the conquest map, in the data's order (see <see cref="ConquestRegionDef"/>, <see cref="World.ConquestRun"/>).</summary>
    public IReadOnlyList<ConquestRegionDef> Regions => _regions;

    /// <summary>The conquest's lasting rewards, in the data's order (see <see cref="BoonDef"/>).</summary>
    public IReadOnlyList<BoonDef> Boons => _boons;

    /// <summary>The conquest's twists, dealt to the regions of a run, in the data's order (see <see cref="ConquestTwistDef"/>).</summary>
    public IReadOnlyList<ConquestTwistDef> Twists => _twists;
    /// <summary>The ready-made town blueprints (data/blueprints.json), in data order.</summary>
    public IReadOnlyList<BlueprintDef> Blueprints => _blueprints;

    /// <summary>The boons of Survival, in the data's order (see <see cref="SurvivalBoonDef"/>).</summary>
    public IReadOnlyList<SurvivalBoonDef> SurvivalBoons => _survivalBoons;

    /// <summary>The twists on the waves of Survival, in the data's order (see <see cref="WaveTwistDef"/>).</summary>
    public IReadOnlyList<WaveTwistDef> WaveTwists => _waveTwists;

    /// <summary>The Survival boon with this id, or null.</summary>
    public SurvivalBoonDef? SurvivalBoon(string id)
    {
        foreach (var b in _survivalBoons)
            if (b.Id == id) return b;
        return null;
    }

    /// <summary>The conquest twist with this id, or null.</summary>
    public ConquestTwistDef? Twist(string id)
    {
        foreach (var t in _twists)
            if (t.Id == id) return t;
        return null;
    }

    /// <summary>The conquest region with this id, or null.</summary>
    public ConquestRegionDef? Region(string id)
    {
        foreach (var r in _regions)
            if (r.Id == id) return r;
        return null;
    }

    /// <summary>The conquest boon with this id, or null.</summary>
    public BoonDef? Boon(string id)
    {
        foreach (var b in _boons)
            if (b.Id == id) return b;
        return null;
    }

    /// <summary>The story mission with this id, or null.</summary>
    public MissionDef? Mission(string id)
    {
        foreach (var m in _missions)
            if (m.Id == id) return m;
        return null;
    }

    /// <summary>The leader with this id, or null.</summary>
    public LeaderDef? Leader(string id)
    {
        foreach (var l in _leaders)
            if (l.Id == id) return l;
        return null;
    }

    /// <summary>The skills a hero of this type is offered at this hero level, in the data's order (none for most).</summary>
    public List<HeroSkillDef> SkillsAt(UnitDef hero, int level)
    {
        var list = new List<HeroSkillDef>();
        foreach (var s in _heroSkills)
            if (s.Hero == hero && s.Level == level) list.Add(s);
        return list;
    }

    /// <summary>The hero skill with this id, or null.</summary>
    public HeroSkillDef? HeroSkill(string id)
    {
        foreach (var s in _heroSkills)
            if (s.Id == id) return s;
        return null;
    }

    /// <summary>
    /// The side of the wild monsters (<see cref="Simulation.WildPlayer"/>): not a playable faction and not in
    /// <see cref="Factions"/>. Its units earn no experience and tame nothing.
    /// </summary>
    public FactionDef Wild { get; } = new() { Id = "wild", Name = "Wild", Description = "Monsters that guard their lairs.", Index = -1 };

    /// <summary>
    /// Hash of everything in the data that affects play (not names, descriptions or models). Command logs
    /// record it, so a replay made with different data says so instead of drifting apart.
    /// </summary>
    public ulong Hash { get; internal set; }

    /// <summary>True if some tech lets players lay roads; then only players who have one can.</summary>
    public bool RoadsNeedTech { get; internal set; }

    /// <summary>The role table: which roles are strong against which (<c>data/roles.json</c>).</summary>
    public CombatRules Combat { get; } = new();

    public UnitDef Unit(string id) =>
        _unitsById.TryGetValue(id, out var d) ? d : throw new KeyNotFoundException($"Unknown unit '{id}'");

    public bool TryGetUnit(string id, out UnitDef def) => _unitsById.TryGetValue(id, out def!);

    public BuildingDef Building(string id) =>
        _buildingsById.TryGetValue(id, out var d) ? d : throw new KeyNotFoundException($"Unknown building '{id}'");

    public bool TryGetBuilding(string id, out BuildingDef def) => _buildingsById.TryGetValue(id, out def!);

    public TechDef Tech(string id) =>
        _techsById.TryGetValue(id, out var d) ? d : throw new KeyNotFoundException($"Unknown tech '{id}'");

    public bool TryGetTech(string id, out TechDef def) => _techsById.TryGetValue(id, out def!);

    public FactionDef Faction(string id) =>
        _factionsById.TryGetValue(id, out var d) ? d : throw new KeyNotFoundException($"Unknown faction '{id}'");

    public bool TryGetFaction(string id, out FactionDef def) => _factionsById.TryGetValue(id, out def!);

    public CityStateDef CityState(string id) =>
        _cityStatesById.TryGetValue(id, out var d) ? d : throw new KeyNotFoundException($"Unknown city-state '{id}'");

    public bool TryGetCityState(string id, out CityStateDef def) => _cityStatesById.TryGetValue(id, out def!);

    public RelicDef Relic(string id) =>
        _relicsById.TryGetValue(id, out var d) ? d : throw new KeyNotFoundException($"Unknown relic '{id}'");

    public bool TryGetRelic(string id, out RelicDef def) => _relicsById.TryGetValue(id, out def!);

    /// <summary>The units and buildings a tech unlocks (those that require it), units first, in data order.</summary>
    public List<string> UnlockedBy(TechDef tech)
    {
        var names = new List<string>();
        foreach (var u in _units)
            if (Contains(u.Requires, tech)) names.Add(u.Name);
        foreach (var b in _buildings)
            if (Contains(b.Requires, tech)) names.Add(b.Name);
        return names;
    }

    /// <summary>The techs that require this one, in data order.</summary>
    public List<TechDef> LeadsTo(TechDef tech)
    {
        var list = new List<TechDef>();
        foreach (var t in _techs)
            if (Contains(t.Requires, tech)) list.Add(t);
        return list;
    }

    private static bool Contains(IReadOnlyList<TechDef> list, TechDef tech)
    {
        foreach (var t in list)
            if (t == tech) return true;
        return false;
    }

    // Duplicates are reported by the loader before it adds anything, so these only guard against bugs.
    internal void Add(UnitDef def)
    {
        def.Index = _units.Count;
        _unitsById.Add(def.Id, def);
        _units.Add(def);
    }

    internal void Add(BuildingDef def)
    {
        def.Index = _buildings.Count;
        _buildingsById.Add(def.Id, def);
        _buildings.Add(def);
    }

    internal void Add(TechDef def)
    {
        def.Index = _techs.Count;
        _techsById.Add(def.Id, def);
        _techs.Add(def);
    }

    internal void Add(FactionDef def)
    {
        def.Index = _factions.Count;
        _factionsById.Add(def.Id, def);
        _factions.Add(def);
    }

    internal void Add(CityStateDef def)
    {
        def.Index = _cityStates.Count;
        _cityStatesById.Add(def.Id, def);
        _cityStates.Add(def);
    }

    internal void Add(RelicDef def)
    {
        def.Index = _relics.Count;
        _relicsById.Add(def.Id, def);
        _relics.Add(def);
    }

    internal void Add(BandDef def)
    {
        def.Index = _bands.Count;
        _bands.Add(def);
    }

    internal void Add(CompanyDef def)
    {
        def.Index = _companies.Count;
        _companies.Add(def);
    }

    internal void Add(LeaderDef def)
    {
        def.Index = _leaders.Count;
        _leaders.Add(def);
    }

    internal void Add(HeroSkillDef def)
    {
        def.Index = _heroSkills.Count;
        _heroSkills.Add(def);
    }

    internal void Add(OmenDef def)
    {
        def.Index = _omens.Count;
        _omens.Add(def);
    }

    internal void Add(WorldEventDef def)
    {
        def.Index = _worldEvents.Count;
        _worldEvents.Add(def);
    }

    internal void Add(ConquestRegionDef def)
    {
        def.Index = _regions.Count;
        _regions.Add(def);
    }

    internal void Add(BlueprintDef def)
    {
        def.Index = _blueprints.Count;
        _blueprints.Add(def);
    }

    internal void Add(ConquestTwistDef def)
    {
        def.Index = _twists.Count;
        _twists.Add(def);
    }

    internal void Add(BoonDef def)
    {
        def.Index = _boons.Count;
        _boons.Add(def);
    }

    internal void Add(MissionDef def)
    {
        def.Index = _missions.Count;
        _missions.Add(def);
    }

    internal void Add(SurvivalBoonDef def)
    {
        def.Index = _survivalBoons.Count;
        _survivalBoons.Add(def);
    }

    internal void Add(WaveTwistDef def)
    {
        def.Index = _waveTwists.Count;
        _waveTwists.Add(def);
    }

    internal void Add(WaveDef def)
    {
        def.Index = _waves.Count;
        _waves.Add(def);
    }

    internal void Add(QuestDef def)
    {
        def.Index = _quests.Count;
        _quests.Add(def);
    }

    internal void Add(AchievementDef def)
    {
        def.Index = _achievements.Count;
        _achievements.Add(def);
    }

    internal void Add(RuinFindDef def)
    {
        def.Index = _ruinFinds.Count;
        _ruinFinds.Add(def);
    }
}
