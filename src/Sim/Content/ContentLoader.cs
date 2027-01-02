using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Sim.Content;

/// <summary>Game data that failed its checks: every problem found, one line each.</summary>
public sealed class ContentException : Exception
{
    public IReadOnlyList<string> Errors { get; }

    public ContentException(IReadOnlyList<string> errors) : base(Format(errors))
    {
        Errors = errors;
    }

    private static string Format(IReadOnlyList<string> errors) =>
        $"The game data has {errors.Count} problem{(errors.Count == 1 ? "" : "s")}:\n  " + string.Join("\n  ", errors);
}

/// <summary>
/// Loads content from six JSON files, <c>factions.json</c>, <c>techs.json</c>, <c>buildings.json</c>,
/// <c>units.json</c>, the combat role table <c>roles.json</c> and <c>citystates.json</c> (each describes its
/// fields in a comment at the top), and checks it before the game uses it: unknown or misspelt fields, missing or out-of-range
/// values, duplicate ids, references to ids that do not exist, prerequisite cycles, techs or units that
/// would need another faction's techs, a role table with a role missing, listed twice, or both strong
/// and weak against another, and evolution forms that loop or that no unit could ever reach.
/// Every problem is reported at once in a <see cref="ContentException"/>. The game's own files are built
/// into the core; <see cref="LoadDirectory"/> reads replacements from disk.
///
/// Ids are lower case letters, digits and underscores, starting with a letter; names of goods, roles,
/// kinds, blocks and effects are written the same way (<c>iron_ore</c>, <c>line_infantry</c>). Times are
/// whole seconds except attack times; those, speeds, ranges and multipliers may have decimals (read
/// without floating point, so every machine gets the same numbers).
/// </summary>
public static class ContentLoader
{
    /// <summary>
    /// The tech effects retired in the tech rework (issue #10): small stat buffs, refused with a message saying so.
    /// Research gives tools; the few buffs kept are large ones (<see cref="TechEffectType.Housing"/>,
    /// <see cref="TechEffectType.UnitHp"/>).
    /// </summary>
    public static readonly IReadOnlyList<string> RetiredEffects = new string[] { "gather_speed", "carry", "farm_yield", "unit_speed" };

    /// <summary>The data files, in the order they are read.</summary>
    public static readonly IReadOnlyList<string> Files =
        new[] { "factions.json", "techs.json", "buildings.json", "units.json", "roles.json", "citystates.json", "relics.json", "ruins.json", "bands.json", "companies.json", "omens.json", "events.json", "waves.json", "quests.json", "achievements.json", "heroskills.json", "leaders.json", "missions.json", "boons.json", "twists.json", "conquest.json", "survivalboons.json", "wavetwists.json", "blueprints.json" };

    private const int Tps = Simulation.TicksPerSecond;
    private const int MaxSeconds = 3600;

    private static readonly JsonDocumentOptions Options = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        MaxDepth = 16,
    };

    /// <summary>Building materials a building's walls, footing and roof may use.</summary>
    private static readonly BlockType[] Materials = { BlockType.Planks, BlockType.Thatch, BlockType.RoofTile, BlockType.StoneBrick, BlockType.Palisade, BlockType.Rampart, BlockType.Trestle, BlockType.Hive, BlockType.Livewood };

    /// <summary>Loads the game's own data, built into the core.</summary>
    public static ContentDb LoadEmbedded() => Load(EmbeddedText);

    /// <summary>The text of one of the game's own data files, or null if there is no such file.</summary>
    public static string? EmbeddedText(string file)
    {
        using var stream = typeof(ContentLoader).Assembly.GetManifestResourceStream("data/" + file);
        if (stream == null) return null;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>Loads data files from a directory (all four must be there).</summary>
    public static ContentDb LoadDirectory(string directory) => Load(file =>
    {
        string path = Path.Combine(directory, file);
        return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
    });

    /// <summary>Loads data from texts by file name (as in <see cref="Files"/>).</summary>
    public static ContentDb Load(IReadOnlyDictionary<string, string> files) =>
        Load(file => files.TryGetValue(file, out var text) ? text : null);

    /// <summary>Loads data, getting each file's text (null if the file is missing) from <paramref name="read"/>.</summary>
    public static ContentDb Load(Func<string, string?> read) => new Loader(read).Run();

    /// <summary>
    /// Snake-case name of an enum value, as data files write it: <c>LineInfantry</c> is <c>line_infantry</c>.
    /// </summary>
    public static string SnakeName<T>(T value) where T : struct, Enum
    {
        string name = value.ToString();
        var sb = new StringBuilder(name.Length + 4);
        for (int i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i])) sb.Append('_');
            sb.Append(char.ToLowerInvariant(name[i]));
        }
        return sb.ToString();
    }

    /// <summary>True if the text is a valid id: a lower case letter, then lower case letters, digits or underscores.</summary>
    public static bool IsId(string text)
    {
        if (text.Length is 0 or > 40 || text[0] < 'a' || text[0] > 'z') return false;
        foreach (char c in text)
            if (!(c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_')) return false;
        return true;
    }

    private static bool TryEnum<T>(string text, out T value) where T : struct, Enum
    {
        value = default;
        if (!IsId(text)) return false;
        var sb = new StringBuilder(text.Length);
        bool upper = true;
        foreach (char c in text)
        {
            if (c == '_')
            {
                upper = true;
                continue;
            }
            sb.Append(upper ? char.ToUpperInvariant(c) : c);
            upper = false;
        }
        return Enum.TryParse(sb.ToString(), ignoreCase: false, out value) && Enum.IsDefined(value) && SnakeName(value) == text;
    }

    private static string Names<T>() where T : struct, Enum
    {
        var names = new List<string>();
        foreach (var v in Enum.GetValues<T>()) names.Add(SnakeName(v));
        return string.Join(", ", names);
    }

    /// <summary>One load: reads every file, then resolves references between them, then checks the whole.</summary>
    private sealed class Loader
    {
        private readonly Func<string, string?> _read;
        private readonly List<string> _errors = new();
        private readonly ContentDb _db = new();
        private readonly List<JsonDocument> _docs = new();
        // References between definitions, resolved once every file has been read.
        private readonly List<Action> _resolve = new();

        public Loader(Func<string, string?> read) => _read = read;

        public ContentDb Run()
        {
            try
            {
                ReadFile("factions.json", "faction", ReadFaction);
                ReadFile("techs.json", "tech", ReadTech);
                ReadFile("buildings.json", "building", ReadBuilding);
                ReadFile("units.json", "unit", ReadUnit);
                ReadRoles("roles.json");
                ReadFile("citystates.json", "city-state", ReadCityState);
                ReadFile("relics.json", "relic", ReadRelic);
                ReadFile("ruins.json", "find", ReadRuinFind);
                ReadFile("bands.json", "band", ReadBand);
                ReadFile("companies.json", "company", ReadCompany);
                ReadFile("omens.json", "omen", ReadOmen);
                ReadFile("events.json", "world event", ReadWorldEvent);
                ReadFile("waves.json", "wave", ReadWave);
                ReadFile("quests.json", "quest", ReadQuest);
                ReadFile("achievements.json", "achievement", ReadAchievement);
                ReadFile("heroskills.json", "hero skill", ReadHeroSkill);
                ReadFile("leaders.json", "leader", ReadLeader);
                ReadFile("missions.json", "mission", ReadMission);
                ReadFile("boons.json", "boon", ReadBoon);
                ReadFile("twists.json", "twist", ReadTwist);
                ReadFile("conquest.json", "region", ReadRegion);
                ReadFile("survivalboons.json", "survival boon", ReadSurvivalBoon);
                ReadFile("wavetwists.json", "wave twist", ReadWaveTwist);
                if (_read("blueprints.json") != null) ReadFile("blueprints.json", "blueprint", ReadBlueprint);
                foreach (var resolve in _resolve) resolve();
                CheckTree();
                CheckFactions();
                CheckForms();
                CheckUpgrades();
                CheckRequired();
                CheckHeroSkills();
                CheckConquest();
                if (_errors.Count > 0) throw new ContentException(_errors);
                Finish();
                return _db;
            }
            finally
            {
                foreach (var doc in _docs) doc.Dispose();
            }
        }

        /// <summary>The file's JSON, or null (and reported) if it is missing or is not valid JSON.</summary>
        private JsonDocument? Parse(string file)
        {
            var text = _read(file);
            if (text == null)
            {
                _errors.Add($"{file} is missing");
                return null;
            }
            try
            {
                var doc = JsonDocument.Parse(text, Options);
                _docs.Add(doc);
                return doc;
            }
            catch (JsonException e)
            {
                string message = e.Message;
                int cut = message.IndexOf(" LineNumber:", StringComparison.Ordinal);
                if (cut > 0) message = message[..cut];
                _errors.Add($"{file} line {(e.LineNumber ?? 0) + 1}: {message}");
                return null;
            }
        }

        private void ReadFile(string file, string what, Action<Obj> read)
        {
            if (Parse(file) is not { } doc) return;
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                _errors.Add($"{file}: should be a list of {what}s: [ {{ ... }}, {{ ... }} ]");
                return;
            }
            int n = 0;
            foreach (var e in doc.RootElement.EnumerateArray())
            {
                n++;
                if (e.ValueKind != JsonValueKind.Object) _errors.Add($"{file}: {what} {n} should be an object: {{ ... }}");
                else read(new Obj(_errors, file, what, $"{what} {n}", e));
            }
        }

        // --- Files -------------------------------------------------------------------------------

        private void ReadFaction(Obj o)
        {
            var id = o.Id();
            o.Keys("id", "name", "description", "uiLook", "experience", "tamesMonsters", "tameMost", "duskTree", "aiStyle", "look", "replaces", "hiddenVillage", "native", "honour", "power", "grandSpell", "souls", "wellspring", "preview");
            if (id == null) return;
            if (_db.TryGetFaction(id, out _) || id == _db.Wild.Id)
            {
                o.Error(id == _db.Wild.Id ? "\"wild\" is the monsters' side, which the game provides" : "another faction already has this id");
                return;
            }
            var faction = new FactionDef
            {
                Id = id,
                Name = o.Str("name", true) ?? id,
                Description = o.Str("description", false) ?? "",
                UiLook = o.Str("uiLook", false) ?? "",
                Experience = Experience(o),
                TamesMonsters = o.Bool("tamesMonsters"),
                TameMost = o.Int("tameMost", 0, 1000, 0),
                DuskTree = o.Enum("duskTree", DuskTreeUse.None, required: false),
                AiStyle = o.Enum("aiStyle", AiStyle.Waves, required: false),
                Look = o.Enum("look", BuildingLook.Standard, required: false),
                HiddenVillage = o.Int("hiddenVillage", 0, 40, 0),
                Native = o.Bool("native"),
                Honour = Honour(o),
                Souls = Souls(o),
                Wellspring = Wellspring(o),
                Preview = o.Bool("preview"),
                Power = Power(o),
                GrandSpell = GrandSpell(o),
            };
            _db.Add(faction);
            Replacements(o, faction);
        }

        /// <summary>
        /// A faction's <c>"replaces": { "barracks": "brood_chamber", "spearman": "skitterling" }</c>: units and buildings
        /// it has its own in place of, resolved once every file is read. A unit is replaced by a unit and a building by a
        /// building, of the faction or of everyone, and never by one it replaces itself.
        /// </summary>
        private void Replacements(Obj faction, FactionDef def)
        {
            if (!faction.E.TryGetProperty("replaces", out var e)) return;
            var where = new Obj(_errors, faction.File, "replaces", $"{faction.Where}, replaces", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                where.Error("should be an object: { \"barracks\": \"brood_chamber\", \"spearman\": \"skitterling\" }");
                return;
            }
            var pairs = new List<(string From, string To)>();
            foreach (var p in e.EnumerateObject())
            {
                if (p.Value.ValueKind != JsonValueKind.String) where.Error($"\"{p.Name}\" should name what replaces it, as \"{p.Name}\": \"...\"");
                else pairs.Add((p.Name, p.Value.GetString()!));
            }
            _resolve.Add(() =>
            {
                var units = new List<(UnitDef, UnitDef)>();
                var buildings = new List<(BuildingDef, BuildingDef)>();
                foreach (var (from, to) in pairs)
                {
                    if (_db.TryGetUnit(from, out var fu))
                    {
                        if (!_db.TryGetUnit(to, out var tu)) where.Error($"\"{from}\" is a unit but \"{to}\", which replaces it, is not");
                        else if (tu.Faction != null && tu.Faction != def) where.Error($"\"{to}\" replaces \"{from}\", but only {tu.Faction.Id} have it");
                        else if (fu.Faction != null) where.Error($"\"{from}\" is {fu.Faction.Id}' own; only a unit of everyone's can be replaced");
                        else units.Add((fu, tu));
                    }
                    else if (_db.TryGetBuilding(from, out var fb))
                    {
                        if (!_db.TryGetBuilding(to, out var tb)) where.Error($"\"{from}\" is a building but \"{to}\", which replaces it, is not");
                        else if (tb.Faction != null && tb.Faction != def) where.Error($"\"{to}\" replaces \"{from}\", but only {tb.Faction.Id} can build it");
                        else if (fb.Faction != null) where.Error($"\"{from}\" is {fb.Faction.Id}' own; only a building of everyone's can be replaced");
                        else if (fb.Id == "town_hall") where.Error("the town hall cannot be replaced: every match starts with one");
                        else buildings.Add((fb, tb));
                    }
                    else where.Error($"\"{from}\" is neither a unit nor a building");
                }
                foreach (var (_, to) in units)
                foreach (var (f, _) in units)
                    if (f == to) where.Error($"\"{to.Id}\" replaces a unit but is replaced itself");
                foreach (var (_, to) in buildings)
                foreach (var (f, _) in buildings)
                    if (f == to) where.Error($"\"{to.Id}\" replaces a building but is replaced itself");
                def.UnitReplacements = units.ToArray();
                def.BuildingReplacements = buildings.ToArray();
            });
        }

        /// <summary>
        /// A lair's prizes, <c>"prizes": { "orcs": { "building": id }, "settlers": { "form": id } }</c>: for each
        /// faction one of a building put up on the den, a form, or a relic, resolved once every file is read.
        /// </summary>
        private void Prizes(Obj lair, LairDef def)
        {
            if (!lair.E.TryGetProperty("prizes", out var e)) return;
            var where = new Obj(_errors, lair.File, "prizes", $"{lair.Where}, prizes", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                where.Error("should be an object: { \"orcs\": { \"building\": \"wolf_lodge\" }, \"any\": { \"relic\": \"...\" } }");
                return;
            }
            var prizes = new List<LairPrize>();
            def.Prizes = prizes;
            foreach (var p in e.EnumerateObject())
            {
                var o = new Obj(_errors, lair.File, "prize", $"{lair.Where}, prizes, {p.Name}", p.Value);
                Content.FactionDef? faction = null; // "any": every faction without a prize of its own there
                if (p.Name != "any" && !_db.TryGetFaction(p.Name, out faction))
                {
                    o.Error($"\"{p.Name}\" is not a faction");
                    continue;
                }
                if (p.Value.ValueKind != JsonValueKind.Object)
                {
                    o.Error("should be an object: { \"building\": \"...\" }, { \"form\": \"...\" } or { \"relic\": \"...\" }");
                    continue;
                }
                o.Keys("building", "form", "relic");
                var building = o.Str("building", false);
                var form = o.Str("form", false);
                var relic = o.Str("relic", false);
                if ((building != null ? 1 : 0) + (form != null ? 1 : 0) + (relic != null ? 1 : 0) != 1)
                {
                    o.Error("needs one of \"building\" (put up on the den), \"form\" (a unit near the den takes it) or \"relic\" (a unit near the den takes it up)");
                    continue;
                }
                _resolve.Add(() =>
                {
                    if (building != null)
                    {
                        if (!_db.TryGetBuilding(building, out var b)) o.Error($"\"building\" is \"{building}\", which is not a building");
                        else if (!b.FromDen) o.Error($"\"building\" is \"{building}\", which needs \"fromDen\": true in buildings.json");
                        else if (b.Faction != null && b.Faction != faction) o.Error($"\"building\" is \"{building}\", which only {b.Faction.Id} can build");
                        else prizes.Add(new LairPrize(faction, new DenUse { Building = b }));
                    }
                    else if (form != null)
                    {
                        if (!_db.TryGetUnit(form, out var u)) o.Error($"\"form\" is \"{form}\", which is not a unit");
                        else if (!u.FromDen) o.Error($"\"form\" is \"{form}\", which needs \"fromDen\": true in units.json");
                        else if (u.Faction != null && u.Faction != faction) o.Error($"\"form\" is \"{form}\", which only {u.Faction.Id} have");
                        else prizes.Add(new LairPrize(faction, new DenUse { Form = u }));
                    }
                    else
                    {
                        if (!_db.TryGetRelic(relic!, out var r)) o.Error($"\"relic\" is \"{relic}\", which is not in relics.json");
                        else prizes.Add(new LairPrize(faction, new DenUse { Relic = r }));
                    }
                });
            }
        }

        /// <summary>A faction's experience rules, or null if its units earn none.</summary>
        private ExperienceRules? Experience(Obj faction)
        {
            if (!faction.E.TryGetProperty("experience", out var e)) return null;
            var o = new Obj(_errors, faction.File, "experience", $"{faction.Where}, experience", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"levels\": [ 150, 400 ], \"perDamage\": 1, ... }");
                return null;
            }
            o.Keys("levels", "perDamage", "perKill", "perBuildSecond", "perMinute");
            var levels = o.IntList("levels", 1, 1000000);
            if (levels.Count == 0) o.Error("needs \"levels\": the experience for each level, such as [ 150, 400 ]");
            for (int k = 1; k < levels.Count; k++)
            {
                if (levels[k] > levels[k - 1]) continue;
                o.Error("\"levels\" should rise: each level needs more experience than the one before");
                break;
            }
            return new ExperienceRules
            {
                Levels = levels.ToArray(),
                PerDamage = o.Int("perDamage", 0, 1000, 0),
                PerKill = o.Int("perKill", 0, 100000, 0),
                PerBuildSecond = o.Int("perBuildSecond", 0, 1000, 0),
                PerMinute = o.Int("perMinute", 0, 100000, 0),
            };
        }

        /// <summary>
        /// A faction's clan honour, <c>"honour": { "assassination": 2, "heroSlain": 10, "sabotage": 10, "scouting": 15,
        /// "scoutRange": 12, "buildingLost": 5, "hallLost": 20, "heroLost": 20 }</c>, or null if it keeps none.
        /// </summary>
        private HonourRules? Honour(Obj faction)
        {
            if (!faction.E.TryGetProperty("honour", out var e)) return null;
            var o = new Obj(_errors, faction.File, "honour", $"{faction.Where}, honour", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"assassination\": 2, \"sabotage\": 10, ... }");
                return null;
            }
            o.Keys("assassination", "heroSlain", "sabotage", "scouting", "scoutRange", "bounty", "buildingLost", "hallLost", "heroLost");
            return new HonourRules
            {
                Assassination = o.Int("assassination", 0, 10000, 2),
                HeroSlain = o.Int("heroSlain", 0, 10000, 10),
                Sabotage = o.Int("sabotage", 0, 10000, 10),
                Scouting = o.Int("scouting", 0, 10000, 15),
                ScoutRange = o.Int("scoutRange", 1, 64, 12),
                Bounty = o.Int("bounty", 0, 10000, 0),
                BuildingLost = o.Int("buildingLost", 0, 10000, 5),
                HallLost = o.Int("hallLost", 0, 10000, 20),
                HeroLost = o.Int("heroLost", 0, 10000, 20),
            };
        }

        /// <summary>
        /// A faction's wellspring, <c>"wellspring": { "mana": 1, "seconds": 3 }</c>: mana from each finished town hall,
        /// or null if it has none.
        /// </summary>
        private WellspringRules? Wellspring(Obj faction)
        {
            if (!faction.E.TryGetProperty("wellspring", out var e)) return null;
            var o = new Obj(_errors, faction.File, "wellspring", $"{faction.Where}, wellspring", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"mana\": 1, \"seconds\": 3 }");
                return null;
            }
            o.Keys("mana", "seconds");
            return new WellspringRules
            {
                Mana = o.Int("mana", 0, 1000, 1),
                Ticks = o.Int("seconds", 1, 600, 3) * Simulation.TicksPerSecond,
            };
        }

        /// <summary>
        /// A faction's harvest of souls, <c>"souls": { "reach": 10, "perDeath": 3, "hero": 15, "hall": 1, "hallSeconds": 5 }</c>,
        /// or null if it harvests none.
        /// </summary>
        private SoulRules? Souls(Obj faction)
        {
            if (!faction.E.TryGetProperty("souls", out var e)) return null;
            var o = new Obj(_errors, faction.File, "souls", $"{faction.Where}, souls", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"reach\": 10, \"perDeath\": 3, ... }");
                return null;
            }
            o.Keys("reach", "perDeath", "hero", "hall", "hallSeconds");
            return new SoulRules
            {
                Reach = o.Int("reach", 1, 64, 10),
                PerDeath = o.Int("perDeath", 0, 1000, 3),
                Hero = o.Int("hero", 0, 10000, 15),
                Hall = o.Int("hall", 0, 1000, 1),
                HallTicks = o.Int("hallSeconds", 1, 600, 5) * Simulation.TicksPerSecond,
            };
        }

        /// <summary>
        /// A faction's power, <c>"power": { "kind": "quake", "name": "Crack the earth", "radius": 8, "warn": 5, "seconds": 2,
        /// "amount": 15, "charge": { "taken": 60, "loss": 20 } }</c>, or null if it has none (see <see cref="PowerDef"/>).
        /// </summary>
        private PowerDef? Power(Obj faction)
        {
            if (!faction.E.TryGetProperty("power", out var e)) return null;
            var o = new Obj(_errors, faction.File, "power", $"{faction.Where}, power", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"kind\": \"quake\", \"name\": \"...\", ... }");
                return null;
            }
            o.Keys("kind", "name", "description", "radius", "warn", "seconds", "amount", "most", "unit", "charge");
            int damage = 0, ranged = 0, water = 0, taken = 0, kill = 0, loss = 0, tame = 0, trained = 0, mana = 0, honour = 0;
            if (e.TryGetProperty("charge", out var ce))
            {
                var c = new Obj(_errors, faction.File, "charge", $"{faction.Where}, power, charge", ce);
                if (ce.ValueKind != JsonValueKind.Object) c.Error("should be an object: { \"damage\": 40, \"kill\": 10 }");
                else
                {
                    c.Keys("damage", "ranged", "water", "taken", "kill", "loss", "tame", "trained", "mana", "honour");
                    damage = c.Int("damage", 0, 10000, 0);
                    ranged = c.Int("ranged", 0, 10000, 0);
                    water = c.Int("water", 0, 10000, 0);
                    taken = c.Int("taken", 0, 10000, 0);
                    kill = c.Int("kill", 0, 10000, 0);
                    loss = c.Int("loss", 0, 10000, 0);
                    tame = c.Int("tame", 0, 10000, 0);
                    trained = c.Int("trained", 0, 10000, 0);
                    mana = c.Int("mana", 0, 10000, 0);
                    honour = c.Int("honour", 0, 10000, 0);
                }
            }
            var unit = o.Str("unit", false);
            var def = new PowerDef
            {
                Kind = o.Enum("kind", PowerKind.Legends, required: true),
                Name = o.Str("name", true) ?? "",
                Description = o.Str("description", false) ?? "",
                Radius = o.Int("radius", 1, 40, 12),
                WarnTicks = o.Int("warn", 0, 60, 5) * Simulation.TicksPerSecond,
                Ticks = o.Int("seconds", 0, 600, 20) * Simulation.TicksPerSecond,
                Amount = o.Int("amount", 0, 10000, 0),
                Most = o.Int("most", 0, 100, 0),
                Unit = unit,
                PerDamage = damage, PerRanged = ranged, PerWater = water, PerTaken = taken, PerKill = kill, PerLoss = loss,
                PerTame = tame, PerTrained = trained, PerMana = mana, PerHonour = honour,
            };
            if (unit != null)
                _resolve.Add(() =>
                {
                    if (!_db.TryGetUnit(unit, out _)) o.Error($"\"unit\" is \"{unit}\", which is no unit");
                });
            return def;
        }

        /// <summary>
        /// A faction's grand spell, <c>"grandSpell": { "kind": "meteors", "name": "Meteor Storm", "mana": 300, "radius": 9,
        /// "channel": 4, "seconds": 6, "wait": 180, "amount": 45, "most": 12 }</c>, or null if it has none (see <see cref="GrandSpellDef"/>).
        /// </summary>
        private GrandSpellDef? GrandSpell(Obj faction)
        {
            if (!faction.E.TryGetProperty("grandSpell", out var e)) return null;
            var o = new Obj(_errors, faction.File, "grandSpell", $"{faction.Where}, grandSpell", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"kind\": \"meteors\", \"name\": \"...\", \"mana\": 300, ... }");
                return null;
            }
            o.Keys("kind", "name", "description", "mana", "radius", "channel", "seconds", "wait", "amount", "most", "unit", "casters");
            var unit = o.Str("unit", false);
            var casters = new List<string>();
            if (e.TryGetProperty("casters", out var ce))
            {
                if (ce.ValueKind != JsonValueKind.Array) o.Error("\"casters\" should be a list of unit ids");
                else foreach (var c in ce.EnumerateArray()) if (c.ValueKind == JsonValueKind.String) casters.Add(c.GetString()!);
            }
            var def = new GrandSpellDef
            {
                Kind = o.Enum("kind", GrandSpellKind.Meteors, required: true),
                Name = o.Str("name", true) ?? "",
                Description = o.Str("description", false) ?? "",
                Mana = o.Int("mana", 1, 100000, 300),
                Radius = o.Int("radius", 1, 40, 10),
                ChannelTicks = o.Int("channel", 1, 60, 4) * Simulation.TicksPerSecond,
                Ticks = o.Int("seconds", 0, 600, 10) * Simulation.TicksPerSecond,
                WaitTicks = o.Int("wait", 0, 3600, 180) * Simulation.TicksPerSecond,
                Amount = o.Int("amount", 0, 10000, 0),
                Most = o.Int("most", 0, 100, 0),
                Unit = unit,
                Casters = casters.ToArray(),
            };
            _resolve.Add(() =>
            {
                if (unit != null && !_db.TryGetUnit(unit, out _)) o.Error($"\"unit\" is \"{unit}\", which is no unit");
                foreach (var c in casters)
                    if (!_db.TryGetUnit(c, out _)) o.Error($"\"casters\" names \"{c}\", which is no unit");
            });
            return def;
        }

        /// <summary>A monster's lairs, or null if it keeps none.</summary>
        /// <summary>
        /// A unit's armour on each part, from <c>"armor": { "head": 2, "torso": 4, "arms": 1, "legs": 1 }</c>
        /// (parts left out have none). A beast names its torso "body" and has no arms.
        /// </summary>
        private int[] Armour(Obj unit, BodyPlan plan)
        {
            var armour = new int[Body.Parts];
            bool beast = plan == BodyPlan.Beast;
            if (Part(unit, "armor", beast ? "{ \"head\": 1, \"body\": 2, \"legs\": 1 }" : "{ \"head\": 2, \"torso\": 4, \"arms\": 1, \"legs\": 1 }") is not { } o)
                return armour;
            if (beast) o.Keys("head", "body", "legs");
            else o.Keys("head", "torso", "arms", "legs");
            armour[(int)BodyPart.Head] = o.Int("head", 0, 100, 0);
            armour[(int)BodyPart.Torso] = o.Int(beast ? "body" : "torso", 0, 100, 0);
            if (!beast) armour[(int)BodyPart.Arms] = o.Int("arms", 0, 100, 0);
            armour[(int)BodyPart.Legs] = o.Int("legs", 0, 100, 0);
            return armour;
        }

        private DrumDef? Drums(Obj unit)
        {
            if (!unit.E.TryGetProperty("drums", out var e)) return null;
            var o = new Obj(_errors, unit.File, "drums", $"{unit.Where}, drums", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"speed\": 40, \"blow\": 50, \"time\": 6, \"wait\": 60, \"heard\": 40 }");
                return null;
            }
            o.Keys("speed", "blow", "time", "wait", "heard");
            return new DrumDef
            {
                Speed = o.Int("speed", 0, 200, 40),
                Blow = o.Int("blow", 0, 400, 50),
                ChargeTicks = o.Int("time", 1, 60, 6) * Tps,
                WaitTicks = o.Int("wait", 1, MaxSeconds, 60) * Tps,
                Heard = o.Int("heard", 0, 128, 40),
            };
        }

        /// <summary>
        /// A webbing blow, from <c>"web": { "pace": 40, "time": 3 }</c> on a unit or a relic; or, with
        /// <paramref name="key"/> <c>"hobble"</c>, a hobbling bite of the same shape (no range).
        /// </summary>
        private GreeningDef? Greening(Obj owner)
        {
            if (!owner.E.TryGetProperty("greening", out var e)) return null;
            var o = new Obj(_errors, owner.File, "greening", $"{owner.Where}, greening", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"every\": 4, \"radius\": 8, \"most\": 8 }");
                return null;
            }
            o.Keys("every", "radius", "most");
            return new GreeningDef
            {
                EveryTicks = o.Int("every", 1, 120, 4) * Tps,
                Radius = o.Int("radius", 2, 16, 8),
                Most = o.Int("most", 1, 40, 8),
            };
        }

        private WebDef? Web(Obj owner, bool spits, string key = "web")
        {
            if (!owner.E.TryGetProperty(key, out var e)) return null;
            var o = new Obj(_errors, owner.File, key, $"{owner.Where}, {key}", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"pace\": 40, \"time\": 3 }");
                return null;
            }
            if (spits) o.Keys("pace", "time", "range", "every");
            else o.Keys("pace", "time");
            int range = spits ? o.Int("range", 0, 20, 0) : 0;
            int every = spits ? o.Int("every", 1, 60, 6) : 0;
            if (spits && e.TryGetProperty("every", out _) && range == 0) o.Error("\"every\" needs a \"range\" (how far the web is spat)");
            return new WebDef
            {
                Pace = o.Int("pace", 5, 95, 40),
                Ticks = o.Int("time", 1, 60, 3) * Tps,
                Range = Fix64.FromInt(range),
                EveryTicks = range > 0 ? every * Tps : 0,
            };
        }

        /// <summary>A bewitching blow, from <c>"bewitch": { "percent": 40, "time": 3 }</c> on a unit.</summary>
        private BewitchDef? Bewitch(Obj owner)
        {
            if (!owner.E.TryGetProperty("bewitch", out var e)) return null;
            var o = new Obj(_errors, owner.File, "bewitch", $"{owner.Where}, bewitch", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"percent\": 40, \"time\": 3 }");
                return null;
            }
            o.Keys("percent", "time");
            return new BewitchDef
            {
                Percent = o.Int("percent", 5, 90, 40),
                Ticks = o.Int("time", 1, 60, 3) * Tps,
            };
        }

        /// <summary>A beast won over with food, from <c>"befriend": { "food": 50, "seconds": 6 }</c> on a monster.</summary>
        private BefriendDef? Befriend(Obj owner)
        {
            if (!owner.E.TryGetProperty("befriend", out var e)) return null;
            var o = new Obj(_errors, owner.File, "befriend", $"{owner.Where}, befriend", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"food\": 50, \"seconds\": 6 }");
                return null;
            }
            o.Keys("food", "seconds");
            return new BefriendDef
            {
                Food = o.Int("food", 0, 1000, 50),
                Ticks = o.Int("seconds", 1, 120, 6) * Tps,
            };
        }

        /// <summary>A goring charge, from <c>"gore": { "run": 6, "blow": 100, "down": 1 }</c> on a unit.</summary>
        private GoreDef? Gore(Obj owner)
        {
            if (!owner.E.TryGetProperty("gore", out var e)) return null;
            var o = new Obj(_errors, owner.File, "gore", $"{owner.Where}, gore", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"run\": 6, \"blow\": 100, \"down\": 1 }");
                return null;
            }
            o.Keys("run", "blow", "down");
            return new GoreDef
            {
                Run = Fix64.FromInt(o.Int("run", 1, 64, 6)),
                Blow = o.Int("blow", 0, 400, 100),
                DownTicks = o.Int("down", 0, 10, 1) * Tps,
            };
        }

        /// <summary>
        /// A boss's fight, from <c>"boss": { "moves": [ { "id": "slam", "name": "Ground slam", "at": "foe", "range": 3,
        /// "radius": 4, "windup": 20, "damage": 70, "every": 9, "exposed": 30 } ], "open": 50, "wounded": { "at": 50,
        /// "armour": 2, "faster": 25, "summon": { "unit": "cave_crawler", "count": 4 }, "say": "..." } }</c> on a monster.
        /// </summary>
        private BossDef? Boss(Obj owner, AttackKind attack)
        {
            if (!owner.E.TryGetProperty("boss", out var e)) return null;
            var o = new Obj(_errors, owner.File, "boss", $"{owner.Where}, boss", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"moves\": [ ... ], \"open\": 50, \"wounded\": { ... } }");
                return null;
            }
            o.Keys("moves", "open", "wounded");
            var moves = new List<BossMoveDef>();
            if (!e.TryGetProperty("moves", out var me) || me.ValueKind != JsonValueKind.Array || me.GetArrayLength() == 0)
                o.Error("needs \"moves\": a list of at least one move");
            else
                foreach (var m in me.EnumerateArray())
                {
                    var mo = new Obj(_errors, owner.File, "move", $"{owner.Where}, boss, move {moves.Count + 1}", m);
                    if (m.ValueKind != JsonValueKind.Object)
                    {
                        mo.Error("should be an object: { \"id\": \"slam\", \"name\": \"Ground slam\", ... }");
                        continue;
                    }
                    mo.Keys("id", "name", "at", "range", "radius", "windup", "damage", "attack", "every", "first", "exposed", "wounded", "down", "burns");
                    var at = mo.Str("at", false) switch
                    {
                        null or "foe" => BossAim.Foe,
                        "self" => BossAim.Self,
                        "far" => BossAim.Far,
                        var other => Bad(mo, other),
                    };
                    var move = new BossMoveDef
                    {
                        Id = mo.Str("id", true) ?? "move",
                        Name = mo.Str("name", true) ?? "",
                        At = at,
                        Range = mo.Decimal("range", Fix64.Zero, Fix64.FromInt(24), Fix64.Zero, required: false),
                        Radius = mo.Decimal("radius", Fix64.One, Fix64.FromInt(8), Fix64.FromInt(3), required: false),
                        WindupTicks = mo.Int("windup", 5, 60, 20) * Tps / 10,
                        Damage = mo.Int("damage", 1, 500, 0, required: true),
                        Attack = mo.Enum("attack", attack, required: false),
                        EveryTicks = mo.Int("every", 2, 120, 10) * Tps,
                        FirstTicks = mo.Int("first", 0, 120, 4) * Tps,
                        ExposedTicks = mo.Int("exposed", 0, 100, 0) * Tps / 10,
                        Wounded = mo.Bool("wounded"),
                        DownTicks = mo.Int("down", 0, 50, 0) * Tps / 10,
                        Burns = mo.Int("burns", 0, 1000, 0),
                    };
                    if (at != BossAim.Self && move.Range <= Fix64.Zero) mo.Error("a move that lands on a foe (\"foe\" or \"far\") needs a \"range\"");
                    moves.Add(move);
                }
            var def = new BossDef
            {
                Moves = moves.ToArray(),
                OpenPercent = o.Int("open", 0, 300, 50),
                WoundedAt = 0,
            };
            if (e.TryGetProperty("wounded", out var we))
            {
                var w = new Obj(_errors, owner.File, "wounded", $"{owner.Where}, boss, wounded", we);
                if (we.ValueKind != JsonValueKind.Object)
                {
                    w.Error("should be an object: { \"at\": 50, \"armour\": 2, \"faster\": 25, \"say\": \"...\" }");
                    return def;
                }
                w.Keys("at", "armour", "faster", "summon", "say");
                string? summon = null;
                int count = 0;
                if (we.TryGetProperty("summon", out var se))
                {
                    var so = new Obj(_errors, owner.File, "summon", $"{owner.Where}, boss, wounded, summon", se);
                    so.Keys("unit", "count");
                    summon = so.Str("unit", true);
                    count = so.Int("count", 1, 20, 4);
                }
                def = new BossDef
                {
                    Moves = def.Moves,
                    OpenPercent = def.OpenPercent,
                    WoundedAt = w.Int("at", 5, 95, 50),
                    WoundedArmour = w.Int("armour", 0, 10, 0),
                    WoundedFaster = w.Int("faster", 0, 200, 0),
                    SummonCount = summon != null ? count : 0,
                    Say = w.Str("say", false) ?? "",
                };
                if (summon != null)
                {
                    var made = def;
                    _resolve.Add(() =>
                    {
                        if (!_db.TryGetUnit(summon, out var su) || su.Role != UnitRole.Monster) w.Error($"\"summon\" is \"{summon}\", which is not a monster in units.json");
                        else made.Summon = su;
                    });
                }
            }
            return def;

            static BossAim Bad(Obj mo, string other)
            {
                mo.Error($"\"at\" is \"{other}\"; it should be \"foe\", \"self\" or \"far\"");
                return BossAim.Foe;
            }
        }

        /// <summary>
        /// A colossus, from <c>"colossus": { "fall": { "length": 6, "width": 1.5, "damage": 120, "seconds": 2, "down": 2 },
        /// "crew": { "unit": "archer", "count": 3 }, "feeds": 2, "feedRadius": 8, "brittle": { "crush": 50 }, "arrive": 4,
        /// "spawn": { "unit": "skitterling", "count": 2, "every": 15, "most": 8 } }</c>.
        /// </summary>
        private ColossusDef? Colossus(Obj owner)
        {
            if (!owner.E.TryGetProperty("colossus", out var e)) return null;
            var o = new Obj(_errors, owner.File, "colossus", $"{owner.Where}, colossus", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"fall\": { ... }, \"crew\": { ... }, \"brittle\": { ... } }");
                return null;
            }
            o.Keys("fall", "crew", "feeds", "feedRadius", "brittle", "arrive", "spawn");
            int length = 6, damage = 120, seconds = 2, down = 2;
            Fix64 width = Fix64.FromRatio(3, 2);
            if (e.TryGetProperty("fall", out var fe))
            {
                var f = new Obj(_errors, owner.File, "fall", $"{owner.Where}, colossus, fall", fe);
                f.Keys("length", "width", "damage", "seconds", "down");
                length = f.Int("length", 1, 16, 6);
                width = f.Decimal("width", Fix64.Half, Fix64.FromInt(4), width, required: false);
                damage = f.Int("damage", 0, 1000, 120);
                seconds = f.Int("seconds", 1, 5, 2);
                down = f.Int("down", 0, 10, 2);
            }
            var brittle = new int[3];
            if (e.TryGetProperty("brittle", out var be))
            {
                var b = new Obj(_errors, owner.File, "brittle", $"{owner.Where}, colossus, brittle", be);
                b.Keys("slash", "pierce", "crush");
                brittle[(int)AttackKind.Slash] = b.Int("slash", 0, 500, 0);
                brittle[(int)AttackKind.Pierce] = b.Int("pierce", 0, 500, 0);
                brittle[(int)AttackKind.Crush] = b.Int("crush", 0, 500, 0);
            }
            string? crew = null;
            int count = 0;
            if (e.TryGetProperty("crew", out var ce))
            {
                var c = new Obj(_errors, owner.File, "crew", $"{owner.Where}, colossus, crew", ce);
                c.Keys("unit", "count");
                crew = c.Str("unit", true);
                count = c.Int("count", 1, 12, 3);
            }
            string? spawn = null;
            int spawnCount = 0, spawnEvery = 15, spawnMost = 8;
            if (e.TryGetProperty("spawn", out var se))
            {
                var sp = new Obj(_errors, owner.File, "spawn", $"{owner.Where}, colossus, spawn", se);
                sp.Keys("unit", "count", "every", "most");
                spawn = sp.Str("unit", true);
                spawnCount = sp.Int("count", 1, 8, 2);
                spawnEvery = sp.Int("every", 3, 120, 15);
                spawnMost = sp.Int("most", 1, 32, 8);
            }
            var def = new ColossusDef
            {
                SpawnCount = spawn != null ? spawnCount : 0,
                SpawnTicks = spawnEvery * Tps,
                SpawnMost = spawnMost,
                FallLength = length,
                FallWidth = width,
                FallDamage = damage,
                FallTicks = seconds * Tps,
                FallDown = down * Tps,
                CrewCount = crew != null ? count : 0,
                Feeds = o.Int("feeds", 0, 50, 0),
                FeedRadius = o.Int("feedRadius", 1, 32, 8),
                Brittle = brittle,
                ArriveRadius = o.Int("arrive", 0, 16, 4),
            };
            if (crew != null)
                _resolve.Add(() =>
                {
                    if (!_db.TryGetUnit(crew, out var cu) || cu.Colossus != null || cu.Role == UnitRole.Monster)
                        o.Error($"\"crew\" is \"{crew}\", which is not a soldier in units.json");
                    else def.Crew = cu;
                });
            if (spawn != null)
                _resolve.Add(() =>
                {
                    if (!_db.TryGetUnit(spawn, out var su) || su.Colossus != null || su.OneOfAKind || su.Role == UnitRole.Monster)
                        o.Error($"\"spawn\" is \"{spawn}\", which is not a soldier in units.json");
                    else def.Spawn = su;
                });
            return def;
        }

        /// <summary>Flight, from <c>"flies": { "height": 6, "low": 15, "snatch": true }</c> on a unit.</summary>
        private FlightDef? Flight(Obj owner)
        {
            if (!owner.E.TryGetProperty("flies", out var e)) return null;
            var o = new Obj(_errors, owner.File, "flies", $"{owner.Where}, flies", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"height\": 6, \"low\": 15, \"snatch\": true }");
                return null;
            }
            o.Keys("height", "low", "snatch", "ground", "grounded", "lift");
            int ground = o.Int("ground", 0, 200, 0);
            LiftDef? lift = null;
            if (e.TryGetProperty("lift", out var le))
            {
                var l = new Obj(_errors, owner.File, "lift", $"{owner.Where}, flies, lift", le);
                if (le.ValueKind != JsonValueKind.Object)
                    l.Error("should be an object: { \"most\": 120, \"carry\": 35, \"letGo\": 18, \"fall\": 8, \"pace\": 70, \"rise\": 3 }");
                else
                {
                    l.Keys("most", "carry", "letGo", "fall", "pace", "rise");
                    lift = new LiftDef
                    {
                        Most = l.Int("most", 1, 10000, 120),
                        CarryTicks = l.Int("carry", 5, 200, 35) * Tps / 10,
                        LetGo = l.Int("letGo", 1, 10000, 18),
                        Fall = l.Int("fall", 0, 1000, 8),
                        Pace = l.Int("pace", 10, 100, 70),
                        Rise = l.Int("rise", 0, 10, 3),
                    };
                }
            }
            var flight = new FlightDef
            {
                Height = o.Int("height", 3, 16, 6),
                LowTicks = o.Int("low", 0, 100, 15) * Tps / 10,
                Snatch = o.Bool("snatch"),
                Ground = ground,
                GroundedTicks = o.Int("grounded", 1, 60, 8) * Tps,
                Lift = lift,
            };
            return flight;
        }

        /// <summary>Living stone, from <c>"stone": { "blades": 25, "crush": 150, "wake": 3, "crack": 30, "mend": 4, "dive": 60, "down": 10, "prowl": 80 }</c>.</summary>
        private StoneDef? Stone(Obj owner)
        {
            if (!owner.E.TryGetProperty("stone", out var e)) return null;
            var o = new Obj(_errors, owner.File, "stone", $"{owner.Where}, stone", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"blades\": 25, \"crush\": 150, \"wake\": 3, \"crack\": 30, \"mend\": 4, \"dive\": 60, \"down\": 10, \"prowl\": 80 }");
                return null;
            }
            o.Keys("blades", "crush", "wake", "crack", "mend", "dive", "down", "prowl");
            if (!owner.E.TryGetProperty("flies", out _)) o.Error("a gargoyle \"flies\": it glides down off its perch");
            return new StoneDef
            {
                Blades = o.Int("blades", 0, 100, 25),
                Crush = o.Int("crush", 0, 500, 150),
                Wake = o.Int("wake", 0, 16, 3),
                CrackTicks = o.Int("crack", 1, 200, 30) * Tps / 10,
                Mend = o.Int("mend", 0, 100, 0),
                Dive = o.Int("dive", 0, 500, 0),
                DownTicks = o.Int("down", 0, 100, 0) * Tps / 10,
                Prowl = o.Int("prowl", 0, 256, 0),
            };
        }

        /// <summary>
        /// A mimic's ways, from <c>"mimic": { "bite": 250, "hold": 15, "unwary": 150, "spot": 7, "notice": 6, "guard": 6, "leash": 14,
        /// "settle": 20, "mend": 3, "chests": 5, "share": 35, "chest": { "gold": 60 } }</c>.
        /// </summary>
        private MimicDef? Mimic(Obj owner)
        {
            if (!owner.E.TryGetProperty("mimic", out var e)) return null;
            var o = new Obj(_errors, owner.File, "mimic", $"{owner.Where}, mimic", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"bite\": 250, \"hold\": 15, \"unwary\": 150, \"spot\": 7, \"notice\": 6, \"guard\": 6, \"leash\": 14, \"settle\": 20, \"mend\": 3, \"chests\": 5, \"share\": 35, \"chest\": { \"gold\": 60 } }");
                return null;
            }
            o.Keys("bite", "hold", "unwary", "spot", "notice", "guard", "leash", "settle", "mend", "chests", "share", "chest");
            var def = new MimicDef
            {
                Bite = o.Int("bite", 100, 1000, 250),
                HoldTicks = o.Int("hold", 0, 100, 15) * Tps / 10,
                Unwary = o.Int("unwary", 100, 500, 150),
                Spot = o.Int("spot", 1, 32, 7),
                NoticeTicks = o.Int("notice", 1, 120, 6) * Tps,
                Guard = o.Int("guard", 1, 32, 6),
                Leash = o.Int("leash", 1, 64, 14),
                SettleTicks = o.Int("settle", 1, 600, 20) * Tps,
                Mend = o.Int("mend", 0, 100, 0),
                Chests = o.Int("chests", 0, 64, 0),
                Share = o.Int("share", 0, 100, 0),
                Chest = o.Cost("chest"),
            };
            if (def.Leash < def.Guard) o.Error("\"leash\" should be at least \"guard\": it chases no further than it guards");
            if (def.Chests > 0 && def.Chest.Length == 0) o.Error("chests on the map need something in them (\"chest\")");
            return def;
        }

        /// <summary>A basilisk's stare, from <c>"gaze": { "range": 11, "cone": 70, "warn": 15, "stare": 30, "every": 70, "turn": 120, "track": 0, "stone": 25, "hold": 45, "free": 6 }</c>.</summary>
        private GazeDef? Gaze(Obj owner)
        {
            if (!owner.E.TryGetProperty("gaze", out var e)) return null;
            var o = new Obj(_errors, owner.File, "gaze", $"{owner.Where}, gaze", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"range\": 11, \"cone\": 70, \"warn\": 15, \"stare\": 30, \"every\": 70, \"turn\": 120, \"track\": 40, \"stone\": 25, \"hold\": 45, \"free\": 6 }");
                return null;
            }
            o.Keys("range", "cone", "warn", "stare", "every", "turn", "track", "stone", "hold", "free");
            return new GazeDef
            {
                Range = o.Int("range", 1, 40, 11),
                Cone = o.Int("cone", 0, 99, 70),
                WarnTicks = o.Int("warn", 0, 100, 15) * Tps / 10,
                StareTicks = o.Int("stare", 1, 200, 30) * Tps / 10,
                EveryTicks = o.Int("every", 0, 1000, 70) * Tps / 10,
                Turn = o.Int("turn", 1, 720, 120),
                Track = o.Int("track", 0, 720, 0),
                StoneTicks = o.Int("stone", 1, 200, 25) * Tps / 10,
                HoldTicks = o.Int("hold", 1, 600, 45) * Tps,
                FreeTicks = o.Int("free", 1, 120, 6) * Tps,
            };
        }

        /// <summary>An ooze's ways, from <c>"ooze": { "splits": "ooze", "pieces": 2, "engulf": 90, "digest": 4, "corrode": 400, "burns": 200, "feed": 40 }</c>.</summary>
        private (string? Splits, OozeDef Def)? Ooze(Obj owner)
        {
            if (!owner.E.TryGetProperty("ooze", out var e)) return null;
            var o = new Obj(_errors, owner.File, "ooze", $"{owner.Where}, ooze", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"splits\": \"ooze\", \"pieces\": 2, \"engulf\": 90, \"digest\": 4, \"corrode\": 400, \"burns\": 200 }");
                return null;
            }
            o.Keys("splits", "pieces", "engulf", "digest", "corrode", "burns", "feed");
            return (o.Str("splits", false), new OozeDef
            {
                Pieces = o.Int("pieces", 1, 4, 2),
                Engulf = o.Int("engulf", 0, 10000, 0),
                Digest = o.Int("digest", 1, 100, 4),
                Corrode = o.Int("corrode", 0, 2000, 100),
                Burns = o.Int("burns", 0, 1000, 100),
                Feed = o.Int("feed", 0, 10000, 0),
            });
        }

        /// <summary>A dragon's ways, from <c>"dragon": { "hoard": 1500, "steal": 25, "reach": 7, "wake": 8, "warn": 60, "scorch": 30 }</c>.</summary>
        private DragonDef? Dragon(Obj owner)
        {
            if (!owner.E.TryGetProperty("dragon", out var e)) return null;
            var o = new Obj(_errors, owner.File, "dragon", $"{owner.Where}, dragon", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"hoard\": 1500, \"steal\": 25, \"reach\": 7, \"wake\": 8, \"warn\": 60, \"scorch\": 30 }");
                return null;
            }
            o.Keys("hoard", "steal", "reach", "wake", "warn", "scorch");
            if (!owner.E.TryGetProperty("flies", out _) || !owner.E.TryGetProperty("lair", out var le) || le.ValueKind != JsonValueKind.Object
                || !le.TryGetProperty("rampage", out _))
                o.Error("a dragon \"flies\" and keeps a \"lair\" that \"rampage\"s: it sleeps on its hoard between rampages");
            return new DragonDef
            {
                Hoard = o.Int("hoard", 0, 100000, 1500),
                Steal = o.Int("steal", 0, 1000, 25),
                Reach = o.Int("reach", 2, 32, 7),
                WakeTicks = o.Int("wake", 1, 600, 8) * Tps,
                WarnTicks = o.Int("warn", 0, 600, 60) * Tps,
                Scorch = o.Int("scorch", 0, 100, 30),
            };
        }

        /// <summary>A powder keg, from <c>"keg": { "damage": 120, "radius": 3, "crater": 2 }</c> on a unit.</summary>
        private KegDef? Keg(Obj owner)
        {
            if (!owner.E.TryGetProperty("keg", out var e)) return null;
            var o = new Obj(_errors, owner.File, "keg", $"{owner.Where}, keg", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"damage\": 120, \"radius\": 3, \"crater\": 2 }");
                return null;
            }
            o.Keys("damage", "radius", "crater");
            return new KegDef
            {
                Damage = o.Int("damage", 1, 10000, 120),
                Radius = o.Decimal("radius", Fix64.One, Fix64.FromInt(8), Fix64.FromInt(3), required: false),
                Crater = o.Int("crater", 0, 4, 2),
            };
        }

        /// <summary>A poisoning bite, from <c>"poison": { "damage": 2, "time": 6 }</c> on a unit.</summary>
        private PoisonDef? Poison(Obj owner)
        {
            if (!owner.E.TryGetProperty("poison", out var e)) return null;
            var o = new Obj(_errors, owner.File, "poison", $"{owner.Where}, poison", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"damage\": 2, \"time\": 6 }");
                return null;
            }
            o.Keys("damage", "time");
            return new PoisonDef
            {
                PerSecond = o.Int("damage", 1, 100, 2),
                Ticks = o.Int("time", 1, 60, 6) * Tps,
            };
        }

        private LairDef? Lair(Obj unit)
        {
            if (!unit.E.TryGetProperty("lair", out var e)) return null;
            var o = new Obj(_errors, unit.File, "lair", $"{unit.Where}, lair", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"pack\": 4, \"guard\": 12, \"leash\": 20, \"reward\": { \"food\": 150 } }");
                return null;
            }
            o.Keys("pack", "guard", "leash", "reward", "duskTree", "biome", "count", "atStarts", "prizes", "cavern", "roam", "grow", "growTo", "lurk", "ambush", "pass", "spread", "spreadTo", "cave", "totem", "lore", "raid", "hunt", "rampage", "sea", "barrow", "waylay", "necro", "perch", "warlord", "burrow", "vault", "haunt", "guise", "rivals", "kraken", "coven");
            int guard = o.Int("guard", 1, 64, 12);
            int leash = o.Int("leash", 1, 128, guard + 8);
            if (leash < guard) o.Error($"\"leash\" is {leash}, but the pack guards {guard} blocks around the den, so it should be at least that");
            bool dusk = o.Bool("duskTree");
            Biome? biome = null;
            if (o.Str("biome", false) is { } name)
            {
                // Only a kraken's deep lies out in the ocean (see "kraken" below).
                if (Enum.TryParse<Biome>(name, ignoreCase: true, out var b) && (b is not (Biome.Ocean or Biome.River) || b == Biome.Ocean && e.TryGetProperty("kraken", out _))) biome = b;
                else o.Error($"\"biome\" is \"{name}\": it should be grassland, forest, hills, swamp, beach or wilds (ocean only for a \"kraken\")");
            }
            var cavern = CavernSpot.None;
            if (o.Str("cavern", false) is { } spot)
            {
                if (spot == "along") cavern = CavernSpot.Along;
                else if (spot == "deepest") cavern = CavernSpot.Deepest;
                else o.Error($"\"cavern\" is \"{spot}\": it should be along (spread along the cavern) or deepest (its far end)");
            }
            if (cavern != CavernSpot.None && biome != null) o.Error("a lair is in the cavern or in a \"biome\", not both");
            int count = o.Int("count", 0, 64, biome != null || cavern != CavernSpot.None ? 1 : 0);
            if (count > 0 && biome == null && cavern == CavernSpot.None) o.Error("\"count\" needs a \"biome\" or \"cavern\" to spread the lairs over");
            int roam = o.Int("roam", 0, 128, 0);
            if (roam > 0 && biome == null) o.Error("\"roam\" needs a \"biome\": only the lairs spread across the map roam");
            int grow = o.Int("grow", 0, 3600, 0);
            int pack = o.Int("pack", 1, 50, 4, required: true);
            int growTo = o.Int("growTo", 1, 50, grow > 0 ? pack * 2 : pack);
            if (e.TryGetProperty("growTo", out _) && grow == 0) o.Error("\"growTo\" needs a \"grow\" (seconds between births)");
            // A nest with a totem may only hatch its swarm back to strength (the hornets' hive): growTo may be the pack.
            bool refills = e.TryGetProperty("totem", out _) || o.Bool("haunt");
            if (grow > 0 && (refills ? growTo < pack : growTo <= pack))
                o.Error($"\"growTo\" is {growTo}, but the pack starts {pack} strong, so it should be {(refills ? "at least that" : "more")}");
            if (grow > 0 && dusk) o.Error("the dusk tree's warden does not \"grow\"");
            bool vault = o.Bool("vault");
            if (vault && (dusk || biome != null || cavern != CavernSpot.None || o.Bool("atStarts")))
                o.Error("a lair with \"vault\" guards the sealed vaults in the deep caves only: no \"duskTree\", \"biome\", \"cavern\" or \"atStarts\"");
            bool haunt = o.Bool("haunt");
            if (haunt && (dusk || vault || biome != null || cavern != CavernSpot.None || o.Bool("atStarts")))
                o.Error("a lair with \"haunt\" haunts the old ruins only: no \"duskTree\", \"vault\", \"biome\", \"cavern\" or \"atStarts\"");
            if (haunt && grow == 0) o.Error("a \"haunt\" rises again while a wardfire is dark: it needs a \"grow\" (seconds between risings)");
            bool atStarts = !dusk && !vault && !haunt && (e.TryGetProperty("atStarts", out _) ? o.Bool("atStarts") : biome == null && cavern == CavernSpot.None);
            if (dusk && (biome != null || cavern != CavernSpot.None || o.Bool("atStarts") || e.TryGetProperty("prizes", out _)))
                o.Error("a lair with \"duskTree\" guards the dusk tree only: no \"biome\", \"cavern\", \"atStarts\" or \"prizes\"");
            bool lurk = o.Bool("lurk");
            int ambush = o.Int("ambush", 0, 1000, 0);
            if (ambush > 0 && !lurk) o.Error("\"ambush\" needs \"lurk\": it is the first blow struck coming up out of the water");
            if (lurk && (dusk || cavern != CavernSpot.None)) o.Error("a lair that lurks (\"lurk\") waits in the shallow water by its den: not one with \"duskTree\" or \"cavern\"");
            if (lurk && roam > 0) o.Error("a lair that lurks (\"lurk\") waits in the water by its den, so it does not \"roam\"");
            bool inPass = o.Bool("pass");
            if (inPass && biome == null) o.Error("a lair in the mountain passes (\"pass\") needs a \"biome\" to spread over on a map with none");
            if (inPass && (roam > 0 || lurk)) o.Error("a lair in a mountain pass (\"pass\") guards it: it does not \"roam\" or \"lurk\"");
            bool cave = o.Bool("cave");
            bool perch = o.Bool("perch");
            if (perch && (biome == null || inPass || cave)) o.Error("a lair on high ground (\"perch\") needs a \"biome\" and no \"pass\" or \"cave\"");
            if (cave && biome == null) o.Error("a lair in the hill caves (\"cave\") needs a \"biome\" to spread over on a map with none");
            if (cave && (roam > 0 || lurk || inPass)) o.Error("a lair in a hill cave (\"cave\") nests in it: it does not \"roam\", \"lurk\" or keep a \"pass\"");
            var totemId = o.Str("totem", false);
            if (totemId != null && biome == null) o.Error("a lair's \"totem\" needs a \"biome\": only the lairs spread across the map raise one");
            int spread = o.Int("spread", 0, 3600, 0);
            int spreadTo = o.Int("spreadTo", 1, 64, count * 2);
            if (spread > 0 && biome == null) o.Error("\"spread\" needs a \"biome\": only the lairs spread across the map found new ones");
            if (spread > 0 && (lurk || inPass)) o.Error("a lair that lurks (\"lurk\") or holds a pass (\"pass\") does not \"spread\"");
            if (e.TryGetProperty("spreadTo", out _) && spread == 0) o.Error("\"spreadTo\" needs a \"spread\" (seconds between new lairs)");
            if (spread > 0 && spreadTo <= count) o.Error($"\"spreadTo\" is {spreadTo}, but {count} lairs are spread at the start, so it should be more");
            RaidDef? raid = null;
            if (e.TryGetProperty("raid", out var re))
            {
                var r = new Obj(_errors, unit.File, "raid", $"{unit.Where}, lair, raid", re);
                if (re.ValueKind != JsonValueKind.Object)
                    r.Error("should be an object: { \"first\": 900, \"every\": 300, \"party\": 3, \"range\": 160, \"carry\": 30 }");
                else
                {
                    r.Keys("first", "every", "party", "range", "carry", "give");
                    int party = r.Int("party", 1, 50, 3);
                    raid = new RaidDef
                    {
                        FirstTicks = r.Int("first", 0, 7200, 900) * Simulation.TicksPerSecond,
                        EveryTicks = r.Int("every", 10, 3600, 300) * Simulation.TicksPerSecond,
                        Party = party,
                        Range = r.Int("range", 8, 1024, 160),
                        Carry = r.Int("carry", 1, 1000, 30),
                        GiveUpTicks = r.Int("give", 10, 3600, 180) * Simulation.TicksPerSecond,
                    };
                    if (biome == null) o.Error("a lair that \"raid\"s needs a \"biome\": only the lairs spread across the map raid");
                    if (party >= Math.Max(pack, grow > 0 ? growTo : pack))
                        o.Error($"a raid's \"party\" is {party}, but the lair is at most {Math.Max(pack, growTo)} strong: it keeps one at home, so it should be less");
                }
            }
            BurrowDef? burrow = null;
            if (e.TryGetProperty("burrow", out var bue))
            {
                var r = new Obj(_errors, unit.File, "burrow", $"{unit.Where}, lair, burrow", bue);
                if (bue.ValueKind != JsonValueKind.Object)
                    r.Error("should be an object: { \"speed\": 3, \"dig\": 4, \"burst\": 30, \"radius\": 3, \"army\": 4, \"warn\": 40 }");
                else
                {
                    r.Keys("speed", "dig", "burst", "radius", "army", "warn", "knock", "daze");
                    burrow = new BurrowDef
                    {
                        Speed = r.Decimal("speed", Fix64.FromRaw(1), Fix64.FromInt(20), Fix64.FromInt(3), required: false),
                        DigTicks = r.Int("dig", 1, 60, 4) * Simulation.TicksPerSecond,
                        Burst = r.Int("burst", 0, 1000, 30),
                        Radius = r.Int("radius", 1, 8, 3),
                        Army = r.Int("army", 1, 50, 4),
                        Warn = r.Int("warn", 4, 256, 40),
                        KnockTicks = r.Int("knock", 0, 100, 20) * Simulation.TicksPerSecond / 10,
                        DazeTicks = r.Int("daze", 0, 60, 5) * Simulation.TicksPerSecond,
                    };
                    if (raid == null) o.Error("a lair that \"burrow\"s needs a \"raid\": its raiders are the ones that go under the ground");
                }
            }
            GuiseDef? guise = null;
            if (e.TryGetProperty("guise", out var gue))
            {
                var r = new Obj(_errors, unit.File, "guise", $"{unit.Where}, lair, guise", gue);
                if (gue.ValueKind != JsonValueKind.Object)
                    r.Error("should be an object: { \"spot\": 4, \"watch\": 5, \"acts\": 2, \"work\": 6, \"stall\": 60, \"spoil\": 25 }");
                else
                {
                    r.Keys("spot", "watch", "acts", "work", "stall", "spoil", "caught", "town");
                    guise = new GuiseDef
                    {
                        Spot = r.Int("spot", 1, 16, 4),
                        WatchTicks = r.Int("watch", 1, 120, 5) * Simulation.TicksPerSecond,
                        Acts = r.Int("acts", 1, 8, 2),
                        WorkTicks = r.Int("work", 1, 120, 6) * Simulation.TicksPerSecond,
                        StallTicks = r.Int("stall", 1, 1800, 60) * Simulation.TicksPerSecond,
                        Spoil = r.Int("spoil", 0, 100, 25),
                        CaughtTicks = r.Int("caught", 0, 600, 20) * Simulation.TicksPerSecond,
                        Town = r.Int("town", 8, 256, 30),
                    };
                    if (raid == null) o.Error("a lair that goes in \"guise\" needs a \"raid\": its raiders are the ones that go disguised");
                    if (burrow != null) o.Error("a lair's raiders either \"burrow\" or go in \"guise\", not both");
                }
            }
            int hunt = o.Int("hunt", 0, 256, 0);
            if (hunt > 0 && biome == null) o.Error("\"hunt\" needs a \"biome\": only the lairs spread across the map hunt by night");
            if (hunt > 0 && hunt <= leash) o.Error($"\"hunt\" is {hunt}, but the pack already chases {leash} blocks from the den (its \"leash\"), so it should be more");
            if (hunt > 0 && (lurk || roam > 0 || raid != null)) o.Error("a lair that hunts by night (\"hunt\") sleeps at its den by day: it does not \"lurk\", \"roam\" or \"raid\"");
            RampageDef? rampage = null;
            if (e.TryGetProperty("rampage", out var rpe))
            {
                var r = new Obj(_errors, unit.File, "rampage", $"{unit.Where}, lair, rampage", rpe);
                if (rpe.ValueKind != JsonValueKind.Object)
                    r.Error("should be an object: { \"first\": 1200, \"stay\": 60, \"rest\": 150, \"give\": 300, \"relic\": \"hydra_scale\" }");
                else
                {
                    r.Keys("first", "stay", "rest", "give", "relic");
                    var rd = new RampageDef
                    {
                        FirstTicks = r.Int("first", 0, 7200, 1200) * Simulation.TicksPerSecond,
                        StayTicks = r.Int("stay", 5, 3600, 60) * Simulation.TicksPerSecond,
                        RestTicks = r.Int("rest", 5, 3600, 150) * Simulation.TicksPerSecond,
                        GiveUpTicks = r.Int("give", 10, 3600, 300) * Simulation.TicksPerSecond,
                    };
                    rampage = rd;
                    if (r.Str("relic", false) is { } relicId)
                        _resolve.Add(() =>
                        {
                            if (!_db.TryGetRelic(relicId, out var rr)) r.Error($"\"relic\" is \"{relicId}\", which is not in relics.json");
                            else rd.Relic = rr;
                        });
                    if (biome == null) o.Error("a lair that \"rampage\"s needs a \"biome\": only the lairs spread across the map rampage");
                    if (lurk || roam > 0 || raid != null || hunt > 0 || totemId != null || grow > 0 || spread > 0 || inPass || cave)
                        o.Error("a roaming boss (\"rampage\") wanders from its den to the towns and back: it does not \"lurk\", \"roam\", \"raid\", \"hunt\", \"grow\", \"spread\" or keep a \"totem\", \"pass\" or \"cave\"");
                }
            }
            SeaRaidDef? sea = null;
            if (e.TryGetProperty("sea", out var se))
            {
                var r = new Obj(_errors, unit.File, "sea", $"{unit.Where}, lair, sea", se);
                if (se.ValueKind != JsonValueKind.Object)
                    r.Error("should be an object: { \"ship\": \"pirate_sloop\", \"first\": 720, \"every\": 300, \"party\": 4, \"range\": 200, \"carry\": 30 }");
                else
                {
                    r.Keys("ship", "first", "every", "party", "range", "carry", "give", "rebuild");
                    int party = r.Int("party", 1, 50, 4);
                    var sd = new SeaRaidDef
                    {
                        FirstTicks = r.Int("first", 0, 7200, 720) * Simulation.TicksPerSecond,
                        EveryTicks = r.Int("every", 10, 3600, 300) * Simulation.TicksPerSecond,
                        Party = party,
                        Range = r.Int("range", 8, 1024, 200),
                        Carry = r.Int("carry", 1, 1000, 30),
                        GiveUpTicks = r.Int("give", 10, 3600, 240) * Simulation.TicksPerSecond,
                        RebuildTicks = r.Int("rebuild", 10, 3600, 240) * Simulation.TicksPerSecond,
                    };
                    sea = sd;
                    if (r.Str("ship", true) is { } shipId)
                        _resolve.Add(() =>
                        {
                            if (!_db.TryGetUnit(shipId, out var ship)) r.Error($"\"ship\" is \"{shipId}\", which is not a unit");
                            else if (!ship.IsSchooner) r.Error($"\"ship\" is \"{shipId}\", which is not a boat with seats and a hold");
                            else if (ship.Seats < party) r.Error($"\"ship\" is \"{shipId}\", which seats {ship.Seats}, fewer than the {party} of a raiding \"party\"");
                            else sd.Ship = ship;
                        });
                    if (biome == null) o.Error("a lair that raids by \"sea\" needs a \"biome\": only the lairs spread across the map raid");
                    if (party >= Math.Max(pack, grow > 0 ? growTo : pack))
                        o.Error($"a sea raid's \"party\" is {party}, but the lair is at most {Math.Max(pack, growTo)} strong: it keeps one at home, so it should be less");
                    if (raid != null || rampage != null || roam > 0 || lurk || hunt > 0 || inPass || cave || spread > 0)
                        o.Error("a pirate cove (\"sea\") keeps to its shore and its ship: it does not \"raid\" by land, \"rampage\", \"roam\", \"lurk\", \"hunt\", \"spread\" or keep a \"pass\" or \"cave\"");
                }
            }
            BarrowDef? barrow = null;
            if (e.TryGetProperty("barrow", out var be))
            {
                var r = new Obj(_errors, unit.File, "barrow", $"{unit.Where}, lair, barrow", be);
                if (be.ValueKind != JsonValueKind.Object)
                    r.Error("should be an object: { \"first\": 600, \"range\": 160, \"rite\": 20 }");
                else
                {
                    r.Keys("first", "range", "rite");
                    barrow = new BarrowDef
                    {
                        FirstTicks = r.Int("first", 0, 7200, 600) * Simulation.TicksPerSecond,
                        Range = r.Int("range", 8, 1024, 160),
                        RiteTicks = r.Int("rite", 1, 600, 20) * Simulation.TicksPerSecond,
                    };
                    if (biome == null) o.Error("a \"barrow\" needs a \"biome\": only the lairs spread across the map are barrows");
                    if (grow == 0) o.Error("a \"barrow\" raises its dead again: it needs a \"grow\" (seconds between risings)");
                    if (raid != null || rampage != null || sea != null || roam > 0 || lurk || hunt > 0 || totemId != null || inPass || cave || spread > 0)
                        o.Error("a \"barrow\" keeps its own hours and is laid to rest by a rite: it does not \"raid\", \"rampage\", raid by \"sea\", \"roam\", \"lurk\", \"hunt\", \"spread\" or keep a \"totem\", \"pass\" or \"cave\"");
                }
            }
            WaylayDef? waylay = null;
            if (e.TryGetProperty("waylay", out var we))
            {
                var r = new Obj(_errors, unit.File, "waylay", $"{unit.Where}, lair, waylay", we);
                if (we.ValueKind != JsonValueKind.Object)
                    r.Error("should be an object: { \"first\": 600, \"every\": 180, \"party\": 4, \"range\": 160, \"wait\": 150, \"spring\": 10, \"escort\": 8, \"carry\": 40, \"strike\": 50 }");
                else
                {
                    r.Keys("first", "every", "party", "range", "wait", "spring", "escort", "carry", "strike");
                    int party = r.Int("party", 1, 50, 4);
                    waylay = new WaylayDef
                    {
                        FirstTicks = r.Int("first", 0, 7200, 600) * Simulation.TicksPerSecond,
                        EveryTicks = r.Int("every", 10, 3600, 180) * Simulation.TicksPerSecond,
                        Party = party,
                        Range = r.Int("range", 8, 1024, 160),
                        WaitTicks = r.Int("wait", 10, 3600, 150) * Simulation.TicksPerSecond,
                        Spring = r.Int("spring", 1, 64, 10),
                        Escort = r.Int("escort", 1, 64, 8),
                        Carry = r.Int("carry", 1, 1000, 40),
                        Strike = r.Int("strike", 0, 1000, 50),
                    };
                    if (biome == null) o.Error("a lair that \"waylay\"s needs a \"biome\": only the lairs spread across the map waylay the roads");
                    if (party >= Math.Max(pack, grow > 0 ? growTo : pack))
                        o.Error($"a waylaying \"party\" is {party}, but the lair is at most {Math.Max(pack, growTo)} strong: it keeps one at home, so it should be less");
                    if (raid != null || rampage != null || sea != null || barrow != null || roam > 0 || lurk || hunt > 0 || inPass || cave || spread > 0)
                        o.Error("a bandit hideout (\"waylay\") lies hidden and waylays the roads: it does not \"raid\", \"rampage\", raid by \"sea\", \"roam\", \"lurk\", \"hunt\", \"spread\" or keep a \"barrow\", \"pass\" or \"cave\"");
                }
            }
            NecroDef? necro = null;
            string? risenId = null;
            if (e.TryGetProperty("necro", out var ne))
            {
                var r = new Obj(_errors, unit.File, "necro", $"{unit.Where}, lair, necro", ne);
                if (ne.ValueKind != JsonValueKind.Object)
                    r.Error("should be an object: { \"first\": 480, \"every\": 120, \"range\": 160, \"blood\": 480, \"field\": 8, \"cast\": 6, \"party\": 6, \"most\": 12, \"guards\": 2, \"march\": 160, \"risen\": \"risen_dead\" }");
                else
                {
                    r.Keys("first", "every", "range", "blood", "field", "cast", "party", "most", "guards", "march", "risen");
                    int most = r.Int("most", 1, 100, 12);
                    int guards = r.Int("guards", 0, 50, 2);
                    necro = new NecroDef
                    {
                        FirstTicks = r.Int("first", 0, 7200, 480) * Simulation.TicksPerSecond,
                        EveryTicks = r.Int("every", 10, 3600, 120) * Simulation.TicksPerSecond,
                        Range = r.Int("range", 8, 1024, 160),
                        Blood = r.Int("blood", 1, 100000, 480),
                        Field = r.Int("field", 1, 32, 8),
                        CastTicks = r.Int("cast", 1, 600, 6) * Simulation.TicksPerSecond,
                        Party = r.Int("party", 1, 50, 6),
                        Most = most,
                        Guards = guards,
                        March = r.Int("march", 8, 1024, 160),
                    };
                    risenId = r.Str("risen", true);
                    if (guards > most) r.Error($"\"guards\" is {guards}, but at most {most} of the dead stand at once (\"most\")");
                    if (biome == null) o.Error("a necromancer's lair (\"necro\") needs a \"biome\": only the lairs spread across the map are necromancers'");
                    if (pack != 1 || grow > 0) o.Error("a necromancer's lair (\"necro\") is the necromancer alone: its \"pack\" is 1 and it does not \"grow\", so killing him ends it");
                    if (raid != null || rampage != null || sea != null || barrow != null || waylay != null || roam > 0 || lurk || hunt > 0 || totemId != null || inPass || cave || spread > 0)
                        o.Error("a necromancer's lair (\"necro\") raises the dead: it does not \"raid\", \"rampage\", raid by \"sea\", \"roam\", \"lurk\", \"hunt\", \"spread\", \"waylay\" or keep a \"barrow\", \"totem\", \"pass\" or \"cave\"");
                }
            }
            CovenDef? coven = null;
            if (e.TryGetProperty("coven", out var cve))
            {
                var r = new Obj(_errors, unit.File, "coven", $"{unit.Where}, lair, coven", cve);
                if (cve.ValueKind != JsonValueKind.Object)
                    r.Error("should be an object: { \"first\": 420, \"every\": 200, \"range\": 150, \"cast\": 20, \"break\": 120, \"hex\": 120, \"cut\": 25, \"pace\": 75, \"radius\": 14, \"army\": 6, \"rot\": 3, \"rotEvery\": 10 }");
                else
                {
                    r.Keys("first", "every", "range", "cast", "break", "hex", "cut", "pace", "radius", "army", "rot", "rotEvery");
                    coven = new CovenDef
                    {
                        FirstTicks = r.Int("first", 0, 7200, 420) * Simulation.TicksPerSecond,
                        EveryTicks = r.Int("every", 10, 3600, 200) * Simulation.TicksPerSecond,
                        Range = r.Int("range", 8, 1024, 150),
                        CastTicks = r.Int("cast", 1, 600, 20) * Simulation.TicksPerSecond,
                        Break = r.Int("break", 1, 100000, 120),
                        HexTicks = r.Int("hex", 1, 3600, 120) * Simulation.TicksPerSecond,
                        Cut = r.Int("cut", 0, 90, 25),
                        Pace = r.Int("pace", 10, 100, 75),
                        Radius = r.Int("radius", 1, 64, 14),
                        Army = r.Int("army", 1, 200, 6),
                        Rot = r.Int("rot", 0, 50, 3),
                        RotTicks = r.Int("rotEvery", 1, 600, 10) * Simulation.TicksPerSecond,
                    };
                    if (biome == null) o.Error("a witch coven (\"coven\") needs a \"biome\": only the lairs spread across the map are covens");
                    if (grow > 0) o.Error("a witch coven (\"coven\") does not \"grow\": killing its witches ends it");
                    if (raid != null || rampage != null || sea != null || barrow != null || waylay != null || necro != null || roam > 0 || lurk || hunt > 0 || totemId != null || inPass || cave || spread > 0)
                        o.Error("a witch coven (\"coven\") curses from its cauldron: it does not \"raid\", \"rampage\", raid by \"sea\", \"roam\", \"lurk\", \"hunt\", \"spread\", \"waylay\", raise the dead (\"necro\") or keep a \"barrow\", \"totem\", \"pass\" or \"cave\"");
                }
            }
            KrakenDef? kraken = null;
            if (e.TryGetProperty("kraken", out var kre))
            {
                var r = new Obj(_errors, unit.File, "kraken", $"{unit.Where}, lair, kraken", kre);
                if (kre.ValueKind != JsonValueKind.Object)
                    r.Error("should be an object: { \"first\": 900, \"range\": 220, \"rise\": 25, \"radius\": 4, \"grip\": 9, \"break\": 300 }");
                else
                {
                    r.Keys("first", "range", "rise", "radius", "grip", "crush", "break", "open", "thrash", "lash", "lashEvery", "lashReach", "hunger", "misses", "give", "rest", "heal", "flee", "relic");
                    var kd = new KrakenDef
                    {
                        FirstTicks = r.Int("first", 0, 7200, 900) * Simulation.TicksPerSecond,
                        Range = r.Int("range", 8, 2048, 220),
                        RiseTicks = r.Int("rise", 1, 200, 25) * Simulation.TicksPerSecond / 10,
                        Radius = r.Int("radius", 1, 16, 4),
                        GripTicks = r.Int("grip", 1, 120, 9) * Simulation.TicksPerSecond,
                        Crush = r.Int("crush", 0, 1000, 8),
                        Break = r.Int("break", 1, 100000, 300),
                        OpenPercent = r.Int("open", 0, 500, 50),
                        ThrashTicks = r.Int("thrash", 0, 60, 4) * Simulation.TicksPerSecond,
                        Lash = r.Int("lash", 0, 1000, 25),
                        LashTicks = r.Int("lashEvery", 1, 60, 3) * Simulation.TicksPerSecond,
                        LashReach = r.Int("lashReach", 1, 32, 7),
                        Hunger = r.Int("hunger", 1, 50, 2),
                        Misses = r.Int("misses", 1, 100, 3),
                        GiveUpTicks = r.Int("give", 10, 3600, 240) * Simulation.TicksPerSecond,
                        RestTicks = r.Int("rest", 5, 3600, 180) * Simulation.TicksPerSecond,
                        Heal = r.Int("heal", 0, 1000, 8),
                        FleePercent = r.Int("flee", 0, 99, 25),
                    };
                    kraken = kd;
                    if (r.Str("relic", false) is { } relicId)
                        _resolve.Add(() =>
                        {
                            if (!_db.TryGetRelic(relicId, out var rr)) r.Error($"\"relic\" is \"{relicId}\", which is not in relics.json");
                            else kd.Relic = rr;
                        });
                    if (biome != Biome.Ocean) o.Error("a kraken's deep (\"kraken\") lies out at sea: its \"biome\" is \"ocean\"");
                    if (pack != 1 || grow > 0) o.Error("a kraken's deep (\"kraken\") is the kraken alone: its \"pack\" is 1 and it does not \"grow\"");
                    if (!unit.E.TryGetProperty("sails", out _) || !unit.E.TryGetProperty("deep", out _))
                        o.Error("a kraken \"sails\" and is \"deep\": it swims the open sea, never the rivers");
                    if (raid != null || rampage != null || sea != null || barrow != null || waylay != null || necro != null || roam > 0 || lurk || hunt > 0 || totemId != null || inPass || cave || spread > 0)
                        o.Error("a kraken's deep (\"kraken\") hunts boats at sea: it does not \"raid\", \"rampage\", raid by \"sea\", \"roam\", \"lurk\", \"hunt\", \"spread\", \"waylay\", raise the dead (\"necro\") or keep a \"barrow\", \"totem\", \"pass\" or \"cave\"");
                }
            }
            WarlordDef? warlord = null;
            (string Axe, string Shield, string Pike, string Bow)? bandIds = null;
            string? warRelic = null;
            if (e.TryGetProperty("warlord", out var wle))
            {
                var r = new Obj(_errors, unit.File, "warlord", $"{unit.Where}, lair, warlord", wle);
                if (wle.ValueKind != JsonValueKind.Object)
                    r.Error("should be an object: { \"first\": 600, \"band\": 6, \"recruits\": { \"axe\": \"marauder\", ... }, \"chiefs\": [ ... ] }");
                else
                {
                    r.Keys("first", "rest", "muster", "band", "grow", "most", "flee", "escapes", "give", "prepared", "hardened", "bounty", "recruits", "relic", "chiefs");
                    int band = r.Int("band", 0, 50, 6);
                    int most = r.Int("most", 1, 60, 15);
                    if (band > most) r.Error($"\"band\" is {band}, but the warband is at most {most} strong (\"most\")");
                    var chiefs = new List<WarlordChief>();
                    if (!wle.TryGetProperty("chiefs", out var ce) || ce.ValueKind != JsonValueKind.Array || ce.GetArrayLength() == 0)
                        r.Error("needs \"chiefs\": a list of the warlords a map can have, each { \"name\", \"title\", \"prey\", \"taunts\" }");
                    else
                        foreach (var c in ce.EnumerateArray())
                        {
                            var co = new Obj(_errors, unit.File, "chief", $"{unit.Where}, lair, warlord, chiefs", c);
                            if (c.ValueKind != JsonValueKind.Object)
                            {
                                co.Error("should be an object: { \"name\": \"...\", \"title\": \"...\", \"prey\": \"army\", \"taunts\": { ... } }");
                                continue;
                            }
                            co.Keys("name", "title", "temper", "prey", "taunts");
                            var taunts = new IReadOnlyList<string>[Enum.GetValues<WarlordMoment>().Length];
                            for (int m = 0; m < taunts.Length; m++) taunts[m] = Array.Empty<string>();
                            if (!c.TryGetProperty("taunts", out var te) || te.ValueKind != JsonValueKind.Object)
                                co.Error("needs \"taunts\": { \"hunt\": [ ... ], \"flee\": [ ... ], \"escaped\", \"return\", \"cornered\", \"fallen\" }");
                            else
                                foreach (var moment in Enum.GetValues<WarlordMoment>())
                                {
                                    string key = moment.ToString().ToLowerInvariant();
                                    var lines = new List<string>();
                                    if (te.TryGetProperty(key, out var le) && le.ValueKind == JsonValueKind.Array)
                                        foreach (var line in le.EnumerateArray())
                                            if (line.ValueKind == JsonValueKind.String && line.GetString() is { Length: > 0 } text) lines.Add(text);
                                    if (lines.Count == 0) co.Error($"\"taunts\" needs \"{key}\": a list of one or more lines he says");
                                    taunts[(int)moment] = lines;
                                }
                            chiefs.Add(new WarlordChief
                            {
                                Name = co.Str("name", true) ?? "Warlord",
                                Title = co.Str("title", false) ?? "",
                                Temper = co.Str("temper", false) ?? "",
                                Prey = co.Enum("prey", WarlordPrey.Army, true),
                                Taunts = taunts,
                            });
                        }
                    warlord = new WarlordDef
                    {
                        FirstTicks = r.Int("first", 0, 7200, 600) * Simulation.TicksPerSecond,
                        RestTicks = r.Int("rest", 5, 3600, 180) * Simulation.TicksPerSecond,
                        MusterTicks = r.Int("muster", 1, 3600, 30) * Simulation.TicksPerSecond,
                        Band = band,
                        Grow = r.Int("grow", 0, 50, 3),
                        Most = most,
                        Flee = r.Int("flee", 1, 99, 30),
                        Escapes = r.Int("escapes", 0, 20, 3),
                        GiveUpTicks = r.Int("give", 10, 3600, 300) * Simulation.TicksPerSecond,
                        Prepared = r.Int("prepared", 0, 90, 35),
                        Hardened = r.Int("hardened", 0, 30, 10),
                        Bounty = r.Int("bounty", 0, 1000, 50),
                        Chiefs = chiefs,
                    };
                    warRelic = r.Str("relic", false);
                    if (!wle.TryGetProperty("recruits", out var rce) || rce.ValueKind != JsonValueKind.Object)
                        r.Error("needs \"recruits\": { \"axe\": unit, \"shield\": unit, \"pike\": unit, \"bow\": unit }");
                    else
                    {
                        var ro = new Obj(_errors, unit.File, "recruits", $"{unit.Where}, lair, warlord, recruits", rce);
                        ro.Keys("axe", "shield", "pike", "bow");
                        if (ro.Str("axe", true) is { } ax && ro.Str("shield", true) is { } sh && ro.Str("pike", true) is { } pk && ro.Str("bow", true) is { } bw)
                            bandIds = (ax, sh, pk, bw);
                    }
                    if (biome == null) o.Error("a warlord's camp (\"warlord\") needs a \"biome\": only the lairs spread across the map are warlords'");
                    if (pack != 1 || grow > 0) o.Error("a warlord's camp (\"warlord\") is the warlord alone: its \"pack\" is 1 and it does not \"grow\" (his warband musters instead), so killing him ends it");
                    if (raid != null || rampage != null || sea != null || barrow != null || waylay != null || necro != null || roam > 0 || lurk || hunt > 0 || inPass || cave || spread > 0)
                        o.Error("a warlord's camp (\"warlord\") hunts its rival: it does not \"raid\", \"rampage\", raid by \"sea\", \"roam\", \"lurk\", \"hunt\", \"spread\", \"waylay\", raise the dead (\"necro\") or keep a \"barrow\", \"pass\" or \"cave\"");
                }
            }
            var def = new LairDef
            {
                Pack = pack,
                Guard = guard,
                Leash = Math.Max(leash, guard),
                Reward = o.Cost("reward"),
                Lore = o.Str("lore", false) ?? "",
                DuskTree = dusk,
                Vault = vault && !dusk && biome == null && cavern == CavernSpot.None,
                Haunt = haunt && !dusk && !vault && biome == null && cavern == CavernSpot.None,
                Biome = biome,
                Count = biome != null || cavern != CavernSpot.None ? count : 0,
                AtStarts = atStarts,
                Cavern = cavern,
                Roam = biome != null ? roam : 0,
                GrowTicks = dusk ? 0 : grow * Simulation.TicksPerSecond,
                GrowTo = grow > 0 && !dusk ? growTo : pack,
                Lurk = lurk,
                Ambush = lurk ? ambush : 0,
                Pass = inPass && biome != null,
                Cave = cave && biome != null,
                Perch = perch && biome != null,
                SpreadTicks = biome != null && !lurk && !inPass ? spread * Simulation.TicksPerSecond : 0,
                SpreadTo = spreadTo,
                Raid = biome != null ? raid : null,
                Burrow = biome != null && raid != null ? burrow : null,
                Guise = biome != null && raid != null && burrow == null ? guise : null,
                Hunt = biome != null ? hunt : 0,
                Rampage = biome != null ? rampage : null,
                Sea = biome != null ? sea : null,
                Barrow = biome != null ? barrow : null,
                Waylay = biome != null ? waylay : null,
                Necro = biome != null ? necro : null,
                Coven = biome != null ? coven : null,
                Warlord = biome != null ? warlord : null,
                Kraken = biome != null ? kraken : null,
            };
            if (def.Warlord is { } warDef)
                _resolve.Add(() =>
                {
                    if (bandIds is { } ids)
                    {
                        UnitDef? Recruit(string id)
                        {
                            if (!_db.TryGetUnit(id, out var ru)) o.Error($"a warlord's recruit is \"{id}\", which is not a unit");
                            else if (ru.Role != UnitRole.Monster || ru.Lair != null) o.Error($"a warlord's recruit is \"{id}\": his warband are monsters with no \"lair\"");
                            else return ru;
                            return null;
                        }
                        warDef.Axe = Recruit(ids.Axe)!;
                        warDef.Shield = Recruit(ids.Shield)!;
                        warDef.Pike = Recruit(ids.Pike)!;
                        warDef.Bow = Recruit(ids.Bow)!;
                    }
                    if (warRelic != null)
                    {
                        if (!_db.TryGetRelic(warRelic, out var rr)) o.Error($"a warlord's \"relic\" is \"{warRelic}\", which is not in relics.json");
                        else warDef.Relic = rr;
                    }
                });
            if (def.Necro is { } necroDef && risenId != null)
                _resolve.Add(() =>
                {
                    if (!_db.TryGetUnit(risenId, out var risen)) o.Error($"a necromancer's \"risen\" is \"{risenId}\", which is not a unit");
                    else if (risen.Role != UnitRole.Monster || risen.Lair != null || risen.Bleeds)
                        o.Error($"a necromancer's \"risen\" is \"{risenId}\": the dead he raises are monsters with no \"lair\" that do not bleed");
                    else necroDef.Risen = risen;
                });
            if (totemId != null && biome != null)
                _resolve.Add(() =>
                {
                    if (!_db.TryGetBuilding(totemId, out var t)) o.Error($"\"totem\" is \"{totemId}\", which is not a building");
                    else if (t.Kind != BuildingKind.Totem) o.Error($"\"totem\" is \"{totemId}\", which is not of kind totem");
                    else def.Totem = t;
                });
            if (o.Ids("rivals") is { Count: > 0 } rivalIds)
                _resolve.Add(() =>
                {
                    var rivals = new List<UnitDef>();
                    foreach (var rid in rivalIds)
                    {
                        if (!_db.TryGetUnit(rid, out var ru)) o.Error($"\"rivals\" names \"{rid}\", which is not a unit");
                        else if (ru.Lair == null || ru.Role != UnitRole.Monster) o.Error($"\"rivals\" names \"{rid}\", which is not a monster with a \"lair\"");
                        else if (ru.Lair == def) o.Error("\"rivals\" names the monster itself");
                        else if (!rivals.Contains(ru)) rivals.Add(ru);
                    }
                    def.Rivals = rivals;
                });
            if (!dusk) Prizes(o, def);
            return def;
        }

        /// <summary>Who rides a beaten monster and what they become (unit ids, resolved later), or null if nobody does.</summary>
        private (string Rider, string Becomes)? Ride(Obj unit)
        {
            if (!unit.E.TryGetProperty("ride", out var e)) return null;
            var o = new Obj(_errors, unit.File, "ride", $"{unit.Where}, ride", e);
            if (e.ValueKind != JsonValueKind.Object)
            {
                o.Error("should be an object: { \"rider\": \"spearman\", \"becomes\": \"wolf_rider\" }");
                return null;
            }
            o.Keys("rider", "becomes");
            var rider = o.Str("rider", true);
            var becomes = o.Str("becomes", true);
            return rider != null && becomes != null ? (rider, becomes) : null;
        }

        private void ReadTech(Obj o)
        {
            var id = o.Id();
            o.Keys("id", "name", "description", "icon", "faction", "cost", "honour", "researchTime", "requires", "effects", "discovery");
            if (id == null) return;
            if (_db.TryGetTech(id, out _))
            {
                o.Error("another tech already has this id");
                return;
            }
            var def = new TechDef
            {
                Id = id,
                Name = o.Str("name", true) ?? id,
                Description = o.Str("description", false) ?? "",
                Icon = o.Str("icon", false) ?? id,
                Cost = o.Cost("cost"),
                Honour = o.Int("honour", 0, 100000, 0),
                ResearchTicks = o.Int("researchTime", 1, MaxSeconds, 20, required: true) * Tps,
                Discovery = o.Enum("discovery", Discovery.None, required: false),
            };
            _db.Add(def);
            var faction = o.Str("faction", false);
            var requires = o.Ids("requires");
            _resolve.Add(() =>
            {
                def.Faction = Faction(o, faction);
                def.Requires = Techs(o, "requires", requires);
                def.Effects = Effects(o);
                if (def.Honour > 0 && def.Faction?.Honour == null) o.Error("\"honour\": only a faction that keeps clan honour (\"honour\" in factions.json) can pay it");
            });
        }

        private void ReadBuilding(Obj o)
        {
            var id = o.Id();
            o.Keys("id", "name", "kind", "size", "wallHeight", "wall", "footing", "roof", "chimney", "mound", "cost", "buildTime",
                "housing", "storage", "raidable", "workerSlots", "sight", "light", "requires", "faction", "icon", "fromDen", "yield", "yieldTime", "grow",
                "sturdy", "thick", "walkway", "upgrade", "facing", "aim", "speed", "works", "workTime", "shore", "plants", "hunts", "mends", "mana", "channelTime", "draw", "takes", "makes", "makeTime", "keep", "hearing", "murderHoles", "pen", "lens", "nature", "regrow", "thorns", "rod", "warmth", "douse", "smudge", "market", "parts");
            if (id == null) return;
            if (_db.TryGetBuilding(id, out _))
            {
                o.Error("another building already has this id");
                return;
            }
            var kind = o.Enum("kind", BuildingKind.House, required: true);
            var (sizeX, sizeZ) = o.Size("size");
            MurderHoles? holes = null;
            if (Part(o, "murderHoles", "{ \"damage\": 25, \"every\": 3, \"reach\": 3, \"held\": 4 }") is { } mh)
            {
                mh.Keys("damage", "every", "reach", "held");
                if (kind != BuildingKind.Gate) o.Error("only a gate has \"murderHoles\"");
                holes = new MurderHoles
                {
                    Damage = mh.Int("damage", 1, 1000, 25, required: true),
                    EverySeconds = mh.Int("every", 1, 60, 3),
                    Reach = mh.Int("reach", 0, 8, 3),
                    Held = mh.Int("held", 0, 16, 4),
                };
            }
            PenDef? pen = null;
            if (Part(o, "pen", "{ \"keeps\": 8, \"speed\": 14, \"trample\": 30, \"down\": 2, \"smash\": 60, \"run\": 60, \"tired\": 20, \"slow\": 50 }") is { } pn)
            {
                pn.Keys("keeps", "speed", "trample", "down", "smash", "run", "tired", "slow");
                pen = new PenDef
                {
                    Keeps = pn.Int("keeps", 1, 32, 8),
                    Speed = pn.Int("speed", 1, 40, 14),
                    Trample = pn.Int("trample", 0, 1000, 30),
                    DownTicks = pn.Int("down", 0, 30, 2) * Tps,
                    Smash = pn.Int("smash", 0, 1000, 60),
                    Run = pn.Int("run", 1, 256, 60),
                    TiredTicks = pn.Int("tired", 0, MaxSeconds, 20) * Tps,
                    Slow = pn.Int("slow", 1, 100, 50),
                };
            }
            MarketDef? market = null;
            const string marketExample = "{ \"lot\": 50, \"prices\": { \"food\": 10 }, \"sell\": 70, \"step\": 10, \"most\": 200, \"least\": 50, \"settle\": 15 }";
            if (Part(o, "market", marketExample) is { } mk)
            {
                mk.Keys("lot", "prices", "sell", "step", "most", "least", "settle");
                var prices = new int[Goods.Count];
                foreach (var g in mk.Cost("prices"))
                {
                    if (g.Good == Good.Gold) mk.Error("\"prices\" are in gold: gold itself has no price");
                    else prices[(int)g.Good] = g.Amount;
                }
                if (Array.TrueForAll(prices, n => n == 0)) mk.Error("needs \"prices\": the gold a lot of each good it trades costs, such as { \"food\": 10 }");
                market = new MarketDef
                {
                    Lot = mk.Int("lot", 1, 1000, 50, required: true),
                    Prices = prices,
                    SellPercent = mk.Int("sell", 1, 99, 70),
                    Step = mk.Int("step", 0, 100, 10),
                    Most = mk.Int("most", 100, 1000, 200),
                    Least = mk.Int("least", 1, 100, 50),
                    SettleTicks = mk.Int("settle", 1, MaxSeconds, 15) * Tps,
                };
            }
            if ((kind == BuildingKind.Market) != (market != null))
                o.Error(kind == BuildingKind.Market ? "a market needs \"market\" (the goods it trades, their prices and how they move)" : "only a market has \"market\"");
            LensDef? lens = null;
            if (Part(o, "lens", "{ \"every\": 180, \"radius\": 30, \"time\": 20, \"mana\": 25 }") is { } ln)
            {
                ln.Keys("every", "radius", "time", "mana");
                lens = new LensDef
                {
                    EveryTicks = ln.Int("every", 1, MaxSeconds, 180, required: true) * Tps,
                    Radius = ln.Int("radius", 1, 128, 30, required: true),
                    Ticks = ln.Int("time", 1, MaxSeconds, 20, required: true) * Tps,
                    Mana = ln.Int("mana", 0, 1000, 0, required: true),
                };
            }
            NatureDef? nature = null;
            if (Part(o, "nature", "{ \"reach\": 8, \"trees\": 12 }") is { } nt)
            {
                nt.Keys("reach", "trees");
                if (kind != BuildingKind.Shrine) o.Error("only a shrine has \"nature\"");
                nature = new NatureDef
                {
                    Reach = nt.Int("reach", 1, 32, 8, required: true),
                    Trees = nt.Int("trees", 1, 256, 12, required: true),
                };
            }
            if ((kind == BuildingKind.Lens) != (lens != null))
                o.Error(kind == BuildingKind.Lens ? "a lens needs \"lens\" (how often it gazes, how far round, for how long and for how much mana)" : "only a lens has \"lens\"");
            if ((kind == BuildingKind.Pen) != (pen != null))
                o.Error(kind == BuildingKind.Pen ? "a pen needs \"pen\" (how many beasts it keeps, and its stampede's numbers)" : "only a pen has \"pen\"");
            int slots = o.Int("workerSlots", 0, 20, 0);
            if (kind is BuildingKind.Farm or BuildingKind.Smelter or BuildingKind.Quarry or BuildingKind.Shrine or BuildingKind.Workshop or BuildingKind.Orchard && slots == 0 && nature == null)
                o.Error($"a {SnakeName(kind)} needs \"workerSlots\" of 1 or more, or nobody can work it");
            int wallHeight = o.Int("wallHeight", 1, BuildingDef.MaxWallHeight, 3);
            if (kind is BuildingKind.Wall or BuildingKind.Tower && wallHeight <= Walk.MaxClimb)
                o.Error($"a {SnakeName(kind)} needs \"wallHeight\" of {Walk.MaxClimb + 1} or more, or units step over it");
            if (kind == BuildingKind.Gate && wallHeight <= Walk.Clearance)
                o.Error($"a gate needs \"wallHeight\" of {Walk.Clearance + 1} or more: its leaves are {Walk.Clearance} high, with wall over them");
            if (kind == BuildingKind.Bridge && (sizeX != 1 || sizeZ != 1 || wallHeight != 1))
                o.Error("a bridge is laid a column at a time, one deck block each: \"size\" [1, 1] and \"wallHeight\" 1");
            var def = new BuildingDef
            {
                Id = id,
                Name = o.Str("name", true) ?? id,
                Icon = o.Str("icon", false) ?? id,
                Kind = kind,
                SizeX = sizeX,
                SizeZ = sizeZ,
                WallHeight = wallHeight,
                Wall = o.Material("wall", BlockType.Planks),
                Footing = o.Material("footing", BlockType.Air),
                Roof = o.Material("roof", BlockType.Thatch),
                Chimney = o.Bool("chimney"),
                Mound = o.Bool("mound"),
                Parts = Parts(o, kind, sizeX, sizeZ, wallHeight),
                RegrowTicks = o.Int("regrow", 1, MaxSeconds, 0) * Tps,
                Thorns = o.Int("thorns", 1, 1000, 0),
                Cost = o.Cost("cost"),
                BuildTicks = o.Int("buildTime", 1, MaxSeconds, 20, required: true) * Tps,
                Housing = o.Int("housing", 0, 1000, 0),
                Storage = o.Bool("storage"),
                Raidable = o.Bool("raidable"),
                WorkerSlots = slots,
                Sight = o.Int("sight", 0, 64, 6),
                Light = o.Int("light", 0, 32, 0),
                Rod = o.Int("rod", 1, 64, 0),
                Warmth = o.Int("warmth", 1, 32, 0),
                Douse = o.Int("douse", 1, 32, 0),
                Smudge = o.Int("smudge", 1, 32, 0),
                FromDen = o.Bool("fromDen"),
                Yield = o.Cost("yield"),
                YieldTicks = o.Int("yieldTime", 1, MaxSeconds, 0) * Tps,
                GrowTicks = o.Int("grow", 1, MaxSeconds, 0) * Tps,
                Sturdy = o.Int("sturdy", 1, 1000, 1),
                Thick = o.Bool("thick"),
                Walkway = o.Bool("walkway"),
                Aim = o.Int("aim", 0, 100, 0),
                Speed = o.Int("speed", 100, 1000, 100),
                Works = o.Cost("works"),
                WorkTicks = o.Int("workTime", 1, MaxSeconds, 0) * Tps,
                Shore = o.Bool("shore"),
                Plants = o.Int("plants", 0, 32, 0),
                Hunts = o.Int("hunts", 0, 64, 0),
                Mends = o.Int("mends", 0, 100, 0),
                Mana = o.Int("mana", 0, 1000, 0),
                ChannelTicks = o.Int("channelTime", 1, MaxSeconds, 0) * Tps,
                Draw = o.Int("draw", 0, 1000, 0),
                MakeTicks = o.Int("makeTime", 1, MaxSeconds, 0) * Tps,
                Takes = o.Enum("takes", Good.Wood, required: kind == BuildingKind.Workshop),
                Makes = o.Enum("makes", Good.Planks, required: kind == BuildingKind.Workshop),
                Keep = o.Int("keep", 1, 10000, kind == BuildingKind.Workshop ? 50 : 0),
                Hearing = o.Int("hearing", 1, 64, 0),
                MurderHoles = holes,
                Market = market,
                Pen = pen,
                Lens = lens,
                Nature = nature,
            };
            if (nature != null && slots > 0) o.Error("a shrine that channels from \"nature\" needs no keeper: no \"workerSlots\"");
            if (def.Rod > 0 && kind != BuildingKind.Light) o.Error("only a post (kind \"light\") is a lightning \"rod\"");
            if (def.Warmth > 0 && kind != BuildingKind.Light) o.Error("only a fire (kind \"light\") gives \"warmth\"");
            if (def.Douse > 0 && kind != BuildingKind.Light) o.Error("only a well (kind \"light\") can \"douse\" fires");
            if (def.Smudge > 0 && kind != BuildingKind.Light) o.Error("only a fire (kind \"light\") can \"smudge\" off locusts");
            if (kind == BuildingKind.ListeningPost && def.Hearing == 0)
                o.Error("a listening post needs \"hearing\" (how many columns round it it hears units underground)");
            if (kind != BuildingKind.ListeningPost && def.Hearing > 0)
                o.Error("only a listening post has \"hearing\"");
            if (kind == BuildingKind.Workshop && def.MakeTicks == 0)
                o.Error("a workshop needs \"makeTime\" (the seconds it takes to work one good into one)");
            if (kind == BuildingKind.Workshop && def.Takes == def.Makes)
                o.Error($"a workshop takes and makes the same good ({SnakeName(def.Takes)})");
            if (kind != BuildingKind.Workshop && (def.MakeTicks > 0 || o.Has("takes") || o.Has("makes") || o.Has("keep")))
                o.Error("only a workshop has \"takes\", \"makes\", \"makeTime\" and \"keep\"");
            if (kind == BuildingKind.Shrine && (def.Mana == 0 || def.ChannelTicks == 0))
                o.Error("a shrine needs \"mana\" (what one crystal gives) and \"channelTime\" (the seconds it takes)");
            if (kind != BuildingKind.Shrine && (def.Mana > 0 || def.ChannelTicks > 0))
                o.Error("only a shrine has \"mana\" and \"channelTime\"");
            if (def.Draw > 0 && (kind != BuildingKind.Shrine || nature != null))
                o.Error("only a crystal shrine \"draw\"s mana from the ground");
            if (def.Shore && kind is BuildingKind.Wall or BuildingKind.Gate or BuildingKind.Bridge or BuildingKind.Tower or BuildingKind.Totem)
                o.Error($"a {SnakeName(kind)} cannot need the water's edge (\"shore\")");
            if (def.Plants > 0 && kind != BuildingKind.Quarry) o.Error("only a quarry \"plants\" trees");
            if (def.Plants > 0 && def.Works.Length > 0) o.Error("a quarry that \"plants\" trees gives no \"works\"");
            if (def.Hunts > 0 && kind != BuildingKind.Quarry) o.Error("only a quarry \"hunts\"");
            if (def.Mends > 0 && kind != BuildingKind.Barracks) o.Error("only a building that trains units \"mends\" them");
            if (def.Hunts > 0 && (def.Works.Length > 0 || def.Plants > 0)) o.Error("a quarry that \"hunts\" gives no \"works\" and \"plants\" nothing: its hunters bring home the game they shoot");
            if (kind == BuildingKind.Quarry && def.WorkTicks == 0 || kind == BuildingKind.Quarry && def.Works.Length == 0 && def.Plants == 0 && def.Hunts == 0)
                o.Error("a quarry needs \"works\" (the goods a round of work gives), \"plants\" or \"hunts\", and \"workTime\" (the seconds a round takes)");
            if (kind != BuildingKind.Quarry && (def.Works.Length > 0 || def.WorkTicks > 0))
                o.Error("only a quarry has \"works\" and \"workTime\"");
            bool wall = kind is BuildingKind.Wall or BuildingKind.Gate, tower = kind == BuildingKind.Tower;
            if (def.Walkway && !wall && !tower) o.Error("only a wall, gate or tower has a \"walkway\"");
            if (def.Thick && !wall && !tower) o.Error("only a wall, gate or tower is \"thick\"");
            if (def.Aim > 0 && !tower) o.Error("only a tower has \"aim\"");
            if (def.Aim > 0 && !def.Walkway) o.Error("\"aim\" is for the units posted on it: it needs a \"walkway\"");
            if (def.Walkway && wallHeight <= CombatSystem.MeleeHeight + 1)
                o.Error($"a \"walkway\" needs \"wallHeight\" of {CombatSystem.MeleeHeight + 2} or more, or blows from the ground reach the units on it");
            if (kind == BuildingKind.Orchard && (def.GrowTicks == 0 || def.Yield.Length == 0))
                o.Error("an orchard needs \"grow\" (the seconds its trees take to grow) and \"yield\" with \"yieldTime\" (the basket they bear, and how often)");
            if (kind != BuildingKind.Orchard && def.GrowTicks > 0) o.Error("only an orchard has \"grow\"");
            if ((def.Yield.Length > 0) != (def.YieldTicks > 0))
                o.Error("\"yield\" and \"yieldTime\" go together: the goods it brings in, and the seconds between");
            if (def.FromDen && kind is BuildingKind.TownHall or BuildingKind.Wall or BuildingKind.Gate or BuildingKind.Totem or BuildingKind.Bridge or BuildingKind.Tower)
                o.Error($"a {SnakeName(kind)} cannot be built on a den (\"fromDen\")");
            _db.Add(def);
            var faction = o.Str("faction", false);
            var requires = o.Ids("requires");
            var upgrade = o.Str("upgrade", false);
            // What is laid a column at a time, a city-state's totem and what is built on a den have no upgrade.
            bool upgradable = kind is not (BuildingKind.Light or BuildingKind.Bridge or BuildingKind.Totem);
            if (upgrade != null && !upgradable) o.Error($"a {SnakeName(kind)} has no \"upgrade\"");
            var facing = o.Str("facing", false);
            if (facing != null && (!wall || sizeX != 1 || sizeZ != 1)) o.Error("only a wall or gate one column across has a \"facing\"");
            _resolve.Add(() =>
            {
                def.Faction = Faction(o, faction);
                def.Requires = Techs(o, "requires", requires);
                if (facing != null && wall)
                {
                    // A facing stands beside what it faces, level with it: the same kind and height, one column across.
                    if (!_db.TryGetBuilding(facing, out var face)) o.Error($"\"facing\": there is no building \"{facing}\"");
                    else if (face == def) o.Error("\"facing\": a building is not its own facing");
                    else if (face.Kind != def.Kind || face.SizeX != 1 || face.SizeZ != 1 || face.WallHeight != def.WallHeight)
                        o.Error($"\"facing\": \"{facing}\" must be of the same kind and height, one column across");
                    else if (face.FacingOf != null) o.Error($"\"facing\": \"{facing}\" is already the facing of \"{face.FacingOf.Id}\"");
                    else
                    {
                        def.Facing = face;
                        face.FacingOf = def;
                    }
                }
                if (upgrade == null || !upgradable) return;
                if (!_db.TryGetBuilding(upgrade, out var to))
                {
                    o.Error($"\"upgrade\": there is no building \"{upgrade}\"");
                    return;
                }
                // An upgrade takes the place of what stands there: the same kind, at least as tall, and each building
                // is the upgrade of one other at most, so every building has one way up. A wall, gate or tower keeps
                // its footprint; anything else may grow, but never shrink.
                if (to == def) o.Error("\"upgrade\": a building is not its own upgrade");
                else if (to.Kind != def.Kind || ((wall || tower) && (to.SizeX != def.SizeX || to.SizeZ != def.SizeZ)))
                    o.Error($"\"upgrade\": \"{upgrade}\" must be of the same kind and size");
                else if (to.SizeX < def.SizeX || to.SizeZ < def.SizeZ)
                    o.Error($"\"upgrade\": \"{upgrade}\" must be of the same kind and at least as big");
                else if (to.WallHeight < def.WallHeight) o.Error($"\"upgrade\": \"{upgrade}\" must be at least as tall");
                else if (to.UpgradeOf != null) o.Error($"\"upgrade\": \"{upgrade}\" is already the upgrade of \"{to.UpgradeOf.Id}\"");
                else if (to.FromDen || def.FromDen) o.Error("\"upgrade\": not for a building put up on a den");
                else
                {
                    def.Upgrade = to;
                    to.UpgradeOf = def;
                }
            });
        }

        /// <summary>
        /// A building's <c>parts</c>: towers and the like standing in columns of their own inside its footprint (see
        /// <see cref="BuildingPart"/>). Each is <c>{ "at": [x, z], "size": [x, z], "height": 14 }</c> with, if wanted,
        /// its own <c>wall</c> and <c>roof</c> materials (the building's if not given; <c>"roof": "none"</c> for a flat
        /// top) and <c>solid</c>. Only for a building with walls and a roof, inside its footprint, no two sharing a column.
        /// </summary>
        private IReadOnlyList<BuildingPart> Parts(Obj owner, BuildingKind kind, int sizeX, int sizeZ, int wallHeight)
        {
            if (!owner.E.TryGetProperty("parts", out var e)) return Array.Empty<BuildingPart>();
            const string example = "[ { \"at\": [0, 0], \"size\": [3, 3], \"height\": 12 } ]";
            if (e.ValueKind != JsonValueKind.Array)
            {
                owner.Error($"\"parts\" should be a list: {example}");
                return Array.Empty<BuildingPart>();
            }
            if (kind is BuildingKind.Farm or BuildingKind.Orchard or BuildingKind.Pen or BuildingKind.Totem or BuildingKind.Wall or BuildingKind.Gate
                or BuildingKind.Tower or BuildingKind.Light or BuildingKind.Bridge || owner.Bool("mound"))
            {
                owner.Error("\"parts\" are for a building with walls and a roof: not a field, a totem, a wall, gate or tower, a post, a bridge or a mound");
                return Array.Empty<BuildingPart>();
            }
            var wall = owner.Material("wall", BlockType.Planks);
            var roof = owner.Material("roof", BlockType.Thatch);
            var parts = new List<BuildingPart>();
            foreach (var pe in e.EnumerateArray())
            {
                var po = new Obj(_errors, owner.File, "part", $"{owner.Where}, part {parts.Count + 1}", pe);
                if (pe.ValueKind != JsonValueKind.Object)
                {
                    po.Error("should be an object: { \"at\": [0, 0], \"size\": [3, 3], \"height\": 12 }");
                    continue;
                }
                po.Keys("at", "size", "height", "wall", "roof", "solid");
                var (x, z) = po.Corner("at");
                var (sx, sz) = po.Size("size");
                int height = po.Int("height", 1, BuildingDef.MaxPartHeight, wallHeight, required: true);
                var part = new BuildingPart
                {
                    Index = parts.Count,
                    X = x,
                    Z = z,
                    SizeX = sx,
                    SizeZ = sz,
                    Height = height,
                    Wall = po.Material("wall", wall),
                    Roof = po.Str("roof", false) == "none" ? BlockType.Air : po.Material("roof", roof),
                    Solid = po.Bool("solid"),
                };
                if (part.MaxX >= sizeX || part.MaxZ >= sizeZ)
                {
                    po.Error($"reaches past the building's footprint of {sizeX} by {sizeZ}");
                    continue;
                }
                // The door, in the middle of the front, is the building's own: a part there would wall it up.
                if (part.Covers(sizeX / 2, sizeZ - 1)) po.Error("stands on the door, in the middle of the front");
                bool shared = false;
                foreach (var other in parts)
                    shared |= part.X <= other.MaxX && other.X <= part.MaxX && part.Z <= other.MaxZ && other.Z <= part.MaxZ;
                if (shared)
                {
                    po.Error("shares a column with another part");
                    continue;
                }
                parts.Add(part);
            }
            if (parts.Count > BuildingDef.MaxParts)
            {
                owner.Error($"\"parts\": at most {BuildingDef.MaxParts}");
                parts.RemoveRange(BuildingDef.MaxParts, parts.Count - BuildingDef.MaxParts);
            }
            return parts;
        }

        private void ReadUnit(Obj o)
        {
            var id = o.Id();
            o.Keys("id", "name", "description", "role", "speed", "hp", "model", "cost", "trainTime", "trainedAt", "requires",
                "faction", "damage", "attackTime", "range", "sight", "splash", "weakTo", "heal", "healTime", "healRange",
                "regen", "work", "evolvesFrom", "lair", "ride", "hiredFrom", "fromDen", "attack", "body", "armor", "shield",
                "bleeds", "tracksBlood", "blast", "earthWall", "iceBridge", "chasm", "growForest", "start", "hero", "rally", "steady", "inspire", "volley", "spur", "undermine", "quicken", "hasten", "mire", "greening", "awakening", "brood", "bounty", "nightRegen", "seared", "rooted", "fallsAsTree", "game", "minRange", "lobs", "machine", "carry", "runs", "ram", "gates", "cover", "seats", "catch", "fishTime", "crater", "ignites", "lightning", "sails", "deep", "batch", "burst", "drums", "pen", "darkSight", "hearing", "caveWise", "web", "hobble", "bewitch", "gore", "befriend", "poison", "fear", "flood", "amphibious", "coldBlooded", "camouflage", "shadowborn", "assassin", "mana", "honour", "keg", "siegeTower", "undead", "incorporeal", "flies", "stone", "gaze", "mimic", "boss", "dragon", "colossus", "ooze");
            if (id == null) return;
            if (_db.TryGetUnit(id, out _))
            {
                o.Error("another unit already has this id");
                return;
            }
            var range = o.Decimal("range", Fix64.Half, Fix64.FromInt(32), Fix64.FromRatio(5, 4), required: false);
            var attackTime = o.Decimal("attackTime", Fix64.FromRatio(1, Tps), Fix64.FromInt(60), Fix64.One, required: false);
            var healTime = o.Decimal("healTime", Fix64.FromRatio(1, Tps), Fix64.FromInt(60), Fix64.FromInt(2), required: false);
            var body = o.Enum("body", BodyPlan.Humanoid, required: false);
            var def = new UnitDef
            {
                Id = id,
                Name = o.Str("name", true) ?? id,
                Description = o.Str("description", false) ?? "",
                Role = o.Enum("role", UnitRole.Worker, required: true),
                Speed = o.Decimal("speed", Fix64.FromRatio(1, 10), Fix64.FromInt(20), Fix64.FromInt(4)),
                MaxHp = o.Int("hp", 1, 100000, 50, required: true),
                Model = o.Str("model", false) ?? id,
                Cost = o.Cost("cost"),
                Honour = o.Int("honour", 0, 100000, 0),
                Mana = o.Int("mana", 0, 100000, 0),
                TrainTicks = o.Int("trainTime", 1, MaxSeconds, 10) * Tps,
                Damage = o.Int("damage", 0, 100000, 0),
                AttackTicks = Math.Max(1, (attackTime * Tps).RoundToInt()),
                Range = range,
                Sight = o.Decimal("sight", Fix64.One, Fix64.FromInt(64), Fix64.Max(Fix64.FromInt(8), range), required: false),
                Splash = o.Decimal("splash", Fix64.Zero, Fix64.FromInt(8), Fix64.Zero, required: false),
                MinRange = o.Decimal("minRange", Fix64.Zero, Fix64.FromInt(16), Fix64.Zero, required: false),
                Lobs = o.Bool("lobs"),
                Machine = o.Bool("machine"),
                Ram = o.Bool("ram"),
                SiegeTower = o.Bool("siegeTower"),
                Gates = o.Int("gates", 10, 1000, 100),
                Cover = o.Int("cover", 0, 100, 0),
                Crater = o.Int("crater", 0, 4, 0),
                Ignites = o.Bool("ignites"),
                Lightning = o.Bool("lightning"),
                Carry = o.Int("carry", 1, 100, 0),
                Seats = o.Int("seats", 1, 50, 0),
                Sails = o.Bool("sails"),
                Deep = o.Bool("deep"),
                Catch = o.Int("catch", 1, 500, 0),
                FishTicks = o.Int("fishTime", 1, MaxSeconds, 20) * Tps,
                Runs = o.Bool("runs"),
                DarkSight = o.Bool("darkSight"),
                Hearing = o.Int("hearing", 0, 64, 0),
                CaveWise = o.Bool("caveWise"),
                WeakTo = o.RolePercents("weakTo", 1, 1000),
                Attack = o.Enum("attack", AttackKind.Slash, required: false),
                Body = body,
                Armour = Armour(o, body),
                Shield = o.Int("shield", 0, 90, 0),
                Bleeds = o.Has("bleeds") ? o.Bool("bleeds") : !o.Bool("machine"),
                TracksBlood = o.Bool("tracksBlood"),
                Undead = o.Bool("undead"),
                Incorporeal = o.Int("incorporeal", 0, 99, 0),
                Pennable = o.Bool("pen"),
                Blast = o.Bool("blast"),
                EarthWall = o.Bool("earthWall"),
                IceBridge = o.Bool("iceBridge"),
                Chasm = o.Bool("chasm"),
                Flood = o.Bool("flood"),
                Amphibious = o.Bool("amphibious"),
                ColdBlooded = o.Bool("coldBlooded"),
                Camouflage = o.Bool("camouflage"),
                Shadowborn = o.Bool("shadowborn"),
                Assassin = o.Int("assassin", 0, 1000, 0),
                GrowForest = o.Bool("growForest"),
                Heal = o.Int("heal", 0, 100000, 0),
                HealTicks = Math.Max(1, (healTime * Tps).RoundToInt()),
                HealRange = o.Decimal("healRange", Fix64.One, Fix64.FromInt(32), Fix64.FromInt(5), required: false),
                Regen = o.Int("regen", 0, 100, 0),
                NightRegen = o.Bool("nightRegen"),
                SearTicks = o.Int("seared", 0, MaxSeconds, 0) * Tps,
                Rooted = o.Int("rooted", 0, 100, 0),
                FallsAsTree = o.Bool("fallsAsTree"),
                Hero = o.Bool("hero"),
                Rally = o.Decimal("rally", Fix64.Zero, Fix64.FromInt(32), Fix64.Zero, required: false),
                Steady = o.Int("steady", 0, 100, 0),
                Inspire = o.Int("inspire", 1, 100, 1),
                Volley = o.Int("volley", 0, 200, 0),
                Spur = o.Int("spur", 0, 200, 0),
                Undermine = o.Int("undermine", 0, 400, 0),
                Quicken = o.Int("quicken", 0, 400, 0),
                Hasten = o.Int("hasten", 0, 400, 0),
                Mire = o.Int("mire", 0, 400, 0),
                Greening = Greening(o),
                WorkPercent = o.Int("work", 10, 1000, 100),
                Lair = Lair(o),
                Awakening = o.Int("awakening", 1, Rts.Sim.World.AwakeningSystem.Stages, 0),
                Brood = o.Int("brood", 1, 50, 0),
                Bounty = o.Cost("bounty"),
                Game = o.Cost("game"),
                FromDen = o.Bool("fromDen"),
                InStart = !o.Has("start") || o.Bool("start"),
                Batch = o.Int("batch", 1, 20, 1),
                Burst = o.Int("burst", 0, 500, 0),
                Drums = Drums(o),
                Web = Web(o, spits: true),
                Hobble = Web(o, spits: false, key: "hobble"),
                Bewitch = Bewitch(o),
                Gore = Gore(o),
                Befriend = Befriend(o),
                Flight = Flight(o),
                Stone = Stone(o),
                Gaze = Gaze(o),
                Mimic = Mimic(o),
                Dragon = Dragon(o),
                Boss = Boss(o, o.Enum("attack", AttackKind.Slash, required: false)),
                Colossus = Colossus(o),
                Keg = Keg(o),
                Poison = Poison(o),
                Fear = o.Int("fear", 0, 100, 0),
            };
            if (def.Poison != null && !def.CanAttack)
                o.Error("only a unit that attacks can poison (\"poison\")");
            if (def.Drums != null && (def.Rally == Fix64.Zero || def.Hero || def.Machine || def.IsBoat || def.Role == UnitRole.Monster))
                o.Error("a war drummer (\"drums\") needs \"rally\" (its earshot) and is no hero, machine, ship or monster");
            if (def.Web != null && !def.CanAttack)
                o.Error("only a unit that attacks can web (\"web\")");
            if (def.Hobble != null && (!def.CanAttack || def.IsRanged))
                o.Error("only a unit that fights hand to hand can hobble (\"hobble\")");
            if (def.Bewitch != null && (!def.CanAttack || def.IsRanged))
                o.Error("only a unit that fights hand to hand can bewitch (\"bewitch\")");
            if (def.Befriend != null && (def.Role != UnitRole.Monster || def.Boss != null || def.Undead))
                o.Error("only a wild beast that is no boss and not undead can be befriended (\"befriend\")");
            if (def.Boss != null && ((def.Role != UnitRole.Monster && def.Colossus == null) || !def.CanAttack))
                o.Error("only a monster or a colossus that fights is a boss (\"boss\")");
            if (def.Colossus != null && (def.Boss == null || def.Hero || def.Machine || def.IsBoat || def.Flies || def.Role == UnitRole.Monster))
                o.Error("a colossus (\"colossus\") fights with a boss's moves (\"boss\") and is no hero, machine, ship, flyer or monster");
            if (def.Flight != null && (def.IsBoat || def.Machine || def.Hero))
                o.Error("a ship, machine or hero does not fly (\"flies\")");
            if (def.Flight is { Snatch: true } && def.Role != UnitRole.Monster)
                o.Error("only a monster snatches (\"snatch\" in \"flies\"): it takes what it carries home to its lair");
            if (def.Mimic != null && (def.Role != UnitRole.Monster || !def.CanAttack || def.IsRanged || def.Flies || def.Lair != null))
                o.Error("a mimic (\"mimic\") is a monster that bites close up: it needs \"damage\", and no \"range\" over 2, \"flies\" or \"lair\"");
            if (def.Gore != null && (!def.CanAttack || def.IsRanged))
                o.Error("only a unit that fights hand to hand can gore (\"gore\")");
            if (def.Pennable && def.Role != UnitRole.Monster)
                o.Error("only a monster (a beast a taming faction keeps) is kept in a pen (\"pen\")");
            if (def.MinRange > Fix64.Zero && def.MinRange >= def.Range)
                o.Error("\"minRange\" must be less than \"range\"");
            if ((def.MinRange > Fix64.Zero || def.Lobs) && !def.IsRanged)
                o.Error("only a ranged unit can have \"minRange\" or \"lobs\"");
            if (def.Crater > 0 && !(def.Blast && def.IsRanged))
                o.Error("only a ranged unit with \"blast\" can leave a \"crater\"");
            if (def.Ram && (def.IsRanged || !def.CanAttack))
                o.Error("a ram (\"ram\") strikes close up: it needs \"damage\" and no \"range\" over 2");
            if (def.SiegeTower && (!def.Machine || def.CanAttack || def.Ram || def.Sails || def.Role == UnitRole.Boat))
                o.Error("a siege tower (\"siegeTower\") is pushed, not fought with: it needs \"machine\", no \"damage\", and no \"ram\" or \"sails\"");
            if (def.Keg != null && (def.IsRanged || !def.CanAttack || def.Ram || def.Machine))
                o.Error("a keg (\"keg\") is carried up close by someone: it needs \"damage\", no \"range\" over 2, and no \"ram\" or \"machine\"");
            if (def.Heal == 0 && (o.Has("healTime") || o.Has("healRange")))
                o.Error("has \"healTime\" or \"healRange\" but no \"heal\"");
            if (def.Rally == Fix64.Zero && (o.Has("steady") || o.Has("inspire") || o.Has("volley") || o.Has("spur") || o.Has("undermine") || o.Has("quicken") || o.Has("hasten")))
                o.Error("has \"steady\", \"inspire\", \"volley\", \"spur\", \"undermine\", \"quicken\" or \"hasten\" but no \"rally\"");
            _db.Add(def);
            var trainedAt = o.Str("trainedAt", false);
            var faction = o.Str("faction", false);
            var requires = o.Ids("requires");
            var evolvesFrom = o.Str("evolvesFrom", false);
            if (def.FromDen && evolvesFrom == null)
                o.Error("is taken at a den (\"fromDen\"), so it is a form: it needs \"evolvesFrom\"");
            if (evolvesFrom != null && (trainedAt != null || o.Has("cost") || o.Has("trainTime")))
                o.Error("is a form units evolve into, so it is not trained: it cannot have \"trainedAt\", \"cost\" or \"trainTime\"");
            if (def.Lair != null && (trainedAt != null || evolvesFrom != null || o.Has("cost") || o.Has("trainTime")))
                o.Error("lives in lairs, so it is not trained or evolved into: it cannot have \"trainedAt\", \"evolvesFrom\", \"cost\" or \"trainTime\"");
            if (def.Lair != null && def.Role != UnitRole.Monster)
                o.Error("lives in lairs, so its \"role\" should be monster");
            if (def.Awakening > 0 && (def.Role != UnitRole.Monster || def.Lair != null || trainedAt != null || evolvesFrom != null || o.Has("cost")))
                o.Error("rises with the dark power (\"awakening\"), so it is a monster with no \"lair\", \"trainedAt\", \"evolvesFrom\" or \"cost\"");
            if ((def.Awakening > 0) != (def.Brood > 0))
                o.Error("\"awakening\" and \"brood\" go together: the stage a corrupted beast rises from, and how many rise at a time");
            if (def.Bounty.Length > 0 && def.Role != UnitRole.Monster)
                o.Error("only a monster pays a \"bounty\"");
            if (def.IsGame && (def.Role != UnitRole.Monster || def.Lair is not { Biome: not null } || def.Damage > 0 || def.Bounty.Length > 0))
                o.Error("is wild \"game\", so it is a monster with a \"lair\" spread over a \"biome\", no \"damage\" and no \"bounty\"");
            if (def.Game.Length > 1) o.Error("\"game\" is one good: what a hunter brings home from one");
            var hiredFrom = o.Str("hiredFrom", false);
            if (hiredFrom != null && (trainedAt != null || evolvesFrom != null || def.Lair != null || o.Has("trainTime")))
                o.Error("is a mercenary, hired at a city-state's town: it cannot have \"trainedAt\", \"evolvesFrom\", \"lair\" or \"trainTime\"");
            if (hiredFrom != null && def.Cost.Length == 0)
                o.Error("is a mercenary, so it needs a \"cost\" to hire it for");
            if (def.Role == UnitRole.Trader && (def.Damage > 0 || evolvesFrom != null || def.Lair != null || hiredFrom != null))
                o.Error("is a caravan (role trader): it cannot have \"damage\", \"evolvesFrom\", \"lair\" or \"hiredFrom\"");
            if (def.Role == UnitRole.Hauler && (def.Carry == 0 || def.Damage > 0 || evolvesFrom != null || def.Lair != null || hiredFrom != null))
                o.Error("is a cart (role hauler): it needs a \"carry\" and cannot have \"damage\", \"evolvesFrom\", \"lair\" or \"hiredFrom\"");
            if (def.Role == UnitRole.Boat && ((def.Seats == 0) == (def.Catch == 0) || (def.Damage > 0 && def.Carry == 0) || evolvesFrom != null || def.Lair != null || hiredFrom != null))
                o.Error("is a boat (role boat): it needs \"seats\" (a ship) or a \"catch\" (a fishing boat), not both, and cannot have \"evolvesFrom\", \"lair\" or \"hiredFrom\", nor \"damage\" unless it has a \"carry\" (a schooner)");
            // A sea monster with a deep of its own (the kraken, see MonsterSystem.Kraken.cs) swims as a ship sails.
            bool seaBeast = def.Role == UnitRole.Monster && def.Lair?.Kraken != null;
            if (def.Sails && !seaBeast && (def.Role == UnitRole.Boat || !def.Machine || evolvesFrom != null || def.Lair != null || hiredFrom != null || def.Ram))
                o.Error("sails (\"sails\"): it is a ship of a role other than boat, a machine, and cannot have \"evolvesFrom\", \"lair\", \"hiredFrom\" or \"ram\" (a monster only with a \"kraken\"'s deep)");
            if (def.Deep && !def.IsBoat)
                o.Error("is deep-draft (\"deep\") but is no boat: only a ship (role boat, or \"sails\") can be");
            if (def.Role != UnitRole.Boat && def.Seats > 0)
                o.Error("only a boat (role boat) has \"seats\"");
            if (def.Role != UnitRole.Boat && (def.Catch > 0 || o.Has("fishTime")))
                o.Error("only a boat (role boat) has a \"catch\" and a \"fishTime\"");
            if (def.Catch == 0 && o.Has("fishTime"))
                o.Error("has a \"fishTime\" but no \"catch\"");
            if (def.Runs && def.Role != UnitRole.Hauler)
                o.Error("only a hauler (role hauler) \"runs\" goods as a pack pony");
            if (def.Role != UnitRole.Hauler && def.Carry > 0 && !(def.Role == UnitRole.Boat && def.Seats > 0))
                o.Error("only a cart (role hauler) or a ship with seats (a schooner) has a \"carry\"");
            var ride = Ride(o);
            var ooze = Ooze(o);
            if (ooze != null && def.Role != UnitRole.Monster) o.Error("only a monster is an \"ooze\"");
            if (ooze != null && (def.Flies || def.IsRanged || !def.CanAttack)) o.Error("an \"ooze\" fights hand to hand on the ground: it needs \"damage\", no \"range\" over 2 and no \"flies\"");
            _resolve.Add(() =>
            {
                if (ooze is { } oz)
                {
                    UnitDef? into = null;
                    if (oz.Splits != null && !_db.TryGetUnit(oz.Splits, out into)) o.Error($"\"ooze\": \"splits\" is \"{oz.Splits}\", which is not a unit");
                    else if (into == def) o.Error("\"ooze\": it cannot split into itself");
                    else if (into != null && (into.Role != UnitRole.Monster || into.Lair != null)) o.Error($"\"ooze\": it splits into \"{oz.Splits}\", which should be a monster with no lair");
                    def.Ooze = new OozeDef { Splits = into, Pieces = oz.Def.Pieces, Engulf = oz.Def.Engulf, Digest = oz.Def.Digest, Corrode = oz.Def.Corrode, Burns = oz.Def.Burns, Feed = oz.Def.Feed };
                }
                if (ride is { } r)
                {
                    if (!_db.TryGetUnit(r.Rider, out var rider)) o.Error($"\"ride\": \"rider\" is \"{r.Rider}\", which is not a unit");
                    if (!_db.TryGetUnit(r.Becomes, out var becomes)) o.Error($"\"ride\": \"becomes\" is \"{r.Becomes}\", which is not a unit");
                    if (rider == def || becomes == def) o.Error("\"ride\": a monster cannot ride itself or be what its rider becomes");
                    else if (rider != null && rider == becomes) o.Error("\"ride\": the rider has to become another unit");
                    else if (rider != null && becomes != null) def.Ride = new RideDef { Rider = rider, Becomes = becomes };
                }
                if (trainedAt != null)
                {
                    if (_db.TryGetBuilding(trainedAt, out var b)) def.TrainedAt = b;
                    else o.Error($"\"trainedAt\" is \"{trainedAt}\", which is not a building");
                }
                def.Faction = Faction(o, faction);
                def.Requires = Techs(o, "requires", requires);
                if (def.Honour > 0 && def.Faction?.Honour == null) o.Error("\"honour\": only a faction that keeps clan honour (\"honour\" in factions.json) can pay it");
                if (hiredFrom != null)
                {
                    if (_db.TryGetCityState(hiredFrom, out var city)) def.HiredFrom = city;
                    else o.Error($"\"hiredFrom\" is \"{hiredFrom}\", which is not a city-state");
                }
                if (evolvesFrom == null) return;
                if (!_db.TryGetUnit(evolvesFrom, out var from)) o.Error($"\"evolvesFrom\" is \"{evolvesFrom}\", which is not a unit");
                else if (from == def) o.Error("cannot evolve from itself");
                else def.EvolvesFrom = from;
            });
        }

        private void ReadRelic(Obj o)
        {
            var id = o.Id();
            o.Keys("id", "name", "description", "icon", "hp", "damage", "armor", "web", "fear", "hero", "power", "drops");
            if (id == null) return;
            if (_db.TryGetRelic(id, out _))
            {
                o.Error("another relic already has this id");
                return;
            }
            bool hero = o.Bool("hero");
            var power = RelicPower(o);
            if (power != null && !hero) o.Error("a \"power\" is only for a hero relic (\"hero\": true)");
            UnitDef? drops = null;
            if (o.Str("drops", false) is { } dropsId)
            {
                if (!_db.TryGetUnit(dropsId, out var monster)) o.Error($"\"drops\" is \"{dropsId}\", which is not in units.json");
                else drops = monster;
            }
            _db.Add(new RelicDef
            {
                Hero = hero,
                Power = power,
                DropsFrom = drops,
                Id = id,
                Name = o.Str("name", true) ?? id,
                Description = o.Str("description", false) ?? "",
                Icon = o.Str("icon", false) ?? id,
                Hp = o.Int("hp", 0, 10000, 0),
                Damage = o.Int("damage", 0, 1000, 0),
                Armour = o.Int("armor", 0, 100, 0),
                Web = Web(o, spits: false),
                Fear = o.Int("fear", 0, 100, 0),
            });
        }

        /// <summary>
        /// A hero relic's power, from <c>"power": { "kind": "quake", "radius": 3, "percent": 50, "time": 1, "every": 8 }</c>:
        /// radius and percent (quake), every (ward), radius (veil), percent (thorns), radius, percent, speed, time and every
        /// (horn). Null if not given.
        /// </summary>
        private RelicPowerDef? RelicPower(Obj owner)
        {
            if (Part(owner, "power", "{ \"kind\": \"quake\", \"radius\": 3, \"percent\": 50 }") is not { } o) return null;
            var kind = o.Enum("kind", RelicPowerKind.Quake, true);
            switch (kind)
            {
                case RelicPowerKind.Quake: o.Keys("kind", "radius", "percent", "time", "every"); break;
                case RelicPowerKind.Ward: o.Keys("kind", "every"); break;
                case RelicPowerKind.Veil: o.Keys("kind", "radius"); break;
                case RelicPowerKind.Thorns: o.Keys("kind", "percent"); break;
                case RelicPowerKind.Horn: o.Keys("kind", "radius", "percent", "speed", "time", "every"); break;
                case RelicPowerKind.Petrify: o.Keys("kind", "percent", "time"); break;
            }
            return new RelicPowerDef
            {
                Kind = kind,
                Radius = o.Int("radius", 1, 20, 4),
                Percent = o.Int("percent", 1, 500, 50),
                Speed = o.Int("speed", 0, 200, 30),
                Ticks = Fix64ToTicks(o.Decimal("time", Fix64.FromRatio(1, 10), Fix64.FromInt(60), Fix64.FromInt(kind == RelicPowerKind.Horn ? 5 : kind == RelicPowerKind.Petrify ? 6 : 1), required: false)),
                EveryTicks = Fix64ToTicks(o.Decimal("every", Fix64.FromInt(1), Fix64.FromInt(600), Fix64.FromInt(kind == RelicPowerKind.Ward ? 6 : 12), required: false)),
            };
        }

        private static int Fix64ToTicks(Fix64 seconds) => Math.Max(1, (seconds * Fix64.FromInt(Tps)).RoundToInt());

        private void ReadRuinFind(Obj o)
        {
            var id = o.Id();
            o.Keys("id", "name", "lore", "goods", "relic", "deep", "haunted", "shades", "vaults");
            if (id == null) return;
            foreach (var f in _db.RuinFinds)
                if (f.Id == id)
                {
                    o.Error("another find already has this id");
                    return;
                }
            var goods = o.Cost("goods");
            var relicId = o.Str("relic", false);
            RelicDef? relic = null;
            if (relicId != null && !_db.TryGetRelic(relicId, out relic)) o.Error($"\"relic\" is \"{relicId}\", which is not in relics.json");
            bool haunted = o.Bool("haunted"), deep = o.Bool("deep");
            int shades = o.Int("shades", 0, 12, 0);
            bool vaults = o.Bool("vaults");
            if (haunted && deep) o.Error("a find is for a sealed vault (\"deep\") or a haunted ruin (\"haunted\"), not both");
            if ((shades > 0 || vaults) && !haunted) o.Error("\"shades\" and \"vaults\" are for a haunted ruin's find (\"haunted\": true)");
            if (goods.Length == 0 && relicId == null && shades == 0) o.Error("needs \"goods\", a \"relic\" or both: what the ruin holds");
            _db.Add(new RuinFindDef
            {
                Id = id,
                Name = o.Str("name", true) ?? id,
                Lore = o.Str("lore", false) ?? "",
                Goods = goods,
                Relic = relic,
                Deep = deep,
                Haunted = haunted,
                Shades = shades,
                Vaults = vaults,
            });
        }

        private void ReadBand(Obj o)
        {
            var id = o.Id();
            o.Keys("id", "name", "lore", "workers", "goods", "omen");
            if (id == null) return;
            foreach (var b in _db.Bands)
                if (b.Id == id)
                {
                    o.Error("another band already has this id");
                    return;
                }
            _db.Add(new BandDef
            {
                Id = id,
                Name = o.Str("name", true) ?? id,
                Lore = o.Str("lore", false) ?? "",
                Workers = o.Int("workers", 1, 20, 1, required: true),
                Goods = o.Cost("goods"),
                Omen = o.Bool("omen"),
            });
        }

        private void ReadCompany(Obj o)
        {
            var id = o.Id();
            o.Keys("id", "name", "captain", "leader", "troops", "fee", "contract", "plan", "stance", "formation", "fallBack", "temper", "colour", "style", "lore", "motto");
            if (id == null) return;
            foreach (var c in _db.Companies)
                if (c.Id == id)
                {
                    o.Error("another company already has this id");
                    return;
                }
            UnitDef? Fighter(string unitId, string key)
            {
                if (!_db.TryGetUnit(unitId, out var u)) { o.Error($"\"{key}\" names \"{unitId}\", which is not a unit"); return null; }
                // Checked once every unit's building, form and city-state is known.
                _resolve.Add(() =>
                {
                    if (u.TrainedAt != null || u.Lair != null || u.HiredFrom != null || u.EvolvesFrom != null || !u.CanAttack || u.IsBoat || u.Role == UnitRole.Worker)
                        o.Error($"\"{key}\" names \"{unitId}\": a company's soldier is a fighting unit that is not trained, evolved into, hired at a city-state or kept in a lair");
                });
                return u;
            }
            var leaderId = o.Str("leader", true);
            var leader = leaderId == null ? null : Fighter(leaderId, "leader");
            var troops = new List<CompanyTroop>();
            if (!o.E.TryGetProperty("troops", out var te) || te.ValueKind != JsonValueKind.Object)
                o.Error("\"troops\" should be units and how many, such as { \"raven_shield\": 4 }");
            else
                foreach (var p in te.EnumerateObject())
                {
                    if (!p.Value.TryGetInt32Safe(out int n) || n < 1 || n > 20) { o.Error($"\"troops\": \"{p.Name}\" should be a count from 1 to 20"); continue; }
                    if (Fighter(p.Name, "troops") is { } u) troops.Add(new CompanyTroop(u, n));
                }
            if (troops.Count == 0) o.Error("a company needs \"troops\"");
            var colour = o.Str("colour", false) ?? "#888888";
            if (colour.Length != 7 || colour[0] != '#' || !int.TryParse(colour.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out _))
                o.Error("\"colour\" should be \"#rrggbb\"");
            if (leader == null) return;
            _db.Add(new CompanyDef
            {
                Id = id,
                Name = o.Str("name", true) ?? id,
                Captain = o.Str("captain", true) ?? id,
                Leader = leader,
                Troops = troops.ToArray(),
                Fee = o.Int("fee", 1, 10000, 100, required: true),
                ContractTicks = o.Int("contract", 10, MaxSeconds, 240, required: true) * Tps,
                Plan = o.Enum("plan", BattlePlan.None, required: false),
                Stance = o.Enum("stance", UnitStance.Aggressive, required: false),
                Formation = !o.Has("formation") || o.Bool("formation"),
                FallBack = o.Int("fallBack", 0, ArmySystem.MaxFallBack, 0),
                Temper = o.Enum("temper", CompanyTemper.Leave, required: false),
                Colour = colour,
                Style = o.Str("style", false) ?? "",
                Lore = o.Str("lore", false) ?? "",
                Motto = o.Str("motto", false) ?? "",
            });
        }

        private void ReadQuest(Obj o)
        {
            var id = o.Id();
            o.Keys("id", "kind", "name", "giver", "who", "story", "thanks", "beasts", "guards", "relic", "goods", "joins", "count");
            if (id == null) return;
            foreach (var q in _db.Quests)
                if (q.Id == id)
                {
                    o.Error("another quest already has this id");
                    return;
                }
            var kind = o.Enum("kind", QuestKind.Lair, required: true);
            if (kind != QuestKind.Lair && o.Has("beasts")) o.Error("\"beasts\" is only for a lair quest (the guards are \"guards\")");
            if (kind == QuestKind.Lair && o.Has("guards")) o.Error("\"guards\" is not for a lair quest: it names the lairs it may ask for in \"beasts\"");
            if (kind != QuestKind.Relic && o.Has("relic")) o.Error("\"relic\" is only for a relic quest");
            var joins = o.Str("joins", false);
            if (joins == null && o.Has("count")) o.Error("\"count\" needs \"joins\": the unit that joins");
            var goods = o.Cost("goods");
            var def = new QuestDef
            {
                Id = id,
                Kind = kind,
                Name = o.Str("name", true) ?? id,
                Giver = o.Str("giver", true) ?? id,
                Who = o.Str("who", false) ?? "",
                Story = o.Str("story", false) ?? "",
                Thanks = o.Str("thanks", false) ?? "",
                Goods = goods,
                Count = joins != null ? o.Int("count", 1, 10, 1) : 0,
            };
            if (goods.Length == 0 && joins == null && kind != QuestKind.Relic) o.Error("needs a reward: \"goods\", \"joins\" or both");
            _db.Add(def);
            var beasts = kind == QuestKind.Lair ? o.Ids("beasts") : new List<string>();
            if (kind == QuestKind.Lair && beasts.Count == 0) o.Error("needs \"beasts\": the monsters whose lairs it may ask to clear, [ \"wolf\", ... ]");
            var guards = kind != QuestKind.Lair ? o.Str("guards", true) : null;
            var relic = kind == QuestKind.Relic ? o.Str("relic", true) : null;
            if (relic != null)
            {
                if (!_db.TryGetRelic(relic, out var r)) o.Error($"\"relic\" is \"{relic}\", which is not in relics.json");
                else def.Relic = r;
            }
            _resolve.Add(() =>
            {
                var list = new List<UnitDef>();
                foreach (var b in beasts)
                {
                    if (!_db.TryGetUnit(b, out var u)) o.Error($"\"beasts\" names \"{b}\", which is not a unit");
                    else if (u.Lair == null || u.IsGame) o.Error($"\"beasts\" names \"{b}\", which keeps no lair to clear");
                    else list.Add(u);
                }
                def.Beasts = list.ToArray();
                if (guards != null)
                {
                    if (!_db.TryGetUnit(guards, out var g)) o.Error($"\"guards\" is \"{guards}\", which is not a unit");
                    else if (g.Lair == null || g.IsGame || g.Lair.Totem != null || g.Lair.Raid != null || g.Lair.Lurk || g.Lair.Necro != null || g.Lair.Coven != null
                        || g.Lair.Barrow != null || g.Lair.Waylay != null || g.Lair.Rampage != null || g.Lair.Kraken != null || g.Lair.Pass)
                        o.Error($"\"guards\" is \"{guards}\", which cannot make a den of its own there (a monster with a \"lair\", no \"totem\", \"raid\" or \"lurk\")");
                    else def.Guards = g;
                }
                if (joins != null)
                {
                    if (!_db.TryGetUnit(joins, out var j)) o.Error($"\"joins\" is \"{joins}\", which is not a unit");
                    else if (j.Role == UnitRole.Monster) o.Error($"\"joins\" is \"{joins}\", a monster: it should be a unit a player trains");
                    else def.Joins = j;
                }
            });
        }

        private void ReadAchievement(Obj o)
        {
            var id = o.Id();
            o.Keys("id", "name", "description", "icon", "win", "way", "faction", "level", "rivals", "minutes", "kills",
                "peakArmy", "built", "gathered", "techs", "trained", "maxLost");
            if (id == null) return;
            foreach (var other in _db.Achievements)
                if (other.Id == id)
                {
                    o.Error("another achievement already has this id");
                    return;
                }
            bool win = o.Bool("win");
            if (o.Has("way") && !win) o.Error("\"way\" is for an achievement that needs a win (\"win\": true)");
            FactionDef? faction = null;
            if (o.Str("faction", false) is { } fid && !_db.TryGetFaction(fid, out faction))
                o.Error($"\"faction\" is \"{fid}\", which is not a faction");
            AI.AiLevel? level = o.Has("level") ? o.Enum("level", AI.AiLevel.Normal, true) : null;
            var def = new AchievementDef
            {
                Id = id,
                Name = o.Str("name", true) ?? id,
                Description = o.Str("description", true) ?? "",
                Icon = o.Str("icon", false) ?? "star",
                Win = win,
                Way = o.Enum("way", WinWay.Any, false),
                Faction = faction,
                Level = level,
                Rivals = o.Int("rivals", 0, Simulation.WildPlayer - 1, 0),
                Minutes = o.Int("minutes", 0, 600, 0),
                Kills = o.Int("kills", 0, 1000000, 0),
                PeakArmy = o.Int("peakArmy", 0, 100000, 0),
                Built = o.Int("built", 0, 100000, 0),
                Gathered = o.Int("gathered", 0, 100000000, 0),
                Techs = o.Int("techs", 0, 1000, 0),
                Trained = o.Int("trained", 0, 1000000, 0),
                MaxLost = o.Int("maxLost", 0, 100000, -1),
            };
            _db.Add(def);
        }

        /// <summary>The most a leader says: lines are short, and a few for each moment are plenty.</summary>
        private const int MostLines = 40;

        private void ReadLeader(Obj o)
        {
            var id = o.Id();
            o.Keys("id", "name", "title", "temperament", "description", "lines");
            if (id == null) return;
            if (_db.Leader(id) != null)
            {
                o.Error("another leader already has this id");
                return;
            }
            var lines = new List<LeaderLine>();
            if (!o.E.TryGetProperty("lines", out var map) || map.ValueKind != JsonValueKind.Object)
                o.Error("needs \"lines\": { \"greeting\": [ \"...\" ], \"attack\": [ ... ], ... }");
            else
                foreach (var p in map.EnumerateObject())
                {
                    if (!TryEnum<LeaderMoment>(p.Name, out var when))
                    {
                        o.Error($"\"lines\": \"{p.Name}\" is not a moment (greeting, attack, raid, beaten, defend, triumph, losing, learned, agree, refuse, plea, push)");
                        continue;
                    }
                    if (p.Value.ValueKind != JsonValueKind.Array)
                    {
                        o.Error($"\"lines\": \"{p.Name}\" should list lines in quotes");
                        continue;
                    }
                    foreach (var item in p.Value.EnumerateArray())
                        if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 and <= 120 } text) lines.Add(new LeaderLine(when, text));
                        else o.Error($"\"lines\": \"{p.Name}\" should list lines in quotes, each at most 120 characters");
                }
            if (lines.Count > MostLines) o.Error($"a leader says at most {MostLines} lines");
            foreach (var when in Enum.GetValues<LeaderMoment>())
                if (!lines.Exists(l => l.When == when)) o.Error($"\"lines\" needs at least one line for \"{SnakeName(when)}\"");
            _db.Add(new LeaderDef
            {
                Id = id,
                Name = o.Str("name", true) ?? id,
                Title = o.Str("title", false) ?? "",
                Temperament = o.Enum("temperament", Temperament.Steady, required: true),
                Description = o.Str("description", false) ?? "",
                Lines = lines,
            });
        }

        // --- The conquest (data/boons.json, data/conquest.json, see Conquest.ConquestRun) ---------

        private void ReadBoon(Obj o)
        {
            var id = o.Id();
            o.Keys("id", "name", "text", "icon", "goods", "units", "valor", "banners", "once");
            if (id == null) return;
            if (_db.Boon(id) != null)
            {
                o.Error("another boon already has this id");
                return;
            }
            var def = new BoonDef
            {
                Id = id,
                Name = o.Str("name", true) ?? id,
                Text = o.Str("text", true) ?? "",
                Icon = o.Str("icon", false) ?? "",
                Goods = o.Cost("goods"),
                Valor = o.Int("valor", 0, CombatSystem.MaxValor, 0),
                Banners = o.Int("banners", 0, 5, 0),
                Once = o.Bool("once"),
            };
            var given = UnitCounts(o, "units", 12);
            if (def.Goods.Length == 0 && given.Count == 0 && def.Banners == 0) o.Error("gives nothing: it needs \"goods\", \"units\" or \"banners\"");
            if (def.Valor > 0 && given.Count == 0) o.Error("\"valor\" is for the \"units\" it gives");
            _db.Add(def);
            _resolve.Add(() =>
            {
                var list = new List<(UnitDef, int)>();
                foreach (var (unit, n) in given)
                {
                    if (!_db.TryGetUnit(unit, out var u)) o.Error($"\"units\" names \"{unit}\", which is not a unit");
                    else if (u.Role is UnitRole.Monster or UnitRole.Boat) o.Error($"\"units\" names \"{unit}\", which is not a unit of the player's");
                    else list.Add((u, n));
                }
                def.Units = list.ToArray();
            });
        }

        /// <summary>A ready-made town blueprint: its pieces as "building x z", corners in columns from the blueprint's corner.</summary>
        private void ReadBlueprint(Obj o)
        {
            var id = o.Id();
            o.Keys("id", "name", "text", "faction", "pieces");
            if (id == null) return;
            foreach (var other in _db.Blueprints)
                if (other.Id == id)
                {
                    o.Error("another blueprint already has this id");
                    return;
                }
            var name = o.Str("name", true) ?? id;
            if (Blueprint.CleanName(name) != name) o.Error($"\"name\" should be at most {Blueprint.MaxName} letters, digits, single spaces and ' - & . ( )");
            var pieces = new List<BlueprintPiece>();
            if (!o.E.TryGetProperty("pieces", out var list) || list.ValueKind != JsonValueKind.Array) o.Error("\"pieces\" should list its buildings: [ \"house 0 0\", ... ]");
            else
                foreach (var item in list.EnumerateArray())
                {
                    var f = item.ValueKind == JsonValueKind.String ? item.GetString()!.Split(' ', StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>();
                    if (f.Length != 3 || !int.TryParse(f[1], out int x) || !int.TryParse(f[2], out int z) || x < 0 || z < 0)
                    {
                        o.Error($"a piece should be \"building x z\" with x and z 0 or more, not {item}");
                        continue;
                    }
                    if (!_db.TryGetBuilding(f[0], out var b)) o.Error($"\"pieces\" names \"{f[0]}\", which is not a building");
                    else if (b.UpgradeOf != null || b.FacingOf != null || b.IsBridge || b.Kind is BuildingKind.Totem or BuildingKind.GreatWork)
                        o.Error($"\"pieces\" names \"{f[0]}\", which is not placed as it is");
                    pieces.Add(new BlueprintPiece(f[0], x, z));
                }
            if (pieces.Count == 0 || pieces.Count > Blueprint.MaxPieces) o.Error($"a blueprint has 1 to {Blueprint.MaxPieces} buildings");
            var def = new BlueprintDef { Id = id, Text = o.Str("text", false) ?? "", Blueprint = new Blueprint(name, pieces) };
            var (w, d) = def.Blueprint.Size(_db);
            if (w > Blueprint.MaxSide || d > Blueprint.MaxSide) o.Error($"a blueprint spans at most {Blueprint.MaxSide} columns a side");
            var faction = o.Str("faction", false);
            if (faction != null)
            {
                if (_db.TryGetFaction(faction, out var fd)) def.Faction = fd;
                else o.Error($"\"faction\" names \"{faction}\", which is not a faction");
            }
            _db.Add(def);
        }

        private void ReadTwist(Obj o)
        {
            var id = o.Id();
            o.Keys("id", "name", "text", "icon", "fog", "dayNight", "awakening", "worldEvents", "rivalGoods", "rivalValor", "rivalUnits",
                "levelUp", "goods", "moreOffered", "banners");
            if (id == null) return;
            if (_db.Twist(id) != null)
            {
                o.Error("another twist already has this id");
                return;
            }
            var def = new ConquestTwistDef
            {
                Id = id,
                Name = o.Str("name", true) ?? id,
                Text = o.Str("text", true) ?? "",
                Icon = o.Str("icon", false) ?? "",
                Fog = o.Bool("fog"),
                DayNight = o.Bool("dayNight"),
                Awakening = o.Bool("awakening"),
                WorldEvents = o.Bool("worldEvents"),
                RivalGoods = o.Cost("rivalGoods"),
                RivalValor = o.Int("rivalValor", 0, CombatSystem.MaxValor, 0),
                LevelUp = o.Int("levelUp", 0, 2, 0),
                Goods = o.Cost("goods"),
                MoreOffered = o.Int("moreOffered", 0, 2, 0),
                Banners = o.Int("banners", 0, 2, 0),
            };
            var given = UnitCounts(o, "rivalUnits", 20);
            _db.Add(def);
            _resolve.Add(() =>
            {
                var list = new List<(UnitDef, int)>();
                foreach (var (unit, n) in given)
                {
                    if (!_db.TryGetUnit(unit, out var u)) o.Error($"\"rivalUnits\" names \"{unit}\", which is not a unit");
                    else if (u.Role is UnitRole.Monster or UnitRole.Boat) o.Error($"\"rivalUnits\" names \"{unit}\", which is not a unit of a player's");
                    else list.Add((u, n));
                }
                def.RivalUnits = list.ToArray();
            });
        }

        private void ReadRegion(Obj o)
        {
            var id = o.Id();
            o.Keys("id", "name", "description", "twist", "x", "y", "links", "start", "final", "rivals", "fog", "dayNight", "awakening", "worldEvents", "dominion", "rivalGoods");
            if (id == null) return;
            if (_db.Region(id) != null)
            {
                o.Error("another region already has this id");
                return;
            }
            var def = new ConquestRegionDef
            {
                Id = id,
                Name = o.Str("name", true) ?? id,
                Description = o.Str("description", false) ?? "",
                Twist = o.Str("twist", false) ?? "",
                X = o.Int("x", 0, 100, 50, required: true),
                Y = o.Int("y", 0, 100, 50, required: true),
                Start = o.Bool("start"),
                Final = o.Bool("final"),
                Fog = o.Bool("fog"),
                DayNight = o.Bool("dayNight"),
                Awakening = o.Bool("awakening"),
                WorldEvents = o.Bool("worldEvents"),
                Dominion = o.Bool("dominion"),
                RivalGoods = o.Cost("rivalGoods"),
            };
            if (def.Start && def.Final) o.Error("is both \"start\" and \"final\": the last region is fought for after others");
            var rivals = new List<ConquestRivalDef>();
            if (!o.E.TryGetProperty("rivals", out var rv) || rv.ValueKind != JsonValueKind.Array || rv.GetArrayLength() == 0)
                o.Error("needs \"rivals\": [ { \"faction\": ..., \"level\": ... }, ... ]");
            else if (rv.GetArrayLength() > RegionGenerator.MaxStarts - 1)
                o.Error($"has {rv.GetArrayLength()} rivals; a map has starts for at most {RegionGenerator.MaxStarts - 1} besides the player's");
            else
            {
                int n = 0;
                foreach (var e in rv.EnumerateArray())
                {
                    n++;
                    if (e.ValueKind != JsonValueKind.Object)
                    {
                        o.Error($"rival {n} should be an object");
                        continue;
                    }
                    var r = new Obj(_errors, o.File, "rival", $"{o.Where} rival {n}", e);
                    r.Keys("faction", "level", "leader");
                    var rival = new ConquestRivalDef { Level = r.Enum("level", AI.AiLevel.Normal, required: false) };
                    var faction = r.Str("faction", true);
                    if (faction != null)
                    {
                        if (_db.TryGetFaction(faction, out var f)) rival.Faction = f;
                        else r.Error($"\"faction\" is \"{faction}\", which is not in factions.json");
                    }
                    var leader = r.Str("leader", false);
                    if (leader != null)
                    {
                        if (_db.Leader(leader) is { } l) rival.Leader = l;
                        else r.Error($"\"leader\" is \"{leader}\", which is not in leaders.json");
                    }
                    if (rival.Faction != null) rivals.Add(rival);
                }
            }
            def.Rivals = rivals;
            var links = o.Ids("links");
            _db.Add(def);
            _resolve.Add(() =>
            {
                var list = new List<ConquestRegionDef>();
                foreach (var l in links)
                {
                    if (_db.Region(l) is not { } r) o.Error($"\"links\" names \"{l}\", which is not a region");
                    else if (r == def) o.Error("\"links\" names the region itself");
                    else if (!list.Contains(r)) list.Add(r);
                }
                def.Links = list;
            });
        }

        private void CheckConquest()
        {
            var regions = _db.Regions;
            if (regions.Count == 0) return;
            int starts = 0, finals = 0;
            foreach (var r in regions)
            {
                if (r.Start) starts++;
                if (r.Final) finals++;
            }
            if (starts == 0) _errors.Add("conquest.json: no region is a \"start\": nothing could be attacked first");
            if (finals != 1) _errors.Add($"conquest.json: {finals} regions are \"final\"; the conquest needs one, the last to take");
            // Every region reached from the starts by its borders.
            var reached = new bool[regions.Count];
            var queue = new Queue<ConquestRegionDef>();
            foreach (var r in regions)
                if (r.Start) { reached[r.Index] = true; queue.Enqueue(r); }
            while (queue.Count > 0)
            {
                var r = queue.Dequeue();
                foreach (var other in regions)
                    if (!reached[other.Index] && r.Borders(other)) { reached[other.Index] = true; queue.Enqueue(other); }
            }
            foreach (var r in regions)
                if (!reached[r.Index]) _errors.Add($"conquest.json: region '{r.Id}' cannot be reached from a start region by its links");
            if (_db.Boons.Count < ConquestRun.Offered) _errors.Add($"boons.json: the conquest offers {ConquestRun.Offered} boons at a time and there are {_db.Boons.Count}");
        }

        // --- Story missions (data/missions.json, see World.CampaignSystem) ------------------------

        private void ReadMission(Obj o)
        {
            var id = o.Id();
            o.Keys("id", "name", "description", "faction", "rival", "rivalLevel", "rivalLeader", "fog", "dayNight", "landfall", "awakening",
                "units", "hero", "heroName", "keepHero", "warband", "goods", "stages", "victory", "campaign", "campaignStory", "techs", "event");
            if (id == null) return;
            if (_db.Mission(id) != null)
            {
                o.Error("another mission already has this id");
                return;
            }
            var stages = new List<MissionStageDef>();
            var stageUnits = new List<(MissionForceDef Force, List<(string Unit, int Count)> Units, Obj Where)>();
            if (!o.E.TryGetProperty("stages", out var sv) || sv.ValueKind != JsonValueKind.Array || sv.GetArrayLength() == 0)
                o.Error("needs \"stages\": [ { \"goal\": ..., \"text\": ... }, ... ]");
            else
            {
                int n = 0;
                foreach (var e in sv.EnumerateArray())
                {
                    n++;
                    if (e.ValueKind != JsonValueKind.Object)
                    {
                        o.Error($"stage {n} should be an object: {{ ... }}");
                        continue;
                    }
                    if (ReadStage(new Obj(_errors, o.File, "stage", $"{o.Where} stage {n}", e), stageUnits) is { } stage) stages.Add(stage);
                }
            }
            var heroId = o.Str("hero", false);
            bool keep = o.Bool("keepHero");
            if (keep && heroId == null) o.Error("\"keepHero\" needs a \"hero\"");
            var def = new MissionDef
            {
                Id = id,
                Name = o.Str("name", true) ?? id,
                Description = o.Str("description", false) ?? "",
                RivalLevel = o.Enum("rivalLevel", AI.AiLevel.Normal, required: false),
                Fog = o.Bool("fog"),
                DayNight = o.Bool("dayNight"),
                Landfall = o.Bool("landfall"),
                Awakening = o.Bool("awakening"),
                HeroName = o.Str("heroName", false) ?? "",
                KeepHero = keep,
                Warband = o.Int("warband", 0, 30, 0),
                Goods = o.Cost("goods"),
                Stages = stages,
                Victory = Lines(o, "victory"),
                Campaign = o.Str("campaign", false) ?? "",
                CampaignStory = o.Str("campaignStory", false) ?? "",
                EventAt = EventAt(o),
            };
            // The mission before it in its campaign (missions of one campaign are played in the order written).
            for (int k = _db.Missions.Count - 1; k >= 0; k--)
                if (_db.Missions[k].Campaign == def.Campaign)
                {
                    def.Previous = _db.Missions[k];
                    def.Part = def.Previous.Part + 1;
                    def.Previous.Next = def;
                    break;
                }
            if (o.E.TryGetProperty("event", out var ev) && ev.ValueKind == JsonValueKind.Object && ev.TryGetProperty("id", out var eid) && eid.ValueKind == JsonValueKind.String)
            {
                string evId = eid.GetString()!;
                def.Event = System.Linq.Enumerable.FirstOrDefault(_db.WorldEvents, w => w.Id == evId);
                if (def.Event == null) o.Error($"\"event\" is \"{evId}\", which is not in events.json");
            }
            else if (o.Has("event")) o.Error("\"event\" should be { \"id\": a world event, \"at\": seconds in }");
            if (o.E.TryGetProperty("techs", out var tv))
            {
                var techs = new List<TechDef>();
                if (tv.ValueKind != JsonValueKind.Array) o.Error("\"techs\" should list tech ids: [ \"smelting\", ... ]");
                else
                    foreach (var t in tv.EnumerateArray())
                    {
                        if (t.ValueKind == JsonValueKind.String && System.Linq.Enumerable.FirstOrDefault(_db.Techs, x => x.Id == t.GetString()) is { } td) techs.Add(td);
                        else o.Error($"\"techs\" names {t}, which is not in techs.json");
                    }
                def.Techs = techs;
            }
            var faction = o.Str("faction", true);
            if (faction != null)
            {
                if (_db.TryGetFaction(faction, out var f)) def.Faction = f;
                else o.Error($"\"faction\" is \"{faction}\", which is not in factions.json");
            }
            var rival = o.Str("rival", false);
            if (rival != null)
            {
                if (_db.TryGetFaction(rival, out var f)) def.Rival = f;
                else o.Error($"\"rival\" is \"{rival}\", which is not in factions.json");
            }
            var leader = o.Str("rivalLeader", false);
            if (leader != null && rival == null) o.Error("\"rivalLeader\" needs a \"rival\"");
            if (leader != null)
            {
                if (_db.Leader(leader) is { } l) def.RivalLeader = l;
                else o.Error($"\"rivalLeader\" is \"{leader}\", which is not in leaders.json");
            }
            foreach (var stage in stages)
                if (stage.Goal == MissionGoal.Conquer && def.Rival == null) o.Error("a \"conquer\" stage needs a \"rival\" to conquer");
            if (keep || stages.Exists(s => s.Goal == MissionGoal.Reach))
                if (heroId == null) o.Error("a \"reach\" stage needs a \"hero\" to bring there");
            if (stages.Exists(s => s.Goal == MissionGoal.Relic) && heroId == null) o.Error("a \"relic\" stage needs a \"hero\" to bear it");
            _db.Add(def);
            var given = UnitCounts(o, "units", 50);
            _resolve.Add(() =>
            {
                var list = new List<(UnitDef, int)>();
                foreach (var (unit, n) in given)
                {
                    if (!_db.TryGetUnit(unit, out var u)) o.Error($"\"units\" names \"{unit}\", which is not a unit");
                    else if (u.Role is UnitRole.Monster or UnitRole.Boat) o.Error($"\"units\" names \"{unit}\", which is not a unit of the player's");
                    else list.Add((u, n));
                }
                def.Units = list.ToArray();
                if (heroId != null)
                {
                    if (!_db.TryGetUnit(heroId, out var h)) o.Error($"\"hero\" is \"{heroId}\", which is not a unit");
                    else if (!given.Exists(g => g.Unit == heroId)) o.Error($"\"hero\" is \"{heroId}\", which is not one of the \"units\" given");
                    else def.Hero = h;
                }
                foreach (var (force, units, where) in stageUnits)
                {
                    var fl = new List<(UnitDef, int)>();
                    foreach (var (unit, n) in units)
                    {
                        if (!_db.TryGetUnit(unit, out var u)) where.Error($"\"units\" names \"{unit}\", which is not a unit");
                        else if (u.Role != UnitRole.Monster) where.Error($"\"units\" names \"{unit}\", which is not a wild monster (role \"monster\")");
                        else fl.Add((u, n));
                    }
                    force.Units = fl.ToArray();
                }
            });
        }

        private static int EventAt(Obj o)
        {
            if (!o.E.TryGetProperty("event", out var ev) || ev.ValueKind != JsonValueKind.Object) return 0;
            return ev.TryGetProperty("at", out var at) && at.TryGetInt32Safe(out int n) && n >= 0 && n <= MaxSeconds ? n : 0;
        }

        private static int Bearing(Obj o, string key, bool home)
        {
            var text = o.Str(key, false);
            if (text == null) return -1;
            if (home && text == "home") return -1;
            int b = Array.IndexOf(World.SurvivalSystem.BearingNames, text);
            if (b < 0) o.Error($"\"{key}\" is \"{text}\", which is not a bearing ({string.Join(", ", World.SurvivalSystem.BearingNames)}{(home ? ", home" : "")})");
            return b;
        }

        private MissionStageDef? ReadStage(Obj o, List<(MissionForceDef, List<(string, int)>, Obj)> units)
        {
            o.Keys("goal", "text", "building", "unit", "relic", "count", "seconds", "bearing", "distance", "radius", "place", "limit", "reward", "lines", "forces");
            var goal = o.Enum("goal", MissionGoal.Build, required: true);
            var text = o.Str("text", true);
            if (text == null) return null;
            var forces = new List<MissionForceDef>();
            if (o.E.TryGetProperty("forces", out var fv))
            {
                if (fv.ValueKind != JsonValueKind.Array) o.Error("\"forces\" should be a list: [ { \"units\": ... }, ... ]");
                else
                {
                    int n = 0;
                    foreach (var e in fv.EnumerateArray())
                    {
                        n++;
                        if (e.ValueKind != JsonValueKind.Object)
                        {
                            o.Error($"force {n} should be an object");
                            continue;
                        }
                        var f = new Obj(_errors, o.File, "force", $"{o.Where} force {n}", e);
                        f.Keys("units", "bearing", "distance", "along", "delay", "trigger", "target", "text", "lines");
                        int bearing = Bearing(f, "bearing", false);
                        if (bearing < 0 && !f.Has("along")) f.Error("needs a \"bearing\" to come from, or \"along\": how far along the way to the stage's place it waits");
                        if (bearing >= 0 && f.Has("along")) f.Error("has both \"bearing\" and \"along\": it comes from one place");
                        if (f.Has("along") && goal is not (MissionGoal.Reach or MissionGoal.Relic or MissionGoal.Vault))
                            f.Error("\"along\" is for a stage with a place (\"reach\", \"relic\" or \"vault\"), on the way to it");
                        var force = new MissionForceDef
                        {
                            Bearing = bearing,
                            Distance = bearing >= 0 ? f.Int("distance", 10, 400, 60, required: true) : 0,
                            Along = bearing < 0 ? f.Int("along", 5, 95, 50) : 0,
                            Delay = f.Int("delay", 0, MaxSeconds, 0),
                            Trigger = f.Int("trigger", 0, 64, 0),
                            Target = f.Enum("target", MissionTarget.Hall, required: false),
                            Text = f.Str("text", false) ?? "",
                            Lines = Lines(f, "lines"),
                        };
                        var list = UnitCounts(f, "units", 60);
                        if (list.Count == 0) f.Error("needs \"units\": the monsters in it and how many of each, such as { \"bandit\": 6 }");
                        units.Add((force, list, f));
                        forces.Add(force);
                    }
                }
            }
            if (goal == MissionGoal.Defeat && forces.Count == 0) o.Error("a \"defeat\" stage needs \"forces\" to defeat");
            bool placed = goal == MissionGoal.Reach || goal == MissionGoal.Relic && o.Has("bearing");
            int bearingAt = placed ? Bearing(o, "bearing", true) : -1;
            var stage = new MissionStageDef
            {
                Goal = goal,
                Text = text,
                Count = goal is MissionGoal.Build or MissionGoal.Army or MissionGoal.Cities ? o.Int("count", 1, 200, 1)
                    : goal == MissionGoal.Souls ? o.Int("count", 1, 5000, 50, required: true) : 0,
                Seconds = goal == MissionGoal.Hold ? o.Int("seconds", 10, MaxSeconds, 60, required: true) : 0,
                Bearing = bearingAt,
                Distance = placed && bearingAt >= 0 ? o.Int("distance", 10, 400, 60, required: true) : 0,
                Radius = o.Int("radius", 2, 20, 6),
                Place = o.Str("place", false) ?? "",
                Limit = o.Int("limit", 0, MaxSeconds, 0),
                Reward = o.Cost("reward"),
                Lines = Lines(o, "lines"),
                Forces = forces,
            };
            if (goal == MissionGoal.Build)
            {
                var b = o.Str("building", true);
                if (b != null)
                {
                    if (_db.TryGetBuilding(b, out var bd)) stage.Building = bd;
                    else o.Error($"\"building\" is \"{b}\", which is not in buildings.json");
                }
            }
            else if (o.Has("building")) o.Error("\"building\" is only for a \"build\" stage");
            if (o.Str("unit", false) is { } unitId)
            {
                if (goal != MissionGoal.Army) o.Error("\"unit\" is only for an \"army\" stage");
                else _resolve.Add(() =>
                {
                    if (_db.TryGetUnit(unitId, out var u) && u.Role is not (UnitRole.Monster or UnitRole.Boat)) stage.Unit = u;
                    else o.Error($"\"unit\" is \"{unitId}\", which is not a unit of the player's");
                });
            }
            if (goal == MissionGoal.Relic)
            {
                var r = o.Str("relic", true);
                if (r != null)
                {
                    if (_db.TryGetRelic(r, out var rd)) stage.Relic = rd;
                    else o.Error($"\"relic\" is \"{r}\", which is not in relics.json");
                }
            }
            else if (o.Has("relic")) o.Error("\"relic\" is only for a \"relic\" stage");
            return stage;
        }

        private static List<(string Unit, int Count)> UnitCounts(Obj o, string key, int most)
        {
            var counts = new List<(string, int)>();
            if (!o.E.TryGetProperty(key, out var v)) return counts;
            if (v.ValueKind != JsonValueKind.Object)
            {
                o.Error($"\"{key}\" should be units and how many of each, such as {{ \"spearman\": 4 }}");
                return counts;
            }
            foreach (var p in v.EnumerateObject())
            {
                if (!p.Value.TryGetInt32Safe(out int n) || n < 1 || n > most) o.Error($"\"{key}\": {p.Name} should be a whole number from 1 to {most}");
                else if (counts.Exists(c => c.Item1 == p.Name)) o.Error($"\"{key}\" has {p.Name} twice");
                else counts.Add((p.Name, n));
            }
            return counts;
        }

        private static List<MissionLine> Lines(Obj o, string key)
        {
            var lines = new List<MissionLine>();
            if (!o.E.TryGetProperty(key, out var v)) return lines;
            if (v.ValueKind != JsonValueKind.Array)
            {
                o.Error($"\"{key}\" should list lines: [ {{ \"by\": \"...\", \"text\": \"...\" }}, ... ]");
                return lines;
            }
            foreach (var e in v.EnumerateArray())
            {
                if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty("by", out var by) && by.ValueKind == JsonValueKind.String
                    && e.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String && t.GetString() is { Length: > 0 and <= 300 } text
                    && by.GetString() is { Length: > 0 and <= 60 } who)
                {
                    int at = 0;
                    if (e.TryGetProperty("at", out var av) && (!av.TryGetInt32Safe(out at) || at < 0 || at > MaxSeconds))
                    {
                        o.Error($"\"{key}\": a line's \"at\" is the seconds into the stage it is said, from 0 to {MaxSeconds}");
                        at = 0;
                    }
                    lines.Add(new MissionLine(who, text, at));
                }
                else o.Error($"\"{key}\": each line is {{ \"by\": \"who says it\", \"text\": \"what they say, at most 300 characters\" (, \"at\": seconds in) }}");
            }
            return lines;
        }

        private void ReadHeroSkill(Obj o)
        {
            var id = o.Id();
            o.Keys("id", "hero", "level", "kind", "name", "description", "count", "radius", "percent", "below", "seconds", "amount");
            if (id == null) return;
            if (_db.HeroSkill(id) != null)
            {
                o.Error("another hero skill already has this id");
                return;
            }
            var heroId = o.Str("hero", true);
            if (heroId == null) return;
            if (!_db.TryGetUnit(heroId, out var hero) || !hero.Hero)
            {
                o.Error($"\"hero\" is \"{heroId}\", which is not a hero in units.json");
                return;
            }
            var kind = o.Enum("kind", HeroSkillKind.Strikes, required: true);
            // Each kind takes its own numbers.
            string[] own = kind switch
            {
                HeroSkillKind.Strikes => new[] { "count", "radius", "percent" },
                HeroSkillKind.Finisher or HeroSkillKind.Lifesteal => new[] { "percent" },
                HeroSkillKind.SecondWind => new[] { "below", "percent", "seconds" },
                HeroSkillKind.Warcry => new[] { "radius", "amount" },
                HeroSkillKind.Dread => new[] { "amount" },
                _ => new[] { "radius", "percent" },
            };
            foreach (var key in new[] { "count", "radius", "percent", "below", "seconds", "amount" })
            {
                if (o.Has(key) && System.Array.IndexOf(own, key) < 0) o.Error($"\"{key}\" is not for a {SnakeName(kind)} skill");
                if (!o.Has(key) && System.Array.IndexOf(own, key) >= 0 && !(kind == HeroSkillKind.Aura)) o.Error($"a {SnakeName(kind)} skill needs \"{key}\"");
            }
            _db.Add(new HeroSkillDef
            {
                Id = id,
                Hero = hero,
                Level = o.Int("level", 2, HeroSystem.MaxLevel, 2, required: true),
                Kind = kind,
                Name = o.Str("name", true) ?? id,
                Description = o.Str("description", false) ?? "",
                Count = o.Int("count", 0, 8, 0),
                Radius = o.Int("radius", 0, 12, 0),
                Percent = o.Int("percent", 0, 200, 0),
                Below = o.Int("below", 0, 90, 0),
                Ticks = o.Int("seconds", 0, MaxSeconds, 0) * Tps,
                Amount = o.Int("amount", 0, 100, 0),
            });
        }

        private void ReadOmen(Obj o)
        {
            var id = o.Id();
            o.Keys("id", "kind", "name", "lore", "crystal", "grow", "radius", "damage", "beasts", "band", "seconds");
            if (id == null) return;
            foreach (var other in _db.Omens)
                if (other.Id == id)
                {
                    o.Error("another omen already has this id");
                    return;
                }
            var kind = o.Enum("kind", OmenKind.Star, required: true);
            // Each kind takes its own numbers.
            string[] own = kind switch
            {
                OmenKind.Star => new[] { "crystal", "grow", "radius", "damage" },
                OmenKind.Flight => new[] { "beasts", "grow" },
                OmenKind.Refugees => new[] { "band" },
                _ => new[] { "seconds" },
            };
            foreach (var key in new[] { "crystal", "grow", "radius", "damage", "beasts", "band", "seconds" })
                if (o.Has(key) && System.Array.IndexOf(own, key) < 0) o.Error($"\"{key}\" is not for a {kind.ToString().ToLowerInvariant()} omen");
            var def = new OmenDef
            {
                Id = id,
                Kind = kind,
                Name = o.Str("name", true) ?? id,
                Lore = o.Str("lore", false) ?? "",
                Crystal = kind == OmenKind.Star ? o.Int("crystal", 1, 200, 12, required: true) : 0,
                Grow = o.Int("grow", 0, 50, 0),
                Radius = kind == OmenKind.Star ? o.Int("radius", 2, 8, 3) : 0,
                Damage = kind == OmenKind.Star ? o.Int("damage", 0, 1000, 40) : 0,
                Ticks = kind == OmenKind.Eclipse ? o.Int("seconds", 10, 600, 90, required: true) * Tps : 0,
            };
            _db.Add(def);
            var beasts = kind == OmenKind.Flight ? o.Ids("beasts") : new List<string>();
            if (kind == OmenKind.Flight && beasts.Count == 0) o.Error("needs \"beasts\": the monsters that flee, [ \"wolf\", ... ]");
            var band = kind == OmenKind.Refugees ? o.Str("band", true) : null;
            _resolve.Add(() =>
            {
                var list = new List<UnitDef>();
                foreach (var b in beasts)
                {
                    if (!_db.TryGetUnit(b, out var u)) o.Error($"\"beasts\" names \"{b}\", which is not a unit");
                    else if (u.Lair == null || u.Lair.Totem != null) o.Error($"\"beasts\" names \"{b}\", which has no lair of its own to make (a monster with a \"lair\" and no \"totem\")");
                    else list.Add(u);
                }
                def.Beasts = list.ToArray();
                if (band == null) return;
                foreach (var b in _db.Bands)
                    if (b.Id == band)
                    {
                        if (!b.Omen) o.Error($"\"band\" names \"{band}\", which should have \"omen\": true so no camp of theirs is out at the start");
                        def.Band = b;
                        return;
                    }
                o.Error($"\"band\" names \"{band}\", which is not in bands.json");
            });
        }

        private void ReadWorldEvent(Obj o)
        {
            var id = o.Id();
            o.Keys("id", "kind", "name", "hint", "lore", "warn", "seconds", "radius", "damage", "lode", "beast", "count", "percent", "guard", "reward", "offers", "strength");
            if (id == null) return;
            foreach (var other in _db.WorldEvents)
                if (other.Id == id)
                {
                    o.Error("another world event already has this id");
                    return;
                }
            var kind = o.Enum("kind", WorldEventKind.Starfall, required: true);
            string[] own = kind switch
            {
                WorldEventKind.Starfall => new[] { "radius", "damage", "lode" },
                WorldEventKind.Migration => new[] { "beast", "count" },
                WorldEventKind.BloodMoon => new[] { "percent", "guard", "reward" },
                WorldEventKind.Wreck => new[] { "radius", "lode", "count" },
                WorldEventKind.Locusts => new[] { "radius", "count", "strength" },
                _ => new[] { "radius", "offers" },
            };
            foreach (var key in new[] { "radius", "damage", "lode", "beast", "count", "percent", "guard", "reward", "offers", "strength" })
                if (o.Has(key) && System.Array.IndexOf(own, key) < 0) o.Error($"\"{key}\" is not for a {kind.ToString().ToLowerInvariant()} event");
            var lode = kind is WorldEventKind.Starfall or WorldEventKind.Wreck ? o.Cost("lode") : System.Array.Empty<GoodAmount>();
            if (kind == WorldEventKind.Wreck && lode.Length == 0) o.Error("needs a \"lode\": the hoard in the wreck's hold, { \"gold\": 300 }");
            if (kind == WorldEventKind.Starfall)
            foreach (var g in lode)
                if (g.Good is not (Good.Gold or Good.Crystal or Good.IronOre)) o.Error($"\"lode\" has \"{g.Good}\": a star leaves only gold, crystal and iron_ore");
            if (kind == WorldEventKind.Starfall && lode.Length == 0) o.Error("needs a \"lode\": the ore left in the crater, { \"gold\": 40 }");
            var offers = new List<FairOffer>();
            if (kind == WorldEventKind.Fair)
            {
                if (!o.E.TryGetProperty("offers", out var oe) || oe.ValueKind != JsonValueKind.Array || oe.GetArrayLength() == 0)
                    o.Error("needs \"offers\": [ { \"give\": { \"food\": 100 }, \"get\": { \"iron\": 30 }, \"lots\": 3 } ]");
                else
                {
                    int n = 0;
                    foreach (var e in oe.EnumerateArray())
                    {
                        n++;
                        var f = new Obj(_errors, o.File, "offer", $"{o.Where}, offer {n}", e);
                        f.Keys("give", "get", "lots");
                        var give = f.Cost("give");
                        var get = f.Cost("get");
                        if (give.Length != 1 || get.Length != 1) { f.Error("\"give\" and \"get\" are one good each"); continue; }
                        offers.Add(new FairOffer { Give = give[0], Get = get[0], Lots = f.Int("lots", 1, 100, 3) });
                    }
                }
            }
            var def = new WorldEventDef
            {
                Id = id,
                Kind = kind,
                Name = o.Str("name", true) ?? id,
                Hint = o.Str("hint", false) ?? "",
                Lore = o.Str("lore", false) ?? "",
                WarnTicks = o.Int("warn", 10, 600, 60) * Tps,
                Ticks = o.Int("seconds", 10, 1800, 180, required: true) * Tps,
                Radius = kind == WorldEventKind.Starfall ? o.Int("radius", 2, 8, 5) : kind == WorldEventKind.Fair ? o.Int("radius", 4, 32, 10)
                    : kind == WorldEventKind.Wreck ? o.Int("radius", 2, 12, 4) : kind == WorldEventKind.Locusts ? o.Int("radius", 3, 16, 7) : 0,
                Damage = kind == WorldEventKind.Starfall ? o.Int("damage", 0, 1000, 60) : 0,
                Lode = lode,
                Count = kind == WorldEventKind.Migration ? o.Int("count", 1, 60, 12) : kind == WorldEventKind.Wreck ? o.Int("count", 1, 200, 10)
                    : kind == WorldEventKind.Locusts ? o.Int("count", 1, 60, 8) : 0,
                Strength = kind == WorldEventKind.Locusts ? o.Int("strength", 10, 5000, 240) : 0,
                Percent = kind == WorldEventKind.BloodMoon ? o.Int("percent", 0, 300, 50) : 0,
                Guard = kind == WorldEventKind.BloodMoon ? o.Int("guard", 0, 300, 100) : 0,
                Reward = kind == WorldEventKind.BloodMoon ? o.Int("reward", 0, 500, 100) : 0,
                Offers = offers.ToArray(),
            };
            _db.Add(def);
            var beast = kind == WorldEventKind.Migration ? o.Str("beast", true) : null;
            if (beast == null) return;
            _resolve.Add(() =>
            {
                if (!_db.TryGetUnit(beast, out var u)) o.Error($"\"beast\" names \"{beast}\", which is not a unit");
                else if (u.Role != UnitRole.Monster || u.Lair != null || u.Awakening > 0) o.Error($"\"beast\" names \"{beast}\", which should be a monster with no \"lair\" or \"awakening\"");
                else def.Beast = u;
            });
        }

        private void ReadWave(Obj o)
        {
            var id = o.Id();
            o.Keys("id", "name", "units", "boss", "repeat", "reward");
            if (id == null) return;
            foreach (var other in _db.Waves)
                if (other.Id == id)
                {
                    o.Error("another wave already has this id");
                    return;
                }
            var def = new WaveDef
            {
                Id = id,
                Name = o.Str("name", true) ?? id,
                Boss = o.Bool("boss"),
                Repeat = o.Bool("repeat"),
                Reward = o.Cost("reward"),
            };
            _db.Add(def);
            var counts = new List<(string Unit, int Count)>();
            if (!o.E.TryGetProperty("units", out var v) || v.ValueKind != JsonValueKind.Object)
                o.Error("needs \"units\": the monsters in it and how many of each, such as { \"wolf\": 4 }");
            else
                foreach (var p in v.EnumerateObject())
                {
                    if (!p.Value.TryGetInt32Safe(out int n) || n < 1 || n > 100)
                        o.Error($"\"units\": {p.Name} should be a whole number from 1 to 100");
                    else if (counts.Exists(c => c.Unit == p.Name)) o.Error($"\"units\" has {p.Name} twice");
                    else counts.Add((p.Name, n));
                }
            if (counts.Count == 0) return;
            _resolve.Add(() =>
            {
                var list = new List<(UnitDef, int)>();
                foreach (var (unit, n) in counts)
                {
                    if (!_db.TryGetUnit(unit, out var u)) o.Error($"\"units\" names \"{unit}\", which is not a unit");
                    else if (u.Role != UnitRole.Monster) o.Error($"\"units\" names \"{unit}\", which is not a wild monster (role \"monster\")");
                    else list.Add((u, n));
                }
                def.Units = list.ToArray();
            });
        }

        private void ReadSurvivalBoon(Obj o)
        {
            var id = o.Id();
            o.Keys("id", "name", "text", "icon", "kind", "rare", "once", "percent", "reward", "damage", "radius", "every", "count", "unit");
            if (id == null) return;
            if (_db.SurvivalBoon(id) != null)
            {
                o.Error("another survival boon already has this id");
                return;
            }
            var kind = o.Enum("kind", SurvivalBoonKind.Bounty, required: true);
            bool pct = kind is SurvivalBoonKind.Bounty or SurvivalBoonKind.Bulwark or SurvivalBoonKind.BloodOath or SurvivalBoonKind.Headsman
                or SurvivalBoonKind.Greed or SurvivalBoonKind.Respite;
            bool blast = kind is SurvivalBoonKind.Burst or SurvivalBoonKind.Storm;
            bool count = kind is SurvivalBoonKind.Grave or SurvivalBoonKind.Turncoat or SurvivalBoonKind.Muster;
            var def = new SurvivalBoonDef
            {
                Id = id,
                Name = o.Str("name", true) ?? id,
                Text = o.Str("text", true) ?? "",
                Icon = o.Str("icon", false) ?? "",
                Kind = kind,
                Rare = o.Bool("rare"),
                Once = o.Bool("once"),
                Percent = pct ? o.Int("percent", 1, 500, 0, required: true) : 0,
                Reward = kind == SurvivalBoonKind.Greed ? o.Int("reward", 0, 1000, 0, required: true) : 0,
                Damage = blast ? o.Int("damage", 1, 2000, 0, required: true) : 0,
                Radius = blast ? o.Int("radius", 0, 12, 0, required: true) : 0,
                Every = kind is SurvivalBoonKind.Storm or SurvivalBoonKind.Grave ? o.Int("every", 1, 600, 0, required: true) : 0,
                Count = count ? o.Int("count", 1, 60, 0, required: true) : 0,
            };
            if (!pct && o.E.TryGetProperty("percent", out _)) o.Error($"\"percent\" is not for a {o.Str("kind", false)} boon");
            _db.Add(def);
            var unit = kind is SurvivalBoonKind.Grave or SurvivalBoonKind.Muster ? o.Str("unit", true) : null;
            if (unit == null) return;
            _resolve.Add(() =>
            {
                if (!_db.TryGetUnit(unit, out var u)) o.Error($"\"unit\" names \"{unit}\", which is not a unit");
                else if (u.Role is UnitRole.Boat or UnitRole.Worker) o.Error($"\"unit\" names \"{unit}\", which is not a fighting unit");
                else def.Unit = u;
            });
        }

        private void ReadWaveTwist(Obj o)
        {
            var id = o.Id();
            o.Keys("id", "name", "text", "kind", "from", "percent", "units");
            if (id == null) return;
            foreach (var other in _db.WaveTwists)
                if (other.Id == id)
                {
                    o.Error("another wave twist already has this id");
                    return;
                }
            var kind = o.Enum("kind", WaveTwistKind.Pincer, required: true);
            var def = new WaveTwistDef
            {
                Id = id,
                Name = o.Str("name", true) ?? id,
                Text = o.Str("text", true) ?? "",
                Kind = kind,
                From = o.Int("from", 1, 100, 3),
                Percent = kind is WaveTwistKind.Ironhide or WaveTwistKind.Frenzied or WaveTwistKind.Laden ? o.Int("percent", 1, 300, 0, required: true) : 0,
            };
            _db.Add(def);
            if (kind != WaveTwistKind.Join) return;
            var given = UnitCounts(o, "units", 20);
            if (given.Count == 0) o.Error("a \"join\" twist needs \"units\": the monsters that come with the wave");
            _resolve.Add(() =>
            {
                var list = new List<(UnitDef, int)>();
                foreach (var (unit, n) in given)
                {
                    if (!_db.TryGetUnit(unit, out var u)) o.Error($"\"units\" names \"{unit}\", which is not a unit");
                    else if (u.Role != UnitRole.Monster) o.Error($"\"units\" names \"{unit}\", which is not a wild monster (role \"monster\")");
                    else list.Add((u, n));
                }
                def.Units = list.ToArray();
            });
        }

        private void ReadCityState(Obj o)
        {
            var id = o.Id();
            o.Keys("id", "name", "description", "totem", "guards", "tribute", "trade", "mercenaries", "heal", "lair", "wall", "roof", "ground", "deep", "crossing", "toll", "watch", "biome", "coast", "fishing", "orders");
            if (id == null) return;
            if (_db.TryGetCityState(id, out _))
            {
                o.Error("another city-state already has this id");
                return;
            }
            var totem = Part(o, "totem", "{ \"building\": \"goblin_totem\", \"respawn\": 5 }");
            totem?.Keys("building", "respawn");
            var guards = Part(o, "guards", "{ \"units\": [\"goblin_cutthroat\"], \"reach\": 4, \"refill\": 45 }");
            guards?.Keys("units", "reach", "refill");
            var tribute = Part(o, "tribute", "{ \"caravan\": \"caravan\", \"good\": \"iron\", \"amount\": 15, \"every\": 60 }");
            tribute?.Keys("caravan", "good", "amount", "every");
            var trade = Part(o, "trade", "{ \"buys\": \"food\", \"load\": 20, \"sells\": \"iron\", \"price\": 5, \"holderBonus\": 50 }");
            trade?.Keys("buys", "load", "sells", "price", "holderBonus");
            var mercenaries = Part(o, "mercenaries", "{ \"pool\": 6, \"refill\": 30 }");
            mercenaries?.Keys("pool", "refill");
            var heal = Part(o, "heal", "{ \"range\": 6 }");
            heal?.Keys("range");
            var toll = Part(o, "toll", "{ \"gold\": 2, \"feud\": 60 }");
            toll?.Keys("gold", "feud");
            var watch = Part(o, "watch", "{ \"range\": 40 }");
            watch?.Keys("range");
            var fishing = Part(o, "fishing", "{ \"bonus\": 50 }");
            fishing?.Keys("bonus");
            var buys = trade?.Enum("buys", Good.Food, required: false) ?? Good.Food;
            var sells = trade?.Enum("sells", Good.Iron, required: false) ?? Good.Iron;
            if (buys == sells) trade!.Error($"buys and sells the same good ({SnakeName(buys)})");
            var orders = Part(o, "orders", "{ \"every\": 240, \"time\": 150, \"wants\": [ { \"good\": \"planks\", \"amount\": 40, \"gold\": 50 } ] }");
            orders?.Keys("every", "time", "wants");
            var wants = new List<TownWant>();
            if (orders != null)
            {
                if (!orders.E.TryGetProperty("wants", out var list) || list.ValueKind != JsonValueKind.Array)
                    orders.Error("needs \"wants\": a list of orders: [ { \"good\": \"planks\", \"amount\": 40, \"gold\": 50 }, ... ]");
                else
                {
                    int n = 0;
                    foreach (var e in list.EnumerateArray())
                    {
                        n++;
                        var w = new Obj(_errors, orders.File, "want", $"{orders.Where}, want {n}", e);
                        if (e.ValueKind != JsonValueKind.Object)
                        {
                            w.Error("should be an object: { \"good\": \"planks\", \"amount\": 40, \"gold\": 50 }");
                            continue;
                        }
                        w.Keys("good", "amount", "gold");
                        var good = w.Enum("good", Good.Planks, required: true);
                        if (good == buys || good == sells || good == Good.Gold)
                            w.Error($"\"good\" is {SnakeName(good)}: an order cannot be for gold or for the good the town buys or sells");
                        wants.Add(new TownWant(good, w.Int("amount", 1, 10000, 40, required: true), w.Int("gold", 1, 10000, 50, required: true)));
                    }
                }
            }
            var def = new CityStateDef
            {
                Id = id,
                Name = o.Str("name", true) ?? id,
                Description = o.Str("description", false) ?? "",
                TotemRespawnTicks = (totem?.Int("respawn", 0, MaxSeconds, 5) ?? 5) * Tps,
                GuardReach = guards?.Int("reach", 0, 64, 4) ?? 4,
                GuardRefillTicks = (guards?.Int("refill", 1, MaxSeconds, 45) ?? 45) * Tps,
                TributeGood = tribute?.Enum("good", Good.Iron, required: false) ?? Good.Iron,
                TributeAmount = tribute?.Int("amount", 0, 10000, 15) ?? 0,
                TributeTicks = (tribute?.Int("every", 1, MaxSeconds, 60) ?? 60) * Tps,
                Buys = buys,
                Load = trade?.Int("load", 1, 1000, 20) ?? 20,
                Sells = sells,
                Price = trade?.Int("price", 0, 10000, 5) ?? 5,
                HolderBonus = trade?.Int("holderBonus", 0, 1000, 50) ?? 50,
                Pool = mercenaries?.Int("pool", 0, 100, 6) ?? 6,
                RefillTicks = (mercenaries?.Int("refill", 1, MaxSeconds, 30) ?? 30) * Tps,
                HealRange = heal?.Int("range", 0, 64, 6) ?? -1,
                Wall = o.Material("wall", BlockType.Planks),
                Roof = o.Material("roof", BlockType.Thatch),
                Ground = o.Ground("ground"),
                Deep = o.Bool("deep"),
                Crossing = o.Bool("crossing"),
                TollGold = toll?.Int("gold", 1, 1000, 2) ?? 0,
                FeudTicks = (toll?.Int("feud", 0, MaxSeconds, 60) ?? 60) * Tps,
                WatchRange = watch?.Int("range", 1, 256, 40) ?? 0,
                Biome = o.Has("biome") ? o.Enum("biome", World.Biome.Grassland, required: true) : null,
                Coast = o.Bool("coast"),
                FishingBonus = fishing?.Int("bonus", 0, 1000, 50) ?? 0,
                Wants = wants.ToArray(),
                OrderEveryTicks = (orders?.Int("every", 1, MaxSeconds, 240) ?? 240) * Tps,
                OrderTicks = (orders?.Int("time", 1, MaxSeconds, 150) ?? 150) * Tps,
            };
            if (def.Coast && (def.Deep || def.Crossing || def.Biome != null)) o.Error("a town on the coast (\"coast\") cannot be in the deep caves, at a crossing or keep to a biome");
            if (def.Biome != null && (def.Deep || def.Crossing)) o.Error("a town in the deep caves or at a crossing cannot keep to a biome (\"biome\")");
            if (def.Crossing && def.Deep) o.Error("a town in the deep caves cannot be a crossing (\"deep\" and \"crossing\" are both true)");
            var totemId = totem?.Str("building", true);
            var guardIds = guards?.Ids("units") ?? new List<string>();
            var caravanId = tribute?.Str("caravan", true);
            _resolve.Add(() =>
            {
                if (totemId != null)
                {
                    if (!_db.TryGetBuilding(totemId, out var t)) totem!.Error($"\"building\" is \"{totemId}\", which is not a building");
                    else if (t.Kind != BuildingKind.Totem) totem!.Error($"\"building\" is \"{totemId}\", which is not of kind totem");
                    else def.Totem = t;
                }
                var list = new List<UnitDef>();
                foreach (var g in guardIds)
                {
                    if (!_db.TryGetUnit(g, out var u)) guards!.Error($"\"units\" names \"{g}\", which is not a unit");
                    else if (!u.CanAttack || u.IsTrader) guards!.Error($"\"units\" names \"{g}\", which cannot fight");
                    else list.Add(u);
                }
                def.Guards = list.ToArray();
                if (caravanId != null)
                {
                    if (!_db.TryGetUnit(caravanId, out var c)) tribute!.Error($"\"caravan\" is \"{caravanId}\", which is not a unit");
                    else if (!c.IsTrader) tribute!.Error($"\"caravan\" is \"{caravanId}\", which is not a trader");
                    else def.TributeCaravan = c;
                }
            });
            _db.Add(def);
            var lair = o.Str("lair", false);
            if (lair == null) return;
            _resolve.Add(() =>
            {
                if (!_db.TryGetUnit(lair, out var monster)) o.Error($"\"lair\" is \"{lair}\", which is not a unit");
                else if (monster.Lair == null) o.Error($"\"lair\" is \"{lair}\", which keeps no lair (see \"lair\" in units.json)");
                else def.Lair = monster;
            });
        }

        /// <summary>An optional object inside <paramref name="o"/>, or null if it is not given (or is not an object, reported).</summary>
        private Obj? Part(Obj o, string key, string example)
        {
            if (!o.E.TryGetProperty(key, out var e)) return null;
            var part = new Obj(_errors, o.File, key, $"{o.Where}, {key}", e);
            if (e.ValueKind == JsonValueKind.Object) return part;
            part.Error($"should be an object: {example}");
            return null;
        }

        /// <summary>
        /// The role table: the multiplier for attacks a role is strong against, the one for attacks on
        /// buildings, how fast units out of the fight heal, and a row per role saying what it is strong and
        /// weak against.
        /// </summary>
        private void ReadRoles(string file)
        {
            if (Parse(file) is not { } doc) return;
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                _errors.Add($"{file}: should be an object: {{ \"strong\": 2, \"structures\": 0.25, \"roles\": [ ... ] }}");
                return;
            }
            var table = new Obj(_errors, file, "table", "the table", doc.RootElement);
            table.Keys("strong", "structures", "thick", "recovery", "bleeding", "shieldWall", "molt", "smoke", "boilingOil", "caltrops", "fieldWorks", "shadowStep", "glamour", "fairyPaths", "sabotage", "climb", "cutRoads", "plague", "darkness", "curse", "slumber", "ward", "caveIn", "march", "roles");
            var combat = _db.Combat;
            combat.Strong = table.Decimal("strong", Fix64.One, Fix64.FromInt(10), Fix64.FromInt(2));
            combat.Structures = table.Decimal("structures", Fix64.Zero, Fix64.One, Fix64.FromRatio(1, 4));
            combat.Thick = table.Decimal("thick", Fix64.Zero, Fix64.One, Fix64.One, required: false);
            if (Part(table, "recovery", "{ \"after\": 10, \"percent\": 0.25, \"homePercent\": 2, \"homeRange\": 12 }") is { } recovery)
            {
                recovery.Keys("after", "percent", "homePercent", "homeRange");
                combat.RecoveryDelayTicks = recovery.Int("after", 0, MaxSeconds, 10) * Tps;
                combat.RecoveryPercent = recovery.Decimal("percent", Fix64.Zero, Fix64.FromInt(100), Fix64.FromRatio(1, 4), required: false);
                combat.HomeRecoveryPercent = recovery.Decimal("homePercent", Fix64.Zero, Fix64.FromInt(100), Fix64.FromInt(2), required: false);
                combat.HomeRange = recovery.Int("homeRange", 0, 512, 12);
            }
            if (Part(table, "bleeding", "{ \"share\": 40, \"rate\": 1, \"kills\": true, \"bloodDays\": 1 }") is { } bleeding)
            {
                bleeding.Keys("share", "rate", "kills", "bloodDays");
                combat.BleedShare = bleeding.Int("share", 0, 1000, 40);
                combat.BleedRate = bleeding.Int("rate", 1, 100, 1);
                combat.BleedKills = !bleeding.Has("kills") || bleeding.Bool("kills");
                combat.BloodDays = bleeding.Decimal("bloodDays", Fix64.FromRatio(1, 20), Fix64.FromInt(30), Fix64.One, required: false);
            }
            if (Part(table, "shieldWall", "{ \"front\": 25, \"charge\": 25, \"repel\": 100, \"stagger\": 2, \"drop\": 1, \"cover\": 1.5 }") is { } wall)
            {
                wall.Keys("front", "charge", "repel", "stagger", "drop", "cover");
                combat.Wall = new ShieldWallRules
                {
                    Front = wall.Int("front", 0, 100, 25),
                    Charge = wall.Int("charge", 0, 100, 25),
                    Repel = wall.Int("repel", 0, 1000, 100),
                    StaggerTicks = (wall.Decimal("stagger", Fix64.Zero, Fix64.FromInt(60), Fix64.FromInt(2), required: false) * Tps).RoundToInt(),
                    DropTicks = (wall.Decimal("drop", Fix64.Zero, Fix64.FromInt(60), Fix64.One, required: false) * Tps).RoundToInt(),
                    Cover = wall.Decimal("cover", Fix64.Zero, Fix64.FromInt(8), Fix64.FromRatio(3, 2), required: false),
                };
            }
            if (Part(table, "molt", "{ \"below\": 25, \"time\": 15, \"soft\": 30, \"pace\": 60, \"tender\": 150 }") is { } molt)
            {
                molt.Keys("below", "time", "soft", "pace", "tender");
                combat.Molt = new MoltRules
                {
                    Below = molt.Int("below", 1, 100, 25),
                    Ticks = (molt.Decimal("time", Fix64.One, Fix64.FromInt(300), Fix64.FromInt(15), required: false) * Tps).RoundToInt(),
                    SoftTicks = (molt.Decimal("soft", Fix64.Zero, Fix64.FromInt(600), Fix64.FromInt(30), required: false) * Tps).RoundToInt(),
                    Pace = molt.Int("pace", 1, 100, 60),
                    Tender = molt.Int("tender", 100, 1000, 150),
                };
            }
            if (Part(table, "smoke", "{ \"radius\": 3, \"height\": 2, \"time\": 8, \"wait\": 45 }") is { } smoke)
            {
                smoke.Keys("radius", "height", "time", "wait");
                combat.Smoke = new SmokeRules
                {
                    Radius = smoke.Int("radius", 1, 16, 3),
                    Height = smoke.Int("height", 0, 8, 2),
                    Ticks = (smoke.Decimal("time", Fix64.One, Fix64.FromInt(120), Fix64.FromInt(8), required: false) * Tps).RoundToInt(),
                    WaitTicks = (smoke.Decimal("wait", Fix64.Zero, Fix64.FromInt(600), Fix64.FromInt(45), required: false) * Tps).RoundToInt(),
                };
            }
            if (Part(table, "march", "{ \"time\": 20, \"speed\": 50, \"winded\": 20, \"pace\": 70, \"blow\": 75, \"wait\": 90 }") is { } march)
            {
                march.Keys("time", "speed", "winded", "pace", "blow", "wait");
                combat.March = new MarchRules
                {
                    Ticks = (march.Decimal("time", Fix64.One, Fix64.FromInt(120), Fix64.FromInt(20), required: false) * Tps).RoundToInt(),
                    Speed = march.Int("speed", 1, 200, 50),
                    WindedTicks = (march.Decimal("winded", Fix64.Zero, Fix64.FromInt(120), Fix64.FromInt(20), required: false) * Tps).RoundToInt(),
                    Pace = march.Int("pace", 1, 100, 70),
                    Blow = march.Int("blow", 1, 100, 75),
                    WaitTicks = (march.Decimal("wait", Fix64.Zero, Fix64.FromInt(600), Fix64.FromInt(90), required: false) * Tps).RoundToInt(),
                };
                if (combat.March.WaitTicks < combat.March.Ticks + combat.March.WindedTicks)
                    march.Error("\"wait\" should be at least \"time\" and \"winded\" together: a unit cannot march again before it has its breath back");
            }
            if (Part(table, "boilingOil", "{ \"reach\": 2, \"radius\": 1, \"least\": 2, \"wood\": 4, \"windup\": 1, \"scald\": 18, \"burn\": 7, \"time\": 6, \"machines\": 300, \"wait\": 20 }") is { } oil)
            {
                oil.Keys("reach", "radius", "least", "wood", "windup", "scald", "burn", "time", "machines", "wait");
                combat.Oil = new OilRules
                {
                    Reach = oil.Int("reach", 0, 6, 2),
                    Radius = oil.Int("radius", 0, 4, 1),
                    Least = oil.Int("least", 1, 50, 2),
                    Wood = oil.Int("wood", 0, 100, 4),
                    WindupTicks = Math.Max(1, (oil.Decimal("windup", Fix64.Zero, Fix64.FromInt(10), Fix64.One, required: false) * Tps).RoundToInt()),
                    Scald = oil.Int("scald", 0, 500, 18),
                    Burn = oil.Int("burn", 0, 200, 7),
                    Ticks = (oil.Decimal("time", Fix64.Zero, Fix64.FromInt(60), Fix64.FromInt(6), required: false) * Tps).RoundToInt(),
                    Machines = oil.Int("machines", 0, 1000, 300),
                    WaitTicks = (oil.Decimal("wait", Fix64.One, Fix64.FromInt(600), Fix64.FromInt(20), required: false) * Tps).RoundToInt(),
                };
            }
            if (Part(table, "caltrops", "{ \"radius\": 2, \"height\": 1, \"time\": 60, \"damage\": 3, \"pace\": 50, \"hobble\": 4, \"wait\": 40 }") is { } caltrops)
            {
                caltrops.Keys("radius", "height", "time", "damage", "pace", "hobble", "wait");
                combat.Caltrops = new CaltropRules
                {
                    Radius = caltrops.Int("radius", 1, 8, 2),
                    Height = caltrops.Int("height", 0, 4, 1),
                    Ticks = (caltrops.Decimal("time", Fix64.One, Fix64.FromInt(600), Fix64.FromInt(60), required: false) * Tps).RoundToInt(),
                    Damage = caltrops.Int("damage", 0, 100, 3),
                    Pace = caltrops.Int("pace", 1, 100, 50),
                    HobbleTicks = (caltrops.Decimal("hobble", Fix64.Zero, Fix64.FromInt(60), Fix64.FromInt(4), required: false) * Tps).RoundToInt(),
                    WaitTicks = (caltrops.Decimal("wait", Fix64.Zero, Fix64.FromInt(600), Fix64.FromInt(40), required: false) * Tps).RoundToInt(),
                };
            }
            if (Part(table, "fieldWorks", "{ \"stakes\": 6, \"trench\": 10, \"barricade\": 8, \"camp\": 12, \"last\": 240, \"most\": 32, \"hp\": 30, \"stakeDamage\": 12, \"stakePace\": 20, \"stakeHobble\": 2, \"stakeFootPace\": 60, \"stakeWear\": 8, \"trenchCover\": 40, \"trenchPace\": 55, \"barricadeCover\": 30, \"barricadeGuard\": 15, \"barricadePace\": 45, \"campRadius\": 4 }") is { } works)
            {
                works.Keys("stakes", "trench", "barricade", "camp", "last", "most", "hp", "stakeDamage", "stakePace", "stakeHobble", "stakeFootPace", "stakeWear",
                    "trenchCover", "trenchPace", "barricadeCover", "barricadeGuard", "barricadePace", "campRadius");
                int Secs(string key, int fallback, int most = 600) =>
                    (works.Decimal(key, Fix64.One, Fix64.FromInt(most), Fix64.FromInt(fallback), required: false) * Tps).RoundToInt();
                combat.FieldWorks = new FieldWorkRules
                {
                    StakesTicks = Secs("stakes", 6, 120),
                    TrenchTicks = Secs("trench", 10, 120),
                    BarricadeTicks = Secs("barricade", 8, 120),
                    CampTicks = Secs("camp", 12, 120),
                    LastTicks = Secs("last", 240, 3600),
                    Most = works.Int("most", 1, 500, 32),
                    Hp = works.Int("hp", 1, 1000, 30),
                    StakeDamage = works.Int("stakeDamage", 0, 200, 12),
                    StakePace = works.Int("stakePace", 1, 100, 20),
                    StakeHobbleTicks = Secs("stakeHobble", 2, 30),
                    StakeFootPace = works.Int("stakeFootPace", 1, 100, 60),
                    StakeWear = works.Int("stakeWear", 0, 1000, 8),
                    TrenchCover = works.Int("trenchCover", 0, 95, 40),
                    TrenchPace = works.Int("trenchPace", 1, 100, 55),
                    BarricadeCover = works.Int("barricadeCover", 0, 95, 30),
                    BarricadeGuard = works.Int("barricadeGuard", 0, 95, 15),
                    BarricadePace = works.Int("barricadePace", 1, 100, 45),
                    CampRadius = works.Int("campRadius", 1, 12, 4),
                };
            }
            if (Part(table, "shadowStep", "{ \"range\": 80, \"gather\": 5, \"carry\": 8, \"spread\": 3, \"mana\": 30, \"wait\": 90 }") is { } step)
            {
                step.Keys("range", "gather", "carry", "spread", "mana", "wait");
                combat.ShadowStep = new ShadowStepRules
                {
                    Range = step.Int("range", 1, 1000, 80),
                    Gather = step.Int("gather", 0, 32, 5),
                    Carry = step.Int("carry", 1, 64, 8),
                    Spread = step.Int("spread", 1, 16, 3),
                    Mana = step.Int("mana", 0, 1000, 30),
                    WaitTicks = (step.Decimal("wait", Fix64.Zero, Fix64.FromInt(3600), Fix64.FromInt(90), required: false) * Tps).RoundToInt(),
                };
            }
            if (Part(table, "glamour", "{ \"count\": 3, \"unit\": \"sprite\", \"spread\": 2, \"time\": 20, \"mana\": 15, \"wait\": 40 }") is { } glam)
            {
                glam.Keys("count", "unit", "spread", "time", "mana", "wait");
                var glamUnit = glam.Str("unit", false) ?? "sprite";
                if (!_db.TryGetUnit(glamUnit, out _)) glam.Error($"\"unit\" is \"{glamUnit}\", which is not a unit");
                combat.Glamour = new GlamourRules
                {
                    Count = glam.Int("count", 1, 16, 3),
                    Unit = glamUnit,
                    Spread = glam.Int("spread", 1, 8, 2),
                    Ticks = (glam.Decimal("time", Fix64.One, Fix64.FromInt(600), Fix64.FromInt(20), required: false) * Tps).RoundToInt(),
                    Mana = glam.Int("mana", 0, 1000, 15),
                    WaitTicks = (glam.Decimal("wait", Fix64.Zero, Fix64.FromInt(3600), Fix64.FromInt(40), required: false) * Tps).RoundToInt(),
                };
            }
            if (Part(table, "darkness", "{ \"range\": 10, \"radius\": 4, \"height\": 2, \"time\": 12, \"sight\": 2, \"mana\": 20, \"wait\": 60 }") is { } dark)
            {
                dark.Keys("range", "radius", "height", "time", "sight", "mana", "wait");
                combat.Darkness = new DarknessRules
                {
                    Range = dark.Int("range", 1, 100, 10),
                    Radius = dark.Int("radius", 1, 16, 4),
                    Height = dark.Int("height", 0, 8, 2),
                    Ticks = (dark.Decimal("time", Fix64.One, Fix64.FromInt(600), Fix64.FromInt(12), required: false) * Tps).RoundToInt(),
                    Sight = dark.Int("sight", 0, 16, 2),
                    Mana = dark.Int("mana", 0, 1000, 20),
                    WaitTicks = (dark.Decimal("wait", Fix64.Zero, Fix64.FromInt(3600), Fix64.FromInt(60), required: false) * Tps).RoundToInt(),
                };
            }
            if (Part(table, "curse", "{ \"range\": 10, \"time\": 30, \"more\": 50, \"mana\": 25, \"wait\": 60 }") is { } curse)
            {
                curse.Keys("range", "time", "more", "mana", "wait");
                combat.Curse = new CurseRules
                {
                    Range = curse.Int("range", 1, 100, 10),
                    Ticks = (curse.Decimal("time", Fix64.One, Fix64.FromInt(600), Fix64.FromInt(30), required: false) * Tps).RoundToInt(),
                    More = curse.Int("more", 0, 400, 50),
                    Mana = curse.Int("mana", 0, 1000, 25),
                    WaitTicks = (curse.Decimal("wait", Fix64.Zero, Fix64.FromInt(3600), Fix64.FromInt(60), required: false) * Tps).RoundToInt(),
                };
            }
            if (Part(table, "slumber", "{ \"range\": 10, \"radius\": 3, \"height\": 2, \"time\": 10, \"most\": 12, \"mana\": 30, \"wait\": 60 }") is { } sleep)
            {
                sleep.Keys("range", "radius", "height", "time", "most", "mana", "wait");
                combat.Slumber = new SlumberRules
                {
                    Range = sleep.Int("range", 1, 100, 10),
                    Radius = sleep.Int("radius", 0, 32, 3),
                    Height = sleep.Int("height", 0, 32, 2),
                    Ticks = (sleep.Decimal("time", Fix64.One, Fix64.FromInt(600), Fix64.FromInt(10), required: false) * Tps).RoundToInt(),
                    Most = sleep.Int("most", 1, 1000, 12),
                    Mana = sleep.Int("mana", 0, 1000, 30),
                    WaitTicks = (sleep.Decimal("wait", Fix64.Zero, Fix64.FromInt(3600), Fix64.FromInt(60), required: false) * Tps).RoundToInt(),
                };
            }
            if (Part(table, "ward", "{ \"range\": 8, \"radius\": 3, \"height\": 2, \"time\": 15, \"cut\": 35, \"mana\": 25, \"wait\": 50 }") is { } ward)
            {
                ward.Keys("range", "radius", "height", "time", "cut", "mana", "wait");
                combat.Ward = new WardRules
                {
                    Range = ward.Int("range", 1, 100, 8),
                    Radius = ward.Int("radius", 1, 16, 3),
                    Height = ward.Int("height", 0, 8, 2),
                    Ticks = (ward.Decimal("time", Fix64.One, Fix64.FromInt(600), Fix64.FromInt(15), required: false) * Tps).RoundToInt(),
                    Cut = ward.Int("cut", 0, 90, 35),
                    Mana = ward.Int("mana", 0, 1000, 25),
                    WaitTicks = (ward.Decimal("wait", Fix64.Zero, Fix64.FromInt(3600), Fix64.FromInt(50), required: false) * Tps).RoundToInt(),
                };
            }
            if (Part(table, "caveIn", "{ \"range\": 8, \"radius\": 2, \"reach\": 4, \"depth\": 2, \"wait\": 60 }") is { } cave)
            {
                cave.Keys("range", "radius", "reach", "depth", "wait");
                combat.CaveIn = new CaveInRules
                {
                    Range = cave.Int("range", 1, 100, 8),
                    Radius = cave.Int("radius", 0, 8, 2),
                    Reach = cave.Int("reach", 2, 16, 4),
                    Depth = cave.Int("depth", 1, 8, 2),
                    WaitTicks = (cave.Decimal("wait", Fix64.Zero, Fix64.FromInt(3600), Fix64.FromInt(60), required: false) * Tps).RoundToInt(),
                };
            }
            if (Part(table, "fairyPaths", "{ \"gather\": 3, \"carry\": 12, \"spread\": 3, \"mana\": 2, \"wait\": 30 }") is { } paths)
            {
                paths.Keys("gather", "carry", "spread", "mana", "wait");
                combat.FairyPaths = new FairyPathRules
                {
                    Gather = paths.Int("gather", 1, 16, 3),
                    Carry = paths.Int("carry", 1, 64, 12),
                    Spread = paths.Int("spread", 1, 8, 3),
                    Mana = paths.Int("mana", 0, 1000, 2),
                    WaitTicks = (paths.Decimal("wait", Fix64.Zero, Fix64.FromInt(3600), Fix64.FromInt(30), required: false) * Tps).RoundToInt(),
                };
            }
            if (Part(table, "sabotage", "{ \"time\": 6, \"guard\": 3, \"stall\": 45, \"spoil\": 25, \"wait\": 60 }") is { } sab)
            {
                sab.Keys("time", "guard", "stall", "spoil", "wait");
                combat.Sabotage = new SabotageRules
                {
                    Ticks = (sab.Decimal("time", Fix64.Zero, Fix64.FromInt(120), Fix64.FromInt(6), required: false) * Tps).RoundToInt(),
                    Guard = sab.Int("guard", 0, 32, 3),
                    StallTicks = (sab.Decimal("stall", Fix64.One, Fix64.FromInt(3600), Fix64.FromInt(45), required: false) * Tps).RoundToInt(),
                    Spoil = sab.Int("spoil", 0, 100, 25),
                    WaitTicks = (sab.Decimal("wait", Fix64.Zero, Fix64.FromInt(3600), Fix64.FromInt(60), required: false) * Tps).RoundToInt(),
                };
            }
            if (Part(table, "climb", "{ \"time\": 1, \"height\": 10, \"reach\": 2 }") is { } climb)
            {
                climb.Keys("time", "height", "reach");
                combat.Climb = new ClimbRules
                {
                    TicksPerLevel = Math.Max(1, (climb.Decimal("time", Fix64.Zero, Fix64.FromInt(60), Fix64.One, required: false) * Tps).RoundToInt()),
                    Height = climb.Int("height", 2, 32, 10),
                    Reach = climb.Int("reach", 0, 8, 2),
                };
            }
            if (Part(table, "cutRoads", "{ \"time\": 5, \"radius\": 2, \"guard\": 3, \"wait\": 30 }") is { } cut)
            {
                cut.Keys("time", "radius", "guard", "wait");
                combat.CutRoads = new CutRoadRules
                {
                    Ticks = Math.Max(1, (cut.Decimal("time", Fix64.Zero, Fix64.FromInt(120), Fix64.FromInt(5), required: false) * Tps).RoundToInt()),
                    Radius = cut.Int("radius", 0, 8, 2),
                    Guard = cut.Int("guard", 0, 32, 3),
                    WaitTicks = (cut.Decimal("wait", Fix64.Zero, Fix64.FromInt(3600), Fix64.FromInt(30), required: false) * Tps).RoundToInt(),
                };
            }
            if (Part(table, "plague", "{ \"time\": 24, \"damage\": 1, \"spread\": 2, \"every\": 4, \"immune\": 60 }") is { } plague)
            {
                plague.Keys("time", "damage", "spread", "every", "immune");
                combat.Plague = new PlagueRules
                {
                    Ticks = (plague.Decimal("time", Fix64.One, Fix64.FromInt(600), Fix64.FromInt(24), required: false) * Tps).RoundToInt(),
                    Damage = plague.Int("damage", 0, 100, 1),
                    Spread = plague.Int("spread", 0, 16, 2),
                    EveryTicks = Math.Max(1, (plague.Decimal("every", Fix64.Zero, Fix64.FromInt(600), Fix64.FromInt(4), required: false) * Tps).RoundToInt()),
                    ImmuneTicks = (plague.Decimal("immune", Fix64.Zero, Fix64.FromInt(3600), Fix64.FromInt(60), required: false) * Tps).RoundToInt(),
                };
            }
            if (!doc.RootElement.TryGetProperty("roles", out var list) || list.ValueKind != JsonValueKind.Array)
            {
                table.Error("needs \"roles\": a list of rows: [ { \"role\": ... }, ... ]");
                return;
            }
            var seen = new bool[CombatRules.RoleCount];
            int n = 0;
            foreach (var e in list.EnumerateArray())
            {
                n++;
                var row = new Obj(_errors, file, "role", $"role {n}", e);
                if (e.ValueKind != JsonValueKind.Object)
                {
                    row.Error("should be an object: { \"role\": ... }");
                    continue;
                }
                var name = row.Str("role", true);
                if (name == null) continue;
                if (!TryEnum<UnitRole>(name, out var role))
                {
                    row.Error($"\"role\" is \"{name}\", which is not one of: {Names<UnitRole>()}");
                    continue;
                }
                var o = new Obj(_errors, file, "role", $"role '{name}'", e);
                o.Keys("role", "job", "strongAgainst", "weakAgainst");
                if (seen[(int)role])
                {
                    o.Error("is listed twice");
                    continue;
                }
                seen[(int)role] = true;
                combat.SetJob(role, o.Str("job", false) ?? "");
                var strong = o.Ids("strongAgainst");
                var weak = o.Ids("weakAgainst");
                foreach (var other in Roles(o, "strongAgainst", strong, allowStructures: true))
                {
                    if (other is { } r) combat.SetStrong(role, r);
                    else combat.SetStrongAgainstStructures(role);
                }
                foreach (var other in Roles(o, "weakAgainst", weak, allowStructures: false))
                {
                    if (other is not { } r) continue;
                    if (strong.Contains(SnakeName(r))) o.Error($"is both strong and weak against {SnakeName(r)}");
                    combat.SetStrong(r, role);
                }
            }
            foreach (var role in Enum.GetValues<UnitRole>())
                if (!seen[(int)role])
                    _errors.Add($"{file}: role \"{SnakeName(role)}\" is missing; every role needs a row, even with empty lists");
        }

        /// <summary>The roles a list names (null for "structures" where allowed), reporting unknown names and repeats.</summary>
        private static List<UnitRole?> Roles(Obj o, string key, List<string> names, bool allowStructures)
        {
            var roles = new List<UnitRole?>();
            var seen = new List<string>();
            foreach (var name in names)
            {
                if (seen.Contains(name))
                {
                    o.Error($"\"{key}\" names \"{name}\" twice");
                    continue;
                }
                seen.Add(name);
                if (allowStructures && name == "structures") roles.Add(null);
                else if (TryEnum<UnitRole>(name, out var r)) roles.Add(r);
                else o.Error($"\"{key}\" names \"{name}\", which is not a role (roles: {Names<UnitRole>()}{(allowStructures ? ", or structures" : "")})");
            }
            return roles;
        }

        // --- References --------------------------------------------------------------------------

        private FactionDef? Faction(Obj o, string? id)
        {
            if (id == null) return null;
            if (_db.TryGetFaction(id, out var f)) return f;
            o.Error($"\"faction\" is \"{id}\", which is not a faction (factions: {FactionNames()})");
            return null;
        }

        private string FactionNames()
        {
            var ids = new List<string>();
            foreach (var f in _db.Factions) ids.Add(f.Id);
            return string.Join(", ", ids);
        }

        private TechDef[] Techs(Obj o, string key, List<string> ids)
        {
            var list = new List<TechDef>();
            foreach (var id in ids)
            {
                if (!_db.TryGetTech(id, out var t)) o.Error($"\"{key}\" names \"{id}\", which is not a tech");
                else if (list.Contains(t)) o.Error($"\"{key}\" names \"{id}\" twice");
                else list.Add(t);
            }
            return list.ToArray();
        }

        private TechEffect[] Effects(Obj tech)
        {
            var effects = new List<TechEffect>();
            if (!tech.E.TryGetProperty("effects", out var list)) return effects.ToArray();
            if (list.ValueKind != JsonValueKind.Array)
            {
                tech.Error("\"effects\" should be a list: [ { \"type\": ... } ]");
                return effects.ToArray();
            }
            int n = 0;
            foreach (var item in list.EnumerateArray())
            {
                n++;
                var o = new Obj(_errors, tech.File, "effect", $"{tech.Where}, effect {n}", item);
                if (item.ValueKind != JsonValueKind.Object)
                {
                    o.Error("should be an object: { \"type\": ... }");
                    continue;
                }
                var typeName = o.Str("type", true);
                if (typeName == null) continue;
                if (Array.IndexOf((string[])RetiredEffects, typeName) >= 0)
                {
                    o.Error($"\"type\" is \"{typeName}\", a small stat buff retired in the tech rework: research gives tools, not numbers (see Techs in README.md)");
                    continue;
                }
                if (!TryEnum<TechEffectType>(typeName, out var type))
                {
                    o.Error($"\"type\" is \"{typeName}\", which is not an effect (effects: {Names<TechEffectType>()})");
                    continue;
                }
                switch (type)
                {
                    case TechEffectType.Housing:
                    {
                        o.Keys("type", "building", "amount", "percent");
                        var id = o.Str("building", true);
                        BuildingDef? building = null;
                        if (id != null && !_db.TryGetBuilding(id, out building))
                            o.Error($"\"building\" is \"{id}\", which is not a building");
                        // More people (amount), or more of the building's own number (percent): one of the two.
                        bool percent = o.Has("percent");
                        if (percent && o.Has("amount")) o.Error("give an \"amount\" or a \"percent\", not both");
                        effects.Add(percent
                            ? new TechEffect { Type = type, Building = building, Percent = o.Int("percent", 1, 1000, 0, required: true) }
                            : new TechEffect { Type = type, Building = building, Amount = o.Int("amount", 1, 1000, 0, required: true) });
                        break;
                    }
                    case TechEffectType.UnitHp:
                    {
                        // Hit points: an "amount" more, or a "percent" more of the unit's own (one of the two). "fighters"
                        // (optional) keeps it to units that fight.
                        o.Keys("type", "role", "unit", "fighters", "amount", "percent");
                        UnitRole? role = o.Has("role") ? o.Enum("role", UnitRole.Worker, required: true) : null;
                        var unitId = o.Str("unit", false);
                        UnitDef? unit = null;
                        if (unitId != null && !_db.TryGetUnit(unitId, out unit))
                            o.Error($"\"unit\" is \"{unitId}\", which is not a unit");
                        if (role != null && unitId != null) o.Error("give a \"role\" or a \"unit\", not both");
                        bool fighters = o.Bool("fighters");
                        if (o.Has("percent"))
                        {
                            if (o.Has("amount")) o.Error("give an \"amount\" or a \"percent\", not both");
                            effects.Add(new TechEffect { Type = type, Role = role, Unit = unit, Fighters = fighters, Percent = o.Int("percent", 1, 1000, 0, required: true) });
                            break;
                        }
                        int amount = o.Int("amount", 1, 100000, 0, required: true);
                        effects.Add(new TechEffect { Type = type, Role = role, Unit = unit, Fighters = fighters, Amount = amount });
                        break;
                    }
                    case TechEffectType.ShieldWall:
                    case TechEffectType.Molt:
                    case TechEffectType.SmokeBombs:
                    case TechEffectType.Caltrops:
                    case TechEffectType.ShadowStep:
                    case TechEffectType.Sabotage:
                    case TechEffectType.WallClimbing:
                    case TechEffectType.CutRoads:
                    case TechEffectType.Glamour:
                    case TechEffectType.Plague:
                    case TechEffectType.Darkness:
                    case TechEffectType.Curse:
                    case TechEffectType.Slumber:
                    case TechEffectType.Ward:
                    case TechEffectType.CaveIn:
                    {
                        o.Keys("type", "role", "unit");
                        UnitRole? role = o.Has("role") ? o.Enum("role", UnitRole.Worker, required: true) : null;
                        var unitId = o.Str("unit", false);
                        UnitDef? unit = null;
                        if (unitId != null && !_db.TryGetUnit(unitId, out unit))
                            o.Error($"\"unit\" is \"{unitId}\", which is not a unit");
                        if (role != null && unitId != null) o.Error("give a \"role\" or a \"unit\", not both");
                        if (role == null && unitId == null)
                            o.Error(type switch
                            {
                                TechEffectType.Molt => "needs a \"role\" or a \"unit\": which units can molt",
                                TechEffectType.SmokeBombs => "needs a \"role\" or a \"unit\": which units can throw smoke bombs",
                                TechEffectType.Caltrops => "needs a \"role\" or a \"unit\": which units can scatter caltrops",
                                TechEffectType.ShadowStep => "needs a \"role\" or a \"unit\": which units can step through the shadows",
                                TechEffectType.Sabotage => "needs a \"role\" or a \"unit\": which units can sabotage enemy buildings",
                                TechEffectType.WallClimbing => "needs a \"role\" or a \"unit\": which units can climb walls",
                                TechEffectType.CutRoads => "needs a \"role\" or a \"unit\": which units can cut roads",
                                TechEffectType.Glamour => "needs a \"role\" or a \"unit\": which units can weave illusions",
                                TechEffectType.Plague => "needs a \"role\" or a \"unit\": whose blows carry the plague",
                                TechEffectType.Darkness => "needs a \"role\" or a \"unit\": which units can cast darkness",
                                TechEffectType.Curse => "needs a \"role\" or a \"unit\": which units can curse buildings",
                                TechEffectType.Slumber => "needs a \"role\" or a \"unit\": which units can cast an enchanted sleep",
                                TechEffectType.Ward => "needs a \"role\" or a \"unit\": which units can carve runes of warding",
                                TechEffectType.CaveIn => "needs a \"role\" or a \"unit\": which units can bring down a roof",
                                _ => "needs a \"role\" or a \"unit\": which units can form the wall",
                            });
                        effects.Add(new TechEffect { Type = type, Role = role, Unit = unit });
                        break;
                    }
                    case TechEffectType.Felling:
                    case TechEffectType.Prospecting:
                    {
                        // { "type": "felling", "unit": "militia", "time": 4, "crush": 60 }; "faction" (optional) limits it
                        // to that faction's players; prospecting has "radius" in place of "crush".
                        string amountKey = type == TechEffectType.Felling ? "crush" : "radius";
                        o.Keys("type", "role", "unit", "faction", "time", amountKey);
                        UnitRole? role = o.Has("role") ? o.Enum("role", UnitRole.Worker, required: true) : null;
                        var unitId = o.Str("unit", false);
                        UnitDef? unit = null;
                        if (unitId != null && !_db.TryGetUnit(unitId, out unit))
                            o.Error($"\"unit\" is \"{unitId}\", which is not a unit");
                        if (role != null && unitId != null) o.Error("give a \"role\" or a \"unit\", not both");
                        if (role == null && unitId == null) o.Error("needs a \"role\" or a \"unit\": which units can do it");
                        var factionId = o.Str("faction", false);
                        int ticks = (o.Decimal("time", Fix64.FromRatio(1, 10), Fix64.FromInt(MaxSeconds), Fix64.FromInt(8)) * Tps).RoundToInt();
                        int amount = type == TechEffectType.Felling ? o.Int("crush", 0, 100000, 0, required: true)
                            : o.Int("radius", 1, 64, 0, required: true);
                        effects.Add(new TechEffect
                        {
                            Type = type, Role = role, Unit = unit, Ticks = Math.Max(1, ticks), Amount = amount,
                            Faction = factionId != null ? Faction(o, factionId) : null,
                        });
                        break;
                    }
                    case TechEffectType.Roads:
                    case TechEffectType.SpareWorkers:
                    case TechEffectType.WallGargoyles:
                    case TechEffectType.MurderHoles:
                    case TechEffectType.Salvage:
                    case TechEffectType.FieldRepairs:
                    case TechEffectType.CutWebs:
                    case TechEffectType.Thorns:
                    case TechEffectType.FairyPaths:
                    case TechEffectType.ForcedMarch:
                    case TechEffectType.ReturnToWood:
                    case TechEffectType.Starsight:
                        o.Keys("type");
                        effects.Add(new TechEffect { Type = type });
                        break;
                    case TechEffectType.BindWounds:
                    {
                        // { "type": "bind_wounds", "after": 3 }: seconds out of the fight before a unit binds its wounds.
                        o.Keys("type", "after");
                        int ticks = (o.Decimal("after", Fix64.Zero, Fix64.FromInt(MaxSeconds), Fix64.FromInt(3), required: false) * Tps).RoundToInt();
                        effects.Add(new TechEffect { Type = type, Ticks = Math.Max(1, ticks) });
                        break;
                    }
                    case TechEffectType.Swarm:
                    {
                        // { "type": "swarm", "fighters": true, "percent": 8, "most": 40, "radius": 3 }: matching units strike
                        // "percent" harder for each other matching unit of theirs within "radius" columns, up to "most".
                        o.Keys("type", "role", "unit", "fighters", "percent", "most", "radius");
                        UnitRole? role = o.Has("role") ? o.Enum("role", UnitRole.Worker, required: true) : null;
                        var unitId = o.Str("unit", false);
                        UnitDef? unit = null;
                        if (unitId != null && !_db.TryGetUnit(unitId, out unit))
                            o.Error($"\"unit\" is \"{unitId}\", which is not a unit");
                        if (role != null && unitId != null) o.Error("give a \"role\" or a \"unit\", not both");
                        int percent = o.Int("percent", 1, 100, 0, required: true);
                        int most = o.Int("most", 1, 1000, 0, required: true);
                        if (percent > 0 && most > 0 && most < percent) o.Error($"\"most\" is {most}, less than \"percent\" ({percent}): it would never give that much");
                        effects.Add(new TechEffect
                        {
                            Type = type, Role = role, Unit = unit, Fighters = o.Bool("fighters"), Percent = percent, Most = most,
                            Radius = o.Int("radius", 1, 16, 0, required: true),
                        });
                        break;
                    }
                    case TechEffectType.Ambush:
                        // { "type": "ambush", "percent": 100 }: how much more a lurking unit's first blow out of the water deals.
                        o.Keys("type", "percent");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 1000, 0, required: true) });
                        break;
                    case TechEffectType.Befriend:
                    {
                        // { "type": "befriend", "unit": "druid", "most": 4 }: the player's units of that type win beasts over
                        // with food, at most that many kept at once.
                        o.Keys("type", "unit", "most");
                        var unitId = o.Str("unit", true);
                        UnitDef? unit = null;
                        if (unitId != null && !_db.TryGetUnit(unitId, out unit))
                            o.Error($"\"unit\" is \"{unitId}\", which is not a unit");
                        effects.Add(new TechEffect { Type = type, Unit = unit, Most = o.Int("most", 1, 100, 0, required: true) });
                        break;
                    }
                    case TechEffectType.WildWoods:
                        // { "type": "wild_woods", "percent": 100 }: how many more trees the player's fairy rings count at most.
                        o.Keys("type", "percent");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 1000, 0, required: true) });
                        break;
                    case TechEffectType.Grudges:
                        // { "type": "grudges", "percent": 50 }: how much more the player's units deal a unit they bear a grudge against.
                        o.Keys("type", "percent");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 1000, 0, required: true) });
                        break;
                    case TechEffectType.TownBell:
                    {
                        // { "type": "town_bell", "radius": 24, "time": 40, "wait": 120, "percent": 100 }: workers within
                        // "radius" columns of a hall that rings are called to arms for "time" seconds, striking "percent"
                        // harder; the hall's bell rests "wait" seconds from the ringing.
                        o.Keys("type", "radius", "time", "wait", "percent");
                        int radius = o.Int("radius", 1, 64, 0, required: true);
                        int ticks = (o.Decimal("time", Fix64.One, Fix64.FromInt(MaxSeconds), Fix64.FromInt(40), required: true) * Tps).RoundToInt();
                        int wait = (o.Decimal("wait", Fix64.One, Fix64.FromInt(MaxSeconds), Fix64.FromInt(120), required: true) * Tps).RoundToInt();
                        int percent = o.Int("percent", 0, 1000, 0, required: true);
                        if (wait < ticks) o.Error($"\"wait\" is shorter than \"time\": the bell would ring again before the call ends");
                        effects.Add(new TechEffect { Type = type, Radius = radius, Ticks = Math.Max(1, ticks), Wait = Math.Max(1, wait), Percent = percent });
                        break;
                    }
                    case TechEffectType.Veil:
                        // { "type": "veil", "radius": 2 }: the player's units standing still within "radius" columns of a
                        // tree trunk are hidden.
                        o.Keys("type", "radius");
                        effects.Add(new TechEffect { Type = type, Radius = o.Int("radius", 1, 4, 0, required: true) });
                        break;
                    case TechEffectType.Acid:
                    case TechEffectType.Brace:
                    {
                        // { "type": "acid", "unit": "spitter", "percent": 25, "seconds": 8 }: a shot of a matching unit that
                        // lands on an enemy unit eats at it: for "seconds" every hit on it deals "percent" more.
                        // { "type": "brace", "unit": "crossbowman", "percent": 50, "seconds": 2 } reads the same way: a
                        // matching unit that has not moved for "seconds" is braced, and its shots deal "percent" more.
                        o.Keys("type", "role", "unit", "percent", "seconds");
                        UnitRole? role = o.Has("role") ? o.Enum("role", UnitRole.Worker, required: true) : null;
                        var unitId = o.Str("unit", false);
                        UnitDef? unit = null;
                        if (unitId != null && !_db.TryGetUnit(unitId, out unit))
                            o.Error($"\"unit\" is \"{unitId}\", which is not a unit");
                        if (role != null && unitId != null) o.Error("give a \"role\" or a \"unit\", not both");
                        int ticks = (o.Decimal("seconds", Fix64.One, Fix64.FromInt(MaxSeconds), Fix64.Zero, required: true) * Tps).RoundToInt();
                        effects.Add(new TechEffect
                        {
                            Type = type, Role = role, Unit = unit, Percent = o.Int("percent", 1, 200, 0, required: true), Ticks = Math.Max(1, ticks),
                        });
                        break;
                    }
                    case TechEffectType.FarShot:
                    {
                        // { "type": "far_shot", "unit": "elf_archer", "range": 9, "percent": 30 }: a shot of a matching unit
                        // that lands on an enemy unit at least "range" columns away deals "percent" more.
                        o.Keys("type", "role", "unit", "range", "percent");
                        UnitRole? role = o.Has("role") ? o.Enum("role", UnitRole.Worker, required: true) : null;
                        var unitId = o.Str("unit", false);
                        UnitDef? unit = null;
                        if (unitId != null && !_db.TryGetUnit(unitId, out unit))
                            o.Error($"\"unit\" is \"{unitId}\", which is not a unit");
                        if (role != null && unitId != null) o.Error("give a \"role\" or a \"unit\", not both");
                        effects.Add(new TechEffect
                        {
                            Type = type, Role = role, Unit = unit, Radius = o.Int("range", 2, 32, 0, required: true),
                            Percent = o.Int("percent", 1, 200, 0, required: true),
                        });
                        break;
                    }
                    case TechEffectType.HuntQuarry:
                    {
                        // { "type": "hunt_quarry", "unit": "wild_huntsman", "below": 50, "percent": 50 }: a blow of a matching
                        // unit that lands on an enemy unit at or below "below" percent of its hit points deals "percent" more.
                        o.Keys("type", "role", "unit", "below", "percent");
                        UnitRole? role = o.Has("role") ? o.Enum("role", UnitRole.Worker, required: true) : null;
                        var unitId = o.Str("unit", false);
                        UnitDef? unit = null;
                        if (unitId != null && !_db.TryGetUnit(unitId, out unit))
                            o.Error($"\"unit\" is \"{unitId}\", which is not a unit");
                        if (role != null && unitId != null) o.Error("give a \"role\" or a \"unit\", not both");
                        effects.Add(new TechEffect
                        {
                            Type = type, Role = role, Unit = unit,
                            Amount = o.Int("below", 1, 99, 0, required: true), Percent = o.Int("percent", 1, 200, 0, required: true),
                        });
                        break;
                    }
                    case TechEffectType.WillOWisp:
                    {
                        // { "type": "will_o_wisp", "unit": "wisp", "percent": 50 }: by night, a shot of a matching unit that
                        // lands on an enemy unit deals "percent" more.
                        o.Keys("type", "role", "unit", "percent");
                        UnitRole? role = o.Has("role") ? o.Enum("role", UnitRole.Worker, required: true) : null;
                        var unitId = o.Str("unit", false);
                        UnitDef? unit = null;
                        if (unitId != null && !_db.TryGetUnit(unitId, out unit))
                            o.Error($"\"unit\" is \"{unitId}\", which is not a unit");
                        if (role != null && unitId != null) o.Error("give a \"role\" or a \"unit\", not both");
                        effects.Add(new TechEffect { Type = type, Role = role, Unit = unit, Percent = o.Int("percent", 1, 200, 0, required: true) });
                        break;
                    }
                    case TechEffectType.Mischief:
                    {
                        // { "type": "mischief", "unit": "sprite", "percent": 50 }: a blow of a matching unit that lands on an
                        // enemy unit fighting another unit deals "percent" more.
                        o.Keys("type", "role", "unit", "percent");
                        UnitRole? role = o.Has("role") ? o.Enum("role", UnitRole.Worker, required: true) : null;
                        var unitId = o.Str("unit", false);
                        UnitDef? unit = null;
                        if (unitId != null && !_db.TryGetUnit(unitId, out unit))
                            o.Error($"\"unit\" is \"{unitId}\", which is not a unit");
                        if (role != null && unitId != null) o.Error("give a \"role\" or a \"unit\", not both");
                        effects.Add(new TechEffect { Type = type, Role = role, Unit = unit, Percent = o.Int("percent", 1, 200, 0, required: true) });
                        break;
                    }
                    case TechEffectType.FaerieFire:
                    {
                        // { "type": "faerie_fire", "unit": "wisp", "seconds": 10 }: a shot of a matching unit that lands on an
                        // enemy unit outlines it in witchfire for "seconds".
                        o.Keys("type", "role", "unit", "seconds");
                        UnitRole? role = o.Has("role") ? o.Enum("role", UnitRole.Worker, required: true) : null;
                        var unitId = o.Str("unit", false);
                        UnitDef? unit = null;
                        if (unitId != null && !_db.TryGetUnit(unitId, out unit))
                            o.Error($"\"unit\" is \"{unitId}\", which is not a unit");
                        if (role != null && unitId != null) o.Error("give a \"role\" or a \"unit\", not both");
                        int ticks = (o.Decimal("seconds", Fix64.One, Fix64.FromInt(MaxSeconds), Fix64.Zero, required: true) * Tps).RoundToInt();
                        effects.Add(new TechEffect { Type = type, Role = role, Unit = unit, Ticks = Math.Max(1, ticks) });
                        break;
                    }
                    case TechEffectType.DeathRoll:
                        // { "type": "death_roll", "percent": 50 }: how much more a melee blow of the player's unit in the
                        // water deals on an enemy in the water who is not amphibious.
                        o.Keys("type", "percent");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 500, 0, required: true) });
                        break;
                    case TechEffectType.BloodScent:
                        // { "type": "blood_scent", "radius": 16 }: how far from the player's units in the water a bleeding
                        // enemy is scented.
                        o.Keys("type", "radius");
                        effects.Add(new TechEffect { Type = type, Radius = o.Int("radius", 1, 32, 0, required: true) });
                        break;
                    case TechEffectType.Trails:
                    {
                        // { "type": "trails", "seconds": 20, "percent": 25 }: a unit of the player's on a column another of
                        // theirs walked in the last "seconds" moves "percent" faster.
                        o.Keys("type", "seconds", "percent");
                        int ticks = (o.Decimal("seconds", Fix64.One, Fix64.FromInt(120), Fix64.Zero, required: true) * Tps).RoundToInt();
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 200, 0, required: true), Ticks = Math.Max(1, ticks) });
                        break;
                    }
                    case TechEffectType.RingDance:
                        // { "type": "ring_dance", "radius": 4, "percent": 50 }: an enemy within "radius" columns of one of
                        // the player's finished fairy rings walks at "percent" of its pace.
                        o.Keys("type", "radius", "percent");
                        effects.Add(new TechEffect
                        {
                            Type = type, Radius = o.Int("radius", 1, 8, 0, required: true), Percent = o.Int("percent", 10, 99, 0, required: true),
                        });
                        break;
                    case TechEffectType.Stride:
                        // { "type": "stride", "radius": 3, "percent": 30 }: the player's units within "radius" columns of
                        // a tree trunk move "percent" faster.
                        o.Keys("type", "radius", "percent");
                        effects.Add(new TechEffect
                        {
                            Type = type, Radius = o.Int("radius", 1, 4, 0, required: true), Percent = o.Int("percent", 1, 200, 0, required: true),
                        });
                        break;
                    case TechEffectType.Stagger:
                    case TechEffectType.Entangle:
                    {
                        // { "type": "entangle", "unit": "druid", "seconds": 3, "every": 8 } reads the same way: a hit of a
                        // matching unit roots the struck to the spot for "seconds", and not again for "every" seconds.
                        // { "type": "stagger", "unit": "ironshield", "seconds": 1.5, "every": 6 }: a blow of a matching unit
                        // that lands on an enemy unit staggers it for "seconds"; it cannot be staggered again for "every"
                        // seconds from then.
                        o.Keys("type", "role", "unit", "seconds", "every");
                        UnitRole? role = o.Has("role") ? o.Enum("role", UnitRole.Worker, required: true) : null;
                        var unitId = o.Str("unit", false);
                        UnitDef? unit = null;
                        if (unitId != null && !_db.TryGetUnit(unitId, out unit))
                            o.Error($"\"unit\" is \"{unitId}\", which is not a unit");
                        if (role != null && unitId != null) o.Error("give a \"role\" or a \"unit\", not both");
                        int ticks = (o.Decimal("seconds", Fix64.FromRatio(1, 10), Fix64.FromInt(10), Fix64.Zero, required: true) * Tps).RoundToInt();
                        int every = (o.Decimal("every", Fix64.One, Fix64.FromInt(MaxSeconds), Fix64.Zero, required: true) * Tps).RoundToInt();
                        if (every < ticks) o.Error("\"every\" must be at least \"seconds\", or a unit could be kept held for good");
                        effects.Add(new TechEffect { Type = type, Role = role, Unit = unit, Ticks = Math.Max(1, ticks), Wait = Math.Max(1, every) });
                        break;
                    }
                    case TechEffectType.BloodRage:
                        // { "type": "blood_rage", "below": 50, "percent": 50 }: a unit of the player's at or below "below"
                        // percent of its hit points strikes "percent" harder.
                        o.Keys("type", "below", "percent");
                        effects.Add(new TechEffect
                        {
                            Type = type, Amount = o.Int("below", 1, 99, 0, required: true), Percent = o.Int("percent", 1, 500, 0, required: true),
                        });
                        break;
                    case TechEffectType.Trophies:
                        // { "type": "trophies", "percent": 50 }: an enemy killed by a unit of the player's costs its
                        // friends near it "percent" more morale than a death would.
                        o.Keys("type", "percent");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 300, 0, required: true) });
                        break;
                    case TechEffectType.Reaping:
                        // { "type": "reaping", "percent": 50 }: the harvest of souls reaches "percent" further.
                        o.Keys("type", "percent");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 300, 0, required: true) });
                        break;
                    case TechEffectType.SoulMending:
                    {
                        // { "type": "soul_mending", "unit": "gravecaller", "hp": 8, "range": 5, "seconds": 3, "souls": 1 }:
                        // each "unit" mends the most hurt of its side's dead in "range" by "hp" every "seconds", for "souls".
                        o.Keys("type", "unit", "hp", "range", "seconds", "souls");
                        var mender = o.Str("unit", true);
                        UnitDef? unit = null;
                        if (mender != null && !_db.TryGetUnit(mender, out unit)) o.Error($"\"unit\" is \"{mender}\", which is not a unit");
                        effects.Add(new TechEffect
                        {
                            Type = type, Unit = unit, Amount = o.Int("hp", 1, 1000, 0, required: true), Radius = o.Int("range", 1, 20, 5),
                            Ticks = o.Int("seconds", 1, 60, 3) * Tps, Most = o.Int("souls", 0, 100, 1),
                        });
                        break;
                    }
                    case TechEffectType.RiseAgain:
                    {
                        // { "type": "rise_again", "unit": "skeleton", "radius": 6 }: an enemy soldier the player's units kill
                        // within "radius" of one of their dead casters rises as a "unit" of theirs.
                        o.Keys("type", "unit", "radius");
                        var risen = o.Str("unit", true);
                        UnitDef? unit = null;
                        if (risen != null && !_db.TryGetUnit(risen, out unit)) o.Error($"\"unit\" is \"{risen}\", which is not a unit");
                        effects.Add(new TechEffect { Type = type, Unit = unit, Radius = o.Int("radius", 1, 30, 6) });
                        break;
                    }
                    case TechEffectType.Tithe:
                        // { "type": "tithe", "mana": 5 }: an enemy unit killed by a unit of the player's gives them "mana".
                        o.Keys("type", "mana");
                        effects.Add(new TechEffect { Type = type, Amount = o.Int("mana", 1, 100, 0, required: true) });
                        break;
                    case TechEffectType.GiantSlayer:
                        // { "type": "giant_slayer", "hp": 150, "percent": 50 }: a hit of the player's units on an enemy
                        // unit whose kind has "hp" or more hit points deals "percent" more.
                        o.Keys("type", "hp", "percent");
                        effects.Add(new TechEffect
                        {
                            Type = type, Amount = o.Int("hp", 1, 10000, 0, required: true), Percent = o.Int("percent", 1, 300, 0, required: true),
                        });
                        break;
                    case TechEffectType.CombinedArms:
                        // { "type": "combined_arms", "amount": 2, "radius": 6, "percent": 20 }: a fighting unit of the
                        // player's with units of theirs of "amount" other fighting roles within "radius" columns strikes
                        // "percent" harder.
                        o.Keys("type", "amount", "radius", "percent");
                        effects.Add(new TechEffect
                        {
                            Type = type, Amount = o.Int("amount", 1, 6, 0, required: true), Radius = o.Int("radius", 1, 16, 0, required: true),
                            Percent = o.Int("percent", 1, 300, 0, required: true),
                        });
                        break;
                    case TechEffectType.LoneBlade:
                        // { "type": "lone_blade", "radius": 5, "percent": 30 }: a unit of the player's with no other of
                        // theirs within "radius" columns strikes "percent" harder.
                        o.Keys("type", "radius", "percent");
                        effects.Add(new TechEffect
                        {
                            Type = type, Radius = o.Int("radius", 1, 16, 0, required: true), Percent = o.Int("percent", 1, 300, 0, required: true),
                        });
                        break;
                    case TechEffectType.Horde:
                        // { "type": "horde", "amount": 4, "radius": 4, "percent": 20 }: a unit of the player's with at
                        // least "amount" other units of theirs within "radius" columns strikes "percent" harder.
                        o.Keys("type", "amount", "radius", "percent");
                        effects.Add(new TechEffect
                        {
                            Type = type, Amount = o.Int("amount", 1, 30, 0, required: true), Radius = o.Int("radius", 1, 16, 0, required: true),
                            Percent = o.Int("percent", 1, 300, 0, required: true),
                        });
                        break;
                    case TechEffectType.RunDown:
                        // { "type": "run_down", "percent": 50 }: a hit of the player's units on a routing enemy unit
                        // deals "percent" more.
                        o.Keys("type", "percent");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 300, 0, required: true) });
                        break;
                    case TechEffectType.Heartwood:
                        // { "type": "heartwood", "radius": 3, "percent": 1 }: the player's units within "radius" columns
                        // of a tree trunk heal "percent" of their most hit points a second, even in a fight.
                        o.Keys("type", "radius", "percent");
                        effects.Add(new TechEffect
                        {
                            Type = type, Radius = o.Int("radius", 1, 4, 0, required: true), Percent = o.Int("percent", 1, 20, 0, required: true),
                        });
                        break;
                    case TechEffectType.LickWounds:
                        // { "type": "lick_wounds", "percent": 2 }: a unit of the player's hiding heals "percent" of its
                        // most hit points a second.
                        o.Keys("type", "percent");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 50, 0, required: true) });
                        break;
                    case TechEffectType.ShadowDance:
                        // { "type": "shadow_dance", "percent": 25 }: a blow or shot on a unit of the player's with
                        // camouflage out of the daylight misses "percent" of the time.
                        o.Keys("type", "percent");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 75, 0, required: true) });
                        break;
                    case TechEffectType.Watchers:
                        // { "type": "watchers", "percent": 50 }: a unit of the player's hiding sees "percent" further.
                        o.Keys("type", "percent");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 200, 0, required: true) });
                        break;
                    case TechEffectType.NightRun:
                        // { "type": "night_run", "percent": 30 }: the player's shadowborn units out of the daylight move
                        // "percent" faster.
                        o.Keys("type", "percent");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 100, 0, required: true) });
                        break;
                    case TechEffectType.Barkskin:
                        // { "type": "barkskin", "radius": 3, "percent": 25 }: the player's units within "radius" columns
                        // of a tree trunk take "percent" less from every hit.
                        o.Keys("type", "radius", "percent");
                        effects.Add(new TechEffect
                        {
                            Type = type, Radius = o.Int("radius", 1, 4, 0, required: true), Percent = o.Int("percent", 1, 90, 0, required: true),
                        });
                        break;
                    case TechEffectType.ThickHides:
                        // { "type": "thick_hides", "percent": 25 }: a shot landing on the player's units deals "percent" less.
                        o.Keys("type", "percent");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 90, 0, required: true) });
                        break;
                    case TechEffectType.Gnaw:
                        // { "type": "gnaw", "percent": 100 }: a blow struck close up by the player's units at an enemy building lands "percent" harder.
                        o.Keys("type", "percent");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 300, 0, required: true) });
                        break;
                    case TechEffectType.Torpor:
                        // { "type": "torpor", "percent": 25 }: a blow or shot landing on the player's chilled cold-blooded units deals "percent" less.
                        o.Keys("type", "percent");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 90, 0, required: true) });
                        break;
                    case TechEffectType.Swim:
                        // { "type": "swim", "percent": 33 }: the player's amphibious units in the water move "percent" faster.
                        o.Keys("type", "percent");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 100, 0, required: true) });
                        break;
                    case TechEffectType.LowWater:
                        // { "type": "low_water", "percent": 40 }: a shot landing on the player's amphibious units in the
                        // water deals "percent" less.
                        o.Keys("type", "percent");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 90, 0, required: true) });
                        break;
                    case TechEffectType.Hearth:
                        // { "type": "hearth", "radius": 10, "percent": 25 }: the player's units within "radius" columns
                        // of one of their finished town halls or houses take "percent" less from every hit.
                        o.Keys("type", "radius", "percent");
                        effects.Add(new TechEffect
                        {
                            Type = type, Radius = o.Int("radius", 1, 24, 0, required: true), Percent = o.Int("percent", 1, 50, 0, required: true),
                        });
                        break;
                    case TechEffectType.SunWarmed:
                        // { "type": "sun_warmed", "percent": 20 }: the player's cold-blooded units in the daylight strike
                        // "percent" harder.
                        o.Keys("type", "percent");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 100, 0, required: true) });
                        break;
                    case TechEffectType.TunnelFight:
                        // { "type": "tunnel_fight", "percent": 30 }: a blow or shot of the player's unit standing
                        // underground that lands on an enemy unit deals "percent" more.
                        o.Keys("type", "percent");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 100, 0, required: true) });
                        break;
                    case TechEffectType.HewnStone:
                        // { "type": "hewn_stone", "percent": 25 }: every hit on a building of the player's deals "percent" less.
                        o.Keys("type", "percent");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 90, 0, required: true) });
                        break;
                    case TechEffectType.Vengeance:
                    {
                        // { "type": "vengeance", "radius": 6, "percent": 25, "seconds": 10 }: when a unit of the player's
                        // falls, every unit of theirs within "radius" columns strikes "percent" harder for "seconds".
                        o.Keys("type", "radius", "percent", "seconds");
                        int ticks = (o.Decimal("seconds", Fix64.One, Fix64.FromInt(MaxSeconds), Fix64.Zero, required: true) * Tps).RoundToInt();
                        effects.Add(new TechEffect
                        {
                            Type = type, Radius = o.Int("radius", 1, 16, 0, required: true), Percent = o.Int("percent", 1, 200, 0, required: true),
                            Ticks = Math.Max(1, ticks),
                        });
                        break;
                    }
                    case TechEffectType.Bloodlust:
                    {
                        // { "type": "bloodlust", "percent": 30, "seconds": 8 }: a unit of the player's that kills an enemy
                        // unit moves "percent" faster for "seconds".
                        o.Keys("type", "percent", "seconds");
                        int ticks = (o.Decimal("seconds", Fix64.One, Fix64.FromInt(MaxSeconds), Fix64.Zero, required: true) * Tps).RoundToInt();
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 200, 0, required: true), Ticks = Math.Max(1, ticks) });
                        break;
                    }
                    case TechEffectType.AcidBlood:
                    {
                        // { "type": "acid_blood", "radius": 2, "percent": 25, "seconds": 8 }: a fighting unit of the player's
                        // that dies in a fight splashes every enemy within "radius" columns: for "seconds" every hit on them
                        // deals "percent" more.
                        o.Keys("type", "radius", "percent", "seconds");
                        int ticks = (o.Decimal("seconds", Fix64.One, Fix64.FromInt(MaxSeconds), Fix64.Zero, required: true) * Tps).RoundToInt();
                        effects.Add(new TechEffect
                        {
                            Type = type, Radius = o.Int("radius", 1, 6, 0, required: true), Percent = o.Int("percent", 1, 200, 0, required: true),
                            Ticks = Math.Max(1, ticks),
                        });
                        break;
                    }
                    case TechEffectType.Terror:
                    {
                        // { "type": "terror", "radius": 4, "morale": 6, "most": 60 }: a unit of the player's bursting up out
                        // of the ground takes "morale" from every enemy unit within "radius" columns, up to "most" from each
                        // in one tick however many come up.
                        o.Keys("type", "radius", "morale", "most");
                        int morale = o.Int("morale", 1, CombatSystem.MaxMorale, 0, required: true);
                        int most = o.Int("most", 1, CombatSystem.MaxMorale, 0, required: true);
                        if (morale > 0 && most > 0 && most < morale) o.Error($"\"most\" is {most}, less than \"morale\" ({morale}): it would never take that much");
                        effects.Add(new TechEffect { Type = type, Radius = o.Int("radius", 1, 8, 0, required: true), Amount = morale, Most = most });
                        break;
                    }
                    case TechEffectType.Teeming:
                        // { "type": "teeming", "amount": 1 }: every batch of the player's that hatches several at once
                        // hatches "amount" more.
                        o.Keys("type", "amount");
                        effects.Add(new TechEffect { Type = type, Amount = o.Int("amount", 1, 10, 0, required: true) });
                        break;
                    case TechEffectType.Larder:
                        // { "type": "larder", "percent": 50 }: a unit of the player's that dies in a fight gives back
                        // "percent" of the food one of it cost.
                        o.Keys("type", "percent");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 100, 0, required: true) });
                        break;
                    case TechEffectType.Feast:
                        // { "type": "feast", "percent": 25 }: a unit of the player's that kills an enemy unit that bleeds
                        // gets back "percent" of its most hit points.
                        o.Keys("type", "percent");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 100, 0, required: true) });
                        break;
                    case TechEffectType.Plunder:
                        // { "type": "plunder", "percent": 50 }: an enemy building that falls to the player's blows gives
                        // them "percent" of each good it cost.
                        o.Keys("type", "percent");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 100, 0, required: true) });
                        break;
                    case TechEffectType.Numbing:
                        // { "type": "numbing", "pace": 70 }: an enemy unit poisoned by a unit of the player's walks at "pace"
                        // percent of its pace while the poison lasts.
                        o.Keys("type", "pace");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("pace", 10, 99, 0, required: true) });
                        break;
                    case TechEffectType.ShedTail:
                    {
                        // { "type": "shed_tail", "seconds": 4, "pace": 150, "every": 60 }: a blow that would kill an
                        // amphibious unit of the player's takes its tail instead; it dashes at "pace" percent of its pace
                        // for "seconds", and its tail grows back "every" seconds after.
                        o.Keys("type", "seconds", "pace", "every");
                        int ticks = (o.Decimal("seconds", Fix64.FromRatio(1, 10), Fix64.FromInt(30), Fix64.Zero, required: true) * Tps).RoundToInt();
                        int every = (o.Decimal("every", Fix64.One, Fix64.FromInt(MaxSeconds), Fix64.Zero, required: true) * Tps).RoundToInt();
                        if (every < ticks) o.Error("\"every\" must be at least \"seconds\"");
                        effects.Add(new TechEffect
                        {
                            Type = type, Ticks = Math.Max(1, ticks), Wait = Math.Max(1, every), Percent = o.Int("pace", 100, 300, 0, required: true),
                        });
                        break;
                    }
                    case TechEffectType.Moonlight:
                        // { "type": "moonlight", "percent": 2 }: by night, a unit of the player's under the open sky heals
                        // "percent" of its most hit points a second.
                        o.Keys("type", "percent");
                        effects.Add(new TechEffect { Type = type, Percent = o.Int("percent", 1, 50, 0, required: true) });
                        break;
                    case TechEffectType.Veterans:
                        // { "type": "veterans", "xp": 75 }: a unit the player trains whose type can evolve comes out with
                        // "xp" experience.
                        o.Keys("type", "xp");
                        effects.Add(new TechEffect { Type = type, Amount = o.Int("xp", 1, 100_000, 0, required: true) });
                        break;
                    case TechEffectType.CampFollowers:
                        // { "type": "camp_followers", "radius": 8 }: a unit of the player's out of the fight within "radius"
                        // columns of one of their carts heals as at home.
                        o.Keys("type", "radius");
                        effects.Add(new TechEffect { Type = type, Radius = o.Int("radius", 1, 16, 0, required: true) });
                        break;
                    case TechEffectType.Mentors:
                        // { "type": "mentors", "radius": 6, "percent": 100 }: a unit of the player's whose type can evolve
                        // earns "percent" more experience while one of their forms stands within "radius" columns.
                        o.Keys("type", "radius", "percent");
                        effects.Add(new TechEffect { Type = type, Radius = o.Int("radius", 1, 16, 0, required: true), Percent = o.Int("percent", 1, 400, 0, required: true) });
                        break;
                    case TechEffectType.Heirs:
                        // { "type": "heirs", "radius": 8, "percent": 50 }: a unit of the player's that dies passes "percent"
                        // of its experience to the nearest unit of theirs that can still evolve within "radius" columns.
                        o.Keys("type", "radius", "percent");
                        effects.Add(new TechEffect { Type = type, Radius = o.Int("radius", 1, 16, 0, required: true), Percent = o.Int("percent", 1, 100, 0, required: true) });
                        break;
                    case TechEffectType.Glory:
                        // { "type": "glory", "radius": 6, "amount": 5 }: a unit of the player's killing an enemy unit gives
                        // "amount" experience to each other unit of theirs that can still evolve within "radius" columns.
                        o.Keys("type", "radius", "amount");
                        effects.Add(new TechEffect { Type = type, Radius = o.Int("radius", 1, 16, 0, required: true), Amount = o.Int("amount", 1, 1000, 0, required: true) });
                        break;
                    case TechEffectType.Stubborn:
                        // { "type": "stubborn", "radius": 3, "kin": 2 }: a unit of the player's with at least "kin" others
                        // of theirs within "radius" columns does not break.
                        o.Keys("type", "radius", "kin");
                        effects.Add(new TechEffect { Type = type, Radius = o.Int("radius", 1, 8, 0, required: true), Amount = o.Int("kin", 1, 10, 0, required: true) });
                        break;
                    case TechEffectType.Reveal:
                        o.Keys("type", "what");
                        effects.Add(new TechEffect { Type = type, Reveal = o.Enum("what", MapFeature.Ruins, required: true) });
                        break;
                }
            }
            return effects.ToArray();
        }

        // --- Whole-data checks -------------------------------------------------------------------

        /// <summary>Reports prerequisite cycles (each once, as a path); if there are none, sets each tech's depth.</summary>
        private void CheckTree()
        {
            var techs = _db.Techs;
            var state = new byte[techs.Count]; // 0 not seen, 1 on the current path, 2 done
            var path = new List<TechDef>();
            bool cycles = false;

            void Visit(TechDef t)
            {
                state[t.Index] = 1;
                path.Add(t);
                foreach (var r in t.Requires)
                {
                    if (state[r.Index] == 1)
                    {
                        var ids = new List<string>();
                        for (int k = path.IndexOf(r); k < path.Count; k++) ids.Add(path[k].Id);
                        ids.Add(r.Id);
                        _errors.Add($"techs.json: prerequisite cycle, each needs the next: {string.Join(" -> ", ids)}");
                        cycles = true;
                    }
                    else if (state[r.Index] == 0)
                    {
                        Visit(r);
                    }
                }
                path.RemoveAt(path.Count - 1);
                state[t.Index] = 2;
            }

            foreach (var t in techs)
                if (state[t.Index] == 0) Visit(t);
            if (cycles) return;

            var depth = new int[techs.Count];
            Array.Fill(depth, -1);
            int Depth(TechDef t)
            {
                if (depth[t.Index] >= 0) return depth[t.Index];
                int d = 0;
                foreach (var r in t.Requires) d = Math.Max(d, Depth(r) + 1);
                return depth[t.Index] = d;
            }
            foreach (var t in techs) t.Depth = Depth(t);
        }

        /// <summary>Reports techs, units and buildings that need a tech only another faction can research.</summary>
        private void CheckFactions()
        {
            foreach (var t in _db.Techs)
                CheckNeeds("techs.json", $"tech '{t.Id}'", t.Faction, t.Requires);
            foreach (var b in _db.Buildings)
                CheckNeeds("buildings.json", $"building '{b.Id}'", b.Faction, b.Requires);
            foreach (var u in _db.Units)
            {
                CheckNeeds("units.json", $"unit '{u.Id}'", u.Faction, u.Requires);
                if (u.TrainedAt?.Faction is { } f && u.Faction != f)
                    _errors.Add($"units.json: unit '{u.Id}' is trained at a {u.TrainedAt.Id}, which only {f.Id} can build");
            }
        }

        private void CheckNeeds(string file, string what, FactionDef? faction, IReadOnlyList<TechDef> requires)
        {
            foreach (var r in requires)
            {
                if (r.Faction == null || r.Faction == faction) continue;
                string who = faction == null ? "every faction" : $"only {faction.Id}";
                _errors.Add($"{file}: {what} is for {who} but needs \"{r.Id}\", which only {r.Faction.Id} can research");
            }
        }

        /// <summary>
        /// Evolution forms: no loops (each reported once, as a path); a form of one faction's unit is that
        /// faction's too; and some faction whose units earn experience has a level for each step of the way.
        /// Sets each unit's tier if there are no loops.
        /// </summary>
        private void CheckForms()
        {
            var units = _db.Units;
            bool loops = false;
            foreach (var u in units)
            {
                var path = new List<UnitDef>();
                UnitDef? f = u;
                while (f != null && !path.Contains(f))
                {
                    path.Add(f);
                    f = f.EvolvesFrom;
                }
                // Report a loop from its first unit in data order, which is on it.
                if (f != u || path.Exists(p => p.Index < u.Index)) continue;
                var ids = path.ConvertAll(p => p.Id);
                ids.Add(u.Id);
                _errors.Add($"units.json: evolution loop, each evolves from the next: {string.Join(" -> ", ids)}");
                loops = true;
            }
            if (loops) return;

            int mostLevels = -1;
            foreach (var faction in _db.Factions)
                if (faction.Experience is { } x) mostLevels = Math.Max(mostLevels, x.Levels.Count);
            foreach (var u in units)
            {
                int tier = 0;
                for (var f = u.EvolvesFrom; f != null; f = f.EvolvesFrom) tier++;
                u.Tier = tier;
                if (u.EvolvesFrom is not { } from) continue;
                string what = $"units.json: unit '{u.Id}'";
                if (from.Faction != null && u.Faction != null && u.Faction != from.Faction)
                    _errors.Add($"{what} is for {u.Faction.Id} but evolves from '{from.Id}', which only {from.Faction.Id} have");
                var faction = u.Faction ?? from.Faction;
                if (faction != null && faction.Experience == null)
                    _errors.Add($"{what} evolves from '{from.Id}', but {faction.Id} units do not earn experience (no \"experience\" in factions.json)");
                else if (faction == null && mostLevels < 0)
                    _errors.Add($"{what} evolves from '{from.Id}', but no faction's units earn experience (no \"experience\" in factions.json)");
                else if ((faction?.Experience?.Levels.Count ?? mostLevels) is var levels && levels < tier)
                    _errors.Add($"{what} is {tier} evolutions from a trained unit, so it needs level {tier}, but "
                                + (faction != null ? $"{faction.Id} units have only {levels}" : $"no faction's units have more than {levels}"));
            }
        }

        /// <summary>
        /// Sets each building's tier (how many upgrades it is from one that is placed), if no building is an
        /// upgrade of itself by way of others.
        /// </summary>
        private void CheckUpgrades()
        {
            foreach (var b in _db.Buildings)
            {
                int tier = 0;
                var from = b.UpgradeOf;
                while (from != null && from != b && tier <= _db.Buildings.Count)
                {
                    tier++;
                    from = from.UpgradeOf;
                }
                if (from == null) b.Tier = tier;
                else if (from == b)
                    _errors.Add($"buildings.json: building '{b.Id}' is its own upgrade, by way of '{b.UpgradeOf!.Id}'");
                // A facing goes up beside a wall when that wall's upgrade is finished, and is only ever that.
                if (b.Facing != null && b.UpgradeOf == null)
                    _errors.Add($"buildings.json: building '{b.Id}' has a \"facing\", so it must be the upgrade of another (it is faced when the upgrade is finished)");
                if (b.FacingOf != null && (b.Upgrade != null || b.UpgradeOf != null || b.Facing != null))
                    _errors.Add($"buildings.json: building '{b.Id}' is the facing of '{b.FacingOf.Id}', so it can have no \"upgrade\" or \"facing\" and be no upgrade itself");
            }
            // A facing counts as of the tier of the wall it faces.
            foreach (var b in _db.Buildings)
                if (b.FacingOf != null) b.Tier = b.FacingOf.Tier;
        }

        /// <summary>The content the game itself relies on.</summary>
        /// <summary>A hero level that offers skills offers a choice: two or three of them.</summary>
        private void CheckHeroSkills()
        {
            foreach (var u in _db.Units)
            {
                if (!u.Hero) continue;
                for (int level = 2; level <= HeroSystem.MaxLevel; level++)
                {
                    int n = _db.SkillsAt(u, level).Count;
                    if (n == 1) _errors.Add($"heroskills.json: the {u.Id} has one skill at level {level}; a level offers two or three, a choice");
                    if (n > 3) _errors.Add($"heroskills.json: the {u.Id} has {n} skills at level {level}; a level offers two or three");
                }
            }
        }

        private void CheckRequired()
        {
            if (_db.Factions.Count == 0) _errors.Add("factions.json: there must be at least one faction");
            for (int f = 1; f < _db.Factions.Count; f++)
                if (_db.Factions[f - 1].Preview && !_db.Factions[f].Preview)
                    _errors.Add($"factions.json: {_db.Factions[f].Id} comes after {_db.Factions[f - 1].Id}, still being made (\"preview\"): those come last");
            if (!_db.TryGetBuilding("town_hall", out var hall) || hall.Kind != BuildingKind.TownHall)
                _errors.Add("buildings.json: there must be a building \"town_hall\" of kind town_hall (every player starts with one)");
            else if (hall.Requires.Count > 0 || hall.Faction != null)
                _errors.Add("buildings.json: every faction starts with a town_hall, so it cannot need techs or belong to one faction");
            if (!_db.TryGetUnit("worker", out var worker) || worker.Role != UnitRole.Worker)
                _errors.Add("units.json: there must be a unit \"worker\" with role worker");
        }

        /// <summary>Derived facts: what each building trains, the units every match starts with, each city-state's mercenaries, whether roads need a tech, and the hash.</summary>
        private void Finish()
        {
            foreach (var b in _db.Buildings)
            {
                var trains = new List<string>();
                // An upgrade trains what the building it was upgraded from trains.
                var root = b;
                for (int k = 0; root.UpgradeOf != null && k < _db.Buildings.Count; k++) root = root.UpgradeOf;
                foreach (var u in _db.Units)
                    if (u.TrainedAt == root) trains.Add(u.Id);
                b.Trains = trains.ToArray();
            }
            var bases = new List<UnitDef>();
            var monsters = new List<UnitDef>();
            var wild = new List<UnitDef>();
            var cavern = new List<UnitDef>();
            var game = new List<UnitDef>();
            var vaultGuards = new List<UnitDef>();
            var hauntGuards = new List<UnitDef>();
            foreach (var u in _db.Units)
            {
                var forms = new List<UnitDef>();
                foreach (var f in _db.Units)
                    if (f.EvolvesFrom == u && !f.FromDen) forms.Add(f);
                u.Forms = forms.ToArray();
                if (u.TrainedAt != null && !u.IsTrader && !u.IsHauler && !u.IsBoat) bases.Add(u);
                if (u.Lair is { DuskTree: false, AtStarts: true }) monsters.Add(u);
                if (u.Lair is { DuskTree: false, Count: > 0, Cavern: CavernSpot.None } && !u.IsGame) wild.Add(u);
                if (u.IsGame && u.Lair is { Count: > 0 }) game.Add(u);
                if (u.Lair is { DuskTree: false, Count: > 0, Cavern: not CavernSpot.None }) cavern.Add(u);
                if (u.Lair is { DuskTree: true }) _db.DuskWarden = u;
                if (u.Lair is { Vault: true }) vaultGuards.Add(u);
                if (u.Lair is { Haunt: true }) hauntGuards.Add(u);
            }
            _db.BaseUnits = bases.ToArray();
            _db.StartUnits = bases.FindAll(u => u.InStart && u.Faction == null).ToArray();
            foreach (var f in _db.Factions)
            {
                // Everyone's start units with the faction's own in place of those it replaces (see "replaces").
                var start = new List<UnitDef>();
                foreach (var u in _db.StartUnits) start.Add(f.Own(u));
                f.StartUnits = start.ToArray();
            }
            _db.LairMonsters = monsters.ToArray();
            _db.WildMonsters = wild.ToArray();
            foreach (var u in _db.Units) if (u.Stone != null) _db.AnyStone = true;
            foreach (var u in _db.Units) if (u.Gaze != null) _db.AnyGaze = true;
            foreach (var r in _db.Relics) if (r.Power?.Kind == RelicPowerKind.Petrify) _db.AnyGaze = true; // the basilisk's eye stones as its stare does
            var mimics = new List<UnitDef>();
            foreach (var u in _db.Units) if (u.Mimic != null) mimics.Add(u);
            _db.Mimics = mimics;
            _db.CavernMonsters = cavern.ToArray();
            _db.GameAnimals = game.ToArray();
            _db.VaultGuards = vaultGuards.ToArray();
            _db.HauntGuards = hauntGuards.ToArray();
            foreach (var c in _db.CityStates)
            {
                var hired = new List<UnitDef>();
                foreach (var u in _db.Units)
                    if (u.HiredFrom == c) hired.Add(u);
                c.Mercenaries = hired.ToArray();
            }
            foreach (var t in _db.Techs)
            foreach (var e in t.Effects)
                if (e.Type == TechEffectType.Roads) _db.RoadsNeedTech = true;
            _db.Hash = Hash(_db);
        }

        private static ulong Hash(ContentDb db)
        {
            var h = new Hasher();
            h.Add(db.Factions.Count);
            foreach (var f in db.Factions)
            {
                h.Add(f.Id);
                h.Add(f.TamesMonsters ? 1 : 0);
                h.Add(f.TameMost);
                h.Add((int)f.DuskTree);
                h.Add((int)f.AiStyle);
                h.Add((int)f.Look);
                if (f.Native) h.Add(3300);
                if (f.Preview) h.Add(3301);
                if (f.Souls is { } souls)
                {
                    h.Add(3302);
                    h.Add(souls.Reach); h.Add(souls.PerDeath); h.Add(souls.Hero); h.Add(souls.Hall); h.Add(souls.HallTicks);
                }
                if (f.Wellspring is { } spring) { h.Add(3303); h.Add(spring.Mana); h.Add(spring.Ticks); }
                foreach (var (from, to) in f.UnitReplacements) { h.Add(from.Id); h.Add(to.Id); }
                foreach (var (from, to) in f.BuildingReplacements) { h.Add(from.Id); h.Add(to.Id); }
                if (f.Honour is { } hon)
                {
                    h.Add(3200);
                    h.Add(hon.Assassination); h.Add(hon.HeroSlain); h.Add(hon.Sabotage); h.Add(hon.Scouting);
                    h.Add(hon.ScoutRange); h.Add(hon.BuildingLost); h.Add(hon.HallLost); h.Add(hon.HeroLost);
                    if (hon.Bounty > 0) { h.Add(3201); h.Add(hon.Bounty); }
                }
                if (f.Experience is not { } x)
                {
                    h.Add(-1);
                    continue;
                }
                h.Add(x.Levels.Count);
                foreach (int level in x.Levels) h.Add(level);
                h.Add(x.PerDamage);
                h.Add(x.PerKill);
                h.Add(x.PerBuildSecond);
                h.Add(x.PerMinute);
            }
            h.Add(db.Techs.Count);
            foreach (var t in db.Techs)
            {
                h.Add(t.Id);
                h.Add(t.Faction?.Index ?? -1);
                h.Add(t.Cost);
                if (t.Honour > 0) h.Add(3300 + t.Honour);
                h.Add(t.ResearchTicks);
                h.Add((int)t.Discovery);
                h.Add(t.Requires);
                h.Add(t.Effects.Count);
                foreach (var e in t.Effects)
                {
                    h.Add((int)e.Type);
                    h.Add(e.Amount);
                    h.Add(e.Building?.Index ?? -1);
                    h.Add(e.Role is { } role ? (int)role : -1);
                    h.Add(e.Unit?.Index ?? -1);
                    h.Add((int)e.Reveal);
                    if (e.Percent != 0) h.Add(e.Percent);
                    if (e.Fighters) h.Add(91);
                    if (e.Most != 0 || e.Radius != 0) { h.Add(e.Most); h.Add(e.Radius); }
                }
            }
            h.Add(db.Buildings.Count);
            foreach (var b in db.Buildings)
            {
                h.Add(b.Id);
                h.Add((int)b.Kind);
                h.Add(b.SizeX);
                h.Add(b.SizeZ);
                h.Add(b.WallHeight);
                h.Add((int)b.Wall);
                h.Add((int)b.Footing);
                h.Add((int)b.Roof);
                h.Add(b.Chimney ? 1 : 0);
                h.Add(b.Mound ? 1 : 0);
                h.Add(b.RegrowTicks);
                h.Add(b.Thorns);
                h.Add(b.Cost);
                h.Add(b.BuildTicks);
                h.Add(b.Housing);
                h.Add(b.Storage ? 1 : 0);
                h.Add(b.Raidable ? 1 : 0);
                h.Add(b.WorkerSlots);
                h.Add(b.Sight);
                h.Add(b.Light);
                h.Add(b.FromDen ? 1 : 0);
                h.Add(b.Yield);
                h.Add(b.YieldTicks);
                h.Add(b.GrowTicks);
                h.Add(b.Requires);
                h.Add(b.Faction?.Index ?? -1);
                h.Add(b.Sturdy);
                h.Add(b.Thick ? 1 : 0);
                h.Add(b.Walkway ? 1 : 0);
                h.Add(b.Speed);
                h.Add(b.Upgrade?.Index ?? -1);
                h.Add(b.Facing?.Index ?? -1);
                h.Add(b.Aim);
                h.Add(b.Works);
                h.Add(b.WorkTicks);
                h.Add(b.Shore ? 1 : 0);
                h.Add(b.Plants);
                if (b.Hunts > 0) h.Add(b.Hunts);
                if (b.Mends > 0) h.Add(5000 + b.Mends);
                h.Add(b.Mana);
                h.Add(b.ChannelTicks);
                if (b.Nature is { } nature) { h.Add(nature.Reach); h.Add(nature.Trees); }
                if (b.Pen is { } pd)
                {
                    h.Add(pd.Keeps); h.Add(pd.Speed); h.Add(pd.Trample); h.Add(pd.DownTicks);
                    h.Add(pd.Smash); h.Add(pd.Run); h.Add(pd.TiredTicks); h.Add(pd.Slow);
                }
                if (b.Lens is { } ld)
                {
                    h.Add(ld.EveryTicks); h.Add(ld.Radius); h.Add(ld.Ticks); h.Add(ld.Mana);
                }
            }
            h.Add(db.Units.Count);
            foreach (var u in db.Units)
            {
                h.Add(u.Id);
                h.Add((int)u.Role);
                h.Add(u.Speed.Raw);
                h.Add(u.MaxHp);
                h.Add(u.Cost);
                h.Add(u.TrainTicks);
                h.Add(u.TrainedAt?.Index ?? -1);
                h.Add(u.Requires);
                h.Add(u.Faction?.Index ?? -1);
                h.Add(u.Damage);
                h.Add(u.AttackTicks);
                h.Add(u.Range.Raw);
                h.Add(u.Sight.Raw);
                h.Add(u.Splash.Raw);
                foreach (var r in Enum.GetValues<UnitRole>()) h.Add(u.WeaknessTo(r));
                h.Add((int)u.Attack);
                h.Add((int)u.Body);
                foreach (int a in u.Armour) h.Add(a);
                h.Add(u.Shield);
                h.Add(u.Bleeds ? 1 : 0);
                h.Add(u.Undead ? 1 : 0);
                h.Add(u.Incorporeal);
                h.Add(u.TracksBlood ? 1 : 0);
                h.Add(u.Blast ? 1 : 0);
                h.Add(u.EarthWall ? 1 : 0);
                h.Add(u.IceBridge ? 1 : 0);
                h.Add(u.Chasm ? 1 : 0);
                h.Add(u.GrowForest ? 1 : 0);
                h.Add(u.Heal);
                h.Add(u.NightRegen ? 1 : 0);
                h.Add(u.SearTicks);
                h.Add(u.HealTicks);
                h.Add(u.HealRange.Raw);
                h.Add(u.Regen);
                h.Add(u.Hero ? 1 : 0);
                h.Add(u.Rally.Raw);
                h.Add(u.Steady);
                h.Add(u.Inspire);
                h.Add(u.Volley);
                h.Add(u.Spur);
                h.Add(u.Undermine);
                h.Add(u.Quicken);
                h.Add(u.Hasten);
                h.Add(u.Mire);
                if (u.Greening is { } greening)
                {
                    h.Add(498);
                    h.Add(greening.EveryTicks);
                    h.Add(greening.Radius);
                    h.Add(greening.Most);
                }
                h.Add(u.WorkPercent);
                h.Add(u.EvolvesFrom?.Index ?? -1);
                h.Add(u.FromDen ? 1 : 0);
                h.Add(u.InStart ? 1 : 0);
                h.Add(u.Batch);
                h.Add(u.Burst);
                if (u.Pennable) h.Add(77);
                if (u.DarkSight) h.Add(78);
                if (u.Hearing > 0) h.Add(1000 + u.Hearing);
                if (u.CaveWise) h.Add(79);
                if (u.Flood) h.Add(190);
                if (u.Amphibious) h.Add(191);
                if (u.ColdBlooded) h.Add(192);
                if (u.Camouflage) h.Add(193);
                if (u.Shadowborn) h.Add(194);
                if (u.Assassin > 0) h.Add(2000 + u.Assassin);
                if (u.Honour > 0) h.Add(3400 + u.Honour);
                if (u.Mana > 0) h.Add(3500 + u.Mana);
                if (u.Drums is { } drums)
                {
                    h.Add(drums.Speed);
                    h.Add(drums.Blow);
                    h.Add(drums.ChargeTicks);
                    h.Add(drums.WaitTicks);
                    h.Add(drums.Heard);
                }
                if (u.Web is { } web)
                {
                    h.Add(81);
                    h.Add(web.Pace);
                    h.Add(web.Ticks);
                    h.Add(web.Range.Raw);
                    h.Add(web.EveryTicks);
                }
                if (u.Hobble is { } hobble)
                {
                    h.Add(82);
                    h.Add(hobble.Pace);
                    h.Add(hobble.Ticks);
                }
                if (u.Bewitch is { } bewitch)
                {
                    h.Add(196);
                    h.Add(bewitch.Percent);
                    h.Add(bewitch.Ticks);
                }
                if (u.Gore is { } gore)
                {
                    h.Add(195);
                    h.Add(gore.Run.Raw);
                    h.Add(gore.Blow);
                    h.Add(gore.DownTicks);
                }
                if (u.Mimic is { } mimicDef)
                {
                    h.Add(231);
                    h.Add(mimicDef.Bite); h.Add(mimicDef.HoldTicks); h.Add(mimicDef.Unwary); h.Add(mimicDef.Spot); h.Add(mimicDef.NoticeTicks);
                    h.Add(mimicDef.Guard); h.Add(mimicDef.Leash); h.Add(mimicDef.SettleTicks); h.Add(mimicDef.Mend); h.Add(mimicDef.Chests);
                    h.Add(mimicDef.Share); h.Add(mimicDef.Chest);
                }
                if (u.Ooze is { } oozeDef)
                {
                    h.Add(229);
                    h.Add(oozeDef.Splits?.Index ?? -1); h.Add(oozeDef.Pieces); h.Add(oozeDef.Engulf); h.Add(oozeDef.Digest);
                    h.Add(oozeDef.Corrode); h.Add(oozeDef.Burns); h.Add(oozeDef.Feed);
                }
                if (u.Flight is { } flight)
                {
                    h.Add(197);
                    h.Add(flight.Height);
                    h.Add(flight.LowTicks);
                    h.Add(flight.Snatch ? 1 : 0);
                }
                if (u.Rooted > 0 || u.FallsAsTree)
                {
                    h.Add(86);
                    h.Add(u.Rooted);
                    h.Add(u.FallsAsTree ? 1 : 0);
                }
                if (u.Poison is { } poison)
                {
                    h.Add(83);
                    h.Add(poison.PerSecond);
                    h.Add(poison.Ticks);
                }
                if (u.Carry > 0) h.Add(u.Carry);
                if (u.Seats > 0) h.Add(u.Seats + 1000);
                if (u.Deep) h.Add(87_000);
                if (u.Catch > 0)
                {
                    h.Add(84);
                    h.Add(u.Catch);
                    h.Add(u.FishTicks);
                }
                if (u.IsGame) h.Add(u.Game);
                if (u.Awakening > 0 || u.Bounty.Length > 0)
                {
                    h.Add(u.Awakening);
                    h.Add(u.Brood);
                    h.Add(u.Bounty);
                }
                if (u.Lair is { } lair)
                {
                    h.Add(lair.Pack);
                    h.Add(lair.Guard);
                    h.Add(lair.Leash);
                    h.Add(lair.Reward);
                    h.Add(lair.DuskTree ? 1 : 0);
                    h.Add(lair.Vault ? 1 : 0);
                    h.Add(lair.Haunt ? 1 : 0);
                    h.Add(lair.Biome is { } b ? (int)b : -1);
                    h.Add(lair.Count);
                    h.Add(lair.AtStarts ? 1 : 0);
                    h.Add((int)lair.Cavern);
                    h.Add(lair.Roam);
                    h.Add(lair.Lurk ? 1 : 0);
                    h.Add(lair.Ambush);
                    h.Add(lair.Pass ? 1 : 0);
                    h.Add(lair.Cave ? 1 : 0);
                    h.Add(lair.Perch ? 1 : 0);
                    h.Add(lair.Totem?.Index ?? -1);
                    h.Add(lair.Hunt);
                    h.Add(lair.Rivals.Count);
                    foreach (var r in lair.Rivals) h.Add(r.Index);
                    if (lair.Burrow is { } burrowDef)
                    {
                        h.Add(211);
                        h.Add(burrowDef.Speed.Raw); h.Add(burrowDef.DigTicks); h.Add(burrowDef.Burst); h.Add(burrowDef.Radius);
                        h.Add(burrowDef.Army); h.Add(burrowDef.Warn); h.Add(burrowDef.KnockTicks); h.Add(burrowDef.DazeTicks);
                    }
                    if (lair.Guise is { } guiseDef)
                    {
                        h.Add(212);
                        h.Add(guiseDef.Spot); h.Add(guiseDef.WatchTicks); h.Add(guiseDef.Acts); h.Add(guiseDef.WorkTicks);
                        h.Add(guiseDef.StallTicks); h.Add(guiseDef.Spoil); h.Add(guiseDef.CaughtTicks); h.Add(guiseDef.Town);
                    }
                    if (lair.Rampage is { } rampage)
                    {
                        h.Add(rampage.FirstTicks);
                        h.Add(rampage.StayTicks);
                        h.Add(rampage.RestTicks);
                        h.Add(rampage.GiveUpTicks);
                        h.Add(rampage.Relic?.Index ?? -1);
                    }
                    else h.Add(-1);
                    if (lair.Barrow is { } barrowDef)
                    {
                        h.Add(barrowDef.FirstTicks);
                        h.Add(barrowDef.Range);
                        h.Add(barrowDef.RiteTicks);
                    }
                    if (lair.Waylay is { } waylayDef)
                    {
                        h.Add(waylayDef.FirstTicks);
                        h.Add(waylayDef.EveryTicks);
                        h.Add(waylayDef.Party);
                        h.Add(waylayDef.Range);
                        h.Add(waylayDef.WaitTicks);
                        h.Add(waylayDef.Spring);
                        h.Add(waylayDef.Escort);
                        h.Add(waylayDef.Carry);
                        h.Add(waylayDef.Strike);
                    }
                    if (lair.Coven is { } covenHash)
                    {
                        h.Add(covenHash.FirstTicks);
                        h.Add(covenHash.EveryTicks);
                        h.Add(covenHash.Range);
                        h.Add(covenHash.CastTicks);
                        h.Add(covenHash.Break);
                        h.Add(covenHash.HexTicks);
                        h.Add(covenHash.Cut);
                        h.Add(covenHash.Pace);
                        h.Add(covenHash.Radius);
                        h.Add(covenHash.Army);
                        h.Add(covenHash.Rot);
                        h.Add(covenHash.RotTicks);
                    }
                    if (lair.Necro is { } necroHash)
                    {
                        h.Add(necroHash.FirstTicks);
                        h.Add(necroHash.EveryTicks);
                        h.Add(necroHash.Range);
                        h.Add(necroHash.Blood);
                        h.Add(necroHash.Field);
                        h.Add(necroHash.CastTicks);
                        h.Add(necroHash.Party);
                        h.Add(necroHash.Most);
                        h.Add(necroHash.Guards);
                        h.Add(necroHash.March);
                        h.Add(necroHash.Risen?.Index ?? -1);
                    }
                    if (lair.Warlord is { } war)
                    {
                        h.Add(war.FirstTicks); h.Add(war.RestTicks); h.Add(war.MusterTicks); h.Add(war.Band); h.Add(war.Grow);
                        h.Add(war.Most); h.Add(war.Flee); h.Add(war.Escapes); h.Add(war.GiveUpTicks); h.Add(war.Prepared);
                        h.Add(war.Hardened); h.Add(war.Bounty); h.Add(war.Chiefs.Count);
                        foreach (var c in war.Chiefs) h.Add((int)c.Prey);
                        h.Add(war.Axe?.Index ?? -1); h.Add(war.Shield?.Index ?? -1); h.Add(war.Pike?.Index ?? -1); h.Add(war.Bow?.Index ?? -1);
                        h.Add(war.Relic?.Index ?? -1);
                    }
                    if (lair.Kraken is { } kr)
                    {
                        h.Add(kr.FirstTicks); h.Add(kr.Range); h.Add(kr.RiseTicks); h.Add(kr.Radius); h.Add(kr.GripTicks); h.Add(kr.Crush);
                        h.Add(kr.Break); h.Add(kr.OpenPercent); h.Add(kr.ThrashTicks); h.Add(kr.Lash); h.Add(kr.LashTicks); h.Add(kr.LashReach);
                        h.Add(kr.Hunger); h.Add(kr.Misses); h.Add(kr.GiveUpTicks); h.Add(kr.RestTicks); h.Add(kr.Heal); h.Add(kr.FleePercent); h.Add(kr.Relic?.Index ?? -1);
                    }
                    h.Add(lair.Prizes.Count);
                    foreach (var p in lair.Prizes)
                    {
                        h.Add(p.Faction?.Index ?? -1);
                        h.Add(p.Use.Building?.Index ?? -1);
                        h.Add(p.Use.Form?.Index ?? -1);
                        h.Add(p.Use.Relic?.Index ?? -1);
                    }
                }
                else
                {
                    h.Add(-1);
                }
                h.Add(u.Ride?.Rider.Index ?? -1);
                h.Add(u.Ride?.Becomes.Index ?? -1);
                h.Add(u.HiredFrom?.Index ?? -1);
            }
            h.Add(db.CityStates.Count);
            foreach (var c in db.CityStates)
            {
                h.Add(c.Id);
                h.Add(c.Totem?.Index ?? -1);
                h.Add(c.TotemRespawnTicks);
                h.Add(c.Guards.Count);
                foreach (var g in c.Guards) h.Add(g.Index);
                h.Add(c.GuardReach);
                h.Add(c.GuardRefillTicks);
                h.Add((int)c.TributeGood);
                h.Add(c.TributeAmount);
                h.Add(c.TributeTicks);
                h.Add(c.TributeCaravan?.Index ?? -1);
                h.Add((int)c.Buys);
                h.Add(c.Load);
                h.Add((int)c.Sells);
                h.Add(c.Price);
                h.Add(c.HolderBonus);
                h.Add(c.Pool);
                h.Add(c.RefillTicks);
                h.Add(c.HealRange);
                h.Add(c.Lair?.Index ?? -1);
                h.Add((int)c.Ground);
                h.Add(c.Deep ? 1 : 0);
                h.Add(c.Crossing ? 1 : 0);
                h.Add(c.TollGold);
                h.Add(c.FeudTicks);
                h.Add((int)c.Wall);
                h.Add((int)c.Roof);
                h.Add(c.Wants.Count);
                foreach (var w in c.Wants) { h.Add((int)w.Good); h.Add(w.Amount); h.Add(w.Gold); }
                h.Add(c.OrderEveryTicks);
                h.Add(c.OrderTicks);
            }
            var combat = db.Combat;
            h.Add(combat.Strong.Raw);
            h.Add(combat.Structures.Raw);
            h.Add(combat.Thick.Raw);
            h.Add(combat.RecoveryDelayTicks);
            h.Add(combat.RecoveryPercent.Raw);
            h.Add(combat.HomeRecoveryPercent.Raw);
            h.Add(combat.HomeRange);
            h.Add(combat.BleedShare);
            h.Add(combat.BleedRate);
            h.Add(combat.BleedKills ? 1 : 0);
            h.Add(combat.BloodDays.Raw);
            foreach (var a in Enum.GetValues<UnitRole>())
            {
                h.Add(combat.StrongAgainstStructures(a) ? 1 : 0);
                foreach (var t in Enum.GetValues<UnitRole>()) h.Add(combat.StrongAgainst(a, t) ? 1 : 0);
            }
            h.Add(db.Relics.Count);
            foreach (var r in db.Relics)
            {
                h.Add(r.Id);
                h.Add(r.Hp);
                h.Add(r.Damage);
                h.Add(r.Armour);
                h.Add(r.Hero ? 1 : 0);
                h.Add(r.DropsFrom?.Id ?? "");
                if (r.Power is { } pw)
                {
                    h.Add((int)pw.Kind); h.Add(pw.Radius); h.Add(pw.Percent); h.Add(pw.Speed); h.Add(pw.Ticks); h.Add(pw.EveryTicks);
                }
                if (r.Web is { } web)
                {
                    h.Add(web.Pace);
                    h.Add(web.Ticks);
                }
            }
            h.Add(db.RuinFinds.Count);
            foreach (var f in db.RuinFinds)
            {
                h.Add(f.Id);
                h.Add(f.Relic?.Index ?? -1);
                h.Add(f.Goods);
                h.Add(f.Deep ? 1 : 0);
                h.Add(f.Haunted ? 1 : 0);
                h.Add(f.Shades);
                h.Add(f.Vaults ? 1 : 0);
            }
            h.Add(db.Bands.Count);
            foreach (var b in db.Bands)
            {
                h.Add(b.Id);
                h.Add(b.Workers);
                h.Add(b.Goods);
                h.Add(b.Omen ? 1 : 0);
            }
            h.Add(db.Companies.Count);
            foreach (var c in db.Companies)
            {
                h.Add(c.Id);
                h.Add(c.Leader.Index);
                h.Add(c.Troops.Length);
                foreach (var t in c.Troops) { h.Add(t.Unit.Index); h.Add(t.Count); }
                h.Add(c.Fee);
                h.Add(c.ContractTicks);
                h.Add((int)c.Plan);
                h.Add((int)c.Stance);
                h.Add(c.Formation ? 1 : 0);
                h.Add(c.FallBack);
                h.Add((int)c.Temper);
            }
            h.Add(db.Waves.Count);
            foreach (var w in db.Waves)
            {
                h.Add(w.Id);
                h.Add(w.Boss ? 1 : 0);
                h.Add(w.Repeat ? 1 : 0);
                h.Add(w.Reward);
                h.Add(w.Units.Length);
                foreach (var (u, n) in w.Units) { h.Add(u.Index); h.Add(n); }
            }
            h.Add(db.Quests.Count);
            foreach (var q in db.Quests)
            {
                h.Add(q.Id);
                h.Add((int)q.Kind);
                h.Add(q.Goods);
                h.Add(q.Beasts.Length);
                foreach (var u in q.Beasts) h.Add(u.Index);
                h.Add(q.Guards?.Index ?? -1);
                h.Add(q.Relic?.Index ?? -1);
                h.Add(q.Joins?.Index ?? -1);
                h.Add(q.Count);
            }
            h.Add(db.Leaders.Count);
            foreach (var l in db.Leaders)
            {
                h.Add(l.Id);
                h.Add((int)l.Temperament);
                h.Add(l.Lines.Count);
                foreach (var line in l.Lines) h.Add((int)line.When);
            }
            h.Add(db.Missions.Count);
            foreach (var m in db.Missions)
            {
                h.Add(m.Id);
                h.Add(m.Faction?.Index ?? -1); h.Add(m.Rival?.Index ?? -1);
                h.Add(m.Hero?.Index ?? -1); h.Add(m.KeepHero ? 1 : 0); h.Add(m.Warband); h.Add(m.Goods);
                foreach (var (u, n) in m.Units) { h.Add(u.Index); h.Add(n); }
                h.Add(m.Stages.Count);
                foreach (var st in m.Stages)
                {
                    h.Add((int)st.Goal); h.Add(st.Building?.Index ?? -1); h.Add(st.Count); h.Add(st.Seconds); h.Add(st.Bearing);
                    h.Add(st.Distance); h.Add(st.Radius); h.Add(st.Limit); h.Add(st.Reward); h.Add(st.Forces.Count);
                    foreach (var f in st.Forces)
                    {
                        h.Add(f.Bearing); h.Add(f.Distance); h.Add(f.Along); h.Add(f.Delay); h.Add(f.Trigger); h.Add((int)f.Target);
                        foreach (var (u, n) in f.Units) { h.Add(u.Index); h.Add(n); }
                    }
                }
            }
            h.Add(db.Boons.Count);
            foreach (var b in db.Boons)
            {
                h.Add(b.Id); h.Add(b.Goods); h.Add(b.Valor); h.Add(b.Banners); h.Add(b.Once ? 1 : 0);
                foreach (var (u, n) in b.Units) { h.Add(u.Index); h.Add(n); }
            }
            h.Add(db.Twists.Count);
            foreach (var t in db.Twists)
            {
                h.Add(t.Id);
                h.Add(t.Fog ? 1 : 0); h.Add(t.DayNight ? 1 : 0); h.Add(t.Awakening ? 1 : 0); h.Add(t.WorldEvents ? 1 : 0);
                h.Add(t.RivalGoods); h.Add(t.RivalValor); h.Add(t.LevelUp); h.Add(t.Goods); h.Add(t.MoreOffered); h.Add(t.Banners);
                foreach (var (u, n) in t.RivalUnits) { h.Add(u.Index); h.Add(n); }
            }
            h.Add(db.Blueprints.Count);
            foreach (var b in db.Blueprints)
            {
                h.Add(b.Id); h.Add(b.Faction?.Index ?? -1); h.Add(b.Blueprint.Name); h.Add(b.Blueprint.PiecesText());
            }
            h.Add(db.SurvivalBoons.Count);
            foreach (var b in db.SurvivalBoons)
            {
                h.Add(b.Id); h.Add((int)b.Kind); h.Add(b.Rare ? 1 : 0); h.Add(b.Once ? 1 : 0); h.Add(b.Percent); h.Add(b.Reward);
                h.Add(b.Damage); h.Add(b.Radius); h.Add(b.Every); h.Add(b.Count); h.Add(b.Unit?.Index ?? -1);
            }
            h.Add(db.WaveTwists.Count);
            foreach (var t in db.WaveTwists)
            {
                h.Add(t.Id); h.Add((int)t.Kind); h.Add(t.From); h.Add(t.Percent);
                foreach (var (u, n) in t.Units) { h.Add(u.Index); h.Add(n); }
            }
            h.Add(db.Regions.Count);
            foreach (var r in db.Regions)
            {
                h.Add(r.Id);
                h.Add(r.Start ? 1 : 0); h.Add(r.Final ? 1 : 0);
                h.Add(r.Fog ? 1 : 0); h.Add(r.DayNight ? 1 : 0); h.Add(r.Awakening ? 1 : 0); h.Add(r.WorldEvents ? 1 : 0); h.Add(r.Dominion ? 1 : 0);
                h.Add(r.RivalGoods);
                foreach (var l in r.Links) h.Add(l.Index);
                foreach (var v in r.Rivals) { h.Add(v.Faction.Index); h.Add((int)v.Level); h.Add(v.Leader?.Index ?? -1); }
            }
            h.Add(db.HeroSkills.Count);
            foreach (var k in db.HeroSkills)
            {
                h.Add(k.Id);
                h.Add(k.Hero.Index); h.Add(k.Level); h.Add((int)k.Kind);
                h.Add(k.Count); h.Add(k.Radius); h.Add(k.Percent); h.Add(k.Below); h.Add(k.Ticks); h.Add(k.Amount);
            }
            h.Add(db.Omens.Count);
            foreach (var m in db.Omens)
            {
                h.Add(m.Id);
                h.Add((int)m.Kind);
                h.Add(m.Crystal); h.Add(m.Grow); h.Add(m.Radius); h.Add(m.Damage); h.Add(m.Ticks);
                h.Add(m.Band?.Index ?? -1);
                h.Add(m.Beasts.Length);
                foreach (var u in m.Beasts) h.Add(u.Index);
            }
            h.Add(db.WorldEvents.Count);
            foreach (var w in db.WorldEvents)
            {
                h.Add(w.Id);
                h.Add((int)w.Kind);
                h.Add(w.WarnTicks); h.Add(w.Ticks); h.Add(w.Radius); h.Add(w.Damage); h.Add(w.Count); h.Add(w.Percent); h.Add(w.Guard); h.Add(w.Reward);
                h.Add(w.Beast?.Index ?? -1);
                foreach (var g in w.Lode) { h.Add((int)g.Good); h.Add(g.Amount); }
                foreach (var f in w.Offers) { h.Add((int)f.Give.Good); h.Add(f.Give.Amount); h.Add((int)f.Get.Good); h.Add(f.Get.Amount); h.Add(f.Lots); }
            }
            return h.Value;
        }
    }

    /// <summary>FNV-1a over a sequence of numbers and strings.</summary>
    private sealed class Hasher
    {
        public ulong Value { get; private set; } = 14695981039346656037UL;

        public void Add(long v) => Value = (Value ^ (ulong)v) * 1099511628211UL;

        public void Add(string s)
        {
            Add(s.Length);
            foreach (char c in s) Add(c);
        }

        public void Add(GoodAmount[] cost)
        {
            Add(cost.Length);
            foreach (var c in cost)
            {
                Add((int)c.Good);
                Add(c.Amount);
            }
        }

        public void Add(IReadOnlyList<TechDef> techs)
        {
            Add(techs.Count);
            foreach (var t in techs) Add(t.Index);
        }
    }

    /// <summary>One JSON object being read: typed getters that report problems instead of throwing.</summary>
    private sealed class Obj
    {
        private readonly List<string> _errors;
        private readonly string _what;

        public Obj(List<string> errors, string file, string what, string where, JsonElement e)
        {
            _errors = errors;
            File = file;
            _what = what;
            Where = where;
            E = e;
        }

        public string File { get; }
        /// <summary>What the object is, for messages: "unit 3" until its id is known, then "unit 'archer'".</summary>
        public string Where { get; private set; }
        public JsonElement E { get; }

        public void Error(string message) => _errors.Add($"{File}: {Where}: {message}");

        public bool Has(string key) => E.TryGetProperty(key, out _);

        /// <summary>Reports fields other than these, and fields given twice.</summary>
        public void Keys(params string[] allowed)
        {
            var seen = new List<string>();
            foreach (var p in E.EnumerateObject())
            {
                if (Array.IndexOf(allowed, p.Name) < 0) Error($"unknown field \"{p.Name}\" (fields: {string.Join(", ", allowed)})");
                else if (seen.Contains(p.Name)) Error($"\"{p.Name}\" is given twice");
                else seen.Add(p.Name);
            }
        }

        /// <summary>The object's id, checked; null (and reported) if it is missing or malformed.</summary>
        public string? Id()
        {
            var id = Str("id", true);
            if (id == null) return null;
            if (!IsId(id))
            {
                Error($"id \"{id}\" should be lower case letters, digits and underscores, starting with a letter");
                return null;
            }
            Where = $"{_what} '{id}'";
            return id;
        }

        public string? Str(string key, bool required)
        {
            if (!E.TryGetProperty(key, out var v))
            {
                if (required) Error($"needs \"{key}\"");
                return null;
            }
            if (v.ValueKind != JsonValueKind.String)
            {
                Error($"\"{key}\" should be text in quotes");
                return null;
            }
            return v.GetString();
        }

        public int Int(string key, int min, int max, int fallback, bool required = false)
        {
            if (!E.TryGetProperty(key, out var v))
            {
                if (required) Error($"needs \"{key}\"");
                return fallback;
            }
            if (v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out int n))
            {
                Error($"\"{key}\" should be a whole number");
                return fallback;
            }
            if (n < min || n > max)
            {
                Error($"\"{key}\" is {n}; it should be from {min} to {max}");
                return fallback;
            }
            return n;
        }

        /// <summary>A number that may have decimals, read exactly as written.</summary>
        public Fix64 Decimal(string key, Fix64 min, Fix64 max, Fix64 fallback, bool required = true)
        {
            if (!E.TryGetProperty(key, out var v))
            {
                if (required) Error($"needs \"{key}\"");
                return fallback;
            }
            if (v.ValueKind != JsonValueKind.Number || !Fix64.TryParse(v.GetRawText(), out var f))
            {
                Error($"\"{key}\" should be a number such as 4 or 4.5");
                return fallback;
            }
            if (f < min || f > max)
            {
                Error($"\"{key}\" is {v.GetRawText()}; it should be from {min} to {max}");
                return fallback;
            }
            return f;
        }

        public bool Bool(string key)
        {
            if (!E.TryGetProperty(key, out var v)) return false;
            if (v.ValueKind is JsonValueKind.True or JsonValueKind.False) return v.GetBoolean();
            Error($"\"{key}\" should be true or false");
            return false;
        }

        public T Enum<T>(string key, T fallback, bool required) where T : struct, System.Enum
        {
            var text = Str(key, required);
            if (text == null) return fallback;
            if (TryEnum<T>(text, out var value)) return value;
            Error($"\"{key}\" is \"{text}\", which is not one of: {Names<T>()}");
            return fallback;
        }

        /// <summary>A building material; <paramref name="fallback"/> if the field is not given.</summary>
        public BlockType Material(string key, BlockType fallback)
        {
            var text = Str(key, false);
            if (text == null) return fallback;
            if (TryEnum<BlockType>(text, out var block) && Array.IndexOf(Materials, block) >= 0) return block;
            var names = new List<string>();
            foreach (var m in Materials) names.Add(SnakeName(m));
            Error($"\"{key}\" is \"{text}\", which is not a building material ({string.Join(", ", names)})");
            return fallback;
        }

        /// <summary>What a town square is paved with: grass (the fallback), sand, stone or stone_brick.</summary>
        public BlockType Ground(string key)
        {
            var text = Str(key, false);
            if (text == null) return BlockType.Grass;
            if (TryEnum<BlockType>(text, out var block) && block is BlockType.Grass or BlockType.Stone or BlockType.StoneBrick or BlockType.Sand) return block;
            Error($"\"{key}\" is \"{text}\"; it should be grass, sand, stone or stone_brick");
            return BlockType.Grass;
        }

        /// <summary>A footprint, [x, z] in blocks.</summary>
        public (int X, int Z) Size(string key)
        {
            const int max = 15;
            if (!E.TryGetProperty(key, out var v))
            {
                Error($"needs \"{key}\": [x, z]");
                return (4, 4);
            }
            if (v.ValueKind == JsonValueKind.Array && v.GetArrayLength() == 2
                && v[0].TryGetInt32Safe(out int x) && v[1].TryGetInt32Safe(out int z) && x is >= 1 and <= max && z is >= 1 and <= max)
                return (x, z);
            Error($"\"{key}\" should be [x, z] with each a whole number from 1 to {max}");
            return (4, 4);
        }

        /// <summary>A corner inside a footprint, [x, z] in blocks from the footprint's own corner.</summary>
        public (int X, int Z) Corner(string key)
        {
            const int max = 14;
            if (!E.TryGetProperty(key, out var v))
            {
                Error($"needs \"{key}\": [x, z]");
                return (0, 0);
            }
            if (v.ValueKind == JsonValueKind.Array && v.GetArrayLength() == 2
                && v[0].TryGetInt32Safe(out int x) && v[1].TryGetInt32Safe(out int z) && x is >= 0 and <= max && z is >= 0 and <= max)
                return (x, z);
            Error($"\"{key}\" should be [x, z] with each a whole number from 0 to {max}");
            return (0, 0);
        }

        /// <summary>Goods and amounts, as in <c>{ "wood": 30, "stone": 10 }</c>, in the order written.</summary>
        public GoodAmount[] Cost(string key)
        {
            if (!E.TryGetProperty(key, out var v)) return Array.Empty<GoodAmount>();
            if (v.ValueKind != JsonValueKind.Object)
            {
                Error($"\"{key}\" should be goods and amounts, such as {{ \"wood\": 30 }}");
                return Array.Empty<GoodAmount>();
            }
            var list = new List<GoodAmount>();
            foreach (var p in v.EnumerateObject())
            {
                if (!TryEnum<Good>(p.Name, out var good))
                {
                    Error($"\"{key}\" has \"{p.Name}\", which is not a good (goods: {Names<Good>()})");
                    continue;
                }
                if (!p.Value.TryGetInt32Safe(out int n) || n < 1 || n > 100000)
                {
                    Error($"\"{key}\": {p.Name} should be a whole number from 1 to 100000");
                    continue;
                }
                if (list.Exists(g => g.Good == good))
                {
                    Error($"\"{key}\" has {p.Name} twice");
                    continue;
                }
                list.Add(new GoodAmount(good, n));
            }
            return list.ToArray();
        }

        /// <summary>A list of whole numbers, as in <c>[ 150, 400 ]</c>; empty (and reported) if it is malformed.</summary>
        public List<int> IntList(string key, int min, int max)
        {
            var list = new List<int>();
            if (!E.TryGetProperty(key, out var v)) return list;
            if (v.ValueKind != JsonValueKind.Array)
            {
                Error($"\"{key}\" should be a list of whole numbers, such as [ 150, 400 ]");
                return list;
            }
            foreach (var item in v.EnumerateArray())
            {
                if (item.TryGetInt32Safe(out int n) && n >= min && n <= max)
                {
                    list.Add(n);
                    continue;
                }
                Error($"\"{key}\" should list whole numbers from {min} to {max}");
                return new List<int>();
            }
            return list;
        }

        /// <summary>
        /// Roles and percentages, as in <c>{ "caster": 50 }</c>, indexed by <see cref="UnitRole"/>; null if the
        /// field is missing or names no role.
        /// </summary>
        public int[]? RolePercents(string key, int min, int max)
        {
            if (!E.TryGetProperty(key, out var v)) return null;
            if (v.ValueKind != JsonValueKind.Object)
            {
                Error($"\"{key}\" should be roles and percentages, such as {{ \"caster\": 50 }}");
                return null;
            }
            var percents = new int[CombatRules.RoleCount];
            bool any = false;
            foreach (var p in v.EnumerateObject())
            {
                if (!TryEnum<UnitRole>(p.Name, out var role))
                {
                    Error($"\"{key}\" has \"{p.Name}\", which is not a role (roles: {Names<UnitRole>()})");
                    continue;
                }
                if (!p.Value.TryGetInt32Safe(out int n) || n < min || n > max)
                {
                    Error($"\"{key}\": {p.Name} should be a whole number from {min} to {max}");
                    continue;
                }
                if (percents[(int)role] != 0)
                {
                    Error($"\"{key}\" has {p.Name} twice");
                    continue;
                }
                percents[(int)role] = n;
                any = true;
            }
            return any ? percents : null;
        }

        /// <summary>One id or a list of ids.</summary>
        public List<string> Ids(string key)
        {
            var list = new List<string>();
            if (!E.TryGetProperty(key, out var v)) return list;
            if (v.ValueKind == JsonValueKind.String)
            {
                list.Add(v.GetString()!);
            }
            else if (v.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in v.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String) list.Add(item.GetString()!);
                    else Error($"\"{key}\" should list ids in quotes");
                }
            }
            else
            {
                Error($"\"{key}\" should be an id, or a list of ids: [ \"a\", \"b\" ]");
            }
            return list;
        }
    }
}

internal static class JsonElementExtensions
{
    /// <summary>TryGetInt32 that is false (rather than throwing) for values that are not numbers.</summary>
    public static bool TryGetInt32Safe(this JsonElement e, out int value)
    {
        value = 0;
        return e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out value);
    }
}
