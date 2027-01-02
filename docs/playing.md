# Playing the game

How to get a build, the controls and what the HUD shows. How each system works is in
[rules.md](rules.md).

## Getting a build

Every pull request and every push to `develop` produces a Windows build. Open the run on the
**Actions** tab, download the `RTS-windows-...` artifact, unzip it and run `RTS.exe`.

It opens on the start screen: pick your faction, the Settlers (who start in the west), the Orcs (in the
east) or the Deepfolk (an insect hive that hatches swarms in batches at brood chambers and burrows under walls;
see [The Deepfolk](rules.md#the-deepfolk)) or the Elves (forest guardians with long-range archers, healing druids and
living walls that grow back, led by a hero, the wildwood queen, round whom the trees spring up while she stands; see [The Elves](rules.md#the-elves)) or the Dwarves (sturdy, iron-clad soldiers who see in
the dark, stone walls from the first day, and the Book of Grudges; see [The Dwarves](rules.md#the-dwarves)) or the Reptilians
(a swamp brood that regenerates, wades and hides in the water and floods the ground, but is sluggish at night and in the
hills, led by a hero, the swamp king, whose brood heal near him as if in the water; see
[The Reptilians](rules.md#the-reptilians)) or Clan Kage (ratfolk ninja whose shinobi and kunoichi hide while
they stand still and whose kunoichi cut down workers, casters and heroes, weaker in bright daylight and stronger in the
shadowed wilds, and whose town, but its walls and towers, is hidden under fog of war until you come within 5 columns
of it, and who earn clan honour by assassinations, sabotage and scouting to train their master ninja; see
[Clan Kage](rules.md#clan-kage)) or the Fey (tricksters of old magic: cheap, frail sprites, wisps and enchanters, the last two
paid in mana too, and fairy rings that channel mana from the trees round them instead of shrines and crystal; see
[The Fey](rules.md#the-fey)) or the Gravebound (an undead host paid in souls, gathered from every death near them, that
never breaks and is not healed away from home; their gravecallers raise the enemy's fallen as skeletons; see
[The Gravebound](rules.md#the-gravebound)), and under Against your rivals: one to start with, and **Add rival** for up to six, a
free-for-all where every side fights every other (**Remove** takes one out again). Each rival has its own faction (the
same as yours makes a mirror match) and its own computer level; with two sides you start in the west or east, and with
more the sides take turns along the west and east coasts. Then the
world seed, the map size (Standard, 768 by 768 blocks, or Large, 1024 by 1024: nearly twice the land, the towns
about 700 blocks apart instead of 520, and the land beyond the standard map's twice as thick with monster lairs; see
[Monsters and taming](rules.md#monsters-and-taming); or Vast, 1536 by 1536: four times the land, most of it a frontier
of elder lairs and guarded motherlodes of gold, see [The frontier](rules.md#the-frontier-of-the-large-and-vast-maps)), whether the computer plays your rivals and how well (each rival's level: Easy, Normal, which
is the default, Hard, or Classic, the first computer player; hover a level to read how it plays; beside it, from Easy up, the rival's leader, Any leader by chance or one of eight by name and temperament: a raider who comes early and often, a builder who walls up and goes for a great work, a schemer who strikes when your army is away, or a steady one; they talk to you through the alerts, and hovering their truce button reminds you who leads them, see [Winning and computer players](rules.md#winning-and-computer-players). With two or more rivals, each has a Side: Enemy, Ally (on your team, sharing sight, winning with you) or Enemy team (allied with the other rivals on it), see [Allies](rules.md#allies). No level
is given anything you are not, and only Classic sees through the fog of war), and whether there is fog of
war, then Start match. The computer plays the two factions differently: the Orcs mass their soldiers and
come in big waves from an open town; the Settlers (at Normal and Hard) wall their town and make the wall
stronger as the match goes on, and at Hard post their archers on it and keep a quarter of their soldiers
at home behind it when the rest attack.
Each faction has its own look for the menus, panels and buttons: castle stone for the Settlers, rough
timber for the Orcs and the Elves, dark slate for the Deepfolk, castle stone for the Dwarves too, timber for the Reptilians, dark slate for Clan Kage and the Fey, violet-trimmed crystal slate for the Gravebound. The start screen changes to the look of the faction you pick. Destroy the other side's
town hall to win, or (unless switched off on the start screen) hold more than half of the old ruins, the
ancient sites, for 3 minutes: soldiers standing alone in one for 15 seconds take it, and the sites button in the
top bar says how many you hold and counts down when someone holds most (see
[Ancient sites and dominion](rules.md#ancient-sites-and-dominion)). A faction's final tech opens its great work, which
must be built in the deep caves; once it is finished, keep it standing 5 minutes and you win, and the crown button in
the top bar counts down (see [Ascendancy and great works](rules.md#ascendancy-and-great-works)). Unless switched off on
the start screen, the dark power under the Heartscar, at the heart of the land, wakes 45 minutes in (sooner if you dig
near it): corrupted ground spreads from it and hurts your units on it, and broods of corrupted beasts come for your
town hall every few minutes. The dark power button in the top bar counts down to it and to each next stage; click it
to look at the Heartscar (see [The dark power](rules.md#the-dark-power-the-awakening)). Before it wakes, omens of its
waking come every 7 minutes or so from 12 minutes in, as violet alerts: a star falling with crystal in its crater,
beasts and folk fleeing the heart, the sun going dark at noon. Click one to look there and hover it for its story (see
[Omens of the waking](rules.md#omens-of-the-waking)). With **World events** ticked on the start screen (the default), something happens to the whole land every 10 minutes or so from 15 minutes in, announced ahead as an amber alert and on the world event button in the top bar: a great star falling with gold and crystal in its crater, a great herd of elk crossing the map, a blood moon rousing the wild's beasts (and doubling what their lairs pay), or a travelling fair whose offers you trade from the top bar while a unit of yours stands by it (see [World events](rules.md#world-events)). The Surrender button under the right end of the top bar gives up, and Save beside it (F10) saves the match to carry on with later. When the match is
over for you, the finale plays: the camera swoops down in slow motion to where the war ended (the last town hall
falling, the town that gave up), Victory or Defeat comes up over it, and the camera rises over the winners as they
cheer (any key or click skips it). Then the clock stops and a panel tells the story of the war: its name, a graph of
each side's strength with the turning points numbered, how it went, the heroes and veterans who stood out and what
decided it; its Statistics tab has each side's statistics and a graph of the
match (army, workers, goods gathered or kills, picked by the buttons over it). The match is saved as a
replay (in `%APPDATA%\Godot\app_userdata\RTS\replays`; the panel has a button that opens the folder).
Watch replay plays the match back from its start, the whole map showing, with a bar of controls at the bottom (Restart, Play/Pause, speeds up to 8x, Skip 1 min, Leave); the start screen lists the newest replays to watch too. New match goes back to the start screen. See [Start screen, match end and replays](rules.md#start-screen-match-end-and-replays).

**Intro film.** The first time the game is started it plays a short film before the start screen, about 75 seconds
of the game's own world: the Settlers' ships coming in at dawn, the six peoples who were there before them drawn up
before their halls, the camp grown into a town, the army's march, a battle, and the dark power waking under the
Heartscar, with the game's name over the last shot. Esc, Space, Enter, a click or a gamepad button skips it. The
start screen's **Intro** button (top right) plays it again, and the Options panel's **Intro film at every start**
plays it each time the game starts. `--intro` plays it whatever the settings say.

**Highlights.** While you play, the game notes the match's best moments: big battles and sieges, hero duels, bosses
fighting and slain, cavalry charges landing, grand spells worked, soldiers carried off by harpies, walls, gates and
towers brought down (told as undermined when a mine brought them down), town halls falling and last stands
at a side's last town hall (`src/Sim/Highlights.cs`; it only watches, so the match plays the same). At the end the
panel's **Watch highlights** shows the best few (at most 6, spread over the match, not five of one kind) from the
replay, in the order they happened (`game/scripts/HighlightReel.cs`): a title card with the moment's number, what it
was and when covers the screen while the replay skips ahead to it, then the clip plays at the match's own pace with
the camera low and slowly circling, slowing down at the moment's height, a caption at the foot of the screen and the
battle music held up (the climax for bosses, duels, walls and halls). Space, Enter or a click goes on to the next
moment, Esc or Skip highlights ends it; at the end it offers Watch again, Full replay and Start screen. The replay
is played up to the first moment in the background while the finale and the panel show, so the reel starts at once.
Only a match just played has highlights (an older replay from the start screen has none); `--highlights=off` turns
noting them off.

New to the game? The start screen's **Tutorial** button, beside Start match, starts a guided first match against one
easy computer rival: a panel on the right shows one step at a time, from moving the camera and gathering wood to
building, training, researching, finding your rival and winning, with the keys for each, and ticks each off as you
do it. Skip step passes over one, Hide folds the panel. See [Tutorial](rules.md#tutorial).

**First-time hints** (`game/scripts/HintPopup.cs`, the hints and when each is due in `src/Sim/Tutorial/Hints.cs`).
In any match, the first time one of the game's systems becomes useful, a small card says what it does and how to use
it, with a gold line and ring pointing at its button: automation after the first minute and a half, Form an army once
you select five or more soldiers with no army, battle plans, ambushes, counters and adapting tactics on the army
panel, Host once you have two armies, battle reports after your first fight, spell combos when you select a caster,
boss wind-ups when one is in sight, governors once you have a second town hall, hero skills when a hero waits on a
pick, flyers once you can train one, flying raiders and the warlord when you first see them, quests once you take
one, world events when one is announced, the treasure wreck when one sinks and you have a dock, a sealed vault once your
units find one, and the action camera after your second battle. Automation's hint is skipped when your workers are
already automatic (the start screen's default). A card sits beside its button, never over it, and a hint about the world sits under the top bar; only its
buttons take the mouse, so clicks and drags on the rest of it go through to the world. Got it (or x) dismisses it,
Guide opens its page in the Encyclopedia, Turn off hints stops them all. It goes by itself after 25 seconds, one shows
at a time at least 12 seconds apart, and each shows once ever (kept in `settings.cfg`). Options has First-time hints to
turn them on or off and Show them again to start over. Scripted and screenshot runs have them off unless `--hints`.

The **Campaign** button, beside Tutorial, opens the story campaigns, a tab each: *The Ashmane War* (the Settlers) and
*The Hollow Crown* (the Gravebound), five story missions each played in order, each opening once the one before it is
won (kept on this computer). A mission sets up its own match, and a panel on the right
gives the objective, how far along it is (a count or a clock), the objectives done and what the story's people say;
its Look button takes the camera to where the objective is, Hide folds it. Alerts tell you each new objective, each
enemy force as it comes and what the story's people say as it goes. Lose your town, or the hero a mission says must live, and the mission is failed; the end
panel offers it again. See [Story missions](rules.md#story-missions).

The **Conquest** button, beside Campaign, opens the map of *the Sundered Realm*. Pick how hard (Squire: 5 banners and
easier rivals; Captain: 3 banners; Warlord: 2 banners and harder rivals) and a faction to march with; the chronicle of
your past conquests is listed underneath. Every conquest deals the realm afresh: which peoples hold each region, and a
twist waiting in each one between the first and the last (a veteran garrison, a second warband, a champion who pays a
fourth reward, rich land, a rallying cry that gives a banner back...), shown as a badge on the map. Pick a region you
can reach (pulsing gold) and Attack: each region is a battle on its own land against its holders. Win and the region is
yours: pick one of the lasting rewards (goods, extra troops, a banner back), and your heroes, with their relics, and up
to six of your best veterans march on into the next battle with their ranks. Lose and a banner falls; lose them all and
the conquest is over. Take the Ashen Throne to win. The conquest is kept on this computer between sessions. See
[Conquest](rules.md#conquest).

Tick **Landfall: arrive by ship** on the start screen and the match opens at sea: your first people sail in on
ships off your coast and come ashore, the workers build your town hall where your town starts (it holds your
starting goods until it is up), and the soldiers walk up to it. Clan Kage, natives of this land, start with
their town hall up. See [Landfall](rules.md#landfall).

Tick **Survival: hold out against the horde** for a match on your own with no rivals: waves of monsters and raiders
come for your town hall, bigger each time, with a boss every fifth wave. The button under the top bar counts down to
the next wave and, once you are told 40 seconds before, says where it comes from (click it to look there); during a
wave it shows how many are left. Each wave beaten leaves goods in your town hall and a quiet spell to rebuild. It goes
on until your town falls, and the end panel gives your score. See [Survival](rules.md#survival).

Unless you untick **Automatic workers and governor** on the start screen, your workers start automatic (and so
does every worker you train) and your town hall starts with a governor on Growth, so the town grows while you
see to the army. Its governors also research what the town needs (Farming first) once you can pay; the
**Governors research** button in the hall's panel turns that off, leaving research to you. Shift+J turns your workers back to waiting for orders, and Shift+U (or the
Governor's Off button in the hall's panel) turns the governor off (see [Automation](rules.md#automation)).

The start screen's **Map editor** button opens the map editor, for making handmade maps: raise, lower, level and
smooth the ground, paint biomes, flood lakes, plant or clear woods and set each side's start, then save the map by
name. Saved maps are listed in the start screen's **Map** list, to play on, alone or with others: **Host match** on a
handmade map sends it to everyone who joins, and they keep it in their own Map list. In the editor, left click (or drag) uses
the tool picked, right click takes a start away while one is picked, Ctrl+Z undoes the last stroke, and the camera
moves as in a match. See [Map editor and handmade maps](rules.md#map-editor-and-handmade-maps).

Tick **Test mode** on the start screen to try things out: a test panel puts any unit, building, tree,
block (water and lava too), monster lair or blood where you click, heals, kills or wounds the selected
units, sets the weather and time of day, hands out goods and techs, turns on cheats (instant building,
training and research, invulnerability), steps one tick at a time (F2) and saves and loads scenarios. F1
hides the panel. See [Test mode](rules.md#test-mode).

Controls:

| Input | What it does |
| --- | --- |
| WASD / arrows, Q/E, R/F | pan, rotate, tilt the camera |
| Mouse at the window's edge | pans the camera that way (edge scrolling; turn it off in Options) |
| Middle mouse drag (Shift to pan), wheel | orbit, zoom |
| Shift+C, or the Action cam button beside Encyclopedia | the action camera on or off: the game takes the camera to the action (see below) |
| Left click, left drag | select a unit or building, box-select your units (Shift adds, double-click picks that type on screen) |
| Right click | depends on what is under the cursor: units attack an enemy unit or building (an enemy storehouse they capture instead, or attack if any of its owner's units are within 8 blocks); workers gather a tree (or a felled tree's rubble), berry bush, herb plant (pale green clumps in the swamps), stone or ore, build a site or start a plan, repair a damaged building, wall, gate or tower of yours (every faction, no tech needed; they go on along a wall; the building's panel says it is damaged or being repaired), take down a building of yours marked to take down (Craft guilds, Settlers only: the **Take down** button on its panel marks it), mend a damaged catapult or battering ram of yours where it stands (Craft guilds, Settlers only), or work a farm, smelter, quarry or mine, go on supply duty at a storehouse or town hall of yours that has supply rules (carts too, and they do nothing else), or clean up blood on the ground (the stains within 8 columns, nearest first); caravans trade with a city-state's town; on an old ruin nobody has searched yet, the selected units walk in and search it (see [Old ruins](rules.md#old-ruins-and-what-they-hold)); on a lost band's camp (two tents by a fire), they walk to the fire and talk the band round to join you (see [Lost bands](rules.md#lost-bands)); on a mercenary company's camp (three tents in its colours by a fire, its price over it), you hire the company for its fee in gold, or pay it on or buy it away (see [Mercenary companies](rules.md#mercenary-companies)); by a quest giver (a hooded figure by a lantern, a scroll over them), they walk over and hear the quest out (see [Quests](rules.md#quests-out-in-the-wild)); on a treasure chest out in the wilds, the first to reach it pries it open, unless your scouts know it for a mimic, when they attack it (see [Mimics](rules.md#monsters-and-taming)); otherwise move there |
| Ctrl+right click | attack-move: walk there and fight whatever is met on the way; on an enemy storehouse, burn it |
| Shift+right click | queue the order: it goes to the end of what the selected units are doing instead of replacing it, so they walk a route or carry out attacks one after another; on the ground a move (Ctrl+Shift: an attack-move), on an enemy unit or building an attack (those that cannot fight walk to the unit). The selected units' waypoints show as rings joined by dots (green a move, red an attack), and the selection panel counts the units with orders queued. Any plain order clears the queue (see [Combat](rules.md#combat)) |
| Alt+right click | patrol: the selected soldiers walk there and back again and again, fighting whatever they meet, until given another order (units that cannot fight just walk there); the selection panel says "patrolling" |
| Alt+right click on one of your units or buildings | guard it: the selected units that can fight keep near it, follow it, and fight enemies that come near it or hit it, until given another order or it is gone; the selection panel says "guarding" |
| Right click, with only your town hall or barracks selected | set its rally point: a flag shows where the units it trains walk to when they step out (right click the building itself to clear it) |
| H, G, C, B, M, N | place a house, storehouse, farm, barracks, smelter or town hall; a see-through model of it follows the cursor, amber where it will be built, cyan or violet where it will be a plan, red where it does not fit. The selected workers build it (Shift+click places more; right click or Esc stops). Something you cannot afford yet is placed as a plan |
| Quarry, Mine, Fishing hut, Forester's lodge and Hunter's lodge buttons | place a quarry, a mine, a fishing hut, a forester's lodge or a hunter's lodge the same way (no key: from the build panel only). A fishing hut must stand right beside open water: it shows red elsewhere. Right click it with workers to work it; foresters plant saplings round their lodge, and the panel says how many are growing; hunters shoot the deer within reach of theirs, and the panel says how many deer are in reach |
| Siege workshop button | place a siege workshop (40 wood, 40 planks and 20 stone, needs Smelting; no key: from the build panel only). Select it to train catapults (60 planks, 10 iron, 40 food) with its Train button or U. A catapult throws stones over walls from up to 15 blocks off and knocks down walls and towers, but cannot hit anything within 5 blocks of it: keep soldiers in front of it. It also trains battering rams (40 planks, 40 wood, 10 iron, 30 food): right click an enemy wall, gate or building with rams selected to send them at it; they never attack soldiers, shrug off arrows and break gates fast |
| Tab | plan mode (also the Plan mode button at the top of the Build panel): what you place is a plan, marked out but not paid for or built. Plans show as a see-through model: violet while you cannot pay for it, cyan (pulsing) once you can. Right click a plan, with workers selected or not, to pay and start building it; select it for Start building and Remove plan (Delete) buttons |
| Shift+B | town blueprints (also the Blueprints button in the Build panel): a list of ready-made parts of a town for your faction and the ones you saved. **Place** picks one up: a see-through model of each of its buildings follows the cursor, violet or cyan as plans, red where one does not fit (the tool hint says which and why). Shift+T turns it a quarter; click to lay it down: its buildings are planned and started in a sensible order as the goods come in, by the workers you had selected and your automatic workers (Shift+click lays another). **Save part of a town** (type a name first, or it is called Blueprint N): draw a box round buildings of yours to keep them; your blueprints are kept for the next match. **Governor** lets your town governors build it too. Select a plan of a blueprint for **Remove the blueprint's plans** |
| O | place a gate (a barrier gate, 3 wood): a wall column whose bottom is a gate only your units walk through (draw a wall through it, or up to it) |
| I, ; | place a torch (1 wood) or a campfire (3 wood): from dusk to dawn they light the ground around them, so what stands there is seen and shot at as by day; a storm puts them out until it passes |
| (button) | place a lightning rod (6 stone, 2 iron): in a storm every bolt that falls within 14 columns of it runs down it into the ground, sparing the towers, trees and troops near it |
| (button) | place a market (80 wood, 30 stone): select a finished market of yours to buy or sell goods for gold, 50 at a time (Shift+click for five lots), from and into your storage nearest it; each lot you buy raises that good's price and each you sell lowers it, and prices drift back with time. Its Orders buttons set standing orders: per good a Buy below and a Sell above level, and the gold to keep (click for more, right click for less); the market then trades on its own (see [Market orders](rules.md#economy)) |
| (button) | place a well (12 stone, 4 wood): once dug, its bucket chain puts out what burns within 10 columns of it, 40% of the burning blocks each second, and leaves them too wet to catch again for 30 seconds, so a forest fire dies down before it runs through your wooden town |
| (button) | Reptilians, after Basking stones: lay basking stones (20 stone, 10 wood), a fire pit whose warmth keeps your cold-blooded units within 8 columns at full strength at night and in the hills |
| Y | wall tool (also the Wall button): drag a line for the selected workers to wall off, a column at a time, with wooden barriers at 1 wood a column (the first tier of wall: cheap, low and easy to knock down); columns with no room or that you cannot pay for show red; Shift keeps the tool for another stretch; right click or Esc stops |
| Upgrade button, U | with a wall or gate of yours selected: upgrade the stretch of that tier it stands in (every wall and gate joined to it, nearest first, as far as your goods go) to the next tier; Only this one (Shift+U) upgrades that column alone. A barrier becomes a wooden wall (4 high, 3 wood a column) that archers stand on, and that a stone wall (6 high, 10 stone, needs Masonry), much sturdier and faced on both sides once it is done, so it is three columns thick with battlements along both edges; gates go the same way, and a stone gate is a gatehouse as deep as the wall. Workers do the work (automatic ones by themselves, or right click the wall with workers), and the wall stands as it is until they are done. On a stone wall that has lost some of its facing the button reads Put the facing back (3 stone a column) |
| Upgrade button; U, or Ctrl+U where U trains | with a house, town hall, storehouse, barracks, smelter or farm of yours selected: upgrade it to a bigger, better building of its kind (large house, then manor; great hall, then castle keep, then citadel; warehouse; great barracks, then fortress; foundry; large farm). Its tooltip says what the new one does better. It grows from its middle onto the free, level ground round it, so leave room: the button reads "no room round it to grow" when there is none. Workers do the work while the building keeps working as it is. Plain U trains at a town hall or barracks, so there it is Ctrl+U. The citadel (13 by 13, with four corner towers and a great tower 23 levels high) and the fortress (10 by 9, a tower either side of its door) need Masonry and cut stone from a mason's yard. Their towers can be shot off one at a time, and when one of them falls its towers go over one after another onto whatever stands beside it, so keep your own houses and soldiers clear of an enemy's |
| Upgrade button, U | with a stone tower of yours selected: raise it into a great tower where it stands (90 cut stone, 30 wood and 10 iron, needs Masonry; 5 by 5, 15 high). It sees 22 columns, those posted on it aim better still, and they come up with it when it is done |
| /, \ | place a watchtower (30 wood; 3 by 3, 7 high) or a stone tower (60 cut stone and 20 wood, needs Masonry; cut stone comes from a mason's yard; 5 by 5, 9 high). On open ground it stands alone. With the cursor on a finished wall of yours, or right beside one, it snaps onto the wall, its middle on the line: the wall stands until the tower is done and is then part of it. A stone tower can be put over a watchtower the same way, and is raised into a great tower with its Upgrade button (above). A tower sees 14, 18 or 22 columns around it, and archers posted on it aim better (below) |
| Field hospital button | place a field hospital (40 wood and 20 food; 4 by 4; needs Field hospital, after Field dressings; no key: from the build panel only). Your units within 12 columns of it heal as at home: 2% of their hit points a second once 10 seconds out of the fight, and their wounds stop bleeding. Put one by the front |
| Listening post button | place a listening post (20 wood and 10 stone; 2 by 2; no key: from the build panel only). With fog of war on, units underground (in a tunnel or a cave, with rock over their heads) are not seen from the surface; a listening post shows you other players' units underground within 20 columns of it. Without one you see them only within 2 columns of one of your units, or within the sight of one of your units that is underground too |
| Right click a wall or tower of yours | with archers, mages or other ranged units selected, on a wooden or stone wall or gate, or a tower: they climb up and take posts along the edge of its top, one to a column, the nearest free columns to the one clicked (a stone wall holds a row on each side, a watchtower 8 and a stone tower 16). Up there they see and shoot a quarter further, lean out to shoot what stands at the foot of the wall, are out of reach of blows from the ground, and hold their ground; order them anywhere to bring them down. On a tower they also aim better: half (watchtower) or three in four (stone tower) of the shots they would miss in the dark or the rain land, and they hit the head more often |
| ' | bridge tool (also the Bridge button): drag from bank to bank for the selected workers to lay a level plank deck across deep water, a drop or a trench, 3 wood a column; columns with no room or that you cannot pay for show red, and nothing shows while the ends are not ground about level with each other; Shift keeps the tool; right click or Esc stops. Anyone walks over a bridge; Ctrl+right click one with soldiers selected (yours too) to knock that column out (see [Combat](rules.md#combat)) |
| Shift+X | ramp tool (also the Ramp button): with workers or sappers selected, drag from the foot of a cliff, a steep hill or a wall to its face, and they heap a ramp of earth up to its top, a level a column, 1 stone a block as it goes in. Green squares show where it goes; red ones have no room, and nothing goes up unless it reaches the top (2 to 10 levels up, about a column for each level, at most 16). Units walk up it; from a wall they climb down the far side when sent on. The enemy can use it too, and anyone can dig it away (see [Combat](rules.md#combat)) |
| Shift+K | ladder tool (also the Ladder button): with workers or sappers selected, drag from the foot of a wall, a tower or a cliff onto its face, and they raise a siege ladder against it, a rung at a time, 2 wood a rung. Two squares show its foot and the top it reaches, green if it goes up, red if not (something 2 to 10 levels up right beside the foot, nothing over the foot, wood enough). Units at its foot climb it onto the top, and from a wall they climb down the far side when sent on. Anyone up there can climb down it, and an enemy on the top beside it throws it down after 2 seconds unless your units hold the top too (see [Combat](rules.md#combat)) |
| Shift+M | undermine tool (also the Undermine button, shown with sappers selected): click an enemy wall, gate or tower and the selected sappers (up to 3) dig a mine gallery under it from outside, prop it with timber (4 wood a prop) and fire the props; 12 seconds later the wall comes down over it. The button counts the gallery dug, then the seconds the props have left. The defenders may hear the digging, and anyone of theirs who gets into the gallery spoils it (see [Combat](rules.md#combat)) |
| Shift+O | dam tool (also the Dam button): with workers or sappers selected, drag from bank to bank across water or a dug channel, and they build a dam of rammed earth from the bed up to the level of the higher bank, 1 stone a block as it goes in. Green squares show where it goes; red ones have no room, and nothing goes in unless the whole dam fits (at most 32 columns and 12 deep). It holds the water back, and units walk across on top; the enemy too, and anyone can dig it away and let the water through (see [Combat](rules.md#combat)) |
| Sluice button | with units of yours selected within 24 columns of a finished dam of yours: Open the dam's sluice takes the boards out of its deepest column (all but the top one, so the way across stays), and the water pours through into lower ground on the far side; Shut the dam's sluice puts them back (not while anyone is in the gap) |
| Right click a wall, gate or tower, with a siege tower selected | the tower rolls up to its foot (anyone's, yours too) and, left standing there, lets its bridge down onto the top after 3 seconds. Then send soldiers onto the top or past it and they climb through the tower. Its panel says what it is doing: rolling, letting its bridge down, or "bridge down onto the top"; any order to move brings the bridge up (see [Siege towers](rules.md#combat)) |
| Right click your ship | with units selected: they walk to the shore beside it and step aboard, 10 at most (see [Ships and docks](rules.md#ships-and-docks)). With a ship selected, a right click on water sails there and one on land sails to the shore by it and puts everyone aboard ashore |
| Right click an enemy boat | with your ships or schooners selected: they close on it, throw grapples and hold it fast, and their melee soldiers cross over, fight its crew on its deck and take it; a boat with no deck (fishing boat, bombard ship) gives up as soon as the grapples hold (see [Ships and docks](rules.md#ships-and-docks)) |
| Put ashore button | with ships of yours selected (it shows how many are aboard): they sail to the nearest land and put everyone aboard ashore |
| Sea watch button | with warships of yours selected (schooners, bombard ships, a taken pirate sloop): turns sea watch on (they keep station where they are and fight enemy boats on their own, pulling back to a dock when badly hurt) or off. Alt+right-click water with them selected to patrol there and back, or one of your boats to escort it (see [Ships and docks](rules.md#ships-and-docks)) |
| Blockade, Raid, Support army buttons | with warships of yours selected: click a harbour to blockade it, the enemy shore to raid it, or one of your armies to support it from the water; the warships go on sea watch with that goal (see [Ships and docks](rules.md#ships-and-docks)) |
| Go fishing button | with fishing boats of yours selected (it shows how many are fishing): they sail out to open water, fish and bring the catch home to their nearest dock, again and again (see [Ships and docks](rules.md#ships-and-docks)). Right-click one of your docks with them selected to fish from that one |
| Right click your dock | with schooners of yours selected: they ship goods between their nearest dock and that one, back and forth, filling the Keep stocked rules of the storage by each dock from the storage by the other (see [Ships and docks](rules.md#ships-and-docks)) |
| L | lay a road: click where it starts, then where it ends (Shift carries on from there) |
| U | train at the selected building: a worker at a town hall, a spearman at a barracks (its panel has a button for each unit it trains) |
| P | repeat at the selected building: each unit it finishes is queued again once there are goods for it and a minute's food to spare |
| Shift+P | rebuild orders on or off (also the top bar's Rebuild button): your destroyed buildings are cleared and put back where they stood by your automatic workers, once no enemy is near and you can pay; a pale ghost marks each one waiting (see [Automation](rules.md#automation)) |
| Shift+U | with your town hall selected: its governor's mode steps off, zones, on (also the Off, Zones and On buttons in its panel); Ctrl+Shift+U steps its focus growth, army, defence (also the Growth, Army and Defence buttons; picking one with the governor off turns it on). The hall's panel says in a line what the governor is doing and why ("Saving for a house: housing is nearly full: 8 more wood (you keep it in reserve)"), and its Keep in reserve buttons (food, wood, stone, iron ore, gold: click for more, 0, 50, 100, 200, 500; right click for less) set the goods your governors never spend. The governor runs the town for you: idle workers there go automatic, houses, farms and the buildings of its focus go up and, with goods to spare, are upgraded one at a time, once you have Roads its storehouses, work sites and your other towns are joined to the hall by road out of spare stone, workers and soldiers are trained, and the techs its focus needs are recommended to you in an alert. In Zones mode it builds only inside the zones you paint: the hall's Paint zones buttons (Homes, Farms, Industry, Military, Wall, Keep clear, Rub out) start a tool that drags out a zone of that kind on the ground, up to 64 columns a side, and stays on for the next (right click or Esc to stop). Your zones show on the ground, in their kind's colour, while a town hall of yours is selected or the tool is on (see [Automation](rules.md#automation)) |
| J, Shift+J | make the selected workers or caravans automatic, or stop (an automatic caravan picks its own trade route); Shift+J does it for all your workers and caravans, and those trained later (see [Automation](rules.md#automation)). With casters selected and no workers, J switches their **auto-cast** (also the Auto-cast button among their spell buttons; on from the start): they cast chasms, floods, sleeps, darkness and runes of warding on their own at good moments and hold a spell that would be wasted, and the Auto-cast button's tooltip says why they last cast or held one (see [Auto-cast](rules.md#automation)) |
| Ctrl+J | work priorities menu (also the top bar's Priorities button, and Work priorities in a worker's panel): on the left pick the default list, the selected workers or any one worker; on the right move each kind of work up or down, take it off, or add one back. The default list is for new workers and every worker without a list of its own; "Use the default list" drops a worker's own list, "Put every worker on it" does that for all of them (see [Work priorities](rules.md#automation)). Its **Take cover** button (on from the start) has your automatic workers run from enemies to a safe town hall or storehouse and go back once it is safe; the unit panel says "taking cover at the ..." (see [Take cover](rules.md#automation)) |
| V | stance of the selected soldiers, in turn: aggressive, hold their ground, retreat when hurt |
| Ctrl+M | the selected hive units that are badly hurt molt (also the Molt button; Deepfolk, needs Molting): each stands still and heals back to full over 15 seconds, then stays soft for 30 (no armour, hit half as hard again, slower) (see [Combat](rules.md#combat)) |
| Ctrl+B | the selected units throw a smoke bomb at their feet (also the Smoke bomb button; Clan Kage's kunoichi, shinobi and shuriken throwers, needs Smoke bombs; one bomb for each group standing together): for 8 seconds a cloud hangs 3 columns round, nobody in it is seen by the enemy through the fog and nobody in it fights or is fought, so you can walk them out of a losing fight; then each thrower needs 45 seconds (see [Clan Kage](rules.md#clan-kage)) |
| Ctrl+Shift+D | dig in (also the Dig in button; every faction's foot soldiers that fight, no tech): the selected soldiers stop and each throws up a field work where it stands, facing the enemy soldiers in sight (or the way you look): stakes (6 seconds) that hurt riders and beasts running onto them and break their charge, a trench (10 seconds) that takes 40% off shots and blasts at those in it, a barricade (8 seconds) that takes 30% off shots and 15% off blows at those behind it, or a camp (12 seconds) where your units rest and heal as at home. By itself it picks the work that suits the enemy; the Works button beside it picks one (suited, stakes, trench, barricade, camp). A soldier sent off leaves its work half done; dig in by it again to finish it (see [Field works](rules.md#field-works)) |
| Ctrl+F | the selected units scatter caltrops at their feet without stopping (also the Caltrops button; Clan Kage's kunoichi, shinobi and shuriken throwers, needs Caltrops; one patch for each group standing together): for 60 seconds every enemy on them, 2 columns round, loses 3 hit points a second and limps at half pace for 4 seconds after. Your own units walk over them unharmed, and under the fog of war the enemy does not see them, so scatter them on the run and whoever gives chase limps; then each scatterer needs 40 seconds (see [Clan Kage](rules.md#clan-kage)) |
| Ctrl+T | blinding dark (also the Blinding dark button; Clan Kage's shadow casters, needs Blinding dark): click a spot up to 10 columns from a ready caster and it casts a pall of darkness there for 12 seconds, 4 columns round. Enemies in it see nothing further than 2 columns, so their archers cannot shoot out of it; your units see in it as ever, and it counts as shadow. 20 mana, then the caster needs 60 seconds (see [Clan Kage](rules.md#clan-kage)) |
| Ctrl+R | curse of ruin (also the Curse of ruin button; Clan Kage's shadow casters, needs Curse of ruin): click an enemy building up to 10 columns from a ready caster and it curses it for 30 seconds: every hit on it deals 50% more and its owner cannot repair it. 25 mana; the caster then waits 60 seconds |
| Ctrl+Q | enchanted sleep (also the Enchanted sleep button; the Fey's enchanters, needs Enchanted sleep): click a spot up to 10 columns from a ready enchanter and up to 12 enemy units within 3 columns of it fall asleep for 10 seconds: they lie where they are and neither walk, fight nor work, until the time is up or something hurts them. Heroes, ships and machines do not sleep. 30 mana; then each enchanter needs 60 seconds (see [The Fey](rules.md#the-fey)) |
| Shift+N | bring down the roof (also the Bring down the roof button; the Dwarves' sappers, needs Bring down the roof): click a spot in a tunnel or cave up to 8 columns from a ready sapper, more than 2 from where it stands, and the roof there comes down on whoever is under it |
| Ctrl+O | rune of warding (also the Rune of warding button; the Dwarves' runesmiths, needs Runes of warding): click a spot up to 8 columns from a ready runesmith and it carves a rune of warding there for 15 seconds, 3 columns round: blows and shots landing on your units (or an ally's) on it deal 35% less. 25 mana; each runesmith then needs 50 seconds |
| Ctrl+L | the selected enchanters weave illusions (also the Glamour button; the Fey's, needs Glamour): each weaves 3 illusory sprites round itself for 15 mana. The enemy cannot tell them from the real thing, but they strike for nothing and fade at the first blow or after 20 seconds; yours shimmer pale. Then each enchanter needs 40 seconds (see [The Fey](rules.md#the-fey)) |
| Ctrl+P | Fairy path (also the Fairy path button; the Fey's, needs Fairy paths and two finished fairy rings): click one of your fairy rings, and the selected units standing within 3 columns of another of your rings step through it and out of that one at once, up to 12 a ring, 2 mana each. The ring they went through then rests 30 seconds; its panel says when its path is open again (see [The Fey](rules.md#the-fey)) |
| Ctrl+H | shadow step (also the Shadow step button; Clan Kage's shadow casters, needs Shadow step): click a spot you have seen, up to 80 columns off, and the caster takes itself and up to 7 of the selected units within 5 columns of it through the shadows to there at once. Both ends must be out of the daylight (dusk, night, underground, under trees, or in the shadowed wilds); the hint says why a spot will not do. 30 mana, then the caster needs 90 seconds (see [Clan Kage](rules.md#clan-kage)) |
| Ctrl+N | sabotage (also the Sabotage button; Clan Kage's kunoichi and shinobi, needs Saboteurs): click an enemy building and the ready saboteurs selected slip up to it and work 6 seconds while no soldier of its owner's stands within 3 columns; then it trains, researches, smelts and makes nothing for 45 seconds and a quarter of the goods in it spoil. Not walls, gates, towers or bridges. Each saboteur then needs 60 seconds (see [Clan Kage](rules.md#clan-kage)) |
| Ctrl+K | climb (also the Climb button; Clan Kage's kunoichi, shinobi and shuriken throwers, needs Wall climbing): click the top of a wall, gate, tower or cliff 2 to 10 levels high and the selected climbers walk to the foot of it and climb its face, a second a level, with no ladder; click the ground under one to climb down. Up on a wall they fight from there, and sent on they climb down the side they are going to. One that is hit while climbing lets go and fights (see [Clan Kage](rules.md#clan-kage)) |
| Ctrl+D | cut road (also the Cut road button; Clan Kage's kunoichi and shinobi, needs Cut roads): click a road and the ready cutters selected walk onto it and work 5 seconds while no enemy soldier stands within 3 columns; then the road 2 columns round them is torn up into stone rubble, walked at half pace until workers clear it and the road is laid again. Each cutter then needs 30 seconds (see [Clan Kage](rules.md#clan-kage)) |
| Ctrl+Shift+F | light a firebrand for each selected soldier (also the Firebrands button, shown while a troll is in sight near them or a brand is lit; every faction, 1 wood each): for 60 seconds their blows sear, and a seared troll's wounds stop closing for 10 seconds; rain or wading puts them out (see [City-states](rules.md#city-states)) |
| Ctrl+W | push the selected soldiers on a forced march (also the Forced march button; Settlers, needs Forced march): for 20 seconds they march half as fast again, keeping their orders, then they are winded for 20 seconds, walking at 70% and striking at 75%; each can be pushed again 90 seconds after it set off (see [Combat](rules.md#combat)) |
| Ctrl+C | the selected war drummers beat the charge (also the Beat the charge button; Orcs, needs War drums): for 6 seconds your units within 14 columns of a drummer run 40% faster and their first blow lands half as hard again, then the drum needs a minute; rivals within 40 columns see a drumming drummer through the fog (see [Combat](rules.md#combat)) |
| Ctrl+E | ring the watch bell of the selected town hall of yours, or of your first one (also the Ring the bell button on the hall's panel; Settlers, needs Watch bell): your workers within 24 columns of it are called to arms for 40 seconds, defending the town with blows twice as hard and never breaking, then go back to work; the bell then rests 2 minutes from the ringing (see [Economy](rules.md#economy)) |
| Ctrl+S | with your beast pen selected (Orcs, needs Beast pens): drag a line and the beasts kept in it burst out as a stampede along it, trampling and knocking down the enemies in their way and smashing wooden barriers (also the Stampede button; Let the beasts out frees them). Right-click your pen with tamed wolves or boars selected to pen them (see [Beast pens and the stampede](rules.md#beast-pens-and-the-stampede)) |
| Ctrl+G | with your crystal lens selected (needs Crystal lens, a discovery tech): click anywhere on the map and the lens shows 30 columns round that spot through the fog for 20 seconds, for 25 mana; then it needs 3 minutes (also the Gaze button) (see [Discovery techs](rules.md#discovery-techs)) |
| Ctrl+V | the selected line infantry raise a shield wall, or lower it (also the Shield wall button; needs Drilled ranks): they stand still, and arrows and charging riders from the front do little (see [Combat](rules.md#combat)) |
| Ctrl+X | fell tree tool (also the Fell tree button; needs Better tools): with militia selected (Orcs and Deepfolk: workers), press on a tree and drag the way it should fall, then let go. They fell it that way: units under it take heavy damage, buildings are hit, and a trunk landing across a gap or stream of one or two blocks lies there as a log bridge. Squares show where it comes down (see [Economy](rules.md#economy)) |
| Ctrl+Z | sound for ore tool (also the Sound for ore button; needs Better tools): with foremen selected (Orcs and Deepfolk: workers), click a spot. After 8 seconds there every ore, coal, gold and crystal block within 12 blocks, however deep, shows through the ground as a glowing cube in its colour: orange iron ore, dark grey coal, yellow gold, pale blue crystal. A ring of squares shows the reach |
| Ctrl+I | set fire tool (also the Set fire button): with workers or soldiers selected, click a tree. One walks to it and after 3 seconds it catches; in dry weather the fire spreads through the trees round it with big flames and smoke. The trunk of the tree under the cursor is marked (red in the rain, when nothing catches). Burnt trees leave black charred stumps that workers dig for charcoal (coal); see [Forest fires](rules.md#forest-fires) |
| Shift+V | hand the selected soldiers to the governor of your nearest governed town hall (also the Defend the town button): they become its town guard and defend the whole town, chasing raiders you can see within 24 columns of the hall; while the town is quiet their archers man the town's towers and the rest walk rounds of the town (see [Automation](rules.md#automation)) |
| Evolve buttons | in the selection panel, for your units with the experience (they have a gold ring under them): a button per form evolves the selected units of that type into it, and Auto picks the form that type takes on its own (see [Evolution](rules.md#evolution)) |
| Hero skills | in the selection panel, for a hero of yours: its hero level; when it reaches a level (a ring under it, an alert), a button per skill offered learns that one for good, and Auto skills lets the game pick for all your heroes by the fight each is in (see [Hero levels and skills](rules.md#hero-levels-and-skills)) |
| Hero tactics | the hero row's last button sets how boldly the selected heroes fight on their own: Steady (the default), Bold, Cautious or Tactics: off. A hero with tactics goes for enemy heroes and bosses it is a match for and leaves the rest to your army, finishes off the wounded, helps your other heroes, and pulls out to heal before it falls, coming back once fit. Any order you give it comes first (see [Hero tactics](rules.md#hero-tactics)) |
| Hero duels | a melee hero with tactics on calls out an enemy hero it can beat, and answers a call if it is a match; a gold ring marks the duel, which the two fight alone. Its unit panel says when it is in one. A move or stop order walks it out, yielding the duel and costing your soldiers there heart; set tactics to off to keep a hero out of duels (see [Hero duels](rules.md#hero-duels)) |
| Hero relics | a hero bears up to three relics: walk it over one lying on the ground to take it up. Their icons turn over its head and the selection panel's hero line lists them, with what each hero relic's power does and when it is ready. With Auto skills on, your idle heroes go for relics lying near them on their own (see [Hero relics](rules.md#hero-relics)) |
| Beaten, Ride, Recruit | Orcs only: the top bar's Beaten button selects your next beaten monster (it has a gold ring under it); in its panel, Ride has the nearest spearman climb on and become a wolf rider, and Recruit makes it one of your units at half its hit points; you keep at most 6 tamed beasts, and any more you beat are killed (see [Monsters and taming](rules.md#monsters-and-taming)). With units selected near a cleared den, the Orcs' panel has a button to make the den a wolf lodge, and the Settlers' a button to make the selected spearman nearest it a Wolfheart (see [Cleared dens](rules.md#cleared-dens)) |
| Ransom, Put to work, Win over, Let go | with your prisoners selected (rival soldiers who gave up while routing; they kneel, then are marched to your town hall with their hands bound): Ransom has their side pay half their cost, Put to work has them haul wood and stone (the default after 30 seconds held), Win over makes them yours after 45 seconds, Let go sends them home. With your own captured soldiers selected, Buy back pays their ransom; or walk soldiers up to them while no guard is near to free them (see [Prisoners and ransom](rules.md#prisoners-and-ransom)) |
| Befriend a beast | Elves only, needs Friends of the wood (after Basic magic): right-click a wild wolf, boar, elk or shade stalker with druids selected and the nearest walks up, sets out food and sings it over to your side (the beasts of the wood leave your druids be); the work priorities panel's Befriend beasts switch has idle druids do it on their own (see [Befriending beasts](rules.md#befriending-beasts)) |
| Town buttons, Hire | the top bar has a button per city-state's town saying who holds it; it (or clicking the town) selects the town, whose panel shows its totem and guards and, for its holder, has a Hire button per mercenary. Right-click the totem with soldiers to break it and take the town; the troll bridge's panel shows its toll, what it took for you and any feud with you, the centaur camp's how far its scouts show its holder the land, and the merfolk cove's how much more its holder's fishing huts catch (see [City-states](rules.md#city-states)) |
| Right-click the dusk tree, `,` | once its warden is gone: battle priests heal the tree and one gets the Dusk Staff (a bearer that dies drops it, or its relic, where it fell: walk a unit over it to pick it up); Orc fighters hack it down instead. With the staff's bearer selected, the Dusk Bloom button or `,` heals every ally near it (see [The dusk tree](rules.md#the-dusk-tree)) |
| Shift+Y | with a mage selected (also the Earth Wall button in the selection panel): drag a line of up to 8 columns and let go, and a ready mage raises a wall of earth along it, walking into range first: the mage plants the staff and hauls, a light runs the line from the mage's end and the ground heaves up behind it, and when its time is up it slumps back into the ground in a cloud of dust. Every spell costs mana (its button says how much, and is greyed out while you have too little). Green squares are where earth rises; red ones have a unit, a building or water on them (see [Terrain magic](rules.md#terrain-magic)) |
| Shift+' | with a mage selected (also the Ice Bridge button in the selection panel): drag from bank to bank across water and let go, and a ready mage freezes a level way of ice across, three columns wide and up to 16 long, walking into range first. Green squares are where ice forms; red ones have something in the way. Units on the ice slide: they are slow to get going and to stop. Dark cracks show on it in its last 5 seconds before it melts (see [Terrain magic](rules.md#terrain-magic)) |
| Shift+Z | with a mage selected (also the Chasm button in the selection panel): drag a line of up to 8 columns and let go, and a ready mage opens the ground along it 3 blocks deep, walking into range first. Green squares open; red ones have a building, water or no natural ground under them. A crack of light runs the line and the ground caves in behind it: whoever stands there goes down with it and is stuck until the ground comes up again under them, 30 seconds later, and lifts them out. With several mages selected, up to 3 ready ones cast together: each extra one makes it a column wider and 4 longer |
| Shift+L | with a mage selected (also the Grow Forest button in the selection panel): drag a line of up to 8 columns and let go, and a ready mage grows full-grown trees along it, one on every other spot, walking into range first. Green squares are where a tree grows; red ones have a building, water, a unit or something in the way. Trunks stop arrows and block the way, and the trees stay (fell them for wood like any tree). With several mages selected, up to 3 ready ones cast together: each extra one adds a row of trees on the gaps of the first and makes it 4 longer |
| Ctrl+Y | with a marsh shaman selected (the Reptilians; also the Flood button in the selection panel): drag a line of up to 8 columns and let go, and a ready shaman turns its soft ground into a pool a block deep for 40 seconds, walking into range first. Green squares flood; red ones are stone, a road, a building or would let the water run off. Everyone else wades it at 70% of their pace; your brood swims it at full pace, heals twice as fast in it and lies hidden in it. With several shamans selected, up to 3 ready ones cast together: each extra one makes it a column wider and 4 longer |
| K | open the tech tree: click a tech to research it at your town hall; Shift+click, or click one that cannot start yet, to add it to the research queue with the techs it needs, and right-click a queued tech to take it out (see [Research queue](rules.md#research-queue)) |
| . | select your next idle worker and look at it (as the Idle workers button does) |
| Shift+. | select your next idle building (a town hall, barracks, dock or workshop training nothing, not on repeat or run by a governor) and look at it (as the Idle buildings button does) |
| F3 | hide or show the minimap |
| F10, Save button | save the match, to carry on with it later from the start screen's Saved games (Continue); a match also autosaves every five minutes (see [Saving a match](rules.md#saving-a-match-and-carrying-on-with-it-later)) |
| F4, F5 | open or close the key hints along the bottom (the Controls tab under the minimap) and the build menu on the left (the Build tab); the build keys work with it closed, and both tabs remember whether they were open for your next match |
| F2 | select all your combat units, leaving workers, caravans, carts, the town guard and scouts exploring or patrolling an area out (as the Army button does) |
| Shift+F2 | select your soldiers set to defend a town, the ones guarding a town hall (as the Town guard button does) |
| Ctrl+F2 | select your scouts, the units exploring or patrolling an area (as the Scouts button under the Army button does; it shows once you have any) |
| F9 | the selected soldiers explore on their own (also the Explore button in the selection panel): they walk to ground you have never seen, keep away from enemies and lairs you know of, run from whatever chases them and never stop to fight, and report each enemy town, lair and city-state they find (a gold "Scouts found ..." alert; several finds share one line, whose tooltip lists them and whose clicks look at each in turn). Press again with them all exploring to stop them; they join the army again (see [Combat](rules.md#combat)) |
| Shift+F9 | patrol an area (also the Patrol an area button in the selection panel): with soldiers selected, drag out an area on the ground and let go (Shift keeps the tool for another). They walk rounds of its corners and the middles of its sides, fighting what they meet; its edge shows on the ground in light blue while they are selected. Press again with them all patrolling an area to stop them |
| Ctrl+A | your faction's power (also the power button on the top bar, which shows its charge once it starts filling): once it is charged and the match is 8 minutes old, click a spot you see and it comes down there after a warning ring every player sees. Ctrl+Shift+A, or Auto beside the button, calls it by itself on the biggest fight once charged (see [Faction powers](rules.md#faction-powers)) |
| Ctrl+Shift+G | your faction's grand spell (also the grand spell button on the top bar): once you have the mana, a caster and the match is 6 minutes old, click a spot you see within 24 columns of a caster; it channels the spell while every player sees its ring, and it lands unless the caster is struck down first. Ctrl+Shift+H, or Auto beside the button, casts it by itself on the biggest fight (see [Grand spells](rules.md#grand-spells)) |
| F8 | the selected soldiers form an army (also the Form an army button in the Army rows of the selection panel); with some of them in an army already and the rest in none, the rest join it. With one army selected, its rows give it a goal, each clicked on the map (Attack a town, Hold a place, Guard a road with a click on each end, Raid caravans, Defend the towns, Guard caravans, Clear the lairs, Hunt bounties (it goes after the wanted monsters near where it waits that it can beat, see [Bounties](rules.md#bounties)) or, in a match won by holding the sites, Take the sites with a click where it waits, Set an ambush with a click on the trap: it hides in cover nearby, holding its fire, and strikes together once the enemy is well inside, the panel saying how many lie hidden, Waylay them with a click on the ground it watches over: it picks its own trap there, on the way the enemy would come or where it has seen them walk, and moves it when found or when they walk elsewhere, or Stand down; the goals wrap onto as many rows as the panel needs. The panel's headline says what the army is doing, and the lines under it why. The Style row sets how it fights in one click: Smart (its own judgment in everything, as a new army), Cautious, Aggressive, Hold the line or Manual (no judgment of its own), the line under it naming the style, or "Your own mix" once you change a part, and what it has on. More opens the fine controls a style sets, and they stay open until you close it: its judgment (Siege plan: attacking a walled town it picks a breach and sets its rams, catapults, ladders and siege towers to it, archers covering, and pours through once it opens; off, each soldier finds its own way in; Way in, beside it: its choice (it picks how to get in by what it has and sees, the towers first with catapults, over the wall with a siege tower or sappers, under it with burrowers, or through the weakest and least defended stretch, and tries another way when one fails, the panel's Way in line and an alert saying why) or a way you pick (break through, over the wall, under the wall, towers first), right click stepping back; Adapts: it reads the enemy in front of it and fights to suit, spreading out against area attacks, bracing for a charge of riders, sending its riders after casters and engines, rushing archers, keeping its archers away from slow foes and ganging up on a great monster, the panel naming the tactics it fights with; off, Adapts: off; Learns: it meets the troops of a rival that did most of the killing among your soldiers sooner the next time it faces that rival, the panel's Learned line saying what it remembers and what it does about it, and an alert the first time an army fights that way; off, Learns: off; Swaps wounded: in a long fight a soldier at the front down to half its health changes places with a fresh one and rests behind a healer, at a field hospital or a few steps back until it is fit, the panel saying how many rest; off, Swaps wounded: off; Holds reserve: an army of 12 or more holds back its riders and other soldiers faster than its line (a quarter of it at most) behind the main body, and once the enemy is drawn into the fight or the line is worn down, sends them round the enemy's flank or rear to fall on them with drums, the panel's Reserve line saying what the reserve does, a gold flag and a trail of gold chevrons on the ground marking where it goes, and a gold shock ring bursting over the enemy it strikes; a stronger enemy coming has it back in the line, and Aggressive and Manual armies hold none; off, Holds reserve: off; Read the battle, below), how it fights (Formation, Stance, Fall back at 25, 50 or 75% of its strength, its losses (Keep strength: the buildings rallied to it train its losses again, Counter: kept up to strength, its losses trained again as the kind that beats the enemies you have met (seen lately, or, if it learns, that kept killing your soldiers; spearmen against riders, riders against archers), the panel and an alert saying what and why), and Read the battle (with its judgment): it falls back to regroup at a safe town hall, tower or healer when outmatched or losing and goes back in when the odds are better; off, it fights on; and Answers calls: when another of your armies is losing, pinned or has fallen back, it calls for help with a horn and an alert, and this army, if it is free and near enough, weighs whether it would get there in time and win, then marches round to the enemy's rear or flank, falls on them and goes back to its goal once the fight is won, the panel saying who it came for and when it gets there, a gold flag marking where it comes round, and the army calling saying who is coming or why none is; off, it keeps to its own goal), and its battle plan (No plan, Cautious, Aggressive, Hold the line, and Edit rules, which opens the plan's "when this happens, do that" rules in a panel of their own beside the selection panel, each part a click to step through, Up, X and Add a rule; the army panel says which rule it acts on). The battle calls (Charge!, Retreat, Abilities) stay under the styles; Select all of it selects its stragglers and healing too, and Leave it takes the selected soldiers out. With soldiers of two or more armies selected, Join forces makes their armies fight as one: an attack on a town given to one of them goes to all, each takes a side of its own, they wait for each other and strike together, and one losing a fight is sent help; Fight alone, with one army selected, takes it out again. The General row puts the selected army Under the general (again to take it out) and, once a general is at war or the army is under it, picks the general's strategy for all the armies under it: Defend our lands, Wear them down, or Take a town with a click on the town; Dismiss stands the general down. The General line under the army says what the general is doing and why, and its news comes as alerts. An order you give one of its armies yourself takes that army out of its command. A red flag marks its goal. A building of yours that trains has a Reinforce button that steps through your armies: what it trains joins that army and walks out to it (see [Armies](rules.md#armies)) |
| F6 | the empire panel (also the Empire button): every town hall of yours with its governor's focus and mode, people, housing, food and what it is building and training; change a town's focus or go to it, and look at the best sites for a new town, which are marked on the map while it is open or the build tool places a town hall (see [Automation](rules.md#automation)) |
| Ctrl+1..9, 1..9 | assign a control group, recall it (press twice to centre the camera on it) |
| Space, - and + | pause (orders still work), slower and faster: 0.5x, 1x, 2x, 4x. In a networked match Space calls one of your 3 pauses for everyone or ends anyone's pause, and the speed is fixed (see [Multiplayer](rules.md#multiplayer)) |
| Enter | in a networked match, talk: opens the chat line at the bottom left; Enter sends to everyone, Esc closes it. Messages show over the map in the sender's colour for 20 seconds, a spectator's in grey marked "(watching)" (see [Multiplayer](rules.md#multiplayer)) |
| ` (hold) | unit badges over every unit you can see, at any distance: a small square in its side's colour with what it is drawn on it (see Unit badges below) |
| F12 | sound on, quiet or off (also the Sound button under Surrender and Save at the top right); kept for the next match and the next time you play |
| F1 | Encyclopedia: every unit, building and tech, opened on your faction (also the Encyclopedia button beside Options; in test mode F1 hides the test panel instead); Esc shuts it |
| F11 | Options (also the Options button beside Sound): volume, graphics, camera and hotkeys; Esc or F11 shuts it |
| F7 | detailed units on or off: near the camera, Settlers workers, spearmen and archers are drawn finer and swing their arms and legs as they walk and fight (a prototype; see the README) |
| PgDn, PgUp, Home | height slice: hide every layer above a cut to see tunnels and caves; Home turns it off |
| End | height slice cut just over your selected units underground (with none selected, over the cave under the camera), also the Below button in the height slice panel; again turns it off (see [Sealed vaults in the deep caves](rules.md#sealed-vaults-in-the-deep-caves)) |
| T | terrain tool, for trying things out (not in matches from the start screen): left click digs a block, right click places stone (T or Esc to leave) |
| X | tunnel tool: the selected sappers dig to the block clicked, a level up or down each column; click a building to dig just under it so that part of it falls in (Shift+click digs another; right click or Esc stops) |
| Z | dig tool (also the Dig an area button): drag out an area for the selected workers and sappers to dig out, [ and ] for how many levels deep (below the ground where the drag starts); started on a cave's floor with the height slice on, it digs a room out of the cave from that level down, leaving the rock over it; Shift keeps the tool for another area; right click or Esc stops |

The HUD shows the goods in your storage (food, wood and stone from the start; every other good, such as iron, crystal, gold, planks and cut stone, from the first time you have any; herbs while you hold some; while you hold herbs your healers heal twice as much, see [Combat](rules.md#combat)), your mana (the violet drop: what spells cost, channelled from crystal at a shrine, see [Economy](rules.md#economy)) and your population over housing (each beside its picture; hover for its name), food a minute beside the food (the food gathered in the last minute; units eat nothing once trained), the game clock, the tech
being researched, the tech tree, automatic workers and speed buttons, the Idle workers and Army buttons (and the Idle buildings, Town guard and Scouts buttons once you have any, and the Battles button once you have fought a battle: just after one it says how it went, in green, red or gold, and opens its report, with the losses, who stood out, what your armies decided and a suggestion or two each with a button that does it; otherwise it opens Past battles, the match's reports to read again; Battle reports in the Options panel or the switch on the report turns the after-battle alert off, see [Battle reports](rules.md#battle-reports)) and alerts under the top bar on the left, just right of the build menu while it is open so they never cover it (click an alert to look there, or a research recommendation to open the tech tree on that tech; right-click it to dismiss it), a button per city-state town under its middle once you have found the town or someone holds it (who holds it; click to look at it; with many towns and rivals, or a narrow window, these buttons wrap onto more rows between the panels on the left and the corner buttons on the right, and the top bar's buttons onto a second line, rather than running off the screen), the Allies button first among them in a team match (call your allies to attack or hold a spot you click, or to your town, ask them for goods or send them yours, and answer their calls; gold while one calls on you; see [Allies](rules.md#allies)), a truce button per rival beside them (offer a truce, accept theirs, take an offer back or break a truce off; see [Truces](rules.md#truces)) and a trade button per rival just after its truce button (offer a trade deal, accept theirs, take an offer back or end the deal; with a deal on, right-click their town hall with caravans selected to trade there; see [Trade deals](rules.md#trade-deals)) (see [Alerts and idle workers](rules.md#alerts-and-idle-workers)), build buttons on the left (a building you lack the
tech for says which tech it needs; the Build tab or F5 closes them), the height slice slider, the minimap in the bottom right corner (below) with
the Controls and Build tabs under it (Controls, or F4, shows the list of keys along the bottom; it starts closed, and a tool's own hint shows either way) and what is selected: a unit's hit points,
what it is doing, its load and morale, its level and experience and what its type is about, or a
building's health, progress, goods, workers and training queue (with train buttons and a repeat
button); a storehouse or town hall of yours has a Keep stocked button per good for its supply rules (click
for more, right click for less; see [Supply rules](rules.md#automation)). Units that can evolve get a row of evolve buttons per type (hover one for what the form gains
and gives up). You can see what a worker brings home: a log or
planks on the shoulder, food in a sack, cut stone or iron in both arms, and what it digs in a basket on its back (from far
off, a box in the goods' colour).
Soldiers go up a ladder hand over hand, one behind the other, and heave themselves over the top; archers climb to their
posts; and anyone sent over a ledge jumps down off it. A unit that has climbed counts as up there from the moment it
starts, so its fight can begin a second or two before you see it arrive.

Soldiers have things to do between fights, and they tell you something: one on a knee winding linen round an arm is
hurt and out of the fight (the bandage stays on until the wound has healed), torches lit on the way to a building mean
it is undefended and will burn, and those left with nothing to do stand easy, talk, drink and whet their blades until you
select them.

Water a block deep can be waded: soldiers push through it to their waists, slower than on land, with their weapons held up
out of it, and drip on the far bank. The Reptilians and the merfolk lie down in it and swim. A fight in the water throws it
about and clouds it with blood.

Boats are worked by their crews: sails go up when a ship gets under way and are furled where it lies to, swing round with
the wind, and the hull heels and pitches in the swell. A bombard ship is thrown back by its own shot and its gunners carry
the next stone round to the muzzle; a fishing boat throws its net out and hauls it in full of fish. A ship sunk takes a few
seconds to go down, its mast over the side and everyone aboard in the water: they are lost with it.

**The action camera** (`src/Sim/ActionDirector.cs` picks, `game/scripts/ActionCamera.cs` films; Shift+C or the
**Action cam** button beside Encyclopedia) hands the camera to the game, for watching fights that run themselves or a
replay. Twice a second it looks over the match for the best moment to watch: the biggest fight going on (units of two
hostile sides trading blows, weighed by how many are fighting, the heroes and bosses among them and the dead of the
last few seconds), a siege (walls, gates, towers or a town hall being hit), heroes of two sides fighting in the same
place (a hero duel), a boss winding up a move, a faction power coming down, a grand spell being channelled and
landing, a harpy carrying a soldier off, or a mine's props burning under a wall. It glides there and frames the moment,
low and close on a boss or a duel, higher over a power's ring, and slowly circles it, following the fight as it moves.
It holds a shot at least 5 seconds; a fight half again as big cuts in after that, and after 22 seconds anything half as
good does, for a change of scene; a boss's wind-up or a power coming down cuts in at once. A fight that has gone quiet
is watched 3.5 seconds more, then it moves on, or circles where it is until something starts. Cuts to somewhere far
swoop up over the land and down again, each from a new side. A caption at the foot of the screen says what it watches
("Battle: 14 fighting", "Boss: Stone giant winds up", "Faction power: Crack the Earth", "Hero duel: Marshal"). The
camera is yours again the instant you move it (a camera key, the window's edge, the middle mouse button, the wheel,
the minimap, an alert, a control group pressed twice) or give an order; it never turns on by itself. With fog of war it
shows only what you can see; in a replay or as a spectator it sees everything. It only watches: a match plays exactly
the same with it on or off.

**The minimap** (`game/scripts/Minimap.cs`, F3 hides and shows it) is the whole map from above, as you know it: the
land in the colour of its top block (grass, sand, water, woods, stone, roads and roofs), lighter where it is high and
shaded on slopes. With fog of war, ground you have never seen is nearly black (the lie of the land just shows, as in
the world) and ground you saw before but cannot see now is dimmed. Buildings are squares and units dots in their
player's colour, only where you can see them (your selected units are white); a white outline shows the ground the
camera looks at, and each new alert flashes a ring where it happened for 5 seconds. Left click or drag on it to move
the camera there; right click to send the selected units there keeping their shape, Ctrl+right click to attack-move
them, as on open ground. The land is redrawn a few rows a frame, so digging, building and the fog show within a
fraction of a second.
**Unit badges.** A small square badge in its side's colour shows what a unit is: a pick for workers, a spear for
line infantry, a shield for heavy infantry, a bow for archers, a horse for riders, a shovel for sappers, a star
for casters, a bomb for siege, a paw for monsters, a purse for caravans, a wheel for carts, an anchor for ships and
wings for flyers; the forms units evolve into have a gold rim. With the camera pulled far back every unit you can
see has one. At the usual playing distance a smaller one comes up over each unit fighting, so the spears, bows and
horses of a busy fight can be told apart and which side each is on, while the rest of the map stays clean; it fades
a few seconds after the unit last struck or was struck. Holding ` shows them over everyone at any distance, and the
Options panel's Unit badges sets when they show.

A soldier with a veteran rank wears gold chevrons over its head, one a rank (a Champion's paler gold); when it rises
a rank they pop up larger, a gold ring swells out from under it and an alert says so, and its unit panel names its
rank, what the rank gives and its valour toward the next (see [Veteran ranks](rules.md#veteran-ranks)).
Hurt and selected units and damaged buildings have a health bar; arrows, blasts and blows are drawn as
they fly and land, each in its own look: an arrow, a crossbow bolt, a dart, a throwing star, a sling stone
and a harpoon are shafts and stones that leave a faint streak and stand quivering in what they miss into; a
spitter's gob of acid drips and leaves the ground fizzing; a mage gathers light at the head of the staff, lets
it go as a glowing orb with a trail and it bursts in a flash, a ring running out over the ground as far as it
hurts, sparks and a glow that lingers (violet for the Settlers' mages, fire and smoke for the Orcs', gold
runes for a runesmith, water for a marsh shaman, pink stars for an enchanter, frost for a seer; a druid's
bolt sheds leaves and a shadow caster's is a knot of dark that draws in on its mark); a boulder and a giant's
fist throw up dust and broken stone, a keg and a cannonball go up in fire and smoke; a blow that wounds throws
blood the way it went (chips off a thing of stone) and one stopped by a shield throws sparks; the brightest
flashes light the ground and the units round them for a moment. The wounded show it: blood soaks through where they
are hurt and drips from there, a bad wound spurts now and then, the blade that did it is red, and it all dries away
once they are mended. One hurt in the leg limps, one hurt in the body holds its belly, one hurt in an arm lets it
hang, and one near its end is bowed over and gasps, so you can see who wants pulling out of the line. Whoever is
knocked off its feet (gored by a tusker, trampled in a stampede, caught in a giant's slam) is thrown flat the way the
blow went, lies there dazed with a hand to its head and gets up again as it comes to: sitting up, or pushing itself
up on its hands, and onto its feet. A horse goes over with its rider and kicks till it is up, and an insect lies on its
back clawing at the air. As long as one is down it cannot strike back. Soldiers whose nerve is going lean away from the
fight, and when it goes they show it: they cry out, start back with their hands up and run for their lives, arms
flailing or bent double under a shield, looking back over their shoulders and stumbling, or cower where they are if
there is nowhere to run. A horse rears and bolts. Once they rally they get their breath, straighten up and lift their
weapons again. Seen close up, an archer takes each arrow
from the quiver, lays it on the bow and draws it back on the string, which springs straight again as the arrow
goes; a crossbowman cranks, takes a bolt from the belt and lays it on the stock, and a blowpiper loads a dart.
A healer with someone to tend turns to them and lifts its staff, light gathering at its head; the heal crosses to
them as a soft green light, a ring opens on the ground under them and motes wind up round them, with a wink of
gold over the head of one left whole again and a soft chime.
Work shows as it is done, on the workers
near enough to be drawn moving: an axe sends pale splinters and bark flying out of the trunk and shakes leaves
down out of the crown, and leaves its cut in the tree: a notch of pale wood on the side the worker stands, that
every stroke opens wider and drives deeper until the tree goes over on the little that is left, tears off at the
cut and drops from its stump, which stands until the logs lie where the tree stood (two workers at one tree cut
it from two sides; a worker called away leaves the cut as it was); a pick strikes a spark and chips
of the stone or the ore it is in (gold winks gold),
a spade and a hoe turn up clods, a hammer knocks dust and a splinter out of a building site, and a building
finished stands for a moment in the dust of the last of the work; each stroke is heard as it lands, and work
stands still while the match is paused. Units that have broken and are running away
have a white ring under them, and your units
that can evolve, and your beaten monsters, a gold one. Each kind of monster's lair has a den of its own
look with its pack around it, so you can tell from afar what lives there: the wolves' rock mound, the boar's
muddy wallow under a lean-to of roots, the stone giant's ring of standing stones, the bog horrors' reedy
hummock with its green lantern, the giant crabs' sandbank of molted shells, the cave crawlers' egg sacs, the
cave wyrm's crystal mound, the shade stalkers' glowing blighted spires, and round the spiders' and hornets'
totems, silk-wrapped prey or dead stumps and chewed paper, and round the gnolls' war totem of hides and a hyena's skull, lean-tos, a bone-strewn fire pit and heaps of stolen sacks and timber. When a gnoll camp sends a raid at your town, an alert says how many are coming. Pirate coves on the coast are a driftwood lookout under a black flag, with a beached rowboat, a driftwood fire and their pickings round it, and their black-sailed sloop at its mooring; when the sloop makes for your shore, an alert says how many pirates are aboard. Bandit hideouts are a lookout platform of poles and green cloaks hidden under the forest's trees; their bandits crouch by the roads your caravans and carts use, unseen until you are close. Alerts say when your scouts spot them lying in wait and when they ambush a caravan; send four soldiers with a caravan and they let it pass, and the unit panel says what a bandit is doing (lying in wait, robbing a caravan, running for the hideout with stolen goods). A necromancer's lair is a ring of leaning grave-stones round a black altar with green candles, out in the swamp; he walks out to where your battles left blood on the ground, and alerts say when he is raising the dead there and when they march on your town. The unit panel says what he is doing (walking to an old battlefield, raising the dead with how far along, going home, how many of the dead are at his call) and whether one of the dead guards him or marches on a town. A witch coven's lair is a ring of thatched huts round a black cauldron in the forest; when it brews a curse against your army or town, an alert warns you at once, a column of green light rises over the cauldron, and you have 20 seconds to break the ritual by hurting the witches or killing one. A curse that lands makes your soldiers there weaker and slower for two minutes (the unit panel says so, with how long is left) and rots the food in a cursed storehouse; killing the coven lifts it. A city-state's town is four stone huts around a market, whose banner takes its ally's
colour (pale while it has none).

Day, night and weather (on unless switched off on the start screen; see
[Day, night and weather](rules.md#day-night-and-weather) for what they do to sight and aim): the match
starts in the morning, and a whole day and night take 20 minutes of game time (faster at a higher game
speed, still while paused). The sun crosses the sky, mornings and evenings are golden, dusk is orange,
and the night is lit by a cool blue moon and stars, with a lantern glowing at the door of every building
you can see, flames on torches and campfires, and lava glowing in the hills. A thin haze lies on the land,
thicker in the morning, at dusk and at night: look out across the land toward a low sun and its light stands in
shafts between the trees, and the lanterns and fires of a town glow in it at night (with the Lighting option
at Medium or above, see Options). With it there too, the lamps nearest where you look cast shadows: soldiers
round a campfire throw long shadows across the grass, a wall shuts a torch's light off from the ground behind it,
a fireball lights one side of whatever it passes, and a flash of lightning in a storm throws every tree's shadow
for an instant. Water is clear and green over the shallows, where the bed shows through and the sun's ripples of
light play on it, and dark blue over the deep; foam lies along the shore and round whatever stands in the water,
breathing in and out with the swell. It mirrors the sky, the more the lower you look across it, glitters toward
a low sun, carries a broad, soft path of light toward the moon by night, and (with the Lighting option at Medium or above) mirrors the land too: the trees on a bank, a ship's
hull and sails, a town's lit windows at night. Past the edge of the map the sea runs on to the horizon.
The whole picture is graded by the hour and the weather, as a film is: warm light and violet shade in the
golden hours, clean and vivid at noon, deep blue round the warm lamps by night, steel and hard under a storm
(which is dark now, the rain a grey veil), soft and pale in fog, cold violet under an eclipse and red under a
blood moon, with the corners of the screen a little darker (the full renderer, at every Lighting quality).
Bring the camera in close among the houses and the land far behind what you look at goes softly out of focus,
as through a lens held near a model; pull back to the heights you play from and everything is sharp again (the
full renderer, Lighting at High or Ultra; Soft focus up close in Options turns it off).
A pixel sun hangs in the
sky where the light comes from (a pixel moon at night); tilt the camera down to the horizon (F) around
sunrise or sunset, or at night, to see it and the stars. Weather rolls in and out: clouds grey the sky,
rain falls around the camera and darkens the ground, and a long rain turns grass and soil to dappled brown
mud with shining puddles that stays until the ground dries; storms bring wind and lightning and put out torches
(they smoke instead), and a morning fog closes the distance in. A gale bends the trees hard, sends clouds,
smoke and a flurry of leaves racing one way, and pale streaks of wind skim low over the land toward where it
blows, so you can read at a glance which way your arrows ride. The sky turns before the weather does,
so you can see it coming, and an alert warns of a storm, a gale or a fog an hour of the day ahead. Trees sway in the wind, chimneys smoke, houses smoke at breakfast and supper,
and the swamp has mist at night and in the morning and fireflies on clear nights.

Each kind of tree has its own look: broad-leaved trees with round green crowns, pines with tiers of
blue-green needles over reddish bark, slender white birches with small yellow-green crowns, willows in the
swamp with curtains of leaves hanging from their rims, giant red-capped mushrooms with pale spots and gills,
and, in the hills about halfway between the starts, the one dusk tree: a huge bare, twisted grey tree with
cyan cracks and a skull at its foot, standing in purple mist and guarded by the Dusk Warden. Once the warden
is gone, right-click the tree with battle priests to heal it (it grows a violet canopy and one priest gets
the Dusk Staff), or, as the Orcs, with fighters to hack it down.

**Sound** (`game/scripts/Sound/`, issue #386). Every sound is made by the game itself when the first match
starts, so there are no sound files. You hear what you can see, from where it happens: sounds pan left and
right with the camera and fade the further off they are and the higher you zoom out. Blades clash, spears
stab, clubs thud, shields knock, bows twang and arrows land, blasts boom, the fallen groan and drop, and stones
fall from murder holes, and a heal lands with a soft chime. Axes knock in wood, picks ring on stone and ore, spades crunch in earth, and builders
hammer. Trees crash down, falling ground rumbles and splashes, and lightning thunders. Many blows at once are
thinned to the ones that matter most (the nearest, those on screen, and the big moments before the small), and the
rest of a big fight comes through as the din of battle swelling and dying away. A blow on a unit sounds by its
weapon and by the armour where it lands: steel rings on plate, chinks on mail and leather and thuds into flesh and
hide, and the heavier a blow (the more of its target's life it takes) the lower and louder it lands, with a deep
thump under the heaviest. Lightning mages' blasts crack, a hero's finishing blow lands with a rush and a crushing,
ringing impact, a boss gathering itself growls and swells until its move lands in a ground-shaking slam, lightning
crackles through water, ice creaks as it freezes, bursts when shattered and hisses as it melts, earth walls and
chasms grind, floods surge, sleep spells shimmer down, palls of darkness breathe over, smoke pots burst and ward
runes chime.
Under it all the wind blows (stronger high up and in a storm), birds sing by day, crickets chirp at night,
rain hisses, fire crackles near the camera, and round your own town folk talk in the street, a smith hammers and
a cart rolls by (by day, hushed in a fight); birdsong and crickets draw back under a fight too. A great host fighting
round the camera roars: a sea of voices and steel that swells with how many are in the fight. Big moments are heard
over everything, the din drawing back for a moment so they land: a faction power coming down rises to its landing
and lands in a huge boom, a boss struck dead roars as it goes and hits the ground with the deepest thud in the game,
and a war drummer beating the charge sets its side yelling a war cry. **Music** plays under it all, made by the
game like the rest: one piece of sixteen bars in four layers that stay in step, calm strings and a lute while
nothing threatens (a flute taking up the theme in the second half), a pulsing bass and drum coming in when enemy
fighters show up near the camera, war drums, brass and driving strings swelling over it as blows land (the horns
taking up the theme), and at the height of a great battle (a boss in the fight, or a great host clashing) a
choir, high strings and great drums over that; it settles slowly back once the fighting is over. The music answers
the big moments with a phrase of its own, on its beat and in its key, ducking a little under it: a crash of drums
and brass as two armies come to blows, a drum roll and horn call for a charge, a gong, drums and the choir ringing
out when a boss is brought down, a choir and a boom for a faction power, low brass falling when one of your walls,
gates or towers comes down (a crash when the enemy's does), and a few quiet bars of low strings and a far horn when
a great fight is over. The music ducks a little under loud fighting, so blows stay clear over it. Your alerts sound wherever the camera is: a war horn when your
units or buildings are attacked (at most every 20 seconds), a bell when a building is finished, a rising chime
when research is done or a discovery made, a pluck when a unit is trained, a low falling horn when a town hall,
a town or a site is lost, a rising horn when you take or bring down one of the enemy's, a drum and a clashing brass
stab when an ambush is sprung (on your caravan or by your army), and a bright arpeggio when one of yours is promoted
or a hero levels up. F12, or the Sound button at the top right, steps the sound on, quiet and off; the Options panel
has the volume and, under it, the effects, the ambience and the music each on its own slider. Levels are first guesses for playtesting.

**Achievements** (issue #407). Winning in new ways earns achievements: a first victory, beating Hard rivals, winning
as each faction, by dominion or ascendancy, quickly or without losing a building, and big matches (200 kills, 150
soldiers at once and so on). The end of match panel shows the ones a match earned (New! the first time), and the
start screen's Achievements button, beside Options, lists them all with the day each was earned. Test mode, the
tutorial and replays earn none. See [Achievements](rules.md#achievements).

**Encyclopedia** (`game/scripts/EncyclopediaPanel.cs`, built from the data by `src/Sim/Content/Codex.cs`, issue #412).
The start screen's Encyclopedia button, beside Achievements, and in a match the Encyclopedia button beside Options or F1
(in test mode F1 stays the test panel's) open a page for every unit, building and tech in the game, and the monsters and
game of the wilds, and a Guide of how each system works (the first-time hints' pages, longer). Tabs along the top
pick Units, Buildings, Techs, Wilds or Guide; the faction box shows what one faction can
have (its own units and buildings in place of those it replaces) or every faction's; the search box keeps the entries
whose name, role, kind, description or linked entries hold every word typed ("cavalry", "barracks", "Deepfolk"; in
the Guide also its keywords: "harpies", "lightning water"). A
unit's page has its role and job, cost and training time, where it is trained and the tech it needs, what it evolves
from and into, hit points, damage, range, speed and sight, the roles it is strong and weak against (from the role
table) and what sets it apart; a building's its cost, size, housing, what it trains, works or makes and its upgrades; a
tech's its cost, what it needs, what it unlocks and what it leads to. Every named unit, building or tech on a page is a
button that opens its page, and Back returns. It opens on your own faction in a match, does not pause it and changes
nothing in it; Esc or Close shuts it. Everything on it is read from `data/*.json`, so new content shows up by itself.

**Options** (`game/scripts/OptionsPanel.cs`, `GameSettings.cs`, issue #398). The start screen's Options button
(top right) and, in a match, the Options button beside Sound or F11 open the Options panel. Every choice takes
effect at once and is kept for the next time you play (in `settings.cfg` and `sound.cfg` beside the replays,
user://). The match goes on behind the panel.
- **Sound:** a volume slider, under F12's on, quiet and off, and under it effects, ambience and music sliders (music
  starts at 70%).
- **Graphics:** full screen or a window; vertical sync; a frame cap (none, 30, 60, 120 or 144 a second); render
  scale (the world drawn at 50% to 100% of the window's pixels and stretched to fit, faster on a weak graphics
  card, while the HUD stays sharp); shadows: high (the usual look), low (a smaller shadow map out to 90
  metres) or off; and **lighting**: how much the light does.
  - *High* (the usual look) traces the light through the land: sunlight bounces (a sunlit wall lights the ground
    beside it, lava, crystal and lit windows light what is round them), and the sky's light no longer lies flat
    on everything, so it is dim under the trees, under roofs and in caves. It follows the land as it changes: a
    moment after a wall goes up, a wood comes down or a tunnel is dug, the light is as it should be there.
    The 8 lamps that matter most to the picture (lanterns, torches, campfires, lava, the flashes of spells and
    blasts: the strong ones near where you look) cast shadows. Water mirrors the land beside it.
  - *Ultra* traces it finer and steadier, for a strong graphics card, 12 lamps cast shadows, and the water looks
    further for the land it mirrors.
  - *Medium* has no traced light, but keeps the light in the air (the sun's shafts through the morning haze, the
    glow of lanterns and fires in it), the light that bleeds between things close together, the shadows of
    4 lamps, and the land mirrored in the water (found a little more roughly).
  - *Low* is the plain look: the sun's shadows, soft shading in corners and glow; water mirrors the sky alone.

  Until you pick one, the game starts at High (Medium on graphics built into the processor) and, if it runs
  under 24 frames a second for a quarter of a minute, turns the lighting down a step for the rest of that run
  and says so. What you pick is kept and never changed for you.

  **Town life**: *Full* (the usual look), *Low* or *Off*. Townsfolk in their side's colours, toned down, stroll
  between their homes, the market, the well, the shrine and the fires and stand about; hens, dogs and other
  animals of the faction wander the streets (boars among the Orcs, ponies among the Dwarves, deer at the edge of
  an Elf town, wisps over the Fey); and goods pile up beside busy workshops and storehouses as their stock grows.
  When a town is raided its folk run indoors, when the raid is beaten off (or an enemy town falls) they come out
  and cheer at the hall and market, and at night most go home, a few staying out round the fires (Orcs, Dwarves
  and Fey stay up late; Reptilians and Clan Kage are all in by dark). It is a look only: they cannot be clicked,
  take no orders and change nothing in the match. While a sawmill, mason's yard, smelter, shrine or siege workshop has
  work on, one of them comes out to its bench and saws, chisels, stokes, prays or hammers there, so you see at a glance
  which workshops are busy. *Low* shows fewer of them, *Off* none.

  **Unit badges**: *In fights* (the default): the type badges over units show over every unit with the camera far
  out, and over the units fighting at the usual playing distance. *Far out*: only with the camera far out.
  *Always*: over every unit at the usual distance too. *Off*: never. Holding ` shows them whatever this says.
- **Camera:** pan speed and turn speed (25% to 300%), and edge scrolling: the camera pans when the mouse touches
  the edge of the window (on by default; it waits while a mouse button is held, so a box drag near the edge stays put).
  Soft focus up close (on by default): with the camera brought in close, the land far behind what you look at
  goes softly out of focus; it needs the Lighting at High or Ultra. Camera shake (on by default): the camera
  is jolted when something heavy comes down near where you look, such as a building falling or a tower going
  over; the further off it is and the further out the camera, the less. A great building coming down (a citadel,
  a fortress, a keep) rumbles for as long as it lasts, and the landing of a great tower jolts it hardest.
- **Keys:** the **Hotkeys...** button opens the Hotkeys page (`KeyBindings.cs`, `KeyRemap.cs`): every
  rebindable action by kind (camera, game, panels and menus, selection and orders, control groups, building,
  tools, faction powers) with the key it is on. Click a key, then press the new one, with Ctrl, Shift or Alt if
  you like (Esc keeps it as it was; Esc itself can't be taken). Right click a key to put it back. The camera keys
  work while held and take no modifiers, and the arrow keys always pan too. A control group takes one key: alone
  it picks the group, with Ctrl it sets it. When two actions share a key both are marked in red and the page says
  how many; the key then does the first of them in the list. A key an action left does nothing, unless another
  action is on it. Every key named on screen follows the keys as set, at once: the buttons and their tooltips,
  the key hints (F4), the tool hints, the height slice, the alerts' buttons and the tutorial.
  **Defaults** on that page puts every key back; Back or Esc returns to the other options. Kept in `hotkeys.cfg`.
- **Defaults** puts every option back as the game starts (not the hotkeys, which have their own).

Scripted, screenshot and benchmark runs use the defaults and save nothing, and never edge-scroll unless given
`--edge-scroll`, so their pictures don't depend on what a player picked.

Units in the woods stay in view: the leaves that would hide a unit you can see (yours, or another's in your
sight) turn see-through over it, so you can see it and click it under the trees. The leaves still cast their shade.

The time of day and the weather are beside the game clock at the top (a sun or moon, the hour, and the
weather unless it is clear, with where a gale blows from (Gale from NW), then Damp or Muddy while the ground is
wet). Its tooltip says what is coming (and where a gale will blow from), what a gale does,
how far units see now and how often shots land, how wet the ground is and how much it slows units off the
roads, carts and siege engines, and speeds up farms. Click it to keep the world lit as by day: that changes only the look, and units still see as the
time and weather allow.
