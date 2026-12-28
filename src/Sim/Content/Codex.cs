using System;
using System.Collections.Generic;
using System.Text;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Content;

/// <summary>The encyclopedia's tabs (issue #412).</summary>
public enum CodexSection : byte
{
    /// <summary>Everything a player can train, evolve, tame into or hire.</summary>
    Units,
    /// <summary>Everything a player can build or upgrade to.</summary>
    Buildings,
    Techs,
    /// <summary>The monsters, beasts and game of the wilds.</summary>
    Wilds,
    /// <summary>How the game's systems work: the first-time hints' longer pages (see <see cref="Tutorial.Hints"/>).</summary>
    Guide,
}

/// <summary>An entry another entry points to, which the encyclopedia opens when it is clicked.</summary>
public sealed record CodexLink(CodexSection Section, string Id, string Name);

/// <summary>
/// One line of an entry's page: a label ("Cost", "Trained at"), its text, and any entries it points to (shown after the
/// text, each clickable).
/// </summary>
public sealed record CodexFact(string Label, string Text, IReadOnlyList<CodexLink> Links)
{
    public CodexFact(string label, string text) : this(label, text, Array.Empty<CodexLink>()) { }
}

/// <summary>
/// One page of the encyclopedia, built from a unit, building or tech definition: its name, the picture the game shows
/// for it (<see cref="Icon"/>, or the role badge for a unit), a one-line summary for the list, the data's description and
/// the fact lines.
/// </summary>
public sealed class CodexEntry
{
    public required CodexSection Section { get; init; }
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>The picture's name for buildings and techs (see the game's <c>UiIcons</c>); empty for units, drawn by their role.</summary>
    public string Icon { get; init; } = "";
    /// <summary>For units: the role, whose badge is its picture.</summary>
    public UnitRole Role { get; init; }
    /// <summary>The faction it belongs to, or null for everyone's.</summary>
    public FactionDef? Faction { get; init; }
    /// <summary>A few words under the name in the list: the role, the kind of building, or what the tech costs.</summary>
    public required string Summary { get; init; }
    public string Description { get; init; } = "";
    public required IReadOnlyList<CodexFact> Facts { get; init; }
    /// <summary>More words the search finds it by (guide pages).</summary>
    public string Keywords { get; init; } = "";

    public CodexLink Link => new(Section, Id, Name);

    /// <summary>The fact with this label, or null.</summary>
    public CodexFact? Fact(string label)
    {
        foreach (var f in Facts)
            if (f.Label == label) return f;
        return null;
    }
}

/// <summary>
/// The encyclopedia's pages (issue #412), built from the loaded content so that new units, buildings and techs show up
/// with no extra work: <see cref="Entries"/> lists a tab's pages for one faction (or all), <see cref="Find"/> builds
/// one. Read-only and outside the simulation: nothing here changes a match.
/// </summary>
public static class Codex
{
    /// <summary>
    /// The tab's pages in data order (units: a faction's own first, hired ones last): for <paramref name="faction"/> only those its players can have (everyone's, less
    /// those it has its own in place of, and its own), or with no faction every one.
    /// </summary>
    public static List<CodexEntry> Entries(ContentDb db, CodexSection section, FactionDef? faction = null)
    {
        var list = new List<CodexEntry>();
        switch (section)
        {
            case CodexSection.Units:
                // A faction's own units first, then everyone's, then those hired from city-states; each in data order.
                for (int pass = 0; pass < 3; pass++)
                    foreach (var u in db.Units)
                        if (IsPlayerUnit(u) && (faction == null || Has(faction, u)) && UnitGroup(u) == pass) list.Add(Unit(db, u));
                break;
            case CodexSection.Wilds:
                foreach (var u in db.Units)
                    if (u.Role == UnitRole.Monster) list.Add(Unit(db, u));
                break;
            case CodexSection.Buildings:
                foreach (var b in db.Buildings)
                    if (IsPlayerBuilding(b) && (faction == null || Has(faction, b))) list.Add(Building(db, b));
                break;
            case CodexSection.Techs:
                foreach (var t in db.Techs)
                    if (faction == null || t.Faction == null || t.Faction == faction) list.Add(Tech(db, t));
                break;
            case CodexSection.Guide:
                foreach (var h in Tutorial.Hints.All) list.Add(Guide(h));
                break;
        }
        return list;
    }

    /// <summary>The page for <paramref name="id"/> in the tab, or null if there is none.</summary>
    public static CodexEntry? Find(ContentDb db, CodexSection section, string id) => section switch
    {
        CodexSection.Units or CodexSection.Wilds => db.TryGetUnit(id, out var u) ? Unit(db, u) : null,
        CodexSection.Buildings => db.TryGetBuilding(id, out var b) ? Building(db, b) : null,
        CodexSection.Guide => Tutorial.Hints.Find(id) is { } h ? Guide(h) : null,
        _ => db.TryGetTech(id, out var t) ? Tech(db, t) : null,
    };

    /// <summary>
    /// Whether the entry matches what was typed in the search box: every word of it is in the name, summary, description,
    /// role, faction or kind, or the name of an entry it links to, ignoring case (not in the other facts, so "cavalry"
    /// finds riders, not everything weak against them). An empty search matches everything.
    /// </summary>
    public static bool Matches(CodexEntry entry, string query)
    {
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0) return true;
        var text = new StringBuilder(entry.Name).Append(' ').Append(entry.Summary).Append(' ').Append(entry.Description).Append(' ').Append(entry.Keywords);
        foreach (var f in entry.Facts)
        {
            if (f.Label is "Role" or "Faction" or "Kind" or "Where" or "In short") text.Append(' ').Append(f.Text);
            foreach (var l in f.Links) text.Append(' ').Append(l.Name);
        }
        string all = text.ToString();
        foreach (var w in words)
            if (all.IndexOf(w, StringComparison.OrdinalIgnoreCase) < 0) return false;
        return true;
    }

    /// <summary>A guide page: how one of the game's systems works, from its first-time hint.</summary>
    public static CodexEntry Guide(Tutorial.HintDef h) => new()
    {
        Section = CodexSection.Guide,
        Id = h.Id,
        Name = h.Title,
        Icon = h.Icon,
        Summary = h.Where.Length > 0 ? Capital(h.Where) : "How it works",
        Description = h.Guide,
        Keywords = h.Keywords,
        Facts = new CodexFact[]
        {
            new("In short", h.Text),
            new("Where", Capital(h.Where)),
        },
    };

    private static int UnitGroup(UnitDef u) => u.HiredFrom != null ? 2 : u.Faction != null ? 0 : 1;

    /// <summary>A unit a player can have: not a monster (those are in the wilds).</summary>
    public static bool IsPlayerUnit(UnitDef u) => u.Role != UnitRole.Monster;

    /// <summary>A building a player can have: not a city-state's totem.</summary>
    public static bool IsPlayerBuilding(BuildingDef b) => b.Kind != BuildingKind.Totem;

    /// <summary>Whether players of the faction can have the unit: everyone's that it has no own unit in place of, or its own.</summary>
    public static bool Has(FactionDef faction, UnitDef u) =>
        (u.Faction == null || u.Faction == faction) && !faction.Replaces(u);

    /// <summary>Whether players of the faction can have the building: everyone's that it has no own building in place of, or its own.</summary>
    public static bool Has(FactionDef faction, BuildingDef b) =>
        (b.Faction == null || b.Faction == faction) && !faction.Replaces(b);

    // ---- Units ----

    /// <summary>A unit's page.</summary>
    public static CodexEntry Unit(ContentDb db, UnitDef u)
    {
        var facts = new List<CodexFact>();
        var rules = db.Combat;
        bool wild = u.Role == UnitRole.Monster;
        string job = rules.Job(u.Role);
        if (u.IsGame) facts.Add(new("Role", "Game: hunted for food, never fights back"));
        else facts.Add(new("Role", job.Length > 0 ? $"{Capital(RoleName(u.Role))}: {job}" : Capital(RoleName(u.Role))));
        if (u.Faction != null) facts.Add(new("Faction", u.Faction.Name));

        // Where it comes from.
        string cost = Cost(u.Cost, u.Mana, u.Honour);
        if (u.TrainedAt != null)
        {
            string how = u.Batch > 1 ? $"{u.Batch} hatch at a time, in {Seconds(u.TrainTicks)}" : $"in {Seconds(u.TrainTicks)}";
            facts.Add(new("Cost", cost.Length > 0 ? $"{cost} ({how})" : how));
            facts.Add(new("Trained at", "", new[] { Link(u.TrainedAt) }));
        }
        else if (u.HiredFrom != null)
        {
            if (cost.Length > 0) facts.Add(new("Cost", cost));
            facts.Add(new("Hired from", $"the {u.HiredFrom.Name}, once you hold its town"));
        }
        if (u.Requires.Count > 0) facts.Add(new("Needs", "", Links(u.Requires)));
        if (u.EvolvesFrom != null)
            facts.Add(new("Evolves from", u.FromDen ? "taken at a cleared den by" : "", new[] { Link(u.EvolvesFrom) }));
        var riddenFrom = new List<CodexLink>();
        string rider = "";
        foreach (var m in db.Units)
            if (m.Ride is { } ride && ride.Becomes == u)
            {
                riddenFrom.Add(Link(m));
                rider = ride.Rider.Name;
            }
        if (riddenFrom.Count > 0) facts.Add(new("Rides", $"a {Lower(rider)} who mounts a beaten", riddenFrom));
        if (u.Forms.Count > 0) facts.Add(new("Evolves into", "", Links(u.Forms)));
        if (u.Ride is { } r) facts.Add(new("Ridden", $"a beaten one makes an Orc {Lower(r.Rider.Name)} into a", new[] { Link(r.Becomes) }));
        if (wild && !u.IsGame && u.Lair is { } lair)
        {
            facts.Add(new("Lair", $"packs of {lair.Pack}, guarding {lair.Guard} blocks round their lair"));
            if (lair.Reward.Length > 0) facts.Add(new("Reward", Goods(lair.Reward) + " for clearing the lair"));
            if (lair.Lore.Length > 0 && u.Description.Length == 0) facts.Add(new("Lore", lair.Lore));
        }
        if (u.Bounty.Length > 0) facts.Add(new("Bounty", Goods(u.Bounty) + " for each one killed"));
        if (u.Game.Length > 0) facts.Add(new("Hunted for", Goods(u.Game)));
        if (u.Stone is { } stone)
            facts.Add(new("Stone", $"a statue by day: {stone.Blades}% from blades and arrows, {stone.Crush}% from crushing blows; "
                + $"cracks awake in {Seconds(stone.CrackTicks)}" + (stone.Dive > 0 ? $"; its first blow from a dive deals {stone.Dive}% more and knocks its prey down" : "")));

        // How it fights.
        facts.Add(new("Hit points", Int(u.MaxHp)));
        if (u.CanAttack)
        {
            string hits = $"{u.Damage} {AttackName(u.Attack)} every {Seconds(u.AttackTicks)}";
            if (u.IsRanged) hits += $", at up to {Number(u.Range)} blocks";
            if (u.MinRange > Fix64.Zero) hits += $" (not closer than {Number(u.MinRange)})";
            if (u.Splash > Fix64.Zero) hits += $", hitting all within {Number(u.Splash)} blocks of the target";
            facts.Add(new("Damage", hits));
        }
        else facts.Add(new("Damage", "does not fight"));
        facts.Add(new("Speed", $"{Number(u.Speed)} blocks a second"));
        facts.Add(new("Sight", $"{Number(u.Sight)} blocks"));
        if (u.CanAttack && !wild)
        {
            var strong = new List<string>();
            foreach (var role in Roles())
                if (rules.StrongAgainst(u.Role, role)) strong.Add(Plural(role));
            if (rules.StrongAgainstStructures(u.Role)) strong.Add("buildings");
            if (strong.Count > 0) facts.Add(new("Strong against", Capital(List(strong))));
        }
        var weak = new List<string>();
        foreach (var role in Roles())
            if (rules.StrongAgainst(role, u.Role)) weak.Add(Plural(role));
        if (weak.Count > 0 && !wild) facts.Add(new("Weak against", Capital(List(weak))));
        var extra = new List<string>();
        foreach (var role in Roles())
            if (u.WeaknessTo(role) > 0) extra.Add($"{u.WeaknessTo(role)}% more from {Plural(role)}");
        if (extra.Count > 0) facts.Add(new("Takes", Capital(List(extra))));
        var traits = Traits(u);
        if (traits.Count > 0) facts.Add(new("Traits", string.Join(". ", traits) + "."));

        return new CodexEntry
        {
            Section = wild ? CodexSection.Wilds : CodexSection.Units,
            Id = u.Id,
            Name = u.Name,
            Role = u.Role,
            Faction = u.Faction,
            Summary = UnitSummary(u),
            Description = u.Description.Length > 0 ? u.Description : (u.Lair?.Lore ?? ""),
            Facts = facts,
        };
    }

    private static string UnitSummary(UnitDef u)
    {
        string role = Capital(RoleName(u.Role));
        if (u.Hero) return role + ", hero";
        if (u.Colossus != null) return "Colossus";
        if (u.EvolvesFrom != null) return $"{role}, from the {Lower(u.EvolvesFrom.Name)}";
        if (u.HiredFrom != null) return $"{role}, hired from the {u.HiredFrom.Name}";
        if (u.Role == UnitRole.Monster && u.IsGame) return "Game";
        return role;
    }

    /// <summary>What sets the unit apart, in short sentences without full stops.</summary>
    internal static List<string> Traits(UnitDef u)
    {
        var t = new List<string>();
        if (u.Hero) t.Add("A hero: one of a kind, and never breaks and runs");
        if (u.Colossus != null) t.Add("A colossus: one of a kind, towering; never breaks, runs or sleeps, and topples on whoever is under it when it falls");
        if (u.Heal > 0) t.Add($"Heals the most hurt ally within {Number(u.HealRange)} blocks by {u.Heal} every {Seconds(u.HealTicks)}");
        if (u.Regen > 0) t.Add($"Regenerates {u.Regen}% of its hit points a second" + (u.NightRegen ? " out of the daylight" : ""));
        var spells = new List<string>();
        if (u.EarthWall) spells.Add("Earth Wall");
        if (u.IceBridge) spells.Add("Ice Bridge");
        if (u.Chasm) spells.Add("Chasm");
        if (u.GrowForest) spells.Add("Grow Forest");
        if (u.Flood) spells.Add("Flood");
        if (spells.Count > 0) t.Add("Casts " + List(spells));
        if (u.Rally > Fix64.Zero)
        {
            string near = $"within {Number(u.Rally)} blocks";
            if (u.Steady > 0) t.Add($"Steadies your units {near}: they lose {u.Steady}% less morale");
            if (u.Volley > 0) t.Add($"Your ranged units {near} deal {u.Volley}% more damage");
            if (u.Spur > 0) t.Add($"Your riders {near} move {u.Spur}% faster");
            if (u.Undermine > 0) t.Add($"Your sappers {near} work {u.Undermine}% faster");
            if (u.Quicken > 0) t.Add($"Your casters {near} cast again {u.Quicken}% sooner");
            if (u.Hasten > 0) t.Add($"Your workers {near} work {u.Hasten}% faster");
            if (u.Mire > 0) t.Add($"Your brood {near} regenerate {u.Mire}% faster, as if in the water");
        }
        if (u.Greening is { } green) t.Add($"The wood answers it: while it stands still a tree springs up within {green.Radius} blocks every {green.EveryTicks / Simulation.TicksPerSecond} seconds, until {green.Most} stand there");
        if (u.Drums != null) t.Add($"Beats the charge: your units in earshot walk {u.Drums.Speed}% faster");
        if (u.Assassin > 0) t.Add($"An assassin: deals workers, casters and heroes {u.Assassin}% damage");
        if (u.Camouflage) t.Add("Hidden while it stands still");
        if (u.Amphibious) t.Add("Amphibious: wades as fast as it walks and hides in the water");
        if (u.ColdBlooded) t.Add("Cold-blooded: slower and weaker at night and in the hills");
        if (u.Shadowborn) t.Add("Shadowborn: weaker in daylight, stronger in the shadowed wilds");
        if (u.DarkSight) t.Add("Sees in the dark");
        if (u.Hearing > 0) t.Add($"Hears units underground within {u.Hearing} blocks");
        if (u.Lobs) t.Add("Shoots in a high arc, over walls and hills");
        if (u.Blast) t.Add("Its blasts break thick walls and topple what stands on them");
        if (u.BuildingsOnly) t.Add("Attacks only buildings");
        if (u.Machine) t.Add("A machine: never bleeds, breaks or runs");
        if (u.Poison is { } p) t.Add($"Poisons: {p.PerSecond} hit points a second for {Seconds(p.Ticks)}");
        if (u.Web != null) t.Add("Its webs hold its prey fast");
        if (u.Hobble != null) t.Add("Its bite hobbles");
        if (u.Fear > 0) t.Add($"Each hit takes {u.Fear} morale");
        if (u.Burst > 0) t.Add($"Strikes {u.Burst}% harder just after coming up out of the ground");
        if (u.WorkPercent != 100) t.Add($"Works at {u.WorkPercent}% speed");
        if (u.Carry > 0) t.Add($"Carries {u.Carry} goods a load");
        if (u.Seats > 0) t.Add($"Carries {u.Seats} units across water");
        if (u.IsFisher) t.Add($"Fishes {u.Catch} food every {Seconds(u.FishTicks)}");
        if (u.Awakening > 0) t.Add("Comes with the waking of the dark power");
        return t;
    }

    // ---- Buildings ----

    /// <summary>A building's page.</summary>
    public static CodexEntry Building(ContentDb db, BuildingDef b)
    {
        var facts = new List<CodexFact>();
        facts.Add(new("Kind", KindName(b.Kind)));
        if (b.Faction != null) facts.Add(new("Faction", b.Faction.Name));
        string cost = Cost(b.Cost, 0, 0);
        string time = $"{Seconds(b.BuildTicks)} to build";
        facts.Add(new("Cost", cost.Length > 0 ? $"{cost} ({time})" : time));
        if (b.Requires.Count > 0) facts.Add(new("Needs", "", Links(b.Requires)));
        if (b.UpgradeOf != null) facts.Add(new("Upgraded from", "", new[] { Link(b.UpgradeOf) }));
        if (b.Upgrade != null) facts.Add(new("Upgrades to", "", new[] { Link(b.Upgrade) }));
        facts.Add(new("Size", $"{b.SizeX} by {b.SizeZ} blocks"));
        if (b.Sturdy > 1) facts.Add(new("Sturdy", $"{b.Sturdy} times as hard to knock down as most buildings"));
        if (b.Thick) facts.Add(new("Thick", "only siege, sappers and blasts hurt it much"));
        if (b.Housing > 0) facts.Add(new("Houses", Int(b.Housing)));
        if (b.Storage) facts.Add(new("Storage", "workers bring goods here"));
        if (b.Trains.Length > 0)
        {
            var trains = new List<CodexLink>();
            foreach (var id in b.Trains)
                if (db.TryGetUnit(id, out var u)) trains.Add(Link(u));
            if (trains.Count > 0) facts.Add(new("Trains", "", trains));
        }
        if (b.Works.Length > 0) facts.Add(new("Works", $"{Goods(b.Works)} every {Seconds(b.WorkTicks)} of work"));
        if (b.Yield.Length > 0) facts.Add(new("Yields", $"{Goods(b.Yield)} every {Seconds(b.YieldTicks)}"));
        if (b.Kind == BuildingKind.Smelter) facts.Add(new("Makes", "iron from iron ore and coal its worker brings"));
        if (b.MakeTicks > 0) facts.Add(new("Makes", $"{Economy.Goods.Name(b.Makes)} from {Economy.Goods.Name(b.Takes)}, one every {Seconds(b.MakeTicks)}"));
        if (b.Mana > 0 && b.ChannelTicks > 0) facts.Add(new("Channels", $"{b.Mana} mana from each crystal, over {Seconds(b.ChannelTicks)}"));
        if (b.WorkerSlots > 0) facts.Add(new("Workers", Int(b.WorkerSlots)));
        if (b.Speed != 100) facts.Add(new("Speed", $"works at {b.Speed}%"));
        if (b.Hearing > 0) facts.Add(new("Hears", $"units underground within {b.Hearing} blocks"));
        if (b.Light > 0) facts.Add(new("Light", $"lights {b.Light} blocks round it by night"));
        if (b.Aim > 0) facts.Add(new("Aim", $"{b.Aim}% of the misses of those posted on it in the dark and bad weather land after all"));
        if (b.Mends > 0) facts.Add(new("Mends", $"{b.Mends} hit points a second to your units near it"));
        facts.Add(new("Sight", $"{b.Sight} blocks"));
        return new CodexEntry
        {
            Section = CodexSection.Buildings,
            Id = b.Id,
            Name = b.Name,
            Icon = b.Icon.Length > 0 ? b.Icon : b.Id,
            Faction = b.Faction,
            Summary = b.UpgradeOf != null ? $"{KindName(b.Kind)}, from the {Lower(b.UpgradeOf.Name)}" : KindName(b.Kind),
            Description = KindText(b.Kind),
            Facts = facts,
        };
    }

    /// <summary>The kind of building in a few words.</summary>
    public static string KindName(BuildingKind kind)
    {
        // Split the enum's name into words: ListeningPost -> "Listening post".
        string name = kind.ToString();
        var s = new StringBuilder();
        for (int i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i])) s.Append(' ').Append(char.ToLowerInvariant(name[i]));
            else s.Append(name[i]);
        }
        return s.ToString();
    }

    /// <summary>What a kind of building is for, in a sentence.</summary>
    public static string KindText(BuildingKind kind) => kind switch
    {
        BuildingKind.TownHall => "The heart of a town: it stores goods, houses people, trains workers and researches techs. Lose your last one and you are out.",
        BuildingKind.Storehouse => "Workers carry what they gather to the nearest storage. Goods inside can be captured or burned by raiders.",
        BuildingKind.House => "Raises how many people you can have.",
        BuildingKind.Farm => "A field that a worker farms for food. Units walk across it.",
        BuildingKind.Smelter => "Turns iron ore and coal into iron; its worker hauls in what it needs and carries the iron out.",
        BuildingKind.Barracks => "Trains soldiers.",
        BuildingKind.Wall => "A stretch of wall, laid along a line a column at a time. Walls come in tiers, upgraded where they stand.",
        BuildingKind.Gate => "A gate in a wall: your units walk through it, everyone else finds it shut.",
        BuildingKind.Light => "Lights the ground round it from dusk to dawn, so units see and aim there.",
        BuildingKind.Bridge => "A deck laid level across water or a drop. Anyone walks over it; knock out the deck and it falls.",
        BuildingKind.Tower => "Taller than a wall, with a deck on top where ranged units are posted. It sees far.",
        BuildingKind.Quarry => "Workers work it for its goods and carry them to storage. It never runs out.",
        BuildingKind.Shrine => "Its worker brings crystal from storage and it channels each one into mana for spells.",
        BuildingKind.GreatWork => "A faction's great work. It stands only in the deep caves; keep it standing 5 minutes once finished and you win.",
        BuildingKind.Workshop => "Its worker brings one good from storage and carries back what it makes from it.",
        BuildingKind.ListeningPost => "A watchman listens at the ground, so you see units in tunnels and caves near it.",
        BuildingKind.Orchard => "Fruit trees that bear food with nobody working them, and screen sight and shots once grown.",
        BuildingKind.Pen => "Keeps your tamed beasts, to loose them as a stampede.",
        BuildingKind.Lens => "A great crystal you aim anywhere on the map to see there for a while, through the fog.",
        BuildingKind.Infirmary => "Your units near it heal as they would at home, and their wounds are bound.",
        BuildingKind.Market => "Buy and sell goods for gold. Prices rise as you buy and fall as you sell, then settle back.",
        _ => "",
    };

    // ---- Techs ----

    /// <summary>A tech's page.</summary>
    public static CodexEntry Tech(ContentDb db, TechDef t)
    {
        var facts = new List<CodexFact>();
        if (t.Faction != null) facts.Add(new("Faction", t.Faction.Name));
        string cost = Cost(t.Cost, 0, t.Honour);
        string time = $"{Seconds(t.ResearchTicks)} to research";
        facts.Add(new("Cost", cost.Length > 0 ? $"{cost} ({time})" : time));
        if (t.Requires.Count > 0) facts.Add(new("Needs", "", Links(t.Requires)));
        if (t.Discovery != Discovery.None) facts.Add(new("Discovery", DiscoveryText(t.Discovery)));
        var unlocks = new List<CodexLink>();
        foreach (var u in db.Units)
            if (Contains(u.Requires, t)) unlocks.Add(Link(u));
        foreach (var b in db.Buildings)
            if (Contains(b.Requires, t)) unlocks.Add(Link(b));
        if (unlocks.Count > 0) facts.Add(new("Unlocks", "", unlocks));
        var next = db.LeadsTo(t);
        if (next.Count > 0) facts.Add(new("Leads to", "", Links(next)));
        return new CodexEntry
        {
            Section = CodexSection.Techs,
            Id = t.Id,
            Name = t.Name,
            Icon = t.Icon.Length > 0 ? t.Icon : t.Id,
            Faction = t.Faction,
            Summary = (t.Discovery != Discovery.None ? "Discovery tech" : t.Faction != null ? $"{t.Faction.Name} tech" : "Tech")
                      + (cost.Length > 0 ? ": " + cost : ""),
            Description = t.Description,
            Facts = facts,
        };
    }

    private static string DiscoveryText(Discovery d) => d switch
    {
        Discovery.Ruin => "opens once your units have searched an old ruin",
        Discovery.Lair => "opens once your units have cleared a monster lair",
        Discovery.Town => "opens once you have taken a city-state's town",
        Discovery.Giant => "opens once your units have beaten a stone giant guarding a pass",
        Discovery.Deeps => "opens once one of your units has set foot in the deep caves",
        Discovery.Crystal => "opens once one of your units has dug crystal",
        Discovery.Gargoyles => "opens once your units have cleared a gargoyle roost",
        _ => "",
    };

    // ---- Text ----

    private static CodexLink Link(UnitDef u) => new(u.Role == UnitRole.Monster ? CodexSection.Wilds : CodexSection.Units, u.Id, u.Name);
    private static CodexLink Link(BuildingDef b) => new(CodexSection.Buildings, b.Id, b.Name);
    private static CodexLink Link(TechDef t) => new(CodexSection.Techs, t.Id, t.Name);

    private static List<CodexLink> Links(IReadOnlyList<UnitDef> units)
    {
        var list = new List<CodexLink>();
        foreach (var u in units) list.Add(Link(u));
        return list;
    }

    private static List<CodexLink> Links(IReadOnlyList<TechDef> techs)
    {
        var list = new List<CodexLink>();
        foreach (var t in techs) list.Add(Link(t));
        return list;
    }

    private static bool Contains(IReadOnlyList<TechDef> list, TechDef tech)
    {
        foreach (var t in list)
            if (t == tech) return true;
        return false;
    }

    /// <summary>The roles a unit can be strong or weak against, in the table's order.</summary>
    private static IEnumerable<UnitRole> Roles()
    {
        foreach (var role in Enum.GetValues<UnitRole>()) yield return role;
    }

    /// <summary>A role's name in lower case: "line infantry".</summary>
    public static string RoleName(UnitRole role) => role switch
    {
        UnitRole.LineInfantry => "line infantry",
        UnitRole.HeavyInfantry => "heavy infantry",
        UnitRole.Trader => "caravan",
        UnitRole.Hauler => "cart",
        _ => role.ToString().ToLowerInvariant(),
    };

    private static string Plural(UnitRole role) => role switch
    {
        UnitRole.LineInfantry => "line infantry",
        UnitRole.HeavyInfantry => "heavy infantry",
        UnitRole.Cavalry => "cavalry",
        UnitRole.Siege => "siege engines",
        UnitRole.Ranged => "ranged units",
        UnitRole.Trader => "caravans",
        UnitRole.Hauler => "carts",
        _ => RoleName(role) + "s",
    };

    private static string AttackName(AttackKind kind) => kind switch
    {
        AttackKind.Pierce => "piercing",
        AttackKind.Crush => "crushing",
        _ => "slashing",
    };

    /// <summary>Goods with mana and clan honour after them: "40 food, 20 wood, 30 mana".</summary>
    private static string Cost(GoodAmount[] goods, int mana, int honour)
    {
        var parts = new List<string>();
        foreach (var g in goods)
            if (g.Amount > 0) parts.Add($"{g.Amount} {Economy.Goods.Name(g.Good).ToLowerInvariant()}");
        if (mana > 0) parts.Add($"{mana} mana");
        if (honour > 0) parts.Add($"{honour} honour");
        return string.Join(", ", parts);
    }

    private static string Goods(GoodAmount[] goods) => Cost(goods, 0, 0);

    /// <summary>"a, b and c".</summary>
    internal static string List(IReadOnlyList<string> items) => items.Count switch
    {
        0 => "",
        1 => items[0],
        _ => string.Join(", ", Slice(items, items.Count - 1)) + " and " + items[^1],
    };

    private static IEnumerable<string> Slice(IReadOnlyList<string> items, int count)
    {
        for (int i = 0; i < count; i++) yield return items[i];
    }

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
    private static string Lower(string s) => s.ToLowerInvariant();
    private static string Int(int n) => n.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Ticks as seconds, to two places at most: "0.8 s", "20 s".</summary>
    public static string Seconds(int ticks) => Hundredths(ticks * 100 / Simulation.TicksPerSecond) + " s";

    /// <summary>A number to two places at most: "1.25", "6".</summary>
    public static string Number(Fix64 value) =>
        Hundredths((int)((value.Raw * 100 + (1L << (Fix64.FractionBits - 1))) >> Fix64.FractionBits));

    private static string Hundredths(int h)
    {
        string s = Int(h / 100);
        int frac = Math.Abs(h % 100);
        if (frac == 0) return s;
        return frac % 10 == 0 ? $"{s}.{frac / 10}" : $"{s}.{frac:00}";
    }
}
