using Godot;

namespace Rts.Game;

/// <summary>
/// The dens of the monster lairs (issue #307), one look for each kind of monster, so a lair tells what lives in
/// it from afar: "den_&lt;monster id&gt;", drawn by <see cref="UnitRenderer"/> at the lair's den, else the plain
/// "den". Like the plain den each is about two and a half blocks across, so the pack round it stands clear, with
/// its way in on the +Z side. The giant spiders' and hornets' dens are the ring round their totem, which stands
/// on the den itself (three blocks across: voxels -12 to 11), so theirs keep out of it.
/// </summary>
public static partial class UnitModels
{
    private static readonly Color Mud = new(0.33f, 0.24f, 0.16f);
    private static readonly Color MudWet = new(0.22f, 0.17f, 0.12f);
    private static readonly Color Puddle = new(0.2f, 0.24f, 0.22f);
    private static readonly Color Sand = new(0.86f, 0.78f, 0.56f);
    private static readonly Color Kelp = new(0.2f, 0.36f, 0.22f);
    private static readonly Color BogPool = new(0.16f, 0.22f, 0.14f);
    private static readonly Color CrystalPale = new(0.86f, 0.74f, 1f);
    private static readonly Color Husk = new(0.66f, 0.62f, 0.52f);
    private static readonly Color BarrowGrass = new(0.36f, 0.46f, 0.26f);
    private static readonly Color GraveStone = new(0.6f, 0.6f, 0.62f);
    private static readonly Color GraveMoss = new(0.25f, 0.33f, 0.2f);
    private static readonly Color Candle = new(0.45f, 1f, 0.5f);
    private static readonly Color BarrowGrassDark = new(0.28f, 0.37f, 0.2f);
    private static readonly Color BarrowStone = new(0.55f, 0.54f, 0.5f);
    private static readonly Color CauldronIron = new(0.16f, 0.16f, 0.18f);
    private static readonly Color Brew = new(0.45f, 1f, 0.35f);
    private static readonly Color HutThatch = new(0.42f, 0.36f, 0.22f);
    private static readonly Color Charm = new(0.62f, 0.38f, 0.7f);

    private static Builder? Den(string monster) => monster switch
    {
        // Wolves: a hollow under a heap of rocks, the way in scratched bare, gnawed bones and a skull outside.
        "wolf" => new Builder()
            .Box(-10, 0, -10, 9, 2, 9, DarkRock).Box(-8, 3, -8, 7, 5, 7, Rock)
            .Box(-6, 6, -6, 5, 7, 5, Rock).Box(-4, 8, -4, 3, 9, 3, Rock).Box(-4, 10, -4, 3, 10, -1, Moss)
            .Box(6, 3, -9, 9, 6, -6, DarkRock).Box(-10, 3, -4, -8, 5, 0, DarkRock)                  // boulders
            .Clear(-3, 0, 2, 2, 4, 10).Box(-3, 0, 1, 2, 4, 1, Dark)                                  // the way in
            .Box(-4, 0, 10, 3, 0, 14, Mud)                                                         // trampled earth
            .Box(4, 1, 11, 7, 1, 11, Bone).Box(-7, 1, 12, -7, 1, 15, Bone).Box(-8, 1, 13, -6, 1, 13, Bone)
            .Box(5, 1, 14, 7, 3, 16, Bone).Box(5, 2, 17, 5, 2, 17, Dark).Box(7, 2, 17, 7, 2, 17, Dark)  // skull
            .Box(-11, 1, 6, -11, 1, 9, Bone).Box(10, 1, 3, 12, 1, 3, Bone),

        // Boar: a wallow of churned mud with a puddle, and a lean-to of dug-up roots and brushwood they sleep under.
        "boar" => new Builder()
            .Box(-11, 0, -11, 10, 0, 12, Mud).Box(-8, 0, 3, 7, 0, 11, MudWet).Box(-5, 0, 5, 3, 0, 9, Puddle)
            .Box(-9, 1, -9, 8, 1, -6, MudWet).Box(-10, 1, -1, -8, 2, 2, Mud).Box(8, 1, 0, 10, 2, 4, Mud) // churned ridges
            .Box(-9, 1, -5, 8, 3, -3, BarkDark)                                                      // the lean-to's back log
            .Box(-8, 4, -4, 7, 5, -2, Bark).Box(-7, 6, -3, 6, 7, -1, Wood)                           // brushwood heaped on it
            .Box(-9, 1, -2, -8, 6, 1, BarkDark).Box(7, 1, -2, 8, 6, 1, BarkDark)                     // props
            .Box(-8, 8, -2, 7, 8, 0, Leaf).Box(-5, 9, -1, 4, 9, 0, Leaf)                             // leaves on top
            .Box(-11, 1, -10, -9, 4, -8, BarkDark).Box(-12, 5, -11, -10, 6, -9, Bark)                // an upturned root
            .Box(9, 1, 8, 9, 1, 9, Bristle).Box(-3, 1, 11, -2, 1, 11, Bristle).Box(2, 1, -11, 2, 1, -10, Bristle),

        // Stone giant: a ring of standing stones round a slab it sits on, crushed bones in the grass.
        "stone_giant" => new Builder()
            .Box(-11, 0, -11, 10, 0, 10, GiantStoneDark)
            .Box(-7, 1, -9, 6, 4, -5, GiantStone).Box(-7, 5, -9, 6, 12, -8, GiantStone)            // the seat and its back
            .Box(-10, 1, -2, -8, 18, 1, GiantStone).Box(-10, 19, -2, -8, 20, 0, GiantStoneDark)      // standing stones
            .Box(7, 1, -2, 9, 16, 1, GiantStone).Box(7, 17, -1, 9, 18, 1, GiantStoneDark)
            .Box(-11, 1, -11, -8, 22, -8, GiantStone).Box(7, 1, -11, 10, 20, -8, GiantStone)
            .Box(-10, 23, -11, 10, 24, -8, GiantStoneDark)                                           // the lintel over the seat
            .Box(-11, 1, 6, -7, 3, 9, GiantStoneDark).Box(8, 1, 7, 10, 6, 10, GiantStone).Box(8, 7, 8, 9, 7, 9, Moss) // a toppled stone
            .Box(-3, 1, 7, 2, 1, 8, Bone).Box(3, 1, 10, 5, 2, 12, Bone).Box(-6, 1, 11, -5, 1, 13, Bone)
            .Box(-8, 13, -9, 7, 13, -9, Moss),

        // Bog horror: a hummock of mud and slime round a sunken black pool, reeds all over it, and the bog lantern
        // whoever clears the pair takes up, hanging from a crooked stick.
        "bog_horror" => new Builder()
            .Box(-11, 0, -11, 10, 1, 10, BogMud).Box(-9, 2, -9, 8, 3, 8, BogMud).Box(-7, 4, -8, 6, 5, 4, BogSlime)
            .Clear(-5, 1, 2, 4, 5, 12).Box(-5, 0, 2, 4, 0, 12, BogPool).Box(-4, 1, 1, 3, 3, 1, Dark)  // the pool it rises from
            .Box(-10, 2, -10, -10, 12, -10, Reed).Box(-9, 4, -6, -9, 14, -6, Reed).Box(-10, 2, 3, -10, 10, 3, Reed)
            .Box(9, 2, -8, 9, 13, -8, Reed).Box(8, 4, -2, 8, 11, -2, Reed).Box(9, 2, 6, 9, 9, 6, Reed)
            .Box(-2, 6, -6, -2, 12, -6, Reed).Box(3, 6, -4, 3, 10, -4, Reed).Box(-7, 4, 8, -7, 9, 8, Reed)
            .Box(-10, 13, -10, -10, 14, -10, Hide).Box(9, 14, -8, 9, 15, -8, Hide)                   // bulrush heads
            .Box(5, 6, -6, 5, 18, -6, DeadWood).Box(5, 18, -6, 9, 18, -6, DeadWood)                  // the crooked stick
            .Box(9, 13, -6, 9, 17, -6, Dark).Box(8, 10, -7, 10, 12, -5, BogLight),                   // and its lantern

        // Giant crab: a sandbank strewn with the empty shells it molted, driftwood, kelp and the shells of its meals.
        "giant_crab" => new Builder()
            .Box(-11, 0, -11, 10, 1, 10, Sand).Box(-8, 2, -9, 7, 2, 6, Sand)
            .Box(-8, 3, -8, 1, 7, -1, CrabShell).Box(-7, 8, -7, 0, 8, -2, CrabDark)                 // a molted shell, upside up
            .Clear(-7, 3, -3, 0, 6, -1).Box(-7, 3, -2, 0, 4, -2, CrabBelly)                          // its open front
            .Box(3, 3, -6, 8, 5, -1, CrabDark).Box(4, 6, -5, 7, 6, -2, CrabShell)                    // another, upturned
            .Box(-10, 2, 3, 2, 3, 4, DeadWood).Box(3, 2, 2, 4, 4, 5, DeadWood)                      // driftwood
            .Box(-11, 2, -10, -9, 2, -6, Kelp).Box(7, 3, 2, 9, 3, 5, Kelp).Box(-3, 2, 8, 0, 2, 9, Kelp)
            .Box(5, 2, 8, 6, 3, 9, Shell).Box(-7, 2, 7, -6, 2, 8, ShellPink).Box(8, 2, -10, 9, 3, -9, Shell)
            .Box(-2, 9, -5, -1, 12, -4, CrabShell).Box(-1, 13, -5, 1, 13, -4, CrabDark),            // a claw left standing

        // Cave crawlers: a nest of pale egg sacs in a heap of black rubble, holes where they burrow out, husks.
        "cave_crawler" => new Builder()
            .Box(-11, 0, -11, 10, 1, 10, DarkRock).Box(-8, 2, -9, 7, 3, 6, DarkRock)
            .Box(-6, 4, -7, -2, 8, -3, Chitin).Box(-5, 9, -6, -3, 9, -4, ChitinDark)                // egg sacs
            .Box(0, 4, -8, 4, 7, -4, Chitin).Box(1, 8, -7, 3, 8, -5, ChitinDark)
            .Box(-3, 4, -2, 1, 6, 2, Chitin).Box(4, 4, -2, 6, 5, 1, ChitinDark)
            .Box(-8, 2, 3, -5, 4, 6, Chitin).Box(5, 2, 2, 8, 4, 5, Chitin)
            .Box(-1, 2, 7, 1, 3, 7, Dark).Box(-9, 1, -2, -9, 2, 0, Dark).Box(8, 2, -6, 8, 3, -4, Dark) // burrows
            .Box(-4, 2, 9, -2, 2, 11, Husk).Box(6, 2, 8, 8, 2, 9, Husk).Box(-11, 2, 6, -10, 2, 8, Husk),

        // Cave wyrm: a black mound split by crystals as tall as a man, a coil of its shed skin round the foot, bones.
        "cave_wyrm" => new Builder()
            .Box(-11, 0, -11, 10, 2, 10, Obsidian).Box(-9, 3, -9, 8, 5, 6, DarkRock).Box(-6, 6, -7, 5, 8, 2, DarkRock)
            .Box(-2, 9, -5, 0, 24, -3, Crystal).Box(-1, 25, -4, -1, 28, -4, CrystalPale)            // the great crystal
            .Box(-7, 6, -6, -6, 16, -5, Crystal).Box(-8, 17, -6, -8, 19, -6, CrystalPale)
            .Box(4, 6, -6, 5, 14, -5, Crystal).Box(6, 15, -5, 6, 17, -5, CrystalPale)
            .Box(-9, 3, 2, -8, 9, 3, Crystal).Box(7, 3, 3, 8, 8, 4, Crystal).Box(2, 9, -1, 3, 13, 0, CrystalPale)
            .Box(-10, 3, 7, 9, 4, 8, WyrmHide).Box(-11, 3, -2, -10, 4, 8, WyrmHide).Box(9, 3, -3, 10, 4, 8, WyrmHide) // shed skin
            .Box(-8, 5, 7, 7, 5, 8, WyrmBelly)
            .Clear(-3, 3, 7, 2, 4, 8).Box(-3, 3, 6, 2, 6, 6, Dark)                                   // the way in
            .Box(4, 3, 11, 7, 3, 11, Bone).Box(-6, 3, 10, -6, 3, 13, Bone),

        // Shade stalkers: jagged spires of blighted stone round a black mouth, its cracks glowing with the dark power,
        // pale eyes in the dark.
        "shade_stalker" => new Builder()
            .Box(-11, 0, -11, 10, 1, 10, BlightStone).Box(-8, 2, -8, 7, 6, 6, BlightStone)
            .Box(-8, 7, -8, -5, 16, -5, BlightStone).Box(-7, 17, -7, -6, 20, -6, BlightStone)        // spires
            .Box(4, 7, -8, 7, 13, -5, BlightStone).Box(5, 14, -7, 6, 18, -6, BlightStone)
            .Box(-2, 7, -6, 1, 10, -1, BlightStone).Box(-1, 11, -5, 0, 14, -3, BlightStone)
            .Box(-9, 2, 4, -7, 9, 6, BlightStone).Box(7, 2, 3, 9, 8, 5, BlightStone)
            .Box(-5, 2, 7, -5, 5, 7, BlightVein).Box(-8, 8, -4, -8, 13, -4, BlightVein)             // glowing cracks
            .Box(7, 7, -4, 7, 11, -4, BlightVein).Box(-1, 1, 7, 2, 1, 11, BlightVein)
            .Clear(-3, 2, 3, 2, 5, 6).Box(-3, 2, 2, 2, 5, 2, Dark)                                   // the mouth
            .Box(-2, 4, 3, -2, 4, 3, ShadeEye).Box(0, 4, 3, 0, 4, 3, ShadeEye)                      // and eyes in it
            .Box(4, 2, 10, 6, 2, 10, Bone).Box(-8, 2, 10, -8, 2, 12, Bone),

        // Giant spiders: the ring round their totem, silk-wrapped prey lying about and web strung low between them.
        "giant_spider" => new Builder()
            .Box(-18, 0, 13, -14, 4, 16, Silk).Box(-17, 5, 14, -15, 5, 15, SpiderMark)              // wrapped prey
            .Box(14, 0, 14, 17, 6, 17, Silk).Box(15, 7, 15, 16, 7, 16, Silk)
            .Box(15, 0, -17, 18, 3, -14, Silk).Box(-18, 0, -16, -15, 5, -13, Silk)
            .Box(-13, 1, 15, 13, 1, 15, Silk).Box(-17, 1, -12, -17, 1, 12, Silk)                    // webs strung low
            .Box(16, 1, -12, 16, 1, 12, Silk).Box(-13, 1, -15, 13, 1, -15, Silk)
            .Box(-16, 2, 17, -14, 2, 18, SpiderHair).Box(13, 0, 18, 13, 2, 19, Bone).Box(-3, 0, 17, 2, 0, 19, Bone),

        // Giant hornets: round the hive on its stump, the stumps of the trees they killed, chewed paper and dead hornets.
        "giant_hornet" => new Builder()
            .Box(-18, 0, -18, -14, 6, -14, DeadWood).Box(-17, 7, -17, -15, 7, -15, BarkDark)         // dead stumps
            .Box(14, 0, 13, 17, 4, 16, DeadWood).Box(15, 5, 14, 16, 5, 15, BarkDark)
            .Box(-19, 0, 6, -14, 1, 9, DeadWood)                                                     // a fallen limb
            .Box(14, 0, -15, 17, 2, -13, HivePaper).Box(15, 3, -14, 16, 3, -14, HivePaperDark)       // chewed paper
            .Box(-16, 0, 15, -13, 1, 17, HivePaperDark).Box(-2, 0, 15, 1, 0, 17, HivePaper)
            .Box(10, 0, 18, 11, 1, 19, HornetAmber).Box(12, 0, 18, 12, 1, 19, HornetBlack)          // dead hornets
            .Box(-11, 0, -18, -10, 1, -17, HornetAmber).Box(-12, 0, -18, -12, 1, -17, HornetBlack),
        // Oozes: round their pool, puddles of green slime, slimed stones and the bones of what they ate, picked clean.
        "great_ooze" => new Builder()
            .Box(-18, 0, -17, -13, 0, -13, OozeGreen).Box(-17, 1, -16, -15, 1, -15, OozeLight)            // slime puddles
            .Box(13, 0, 12, 18, 0, 16, OozeDeep).Box(14, 0, -16, 17, 2, -13, Rock).Box(15, 3, -15, 16, 3, -14, OozeGreen)
            .Box(-17, 0, 10, -14, 1, 13, Rock).Box(-16, 2, 11, -15, 2, 12, OozeDeep)
            .Box(-4, 0, 15, 0, 0, 16, Bone).Box(2, 0, 16, 2, 1, 18, Bone).Box(-10, 0, -18, -8, 0, -17, Bone),
        // Rockmaws: round their pit, heaps of churned earth thrown up out of the hill, broken rock, and the tunnels' mouths
        // fallen in where they came and went.
        "rockmaw" => new Builder()
            .Box(-19, 0, -18, -13, 3, -13, MawDirt).Box(-18, 4, -17, -14, 4, -14, MawDirtDark)           // spoil heaps
            .Box(13, 0, 12, 18, 3, 17, MawDirt).Box(14, 4, 13, 17, 4, 16, MawDirtDark)
            .Box(-18, 0, 10, -14, 1, 15, MawDirtDark).Clear(-17, 1, 11, -15, 1, 14)                      // a fallen-in mouth
            .Box(13, 0, -17, 17, 2, -13, Rock).Box(14, 3, -16, 16, 3, -14, DarkRock)                   // broken rock
            .Box(-4, 0, 15, 2, 1, 18, MawDirt).Box(4, 0, 16, 5, 2, 17, Bone).Box(-9, 0, -18, -8, 2, -17, Bone), // shed teeth
        // Harpies: round their eyrie on its crag, rocks split off it, white droppings streaked down them, cracked bones and
        // what they dropped from a height: a torn sack, an ingot, a worker's spade.
        "harpy" => new Builder()
            .Box(-19, 0, -18, -13, 6, -13, Rock).Box(-18, 7, -17, -14, 7, -14, DarkRock)            // split rocks
            .Box(-17, 4, -13, -16, 6, -13, Bone)                                                     // white streaks
            .Box(13, 0, 12, 18, 4, 17, Rock).Box(14, 5, 13, 17, 5, 16, DarkRock).Box(15, 2, 17, 16, 4, 17, Bone)
            .Box(-18, 0, 10, -15, 2, 14, DarkRock)
            .Box(12, 0, -14, 14, 1, -12, Bone).Box(16, 0, -18, 18, 0, -18, Bone)                     // cracked bones
            .Box(-4, 0, 15, 0, 1, 18, Leather).Box(2, 0, 16, 4, 0, 17, Iron)                         // a torn sack, an ingot
            .Box(6, 0, 15, 6, 0, 19, Wood).Box(5, 0, 19, 7, 0, 20, Iron)                             // a spade
            .Box(-11, 0, -18, -9, 0, -17, HarpyFeather).Box(9, 0, 9, 10, 0, 11, HarpyFeather),       // dropped feathers
        // Gnolls: round their war totem, a ring of hide lean-tos, a fire pit of cracked bones and stolen sacks heaped up.
        // Skinchangers: round their hollow, frames of bent sticks with skins stretched to dry, a worker's cart they took
        // apart, and the tools and clothes of those they wore.
        "skinchanger" => new Builder()
            .Box(-18, 0, -16, -17, 5, -16, Wood).Box(-18, 1, -15, -17, 4, -13, SkinWorn)               // drying frames
            .Box(15, 0, 13, 15, 5, 13, Wood).Box(14, 1, 14, 15, 4, 16, SkinGrey)
            .Box(-17, 0, 11, -13, 1, 14, Wood).Box(-12, 0, 12, -12, 2, 12, Wood)                       // a cart, taken apart
            .Box(13, 0, -16, 16, 0, -14, SkinApron).Box(12, 0, -12, 12, 2, -12, Iron)                  // an apron, a spade
            .Box(-3, 0, 15, 2, 1, 17, Leather),                                                        // stolen sacks
        "gnoll" => new Builder()
            .Box(-19, 0, -18, -13, 5, -13, Hide).Box(-18, 6, -17, -14, 6, -14, Leather)                // lean-tos of hide
            .Box(13, 0, 12, 19, 5, 17, Hide).Box(14, 6, 13, 18, 6, 16, Leather)
            .Box(-19, 0, 10, -14, 4, 15, Hide)
            .Box(13, 0, -17, 16, 0, -14, DarkRock).Box(14, 1, -16, 15, 1, -15, Fire)                   // the fire pit
            .Box(12, 0, -13, 13, 1, -12, Bone).Box(16, 0, -18, 18, 0, -18, Bone)                       // cracked bones
            .Box(-4, 0, 15, 3, 2, 18, Leather).Box(-2, 3, 16, 1, 3, 17, Leather)                      // stolen sacks
            .Box(4, 0, 16, 9, 1, 18, Wood)                                                              // and timber
            .Box(-12, 0, -19, -9, 0, -16, Mud),
        // Pirates: round their lookout, trampled sand, a rowboat drawn up keel up, a driftwood fire, a sail rigged as a
        // tent and their pickings heaped up: kegs, crates and a spill of gold.
        "pirate" => new Builder()
            .Box(12, 0, 7, 18, 0, 18, Sand).Box(-19, 0, 8, -12, 0, 17, Sand).Box(-4, 0, 13, 6, 0, 18, Sand)
            .Box(12, 1, 8, 17, 3, 17, Hull).Box(13, 4, 9, 16, 4, 16, HullDark)                         // the rowboat, keel up
            .Box(-18, 1, 10, -13, 1, 15, DarkRock).Box(-16, 2, 12, -15, 3, 13, Fire)                   // the fire
            .Box(-19, 2, 9, -12, 2, 9, DeadWood).Box(-19, 2, 16, -12, 2, 16, DeadWood)                 // driftwood round it
            .Box(-19, 1, -18, -12, 6, -18, Sailcloth).Box(-19, 7, -18, -12, 7, -12, Sailcloth)         // a sail rigged as a tent
            .Box(-19, 1, -18, -19, 7, -12, Sailcloth)
            .Box(12, 1, -18, 15, 4, -15, Wood).Box(12, 2, -18, 15, 2, -15, Iron)                       // kegs and a crate
            .Box(16, 1, -14, 18, 3, -12, Wood)
            .Box(-3, 1, 15, 2, 1, 17, Gold).Box(4, 1, 16, 5, 2, 17, Gold),                             // spilled gold

        // Werewolves: a hollow under the roots of an old oak stump, the way in dark between two roots, a traveller's
        // torn pack and scattered bones before it, and claw marks raked down the bark.
        "werewolf" => new Builder()
            .Box(-11, 0, -11, 10, 0, 11, Mud)
            .Box(-7, 1, -8, 6, 12, 2, Bark).Box(-6, 13, -7, 5, 14, 1, BarkDark)                // the stump
            .Box(-5, 15, -6, 4, 15, 0, Moss)                                                   // moss on its top
            .Box(-11, 1, -3, -8, 3, 0, Bark).Box(7, 1, -2, 10, 3, 1, Bark)                     // spreading roots
            .Box(-9, 1, -11, -6, 2, -9, Bark).Box(5, 1, -11, 8, 2, -9, Bark)
            .Box(-5, 1, 3, -4, 3, 9, BarkDark).Box(3, 1, 3, 4, 3, 9, BarkDark)                 // the two roots round the way in
            .Clear(-3, 0, 0, 2, 6, 4).Box(-3, 0, -1, 2, 6, -1, Dark)                           // the way in
            .Box(-6, 6, 3, -6, 10, 3, BarkDark).Box(-5, 7, 3, -5, 11, 3, BarkDark)             // claw marks down the bark
            .Box(5, 6, 3, 5, 10, 3, BarkDark)
            .Box(4, 1, 11, 7, 3, 13, Leather).Box(5, 4, 12, 6, 4, 12, Leather)                 // a traveller's torn pack
            .Box(-8, 1, 12, -5, 1, 12, Bone).Box(-7, 1, 14, -7, 1, 16, Bone).Box(0, 1, 13, 2, 1, 13, Bone)
            .Box(-10, 1, 6, -10, 1, 9, Bone),

        // Barrow wights: a long grassy burial mound, its way in a dark doorway under a stone lintel facing the open, two
        // standing stones flanking it, a ring of smaller stones round the foot, old bones and a rusted helm before it.
        "barrow_wight" => new Builder()
            .Box(-11, 0, -11, 10, 0, 11, BarrowGrass)
            .Box(-9, 1, -8, 8, 5, 4, BarrowGrass).Box(-7, 6, -7, 6, 8, 3, BarrowGrass)        // the mound
            .Box(-5, 9, -5, 4, 9, 1, BarrowGrassDark)                                          // its crown
            .Box(-3, 1, 5, 2, 5, 5, BarrowStone).Box(-4, 6, 4, 3, 6, 6, BarrowStone)           // the stone doorway and lintel
            .Clear(-2, 1, 5, 1, 4, 6).Box(-2, 1, 4, 1, 4, 4, Dark)                              // the dark way in
            .Box(-8, 1, 7, -7, 9, 8, BarrowStone).Box(6, 1, 7, 7, 8, 8, BarrowStone)            // standing stones
            .Box(-8, 10, 7, -8, 10, 7, Moss)
            .Box(-11, 1, -3, -10, 2, -2, BarrowStone).Box(9, 1, -5, 10, 2, -4, BarrowStone)    // a ring of smaller stones
            .Box(-6, 1, -11, -5, 2, -10, BarrowStone).Box(4, 1, -11, 5, 1, -10, BarrowStone)
            .Box(-10, 1, 9, -9, 2, 10, BarrowStone).Box(9, 1, 10, 10, 1, 11, BarrowStone)
            .Box(-1, 1, 9, 1, 2, 10, Iron).Box(2, 1, 11, 4, 1, 11, Bone).Box(-5, 1, 12, -5, 1, 14, Bone), // a rusted helm, bones

        // The hydra: a great wallow trampled into the swamp's mud, a dark pool in its middle where it sleeps, reeds round
        // it, and the wreckage of the towns it walked through: a cart wheel, a bell, shields and spilled gold.
        // A necromancer: a ring of old grave-stones leaning every way on the swamp's mud, a black altar slab in the middle
        // with green candles burning at its corners, a dead tree hung with bones, and skulls set out along the way in.
        // The warlord: a ring of hide tents round a fire pit, a rack of spare axes and pikes, and the shields of beaten foes
        // stuck on stakes along the way in.
        "warlord" => new Builder()
            .Box(-19, 0, -18, -12, 6, -12, Hide).Box(-18, 7, -17, -13, 7, -13, Leather)               // the tents
            .Box(12, 0, -18, 19, 6, -12, Hide).Box(13, 7, -17, 18, 7, -13, Leather)
            .Box(-19, 0, 11, -13, 5, 17, Hide).Box(13, 0, 11, 19, 5, 17, Hide)
            .Box(-2, 0, -17, 1, 0, -14, DarkRock).Box(-1, 1, -16, 0, 1, -15, Fire)                    // the fire pit
            .Box(6, 0, 14, 10, 0, 14, Wood).Box(6, 1, 14, 6, 6, 14, Wood).Box(10, 1, 14, 10, 6, 14, Wood) // the weapon rack
            .Box(7, 2, 14, 7, 8, 14, Wood).Box(9, 2, 14, 9, 9, 14, Wood).Box(7, 8, 15, 7, 9, 15, Iron).Box(9, 9, 15, 9, 10, 15, Iron)
            .Box(-8, 0, 12, -8, 4, 12, Wood).Box(-9, 3, 13, -7, 5, 13, Iron)                          // shields on stakes
            .Box(-4, 0, 16, -4, 4, 16, Wood).Box(-5, 3, 17, -3, 5, 17, Leather)
            .Box(-12, 0, -2, -9, 0, 1, Mud),
        "necromancer" => new Builder()
            .Box(-12, 0, -12, 11, 0, 12, BogMud).Box(-7, 0, -6, 6, 0, 6, MudWet)
            .Box(-3, 1, -2, 2, 2, 1, Dark).Box(-4, 3, -3, 3, 3, 2, Dark)                       // the altar slab
            .Box(-4, 4, -3, -4, 5, -3, Candle).Box(3, 4, -3, 3, 5, -3, Candle)                 // green candles at its corners
            .Box(-4, 4, 2, -4, 4, 2, Candle).Box(3, 4, 2, 3, 4, 2, Candle)
            .Box(-1, 4, -1, 0, 5, 0, Bone)                                                     // a skull on it
            .Box(-11, 1, -4, -10, 6, -3, GraveStone).Box(-11, 7, -4, -11, 7, -3, GraveMoss)    // the ring of grave-stones
            .Box(9, 1, -5, 10, 5, -4, GraveStone).Box(-8, 1, -11, -7, 7, -10, GraveStone)
            .Box(5, 1, -11, 6, 6, -10, GraveStone).Box(6, 7, -11, 6, 7, -11, GraveMoss)
            .Box(-11, 1, 6, -10, 5, 7, GraveStone).Box(10, 1, 5, 11, 6, 6, GraveStone)
            .Box(-2, 1, -12, 1, 4, -11, GraveStone).Box(-1, 5, -12, 0, 5, -11, GraveStone)     // the tallest, a cross-headed one
            .Box(-9, 1, 8, -9, 14, 8, BarkDark).Box(-9, 10, 8, -6, 10, 8, BarkDark)            // the dead tree
            .Box(-12, 12, 8, -9, 12, 8, BarkDark).Box(-6, 7, 8, -6, 9, 8, Bone)                // bones hung from it
            .Box(-3, 1, 9, -3, 1, 9, Bone).Box(2, 1, 9, 2, 1, 9, Bone)                         // skulls along the way in
            .Box(-3, 1, 12, -3, 1, 12, Bone).Box(2, 1, 12, 2, 1, 12, Bone)
            .Box(6, 1, 9, 8, 1, 9, Bone).Box(-6, 1, 3, -6, 1, 5, Bone),

        // A witch coven: a black iron cauldron over a fire on a clearing of trampled leaf-mould, its brew glowing green, three
        // crooked huts of sticks and thatch leaning round it, and charms of bone and violet rag hung on stakes.
        "witch" => new Builder()
            .Box(-12, 0, -12, 11, 0, 12, MudWet).Box(-5, 0, -4, 4, 0, 5, Mud)
            .Box(-3, 1, -2, 2, 1, 3, Dark)                                                     // the fire's embers
            .Box(-3, 2, -2, 2, 5, 3, CauldronIron).Box(-2, 6, -1, 1, 6, 2, Brew)               // the cauldron and its brew
            .Box(-1, 7, 0, 0, 8, 1, Brew)                                                      // bubbling over
            .Box(-11, 1, -11, -6, 5, -6, BarkDark).Box(-10, 6, -10, -7, 8, -7, HutThatch)      // the crooked huts
            .Box(-9, 9, -9, -8, 10, -8, HutThatch).Box(-8, 1, -6, -8, 3, -6, Dark)
            .Box(6, 1, -11, 11, 4, -6, BarkDark).Box(7, 5, -10, 10, 7, -7, HutThatch).Box(8, 8, -9, 9, 9, -8, HutThatch)
            .Box(8, 1, -6, 8, 3, -6, Dark)
            .Box(-11, 1, 5, -7, 4, 9, BarkDark).Box(-10, 5, 6, -8, 7, 8, HutThatch).Box(-9, 8, 7, -9, 8, 7, HutThatch)
            .Box(8, 1, 5, 8, 7, 5, BarkDark).Box(8, 6, 6, 8, 6, 6, Bone).Box(8, 5, 4, 8, 5, 4, Charm)   // charms on stakes
            .Box(-4, 1, 10, -4, 6, 10, BarkDark).Box(-4, 5, 11, -4, 5, 11, Charm).Box(-4, 4, 9, -4, 4, 9, Bone)
            .Box(3, 1, 10, 3, 6, 10, BarkDark).Box(3, 6, 11, 3, 6, 11, Bone),

        // The dragon's lair: a scorched hollow in the hills, a ring of blackened boulders, the hoard heaped in the middle,
        // the bones and broken arms of those who came for it, embers still glowing.
        "dragon" => new Builder()
            .Box(-13, 0, -13, 12, 0, 12, DarkRock).Box(-9, 0, -9, 8, 0, 8, Dark)                 // scorched ground
            .Box(-13, 1, -13, -10, 5, -6, DarkRock).Box(9, 1, -12, 12, 6, -5, DarkRock)          // blackened boulders round it
            .Box(-13, 1, 3, -10, 4, 10, DarkRock).Box(9, 1, 4, 12, 5, 11, DarkRock).Box(-4, 1, -13, 4, 7, -10, DarkRock)
            .Box(-6, 1, -5, 5, 2, 4, Gold).Box(-4, 3, -3, 3, 4, 2, Gold).Box(-2, 5, -1, 1, 5, 0, Gold) // the hoard
            .Box(6, 1, 6, 7, 1, 8, Gold).Box(-8, 1, 6, -7, 1, 6, Gold)                          // spilled coin
            .Box(-2, 6, -2, -2, 6, -2, Crystal).Box(3, 3, 3, 3, 3, 3, CrystalPale)                // gems in it
            .Box(7, 1, -3, 7, 1, 1, Bone).Box(-8, 1, -2, -8, 1, 2, Bone).Box(2, 1, 8, 5, 1, 8, Bone) // bones
            .Box(-7, 2, -4, -7, 3, -4, Bone)                                                    // a skull
            .Box(5, 1, -7, 5, 6, -7, Iron).Box(4, 4, -7, 6, 4, -7, Iron)                         // a sword stood in the ground
            .Box(-6, 1, 7, -4, 3, 9, Iron),                                                      // a dented helm and shield

        "hydra" => new Builder()
            .Box(-12, 0, -12, 11, 0, 12, BogMud).Box(-9, 0, -8, 8, 0, 8, MudWet)
            .Box(-6, 0, -5, 5, 0, 5, BogPool)                                                  // the pool it sleeps in
            .Box(-12, 1, -12, -9, 2, 12, BogMud).Box(9, 1, -12, 11, 2, 12, BogMud)              // the churned rim
            .Box(-12, 1, -12, 11, 2, -10, BogMud)
            .Box(-12, 3, -11, -12, 12, -11, Reed).Box(-11, 3, -4, -11, 10, -4, Reed).Box(-12, 3, 6, -12, 11, 6, Reed)
            .Box(11, 3, -10, 11, 13, -10, Reed).Box(10, 3, 0, 10, 9, 0, Reed).Box(11, 3, 9, 11, 12, 9, Reed)
            .Box(-12, 13, -11, -12, 14, -11, Hide).Box(11, 14, -10, 11, 15, -10, Hide)          // bulrush heads
            .Box(6, 1, 9, 6, 5, 13, BarkDark).Box(6, 3, 11, 6, 3, 11, Wood)                    // a broken cart wheel
            .Box(-8, 1, 9, -6, 3, 11, Iron).Box(-7, 4, 10, -7, 4, 10, Iron)                     // a fallen town bell
            .Box(-3, 1, 10, -1, 1, 12, Gold).Box(2, 1, 11, 3, 1, 11, Gold).Box(-10, 3, -1, -10, 3, 0, Gold) // spilled gold
            .Box(8, 3, -6, 8, 5, -4, CrabShell).Box(-10, 3, 2, -10, 5, 4, MerScale)                     // shields of every colour
            .Box(3, 1, -9, 6, 1, -9, Bone).Box(-6, 1, -8, -6, 1, -6, Bone),

        // The basilisk: a hollow of cracked rock and stone dust, and round it the statues of those who came too close,
        // a soldier still raising his shield, another fallen on his knees, a horse turned to stone.
        "basilisk" => new Builder()
            .Box(-12, 0, -12, 11, 0, 11, DarkRock).Box(-9, 1, -10, 8, 3, 4, Rock)
            .Box(-7, 4, -9, 6, 6, 1, Rock).Box(-5, 7, -8, 4, 8, -2, DarkRock)
            .Clear(-3, 1, 0, 2, 4, 4).Box(-3, 1, -1, 2, 4, -1, Dark)                                 // the way in
            .Box(-6, 0, 6, 5, 0, 11, GraveStone)                                                    // stone dust
            .Box(-10, 1, 6, -9, 6, 7, GraveStone).Box(-10, 7, 6, -9, 8, 7, GraveStone)              // a soldier, his shield up
            .Box(-11, 3, 8, -11, 7, 9, GraveStone).Box(-8, 4, 7, -8, 9, 7, GraveStone)
            .Box(7, 1, 7, 8, 3, 8, GraveStone).Box(7, 4, 7, 8, 5, 8, GraveStone)                     // another on his knees
            .Box(8, 1, -8, 10, 4, -3, GraveStone).Box(8, 5, -9, 10, 6, -2, GraveStone)               // a horse of stone
            .Box(9, 7, -2, 10, 9, -1, GraveStone)
            .Box(-11, 1, -6, -10, 2, -3, GraveStone).Box(-12, 1, -2, -11, 1, -1, GraveStone)          // a statue fallen to pieces
            .Box(3, 1, 9, 3, 1, 9, Bone).Box(-4, 1, 10, -3, 1, 10, Iron),

        _ => null,
    };
}
