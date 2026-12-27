using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Tutorial;

/// <summary>
/// One first-time hint (see <see cref="Hints"/>): a short note shown the first time its system becomes useful, pointing
/// at the control it is about, and the longer page the in-game guide keeps for it.
/// </summary>
public sealed class HintDef
{
    /// <summary>The hint's name, kept in the player's options once it has been seen.</summary>
    public required string Id { get; init; }
    public required string Title { get; init; }
    /// <summary>The hint itself: one or two short sentences, saying what the system does and how to use it.</summary>
    public required string Text { get; init; }
    /// <summary>The guide's page for it: the longer how-to.</summary>
    public required string Guide { get; init; }
    /// <summary>Where the control is, in words ("select an army, then Battle plan"), for the hint and the guide.</summary>
    public required string Where { get; init; }
    /// <summary>The picture's name (see the game's <c>UiIcons</c>).</summary>
    public required string Icon { get; init; }
    /// <summary>
    /// The name of the HUD control it points at when that control is on screen; empty for a hint about something out in
    /// the world (a boss's wind-up), which sits clear of the action instead.
    /// </summary>
    public string Control { get; init; } = "";
    /// <summary>
    /// The hint waits for its control to be on screen as well as for the match to call for it (an army's buttons show
    /// only with the army selected). Otherwise it shows when the match calls for it, pointing at the control if it is
    /// showing.
    /// </summary>
    public bool NeedsControl { get; init; }
    /// <summary>Words the guide's search also finds it by.</summary>
    public string Keywords { get; init; } = "";
}

/// <summary>
/// First-time hints for the game's systems (battle plans, ambushes, counters, joining forces, spell combos, boss
/// wind-ups, governors, hero skills, flyers and more), and the guide pages that go with them. <see cref="Due"/> says
/// whether the match calls for a hint now, for one player: it only reads the match, so it changes nothing that happens
/// and is no part of the state hash. Which hints were seen, and whether hints show at all, are the player's options,
/// kept by the game.
/// </summary>
public static class Hints
{
    /// <summary>Soldiers a player has before the hint about forming an army shows.</summary>
    public const int ArmySoldiers = 5;
    /// <summary>Enemies a player must have seen before the hint about training counters shows.</summary>
    public const int CounterFoesSeen = 3;
    /// <summary>Armies a player has before the hint about appointing a general shows.</summary>
    public const int GeneralArmies = 3;
    /// <summary>Seconds into a match before the hint about automation shows.</summary>
    public const int AutomationSeconds = 90;
    /// <summary>Battles a player has fought before the hint about the action camera shows (the first brings the battle reports hint).</summary>
    public const int ActionCameraBattles = 2;

    /// <summary>Every hint, in the order the guide lists them (and the order they are offered when several are due).</summary>
    public static readonly IReadOnlyList<HintDef> All = new HintDef[]
    {
        new()
        {
            Id = "automation", Title = "Let the town run itself", Icon = "wheel", Control = "auto_button",
            Text = "Automation sends idle workers to the jobs your town needs, keeps training going and pulls wounded soldiers back.",
            Guide = "Automation finds jobs for idle workers (gathering what runs low, building, repairing), repeats training at the buildings you set to repeat, " +
                    "and has soldiers fall back when they are badly hurt. Turn it on with Auto workers on the top bar; Priorities sets which jobs come first. " +
                    "Anything you order by hand still wins.",
            Where = "Auto workers on the top bar",
            Keywords = "auto idle workers priorities repeat",
        },
        new()
        {
            Id = "armies", Title = "Form an army", Icon = "shield", Control = "army_form", NeedsControl = true,
            Text = "Group these soldiers into an army: give it a goal and it marches, fights and regroups on its own.",
            Guide = "Select soldiers and press Form army. An army keeps its soldiers together, takes new ones from your barracks, and carries out a goal " +
                    "(attack a town, hold a place, guard a road, defend your towns, raid caravans, clear lairs, ambush) without more orders. " +
                    "It retreats to heal when it is losing and goes back out when it is ready.",
            Where = "select soldiers, then Form an army (F8)",
            Keywords = "army rally goal attack hold defend",
        },
        new()
        {
            Id = "battle_plans", Title = "Fighting styles", Icon = "chart", Control = "army_style_cautious", NeedsControl = true,
            Text = "Pick how this army fights in one click: Smart, Cautious, Aggressive or Hold the line. More opens its fine controls and plan rules.",
            Guide = "The Style row on the army panel sets everything about how an army fights at once: Smart (the default) reads the battle, " +
                    "adapts, learns and swaps out its wounded; Cautious holds and falls back at half strength; Aggressive charges in loose; Hold " +
                    "the line keeps its ground; Manual turns its own judgment off. Change any one setting and it is your own mix. More opens the " +
                    "fine controls, among them the battle plan: a short list of when-this-do-that rules, checked in order once a second, the " +
                    "first that holds wins. Open them with Edit rules, click a part of a rule for the next choice and right click for the one before.",
            Where = "select an army, then a style on its Style row, or More and Edit rules",
            Keywords = "style plan rules tactics when retreat charge cautious aggressive",
        },
        new()
        {
            Id = "ambush", Title = "Set an ambush", Icon = "lurk", Control = "army_goal_ambush", NeedsControl = true,
            Text = "Ambush: the army hides in cover, holds fire while enemies walk in, then strikes together for a big surprise blow.",
            Guide = "Select an army, press Set an ambush and click a spot. It hides in trees, tall grass or behind rises nearby, holding fire until enemies " +
                    "are well inside the trap, then all strike at once: the first blows hit harder and shake the enemy's morale. Scouts, cavalry, flyers " +
                    "and heroes spot hidden soldiers from further away, and an army that is found fights or slips away to other cover.",
            Where = "select an army, then Set an ambush",
            Keywords = "ambush hide cover surprise forest trap",
        },
        new()
        {
            Id = "counters", Title = "Train counters", Icon = "giant_slayer", Control = "army_counter", NeedsControl = true,
            Text = "Your army has seen the enemy. Counter makes its reinforcements the troops that beat what it has seen.",
            Guide = "Armies remember the enemies they have seen for a few minutes. With Counter on, the army's barracks train the unit that is " +
                    "strong against most of them (spears against riders, riders against archers, archers against foot) in place of more of the same. " +
                    "The army panel says which enemy it is countering.",
            Where = "select an army, then Counter",
            Keywords = "counter strong weak against rock paper scissors reinforcements",
        },
        new()
        {
            Id = "adapt", Title = "Armies adapt", Icon = "veterans", Control = "army_tactics", NeedsControl = true,
            Text = "After a fight your army reads how it went and changes tactics: spreading out against splash, closing fast on archers.",
            Guide = "With Adapts on, an army changes how it fights from what it meets: it spreads out against catapults and spells, rushes archers, " +
                    "braces against a charge, and sends its strongest at a big foe. The battle report after a fight lists what it changed and why.",
            Where = "select an army, then Adapts",
            Keywords = "adapt tactics learn spread brace",
        },
        new()
        {
            Id = "join_forces", Title = "Join forces", Icon = "combined_arms", Control = "army_host", NeedsControl = true,
            Text = "You have two armies. Select both and Join forces for joint attacks: one pins the enemy while the other flanks.",
            Guide = "With two or more armies selected, Join forces puts them under one goal. A joint attack waits for every army to be ready, then one strikes " +
                    "the front while the others swing round the side. Armies standing near each other also send help to one that is losing.",
            Where = "select two armies, then Join forces",
            Keywords = "joint host flank help together combine",
        },
        new()
        {
            Id = "general", Title = "Appoint a general", Icon = "crown", Control = "army_general", NeedsControl = true,
            Text = "Three armies is a war. Put them under your general and pick a strategy: it gives every army its goal and changes course when it must.",
            Guide = "Select an army and press Under the general; do the same for each army you want it to command. Then pick its strategy on the General row: " +
                    "Defend our lands posts the armies over your towns, sends help to a town that is outweighed and drives off enemy forces in your lands. " +
                    "Wear them down keeps one army at home and sends the rest raiding the enemy's outlying buildings, never a fight they cannot win. " +
                    "Take a town (click it on the map) gathers the armies short of it, waits until they are half again as strong as its defence, then strikes " +
                    "with them all together; if the attack fails it pulls back and tries another side, then wears the town down first. " +
                    "The General line says what it is doing and why. Give one of its armies an order yourself and that army leaves its command until you put it back.",
            Where = "select an army, then Under the general",
            Keywords = "general strategy war defend raid wear down take town command",
        },
        new()
        {
            Id = "battle_reports", Title = "Battle reports", Icon = "trail_map", Control = "battle_button",
            Text = "Every fight leaves a report: losses on each side, who stood out, what your automation decided and what to try next.",
            Guide = "After each battle a report is kept: the losses on both sides, the units that did best, the choices your armies and automation " +
                    "made, and suggestions for next time. The alert after a battle opens it, and the list keeps every report of the match. " +
                    "The alert can be turned off in Options; the reports are kept either way.",
            Where = "the battle alert on the left, after a fight",
            Keywords = "report losses suggestions battle",
        },
        new()
        {
            Id = "spell_combos", Title = "Spell combos", Icon = "ice_bridge", Control = "ice_bridge", NeedsControl = true,
            Text = "Elements react: lightning runs through water, ice freezes waders fast, a heavy blow shatters them, fire melts ice.",
            Guide = "Spells, weapons and the ground react to each other. A mage's lightning that hits an enemy standing in water runs through it to " +
                    "every enemy wading nearby and jolts them. An ice bridge frozen over shallow water where enemies wade freezes them fast; a heavy blow " +
                    "then shatters the ice for extra damage. Fire melts ice. Flood a ford, then strike it with lightning, or freeze it and send in heavy foot.",
            Where = "select a caster, then its spells (Ice bridge, Earth wall, Flood)",
            Keywords = "combo element lightning water freeze ice shatter melt fire magic mage",
        },
        new()
        {
            Id = "boss", Title = "Boss wind-ups", Icon = "warlord_crown",
            Text = "A boss is winding up a big move: get out of the marked ring before it lands, then hit it while it is cracked open.",
            Guide = "Bosses telegraph their big moves: a ring on the ground shows where a slam, charge or breath will land, and when. Move your " +
                    "units out of it in time. After a big move the boss is cracked open for a few seconds and takes extra damage. A badly wounded " +
                    "boss turns more dangerous, and one brought low enough can be finished off.",
            Where = "out in the world, when a boss fights your units",
            Keywords = "boss windup telegraph slam ring dodge finish",
        },
        new()
        {
            Id = "governor", Title = "Town governors", Icon = "crown", Control = "governor_box", NeedsControl = true,
            Text = "Give this town a governor: it builds, staffs and defends the town on its own, and reports what it is doing.",
            Guide = "Select a town hall and pick a governor's focus (growth, defence, trade...). The governor plans and builds the town, puts workers " +
                    "where they are needed, keeps goods in reserve, rebuilds what is lost and calls nearby soldiers when the town is attacked. " +
                    "Its report line says what it is doing; the Empire panel (F6) shows every town at once.",
            Where = "select a town hall, then a focus on its Governor row",
            Keywords = "governor steward town automate empire reserve rebuild",
        },
        new()
        {
            Id = "hero_skills", Title = "Hero skills", Icon = "star", Control = "skill_row",
            Text = "Your hero has levelled up. Pick a skill: each one changes how the hero fights for the rest of the match.",
            Guide = "Heroes earn renown by fighting and building and level up with it. At each level they offer a choice of skills; select the hero " +
                    "and pick one on its panel. Auto picks them for you. Skills stay for the match, so choose for the army the hero leads.",
            Where = "select your hero, then a skill on its panel",
            Keywords = "hero level skill renown",
        },
        new()
        {
            Id = "flyers", Title = "Flyers", Icon = "glider", Control = "train_", NeedsControl = true,
            Text = "You can train flyers now: they scout over walls, rivers and cliffs, and only archers, towers and other flyers can hit them.",
            Guide = "Flyers (the glider scout, and the Orcs' skyreaver) go over walls, water and cliffs, so they scout far and strike where an army " +
                    "on foot cannot reach. Soldiers on foot cannot strike them: archers, towers and other flyers can. Keep them away from towers.",
            Where = "the train buttons of the building that makes them",
            Keywords = "flyer fly glider skyreaver air scout",
        },
        new()
        {
            Id = "sky_raiders", Title = "Raiders from the sky", Icon = "storm_pinion",
            Text = "Flying monsters are about. They fly over walls; only archers, towers and your own flyers can hit them.",
            Guide = "Harpies and other flying monsters nest on hilltops and raid over walls. Soldiers on foot cannot strike them, so keep archers " +
                    "and towers near what they go after, or hunt their nests with flyers of your own.",
            Where = "out in the world",
            Keywords = "harpy harpies flying monster nest air",
        },
        new()
        {
            Id = "warlord", Title = "The warlord", Icon = "warlord_crown",
            Text = "A warlord is hunting you. He learns from each fight and comes back stronger, so beat him well when he comes.",
            Guide = "The warlord leads a warband out of the wilds and hunts the players. He picks his prey, taunts, and remembers how each fight went: " +
                    "beaten off, he comes back stronger and ready for what beat him. Defeated for good, he drops his crown.",
            Where = "out in the world",
            Keywords = "warlord hunt warband",
        },
        new()
        {
            Id = "faction_power", Title = "Your faction's power", Icon = "power", Control = "power_button",
            Text = "Your faction's power is charged. Press it (Ctrl+A) and click a spot you see: everyone gets a few seconds' warning, then it lands.",
            Guide = "Every faction has one great power, charged by playing it its own way: the Settlers by their soldiers' blows and kills, the Orcs by " +
                    "kills and tamed beasts, the Deepfolk by hatching, the Elves by their archers, the Dwarves by the blows they take, the Reptilians by " +
                    "fighting from the water, Clan Kage by honour and the Fey by the mana they spend. The top bar shows how charged it is. Once it is full " +
                    "(and the match is a few minutes old) press it, or Ctrl+A, and click a spot you can see. A ring shows everyone where it will land for a few " +
                    "seconds first, so the enemy can get clear or ready the counter; then it lands and starts charging again. Auto beside it (Ctrl+Shift+A) " +
                    "calls it down by itself on the biggest fight. Hour of Legends: a banner that heals, rallies and strengthens your units round it until " +
                    "an enemy stands by it alone. Beast-King's Roar: enemies round it run, unless their hero is near. The Hive Erupts: brood bursts out of " +
                    "soft ground (not stone or roads). Wake the Forest: treants step out of the trees round it (no trees, no treants). Crack the Earth: chasms " +
                    "in a star and everyone round it thrown down (stone and water hold). The Swamp Rises: the soft ground floods (stone, roads and slopes stay " +
                    "dry). Night of Blades: a great pall of darkness (step out of it). Midsummer Dream: enemies round it sleep until hurt (heroes do not).",
            Where = "the power button on the top bar (Ctrl+A), Auto beside it (Ctrl+Shift+A)",
            Keywords = "power ultimate faction charge legends roar brood forest quake swamp night dream auto",
        },
        new()
        {
            Id = "power_coming", Title = "A power is coming down", Icon = "power",
            Text = "An enemy's power is coming down where the ring is. Get your units out of it before it lands, or ready the counter.",
            Guide = "When a rival calls their faction's power down, everyone sees a ring where it will land and a column of light over it for a few seconds " +
                    "before it does. Move out of the ring. Each power also has a counter: tear the Hour of Legends banner down by standing by it with none of " +
                    "theirs there; keep a hero near your soldiers against the Roar; fight on stone or roads against the brood and the swamp; fell or burn the " +
                    "trees against the forest; step out of the Night of Blades; hit your sleepers to wake them from the Dream.",
            Where = "out in the world, when a rival's power comes down near you",
            Keywords = "power ultimate dodge ring counter warning enemy",
        },
        new()
        {
            Id = "quests", Title = "Quests", Icon = "quest", Control = "quests_button",
            Text = "You have taken a quest. The Quests button lists what it asks and where; finish it for its reward.",
            Guide = "People met out in the wild give quests: clear a lair, bring goods, escort someone. Send a unit to hear them; the Quests button on " +
                    "the top bar lists every quest you have, with its goal marked on the map.",
            Where = "the Quests button on the top bar",
            Keywords = "quest reward wild people",
        },
        new()
        {
            Id = "world_events", Title = "World events", Icon = "star", Control = "world_event_button",
            Text = "Something big is coming to the map. The button under the top bar says what and where: be there first for the prize.",
            Guide = "From about a quarter of an hour in, every so often something happens to the whole map, announced ahead on the button under the " +
                    "top bar (click it to look there). A great starfall leaves a crater with a rich lode of ore to dig out and fight over. A great herd " +
                    "crosses the land, meat for whoever hunts it, though it turns on its hunters. A blood moon makes wild beasts hit harder and pay more " +
                    "when their lairs are cleared. A travelling fair trades at good rates with anyone who has a unit at it. Spots are picked fair to " +
                    "every side, so rivals come too.",
            Where = "the world event button under the top bar",
            Keywords = "event starfall herd migration elk blood moon fair crater lode",
        },
        new()
        {
            Id = "treasure_wreck", Title = "A treasure wreck", Icon = "ship", Control = "world_event_button",
            Text = "A galleon has sunk out at sea. Park boats with a deck at it to haul its hoard home, while no enemy warship is near.",
            Guide = "Once someone has a dock, a treasure galleon may founder out at sea. Every few seconds each of your boats with a deck lying at " +
                    "the wreck hauls some of its hoard into your storage nearest it, but nobody hauls while an enemy warship (or a pirate) lies close " +
                    "to it: drive them off or sink them first. Fleets on their own go after it too. It is over once the hold is empty or its time is up.",
            Where = "the world event button under the top bar; out at sea",
            Keywords = "wreck galleon treasure sea ship boat salvage haul fleet",
        },
        new()
        {
            Id = "vaults", Title = "A sealed vault", Icon = "vault",
            Text = "Your units found a sealed vault deep underground. Beat its stone guards, then send a unit in to search it for a rare find.",
            Guide = "The old builders walled up their richest stores in the lower deep caves, far from every start. You learn of one when a unit of " +
                    "yours comes near it underground, or from the writing in a ruin you searched. Two stone sentinels sleep at each until someone " +
                    "comes close; they are slow and hit hard. Once they are down, a unit standing in the vault searches it for one of the finds kept for " +
                    "vaults, and the rock round it is rich in gold and crystal to mine. Dig down with Dig an area, or send tunnellers.",
            Where = "deep underground: dig down, then select units and right-click the vault",
            Keywords = "vault deep caves sentinel guard underground find gold crystal dig",
        },
        new()
        {
            Id = "action_camera", Title = "Watch the action", Icon = "lens", Control = "action_cam_button",
            Text = "Battles can run themselves. Action cam (Shift+C) hands the camera to the game: it follows the best fight until you move it.",
            Guide = "With armies, generals and automation doing the work, you can sit back and watch. Press Action cam beside Encyclopedia, or " +
                    "Shift+C, and the game takes the camera to the biggest fights, bosses, sieges and faction powers, with a caption saying what is " +
                    "going on. Move the camera, or give any order, and it is yours again.",
            Where = "Action cam beside Encyclopedia (Shift+C)",
            Keywords = "action camera watch follow spectate cinematic",
        },
    };

    /// <summary>The hint with this id, or null.</summary>
    public static HintDef? Find(string id)
    {
        foreach (var h in All)
            if (h.Id == id) return h;
        return null;
    }

    /// <summary>
    /// Whether the match calls for the hint now for <paramref name="player"/>, and the control it points at (the hint's own,
    /// or for flyers the train button of the flyer the player can train).
    /// </summary>
    public static bool Due(Simulation sim, int player, HintDef hint, out string control)
    {
        control = hint.Control;
        switch (hint.Id)
        {
            case "automation":
                // Not once the town already runs itself (a match started with automation on, or turned on by hand).
                return sim.Tick >= AutomationSeconds * Simulation.TicksPerSecond && !sim.Economy.AutoWorkers(player);
            case "armies":
                return Soldiers(sim, player) >= ArmySoldiers && Armies(sim, player) == 0;
            case "battle_plans":
            case "ambush":
                return Armies(sim, player) > 0;
            case "counters":
            {
                if (Armies(sim, player) == 0) return false;
                int seen = 0;
                foreach (int n in sim.Armies.Seen(player)) seen += n;
                return seen >= CounterFoesSeen;
            }
            case "adapt":
                return Armies(sim, player) > 0 && sim.Battles.Of(player).Count > 0;
            case "join_forces":
                return Armies(sim, player) >= 2;
            case "general":
                return Armies(sim, player) >= GeneralArmies;
            case "battle_reports":
                return sim.Battles.Of(player).Count > 0;
            case "spell_combos":
                // Points at Ice bridge, or Earth wall for casters with lightning but no ice.
                if (HasUnit(sim, player, d => d.IceBridge)) return true;
                control = "earth_wall";
                return HasUnit(sim, player, d => d.Lightning);
            case "boss":
                foreach (var w in sim.Combat.Windups)
                    if (sim.Vision.Sees(player, w.X.FloorToInt(), w.Z.FloorToInt())) return true;
                return false;
            case "governor":
            {
                int halls = 0;
                foreach (var b in sim.Buildings.All)
                    if (b.Owner == player && b.Active && b.Def.Kind == BuildingKind.TownHall) halls++;
                return halls >= 2;
            }
            case "hero_skills":
            {
                if (sim.Heroes.Auto(player)) return false;
                var u = sim.Units;
                for (int i = 0; i < u.Count; i++)
                    if (u.Owner[i] == player && u.Hp[i] > 0 && sim.Heroes.PickLevel(i) > 0) return true;
                return false;
            }
            case "flyers":
                if (TrainableFlyer(sim, player) is not { } flyer) return false;
                control = "train_" + flyer.Id;
                return true;
            case "sky_raiders":
            {
                var u = sim.Units;
                for (int i = 0; i < u.Count; i++)
                    if (u.Owner[i] == Simulation.WildPlayer && u.Hp[i] > 0 && sim.Content.Units[u.Def[i]].Flies && sim.Vision.SeesUnit(player, i)) return true;
                return false;
            }
            case "warlord":
                if (!sim.Monsters.AnyWarlord) return false;
                foreach (var lair in sim.Monsters.Warlords)
                    foreach (int id in lair.Pack)
                        if (sim.Units.IndexOf(id) is >= 0 and var i && sim.Units.Hp[i] > 0 && sim.Vision.SeesUnit(player, i)) return true;
                return false;
            case "faction_power":
                return sim.Powers.CanCall(player) == PowerResult.Ok;
            case "power_coming":
                foreach (var c in sim.Powers.Calls)
                    if (!c.Landed && c.Owner != player && sim.Vision.Sees(player, c.X, c.Z)) return true;
                return false;
            case "world_events":
                return sim.Happenings.Current is { } happening && happening.Def.Kind != WorldEventKind.Wreck;
            case "treasure_wreck":
                return sim.Happenings.Wreck != null && HasDock(sim, player);
            case "vaults":
                foreach (var vault in sim.Ruins.Vaults)
                    if (!vault.Searched && sim.Ruins.Knows(player, vault)) return true;
                return false;
            case "action_camera":
                return sim.Battles.Of(player).Count >= ActionCameraBattles;
            case "quests":
                foreach (var q in sim.Quests.Quests)
                    if (q.Open && q.Has(player)) return true;
                return false;
        }
        return false;
    }

    /// <summary>The player's armies.</summary>
    private static int Armies(Simulation sim, int player)
    {
        int n = 0;
        foreach (var a in sim.Armies.All)
            if (a.Owner == player) n++;
        return n;
    }

    /// <summary>The player's living fighting units (not workers, traders, haulers, boats or illusions, nor those inside a town).</summary>
    private static int Soldiers(Simulation sim, int player)
    {
        var u = sim.Units;
        int n = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != player || u.Hp[i] <= 0 || u.Town[i] != 0 || u.Illusion[i] > 0) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (def.CanAttack && def.Role is not (UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler or UnitRole.Boat or UnitRole.Monster)) n++;
        }
        return n;
    }

    /// <summary>True if the player has a finished building that builds boats, a dock (the treasure wreck is only for those who can sail to it).</summary>
    private static bool HasDock(Simulation sim, int player)
    {
        foreach (var b in sim.Buildings.All)
        {
            if (b.Owner != player || !b.Active) continue;
            foreach (string id in b.Def.Trains)
                if (sim.Content.TryGetUnit(id, out var d) && d.IsBoat) return true;
        }
        return false;
    }

    private static bool HasUnit(Simulation sim, int player, Func<UnitDef, bool> what)
    {
        var u = sim.Units;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == player && u.Hp[i] > 0 && what(sim.Content.Units[u.Def[i]])) return true;
        return false;
    }

    /// <summary>A flyer the player can train now (unlocked, at a building of theirs that is finished), or null.</summary>
    private static UnitDef? TrainableFlyer(Simulation sim, int player)
    {
        foreach (var def in sim.Content.Units)
        {
            if (!def.Flies || def.TrainedAt == null || def.Role == UnitRole.Monster || !sim.Economy.Unlocked(player, def)) continue;
            foreach (var b in sim.Buildings.All)
                if (b.Owner == player && b.Active && b.Def == def.TrainedAt) return def;
        }
        return null;
    }
}
