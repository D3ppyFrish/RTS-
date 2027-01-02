# Game rules

How each game system works, for players and for anyone changing the rules. Controls are in
[playing.md](playing.md); where each system lives in the code is in the map in `CLAUDE.md`.

## Economy

`src/Sim/Economy` holds the slice economy: food, wood, stone, iron ore, coal, iron ingots, crystal, gold, planks, cut stone and herbs, every
unit of it carried by a worker or held in a building. Mana, which spells cost, is the one exception: a
player's own pool, channelled from crystal at a shrine (see Crystal, shrines and mana below). A player's stock is what their storage buildings
(town hall and storehouses) hold, and costs are taken from the storage nearest the work.

- **Gathering** (`GatherCommand`): workers dig stone, ore and coal a block at a time, fell trees and
  pick berry bushes (5 food each) and herb plants (5 herbs each; see Herbs below). A felled tree topples over away from the worker (0.8 seconds) and
  lands as a line of tree rubble along the ground, one block for each block of its trunk (following
  steps of one up or drops of up to three down; logs with no room heap up over the stump). Its crown
  goes with it, and so do any leaves round it left resting on nothing but leaves (a neighbour's crown that
  touched it, once that tree is down too), so no leaves stay hanging in the air. The worker then clears the rubble, 2 wood a block, before felling the next tree, so a
  tree gives twice the wood its trunk did before (8 or 10 for most trees). Units walk over tree rubble
  at half speed, like other rubble, and any worker sent to it clears it as wood. Every kind of tree
  (broad-leaved trees, birches, pines, willows and giant mushrooms; not the dusk tree) is felled and cleared
  the same way, and a wood cutter moves on from one kind to the next. Pines stand two blocks taller, so
  they give more (12 to 16 wood); mushrooms are a block shorter. Generated maps grow every tree twice
  that size (`RegionGenerator.DefaultTreeScale`, `VoxelWorld.TreeScale`; `--trees=1` for the first
  size): each block a cube two across, a trunk two blocks square and twice as tall, on level ground,
  and forests' trees about one and a half times as far apart. Cutting any column of a big trunk fells the whole
  tree, which takes twice as long and lays a log for every two blocks of trunk: four times the wood of
  a first-size tree (32 to 40 for most), so wood comes in about as fast as with the first trees. They carry
  up to 5 goods to the nearest storage, then come back for more of the same nearby; a group spreads
  over a resource instead of crowding one block. A worker that cannot get to its block tries the next
  one nearby, and gives the job up after three in a row (stone at the bottom of a pit too deep to climb
  down into, say). Stone, iron ore and coal are only worked from a spot beside the block the worker can
  walk out of again once it is dug: never from on top of it, nor from down in a hole it could not climb
  out of. As the block is taken it checks again, since others may have dug nearby meanwhile: a block
  whose digging would leave it, or anyone standing close by, in a hole with no way out is left, and
  the worker moves on (#37).
- **Better tools: aimed felling and prospecting** (`FellCommand`, `ProspectCommand`, `felling` and `prospecting`
  tech effects, `EconomySystem.Tools.cs`, #146). Better tools no longer makes gathering faster: base gathering is a
  fifth quicker for everyone instead (a trunk block 0.85 seconds, stone 1.25, iron ore 1.65, crystal and gold 2.5;
  quarry rounds 10 seconds, mine rounds 12), so the economy keeps its pace. In its place it gives two tools.
  **Aimed felling:** a Settler militia (an Orc or Deepfolk worker, twice as slowly) is ordered to fell a tree the
  way the player drags. It walks round to the back of the tree, works at it 4 seconds (8 for an Orc or Deepfolk
  worker; twice that for a big tree) and brings it down that way, straight, never turning. Where it lands
  (its trunk's length plus two, the last three columns a column wider each side for the crown) every unit near
  the ground takes 60 damage, friend or foe, and each building there is hit once for 60, as by a blow. Its logs lie
  along the way it fell; where a gap or a stream of one or two columns lies in front of it, with level ground
  on the far side and logs enough to reach, the trunk lies across at the ground's level, resting on both
  sides, as a log bridge units walk over (it is tree rubble: half speed, and anyone clearing it for wood takes
  it away, the logs over the gap then falling in). Its wood is gathered where it fell, like any felled tree's.
  **Prospecting:** a Settler foreman or Master Builder (an Orc or Deepfolk worker, twice as slowly) is ordered to
  sound the ground at a spot. It walks there, works 8 seconds (16) and then every iron ore, coal, gold and crystal
  block within 12 columns, at any depth, is known to its player: the game draws it through the ground in its
  own colour until it is dug out, while you look into the ground (the height slice) or plan work in it (the dig,
  tunnel, sound the ground and cave-in tools, or a mine or quarry to place; drawn all the time, a town that sounded the
  ground a few times lay under a cloud of thousands of glowing cubes), and the ground round the spot comes out of the fog as seen. An alert says how
  many blocks were found. Other players learn nothing. Computer players (Easy and up) sound the ground once by
  each storage building of theirs (town hall and storehouses) once they have the tech, with the nearest unit
  that can. They fell trees onto their rivals too (Easy and up): when a unit of theirs that can fell stands within
  8 columns of a tree that would come down on at least two rival units they see (a rival building counting as
  one), and on nothing of their own nor of anyone they are not fighting, it brings the tree down that way, the
  one with the most under it first. One feller at a time; their army leaves it to the job until the tree is down.
- **Buildings** (`BuildCommand`, from `data/buildings.json`): town hall, storehouse, house, farm, barracks,
  smelter, quarry and mine. Farms and smelters need a tech first (see [Game data](../README.md#game-data)).
  A site needs fairly level ground (columns may differ by one block, which is levelled), a one-column
  gap from other buildings, and its cost; its voxel blocks go up layer by layer as workers build it (rubble lying where a block goes, such as a felled tree's logs, is cleared away for it).
- **Building upgrades** (`UpgradeCommand`, `"upgrade"` and `"speed"` in `data/buildings.json`, #47): a
  finished building is upgraded where it stands into a bigger one of its kind, for that building's cost and
  build time. A house (4 by 4, houses 5) becomes a large house (6 by 6, houses 12; 45 wood, 10 stone) and then a
  manor (8 by 8, houses 25; 60 wood, 60 stone, needs Masonry); a town hall (7 by 7, houses 25, twice as sturdy as other buildings) a great hall
  (9 by 9, houses 40, as sturdy, trains at 150%, sees 12; 150 wood, 150 stone), then a castle keep (11 by 11, stone,
  houses 60, trains at 200%, sees 15, three times as sturdy; 300 stone, 100 wood, 10 iron, needs Masonry) and last a
  **citadel** (13 by 13, houses 90, trains at 250%, sees 18, as sturdy as a keep; 250 stone, 120 cut stone from a
  mason's yard, 150 wood and 30 iron, 4 minutes of work, needs Masonry): a castle with a tower at each corner and
  a great tower through its roof, 23 levels to its top (see Towers of a building under Combat); a
  storehouse a warehouse (7 by 7, sturdier, and cannot be captured or burned; 50 wood, 40 stone); a barracks a
  great barracks (8 by 7, trains at 175%; 80 wood, 60 stone) and then a **fortress** (10 by 9, stone, trains at
  250%, three times as sturdy; 120 stone, 80 cut stone, 80 wood and 20 iron, needs Masonry), with a tower either
  side of its door; a smelter a foundry (5 by 5, smelts at 200%, two
  workers; 60 stone, 20 wood); and a farm a large farm (9 by 9, four farmers; 30 wood). A stone tower is raised
  into a great tower the same way, where it stands (see Towers under Walls). An upgrade trains what
  the building it came from trains. It grows from its middle, half the extra columns on each side (the odd
  one on the far side), so it needs room round it: the new footprint must be on the map, keep the one-column
  gap from other buildings and from city-states, and the new ground must be within a block of the
  building's level with nothing solid over it (the same as putting it down there). Rubble lying on the new ground
  does not count: it is cleared away as the building grows over it (issue #726: a road the enemy tore up beside a
  town hall left one block of stone rubble that kept the hall from growing for the rest of the match). It is paid for when it is
  ordered, and is builders' work; meanwhile the building works as it is, and nothing can be put on the ground
  it is to grow onto. Once the work is done, idle units on that ground are sent off it (it waits up to 10
  seconds for them), then the old building comes down and the new one stands whole on the levelled ground.
  A unit the new blocks go up round comes up on top of them, however high that is (`EconomySystem.LiftOnto`).
- **Plans** (`PlanCommand`, issue #92): a building marked out but not paid for or built, so it can be
  placed before the player can afford it. It needs the same ground and gap as a site (and the tech),
  keeps its footprint free of other buildings, and leaves the ground as it is. A `WorkCommand` on a plan
  starts it once the player can pay: the cost is taken, the ground levelled and it becomes a site the
  command's workers build (with none, automatic workers may take it on). Until then nothing works on it:
  automatic workers leave it alone, it gives no housing, sight or production, cannot be attacked or
  raided, and other players do not see it. `CancelPlanCommand` removes one.
- **Farms and the smelter** (`WorkCommand`): two farmers each bring 6 food every 15 seconds (5 before Crop rotation
  gave orchards in place of 2 more food a harvest, #148). The
  smelter's worker keeps it supplied with ore and coal from storage and carries its ingots back
  (2 ore + 1 coal = 1 iron in 10 seconds).
- **Workshops: sawmills and planks, mason's yards and cut stone** (`SawmillTests`, `MasonTests`; the design doc's
  Resources table: wood is processed into planks at a sawmill, and stone into cut stone at a mason): a workshop (kind
  `workshop` in `data/buildings.json`, with `takes`, `makes`, `makeTime` and `keep`) takes one worker (`WorkCommand`),
  who keeps it supplied with the good it takes from storage, a load at a time (up to 10 in it), and carries what it
  makes back to the nearest storage, as a smelter's worker does ore and iron. It works one into one every `makeTime`
  seconds (`StepWorkshop`), and its worker stops fetching while its player has `keep` or more of what it makes in
  storage (`WorkshopWants`), so a workshop left running does not use up all the town's wood or stone; it goes on once
  that is spent below it. Automatic workers keep a workshop while there is something for it in storage and what it
  makes is short. Nobody starts with planks or cut stone; test mode's goods cheat and `--goods` give them like any good.
  - A **sawmill** (4 by 4, planks on a stone footing under thatch, 40 wood and 10 stone, no tech) saws one wood into one
    plank every 3 seconds and keeps 100 planks (a siege workshop and a catapult). Planks (`Good.Planks`) are a good like any other: stored, carried,
    captured or burned with a storehouse. **Bridges** are laid with them, 2 planks a deck column (see Bridges under
    Combat), so a town that wants to cross a river needs a sawmill first.
  - A **mason's yard** (4 by 4, stone under a tiled roof, 30 wood and 20 stone, needs Masonry) cuts one stone into one
    cut stone every 4 seconds and keeps 150 (enough for a great work). Cut stone (`Good.CutStone`) is stored, carried,
    captured and burned like any good. **Stone towers** are built of it (60 cut stone and 20 wood) and so are the
    **great works** (150 of their 300 stone is cut stone), so a town that wants either needs a mason's yard first.
    Stone walls, facings and gates are still laid with plain stone.
  - Computer players build a mason's yard for their great work from Normal up (see Ascendancy and great works), and
    Hard for the stone towers it puts over its watchtowers (see Computer players). From Easy up they build a sawmill for the planks of a
    siege workshop and its catapults, a dock, or a bridge over the water on the way to the enemy (see Computer players). All numbers are first guesses for playtesting.
- **Crystal, shrines and mana** (`ManaTests`; the design doc's Resources table: crystal from the deep caverns,
  channelled into mana at a shrine): crystal grows on the cavern walls (`BlockType.Crystal`). Workers dig it like
  ore, 3 seconds a block, and carry it to storage as the good `Crystal` (rubble of it is stone). A **shrine**
  (kind `shrine` in `data/buildings.json`: 3 by 3, stone and roof tiles, 40 stone and 20 wood, needs Basic magic)
  takes one keeper (`WorkCommand`), who keeps it supplied with crystal from storage, a load (5) at a time, as a
  smelter's worker does ore. It channels each crystal into 10 mana for its owner, 4 seconds a crystal
  (`StepShrine`; `mana` and `channelTime` in the data). It upgrades to a **crystal sanctum** (5 by 5, 80 stone and
  30 wood) that takes two keepers and channels twice as fast. With no crystal to channel, a shrine **draws a little
  mana from the ground** on its own, keeper or not: 3 mana every 4 seconds (45 a minute, under a third of what crystal
  gives; the sanctum twice that; `draw` in the data), so a player who never finds crystal still has mana coming in for
  spells and their grand spell (issue #749). Mana (`PlayerEconomy.Mana`) is a number for the
  player, not a good: nobody carries it, it cannot be captured or burned, and every player starts with 50,
  enough for a spell or two before the first shrine. The Dwarves' and Clan Kage's town halls well up a little of it
  as well (see [The Dwarves](#the-dwarves) and [Clan Kage](#clan-kage)). The Fey build no shrine and dig no crystal for it: their fairy
  ring channels mana from the trees round it (see [The Fey](#the-fey)). Spells spend it (see Terrain magic). Automatic workers keep
  a shrine when there is crystal in storage, but do not dig crystal on their own: the caverns are dangerous, so
  sending workers there is the player's call. Test mode's goods cheat and `--goods` also give mana; both sides
  of a `--battle` have 500. From Easy up, computer players lay out one shrine by their town hall once they can build one
  (crystal or not: it draws from the ground until some comes home), and their automatic workers keep it; from Normal up their mages cast chasms and earth walls, and grow the woods back by their town (see Computer players). All numbers are
  first guesses for playtesting.
- **Gold** (`GoldTests`; the design doc's Resources table: gold from mountain and cavern veins, not processed, for
  hiring mercenaries): gold ore (`BlockType.GoldOre`, bright yellow seams) lies in **lodes in the hills**, four in
  each hill range (`RegionGenerator.GoldLodesPerHill`): a winding streak of rock some ten to twenty blocks long, a
  couple of blocks under the surface and showing on it where it runs close, never within 80 blocks (on a 512 map;
  120 on the default) of a start (`GoldKeepOff`). The walls of the hill caverns and the deep caves have specks of
  it too, 1.5% of their bare stone (`GoldWallPermille`). Workers dig it like ore, slowly (3 seconds a block), and
  carry it to storage as the good `Gold`; it falls like stone, and its rubble is stone rubble. Gold pays the
  city-states' mercenaries: the goblins' (a cutthroat 40 food and 10 gold, a slinger 40 food, 20 wood and 5 gold)
  and the ogres' (a brute 120 food and 25 gold, a hurler 120 food, 40 stone and 15 gold); the kobolds' still cost
  crystal. The goblins send their holder 10 gold a minute as tribute (see City-states), so holding the goblins pays
  for a blade now and then, and more takes digging. **Automatic workers** dig gold (wanted 1 part, like iron ore)
  only while their player holds a town whose mercenaries cost gold, and leave it otherwise; computer players
  get theirs the same way. The top bar shows it after crystal. All numbers are first guesses for playtesting.
- **Markets** (`MarketTests`; `ExchangeCommand`, kind `market` and `market` in `data/buildings.json`, `MarketDef`,
  `EconomySystem.Market.cs`): every faction builds one, no tech (80 wood, 30 stone, a 5×5 hall of stalls). Select a
  finished market of yours to buy or sell goods for gold, a **lot of 50** at a time (Shift+click for five), straight
  out of and into your storage nearest it: no worker walks anywhere. A lot of food or wood is 10 gold, stone, iron
  ore or coal 12, planks 20, cut stone 25 and iron 30; crystal and gold are not traded. Each of your goods has a
  **price level**, 100% to start and shared by all your markets: each lot you buy raises it 10 points (to 200%),
  each lot you sell lowers it 10 (to 50%), and every 15 seconds each level settles 10 points back toward 100%. A
  lot **sells for 70%** of its price, so trading back and forth only loses gold: a market turns what you have too
  much of into gold (for the city-states' mercenaries), and gold into what you lack, dearer the more you lean on
  it. A market still being built, or stalled by saboteurs, trades nothing. All numbers are first guesses for playtesting.
- **Computer players** (`src/Sim/AI/AiPlayer.Market.cs`, tests in `AiMarketTests`), from Easy up: once one has a
  finished barracks and three times a market's price in hand, it lays out one market by its town hall. With it
  finished, every 6 seconds it trades at most one lot. It **buys** a lot of the good it is shortest on (it keeps more
  of it in hand for something it is saving up for than it has, or its food is below 100) with gold it keeps for
  nothing else, while that good's price level is 150% or less. It **sells** a lot of a good it has 600 more of than it
  keeps in hand (the dearest such lot), while that good's level is 80% or more, and only when the gold does something:
  it is short on a good it lacks the gold to buy, it is short on gold, or the pile has grown 1,500 past what it keeps
  and lies idle. It never sells a good it is short on, and never trades a good back the other way within 90 seconds,
  so it does not buy and sell the same goods at a loss. Hard lays the market out like the rest of its town and trades
  only while its town is calm. Classic never does.
- **Market orders** (issue #433; `MarketOrderCommand`, `AutomationSystem.Market.cs`, `MarketOrderTests`): instead of
  clicking lot by lot, set standing orders on the market's panel: per good it trades, **buy below** a level and **sell
  above** one (0 is off for each; a sell level under the buy level is raised to it, so an order never buys back what it
  sold), and one **gold to keep** that buy orders never spend below. Orders are per player, shared by all their markets.
  Every 6 seconds, if you have a finished market not stalled by saboteurs (the one with the lowest id), automation trades
  there through the same command a click gives, at most one sale and then one purchase: it **sells** a lot of the good
  furthest over its sell level, while you would still keep at least that level after it and its price level is 80% or
  more; it **buys** a lot of the good furthest under its buy level, while its price level is 150% or less and the gold left
  after paying stays at or above the gold to keep. So orders lean on the market only gently: once a price nears its cap
  they trade about a lot a settling time (15 seconds). The panel's levels step through 50, 100, 200, 400 and 800 to buy,
  200, 400, 800, 1,500 and 3,000 to sell, and 50, 100, 200, 500 and 1,000 gold to keep. Computer players keep their own
  market play. All numbers are first guesses for playtesting.
- **Quarries and mines** (`WorkCommand`, kind `quarry` in `data/buildings.json`, #50): buildings workers work, like
  a farm, for goods that never run out, wherever they stand. A quarry (5 by 5, 60 wood) takes three workers, each
  bringing 5 stone every 10 seconds of work; a mine (5 by 5, 60 wood and 40 stone, needs Smelting) takes two, each
  round of 12 seconds giving 4 iron ore and then 2 coal, in turn, which is what a smelter uses. Each load goes to
  the nearest storage, like any gathered goods. Gathering techs make the rounds quicker (none in the game's data
  does any more: the tech rework, #150), and a worker's work speed counts. Automatic workers work one when the good it gives is the one the player needs most
  and it has a free place (a mine's ore and coal, like dug ore and coal, only once there is a smelter); otherwise
  they gather block by block as before.
- **Fishing huts** (kind `quarry` with `"shore": true` in `data/buildings.json`): a 4 by 4 hut of planks and thatch
  (40 wood, no tech) that must stand at the water's edge: a column right beside its footprint must have open water
  on top, at most 4 blocks below where the hut stands (water under ground, or far down a cliff, does not count).
  Elsewhere it does not fit (`PlaceResult.NoWater`; the ghost is red and says it must stand right beside water).
  Two workers fish there, each bringing 4 food every 15 seconds of work, like a quarry that gives food: it never runs
  out, gathering techs make the rounds quicker, and automatic workers fish there when food is the good needed most.
  It gives a town by a lake or the sea food before Farming, a little slower than a farm. Computer players build one too (see
  "Fishing" under computer players).
- **Forester's lodges** (kind `quarry` with `"plants"` in `data/buildings.json`; `EconomySystem.Forest.cs`): a 4 by 4
  lodge (30 wood, 10 stone, no tech) whose two foresters grow the woods back. Each round of 20 seconds of work plants a
  sapling, a single leaf block, on open grass or soil within 10 columns of the lodge: the free spot nearest to it,
  far enough from every building (3 columns) that the grown crown does not hang over it, clear of city-states, off
  hazards, with nobody standing there and no trunk or other sapling within 4 columns (twice that, and on the tree
  grid, where trees grow big). It takes the kind of the nearest
  tree round the lodge (a pine, a birch, otherwise broad-leaved). Two minutes later it grows into a full tree, once
  nobody stands on its trunk's columns, and wood cutters fell it like any other. A sapling dug up, built over or
  knocked off by a tree felled beside it is gone. When there is no room left the foresters wait and try again. The
  rounds give no goods, so automatic workers leave the lodge alone. Computer players put one up once the woods by
  their town are cut down (see "Foresters" under Winning and computer players).
- **Orchards** (Crop rotation; kind `orchard` in `data/buildings.json`; `EconomySystem.Orchards.cs`, `OrchardTests`, #148):
  Crop rotation no longer makes harvests richer (farms give 6 food a harvest for everyone instead of 5); it opens
  the orchard, a 6 by 6 field (30 wood, 15 seconds to build) planted with four fruit trees. Finished, it is
  saplings; 4 minutes later they have grown into a block of fruit trees (`BlockType.Orchard`): trunks at the foot,
  crowns three columns across filling the field from head height up, four levels high in all. A grown orchard
  bears a basket of 10 food every 30 seconds with nobody working it; up to 3 baskets wait there, and it bears no
  more until one is taken. Automatic workers (as farm work, when no farm has a free place) and carts (when no
  storage wants supply) carry the baskets to storage, one at a time; a worker sent there by right click does the
  same. Its trees are not solid: units walk through them at half pace, and find their way round an orchard when
  that is quicker (a step into its trees costs double, like rubble). But they are too thick to see or shoot
  through: an arrow or bolt cannot pass a tree block (`CombatSystem.ClearLine`), and under fog of war a unit or
  building sees only 2 columns into a grown orchard and nothing beyond it along that line (`VisionSystem`,
  `ScreenDepth`), unless it looks down from over the trees (a tower, a hill). So an orchard screens a flank or a
  line of archers, and slows an attack through it. It can be raided (`raidable`): enemies who burn it or take it
  cut it down instead; its baskets are lost and it grows again from saplings, giving nothing until then.
  Destroyed or demolished, its trees go with it. Computer players lay out an orchard near their town hall once
  they have Crop rotation, and a second once the first has grown.
- **Hunting** (kind `quarry` with `"hunts"` in `data/buildings.json`; `EconomySystem.Hunt.cs`, `HuntingTests`): herds of
  **red deer** (`deer` in `data/units.json`, with `game`) graze the grassland: one herd for every start, 48 to 88 blocks
  from it, and 3 more for each 512 by 512 blocks of map (`MonsterSystem.PlaceHerds`), each four deer that roam up to 28
  blocks from where they started and grow back by one a minute up to six. Deer belong to the wild side but never fight,
  and nobody goes after them on their own (an attack order still does; Orcs kill them rather than beating them). A
  **hunter's lodge** (4 by 4, 40 wood, no tech) takes two hunters. Each picks the deer nearest the lodge within 32 columns
  that no other hunter is after, stalks it to within 6 blocks, aims for a round of work (6 seconds, at its work speed
  and with its player's gathering techs), shoots it dead, walks to where it fell and carries its 25 food to the nearest
  storage, then sets out from the lodge again. Hunters leave the last two of a herd alone, so a herd worked by lodges
  only always grows back; soldiers sent at it can still kill it off, and a herd killed to the last is gone for good.
  With no deer in reach, hunters wait at the lodge. A herd gives roughly 25 food a minute for as long as it lasts, more
  while it is full. Automatic workers hunt there when food is the good needed most and the lodge has more than two deer
  in reach (with fewer they would only wait there, so they gather food some other way). Computer players (Easy and up) build a lodge
  by a herd too (see "Hunting deer" under computer players). All numbers are first guesses.
- **Population**: the town hall houses 25 (every town hall, including one built later) and each house 5; the town hall trains workers for 30 food
  and the barracks trains soldiers (`TrainCommand`) while there is room. A building that trains units can have a
  rally point (`RallyCommand`, snapped to ground a unit can stand on): each unit it trains walks there
  when it steps out, stopping within 1.5 blocks. Setting it on the building itself clears it, and a
  captured building loses it. Food is paid once, when a unit is trained: units eat nothing after that,
  and housing is the only cap on how many a player has (issue #21).
- **Roads** (`RoadCommand`, after the Roads tech): a line of road up to 64 blocks, 1 stone per block,
  laid at once on open ground. Units on a road move twice as fast, and paths prefer roads when they save time.
- **Carts** (`CartTests`; role `hauler` and `carry` in `data/units.json`; the design doc's logistics rule, "carts carry
  four times more"): a town hall trains a **cart**, an ox and a plank cart (20 food, 20 wood and 15 planks, so a sawmill
  first; 15 seconds; speed 3, a little slower than a worker, twice as fast on roads like anyone). It hauls goods between
  your storage on supply duty (see Supply rules under Automation), 20 a load where a worker carries 5, and does nothing
  else: it does not gather, build, work a farm or workshop, or fight. Right-click a storehouse or town hall of yours that
  has Keep stocked rules with carts selected to put them on duty there; one carrying something unloads there instead.
  A cart comes out automatic: once a second an idle one looks for storage short under its rules that your other
  storage can spare for, and takes the duty there (it counts towards the two on duty a building takes), and lets it go
  once there is nothing left to fetch. It brings no more than is missing, like a worker on duty. It takes a place in
  your housing, is not a worker (houses, farms and the governor count workers; making all your workers automatic
  leaves it as it is), and enemies kill it like a caravan. Matches do not start with carts; computer players train them once they have a sawmill and
  storehouses out by their work (see Carts under Computer players). All numbers are first guesses for playtesting.
- **Far sites and pack ponies** (`PonyTests`; `runs` and `carry` in `data/units.json`, `EconomySystem.Ponies.cs`; #149:
  the designer's "a fast-moving unit to move materials from storehouses to work sites and vice versa"): a building
  (not a wall or bridge stretch) whose nearest storage is more than 32 columns from its middle when it is started is a
  **far site**. It is paid for as ever, but its goods are set aside at storage and have to be carried out to it, and its
  work goes only as far as the share of its cost carried out so far (a house's 30 wood: 15 out, half the work). Its
  builders fetch what is missing themselves, a worker's load (5) at a time, from the storage nearest the site, and leave
  what they carried of their own there on the way. Storage built within 32 columns of it since brings its goods to hand
  at once. The site's panel says what is still to be carried out. The **Handcarts** tech (`carts`) no longer makes
  workers carry more: it lets the town hall train the **pack pony** (30 food, 10 wood, 12 seconds; speed 6 where a worker
  has 4 and a cart 3; 8 goods a run; 60 hit points). A pony comes out automatic and finds its work on its own, nearest
  first: the goods a far site still needs that nobody is bringing yet (it runs them out, again and again until none are
  left); with none, goods made at a workshop or smelter, fruit at an orchard, or stone, ore or food piled at a quarry,
  mine or fishing hut, to carry to the nearest storage, or what a workshop or smelter takes in (as its worker would,
  up to the same amounts), one pony to a building. While a player has a pony, quarry, mine and fishing hut workers put
  what each round gives on a pile at the building (up to 20) and start the next round, instead of walking it to
  storage. A sawmill with a pony and no worker still saws. Right-click a site, workshop, smelter, quarry, mine or
  orchard with ponies selected to send them there. A pony does not gather, build, take supply duty (the cart's work:
  it moves bulk between storehouses, the pony does the short, quick runs) or fight, and enemies kill it like a cart.
  All numbers are first guesses for playtesting.
- **Raids** (`CaptureCommand`, `BurnCommand`): units at an enemy storehouse capture it with its goods
  in 10 seconds or burn it and its goods in 5, unless one of the owner's units is within 8 blocks (and
  a soldier among them will fight the raiders). Held off like that, raiders who can fight do not wait at its
  wall: they attack the storehouse instead, as if sent at it (melee units strike it, ranged ones shoot it from
  range), and so do those ordered to raid one that is held off already; those who cannot fight wait. Computer players (Easy and up, `AI/AiPlayer.Raids.cs`) raid from
  their waves: a wave out against a rival that comes within 20 blocks of a rival storehouse it sees, with none of
  the owner's units it sees within 10 blocks of it, sends its 2 soldiers nearest to it (keeping at least 2 in the
  wave) to capture it if it holds 30 goods or more or stands nearer their own town hall than its owner's, and to
  burn it otherwise. The wave's orders leave the raiders alone until the storehouse is taken or burned, a rival
  soldier comes within 10 blocks of it, or 30 seconds pass; then they are the wave's again. One raid at a time.

### Town blueprints

Part of a town kept as a blueprint and laid down again in one click (`Blueprint`, `BlueprintCommand`,
`Economy/EconomySystem.Blueprints.cs`; game: `PlayerControl.Blueprints.cs`, `BlueprintPanel.cs`, `BlueprintBook.cs`).

- **What a blueprint is**: a name (up to 32 letters) and up to 160 buildings, each a building id and its corner, inside
  64 by 64 columns. Ready-made ones are data (`data/blueprints.json`, `BlueprintDef`): six for every faction (a walled
  gate, a watch corner, a cottage row, a farmstead, a barracks yard, a market square) and one for each faction (the
  Settlers' woodworks, the Orcs' beast yard, the Deepfolk's brood warren, the Elves' glade hamlet, the Dwarves' quarry
  works, the Reptilians' basking court, Clan Kage's hidden watch, the Fey's fairy circle, the Gravebound's crypt row).
- **Saving one** (`Blueprint.Of`): the player's finished buildings in a box. Each is kept as everyone's building it
  stands for: a faction's own building as the one it replaces, an upgraded building as its first tier (centred where
  the bigger one stood), so a blueprint saved by one faction works for every other. Wall facings, bridges, den
  buildings, totems and great works are left out. The player's blueprints are kept between matches on their PC.
- **Laying one out** (`LayOut`): the blueprint's middle goes on the column clicked, turned a quarter clockwise as many
  times as asked (`Blueprint.Turn`; the buildings themselves keep facing as they always do: only where they stand
  turns). Each building is the player's faction's own (a barrier the Elves' living wall, a barracks the Deepfolk's
  brood chamber) and stands at its own ground level, so a blueprint follows uneven ground. One that does not fit
  where it falls (the ground too steep, something in the way, too close to another building, no water beside a hut)
  is tried up to 2 columns off (not walls, gates and towers, which must keep their line); if it still does not fit it
  is left out, and the tool says which and why. A building not yet researched is planned all the same and waits for
  the research. Buildings of the blueprint keep the usual column apart, walls, gates and towers joined up tight.
- **Building it** (`StepBlueprints`, every half second): every building that fits is put down as a plan at once
  (marked out, not paid for: see Plans). The plans are started in a set order: storage first, then houses, farms and
  orchards, workshops and the rest, barracks, towers, gates, walls and lights last; nearest the player's town hall
  first among the same kind. A plan is started as soon as it can be paid for, and the order waits there for the goods:
  later ones are not started ahead of it. At most 2 buildings and 8 wall columns of one blueprint go up at once. The
  workers selected when it was laid build each one as it starts and go on to the next; automatic workers help as with
  any site. **Remove the blueprint's plans** on a plan of it takes away what is not yet started (`CancelBlueprintCommand`).
- **Governors** (`GovernorBlueprintsCommand`, `Automation/AutomationSystem.GovernorBlueprints.cs`): the player ticks
  which blueprints their town governors may build. When a governed town has nothing more pressing (no building it
  needs), its governor lays one of them: the one it has laid fewest times in that town, up to 2 each, once the first
  building of it can be paid for while keeping the goods held in reserve. It goes in the nearest spot round the
  hall, 10 to 24 columns out, where every building fits turned some way, clear of roads and of ground zoned to keep
  clear. The governor builds it to the end (keeping the reserve as it pays for each) before laying the next, and lays
  none with a building not yet researched. The report says "Building your blueprint ...".

## Town specialities

(`Economy/EconomySystem.Specialities.cs`, `SpecialityTests`.) A town grows good at what it actually does. A town is a
finished town hall and its owner's buildings within 48 columns of it (the nearer hall where two reach, as on the
empire panel). The work done at its buildings counts for the hall, in seconds: the time a smelter or workshop works
(**Forge**), a barracks, dock, siege workshop or brood chamber trains (**War**) or a shrine or fairy ring channels
(**Magic**); an eighth of each round of farm work and of each orchard basket (**Farm**, since a town has many
farmers); and ten seconds for each lot traded at a market (**Trade**).

- Every 10 seconds each hall looks at its counts. Once one kind has 600 seconds it is the town's speciality, rank 1;
  at 2400 seconds the town is renowned, rank 2. It keeps it until another kind has half again as much.
- Its buildings of that kind then work 20% faster (35% when renowned): smelters and workshops make, barracks train
  and shrines channel faster, a round of farm work takes less time, and a lot sold at its market brings that much
  more gold (never more than buying it back costs). Orchards count toward Farm but are not sped up.
- **A reason to raid**: every finished building of the town that is lost (burned, captured or knocked down; walls
  and bridges aside) takes 15% of all its counts, and with its hall knocked down the speciality is gone. A town that
  falls below 600 seconds loses its speciality. Its owner hears when a town earns, grows or loses one.
- **Governors** pick one on their own: a governor's aim is the town's speciality, else the work it has done most,
  else its focus's lean (Growth: Forge once you have a smelter, Farm before; Army and Defence: War); the hall's panel
  shows it. Once the town has earned its speciality and you have 12 workers, with nothing more pressing (no building,
  wall, upgrade or strengthening wanted) it grows it out of spare goods only (100 wood and 60 stone stay in hand, as
  for upgrades): up to 2 smelters (while 20 iron ore waits), 6 farms (while every farm place is worked), a market,
  2 barracks, or a shrine (while 10 crystal waits) in the town (`AutomationSystem.GovernorSpeciality.cs`).
- **Computer players** go for a rival's valuable town: a town hall with a speciality counts as a quarter nearer (two
  fifths when renowned) when they pick which hall a wave or raid goes for, so they will go a third further for one
  (two thirds for a renowned one). Their own towns earn specialities from the work they do like anyone's.
- The hall's panel says its speciality and how far along it is; any building getting the bonus says so; the empire
  panel names each town's speciality; and banners in the speciality's colour fly by the hall (two for a renowned
  town) with its sign on top (`game/scripts/SpecialityRenderer.cs`). Test mode's World page makes your towns
  renowned for any of them (`SandboxTechCommand` with `speciality-KIND`).

All the numbers are first guesses for playtesting.

## Moving

`src/Sim/Units/UnitMovement.cs` moves units along flow fields (`FlowField.cs`) over the walk graph
(`WalkGraph.cs`): a unit steps up one block and drops up to three, and wades water one block deep.

- **No way there** (#37): a unit sent somewhere it cannot walk to (a cliff top, across deep water, up a
  tree's crown, onto a roof) walks to the nearest place it can get to instead (nearest across, then in
  height), and stops there.
- **Climbing down**: a unit on top of a wall, gate or tower, or on the roof of any other building, sent
  somewhere it cannot walk to from up there, climbs down on the side nearest to where it is going.
- **Scrambling up** (#319): a unit sent somewhere it cannot walk to, standing on a ledge or in a hole it can walk
  to 1024 places from or fewer (a river bank's sandy strip under a bank two blocks high, the floor of a shallow
  pit), scrambles up a bank of natural ground two blocks high beside it (never a wall or a building's face, never
  on a diagonal, never three blocks: a chasm still holds whoever falls in) onto ground it can walk on from, and
  carries on. If the nearest such bank is not beside it, it walks to the bank's foot first and scrambles up when
  next sent on. A pit inside a pit (ground cratered twice on one spot: a pack of rockmaws bursting up together,
  catapult stones landing on each other) has no bank that leads straight out, the ledge above its floor being a
  hole itself: there the unit scrambles up onto the ledge that leads out in the fewest scrambles, three at most,
  and on from there the same way; a ledge that leads nowhere it leaves alone. Workers and sappers in a hole too
  deep for that dig out (below).
- **Going as near as it can**: sent somewhere it cannot get to (across deep water, up a cliff), a unit goes to the
  nearest place it can walk to, but never onto a ledge or into a hole it could not walk off again; it would rather
  stop short on the bank above. Every unit finds that place however far the way bends (#593; computer players' and
  the wild's units too since #599): the search for it heads for the goal first, round a ravine or a long ridge,
  rather than spreading out evenly round the unit and running out of room on its own side. A building's roof counts here too: a move order onto a building with no
  height given aims for its roof, which nobody can reach, so the unit goes to the ground beside it. The search does not
  go through a gate shut to the unit (someone else's, see "Walls and gates"), so a unit sent at a place inside an enemy's wall walks
  up to the wall rather than standing still (issue #614: it took a place inside, through their gate, as the nearest, and a
  computer player's wave of fifty stood at home for twelve minutes, sent at a walled town hall across the map).
- **Digging out** (#37): a worker or sapper sent somewhere from a pit, hole or cave it cannot walk out of
  (64 places to stand or fewer) digs a stair out instead (as a sapper tunnels, at its own digging pace),
  to the nearest ground outside, and stops once it can walk on. An automatic worker then takes up work
  again. Other units stay in the pit.
- **Formations** (a plain right-click on a group, `FormationMoveCommand`): every unit keeps its place
  relative to the formation's middle across open ground, at the pace of the slowest. A unit only keeps its
  place while that also takes it nearer along its own way (#37); where the straight way is blocked, the
  ground narrows (a gap, a corridor, a bridge) or the path turns sharply, it follows its own path at its own
  full speed instead and takes its place again once it can. Near the end it walks straight to its place if
  nothing is in the way, else to the middle first, and stops there if its place still cannot be reached.
  A formation gets anywhere about as soon as the same units sent with a plain move.
- **Wading**: a unit with its feet in water a block deep goes at 70% of its pace (`UnitMovement.WadePercent`),
  and the way it picks counts each step in water double, so it walks round a pool where that is not far. The
  Reptilians' amphibious units wade at their full pace (see [The Reptilians](#the-reptilians)); ships sail. How units are
  drawn wading and swimming is a look only (README, Wading and swimming).
- **Hazards** (#66, #78): a step onto ground that hurts or traps (poison bog, quicksand, beside lava, a sinkhole's crust)
  costs eight times plain ground, so a unit on a move order walks up to seven blocks out of its way for
  each such block it keeps off, and crosses when there is no other way.
- **Crowds**: units push each other apart, but a unit with no order is never pushed off a drop of more
  than a level, so a crowd does not shove an idle worker into the hole beside it.

## Ships and docks

`src/Sim/Units/BoatSystem.cs` (`BoatTests`; role `boat` and `seats` in `data/units.json`, the `dock` in
`data/buildings.json`; the harbor concept art). Every faction can build them.

- **The dock** (60 wood, 20 planks, no tech; 5 by 4): stands at the water's edge like a fishing hut (open water
  beside it, at most 4 blocks below), and builds **ships** (60 wood, 40 planks, 20 food, 30 seconds): 260 hit
  points, speed 5, 10 seats. A ship is launched onto the water column within 2 of the dock nearest its middle,
  and is a machine like the catapult (it never breaks and runs and does not bleed); its hull turns half of every
  arrow (`"cover": 50`). It does not fight. A ship trained with a rally point set on land sails to the shore
  there.
- **Sailing**: a ship floats on any column whose top block is water, on top of it, and goes from one to the next
  only at the same water level, never cutting a corner past land. So it sails the river and the sea, but a
  bridge (or a troll bridge), ice, a dam, a sandbar or land in the way stops it. It never goes onto land.
  `UnitMovement` leaves ships alone; they take the shortest way by water (straight steps 10, diagonal 14). Ships
  do not bump into each other.
- **Orders**: a right-click on water (any move order) sails there. A right-click on land sails to the nearest
  water within 8 columns of the click that has ground to put ashore on within 2 columns, and puts whoever is aboard
  ashore there; with nobody aboard it just goes there. Nothing happens if there is no such water by that land, or
  no way to it by water.
- **Boarding** (`BoardCommand`, a right-click on your ship with units selected): each unit walks to the ground
  beside the ship nearest it, and steps aboard once it is within 1.7 blocks of it or on that ground (and 3 levels). Ten fit; the
  rest stop. A ship out on the water, with no ground within 2 columns, cannot be boarded, nor can a rival's.
- **Aboard** (`UnitStore.Aboard`): a unit rides in its seat (two abreast along the deck), goes where the ship goes
  and takes no orders, jobs or automatic work until it is put ashore. It can be shot, and archers aboard shoot
  back from the deck. **Whoever is aboard a ship that is sunk goes down with it.**
- **Putting ashore** (`UnloadCommand`, the Put ashore button, or a right-click on land): everyone aboard steps off
  onto the ground within 2 columns of the ship, nearest first, a few to a column, and stands there.
- **Boarding actions** (`GrappleCommand`, a right-click on an enemy boat with your ships or schooners selected;
  `UnitJob.Grapple`, `BoatSystem.Grapple.cs`, `CombatSystem.Boarding.cs`, `GrappleTests`): a boat with seats closes on
  the enemy boat, following it, to the water 5 columns off its side nearer it, across the way it faces (else the other
  side, else as near it as it gets; it gives up after 30 stops short of it). Alongside (no more than 2 blocks before
  or behind it and 6 off its side, or within 2.5 blocks whichever way, and a level) it swings round to face the way the
  enemy faces, and throws its grapples: after
  2 seconds they hold, and from then on **the enemy boat is held fast** (it does not sail) while the grappler lies
  alongside. Then the **melee fighters** aboard the grappler (anyone who fights and is not ranged, a machine or a boat)
  **cross onto the enemy deck**, as many as it has seats (enemy boarders already there count); archers and the like stay
  and shoot from their own deck. On a deck that carries both sides each melee fighter strikes the nearest enemy on it
  whenever it is ready to strike, with its ordinary blows, wherever on the deck they stand (`CombatSystem.DeckFoe`); it
  never strikes faster than it would on land. A boat with boarders aboard and **none of its own crew left alive is
  taken**: it is the boarders' owner's, with whatever it carries (a schooner's cargo, a fishing boat's catch), and the
  boarders are its crew (alerts: "Your boarders took an enemy ship", "Your ship was taken by boarders"). A boat with no
  seats (a fishing boat, a bombard ship) has no deck to fight on: it **strikes its colours** as soon as the grapples
  hold, if the grappler has a melee fighter aboard; an empty grappler only holds it fast. Enemy boarders are never put
  ashore by the boat's owner, a grappling schooner does not shoot its crossbow while it hauls on the lines, and any
  order to the grappler casts the grapples off. In the game boarders **leap from rail to rail** on a high arc,
  one after another in a ragged rush rather than as one row (`UnitRenderer.Leap`, a look only). All numbers are first guesses.
  - **Pirates board too** (`PirateTests`, `MonsterSystem.Pirates.cs`): a pirate sloop going after a boat with a deck (a
    ship, a schooner) grapples it instead of shooting it when boarding wins (`BoatSystem.BoardingWins`: its raiders aboard
    have half again the crew's hit points, so an empty deck always), once a boat; a fishing boat it still sinks with its
    gun. Once its raiders have taken the prize they strip it (its goods into the sloop's hold as far as they fit, only more
    of the same good if the hold has some; the rest lost), come back aboard the sloop if it lies within 10 blocks, and
    scuttle it: whoever is still aboard goes down with it. A grapple that comes to nothing falls back on the gun.
  - **Repelling boarders** (`SeaWatchTests`, `BoatSystem.Grappling`): a warship on sea watch counts an enemy boat
    grappling (or closing to grapple) a boat of its side's as one hitting its charge: it goes for it first, even past an
    enemy fleet that outguns its side.
  - **Marines** (`AiShipTests`, `AI/AiPlayer.Marines.cs`): computer players from Normal up man their warships that are not
    bombard ships with **2 melee soldiers** each, so their sea watch boards what it can take and their decks are fought
    for: every 30 seconds while no ferry is under way, the empty cruiser nearest home in good repair (at least 65% of its
    hit points) and not fighting puts in by the dock, the 2 home soldiers nearest the dock (not heroes, colossi, riders or
    monsters, and only while 4 more stay home) walk aboard, and after up to 25 seconds it goes back on watch. Marines are
    left out of the home soldiers that waves and parties take.
- **The bombard ship** (`BombardShipTests`; `"sails": true` in `data/units.json`, `UnitDef.Sails`,
  `BoatSystem.Chase`): the dock also builds the **bombard ship** (60 planks, 60 wood, 20 iron, 40 food, 45
  seconds, needs Smelting), a siege engine of the siege role that sails like a ship, but only on the sea (deep-draft: see the two-tier navy below), and carries nobody (no seats:
  nobody boards it). It is slow (2.5 blocks a second, half the transport ship's pace) and has 240 hit points,
  armour 2 all over. Like the catapult it lobs (no clear line needed), has a blast (full damage to thick walls,
  toppling them) and dead ground (`minRange` 4: it cannot hit a unit nearer than that), and its shells blow
  **craters** (2 blocks, see Craters under Combat): a shell every 6 seconds out to 16 blocks for 35 crushing
  damage with a 1.5 block splash. Sent at a building or a unit on the shore, it sails to the nearest water within
  its range less a block (`BoatSystem.ReachOf`) by the shortest way by water and shells it from there; with no such
  water it gives up. Being a siege machine it takes double damage from cavalry and heavy infantry if they ever
  reach it, but its real bane is other siege: **siege attacks deal it twice their damage** (`"weakTo": { "siege":
  100 }`), so catapults on the shore and other bombard ships sink it quickly.
- **Fishing boats** (`FishingBoatTests`; `"catch"` and `"fishTime"` on a boat in `data/units.json`,
  `UnitDef.Catch`/`FishTicks`, `UnitJob.Fish`, `FishCommand`, `Economy/EconomySystem.Fishing.cs`): the dock also
  builds the **fishing boat** (40 wood, 20 planks, 20 seconds, no tech; 120 hit points, speed 4), a boat with no seats
  that fishes without a worker, the harbor moodboard's boats off the beach. Launched with no rally point set, it goes
  fishing at once from the dock that built it:
  - **Out**: it sails to its fishing ground, the **open water** nearest the dock by water (every column within 2 of
    it water at the same level, so never a narrow river or the shallows by the bank) within 40 columns of the water
    the dock launches onto by water, keeping 4 columns clear of the other fishing boats' grounds (anyone's) while
    there is such water.
  - **Fishing**: there it fishes for 20 seconds and takes aboard **12 food** (more while its owner holds the merfolk's
    cove, as for fishing huts).
  - **Home**: it sails back to the dock's launch water, and the catch goes into its owner's storage nearest the dock
    (counted as food gathered). Then out again, round and round.
  - With no open water in reach, no way there or home, or no storage, it waits 2 seconds and tries again. With its dock
    gone it fishes from its owner's nearest other dock it can sail to, or stops, keeping its catch aboard.
  - **Orders**: any move order stops it fishing. **Go fishing** (`FishCommand`, the Go fishing button) sends the
    selected fishing boats out again from their nearest dock (by water); right-clicking one of your docks with them
    selected fishes from that dock. Other units, and boats with no dock of theirs in reach, ignore it. It does not
    fight, and can be sunk; it is a machine like the ship.
- **The two-tier navy** (`NavyTests`): the generated map has sea all round the land (wide off the west and east coasts,
  narrower along the north and south edges, `RegionGenerator.NorthSouthSea`), the river runs into it at both ends, and a
  narrower **coast channel** runs from each coast in to the river (between the starts: halfway between the two starts
  nearest the middle of that coast, or 72 rows from a lone start toward the swamp), with a ford halfway along where it
  can be waded like the river's. The channels count as river.
  - **Deep-draft ships** (`"deep": true` in `data/units.json`, `UnitDef.Deep`, `BoatSystem.River`/`Floats`): the bombard
    ship never sails a river column (the river and the channels), so it goes the long way round the land by sea, and only
    a dock with sea (not river) within 2 columns builds one: a dock on the river refuses the order and takes nothing. It
    is drawn bigger than the other boats.
  - **Schooners** (`UnitDef.IsSchooner`: a boat with seats and a `"carry"`): the dock builds the **schooner** (40 wood,
    30 planks, 10 food, 25 seconds, no tech; 140 hit points, speed 7, 4 seats, a hold of 40 goods). It sails the river
    and the channels like any boat, so it crosses the land fast while the deep-draft ships go round.
    - **Shipping goods** (`ShipGoodsCommand`, a right-click on another of your docks; `UnitJob.Ship`,
      `Economy/EconomySystem.Shipping.cs`): it plies between its home dock (your dock nearest it by water when ordered,
      not the one clicked) and that dock. At each dock's launch water it puts what it carries into your storage nearest
      that dock, then takes aboard from that storage the good your storage nearest the other dock is shortest of under its
      supply rules (Keep stocked; less what other schooners are already bringing it), as much as can be spared up to its
      hold, and sails it over. With nothing to take it sails over empty if the far storage can spare something this one is
      short of, else waits 2 seconds and looks again. With either dock gone or out of reach it stops, keeping its cargo.
    - **Deck crossbow**: 8 piercing damage every 1.5 seconds out to 7 blocks; it fights like any soldier. Every boat (the
      ship, the fishing boat and the schooner) takes **double damage from boats** (`"weakTo": { "boat": 100 }`).
    - **Plunder at sea** (`CombatSystem.SeaPlunder.cs`): a boat sunk with goods aboard (a schooner's cargo, a fishing
      boat's catch) loses them, and an enemy schooner that sank it takes half of them into its hold, as much as fits (only
      more of the same good if it already carries one).
  - Computer players from Normal up build 2 schooners once they meet rivals at sea (see Fleet goals below). All numbers are first guesses.
- **Sea watch** (fleet automation; `SeaWatchTests`, `SeaWatchCommand`, `SeaDuty`, `Units/BoatSystem.Watch.cs`): a **warship** (a
  boat that fights: the schooner, the bombard ship, a taken pirate sloop) can be left to act on its own. Boats that do not
  fight ignore these orders.
  - **Turning it on**: the **Sea watch** button puts the selected warships on watch where they are (**station**); pressed
    again with all of them on watch, it turns it off. A **patrol order** (Alt+right-click) on the water puts a warship on a
    **sea patrol** from where it is to the water it floats on nearest the click (within 8 columns) and back; a **guard
    order** on one of your boats makes it that boat's **escort**. Any other order ends the watch (not a stance).
  - **Station** keeps the water where it was put on watch and goes back there with nothing to fight. **Patrol** sails back and
    forth between the two ends. **Escort** keeps within 3 columns of its charge (2 columns astern where it can), wherever it
    sails; with its charge sunk or taken it keeps station where it is.
  - **Threats**: twice a second it looks for **enemy boats it sees within 14 columns of its post** (its station, the patrol
    line with room for half its length, its charge) on water it floats on, pirate sloops too, and for **whoever hits it or
    its charge** within 22 columns of its post, and goes for the one that matters most: those hitting it or its charge count
    as four times nearer, a boat down to a third of its hit points as twice. It does not go looking for a fight with a fleet
    whose warships within 10 columns have **more than twice the hit points** of its own side's warships within 10 of it, but
    always answers whoever hits it or its charge. A chase that takes it (or its target) **more than 22 columns from its
    post** is given up: it goes back and leaves fights alone for 2 seconds.
  - **Pulling back**: down to **35% of its hit points** it breaks off, sails for its owner's nearest dock that mends it (the
    dock's yard, see Field repairs and yards) it can reach by water, and fights nothing on the way or while it lies there;
    once mended whole it goes back to its watch. With no such dock in reach (a taken pirate sloop has none) it fights on.
  - The unit panel says what it is doing ("sea watch: keeping station", "escorting a ship", "blockading", "raiding",
    "supporting an army", "pulling back to the dock", "being mended at the dock"). All numbers are first guesses.
- **Fleet goals and fleet tactics** (`FleetTests`, `Units/BoatSystem.Fleet.cs`; computer players: `AI/AiPlayer.SeaWatch.cs`):
  three more sea watch goals, each a button that starts a click tool, and how a warship on watch fights.
  - **Blockade** (click a harbour): it holds the water nearest the click (within 12 columns), goes after every enemy boat
    within **18 columns** of it (a station's reach is 14) and, with nothing afloat to fight, **shells the enemy docks** it
    sees there.
  - **Raid** (click the enemy shore): it sails to the water nearest the click and falls on the enemy **boats that do not
    fight** (fishing boats, transports; four times nearer) within 16 columns, then the buildings it can shoot from the water
    (not walls, gates, towers or lights). It **never seeks out a warship**, and once the enemy warships within 10 columns
    outweigh its side's it **runs for where it set out from** for 20 seconds, fighting nothing, then goes back.
  - **Support army** (click one of your armies, or near it): it keeps to the water nearest the army's main body (within 12
    columns) and shoots the enemies it sees within **12 columns of the army** that it can reach from the water, those
    attacking the army four times nearer. With the army gone it keeps station where it is.
  - A far target (more than 14 columns off) is sailed towards first and taken on once near.
  - **Focus fire**: an enemy its fleet mates (its side's warships within 10 columns) already shoot at counts as a third as
    far with one mate, a fifth with two; one shooting at something nobody else is on switches to a target its mates shoot,
    unless what it shoots at is hitting it.
  - **Broadsides**: a warship's shot at a unit **abeam** (60 to 120 degrees off its bow) deals **125%**. A warship on watch
    in reach and lying still turns to put its target (or the building it shells) abeam.
  - **Keeping at range**: one that outranges its foe by 3 or more stands off once the foe comes within 2 of its own reach,
    or once a grappler closes to board it, sailing back to its own range less one; a ship with a least range (the bombard
    ship) backs off from any enemy boat that fights inside it. One that can shoot inside a bombard ship's least range
    **closes in under its guns**.
  - **Boarding**: one with melee fighters aboard grapples the enemy boat it fights instead of shooting it when that wins:
    the boat has no deck (a fishing boat, a bombard ship strikes its colours), or its boarders' hit points are at least
    **150%** of the crew's; and no stronger enemy fleet lies round it. It tries each boat once.
  - **Computer players**: from Normal up, once they have met rivals at sea (seen a rival's dock or an enemy boat, pirates
    too, or lost a boat of their own; remembered for the rest of the match, `SeaFoes`), and while a treasure wreck is
    announced or on, their docks keep **2 schooners** (before fishing boats; Hard saves up for them, and none trains carts
    while it wants a schooner and has none, since both take the sawmill's planks). Their warships escort a ferry's lead
    ship while it crosses; otherwise, while a **treasure wreck** is announced or on (see World events), they all blockade
    the wreck, hauling its hoard while no enemy warship is near and fighting off those that come; otherwise **Hard
    blockades the rival dock** it knows nearest its own and the rest blockade the water off their own dock. Bombard ships at
    home and not out with a wave go on the same watch, and pull back to be mended on their own.
  - All numbers are first guesses for playtesting.
- **Computer players** (Easy and up) build docks, ferry waves across the water and send bombard ships out with them: see Ships under Computer players. Their docks also keep 2 fishing boats (`AiPlayer.FishingBoatsWanted`), which fish on their own. All numbers are first guesses.

## Combat

`src/Sim/Units/CombatSystem*.cs` runs the fighting each tick, after the economy.

- **Queued orders** (`QueueOrderCommand`, Shift+right click, `Units/OrderQueueSystem.cs`, issue #378): a move, an
  attack-move, or an attack on an enemy unit or building can go to the end of each unit's queue instead of
  replacing what it does. Each unit works through its own queue: once it has finished what it is doing (it has
  arrived, or what it attacked is gone), it starts the next queued order, before automation hands out jobs that
  tick; units that start the same queued order on the same tick start it together, and a move keeps the arrival
  room of the whole group it was queued for. A unit with nothing to do starts a queued order at once, and so does
  one on an order that never ends (a patrol, a guard order, exploring, patrolling an area) or on a job. An attack
  whose target is gone by its turn is skipped. A broken, penned or boarded unit keeps its queue until it can take
  orders again. Any other order clears the unit's queue (a plain move, stop, a job, a patrol, joining an army),
  but not one that only changes how it fights or what it is (stance, shield wall, a charge or forced march, a
  spell of its own, evolving, automation). Ships take plain orders only. Queues are kept by unit id, in order,
  and are part of the state hash.
- **What a unit goes after on its own**: a melee unit only enemies within 3 levels of it, a ranged one only within 12
  (`RangedSearchHeight`): a cave crawler in the deep caves far under an army's feet is no one's to chase. An enemy a
  unit chased and let go (it got out of the leash, or out of reach, say up a cliff) is that unit's spurned foe
  (`UnitStore.Spurned`): it does not pick that one again on its own, only answers it if it is hit by it, so an army
  no longer turns back and forth between such a foe and where it was going. Once it takes on another enemy it forgets
  the spurned one, which can be picked again later; but the first it gave up on as out of its reach stays let be
  until it lands a blow on any enemy (`Spurned2`), so it does not turn back and forth between two out of its reach
  either (two giant spiders in a cave under a hill). An attack order on one still stands.
- **Orders**: an attack order (`AttackCommand`, `AttackBuildingCommand`) sends units after their
  target wherever it goes; an attack-move (`AttackMoveCommand`) walks somewhere and fights what it meets
  on the way, then carries on; a plain move walks past enemies. A patrol (`PatrolCommand`) is an
  attack-move that never ends: each unit walks to the goal fighting what it meets, then back to where it
  stood when it was given the order, and so on, until it is given another order. A unit that stops to
  fight carries on to the same end afterwards. A walk that ends more than 2 columns past the arrival
  radius from its end counts as a miss, and two misses in a row end the patrol (there is no way between
  the ends); a goal less than 3 columns away is only an attack-move. Scouting (`CombatSystem.Scouting.cs`,
  issue #320) gives a scout (a pathfinder or any other combat unit on land) one of two standing orders.
  Exploring (`ExploreCommand`): it walks to the nearest point of an 8-column grid its player has never seen,
  turning off to the next as soon as it sees the one it heads for, until every point is seen; then the order
  ends. It never stops to fight, and keeps away from known danger: it never heads for a point within 12
  columns of an enemy soldier its player sees, the one that just hit it, an enemy tower on ground its
  player has seen, or the den of a lair of fighting monsters its player has found and not cleared, and every 8
  ticks on its way it turns off if danger has come that near its goal. Chased (hit, or an enemy that can fight
  is going for it within 8 columns), it runs 20 columns straight away from the chaser, looking again every 8
  ticks, and explores on once nothing chases it. With only
  dangerous ground left to see, it stands and looks again every 3 seconds. A point it ends its walk short of,
  still unseen, is given up for good, for its player. With the fog of war off there is nothing to explore.
  Patrolling an area (`PatrolAreaCommand`, two corners): it walks rounds of the area's corners and the middles
  of its sides, clockwise, starting at the point nearest it, fighting what it meets as on a patrol and then
  going back to the point it was heading for; three walks in a row that end short of a point pass it over.
  Any other order ends either. A guard order (`GuardCommand`) puts
  units in charge of one of their player's units or buildings: each keeps within 3 columns of it, walking
  after it when it moves (it looks every 8 ticks), and fights enemies within 8 columns of it, first whoever
  hits it; it lets an enemy go once that enemy is more than 12 columns from the charge, and walks back. A
  guard ignores enemies further from its charge even when it can see them. The order ends when the charge
  dies, burns, is captured or the unit is given another order. Soldiers standing still fight the
  nearest enemy they see and answer anyone who hits them; workers fight only when ordered to. A soldier
  on a raid that is attacked drops the raid and fights back.
- **Battle sense** (`CombatSystem.BattleSense.cs`, `BattleSenseTests`): a player's unit fighting on its own does not
  simply take the nearest enemy it sees. It weighs each by its squared distance times weights that multiply: an enemy
  it can hit from where it stands counts a quarter, one its role is strong against (the role table below) a half, one
  down to a third of its hit points or less a half (finish it off), one that cannot fight back (a worker, a caravan, a
  cart) three times, and one that has broken and runs four times (let it go); the lowest wins. So archers shoot the
  spearmen before the riders bearing down on them, riders go for the archers, and soldiers fight soldiers before
  workers. A unit chasing an enemy it cannot reach yet looks again a few times a second and turns on an enemy it can
  hit from where it stands, rather than walk past it. An attack order, a guard order and holding ground are left as
  they are, and wild monsters keep to the nearest. The weights are first guesses for playtesting.
- **Reading the fight** (`CombatSystem.Openings.cs`, `OpeningsTests`): a player's soldier fighting on its own (a
  computer player's too) goes for the enemy that has left itself open and keeps out of harm it can see coming.
  In battle sense an enemy that cannot fight back for a moment (staggered, knocked down, rooted, frozen, asleep, a
  boss cracked open, but not a boss winding up) or a melee enemy with a slow blow (1.5 seconds or slower) in the half
  second after it lands counts a half, and an enemy with no other unit of its side within 5 columns 0.7. A soldier
  already fighting an enemy that can fight back, with a helpless enemy within its reach (staggered, knocked down,
  rooted, frozen, asleep or a boss cracked open; not one only recovering from a blow), turns on that one (looked at a
  few times a second). A soldier in a fight standing where the ground hurts it (bog, quicksand, beside lava, beside a
  burning tree) steps to the nearest safe column within 3, the one nearest its foe, and fights on from there; a melee
  soldier whose foe stands in the same harm fights it there. Half a second before an enemy catapult, bombard or other
  splash shooter with 3 seconds or more between shots looses at a unit, the soldiers round its target that are not
  locked in a melee of their own step out of the splash (its target is struck all the same). A soldier on an attack
  order or a guard keeps to its target, and none steps out holding ground, on the hold stance, in a shield wall, on a
  wall or walking where it was sent, as with a boss's ring. The numbers are first guesses for playtesting.
- **Seeing it coming** (`CombatSystem.Dodge.cs`, `DodgeTests`): an alert soldier fighting on its own (in a fight or in
  an army, a computer player's too) dives out of harm it sees coming: an enemy faction power that strikes (not a banner or the
  forest) a second after it is called, if its side sees the spot; an enemy keg bomber within 3 columns of the building it runs
  at, the soldiers round the spot it will blow at diving clear of the blast; and an ooze closing in on, or about to strike
  again, a soldier small enough for it to swallow (that one dives back out of its reach, even from a melee). A soldier
  standing about is taken by surprise; one holding its ground, on the hold stance, in a shield wall, on a wall, at work,
  sent somewhere or locked in a melee of its own stays; one that cannot get clear before the harm lands at its pace stands
  and takes it; and after a dive it is 4 seconds before it dives out of these again. Every step out of harm (these, a
  boss's ring, a big shot's splash, boiling oil, a falling tower) is a dive: half a second at 160% of its pace, drawn as a
  forward roll the way it runs (`DetailedUnits.Dodge.cs`), a hop when seen from far off.
- **Skirmishing** (`CombatSystem.BattleSense.cs`, `StepBack`, `UnitStore.Kite`): a player's unit of the ranged role
  (archers, crossbowmen and the like; not casters, machines or ships) that has just shot an enemy unit, with a melee
  enemy within 3 columns that is no faster than it (its target, or the one that last hit it; not a worker), steps 4
  columns straight away from it while it readies the next shot, then shoots again, keeping its orders (an
  attack-move or patrol goes on afterwards). It does not step down or up more than a block, and does not skirmish
  on a wall or tower, holding its ground, guarding or in a shield wall. Riders are faster, so archers stand and shoot
  at them. The numbers are first guesses for playtesting.
- **Keeping the back line** (`CombatSystem.BackLine.cs`, `BackLineTests`): a player's soldiers fighting on their own keep
  their archers, casters and healers behind the fighting and look after them. A melee healer of the caster role (the
  healer and its faction forms; not the druid, who fights from range with its bolts) on its own, an attack-move or a patrol does not walk into a fight: it strikes only an enemy it can reach from
  where it stands, and stops where it is rather than chase. A few times a second, with nobody hurt within its healing
  reach, it walks to the most hurt ally it sees (a bleeding one first) and stands 3 columns behind it, on the side away
  from the enemy that ally fights (or the one that hit it), then heals it; an attack-move goes on once the fight is over.
  An attack order sends it in as before, and a guard order, holding its ground or a plain move are left as they are. A
  melee soldier weighing its targets (battle sense) counts an enemy attacking one of its side's archers, casters or
  healers at half its distance, so it peels attackers off them. A skirmisher stepping back (above) steps 2 columns behind
  the nearest melee soldier of its side within 6 columns that stands no further from the enemy than it does, so the
  enemy has to go through the line to follow it; with none it steps straight away as before. The numbers are first
  guesses for playtesting.
- **Fighting as a group** (`CombatSystem.Tactics.cs`, `TacticsTests`): a player's soldiers fighting on their own work
  together. **Focus fire**: a ranged unit (not a machine or a ship) weighing its targets (battle sense) counts an enemy
  that another ranged unit of its side was already shooting as the tick began at half its distance, so archers bring
  one enemy down at a time instead of spreading their arrows. **Flanking**: a melee unit of the cavalry role counts the
  enemy's archers, casters and healers at half their distance on top of what its role is strong against, and riding at
  one more than 4 columns off with an enemy melee soldier standing within 2 columns of the straight way, it rides
  round that soldier, 4 columns out to the side of the way it does not stand on, then straight at its target once past.
  Riding at the back line it does not turn on the soldiers it passes (an enemy archer, caster or healer it can hit
  still turns it). The numbers are first guesses for playtesting.
- **Cavalry charges** (`CombatSystem.Charges.cs`, `ChargeTests`; no tech, every faction): a melee rider (the cavalry
  role, not a tusker, whose gore run is its own) builds up a **run** as it rides, a column for every column it covers up
  to 24, and loses it when it stands. Riding at a foe it means to strike, it **gallops**: up to 30% faster, at full pace
  once the run is 6 columns. Its first blow after a run of 6 or more is a **charge**: 75% harder, the struck **knocked
  down** for 0.75 seconds (it neither walks nor strikes, and loses 15 morale), and up to 2 more foes within 1.5 columns of
  it **bowled over**, each dealt 40% of the blow and down for half a second. Riders, heroes, bosses, monsters' big beasts
  and machines keep their feet, and a boss takes a charge as an ordinary blow; a treant, a tree, is neither knocked down nor frightened by one. **Braced spears stop it**: a charge checked on a spear (see the spear check below), on the
  front of a shield wall or on a foe with a standing spearman of its side within 2 columns lands as an ordinary blow,
  with no knock-down. **Riders pick their moment**: a rider fighting on its own weighs a target with braced spears, a
  shield wall or a standing spearman beside it three times as far, an enemy wavering (under 50 morale) or already
  fighting another of its side as nearer, so it goes for the flanks, the archers and the shaken. **Wheeling out**: after
  2 blows locked in a melee with a foe that is not nearly dead, a rider fighting on its own (not on an attack order,
  guarding or holding its ground) rides 10 columns straight away from it and turns to charge again, its run built on
  the way out. The numbers are first guesses for playtesting.
- **Combo moves** (`CombatSystem.Combos.cs`, `ComboTests`; no tech, every faction): a player's soldiers of different kinds
  team up by themselves when the fight suits (a computer player's too; wild monsters do not, but can be set up), so a
  mixed army does more than the sum of its parts:
  - *Shield cover*: an archer (any unit of the ranged role, on the ground) that an enemy shooter is aiming at is covered by
    the nearest free foot soldier of its side (line or heavy infantry within 6 columns, fighting on its own or on an
    attack-move or patrol, not locked in a melee, not holding its ground). It walks to 1.5 columns from the archer towards
    the shooter and stands there, shield up, facing it. A shot (not a splash, not a lob) from that side that passes it is
    caught by it instead of the archer, and deals it half. The cover holds 3 seconds after the archer was last aimed at,
    and ends at once if a foe comes within its reach (it fights), then it waits 2 seconds before covering again.
  - *Spear check and counter-charge*: a rider's first blow in a charge (it had not struck for 2 seconds) on a standing
    spearman (line infantry not walking or chasing, not in a shield wall, which repels as ever) deals half and leaves the
    rider **reeling**. Up to 3 free soldiers of the spearman's side go for the rider: riders within 12 columns first, then
    other melee within 6. A spearman left to itself **stands to the charge**: when the foe it is going for is a rider
    coming at it (the rider's own target, its blow still a charge, able to be set up) within 5 columns, it stops and
    lets the rider come, so the charge lands on a standing spear. One sent at that rider by name runs on, and a
    horse archer, a wild beast or a rider going for somebody else is no charge to stand to.
  - *Pincer*: a melee blow from behind on a foe locked in a fight with a soldier of the striker's side of another role
    (a rider and a spearman, say; two of a kind make no pincer) deals 150% and leaves it reeling.
  - *Finisher*: a reeling unit can neither walk nor strike for a second (battle sense counts it helpless, so soldiers in
    reach turn on it), and the next blow or shot on it from another unit of the setter's side deals double and ends it.
    A unit can be set up again only 6 seconds later. Heroes, colossi, bosses, duelists, machines, ships and illusions are
    never set up.
  - Each combo has a look, a word and a sound of its own (`CombatRenderer.Teamwork.cs`, looks only):
    - a cover stands behind the bow of a shield of light drawn on the ground towards the shooter, a thread of light
      back to its archer and a small shield over the archer's head; a shot it catches rings off a big shield of light
      that swells and fades, with ripples, sparks and the arrow's splinters ("Covered!", a whistle and a clang);
    - a spearman standing to a charge has a hedge of points of light set in the ground towards the rider behind a bow
      of gold, tighter and brighter as the rider closes;
    - a spear checking a charge bursts into an eight-pointed star, cracks run out through the ground and the rider is
      thrown back off the point ("Checked!", the shaft's crack and a thump); a ring sight closes on whoever reels,
      with gold stars going round its head;
    - the counter-charge is a line of gold arrowheads flowing from each soldier who goes in to the reeling rider, the
      wind streaming off them as they run ("Counter-charge!" once for each rider, and a short horn call);
    - a pincer is two jaws of light snapping shut on the foe from the two soldiers' sides, and shoves it ("Pincer!",
      two rings of steel);
    - a finisher is drawn by who lands it: two crossed cuts from a foot soldier ("Finisher!"), a lance of light run
      through the foe from a rider ("Run through!"), the ring sight snapping shut on an archer's shot ("Bullseye!"), a
      star of arcane light from a caster. The struck is thrown back; one it kills ("Finished!", "Ridden down!",
      "Blasted!") is thrown clear of the fight under a pillar of red-gold light. Finishers by one side close together
      within 8 seconds count up ("Finisher x2!", "x3!"), the word growing and turning gold.

    The unit panel says "reeling, wide open to a finisher", "standing cover for an archer" and "standing to take a
    charge on its spear". Normal and
    Hard computer players train the other half of a pair: foot soldiers count 150% at the barracks while they have fewer
    than their archers, riders while they have fewer than a third of their spearmen. The numbers are first guesses.
    `shield_covers`, `spear_checks`, `counter_charges`, `pincers`, `combo_finishers`, `reeling`, `standing_cover`,
    `standing_to_charge`,
    `team_drawn`, `finisher_run`, `team_knocks`, `team_flung` in `print`; `untilteam KIND [N]` in `InputScript.cs`
    (cover, check, charge, pincer, finisher, kill); `scripts/ui-teamwork-screenshots.sh`; the match runner's
    `--standings` ends with how often each was made in the match.

    A match can be played without combo moves (`CombatSystem.Teamwork`, set before the first tick; the match runner's
    `--no-combos` with `--ai`): nobody covers, stands to a charge, checks, pincers or finishes, computer players train
    as they did without them, and the match plays as it did before there were any. Its log says so (`no-combos 1`,
    `CommandLog.NoCombos`), so it replays the same anywhere. The game and every other script leave them on;
    CI's AI matches (`scripts/ai-matches.sh`) are played without them, see [Winning and computer players](#winning-and-computer-players).
- **Patching up the wounded** (`CombatSystem.PatchUp.cs`, `PatchUpTests`): a player's melee soldier (not an archer,
  caster, healer, machine, ship or worker) fighting on its own, an attack-move or a patrol, down to a third of its hit
  points with a healer of its side in sight, pulls back: it walks to 2 columns behind the nearest such healer, on the
  side away from the enemy that hurt it. By the healer it does not chase anyone but still strikes an enemy in reach,
  and follows the healer if it moves off. Back at 90% of its hit points it fights on as before; with no healer left in
  sight it fights on as it is. Holding its ground (the hold stance, a shield wall, up on a wall) it stays, and any
  order the player gives ends it at once. An army's soldiers do the same in place of the walk home (see Armies).
- **Damage**: each unit's damage, attack time, range, sight and splash are in `data/units.json`. The role
  table in `data/roles.json` (from the design doc) doubles an attack on a role it is strong against: line
  infantry beats cavalry, ranged beats line infantry and workers, cavalry beats ranged units and casters,
  and every combat role beats sappers and workers. All of a tick's hits land together, so neither side
  strikes first, and units do not waste blows on an enemy that is already dying.
- **Shield wall** (`ShieldWallCommand`, Ctrl+V or the Shield wall button; `CombatSystem.ShieldWall.cs`, `ShieldWallTests`;
  issue #145): the Settlers' **Drilled ranks** (a `shield_wall` effect in `data/techs.json`) lets their line infantry
  lock shields. A unit in the wall faces one way, fixed when it raises it (the way it faced: its target, its
  formation or where it was walking; else the nearest enemy it sees), cannot walk and is not shoved, and fights only
  what comes within its reach. Shots from the front half deal a quarter of their damage; from the sides or the back
  they deal it all, but a side another unit of the same wall stands beside (within 1.5 blocks) counts as front, so a
  line is far stronger than a lone unit. Spells and siege engines are not stopped. A rider striking the wall's front
  deals a quarter of its blow, takes its whole blow back itself and stands stopped dead for 2 seconds; a rider
  striking the back hits as hard as ever. Any order to go somewhere or fight lowers the wall, and the unit takes a
  second to lower it before it walks; a unit that routs or boards a ship drops it at once. The numbers are
  `shieldWall` in `data/roles.json`, first guesses for playtesting.
- **Molting** (`MoltCommand`, Ctrl+M or the Molt button; `CombatSystem.Molt.cs`, `MoltTests`; issue #153): the
  Deepfolk's **Molting** (`deep_chitin`, `molt` effects in `data/techs.json`) lets their skitterlings, spitters and
  burrowers shed their shells when badly hurt (a quarter of their hit points or less). A molting unit stops where it
  stands, drops whatever it was doing and does not fight; over 15 seconds it heals back to full, a little each tick,
  and orders given meanwhile wait until it is done. Then it is soft for 30 seconds. While molting and soft it has no
  armour, every hit on it deals half as much again, and (soft) it walks at 60% of its speed; it is drawn heaving
  itself out of its old shell, which stays behind, and pale until its new one hardens. A hurt unit that can molt, standing idle and out of the fight for the recovery delay (10
  seconds), molts by itself. A swarm that can pull back and cover its molting units can turn a near loss into a second
  wave. The numbers are `molt` in `data/roles.json`, first guesses for playtesting. Computer players at every level
  take a badly hurt unit that can molt out of their army: with a rival soldier they see within 10 columns of it they
  walk it home to their town hall, and with none that close it molts; it rejoins the army once it has molted and
  hardened again.
- **Siege workshops and catapults** (`SiegeTests`; the design doc's siege role, "break walls at range", and its
  Resources table: planks and iron for siege): a **siege workshop** (kind `barracks` in `data/buildings.json`, 6 by 6,
  planks under thatch, 40 wood, 40 planks and 20 stone, needs Smelting, every faction) trains the **catapult** (60
  planks, 10 iron and 40 food, 40 seconds), the first siege engine. It is slow (2 blocks a second), throws a stone every
  5 seconds out to 15 blocks for 30 crushing damage with a 1.5 block splash, and as a siege engine with a blast (see
  Thick walls below) it deals full damage to every building, thick stone walls and towers included, from beyond the
  reach of the archers on them. Three things set it apart, all in the data:
  - **Dead ground** (`minRange`, 5 blocks; `CombatSystem.TooClose`): it cannot hit an enemy unit nearer than that. It
    never picks one as a target, drops one that walks in close (even one it was ordered to attack), and shoots past it
    at enemies further off. Buildings are hit at any distance. Riders that reach a catapult are safe from it, so it
    needs soldiers between it and the enemy.
  - **Lobbed shots** (`lobs`): its stones go up in a high arc, so it needs no clear line: it hits what stands behind a
    wall or a hill, where arrows cannot reach.
  - **A machine** (`machine`): it never breaks and runs however low its morale falls, and it does not bleed.
  - **Craters** (`crater`, 2 blocks, the catapult and the bombard ship; `CombatSystem.Crater`, `CraterTests`): where a stone lands, on a unit, beside
    it on a miss, or at the foot of the building it hits on the catapult's side, it blows a bowl in the open ground
    reaching 2 blocks round: two blocks deep in the middle, one at the edge. The earth is thrown onto the rim as
    rubble, a block to a column while it lasts, so a crater is a pit with a rough lip that units walk round or
    through slowly, and whoever stood there drops into it. Only natural ground open to the sky is dug (grass, soil,
    sand, mud, stone and rubble): a building's blocks, ground under water, a roof, a tree or bedrock are left
    alone, and a stone landing underground or on a roof leaves no crater; nor is the ground under a building's
    footprint dug, so a crater never undermines it. Stones at a building land up to two columns either way of
    the aim at its foot, so a bombardment pocks the ground along it. Stones that keep landing in the same place
    dig the crater deeper. A unit down in a crater is hidden from direct shots (arrows need a clear line), but
    not from lobbed stones.
  Siege is weak against cavalry and heavy infantry (`data/roles.json`). Computer players from Easy up build them (see
  Computer players). All numbers are first guesses for playtesting.
- **Battering rams** (`RamTests`; the design doc's siege role, "break walls", and the siege concept art's covered ram
  at the gate): the siege workshop also builds the **battering ram** (40 planks, 40 wood, 10 iron and 30 food, 30
  seconds, needs Smelting like the workshop, every faction), an iron-headed log slung under a roof of hides on wheels.
  It is slow (2 blocks a second) and tough (300 hit points, armour 5 all over), and under its roof arrows and other
  ranged piercing shots deal three quarters less (`cover`: 75, `CombatSystem.Damage`), so three archers shooting for
  20 seconds leave it with most of its strength, where they badly hurt a catapult. Blows, stones and spells land as
  usual. It is a machine like the catapult (it never breaks and runs, and does not bleed), and two more
  rules, both in the data, make it a ram:
  - **Buildings only** (`ram`; `CombatSystem.FindTarget`, `Apply(AttackCommand)`): it never attacks a unit, on its
    own or when ordered to (an order to attack one is ignored), and an attack-move walks it past enemies. Right-click
    an enemy building to send it, and a wall in its way is broken first (see Breaching below).
  - **At the foot of the wall**: every 3 seconds it strikes for 15 crushing damage, full damage on thick walls and
    gates as a siege engine, and its blow knocks out a column's bottom block as a sapper's does, so the whole column
    comes down at once. Its blows on a **gate** deal twice that (`gates`: 200, `CombatSystem.BuildingDamage`), so one
    ram breaks a stone gate far sooner than the wall beside it, and many times faster than four spearmen.
  Riders and heavy infantry (siege is weak against both) make short work of it, so it needs soldiers with it.
  Computer players from Easy up build rams once they know of an enemy wall or gate (see Computer players). All
  numbers are first guesses for playtesting.
- **Terrain**: ranged units (range over 2) need a clear line to their target (leaves do not block it), and
  two or more levels above it they reach and see 25% further. Height also changes where hits land (see
  armour below): arrows from the high ground and blows from above find more heads, blows struck uphill
  more legs.
  A rider (the cavalry role, not a flyer) on rough ground strikes at 75% (`RoughPercent`, `CombatSystem.RoughGround.cs`):
  with its feet in water, or on the swamp's mud, bog or quicksand. Spearmen and archers can stand in the bog against riders.
  (Not the woods: Hard's riders fight through forests so often that it slowed its wars past the 40-minute AI check.)
- **Armour and hit locations** (issue #71, `src/Sim/Units/Body.cs`): every hit lands on a part of the
  body, picked with a deterministic roll (match seed, tick, attacker and target). A humanoid is hit on the
  head 10% of the time, the torso 50%, the arms 20% and the legs 20%; a beast (`"body": "beast"`, such as
  the wolf) on the head 15%, the body 60% and the legs 25%. A ranged shot from two or more levels above, or
  a melee blow from a level above, moves 10 points from the legs to the head; a melee blow uphill moves 20
  points to the legs (the head's first, then the torso's). The part multiplies the damage: head 150%,
  torso 100%, legs 85% (a beast's 70%), arms 70%. Then the target's armour on that part (`"armor"` in
  `data/units.json`, per part) takes points off, by the attack's kind (`"attack"`): slash (swords, axes,
  claws) is stopped by one and a half times the armour, pierce (spears, arrows, lances) by the armour,
  crush (hammers, clubs, stones, blasts) by half of it. A hit always does at least a quarter of what it
  would do with no armour, and at least 1. A unit can carry armour of its own on
  top of its type's (`UnitStore.ExtraArmour`, for pieces found later); it keeps it when it evolves.
- **Shields** (`"shield"`, a percent chance): a shield stops a whole hit from in front of its bearer
  (within a quarter turn of the way it faces: towards its target, the way its formation faces, or where it
  walks; a unit standing idle turns to whoever hits it). Hits from the side or behind and blasts' splash
  are never stopped, so flanking a shield wall pays. The knight carries one (30%).
- **Wounds**: each hit's damage after armour is kept as a wound on its part (`UnitStore.Wounds`, at most
  255 a part), and slash and pierce wounds bleed (`UnitStore.Bleeding`, one bit a part; crush does not).
  Healing, from healers or over time, mends the worst wound first with the hit points it gives back, and
  a part mended whole stops bleeding; a unit back at full health has no wounds. Experience for damage
  counts the damage after armour.
  The unit panel draws the selected unit's body, shaded by its wounds, with each part's armour and wound.
- **Bleeding** (issue #72): a slash or pierce wound bleeds away 40% of the hit's damage again
  (`UnitStore.BleedLeft`, per part), a hit point a second per bleeding wound and a point more for every
  20 it has left, then clots. Bleeding lands with the tick's blows but does not count as being in the
  fight, so a bleeding unit still starts to heal on its own after 10 quiet seconds. It can kill (decided
  by the designer, 14 Nov: "Yes, wounds clot with rest"); the unit whose blow last cut it (`UnitStore.Cutter`)
  gets the kill and the experience for the blood. Three ways to stop it sooner: a healer (the battle
  priest) stems all of a unit's bleeding at once when it heals it, and goes to a bleeding ally before any
  that is only hurt; a unit healing at home (out of the fight 10 seconds, near its own town hall or house)
  has its wounds bound at once (a field hospital counts as home); with Field dressings a unit 3 seconds out of the fight binds its own (see Field medicine below); and otherwise it just has to clot. A **grievous wound**
  (`CombatSystem.OpenGrievousWound`, for amputations in #73; the designer, 14 Nov: "grievous wounds like
  amputations will kill a unit likely before it clots as long as they don't receive treatment") bleeds 4
  hit points a second and never clots: only a healer, getting home or Field dressings stops it. Units whose type has
  `"bleeds": false` never bleed. A beaten monster's wounds are bound so it lives to be tamed. The numbers
  are `"bleeding"` in `data/roles.json` (`"kills": false` makes bleeding stop at 1 hit point).
- **Blood on the ground** (`World/BloodSystem.cs`): a bleeding unit drips on the top block of the column it
  stands on every quarter second and leaves more where it loses hit points, a blow that draws blood
  splashes it, and a death leaves a pool, so a wounded unit leaves a trail and a battle a stained field.
  Each column holds one stain (up to 255 blood) with an age; it is gone after a day of game time (20
  minutes, `"bloodDays"`), three times sooner in rain and six times in a storm, and fresh blood on it makes
  it younger. Digging out or changing the stained block, or water (or anything) over it, takes it away, and
  blood never falls on water. At most 8,192 stains: when full, the faintest eighth (amount by time left)
  goes. Blood is game state, in the state hash. The game draws it as splats on the block tops, darker and
  wider for more blood, drying brown and fading as it ages, and a bleeding unit with a wet patch and
  falling drops; there is no setting to turn it off (the designer, 14 Nov).
- **Cleaning blood** (`CleanCommand`, `EconomySystem.Clean.cs`; asked for by the designer, 14 Nov): workers sent
  to blood (right click on it) scrub the nearest stain within 8 columns of that spot that no other cleaner
  has, a second plus a tick per blood in it (at their work speed), and move on until none is left there. A
  clean town gives wolves no trail to follow.
- **Wolves follow blood**: a wild monster with `"tracksBlood"` (the wolf) that has nothing to do picks up
  the freshest trail (blood fallen in the last minute) within its sight and goes after the unit that left
  it, up to 48 blocks from its den, well past its usual leash; it gives up and goes home when the quarry
  dies or gets past that. Trails of wild monsters are never followed. (Eating the kill and leaving bones is
  #74 and #75.)
- **Casters**: the mage's blast hits every enemy within 1.5 blocks of its target, so it breaks packed groups.
- **Morale**: a death costs each ally near it a share of 150 morale (a bigger share the fewer they are)
  and gives each enemy near it a share of 60. At 25 a unit breaks: it runs to its town hall, or away from
  the enemy, for 8 seconds, ignoring orders, then rallies. Morale comes back a point a second, up
  to 100. Units near a hero hold longer (see [Evolution](#evolution), "Heroes").
- **War drummer** (issue #151; `CombatSystem.Drums.cs`, `drums` in `data/units.json`): the Orcs' barracks trains it
  once they know War drums (40 food, 30 wood, 15 seconds; a poor fighter: 60 hit points, 3 damage). Its earshot is
  14 columns (`"rally": 14`, with 4 levels). **Rally**: a broken Orc within earshot runs to the drummer instead of
  home (to the nearest drummer, if several), and once within 2 columns of it stops running and rallies there, at 50
  morale at least; near the drummer morale comes back 2 a second (`"inspire": 2`). **Charge**: the drummer beats the
  charge (Ctrl+C, the Beat the charge button; `ChargeCommand`): for 6 seconds every Orc in earshot walks 40% faster,
  and the first blow each strikes in that time deals half as much again; then the drum needs a minute (counted from
  the start of the charge) before the next. **The enemy hears it**: while it drums (beating the charge, or rallying
  a broken Orc), every rival with a unit or building within 40 columns of it sees the drummer through the fog of
  war, so it gives away where the army is. A drummer that is broken itself, beaten or aboard a ship does not drum.
  Computer players train one drummer, send it with each wave, and beat the charge once the wave is near its target.
  All numbers are first guesses for playtesting (`"drums": { "speed", "blow", "time", "wait", "heard" }`).
- **Flyers** (`FlyerTests`; `glider` and `skyreaver` in `data/units.json`, the `flyer` role in `data/roles.json`,
  `UnitRole.Flyer`; how they fly is the harpies', `flies` on a unit, `UnitMovement.Flight.cs`, `CombatSystem.Flight.cs`):
  units the players train at the barracks that fly straight over walls, water, cliffs and chasms, out of reach of blows
  struck hand to hand. The **glider** (Gliding, after Tools: 40 food and 60 wood, 35 seconds; every faction with a
  barracks) is the scout: a light soldier on canvas wings, 45 hit points, 5 damage, the fastest unit on the map (9
  blocks a second) and seeing 18 columns, flying 7 blocks up, for 40 food and 35 wood. The **skyreaver** (the Orcs'
  Skyreavers, after Gliding: 80 food and 60 wood, 45 seconds) is the raider: a big orc on hide wings with a cleaver, 130
  hit points, 13 damage, 7 blocks a second, flying 6 up, for 70 food, 40 wood and 15 iron. Both dive to strike and stay
  low after each blow (1.2 seconds for the glider, 1.8 for the skyreaver), when spears and swords by their prey get
  their hits in, then climb away. The flyer role is strong against workers, caravans, carts, casters and siege engines
  and weak against ranged units, so archers, crossbows and the archers on towers hit flyers twice as hard; against
  buildings a flyer deals a quarter. **Fighting them**: a player's ranged soldier fighting on its own weighs an enemy
  flyer up in the air as if it were half as far off (`CombatSystem.SkyWeight`), so archers turn on the flyers
  first; a flyer weighs workers, carts and caravans as it weighs soldiers (it is a raider), not as harmless. An army
  that adapts sends its flyers, with its riders, after the enemy's casters, healers and engines (`ArmyTactic.Hunt`);
  an army set to counter answers flyers it has seen with archers (`ArmySystem.Counter.cs`), and computer players from
  Normal up train more archers when they see flyers (the role table in `Weight`). Computer players research Gliding
  (Hard after Basic magic, the others after Sapping) and train a few gliders, the Orcs' Skyreavers last of their
  own techs. The glider has no forms to evolve into yet. All numbers are first guesses for playtesting.
- **Healing**: a unit that has not hit anything or been hit for 10 seconds gets back a quarter of a
  percent of its hit points a second (from half health, full in 3 minutes 20 seconds), or 2% a second
  within 12 columns of a town hall or house of its own, or near a goblin town it holds (full in 25 seconds), so a wounded army is
  worth bringing home. Healers heal on top of this. The numbers are in `data/roles.json`.
- **Field medicine** (a tech branch for every faction; `field_dressings` and `field_hospital` in `data/techs.json`,
  tests in `FieldMedicineTests` and `AiHospitalTests`): wounds seen to in the field, away from home.
  - **Field dressings** (after Farming; 40 food and 20 wood, 30 seconds; the `bind_wounds` effect,
    `EconomySystem.BindTicks`, `CombatSystem.StepBleeding`): your units bind their own wounds. One that has gone 3
    seconds (`"after"`) without striking or being struck stops bleeding, wherever it is, a grievous wound too. So a
    grievous wound kills only a unit kept in the fight, and an army that wins a fight stops bleeding at once instead
    of losing hit points on the walk home. It does not heal: hit points still come back only as below.
  - **Field hospital** (after Field dressings; 50 food and 50 wood, 40 seconds): opens the field hospital
    (`field_hospital` in `data/buildings.json`, kind `infirmary`, `BuildingKind.Infirmary`; 40 wood and 20 food, 20
    seconds; 4 by 4, a low plank hut), which you put up anywhere. Your units within the home range of it (12 columns)
    are at home for healing (`CombatSystem.AtHome`): 2% of their hit points a second once out of the fight 10
    seconds, and their wounds are bound. It houses nobody and stores nothing, and the enemy can knock it down like
    any building. Put one by the front, at a siege camp or by a far mine, and a beaten army mends where it stands.
  - Computer players research both late in their orders (Classic only Field dressings), and the smart levels keep
    one field hospital (see Field hospitals under Computer players). The numbers are first guesses for playtesting.
- **Healers** (issue #42): every faction trains the healer at the barracks once it knows Basic magic
  (40 food and 20 wood, 15 seconds); matches start without any. Every 2 seconds it gives 5 hit points back to the most hurt ally
  within 6 blocks (a bleeding one first, and it stems the bleeding), never to itself or an enemy. It has
  45 hit points and hits for only 3, so keep it behind the line. The Settlers' battle priest, a spearman's
  form, heals the same way while it fights in the line.
- **Herbs** (issue #414; `Good.Herbs`, `BlockType.Herb`, `CombatSystem.Herbs.cs`, `RegionGenerator.PlaceHerbs`,
  `HerbTests`): the swamp's own reward, the design doc's "herbs". Clumps of 3 to 7 herb plants, pale green, grow on the
  swamp's dry mud (never on poison bog, under a tree or within 64 columns of a start on a default map), at most one clump in each 30 by 30
  columns of a default map. Workers pick a plant whole, as a berry bush, for 5 herbs, carry them to storage and move on
  to the next plant nearby; plants do not grow back. Herbs are kept in storage like any good (captured or burned with a
  storehouse). While a side has any herbs in storage, each heal its healers give (the healer, the battle priest, the
  druid and any other unit that heals) gives twice the hit points (`HerbHealPercent`: 10 for a healer), and every 4 such
  heals (`HealsPerHerb`) use up a herb from the storage nearest the healer. A side with no herbs heals as before, so a map
  without a swamp loses nothing. The resource bar shows herbs beside cut stone. Computer players from Normal up that have
  a unit that heals and fewer than 30 herbs send a worker to pick the herb plants they have seen within 64 columns of
  one of their storage buildings, away from rival soldiers (`AI/AiPlayer.Herbs.cs`). All numbers are first guesses for playtesting.
- **Buildings** are made of real blocks. Damage knocks out the top block of the column nearest the
  attacker (a sapper knocks out the bottom one, so the whole column falls), and a building that has lost
  half of itself (by block toughness) falls: all of it that still stands comes down (next). A blow that takes
  it past that half is spent on bringing it down, not on knocking out more blocks; walls, gates and bridges
  go block by block as before, and the rest of one goes once half of it has. Sappers and siege deal full
  damage to buildings, everyone else a quarter (less again against thick walls, below).
- **A house breaks in stages while it still stands** (`Economy/BuildingFrame.cs`, `Units/CombatSystem.Frames.cs`,
  `World/PhysicsSystem.Frames.cs`, `FrameTests`). A building made as a house, a floor, walls round the edge and a
  roof over the room inside (`BuildingDef.Framed`: not a field, a pen, a wall, gate or tower, a bridge or a mound),
  is carried by its corner posts and by the stretches of wall between them, its **bays**, and its roof over the
  room lies on those (`BuildingFrame`). A side has bays where 3 columns or more lie between its corners (or a corner
  and one of the building's own towers), in even stretches of at most 6, and only where the walls rise 3 levels or
  more: a town hall has four bays of 5 columns, a castle keep eight, a small house or a lodge none.
  - **A bay that has lost half of its wall folds in** (by the toughness of its blocks above the footing,
    `BayLostShare`). What is left of it goes over into the building with the eaves on it, in stretches of up to 4
    columns: the stretch nearest where the blow came from at once, the next along a moment later (`BayRun`). The
    roof it carried hangs a moment and comes down after it, sliding toward the gap (`CarriedDelay`). The footing
    stays where it lies, as a sill. No more than half of a building's bays go this way (`MayGiveWay`): the others
    are worn down blow by blow, so there is always a shell left to fall.
  - **A roof that has lost a third of itself falls in** (`RoofLostShare`; knocked out, or gone with the bays that
    carried it): what is left of it over the room comes down into the room in chunks, in a wave from where it is
    most broken (`PhysicsSystem.FallIn`). The eaves stay on the walls, and the shell stands on.
  - **Fire takes timber and thatch its own way.** When a part gives way while fire has the building (a torch has
    set it ablaze, or fire is what struck it just now: `CombatSystem.FireHasIt`) and that part is at least half
    timber or thatch, it does not fold or fall: it **burns where it stands** (`PhysicsSystem.BurnPart`). A bay burns
    down from the roof it carried to the footing, a level every 8 ticks; a roof burns through outward from where it
    is most broken, 8 ticks a column (`FireRun`); each block goes at a moment of its own within that. About two
    blocks in three burn away to nothing; the third falls charred, into the room, and lies there as charcoal
    (dug as coal). A wall of stone folds and a roof of tile falls in under fire as under any blow: a town hall's
    plank walls burn and its tiles fall, a thatched large house burns wall and roof, a keep does neither.
  - **Giving way costs the building nothing.** What folds, falls in or burns was not knocked out blow by blow and
    takes nothing from the building's health: its toughness is owed (`Building.Unpaid`), and from then on half of
    every blow goes to paying that off before the rest counts. So a house takes exactly as much to bring down as
    it did, and at least half of what was built of it is still standing to come down when it does. Workers put
    back what gave way for nothing more (they are paid for the damage, not for what it let go), and an upgrade
    wipes the slate.
  - **Then the shell comes down**, by the whole fight as below. A house whose roof has already fallen in still
    caves in, its walls folding into the room (anything else with nothing over its walls only slumps), and a roof
    that is gone all over says nothing about where the house is most broken: only its walls do.
- **How a building comes down** (`PhysicsSystem.BringDown` in `World/PhysicsSystem.Collapse.cs`,
  `CollapseTests`). A building that falls is gone as a building at once (its housing, its stores, its work),
  but what stands of it stays where it is as a **wreck** (`Wreck`, `Physics.Wrecks`) and comes down over the
  next second or three, the way it was brought down. Every building remembers what hurt it last
  (`Building.LastHitKind`, a `HitKind`: a blow, a blast, fire, a crushing weight, undermining; for a unit's
  blow `CombatSystem.KindOfBlow`: sappers and rams undermine; siege engineers, catapults, bombard ships,
  ogre hurlers, battle mages and kegs blast; the dragon burns; bosses and colossi crush) and where it came
  from (`LastFromX2`, `LastFromZ2`). It also keeps count of what each kind of blow has taken of it since it
  was last whole (`Building.TakenBy`: the toughness of the blocks the blow knocked out and of what those held
  up; a block that goes more than a tick after the last blow, dug away or fallen with the ground, is no
  blow's). It falls **by the whole fight**, not only by its last blow (`CombatSystem.HowItFalls` in
  `Units/CombatSystem.Broken.cs`):
  - **The last blow brings it down.** If that is a blast or a great weight with the force for it, that force
    is what throws the building apart or flattens it: it falls by that blow, from where it came, whatever went
    before. It has the force when blasts (or weights) are what took the most of the building, or when the blow
    is heavy for it: at least an eighth of what the building takes to bring down whole (`CombatSystem.HeavyBlow`
    against `Building.Force`: 415 for a town hall, 9,120 for a citadel). All the blasts, or all the weights,
    that land within a second of the first of them are one blow (`CombatSystem.BlowSpan`), whatever else lands
    between them: the stones of a volley, the pieces of a tower coming down on it one after another. One too
    light for that is only the last of many (next), and counts as any blow: the top of a citadel's own tower
    landing on the roof of a citadel that rams have cut from under does not flatten it. And the blow that
    brings a building down has only just landed: one that goes some time after it was last struck, the ground
    dug or opened from under it, falls to no blow, however great a blast shook it then.
  - **Any other last blow is only the last of many, and the building gives way where it is most broken**: the
    middle of the blocks it has lost, each counted by its toughness (`CombatSystem.Broken`), stands for where
    the blow came from in everything below. The roof falls in from there, the walls nearest it fold first, a
    tower goes over away from it, and of a citadel's towers the nearest to it is the first. So a hall battered
    from the east all the fight and finished by one arrow from the west gives way on the east. A building that
    has lost nothing, or as much on every side (that middle within half a block of its own middle both ways,
    `EvenlyBroken`), falls by its last blow, from where that came.
  - **What took the most of it says how** (`CombatSystem.MainHurt`): one that fire took the most of burns
    down though a sword finished it; one that rams and sappers took the most of is **cut from under** (below)
    though an arrow finished it; one that blows took the most of caves in though a ram finished it. Fire that
    lands the last blow burns it as ever. Blasts and weights that took the most but did not land the last blow
    are spent: it falls to the blow that did (a keep that catapults shot to pieces and a sword finished caves in
    where the catapults broke it).

  A repair takes each block off the count as it puts it back, and a building repaired whole, or grown into its
  next tier, has forgotten the fight. How it then comes down (`CollapseStyle`):
  - **It caves in** (hacked, shot or undermined: any roofed building at least 3 columns each way). The roof
    over the room falls in first, in chunks of three columns by three, in a wave from where the blow came
    in (a tick for each half block further off). From 8 ticks on the walls fold inwards after it, in stretches
    of at most 4 columns going over as one piece (`TopplingSection`), a side every 5 ticks: the one nearest the
    blow first, then the two beside it, and the far side last. A chimney stands a moment longer and goes over
    last. A house or a town hall takes 2 to 3 seconds. One **cut from under** (rams and sappers took the
    most of it) caves in the other way round: the wall by its breach folds at once, stretch after stretch
    outwards from the breach (3 ticks a stretch, `PhysicsSystem.UndercutRun`), and only half a second later
    (`UndercutLead`) the roof slides after it, its chunks pulled toward the breach and not the middle
    (`UndercutPull`), so most of the heap lies on that side; the other walls fold once the roof has started.
    The roof waits only for what of that wall still stands: half a second if all of it does, no time at all if
    the rams have had all of it already. However a building caves in, the wave across its roof starts at the
    part nearest the blow that is still up, so a hall whose roof on that side is long gone does not stand
    waiting while the wave crosses the hole.
  - **It is blown apart** (a blast). Every chunk is thrown up and away from the blast, the nearest first and
    hardest, a column a tick. Nothing holds the pieces to the building's ground: half of a house lands outside
    where its walls stood, behind it.
  - **It burns down** (fire: a forest fire beside it, lightning, the dragon, raiders burning a storehouse, a
    soldier's torch; only a building at least half timber and thatch). A building that is ablaze from a torch
    (see [Sacking a town](#sacking-a-town)) burns down too when blows or digging bring it down, whichever of the
    fire and the blows has the last of it; blown up or crushed while it burns, it still goes that way. The fire
    works down from the roof, a level every 8 ticks. Of what burns, two blocks in three are gone for good and the third falls charred, as charcoal
    (`BlockType.CoalRubble`, dug as coal); stone in it falls as it is. A stone building that fire brings
    down caves in instead.
  - **It is flattened** (a great weight: a boss or a colossus, a felled tree, a stampede, a tower coming down
    on it). Every chunk is driven straight down at once: it is a heap in under half a second.
  - **It slumps** (a mound of hive earth, anything with no roof or less than 3 columns across, a well): it
    lets go a level at a time from the top down, 3 ticks a level.
  - **It goes over** (a tower, a totem's pole, anything at least twice as high as it is across; whatever
    brought it down, but that a timber tower fire brings down burns). All of it from a quarter of the way up
    (from the first level up, if it has a roof) goes over as one piece, away from the blow, slowly at first and
    then fast (`PhysicsSystem.TurnAt`; 24 ticks and 2 more a level: 1.9 seconds for a stone tower), and breaks
    up where it lands. If something stands in its way that way it goes to one side instead, or back toward the
    blow; hemmed in on every side it slumps where it stands. **Rubble does not stop a tower**: what lies loose
    on it (the rubble of its own battered top, say) goes over with it as part of the piece
    (`PhysicsSystem.AddLoose`), and loose rubble in its way, lying about its foot or landing in it from the
    last blows while it turns, gives way under it. Only a real heap does stop it, or count as something in its
    way: one that more than a quarter of its blocks would be in at once (`PhysicsSystem.RubbleStops`). It
    breaks up on top of that. It comes down in a **lane**: the columns it
    stood on and the ones it lies down on (as far out as it was high), 4 more past where its top lands, and a
    column wider on each side (`TopplingSection.LaneX0`). Its pieces are thrown on the way it fell, bounce,
    and never leave the lane (`FallingSection.Lane`), so what stands beside the lane is safe; rubble may
    slide off the heap past it, hurting no one. In the lane each piece crushes the units it lands on for 80
    (`PhysicsSystem.ToppleCrush`; falling rubble is 30), and each block that lands on a building is spent on
    it as damage of its own toughness (stone 25, timber 10), a crushing weight from whoever felled the tower:
    a house under a stone tower is flattened, and a tower can bring down the next. Units standing on top of
    the tower go over with it (40 each, `RideFall`). **Soldiers step out of its way**: 6 ticks after it
    starts to go, units of any side in the lane that are free to (not holding their ground, fighting,
    routing, sent somewhere or working a machine, as for a boss's ring) step out sideways to the first column
    past its nearer side (`CombatSystem.ClearTheWay`); there is time to, from the middle of a stone tower's
    lane. Those who stay are crushed. A pole too slight to count (under 8 blocks) goes over and hurts as
    falling rubble does, and nobody steps out for it.

  All but the blast and the tower come down on the building's own ground and nowhere else: the pieces, and
  rubble of theirs that comes loose again as the rest goes, are held to it (`FallingSection.Penned`), so
  units hacking at a building are not hurt by it coming down, and neither is what stands beside it. What is
  left at the foot turns to rubble where it stands, last. Nothing is lost on the way: a house leaves its 56
  blocks as rubble, a town hall 170 (less what burned), timber as wood rubble (`BlockType.WoodRubble`,
  cleared for wood), stone and tiles as stone rubble, thatch and hive earth as plain rubble, so a ruin's heap
  shows what stood there. The same fight brings the same building down the same way every time, and a replay
  plays it again. A building site falls as what stands of it; one with nothing built yet is just gone.
- **Towers of a building** (`"parts"` in `data/buildings.json`, `BuildingPart`, `BuildingDef.Parts`/`PartAt`/`FreeFrom`,
  `CombatSystem.Parts.cs`, `PhysicsSystem.PlanStaged`/`PlanTower`/`ToppleTop`; `BuildingPartsTests`). The two
  biggest buildings have towers of their own. The **citadel** has a solid tower 3 by 3 at each corner, 14 levels
  to its eaves against the walls' 9, and a hollow great tower 5 by 5 through the middle of its roof: 20 levels of
  wall under a roof of its own, 23 to the top. The **fortress** has a solid tower 3 by 3, 11 levels, either side
  of its door. A tower stands in columns of its own from the ground up, and makes its building tougher by what
  of it stands outside the walls and roof: a citadel takes 72,954 damage to bring down (half its 145,908)
  against a castle keep's 40,237. A hive-shaped one (the Deepfolk's) is one mound as tall as its walls and
  roof, with no towers.
  - **A tower's top can be shot off** while the building stands. Blows knock blocks out of the column nearest
    the attacker as ever, so those who go for a tower take it apart from the top. A tower's top is what of it
    stands free of the walls and roof beside it (`FreeFrom`); once a third of the top's toughness is gone
    (`CombatSystem.TopLostShare`), the rest of the top goes over as one piece, away from the last blow and
    outwards, clear of the building's own ground, with the rubble that lies on it. It comes down in a lane as
    a tower does (above): it crushes
    the units it lands on for 80 and wrecks or flattens what stands there, soldiers step out of its way, and
    it leaves its blocks as rubble. The building stands on without it, and what the tower lost counts toward
    the half that brings the whole building down (`CombatSystem.TopsShotOff`, `PhysicsSystem.TopsFallen`).
  - **It comes down in stages** (`PlanStaged`). When the building falls, the towers on its edge go over first,
    one every 10 ticks (`TowerGap`), the nearest to the blow first, each as a tower does: all of it from a
    quarter of the way up as one piece, what is under that crumbling on the building's ground, the foot
    turning to rubble last. Those on the side the blow came from go over sideways, along the wall, and those on
    the far side away from the blow; all of them outwards, onto whatever stands beside the building. 16 ticks
    after the first tower starts to lean (`BodyDelay`) the rest starts to come down the way its style says
    (caved in, flattened, slumped). A tower inside it (the citadel's great tower) stands on alone over the
    ruin for 8 ticks after the last of the walls is down (`InnerPause`), then goes over whole, away from the
    blow, across the ruin and out past it: 15 levels of it, in a lane of its own. A citadel hacked down is a
    heap 7 seconds after the blow that felled it, its great tower the last to land. One **blown apart** goes
    first itself, and its towers after it 6 ticks apart (`TowerRush`), the way the blast went now that nothing
    stands in their way. A tower whose top was shot off already goes over as what is left of it. Nothing is
    lost: a citadel leaves its 1,334 blocks as rubble, wherever they landed.
- **Thick walls topple** (issue #53; `"thick"` in `data/buildings.json`, `"blast"` in `data/units.json`,
  `"thick"` in `data/roles.json`, `CombatSystem.Topple`, `PhysicsSystem.Topple`): wooden and stone walls,
  gates, facings and towers are thick and solid (a barrier is not). Blows struck at them close up get little
  done: melee from any role but sappers deals 0.4 of its quarter, a tenth of its damage, so four spearmen
  hack at a column of wooden wall for about 20 seconds where a lone siege engineer brings it down in 8.
  Arrows deal their quarter as before. A **blast** (the siege engineer's fire pots, the ogre hurler's
  boulders, and the strong magic of the battle mage and the archmage) deals full damage to a thick wall and
  knocks out the block **under** the top of the column it hits. What that block held up topples away from the
  blast: the rest of its column, and the columns beside it (one each side) from its level up, each with the
  columns behind it the way the blast went, through the whole thickness of the wall (at most 6 columns;
  only the same owner's thick blocks). It comes away as one piece, thrown up off what is left and out the
  far side, and comes down a few columns behind the wall, crushing whoever it lands on for 80 (a spearman
  dies; `PhysicsSystem.ToppleCrush`); its rubble spreads so the gap can be walked. So the upper courses of
  a stretch of stone wall three columns wide come down on the defenders behind it, and a second blast at the
  same place usually breaches it.
- **Hollow buildings** (houses, halls, barracks and every other roofed building; walls, gates and towers
  stay solid): walls round the edge, a floor (`BlockType.Floor`, which nobody stands on, so no unit ends
  up shut inside) and a stepped roof over a room that goes up under it. Their blocks are tougher by what
  is missing inside, so a hollow building takes as much to bring down as a solid one did. Only what a
  building stands on lets it fall: when the ground under it or a block of its own goes (its floor, a wall's
  block), the column over that drops, up through the room to the roof. What else goes from inside its room
  held nothing up: the leaves of a tree's crown cleared for it as it is put up, rubble carted out of it
  (`CombatSystem.Fall`; a town hall used to start the match with tiles of its roof gone wherever a big tree
  stood beside it). One that falls
  comes down on its own ground unless it is blown apart (How a building comes down, above). Falling pieces
  crush whoever they land straight on; rubble sliding off a heap only buries those beside it, and they
  climb out, so units hacking at a building are not killed by it coming down.
- **Tunnels** (`TunnelCommand`): sappers dig toward a block column by column, a level up or down each
  column, twice as fast as a worker digs, and walk in. They stop at bedrock, water, buildings and fields.
  Digging just under a building takes away what holds it up, and that part of it falls in.
- **Dig areas** (`DigAreaCommand`, `DigArea`): workers and sappers dig out an area of up to 64 x 64
  columns down to a level (at most 16 below its highest ground), a layer at a time from the top, so
  nobody digs out the block under a neighbour first. A stair one column wide is left along the longer
  side, from the X1 (or Z1) end, one level lower per column, so the diggers can always climb out (a
  one-wide trench is its own stair). Workers carry stone, ore, coal, wood and berries to storage as when
  gathering; plain ground is just dug away. Sappers dig twice as fast and leave everything. Blocks under
  buildings and roads are left. Units following a path no longer drop more than a level into a column
  that is not on their way, so they don't slip into a pit when cutting a corner along its rim.
  - **Under the land** (`DigAreaCommand.Top`): an area can be dug out of a cave's floor and walls as a room under
    the rock, from a level given (its top, at most 16 over the floor) down to its floor, rather than from the top of
    the land, which is usually far too high over a cave for a dig area. Nothing over the top is dug, so the cave's
    roof stays. The dig tool does this when the drag starts under the land (on a cave's floor with the height slice
    cutting the land away): the top is the level where the drag started, as on open ground, and the preview shows
    the cave's floor. It is how a hall is dug out in the deep caves for a great work. Logged as a last number on the
    `dig-area` line (older logs, without it, play as before).
- **Walls and gates** (`WallCommand`, `EconomySystem.Walls.cs`): a wall is laid along a straight line, one
  building per column, paid for column by column until the goods run out. Workers build it a column at a
  time and move on to the next unfinished column nearby. A block of
  a site waits while a unit stands where it goes: idle units are sent off the site, and so is a builder
  at work on the column next to it, who works on from beside its own (two builders each standing on the
  other's column would otherwise wait on each other for good). Walls and
  gates join up without the gap other buildings keep, and a line that steps diagonally still shuts the way
  (nobody cuts a corner between two blocked columns). A gate is a wall column whose two bottom blocks are
  gate leaves (`BlockType.Gate`): its owner's units walk through, everyone else finds it shut. Flow fields
  are per player for this, and movement checks it too. Walls are ordinary building blocks, so blows knock
  their tops off, sappers knock out the bottom block and the rest of the column comes down as a falling
  piece that lands as rubble, and tunnels dug under a stretch bring all of it down. The rubble of a wall
  spreads: a block of it slides off any step down (other rubble only off a drop of two or more), on past
  the wall the way it was knocked first, so a column that is broken leaves a low heap that is walked over
  from both sides, whatever the wall was. Units sent at a building they cannot get to break through (below).
- **Wall tiers** (`"upgrade"`, `"sturdy"` and `"walkway"` in `data/buildings.json`): what is laid is a
  **wooden barrier**, a row of stakes 2 high for 1 wood a column, up in a second and easy to break. It is
  upgraded where it stands to a **wooden wall** (4 high, 3 wood more, with a walk along its top) and that
  to a **stone wall** (6 high, 10 stone more, needs masonry), which is three columns thick (below). Gates
  go the same way: a barrier gate (3 high, 3 wood), a wooden gate (4 high, 5 wood more) and a stone gate
  (6 high, 4 wood and 12 stone more, masonry), a gatehouse three columns deep; the two upper tiers of gate
  have the walk too. A column of barrier comes down after 20 damage from its top, of wooden wall after 80
  and of stone wall after 225 (everyone but sappers and siege deals a quarter damage to buildings, and
  less again close up against wooden and stone walls; see Thick walls topple above). A sapper knocks
  out the bottom block and the column falls: a lone sapper is through a barrier in about 6 seconds, a
  wooden wall in 12, and one column of a stone wall in 23, of which there are three to get through. A
  higher tier is never laid as it is.
- **Facings** (`"facing"` in the data, `Sides`, `FacingCells`, `MissingFacings`): when a wall's upgrade to
  stone is done, a facing goes up on each free side of it across the way the line runs, as a site for its
  builders that is already paid for with the upgrade. Where the line turns, the facing runs on round the
  outside of the turn, and a wall that stands alone has none. The facing is as high and as sturdy as the
  wall and has the walk, so the deck of a stone wall is three columns wide. A wall never puts a facing in
  the way through a gate: the two columns straight out from a gate on each side are kept for the gate (the
  first is the gate's own facing, a column of gatehouse with leaves in it; the second keeps the way out
  open where the wall turns beside the gate). A facing is a building of its own, with its own health: it
  is knocked down by itself, and an attacker has to get through it, then the wall, then the facing behind.
  A builder who has finished a column goes on to a facing up to 32 columns off (to another column of wall
  8), so the workers who upgraded a wall face all of it without being sent. Facing that has been lost is
  put back with the Upgrade order on the wall behind it, at the facing's own price (3 stone a column of
  wall, 1 wood and 3 stone a column of gatehouse). A facing is never laid by itself.
- **Upgrading** (`UpgradeCommand`): the upgrade is paid for when it is ordered, and is builders' work like
  a site (any worker with nothing to do comes). The wall stands as it was, and holds, until the work is
  done; then it is the new wall, whole, whatever had been knocked out of it. One order takes the whole
  stretch: every wall and gate of the same tier joined to the one named, nearest first, as far as the
  goods go (at most 256); `Stretch = false` takes only the one. A unit standing on a wall that grows is
  lifted with it.
- **Towers** (`"kind": "tower"`, `TakesPlaceOf`, `Absorb`; `"aim"` in the data): a **watchtower** (3 by 3
  columns, 7 high, a timber frame; 30 wood, 25 seconds of work), a **stone tower** (5 by 5, 9 high;
  60 cut stone (from a mason's yard, see Economy) and 20 wood, 60 seconds, needs masonry) and a **great tower**
  (5 by 5, 15 high; 90 cut stone, 30 wood and 10 iron, 90 seconds, needs masonry), which is not placed: a
  finished stone tower is raised into one where it stands (`UpgradeCommand`, the Upgrade button), standing and
  working as it is until its builders are done; then it is six levels taller, and those posted on it come up
  with it. A tower is solid to its deck, so nothing walks or
  shoots through it. It is placed like any building, on open ground, where it keeps no distance from walls
  (a wall runs right up to it); or onto the player's own finished walls and facings, any that lie wholly
  under it. Those stand as they are, and hold, while the tower goes up round and over them; when it is done
  they are part of it. A stone tower put over a watchtower takes its place the same way. A tower is not put
  over a gate, a wall that is still a site, or anyone else's wall; a watchtower has no upgrade (a stone tower
  is put over it), and a stone tower's is the great tower. A tower sees far,
  14 columns from a watchtower, 18 from a stone tower and 22 from a great tower, against 2 for a wall, so with fog of war on it
  shows who is coming long before they reach it. Ranged units are posted on it as on a wall (below), and
  those on a tower **aim better**: of the shots that would miss because the target is in the dark or the
  rain, half land from a watchtower, three in four from a stone tower and nine in ten from a great tower, and
  10, 15 and 18 more shots in a
  hundred find the head (taken from the legs first, then the arms). Units up there hold their ground and
  see no further than they otherwise would; it is the tower that sees. A great tower that falls goes over
  whole, as every tower does (How a building comes down, above), and reaches 12 columns: it is the tallest
  thing a player builds but the citadel. At 15 levels it is out of reach of siege ladders, siege towers, earth
  ramps and Clan Kage's climbers, which all go up 10 levels at most: an enemy does not take its top, the tower
  has to be brought down.
- **Posts** (`PostCommand`): ranged units that fight (archers, mages and the like) are posted on top of a
  finished wall, gate or tower that has a walk, one to a column, along the **edge of the deck**, where the
  battlements are: the columns with a side that has nothing as high beside it. So a stone wall holds two
  rows, one on each face, and a tower a ring (8 on a watchtower, 16 on a stone tower or a great tower). Each unit takes the
  free column nearest the one named, within 12 columns of it, walks to the foot of the wall nearest it
  (the ground within 2 columns of its post) and climbs (half a second a level). Up there it shoots over the
  wall both ways with the reach, sight and aim of high ground (above), and leans out over the edge: its
  line of fire starts at the edge of its own column toward the target, so it shoots what stands right at
  the foot of the wall. It holds its ground whatever its stance: it does not jump down after anyone. An
  enemy that cannot get at it goes for the wall under it, and a unit whose wall comes down comes down with
  it. An order to go somewhere it cannot walk to from up there has it climb down on the side it is going.
  Nobody is posted on a barrier, in the middle of a deck, or on a column whose top block is gone. Units
  of the order that are up already stay where they are, on the building named, or anywhere along the wall
  when a wall is named; named a tower, those on the wall beside it go up it, and named a wall, those on a
  tower come down to it. The game
  draws a deck half a block below the top of its blocks, between the battlements, and the units on it
  that much lower.
- **Murder holes** (Masonry, issue #147; a `murder_holes` effect in `data/techs.json`, `"murderHoles"` on the
  stone gate in `data/buildings.json`, `CombatSystem.MurderHoles.cs`): a stone gate of a player with Masonry has
  holes in its roof over the gateway. While the gate is **held** (a unit of its owner stands on a wall, gate or
  tower of theirs within 4 columns of it, posted or not), it drops a stone every 3 seconds on the enemy nearest
  it in the gateway or on the ground right in front of it: the gate's own column and up to 3 columns straight
  out from it on either side of the line, a column wide to each side of that, from a level under the gate's
  foot to two over it. The stone does 25 crushing damage on the head (head armour counts, no shield stops it,
  and nobody answers it). A battering ram at the gate is hit like a soldier, so a ram wants a fast push. An
  unheld gate drops nothing, so the attacker's answer is to clear the walls first. Masonry no longer makes
  houses hold more: that bonus is gone (the manor and castle keep it unlocks are the roomier houses).
  Hard posts a ranged soldier from home by each of its gates that has murder holes, so they are held.
- **Boiling oil** (every faction, no tech; `boilingOil` in `data/roles.json`, `OilRules`, `CombatSystem.Oil.cs`, `OilTests`):
  any unit but a machine standing on a finished wall, gate or tower of its own side tips a pot of boiling oil onto the
  enemy at the foot of it, on its own. Once a second each one that is ready looks at the ground within 2 columns of its
  column, at least two levels below it and not under a building, for the 3 by 3 patch where the enemy is thickest: a
  unit counts 1, a unit raising a ladder 2 and a machine (a battering ram, a siege tower, a catapult) 3, and it pours
  only on a patch worth 2 or more that no oil is already falling or burning on. Each pot costs 4 wood from its side's
  storage (with none, nothing is poured). The pot tips for a second, then the oil lands: everyone hostile in the patch is
  scalded for 18 (no armour stops it; the kill is the pourer's), ladders raised there by hand catch and fall (a siege
  tower's bridge, faced with hides, does not), and the oil burns there for 6 seconds, 7 a second to anyone hostile
  standing in it. Machines, all timber, take three times both, so two pots burn a ram out. In rain or a storm the oil
  scalds but does not catch. The pourer then waits 20 seconds. Those caught in burning oil who are free to move (not
  holding their ground, not walking where they were sent, not machines, not on a wall) scramble out of it on their own,
  keeping their orders, and come back at the wall once it has burnt out. So oil is the answer to a ram at the gate or
  a crowd at a ladder, and the attacker's answer is to clear the walls first, or to come in the rain. Computer players
  pour it like anyone (Hard already posts archers on its walls and by its gates). The unit panel of your unit on a wall
  says "boiling oil ready" or "heating oil" with the seconds left, and of a unit in it "burning in boiling oil". The game
  draws an iron pot over the edge tipping, the dark stream falling from its lip, a splash, and a pool burning under black
  smoke that lights the wall (steaming in the rain) (`SiegeRenderer.cs`; `ui-oil-screenshots.sh`), and whoever is caught
  in it on fire (`UnitRenderer.Burns.cs`; `ui-burn-screenshots.sh`).
- **Damage in stages** (look only, `SiegeRenderer.cs`): a wall, gate or tower that has lost a quarter of what it can take
  shows hairline cracks across some of its faces, more and wider at half (branching) and at three quarters (with chips
  knocked out of the face and dust trickling off its top), and the blocks beside a gap knocked in it are always a stage
  further gone, so cracks spread out from a breach. Every block any building loses throws out chips of what it was made
  of, tumbling and bouncing to the ground, and a puff of dust, and a wall, gate or tower knocked down raises a cloud of
  dust along its whole length.
- **Repair** (issue #150; `RepairCommand`, `UnitJob.Repair`, `EconomySystem.Repair.cs`, `RepairTests`): every
  player's workers, of every faction, repair their own damaged buildings, walls, gates and towers, with no tech
  needed. (It was first the Settlers' Craft guilds tech; Craft guilds gives salvage now, below.) Everyone gathers and
  works quarries and mines 15% faster than the base numbers (`EconomySystem.BaseGatherPercent`; sappers
  digging an area too, still twice a worker's pace). Right-click one with workers selected
  (or automatic workers take it as building work): they stand beside it and mend it a step at a time. Each step puts
  back one knocked-out block where it stood (bottom up, once its place is clear of units and solid ground or blocks
  are under it; rubble lying there is cleared away), or once every block is back, the damage dealt toward its next
  block. A roof's block has nothing under it but the room: it goes back held by a block of the building beside it,
  on its level or the one under (`EconomySystem.HeldFromBeside`), so a holed roof is mended from the walls inwards
  and upwards (it used to be left out, and the building stayed damaged for good). A step takes as long as building that much of it did (a stone wall's 75-hit-point block about a second, at
  the usual work speed), four times as long while it is **under fire** (hit by another side in the last 5 seconds),
  so repairing holds a siege but does not outpace one. Each step costs its share of half the building's cost over all
  of its hit points, taken from storage (all of a stone wall's 225 hit points: 5 of its 10 stone); with nothing to
  pay with, the workers stop. Sent to a wall, gate or tower, they go on along it to the next damaged stretch within
  8 columns (the one fewest are mending, then the nearest) until it is all whole. Automatic workers repair, up to 2
  at a building, only while no enemy (wild game aside) is within 16 columns of it and the next step can be paid for;
  computer players' workers are automatic, so every computer player repairs the same way once no enemy is near.
  Rebuilding a ruin from scratch (rebuild orders, under Automation) is open to everyone too. All numbers are first
  guesses for playtesting.
- **Salvage** (Craft guilds, the Settlers' tech; a `salvage` effect in `data/techs.json`, `SalvageCommand`,
  `UnitJob.Salvage`, `Building.Salvaging`/`Salvaged`, `EconomySystem.Salvage.cs`, `SalvageTests`): a Settler player
  with Craft guilds marks one of their own finished buildings to take down (the **Take down** button on its panel;
  pressed again, the mark comes off and the work done so far is kept). Workers right-clicked onto it, and automatic
  workers as building work (as many as would build it), take it apart from beside it in half the time it took to
  build. Then it is gone at once, with no rubble, and half its cost, in proportion to the hit points it has left
  (rounded down), and every good it held go to the player's nearest other storage (with no other storage, they are
  lost). A building that is captured loses the mark. It moves a town, strips a far storehouse before raiders take it,
  or clears an outgrown wall; a building taken down is not put back by rebuild orders. Computer players do not salvage.
- **Field repairs** (Craft guilds too; a `field_repairs` effect in `data/techs.json`, `MendCommand`, `UnitJob.Mend`,
  `EconomySystem.FieldRepairs.cs`, `FieldRepairTests`): a Settler player with Craft guilds right-clicks one of their
  damaged siege machines (a catapult or a battering ram: a `machine` that does not sail) with workers selected. They
  walk up to it (within 2 columns, following it if it moves) and give back 5% of its hit points for each second of
  work at the usual work speed, under fire or not, so a ram can be kept going at the gate. Each step costs its share
  of half the machine's cost in materials (not food), rounded up, taken from storage; with nothing to pay with, the
  workers stop. Ships are not mended this way. Automatic workers and computer players do not mend machines.
- **Watch bell** (the Settlers' tech, after Tools; a `town_bell` effect in `data/techs.json`, `RingBellCommand`,
  `Units/CombatSystem.Bell.cs`, `BellTests`): every finished town hall of a Settler player with Watch bell can ring
  its bell (the **Ring the bell** button on its panel, or Ctrl+E). Every worker of theirs within 24 columns of the
  hall (foremen and the Master Builder too; not soldiers, not other players' workers, not those aboard a ship) is
  **called to arms** for 40 seconds: it drops its job (it keeps what it carries), gathers at the hall and defends the
  town as the governor's town guard does, going after the enemies its player sees within 24 columns of the hall,
  governor or not. While called its blows land twice as hard (a worker's 3 becomes 6) and it does not break; one that
  was running away when the bell rang rallies. When the call ends it stops where it is, and an automatic worker goes
  back to work by itself (one that is not waits for orders). Any order the player gives a called worker ends its call.
  The bell then rests until 2 minutes have passed from the ringing. The numbers are in the data (`radius`, `time`,
  `wait`, `percent`). Computer players ring it when at least 3 enemies they see are in their town and outnumber their
  own soldiers there (`AiPlayer.Bell.cs`). A town governor rings it too when the workers can turn the raid (see Town defence in Automation).
- **Hearth and home** (`settler_hearth`, the Settlers' tech after Watch bell, 50 food and 50 stone, 40 seconds; the
  `hearth` tech effect with a `radius` and a `percent`, `Units/CombatSystem.Hearth.cs`, `HearthTests`): men fight
  hardest with their own roofs behind them. Once researched, a unit of theirs within **10 columns of one of their
  finished town halls or houses** takes **25% less from every hit** that lands on it, blow, shot or blast's splash
  (`HearthOf`, used in `Wound` after armour, shields, runes and bark; a hit still deals at least 1). Moving or standing
  still, fighting or not, workers called to arms by the bell too, it is worked out from where the struck unit stands as
  the hit lands, so a house burnt down takes it away and a house put up by the wall makes one. Siege machines, carts,
  boats, illusions, units aboard a ship and other players' units by the same houses gain nothing; hits on buildings
  are as ever. A raid among the Settlers' houses breaks on the town; their army out in the open fields is as soft as
  anyone's. The unit panel says "fighting for hearth and home" for a unit that has it now. Computer players research
  it after Camp followers. The numbers are first guesses for playtesting.
- **Combined arms** (`settler_combined_arms`, the Settlers' tech after Drilled ranks, 60 food and 10 iron, 40 seconds;
  a `combined_arms` tech effect with `amount`, `radius` and `percent`, `Units/CombatSystem.CombinedArms.cs`,
  `CombinedArmsTests`): the captains learn to fight a battle and not a brawl. Once researched, a fighting unit of theirs
  (line or heavy infantry, ranged, cavalry, sapper or caster) with units of theirs of **at least 2 other fighting
  roles within 6 columns** (`amount`, `radius`; and 4 levels up or down) strikes **20% harder** (`percent`): blows and
  shots, on units and buildings alike (`CombatSystem.CombinedArmsOf`, used in `AttackOf`; worked out each tick before
  anyone strikes, in `StepCombinedArms`). Company that counts is alive, not running, not aboard a ship and not an
  illusion; siege machines count as an arm of the army (a catapult behind the line) but gain nothing themselves, nor
  do ships, carts, workers or illusions. Spearmen with archers and riders beside them strike harder; a hundred
  spearmen alone strike as ever. The unit panel says "combined arms" for a unit that has it. Computer players
  research it after Drilled ranks. The numbers are first guesses for playtesting.
- **Forced march** (the Settlers' tech, after Roads; a `forced_march` effect in `data/techs.json`, `ForcedMarchCommand`,
  `Units/CombatSystem.March.cs`, `MarchTests`): a Settler player with Forced march pushes their selected soldiers on a
  forced march (the **Forced march** button, or Ctrl+W). Every unit of theirs that fights (not workers, caravans,
  carts, catapults, rams or ships) and is ready sets off where it is, keeping whatever order it has: for 20 seconds it
  walks half as fast again (on roads, in formation and in the mud too, on top of everything else that speeds or slows
  it), then it is **winded** for 20 seconds, walking at 70% of its pace and its blows and shots dealing 75% of their
  damage (at least 1). Each unit can be pushed again 90 seconds after it set off. A march is for the long road to the
  enemy, or for a relief force running to a wall under attack; pushed on the last stretch, the army arrives winded and
  fights badly. The unit panel says "on a forced march" and "winded", with the seconds left. The numbers are in `march`
  in `data/roles.json`. Computer players (every level; `AI/AiPlayer.March.cs`) push a wave's ready soldiers on a forced
  march while it is still at least 200 columns from its target, so the march and the windedness after it are over
  before it gets there.
- **Camp followers** (`settler_camp`, the Settlers' tech after Forced march, 60 food and 40 wood, 40 seconds; the
  `camp_followers` tech effect with a `radius`, `Units/CombatSystem.Camp.cs`, `CampTests`): cooks, washerwomen and
  barber-surgeons follow the army's carts. A Settler player's unit within **8 columns** (and 4 levels) of one of their
  living carts counts as at home (`CombatSystem.InCamp`, used in `AtHome`): once out of the fight 10 seconds it heals at
  the home rate (2% of its hit points a second instead of 0.25%) and its bleeding wounds are bound, as by a town hall,
  house or field hospital. Pack ponies, which run and never stop, make no camp; a rival's carts and a cart without the
  tech make none either. Bring a cart up behind the army and the wounded mend in the field instead of walking home;
  lose the carts and they mend at the old pace. The unit panel says "healing fast, with the camp followers". Computer
  players research it after Mentors. The radius is a first guess to be tuned in playtests.
- **Yards** (every faction, no tech, no worker; `mends` on a building in `data/buildings.json`, `BuildingDef.Mends`,
  `EconomySystem.YardFor`/`StepYards` in `EconomySystem.FieldRepairs.cs`, `YardRepairTests`): a dock mends its owner's
  ships and bombard ships, and a siege workshop their catapults and battering rams, while the machine waits within 4
  columns of it out of the fight (the same 10 seconds as healing on its own): 3% of its hit points each second, on top
  of healing on its own, each step paid for like field repairs (its share of half the machine's cost in materials,
  not food, from storage; with nothing to pay with it heals only on its own). Bring a battered ram home to the
  workshop, or a holed ship into harbour. The unit panel says "being mended at the dock" (or workshop).
  Computer players (Easy and up; `AI/AiPlayer.Yards.cs`, tests in `AiYardTests`) do this with their catapults and
  rams: one standing idle at home below 95% of its hit points (back from a wave, or pulled out of one below 35% like a
  wounded soldier) is taken out of the army and waits beside its nearest siege workshop until it is whole, then
  rejoins. With no siege workshop standing it goes to the town hall door like anyone hurt. Their ships already sail
  home to the dock.
- **Breaking through** (`Breach`, `BreachFor`): units sent at a building they cannot get to (it is walled
  in) go for a wall, gate or facing of its owner within 16 columns instead: one they can get at from where
  they are, with the shortest way from them through it to the building (ties to the one nearer the
  building, then straighter ahead), so a group breaks through a thick wall in one place, column behind
  column, and not along its face. They remember what they were sent at and go on to it when the way is
  open. A wall as high as a stone wall is struck from the ground and from its own rubble alike. The rubble
  of a wall spreads as it settles and no longer crushes those standing beside it; a piece that falls
  straight onto someone still does.
- **Bridges** (`BridgeCommand`, `EconomySystem.Bridges.cs`): drawn from bank to bank like a wall, a bridge
  is a level plank deck at the standing height of the higher end (the two ends must be ground at most a
  climb apart). Every column of the line that nobody could walk across at about that height (deep water,
  a drop of two or more, a dug trench) gets a deck block, up to 32 of them, 2 planks each (sawn at a sawmill, see
  Economy), paid for column by column until the planks run out; ground on the way is left as it is. Each deck column is its own one-block
  building that workers build from ground or finished deck beside it, so a bridge goes out from the bank a
  column at a time, and each worker starts at the end on its side. Anyone can walk over a bridge, the enemy
  too, so a crossing you open is a way in as well as out. A few blows (a plank's toughness) knock a deck column
  out and it falls (into the water, which flows back): a player can also knock out their own bridge
  (`AttackBuildingCommand` is allowed on your own bridges) to cut the way across behind them. Bridges are
  never placed from the build menu (`CanPlace` refuses them).

- **Ramps** (`RampCommand`, `EconomySystem.Ramps.cs`, `Ramp`; the design doc's "Place: walls, ramps, stairs,
  bridges"): workers and sappers heap a slope of rammed earth (`BlockType.Soil`) from a foot up to something they
  cannot climb: a cliff, a steep hill or the top of a wall. It is drawn from the foot to the face, and runs straight
  along whichever of x and z the drag goes further in (`RampEnd`). The column it leans on (the far end) sets the
  top: the level units stand at there, 2 to 10 levels above the foot (`MaxRampRise`). From the foot each column
  of the line rises a level above the one before, up to a level under the top, and then runs level to the face;
  ground already that high is left as it is (`PlanRamp`). At most 16 columns lie between the foot and the face
  (`MaxRamp`), so a ramp needs about a column for each level it climbs, and none goes over a building or a
  city-state's town, nor where ground or a trunk overhead leaves no headroom; a column takes at most 12 blocks
  (`MaxRampFill`), so a ramp can also be heaped over a trench or shallow water. A plan that does not get to the top
  does nothing. The builders fill the columns in order from the foot, each from the bottom up, from a spot
  beside it (never in it), tipping earth down into a trench up to 12 levels below them; each block takes 2
  seconds of work (`RampBlockTicks`, at the unit's work speed, so a hero that drives the work helps) and 1 stone
  (`StonePerRamp`) from the storage nearest it as it goes in. When the stone runs out the builders stop, and a
  ramp nobody is building any more is dropped (what is heaped stays). Anyone standing where earth goes in is
  lifted onto it. A finished ramp is plain ground: anyone walks it, the enemy too, and anyone can dig it away
  (it gives nothing). Against a wall it brings units onto the wall's top, and from there, sent on, they climb
  down the far side (see Climbing down under Moving), so a ramp is a way over a wall that does not break it; a
  defender's answer is to dig it away, or to knock the wall down under its top. Leaves in the way are pushed
  aside.

- **Siege ladders** (`LadderCommand`, `EconomySystem.Ladders.cs`, `Ladder`, `BlockType.Ladder`): workers and sappers
  raise a ladder against a wall, a tower or a cliff. It is placed by dragging from its foot onto the face: the foot is
  the column the drag starts in, and it leans on the next column along whichever of x and z the drag goes further in
  (`LadderFace`). The top (the level units stand at on the face) must be 2 to 10 levels over the ground at the foot
  (`Walk.MaxLadder`), and the foot column must be open from the ground to two levels over the top: no building,
  ground or trunk there, nor a city-state's town (`PlanLadder`); leaves in the way are pushed aside. The builders
  stand at the foot or beside it and put in a rung at a time from the bottom, each 1 second of work (`LadderRungTicks`,
  at the unit's work speed) and 2 wood (`WoodPerRung`) from the storage nearest it; with no wood left they stop.
  A rung (`BlockType.Ladder`) is not solid: units stand in it at the foot, see and shoot through it, and nobody
  stands on one. Once every rung is in, a unit at the foot steps straight on up it onto the top of the face, and one
  up there steps straight off onto the top rung and down to the foot (`Walk.ClimbsLadder`, `Walk.DescendsLadder`;
  never on a diagonal), so a ladder is a quick, cheap way onto a wall that does not break it, where a ramp is slow
  and costs stone; from a wall, sent on, units climb down the far side (see Climbing down under Moving). It is
  fragile:
  - An enemy standing on the top beside it (level with its top, in a column next to its foot) with none of the
    ladder's side up there throws it down after 2 seconds (`LadderPushTicks`; machines do not count either way), so
    the first ones up must hold the top for the rest to follow. A ladder being raised is thrown down the same way.
  - It falls when the top it leans on is gone (the wall knocked down under it, the cliff's edge dug), when the ground
    under its foot is gone, or when a rung is (something fell into it).
  - A ladder nobody is raising any more, not yet up, is taken down. A thrown-down ladder is gone: its wood is lost.
  - Anyone can use one, the enemy too: defenders on the wall can climb down it.

- **Mine galleries under walls** (`UndermineCommand`, `EconomySystem.Galleries.cs`, `Gallery`, `BlockType.Prop`, tests in
  `GalleryTests`): sappers (any faction's, no tech) bring an enemy wall down from below, where a plain tunnel runs deep
  enough that the wall stands. Sent at an enemy's finished wall section, gate or tower (the Undermine button, Shift+M, then
  a click on it), up to 3 of them (`GalleryCrew`; more sent at the same wall join it) dig a gallery square across it from
  their side:
  - *Digging*: from a mouth 5 columns out from the near face (`GalleryLead`) down a level a column to 3 levels under the
    wall's foot (`GalleryDepth`), then on under every column of the wall along the line (walls, gates and towers of the
    same owner, at most 5: `GalleryThick`) and the column to each side of it (`GalleryWidth`), so a stone wall with its
    facings is 9 columns. It goes at a third of a plain tunnel's pace (`GalleryDigPercent`), sapper bonuses counting. Under
    the wall they take out the ground the wall stands on and set a timber prop in its place (`BlockType.Prop`: solid, not
    dug by anyone else), 3 seconds of work and 4 wood each (`PropTicks`, `PropWood`) from the storage nearest it; with no
    wood they wait. The wall stands on the props. It cannot be planned through water, another building, or ground too
    steep for the way down (`PlanGallery`, `BestGallery` picks the one with its mouth nearest the sappers).
  - *Firing*: with every prop in they set them alight and walk back out 3 columns past the mouth (`FireBack`). 12 seconds later (`PropBurnTicks`)
    the props burn through and the wall over the gallery falls into it, undermined (`HitKind.Undermine`), leaving a breach
    3 columns wide that units walk through. The gallery is gone.
  - *Signs*: the wall's owner is told the moment a unit of theirs near enough or a listening post hears the digging
    (`GameEventKind.GalleryHeard`, as for burrowers under Fog of war); smoke pours out of the mouth and up along the wall's
    feet once it is fired, and the owner and anyone who has heard it are told how long the wall has
    (`GameEventKind.GalleryFired`).
  - *Counters*: any enemy of the diggers standing in the dug gallery before the props give way breaks into it (dug in to it
    from inside the town, or walked down through the mouth): the props are pulled and the ground rammed back in their place,
    and the wall stands (`GalleryEnd.Countermined`). Water in it soaks the props (`Flooded`). Killing the sappers stops the
    work; a gallery nobody has dug at for 90 seconds is given up (`GalleryIdleTicks`). How each ended goes to both sides
    (`GameEventKind.GalleryEnded`). All numbers are first guesses.

- **Siege towers** (`siege_tower` in `data/units.json`, `"siegeTower"`, `UnitDef.SiegeTower`,
  `EconomySystem.SiegeTowers.cs`, `Ladder.Tower`): a tall timber tower on wheels faced with hides, built at a siege
  workshop (Smelting; 30 food, 60 wood, 60 planks, 10 iron, 40 seconds), every faction. It is a machine (it never
  breaks, runs or bleeds), 400 hit points, armour 4 all over, arrows and other ranged piercing shots hurt it 75% less
  (`cover`), it walks at 1.5 and it does not fight. Pushed up into a column beside a wall, a tower or a cliff whose top is
  2 to 10 levels over the ground there (as for a ladder: `PlanLadder` from the tower's column, its foot level with the
  tower; of the four columns beside it, never a diagonal, the face with the highest top, east, west, south, north on a
  tie: `TowerFace`) and left standing there with no order, it lets its bridge down onto the top after 3 seconds
  (`TowerDeployTicks`, `TowerDeploying`): a ladder whose rungs fill the tower's own column (`TowerLadder`), so units at its
  foot climb through it onto the top and anyone up there climbs down it, the enemy too, exactly as on a ladder. Left
  standing a column short of such a spot (beside it or on a corner, level with it: `TowerStepTo`), it rolls the last step
  up by itself, so a tower sent at the wall itself gets there. Unlike a ladder:
  - it needs no builders and no wood, and goes up in one piece;
  - nobody throws its bridge down: an enemy holding the top beside it does nothing to it;
  - the bridge comes up the moment the tower is given an order to go, moves out of its column, boards a ship or is
    destroyed (and, as for any ladder, when the top it rests on or the ground under it is gone), so the way to cut it
    is to break the tower (or knock the wall down under the bridge);
  - with its bridge down it stands fast: it neither shoves the crowd round it nor is shoved (`UnitMovement._braced`).
  In the game a right click on a wall, a gate or a tower with siege towers selected rolls them up to its foot. Its unit
  panel says whether it is rolling, letting its bridge down (with the seconds left) or has it down, and how many
  blocks up; it is drawn with its drawbridge up on ropes and its storeys down inside one another while it rolls, four of its
  crew pushing; at the wall two of them wind the storeys up to the height of the top and the bridge drops onto it (`Detail/DetailedUnits.Machines.cs`;
  far away `UnitModels` `siege_tower`, `siege_tower_down`).
  Computer players: from Easy up a player that knows of an enemy wall keeps one (`SiegeTowersWanted`; Classic trains
  none), it marches with the waves (it counts among the soldiers though it fights nothing), and a wave held up by a wall
  or a cliff that has one pushes it to the ladder spot instead of having its sappers raise a ladder; once its bridge is
  down the wave's soldiers climb through it as up a ladder, and a tower still on its way, alive, is waited for up to 60
  seconds (`AiPlayer.Ladders.cs`: `WaveTower`, `TowerTravelTicks`).

- **Dams** (`DamCommand`, `SluiceCommand`, `EconomySystem.Dams.cs`, `Dam`; the design doc's "Place: ... dams" and
  "Flood: breaching a dam or bank sends water into lower dug areas"): workers and sappers build a wall of rammed earth
  (`BlockType.Soil`) across water or a dug channel. It is drawn from bank to bank like a bridge: both ends must be
  ground to stand on, at most a climb apart, and its top runs level at the higher end's standing level (`PlanDam`).
  Each column in between is filled from its bed (the first solid block under any water) up to a level under that, so
  units walk across on top at the height of the banks; ground already that high is left as it is. At most 32 columns
  (`MaxDam`) and 12 blocks a column (`MaxDamFill`), and the whole dam must fit (every column with headroom, no
  building or city-state's town on it) and hold something: a column two or more deep. The builders fill the columns
  in order from the end it was drawn from, each from the bed up, tipping earth down from the bank or the finished
  dam beside it, 2 seconds of work and 1 stone a block, as for a ramp (they stop when the stone runs out, and a dam
  nobody builds any more is dropped, what is built staying). The water a block goes into is pushed out.
  - **The sluice**: the column with the most blocks (nearest the middle of those as deep) is built of timber boards
    (`BlockType.Planks`) instead. Once the dam is done its owner opens it at any time, from anywhere
    (`SluiceCommand`; in the game, with units selected within 24 columns of it): every board under the top one comes
    out, and water on either side flows through into lower ground on the other (see Floods under Natural hazards),
    so a channel dug dry beside a river, or an enemy's tunnels below it, can be flooded at the moment of your
    choosing. The top board stays, so the way across stays open. Shutting it puts boards back into every open block
    of the gap, through the water, and is refused while anyone stands in it; water already through stays where it
    is. Nobody else can open or shut it, and the boards are not dug.
  - **Breaching**: the earth is plain ground. Anyone digs it away (workers and sappers, a dig area across it), and
    once a block beside the water and below its top is gone, the water pours through as from any bank.
  - Computer players open their sluices and breach rivals' dams on rival units below (see Dams under Computer
    players); they do not build dams.

`DamTests` checks dams: workers dam a river two deep from bank to bank, a column at a time from the bed up and a
stone a block, with timber boards in the middle column, and a spearman who could not cross walks over it; with the
river dug dry beyond it the dam holds the water back, only its owner opens the sluice, the water pours through
into the dry channel, and shutting it puts the boards back through the water; the sluice does not shut on a unit
in the gap; an enemy sapper digging into the dam lets the water through; a dam needs banks, water and room, and
workers or sappers, a dam nobody builds is dropped and its sluice does not open before it is done; and the commands
are logged and the same inputs give the same state.

`LadderTests` checks siege ladders: workers and sappers raise a ladder up a cliff 5 levels high a rung at a time
from the bottom, 2 wood a rung, and a spearman who could not climb the cliff climbs it onto the top and back down;
a ladder against a wooden wall brings an enemy spearman onto the wall and down the far side; a defender on the top
beside it throws it down after 2 seconds unless one of the attackers holds the top too; it falls when the top it
leans on is dug away; a plan needs a face 2 to 10 levels up beside the foot and room over the foot, soldiers do not
raise ladders, and one nobody raises any more (the wood ran out) is taken down; and the command is logged and the
same inputs give the same state.

`RampTests` checks ramps: workers heap a ramp up a cliff 5 levels high from the foot up, a column at a time and a
stone a block, and a spearman who could not climb it walks up it; a ramp to a wooden wall brings an enemy spearman
onto the wall and down the far side; builders stop when the stone runs out; a plan needs a top 2 or more levels up,
a column of room for each level and no building on the way, and is laid straight; the enemy digs a ramp away; and
the command is logged and the same inputs give the same state.

`BridgeTests` checks bridges: workers bridge a river too deep to wade, a column at a time from the near
bank, and a spearman who could not get across walks over it; the enemy crosses it too until a spearman
knocks out its end column, which cuts the way; the deck runs level at the higher end and skips ground; and
a bridge stops where the wood runs out.

`CombatTests` has the issue's checks: each counter wins its matchup at equal cost from either side of the
field, archers on a hill beat the same archers below whichever side the hill is on (on the flat, where
arrows land is down to chance, so the check is over six matches), mages break a packed block of spearmen
that beats them spread out, and sappers bring a house down more than twice as fast as spearmen of the same
cost. `ArmourTests` checks armour: a helmet and mail take more than a quarter off a sword's average hit and
the head hurts most, slash, pierce and crush differ against the same armour and only slash and pierce
bleed, archers on a hill land over one and a half times the share of head hits, uphill blows find the legs, a shield stops
hits from the front and none from behind, and healing mends the worst wound first. `BleedingTests` checks
bleeding: a wound loses hit points each second until it clots, slash and pierce bleed 40% of their damage and
crush none, bleeding kills and credits the cutter (or stops at 1 with `"kills": false`), a grievous wound
kills untreated, a battle priest stems bleeding at once and sees to the bleeding first, home binds wounds,
a bleeding unit leaves a trail that fades in a day and three times faster in rain, digging or flooding a
stained block clears it, blood stays under the cap in a 1,000-unit battle, and a wolf follows a fresh trail
past its leash to the bleeding unit while ignoring old trails and wild ones. All the numbers are first
guesses for playtesting.

## Field works

Soldiers throw up quick works where they stand (`CombatSystem.FieldWorks.cs`, `FieldWorkTests`). Every faction can, with
no tech and no goods: foot soldiers who fight (line and heavy infantry, archers and other shooters, sappers and casters) dig;
riders, machines, boats, flyers, colossi, illusions and the wild do not. Each soldier builds its own piece, 3 columns across,
facing the enemy, so a line that digs in throws up a line of works. The numbers are in `fieldWorks` in `data/roles.json`.

- **The works** (`FieldWorkKind`):
  - *Stakes* (6 seconds): sharpened stakes 1.5 columns in front of the digger. A rider or ground monster (not a flyer or a
    boss) that runs onto stakes of a side it is hostile to takes 12 damage as bleeding, loses its charge (a tusker's gore run
    and any charge called) and is held to 20% pace for 2 seconds; it is not hurt again until that has worn off. Foot
    soldiers pick their way through at 60%.
  - *Trench* (10 seconds): dug where the soldier stands. Its side's units in it take 40% less from shots and blasts; enemies
    crossing it walk at 55%.
  - *Barricade* (8 seconds): a wicker breastwork a column in front. Its side's units in it or up to 2 columns behind take 30%
    less from shots and 15% less from blows; enemies climbing it walk at 45%.
  - *Camp* (12 seconds): a tent and a fire where the soldier stands. Its side's units within 4 columns heal and rest as at
    home (`AtHome`) while out of the fight.
- **Building**: a digger stops and works a tick of work each tick, pausing while it fights, sleeps or is stunned. One that
  walks more than a column off, is given an order or a job, breaks or dies leaves the work half done; it crumbles in 30
  seconds unless a soldier of its side digs in on it again (`Digging`, a soldier taking up a half-done work of the same kind
  within a column). A finished work stands 4 minutes, then sinks away, and is worn down by the enemy on it (30 hit points:
  a point a second for each enemy treading it, 8 for each rider stopped by stakes). A side has at most 32 works standing;
  digging a new one when it has more drops its oldest. Works are not blocks: nobody is walled in or walled out, they slow
  and hurt instead.
- **Which work suits** (`SuitedWork`): stakes if riders are at least 30% of the enemy weight (`ArmySystem.BracePercent`), a
  trench if shooters are at least 40%, otherwise a barricade.
- **Players**: Dig in (Ctrl+Shift+D, the Dig in button) sets the selected soldiers digging the work that suits the enemy
  soldiers they see within 30 columns, facing their middle (or the way the camera looks when none is in sight); the Works
  button beside it picks the work instead (suited, stakes, trench, barricade, camp). `DigInCommand`, logged as `dig-in`.
- **Armies** dig in on their own (`ArmySystem.DigIn.cs`, the *Dig in* tactic of adapting to the enemy): see
  [Armies](#armies).
- **Computer players** from Easy up (`AiPlayer.FieldWorks.cs`): when at least 3 rival soldiers are coming at a town hall
  (on the move or after a target) from 32 to 56 columns away and none is nearer, its idle soldiers at home dig in the work
  that suits them, facing them. Its defenders then hold their works while the rivals come: shooters stay in them, melee
  until a rival is within 5 columns (`HoldsWork`). Hard's defence leaves them there too when the rivals it is meeting are
  within 56 columns of the work (`HoldsWorkAgainst`); before, it called the diggers off at once and almost no work was
  finished.

## Automation

`src/Sim/Automation/AutomationSystem.cs` runs each tick, right after the tick's commands. It gives the
same commands a player could, through the same code, so a game replayed with automation turned off and
its commands played back ends the same. An order of the player's always comes first.

- **Automatic workers** (`AutomateCommand`, J; `AutomateAllCommand`, Shift+J): once a second an
  automatic worker with nothing to do takes the nearest job it is needed for, in this order: take what
  it carries to storage; build a site that can use another builder (one, plus one for every 30 seconds
  of building); work a farm with a free place (or else carry an orchard's baskets in); keep a smelter going while there is something to smelt;
  otherwise gather within 40 columns what is needed most, or, once nothing is left to gather that close,
  the nearest of anything within 128 columns. Food and wood are wanted 3 parts each and
  stone 2 (iron ore and coal 1 each once you have a smelter; a forest fire's charred stumps count as coal), spread over the workers already on each;
  food counts four times as much while you have less than 30 food, and a good
  you have 500 of hardly at all. A worker the player orders to move, stop or fight waits for orders
  until it is given work again or made automatic again. A job given up within 15 seconds without
  anything done is not given out again for a minute, and the worker who gave it up keeps away from the
  ground within 8 columns of it for that minute too, since the rest of a pit or ledge it couldn't get to
  is most likely out of its reach as well. A worker that gives up again and again is most likely stuck,
  in a pit say: from its second failure in a row it waits 10 seconds before looking again, then 20, 40
  and at most 60, instead of switching between idle and working.
- **Automatic caravans** (#393; `AutomationSystem.Caravans.cs`): J makes selected caravans automatic too, and Shift+J
  covers caravans like workers (those you have, and those trained while it is on). Once a second an idle automatic
  caravan looks at every place it may trade: each city-state town not held by an enemy of yours (a player you have
  no truce with) and not at feud with you, and each trade deal partner's finished town hall far enough off to pay
  (see [Trade deals](#trade-deals)), where your storage holds a whole load you can spare. It takes the one with the
  fewest of your caravans already trading there, so caravans spread over the routes; ties go to the shortest route,
  then to towns before halls, then the lowest id. It then trades there as if you had sent it. An automatic caravan
  never takes a load that would leave you with less than 100 of that good (`EconomySystem.CaravanReserve`): it waits
  on its route instead, so trade never empties the town. Moving or stopping it holds it until it is made automatic
  again or sent to trade; one you send to a route by hand keeps that route. Computer players don't use automatic
  caravans (they run their own, below).
- **Work priorities** (`PriorityCommand`, `DefaultPriorityCommand`, Ctrl+J): each worker has a priority
  list, the kinds of work it takes on its own, top first: build, farm, smelt, supply storehouses (below), gather what's needed most
  (the rule above), or gather one good (food, wood, stone, iron ore or coal; iron ore and coal then even
  without a smelter). An idle automatic worker still takes what it carries to storage first, then goes
  down its list and takes the first kind of work there is some of (the nearest site, farm or smelter, or
  within 40 columns for gathering, or 128 once nothing is closer); work left off the list it never takes on its own. A worker without a
  list of its own follows its player's default list, and so do the workers they train; the default starts
  as build, farm, smelt, supply, gather what's needed (supply only finds work once a storehouse has supply rules). A new list
  counts from the worker's next job. Lists are part of the game state.
- **Repeat** (`RepeatCommand`, P): a building on repeat queues each unit it finishes again as soon as
  there are goods for it and a minute's food left for everyone (but a hero, who is one of a kind).
- **Houses and farms**: a player whose workers are all automatic (Shift+J) also gets buildings: a house
  when the units waiting to be trained would fill the housing, and a farm when food runs short (less
  than 100 plus two minutes' worth), no farm has a free place and there are fewer farm places than a
  third of the workers. They go on the nearest free spot within 24 columns of the town hall, keeping 3
  columns in front of every door clear, and the automatic workers build them.
- **Rebuild orders** (`RebuildCommand`, Shift+P, `AutomationSystem.Rebuild.cs`): with them on, each finished
  building of yours that is destroyed (knocked down, undermined, collapsed or burned; not one that is
  captured) is remembered as a ruin and drawn as a pale ghost where it stood. Every 2 seconds automation
  looks at it: while an enemy is within 12 columns of its middle nothing happens; while rubble lies on its
  footprint, idle automatic workers with build on their priority list clear it (at most 2 on a ruin, only
  when no site wants a builder, highest rubble first); then, once you can pay, it places the building again
  as a site, through the same command you would give, and the automatic workers build it like any site. A
  wall, gate or tower comes back at its first tier; bridges and a stone wall's facings are not remembered.
  A ruin is forgotten when someone builds on its spot, when it is no longer yours to build, after 10
  minutes without being rebuilt (a crater where it stood, say), or when you turn rebuild orders off. Without
  automatic workers the rubble stays until you clear it yourself.
- **Take cover** (issue #439, `TakeCoverCommand`, the Take cover button of the work priorities menu,
  `AutomationSystem.Cover.cs`): on from the start for every player, computer players too. Once a second an automatic
  worker (not one the player holds, not aboard a ship, not running away, not called to arms by a bell) looks for
  danger: an enemy fighter the player can see within 10 columns and 6 levels of it (`DangerRadius`, `DangerHeight`;
  not workers, caravans, carts, wild game, beaten monsters or a neutral city-state's guards; a wild monster counts only
  while it is going after something, so a pack at home by its den is left be).
  Finding one, it drops its job, keeps what it carries, and walks to the player's nearest finished storage building
  (a town hall or a storehouse) with no danger within 10 columns of it, and waits there, **taking cover**. Once no
  danger has been near it, nor near the place it ran from, for 10 seconds (`AllClearTicks`), it goes back to work by
  itself; after a minute under cover (`MaxCoverTicks`) it goes back once none has been near it alone, and keeps away
  from the place it ran from for a minute. A shelter that comes under attack sends it on to the next safe one (at most every 3 seconds); with nowhere
  safe it carries on as it would have. While take cover is on, automation sends no worker to a site, farm, smelter,
  workshop, storehouse or quarry with a danger within 10 columns of it, nor to gather within 10 columns of one. Any
  order of the player's ends a worker's cover, and a worker the player sends to work stays at that work whatever
  danger comes, until it is done. Turning take cover off sends every worker taking cover back to work. The unit panel
  says "taking cover at the town hall until it is safe". All numbers are first guesses.
- **Keeping clear of dens** (`AutomationSystem.Dens.cs`, found playtesting issue #702): automation sends no
  automatic worker to gather a block when the straight way from the worker to it passes within a wild lair's guard
  and 3 columns more (`DenMargin`) of a den the player has seen, whose lair is not cleared and whose pack is still
  out. Herds of deer are not shunned, and once the monsters spare the player's workers (Beast lore) no den is. The
  straight line is a guess at the way the worker walks. Before this, a governed town whose near woods were cut sent
  worker after worker past the wolves by its start and lost one every 20 to 30 seconds.
- **Wood when a den is in the way** (`AutomationSystem.GovernorWood.cs`, issue #720): a den counts as keeping the
  player's workers from the woods when it turned one back from a wood block in the last 20 seconds and no worker of
  theirs has found wood to cut since (`DenBlockingWood`). A governed town with less than 200 wood then puts up a
  forester's lodge after its houses and food: at least 10 columns from the hall, the way there clear of known dens,
  with room for 6 saplings; a second once the first is fully worked. Automatic workers leave a lodge alone, so the
  governor sends the town's workers there itself, one each look (idle ones first, then a spare gatherer), and lets
  them go back to other work once the town has 600 wood. The trees grow by the town and its wood cutters fell them.
  The report names the den ("Saving for a house: 20 more wood (the wolf den at 171,216 keeps the workers from the
  woods)", "Planting trees at the forester's lodge: ..."), says "Short of wood: ... Clear it to cut there" when no
  lodge can be built, and an alert points at the den once. The governor sends no soldiers at the den. First guesses.
- **Supply rules** (`SupplyCommand`, the Keep stocked buttons of a selected storehouse or town hall,
  `EconomySystem.Supply.cs`): a storage building of yours can be told how much of each good to keep (25,
  50, 100 or 200 from the buttons; up to 500). Workers on supply duty there fetch the good it is shortest
  of (counting what the others on duty are already bringing) from your nearest other storage that can spare
  it, a load at a time, and never bring more than is missing. A storage building spares what it holds beyond
  its own rule for that good, so two storehouses with rules never strip each other. Right clicking a storage
  building that has rules with workers puts them on supply duty: they stay there, waiting when there is
  nothing to fetch, until given other work or until its rules are cleared. Automatic workers with supply on
  their priority list (it is on the standard list, after smelt) take the duty on their own, at most 2 at a
  time on one building, and go back to other work once there is nothing to fetch. Costs are paid from the
  storage nearest the work, so a forward storehouse kept stocked with stone pays for the walls going up
  beside it; it is also there for raiders to capture or burn, and a captured one loses its rules. Carts (see Carts
  under Economy) do this duty and nothing else, 20 goods a load.
- **Town governor** (`GovernCommand`, the Governor buttons of a selected town hall or Shift+U,
  `AutomationSystem.Governor.cs`): a town hall of yours can be given a governor with a focus, Growth, Army
  or Defence, or none (Off). Every 2 seconds the governor looks over its town, the ground within 24 columns
  of the hall, and gives the orders you would. It makes your idle workers there automatic (not ones you held
  with an order of your own). If no site of yours in the town is still going up, it places the first
  building wanted: a house when fewer than 4 places are free in your housing, a farm on the same rule as
  above, then a quarry when stone runs short (any focus: once you have 8 workers, less than 40 stone and no
  quarry in the town; issue #317), then what its focus wants. Growth wants a storehouse at least 12 columns out once you have 10
  workers, then a smelter once you have 20 iron ore; Army wants a barracks; Defence wants a barracks, then a
  watchtower at each of the four corners 10 columns out from the hall, the corners that face the most dry land
  (out to 32 columns) first, since enemies on foot come that way and not across water. The governor (and the
  houses and farms put up for all-automatic workers) plans its town so it never boxes itself in or gets in your
  way (issue #51, `AutomationSystem.TownPlan.cs`). Every building is given room for every upgrade (a hall to a
  castle keep, a house to a manor), on ground level enough to grow onto (not on a cliff's edge or a slope), with a
  street 2 columns wide between buildings once both have grown (1 column beside a farm, which is walked across, or
  a wall or tower). It never builds over a road, anyone's. And it keeps the town open: once everything has grown,
  every door that could be walked to from the town's other doors still can be, and so can the new building's own
  (units step a block up or down at most), so nothing it puts up shuts in a door, blocks a gate or closes a pass.
  **A site nobody is building** (`AutomationSystem.SiteCalls.cs`, `SiteCallTests`): an automatic worker only looks
  for work when it has none, and one cutting a wood that never runs out always has some, so a house laid while
  every worker gathered could stand untouched for minutes, and for good in a town whose housing was full, which
  trains nobody new who would build it; the governor, laying one building at a time, then laid nothing more. So on
  each look, when a site or an upgrade of yours in its town (within 48 columns of the hall) wants a builder and has
  none, none of your units is building anything, and none of your automatic workers that build is idle (it would
  take the site at its next turn), the governor sends the nearest of your automatic workers that is gathering with
  empty hands to build it, if its priority list puts building before that gathering (the standard list does); with
  nobody gathering, the nearest worker at a farm or a quarry instead (a town of farmers and quarry workers otherwise
  left its castle keep without a builder for good). One
  worker, and only while nobody builds: a builder goes on from one site to the next by itself, so a wall laid in
  forty stretches calls one worker, not forty, and the rest of the work is left to whoever comes free. Left at
  their work: workers you hold, workers you sent to their work yourself (they keep at it until it is done) and
  workers with a load, which would stay out of your stock for as long as they built. A site workers gave up on for
  now, and one in danger with take cover on, calls nobody. A town with no governor is yours to run: its sites wait
  for a worker to come free, as before.
  **Gathering for the plan** (issue #51, `AutomationSystem.GovernorGather.cs`, `GovernorGatherTests`): an automatic
  worker picks what to gather only when it has nothing to do, so a governor saving for a barracks short of stone could
  wait for good while every worker cut wood it had plenty of. So on each look while it is saving up for a building
  short of a good workers gather (food, wood, stone, iron ore, coal or gold), when fewer than a third of the town's
  gatherers (at least 2, `PlanGatherers`) work that good, the governor moves one more over, one a look: the worker of
  the good with the most of the town's gatherers on it (and more than on the good wanted, plus one) nearest the hall.
  Only an automatic worker gathering block by block (not at a quarry, a farm or a lodge) with empty hands, whose
  priority list gathers what is needed and names no good of its own: a worker told to cut wood keeps cutting wood.
  Food gatherers stay while you have less than 200 food (`PlanFoodSpare`), and the last one always. It goes to the
  nearest free quarry or mine of that good, else to the nearest block of it. Left alone, as for calls to a site:
  workers you hold, sent to work yourself, taking cover or on their way to another town. Once the building is paid
  for they stay at the new good until the next shortfall moves them on. The numbers are first guesses for playtesting.
  **Food and goods to spare** (issue #726, `AutomationSystem.GovernorGather.cs`, `GovernorPlentyTests`): playing a
  spread of seeds, most governed towns held 4,000 to 8,000 food by minute 30 with 24 of their 30 workers farming,
  while the stone their next hall waited on came in from three quarrymen. So while a governed town holds 1,000 food
  or more (`FarmPlenty`) its farms take no new workers and are not upgraded, and a governor saving up may move a
  farmer too (counting farmers as food gatherers). When it is not saving, on each look it moves one gatherer (a
  farmer, or one gathering block by block) off a good the town holds 2,000 or more of (`Glut`) to the good most
  needed, while that good is under 500: the first, most needed first, with a free quarry or a block in reach. Once
  food runs under 1,000 the farms fill again. First guesses for playtesting.
  **Quarries for the hall** (issues #726 and #51, `AutomationSystem.GovernorWalls.cs`, `GovernorPlentyTests`,
  `GovernorGrowthTests`): a governed town with 8 workers (`QuarryWorkers`) and less stone than its hall's next tier
  takes puts up its first stone quarry while it is still filling up, so stone is coming in by the time it saves for
  the upgrade (not while the hall is being upgraded). While it saves for an upgrade short of stone it puts up a
  second as soon as the first is built (`SavingQuarries`), worked or not, and a third (`GoalQuarries`) once every
  quarry it has is fully worked, while all their places come to no more than a third of its workers.
  **Walls** (issue #317, `AutomationSystem.GovernorWalls.cs`): once a Defence governor wants nothing else
  (its barracks and watchtowers are up) and you have 12 workers, it walls the town: a square 28 columns out
  from the hall's middle, just outside the town, so nothing it builds stands in the way. It lays a side at a
  time, as your wall tool would (barriers, or your faction's own wall, on every free column, built by the
  automatic workers), with a gate 3 columns wide in the middle of each side laid first. The side toward the
  threat goes up first: the side facing the nearest enemy building you have seen, then the sides facing the
  most dry land (16 columns beyond). A side that is mostly water, or off the map, is left open. It lays a side
  only when it can pay for all of it, and the next once no wall site on the ring is still going up; a column
  that loses its wall is laid again the same way.
  **Work camps** (issue #51, `AutomationSystem.GovernorCamps.cs`, `GovernorCampTests`): any governor watches where its
  town's workers gather. When at least 3 of them (`CampWorkers`) cut, dig or pick within 12 columns of each other
  (`CampGroup`), at least 18 columns from the nearest storage (`CampFar`) and within 48 columns of the hall, it puts a
  storehouse by them (within 8 columns of the middle of their work, `CampSlack`), so they stop walking every load back
  to the hall. In Zones mode it goes only where an industry zone has room there; in On mode anywhere but a keep-clear
  zone. It comes after a house, a farm and a quarry, before what the focus wants, and a town has at most 4 storehouses
  (`CampMost`). Its goods are carried out to it like any far site's. The numbers are first guesses for playtesting.
  **Strengthening the wall** (issue #423, `AutomationSystem.GovernorStrengthen.cs`): a governor that walls its
  town also upgrades that wall, the ring of a Defence governor, the side toward the enemy of another governor in
  On mode, or the wall zones in Zones mode; walls you laid anywhere else are left as they are. Once nothing else is
  wanted, you have 12 workers and every column of its lines is laid, it upgrades a tier at a time: every column to
  wooden wall (and gates to wooden gates) before any to stone, in the order the sides were laid (toward the enemy
  first), with at most 6 sites of upgrade waiting at once (a column going to stone counts as 3, for its two
  facings). It pays only out of what you can spare: 100 wood, and for stone 60 stone, stay in hand after each
  column, so it never saves up for the wall and what the town needs comes first. Stone needs masonry, which stays
  your choice: once a wall of a Defence governor's town waits on it, masonry is recommended in the research alert.
  **Upgrading the town** (issue #445, `AutomationSystem.GovernorUpgrades.cs`): a governor (Zones or On) also grows
  its town's buildings, one at a time. Once nothing else is wanted (no building waiting for goods, no wall still to
  lay), no site in the town is going up, you have 12 workers (or the town's housing is full, so it could train no more) and nothing else in the town (walls aside) is being
  upgraded, it upgrades the first building wanted, in its focus's order: Growth looks at the hall, houses, farms,
  smelters, storehouses, then barracks; Army at barracks first, then the hall, houses, farms, storehouses and
  smelters; Defence at storehouses (a warehouse cannot be captured or burned), barracks, the hall, houses, farms
  and smelters. The hall is always worth growing (a great hall, then a castle keep, then a citadel once there is cut
  stone to spare: a governor puts up no mason's yard itself); a house only while fewer than
  8 places are free in your housing; a farm while every farm place is worked and the town holds under 1,000 food; a barracks under Army or Defence, or
  for a Growth governor in On mode keeping its guard; a storehouse under Defence or once you have seen an enemy
  building; a smelter while 40 iron ore waits in store. Of a kind, the one nearest the hall goes first; one with no
  room to grow is passed over, and a tier you lack the tech for (masonry for a manor, a castle keep, a citadel or a
  fortress) waits. In
  Zones mode the grown building must stay wholly inside a zone of its kind (the hall needs none), and in any mode
  nothing grows onto a keep-clear zone. It pays only out of what you can spare, as for strengthening the wall: 100
  wood, and 60 stone when it takes stone, stay in hand after paying. The automatic workers build it like any
  upgrade. All numbers are first guesses for playtesting.
  **Growing once staffed** (issue #51, the build order: `AutomationSystem.GovernorGrowth.cs`, `GovernorGrowthTests`):
  once the town has all the workers its focus wants (30 for Growth), or its housing is full, a governor that found
  nothing else to do no longer only waits for spare goods: it picks the next upgrade the same way and saves for it,
  its report saying "Saving for a great hall: 130 stone short", moving gatherers onto the good it lacks, and orders
  it as soon as it can pay (keeping any reserve you set) rather than once there is 100 wood to spare. While a stone
  goal is short it wants a quarry until it has the goal's stone plus the reserve in hand, not only under 40 stone,
  and while every quarry it has is fully worked it puts up another, up to 3 (`GoalQuarries`), while all their places
  come to no more than a third of its workers (issue #726: a great hall took six and a half minutes to save 106
  stone with three quarrymen and no stone in reach). If the hall has no room to grow into its next tier (raised
  ground or a building beside it) and the town has nothing else to grow, the report says "No room to grow into a
  great hall" (`GovernorTask.Cramped`) rather than "Watching".
  A goal that needs a good no worker gathers (cut stone for a citadel) is passed over. While its upgrade goes up the
  report says "Upgrading to a great hall". Once the hall's next tier waits on a tech (masonry for the castle keep),
  that tech is recommended in the research alert, and researched for it if you let the governor research. Found by
  playtesting: a town at its 30 workers built nothing more for the rest of the match while wood piled up past 2,000.
  A farm being upgraded now gets its builders: only builders count toward how many can work on a site or an
  upgrade (`AutomationSystem._builders`), so the farm's own farmers no longer fill its one builder's place and hold
  the upgrade, and every one after it, at its start for good.
  Iron for it: iron counts as a good the town can make once you may build a smelter, so the castle keep's 10 iron is
  saved for too. While the goal is short of iron the governor puts up a smelter if the town has none (then a mine
  by ore, as for any smelter), its gatherers dig iron ore, and the report says "Saving for a castle keep: 10 iron
  short". Without Smelting it says "Waiting for you to research Smelting" instead of "Watching". Found by
  playtesting: a town with its great hall sat "Watching" for the rest of the match, 24 of its 30 workers farming
  5,000 food, because nobody dug ore without a smelter nor built a smelter without ore.
  **Roads** (`AutomationSystem.GovernorRoads.cs`, `GovernorRoadTests`): once you have the Roads tech, a governor (Zones
  or On) paves its town, every 20 seconds (`RoadTicks`) when no building, blueprint or wall was ordered that turn and you have 8 workers
  (ahead of upgrading the town and strengthening the wall, which would otherwise spend the stone down first),
  one road at a time, as your road tool would (1 stone a block). First a road from the hall to each finished storehouse
  of the town, then from the town's nearest storage to each quarry, mine and smelter, nearest the hall first; then a
  **link road** to your nearest other finished town hall within 192 columns (`LinkFar`), straight from hall to hall in
  stretches of at most 60 columns, laid from the hall with the lower id, so the governors of both towns lay the same
  road and never two. A road that would lay fewer than 6 new blocks is left, and none is laid over a wall or tower of
  yours (a gate is fine), a hazard, bog or quicksand, or a homes, farms, industry or military zone you painted (that
  ground is kept for its buildings); water and buildings are stepped over, so a river leaves a gap. It pays only out of
  spare stone, 100 kept in hand, and waits for the stone rather than paving something further down the list. Nothing
  is remembered: a road cut or dug up is laid again. The numbers are first guesses for playtesting.
  **Staffing the towns** (`AutomationSystem.Staffing.cs`, `StaffingTests`): with two or more governed towns, your
  workers are shared out between them, so a new town is worked by its own people at once. Each governed town wants its
  focus's workers (below), and is short by that less the workers in it (one on its way there counts for it). Every 10
  seconds (`StaffTicks`) the town short by the most (not one with danger by its hall, nor one workers lately failed to
  reach) takes workers from the town short by the least, while the two differ by at least 2 (`StaffGap`): half the
  difference, at most 4 at a time (`StaffMoves`). Only automatic workers that gather or have nothing to do go (not
  builders, farmers, haulers or those on supply duty, nor ones you hold, taking cover, called to arms or sent to work
  yourself), nearest that town first. Each walks to the town's hall and, once within 24 columns of it, finds work there
  as any automatic worker would. One that stops short (no way there) or is still walking after 3 minutes looks for work
  where it is, and no worker is sent to that town for 5 minutes; one that meets danger on the way takes cover. Any order
  of yours ends its walk. The unit panel says "on its way to work in another of your towns". With one governed town
  nothing is sent anywhere. The numbers are first guesses for playtesting.
  The hall trains workers up to 30
  (Growth), 15 (Army) or 20 (Defence); with two or more governed towns, your workers may grow to what they all
  want together, and each governed hall trains only while its own town is short. Under Army or Defence each barracks in the town with nothing queued
  trains a soldier: Army the fighting type (line, heavy, ranged or cavalry; none that costs clan honour) you have fewest of, Defence the
  ranged type you have fewest of, or spearmen until it has archers. Soldiers wait while a wanted building
  waits for goods. No governor researches unless you let it: research stays your decision, and the techs its
  focus needs are recommended to you in an alert instead (see Research recommendations below). The **Governors
  research** button in a governed hall's panel (`GovernorResearchCommand`, for all your towns; on in an automated
  start, issue #702) lets them: a tech that follows a governor's focus (Farming first) is then researched once you can
  pay for it, keeping your reserves, whenever nothing is being researched or queued. Nothing is
  trained without room in the houses and a minute's food left for everyone. With a governor in your town hall, the houses and farms for all-automatic workers above come
  from the governor instead.
  **Food without farms** (`AutomationSystem.GovernorFood.cs`, `GovernorFoodTests`, issue #702): while food is short
  (under 100) and no farm can be built (Farming not researched), the governor puts up the food buildings that need no
  tech: a hunter's lodge by the den of the nearest herd of deer you have seen within 48 columns of the hall (with more
  than 2 deer and no lodge of yours already hunting it), else, every 30 seconds, it looks for room for a fishing hut at
  the water's edge in the town. A storehouse goes up by one standing 18 or more columns from storage. One at a time,
  none while one of them has a free place or is going up, at most 3 in all. Automatic workers staff them as any quarry.
  **The steward's report, reserves and rebuilding** (`AutomationSystem.GovernorReport.cs`, `ReserveCommand`,
  `StewardTests`): the governor finds where its next building goes even before you can pay for it, then saves up for
  it (soldiers wait meanwhile, as above). Every look it notes what it is doing, for the hall's panel: building, saving
  for a building (the good it is short of, how many more, and whether only because of your reserve), putting back a
  building the town lost, walling, upgrading, strengthening the wall, paving a road, or nothing wanted; with the
  workers it has and wants. With nothing else to say it tells you what the town waits for (issue #702): **waiting** for
  Farming while food is short and no farm can be built (and gatherers are moved to any food in reach), or **saving for
  a worker** the hall wants (the good and how much more, with gatherers moved over to it as for a building). The note decides nothing and is not part of the match's state. **Reserves**
  (`ReserveCommand`, the Keep in reserve buttons, `PlayerEconomy.Reserve`, 0 to 5000 of each good): your governors
  never spend below them, on buildings, upgrades, walls, roads or training (the 100 wood and 60 stone kept for upgrades
  and walls, and the 100 stone kept for roads, become your reserve where it is more), and nor do rebuild orders, the
  houses and farms of all-automatic workers, or automatic caravans (which keep 100 or your reserve, the more). Your own
  orders, standing market orders and repeat training are yours and pay as before. **Rebuilding**: a finished building
  that is destroyed in a governed town (within 48 columns of a governed hall of yours, the nearest hall where two reach)
  is remembered as a ruin and put back as rebuild orders would, even with rebuild orders off, while that hall stands with
  a governor; a building you take down yourself is not, and the hall itself is not (put back only by rebuild orders).
  Turning rebuild orders off keeps a governed town's ruins. The numbers are first guesses for playtesting.
  **Town guard**: soldiers you hand to the governor (Shift+V or the Defend the town button with soldiers
  selected, which picks your nearest governed hall, or Alt+right click on the hall: a guard order on it)
  defend the whole town instead of only the hall. They fight enemies within 24 columns of the hall and let
  one go only past 30; with nothing to fight, the governor sends each after the enemy in the town nearest
  to it that you can see (any of your units or buildings seeing it will do, so a raider out of the guards'
  own sight is still caught), except beaten monsters and a neutral city-state's guards. With the town clear
  they **keep watch** (issue #316, `CombatSystem.TownWatch.cs`) instead of standing about the hall: those that
  shoot are posted on the towers of the town (a finished tower within 24 columns of the hall with a free post,
  the one nearest them), and hold them, shooting what comes within their reach rather than climbing down to
  chase; the rest, and archers the towers have no room for, walk **rounds** of the town, a ring of 8 points
  (corners and the middles of the sides) 8 columns out from the hall's sides, each starting at its own point and
  going on round the ring, so they spread round the town. An archer on its rounds looks for a free post at each
  point it reaches. A guard (town guard or not) on a wall, gate or tower fights only what it can reach from there.
  If the governor steps off they stay as plain guards of the hall (8 columns);
  any other order takes a soldier out of the town guard. The hall's panel shows how many it has.
  **Town defence** (`AutomationSystem.TownDefence.cs`, on for every governed hall until you turn it off with the
  hall's Town defence button, `TownDefenceCommand`): the governor looks after the town's safety itself, using only
  soldiers you can spare: fighting units standing idle with no order, not in an army, not heroes, not set to hold
  their ground and not drawn up in a formation. While its town guard is short of 4 soldiers (8 for Defence) it hands
  it the spare soldiers standing in the town (within 24 columns of the hall), nearest first. When it sees enemy
  fighters (any side at war with you, monsters too) within 40 columns of the hall it raises the **alarm** for 10
  seconds: the town guard on its rounds gathers at the point of its ring facing the nearest of them, so it meets them
  together, and archers climb free tower posts first. When the enemies it sees outweigh your fighting units in the
  town (a unit's weight is its hit points times the damage it deals a second, as armies size up a fight) it **calls
  for help**, at most once every 30 seconds: spare soldiers within 64 columns of the hall, nearest first, attack-move
  to the nearest enemy until the town's side outweighs the enemy by half again, and you get an alert saying how many
  came (or that nobody was near). If the town is still outweighed with all of those sent and you have allies (see
  Allies), it also calls your allies to help the town, as the Allies menu's Help my town does
  (`AllyCallCommand`), at most once every 2 minutes (`AllyHelpTicks`). Armies set to Defend the towns answer raids on
  their own as before.
  **Raid response** (issue #51, `AutomationSystem.GovernorRaids.cs`, `GovernorRaidTests`): once you have Watch bell,
  the governor **rings the hall's bell** itself when the enemies it sees within the bell's 24 columns of the hall
  outweigh your soldiers there but not your soldiers and the workers there together, the workers' blows counted
  twice as hard as the bell makes them. A raid the workers can turn is beaten at once; against a bigger one they keep
  to cover instead (see Take cover). The bell then rests its 2 minutes as when you ring it, and the called workers go
  back to work when the call ends. Once the alarm is over, the spare soldiers it **called to help stand down**: each,
  once idle, walks back to where it stood when called. One you gave another order to, or that went into the town
  guard or an army, stays where it is. With workers back from cover, repairs and rebuilding as before, the town goes
  back to work on its own after a raid.
  **Modes** (issue #326, `GovernCommand`'s mode, `AutomationSystem.GovernorModes.cs`): a governor is Off, Zones
  or On, with its focus in both Zones and On. Everything above is how it runs a town in either mode; on top of that:
  - **Zones**: you paint zones round the town (`ZoneCommand`, a rectangle at most 64 columns on a side): homes,
    farms, industry, military, wall or keep clear; painting none rubs zones out, and the zone last painted over
    a column is the one it is in. The governor builds only inside them, out to 48 columns from the hall, each
    building wholly in a zone of its kind: houses in homes, farms and orchards in farms, barracks, towers and
    listening posts in military, and the rest (storehouses, quarries, mines, smelters, workshops) in industry. A
    building with no zone of its kind is not built. A Defence governor puts its four towers in military zones,
    each in turn as near the next corner as it can. It lays no ring wall of its own: it lays a wall along each
    wall zone instead (along its longer side through its middle, on the columns still in a wall zone), with a
    gate 3 wide in the middle of a line at least 7 long, a zone at a time once it can pay for all of it.
  - **On**: full control. Anything wanted that has no room within 24 columns of the hall goes up out to 48.
    Beyond what its focus wants it builds a storehouse by the nearest iron ore or coal (at or just under the
    top of the ground, 24 to 48 columns out) once you have 10 workers and no storage within 12 columns of it,
    and a mine there once a smelter of yours is short of iron ore. Once you have 12 workers and have seen an
    enemy building, it puts a listening post 36 columns out toward the nearest, walls the side of the town
    facing it (a Defence governor walls every side, as above) and a Growth governor puts up a barracks and
    keeps 6 soldiers.
  - In both modes nothing is built on a keep-clear zone. Off is no governor at all.
  **Empire** (issue #328, `AutomationSystem.Empire.cs`): you choose where new towns go; the governor never founds
  one. A town hall you finish building gets a governor of its own (Growth, mode On) when another town hall of
  yours already has one; a player who runs their towns themselves (computer players too) gets none, and a hall
  put down at match setup or in test mode gets none. A town is one finished hall of yours and everything of yours
  within 48 columns of it (the nearer hall where two reach). The empire panel (F6, `AutomationSystem.Towns`)
  lists each town with its governor's focus and mode, its people and housing, the food in its stores and what it
  is building and training; its buttons change a town's focus (keeping its mode) or look at the town and select
  its hall.
  **Town sites** (issue #424, `Automation/TownSites.cs`, `TownSiteTests`): the game reads the ground for you and
  marks the best places it knows of for a new town; where to found one stays your choice. While the build tool
  places a town hall, or the empire panel is open, up to 3 sites are marked on the map (a pale gold beacon, the
  hall's footprint on the ground and a label naming its best goods, farmland last: "Town site 1: iron, wood and
  stone"), and the empire panel lists them
  with a button that looks at each (`TownSiteRenderer.cs`, `PlayerControl.TownSitesNow`). A site is scored by the
  goods within 20 columns of its middle, as far as you know the ground (with fog of war on, only the columns you
  have explored): tree columns (3 points each, up to 150 of them), bare stone on top (3, up to 100), iron ore (8, up
  to 60 blocks), coal (6, up to 60), gold (10, up to 40) and crystal (10, up to 40) in the top 3 blocks of the
  ground, berry bushes (20, up to 15), herb plants (20, up to 10), open water to fish (2, up to 100 columns) and open
  grass or soil (1, up to 300). The goods within 8 columns count once more at half those caps, so a site sits by its
  goods. A site needs 600 points (bare open ground gives 450), and is worth less the further it lies from your town
  halls: half 200 columns beyond 48. A town hall must fit there on ground you have explored, at least 48 columns from
  each of your town halls (finished, a site or a plan), 40 from any building you know of a side you are not at peace
  with, and 24 from a lair you have found and not cleared; sites keep 32 columns apart. It only advises: it gives no
  orders and changes nothing, so it is not part of the match's state. The numbers are first guesses for playtesting.
- **Stances** (`StanceCommand`, V): soldiers are aggressive (they chase what they see), hold their
  ground (they fight only what is in reach and never move to chase), or retreat when hurt (aggressive
  until down to a third of their hit points, then they hold their ground, and when hit away from home
  they walk back to the nearest town hall).
- **Auto-cast** (`AutoCastCommand`, J on selected casters; `AutoCastAllCommand`; `AutomationSystem.AutoCast.cs`):
  casters cast their targeted spells on their own at good moments, through the same commands a click gives. On
  from the start for every unit a player trains (`PlayerEconomy.AutoCast`, `UnitStore.AutoCast`); computer players
  turn it off, since they cast their own. Every half second, for each player with a caster on auto-cast, automation
  looks at the enemy fighters that player sees within 24 columns (and 8 levels) of one, and in this order: mages
  freeze an **ice bridge** over the water where it freezes at least 2 of them fast (see
  [Elemental combos](#elemental-combos)); they open a **chasm** on the line (across or along, through one of them) that catches the most of them, at least 3, and
  nobody else; failing that (and only for casters without a chasm, see below) they raise an **earth wall** across the way of at least 2 enemy melee fighters on the
  move at the player's archers and casters, 4 to 16 columns off (none closer), halfway between and square to the
  way they come, if earth rises on 5 of its columns; marsh shamans **flood** the line under at least 2 enemies who
  are not amphibious, with nobody on it who is not amphibious and not an enemy; enchanters cast an **enchanted
  sleep** on the spot catching the most enemy fighters not yet in the fight, at least 3; shadow casters cast **darkness** on the spot
  blinding the most enemy shooters, at least 2; runesmiths carve a **rune of warding** under the spot warding the
  most of the player's soldiers in a fight, at least 3. Terrain spells are cast only by casters already in range of
  the line (as many as are, and the mana pays for, up to a group of three), so none walks into the fight; they stop
  the caster, so a caster walking where the player sent it, or with orders queued, is left to its walk. The rest
  are cast where the caster stands without stopping it. Spells cost their mana and waits as when cast by hand. The
  thresholds are the computer players' own.

  **Holding a spell that would be wasted** (`Automation/CastSense.cs`, shared with the computer players): casters
  time their spells with the rest of the side's fighters round them (its own and its allies', within 32 columns of a
  caster) and hold a spell, and its mana, when it would do little:
  - **the fight is won**: when the side's fighters there outweigh the enemy's 3 times over (hit points times damage
    a second, so a few nearly beaten foes weigh little), no spell is cast at all and the mana is kept for the next fight;
  - **sleep** goes only on enemies not yet in the fight: none within 3 columns (and 2 levels) of one of the side's
    fighters, nor one a melee fighter of the side is going at. The next blow on a sleeper wakes it, so a sleep on the
    brawl is wasted; on the enemy still coming it holds them out of the fight while the side fights the rest;
  - **earth walls** are held while one of the mages knows Chasm: in open-field lab fights a wall shut off the side's own
    archers' and mages' shots while the charge walked round its ends, and the same mana did far more as a chasm. A
    caster with a wall and no chasm still raises it, but not while at least half as many of the side's melee fighters as
    there are chargers stand by its shooters or out toward the charge (they meet it), not once they are already
    fighting it (a wall would cut the fight in two), and not where it would rise within 2 columns of one of them.

  Each caster on auto-cast keeps a note of why it last cast or held a spell (`AutomationSystem.CastNote`, not part of
  the match's state); the auto-cast switch's tooltip shows the newest of the selected casters', with how long ago (the unit
  panel is left as it was, so that it does not grow up over the world). A spell cast by hand always goes, and J switches auto-cast off for the selected casters. The
  computer players use the same judgement: their mages open no chasm on a fight already won and raise no earth wall
  with their own blades in front of their shooters, already fighting the charge or on the wall's line, and their
  enchanters sleep only rivals not yet locked with their own soldiers. In 64 lab fights (8 kinds, 8 placings each) this
  left the side on auto-cast better off in 7 kinds of fight; in a brawl already joined everywhere it kept the mana
  rather than sleeping enemies that wake at once, and did slightly worse there. All the numbers are first guesses for
  playtesting.

`AutomationTests` has the issue's check: a town hall and five workers, given orders only at the start
(all workers automatic, train workers on repeat, research farming), grow for 10 minutes without running out
of food, from 5 to 40 people with 7 houses and 7 farms, and the same game replayed from its recorded
commands with automation off ends in the same state. All the numbers are first guesses for playtesting.

## Armies

`src/Sim/Units/ArmySystem.cs` (issue #327): the player commands armies, not only soldiers. Direct control of
single soldiers stays; an army only gives orders to its soldiers that have nothing to do, so an order of the
player's to one of them is carried out first. Like automation it acts only through the commands a player could
give, right after automation each tick, so a replay gives the same orders again.

- **Forming** (`ArmyCommand`): selected soldiers form a new army, join one of the player's armies, or leave
  theirs (army -1). Workers, caravans, carts and boats serve in none. A soldier is in one army at a time; an army
  left with nobody is gone.
- **Goal** (`ArmyGoalCommand`), checked once a second for each army:
  - *Attack a town* at a spot: the army goes for the enemy town hall nearest the spot within 24 columns (or,
    with none, their nearest building there), among buildings the player has seen. It forms up 10 columns short
    of it, then attacks it, fighting whoever comes; then the next building of theirs there, and so on. With
    nothing of theirs left there, it holds the place it took. A town it has not seen yet it marches to first, and
    picks what to attack once it sees the place.
  - *Hold a place*: it goes there and fights what comes; a soldier that has strayed more than 6 columns walks back.
  - *Guard a road*: it goes to the road's first end, then walks up and down between its two ends on patrol,
    fighting what it meets.
  - *Raid caravans*: it lies in wait at a spot, and falls on the enemy caravans and carts it sees within 24
    columns of it.
  - *Defend the towns* (issue #415): it waits at a spot (its post). Once a second it looks at the player's towns: a
    town is raided while an enemy unit the player can see (any unit or building of theirs seeing it will do) is
    within 24 columns of one of their finished town halls, leaving out beaten monsters, a neutral city-state's guards
    and wild game, as the town guard does. The army marches on the raider in that town nearest its main body (in
    formation if it marches in one), fighting what it meets, and keeps marching on the next one until the town is
    clear. It sees one raid off before it answers another: it keeps to the town it is defending while that town is
    raided, and otherwise takes the raided town nearest its main body. A raid on a new town, or the last one over,
    sends the whole main body at once, even those still marching. With every town clear it walks back to its post
    and holds it, as an army holding a place does. The selection panel shows which town it is defending.
  - *Guard the caravans* (issue #421), the answer to Raid caravans: it waits at a spot (its post), usually by a trade
    road. Once a second it looks at the player's caravans and carts (not aboard a ship) within 40 columns of the post
    (`GuardReach`): one is under attack while an enemy unit the player can see is within 10 columns of it
    (`EscortRadius`), leaving out the same beaten monsters, city-state guards and wild game as Defend the towns (wild
    monsters count). The army marches on the attacker nearest that caravan (in formation if it marches in one), fighting
    what it meets. It sees one attack off before it answers another: it keeps to the caravan it is guarding while that
    one is under attack, even if it has run past the 40 columns, and otherwise takes the one under attack nearest its
    main body. A new caravan under attack, or the last attack over, sends the whole main body at once. With every
    caravan in reach clear it walks back to its post and holds it. The selection panel shows which caravan it is
    guarding. All numbers are first guesses.
  - *Clear the lairs* (issue #427): it waits at a spot (its post). Once a second it looks at the monster lairs whose den
    is within 48 columns of the post (`HuntReach`), leaving out those down in a cavern or the deep caves, and herds of
    deer, which are game and not lairs. A lair is still to clear while it is not cleared and some of its pack is left
    (not beaten), or while its totem stands (the giant hornets' hive, the giant spiders' totem), and the player knows
    of it while they have seen its den or see one of its pack now. The army marches on the beast of that lair's pack
    nearest its main body that the player sees (in formation if it marches in one), fighting what it meets; with none in
    sight it marches to where the pack is at home; at a nest whose totem stands it goes for the totem, fighting the
    swarm as it comes, since the nest hatches again until the totem is down. It keeps to the lair it is clearing until
    that lair is clear, and otherwise takes the lair whose den is nearest its main body. A lair cleared, or a new one
    taken on, sends the whole main body at once. Clearing pays the lair's reward and opens its discoveries as ever, and
    Orcs beat the beasts and keep them. With every lair in reach clear it walks back to its post and holds it, so a lair
    founded there later (packs spread, beasts flee the heart) is cleared in turn. The selection panel shows which lair it
    is clearing. All numbers are first guesses.
  - *Take the sites* (issue #441), for matches won by holding the ancient sites (see
    [Ancient sites and dominion](#ancient-sites-and-dominion)): it waits at a spot (its post). Once a second it looks at the
    ancient sites whose middle is within 48 columns of the post (`SiteReach`) that the player does not hold, among those
    whose middle they have seen. It marches on the one nearest its main body (in formation if it marches in one), fighting
    what it meets; within 16 columns of the site each soldier attack-moves to a column of its own within 2 of the middle, so
    they stand spread over the floor inside the walls, and they stand there until the site is the player's (15 seconds
    alone in it; a rival inside holds the claim up until the army has seen it off). It keeps to the site it is taking until
    that site is the player's, even out of reach, and otherwise takes the site nearest its main body. A site taken, or a new
    one gone after, sends the whole main body at once. With every site in reach held it walks back to its post and holds
    it, so a site a rival takes back is retaken in turn. With dominion not played it only holds its post, and its button
    is hidden. The selection panel shows which site it is taking. All numbers are first guesses.
  - *Set an ambush* (`ArmySystem.Ambush.cs`, `ArmyAmbushTests`): the player clicks the trap, a spot on a road, in a pass or
    anywhere the enemy will come by.
    - **Cover**: a column is in cover from the trap where a trunk, leaves or a bush stands at a soldier's height in two or more
      of it and the eight round it, or leaves hang over its head (woods, bushes), or natural ground rises over a soldier's knees
      one or two columns toward the trap (behind a ridge). Over ground walkable from the trap within 14 columns each way
      (`HideReach`), dry and safe, at least 4 from the trap's spot (`HideGap`), the army takes as the middle of its cover the
      covered column with the most covered columns within 3 of it (`HideSpread`), less a column for each column it lies from
      the trap, and each soldier gets a covered column of its own round that middle, nearest first. With no cover at all it
      lies on the trap's best ground, in plain sight. Worked out when the goal is set.
    - **Getting into cover**: each soldier walks to its column without picking a fight. Set upon on the way, the ambush is
      off and it fights. Once all are there (or after 30 seconds, `HideSeconds`) it lies in wait.
    - **Lying in wait**: its soldiers hold their fire (they go for nobody on their own; one that is hit answers). A soldier
      lying still in cover is hidden: an enemy sees it only from 3 columns (`VisionSystem.SpotSubmerged`, as a bog horror in
      its pool), or from 8 (`KeenSpot`) with keen eyes, riders, flyers, heroes and anything that sees 12 columns or more
      (`Keen`), and then only where it sees anyway (woods still screen sight); nobody goes for it on their own from further.
      The army does not read the battle or adapt while it lies hidden. It knows of the enemy its player sees, and hears
      those within 10 columns of one of its soldiers (`HearRadius`).
    - **Springing it**: once the enemy is well inside the trap (one within 4 columns of its spot, `TrapInside`, with at least
      60% of the enemy within 20 of the spot inside 8 of it, `TrapRadius`), or one comes within 4 of a soldier
      (`AlertRadius`), or a soldier is hit, it strikes together: every soldier goes for the nearest enemy in the trap, war
      drums beating. With the surprise, each soldier's first blow within 30 seconds (`SurpriseSeconds`) is 50% harder
      (`SurprisePercent`) and every enemy in the trap loses 30 morale (`SurpriseMorale`; not monsters, heroes, ships or
      machines). Sprung, it fights round the trap as any army does (reading the battle, adapting, its plan); once no enemy
      has been round the trap for 8 seconds (`QuietSeconds`) it goes back into cover and waits for the next.
    - **Too strong**: an enemy weighing 150% of its fit soldiers or more (`OutnumberedPercent`, the armies of its host by it
      counting as its own) is let pass, the army keeping hidden, unless its battle plan says to fight (below).
    - **Found**: once an enemy player sees one of its soldiers (with fog of war off: a soldier in cover from as near as it
      would be found with it on, one in the open within an enemy's sight) the finder is warned ("Your scouts found 8 enemy
      soldiers lying in wait") and the army fights at once, without the surprise, or slips away if the enemy outnumbers it
      and its plan says so: the plan's rule for being outnumbered if it has one (a fall-back slips away, anything else
      fights), otherwise any fall-back rule in it; with no plan, its own judgment (it slips away while it reads the battle).
      Called to charge, it fights. Slipping away it walks, without fighting, to cover by the trap at least 12 columns from
      whoever found it (`SlipGap`) and lies in wait there; with none it falls back to regroup as reading the battle does and
      sets the trap again once it is back.
    - The selection panel says where it stands ("lying in wait by 226,398, 8 of 8 hidden in cover", "letting 12 enemies pass:
      too strong for it", "ambush sprung"), and the owner hears when it springs, lets an enemy pass or is found. Computer
      players' ambush parties are in Battle lessons below. All numbers are first guesses.
    - **The look**: a soldier lying in wait crouches in its cover on one knee, weapon low, head up, now and then peeking
      round. When the ambush springs, found or not, each leaps out a beat after the last (up to 0.35 seconds), weapon over
      its head, into a run, leaves and dirt thrown up where it lay (`UnitRenderer.Ambush.cs`, `DetailedUnits.Ambush.cs`,
      `CombatRenderer.Ambush.cs`; `ambush_leaps`, `ambush_crouched`, `ambush_bursts` in `print`).
  - *Waylay them* (`ArmySystem.Waylay.cs`, `ArmyWaylayTests`): an ambush that picks its own trap and moves it. The player
    clicks the ground the army watches over (its post); the army lays its trap within 24 columns of it (`WaylayReach`) and
    lies in wait there as Set an ambush does, everything above holding.
    - **Where the enemy walks**: every 2 seconds (`TrailSeconds`) each player marks, on a grid of 4 columns (`TrailCell`),
      the enemy units it sees walking (a soldier 2, anyone else 1; not flyers, beasts of the wild or boats). The marks fade
      by half every 3 minutes (`TrailFadeSeconds`). A trap's trail is the marks within 8 columns of it, nearer cells counting
      more.
    - **Choosing the trap**: with a trail of 8 or more near the post (`WaylayTrailMin`), the army takes the spot with the
      most, less a little for each column from the post ("where the enemy walks"). With none it takes the way the enemy
      would come: from the nearest enemy town hall it knows of toward the post, or the side a rival has come at its town
      from twice (Battle lessons), the spot on that line nearest the post with cover ("on the way the enemy would come").
      Either way the spot needs 6 or more covered columns within 8 (`WaylayCoverNeeded`), the best 40 looked at
      (`WaylayCoverLooks`); with no such spot it lies at the post itself. Places it was found at in the last 10 minutes, traps
      another waylaying army of its player left then (given another goal or disbanded there),
      and places a rival has learned (met twice), are passed over.
    - **Moving it**: it lays its trap somewhere else when it is found there (after the fight), when a rival has learned the
      place, or when for 2 minutes (`WaylayIdleSeconds`) nothing came and another spot within reach has twice its trail
      and 8 or more, at least 16 columns off; it looks every 10 seconds (`WaylayLookSeconds`). The owner hears where it goes
      and why ("Army 1 moves its ambush to 240,388: the enemy walks this way"), and the panel names the trap and why it
      lies there.
    - **Computer players**: Hard's ambush parties waylay rather than wait at a fixed trap.
  - *None*: it gathers where it is and waits.
- **Main body**: the soldiers within 12 columns of where the army stands. Soldiers further off (reinforcements,
  the healed coming back, stragglers) walk out to it, fighting on the way, and join it once there.
- **Fighting setup** (`ArmySetupCommand`): formation or loose (in formation it marches as a line across its way,
  melee in front and ranged behind, at the pace of the slowest; see Formations), the stance every soldier takes
  (aggressive, hold or retreat), and when to fall back: once its hit points are down to that many percent of the
  most it has had since its goal was set (0, the default, never), it walks home to its nearest town hall without
  fighting, and goes out again once it has 90% of its (new) full strength.
- **Reading the battle** (`ArmySystem.Sense.cs`, `ArmySenseTests`, `ArmyRegroupTests`): once a second an army going about a
  goal sizes up the enemy soldiers the player sees within 20 columns of its main body (`SizeUpRadius`; not wild monsters,
  beaten or running units, workers, caravans or carts) against its main body and its other soldiers within those 20 columns
  not off healing (riders off hunting casters and archers kiting are in that fight too: counted on the main body alone, two
  even armies each fell back at first sight of the other without a blow, and waited for good), each unit weighing its hit points times
  the damage it deals a second (`Power`). It falls back to regroup when it is outmatched two to one or worse
  (`OutmatchedPercent`), or when the fight is going against it (`Losing`): the enemy is at least 120% of it
  (`LosingPercent`) and, since it last took stock (every 5 seconds, `StockSeconds`), it has lost at least 15% of its
  weight (`LossPercent`) and at least twice the share the enemy lost.
  - **Falling back in good order**: it picks a rally point (`PickRally`, `Army.Rally`/`RallyX`/`RallyZ`): the nearest to
    its main body of the player's finished town halls and towers and the player's healers not in the army, leaving out
    any with as much enemy weight as the army's within 20 columns of it, and any past the enemy (the enemy's middle
    within 10 columns of the way there). With none, the nearest town hall even so; with no town hall either, 28 columns
    straight away from the enemy (`BackOff`). Its soldiers walk there without fighting, in formation if it marches in
    one (keeping its shape, at the pace of the slowest), and those that have caltrops or smoke bombs ready drop them as
    they go.
  - **Regrouping** (issue #650): it remembers the enemy weight it fled from (`Army.Threat`) and where that enemy stood
    (their middle, `FledX`/`FledZ`), and looks again whenever the player sees that place. Out of sight, it reckons them a
    tenth weaker for every 30 seconds unseen (`ThreatFadeSeconds`, `ThreatFadePercent`), down to half (`ThreatFadeMost`):
    they have moved on, spread out or been hurt, and if it goes back and finds them still strong, reading the battle sends
    it back again. It waits at least 30 seconds (`RegroupSeconds`), then goes out again (`Regrouping`) once the weight of
    all its soldiers not off healing (healed soldiers and reinforcements walking out to it count, and the armies of its
    host by it or fighting there) is 150% of that (`ReengagePercent`), or even odds, 100% (`EvenPercent`), once it is
    healed (none off healing, its soldiers at 85% of their hit points, `RestedPercent`, and if kept up to strength, none
    still training for it), reinforced (its own weight 25% more than when it fell back, `ReinforcedPercent`), or 90
    seconds after it fell back (`PatienceSeconds`). An enemy that has gone counts as nothing. Until then it waits at the
    rally point, and its hurt soldiers heal as usual. Going back in, it tells the player why ("Army 2 goes back in: its
    soldiers are healed and the odds are even (at 104% of the enemy it fled)", `GameEventKind.ArmyBackIn`). With 150%
    alone (before #650), an attacker that had lost a few soldiers hardly ever went back in, and Manual armies won attacks
    more often than Smart ones.
  - **On or off** (`ArmySenseCommand`, `Army.ReadsBattle`, the Read the battle button): on for a new army. Off, the army
    fights on whatever the odds; turned off while regrouping, it goes out again at once. An army called to charge is
    committed and fights on whatever the odds, until it is given a new goal or called home; a Retreat call ends a
    regroup. The selection panel shows where it is regrouping, its odds and what it waits for ("outmatched: regrouping at
    a tower (at 80% of the enemy it fled; waiting for 100% of the enemy)", "back in at 100% once healed (or 150% now);
    100% will do in 45s", "waiting for its reinforcements"). The numbers are first guesses.
- **Siege plan** (`ArmySystem.Siege.cs`, `ArmySiegeTests`): an army attacking a town, once its main body is within 32 columns
  of the building it is after (`SiegeReach`), looks whether it can walk there at all: a search over the walk graph from its
  soldier nearest its middle to a column beside the target, within 16 columns round the two, someone else's gates shut, done
  again every 3 seconds (`WalledSeconds`) or at once when the ground changes. With a way in (no wall, a gap, a way round, a
  ladder up) it attacks as before. Walled out, it works out how to get in with what it has, instead of each soldier hacking at
  whatever wall it bumps into:
  - **One breach** (`PickBreach`, `Army.Breach`): a wall section or gate of the town's owner within 24 columns of the target
    that the player has seen, one the main body can get at from its side. The shortest way from the main body through it to the
    target wins (columns), where every 10% of its health lost counts 2 columns nearer (`DamageColumnsPer10`), a gate counts 12
    nearer when the army has rams (`GateBonus`, a ram breaks one twice as fast) and every enemy tower within 8 of it counts 10
    further (`TowerCover`, `TowerPenalty`); ties to the straighter way. It keeps to that breach while it stands; when it falls
    into a thick wall, the next section on the way is picked. A breach none of the army's soldiers sent at it has got to (within 2
    columns) for 30 seconds while it simply broke through (not bombarding, tunnelling or climbing; `UnreachedSeconds`,
    `Army.Unreached`), say with rubble heaped and craters dug at its foot by its own catapults, is given up for the next best
    section for the rest of the siege.
  - **Breaking it**: rams, sappers, siege soldiers and the melee all strike that one breach. Like any soldier sent at a wall
    or gate from outside, each goes to stand by its outer face (`EconomySystem.SpotOutside`, `CombatSystem.ShutIn`: away from
    what it shuts in, the building it breaks through for or its owner's nearest town hall within 48 columns), not by its
    inner face because that is a column nearer: a ram coming at the north wall of a ring from the west used to stand
    there for good, the inner face being out of its reach.
  - **Catapults** (busy or not) shoot the enemy tower within 8 of the breach that is within 4 columns past their range first
    (`CoveringTower`, `SiegeLook`), then the breach; one with an enemy soldier in its dead ground backs off 8 columns.
  - **The screen**: enemy soldiers within 9 columns of a siege machine are fought by up to 4 of the army's melee
    (`ScreenRadius`, `ScreenSoldiers`).
  - **Cover**: archers and casters stand back from the breach, 7 columns on the army's side or a column inside their range if
    that is shorter (`CoverDistance`), shooting the defenders on the wall rather than the stone.
  - **Over the wall**: siege towers now serve in armies. An army's siege tower (in the main body or still rolling up) is pushed to
    the wall section within 6 columns of the breach nearest it that it can get at (`TowerReach`) and lowers its bridge; with no
    siege tower and no ram, up to 2 of its idle sappers raise a ladder against a section within 6 of the breach, from the side
    nearest the main body (`LadderSpot`; at most 2 ladders a siege, one not up after 40 seconds or thrown down given up and
    another tried 15 seconds later). Once a bridge or ladder of its own is up its idle melee climb onto the wall, and any soldier
    of its on an enemy wall goes on at the target, climbing down inside, while the breach goes on.
  - **Pouring through**: when the target can be walked to again (the breach fell, a ladder or a way round opened), the whole
    army, not only the idle, is sent at it at once.
  - **Its way in** (`ArmySystem.Approach.cs`, `ArmyApproachTests`; `Army.Approach`, `Using`, `Why`): walled out with its breach
    picked, it decides how to get in, and says why in the army panel ("Way in: silencing the towers first: towers cover the way
    in and it has catapults"):
    - *Towers first* (`Bombard`): with catapults and enemy towers it has seen within 8 columns of the breach (`TowerCover`), its
      catapults go for those towers, nearest first and from as far as they shoot (rolling up to just inside their range), while the
      rest of the army, archers and rams too, waits 20 columns back from the breach (`BombardStandOff`), screening them. With the
      towers down it breaks through ("the towers covering the way in are down").
    - *Over the wall* (`Escalade`): with a siege tower, or with sappers and no rams, its siege tower rolls up or its sappers raise up
      to 4 ladders (`EscaladeLadders`, rams or not), and its melee wait 4 columns back from the foot of the wall (`WaitBack`) and
      climb as soon as one is up, rather than hacking stone.
    - *Under the wall* (`Tunnel`): with burrowers (the Deepfolk's), or once the other ways failed with any sapper, a sapper (a
      burrower first) digs a tunnel square across a wall section, gate or tower within 6 columns of the breach (`TunnelCrossing`,
      shared with computer players' waves): from a mouth 5 columns out (`TunnelLead`) down to 3 levels under the wall's foot
      (`TunnelDepth`, so the wall stands), under it, and up 4 columns past it (`TunnelRise`). Its melee wait by the mouth; its rams
      keep at the breach. Once the tunnel is through the army can walk in, and it pours through. A digger lost or a leg stopped
      short (water, bedrock) gives that tunnel up; another is tried 20 seconds later, 2 at most (`ArmyTunnels`).
    - *Undermine* (`Undermine`, `ArmySystem.Undermine.cs`): before a thick wall section or tower (stone; `SuitsMine`) with
      sappers, up to 3 of them dig a mine gallery under the breach, prop it and fire it (see Mine galleries under walls under
      Combat) while the rest of the army waits 9 columns back (`MineWaitBack`), out of its fall. Once the wall is down it pours
      through the gap. A gallery broken into, flooded or given up is tried again 20 seconds later, 2 at most (`ArmyMines`).
    - *Break through* (`Breach`): otherwise, as above. Picking its own breach it also counts the defenders it sees within 3 columns
      of each section (`DefenderReach`), each 3 columns further (`DefenderColumns`), so it goes round to a weaker stretch.
    - *Its own choice* (`Auto`, the default) takes the first that it has the means for and has not given up in this siege: towers
      first, a siege tower, burrowers, rams at a gate, undermining a thick wall with sappers, ladders (no rams), a breach, a tunnel dug by plain sappers, ladders with rams.
      It gives a way up and takes the next when it fails: a breach that lost less than a tenth of its health in 30 seconds while the
      army lost a quarter of its weight (`BreachTrySeconds`, `BreachGivePercent`, `BreachLossPercent`); ladders all thrown down or
      never up, or no sapper left to raise one; tunnels lost or nowhere to dig; its catapults lost before the towers fell; or any way
      but a breach that has not got it in after 150 seconds (`WaySeconds`). The player is told ("Army 2 changes its way in: its
      ladders were thrown down, so it stops going over the wall and tries breaking through", `GameEventKind.ArmySiegeChange`), and
      the panel says what it gave up and why. With every way tried it starts again with a breach. It keeps its way while its main
      body stays within 16 columns past the siege's reach (`WayMargin`).
    - *The player's choice* (`ArmySiegeApproachCommand`, the Way in button beside Siege plan: its choice, break through, over the
      wall, under the wall, towers first, undermine; right click steps back): kept. When it fails the army says so and tries it again; one it
      cannot do at all (no catapults, no sappers or siege tower, nowhere to dig) it breaks through instead, saying why.
    - Computer players' armies go by their own choice too, as a player's new army does (they broke through, whatever they
      had, until the playtest of 27 December 2026: with ladders or a siege tower that took a walled town 0 times in 3 in a
      siege lab, the army's own choice 2 or 3 times). Between computer players it seldom matters: the Orcs build no wall and the
      Settlers' wall keeps its gates, so a computer player's army is hardly ever walled out by another. All numbers are first guesses.
  - **On or off** (`ArmySiegeCommand`, `Army.Siege`, the Siege plan button beside Attack a town): on for a new army. Off, it
    attacks a town as before. The selection panel shows how it is getting in ("Siege: walled out, breaking through the gate at
    66,54, raising a ladder"). Like the rest of the army's orders it acts only through the commands a player could give, and
    only on soldiers with nothing to do (and the whole army when the breach changes). All numbers are first guesses.
- **Adapting to the enemy** (`ArmySystem.Tactics.cs`, `ArmyTacticsTests`): once a second an army going about a goal reads the
  enemy soldiers and monsters the player sees within 20 columns of its main body (`ReadEnemy`; wild monsters count here, beaten
  and running units, workers, caravans and wild game do not), weighing each by `Power`, against its own main body, and picks the
  tactics that suit (`Army.Tactics`, several at once). Each acts only through commands a player could give, and the soldiers it
  gives orders to are left alone by the goal that step:
  - *Spread out* (`Spread`): area attackers (anything with splash, bar keg bombers: mages, catapults, giants, the hydra) are at
    least 20% of the enemy weight (`SpreadPercent`). Its marches send each soldier to its own place of the line, 3 columns from
    the next and between ranks (`SpreadGap`, `MarchSpread`) instead of shoulder to shoulder; it spreads out at once when it
    starts.
  - *Brace for the charge* (`Brace`): riders are at least 30% of the enemy (`BracePercent`), one within 20 columns is charging
    it (fighting one of the player's units or bound for its main body), none has yet struck home within 4 columns
    (`BraceNear`), the army is not already at grips (half its main body fighting a foe within 4) and is not mostly riders
    itself. It stops: its main body but its riders forms a line where it stands facing the riders, and once they are within 10
    columns (`WallRadius`) those that can lock shields do. It holds until the riders strike home or turn away, then lowers the
    shields it raised and takes up its goal again.
  - *Hunt casters and engines* (`Hunt`): the enemy has casters, healers or siege engines in sight and the army has riders; each
    rider not already on one attacks the nearest.
  - *Rush the archers* (`Rush`, not while bracing): the enemy is at least 60% ranged (`RushPercent`) and the army at least 50%
    melee (`RushMeleePercent`). Its soldiers not yet at grips attack-move straight at the archers' middle, loose (spread out if
    it is spreading), and when it starts they beat war drums and set off on a forced march if they have them ready.
  - *Keep away* (`Kite`): the enemy is at least 60% melee slower than the army's slowest archer (`KitePercent`) and archers are
    at least 30% of the army (`KiteRangedPercent`). An archer such a foe comes within 5 columns of (`KiteRadius`) steps 5
    columns straight away from it (`KiteBack`), then shoots again.
  - *Gang up* (`GangUp`): one foe is at least 40% of the enemy weight (`BigPercent`) with at least 4 times the army's average
    hit points (`BigHpTimes`): every soldier of the main body not hunting attacks it (`Army.BigFoe`).
  - *Dig in* (`DigIn`, `ArmySystem.DigIn.cs`, not while bracing or rushing, nor while a battle plan's rule acts): an army
    holding its ground (a goal that holds a place: hold, guard a road and the like) with its main body within 6 columns of
    its spot and not at grips digs in when the nearest enemy it sees is still 8 columns or more off: each idle soldier with
    no work within 2 columns digs the work that suits the enemy (`SuitedWork`), facing their middle (`Army.DigKind`). With
    no enemy in sight and a soldier of its main body below 75% of its hit points, the soldier nearest its middle pitches a
    camp, if there is none within 12 columns. The goal leaves its diggers and those at their works alone until the fight
    reaches them.
  - Breaking into a walled town under its siege plan it does not rush, brace or keep away. An army called to charge does not
    brace or keep away. An army standing down (no goal) does not adapt, as it does not read the battle.
  - **On or off** (`ArmyTacticsCommand`, `Army.Adapts`, the Adapts button on the second goal row, so the panel keeps its width):
    on for a new army; off ("Adapts: off") it forgets its tactics and drops a brace. The selection panel names the tactics it
    fights with ("Tactics: closing fast on the archers, riders hunting casters and engines"). All numbers are first guesses.
- **Battle plans** (`ArmySystem.Plans.cs`, `ArmyPlanTests`): the player gives an army a few "when this happens, do that"
  rules (`ArmyPlanCommand`, `BattleRule`, at most 6, `MaxRules`), looked at in order once a second while it goes about a goal;
  it acts on the first whose "when" holds (`Army.Acting`), and the selection panel says which in plain words ("Plan
  (Cautious): when outnumbered, falling back to the nearest tower (rule 2)"). The plan steers the army's own judgment
  rather than adding to it:
  - *When*: outnumbered (the enemy within 20 columns at 150% of its main body or more, `OutnumberedPercent`), losing the
    fight (as for reading the battle), down to half strength (`HurtPercent`), riders charge (as for bracing), facing archers
    (60% of the enemy ranged), mages or catapults hit (20% of the enemy area attackers), a great monster comes (as for ganging
    up), the enemy line breaks (40% of the enemy weight there running, `BreakPercent`), it has the upper hand (twice the
    enemy's weight, `WinningPercent`). The armies of its host standing by it count as its own.
  - *Do*: fall back to the nearest tower, the nearest town hall or the nearest safe place (regrouping as reading the battle
    does, at a rally point of that kind if one is safe, otherwise at any; out again the same way); form a spear wall (a
    brace facing the riders, or the enemy's middle, shields locked); hold its ground (its line where it stands, facing the
    enemy, no chasing); spread out; close in fast (a rush at the archers, or the enemy's middle); charge (the nearest enemy,
    drums beating); chase them down (each soldier not at grips attacks the nearest enemy running away within 20 columns);
    use its abilities (once, as the rule starts).
  - *Steering*: with a plan the army falls back only by a rule (it takes over reading the battle, and the Reads battle button
    waits); spear wall, spreading out and closing in force those tactics of adapting to the enemy on while their rule acts,
    even with Adapts off, and charging, chasing and holding keep it from bracing or keeping away. Holding, a spear wall and
    chasing keep it from its goal while they act. With no rule acting it goes about its goal and adapts as without a plan.
    An army called to charge skips its fall-back rules. A plan with no fall-back rule sends an army regrouping out again.
  - *Ready-made plans* (`ArmySystem.Preset`, one click each in the panel's Battle plan row; changing one makes it the player's
    own, `BattlePlan.Custom`): *Cautious* (down to half strength: the nearest town hall; outnumbered: the nearest tower;
    losing: the nearest safe place; riders charge: spear wall; mages or catapults: spread out), *Aggressive* (the line
    breaks: chase; riders charge: spear wall; archers: close in fast; a great monster: abilities; the upper hand: charge) and
    *Hold the line* (riders charge: spear wall; mages or catapults: spread out; outnumbered: hold its ground; the line breaks:
    hold its ground). No plan is the army's own judgment. Edit rules opens the rules: a click on either part steps to the
    next choice (right click back), Up moves a rule up, X takes it out, Add a rule adds one. All numbers are first guesses.
- **Fighting styles** (`ArmySystem.Styles.cs`, `ArmyStyleTests`): one click that sets an army's battle plan, setup and its own
  judgments together (`ArmyStyleCommand`, `ArmyStyle`, the Style row of the army panel). What it trains (Keep strength,
  Counter), its goal and its way into a town are left alone. Each part is changed as its own button would change it.
  - *Smart*: no plan; reads the battle, adapts, learns, swaps out the wounded, siege plan; in formation, chasing, never falling
    back as a whole. Exactly a new army's settings, so a new army shows as Smart.
  - *Cautious*: the Cautious plan; every judgment on; in formation, holding its ground, falling back at 50%.
  - *Aggressive*: the Aggressive plan; every judgment on but swapping out the wounded (it fights where it stands); each soldier
    at its own pace, chasing, never falling back.
  - *Hold the line*: the Hold the line plan; every judgment on; in formation, holding its ground, never falling back.
  - *Manual*: no plan and no judgment of its own (no reading the battle, adapting, learning, swapping or siege plan); in
    formation, chasing, never falling back. It marches to its goal and fights there as it is told.
  - *Its own mix* (`ArmyStyle.Own`, `ArmySystem.StyleOf`): any other settings, a ready-made plan whose rules were changed
    included. The panel names the style it matches, or says "Your own mix" and lists what it has on. All first guesses.
- **Fighting as one** (`ArmySystem.Joint.cs`, `ArmyJointTests`): the player joins two or more of their armies into a host
  (`ArmyHostCommand`, the Join forces button with soldiers of several armies selected; with one army selected, Fight alone takes
  it out again; a host left with one army is gone). The armies keep their own setup, but:
  - *One goal*: Attack a town given to one army of a host goes to all of them (and an army joining a host where one is already
    attacking a town takes that goal up). Other goals stay the army's own.
  - *One target*: the armies attacking the same spot agree on the building the first of them picks, and on the next when it falls.
  - *A side each*: the sides lie `SideDistance` (16) columns out from the target, fanned round the way the armies come from: two
    armies 120 degrees apart (`SideAngle`), three or more 60 degrees apart, centred (six sides at most); each army takes the side
    on its own hand of the others, so their ways do not cross. They are shared out again when an army joins the attack or drops
    out of it (falling back, helping).
  - *Waiting*: each marches to its side (in formation if it marches in one), fighting what comes, and waits there once its main
    body is within `SideRadius` (6) of it, leaving the target alone.
  - *The strike*: once every army going about the attack is on its side, they strike together: each sends its whole main body at
    the target from its side, war drums beating, and from then on each fights its way in as an army attacking a town does (its
    siege plan included). They strike early when a waiting army is set upon (a quarter of its main body fighting,
    `SprungPercent`), or once the first army has waited 45 seconds (`WaitSeconds`). A new town to attack has them gather again.
  - *Help*: once a second, an army of a host that is losing (fighting with the enemy within 20 columns at 120% of its main body
    or more) or has fallen back outmatched within its regroup wait is sent help: the other armies of its host within 64 columns
    (`HelpReach`) going about a goal, not striking, set upon or in trouble themselves, nearest first, until together with it they
    weigh at least 150% of the enemy there (`ReengagePercent`). A helper marches on the enemy round the ally, fighting, and takes
    up its own goal again once the ally is out of trouble with no enemy left round it, is gone or has left the host.
  - *Counting allies*: an army reading the battle counts the main bodies of the other armies of its host within 20 columns of it
    as its own, so it does not flee a fight its allies stand in; one regrouping counts those fighting where it fled, or standing by
    it, toward going back in.
  - The selection panel says who it fights with and where it stands ("With army 1: in place on its side, waiting for the others
    (1 of 2 in place)", "striking together", "marching to help army 2, which is losing"). Computer players from Normal up attack this way too (see "Joint attacks" under Winning and computer players). All numbers are first guesses.
- **Calls for help** (`ArmySystem.Rescue.cs`, `ArmyRescueTests`): once a second, an army of a person's (not a computer player's)
  with a goal calls for help when it is *losing* (fighting, with the enemy within 20 columns at 120% of its main body or more),
  *pinned* (the same, when it will not fall back: reading the battle off, called to charge, or a battle plan), or has *fallen
  back* outmatched and is regrouping (not lying in wait). The player's other armies weigh the call:
  - *Who can come*: Answers calls on (`ArmyAnswerCommand`, the Answers calls button; on for a new army), reading the battle (a
    Manual army never answers), not called to charge, going about its goal, its main body within 96 columns of the fight
    (`RescueReach`; where the army calling stands, or where it fled from), not fighting, set upon or in trouble itself, not in a
    siege, a joint attack, another rescue or the caller's host (its host helps it, see Fighting as one), not setting an ambush,
    and not seeing off a raid on a town or caravan it guards.
  - *In time*: each reckons when it would get there: the straight way and a quarter more (`WayPercent`) at the pace of its
    slowest soldier. An army losing or pinned lasts twice its main body's hit points over the damage a second of the enemy round
    it (`LastsPercent`; it hits back, and the enemy thins as it fights), and only those that get there sooner count. An army
    that fell back is not being beaten now: all in reach count.
  - *Can win*: soonest there first, they go until with the army calling (beaten down evenly until the last of them gets there)
    they would weigh 150% of the enemy (`ReengagePercent`). If even all of them would not be a match (100%, `EvenPercent`),
    nobody goes. The answer is coming, none in time, no match, or none free.
  - *Round the flank*: the enemy's front faces the army it fights (with the two mixed up in one melee, it is reckoned across
    the rescuer's way in). A rescuer goes for the spot 12 columns past the enemy's middle (`FlankDistance`) on their rear or
    on either flank, whichever is nearest without walking through them, the rear let be 12 columns further (`RearBonus`). It
    marches there without picking a fight (in formation if it marches in one), following the enemy as they move. Set upon on
    the way, it fights at once.
  - *The blow*: once its main body is within 6 columns of the spot (`FlankRadius`) it falls on them, its whole main body
    marching on their middle, and every enemy within 10 columns of it (`FlankShakeRadius`; not monsters, heroes, ships or
    machines) loses 20 morale from the rear or 10 from a flank (`RearMorale`, `SideMorale`). Called to help an army that fell
    back, it waits there until that army goes back in (counting the rescuers round the enemy toward its odds), and they strike
    together.
  - *Fighting together*: a rescuer reading the battle counts the army it came for and the other rescuers as its own (they were
    sent because together they win), and the army rescued counts the rescuers within 20 columns.
  - *Back to its goal*: once the army it came for is out of trouble with no enemy round either of them for 8 seconds, or that
    army fell back and the enemy it fled has gone, it takes up its own goal again ("Army 3 saved army 2"). It gives up after 150
    seconds (`RescueSeconds`), if it falls back itself, if the army it came for is gone, or when given a new goal, a charge or
    a retreat, or Answers calls is turned off.
  - *At grips with a monster* (`CallWhy.Beast`, `BeastTrouble`, `WeighBeast`): armies never fall back from a wild monster and
    the enemy weight above counts players' soldiers only, so an army fighting one (a nemesis, a boss, gargoyles out hunting)
    watches how the fight goes instead: from 4 seconds into it (`BeastWatchSeconds`) it reckons, from the hit points its
    soldiers and the monster lost since the fight began, how long it lasts (`Army.BeastLasts`) and how long the monster does
    (`Army.BeastKill`), and calls if it goes down first. A monster's armour, sweeping blows and moves make a weighing by its
    card lie, which is why. Those in time go, soonest first, until with it they would win by 150% (how long they all last over
    how long the monster does, the monster hurt faster by their weight with the army's and its blows spread over their hit
    points too, both from when the last of them gets there); none go if all of them would not win. A monster nobody can hurt
    (a flyer and no shots) is weighed by blows as for a bounty. A rescuer marches straight at the monster (`FlankSide.Straight`,
    `Army.RescueBeast`), falls on it once within 20 columns (a monster is not shaken), and goes back to its goal once it is
    dead or gone back off away from both armies. A rescuer does not itself call about the monster it was sent at.
  - The player hears a horn and is told ("Army 2 is losing its fight and calls for help: army 3 is coming, there in about 9s,
    round the enemy's flank", or "straight at the monster"; again when armies set out or the answer changes, and not again within
    30 seconds of the last with the same answer, so a fight that comes and goes does not sound it over and over, `CallGapSeconds`), hears a horn when a
    rescuer falls on them and when the army is saved. The panel says who is coming or why none is, and for a rescuer, who it
    came for, from which side and when it gets there; a gold flag marks where it comes round. Computer players' armies do not
    call: computer players save their parties and waves with relief instead (below). All numbers are first guesses.
- **Relief** (`ArmySystem.Relief.cs`, `ArmyReliefTests`): an army can be sent to the relief of a fight at a spot rather than of
  another army (`ArmyReliefCommand`; a computer player's way of saving one of its parties, which are not armies). It needs an
  enemy it sees within 20 columns of the spot, and goes as a rescuer does: round the enemy's flank or rear without picking a
  fight, the enemy's front reckoned as facing its side's soldiers at the spot, then falling on them with the same morale blow
  (20 from the rear, 10 from a flank). The spot follows the fight as the enemy moves. Reading the battle, it counts its side's
  soldiers within 20 columns of the fight as its own. It is over once there has been no enemy round the fight or round it for
  8 seconds after it struck, at once if the enemy is gone before it gets there, after 150 seconds, or if it falls back. It is
  fair to the side it falls on: every rival who sees the fight hears the enemy's horn when it sets out ("An enemy horn sounds
  at the fight ... Watch your flanks"), is told once when it first comes into their sight and from which way, and when it
  strikes.
- **The reserve** (`ArmySystem.Reserve.cs`, `ArmyReserveTests`): an army of a person's (not a computer player's: they hold back
  reserves of their own, see "Reserve" under Winning and computer players) holds back a reserve when Holds reserve is on (on for a
  new army and in the Smart, Cautious and Hold the line styles; off in Aggressive and Manual, `ArmyReserveCommand`).
  - *Held back*: going about its goal on its own (not falling back, called to charge, in a joint attack, a rescue, a relief, a
    siege plan or an ambush), with at least 12 soldiers in its main body (`ReserveFrom`) and no enemy round it, it holds back a
    quarter of them (`ReservePercent`, at least 3, `LeastReserve`): its soldiers that walk at least a quarter faster than the
    pace most of its line walks at (`ReservePacePercent`; riders), melee first, fastest first, never machines, heroes, colossi,
    casters, healers or flyers. With fewer than 3 such, it holds none: tried with foot, the reserve was still on its way round
    when the line, a quarter short, lost the fight.
  - *Trailing*: they walk 16 columns behind the main body's middle (`ReserveTrail`), away from the way it heads (the enemy it
    sees within 40 columns, else its goal), and count in its odds when it reads the battle wherever they are.
  - *A stronger enemy*: an enemy seen within 40 columns, not yet in the fight, that weighs more than 110% of the whole army
    (`ReserveOutweighedPercent`) has the reserve back in the line: held back against it, the weaker side only lost more.
  - *Going round*: once a quarter of the main body is at grips (`ReserveEngagedPercent`) with an enemy weighing at least 40% of
    it (`ReserveCallPercent`), or the main body fighting is worn below 75% of the most it weighed (`ReserveWornPercent`), the
    reserve goes round as a rescuer does: the enemy's front faces the main body, and it goes for the spot 12 columns past their
    middle on their rear or a flank, whichever it gets to soonest without walking through them, the rear let be 12 columns
    further. It marches there without picking a fight (in a line across the way to them if the army marches in formation),
    following them as they move. With nothing to turn (the main body fights buildings or a monster), or set upon itself (a third
    of it at grips), it joins the fight at once.
  - *The blow*: once within 6 columns of the spot it falls on them: war drums, every enemy within 10 columns of their middle loses
    20 morale from the rear or 10 from a flank (as a rescuer's blow), and it charges through their middle. Caught on its way, or
    not there within 25 seconds (`ReserveFlankSeconds`), it falls on them where it is, without the shake. 6 seconds after it
    strikes (`ReserveStrikeSeconds`) it is one with the main body again, and it is held back anew once the army has had no enemy
    round it for 8 seconds (`ReserveQuietSeconds`). Gone (the enemy beaten or run) before it strikes, it rejoins the line.
  - *Fair*: every rival who sees the fight hears the enemy's horn when it sets out ("Watch your flanks") and is told when it strikes.
    The player hears a horn and is told when it sets out ("Army 2 sends its reserve of 4 round the enemy's left flank") and when it
    strikes; the panel says what the reserve does and when it gets round.
  - *Measured*: mirror fights of 16 to 24 soldiers on open ground, two armies meeting and one attacking a town the other holds, 32
    matchups of 16 fights each on fresh seeds: the side with the reserve won 47 more fights than without it, and kept far more of
    its strength. It does worst where riders are a third of both armies (a few fights fewer won). All numbers are first guesses.
- **Healing**: a soldier down to a third of its hit points leaves the body. With a healer of its side in sight it is
  patched up in the field (see *Patching up the wounded* in Combat); otherwise, or if that healer is lost, it walks
  home to the town hall nearest it. Once back to 90% it walks out to the army again.
- **Swapping out the wounded** (`ArmyRotateCommand`, the Swaps wounded button; `ArmySystem.Rotation.cs`,
  `ArmyRotationTests`): in a long fight an army changes places in its line, on unless the player turns it off (Swaps wounded: off).
  Once a second, a melee soldier of its main body that is in the fight at close quarters (it struck or was struck in the last
  2 seconds, its foe within 3 columns) and down to half its hit points (`RotatePercent`), but not yet badly hurt (that still
  sends it out of the army to heal, as above), steps back when a fresh soldier of the army stands within 10 columns of it
  (`SwapReach`): a melee soldier at 80% or more (`FreshPercent`) out of the fight for 3 seconds, such as one waiting its turn
  behind the front or just come up. The fresh one is sent at the wounded one's foe; the wounded one walks back behind a healer
  of its side in sight (2 columns behind it, away from the foe), else into the reach of its side's field hospital within 24
  columns (`HospitalReach`), else 6 columns straight back from its foe for a breather (`StepBack`). There it rests out of the
  army's orders, striking only what comes into its reach and chasing nobody, until it is back to 80%, its rest is up (30
  seconds by a healer or hospital, 8 for a breather), the enemy reaches it, it is given an order, or the army stops going
  about its goal (falling back, regrouping, called home); then it is one of the line again, and does not step back again for
  10 seconds (`SwapGapTicks`). The most hurt step back first, each with the fresh soldier nearest it, and at most 2 pairs of an
  army change places a second (`MaxSwaps`), so the line holds rather than melting away. An army bracing for a charge holds its
  ranks. Archers, casters, healers, machines, heroes and colossi do not swap (nor a soldier holding its ground, in a shield wall
  or up on a wall). The army panel says how many rest behind the line and where, and a resting soldier's panel says it was
  swapped out. Computer players from Easy up swap out the wounded of their waves the same way (`AiPlayer.Rotation.cs`): a
  resting soldier still counts toward its wave's strength but the wave's attack orders pass it by until it is rested, and a
  move of the whole wave (falling back, marching on) takes it along. All numbers are first guesses for playtesting.
- **Taking the high ground** (`ArmySystem.Ground.cs`, `PatchUpTests`): an army holding a place, or waiting at its post
  (defend the towns, guard the caravans, clear the lairs, take the ancient sites), stands on the best ground near the
  spot rather than on the spot itself: within 8 columns each way, over ground it can walk to from the spot without
  leaving that square, natural ground (no roof or tree) at least 2 levels above the spot, dry, safe and with at least
  6 of its 8 neighbours walkable. The highest wins, then the nearest; with none it stands on the spot. It is worked out
  once when the goal is set. Its archers then have the high ground, and the enemy must climb to reach it.
- **Choosing the ground** (`ArmySystem.Terrain.cs`, `ArmyGroundTests`): part of adapting to the enemy (Adapts on; Manual
  armies and the player's own orders are left alone: a soldier sent at a foe by name keeps at it). Once a second:
  - *Archers on the high ground* (`Perch`): with the enemy in sight and the army standing (holding its ground, drawing the
    enemy in or bracing) or its melee at grips, each idle archer below the high ground over the enemy (2 levels over their
    average level) walks to the highest natural, dry, safe column within 8 columns of it (`PerchReach`) that is that high
    and no further from the enemy's middle, one archer to a column, and stays up there shooting. One already shooting does
    not stop for a better spot. The panel says how many archers are up ("3 archers on the high ground").
  - *Riders keep to the open* (`OpenGround`): the army's riders (not flyers) leave foes on rough ground (see Terrain under
    Combat) to the foot: one going for such a foe, not yet at grips, turns on the nearest foe it sees in the open, and an
    idle one standing on rough ground steps out onto the nearest open column.
  - *Drawing them onto good ground* (`Bait`): a player's soldiers it sees are coming at it (fighting its side or bound for
    it) and weigh 120% of it or more (`BaitPercent`, the armies of its host by it counting as its own), short of the 200% at
    which reading the battle falls back, and the nearest is still 8 columns off (`BaitNear`). Rather than meet them in the
    open it looks over ground it can walk to within 16 columns (`BaitReach`), on its own side away from them, natural, dry,
    safe, with room round it and never below them, and scores it: 3 points a level, up to 5, for standing 2 or more over
    them; for a narrow way in (the 7 by 7 columns 4 ahead of it toward them, counting those with ground within 3 levels), a
    point for every 4 of the 49 shut, from 14 shut (a bridge, a gap, a pass); against riders (a fifth of their weight), a
    point for every 4 rough columns there (water or bog before it). Ground of 8 points or more (`BaitScore`) will do,
    less a point for every 3 columns away; the best wins. The army marches there in formation facing them (its foot in
    front, its archers behind, which then take the high ground) and waits up to 20 seconds (`BaitSeconds`). Once they come
    within 8 of it, or it is at grips, it fights them there, its soldiers going back to the ground if they stray more than
    twice its hold radius, for up to 45 seconds (`BaitFightSeconds`); if they do not come, or are gone, it takes up its
    goal again at once, and does not draw back again for 90 seconds (`BaitGapSeconds`). It looks again 10 seconds after
    finding no good ground. Not within 32 columns of the town it attacks (the defenders do not come out), not under a
    siege plan's breach, a battle plan's rule, an ambush, a charge or a joint attack, not while bracing or rushing archers,
    nor on the chosen ground of a goal that holds a place, and not for 30 seconds after the army is given a goal
    (`BaitGraceSeconds`). The player is told ("Army 2 is outnumbered by the enemy coming at it, so it draws back to the hill
    at 40,30: the high ground, so they must fight uphill", `GameEventKind.ArmyGround`), and the panel says where it waits and
    why. Computer players' armies (joint attacks, allied calls, ambush parties) do the same. All numbers are first guesses.
- **Reinforcements** (`ArmyRallyCommand`): a building rallied to an army sends the soldiers it trains to join it,
  wherever it is (in place of a rally point; a rally point set later takes its place).
- **Keep strength** (issue #444, `ArmyStrengthCommand`, `ArmySystem.Strength.cs`): turning it on records the army's
  makeup, how many soldiers of each kind it has (heroes left out: they are one of a kind). Soldiers the player adds to
  the army later add to it, and soldiers the player takes out take from it; losses do not. Once a second, while the army
  has fewer soldiers than its makeup (counting those queued at the buildings rallied to it), each finished building of
  the player's rallied to it with nothing queued trains one, of the kind it can train that the army is shortest of, while
  the player can pay and has room in the houses, through the same command a click gives. A soldier that evolves still
  counts, so evolving is no loss. Where it is trained stays the player's choice: nothing is trained without a building
  rallied to the army, and nothing is queued over the player's own training. A kept army is not disbanded when its last
  soldier falls: its rallied buildings build it up again, the recruits gather where they come out and the army takes up
  its goal again. Turning it off forgets the makeup.
- **Training counters** (`ArmyCounterCommand`, `ArmySystem.Counter.cs`, `ArmyCounterTests`): off unless the player turns
  it on for an army, which also keeps it up to strength. While any army of theirs counters, once a second the player
  notes every enemy soldier and monster they see (not workers, caravans, carts or boats) and its role, and forgets one
  not seen for 180 seconds. When a building rallied to a countering army trains one of its losses again, it trains the
  kind that best beats what was seen instead of the kind the army is shortest of: each kind it can train (no hero,
  nothing paid in clan honour, no more mana than the player has) scores 6 for every enemy seen of a role it is strong
  against and loses 4 for every one of a role strong against it (the role table in `data/roles.json`: spearmen against
  riders, riders against archers, archers against spear lines). The best score above 0 is trained, ties going to the
  kind the army is kept at most of; with none above 0 (no enemy seen, or none any kind beats) the loss is trained in
  kind. A counter it cannot pay for yet is waited for, not swapped for a lesser kind. Everything else is as for keeping
  strength: the rallied buildings only, one at a time, while there is room in the houses, nothing over the player's own
  queue. The makeup does not change, so once the enemy is forgotten losses are trained in kind again. Each time it
  starts training a new kind it tells the player which and against what (an alert: "Army 1 now trains spearmen to
  replace its losses: they beat the 11 riders you have seen"), and the army panel says what it trains now and why.
- **Battle calls** (`ArmyCallCommand`): *charge* (every soldier attack-moves at the enemy nearest the body within
  20 columns that the player sees, or else at the goal, war drums beating; it also ends a retreat), *retreat*
  (home without fighting; it waits there until it is given a goal or a charge), and *abilities* (the soldiers and
  heroes use the abilities they have ready that need no target: the charge of war drums, forced march, glamour,
  caltrops and smoke bombs).

- **The general** (`ArmySystem.General.cs`, `GeneralTests`): the player puts armies under their general
  (`ArmyGeneralCommand`; the first appoints one, defending) and picks the war it runs (`GeneralCommand`,
  `WarStrategy`). Every 2 seconds it gives the armies under it their goals, the same goals the player gives, so each
  still marches, reads the battle, adapts and regroups on its own. *Home comes first*, whatever the war: a town whose
  hall has enemies within 24 columns that outweigh the armies there is sent help, nearest first (those attacking a
  town last), until ours weigh half again as much (a unit's weight is its hit points times its damage a second); an
  enemy that outweighs all the armies two to one is met by every one of them at that town, under its towers.
  *Defend our lands*: the rest are posted over the towns to defend them, and an enemy force seen within 56 columns of
  a hall (outside the town) that they outweigh by half again is driven off by the nearest. *Wear them down*: one
  army (with two or more) guards home, and the rest raid the enemy's outlying buildings, seen, more than 30 columns
  from every town hall of theirs seen, not walls, gates or towers, with no more defenders seen round them than the army
  weighs, nearest first and one army to a building; a raid that falls back outmatched leaves that building alone for
  2 minutes; with nothing to raid they hold the border, a third of the way to the enemy. *Take a town* (a click on
  it): all but one guard (with three or more) gather 56 columns short of it on the side of our nearest town (out of
  reach of its towers and the defenders that turn out round it; 110 columns short on the way home, never past our own
  town, whatever the approach, while they have less than the weight the attack takes (moving up only once strong enough), so they wait for reinforcements away from the enemy's
  door; either spot moved toward home off any danger the player knows of, see "Safe marches"),
  and once they weigh 150% of its defence as last seen and are all in place (or have waited 60 seconds with enough in
  place, and those in place at least 60% of their whole weight, so one army never strikes alone while the rest are
  still on the road) they strike together as one host (see "Fighting as one"). The attack fails when half its armies fall back
  outmatched or it is down to 40% of the weight it struck with: the armies fall back 110 columns short of the town on
  the way home, clear of known dangers (those regrouping on their own do so and come there after), and recover there
  for at least 45 seconds and until none is still regrouping or healing (3 minutes at most). The defence that beat it
  is remembered, and the approach changes: from another side a quarter turn round the town (the other way if that
  side's gathering place is in danger), then wearing the town down first (raiding its outlying buildings within 64
  columns until twice its defence), and so on in turn. Reinforcements put under the general mid-attack join the host. With nothing of the enemy's left
  there the town is taken and the general goes back to defending. It says what it does and why (`Says`), and an
  attack, a pull back, help sent home, a force driven off, a raid beaten off or a town taken comes as an alert
  (`GameEventKind.GeneralNews`). Any order of the player's to one of its armies (a goal, a charge or a retreat,
  joining or leaving a host) wins: that army leaves the general's command until it is put back. With no armies left
  under it, it says so.
- **Safe marches** (`ArmySystem.Route.cs`, `SafeMarchTests`): an army marching 40 columns or more plans its way round
  the dangers its player knows of (`Perils`): monster lairs and camps it has seen that are not cleared (the warlord's
  camp among them), out to how far their pack chases and roams plus 10 columns, and enemy town halls it has seen, out
  to 40 columns. When the straight way passes within one, and neither end is inside it (an army clearing a lair, or
  attacking a town, still goes there), it marches first to a waypoint beside it (`Army.ViaX`, `ViaZ`): to the side
  the way already leans, 1 to 2.5 times the danger's reach out from its middle, on dry ground, with both legs and the
  waypoint clear of every danger (or crossing just one other, when nothing better is found). From there it plans the
  next leg, up to 4 waypoints a march; one it gets no nearer for 20 seconds (water or a cliff in the way) it gives up and goes on. It plans once for each place it is sent and again when it goes out after
  falling back, so the cost is small. Every goal's march uses it, the general's armies too; a player's direct orders
  to soldiers never do. Computer players from Normal up send their waves the same way (`AiPlayer.Launch`, `_via`).
  Wild beasts falling on an army on its march (striking one of its soldiers more than 72 columns from where it is
  going, `Beset`): the army closes ranks (`Army.ClosingRanks`), every soldier of it within 40 columns turning on the
  beasts together rather than marching on and leaving those set upon to be pulled down one by one, until none has
  struck it for 5 seconds (30 seconds at most, and not again for as long after); then it marches on. The spot is
  remembered as a danger to its player for 10 minutes, 36 columns round (`FeltCount`, one spot for all within 36 of
  it), and a march that learns of a new danger on the way plans again from where it stands, so the next army that
  way goes round it. On a vast map's frontier the hurt of an army on the march stay with it rather than walk home
  alone through the wilds. A player's soldiers marched by hand get none of this, so the frontier stays as deadly to
  a blind march as ever.

- **Battle lessons** (`ArmySystem.Lessons.cs`, `LessonTests`): each side keeps a short record, for the match, of what its
  rivals have done to it, and only of what it could see itself. Nothing is learned from a rival's side of the fog.
  - *Ambushes*: each side whose soldiers were caught in a rival's sprung ambush (with the surprise), or whose units found
    one lying in wait, remembers the place (`LearnedTrap`; ambushes within 16 columns of one another, `TrapMerge`, are
    one place). The second time at one place (`TrapTimes`) its armies learn it: the place becomes one more danger for safe
    marches, 18 columns round (`TrapPeril`), so every army of theirs marching past goes round it (computer players' waves
    from Normal up too), and the player is told once ("Your armies learned: the Orcs' soldiers lie in wait here (met
    twice). They march round it now", a quiet alert). While an army goes round one the army panel says so ("Going round
    the ambush at 220,310: lain in wait for you there twice"). A trap not met again for 10 minutes is forgotten
    (`TrapForgetSeconds`), and at most 8 are kept (`MaxTraps`).
  - *Ways in*: every 2 seconds each side looks round its finished town halls. Three or more soldiers of one rival seen within
    24 columns of one (`RaidMin`), none of that rival seen there for the last minute (`RaidGapSeconds`), are a new raid, and
    it is counted by the eighth of the compass round the town their middle is in (`SideOf`). Two raids from one side
    (`ApproachTimes`) make it that rival's way in (`Approach`).
  - *Banes*: each of the side's units that falls to a rival's soldier it can see at that moment is counted by the killer's
    role (workers, caravans and carts left out). A role that dealt at least 40% of those losses (`BanePercent`), and at
    least 4 (`BaneMin`), is that rival's bane (`Bane`).
  - The counts of raids and losses halve every 5 minutes (`FadeSeconds`), so the newest habits count most and a habit
    given up is forgotten.
  - *Computer players* act on what they learned, so repeating one trick stops working: they march round the ambushes they
    met twice; an ambush party of theirs that was found, beaten or waited out its time with nothing sprung leaves its place
    spent for 10 minutes, and the next is laid on another spot of the way (more than 16 columns off), or there again if no
    other has cover; once a rival has come at their town from one side twice, their ambushes lie on that side instead of on
    the straight way to the rival's hall; and the battle plans of their armies (`PlanFor`) meet a kind of troops that dealt
    35% or more of their remembered losses (`BaneRulePercent`) before any is in sight: archers rushed, riders met with a
    spear wall, mages and catapults spread against. Their leader says a line when they learn something
    (`LeaderMoment.Learned`, at most one every 2 minutes).
  - Lessons only change the orders armies are given through the commands a player could give, so a replay learns the same
    again. `--no-lessons` in the match runner turns learning off for a whole run, and `--lessons` prints what each side
    learned. All numbers are first guesses.
- **Learning from past battles** (`ArmySystem.Learning.cs`, `ArmyLearningTests`): an army that learns (`Army.Learns`, on for a
  new army; the Learns button beside Adapts, `ArmyLearnCommand`) fights each rival the way its side's losses to that rival
  taught, every side's armies alike (computer players' too). The lesson is the rival's bane (see *Banes* above): the kind
  of their troops that did most of the killing among the side's soldiers, as remembered and fading.
  - *The rival it faces* (`Army.Facing`): once a second, as it adapts, the player whose soldiers weigh most among the enemy
    it sees, or with none in sight the owner of the town it attacks.
  - *What it does* (through adapting, so not with Adapts: off; `Army.Learned` holds what only the lesson brought on):
    their archers its bane, it rushes them once they are 35% of the enemy weight (`LessonRushPercent`, not 60%); their
    riders, it braces for a charge once they are 15% (`LessonBracePercent`, not 30%); their spear lines or heavy infantry,
    its archers keep away from slow foot once it is 40% (`LessonKitePercent`, not 60%); their mages or siege engines, it
    goes spread out from the moment it faces them, before any is in sight, and spreads at 10% (`LessonSpreadPercent`).
    Other banes (sappers, monsters, flyers) teach it nothing yet.
  - *Counters*: a counter army that learns counts the soldiers lost to each hostile rival's bane as enemies met
    (`CounterSeen`), so it trains against the bane when none is in sight, and the counter alert and panel say "met".
  - *The player's word wins*: a battle plan's rules come first (a rule that forces a tactic or keeps one off decides it,
    and what a rule forces is the plan's, not the lesson's), Adapts: off turns lessons off with the rest of adapting, and
    Learns: off turns them off for that army alone.
  - *Telling*: the army panel's Learned line says what it remembers of each rival and what it does about it ("Learned: the
    Orcs' riders killed 9 of yours, so it braces for their riders' charge sooner (doing so now)"). The first time an army
    acts on a lesson about a rival it says so (`GameEventKind.ArmyUsesLesson`, a quiet alert: "Army 2 remembers the Orcs'
    archers (they killed 8 of yours): it closes on their archers sooner"), and a new bane is told too ("Your armies
    learned: the Orcs' riders did most of the killing").
  - `ArmySystem.Teach` (test mode, tests and scripted screenshots) gives a side losses to remember. All numbers are first
    guesses.

Armies are part of the game state. The Army rows of the selection panel (F8, issue #344) form armies and give
goals, setups and calls; see [Playing](playing.md). All the numbers
are first guesses for playtesting.

## Veteran ranks

`src/Sim/Units/CombatSystem.Veterancy.cs` (tests in `RankTests.cs`): every faction's soldiers grow better by
fighting, so an army kept alive is worth more than a fresh one.

- **Soldiers**: a player's unit that can attack and is not a worker, a machine (catapults, rams, siege towers) or
  a boat. Heroes and tamed beasts count. Wild monsters and illusions do not.
- **Valour** (`UnitStore.Valor`): a soldier earns 1 for each hit point it takes off an enemy unit (by a blow, a shot,
  a splash or the bleeding of a wound it cut; nothing for blows on a unit already doomed) and 25 more for each enemy
  unit it kills. Hits on buildings earn none. Valour is never lost while the soldier lives, and a Settlers unit keeps
  it when it evolves. It is apart from the Settlers' experience: a Settlers soldier earns both.
- **Ranks**: Veteran at 120 valour, Elite at 320, Champion at 700 (`CombatSystem.RankValor`). Each rank strikes 5%
  harder (units and buildings alike, in `AttackOf`) and takes 5% less from every hit (after armour and every other
  cut, in `Wound`; a hit still deals at least 1), so a Champion strikes 15% harder and takes 15% less.
- **Rising a rank**: the soldier takes heart (its morale is full again), and its player gets an alert
  (`GameEventKind.UnitPromoted`). A soldier that earns enough for two ranks at once rises once, to the higher.
- In the game: gold chevrons over the head, one a rank; a gold ring and a pop of the chevrons on rising; the rank
  and valour in the unit panel; the count of each rank in a group's panel. Test and scripted runs: `valor A,B,C` in
  `InputScript.cs`; `veterans`, `champions`, `promotions` in `print`.

## Hero levels and skills

`src/Sim/Units/HeroSystem.cs` and `src/Sim/Units/CombatSystem.HeroSkills.cs` (tests in `HeroSkillTests.cs`, skills in
`data/heroskills.json`): every hero (the Settlers' six, Clan Kage's master ninja, the Reptilians' swamp king, the Elves' wildwood queen and the Gravebound's lich) grows as it fights, and picks how.

- **Renown** (`UnitStore.Renown`): from the moment it is a hero, it earns 1 for each hit point it takes off an enemy
  unit (as valour is earned) and 25 for each enemy unit it kills, and 2 for each second it spends building (so the
  Master Builder rises too). It is apart from valour and experience: a hero earns all three.
- **Levels**: a hero starts at level 1 and reaches level 2 at 150 renown, 3 at 400 and 4 at 800 (`HeroSystem.LevelRenown`).
  Reaching a level it takes heart (full morale), its player gets an alert (`GameEventKind.HeroLevelled`), and two
  gold-white rings swell out from under it.
- **Skills**: at each level from 2 its type offers two skills (`HeroSkillDef`), and the player picks one, for good
  (`LearnSkillCommand`). Picks are made in order: the level 3 pick waits on the level 2 one. A hero waiting on a pick
  has a ring under it, the unit panel says so and the hero row has a button for each skill.
- **What skills do** (the `kind` in the data, each with its own numbers; first guesses to be tuned in playtests):
  - *strikes*: each blow or shot that lands on a unit also strikes up to `count` other enemies within `radius` of the
    struck (nearest first), at `percent` of the damage, as a blast's splash is (Sweeping blows, Split shot, Trample,
    Chain fire...).
  - *finisher*: a blow that leaves an enemy unit at or under `percent` of its hit points kills it outright; never a
    hero, a machine or a boat. A red ring snaps shut where it falls. A wild boss is not finished off: the finisher lands a
    crushing blow on it instead (see Boss fights, below).
  - *lifesteal*: `percent` of the damage its blows, splash and strikes deal to units comes back to it as hit points.
  - *second wind*: brought under `below` percent of its hit points and still standing, it gets `percent` of them back
    and full morale, at most once every `seconds`.
  - *warcry*: each enemy unit it kills gives its side's units within `radius` `amount` morale and takes as much from the
    enemies there (not from monsters, heroes, machines or boats).
  - *dread*: each blow of its that lands takes `amount` morale from the struck, as a giant hornet's sting does.
  - *aura*: its rally reaches `radius` blocks further and what it gives (steady, inspire, volley, spur, undermine,
    quicken, hasten) is `percent` stronger; steady is at most 90.
- **Letting the game choose** (`AutoSkillsCommand`, the hero row's Auto skills button): once a second each hero of the
  player that waits on a pick takes the choice that best fits the fight round it (`HeroSystem.AutoPick`, within 10
  blocks): strikes and dread are worth more with more enemies near, a finisher most against one to three, lifesteal and
  second wind more the more the hero is hurt, aura and warcry more with more of its own side near. Ties go to the first
  in the data. Computer players always let it choose (`AiPlayer.Start`).
- Test and scripted runs: `renown N` in `InputScript.cs`; `hero_level`, `hero_pick`, `skills_learned`, `auto_skills`,
  `hero_strikes`, `finishing_blows` in `print`; `scripts/ui-hero-skills-screenshots.sh`.

## Hero tactics

`src/Sim/Units/CombatSystem.HeroTactics.cs` (tests in `HeroTacticsTests.cs`): a player's hero fighting on its own fights
like a hero, not like any soldier, as boldly as its player sets it (`HeroBoldnessCommand`, `UnitStore.Boldness`; the hero
row's boldness button). Every hero starts **Steady**; it can be set **Bold**, **Cautious** or **Off** (no hero tactics: it
fights as any soldier does). Computer players' heroes are Steady too.

- **Sizing up** (`Beats`): an enemy hero or a wild boss in sight is weighed against the hero, each side's might (hit
  points times damage a second, as armies weigh units) with half that of the fighters of its own side within 8 columns
  (`HelpRadius`). Steady wants at least as much as the other side, Cautious half again as much, Bold 60% of it
  (`MarginPercent`). One it is a match for it seeks out: it counts as nearer for its battle sense (30% of the distance,
  `DuelWeight`); one it is not it leaves to the others (four times as far, `OutmatchedWeight`). So a lone Marshal leaves
  a stone giant alone, but with a dozen knights round it a bold one leads the fight on it (and its finisher's crushing
  blows land, see Boss fights).
- **Finishing**: with a finishing blow learned, an enemy at or under the blow's mark counts as nearer (30%,
  `FinishWeight`; not machines or boats).
- **Guarding**: an enemy fighting a hero counts as nearer (50%, `GuardWeight`) for every other unit of the hero's side,
  heroes and soldiers alike, so they close round a hero in trouble.
- **Pulling out** (`StepHeroTactics`, twice a second): down to its boldness's mark (`PullOutPercent`: Cautious half its hit
  points, Steady a third, Bold a fifth; 20 more when what hit it last is a hero or boss it is no match for,
  `OutmatchedExtra`), with an enemy on it (it was hit, or an enemy fighter is within 6 columns), a hero not in an army
  walks out of the fight without fighting. It does not if the enemy it fights would fall in under half the time the
  enemies on it take to bring it down (`Winning`): it finishes that fight first. It goes to a healer of its side in sight;
  else behind its own side, 5 columns beyond the middle of their fighters within 16 columns (two at least) on the far side
  from the enemy (`HeroCover`); else, if no enemy melee fighter within 6 columns is faster than it (`Outrun`: then walking
  off would only give it its back, and it fights on), to its nearest town hall within 120 columns (`PullOutReach`; at home
  already it fights for it), or 14 columns straight away from the enemy. A melee hero with a healer in sight is patched up
  behind it as any soldier is (see Patching up the wounded), and an army's hero is sent home or to a healer by its army:
  both at the hero's own mark (`CombatSystem.Hurt` reads it), so a bold hero stays in the line longer and a cautious one
  leaves sooner.
- **Recovering** (`HeroRecovering`): until it is back to 90% of its hit points (`ArmySystem.HealedPercent`) a hero that
  pulled out holds its ground, striking only what comes within its reach; then, standing idle, it attack-moves back to
  where it left the fight (where it was going, if it was on an attack-move or a patrol), fighting on the way.
- **Direct orders win**: all of this is only for its own fights (fighting what it meets, an attack-move or a patrol). A
  hero told to attack, guard, move or hold its ground does as it is told however hurt, and any order given to one that
  pulled out calls off its going back.
- **On and off** (`HeroTacticsTests.Waves`): a Marshal and four spearmen holding a town against six waves of a rival's
  spearmen (3 to 8 a wave, the last led by the rival's Marshal), two spearmen joining at each wave, twelve times over:
  with tactics off the Marshal lived through 3 of the 12, Steady 5, Cautious 5, Bold 4; the Steady survivors earned
  nearly twice the renown (3987 to 2111), and the side killed about as many (265 of the rival's units to 271).
- Counted: `HeroPullOuts`, `HeroRejoins`; boldness and the spot to go back to are in the units' state hash. All numbers are
  first guesses for playtesting.

## Hero duels

`src/Sim/Units/CombatSystem.Duels.cs` (tests in `DuelTests.cs`; look in `game/scripts/CombatRenderer.Duels.cs`): when two
enemy heroes meet in a fight, one can call the other out to a duel, a short one-on-one in a ring the soldiers round them
leave clear, whose result moves both armies.

- **Who duels**: players' melee heroes (the Marshal, the Horselord, the Breachmaster, the swamp king, the master ninja, the
  six champions below and the mercenary captains who fight hand to hand) with hero tactics on (not Off), on their feet, not hurt (over their
  pull-out mark), not pulled out of a fight and not on a job. Ranged heroes, casters, the Master Builder and monsters
  never duel.
- **Champions** (`ChampionTests.cs`): every faction has a hero that duels. The six that had none (the Orcs, the Deepfolk,
  the Dwarves and the Fey had no hero; the Gravebound only the lich and the Elves only the wildwood queen, who both stand
  back) each have a champion, one of a kind, trained at their barracks (the Deepfolk's brood chamber) once their first war
  tech is in, steadying their side round it (`rally`) and with six skills of its own (`data/heroskills.json`):

  | Champion | Faction | Needs | What it is |
  | --- | --- | --- | --- |
  | Orc warchief (`orc_warchief`) | Orcs | War drums | heavy infantry, 230 hit points, 18 slashing damage; his side round him gets its nerve back fast |
  | Brood champion (`brood_champion`) | Deepfolk | Molting | heavy infantry (a beast, no blood), 200 hit points, quick scything blows, half again as hard after it bursts up out of the ground |
  | Elven blademaster (`elf_blademaster`) | Elves | Thornwood | line infantry, 165 hit points, the fastest blade (0.6 seconds) and quick on her feet |
  | Dwarf thane (`dwarf_thane`) | Dwarves | Book of Grudges | heavy infantry, 250 hit points, the heaviest armour and a shield (30%), sees in the dark, slow |
  | Thorn knight (`thorn_knight`) | Fey | The Wild Hunt | line infantry, 170 hit points, a quick lance; her enchanters' spells come round sooner |
  | Death knight (`death_knight`) | Gravebound | The reaping | heavy infantry (undead), 220 hit points, each blow takes 6 morale; raised for 40 souls too |

  Each (and the swamp king) costs only food, wood and stone, never iron: iron needs Smelting, which computer Orcs, Elves and
  Fey reached so late that they often never trained their champion (issue #613).
  Computer players research the tech that opens their champion early (after Lurkers' strike in their order) and train it
  at once, as they do the swamp king (`AiPlayer.HonourHero`), saving up for it first (training no soldier that would spend a
  good it still lacks, `AiPlayer.SavingFor`, as for a colossus) once a barracks of theirs can train it; it then marches with their waves and stays out of their
  hunting, foray, ruin and world-event parties (`AiPlayer.LeadsWave`), so rival champions meet rather than fall to a lair.
  Models: `scripts/restyle/champions.py`, each the faction's soldier grown bigger, repainted and crowned.
- **Calling out** (twice a second): a hero fighting on its own (or on an attack order) weighs each enemy hero that could
  duel within 18 columns that it sees (`ChallengeRadius`: across the fight, the two striding to meet in the ring),
  one-on-one (hit points times damage a second), and calls out the one it beats most if it has at least its boldness's mark of the other's might: Steady 90%, Cautious 130%, Bold 70% (`ChallengePercent`; Steady was 110% and the champions are near equals, so only the orc warchief, the strongest, ever called anyone out: issue #613). One whose side round it
  is losing (under two thirds of the enemy's might, as hero tactics weigh sides) gambles on 25 less (`DesperatePercent`).
- **Answering**: the one called out takes it up if it has at least its own mark of the other's might: Steady 75%, Cautious
  100%, Bold 55% (`AcceptPercent`; lower than calling out, as a refusal costs), 25 less with its side losing, and at least
  100% with its side over twice as strong (no need to risk itself when the fight is won). So two Steady heroes duel when
  neither is over a third stronger than the other: equals always. A refusal costs the refuser's side within 16 columns 10 morale and gives the challenger's
  as much (`RefuseMorale`); neither hero calls out or is called out for 20 seconds (`RestTicks`). A hero walking off on a
  plain move does not hear the call.
- **Going to meet a rival** (`SeekRadius`): a hero fighting on its own (not on an attack order, a guard or holding its
  ground) with no rival hero within the challenge radius, that sees one within 40 columns it would call out, makes for it,
  fighting through whoever stands in its way, and calls it out once within 18 columns. It keeps after it out of its sight
  while both can still duel; one already at a rival hero or a boss fights that one out first. Counted as `DuelSeeks`.
- **The duel**: the two square off for a second and a half (`SquareTicks`), then fight only each other, whatever they were
  told: orders from their armies or hero tactics wait. Nobody else picks either as a target, the moves of bosses and
  colossi pass the two by (their rings, sweeps and stamps strike everyone else in reach), and the players' soldiers
  standing in the ring (4 columns round the middle between the two, following them) step out of it, as from a boss's ring.
  30% of the blows one lands on the other are parried (`ParryPercent`), and a blow that leaves the other at or under 15% of
  its hit points is the finishing move (`FinishPercent`): it kills it outright, hero or not. A move or stop order of the
  player's walks its hero out, yielding the duel; a duelist that breaks, is taken aboard, put to sleep or frozen yields
  too. A duel with no winner after 40 seconds (`DuelTicks`) is drawn and both part.
- **What it is worth**: the winner takes heart and 120 renown (60 for a yield, `WinRenown`); its side within 16 columns of
  the ring takes 30 morale and the loser's side loses 30 (20 each for a yield; `WinMorale`, `YieldMorale`), which can
  break the loser's soldiers. Both players are told as a duel begins, is refused and ends
  (`GameEventKind.DuelBegun`/`DuelRefused`/`DuelEnded`), and the action camera counts a duel among its best moments.
- **Computer players** judge exactly as players' heroes do (their heroes are Steady), so they call out heroes they beat,
  refuse ones they do not and gamble when their side is losing.
- **Looks**: a gold flare over the hero that calls out and a ring sent to the other (grey and a puff if refused); a gold
  ring closing round the two as they square off, a pool of each side's colour under its hero and a glint passing between
  their blades; white sparks and a flash at each parry; a red-gold blast, a shock ring and a flash for the finishing move;
  the winner in a column of gold light.
- Test and scripted runs: `duels`, `duels_fought`, `duels_refused`, `duel_falls`, `duel_yields`, `parries`,
  `duel_finishers`, `ring_clears` in `print`; `untilduelend` in `InputScript.cs`; `scripts/ui-duel-screenshots.sh`.
  Kept in the state hash: the duels, the heroes resting and the counts. All numbers are first guesses for playtesting.

## Evolution

`src/Sim/Units/EvolutionSystem.cs` is the Settlers' signature: their units earn experience and evolve.
Orc units earn none.

- **Experience** (`UnitStore.Xp`): a Settlers unit earns 1 for each hit point of damage it deals to enemy
  units and buildings, 10 for each enemy unit it kills, 1 for each second of building and 5 for each
  minute it stays alive. The first level needs 150. The rates and levels are in `data/factions.json`.
- **Forms**: at each level a unit can take its next form: one of the unit types in `data/units.json`
  whose `evolvesFrom` names its type. Forms are not trained. Most simply grow stronger; some give something
  and take something: less speed, or a weakness (`weakTo`: that many percent more damage from one role's attacks).

  | From | Forms |
  | --- | --- |
  | Worker | foreman (works half as fast again), militia (line infantry, slower than a spearman; it stops working) |
  | Spearman | knight (heavy infantry, 130 hit points and 12 damage, slow), pathfinder (speed 6, sight 14, +50% from casters), battle priest (heals the most hurt ally within 5 blocks by 4 every 2 seconds), siege engineer (siege: fire pots from 7 blocks that hit buildings at full damage and set trees alight, slow); at a cleared wolf den only, the Wolfheart (see [Cleared dens](#cleared-dens)) |
  | Archer | longbowman (range 12, slower), ranger (speed 5.5, sight 13, +50% from line infantry) |
  | Rider | lancer (18 damage), outrider (speed 10, sight 14, +50% from ranged) |
  | Sapper | tunneller (digs tunnels twice as fast), demolisher (9 damage, slower) |
  | Mage | battle mage (14 damage over a 2-block blast), seer (range 11, sight 15, slower) |
  | Knight (level 2) | the **Marshal**, a hero (below) |
  | Longbowman (level 2) | the **Bowmaster**, a hero (below) |
  | Lancer (level 2) | the **Horselord**, a hero (below) |
  | Demolisher (level 2) | the **Breachmaster**, a hero (below) |
  | Battle mage (level 2) | the **Archmage**, a hero (below) |
  | Foreman (level 2) | the **Master Builder**, a hero (below) |

- **Heroes** (`"hero": true` in `data/units.json`, `HeroTests`): the last forms are heroes, one of a kind. The
  first is the **Marshal**, the knight's form at level 2 (500 experience): 200 hit points, 14 damage, a knight's
  armour and shield. A player has at most one living Marshal: while it lives no
  knight of theirs can take the form (the button says "you have one"), and once it falls the next knight with
  the experience can. A hero never breaks and runs. The Marshal **steadies** its own side's units within 8 blocks
  (and 4 levels), itself included (`"rally": 8`): a death near them costs them half the morale it would
  (`"steady": 50`), and they get 3 morale back a second instead of 1 (`"inspire": 3`). Enemies near it gain
  nothing. In the game the Marshal wears a crown on its helm, gilded pauldrons and a tall banner in its
  owner's colour on its back.
  The second is the **Bowmaster**, the longbowman's form at level 2 (500 experience): 80 hit points, 9 damage,
  range 13 and sight 14. It is one of a kind like the Marshal (each hero on its
  own: having a Marshal does not stop a Bowmaster) and never breaks. It **calls the volleys**: its own side's
  ranged units within 10 blocks (and 4 levels), itself included, deal a quarter more damage
  (`"rally": 10`, `"volley": 25`), to units and buildings alike; foot soldiers, other players' archers and
  archers out of its reach gain nothing, and the bonus ends when it falls. In the game it wears a gold
  circlet over its hood, carries a gilded great bow and a short pennant in its owner's colour on its back.
  The third is the **Horselord**, the lancer's form at level 2 (500 experience): 180 hit points, 22 damage,
  sight 11, heavy barding. It is one of a kind on its own like the others and never
  breaks. It **leads the charge**: its own side's cavalry within 12 blocks (and 4 levels), itself included,
  move a quarter faster (`"rally": 12`, `"spur": 25`), on roads too. A formation keeps its slowest member's pace,
  spurred for the riders near the Horselord, so riders riding with it stay together and arrive sooner. Foot
  soldiers, other players' riders and riders out of its reach gain nothing, and the spur ends when it falls.
  In the game it rides a barded horse with gilded trim, wears a gold helm with a crest in its owner's colour
  and carries a gilded lance with a pennon.
  The fourth is the **Breachmaster**, the demolisher's form at level 2 (500 experience): 120 hit points, 12 damage,
  sight 8, a heavier helm and leather. It is one of a kind on its own like the others
  and never breaks. It **works the breach**: its own side's sappers within 10 blocks (and 4 levels), itself
  included, work half as fast again (`"rally": 10`, `"undermine": 50`): their blows on buildings and walls land
  half as hard again, and they dig tunnels and dig areas in two thirds of the time. Soldiers, other players'
  sappers and sappers out of its reach gain nothing, and it ends when it falls. In the game it wears a
  gold-banded helm with a lamp at the brow, carries a great powder keg bound in gold with a pennant in its owner's
  colour on its back, and a gilded war pick.
  The fifth is the **Archmage**, the battle mage's form at level 2 (500 experience): 90 hit points, 16 damage over
  a 2-block blast, range 9 and sight 10, a little cloth armour. The battle mage gave
  up the terrain spells for its blasts; the Archmage casts all four again (Earth Wall, Ice Bridge, Chasm and Grow
  Forest, see [Terrain magic](#terrain-magic)). It is one of a kind on its own like the others and never breaks.
  It **quickens the spells**: a spell cast by its own side's casters within 10 blocks (and 4 levels), itself
  included, is ready again in half the time, 20 seconds instead of 40 (`"rally": 10`, `"quicken": 100`; where the
  Archmage stood when the tick began counts). A mage that casts out of its reach, other players' casters and
  soldiers gain nothing, a wait already begun keeps its length, and it ends when the Archmage falls. In the game it
  wears a tall hat banded in gold, a mantle in its owner's colour with gilded pauldrons, and carries a gold-shod
  staff crowned with a gold ring round a shining crystal.
  The sixth is the **Master Builder**, the foreman's form at level 2 (500 experience), the worker line's hero: 80
  hit points, 5 damage, sight 8, a little leather on head and body, and it still gathers, builds and farms, twice as
  fast as a worker (`"work": 200`). It is one of a kind on its own like the others and never breaks. It **drives the
  work**: its own side's workers within 10 blocks (and 4 levels), itself included, work half as fast again on top of
  their own speed (`"rally": 10`, `"hasten": 50`): a worker works at 150%, a foreman at 225% and the Master Builder
  itself at 300%. That counts for gathering, building and upgrading, farming, quarrying, digging and cleaning blood;
  walking and hauling are as before. Where the Master Builder stood last tick counts. Soldiers, other players' workers
  and workers out of its reach gain nothing, and it ends when it falls. In the game it wears a leather cap with a
  wide brim and a gold band, a sash in its owner's colour, gilded shoulder pieces, a gold builder's square and a
  rolled plan on its back, and carries a gilded mallet.
  With it every Settlers line has its hero.
- **Veterans' school** (`settler_veterans`, after Craft guilds; the `veterans` tech effect, `VeteranTests`): old
  soldiers teach the young before they march. Every unit a Settlers player trains whose type has forms comes out with
  75 experience, halfway to the first level's 150: a fresh spearman needs half the fighting to become a knight, a fresh
  worker half the work to become a foreman. Only units trained after the research gain it; units already in the field,
  units that come some other way (hatched, hired, tamed) and catapults, rams and ships (no forms) get none. A faction
  whose units earn no experience gains nothing from it. In the game the unit panel shows the experience as for any
  unit, and the tech tree says what it gives.
- **Mentors** (`settler_mentors`, after Veterans' school; the `mentors` tech effect, `MentorTests`): the veterans take
  the young under their wing in the field. While one of a Settlers player's evolved units (any form: a knight, a foreman,
  a longbowman, a hero too) stands within 6 columns (and 4 levels), their units whose type can still evolve earn twice
  the experience (`"percent": 100`): for damage dealt, kills, building and staying alive alike. A veteran does not teach
  itself, but two knights side by side teach each other; a hero, with no forms left, teaches and does not learn; a
  rival's veterans teach nothing. Where the mentors stand is taken at the start of each tick, after its commands
  (`EvolutionSystem.GatherMentors`, `Mentored`). It rewards keeping veterans alive and fighting beside the recruits:
  lose them and the young learn at the old pace. In the game the unit panel says "learning from a veteran", and the
  tech tree says what it gives.
- **Heirs of the fallen** (`settler_heirs`, after Veterans' school, 50 food and 40 stone, 40 seconds; the `heirs` tech
  effect with a `radius` and `percent`, `EvolutionSystem.HeirOf`/`Bequeath` (from `CombatSystem.Resolve`), `HeirsTests`):
  a fallen veteran's sword goes to the youngest in the line, and what he knew with it. When a Settlers player's unit
  dies (a blow, a shot, bleeding out, anything), **half its experience** (`"percent": 50`, rounded down) passes to the
  nearest other living unit of theirs whose type can still evolve, within **8 columns** (and 4 levels) of where it fell;
  ties go to the lowest id. A knight with 300 experience cut down at the gate leaves the spearman beside him 150, most
  of the way to a knight himself. Nothing passes when no such unit stands near, from a unit with no experience, to a
  hero (no forms left), or to a rival's units. It rewards fighting with the recruits close behind the veterans; a
  veteran who falls alone takes all he knew with him. Computer players research it after Hearth and home. The numbers
  are first guesses to be tuned in playtests.
- **Shared glory** (`settler_glory`, after Heirs of the fallen, 60 food and 40 stone, 40 seconds; the `glory` tech
  effect with a `radius` and `amount`, `EvolutionSystem.GloryOf`/`ShareGlory` (from `Killed`), `GloryTests`): every fight
  is told again round the fire that night, and the ones who stood near learn from it. When a Settlers player's unit kills
  an enemy unit (one that would earn the killer its 10 experience, wild monsters too), every other living unit of theirs
  whose type can still evolve within **6 columns** (and 4 levels) of the killer earns **5 experience** (`"amount": 5`),
  half what the killer earns. It goes through the usual earning, so Mentors doubles it beside a veteran. The killer
  earns its own kill as ever and nothing more; heroes (no forms left), catapults, rams and ships, illusions and a
  rival's units learn nothing. It rewards fighting in a body: ten spearmen round a knight's kill each come 5 closer to
  their own first form, while a lone hero's kills teach no one. Computer players research it after Heirs of the fallen.
  The numbers are first guesses to be tuned in playtests.
- **Evolving** (`EvolveCommand`) is immediate and free. The unit keeps its id, place, orders, experience
  and the same share of its hit points; a worker that becomes militia drops its job and load and is no
  longer automatic. Experience is never spent, so a form of a form needs only the next level.
- **Auto-evolve** (`AutoEvolveCommand`): the player can choose the form each unit type takes on its
  own. Once a second, automation evolves the units of that type that can take it.
- **In the game**: your units that can evolve have a gold ring under them. Select them and the panel
  shows a row for each type with a unit ready (or a form chosen for it), with a button per form (hover
  it for what the form gains and gives up) and an Auto button that steps through the forms that type
  takes on its own. A single unit's panel shows its level and experience. Forms wear a gold belt.
  `--xp=N` starts your units with N experience, to try the forms at once.

`--xp=500` starts your units at the second level, to try the Marshal, the Bowmaster, the Horselord, the Breachmaster, the Archmage and the Master Builder at once. `EvolutionTests` has the issue's check: a spearman kills three orc workers, reaches level 1 and becomes
a knight, which hits an orc spearman three times as hard as before (heavy infantry beats line infantry)
but walks a quarter slower. All the numbers are first guesses for playtesting.

## Monsters and taming

`src/Sim/Units/MonsterSystem.cs` is the Orcs' signature: wolf lairs guard the land between the start
areas, and Orcs who beat a wolf keep it.

- **Lairs**: at match start a lair lies on the way from each start area to the map centre, 40 blocks
  out (at most two thirds of the way and at least 20, on dry ground away from buildings), with a pack
  of four wolves around its den. Monsters belong to the wild side (player 7), everyone's enemy, which
  earns no experience.
- **Across the map** (issue #45): more lairs are spread over the map by biome, for each 512 by 512 blocks
  of it: a wolf pack in the grassland, two herds of **wild boar** in the forests and a **stone giant** in the
  hills (in its mountain pass, below), two pairs of **bog horrors** in the swamp and two pairs of **giant crabs** on the beaches (on the
  default 768 map, twice that, rounded down: 2, 4, 2, 4 and 4). A bigger map is wilder, not only bigger
  (`MonsterSystem.WildCount`, `BeyondWildness`): the land beyond the default map's area counts twice, so the
  large 1024 map (`RegionGenerator.LargeSize`, picked on the start screen) has 5.75 times the data's count
  rather than 4 (5, 11, 5, 11 and 11; any other kind likewise), and the default map and smaller ones get as
  many as ever (the vast 1536 map, `VastSize`, 15.75 times). Raiding camps beyond the default map's count go out to
  the frontier rather than to the starts (see [The frontier](#the-frontier-of-the-large-and-vast-maps)). Each den is at least 100 blocks from
  every start and 40 from any other lair or town. A boar herd is three boars (80 hit points, quick, tusks
  that pierce) that pay 200 food; Orcs who beat a boar can ride it, and the spearman becomes a tusker (see
  Beast mounts, below). A stone giant stands alone and is a **late-game boss** (issue #308,
  `StoneGiantTests`): 2400 hit points, slow, heavy armour (4 on every part) and crushing blows of 50
  every 1.75 seconds that sweep (`splash` 2: everyone within 2 blocks of whom it strikes is struck too), so the army a
  match starts with, or twice it, falls before it, and it takes a late army (ten knights, ten longbowmen, six
  lancers, six battle mages and three healers beat it). It pays 600
  stone, 200 iron and 100 gold; Orcs can recruit it or ride it (a giant rider). A bog horror (140 hit points,
  slashing claws) lurks in the swamp's pools (below), heals 2% of its hit points a second even in a fight and follows a fresh blood trail
  well past its leash; a pair pays 120 food. A giant crab (160 hit points, slow, crushing claws) is
  shelled hard all over (head 3, body 5, legs 2); a pair pays 150 food. Each leaves a den with its own
  prizes (see "Cleared dens"). In the data, `biome` and `count` in a `lair` spread it, and `atStarts` keeps
  it at the starts too.
- **Stone giants guard the passes** (`PassTests`; `pass` in a lair in `data/units.json`; the design doc's "Mountains:
  centre ridges" and stone giants that "guard passes", for "gold, iron vein access"): across each hill range a **ridge**
  of sheer stone runs roughly west to east, a third of the way from the range's middle towards the nearer north or south
  edge of the map (`RegionGenerator.RaiseRidges`). It stands 9 blocks or more above the hill, too high to climb, and 7
  columns thick on the default map, and it stops where the hills do or where the river cuts through. Halfway along it
  or nearer, a **pass** 9 columns wide goes through on a level stone floor, the ground on each side eased down or up to
  it a block a column, so it is the short way over the hills (`RegionMap.Passes`); the way round is past the ridge's
  ends. The ridge's rock for 15 columns along it each side of the pass is seamed with **iron ore** (about one block in
  seven) and **gold ore** (one in thirty), a mine in the pass's walls once it is safe to dig there. No lava pool,
  sinkhole, rockfall, gold lode or tree is put in or by a pass, none on a ridge, and no cavern or deep cave comes up on
  a ridge's top (it is brought down round a cavern's way in). The stone giant's lair stands in the middle of each pass
  (one a pass, `MonsterSystem.PlaceInPasses`), where it fits as any lair spread across the map does; a map with no
  pass spreads its giants over the hills as before. Sappers can still tunnel the ridge and workers dig it like any
  stone.
- **Roaming** (issue #65): the wolf packs and boar herds spread across the map roam (`roam` in a `lair`: 32
  blocks for wolves, 24 for boars). Every 20 seconds, unless it is fighting, the pack wanders on together to
  another spot within that distance of its den (on dry ground, away from buildings), and it guards round where it
  is rather than round the den: it goes after any unit, workers too, within its guard radius of that spot, and
  its leash is measured from there. The starts' wolves, the city-states' monsters and the rest stay home.
- **Packs spread** (`SpreadTests`; `spread` and `spreadTo` in a lair in `data/units.json`, `MonsterSystem.Spread`): the
  wolf packs, boar herds and shade stalker dens spread across the map found new lairs the longer they are left. Every
  `spread` seconds (300 for wolves and stalkers, 360 for boars; the first time only after twice that, so not before
  the tenth minute) a lair whose pack is at full strength (at least the
  pack it started with in the wild) and not fighting has a new pack born by its den, as many as a lair starts with,
  which walks off to a den of its own: a column within 64 of the old den (`SpreadRange`), in the same biome, that fits
  as a lair spread across the map does at match start (100 from every start, 40 from every other lair and town) and is
  at least 40 columns from every building (`SpreadBuildingGap`), so packs spread through the wild and not into towns.
  The new lair roams, grows and spreads in turn and leaves a den with its prizes like any other. A lair stops founding
  new ones while `spreadTo` lairs of its monster spread across the map stand for each 512 by 512 blocks of map (2 for
  wolves, 3 for boars and stalkers: on the default map 4, 6 and 6, against 2, 4 and 4 at the start), so a corner of
  the map nobody clears fills up with dens, and clearing them early keeps it down. The starts' own wolf lairs, the
  city-states', the caverns' and the swamp's, beaches', passes' and spiders' monsters do not spread. All numbers are
  first guesses for playtesting.
- **The cavern** (issue #65, `CavernTests`): on maps at least 384 blocks across, the cavern under the hills has
  three nests of **cave crawlers** spread along it, from near the way in to near the far end, and a **cave wyrm**
  alone in its deepest chamber (the furthest on foot from the way in). A crawler (40 hit points, quick, piercing
  bites) is weak alone, but a nest of five comes at once; a nest pays 30 iron and 40 coal and leaves no den. The
  wyrm is the cavern's boss: 700 hit points, slow, armoured all over, with a crushing bite; it pays 150 stone and
  120 iron, and its den gives the **wyrm crystal**. In the data, `cavern` in a `lair` is `along` or `deepest`, with
  `count` lairs. A bigger map's further hill ranges each have a cavern of their own (issue #67; two on the
  default map), with the crawler nests but no wyrm: the wyrm lives in the main one only.
- **The deep caves**: the default map is 128 layers high, and under the land lie 64 layers of rock with two levels
  of caves running under most of the map: big domed chambers about 120 blocks apart, joined by winding tunnels,
  with sloping shafts between the levels, a tunnel down from each hill cavern, and a few long ramps that come up in
  open country well away from the starts. Units walk all of it. The walls are seamed with iron ore, coal and
  crystal, and the deeper down, the more crystal. Crystal and stone spikes rise from the floors and hang from the
  roofs, giant mushrooms stand from floor to roof in the upper chambers, and pools of
  water lie in the floors, with pools of lava in the lower level. Every fourth chamber (none within 100 blocks of a
  start) is a nest of cave crawlers, one nest a chamber; a hill cavern's own lairs stay in the cavern, not down its
  tunnel to the deep caves (`DeepCaveTests`).
- **Bog horrors lurk in the water** (`LurkTests`; `lurk` and `ambush` in a lair in `data/units.json`): the design doc's
  ambush from water. A bog horror lair finds the shallow pools by its den (water one block deep, within its guard
  radius of 9 columns and 4 levels of the den, nearest first, at least two columns apart) and each horror of the pair
  waits in its own pool, sunk to its eyes (`MonsterSystem.Submerged`: wild, nothing to fight, its feet in water). With
  nothing to do it walks back to its pool rather than to the den. Lying there it is hidden: with fog of war on,
  players see it only within 3 columns of one of their units (`VisionSystem.SpotSubmerged`, `Close`), however clear
  the view, and nobody's units go after it on their own from further off. It comes up at whoever comes within its
  guard or its sight, and **its first blow out of the water does twice the damage** (`"ambush": 100`, percent more;
  `MonsterSystem.Spring` from `CombatSystem.Wound`); after that it strikes as usual, and once back in its pool it
  lies in wait again. A lair with no water near its den waits on the bank as before. All numbers are first guesses.
- **Giant spiders nest in caves in the hills** (`SpiderTests`; `giant_spider` in `data/units.json`, `web` on a unit or a
  relic, `CombatSystem.Webs.cs`; the caves: `RegionGenerator.HillCaves.cs`, `RegionMap.HillCaves`/`HillCaveMouths`,
  `MonsterSystem.PlaceInCaves`, `cave` and `totem` in a lair): each hill range has two **hill caves**, a tunnel three
  columns wide running into the hillside away from the range's middle and climbing down a level every two columns to a
  round chamber 6 columns across from its middle, under the hill's solid ground (four caves on the default map, none
  near a start, a ridge, a pass, the cavern or a ruin). A nest of three giant spiders lies at the bottom of each, round
  a **spider totem** at the back of the chamber (a 3 by 3 pole of the wild side's, 4 high, wound in silk with a spider's
  head on top). On a map with no hill caves the nests are spread over the hills instead, the totem on the den. The
  spiders stay home: 70 hit points, quick (5.5), light piercing bites (7), sight 9, guarding 10 columns round the den
  (and no more than 4 levels above it, so units walking over the hill are left alone) with a leash of 16. **They spit
  webs**: a spider fighting a unit further off than its bite, up to 8 blocks away with a clear line, spits a gob of web at
  it every 6 seconds (`"web": { "pace": 40, "time": 3, "range": 8, "every": 6 }`, `CombatSystem.StepWebs`), so for 3
  seconds it walks at 40% of its pace, a fresh web starting the time again: whoever turns and runs from a nest is run
  down, archers shooting from afar are pinned, and riders lose their speed. A unit already webbed is not spat at again
  until it is free. **Their bite poisons** (`"poison": { "damage": 2, "time": 6 }`, `UnitDef.Poison`,
  `CombatSystem.Envenom`/`StepPoison`, `UnitStore.Poisoned`): each bite that lands (not one a shield stops) poisons
  the bitten, who loses 2 hit points a second for 6 seconds after the last bite, landing with the tick's hits like
  bleeding and killing as bleeding does; a healer stemming the unit's bleeding draws the poison out too. In the game the
  unit's panel says "(poisoned, Ns)". Ships and machines are never webbed nor poisoned, nor spiders themselves.
  **Killing the spiders does not clear the nest: knocking the totem down does**, whether the
  spiders are dead or not (those left go on guarding the den). It pays 80 food and 40 wood to the side that struck the
  totem last, if it does not tame monsters, and either faction then takes up the **spider silk** from its den (a relic:
  +1 damage, and its bearer's blows web whom they strike, at 60% for 2 seconds). Orcs beat spiders as they beat any
  monster, and keep them. Computer players' hunting parties go down into the cave and, with no spider in sight, knock
  the totem down (`AiPlayer.Hunt.cs`, `MonsterSystem.TotemOf`). In the game the strands hold a webbed unit to the ground
  round it until it tears them, and its panel says "caught in a web (Ns)". All numbers are first guesses for playtesting.
- **Giant hornets swarm from hives in the forests** (`HornetTests`; `giant_hornet` in `data/units.json`, `fear` on a unit or a
  relic, `CombatSystem.Fear.cs`, `hornet_hive` in `data/buildings.json`): two nests for each 512 by 512 blocks of map
  (four on the default map) lie in the forests, spread like any lair (100 from every start, 40 from every other lair and
  town). Each is a **hornet hive**, a great paper nest wrapped round a dead stump (a 3 by 3 totem of the wild side's, 4
  high), in a **glade**: no trunk stands within 7 columns of it and the crowns of the trees felled for it are gone too
  (`MonsterSystem.TotemGlade`; a totem underground, the spiders', is left as it is), so it is seen from above. A swarm
  of five hornets guards it: 30 hit points, quick (7), light piercing stings (4, every 0.8 seconds), sight 10, guarding 10
  columns round the hive with a leash of 18. **Their stings frighten** (`"fear": 6`): each sting that lands (not one a
  shield stops) takes 6 morale from the stung, landing with the tick's hits, so a swarm breaks a squad and sends it home
  running long before it has killed many (a unit routs at 25 morale, as it does when its friends die round it). A hero
  near the stung takes its share of the sting out (the Marshal's steadying halves it), and heroes themselves, monsters,
  ships and machines are never frightened. **The hive hatches a new hornet every 20 seconds** while it stands (`"grow":
  20`) back to a swarm of five (`"growTo": 5`; a nest with a totem may hatch only back to strength), even once the whole swarm is dead (`MonsterSystem.Step`), so swatting hornets never clears the
  nest: **knocking the hive down does**, as the spiders' totem does. It pays 120 food and 30 wood (honey and comb) to the
  side that struck it last, if it does not tame monsters, and either faction takes up the **queen's sting** from its den
  (a relic: +2 damage, and each blow of its bearer's that lands takes 8 morale from whom it strikes). Orcs beat hornets
  as they beat any monster, and keep them. Computer players' hunting parties go for the hive once they are near it,
  hornets or no hornets (`AiPlayer.Hunt.cs`), since the swarm comes back. All numbers are first guesses for playtesting.
- **Gnoll war camps raid the towns** (`GnollTests`; `gnoll` in `data/units.json`, `raid` in its lair, `gnoll_camp` in
  `data/buildings.json`, `MonsterSystem.Raids.cs`): one camp for each 512 by 512 blocks of map (two on the default map) lies in
  the grassland, spread like any lair (100 from every start, 40 from every other lair and town), round a **war totem** of the
  wild side's (a 3 by 3 pole hung with hides and bones, a hyena's skull on top, 4 high). A pack of four **gnolls** guards it:
  hyena-headed raiders, 120 hit points, quick (6), slashing flails (10 every 1.1 seconds), sight 11, guarding 12 columns round
  the totem with a leash of 18. **The totem takes in a new gnoll every 60 seconds** while it stands (`"grow": 60`), up to seven
  (`"growTo": 7`), even once every one of them is dead, so killing gnolls never clears the camp: **knocking the totem down
  does**, as the hornets' hive. **Raids** (`"raid": { "first": 900, "every": 300, "party": 4, "range": 160, "carry": 25,
  "give": 180 }`, `LairDef.Raid`): from the fifteenth minute, and every five minutes after, a camp with more than four gnolls,
  none of them fighting, sends four of them (the newest) at the players' storage (a town hall, storehouse or the like) nearest
  the camp within 160 columns, and that storage's owner hears of it ("4 gnolls from a war camp are coming to raid your town",
  a `LairRaid` event). The raiders fight whatever they meet on the way, and the leash no longer holds them. Each one that comes
  within 3 columns of the storage (`MonsterSystem.StealReach`) **carries off up to 25 of the good it holds most of** (the first
  in the list of goods on a tie) and runs home with it, turning to fight nobody; one that finds the storage empty batters it. A
  storage knocked down or taken sends the raid to the same player's next one within range; with none, or once the raid has
  lasted 180 seconds, the raiders still on their way go home empty-handed. Brought home, the goods go on the camp's **hoard**
  (`Lair.Hoard`). **A laden gnoll killed or beaten on its way home pays its load** into its killer's storage nearest it, so
  chasing raiders down gets the goods back; whoever knocks the totem down gets the camp's reward (120 food, 40 wood, 40 gold)
  **and its whole hoard** (`Lair.Spoils` lists both), and no raid comes from it after. Either faction takes up the
  **packlord's flail** from its den (a relic: +30 hit points, +4 damage). Orcs beat gnolls as they beat any monster, and keep
  them. Computer players' hunting parties go for the totem once they are near it, gnolls or no gnolls, as for the hornets'
  hive (`AiPlayer.Hunt.cs`). **The camps are dealt round the starts** (`MonsterSystem.InRaidReach`): the first camp is put
  where it is nearer the first start than any other and within 136 columns of it (the raid's range less
  `MonsterSystem.RaidReachMargin`, 24), the second the second start's, and so on round again, so on the default map each
  side has one camp raiding it; a camp with no such ground for its start goes anywhere in the grassland, as before.
  Computer players fight raids off (see "Raided by monsters" under the computer players). All numbers are first guesses
  for playtesting.
- **Werewolves keep the hours of the moon** (`WerewolfTests`; `werewolf` in `data/units.json`, `hunt` in its lair,
  `LairDef.Hunt`, `MonsterSystem.Night.cs`): one den for each 512 by 512 blocks of map lies deep in the forest, spread like
  any lair (100 from every start), a hollow under the roots of an old oak stump. A pack of three **werewolves** lives there:
  hulking grey wolves that walk like men, 160 hit points, quick (7), slashing claws (14 a second), sight 12, armour 1 on the
  body, guarding 10 columns round the den with a leash of 16; they follow blood trails, and **their wounds close by night**
  (3 hit points a second out of the daylight, `nightRegen`, as the trolls'). With day and night on:
  - **By day the pack sleeps at its den** (`Lair.Sleeping`; each lies asleep as under the Fey's enchanted sleep,
    `UnitStore.Asleep`): it does not stir for whoever walks past, so a den can be found and crept up on in daylight and the
    first blows struck at sleepers. **Anything that hurts one rouses all of it**, and it guards its den as any pack does until
    it has had nobody to fight for 15 seconds (`MonsterSystem.RouseTicks`) and all of it is back home, then lies down again.
  - At dawn and dusk the pack is awake and guards its den.
  - **By night it hunts** (`"hunt": 80`): each of the pack with nothing to do goes after the unit nearest the den within 80
    blocks (and 16 levels, `MonsterSystem.HuntHeight`) that **stands out of the light** (`Lights.Lit`: lanterns, torches, lit
    houses and halls, lava), workers too, unless the player has Beast lore. **The pack shuns the light**: one whose quarry
    steps into the light breaks off and looks for other prey, and one further than 96 blocks from the den (hunt plus leash)
    goes home. So the woodcutters out in the dark woods are its prey, and a town's lights are its shelter: build lanterns by
    the far woodlots, call the workers in at dusk, or go and burn the den out by day.
  With day and night off the pack guards its den as any pack does, day and night. Whoever clears a den takes 60 food and
  60 gold, and either faction takes up the **moonfang** from it (a relic: +25 hit points, +4 damage). Orcs beat werewolves
  as they beat any monster, and keep them. All numbers are first guesses for playtesting.
- **Pirates raid from the sea** (`PirateTests`; `pirate` and `pirate_sloop` in `data/units.json`, `sea` in the pirate's
  lair, `LairDef.Sea`/`SeaRaidDef`, `pirate_cove` in `data/buildings.json`, `MonsterSystem.Pirates.cs`): two **pirate coves**
  for each 512 by 512 blocks of map lie on the coast (`MonsterSystem.PlaceCoves`, placed after every other lair so the rest
  lie where they did), spread like any lair (100 from every start, 40 from every other lair and town), on the beach if they
  can be, else on any shore. A cove needs **open water within 8 columns of its den** (`MonsterSystem.CoveShore`) that a boat
  can be boarded from the shore and that is **joined to at least 600 columns of water** (`MinSea`): a pond or a dry map gets
  no cove, so maps with little or no open water simply have no pirates. Each cove is a **lookout** of the wild side's (a 3 by 3
  post of driftwood, 5 high, a crow's nest and a black flag on top) guarded by four **pirates** (100 hit points, quick (6),
  cutlasses slashing 11 a second, sight 11, armour 1 on the torso, guarding 12 columns with a leash of 18); the lookout takes
  in a new pirate every 60 seconds while it stands, up to seven, so only **knocking the lookout down clears the cove**. Its
  **pirate sloop** lies at its berth, the water nearest the den: a black-hulled boat that nobody builds (180 hit points,
  speed 6.5, 6 seats, a 60-goods hold, a swivel gun hitting 9 every 1.5 seconds at 7 columns, twice as hard on boats).
  **Raids** (`"sea": { "first": 720, "every": 300, "party": 4, "range": 200, "carry": 30, "give": 240, "rebuild": 240 }`,
  `Cove`, `CoveState`): from the twelfth minute, and five minutes after each raid comes home, a cove with more than four
  pirates, none of them fighting, and prey in reach sends four (the newest) aboard; those not aboard in 45 seconds stay
  home. With no prey in reach it looks again every 30 seconds.
  - **Boats first** (`Hunting`): the sloop goes after the players' boat (any: fishing boats, schooners, ships, bombard ships)
    within 200 columns of the den that it can sail to, nearest by water, and sinks it with its gun; as a schooner does, it
    takes **half of what a boat it sinks carried** into its hold (`CombatSystem.SeaPlunderOf`). Then the next, while its hold
    has room.
  - **Then the harbour towns** (`Landing`, `Ashore`): with no boat in reach, the sloop sails for the players' storage nearest
    the den within 200 columns that has water the sloop reaches within 8 columns of its middle, and its owner hears of it ("A
    pirate sloop is making for your shore with 4 pirates aboard", a `LairRaid` event). It puts the crew ashore; each pirate
    that comes within 3 columns of the storage carries off up to 30 of the good it holds most of and walks back aboard, and
    one that finds it empty batters it, as the gnolls do. A laden pirate killed pays its load to its killer's storage.
  - **Home** (`Returning`): once every pirate still alive is back aboard, or the raid has lasted 240 seconds (those still
    ashore 45 seconds after that are left behind to guard where they stand), the sloop sails to its berth; what it and the
    crew carry goes on the cove's hoard and the crew is put ashore.
  **Sinking the sloop at sea drowns whoever is aboard**, and grappling it and taking it gives you the sloop; either way the
  cove has a new one at its berth 240 seconds later while the lookout stands. **Whoever knocks the lookout down** gets the
  cove's reward (120 gold, 60 food, 40 planks) and its whole hoard, either faction takes up the **captain's cutlass** (a
  relic: +20 hit points, +5 damage), and **the sloop is theirs** once no pirate is aboard (one at sea sails home and puts its
  crew ashore first; `GameEventKind.BoatTaken`). Orcs
  beat pirates as they beat any monster, and keep them. All numbers are first guesses for playtesting.
- **Barrow wights walk by night** (`BarrowTests`; `barrow_wight` in `data/units.json`, `barrow` in its lair,
  `LairDef.Barrow`/`BarrowDef`, `UnitDef.Undead`, `MonsterSystem.Barrows.cs`): one **barrow** for each 512 by 512 blocks of
  map lies in the grassland (`MonsterSystem.PlaceBarrows`, placed after every other lair, its dead rising at the first step,
  so the rest lie where they did and every unit keeps its number), spread like any lair, a long grassy burial mound with a
  stone doorway. Four **barrow wights** lie in it: dead knights in rusted mail, 80 hit points, slow (4.5), a rusted sword (9
  every 1.25 seconds), armour 1 on the body, sight 10, guarding 10 columns round the barrow with a leash of 16. **Their
  touch chills the heart**: every blow that lands takes 4 morale (`fear`). They **do not bleed**, and **the undead cannot
  be tamed**, not even by Orcs, who beat them and take the reward instead. **The barrow raises its dead again**: one every
  60 seconds, up to 6, even once all are cut down, so killing them is never enough. With day and night on:
  - **By day they lie still in the barrow** (as the werewolves sleep, `Lair.Sleeping`), roused only by harm, and **the sun
    burns any caught out in daylight** more than 8 columns from it (3 a second, `SunBurn`).
  - **By night they walk on the nearest town**: from the tenth minute (`"first": 600`), each night the wights go for the
    players' storage nearest the barrow within 160 columns (`"range"`), fighting whatever they meet on the way, and batter
    it till dawn sends them home (`Lair.WalkTarget`, `Walks`; the owner gets an alert, `GameEventKind.LairRaid`).
  - **Only a rite lays them to rest**: a unit that heals (a healer, priest, druid and the like) **standing within 4 columns
    of the barrow for 20 seconds** (`"rite"`, `Lair.Rite`, `RiteBy`, `MonsterSystem.RiteSayer`) consecrates it. The rite
    rouses the dead, so the healer needs an escort; it starts over if the healer leaves or falls, or another player's healer
    takes it up. Consecrated, the barrow is cleared for good (`Lair.Consecrated`): the dead in it fall, none rise again,
    whoever said the rite takes 150 gold and 40 iron, and its den gives the **barrow blade** (a relic: +20 hit points, +4
    damage). Computer players hunt a barrow only when they have a healer to bring along (`AiPlayer.Huntable`, `Healer`).
  With day and night off (as in AI matches) the wights only guard their barrow and rise again. All numbers are first guesses
  for playtesting.
- **Bandits waylay the roads** (`BanditTests`; `bandit` in `data/units.json`, `waylay` in its lair, `LairDef.Waylay`/`WaylayDef`,
  `bandit_hideout` in `data/buildings.json`, `MonsterSystem.Bandits.cs`): one **bandit hideout** for each 512 by 512 blocks of
  map lies in the forest, at least 72 columns from every city-state and every start (`MonsterSystem.PlaceHideouts`, `HideoutTownGap`, placed after every other lair, its outlaws coming at the first step,
  so the rest lie where they did and every unit keeps its number), spread like any lair, round a lookout platform of lashed
  poles hung with green cloaks. **No glade is cleared round it**, so the trees hide it from afar (forests screen sight): it is
  found by walking into the woods or looking down from high ground. Four **bandits** keep it: hooded outlaws in green
  cloaks, 90 hit points, quick (6.5), long knives slashing 9 a second, armour 1 on the torso, sight 11, guarding 10 columns
  with a leash of 16; the hideout takes in a new bandit every 60 seconds while it stands, up to seven, so only **knocking the
  hideout down clears it**.
  - **Lying in wait** (`"waylay": { "first": 600, "every": 180, "party": 4, "range": 160, "wait": 150, "spring": 10,
    "escort": 8, "carry": 40, "strike": 50 }`): from the tenth minute, and three minutes after each ambush ends, a hideout more
    than four strong with none of it fighting looks at the players' caravans and carts on the move within 160 columns. On each
    one's straight way from where it is to where it is going it takes the column nearest the hideout, and of those the one
    nearest the hideout, on dry ground at least 20 columns from every player's building (`MonsterSystem.AmbushSpot`,
    `AmbushTownGap`): bandits waylay the roads, not the towns. With nothing on the move it looks again 5 seconds later. Four
    of the newest go there and lie in wait (`WaylayState`). **Lying in wait they are hidden** as a bog horror in its pool is
    (`MonsterSystem.LyingInWait`, `Hidden`): with fog of war on, players see them only within 3 columns of one of their units,
    nobody's units go after them on their own from further, and they go for nobody on their own either. The game draws them
    crouched. A player with a caravan or cart within the range whose unit comes close enough to see them is warned once
    ("Your scouts spotted 4 bandits lying in wait by the road", `GameEventKind.AmbushSpotted`).
  - **The ambush**: the first caravan or cart of a player's to come within 10 columns of them is fallen on, **unless it has
    an escort**: at least as many of its owner's fighting units (not workers, caravans, carts or boats) within 8 columns of it
    as there are bandits lying in wait. An escorted one is let pass and the bandits stay hidden. Each bandit's first blow out
    of the ambush lands 50% harder (`MonsterSystem.Spring`), and the owner hears of it ("Bandits ambushed your caravan on the
    road", `GameEventKind.Ambushed`). From then on the hideout counts as raiding that player (`Lair.RaidPlayer`), so
    computer players fight the bandits like raiders and hunt the hideout first (see "Raided by monsters").
  - **Robbing**: each bandit that comes within 2.5 blocks of the caravan or cart takes up to 40 of what it carries and makes
    for the hideout with it, fighting nobody; the rest cut it down. A caravan robbed bare fetches a new load before it trades
    again (`EconomySystem.Robbed`). Once it is down, robbed bare, or after 30 seconds, the party goes home; one that waits
    150 seconds with nothing passing goes home empty-handed, and one that cannot reach its spot in 90 seconds gives it up.
    Brought home, the goods go on the hideout's **hoard**; **a laden bandit killed on the way pays its load** into its killer's
    storage nearest it, as the gnolls do.
  **Whoever knocks the hideout down** gets 100 gold, 60 food and 40 wood and its whole hoard, no ambush comes from it after,
  and either faction takes up the **bandit chief's hood** from its den (a relic: +20 hit points, +4 damage). Guard the
  caravans (see Armies) answers an ambush, and Clear the lairs finds the hideout once its den is known. A hideout placed in
  test mode takes in the bandits it needs and lays an ambush as soon as a caravan or cart is on the move. Orcs beat bandits
  as they beat any monster, and keep them. All numbers are first guesses for playtesting.
- **Harpies fly over the walls** (`HarpyTests`; `harpy` in `data/units.json`, `flies` on a unit, `UnitDef.Flight`/`FlightDef`,
  `perch` in its lair, `harpy_eyrie` in `data/buildings.json`, `UnitMovement.Flight.cs`, `CombatSystem.Flight.cs`,
  `MonsterSystem.Flyers.cs`): the first flyers. Two **harpy eyries** for each 512 by 512 blocks of map stand in the hills,
  each climbed to the highest ground within 6 columns of where it was dealt (`MonsterSystem.Perch`), a ring of planks round
  a nest on a stone footing. Three **harpies** keep one: winged women in slate feathers with yellow talons, 70 hit points,
  speed 6, slashing blows of 9 every 2.2 seconds, sight 14; the eyrie hatches another every 45 seconds while it stands, up
  to six, so only **knocking the eyrie down** clears it.
  - **Flight** (`flies` with `height`, `low`, `snatch`): a flyer takes no path. It flies straight at where it is going, 6
    blocks over the highest ground under it and up to 6 columns ahead, so walls, cliffs, rivers and the sea are nothing to
    it; it does not fall, and rising ground lifts it at once. It climbs a level every 3 ticks (back up in about a second) and
    drops a level a tick. With nothing to do it lands where it is.
  - **Out of reach in the air**: while a flyer is more than 3 levels over the ground (`Aloft`) no one fighting on foot can
    strike it; only shots (archers, towers, mages, siege engines) reach it. To strike, it **dives** at its foe, strikes from
    beside it, and **stays down** for 1.5 seconds after each blow (`low`, `UnitStore.Low`), which is when spearmen and
    swordsmen get their blows in; then it climbs away again.
  - **Picking off the weak** (`CombatSystem.PreyWeight`): harpies go for workers, carts, herds and stragglers before
    soldiers; a soldier with another of its side within 4 columns counts as 4 times as far off.
  - **Snatching**: a harpy out on a raid with nothing in its talons that strikes a worker or cart carrying goods takes up
    to 20 of them (`MonsterSystem.Snatch`), joins the raid if it was not on one, and flies them straight home to the hoard.
  - **Raids** (`raid` in its lair, as the gnolls'): from minute 12, every 4 minutes, three harpies fly at the storage of
    any player within 180 columns of the eyrie, straight over any wall round it and over anyone in the way (raiding
    harpies are after the goods, not a fight: `MonsterSystem.GoRaid`), and carry off 20 goods each. The owner is warned
    ("3 harpies from an eyrie are flying at your town"). A laden harpy killed on the way pays its load into its killer's
    storage. An eyrie placed in test mode hatches up to raiding strength at once and sends its first raid within 5 seconds.
  - **Carrying soldiers off** (`TalonTests`; `lift` under `flies`, `LiftDef`, `CombatSystem.Talons.cs`, `UnitStore.Clutch`/
    `Clutched`/`Plunge`): a harpy whose dive lands on a soldier on foot with nobody of its side within 4 columns, of at
    most 120 hit points (a spearman or an archer, not a knight; never a rider, engine, hero, boss, flyer or ship), snatches
    him up. Carrying him it fights nobody, climbs 3 levels over its flying height and makes for its eyrie (or, with none or
    its eyrie within 12 columns, straight away from his side) at 55% of its pace; he hangs under it, kicking, out of everyone's reach. After 3.5 seconds, or once it
    gets where it was going, it lets go: he falls, faster each tick, and lands losing 8 hit points for each level beyond 3
    that he fell (none into water), and the harpy dives on him again where he lies. **Shoot it down**: a harpy that loses
    18 hit points while it carries one (or is killed, stunned, put to sleep, frozen, webbed or brought down) lets go at
    once, and just after the grab that is hardly a fall. Shooters weigh a harpy carrying one of their side as far nearer
    (15%), blades 40%. **Keep together**: soldiers in company are only raked. The player is warned ("A harpy has snatched your
    spearman up into the air"). Armies with judgment read harpies about (the `Skyward` tactic,
    `ArmySystem.Talons.cs`): their shooters go at the harpies, the one carrying a soldier of theirs first, and a soldier of
    the main body standing off on his own with nothing to fight walks back in to the nearest of the rest. Computer players
    turn their shooters at home within 30 columns, and any within 14, on a harpy carrying one of theirs
    (`AI/AiPlayer.Harpies.cs`). Drawn: the soldier hauled up by the shoulders gripping at the talons and kicking, swinging
    under the harpy like a weight on a rope, the harpy labouring with its legs locked down and wings beating wide; let go,
    he falls flailing and turning, and lands crushed onto his knees in a burst of dust and clods; a harpy shot into letting
    go bursts into drifting feathers, and one shot dead spins as it plummets (`UnitRenderer.Talons.cs`,
    `Detail/DetailedUnits.Talons.cs`, `CombatRenderer.Talons.cs`; `scripts/ui-talons-screenshots.sh`).
  **Whoever knocks the eyrie down** gets 60 food, 40 iron and 60 gold and its whole hoard, and Orcs or Settlers take up the
  **storm pinion** from its nest (a relic: +20 hit points, +3 damage). A harpy shot down out of the air plummets to the
  ground. All numbers are first guesses for playtesting.
- **Gargoyles turn to stone by day** (`GargoyleTests`; `gargoyle` and `warden_gargoyle` in `data/units.json`, `stone` on a
  unit, `UnitDef.Stone`/`StoneDef`, `UnitStore.Stone`/`Crack`, `MonsterSystem.Gargoyles.cs` (`PlaceRoosts`, `RaisePlinths`,
  `Perched`, `Petrify`, `StartCrack`, `Disturb`, `KeepRoost`, `RoostPrey`, `Stooped`, `CarveWardens`, `KeepWardens`),
  `CombatSystem.Damage`/`FindTarget`, `Lair.Perches`/`RoostNight`; only with day and night on, not in missions or
  Survival): flyers that are not harpies. One **roost** for each 512 by 512 blocks of map stands on a hilltop in the hills,
  placed after every other lair: a broken watch-post, a stone column three high with three plinths round it, and a
  **gargoyle** crouched on each. A gargoyle is a horned thing of grey stone with bat wings and ember eyes, 160 hit points,
  speed 6.5, crushing blows of 13 every 2.4 seconds, armour 2, sight 13; it does not bleed.
  - **Stone by day**: a statue does nothing, and it looks like part of the ruin. Blades and arrows deal it **a quarter**
    of their harm, hammers, clubs, workers' tools and siege stones **half again**, and it mends 4 hit points a second. No
    one strikes at a statue on their own (only units with crushing blows pick one out); order the attack. Statues offer
    no opening to a quick blade.
  - **Cracking awake** (`crack`): at nightfall, or by day when a foe comes within 3 columns of one or anything hurts one,
    the whole roost cracks, one after the other, taking 3 seconds while still stone. So a band of workers or hammers sent
    by day gets its blows in first and the gargoyles fight it awake but at home, not in the dark.
  - **The night's hunt** (`prowl`): by night the roost glides out over walls and water on the easiest prey within 70
    columns (`PreyWeight`, as the harpies: workers, carts and stragglers first). Gargoyles do not fear lights, as the
    werewolves do. The first blow out of a dive (**a stoop**) deals 75% more and knocks its prey down for 1.2 seconds; then
    the gargoyle stays on the ground for 3.5 seconds, where swords and spears reach it, unlike a harpy that climbs away.
  - **Dawn**: as the night ends the pack flies home and turns back to stone on its plinth. One still out when the sun is
    up turns to stone where it is, far from home, for anyone to break.
  - **Worth it**: each gargoyle killed pays 30 stone and 20 gold to its killer; clearing the roost pays 120 stone, 80
    gold and 20 crystal, Orcs and Settlers take up the **Heartstone** (a relic: +30 hit points, +3 damage, +1 armour), and it
    opens the discovery tech **Gargoyle wardens**.
  - **Gargoyle wardens** (`wall_gargoyles` in `data/techs.json`, the `wall_gargoyles` effect, `EconomySystem.HasWallGargoyles`;
    150 stone, 60 gold): the player's masons carve a **warden gargoyle** on each of their towers, up to 8. A warden is stone
    as theirs are (140 hit points), cracks awake at nightfall or when a foe comes within 8 columns of its tower, falls on
    foes within 16 columns of it and flies back to stone on the tower when none is left. A warden killed is carved again
    a second later on a tower that still stands.
  - **Computer players** (`AI/AiPlayer.Gargoyles.cs`, `RoostAwake`): a hunting party goes for a roost only by day and
    leaves it at 18:30, before dusk; their defence meets gargoyles out hunting by night as any raider.
  All numbers are first guesses for playtesting.
- **Rockmaws burrow under the walls** (`RockmawTests`; `rockmaw` in `data/units.json`, `burrow` in its lair,
  `LairDef.Burrow`/`BurrowDef`, `maw_pit` in `data/buildings.json`, `MonsterSystem.Burrows.cs`): one **maw pit** for each
  512 by 512 blocks of map lies in the hills, a funnel of loose earth round a ring of standing teeth. Three **rockmaws**
  keep it: grubs as long as a cart in plates of grey shell, 300 hit points, speed 3.5, crushing bites of 16 every 1.8
  seconds, armour 2 to 3, sight 9; the pit breeds another every 90 seconds while it stands, up to four, so only
  **knocking the pit down** clears it.
  - **Raids from below** (`raid` and `burrow` in its lair): from minute 18, every 5 minutes, two rockmaws set out for the
    storage of the nearest player within 200 columns. Each **digs in** where it stands (4 seconds, sinking into the
    ground, open to blows the while), then **tunnels** straight at the storage at speed 3 under everything: walls,
    gates, towers and rivers are nothing to it, and nothing on the surface can strike it (`UnitStore.Delving`). It goes
    into no grid, no fight and no count of units in the way.
  - **The churned-earth trail**: every column a burrower passes under is churned for 20 seconds, a line of heaving
    clods anyone who sees the ground there can follow; a burrower itself is seen only as the ground heaving over its head
    where the player sees or hears that column. Its target is warned when one comes within 40 columns of its storage
    ("The ground rumbles under your town: 2 rockmaws are about to burst up by your storage"), and from then on feels the
    burrowers coming even through the fog (`MonsterSystem.Felt`).
  - **Bursting up** (`Surface`): a burrower comes up within 2 columns of the storage, or earlier **under an army in its
    way**: 3 or more of a player's soldiers within 3 columns of it once it has been under the ground for its dig time and
    3 seconds more. It throws up a crater a column round and **throws everyone within 3 columns off their feet** for 2
    seconds (no walking, no blows), with a crushing blow of 30. Soldiers that are **braced** take half and keep their feet:
    in a shield wall, holding a wall, or standing idle with nothing to do. Siege engines and heroes are never thrown. The
    owners hear it ("A rockmaw burst up out of the ground and threw down 4 of yours").
  - **Listening posts drive them up** (`VisionSystem.Hears`): a burrower under a column one of a player's listening posts
    hears is driven up there with no burst, **dazed** for 6 seconds, and has to walk the rest of the way ("Your listening
    post heard a rockmaw tunnelling and drove it up, dazed: strike now"). Once it has been above ground it digs in again only 10 columns or more
    away from where it is going. The raid's first alert names the trail and the listening posts.
  - **Going home**: a rockmaw carries off 25 goods, digs in at the storage again (that is when to catch a laden one) and
    tunnels home, coming up quietly by its pit. A laden one killed pays its load into its killer's storage.
  - **Answers**: armies automatically **brace** (`ArmySystem.Tactics`, `Burrower`): an army that is not committed to a
    fight with a burrower it sees within 14 columns forms a shield wall line toward it. Computer players hear burrowers
    as they hear diggers and build listening posts toward them (`AiPlayer.Listening`), put one right by any storehouse a
    rockmaw raid comes for, however far out it stands, and fight raiding rockmaws as raiders (`AiPlayer.Raided`, through
    `Lair.RaidPlayer`).
  **Whoever knocks the pit down** gets 80 food, 120 stone and 60 iron and its whole hoard, and Orcs or Settlers take up
  the **maw tooth** (a relic: +30 hit points, +3 damage). A pit placed in test mode breeds up to raiding strength at once
  and sends its first raid within 5 seconds. All numbers are first guesses for playtesting.
- **Oozes split and swallow** (`OozeTests`; `great_ooze`, `ooze` and `oozeling` in `data/units.json`, `ooze` on a unit,
  `OozeDef`, `ooze_pool` in `data/buildings.json`, `CombatSystem.Oozes.cs`, `MonsterSystem.Oozes.cs`): a sunken **ooze
  pool** of green slime lies in a swamp, ringed with slimed stones. Two **great oozes** keep it: heaps of jelly two
  blocks across, 240 hit points, speed 2.5, crushing slaps of 12 every 1.6 seconds, sight 9, no blood; the pool breeds
  another every 75 seconds while it stands, up to four, so only **knocking the pool down** clears it.
  - **Blades only split them** (`splits`, `pieces`): a great ooze cut down, shot down or struck down splits into **two
    oozes** (100 hit points, speed 3, slaps of 8) thrown apart where it fell, and each of those into **two oozelings**
    (35 hit points, speed 4, slaps of 4) that do not split again. A pack of two great oozes is fourteen bodies to cut down
    with blades.
  - **Fire and magic burn them away whole** (`burns`, `CombatSystem.Sears`): units whose shots set things alight, lightning
    and every caster deal **double** to an ooze, and an ooze killed by one boils away in steam with no pieces.
  - **Swallowed whole** (`engulf`, `digest`, `feed`; `UnitStore.Engulfed`): an ooze's slap on a unit it can hold swallows
    it: up to 90 hit points for a great ooze, 50 for an ooze, none for an oozeling. Never heroes, machines, boats, flyers,
    bosses, colossi or other oozes, and one at a time. The swallowed is out of the fight (no blows, no orders, nothing
    can strike it) and is **digested**, 4% of its hit points a second; one digested heals the ooze 60 (30 for an ooze).
    **Killing the ooze lets it out alive** where it stood, however it was killed. The owner is told both ways ("An ooze
    has swallowed one of your workers whole and is digesting it: kill the ooze to cut it out alive"; "Your worker was cut
    out of the ooze alive").
  - **They eat through walls** (`corrode`): a great ooze's slaps on buildings land four times as hard as a crushing blow
    would (an oozeling's twice), however thick the wall.
  - **Welling up** (`MonsterSystem.ComingPools`): the pool is only marked when the match starts; it wells up at
    minute 22 and a half with its two great oozes, so until then a match plays as it would without oozes. Someone building
    by the spot first keeps it from coming at all.
  - **Raids** (`raid` in its lair): from minute 28, every 5 and a half minutes, two great oozes creep out at the storage
    of the nearest player within 160 columns, carry off 20 goods each and creep home; the pieces of a raider that splits
    keep raiding (`MonsterSystem.Split`). The first alert says what answers them.
  - **Answers**: in every unit's **battle sense** (`TargetWeight`), shooters and casters go for oozes first, melee units
    rather leave a great ooze or an ooze for others, and everyone goes hard for an ooze holding one of their own or an
    ally's. Armies that see oozes within 12 columns take up **Scorch** (`ArmyTactic.Scorch`, `ArmySystem.Tactics`): their
    shooters and casters on the nearest ooze, the holders first, melee only on an ooze holding someone and no longer
    ganging up on a great ooze. A governed town hall sends up to 4 spare soldiers within its reach, shooters and casters
    first, at an ooze holding one of its people (`AutomationSystem.Rescue`). Computer players from Easy up send the
    soldiers at home within 30 columns at an ooze holding one of theirs (`AiPlayer.OozeStep`).
  **Whoever knocks the pool down** gets 40 food, 60 wood, 40 iron and 80 gold, and Orcs or Settlers take up the **quivering core** (a
  relic: +30 hit points, +2 damage). Oozes cannot be tamed. A pool placed in test mode breeds up to raiding strength at
  once and sends its first raid within seconds. All numbers are first guesses for playtesting.
- **Skinchangers walk in as one of yours** (`SkinchangerTests`; `skinchanger` in `data/units.json`, `guise` in its lair,
  `LairDef.Guise`/`GuiseDef`, `MonsterSystem.Skinchangers.cs`): one **skin hollow** for each 512 by 512 blocks of map lies
  deep in the forest, with forest 12 columns every way round it (`MonsterSystem.DeepIn`), a ring of stakes hung with
  flayed hides round a skull post. Its place is marked at the start, but nothing of it is in the world until minute 28
  (`MonsterSystem.ComingHollows`), when it comes with its first skinchanger, so the first part of a match plays as it
  would without it; it never comes if someone has built by its place by then. Skinchangers are grey, hairless things
  that wear the faces of others: 100 hit points, speed 4, a slash of 9. They win by deceit, not force: more join the
  first a minute apart, up to three, and at home they go only for those within 4 columns
  (leash 10).
  - **In disguise** (`raid` and `guise` in its lair): from minute 30, every 6 minutes, one sets out for the nearest
    player's storage looking like one of that player's own **workers**: your colour, a worker's model, a worker's
    panel (`UnitStore.Guise`). Your soldiers, towers, town guard and workers take no notice of it, it fights nobody,
    and your own gates open for it (paths are found as the side it poses as: `UnitMovement.GateSide`). No raid alert is
    given. Clues: a stranger is noted when one of yours sees it more than 30 columns from your storage ("One of your
    workers is walking in from the wilds, but you never sent one out there"), and every few seconds its skin ripples
    pale for a moment.
  - **Mischief**: it goes first to the unguarded workshop nearest the storage (no soldier within 6 columns) and, after 6
    seconds' work there, **wrecks** it: stalled for 60 seconds as sabotage stalls it (`Building.Sabotaged`) and a quarter
    of its goods spoiled. Then it **steals** 30 goods from the storage and walks home still in disguise. Each act is an
    alert ("Someone who looked like one of your workers has wrecked a workshop's works", "Goods are gone from your
    storehouse, taken by someone who looked like one of your workers").
  - **Unmasked** three ways: **hurt** by anything at all; **watched**: a soldier of yours within 4 columns for 5 seconds
    (guards and patrols count double, the count wears off when nobody is looking), checked every 5 ticks; or **caught in
    the act**: for 20 seconds after each act any soldier of yours within 8 columns who can see it unmasks it at once.
    Unmasked, it shows as itself and fights like any raider; the alert says where ("A skinchanger posing as one of your
    workers was caught in the act").
  - **Hue and cry**: an act within a governed town hall's reach sets the town guard searching for 30 seconds, spread on
    a ring 3 columns round the place it happened (`CombatSystem.TownWatch.Search`), so a governed town hunts it down with
    no orders. Computer players, within 20 seconds of each act, send up to 3 idle soldiers to where the skinchanger goes
    next: the storehouse it means to rob, once it has wrecked a workshop (they catch it in the act there), else the spot
    (`AiPlayer.Skinchangers`, `MonsterSystem.LastMischief`), and fight unmasked skinchangers as raiders.
  - **Going home**: home, it drops its load in the hoard and is a skinchanger again. One killed with a load pays it into
    its killer's storage. **Whoever knocks the hollow down** gets 60 food, 40 wood and 80 gold and its hoard, and Orcs or
    Settlers take up the **face of many** (a relic: +15 hit points, +4 damage, blows taking 4 morale). Opening gates and
    starting fires were left out: fire here burns only trees. All numbers are first guesses for playtesting.
- **Mimics pose as treasure chests** (`MimicTests`; `mimic` in `data/units.json` with its `mimic` block, `MimicDef`,
  `Units/MonsterSystem.Mimics.cs`, `TreasureChest`): 5 iron-bound **treasure chests** for each 512 by 512 blocks of map
  lie in the open country, at least 60 columns from every start, 36 from each other and 18 from any lair or town
  (`PlaceChests`, only with world events on, as gargoyles come only with day and night, and not in missions or survival). About a third of them (`share` 35) are **mimics**: a mimic, 220 hit
  points, speed 4, a bite of 15, sits shut where the chest would be, and to every side it is a chest (`UnitStore.Posing`:
  not seen as a unit by anyone, so no unit, tower, army, automatic worker or computer player fights it unbidden;
  `VisionSystem.SeesUnit`).
  - **Opening a chest**: right click it with units that can search ruins; the first to reach it pries it open in 2
    seconds (`OpenChestCommand`, `PryTicks`). Units sent together open it together: the first there waits by the chest
    for the rest of them still on their way, up to 20 seconds (`PartyWaitTicks`), so a fast rider does not reach into a
    mimic's jaws alone, and while it waits it looks the chest over (below); if that finds a mimic out, the whole party
    falls on it instead, catching it napping. A real chest's goods (50 gold, 40 wood, 20 iron) go into the opener's
    nearest storage ("Your units have opened a treasure chest"). A mimic **springs** on the opener instead: its first bite
    deals 250% and holds the bitten fast for 1.5 seconds ("The treasure chest was a mimic!"). It also springs when hurt.
  - **Telling them apart**: every 7 to 11 seconds a mimic's lid lifts a crack as it breathes and the tip of a tongue
    shows; a real chest's lock glints instead. **Scouting** finds them out: a unit of yours within 7 columns of a mimic
    for 6 seconds (keen-eyed scouts twice as fast) marks it as known to your side ("Your scouts have seen through a
    treasure chest"); a known mimic shows ember eyes in its lid's gap, and your units may then attack it while it still
    poses (right click it, or an army clearing the lairs does).
  - **Caught napping**: hits on a posing mimic deal 150%. Awake, it fights whoever is nearest within 6 columns of its
    spot, never past 14 (`guard`, `leash`), and after 20 calm seconds goes back to its spot and poses again, mending 3 hit
    points a second while it poses. Mimics cannot be tamed.
  - **Its hoard**: killing a mimic pays its bounty, 150 gold, 30 crystal and 40 iron, more than a real chest
    ("The mimic is dead, and its hoard is yours").
  - **Armies clearing the lairs** (`ArmySystem.Chests.cs`) with no lair left to clear look each unknown chest within
    their reach over from 4 columns off, fall on the mimics they find out, and send one soldier to open each chest known
    to be real. Automatic workers never open chests.
  - **Computer players** (`AiPlayer.Chests.cs`, `AiChestTests`) go after the chests they have seen, a party at a time, from
    their town hall's reach, not while their town is under attack, with soldiers to spare beyond the guard, and not where what
    they see round the chest outweighs the party (`ChestPlan`): Easy sends 2 from the 9th minute to chests within 160 columns
    and leaves mimics it has found out alone; Normal sends 3 from the 6th minute within 200; Hard sends 4 from the 5th minute
    within 240, and halts 4 columns short of a chest it has not looked over to look it over first (up to 12 seconds). Easy and
    Normal walk straight up, sent together, so they can be bitten. Normal and Hard fall on a mimic they have found out, or one
    that springs on them, if they outweigh it, and leave it alone for 10 minutes if not. They know a chest is a mimic only as
    a player would: by finding it out, or by its bite. A chest they have once seen lying open (opened by anyone, or a
    mimic killed) they remember as empty, out of sight or not, and never send a party to again. The classic level leaves
    chests be.
- **Basilisks turn soldiers to stone** (`BasiliskTests`; `basilisk` in `data/units.json`, `gaze` on a unit, `GazeDef`,
  `Units/CombatSystem.Gaze.cs`, `MonsterSystem.PlaceBasilisks`; game: `UnitRenderer.Basilisks.cs`, `DetailedUnits.Basilisk.cs`,
  `CombatRenderer.Basilisks.cs`, the `Stone` wash in `DetailShader`). One basilisk lairs alone in the hills (placed last of the
  lairs, so the others keep their places), in a hollow among old statues: a great grey-green lizard, 420 hit points, low and
  slow (3.5), biting for 15.
  - **The warning**: every 7 seconds, with a foe in front of it within 11 columns and in a clear line, it fixes its eyes on
    the one it has to turn least for. For 1.5 seconds it rears up, its frill flaring and its eyes kindling green, and the
    cone of its eyes shows on the ground; the player whose unit it is gets an alert. It does not bite meanwhile.
  - **The stare**: for 3 seconds after, stone creeps over every foe inside the cone (70% cosine, about 45 degrees either
    way), within its range and in a clear line from its eyes: hills, walls, houses and tree trunks block it. 2.5 seconds in
    its eyes turn a unit wholly to stone, so one that stays put for the whole stare is a statue. A unit the stone is creeping
    over walks slower, down to 40% near the end, and the stone falls back once nothing stares at it, a third as fast.
  - **Blocking it**: a shield-bearer raises its shield (half the stone, a quarter in a shield wall), and whoever stands just
    behind a shield-bearer of their side or a statue is screened. Heroes take half. Flyers, machines, ships, illusions,
    the incorporeal, living stone and other basilisks are never stoned. A blow that stuns the basilisk mid-stare breaks it.
  - **Statues** neither move, fight nor bleed, and nobody picks one to fight unbidden. Blades and arrows deal them 20%,
    crushing blows 150%. Friends standing by a statue with nothing else to do chip it free: 6 seconds of one friend's work,
    a worker or healer twice as fast. Killing the basilisk breaks all its stone at once. A statue left 45 seconds crumbles
    and dies.
  - **Seeing it coming**: a soldier in an army or of a computer player that is in its eyes as it rears dives out to the
    side it stands on and fights on from there (as in Dodging). Armies' and computer players' idle soldiers within 14
    columns go to their own statues and chip them free, two to a statue.
  - **Worth it**: 40 gold and 20 stone as a bounty; the lair pays 120 gold, 60 stone and 30 crystal. Where it
    falls it leaves the **Basilisk's eye**, a hero relic for a hero of any side (see Hero relics, *Petrify*).
- **Necromancers raise the dead of the battlefields** (`NecromancerTests`; `necromancer` and `risen_dead` in `data/units.json`,
  `necro` in his lair, `LairDef.Necro`/`NecroDef`, `MonsterSystem.Necromancers.cs`): one **necromancer** for each 512 by 512
  blocks of map keeps a ring of grave-stones round a black altar in the swamp (`MonsterSystem.PlaceNecromancers`, placed
  after every other lair, rising at the first step, so the rest lie where they did and every unit keeps its number), spread
  like any lair. He is alone: a gaunt sorcerer in a black robe, 220 hit points, speed 5, bolts of grave-cold of 12 every 2
  seconds at range 8 that take 8 morale (`fear`), armour 1, sight 11, undead (no bleeding, no taming). Two of the
  **risen dead** guard him (70 hit points, slow (4), a slash of 7 every 1.5 seconds, undead): at home they go after
  intruders within 10 columns (leash 16), and wherever he walks they keep by him.
  - **Looking for a battlefield** (`"necro": { "first": 480, "every": 120, "range": 160, "blood": 480, "field": 8, "cast": 6,
    "party": 6, "most": 12, "guards": 2, "march": 160, "risen": "risen_dead" }`): from the eighth minute, and two minutes after
    each raising, he looks at the blood on the ground (see "Bleeding and blood on the ground") within 160 columns of his lair,
    summed in squares of 8 columns (`MonsterSystem.FindField`, `FieldCell`); the square that with the eight round it holds the
    most is the battlefield, its middle the stain with the most blood. **At least 480 must lie within 8 columns of it** (a
    body leaves 160, so about three bodies); with less, or with 12 of his dead already standing, he looks again 15 seconds
    later.
  - **Raising** (`NecroState`): he walks there with his guard (given up after 2 minutes, or if the blood is gone first: rain
    and cleaners wash it away), and within 3 columns of it he stands over it for 6 seconds. The player whose storage is
    nearest the battlefield within 160 hears of it ("A necromancer is raising the dead of an old battlefield near your
    town", `GameEventKind.DeadRaised`). Then **one of the dead rises for each 160 of blood** there (`RisenBlood`), at least
    one, at most 6 at a time and 12 of his standing, on the stains themselves; **the blood there is gone**, so a field rises
    once, and the dead do not bleed, so their own fall raises nothing.
  - **The march**: the first of them make his guard whole again; the rest **march on the players' storage nearest the
    battlefield** within 160 (the player hears how many: "6 risen dead raised by a necromancer are marching on your town"),
    attack-moving so they fight whatever they meet, and batter it; one knocked down sends them to the next. With none in
    reach they come to guard him. Computer players fight the marching dead as raiders and hunt his lair first (see "Raided by
    monsters").
  - **Hurt to half his hit points** while out, he gives up and flees home (`Returning`), and starts again two minutes later.
  **Killing the necromancer clears the lair and every one of the dead he raised falls** where it stands (`MonsterSystem.Unraise`).
  His killer gets 180 gold and 20 crystal, and either faction takes up the **necromancer's staff** from his ring (a relic: +25
  hit points, +4 damage, blows taking 3 morale). So clean up after a battle near the swamps, or fight it far from them, and
  hunt him down before the dead pile up. A necromancer placed in test mode looks for a battlefield at once. All numbers
  are first guesses for playtesting.
- **Witch covens curse towns and armies** (`CovenTests`; `witch` in `data/units.json`, `coven` in its lair, `LairDef.Coven`,
  `CovenDef`, `MonsterSystem.Covens.cs`): one coven for each 512 by 512 blocks of map keeps a cauldron among thatched huts
  deep in the forest, at least 150 columns from every start (`MonsterSystem.PlaceCovens`, `StartGap`; placed last of all, after the krakens, so every other lair lies where it did;
  none in a story mission or in Survival). Three **witches** (150 hit points, speed 5, bolts of green witch-fire of 11
  every 2 seconds at range 8, armour 1, sight 12) guard it like any lair (guard 12, leash 18).
  - **The ritual** (`"coven": { "first": 600, "every": 300, "range": 160, "cast": 20, "break": 120, "hex": 120, "cut": 25,
    "pace": 75, "radius": 14, "army": 6, "rot": 3, "rotEvery": 10 }`, `CovenState`): from the tenth minute, and 300
    seconds after each ritual ends, the coven picks a target within 160 columns of its cauldron: the biggest knot of a
    player's soldiers (6 or more within 14 columns of each other) first, else that player's storage nearest the cauldron.
    The witches gather round the cauldron and brew for 20 seconds, a column of green light rising over it. The target's
    player hears of it at once ("A witch coven is brewing a curse against your army/town", `GameEventKind.CurseBrewing`),
    wherever the coven is.
  - **Breaking the ritual**: 120 damage dealt to the witches in all while they brew, or one of them killed, breaks it
    (`GameEventKind.CurseBroken`): nothing lands, and the coven waits 300 seconds again.
  - **The hex**: a ritual that ends lands on its target (`GameEventKind.CurseLanded`). Every unit of the army within 14 of
    where it now stands is **hexed for 120 seconds**: its blows 25% weaker (`HexedBlow`, at the end of `AttackOf`) and its
    pace 75% (`UnitMovement.Steer`). A curse on a town lies on the storage for 120 seconds: the player's units within 14
    of it are hexed while it lasts, and **3% of the food there rots every 10 seconds** (at least 1). Machines and boats
    are never hexed.
  - **Killing all three witches clears the lair and lifts every curse it laid** (`LiftCurses`, `GameEventKind.CurseLifted`).
    Their killer gets 150 gold, 30 crystal and 80 food, and either faction takes up the **hag's charm** from the
    cauldron (a relic: +20 hit points, +3 damage, armour 1). Armies clearing the lairs go for a coven brewing against them
    first, even unseen; armies defending the towns march on one brewing against their side within 80 columns of their
    post while no raid is on (`ArmySystem.Coven.cs`, `CovenThreat`); computer players hunt a coven brewing against them or
    cursing them at once and first (`AiPlayer.Raided.cs`, `Brewed`). A coven placed in test mode looks for a target at
    once. All numbers are first guesses for playtesting.
- **The hydra roams the map** (`HydraTests`; `hydra` in `data/units.json`, `rampage` in its lair, `LairDef.Rampage`,
  `RampageDef`, `MonsterSystem.Rampage.cs`): the map's roaming boss. **One hydra lives on every map** big enough for a
  swamp lair (`MonsterSystem.PlaceRoamers`, placed after every other lair so the rest lie where they did), in a wallow in
  the swamp 100 or more from every start. It is a three-headed swamp serpent the size of a house: 2,400 hit points, slow
  (4), a bite of 32 every 1.25 seconds at a reach of 2.5 that **hits whoever stands within 2 of its target** (`splash`),
  sight 12, armour 3 on the body. It bears the **hydra scale** (a relic: +60 hit points, +5 damage), so it has 2,460.
  - **Until the twentieth minute it sleeps in its swamp** (`RampageState.Asleep`, `"first": 1200`) and guards its wallow
    as any lair does (12 columns, leash 20).
  - **Then it marches on a town** (`Marching`): the first time on the players' storage nearest its den, after that on the
    storage nearest it of the next player in turn who has one, so every side gets its visit. The player hears of it ("The
    hydra has left its lair and is coming to smash your town", `GameEventKind.BossRampage`). It attack-moves there, so
    **every army and worker in its way is fought**. A march longer than five minutes (`"give": 300`) is given up.
  - **Within 6 columns of the storage it smashes the town** (`Ravaging`, `MonsterSystem.ArriveReach`) for a minute
    (`"stay": 60`): it batters the storage, then the player's building nearest it within 28 columns
    (`MonsterSystem.RavageRange`), one after another, turning on any unit that comes at it.
  - **Then it goes home** (`Returning`), fighting on the way, and **rests in its wallow** (`Resting`) for two and a half
    minutes (`"rest": 150`), healing as any unit out of the fight does, before it sets out for the next town.
  With nobody's storage on the map it sleeps on. **Whoever kills it** gets 400 gold, 200 food and 100 iron in their
  storage nearest its den, and the **hydra scale falls where it died**, for the first fighting unit of anyone's to walk
  over (`DroppedItemSystem`). Orcs beat it as they beat any monster, and keep it. The game shows what it is doing in the
  unit panel ("on the march to smash a town"). All numbers are first guesses for playtesting.
- **The dragon sleeps on its hoard** (`DragonTests`; `dragon` in `data/units.json`, `"dragon"` on a unit, `DragonDef`,
  `MonsterSystem.Dragon.cs`, `CombatSystem.Dragon.cs`): the most dangerous thing on the map, **one on every map** in a
  scorched hollow in the hills far from every start (placed last of all, after every other lair: `PlaceDragons`). A great red wyvern: 5,200 hit
  points, a bite of 40 every 1.6 seconds that hits whoever stands within 2 of its target, armour 4, sight 16, its blows
  costing morale (`fear`), its shots and breath setting things alight (`ignites`). It bears the **dragonscale** (a relic:
  +90 hit points, +7 damage). Its lair holds a **hoard of 1,500 gold** besides the usual reward (600 gold, 300 iron, 300
  stone), all paid to whoever kills it. It cannot be tamed, not even by the Orcs.
  - **It truly sleeps** (`UnitStore.Asleep`, `Lair.Sleeping`): it does not guard its den, so workers can creep in. Harm
    wakes it for 30 seconds (`DragonRousedSeconds`), after which it settles down again once nobody is near.
  - **Stealing from the hoard**: a worker within 8 columns of it (`"reach"`) carries off 20 gold a second (`"steal"`)
    into its side's nearest storage. The first theft wakes it for good **8 seconds later** (`"wake"`), and it **goes for
    the thief's town first** (`Lair.Thief`). Everyone with a storage hears of it ("... stole from the dragon's hoard and
    woke it", `GameEventKind.DragonRobbed`).
  - **Otherwise it wakes in the twenty-eighth minute** (`"first": 1680`) and **everyone is warned a minute before**
    (`"warn": 60`, `GameEventKind.DragonStirs`). Then it rampages as the hydra does (`Rampage`), 35 seconds of burning at
    each town and four minutes' rest at home between them, but **it is drawn to gold**: unless a thief woke it, it goes
    for the player with the most gold in storage, never the same player twice running while another has storage
    (`RichestTown`), so the side that is ahead feels it most.
  - **It flies** 9 blocks over the ground (`flies`), straight over walls and water, so **only shots reach it in the air**:
    arrows, bolts, spells, towers and siege engines. Flying, it **sets the forests under it alight** (35% a second over a
    tree, `"scorch"`, `DragonScorched`).
  - **Bringing it down** (`"ground": 18`, `CombatSystem.Ground`): every shot that lands while it is aloft counts (a
    flyer's 2, a siege engine's 4, `ShotWeight`/`FlyerWeight`/`SiegeWeight`); 18 within a few seconds of each other
    (they fade by a quarter a second after 8 seconds without one) **ground it for 9 seconds** (`"grounded": 9`): it
    crashes down, its wind-up broken off, stunned a second, crawling at 40% pace and **taking 25% more from everything**
    (`GroundedPercent`). That is when swords and spears get at it. Then it climbs back up. Players near it are told ("The
    dragon is brought down ...", `GameEventKind.DragonGrounded`).
  - **Its moves** (`boss`): **fire breath** (a ring of 3.5 on a foe up to 9 off, 70, the trees in it catching and
    buildings in it scorched for 60, `"burns"` on a move); a **tail sweep** round itself (55, knocking down, then it stands
    open for 1.5 seconds); and once below half its hit points the sky goes red and it **rains fire** on the back line (a
    ring of 3 up to 18 off, 55, burning 40). With no foe in reach its breath goes on the building it is battering.
  - **Computer players** (`AiPlayer.Dragon.cs`): when it comes within 48 columns of their town hall, every archer, caster
    and siege engine at home turns on it, and their blades join only while it is grounded (`DragonStep`). Their hunting
    parties go after it only with 16 or more shooters strong enough at twice its strength, ranged units first, and break
    off below half that (`TooFewShooters`, from `HuntStep`).
  - **Automatic armies** clearing lairs leave it alone unless they have 16 shooters or more and the strength to win
    (`ArmySystem.CanBringDown`), or it is already their target.
  The game draws it as a sculpted wyvern (`scripts/restyle/dragon.py`) whose arms are its wings and flap as the harpy's
  do in the air. On the ground it goes on all fours (`DetailedUnits.Wyvern.cs`, issue #578): its body tipped level over
  crouched hind legs, its long neck rising forward with the head held level, the wrists of its folded wings planted as
  forefeet with the elbows up like a bat's, stepping in diagonal pairs as it walks; it fights by rearing back with its
  wings flung open and throwing itself down claws and jaws first, and rears up roaring over a kill. Its lair as a scorched hollow round a heap of gold (`UnitModels.Dens.cs`, `LowPolyDens.Dragon`). All numbers are
  first guesses for playtesting.
- **The kraken hunts the seas** (`KrakenTests`; `kraken` in `data/units.json`, `"kraken"` in its lair, `KrakenDef`,
  `MonsterSystem.Kraken.cs`): a sea monster in a deep out in the open sea, one for each 512 by 512 blocks of map
  (`PlaceKrakens`, after every other lair), on a column with 6 columns of water every way, joined to at least 3,000
  columns of deep water and 110 or more columns from every start (`KrakenSite`). A map with no such sea has none. It has
  2,800 hit points and armour 2, swims at 7.5, and keeps to the sea: it is deep-draft (`deep`), so it never comes up the
  rivers. It bears the **kraken pearl** (a relic: +70 hit points, +6 damage). Its deep is not one of the lairs armies and
  hunting parties go after (`Monsters.Lairs`), and it cannot be tamed, not even by the Orcs.
  - **It sleeps until ships sail its sea**: at the start of a match only its deep is marked (`PlaceKrakens(later: true)`,
    `ComingKrakens`); the kraken comes into the world a minute before its first hunt, or later once a player's boat sails
    within 240 columns of the deep, and warns everyone a minute before it hunts all the same (`KrakensCome`). A match in
    which nobody sails its sea plays as it would without it.
  - **Under the water** (asleep, hunting, diving home, resting: `UnitStore.Delving`) **nothing reaches it**: it is not
    shot, struck or grappled, and fights nobody. It is drawn as a dark shape gliding under the surface with a wake.
  - **It hunts from the sixteenth minute** (`"first": 960`), everyone with a boat or a dock warned a minute before
    (`GameEventKind.KrakenStirs`). It goes after the players' boat nearest it by deep water within 240 columns of its
    deep (`"range"`), and the boat's owner is told (`KrakenHunts`).
  - **The warning ring**: once within 5 columns of its prey its arms **break the surface in a ring of 6** round the boat
    (`"radius"`, `KrakenRises`, drawn as a ring of reddened foam that fills in and pulses faster as it closes), and **2.5
    seconds later** (`"rise": 25`, in tenths) they close on the boat still in the ring nearest its middle, the prey first.
    A boat that sails out of the ring in time is **missed**: the kraken thrashes at the surface for 4 seconds
    (`"thrash"`), then hunts on. Missed three times on one hunt (`"misses"`), it gives up and goes home to rest.
  - **The grip**: the boat is held fast (it does not sail), crushed for 6 a second (`"crush"`), and the kraken's free arms
    lash the nearest other enemy boat within 7 for 30 every 3 seconds (`"lash"`, `"lashEvery"`, `"lashReach"`). After
    **10 seconds** (`"grip"`) it **drags the boat under** with everyone aboard (`KrakenDragsDown`), and half of what the boat
    carried goes on its deep's hoard. It hunts on until it has dragged 2 boats under (`"hunger"`) or hunted 4 minutes
    (`"give"`), then dives home and rests 3 minutes (`"rest"`), healing 4 a second (`"heal"`).
  - **Fighting it**: up at the surface (rising, gripping, thrashing: `MonsterSystem.Surfaced`) it can be hit by anything in
    reach, ships' guns, archers aboard and on the shore, towers and casters, and it **takes 50% more from every hit**
    (`"open"`). Dealt **300 since it rose** (`"break"`) it **lets go** and thrashes at the surface, still open to blows,
    before it hunts on (`KrakenBeatenOff`). The first time it is brought to 30% of its hit points (`"flee"`) it lets go and
    sinks back to its deep to heal (`Kraken.Fled`); after that it fights to the death.
  - **Whoever kills it** gets 500 gold, 150 iron and 200 planks and the hoard of the wrecks it sank in their storage
    nearest its deep, and the kraken pearl floats where it died.
  - **Warships on sea watch** (`BoatSystem.EvadeKrakens`) **steer out of a rising ring** on their own a quarter of a second after
    the arms break the surface; boats fishing or shipping goods, their crews busy, only once three fifths of the rise has
    gone, so they get out only from near its edge. Warships on watch treat a kraken holding a boat of their side's as a threat and come at it
    (`BoatSystem.Watch.cs`). **Computer players** (`AiPlayer.Kraken.cs`) sail their other boats out of a rising ring and,
    when it grips a boat of theirs or an ally's, send their warships within 40 and the archers, casters and siege engines
    on the shore in reach at it (`KrakenStep`).
  The game draws it whole (`KrakenRenderer.cs`, `KrakenBody.cs`, `KrakenSkin.cs`; see README): it glides to its prey under
  the water, its rings glowing faintly, its arms rise in a ring round the boat and rear back before they close, go round the
  hull and up the mast, and pull it over and lower (`KrakenRenderer.Hold`, `Haul`), while the free ones come down with the
  rules' lashes; a boat dragged under loses its mast and goes down in its arms, and beaten off it flees in a cloud of ink.
  All numbers are first guesses for playtesting.
- **The warlord hunts you** (`WarlordTests`; `warlord` in `data/units.json`, `warlord` in its lair, `LairDef.Warlord`,
  `WarlordDef`, `MonsterSystem.Warlord.cs`): a named raider chief with a war camp in the grassland, one on every map but in
  Survival (`MonsterSystem.PlaceWarlords`, after every other lair). Unlike the hydra he does not visit every town in turn: he picks
  one rival and hunts them, and he learns from every fight. He has 800 hit points, a cleaving blow of 26 every 1.4
  seconds that hits whoever stands within 1.5 of his target, armour, and stings morale (`fear`). He bears the
  **War-crown** (a relic: +50 hit points, +6 damage).
  - **His name and temper** come from the data (`chiefs` in his lair, one picked by where his camp lies): **Skarn
    Ashmantle the Grinning** (cunning) goes after stragglers, units 24 or more columns from any building of theirs;
    **Vothra Ironbrow the Unbowed** (proud) goes after their soldiers; **Hesk Blackhollow, Breaker of Gates** (brutal)
    goes after their storage. Each falls back on the next kind of prey when there is none. He **taunts** the player he
    hunts through the alerts (`GameEventKind.WarlordTaunt`) as he sets out, runs, gets away, comes back, is cornered and
    falls, and his name is drawn over him and a red diamond marks him on the minimap.
  - **He musters a warband at his camp** (`Mustering`): marauders, shield-bearers, pikemen and bowmen, one joining every
    30 seconds up to 6 (3 more for each time he got away, at most 15). They guard the camp with him and march with him.
    He and they heal 2% a second at the camp.
  - **From the twentieth minute he hunts** (`Hunting`, `"first": 1200`): the rival owning the storage nearest his camp at
    first, after a getaway whoever beat him. He chases his prey with the warband round him, giving up after five
    minutes and going home to muster again for two and a half (`"rest": 150`).
  - **Beaten, he runs** (`Fleeing`): brought to 30% of his hit points while his camp stands and he has got away fewer
    than 3 times, he and his warband run for the camp. Home, he has **got away**: he remembers which kind of troops hurt
    him most (foot, ranged and casters, or riders, counted hit by hit; `Lair.Tally`, `Learn`) and comes back **prepared**
    for them: they deal him and his warband 35% less, his new recruits are of the kind that beats them (shield-bearers
    for ranged, pikemen for riders, bowmen for foot), striking them 40% harder, and every getaway hardens him and his
    warband against everyone by 10% more (at most 75% in all).
  - **Corner him to finish him**: with his war camp knocked down he recruits no more and has nowhere to run, so he
    fights to the death (`LastStand`). Whoever kills him gets the camp's reward (300 gold, 120 iron, 150 food) and 50%
    more for each time he got away, his warband goes wild as a plain pack, and the War-crown falls where he died. Neither
    he nor his warband can be tamed: the Orcs take the reward instead. Computer players fight a warband hunting them as
    raiders (`AiPlayer.Raided.cs`). All numbers are first guesses for playtesting.
- **Boss fights** (`BossTests`; `boss` on a monster in `data/units.json`, `BossDef`, `BossMoveDef`,
  `Units/CombatSystem.Bosses.cs`; game: `CombatRenderer.Bosses.cs`, `Alerts.cs`, `ui-boss-screenshots.sh`): the stone
  giant, the cave wyrm, the hydra and the warlord fight with telegraphed moves, change as they weaken, and can be answered.
  Only a wild boss fights so: one the Orcs keep or ride fights as an ordinary unit.
  - **Telegraphed moves**: now and then a boss in a fight stops and winds up while a red ring on the ground shows where
    the move will land, a glow filling it from the middle out, and light gathers on the boss. Then every foe still in the
    ring takes the blow (armour counts; no shield stops it), and some knock the struck down. A move lands round the foe
    the boss fights (`foe`), round the boss itself (`self`) or on the furthest foe within its reach, at least 6 columns
    off (`far`: the archers at the back). The stone giant's **ground slam** (1.6 s wind-up, 4 columns, 80 crushing, knocks
    down for 1 s, every 14 s); the wyrm's **tail sweep** round itself; the hydra's **triple bite**; the warlord's
    **whirlwind** round himself.
  - **Cracked open**: after its main move a boss stands spent for a moment (1 s for the giant), neither walking nor
    striking, and takes 50% more from every hit (`open`; 40% for the warlord). That is the moment to pile in.
  - **Wounded**: brought to half its hit points (60% for the warlord) a boss changes for good, and the players with units
    within 32 columns are told (`GameEventKind.BossWounded`): the giant's hide cracks (armour 1 less everywhere), it
    strikes 25% faster and starts hurling boulders at the back line; the wyrm calls up 4 cave crawlers and spits crystal
    shards; the hydra strikes 30% faster and sprays venom at the back line; the warlord swings 25% faster. One already low
    when first met is wounded quietly.
  - **Answers**: a player's soldier in a ring steps out of it on its own once it has seen the wind-up (0.3 s; battle
    sense), straight away from the ring's middle to just past its edge, and stays out until the move lands, then fights
    on. It does not while holding its ground (the hold stance, a shield wall, on a wall), in a tunnel, or walking where it
    was sent, so the player can keep a line standing. An army leaves its soldiers stepping out be. Slow soldiers deep in
    the ring may not make it. A boss staggered as it winds up (the Dwarves' Staggering blows) loses the move. A hero's
    finisher on a boss that is cracked open or at or under the finisher's mark is a crushing blow: 8% of the boss's hit
    points at once, at most once every 10 seconds for each boss, and it breaks the boss's wind-up and staggers it for a
    second (a gold burst where it lands).
  - **Brought down** (looks only, nothing in the rules; `UnitRenderer.BossFalls.cs`, `CombatRenderer.BossFalls.cs`):
    struck its death blow, a boss reels from it for half a second, shuddering, then goes over at its own pace, two and
    a half times slower than a man for the stone giant, twice for the dragon, hydra and cave wyrm; a dragon shot out of
    the air plummets. Everyone fighting it raises their weapon over it. As it lands a flash, a shock ring racing out,
    a wall of dust rolling out from all along it and clods and chips thrown up; the camera is jolted (the Camera shake
    option), units near are rocked away from it as the shock passes, and its foes round it cheer. It lies twice as long
    as the common dead, coming apart as befits it (a giant crumbling, the dragon smouldering, the hydra in a slick of
    swamp water, the wyrm's crystal light going out), then sinks away. A colossus gets the same after its topple.
  - The stone giant was given 2400 hit points and 50-damage blows with these: an army of about twenty minutes (twelve
    spearmen, ten archers, six mages, six knights, three healers) beats it in Survival's wave 10 most times, the army a
    match starts with never. All numbers are first guesses for playtesting.
- **Silk knives** (`silk_knives` in `data/techs.json`, the `cut_webs` effect, `EconomySystem.CutsWebs`; tests in
  `SpiderTests`): a shared tech after Better tools (30 wood, 30 stone, 30 seconds), for every faction. The player's
  units cut themselves out of a web the moment it lands: the giant spiders' bites and the blows of a spider silk's
  bearer still hurt them but no longer slow them, so a nest can be fought with riders or run from. A web already on a
  unit when the research ends wears off as before. It guards only the researching player's units: their own silk
  bearer still webs a rival who lacks the knives. The computer players research it last of their techs, and only once one of their units has been caught in a web (`AiPlayer.Wanted`).
- **Guarding**: wolves attack the nearest unit within 12 blocks of their den (also workers; not more
  than 4 levels above or below it). One chased more than 20 blocks out (the leash) breaks off and goes
  home, and with nobody near they go back to the den. Monsters never break and run.
- **Clearing**: a lair is cleared when none of its pack is left wild. If whoever beat the last wolf
  cannot tame monsters (the Settlers), they get the lair's reward, 150 food and 20 iron, in their
  storage nearest the den. Whoever clears a lair hears of it (a `LairCleared` event, issue #309): an alert
  "You cleared a wolf lair" which, clicked, opens a pop-up with what their units found there (the lair's
  `lore` in the data), the goods it paid (`Lair.Spoils`, none for a faction that tames, which keeps the
  beaten beasts instead) and what their faction can make of the den.
- **Beaten, not killed**: a wolf that an Orc unit would kill is beaten instead. It stays where it fell
  with 1 hit point, now the Orc player's, and does nothing until they choose (`TameCommand`): **ride**
  it (the nearest spearman of theirs within 12 blocks climbs on and becomes a wolf rider, with speed 9
  instead of 4, keeping its share of hit points; the wolf is gone) or **recruit** it (it joins
  the army as it is, at half its hit points, healing the rest as any unit does: `MonsterSystem.RecruitHpPercent`).
  Beaten wolves count as a kill, take housing and eat; an explicit attack order or a blast can still finish them.
- **At most six beasts** (`tameMost` in `data/factions.json`, `MonsterSystem.Tamed`; tests in `MonsterTests`): an Orc
  player keeps at most 6 tamed beasts at once, recruited or beaten and waiting (ridden ones are gone and do not count).
  A monster an Orc unit beats while they have 6 is killed, as anyone else would kill it. Both this and the half hit points
  are faction balance: Hard Orcs that tamed every hatching hornet, growing stalker pack and gnoll raider won 80% of
  their matches against the other factions (`scripts/ai-pairs.sh`).
- **Data**: a monster is a unit with the `monster` role and a `lair` (pack size, guard and leash
  radius, reward); `ride` says which unit rides it and what that unit becomes (the wolf rider is an
  Orc unit that is not trained). A faction with `tamesMonsters` beats monsters instead of killing them.
- **In the game**: when your units beat a monster, the Beaten button in the top bar counts the ones
  waiting and selects the next on each click (a box around several selects them all). They have a gold
  ring under them, and their panel has Ride (greyed out until a spearman is near enough) and Recruit.

### Befriending beasts

`src/Sim/Units/MonsterSystem.Befriend.cs`, tests in `BefriendTests`. The Elves' way with beasts: where the Orcs beat a
beast and keep it, the Elves win the beasts of the wood over without a fight. No other faction can.

- **Friends of the wood** (`elf_wood_friends` in `data/techs.json`, the `befriend` effect with `unit` druid and `most`
  4, `EconomySystem.BefriendMost`/`BefriendBy`): an Elves' tech after Basic magic, 80 food and 40 wood, 40 seconds. The
  beasts of the wood leave the Elves' druids be (`MonsterSystem.Spares`, through `Calls`): they do not pick them, track
  their blood or go after them at the den, so a druid can walk right up to a beast at its den; and the druids leave the
  beasts be in turn, picking none of them on their own (`LeavesBe`, in `CombatSystem`'s target search). An order still
  attacks one.
- **Which beasts**: the beasts of the wood, a monster with `befriend` in `data/units.json` (`BefriendDef`): the wolf (50
  food, 6 seconds), wild boar (60, 7), elk (70, 8) and shade stalker (80, 8). Spiders, crabs, harpies, rockmaws and the
  rest, people, the undead, bosses and city-state guards cannot be befriended.
- **Coaxing** (`BefriendCommand`): the nearest of the druids sent (`CanCoax`: not routing, aboard, an illusion or
  beaten) walks up to the beast (within `CoaxReach`, 3 columns, following it if it moves), sets out its food (paid from
  the storage nearest it when the coaxing starts; it waits while the food is short) and sings to it while the beast is
  calm: not fighting, not struck, not under the ground. The beast stands still while it is fed, and while a druid is
  winning it over it and the druid's side leave each other be (`Coaxed`). After the beast's seconds of calm coaxing it is
  the player's at the hit points it had, a fighter, scout and guard as any recruited beast; its packmates stay wild, and
  the lair counts it as beaten by the player when it comes to clearing. A druid that is struck gives up and the food set
  out is lost; another order, or 60 seconds without winning it over (`CoaxGiveUp`), ends it too. One druid coaxes a
  beast at a time.
- **At most four beasts** (`MonsterSystem.BefriendMost`, counted with `Tamed`).
- **Automatic** (`AutoBefriendCommand`, `PlayerEconomy.AutoBefriend`, off from the start): every 5 seconds
  (`AutoTicks`) a player with room for another beast, no coaxing under way and the beast's food and 100 more
  (`AutoReserve`) sends their idle druid (`Idle`: no order, target or job, in no army) nearest the calm beast they see
  nearest one of their town halls, within 40 columns of it (`AutoReach`, `BeastToBefriend`).
- **Computer players** (`AI/AiPlayer.Befriend.cs`, `BeastStep` from the town steps, Elves from Normal up): Friends of
  the wood is in their tech order after the Elves' other techs (after Heartwood); with it, every 5 seconds, while no
  enemy soldier is near the town, they send the druid at home nearest the beast `BeastToBefriend` picks for them,
  keeping 200 food (`BeastReserve`) so the army is fed first. That druid is kept out of the home guard until it is done.
- **In the game**: with Friends of the wood, right click a wild beast of the wood with druids selected (the rest of the
  selection holds off). Its panel says what it costs, then how far the coaxing is; the druid lifts its staff and sings
  to the beast in slow beats (the healer's tend pose, `UnitRenderer`, `coax_poses` in `print`), a warm ring lies under
  the beast, widening and turning from rose to gold, motes float up over it, and a gold ring bursts out when it is won
  over, with an alert. The work priorities panel (Ctrl+J) has the Befriend beasts switch for the idle druids, shown to
  the Elves only.

### Living wilds

`MonsterSystem.Wilds.cs`, tests in `LivingWildsTests`. The lairs are not only camps waiting for soldiers: the kinds of
monster fight over the land, hunt, grow on what they kill and take each other's dens. None of it raises an alert; it is
all seen on the map, as packs that fight, grow, walk off to new dens and give chase.

- **Feuds** (`rivals` in a lair in `data/units.json`, `LairDef.Rivals`, `MonsterSystem.Feuds`): wolves feud with wild boar
  and gnolls, shade stalkers with wolves, werewolves with wild boar, bog horrors with giant crabs (each feud goes both
  ways). A pack at home with nobody of the players' to go after goes after the nearest wild unit of a kind it names
  within its guard radius and 4 more (`FeudReach`), as it would a player's unit; when a player's unit and a rival are
  both near, it goes for the nearer. It picks such a fight only at full strength, and once a feud is fought out it
  licks its wounds for 2 minutes (`FeudRestSeconds`) before it picks another, so the borders flare up now and then
  rather than all the time; it always fights back. A monster struck by a rival kind turns on it, even from a player's unit it was
  chasing. Two packs of one kind never fight, and the city-states' monsters stay out of it.
- **Hunting and feeding**: red deer among a kind's rivals are its prey (wolves, gnolls, shade stalkers, werewolves). A
  pack hunts deer that stray near only while it is below its fed size, half as many again as it starts with
  (`FedSize`: 6 wolves, 5 boar). Every rival or deer a pack kills feeds it: one more of its monster is born at its den,
  up to that size (a pack that grows on its own, the stalkers', only counts the kill). So a pack left in good hunting
  ground grows, and deer near dens are thinned by the wolves before the hunters get them.
- **Taking dens**: a lair whose last beast falls to a rival kind's pack is the victors'. If the victors are a plain pack
  spread across the map (wolves, boar, shade stalkers, giant crabs: no totem, raids, pools, pass, cave, hours or
  rampage of their own, `Settles`), half of that pack (at least one, keeping at least one) moves into the den, a lair
  of theirs that roams, feeds and spreads as theirs do. The old den is gone; nobody gets its reward or its prize.
  Emptied by a kind that does not settle (gnolls, werewolves), the den is left as a player would leave it.
- **New tenants** (`Resettle`): a cleared den nobody has used, left for 5 minutes (`ResettleSeconds`) with no building
  of anyone's within 40 columns, no start within 100 and no player's unit within 16 (`ResettleWatch`), gets a new pack.
  The nearest lair within 96 columns (`ResettleRange`) of a kind that spreads through the den's biome and settles dens,
  at full strength, not fighting and under its spreading cap (see "Packs spread"), has a pack born at its den as when
  it spreads, which walks over and makes the den its own. The old den is gone. Use a den, or build by it, to keep the
  land calm.
- **Riled packs** (`Riled`): a pack one of whose beasts is struck by a player's unit is riled for 15 seconds after the
  last blow (`RileSeconds`). Riled, it gives chase up to 56 columns from home (`RileLeash`) rather than its leash, does
  not wander on, and where it loses its quarry it stays and goes after whoever it sees before it calms down and goes
  home. Strike one and run, and the pack follows into a rival kind's den, where the feud takes over, or into a rival
  player's outpost.
- **So**: a player can let two dens wear each other down and finish the winners, lead a riled pack into the rival's
  woodcutters, or keep a cleared corner quiet with a lodge or an outpost. Left alone, the wild shifts on its own: dens
  change hands, packs swell where the deer are and the strongest kinds take more of the map.
- **In the game**: the unit panel of a wild beast says "fighting the wild boars over its ground", "hunting a red deer",
  "riled: giving chase far from its den" or "of a pack grown on its kills"; a den taken over is drawn as the new
  tenants' den, and the cleared-lair pop-up says "A pack of wolves has moved into the wild boar den". All numbers are
  first guesses for playtesting.

### Cleared dens

`DenTests` (issue #3): once a lair is cleared, its den can be used once, by a player with one of their
units within 8 blocks of it (`DenCommand`). What it becomes is that faction's prize for beating that
monster, the lair's `prizes` in `units.json` (`PrizeTests`): each monster has its own, and two factions can
share one. A prize under `any` is every faction's but those with a prize of their own there: every relic a den
gives is open to every faction. A faction with no prize there leaves the den be, and a monster with no prizes leaves no den.
The den is gone from the map either way.

The Orcs tame beasts by beating them (see above), and a beast kept is its den's reward: an Orc side that tamed a
beast of the pack gets no relic from its den (`Lair.TamedBy`, `MonsterSystem.NoteTamed`, `DenUse`). Orcs that
killed the whole pack instead (at their most tamed beasts, or a pack that cannot be tamed) take the relic like
anyone else, and their own buildings at a den (the wolf lodge, crab pots) are theirs either way. The boss relics
dropped where a boss falls (the basilisk's eye) go the same way: a boss tamed drops nothing.

| Monster | Every faction | Orcs |
| --- | --- | --- |
| Wolf | the Settlers: a spearman becomes a Wolfheart | a wolf lodge |
| Wild boar | the Settlers: a boar pen | a boar pen |
| Stone giant | a fighting unit takes up the giant's heart | the same, unless they tamed the giant (they keep it, or ride it) |
| Bog horror | a fighting unit takes up the bog lantern | the same, unless they tamed one |
| Giant crab | a fighting unit takes up a crab shell shield | crab pots |
| Every other den (giant spider, giant hornet, gnoll, werewolf, pirate, barrow wight, bandit, necromancer, harpy, rockmaw, skinchanger, witch, great ooze, gargoyle, shade stalker) | a fighting unit takes up its relic | the same, unless they tamed one of the pack (the undead, oozes and the like they cannot tame, so they always get those) |
| Cave crawler | none | none |
| Cave wyrm | a fighting unit takes up the wyrm crystal | the same, unless they tamed the wyrm |
| Dusk Warden | the Dusk Staff, by healing the tree (see "Dusk tree") | the beaten warden itself |


- **Orcs: the wolf lodge.** A site for a wolf lodge goes up on the den (or as near as the ground allows,
  its middle at most 4 columns off), paid for like any building (30 wood), and the workers among the
  selected units go to build it (15 seconds for one worker). Finished, it houses 5, like a house, and
  its wolves bring in 5 food every 15 seconds (about one worker on a farm) into the nearest storage.
  It is never in the build menu (`fromDen` in `buildings.json`); `yield` and `yieldTime` are what a
  building brings in on its own.
- **Settlers: the Wolfheart.** The Settlers' `den` names a form (`{ "form": id }`, a unit with `fromDen`
  in `units.json`): the selected spearman nearest the den becomes a **Wolfheart** at once, free. It is a
  form no spearman reaches through experience, and it is not among the forms in the evolve row or for
  Auto. A Wolfheart wears the pelt of the pack: 110 hit points, 12 damage, speed 5.5, sight 12 and a
  little more armour (head 1, torso 2). With no spearman near the den, the
  den cannot be used. The numbers are first guesses for playtesting.
- **Anyone: the boar pen.** At a cleared boar wallow either faction's workers can put up a boar pen
  (25 wood, 12 seconds): it houses 2 and its boars bring in 8 food every 15 seconds.
- **Anyone: the giant's heart, a relic.** A relic (`{ "relic": id }`, from `data/relics.json`) is a
  one-of-a-kind thing a unit takes up: the selected fighting unit (not a worker) nearest the den that bears
  no relic yet takes it up at once. The giant's heart, a boss's prize, gives its bearer 150 more hit points (it gets them
  at once too) and 3 more armour on every part. A unit bears one relic at most, keeps it when it evolves,
  and drops it where it falls when it dies (see "Dropped relics and the Dusk Staff"). The bog lantern adds 4 damage to each
  hit, the crab shell shield 3 armour on every part, the spider silk 1 damage and webs whom its bearer strikes, the queen's sting 2 damage and takes 8 morale from whom its bearer strikes, the packlord's flail 30 hit points and 4 damage, and the wyrm crystal 40 hit points, 6 damage a hit and
  1 armour on every part.
- **Orcs: crab pots.** At a cleared crab den the Orcs' workers set crab pots (20 wood, 10 seconds): they
  house 2 and bring in 6 food every 15 seconds.
- **Stays as it was:** the Settlers still get a lair's reward for clearing it.
- **In the game**: with your units selected near a cleared den, the selection panel has a button for
  it ("Make the wolf den a wolf lodge", greyed out while you cannot pay, "Make a spearman a
  wolfheart at the wolf den", or "Take up the giant's heart at the stone giant den"). A bearer's panel
  names its relic ("Spearman with the Giant's heart"). Computer players from Easy up take their prize at the
  cleared dens they know of (see "Cleared dens" under Winning and computer players).

### Beast mounts

`src/Sim/Units/CombatSystem.Gore.cs` (tests in `BeastMountTests`; the design doc's "Ride it: the monster becomes a mount
for orc riders, who gain a bonus tied to that beast. Wolves give speed, boars give charge damage, stone giants give
armour."): each beast an Orc spearman rides (`ride` in `data/units.json`, `TameCommand` with Ride, as above) gives its
rider the beast's own strength. None of them is trained: an Orc gets one only by beating the beast.

| Beast | The spearman becomes | Its strength |
| --- | --- | --- |
| Wolf | a **wolf rider** (110 hit points, speed 9) | speed: the fastest unit the Orcs have |
| Wild boar | a **tusker** (cavalry, 130 hit points, speed 7, 11 piercing damage every 1.1 seconds) | its charge: it gores (below) |
| Stone giant | a **giant rider** (heavy infantry, 480 hit points, speed 3, 22 crushing damage every 1.75 seconds) | its stone hide: armour 5 on the head, arms and legs and 6 on the torso, more than the giant's own; it does not bleed |

- **The tusker's charge** (`"gore": { "run": 6, "blow": 100, "down": 1 }`, `UnitDef.Gore`): a tusker keeps count of the
  columns it runs (`UnitStore.GoreRun`; a diagonal step counts as one). Striking any blow, or standing still for more
  than half a second (`CombatSystem.GoreRest`), starts the count again; aboard a ship, penned, knocked down, broken or
  beaten it runs nothing. Once it has run 6 columns it is **charging** (`CombatSystem.Charging`), and its next blow at a
  unit gores it: twice the damage (after a war drummer's charge, a relic and the rest, before armour), and the unit
  struck is **knocked down** for a second, neither walking nor striking, as by a stampeding beast. Machines and ships
  take the blow but are not knocked down; a shield that stops the blow stops the gore with it, and a blow at a building
  only ends the run. So a tusker hits hardest riding in from a distance; left in a melee it is only a rider, and the
  way to use it is to pull it out and send it in again.
- **In the game**: the tusker is an orc on a big war boar with long curving tusks, a bone plate over its brow and a
  spear couched low; the giant rider an orc perched on the shoulders of a grey stone giant with a goad spear. A
  charging tusker's panel says "charging: its next blow gores". Computer players ride every beaten beast they can, as
  they always have, so they get tuskers and giant riders from boars and giants they beat.
- All numbers are first guesses for playtesting.

`MonsterTests` has the issue's check: Orcs clear a wolf lair, recruit one beaten wolf and ride another
(a spearman becomes a wolf rider); Settlers who clear one get its reward instead, as does whoever beats
the last wolf. All the numbers are first guesses for playtesting.

### Beast pens and the stampede

`src/Sim/Units/CombatSystem.Stampede.cs` (issue #152, tests in `StampedeTests`): the Orcs' **Beast pens** tech (80 food, 40
wood, needs Horse breeding) no longer gives cavalry 30 hit points. It lets them build the **beast pen** (`beast_pen`, kind
`pen` in `buildings.json`; 40 wood, 15 seconds): a 6 by 6 yard of trodden earth ringed by a low stake fence, which units
walk onto (the fence is a look only).

- **Penning**: tamed beasts (units with `"pen": true` in `units.json`: wolves and boars an Orc player recruited) sent to
  their owner's finished pen (`PenCommand`; in the game, right-click the pen with them selected) walk into the yard and are
  kept there once they stand in it, up to 8 (`keeps`; those on their way count, the rest of the order is left out). A
  penned beast stands at its place in rows across the yard, takes no orders and does not fight, though enemies can still
  strike it. Another order on the way calls the penning off. If the pen is destroyed or lost, its beasts are free where
  they stand; **Let the beasts out** (`UnpenCommand`) frees them too.
- **The stampede** (`StampedeCommand`): with the pen selected, the player drags a line. Every beast kept in it bursts out,
  runs straight to the start of the line and on along it to its end, at 14 columns a second (`speed`), for at most 60
  columns (`run`), two abreast, half a column either side of the line. Each beast that comes within a column (and 2 levels)
  of an enemy unit tramples it once in the run: 30 damage (`trample`), landing with the tick's blows, and the unit is
  **knocked down** for 2 seconds (`down`): it neither walks nor strikes. Ships and machines are not knocked down. A running
  beast steps up a level and drops any height. One that runs into an enemy's building of wood (palisade, planks, thatch or a
  watchtower's timber) strikes it once for 60 (`smash`) and runs on if that clears its way, so a wooden barrier breaks;
  stone, its own side's buildings and ground too high to climb stop it there. A running beast takes no orders and does not
  fight, and beasts killed in the stampede are lost.
- **Tired**: once its run is over a beast is tired for 20 seconds (`tired`) and walks at half its pace (`slow`), but takes
  orders and fights as usual, and can be sent back into a pen.
- **Computer players** (Hard, `AI/AiPlayer.Pens.cs`): once it can build a pen and has 2 tamed beasts it lays one out near its
  town hall, and sends its free beasts (not out with a wave, not fighting) into it. When a pen keeps 2 or more and it sees 4
  or more enemy soldiers within 4 columns of one of them, all within 36 columns of the pen, it looses the stampede at them,
  from the pen's side through the bunch and 8 columns on.
- All the numbers are in `pen` in `buildings.json` and are first guesses for playtesting.

### Blood rage

`src/Sim/Units/CombatSystem.BloodRage.cs` (tests in `BloodRageTests`): the Orcs' **Blood rage** tech (`orc_blood_rage`,
60 food and 40 wood, 40 seconds, needs War drums; a `blood_rage` tech effect with `below` and `percent`).

- **The rage**: once researched, a unit of theirs at half its hit points or less (`below`: 50) is in a blood rage, and
  every blow and shot of its, on units and buildings alike, deals half as much again (`percent`: 50). It is worked out
  from its hit points as it strikes, so healed above half it calms down, and hurt again it rages again. It adds to the
  drummer's charge and to every other bonus.
- **Who rages**: every unit the Orcs own, workers and tamed beasts too, but not machines (catapults, rams) or ships, and
  not illusions. Without the tech a hurt orc strikes as it always did.
- **So**: a beaten orc army is most dangerous just before it falls. The enemy should finish a wounded band fast, or pull
  back and let it bleed; the Orcs can pull their hurt back to the drummer and send them in again raging.
- **In the game**: a raging unit is flushed a deep red that pulses like a heartbeat, and the unit panel says "in a blood
  rage, +50%". Computer players research it after War drums and Beast pens. The numbers are first guesses for playtesting.

### Grisly trophies

`src/Sim/Units/CombatSystem.Trophies.cs` (tests in `TrophyTests`): the Orcs' **Grisly trophies** tech (`orc_trophies`, 60 food
and 60 wood, 40 seconds, needs War drums; a `trophies` tech effect with `percent`).

- **The trophy**: once researched, an enemy unit killed by a unit of theirs (by a blow, a shot, or bleeding out of a wound
  it cut) shakes its own side harder: each of its friends near the death (8 columns and 4 levels, as for any death)
  loses half as much morale again as the death would cost it (`percent`: 50): a death that would cost each 30 morale
  costs 45. The enemy near it still gains its cheer as ever.
- **Who takes them**: every unit the Orcs own, workers and tamed beasts too, but not illusions. A wild monster an Orc
  beats is not killed, so it gives no trophy, and nor does one of the Orcs' own.
- **Against it**: a hero near the friends still takes its share of the sting out (its `steady`, after the trophy), and
  the Dwarves' Shoulder to shoulder keeps their kin from breaking however low their morale falls.
- **So**: orcs break a line before they cut through it. With the drummer to rally their own and Blood rage for their hurt,
  an orc warband wins by sending the enemy running rather than killing every one.
- **In the game**: the tech tree shows a skull on a pole. Computer players research it after Blood rage. The numbers are
  first guesses for playtesting.

### Feast of the fallen

`src/Sim/Units/CombatSystem.Feast.cs` (tests in `FeastTests`): the Orcs' **Feast of the fallen** tech (`orc_feast`, 70 food
and 50 wood, 40 seconds, needs Blood rage; a `feast` tech effect with `percent`).

- **The feast**: once researched, a unit of theirs that kills an enemy unit (by a blow, a shot, or bleeding out of a
  wound it cut) gets back a quarter of its most hit points at once (`percent`: 25), even in the middle of a fight, never
  past its most. A spearman of 100 hit points down to 20 is at 45 after a kill. Two kills in one tick give back twice.
- **What feeds it**: only an enemy that bleeds. Machines, ships, treants, the Deepfolk's bloodless brood, illusions and
  the like feed nobody, and nor does one of the Orcs' own. A wild monster an Orc beats is not killed, so it feeds none.
- **Who feasts**: every unit the Orcs own that is not a machine, a ship or an illusion, workers and tamed beasts too. A
  killer that dies in the same tick does not.
- **With Blood rage**: a raging orc that kills may be healed above half and calm down. The warband trades its rage for
  staying power, so orcs that keep winning keep going and orcs that stop winning bleed out.
- **In the game**: the tech tree shows a haunch of meat on a bone. Computer players research it after Grisly trophies.
  The numbers are first guesses for playtesting.

### Plunder

`src/Sim/Units/CombatSystem.Plunder.cs` (tests in `PlunderTests`): the Orcs' **Plunder** tech (`orc_plunder`, 60 food and
60 wood, 40 seconds, needs Grisly trophies; a `plunder` tech effect with `percent`).

- **The plunder**: once researched, a finished building of another player that falls within 10 seconds of a blow of theirs
  (`CombatSystem.PlunderTicks`), they being the last side other than its owner to hit it, gives them half of every good it
  cost (`percent`: 50, rounded down), put into their finished storage nearest it at once. A barracks (80 wood, 20 stone)
  knocked down gives 40 wood and 10 stone. Any blow counts: a spearman's, an arrow's, a catapult stone's, a tree they
  felled onto it. Lightning, or a fire nobody set, after their last blow takes the claim away, and so does a blow by
  someone else: whoever struck last plunders.
- **What is worth it**: walls, towers, bridges and city-state totems hold nothing worth carrying off, and a site not yet
  finished is wrecked for nothing. A building of the wilds gives nothing, nor do their own. With no storage of theirs
  standing, the plunder is lost.
- **So**: an orc raid pays for itself. Pull down a rival's houses and barracks and the next warband is half paid for;
  burning storehouses (see Raids) still takes their goods away from the rival, and knocking one down now also pays half
  of what it cost.
- **In the game**: the tech tree shows a loot sack with gold spilling out. Computer players research it after Feast of
  the fallen. The numbers are first guesses for playtesting.

### Run them down

`src/Sim/Units/CombatSystem.RunDown.cs` (tests in `RunDownTests`): the Orcs' **Run them down** tech (`orc_run_down`, 50
food and 50 wood, 40 seconds, needs Grisly trophies; a `run_down` tech effect with `percent`).

- **The chase**: once researched, every blow and shot of a unit of theirs that lands on an enemy unit that is
  **routing** (its morale broken, running for home; see Morale under Combat) deals half as much again (`percent`: 50), after armour
  and the hit's other gains. A spearman's 10 on a routing archer is 15. Splash from a blast does not gain it, and a hit a
  shield stops is still stopped.
- **Who gains it**: every unit the Orcs own that is not a machine, a ship or an illusion, workers and tamed beasts too.
  Hits on one of their own, on a unit standing its ground, and on buildings gain nothing.
- **Against it**: a hero near the runners or a war drummer of their own rallies them sooner, and the Dwarves' Shoulder to
  shoulder keeps their kin from breaking at all; once a unit has rallied it is no longer run down.
- **So**: orcs break a line with Grisly trophies and the war drums, then their wolf riders and tuskers cut down the
  runners before they get home to rally. A routed army that meets orcs loses far more of itself than one that runs from
  anyone else.
- **In the game**: the tech tree shows a bloodied cleaver over the speed lines of a chase; `print` counts
  `run_down_hits`. Computer players research it after Plunder. The numbers are first guesses for playtesting.

### Thick hides

`src/Sim/Units/CombatSystem.ThickHides.cs` (tests in `ThickHidesTests`): the Orcs' **Thick hides** tech
(`orc_thick_hides`, 60 food and 40 wood, 40 seconds, needs Blood rage; a `thick_hides` tech effect with `percent`).

- **The hide**: once researched, every hit of a ranged unit (an arrow, a dart, a crossbow bolt, a caster's bolt, a
  catapult's stone and its splash) that lands on a unit of theirs deals **25%** less (`percent`: 25), after armour,
  shields, runes and bark (`ThickHidesOf`); a hit always deals at least 1.
- **Who gains it**: every unit the Orcs own that is not a machine, a ship or an illusion, workers and tamed beasts too.
  Melee blows land as ever.
- **So**: a warband walks through the volleys and into the archers; once it is close, a blade cuts an orc as easily as
  anyone. With Blood rage, the orcs that the arrows do wound arrive angrier.
- **In the game**: the tech tree shows a scarred hide on a frame with an arrow snapped against it; the unit panel says
  "thick hide"; `print` counts `hide_hits` and `hide_turned`. Computer players research it after Run them down. The
  number is a first guess for playtesting.

### Bloodlust

`src/Sim/Units/CombatSystem.Bloodlust.cs` (tests in `BloodlustTests`): the Orcs' **Bloodlust** tech
(`orc_bloodlust`, 50 food and 50 wood, 40 seconds, needs Run them down; a `bloodlust` tech effect with `percent` and
`seconds`).

- **The lust**: once researched, a unit of theirs that kills an enemy unit (by a blow, a shot, or bleeding out of a
  wound it cut) moves **30%** faster (`percent`: 30) for **8 seconds** (`seconds`: 8; `BloodlustOf`, used in
  `UnitMovement.Steer`). Another kill starts the time again; kills do not add up.
- **Who gains it**: every unit the Orcs own that is not a machine, a cart, a ship or an illusion, nor aboard a ship. A
  killer that dies in the same tick gains nothing, and neither does killing an illusion or beating a wild monster (an
  Orc tames those rather than kills them). In a formation on the march, a unit keeps the formation's pace.
- **So**: a warband let loose in a broken line rolls on from one foe to the next before they can close ranks; with Run
  them down and Feast of the fallen, the wolf riders that catch the runners stay fed and fast.
- **In the game**: the tech tree shows a red drop of blood over the speed lines of a charge; `print` counts
  `bloodlusts`. Computer players research it after Thick hides. The numbers are first guesses for playtesting.

### The horde

`src/Sim/Units/CombatSystem.Horde.cs` (tests in `HordeTests`): the Orcs' **The horde** tech (`orc_horde`, 60 food and
50 wood, 40 seconds, needs Thick hides; a `horde` tech effect with `amount`, `radius` and `percent`).

- **The mob**: once researched, a unit of theirs with at least **4** other units of theirs (`amount`) within **4
  columns** (`radius`, and 4 levels up or down) strikes **20% harder** (`percent`): blows and shots, on units and
  buildings alike (`CombatSystem.HordeOf`, used in `AttackOf`; worked out each tick before anyone strikes, in
  `StepHorde`).
- **Who counts**: company is counted as for the Dwarves' Shoulder to shoulder (`Kin`): units of the same side, workers
  too, but not ones running away, aboard a ship, siege machines or boats. Machines, carts and ships gain nothing
  themselves, nor do illusions, units aboard a ship or wild monsters.
- **So**: the warband fights best packed together, the opposite of Clan Kage's Lone blade; spread it out (or kill
  enough of it) and it strikes as anyone does. With Blood rage and Run them down, a packed mob hitting a line breaks it
  fast.
- **In the game**: the tech tree shows three orc heads under a red war banner; the unit panel says "in the horde";
  `print` counts `in_horde` and `horde_blows`. Computer players research it after Bloodlust. The numbers are first
  guesses for playtesting.

### The dusk tree

`src/Sim/Units/DuskTreeSystem.cs` (tests in `DuskTreeTests`): every map has exactly one dusk tree, a
large bare tree in the hills about halfway between the starts, and a monster guards it.

- **The tree**: `RegionGenerator.GrowDuskTree` grows it on level hill ground well away from water and
  lava, with a clearing of 8 columns where no other tree grows: a trunk of 10 blocks (`DuskWood`), four
  roots, a crooked top and six twisting bare branches (`DuskBranch`). It cannot be felled, gathered or
  dug, and nothing else is in the way of it.
- **The Dusk Warden** (`dusk_warden` in `units.json`, a monster whose `lair` has `duskTree`): one of it,
  2 columns from the trunk; 500 hit points, slow (3.5), hits hard (18 crush), armoured. It guards 10
  blocks round the tree with a leash of 16, never leaves a den and pays no reward. Orcs beat it rather
  than kill it like any monster and can recruit it (it has no rider).
- **Healing** (a faction's `duskTree` is `heal`: the Settlers): once the warden is gone (dead, or beaten),
  right-clicking the tree with battle priests selected sends them to it (`DuskTreeCommand`). A priest
  within 3 columns of the trunk tends it for 10 seconds; any other order stops it. When one finishes, the
  tree grows a violet canopy round its branches (once a game), and that priest gets the **Dusk Staff**.
- **The Dusk Staff**: +20 hit points, heals 2 more each time, and **Dusk Bloom** (`BloomCommand`): every
  ally within 6 blocks heals 25 hit points (wounds mend too), then it waits 45 seconds. If the bearer
  dies it drops the staff where it fell, and any side's unit that heals can pick it up there (see
  "Dropped relics and the Dusk Staff").
- **Razing** (`duskTree` is `raze`: the Orcs): once the warden is gone, Orc fighters sent to the tree
  hack it down: 30 seconds of one unit's work, shared among all of them. It falls as rubble (cleared for
  wood like a felled tree), and nobody can heal it any more.
- **In the game**: the tree stands in purple mist with a cold cyan glow at night. A priest tending it
  shows "(healing the dusk tree, X%)", an Orc "(hacking at the dusk tree, X%)". The bearer is drawn
  holding the staff, its panel says "with the Dusk Staff", and the Dusk Bloom button (or the `,` key)
  uses it.
- **Computer players** (Easy and up; `AI/AiPlayer.DuskTree.cs`, tests in `AiDuskTreeTests`) want the tree while it
  stands unhealed: the Settlers if they have a unit that heals or a barracks that can train one, the Orcs and the
  Deepfolk only while a rival in the match could heal it, so that nobody gets the staff. While they want it, their
  hunting parties may go for the warden like any other lair, weighed the same way (sent only when they outweigh it
  twice over). Once the warden is gone and they have seen the tree, the Settlers send their free healer nearest it
  and the others up to 4 soldiers from home beyond the guard; those at the tree are left out of the army, and if
  they stop short (beaten off, killed) they try again a minute later. Whoever bears the staff for them uses Dusk
  Bloom once the allies round it are owed 75 hit points or more, all together.

### Bounties

The wild monsters that menace the players get a price on their heads that everyone sees, and whoever lands the kill
takes it, so rivals race for the same prize (`Units/BountySystem.cs`, `BountyTests`).
- **Posted** (checked once a second): the leader of a lair's pack (the one with the most hit points) as it goes out
  against a player: on a rampage (the dragon, the hydra), marching its risen dead (a necromancer) or brewing a curse (a
  witch coven). And any wild monster at all once it has struck 120 hit points off the players' units (`PostAtHarm`; a
  raider that has done real harm, the kraken, a pirate captain, a bandit). Raids are not posted as they set out: they
  come often, and a bounty on every one paid too steady a trickle of gold. It is posted at
  20 gold and a gold for every 15 of its hit points (`BaseGold`, `GoldPerHp`): 366 for the dragon, 180 for the hydra, 28
  for a gnoll. A city-state's guards are never posted. Every player is told (`GameEventKind.BountyPosted`).
- **It grows** with the harm the monster does to the players' units, before it was posted too: a gold for every 4 hit
  points it strikes off and 10 for each unit it kills (`HarmPerGold`, `GoldPerKill`), up to 600 (`MostGold`).
- **Claimed** by the player whose unit kills it (or beats it, for a taming faction): the gold goes into their storage
  nearest the kill, and every player is told who took it (`GameEventKind.BountyClaimed`). Killed by the wild, drowned,
  or gone off the map, the bounty is withdrawn (`GameEventKind.BountyWithdrawn`).
- A growing den (the shade stalkers', whose pack grows every few minutes) has one bounty up at a time: once one of its
  pack is posted, the harm the rest of the pack does goes onto that bounty (`DenBounty`, issue #665). A bounty on each
  stalker that grew up made 16 to 39 alerts a match and a steady trickle of gold.
- At most 5 are up at once (`MostPosted`). A new one worth more than the cheapest one up takes its place, and that one
  is withdrawn.
- **Armies** take a hunt as a goal (*Hunt bounties*, `ArmyGoal.HuntBounties`, `ArmySystem.Bounties.cs`): the army waits
  at its spot and goes after the wanted monsters within 64 columns of it (`BountyReach`), the richest it can beat first.
  It weighs each before it goes: its soldiers that can reach the monster (only shots reach a flyer; a dragon wants 16 of
  them) must outweigh the monster and the wild beasts within 10 columns of it by half again (`BountyOdds`, hit points
  together times damage a second together, `CanBeat`). Each side's blows fall away as its bodies fall, one at a time, so a
  crowd of n weighs at (n + 1) / 2n of its blows and a lone monster at all of its own: at 100% it is an even fight.
  Damage is weighed as the blows land (`BlowsOn`): through the other side's armour, with the role table and weaknesses (a
  shade lets most of a weapon through). A monster's sweeping blow strikes 1 soldier plus 2 for every column it sweeps in
  the crowd at grips with it (`SplashHits`), 1 plus 1 a column among shooters standing apart (`SpreadHits`). A monster
  fighting hand to hand that is slower than the soldiers on average is stepped back from and run rings round: it lands
  its blows and its moves round itself or its foe for its pace over theirs, cubed, of the fight (`ChasePercent`; a stone
  giant, pace 3, against spearmen and archers, pace 4, swung at a fifth of its rate in headless fights). A boss strikes no
  one while it winds up a move or stands spent after one (`BossBusyPermille`); each move strikes the soldiers standing in
  its ring (those at grips with it for a move round itself or its foe, the shooters for one at the back line) who cannot
  step out of it before it lands at their pace, at least a quarter of them (`CaughtPercent`, `CaughtLeast`), as often as
  it comes round (those kept for when it is wounded count half); a boss that calls up others once wounded (the cave
  wyrm's brood) has them counted too, striking for half the fight. The monsters' healing in the fight comes off the
  army's damage, and no more than 10 soldiers a monster strike it hand to hand at once (`MeleeRoom`; all shots count).
  Weighed by bare damage, 14 spearmen took on a stone giant and none came home (#666); weighed with every ring landing on
  everyone, 48 spearmen and archers that beat a giant every time were weighed at a third of it and never went (#675).
  In about a thousand headless fights since, every army that weighed 150% won but spearmen alone against the warlord,
  whose blows break their nerve (morale is not weighed); a giant is taken on by 64 knights and longbowmen or 96 spearmen
  and archers, a cave wyrm by 16, a hydra by 48 to 96, and spearmen alone never take on a giant or a hydra. Once on a
  hunt it keeps on while it weighs
  at least 60% of them (`KeepOdds`): an army walking off a fight at grips is chased down. It goes
  where it sees the monster, else where the board says it was last seen; got there and seeing nothing, it gives that one
  up until the monster is seen doing harm somewhere else. Monsters at sea and under the ground are not for it.
- **Computer players** (Easy up) send their hunting parties at a lair they know of with a bounty on one of its pack
  sooner than at others: it counts as half as far (a camp that raided them still goes first; `AiPlayer.Bountied` in
  `AiPlayer.Hunt.cs`). The board does not tell them where an unknown den is, so a bounty never draws them off after a
  lair they would not otherwise hunt.
- **In the game** (`BountyBoard.cs`, `BountyRenderer.cs`): a gold *Wanted* button under the top bar names the richest
  bounty ("Wanted: stone giant 212 gold, +1 more"), its tooltip is the whole board, and each click looks at the next
  wanted monster. A gold coin turns over each wanted monster you can see, its price under it. A claim throws a burst of
  gold coins up where the monster fell, with a flash and the sum rising over the spot; yours flies the *BOUNTY CLAIMED!*
  banner. `untilbounty posted|claimed N` in scripted input waits for them.


### Nemeses

A big monster that lives through a real fight with the players remembers it and comes back stronger
(`Units/NemesisSystem.cs`, `NemesisTests`). All numbers are first guesses.
- **Who**: a beast of a lair's pack with at least 300 hit points to its kind (`BigHp`: the stone giant, the cave wyrm,
  the hydra, the dragon, the rockmaw, the dusk warden, a vault sentinel). Not the warlord, who keeps his own score, nor the
  kraken; a wave's or an event's monster has no den and never becomes one.
- **A fight** on it lasts while the players' units keep hurting it (blows, shots and the bleeding of the wounds they cut)
  and is over once nothing has for 15 seconds (`FightOverTicks`). If it lost at least a quarter of its hit points in it
  (`ScarPercent`) and still lives, it lived through it: it becomes a nemesis, or rises a rank, up to 3 (`MaxRank`). Every
  player is told (`GameEventKind.NemesisRose`).
- **Its name**: one of 16 (`Names`, picked by its id and the map's seed, never one another nemesis bears) and its scars:
  "Gorrath the Arrow-Scarred" at rank 1 (Arrow, Spear or Hoof by what scarred it), "Gorrath Twice-Scarred" at 2, "Gorrath
  the Unbroken" at 3.
- **Stronger**, for each rank: 10% more hit points (`RankHp`, in `Simulation.MaxHpOf`; they come as wounds to heal),
  10% harder blows (`RankAttack`) and 5% less from every hit (`RankGuard`), in `CombatSystem.Damage`.
- **It learns** from each fight it lives through: the kind of troops that hurt it most (foot, bowmen and casters, or
  riders: `MonsterSystem.FoeOf`) is its scar. It takes 25% less from them (`ScarGuard`, at most 45% in all: `GuardMost`),
  strikes them 20% harder (`ScarEdge`), and in a fight goes for the nearest of them it sees within 8 columns first
  (`ScarReach`): scarred by arrows, it wades through the spears to the archers. The next fight it lives through teaches it
  again.
- **A bigger bounty**: it is posted at once, and its bounty pays 50% more for each rank (`BountySystem.NemesisGold`) and
  may go 200 gold past the usual most for each (`NemesisMost`).
- **It comes back** for the player who hurt it most (its grudge). A plain lair's nemesis (the stone giant: not a roaming
  boss, a raider, a lurker, a burrower, a flyer, the deep caves' or a vault's; `Vengeful`) rests at its den: 150 seconds
  after it got home or last took a blow at home (`RestTicks`: set upon at its den it sees the fight out and licks its wounds,
  instead of walking off past the army fighting it), healed to 80% (`ReadyPercent`), it sets out alone for that player's storage nearest its
  den (`GameEventKind.NemesisVendetta`), fighting what it meets on the way and battering what it reaches, the player's
  next building within 20 columns after that, and goes home after 3 minutes (`OutTicks`). Hurt below 30% on the way
  (`FleePercent`), short of the highest rank, it runs home fighting nobody, to come back stronger. A roaming boss's next
  rampage goes for that player instead of the next in turn (`MonsterSystem.NextTown`).
- **Armies** hunting the bounties weigh a nemesis with its scars: each soldier's blows count less by what the nemesis
  takes from its kind, and the nemesis's blows more by its edge on the army's soldiers (`ArmySystem.Weigh`). The army's
  panel lists every wanted monster and why the army is or is not going after it: hunting it, can beat it, too strong (its
  weight in percent of the monster's against what it needs), too far, lost, out of reach (`ArmySystem.HuntReport`,
  `HuntWhy`). An army clearing the lairs weighs a nemesis the same way and leaves its den be unless it outweighs it by 150%
  (`BountyOdds`; once at it, while it still weighs 60%, `KeepOdds`), instead of feeding its soldiers in one batch after another
  (`ArmySystem.NemesisOf` in `LairToClear`).
- **Computer players** weigh a nemesis as worth more by its ranks and half its scar (`NemesisSystem.WorthPercent`, in
  `AiPlayer.PowerOf`), so their hunting parties take enough soldiers, or leave it be.
- **In the game** (`NemesisRenderer.cs`): its name hangs over it in blood red with NEMESIS and a claw mark for each rank;
  it wears a claw mark of three glowing ember-red slashes on its body for each rank, on the side turned to you; a dark red
  ring of menace beats round its feet, faster and brighter while it is out for someone. When it rises, a red shock ring
  bursts out, it flashes red, its scars flare white-hot and "NEMESIS" rises over it. The unit panel names it and says what
  it is ready for and whom it hunts; the bounty board names it with its rank. `untilnemesis`, `untilscarred`,
  `looknemesis` and `removeowner` in scripted input; `nemeses`, `nemesis_rank`, `nemesis_scar`, `nemesis_doing`,
  `nemesis_bounty`, `nemeses_drawn` in `print`.

## The Deepfolk

The Deepfolk are the third faction, an insect hive (the design doc's "Deepfolk: the hive"): cheap insects hatched
in batches, burrowers that tunnel under walls unseen, and swarms that burst up out of the ground all at once. They
have no magic and their units are weak one on one; they win by surprise and numbers (`DeepfolkTests`).

- **Their own units and buildings** (`"replaces"` in `data/factions.json`, `FactionDef.UnitReplacements`,
  `BuildingReplacements`): the Deepfolk build a **brood chamber** instead of a barracks, and have skitterlings,
  spitters and burrowers instead of spearmen, archers, riders, sappers and mages. They cannot build a barracks or
  train what they replace (`EconomySystem.Unlocked`), and a barracks (or great barracks) they capture trains nothing
  for them. They start with as many units as anyone, their own in place of those they replace
  (`FactionDef.StartUnits`): 4 workers, 8 skitterlings, 8 spitters and 4 burrowers at the usual start. Workers,
  the town hall, houses, walls, siege workshops, docks and the rest are everyone's.
- **Hatching in batches** (`"batch"` in `data/units.json`, `UnitDef.Batch`): one training at a brood chamber hatches
  a batch, all for one cost and one training time: 4 skitterlings for 140 food (24 seconds), 3 spitters for 75 food and 45 wood (22 seconds),
  or one burrower. A batch waits until there is housing for all of it, then steps out side by side at the door. A
  brood chamber (100 wood and 30 stone; 70 and 10 before issue #324) houses 12 itself, so the first batches need no houses and the swarm can
  outgrow a town of the same size.
- **The units**: the **skitterling** (line infantry, 50 hit points, 6 damage every 0.9 seconds, speed 5) and the
  **spitter** (ranged, 35 hit points, 5 damage at 8 blocks) are about half a spearman or archer each, for 35 a head
  (skitterlings, a spearman costs 60) and 40 (spitters, an archer 60; 20 and 30 a head before issue #324, when the swarm was never put out of a free-for-all): frail alone, deadly by the dozen. The **burrower** is
  their sapper: it digs tunnels twice as fast as a sapper (`"work": 200`), and like any unit with natural ground
  over its head it is unseen underground unless it is heard (see [Fog of war](#fog-of-war)), so a swarm can follow
  it under a wall. None of them bleed.
- **Bursting out** (`"burst"` in `data/units.json`, `UnitDef.Burst`, `CombatSystem.StepBurst`): every Deepfolk unit
  that comes up out of the ground (it had natural ground over its head, in a tunnel or a cave, and now has not)
  strikes 50% harder, at units and buildings alike, for 5 seconds (`CombatSystem.BurstSeconds`). Each is looked at
  every 4 ticks; going back underground loses what is left of it. So the wave that pours out of a tunnel into a
  town hits hardest in its first moments.

- **Their buildings are mounds** (`"mound": true` in `data/buildings.json`, `BuildingDef.Mound`): the brood chamber
  and the Queen's Chamber are heaps of **hive earth** (`BlockType.Hive`, soil packed hard with resin) like ant hills,
  not walls and a roof: round at the foot, straight-sided for their wall height, then narrowing to a rounded top,
  with a round tunnel mouth for a door and tunnel holes in their sides. Hollow like any building; hive earth is as
  tough as planks and breaks into plain rubble.
- **The whole hive looks natural** (`"look": "mound"` in `data/factions.json`, `FactionDef.Look`, `BuildingDef.Shaped`,
  `Building.Look`/`Shape`): every building a Deepfolk player puts up takes their shape. The town hall, houses,
  storehouses, workshops, docks and the rest everyone has are mounds of hive earth on the same footprint, as tall as
  the house with its roof would be (a small one a level or two taller) and with the door in the same place; walls,
  gates and towers are the same columns of hive earth (a gate keeps its leaves). Only the blocks change: each
  building is exactly as hard to bring down (its blocks' toughness is scaled to the usual building's, within a few
  hit points of rounding), houses as many, trains and stores the same. Fields, bridges, lights and totems look the
  same for everyone. A building keeps the shape it was put up in when it is captured (a Deepfolk mound taken by the
  Settlers stays a mound; a Settler house taken by the Deepfolk stays a house), and grows in that shape when it is
  upgraded. Plans and building sites show the owner's shape.

- **Techs** (`data/techs.json`): Molting (badly hurt hive units shed their shells and heal to full, then stay soft a
  while; see Molting under [Combat](#combat); it replaced Hardened chitin's +10 and +8 hit points, issue #153), Brood
  warrens (each brood chamber houses half as many again, 18 in place of 12; a `housing` effect with a `percent`; 120
  food and 120 wood, 60 seconds; needs farming), Swarm frenzy, Corrosive spit, Pheromone trails, Hive larder, Teeming brood, Acid blood, Terror from below and Gnawing jaws (below), and their final tech, The Queen's brood,
  which opens their great work, the **Queen's Chamber** (see [Ascendancy and great works](#ascendancy-and-great-works)).

- **Swarm frenzy** (`deep_swarm`, after Molting, 80 food and 40 wood; a `swarm` tech effect, `SwarmTests`,
  `CombatSystem.Swarm.cs`): the hive fights as one. Each tick, before anyone strikes, every fighting unit of theirs
  (not workers) counts the others of theirs within 3 columns and 2 levels that are fit to fight (not broken and
  running, not aboard a ship or penned, not an illusion), and strikes 8% harder for each, up to 24% with three or more
  beside it (`"percent"`, `"most"`, `"radius"` in the effect), at units and buildings alike. It adds to bursting out
  of the ground, so a packed wave pouring up out of a tunnel hits hardest of all, and a lone insect, or the last of a
  swarm cut down round it, fights as it always did. Units in a frenzy are drawn flushed red, redder the bigger the
  swarm, and the unit panel says "in a swarm frenzy, +N%".

- **Corrosive spit** (`deep_acid`, after Molting, 60 food and 40 wood; an `acid` tech effect, `AcidTests`,
  `Units/CombatSystem.Acid.cs`): the spitters' acid eats through armour and hide. A spitter's shot that lands on a unit
  (not stopped by a shield, not a shot that misses) splashes it, and for 8 seconds every blow and shot that lands on
  that unit, from anyone, deals 25% more (`"percent"`, `"seconds"` in the effect; `Corroding`, hooked in `Wound` after
  the hit's damage and before a shield wall or a rune of warding cuts it). A fresh shot starts the time again; two acids do not add up,
  the stronger holds, and the shot that splashes a unit is not itself made stronger by it. Anything can be splashed,
  machines and ships too: the acid eats wood and iron as well as hide. So spitters soften armoured troops for the
  swarm to finish. Units being eaten by acid fizz a bright green, and the unit panel says "eaten by acid, 25% more
  from every hit".

- **Pheromone trails** (`deep_trails`, after Swarm frenzy, 50 food and 40 wood, 40 seconds; a `trails` tech effect with
  `seconds` and `percent`, `Units/CombatSystem.Trails.cs`, `TrailTests`): the hive follows its own scent. Once
  researched, every unit of theirs (not a siege machine, cart or ship, an illusion, or one aboard a ship or kept in a
  pen) scents the column it stands on each tick (`StepTrails`; scent is kept per column whatever the level, so a trail
  through a tunnel scents the ground above it too). A unit of theirs standing on a column **another unit of theirs**
  scented in the last **20 seconds** moves **25% faster** (`TrailOf`, used in `UnitMovement.Steer`), on top of a road or
  anything else that hurries it, and slowed as anyone is by mud, rubble or water. Its own scent does not hurry it, so a
  lone insect walks as it always did and does not speed up walking back over its own trail; a rival's scent, even
  another hive's, is nothing to it. So a swarm strung out along one road comes on faster than it went, the burrower's
  tunnel is a quick way through for the swarm behind it, and a road the hive keeps walking stays quick. The unit panel
  says "following the hive's scent" for a moving unit on a fresh trail.

- **Hive larder** (`deep_larder`, after Brood warrens, 60 food and 50 wood, 40 seconds; a `larder` tech effect with
  `percent`, `Units/CombatSystem.Larder.cs`, `LarderTests`): the hive wastes nothing. Once researched, a unit of theirs
  that dies in a fight (a blow, a shot, or bleeding out) is dragged home and eaten: **a quarter of the food one of it cost**
  (`percent`: 25; its training cost's food over its batch, rounded down) comes back at once into their storage nearest
  where it fell. A skitterling (a batch of 4 for 140 food) gives back 8, a spitter 6, a burrower 10, a worker 7 (half before issue #324).
  Machines, carts and ships have nothing in them to eat, illusions are not real, and with no storehouse or town hall
  standing the food has nowhere to go. So the swarm can be spent freely: every wave that breaks on a wall pays for part
  of the next. The numbers are first guesses for playtesting.

- **Teeming brood** (`deep_teeming`, after Brood warrens, 90 food and 50 wood, 50 seconds; a `teeming` tech effect with
  `amount`, `EconomySystem.BatchOf`, `TeemingTests`): the Queen lays faster than the hive can count. Once researched,
  every batch of theirs that hatches several at once (a `"batch"` over 1) hatches **one more**, for the same cost and the
  same training time: **5 skitterlings** for 140 food, **4 spitters** for 75 food and 45 wood. A burrower (or a worker)
  still comes one at a time. The bigger batch waits for housing for all of it, as any batch does, so it goes with Brood
  warrens' deeper nests. Each extra one is a full unit of its kind; Hive larder still gives back its share of the batch's
  usual share of the food for each that falls (a skitterling 8). The Hatch button shows the bigger number. A swarm
  already cheap one for one gets a quarter more skitterlings and a third more spitters from the same food. The numbers
  are first guesses for playtesting.

- **Acid blood** (`deep_acid_blood`, after Corrosive spit, 60 food and 50 wood, 40 seconds; an `acid_blood` tech effect with
  `radius`, `percent` and `seconds`, `Units/CombatSystem.AcidBlood.cs`, `AcidBloodTests`): the hive's blood is the spitters'
  acid. Once researched, a fighting unit of theirs (not a worker, a machine, a cart or a ship, not an illusion, not aboard a
  ship) that dies in a fight (a blow, a shot, or bleeding out) bursts: every unit hostile to them within **2 columns** and 1
  level of where it fell, still standing, is splashed with acid just as a Corrosive spit shot splashes it, and for
  **8 seconds** every blow and shot that lands on it, from anyone, deals **25% more**. A fresh splash starts the time again;
  two acids do not add up, the stronger (or the longer) holds. The hive's own and its allies are spared. So the front rank
  that dies on the enemy's spears leaves those spears raw for the rank behind, and the killers of a swarm fizz green as it
  thins. The numbers are first guesses for playtesting.

- **Terror from below** (`deep_terror`, after Pheromone trails, 60 food and 50 wood, 40 seconds; a `terror` tech effect
  with `radius`, `morale` and `most`, `Units/CombatSystem.Terror.cs`, `TerrorTests`): nothing frightens a soldier like the
  ground opening under his feet. Once researched, each unit of theirs that bursts up out of the ground (as for
  [Bursting out](#the-deepfolk): it had natural ground over its head and now has not; not an illusion, not aboard a ship)
  costs every unit hostile to them within **4 columns** and 4 levels **6 morale**. However many come up in the same tick,
  one unit loses at most **60** to it then, so a wave alone leaves fresh troops (100 morale) shaken but standing at 40; a
  few deaths among them on top of it (see Morale under [Combat](#combat)) take them under 25 and they run. It lands with
  the giant hornets' stings, so a hero near the frightened takes some of it out as of a death. Monsters, heroes, machines
  and ships are never frightened, and a unit that holds firm (the Dwarves' Stubborn) does not run however low it falls.
  Burrowers lead the way; a swarm that follows one under a wall comes up among the defenders and breaks them. The
  numbers are first guesses for playtesting.

- **Gnawing jaws** (`deep_jaws`, after Swarm frenzy, 60 food and 50 wood, 40 seconds; a `gnaw` tech effect with `percent`,
  `Units/CombatSystem.Gnaw.cs`, `GnawTests`): the hive chews through wood and earth as the termite does. Once researched,
  every blow a unit of theirs strikes **from close up** at a building hostile to them (a wall, gate, tower or any other,
  finished or still going up) lands **twice as hard** (`percent`: 100; `GnawOf`, `Gnaw` in `Hit`, after a hero's
  undermining and before a curse or the Dwarves' deep-hewn stone). Skitterlings, burrowers and workers gnaw; a
  spitter's spit, a blast, machines, carts and ships gain nothing. Thick walls still turn most of a blow struck at them
  (see Walls and gates above), so a swarm at the wall brings it down in about half the time, not in a
  moment; burrowers still go under it quicker. There is no unit panel note, so the panel keeps its width; `print`
  counts `gnawed_hits` and `gnawed_more`. The number is a first guess for playtesting.

Computer players play the Deepfolk as they play any faction, going by what it can build and train (a brood
chamber, skitterlings, spitters and burrowers), and from Easy up a wave of theirs tunnels its swarm under an enemy wall
rather than raising a ladder against it (see Tunnels under walls under [Winning and computer players](#winning-and-computer-players)).
They research Swarm frenzy, Corrosive spit, Pheromone trails, Hive larder, Teeming brood, Acid blood, Terror from below and Gnawing jaws right after Molting; their waves already go in packed
together, one behind another along the same way.

## The Elves

The Elves are the fourth faction, the design doc's forest guardians: archers that outshoot everyone's, druids that
heal, and walls of living wood that grow back. Their archers are fragile and they have no stone walls; they win by
holding a hedge with archers on it and shooting what comes (`ElvesTests`).

- **Their own units** (`"replaces"` in `data/factions.json`): the barracks trains **glade wardens** instead of spearmen,
  **elf archers** instead of archers, and **druids** instead of mages and healers. Riders, sappers, workers and the
  rest are everyone's. They start with as many units as anyone, their own in place of those they replace.
  - The **glade warden** (line infantry, 80 hit points, 9 slashing damage a second, speed 4.5, armoured like a
    spearman) is quicker and harder-hitting than a spearman, and dearer (40 food, 25 wood).
  - The **elf archer** (ranged, 45 hit points, 6 damage every 1.2 seconds, 30 food and 35 wood) shoots **12 blocks**, a third further than an
    archer, and sees 13; she wears no armour. Needs Archery, like the archer.
  - The **druid** (caster, 40 hit points) heals the most hurt ally within 7 blocks by 6 every 2 seconds and stems its
    bleeding, shoots thorny bolts (5 damage at 7 blocks) and casts Grow Forest (see [Terrain magic](#terrain-magic)),
    but none of a mage's other spells. Needs Basic magic. With a druid the Elves heal the dusk tree, as the Settlers do
    (see [The dusk tree](#the-dusk-tree)).
- **Living walls** (`living_wall` in `data/buildings.json`, `BlockType.Livewood`): the wall tool plants a living wall
  where everyone else lays a barrier, a column at a time, for 2 wood. It grows up as a hedge of living trunks 4 high,
  thick, as sturdy as a wooden wall, with a walkway on its crown that archers are posted on. The Elves cannot build
  barriers, wooden walls or stone walls, and a living wall has no upgrade; their gates are everyone's.
- **Growing back** (`"regrow"`, `BuildingDef.RegrowTicks`, `EconomySystem.Regrow`): a finished living wall that is
  damaged grows back by itself, for nothing and with no worker: every 5 seconds the lowest knocked-out block grows back
  where it stood (once nothing is in its way), then the damage toward its next block heals. It does not grow while it
  is under fire (hit by another side in the last 5 seconds), so a siege that keeps at it still gets through, but a
  breach left alone closes. Workers can still repair it faster, at the usual cost.
- **Thornwood** (`elf_thornwood`, a `thorns` tech effect; `"thorns"` in `data/buildings.json`, `BuildingDef.Thorns`):
  once researched, every blow struck at a living wall from close up costs the striker 4 hit points (piercing, at the
  legs, so leg armour helps). Ranged shots and machines (rams) are not hurt.
- **Wake the wood** (`elf_treants`, 50 food and 60 wood) sings the old trees awake (`TreantTests`;
  `CombatSystem.Treants.cs`): the barracks trains **treants** (heavy infantry, 200 hit points, speed 2.5, 14 crushing
  damage every 1.5 seconds, bark on every part, 40 food and 90 wood), the slowest of the Elves' units and the hardest to
  bring down. A treant is wood: it does not bleed.
  - **Taking root** (`"rooted"`, `UnitDef.Rooted`, `CombatSystem.TakenRoot`): a treant that has not moved since its last
    once-a-second look has taken root, and heals 3% of its hit points a second even in a fight (or the usual rate out of
    the fight, if faster). One that is walking, chasing or being pushed does not, so a treant left to hold a gap mends as
    it holds it. Its roots are drawn running out from its feet, with green light in them while it mends, and the unit
    panel says "rooted".
  - **Falling as a tree** (`"fallsAsTree"`, `UnitDef.FallsAsTree`, `SpellSystem.GrowTreeAt`): where a treant dies a
    full-grown tree springs up on the tree-grid square it lay on, as Grow Forest grows one, if that square has room (no
    building, water, unit or anything else in the way); where only units stand on it (riders crowding round the treant
    they cut down), it springs up once they move off, if within 10 seconds (`CombatSystem.FallenWait`). The fallen are cover for archers and a screen in the way, and
    wood for the workers.
- **Forest veil** (`elf_veil`, 50 wood and 40 food, needs Archery; the `veil` tech effect with a `radius`,
  `CombatSystem.Veil.cs`): the glade folk learn to stand as still as the trees. Once researched, a unit of theirs
  standing still (as a shinobi hides: no order to go anywhere, no job, nothing to fight, no attack, attack-move, patrol
  or guard order, not running, not aboard a ship) within **2 columns of a tree trunk** (any trunk block in a column that
  near, from its feet up three blocks) is hidden, as Clan Kage's shinobi are (`CombatSystem.Veiled`, through `Lurking`
  and `Hiding`): with fog of war on, its enemies see it only within 3 columns of one of their units, and their soldiers
  do not go after it from further off. It does not lie in wait: it goes after the enemies it sees as any soldier does,
  and shows as it looses or moves, so elf archers left in a wood by a road get the first volley before they are seen;
  told to hold its ground it stays put and hidden. Siege machines and boats are never veiled, and units of other
  players by the same trees are not. The game draws it crouched, and its panel says "hidden in the woods".
- **Woodland stride** (`elf_stride`, 50 wood and 40 food, 40 seconds, needs Forest veil; the `stride` tech effect with a
  `radius` and a `percent`, `CombatSystem.Stride.cs`, `StrideTests`): the glade folk learn the deer's paths between the
  trunks. Once researched, a unit of theirs within **3 columns of a tree trunk** (any trunk block in a column that near,
  from its feet up three blocks, as for Forest veil) moves **33% faster** (`StrideOf`, used in `UnitMovement.Steer`),
  on top of a road, a hero's spur or a drummer's charge, and slowed as anyone is by mud, rubble or water. Siege
  machines, carts, boats, illusions and other players' units by the same trees do not stride, and a unit marching in a
  formation keeps the formation's pace. It is worked out from where the unit stands every tick, so a wood felled or
  burnt down under it takes the stride with it, and a grove the druids grow by a road makes one. Elf archers that loose
  from the edge of a wood and fall back into it outrun what chases them, and a war band can cross a forest faster than
  the road round it. The unit panel says "striding through the woods" for a moving unit that strides.
- **Barkskin** (`elf_barkskin`, 60 wood and 40 food, 40 seconds, needs Woodland stride and Thornwood; the `barkskin`
  tech effect with a `radius` and a `percent`, `CombatSystem.Barkskin.cs`, `BarkskinTests`): the druids teach the glade
  folk to draw the old trees' strength into their skin. Once researched, a unit of theirs within **3 columns of a tree
  trunk** (as for Woodland stride) takes **25% less from every hit** that lands on it, blow, shot or blast's splash
  (`BarkskinOf`, used in `Wound` after armour, shields and runes; a hit still deals at least 1). Moving or standing still,
  fighting or not, it is worked out from where the struck unit stands as the hit lands, so a wood felled or burnt down
  round them takes it away, and a grove the druids grow makes one. Siege machines, carts, boats, illusions, units aboard
  a ship and other players' units by the same trees grow no bark; hits on buildings are as ever. Elves who meet a
  charge at the edge of a wood outlast it; caught in the open fields they are as soft as anyone. The unit panel says
  "barkskin" for a unit that has it now. Computer players research it after Far shot. The numbers are first guesses for
  playtesting.
- **Heartwood** (`elf_heartwood`, 60 wood and 50 food, 40 seconds, needs Barkskin; the `heartwood` tech effect with a
  `radius` and a `percent`, `CombatSystem.Heartwood.cs`, `HeartwoodTests`): the druids teach the glade folk to drink the
  sap of the old trees. Once researched, a unit of theirs within **3 columns of a tree trunk** (as for Woodland stride and
  Barkskin) gets back **1% of its most hit points every second, even in a fight** (`HeartwoodOf`, a regeneration rate in
  `StepRecovery`: the higher of it and any other counts, so out of the fight the resting rate still wins where it is
  faster). It is worked out from where the unit stands as it heals, so a wood felled or burnt down round them takes it
  away, and a grove the druids grow or the trees of their fallen (Return to the wood) make one. Siege machines, carts,
  boats, illusions, units aboard a ship and other players' units by the same trees draw no sap. A glade warden holding
  the edge of a wood mends as it fights, and hurt archers sent back under the trees are whole again in under two
  minutes. `heartwood` and `heartwood_healed` in `print` count the units healing this way now and the hit points it gave
  back. Computer players research it after Starsight. The number is a first guess for playtesting.
- **Return to the wood** (`elf_return`, 60 wood and 40 food, 40 seconds, needs Wake the wood; the `return_to_wood` tech
  effect, `CombatSystem.Treants.cs`, `ReturnToWoodTests`): the druids sing the fallen home. Once researched, a unit of
  theirs that falls leaves a **full-grown tree where it lay**, as a treant does (`ReturnsToWood`, `PlantFallen`,
  `SpellSystem.GrowTreeAt`), if the tree-grid square there has room (no building, water, unit or anything else in the
  way). Only the fallen in the open grow one: a unit that falls underground, under a roof or in the water
  grows none, and nor do siege machines, carts, boats, illusions, units aboard a ship or the enemy's dead. Every field
  the Elves bleed on turns to woodland, and the trees of their fallen feed Forest veil, Woodland stride and Barkskin, and
  give their workers wood; an enemy who drives them back has to cut through their dead. `returned_to_wood` in `print`
  counts the trees. Computer players research it after Barkskin. The numbers are first guesses for playtesting.
- **Starsight** (`elf_starsight`, 50 wood and 50 food, 40 seconds, needs Forest veil; the `starsight` tech effect,
  `CombatSystem.Starsight.cs`, `StarsightTests`): the glade folk learn to see by the light of the stars. Once researched,
  a unit of theirs is **not held back by the dark**: from dusk to dawn it sees as far as by day, under the fog of war and
  when it looks for enemies to fight (`Starsighted`, through `Conditions.SightPercent`), and its shots **miss no more
  often than by day** (`Conditions.ShotLands`). The weather, the swamp's mist and the gloom of the wilds still count as
  they do for anyone: Starsight takes away only the night. Machines, carts, ships and illusions gain nothing. With day
  and night off it does nothing. Elf archers see 13 columns by day but under 8 at night, short of their own reach; with
  Starsight they find and shoot the enemy at their full 12 in the dark, so a night raid by the Elves meets an enemy who
  cannot see them coming. The unit panel says "starsight" from dusk to dawn, and `starlit_shots` in `print` counts their
  shots at unlit targets in the dark. Computer players research it after Return to the wood. It has no numbers to tune.
- **Grasping roots** (`elf_roots`, 60 wood and 40 food, 40 seconds, needs Thornwood and Basic magic; the `entangle` tech
  effect with a `unit`, `seconds` and `every`, `CombatSystem.Roots.cs`, `RootsTests`): the druids sing to the roots under
  the enemy's feet. Once researched, a druid's thorny bolt that lands on an enemy unit (not stopped by a shield) standing
  on dry ground **roots it to the spot for 3 seconds**: it cannot walk, chase or run (through `UnitStore.Stunned`, as a
  stagger holds a unit), but it still strikes and shoots whatever it reaches, so it is a hold, not a stun. It then tears
  free and **cannot be rooted again for 8 seconds** from the bolt, so one druid cannot pin one foe for good. Machines,
  ships, heroes, illusions, units aboard and anything standing with its feet in water are not held. A druid behind the
  archers slows the head of a charge for them to shoot at, and holds a fleeing rider for the wardens to catch. The game
  draws the roots coming up round the unit and winding up its legs while it hauls and hacks at them, breaking as it
  tears free, and its panel says "held by grasping roots".
- **Far shot** (`elf_far_shot`, 40 food and 60 wood, 40 seconds, needs Forest veil and Archery; the `far_shot` tech
  effect with a `unit`, `range` and `percent`, `CombatSystem.FarShot.cs`, `FarShotTests`): the elf archers learn to read
  the wind over a long flight. Once researched, an elf archer's arrow that lands on an enemy unit (not stopped by a
  shield) **9 or more columns away**, measured across the ground as it lands, deals **30% more** (`FarShotOf`, used in
  `Wound`): beyond the reach of anyone else's bow, so an elf archer kept at the end of her 12 columns wins every archery
  duel, but one the enemy has closed on shoots as before. Shots on buildings, archers aboard a ship and illusions gain
  nothing. Computer players research it after Grasping roots. The numbers are first guesses for playtesting.
- **The wildwood queen** (`wildwood_queen`, ranged, a hero: one of a kind, never breaks; `WildwoodQueenTests`) is the
  glade folk's queen and their best bow, crowned in antler and living leaf. The barracks trains her once they have Wake
  the wood (120 food, 30 wood and 20 stone, 30 seconds, so she is paid for mostly in the food the Elves have to spare):
  150 hit points, speed 5, 9 piercing damage every 1.2 seconds at **13 blocks**, sight 14, armour 1 on the head and 2 on
  the torso. Her rally of 10 blocks steadies her side (30) and calls the volleys (their archers there hit 25% harder).
  - **The wood answers her** (`"greening"`, `UnitDef.Greening`, `CombatSystem.Greening.cs`): every **4 seconds** she
    looks, and if she has stood still since the last look (the same spot: shooting from where she stands counts, walking
    does not), on open ground and out of the water, a **full-grown tree springs up** on the nearest tree square with room
    within **8 columns** of her (`SpellSystem.GrowTreeAt`: no building, unit, water or anything else in the way), never
    nearer than 3 columns so she and those by her are never hemmed in, until **8 trees** stand that near. Her people
    then fight in a wood wherever she stops: Forest veil, Woodland stride, Barkskin and Heartwood all work round her in
    the open field, where the Elves were as soft as anyone. The trees are trees like any other: cover from shots, in the
    way of a charge, wood for workers, and they burn. `TreesGreened`; `greening` and `trees_greened` in `print`; the
    unit panel says "the wood answers her" while she stands.
  - Six hero skills of her own (`queen_*` in `data/heroskills.json`): Splitting arrow and Court of the glade (level 2),
    Mercy of the wood and Green blood (3), Horn of the hunt and Evergreen (4).
  - Computer players research Wake the wood early (right after Better tools on Hard, after Archery below it) and train
    her at once, as every barracks hero (`AiPlayer.HonourHero`). From Normal up, while their wood is below 400 and no
    enemy is near their town, she does not wait at the rally point: she stands at a spot 14 to 34 columns from the town
    hall with the most room for trees (clear of the wall line, the quarry, lairs and the Heartscar, farthest from the
    enemy among the best) and grows the woods back there for the wood cutters, who find the trees by themselves
    (`AiPlayer.Wildwood.cs`, `QueenGrove`, `QueenSpot`). With wood to spare, or enemies at home, she is a soldier like
    any other and goes out with the waves, growing a wood round her people wherever the fight stops. The numbers are
    first guesses for playtesting.
- **Their final tech** is the Song of the Eldertree (after Thornwood, Basic magic and Smelting), which opens their great
  work, the **Eldertree**: a living mound of wood as broad as a hall that also grows back (see
  [Ascendancy and great works](#ascendancy-and-great-works)).

Computer players play the Elves as a balanced faction: they wall their town with living walls (the wall tool's
building, `AiPlayer.FirstBuilding`), post archers on it, and research Wake the wood early (see the wildwood queen above), then Thornwood, Forest veil, Woodland stride, Grasping roots, Far shot, Barkskin, Return to the wood and Starsight, after their other
techs; once they have Wake the wood their barracks train treants as any heavy infantry. All numbers are first guesses to be tuned
in playtests.

## The Dwarves

The Dwarves are the fifth faction: mountain clans of iron-clad soldiers who see in the dark, wall in stone from the
first day, and never forget a grudge. They have no horses, so nothing of theirs outruns anything, but what they send is
hard to bring down, and an enemy that kills one of theirs pays for it for the rest of its life (`DwarvesTests`).

- **Their own units** (`"replaces"` in `data/factions.json`): the barracks trains **ironshields** instead of spearmen
  and riders (the Dwarves ride no horses), **crossbowmen** instead of archers, and **runesmiths** instead of mages.
  Sappers, healers, workers and the rest are everyone's. They start with as many units as anyone, their own in place
  of those they replace, so four ironshields where the others have two spearmen and two riders. All three of their
  own **see in the dark** (`darkSight`: night, weather and mist do not shorten their sight, and underground they see
  twice as far).
  - The **ironshield** (line infantry, 110 hit points, speed 4, 9 crushing damage every 1.2 seconds, plate on every
    part and a shield that stops a fifth of the blows from in front) is dearer than a spearman (50 food, 25 wood) but
    much harder to bring down, and his hammer crushes through armour.
  - The **crossbowman** (ranged, 65 hit points, mail on head and torso) shoots 8 blocks, a block short of an archer,
    and only every 2 seconds, but each bolt hits for 12, twice an arrow. 35 food and 35 wood; needs Archery.
  - The **runesmith** (caster, 60 hit points) hurls rune-struck stones (9 crushing damage at 7 blocks, splashing) and
    casts Earth Wall and Chasm (see [Terrain magic](#terrain-magic)), but not Ice Bridge or Grow Forest. 50 food and
    30 stone; needs Basic magic.
- **Hearth-runes** (`"wellspring"` in `data/factions.json`, `FactionDef.Wellspring`, `EconomySystem.StepWellspring`, as
  the Fey's; `EarlyFactionTests`): a trait of theirs from the start. The runes cut in the hearthstone of every finished
  town hall of theirs give them **1 mana every 4 seconds** (15 a minute), a quarter of a crystal shrine, so their
  runesmiths carve a rune now and then before any crystal comes home from the deep. A shrine still gives far more.
- **Born miners**: with Better tools, Dwarf workers sound the ground (prospecting) in 6 seconds, quicker than a foreman,
  and 16 columns round them instead of 12; they fell trees as the Orcs' and Deepfolk's workers do.
- **Stonework** (`stonework` in `data/buildings.json`): the wall tool lays dwarf stonework where everyone else lays a
  barrier, a column at a time, for 1 stone and 1 wood. It is a rampart of dressed stone 4 high, thick, as sturdy as a wooden wall
  and more, with a walkway that crossbowmen are posted on: the strength of a wooden wall from the first day, for little
  more than a barrier. The Dwarves cannot build barriers, wooden walls or stone walls, and stonework has no upgrade;
  their gates are everyone's.
- **The Book of Grudges** (`dwarf_grudges`, a `grudges` tech effect with a `percent`; `CombatSystem.Grudges.cs`): once
  researched, an enemy unit (another player's, or a wild monster) that kills one of the Dwarves' units is marked with
  their grudge for the rest of its life (`UnitStore.Grudged`). Every blow the Dwarves' units strike at a marked unit
  deals half as much again, and a grudge is never forgotten: a marked unit shows through the fog of war to them
  (`VisionSystem.SeesUnit`), wherever it goes. A unit selected that bears your grudge says so. Units killed before the
  Book was researched leave no grudge.
- **Runes of warding** (`dwarf_wards`, after the Book of Grudges and Basic magic; the `ward` tech effect,
  `Units/CombatSystem.Wards.cs`, `WardTests`; numbers in `ward` in `data/roles.json`): the runesmiths learn the old
  warding runes. A ready runesmith carves a **rune of warding** on a spot up to 8 columns off (`WardCommand`, Ctrl+O or
  the Rune of warding button, then click the spot; of those selected, the ready runesmith nearest the spot carves). For
  15 seconds it glows there, 3 columns round and 2 levels up and down, at the ground or at the runesmith's own level when
  it is underground (`CombatSystem.Runes`, `OnRune`). Every blow and shot that lands on a unit of the runesmith's side, or
  of a side at peace with it, standing on it deals 35% less (`Warded`), after armour and shields, at least 1 hit point:
  splash, a catapult's stone and a lurker's ambush too. Enemies and wild monsters standing on it are not warded, and two
  runes do not add up. 25 mana; each runesmith then waits 50 seconds. It is a rune for a line that has to hold: the
  ironshields on a rune at a gate or round a runesmith in a fight are very hard to bring down. The unit panel says
  "warded by a rune"; the game draws a ring of glowing golden voxels on the ground with the rune cut across it.
- **Shoulder to shoulder** (`dwarf_stubborn`, after the Book of Grudges; the `stubborn` tech effect,
  `Units/CombatSystem.Stubborn.cs`, `StubbornTests`): a dwarf does not run while his kin stand by him. A unit of theirs
  whose morale falls to the breaking point does not rout while at least 2 others of theirs stand within 3 columns of it
  (and 4 levels): kin that are not running themselves, not aboard a ship, and no siege machine or boat (`HoldsFirm`).
  Its morale still falls, so once the line round it is cut down below that, it breaks at once, and so may the few
  left beside it: a dwarf line holds to the last few and then goes all together. The unit panel says "shaken, holding
  firm by their kin". 50 food and 40 stone.
- **Staggering blows** (`dwarf_stagger`, after the Book of Grudges; the `stagger` tech effect,
  `Units/CombatSystem.Stagger.cs`, `StaggerTests`; numbers in the effect in `data/techs.json`): the ironshields learn to
  swing for the knee and the helm. An ironshield's blow that lands on an enemy unit (not stopped by a shield) staggers it
  for 1.5 seconds (`UnitStore.Staggered`): it can neither walk nor strike, and its orders wait. It then shakes it off and
  cannot be staggered again for 6 seconds from the blow (`UnitStore.StaggerFree`), so one hammer swinging every 1.2
  seconds staggers one foe only one blow in five, but a line of ironshields stops a charge where it meets them and holds
  it for the crossbows behind. Machines, ships, heroes and illusions are not staggered. The unit panel says "staggered by
  a hammer blow"; the game draws the staggered unit reeling where it stands. 60 food and 40 stone.
- **Braced crossbows** (`dwarf_brace`, after the Book of Grudges and Archery; the `brace` tech effect,
  `Units/CombatSystem.Brace.cs`, `BraceTests`; numbers in the effect in `data/techs.json`): the crossbowmen carry a forked
  iron brace to set their heavy crossbows on. A crossbowman that has not moved for 2 seconds is braced
  (`UnitStore.Braced`, counted each tick before anyone strikes in `StepBrace`), and his shots, on units and buildings
  alike, deal 50% more (`BraceOf`, used in `AttackOf`): 18 a bolt where it was 12. The first step he takes loses the
  brace, and he must stand the whole 2 seconds again; one aboard a ship, penned, broken and running or subdued is never
  braced. Posted on stonework he never has to move, so a dwarf rampart lined with braced crossbows is murder to come at,
  while crossbowmen caught on the march, or chasing, shoot as before: it rewards picking the ground and waiting. The unit
  panel says "braced". 50 food and 50 wood.
- **Tunnel fighters** (`dwarf_tunnel_fighters`, after the Book of Grudges and Sapping; the `tunnel_fight` tech effect,
  `Units/CombatSystem.TunnelFight.cs`, `TunnelFightTests`; the number in the effect in `data/techs.json`): dwarves are
  born under the mountain and fight best with rock over their heads. Every blow and shot of a unit of theirs standing
  underground (`FightsUnderground`: a solid block somewhere over its head that is not a tree's leaves or trunk, so a
  tunnel, a cave, the deep caves or under stonework) that lands on an enemy unit deals 30% more (`TunnelFightOf`, used
  in `Wound` after Far shot and Mischief): 11 a hammer blow where it was 9. Only where the striker stands counts: a
  crossbowman in a tunnel mouth shooting out into the open gains it, one on the surface shooting down into a pit does
  not. Splash, blows on buildings, machines, carts, ships, units aboard and illusions gain nothing. An enemy coming at a
  dwarf hold through its tunnels meets them where they are strongest, and their own sappers' tunnels come up fighting.
  The unit panel says "fighting in the tunnels". 50 food and 50 stone.
- **Deep-hewn stone** (`dwarf_hewn_stone`, after the Book of Grudges and Masonry; the `hewn_stone` tech effect,
  `Units/CombatSystem.HewnStone.cs`, `HewnStoneTests`; the number in the effect in `data/techs.json`): the masons quarry
  their stone from the mountain's roots. Every hit on a building of theirs deals 25% less (`HewnStone`, in
  `HitBuildingFrom` after a curse): blows, shots, blasts and kegs, a tree felled on it, fire and lightning, on walls,
  gates, towers, halls and houses alike, finished or still being built. A hit always deals at least 1, and a hit of 1
  deals 1, so it never makes a building stand for ever; a cursed dwarf building takes the curse's 50% more first, then
  a quarter off that. Rams and catapults take about a third as long again to bring a dwarf hold down. Their own blows on
  other players' buildings are not softened. The building panel says "Deep-hewn stone"; the tech tree shows courses of
  dark hewn blocks with a golden rune. Computer players research it after Tunnel fighters. 40 food and 60 stone.
- **Giant-slayers** (`dwarf_giant_slayers`, after the Book of Grudges; the `giant_slayer` tech effect with an `hp` and a
  `percent`, `Units/CombatSystem.GiantSlayer.cs`, `GiantSlayerTests`; the numbers in the effect in `data/techs.json`):
  every dwarf child is taught where a big thing's knees are. Every blow and shot of a unit of theirs that lands on an
  enemy unit whose kind has **150 hit points or more** deals **50% more** (`GiantSlayerOf`, used in `Wound` after Run
  them down): 13 a hammer blow where it was 9. The giants are the kind's own hit points, not what it has left: horselords
  and marshals, master ninjas, treants, trolls, ogres and giant riders, and the great beasts of the lairs (stone giants,
  wyrms, bog horrors, giant crabs, blight brutes); knights, lancers, riders and the rest of the line are fought as ever.
  Siege machines and ships are not giants, however many hit points they have, and machines, ships and illusions of
  theirs gain nothing; splash, a hit a shield stops and blows on buildings are as ever. A line of ironshields does not
  cut through a crowd any faster, but what stands head and shoulders over the crowd falls. The unit panel of an enemy
  giant says "a giant to your axes"; `print` counts
  `giant_slayer_hits`; the tech tree shows a giant's skull over a dwarf axe. Computer players research it after
  Deep-hewn stone. 50 food and 50 wood. The numbers are first guesses for playtesting.
- **Avenge the fallen** (`dwarf_vengeance`, after the Book of Grudges; the `vengeance` tech effect with a `radius`, a
  `percent` and `seconds`, `Units/CombatSystem.Vengeance.cs`, `VengeanceTests`; the numbers in the effect in
  `data/techs.json`): a dwarf who sees his kin cut down does not mourn until the fight is over. When a unit of theirs
  falls (not a machine, cart or ship, not an illusion, not aboard), every unit of theirs still standing within **6
  columns** of where it fell (and 4 levels up or down), and also no machine, cart or ship, swears vengeance: for **10
  seconds** it strikes **25% harder**, blows and shots, on units and buildings alike (`VengeanceOf`, used in
  `AttackOf`; `UnitStore.Avenging`/`AvengeMore`, cooling in `StepVengeance`; sworn in `Avenge`, from `Resolve`).
  Another death starts the time again; two do not add up, the stronger holds. Allies' units and other players gain
  nothing. A line that loses its front rank fights on harder for it; a dwarf alone has nobody near to avenge him. The
  unit panel says "avenging the fallen"; `print` counts `avenging`, `avengings` and `vengeful_blows`; the tech tree
  shows a dwarf axe raised over a fallen horned helm. Computer players research it after Giant-slayers. 50 food and 10
  iron. The numbers are first guesses for playtesting.
- **Bring down the roof** (`dwarf_cave_in`, after the Book of Grudges and Sapping; the `cave_in` tech effect for their
  sappers, `caveIn` in `data/roles.json`, `CaveInCommand`, `Units/CombatSystem.CaveIn.cs`, `CaveInTests`): every dwarf
  hold is dug with the means of its own ruin built in. A sapper of theirs picks a spot in a tunnel or cave up to **8
  columns** off and more than 2 from where it stands (Shift+N or the Bring down the roof button, then click), and knocks
  the props out: the floor is found at the sapper's own level (give or take 2), and in every column within **2 columns**
  of the spot where that floor is open and natural rock or earth (not a building, a tree, ice or bedrock) hangs over it
  no more than **4 levels** up, the **2 blocks** of it from the roof up come down (`CanCaveIn`, `PhysicsSystem.Release`).
  They fall as any falling ground does: whoever they land on is crushed (30 a piece), and the way is choked with rubble
  that has to be dug out again. A high cave roof stays up, and in the open there is nothing to bring down. The sapper
  then waits **60 seconds** (`UnitStore.CaveWait`). It is the answer to enemy sappers tunnelling in under a dwarf hold,
  to burrowers coming up from below, to a war band caught in a cave; it is also a way to shut a tunnel behind you. The
  tool hint says why a spot will not do (too far, the sapper under it, no roof low enough); `print` counts
  `roofs_brought`; the tech tree shows rocks falling from a cracked roof onto a helm. Computer players research it
  after Avenge the fallen, and at every level their ready sappers bring a roof down on 2 or more rival units they see
  underground within range, never where it would come down on a unit of their own or an ally's (`AI/AiPlayer.CaveIn.cs`,
  `CaveInLeast`). 50 food and 60 wood. The numbers are first guesses for playtesting.
- **Their final tech** is the Mountain King's oath (after the Book of Grudges, Masonry and Smelting), which opens their
  great work, the **Mountain King's hall** (see [Ascendancy and great works](#ascendancy-and-great-works)). With their
  soldiers the Dwarves hack the dusk tree down, as the Orcs do (see [The dusk tree](#the-dusk-tree)).

Computer players play the Dwarves as a balanced faction. They leave out Horse breeding (the ironshield stands in for the
rider) and any other tech of everyone's that opens nothing they can use (`AiPlayer.Brood.cs`, `HasNoUse`), and they wall their town with stonework (the wall tool's building,
`AiPlayer.FirstBuilding`), post crossbowmen on it, research the Book of Grudges, then Shoulder to shoulder, Staggering blows, Braced crossbows, Tunnel fighters, Deep-hewn stone, Giant-slayers, Avenge the fallen, Bring down the roof and Runes of warding, after their other techs, and with fog of
war on they see the units that bear them a grudge. At every level their ready runesmiths with the mana carve a rune of
warding under their own soldiers in a fight within range, on the spot that wards the most of them, if at least 3
(`AI/AiPlayer.Wards.cs`, `WardLeast`); soldiers already warded are not counted. Their ready sappers bring a roof down on 2 or more rival units they see underground, never on their own (`AI/AiPlayer.CaveIn.cs`).

## The Reptilians

The Reptilians are the sixth faction, the design doc's swamp brood: lizardfolk who regenerate, are at home in the water,
and flood the ground on purpose, but grow sluggish in the cold (`ReptiliansTests`; `CombatSystem.Swamp.cs`).

- **Their own units** (`"replaces"` in `data/factions.json`): the barracks trains **scale guards** instead of spearmen
  and riders (the brood rides no horses), **blowpipers** instead of archers, and **marsh shamans** instead of mages.
  Sappers, healers, workers and the rest are everyone's. They start with as many units as anyone, their own in place of
  those they replace, so four scale guards where the others have two spearmen and two riders.
  - The **scale guard** (line infantry, 85 hit points, speed 4, 9 slashing damage every 1.1 seconds, thick scales on
    head and torso) is a little sturdier and dearer than a spearman (45 food, 20 wood).
  - The **blowpiper** (ranged, 40 hit points, 5 damage a second at 8 blocks) shoots a block shorter than an archer and
    lighter but more often, and every dart is venomed: 1 more a second for 6 seconds (`poison`). 30 food and 30 wood;
    needs Archery.
  - The **marsh shaman** (caster, 45 hit points) spits swamp bile (8 crushing damage at 8 blocks, splashing) and casts
    Flood (see [Terrain magic](#terrain-magic)), and no other spell. 50 food and 20 wood; needs Basic magic.
- **Regeneration** (`regen` in `data/units.json`): all three heal 1% of their hit points a second even in a fight, as
  ogres do, and twice that with their feet in water (`CombatSystem.SwampRegen`). Out of the fight they heal at that rate
  or the usual one, whichever is faster.
- **Amphibious** (`"amphibious"`, `UnitDef.Amphibious`): they wade water a block deep at their full pace, where everyone
  else goes at 70% (see Wading under [Moving](#moving)), and wet weather's mud does not slow them. One lying in the water
  with nothing to fight is hidden, as a bog horror in its pool (`CombatSystem.Lurking`): with fog of war on, its enemies
  see it only within 3 columns of one of their units, and their soldiers do not go after it from further off. It lies in
  wait: it goes after no enemy further off than that either (an order to attack still sends it), so a pool of them
  springs on whoever walks into it. The game draws it sunk to its shoulders. Deep water is still too deep for them.
- **Cold-blooded** (`"coldBlooded"`, `UnitDef.ColdBlooded`, `Conditions.Cold`): at night (not at dawn or dusk) and up in
  the hills at any hour, they walk at 75% of their pace, strike for 75% of their damage and do not regenerate
  (`CombatSystem.Chilled`, `ColdPercent`). With day and night off it is never night, but the hills are still cold.
- **Lurkers' strike** (`reptile_lurkers`, an `ambush` tech effect with a `percent`): once researched, a unit of theirs
  lying in wait in the water (`CombatSystem.LyingInWait`) deals twice the damage with its first blow coming up out of it
  at someone (`SpringLurker`), as a bog horror's ambush. A pool their shamans flood across an enemy's way is a trap.
- **Raptor pens** (`reptile_raptors`, 50 food and 40 wood) breaks the swamp's raptors to the saddle and gives the brood
  the cavalry it otherwise lacks (`RaptorTests`): the barracks trains **raptor riders** (cavalry, 95 hit points, speed
  8, 10 slashing damage a second, 55 food and 30 wood), as fast as a rider, amphibious, regenerating and cold-blooded
  like the rest of the brood. A raptor's bite hobbles (`"hobble": { "pace": 50, "time": 2 }`, `UnitDef.Hobble`,
  `CombatSystem.Hobble` in `CombatSystem.Webs.cs`): every blow of its that lands makes the bitten walk at half its pace
  for 2 seconds, a fresh bite starting the time again, so a worker, a caravan, an archer or a broken unit it runs down
  cannot get away. It is a bite, not a web: silk knives do not help, a webbed unit bitten walks slower still, and ships,
  machines and other raptors are not hobbled. The unit panel says "hobbled (Ns)".
- **Basking stones** (`reptile_basking`, 40 stone and 40 wood) keeps the sun's warmth in stone (`BaskingTests`;
  `CombatSystem.Warmed` in `CombatSystem.Swamp.cs`): workers lay **basking stones** (2 by 2, 20 stone and 10 wood, the
  Reptilians' own), a ring of flat stones round a fire pit that lights the ground 6 columns round from dusk to dawn as a
  campfire does. Cold-blooded units of the stones' owner within 8 columns of the middle of finished stones (`"warmth"`
  in `data/buildings.json`, `BuildingDef.Warmth`; measured across the ground only, so a camp on a hilltop is warm
  however high it stands) are never chilled: at night and up in the hills they walk, strike and regenerate at full
  strength. The stones keep their heat through a storm, though its flame goes out. A rival's stones, or stones still
  being laid, warm no one. The unit panel says "sluggish in the cold" for a chilled unit and "warmed by basking stones"
  for one the stones keep warm.
- **Death roll** (`reptile_death_roll`, 50 food and 40 wood, 40 seconds, needs Lurkers' strike; a `death_roll` tech
  effect with a `percent`) teaches the brood the crocodile's grip (`DeathRollTests`; `CombatSystem.DeathRoll.cs`): a
  melee blow of one of their units standing with its feet in the water, landing on an enemy unit in the water too who
  is not amphibious, seizes it and rolls it under, and deals half as much again (`percent`: 50, `RollOf`, `Rolled`).
  Shots and splash do not roll, nor do machines, ships, illusions or anyone aboard a ship; another amphibious unit (a
  rival brood's) is at home in the water and is not rolled. It is worked out from where the two stand as the blow lands,
  and adds to every other bonus, Lurkers' strike's first blow among them. So the brood fights best at a ford, in a
  swamp's pools or in a pool its shamans flood under the enemy's feet. The unit panel says "death roll, +50% in the
  water" for a unit of theirs ready to roll. Computer players research it after Basking stones. The numbers are first
  guesses for playtesting.
- **Blood in the water** (`reptile_blood_scent`, 50 food and 40 wood, 40 seconds, needs Lurkers' strike; a `blood_scent`
  tech effect with a `radius`) teaches the brood to taste blood in the water from far off (`BloodScentTests`;
  `CombatSystem.Scent.cs`): an enemy unit with a bleeding wound (see Bleeding under [Combat](#combat)) within **16
  columns** of a unit of theirs standing with its feet in the water (any unit, not aboard a ship) is **scented**. With
  fog of war on they see it wherever it is within that, through the fog and even lying hidden (a rival brood in the
  water, Clan Kage standing still, Elves veiled by the trees; a cloud of smoke still hides it). And their units lying in
  wait in the water go after a scented enemy as far as they can see, not only once it comes within 3 columns, so a wounded
  enemy fleeing past a pool is run down. It is worked out each tick (`StepScent`, `Scents`) and ends as soon as the
  wound stops bleeding or no unit of theirs in the water is near. Wild monsters that bleed are scented too. The unit
  panel says "blood in the water: scented" on an enemy you scent. Computer players research it after Death roll. The
  numbers are first guesses for playtesting.
- **Shed tail** (`reptile_shed_tail`, 50 food and 50 wood, 40 seconds, needs Lurkers' strike; a `shed_tail` tech
  effect with `seconds`, `pace` and `every`) teaches the brood the lizard's oldest trick (`ShedTailTests`;
  `CombatSystem.ShedTail.cs`): a blow or shot that would kill one of their amphibious units (scale guards, blowpipers,
  marsh shamans, raptor riders; not workers, sappers or healers, who are everyone's) takes only its tail, if its tail
  has grown. The blow deals nothing, sets nothing bleeding and carries no venom, web, hobble or stagger with it, and the unit
  darts off at **150%** of its pace for **4 seconds** (`Dashing`, `DashOf`), on whatever order it has, so the player
  can pull it back into the water to regenerate. Its tail grows back **60 seconds** later (`TailWait`); until then the
  next killing blow kills. It is worked out blow by blow against what the moment's earlier blows have already taken, so
  two blows landing together still kill, and a blast's splash, bleeding, poison and the rest are no blow and kill as
  ever. Machines, ships and illusions shed no tails. The tail is seen to be torn off and thrashes about on the ground
  while its owner makes off with a stump, which grows back with it. The unit panel says "shed its tail, darting off", then "tail
  growing back (Ns)". Computer players research it after Blood in the water. The numbers are first guesses for
  playtesting.
- **Numbing venom** (`reptile_numbing`, 40 food and 60 wood, 40 seconds, needs Lurkers' strike and Archery; a `numbing`
  tech effect with a `pace`) brews the swamp's darkest venom for the blowpipers' darts (`NumbingTests`;
  `CombatSystem.Webs.cs`): an enemy unit their units poison walks at **70%** of its pace for as long as the poison lasts
  (`UnitStore.NumbPace`, `IsNumbed`), a fresh dart starting the time again. When the poison runs out, or a healer draws it
  out, the numbness goes with it. Only those who can be poisoned are numbed (not machines, ships or units whose own
  bite poisons); a giant spider's poison landing on a numbed unit leaves it numbed while it lasts. It adds to a raptor's
  hobble, a web and the rest, so a blowpiper screen in front of raptor riders runs a fleeing enemy down. The unit panel
  says "numbed by venom". Computer players research it after Shed tail. The number is a first guess for playtesting.
- **Sun-warmed blood** (`reptile_sun_warmed`, 50 food and 30 stone, 40 seconds, needs Basking stones; a `sun_warmed`
  tech effect with a `percent`) teaches the brood to drink in the sun as a lizard on a hot rock does (`SunWarmedTests`;
  `CombatSystem.SunWarmed.cs`): a cold-blooded unit of theirs (scale guards, blowpipers, marsh shamans, raptor riders)
  standing **in the daylight** strikes **20%** harder, its blows and shots on units and buildings alike (`SunWarmedOf`,
  used in `AttackOf`). In the daylight means by day (not at dawn or dusk), with nothing solid over its head, not in the
  shadowed wilds' gloom or a pall of darkness and not aboard a ship (`InTheSun`). A chilled unit is not warmed: up in the
  hills it is cold even at noon, unless its side's basking stones keep it warm, and then the sun warms it too. With day
  and night off there is no daylight and it changes nothing. Machines, carts, illusions and workers (everyone's, not
  cold-blooded) gain nothing. It is the other side of being cold-blooded: the brood is slow by night and fierce at noon.
  The unit panel says "warmed by the sun". Computer players research it after Numbing venom. The number is a first
  guess for playtesting.
- **Low in the water** (`reptile_low_water`, 50 food and 40 wood, 40 seconds, needs Lurkers' strike; a `low_water` tech
  effect with a `percent`) teaches the brood to fight as the crocodile lies, eyes and snout above the water
  (`LowWaterTests`; `CombatSystem.LowWater.cs`): a hit of a ranged unit (an arrow, a dart, a crossbow bolt, a caster's
  bolt, a catapult's stone and its splash) that lands on an amphibious unit of theirs (scale guards, blowpipers, marsh
  shamans, raptor riders) standing with its feet in the water deals **40%** less, after armour, shields, runes and bark
  (`LowWaterOf`, `LowInWater`); a hit always deals at least 1. Melee blows land as ever, and on dry ground the brood is
  as easy to hit as anyone. Workers, sappers and healers (everyone's, not amphibious), machines, ships, illusions and
  anyone aboard a ship gain nothing. It is worked out from where the struck unit stands as the hit lands. With Death
  roll it makes a ford or a flooded field the brood's ground: archers and catapults waste their volleys, and whoever
  wades in to fight is rolled under. The unit panel says "low in the water". Computer players research it after
  Sun-warmed blood. The number is a first guess for playtesting.
- **Swift swimmers** (`reptile_swift_swimmers`, 60 food and 30 wood, 40 seconds, needs Lurkers' strike; a `swim` tech
  effect with a `percent`) teaches the brood to swim as the crocodile does, legs folded and the tail doing the work
  (`SwimTests`; `CombatSystem.Swim.cs`): an amphibious unit of theirs (scale guards, blowpipers, marsh shamans, raptor
  riders) moving with its feet in the water goes **33%** faster than on land (`SwimOf`, `Swimming`, used in
  `UnitMovement.Steer`). Everyone else wades at 70% of their pace, so in a river, a ford or a flooded field the brood
  is now almost twice as fast as whoever follows it in. On dry ground it walks as ever. Workers, sappers and healers
  (everyone's, not amphibious), machines, carts, ships, illusions and anyone aboard a ship gain nothing. It is worked
  out from where the unit stands each tick. With Flood the marsh shamans can lay the brood's road themselves. The unit
  panel says "swimming" while it moves. Computer players research it after Low in the water. The number is a first
  guess for playtesting.
- **Torpor** (`reptile_torpor`, 50 food and 40 stone, 40 seconds, needs Lurkers' strike; a `torpor` tech effect with a
  `percent`) teaches the brood to sink into the cold as a lizard does under a winter stone (`TorporTests`;
  `CombatSystem.Torpor.cs`): a cold-blooded unit of theirs (scale guards, blowpipers, marsh shamans, raptor riders) that
  is **chilled**, by night or up in the hills and not by their basking stones (`Chilled`), takes **25%** less from every
  blow and shot, after armour, shields, runes, bark and hides (`TorporOf`); a hit always deals at least 1. It is still
  as slow and weak in the cold as ever: the cold makes the brood hard to kill, not dangerous. Workers, sappers and
  healers (everyone's, not cold-blooded), machines, ships and illusions gain nothing. It is worked out from where the
  struck unit stands as the hit lands. It is the other choice to basking stones: a warmed camp fights at full
  strength, a torpid one holds out. There is no unit panel note, so the panel keeps its width; `print` counts
  `torpid`, `torpor_hits` and `torpor_turned`. Computer players research it after Swift swimmers. The number is a
  first guess for playtesting.
- **The swamp king** (`swamp_king`, heavy infantry, a hero: one of a kind, never breaks; `SwampKingTests`) is the brood's
  oldest bull, a head taller than any scale guard and crowned in bone. The barracks trains him once they have Lurkers'
  strike (100 food, 40 wood and 10 iron, 30 seconds): 210 hit points, speed 4.5, 15 crushing damage every 1.2 seconds at
  1.75 blocks, armour 2 on the head, 3 on the torso and 1 on the arms; he regenerates, is amphibious and cold-blooded
  like the rest of the brood. He **carries the swamp with him** (`"mire": 100`, `UnitDef.Mire`, `CombatSystem.MireOf`,
  used in `SwampRegen`): their amphibious units within his rally range of **10 blocks** (himself too) regenerate as if
  they stood in the water, twice as fast; standing in the water as well gives no more (the better of the two counts),
  and the cold still stops it. He also steadies them (`steady` 30). His skills (`data/heroskills.json`): at level 2
  *Swallow whole* (finisher, 25%) or *Tail sweep* (strikes: the 3 nearest at 40%); at 3 *Blood in the jaws* (lifesteal
  35%) or *Bellow* (warcry: 20 morale within 10 blocks); at 4 *Shed the old skin* (second wind under 25%: half his hit
  points back, once every 90 seconds) or *King of the marsh* (aura: 4 blocks further, half as strong again). Computer
  players train him as soon as they can (see below). The numbers are first guesses for playtesting.
- **Their final tech** is the Brood Mother's call (after Lurkers' strike, Basic magic and Smelting), which opens their
  great work, the **Brood Mother's mound**, a mound of reed thatch (see
  [Ascendancy and great works](#ascendancy-and-great-works)). With their soldiers the Reptilians hack the dusk tree
  down, as the Orcs do (see [The dusk tree](#the-dusk-tree)).

Computer players play the Reptilians as a waves faction and research Lurkers' strike right after Archery, then Raptor
pens and Basking stones after their other techs. They leave out what does nothing for them in the match
(`AiPlayer.Brood.cs`, `BroodHasNoUse`): Horse breeding (they ride no horses), Sun-warmed blood with day and night off,
and Basking stones while their soldiers are never cold at home. As soon as they have Lurkers' strike, a barracks and the
goods, they train their swamp king before anything else there, and again after he falls (`AiPlayer.Honour.cs`, as Clan
Kage's master ninja); once they have the pens their barracks train raptor riders as any cavalry. From Easy
up, once they have Basking stones and a finished barracks, and their soldiers would ever be cold at home (day and night
are on, or the town hall stands in the hills), they lay basking stones whose warmth takes in their town hall, then,
while they have twice the price in hand, a second lot by their barracks if the first does not reach it
(`AiPlayer.Basking.cs`, `MostBasking`); Hard lays them out like the rest of its town, only while the town is calm. From
Normal up their marsh shamans cast Flood in the fighting (`AiPlayer.Floods.cs`): under the enemy soldiers near them
who are not amphibious, along the line (across or along, through one of them) that catches the most, if it catches
at least 2 (`FloodLeast`), with as many ready shamans in range as the mana pays for (up to 3). They flood no line
with anyone on it who is not amphibious and not their rival, so none of their own workers or allies is slowed. All
numbers are first guesses to be tuned in playtests.

## Clan Kage

Clan Kage is the seventh faction, the design doc's ratfolk ninja clan: scouts and assassins who vanish while they stand
still and strike from hiding, at home in the dark and weaker in bright daylight (`KageTests`; `CombatSystem.Shadows.cs`).

- **Their own units** (`"replaces"` in `data/factions.json`): the barracks trains **kunoichi** instead of spearmen,
  **shinobi** instead of riders (the clan rides no horses), **shuriken throwers** instead of archers and **shadow
  casters** instead of mages. Sappers, healers, workers and the rest are everyone's. They start with as many units as
  anyone, their own in place of those they replace.
  - The **kunoichi** (line infantry, 70 hit points, speed 5, 9 slashing damage every 0.8 seconds) is an **assassin**
    (`"assassin"`, `UnitDef.Assassin`): her blows deal workers, casters and heroes twice as much
    (`CombatSystem.Marked`). She hides while she stands still. 40 food and 20 wood.
  - The **shinobi** (cavalry, 90 hit points, speed 7, 9 damage a second, sight 13) is a quick scout who sees further
    than anyone's rider, lighter and cheaper than one, and hides while he stands still, so he can watch a road unseen
    (told to hold his ground, he stays put). 40 food and 15 wood.
  - The **shuriken thrower** (ranged, 45 hit points, speed 5, 4 piercing damage every 0.6 seconds at 6 blocks) throws
    two thirds as far as an archer but quickly, and runs faster, to hit and fade. 30 food and 25 wood; needs Archery.
  - The **shadow caster** (caster, 45 hit points) hurls bolts of shadow (9 crushing damage at 8 blocks) that curse
    whoever they strike with dread: each that lands takes 8 morale, as a hornet's sting (`fear`). No terrain magic.
    50 food and 20 wood; needs Basic magic.
- **The hidden shrine** (`"wellspring"` in `data/factions.json`, `FactionDef.Wellspring`, `EconomySystem.StepWellspring`,
  as the Fey's; `EarlyFactionTests`): a trait of theirs from the start. A shrine to the shadow hidden under every
  finished town hall of theirs gives them **1 mana every 4 seconds** (15 a minute), a quarter of a crystal shrine, so
  their shadow casters have a step, a pall or a curse now and then before any crystal comes home. A shrine still gives
  far more.
- **Hiding** (`"camouflage"`, `UnitDef.Camouflage`): a shinobi or kunoichi standing still (no order to go anywhere, no
  job, nothing to fight, no attack, attack-move, patrol or guard order, not running, not aboard a ship) is hidden, as a
  Reptilian lying in the water (`CombatSystem.Hiding`, `Lurking`): with fog of war on, its enemies see it only within 3
  columns of one of their units, and their soldiers do not go after it from further off. Unlike a Reptilian in the water
  it does not lie in wait: it goes after the enemies it sees as any soldier does, and shows as it moves; told to hold its
  ground it stays put and hidden. Walking, it shows. The game draws it crouched, and its panel says "hidden".
- **Shadowborn** (`"shadowborn"`, `UnitDef.Shadowborn`, `CombatSystem.ShadowPercent`): all four strike for 80% of their
  damage out in the daylight (by day under the open sky, `Conditions.InDaylight`; not at dawn, dusk or night, nor
  underground) and for 125% in the shadowed wilds at any hour. With day and night off it is never day.
- **Strike from the shadows** (`kage_shadow_strike`, the `ambush` tech effect with a `percent` the Reptilians'
  Lurkers' strike has): once researched, a unit of theirs hiding deals twice the damage with its first blow out of
  hiding (`CombatSystem.LyingInWait`, `SpringLurker`). A kunoichi left by a road is a trap for the first worker or
  caster to pass.
- **Smoke bombs** (`kage_smoke_bombs`, the `smoke_bombs` tech effect, `CombatSystem.Smoke.cs`; numbers in `smoke` in
  `data/roles.json`): their kunoichi, shinobi and shuriken throwers carry smoke bombs (`SmokeCommand`, Ctrl+B or the
  Smoke bomb button). A ready thrower throws one at its feet: a cloud hangs there for 8 seconds, 3 columns round and 2
  levels up and down (`CombatSystem.InSmoke`, `Clouds`). Of those selected, one standing in a cloud of its side thrown
  that same moment keeps its bomb, so a group standing together throws one. Anyone in a cloud, of any side:
  - is not seen through the fog of war by its enemies, even from close by (`VisionSystem.SeesUnit`);
  - is not fought unit to unit: nobody picks it, keeps it or answers it as a target, and an order to attack it is lost
    in the smoke (`CombatSystem.Veiled`, in `FindTarget` and `Nearest`);
  - fights no unit itself, so it can be walked out of a losing fight. Buildings are fought as ever, and wounds bleed.
  The thrower then waits 45 seconds (from the throw) before the next (`UnitStore.SmokeWait`). Throwing it can be running
  away, but not beaten, aboard a ship or in a pen. The game draws the cloud as grey voxel puffs (`SmokeRenderer.cs`),
  and a unit's panel says "in smoke".
- **Caltrops** (`kage_caltrops`, after Smoke bombs; the `caltrops` tech effect, `Units/CombatSystem.Caltrops.cs`,
  `CaltropTests`; numbers in `caltrops` in `data/roles.json`): their kunoichi, shinobi and shuriken throwers carry
  pouches of iron spikes (`CaltropsCommand`, Ctrl+F or the Caltrops button). A ready scatterer scatters them at its feet
  without stopping, so it can do it on the run: they lie there for 60 seconds, 2 columns round and a level up and down
  (`CombatSystem.Caltrops`). Of those selected, one standing on caltrops of its side scattered that same moment keeps
  its own, so a group standing together scatters one patch. Every second (spread over units by id), each unit hostile to
  the scatterer's side standing on them that treads the ground (not a ship, machine or illusion, nor anyone aboard a
  ship) is **cut** (`CombatSystem.Spiked`, `StepCaltrops`):
  - it loses 3 hit points, whatever its armour, landing with the tick's hits as poison does; it can kill, and the kill
    is the scatterer's;
  - it is **hobbled** for 4 seconds from the cut, walking at half its pace, as a raptor's bite hobbles
    (`UnitStore.Hobbled`, `HobblePace`), so whoever chases a scatterer over its caltrops falls behind.

  The clan and its allies walk over them unharmed, and with fog of war on their enemies **do not see them**
  (`CombatSystem.SeesCaltrops`): the game draws a patch as little grey iron spikes strewn over the ground it covers
  (`SmokeRenderer.cs`) only for its side and its allies, and wherever you can see with fog of war off. A cut unit's
  panel says "on caltrops: cut and limping", then "hobbled". The scatterer then waits 40 seconds (from the scattering)
  before the next (`UnitStore.CaltropWait`). Scattering them can be running away, but not beaten, aboard a ship or in
  a pen. Computer players at every level have each ready scatterer of theirs with a rival hand-to-hand fighter it sees
  within 5 columns (not a shooter, machine, ship or worker) scatter its caltrops (`AI/AiPlayer.Caltrops.cs`,
  `CaltropClose`), so a hurt unit slipping home in its smoke leaves spikes behind it too, and research it after Blinding
  dark. Every number is a first guess to be tuned in playtests.
- **Shadow step** (`kage_shadow_step`, after Basic magic; the `shadow_step` tech effect, `CombatSystem.ShadowStep.cs`;
  numbers in `shadowStep` in `data/roles.json`): their shadow casters step units through the shadows across the map, as
  the design doc has it (`ShadowStepCommand`, Ctrl+H or the Shadow step button, then click the spot). The first ready
  caster among those selected takes itself and the selected units standing within 5 columns of it (up to 8 in all, the
  nearest first; no ships or siege engines) to a spot up to 80 columns off that their side has seen. They come out of
  the shadows there at once, within 3 columns of it, each on a standing spot of its own where there are enough, with no
  orders. Both where the caster stands and the spot must be **in shadow** (`CombatSystem.Shadowed`): out of the daylight
  (at dawn, dusk or night, underground, under trees or a roof; `Conditions.InDaylight`) or in the shadowed wilds at any
  hour. The spot needs ground to stand on: not water, a building or a hazard. A step costs 30 mana, and the caster then
  waits 90 seconds (`UnitStore.StepWait`); beaten, running away, aboard a ship or in a pen it cannot step. The game draws
  a swirl of dark violet smoke where they went in and where they came out (`SmokeRenderer.cs`), and while you pick the
  spot the hint says why a spot will not do.
- **Saboteurs** (`kage_saboteurs`, after Strike from the shadows; the `sabotage` tech effect,
  `Economy/EconomySystem.Sabotage.cs`; numbers in `sabotage` in `data/roles.json`): their kunoichi and shinobi slip into
  enemy buildings to wreck their works (`SabotageCommand`, Ctrl+N or the Sabotage button, then click the building). The
  ready saboteurs among those selected walk to it (`UnitJob.Sabotage`) and work there 6 seconds while no soldier of its
  owner's stands within 3 columns of it (workers, caravans and carts do not stop them; `EconomySystem.Watched`). Then the
  building is **sabotaged** (`Building.Sabotaged`, `EconomySystem.Stalled`): for 45 seconds it does no work (no training,
  upgrading, smelting, channelling, making or yield, and research stalls while it is its owner's town hall), and a
  quarter of each good in it spoils. Any finished building of a rival's can be sabotaged but walls, gates, towers,
  bridges and totems, and one lying wrecked cannot be again until it works. Each saboteur then waits 60 seconds
  (`UnitStore.SabotageWait`). A saboteur that is hit drops the work and fights, as a raider does; beaten, running away,
  aboard a ship or in a pen it cannot sabotage. A building's panel says how far a sabotage has got and how long it lies
  wrecked.
- **Cut roads** (`kage_cut_roads`, after Saboteurs; the `cut_roads` tech effect, `Economy/EconomySystem.CutRoads.cs`,
  `CutRoadTests`; numbers in `cutRoads` in `data/roles.json`): the design doc's saboteurs who "cut supply roads". Their
  kunoichi and shinobi tear up roads (`CutRoadCommand`, Ctrl+D or the Cut road button, then click a road; a click a
  column off one takes the nearest road beside it). The ready cutters among those selected walk onto the road column
  (`UnitJob.CutRoad`) and work 5 seconds there while no soldier hostile to them (not a wild one) stands within 3
  columns (`EconomySystem.CutWatched`; workers, caravans and carts do not stop them). Then every road block within 2
  columns of that column (a 5 by 5 square, up to 3 levels above or below it) is torn up into **stone rubble**: units
  walk over it at half pace instead of twice it, as over any rubble, and a road cannot be laid there again until workers
  clear it (for its stone). Anyone's road can be cut, the clan's own too. Each cutter then waits 30 seconds
  (`UnitStore.CutWait`). A cutter that is hit drops the work and fights, as a saboteur does; beaten, running away, aboard
  a ship or in a pen it cannot cut. While you pick the spot the hint says how many blocks of road a cut there tears up.
  Computer players from Easy up have a wave out against a rival with a ready cutter in it that is not fighting send that
  one to cut a road it sees within 16 columns of it that lies within 12 columns of a rival building it knows of and
  further than that from any of its own, where a cut tears up at least 3 road blocks and no rival soldier it sees stands
  within 5 columns: where a cut tears up the most, then the nearest (`AI/AiPlayer.CutRoads.cs`). The wave's orders leave
  it alone until the cut is done or 30 seconds pass; one cutter is out at a time. They research it after Curse of ruin.
  Every number is a first guess to be tuned in playtests.
- **Night runners** (`kage_night_runners`, after Strike from the shadows, 40 food and 40 wood, 40 seconds; a
  `night_run` tech effect with `percent`, `Units/CombatSystem.NightRun.cs`, `NightRunTests`): the clan runs the dark as
  rats run a sewer. Once researched, a unit of theirs (all of theirs are shadowborn; not machines, carts or ships) that
  stands **out of the daylight** moves **a third faster** (`percent`: 33): by night, at dawn or dusk, underground
  (anything solid over it), in the shadowed wilds, or in a pall of their Blinding dark (`CombatSystem.OutOfDaylight`).
  It is worked out where the unit stands each tick and stacks with roads and the rest. With day and night off it is
  never night, so only the underground, the wilds and the dark count. A raid by night gets in and home again before
  the sun is up; the same army walks at its own pace by day. The unit panel says "running in the dark" for a moving
  unit that has it. Computer players research it after Cut roads. The number is a first guess for playtesting.
- **Shadow dance** (`kage_shadow_dance`, after Night runners, 50 food and 40 wood, 40 seconds; a `shadow_dance` tech
  effect with `percent`, `Units/CombatSystem.ShadowDance.cs`, `ShadowDanceTests`): out of the sun, a rat is hard to pin
  down. Once researched, a blow or shot on a unit of theirs with **camouflage** (a shinobi, kunoichi or master ninja; not
  an illusion, nor aboard a ship) while it stands **out of the daylight** (by night, at dawn or dusk, underground, in the
  shadowed wilds or in a pall of their Blinding dark, as for Night runners: `CombatSystem.OutOfDaylight`) **misses one
  time in four** (`percent`: 25; `CombatSystem.ShadowDanceOf`, `DancesAside`, from `Wound`): it lands nothing, so no
  wound, no bleeding and none of what the blow carries (poison, plague, staggering and the rest). The roll comes from the
  match seed, the tick and the two units, as a shield's block does. A blast's splash still catches them, a shot that
  already misses in the dark misses as ever, and by day in the open they are struck as ever. It works whether the unit
  hides, walks or fights. The unit panel says "dancing in the shadows" for a unit that has it. Computer players research
  it after Watchers in the dark. The number is a first guess for playtesting.
- **Lick their wounds** (`kage_lick_wounds`, after Strike from the shadows, 50 food and 30 wood, 40 seconds; a
  `lick_wounds` tech effect with `percent`, `Units/CombatSystem.LickWounds.cs`, `LickWoundsTests`): a rat that gets away
  lives to bite again. Once researched, a unit of theirs that is **hiding** (see Hiding above: a shinobi, kunoichi or
  master ninja standing still with nothing to fight; not a machine, ship or illusion, nor aboard a ship) gets back **2%
  of its most hit points every second** (`percent`), **at once**: it does not wait out the 10 seconds after a fight that
  healing on its own needs, and heals as fast as at home wherever it hides (`CombatSystem.LickOf`, a regeneration rate in
  `StepRecovery`: the higher of it and any other counts). A unit that walks, works, fights or is told to attack, patrol
  or guard is not hiding, so it does not heal this way. A kunoichi hurt in an ambush slips back to the roadside and is
  whole again in under a minute for the next. The unit panel says "licking its wounds" for a hurt unit that has it.
  Computer players research it after Night runners. The number is a first guess for playtesting.
- **Lone blade** (`kage_lone_blade`, after Strike from the shadows, 50 food and 40 wood, 40 seconds; a `lone_blade`
  tech effect with `radius` and `percent`, `Units/CombatSystem.LoneBlade.cs`, `LoneBladeTests`): the clan's blades are
  taught to work alone. Once researched, a unit of theirs with **no other unit of theirs within 5 columns** (`radius`;
  and 4 levels up or down; units running, aboard a ship, siege machines and boats do not count as company, enemies
  never do) strikes **30% harder** (`percent`): blows and shots, on units and buildings alike (`CombatSystem.LoneBladeOf`,
  used in `AttackOf`; worked out each tick before anyone strikes, in `StepLoneBlade`). Machines, carts and ships gain
  nothing, nor illusions or units aboard a ship. A kunoichi sent out on her own to pick off workers and scouts cuts
  them down faster; the same kunoichi in a crowd of rats strikes as ever. The unit panel says "a lone blade" for a
  unit that has it. Computer players research it after Lick their wounds. The numbers are first guesses for
  playtesting.
- **Watchers in the dark** (`kage_watchers`, after Strike from the shadows, 40 food and 40 wood, 35 seconds; a
  `watchers` tech effect with `percent`, `Units/CombatSystem.Watchers.cs`, `WatchersTests`): the clan's eyes are its
  first blade. Once researched, a unit of theirs that is **hiding** (see Hiding above: a shinobi, kunoichi or master
  ninja standing still with nothing to fight; not a machine, ship or illusion, nor aboard a ship) **sees half as far
  again** (`percent`: 50; `CombatSystem.WatchOf`, `BaseSight`): through the fog of war, for picking out an enemy to go
  after, and for keeping sight of its target. The dark, the weather, the wilds' gloom and a pall of darkness cut it
  down as they cut any sight. A hidden shinobi (sight 13) watches a road 19 columns off; a kunoichi (9) sees 13 and
  goes after the worker who passes there. Once it moves or fights it no longer hides, so it sees as far as ever. The unit
  panel shows it only as "hidden": once researched, every hidden unit of theirs watches. Computer players research it
  after Lone blade. The number is a first guess for playtesting.
- **Wall climbing** (`kage_wall_climbing`, after Smoke bombs; the `wall_climbing` tech effect,
  `Economy/EconomySystem.Climb.cs`; numbers in `climb` in `data/roles.json`): their kunoichi, shinobi and shuriken
  throwers scale walls and cliffs with no ladder (`ClimbCommand`, Ctrl+K or the Climb button, then click the top of a
  wall, gate, tower or cliff, or the ground under one to climb down). Each of those selected that is free to takes the
  face nearest it within 2 columns of the spot clicked (`EconomySystem.PlanClimb`): it walks to the foot of it, the
  ground beside it (`UnitJob.Climb`), and climbs 1 second a level onto the top; a climber on a top climbs down to the
  ground beside it the same way. A climb goes 2 to 10 levels (one is a step), and the column it climbs up must be open
  from the ground to a head over the top (`EconomySystem.Climbable`). A spot at about the level the climber stands at is
  no climb. Up on anyone's wall it holds its ground there and fights as anyone posted on one does, and sent on it climbs
  down the side it is going to (`UnitMovement.ClimbDown`), so a town's walls do not keep the clan out. A climber that is
  hit lets go and fights, as a raider does; beaten, running away, aboard a ship or in a pen it cannot climb.
- **Plague** (`kage_plague`, after Shadow step; the `plague` tech effect, `Units/CombatSystem.Plague.cs`, `PlagueTests`;
  numbers in `plague` in `data/roles.json`): the clan's "curses and plague" from the design doc. Their shadow casters
  curse their bolts with the plague the ratfolk carry: each bolt that lands (not one a shield stops) makes the enemy
  unit struck **sick** for 24 seconds (`UnitStore.Plagued`, `CombatSystem.Infect`). A sick unit:
  - loses 1 hit point a second, landing with the tick's hits as poison does; it can kill, and the kill is the caster's;
  - every 4 seconds (spread over units by id) passes the sickness to the nearest unit of its owner's within 2 columns
    and 2 levels that can catch it (ties to the lowest id; `CombatSystem.PassOn`), so it runs through a crowded army,
    a shield wall or a busy town, but never across to another side.

  A fresh bolt does not start the time again. One over it cannot catch it again for 60 seconds
  (`UnitStore.PlagueFree`, `CombatSystem.PlagueImmune`), and a healer that heals a sick unit cures it, as it draws out
  poison, with the same 60 seconds after (`CombatSystem.Cure`). Clan Kage's own units never catch it, researched or not
  (a faction with a plague tech of its own: `EconomySystem.PlagueFree`), nor do ships, machines, monsters, illusions or
  units aboard a ship (`CombatSystem.Catches`). The game draws a sick unit a sickly green, and its panel says "sick with
  the plague" and how long, or "over the plague". Every number is a first guess to be tuned in playtests.
- **Blinding dark** (`kage_darkness`, after Shadow step; the `darkness` tech effect, `Units/CombatSystem.Darkness.cs`,
  `DarknessTests`; numbers in `darkness` in `data/roles.json`): the design doc's shadow casters who "blind an area".
  A ready shadow caster casts a **pall of darkness** on a spot up to 10 columns off (`DarknessCommand`, Ctrl+T or the
  Blinding dark button, then click the spot; of those selected, the ready caster nearest the spot casts). For 12
  seconds it hangs there, 4 columns round and 2 levels up and down, on the ground at the spot, or at the caster's own
  level when the caster is underground (`CombatSystem.Palls`, `InDarkness`). In it:
  - every unit hostile to the caster's side is **blinded** (`CombatSystem.Blinded`): it sees no further than 2 columns,
    through the fog of war too, and picks, keeps and answers no target further off (`BlindedFrom`, in `FindTarget`,
    `Nearest` and `Sight`), so archers, casters and towers' archers in it cannot shoot out of it, and nobody in it goes
    after anyone further off. It still fights whoever comes right up to it. One ordered to attack someone further off
    stands and keeps the order, and goes at them once the dark lifts or it walks out of it;
  - the clan and its allies see and fight as ever: the ratfolk are at home in the dark;
  - it counts as **shadow** for everyone (`CombatSystem.Shadowed`, `ShadowPercent`): the clan's units are not weakened
    by the daylight in it, and a shadow step can be made from it or into it at noon.

  Casting costs 20 mana, and the caster then waits 60 seconds (`UnitStore.DarkWait`); beaten, running away, aboard a ship
  or in a pen it cannot cast. The game draws the pall as a heap of near-black voxel puffs (`SmokeRenderer.cs`), a unit's
  panel says "blinded by the dark", and while you pick the spot the hint says why a spot will not do. Computer players
  at every level have each ready caster with the mana cast it on the rival archers and casters they see within its
  range, on the spot that blinds the most of them, if at least 2 (`AI/AiPlayer.Darkness.cs`, `DarkLeast`; with mana to
  spare, 1, or a crowd of 3 rival soldiers of any kind, see "Mana to spare" in the Fey's section), and
  research it after Plague. Every number is a first guess to be tuned in playtests.
- **Curse of ruin** (`kage_curse`, after Blinding dark; the `curse` tech effect, `Units/CombatSystem.Curse.cs`,
  `CurseTests`; numbers in `curse` in `data/roles.json`): the design doc's shadow casters who "curse buildings". A ready
  shadow caster curses a finished building of a rival's whose nearest column is up to 10 columns off (`CurseCommand`,
  Ctrl+R or the Curse of ruin button, then click the building; of those selected, the ready caster nearest it casts).
  Any building but a totem can be cursed, walls, gates, towers and bridges too, but not one hidden from the caster's
  side (a hidden village's it has not found) nor one already cursed. For 30 seconds it is **cursed** (`Building.Cursed`):
  - every hit on it, from anyone, deals 50% more (`CombatSystem.CursedDamage`, in `HitBuildingFrom`): blows, shots,
    catapult stones, rams, blasts, kegs, fire, a felled tree and lightning alike, so a cursed gate or wall falls to a
    siege far sooner;
  - its owner cannot repair it (`EconomySystem.Repairable`): workers mending it stop, automatic workers leave it, and a
    repair order on it does nothing until the curse lifts.

  Casting costs 25 mana, and the caster then waits 60 seconds (`UnitStore.CurseWait`); beaten, running away, aboard a
  ship or in a pen it cannot cast. The game draws violet motes rising up the cursed building's walls
  (`SmokeRenderer.cs`), its panel says "Cursed" and for how long, and while you pick the building the hint says why one
  will not do. Computer players at every level have each ready caster with the mana curse the rival building within its
  reach that the most of their fighting units stand at (within 2 columns), if at least 2 (`AI/AiPlayer.Curse.cs`,
  `CurseLeast`; with mana to spare, 1), and research it after Caltrops. Every number is a first guess to be tuned in playtests.
- **Hidden villages** (`"hiddenVillage": 5` in `data/factions.json`, `FactionDef.HiddenVillage`;
  `VisionSystem.Villages.cs`): a trait of the clan's from the start, not a tech. With fog of war on, a rival does not see
  a building of theirs, finished, a site or a plan, even where its columns are in the rival's sight, until the rival has
  **found** it: one of the rival's units, or a building of the rival's, is within 5 columns of its footprint at a look
  (`VisionSystem.HiddenFrom`, `Found`, `FindVillages`). So a scout passing at the edge of its sight sees bare ground
  where their town stands, and has to walk right up to it. Once found it stays found for that rival. Walls, gates,
  towers, bridges and the great work are never hidden (`VisionSystem.Concealable`). Until it is found, the rival's world
  (`WorldMemory`) shows the ground without it, its smoke, lights and health bar do not show and it cannot be clicked
  (`FogOfWar.Hidden`), an order to attack it is lost (`CombatSystem.Apply(AttackBuildingCommand)`), and computer
  players know nothing of it: they neither send waves at it nor raid, sabotage or burn it. Who has found what is part
  of the state hash. The clan's own building panel says "Hidden" and how many rivals have found it. With fog of war off
  nothing is hidden.
- **Clan honour** (`"honour"` in `data/factions.json`, `FactionDef.Honour`; `Economy/EconomySystem.Honour.cs`,
  `HonourTests`): a trait of the clan's from the start, not a tech. As the design doc has it, the clan earns honour by
  carrying out contracts (`PlayerEconomy.Honour`, shown in the top bar beside mana; every match starts at 0):
  - an **assassination**: a rival's worker or caster killed by a unit of theirs, 2 honour, and a rival's hero, 10
    (`EconomySystem.Slain`, the same marks as the kunoichi's, `CombatSystem.Marked`; not a wild monster nor a
    city-state's guard);
  - a **sabotage** done (see Saboteurs above), 10;
  - **scouting**: the first time a unit of theirs comes within 12 columns of a rival's finished town hall, 15, once a
    hall (`EconomySystem.Scouted`; checked once a second, with fog of war or without);
  - a **bounty**: each wild lair they clear (its pack beaten, its totem knocked down; whoever gets the reward gets the
    bounty), 15 (`"bounty"`, `HonourRules.Bounty`, `EconomySystem.LairBounty` from `MonsterSystem.Clear`;
    `EarlyFactionTests`). The clan's hunting parties earn honour from the first minutes, so the master ninja comes
    early, as the other factions' heroes do.

  It loses honour by **dishonourable defeats**: 5 for each finished building of theirs destroyed (knocked down, burned,
  fallen into the ground) or captured, but walls, gates, towers and bridges, 20 for a town hall, and 20 when its hero is
  killed (`EconomySystem.BuildingLost`). Honour is never below 0. It is spent (`"honour"` on a unit or a tech, paid when
  it is queued or its research starts, as goods are):
  - the **master ninja** (40 honour with 80 food, 40 wood and 20 stone, at the barracks; no iron, so it comes as soon as the clan has the honour): a hero, one of a kind, so no
    second can be queued while one lives or is queued (`EconomySystem.HeroTaken`), and a hero's death is a dishonour.
    Line infantry, 160 hit points, speed 6, 14 slashing damage every 0.7 seconds, sight 11, an assassin as the kunoichi
    (twice the damage to workers, casters and heroes), hiding while it stands still and shadowborn; it never runs, and
    your soldiers within 10 blocks of it lose 30% less morale to deaths near them and get it back twice as fast. The game
    draws an old grey rat with a white beard, a cape of its owner's colour and a long sword;
  - the clan's top tech, **the Moonless Night**, which also costs 60 honour.

  The tech tree and the train buttons show what costs honour. In test mode, +1000 goods gives the clan 100 honour too.
  Every number is in `data/factions.json`, a first guess to be tuned in playtests.
- **Their final tech** is the Moonless Night (after Strike from the shadows, Basic magic and Smelting, and 60 honour), which opens
  their great work, the **Shrine of the Moonless Night**, a dark timber pagoda (see
  [Ascendancy and great works](#ascendancy-and-great-works)). With their soldiers they hack the dusk tree down, as the
  Orcs do (see [The dusk tree](#the-dusk-tree)).

Computer players go by hidden villages as anyone does: they know only the buildings they have found. From Easy up,
while a rival plays Clan Kage under fog of war, a scout looking for its town goes right up to each place it looks at
(within 8 columns, half the scouting grid) instead of being done with it once it has seen it from afar, and every place
it passes that near on the way is done too (`AiPlayer.RivalHides`, `HiddenLook`, `PassBy`). On Hard, a wave looking for the rest of a hidden town goes the same way (`AiPlayer.WaveLooked`): a place is done once the wave is within 8 columns of it, or within 21 with most of the wave standing idle (as near as it can get), and every place it passes that near is done too. Before, a place it saw from afar was done for the next step but not for its choice of where to look, and the wave turned back to the same place for the rest of the match (issue #614, seed 4 of `ai-ffa.sh`). Computer players play Clan Kage as a waves faction. They leave out Horse breeding (the shinobi stands in for the rider;
`AI/AiPlayer.Brood.cs`, `HasNoUse`), research Strike from the shadows early, right after Lurkers' strike in the order
(after Archery), so the clan's soldiers waiting at home strike first out of hiding, and Smoke bombs and Shadow step
after their other techs, then Saboteurs, Wall climbing and Plague (their shadow casters' bolts then carry it with no more said). From Easy up, a wave within siege reach of its target that
knows of a rival wall, gate or tower near it sends up to 6 of its climbers that are free and not fighting up the face
of it nearest the wave; each one up on top attack-moves on at the target (fighting the defenders up there, then
climbing down inside). The wave's orders leave the climbers be while they climb, up to 40 seconds; more go 20 seconds
later, up to 3 times a wave (`AiPlayer.Climb.cs`). From Easy up, a wave out against a rival with a ready saboteur in it that is not
fighting sends that one to sabotage a rival building it sees within 20 columns of it with no rival soldier it sees by
it: one training units or the town hall while its owner researches first, then a smelter, workshop or shrine, then
one holding 40 goods or more, the nearest first (`AiPlayer.Sabotage.cs`). The wave's orders leave it alone until the
work is done or 30 seconds pass; one saboteur is out at a time. At every level, a wave on its way to a target more than 40 columns off with a shadow caster
of its own that is ready to step steps through the shadows: to the furthest spot along the way, at least 12 columns
short of the target and within the caster's range, that the step can be made to, if it saves at least 20 columns of
walking; then the whole wave sets out for the target again (`AiPlayer.ShadowStep.cs`). At every level, a unit of theirs that can throw a smoke bomb and is badly hurt (down to the retreat share
of its hit points) with a rival soldier it sees within 4 columns throws one and walks home to the town hall in it, and
is left out of the army for 20 seconds (`AiPlayer.Smoke.cs`). At every level they earn clan honour as anyone of the clan does (their waves kill rival
workers and casters, their saboteurs sabotage, their scouts find rival town halls), train nothing that costs honour by
the usual weights, and train their master ninja at a barracks, before anything else there, as soon as they have the
honour and the goods for it and none living or queued; it then fights in the army as any soldier does
(`AiPlayer.Honour.cs`). All numbers are first guesses to be tuned in playtests.

## The Fey

The Fey are the eighth faction, the design doc's tricksters of old magic: cheap, frail units, strong spells, and mana
drawn from nature instead of crystal (`FeyTests`; `Economy/EconomySystem.Nature.cs`). Their illusions came
next (Glamour, below), then their teleporting (Fairy paths, below), then their cavalry (the Wild Hunt, below), then their night (Moonlit revels, below), then their first strong spell (Enchanted sleep, below), then their wisps' clinging witchfire (Faerie fire, below), then their sprites' tricks (Mischief, below), then their rings' snares (Ring dance, below), then their due from the slain (Fairy tithe, below), then their hunt for the wounded (The quarry, below), then their wisps' night fire (Will-o'-the-wisp, below); the design doc leaves them to be refined as they are built.

- **Their own units** (`"replaces"` in `data/factions.json`): the barracks trains **sprites** instead of spearmen and
  riders, **wisps** instead of archers and **enchanters** instead of mages. Sappers, healers, workers and the rest are
  everyone's. They start with as many units as anyone, their own in place of those they replace.
  - The **sprite** (line infantry, 60 hit points, speed 6, 6 piercing damage every 0.8 seconds) is a little winged fey
    with a thorn for a spear: cheap (30 food and 15 wood), trained in 8 seconds and quick on its feet, but no match for
    a spearman or a rider one to one.
    The Fey win by numbers and magic, not in the melee.
  - The **wisp** (ranged, 40 hit points, speed 5, 7 crushing damage every 1.2 seconds at 10 blocks) throws sparks of
    witchfire a block further than an archer shoots. 20 food and 15 mana, much of its price in magic; it needs no Archery.
  - The **enchanter** (caster, 40 hit points, 12 crushing damage every 2 seconds at 9 blocks, splashing 1.5 blocks)
    knows every terrain spell, Earth Wall, Ice Bridge, Chasm and Grow Forest (see Terrain magic). 25 food, 10 wood
    and 35 mana; needs Basic magic. Their mana is the Fey's army: a wood full of fairy rings pays for most of it.
- **Paid in mana** (`"mana"` on a unit in `data/units.json`, `UnitDef.Mana`): a unit that costs mana is queued only
  while its player has the mana as well as the goods, and the mana is taken from their pool then, as the goods are
  (`EconomySystem.Apply(TrainCommand)`). The train buttons show it.
- **Mana from nature** (`"nature"` on a shrine in `data/buildings.json`, `BuildingDef.Nature`; `StepNature`,
  `NatureTrees`): the Fey build a **fairy ring** instead of a shrine, a hillock of living wood (3 by 3, 30 wood and 20
  food, no tech). It needs no keeper and no crystal: every 4 seconds it gives its owner 1 mana for each living tree
  whose trunk stands within 8 columns of its footprint, up to 12 trees (a big tree counts for as many as its trunk is
  columns thick: one of the map's trees, two columns square, for four), so a ring deep in the woods channels 3 mana a second, a little more than a crystal shrine, and one in the open
  nothing. Trees felled, burned or dug up round it are mana lost, so a rival's woodcutters or a forest fire hurt the
  Fey's magic, and an enchanter's Grow Forest gives a ring its trees back. A ring channels only once it is finished.
  Its panel says how many trees it counts and the mana they give.
- **The rings' trees are spared** (`EconomySystem.NatureRings`, `Spared`): the Fey's automatic workers do not fell a
  tree within a ring's reach (finished, being built or planned), nor do their computer players' woodcutters. A worker
  sent by hand still does.
- **The wellspring** (`"wellspring"` in `data/factions.json`, `FactionDef.Wellspring`, `EconomySystem.StepWellspring`;
  `EarlyFactionTests`): a trait of theirs from the start, not a tech. The old magic of the court wells up under their
  halls: each finished town hall of theirs gives them 1 mana every 3 seconds (20 a minute), so they call up wisps and
  enchanters from the first minutes, before their first fairy ring grows in the woods. A ring deep in the woods still
  gives far more.
- **Wild woods** (`fey_wild_woods`, the `wild_woods` tech effect with a `percent`; `EconomySystem.MostTrees`): each of
  their fairy rings counts up to twice as many trees, 24, so a ring deep in a forest channels twice the mana.
- **Glamour** (`fey_glamour`, no tech before it: the Fey's own magic, not a school's; the `glamour` tech effect, `Units/CombatSystem.Glamour.cs`; numbers in
  `glamour` in `data/roles.json`; `GlamourTests`): their enchanters weave illusions (`GlamourCommand`, Ctrl+L or the
  Glamour button). Each ready enchanter selected weaves 3 illusory sprites round itself, on the standing spots within 2
  columns of it (nearest first), for 15 mana a weaving; with too little mana left it weaves none. It then waits 40
  seconds (from the weaving) before the next (`UnitStore.GlamourWait`); beaten, running away, aboard a ship or in a pen
  it cannot weave. An illusion (`UnitStore.Illusion`, the ticks it has left) is a sprite with full hit points that its
  side orders like any other, and its enemies, computer players too, cannot tell from the real thing: they see it, pick
  it and fight it as they would a sprite. But:
  - its blows strike for nothing, at units and buildings alike (it goes through the motions);
  - the first blow, shot or splash that lands on it, or any other harm, ends it: it fades, leaving no blood, no loss, no
    kill, no experience, no grudge and no fear behind (`CombatSystem.IllusionsBroken`);
  - it fades by itself after 20 seconds;
  - it takes no housing, works no job, captures and burns nothing, searches and holds no ruin, and picks nothing up.
  Its own side sees it shimmer pale, and its panel says "an illusion" and the seconds it has left; the enemy sees a
  sprite. So an enchanter caught by a charge can turn the first blows, and the illusions can draw a rival's archers off
  the real line.
- **Fairy paths** (`fey_fairy_paths`, no tech before it; the `fairy_paths` tech effect, `Units/CombatSystem.FairyPaths.cs`;
  numbers in `fairyPaths` in `data/roles.json`; `FairyPathTests`): the old paths between the rings open again
  (`FairyPathCommand`, Ctrl+P or the Fairy path button, then click one of your fairy rings). Each of the selected units
  standing within 3 columns of the footprint of another of its player's finished fairy rings (the nearest, within 4
  levels) steps through that ring and comes out round the clicked one at once, on the standing spots within 3 columns of
  its footprint (the nearest first), with no orders. Each unit costs 2 mana, the lowest ids going first while the mana
  lasts, and a ring takes up to 12 at a time. The ring they went through then rests 30 seconds (`Building.PathWait`)
  before it takes more; the ring they come out of does not rest, so several rings can send units to one. Units not by a
  ring stay where they are, as do beaten, routed, aboard, penned and burrowed ones, ships and siege engines. Only
  finished rings of your own count, at either end. A swirl of pale green fey light shows at both rings, and a ring's
  panel says whether its path is open. So rings out in the woods are a quick way home to defend the town, or out to the
  front; a rival who burns or razes a ring cuts the path.
- **The Wild Hunt** (`fey_wild_hunt`, 50 food and 40 wood, no tech before it) gives the Fey the cavalry they otherwise
  lack (`WildHuntTests`): the barracks trains **wild huntsmen** (cavalry, 75 hit points, mail on the torso, speed 8, 8
  piercing damage a second, 40 food, 15 wood and 15 mana), fey lords on white stags, quicker than a sprite but frailer
  than a rider. A huntsman's elf-struck spear bewitches (`"bewitch": { "percent": 40, "time": 3 }`, `UnitDef.Bewitch`,
  `Units/CombatSystem.Bewitch.cs`): every blow of its that lands makes the struck unit's own blows and shots deal 40%
  less, at units and buildings alike (at least 1 hit point), for 3 seconds, a fresh blow starting the time again. Two
  bewitchings do not add up; the stronger holds. Ships, machines and other huntsmen are not bewitched. So the hunt
  rides into a line to take the strength out of whoever it strikes, or runs down a rival's archers. The unit panel
  says "bewitched by the Wild Hunt" and the seconds left.
- **Moonlit revels** (`fey_moonlight`, 50 food and 30 wood, 40 seconds, after Glamour; the `moonlight` tech effect with a
  `percent`, `Units/CombatSystem.Moonlight.cs`; `MoonlightTests`): the Fey were made for the night. By night (from the
  end of dusk to the start of dawn, not in the twilight either side), a unit of theirs standing under the open sky gets
  back 2% of its most hit points every second, even in the thick of a fight, as a troll's wounds close (a sprite, 60 hit
  points, about 1 a second). It counts as the unit's regeneration, the higher of it and the unit's own; resting out of
  the fight a unit heals at the usual rate if that is faster. By day, at dawn and dusk, underground, under a roof or a
  bridge, aboard a ship, or with day and night off, it does nothing. Machines and illusions are not healed by it. So a
  Fey army met at night keeps standing up again: their rivals should strike them by day, or drive them into the
  tunnels. The unit panel says "healing under the moon" (or "moonlit" at full health).
- **Enchanted sleep** (`fey_slumber`, 60 food, 40 wood and 10 iron, 45 seconds, after Glamour; the `slumber` tech effect,
  `Units/CombatSystem.Slumber.cs`, `SlumberTests`; numbers in `slumber` in `data/roles.json`): the design doc's "strong
  spells". A ready enchanter casts an enchanted sleep on a spot up to 10 columns off (`SlumberCommand`, Ctrl+Q or the
  Enchanted sleep button, then click the spot; of those selected, the ready enchanter nearest the spot casts). Up to 12
  units hostile to the Fey within 3 columns and 2 levels of it, the nearest first (ties to the lowest id), fall
  **asleep** for 10 seconds (`UnitStore.Asleep`; one already asleep sleeps on for the longer of the two). Heroes, ships,
  machines, illusions, units aboard a ship, beaten or penned ones and beasts running in a stampede do not
  (`CombatSystem.Sleepable`). A sleeper:
  - neither walks nor is shoved (`CombatSystem.Rooted`), strikes and shoots nobody, heals nobody and does no work: a
    worker's job, a soldier's attack order and a move all wait for it to wake, and then go on;
  - does not break and run, however low its morale;
  - **wakes** the moment anything hurts it, a blow, a shot, a splash, poison or bleeding (`CombatSystem.Wake`, in
    `Resolve`), so the Fey pick off a sleeping line one by one, or walk past it while it sleeps. A splash that hits
    several sleepers wakes them all.

  Casting costs 30 mana, and the enchanter then waits 60 seconds (`UnitStore.SleepWait`); asleep, beaten, running away,
  aboard a ship or in a pen it cannot cast. The game draws a swirl of fey light where the sleep falls
  (`SmokeRenderer.cs`) and each sleeper lying on its side where it fell (`UnitRenderer.cs`), a unit's panel says
  "asleep under a fey spell" and for how long, and while you pick the spot the hint says why a spot will not do. Computer
  players at every level have each ready enchanter with the mana cast it on the rival soldiers they see within its range,
  on the spot that catches the most of them, if at least 3 (`AI/AiPlayer.Slumber.cs`, `SleepLeast`; with mana to spare,
  2). With none in range
  but such a bunch up to 12 columns further (`SleepStep`), the enchanter steps up to the edge of its range of them (at most
  once every 3 seconds; neither its rally point nor growing a grove calls it back meanwhile) and casts once there. From
  Easy up they research Glamour and then Enchanted sleep out of turn, right after their first two techs, once they have 2
  enchanters and 100 mana (`AiPlayer.CasterSpells`, `SpellCasters`, `SpellMana`; the same goes for the Dwarves' runes of
  warding and Clan Kage's shadow step, darkness and curse, and, whatever their mana, for the Elves' Grasping roots,
  `CasterArts`). A spell whose techs before it are not researched yet brings in the first of them it can research
  (Basic magic, the Book of Grudges, Shadow step) instead: they start with their casters, but came to Basic magic late
  in the match or never, so the spells behind it never came either (issue #723). Before that they research it after Moonlit revels. Every number is a first
  guess to be tuned in playtests.
- **Faerie fire** (`fey_faerie_fire`, 50 food and 40 wood, 40 seconds, after Glamour; the `faerie_fire` tech effect,
  `Units/CombatSystem.FaerieFire.cs`, `FaerieFireTests`; numbers in the effect in `data/techs.json`): the wisps'
  witchfire clings. A wisp's spark that lands on another player's unit (not a splash, not one a shield stops) outlines it
  in pale fey light for 10 seconds (`UnitStore.Glowing`); a fresh spark starts the time again. While it glows:
  - it **cannot hide**: a Reptilian lying in the water, a shinobi or kunoichi standing still, an elf veiled by the trees
    all show and are gone after as any unit is (`CombatSystem.Lurking` is false), and a lurker's first blow is not
    doubled;
  - the Fey player whose wisps lit it **sees it through the fog of war** wherever it goes (`CombatSystem.Lit`, in
    `VisionSystem.SeesUnit`), as a grudge is seen, until the fire goes out;
  - **in the dark it is in the light**: anyone's units see and pick it as far as they would by day.

  A cloud of smoke still hides it. So wisps light up the ambushers in the grass, the pools and the trees before they
  spring, and a raider that runs is followed home through the fog. The game draws it flickering pale, and the unit panel
  says "outlined in faerie fire" and the seconds left. Computer players research it after Enchanted sleep. Every number
  is a first guess to be tuned in playtests.
- **Mischief** (`fey_mischief`, 50 food and 30 wood, 40 seconds, after Glamour; the `mischief` tech effect with a `unit`
  and `percent`, `Units/CombatSystem.Mischief.cs`, `MischiefTests`): the sprites learn the old tricks of the hedgerows.
  A sprite's blow that lands on an enemy unit (not stopped by a shield) **fighting another unit**, one whose target is a
  living unit other than that sprite, deals **50% more** (`MischiefOf`, used in `Wound`). A foe fighting the sprite
  itself, or nobody, takes the usual blow; shots, blows on buildings and illusions gain nothing. So a sprite is still no
  match for a spearman one to one, but while one sprite (or an illusion, or a wild huntsman) holds a foe's eye, the
  sprites coming at it from the side tear it down: the Fey win by numbers. Computer players research it after Faerie
  fire. The number is a first guess to be tuned in playtests.
- **Ring dance** (`fey_ring_dance`, 50 food and 40 wood, 40 seconds, after Wild woods; the `ring_dance` tech effect with a
  `radius` and `percent`, `Units/CombatSystem.RingDance.cs`, `RingDanceTests`): step into a fairy ring and you dance till
  dawn, the old tales say. A unit hostile to the Fey (wild monsters too) standing within **4 columns** of the footprint of
  one of their **finished** fairy rings, and within 3 levels of it, is caught up in the revel and **walks at half pace**
  (`CombatSystem.DanceOf`, used in `UnitMovement.Steer`) for as long as it stays there; it fights, shoots and works as
  ever. Several rings do not add up: the slowest pace holds. A ring still being built catches nobody; the Fey, their
  allies and anyone at peace with them walk through as ever, as do ships and units aboard one. So rings out in the woods
  become snares: a raid sent to burn one is slow to get in and slow to get away, and wisps and sprites round it pick the
  dancers off. The unit panel says "caught in a fairy ring's dance". Computer players research it after Mischief. Both
  numbers are first guesses to be tuned in playtests.
- **Fairy tithe** (`fey_tithe`, 50 food and 40 wood, 40 seconds, after Wild woods; the `tithe` tech effect with a `mana`,
  `Units/CombatSystem.Tithe.cs`, `TitheTests`): the Fair Folk always take their due, the old ballads say. Every enemy
  unit killed by a unit of theirs (by a blow, a shot, or bleeding out of a wound it cut) pays them **5 mana** at once
  (`TitheOf`, `Tithe` from `Resolve`). Only a dead that bleeds pays it: machines, ships, golems and treants pay nothing,
  nor do illusions, and a wild monster the Fey beat is not killed, so it pays none either. An illusion kills nothing and
  takes nothing; a killer that falls in the same moment still earns its side the tithe. So a Fey army that keeps winning
  keeps its magic flowing far from its rings, for wisps, enchanters and spells. Computer players research it after Ring
  dance. The number is a first guess to be tuned in playtests.
- **The quarry** (`fey_quarry`, 50 food and 40 wood, 40 seconds, after the Wild Hunt; the `hunt_quarry` tech effect with
  a `unit`, `below` and `percent`, `Units/CombatSystem.HuntQuarry.cs`, `HuntQuarryTests`): the Wild Hunt never lets its
  quarry go. A wild huntsman's blow that lands on an enemy unit (wild monsters too; not stopped by a shield) at **half its
  hit points or less**, as the blow lands, deals **50% more** (`HuntQuarryOf`, used in `Wound`). A foe still over half
  takes the usual blow; shots, splashes, blows on buildings and illusions gain nothing. Where Mischief rewards the
  sprites for catching a foe off guard, the quarry rewards the Hunt for its timing: let sprites and wisps wear a line
  down, then loose the huntsmen on the wounded and on the stragglers running for home (whom they also bewitch). Computer
  players research it after Fairy tithe. Both numbers are first guesses to be tuned in playtests.
- **Will-o'-the-wisp** (`fey_will_o_wisp`, 50 food and 40 wood, 40 seconds, after Faerie fire; the `will_o_wisp` tech
  effect with a `unit` and `percent`, `Units/CombatSystem.WillOWisp.cs`, `WillOWispTests`): in the dark the wisps burn
  brightest, as the lights that lead travellers astray over the marshes. **By night** (from the end of dusk to the start
  of dawn, as for Moonlit revels, but anywhere, under the open sky or not), a wisp's shot that lands on an enemy unit (wild
  monsters too; not a splash, not stopped by a shield) deals **50% more** (`WillOWispOf`, used in `Wound`). By day, at
  dawn and dusk, or with day and night off, it shoots as ever; blows, shots on buildings, wisps aboard a ship and
  illusions gain nothing. With Moonlit revels it makes the night the Fey's time to strike: the moon heals their army
  while the wisps scorch the enemy's, so their rivals should fight them by day. Computer players research it after The
  quarry. The number is a first guess to be tuned in playtests.
- **Their final tech** is the High Court (after Wild woods, Basic magic and Smelting), which opens their great work, **the Hollow
  Hill**, the fey court under a living hill (see [Ascendancy and great works](#ascendancy-and-great-works)). They tend
  the dusk tree and take up the Dusk Staff, as the Settlers and Elves do (see [The dusk tree](#the-dusk-tree)).

Computer players play the Fey as a waves faction. At every level, with no crystal needed, they lay out a fairy ring in
the woods near their town hall as soon as they can pay for one: of the spots every 4 columns out to 48 from the hall,
the one whose ring would count the most trees, at least 4, the nearest of those (`AI/AiPlayer.Nature.cs`,
`FairyRing`); on Hard before their dock and their research, so the goods are not spent first; a second in other woods
once the first is finished. They leave out Horse breeding (the sprite stands in for the rider), and with day and night
off Will-o'-the-wisp, which works only by night (`AI/AiPlayer.Brood.cs`, `HasNoUse`; Moonlit revels they keep, as the Erlking needs it). They research
Glamour early, right after Lurkers' strike and Strike from the shadows in the order (after Archery), then
the rest after their other techs: Wild woods, then Fairy paths, then the Wild Hunt, then Moonlit revels, then Enchanted sleep, then Faerie fire, then Mischief, then Ring dance, then Fairy tithe, then The quarry, then Will-o'-the-wisp; once
they have it their barracks train wild huntsmen as any cavalry, with the mana for them. At every level, each of their enchanters that is
ready to weave, with the mana for it, weaves its illusions as soon as it sees a rival soldier within 10 columns; their
illusions standing idle with nothing to fight are sent on (an attack-move) at the nearest rival soldier they see within
16 columns, and are never counted in their army (`AI/AiPlayer.Glamour.cs`). With Fairy paths, at every level, while a
rival soldier stands within 32 columns of their town hall, their soldiers fighting nothing and at least 40 columns from
it that stand by one of their fairy rings take the paths to their finished ring nearest the rival, if that one is within
32 columns of it; their defence then sends them at it (`AI/AiPlayer.FairyPaths.cs`). They train wisps and enchanters only with the mana
for them (`Weight` in `AiPlayer.Smart.cs`; the Classic level's barracks choice too), and the town governor likewise.
All numbers are first guesses to be tuned in playtests.

**Mana to spare** (`AI/AiPlayer.Surplus.cs`, `SurplusTests`; issue #734). The Fey and Clan Kage banked 600 to 900 mana a
match because their spells waited for a fight shaped just right. A computer player, at every level, with at least 250
mana in hand (`RichMana`) spends it more freely:
- a pall of darkness goes on a single rival shooter, or on a crowd of 3 rival soldiers of any kind (`RichDarkCrowd`;
  the pall counts as shadow, so the clan fights in it as at night and the blinded rivals fight only who is beside them);
- a curse of ruin goes on a rival building that even one of its fighters stands at;
- an enchanted sleep is cast on 2 rival soldiers (`RichSleepLeast`) rather than 3;
- an enchanter weaves its illusions once a rival soldier is within 16 columns (`RichGlamourClose`) rather than 10;
- a shadow caster with such a pall or curse up to 12 columns past its reach (`CastStep`) steps up to the edge of its
  reach (at most once every 3 seconds, as an enchanter does for a sleep) and casts once there;
- from Easy up, the barracks weighs the units paid in mana (wisps, wild huntsmen; casters aside, which it keeps a set
  number of) at 150% (`RichManaPercent`).

Below 250 mana it casts as before.

## The Gravebound

The Gravebound are the ninth faction, an undead host that grows by the deaths round it instead of by feeding its towns
(`GraveboundTests`; `Economy/EconomySystem.Souls.cs`). A faction can be marked as still being made (`"preview": true` in
`data/factions.json`, `FactionDef.Preview`): the start screen, its rival lists and the conquest then leave it out, but a
match set up with it still plays it; such a faction comes last in the data. No faction is marked so now. They are not the wild's dead (the barrows' wights, the
necromancers' risen): those raise themselves from graves and blood; the Gravebound are a player's side with a town, and
harvest souls.

- **Their own units** (`"replaces"` in `data/factions.json`): the barracks trains **skeletons** instead of spearmen,
  **bone archers** instead of archers, **grave riders** instead of riders and **gravecallers** instead of mages and
  healers. Workers and sappers are everyone's: living thralls, paid in food as anyone's. They start with as many units
  as anyone, their own in place of those they replace.
  - The **skeleton** (line infantry, 70 hit points, speed 4, 8 slashing damage a second, a rusted shield that stops 15%
    of blows from in front) costs 15 wood and 10 souls, trained in 12 seconds.
  - The **bone archer** (ranged, 45 hit points, 6 piercing damage every 1.2 seconds at 9 blocks, as far as an archer)
    costs 25 wood and 10 souls; needs Archery.
  - The **grave rider** (cavalry, 110 hit points, speed 7.5, 12 piercing damage a second) costs 20 wood, 5 iron and 25
    souls; needs Horse breeding.
  - The **gravecaller** (caster, 45 hit points, 10 crushing damage every 2 seconds at 8 blocks, splashing 1.5 blocks)
    can open a Chasm (see Terrain magic). 20 stone and 25 souls; needs Basic magic.
- **Souls** (`"souls"` in `data/factions.json`, `FactionDef.Souls`, `EconomySystem.HarvestSouls`): the Gravebound's mana is
  souls, the same pool, shown and spent as mana (`UnitDef.Mana`): their soldiers are paid in souls and a little wood,
  stone or iron, never in food. Souls come
  - from **every death near them**: each unit with life in it (one that bleeds: not one of the dead, a machine, a ship or
    a golem; an illusion fades and gives none) that dies in a fight within 10 columns of one of their living units or
    finished buildings gives them 3 souls, a hero 15, whoever killed it and whoever it served: a rival's, the wild's,
    their own living workers. Two rivals fighting next to a skeleton feed the Gravebound. Each Gravebound player in reach
    takes the soul;
  - from **their town halls**: each finished one gives 1 soul every 5 seconds, the old graves under it, so a host that has
    not fought yet can still raise a few;
  - from a **shrine**, whose keeper channels crystal into mana as anyone's does.
  They start with as much as anyone (50).
- **The dead** (`"undead"` on a unit, `UnitDef.Undead`; `"bleeds": false`):
  - they **never break and run**, however much heart they lose (`CombatSystem`, the rout check);
  - they **do not bleed**, so they leave no blood and cannot bleed to death;
  - **no healer mends them** (`StepHeals` passes them by for the living), and **they do not mend in the field**: out of
    the fight they get their hit points back only at home (within reach of one of their town halls, houses or field
    hospitals, at the home rate; `CombatSystem.GraveRest`). A Gravebound army far from home wears down and has to be
    replaced with fresh dead or brought home.
- **Their weakness**, then: no healing away from home, and soldiers that cost souls, which come from fighting. A rival who
  turtles behind walls and keeps its dead away from them starves them of souls; one who meets them in open battle feeds
  them.
- **Their techs** (`Units/CombatSystem.SoulMending.cs`; `GraveboundTests`):
  - **The reaping** (`grave_reaping`, 60 wood and 40 stone, no tech before it; the `reaping` tech effect): their harvest of
    souls reaches half again as far, 15 columns.
  - **Soul-mending** (`grave_soul_mending`, after Basic magic; the `soul_mending` tech effect): every 3 seconds each
    gravecaller (one not running, asleep or frozen) mends 8 hit points of the most hurt of their dead within 5 blocks
    (never itself, never the living) for 1 soul; with no souls left it mends nobody. The only mending their dead get in
    the field, and it is drawn as a healer's.
  - **Rise again** (`grave_rise_again`, after Soul-mending; the `rise_again` tech effect): an enemy soldier with life in it
    (not a worker, hero, cart, machine, ship, illusion or wild monster) killed by one of their units within 6 columns of
    one of their gravecallers (any caster of theirs that is one of the dead) rises where it fell, once the dead are
    gone, as a skeleton of theirs, while they have the housing for it. It still gives its soul.
  - **Bone ward** (`grave_bone_ward`, after The reaping; `unit_hp`): their skeletons have a third more hit points.
  - **The Black Crown** (`grave_black_crown`, after The reaping, Basic magic and Smelting) lets them raise their great
    work, **the Necropolis** (`necropolis`), in the deep caves (see Ascendancy and great works).
- **The lich** (`lich`; a hero, one of a kind, trained at the barracks once they know Soul-mending, for 40 stone, 20 iron
  and 120 souls, 40 seconds): a crowned skeleton caster (180 hit points, 16 crushing damage every 2 seconds at 9 blocks,
  splashing 2 blocks, Chasm). Their bone archers within 10 blocks of it shoot a quarter harder and their casters there are
  ready to cast again a third sooner (`volley` 25, `quicken` 50). It never runs, and no healer mends it.
- **Their look** (look only; `scripts/restyle/gravebound.py`, `gravebound` in `scripts/restyle/buildings.py`): every one of
  their soldiers is bare bone with violet soul-fire in its eyes, its owner's colour on a shield, a hood, a caparison or a
  robe: the skeleton with a rusted spear and a round shield, the bone archer hooded with a quiver and a long bow, the grave
  rider a skeleton knight with a lance on a dead horse whose ribs show, the gravecaller robed with a lantern of green
  grave-light, the lich a head taller, crowned, with a soul crystal on its staff. Their town is a graveyard: the house a
  crypt, the town hall a chapel of the dead with a bell spire, the barracks an ossuary stacked with skulls, the
  storehouse a sepulchre with coffins outside, all dark stone and slate, windows lit violet, headstones and iron
  railings about.
- **Their power, The Dead Walk** (`"kind": "graves"`, `PowerSystem.Graves`; see Faction powers): after a 5-second warning
  the ground round the spot splits and up to 10 skeletons claw up out of it (any open ground a unit can stand on within 7
  columns, not water or a building), fighting for 40 seconds before they crumble; and every enemy within 7 columns (but
  heroes, machines, ships and the dead) loses 30 morale at once. It charges on souls spent (40 a hundred, soldiers and
  spells alike) and kills (10 each).
- Everyone's buildings and the rest.
- The numbers are first guesses, to be balanced against the others.

## Dropped relics and the Dusk Staff

Issue #73. A unit that dies bearing a relic or the Dusk Staff drops it in the block where it fell
(`DroppedItemSystem`, `Simulation.Items`).

- **Picking it up**: a unit that comes within 1 block of it (and 1 level) takes it up at once, whoever's
  unit it is, enemies included. A relic goes to a fighting unit (not a worker) without a relic, as at a den;
  the staff to a unit that heals, as at the tree. Units that are beaten or running away, wild monsters and a
  city-state's guards and caravans leave it. The nearest takes it (ties to the lowest id), and gets the
  item's hit points at once. To fetch one, move a unit onto it. A hero has three slots for relics and a hero relic
  goes only to a hero (see Hero relics, below).
- **It lasts**: a dropped item never crumbles. If the ground under it is dug or falls away it falls too,
  and if rubble falls on it it comes up on top.
- **Not dropped**: a beaten monster that is tamed instead of killed keeps what it bears. There is no
  handing an item over on purpose. A mount that is ridden off drops its relic where it stood, so a rider
  without one picks it up. Units taken off the map in test mode (Remove, Clear) take their items with them.
- **In the game**: the item stands over the ground as its pixel icon (the relic's, or Dusk Bloom's for the
  staff), bobbing in a soft light, where you can see.
- **Computer players** (Easy and up; `AI/AiPlayer.Items.cs`, tests in `AiItemTests`) fetch the items they have seen
  lying within 200 columns of their town hall, off the corrupted ground, while no rival soldier they see stands within
  12 columns of it: one unit that can take it up (a fighting unit without a relic, or a healer for the staff) walks
  onto it, their nearest at home that is not hurt or one of their wave within 24 columns that is not fighting (it goes
  back to the wave after). One is out at a time; one that is killed, or has not got there in 2 minutes, gives up, and
  that item is left alone for 10 minutes. All numbers are first guesses for playtesting.

## Hero relics

`src/Sim/Content/RelicDef.cs` (`RelicPowerDef`), `src/Sim/Units/CombatSystem.Relics.cs`, `Simulation.RelicsOf`/`CanBear`/`GiveRelic`
(tests in `HeroRelicTests.cs`, relics in `data/relics.json`). Heroes carry relics worth hunting for, and some of them change
how the hero fights.

- **Three slots**: a hero bears up to three relics (`Simulation.HeroRelicSlots`); any other fighting unit bears one. Every
  relic a unit bears adds its hit points, damage, armour, fear and web, as one always did. A unit takes a relic up into its
  first free slot: at a den, in a ruin, from a quest or off the ground. A hero that falls drops every relic it bore where it
  fell, for anyone to fight over.
- **Hero relics** (`"hero": true`) go only to a hero: a soldier walking over one leaves it lying. A hero relic may have a
  **power** (`"power"`), what it does in a fight:
  - *Quake* (Earthsplitter, the stone giant's): a blow of the bearer's that fells an enemy unit shakes the ground round
    the fallen. Every other enemy within 3 columns takes half the blow (as a splash: no shield stops it) and is staggered
    for 1.5 seconds, neither walking nor striking (machines, ships, heroes and illusions take the blow but keep their feet).
    Then it waits 6 seconds.
  - *Ward* (the Wyrmscale aegis, the cave wyrm's): the first blow or shot (not a splash) that would land on the bearer
    once the ward is ready is turned aside whole, as a shield stops one; then it waits 5 seconds.
  - *Thorns* (the Hydra-hide hauberk, the hydra's): a melee blow that lands on the bearer gives the striker 40% of its
    damage back, at the legs.
  - *Petrify* (the Basilisk's eye, the basilisk's; +20 hit points, +4 damage, +1 armour): every blow the bearer lands
    creeps half the way to stone over whom it strikes (a quarter on a hero; bosses and colossi shrug it off), so two
    make a statue, as the basilisk's stare does: out of the fight, ignored by foes, chipped free by friends. The stone
    lingers 3 seconds after a blow, then falls back off over 10. A statue of the eye's breaks free by itself after 5
    seconds (it never crumbles), or at once if the bearer dies.
  - *Horn* (the Warlord's horn, the warlord's): when the bearer goes for an enemy unit 3 to 16 columns off, it sounds the
    charge for 5 seconds, as a war drummer beats one: its side's units within 7 columns walk 30% faster and the first blow
    each strikes in that time deals 40% more. Then it waits 25 seconds, counted from the call.
  - *Veil* (the Grave-shroud, the necromancer's): the bearer and every unit of its side within 5 columns that has no
    target and has been out of the fight for 2 seconds is hidden as an army lying in wait is: seen only from close by or by
    keen eyes. Striking, or being struck, ends it for that unit for the moment.
- **Where they come from**: each hero relic names the wild monster whose fall drops it (`"drops"`). The first time one of
  that kind is killed (not tamed) in a match, the relic is left lying where it fell (`DroppedItemSystem.Felled`); later
  ones drop nothing. Plain relics still come from dens, ruins and quests as before.
- **Automation**: for a player who lets the game pick their heroes' skills (the hero row's Auto skills button), once a
  second each of their heroes that stands idle, out of the fight and at half its hit points or more walks onto the
  nearest dropped relic it can take up lying where they see within 20 columns, unless an enemy fighter stands within 8
  columns of it (`Automation/AutomationSystem.Relics.cs`). The powers themselves need no orders.
- **Computer players** fetch dropped relics as before (`AI/AiPlayer.Items.cs`); only a hero can be sent for a hero relic,
  and one may leave its wave from twice as far (48 columns) to fetch one. For any relic they send a hero before a
  soldier four times as near (by distance squared) and a soldier of the line, a rider or a caster before a sapper,
  a siege engine or a flyer four times as near (`BearerWeight`).
- **In the game**: a hero's relics turn as small icons over its head; the unit panel's hero line lists them with what
  each power does and when it is ready. A quake throws a ring of dust and earth out from the fallen, a ward flashes a
  pale blue shield, a sounding horn sends gold rings rolling out from its bearer, and your own units under a shroud stand
  in a thin grey mist.
- Test and scripted runs: `relic ID` in `InputScript.cs`; `hero_relics`, `quakes`, `wards_turned`, `relic_thorns`,
  `horns_sounded`, `relic_veiled` in `print`; `scripts/ui-hero-relics-screenshots.sh`. All numbers are first guesses for
  playtesting.

## Old ruins and what they hold

`src/Sim/World/RuinSystem.cs` (tests in `RuinTests`): the broken stone halls the map generator puts up in the
open grassland (`RegionGenerator.PlaceRuins`, 3 per 512 by 512 blocks, 6 on the default map) still hold what their
builders left, and a line of their writing, so the land tells its own story (the design doc's discoveries).

- **Finds** (`data/ruins.json`, `RuinFindDef`): each ruin is given one find at match start, shuffled by the map's
  seed. A find is goods, a relic or both, with a name and the words found with it: a mason's store (150 stone,
  30 iron), a sealed granary (200 food, 60 wood), an old armoury (80 iron, 40 coal), a toolmaker's chest (100
  wood, 60 stone, 40 iron) and a warden's tomb (the **Sunstone circlet**, a relic: +30 hit points, +2 damage, +1
  armour). A find with a relic goes to one ruin at most; once every find is dealt, the further ruins go round the
  ones without a relic.
- **Searching** (`SearchRuinCommand`): any player's units (not beaten, not running away) walk into the ruin, to
  the floor within a column of its middle, and search it while they stand inside its walls (within 3 columns of
  the middle). Each tick each searcher adds a tick of work to its player's search of that ruin, up to 3 of a
  player's at a time; at 12 seconds of work (12 for one unit, 4 for three) the player finds what it holds. An
  order of any other kind, a fight, running away or being beaten stops a unit searching; the work its player has
  done stays, so coming back finishes the rest.
- **Who gets it**: the first player to finish, once a match (two finishing on the same tick: the lower player
  number). Rivals' searches of it end. The goods go into the finder's storage nearest the ruin (none if they have
  no storage). The relic goes to the unit that finished the search if it can bear one (a fighting unit, not a
  worker, without a relic yet); otherwise it is left lying at that unit's feet, for any fighting unit to pick up
  (see "Dropped relics and the Dusk Staff").
- **In the game**: an unsearched ruin you have seen has a carved stone tablet floating over it, in a warm light;
  it is gone once you search it, or once you see that someone else has. Right click on the ruin (its walls, floor
  or fallen stone) sends the selected units to search it; with your units selected within 24 columns of one, a
  "Search the old ruin" button does the same and says how far your search has got. A searching unit's panel says
  "(searching the ruin, 40%)". The find comes up as an alert ("Found a sealed granary in the ruin: 200 food, 60
  wood"); hover it to read the words found with it. Computer players from Easy up search them too, and go looking for them in the fog (see "Ruin parties" under
  the computer players). The classic level leaves ruins be. All numbers are first
  guesses for playtesting.

## Sealed vaults in the deep caves

`src/Sim/World/RegionGenerator.Vaults.cs`, `src/Sim/World/RuinSystem.cs` (tests in `VaultTests`): the old builders
walled up their richest stores far under the land, in the chambers of the lower deep caves, so going below the surface
is worth an army and not only a tunnel.

- **Where** (`RegionGenerator.PlaceVaults`, the last thing a map is built with, from its own random stream so the rest
  of the map is unchanged; `RegionMap.Vaults`, map files from format 7): 2 for every 512 by 512 blocks of map (4 on the
  default map), in the lower deep caves' chambers, never a crawler nest, the heart's chamber or one near it, at least
  150 columns apart and 110 from every start, the fairest chambers first (as near to the furthest start as to the
  nearest). Each is a square stone-brick room 9 across with walls 4 high, a doorway 3 wide, crystal on its corners and
  pillars, a gold-ore altar and fallen stone, on a cleared apron of floor. The cave rock within 16 columns facing the open
  is gold ore one time in five and crystal one time in five (the floor one time in twenty each): rich veins to mine
  once the guards are gone.
- **Guards** (`vault: true` on a lair in `data/units.json`, `ContentDb.VaultGuards`, placed last of all lairs by
  `RuinSystem.PlaceGuards`): 2 vault sentinels, bronze-bound stone guardians (360 hit points, 24 crushing damage every
  2 seconds, heavy armour, slow, no blood) standing at the vault and keeping within 12 columns of it. They sleep
  in the stone until a unit first comes within 14 columns (and 6 levels) of the vault underground, and only then
  step out (`RuinSystem.Dormant`, `Wake`); a sleeping vault counts as guarded, so hearing of it from a surface ruin
  is not enough to open it. Beating both pays
  the usual lair bounty (60 gold, 30 crystal). While either stands the vault cannot be searched: the order is refused,
  and searchers already inside add no work.
- **Finding one** (`RuinSystem.LookForVaults`, `Knows`, `KnownBy`): a vault is hidden from each player until they find it.
  A unit of theirs with rock over its head within 14 columns and 6 levels of it finds it (checked every 8 ticks), and
  searching a surface ruin tells the finder where the nearest vault they do not know of lies (the ruin's writing points
  the way). Either way an alert says so (`GameEventKind.VaultFound`). Vaults are not ancient sites (`RuinSystem.Sites`
  holds those) and count for nothing toward dominion.
- **What they hold** (`"deep": true` in `data/ruins.json`; only vaults get these, surface ruins never): a deep-king's hoard
  (300 gold, 60 crystal, 60 iron), a crystal cutter's cache (200 crystal, 80 gold), a sealed forge (200 iron, 150 coal, 100
  stone) and a deep-king's tomb (120 gold and the **Deepking's hammer**, a relic: +40 hit points, +5 damage, +1 armour).
  Searching works as at a surface ruin once the guards are beaten.
- **Computer players** (`AI/AiPlayer.Vaults.cs`, Normal and Hard): with no wave out, from 12 minutes in, they send a
  delving party of spare soldiers (at least 2, strong enough by their lair odds; Hard keeps a wave's worth at home besides) at the nearest vault they know of within
  320 columns, fight the sentinels and search it; a party that takes 6 minutes gives up and tries again 90 seconds later,
  shunning that vault. Their hunting and ruin parties leave vaults be. Your armies with the goal "clear the lairs" go for
  the sentinels of a vault you know of too.
- **In the game**: a known, unsearched vault has a blue-lit tablet over it while the height slice shows its level. Right
  click on it, or the "Open the sealed vault" button, sends the selected units to search it (greyed while the sentinels
  stand, saying so). The alert that one was found looks there with the slice cut over it. End, or the Below button in the
  height slice panel, cuts the slice just over the feet of your selected units underground (with none selected, over the
  cave under the camera), so a band in the deep caves is seen and ordered as easily as on the land; again turns it off.
  All numbers are first guesses for playtesting.

## Haunted ruins

`src/Sim/World/RuinSystem.Haunts.cs` (tests in `HauntTests`): a few of the old ruins on the surface are haunted by the
restless dead of the people who built them. They hold richer and stranger finds than the rest, and taking one is a fight
that rewards thinking about light and fire more than numbers.

- **Which ruins** (`RuinSystem.PlaceHaunts`, at match setup; the map itself is unchanged): 1 for every 512 by 512 blocks
  of map (2 on the default map), at most a third of the map's ruins and none on a map with fewer than 3, picked from the
  ruins at least 90 columns from every start, the fairest first (as near the furthest start as the nearest). The plain
  finds are dealt to the other ruins in the map's order as before, so the Sunstone circlet is never lost to a haunted one.
- **The wardfires** (`Wardfire`): three cold stone braziers stand round each haunted ruin outside its walls, 7 columns from
  its middle (north, south-east and south-west), on the nearest open ground a unit can stand on.
- **The restless shades** (`restless_shade` in `data/units.json`, `haunt: true` on its lair, `ContentDb.HauntGuards`): pale
  drifting dead in the rags of robes, 70 hit points, quick (5), a chilling touch (8 every 1.25 seconds) that takes 5 morale
  a blow, sight 11, guarding 11 columns round the ruin. They are undead (never tamed, never routing, no blood). Four sleep
  in the stones until a player's unit first comes within 14 columns (and 6 levels) of the ruin, and only then rise
  (`RuinSystem.WakeHaunt`, `GameEventKind.HauntWoken`), so a match where nobody goes near plays as it would without them.
- **How they fight**: weapons pass through them. The blows and shots of anything but a caster deal a shade only 30
  percent (`UnitDef.Incorporeal`, `"incorporeal"` in the data, in `CombatSystem.Damage`), unless the shade stands within 6
  columns of a lit wardfire or on ground lit by a lantern, a fire or lava at night (`RuinSystem.Bared`). A caster's magic
  always lands whole.
- **They rise again**: while any wardfire is dark, a beaten shade rises again from the ruin's floor every 15 seconds
  (`grow` on the lair) up to the full four, so killing them is never enough on its own.
- **Lighting the wardfires**: any player's unit that can search a ruin, standing beside a dark wardfire (within a
  column of it) with no other order, kindles it, even while it fights the dead there; 5 seconds of kindling by one player's units lights it for good
  (`GameEventKind.WardfireLit`). Another player's units kindling it start it again from nothing for their side. With all
  three lit the ruin's dead are laid to rest (`AncientRuin.Laid`): none rise again, and once the last is beaten their lair is
  cleared (60 gold and 20 crystal to whoever beat the last) and the ruin can be searched as any ruin is. Until then the
  search order is refused. The shades go for whoever is in their reach, kindlers too, so the way in is to screen the
  kindlers while the shades are fought in the fires' glow.
- **What they hold** (`"haunted": true` in `data/ruins.json`; only haunted ruins get these, shuffled by the map's seed):
  the oath of the sworn dead (60 gold, and 3 restless shades swear themselves to the finder and stand up beside it as its
  own units, `"shades"`), the chapel's reliquary (120 gold, 60 crystal and the **Wraithlight lantern**, a relic: +40 hit
  points, +5 damage, +1 armour) and the cartographer's crypt (200 gold, 60 iron, and the finder learns where every sealed
  vault in the deep caves lies, `"vaults"`).
- **Computer players** (`AI/AiPlayer.Vaults.cs`, Normal and Hard): their delving parties go to haunted ruins they have
  seen as well as to vaults, weighing the dead at twice their worth while a wardfire is dark; at the ruin the one of the
  party nearest each dark wardfire goes to light it while the rest fight, and they search it once it is clear. Their ruin
  parties and site garrisons leave a haunted ruin alone until its dead are gone, and their hunting parties leave the shades
  to the delves. **Armies** with the goal "clear the lairs" go for a haunted ruin's dead too, and send the free soldier
  nearest each dark wardfire to light it (`ArmySystem.Haunts.cs`).
- **In the game**: a stone brazier stands at each wardfire with a ring of cold blue embers; lit, it burns tall with a pale
  blue-white flame and throws a wide cold light, the flame climbing as it is kindled. Over a haunted ruin whose dead still
  walk floats a pale shade instead of the stone tablet. The shades are drawn pale as mist and drifting off the ground, and
  thicken and sink in a wardfire's glow, where they can be cut down. With units selected near one, the ruin button says
  "Light the wardfires (1 of 3 lit)" and sends the selected unit nearest each dark wardfire to light it; once the dead are
  gone it searches the ruin. A right click on a haunted ruin whose dead still walk does the same, and sends the rest of
  the selection in to fight, so the first thing a player tries is the right one. Alerts say when the dead rise, when each wardfire is lit and what was found. All numbers are
  first guesses for playtesting.

## Lost bands

`src/Sim/World/BandSystem.cs` (tests in `BandTests`, `AiBandTests`): people driven from their homes (a burned village,
a flooded mine, a wood gone grey and silent) camp out in the open country by a fire, waiting for a town to take them
in, and each tells a little of what drove them out, so the land tells its story.

- **Camps** (`BandSystem.Place`, the usual start): 2 for every 512 by 512 blocks of map (4 on the default map, 8 on the
  large one; none on a map under 256 across), on open grassland with no tree within 6 columns, at least 96 columns from every start,
  128 from each other and 32 from the lairs, herds, city-states' towns and old ruins, on open ground level to a block
  for two columns round the fire. Each is given a band from `data/bands.json` (`BandDef`), shuffled by the map's seed,
  going round again once every band is out: a band of woodcutters (3 workers, 60 wood), farmers from a burned village
  (4, 80 food), miners from a flooded mine (3, 40 stone and 30 coal), pilgrims of the old roads (2, 30 food and 10
  gold) and a family of herders (5, 40 food).
- **Talking them round** (`WelcomeBandCommand`): any player's units (not beaten, running away, aboard a ship or an
  illusion) walk to the fire and stand beside it. Each tick a player has a unit within 3 columns of the fire adds a
  tick to that player's talk with the band (one unit is enough; more do not talk faster). At 6 seconds the band is
  willing, and joins at once if the player has room in their houses for all of it; otherwise it waits, the player is
  told once ("... will come once you have room for 3: build houses"), and it joins as soon as there is room while one
  of their units is still at the fire. An order of any other kind, a fight, running away or being beaten stops a unit
  talking; the talk done stays with its player.
- **Joining**: the first player to have the band gets it, once a match. Its people stand up round the fire as workers
  of that player's own faction (automatic if the player's workers are), and the goods it brings go into the player's
  storage nearest the camp (none without storage). Rivals' talks with it end.
- **In the game**: a camp you have seen has two canvas tents and a flickering fire, with the band's sign (a tent by a
  fire) floating over it, until the band joins you or you see that it has gone. Right click on the camp sends the
  selected units to it; with your units selected within 24 columns of one, a **Welcome ...** button does the same,
  says how far the talk has got (or that the band needs room), and its tooltip tells the band's tale. A talking unit's
  panel says "(talking to the band, 40%)". The band joining comes up as an alert ("Pilgrims of the old roads joined
  you: 2 workers, 30 food, 10 gold"); hover it to read their tale.
- **Computer players** (Easy and up; `AI/AiPlayer.Bands.cs`): once one has seen a camp within 200 columns of its town
  hall, off the corrupted ground, with no rival soldier it sees within 12 columns of it and room in its houses for the
  whole band, it sends its nearest unit at home that is not hurt to talk the band round. One unit is out at a time; one
  that dies, stops, loses the room or has not brought the band in within 2 minutes gives up, and that band is left
  alone for 10 minutes. The classic level leaves them be. All numbers are first guesses for playtesting.

## Mercenary companies

A usual match (a map of 256 blocks a side or more) puts the camps of named mercenary companies out in the grassland
and the forests (`MercenarySystem.Place`, 3 for every two 512×512 blocks), away from the starts, ruins, lairs, herds,
towns, lost bands and quest givers. Each is one company from `data/companies.json`, with its own captain, soldiers,
colours, way of fighting, price and temper:

| Company | Captain | Soldiers | Fee | Contract | Fights | Unpaid |
| --- | --- | --- | --- | --- | --- | --- |
| The Iron Ravens | Captain Orla Vane | 4 shields, 4 crossbows | 150 gold | 4 min | hold the line, holding its ground in formation | go home |
| The Red Sashes | Brannoc Redhand | 5 blades, 3 archers | 100 gold | 3 min | aggressive, no formation | turn to raiding |
| The Sandwolf Riders | Yusra Dunewind | 3 lancers, 3 outriders | 170 gold | 200 s | cautious, falling back at 40% | go home |
| The Grey Cowls | Old Maddock | 5 longbows, 3 spears | 120 gold | 4 min | hold the line, falling back at 30% | go home |
| The Ashen Oath | Mother Imra | 4 knights, 2 sisters (healers) | 200 gold | 4 min | hold the line, aggressive stance | go home |

The camp shows three tents in the company's colour, a fire, a banner and the company standing round the fire, with
its price floating over it.

- **Hiring.** Any side that has seen the camp can hire the company for its fee in gold (`HireCompanyCommand`): select
  any units and right click on the camp, or use the **Hire** button with a unit of yours near it. The captain and the
  soldiers the company has stand up at the camp as your own units and your own army, set up the company's way
  (formation, stance, fall back, battle plan) and sent to defend your towns, holding 8 columns out from your nearest
  town hall towards the camp. If you have a general, the army is put under it. They need no houses. Hired soldiers
  take your orders like any others; the army can be given any goal.
- **The captain** is a hero while the company serves: earning renown, learning skills (`data/heroskills.json`) and
  never breaking. Their aura (steadying, volleys, spurs or a blessing) helps the company and your own units near them.
- **Paying on.** The contract runs out after its time; 30 seconds before it does you are warned. Paying the fee again
  (the same button, or a right click on the camp) adds another contract's time, up to two contracts ahead.
- **Buying away.** A rival who has seen the camp can buy a hired company away from you for half again what was last
  paid for it (rounded up to 5 gold): its units change sides where they stand and you are told. The next rival pays
  half again more.
- **Unpaid.** When the contract runs out, a company that goes home stops taking orders and walks back to its camp,
  where it can be hired again. The Red Sashes instead turn on the side that stopped paying: they go wild and attack
  that side's nearest storehouse or town hall for up to 90 seconds, then go home (sooner if half of them fall, their
  captain falls or there is nothing left to raid).
- **Losses.** Soldiers lost come back one at a time at the camp, one every 45 seconds while the company is camped. If
  the captain falls, the company breaks: the rest go home and the company cannot be hired for 5 minutes while it
  mourns.

Computer players from Normal up hire a company when their town is threatened or they have gold to spare (one at a
time, Hard two), pay it on when they are threatened or rich, and Hard buys away a rival's company that is near its
town (`AI/AiPlayer.Companies.cs`). The numbers are first guesses to be tuned in playtests.

## Quests out in the wild

`src/Sim/World/QuestSystem.cs` (tests in `QuestTests`): people met out in the open country who ask for something done,
each with a few lines of story, a clear goal, a marker over it and a reward worth the walk. The quests are data
(`data/quests.json`, `QuestDef`).

- **Givers** (`QuestSystem.Place`, the usual start, placed last of the wild's features so nothing else moves): 3 for
  every 512 by 512 blocks of map (6 on the default map; none on a map under 256 across), on open dry ground in the
  grassland, forest or hills, at least 72 columns from every start, 100 from each other and 24 from the lairs, herds,
  towns, ruins and lost bands. Each is dealt one quest, in an order shuffled by the map's seed; a quest whose goal
  cannot be found from there gives way to the next, and none is dealt twice.
- **Taking one**: any player's unit (not beaten, running away, aboard a ship or an illusion) standing within 3 columns of
  the giver for 3 seconds hears them out, and the quest is that player's (an alert names it and its goal; hover it to
  read the giver's words, which say which way to go). Talk done stays with the player. Any number of players can take
  the same quest; the first to finish it gets the reward, once a match, and everyone else who took it is told it is gone.
- **The goals** (`kind`):
  - **Clear a lair** (`lair`): the nearest lair to the giver of the monsters the quest names (`beasts`), from 24 to 200
    columns away, on the surface, that no other quest asks for. Done when it is cleared (see Monsters) by a player who
    took the quest; if anyone else clears it, the quest is gone. The lair's own reward is paid as usual too.
  - **Rescue a caravan** (`caravan`): a wagon lies stranded 48 to 120 columns from the giver (and 96 from every start),
    with a den of the quest's `guards` and their usual pack beside it. Once that pack is gone (killed, or beaten and
    tamed), a unit of a player who took the quest standing at the wagon for 4 seconds rescues the caravan.
  - **Bring back a relic** (`relic`): the quest's relic, one only quests use, lies out in the wild as a caravan's wagon
    does, by a den of guards. A fighting unit takes it up as any dropped relic (see Dropped relics); done when a unit of a
    player who took the quest bears it to the giver (standing by them takes the quest on the spot if it was not taken
    yet). The bearer keeps the relic. If the relic is gone from the match, so is the quest.
- **The reward**: the quest's goods into the player's storage nearest the giver, and the units it names (`joins`,
  `count`, as the player's own faction's) standing up round the giver; workers among them are automatic if the
  player's workers are. The quests: the Howling Hollow (Old Maren, a shepherd: wolves, werewolves or shade stalkers;
  100 food, 20 gold), the Goring Wood (Brother Tam, a woodsman: boars, hornets, spiders or werewolves; 150 wood and
  2 workers), the Giant's Toll (Hild, a drover: a pass's stone giant; 60 iron, 40 gold), the Drowned Lights (Widow
  Ashby, a reed-cutter: bog horrors, the hydra, a necromancer or giant crabs; 20 crystal, 60 food), the Robbers' Road
  (Garrow, a toll-keeper: bandits, gnolls or pirates; 30 gold and 2 spearmen), the Lost Caravan (Ysolde, a merchant's
  daughter: wolves; 80 food, 80 wood, 60 stone, 30 iron and 2 workers), the Salt Wagon (Pell, a salt-trader: wild
  boars; 25 gold, 60 food and a worker), the Warden's Horn (Edric, the last warden: werewolves guard the **Warden's
  horn**, +30 hit points, +2 damage, its blows taking 4 morale; 30 gold, 10 crystal) and the Pilgrim's Sunwheel
  (Sister Odile, a pilgrim: shade stalkers guard the **Sunwheel amulet**, +40 hit points, +2 armour; 80 food, 20 gold).
- **In the game**: a giver you have seen is a hooded figure with a staff by a lantern on a post, with a parchment
  scroll floating over them while their quest is open and not yet yours. With your units selected within 24 columns of
  one, a **Hear out ...** button sends them over and tells the reward. A caravan's wagon lies tipped on its side among
  spilled crates. Over the goal of every quest you hold floats a gold mark (for a relic, over the relic or whoever bears
  it; once your unit bears it, over the giver). The top bar's quests button ("Quests 2") lists your quests, their goals
  and rewards in its tooltip, and clicking it looks at the next goal. Alerts say when you take a quest, finish one (hover
  for the giver's thanks) or lose one to a rival.
- **Computer players** do not go looking for quests yet; their units can still take one by standing by a giver, and
  finish it as anyone does. All numbers are first guesses for playtesting.

## Discovery techs

`TechDef.Discovery`, `EconomySystem.Discover` and `Discovered` (tests in `DiscoveryTests`): the design doc's discovery techs,
unlocked only by exploring. A tech with `"discovery"` in `data/techs.json` cannot be researched (`ResearchResult.NotDiscovered`)
until the player has made that discovery; after that it is researched like any other tech, at the town hall, for its cost.
A discovery is the player's for the rest of the match (`PlayerEconomy.Discoveries`, in the state hash), and nobody else's.

- **Ruin**: the player's units finish searching an old ruin (see [Old ruins and what they hold](#old-ruins-and-what-they-hold)).
  It opens **Wardens' charts** (30 food, 30 wood, 20 seconds): every old ruin on the map, so every ancient site, comes
  out of the player's fog.
- **Lair**: the player's unit gets the last of a monster lair's pack (Orcs taming it count too). It opens **Beast lore**
  (60 food, 20 wood, 30 seconds): wild monsters leave the player's workers alone. They do not go after them at their
  den, on sight or on their blood trail, so workers can dig, chop and haul beside a lair; they still fight soldiers there,
  and answer a worker that hits one. A monster already after a worker when the research ends keeps after it. A city-state's
  guards are not monsters: they fight as before (they leave workers alone anyway).
- **Town**: the player breaks a city-state's totem and takes the town (see [City-states](#city-states)). It opens **Trail
  maps** (40 food, 10 iron, 20 seconds): every monster lair (the caverns' and the deeps' too, but not dens already used up)
  and every city-state town on the map come out of the player's fog.
- **The rare finds** (issue #154, tests in `RareDiscoveryTests`): three discoveries that are hard to make, each opening a
  tech that gives something big: a large stat boost, a unit or a building.
  - **Giant**: the player's units beat a stone giant guarding a mountain pass (a lair with `pass`; `MonsterSystem.Clear`,
    Orcs taming it count too). It opens **Giant's marrow** (150 food, 40 iron, 60 seconds): every one of the player's
    fighting units (any that can attack and is no worker, caravan, cart or transport ship: `TechEffect.Fighters`,
    `fighters` in the data) has 30% more hit points (`unit_hp` with `percent`), those already in the field too.
  - **Deeps**: one of the player's units sets foot in the deep caves (stands on ground in the deep rock,
    `EconomySystem.DeepGround`; checked every tick, `StepDeepFinds`). A map with no deep rock has no such find. It opens
    **Cave guides** (80 food, 40 wood, 40 seconds): the town hall trains the **delver** (50 food, 20 wood; trained at
    the town hall rather than the barracks so the Deepfolk, whose brood chamber stands in for the barracks, can have it
    too). A light fighter (60 hit points) and a scout: it sees in the dark (night, weather and mist do not shorten its
    sight; underground it sees twice as far: `darkSight`), hears units underground within 16 columns as a listening
    post does (`hearing`), takes no harm from lava's heat, and in the deep caves wild monsters, the deep nests' crawlers
    among them, do not go after it, though they answer it if it hits one (`caveWise`, `MonsterSystem.Spares`).
  - **Crystal**: one of the player's units digs a block of crystal (a worker gathering or a dig area; the cavern walls,
    the deep caves and the wilds' outcrops all hold it). It opens **Crystal lens** (60 stone, 40 wood, 45 seconds): the
    player can build the **crystal lens** (80 stone, 30 wood, 10 crystal), a stone tower. Once every 3 minutes, for 25
    mana, the player aims it anywhere on the map (`GazeCommand`, `EconomySystem.Lens.cs`): the circle of 30 columns
    round that spot is in their sight, through the fog of war and whatever the dark, for 20 seconds, then it is only
    seen ground again. Units underground there are still heard, not seen. A lens that is destroyed or taken ends its
    gaze. Its numbers are `lens` in `data/buildings.json`.
- **Out of the fog** (`reveal` in the data, `VisionSystem.Reveal`): the columns within 8 of each one
  (`EconomySystem.RevealRadius`) that the player has never seen become seen, not in sight: they show on the map as the
  ground was when the match began, with nothing on it, until the player's own units see them. With fog of war off it
  does nothing.
- **In the game**: the player hears of each discovery tech they can now research ("Discovery: Wardens' charts
  can be researched"). In the tech tree (K) a discovery tech not yet discovered says what to do for it ("Search an
  old ruin", "Clear a monster lair", "Take a city-state town", "Beat a stone giant in a mountain pass", "Set foot in
  the deep caves", "Dig a block of crystal"), and its tooltip says so too. With a crystal lens selected, Gaze (Ctrl+G)
  aims it: click where to look. All numbers are first guesses for playtesting.
- **Computer players** (`AiPlayer.InLine`, tests in `AiDiscoveryTests`): every level but Classic researches the discovery
  techs it has opened, in the data's order, as soon as it has its first two techs (Farming and Better tools); Hard saves
  up for them at once. What they reveal is then known to it like anything it has seen, so its ruin and hunting parties
  go for the ruins and lairs they show. With Beast lore it no longer keeps its workers off the trees near a lair.
  The smart levels (`AiPlayer.Lens.cs`): with Crystal lens they keep one crystal lens by the town hall and aim it at where
  a wave is going as it sets out (Hard takes the gaze as its look at their town before a wave); with Cave guides, once a
  rival's great work stands, they keep a delver and send it on ahead of the strike force to the great work. Computer
  players build no shrines, so their mana is what they start with: enough for two gazes.

## Ancient sites and dominion

`src/Sim/World/DominionSystem.cs` (tests in `DominionTests`, `AiSiteTests`): the design doc's second way to win,
Dominion, holding most of the continent's ancient sites at once for a set time. The ancient sites are the map's old
ruins (see [Old ruins and what they hold](#old-ruins-and-what-they-hold)), so the ruins matter after they are searched.
It is played with `Simulation.Dominion` on (set before the first tick, part of the state hash; "dominion 1" in a
command log): ticked on the start screen ("Win by holding the ancient sites") unless switched off, `--dominion` in
the game and the match runner. A map needs at least 3 sites for it to count (`DominionSystem.MinSites`; the
default map has 6).

- **Taking a site**: a player's fighting units (not workers; not beaten, running away or tamed) standing inside a
  ruin's walls (within 3 columns of its middle, as for searching) with no rival's fighting units there claim it.
  After 15 seconds of that (`ClaimTicks`) the site is theirs, whoever held it before. While two sides' fighting
  units are inside, the claim stands still; when no claimant is inside, or another side has it to themselves, it
  starts again from nothing. A site stays held with nobody in it until a rival takes it. A player who is out of
  the match holds nothing.
- **Winning**: a player holding more than half the sites (4 of 6) starts the dominion clock. At 3 minutes
  (`DominionTicks`) they win: every other player still in goes out on that tick (`MatchSystem.WinByDominion`,
  `MatchSystem.ByDominion`). Dropping to half or fewer stops the clock and sets it back to nothing.
- **Computer players** (`AI/AiPlayer.Sites.cs`), from Easy up: from 8 minutes on, with soldiers to spare beyond
  the guard, they send a garrison of 4 to the nearest site they have seen within 240 columns of their town hall
  that they do not hold (no lair they know of close by, and nothing there they see that outweighs the garrison),
  and keep up to 2 garrisons (1 at Easy). A garrison stands inside its site (sent back in when a fight takes it
  out) and comes home when what it sees round the site outweighs it, leaving that site alone for 10 minutes.
  When a rival's dominion clock runs, everyone they can spare goes to take back the rival's site nearest their
  town hall; once it is won back, 4 of them stay on as its garrison. The classic level leaves sites be.
- **In the game**: each site you have seen flies a banner on a tall pole in a corner of its floor, in its
  holder's colour (pale while nobody holds it), with a line over it while a side is taking it ("Orcs taking 40%").
  The top bar's sites button says how many you hold ("Sites 1/6") or, while a dominion clock runs, who wins in
  how long ("Orcs win in 2:31"); its tooltip lists what everyone holds, and clicking it looks at the next site.
  Alerts say when you take a site, lose one, or someone starts the dominion clock; the end of match panel says
  when a match was won by holding the sites. All numbers are first guesses for playtesting.

## Ascendancy and great works

`src/Sim/World/AscendancySystem.cs` (tests in `AscendancyTests`): the design doc's third way to win, Ascendancy:
finish a faction's final tech and great work deep in the most dangerous ground. It is always on: the price of
entry is the tech, the goods and the trip into the deep caves.

- **The final tech**: each faction has one, researched at the town hall once the faction's other techs are done.
  The Settlers' **Legends' lore** needs Drilled ranks and Craft guilds; the Orcs' **Beast-king's rite** needs Beast
  pens, War drums and Smelting. Both cost 200 food, 150 stone and 30 iron and take 90 seconds.
- **The great work** (kind `great_work` in `data/buildings.json`): the Settlers' **Hall of Legends** (stone with a
  tiled roof) and the Orcs' **Beast Throne** (stone with a thatched roof), each 7 by 7, 150 stone, 150 cut stone (from a mason's yard, see Economy), 150 wood, 40 iron,
  30 crystal and 30 gold, 300 seconds of one worker's building, as sturdy as any stone building. It must stand
  in the deep caves: on ground in the deep rock under the land (`EconomySystem.DeepGround`, below layer 64 on the
  default map; a map with no deep rock has no ground for one). Elsewhere it does not fit (`PlaceResult.NotDeep`; the
  ghost says it must stand in the deep caves). The chambers' floors are rough and their mushrooms and spikes are in
  the way, so a hall is usually dug out first. It is placed at the level the cursor is on (with the height slice
  cutting the land over the cave away), not on top of the ground: `BuildCommand` and `PlanCommand` carry that level
  (`Y`), and the footprint's ground is the standing level nearest it in each column (`CanPlace`'s `level`). A player has one at a time, built, being built or planned
  (`PlaceResult.OnlyOne`).
- **Winning**: everyone is told when a player begins one (its site is laid; a plan does not count) and where. When it
  is finished its clock starts and everyone is told again: if it still stands 5 minutes later
  (`AscendancyTicks`, the tick it was finished on counting as the first) and its owner is still in, they win, and
  every other player still in goes out on that tick (`MatchSystem.WinByAscendancy`, `MatchSystem.ByAscendancy`).
  Brought down before then (it is fought like any building: blows, sappers, collapse), the clock goes with it,
  and a new one starts again from nothing; everyone is told that too. With two finished, the one finished first
  wins.
- **Computer players** (`AI/AiPlayer.GreatWorks.cs`), from Easy up: while a rival's great work stands finished,
  every soldier at home they can spare goes to bring it down (`AttackBuildingCommand`), keeping only the least guard
  (2) home unless enemy soldiers are near the town hall, and those that strayed are sent at it again every few
  seconds; once it is down they come home. The classic level leaves them be.
- **Computer players' own great works** (`AI/AiPlayer.Ascend.cs`, tests in `AiAscendTests`), from Normal up: from 25
  minutes into the match (Hard 20; `AscendTicks`, `HardAscendTicks`) the final tech is the first thing they research,
  and what it still needs before it, saving up for each. Once it is being researched they pick a hall: the chamber of
  the deep caves' upper level nearest their town hall within 240 columns that they have seen, with no crawler nest
  they have not cleared and no city-state's town within 40 columns, and away from the heart and the corrupted
  ground; in it, the floor within 16 columns of its middle that takes the fewest blocks dug for the great work to
  stand clear, with a column round it as high as a unit for its builders: solid ground under all of it, bumps,
  stumps and spikes no more than 3 high (what diggers on the floor reach) and open cave over them (a giant
  mushroom is felled by its foot), and no water or lava within 3 columns. Four workers (taken off automation) put up a storehouse in the
  chamber by it, for what they dig, then dig it out (see Dig areas: under the land); a chamber whose hall cannot be dug clear in 10 minutes, or with two dig areas, is
  left alone and the next tried. They lay out a mason's yard if they have none and keep a worker cutting stone there
  until they have the great work's cut stone, and save up for the great work (once the hall is dug its cost is kept
  back ahead of everything else they spend on): their market buys the crystal and
  gold they lack, a mountain pass's gold seams are mined for it, and while they wait the diggers dig crystal, then
  gold, from the chamber round the hall. With the tech and the goods they lay it out on the hall's floor and the
  diggers build it; once it stands they go back to their usual work. From the moment the hall is dug until the great
  work is gone, 6 soldiers (Hard 8) they can spare beyond the guard stand before its front. Easy does not build great works.
- **In the game**: the top bar's crown button shows the great work nearest winning ("Orcs win in 4:12") or, before
  one is finished, who is building one ("Building the Hall of Legends"); clicking it, or a great work's alert, looks
  at it, with the height slice cutting the land over it away. The end of match panel says when a match was won by a
  great work. All numbers are first guesses for playtesting.

## The dark power (the Awakening)

`src/Sim/World/AwakeningSystem.cs` (tests in `AwakeningTests`): the design doc's Awakening phase. Something sleeps
under the heart of the continent, and late in the match it wakes and turns on every faction alike. It is a match
option (`Simulation.Awakening`, the start screen's "The dark power wakes", ticked unless `--awakening=off`; "awakening 1"
in a replay's header); off, it sleeps all match. All numbers are first guesses for playtesting.

- **The heart**: it lies in the deep caves' chamber nearest the middle of the map, on their lower level (on a map
  with no deep caves, under the middle of the map). The ground over it is the **Heartscar**.
- **Waking**: three stages. The first comes 45 minutes into the match (`FirstStageTicks`), and each other one 15
  minutes after the one before (`StageGapTicks`); everyone is warned 2 minutes before the first ("The ground trembles
  at the heart of the land") and told as each stage comes. **Digging into it wakes it sooner**: every block taken
  out (dug, blasted or fallen) within 48 columns of the heart and no more than 12 levels over it brings the next
  stage 2 seconds nearer (`UnrestTicks`), so a thousand blocks dug round it bring it 33 minutes sooner.
- **Corrupted ground**: from the first stage the Heartscar's ground turns corrupt, creeping out from the column over
  the heart one column a second to a 32nd of the map's width at the first stage, a 16th at the second and a 10th at
  the third (24, 48 and 76 columns on the default map), with a ragged edge. A player's unit on it, or no more than 6
  levels under its ground, loses 2 hit points every 2 seconds; monsters do not mind it.
- **Broods**: at each stage, and every 4 minutes after while it is awake, a brood of corrupted beasts claws up out
  of the Heartscar for every player still in, and goes for that player's town hall nearest the heart (with none
  left, their building nearest), fighting everything on the way; once within 10 columns of it they batter it, and
  when it is down they go for the next of that player's buildings. A player with 16 beasts after them already gets
  no new brood. What rises is data (`awakening`, the stage a beast first rises at, and `brood`, how many in each, in
  `data/units.json`):
  - **Blight hound** (from the first stage, 4 a brood): 90 hit points, quick (6.5), slashing bites, follows blood.
  - **Blight brute** (from the second, 2 a brood): 320 hit points, slow, crushing fists, armoured.
  - **Blight horror** (at the third, 1 a brood): 700 hit points, slow, crushing blows with a splash, heavily
    armoured, and it heals 1% of its hit points a second even in a fight.
- **Bounty**: the beasts are wild monsters (Orcs beat them rather than kill them, and can keep them), and each pays
  its `bounty` into the storage nearest it of the player whose unit got it: 2 crystal a hound, 6 a brute, 15 crystal
  and 10 gold a horror.
- **In the game**: the top bar's dark power button counts down to its waking ("The dark power wakes in 44:12"), then
  says its stage and how long to the next ("Dark power 2 of 3: grows in 14:53"), framed red once it is awake; its
  tooltip says how much digging has woken it sooner, and clicking it looks at the Heartscar. Corrupted ground is drawn
  black-violet with glowing veins that pulse and thicken towards the heart, and a violet light burns over the heart.
  The beasts are black with violet veins and ember eyes. `--awaken=N` starts a match with it at stage N.
- **Computer players** fight the broods as they fight any attacker. From Easy up they dig nothing near the heart,
  keep off the corrupted ground once it wakes and walk their units off it (see The Heartscar under the computer
  players).

## Omens of the waking

`src/Sim/World/OmenSystem.cs` (tests in `OmenTests`, issue #384): the design doc's "world events that escalate as the
dark power wakes", filling the long middle of the match before it does. With the Awakening on, from **12 minutes** into
the match (`FirstOmenTicks`) until the dark power's warning, an omen comes every **7 minutes** (`OmenGapTicks`) and up
to 2 minutes later (`JitterTicks`, by the map's seed). Every player still in is told as an alert in the dark power's
violet ("Omen: a star falls from the sky: 12 blocks of crystal lie in its crater"); hover it to read a line of the
land's story, click it to look there. The omens are data (`data/omens.json`, `OmenDef`), dealt in an order shuffled by
the map's seed and round again once each has come; one that cannot come now gives way to the next. Each comes stronger
than the one before: `grow` more for each omen already come. Once the dark power stirs, no more come (its broods take
over). All numbers are first guesses for playtesting.

- **A falling star** (`star`): it is seen streaking down the sky for 3 seconds (`StarFallTicks`) onto open ground at
  least 64 columns from every start (`StartGap`), 24 from every building and town (`BuildingGap`), well away from the
  heart, the map's edge, water and trees. It blasts a crater 4 columns round (`radius`), a block deep at the edge and
  deeper toward the middle, and everyone in it loses 40 hit points (`damage`, by no one). Crystal lies in the crater's
  floor, the columns nearest the middle first: 12 blocks the first time, 4 more for each omen before it. Everyone is
  told where it fell, so it is a race to dig it.
- **Beasts flee the heart** (`flight`): a pack bursts up out of the Heartscar and runs out to make a new den in open
  country, at least 64 columns from the heart and every start and away from buildings and other lairs
  (`MonsterSystem.Flee`, `FleeDenFits`). The first flight sends wolves, the next wild boars, and round again
  (`beasts`); the pack is its monster's usual pack and one more for each omen before it. The den is a lair like any
  other of its monster's: it roams and grows back, and clearing it pays its reward and opens Beast lore, but it spreads
  no further. It fights whatever it meets on its way out.
- **Folk flee the heart** (`refugees`): a new lost band camps in the open country (`BandSystem.PlaceOmen`), 64 columns
  from every start and 24 from every building, on open, level, dry ground: 4 folk fleeing the heart of the land with
  60 food and 10 crystal (`heartland_folk` in `data/bands.json`, a band with `"omen": true`, which never camps out at
  the start). Anyone can talk them round as any lost band (see [Lost bands](#lost-bands)).
- **An eclipse** (`eclipse`): only with day and night on, and only by day: the sun goes dark for **90 seconds**
  (`Conditions.Eclipse`, `Eclipsed`) and every rule counts it as night: units see as far as at night, shots miss as at
  night, lanterns and fires light the ground, Clan Kage is out of the daylight, the Fey's moonlight heals and their
  wisps strike harder, Elves' starsight counts. The sky darkens over 4 seconds to a black sun over a deep violet sky
  and a dull red horizon, and brightens again at its end.
- **In the game**: the dark power button's tooltip says when the next omen comes. In test mode the World page's Omens
  buttons call one at once (`SandboxOmenCommand`), and `--omen=ID` calls one 5 seconds into a match.

## World events

`src/Sim/World/WorldEventSystem.cs` (tests in `WorldEventTests`, computer players in `AiWorldEventTests`): now and then
something happens to the whole land that changes what everyone wants for a while. Unlike the omens, they come with or
without the Awakening, and each is **announced ahead** to every player still in, as an amber alert and on the world
event button in the top bar, with how long until it starts, so every side gets the same warning. Where one happens is
picked to be **fair**: the open ground (dry, level, no trees, away from the map's edge, at least 64 columns from every
start (a sixth of the map's side on small maps), 24 from every building and town, and away from the heart with the
Awakening on) whose distances to every player's first town hall are most even, the one nearest the middle of them
among those within 6 columns of the most even (`FairSpot`, `FairSlack`). The marked spot shows through the fog. They
are the match setting **World events** (start screen, ticked by default; `--events[=off]`), off in Survival and the
story missions.

- **When**: the first is announced **15 minutes** into the match (`FirstTicks`); the next **9 minutes** after the last
  ended (`GapTicks`), up to 3 minutes later by the map's seed (`JitterTicks`). Only one is coming or on at a time. They
  come in an order shuffled by the map's seed, round again once each has come; one with no ground for it gives way to
  the next. Each ends at its time, or sooner once what it brought is used up, and leaves nothing behind but what was
  won: the herd walks off the map, the fair packs up. The events are data (`data/events.json`, `WorldEventDef`); all
  numbers are first guesses for playtesting.
- **A great star falls** (`starfall`, warned 90 seconds ahead): the spot is marked from the warning; it is seen
  streaking down the sky for its last 3 seconds, twice an omen star's size, and blasts a crater 5 columns round
  (`radius`), everyone in it losing 60 hit points (`damage`, by no one). Its floor holds **40 gold ore and 24 crystal**
  (`lode`), the columns nearest the middle first. The event lasts 5 minutes or until the lode is dug out; what is left
  then stays as ordinary ore. A race to dig it, and a place to fight over.
- **A great herd of elk crosses the land** (`migration`, warned 60 seconds ahead): 14 elk (`count`, the `elk` monster
  in `data/units.json`: 90 hit points (120 at first; lowered after playtests, when hunting parties too often broke off against a band), quick, horns that gore) come in bands of 4 every 12 seconds (`BandSize`,
  `BandTicks`) from one edge of the map, through the fair spot between the towns, to the opposite edge, crossing the
  line between the first two towns (or at an eighth of a turn from it), neither end within a sixth of the map's side of any town (`Crossing`), then leave the map. They belong to the wild and keep to their path, but **an elk
  hurt turns its herd within 10 columns on its hunter** for 8 seconds (`AngryReach`, `AngryTicks`). Each elk killed
  pays its bounty, 60 food and 2 gold, into the killer's nearest storage. The event lasts 5 minutes or until the whole
  herd has come and gone.
- **A blood moon rises** (`blood_moon`, warned 60 seconds ahead): for 3 minutes the wild's beasts strike half again as
  hard (`percent`, `MonsterDamagePercent`, in `CombatSystem.AttackOf`), come out after intruders twice as far from
  their dens and follow them further (`guard`, `GuardPercent`, in `MonsterSystem`), and a lair cleared while it is up
  pays **twice its reward** (`reward`, `RewardPercent`, in `MonsterSystem.Clear`). The light goes red while it is up.
  A time to keep out of the wilds, or to risk a lair for the spoils.
- **A travelling fair makes camp** (`fair`, warned 90 seconds ahead): for 4 minutes a fair stands on the fair spot.
  Anyone with a unit within 10 columns of it (`radius`, `AtFair`) trades its offers from the top bar, a lot at a time
  (`FairTradeCommand`, Shift+click five): the goods are taken from their storage nearest the fair, and what they get
  goes there. Each offer has so many lots for everyone (`lots`), first come first served: 100 food for 30 iron (4 lots),
  100 wood for 20 gold (4), 80 stone for 20 crystal (3), 20 gold for 30 herbs (3). It packs up early once sold out.
- **A treasure galleon founders at sea** (`wreck`, `WorldEventSystem.Wreck.cs`, `WreckTests`, warned 60 seconds ahead):
  only once a player has a finished dock (nobody else could reach it). It lies out on the open sea (every column within 2
  water at one level, reached by a deep-draft ship from the sea off the map's west edge: never the river, a coast channel
  or a lake), at least 12 columns from the map's edge and 24 from any building, on the spot nearest equally far from the
  players' town halls. For 5 minutes, every 3 seconds (`HaulTicks`) each player's boat with a deck (seats: a ship, a
  schooner, a taken sloop) lying within **4 columns** of it (`radius`) and not held fast by grapples hauls up **10 goods**
  (`count`) of its hoard (**300 gold, then 60 iron**, `lode`) into its owner's storage nearest the wreck. **Nobody hauls
  while a warship hostile to them (a pirate sloop too) lies within 10 columns of it** (`ContestReach`): the enemy has to
  be driven off or sunk first, so fleets fight over it, and the pirates' sloops hunt the boats gathered there. Over once
  the hold is empty, or when its time is up (what is left goes down for good). The wreck is drawn listing in the water,
  masts awry, barrels afloat round it and gold in its hold, settling lower as it is emptied; the top bar counts what is
  left and says when enemy warships are at it. Computer players send their warships, not a party on foot (see Fleet goals
  under Ships and docks).
- **A locust swarm darkens the sky** (`locusts`, `World/WorldEventSystem.Locusts.cs`, `LocustTests`, warned 90 seconds
  ahead): the event's own enemy, a living cloud that takes the food off the land but never hurts a unit or a building.
  It gathers, a thin dark wisp thickening over the marked spot (the fair spot, as far from every town hall as can be)
  while the warning runs down, then rises with a strength of **240** (`strength`) and for up to 4 minutes:
  - **Hunts fields**: once a second it makes for the nearest field (a finished farm, or a grown orchard, of any player's)
    within 256 columns (`HuntReach`) that has a crop on it and that no smoke covers, flying at 3 blocks a second; in a
    gale the wind carries it along too. The owner is told when it turns toward their fields ("The locust swarm is
    heading for your farm"), once for each time it turns to a new player.
  - **Strips them**: settled over its field (within 2 columns of its middle) it feeds for **8 seconds** (`FeedTicks`),
    then the field is stripped bare for **2 minutes** (`StripTicks`, `Building.BareUntil`/`Stripped`): its farmers bring
    nothing in and an orchard bears nothing until it grows again. The swarm grows by 20 for each field (`FieldGain`) and
    moves on to the next; on its way it eats the berry bushes and the foresters' saplings under its middle (3 columns,
    up to 4 a second, 2 strength each). It grows to twice its strength at most.
  - **Fire burns it**: every second each unit of a player's within its reach (**7 columns**, `radius`) whose blows are
    fire (fire pots, mages and other casters, the dragon) or who carries a lit firebrand (`FirebrandCommand`, 1 wood)
    burns **5** of its strength (`BrandBurn`). Arrows and blades barely touch a million insects: every 4 other soldiers
    under it swat 1 a second. So 8 spearmen with firebrands burn a fresh swarm away in 6 seconds; without them it
    takes them two minutes.
  - **Smoke turns it**: a **smudge fire** (`smudge_fire` in `data/buildings.json`, every faction, no tech, 20 wood and
    6 stone, a 2 by 2 ring of stones round a heap of green wood) is banked low until a swarm is announced, then smokes
    over **9 columns** (`smudge`, `BuildingDef.Smudge`), its smoke drifting a third of that downwind in a gale (so it
    goes upwind of the field). A burning building smokes over 5 columns past its walls and burning trees over 3. The
    swarm never settles on a field the smoke covers, and one whose cloud drifts into smoke (its middle within the smoke's
    reach and half its own) drops its field, is driven straight away and burns 8 a second for each smoke it is in (up to
    3).
  - **Harvest early** (`HarvestEarlyCommand`, the field's Harvest early button, only while a swarm is announced or on):
    the crop comes in at once, 2 rounds of a farmer's harvest (12 food) or an orchard's basket into the storage nearest
    it, and the field lies bare for **1 minute** (`EarlyTicks`) with nothing on it for a swarm. Brought in too long before
    the swarm comes, it grows back in time to be eaten.
  - **Over** once it is burned away (`SwarmEnd.Burned`), has stripped **8 fields** (`count`) and flies off gorged, has had
    no field to make for for **30 seconds** (`StarveSeconds`) and flies off hungry, or when its time is up. Everyone is
    told how it went and how much of it their fire burned.
  - **Town governors** (`Automation/AutomationSystem.GovernorLocusts.cs`), while a swarm or where it will rise is within
    200 columns of the hall: they lay a smudge fire by the town's field nearest the swarm that none covers, one at a
    time, up to 4 (`MostSmudges`); bring in early a field the swarm makes for once it is within 24 columns of it with no
    smoke over it (`EarlyReach`); and while it is within 24 columns of the town, light firebrands for up to 8 of the
    town's idle soldiers and town guard and send them at the cloud, following it, standing them down where they stood
    once it is gone.
  - **Computer players** (`AI/AiPlayer.Locusts.cs`): from Easy up they lay smudge fires (up to 3, `AiSmudges`) and bring
    crops in early the same way for the fields within 64 columns of their hall; from Normal up up to 8 of their soldiers
    at home light firebrands and go at a swarm over their fields.
  - **In the game** (`game/scripts/LocustRenderer.cs`): four thousand insects wheeling round the cloud's middle, the
    inner ones faster, rising and dipping in waves, their wings a flicker, a dark shadow sliding over the ground under
    them; over a field it sinks low and churns tight while the rows vanish under it one by one (`FieldRenderer.cs`), and
    a stripped field stands as chewed brown stalks, one harvested early as stubble, until it is sown again. In smoke it
    breaks up and boils upward; when it is over it rises and blows away (burned away, it thins out as it goes). It
    thickens as it feeds and thins as fire burns it, and drones as it flies (`Loop.Swarm`). The smudge fire shows in the
    build menu. `scripts/ui-locust-screenshots.sh`.
- **Computer players** (`AI/AiPlayer.WorldEvents.cs`): from Easy up they walk their units out of a star's blast before
  it lands. From Normal up they answer an event within reach of their town (`EventReach`, nearer to them than to
  their rivals by `EventNearPercent`): a party of up to 10 soldiers (`EventPartyMost`) holds the crater once the star
  has landed while workers dig its lode: 4 (`StarDiggers`) and one more for each 40 columns the ore has to go to their
  nearest storage (`StarDiggerSpan`), up to 10 and a quarter of their workers (`Diggers`). Those diggers dig on after
  the event is over until the ore is all out, and are pulled back to other work while stronger enemy soldiers they can
  see hold the crater (`HoldReach`). A party waits for the herd where its path passes nearest their town hall, off the
  shadowed wilds and away from the lairs they know of (`Perilous`), goes to meet elk within 200 columns of there
  (`MeetReach`) as they come, since the herd strays round woods and water, and hunts the band in front of it while it is
  not outmatched (`HerdOddsPercent`), breaking off when it is and coming home once it is too weak for a band, or once the
  whole herd is past the middle and none of it is within their reach. They walk out ready to fight, since rivals come
  to the same ground. A
  few units walk to the fair and buy each offer they can spare the goods for and want what it gives (`FairParty`,
  `FairWants`). Under a blood moon from Normal up they launch no new wave unless twice as strong as the enemy
  (`MoonHolds`), and weigh every lair half again as dangerous before hunting it. Classic plays on as if nothing
  happened.
- **In the game**: the world event button in the top bar says what is coming and when, then what is left of it and for
  how long; click it to look there, hover it for its story. While the fair is open, its offers are buttons under the top
  bar, greyed until a unit of yours is at it. In test mode the World page's World events buttons announce one at once
  (`SandboxWorldEventCommand`), and `--event=ID` announces one 5 seconds into a match. Replays keep the setting
  (`events 1` in the header, `fair-trade` commands).

## The shadowed wilds

`src/Sim/World/RegionGenerator.Wilds.cs` (`PlaceWilds`), `Conditions.InGloom`, `MonsterSystem.Grow` (tests in
`ShadowedWildsTests`): the design doc's far interior, a perilous biome round the middle of the continent, over the
Heartscar. All numbers are first guesses for playtesting.

- **Where**: every grassland and forest column within 48 columns of the middle of the map (on a 512 map; 72 on
  the default 768 one), with a ragged edge, and at least 120 columns (180) from both starts, is the shadowed wilds
  (`Biome.Wilds`). Hills, swamp, river and beach inside that ring stay as they are, so the middle ford runs through
  it. A map smaller than 384 across (test and scripted maps) has none.
- **The look of the land**: gloom moss (`BlockType.Gloom`), cold and dark blue-green, instead of grass (ground like
  grass in every other way: dug away for nothing, levelled for buildings, saplings root in it); the broad-leaved
  trees and birches in it have blue-black crowns, and gloom pines (taller than other pines, with blue-black
  needles flecked with pale specks that glimmer) stand close together between them. A forester's lodge in the
  wilds plants gloom pines.
- **The gloom**: something standing in the wilds sees 60% as far as it would outside (`Conditions.GloomSight`),
  at every hour and in every weather, on top of the night's and the weather's, and even with day, night and weather
  off, since it is the ground and not the sky. Ranged shots at a target in the wilds miss 20 in a hundred more
  (`GloomMiss`). Light beats the gloom as it beats the night: within a torch's, a campfire's, a lantern's or
  lava's light (see [Day, night and weather](#day-night-and-weather)) units see as far as ever and shots land as
  they would outside, so lights in the wilds burn by day too.
- **Shadow crystal**: four outcrops of crystal (`BlockType.Crystal`) for each 512 by 512 blocks of map (eight on
  the default map) stand on level gloom moss, at least 24 columns apart and off the river's banks: a mound three
  columns across with a spire four blocks tall in its middle, 34 blocks of crystal in all, two layers of it in the
  ground. It is the only crystal on the surface: workers dig it as they dig it in the caves, for crystal to channel
  into mana.
- **Shade stalkers**: corrupted beasts touched by the dark power, in dens in the wilds (two for each 512 by 512
  blocks of map, four on the default map; `shade_stalker` in `data/units.json`, `"biome": "wilds"`). A stalker is a
  gaunt blue-black wolf: 110 hit points, quick (6.5), slashing bites, sees 11, follows blood. A den starts with a
  pack of 3 that guards 12 columns round it, but **the pack grows the longer it is left**: every 150 seconds while
  the den stands another stalker is born at it (`"grow": 150`), up to 9 (`"growTo": 9`), so a den cleared early is
  cheap and one left for half an hour is a war. Six spearmen clear a fresh den; the same six cannot clear one left 15
  minutes. Clearing a den pays 40 crystal and 20 gold (to a side that does not tame monsters), and either faction
  takes up the **shade pelt** from its den (a relic: +3 damage, +1 armour). Orcs beat stalkers as they beat any
  monster, and keep them.
- **In the game**: the stalkers have their own model (a big blue-black wolf with a grey-blue mane and pale eyes)
  and the shade pelt its own icon.

## The frontier of the large and vast maps

`src/Sim/Units/MonsterSystem.Frontier.cs` (`PlaceFrontier`, last of all in `Simulation.SpawnCities`; tests in
`FrontierTests`): a map bigger than the default one (the large 1024 map and the vast 1536 one, `RegionGenerator.VastSize`)
is more perilous the further you go from the towns, and richer. The default map and smaller ones have no frontier and
play as they always did. All numbers are first guesses for playtesting.

- **Where**: every column at least 360 columns from every start (`FrontierGap`). On the large map with four sides it
  is the far corners and the middle; on the vast map most of the land.
- **Raiding camps stay out of the towns' laps**: a raiding monster (gnoll war camps, harpy eyries, rockmaw pits) gets
  more camps on a bigger map, but only as many are put in reach of the starts as each start gets on the default map with
  two sides (at least one a start; `AimedRaidCamps`). The rest go out where no start is within their raid's range: a
  side that settles out there meets them. (Before, every extra camp was put by a start, and on the large map two or
  three camps raided each town from the first minutes.)
- **Elder lairs**: every lair on the land whose den is in the frontier is an elder lair (`Lair.Elder`): half as many
  again of its monster join its pack at the start (rounded up, at least one more), and clearing it pays double its
  monster's reward. Lurkers in pools, hollows, necromancers, warlords, pirate coves and barrows keep their own ways.
- **Motherlodes**: one for each 216,000 columns of land beyond the default map's area (2 on the large map, 8 on the
  vast; `MotherlodeArea`), on nearly level, dry ground in the frontier, at least 120 columns apart: a mound five columns
  across of gold ore over two layers of gold ore in the ground (over 60 blocks of gold), with a spire of crystal three
  blocks tall in its middle. Each is kept by an elder lair of a monster of its biome, its den 9 columns off the lode
  (`KeeperReach`). Gold ore is dug for gold and the crystal for mana, as anywhere.
- **In the game**: the unit panel says a monster is of an elder lair of the frontier. Test and scripted runs:
  `elder_lairs` and `motherlodes` in `print`.

## Natural hazards

`src/Sim/World/HazardSystem.cs` (tests in `WildsTests`, `HazardTests`, `QuicksandTests` and `RockfallTests`, issues #45, #66 and #78): ground that
hurts the units on or near it.

- **Poison bog**: patches of violet sludge (`BlockType.Bog`) on the swamp's dry mud, never near a start.
  Units walk on it, but each second on it costs 3 hit points. Workers dig it away like mud, which makes the
  ground safe. In the game (#78) bubbles swell on it and pop, and a low sickly-green haze lies over it,
  thicker at night and in the mist (a look only: `game/scripts/Ambience.cs`, `PlaceBog`).
- **Lava heat**: a unit within a column of lava, at its feet's level or the one below, loses 6 hit points
  a second.
- **Quicksand** (#78): patches of dark, wet sand (`BlockType.Quicksand`, five columns across) on the dry
  sand at the water's edge on the beaches (and on a river bank low enough for it), never near a start or by a ford, 10 per 512 by
  512 blocks of map. Units walk on it at a third of their speed, and each second on it costs 2 hit points.
  Workers dig it away like sand (it gives nothing); monster lairs are not put on it.
- All three land like falling ground does, by no one: armour does not help and nobody gets the kill. Wild
  monsters are hurt the same. A unit's panel says "(poisoned by the bog)", "(caught in quicksand)" or "(scorched by lava)" while it
  is. The numbers are first guesses for playtesting.
- **Sinkholes** (#66): round lids of pale, cracked crust (`BlockType.Crust`, five columns across) over a
  hollow, on flat grassland, forest and hill ground away from the starts, 12 per 512 by 512 blocks of map.
  The tick a unit stands on one the whole lid gives way: the units on it drop in and lose 20 hit points
  (by no one). The hole is a block deep at its edge and two in its middle, so they climb back out. Workers
  can dig the crust away (it gives nothing); monster lairs are not put on it.
- **Rockfall** (#78): loose rock (`BlockType.LooseRock`, dark weathered boulders: three along the brink and
  one on top) perched on the brink of a cliff at least three blocks high in the hills, over a field of scree
  (`BlockType.Scree`, pale broken stones) at its foot, up to four columns out and two to either side, never
  near a start or the dusk tree, 10 per 512 by 512 blocks of map. The tick a unit steps onto the scree (or
  onto the rocks), every loose rock within four columns of it and up to ten levels above comes away and is
  thrown off the brink to come down where the unit stands: what it hits loses 30 hit points (as from any
  falling ground, by no one), and it lands as stone rubble. Then the scree whose rocks are all gone is plain
  stone. Workers quarry loose rock for stone and dig scree away (it gives nothing); monster lairs are not put
  on either.
- **Floods**: water flows into any opening beside it (`PhysicsSystem`, a block every 5 ticks, down first, never
  up), so breaking the bank between a river, lake or flooded cave and a pit, trench or tunnel dug below its
  level fills that ground to the water's level, to the brim (before, a pit only filled its floor). A unit the water
  rises over (its head under water) is swept out to the nearest ground within 3 columns where its feet stand
  no lower than the water's top over it (up to 5 levels up: it swims for the edge), and loses 10 hit points
  (`PhysicsSystem.FloodDamage`). One with no such ground near (in the middle of a wide flooded pit, or deep in
  a tunnel) stays under and drowns, 10 hit points a second (`HazardSystem.DrownDamage`), and its panel says
  "(drowning)". Wading water one block deep is safe. So sappers tunnelling below a moat, or an army sheltering
  in a dug pit beside a river, can be flooded out (`FloodTests`). A dam's sluice lets the water through when its
  owner chooses (see Dams under Combat).
- **Keeping off**: move orders path around all of them where there is another way (see Moving). Computer
  players (every level) keep their workers off them too: they never send wood cutters to a tree whose work
  spot is hazard ground, nor lay out a building whose footprint, or the ring round it where its builders
  stand, has any (`HazardSystem.HazardNear`), and Hard digs no quarry within a lava's heat.
- **Alert**: a unit of yours killed by the ground alone raises an alert, "Your worker died in the poison
  bog", "was dragged under by quicksand", "burned beside the lava", "fell into a sinkhole", "was crushed by falling rocks" or "drowned in a flood" (`GameEventKind.UnitLostToHazard`).

## Forest fires

`src/Sim/World/FireSystem.cs` (stepped with the hazards; tests in `FireTests`): trees burn, and in dry weather a
fire runs through a forest. All the numbers are first guesses for playtesting.

- **Lighting a fire.** Select workers or soldiers (not machines, boats, carts or caravans) and click a tree with the
  set-fire tool (`KindleCommand`, Ctrl+I): one walks to it, works at it 3 seconds, and its trunk catches a block up
  from its foot. Nobody can light a fire in rain or a storm; a unit that gets there as the rain comes gives up. The
  **siege engineer's fire pots** (`ignites` in `data/units.json`) set alight every block of tree within a block of
  where they land, so shelling an army in a wood sets the wood burning. The dusk tree and giant mushrooms do not burn.
- **Burning.** A block of leaves burns 6 seconds and a block of trunk 10, then it is gone, but for the foot of each
  trunk, which is left a **charred stump** (`BlockType.CharredWood`, black). Workers dig a stump for 2 coal
  (charcoal), so a burnt forest is a coal field.
  Automatic workers count stumps as coal: they dig them, like coal seams, once there is a smelter (or
  whenever coal is on their priority list), moving on to the stumps round each.
- **Spreading.** Once a second every burning block sets alight each block of tree within a column of it (a level below
  to two above) with a chance of 30% for leaves and 15% for trunk, the trunk over or under a burning trunk 50%, twice
  as likely for what is above it (fire climbs), and leaves two columns off 6% (sparks jump a small gap). So the
  crowns of a forest carry a fire on, and a lone tree six columns from the next is safe.
- **Weather.** The chance is the weather's share of it: all of it on a clear day, three quarters cloudy, two fifths
  in fog, none in rain or a storm, less the ground's wetness in percent (see Wet ground under
  [Day, night and weather](#day-night-and-weather)), so the woods are slow to catch for hours after rain. Rain puts
  out a quarter of the burning blocks each second, a storm half. With day, night and weather off it is always a clear,
  dry day.
- **Harm.** A unit with a burning block within a column of it, from the level under its feet to two above, loses 6
  hit points a second, by no one (as a hazard: armour does not help; wild monsters too). Its panel says "(burning in
  the fire)", and a unit of yours killed by it raises "Your worker burned in a forest fire". A building with timber,
  thatch, stakes, a frame, a door, a gate, floorboards or living wood beside a burning block takes 8 damage a second
  (once a second however many blocks burn by it), by whoever lit the fire; stone walls, towers and houses of stone
  do not burn.
- **Wells.** A well (12 stone, 4 wood, no tech, every faction; a stone ring two columns across round dark water, with a
  timber frame, a winch and a bucket over it) puts out fires near it once it is dug: each burning block within 10
  columns of its middle goes out with a chance of 40% a second, whatever the weather, and is left soaked, too wet to
  catch again for 30 seconds (`FireSystem.WellDouse`, `SoakSeconds`, `douse` in `data/buildings.json`). It works
  whoever's well it is and whoever lit the fire, so a fire running into a town with a well dies down within a few
  seconds and the wooden buildings beside it are scorched less. Rain still does the most; a well is for the dry
  days. A well under construction or only planned does nothing. Its tooltip says so, and the soaked blocks are part
  of the state hash.
- **Wells for computer players** (`src/Sim/AI/AiPlayer.Wells.cs`, tests in `AiWellTests`), from Easy up: once a fire has
  burned within 40 columns of its town hall and it has a finished barracks, it digs a well by its town hall, whose reach
  takes in the hall, as soon as it can pay. After a second such fire it digs one more by its wooden building (timber or
  thatch in its walls or roof) nearest the hall that no well of its reaches, only while it has three times the price in
  hand: two wells at most, one at a time. Hard lays them out like the rest of its town, only while the town is calm.
  Classic never does.
- **In the game** (`game/scripts/Ambience.cs`, `AddForestFires`): a big flickering flame on every burning block open
  to the air that you can see, smoke from some, and at night they light the ground round them.
- **Computer players** (`src/Sim/AI/AiPlayer.Fire.cs`, tests in `AiFireTests`), from Normal up, set woods alight by
  their rivals in dry weather (a clear or cloudy day, the ground no more than 40% wet). A grove is the trees whose
  trunks stand within 6 columns of each other. One is worth burning when the rival wooden buildings it sees within 3
  columns of its trees (3 each) and the rival units it sees standing in it (1 each) come to at least 3, and only if
  none of its own buildings is within 48 columns of the grove (the woods by its town are its wood), no wooden building
  of a side it spares within 6, and none of its own units within 6, and no enemy soldiers are within 32 columns of its
  town hall (its defenders would run into the fire). It sends its nearest soldier within 24 columns to
  the grove's tree nearest that soldier, leaves it out of its army's orders until the job is done, and lights at most
  one fire every 30 seconds. Classic and Easy leave fire alone.
- **Charcoal for computer players** (`src/Sim/AI/AiPlayer.Charcoal.cs`, tests in `CharcoalTests`), from Normal up:
  while one has a finished smelter and less than 40 coal, it keeps up to 2 workers digging the charred stumps it has
  seen within 48 columns of its storage (`FireSystem.Stumps`), the nearest first, none with a fire beside it or a
  rival soldier it sees within 12 columns. It sends idle workers first, then ones digging stone; they move on to the
  stumps round it, and back to other work when the stumps or the need run out. Its automatic workers dig stumps near
  them on their own as well; this sends them out to burnt woods further off, the ones it burnt by its rivals too.
- Whether a block catches or goes out is a hash of the tick, the block and the seed; the burning blocks are part of the
  state hash, and the order is in the command log (`kindle`), so replays burn the same.

## Sacking a town

`src/Sim/Units/CombatSystem.Torches.cs`, `src/Sim/Units/ArmySystem.Sack.cs` and the stalled host in
`src/Sim/AI/AiPlayer.Joint.cs` (`Unstick`); tests in `SackTests`. Once a town's defence is broken, a big army gets through
what is left of it quickly. All the numbers are first guesses for playtesting.

- **Torches.** A player's soldier (melee, not a machine or an illusion) whose blow lands on a rival's finished timber or
  thatch building with **no fighter of that side or an ally within 10 columns** puts a torch to it (`Building.Ablaze`,
  `AblazeBy`). Walls, gates, towers, bridges, posts, fields, pens, quarries and hive mounds never take one: breaching
  is for rams, sappers and ladders. Nothing burns in rain or a storm, or within a well's reach.
- **Burning.** A building burns for **40 seconds**, losing 3% of its hit points a second (at least 8, at most 25, so a
  house burns down and a town hall loses about a third of its strength), through `CombatSystem.Scorch`, so it is
  damage like a forest fire's and the attacker is credited. Rain or a storm can put it out, and so can a well in reach,
  with the same chances as a forest fire. A burning building is lit afresh by the next blow once the fire is out.
  While it burns, flames stand at the holes the fire and the blows have made in it as well as on its roof, and when it
  falls it burns down as a wreck, from the roof, leaving charcoal (see "It burns down", under Buildings in
  [Combat](#combat)).
- **Spreading.** Each second a burning building has a **12% chance** to set alight each undefended timber neighbour
  within 2 columns of it. Defenders coming back stop the spread but not the fire.
- **A big army spreads out.** An army attacking a town with more than **12** soldiers and no enemy fighters left
  within the town's 24 columns no longer queues at one building: at most half of it (at least 12) and all its machines
  keep hitting the target, and the rest go **4 to a building** at the nearest other buildings of the town they have
  seen (`ArmySystem.Sack`, `SackSent`). Smaller armies keep to one building as before.
- **A stalled host.** A computer player's joint attack in its final push that has made no ground (8 columns or more)
  toward its target for **3 minutes** while still more than 40 columns from it is broken up into an ordinary wave
  attacking the same town (`AiPlayer.Unstick`), which finds its own way in.
- Tests of other rules about blows on buildings turn torches off (`CombatSystem.Torching`).
- In the game burning buildings show flames over the roof and thick smoke (`Ambience.AddBuildingFire`), catching for
  the first 4 seconds and dying down over the last 8; `torches_lit`, `fires_spread`, `ablaze` and `sack_sent` in
  `print`; `scripts/ui-sack-screenshots.sh`.

## Lightning

`src/Sim/World/LightningSystem.cs` (stepped with the hazards; tests in `LightningTests`): in a storm, bolts of lightning
strike what stands tallest, and a lightning rod takes them harmlessly. All the numbers are first guesses for playtesting.

- **When.** Only with day, night and weather on, and only while the weather is a storm. Once a second, each stretch of
  256 by 256 columns of map has a 12% chance of a bolt (about one a second over the whole standard map, so a storm of an
  hour or more of the day brings dozens).
- **Where.** A bolt aims at a column and comes down on the highest thing within 8 columns of it: the top of a tower, a
  tall tree, a hilltop. Of equally high ones, the nearest to where it aimed. So towers and tall trees draw it, and a
  town on open low ground is struck less.
- **What it does.** A tree it strikes catches fire, storm or not (the storm's rain may well put it out again: see
  [Forest fires](#forest-fires)). A building it strikes takes 80 damage, by no one (its owner hears "Lightning struck
  your stone tower", not "under attack"). Every unit within a column of the struck column, on it or up to 8 levels
  below its top (archers on a tower's deck, soldiers sheltering under a tree), loses 40 hit points, by no one: armour
  does not help, wild monsters too. Its owner hears "Lightning struck your units", and a unit it kills raises "Your
  spearman was struck by lightning".
- **Lightning rods.** A lightning rod (6 stone, 2 iron, no tech; a stone post six blocks high with an iron rod on top)
  draws to itself every bolt that aims within 14 columns of it once it is finished: the bolt runs down the rod into the
  ground and harms nothing. The nearest rod takes it. One or two by the town hall and the towers keep a town safe.
- **Computer players** (`src/Sim/AI/AiPlayer.Rods.cs`, tests in `AiRodTests`), from Easy up: once one has lived
  through a storm and has a finished barracks, it puts up a rod by its town hall, in the hall's reach, as soon as it can
  pay. After its second storm it also puts rods by its tall buildings (6 levels or more: towers, a keep, a great work)
  that no rod of its own reaches, three rods at most, one at a time, and only while it has three times the price in
  hand, so soldiers and walls come first. Hard lays them out like the rest of its town, only while the town is calm.
  Without weather it builds none; Classic never does.
- **In the game** (`game/scripts/Ambience.cs`, `UpdateBolt`, `DrawRods`): a jagged white bolt with forks from the
  clouds to what it struck, on ground you see, for a few ticks, and the sky flashes with it; an iron rod and prongs on
  each lightning rod's post.
- **Test mode**: `SandboxLightningCommand` calls a bolt down on a column whatever the weather (`lightning X,Z` in
  scripted input; `scripts/ui-lightning-screenshots.sh`).
- Whether and where a bolt falls is a hash of the tick and the seed, so every machine and replay agrees; the bolts struck
  are part of the state hash.

## City-states

`src/Sim/Economy/CityStateSystem.cs`: towns of other races, too small to win, that trade with everyone
and are won by force. There are six, the goblins, the ogres, the kobolds, the trolls, the centaurs and the merfolk
(`data/citystates.json`); everything below holds for all of them, with the goblins' numbers unless the ogres',
the kobolds', the trolls', the centaurs' or the merfolk's section says otherwise.

- **The town**: at match start each city-state gets a town about as far from every start area as from
  the others (on a 512 map about 96 blocks from their middle, where the ground allows): a levelled
  15×15 square with four stone huts around a market, and the goblins' totem on the market (a 3×3 stone
  plinth with a carved pole, 7 high). Nobody can build on the square, though its blocks can be dug like
  any others. Its own wolf lair lies 24 to 36 blocks further out, so the start areas reach the town
  before its lair. Each further town is placed the same way, but also kept about one and a half times
  that distance (144 blocks on a 512 map) from the towns placed before it, so the towns spread round the
  middle, and never nearer a start than that; it may lie up to two and a half times that distance from the
  middle of the starts, as the fair ground nearer in may be taken, and where the ground allows no fair spot
  it lies somewhat nearer one start. No town goes within 36 blocks of the dusk tree's warden.
- **The totem** (`goblin_totem` in `buildings.json`): attacked like any building (right-click it with
  soldiers). Whoever breaks it holds the town, and it stands again 5 seconds later in their colour.
  Breaking a held town's totem takes the town over. Your own units do not attack your totem.
- **Guards**: six goblins (three cutthroats, three slingers) stand round the market. They belong to
  whoever holds the town (the wild side while nobody does), take no orders, need no housing and eat
  nothing. They fight soldiers that come within 4 columns of the square, never workers or caravans, so
  anyone can walk through and trade. Soldiers do not pick a fight with neutral guards on their own (they
  answer one that hits them). A guard that chased a soldier out walks back to its post, and a fallen
  guard is replaced every 45 seconds.
- **Vassals**: while you hold the town its guards fight your enemies' soldiers there, it sends you a
  tribute caravan with 10 gold every minute (to your first town hall, and the caravan goes home after;
  it can be killed on the way), you alone can hire its mercenaries (`HireCommand`): goblin cutthroats
  (quick blades) and slingers, paid for in food and gold (see Gold under Economy), at most 6 ready at a time and one more every 30
  seconds, stepping out at the market and needing room in your housing; and your caravans earn 50% more
  there.
- **Goblin gadgets: the keg bomber** (the design doc's "cheap gadgets" from the goblins; `goblin_bomber` in
  `data/units.json`, `"keg"` and `UnitDef.Keg`, `CombatSystem.Kegs.cs`, `KegTests`): the goblins' holder can also hire
  keg bombers (20 food, 10 wood and 15 gold; 30 hit points, speed 5, a sapper), goblins with a powder keg on their
  back, from the same pool as the other goblins. A bomber goes only at buildings, like a battering ram: it never
  attacks a unit, on its own or when ordered to, and an attack-move walks it past enemies. Right-click an enemy
  building to send it (a wall in its way is broken first, see Breaching). Its first blow there lights the keg, and it
  **blows up**: the building it struck takes 150 damage as a blast (so a thick stone wall, gate or tower topples away
  from it, see Thick walls), every other enemy building with a block within 3 columns of the spot on its target
  nearest the bomber (and within 3 levels) takes 75 as a plain blow, every enemy unit within 3 columns takes a 30-damage crushing blow, the open ground where the bomber stood is
  blown out in a crater reaching 2 blocks, trees there catch fire, and the bomber dies in its own blast. Its own
  side's buildings and units are spared. One bomber is cheap and gone in one go, so a few of them, screened by
  soldiers to get them to the wall, open a breach quickly. Computer players from Easy up hire them while they know of
  an enemy wall or gate (see Siege engines under Computer players). All numbers are first guesses.
- **Healing at the town** (issue #44): while you hold the town, your hurt units within 6 columns of its
  square heal there as at home once out of the fight 10 seconds: 2% of their hit points a second, with
  their wounds bound (`"heal": { "range": 6 }` in `citystates.json`). Other players' units heal there only
  at the usual slow rate.
- **Caravans** (`TradeCommand`): town halls train them (20 food, 40 wood). Right-click a town (or its
  totem) with caravans selected and each fetches 20 food from your storage nearest the town, walks it to
  the market, sells it for 5 iron per 100 blocks between that storage and the town, takes the iron to your
  nearest storage, and goes again. Anyone's caravans can trade, whoever holds the town. Caravans cannot
  fight, and a wolf lair between a start area and the map centre kills one that walks past it alone.
- **Town orders** (`CityStateSystem.Orders.cs`, `"orders"` in `citystates.json`, `TownOrderTests`): every 4 minutes
  (from the match start, each town 30 seconds after the one before it in the data, and after each order is filled
  or runs out) each town's merchants post an order for one of
  their wants, picked from the match seed and never the same good twice running: the goblins want 60 wood, 40 planks
  or 60 stone; the ogres 60 wood, 40 planks or 20 iron; the kobolds 60 wood, 40 coal or 40 planks; the trolls 60
  stone, 40 cut stone or 60 wood; the centaurs 60 stone, 20 iron or 40 planks; the merfolk 60 wood, 40 planks or 60
  stone. It pays 40 to 60 gold (an order of planks 50, cut stone 60), far more than a market gives for the goods, to
  the **first player whose caravans bring it all** to the market. Every player in the match with a caravan is told
  when an order is posted; those who brought some are told when it is filled (and by whom) or runs out. While an order is open, caravans trading at the town (sent by hand
  or automatic) bring the ordered good instead of the one the town buys, a load at a time, while their player can
  spare it (100 kept back, as for automatic caravans) and has not brought (or got on the way) the whole amount;
  every load is still paid for at the market as usual. The reward goes into the filler's storage nearest the market;
  the order then closes for everyone, and others' loads on the road are carried home unsold. An order not filled
  within 2½ minutes runs out. A load takes one caravan one trip, so filling an order in time takes a few caravans:
  a race worth guarding the road for. An idle automatic caravan takes a town with an open order it can bring the
  good for before any other route. An order is never for gold, nor for the good the town buys or sells. The town's
  panel shows the open order, the time left and how much you have brought and have on the way, or when the next
  comes. Computer players send no caravans to the towns, so they do not race for orders yet. All numbers are first guesses for playtesting.
- **In the game**: the top bar has a button per town saying who holds it. It, or a click on the town,
  selects the town: its panel shows the totem's health (or when it stands again), the guards, how to take
  the town, the tribute, what its caravans trade and how many mercenaries are ready, with a Hire button
  per mercenary, for its holder only. The totem is drawn as a carved goblin pole painted in its holder's
  colour (plain while neutral), losing its top as it is knocked down. You hear when you take a town,
  lose one, and when tribute sets out.
- **Computer players** (from Easy up) send a party of 6 soldiers from 6 minutes on, once they have 8
  at home and no wave out: it fights the guards, then breaks the totem, and is tried again 3 minutes
  later if it fails. Holding a town, they hire its goblins when they can.

- **The ogres' hold** (issue #46): a second city-state, placed after the goblins and away from them. Its
  huts are stone with red tile roofs, and its totem is an ogre idol (`ogre_idol`: a stone pillar 8 high on
  a 3×3 plinth, carved with a horned ogre face, painted in the holder's colour). It is guarded by two ogre
  brutes and two ogre hurlers (a fallen one is replaced every 60 seconds), and a stone giant's lair lies
  beyond it.
  Its holder gets 30 stone every minute as tribute, caravans bring back stone there (10 per 100 blocks of
  route) instead of iron, and its holder hires ogres, at most 3 ready at a time and one more every 60
  seconds:
  - **Ogre brute**: 260 hit points, speed 3.5, a club that crushes (18 damage every 1.6 seconds); 120 food
    and 25 gold.
  - **Ogre hurler**: 160 hit points, throws boulders 9 columns that crush (16 damage every 3 seconds, a
    little splash); 120 food, 40 stone and 15 gold.
  - Both **regenerate**: they heal 1% of their hit points every second even in a fight (`"regen"` in
    `units.json`), and out of the fight at that rate or the usual one, whichever is faster.

- **The kobolds' warren** (`"deep": true` in `citystates.json`): a third city-state, dug out of a chamber of the
  deep caves rather than standing in the open, placed last. Its chamber is one of the upper level's that is not a
  nest's (see the deep caves under Monsters), at least one and a half times the usual distance (216 blocks on the
  default map) from every start, scored as the other towns' sites are (fair to the starts, about the usual
  distance from their middle, away from the towns already placed), from which a unit can walk up to the open (the
  shafts, tunnels and ramps of the deep caves). There the kobolds dug a square hall into the rock: the same 15 by 15
  square at the chamber's floor, paved with stone (`"ground"`), the rock cleared 8 high over it and the giant
  mushrooms in it gone, a pool in its floor filled; the chamber must have no water or lava beside the square or
  over the hall, no tree in it, and the land more than 4 layers over the hall. Its four huts are stone brick, and
  its totem is the **kobold crystal** (`kobold_crystal`: a stone pillar 6 high on a 3×3 plinth, topped with a great
  violet crystal, banded in the holder's colour). It keeps no lair of its own: the deep caves' nests are near
  enough. Five kobolds guard it, three spears and two diggers (a fallen one is replaced every 40 seconds). Its
  holder gets 8 crystal a minute as tribute (walked up out of the caves to the town hall), caravans bring back
  crystal there (2 per 100 blocks of route) for food, and its holder hires kobolds, at most 4 ready at a time and one
  more every 40 seconds, paid partly in crystal:
  - **Kobold digger**: a sapper (40 hit points, speed 4.5, a pick that pierces), so a holder of any faction can
    tunnel and undermine walls with it; 25 food and 5 crystal.
  - **Kobold spear**: line infantry (45 hit points, speed 5, a long spear, reach 1.75, that pierces), with a hide
    shield that stops 15% of the blows from in front; 30 food and 5 crystal.
  - **Only its own level**: a deep town's guards fight soldiers within their reach of the square only within 8
    levels of it, and its healing reaches only that far up or down, so the land far over it is not theirs. Building
    over the warren is allowed (only straight over its crystal is taken), and the wild lairs spread across the map
    do not keep away from it. A map with no deep caves (64 high) has no warren.

- **The troll bridge** (`"crossing": true` and `"toll"` in `citystates.json`): a fourth city-state, placed last, on a
  bank of the river with a stone bridge it built over it. Its site is scored as the other towns' are, but must have
  the river within 6 columns of the square's edge straight out from the market (east, west, south or north, tried in
  that order), with no bank or hill over a climb above the square's level, no tree, building or other town in the
  way, and the far bank within a climb of the square's level within 40 columns. The bridge is three columns wide,
  from the square's edge to the first column on the far bank: a deck of stone brick one under the square's level,
  the headroom over it cleared, with stone brick piers under its edges every 4 columns down to the river bed. It is
  ground, not a building, so it cannot be knocked down by blows (it can be dug), and nobody can build on it or right
  next to it. With no river beside a fair site (a map without one) the town stands like the others, without a bridge.
  Its huts are stone brick with red tile roofs on a square paved with stone, and its totem is the **troll stone** (a
  stone pillar 7 high on a 3×3 plinth, topped with a carved long-nosed troll head hung with bones, banded in the
  holder's colour). It keeps no lair. Four trolls guard it (a fallen one is replaced every 60 seconds), its holder gets
  20 iron a minute as tribute, caravans bring back iron there (6 per 100 blocks of route), and its holder hires trolls,
  at most 3 ready at a time and one more every 60 seconds:
  - **Troll**: heavy infantry, 300 hit points, speed 4, a stone maul that crushes (22 damage every 1.8 seconds), a
    stony hide (armour 2 on the torso, 1 elsewhere); 140 food and 30 gold. It **regenerates** 2% of its hit points a
    second even in a fight, but only out of the daylight (`"nightRegen"` in `units.json`): by night, at dawn and dusk,
    or with anything solid over it (in a cave or a tunnel), never under the open sky by day. With day and night off it
    is always a clear day, which changes nothing, and trolls regenerate as ogres do.
  - **The toll** (2 gold, `"toll": { "gold" }`): the toll ground is the town's square and its bridge and 4 columns
    round them (the guards' reach). Each unit of a player's that comes onto it (not the holder's, not a town's guard or
    tribute caravan, not a beaten monster) is paid for once while it stays on it: its owner pays 2 gold from their
    storage nearest the market, and it goes to the holder's storage nearest the market (the trolls keep it while
    nobody holds the bridge; the panel counts it since the town last changed hands). Off the ground and back on, it
    is paid for again. Unlike the other towns' guards, the trolls let a unit that was paid for through, soldiers too,
    and fight one whose owner could not pay, workers and caravans too (it is paid for as soon as its owner can pay).
    The first unit of a player's that cannot be paid for tells them so. The holder's units cross free, so holding the
    bridge makes it everyone else's to pay for.
  - **Feuds** (60 seconds, `"toll": { "feud" }`): a player whose unit strikes the troll stone or a troll is at feud
    with the bridge until 60 seconds after the last blow: no toll is taken from them, and the trolls fight all their
    units on the toll ground. Breaking the stone ends the new holder's feud; their units cross free from then on.
  - **Searing and firebrands** (`"seared": 10` on the troll in `units.json`, `CombatSystem.Searing.cs`): a troll's
    wounds close unless it is burned. Fire that touches a troll stops its regeneration for 10 seconds, each touch
    starting the time again: a blow or shot of fire, lightning or magic (fire pots, casters, the dragon's breath), a
    blow of a soldier carrying a lit firebrand, burning oil, or standing in a fire's heat. Its ordinary healing out of
    the fight is untouched. Any player can light **firebrands** (`FirebrandCommand`, the Firebrands button,
    Ctrl+Shift+F) for the selected soldiers on foot or horseback (not workers, caravans, carts, casters, machines,
    boats or flyers): 1 wood each from the storage nearest each, none lit while it rains (as no tree can be set alight
    then) and none for one already carrying a lit brand. A firebrand burns 60 seconds and its blows sear; it goes out in
    rain or a storm or when its bearer wades into water. Searings and firebrands are part of the state hash.
  - **Armies at the troll bridge** (`ArmySystem.Tolls.cs`): an army on the march whose straight way passes within 24
    columns of a toll town's danger (its square and bridge, the guards' reach and the safe-march margin), or that
    stands by it already, chooses once what to do about it, and the choice shows as an alert and in its panel. It keeps
    that choice for the rest of its march, even if its way wavers off the town's edge and back, so the alert comes once:
    - **Fight** when its strength (each side's hit points times its blows a second, `ArmySystem.ChooseToll`) is at
      least 3 times the guards', the trolls counting twice over while they heal (out of the daylight) unless the army
      brings fire (a soldier whose blows sear, or firebrands it can light). It lights firebrands first for those who can
      carry one if the trolls would heal, breaks the troll stone and, once the bridge is its player's, marches on free,
      the toll now coming to them.
    - **Pay** when the toll for all its soldiers is no more than a quarter of its player's gold and there is no feud:
      it marches on and the toll is taken as it goes.
    - **Go round** otherwise: the toll ground becomes one of its player's dangers for 300 seconds, so this army and
      the rest plan their safe marches round it (see Armies, safe marches).
    A bridge its player holds costs nothing; one an ally holds is paid for or gone round, never fought. Computer
    players' waves from Normal up choose the same way (`AiPlayer.Tolls.cs`), lighting firebrands and storming, paying,
    or turning their march round the ground; Easy and Classic walk on and pay or fight as they meet the trolls.
  - `TrollTollTests` checks searing (10 seconds, every touch again, not by day), firebrands (a blow sears, wood paid,
    burnt out, put out by rain, none lit without wood), the choice weighed (fight, pay, go round, by strength and
    gold), a poor army going round the ground, a strong one storming the bridge and marching on, and the hash.
  - `TrollBridgeTests` checks the data, the bridge over the river on two seeds (walked across, nobody building on it),
    no bridge without a river, the toll paid and units let through, unpaid ones fought, the holder crossing free and
    getting the toll, feuds, and the trolls' regeneration by day, by night and under a roof.

- **The centaur camp** (`"watch"` and `"biome"` in `citystates.json`): a fifth city-state, placed last, on the open
  grassland: at the best site (scored as the other towns' are) whose market and at least half the land within 24
  columns of it are grassland and that is at least the usual distance (144 blocks on the default map) from every other
  town in the open; with no such site it is placed as any other town (on the default map it lies west of the middle,
  between the goblins' town and the ogres' hold). Its huts are planks with
  thatched roofs, like tents of a herding camp, and its totem is the **centaur standard** (`centaur_standard`: a
  wooden pole 8 high on a 3×3 plinth, topped with a crossbar hung with long horse tails, a pennant in the holder's
  colour and a gilt horseshoe). It keeps no lair. Five centaurs guard it, three archers and two lancers, and being
  mounted they ride out 6 columns from the square instead of 4 (a fallen one is replaced every 45 seconds). Its holder
  gets 40 food a minute as tribute from the herds, caravans bring wood there and get food back (12 per 100 blocks of
  route), and its holder hires centaurs, at most 4 ready at a time and one more every 45 seconds:
  - **Centaur archer**: cavalry (90 hit points, speed 7.5, nearly a rider's 8) with a short horse bow that shoots 8
    columns (6 damage every 1.3 seconds, pierce), so it harries flanks, archers and caravans from range and rides off;
    it is still cavalry, so line infantry beats it. 70 food, 20 wood and 15 gold.
  - **Centaur lancer**: cavalry (140 hit points, speed 7.5) with a long lance (11 damage every 1.2 seconds, reach
    1.75, pierce) and a hide shield that stops 10% of the blows from in front; 80 food and 20 gold.
  - **Scouts** (`"watch": { "range": 40 }`): while you hold the camp you see the land within 40 blocks of its square,
    with no unit or building of yours there, as a building's sight works: less far in the dark, further where it is
    lit. The camp's rivals see nothing of it, and whoever takes the camp over takes its scouts too, so the land goes
    out of your sight. With fog of war off it changes nothing.
  - `CentaurTests` checks the data, the scouts' sight (the holder seeing the land round the camp and the rival not,
    the sight going over to a new holder, less of it at night), a hired archer shooting from the saddle, and the camp
    placed in a match away from the other towns.

- **The merfolk cove** (`"coast"` and `"fishing"` in `citystates.json`): a sixth city-state, placed last, on the sea
  shore: at the best site (scored as the other towns' are) whose market is on dry land with the open sea within 28
  columns of it straight out east, west, south or north, and that is at least the usual distance (144 blocks on the
  default map) from every other town in the open; with no such site it is placed as any other town (on the default map
  it lies on the east coast's beach, north of the east start). Its square is paved with sand, its huts are stone brick
  with thatched roofs, and its totem is the **merfolk conch** (`merfolk_conch`: a stone pillar 6 high on a 3×3 plinth
  crusted with shells, topped with a great spiralled conch hung with pearls, banded in the holder's colour). It keeps no
  lair. Five merfolk guard it, three tridents and two harpooners (a fallen one is replaced every 45 seconds). Its holder
  gets 15 gold a minute as tribute (pearls from the sea), caravans bring iron there (10 a load, as the merfolk cannot
  smelt under the sea) and get food back (15 per 100 blocks of route), and its holder hires merfolk, at most 4 ready at a
  time and one more every 45 seconds:
  - **Merfolk trident**: line infantry (85 hit points, speed 4.5, a long trident, reach 1.75, 8 damage every 1.1
    seconds, pierce) with a shield of shell that stops 15% of the blows from in front; 50 food and 10 gold.
  - **Merfolk harpooner**: ranged (55 hit points, speed 4.5) that throws barbed harpoons 8 columns, further than a goblin
    sling (9 damage every 2 seconds, pierce); 50 food, 10 wood and 15 gold.
  - **Fish to the nets** (`"fishing": { "bonus": 50 }`): while you hold the cove, every round of work at your fishing huts
    (buildings that stand at the water's edge) brings in 50% more food: 6 instead of 4. Other works, and other players'
    huts, are not changed, and whoever takes the cove over takes the bonus too.
  - `MerfolkTests` checks the data and its checks, the holder's fishing huts catching more (and a rival's or nobody's
    holding not), other works unchanged, and the cove placed by the sea in a match away from the other towns.

This replaced the earlier influence alliance (gifts, influence from trade and lairs, raiding caravans
for influence), which is gone. `CityStateTests` has the issue's checks: breaking the totem makes the
goblins your vassals and tribute reaches your hall; another player breaking it takes the town over;
neutral guards fight soldiers but not workers or caravans; vassal guards fight the holder's enemies and
only the holder hires. All the numbers are first guesses for playtesting.

## Truces

`src/Sim/TruceSystem.cs`: the design's "no full diplomacy, only trade deals and short truces". Two rival players can
agree a short truce; there are no alliances and no shared victories, so a truce only buys time.

- **Offering** (`TruceCommand`): a player offers a truce to a rival; the offer stands 30 seconds, and the rival is told.
  The rival accepts by offering back while it stands, and the truce starts at once. An offer can be taken back
  (`EndTruceCommand` with no truce on). Nobody makes a truce with the wild side, a city-state or a player out of the
  match, nor after the match is over.
- **At peace** (5 minutes): neither side's units pick the other's as a target, answer the other's blows, or splash
  them; orders to attack the other's units or buildings, or to capture or burn their storehouses, are refused, and a
  fight or raid already going stops (blows already swung still land). A town's guards do not fight the soldiers of a
  player at peace with its holder, so a truce partner's town cannot be taken. Nothing else changes: units do not
  share sight or pass each other's gates, ancient sites and great works count as before, and the match is won as
  before.
- **Ending**: both sides are warned 30 seconds before the end. Either side can break it off early (`EndTruceCommand`),
  but only with that same 30 seconds' warning, so a truce cannot be broken by surprise; both are told who broke it.
  After a truce ends the two cannot agree another for 3 minutes.
- **Computer players** answer offers: they accept unless their own soldiers are worth more than half again the
  offerer's (`AiPlayer.TruceRefusePercent`, by the worth they weigh fights by), and while at peace they send no wave,
  raid or defence at the partner, nor count the partner's soldiers as a threat. They do not offer truces themselves.
- **In the game**: a button per rival under the top bar says the state (offer truce, their offer to accept, your
  offer standing, the time left at peace, or how long until another can be agreed); clicking it does the one thing
  that state allows. Alerts tell you of offers, the truce starting, the warning (and who broke it off) and its end.
- `TruceTests` checks offers and acceptance, offers running out and taken back, armies side by side not fighting and
  fighting once it ends, a fight stopping when a truce starts, breaking off with a warning and the wait after,
  storehouses safe from raids, the computer accepting only when not clearly stronger and sending no wave at a
  partner, and the commands in the replay log and the hash. All numbers are first guesses for playtesting.

## Trade deals

`src/Sim/TradeDealSystem.cs`: the design's "factions can open a trade route to a rival or a city-state; caravans
travel the route and can be raided by anyone". Two rival players can agree a trade deal, and then each side's
caravans trade at the other's town halls.

- **Offering** (`TradeDealCommand`): a player offers a deal to a rival; the offer stands 30 seconds, and the rival is
  told. The rival accepts by offering back while it stands, and the deal starts at once. An offer can be taken back
  (`EndTradeDealCommand` with no deal on). Nobody deals with the wild side, a city-state or a player out of the match,
  nor after the match is over.
- **The deal** has no end of its own. Either side ends it at once (`EndTradeDealCommand`), and both are told who did;
  it also ends when either is out of the match. After a deal ends the two cannot agree another for 1 minute.
- **Trading** (`MarketCommand`, `UnitJob.Market`): right-click a partner's finished town hall with caravans selected.
  Each fetches 20 food from your storage nearest that hall, walks it there, and leaves it in the hall's stock (the
  partner's to keep); it brings back 3 gold per 100 blocks between that storage and the hall (nothing under 50 blocks)
  to your nearest storage, and goes again. So both sides gain: the host food, the caravan's owner gold, more the
  further the route. When the deal ends, a caravan takes what it carries home and stops.
- **Caravans on the road**: neither partner's units pick the other's caravans as a target on their own (they still
  fight each other's soldiers: a deal is not a truce). An explicit attack order still kills one, and any other
  player's units, and monsters, go after them as before, so a long route is a risk to guard.
- **Computer players** (`AI/AiPlayer.Trade.cs`) take the deals they are offered (the food is theirs to keep, and a deal
  stops none of their fights); the classic one takes every one. From Easy up they also trade on their own, looking
  every 5 seconds:
  - **Offering**: from 6 minutes in, with no deal on, they offer one to the nearest rival with a town hall at least 50
    blocks off (an offer costs nothing, and a partner's caravans bring them food) (a caravan earns about the same gold a minute on any paying route, and a short one
    is safer to guard), and offer the same rival again no sooner than 3 minutes later.
  - **Caravans**: food is what a computer player's town is usually short of, so its own caravans go only when it has
    plenty: while a deal is on and it has 140 food in hand, it keeps 2 caravans (trained at the town hall when it has
    three times the price to spare) and sends the idle ones to the nearest partner town hall that pays. Below 80 food
    the caravans stop, so trade never starves the town.
  - **Ending**: a rival whose soldiers are worth more than twice their own gets no offer from them, has its offers
    refused, and has a deal that has stood 2 minutes ended, rather than feed the stronger side food and gold.
  All of these numbers are first guesses for playtesting.
- **In the game**: a trade button per rival under the top bar, beside its truce button, says the state (offer trade,
  their offer to accept, your offer standing, trading, or how long until another can be agreed); clicking it does the
  one thing that state allows. Alerts tell you of offers, the deal starting and its end. A caravan's panel says when
  it is trading with a rival.
- `TradeDealTests` checks offers and acceptance, offers running out and taken back, ending a deal and the wait after,
  a caravan selling food at a partner's hall for gold, only a partner's finished town hall taking trade, a caravan
  going home when the deal ends, a player out of the match ending their deals, partners letting each other's caravans
  be while a third player's soldiers kill them, the computer accepting, a smart computer offering the nearest rival a
  deal and sending caravans while it is on (and stopping them short of food), ending a deal with a rival grown too
  strong and refusing its offers, and the commands in the replay log and the
  hash; `ui-trade-screenshots.sh` agrees a deal with the computer and sends a caravan to its hall. All numbers are
  first guesses for playtesting.

## Allies

`src/Sim/AllianceSystem.cs`, `src/Sim/AI/AiPlayer.Allies.cs`: computer players as teammates. Players can be put on
teams before the match starts (`AllianceSystem.SetTeam`; the start screen's Side choice per rival, `--teams=0,1,0,1`
in the game and the match runner, `teams 0 1 0 1` in a command log). By default every player is on a team of their
own, a free-for-all, and nothing below happens.

- **One side**: allies never fight each other (`TruceSystem.Hostile`), so no truces or deals are needed between them
  (none can be offered). They share sight: whatever one sees and hears, its allies do (`VisionSystem.Stamp`/`Hear`),
  and allied units are always seen. The match goes on while two sides that are not allies are in play; an ally going
  out does not end it, and when the last enemy falls the whole team wins (`MatchSystem.Won`), those already out too.
- **Calls to arms** (`AllyCallCommand`): a player calls one ally or every ally to **attack** a spot (an enemy town),
  **hold** a spot, or **help** at their town; or asks one ally for up to 1000 of a good. A call waits 30 seconds for an
  answer (`AllyAnswerCommand`: yes or no, a reason and the leader's line), and a new call of the same kind takes the
  place of one still waiting. Calls are kept 2 minutes. **Join** and **aid** calls are news: an ally telling you it
  joins your attack, or sends soldiers to your town unasked.
- **Goods** (`GiftCommand`): a player sends an ally goods from their storage nearest their town hall into the ally's
  storage nearest the ally's town hall, at once.
- **Computer allies** (from Easy up; the Classic one keeps to its own plan and says so) answer every call:
  - **Call to arms**: no, and why, when its own town is attacked, its soldiers are out already (aid out, or a wave of
    its own for a call to attack), it has fewer than 4 soldiers to spare after its town guard, or there is no way there
    on land for its army within three times the straight distance. Otherwise yes: its spare soldiers march out as an
    army (aggressive, in formation). Called to attack, it gathers 30 columns short of the town and strikes when 3 of the
    caller's soldiers are within 30 columns of it, or after 2 minutes, and comes home once the town is razed. Called to
    hold, it holds the spot 3 minutes; called to help, it stays until no enemy is near for 20 seconds. A call for help
    from the same ally while its aid is out sends the aid on to the new spot. The aid comes home when beaten (below its
    retreat share), when its own town is attacked, or after 6 minutes.
  - **Its own calls**: when the enemy at its town weighs more than 70% of its soldiers at home, it calls its allies to
    help (at most once a minute), with its leader's plea. Launching a wave or a joint attack, it calls its allies to
    attack the same town (at most once a minute).
  - **Unasked**: every 5 seconds with soldiers to spare and none out, it helps an ally's town it sees with 3 or more
    rival players' soldiers in it (monsters raiding it are the ally's own affair), or joins an ally's army of 6 or more
    marching on a town, and tells the ally.
  - **Goods**: asked, it gives what it has over 150 of the good (and over what it keeps in reserve), or says it is
    short. Every 3 minutes, with more than 600 of food, wood or stone, it sends 100 to an ally with less than 30.
  - **In character**: every answer carries one of its leader's `agree` or `refuse` lines, and a call for help its
    `plea` line (`data/leaders.json`).
- **Your armies help too**: an army set to **Defend the towns** goes to an ally's town hall within 120 columns of where
  it waits once the enemy is there and your own towns are clear (`ArmySystem.AllyReach`), and the **general** sends
  its defence to an allied town hall within 120 columns of one of yours when your towns are clear and it is not out to
  take a town (`ArmySystem.DefendHome`).
- **In the game**: on the start screen, with two or more rivals, each has a Side: Enemy (alone against everyone), Ally
  or Enemy team (allied with the other rivals on it). In the match the Allies button under the top bar takes the place
  of an ally's truce and trade buttons; it turns gold and says how many are calling when an ally waits for your answer.
  Its menu: Attack here and Hold here (then click the spot), Help my town (your town hall nearest where you look), and
  per ally Ask and Send buttons for food, wood, stone and gold (100 at a time) and, while it calls on you, Yes and No.
  Alerts tell you of every call, answer (yes or no, why, and the leader's words) and gift. The match end says Victory
  when your team wins, even if your own town fell.
- `AllianceTests` checks that allies never fight while rivals do, the team win, an ally going out not ending the match,
  shared sight, gifts, calls and answers and calls running out, the log, a computer ally giving goods or saying it is
  short, a computer ally answering a call to arms (too few, then yes with an army holding the spot, sent on to a call
  for help, then busy for a call to attack), and an army defending an ally's town; `ui-allies-screenshots.sh` shows
  the start screen's sides and the Allies menu, sends goods, asks for them and calls for help. The match runner's
  `--teams` prints the team's win and the calls, answers and gifts. All numbers are first guesses for playtesting.

## Winning and computer players

`src/Sim/MatchSystem.cs`: every player given a town hall at the start is in the match. A player with no
finished town hall left standing is out, and so is a player who surrenders (`SurrenderCommand`; their
units and buildings stay). The last player in wins; players who go out on the same tick draw. A sandbox
with fewer than two players never ends. A match can have up to 7 players, a free-for-all (issue #323): the
generated map (`RegionGenerator.Generate`'s `players`, `RegionGenerator.MaxStarts`) gives each a start, even
players on the west coast and odd ones on the east, each coast's starts spread evenly from north to south,
every one with the same flat clearing and resources and none of them in the hills or the swamp (a bigger map's
further hill range and swamp are moved in toward the river to keep clear of them). Truces and trade deals are
between two players at a time, each player has its own fog, and a player who goes out leaves the rest playing
on until one is left. A side beaten out of a match that goes on lays down its arms (issue #614, `MatchSystem.Beaten`):
what is left of its army and town no longer fights anyone and nobody fights it (an order to attack it is not taken), and
computer players stop counting it as a rival, so the sides still in fight each other instead of the leftovers of one
already out. Once the match is over, sides are as they were. A town hall is twice as sturdy as other buildings (a great hall too, a castle keep three times;
issue #324), so a neighbour's first wave cannot raze it before the army gets home to defend it. A command log keeps the count as `players N`. With dominion on, a player who holds most of the ancient sites for 3
minutes wins at once (see [Ancient sites and dominion](#ancient-sites-and-dominion)). A player whose great work stands finished in the deep caves for 5 minutes wins too
(see [Ascendancy and great works](#ascendancy-and-great-works)). Who is out, who won (and
whether by dominion) and when are part of the state hash.

`src/Sim/AI/AiPlayer.cs` is a computer player. It plays only by giving the commands a person could
give, deciding from the game as it stands, so a match with it records and replays like any other. It
plays at one of four levels (`AiLevel`): **Classic**, the first computer player, described in the next
two points and kept as it was to measure the others by; **Easy** and **Normal** (issue #47,
`AiPlayer.Smart.cs`; before issue #2 they were called Normal and Hard); and **Hard** (issue #2,
`AiPlayer.Hard.cs` for its town, `AiPlayer.HardArmy.cs` for its army). The start screen picks the level
(Normal unless changed), and so does `--ai-level` in the game and `--levels` in the match runner.

No level is given anything a player does not get: each starts with the same town and soldiers, pays the
same prices, and has only the goods its own workers bring in. Classic sees through the fog of
war; from Easy up a computer player knows only what its own units and buildings have seen, at Hard as
much as at Easy. The two things the fair levels take from the shape of the map rather than from sight are
ones a player knows too: the enemy starts across the map, and there is a lair on the way to the middle.

- **Economy**: all its workers are automatic (see [Automation](#automation)), so automation keeps them gathering what
  is needed, puts up houses and farms. On top of that it trains workers at the town hall (10 at first,
  one more each minute, up to 30), researches the techs in a set order, puts up a barracks once it has
  10 workers (a second after 12 minutes) and a storehouse where its workers gather far from storage.
  It keeps a minute's food in hand. When food runs short it moves a few workers onto food, and keeps
  wood for a farm rather than spending it; when wood runs short and the trees near its workers are gone,
  it sends workers to the trees nearest its town hall, out to 128 columns.
- **Army**: its starting soldiers first clear the nearest wolf lair, if they outweigh its pack (see
  "Hunting parties" below; a raid that is losing to the pack breaks off and comes home). Its barracks train a weighted mix
  of what they can (spearmen most, siege least). Soldiers at home gather 12 columns in front of the
  town hall. From 3 minutes on, when there are 12 more than the home guard (a fifth, at least 2), they
  go as a wave to the nearest enemy town hall, fighting what they meet on the way, then go for its
  defenders (soldiers within 18 columns of its door) and bring it down. Defenders that hold the wave up
  for 30 seconds without one of them falling, out of reach on a wall say, stop holding it back. The wave
  is there once its middle is within 14 columns of the target, or most of it is (a few stuck far behind
  do not hold it back). Each
  wave needs 4 more soldiers than the last (half as many after 25 minutes), and a wave of at least 4
  goes anyway when the enemy has less than half as many soldiers in all. A wave down to a quarter of
  its soldiers comes home. Enemies within 32 columns of its town hall are met by every soldier at home,
  and by a wave still within 48 columns. The Orcs ride, then recruit, the monsters they beat; the
  Settlers' soldiers evolve into the form with the most damage times hit points.
- **Easy** plays by the fog of war: it goes only by what it sees and remembers seeing. Enemy buildings
  are remembered once seen until it sees the place without them; enemy soldiers for 3 minutes, or until
  it sees them fall. It is not told where anyone starts. It guesses that an enemy town hall stands across
  the map from its own (through the middle first, then straight across each way), and while it knows of
  none its fastest soldier (a rider, at least 6 blocks a second) scouts the guesses, and then, a start
  area being wider than a rider sees, the ground round them on a 16-column grid until it sees an enemy
  building (the point it has not seen nearest the first guess, or nearest where it last saw an enemy building,
  and of those the nearest to the searcher: twice the distance from the guess plus the distance from the
  searcher, so that a wave setting out from far away looks round the guess too, and not in the wild on the way to
  it); it comes home when hurt. A scout, or a wave looking for the enemy, heads for a point 5 columns
  short of a place it has not seen (where a building stands there is only the roof to stand on, and no way
  up), is done with the place once it has seen it, and each time it comes to a stop on the way tries from
  4 columns further back; a scout gives a place up after 4 stops. With fog of war on it looks at the town
  again every 3 minutes while no wave is out. Its barracks weigh what to train by the soldiers it has seen: much more of the roles
  strong against them, less of the roles they are strong against, a few sappers for each wave and at
  most two siege units. It keeps casters (issue #729, `AI/AiPlayer.Casters.cs`, `AiCasterTests`), of the kinds its faction starts with (mages
  or its own; healers, which cast nothing, are weighed as before, `KeptCaster`): once they have a use
  (100 mana in hand, `SpellMana`, or a tech of theirs researched), a barracks keeps 2 of them in its army, one more for every
  8 soldiers past 16, up to 4 (`CastersWanted`), and while it has fewer a caster weighs 48 at the barracks
  (`CasterWeight`), so the fallen are trained again, but at most one every 90 seconds (`CasterRetrainTicks`: retraining
  each at once, where casters kept falling, took the push out of its waves); with fewer than 2 of its starting casters left and the mana for
  them (or the Elves' Grasping roots to learn) it researches Basic magic, which every caster needs, out of turn, right
  after its first two techs, and its casters' techs come before the discovery techs there.
  Before, it never trained casters past its starting ones, and banked hundreds of mana with nobody to spend it.
  Its first wave waits until 5 minutes (meeting the classic player's 3-minute wave
  at home, by the town hall, wins that fight), and a wave sets out when big enough and not much weaker
  than the enemy army it knows of, or small when it is twice as strong. A wave marches in formation
  (melee in front, ranged behind) to a line 24 columns short of its target, then attacks. A wave that
  knows of no enemy building goes to look for one the way the scout does, and one that has razed every
  building it knew of looks for the rest, for up to 8 minutes, before it comes home. Soldiers of a wave
  below 35% of their hit points go home to the town hall's door to heal, and rejoin at 85%. A wave that
  sees an enemy army twice its strength before the fight starts falls back. Its sappers go for the
  target building whatever else is happening. It saves for its barracks before research, builds the
  second at 8 minutes, sends idle workers to trees, and after 6 minutes keeps more wood in hand.
- **Normal** is Easy, plus: in a fight its archers and mages shoot the enemy in reach they are strong
  against, else the one with the fewest hit points, and riders and spearmen switch onto enemies they
  are strong against; its line infantry raise a shield wall when an enemy archer it can see has them in range and no
  enemy foot soldier is within 6 columns (charging riders do not count), and lower it once neither holds; its ready
  mages open a chasm under enemy soldiers bunched near them (`AiPlayer.Spells.cs`): of the lines through each enemy it
  sees, across and along, as long as the mages in range (within 11 columns of the line's middle, so none walks into the
  fight to cast) open together with the mana it has, it takes the one catching the most enemies, at least 3, and no
  unit of anyone else (its own, an ally's, a monster's); when no chasm goes off, its ready mages raise an earth wall
  across the way of enemy melee soldiers on the move at its archers and mages: at least 2 of them between 4 and 16
  columns from the nearest (none closer, where a wall would only wall in the fight), the wall halfway between its
  shooters and the chargers, square to the way they come, cast by the mages within 11 columns of its middle with the
  mana it has, if earth rises on at least 5 of its columns; a wave whose way by land to the enemy is cut off by water,
  or at least 24 steps longer than a way over the ice, and that has a mage with Ice Bridge ready and 25 mana, crosses
  on ice (`AiPlayer.Ice.cs`): of the banks it can walk to within 48 steps, it takes the straight line across or along
  over the water, short enough to freeze and with room for ice on every column, to ground from which it can walk to
  the enemy, that makes the whole way shortest; the wave gathers on the near bank (up to 40 seconds), the mage (two for
  a wave of more than 12) freezes the water, the wave walks over, and those not yet on the ice when it cracks wait on
  the near bank; it looks 3 times a wave, 30 seconds apart, and a wave that cannot cross on ice may still be ferried;
  and while no enemy is near its town (for Hard, none for 20 seconds), once its workers have cut down every tree
  within 28 columns of its town hall and it has less than 400 wood, a free mage at home (within 32 columns, in no wave
  or party) grows the woods back with Grow Forest (`AiPlayer.Groves.cs`): one mage's line of trees 14 to 24 columns
  from the hall's middle, on the side away from the enemy town it knows of, clear of Hard's wall line and gates, its
  quarry, lairs and the Heartscar, with room for at least 3 trees; only with mana left for a chasm after (50), and no
  sooner than 2 minutes after its last grove;
  up to 36 workers; a third barracks after 15 minutes when rich; after 10 minutes a
  second town hall where its workers gather far from storage; and after 9 minutes, with the wood, a
  wall of barriers round the town hall 4 columns out with two gates three wide, for a faction it plays
  balanced (the Settlers; see the styles below). Once a minute after that it looks whether it can pay
  to upgrade the whole wall a tier with 100 of each good left over, and does: to wooden walls, then
  (with masonry) to stone.
- **Hard** knows and has no more than Easy; it plays as well as it can with it. Its **town**: it runs
  its workers itself. They are automatic, but on its own priority lists (building, then food or wood,
  and nothing else, so none wanders off to dig), and every 8 seconds it moves up to two between the
  farms and the trees to keep the share it wants on the farms (45%, more as wood piles up, less as food
  does, between 25% and 70%), and sends idle ones to the nearest trees it knows of. A tree with few
  others round it has work for only a few: those that come back with nothing to do are sent on to the
  next nearest trees, not at the same ones again. It trains workers at every town hall it has
  (12 at first, 3 more each minute, up to 48). It pays for things in order of need and saves up for the
  first it cannot pay for: houses before it is out of room; soldiers while its army is short (see
  below), unless its town is too small to pay for one (fewer workers than 12 and one more for each
  minute played, up to 48), when workers come first; workers; the first barracks at 8 workers; a storehouse where 3 or more workers gather 14
  columns or more from storage; research in its own order (farming, tools, crop rotation, horse
  breeding, roads, carts, archery, masonry, then the rest); farms for its farmers; another barracks (up
  to 6) when every one is training and goods are still piling up; its wall, for a faction it plays
  balanced (below); a second town hall 44 columns out on
  the side away from the enemy once it has 30 workers and 2 barracks; and soldiers again with whatever
  is left. While it has not the stone for something it is saving for, it keeps only the stone in hand
  and goes on spending its food and wood: stone comes in slowly, and what waited for it would be soldiers
  not trained. For stone it marks out a quarry early (a pit 14 by 6 dug 12 deep, 14 to 30
  columns from the town hall; a smaller or further one if after 2 minutes there is no such ground),
  builds nothing there, and from 16 workers on keeps two to five of them digging it while stone is
  short. While enemies are at its buildings, and for 20 seconds after, it saves for nothing but
  soldiers.
- **Joint attacks** (Normal and Hard; `AI/AiPlayer.Joint.cs`, tests in `AiJointTests`): a wave big enough, going
  for an enemy building it knows of that it can walk to (not across the water or a long way round), does not set out
  as one body. It is split into armies (see "Fighting as one" under Armies), dealt out kind by kind so each gets its
  share, joined into a host and given the town to attack: each marches to a side of its own, they wait for each other
  and strike together, and an army of the host that is losing gets help from the others. Normal splits a wave of 20 or
  more into two armies. Hard splits a wave of 16 or more into two, of 24 or more into two and a **feint**, of 36 or
  more into three. The feint is a fifth of the wave (at least 4), its fastest soldiers: it makes straight for the
  front of their town, 12 columns out on the way the host comes from, and holds there, drawing the defenders out,
  while the host comes in on the flanks; it joins the attack once the host strikes. While the attack is out Hard
  sends the soldiers it trains (8 or more beyond its guard) to the army of it worst off, the one with the most enemy
  weight round it for its own. The armies fight on their own, with the computer player's focus fire on top. When the
  town falls the host goes on to the next enemy building it knows of. The attack is over, and its soldiers come home
  out of their armies (one running away once it stops), when it is down to a quarter of the soldiers it set out
  with, when every army has been falling back for 90 seconds, when it has taken nothing for 6 minutes, when nothing
  of theirs it knows of is left, or when it is called home: by enemies at home while half its soldiers or more are in
  armies within 48 columns of the town hall, or while its armies are still being formed (Hard: as it calls a wave
  home). One soldier of it back at the town hall, the last of an army that fell back there to heal, is not the attack
  being near home: the rest, across the map, fight on. A town with walls, gates or towers it knows of within 40
  columns of the building it goes for (issue #651) is not split up: the wave goes as **one army**, with no feint and
  no host, and lays its own siege as a player's army does (see "Siege plan" under Armies: it finds a way in, or picks one
  breach and brings rams, catapults, ladders, siege towers and sappers to it). Before this such a wave went as one
  wave with the computer player's own siege orders, and the army siege plan never ran in matches between computer
  players. With a bombard ship of its own it still goes as one wave, which its bombard ships sail out with (see
  "Bombard ships"). Easy and Classic never attack this way.
- **The final push** (Hard, issue #597; `AI/AiPlayer.FinalPush.cs`, tests in `AiFinalPushTests`): from the 20th
  minute on, with 40 soldiers or more (at home, in its wave, joining it, in its joint attack or being formed into
  one) worth two and a half times what it reckons the enemy has (the most of their soldiers it has seen in the last
  10 minutes, or more if it reckons with more), Hard makes its final push to finish the match, and its leader says so
  (a `push` line, said even right after another). While it pushes: a wave or joint attack is called home only by a
  rival's force at one of its town halls, worth more than 80% of what it has at home (not by wild monsters, nor by a
  rival at its outlying buildings); a wave no longer turns back for being outmatched or losing; a joint attack no
  longer gives up for taking nothing for 6 minutes, and each of its armies within 40 columns of the town it attacks is
  given the charge once (committed: no more falling back); when every building of theirs it knew of is razed, the
  soldiers go on together as a wave looking for the rest, and look for as long as it takes. The push ends once what it
  has falls below 110% of what it reckons they have.
- **Finishing a beaten rival** (Hard, issue #614; `AI/AiPlayer.Finish.cs`, tests in `AiFinishTests`):
  - In a free-for-all with two or more rivals left, a wave (and the final push) weighs only the army of the rival
    whose town it would hit, the least guarded one it knows of: what it has seen of that rival, and at least a
    starting army. Its home guard keeps the others off. With one rival left nothing changes.
  - Under the fog it takes a rival it has not seen lately to have at least a starting army. From the 20th minute,
    when that is all that keeps its wave at home, it sends its scout for a look at their town (not within 6 minutes
    of a scout being lost or chased off). A scout that gets there unchased sets the starting army aside for 3
    minutes: it reckons with what it saw, and the wave sets out. A final push that began on such a look keeps setting
    the starting army aside for as long as the push lasts.
  - That look goes even when its guard is holding every soldier at home (monsters raiding it) or it has too few to
    spare a wave, as long as it has at least a wave's number at home. With nobody fast enough to scout, its fastest
    soldier goes, however slow, and has twice as long to get there. A scout hurt with no rival's soldier or building
    within 16 columns (the wild on the way) does not count as chased off, nor as the look done: another scout goes as
    soon as one can, not 3 minutes on.
  - Late on, any of its own that sees a rival's town hall (its caravans trading there, a watchtower, a foray) is as
    good a look as its scout's (`SeenTheirTown`): on CI seed 3 its scouts were mauled by shade stalkers on the way
    every time while its own caravans stood in the Classic player's empty town.
  - Making its final push, it sends no hunting parties at lairs (a witch coven brewing a curse on it aside).
  - A wave or joint attack that is beaten counts for 6 minutes as what the rival has (see "Hard's army") only by the
    share of its losses the rival made: soldiers last fighting wild monsters count as lost to the wild.
  - It makes its final push with as few as 24 soldiers when they are worth five times what it reckons the rival has.
  - Soldiers it sends after an attack fighting more than 620 columns from its town hall (on the large map) go at least
    24 at a time, not 8, so the wild on the way does not pick them off party by party.
- **Two fronts** (Hard, issue #614; `AI/AiPlayer.HomeParty.cs`, `AI/AiPlayer.ClearWay.cs`, tests in `AiTwoFrontsTests`):
  - When a raid at home would call its wave back (see "Hard's army"), it sends back a home party out of the wave
    instead: first the soldiers still on their way to join it, then the wave's own nearest the raid, until with those
    at home they are worth twice the raid. The rest of the wave goes on. The whole wave still comes home when the
    party would take more than half of it, or leave it fewer than 12. A home party's soldiers stay at home, and are
    not sent after the wave, until the town has seen no enemy for 30 seconds.
  - With the rival town it would attack more than 620 columns off (the large map), a lair within 64 columns of the
    straight way there, short of that town, is in its hunting parties' reach however far from home (see "Hunting
    parties"): it clears the shade stalkers' dens in the wilds between the towns before they grow.
  - In a free-for-all (two or more rivals at the start, however many are left), a wave that has razed every rival
    building it knew of and goes looking for the rest searches the ground within 96 columns of each of its guesses at a
    rival's town (the places across the map from its own) before anywhere else, not the ground round the last town it
    razed: the ground within 48 columns of every guess first, then the rest (before, it searched all the ground round
    one guess, a town razed by another rival, for ten minutes before it looked round the next, on seed 2). A guess within 96 columns of a town hall it knew of whose owner is out of the match is that rival's town and
    is passed over (unless every guess is), and once a rival is out the search no longer starts from the last building
    of theirs it saw. Before, with one rival left, the Orcs on seed 1 of `ai-ffa.sh` searched the far side of the map
    round the Deepfolk's razed town for half an hour while the Elves stood on their own coast.
  - On Hard, a wave out on a rival building that has stopped short of it, most of it standing idle more than 14 and no more
    than 36 columns off (as near as it can get), with a wall, gate or tower of theirs it knows of within 16 columns of
    it, is sent at the building itself rather than on
    at its door again: those that cannot get to it break through the wall on the way (see "Walls and gates"), and its
    catapults, tunnels, ladders and climbers carry on as they would at the target; the idle are sent again every 5
    seconds (`AI/AiPlayer.Breach.cs`, `BreakThrough`). Before, waves of 150 and 220 stood at the last town's wall for
    the last ten minutes of seeds 2 and 8 of `ai-ffa.sh` (issue #614).
  - A wave on its way that has got no nearer the building it goes for in 4 minutes, with no rival soldier within 20
    columns of it, gives up and comes home (`WaveStuckTicks`, test in `AiReserveTests`): it stands where it cannot walk on
    from. In a free-for-all a wave of 180 stood idle on a plateau 199 columns short of a walled town for 12 minutes, fed
    with every soldier trained meanwhile, and the match never ended.
- **Relief for its parties** (Normal and Hard; `AI/AiPlayer.Relief.cs`, tests in `AiReliefTests`): once a second, a group of
  its out in the field (the wave, a foray, hunting, ruin, totem, event or delving party, its ambush once sprung, a feint) at
  grips with rival soldiers it sees (one within 8 columns) weighing 120% of it or more within 20 columns calls for help
  (`CallPercent`). Who can come: soldiers at home beyond the guard it keeps (Normal its whole guard, Hard half of it, never
  fewer than 2; none while a rival soldier stands within 32 columns of its town hall away from the fight), and at Hard its
  foray party if it is not fighting; each within 64 columns of the fight at Normal, 96 at Hard (`ReliefReach`,
  `ReliefReachHard`). Computer parties break off a fight that outweighs them, so a relief need not get there before the group
  is beaten: the group counts beside it for what it will have left when it gets there (worn down evenly over twice its hit
  points over the enemy's blows a second), nothing after. Soonest there first, they go until together they would weigh 150% of
  the enemy; none go if all of them would not be a match, or if fewer than 2 would. Those sent are formed into an army (in
  formation, aggressive) holding the fight and sent to its relief (see Relief under Armies), so the player hears its horn and
  sees it coming. Once that is over it comes home, or back into the wave it saved, and the next relief waits 30 seconds. Its
  journal says why when a group calls and none goes. Classic and Easy send none. In matches between computer players it seldom
  fires (their waves fight far from home, and they rarely lose a fight near it); against a person it is a party caught near
  their town that brings it.
- **Reserve** (Hard, issue #681; `AI/AiPlayer.Reserve.cs`, tests in `AiReserveTests`): a wave of 16 or more going on foot
  for a building it knows of (a single wave, a joint attack or a siege army; not its final push; not one sent to where it
  guesses their town is: Hard's first waves are of that kind, and without a fifth of them it won one match of the 20-seed
  check fewer) holds back 22% of its soldiers, at least 3 (`ReservePercent`, `LeastReserve`, `ReserveFrom`): its fastest that
  are not machines or heroes. A joint attack is planned for the whole wave, the reserve taken out of its host. They follow the
  wave (or the armies of the joint attack) 30 columns behind its middle, on the way it came (`ReserveTrail`), fighting what
  they meet. The wave calls on them sooner than on anyone else: as soon as the rival soldiers it is at grips with weigh 40% of
  it (`ReserveCallPercent`), a real fight even if it is winning, for they are held back to fall on the enemy once drawn in
  (each army of a joint attack calls for itself, for they come at the town from different sides). They are called too once
  what they follow, within 100 columns of the building it went for, is worn down below 75% of the most it has weighed
  (`ReserveWornPercent`, `ReserveNear`): a wave bleeding under towers and walls or to shooters it cannot see meets no even
  fight that would call them, and would die short of them; they go in on the building's side. Called by a fight, they go
  if the wave (worn down until they get there) and they together would weigh 75% of the enemy (`ReserveMatchPercent`), for
  their blow on the flank or rear shakes the enemy too. They go as any relief does
  (formed into an army, round the enemy's flank or rear, the horn heard by the side they fall on), soonest first, and join
  the wave (a joint attack's first army) when it is over. A joint attack calls on its reserve only: help from home goes to it
  as reinforcements, as before. A wave so outweighed that it falls back does not call; its reserve comes home with it. If the
  wave wins on its own, or has nothing to fall on (the building it was sent at has fallen, or the wave is within 40 columns
  of it; and no rival soldier is within 20 columns of the wave) the reserve walks up and joins it in the assault; set upon on its way by rivals weighing 120% of it, it runs to the wave. A person who
  sees it trailing the wave can pick it off or screen it before it gets to strike.
- **Hunting parties** (Easy, Normal and Hard, issue #78; `AI/AiPlayer.Hunt.cs`, tests in `HuntTests`):
  from 4 minutes on, with no wave out, it clears the lairs spread across the map (boar, stone giants, bog
  horrors, crabs, wolves; not the cavern's, nor the dusk tree's warden unless it wants the tree: see "The dusk
  tree") for their rewards and prizes, but weighs each
  pack first. A pack is worth its monsters' hit points times their damage a second, as the computer weighs
  soldiers. It goes for the nearest lair it has seen within 200 columns of its town hall that the soldiers it
  can spare (all at home but the guard and the hurt) outweigh two to one (Hard: or one on its way to a far rival,
  see "Two fronts"), and sends just enough of them,
  nearest the den first (at least 2). A lair too strong for what it can spare is left alone, however near.
  The party goes for the pack where it sees one of them (packs roam), else the den. When what is left of the
  party is worth less than what is left of the pack it breaks off and comes home, and that lair is left
  alone for 10 minutes; it also comes home after 4 minutes. After a hunt the next may set out a minute
  later. Its hurt go home to heal. No party sets out while it sees rival soldiers or raiders within 64 columns of
  its town hall (Hard: nor for 20 seconds after it last defended its town).
- **Raided by monsters** (every level; `AI/AiPlayer.Raided.cs`, tests in `AiRaidedTests`): the gnolls a war camp
  sends at its storehouses are enemies to it like a rival's soldiers, for as long as they are out raiding it: its
  defence meets them by its buildings (Hard: with a party sized to what it sees there, three times their worth,
  not just the rival soldiers it has spotted) and takes back what they carry. Other monsters stay out of its
  defence, as before. A camp that has raided it is known to it from then on wherever it lies (the raiders' trail
  leads home), and its hunting parties go for that camp before any other lair within 200 columns. The gnolls
  out raiding are not counted in the camp's pack when it weighs the camp, so a party can go for it while they
  are away: a full camp of seven is too much for most armies to spare for, the three left at home are not.
  A big raid, one worth what the computer player started with or more (a warlord's warband hunting it above all: he
  alone is worth more than twenty spearmen), is a force to reckon with, not a few raiders (Hard). While one is out
  against it, the soldiers a hunting party, a foray, a wave or the reinforcements of a joint attack leave at home are
  worth at least 150% of the raiders (`RaidGuardPercent`; all of them, if all of them are not worth that), so nobody
  sets out to be caught on the road a few at a time while he is about; and raiders by a building of its away from its
  town hall are weighed as the whole raid from the first of them to show, and waited for by everyone in line by the
  town hall, as a rival's army worth half its own would be. Once the raid is beaten or has gone home it leaves its
  usual guard again.
  A warlord's warband counts as raiders only while he is out hunting it: fleeing or going home, it no longer holds
  anyone back (`AiPlayer.HuntedBy`). Hard then follows him (`AI/AiPlayer.Warlord.cs`, tests in `AiWarlordTests`):
  with no wave out and at least a wave's worth of soldiers spare beyond the guard, worth half again what is left of
  his pack and warband, it sends them at his camp (`StrikeWarlord`, `WarlordStrikes`, the journal's "strikes at the
  ... camp"), a lair wave given 6 minutes rather than 3 (`WarlordStrikeTicks`). And once it has sent its first wave (before that its hunting parties clear the lairs round it), while its soldiers, those out on
  parties counted, are within 70% of a wave (`NearWave`, `SavingForWave`), it sends no foray, ambush party or hunting
  party but against a camp that raided it, so that the soldiers come home to make the wave.
  In Survival the monsters of every wave out are raiders to the survivor too (they come from no lair to hunt), so
  a computer survivor meets each wave at its buildings rather than leaving it to whoever happens to stand near.
- **Cleared dens** (Easy, Normal and Hard; `AI/AiPlayer.Dens.cs`, tests in `AiDenTests`): once a lair it has seen
  within 200 columns of its town hall is cleared (by its hunting party or anyone) and the den is unused, it takes its
  faction's prize there (see "Cleared dens" under Monsters and taming). It sends one unit, its nearest that can use
  the den: a worker for a building (the wolf lodge, a boar pen, crab pots; only once it can pay for it, and the worker
  builds it; it keeps on, and waits at the den, if the town spends the goods meanwhile), a soldier at home that can take the form (a spearman becomes a Wolfheart), or a fighting unit at home,
  not hurt and bearing no relic, for a relic (its hunting party is nearest a den it has just cleared). The unit is
  left out of the army while it is on its way, and uses the den once in reach. One unit is out at a time; one killed on
  the way, or not there within 3 minutes, gives up and that den is left alone for 10 minutes. The classic level leaves
  dens be. All numbers are first guesses.
- **The dusk tree** (Easy, Normal and Hard; `AI/AiPlayer.DuskTree.cs`, tests in `AiDuskTreeTests`): the Settlers
  heal it and bloom with the staff, the Orcs and the Deepfolk hack it down while a rival could heal it (see
  "The dusk tree" under Monsters and taming).
- **Fishing** (Easy, Normal and Hard; `AI/AiPlayer.Fishing.cs`, tests in `AiFishingTests`): from 2 minutes on,
  with at least 6 workers and less than 300 food in hand, it lays out one fishing hut at the water's edge nearest its
  town hall, within 64 columns of it (the usual map's starts are 40 to 50 from the water), on shore it has seen, with
  no hazard under the hut and off ground it keeps off. It does not save up for the hut: it builds it only when the
  wood is there. With no such shore in reach it looks again a minute later. Once the hut stands it sends two
  workers to fish there while food is under 200 (idle ones first, then wood cutters, then other gatherers not on
  food), keeps them there until food reaches 300, then lets them go back to other work. Workers that went to fish
  there on their own count as its fishers. Hard fishes only inside its town (within 34 columns of the town hall,
  clear of its pits and wall, and only while no enemies are at its buildings) and sends no fishers of its own: it
  keeps its food spent on soldiers, so two workers held at the hut would be two fewer on wood all match, and its
  automatic workers fish there when food is the good it needs most. When the hut is 24 columns or more from its nearest storage it puts a
  storehouse by it, as by a hunter's lodge. The classic level never fishes. All numbers are first guesses.
- **Hunting deer** (Easy, Normal and Hard; `AI/AiPlayer.Lodge.cs`, tests in `AiHuntingTests`): from 3 minutes on,
  with at least 8 workers and less than 300 food in hand, it lays out one hunter's lodge within 12 columns of the den
  of the nearest herd of deer it has seen (the den's ground or one of the herd) within 100 columns of its town hall,
  that has more than the two deer hunters leave, is nearer its own town hall than any enemy's and is not by a monster
  lair it knows of (Hard: only while no enemies are at its buildings). Once the lodge stands it sends two workers to
  hunt there (idle ones first, then wood cutters, then other gatherers not on food), and lets them go back to other
  work when the lodge has no deer to spare in reach, sending them again once 4 are in reach. When the lodge is 24 columns or more from its nearest storage
  it puts a storehouse by it. The classic level never hunts. All numbers are first guesses.
- **Foresters** (Easy, Normal and Hard; `AI/AiPlayer.Foresters.cs`, tests in `AiForesterTests`): from 4 minutes on,
  with at least 8 workers and less than 400 wood in hand, once fewer than 6 trees stand within 28 columns of its town
  hall (Normal, walling its town, once the wall is laid out) it lays out one forester's lodge, the nearest spot to the hall at least 16 columns out (within 36; Hard: within
  34, and only while no enemies are at its buildings) on safe ground away from lairs, where saplings have room for at
  least 6 trees (`EconomySystem.PlantingRoom`); on Hard the lodge's planting ground (its reach of 10 columns round it)
  also keeps clear of its wall line and quarry pits. It does not save up for the lodge, and with no such ground it
  looks again a minute later. The rounds give no goods, so its automatic workers leave the lodge alone: it sends two
  foresters there itself while wood is under 400 (idle ones first, then wood cutters, then other gatherers not on
  food), keeps them there until wood reaches 800, then lets them go back to other work. Workers that went there on
  their own count as its foresters. Its wood cutters fell the grown trees like any others. The classic level never
  plants. All numbers are first guesses.
- **Mining the passes** (Easy, Normal and Hard; `AI/AiPlayer.Passes.cs`, tests in `AiPassTests`): the iron and gold
  seamed into a mountain pass's walls (see Monsters and taming) are what clearing its stone giant is for. Once no lair
  it knows of with monsters still about lies within 24 columns of a pass it has seen, within 160 columns of its town
  hall, nearer its own town hall than any enemy's and off the corrupted ground, it mines that pass while it needs the
  ore: gold while it holds a town whose mercenaries cost gold and has less than 80, else iron ore while it has a
  finished smelter and less than 150. With at least 10 workers it keeps 3 miners there (idle ones first, then wood
  cutters, then other gatherers not on food), sent to the block of the wanted ore (else the other) nearest the pass's
  middle that can be dug from beside without knocking anything loose or shutting the digger in; they go on through
  the seam on their own, and the wood cutting and hunting leave them be. It lets them go back to other work when the
  need is met, a giant (or another pack) is about the pass again, or no seam is left within 18 columns of the pass's
  middle. When the pass is 24 columns or more from its nearest storage it puts a storehouse in it (Hard: only while
  no enemies are at its buildings). The classic level never mines a pass. All numbers are first guesses.
- **Siege engines** (Easy, Normal and Hard; `AI/AiPlayer.Siege.cs`, tests in `AiSiegeTests`): once it has Smelting
  (late in its tech order), a finished barracks and 16 workers, it lays out a smelter, then a sawmill, then a siege
  workshop near its town hall, one at a time as it can pay for each (Hard: only while no enemies are at its
  buildings); its automatic workers keep the smelter and the sawmill going. A siege workshop is not counted as one of
  its barracks. The workshop trains catapults, two at a time, and they go out with the waves like other soldiers
  (they set its pace on a march). Once a wave is within 28 columns of its target, each catapult shoots the nearest
  enemy tower within 4 columns past its range, else the nearest wall or gate, else the target itself; a catapult with
  an enemy soldier in its dead ground backs off 8 columns; and up to 4 of the wave's other soldiers go for the
  enemy soldiers that come within 9 columns of a catapult, so they screen it. Once it knows of an enemy wall or gate
  still standing, the workshop also trains battering rams, up to 2 (with those queued; the 2 catapults are counted
  without them). In a wave within 28 columns of its target, each ram goes for the nearest known enemy gate within 32
  columns, else the nearest wall, else the target itself; it never backs off, and the same screen of up to 4 soldiers
  goes for enemy soldiers within 9 columns of a ram (riders and heavy infantry make short work of one). The classic
  level never builds them. All numbers are first guesses.
- **Keg bombers** (Easy, Normal and Hard; `AI/AiPlayer.Kegs.cs`, tests in `AiKegTests`): holding the goblins'
  town, a computer player that knows of an enemy wall or gate still standing hires keg bombers ahead of the other
  goblins, up to 3; with no wall known it never hires one. Its bombers are kept like its siege engines: never sent
  scouting, hunting or on a party, never kept back as a guard, and always taken along by the next wave. In a wave
  within 28 columns of its target each goes for the nearest known enemy gate within 32 columns, else the nearest
  wall, else the target itself, like a ram, with the same screen of soldiers, and never raises a ladder. The classic
  level never hires them. All numbers are first guesses.
- **Siege ladders** (Easy, Normal and Hard; `AI/AiPlayer.Ladders.cs`, tests in `AiLadderTests`): a wave within 28
  columns of its target that knows of an enemy wall or tower within 32 columns has up to 2 of its sappers raise a
  ladder against it, at the spot nearest the wave; with no wall known, a wave that has got no nearer its target for
  15 seconds looks along the straight way there for a cliff 2 to 10 levels high and raises one against that. It
  skips a face with a tunnel or gap dug in under it (a step there goes in, not up). Once the ladder is up, the sappers
  and up to 6 of the wave's soldiers nearest its foot climb it: the first soldier onto the top stays there to hold it,
  so an enemy up there cannot throw it down unopposed, and the rest go on at the target. Those not up within 45
  seconds go back to the wave. A ladder thrown down or lost is raised again after 20 seconds, up to 3 a wave. The
  classic level never raises them. All numbers are first guesses.
- **Tunnels under walls** (Easy, Normal and Hard; `AI/AiPlayer.Tunnels.cs`, tests in `AiTunnelTests`): a wave whose
  sappers burst out of the ground (the Deepfolk's burrowers) tunnels under an enemy wall rather than raising a ladder.
  Within 28 columns of its target, knowing of an enemy wall, gate or tower within 32 columns, it takes the crossing
  whose mouth is nearest the wave: a straight line square across the wall (at most 5 columns thick), from a mouth 5
  columns out on its side to an exit 4 columns past the far face, with no other building and no water on the way and
  the ground at both ends within a level of the wall's foot. Its burrower nearest the wave's middle walks to the mouth
  and digs down to 3 levels under the wall's foot by the column before it, on under the wall at that depth, so the
  wall keeps its footing and stands, and up to the surface at the exit. Once it is out, up to 16 of the wave's
  soldiers nearest the mouth go through after it, unseen underground, and each goes on at the target as it comes up
  at the exit, bursting out of the ground; those not through within 60 seconds go back to the wave. A leg that stops
  short (water, bedrock, a building in the way) or a digger lost gives that tunnel up, and another is tried after 20
  seconds, up to 3 a wave. With no burrower, or no crossing, a ladder goes up as before. The classic level never digs
  them. All numbers are first guesses.
- **Mine galleries** (Hard; `AI/AiPlayer.Mines.cs`, tests in `AiGalleryTests`): a wave within reach of its target with
  sappers that do not burrow, knowing of a thick enemy wall section or tower within 32 columns that a gallery can be dug
  under, sends up to 3 of them to undermine the one nearest the wave and raises no ladder while it is dug; the wave walks in
  once it falls. One lost is tried again after 20 seconds, 2 a wave. Defending, a gallery it has heard under a wall of its
  own is fought: up to 2 of its sappers not in a wave walk to a spot inside the wall and dig in to the gallery's last dug
  column under it, which spoils it, kept out of its home guard meanwhile; with no sapper to spare up to 4 idle soldiers go
  for the mouth if it is seen. Easy and Normal leave galleries to their listening posts' alerts. Each wave it sends takes
  up to 3 of its sappers along (`TakeMiners`, in place of the soldiers picked last), so it has a crew when it meets a
  wall: picked nearest the target first, the sappers waiting by the town hall used to stay home every time, and no wave
  in a real match ever mined. All numbers are first guesses.
- **Ships** (Easy, Normal and Hard; `AI/AiPlayer.Ships.cs`, tests in `AiShipTests`): with a finished barracks and 14
  workers it lays out a dock on the shore within 80 columns of its town hall (`DockRadius`: the generated map puts
  every start about 50 columns from its coast), where the water by the dock opens onto
  at least 300 columns a ship can sail (not a pond); with no sawmill yet it lays that out first, for the planks
  (Hard: only while no enemies are at its buildings, early in its look, before research, farms and its wall, saving up
  for whichever it cannot pay for yet; `PlanDock`). Room it cannot pay for yet counts while it looks for the spot, since
  with no sawmill it has no planks for the dock. Hard's workers work its workshops and smelters (`Smelt` in their
  lists, after the farms), so its sawmill makes the planks. A dock is not counted as one of its barracks, and ships are
  not soldiers: barracks training and waves leave them out. Its docks keep 2 fishing boats, one at a time as it can
  pay, which fish on their own (`FishingBoatsWanted`). Every 30 seconds it looks at the sea. While its way by
  land to the enemy (the town hall it knows, or where it guesses one stands) is cut off or more than twice the
  straight way (and that is at least 40 columns), and a ship from its dock could put soldiers ashore within 40
  columns of the enemy where they can walk on to it, its docks keep 2 transport ships; while it knows of an enemy
  wall, gate or tower a bombard ship from its dock could shell from the water, they keep 2 bombard ships (with
  Smelting). It works out the ways by land and water itself, so its looks change nothing in the game.
  - **Ferrying**: a wave out whose way by land is like that (it looks when it sets out, and twice more 30 seconds
    apart) is ferried by its free transport ships: they put in at the shore nearest the wave (within 40 columns),
    the wave walks there and boards, nearest first, and each ship, full or once nobody else is coming aboard (or
    after 25 seconds), sails them to the shore nearest the target from which they can walk to it and puts them
    ashore, then comes back for the rest. Once all are across the wave goes on from where it landed. A ferry gives
    up after 5 minutes; ships left with soldiers aboard put them ashore at home.
  - **Lifting reinforcements** (Hard): soldiers sent after a wave out that is not being ferried itself, still 40
    columns or more from it and with their way to it by land cut off or more than twice the straight way, are lifted
    across the same way by its free transport ships (it looks every 30 seconds): they board at the shore nearest
    them and are put ashore on the shore nearest the wave from which they can walk to it, then walk on and join it.
    Soldiers sent after the wave while a lift is under way go with it if they are on its side of the water. A lift
    gives up after 5 minutes, and ends with the wave.
  - **Bombard ships** sail out with a wave: while a wave of its own is out after a building, they shell the known
    enemy tower within 32 columns of it nearest it that they can reach from the water, else the nearest wall or
    gate, else the building itself, so the wave on land screens them. With ranged soldiers at home and a transport
    ship free, it sends up to 6 of them aboard (the ship puts in at the dock first) to sail with the bombard ships
    as their escort, keeping by the lead one and shooting from the deck. A bombard ship below 35% of its hit points
    sails home, and all of them do once the wave is over; the escort lands its archers at home.

  The classic level never builds docks or ships. All numbers are first guesses.
- **Carts** (Easy, Normal and Hard; `AI/AiPlayer.Carts.cs`, tests in `AiCartTests`): once it has a finished sawmill
  and at least 2 storage buildings besides its town hall (storehouses by its work, a second town hall), it trains
  carts at the town hall, one at a time while it has room and the goods, up to 2 (the two a building takes on supply
  duty; Hard: only while no enemies are at its buildings). Once the first is out it gives the town hall Keep stocked
  rules of 300 food, wood, stone, iron ore, coal and gold, so the carts bring what piles up in its far storehouses
  home, where raiders reach it last and its workshops are. Its workers leave the supply duty to the carts: Easy and
  Normal take supply off their default work list then (Hard's lists never have it). The classic level never trains
  carts. All numbers are first guesses.
- **Roads** (Easy, Normal and Hard; `AI/AiPlayer.Roads.cs`, tests in `AiRoadTests`): once it has the Roads tech, it
  lays a road from its town hall to each of its finished storage buildings, the way its carts, ponies and workers
  walk goods home: one road every 20 seconds at most, from the column just outside the hall nearest the storehouse to
  the one just outside the storehouse nearest the hall, and only with the road's stone plus 100 to spare on top of
  what it is keeping for other things. It lays none to a storehouse where the road would add fewer than 6 blocks
  (close by), would be longer than one road reaches (64), or would cross one of its own walls or towers (a gate is
  fine), a hazard, bog or quicksand, ground it keeps off near the Heartscar or (Hard) its pits; it does not look at
  that storehouse again. From Normal up it then lays a road from its town hall toward the front: from the column
  just outside the hall nearest the enemy town hall it knows of, straight toward it for 40 blocks (no further than
  halfway), the way its waves march; and a road from its nearest storage building to each of its quarries, mines,
  smelters, fishing huts and forester's and hunter's lodges, under the same rules. While the ground is damp or it
  rains or storms, Normal and Hard lay their roads every 10 seconds with 50 stone to spare instead, since roads keep
  their pace in the mud (paths already prefer roads, at half the cost of other ground). Hard lays roads only while no
  enemies are at its buildings. The classic level never lays roads. All numbers are first guesses.
- **Bridges** (Easy, Normal and Hard; `AI/AiPlayer.Bridges.cs`, tests in `AiBridgeTests`): every 30 seconds, once it
  has 8 workers, it looks for a plank bridge on the way to the enemy town hall it knows of (or where it guesses one
  stands). When the way by land from its town hall is cut off by water (or a drop or trench), or is at least 40 steps
  longer than the way over a bridge, it takes, of the banks it can walk to within 96 steps of the hall, the straight
  line across x or along z over the gap to ground from which it can walk to the enemy, short enough for one bridge
  (32 deck columns) and with room for a deck on every column, that makes the whole way shortest (between ways as
  short, the straightest); none over ground it keeps off near the Heartscar. With no sawmill it lays one out first;
  once it has the planks (2 a deck column, on top of what it is keeping for other things) it sends 3 spare workers to
  lay the bridge, and sends spare workers again while no one is building a column of it that can be built. Its waves
  then walk over it like any ground, so they need no ice or ships there; the enemy can walk over it too. One bridge at
  a time: while it stands whole it lays no other, and once a column of it is knocked out it looks afresh. A look that
  finds no bridge worth laying waits 2 minutes before the next, 4 after two such looks in a row and 8 after three or
  more, until the town hall it makes for changes (a look walks most of the map: on a big map with four Hard players, each
  look was a stutter of up to a tenth of a second). Hard lays bridges only while no enemies are at its
  buildings. The classic level never lays bridges. All numbers are first guesses.
- **Pack ponies** (Easy, Normal and Hard; `AiPlayer.Ponies` in `AI/AiPlayer.Carts.cs`, tests in `AiCartTests`): once
  it has Handcarts and a finished sawmill it trains 2 pack ponies at the town hall while it has room and the goods
  (Hard: only while no enemies are at its buildings). They find their work on their own. The classic level never
  trains them.
- **Listening posts** (Easy, Normal and Hard; `AI/AiPlayer.Listening.cs`, tests in `AiListeningTests`): sappers
  tunnel under walls unseen, so once it has a finished barracks it keeps one listening post 14 columns from its town
  hall towards the enemy (the nearest enemy town hall it knows of, else the last enemy building it saw; by the hall if
  it knows of neither). Once it sees an enemy sapper or hears an enemy unit underground it is threatened by diggers
  for 3 minutes after the last, and keeps up to 3 posts: each new one goes where the diggers were last seen (no
  further than 34 columns from its town hall), unless one of its posts already hears that spot. One at a time, as it
  can pay for each; Hard lays them out clear of its wall line and quarry pits. The classic level never builds them.
  All numbers are first guesses.
- **Field hospitals** (Easy, Normal and Hard; `AI/AiPlayer.Hospital.cs`, tests in `AiHospitalTests`): once it knows
  Field hospital and has a finished barracks, it keeps one field hospital 24 columns from its town hall towards the
  enemy (the nearest enemy town hall it knows of, else the last enemy building it saw; none while it knows of
  neither): past the hall's own healing reach, where raids come in and waves come home. As it can pay for it; Hard
  only while no enemy is at its town, laid out like the rest of its town. It researches Field hospital only once it
  knows where the enemy is; the classic level never researches it and never builds one.
- **Dams** (Easy, Normal and Hard; `AI/AiPlayer.Dams.cs`, tests in `AiDamTests`): once a second it weighs what the
  water held back by a dam would do if let through (`Floods`): the water beside the gap (at the level of the highest
  water next to it) fills the open ground it reaches from the gap below that level, within 24 columns, and it counts
  who would have the water over their heads there. It opens the sluice of a finished dam of its own when that is a
  rival unit it sees or hears (sappers in their tunnels, an army in a dug channel) and none of its own, and shuts it
  again 30 seconds later, so the dam holds once more (the water through stays). A rival's finished dam within 48
  columns of its town hall, where it sees it, is breached the same way: when digging out one of the two earth columns
  two or more deep nearest its sluice would flood rival units and none of its own, it sends its 2 workers nearest
  that column (not Hard's masons) to dig it out down to the bed, one breach at a time, and leaves them to it for at
  most 90 seconds. It does not build dams: on natural ground there is no dry low ground beside water for one to hold
  back. The classic level leaves dams be. All numbers are first guesses.
- **The Heartscar** (Easy, Normal and Hard, with the Awakening on; `AI/AiPlayer.Heartscar.cs`, tests in
  `AiHeartscarTests`): it **digs nothing near the heart**, where every block taken out wakes the dark power sooner (see
  The dark power): no quarry is marked out, and no rival's dam breached, within 50 columns of the column over the heart
  (its 48 and 2 to spare) when the dig goes down to 12 levels over the heart or lower; Hard quarries further off
  instead. Once the dark power wakes, and in the 2 minutes' warning before each stage, it **keeps off the corrupted
  ground**: the ground the corruption reaches by then (by the next stage, in its warning), its ragged edge and 4
  columns more. No building is laid out there, no tree felled, no ruin searched, no ancient site garrisoned, no lair
  or herd hunted and no quarry dug; a ruin party or a garrison there breaks off and comes home, and the ruin or site
  is left alone a while. Once a second, its **units on corrupted ground** that stand about or work there (not those
  fighting, routed or only walking through, nor those striking a rival's great work or retaking a site) are walked
  out of it, straight away from the heart, to 3 columns past the ground it keeps off. The classic level does none of
  this. All numbers are first guesses.
- **Ruin parties** (Easy, Normal and Hard; `AI/AiPlayer.Ruins.cs`, tests in `AiRuinTests`): from 6 minutes
  on (after the early rushes; a pair out looking sooner found lairs that drew Hard's hunting party away just
  as Classic's first attack came), never while it sees enemy soldiers within 64 columns of its town hall (Hard:
  nor for 20 seconds after an attack), and with 2 soldiers to spare (fit, not the scout or explorer, beyond the
  guard; a wave may be out), it
  sends those 2 to search the nearest old ruin it has seen within 240 columns of its town hall (see "Old
  ruins and what they hold"). It passes a ruin with a lair it knows of within 20 columns, or where what it
  sees within 20 columns outweighs the pair. Any of the pair a fight took off the search is sent back to it.
  The party comes home once the ruin is searched (by it or anyone it sees), after 3 minutes, or when it is
  outweighed there: then that ruin is left alone for 10 minutes. With no ruin seen, the pair goes looking,
  as a player would: it sweeps round the town hall in rings from 128 columns out (ruins stand at least 136
  from a start on the default map), to the unseen ground nearest it on a 24-column grid, and searches the
  first ruin it sees (a ruin counts as seen once its middle or a corner of its floor is). It comes home
  after 3 minutes of looking, or when what it sees around it outweighs it. The next party may set out 20
  seconds after one ends.
- Hard's **army**: its starting soldiers clear the lair as the others' do, but its fastest stays to
  explore round its town (a 28-column grid out to 112 columns), which is how it finds trees, lairs and
  city-states. Its soldiers at home gather beside the town hall (6 columns out from its south side), not
  12 columns out toward the enemy: there they heal as at home, and raiders come up against the town and
  all of them at once. It builds nothing within 8 columns of that ground, and a soldier shut in where it
  stands (the ground levelled for a house can leave a hole beside it) is left out of everything. It
  takes the enemy army to be worth what it has seen of it in the last 3 minutes, never less than the
  army a player starts with, and for 6 minutes after one of its own waves was beaten, what that wave
  was worth. While its own army is worth less than 20 points more than the edge its waves need to set out
  (below: 155% for a raider, 170% steady or a builder, 195% a schemer; never less than 120%), soldiers come
  before everything but houses (#599: kept at 120%, a Hard player that never saw the enemy army stayed short of
  the wave its own edge asked for and in some matches never attacked). Its barracks weigh a unit as Easy's do, times what it is worth in a fight for its price, and keeps its army mixed: once it has 12 soldiers, a role
  that is over half of them weighs half as much (`MixedArmyFrom`). It
  scouts the enemy town only when it means to attack (every look risks a rider, who comes home at 85%
  of its hit points): a wave of at least 12, leaving 15% at home (a quarter for a faction it plays
  balanced; in a free-for-all, 20% more on top of that while two or more rivals are still in, so a third side's wave
  does not find the town empty: `AiPlayer.FreeForAllGuardPercent`, issue #324), sets out when it is worth 150% of the
  enemy army and a scout has been for a look at their town in the last 3 minutes, or been chased off
  trying (with no one fast enough to scout, it goes without). Soldiers trained while the wave is out
  follow it in groups of 8, from beyond the guard: with two or more rivals still in, never fewer at home than
  the guard the wave left (another rival may come while it is away); against one rival the guard is the usual
  share of those at home, so the soldiers trained since go to the wave rather than wait at home while it is
  worn away. While a wave of its own is looking for the enemy (it set out for a guess, or
  has razed every building it knew of), a rider looks too, one of the wave's if it has one: it covers
  the ground several times as fast, and goes back to the wave once there is something to go for. A wave in a fight falls back when it is worth less than 60% of the enemies
  it sees round it, and comes home when it is down to a quarter of its soldiers; either way it counts
  as beaten. At home, enemies within 26 columns of a town hall of its own or of where its soldiers
  gather, or 14 of any other building, are met in formation, so its soldiers arrive together: by a town
  hall, by everyone; by a far building, a few raiders by a party worth three times as much, while a
  real force (half its own worth or more) is waited for in a line 10 columns out from the town hall,
  where its new soldiers come out. A wave that is out is called home only for enemies worth more than
  80% of the soldiers at home, and from more than 48 columns away only when they are by a town hall; a
  wave already within 64 columns of an enemy building at least 620 columns from home (on the large map,
  where the towns are about 700 apart; the default map's are about 520) is not called home at all, and races the enemy at its town
  rather than walk back too late (`PressOnFar`). It fights with Normal's focus fire, sends totem parties and hires as the others do. It does not raid
  yet, and in a long match it runs short of wood once the trees near its town are gone.
- Hard **hits where the enemy is weak** (`AI/AiPlayer.Forays.cs`, tests in `AiForayTests`). What it reckons guards
  a place is the worth of the enemy soldiers it has seen within 36 columns of it in the last 3 minutes, and three of
  its own average soldiers for each enemy tower it knows of within 14. Its waves go for the enemy town hall it knows
  of with the least guard (the nearer of two guarded within a tenth of each other), not just the nearest one. And
  while no wave is out because their army is too strong to take on at their town, from 10 minutes on it sends a
  **foray**: its 6 to 10 fastest soldiers it can spare beyond the guard (no siege engines, healers or hurt soldiers)
  at the nearest enemy building it knows of (not a wall, gate, tower or bridge) whose guard they outweigh 2.5
  times; a town hall only when it has seen nobody at all round it lately, and then before anything else, wherever
  it is. They knock it down, go on to the next such building within 40 columns (or to an unguarded town hall,
  with their time counted afresh; with nobody of theirs round them, to the nearest such building however far, timed
  afresh too, which is how a beaten enemy's town gets found), and come home when there is none, when what they see round them (within 18
  columns) is worth more than they are, or after 4 minutes unless they hit their building in the last 10 seconds; one below 40% of its hit points comes home on its own. A building it broke off from is left alone for 5
  minutes, and the next foray sets out 90 seconds after one ends. No foray leaves while a wave waits only for a look
  at their town (its scout on the way there, or its crystal lens just turned on it): the party used to go the moment
  the scout caught sight of their first building, seconds before the wave it was taken from set out, and crossed the
  map alone while a weakened wave followed (tests in `AiFinishTests`).
- **Styles**: how the computer plays a faction is in the game data (`aiStyle` in `data/factions.json`).
  The Orcs are played in **waves**: no walls, and nearly every soldier goes with the wave. The Settlers
  are played **balanced**: a walled town, and attacks that leave a good part of the army at home behind
  the wall. Easy and Classic play both the same; Normal walls only a balanced faction. Hard, balanced,
  marks out the line of its wall before it builds anything: round the middle of its town, 16 columns out
  from the town hall and 20 on the side of its door (where its soldiers gather), so its first farms and
  houses stand inside as near the town hall as they would without a wall (farmers carry every load to
  storage). There is a gate three columns wide in the north and south sides and two in the west and the
  east. It builds nothing on the line, right beside it, or within 4 columns of a gate in line with it,
  and digs no quarry within 3. It starts on the wall once it has a barracks and 16 workers, the side
  toward the enemy first: it saves up for a side, then lays it from one end to the other with never
  more than 6 columns waiting to be built (every site calls the nearest worker with nothing to do, so a
  whole side at once would call in half its workers). What it lays is barriers, so the whole ring is up
  for 196 wood. It then upgrades the wall out of what it can spare: only goods that nothing it is saving
  for needs, with 100 wood (and, for stone walls, 60 stone) left in hand, a column at a time with the 6
  waiting columns as before, the side toward the enemy first, and every column to wooden wall (516 wood in
  all) before the first to stone (1636 stone and 72 wood, after masonry, which pays for the facing that
  makes the wall three columns thick; a column that will be faced counts as three of the 6 waiting, as its
  two facings are sites too). While the wall is all it is
  short of stone for it keeps at most 3 workers at the quarry. Every 10 seconds it looks the wall over
  and lays again what has been knocked out (as a barrier, to be upgraded again). With the ring laid whole it also
  looks whether a soldier from up to 8 columns outside could walk in without a gate of its own (issue #651;
  `AI/AiPlayer.SealWall.cs`, `RingLeaks`; test in `HardAiTests`): a barrier is only 2 high, so where the ground
  outside is a block higher (on a slope, or by a bank) a soldier steps up onto the stakes, walks along their tops and
  drops down inside, and rivals' armies never found the town walled. It raises the columns where they step up from
  outside (not the whole stretch they could walk along from there) a tier, barriers to wooden walls (4 high) and
  those to stone, ahead of anything else on the wall and saving for them, 6 waiting at a time as before. Over the
  five CI seeds and three Hard against Hard matches the rings came up shut once raised; the only way in left was a
  natural cave running under a wall, which a wall cannot close. Its archers and mages at
  home are posted on the wall by the gate nearest the enemy, as many as there are free columns of walk
  along that side within 12 columns of the gate (on a stone wall, both edges of its deck), and stay up there when the enemy comes within 20 columns
  of them (the rest of its soldiers meet the enemy as before). A town too near the edge of the map for the line to fit gets no wall. Its waves
  leave a quarter of its soldiers at home, not 15%, and the part it sends is what has to be worth 150%
  of the enemy army, so it attacks with a bigger army in all than the Orcs would. At home its soldiers
  do not go out after raiders at a building more than 24 columns outside the line of the wall (they
  would leave through the gates a few at a time for a fight far from home, and be beaten in parts):
  they meet the enemy at the town. A town hall is always defended. The whole wall is 160
  columns (142 of wall and 18 of gate). Over 20 seeds against Hard's Orcs the ring of barriers was whole
  at 8 to 14 minutes (11 on average; the stone wall it used to build was started on its last side at 17),
  the first columns were wooden at 10 to 15, and at 20 minutes 63 of the 160 were, on average. After that
  it goes slowly, as wood is what Hard runs short of: in the nine matches that went the full 40 minutes
  44 to 160 columns were wooden at the end (96 on average), and one had the whole ring wooden (at 28
  minutes) and had started on stone. A barrier holds a group up for a few blows; a wooden wall takes
  four times as much, a stone wall eleven times for each of its three columns, and archers shoot from the
  top of both. Once the ring is laid whole, Hard puts **watchtowers** onto it (`AI/AiPlayer.Towers.cs`; tests in
  `HardAiTests`), out of the same spare wood (30 each, 100 left in hand), one site at a
  time: first one on each side of the gate nearest the enemy, just past the gate's columns, then one on each
  corner, the corner nearest the enemy first, six in all. Each goes over finished columns of the line
  that are not being upgraded (sliding up to 2 columns along the wall when something is in the way), and the
  wall under it is not upgraded while it goes up. Its archers and mages by that gate are posted on a tower
  there first (8 to a watchtower), and those already standing on the wall within reach climb up it while
  it has room (not those holding a gate with murder holes): from up there they aim better and the tower
  sees 14 columns through the fog. A tower knocked down leaves a gap in the line that is laid again as
  barriers, and the tower is put back on them. With Masonry, once two of its watchtowers stand, Hard lays out a
  **mason's yard** in its town and keeps one worker of its own cutting stone there (taken off automation, as
  automatic workers seldom go to the yard) while it has a watchtower left to replace and less than 60 cut stone,
  and then puts a **stone tower** over each of its watchtowers in the order it put them up, the two by the
  gate first (`AI/AiPlayer.StoneTowers.cs`: `StoneTowers`, `StoneReadyUnder`; tests in `HardAiTests`), one tower
  site at a time and never in the same look as a watchtower: centred on the watchtower, or shifted a column so
  that it still covers it whole, over finished wall columns that are not being upgraded. A stone tower takes only
  20 wood (with 60 cut stone), so Hard pays for the yard and the towers keeping 40 wood spare
  (`StoneTowerSpareWood`) rather than the wall's 100; it sees 18 columns, holds 16 archers and they aim better
  from it. The yard goes up at about 20 to 27 minutes, and the first stone tower some 4 to 5 minutes later if the
  wall stands whole that long, so in the CI matches against Classic, won by 20 to 33 minutes, Hard seldom gets one. One knocked down is
  laid again as barriers, a watchtower, then a stone tower. Hard does not
  fight from behind its wall yet, though: all but its posted archers still go out to meet whoever comes
  near the town, so the wall is worth less to it than it would be to a player who waits behind it.
- `scripts/ai-versus.sh` plays two levels against each other over 20 seeds with fog of war, the first
  level on a different side of the map each seed. With issue #2, Hard beat Normal and Classic in all
  20; Normal beat Classic in 12 (6 lost, 2 undecided after 40 minutes) and Easy in 9 (11 lost). Since
  the styles Hard still wins all 20 against each, but playing the Settlers balanced it takes longer
  over Normal (28 minutes on average, 22 before; 21 as the Orcs, as before). Hard's Settlers against
  Hard's Orcs (`--levels=hard,hard`) over 20 seeds: the Settlers won 2, the Orcs 10, 8 undecided (before
  the styles 5, 8 and 7): the wall costs the Settlers about a tenth of their army at 15 minutes and a
  quarter of it stays home, and a wall does not yet give that back.
  With the wall tiers (walls laid as barriers and upgraded) the numbers are about what they were: Hard
  beat Classic in all 20 and Normal in 19 (as the Settlers in 29 minutes on average, as the Orcs in 21);
  Normal beat Classic in 11 (7 lost, 2 undecided) and Easy in 9 (11 lost); Hard's Settlers against Hard's
  Orcs won none, lost 11 and left 9 undecided. The match Hard lost to Normal (seed 19, as the Settlers)
  went at 6 minutes: its soldiers followed raiders seen from its half-built wall out past it, and met
  Normal's whole first wave outside the town.
  With the bigger walls (stone walls three columns thick, at 10 stone a column) and the towers, Hard beat
  Classic in all 20 and Normal in 18 (1 lost, the same seed 19, and 1 undecided after 40 minutes; as the
  Settlers in 28 minutes on average, as the Orcs in 21).
  Before issue #2 Normal (then called Hard) was told where the enemy starts and beat Classic in 15:
  finding the enemy itself costs it and Easy some of that, and Classic still sees through the fog.

**Leaders** (`src/Sim/AI/AiPlayer.Leader.cs`, `data/leaders.json`, `src/Sim/LeaderSystem.cs`). Every computer
player but Classic is led by a named leader with a temperament, picked on the start screen or dealt by chance (no two
neighbours alike, and drawing on none of the match's random numbers). The temperament changes how it plays at its
level, not how well:

- **Raider** (Vessa Quickbrand, Korrak Ashmane): its first wave sets off at 4 minutes instead of 5, waves go 4 soldiers
  smaller, Hard's attacks at 135% of the enemy's seen strength instead of 150% (and with 10 soldiers, not 12), a 5% smaller
  home guard, and Hard's first foray at 6 minutes instead of 10, again every minute.
- **Builder** (Old Maudrin, Talia Greywall): a wall round the town whatever the faction's style (so the Orcs wall up too),
  a 5% bigger home guard, its first wave at 5 and a half minutes and Hard's forays later (12 minutes), and its armies
  holding the line.
- **Schemer** (Sel Varrow, Ilsabet Thorne): waits for an opening, a rival with at least half its seen strength seen away
  from home (beyond 48 columns of the town hall it means to hit) in the last minute and at most 30% near it: then it goes
  with 4 fewer, at 120%
  (and from Easy up even at half the strength), otherwise it waits for 175% and 4 more. Its joint attacks split
  smaller waves into a feint and the main blow. Its patience runs out: once it has held back for 3 minutes a wave its
  level would send, it goes as a steady leader would until that wave sets out (`OutOfPatience`, `PatienceTicks`).
- **Steady** (Bram Oakhelm, Ysolde Brightspear): plays as before.

The armies of its joint attacks follow a battle plan (see [Armies](#armies)) chosen by `PlanFor` from the temperament
(the raider Aggressive, the builder Hold the line, the schemer Cautious with a chase when the enemy breaks) with rules
for the enemy it has seen put first: archers shot at 50% or more of their strength rushed, cavalry at 30% met with a
spear wall, area attackers at 20% spread against, and a regroup when the army is the weaker. A leader speaks through
the alerts of every other player (`LeaderSaysCommand`, `GameEventKind.LeaderSays`, a line a moment from its data:
greeting, attacking, raiding, beaten, defending, a triumph, losing a town hall and learning a rival's habit, see "Battle lessons" under Armies), never more than once in 15 seconds,
and a computer player at most once in 30 but for its greeting. The leader is recorded in the command log as `leader P L`
and in a saved game's `computer` line, so replays and resumed matches keep it; `--leaders=A,B` in the match runner
and `scripts/ai-leaders.sh` play one leader against another. A computer made with no leader plays as before.

**Ambushes** (`src/Sim/AI/AiPlayer.Ambush.cs`). Where it suits the leader, a computer player sends a small party out as
an army to set an ambush (see [Armies](#armies)) on the straight way from its town hall to the nearest rival town hall it
knows of, with the same battle plan its joint attacks get, archers picked first, never machines or the hurt, and only
with at least 6 soldiers left at home besides. A schemer does it from Normal up, from 4 minutes, with 5 soldiers (6 at
Hard) 40 columns out; at Hard a raider from 4 minutes with 8 soldiers 56 columns out, on the rival's side, and a builder
from 8 minutes with 6 soldiers 28 columns out, guarding the way to its town. A steady leader, Easy, Classic and a
computer with no leader never do. Before it sends one it looks for cover to lie in round the spot (at least 6 covered
columns, every other column, within the 14 an army hides in): if there is none it tries spots 8 and 16 columns nearer
home or further out and 12 to either side of the way, nearest first, and with cover at none of them it sends no party
and looks again 3 minutes later (a raider on open ground walked out and back every 4 minutes for nothing). The party is its own: no wave, hunt or defence takes it. It comes home (out of its
army, the hurt to heal) when it is down to half its soldiers, when it found no cover there, when it is given other
orders, or once it has waited 6 minutes with nothing sprung, and the next sets out 3 minutes after. What it has learned moves it (see "Battle lessons" under Armies): a spot that was found, beaten or waited out is
spent for a while, and a rival's way in, once known, is where it lies in wait.

`AiMatch.Play` plays computer players against each other from the usual start (town halls, four of every
trained unit, the lairs and the city-states), and `--ai` in the match runner does it from the command
line, prints the winner and fails if there is none:

```bash
dotnet run -c Release --project tools/MatchRunner -- --ai --seed=3 --record=ai.log   # at most 40 minutes
```

CI runs `scripts/ai-matches.sh`, issue #15's check, Hard against Classic with fog of war (since issue #47; Hard
plays the Settlers there) on seeds 1 to 40 of the default map, 40 game minutes at most each, played in two CI jobs
side by side and judged together in a third. Since issue #662 it judges Hard over all of them rather than each one, as
a single seed flips on changes that have nothing to do with how it ends: Hard must win at least 32 of the 40 (80%) and
the median of its winning times must be 29 minutes or less. The bar was first 16 of seeds 1 to 20 (develop when the
check was made: 18 wins, median 26:18); with develop down to exactly 16 of them, two knife-edge seeds flipping failed
a change that won more of seeds 21 to 40 than develop did, so the check now plays twice the seeds at the same share
(develop then: 34 of 40, median 24:40). Replaying the
logs of seeds 1 to 5 must give the same hashes and winner. Given seeds of its own, the script wants every one won.
The check's matches are played without [combo moves](#combat) (`--no-combos`; `COMBOS=1 scripts/ai-matches.sh` plays
them with), as they are without day and night, weather and world events: with combo moves the fights go a little
differently, and on two of the first five maps (seeds 1 and 3) Hard's waves then stall on the wild (the warlord's warband,
the hydra, the dragon) and on its own raiding parties until the 40 minutes run out. Over seeds 1 to 10 Hard won 10 of
10 without combo moves and 8 of 10 with them (the other two undecided, not lost); no one combo is behind it, each
turned off alone leaves a match undecided. Making Hard finish those wars with combo moves on is work of its own.
All the numbers are first guesses for playtesting.

## Colossi

`src/Sim/Units/CombatSystem.Colossi.cs`, `src/Sim/Units/ArmySystem.Colossi.cs`: a faction's one towering late unit
(`"colossus"` on a unit in `data/units.json`, `ColossusDef`), about five times a man's height, the showpiece of a late
battle. Every faction has one. All numbers are first guesses for playtesting.

| Colossus | Faction | Tech | Trained at | Fights | Weak to |
| --- | --- | --- | --- | --- | --- |
| Iron colossus | Settlers | The iron colossus (Smelting, Veterans' school) | Siege workshop | A great sweep round it (then stands open), a hammer fall on its foe, a furnace blast at the back line once wounded; soldiers near it hold their nerve | Sappers (+150%), siege engines (+50%) |
| War mammoth | Orcs | War mammoths (Beast pens, Blood rage) | Barracks | Gores after a run, tramples round it (then stands blowing), tosses its foe, its tower's archers volley at the back line; frightens what it strikes | Spears (+80%) |
| Bone colossus | Gravebound | The bone colossus (Soul-mending, The reaping) | Barracks | Reaps round it (then stands spent), the dead's hands grasp the back line and hold it; every death near it gives it back 3% of its life | Crushing blows (+60%); no healer mends it |
| Elder treant | Elves | The elder treant (Wake the wood, Barkskin) | Barracks | Sweeps its boughs round it (then stands rooted), stamps on its foe, roots come up under the back line and hold it; takes root and heals 2% a second standing its ground, and trees spring up round it while it stands still (up to 6) | Blades (+50%), sappers (+80%) |
| Rune golem | Dwarves | The rune golem (Runes of warding, Smelting) | Barracks | Shakes the ground round it, throwing everyone down (then its runes dim and it stands open), brings its fists down on its foe, hurls boulders at the back line; heavily armoured, sees in the dark, dwarves near it hold firm | Casters (+120%), crushing blows (+30%) |
| Brood mother | Deepfolk | The brood mother (Molting, Brood warrens) | Brood chamber | Thrashes round it (then stands heaving), shears its foe, sprays acid at the back line; two skitterlings hatch round her every 15 seconds while fewer than eight she hatched live; frightens what she strikes | Ranged units (+50%), arrows and bolts (+50%) |
| Swamp leviathan | Reptilians | The swamp leviathan (Lurkers' strike, Raptor pens) | Barracks | Lashes its tail round it (then lies still), death-rolls its foe, a mud wave knocks down the back line; its bite hobbles; wades, hides in the water and heals 1% a second even in a fight, twice that in the water, but is cold-blooded | Riders (+60%), blades (+40%); the cold |
| Shadow oni | Clan Kage | The shadow oni (Strike from the shadows, Blinding dark) | Barracks, for 20 honour too | Sweeps its club round it (then stands open), smashes its foe, a shadow grips the back line; hides while it stands still, strikes workers, casters and heroes twice as hard, frightens; softer in the daylight, harder in the wilds | Riders (+80%), arrows (+50%); the daylight |
| Erlking | Fey | The Erlking (The Wild Hunt, Moonlit revels) | Barracks, for 120 mana too | A ring of thorns round him (then stands open), runs his foe through, calls moonfire down on the back line; whoever he strikes is bewitched (deals half for 4 seconds); frightens | Heavy infantry (+80%), blades (+50%) |

- **One of a kind**: a player has at most one living or in training, like a hero. It costs a great deal and takes over a
  minute to make.
- **A boss's moves**: it fights with the telegraphed moves of the wild bosses (see Boss fights): a ring on the ground
  before each lands, so the enemy can step out of it, and after its big move it stands cracked open for a moment, taking
  more and open to a hero's crushing finisher. It is a boss to the powers too.
- **Unshaken**: it never breaks and runs, is never frightened or put to sleep. The Dwarves' staggering blows still cost
  it the move it was winding up.
- **Its coming**: every player is told when one comes into the world, and the enemy within a few columns of its first
  step are knocked off their feet.
- **Its fall**: when it dies it goes over, away from whoever struck it down, and two seconds later lands across six or
  seven columns, crushing and knocking down whoever is under it, its own side too. The war mammoth's crew of archers leap
  clear; the bone colossus breaks apart and its bones get up as five skeletons; two treants step out of the elder treant's
  crown; six skitterlings spill out of the brood mother; the leviathan's three blowpipers leap clear, three kunoichi drop
  from the oni's shoulders and six sprites scatter from the Erlking's cloak. Every player is told it fell.
- **Armies**: an army that sees an enemy colossus brings it down (the tactic shows as "bringing down their colossus"):
  the soldiers that hurt it most, its weakness, the archers and the heroes go at it, and everyone piles in while it stands
  open. An army whose own colossus is beset guards it ("guarding its colossus"), going first at the foes that hurt it
  most. The general's armies do the same.
- **Computer players** research their faction's colossus tech mid-game and train the colossus once they have an army of
  10 soldiers, then send it with their waves. Once they have 24 soldiers and still cannot pay for it, they hold back
  the training that would spend what it needs, to save up for it.
- **Look**: hand-sculpted low-poly models (`scripts/restyle/colossi.py`), dust thrown out by its first step, a shadow
  lengthening along where it will fall, a slow topple and dust bursting up along its length when it lands
  (`CombatRenderer.Colossi.cs`, `UnitRenderer.Topple`).

## Faction powers

`src/Sim/Units/PowerSystem.cs`: each faction has one spectacular late-game move of its own (`"power"` in
`data/factions.json`, `PowerDef`), charged by playing the faction its way and called down on a spot to turn a battle.

- **Charge**: a power fills to 1000 points from what its side does, never from waiting. Each faction's `charge` says
  what counts: hit points its units take off enemy units (`damage`, with `ranged` on top for its ranged units and
  `water` for units standing in water), hit points its units lose (`taken`), enemy units killed (`kill`), units of its
  own lost (`loss`), monsters tamed (`tame`), units trained or hatched (`trained`), mana spent (`mana`) and clan
  honour earned (`honour`). Units a power made give no charge.
- **When**: once it is full and the match is 8 minutes old, the power button on the top bar lights up (Ctrl+A). Click
  it, then a spot you see; it is called on that spot. Calling it empties the charge, which starts filling again.
- **The warning**: every player sees a ring on the ground where it will land, its name in an alert, for 4 or 5
  seconds before it lands (`warn`), so the enemy can get out of it, pull back or ready the counter. Computer players
  from Normal up walk their units out of a rival's ring (but not out of a banner or a wood, which help the caller).
- **A power that does nothing** (the brood under stone, no trees for the forest) gives the whole charge back.
- **Auto-cast**: the Auto switch beside the button (Ctrl+Shift+A) calls it by itself once charged, on the biggest
  crowd of enemy fighters you see (at least 6; for a power that helps your own side, at least 4 of yours in a
  fight); Crack the Earth and the Swamp Rises count your own units caught in it against a spot. Computer players from Easy up call theirs the same way, Normal and Hard waiting for a bigger fight (10 enemy fighters for a power that strikes, 7 a side for one that helps), and Hard keeping the banner, the dark and the forest for fights on the rivals' side of the map, nearer a rival's town hall than its own.

The powers (radius in columns round the spot):

| Faction | Power | Charged by | What it does | The counter |
| --- | --- | --- | --- | --- |
| Settlers | Hour of Legends (12) | fighting: 40 per 100 damage, 10 a kill | A banner of the old heroes: your units round it are healed 40% of their hit points, rallied, strike 40% harder and take 25% less, for 20 seconds | Tear the banner down: an enemy fighter within 3 columns of it with none of yours there ends it |
| Orcs | Beast-King's Roar (12) | killing (30 a kill), taming (150 a monster), 10 per 100 damage | Enemy fighters round it break and run (heroes, machines and great monsters stand); your fighters there strike 30% harder for 15 seconds | A hero of theirs within 8 columns steadies their units: none of them run |
| Deepfolk | The Hive Erupts (5) | the swarm: 12 a unit hatched, 8 a unit lost, 10 per 100 damage | Up to 12 skitterlings burst out of the soft ground, each striking enemies within 2 columns for 20 and knocking them down; they fight 45 seconds and burrow home | Stone, roads, buildings and water keep the brood under |
| Elves | Wake the Forest (14) | the bow: 20 per 100 damage, 30 more by archers | A treant steps out beside each tree trunk round it, up to 8; they fight 45 seconds and take root as new trees | Fight it away from the woods, or cut the woods down: no trees, no treants |
| Dwarves | Crack the Earth (8) | the anvil: 50 per 100 damage taken, 15 a unit lost | Chasms split the ground in a star, swallowing whoever stands on them, and every enemy round it is thrown down for 2 seconds | Stone buildings and water hold; units out of the ring before it lands are spared |
| Reptilians | The Swamp Rises (9) | 30 per 100 damage, 30 more fighting in water, 10 a kill | The soft ground round it floods for 40 seconds, enemies on it taking 15 and swept off their feet, then wading | Stone, roads and slopes stay dry |
| Clan Kage | Night of Blades (14) | honour (20 a point), 25 per 100 damage | A great pall of darkness for 20 seconds: enemies in it are blinded and the clan strikes 50% harder in it | Step out of the dark to see again |
| Fey | Midsummer Dream (10) | spending mana (80 per 100), 20 per 100 damage | Every enemy round it falls asleep for 12 seconds, waking when hurt | Heroes, machines, ships and great monsters never sleep |
| Gravebound | The Dead Walk (7) | spending souls (40 per 100, soldiers and spells), 10 a kill | Up to 10 skeletons claw up out of the ground round it and fight for 40 seconds, then crumble; every enemy there loses 30 morale | Heroes, machines, ships and the dead feel no dread; water and buildings keep the dead under |

In the game the warning is a ring in the power's colour with a column of light, the landing a flash and a shockwave,
and each power its own look (the banner, the cracks, the brood bursting out, the flood). The first time a power is
charged a hint points at the button, and the first time a rival's power comes down near you another warns of it;
both are in the Encyclopedia's Guide. In test mode the "Charge power" buttons on the Cheats tab fill one at once.
Tests in `tests/Sim.Tests/PowerTests.cs`; screenshots from `scripts/ui-powers-screenshots.sh`.

## Grand spells

`src/Sim/Units/GrandSpellSystem.cs`: each faction has one rare, very costly spell of its own (`"grandSpell"` in
`data/factions.json`, `GrandSpellDef`), cast from a caster's own magic to turn a battle. Unlike a faction power,
which play charges, a grand spell is bought with mana (souls for the Gravebound), and it is what a side that has
banked hundreds of mana spends it on.

- **When**: once the match is 6 minutes old and you have the mana and a caster (a unit with the caster role, or for
  the Deepfolk a spitter), the grand spell button on the top bar lights up (Ctrl+Shift+G). Click it, then a spot you
  see within 24 columns of one of your casters.
- **The ritual**: the nearest caster channels the spell for 3 to 5 seconds (`channel`), held where it stands, and every
  player sees its ring on the ground and the caster's light, its name in an alert. The enemy can get out of the
  ring, or go for the caster: soldiers of every side weigh a channelling enemy caster heavily as a target.
- **Broken**: if the caster dies, is put to sleep, frozen, knocked down, staggered, taken prisoner, breaks and runs,
  goes aboard a ship or is snatched up by a harpy before the spell lands, the ritual is broken: half the mana comes back and the spell waits 10
  seconds.
- **The wait**: once it lands the spell waits 2 to 3 minutes (`wait`) before it can be cast again.
- **Auto-cast**: the Auto switch beside the button (Ctrl+Shift+H) casts it by itself when it is ready, on the biggest
  crowd of enemy fighters in a caster's reach (at least 6; for a spell that helps your own side, at least 4 of yours
  in a fight). Computer players from Easy up cast theirs the same way, Normal and Hard waiting for a bigger fight
  (9 enemy fighters, 6 of theirs). While theirs is ready or nearly so they keep its cost back rather than spending
  that mana on lesser things. From Normal up they answer a rival's ritual: up to 6 of their nearest fighters within 18
  columns go for the caster, and the rest walk out of a ring that would strike them.

What falls from the sky (the meteors, the bolts, the acid rain) does not reach units under a roof or underground, in a
tunnel, a mine gallery or a cave, and auto-cast and computer players do not count them when they pick a spot.

The spells (radius in columns round the spot, cost in mana):

| Faction | Spell | Cost | What it does |
| --- | --- | --- | --- |
| Settlers | Meteor Storm (9) | 300 | 12 burning stones fall over 6 seconds, each dealing 45 to the enemies where it lands, throwing them down and leaving a crater |
| Orcs | Call of the Wild (6) | 300 | 3 trolls burst up out of the ground, dealing 25 to the enemies over them, and fight for the clan for 45 seconds |
| Deepfolk | Acid Rain (8) | 250 | For 10 seconds the enemies under the cloud take 8 a second and are corroded, every hit on them landing 40% harder |
| Elves | Grasp of the Old Wood (10) | 300 | Every enemy on dry ground in it is held fast for 8 seconds, thorns cutting them 5 a second; heroes, machines and anything in water tear free |
| Dwarves | The Great Rune (10) | 300 | For 25 seconds your units under the rune take half from every blow and shot |
| Reptilians | Marsh Storm (10) | 300 | 10 bolts strike the enemies in it over 6 seconds, 40 each and a jolt that stuns, running on at 60% to every enemy wading within 5 columns |
| Clan Kage | Mark of a Thousand Blades (12) | 250 | For 15 seconds every enemy in it takes 60% more from the clan, whose fighters go for the marked first |
| Fey | The Wild Hunt Rides (10) | 500 | 8 wild huntsmen ride out of the air and fight for 45 seconds; every enemy there loses 30 morale |
| Gravebound | The Reaping (9) | 250 souls | Every living enemy in it loses 35 hit points, the Gravebound's dead there are mended as much, and up to 10 of those it kills rise as skeletons for 45 seconds |

In the game the caster raises its staff in a circle of runes, a beam of light climbing from it, and the ring at the
spot shows the spell's colour; each spell has its own look (stones streaking down and bursting, bolts and their
forks over the water, a green cloud and its rain, roots and thorns, the glowing rune, red marks over the doomed,
the hunt riding in, life drawn out of the struck). In test mode the "Grand spell ready" buttons on the Cheats tab
ready one with the mana at once. Tests in `tests/Sim.Tests/GrandSpellTests.cs`; screenshots from
`scripts/ui-grandspell-screenshots.sh`.

## Terrain magic

`src/Sim/Units/SpellSystem.cs`: spells that reshape the ground, made of the same blocks digging and building
use (the design doc's "Shape with magic"). A unit type has its spells in `data/units.json`; the mage has four.

- **Earth Wall** (`EarthWallCommand`, `"earthWall": true`: the mage): a wall of earth rises along a line
  (the line a wall is laid along) of up to 8 columns, 3 blocks high from the ground, so nobody walks through
  or climbs over it. Its top is grass, the rest soil. The line's middle must be within 12 blocks of the mage;
  one further away walks up and casts once in range (any other order on the way calls it off, and costs
  nothing). Of the selected units, the mages that are ready cast together (see Group spells below).
- **Where earth rises**: on ground a unit stands on, but not where a building or a city-state's town is, on
  water, or in a column with a unit standing in it (or right at its edge). Leaves in the way are pushed aside;
  an overhang stops the column short.
- **How long**: the wall stands 45 seconds, then the earth still there sinks back into the ground. Until then
  workers can dig through it (it gives nothing) and sappers can tunnel it, like any earth; earth dug out from
  under falls as rubble, which stays.
- **Waiting**: a mage that cast a spell (either one) waits 40 seconds before it can cast again; others are
  not held up.
- **Mana** (`SpellSystem.ManaCost`): every spell costs its player mana, channelled from crystal at a shrine
  (see Crystal, shrines and mana under Economy): Earth Wall, Grow Forest and Flood 20, Ice Bridge 25, Chasm 30, for each
  mage that casts it, so a group spell of three costs three times as much. With too little for one mage, nothing
  is cast and nobody waits; a group casts with only as many mages as the pool covers (the ones already in range
  first), counted again when it goes off, so mana spent while some walked up leaves the last ones out. A spell
  that changes nothing (an ice bridge with no water, a grove with no room) costs nothing. The spell buttons show
  the cost and grey out while there is too little.
- **Ice Bridge** (`IceBridgeCommand`, `"iceBridge": true`: the mage): the mage freezes the water into a
  level way of ice from bank to bank, the way a bridge is laid: both ends must be ground about level with each
  other (at most a climb apart), and the ice runs one block under the higher end's standing level, in every
  column of the line whose ground is lower than that, and in the column on each side (across the line's longer
  axis), so an army crosses three abreast. At most 16 columns of the line take ice. Some column of the line
  must have water under it: the ice is frozen out of the river, so a dry trench or chasm gets none. Where the
  banks are as low as the water the water's top freezes; where they are higher (the river's steep banks) the
  ice stands over the water at their height. Ice forms in open air or water (leaves are pushed aside) with
  room to stand above it, and not where a building or a city-state's town is. The middle of the line must be
  within 12 blocks of the mage, which otherwise walks there, or to the nearest dry ground beside it, first.
  A line that spans nothing (its ends not ground, or no water between) freezes nothing and costs nothing.
- **Ice**: anyone walks on it, but it is slippery: a unit on ice keeps seven eighths of last tick's slide
  and puts only an eighth of its step where it wants to go, so it takes about a second to get up to speed,
  swings wide on a turn, and slides on a block or two after it stops (bumping into something stops it that
  way). Nobody digs it, and earth does not rise on it. It holds 30 seconds, shows dark
  cracks in its last 5, then melts, back into water where it was water and into air above that. A unit still
  on it falls to whatever is under it: into shallow water it wades on, but with only deep water under it, it
  drowns (as if crushed: nobody gets the kill).
- **Chasm** (`ChasmCommand`, `"chasm": true`: the mage): the ground along a line (the line a wall is laid
  along, as long as an earth wall) opens 3 blocks deep, deeper than a unit climbs out of. Whoever stands on it
  falls in and takes 15 damage, as from falling ground (nobody gets the kill), and is stuck at the bottom,
  where archers on the edge have them, until the chasm closes. The middle of the line must be within 12 blocks
  of the mage, which otherwise walks up first.
- **Where the ground opens**: natural ground (earth, sand, stone, ore, rubble) all the way down, so not a
  tree's trunk, a building or a city-state's town, and not where water or ice is on, in or beside the pit
  (a chasm is not a channel from the river). Loose ground around it may still fall in, as when digging. A line
  with nothing to open costs nothing.
- **Closing**: after 30 seconds the ground closes as it was (stone back as stone, ore as ore), bottom up,
  wherever it is open again; ground that fell in stays. Units in it are lifted back out onto the top, unhurt,
  however deep they are: a chasm opened in the floor of another (a quake called down twice in one place) leaves
  nobody in the rock when the last of them closes.
- **Grow Forest** (`GrowForestCommand`, `"growForest": true`: the mage): full-grown trees spring up along a line
  (the line a wall is laid along, as long as an earth wall) on every other square of the tree grid (one column, or
  2 by 2 on the default map), so the line becomes a row of trees with a gap between each two. Trunks stop arrows
  and feet, so a grove is cover for archers and a screen an army files through a few at a time; the crowns are
  high enough to walk under. The trees stay: they are ordinary broad-leaved trees, and wood cutters fell them for
  wood. A tree grows where every column of its trunk is natural ground (earth, sand, stone, ore) at one level with
  open air (or leaves, pushed aside) over it, and not on a building, a city-state's town, water, ice, a hazard or a
  unit standing there. The middle of the line must be within 12 blocks of the mage, which otherwise walks up
  first. A line with no room for a tree grows nothing and costs nothing.
- **Flood** (`FloodCommand`, `"flood": true`: the Reptilians' marsh shaman; `SpellSystem.PlanFlood`, `FloodPool`): the
  water comes up out of the ground along a line (the line a wall is laid along, as long as an earth wall): the top block
  of each column turns to water, a pool a block deep, which units wade (everyone but the amphibious at 70% of their
  pace, see Wading under [Moving](#moving)). Whoever stands there sinks into it. A column floods where its top block is
  soft natural ground (grass, soil, sand, swamp mud or gloom moss: not stone, a road, a field or a building's) with ground
  under it to hold the water, open air (or leaves) over it, no building, city-state's town or hazard, and no open air
  beside it at its level, so the water does not run off down a slope or into a hole. The middle of the line must be
  within 12 blocks of the shaman, which otherwise walks up first. It costs 20 mana. After 40 seconds it drains: each
  block still water is the ground it was again, and whoever stands in it is lifted onto it. A line with nothing to flood
  costs nothing.
- **Group spells** (issue #39): every ready mage among the selected casts the spell together, up to 3. The
  ones in range wait while the others walk up, and the spell goes off once all of them are in range (one given
  another order on the way drops out, and the rest cast without it). Each mage beyond the first makes an earth
  wall or a chasm one column thicker (the line, then the column before it, then the one after) and 4 columns longer (8,
  12, 16), an ice bridge 2 columns wider (3, 5, 7 abreast), and a grove a row of trees thicker: each new row two
  squares of the tree grid to one side (then the other), its trees on the gaps between the first row's, so the grove
  is staggered. Every mage in the group then waits its 40
  seconds; a mage still waiting does not join.
- **In the game**: the Earth Wall button (Shift+Y), the Ice Bridge button (Shift+'), the Chasm button (Shift+Z) and the Grow
  Forest button (Shift+L) show with a mage selected, the Flood button (Ctrl+Y) with a marsh shaman, greyed out with the wait while none of the selected is ready. All numbers are starting guesses to
  be tuned in playtests.
- **How it looks** (`game/scripts/SpellRenderer.cs`, `CombatRenderer.Spells.cs`; none of it is part of the rules, where
  a wall is there, a chasm open, the water frozen, the ground flooded and a tree full-grown in the tick it is
  cast): the ground, ice, water and trees a spell makes are drawn
  moving. The casters plant their staffs and haul (to raise a wall) or raise them and thrust them at the line
  (to open a chasm). A light in the caster's own colour runs the line from their end; the wall heaves up behind it
  with a little overshoot, in about a second, throwing dust from its foot and clods from its top, and when its time
  is up it slumps back unevenly into the ground under a cloud of dust. A chasm opens along a jagged crack of light:
  the ground caves in behind it, the middle of the line first, with those standing on it, dust blows up and stones
  roll off the lips; when it closes the ground comes up again under them, the edges first, and a seam of light
  runs out along the crack as it shuts. An ice bridge freezes across from the casters' bank: a cold light runs
  ahead over the water and the ice pops up behind it along a ragged front, throwing rime, in well under a second;
  when its time is up it breaks into floes that tip, shrink and sink, leaving swells and spray. A flood's ground
  sinks along the line from the shaman's end into a trench, and the pool's water wells up over it behind the
  sinking, meeting its banks in a line of foam, with ripples running out; when it drains the water sinks away level
  into its muddy bed, the ground comes back up from the shaman's end, and a wet patch dries where it was. Trees a spell grows shoot up out of the ground thin, with a bud
  of leaves on the tip that swells into the crown, a grove's trees one after another away from its mages, leaves
  blowing round them; a forester's sapling grows into its tree the same way without the magic's light, and so do
  the trees that spring up round the wildwood queen and where a treant falls. With fog of war the ground moves
  only where you see: elsewhere the land stays as you last saw it, and the light, dust and sound are held back
  like any shot's.

## Elemental combos

`src/Sim/Units/CombatSystem.Elements.cs` (tests in `ElementTests`): spells, weapons and the ground react with each other,
so one can be set up with another. All the numbers are first guesses for playtesting.

- **Lightning through water** (`CombatSystem.Conduct`): the mages' blasts are charged with lightning (`"lightning"` in
  `data/units.json`: the mage, the battle mage and the Archmage). A blast that lands on a unit with its feet in water
  (wading a ford, a flooded pool, a shallow river) runs through the water to every other enemy of the mage's standing in
  water within 5 columns (and a level), at 60% of the hit as a splash (shields do not stop it), and jolts them all and
  the struck for a second: they neither walk nor strike. Heroes, machines and ships are not jolted.
- **A storm's bolt in the water** (`CombatSystem.StrikeWater`, called by [Lightning](#lightning)): a bolt that strikes
  water, or a unit standing in it, runs through the water to everyone standing in it within 6 columns, whoever they
  are: 20 damage each by no one, and a jolt.
- **Frozen in the ice** (`SpellSystem.FreezeWaders`, `CombatSystem.Freeze`): an [ice bridge](#terrain-magic) frozen
  over shallow water where units wade (their feet in the block that freezes) lifts them onto the ice; the caster's
  enemies are frozen fast in it for 6 seconds (`UnitStore.Frozen`): they neither walk nor strike nor heal, as if
  asleep, but stay awake. Heroes, machines, ships and illusions are never frozen. One goes free when the time is up
  or the ice under it is gone. Its unit panel says "frozen fast in the ice".
- **Shattered** (`CombatSystem.Shatter`): a heavy blow (any crushing hit, a mage's blast on the one it strikes too, or any
  blow of heavy infantry such as knights) that lands on a frozen unit shatters the ice round it: it deals twice as much,
  and the unit is free.
- **Melted** (`SpellSystem.MeltAround`): fire that lands within 2 columns of an ice bridge's ice (a siege engineer's fire
  pot, a powder keg going up) melts it there at once, back into water, so whoever stands on it falls in (into deep
  water: drowned), and the frozen there go free. A wave crossing on ice can be dropped into the river.
- **Looking for them**: battle sense (see [Combat](#combat)) counts an enemy a soldier can set off a combo on as
  nearer (40% of the distance): a mage's lightning on an enemy in the water, a heavy blow on a frozen one, a fire pot on
  one standing on ice (`CombatSystem.Combo`). The computer players' fighting from Normal up goes for such an enemy as
  for one it is strong against.
- **Auto-cast** (see [Automation](#automation)): mages on auto-cast already in range freeze an ice bridge from bank to bank
  over the water where it freezes at least 2 enemy fighters fast (`AutomationSystem.AutoFreeze`, `SpellSystem.BestFreeze`),
  before they look at a chasm or an earth wall.
- **Computer players** (`src/Sim/AI/AiPlayer.IceTraps.cs`), from Normal up, in the fighting: their ready mages freeze the
  water under the rival soldiers wading near them, if it freezes at least 2 (`IceTraps`, `IceTrapLeast`).
- **In the game** (`game/scripts/CombatRenderer.Reactions.cs`): a jagged, flickering blue-white arc runs low over the
  water from the struck to each one jolted, a ring of light opening on the water under them; frost bursts up round a
  wader as it freezes; the frozen stand in a crust of pale blue ice to the knees that glints; a shattering blow throws
  a white flare and a spray of tumbling ice chunks; fire on the ice hisses up in steam. Test and scripted runs:
  `untilcombo KIND [N]` in `InputScript.cs`; `conducted`, `frozen_fast`, `frozen_now`, `shattered`, `melted`,
  `combo_effects`, `iced_drawn` in `print`; `scripts/ui-combo-screenshots.sh`.
- The combos are counted in the state hash, and the frozen with the units, so replays react the same.

## Fog of war

`src/Sim/VisionSystem.cs`: with fog of war on, each player sees only what is within sight of their
units (each unit type's sight in `data/units.json`, counted from the column it stands on) and their
buildings (a building's `sight` in `data/buildings.json`, in columns beyond its footprint: 10 for a
town hall, 6 for the others).

**Sight cone (issue #305).** A unit sees further ahead than around it: once it has looked some way, it sees
150% of its sight in a cone 60° either side of the way it looks, and only three quarters of its sight (at least 2 columns)
all round, so it is not blind behind (`VisionSystem.Cone.cs`). It looks towards its target, or the way its
shield wall faces; else the way it moved; else, standing in a formation, the way the formation faces; else the
way it last looked (`UnitStore.LookX`/`LookZ`, part of the state hash). A unit that has never looked any way
(fresh from the barracks, never moved) sees its plain sight all round, and so does a blinded one. Buildings,
towns' scouts and a crystal lens's gaze keep round sight. The cone is only what the player sees under fog of
war: whom a unit picks to fight still goes by its plain sight all round. Every 4 ticks, the same on every machine, each column is worked out for
each player as never seen, seen before, or in sight now. How much each player has seen is part of the
state hash. With fog of war off, every player sees everything.

**Trees screen sight (issue #314).** Woods and forests hide what is in and behind them, as a grown orchard
does: along each line of sight a unit or building sees only 2 columns of trees (`VisionSystem.ScreenDepth`)
and nothing beyond, the trees along a line adding up, so a thin wood hides what is far behind it too
(`VisionSystem.Forest.cs`). A column counts as trees when its top block is a tree's (a trunk or a crown of
leaves, needles or caps) reaching the viewer's eyes (one over the level it stands on); a unit on a hill or a
building taller than the trees looks down over them and sees in. Felled or burnt trees stop screening at the
next look. A town's scouts and a crystal lens's gaze are not screened.

In the game (`game/scripts/FogOfWar.cs`), ground you have never seen is black. Ground you have seen but
cannot see now is dimmed and greyed, and shows the land and buildings as they were when you last saw
them (`src/Sim/WorldMemory.cs`): a change out of your sight shows once you see that column again.
Other players' units, their health bars and their shots show only where you can see, and buildings and
towns can only be picked where you have looked. When the match is over, the fog lifts.

**Underground.** A unit with natural ground over its head (rock, earth or rubble somewhere above it in its
column: in a tunnel, a pit roofed over, or a cave; not a building, a bridge, ice or a tree) is underground
(`VisionSystem.Covered`, worked out at each look for every player's unit, not the wild monsters). Another
player sees a unit underground only where they *hear* it, whether or not the column is in their sight
(`VisionSystem.Hears`, `SeesUnit`): within 2 columns of one of their units (`HearClose`: someone standing right
over the digging), within the sight of one of their own units that is underground too (in the same tunnels or
caves), or within a finished **listening post**'s hearing. So sappers tunnel under a wall unseen, the town guard
and computer players do not see them coming, and the way to watch for them is a listening post by the wall
(computer players build them: see Listening posts under Computer players). Clan Kage's buildings are hidden too until
a rival comes close to them (see Hidden villages under [Clan Kage](#clan-kage)).
The listening post (`listening_post` in `data/buildings.json`, kind `listening_post`) is a small 2 by 2 hut for
20 wood and 10 stone, with no tech needed; it sees only 3 columns round it but hears units underground 20
columns beyond its walls (`hearing`). A post still being built hears nothing. What is heard is worked out with
the rest of the fog every 4 ticks and is not history, so it is not part of the state hash.

The start screen has a Fog of war switch, on unless switched off (or started with `--fog=off`). A match
started from the command line has fog of war only with `--fog`. With day, night and weather, sight is
shortened in the dark and in bad weather, except into the light (see [Day, night and weather](#day-night-and-weather)). It is recorded in the command log (a
`fog 1` line), so a replay plays back with it. Computer players from Easy up go by it (see
[Winning and computer players](#winning-and-computer-players)); the Classic one sees everything.

## Day, night and weather

`src/Sim/Conditions.cs`: with day, night and weather on (`Simulation.DayNight`), the time of day and the
weather are game rules that change how far units see, how well they shoot, how fast they march and how
fast fields grow. All the numbers are
starting guesses to be tuned in playtests.

- **Clock.** A day lasts 20 minutes of game time and a match starts at 8:00 (or at the hour set with
  `--time-of-day`). Dawn is 5:00 to 6:30, dusk 19:30 to 21:00, night in between.
- **Weather** rolls in and out: clear, cloudy, rain, storm, a morning fog, or a gale. A spell lasts one to five
  hours of the day (a gale at most three), and when one begins the next is already decided, so the sky (and the HUD's tooltip)
  shows it coming. What comes next leans on what there is: a clear sky clouds over before it rains, rain
  can build to a storm, a storm dies down to rain, and fog only rolls in during the early morning and
  burns off by 11:00. A gale can blow up out of any weather but fog (about one spell in fourteen) and blows
  itself out to clear, cloudy or rainy weather. The first three hours are clear. The rolls use the simulation's own random stream,
  stirred by how many units and buildings there are, so no two matches get the same weather, but every
  machine and every replay does. The weather is part of the state hash.
- **Sight** (units and buildings under fog of war, and how far soldiers look for enemies): dusk and dawn
  85%, night 60%; rain 85%, storm 70%, fog 60%; these multiply, and in the swamp's mist (at night and
  until 9:00) a unit sees a quarter less again; never below 40%.
- **Light beats darkness.** From dusk to dawn, ground near a light is lit: lanterns on town halls (4
  columns beyond the walls) and on houses, storehouses, barracks and smelters (3), torches (7),
  campfires (9) and lava (3). What stands on lit ground is seen from as far as by day (the weather still
  counts) and shot at as by day. A storm puts out the open flames of torches and campfires until it
  passes; lanterns are sheltered. A building's light is `light` in `data/buildings.json`.
- **Aim.** A ranged shot at a unit lands every time on a clear day. At night it misses 20% more often
  (dusk and dawn 10%) unless the target is lit; rain adds 10%, a storm 25%, fog 15%; at least half of
  shots always land. A miss lands beside the target. Melee blows and shots at buildings always land.
  Whether a shot lands is a hash of the tick, the shooter and the seed.
- **Wet ground.** Rain soaks the ground (a quarter of the way to soaked through in an hour) and a storm
  soaks it faster (40% an hour); clear skies dry it (12% an hour), cloudy ones slowly (6%), and fog barely
  (2%). From 30% wet, soft ground (grass, soil, swamp mud and gloom moss) turns to mud: units walking on it
  off the roads lose up to 30% of their pace, the wetter the slower, and carts, catapults and rams up to
  50%. Roads, stone, planks and sand keep their pace, so a road is worth more in a wet spell. Wet fields
  grow more: farm work goes up to 25% faster, the wetter the faster. In a storm, felling a tree takes 25%
  longer. The ground stays muddy for hours after the rain has passed. Its wetness is part of the state hash.
- **Gales** (`Conditions.Wind`, `Units/CombatSystem.Wind.cs`; tests in `GaleTests`). A gale blows from one of
  eight quarters (north, north-east and so on round the compass), decided when it is forecast. A ranged shot at a
  unit with the wind behind it (within 45 degrees of where the wind blows to) strikes 25% harder; one into the wind
  (within 45 degrees of where it blows from) misses 25% more often (at least half still land); one across it is
  as on a calm day. Shots at buildings are not blown about. A fire spreads two and a half times as readily to
  the tree downwind of it and less than half as readily upwind, so a forest fire in a gale runs with the wind. A
  gale blows out torches and campfires as a storm does, blows the swamp's mist away, leaves the air clear (sight
  as on a clear day) and dries the ground fast (a quarter of the way an hour). So archers upwind of the enemy
  have the better of an exchange of shots, and a side with the wind in its face does better to close in hand to
  hand or wait for the gale to pass.
- **Battle sense in a gale**: a player's archers (and anything else that shoots) picking a target on their own
  weigh the wind: an enemy they would shoot with the wind counts as nearer (60% of its distance squared), one they
  would shoot into it as further (160%), so they turn on the enemy their shots ride the wind to.
- **Warnings.** An hour of the day (50 seconds) before a storm, a gale or a fog comes, every player gets an
  alert that says what is coming, from where for a gale, and what it does: time to pull the archers round to the
  upwind side, put up a lightning rod or lay an ambush in the fog. Weather that is no threat (clear, cloudy, rain)
  is not warned of.
- **Computer players** from Normal up hold a new wave at home while it rains on muddy ground (65% wet and
  more), unless the wave is twice as strong as the enemy army they know of, and for no more than three
  hours of the day at a time; a wave already out keeps going. In a gale, a wave that is at least half shooters
  waits at home while the wind would blow in its face on the march (from where it would attack toward where it
  stands, within 45 degrees), unless it is twice as strong, for no more than two hours of the day; a wave of
  soldiers that fight hand to hand goes, and so does one with the wind at its back (`AiPlayer.Weather.cs`). The
  Classic player marches whatever the weather.
- **Torches and campfires** (`kind: light`) are cheap buildings: a 1-block post of planks two high, or a
  ring of stone one high, that workers build like any other.
- **Lava** lies in a few pools up in the hills, well away from the starts. Nothing stands on it or digs
  through it, and it lights the ground around it at night.

The start screen has a Day, night and weather switch, on unless switched off (or started with
`--daynight=off`); a match from the command line has them only with `--daynight` or `--time-of-day`. They
are recorded in the command log (`daynight 1`, and `daystart M` for a start at another minute of the
day), so a replay plays back with them. With them off it is always a clear day and nothing changes.

In the game (`game/scripts/DayCycle.cs`, `WorldLighting.cs`, `Ambience.cs`) the light, the sky and the
weather follow the rules' clock and weather; see [Controls and HUD](playing.md) for how it looks.

Overhead (`game/scripts/Atmosphere.cs`, a look only, no rule): low-poly clouds drift with the wind high over the
land, a few on a clear day, more under cloud, the whole sky in rain, and their shadows slide over the ground,
buildings and units below (cast from a picture of the clouds over the whole screen, from the sun's direction).
In a gale the trees bend hard, the clouds, smoke and leaves race toward where it blows, and pale streaks of wind
skim low over the land the same way (`Ambience.cs`, `GustCode`); the HUD's clock shows where it blows from (Gale
from NW). Test mode's weather buttons have a Gale, and `--weather=gale --wind=N` (0 north, clockwise to 7
north-west) starts a match in one. Mist rolls through the low ground in banks, at dawn (gathering before sunrise, gone by 9:30), thick in fog and a
little in the rain, never over ground not yet seen. Flocks of birds wheel overhead by day (bats at night), none
in rain or fog, and leaves blow past on the wind, a flurry in a storm. `scripts/ui-weather-screenshots.sh`.
The leaves are lit as the land is, by the sun, the moon and the lamps, so by night they are dim flecks and not
bright ones. The mist is measured down to the sea's surface and no further (not down to the bed, which made a
grey slab of the sea), and far off its banks even out into one soft haze.

## Landfall

`src/Sim/World/LandfallSystem.cs` (`LandfallTests`; issue #392): the design doc's first phase, Landfall ("factions land
on separate coasts, build a first camp, scout inland"), as a start rule. Off unless the start screen's **Landfall:
arrive by ship** box is ticked (or `--landfall`); off, every side starts as it always has, town hall up and its people
beside it. It is set before the match starts (`Simulation.Landfall`), counts in the state hash and is kept in replays and
saved games ("landfall 1" in the log), and the host's choice holds for every PC of a network match.

- **Ships**: every side that comes by sea starts with its starting units aboard its own ships (10 to a ship, so 3 ships
  for the usual 24), out on open water off its coast: the water nearest its start that ships can reach at least 300
  columns of (`LandfallSystem.OpenWater`; no pond), within 96 columns (`SeaSearch`), and of that the water within 40
  columns' sail (`SailIn`) furthest from the start, a few columns apart. The ships sail in on their own, beach at the
  shore nearest the start and put everyone ashore, on the default map about 8 seconds in. The ships stay the side's
  own afterwards. Nobody aboard can be given orders until they are ashore.
- **The camp**: the side's first town hall is a building site at its start, free (nothing to pay or carry out to
  it), holding the starting goods, which can be spent once it is finished. The workers who come ashore set to building
  it as they land; the soldiers walk up to the spots they would have stood on at the usual start. Four workers put it up
  in about 30 seconds of work after the walk up from the beach. An automated start (see
  [Automation](#automation)) puts the governor in the camp, which takes over once it is up.
- **Staying in**: until the camp is finished, a side whose camp site still stands is in the match; destroy it before it
  is finished, and with no other town hall the side is out, as for a lost town hall (see `MatchSystem`).
- **Natives**: Clan Kage are natives of the continent (`"native": true` in `data/factions.json`, `FactionDef.Native`)
  and start as usual, town hall up and their people on land: the head start the design doc gives the one faction that
  does not land by ship.
- **No sea**: a start with no such water near it (a handmade map with its starts inland, say) has its people stand by the
  camp as at the usual start; the camp still has to be built.
- **Computer players** play it at every level: their workers come ashore, build the camp and the town grows from it.

## Survival

`src/Sim/World/SurvivalSystem.cs` (`SurvivalTests`): a match setting for one player, holding a town against growing
waves of the wild until it falls. Off unless the start screen's **Survival: hold out against the horde** box is ticked
(or `--survival`). It is set before the match starts (`Simulation.Survival`, the player holding out, -1 off), counts in
the state hash and is kept in replays and saved games ("survival P" in the log). It is not offered for network matches.

- **Alone**: only the survivor's start gets a town hall and units; the other starts stay empty, and there are no
  computer rivals. The lairs, herds, city-states and the rest of the map are as usual, but for the warlord: there is no
  war camp in Survival, since the waves are the hunters there (his first hunt fell on the one player during the first
  boss wave).
- **The waves** are `data/waves.json` (`WaveDef`), in order: wolves, boar, gnoll raiders, bandits, then a cave wyrm (a
  boss wave), crawlers and spiders, the walking dead, pirates, shade stalkers and werewolves, then a stone giant (a boss,
  armoured against everything but crushing blows), with harpies and hornets before the dead and a warlord's marauders
  before the shade stalkers. After the last, the waves marked `"repeat"` (blighted beasts, a raiders' warband, things of the night, the swarm,
  blight horrors and the hydra, a boss) come round again, each round twice as many of every kind as the last (at most 60 of a kind), so
  the horde outgrows any town in the end. The repeats are hardened too, once in their first round and once more every
  round after (`HardenedOf`): each hardening strikes 40% harder and takes 15% less (at most 70% less, twists and all),
  so the horde keeps growing in strength once its numbers stop. The wave button names it ("Hardened x2").
- **Warning**: wave 1 comes 3 minutes in; 40 seconds before each wave (twice that with Long horns, half with a close twist) the player is told its name, what is in it and where
  from: one of the eight bearings round the town hall, a spot about 70 columns out (a third of a small map's width) that
  can be walked to from the hall, picked by the map's seed and never the last wave's bearing when another will do. A hall
  nothing can walk to gets no wave that time.
- **The attack**: the wave's monsters (wild, so the Orcs beat and can tame them, and bounties are paid) come out of the
  wild there and make for the survivor's town hall nearest them, fighting what they meet, and batter it from 10 columns
  out; with it down, the next of the player's buildings.
- **Quiet**: a wave is beaten when the last of it is killed or beaten. Its goods (`"reward"`) go into the town hall, and
  with no other wave out the next comes 75 seconds later (2 minutes after a boss wave). A wave not beaten in 4 minutes
  does not hold the next back; with 120 monsters of the waves out the next waits until fewer are.
- **Score**: each monster of the waves killed or beaten scores a tenth of its most hit points (at least 1), each wave
  beaten 100 times its number, a boss wave 500 more.
- **Boons** (`data/survivalboons.json`, `SurvivalBoonDef`, `SurvivalSystem.Boons.cs`): once a wave is beaten, three
  boons are dealt (every wave up to the tenth, every second wave after: `DealsAfter`) and the survivor picks one for the
  rest of the run on the cards under the top bar (`PickBoonCommand`, "boon P N" in the log; the next deal waits until it
  is picked). A boss wave beaten deals three rare boons in place of any not picked. Each boon changes how the run plays
  rather than adding a few percent, and they combine:
  - *Head money* (King's ransom, rare: three times): every monster of the waves killed pays a fifth of its score in gold.
  - *Blasting powder* (Black powder, rare): the waves' monsters burst as they fall, hurting the others round them (at
    most 50 however many are held, less the wave's ironhide and hardening), so a packed horde goes up in chains.
  - *Gravecaller* (Legion of bone, rare): every fourth (second) monster of the waves killed rises where it fell as one of
    the survivor's skeletons, at most 12 (20) at once.
  - *Beast binder* (Great binding, rare): two (five) of each wave's strongest kind but a boss come out of the wild on the
    survivor's side and fight their own pack, slinking back into the wild once the waves are beaten.
  - *Call to arms*: as each wave comes, three of the faction's own spearmen (one more every tenth wave) join at the town
    hall; they go home once the waves are beaten.
  - *Stone ward*: the survivor's buildings take 30% less from the wild (at most 50% less).
  - *Blood oath*: the survivor's units heal 15% of what they deal to the waves.
  - *Headsman* (Executioner, rare): the survivor's blows finish off any monster of the waves (not a boss) at 15% (a
    quarter) of its hit points or less.
  - *Gilded horde*: a gamble, every wave after half as big again for two and a half times the goods and score.
  - *Hearth fires* (taken once): every unit of the survivor's healed whole, bleeding stopped, when a wave is beaten.
  - *Long horns*: every warning twice as early and every quiet 60% longer.
  - *Storm caller* (rare, taken once): while a wave is out, lightning strikes its biggest monster every 10 seconds,
    hurting everything of the waves round it (less their ironhide and hardening).
  A boon is dealt until it is held twice; boons of a kind add up (headsman and blood oath to a limit). Every boon held
  makes every wave after 6% bigger, so the horde grows with the survivor's strength.
- **Twists** (`data/wavetwists.json`, `WaveTwistDef`, `SurvivalSystem.TwistsOf`): from wave 3 every wave but a boss's
  comes with a twist (two from wave 16), named in the warning and on the wave button, picked by the seed from those its
  number has reached and never one the last wave had: *pincer* (split between two bearings at once), *close* (half as far
  out with half the warning), *ironhide* (40% less from every blow), *frenzied* (striking 40% harder), *teeming* (twice
  its smallest kind), *laden* (twice the goods), or the newer enemies joining it: harpies, a warlord's marauders, a
  necromancer and his dead, skinchangers, rockmaws, a blight horror.
- **Best runs** are kept by the game (`SurvivalRecord`, `game/scripts/SurvivalBook.cs`, user://survival.cfg): the ten
  best by waves beaten then score, with the faction and boons; the end panel says where a run placed and the start
  screen's Survival box lists them.
- **The end**: the match ends, won by nobody, once the survivor has no finished town hall left (a Landfall camp still
  being built keeps them in) or surrenders; the end panel says how far they got and the score.
- All numbers are first guesses for playtesting.

## Conquest

`src/Sim/World/ConquestRun.cs`, `src/Sim/World/ConquestSystem.cs` (`ConquestTests`), regions in `data/conquest.json`
(`ConquestRegionDef`), rewards in `data/boons.json` (`BoonDef`), twists in `data/twists.json` (`ConquestTwistDef`): a
short run of linked battles across the map of the Sundered Realm, played from the start screen's **Conquest** button with
one faction for the whole run.

- **How hard** (`ConquestDifficulty`, picked with the faction): **Squire** starts with 5 banners, every rival a level
  easier (Easy at the least) and the realm rallying at half; **Captain** with 3 banners and the regions' own levels;
  **Warlord** with 2 banners, every rival a level harder (Hard at the most) and the realm rallying half as much again.
- **The map.** Seven regions, each a match against the rivals who hold it (one or two computer players at their own
  level and leader), on its own land (`ConquestRun.BattleSeed`: from the run's seed and the region, the same each
  time it is fought) with its twist: fog and night (Mistfen), a walled, well-stocked foe (Ironcrag Pass, `rivalGoods`),
  the ancient sites to hold (the Old Crown Lands, dominion), the Awakening (Heartscar Hollow), two rivals each against
  all (the Burning Steppe), and the last battle against Korrak Ashmane, Hard (the Ashen Throne). A region can be
  attacked if it is a start or borders one taken (links are read both ways). Taking the final region wins the conquest.
- **The realm is dealt afresh** for every conquest from its seed (`ConquestRun.Deal`): the people holding each region
  are drawn from the playable factions but the conqueror's, none twice in one region (`RivalsOf`; their levels and
  leaders stay the region's), and every region but the starts and the final one gets one of the twists, none twice
  (`TwistOf`): a veteran garrison (their soldiers start Veterans), dug in (more stone, wood and gold), the long night
  (fog, day and night), restless skies (world events), a second warband (5 spearmen and 3 archers more each), a
  champion (a level stronger, but four rewards to pick from), rich land (250 gold and 150 iron for you), a rallying cry
  (a banner back when taken) or blighted earth (the Awakening).
- **A battle** (`Simulation.ConquestBattle`, set before the first tick; "conquest BATTLE" in the command log, so replays
  and saved games start it the same way, with its twist and rally) is played as player 0 in the west, and won as any
  match is: every rival out, or the ancient sites held. On the first tick `ConquestSystem` gives the honour guard (with
  their relics) and every boon picked so far beside the town hall, and the twist's goods; each rival gets the region's
  `rivalGoods`, the twist's goods, soldiers and valour, and 40 each of food, wood, stone and gold for every region
  already taken (`RallyGoods`, by the difficulty's percent: the realm rallies against the conqueror).
- **Rewards.** Taking a region (not the last) offers three boons (four for a champion's), drawn by the run's seed from
  those not used up, and the next attack waits until one is picked (`ConquestRun.Choose`). A boon gives goods, units
  (base units, the faction's own in their place, some at a veteran rank) at the start of every battle after, or a banner
  back once (at most 5). `once` boons are offered no more after they are picked.
- **The honour guard** (`ConquestSystem.Survivors`): after a battle won, every hero of the player's still alive and up to 6
  of their other soldiers with the most valour (more than none; oldest first on a tie) carry over to the next battle
  with their valour, experience, renown, hero skills and the relics they bear. A battle lost leaves the guard as it was.
- **Banners.** Each battle lost costs one; with none left the conquest is lost.
- **The chronicle.** Every conquest won or lost is written down (`ConquestRun.Record`, `ConquestRecord`): the faction,
  how hard, regions taken, battles, banners left and the heroes and veterans who lived to the end. The latest 20 are
  shown under the faction pick, with a crown on each faction for the times it took the realm.
- Kept between sessions in `user://conquest.cfg` with the chronicle (`ConquestRun.Save`/`Load`; game: `ConquestBook.cs`);
  a conquest saved before the realm was dealt goes on as it began (the regions' own rivals, no twists, Captain). A
  scripted run starts with none and saves nothing. Game: `ConquestPanel.cs` (the map, each region's twist as a badge;
  it opens again on coming back from a conquest battle), `MatchSetup.ForConquest`, `Main.cs` (`EndMatch`). Scripted
  input: `surrender rivals`, `lookconquest`; `conquest_*` in `print`; `scripts/ui-conquest-screenshots.sh`. Headless:
  the match runner's `--conquest` plays a whole conquest with a computer player standing in for the conqueror.

## Story missions

`src/Sim/World/CampaignSystem.cs` (`CampaignTests`), missions in `data/missions.json` (`MissionDef`): a campaign of story
missions, each a match set up for one objective after another, played from the start screen's **Campaign** button (or
`--mission=ID`). A mission is set before the match starts (`Simulation.Mission`), sets the factions (the player is
player 0 at the west start, any rival player 1) and the match settings it names (fog, day and night, Landfall, the
Awakening), counts in the state hash and is kept in replays and saved games ("mission ID" in the log). It cannot be
played with Survival, and is not offered for network matches.

- **Setup**: with no rival only the player's start gets a town hall and units. On the first tick the mission's units
  (its hero first, named by the mission) stand in rows north of the start, and its goods go into the town hall (or the
  Landfall camp).
- **Stages**, one at a time, each with its own text, story lines (speaker and words, shown in the panel) and goods
  (`"reward"`) put in the town hall when it is done: **build** a count of a building (finished); **army**, a count of
  fighting units; **defeat** every force of the stage; **reach**, the hero within a radius of a spot (a bearing and
  distance from the start, or the start itself, `"home"`); **hold** for a number of seconds; **raze_camp**, the warlord's
  war camp knocked down; **slay_warlord**; **conquer**, the rival beaten as in a usual match. A stage may have a time
  limit.
- **Forces**: wild monsters (so the Orcs can beat and tame them, and bounties are paid) coming out of the wild at a spot
  a bearing and distance from the start that can be walked to, a delay after the stage starts; or lying in wait at a
  share of the way to a reach stage's spot (`"along"`), coming out when the hero is within `"trigger"` columns. A force
  goes for the town hall (battering it from 10 columns out, as a Survival wave does) or for the hero, turning after them
  as they move. An alert says each one is coming, from where, and how many.
- **Where a spot lands** (a stage's place or a force's, `CampaignSystem.FindSpot`): the nearest dry, open column that can
  be walked to from the start, within 16 columns of the point that far out on the bearing. With none there (the coast, a
  lake, a cliff or the map's edge in the way), the point as far out on a bearing beside it, one eighth round either way
  (clockwise first; a bearing beside it that runs off the map is passed over); only with none on those either does it
  look nearer in, three quarters as far each time. So a far place stays far: The Grave-shroud's drowned chapel, south of
  a west start, comes out south-east where the fen is cut off rather than 80 columns out.
- **Won** when the last stage is done (the match ends with the player the winner); **lost** when the player's town has
  no finished town hall (a Landfall camp still being built keeps them in), when a hero the mission keeps (`"keepHero"`)
  falls, when a stage's time runs out, or on surrender.
- **The Ashmane War** (Settlers): *Ashes on the Shore* (a landfall, a camp and a barracks raised, then the coast's bandits
  beaten off), *The Long Road* (the marshal to an old waystone and back, past bandits lying in wait by the road, with
  wolves on the way home; he must live), *The Greywater Ford* (holding a ford for five and a half minutes against three
  waves of beasts, then a stone giant and its crawlers, a boss fight), *The Warlord's Due* (the warlord's war camp
  razed, then the warlord himself slain; he waits at his camp with his whole warband of 15 from the start, `"warband"`
  in the data, where on a usual map he has only 3 by him and the starting army walked over him in a minute) and *Firstblood* (Korrak Ashmane's raiders beaten off, then his Orc town taken,
  a Normal computer rival).
- **Campaigns** (`"campaign"` on each mission, its first's `"campaignStory"` saying what it is about; `MissionDef.Campaign`,
  `Previous`, `Next`, `Part`): missions of one campaign are played in the order written. The Campaign list has a tab for
  each.
- **More goals** (`HollowCrownTests`): **souls**, a count of souls gathered during the stage (from the dying and the town
  halls, spent or not: `PlayerEconomy.SoulsGathered`); **army** with a `"unit"`, only units of that type count (one lich);
  **relic**, the hero bears the relic named (a `"bearing"` and `"distance"` say where its keeper is, for the stage's
  place); **vault**, the sealed vault nearest the start searched by the player, made known to them as the stage starts
  (the alert and the panel's Look show it with the height slice cut over it; no vault on the map, nothing to do);
  **cities**, a count of city-states' towns held at once (every town if the map has fewer). Forces may lie in wait
  `"along"` the way to any stage's place (reach, relic, vault).
- **Story said as it goes**: a stage's line with `"at"` is said that many seconds in, and a force's `"lines"` as it comes
  (each with an alert, `GameEventKind.MissionLine`: line 1000 × (force + 1) + its line for a force's,
  `CampaignSystem.LineOf`); the panel shows the last four said (`CampaignSystem.Story`).
- **Given at the start** besides units and goods: `"techs"`, known with every tech they need first; and `"event"`, a
  world event (`data/events.json`) announced `"at"` seconds in, though world events are otherwise off in a mission.
- **The Hollow Crown** (Gravebound): under the barrows the bell tolls and the dead wake to crown the Hollow King, whom
  the first Brightspear queen buried three hundred years ago; Morvaine the Unburied, Sexton Pell (the one living thrall)
  and the King tell it, Hask Greyhand and Ysolde Brightspear stand against them. *The Bell Beneath* (40 souls gathered
  from grave-robbers and wolves, then the lich raised: an ossuary, Basic magic, Soul-mending, a crypt and 120 souls,
  with bounty-men and robbers coming), *The Grave-shroud* (the King, who must live, and a warband south past carrion wolves to
  the gibbet crossroads; 60 souls reaped there from wolves, bog horrors and fen spiders sent at the King, and the barrow's
  old graves; on far down the fen, 260 columns from the start, past two ambushes of Hask's dead to the drowned chapel;
  Hask himself and his dead slain, with the chapel's flooded crypt breaking open after, his Grave-shroud taken up by the
  King; home past bounty-riders ahead and Hask's last dead behind; Soul-mending given, the only mending out there), *The Sealed Deep* (down into the deep caves to the
  nearest sealed vault, its sentinels beaten and it searched while crawlers and spiders come up at the barrow left
  behind; then the barrow held 3½ minutes against crawlers and a cave wyrm), *Red Moon over the Free Towns* (a blood
  moon announced 45 seconds in; a city-state's town taken with werewolves coming at the barrow, then two held at once,
  then the queen's hired marauders broken as they come at the barrow) and *The Hollow Crown* (the Necropolis raised in the deep caves, the Black Crown and its
  goods given, against Ysolde Brightspear as a Hard computer rival; then kept standing five minutes, the match won by
  ascendancy, or her town brought down; a great starfall announced 7 minutes in). Each opens with a goal of its own.
- A mission whose hero must come home alive (`"keepHero"`) and that is not about the warlord has no warlord's camp on
  its map (`MonsterSystem.HerosJourney`): a small warband marching blind to a chapel or a vault cannot beat his camp.
- Missions won are kept per computer (`user://campaign.cfg`); each campaign's first is always open, each other once the
  one before it in its campaign is won. Missions earn no achievements.
- All numbers are first guesses for playtesting.

## Intro film

The intro film (issue #757) is not a recording: it is a real match, staged and directed tick by tick in the core
(`src/Sim/Cinematics/IntroFilm.cs`), which the game films (`game/scripts/IntroCinematic.cs`, `Main.Intro.cs`). So it
always shows the game as it is now, and nothing in it is drawn that the rules did not do.

- **The stage.** Seed 7, a 384 map with seven sides, test mode, no fog, day and night and the Awakening on, the
  Landfall start on so that the Settlers' camp keeps them in the match. The Settlers (player 0) come by ship to a camp
  at their start (`LandfallSystem.PlaceCamp`/`Arrive`). The Orcs, Elves, Dwarves, Deepfolk, Fey and Gravebound
  (players 1 to 6) each have a town hall, up to 13 buildings round it (`Grow`), their soldiers in ranks south of it
  (`Muster`, `Courts`) and a few who walk past the ranks in their scene (`Parades`: the war mammoth, the elder treant,
  the rune golem, the brood mother, the Erlking, the bone colossus). The trees south of each hall are felled
  (`OpenView`) so the camera sees them, and the woods on the battlefield too. The field is the flattest open ground
  60 to 120 columns from the Settlers' start with no old ruin on it (`PickField`, `Roughness`).
- **The scenes** (`IntroFilm.Shots`: each with its length, the hour it is lit by and its weather, set by test-mode
  commands as it starts): Landfall (10.5 s, dawn), the six peoples (5.2 s for the Orcs, 3.4 s each after, from
  morning round to night), Town (7 s), March (6 s), Battle (15 s, late afternoon), Dark (8.5 s, a foggy night) and
  Title (6.5 s): 1,514 ticks, just under 76 seconds.
- **The direction** (`IntroFilm.Direct`, run before every tick by `ReplayPlayback`'s director). While the peoples are
  shown the camp is finished and grown into a town of about 20 buildings with 14 more workers, all automatic, and the
  two armies are mustered: the Settlers' 48 (knights, spearmen, lancers, longbowmen, battle mages, healers, the iron
  colossus) by the town, the Orcs' 48 (spearmen, giant riders, wolf riders, tuskers, archers, mages, war drummers, the
  warchief, the war mammoth) beyond the field. Each is sent in formation on an attack-move to a line past the field's
  middle, so the lines meet on it. Both sides' grand spells are made ready as the battle starts and worked 4 and 6
  seconds in. A second into the Dark scene the dark power is woken to its last stage (`AwakeningSystem.WakeTo`), and
  six bolts of lightning come down round the Heartscar, setting its trees alight.
- **Deterministic.** The film's match is a `Simulation` like any other: played twice it ends on the same state hash.
  It is not a saved replay, so changing the game's data cannot break it.

`IntroFilmTests` checks the scenes follow one another without a gap, that the film plays to its end twice the same,
the landing and the town, each people's hall and ranks, that the armies arrive whole, fight and both lose soldiers
without either being wiped out, that a grand spell is worked, and that the dark power sleeps until its scene.

In the game the film plays through the replay path (`Main.BeginIntro`: `IntroFilm.Playback()` watched as a replay
is), with the HUD, unit badges, hit point bars, combo words and site ghosts hidden. `IntroCinematic` drives the
camera (a move per scene: `MoveOf`), dips to black at each cut, shows the story's lines and each people's name, slows
the match as the lines meet and as the meteors land (`SlowNow`), holds the music up by scene (`Sounds.MusicFloor`)
and shows the title last. It plays on the first plain launch (`GameSettings.IntroSeen`, kept in user://settings.cfg),
from the start screen's Intro button (`start_intro`), at every start with the Options panel's switch
(`options_intro`, `GameSettings.IntroAlways`), and with `--intro`. `scripts/ui-intro-screenshots.sh` takes a picture
of every scene and checks the film ends on the start screen, plays again from the button and is skipped by Esc.

## Start screen, match end and replays

Started without command-line options (or with `--menu`), the game opens on the start screen
(`game/scripts/StartScreen.cs`). Generated maps have two starts, player 0's in the west and player 1's in the east.
Under **Play as** you pick your faction, and under **Against** the other side's: any faction for either, so the
Orcs can play the Orcs (a mirror match). Your faction puts you at its usual start, the Settlers in the west and
the Orcs in the east (the Deepfolk keep the start you had) (picking the faction the other side has gives it yours; pick it again under Against for a
mirror match). Every faction rule follows the faction, not the player: whoever plays the Settlers earns experience
and evolves, whoever plays the Orcs tames monsters, and a computer player plays its faction's way. The choice is
made before the match (`Simulation.SetFaction`, before the first tick; without one, players have the factions in
data order: `Simulation.FactionOf`), counts in the state hash and is kept in the replay ("faction P id" lines; see
`CommandLog`). With options, `--factions=orcs,orcs` sets each player's faction in player order, and the match runner
takes the same option with `--ai` (`FactionChoiceTests`). **Add rival** under Against adds another computer rival,
up to six (issue #342), for a free-for-all on a map with a start for every side (see the several-sides rules from
issue #323): the rivals take the starts that are not yours in order, each with its own faction and computer level, and
**Remove** takes one out (at least one stays). From the command line, `--players=N` and `--ai-levels=hard,easy,...` do
the same. The world seed comes up at random (New seed draws another), and the computer
opponent is on unless switched off, which leaves the other side standing idle. So is fog of war (see
[Fog of war](#fog-of-war)), and so is winning by holding the ancient sites (see
[Ancient sites and dominion](#ancient-sites-and-dominion)), and so is starting automated: your workers start
automatic, and so does every worker you train, and your first town hall starts with a governor on Growth (the
**Automatic workers and governor** box; `AutomationSystem.AutomatedStart` gives your own `AutomateAllCommand` and
`GovernCommand` on the first tick, so the replay has them and each turns off like any order; see
[Automation](#automation); `AutomatedStartTests`). Matches from the start screen have no terrain tool. With options, the game starts a match
at once as they say (seed 1234 unless given, the computer only with `--ai`, fog of war only with
`--fog`, dominion only with `--dominion`, starting automated only with `--automation`), as the tests run it.

The Surrender button under the top bar asks first, then gives up the match. When the match is over for
you (you won, lost your last town hall or surrendered), the finale plays (below), then the clock stops and
`MatchEndPanel` shows Victory, Defeat or Draw, how it came about, the match time and the seed, the story of the war
and, on its Statistics tab, the match's statistics (below). Look around hides it (the button under the top bar, now
Results, brings it back), New match goes back to the start screen and Quit leaves.

### The finale and the story of the war

The end of a match is played out (`game/scripts/MatchFinale.cs`, about nine seconds, skipped by any key or click): the
screen closes to cinema bars, the camera swoops down to where the war ended and circles it while the match runs on at
a quarter speed, the result comes up in large letters with what happened under it, then the camera rises over the
winners' soldiers near there, who cheer (arms up and down, a jump now and then; `UnitRenderer.Cheering`, the look
only) while the war's name is shown. Where it ended (`WarStory.Finale`): the last town hall to fall if one fell in the
last 20 seconds (the Survival town the horde took), else the winner's town hall for a win by dominion or ascendancy,
else the town hall of the side that gave up, else the biggest fight of the last minute. The match was decided and its
replay saved before the finale starts, and the extra slow-motion ticks are never saved, so a replay ends where the
match did. In a networked match the clock is everyone's, so the finale plays without slow motion; scripted runs
(`--input`) skip it unless `--finale=on`, and `--finale=off` turns it off.

The end of match panel opens on **The war** (`game/scripts/WarStoryView.cs`), told by `src/Sim/WarStory.cs`
(`WarStory.Tell`, `WarStoryTests`), which only reads the match:

- **Its name**: how long it lasted in words (*The Twelve-Minute War*), *The Great War* once 400 have fallen in its
  battles, *The Long War* past 90 minutes, *The Last Stand of the Settlers* in Survival, and *That No One Won* added
  for a draw.
- **Strength through the war**: a graph of each side's strength at every 30-second sample. Strength
  (`StatSample.Strength`, `StatKind.Strength`) is what the side's soldiers alive cost in goods, all goods together (a
  soldier that cost nothing, such as a tamed monster, half its hit points), and a third of what its finished buildings
  cost. The chapters are marked on it with numbers, and the moment that decided the war with a band of gold.
- **How it went**: at most 7 chapters in the order they happened, weighted last town hall falls first, then other town
  halls falling and sides giving up (in a war of three or more), then the lead changing hands (a new strongest side at
  least 15% stronger than the next; in a team match not between allies) and armies broken (a side of at least 200 strength losing half of it between two
  samples), each with the battle that did it if one ended then, and last the three biggest battles. Battles are each
  side's battle reports (see Battle reports) put together: two reports are one battle if they overlap in time and lie
  within 40 columns; it is named for where it was, at a side's town (within 30 columns of a town hall, standing or
  fallen) or by where it lies on the map (*the battle in the north-west*, *in the heart of the land*); its winner is
  the side whose report says it won, or the winner of the war if it was still being fought when the war ended.
- **Heroes and veterans**: four units, heroes first and then by valour over the war, from the standouts of every battle
  report added up and the living by their valour now (veterans and heroes), with their kills, rank, and whether they
  lived: the winner's side (and allies) first, and of the losers only the one who stood out most.
- **What decided it**: a comeback if the winner was behind after the first part of the war (up to three minutes) and
  came back, naming the battle that turned it; else the battle in the biggest swing of strength toward the winner, if
  the winner's side won it and at least 20 fell there (`MinTurnFallen`; *The battle at the Orcs' town at 14:20 decided
  it: 46 fell there, and the Orcs never matched the Settlers again*, or *the Orcs and their allies* in a team match);
  else that the winner was stronger all along, if they were for more than half the samples. A surrender adds the share
  of the winner's strength the loser gave up with (or that they gave up as strong as the winner); dominion and ascendancy say how it was won; Survival tells the waves held and the hardest fight. In a team
  match the winner's strength is their whole team's.

**Statistics** shows the tables and graphs below.

### Tutorial

The start screen's **Tutorial** button, beside Start match (issue #402), starts a guided first match: your faction
against the first rival's, played by an Easy computer, on a standard generated map from the seed in the box, with fog
of war on and day and night, dominion, the dark power, automated start and test mode off, whatever is ticked. A panel
on the right (`game/scripts/TutorialPanel.cs`) shows one step at a time, what to do and which keys or buttons do it,
the step before it and the one after, and how many are done:

1. Look around: move, turn or zoom the camera.
2. Select your workers.
3. Gather 20 wood.
4. Build a house.
5. Research Farming (any tech started counts: farms need Farming).
6. Train a worker.
7. Build a farm.
8. Build a barracks (each faction's own: the Deepfolk's brood chamber).
9. Train 3 soldiers.
10. Find your rival: see a rival's town hall (without fog of war it is seen from the start).
11. Win a fight: kill 3 enemies.
12. Win the match.

Each step is checked off from the match (`Rts.Sim.Tutorial.TutorialGuide`): it counts only what is more than the
player had when the match started (the starting town hall and soldiers, wood gathered, kills), and the steps go by
building kind and unit role, so they work for every faction. Steps are taken in order, but a later step already done
is passed at once when its turn comes. The first two are about the screen, not the match: the panel tells the guide
when the camera has moved and when one of your workers is selected. **Skip step** passes over a step, **Hide** folds
the panel to its title bar (Show opens it again), and once every step is done it says so and **Close** shuts it. The
guide only reads the match, so it changes nothing that happens: it is no part of the state hash, a replay of a tutorial
match is an ordinary replay, and a saved tutorial match carries on without the panel. `--tutorial` shows the panel in a
match started from the command line (`TutorialTests`, `ui-tutorial-screenshots.sh`).

### Match statistics

`src/Sim/MatchStats.cs` (`Simulation.Stats`, issue #388, `MatchStatsTests`) keeps how each side's match went. Every 30
seconds of match time (`MatchStats.SampleTicks`), from the first tick, and on the tick the match ends, it takes a sample
of every player in the match: workers alive, soldiers alive (every fighting unit, tamed monsters included; caravans,
carts and ships are neither), finished buildings, goods in storage, goods gathered and spent so far, units killed so far
(rivals' and monsters), units lost so far and techs researched. Over the whole match it also counts the units each side
trained, the buildings it finished and the finished buildings it lost (knocked down, burned, fallen in or captured).
Once the match is over it takes no more samples. It only reads the game, so it is not in the state hash, and a replay or
a saved game played back builds the same statistics again.

The end of match panel shows a row per side, in their colour, with units trained, the biggest army (the most soldiers
in any sample), kills, losses, goods gathered and spent, buildings built and lost, and techs, and under it a line graph
of the match, one line per side, with buttons for Army, Workers, Goods gathered and Kills (`MatchStatsView`). The match
runner prints the same table with `--stats`.

### Achievements

Achievements (`src/Sim/Achievements.cs`, `Content/AchievementDef.cs`, `data/achievements.json`, issue #407,
`AchievementTests`; game: `AchievementBook.cs`, `AchievementsPanel.cs`) are goals earned across matches, a reason to
try other factions, other ways to win and harder rivals; the design doc's Steam release will pass them on to Steam.
They are data: each has a name, a line saying how to earn it, a picture, and what it asks for, all of which must hold
at once: a win (and how: conquest, dominion or ascendancy), the faction played, the level every computer rival plays at
(people count as any level), how many rivals, the match ending within so many minutes, and the match statistics (units
killed, the most soldiers at once, buildings finished, goods gathered, techs researched, units trained, and at most so
many finished buildings lost). The game has 20: a first victory, a win against Hard rivals only, a free-for-all won by
conquest against three or more, a win by dominion and one by ascendancy, a win within 25 minutes, a win without losing a
building, a win as each of the eight factions, and 200 kills, 150 soldiers at once, 100 buildings, 20,000 goods and
15 techs in one match. The numbers are first guesses.

They are checked once, when the match is over for the player at the keyboard (they won, it ended in a draw, or they
are out), so a lost match can still earn the ones that need no win. Test mode, the tutorial, watched replays and a match
where a rival is played by nobody (computer players off, not networked) earn none. They only read the finished match,
so they are not in the state hash or the game data's hash. The end of match panel lists the ones the match earned, those
earned for the first time marked New!, and the start screen's **Achievements** button (top right, beside Options) lists
every one, earned (lit, with the day it was first earned) or still to earn (dimmed), with how many are earned. What has
been earned is kept on the PC in `achievements.cfg` beside the replays (user://); a scripted or screenshot run starts
with none and saves nothing. `scripts/ui-achievements-screenshots.sh` wins a match against a Hard computer player and
checks both.

Every match from the usual start is recorded as it is played: `Simulation.Recording` keeps each command
on the tick it is carried out (automation's own orders are left out, since a replay gives them again),
under the header `CommandLog.UsualStart` writes for the start the game sets up
(`Simulation.SetUpUsualStart`). At the end the log is saved as a replay in `user://replays` (on Windows
`%APPDATA%\Godot\app_userdata\RTS\replays`; change with `--replays=DIR`), named after the time and
seed, with a comment line saying who played whom and how it ended. The match runner plays it back and
prints who won (see [Headless matches and replays](../README.md#headless-matches-and-replays)). A match set up with `--map`, `--units`, `--battle`,
`--goods`, `--houses` or `--xp` would not replay from such a log, so it is not saved, and the panel
says why.

### Watching a replay

A saved replay can be watched in the game: **Watch replay** on the end of match panel, or **Watch** beside one of the
newest replays in the start screen's **Replays** list. The match is set up again from the replay's header and its
commands are played back on the ticks they were carried out (`Rts.Sim.Replay.ReplayPlayback`), so it goes through the
same states and ends on the same tick in the same state (`ReplayPlaybackTests`). The whole map shows (no fog of war),
seen from the side the player who saved it played; nobody plays, so orders given while watching are dropped
(`Simulation.Outbox` swallows them), and Surrender and Save are gone. The replay bar at the bottom shows what the match
was, how far the replay has played and how long the match lasted, with **Restart** (from the first tick, since the
simulation only runs forward), **Play/Pause** (also Space), the speeds from 0.5x to 8x, **Skip 1 min** (a minute of
the match played as fast as it goes) and **Leave** (back to the start screen). At the end of the match the replay
stops, paused.

### Saving a match and carrying on with it later

A match from the usual start can be saved and carried on with later (issue #379): **Save** beside Surrender under the
top bar, or F10. A saved game is the match's command log so far (the replay as it stands), with who plays at the
keyboard (`you P`), each computer player and its level (`computer P level`), the state hash at the moment it was saved
(`hash H`) and any orders given but not yet carried out (while paused, say), written to `user://saves` (on Windows
`%APPDATA%\Godot\app_userdata\RTS\saves`; change with `--saves=DIR`) under a first line saying who plays whom and the
match time (`MatchResume.Save`, `Replays.SaveGame`). The match also autosaves every five minutes of match time, over
one `autosave.log` (`--autosave=off` stops it). A match set up with a test option, which would not replay, cannot be
saved: the button is greyed out and its tooltip says why.

The start screen lists the five newest saved games under **Saved games**, each with a **Continue** button (or start the
game with `--load=PATH`). Carrying on plays the log back from the start to the tick it was saved at, a few ticks a frame
with a bar showing how far, so a long match takes a little while but never freezes the window (`MatchResume`). The
computer players play along as the match plays back, each thinking before every tick as it did, with what it orders
dropped (the log already has it), so they come back with the same memory and plans they had. Since the simulation is
deterministic, the match then stands exactly as it was saved: the state hash is checked, and a save made with a
different version of the game says so (it plays on, but not as it would have). The match starts paused, and records on
from there, so a later save and the replay at the end hold the whole match (`SaveGameTests`). The camera, the selection
and the speed are not saved.

## Map editor and handmade maps

The design doc has "both generated maps from a seed and handmade maps" (issue #389). The **Map editor** button on the
start screen (or `--map-editor[=NAME]`) opens the map picked in the Map list, or one generated from the seed, in the
editor (`game/scripts/MapEditorScreen.cs`): the map as a match draws it, the match's camera, and a panel of tools.
Left click, or drag, uses the tool picked with a round brush of 0 to 24 columns (`MapEditor.MaxBrush`); every rule is
in `src/Sim/World/MapEditor.cs` (`MapEditorTests`), so the same strokes always make the same map.

- **The ground** of a column is its highest natural block under any tree (`MapEditor.GroundHeight`). New ground is the
  biome's top block (grass, sand by the water, mud in the swamp, gloom moss in the wilds; bare stone stays stone) over
  two layers of what lies under it, then stone; the ground is kept between level 1 and 16 under the top of the world
  (`MaxGround`), so trees and buildings fit over it.
- **Raise** and **Lower** move the ground by the strength (1 to 20 blocks) out to half the brush, then less towards
  its rim (`Falloff`), so holding the button builds a hill with sloping sides. Water that stood over a column fills
  what is dug out of it. **Level** sets the brush's columns to the height where the stroke began; **Smooth** moves
  each column halfway to the average of the 5 by 5 columns round it.
- **Paint** sets the biome (grassland, forest, hills, swamp, beach, ocean, river or the shadowed wilds) and the
  ground's top block to match. **Flood** fills open air over low ground with water up to the sea level
  (`RegionGenerator.WaterLevel`); **Drain** takes the water away.
- **Plant trees** grows the trees of each column's biome, as the generator would (`TreeFor`): about the strength in
  every hundred columns, never within three trunks' widths of another, only on dry grass, soil, mud or gloom moss.
  Which columns get one is a hash of the column and the map's seed. **Clear trees** takes every trunk and crown in
  the brush, and the leaves round it that no trunk is left to hold. Raising, lowering, levelling and smoothing clear
  the trees off the ground they move.
- **Starts**: Player 1 to 7 puts that side's start where you click (right click takes it away): a flat grass clearing
  9 columns round (`StartClearing`) for the town hall, on dry ground over the sea level, inside the map.
- **Undo** (Ctrl+Z) takes the last stroke back: each dab keeps the blocks, biomes and starts it may change
  (`MapEditor.Capture`, `Restore`), up to 256 MB of them.
- **New** makes a flat grassland map 256, 512 or 768 across (`MapEditor.Flat`) or generates one from a seed;
  **Open** opens a saved map; **Save** saves it by name (letters, digits, `-` and `_`) as `NAME.rtsmap` in
  `user://maps` (on Windows `%APPDATA%\Godot\app_userdata\RTS\maps`; change with `--maps=DIR`).

The editor says what stops a map being played (`MapEditor.Problems`): fewer than 2 starts, starts that do not run 1, 2,
3 and so on, a start no longer on open dry ground, or two starts closer than 40 columns. Saved maps with two starts or
more are listed in the start screen's **Map** list after Standard, Large and Vast, as "name (N sides)": picking one gives the
match a side for each start (the rivals are added or taken away to fit), and the match is played on it with the usual
start, lairs and city-states. Map files keep the tree size too (format 6, `VoxelWorld.TreeScale`), so trees on a
loaded map are felled as on a generated one. A match on a handmade map is recorded like any other: its log names the
map and its hash (`map NAME HASH`, `CommandLog.MapName`/`MapHash`), and replays and saved games load it from the maps
folder (`CommandLog.MapLoader`, set by `game/scripts/Maps.cs`), refusing it if it has been changed since. A
networked match can be played on one too: the host sends the map to everyone who joins (see Multiplayer).

## Multiplayer

`src/Sim/Net/` (`LockstepSession`, `NetSetup`, `TcpHost`, `TcpJoin`; `NetTests`; issue #382): a match played over the
network in lockstep, as the design doc planned from the start. Every PC runs the same simulation from the same setup,
and only the players' orders travel, so a match of thousands of units sends a few lines a second.

- **Hosting and joining**: the start screen's **Host match** opens a lobby with the choices made there (the map,
  the sides, the rules; never test mode). It listens on port 27615 (`TcpHost.DefaultPort`; `--net-port=N` picks
  another) and shows this PC's addresses. Each player who joins (the start screen's **Join**, with the host's address,
  and `:port` if not the usual one) takes a rival's side, in order; computer players keep the rest, run on the host.
  The host's **Start match** starts it for everyone. A PC with a different version of the game or different game data
  (`ContentDb.Hash`) is turned away, and so is one that comes once the match has started or is full.
- **Handmade maps** (issue #429; `NetMap`, `NetSetup.Map`/`MapMessage`): Host match works with a handmade map picked in
  the start screen's Map list, as alone: a side for each of its starts. Others need not have the map. When the match
  starts, the host sends each PC the map itself, just before its start message, as one line (`map NAME HASH DATA`: the
  map file deflated and in base64), and again to a player who rejoins or a spectator who comes late. Every PC plays on
  the map it was sent, checked against the hash in the match's header; one whose map came damaged, or is not the map
  the header names, cannot play and says so ("Could not play the host's match: …"). A joining PC keeps the map in its
  maps folder, so it can watch the replay and play the map again; if it already has a different map of that name, it
  keeps its own and plays on the host's for this match (its replay then needs the host's map). The protocol's version
  went up to 3 with this, so an older game is turned away.
- **Turns**: the match runs in turns of 4 ticks (`LockstepSession.TicksPerTurn`, a fifth of a second). The orders your
  players give go out as your batch for the turn 2 ahead (`InputDelay`), so an order takes effect 0.4 to 0.6 seconds
  after you give it, and a turn starts only once every PC's batch for it is in. Its orders are then carried out at the
  turn's first tick, PC by PC (the host first) in the order each was given, on every PC alike. A slow connection makes
  everyone wait ("Waiting for player 1…" at the top of the screen) rather than letting the PCs drift apart. The orders
  travel as command log lines (`CommandWire`), and each PC records the match as a replay, the same on every PC.
  A PC's batch carries orders only for its own players; any other is dropped, on every PC.
- **Pauses**: each player has 3 pauses (`PausesPerPeer`, the design doc's "a limited number of pauses per player").
  Space or the Pause button calls one: it goes out with your next batch and stops every PC at the end of that turn.
  Anyone can end a pause, which costs nothing. Orders given while paused go out once it ends.
- **Chat** (`NetChat`, `LockstepSession.Say`/`Chat`; game: `ChatBox.cs`, `NetLobby.cs`; issue #396): players talk,
  in the lobby while waiting for the host and during the match, to strike a trade deal or a truce. In a match, Enter
  opens a line at the bottom left and Enter sends it to everyone (Esc closes it); messages show over the map with the
  sender's name in their colour and fade after 20 seconds, and the last 8 show again while the line is open. In the
  lobby the line sits under the sides. A message is one line of at most 160 letters, sent at once as `chat NAME TEXT`
  beside the turns: it is not an order, waits for no turn, goes through while the match is paused or waiting, and
  never touches the simulation or the replay.
- **Speed**: agreed at the start (1x from the start screen); the speed keys and buttons do nothing in a networked match.
- **Dropping out and rejoining** (issue #400): a player whose connection is lost is *away* from the turn after the
  last batch the host passed on (the host tells everyone, `away PEER TURN`). The match goes on without waiting for
  them; their side stays in it, its units standing to their automation, giving no orders. The others see "Player 1
  lost their connection: 2:41 to rejoin, or they surrender" at the top of the screen. They have 3 minutes of play
  (`UsualRejoinTurns`, 900 turns) to come back by pressing **Join** with the host's address again, under the same
  name (the host keeps listening once the match has started; anyone else is still turned away). The host then sends
  them the match's setup and every message of the match so far, theirs included, in the order it passed them on, and
  their game plays the match through from its first tick as fast as it can ("Rejoining: catching up with the match…
  64%", no orders or pauses meanwhile) until it is up with the others. The host names the turn they play again from
  (`back PEER TURN N`, a turn nobody has reached yet, N counting their returns), and from then on their orders count
  and everyone waits for them again ("Player 1 is back"). A player can drop and come back more than once. One who is
  not back in time surrenders (`left PEER TURN`, the host naming the turn), and the match goes on for the rest. A
  player who is out (lost, or surrendered) keeps running the match until they leave it, as the others need their
  turns. If the host goes, the match cannot go on for the others ("Lost the connection to the host").
- **Spectators** (issue #409; `NetSetup.FirstWatcher`, `LockstepSession.Watching`, `TcpHost.Watchers`; `WatchTests`):
  the start screen's **Watch**, beside Join, comes to watch the match at that address without playing, in the lobby
  or once it has started (the host's lobby lists who is watching). Up to 8 can watch (`TcpHost.MaxWatchers`), on top
  of the players. A spectator plays no side: it gives no orders (a click is dropped, as in a replay), calls and ends no
  pauses, sends no turns and is never waited for, so a slow one never holds the match up. It sees the whole map with
  no fog of war, from the host's side, with no Surrender or Save, and watches to the end of the match ("Match over",
  never a victory or defeat, and no achievements). One who comes late is sent the match so far and plays it through
  as fast as it can ("Catching up with the match… 64%"), as does one who falls more than 3 seconds behind
  (`WatchBehindTurns`). It still checks its state against the players' every 5 seconds and says if it falls out of
  sync. Spectators talk with everyone: their lines show in grey as "Name (watching)". Of a spectator's lines the host
  passes on only chat, and leaving is nobody's news. If the host goes, a spectator plays on through what had come in,
  then says there is no more to watch.
- **Desyncs**: every 5 seconds (`HashEveryTurns`) each PC sends its state hash with its batch; a mismatch says
  "Out of sync with player N" at the top of the screen. That is a bug (the simulation should never let two PCs differ);
  the match goes on.

The host passes every message on: clients connect only to it (TCP, one line a message). There is no Steam or relay
server yet, so the host's port must be reachable (on a home network, the same network or a forwarded port).
`scripts/net-match.sh` plays computer players across processes over localhost with the match runner and checks every
PC ends on the same state hash (CI runs it with three PCs and four players, and again on a handmade map the host
sends, `--net-map=FILE`, made by `--make-map=FILE`); `scripts/ui-netmap-screenshots.sh` has two game windows play a
handmade map only the host has (`--net-map=NAME`) and checks the client kept it; `scripts/ui-net-screenshots.sh` has two
game windows play each other, pause and play on; `scripts/ui-rejoin-screenshots.sh` has the client quit, a new
window rejoin under the same name and catch up, and both pause on the same state.

## Test mode

For building a scenario to try something out (issue #89). Tick **Test mode** on the start screen (or
start with `--test-mode`) and the match has a test panel on the right (`game/scripts/TestPanel.cs`; F1
hides it), the terrain tool (T) and an 8x speed. Everything the panel does is a test mode command
(`SandboxUnitCommand` and the rest in `Commands.cs`, carried out by `Sandbox/SandboxSystem.cs`), so a test
match is recorded and replays like any other. The simulation carries them out only when the match was
started in test mode (`Simulation.TestMode`, set before the first tick and part of the state hash), so they
cannot change a normal match, a computer players' match or the determinism check.

- **Place**: pick what to put down and click the map, as often as you like (right click or Esc stops):
  any unit type, for either player or as a wild monster, in a group of up to 100; any building but a
  city-state's totem, finished and free (a town hall for a player who has none brings them into the
  match); a tree of each kind; a square of blocks (stone, soil, grass, sand, mud, iron ore, coal,
  crystal, berry bushes, water or lava stacked on the ground, or air, which digs that deep and clears
  what stands above); a monster lair with its pack; fresh blood; or the eraser, which removes the units
  and buildings around the click (city-state totems stay). Water put down at or under the sea's level runs
  into the open ground beside it, up to that level; higher up it stays where it is put, since water never
  runs out and would flood the land.
- **Units**: heal (full health, wounds and bleeding gone, morale back), kill (as by falling ground: they
  fall and bleed, and nobody gets the kill), remove, bleed (bleeding from the legs for 12 seconds), wound (down
  to a fifth of their hit points, not bleeding), break (brought down to 1 hit point and routing, to be taken prisoner),
  frighten (all their morale gone, unhurt: they break and run by the rules, and rally) or season (the most experience
  there is) the selected units, anyone's; and play the other side (with fog of war off).
- **World**: the weather (for four hours) and the time of day, with day and night on; 1000 more of every
  good, or every tech, for either side.
- **Cheats**, for either side: instant building (sites go up at once, with or without workers), instant
  training (housing and food still count), instant research, and invulnerability (units and buildings
  take no damage and do not bleed; a test mode kill still kills).
- **Save**: one tick at a time (F2, which pauses), and saving the scenario: the match's command log, in
  `user://scenarios` (change with `--scenarios=DIR`). Loading a saved one (from the list there, or
  `--scenario=PATH`) plays it back from the start to the moment it was saved, paused, with the camera where
  it was. A scenario is a plain text command log, so it can be written or edited by hand (see
  `Replay/CommandLog.cs` for the `sandbox-*` lines).

## Research queue

`src/Sim/Economy/EconomySystem.Research.cs` (`QueueResearchCommand`, `ResearchQueue`, `QueuePath`, `QueueWait`;
`ResearchQueueTests`, issue #431): research is one tech at a time, and the queue lets a player plan a path through the
tree once instead of coming back after every tech (the player decides what, the town hall decides when).

- **Queueing**: a tech is added to the end of the queue with the techs it needs that the player neither has, is
  researching nor has queued, those first (depth first, in data order). Clicking Smelting with nothing researched
  queues Better tools, Masonry and Smelting. A tech of another faction, or one needing a discovery not made, is not
  queued, and nor is a tech already queued. The queue holds at most 12 techs (`MaxResearchQueue`); a tech whose path
  would not fit is refused whole.
- **Working through it**: whenever nothing is being researched, the first queued tech starts as soon as it can (the
  tick the last one ends), paid for then as a tech started by hand. While goods are short it waits, in its order, so
  the town saves up for it; it waits while the player has no finished town hall too. A tech the player gets another
  way (researched by hand, granted) leaves the queue when it comes up.
- **Taking it out**: taking a tech out of the queue takes out every queued tech that needs it, directly or through
  others.
- Research recommendations stay quiet while the queue holds a tech. The queue is in the state hash, and its orders
  are in the command log (`queue-research 0 add smelting`, `queue-research 0 remove masonry`), so saved games, replays
  and networked matches keep it. Computer players research as before, without a queue.
- **In the game** (`TechTreePanel.cs`): a click on a tech that can start now starts it; Shift+click, or a click on one
  that cannot start yet (another is being researched, goods are short or it needs other techs), queues it. Queued
  techs are blue and say "Queued 2 of 4"; right-click one to take it out. The status line names the next tech and
  what it waits for ("Next: Masonry, waiting for 20 stone").

## Battle reports

`src/Sim/BattleReports.cs` (`Simulation.Battles`), like the match statistics, only reads the game: nothing in it changes
what happens, it is not part of the state hash, and a replay writes the same reports again. Once a second every unit that
hit or was hit in the last second, and every unit that died, joins the battle whose ground it is on (the box round
everything already in it, 20 columns wider) or starts a new one. A battle is over 12 seconds after the last blow in it,
or when the match ends. It is reported only if at least 6 units of two hostile sides fought in it and at least 3 died, so
skirmishes are left out; game animals and illusions never count. Each player of the match who fought there gets a
`BattleReport` and a `BattleReported` event (the game lights up its Battles button, see playing.md); the last 30 are kept
for each player.

- **Who won**: the side holding the field, with units alive on the battle's ground and not running. If both or neither
  hold it, the side whose losses come to 150% or more of the other's, counted in hit points' worth of units, lost;
  otherwise it is a draw.
- **Losses** by unit type on both sides; allies' losses together.
- **Standouts**: up to 4 of the player's units by the valour they earned there (a point a hit point taken off an enemy,
  25 a kill, as for veteran ranks), then kills; every hero that fought is among them. With each, its kills, whether it
  rose a rank and whether it fell. The enemy unit that killed most of the player's (2 or more) is named too, and the one
  enemy role that dealt at least 40% of the player's losses.
- **What the armies decided**: for each army of the player's with soldiers in the battle, how it went in (its battle
  plan, adapting, reading the battle, Counter), how many fought and fell, and, in order and at most 8 each, the plan rules
  that started acting, falling back on its own judgment and going back in, the tactics it switched on (bracing, spreading
  out, rushing, keeping away, hunting casters, ganging up) and a new kind it trains as a counter.
- **Suggestions**, at most 2, most useful first: one enemy role did most of the killing, so turn on Counter for an army
  of the player's there that does not train counters, or with none, train 3 of a soldier strong against that role at the
  player's first building that trains one; an army with no plan was beaten and lost half its soldiers, so give it the
  Cautious plan; an army that does not adapt lost to riders, archers, casters or siege, so turn adapting on; soldiers
  fought and fell outside any army, so put them in one (text only). `BattleReports.Commands` gives the commands that
  carry out a suggestion, the same commands as the army panel's and the barracks' buttons.

`BattleReportTests` checks it.

## Alerts and idle workers

`src/Sim/EventLog.cs`: the simulation keeps a log of what each player should hear about, filled as it
happens the same way on every machine: your units or a building of yours hit by another side (or a
capture or burning of it begun), a building site finished, research done, a unit trained, your town hall
destroyed or captured, an enemy town hall you last hit destroyed, or one you captured, a unit of
yours killed by a natural hazard, and a monster's lair you cleared. Under attack
events are kept to one per place (within 16 columns) every 5 seconds per player. The log keeps the
newest 256 events, each with a sequence number that only grows, so the game asks for those after the
last one it saw. Nothing in the simulation reads it, so it is not part of the state hash.
**Research recommendations** (`src/Sim/Automation/AutomationSystem.Advice.cs`, issue #329): every 5 seconds,
a player with a town hall, nothing being researched and nothing in their research queue (see Research queue below) hears of the tech worth getting next
(`AutomationSystem.Recommend`), read from the data. With a governor (in the main town hall, else the first
governed hall) it follows the governor's focus: whatever farms need, then what smelters need (Growth), what the
barracks' fighting units need (Army) or what its ranged units need (Defence), and then for Defence what the
next tier of its walls waits on (masonry, for stone; issue #423). Without one: what farms need,
then what the fighting units of each kind of barracks the player has built need, in the barracks' order. A
tech that needs another gives that one first; techs of another faction, not yet discovered or already
researched are passed over, and the cost is not checked (you may save up). The same tech is not recommended
to the same player again within 3 minutes. Only an event comes of it, so nothing in the match changes, unless the
player lets their governors research (`GovernorResearchCommand`): then a tech that follows a governor's focus is
researched instead of recommended, once they can pay for it keeping their reserves (`GovernorResearched` counts them).
**Scout reports** (`src/Sim/EventLog.Sightings.cs`): once a second, each player hears of what their units came
upon for the first time, once each (a `Sighted` event, shown as a gold "Scouts found ..." alert): a hostile
rival's town hall on ground they have seen (not one hidden from them), the den of a lair of monsters that fight
(not a deer herd; the hydra's as a boss lair), and a city-state town they do not hold. What a player sees on the
first tick (their own start) is known already and not reported. While any of a player's units explores, every
10 seconds the best town site they know of (see Town sites) is reported too, if it lies at least 32 columns
from every site reported to them before. `ScoutReportTests` checks it.
`EconomySystem.IdleWorkers` lists a player's workers with nothing to do: standing with no order and no
job (automatic ones too, while they find no work).
`EconomySystem.IdleBuildings` (issue #448) lists a player's buildings that train units and stand idle: finished,
training nothing, not on repeat (automation keeps those going, see Repeat under Automation), not marked to be
salvaged, and with at least one unit there the player could queue, cost aside (unlocked for their faction, not a
hero already taken), so a siege workshop before Smelting does not count. Buildings a governor runs are left out:
a town hall with a governor, and any building within 48 columns (`AutomationSystem.GovernFar`) of one, since that
town is handed off. `EventTests` checks the list.
`CombatSystem.ArmyUnits` lists a player's combat units: every unit they own that is not a worker or a
caravan, leaving out beaten monsters not yet ridden or recruited, the town's defenders and the scouts.
`CombatSystem.Scouts` lists the scouts: the player's combat units exploring or patrolling an area (see
Orders in Combat). Any other order puts a scout back into the army.
`CombatSystem.TownDefenders` lists those defenders: the player's combat units guarding one of their own town
halls (handed to its governor with Defend the town, or told to guard the hall), but not workers a watch bell
called to arms. Any other order takes a defender off the hall and back into the army.

In the game (`game/scripts/Alerts.cs`), under the top bar on the left, the Idle workers button shows how
many of your workers are idle; each click (or the . key) selects the next one and moves the camera to
it. Under it, while you have any, the Idle buildings button shows how many of your buildings could train
but train nothing; each click (or Shift+.) selects the next one and moves the camera to it. Under those the Army button shows how many combat units you have; a click (or F2) selects them all,
leaving the town guard out, so the soldiers you set to defend a town stay home when you send the army off.
Once you have any, the Town guard button under it shows how many; a click (or Shift+F2) selects them.
Below those are your latest five alerts, newest first, red for attacks and losses, green for buildings
finished and town halls won, blue for research. Clicking one moves the camera to where it happened; a
cleared lair's also opens a pop-up in the middle of the screen (`LairClearedPopup.cs`) with the lair's lore,
its spoils and what you can make of its den, with Look there and Close (clicking the alert again closes it too, and so does right-clicking the pop-up).
A research recommendation ("Research Archery: your barracks' archers need it", or "your Defence governor
wants archers") opens the tech tree instead, with that tech picked out in gold and marked "recommended" until the tree closes.
Right-clicking an alert dismisses it at once (and closes its pop-up if open); the rest move up. The
same alert again while it still shows is counted on it ("x3") and moves to the top, and buildings of yours hit within 40
columns of each other share one "Your buildings are under attack" alert, so one long fight stays one line. An alert goes
after 20 seconds on screen, not counting time paused. Routine news (a building finished, a unit trained or promoted,
research done, a hero's level, a rival leader's or the warlord's taunt, a band joined, tribute sent, an order posted or
filled, a power or world event over, a bounty posted or withdrawn, the ground sounded, a trade deal begun or ended, a
prisoner ransomed, a town's speciality, a bounty a rival claimed, and a scout report of a lair, a city-state or a town
site) goes after 12 seconds, and is the first to drop off when the five are
full, so it never pushes an attack or a warning off the column; news that comes to a column full of those is left out.
Units trained, buildings finished and promotions each share one line however many there are and whatever they are
("Trained: Spearman x3, Archer, Worker x2", the newest first, past three "and 2 more"), since a town run by a governor
turns out dozens a minute. Scout reports of lairs, city-states and town sites share one gold line the same way
("Scouts found: harpy lair, the hydra's lair, the troll bridge and 2 more"; issue #687), while an enemy town found keeps
a line of its own and stays 20 seconds. Hovering the scout line lists every place it holds (up to 12, newest first) in
full, and each click on it looks at the next one, newest first. With the column full of news that is not routine, the oldest that is not urgent goes before
an urgent one: attacks on you, a town hall lost, warnings of weather, world events, rivals' powers, omens, survival
waves, a monster raid on its way to your town, a dragon stirring, a boss on the rampage, a colossus, the waking, a curse brewing, and an ally's call or a rival's
offer that wants an answer. An alert longer than 64 characters wraps onto a second line, 520 pixels wide, rather than
reaching across the middle of the screen. (A playtest of whole matches with a governor running the town counted up to
50 new alert lines a minute in the late game, the column full for 50 seconds of each minute.)

## Prisoners and ransom

`src/Sim/Units/PrisonerSystem.cs`: a soldier of a rival player (spearmen, archers, riders, sappers, casters and
the like: not heroes, the undead, machines, boats or flyers) who is already routing and is struck a blow that would
kill it throws down its weapons and gives up instead: it lives on at most 10% of its hit points, stops bleeding,
and becomes its captor's prisoner. Giving up counts as a death does for morale and for its striker: those of its side near it lose heart and its captors take heart, and the blow counts for the striker as a kill (valour, hero renown and warcries, faction power charge, the Settlers' evolution; `CombatSystem.Surrendered`). A unit gives up only once a match (taken again, it dies), only to a side with a
town hall, and no side holds more than 12 prisoners at once; past that, or between allies or under a truce, the blow
kills as before. So beaten armies still melt away and matches do not drag on. Town guard, mercenaries, illusions,
units aboard a ship, disguised skinchangers and relic bearers never give up, and the Gravebound take no prisoners:
they reap the dead.
A prisoner kneels with its hands up for 2 seconds, then is marched, hands bound, at 60% pace to its captor's
nearest town hall, and held there. It takes no orders, does not fight, is not attacked on its own, and does not
count against housing. Its captor picks, from the prisoner buttons in the unit panel (a choice made on the march
is carried out at the hall), or after 30 seconds held puts it to work by default:

- **Ransom**: its own side pays half its training cost (a quarter more for each veteran rank) into the captor's
  nearest storage, and it walks home. Only when that side is still in the match and can pay. Its own side can buy
  it back the same way from its unit panel (Buy back).
- **Put to work**: it hauls 2 wood or 2 stone (in turn) into the captor's nearest storage every 6 seconds.
- **Win over**: after 45 seconds it joins its captor for good, at half its hit points at least.
- **Let go**: it walks home.

A prisoner with a soldier of its own side within 3 columns and none of the captor's fighters within 6 is freed on
the spot; it runs home broken. Every few seconds its own side's idle automatic soldiers within 14 columns (not
holding ground, not on a job) go to free it. A captor left with no town hall lets all its prisoners go.
Computer players choose at once: win over while they have housing to spare, else ask a ransom of a side that can pay
and has at most half their soldiers (so ransoms do not keep a war going), otherwise put to work; from Easy up they also buy back their own veterans, or anyone when they
can pay twice over, but never from a captor down to half their soldiers or fewer (the ransom would pay for its next army) (`AI/AiPlayer.Prisoners.cs`). Captures count as the fallen in battle reports. Alerts tell
both sides of a capture, a rescue, a ransom, a release and a soldier won over. `PrisonerTests` checks it.
