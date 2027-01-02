using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// Detailed models sculpted in shapes (<see cref="Sculpt"/>) rather than drawn voxel by voxel, so each can be
/// built at any voxel size: orcs (rounded green bodies, tusks, tattered kilts in the owner's colour, leather
/// straps, iron plates with rivets), wolves, and a moss-covered stone golem in armour plates
/// with an orc on its back. Sizes are in sculpt units (a thirty-second of a block, 1.56 cm): an orc stands
/// about 62 units (a metre) tall, a wolf 36 at the ears, the golem 200 (3.1 m).
/// </summary>
public static partial class Sculpted
{
    private static FineMaterial M(float r, float g, float b, Surface s = Surface.Plain) => new(new Color(r, g, b), s);
    private static Vector3 V(float x, float y, float z) => new(x, y, z);

    /// <summary>A wyvern rigged as a person: on the ground it goes on all fours (<see cref="RigDef.Fours"/>).</summary>
    private static RigDef OnAllFours(RigDef def)
    {
        def.Fours = true;
        return def;
    }

    /// <summary>A centaur whose upper body is model <paramref name="man"/> (see <see cref="RigDef.Man"/>).</summary>
    private static RigDef WithMan(RigDef def, string man)
    {
        def.Man = man;
        return def;
    }

    /// <summary>Such an upper body, drawn only on its beast's shoulders, and so never further off than the beast is in parts.</summary>
    private static RigDef AsMan(RigDef def)
    {
        (def.OnBeast, def.Far) = (true, false);
        return def;
    }

    /// <summary>One with a fish's tail in place of legs (<see cref="RigDef.Tail"/>).</summary>
    private static RigDef OnATail(RigDef def)
    {
        def.Tail = true;
        return def;
    }

    /// <summary>One with a basket of its own on its back (<see cref="RigDef.Basket"/>).</summary>
    private static RigDef WithBasket(RigDef def, float x, float y, float z, float size)
    {
        def.Basket = new Vector4(x, y, z, size);
        return def;
    }

    /// <summary>One of the walking dead (<see cref="RigDef.Shambles"/>).</summary>
    private static RigDef Shambling(RigDef def)
    {
        def.Shambles = true;
        return def;
    }

    private static readonly FineMaterial OrcSkin = M(0.5f, 0.7f, 0.3f), OrcSkinDark = M(0.39f, 0.57f, 0.23f), OrcSkinLight = M(0.6f, 0.78f, 0.37f);
    private static readonly FineMaterial OrcEye = new(new Color(1f, 0.28f, 0.1f), Surface.Glow);
    private static readonly FineMaterial Bone = M(0.9f, 0.86f, 0.72f), BoneDark = M(0.74f, 0.69f, 0.55f);
    private static readonly FineMaterial Hair = M(0.17f, 0.12f, 0.09f);
    private static readonly FineMaterial Hide = M(0.52f, 0.39f, 0.27f), HideDark = M(0.4f, 0.3f, 0.2f);
    private static readonly FineMaterial Leather = M(0.5f, 0.32f, 0.17f), LeatherDark = M(0.36f, 0.23f, 0.12f);
    private static readonly FineMaterial Rope = M(0.66f, 0.55f, 0.36f);
    // Iron is drawn plain rather than as shiny metal: without reflections to show, metal comes out nearly black.
    private static readonly FineMaterial Iron = M(0.66f, 0.67f, 0.7f), IronDark = M(0.47f, 0.48f, 0.51f),
        IronLight = M(0.82f, 0.83f, 0.86f, Surface.Metal);
    private static readonly FineMaterial Wood = M(0.5f, 0.33f, 0.17f), WoodPlanks = M(0.5f, 0.34f, 0.18f, Surface.Planks);
    private static readonly FineMaterial Fur = M(0.62f, 0.6f, 0.57f), FurDark = M(0.44f, 0.42f, 0.4f);
    private static readonly FineMaterial Dark = M(0.1f, 0.09f, 0.09f);
    private static readonly FineMaterial Stone = M(0.74f, 0.72f, 0.67f), StoneLight = M(0.85f, 0.83f, 0.78f),
        StoneWarm = M(0.78f, 0.7f, 0.58f), StoneDark = M(0.56f, 0.55f, 0.52f);
    private static readonly FineMaterial Moss = M(0.45f, 0.58f, 0.2f), MossDark = M(0.31f, 0.44f, 0.15f);
    private static readonly FineMaterial GolemEye = new(new Color(1f, 0.7f, 0.25f), Surface.Glow);
    private static readonly FineMaterial Team = new(new Color(1f, 0, 0, 0)), TeamDark = new(new Color(0.7f, 0, 0, 0)), TeamDeep = new(new Color(0.5f, 0, 0, 0));

    private static readonly Role[] Person = { Role.LegA, Role.LegB, Role.Body, Role.Head, Role.ArmA, Role.ArmB };
    private const int LegL = 0, LegR = 1, Body = 2, Head = 3, ArmL = 4, ArmR = 5;

    /// <summary>An orc's pivots: hips, waist, neck, shoulders.</summary>
    private static readonly Vector3[] OrcPivots = { V(-6, 23, 0), V(6, 23, 0), V(0, 23, 0), V(0, 45, 3), V(-13, 42, 0), V(13, 42, 0) };

    /// <summary>The sculpted models, by the model name units use (see <see cref="UnitModels.ForFaction"/>), plus the golem.</summary>
    public static Dictionary<string, RigDef> Rigs => _rigs ??= Limbed(MakeRigs());
    private static Dictionary<string, RigDef>? _rigs;

    // Built on first use: static fields are set in the order they are written, and these use ones further down.
    private static Dictionary<string, RigDef> MakeRigs() => new()
    {
        // The low-poly Settlers (Sculpted.Meshes): designed with Meshy AI, cut down and painted flat. The shared base
        // units' models are the Settlers' look: other factions have their own ("orcs/spearman" and the rest, see
        // UnitModels.ForFaction).
        ["knight"] = Low("knight"),
        ["worker"] = Low("worker"),
        ["foreman"] = Low("foreman"),
        ["militia"] = Low("militia"),
        ["spearman"] = Low("spearman"),
        ["pathfinder"] = Low("pathfinder"),
        ["archer"] = Low("archer"),
        ["rider"] = Low("rider", stride: 5f, bob: 1.5f),
        ["mage"] = Low("mage"),
        ["battle_mage"] = Low("battle_mage"),
        ["longbowman"] = Low("longbowman"),
        ["ranger"] = Low("ranger"),
        ["lancer"] = Low("lancer", stride: 5f, bob: 1.5f),
        ["outrider"] = Low("outrider", stride: 5.5f, bob: 1.5f),
        ["tunneller"] = Low("tunneller"),
        ["demolisher"] = Low("demolisher"),
        ["battle_priest"] = Low("battle_priest"),
        ["healer"] = Low("healer"),
        ["seer"] = Low("seer"),
        ["sapper"] = Low("sapper"),
        ["wolfheart"] = Low("wolfheart"),
        ["siege_engineer"] = Low("siege_engineer"),
        ["master_builder"] = Low("master_builder"),
        ["marshal"] = Low("marshal"),
        ["bowmaster"] = Low("bowmaster"),
        ["horselord"] = Low("horselord", stride: 5f, bob: 1.5f),
        ["breachmaster"] = Low("breachmaster"),
        ["archmage"] = Low("archmage"),
        // The other factions, low-poly as the Settlers are (designed with Meshy AI, scripts/meshy-lowpoly.py). The
        // Dwarves: stocky, huge braided beards, iron and leather.
        ["dwarves/worker"] = Low("dwarves_worker", stride: 1f),
        ["dwarves/sapper"] = Low("dwarves_sapper", stride: 1f),
        ["ironshield"] = Low("ironshield", stride: 1f),
        ["crossbowman"] = Low("crossbowman", stride: 1f),
        ["runesmith"] = Low("runesmith", stride: 1f),
        // The Orcs: hulking, olive green skin and ivory tusks, in hide, bone and iron; the shaman's orb lit.
        ["orcs/worker"] = Low("orcs_worker"),
        ["orcs/spearman"] = Low("orcs_spearman"),
        ["orcs/archer"] = Low("orcs_archer"),
        ["orcs/rider"] = Low("orcs_rider", stride: 1.3f, bob: 1.3f),
        ["orcs/sapper"] = Low("orcs_sapper"),
        ["orcs/mage"] = Low("orcs_mage"),
        ["orcs/healer"] = Low("orcs_healer"),
        ["war_drummer"] = Low("war_drummer"),
        // The Orcs' beast mounts: an orc astride a dire wolf and a war boar, and a warlord on a stone giant's
        // shoulders, the giant's eyes lit.
        ["wolf_rider"] = Low("wolf_rider", stride: 1.4f, bob: 1.3f),
        ["tusker"] = Low("tusker", stride: 1.3f, bob: 1.3f),
        ["giant_rider"] = Low("giant_rider", stride: 4f, bob: 3f),
        // The Deepfolk's hive insects: an ant-like skitterling, a bloated spitter with its acid sac lit, a digging beetle.
        ["skitterling"] = Low("skitterling", stride: 1.2f, bob: 0.5f),
        ["spitter"] = Low("spitter", stride: 1.1f, bob: 0.6f),
        ["burrower"] = Low("burrower", stride: 1.1f, bob: 0.5f),
        // The Elves: tall and slender, long ears, in leaf green, silver and gold; the druid's seed and the treant's
        // eyes lit.
        ["elves/worker"] = Low("elves_worker"),
        ["elves/sapper"] = Low("elves_sapper"),
        ["glade_warden"] = Low("glade_warden"),
        ["elf_archer"] = Low("elf_archer"),
        ["druid"] = Low("druid"),
        // The wildwood queen (scripts/restyle/wildwood_queen.py, no Meshy model): the elf archer an eighth bigger, repainted
        // emerald and gold, crowned with antlers.
        ["wildwood_queen"] = Low("wildwood_queen"),
        ["treant"] = Low("treant", stride: 1.6f, bob: 1.5f),
        // The Reptilians: crocodile-snouted lizardfolk with long tails, in bone, reed and turtle shell; a raptor rider.
        ["reptilians/worker"] = WithBasket(Low("reptilians_worker"), 2f, 55f, -8.5f, 0.68f),
        ["reptilians/sapper"] = Low("reptilians_sapper"),
        ["scale_guard"] = Low("scale_guard"),
        ["blowpiper"] = Low("blowpiper"),
        ["marsh_shaman"] = Low("marsh_shaman"),
        ["raptor_rider"] = Low("raptor_rider", stride: 1.6f, bob: 1.2f),
        // The swamp king (scripts/restyle/swamp_king.py, no Meshy model): the scale guard a quarter bigger, repainted old
        // and mossy, crowned in bone.
        ["swamp_king"] = Low("swamp_king", stride: 1.4f, bob: 1.1f),
        // Clan Kage: ratfolk ninja, big round ears and long pink tails, in dark wrappings with the clan's sash.
        ["kage/worker"] = Low("kage_worker"),
        ["kage/sapper"] = Low("kage_sapper"),
        ["kunoichi"] = Low("kunoichi"),
        ["shinobi"] = Low("shinobi"),
        ["shuriken_thrower"] = Low("shuriken_thrower"),
        ["shadow_caster"] = Low("shadow_caster"),
        ["master_ninja"] = Low("master_ninja"),
        // The champions (scripts/restyle/champions.py, no Meshy models): each faction's soldier grown bigger, repainted
        // and crowned: the orc warchief's tusk crown, the dwarf thane's gilded plate, the brood champion's crystal ridge, the
        // elven blademaster's silver, the thorn knight's bark and thorns, the death knight's black iron.
        ["orc_warchief"] = Low("orc_warchief"),
        ["dwarf_thane"] = Low("dwarf_thane"),
        ["brood_champion"] = Low("brood_champion", stride: 1.6f, bob: 0.8f),
        ["elf_blademaster"] = Low("elf_blademaster"),
        ["thorn_knight"] = Low("thorn_knight"),
        ["death_knight"] = Low("death_knight"),
        // The Fey: small and slight, pale skin, lilac hair and glassy dragonfly wings, in petals and bark; the wisp a
        // tiny fairy in a swirl of witchfire, the wild huntsman on a white stag.
        ["fey/worker"] = Low("fey_worker"),
        ["fey/sapper"] = Low("fey_sapper"),
        ["fey/healer"] = Low("fey_healer"),
        ["sprite"] = Low("sprite"),
        ["wisp"] = Low("wisp"),
        ["enchanter"] = Low("enchanter"),
        ["wild_huntsman"] = Low("wild_huntsman", stride: 1.8f, bob: 1.2f),
        // The Gravebound (scripts/restyle/gravebound.py, no Meshy model): sculpted by hand in voxels as bare bone, the skeleton
        // with a rusted spear and a round shield of its owner's colour, the bone archer hooded and with a quiver, the grave
        // rider a skeleton knight on a dead horse with its ribs bare, the gravecaller robed with a lantern of grave-light,
        // the lich crowned in a high-collared mantle; soul-fire eyes lit violet.
        ["skeleton"] = Low("skeleton"),
        ["bone_archer"] = Low("bone_archer"),
        ["grave_rider"] = Low("grave_rider", stride: 5f, bob: 1.5f),
        ["gravecaller"] = Low("gravecaller"),
        ["lich"] = Low("lich"),
        // The colossi (scripts/restyle/colossi.py, no Meshy model), sculpted by hand in voxels five times a man's height:
        // the Settlers' iron colossus, a knight of riveted plate round a glowing furnace, a hammer and a great sword; the
        // Orcs' war mammoth, shaggy and tusked, a war-tower of orc archers on its back; the Gravebound's bone colossus, a
        // giant of fused bones round a core of soul-fire, a scythe of bone for a forearm. Long, slow strides.
        ["iron_colossus"] = LowLit("iron_colossus", 4.5f, 2.5f, Color.Color8(255, 150, 40), Color.Color8(255, 222, 130)),
        ["war_mammoth"] = LowLit("war_mammoth", 5f, 2.5f, Color.Color8(255, 60, 30)),
        ["bone_colossus"] = LowLit("bone_colossus", 4.5f, 2.5f, Color.Color8(166, 92, 255), Color.Color8(226, 196, 255)),
        ["elder_treant"] = LowLit("elder_treant", 4.5f, 2.5f, Color.Color8(150, 255, 90), Color.Color8(220, 255, 170)),
        ["rune_golem"] = LowLit("rune_golem", 4.5f, 2.5f, Color.Color8(255, 190, 60), Color.Color8(255, 236, 150)),
        ["brood_mother"] = LowLit("brood_mother", 5f, 2.5f, Color.Color8(150, 230, 40), Color.Color8(220, 255, 120)),
        ["swamp_leviathan"] = LowLit("swamp_leviathan", 5f, 2.5f, Color.Color8(255, 210, 40), Color.Color8(255, 245, 160)),
        ["shadow_oni"] = LowLit("shadow_oni", 4.5f, 2.5f, Color.Color8(190, 90, 255), Color.Color8(240, 200, 255)),
        ["erlking"] = LowLit("erlking", 4.5f, 2.5f, Color.Color8(150, 220, 255), Color.Color8(230, 248, 255)),
        // The city-states' troops (issue #303): the centaurs are a horse's body and, rising from its breast, a person's,
        // each on bones of its own (scripts/restyle/centaurs.py; DetailedUnits.Centaurs.cs). The rest are rigged Meshy units reshaped (scripts/restyle/reshape.py), so they
        // move on bones: the goblins (small, big-headed, yellow-green, long-eared), ogres (half again as tall, broad,
        // sallow, pot-bellied and tusked) and troll (tall, stooped, long-armed, grey-green, long-nosed, moss and stones
        // on its back) from the Orcs, the kobolds (small rust-scaled lizards with bone horns) from the Reptilians, the
        // merfolk (cut at the waist and set on a scaled fish tail, fins for ears) from the Elves' worker. The goblins'
        // and kobolds' yellow eyes, the troll's pale ones, the bomb's fuse, the digger's candle and crystal lit.
        ["goblin_cutthroat"] = LowLit("goblin_cutthroat", GoblinEye),
        ["goblin_slinger"] = LowLit("goblin_slinger", GoblinEye),
        ["goblin_bomber"] = LowLit("goblin_bomber", GoblinEye,
            Color.Color8(255, 130, 30), Color.Color8(255, 220, 90)),
        ["ogre_brute"] = LowLit("ogre_brute", 1.6f, 1.5f),
        ["ogre_hurler"] = LowLit("ogre_hurler", 1.6f, 1.5f),
        ["troll"] = LowLit("troll", 1.6f, 1.5f, Color.Color8(255, 236, 150)),
        ["kobold_digger"] = LowLit("kobold_digger", GoblinEye,
            Color.Color8(255, 236, 150), Color.Color8(150, 110, 255)),
        ["kobold_spear"] = LowLit("kobold_spear", GoblinEye),
        ["merfolk_trident"] = OnATail(LowLit("merfolk_trident")),
        ["merfolk_harpooner"] = OnATail(LowLit("merfolk_harpooner")),
        ["centaur_archer"] = WithMan(LowLit("centaur_archer", 1.8f, 1.2f), "centaur_archer_man"),
        ["centaur_lancer"] = WithMan(LowLit("centaur_lancer", 1.8f, 1.2f), "centaur_lancer_man"),
        ["centaur_archer_man"] = AsMan(LowLit("centaur_archer_man")),
        ["centaur_lancer_man"] = AsMan(LowLit("centaur_lancer_man")),
        // The wild monsters most often met, low-poly as the factions are (designed with Meshy AI, scripts/meshy-lowpoly.py
        // with NOTEAM=1: a wild beast has no owner's colour to wear): a grey wolf and a tusked boar, a red deer stag, a
        // black and orange spider, a yellow-jacket hornet, an orange crab, a slate cave crawler, a mud and root bog horror,
        // a blue-black shade stalker, the blight's hound and brute, and the gnolls, hyena-headed raiders with a flail (cut
        // into limbs as a person is). Eyes lit (the boar's, spider's, stalker's and the blight's, and its purple cracks);
        // the hornet hovers a third of its height over the ground.
        ["wolf"] = Low("wolf", 1.1f, 1f),
        ["boar"] = Low("boar", 1.2f, 1f),
        ["deer"] = Low("deer", 1.3f, 1f),
        ["shade_stalker"] = Low("shade_stalker", 1.3f, 1f),
        ["blight_hound"] = Low("blight_hound", 1.3f, 1f),
        ["giant_spider"] = Low("giant_spider", 1.6f, 0.5f),
        ["giant_hornet"] = Low("giant_hornet", 1.2f, 2f, lift: 11),
        ["cave_crawler"] = Low("cave_crawler", 1.1f, 0.5f),
        ["giant_crab"] = Low("giant_crab", 1.4f, 0.8f),
        ["bog_horror"] = Low("bog_horror", 1.6f, 1.5f),
        ["blight_brute"] = Low("blight_brute", 2f, 2f),
        ["gnoll"] = Low("gnoll"),
        // The barrow wight (scripts/restyle/wight.py, no Meshy model): the knight's low-poly model and rig repainted as a
        // dead knight in rusted mail and grave cloth, its eyes lit a cold blue (cut into limbs as a person is).
        ["barrow_wight"] = Shambling(Low("barrow_wight")),
        // The werewolf (scripts/restyle/werewolf.py, no Meshy model): the low-poly gnoll a third as tall again, its flail
        // gone, repainted grey with a dark mane and silver eyes lit; rigged as the gnoll is.
        ["werewolf"] = Low("werewolf", 1.6f, 1.5f),
        // The hydra (scripts/restyle/boxmodels.py): its box model in UnitModels.cs made four times finer and smoothed into
        // low-poly by scripts/voxel-lowpoly.py, its yellow eyes lit; on four legs, it moves in one piece.
        ["hydra"] = LowLit("hydra", 3f, 1.5f, Color.Color8(255, 219, 51)),
        // The basilisk (scripts/restyle/basilisk.py, no Meshy model): sculpted in voxels, smoothed into low-poly by
        // scripts/voxel-lowpoly.py, its eyes of green fire lit; on a beast's bones (scripts/rig-beast.py), its legs out
        // to the sides so it walks as a lizard does.
        ["basilisk"] = LowLit("basilisk", 1.6f, 0.8f, Color.Color8(120, 255, 110)),
        // The bandit (scripts/restyle/bandit.py, no Meshy model): the pathfinder's low-poly model and rig repainted as a
        // hooded outlaw in a patched green cloak, a dark scarf over the face (cut into limbs as a person is).
        ["bandit"] = Low("bandit"),
        // The coven witch (scripts/restyle/reshape.py `witch`, no Meshy model yet): the Settlers' healer made a bent,
        // grey-green hag in a dark green dress, a patched violet shawl and hood, a tall crooked black hat (rigged with the
        // head: the `hat` hint in scripts/rig-lowpoly.py) and a hooked nose; her eyes and the lantern on her staff burn
        // with green witch-fire, lit.
        ["witch"] = LowLit("witch", Color.Color8(140, 255, 90)),
        // The mercenary companies (scripts/restyle/companies.py): the Settlers repainted in each company's colours.
        ["raven_captain"] = Low("raven_captain"),
        ["raven_shield"] = Low("raven_shield"),
        ["raven_crossbow"] = Low("raven_crossbow"),
        ["sash_captain"] = Low("sash_captain"),
        ["sash_blade"] = Low("sash_blade"),
        ["sash_archer"] = Low("sash_archer"),
        ["dune_captain"] = Low("dune_captain", stride: 5f, bob: 1.5f),
        ["dune_lancer"] = Low("dune_lancer", stride: 5f, bob: 1.5f),
        ["dune_outrider"] = Low("dune_outrider", stride: 5f, bob: 1.5f),
        ["cowl_captain"] = Low("cowl_captain"),
        ["cowl_longbow"] = Low("cowl_longbow"),
        ["cowl_spear"] = Low("cowl_spear"),
        ["oath_captain"] = Low("oath_captain"),
        ["oath_knight"] = Low("oath_knight"),
        ["oath_sister"] = Low("oath_sister"),
        // The harpy (scripts/restyle/harpy.py, no Meshy model): a lean bird-woman sculpted at the Meshy scale, her arms her
        // wings (grey feathers hanging behind each arm), rigged as a person is so the wings beat as the arms spread (Flap).
        ["harpy"] = Low("harpy"),
        // The gargoyle (scripts/restyle/gargoyle.py, no Meshy model): living stone, ram-horned, its wings of stone membrane
        // behind its arms (rigged so they beat as the arms spread, as the harpy's), its eyes and the cracks in its hide
        // glowing like embers; by day the same shape weathered pale with lichen and dead eyes (DetailedUnits.Perch.cs).
        ["gargoyle"] = LowLit("gargoyle", Color.Color8(255, 122, 30), Color.Color8(255, 184, 74)),
        ["gargoyle_stone"] = Low("gargoyle_stone"),
        // The dragon, a wyvern sculpted in scripts/restyle/dragon.py: amber eyes and the fire in its throat lit; long, slow
        // strides. On the ground it goes on all fours, its folded wings its forelegs (DetailedUnits.Wyvern.cs, issue #578).
        ["dragon"] = OnAllFours(LowLit("dragon", 2.6f, 1.6f, Color.Color8(255, 196, 54), Color.Color8(255, 112, 28))),
        // The players' flyers (scripts/restyle/flyers.py, no Meshy model): the glider, a scout on canvas wings, and the Orcs'
        // skyreaver on wings of hide, both sculpted at the Meshy scale with the wings behind their arms, rigged so the wings
        // beat as the arms spread (Flap), as the harpy's do.
        ["glider"] = Low("glider"),
        ["skyreaver"] = LowLit("skyreaver", Color.Color8(255, 60, 30)),
        // The pirates (no Meshy model): the Settlers' rigged foreman reshaped (scripts/restyle/reshape.py) into a man in a
        // red headscarf, an eyepatch and a striped shirt, a cutlass in the fist, so he moves on bones.
        ["pirate"] = LowLit("pirate"),
        // The warlord and his four marauders (scripts/restyle/wildfolk.py, no Meshy model): the Settlers' breachmaster,
        // wolfheart, spearman, militia and ranger made a warband in rust red, black iron, hide and horns, each with the
        // gear of what he is; the warlord's eyes burning through his helm's slit, his banner on his back.
        ["warlord"] = LowLit("warlord", 1.5f, 1.4f, Color.Color8(255, 140, 38)),
        ["marauder"] = LowLit("marauder"),
        ["marauder_shield"] = LowLit("marauder_shield"),
        ["marauder_pike"] = LowLit("marauder_pike"),
        ["marauder_bow"] = LowLit("marauder_bow"),
        // From the same script: the necromancer (the seer in black, a horned skull on his staff, its eyes and his burning
        // green), his risen dead (the militia rotted, ribs bare, one eye lit), the skinchanger (the Elves' worker drawn out
        // gaunt and grey, a worker's empty skin down its back) and the vaults' sentinel (the rune golem in black stone, old
        // bronze and violet crystal).
        ["necromancer"] = LowLit("necromancer", WitchLight),
        ["risen_dead"] = Shambling(LowLit("risen_dead", WitchLight)),
        ["skinchanger"] = LowLit("skinchanger", Color.Color8(255, 246, 200)),
        ["vault_sentinel"] = LowLit("vault_sentinel", 2.2f, 1.6f, Color.Color8(180, 120, 255)),
        // The rarer ones still sculpted (issue #303, scripts/restyle/monsters.py) at the Meshy models' scale in their noisy,
        // hand-painted way: the cave wyrm, the blight horror and the dusk tree's warden; the wyrm's crystals and the
        // warden's veins and specks lit.
        ["cave_wyrm"] = LowLit("cave_wyrm", 3f, 1.5f, Color.Color8(180, 120, 255), Color.Color8(226, 196, 255)),
        ["blight_horror"] = LowLit("blight_horror", 3.2f, 2.6f, BlightEye, BlightVein, BlightVeinLight),
        ["dusk_warden"] = LowLit("dusk_warden", 3.2f, 2.6f, Color.Color8(77, 230, 242), Color.Color8(214, 150, 240)),
        // The siege engines (scripts/restyle/machines.py), every faction's: built beam by beam out of parts that work
        // (Sculpted.Machines.cs), their owner's colour on banners, shields and pennants.
        ["catapult"] = LowLit("catapult", 1.6f, 0f),
        ["battering_ram"] = LowLit("battering_ram", 1.6f, 0f),
        ["siege_tower"] = LowLit("siege_tower", 1.6f, 0f),
        // The ships (scripts/restyle/ships.py): sculpted a sixteenth of a block to the voxel in the same hand-painted
        // way, planked hulls with a wale, sails and pennants in their owner's colour and their lanterns lit; each hull's
        // keel sits its sink below the water line and its deck at UnitModels.DeckHeight, where those aboard stand.
        ["rockmaw"] = MawRig(),
        ["ship"] = ShipImportedRig("ship", "res://models/ship.vox.gz", 12, 2, ShipLamp),
        ["fishing_boat"] = ShipImportedRig("fishing_boat", "res://models/fishing_boat.vox.gz", 7, 2, ShipLamp),
        ["schooner"] = ShipImportedRig("schooner", "res://models/schooner.vox.gz", 10, 2, ShipLamp),
        ["bombard_ship"] = ShipImportedRig("bombard_ship", "res://models/bombard_ship.vox.gz", 14, 2, ShipLamp),
        // The pirates' sloop (scripts/restyle/ships.py): tarred black, a black sail with a bone-white skull.
        ["pirate_sloop"] = ShipImportedRig("pirate_sloop", "res://models/pirate_sloop.vox.gz", 9, 2, ShipLamp),
        // The last units in the old block look: the delver (scripts/restyle/wildfolk.py) is the archer dressed for the deep
        // caves, his brow lamp and crystal staff lit; the caravan's mule, the pack pony and the carts' ox
        // (scripts/restyle/haulers.py) are sculpted in the same hand-painted way and keep their owner's colour on bags
        // and cloth.
        ["delver"] = LowLit("delver", Color.Color8(255, 236, 150), Color.Color8(180, 120, 255)),
        ["caravan"] = LowLit("caravan", 1.3f, 1f),
        ["pack_pony"] = LowLit("pack_pony", 1.2f, 1f),
        // The cart is built of moving parts (scripts/restyle/machines.py) and drawn by an ox (DetailedUnits.Carts.cs).
        ["cart"] = LowLit("cart", 1.6f, 0f),
        ["ox"] = LowLit("ox", 1.4f, 1f),
        ["pack"] = LowLit("pack", 1f, 0f), // what a mule or a pony carries, on its back
        ["burden"] = LowLit("burden", 1f, 0f), // what a worker carries (DetailedUnits.Burdens.cs)
        ["tools"] = LowLit("tools", 1f, 0f), // what it works with (DetailedUnits.Trades.cs)
        ["golem"] = new RigDef
        {
            Roles = new[] { Role.LegA, Role.LegB, Role.Body, Role.Head, Role.ArmA, Role.ArmB, Role.Fixed },
            Pivots = new[] { V(-26, 78, 0), V(26, 78, 0), V(0, 78, 0), V(0, 160, 24), V(-50, 152, 5), V(50, 152, 5), V(0, 78, 0) },
            Build = Golem, StrideBlocks = 4f, LegSwing = 0.35f, ArmSwing = 0.25f, Lean = 0.5f, Bob = 3f, Blow = 0.6f, Far = true,
            Scenery = true,
        },
        // The hills' stone giants (issue #45): Sawyer's own model, made with Meshy AI, its eyes set glowing.
        ["stone_giant"] = MeshRig("res://models/lowpoly/stone_giant.vox.gz", "res://models/lowpoly/stone_giant.msh.gz",
            "res://models/lowpoly/stone_giant_lite.msh.gz", stride: 4f, bob: 3f,
            glows: new[] { (79, 182, 47, 82, 186, 50, GolemEye), (86, 182, 47, 89, 186, 50, GolemEye) }),
    };

    private static readonly Color GoblinEye = Color.Color8(255, 220, 40);
    private static readonly Color WitchLight = Color.Color8(115, 255, 128);
    private static readonly Color BlightEye = Color.Color8(255, 82, 26);
    private static readonly Color BlightVein = Color.Color8(170, 70, 232), BlightVeinLight = Color.Color8(214, 150, 255);

    // ---- Orcs ---------------------------------------------------------------------------------------

    private static FineGrid[] Grids(Sculpt[] s)
    {
        var g = new FineGrid[s.Length];
        for (int i = 0; i < s.Length; i++) g[i] = s[i].Grid;
        return g;
    }

    /// <summary>
    /// An orc standing at <paramref name="o"/> into the sculpts given for its legs, body, head and arms (the same
    /// sculpt may take several): hunched and broad, with a heavy jaw, tusks, glowing red eyes, a topknot, bare
    /// green arms with leather bracers, hide breeches and a tattered kilt in its owner's colour under a belt,
    /// and a strap across the chest. Hands at x = ±16.5, y = 19.5, z = 4 (the right one raised to y = 64 with
    /// <paramref name="raise"/>). <paramref name="legs"/> false leaves the legs out (a rider's are drawn sitting).
    /// </summary>
    private static void Orc(Sculpt legL, Sculpt legR, Sculpt body, Sculpt head, Sculpt armL, Sculpt armR, Vector3 o,
        bool legs = true, bool raise = false, int seed = 1)
    {
        Vector3 P(float x, float y, float z) => o + V(x, y, z);
        if (legs)
            foreach (int sd in new[] { -1, 1 })
            {
                var leg = sd < 0 ? legL : legR;
                leg.Limb(P(sd * 6, 23, 0), P(sd * 7.5f, 12, 1.5f), 5, 4.2f, Hide)
                   .Limb(P(sd * 7.5f, 13.5f, 1.5f), P(sd * 7.5f, 11, 1.5f), 4.7f, 4.5f, LeatherDark)  // knee wrap
                   .Limb(P(sd * 7.5f, 11, 1.5f), P(sd * 7.5f, 4, 0.8f), 4, 3.4f, OrcSkin)             // bare shins
                   .RoundBox(P(sd * 7.5f, 2.5f, 2.8f), V(4, 2.5f, 5.6f), 1.6f, OrcSkinDark)           // big feet
                   .RoundBox(P(sd * 7.5f, 4.6f, 1.2f), V(4.3f, 1, 4.3f), 1, Leather)                  // foot wraps
                   .Box(o.X + sd * 7.5f - 3.4f, o.Y, o.Z + 7.8f, o.X + sd * 7.5f + 3.4f, o.Y + 1.2f, o.Z + 8.8f, Bone); // toenails
                leg.Mottle(Hide, HideDark, 6, 0.3f, seed + 11);
            }

        // The body: belly, chest and a hunched back, a belt with a bone buckle, a kilt in the owner's colour.
        body.RoundBox(P(0, 23, 0.5f), V(9.5f, 4, 6.5f), 3, Hide)
            .Ball(P(0, 29, 2), V(10, 7.5f, 8), OrcSkin)
            .Ball(P(0, 36, 1.5f), V(12.5f, 8, 8.5f), OrcSkin)
            .Ball(P(0, 38.5f, -3), V(11, 7, 7), OrcSkin)
            .Ball(P(-5, 37.5f, 7.5f), V(5, 3.6f, 2.6f), OrcSkin).Ball(P(5, 37.5f, 7.5f), V(5, 3.6f, 2.6f), OrcSkin) // chest
            .Ball(P(0, 43, 0.5f), V(8.5f, 4, 6), OrcSkin);                                                        // shoulders' hump
        body.Mottle(OrcSkin, OrcSkinDark, 5, 0.17f, seed).Mottle(OrcSkin, OrcSkinLight, 9, 0.18f, seed + 1);
        body.Band(P(0, 34, 0), V(1, 1.15f, 0), 1.7f, Leather)                                                    // strap across the chest
            .RoundBox(P(0, 17.5f, 0.5f), V(10.6f, 5.5f, 7.6f), 2, Team)                                          // kilt
            .RoundBox(P(0, 21.2f, 0.5f), V(10.8f, 1, 7.8f), 0.8f, TeamDeep)
            .RoundBox(P(0, 24, 0.5f), V(10.4f, 1.9f, 7.4f), 1, Leather)                                          // belt
            .RoundBox(P(0, 24, 8), V(2.4f, 2.1f, 0.9f), 0.6f, Bone)                                             // bone buckle
            .Box(o.X - 1.2f, o.Y + 23.4f, o.Z + 8.6f, o.X + 1.2f, o.Y + 24.4f, o.Z + 9.2f, Dark);
        // Tattered hem: strips of the kilt cut back by different lengths, and darker strips between.
        for (int k = 0; k < 8; k++)
        {
            float x = -10.5f + k * 2.7f;
            float cut = 1.5f + 3.5f * Sculpt.Hash(k, seed, 3, 17);
            body.Box(o.X + x, o.Y + 11, o.Z - 8.5f, o.X + x + 1.3f, o.Y + 11 + cut, o.Z + 9, default, Sculpt.Op.Carve);
            if (k % 3 == 1) body.Box(o.X + x + 1.3f, o.Y + 12, o.Z - 8.5f, o.X + x + 2.6f, o.Y + 21, o.Z + 9, TeamDark, Sculpt.Op.Paint);
        }

        // The head, thrust forward: heavy jaw, brow, red eyes, tusks, pointed ears and a topknot.
        head.Limb(P(0, 42.5f, 1), P(0, 47.5f, 4), 4.8f, OrcSkinDark)
            .Ball(P(0, 51.5f, 6), V(6.8f, 7, 6.8f), OrcSkin)
            .RoundBox(P(0, 47, 8.6f), V(6.3f, 2.9f, 4.3f), 2, OrcSkin)
            .Box(o.X - 4.2f, o.Y + 48.4f, o.Z + 12.3f, o.X + 4.2f, o.Y + 49.1f, o.Z + 13.2f, OrcSkinDark)       // mouth
            .RoundBox(P(0, 54.2f, 11.2f), V(6.2f, 1.4f, 1.7f), 0.8f, OrcSkinDark)                               // brow
            .Ball(P(0, 50.2f, 12.6f), V(1.9f, 1.6f, 1.5f), OrcSkinDark);                                         // nose
        foreach (int sd in new[] { -1, 1 })
        {
            head.Box(o.X + sd * 1.4f, o.Y + 51.2f, o.Z + 10.8f, o.X + sd * 4.4f, o.Y + 52.8f, o.Z + 12.4f, OrcEye)
                .Limb(P(sd * 3.9f, 47.6f, 11.6f), P(sd * 4.7f, 52.4f, 13.4f), 1.3f, 0.5f, Bone)                // tusks
                .Limb(P(sd * 6, 52, 6), P(sd * 12, 55, 3.5f), 2.2f, 0.6f, OrcSkin);                              // ears
        }
        head.Ball(P(0, 58, 3), V(2.7f, 2.1f, 3.8f), Hair).Limb(P(0, 58, 0.5f), P(0, 55.5f, -5.5f), 1.9f, 1, Hair)
            .Mottle(OrcSkin, OrcSkinDark, 6, 0.2f, seed + 2);

        // Arms: big bare shoulders, leather bracers, fists.
        foreach (int sd in new[] { -1, 1 })
        {
            var arm = sd < 0 ? armL : armR;
            arm.Ball(P(sd * 13, 42, 0), 5.6f, OrcSkin);
            if (raise && sd > 0)
            {
                arm.Limb(P(14, 43, 0), P(19, 52, 1.5f), 4.8f, 4, OrcSkin)
                   .Limb(P(19, 52, 1.5f), P(20, 61, 3), 4.2f, 3.6f, OrcSkin)
                   .Limb(P(19.4f, 54, 1.8f), P(19.9f, 59, 2.7f), 4.5f, 4.1f, Leather)
                   .Ball(P(20, 64, 3.5f), V(3.6f, 3.8f, 3.6f), OrcSkinDark);
            }
            else
            {
                arm.Limb(P(sd * 14, 41, 0), P(sd * 16, 31, 1.5f), 4.8f, 4, OrcSkin)
                   .Limb(P(sd * 16, 31, 1.5f), P(sd * 16.5f, 22, 3.5f), 4.2f, 3.6f, OrcSkin)
                   .Limb(P(sd * 16.2f, 29, 2), P(sd * 16.5f, 24, 3.2f), 4.5f, 4.1f, Leather)
                   .Limb(P(sd * 16.2f, 27.3f, 2.4f), P(sd * 16.3f, 26.5f, 2.6f), 4.7f, 4.7f, LeatherDark)
                   .Ball(P(sd * 16.5f, 19.5f, 4), V(3.6f, 3.6f, 3.8f), OrcSkinDark);
            }
            arm.Mottle(OrcSkin, OrcSkinDark, 7, 0.22f, seed + 3 + sd);
        }
    }

    /// <summary>A fur mantle over an orc's shoulder (side -1 left, 1 right).</summary>
    private static void FurShoulder(Sculpt arm, Vector3 o, int sd, int seed) =>
        arm.Ball(o + V(sd * 13.5f, 44.5f, -0.5f), V(6.8f, 3.6f, 6.8f), Fur).Mottle(Fur, FurDark, 3, 0.4f, seed).Erode(2.5f, 0.25f, seed, Fur, FurDark);

    /// <summary>A horned iron helm on an orc's head.</summary>
    private static void HornedHelm(Sculpt head, Vector3 o)
    {
        head.RoundBox(o + V(0, 55.6f, 5.6f), V(7.6f, 3.8f, 7.6f), 3, Iron)
            .RoundBox(o + V(0, 53.2f, 5.6f), V(8, 1.1f, 8), 0.8f, IronDark);
        foreach (int sd in new[] { -1, 1 })
        {
            head.Ball(o + V(sd * 7.8f, 53.2f, 9.5f), 1.1f, IronLight).Ball(o + V(sd * 7.8f, 53.2f, 2), 1.1f, IronLight)
                .Limb(o + V(sd * 7, 56, 5), o + V(sd * 11, 59.5f, 6), 2.3f, 1.7f, Bone)
                .Limb(o + V(sd * 11, 59.5f, 6), o + V(sd * 12, 64.5f, 8.8f), 1.7f, 0.5f, Bone)
                .Box(o.X + sd * 8.2f, o.Y + 57.2f, o.Z + 4.6f, o.X + sd * 9.4f, o.Y + 59, o.Z + 6.8f, BoneDark, Sculpt.Op.Paint);
        }
    }

    // ---- Golem --------------------------------------------------------------------------------------

    private static readonly FineMaterial[] Stones = { Stone, StoneLight, StoneWarm, StoneDark };

    /// <summary>Weathers stone: patches of lighter, warmer and darker stone, chipped edges, and moss on what faces up.</summary>
    private static void Weather(Sculpt s, int seed, float moss = 0.5f)
    {
        s.Mottle(Stone, StoneLight, 14, 0.3f, seed).Mottle(Stone, StoneWarm, 19, 0.25f, seed + 1)
         .Mottle(Stone, StoneDark, 8, 0.14f, seed + 2)
         .Erode(5, 0.12f, seed + 3, Stones)
         .Mottle(Stone, Moss, 7, 0.07f, seed + 4)
         .Moss(Moss, MossDark, 9, moss, seed + 5, Stones);
    }

    /// <summary>
    /// A stone golem 200 units (3.1 m) tall: short thick legs, a huge hunched chest, long arms with fists that
    /// near the ground, and a small head sunk forward between its shoulders with glowing eyes. It wears iron
    /// pauldrons and bracers with rivets, knee plates, a leather belt with an iron buckle plate, a strap across
    /// its chest and a tattered loincloth in its owner's colour; moss grows on everything that faces up. An orc
    /// rides on its back, a bone club raised. Parts: legs, body, head, arms, and the rider.
    /// </summary>
    private static FineGrid[] Golem(int step)
    {
        var legL = new Sculpt(step, -56, -2, -22, -4, 102, 38);
        var legR = new Sculpt(step, 4, -2, -22, 56, 102, 38);
        var body = new Sculpt(step, -62, 36, -44, 62, 186, 50);
        var head = new Sculpt(step, -26, 136, 12, 26, 186, 62);
        var armL = new Sculpt(step, -112, 10, -26, -24, 182, 58);
        var armR = new Sculpt(step, 24, 10, -26, 112, 182, 58);
        var rider = new Sculpt(step, -42, 168, -26, 30, 262, 24);

        foreach (int sd in new[] { -1, 1 })
        {
            var leg = sd < 0 ? legL : legR;
            float x = sd * 30;
            leg.Limb(V(sd * 26, 80, 0), V(x, 48, 2), 17, 15, Stone)
               .Ball(V(x, 46, 4), 15, Stone)
               .RoundBox(V(x, 28, 3), V(14, 18, 14), 6, Stone)
               .RoundBox(V(x, 8, 7), V(15.5f, 8, 19), 5, Stone);
            for (int t = -1; t <= 1; t++) leg.RoundBox(V(x + t * 10, 6, 25), V(4.6f, 6, 5), 2.5f, StoneDark);
            Weather(leg, 40 + sd);
            leg.Plate(V(x, 47, 18.5f), V(10, 10, 2.4f), V(0, 0, 1), Iron, IronDark, IronLight);
        }

        // Body.
        body.RoundBox(V(0, 86, 0), V(32, 13, 22), 8, Stone)
            .Ball(V(0, 108, 6), V(34, 26, 26), Stone)
            .Ball(V(0, 138, 10), V(50, 32, 34), Stone)
            .Ball(V(0, 152, -8), V(42, 28, 30), Stone)
            .RoundBox(V(-20, 140, 34), V(18, 16, 8), 6, Stone).RoundBox(V(20, 140, 34), V(18, 16, 8), 6, Stone)
            .RoundBox(V(0, 116, 28), V(16, 10, 6), 4, Stone);
        Weather(body, 50, 0.55f);
        body.Band(V(0, 128, 0), V(0.75f, 1, 0), 3.2f, Leather)                                                    // strap across the chest
            .RoundBox(V(0, 96.5f, 2), V(34, 3.8f, 25.5f), 3, Leather)                                           // belt
            .RoundBox(V(0, 99.5f, 2), V(34.3f, 0.8f, 25.8f), 0.6f, LeatherDark)
            .Plate(V(0, 97, 27), V(11, 8, 2.2f), V(0, 0, 1), Iron, IronDark, IronLight);
        // The loincloth: strips in the owner's colour, cut ragged, front and back.
        for (int k = 0; k < 7; k++)
        {
            float x = -14 + k * 4;
            float len = 30 + 12 * Sculpt.Hash(k, 1, 2, 3);
            body.Box(x, 93, 25.5f, x + 3.8f, 93 - len, 29, k % 2 == 0 ? Team : TeamDark);
            float back = 22 + 10 * Sculpt.Hash(k, 4, 5, 6);
            body.Box(x, 93, -21.5f, x + 3.8f, 93 - back, -25, k % 2 == 0 ? TeamDark : TeamDeep);
        }

        // Head.
        head.RoundBox(V(0, 164, 38), V(16, 15, 15), 7, Stone)
            .RoundBox(V(0, 153, 42), V(13, 6, 12), 4, Stone);
        Weather(head, 60, 0.6f);
        head.RoundBox(V(0, 171.5f, 51.5f), V(15.5f, 4, 4), 2, StoneDark);
        foreach (int sd in new[] { -1, 1 }) head.Box(sd * 4, 164, 51.5f, sd * 10, 167.5f, 53.6f, GolemEye);

        // Arms: shoulder, upper arm, elbow, a thick forearm and a fist with knuckles; pauldrons and bracers of iron.
        foreach (int sd in new[] { -1, 1 })
        {
            var arm = sd < 0 ? armL : armR;
            arm.Ball(V(sd * 56, 148, 5), 24, Stone)
               .Limb(V(sd * 60, 142, 6), V(sd * 70, 98, 16), 19, 16, Stone)
               .Ball(V(sd * 70, 96, 16), 17, Stone)
               .Limb(V(sd * 70, 96, 16), V(sd * 73, 52, 26), 18, 22, Stone)
               .RoundBox(V(sd * 73, 34, 28), V(19, 17, 19), 8, Stone);
            for (int t = 0; t < 4; t++) arm.Ball(V(sd * (59 + t * 9.5f), 24, 41), 6.5f, StoneDark);
            Weather(arm, 70 + sd);
            arm.Limb(V(sd * 70.6f, 86, 18), V(sd * 72.3f, 62, 24), 22.5f, 23.5f, Iron)
               .Limb(V(sd * 71, 80, 19.5f), V(sd * 71.3f, 77, 20.3f), 23.3f, 23.6f, IronDark)
               .Limb(V(sd * 71.9f, 67, 22.6f), V(sd * 72.1f, 64, 23.4f), 24, 24.3f, IronDark)
               .Limb(V(sd * 72.5f, 59, 24.6f), V(sd * 72.8f, 54, 25.4f), 23.8f, 24.2f, Leather)
               .Plate(V(sd * 95, 73, 21), V(3, 14, 14), V(sd, 0, 0), IronLight, Iron, IronLight)
               .Plate(V(sd * 60, 171, 5), V(27, 5, 27), V(0, 1, 0), Iron, IronDark, IronLight, 3)
               .Plate(V(sd * 84, 150, 5), V(4, 20, 25), V(sd, 0, 0), Iron, IronDark, IronLight, 3)
               .RoundBox(V(sd * 60, 177, 5), V(4, 2.5f, 20), 1.5f, IronDark);                                    // ridge along the top
            arm.Moss(Moss, MossDark, 8, 0.25f, 80 + sd, Iron, IronDark);
        }

        // The rider on its back, waving a bone club.
        var o = V(-8, 176, -6);
        Orc(rider, rider, rider, rider, rider, rider, o, raise: true, seed: 90);
        HornedHelm(rider, o);
        FurShoulder(rider, o, -1, 91);
        FurShoulder(rider, o, 1, 92);
        rider.Limb(o + V(20, 60, 3.5f), o + V(23, 80, 6), 1.6f, 2.2f, Bone)
             .Ball(o + V(23.3f, 81, 6.2f), V(3.2f, 2.6f, 2.8f), Bone).Ball(o + V(22.6f, 79, 5.8f), V(2.6f, 2.4f, 2.4f), BoneDark);

        return new[] { legL.Grid, legR.Grid, body.Grid, head.Grid, armL.Grid, armR.Grid, rider.Grid };
    }
}
