# RTS

A 3D voxel real-time strategy game: one long match on a newly discovered continent,
with diggable terrain, rival races, monsters, magic and deep economy. Built with Godot 4 and C#.

Design doc: https://claude.ai/artifact/NUFTDiS6HPWihhhmrhiyQm

## Playing

Every pull request and every push to `develop` produces a Windows build: download the
`RTS-windows-...` artifact from the run on the **Actions** tab, unzip it and run `RTS.exe`.

- [docs/playing.md](docs/playing.md): getting a build, the start screen, the controls and the HUD.
- [docs/rules.md](docs/rules.md): how each system works (economy, combat, automation, evolution,
  monsters, city-states, winning and computer players, fog of war, match end and replays, alerts).

## Developing

```bash
scripts/setup.sh                    # .NET 8 SDK + Godot 4.7.2 (mono)
dotnet test RTS.sln                 # simulation tests
scripts/screenshot.sh out.png       # render the game to a PNG on a virtual screen
scripts/ui-screenshots.sh [DIR]     # scripted mouse and keyboard: box select, pause, height slice
scripts/ui-economy-screenshots.sh   # scripted economy: gather, research, build, train, road
scripts/ui-combat-screenshots.sh    # scripted battle: attack-move, tunnel under a house
scripts/ui-badges-screenshots.sh    # type badges over troops in a fight at the usual distance, the badge key held, far out
scripts/ui-automation-screenshots.sh  # scripted automation: automatic workers, repeat, a house put up on its own
scripts/ui-supply-screenshots.sh      # scripted supply rules: a storehouse told to keep stone and wood is stocked from the town hall
scripts/ui-cart-screenshots.sh        # scripted carts: a cart trained at the town hall stocks a storehouse with stone, 20 a load
scripts/ui-ship-screenshots.sh        # scripted ships: a dock by the river builds a ship, spearmen board it, it sails across and puts them ashore
scripts/ui-governor-screenshots.sh    # scripted town governor: a Defence governor runs the town, putting up a barracks and four watchtowers
scripts/ui-evolution-screenshots.sh   # scripted evolution: evolve buttons, auto-evolve, a knight's panel
scripts/ui-monsters-screenshots.sh    # scripted wolf lairs: Orcs beat a pack, ride one wolf and recruit one; Settlers get the reward
scripts/ui-stampede-screenshots.sh    # scripted beast pen: Orc wolves penned, then loosed as a stampede through a knot of spearmen
scripts/ui-citystate-screenshots.sh   # scripted city-state: break the goblins' totem, hire goblins, a caravan trades, the ogres' hold, the kobolds' warren, the troll bridge, the centaur camp, the merfolk cove
scripts/ui-keg-screenshots.sh         # scripted goblin keg bombers: an Orc stone wall, bombers sent at it blow up and topple a gap
scripts/ui-match-screenshots.sh       # scripted match flow: start screen, surrender, defeat and its replay, victory
scripts/ui-achievements-screenshots.sh # scripted achievements: a win against a Hard computer earns five, the end panel and the start screen's list show them
scripts/ui-save-screenshots.sh        # scripted save and carry on: a match saved, Continue on the start screen plays it back to the same state, --load
scripts/ui-dominion-screenshots.sh    # scripted ancient sites: soldiers walk into a ruin and take it; its banner, the sites button, the alert
scripts/ui-ascendancy-screenshots.sh  # scripted great work (--great-work): the Hall of Legends in the deep caves, the crown countdown, the win
scripts/ui-boss-screenshots.sh        # scripted boss fight: the stone giant's ground slam winding up, landing, the giant cracked open
scripts/ui-landfall-screenshots.sh    # scripted Landfall start (--landfall): ships sailing in, everyone put ashore, the camp built
scripts/ui-survival-screenshots.sh   # scripted Survival (--survival): the first wave's warning, the wave coming for the town, the wave beaten, a boon picked, a twist
scripts/ui-campaign-screenshots.sh   # scripted story missions: the campaign list, the first mission's landfall, the long road's ambush (--mission=ID), the ford's first wave
scripts/ui-hollow-crown-screenshots.sh   # the second campaign: its tab, the Bell Beneath, Hask's dead rising, the sealed vault, the blood moon
scripts/ui-conquest-screenshots.sh   # scripted conquest: the difficulty and faction pick, the dealt map, a battle won, a reward picked, the next battle with the honour guard
scripts/ui-awakening-screenshots.sh   # scripted dark power (--awakening --awaken=2): the corrupted Heartscar, its button, broods rising
scripts/ui-omens-screenshots.sh       # scripted omens of the waking (--omen=ID): a falling star and its crater of crystal, an eclipse, beasts fleeing the heart
scripts/ui-events-screenshots.sh      # scripted world events (--event=ID): a great starfall and its crater, a travelling fair traded at, a blood moon, a great herd of elk
scripts/ui-fog-screenshots.sh         # scripted fog of war: the start screen switch, enemies hidden until in sight
scripts/ui-dig-screenshots.sh         # scripted dig tool: workers and sappers dig out a dragged area
scripts/ui-wall-screenshots.sh        # scripted walls: a gate placed, a wall drawn through it and built, upgraded twice, archers posted on it, a stone tower put onto it and a watchtower beside it
scripts/ui-bridge-screenshots.sh      # scripted bridge: a deck drawn across a river and laid by the workers
scripts/ui-ramp-screenshots.sh        # scripted ramp: a ramp drawn up a cliff, heaped by the workers and walked up
scripts/ui-climbers-screenshots.sh    # scripted climbing: soldiers drawn going up a ladder, archers to their posts and down, a jump off a ledge
scripts/ui-arrivals-screenshots.sh    # scripted arrivals: recruits out of a door that opens, skeletons and a treant out of the ground, knights made, a jump aboard and ashore; none with --arrivals=off
scripts/ui-trades-screenshots.sh      # scripted trades: farmers mowing and hoeing, craftsmen at the benches, fishers, quarrymen and foresters out at their posts
scripts/ui-cavalry-screenshots.sh     # scripted cavalry: lancers charging knights, outriders with sabres, the Orcs' riders, each with arms of its own; none with --rider-arms=off
scripts/ui-elbows-screenshots.sh      # scripted crowding: catapults, riders and men round a giant make room for each other as drawn, and step aside; none with --elbows=off
scripts/ui-chores-screenshots.sh      # scripted soldiers between fights: torches thrown at houses, a ruin gone over, wounds bound, standing easy; none with --chores=off
scripts/ui-wading-screenshots.sh      # scripted wading: soldiers drawn wading a channel, a scale guard and merfolk swimming it, a fight in the water
scripts/ui-sailing-screenshots.sh     # scripted ships under way: sails going up and furled, a bombard loaded and fired, a net cast and hauled, ships foundering
scripts/ui-ladder-screenshots.sh      # scripted siege ladder: a ladder placed against a cliff, raised by the workers and climbed
scripts/ui-siegetower-screenshots.sh  # scripted siege tower: rolled up to an enemy wall, its bridge let down, soldiers climbing over through it
scripts/ui-dam-screenshots.sh         # scripted dam: a dam drawn across a channel, built, holding the water back, then its sluice opened
scripts/determinism.sh              # 10-minute headless match, replayed twice, hashes compared
scripts/net-match.sh [OUT] [PEERS]  # computer players across PEERS processes over localhost in lockstep; every PC must end on the same hash
scripts/ai-matches.sh               # Hard computer against Classic, 20 matches with fog and no combo moves (COMBOS=1 for them); Hard must win 16 within 40 minutes, median under 29
scripts/ai-versus.sh [A] [B] [N]    # level A against level B over N seeds with fog (default hard, classic, 20), both sides of the map
scripts/ai-leaders.sh [A] [B] [LEVEL] [N]  # computer leader A against leader B (ids in data/leaders.json) at one level over N seeds, sides swapped each seed
scripts/ai-ffa.sh [N] [OUT]         # faction balance (#324): N 4-player Hard free-for-alls, one faction a seat, rotated; wins and outs per faction
scripts/ai-pairs.sh [SEEDS] [OUT]   # faction balance head to head: every pair of factions 1v1 at LEVEL (default hard) over SEEDS seeds, both ways round; a win table
scripts/benchmark.sh [SECONDS]      # load the 512x512 region, dig 100 blocks/s, log frame times
scripts/setup.sh --with-export-templates && scripts/export-windows.sh
```

### Maps

`RegionGenerator` (src/Sim/World) builds the region from a seed with integer maths, 768×128×768 by default
(`RegionGenerator.DefaultSize`, issue #45, and `DefaultHeight`; the start screen's Map size picks it or the large
1024×128×1024 map, `RegionGenerator.LargeSize`, or the vast 1536×128×1536 one, `VastSize`, both with a frontier of
elder lairs and motherlodes far from the starts (`MonsterSystem.Frontier.cs`), (flow fields reach maps up to 2048 across); `--world=WxHxD` picks another size, and the features are laid out
for 512 across and 64 high and scale with it). On a map at least 96 high, the land's 64 layers sit on
`RegionGenerator.DeepLayers` more of deep rock (64 on the default map), with **the deep caves** running through it:
two levels of domed chambers on a grid about `DeepSpacing` (120) blocks apart under most of the map, joined by
winding tunnels, sloping shafts between the levels, a tunnel down from each hill cavern and a few long ramps up to
open country. Their walls are seamed with iron, coal, crystal (more crystal deeper) and a little gold, crystal and stone spikes
rise from the floors and hang from the roofs, giant mushrooms stand in the upper chambers, pools of water and lava
lie in the floors, and every `DeepNestEvery`th chamber is a crawler nest (`RegionMap.Deeps` lists the chambers;
`DeepCaveTests`). A lower map has no deep rock and is laid out as before:
sea and beaches all round the land, wide on the west and east edges and narrower along the north and south
(`RegionGenerator.NorthSouthSea`) so the seas join round it, a river running north–south into the sea at both ends
that can be waded at three shallow fords (about a quarter, half and three quarters of the way down), a narrower coast
channel from each coast in to the river (`ChannelRow`, `ChannelHalf`; biome river) with a ford halfway along, so the
small boats can cross the land by water while the deep-draft ships go round, grassland and forests,
a hill range with stone ridges and a sheer ridge across it with a pass a stone giant guards (`RaiseRidges`, see Monsters and taming in [the rules](docs/rules.md#monsters-and-taming)), lodes of gold ore (`PlaceGold`, see Gold in [Economy](docs/rules.md#economy)) and pools of lava, a swamp with patches of poison bog (see
[Natural hazards](docs/rules.md#natural-hazards)), a cavern with ore, crystal and a little gold under the hills, and old
stone ruins (broken stone brick walls and fallen stone to clear for stone, `RegionGenerator.RuinsPer512` for
each 512×512 blocks), each holding a find from `data/ruins.json` for the first side to search it. A usual match also puts the camps of lost bands out in the open country (`BandSystem.Place`, 2 for each 512×512 blocks), each one band from `data/bands.json` for the first side to talk it round (but the bands marked `"omen": true`, which only an omen of the waking brings, from `data/omens.json`), then the quest givers (`QuestSystem.Place`, 3 for each 512×512 blocks), each with a quest from `data/quests.json`, and last the camps of mercenary companies (`MercenarySystem.Place`, 3 for every two 512×512 blocks), each one company from `data/companies.json`. A bigger map gets more features, not just bigger ones (issue #67,
`RegionGenerator.FeatureSets`): one more, smaller hill range (with its own cavern, crawler nests and lava) in
the swamp's half and one more swamp in the hills' half for each further 512×512 blocks of land, so the 768
map has two of each. `RegionMap.Caverns` and `RegionMap.Ruins` list where they are. Each
player starts in a clearing near their coast with berry bushes, a grove, a stone outcrop and an iron
outcrop mirrored around it. Each biome grows its own trees (`RegionGenerator.KindFor`): broad-leaved
trees and birches in the grassland, those and pines in the forest, pines in the hills (plus the one dusk tree, see
`docs/rules.md`), and willows and giant mushrooms in the swamp; the start grove has two birches and a pine. Round the middle of a map at least `RegionGenerator.WildsMapSize` across lie the shadowed wilds (`Biome.Wilds`, `RegionGenerator.Wilds.cs`, `PlaceWilds`, laid out last from streams of their own): gloom moss (`BlockType.Gloom`) for grass, gloom pines (`TreeKind.Gloom`, `BlockType.GloomLeaves`) close together and outcrops of shadow crystal (see [The shadowed wilds](docs/rules.md#the-shadowed-wilds)).
Every kind is its own trunk and leaf block (`BlockInfo.IsTrunk`, `BlockInfo.IsLeaves`). `RegionMap.Save`/`Load` read and write a run-length-encoded binary map,
so handmade maps can be loaded with `--map=PATH` (format 3 lists every cavern, ruin and deep chamber, format 6 the tree size; older formats still load).
The map editor (issue #389, `MapEditor`, `game/scripts/MapEditorScreen.cs`, `--map-editor[=NAME]`) makes them, saved in the maps
folder (`user://maps`, `--maps=DIR`) and picked on the start screen; see [Map editor and handmade maps](docs/rules.md#map-editor-and-handmade-maps).
`scripts/ui-mapeditor-screenshots.sh` shapes a map in the editor, saves it and plays a match on it.
The `ui-*` screenshot scripts and CI's AI matches play the default map (issue #67); the ones CI skips
(`ui-structure`, `ui-tree`, `ui-lineup`, `ui-sculpt`, `ui-detail`) still pin
`--world=512x64x512`, which their coordinates were written for. `--focus=start0|start1|cavern|dusk|X,Z` points the camera; `--dusk-party=N` puts a party of yours near the dusk tree.

### Units

Units live in the simulation core as flat arrays (`src/Sim/Units/UnitStore.cs`) with fixed-point
positions and stable ids. A move order sends a group to a point. Units step up one block (never two),
drop up to three, wade through shallow water, fall when the ground under them is dug away, push each
other apart so crowds spread out, and stop when they arrive or the crowd at the goal has settled. Unit
types (worker, spearman, archer, rider, sapper, mage, healer, the Orcs' war drummer, the caravan, the cart and the pack pony (Handcarts: a quick
hauler running goods to far building sites and to and from workshops, quarries and mines; see
[Economy](docs/rules.md#economy)), and the Settlers' forms they evolve into: see
[Evolution](docs/rules.md#evolution)) come from `data/units.json` (see [Game data](#game-data)).
Godot draws them with one MultiMesh per model; the placeholder models are built from voxels an eighth
of a terrain block across, tinted in the owner's colour. Each player starts with a town hall at their
start area and four of every unit type that is trained in front of it (except caravans, carts and pack ponies), a wolf lair
lies on the way to the map centre (see [Monsters and taming](docs/rules.md#monsters-and-taming)) and each city-state has a town (see
[City-states](docs/rules.md#city-states)); `--goods=N` gives every town hall N more of every good (and its player N more mana), and `--houses=N` puts N houses
behind yours, since the start has more people than room; `--raid=N` sends N enemy sappers at the one of
those nearest your start (to try out rebuild orders, see [Automation](docs/rules.md#automation)). `--great-work` puts your faction's great work, finished, in the deep caves' chamber nearest your start, its clock running (see [Ascendancy and great works](docs/rules.md#ascendancy-and-great-works)). `--units=N` instead spawns N of your units
around the camera focus (all on one side, so they walk rather than fight), and `--battle=N` sets two
armies of N soldiers each facing each other at the camera focus, with an enemy house nearby (both sides
have 500 mana, so the mages can cast; each side fields its own faction's soldiers, so
`--battle=24 --factions=dwarves,reptilians` is a battle of those two). `--duels=A:B,C:D:N` is a shooting range
for looking at one kind of strike at a time: for each pair, unit A of yours on the west and unit B of the
enemy's east of it, as far off as A reaches less one (3 to 10 columns, or N; one column for a unit that
fights close up), B holding its ground when A shoots; the pairs stand in lanes 4 columns apart going south
from the camera focus (units that fight close up in neighbouring lanes go for each other, so give those a
run each). Either of a pair can be given company, as `knight+healer:archer:7`: the second unit stands two columns
behind the first and both hold their ground (a healer to tend the one shot at). With `--duels` the scripted
input's `lab YAW PITCH DISTANCE [LANE [HEIGHT]]` looks at the middle of a lane from as close as the lab's camera goes.
`--player=1` plays the Orcs at the east start instead of the Settlers at the west one, `--factions=orcs,orcs`
sets each player's faction in player order (any faction for any player; the match runner takes it with `--ai`
too), `--ai` has
the computer play the other players (see [Winning and computer players](docs/rules.md#winning-and-computer-players)), at `--ai-level=easy`, `normal` (the default), `hard` or `classic`, led by `--ai-leader=A,B` in player order (a leader's id from `data/leaders.json`, `random` or `none`; the match runner takes `--leaders=A,B` with `--ai`), and `--fog` turns fog of war on
(see [Fog of war](docs/rules.md#fog-of-war)). `--dominion` plays with dominion, winning by holding most of the old
ruins (see [Ancient sites and dominion](docs/rules.md#ancient-sites-and-dominion)); the match runner takes `--dominion` with `--ai` too. `--awakening` plays with the dark power waking (see
[The dark power](docs/rules.md#the-dark-power-the-awakening)), and `--awaken=N` starts it at stage N; `--omen=ID` calls the
omen of the waking with that id in `data/omens.json` 5 seconds in (see [Omens of the waking](docs/rules.md#omens-of-the-waking)); the match
runner takes `--awakening` with `--ai`. `--events` plays with world events and `--event=ID` announces the one with that id in `data/events.json` 5 seconds in (see [World events](docs/rules.md#world-events)); the match runner takes `--events` with `--ai`. `--landfall` starts with the Landfall start, every side but Clan Kage coming ashore by
ship to build its first town hall (see [Landfall](docs/rules.md#landfall)); the match runner takes it with `--ai` too. The match runner's `--survival` with
`--ai` plays Survival with the first computer player holding out alone, printing each wave as it comes and is beaten. `--mission=ID` starts the campaign's story mission with that id in `data/missions.json` (see [Story missions](docs/rules.md#story-missions)). `--daynight` plays with day, night and weather, and
`--time-of-day=H` does too, starting at hour H (8 morning, 13 noon, 19.3 dusk, 0 midnight);
`--weather=W` makes the first day's weather W (clear, cloudy, rain, storm or fog), `--wet=N` starts the ground N% wet (soft ground turns to mud from 30; screenshots only, not in the command log), `--lights=N` puts N
torches and a campfire around your town hall, and `--focus=swamp` or `--focus=lava` looks at the swamp
or the first pool of lava (see [Day, night and weather](docs/rules.md#day-night-and-weather)).
`--lighting=low|medium|high|ultra` sets the Options panel's Lighting for the run, whatever is saved (nothing is
saved from it), and `--debug-draw=MODE` draws one of the renderer's debug views (`Sdfgi`, the field the traced
light is cast through; `SdfgiProbes`, `Ssao`, `Ssil`, `Overdraw`, ...), and `--grade=off` leaves the picture as the
renderer made it, with no colour grade and no vignette, and `--soft-focus=off` keeps the far distance sharp
with the camera in close. The lighting beyond Low needs the full
renderer, which is what the game starts with; the screenshot scripts use the compatibility renderer
(`--rendering-driver opengl3`), which draws Low whatever is picked. `scripts/ui-lighting-screenshots.sh` is the
one that uses the full renderer: dawn, noon, dusk and night at each Lighting quality, torchlight throwing the
soldiers' shadows, a held flash of lightning, the lava field by night, the water (the sea shore, the sea toward
the setting sun, the swamp's trees mirrored in its channels), the town at dusk, by night and in a storm with and
without the grade, the moon's path on the night sea, the town from close with and without the soft focus, and the traced light following a wall put
up in test mode (it needs a Vulkan driver; without a graphics card Mesa's lavapipe does, at a
second or more a frame).
Generated maps grow their trees twice the size of the first ones (`RegionGenerator.DefaultTreeScale`), a
trunk two blocks square; `--trees=1` grows the first, smaller trees and `--trees=3` bigger ones still, and
`scripts/ui-bigtree-screenshots.sh` shows the same views at each size. Match logs keep the size ("trees N");
saved maps don't need to. These options start a match at once; started without options, the game shows the start screen instead (see [Start screen, match end and replays](docs/rules.md#start-screen-match-end-and-replays)).

Pathfinding (`src/Sim/Units/WalkGraph.cs`, `FlowField.cs`): the walk graph keeps up to four standing
levels per block column (surface, tunnels, caves, bridges) and the steps between them, following the
same rules units move by, and rebuilds only the columns around changed blocks. Every unit ordered to
the same spot shares one flow field: path distances to the goal, computed outward from it with a fixed
budget per tick (12,000 nodes) and headed toward the units, so a field covers the way there rather
than the whole map. The search's estimate of the way left counts the walk to the nearest road at full
cost and only the rest at half, so roads on the map no longer widen every search. When the walk graph
changes where a field reaches (blocks that leave every step as it was change nothing), the field is
marked dirty and patched on the spot: the nodes around the change get their distances again, and any
the change brought nearer the goal pass that on, so a gap knocked in a wall is used at once. A change the patch cannot vouch for (too big, or one that may let a unit into ground the search
never reached) gets the field recomputed after five seconds; units that find their way gone get it
recomputed within half a second. Units with no way to the goal (a wall across the
map, a pit they fell into) give up at once instead of walking into the wall. A move order may name
the level to go to (`MoveCommand.Y`), so units can be sent into a tunnel under a hill rather than
onto it.

### Game data

Factions, techs, buildings, units, the combat role table and the city-states are data, in six JSON files under `data/`
(with relics, ruin finds, lost bands, mercenary companies (`data/companies.json`), omens, quests, achievements, the ready-made town blueprints (`data/blueprints.json`), the campaign's story missions (`data/missions.json`) and the computer players' leaders, `data/leaders.json`, in their own files)
(comments and trailing commas allowed; each file describes its fields at the top). They are built into the simulation core,
so the game, the tests and the match runner all play with the same content; `--data=DIR` makes the game
load a folder of edited copies instead. `ContentLoader` checks everything before the game starts and
reports every problem at once, one line each: misspelt fields, missing or out-of-range values,
duplicate ids, references to ids that do not exist, prerequisite cycles (with the loop spelled out),
and anything that would need another faction's tech. Command logs record a hash of the data, so a
replay made with different data says so instead of drifting apart.

- **Factions**: Settlers, Orcs (who tame monsters: see [Monsters and taming](docs/rules.md#monsters-and-taming)) and the
  Deepfolk (an insect hive with its own units and brood chamber in place of everyone's, `"replaces"`; see
  [The Deepfolk](docs/rules.md#the-deepfolk)) and the Elves (long-range archers, healing druids and living walls that
  grow back, `"regrow"` and `"thorns"` in `data/buildings.json`; see [The Elves](docs/rules.md#the-elves)) and the Dwarves
  (iron-clad soldiers who see in the dark, stonework walls, and the Book of Grudges, a `grudges` tech effect; see
  [The Dwarves](docs/rules.md#the-dwarves)) and the Reptilians (a swamp brood that regenerates, is `"amphibious"` and
  `"coldBlooded"` in `data/units.json`, floods the ground with `"flood"`, and has an `ambush` tech effect; see
  [The Reptilians](docs/rules.md#the-reptilians)) and Clan Kage (ratfolk ninja with `"camouflage"`, `"shadowborn"` and
  `"assassin"` in `data/units.json`, and the same `ambush` tech effect for a first blow out of hiding; see
  [Clan Kage](docs/rules.md#clan-kage)) and the Fey (units paid in mana too, `"mana"` in `data/units.json`, and a
  shrine channelling from the trees round it, `"nature"` in `data/buildings.json`; see [The Fey](docs/rules.md#the-fey)).
  The Gravebound, an undead host, pay their soldiers in souls, their mana, harvested from every death near them (`"souls"` in
  `data/factions.json`; see [The Gravebound](docs/rules.md#the-gravebound)).
  Player 0 plays the first
  faction, player 1 the second, and so on; picking a faction on the start screen picks the player who
  has it.
- **Techs** (`ResearchCommand`): researched at your town hall, one at a time, paid for when started; a research
  queue (`QueueResearchCommand`, issue #431, see [Research queue](docs/rules.md#research-queue)) plans several ahead. 33
  in all: a shared core (farming, better tools, roads, archery, basic magic, masonry, crop rotation,
  horse breeding, handcarts, smelting, sapping, silk knives, and field medicine: field dressings and the field hospital), two per faction plus each faction's final tech (its great work,
  see [Ascendancy](docs/rules.md#ascendancy-and-great-works)), and six discovery techs (`"discovery"`) opened only by exploring:
  Wardens' charts, Beast lore, Trail maps, and the rare Giant's marrow, Cave guides and Crystal lens (see
  [Discovery techs](docs/rules.md#discovery-techs)). Prerequisites form a branching tree up to four deep. A tech
  unlocks the units and buildings that name it in `requires`, and can have effects: roads, showing the map's
  ruins, lairs or towns through the fog (`reveal`), wild monsters sparing workers (`spare_workers`), units cutting free of webs (`cut_webs`), units standing still by a tree trunk hidden (`veil`, the Elves' Forest veil), units by the trees moving faster (`stride`, the Elves' Woodland stride), the fallen leaving a tree where they lay (`return_to_wood`, the Elves' Return to the wood), units seeing and aiming at night as by day (`starsight`, the Elves' Starsight), units by the trees healing even in a fight (`heartwood`, the Elves' Heartwood), units out of the daylight moving faster (`night_run`, Clan Kage's Night runners), hiding units healing at once (`lick_wounds`, Clan Kage's Lick their wounds), hiding units seeing further (`watchers`, Clan Kage's Watchers in the dark), units with none of theirs near striking harder (`lone_blade`, Clan Kage's Lone blade), hits on their camouflaged units out of the daylight missing (`shadow_dance`, Clan Kage's Shadow dance), shots from far off striking harder (`far_shot`, the Elves' Far shot), units by the trees taking less from hits (`barkskin`, the Elves' Barkskin), units by their own town halls and houses taking less from hits (`hearth`, the Settlers' Hearth and home), units with two other kinds of their army near striking harder (`combined_arms`, the Settlers' Combined arms), blows on an enemy fighting someone else striking harder (`mischief`, the Fey's Mischief), enemies by a fairy ring walking slower (`ring_dance`, the Fey's Ring dance), every enemy the player's units kill paying them mana (`tithe`, the Fey's Fairy tithe), blows on a wounded enemy striking harder (`hunt_quarry`, the Fey's The quarry), shots by night striking harder (`will_o_wisp`, the Fey's Will-o'-the-wisp), units walking where another of theirs just went moving faster (`trails`, the Deepfolk's Pheromone trails), units with two of their kin beside them never breaking (`stubborn`, the Dwarves' Shoulder to shoulder), blows staggering the struck (`stagger`, the Dwarves' Staggering blows), units that have not moved shooting harder (`brace`, the Dwarves' Braced crossbows), units underground striking harder (`tunnel_fight`, the Dwarves' Tunnel fighters), hits on the player's buildings dealing less (`hewn_stone`, the Dwarves' Deep-hewn stone), hits on big enemies striking harder (`giant_slayer`, the Dwarves' Giant-slayers), units striking harder for a while when one of theirs falls near them (`vengeance`, the Dwarves' Avenge the fallen), cold-blooded units in the daylight striking harder (`sun_warmed`, the Reptilians' Sun-warmed blood), shots on amphibious units in the water dealing less (`low_water`, the Reptilians' Low in the water), chilled cold-blooded units taking less from every hit (`torpor`, the Reptilians' Torpor), amphibious units in the water moving faster (`swim`, the Reptilians' Swift swimmers), hits rooting the struck to the spot (`entangle`, the Elves' Grasping roots), shots outlining the struck in witchfire, no hiding and seen through the fog (`faerie_fire`, the Fey's Faerie fire), badly hurt units striking harder (`blood_rage`, the Orcs' Blood rage), enemies the player's units kill shaking their friends' morale harder (`trophies`, the Orcs' Grisly trophies), units healing a quarter of their hit points for each enemy they kill (`feast`, the Orcs' Feast of the fallen), enemy buildings knocked down paying half their cost (`plunder`, the Orcs' Plunder), hits on routing enemies striking harder (`run_down`, the Orcs' Run them down), shots on their units dealing less (`thick_hides`, the Orcs' Thick hides), killers running faster for a while (`bloodlust`, the Orcs' Bloodlust), units with four of theirs near striking harder (`horde`, the Orcs' The horde), blows in the water striking harder on foes in the water (`death_roll`, the Reptilians' Death roll), bleeding enemies near your units in the water seen through the fog and hunted (`blood_scent`, the Reptilians' Blood in the water), killing blows on the brood taking only a tail, the unit darting off (`shed_tail`, the Reptilians' Shed tail), enemies their units poison walking at 70% while the poison lasts (`numbing`, the Reptilians' Numbing venom), units healing under the night sky (`moonlight`, the Fey's Moonlit revels), trained units starting with experience (`veterans`, the Settlers' Veterans' school), units that can evolve learning faster beside an evolved unit of theirs (`mentors`, the Settlers' Mentors), units out of the fight by a cart of theirs healing as at home (`camp_followers`, the Settlers' Camp followers), a fallen unit's experience passing in half to the nearest recruit (`heirs`, the Settlers' Heirs of the fallen), a kill teaching the recruits near the killer (`glory`, the Settlers' Shared glory), soldiers pushed on a forced march, faster then winded (`forced_march`, the Settlers' Forced march), spitters' shots splashing acid that makes every hit on the struck deal more (`acid`, the Deepfolk's Corrosive spit), units bursting up out of the ground shaking the enemies round them (`terror`, the Deepfolk's Terror from below), blows close up at enemy buildings landing harder (`gnaw`, the Deepfolk's Gnawing jaws), units dying in a fight giving back half the food they cost (`larder`, the Deepfolk's Hive larder), every batch hatching one more (`teeming`, the Deepfolk's Teeming brood), fallen fighters bursting and splashing the enemies round them with acid (`acid_blood`, the Deepfolk's Acid blood), units binding their own wounds (`bind_wounds`, Field dressings), the shield
  wall (`shield_wall`), aimed felling and prospecting (`felling`, `prospecting`), murder holes in stone gates
  (`murder_holes`, Masonry), salvage and field repairs (`salvage`, `field_repairs`, Craft guilds: take down your own buildings for half their cost back, and mend catapults and rams in the field; repairing buildings needs no tech, and docks and siege workshops mend their own ships and siege machines beside them: `mends` in `data/buildings.json`), the watch bell (`town_bell`, the Settlers' Watch bell: workers near a town hall called to arms), molting (`molt`, the Deepfolk's Molting), thorns on living walls (`thorns`, the Elves' Thornwood), grudges (`grudges`, the Dwarves' Book of Grudges), ambushes from the water (`ambush`, the Reptilians' Lurkers' strike), and the
  two large buffs: more housing (`housing`, a number more or a `percent` of the building's own: Brood warrens
  adds half again to a brood chamber) and more hit points (`unit_hp`, for units already alive too: Giant's marrow, +30% for
  fighters).
  Design rule for techs (issue #10): **research gives tools, not numbers**. A tech gives players a new ability,
  unit, building or tactic to outsmart enemies and adapt, not a higher number. The few stat buffs kept must be
  noticeably large, and discovery techs are rare and powerful. The small buffs (`gather_speed`, `carry`,
  `farm_yield`, `unit_speed`) are retired: a data file naming one fails to load and says so. Their pace went into
  the base rates (everyone gathers 15% faster than the old base, `EconomySystem.BaseGatherPercent`). Every
  computer player researches each faction tech (`AiPlayer.TechOrder`, `HardTechOrder`) and uses the new tools, all but aimed felling.
- **Roles** (`roles.json`): the design doc's role table, saying which roles each role is strong and weak
  against and how much less damage the others deal to buildings, and how fast units out of the fight
  heal (see [Combat](docs/rules.md#combat)).
- **Buildings and units** name the techs they need; the barracks trains spearmen at once, and archers,
  riders, sappers, mages and healers after their techs, and the Orcs' war drummer after War drums (`drums`: rallies
  broken units in earshot and beats the charge, see [Combat](docs/rules.md#combat)); the siege workshop trains catapults, battering rams and siege towers (`siegeTower`: a bridge let down onto a wall it stands against) after Smelting (`minRange`,
  `lobs`, `machine`, `ram` and `gates`, see [Combat](docs/rules.md#combat)). `units.json` also holds the forms units evolve into and the
  monsters, with each monster's `prizes` per faction for clearing its lair (`relics.json` has the relics units
  take up as prizes, see [Monsters](docs/rules.md#monsters-and-taming)), and `factions.json` how a faction's units earn experience (see [Evolution](docs/rules.md#evolution)), whether it
  tames monsters, how a computer player plays it (`aiStyle`: `waves` or `balanced`, see
  [Winning and computer players](docs/rules.md#winning-and-computer-players)), and whether its buildings are hidden
  under fog of war until a rival comes that many columns close (`hiddenVillage`, Clan Kage's 5, see
  [Clan Kage](docs/rules.md#clan-kage)), and whether it keeps clan honour (`honour`: what each contract earns and
  each dishonour costs; a unit's or tech's `honour` is the honour it costs, see [Clan Kage](docs/rules.md#clan-kage)).
- **Walls, gates and towers** in `buildings.json`: walls and gates come in tiers, where `"upgrade"` names
  the building one is turned into where it stands (so only the first of a chain is ever laid) and
  `"facing"` the building that goes up on each free side of an upgrade when it is done (a stone wall is
  three columns thick). `"sturdy"` multiplies the damage each of its blocks takes, `"thick": true` marks a
  thick, solid one (close-up blows do `"thick"` in `roles.json` times less, and a unit with `"blast": true` in
  `units.json` topples it, see [Combat](docs/rules.md#combat): thick walls) and `"walkway": true`
  lets ranged units be posted on top. A building of `"kind": "tower"` is solid to its top, is put up alone
  or onto the player's own walls, and gives the units posted on it `"aim"` (the share in a hundred of
  their would-be misses that land, and a fifth of it more shots to the head). The materials
  `"wall": "palisade"` (a barrier's stakes), `"rampart"` (pale stone with battlements) and `"trestle"` (a
  watchtower's open frame) are theirs (see [Combat](docs/rules.md#combat): wall tiers, facings, towers).
- **City-states** (`citystates.json`): each town's totem (a building of kind `totem` in `buildings.json`)
  and how soon it stands again, its guards, the tribute its holder gets, what its caravans trade, its
  mercenaries (units whose `hiredFrom` names it), its lair monster and what its huts are built of (see
  [City-states](docs/rules.md#city-states)).

The tech tree screen (K) shows your faction's techs in columns by how many techs lead to them, with
lines from each tech to what it opens up: green when researched, gold while being researched, bright
when you can start it now and dim otherwise. A discovery tech not yet discovered says what to do for it
("Search an old ruin"). All the numbers are first guesses for playtesting.

### Headless matches and replays

`tools/MatchRunner` runs a match with no Godot at full speed (a 10-minute match with 200 units takes
about 20 seconds, mostly pathfinding). It either generates a match with scripted players from a seed
or replays a command log, records the state hash every N ticks, and fails if repeated runs differ.
Command logs are plain text and double as replays:

```bash
dotnet run -c Release --project tools/MatchRunner -- --minutes=10 --record=match.log   # generate + check
dotnet run -c Release --project tools/MatchRunner -- --units=500 --minutes=5           # bigger armies
dotnet run -c Release --project tools/MatchRunner -- --log=match.log --runs=3          # replay a log
```

The replays the game saves are command logs too: `--log=FILE` plays one back, checks it replays the
same, and prints who won and when. In the game, the end of match panel and the start screen's Replays list play one
back to watch (`ReplayPlayback`, `game/scripts/ReplayBar.cs`; `scripts/ui-replay-screenshots.sh`). A saved game (issue #379) is a command log too, cut where it was saved, with
`you`, `computer` and `hash` lines the match runner ignores; the game carries on with one with `--load=FILE`.

`--profile` with `--ai` prints, every five game minutes and at the end, where the time went: the
simulation's systems one by one (`Simulation.Timings`), the computer players' thinking, and how many
path nodes were searched. Each computer player's thinking is timed by part too (`AiTimings`, set on
`AiPlayer.Timings`; timing changes nothing in the match): every five minutes its slowest single think and the
part, and the part within it, that took most of it (`p3 46.7 (economy, shipyard 23.4)`), and at the end every
part's time in all and slowest once (a part after a colon, `economy: bridges`, is within the one before it). A
stutter in a match is usually one slow think; to see inside a part, sample the match runner with `dotnet-trace`
(`--profile dotnet-sampled-thread-time --format Speedscope`). For example, the large map with everything on:

```bash
dotnet run -c Release --project tools/MatchRunner -- --ai --levels=hard,hard --world=1024x128x1024 \
  --minutes=40 --fog --daynight --dominion --awakening --profile --runs=1
```

On the vast map the whole-map searches were the stutters: so the ways over the water (`Ways`, from
`BoatSystem.WaysTo`) are worked out only as far as something reads them, over the water as it was when they were
asked for, and the path searches' distances to the nearest road (`PathService.RoadDistance`) are brought up to date
only round the roads laid or taken up. Both give the same numbers as the whole-map search (`WaysTests`,
`RoadDistanceTests`), so matches play out the same.

`--conquest` plays a whole conquest headless (`tools/MatchRunner/ConquestPlay.cs`), a computer player standing in for
the conqueror in every battle as the game sets it up: `--faction` (default settlers), `--level` (the stand-in's, default
normal), `--difficulty` (squire, captain or warlord), `--seed` (the run's), `--route=short` to march on the last region
as soon as it can be attacked, `--minutes` a battle at most (default 60, then counted lost), `--as-made` for the realm as
it was made. Each battle prints its holders and twists, how it ended, the reward picked and the honour guard carried.

`--battle` plays a stress match for timing a big late game (`BattleBench`): six sides from the usual start in test
mode (`--players`), each given at once a town of about 32 finished buildings in its faction's looks with its workers
on automatic, and `--soldiers=N` (default 80) of its own soldiers attack-moving into one battle in the middle of the
starts, sent in again whenever they stand idle; `--minutes` defaults to 3. With `--profile` any replay (a `--log`, or
`--battle`) prints how long the match took to build (map, walk graph, wilds), then each game minute the time a tick took,
the slowest tick and what took it, the memory the rules hold (`heap`, after a full collection) and allocated that minute
(`made`), and the biggest systems; at the end, the average and slowest tick after the first minute (the first ticks
warm the code up). `--max-tick-ms=N` and `--max-slowest-ms=N` fail the run (exit code 1, `TOO SLOW`) when those are
over N: CI's speed check runs the battle bench with `--max-tick-ms=8 --max-slowest-ms=150`, about four and ten times
what it takes on a 4-core machine.
The first line names the battlefield's column. `--record=FILE` saves the battle as a scenario for the game's drawing benchmark (see Benchmark):

```bash
dotnet run -c Release --project tools/MatchRunner -- --battle --profile --runs=1
dotnet run -c Release --project tools/MatchRunner -- --battle --minutes=0.5 --runs=1 --record=build/battle.rtslog
```

With `--ai`, `--players=N` (2 to 7) plays a free-for-all of N computer players (issue #323): the map gets a
start for every player, even players on the west coast and odd ones on the east, each coast's starts spread
evenly from north to south. A command log records it as `players N`. `--teams=0,1,0,1` puts the players on teams,
in player order (two against two here: evens on the west coast, odds on the east, so each team shares a coast; see
[Allies](docs/rules.md#allies)), recorded as `teams 0 1 0 1`. For example, four sides:

```bash
dotnet run -c Release --project tools/MatchRunner -- --ai --players=4 --levels=hard,normal,classic,easy --fog --minutes=40
```

For balance runs with `--ai`: `--runs=0` plays the match without replaying it (half the time), `--armies` prints each
player's soldiers by kind and its tamed monsters every 5 game minutes, and `--mission=ID` plays a story mission from
`data/missions.json` (give its factions, leaders and levels too). Campaign mission 5, Hard Settlers against its Normal
Orc rival:

```bash
dotnet run -c Release --project tools/MatchRunner -- --ai --mission=firstblood --factions=settlers,orcs --leaders=none,korrak \
  --levels=hard,normal --fog --daynight --minutes=60 --runs=0 --armies
```

Scripted players dig and build near their home and, once a second, send a slice of their army (100
units each by default, `--units=N`) to their start or their dig site, attack-move it to the map centre
or the enemy start, set it on the nearest enemy or an enemy building, or have its sappers tunnel.
Every two seconds they also make an economic move from their town hall: gather, build, farm or smelt,
research a tech, train a worker or soldier, lay a road, raid an enemy storehouse, or change their
automation (automatic workers, repeat, stances or the form a unit type takes on its own); when one of
their units can evolve, half the time they evolve every unit of its type that can instead. Now and then
they send a slice to the nearest wolf lair, and half the time they ride or recruit the monsters they beat.
They also send their raiders at the city-states' totems, send idle caravans to trade with them, and hire
mercenaries where they hold the town.
CI runs `scripts/determinism.sh` on every PR and push: it replays the match twice in one process and
again from the saved log in a second process, and uploads the log and hash traces.

**Networked matches** (issue #382): `--net-host=PORT` (0 for any free port) hosts a match and waits for `--peers=N`
(default 2) PCs in all; `--net-join=ADDR:PORT` joins it. Each PC's computer players play its own players through a
`LockstepSession` (peer k plays player k, the host the players past the last peer of `--players`), and each prints
its final state hash, which must match (`--seed`, `--world`, default 256x64x256, `--fog`, `--minutes`, default 5, and
one `--levels`). `scripts/net-match.sh` runs them on localhost; CI plays three PCs and four players for 5 minutes.
In the game, `--net-host` (with `--net-port=N` and `--net-peers=N`) opens the host's lobby and starts once that many are
in, and `--net-join=ADDR[:PORT]` joins, as `scripts/ui-net-screenshots.sh` does. Joining a match that has started
under the name of a player whose connection was lost rejoins it (issue #400), as `scripts/ui-rejoin-screenshots.sh`
does. Spectators (issue #409): `--net-watch=ADDR:PORT` watches the match there, in the match runner (with
`--watch-after=SECONDS` to come late) and in the game; `NET_WATCHERS=N scripts/net-match.sh` adds N late spectators,
who must end on the players' hash (CI adds one), and `scripts/ui-watch-screenshots.sh` has a spectator come late,
catch up, and pause with the players. Handmade maps (issue #429): the match runner's `--make-map=FILE` writes a small
playable map, and `--net-host` with `--net-map=FILE` hosts a match on it, sending it to every PC (CI plays one with a
late spectator); in the game, `--net-host --net-map=NAME` hosts the map NAME from the maps folder, as
`scripts/ui-netmap-screenshots.sh` does.

### Scripted input

`--input="STEPS"` (or `--input-file=PATH`) drives the game with scripted mouse and keyboard input:
steps such as `drag 500,300 900,600`, `click 1150,330 right`, `key space`, `key pagedown*14`,
`camera X,Z YAW PITCH DISTANCE`, `shot PATH` and `print`, separated by `;` or new lines (the full list is
in `game/scripts/InputScript.cs`; `clickworld X,Y,Z` clicks a block wherever the camera shows it, and
`clickui NAME [right]` clicks (or right-clicks) a HUD button by name, such as `tech_roads` or `train_worker`; `hoverui NAME` rests the mouse on one (to show its tooltip); `hoveralert KIND` rests it on the newest alert of that `GameEventKind` on the alerts column; `clickmap X,Z [right] [ctrl]`
clicks the minimap where that column is drawn; `clickunit [N]` clicks where your Nth newest unit is drawn (`scripts/ui-canopy-screenshots.sh` clicks spearmen under the trees with it); `dragworld` drags
between two blocks; `waitmatch` waits for a match started from the start screen; `untilend [FRAMES]` waits until the match is over for you, `untilfinale SECONDS` until the finale has played that long, and `skipfinale` skips the finale (`--finale=on` plays it in a scripted run); in test mode `damage X,Z AMOUNT [KIND [FROMX,FROMZ]]`
hits the building on that column, as `scripts/ui-repair-screenshots.sh` does before its workers repair the wall; KIND says
what hit it (`blow`, the usual one, `blast`, `fire`, `crush` or `undermine`) and FROMX,FROMZ where it came from, which
together decide how a building it brings down falls, as `scripts/ui-collapse-screenshots.sh` brings one down each way
(`untilcollapse wreck [N]` waits until N buildings are coming down at once, `untilcollapse over [N]` until N pieces are
going over, `untilcollapse fallen N` until N have fallen in all, `untilcollapse down` until all of it lies still,
`untilcollapse bay [N]` and `untilcollapse roof [N]` until N walls have folded in and N roofs have fallen in on
buildings that stand, as `scripts/ui-collapse-stages-screenshots.sh` waits for each stage of a hall, and
`untilcollapse hurt X,Z [PERCENT]` until the building on that column has lost that much (25) of what it can take, as
`scripts/ui-collapse-detail-screenshots.sh` waits for the house its spearmen hack at; `print` gives the newest building
to fall in `last_fall` as `ID:STYLE:CAUSE:SIDE`, the side it gave way on, which is the side it was most broken on and
not the side its last blow came from, with `:to_WAY` after it for one that went over whole (`stone_tower:Toppled:Blow:east:to_west`),
and counts the towers and towers' tops that went all the way over in `went_over` and those that something stopped on
the way in `stopped_short`, as `scripts/ui-collapse-fight-screenshots.sh` checks),
and `lightning X,Z` calls down a bolt aimed at that column, as `scripts/ui-lightning-screenshots.sh` does, and `lair MONSTER X,Z` puts down a lair of that monster with its pack, as `scripts/ui-living-wilds-screenshots.sh` does to set a wolf pack and a boar herd at feud;
for the look alone, changing nothing in the match: `lighting LEVEL` sets the Lighting quality, `hour H` lights the
world as at that hour and `sky WEATHER` as in that weather (`off` gives each back to the match), `flash LEVEL` holds
a flash of lightning at that strength (0 to 1, `off` lets it go), `grade on|off` turns the colour grade and
the vignette on or off, `softfocus on|off` the soft focus up close, `env PROPERTY VALUE`
sets a property of the world's Environment by its engine name, `debugdraw MODE` draws a debug view, and `camera`
takes a place by name (`start0`, `lava`, ...) or `here` in place of `X,Z`).
`scripts/ui-screenshots.sh` uses it to box-select the starting units, order them to move, pause, and
cut a hill with the height slice; `scripts/ui-economy-screenshots.sh` sends the workers to dig the
stone outcrop, researches roads from the tech tree, places and builds a house, queues a worker at the
town hall and lays a road; `scripts/ui-shrine-screenshots.sh` starts with `--goods=100`, researches Basic
magic, puts up a shrine beside the town hall and has a worker keep it, so the mana in the top bar rises as it
channels the crystal; `scripts/ui-sawmill-screenshots.sh` puts up a sawmill beside the town hall and has a worker
work it, so planks show in the top bar; `scripts/ui-mason-screenshots.sh` researches Better tools and Masonry, puts up a
mason's yard beside the town hall and has a worker work it, so the cut stone in the top bar rises; `scripts/ui-siege-screenshots.sh` (test mode) puts up a siege workshop, trains a catapult there and sends catapults at an Orc barracks until it falls; `scripts/ui-ram-screenshots.sh` (test mode) trains a battering ram at a siege workshop and sends rams at an Orc stone gate with archers behind it until it breaks; `scripts/ui-combat-screenshots.sh` starts with `--battle=16` at the map
centre, sends a sapper to tunnel under the enemy house and attack-moves the rest of the army through
the enemy; `scripts/ui-automation-screenshots.sh` makes the starting workers automatic and the soldiers
hold their ground, puts the town hall on repeat, then makes every worker automatic and waits for them
to put up a house on their own; `scripts/ui-evolution-screenshots.sh` starts with `--xp=150`, turns the
spearmen into knights with the evolve button, sets the archers to become longbowmen on their own, evolves
the rest, and selects one knight; `scripts/ui-monsters-screenshots.sh` plays the Orcs (`--player=1`), whose
starting units attack-move into the nearest wolf lair and beat the pack, then picks a beaten wolf with
the Beaten button for a spearman to ride and the next to recruit, and plays the Settlers, who clear
their lair for its reward; `scripts/ui-citystate-screenshots.sh` starts with `--goods=1000 --houses=4`,
picks the goblin town from the top bar, clears the wolf lair on the road and breaks the goblins' totem
with the starting units, hires a goblin of each kind, and trains a caravan and right-clicks the town with
it, then waits for the trade and tribute to come in, and last picks the ogres' hold, then the kobolds' warren (in the deep caves, through the height slice) then the troll bridge, then the centaur camp and then the merfolk cove from the top bar; `scripts/ui-match-screenshots.sh` starts with `--menu`, picks the
Orcs on the start screen with the computer playing the Settlers, surrenders, checks the Defeat panel
and that the match runner plays the saved replay back to the same end, goes back to the start screen,
and then, from the command line with `--units=40`, brings down the Orcs' town hall for a Victory;
`scripts/ui-fog-screenshots.sh` switches fog of war off and on again on the start screen and starts a
`--battle=16` match without a computer player, checks that the enemy army out of sight is not drawn,
attack-moves until it is, and checks that without fog of war every enemy unit shows. `scripts/ui-alerts-screenshots.sh`
selects one idle worker after another with the Idle workers button, builds a house and clicks its
alert from far away to bring the camera back, then attack-moves a `--battle=16` army into the enemy's
and clicks the under attack alert. `scripts/ui-minimap-screenshots.sh` checks the minimap shows the units, buildings
and the camera's outline, moves the camera by clicking it and hides it with F3, then in a `--battle=16` match
with fog of war sends the army by right clicking it and attack-moves it with a Ctrl+right click. `scripts/ui-test-mode-screenshots.sh` starts with `--test-mode` and uses the test panel
to put down trees, a pond, lava, wolves, the Orcs' spearmen and barracks, a wolf lair and blood, turns on
invulnerability, sets dusk and rain, saves the scenario and loads it back (`select NAME ITEM` picks from an
option list, `spin NAME V` sets a number box or slider). Each checks the
printed UI state and saves screenshots. CI deals them into 8 shards (one job each) on every PR and uploads the
PNGs and each script's output (`logs/`) as the `ui-screenshots-...` artifact, one folder per script.
`scripts/ci-ui-shard.sh` runs a shard: three scripts at a time (`UI_SCRIPT_JOBS`), each with its own Godot user
folder and a time limit. A script with a `# CI: alone` line in its header (the ones that play a networked match
across several game windows) runs after the others with the runner to itself. A script that failed is run once
more, alone: one that then passes is reported as flaky, not as a failure. The scripts keep only the lines of a
game's output that they check, so after the output of a try that failed the runner prints what its game runs last
wrote to their error streams (a crash's backtrace), the end of the game's own log (`user://logs/godot.log`) and the
machine's memory, and keeps those logs whole in `logs/NAME.N.game`: a flaky warning names the first try's exit code,
and 134 is the game crashing. `UI_SCRIPT_JOBS=3
scripts/ci-ui-shard.sh OUT_DIR --shard 3/8` runs a shard as CI does, and `scripts/ci-ui-shard.sh --list 3/8` says
which scripts are in it. A new `scripts/ui-*.sh` is picked up by CI automatically; put a `# CI: skip` line in its
header to leave it out.

A scripted run draws only the frames its screenshots are taken from (the three before each `shot` is saved).
Without a graphics card, drawing the world takes over a second a frame, and that was most of a script's time.
So that a script's frame counts mean what they did, a frame that is not drawn is held until it has lasted
1/7 s (1/30 s on the start screen, where frames were quick already): it then carries the same 2/15 s of the
match as a drawn frame does, and a script reads the same ticks and hashes either way. Before the frames of a
screenshot are drawn the land's meshes are finished for where the camera is, however long that takes, so a
picture does not depend on the PC's speed. To draw every frame, as a played game does, add `--draw=all`:
`RTS_ARGS=--draw=all scripts/ui-dig-screenshots.sh`. In such a run (to film it, say, with the engine's
`--write-movie`) the steps `draw off` and `draw on` stop drawing and start again, to pass quickly over a long wait.

`Optimize=true` in the environment (`export Optimize=true`, or `Optimize=true scripts/ui-dig-screenshots.sh`)
makes every `dotnet build` and `dotnet test` an optimised one: still the Debug configuration, the one Godot runs,
with the compiler's optimisations on. The simulation, world generation and meshing then run two to three times
faster and give the same results. CI builds the game for the UI scripts and runs the simulation tests that way.

### Sound and music

Every sound and all the music are written by the game itself in code (`game/scripts/Sound/`: `Synth.cs` the
building blocks, `SoundBank.cs` the effects and loops, `MusicBank.cs` the music and its stingers, `Sounds.cs` what
plays when); there are no sound files and nothing recorded or sampled from elsewhere. The music is a loop of 16 bars
in four layers (`MusicLayer`: calm, tension, battle, climax) faded by `Sounds.Target`, and six stingers (`Sting`)
played on its next half beat, each written for every chord of the loop (`MusicBank.StingChord`) so it sounds in the bar's chord and tempo, when a big moment lands
(`Sounds.Moment`). The buses: `Master` (hard limiter at -1 dB), `Effects` (a gentle compressor), `Ambience`, `Music`
(the stingers) and `MusicBed` under it (the layers, ducked by a compressor keyed by `Effects`). `print` gives
`sound_kinds`, `loops` (with `Roar`, the host fighting), `music` (with `Climax`), `stingers`, `fighters_near` and
`voices_peak` (the most world voices busy at once, of 40). `--music-demo=PATH` writes two minutes of the music
through a made-up battle to a WAV file and prints its peak and clipping, and `scripts/ui-sound-screenshots.sh`
checks it all (with `RECORD=1` it also films the battle and checks its sound track for clipping).

### Benchmark

`--benchmark[=SECONDS]` (default 10) loads the full 512×64×512 region, digs 100 blocks per second
near the camera while it slowly orbits, then prints one `BENCHMARK ...` line with load time, FPS,
frame-time percentiles, frames over 16.7 ms and main-thread CPU work per frame, and quits. The line
is also appended to `user://benchmark.txt` (on Windows `%APPDATA%\Godot\app_userdata\RTS\benchmark.txt`;
change with `--benchmark-out=PATH`). On a Windows build run `RTS.exe -- --benchmark`.
Add `--units=1000` to also spawn 1,000 of your units around the camera; every 8 seconds they are all
sent to one new point near the camera, so they keep walking around the holes being dug
(`RTS.exe -- --benchmark --units=1000`).
The cloud dev container only has a software renderer, so its FPS numbers are not representative
(`clock_avg_ms` is the time a frame really took there; the engine's own figure is rounded to whole screen
refreshes). The line also says how the world was drawn: `lod_chunks` and `lod_tris` are the chunks and
triangles at each level of detail (half-size ground / full detail / bigger voxels / plain blocks),
`mesh_mb` the vertex data on screen, `fine_world_mb` the half-size blocks' storage, and `fine_upkeep_ms`
the time spent keeping them right as blocks changed (`fine_upkeep_columns` block columns of steps worked
out again; the benchmark digs a hundred blocks a second, far more than a match does).

To time the drawing of big towns and a big battle, play a battle bench scenario (above) without digging:
`scripts/benchmark.sh 20 --scenario=build/battle.rtslog --benchmark-digs=off --focus=start0 --cam-distance=90` for
a town, `--focus=X,Z` with the battlefield's column for the battle (the scenario plays on, not paused). The line adds
`dressed`, `modelled`, `dressing_tris`, `model_meshes` (meshes made and shared) and `units_alive`.

### Levels of detail and half-size ground

`ChunkRenderer` draws each chunk as finely as its distance from the camera calls for (`ChunkLod`), and
re-meshes a chunk on a worker thread when the camera crosses a line (with a little slack, so nothing
flickers on it). A chunk whose blocks changed goes ahead of those that only change level, on the workers
and onto the screen, so what was dug or fell shows at once however fast the camera is moving:

- **Half-size ground** up to 90 m: see below.
- **Full detail** up to 100 m: whole blocks, trees and buildings in fine voxels.
- **Bigger voxels** from 100 m: trees, buildings and rubble in voxels four times the size, two to a block
  (`StructureMesher.Shrink`): the same shapes for well under half the triangles. Trees and buildings are
  seven eighths of the world's triangles; the ground is the other eighth.
- **Plain blocks** from 250 m: everything as whole blocks with no shading in the corners, a seventh of
  the triangles. Crowns get the colour their leaves have on average (`ChunkMesher.HorizonColor`).

`--lod=off` draws everything as finely as the nearest; `--lod-reach=A,B,C` sets the three distances.

Memory on the big maps: from 100 m a chunk with solid ground over every one of its columns (the deep rock
and its caves, under the land) is not meshed at all (`ChunkRenderer.Buried`); it was a quarter of the far
land's triangles. With the height slice on they are meshed again (`SetSliced`), and digging down to one
makes it dirty, so it is looked at again then. Loading meshes the chunks in batches of 512
(`LoadBatch`), each batch's vertex arrays handed to the engine before the next is made, and collects
the garbage before the match starts: holding every chunk's arrays at once was gigabytes at the peak.
Peak memory with the fog off, after (before): usual map 2.2 GB (3.5), large 2.5 GB (4.7), vast 4.2 GB (8.2),
measured on the software renderer, where the meshes are in the same memory.

The ground and water are drawn **low-poly** by default (`LowPolyMesher`, `ChunkRenderer.LowPoly`): the
ground is one smoothed surface over the blocks (surface nets: a vertex in each cell between eight block
centres where ground meets open space), flat-shaded, a colour to each triangle. Flat ground stays exactly at
the height the rules have it and steps become slopes; each vertex is nudged by a gentle swell a few blocks
across (fixed by its world position, so chunks meet without seams, and never where ground meets a building,
tree or bush), so flat land breaks into broad facets. Steep grass turns to bare earth. Natural ground,
ores, lava, crystal, ice, farmland and roads are smoothed; buildings, trees, rubble, bushes and stumps keep
their voxel look. Water is a triangle pair to a block, its surface lowered a tenth of a block and rolled by
soft waves in the water shader (vertices on the surface marked in UV.x), each triangle lit as one facet.
Along a shore the surface is carried on over the block of land beside it (`LowPolyMesher.Shore`), level with
the water where it touches it and dipping under the land at its far side, so the water ends where the smoothed
land rises out of it and not along the blocks' edges; land a block or two wide between two waters, a drop
beside the water and anything that is not smoothed ground keep the side the water had before. The water shader
(`TerrainMaterials.WaterCodeFor`) reads what is under the water from the picture's depth: clear over the
shallows with ripples of sunlight on the bed, dark over the deep, foam where it runs out to nothing (the shore,
a hull, a wading unit's legs). Each facet mirrors the sky as it is drawn and, on the full renderer from Medium
Lighting up, the land: the mirrored view is followed across the picture already drawn behind the water
(`mirrored_land`; 14, 26 or 40 steps by Lighting quality, `WorldLighting.WaterMirrorSteps`, `water_mirror` in
`print`), so it can only show what is on screen.
A generated map is an island, and the sea does not stop at its edge: `OuterSea.cs` draws one more sheet of
water in the same material from the edge out to the horizon (found from the water standing on the map's rim,
`SeaLevelAtEdge`; a handmade map with land at its edge gets none; `outer_sea` in `print`). It has the map's
waves for its first 40 blocks, fading to flat by 168 (the share of the waves a point has is its UV.x), and its
facets grow with the distance. The map's bed carries on under it in the land's material (`BuildBed`, at the level
and of the block most of the rim's sea lies on, `BedAtEdge`; `outer_bed` in `print`): a little of the sunlit bed
shows through the map's water, and without one the sea past the edge was a deeper blue than the sea beside it.
Along the map's edge the sheet has a point to every block, where the map's water has its own, moved by the same
waves, and the map's water has no side at the edge of the world while the sea goes on beyond it
(`ChunkRenderer.SeaBeyond`, `LowPolyMesher.SeaBeyond` in `BuildWater`): one surface, with no line where the map
ends.

The last thing done to the picture is its grade (`WorldLighting.Grade.cs`, the full renderer only): a 32-cubed
table of colours the tone mapper looks every pixel up in (`Environment.AdjustmentColorCorrection`), written from
a look (`Grade`: the colours the dark and the bright tones are drawn toward, contrast, vibrance, lift, gamma)
blended from the looks for noon, the golden hours, night, storm, fog, an eclipse and a blood moon by the hour and
the weather (`GradeFor`), and written again only once the look has moved on (`grade_writes` in `print`). A canvas
layer under the HUD darkens the corners of the screen.
A colour already of the hue the grade pushes toward is pushed less (`Pushed`), so the night's blue shade deepens
the land without turning a sea that is blue already to ink. With the camera within 30 metres of what it looks
at, the land far behind goes softly out of focus (`WorldLighting.Focus.cs`: the engine's depth of field on the
camera, far side only, at its softest from 12 metres in; Lighting at High or Ultra and the Options panel's
Soft focus up close, `GameSettings.SoftFocus`; `soft_focus` in `print`). Water is see-through and leaves no
depth, so while the soft focus is on a sheet that draws nothing lies on the sea and marks its surface for the
focus (`SeaAt`, `sea_marked` in `print`): without it the sea was focused as its bed, and soft round a ship.
By night the water is rougher to the light (`moonlit` in the water's shader, from `TerrainMaterials.SetNight`)
and the moon's highlights are turned down (`WorldLighting.MoonGlint`), so the moon lays a broad path on the sea
where a low camera saw a white pillar.
It is a look only: the rules, the mouse and everything standing on the ground still go by whole blocks, so
a unit on a smoothed step can stand up to about a sixth of a metre off the drawn slope. The mouse is aimed
about where the slopes are drawn (`VoxelRay.CastLowPoly`: the ray is marched in half blocks, a step's
shoulder given up and its foot counted as the ground under it), so a click at the foot of a slope or over
a pit's rim lands where it looks to. The half-size
ground below is not built in this look. `--terrain=voxel` brings back the old look (half-size blocks
near the camera), `--terrain=blocks` whole blocks everywhere.

Trees, bushes and what grows on the ground go **low-poly** with it (`LowPolyFoliage`; `--plants=off` for voxel
trees and bare ground). Trunks are six-sided posts through their blocks (`Trunks`, `Post`), flared at the foot,
tapered at the top, fatter where wood stands side by side; crowns are one faceted clump per 4-block cell of the world
the leaves fill (`Crowns`, `Blob`: an icosphere stretched to how far the leaves spread), pines a cone per cell
(`Cone`), flat-shaded a facet at a time, lighter on top. Giant mushrooms keep a smoothed surface over their blocks
(surface nets). However a tree is cut, felled or grown its shape follows the blocks. An orchard's fruit trees are a stout trunk under one round crown with red fruit on it, smaller as raiders cut it down, and saplings a stem with a tuft (`Orchards`); a felled tree's logs are eight-sided logs along their line with the cut wood at the ends (`Logs`). Blocks outside the chunks are drawn the same way (`LowPolyPieces`): a felled tree swinging down, a falling piece (its ground a rough faceted lump, `Rocks`; its trees and timber, stone and roofs as they stood) and the see-through ghosts of plans, sites and ruins, whose low-poly blocks still to come are drawn as `LowPolyBuildings` will draw them once built. The ground's vertices are
drawn toward their neighbours, up and down as well as across, before they are nudged (`LowPolyMesher.BuildGround`),
so a step of a block spreads into a gentle slope and steps across the block grid read as smooth banks; the land is
smooth-shaded and coloured by vertex, so no block's square shows. It is worked out over `LowPolyMesher.Margin`
blocks round the chunk (`ChunkRenderer.Build` copies that wider box), so chunks meet without seams. Low steps on
grass stay green; only banks and cliffs show earth. Berry bushes are a leafy mound with red
berries, herbs a pale clump with white flowers. Near the camera (`ChunkLod.Near` and closer) the ground gets cover
fixed by world position: two to seven tufts of two-sided grass blades on every block of grass, anywhere on it, thicker and taller in meadows (`Meadow`, `Blade`), patches of flowers, reeds on
shores and mud, pebbles and boulders on rock, scree and sand, sitting on the smoothed surface
(`LowPolyMesher.TopAt`). None of it is in the rules: nothing blocks a unit. Grass, flowers, reeds and bushes sway at
their tips (`GrassMark`, sway in UV.x) with normals tipped skyward so they are lit like the ground; crowns sway and
turn see-through over units like leaves (`SmoothLeafMark`). The dusk tree, orchards and falling trees keep their
voxel look.

With `--terrain=voxel` the ground is drawn in **half-size blocks** (0.25 m) within 90 m of the camera, with every step of open
natural ground split in two (`Rts.Sim.World.FineTerrain`): the top half of a ground block goes wherever
the ground is nearer to lower ground than to higher ground, so a hillside climbs in quarter-metre steps
and the edge of a plateau gets a shoulder. It is a look only. The rules still run on whole blocks: units,
buildings, digging, pathfinding, maps and replays are unchanged, and what stands or lies on a lowered step
(units, their bars and icons, blood, order markers, the rally flag, road, dig and formation marks) is
drawn a quarter of a metre lower; a ring lies as high as the highest ground of its level under it, so the
whole step beside a lowered one does not hide half of it. The finer world is a second `VoxelWorld` of 1024x128x1024 blocks made
at load (53 MB against 8 MB); trees and buildings are drawn from the whole blocks as before.
`--terrain=blocks` draws whole blocks everywhere instead.

As the world changes, `Rts.Sim.World.FineWorld` keeps the finer world what it would be if it were made
afresh: the ground round a new pit gets its shoulder, a step that is built on is filled in, and it comes
back when the building or rubble on it is gone. A change to the ground's height has the steps within
eight blocks of it worked out again before the next frame (600 block columns a frame at most, so a great
collapse settles over a few frames); any other change only those beside it.

The mouse is aimed at what is drawn (`VoxelRay`): its ray is marched through the half-size blocks where
they are on screen, so a click on a lowered step lands on that block and not on the one behind it, and
the terrain tool's right click on one puts its stone on top of it. Scripted clicks (`clickworld`) aim at
the top of a block as it is drawn.

Falling ground (`FallingRenderer`) looks as it did standing: a piece is drawn with the ground's own look
(`TerrainMaterials.Piece`: the shade, grain and block lines it had, carried along as it tips), in
half-size blocks with its lowered steps still lowered, and half-size chunks crumble off it as it falls
and fly out where it lands. That is for show: the rules' pieces are whole blocks, and where the rubble
lands is theirs to say.

Known gaps: a plan's ghost stands where the building will (a quarter of a metre over a lowered step,
which is filled in when it is built), a piece that breaks apart in the air is whole blocks again, and the
ground steps up a quarter of a metre where half-size blocks give way to whole ones (90 m off).

To run any script that starts the game with other flags, pass them in `RTS_ARGS` (space-separated; the
command line wins): `RTS_ARGS=--terrain=blocks scripts/ui-dig-screenshots.sh`.

### Low-poly buildings

With the low-poly ground, the town's common building blocks are drawn low-poly too (`LowPolyBuildings`):
timber walls (`planks`), doors, and thatch and tiled roofs (`thatch`, `roof_tile`) become a few flat-shaded
faces each instead of fine voxels. The stepped roof the rules lay is drawn as true slopes: each top corner of
a roof block is high where roof goes on above it or runs on level all round it, and low otherwise, and the
top is split along the odd corner out so hips and ridges fold the right way; the bottom course overhangs the
walls with a soffit under it. Timber walls get boards in three shades, corner posts, a post every other
block, a sill and a top beam, and on the outside (not facing a room's floor) windows set back with shutters
and glass that lights up at night. Doors are planks set back in a timber frame with iron bands. It is a look
only, block by block, so a building still goes up course by course and is knocked apart block by block.
Stone and the defences are low-poly too (`LowPolyBuildings.Walls.cs`): house stone (`stone_brick`) is laid
in courses of bevelled stones, with flagstones on top, arrow slits, slate roofs on its slopes, merlons on its
battlements and chimney pots with a sooty flue; walls, gatehouses and stone towers (`rampart`) are paler
masonry with a string course, a deck of flags half a block down and a merlon every other block, always one
at a corner; a wooden wall's top is a deck of boards between board merlons with gaps to shoot through;
barriers (`palisade`) are hewn stakes with pale points and a rope band; watchtowers (`trestle`) are a frame of
posts, girts and braces with a railed deck and a ladder inside; gates are plank leaves set back between
posts with iron bands and studs. The rest is in `LowPolyBuildings.More.cs`: a bridge's planks (a plank block
with nothing solid under or on it) are a deck of boards across the way on two stringers with a rail on posts
along each open side; floors are boards with butt joints; siege ladders are two rails and two rungs a block;
the Elves' living walls are four winding trunks a block over a dark heart, crowned with leaf tufts; and a door
in hive earth is a dark tunnel mouth with an arched lip. Hive earth itself and rubble are smoothed with the
ground (`LowPolyMesher.SmoothedToo`), so the Deepfolk's buildings rise as banded earth mounds and wrecks and
falls leave heaps, strewn with broken stones or splintered beams (`LowPolyFoliage.BuildCover`).
`--buildings=voxel` brings it back for these blocks too; `scripts/ui-lowpoly-buildings-screenshots.sh`
(with `LOOK=voxel` for the old look) photographs a row of houses, the defences, and the workshops with a site
going up (`SCENES="town walls trades"` picks which) by day and night.

Each kind of building also has its own walls and roof (`BuildingStyles.cs`, drawn by
`LowPolyBuildings.Styles.cs` and `LowPolyBuildings.Roofs.cs`; `--styles=off` draws them all plain): houses, halls,
the market and the hospital half-timbered (whitewashed plaster in a dark frame of posts, rails and braces), barracks,
lodges and the sawmill of logs, the dock and fishing huts in weathered grey boards, the warehouse, siege workshop and
moonless shrine stained near black; roofs of mossy thatch, slate, copper gone green, ochre or black tiles; and most
under a gable roof whose ridge runs the length of the building to upright gable ends (the rules' stepped roof is
filled out to the ends with blocks that are only drawn). Every thatch and tiled roof is laid in rows running unbroken
across it, with thick edges, a peak (not a flat strip) along the top of a roof an odd number of blocks across and a
ridge cap; a styled building's roof is drawn 1.6 times as steep as the blocks it stands on (`Pitch`), which the
dressing's roof flags and belfries follow (`RoofTop`).

Each kind of finished building is then dressed with the things of its trade (`BuildingDressing.cs`, the
pieces in `BuildingDressing.Kit.cs`, a recipe per building id in `BuildingDressing.Looks.cs`): a stone step
and a lantern over the door (lit at night), a house's firewood, barrel and planters, a large house's porch, a
manor's columned porch, hedges and banners, a town hall's banners, notice board and flag (a great hall's and
keep's belfry and braziers), a storehouse's hoist with a crate on the rope, a barracks' weapon rack, shields,
training dummies and archery target, a smithy's glowing furnace mouth, anvil, ore and coal, a sawmill's sawpit,
planks and saw blade, a mason's cut blocks and banker, a market's striped stalls, a shrine's crystal, candles and
standing stones, a mine's timber portal and ore cart on rails, and the lodges, huts, hospital and great works
their own. Banners and flags are in the owner's colour. Each piece stands on a block of the building or on open
ground beside it, as the player remembers the world, so a knocked-out block takes its pieces with it; sites
stand in scaffolding rising with the work, in their people's style (BuildingDressing.Sites.cs: the Settlers' lashed
timber, the Dwarves' and Deepfolk's iron frames by a brazier, the Elves' and Fey's living stems leafing at the top,
the Orcs' and Reptilians' crossed logs with skulls, the Gravebound's bones with green lamps, the Kage's bamboo),
marked out with stakes and a line. ConstructionRenderer.cs draws building as it happens: each block set drops into
place and settles with a knock of dust, a hoist swings loads of the next block's stuff over the wall while the
builders work, a building being upgraded stands in scaffolding rising with the work, blocks a repair puts back are
set the same way, and when it is done the scaffolding topples, sparks go up off the roof, a new tier gets a column
of light, and the model settles into place. It reads the rules and changes nothing (`--construction=off` for the
old look; `print` gives `hoists`, `blocks_set`, `scaffold_falls`, `finishes`, `tier_flares` and
`construction_ms`); `scripts/ui-construction-screenshots.sh` photographs it (`RECORD=1` films it). It is a look only (units walk through it), drawn with the terrain's
material so fog, the height slice and lamplight work on it; `--dressing=off` leaves it out, and `print` gives
`dressed`, `dressing_tris` and `scaffolds`. Building windows count only the sides open to the outside, so room
walls get their windows.

Towns are lived in (`TownLife.cs`, with `TownLife.Folk.cs`, `TownLife.Goods.cs` and `TownLife.Looks.cs`): each
town hall the player has seen gets a 64 by 64 walking grid round it (the ground level in each column, building
footprints shut), townsfolk (the faction's worker model, its team colour toned to cloth) walking it by
breadth-first search between homes, the market, the well, fires, workshops and storehouses, the faction's animals
wandering in straight lines (a hand-made hen and dog, else the boar, deer, pack pony and wisp models), and goods
pieces heaped beside workshops and storehouses by their `Stock`. The mood: enemies fighting near the hall, the
governor's alarm or a building hit in the last 5 seconds make it raided (folk run in), the end of a raid or an
enemy town hall taken or destroyed sets it cheering for 24 seconds, the night sends home all but the faction's
night owls. All of it is drawn as `UnitRenderer.Extras` (detailed near, plain far), on the frame's time scaled
by the game speed, with its own random numbers; nothing is written to the simulation. The Town life option or
`--town-life=off|low|full` sets how much; `--town-life-check` compares the match's checksum before and after its
frame every 20 frames (`life_checks`, `life_changed`); `print` gives `life_towns`, `folk_out`, `folk_inside`,
`town_animals`, `goods_piles`, `towns_raided`, `towns_cheering` and `town_life_ms` (its cost a frame, averaged).

Some kinds of building have a sculpted model in place of their blocks (`BuildingModels.cs`, models in
`game/models/buildings/*.msh.gz` made in Blender by `scripts/restyle/buildings.py`, run with
`python3 scripts/restyle/buildings.py [NAME ...]` after `pip install bpy`): the house (a storybook cottage, its
thatch laid in rows of reed bundles), the barracks (a log hall under slates, a shield and crossed swords over the door), the town
hall (stone below, half-timbering above, a clock and bell tower with a spire) and the storehouse (a plank barn with
a hoist); then the rest of the common buildings in the same style: the large house, manor, market, smelter (its
furnace mouth always glowing: A 160), sawmill, mason's yard, hunter's and forester's lodges, fishing hut, quarry,
mine, siege workshop, field hospital, listening post, dock, great hall, warehouse, great barracks, castle keep,
shrine, sanctum, foundry and crystal lens; the two top tiers, the citadel (curtain walls of cut stone, a round tower
under a cone of slates on each corner, a great square tower through a steep slate roof, a gatehouse with a
portcullis) and the fortress (a stone hall under red tiles, a square tower either side of its gate), each tower
sculpted in the columns the building's blocks give it so that it goes over by itself; the Orcs' wolf lodge, the boar pen and the crab pots; and the great works:
the Hall of Legends (a columned hall under a gilded dome), the Beast Throne (a hide longhouse, a throne of tusks),
the Mountain King's hall (dressed stone, bronze doors, glowing runes), the Shrine of the Moonless Night (a pagoda
behind a torii gate), the Eldertree (a vast tree, a door in its roots), the Brood Mother's mound (mud, reeds and
eggs) and the Hollow Hill (a grassy hill with a round door); and the oozes' pool. The Queen's Chamber keeps its hive earth. A chimney
stands at the back corner, where the smoke rises. A faction can have its own model of a kind (`ID.FACTION.msh.gz`,
drawn for that faction's buildings in place of `ID.msh.gz`: `BuildingModels.ModelOf`). Every faction but the
Settlers and the Deepfolk has its own house, town hall, barracks and storehouse (`FACTION_STYLES` in the script): the
Orcs' log longhouses under hides with tusks and totems, the Dwarves' granite halls with stepped stone roofs and rune-lit
lintels, Clan Kage's dark wood houses with lacquered posts, paper screens and pagoda roofs, the Elves' homes of living
wood under leaves (the hall a hollow tree), the Reptilians' mud and reed huts on stilts (the hall a ribbed mud dome) and
the Fey's toadstools. A great work keeps its model
with blocks knocked out (it stands in the deep caves, where a few of its blocks often go). Roofs are laid piece by piece (`cover`: curved clay tiles, slates with clipped corners, wooden
shingles, thatch bundles), each course staggered on the one below. A model is drawn by the dressing on a finished building with the standard look;
`BuildingStyles` marks it so the chunks leave its blocks out. Sites and buildings being taken
down show their blocks; a building with blocks knocked out of it keeps its model, without what has gone (see
Buildings breaking and coming down, below). Shutters, banners, flags and the spire are in the owner's colour, glass lights at night.
`--models=off` keeps every building in blocks; `print` gives `modelled`. Each model is made into a mesh once for every
owner's colour and shared by all the buildings of that kind and colour (`BuildingModels.MeshOf`), with two lighter
levels of detail drawn by distance: past 80 m its corners snapped to a quarter of a block, past 160 m to half a block,
the triangles that fold away left out (`LevelFrom`, `Coarse`; about a third and a tenth of the triangles, a pixel or
two out from that far). `--model-lod=off` draws every model as made.

#### Buildings breaking and coming down

How a building falls is the rules' (`PhysicsSystem.BringDown` in `src/Sim/World/PhysicsSystem.Collapse.cs`, see
[How a building comes down](docs/rules.md#combat) in the rules): it caves in, is blown apart, burns down, is
flattened, slumps or goes over, in pieces that come down over two or three seconds, and what the game draws and plays
is those pieces and nothing else.

- **It keeps its look while it breaks.** A sculpted model is cut up by the blocks of the building it stands for
  (`BuildingModels.Parts.cs`: every triangle goes with one block, the big ones cut along the blocks' faces first, and
  where a block's share meets a block that has gone the break is closed with a rough face, the inside of a wall or the
  underside of a roof darker). A building with blocks knocked out is its model without those blocks' share, drawn a
  box of blocks at a time (`BuildingDressing.Broken.cs`); what still stands of one that has fallen is drawn the
  same way until the last of it is down (`PhysicsSystem.Wrecks`, `BuildingStyles` keeps its columns marked); and every
  piece that falls off either is the model's own share of its blocks (`FallingRenderer`, `PieceSource`), drawn from
  both sides (`TerrainMaterials.Broken`). A tower, a wall folding in or a chimney going over (`TopplingSection`) turns
  whole about its foot, and the pieces it breaks into where it lands go on turning the way it went. The models are cut
  up ahead of the first blow (`BuildingModels.Warm`).
- **The cut model looks like the whole one until something is gone.** A model drawn in parts must not change at the
  first block lost, so three things are settled as it is cut (`Cut` in `BuildingModels.Parts.cs`, with the model's
  skin laid into a grid a quarter of a block fine, `Inside`). Skin nobody can see while the building is whole (the
  lid of a storey under the next one, a prop's face against the wall) is left out, or it would close a room over
  again once its roof has fallen in (`ShutIn`). Skin whose back the open air reaches (a tent's hide, a lean-to's
  boards, a fence) is drawn from the front only, as the whole model draws it, or its back would show dark through
  the thin thing beside it (`BackOpen`; the mark rides in `UV.x`, and `TerrainMaterials.Broken` drops a marked
  triangle seen from behind). And the room is closed with its dark faces only where skin shuts it in on the far
  side: under an open shed or between a shrine's pillars there is no room to close (`Across`). `--models=cut` draws
  every model in parts from the start, to compare it with the whole one; `--models=cut-keep` cuts them as sculpted,
  with none of the three; `print` counts what each did in `skin_shut_in`, `skin_one_sided` and `room_left_open`.
  Every piece of every model is closed and right way out (`turn_out` in `scripts/restyle/buildings.py`;
  `BuildingModelTests.cs` reads every model and fails if a piece is inside out: one that is turns black, drawn from
  both sides).
- **A house breaks in stages** (the rules': `CombatSystem.Frames.cs`, `PhysicsSystem.Frames.cs`, see
  [A house breaks in stages](docs/rules.md#combat)). A wall that folds in is one or two `TopplingSection`s turning
  into the room about their foot, the roof it carried a piece that hangs a moment and slides after it; a roof that
  falls in comes down in chunks of three columns by three, in a wave from where it was most broken. A piece whose
  turn has not come hangs where it was (`FallingSection.Started`; `FallingRenderer` draws it still). A part that
  fire takes burns where it hangs: its blocks go one by one, flames standing on what is left of it (`PartFires` in
  `CombatRenderer.Collapse.cs`), cinders where each burns away, the charred ones dropping as charcoal; it is heard as
  a rush and a crackle (`Sfx.Whoosh`, `Sfx.PropsBurn`) where a part that breaks groans (`Sfx.Groan`). The
  building's panel says what has gone: "A wall is breached", "Its roof has fallen in" (`Hud.GaveWayText`).
- **What it costs to draw.** The models are dense (a town hall is some 36,000 triangles, a castle keep 77,000), and
  what a mesh costs to make goes by its triangles, so a building coming down makes each part of itself once. A box
  with nothing gone from it or round it is one mesh for every building of that model and owner (`WholeBox`), made a
  box a frame from when a building is first hurt (`WarmBoxes`) and let go a minute after the last use. A box at a
  break has a mesh of its own (`OwnBox`) holding everything the box can ever show in a fixed order
  (`BuildingModels.Parts.BoxLayout`, `AddBox`), what does not show now drawn as nothing; when a block comes or goes,
  only the corners of that block and of the blocks whose share meets its (`Parts.Meets`) are sent to the mesh again
  (`Send`, the engine's `mesh_surface_update_vertex_region`; `CanSend` checks once that the engine keeps corners
  where that needs them, and where it does not a box is made again instead). A box with most of it gone at a stroke
  is made light, as it is. A building drawn broken hands what it is drawn as to its wreck. Rubble pieces fill their
  boxes of blocks from the piece's own blocks and call only the meshers their blocks need (`LowPolyPieces.Build`),
  and a piece that is all model is one node (`FallingRenderer.Build`).
- **What it throws up** (`CombatRenderer.Collapse.cs`, nothing of it part of the state, its dice each event's own so
  a replay looks the same): dust of what a piece was made of rolling out low where it lands, a ring under a heavy one,
  and chips that tumble, hop once and lie (splinters and boards, straw, shards of tile, lumps of stone, clods); dust
  shaken off the eaves of a building that gives way, thrown the way of a blast, pressed out from under a great weight,
  poured down a slumping mound; the shadow of a tower lengthening over where it will lie and the dust bursting out
  along its whole length as it lands; and fire: a building burning down is alight from the top under a column of black
  smoke, with sparks where its timbers burn through (`PhysicsSystem.BurntOut`), and its heap smoulders after. A
  standing building that has been hit smokes from its breaches, more and blacker the worse off it is, and one of timber
  burns there once it has lost half of what it can take, or as soon as fire is what hit it (`Blazes`, the flames
  themselves `Ambience`'s). One that falls with that on it takes it into its wreck (`CarryFires`, from what its
  `Scar` showed last): each flame stays under the rubble it burned under and rides down on what its column still
  holds up (`FireLevel`), lower as the building lands on it, with a spit of sparks out of whatever lands on it
  (`Spit`); once the last of it is down it licks out of the top of the heap and gutters out within a few seconds,
  and the smoke thins away where it hangs over 8 seconds (a `Blaze`'s `Fade`). A tower going over whole takes its
  fire with it and leaves only its smoke to drift off.
- **The heap** is smoothed into a mound with the ground and strewn with what it was (`LowPolyFoliage.cs`): broken
  beams and boards lying down its sides and standing out of it, squared stones thrown about, straw.
- **The camera** is jolted by a heavy landing near where it looks, less the further off and the further out it is
  (`CameraRig.Jolt`; the Camera shake option, `GameSettings.CameraShake`, `options_shake`).
- **Sound** (`Sound/SoundBank.cs`, `Sounds.cs`): a building that gives way groans first (`Sfx.Groan`), fire takes one
  with a rush (`Sfx.Whoosh`), timber cracks and clatters down (`Sfx.TimberCrash`), stone booms and tumbles
  (`Sfx.MasonryCrash`), and a tower landing whole or a building flattened is a boom that rolls on (`Sfx.TowerFall`).

`print` gives the rules' side (`falling`, `going_over`, `wrecks`, `collapses` (the buildings that have fallen by how:
crumbled, caved in, blown apart, flattened, burnt, slumped, gone over), `toppled`, `tower_riders`, `tower_dodges`,
`debris_hits`; of buildings that stand, `bays_folded`, `roofs_fell_in` and `parts_burnt` so far, and `walls_breached`,
`roofs_down` and what the first such building's panel says, `panel_says`, now) and what was drawn (`broken_models`, `model_parts`, `skin_pieces`, `dust`, `thuds`, `crashes`, `falls`,
`tips`, `cinders`, `collapse_fx`, `building_fires`, `building_smokes`, `blazes`, `fires_carried` (buildings that
fell with fire or smoke on them, which went on in their wrecks), `gave_way` (parts seen to give way), `parts_alight`
(those of them that burn) and `part_flames` (the flames standing on such parts now), `jolt`), and what drawing it took:
`model_boxes` (box meshes made), `model_boxes_shared` (boxes drawn with a mesh made already) and `model_updates`
(blocks sent again to a mesh in place), and the milliseconds a frame spent since the last `print`, on average and
at worst, on falling pieces (`falling_ms`, `falling_worst_ms`), on buildings' dressing, cut models and wrecks
(`dressing_ms`, `dressing_worst_ms`) and on dust, chips and fire (`collapse_fx_ms`, `collapse_fx_worst_ms`;
`FrameCost.cs`).
`scripts/ui-collapse-screenshots.sh` brings a building down each way in test mode and checks them,
`scripts/ui-collapse-detail-screenshots.sh` follows one house close up as spearmen hack it down,
`scripts/ui-collapse-stages-screenshots.sh` batters a town hall until a wall folds in, then until its roof falls in,
then until the shell caves in, and burns a large house part by part, and
`scripts/ui-citadel-screenshots.sh` brings down the two buildings with towers of their own: a fortress blown apart,
a citadel with one tower's top shot off first and then its towers going over one after another, its great tower
last (`towers_fallen`, `tops_shot_off`, `tops_fallen`, `great_falls` and `fall_rumbles` in `print`). To film one, run
the game with Godot's `--fixed-fps 60` and take a `shot` every few `ticks`: the frames then come at even steps of the
match's clock however slowly they are drawn.

### Detail prototype

A prototype of finer buildings and units, to see how close the game can get to the moodboard's
diorama look on a full-size map (`game/scripts/Detail/`). Everything is drawn from voxels a sixteenth of
a block across (3.1 cm, half the size of today's unit voxels), greedy-meshed into rectangles of one
material; stones, planks, shingles and a shade per voxel are drawn by the shader
(`DetailShader`), so they cost no triangles.

- **Units** (`DetailedUnits`): the Settlers' worker, spearman and archer have detailed versions in six
  parts (legs, body, head, arms) that swing as they walk, and thrust in time with their attacks (from
  the attack cooldown). Each part is a MultiMesh, so any crowd is 18 draw calls; only units within
  `--detail-distance` (40 m) of the camera are drawn this way, the rest with their usual model. On by
  default; `--detail=off` or F7 turns them off.
- **Rigged units** (`Sculpted.Rigged`, `DetailedUnits.Skeleton`): a low-poly unit with a rig file beside its meshes
  (`game/models/lowpoly/NAME.rig.gz`) has bones: hips, chest and head, each arm as upper arm, forearm and hand
  (with what it holds), each leg as thigh and shin, and its skin bends at the joints rather than opening.
  `scripts/rig-lowpoly.py NAME` makes the file from the model's shape alone (needs numpy and scipy; `--all` for
  every model without one, `--map=OUT.png` to draw each part in its own colour, with Pillow); run it again whenever
  a model is made again, and list a model that does not stand like a person in `Unlimbed` (`Sculpted.Limbs.cs`)
  instead. A rigged unit is moved by where things go, not by joint angles: each motion says where the hands and
  the weapon's point are, where the feet stand and how the hips, chest and head are turned, the pose follows that
  on springs, and the elbows and knees are worked out from it. So feet stay planted through a lunge, a sword's
  point leads its cut, a shield comes up square, legs go round as fast as the ground goes by (a walk becoming a
  run with speed), and nothing snaps from one pose to the next. A swung blade or staff leaves a streak in the air
  (`--streaks=off`). What a strike looks like as it flies and lands is `CombatRenderer.Effects.cs` (what effects are made of) and
  `CombatRenderer.Looks.cs` (each effect): every hit
  the rules report (`CombatSystem.Shots`) is taken up once as an effect of its own, given a look by its unit's
  type (`LookOf`) and drawn from its age alone as light (glows, rings, streaks and flares, added to what is
  behind them, with the colour laid under first so it does not wash out to white by day), dust and smoke
  (soft puffs) and small solid bits (shafts, chips, blood), with its own dice from its tick and who struck,
  so a replay looks the same; the brightest flashes are given one of 4 lights for a moment. Casters drawn
  close up gather light at the head of the staff before a spell and the orb leaves from there
  (`UnitRenderer.Gathering`, `DetailedUnits.WeaponTip`), a bombard ship's ball leaves the mouth of its gun over
  the bow in a tongue of fire and powder smoke (`UnitModels.BombardMouth`, `UnitRenderer.Facing`), and the struck
  flinch, block and fall as the thing arrives (`CombatRenderer.Flight`). Blows in close meet weapons and
  shields (`UnitRenderer.Meetings.cs`; look only, the rules deal every blow as they always did, so a blow drawn
  stopped still wounds): a blow between two fighters on their feet is drawn getting through, as before, or warded
  off with the weapon, caught on the shield, or met in the air by the other's own blow. Which is settled a
  quarter of a second before it lands, from what the rules already say (who strikes whom and when, who faces
  whom, who is about to die: a killing blow always gets through, a blow the rules' shield stopped is always
  stopped, one from behind is never met), by dice of the blow's own, so a replay looks the same. Then the point
  where the two weapons meet is worked out from where the two stand, how tall they are, how far they reach and
  which stroke it is (`Place`), both weapon hands are put where their blades cross at it and the blades turned
  through it (`PlaceSkel`, `Motion.HandAt`/`MeetAt`), and the blow is thrown back off it (`DetailedUnits.Parry.cs`).
  Two cuts cross between their bearers, two thrusts are beaten up into a cross, a thrust stops point first on a
  shield where the shield arm really holds it, and a thrust warded with a sword is swept out past the flank; a
  blow may be drawn up to 6 ticks early to meet one coming the other way. Where steel meets steel sparks fly
  and it rings; where either is wood (a spear's shaft, a staff, a hide shield) it knocks and throws splinters
  (`CombatRenderer.Clashes.cs`; which is which is a table by unit in `WeaponOf` and `SteelShield`). Riders'
  blows are stopped and ward off others' the same way, from the saddle (see *Riders' arms* below). A combo move's blow (a finisher, a
  pincer's, a charge checked on a spear) always gets through here and is drawn by the combo's own effects
  (`ComboBlow`; `CombatRenderer.Teamwork.cs`). `--parries=off` draws every blow getting
  through; `blows_through`, `blows_parried`, `blows_shielded`, `blows_clashed`, `clash_sparks`, `clash_knocks`
  and `warding` in `print` count them. Work throws things up the same way
  (`CombatRenderer.Work.cs`): a worker's strokes come on a steady beat of the match's own clock
  (`UnitRenderer.StrokeAt`; the sound of each is played in the tick it lands, `Sounds.Work`), and each stroke of
  one drawn close up is noted a moment after it lands with where the head of its tool is (`UnitRenderer.Strokes`),
  taken up as an effect (`TakeWork`, `MakeStroke`) on the side of the block it works at, in that block's own
  colours (`ChunkMesher.ColorOf`): splinters, bark and leaves out of the crown for a trunk, chips, dust and a spark
  for stone and ore, clods for earth, a knock of dust at a building site (carpentry or stonework by what the
  building costs most of); its bits are drawn larger from further off so work reads from a town's usual distance.
  A building finished (`GameEventKind.BuildingFinished`) gets the dust of the last of the work round its foot
  (`DrawRaised`). An axe also leaves its cut in the tree (`TreeCuts.cs`): the rules say how far through a tree each
  worker is (`EconomySystem.Felling`: ticks of work done of those needed, for gathering and for aimed felling), and
  each stroke (`UnitRenderer.CutTree`; for a worker too far off to be drawn moving, a fifth of the way at a time)
  drives the cut on that worker's side of the trunk that deep: a notch of two flat faces of pale wood meeting at
  the height the axe lands, kept by the trunk's place in the world and sliced out of the trunk's posts where they
  are drawn (`LowPolyFoliage.Notched`, `Slice`; the chunk is drawn again by `ChunkRenderer.Redraw`). A cut never
  closes; cuts from two sides stop short of meeting; a tree that is gone has its cuts forgotten (`Sweep`). A tree
  that comes down (`TreeCuts.Felled`, from `FallingRenderer.UpdateTrees`) breaks at its cut: it is drawn from
  there up (`LowPolyFoliage.CutPart.Fallen`), going over on the last of the wood across from the cut until that
  tears (a burst of pale chips) and its butt drops off the stump, and the stump (`CutPart.Stump`,
  `FallingRenderer.LeaveStump`, with `LowPolyFoliage.Splinters` where it tore) is left standing until the logs
  land where it stood, or else 8 seconds and then sinks into the ground (`UpdateStumps`). The stump is drawing
  only: the rules take the whole tree. What a shooter holds is drawn the same way as
  the shafts in flight: `DetailedUnits.Nock` works out, from where the posed hands and the bow or stock are, the
  arrow an archer takes from the quiver, lays on the bow and draws (and the bowstring, between the tips of the
  bow found in the model by `FindBow`, bent back to the drawing hand and humming after the shot; within 16 m
  only), the bolt a crossbowman takes from the quiver and lays on the stock, and a blowpiper's dart, as
  `DetailedUnits.Shafts`, which `CombatRenderer.DrawLoaded` draws. The quiver is on the back, so the hand goes up
  and back over its own shoulder for an arrow or a bolt (an arm pitched past straight up) and comes back by the
  ear in one movement (`BowTimes`, `BowOver`; `BoltPlace`, `BoltOver`, `QuiverTaken` for a crossbow), and the
  shaft turns the long way round with it: lying as the quiver does, trailing behind the hand over the shoulder,
  swung upright outside the head and down onto the bow or the stock (`ArrowTrails`, `ArrowUpright`,
  `BoltTrails`, `BoltUpright`, `BoltLaid`), never the short way through the body. A blowpiper (`Rig.Pipe`)
  takes her dart from the belt. `print` gives `effects`, `effects_alive`, `effect_pieces`,
  `effect_lights` and `effects_ms` (the time a frame's effects take to work out), `work_strokes`, `work_kinds`
  (as `Wood:3,Stone:2`) and `raised`, `held_arrows`, `held_bolts`, `held_darts` and `bowstrings` (each drawn, a
  frame at a time), and `tree_cuts` (trees with a cut in them now), `cuts_begun` and `cuts_deepened`, `stumps` (left so far) and
  `stumps_standing`. A heal is drawn from a note the rules keep of it for a few ticks (`CombatSystem.Heals`, a
  `Healing` each: who healed whom, where, how much and whether it left them whole; not part of the game state):
  `CombatRenderer.Heals.cs` takes them up (`TakeHeals`) and draws the light crossing from the head of the healer's
  staff, the ring, the glow and the motes where it lands, following the healed as they walk (`DrawHeal`,
  `HealedAt`), and `Sounds` plays a chime. The healer's staff is up before the heal, not after it: `UnitRenderer.Tends`
  knows the tick the rules give the healer its next heal and looks for whom it would be for as the rules would
  (`WouldHeal`), the healer turns to them and is posed by `Strike.Tend` (`DetailedUnits.Skeleton.cs`: lifted, given,
  held out, back to rest) while the light gathers at the staff (`CombatRenderer.DrawCharges`); one trading blows
  itself fights instead, and its heals still cross. `print` gives `heals` (drawn so far) and `heal_gathered`
  (frames a healer was drawn with the light gathering). Ground that a spell moves is drawn moving by
  `SpellRenderer.cs`: after each tick it finds the earth walls and chasms that came and went in it from the spell
  system's lists (a `Shift` each: `WallRise`, `WallFall`, `ChasmOpen`, `ChasmClose`), meshes that ground once as
  the land's own smoothed surface (`LowPolyMesher.BuildGround`, over the world with the blocks that are gone laid
  back in) and moves it a vertex at a time (`Move`: a wall stretched up out of its foot behind a wave from the
  casters' end, a chasm's lid dropped along the crack), tucked under the land round it so nothing lies doubled.
  A shift's line is worked out from how its columns lie (`Begin`), so one drawn at an angle runs the right way, and
  with fog of war only the columns you see are made to move (`Build`): the rest stay as you last saw them.
  While new ground is on its way the chunks go on drawing the land as it was (`ChunkRenderer.SetVeil`), and the
  piece goes once they draw it as it is (`ChunkRenderer.Fresh`). Units over a chasm ride its lid down and up
  (`SpellRenderer.Carried`, used wherever a unit's height is drawn). Who cast is worked out from whose wait began in
  that tick (`FindCasters`), and they are posed by `Strike.Conjure` (`DetailedUnits.Skeleton.cs`). The light, dust,
  clods and stones are effects like any other (`CombatRenderer.Spells.cs`), the crumble and the closing have
  sounds of their own (`Sfx.EarthCrumble`, `Sfx.EarthHeave`). Ice bridges, floods and trees are shifts of the same
  kind (`IceForm`, `IceThaw`, `FloodSink`, `FloodDrain`, `TreeGrow`). An ice bridge's blocks are meshed as the
  chunks draw them and pop up out of the water behind a ragged front that races across from the casters' bank
  (`Since`: when each spot's turn comes); thawed, the same blocks are cut into floes that tip, shrink and go
  under. Flooded ground sinks along the line while the chunks draw its bed dry, and the pool has a water sheet of
  its own for the moment (`SpellRenderer.Water.cs`: `BuildSheet` as `LowPolyMesher.BuildWater` makes water, its
  shore carried a block out under the land the same way so it meets its banks in a line of foam; `MoveSheet`,
  `WaterDown`, `Draining`) that wells up behind the sinking ground and, when the flood's time is up, goes down
  nearly level from the first moment, ahead of the ground that comes back. Water a finger deep is all foam to the
  water shader, so a draining sheet says how much of its foam to leave out in `UV2.x` (`v_calm` in
  `TerrainMaterials.cs`; no other water has a second UV, and froths as before). Trees that spring up are noted by the rules for a few ticks
  (`SpellSystem.Sprung` in `src/Sim/Units/SpellSystem.Sprouts.cs`: a mage's grove, a tree out of the ground at a
  spot, a forester's sapling grown; a note for the drawing, not part of the state) and drawn growing by
  `SpellRenderer.Trees.cs`: each tree is meshed alone as `LowPolyFoliage` makes it (`BuildTrees`), its trunk pushed
  up out of the ground and its crown opened from a bud on its tip (`MoveTrees`, `Risen`, `Opened`), a grove's trees
  one after another away from the casters (`StaggerTrees`). The ripples, rime, spray, foam and leaves are in
  `CombatRenderer.Spells.cs` (`IceForming`, `IceThawing`, `FloodSinking`, `FloodDraining`, `TreesGrowing`), the
  sounds `Sfx.IceBreak`, `Sfx.Drain` and `Sfx.Grow`. Ground changed beside a chunk's edge has every chunk within
  the smoothing's reach drawn again (`ChunkRenderer.RedrawRound`), or the smoothed land would keep a dark seam
  there. Low-poly ground only: `--terrain=voxel` and
  `--terrain=blocks` keep the change at a stroke, with the effects (and `--plants=off` the trees). `print` gives
  `wall_rises`, `wall_falls`, `chasm_opens`, `chasm_closes`, `ice_forms`, `ice_thaws`, `flood_sinks`,
  `flood_drains`, `tree_grows` (shifts begun so far), `trees_sprung` (trees noted), `spell_pieces` and `spell_tris`
  (pieces made for them, and their triangles), `spell_moving` (pieces there now), `spell_veiled` (blocks the chunks
  draw as they were), `spell_casts` (casters found), `spell_build_ms`, `spell_effects` and `conjured` (frames a
  caster was drawn casting); the scripted input's
  `untilspell rise|fall|open|close|freeze|thaw|flood|drain|grow [N [FRAMES]]` waits for the Nth such move to
  start (for FRAMES frames at most, 1800 unless given), for a picture of it on its way (`scripts/ui-spell-screenshots.sh`,
  `scripts/ui-chasm-screenshots.sh`, `scripts/ui-ice-screenshots.sh`, `scripts/ui-grove-screenshots.sh`,
  `scripts/ui-reptilians-screenshots.sh`);
  the mana spells cast at a stroke (enchanted sleep, glamour, blinding dark, curse of ruin, shadow step, runes of
  warding) are drawn from the first gesture to the last spark: `CastWatch.cs` finds each caster after the tick by
  its wait going up (the rules keep none), the caster throws the spell (`DetailedUnits.ConjureHurl`), drives its staff
  down or lifts it (`Strike.Conjure`), and `CombatRenderer.Casts.cs` draws the gathering light, the bolt, the flash
  and shock ring where it lands and each spell's own aftermath, `SmokeRenderer.cs` swelling what lies on the ground
  as it lands (`CastWatch.LandsAfter`); `print` gives `mana_casts` (casts found) and `casts_drawn` (frames with one
  in view), and `scripts/ui-casting-screenshots.sh` casts each and checks them;
  `scripts/ui-work-screenshots.sh` puts workers to felling, quarrying,
  digging and building close up and checks those counts, `scripts/ui-archery-screenshots.sh` has an archer
  and a crossbowman shoot at a knight each and checks that they held arrows and bolts,
  `scripts/ui-melee-screenshots.sh` has four pairs of foot soldiers fight and checks that blows were warded
  off, caught on shields and met each other, with sparks for steel and knocks for wood, and that none are with
  `--parries=off`, and
  `scripts/ui-heal-screenshots.sh` has a healer tend a knight under an archer's arrows and checks the heals drawn. To look at it: `--lab=MODE[:MODEL,MODEL...]` stands models in a row doing `idle`, `walk`
  (`--lab-speed=N` blocks a second), `strike`, `work`, `tend` (a healer's heal every two seconds), `moves` (a boss's three kinds of telegraphed move, each wound up and landed), `die` or `reel` (all of it in turn); `--lab=bend:NAME` puts
  a rig through its joints with each part tinted, to see what goes with which bone; the scripted input's
  `lab YAW PITCH DISTANCE [SLOT [HEIGHT]]` aims the camera at the row.
- **Wings on the back** (`DetailedUnits.Wings`): the Fey's sprite, wisp, thorn knight, enchanter, worker, healer and
  sapper wear fairy wings, and a rig can carry them as two bones more, one for each side's, hinged where they join the
  back (`RigBone.WingL`/`WingR`; a rig file of version 2). `scripts/rig-lowpoly.py` finds them for a model with the
  `backwings` hint in its `HINTS`: thin sheets standing out behind the back and wide of the body, on the left and
  the right. A cloak is a thin sheet behind the back too, and spreads as wide, but it hangs down to the knees or
  the ground, where no wing goes, so a sheet that comes down past the thighs stays the back's (the enchanter's
  cloak of leaves). In the game the wings turn on their hinges (`AimWings`): fanned slowly shut and open as
  the unit stands, with a shiver now and then; beating fast on the move (`WingBeats`, 7.5 a second), wider the
  faster it goes; drawn back as a blow is wound up and thrown open as it lands; tucked behind a raised shield,
  thrown back by a blow that gets through, spread wide over a foe cut down; a last flutter as it dies, then still.
  The wisp has no legs and is held up by its wings: a slow wide beat all the time (`HoverBeats`, 2.6 a second).
  Each unit beats in its own time, so a crowd of sprites shimmers and does not flap as one. `--wings=off` holds them still as they were; `print` gives
  `winged` (the most winged models drawn in a frame) and `wing_beats` (beats begun). The treant, the stone giant,
  the dusk warden and the bog horror stand like people too, tall and long-armed, and have a rig file each now, so
  they walk, strike and fall on bones as soldiers do. `scripts/ui-wings-screenshots.sh` puts the seven winged Fey
  and then the big monsters through everything in turn and checks those counts, that the wings are still with
  `--wings=off`, and which models stand on which bones.
- **Tails** (`DetailedUnits.Tails`): the lizardfolk, the ratfolk, the kobolds, the gargoyles and the dragon have a
  tail, and a rig can carry it as five bones more in a chain on the hips (`RigBone.Tail1` to `Tail5`; a rig file of
  version 4). `scripts/rig-lowpoly.py` finds it for a model with the `tail` hint in its `HINTS`: from its end, what is
  furthest out behind below the waist, it follows the solid home until that swells into the body, and cuts it in five
  by length. In the game what a tail aims for follows what its owner is at (`AimTail`): it sways as the owner stands,
  with a flick of the tip now and then; swings against the stride and streams out behind a run; is up and restless in
  a fight, thrown out to the other side from a blow as it is wound up and flung round with it as it lands; goes down
  as a third leg behind a raised shield, up over a foe cut down, round the knees of a prisoner; sculls from side to
  side behind a swimmer, steers a flyer, hangs from a climber and is stone while a gargoyle is. How it gets there is
  its own weight (`Swing`): each piece is a point on a spring pulled to where it aims to be from the piece before it,
  slacker towards the tip and carried along only in part by its owner, so it lags in a turn, whips on when its owner
  stops short, lies on the ground rather than going into it, and falls limp with the dead. A lizard's thick tail is
  slow and wide, a rat's thin one quick and curling (`Skel.TailHeavy`). A tail that is shed (the Reptilians' Shed
  tail) comes off (`DropTail`, from `UnitRenderer.Tails.cs`): what was the tail falls where it was, thrashes from side
  to side and leaps off the ground for seven seconds, twitches, lies still and sinks away (`DrawLooseTails`), in a
  spurt of blood (`CombatRenderer.Tails.cs`) and with a sound of its own (`Sfx.TailTear`), and its owner goes on with a
  raw stump that grows back as the rules' wait runs out; the raptor under its rider drops its tail in one piece.
  `--tails=off` holds tails as the models have them; `print` gives `tailed` (the most units drawn in a frame with
  their tails on bones), `tail_lashes` (tails thrown round with a blow), `tails_dropped` (tails seen torn off),
  `tail_stumps` (the most stumps drawn in a frame) and `loose_tails` (those on the ground now). The scripted input's
  `untiltail [N [FRAMES]]` waits for N tails to be shed and `looktail [YAW PITCH DISTANCE]` looks at whoever shed
  the last. `scripts/ui-tails-screenshots.sh` sets the brood on Clan Kage and checks those counts, and that nothing
  moves with `--tails=off`.
- **Wounds** (`UnitRenderer.Gore.cs`, `Detail/DetailedUnits.Gore.cs`, `BloodRenderer.Drops.cs`): the rules keep how badly
  each unit is hurt in the head, the body, the arms and the legs (`UnitStore.Wound`) and which of those bleed, and all of
  it shows. Blood soaks through where the wound is and runs down from it, spreading as it bleeds and drying away in about
  half a minute (`GoreMotion`; six times as fast in water); whoever dealt the blow has blood on the blade, more of it from
  a kill, and flecks on themselves (`Redden`); a corpse goes on bleeding from the blow that felled it (`GoreOfDead`). It
  costs no more to draw: how much, in which of eight patterns and how it lies (soaked, on a blade, spattered, running)
  goes on top of the owner's colour in each part's data (`StainOf`), and `DetailShader` works out the blots in the model's
  own space, so they stay where they are as it moves. People carry their wounds too (`Hurting`): one hurt in the leg limps,
  dropping onto the bad leg and hurrying off it with the feet still planted on the ground, one hurt in the body is
  doubled over with a free hand to the belly, one hurt in an arm lets it hang and holds it with the other if that is
  empty (`Clutch`, `HoldWound`), and one near its end is bowed and gasps. Drops fall from the wound itself, wherever it is
  on the body that moment (`TryWound`), and leave spots on the ground for nine seconds; a wound of more than a fifth of
  its owner's hit points spurts now and then; and a neck whose head was struck off (`Stumps`) spurts with its last
  heartbeats. `--gore=off` leaves the blood on bodies and blades, the limping and the necks out (drops still fall).
  `--lab=hurt:MODELS` shows a row of the wounded (the leg, the body, an arm, the head, all over) standing, walking and
  fighting, the last then losing its head. The scripted input's `untilwound
  bloodied|red|limping|clutching|spurts|necks [N [FRAMES]]` waits for N of them, and `lookwounded [YAW PITCH DISTANCE
  [OWNER|neck]]` looks at whoever is hurt the worst or the last neck. `print` gives `bloodied`, `red_blades`, `limping`
  and `clutching` (the most drawn in a frame), `blood_drops`, `most_blood_drops`, `blood_fallen`, `blood_spurts`,
  `necks_spurting` and `blood_spots`; `scripts/ui-wounds-screenshots.sh` checks them.
- **Knocked flat** (`UnitRenderer.Downs.cs`, `Detail/DetailedUnits.Downs.cs`): the core notes every unit a blow puts
  on the ground (`CombatSystem.Knockdowns`: who, for how long, where the blow came from and which boss's move it was,
  kept 10 ticks and no part of the state; whatever knocks units down calls `CombatSystem.KnockDown`). A unit so struck
  is thrown the way the blow went, onto its back or its face by which way it was facing, using the pose of the dead
  (`Motion.Death`) with `Motion.Down` saying that it is alive. It lies there dazed, a hand to its head, and gets up by the
  time the rules let it act: from its back it sits up on a hand planted behind it, crouches and stands, from its face it
  pushes itself up on both hands, gets a foot under it and stands (`Stages`, `GetUp`: where its hips go; `DownSkel`: the
  pose; `PlantHands`). Beasts and those riding them go over on their side, legs running and head thrown up
  (`DownBeast`), those on many legs on their back, clawing at the air (`DownCrawler`), and come up the way they went
  down. One killed as it lies stays down (`DieLying`), a tail or roots that hold a unit where it stands do not lay it
  flat, and models far off tip over as well. A body lying down, dead or not, rests on the ground by its own model's
  front or back (`RestsAt`, from `Skeleton.FrontZ`/`RearZ`: row by row, most of its height no further out). Dust goes up where each lands (`CombatRenderer.Downs.cs`) with a thud, or a
  clatter for plate and mail (`Sfx.BodyFall`, `Sfx.ArmourFall`). `--downs=off` leaves them on their feet as they used to
  be; `--lab=down:MODELS` knocks a row down again and again, on their backs and their faces by turns, for `--lab-down`
  seconds (1.8). The scripted input's `untildown back|face|side|up|killed|now|any [N [FRAMES]]` waits for N of them and
  `lookdown YAW PITCH DISTANCE` looks at the last (`lookunit UNIT [YAW PITCH DISTANCE]` at the newest unit of a type). `print` gives `knocked_flat`, `flat_on_back`, `flat_on_face`,
  `flat_on_side`, `flat_now`, `got_up`, `killed_lying` and `down_dusts`; `scripts/ui-knockdown-screenshots.sh` checks them.
- **Running for their lives** (`UnitRenderer.Panic.cs`, `Detail/DetailedUnits.Panic.cs`): a unit whose morale runs out
  (`UnitStore.Rout`) used to turn and walk off. Now it is followed from its nerve going to its getting it back, on the
  match's clock (`StepPanic`, `Motion.Fright`). In a fight at under 55 morale it wavers: leaning away, its weapon
  unsteady. As it breaks it is thrown back on its heels with its hands up, held there a moment (up to 0.3 seconds
  longer for some, so a line does not break as one) while the rules already have it running, and makes that up in its
  first strides; what is drawn over it goes with it (`ShiftAt`). It runs in one of three ways (`FlightOf`): arms
  flailing over its head, head down and arms pumping, or bent double under an arm or its shield, looks back over a
  shoulder and stumbles now and then (`Running`), and with nowhere to run it cowers where it is (`PanicSkel`).
  Rallying, it gets its breath, straightens up and lifts its weapon. A horse rears and bolts with its neck stretched
  out and its rider flat along it (`PanicBeast`), those on many legs back off and scuttle (`PanicCrawler`), and models
  far off tip and rock (`PanicTip`). It cries out (`Sfx.PanicCry`) and its heels throw up dirt
  (`CombatRenderer.Panic.cs`). `--panic=off` has them walk off as they used to; `--lab=flee:MODELS` puts a row through
  the whole of it again and again. In test mode the scripted `frighten OWNER` breaks a side's nerve
  (`SandboxAction.Frighten`), `untilpanic broke|rallied|cowered|wavered|now [N [FRAMES]]` waits for N of them and
  `lookpanic YAW PITCH DISTANCE` looks at the last. `print` gives `nerves_broke`, `nerves_rallied`, `nerves_cowered`,
  `nerves_wavered`, `in_flight`, `shaking`, `looks_back`, `stumbles`, `rears` and `heels_kicked`;
  `scripts/ui-panic-screenshots.sh` checks them.
- **What ails them** (`UnitRenderer.Ails.cs`, `Detail/DetailedUnits.Ails.cs`, `CombatRenderer.Ails.cs`): a unit knocked
  off balance (a dwarf's hammer, a relic's quake, the blow that sets up a combo) used to turn from side to side like a
  door, and nothing showed on the winded, the sick, the cold and the blinded but a line in the unit panel. Now
  `AilMotion` asks the rules what ails each unit and `Motion.Ail` puts it in its body, over whatever it is doing. Off
  balance it is thrown back a step the way the blow went, sways round over feet that go out to catch it with its head
  rolling after it and its weapon trailing, half of them with a hand to their head, and shakes itself clear at the end.
  Winded after a forced march it stands bent over its knees, its back heaving, and drags its feet as it goes; its
  breath goes out in puffs. Poisoned or with the plague it stoops, and every few seconds a fit of coughing doubles it
  up. One with cold blood in the cold hugs itself and shivers in bouts. Blinded by a pall of darkness it gropes before
  it with its free hand, feels along the ground with what it holds and turns its face to every sound, in short careful
  steps. Beasts and their riders (`AilBeast`) and those on many legs (`AilCrawler`) do as much of it as they can. Heels
  throw up dust as they dig in, a knock brings a grunt and a fit a cough (`Sounds.Ailing`). `--ails=off` has them as
  they were; `--lab=ail:MODELS` puts a row through the five of them; `untilailing WHAT [N [FRAMES]]` waits for them.
  `print` gives `reeled`, `winded_breaths`, `coughs`, `reeling_now`, `winded_now`, `sick_now`, `shivering_now` and
  `groping_now`; `scripts/ui-stagger-screenshots.sh`, `ui-march`, `ui-darkness`,
  `ui-plague` and `ui-basking` check them.
- **At their trades** (`UnitRenderer.Trades.cs`, `Detail/DetailedUnits.Trades.cs`, `Detail/DetailedUnits.Labours.cs`):
  a worker used to do everything there is to do with three motions and whatever its model held: farmers, masons,
  gravediggers and fishers all swung the same tool. Now `TradeOf` reads its job and what it works at, and it takes the
  tool for it off its back (18 trades: axe, pick, spade, hoe, scythe, seed, crowbar, hammer, saw, mallet and chisel,
  trowel, rod, brush and bare hands; the tools' meshes are made by `scripts/restyle/machines.py tools`), works with
  the whole body in strokes of its own (`Labours`), and shoulders the tool on its way there and back. What a stroke
  does shows: clods fly off the spade, straw, sawdust, chips and dust off the rest (`CombatRenderer.Work.cs`), each
  with its sound. **Fields** (`FieldRenderer.cs`): farms have crops in rows, each sprouting, growing 90 seconds and
  ripening by itself, and the farmers are drawn out on them, mowing what is ripe, hoeing and sowing after it and
  weeding when there is nothing else, under a scarecrow in their colours. **Posts** (`FieldRenderer.Posts.cs`): fishers
  go down to the water's edge, foresters walk out to where the rules will plant their next sapling
  (`EconomySystem.NextPlanting`), dig the hole and set it there just as it is planted (`EconomySystem.Round`,
  `BeatOf`), quarrymen and miners stand at the stone and the mine's mouth; by the rules they all stand at the
  building's wall, and they walk back to it (round what is in the way) when their load is full, and run when they are
  struck. **Benches** (`TownLife.Crafts.cs`): while a sawmill, mason's yard, smelter, shrine or siege workshop has work
  on, a craftsman of the town comes out to the bench before it and saws, chisels, stokes, prays or hammers there. All
  of it is a look: the rules know nothing of it. `--trades=off`, `--fields=off` and `--posts=off` have things as they
  were; `--lab=trades:MODELS` puts a row through every trade (`--lab-trade=SECONDS` each, from the
  `--lab-first-trade=N`th). Scripted: `untilwork WHAT [N [FRAMES]]` and `lookwork WHAT YAW PITCH DISTANCE` (a job or a
  trade by name), `work BUILDING [N]`, `work gather|clean|prospect|salvage|repair N X,Z`, `work ramp N X,Z TOX,TOZ`,
  `trainat BUILDING UNIT [N]` and `ripen`. `print` gives `tools_out`, `tools_taken`, `labours`, `clods_thrown`,
  `saplings_set`, `fish_landed`, `fields`, `field_hands`, `rows_mown`, `rows_hoed`, `rows_sown`, `wheat_cut`,
  `at_posts`, `posts_taken`, `holes_dug`, `craftsmen`, `at_bench` and `came_to_work`;
  `scripts/ui-trades-screenshots.sh` checks them.
- **Hunters** (`UnitRenderer.Hunters.cs`, `Detail/DetailedUnits.Hunting.cs`): the rules have a hunter walk to within 6
  blocks of a deer, stand there for a round of work, kill it and carry 25 food home. It looked like a worker swinging a
  hoe at a deer that fell over, with the meat in a sack. Now whoever works a hunter's lodge has a bow and a quiver, the
  bow level in its hand on the way there, slung on its back on the way home. It goes low as it nears the deer
  (`Hunt.Creep`), takes an arrow from the quiver as it starts to take aim, draws in the last seconds and lets go just as
  the rules kill the deer (`EconomySystem.Stalks` says how long there is left), every other one from the knee. Then it
  walks to where the deer lies, kneels, heaves it up and over its shoulders (`Burden.Game`: a stag, its head hanging at one
  side) and bears it home, and throws it down at the store; the body on the ground is gone from the moment it is up. The
  rules send it on the tick its arrow goes and the tick it gets to its kill, so it is drawn a second or so behind them for
  that while and makes it up on the way (`Linger`). All of it is a look. `--hunters=off` has them as they were;
  `--lab=hunt:MODELS` puts a row through a hunt of 16 seconds. Scripted: `untilhunt WHAT [N [FRAMES]]` and `lookhunt WHAT
  YAW PITCH DISTANCE`. `print` gives `stalks`, `stalkers_crept`, `hunters_knelt`, `hunters_shot`, `kills_lifted`,
  `hunters_behind` (seconds, the most one was behind) and `deer_borne`; `scripts/ui-hunting-screenshots.sh` checks them.
  Arrows, bolts and darts are also drawn thinner and shorter close to the camera, where they looked like planks.
- **Between fights** (`UnitRenderer.Chores.cs`, `Detail/DetailedUnits.Chores.cs`, `CombatRenderer.Chores.cs`): what
  soldiers do with their hands when they are not striking. The rules had a good deal of it already, with nothing to
  see; the rest is made of what the rules know of a unit. Sent at a building that can be torched (`Torchable`, not
  `Defended`), or to burn a storehouse, they light torches 20 columns off and carry them, and throw them as the
  building catches: the first comes down at the corner its fire starts from, and the fire waits for it
  (`TorchInAir`, `Ambience`). Those who come to take a storehouse kick its door in. Whoever searches an old ruin goes
  over it on a knee, heaves stones aside and brushes the dirt away, and the one who finds what was in it holds it up
  (`AncientRuin.Finder`). A treasure chest's lid is heaved at by one of those sent to open it, and its goods held up
  the same way (`Pries`). Once a fight has been over for 3 seconds the hurt go down on a knee and bind their wounds,
  the worst first and not while it still bleeds (or as soon as their side knows Field dressings); the linen stays on,
  a band round the head, the chest, an arm or a leg (`Gore.Band`, in the unit's own shader), until the wound has
  healed or is cut open again. One whose hands are both needed sticks its weapon in the ground beside it (`AddLaid`:
  the model's weapon alone, `MODEL+held`, and its body with empty hands, `MODEL+bare`). Archers on a wall duck behind
  its stones to load. Left alone for 7 seconds soldiers stand easy: two talk, one whets its blade, drinks, stretches,
  shades its eyes and looks out, or waves (`Ease`, `Pastime`), and select them and they stand to attention. Not the
  wild, the machines or those on more than two legs. All of it is a look. `--chores=off` has them as they were;
  `--lab=chores:MODELS` puts a row through twelve of these, 5.6 seconds each. Scripted: `untilchore WHAT [N [FRAMES]]`
  and `lookchore WHAT YAW PITCH DISTANCE`. `print` gives `wounds_bound`, `bandaged`, `bandaged_now`, `torches_in_hand`,
  `torches_thrown`, `torches_drawn`, `torches_landed`, `doors_kicked`, `ruins_searched_by`, `stones_turned`,
  `finds_held_up`, `chest_heaves`, `ducked`, `at_ease`, `at_ease_now`, `pastimes` and `to_attention`;
  `scripts/ui-chores-screenshots.sh` checks them.
- **Caught fast** (`UnitRenderer.Snares.cs`, `Detail/DetailedUnits.Snares.cs`, `CombatRenderer.Snares.cs`): a unit in a
  web, held by roots, sinking in quicksand or frozen in the ice used to walk slowly or stand there with a wobble. Now
  what holds it is there and it fights it (`FindSnares`, `HeldBy`, `StepSnare`, `Motion.Snare`). A web is strands from
  its body and legs out to the ground with rings between them (`DrawSilk`); it wades against them, dragging each foot
  (`Dragging`), and wrenches at them. Roots come up round it, arch over and wind up its legs (`DrawGrip`); it hauls on
  one leg, then the other, and hacks down at them. In quicksand it goes in to the knees and on to the waist, its arms
  held clear, with rings going out round it (`DrawSand`). In the ice it stands as the ice took it (`Stiffen`) and
  shivers once out. Each heave jolts what holds it (`Heaving`), and as it comes loose it throws itself clear and the
  strands part, or the roots break, and fly (`Burst`). Four-legged beasts and those they carry plunge and throw their
  heads (`SnareBeast`), with silk round the barrel and roots at all four legs; those on many legs strain low
  (`SnareCrawler`). Where the strands and roots go to is worked out from the joints as each unit is posed (`Tie`,
  `AddTie`, `Tied`). It is heard (`Sfx.WebCatch`, `Sfx.RootGrip`, `Sfx.TearFree`). `--snares=off` has them as they used
  to be; `--lab=snare:MODELS` puts a row through it, by turns a web, roots, quicksand and ice. The scripted
  `untilsnared web|roots|ice|sand|free|now [N [FRAMES]]` waits for N of them and `looksnared YAW PITCH DISTANCE` looks at
  the last. `print` gives `caught_web`, `caught_roots`, `caught_ice`, `caught_sand`, `torn_free`, `held_now`, `heaves`,
  `held_stiff`, `in_silk`, `in_roots`, `in_sand` and `strands_parted`; `scripts/ui-snare-screenshots.sh` checks them.
- **On fire** (`UnitRenderer.Burns.cs`, `Detail/DetailedUnits.Burns.cs`, `CombatRenderer.Burns.cs`): a unit that stood
  in burning oil or a burning wood, by lava, or was hit by a fire pot or the dragon's breath used to lose hit points and
  look as it did before. Now it is on fire (`FindBurns`, `InFire`, `StepBurn`, `Motion.Burn`), and it still is for a
  second or two after it is out of what lit it, for less in the rain. The rules are as they were: this is only how it
  looks. The flames climb it from where they caught and stand all over its body, leaning with the wind and left behind as
  it runs (`DrawFlames`, `OnBody`), with sparks, smoke, burning drops and the light of it on the ground. What it does
  about it is up to what it is at (`BurnSkel`): standing, it beats at them with a bare hand, on its chest, shoulder, side,
  thigh or the back of its head, stamping (`Pat`, `PatFlames`); running, it flails; in a fight it fights on, wincing;
  after, it coughs. A beast bucks and its rider burns with it (`BurnBeast`), one on many legs jerks round on the spot
  (`BurnCrawler`), and a machine burns along its frame (`Hull`). Water puts it out at once in a cloud of steam
  (`DrawSteam`). It is scorched patch by patch for a while after (`v_char` in `DetailShader`, washes `Charred` and
  `Burning`). One that the fire kills stumbles on blind for a few steps, falls, kicks and burns down to a black shape with
  its limbs drawn up (`DieBurning`, `Pyre`, `PyreSkel`); one struck down alight burns where it lies. The dragon, shades,
  oozes, boats and what is made of stone do not catch. It is heard (`Sfx.CatchFire`, the cries, a hiss in the water).
  `--burns=off` has them as they used to be; `--lab=burn:MODELS` puts a row through it, by turns beating at it, running,
  fighting on and burning to death. The scripted `untilburning caught|out|doused|dead|now [N [FRAMES]]` waits for N of
  them and `lookburning YAW PITCH DISTANCE [dead]` looks at the last. `print` gives `caught_fire`, `burnt_out`, `doused`,
  `burnt_dead`, `alight`, `most_alight`, `flames_beaten`, `on_fire`, `body_flames`, `burn_lights` and `steamed`;
  `scripts/ui-burn-screenshots.sh` checks them.
- **The folk at the camps** (`ItemRenderer.Folk.cs`, `Detail/DetailedUnits.Leisure.cs`): the people of the camps out in
  the wild were statues, a stiff figure each, or a cone in a cloak. They are now drawn as units are, on their own bones,
  and pass the time. A mercenary company sits on logs round its fire: they warm their hands, drink, talk to whoever sits
  beside them and put an edge on their blades, while the captain walks up and down and a sentry goes round the tents; by
  night most of them lie down on their bedrolls. A lost band is there in as many people as it has. Whoever comes near is
  looked at, waved over and talked to; a giver whose quest you take shows you the way with an arm, and a company in
  mourning bows its heads. The merchants of a stranded wagon sit by it. A travelling fair (`ItemRenderer.Fair.cs`:
  striped pavilions with their doors drawn open, ropes, pennants and strings of flags) has a keeper at each pavilion,
  visitors going from one to the next and a juggler in a ring of onlookers. All of it is the look only: the rules know
  the camps, not who sits at them. What somebody at ease does is a `Leisure` in their `Motion`, each part of it from 0
  to 1, so that one thing goes over into the next. `--camp-folk=off` leaves the camps empty; `--lab=rest:MODELS` puts a
  model through all of it (`camp_folk`, `folk_sat`, `folk_talking`, `folk_asleep`, `folk_walking`, `folk_waving`,
  `folk_bowed`, `folk_pointed`, `folk_cups`, `folk_juggled`, `wagons_at` in `print`).
- **The hive's own ways** (`UnitRenderer.Hive.cs`, `Detail/DetailedUnits.Hive.cs`, `CombatRenderer.Hive.cs`): one of the
  Deepfolk that came up out of the ground used to stand there already, and one that molted shivered and went pale. Now the
  swarm bursts out: the ground breaks, clods, turf and dust fly, and each is flung up out of the hole with its legs
  tucked, comes down with them spread, and is off, one just after the other (`HiveMotion`, `Motion.Sprung`,
  `DrawHive`). A molt is a molt (`Motion.Molt`): it plants its feet and hunches, its shell splits down the back
  (`Husk` in `DetailShader`), and it heaves itself up out of it a bit at a time, milky and wet (`Fresh`), draws its legs
  out and steps down in front. The empty shell stays where it was for 24 seconds and then crumbles (`DrawHusks`, at
  most 64). It hardens and gets its colours back as the rules' soft time runs out. The rules are as they were, and go by
  the same clock. It is heard (`Sfx.HiveBurst`, `Sfx.ShellSplit`). `--hive=off` has them as they used to be;
  `--lab=hive:MODELS` puts a row through both. `print` gives `hive_sprang`, `hive_leaps`, `hive_bursts`, `shells_shed`,
  `shells_now`, `shells_most`, `molt_heaves` and `shell_scraps`; `scripts/ui-deepfolk-screenshots.sh` and
  `scripts/ui-molt-screenshots.sh` check them.
- **Taking root** (`UnitRenderer.Rooting.cs`, `Detail/DetailedUnits.Rooting.cs`, `CombatRenderer.Rooting.cs`): a treant
  or an elder treant that stands its ground stamps one foot into the earth and then the other, and roots push out from
  both, snaking over the ground and down into it (`RootSkel`, `Motion.Rooted`, `DrawRooting`). While it is hurt, green
  light runs in along them and up its legs. With nobody to fight it settles: its arms go up into boughs, its head bows
  and it sways as a tree does (`Motion.Settled`). Sent on, it tears itself loose and the roots lash back in with the
  earth still on them. It is heard (`Sfx.RootGrip`, `Sfx.TearFree`). `--rooting=off` has them only stand there, as they
  used to; `--lab=root:MODELS` puts a row through it. `print` gives `took_root`, `roots_torn`, `rooted_now`,
  `like_trees`, `roots_out`, `roots_ripped` and `sap_runs`; `scripts/ui-elves-screenshots.sh` checks them.
- **Comings and goings** (`UnitRenderer.Arrivals.cs`, `Detail/DetailedUnits.Arrivals.cs`, `CombatRenderer.Arrivals.cs`,
  `DoorRenderer.cs`): in the rules a unit is there from one tick to the next; drawn, it comes from somewhere. One just
  trained walks out of its building's door, a batch one after the other; the door is found in the building's model
  (`BuildingModels.DoorOf`: in the middle of its front), and its two leaves swing open for them and fall shut behind the
  last. The dead (skeletons, the raised, all `Undead`) claw their way up out of the ground, a hand first, and treants
  pull themselves out of it (`UnearthSkel`), with the earth broken and heaped round them. One that evolves is changed
  from the feet up by a band of light: what it was is still seen over the light and what it is under it
  (`DetailShader.Over`, `Under`), then it lifts its new weapon. Those going aboard a ship jump from the bank to the deck
  one after the other, and off it again, onto the nearest dry ground clear of its hull as it is drawn (`ClearOf`). The
  brood a hive's power calls up leaps out of the ground, and as their time is up it and the dead that walk go back under
  it (`DrawGoers`). Each is one more stage of a climb (`ClimbStage.Door`, `Grave`, `Bound`, `Aside` in
  `UnitRenderer.Climbs.cs`), so what is drawn is a moment behind the rules and catches up at a run; a unit struck down
  on its way falls where it is seen. `--arrivals=off` has them there at once, as they used to be; `--lab=arrive:MODELS`
  puts a row through the grave and the change. `print` gives `walked_out`, `doors_opened`, `doors_shut`, `doors_open`,
  `out_of_graves`, `trees_woken`, `graves_drawn`, `evolved_drawn`, `evolve_lights`, `jumped_aboard`,
  `jumped_ashore` and `went_back`; scripted `untilcoming` waits for one; `scripts/ui-arrivals-screenshots.sh` checks them.
- **Fires and smoke** (`Ambience.Fire.cs`): every fire that stays where it is (torches, fire pits, camp fires, wardfires,
  burning woods and buildings, the breaches of buildings hit hard) and every column of smoke was a stepped pixel flame on
  a card and a string of grey cubes. Now a flame is made in the shader from soft noise climbing through it (`FireNoise`,
  one small picture made at start-up): slow noise bends it, quick noise parts it into tongues that lick up, tear off and
  close again, red at the edge, orange, yellow at the heart, leaning with the wind. Sparks climb out of it and by night a
  glow hangs round it; each is one more card of the same mesh (`FlameCard`, `SparkCard`, `GlowCard`), so all the fires
  there are cost one draw, laid out four times a second and moved by the graphics card (`PlaceFires`). The colour is laid
  on premultiplied: it covers a bright field and lights up a dark one. A flame that is one of many loses its foot in
  those below it, so a wood alight is one blaze: `AddForestFires` gathers what burns into a flame for every two blocks a
  side, bigger the more of them burn and highest over the top of the crown, growing as the fire takes hold and dying down
  after, and shows none on the last few leaves, which are not drawn either (they used to hang in the air). A building's
  flames stand on its own roof (`BuildingModels.RoofAt`: how high its model is there) or on what is left of it, and run
  over it from one corner. Smoke is soft lumpy puffs cut out of the same noise, lit from above, that swell, turn and drift:
  thin and grey over a hearth, dark, wide and high over a big fire, with the light of it on the first of them. Camp fires
  burn on logs (they were an orange box) and wardfires burn pale blue (they were a cone): `ItemRenderer.Fires`. `print`
  gives `fires`, `blaze_flames`, `camp_fires`, `fire_cards` and `smoke_puffs`; `ui-fire`, `ui-sack`, `ui-companies` and
  `ui-haunt` check them.
- **One astride a neck** (`DetailedUnits.Astride`): the giant rider is an orc sitting on a stone giant's shoulders,
  his legs hanging either side of its face, and a rig can carry such a rider as three bones more on the mount's
  chest: his body with his legs, turning about where he sits, his head on that, and his weapon arm with all it
  holds (`RigBone.Rider`/`RiderHead`/`RiderArm`; a rig file of version 3). `scripts/rig-lowpoly.py` takes him off
  first for a model with the `rider` hint (`astride`): his seat is where the mount's head comes up between his
  thighs, his legs are what stands out from the mount's bulk and joins them, his neck is where he narrows, his arm
  the one with something in it; then the mount alone is rigged as any person is. The giant's own head is its face,
  cut off on a slope before the hump the orc sits on (`neck`, `nod`, `headw`), and its fists hold nothing, big as
  they are (`nowrist`). In the game the giant walks, strikes and falls on a person's bones, punching with the fist
  away from the axe, and the orc rides it (`AimRider`): he keeps himself upright as the chest under him leans and
  rolls, shifts in his seat and looks about in his own time, rocks with every footfall, leans back with the axe
  raised as the giant winds up and brings it down as the fist lands, is whipped about when the giant is struck,
  ducks down over its head as it lurches out of harm's way (it does not roll with him up there), shakes the axe
  over a foe cut down, and goes down with it when it dies: on his face before it or on his back behind its head,
  his arm flung up over his head and the axe on the ground past it. It comes down like a felled tree, in twice a
  man's time (`UnitRenderer.FallPace`), onto its face or its back and not its side. The giant's own head turns
  little, between his legs. `--astride=off` holds the rider as the model has him; `print` gives `astride` (the
  most riders drawn astride on their bones in a frame), `astride_blows` (blows one was drawn bringing his weapon
  down with) and `astride_slumps` (those drawn going down with their mounts).
  `scripts/ui-giant-rider-screenshots.sh` puts one through everything in turn, sets two on spearmen and checks
  those counts, and that none is counted with `--astride=off`.
- **Beasts** (`Sculpted.Beasts`, `DetailedUnits.Beasts`): a four-legged beast with a beast rig beside its meshes
  (`game/models/lowpoly/NAME.beast.gz`: the wolf, boar, deer (the elk too), shade stalker, blight hound, blight
  brute, blight horror and pack pony) has bones of its own: hips, chest, neck, head and tail, and four legs of thigh, shin and foot, the skin
  bending at each joint. `scripts/rig-beast.py NAME` makes the file from the model's shape alone (numpy and scipy;
  `--all` for every beast in its `BEASTS` list, which also holds the few hints a shape needs, such as where a
  bushy tail ends; `--map=OUT.png` to draw each part in its own colour); run it again whenever the model is made
  again. A beast's legs go round as fast as the ground goes by, at the gait its speed and the length of its legs
  call for (`PaceOf`): a walk with each foot down in turn, a trot on diagonal pairs, a canter, then a gallop with
  the back arching and stretching and a moment in the air, each foot planted where it lands until it lifts, the
  head and tail following on springs. Standing, it shifts its weight, looks about, and a grazer puts its head
  down to the grass. It fights as its kind does (`BeastWays`): the wolf, shade stalker and blight hound lunge and
  bite, shaking what they have hold of; the boar and the stag lower their heads and hook upward; the pony rears
  and strikes with its forefeet, and the blight brute, which walks on its knuckles, rears and hammers down with
  them; the blight horror bites. Struck, it shies from the blow; killed, its legs buckle under it and it goes
  over onto its side, legs limp (`DyingBeast`). `--beasts=off` draws them in one stiff piece as before;
  `--lab=paces:MODEL,...` takes beasts from a slow walk up to `--lab-speed` and back, a step up every two and a
  half seconds, and `--lab-gap=COLUMNS` and `--lab-turn=DEGREES` space a lab row and turn it (`--lab-turn=90`
  shows it side-on to a camera at yaw 0). A lab row stands on the nearest level ground as wide as it is; a row
  too long for any (big models far apart) on open ground within a block or two of level with nothing standing in
  the 24 columns south of it, where it is looked at from, and failing that on the widest level ground there is
  (`LevelNear` in `Main.cs`; the `Lab:` line says how wide a ground it found). `print` gives `beast_rigs` (rigs read), `beasts` (beasts drawn on their
  bones in the last frame), `beast_walks`, `beast_trots`, `beast_canters`, `beast_gallops` (frames one was drawn
  moving at each gait), `beast_blows` and `beast_falls` (frames one was drawn in a blow, and falling dead);
  `scripts/ui-beasts-screenshots.sh` has a wolf, a boar and a blight hound fight a spearman each and then runs
  all six through their paces, and checks those counts.
- **Those on many legs** (`Sculpted.Crawlers`, `DetailedUnits.Crawlers`): the Deepfolk's skitterling, spitter,
  burrower and brood champion, the giant spider and the giant crab have a crawler rig beside their meshes
  (`game/models/lowpoly/NAME.crawler.gz`): a body, an abdomen and a head where the shape has them, the crab's two
  claws, and every leg as two bones with a joint between. `scripts/rig-crawler.py NAME` makes the file from the
  model's shape alone, however many legs it has (numpy and scipy; `--all` for every model in its `CRAWLERS` list,
  which also holds the few hints a shape needs, such as where a head with no neck is cut; `--map=OUT.png` to draw
  each part in its own colour): each foot on the ground is followed up its leg until the leg widens into the body,
  and the body is cut at its waist and its neck. Run it again whenever the model is made again. In the game one
  walks as an insect does: every other leg of a side steps with the legs between them on the other side, each foot
  planted where it lands until it lifts, the legs going round as fast as the ground goes by (`ScuttleOf`: short
  legs faster, up to about five steps a second, past which each step is longer), the body riding low at a run and
  rocking from one set of legs to the other, the abdomen trailing on a looser spring. Standing, it breathes with
  its abdomen, looks about and drums its front feet now and then. It fights as its kind does (`CrawlerWays`): the
  ants draw back low and dart in behind their jaws, the spitter rears and throws its head forward, the burrower
  heaves its head up and hammers it down (as it does to dig), the spider rears with its front legs high and brings
  them down, the crab lifts its claws wide and snaps them shut one after the other; a lunge takes its feet half
  the way with it. Struck, it is shoved and tipped the way of the blow, legs braced wide; killed, it goes over
  onto its back, its legs folding in over its belly and twitching a while (`DyingCrawler`). `--crawlers=off` draws
  them in one stiff piece as before. `print` gives `crawler_rigs` (rigs read), `crawlers` and `crawler_legs`
  (those drawn on their bones in the last frame, and their legs), `crawler_steps` (frames one was drawn walking),
  `crawler_feet_planted` and `crawler_feet_lifted` (feet drawn on the ground and swinging forward in those frames),
  `crawler_blows` and `crawler_falls` (frames one was drawn in a blow, and going over dead);
  `scripts/ui-crawlers-screenshots.sh` has one of each fight a spearman, puts the six through everything in turn,
  and checks those counts, and that there are none with `--crawlers=off`.
- **The biggest beasts.** The war mammoth and the swamp leviathan are beasts with a load on their backs, a howdah
  and a cabin with their crews: `load` in `BEASTS` has `scripts/rig-beast.py` take that off the beast before it
  looks for legs and a trunk (`find_load`: what is thin is not the beast's own body, and of that the load is what
  stands highest over its back, with all that is in it and on it). The load gets no bone: it goes with the
  forequarters in one stiff piece, so the tower stands whole on the shoulders while the legs, neck, head, trunk
  and tail move under it. The mammoth lowers its head and hooks upward with its tusks as the boar does
  (`BeastWays`). The leviathan's legs stand out to its sides as a crocodile's do, and a beast built so walks as a
  lizard does (`Beast.Waddle`, 0 to 1, from how far out from its shoulders and hips its feet stand against the
  length of its legs; of the beasts so far only the leviathan's is over 0): its back bends further from side to
  side with every stride, and its tail swings wide against the bend instead of streaming out behind. The brood
  mother drags herself along on two great arms, each ending in a bunch of claws: `bunch` in `CRAWLERS` has
  `scripts/rig-crawler.py` take the claws of one arm for one leg, and `least` lets it rig what has fewer than
  four legs (the game takes a crawler with two or more). Her arms stay on the ground when she bites: a side's
  only leg is never one of the front legs a crawler lifts to strike. The cave crawler goes on twenty legs, the
  most bones a crawler has (42; a crawler may have 48). `print` adds `beast_waddles` (frames a beast was drawn
  walking as a lizard does); `scripts/ui-bigbeasts-screenshots.sh` puts the four through everything in turn and
  checks which bones each is on, their legs, and those counts.
- **The hydra's three heads.** `heads` in `BEASTS` has `scripts/rig-beast.py` look for as many necks standing on
  the beast's back (`find_necks`): going up from where it is thickest, they are what there is from the first
  level at which it is in three pieces of about a size (a spike on its back is no neck). Each is followed up from
  its foot; its head is what there is past where it is last as thin as a neck, and the neck under that is cut in
  two half way along. So each neck has two bones and a head (`BeastBone.NeckUp` to `Head3`, 20 bones in all, the
  neck in the middle first), and the rest of it is rigged as any beast is. In the game each head has a mind of
  its own (`AimNecks` in `Detail/DetailedUnits.Beasts.cs`; `NeckPose`, `Beast.Necks`): standing, each neck weaves
  and each head looks where it likes, and every eleven to seventeen seconds one of the heads at its sides turns
  on the one in the middle and snaps at it twice while the third looks on (`Quarrel`). On the march they are
  carried forward, each nodding in its own time. In a fight the body stands its ground (`BeastBlow.Heads`) and the
  heads do the striking, each drawn back in a coil and thrown down nose first, one after the other a ninth of a
  second apart, a different one leading each blow and going for what the hydra faces while the others go for
  what stands to either side (`NeckBlow`); a finishing blow they strike all but together. Struck, they are all
  thrown the way of the blow; over a kill they rear, spread and roar at the sky. Killed, they are thrown back and
  go slack one at a time, a quarter of a second apart, and once the body lies on its side each sinks as far as
  lays its head in the grass: the lowest out along the ground behind its back, the next forward of that, the
  highest hanging forward over its chest. All of it is look only: the rules deal its blows as before. `print`
  adds `beast_heads` (heads on necks of their own drawn), `head_bites`, `head_turns` (frames some of its heads
  were in their bite and others not), `head_quarrels` and `head_falls`; `scripts/ui-hydra-heads-screenshots.sh`
  puts a hydra through everything, lets one stand idle until two heads fall out, and checks those counts.
- **The cave wyrm**, the one model with no legs at all, is a serpent, on bones of a third kind
  (`game/models/lowpoly/NAME.serpent.gz`, the crawler's layout under its own name; `Detail/Sculpted.Serpents.cs`,
  `SerpentSkeleton`). `scripts/rig-serpent.py NAME` makes the file from the model's shape (run it again whenever
  the model is made again; `--all`; `--map=OUT.png` shows which bone has what; a new one is listed in its
  `SERPENTS`): it follows the body from the tip of the tail (the spines along its back taken off first), finds
  its chest where the spine first climbs off the ground and its head past the throat, where the neck is thinnest,
  cuts what lies on the ground into a chest and six pieces back to the tail and the neck into three, and gives
  the head a jaw: what there is under the mouth (the deepest groove across its front) in front of the notch
  where the neck's front drops away. Twelve bones. In the game (`Detail/DetailedUnits.Serpents.cs`) it winds: a
  wave runs back along its body as fast as the ground goes by under it, wider towards the tail, so each piece
  follows the one before it round the same bends (`Winding`), and however it is bent it stays where its weight is
  and on the ground. Its neck is told only where to carry its head, and the lean and curl of its pieces that
  put the head there are worked out (`SolveNeck`), so it arches like a swan's as the head is drawn back and
  straightens as it is thrown forward. Standing, it sways its neck, cocks its blind head to listen, curls the tip
  of its tail and gapes now and then. It fights coiled: drawn back with its head high, further back with its
  jaws wide, then thrown down and forward as its coils straighten, its jaws shut on what it hits
  (`SerpentStriking`). Struck, it is shoved, its neck whipped the other way; over a kill it rears as tall as it
  goes and roars at the sky. Killed, it shrieks with its head thrown back, lashes its whole length, and comes
  down with its neck laid out along the ground and its body over on its side (`DyingSerpent`).
  **A boss's telegraphed moves show in its body** (see below for those on two legs): `UnitRenderer.BossMove`
  reads the core's `CombatSystem.Windups` and `Landings` into `Motion.Move`/`Wind`/`LandedMove`/`Landed` (1 a
  move round itself, 2 on a foe, 3 thrown far). For its tail sweep the wyrm draws its whole length round to one
  side, held taut, and whips it across to the other; for its crystal shards it rears with its crowned head
  thrown back and throws it forward. `--lab=moves:MODELS` puts bosses through their own moves in turn (and
  models that are none through the three kinds, every four seconds). `--serpents=off` draws
  it in one piece as before. All of it is look only. `print` adds `serpent_rigs`, `serpents`, `serpent_bones`,
  `serpent_winds`, `serpent_blows`, `serpent_gapes`, `serpent_moves` and `serpent_falls`;
  `scripts/ui-wyrm-screenshots.sh` puts a wyrm through everything and through a boss's moves, sets a wild one
  on knights until it winds up its tail sweep, and checks those counts, and that there are none with
  `--serpents=off`.
- **The bosses' telegraphed moves in their bodies** (`UnitRenderer.Moves.cs`, `Detail/DetailedUnits.Moves.cs`,
  `CombatRenderer.Throws.cs`): the stone giant, the six colossi on two legs and the dragon wind up every move of
  `data/units.json` for as long as the rules make it, land it on the tick the rules land it, and stand slumped,
  heaving for breath, for as long as they are cracked open. `UnitRenderer.Acts` holds every move wound up or just
  landed; `DetailedUnits.LookOf` says what a move's id looks like (`MoveLook`: a sweep right round itself, a slam of
  both fists, a hammer brought down, a leap that lands on both fists, a stamp, a lunge behind the point, a hand driven
  into the ground and torn up, a claw closed on a foe far off, a butt driven down, a sword swept down out of the sky,
  a furnace thrown open, fire breathed, a tail swung round, fire spat at the sky, a boulder thrown), and each look has
  three poses (gathered, wound up, landed: `MovePoses`) that the body is thrown between on its springs. **A new move
  in the data gets its look in `LookOf`**; one it does not know goes by its kind (round itself, on a foe, far). The
  dragon has its own on all fours (`WyvernMove`) and in the air (`AloftMove`). What is thrown comes from the hands,
  the mouth or the breast as drawn (`DetailedUnits.Fists`, `MouthOf`, `BreastOf`) and arrives as the move lands: a
  boulder torn out of the ground, shedding earth, that breaks up where it hits; a stream of fire and the ground
  burning after it; fire falling out of the sky. A boss turns to where its move lands and not to the one it fights.
  The hydra, the war mammoth, the swamp leviathan and the brood mother have theirs in
  `Detail/DetailedUnits.BeastMoves.cs` (`BeastMovePoses`, `AimNeckMove` for the hydra's heads, `CrawlerMovePoses`):
  the mammoth rears and comes down, throws its foe on its tusks and stands firm as its archers loose; the leviathan
  whirls round with its tail out, bites and rolls, and ploughs up a wave of mud; the hydra strikes with all three heads
  or spits from each; the brood mother flings herself round on her two arms, shears with her jaws and spits acid. What
  comes out of them is in `CombatRenderer.Spouts.cs` (`DrawSpew`, `DrawMudWave`, `DrawVolley`), from their mouths and
  the top of the howdah as drawn (`Mouths`, `PerchOf`). `CombatRenderer.Upheavals.cs` has what a move calls up where it
  lands, stirring while it is wound up (`Stirring`) and going on by itself once it has landed (`Upheaval`): dead hands
  for the bone colossus's grasp, the elder treant's roots running along under the grass and arching over its ring, the
  shadow oni's claw, the Erlking's briars and moonfire, and under every slam, stamp and trample the ground cracking
  and heaving up in slabs (`DrawBreak`).
  All of it is look only. `--moves=off` shows the rings alone, as before; `print` gives `moves_wound` and
  `moves_landed` (`LOOK:COUNT,...`), `boss_boulders`, `boss_fires`, `boss_firerains`, `boss_spews`, `boss_mudwaves`,
  `boss_volleys`, `boss_hands`, `boss_roots`, `boss_claws`, `boss_briars`, `boss_moonfires` and `boss_breaks`. In scripts `untilboss
  windup:MOVE` and `landed:MOVE` wait for the move of that id, `hurtboss` wounds every wild boss (some moves come only
  then) and `lookboss` puts the camera on the one winding up. `scripts/ui-boss-moves-screenshots.sh` checks them all.
- **The giant hornet**, the one model that hangs in the air, is a hoverer, on bones of a fourth kind
  (`game/models/lowpoly/NAME.hoverer.gz`, the crawler's layout under its own name; `Detail/Sculpted.Hoverers.cs`,
  `HovererSkeleton`). `scripts/rig-hoverer.py NAME` makes the file from the model's shape (run it again whenever
  the model is made again; `--all`; `--map=OUT.png` shows which bone has what; a new one is listed in its
  `HOVERERS`): what is left when everything thin is worn away is its trunk, which is cut at its waist (the
  narrowest place along it) into body and abdomen and, in front of that, at its neck; the abdomen is cut again
  half way so that it can curl. Every thin thing growing from the trunk is then a wing if it rises from where it
  joins and a leg if it hangs, with a knee half way along it; its feelers and jaws go with its head and its sting
  with the end of its abdomen. Eighteen bones: body, abdomen and sting, head, four wings and five legs of two
  (the five the model holds clear of its body). In the game (`Detail/DetailedUnits.Hoverers.cs`) it is never still. Its wings beat
  seventeen times a second (`Buzz`), the hind pair a little after the fore, each about the line it grows from
  the back along. It rides up and down on them, holds a place in the air a moment and leaves it at once for
  another a hand's breadth off (`Dart`), leaning the way it goes, its head turning in jerks; its legs hang under
  it and swing after it, each in its own time, and its abdomen, which the model hangs to one side, sways out
  from behind it and back. Flying along it tips its nose down, its abdomen streams out behind and its legs
  trail. It fights with its sting (`HovererStriking`): back and up with its abdomen cocked, then thrown down on
  its foe reared, its abdomen curled right under it so the sting goes in forward and its forelegs reaching to
  take hold, the sting driven in again and again while it holds on. A blow that gets through knocks it across
  the air, tipped over, its wings faltering; over a foe brought down it climbs and weaves, pumping its abdomen;
  diving out of harm's way it rolls right over in the air. Killed (`DyingHoverer`), its wings stop: it is
  knocked back, drops spinning, ever faster, onto its back, bounces, and lies with its wings flat on the ground,
  its legs curling up over it and a last buzz or two in its wings. `--wings=off` holds its wings still, and
  `--hoverers=off` draws it in one piece as before. All of it is look only: the rules know nothing of wings and
  count it as walking. `print` adds `hoverer_rigs`, `hoverers`, `hoverer_bones`, `hoverer_beats` (wing beats
  begun), `hoverer_flights`, `hoverer_stabs`, `hoverer_falls` and `hoverer_down`;
  `scripts/ui-hornet-screenshots.sh` puts a hornet through everything, sets three on spearmen, and checks those
  counts, that no beat begins with `--wings=off` and that there are none on bones with `--hoverers=off`.
- **The siege engines** (every faction's catapult, battering ram and siege tower) have no bones but moving parts, and a
  crew. `python3 -B scripts/restyle/machines.py [NAME ...]` (numpy and scipy; `--preview=OUT.png`) builds each as it
  would be built, every beam, plank, spoke, hide and chain link a convex piece of its own (`Kit.hull`), put together
  into parts that turn, slide or hang on one another, and writes the meshes, the voxel copy for far away and
  `game/models/lowpoly/NAME.machine.gz` (the crawler's layout under its own name, `RIGM`; `Detail/Sculpted.Machines.cs`,
  `MachineBone`: frame, wheels, arm, stone, windlass drum, ropes, log, chains, storeys, bridge, flag). Instead of a
  pose followed on springs each has a small mechanism of its own (`Detail/DetailedUnits.Machines.cs`, `StepMachine`,
  `PoseMachine`). All of them roll: every wheel turns by the ground that goes by under it, less on the inside of a
  turn, they turn slowly (`UnitRenderer.HeavyTurn`), tip with the slope under their wheels and jolt along on it. The
  catapult's arm lies wound down with a stone in its cup; as the shot goes (`ThrowAt`) it slams up into its padded bar, the
  stone leaves from there, the frame kicks up behind, and the windlass hauls the arm down again in five pulls. The
  ram's log swings level on its chains (`SwingAt`), drawn back in two heaves and run home as the blow lands. A ram
  stands where its log just reaches what it strikes: the rules let it come closer than it is long, so it is drawn
  held back from the wall ahead (`Motion.Room` from `UnitRenderer.RoomAhead`, `MachineState.Back`). The tower's storeys wind up
  out of one another to the height of the wall it stands at and its bridge falls on its hinge and bounces on the top (`StepTower`),
  in the time the rules give it (`TowerDeployTicks`). Destroyed, they come apart: wheels fall off and roll, the
  chains part one end after the other, the storeys come down with a run and the tower goes over (`Overturn`).
  Their crew (`Detail/DetailedUnits.Crew.cs`, `CrewPlace`) are the owner's own faction's workers, drawn on their
  bones with nothing in their hands and brought to what they work: two at the catapult, one hauling at the windlass's
  handspikes and one who takes a stone from the rack, carries it round and lifts it into the cup; four swinging the
  ram's log by its pegs with their whole weight; four pushing the tower, the outer two winding its storeys up. They walk
  beside their engine as it goes, wait by it when it stands, and are struck down with it. They are a look only: no
  units, not to be hit or counted. `--machines=off` draws the engines in one piece and `--crews=off` leaves
  the crews out; `--lab-crew=MODEL` gives a lab row's engines another faction's workers. `print` adds `machine_rigs`,
  `machines` and `machine_crew` (drawn in the last frame), `wheel_turns`, `arm_shots`, `log_blows`,
  `winding_pulls`, `storeys_raised`, `bridges_dropped` and `machine_wrecks`; `scripts/ui-machines-screenshots.sh`
  sets all three on a walled gate, wrecks them in the lab, and checks those counts and that there are none with both
  switched off. Out of the camera's view or too far off for its parts to be told, an engine is drawn in one piece
  and its crew stand at it in the plain worker models; so does whoever leads a beast, and a ship's hands too far off
  to be posed. They are drawn beside a unit without being one, so the room for them is made as they are written
  (`UnitRenderer.Grow`); `print` says how many there were in the last frame and the most in any (`far_crew`,
  `far_crew_most`), and the script checks the ten of its three engines with the camera turned away.
- **Carts and led beasts** (`Detail/DetailedUnits.Carts.cs`): the hauling cart is a machine too (`machines.py`'s `cart`:
  a planked bed on two tall wheels, its sides in its owner's colour, and two shafts), drawn by an ox that is a beast
  on bones of its own (`haulers.py`'s `ox`, its yoke stiff on its shoulders: the `yoke` hint in `scripts/rig-beast.py`).
  The unit is in the middle of the two (`CartBehind`, `OxAhead`). The cart hangs from the ox's yoke as that was just
  drawn (`Puppet.Yoke`), so it nods with the ox's step, swings after it and tips with the ground between them
  (`DrawnByOx`). What it carries (`Motion.Cargo`, `Load`, `LoadColor` from `UnitRenderer.CargoOf`) lies in its bed as
  logs, a heap of stone or sacks and a barrel, in the good's colour, half of it for half a load: each piece drops in
  (`StepLoad`, `Lay`; the `load` parts, two for each sort) and is shot out over the side when the cart is brought down,
  the ox rolling over in front of it. A mule and a pony have theirs roped on their backs on a wooden pack frame: logs,
  a crate of stones or sacks (`machines.py`'s `pack`, `AddPack`), which goes with the back it lies on (`Puppet.Back`,
  `BackTurn`; `BeastSkeleton.Back` finds the top of it in the model). Somebody of the owner's leads every ox, caravan's mule and pack pony
  (`AddLeader`, `LeadStand`): walking at its head on its left with its rope in hand, going round it on their own feet as
  it turns, half turned to it while it waits, and struck down with it. They are a look only, as the engines' crews are,
  and `--crews=off` leaves them out. `print` adds `ox_carts`, `packs_on`, `beast_leaders` and `lead_ropes` (drawn in the last
  frame), `loads_dropped` and `loads_shot`; `scripts/ui-oxcart-screenshots.sh` checks them in the lab
  (`--lab=walk:cart,caravan,pack_pony,boar`), `scripts/ui-cart-screenshots.sh` in a match.
- **Goods on foot** (`Detail/DetailedUnits.Burdens.cs`): a worker, or a raider with its loot, carries what it has where a
  person would (`Burden`, from `UnitRenderer.BurdenOf`): a log or a bundle of boards on the shoulder with a hand on it, food
  and herbs in a sack slung behind it on its cord, a dressed stone or a stack of ingots in both arms with its tool put
  away (`HandsFull`, the empty-handed model the engines' crews have), and stone, ore, coal, crystal and gold in a basket on
  its back that fills as it digs and goes back to the face empty. One with wings on its back carries all of it before it,
  and the lizardfolk fill the basket they already wear (`RigDef.Basket`). The pieces are one model
  (`scripts/restyle/machines.py burden`, a `load` part for each kind). Where they rest comes from the model itself
  (`Skeleton.ShoulderTop`, `BackZ`, `BellyZ`, `HeadSide`, `BorneAt`), so they fit an orc and a dwarf alike. `StepBurden` moves
  them: stooped to and lifted, laid by while the hands are wanted for longer work (a tree to fell, a site to build) and taken
  up again, thrown off at the store, a basket tipped out over the shoulder, and dropped where the bearer is struck down
  (`Loose`). It bends the pose to the weight: leaning away from a log, bent under a sack or a full basket, leaning back
  against a stone. Far from the camera, on flyers and with `--machines=off` it is the plain box as before. `print` adds
  `burdens` (drawn in the last frame), `burdens_lifted`, `burdens_laid_by`, `burdens_thrown`, `burdens_dropped` and
  `logs_borne`, `boards_borne`, `sacks_borne`, `baskets_borne`, `blocks_borne`, `ingots_borne`; `--lab=carry:MODELS` puts workers
  through every kind of goods in turn, and `scripts/ui-burden-screenshots.sh` checks both that and a real match.
- **Climbing and jumping** (`UnitRenderer.Climbs.cs`, `Detail/DetailedUnits.Climb.cs`): the rules take a unit up a ladder,
  through a siege tower, off a wall or out of a pit at a stroke; it is drawn on the way. `StepClimb` watches where each
  unit stands from tick to tick (`Between` finds the face it went up or down) and takes the drawn one along it, a stage at
  a time (`ClimbStage`): to the foot, up hand over hand, over the edge, and after the rest at a run; back first over the
  edge on the way down, letting go near the bottom. On one ladder they go one behind the other, closer and faster the
  longer they have waited, so that nobody is long behind the rules. Clan Kage's climbers and archers on their way to a
  post, whom the rules keep at the foot for a while, climb in step with that. A drop of two or three blocks is a jump: arms
  out, knees up, and a crouch as it lands. Beasts, riders and anything else with no hands bound up instead. Whoever is
  struck down on a face falls from there. In the pose (`ClimbSkel`, `GripFace`) each hand holds its place on the rails
  or the stones while the body goes up past it, and then reaches for the next, the foot across from it stepping up with
  it. Rings, health bars, icons, blood and clicks follow by `UnitRenderer.ShiftAt`. It is a look only: a unit at the top by
  the rules fights and is struck there at once. `--climbs=off` leaves it out; `--lab=climb:MODELS` puts models through a
  climb and a jump. `print` adds `on_faces` (now), `climbed_up`, `climbed_down`, `ladder_climbs`, `tower_climbs`, `jumps_down`,
  `leaps_up`, `fell_climbing`, `most_on_faces` and `climb_late` (the longest anyone was drawn on a face after the rules had it
  over, in seconds); `scripts/ui-climbers-screenshots.sh` checks them.
- **Wading and swimming** (`UnitRenderer.Water.cs`, `Detail/DetailedUnits.Water.cs`, `SplashRenderer.cs`): the rules let
  everyone through water a block deep, which comes up to a man's waist. `StepWater` works out how deep each unit drawn
  stands (`WaterOver`: the water in its own column, or lapping up over the bank) and what it does there. It wades
  (`WaterSkel`): leaning into it, hips and shoulders pushing through a side at a time, spear or sword held up past the
  shoulder, a shield before the chest, a free arm out over the water. One that lives in water (`UnitDef.Amphibious`, and
  the merfolk by their tails) lies down in it to swim (`Float`): lizardfolk winding from side to side with their tails
  behind them, merfolk bent forward with their tails beating and the trident ahead; it stands up again to fight, in the
  shallows, or with goods on its back. Beasts, riders and machines wade as they walk. `SplashRenderer` draws what it all
  does to the water, from the list the units renderer keeps (`InWater`, `DiedInWater`): rings from every step, strongest
  ahead, that cross into a wake; water heaped up before a wader and thrown off its legs in drops; a splash where one comes
  in off the bank or is struck; a swimmer's trail; blood clouding the water round the wounded, more of it where one goes
  under; and the drops running off whoever has just come out (`DripSeconds`). Rings die away at a bank
  (`WaterRoom`). The sounds take the splashes and steps from there (`Heard`, `Sfx.Splash`, `Sfx.Wade`). It is a look only.
  `--wading=off` leaves it out; `--lab=wade:MODELS` and `--lab=swim:MODELS` show the poses on dry land. `print` adds `wading`
  and `swimming` (now), `most_wading`, `most_swimming`, `water_steps`, `water_plunges`, `water_strikes`, `water_falls`,
  `water_blood`, `water_drops`, `water_drips` and `water_marks`; `scripts/ui-wading-screenshots.sh` checks them.
- **Ships that sail** (`LowPolyShips.cs`, `Detail/Sculpted.Ships.cs`, `Detail/DetailedUnits.Ships.cs`): each boat is built in
  parts (`Ship.Part`: what it is, a `ShipBone`, the part that carries it, the point it turns about and its far end) with a post
  for each of its crew (`Ship.Post`, a `ShipPost`), and drawn part by part up close (`ShipParts`); far away the same boat is
  one piece (`Build(model, whole: true)`). `StepShip` works out from the way it makes, the wind (`UnitRenderer.Wind`: the
  weather's) and what it does how everything stands, on springs: under way the yards and gaffs go up and the sails fill,
  bellied by the wind and the speed, swung round to it (`Brace`, `Boom`; a gaff sail flips over as the wind crosses the
  stern: a gybe), and are furled again once it has lain still for two seconds (`LieBefore`); the hull rides the swell,
  lifts its bow as it gathers way, heels in the wind and into a turn, and squats back as its gun fires; flags and pennants
  stream in chains of cloth; the wheel or the tiller goes with the rudder. The crew are the owner's faction's workers
  (pirates on a wild pirate sloop), their hands on what they work (`PostOf`): one steers, hand over hand round the wheel, one
  at each mast hauls the halyard while a sail goes up or down, one keeps a lookout from the crow's nest, gunners aim the
  swivel guns, and on the bombard ship (`Bombardier`, `Loader`) the gun is thrown back along its bed with each shot while one
  covers his ears, and the next ball is lifted off the pile, carried round to the muzzle and heaved in before they run it
  out again. A fishing boat at work throws its net out over the side, waits and hauls it in with fish in it (`Netter`,
  `NetAt`). Those aboard stand on the deck as it tilts (`TiltOf`).
  A ship sunk goes down over nine seconds (`Founders`): it lurches, its last mast breaks at the deck and goes over the side
  with the lookout clinging to it, it lists and goes down by whichever end has the deeper water under it, no steeper than the
  bed lets it (`UnitRenderer.WaterUnder`), its crew and everyone aboard thrown into the sea, where some swim a while
  (`Abandon`, `Overside`, `AddOverboard`); foam boils up where it was (`SplashRenderer.Founder`) and planks, a barrel and a
  crate float there. One dragged under by the kraken is wrenched twice, loses its mast and goes down in its arms. It is a look only: where a boat is, when it
  fires and when it dies are the rules'. `--sailing=off` draws ships in one piece with nobody at work. `print` adds
  `ships_drawn`, `ship_hands`, `sails_set`, `sails_furled`, `sails_gybed`, `guns_kicked`, `balls_loaded`, `nets_cast`,
  `nets_hauled`, `ships_foundered`, `masts_broken`, `hands_overboard` and `ships_under` (the water closed over them);
  `scripts/ui-sailing-screenshots.sh` checks them. The camera sent to a spot at sea (an alert, the minimap) looks at the
  water's top and not at the bed under it.
- **Rockmaws that dig** (`LowPolyMaw.cs`, `Detail/Sculpted.Maws.cs`, `Detail/DetailedUnits.Maws.cs`): built in code in
  forty-seven stiff pieces (`MawParts`, a piece a `MawBone`): seven rings of body, each with a plate of rock hinged on its
  back, a mouth that is all of its head with five jaws and two rings of teeth turning against each other in it, two
  digging claws, eight stub legs, a tail spike and feelers. Its body is a chain of points on the ground: the front goes
  where the unit does and rears, lunges and turns on springs (`MawPose`), and each ring is dragged after the one ahead
  (`Behind`), bending no more than its plates let it and keeping its length over the edge of a crater (`KeepLength`).
  Digging in it rears, drives its maw down and is drawn after it over the lip of the hole a heave at a time, its claws
  flinging the dirt back, the tail last. Under the ground it is still drawn, so shallow that the rocks on its back cut
  the turf in a row (`UnitRenderer.DrawUnder`). Bursting up it comes straight out its own height and more, turning, its jaws
  wide, and falls forward full length; driven up by a listening post it flops out and lies reeling. It bites from above
  and from the side and tears with its claws, roars over a kill, and dies thrashing, curling up on its back.
  What it does to the ground is `BurrowRenderer.cs`: dirt out of the hole and the hole itself, turf shouldered aside
  over its back, slabs of turf thrown open round where it comes up, clods in the air (`Throw`, `Fly`), and the furrow it
  leaves, in the colours of the ground there (`TurfRound`: the turf from before the crater); the dust and the jolt are
  `CombatRenderer.Burrows.cs`, and its sounds `Sfx.MawDig`, `MawChurn` and `MawBurst` (`Sounds.Burrowers`). All of it is
  look only: when it digs, how fast it goes and where it comes up are the rules'. Far off, or with `--maws=off`, it is the
  plain model sinking into the ground, with a mound going along over it. `--lab=burrow:rockmaw,rockmaw` digs two in and
  brings the first up bursting and the second driven, then the other way about. `print` adds `maws` (drawn at most),
  `maw_crawls`, `maw_digs`, `maw_crests` (its back broken through the turf), `maw_bursts`, `maw_flops`, `maw_reels`,
  `maw_bites`, `maw_slams`, `maw_roars`, `maw_falls`, `dirt_flung`, `burrow_clods` (drawn now), `burst_clods`,
  `turf_ploughed`, `turf_slabs`, `burst_dusts` and `slam_dusts`; `scripts/ui-rockmaw-screenshots.sh` checks them.
- **Oozes of real jelly** (`JellyBody.cs`, `JellySkin.cs`, `JellyLook.cs`, `OozeRenderer.cs`): each is a handful of
  lumps on springs, a core with a bed and a ring of feet (`JellyBody`), that bulges where it creeps to, sways, leaps
  (the small ones), rears and slaps, gapes where a blade opened it, dents where a blow landed and rings after either. The
  lumps are covered anew every frame in one smooth skin (`JellySkin`: a field worked out on a grid, coarser further off,
  the nearest few each frame and the rest by turns, on the machine's other cores), seen through with what is behind it bent, blurred
  and stained the deeper the jelly is (`JellyLook`). In it float its heart, bubbles, old bones and skulls. Whoever it
  swallows is closed over by fingers of slime and is really in there: beating at the skin from inside, less and less
  as the life goes out of them, hanging limp in the end (`Detail/DetailedUnits.Jelly.cs`), dropped to the ground still
  green when cut out (`UnitRenderer.Oozes.cs`). Split, it is drawn out into its two halves till the strands between them snap;
  the smallest burst; burnt, it blisters, crusts over black with glowing cracks, steams, spits sparks and falls in to
  ash (`CombatRenderer.Oozes.cs`). It leaves slime on the ground that dries from its edges in, puddles where it was
  cut and scorched ground where it was burnt (`SlimeFilm.cs`). Its pool is a sculpted model (`ooze_pool` in
  `scripts/restyle/buildings.py`): a bank of mud with boulders and bones, with slime heaving in it, running out between the
  stones and now and then putting up an arm to feel about (`OozeRenderer.Pools`); it slops over when the pool is
  struck, and splatters and drains when it is broken open. Its sounds are `Sfx.OozeCreep`, `OozeSlap`, `OozeGulp`,
  `OozeSplit`, `OozeBoil` and `OozeBelch` (`Sounds.Oozes`). All of it is look only: whom it swallows, how fast it digests
  them and what it splits into are the rules'. Scripted input: `untilooze swallow|split|burn|free [N [FRAMES]]` waits
  for the Nth such moment, `lookooze [YAW PITCH DISTANCE]` puts the camera where the last one was, and
  `looklair MONSTER [YAW PITCH DISTANCE]` on the newest den of a kind. `print` adds `jelly_skins` (worked out now),
  `jelly_struggling` and `jelly_limp` (most inside at once), `ooze_swallows`, `ooze_partings`, `ooze_bursts`,
  `ooze_boils`, `ooze_steamed`, `ooze_slaps`, `ooze_leaps`, `ooze_waves`, `ooze_gashes`, `ooze_dents`, `ooze_belches`,
  `ooze_drops`, `ooze_pools_drawn`, `ooze_pools_broken` and `slime`; `scripts/ui-ooze-screenshots.sh` checks them.
- The kraken is drawn as one moving animal (`KrakenRenderer.cs`): eight arms and a mantle, each a chain of points that
  follow on springs where what it is doing would have them (`KrakenBody.cs`: `Stand`, `Throw`, `Wrap`, `Climb`, `Lie`,
  `Trail`, `Sit`, `Swim`), covered anew every frame in one skin with suckers, eyes, lids and barnacles (`KrakenSkin.cs`).
  Under the water it swims mantle first, a stroke at a time. Rising, its arms break the surface tips first, sway over the
  boat and rear back half a second before they close: the time to sail out. Gripping, up to five go round the hull,
  one winds up the mast (`DetailedUnits.BerthOf` says how the boat lies and where its mast is), and it squeezes in long
  pulls, the rings on its skin lighting up blue along the arms, the boat heeled over to it and lower with each (`Hold`,
  `Haul`); the arms left free rear back and come down in time with the rules' lashes. A boat dragged under is wrenched
  twice, its mast breaks and it goes down in a whirl (`DragSeconds`). Beaten off it lets go in a cloud of ink and beats
  the water, and hurt badly it dives in one. Killed, it goes stiff, its arms fall slack on the water one after another, it
  rolls over, the colour goes out of it, and it floats there some seconds before it sinks. It flinches, pale, from every
  hard blow, blinks, and looks where its next blow goes. It is a look only: when it closes, crushes and lashes are the
  rules' (`MonsterSystem.Kraken.cs`). `print` adds `krakens_drawn`, `kraken_arms` (broken the surface), `kraken_wraps`,
  `kraken_masts`, `kraken_pulls`, `kraken_lashed`, `kraken_slaps`, `kraken_ink`, `kraken_drags`, `kraken_deaths`,
  `kraken_slack` (arms fallen slack) and `kraken_ms` (what drawing it took a frame); the scripted `untilkraken STATE`, `lookkraken`, `hurtkraken` (it flees) and
  `killkraken` put it through all of it, and `scripts/ui-kraken-screenshots.sh` checks it.
- **Riders and centaurs** are beasts too. A mounted unit is one model, horse and rider; `scripts/rig-beast.py`
  tells the two apart for the models with `rider` in `BEASTS` (the rider, lancer, horselord, outrider, grave
  rider, the Sandwolves' captain, lancer and outrider, the wolf rider, the Orcs' own rider, tusker and wild huntsman): the rider is
  the highest thick thing over the back, followed down to where it sits (`find_rider`); what it holds goes with
  it (a spear a hair off its hand, a raised sword arm, a cloak), and what both touch (reins, a cloak lying on the
  horse) is shared out along its length. The mount is then rigged as any beast, with its back bending behind
  the saddle, and the rider gets two bones more, its body, turning where it sits, and its head (yellow and red
  on the map), and five for its arms. Its legs stay part of the mount, which they grip. In the game the mount
  moves as a beast does and the rider rides it: it keeps itself upright for the most part as the mount rocks,
  lunges and rears under it (`RiderKeeps`), leans forward into a canter and a gallop, gives with each beat of
  the gait, and looks about on its own when standing, while a horse with a rider up paws the ground instead of
  putting its head down. It strikes with its whole body (`RiderBlow`): sat back as the mount gathers, then
  thrown forward behind a lance (`Lance`) or down across the mount's neck with a cut, on one side and then the
  other (`Slash`). A horse carries the blow in (`BeastBlow.Ridden`: collected, gathered onto its haunches, then
  a surge with its neck stretched low, and half rearing for a finishing blow); a wolf still bites and a boar
  or a stag still gores under its rider. A stopped blow rocks the rider back behind its shield, one that gets
  through throws it about in the saddle further than its mount, and a kill slumps it over the neck or back in
  the saddle as the mount's legs go, the two coming down together. A fallen mount rests on its own flank:
  how thick it is across is measured without the rider's legs and whatever juts out with them (slices across
  the trunk under a fifth as full as the fullest are left off its sides, `FlankShare` in
  `Sculpted.Beasts.cs`), and a rider who holds something far out to a side (the tusker's axe; `Beast.Sprawl`,
  from `BeastSkeleton.RiderReach`) turns at the waist as it lands to lie on its back with it on the ground
  (`RiderOnBack`). Over a foe they have brought down a horse
  rears with its rider sitting tall. A centaur (`torso` in `BEASTS`, `Beast.Upright`) has a beast's bones and no
  more: its own body from the waist up is the neck, carried upright over its stride and leaning into a run;
  the lancer draws back, turns and throws itself forward behind the point (`BeastBlow.Thrust`), the archer
  turns side on and leans back to draw (`BeastBlow.Loose`). `print` adds `beast_riders` and `centaurs` (those drawn on
  their bones in the last frame) and `rider_blows` and `centaur_blows` (frames one was drawn in a blow); the
  beasts script has a lancer, a wolf rider and a centaur lancer in its fight and its paces.
- **Riders' arms** (`Detail/DetailedUnits.Saddle.cs`, `Detail/DetailedUnits.Sabres.cs`): a rider used to be one piece
  from the saddle up, so a lance went where its chest went and nobody on a horse could lift a hand. Now each has two
  arms of two bones and its weapon in the hand of one (`BeastBone.RiderArm` to `RiderOffFore`). A rider is small and
  its arms lie along its body, its cloak and its mount's neck, so `scripts/rig-beast.py` is told where they are
  (`ARMS`: shoulder, elbow and hand of each, both ends of what is held, its shield or its reins) and cuts them out of the mesh, closing
  the holes this leaves (`find_arms`). In the game they are posed by the same numbers and springs as the arms of those
  on foot, in the frame of the saddle. A lance is carried upright at a walk, comes down as the mount gathers speed and
  is couched in the charge; in close it is stabbed from under the arm, down over the shoulder or leaning out low. A
  blade is cut down on its own side with the rider leaning out after it, brought back across the mount's neck, or
  swung from standing in the stirrups, while the mount turns its weapon side to the foe. Riders raise their shields,
  ward blows off and have their own caught on shields, warded off and met in the air, with the same sparks and knocks
  as on foot (`FromTheSaddle`, `DetailedUnits.Parry.cs`). Between fights they rest the weapon, pat the mount's neck
  and look about; over a foe they have brought down they hold the weapon high, when their nerve is gone they cling to
  the mount's neck, and dying their arms go slack. The **outriders**, modelled with empty hands, wear a **sabre** at
  the hip: they draw it when they close with somebody and sheathe it a couple of seconds after the last blow. The
  **Orcs' own rider** was the last soldier still drawn in blocks; `scripts/restyle/orc_rider.py` makes it from the
  tusker, on a younger, greyer boar with shorter tusks. All of it is a look. `--rider-arms=off` has riders in one
  piece again, `--sabres=off` leaves the outriders' hands empty, and `--lab=charge:MODELS` puts a row through a charge
  and the blows after it. `print` adds `rider_arms` (riders drawn with arms of their own in the last frame), the
  frames one was drawn with its weapon levelled in a charge (`rider_charges`), cutting (`rider_cuts`), stabbing
  (`rider_stabs`), warding (`rider_wards`) and having a blow stopped (`rider_stops`), and `sabres_drawn` and
  `sabres_sheathed`; `scripts/ui-cavalry-screenshots.sh` checks them.
- **Elbow room and footwork** (`UnitRenderer.Elbow.cs`, `Detail/DetailedUnits.Bodies.cs`): the rules keep any two
  units 0.7 blocks apart, whatever they are, so a horse two blocks long or a catapult was drawn standing in the next
  one, and men in a fight in each other. Near the camera (46 metres) each is now drawn a little off its place, as far
  as the bodies about it need. How much ground a model covers is measured from its bones, once (`BodyOf`): a round for
  a man, a line from the hind legs to the neck with some width for a horse, a crawler or an engine. Once a tick those
  near enough to be in each other's way are found by sweeping along x, and pushed apart a few rounds by how heavy they
  are: friends shoulder to shoulder, friends with their weapons up a little wider, foes a weapon's length, and nobody
  out of reach of the one it strikes. A siege tower, a boss and a colossus stand where they are and the rest make way;
  so does whoever is held (stunned, webbed, asleep, on a ladder, on a wall). Nobody is moved off its level, into a
  wall or further than 1.35 blocks, and a worker at its work hardly at all. One that stands waits until it is a good
  way off before it moves, then does it in a step or two and stands again, so nobody drifts or trembles. Two on foot
  who strike only at each other circle as well (`Circle`): a few steps one way round and a few back, between blows and
  never in the middle of one, a good way in a duel in the open and hardly at all in the press. It is all a look: the rules have every unit where they had it, and a click, a ring, a health bar, an arrow and blood go by where
  the unit is drawn (`ShiftAt`, `CombatRenderer.Drawn`). Going one way and facing another, which used to slide the feet,
  is stepped now (`Motion.Way`): aside with the feet opening and closing under the guard and never crossing, back on
  short quick steps, the hips half turned to where it goes; horses and crawlers walk their legs the other way round to
  back off. `--elbows=off` draws all of it as it was, and `--lab=footwork:MODELS` walks a row round a square with their
  guard up. `print` adds `elbowed` and `most_elbowed` (units drawn off their place now, and the most at once),
  `steps_aside`, `footwork` (frames one was drawn going sideways or backwards), and `bodies_overlap`
  and `drawn_overlap` (how deep, in blocks, bodies have stood in each other by the rules and as drawn, every pair and
  tick together);
  `scripts/ui-elbows-screenshots.sh` checks them.
- **The one on two legs**: the raptor under its rider runs on its hind legs. `scripts/rig-beast.py` (`arms` in
  `BEASTS`) finds two feet on the ground, one a side, and rigs them as the hind legs; its forelegs are its arms,
  each followed up from where its claws hang in front of the toes, in two bones as a leg is, and the lizard on its
  back gets a third bone for his own long tail (`rider_tail`, `BeastBone.RiderTail`; the raptor's feathered tail
  is the beast's, found once he is off its back). In the game (`Beast.TwoLegged`) it has a walk and a run of its
  own (`PaceOf`: one foot down at a time, and at a run a moment with both in the air), balanced over its hips:
  its body pitched forward and its neck out low at a run, a bird's bob of the head at a walk, its tail up and
  swinging against each stride, its arms tucked under its chest and bobbing, its rider's tail a beat behind its
  own. Standing, its claws flex. It fights as no other does (`BeastBlow.Snap`): sunk on its haunches with its
  neck coiled back, then thrown in low, jaws first, under its rider's spear, claws reaching and tail flung up;
  over a fallen foe it throws its head up and screeches, arms spread. `print` adds `two_legged` and `rider_tails`
  (those drawn in the last frame) and `two_leg_walks` and `two_leg_runs` (frames one was drawn at each: one on
  two legs is counted at none of the four gaits). `scripts/ui-raptor-screenshots.sh` sets two on spearmen, runs
  one through its paces and checks those counts. (The giant rider, an orc on a stone giant's shoulders, is rigged
  as a person with a rider astride its neck: see above.)
- **Sculpted units** (`Sculpt`, `Sculpted`): the Orcs' spearman and worker, the wolf, the wolf rider, and a
  stone golem with an orc on its back are modelled in shapes (balls, tapered limbs, boxes with bevelled
  edges, armour plates with a raised rim and rivets, straps) in units of a thirty-second of a block
  (1.6 cm), then weathered by passes over the surface (patches of colour, chipped stone, moss on what faces
  up). Being shapes rather than hand-placed voxels, each is built at three voxel sizes, its levels of
  detail: 1.6 cm within `--detail-near` (16 m) of the camera, 3.1 cm out to `--detail-distance` (40 m), and
  beyond that the usual plain model (the golem, which has none, at 6.25 cm). The finest level casts its
  shadow from the middle one. `--detail-fine=off` stops at the middle level, to measure what the finest
  costs. Faces in nooks are shaded darker (ambient occlusion baked into the mesh).
- **Showpieces**: `--showcase[=X,Z]` stands a stone giant, an orc spearman and worker, two wolves, a wolf rider and
  two knights together (player 1's colour); `--golems=N` puts N golems in rows near the camera focus, for the benchmark.
  They are scenery, not units of the rules. `scripts/ui-sculpt-screenshots.sh` shoots the showcase from
  far to close, with detail on and off.
- **Imported models**: a textured GLB (from Meshy AI, say) becomes a voxel model with
  `python3 scripts/import-model.py MODEL.glb HEIGHT game/models/NAME.vox.gz` (HEIGHT in sculpt units, an orc
  is about 62; needs numpy and Pillow). Its colours come from the texture, brightened a little since the
  texture has its shadows painted in. Add it as a rig with `ImportedRig("res://models/NAME.vox.gz")` in
  `Sculpted.cs`; it gets the same levels of detail but stands still (one part, no limbs). The knight
  (`game/models/knight.vox.gz`) was made this way, and so were the Settlers' worker, foreman (imported at 66), militia, spearman, pathfinder,
  archer, rider (imported at 84), mage, battle mage, healer, longbowman, ranger, lancer (90) and outrider (84), tunneller (56), demolisher and battle priest. The seer came without a texture, so `game/models/seer.vox.gz` was coloured by hand after its reference picture, its crystal glowing through `LitImportedRig` (the Orcs keep their own sculpted or plain versions). The rest of the Settlers (sapper, wolfheart, siege engineer and the six heroes) were restyled
  by hand to match (issue #303): `python3 scripts/restyle/build.py [NAMES]` kitbashes each from the model of the unit it
  grows out of (recoloured, with crowns, capes, hats, pelts and props added in the same voxels), so proportions, detail and
  colours match Sawyer's; `scripts/ui-restyle-screenshots.sh` stands each next to its source model. `--lineup-units=a,b,c`
  limits `--lineup` to those types, in that order.
  The Dwarves come from Sawyer's Meshy miner dwarf (`game/models/dwarf.vox.gz`, imported at 50, a head shorter than
  the Settlers): he is their worker as made, his candle and lantern lit, and their sapper, ironshield, crossbowman and
  runesmith are kitbashed from him the same way; `scripts/ui-restyle-dwarves-screenshots.sh` stands them in a row
  next to the spearman and archer they share.
  The Orcs' worker, spearman, archer, sapper, shaman (`orcs/mage`), healer and war drummer are Sawyer's Settlers made
  orcs by `scripts/restyle/orcs.py` (run through `build.py`): red eyes, a brow, tusks and pointed ears put on the face,
  the skin turned green, the whole broadened and a little taller, then dressed in hide, bone and blood red;
  `scripts/ui-restyle-orcs-screenshots.sh` stands the seven in a row.
  The Orcs' beast mounts (wolf rider, tusker, giant rider) come from `scripts/restyle/mounts.py`: the restyled
  spearman cut at the waist and seated astride, on a wolf and a war boar sculpted voxel by voxel at the Meshy scale
  (each voxel one of a few nearby tones, like Meshy's textures) and on Sawyer's stone giant, saddled; their eyes are lit.
  `scripts/ui-restyle-mounts-screenshots.sh` stands them between the spearman and archer.
  The Deepfolk's skitterling, spitter and burrower are sculpted voxel by voxel at the Meshy models' scale by
  `scripts/restyle/deepfolk.py` (run through `build.py`, with `mounts.py`'s `Painter`): banded brown chitin, violet
  back plates, bone-tipped claws, amber eyes and the spitter's acid lit; `scripts/ui-restyle-deepfolk-screenshots.sh`
  stands them in a row beside the worker.
  The Elves' worker, sapper, glade warden, elf archer and druid are Sawyer's Settlers made elves by
  `scripts/restyle/elves.py` (`elfify`: slimmer and a little taller, long ears swept back, green eyes, fair hair,
  dressed in leaf green, moss and gold; the warden's spear made a leaf-bladed sword, the druid's staff blossom lit),
  and the treant is sculpted at the Meshy scale with its eyes lit; `scripts/ui-restyle-elves-screenshots.sh` stands
  them in a row.
  Their hero, the wildwood queen, is the low-poly elf archer made over by `scripts/restyle/wildwood_queen.py` (no Meshy
  model): mesh and voxel copy grown an eighth bigger, the tunic emerald, the leather dark heartwood, the hair gold, and a
  crown of antlers budding with leaves round a lit green stone; rigged after with `scripts/rig-lowpoly.py wildwood_queen`.
  `scripts/ui-wildwood-queen-screenshots.sh` shows the wood springing up round her and a fight in it.
  The Reptilians' worker, sapper, scale guard, blowpiper and marsh shaman are Sawyer's Settlers made lizards by
  `scripts/restyle/reptilians.py` (`lizardify`: teal-green scales, a long toothed snout, amber eyes on the sides of
  the head, a crest of red spines and a long tail, dressed in hide, bone and reed; the scale guard's spear made an
  obsidian-toothed club, the archer's bow a reed blowpipe, the shaman's crystal a lit bog light), and the raptor
  rider's swamp raptor is sculpted at the Meshy scale with the scale guard astride it;
  `scripts/ui-restyle-reptilians-screenshots.sh` stands them in a row. Their hero, the swamp king, is the low-poly
  scale guard itself made over by `scripts/restyle/swamp_king.py` (no Meshy model): mesh and voxel copy grown a quarter
  bigger, the scales darkened and mossy, the club's teeth black obsidian, and a round crown of bone spikes with a lit
  amber stone set on the skull; rigged after with `scripts/rig-lowpoly.py swamp_king`.
  The six champions (orc warchief, dwarf thane, brood champion, elven blademaster, thorn knight, death knight) are made
  the same way by `scripts/restyle/champions.py` from the orc spearman, the ironshield, the skitterling, the glade warden,
  the sprite and the skeleton: grown 15 to 60%, repainted by a colour rule each and crowned (tusks, gold, crystal,
  silver, thorns, black iron); the four that stand like people rigged after with `scripts/rig-lowpoly.py`.
  Clan Kage's worker, sapper, kunoichi, shinobi, shuriken thrower, shadow caster and master ninja are Sawyer's
  Settlers made ratfolk by `scripts/restyle/kage.py` (`ratify`: grey-brown fur with a pale muzzle, a pointed snout
  with a pink nose and whiskers, red eyes, big round ears and a long bare tail, dressed in dark ninja wrappings with a
  red sash; the kunoichi with a short blade in each hand, the shinobi a sword across the back and a grappling hook,
  the shuriken thrower a bandolier of stars, the shadow caster grey-furred with a lit violet flame, the master ninja
  grey with a white beard, a red cape and a long sword); `scripts/ui-restyle-kage-screenshots.sh` stands them in a row.
  The Fey's worker, sapper, healer, sprite, enchanter and the wild huntsman's rider are Sawyer's Settlers made fey by
  `scripts/restyle/fey.py` (`feyify`: smaller and slighter, pale green-white skin, big glowing sea-green eyes, long
  pointed ears standing up and out, lilac hair and two pairs of glassy dragonfly wings; the worker in a red toadstool
  cap with a basket of mushrooms, the sapper in an acorn-cup helm with its wings folded, the healer in petal white
  with a glowing dewdrop on the staff, the sprite with a thorn spear and a leaf crown, the enchanter in a cloak of
  leaves with a crown of antlers and an orb of witchfire), the wisp a tiny sprite in a ball of witchfire motes trailing
  sparks, and the wild huntsman's white stag sculpted at the Meshy scale with a great crown of antlers and the fey
  lord astride it; `scripts/ui-restyle-fey-screenshots.sh` stands them in a row.
  The city-states' troops come from `scripts/restyle/citystates.py`: the goblin cutthroat, slinger and keg bomber are
  Sawyer's militia, archer and demolisher made goblins (`goblinify`: `orcify` made small, yellow-green, with glowing
  yellow eyes, a long nose and long ears out sideways; a bandana and knives, a leather cap and sling, the keg's fuse
  lit), the ogre brute and hurler his militia and worker made ogres (`ogrify`: half again as tall, twice as broad,
  sallow and pot-bellied; a tree-trunk club, a sack of rocks and a boulder on the shoulder), the troll his spearman
  (grey-green, a long drooping nose, small pale eyes lit, a mossy stone back, stony plates and a stone maul), the
  kobold digger and spear his tunneller and spearman put through `reptilians.lizardify` and made small and rust-scaled
  with bone horns (the digger's candle and crystal lit), the merfolk trident and harpooner his militia and spearman cut
  at the hip with a scaled fish tail coiled under them (`merify`: sea-green skin, weed-dark hair, fins for ears and a
  fin crest; the pitchfork a trident, a shield of shell, a barbed harpoon, a coil of line), and the centaur archer and
  lancer his horse rider grown into one beast (`centaurify`: the horse's neck and head gone, the rider's upper body set
  down over its chest; a short bow and quiver, a pale coat with a lance and hide shield);
  `scripts/ui-restyle-citystates-screenshots.sh` stands the twelve in a row. (Those are the voxel models; the low-poly
  goblins, ogres, kobolds, troll and merfolk the game draws by default are `scripts/restyle/reshape.py`'s, below.)
  The monsters come from `scripts/restyle/monsters.py`, every one but Sawyer's stone giant sculpted at the Meshy scale
  with `mounts.py`'s Painter: the wolf and wild boar are the Orcs' wolf and war boar bare (`mounts.wolf`, `mounts.boar`;
  short tusks), the red deer a russet stag after the fey's, the shade stalker and blight hound bigger wolves (blue-black,
  ribbed and maned with pale lit eyes; black with lit violet veins, crystal spines and ember eyes), the giant spider
  hairy and banded with a pale cross and red lit eyes, the giant hornet banded black and amber with four veined wings,
  floating (`HoverImportedRig` keeps the empty space under it), the cave crawler pale and plated with lit eyes, the giant
  crab red and knobbly with its claws raised, the bog horror a heap of mud and violet slime with reeds and a lit green
  lure, the cave wyrm winding and crystal-crusted (lit), the blight brute and horror black-violet stone split by lit
  cracks with crystal shards and ember eyes (the horror's heart burning), and the dusk warden a husk of bark with lit
  cyan veins, a bone skull and ribs and a crown of antlers in violet leaves; `scripts/ui-restyle-monsters-screenshots.sh`
  stands them in a row.
  The monsters met most are now low-poly instead (`game/models/lowpoly`, designed with Meshy AI and run through
  `scripts/meshy-lowpoly.py` with `NOTEAM=1`, so a wild beast's red eyes are not taken for an owner's colour, and
  `WARM` to keep orange coats from reading red): the gnoll (cut into limbs, so its flail swings), wolf, wild boar, red
  deer, giant spider, giant hornet (made from its lowest point up and drawn 11 voxels over the ground, `Low(lift:)`),
  giant crab, cave crawler, bog horror, shade stalker, blight hound and blight brute.
  Every unit with no Meshy model is low-poly too, made from its voxels by `python3 scripts/voxel-lowpoly.py --all`
  (or `NAME ...`): the voxels smoothed a little (taken twice as fine for a model under 120 voxels, so faces keep their
  edges), their surface taken and cut down to about 4000 faceted triangles, painted from a palette of 16 of the model's
  own colours, the owner's magenta and the lit colours kept (each lit speck keeps at least its nearest triangle). The
  voxel copy (`game/models/lowpoly/NAME.vox.gz`) stays as it is, cut into limbs as before and drawn far away; `MODELS`
  in the script lists what each needs (lit colours, glowing boxes, triangles, smoothing). These are the
  city-states' centaurs, the caravan, pack pony and cart, the cave wyrm,
  blight horror, dusk warden, stone giant and the hydra (`scripts/restyle/boxmodels.py` reads its boxes out of
  `UnitModels.cs` into a voxel copy four times finer first). The werewolf is the low-poly gnoll made over by
  `scripts/restyle/werewolf.py` (a third as tall again, the flail gone, grey fur, a dark mane, lit silver eyes) and
  rigged as the gnoll is. Run `voxel-lowpoly.py` again whenever one of those voxel copies is made again.
  The low-poly goblins, ogres and kobolds are not made from those voxels: theirs were too blocky for `rig-lowpoly.py` to
  find arms on, so `scripts/restyle/reshape.py [NAMES]` makes them from the rigged Meshy Orcs and Reptilians instead
  (numpy and scipy). Every corner of the donor's meshes is moved by a smooth function of where it is, so the surface
  stays whole and the arms stay apart from the body: the head grown or shrunk about the neck, the legs shortened, the
  body broadened (an ogre's legs less, so his feet stay under him) and an ogre's belly pushed out. What the donor holds
  is kept, mirrored into the other hand as well, or taken away (the hole it leaves closed) and swapped for something
  new; ears, eyes, tusks, horns, a candle and a crystal, a bomb, a boulder and a sack of rocks are added as small closed
  shapes; skin and scales are repainted colour for colour; then both meshes and the voxel copy are written at the
  unit's height. The goblin cutthroat is the orc worker with his hatchet in both hands, the slinger the orc archer
  with a sling for a bow, the keg bomber the orc sapper with a lit bomb for a pick; the ogre brute and hurler are the
  orc worker made broad, tusked and sallow (the brute's hatchet a cleaver, the hurler a boulder and a sack of rocks);
  the kobold digger and spear are the lizardfolk sapper and scale guard made small, rust-scaled and horned (the
  digger's candle and crystal lit). Run `scripts/rig-lowpoly.py` on them afterwards, as on any remade model.
  The troll, the two merfolk and the pirate are made the same way (they were the last people in the block look, and
  stood stiff): the troll is the orc worker grown tall, long-legged and long-armed and bent forward from the hips (a
  shape's `lean`), grey-green, with a long drooping nose, a heavy brow over small pale lit eyes, wide ears, its
  topknot a tuft of moss, stones and moss on its back, the jerkin a hide wrap, the kilt kept in its owner's colour and
  a maul of stone on a pole in its fist (a shape's `weld` eases a lengthened arm in from the shoulder, so the skin
  there stays whole: torn, the model comes out hollow along the tear and the rig loses the arm); the merfolk are the
  Elves' worker cut flat under the belt (`Build.cut_off`) and set on a scaled fish tail that runs down, back along the
  ground and up into a fluke (`tube` along a `curve`), with sea-green skin, weed-dark hair, the long ears fins, a crest
  of fin spines, fins at the hips and the belt a sash in the owner's colour; the trident has a trident of bright steel,
  a shield of shell the rig takes for a shield and a cap of shell, the harpooner a barbed harpoon, a coil of line and a
  string of pearls; the pirate is the Settlers' foreman with shirt and waistcoat cut into bands (`cut_bands`) and
  striped red on white, a violet sash, a red headscarf knotted behind, an eyepatch, a gold earring and a cutlass. The
  merfolk have no legs, so they glide on the tail, which goes with the hips, and struck down they go over onto their
  side, where the tail lies along the ground (`OnATail` in `Sculpted.cs`, `RigDef.Tail`, `UnitRenderer.OnATail`: on
  its face or its back the tail would stand up in the air). Two things to know when adding to a body. A shape set
  against it should share no room with it: the models are filled with voxels by counting the skins a line crosses, and
  where two closed shapes overlap the count comes out even, which is hollow. And a pole that reaches over the head
  leans forward past the body's highest point (`pole_in_fist`): what stands over the head and behind its top the rig
  takes for something worn on the back, which stays with the body when the arm moves, so the head of an upright
  trident was left behind in the air on a thrust. `rig-lowpoly.py NAME --map=OUT.png` draws what the rig made of a
  model.
  The coven witch is made the same way (`reshape.py witch`, while Meshy has no credits): the Settlers' healer bent,
  thinned and greyed, her red robe a dark green dress under a patched violet shawl and hood (the owner's colour only on
  the hem), a tall black hat with a crooked tip, a hooked nose, and green witch-fire in her eyes and the lantern on her
  staff. Her rig has the `hat` hint, so the hat and the hood under it go with the head.
  The siege engines (every faction's catapult, battering ram and siege tower) are built beam by beam by
  `scripts/restyle/machines.py` (see "The siege engines" above); `scripts/restyle/siege.py` has the voxel timbers,
  wheels and iron the ships, the caravan and the cart are made of. Unlike the people they all keep their owner's colour: what
  is painted magenta (green 0, red equal to blue) is drawn in it (`TeamImportedRig`, which also drops the bob so they roll);
  `scripts/ui-restyle-siege-screenshots.sh` stands the engines between the worker and spearman.
  The last people in the block look are made the same way by `scripts/restyle/wildfolk.py [NAMES]`, which shares
  `reshape.py`'s tools: the warlord is the Settlers' breachmaster in black iron with a horned helm, lit eyes, a skull on
  his belt, a red cloak, a cleaver for the maul and his banner on a pole at his back; his marauders are the Orcs'
  wolfheart with an axe, the Settlers' spearman with a hide shield and a spiked club, the militia with a pike and the
  ranger with his bow, all in rust red with horns and war paint; the necromancer is the seer in tattered violet-black, a
  horned skull on the staff; his risen dead are the militia rotted, a sleeve gone, ribs and a shin bare, one eye lit;
  the skinchanger is the Elves' worker drawn out gaunt and grey with long fingers, the empty skin of the last worker it
  was hung down its back; the vaults' sentinel is the Dwarves' rune golem in black stone, old bronze and violet
  crystal; and the delver (Cave guides) is the archer hooded in slate with a lamp on the brow, a crystal-tipped staff
  for the bow and a coil of rope on the back. What hangs on a body there (`drape`, `sheet`) is a thin closed sheet laid
  just clear of it. The warlord's rig has the `behind` hint: what stands over the neck and well behind the middle of the
  back (his banner) goes with the back, not with the head. The dead do not march: `Shambling` in `Sculpted.cs`
  (`RigDef.Shambles`) gives the risen dead and the barrow wights a walk of their own (`Detail/DetailedUnits.Dead.cs`),
  one leg dragged behind, the body lurching over the other, the head lolling, the arms out or hanging; a haunted ruin's
  shade (`Motion.Drift`) leans the way it goes with its legs trailing. `scripts/ui-wildfolk-screenshots.sh` puts all
  ten through their motions and sets the dead on militia; `--lab=drift:barrow_wight` shows the shade.
  A colour washed over a unit (pale while molting, glowing or an illusion, green with the plague or acid, flushed red in a
  swarm's frenzy or a blood rage) is part of what it is drawn with (`Motion.Wash`, `DetailShader.Pale` and those after it),
  so it keeps its body and its motions; a haunted ruin's shade has a cold light of its own (`DetailShader.Ghostly`). Put to
  sleep, a unit drops where it stands, curls up on its side and breathes, and gets up the way it went (`Motion.Asleep`,
  `SleepSkel`, `UnitRenderer.Lying`; the dead of a barrow lie straight on their backs): `--lab=sleep:MODELS`. Scripted tests
  read `units_washed` and `units_lying_asleep`.
  The hauling beasts come from `scripts/restyle/haulers.py`: the caravan's grey-brown pack mule, the bay pack pony with its panniers of planks and stone, and
  the cream ox that draws the hauling cart (see "Carts and led beasts" above) are sculpted with the Painter like the deer (a tail is
  sculpted by `tail`, from inside the haunches out, so that it is one piece with the rump and not a loose
  piece hanging behind it). The beasts keep
  their owner's colour on saddlebags and saddle cloth, and the goods the mule and the pony carry are roped on their backs; `scripts/ui-restyle-haulers-screenshots.sh` stands
  them between the worker and spearman.
  The ships come from `scripts/restyle/ships.py`, sculpted a sixteenth of a block to the voxel (twice the Meshy step,
  so a ship stays light to draw) with the same Painter: planked hulls with strake seams, tarred below the water line and
  a wale in the owner's colour under the rail. The troop ship has a sterncastle with lit windows, a gilded figurehead,
  two masts with square sails (the main one badged), a crow's nest, shields along the bulwarks and an ensign; the
  fishing boat is an open boat with a patched lugsail, a fisherman in a yellow sou'wester, a net and a lantern; the
  schooner is a narrow two-masted clipper with raked gaff sails, a jib on a long bowsprit, a deck crossbow and cargo
  under a tarpaulin in the owner's colour; the bombard ship has an iron-banded hull with a ram, a two-storey
  sterncastle, one great badged sail and the bombard on its bed beside a pile of stone shot. `ShipImportedRig` loads
  them at twice the sculpt step (the boats drawn since are low-poly ones of the same lines, see "Ships that sail" above), the keel its `sink` voxels under the water line (`SINK` in the script) so the deck
  sits at `UnitModels.DeckHeight`, where those aboard stand (`DECK_AT`), and lights the lantern glass.
- **Castle** (`DetailedKeep`): `--keeps=N` puts N stone castles (curtain wall, round towers, gatehouse,
  keep, banners in your colour) on flat ground round the camera focus. They are scenery, not buildings of
  the rules: units walk through them. Past 60 m each is drawn with a mesh a quarter as fine
  (`--keep-lod=off` turns that off).
- The benchmark line adds `avg_tris`, `avg_draws`, `detailed_units`, `unit_draw_ms` (time to place every
  unit, plain and detailed, per frame), `fine_units` and the triangle counts of the detailed models (per
  level, finest first), so
  `RTS.exe -- --benchmark --units=2000 --detail=off` and the same with `--detail=on` (or `--keeps=30`)
  compare the cost on real hardware. Detailed units only show near the camera, so bring it in:
  `--player=1 --cam-distance=10 --cam-pitch=35` (Orcs, so the crowd has sculpted units), with
  `--detail=off`, `--detail-fine=off` and nothing, and `--golems=8`.

To open in the editor, open `game/project.godot` with Godot 4.7.2 (.NET edition).
