using System.Collections.Generic;
using Godot;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// Small pixel pictures for the UI (issue #46): one per good, for people and time, per building and per
/// tech, drawn at 12 by 12 pixels and shown at twice that so they match the blocky world. Buildings and
/// techs name theirs with <c>icon</c> in the data (the id if not given); a name with no picture gets a plain
/// square. Units use their type badge (see <see cref="UnitIcons"/>) in their owner's colour.
/// </summary>
public static class UiIcons
{
    /// <summary>Screen pixels per picture pixel.</summary>
    public const int Scale = 2;

    private static readonly Dictionary<string, Texture2D> Cache = new();

    /// <summary>The picture called <paramref name="name"/>, or a plain square if there is none.</summary>
    public static Texture2D Get(string name)
    {
        if (Cache.TryGetValue(name, out var tex)) return tex;
        tex = ImageTexture.CreateFromImage(Paint(Glyphs.TryGetValue(name, out var rows) ? rows : Missing, c => Palette.TryGetValue(c, out var col) ? col : null));
        Cache[name] = tex;
        return tex;
    }

    public static bool Has(string name) => Glyphs.ContainsKey(name);

    public static Texture2D For(Good good) => Get(good switch
    {
        Good.Food => "food",
        Good.Wood => "wood",
        Good.Stone => "stone",
        Good.IronOre => "iron_ore",
        Good.Coal => "coal",
        Good.Crystal => "crystal",
        Good.Gold => "gold",
        Good.Planks => "planks",
        Good.CutStone => "cut_stone",
        Good.Herbs => "herbs",
        _ => "iron",
    });

    /// <summary>A unit type's badge in <paramref name="team"/> colour with a dark rim.</summary>
    public static Texture2D For(UnitRole role, Color team)
    {
        string key = $"role:{(int)role}:{team.ToHtml()}";
        if (Cache.TryGetValue(key, out var tex)) return tex;
        var glyph = UnitIcons.Glyphs[(int)role % UnitIcons.Glyphs.Length];
        var rim = new Color(0.1f, 0.08f, 0.06f);
        // Grow the glyph by a pixel all round for the rim, keeping it 12 by 12 by drawing it a pixel in.
        var rows = new string[12];
        for (int y = 0; y < 12; y++)
        {
            var row = new char[12];
            for (int x = 0; x < 12; x++)
            {
                bool on = Lit(glyph, x, y), near = false;
                for (int dy = -1; dy <= 1 && !on; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    if (Lit(glyph, x + dx, y + dy)) near = true;
                row[x] = on ? 'X' : near ? 'k' : '.';
            }
            rows[y] = new string(row);
        }
        tex = ImageTexture.CreateFromImage(Paint(rows, c => c == 'X' ? team : c == 'k' ? rim : null));
        Cache[key] = tex;
        return tex;
    }

    private static bool Lit(string[] glyph, int x, int y) => x >= 0 && y >= 0 && y < glyph.Length && x < glyph[y].Length && glyph[y][x] == 'X';

    private static Image Paint(string[] rows, System.Func<char, Color?> colour)
    {
        var image = Image.CreateEmpty(12 * Scale, 12 * Scale, false, Image.Format.Rgba8);
        for (int y = 0; y < 12 && y < rows.Length; y++)
        for (int x = 0; x < 12 && x < rows[y].Length; x++)
        {
            if (colour(rows[y][x]) is not { } c) continue;
            image.FillRect(new Rect2I(x * Scale, y * Scale, Scale, Scale), c);
        }
        return image;
    }

    private static readonly string[] Missing =
    {
        "............", ".kkkkkkkkkk.", ".kssssssssk.", ".kssssssssk.", ".kssssssssk.", ".kssssssssk.",
        ".kssssssssk.", ".kssssssssk.", ".kssssssssk.", ".kssssssssk.", ".kkkkkkkkkk.", "............",
    };

    private static readonly Dictionary<char, Color> Palette = new()
    {
        ['k'] = Color.Color8(26, 20, 16),
        ['w'] = Color.Color8(245, 240, 225),
        ['y'] = Color.Color8(236, 196, 72),
        ['Y'] = Color.Color8(180, 132, 40),
        ['o'] = Color.Color8(214, 150, 70),
        ['O'] = Color.Color8(160, 98, 42),
        ['b'] = Color.Color8(140, 92, 52),
        ['B'] = Color.Color8(92, 58, 32),
        ['g'] = Color.Color8(96, 170, 72),
        ['G'] = Color.Color8(52, 110, 48),
        ['s'] = Color.Color8(150, 150, 150),
        ['S'] = Color.Color8(98, 98, 104),
        ['l'] = Color.Color8(205, 205, 205),
        ['r'] = Color.Color8(200, 60, 50),
        ['R'] = Color.Color8(130, 34, 30),
        ['c'] = Color.Color8(40, 40, 46),
        ['C'] = Color.Color8(70, 70, 80),
        ['i'] = Color.Color8(150, 165, 190),
        ['I'] = Color.Color8(100, 112, 135),
        ['u'] = Color.Color8(176, 96, 52),
        ['p'] = Color.Color8(232, 184, 140),
        ['P'] = Color.Color8(196, 136, 104),
        ['n'] = Color.Color8(80, 120, 210),
        ['v'] = Color.Color8(160, 110, 230),
        ['t'] = Color.Color8(90, 210, 220),
        ['f'] = Color.Color8(255, 120, 40),
    };

    /// <summary>The pictures by name: one character per pixel, a letter from <see cref="Palette"/> or . for clear.</summary>
    private static readonly Dictionary<string, string[]> Glyphs = new()
    {
        // Dusk Bloom: the Dusk Staff's violet bloom round a cyan light, with sparks of healing.
        ["dusk_bloom"] = new[]
        {
            "t....tt....t", "...kvvvvk...", "..kvvttvvk..", "..kvtwwtvk..", "..kvvttvvk..", "t..kvvvvk..t",
            ".....kSk....", ".....kSk....", ".....ktk....", ".....kSk....", ".....kSk....", "......k.....",
        },
        // Earth Wall: a block of earth risen from the ground, grass on top, with sparks of magic.
        ["earth_wall"] = new[]
        {
            "t.........v.", "...kkkkkk...", "..kggggggk.t", "..kGGGGGGk..", "..kbbBbbbk..", "v.kbBbbbBk..",
            "..kbbbbBbk..", "..kBbbbbbk..", "..kbbBbbbk..", "kkkbbbbbBkkk", "kBbBbbBbbBbk", "kkkkkkkkkkkk",
        },
        // Blueprint: a rolled-out blue sheet with a town drawn on it in white, houses and a wall.
        ["blueprint"] = new[]
        {
            "kkkkkkkkkkk.", "knnnnnnnnnkk", "knwwwnwwwnkk", "knwnwnwnwnkk", "knwwwnwwwnkk", "knnnnnnnnnkk",
            "knwwwwwwwnkk", "knwnnnnnwnkk", "knwnwwwnwnkk", "knwnwnwnwnkk", "knnnnnnnnnkk", "kkkkkkkkkkk.",
        },
        // Ramp: a slope of earth heaped a step a column up against a stone wall.
        ["ramp"] = new[]
        {
            "........kkkk", "........ksSk", "........kssk", "......kkkSsk", "......kbkssk", "....kkbBksSk",
            "....kbbbkssk", "..kkbBbbkSsk", "..kbbbbBkssk", "kkbBbbbbksSk", "kbbbbBbbkssk", "kkkkkkkkkkkk",
        },
        // Undermine: a stone wall over a gallery dug under it, its timber props and a fire set among them.
        ["undermine"] = new[]
        {
            "...kkkkkk...", "...ksSssk...", "...kssSsk...", "...kSssSk...", "bbbkssSskbbb", "bBbkkkkkkbBb",
            "bbkOkOkOkbbb", "bBkokokokkBb", "bbkokrkokbbb", "bBkoyryokbBb", "bbkkkkkkkkbb", "kkkkkkkkkkkk",
        },
        // Ladder: a wooden siege ladder raised against a stone wall, up to its top.
        ["ladder"] = new[]
        {
            ".......kkkkk", "..kk.kkksSsk", "..ko.kokssSk", "..kooookSssk", "..kOOOOksSsk", "..ko.kokssSk",
            "..kooookSssk", "..kOOOOksSsk", "..ko.kokssSk", "..kooookSssk", "..kOOOOksSsk", "kkkkkkkkkkkk",
        },
        // Dam: an earth dam holding back deep water from dry ground, with a timber sluice in its middle.
        ["dam"] = new[]
        {
            "............", "...kkkkkk...", "nnnkbOobk...", "ntnkbooBk...", "nnnkBOobk...", "nnnkbooBk...",
            "nnnkbOobk...", "nntkBoobk...", "nnnkbOobk...", "nnnkbooBkggg", "tnnkBOobkGgG", "kkkkkkkkkkkk",
        },
        // A ship: a hull on blue water under two white sails, a red pennant.
        ["ship"] = new[]
        {
            "....k.......", "...kwk..k...", "..kwwwk.r...", "..kwrwk.kk..", "..kwwwk.kwk.", "....k...kwwk",
            "....k...k...", "bkkkkkkkkkkb", "kBbbbbbbbbBk", ".kBbbbbbbBk.", "nnkkkkkkkknn", "nnnnnnnnnnnn",
        },
        // Go fishing: a silver fish leaping from blue water.
        ["fish"] = new[]
        {
            "............", "............", "...kkkk...kk", "..killlk.kik", ".kiklllllkik", "kilillllllk.",
            ".kiIIIIIIkik", "..kkkkkkk.kk", "............", "nnnnnnnnnnnn", "ntnnnnntnnnn", "nnnnnnnnnnnn",
        },
        // Ice Bridge: a slab of ice over blue water, with sparks of magic.
        ["ice_bridge"] = new[]
        {
            "v.........t.", "....t.......", "..........v.", "kkkkkkkkkkkk", "kwwlwwwwlwwk", "klwwtwwlwwtk",
            "ktttltttlttk", "kkkkkkkkkkkk", "nnnnnnnnnnnn", "nntnnnnnntnn", "nnnnnntnnnnn", "nnnnnnnnnnnn",
        },
        // Chasm: the ground split open, too deep to climb out of, with sparks of magic.
        ["chasm"] = new[]
        {
            "t.........v.", ".....t......", "kkkk....kkkk", "gggk....kggg", "GgGbk..kbGgG", "bbbbk..kbbbb",
            "bBbbk..kbBbb", "bbbbbkkbbbbb", "bbBbbbbbbBbb", "bbbbbbBbbbbb", "BbbbbbbbbbbB", "kkkkkkkkkkkk",
        },
        // Flood: the ground sunk into a pool of water, with sparks of magic.
        ["flood"] = new[]
        {
            "t.........v.", "....t.......", "..........t.", "kkkk....kkkk", "gggknnnnkggg", "GgGkntnnkGgG",
            "bbbknnnnkbbb", "bBbkkkkkkbBb", "bbBbbbbbbBbb", "bbbbbbBbbbbb", "BbbbbbbbbbbB", "kkkkkkkkkkkk",
        },
        // Strike from the shadows: a ninja's masked face, red eyes in the dark, and a blade drawn.
        ["shadow_strike"] = new[]
        {
            "..........l.", ".........li.", "..kkkkk.li..", ".kcccccli...", "kcccccclkc..", "kcrcccrckc..",
            "kccccccckc..", "kCCCCCCCkc..", ".kCCCCCCk...", "..kkkkkk....", "............", "............",
        },
        // Shadow step: a dark rift rimmed in violet, and footprints going into it.
        ["shadow_step"] = new[]
        {
            "....vvvv....", "..vvkcckvv..", ".vkcCCCCckv.", ".vcCkkkkCcv.", "vkCkkkkkkCkv", ".vcCkkkkCcv.",
            ".vkcCCCCckv.", "..vvkcckvv..", "....vvvv....", "kk..........", "...kk.......", "kk....kk....",
        },
        // Blinding dark: an eye, wide open, half swallowed by a pall of black cloud rimmed in violet.
        ["darkness"] = new[]
        {
            "............", "...kkkkkk...", ".kkwwwwwwkk.", "kwwwnnnnwwwk", "kwwnnkknnwwk", "vkkkkkkkkkkv",
            "vccCcccCccCv", ".vcccCcccv..", "vccCccccCcv.", ".vvcccCccvv.", "...vvvvvv...", "............",
        },
        // Enchanted sleep: a pale crescent moon, and the sleeper's z's drifting up beside it.
        ["slumber"] = new[]
        {
            "........yyyy", "..ww.....y..", ".wwv....y...", "wwv....yyyy.", "wwv.........", "wwv...ttt...",
            "wwv.....t...", "wwv....t....", ".wwv..ttt...", "..wwv.......", "...wwwvv....", "............",
        },
        // Curse of ruin: a stone tower marked with a violet eye, a crack of the curse running down from it.
        ["curse"] = new[]
        {
            "....vvvv....", "..vv....vv..", ".v.kSkSkS.v.", "..kSSSSSSk..", "..kSsvvsSk..", "..kSvkkvSk..",
            "..kSsvvsSk..", "..kSSvSSSk..", "..kSSSvSSk..", "..kSSvSSSk..", ".kkkkkkkkkk.", "............",
        },
        // Wall climbing: a clawed grapnel hooked over a battlement, its cord hanging down the wall.
        ["climb"] = new[]
        {
            "...i...i....", "...ilyli....", "SSS..y..SSS.", "sSs..y..sSs.", "SSSSSySSSSSS", "ssSssysSsssS",
            "SSSSSySSSSSS", "sSsssysssSss", "SSSSSySSSSSS", "ssSssyssSsss", "SSSSSySSSSSS", "sssSsyssssSs",
        },
        // Cut roads: a stretch of road broken in two, its slabs heaved up into rubble, a kunai stuck in the gap.
        ["cut_road"] = new[]
        {
            ".....kk.....", ".....kl.....", ".....kl.....", "....kkkk....", "kkkk.ki.kkkk", "lslk.ki.ksls",
            "slsk.ki.klsl", "lslSk.k.Ssls", "kkkS.sSk.Skk", "...kS.ks.k..", "..s..kS..s..", "............",
        },
        // Saboteurs: a ninja's dagger stuck in a cog, sparks flying.
        ["sabotage"] = new[]
        {
            "..y......l..", ".y.y....li..", "..y....li...", "..kkkkli.k..", ".kcckli.kck.", "kcckli.kcck.",
            "kckliCCkcck.", "kclikkCkcck.", ".kkckkkcck..", "..kcccccck..", "...kkckkk...", "....kk......",
        },
        // Plague: a rat's skull in a sickly green miasma.
        ["plague"] = new[]
        {
            ".g....g...g.", "g..g.g..g...", "...kkkkkk.g.", "g.kllllllk..", ".klkkllkklk.", ".klkgllkgkl.",
            "g.klllllllk.", "..kllkkllk.g", "...klllkk...", ".g..klk..g..", "g..k.k.k..g.", "..g..g...g..",
        },
        // Smoke bombs: a black bomb, its fuse alight, and puffs of smoke.
        ["smoke_bomb"] = new[]
        {
            "......ss.ll.", ".....slls.ls", "..f...ss..s.", ".fyf........", "..fk........", "...k........",
            "..kkkkk.....", ".kcCCcck....", "kcCcccccks..", "kcccccccksl.", ".kcccccksll.", "..kkkkk..ss.",
        },
        // Forced march: a soldier's boot striding along a road, speed lines behind it.
        ["forced_march"] = new[]
        {
            "............", "....kkk.....", "....kbk..ll.", "....kbk.....", "....kbk.lll.", "...kbbk.....",
            "..kbbbk..ll.", ".kbbbbbk....", ".kBBBBBBk...", ".kkkkkkkk...", "sSsSsSsSsSsS", "SsSsSsSsSsSs",
        },
        // Firebrands: a torch of pitch-soaked rags on a stick, flaring, sparks flying off it.
        ["firebrand"] = new[]
        {
            "......y..f..", ".....fyf....", "....fyyyf.f.", "...fyywyyf..", "...fywwyrf..", "....frryrf.y",
            ".....kRRk...", "....kbBk....", "...kbBk.....", "..kbBk......", ".kbBk.......", ".kkk........",
        },
        // Caltrops: three four-pointed iron spikes scattered on the ground, a drop of blood on one.
        ["caltrops"] = new[]
        {
            "....l.......", "....i.......", "..kiIik.....", "....I.......", "...k.k...l..", ".........i..",
            ".......kiIik", ".l.......I..", ".i......k.k.", "kiIik.......", "..I....r....", ".k.k...R....",
        },
        // Dig in (field works): a spade over a row of stakes slanted at the enemy, on a bank of earth.
        ["dig_in"] = new[]
        {
            "........kkk.", ".......ksssk", "......kssssk", ".....kbksssk", "....kbk.kkk.", "...kbk......",
            "..kbk.......", "o....o....o.", "bb..bb...bb.", ".bb..bb...bb", "uuuuuuuuuuuu", "BBuBBBuBBBBu",
        },
        // Glamour: a little winged fey and two shimmering copies of it, with sparks of magic.
        ["glamour"] = new[]
        {
            "..t.....w...", ".tvt..kk..t.", "..t..kpPk...", "v...tkkkkt..", ".v.ttkggkttv", "vt.t.kgGk.tv",
            "tt...kggk..t", "t.t..kGGk.t.", "...t.k..k...", "..t..k..k.t.", ".t..kk..kk..", "..v.......v.",
        },
        // Lurkers' strike: a lizard's yellow eyes just above the water.
        ["lurk"] = new[]
        {
            "............", "............", "............", "............", "..kkk..kkk..", ".kgykk.kgyk.",
            "kgggggggggkk", "nnkkkkkkkknn", "nnnnntnnnnnn", "nntnnnnnnnnn", "nnnnnnnntnnn", "nnnnnnnnnnnn",
        },
        // Swarm frenzy: three hive insects packed together, red-eyed.
        // Corrosive spit (the Deepfolk): a green gob of acid dripping onto a pitted iron plate.
        ["acid"] = new[]
        {
            "....kkk.....", "...kgggk....", "..kgGggk....", "..kggggk....", "...kGgk.....", "....kk..g...",
            ".....g......", "kkkkkkkkkkkk", "kiiIgiiiIgik", "kIiigGiIiiIk", "kiIiiiigiIik", "kkkkkkkkkkkk",
        },
        ["swarm"] = new[]
        {
            "k..k....k..k", ".kOOk..kOOk.", ".kOrk..kOrk.", "kOOOOkkOOOOk", ".kOOk..kOOk.", "k.kk.kk.kk.k",
            "....k..k....", "....kOOk....", "...kOrrOk...", "..kOOOOOOk..", "...kOOOOk...", "..k.kkkk.k..",
        },
        // Raptor pens: a raptor's head, its jaws open on a row of teeth.
        // Shed tail (the Reptilians): a green lizard darting off to the right, its cast-off tail wriggling behind it.
        ["shed_tail"] = new[]
        {
            "............", "........kkk.", ".......kgggk", "......kgggkw", "..ll.kgGgggk", ".....kgggkk.",
            ".ll..kgGgk..", "....kgk.gk..", "............", ".kk.........", "kgGk.kk.....", ".kGGkGk.....",
        },
        // Numbing venom (the Reptilians): a blowpipe dart, a green drop of venom falling from its tip.
        ["numbing_venom"] = new[]
        {
            "............", "..........kk", ".........kwk", "........kbk.", ".......kbk..", "......kbk...",
            ".....kbk....", "....kgk.....", "...kGgk.....", "..kGgggk....", "..kgggGk....", "...kkkk.....",
        },
        // Death roll (the Reptilians): a lizard's jaws clamped on a limb, the water churning under them.
        ["death_roll"] = new[]
        {
            "............", ".kkkkkkkk...", "kgggyggggk..", "kGggggggggk.", ".kwkwkwkwkk.", "..kppppppk..",
            ".kwkwkwkwkk.", "kGggggggggk.", ".kkkkkkkkk..", "nntnnnnnntnn", "ntnnntnnnnnt", "nnnnnnnnnnnn",
        },
        // Blood in the water (the Reptilians): a lizard's eye and snout above the water, red blood spreading in it.
        ["blood_scent"] = new[]
        {
            "............", "..kkk.......", ".kgyyk......", "kgGkygkkkkk.", "kGgggggggggk", "nkGGGGGGGGkn",
            "nnkkkkkkkknn", "nnnnnrrnnnnn", "nnnnrRRrnnnn", "nntnnrrnnntn", "ntnnnnnnnnnt", "nnnnnnnnnnnn",
        },
        ["raptor"] = new[]
        {
            "............", "....kkkkk...", "...kgggggk..", "..kgykgggGk.", "..kggggggggk", "..kgggkkkkkk",
            "..kgGkwkwkw.", "..kgGkkkkkkk", "..kgGGGGGGk.", ".kgGk.kkkk..", ".kgGk.......", "kgGk........",
        },
        // Forest veil: two watching eyes between the leaves, a trunk at each side.
        ["forest_veil"] = new[]
        {
            "..kk....kk..", ".kgGk..kgGk.", "kgGgGkkgGgGk", "kGgkkkkkkgGk", "kbkkwkkwkkbk", "kbkwykkykwbk",
            "kbkkwkkwkkbk", "kbkgkkkkgkbk", "kbkGgGgGgkbk", "kbk.kgGk.kbk", "kbk..kk..kbk", "kkk......kkk",
        },
        // Faerie fire: a figure outlined in pale fey light, a wisp's spark beside it.
        ["faerie_fire"] = new[]
        {
            "...tttt.....", "..tkkkkt..w.", "..tkSSkt.wtw", "..tkkkkt..w.", ".ttkSSktt...", "tkkSSSSkkt..",
            "tkSkSSkSkt..", "ttkkSSkktt..", "..tkSSkt....", "..tkkkkt....", ".tkkttkkt...", ".ttt..ttt...",
        },
        // Grasping roots: a boot held fast by roots wound round it, coming up out of the ground.
        ["roots"] = new[]
        {
            "....kkkk....", "....kSSk....", "....kSSk....", "....kSSk....", "..b.kSSkk.b.", ".bk.kbbbbkb.",
            "..bkSSSSSkb.", "...kbbbbbbk.", "..kkkkkkkkk.", "gbGbgbbgbGbg", ".b..b.bb..b.", "b..b...b..b.",
        },
        // Pheromone trails: a line of small insect footprints winding up the icon, a scent haze along it.
        ["pheromone_trail"] = new[]
        {
            "........kk..", ".......kyyk.", "....gg.kyyk.", "...gkkg.kk..", "..g.kyyk.g..", "....kyyk....",
            ".kk..kk..g..", "kyyk...g....", "kyyk.g..kk..", ".kk.....kyyk", "..g.g...kyyk", ".........kk.",
        },
        // Woodland stride: a running deer's leg and hoof between two trunks, leaves above.
        ["woodland_stride"] = new[]
        {
            ".kk......kk.", "kgGk....kgGk", "kGgk....kGgk", "kbk..kk..kbk", "kbk.kyyk.kbk", "kbk.kyk..kbk",
            "kbk.kyk..kbk", "kbk..kyk.kbk", "kbk..kyk.kbk", "kbk...kyk.bk", "kbk...kkk.bk", "kkk.......kk",
        },
        // Return to the wood (the Elves): a tree grown up out of the ground through a fallen soldier's helmet.
        ["return_to_wood"] = new[]
        {
            "...kkkkk....", "..kgGggGk...", ".kgGgggGgk..", ".kGggGggGk..", "..kkGkbkk...", "....kbBk....",
            "....kbBk....", "..kkkbBkkk..", ".kSsskbkssk.", ".kSSsssssSk.", "kBbBkkkkkbBk", "BbbBbBbbBbBb",
        },
        // Starsight (the Elves): a wide green eye open in the night sky among the stars.
        ["starsight"] = new[]
        {
            "cccccccccccc", "cwcccccyccwc", "ccccwccccccc", "ccyccccccwcc", "cccckkkkcccc", "cckkwwwwkkcc",
            "ckwwgGGgwwkc", "kwwwGkkGwwwk", "ckwwgGGgwwkc", "cckkwwwwkkcc", "cccckkkkcccy", "cwccccccwccc",
        },
        // Hearth and home (the Settlers): a house under a red roof, smoke from its chimney and the fire glowing in its hearth.
        ["hearth"] = new[]
        {
            "........s...", ".....kk.ss..", "....krrkSk..", "...krrRRkk..", "..krrRRrrRk.", ".krrRRrrRRrk",
            "kkkkkkkkkkkk", ".kbbBbbbBbk.", ".kbkkkkkkbk.", ".kbkyfyfkbk.", ".kbkfyfykbk.", ".kkkkkkkkkk.",
        },
        // Barkskin (the Elves): a round shield of rough bark, its rings and a green leaf at its heart.
        ["barkskin"] = new[]
        {
            "...kkkkkk...", "..kbBbbBbk..", ".kbBbbbbBbk.", "kbbkkkkkkbbk", "kBbkbbbbkbBk", "kbbkbggbkbbk",
            "kbbkbgGbkbbk", "kBbkbbbbkbBk", "kbbkkkkkkbbk", ".kbBbbbbBbk.", "..kbBbbBbk..", "...kkkkkk...",
        },
        // Heartwood (the Elves): a tree whose trunk glows with golden sap at its heart, under a green crown.
        ["heartwood"] = new[]
        {
            "..GggggggG..", ".GgggGggggG.", ".gggGgggGgg.", "..GggggggG..", "....kBBk....", "....BbbB....",
            "...kByyBk...", "...kByyBk...", "....BbbB....", "....BbbB....", "..BBbbbbBB..", ".BB.kkkk.BB.",
        },
        // Wake the wood: a treant's face, glowing eyes in the bark under a crown of leaves, branch arms raised.
        ["treant"] = new[]
        {
            "..kkkkkkkk..", ".kgGggGgggk.", "kgggGgggGggk", "kGggggGgggGk", "kkkbbbbbbkkk", "kbkbykbykbkb",
            "kbkbbbbbbkbk", ".kkbkkkkbkk.", "...bbbbbbk..", "...bbBbbbk..", "..kbbkkbbk..", ".kkbk..kbkk.",
        },
        // The Wild Hunt: a white stag's head with a great spread of antlers.
        ["wild_hunt"] = new[]
        {
            "P..P....P..P", "P.PP....PP.P", ".PP.P..P.PP.", "..PPP..PPP..", "....P..P....", "...kkkkkk...",
            "..kwwwwwwk..", "..kwtwwtwk..", "...kwwwwk...", "...kwwwwk...", "....kwck....", ".....kk.....",
        },
        // Moonlit revels (the Fey): a pale crescent moon, a green cross of healing and a fey spark by it.
        ["moonlight"] = new[]
        {
            "...kkkk.....", "..kwwwk.....", ".kwwkk......", ".kwk.....g..", "kwwk....ggg.", "kwwk.....g..",
            "kwwk........", "kwwk.....t..", ".kwk....ttt.", ".kwwkk...t..", "..kwwwk.....", "...kkkk.....",
        },
        // Grow Forest: trees sprung up from the ground, with sparks of magic.
        ["grow_forest"] = new[]
        {
            "..kkk.....t.", ".kgggk......", "kggGggk.kkk.", "kgGggGkkgggk", "kggggGkgGggk", ".kkGkk.kgGk.",
            "t..kbk..kbk.", "...kbk..kbk.", "...kbk..kbkv", "...kbk..kbk.", "kkkkkkkkkkkk", "gGgggGgggGgg",
        },
        ["food"] = new[]
        {
            "............", "............", "....kkkkk...", "..kkoyoyokk.", ".koyoooyooyk", ".kooyooooyok",
            "kooooooooook", "kOoooooooook", "kOOooooooOOk", ".kOOOOOOOOk.", "..kkkkkkkk..", "............",
        },
        ["wood"] = new[]
        {
            "............", "............", "...kkkkkkk..", "..kbbbbbbbkk", ".kbBbbbBbkok", "kbbbbbbbkoyk",
            "kBbbBbbbkoyk", "kbbbbbBbkook", "kbBbbbbbbkk.", ".kkkkkkkkk..", "............", "............",
        },
        ["stone"] = new[]
        {
            "............", "............", "....kkkk....", "...kllssk...", "..klssssskk.", ".klsssssSssk",
            ".ksssSsssssk", "kssssssSsssk", "kSsssssssSSk", ".kSSSSSSSSk.", "..kkkkkkkk..", "............",
        },
        ["iron_ore"] = new[]
        {
            "............", "............", "....kkkk....", "...kllssk...", "..klsusssk..", ".klsuussSskk",
            ".kssssssusk.", "kssSsssuussk", "kSsuussssSSk", ".kSSSSSSSSk.", "..kkkkkkkk..", "............",
        },
        ["coal"] = new[]
        {
            "............", "............", "............", "....kkk.....", "...kssckkk..", "..kscccksck.",
            "..kcccckcck.", ".kkkkkkscccc", "kssckscckcck", "kcccckcccck.", ".kkkk.kkkk..", "............",
        },
        ["iron"] = new[]
        {
            "............", "............", "............", "....kkkkkk..", "...kllllllk.", "..kliiiiilk.",
            ".kkkkkkkkIk.", ".kliiiiilkIk", ".kiiiiiiikk.", ".kIIIIIIIk..", ".kkkkkkkkk..", "............",
        },
        // Gold: a little heap of gold nuggets, one glinting.
        ["gold"] = new[]
        {
            "............", "............", ".....kk.....", "....kywk....", "...kyyyYk...", "..kkYyYkkk..",
            ".kyykkkyywk.", ".kyyyYkyyyYk", "kyywyYkyYYk.", "kYyyYYkYYk..", ".kkkkkkkkk..", "............",
        },
        // Crystal: a cluster of cyan points growing from a rock.
        ["crystal"] = new[]
        {
            "............", ".....kk.....", "....ktwk....", "..k.ktwk.k..", ".ktkkttkktk.", ".ktwkttkwtk.",
            ".kttkttktvk.", "..ktkvtkvk..", "..kvkvvkvk..", ".kkkkkkkkkk.", "kSsssssssSSk", ".kkkkkkkkkk.",
        },
        // Clan honour: the clan's red seal, a gold ring round a dark mark.
        ["honour"] = new[]
        {
            "....kkkk....", "..kkrrrrkk..", ".krrryyrrrk.", ".krryrryrrk.", "krryrkkryrrk", "krryrkkryrrk",
            "krryrrrryrrk", ".krryrryrrk.", ".krrryyrrrk.", "..kRrrrrRk..", "...kkkkkk...", "............",
        },
        // Mana: a glowing violet drop with a spark in it.
        ["mana"] = new[]
        {
            ".....kk.....", ".....kvk....", "....kvvk....", "...kvvvvk...", "...kvwvvk...", "..kvwtvvvk..",
            "..kvttvvvk..", ".kvvtvvvvvk.", ".kvvvvvvvvk.", "..kvvvvvvk..", "...kkvvkk...", ".....kk.....",
        },
        // Fairy ring: a ring of red-capped toadstools in the grass, sparks of old magic rising in the middle.
        // Fairy paths: two rings of green, a trail of sparks leaping from one to the other.
        ["fairy_path"] = new[]
        {
            ".....tv..gg.", "...v....gGGg", "..t.....g..g", ".v......gGGg", ".t.......gg.", "v...........",
            "t.....y.....", ".gg.........", "gGGg.....y..", "g..g........", "gGGg...y....", ".gg.........",
        },
        ["fairy_ring"] = new[]
        {
            "............", "....v..t....", "..rr..v..rr.", ".rwrr...rwrr", "..kk.tv..kk.", "rr..v.t...rr",
            "rwr..wv..rwr", ".k..t.v...k.", "..rr....rr..", ".rwrr..rwrr.", "gGkkgggGkkgg", "GGGGGGGGGGGG",
        },
        // Shrine: a stone plinth under a pointed roof, a crystal glowing in it.
        ["shrine"] = new[]
        {
            ".....kk.....", "....kSSk....", "...kSSSSk...", "..kkkkkkkk..", "..ks.kk.sk..", "..ks.kt.sk..",
            "..kskttksk..", "..kskwtksk..", "..ks.kk.sk..", ".kkkkkkkkkk.", "kSsssssssSSk", "kkkkkkkkkkkk",
        },
        ["people"] = new[]
        {
            "....kkkk....", "...kppppk...", "...kppppk...", "...kppppk...", "....kkkk....", "..kknnnnkk..",
            ".knnnnnnnnk.", ".knknnnnknk.", ".knknnnnknk.", ".kkkbbbbkkk.", "...kbkkbk...", "...kkk.kkk..",
        },
        ["sun"] = new[]
        {
            ".....yy.....", ".y...yy...y.", "..y......y..", "....kkkk....", "...kyyyyk...", "yy.kyywyk.yy",
            "yy.kyyyyk.yy", "...kYyyyk...", "....kkkk....", "..y......y..", ".y...yy...y.", ".....yy.....",
        },
        ["moon"] = new[]
        {
            "....kkkk....", "...kwwlkk...", "..kwwlk.....", ".kwwlk......", ".kwwlk......", ".kwwlk......",
            ".kwwlk......", ".kwwllk.....", "..kwwllkk.kk", "..kkwwwllllk", "....kkwwwkk.", "......kkk...",
        },
        ["time"] = new[]
        {
            "..kkkkkkkk..", "..kbbbbbbk..", "...kyyyyk...", "...kyyyyk...", "....kyyk....", ".....kk.....",
            ".....kk.....", "....kwyk....", "...kwwyyk...", "...kyyyyk...", "..kbbbbbbk..", "..kkkkkkkk..",
        },
        ["town_hall"] = new[]
        {
            ".....kr.....", ".....krrk...", ".....kk.....", ".kk.kssk.kk.", ".kskkssskksk", ".kssssssssk.",
            ".kslssslssk.", ".ksssssssskk", ".kslsBBslsk.", ".ksssBBsssk.", ".kSSSBBSSSk.", ".kkkkkkkkkk.",
        },
        ["storehouse"] = new[]
        {
            "............", ".kkkkkkkkkk.", ".kobbbbbbok.", ".kbobbbbobk.", ".kbbobbobbk.", ".kbbbookbbk.",
            ".kbbbookbbk.", ".kbbobbobbk.", ".kbobbbbobk.", ".kobbbbbbok.", ".kkkkkkkkkk.", "............",
        },
        ["house"] = new[]
        {
            ".....kk.....", "....krrk....", "...krrrrk...", "..krrrrrrk..", ".krrrrrrrrk.", "kkkkkkkkkkkk",
            ".kwwwwwwwwk.", ".kwnnwwbbwk.", ".kwnnwwbbwk.", ".kwwwwwbbwk.", ".kwwwwwbbwk.", ".kkkkkkkkkk.",
        },
        // Fishing hut: a fish leaping over blue water.
        ["fishing_hut"] = new[]
        {
            "............", "....kkkk....", "..kkllllk.kk", ".klklllllkik", "kllllllllkik", ".kiiiiiiikik",
            "..kkkkkkk.kk", "............", "nnnnnnnnnnnn", "ntnnnntnnnnt", "nnnntnnnnnnn", "nnnnnnnnnnnn",
        },
        // Forester's lodge: a young tree with a spade beside it.
        ["forester_lodge"] = new[]
        {
            "....kkkk....", "...kggggk...", "..kgGggGgk..", "..kggGgggk.k", "..kgggGggkkk", "...kgggk.kbk",
            "....kbk..kb.", "....kbk..kb.", "....kbk.kSSk", "..kkkbkkkSSk", ".kGGGGGGGkkk", "kkkkkkkkkkkk",
        },
        // Hunter's lodge: a stag's head with its antlers.
        ["hunting_lodge"] = new[]
        {
            "kw.kw..wk.wk", ".kwkw..wkwk.", "..kwwkkwwk..", "...kkbbkk...", "....kbbk....", "...kbuubk...",
            "...kbkkbk...", "...kbuubk...", "....kuuk....", "....kwwk....", ".....kk.....", "............",
        },
        ["farm"] = new[]
        {
            "..y...y...y.", ".yyy.yyy.yyy", ".yYy.yYy.yYy", ".yyy.yyy.yyy", "..Y...Y...Y.", "..g...g...g.",
            ".g.g.g.g.g.g", "..g...g...g.", "..g...g...g.", "kkkkkkkkkkkk", "bBbBbBbBbBbB", "kkkkkkkkkkkk",
        },
        ["barracks"] = new[]
        {
            "kk........kk", "klk......klk", ".klk....klk.", "..klk..klk..", "...klkklk...", "....kllk....",
            "....kllk....", "...klkklk...", ".kkbk..kbkk.", ".kbbk..kbbk.", "kbk......kbk", "kk........kk",
        },
        // Brood chamber: an earthen hive mound with a dark hatching hole and amber eggs.
        ["brood_chamber"] = new[]
        {
            "............", ".....kk.....", "....kbbk....", "...kbBbbk...", "..kbbBbbBk..", "..kBbkkbbk..",
            ".kbbkcckbbk.", ".kbBkcckBbk.", "kbbkyccykbbk", "kBbkyyyykbBk", "kbbBbbbbBbbk", "kkkkkkkkkkkk",
        },
        // Herbs: a bunch of green sprigs from the swamp tied with a band, one in flower.
        ["herbs"] = new[]
        {
            "....k...kk..", "...kgk.kwyk.", "..kgGgkkwk..", ".kgGkgkgk.k.", ".kgkkgGgkkgk", "..k.kgGgkgGk",
            "...kgkGgGgk.", "....kkGGkk..", ".....kbbk...", ".....kGGk...", ".....kGGk...", "......kk....",
        },
        ["cut_stone"] = new[]
        {
            "............", "............", "...kkkkkk...", "...klllssk..", "...ksssSSk..", "kkkkkkkkkkkk",
            "kllssklllsk.", "ksssSksssSk.", "kkkkkkkkkkkk", "klllsskllssk", "ksssSSksssSk", "kkkkkkkkkkkk",
        },
        ["mason"] = new[]
        {
            ".kk.....kk..", "kBBk...kiik.", "kBBBk.kiIk..", ".kBBBkiIk...", "..kBBBIk....", "...kbBk.....",
            "..kbkkBk....", ".kbk..kBk...", "kkkkkkkkkkkk", "klllsskllssk", "ksssSSksssSk", "kkkkkkkkkkkk",
        },
        ["planks"] = new[]
        {
            "............", "............", "kkkkkkkkkkk.", "koooooOoook.", "kOOOOOOOOOk.", ".kkkkkkkkkkk",
            ".kooOooooook", ".kOOOOOOOOOk", "kkkkkkkkkkk.", "kooooooOook.", "kOOOOOOOOOk.", "kkkkkkkkkkk.",
        },
        ["sawmill"] = new[]
        {
            "....kkkk....", "..kkiiiikk..", ".kiiliiiiik.", ".kiikkkkiik.", "kiikIkkIkiik", "kiikkIIkkiik",
            "kkkkkkkkkkkk", "kooooOooooOk", "kOOOOOOOOOOk", "kkkkkkkkkkkk", ".kBk....kBk.", ".kkk....kkk.",
        },
        // Siege workshop: a catapult's arm with a stone in its bucket, over its wheeled frame.
        ["catapult"] = new[]
        {
            "kk..........", "kSk.........", ".kbk........", "..kbk.......", "...kbk...k..", "....kbk.kbk.",
            ".....kbkbk..", "..kkkkkbkkk.", "..kbbbbbbbk.", ".kBkkkkkkBk.", "kBiBk..kBiBk", ".kBk....kBk.",
        },
        ["smelter"] = new[]
        {
            "....kk......", "....kSk.....", "..kkkSSkkk..", ".kssssssssk.", ".kslssslssk.", ".ksskkkkssk.",
            ".kskfyyfksk.", ".kskffffksk.", ".ksskkkkssk.", ".kssssssssk.", ".kSSSSSSSSk.", ".kkkkkkkkkk.",
        },
        ["wall"] = new[]
        {
            "............", "kkk.kkk.kkk.", "ksk.ksk.ksk.", "kskkkskkkskk", "kssssssssssk", "kSkkkSkkkkSk",
            "kssskssskssk", "kkkkkkkkkkkk", "kskssskssssk", "kkkkkkkkkkkk", "ksssksssksSk", "kkkkkkkkkkkk",
        },
        ["gate"] = new[]
        {
            "kkk.kkk.kkk.", "kskkkskkkskk", "kssssssssssk", "ksssskkssssk", "ksskkbbkkssk", "kskbbbbbbksk",
            "kskbBbbBbksk", "kskbbbbbbksk", "kskbBbbBbksk", "kskbbbbbbksk", "kSkbBbbBbkSk", "kkkkkkkkkkkk",
        },
        ["tower"] = new[]
        {
            ".kk..kk..kk.", ".kskkskkksk.", ".kssssssssk.", ".kkkkkkkkkk.", "..kssssssk..", "..ksskksSk..",
            "..ksskkssk..", "..kSsssssk..", "..kssssSsk..", "..kskkkksk..", "..kskbbksk..", "..kkkkkkkk..",
        },
        ["bridge"] = new[]
        {
            "............", "............", ".k..k..k..k.", ".kb.kb.kb.kb", "kkkkkkkkkkkk", "kobobobobobk",
            "kkkkkkkkkkkk", "gkB......Bkg", "GkB......BkG", "nkBnnnnnnBkn", "nnnninnnnnin", "nninnnnninnn",
        },
        ["torch"] = new[]
        {
            ".....y......", "....yfy.....", "....fyf.....", "...ffyff....", "...rfffr....", "....kkk.....",
            "....kbk.....", "....kbk.....", "....kBk.....", "....kbk.....", "....kBk.....", "....kkk.....",
        },
        ["campfire"] = new[]
        {
            "............", ".....y......", "....yfy.....", "...fyyyf....", "..ffyffyf...", "..rfffffr...",
            ".kbbkffkbbk.", "kBBbbkkbbBBk", ".kkbbbbbbkk.", "kssksssskssk", "kSSSSSSSSSSk", ".kkkkkkkkkk.",
        },
        // Basking stones: flat grey stones round a fire pit, a lizard's tail curled beside them.
        ["basking_stones"] = new[]
        {
            "............", ".....f......", "....fyf.....", "....fyyf....", "...kfffk....", "..kSRbbRSk..",
            ".kssksSkssk.", "kslsSkkSslsk", "kSSSSkkSSSSk", ".kkkkkkkkkk.", "..gG....Gg..", "...gGGGGg...",
        },
        ["lightning_rod"] = new[]
        {
            ".....k..ky..", "....kik.yy..", "....kik.yk..", "....kik.yy..", "....kIk..y..", "...kssk.....",
            "...ksSk.....", "...ksSk.....", "...ksSk.....", "...ksSk.....", "..kssSSk....", "..kkkkkk....",
        },
        // A market: a stall under a red-and-white striped awning, a gold coin on its counter.
        ["market"] = new[]
        {
            "............", ".kkkkkkkkkk.", "krrwwrrwwrrk", "krrwwrrwwrrk", ".kRkRkRkRkk.", "..b......b..",
            "..b..kk...b.", "..b.kyyk..b.", "..b.kYyk..b.", "kkkkkkkkkkkk", "kbbbbbbbbbbk", "kBBBBBBBBBBk",
        },
        // A well: a stone ring round dark water, a timber frame over it with a bucket on its rope.
        ["well"] = new[]
        {
            "..bbbbbbbb..", ".bBBBBBBBBb.", "..k......k..", "..b.kkkk.b..", "..b..k...b..", "..b..k...b..",
            "..b.kbbk.b..", "..b.kbbk.b..", ".kkkkkkkkkk.", "kSsSnnnnsSsk", "kssSSSSSSssk", ".kkkkkkkkkk.",
        },
        ["road"] = new[]
        {
            "gggkssskgggg", "ggkssskggggg", "gkssskgggggg", "gksssskggggg", "ggksssskgggg", "gggksssskggg",
            "ggggksssskgg", "gggggksssskg", "ggggksssskgg", "gggksssskggg", "ggksssskgggg", "gkssssskgggg",
        },
        ["pick"] = new[]
        {
            "..kkkkkkkk..", ".klllllllllk", "kllkkbbkklk.", "klk.kbbk.kk.", "kk..kbbk....", "....kbbk....",
            "....kbbk....", "....kbbk....", "....kbbk....", "....kbbk....", "....kBBk....", ".....kk.....",
        },
        ["bow"] = new[]
        {
            "kkk.........", "kbbkk.......", ".kBbbk......", ".kk.kbk..kk.", ".kl..kbk.kwk", ".kl..kbbkkkk",
            "kkkkkkkkkllk", ".kl..kbbkkkk", ".kl..kbk.kwk", ".kk.kbk..kk.", ".kBbbk......", "kbbkk.......",
        },
        ["star"] = new[]
        {
            ".....kk.....", ".....kvk....", "....kvvk....", "kkkkkvwvkkkk", ".kvvvwwwvvk.", "..kvvwwwvk..",
            "...kvwwvk...", "...kvvvvk...", "..kvvkkvvk..", "..kvk..kvk..", ".kvk....kvk.", ".kk......kk.",
        },
        ["bricks"] = new[]
        {
            "............", "............", "...kkkkkk...", "...kroorrk..", "...kRRRRRk..", "kkkkkkkkkkkk",
            "kroorkroork.", "kRRRRkRRRRk.", "kkkkkkkkkkkk", "kroorrkroork", "kRRRRRkRRRRk", "kkkkkkkkkkkk",
        },
        ["sprout"] = new[]
        {
            "............", "......kk....", ".kk..kggk...", "kggk.kgGk...", "kgGgkkGk....", ".kGGgkGk....",
            "..kkkGk.....", ".....Gk.....", "....kGk.....", "..kkbbbkk...", ".kbBbbbBbk..", "kkkkkkkkkkk.",
        },
        ["horse"] = new[]
        {
            "....kk.kk...", "...kBkkBk...", "...kbbbbBk..", "..kbbbbbbBk.", "..kbkbbbbbk.", ".kbbbbbbbbBk",
            "kbbbbkbbbbBk", "kbbbkkbbbbBk", ".kkk.kbbbbBk", ".....kbbbbBk", "....kbbbbbBk", "....kkkkkkkk",
        },
        ["wheel"] = new[]
        {
            "....kkkk....", "..kkbbbbkk..", ".kbbkbbkbbk.", ".kbk.kk.kbk.", "kbbkkbbkkbbk", "kbkbbkkbbkbk",
            "kbkbbkkbbkbk", "kbbkkbbkkbbk", ".kbk.kk.kbk.", ".kbbkbbkbbk.", "..kkbbbbkk..", "....kkkk....",
        },
        ["flame"] = new[]
        {
            ".....k......", "....kfk.....", "....kffk....", "...kfffk.k..", "..kffyffkfk.", "..kfyyyffk..",
            ".kffyyyyffk.", ".kfyywwyyfk.", ".kfywwwwyfk.", ".kfywwwwyfk.", "..kfyyyyfk..", "...kkkkkk...",
        },
        ["shovel"] = new[]
        {
            "....kkkk....", "....kbbk....", ".....kk.....", ".....kbk....", ".....kbk....", ".....kbk....",
            "...kkkkkkk..", "...klllllk..", "...klllllk..", "...klllllk..", "....klllk...", ".....kkk....",
        },
        ["hammer"] = new[]
        {
            "............", "..kkkkkkkk..", ".klllllllllk", ".klllllllllk", ".kIIIIIIIIk.", "..kkkbbkkk..",
            "....kbbk....", "....kbbk....", "....kbbk....", "....kbbk....", "....kBBk....", ".....kk.....",
        },
        ["shield"] = new[]
        {
            ".kkkkkkkkkk.", ".knnnnnnnnk.", ".knnnyynnnk.", ".knnnyynnnk.", ".knyyyyyynk.", ".knyyyyyynk.",
            ".knnnyynnnk.", "..knnyynnk..", "..knnyynnk..", "...knnnnk...", "....knnk....", ".....kk.....",
        },
        // Molting: a hive insect's pale new body coming out of its split shell.
        ["molt"] = new[]
        {
            "....kkkk....", "...kpwwpk...", "..kppwwppk..", "..kpkppkpk..", "k.kppppppk.k", "kOkkppppkkOk",
            "kObOkppkObOk", ".kObOkkObOk.", ".kOObOOObOk.", "..kOObbOOk..", "...kOOOOk...", "....kkkk....",
        },
        // The watch bell: a bronze bell hung from a beam, its clapper swinging.
        ["bell"] = new[]
        {
            "kkkkkkkkkkkk", "kBBBBBBBBBBk", "kkkkkkkkkkkk", ".....kk.....", "....kyyk....", "...kyyYYk...",
            "...kyyYYk...", "..kyyyYYYk..", "..kyyyYYYk..", ".kyyyyYYYYk.", "kkkkkkkkkkkk", ".....kk.....",
        },
        // Veterans' school (the Settlers): an open book with a sword over it and a gold star of experience.
        ["veterans"] = new[]
        {
            ".....y......", "....yyy.....", ".....y...k..", "........kik.", ".......kik..", "..kk..kik...",
            "..kikkik....", "...kiik.....", "..kkwkwkk...", ".kwwwkwwwk..", ".kwwwkwwwk..", "kkkkkkkkkkk.",
        },
        // Mentors (the Settlers): a helmed veteran with a hand on a young recruit's shoulder, a gold star of experience.
        ["mentors"] = new[]
        {
            "..kkk.......", ".kiiik..y...", ".kipik.yyy..", ".kpppk..y...", "..kpk..kkk..", ".kiiik.kppk.",
            "kiiiikkkppk.", "kiikiinkkk..", "kiikik.knnk.", ".kiik..knnk.", ".kk.k..kk.k.", "kkk.kk.kk.kk",
        },
        // Heirs of the fallen (the Settlers): a fallen veteran's sword standing in his grave mound, a gold star of experience rising.
        ["heirs"] = new[]
        {
            "....kyk...y.", "....kbk..yyy", "..kkkkkkk.y.", "..kyyyyyk...", "..kkkikkk...", "....kik.....",
            "....kik.....", "....kik.....", "....kik.....", "..kkbibkk...", ".kbbbbbbbbk.", "kbBbbBbbBbbk",
        },
        // Shared glory (the Settlers): the campfire the fight is told again round, gold stars of experience rising to all sides.
        ["shared_glory"] = new[]
        {
            "..y......y..", ".yyy....yyy.", "..y..y...y..", "....yyy.....", ".....y......", "............",
            ".....kk.....", "....kfyk....", "...kfyyfk...", "..kffyyffk..", ".kBbBbbBbBk.", "kBkkBkkBkkBk",
        },
        // Camp followers (the Settlers): a field tent marked with a red cross, its door open.
        ["camp_followers"] = new[]
        {
            "............", "............", ".....kk.....", "....kwlk....", "...kwwrlk...", "..kwwrrrlk..",
            ".kwwwwrlllk.", "kwwwwkkllllk", "kwwwkBBklllk", "kwwwkBBklllk", "kkkkkBBkkkkk", "gGgGgGgGgGgG",
        },
        // Grisly trophies (the Orcs): a skull with red eyes on a pole, blood dripping.
        ["trophies"] = new[]
        {
            "...kkkkkk...", "..kwwwwwwk..", ".kwwwwwwwwk.", ".kwkkwwkkwk.", ".kwkrwwkrwk.", ".kwwwkkwwwk.",
            "..kwwwwwwk..", "...kwkwkwkr.", "....kbbk..r.", "....kbbk....", "....kbbk....", "...kBBBBk...",
        },
        // Feast of the fallen (the Orcs): a haunch of red meat on a white bone.
        // Run them down (the Orcs): a bloodied orc cleaver swinging down, the speed lines of a chase under it.
        ["run_down"] = new[]
        {
            "..kkk.......", ".klllk......", "klllllk.....", "klllslbk....", ".klllkbBk...", "..kkk.kbBk..",
            "...r...kbBk.", "...r....kbBk", "ss.ss.......", "............", "sss.sss.....", "............",
        },
        // Thick hides (the Orcs): a scarred green orc hide stretched on a frame, an arrow snapped against it.
        ["thick_hides"] = new[]
        {
            "kk........kk", "kbkkkkkkkkbk", ".kGgGggGgGk.", ".kgGgrgGggk.", ".kGgGgrGgGk.", ".kgGggGgGgk.",
            ".kGgGgGgggk.", ".kgGgggGgGk.", ".kkkkkkkkkk.", "kb..w.....bk", "kk...lb...kk", "......lbB...",
        },
        // Torpor (the Reptilians): a green lizard curled asleep under a grey stone, frost over it.
        ["torpor"] = new[]
        {
            "..t.t.......", "...w........", "..t.t.......", "....kkkkkk..", "...kSsSsSSk.", "..kSsSsSsSSk",
            ".kSkkkkkkkSk", ".kk.kGGGk.kk", "...kGgygGk..", "..kGgGkGgGk.", "..kgGgGgGgk.", "...kkkkkkk..",
        },
        // Swift swimmers (the Reptilians): a lizard's back and tail low in the blue water, a white wake behind it.
        ["swift_swimmers"] = new[]
        {
            "............", "............", "............", "........kk..", ".......kgGk.", "kk...kkgygGk",
            "kgkkkgGgGggk", "nkgGgGgGgkkn", "wwnnnnnnnnnn", "nwwtnnnntnnn", "nnnnwnntnnnt", "nnnnnnnnnnnn",
        },
        // The horde (the Orcs): three green orc heads packed shoulder to shoulder under a red war banner.
        ["horde"] = new[]
        {
            "....kk......", "...krrk.....", "...krrrk....", "...krk......", "...kk.......", "............",
            ".kk..kk..kk.", "kggkkggkkggk", "kgGgkgGgkgGg", "kggkkggkkggk", ".kk..kk..kk.", "ss.ss.ss.ss.",
        },
        // Bloodlust (the Orcs): a red drop of blood over the speed lines of a charge.
        ["bloodlust"] = new[]
        {
            "......kk....", ".....krrk...", "....krrrrk..", "...krrrrrrk.", "..krrRrrrrrk", "..krRrrrrrrk",
            "..krrrrrrrrk", "...krrrrrrk.", "....kkkkkk..", "............", "ss.sss.ssss.", ".ss.sss.sss.",
        },
        // Lick their wounds (Clan Kage): a grey rat curled up in the shadows, a green cross of healing over it.
        ["lick_wounds"] = new[]
        {
            "........g...", ".......ggg..", "........g...", "...ccccc....", "..cCCCCCc...", ".cCsssssCc..",
            "cCswksssCc..", "cSssssssSc..", "cSssssssSScc", ".cSSSSSSSc.P", "..cccccc.PP.", "............",
        },
        // Shadow dance (Clan Kage): a dark rat's shape twisting aside as a white blade sweeps past it, under a crescent moon.
        ["shadow_dance"] = new[]
        {
            "........yy..", ".........yy.", "..cc......y.", ".cCCc...yyy.", ".cCCCc......", "..cCCCc..w..",
            "...cCCc.w...", "..cCCc.w....", ".cCCc.w.....", ".cCc.w......", "..c.w.......", "...w........",
        },
        // Watchers in the dark (Clan Kage): a hooded rat's head in the dark, two yellow eyes looking out far.
        ["watchers"] = new[]
        {
            "y..........y", ".y..cccc..y.", "..ccCCCCcc..", ".cCCCCCCCCc.", ".cCyykCkyyCc", ".cCCCCCCCCc.",
            "..cCCCCCCc..", "...cCCCCc...", "....cCCc....", ".....cc.....", "............", "............",
        },
        // Combined arms (the Settlers): a spear, a sword and an arrow crossed behind a round shield.
        ["combined_arms"] = new[]
        {
            "y..........y", ".l........l.", "..l..k...l..", "...l.l..l...", "....kkkk....", "...kbBBbk...",
            "..kbBrrBbk..", "..kBrRRrBk..", "..kbBrrBbk..", "...kbBBbk...", "..l.kkkk.l..", ".k........k.",
        },
        // Lone blade (Clan Kage): a single ninja blade standing upright, a crescent moon alone behind it.
        ["lone_blade"] = new[]
        {
            ".....k...yy.", "....klk...y.", "....klk...y.", "....klk..yy.", "....klk.....", "....klk.....",
            "....klk.....", "...kkkkk....", "....kRk.....", "....kRk.....", "....kkk.....", "............",
        },
        // Night runners (Clan Kage): a rat's running legs under a pale crescent moon, speed lines behind.
        ["night_runners"] = new[]
        {
            "........kk..", ".......kwwk.", "......kwk...", "......kwk...", ".......kwwk.", "........kk..",
            "..kkkkk.....", ".kbbbbbk....", "kkbbbbbbkk..", "..kb..kb....", ".kb....kb...", "kk......kk..",
        },
        // Teeming brood (the Deepfolk): a heap of pale eggs, more than can be counted, on the brood chamber's earth.
        // Terror from below (the Deepfolk): sickle claws bursting up through cracked earth, the ground flying.
        ["terror_below"] = new[]
        {
            ".B........B.", "B...k..k...B", "...kw..wk...", "...kw..wk...", "..kww..wwk..", "..kw....wk..",
            ".kwk....kwk.", "bbkbbkkbbkbb", "kbBk.bb.kBbk", "kbbk.Bb.kbbk", "kBbbbbbbbbBk", "kkkkkkkkkkkk",
        },
        // Gnawing jaws (the Deepfolk): two hooked mandibles closing on a timber, chips of wood flying.
        ["gnawing_jaws"] = new[]
        {
            ".kk......kk.", "kbbk....kbbk", "kbBk....kBbk", ".kbBk..kBbk.", "..kbBkkBbk..", "...kwk.kwk..",
            "..o.kk.kk.o.", "kkkkkkkkkkkk", "kOoOO.oOoOok", "kooOo.ooOook", "kkkkkkkkkkkk", ".o...o...o..",
        },
        // Acid blood (the Deepfolk): a burst insect shell, green acid spraying out of it in every direction.
        ["acid_blood"] = new[]
        {
            "g....g....g.", ".g...g...g..", "..g.kkk.g...", "...kGggk....", "gg.kgkgk.ggg", "...kkGkk....",
            "..g.kkk.g...", ".g...g...g..", "g....g....G.", "kkkkkkkkkkkk", "kiIiigiiIiik", "kkkkkkkkkkkk",
        },
        ["teeming_brood"] = new[]
        {
            "............", "....kkkk....", "...kwwwlk...", "..kkwwwwkk..", ".kwwkkkkwwk.", "kwwwlkkwwwlk",
            "kwwwwkkwwwwk", "kwwwkkkkwwlk", ".kkkwwwwkkk.", "..kwwwwwlk..", "BBkkkkkkkkBB", "BBBBBBBBBBBB",
        },
        // Hive larder (the Deepfolk): a fallen insect's empty shell lying over a heap of golden grain.
        ["larder"] = new[]
        {
            "............", "...k....k...", "....k..k....", "..kkkkkkkk..", ".kbbkbbkbbk.", ".kbbbbbbbbk.",
            "..kkkkkkkk..", ".k.k.k.k.k..", "...kyyyyk...", "..kyyYyyyk..", ".kyyyyyYyyk.", "kkkkkkkkkkkk",
        },
        // Plunder (the Orcs): a bulging brown loot sack tied at the neck, gold coins spilling out beside it.
        ["plunder"] = new[]
        {
            "....kk.kk...", ".....kyk....", "....kBbBk...", "...kbbbbbk..", "..kbbobbbbk.", ".kbbbbbobbk.",
            ".kbobbbbbbk.", ".kbbbbbbbBk.", "..kbbbbbBk..", "...kkkkkk.ky", "......kyyky.", ".....kyYykYy",
        },
        ["feast"] = new[]
        {
            "....kkkk....", "...kRrrrk...", "..kRrrrrrk..", "..kRrrrrrk..", "..kRrrrrrk..", "...kRrrrk...",
            "....kRrk....", ".....kwk....", ".....kwk....", "....kwwwk...", "....kwkwk...", ".....k.k....",
        },
        // Blood rage (the Orcs): a snarling green face, red eyes, tusks, a drop of blood.
        ["blood_rage"] = new[]
        {
            "............", "..kkkkkkkk..", ".kGGGGGGGGk.", "kGkkGGGGkkGk", "kGkrkGGkrkGk", "kGGkGGGGkGGk",
            "kGGGGGGGGGGk", "kGkkkkkkkkGk", "kGwkRRRRkwGk", ".kGkkkkkkGk.", "..kkkkkkkkr.", "..........r.",
        },
        ["drum"] = new[]
        {
            "k........k..", ".k......k...", "..kkkkkkkkk.", ".klllllllllk", ".kwwwwwwwwwk", ".kRkrrkrrkRk",
            ".krrkrrkrrrk", ".krkrrrkrrrk", ".kRrkrkrrrRk", ".krrrkrrrrrk", ".kRRRRRRRRRk", "..kkkkkkkkk.",
        },
        // The giant's heart: a lump of grey stone with a glowing amber core.
        ["giant_heart"] = new[]
        {
            "............", "...kkkkkk...", "..kssSssssk.", ".ksSsyysSsk.", ".kssyffysSk.", ".kSsyffyssk.",
            ".kssyyyysSk.", ".ksSssssssk.", "..ksSsssSk..", "...kssSsk...", "....kssk....", ".....kk.....",
        },
        // An old ruin's carved stone tablet, gold writing on grey, standing in grass.
        // Wardens' charts: an old map with a path to a red cross over grey ruin stones.
        ["chart"] = new[]
        {
            "............", ".kkkkkkkkkk.", "kppppppppppk", "kpbpppprprpk", "kppbppppRppk", "kpppbbprprpk",
            "kppppppbpppk", "kpsppppbpppk", "kssspbbppppk", "kppppppppppk", ".kkkkkkkkkk.", "............",
        },
        // Trail maps: a scrawled map of woods, hills and a trail to a red paw mark.
        ["trail_map"] = new[]
        {
            "............", ".kkkkkkkkkk.", "kpgGpppppkpk", "kgGgppppkkkk", "kpkbpbpbpBpk", "kppppppppbpk",
            "kpppppppbppk", "kppprpbbpppk", "kpprrrpppgpk", "kpppkppppGgk", ".kkkkkkkkkk.", "............",
        },
        ["ruin"] = new[]
        {
            "....kkkk....", "...klllsk...", "..klsssssk..", "..ksysysSk..", "..kssyssSk..", "..ksyyysSk..",
            "..kssySsSk..", "..ksyssSsk..", ".kkssSssskk.", ".kGgggggGGk.", "..kkkkkkkk..", "............",
        },
        // A lost band's camp: a canvas tent with its flap open, and a small fire beside it.
        ["band"] = new[]
        {
            "............", "...kk.......", "..kwbk......", ".kwwbbk.....", ".kwkkbk.....", "kwwkckbk..f.",
            "kwkcckbk.fyf", "kwkcckbbkfyf", "kkkkkkkkkkfk", "........kBBk", "............", "............",
        },
        // A mercenary company: its banner on a pole, a gold coin on it (what it fights for).
        ["company"] = new[]
        {
            "kk..........", "kkkkkkkkkk..", "kkrrrrrrrk..", "kkrryyyrrk..", "kkryYYyyrk..", "kkryYyyyrk..",
            "kkrryyyrrk..", "kkrrrrrrrk..", "kkrrkrrkrk..", "kkkk.kk.kk..", "kk..........", "kk..........",
        },
        // A quest giver's scroll: parchment with lines of writing and a red seal.
        ["quest"] = new[]
        {
            "............", ".kkkkkkkkkk.", "kBbwwwwwwbBk", ".kwkkkkkwwk.", ".kwwwwwwwwk.", ".kwkkkkkkwk.",
            ".kwwwwwwwwk.", ".kwkkkkwrrk.", ".kwwwwwwrRk.", "kBbwwwwwwbBk", ".kkkkkkkkkk.", "............",
        },
        // A quest's goal: a gold mark.
        ["quest_goal"] = new[]
        {
            "....kkkk....", "...kyyyyk...", "...kyYYyk...", "...kyYYyk...", "....kyyk....", "....kyyk....",
            "....kyyk....", ".....kk.....", "....kkkk....", "...kyyyyk...", "...kyYYyk...", "....kkkk....",
        },
        // The Warden's horn: a curved horn banded in old silver.
        ["wardens_horn"] = new[]
        {
            "............", "..........kk", ".........kwk", "........klsk", ".......klsk.", "..kk..klsk..",
            ".klsk.kSk...", ".klllklsk...", "..kllllsk...", "...klllk....", "....kkk.....", "............",
        },
        // The Sunwheel amulet: a gold wheel of spokes on a cord.
        ["sunwheel"] = new[]
        {
            ".....kk.....", "....kyyk....", "..kkkyykkk..", ".kyk.yy.kyk.", ".ky.kyyk.yk.", "kyyyyyyyyyyk",
            "kyyyyyyyyyyk", ".ky.kyyk.yk.", ".kyk.yy.kyk.", "..kkkyykkk..", "....kyyk....", ".....kk.....",
        },
        // The sunstone circlet: a gold band with a glowing orange stone at its front.
        ["sunstone_circlet"] = new[]
        {
            "............", "............", ".....kk.....", "....kfwk....", "..kkkffkkk..", ".kyyykkyyyk.",
            "kyYk....kYyk", "kyk......kyk", "kYyk....kyYk", ".kYyyyyyyYk.", "..kkkkkkkk..", "............",
        },
        // A boar's tusk, curved, on a strap.
        ["tusk"] = new[]
        {
            "............", "..........k.", ".........kwk", "........kwlk", ".......kwlk.", "......kwlk..",
            "....kkwlk...", "..kkwwlk....", ".kwwllk.....", "kbbkkk......", "kBk.........", ".k..........",
        },
        // The bog lantern: a cold green light in a cage of reeds, on a hook.
        ["bog_lantern"] = new[]
        {
            ".....kk.....", "....k..k....", ".....kk.....", "...kGkkGk...", "..kGgttgGk..", "..kgtwwtgk..",
            "..kgtwwtgk..", "..kGgttgGk..", "...kGkkGk...", "....kGGk....", ".....kk.....", "............",
        },
        // The wraithlight lantern: an old iron lantern on a ring, a pale ghost-light burning in it.
        ["wraithlight_lantern"] = new[]
        {
            ".....kk.....", "....k..k....", "...kkkkkk...", "...kSSSSk...", "..kSkttkSk..", "..kStwwtSk..",
            "..kktwwtkk..", "..kStwwtSk..", "..kSkttkSk..", "...kSSSSk...", "...kkkkkk...", "....kSSk....",
        },
        // A wardfire: a stone brazier with a pale blue-white flame, lit against the dead.
        ["wardfire"] = new[]
        {
            ".....t......", "....ttt..t..", "...ttwt.tt..", "..ttwwwtt...", "..twwwwwt...", ".kkkkkkkkkk.",
            ".klslslslsk.", "..kssssssk..", "...kSssSk...", "....kSSk....", "...kSSSSk...", "..kkkkkkkk..",
        },
        // A restless shade: a pale hooded ghost with cold points for eyes, trailing off into wisps.
        ["restless_shade"] = new[]
        {
            "....kkkk....", "...kiiiik...", "..kiilliik..", "..kictticik.", "..kiiiiiik..", ".kiilllliik.",
            ".kilwwwwlik.", ".kiilwwliik.", "..kiillik...", "..kik.kik...", "..k.k..k.k..", "............",
        },
        // The crab shell shield: a round red shell with ridges.
        ["crab_shell"] = new[]
        {
            "............", "...kkkkkk...", "..krrRRrrk..", ".krrRrrRrrk.", ".krRrrrrRrk.", ".krrrRRrrrk.",
            ".krRrrrrRrk.", ".krrRrrRrrk.", "..krrRRrrk..", "...kkkkkk...", "....kppk....", ".....kk.....",
        },
        // The shade pelt: a blue-black wolf's pelt worn as a hooded cloak, its pale eyes still in the hood.
        ["shade_pelt"] = new[]
        {
            "....kkkk....", "...kcCCck...", "..kcCttCck..", "..kcCCCCck..", ".kcCcCCcCck.", ".kcIcCCcIck.",
            "kcCIcCCcICck", "kcCcCCCCcCck", "kcCcCIICcCck", "kcCcCCCCcCck", ".kkcICCIckk.", "...kkkkkk...",
        },
        // Silk knives: a hooked blade cutting a white thread.
        ["silk_knife"] = new[]
        {
            "........kk..", ".......kllk.", "......klk.k.", ".....kllk...", "w...klik...w", ".w.klik...w.",
            "..wlik...w..", "..kik.ww....", ".kBkk.......", "kBBk........", "kBk.........", ".k..........",
        },
        // Spider silk: a skein of white silk wound on a stick, a thread trailing from it.
        ["spider_silk"] = new[]
        {
            "............", "...kkkkkk...", "..kwlwlwlwk.", ".kwlwlwlwlwk", ".kwlwlwlwlwk", "kBbbbbbbbbBk",
            ".kwlwlwlwlwk", ".kwlwlwlwlwk", "..kwlwlwlwk.", "...kkkkkk...", "......kw....", ".......kw...",
        },
        // The packlord's flail: a bone haft, an iron chain and a barbed iron head.
        ["packlord_flail"] = new[]
        {
            "........kk..", ".......kssk.", "......ksSSsk", "......kSsSSk", ".....kskSSk.", "....kSk.kk..",
            "...ksk......", "..kwk.......", ".kwlk.......", "kwlk........", "kwk.........", ".k..........",
        },
        // The captain's cutlass: a curved steel blade with a gilt basket hilt.
        ["captains_cutlass"] = new[]
        {
            "..........k.", ".........ksk", "........kslk", ".......kslk.", "......kslk..", ".....kslk...",
            "..k.kslk....", ".kyksllk....", "..kyyk......", ".kyBkyk.....", "kBk..kyk....", ".k....k.....",
        },
        // The dragonscale: a broad red-black scale, ridged, glowing orange at its heart, shaped like a shield.
        ["dragonscale"] = new[]
        {
            "............", "..kkkkkkkk..", ".kRRRRRRRRk.", ".kRrrrrrrRk.", ".kRrRrrRrRk.", ".kRrroorrRk.",
            ".kRryooyrRk.", "..kRryyrRk..", "..kRrrrrRk..", "...kRRRRk...", "....kRRk....", ".....kk.....",
        },
        // The kraken pearl: a great pale pearl glinting blue-white, held in the curl of a purple tentacle.
        ["kraken_pearl"] = new[]
        {
            "............", "....kkkk....", "...kwwllk...", "..kwwwlllk..", "..kwtwlllk..", "..kllllisk..",
            "...kllisk...", "kk..kkkk..kk", "kvk......kvk", ".kvkk..kkvk.", "..kvvvvvvk..", "...kkkkkk...",
        },
        // The hydra scale: a broad green scale edged in gold, shaped like a shield.
        ["hydra_scale"] = new[]
        {
            "............", "..kkkkkkkk..", ".kyGGGGGGyk.", ".kGgggggGGk.", ".kGggGgggGk.", ".kGgggggGGk.",
            ".kyGggGggGk.", "..kGgggGGk..", "..kyGgggyk..", "...kGGGGk...", "....kyyk....", ".....kk.....",
        },
        // The moonfang: a long pale fang gleaming like silver, hung on a dark cord.
        ["moonfang"] = new[]
        {
            "..kk....kk..", "..kBk..kBk..", "...kBkkBk...", "....kBBk....", "....kwwk....", "...kwllwk...",
            "...kwlwlk...", "...kwllwk...", "....kwlk....", "....kwlk....", ".....kwk....", "......k.....",
        },
        // The barrow blade: an old notched sword, rust on its blade and a green-bronze hilt.
        ["barrow_blade"] = new[]
        {
            "..........kk", ".........ksk", "........kslk", ".......ksuk.", "......kslk..", ".....kulk...",
            "..k.kslk....", ".kgkslk.....", "..kggk......", ".kgkkgk.....", "kgk..kgk....", ".k....k.....",
        },
        // The necromancer's staff: a blackened staff crowned with a skull, its eyes burning green.
        ["necro_staff"] = new[]
        {
            "......kkkk..", ".....kwwwwk.", ".....kgwgwk.", ".....kwwwwk.", "......kwwk..", "......kBk...",
            ".....kBk....", "....kBk.....", "...kBk......", "..kBk.......", ".kBk........", "kBk.........",
        },
        // The hag's charm: bound twigs hung from a cord, a bird's skull and a green glass bead.
        ["hag_charm"] = new[]
        {
            ".....kk.....", "....k..k....", ".....kk.....", "....kwwk....", "...kwkwkk...", "....kwwk....",
            "...kBkkBk...", "..kBkggkBk..", ".kBk.kgk.kBk", "kBk...k...kB", ".k.........k", "............",
        },
        // The war-crown: a warlord's crown of black iron spikes, a red stone set in it, on a red band.
        ["warlord_crown"] = new[]
        {
            "............", ".k...kk...k.", ".kk.kSSk.kk.", ".kSkkSSkkSk.", ".kSSSSSSSSk.", ".kSCSSSSCSk.",
            ".kSSSrrSSSk.", ".kSSrRRrSSk.", ".kSSSrrSSSk.", ".kkkkkkkkkk.", ".kRRRRRRRRk.", "..kkkkkkkk..",
        },
        // Earthsplitter: a grey stone hammer head on an iron haft, cracks of orange light in it.
        ["earthsplitter"] = new[]
        {
            "..kkkkkkk...", ".kSsssssSk..", ".ksSfsSssk..", ".kssfSsfsk..", ".kSsssssSk..", "..kkkSkkk...",
            ".....kIk....", ".....kIk....", ".....kik....", "....kfIfk...", "...kfk.kfk..", "....k...k...",
        },
        // Wyrmscale aegis: a round shield of a pale blue crystal scale in a dark rim, a white gleam on it.
        ["wyrmscale_aegis"] = new[]
        {
            "...kkkkkk...", "..kittttik..", ".kittwwttik.", ".kitwwtttik.", ".kittttttik.", ".kIittttiIk.",
            ".kIiittiiIk.", "..kIittiIk..", "..kIIiiIIk..", "...kIIIIk...", "....kIIk....", ".....kk.....",
        },
        // Hydra-hide hauberk: a green coat of scales with barbs sticking out at the edges.
        ["hydra_hauberk"] = new[]
        {
            ".w.kk..kk.w.", "..kGGkkGGk..", ".kGgGggGgGk.", "wkGgggggggkw", ".kGgGgGgGGk.", "..kGgggggk..",
            "..kGgGgGGk..", ".wkGgggggkw.", "..kGgGgGGk..", "..kGgggggk..", "..kkkkkkkk..", "............",
        },
        // Warlord's horn: a curled ram's horn banded in red, its mouth wide.
        ["warlords_horn"] = new[]
        {
            "............", "........kkk.", ".......kwpwk", "......kppppk", ".....kRRkpk.", "....kppk.kk.",
            "...kRRk.....", "..kppk......", ".kpppk......", "kpppk.......", "kkpk........", "..k.........",
        },
        // Grave-shroud: a grey hooded cloak fading into mist at its foot, two pale eyes in the hood.
        ["grave_shroud"] = new[]
        {
            "....kkkk....", "...kSSSSk...", "..kSccccSk..", "..kSctctSk..", "..kSccccSk..", ".kSSSccSSSk.",
            ".kSlSSSSlSk.", ".kSSlSSlSSk.", "kSlSSSSSSlSk", ".lSlSlSlSl..", "..l.l.l.l...", "............",
        },
        // The bandit chief's hood: a green hood with a dark opening, a long knife crossed behind it.
        ["bandit_hood"] = new[]
        {
            "..........k.", ".........ksk", "...kkkk.kslk", "..kGggGkslk.", ".kGgggGkslk.", ".kGkkkkGlk..",
            ".kGkcckGk...", ".kGkcckGk...", "kGGkkkkGGk..", "kGgggggGGkk.", "kGGGGGGGGkBk", ".kkkkkkkkk.k",
        },
        // The queen's sting: a long black and amber sting, a bead of venom at its tip.
        ["queens_sting"] = new[]
        {
            "........kkk.", ".......kyyk.", "......kyYyk.", ".....kkkkk..", "....kyyyk...", "...kkkkk....",
            "..kyyyk.....", "..kkkk......", ".kkk........", ".kk.........", "kgk.........", ".k..........",
        },
        // Gliding: a glider seen from below, canvas wings spread wide on cane spars, the scout hanging under them.
        ["glider"] = new[]
        {
            "............", "............", "kk........kk", "kwkk....kkwk", "kwwwkkkkwwwk", "kwwwwbbwwwwk",
            ".kwwkppkwwk.", "..kk.kk.kk..", ".....kk.....", ".....kk.....", "....k..k....", "............",
        },
        // Skyreavers: dark ragged bat wings on bone spars, a green orc between them, a red eye.
        ["skyreaver"] = new[]
        {
            "............", "l..........l", "kl........lk", "kBl..gg..lBk", "kBBlkgrklBBk", "kBBBkggkBBBk",
            "kBkBkggkBkBk", ".k.kkBBkk.k.", ".....kk.....", ".....kk.....", "....k..k....", "............",
        },
        // The storm pinion: a long storm-grey harpy feather, a spark crackling off it.
        ["storm_pinion"] = new[]
        {
            "..........k.", ".........ksk", "........kslk", ".......kslsk", "......kslsk.", ".....kslsk..",
            "....kSlsk...", "...kSlsk....", "..kSlsk..t..", ".kSsk...ttt.", ".kk......t..", "k...........",
        },
        // A gargoyle: a horned stone head over spread bat wings, its eyes burning ember-orange.
        ["gargoyle"] = new[]
        {
            "............", "k...k..k...k", "kk.kSkkSk.kk", "kSkkssssskSk", "kSSksfssfkSk", "kSSkssssskSk",
            "kSkSkswwskSk", "kk.kSskkSk.k", "k...kssssk..", "....kSkkSk..", "...kk....kk.", "............",
        },
        // The heartstone: a gargoyle's heart, a knot of grey stone split by a seam of ember light.
        ["gargoyle_heart"] = new[]
        {
            "............", "..kkk..kkk..", ".kslSkkslSk.", "kslsSSfsSSSk", "kssSSffSSSSk", "kSSSSfSSSSSk",
            ".kSSSffSSSk.", "..kSSSfSSk..", "...kSSfSk...", "....kSSk....", ".....kk.....", "............",
        },
        // A basilisk: a crowned lizard's head in profile, its eye burning green.
        ["basilisk"] = new[]
        {
            "............", "...k.k.k....", "..kykykyk...", "..kGGGGGGk..", ".kGgggggGGk.", "kGggtkggggGk",
            "kGgggggggggk", "kGGggggrrrrk", ".kGGgggkkkk.", "..kGGGGk....", "...kkkk.....", "............",
        },
        // The basilisk's eye: a dull jade eye with a slit of a pupil, set in a ring of grey scale.
        ["basilisk_eye"] = new[]
        {
            "............", "....kkkk....", "..kkSSSSkk..", ".kSGggggGSk.", ".kGgggkggGk.", "kSggggkgggSk",
            "kSggggkgggSk", ".kGgggkggGk.", ".kSGggggGSk.", "..kkSSSSkk..", "....kkkk....", "............",
        },
        // The face of many: a pale borrowed face, dried thin, with empty eyes.
        ["face_of_many"] = new[]
        {
            "...kkkkkk...", "..kwwwwwwk..", ".kwwwwwwwwk.", ".kwkkwwkkwk.", ".kwkkwwkkwk.", ".kwwwwwwwwk.",
            ".kwwwllwwwk.", ".kswwwwwwsk.", "..kswkkwsk..", "..kssssssk..", "...kssssk...", "....kkkk....",
        },
        // The quivering core: an ooze's heart, a dark green knot in a drop of jelly, still trembling.
        ["quivering_core"] = new[]
        {
            "....kkkk....", "..kkllllkk..", ".kllggggllk.", ".klgggggglk.", "klggGGGGggk.", "klgGkkkkGgk.",
            "klgGkkkkGgk.", "klggGGGGggk.", ".klgggggglk.", ".kllggggllk.", "..kkllllkk..", "....kkkk....",
        },
        // The maw tooth: a rockmaw's great grinding fang, stone-grey at its root.
        ["maw_tooth"] = new[]
        {
            "....kkkk....", "...kSSSSk...", "..kSsssSSk..", "..kwwwwwlk..", "..kwwwwwlk..", "..kwwwwllk..",
            "...kwwwlk...", "...kwwwlk...", "....kwlk....", "....kwlk....", ".....kk.....", "............",
        },
        // The wyrm crystal: a violet crystal, glowing at its heart.
        ["wyrm_crystal"] = new[]
        {
            ".....kk.....", "....kvvk....", "...kvttvk...", "...kvwtvk...", "..kvtwwtvk..", "..kvtwwtvk..",
            "..kvttttvk..", "..kvttttvk..", "...kvttvk...", "...kvttvk...", "....kvvk....", ".....kk.....",
        },
        // The Deepking's hammer: a black iron hammer head banded with gold, on a long haft.
        ["deepking_hammer"] = new[]
        {
            "..kkkkkkkk..", ".kCCCCCCCCk.", ".kcCyyyyCck.", ".kcCyyyyCck.", ".kCCCCCCCCk.", "..kkkbBkkk..",
            ".....bBk....", ".....bBk....", ".....bBk....", ".....bBk....", ".....yyk....", ".....kkk....",
        },
        // A sealed vault: a door of dark stone under a carved arch, a gold seal across it, crystal lamps at its sides.
        ["vault"] = new[]
        {
            "....kkkk....", "..kkSSSSkk..", ".kSSkkkkSSk.", ".kSkCCCCkSk.", "tkSkCCCCkSkt", "tkSkyyyykSkt",
            ".kSkCyyCkSk.", ".kSkCCCCkSk.", ".kSkCCCCkSk.", "kkSkCCCCkSkk", "kssssssssssk", "kkkkkkkkkkkk",
        },
        // A crown: the great works (see Rts.Sim.World.AscendancySystem) and the final techs that open them.
        ["crown"] = new[]
        {
            "............", "............", "k....k....k.", "ky..kyk..yk.", "kyk.kyk.kyk.", "kyykyyykyyk.",
            "kyyyyryyyyk.", "kyyyrRryyyk.", "kyyyyryyyyk.", "kYYYYYYYYYk.", ".kkkkkkkkkk.", "............",
        },
        // A faction power (see Rts.Sim.Units.PowerSystem): a burst of gold light with a white heart.
        ["power"] = new[]
        {
            ".....kk.....", ".....yk.....", "..k..yy..k..", "...kyYYyk...", "...yYwwYy...", "kyyYwwwwYyyk",
            "kyyYwwwwYyyk", "...yYwwYy...", "...kyYYyk...", "..k..yy..k..", ".....ky.....", ".....kk.....",
        },
        ["paw"] = new[]
        {
            "............", "..kk....kk..", ".kBBk..kBBk.", ".kBBk..kBBk.", "..kkkkkkkk..", "kk.kBBBBk.kk",
            "kBkBBBBBBkBk", "kBkBBBBBBkBk", ".kkBBBBBBkk.", "..kBBBBBBk..", "...kBBBBk...", "....kkkk....",
        },
        // Field dressings: a roll of white linen, spotted red where it binds a wound.
        ["bandage"] = new[]
        {
            "............", "....kkkk....", "...kwwwwk...", "..kwlwwlwk..", "..kwwrrwwk..", "..kwrRRrwk..",
            "..kwwrrwwk..", "..kwlwwlwk..", "...kwwwwkk..", "....kkkkwwk.", ".......kwwlk", "........kkk.",
        },
        // The field hospital (Field hospital): a white tent marked with a red cross, pitched on the grass.
        ["field_hospital"] = new[]
        {
            ".....kk.....", "....kwwk....", "...kwrrwk...", "...kwrrwk...", "..kwrrrrwk..", "..kwwrrwwk..",
            ".kwwwrrwwwk.", ".kwwwkkwwwk.", "kwwwkBBkwwwk", "kwwwkBBkwwwk", "kkkkkBBkkkkk", "GGGGGGGGGGGG",
        },
        // The Book of Grudges (the Dwarves): a heavy leather-bound book with iron corners and a red mark on its cover.
        ["grudge"] = new[]
        {
            "............", ".kkkkkkkkk..", ".kSBBBBBSkw.", ".kBBBBBBBkw.", ".kBBrRrBBkw.", ".kBBRrRBBkw.",
            ".kBBrRrBBkw.", ".kBBBBBBBkw.", ".kBBBBBBBkw.", ".kSBBBBBSkw.", ".kkkkkkkkkw.", "..wwwwwwwww.",
        },
        // Runes of warding (the Dwarves): a round stone carved with a glowing golden ward rune.
        // Shoulder to shoulder: three dwarves' helmets over their shields locked in a line.
        ["shoulder"] = new[]
        {
            "............", ".kk..kk..kk.", "kSSkkSSkkSSk", "kkkkkkkkkkkk", "kiikkiikkiik", "kiIkkiIkkiIk",
            "kyykkyykkyyk", "kiIkkiIkkiIk", "kiikkiikkiik", ".kIk.kIk.kIk", "..k...k...k.", "............",
        },
        // Staggering blows (the Dwarves): an iron war hammer, and the stars of the one it struck.
        ["stagger"] = new[]
        {
            "y.........y.", ".y..kkkk.y..", "...kiiiik...", "..kiIiiIik..", "..kiiiiiik..", "...kkbbkk...",
            "....kbbk..y.", "....kbbk.yky", "....kbbk..y.", "....kbBk....", "....kBBk....", ".....kk.....",
        },
        // Ring dance (the Fey): a ring of red-capped toadstools round a fey sparkle, the dance in the middle.
        ["ring_dance"] = new[]
        {
            "............", "...rr..rr...", "...ww..ww...", ".rr..vv..rr.", ".ww.v..v.ww.", "....v..v....",
            "rr...vv...rr", "ww..v..v..ww", ".rr.v..v.rr.", ".ww..vv..ww.", "...rr..rr...", "...ww..ww...",
        },
        // Mischief (the Fey): a thorn stabbing in from the side at a shield turned the other way.
        ["mischief"] = new[]
        {
            "............", "......kkk...", ".....kbbbk..", "....kbBBbk..", "....kbBBbk..", "kk..kbBBbk..",
            "kgkkkkbbbk..", ".kgGgggkk...", "kgkkkkbbbk..", "kk..kbbbbk..", ".....kkkk...", "............",
        },
        // Will-o'-the-wisp (the Fey): a pale blue flame burning bright against the night sky, a crescent moon above it.
        ["will_o_wisp"] = new[]
        {
            "cccccccckkcc", "ccccccckwwcc", "cccccccckwcc", "ccccctcccccc", "cccctwtccccc", "ccccttwtcccc",
            "ccctwwwtcccc", "ccctwwwwtccc", "cctwwwwwtccc", "ccctwwwtcccc", "cccctttccccc", "cccccccccccc",
        },
        // The quarry (the Fey): a white stag's antlers over a spear driven down at a drop of blood.
        ["hunt_quarry"] = new[]
        {
            "w..w....w..w", ".ww......ww.", "..wwwkkwww..", "....kssk....", "....kssk....", ".....ll.....",
            ".....ll.....", ".....ll.....", ".....ll.....", ".....rr.....", "....rrRr....", ".....RR.....",
        },
        // Far shot (the Elves): a long arrow in flight, its fletching at the bottom left, its head at the top right.
        ["far_shot"] = new[]
        {
            "........kkkk", ".........kwk", "........kbwk", ".......kbk.k", "......kbk...", ".....kbk....",
            "....kbk.....", "...kbk......", "kgkbk.......", "kGgk........", "kGGgk.......", "kkkkk.......",
        },
        // Braced crossbows (the Dwarves): a heavy crossbow laid across a forked iron brace planted in the ground.
        ["brace"] = new[]
        {
            "............", "..kkkkkkkk..", ".kbbbbbbbbk.", "kbkkkkkkkkbk", "kk..kiik..kk", "....kiik....",
            "....kiik....", "...kkiikk...", "...ki..ik...", "...ki..ik...", "...ki..ik...", "..kkk..kkk..",
        },
        // Sun-warmed blood (the Reptilians): a lizard stretched out on a warm stone under a blazing sun.
        ["sun_warmed"] = new[]
        {
            "....y..y....", ".y..yyyy..y.", "..yyYYYYyy..", "..yYyyyyYy..", "yyyYyyyyYyyy", "..yYyyyyYy..",
            "..yyYYYYyy..", ".y..y..y..y.", "........kkk.", "kkkkkkkkgggk", "GggggggggGkk", "kSsSsSsSsSsk",
        },
        // Low in the water (the Reptilians): a lizard's eyes and snout above the blue water, an arrow glancing off it.
        ["low_water"] = new[]
        {
            ".........ww.", "........wb..", ".......wb...", "......kb....", "..kk..k.....", ".kgGk.......",
            "kgyGggggk...", "kgGggggGGk..", "nntnnnnntnnn", "ntnnnntnnnnt", "nnnntnnnnntn", "nnnnnnnnnnnn",
        },
        // Tunnel fighters (the Dwarves): a dwarf war hammer raised in the dark mouth of a stone tunnel.
        ["tunnel_fight"] = new[]
        {
            "..kkkkkkkk..", ".kSsSsSsSsk.", "kSskkkkkksSk", "kSkcciiccksk", "kskciiiicksk", "kSkcciiccksk",
            "kskccBcccksk", "kSkccBcccksk", "kskccBcccksk", "kSkccBcccksk", "kskccccccksk", "kkkkkkkkkkkk",
        },
        // Deep-hewn stone (the Dwarves): three courses of great dark hewn blocks, a golden rune cut in the middle one.
        ["hewn_stone"] = new[]
        {
            "kkkkkkkkkkkk", "ksssskSsssSk", "kSlssksSssSk", "kSSSSkSSSSSk", "kkkkkkkkkkkk", "ksskyssykssk",
            "kSSkSyySkSSk", "kkkkkkkkkkkk", "ksssSksssssk", "kSlsSkSlsssk", "kSSSSkSSSSSk", "kkkkkkkkkkkk",
        },
        // Fairy tithe (the Fey): a little heap of fairy gold, the slain's due, with violet mana rising off it.
        ["fairy_tithe"] = new[]
        {
            "...v....t...", ".t..v..v....", "....vtv...v.", ".....v......", "....kkkk....", "...kyyyyk...",
            "...kYyyYk...", "..kkkkkkkk..", ".kyyyykyyyk.", ".kYyyYkYyYk.", "kkkkkkkkkkkk", "kyyyYkyyyyYk",
        },
        // Giant-slayers (the Dwarves): a dwarf axe under the great skull of a giant.
        ["giant_slayer"] = new[]
        {
            "...kkkkkk...", "..kllllllk..", ".kllllllllk.", ".klkkllkklk.", ".klkrllrklk.", ".kllllllllk.",
            "..klkllklk..", "..kwkwwkwk..", "kiik.kkkk...", "kIiikkkkkkkk", "kIiiBbbbbbbk", "kIiikkkkkkkk",
        },
        // Avenge the fallen (the Dwarves): a dwarf axe raised over a fallen kinsman's horned helm, blood at its rim.
        ["vengeance"] = new[]
        {
            ".......kkk..", "......kllk..", ".....kllk...", "....kkBkk...", "...k.kBk....", "....kBk.....",
            "...kBk......", "w.kkkkkk..w.", "wkSssssSk.w.", ".kSsrrsSkw..", "kSSSSSSSSk..", ".rkkkkkkkr..",
        },
        // Bring down the roof (the Dwarves): rocks falling from a cracked tunnel roof onto a crushed helm below.
        ["cave_in"] = new[]
        {
            "kkkkkkkkkkkk", "kSSsSkkSsSSk", "kSsSk..kSsSk", "kkkk....kkkk", "....kSk.....", "...kSsk..kk.",
            "....kk..kSsk", ".kk......kk.", "kSsk..kkkk..", ".kk..kllllk.", "....klkllklk", "SSSSSSSSSSSS",
        },
        ["ward_rune"] = new[]
        {
            "...kkkkkk...", "..kSSSSSSk..", ".kSsyssysSk.", "kSssysysssSk", "kSsssyysssSk", "kSssssyssssk",
            "kSssssyssssk", "kSsssyysssSk", "kSssysysssSk", ".kSsyssysSk.", "..kSSSSSSk..", "...kkkkkk...",
        },
        // An ear: the listening post, which hears units underground (see Rts.Sim.VisionSystem).
        ["ear"] = new[]
        {
            "............", "....kkkk....", "...kppppk...", "..kpPPPppk..", "..kpPkkPpk..", "..kpPk.kpk..",
            "...kPPkpk...", "....kkPpk...", "......kpk...", "...kk.kpk...", "...kpkppk...", "....kkkk....",
        },
        // The crystal lens (Crystal lens): a great violet-rimmed lens of crystal on a stone stand.
        ["lens"] = new[]
        {
            "....kkkk....", "..kkvvvvkk..", ".kvvttttvvk.", ".kvtwwtttvk.", ".kvtwttttvk.", ".kvttttttvk.",
            ".kvvttttvvk.", "..kkvvvvkk..", "....kSSk....", ".....kk.....", "...kSSSSk...", "...kkkkkk...",
        },
        // The delver (Cave guides): a hooded guide with a lamp on its brow and a crystal-tipped staff.
        ["delver"] = new[]
        {
            "....kkkk..kt", "...kCCCCk.kv", "..kCCyyCCkk.", "..kCkppkCkk.", "..kCpppPCk..", "...kppPPk...",
            "..kkBBBBkk..", ".kBBBBBBBk..", ".kBBkBBkBBk.", "..kBBBBBBk..", "..kBBkkBBk..", "..kkk..kkk..",
        },
        // The dark power: a black heart split with violet veins round a burning eye.
        ["dark_heart"] = new[]
        {
            "............", ".kkk...kkk..", "kcvck.kcccck", "kccvckcvccck", "kcccvkvcccck", "kccckffkccck",
            ".kcckffkcck.", "..kccvvcck..", "...kcvcck...", "....kcck....", ".....kk.....", "............",
        },
    };
}
