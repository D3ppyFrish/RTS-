"""The ships restyled to match Sawyer's Meshy models: the troop ship, the fishing boat, the schooner and the bombard
ship, every faction's.

Sculpted voxel by voxel in the Meshy models' noisy, hand-painted way (mounts.py's Painter, siege.py's timbers), but at
a sixteenth of a block (the game draws each voxel two sculpt units across: Sculpted.Imported's ShipImportedRig), since
a ship is many blocks long. Each faces +z (the bow) and is centred on the unit; the lowest SINK voxels are the hull
under the water line, and the deck is where those aboard stand (UnitModels.DeckHeight). Planked hulls with tarred
bottoms and a wale in the owner's colour, billowing sails with the owner's colour in their bands and badges, pennants
and a flag, rigging, a lantern at the stern (lit in the game) and the work of each ship on deck. The owner's colour is
the magenta TEAM tones (siege.py). Run through build.py; `python3 ships.py` writes a preview to /tmp/ships.png.
"""
import math
import numpy as np
import kb
from mounts import blank, Painter, _noise
from siege import team, timber, rivets, stone, WOOD, WOOD_D, WOOD_L, BEAM, BEAM_D, BEAM_L, IRON, IRON_D, IRON_L, \
    ROPE, ROPE_D, LEATHER, LEATHER_D, STONE, STONE_D, TEAM, TEAM_D, TEAM_DD

HULL, HULL_D, HULL_L = (122, 78, 42), (86, 54, 28), (150, 102, 58)      # hull planks, oiled
TAR, TAR_D = (52, 40, 32), (36, 28, 22)                                 # the tarred bottom
DECK, DECK_D, DECK_L = (176, 136, 86), (136, 100, 60), (198, 160, 106)  # scrubbed deck planks
SAIL, SAIL_D, SAIL_L = (232, 222, 196), (198, 186, 158), (246, 240, 222)
PATCH = (196, 170, 120)
GOLD, GOLD_D = (230, 184, 56), (170, 122, 30)
LAMP = (255, 214, 120)            # lit in the game (Sculpted.cs lists this colour)
GLASS_D = (60, 52, 40)
SKIN, SKIN_D = (214, 160, 118), (176, 124, 88)
SMOCK, SMOCK_D = (92, 112, 128), (66, 82, 96)
FISH, FISH_D = (196, 208, 214), (130, 146, 156)
NET = (150, 128, 90)
DARK = (30, 26, 24)
WICKER, WICKER_D = (186, 150, 92), (140, 108, 60)


# ---- the hull -------------------------------------------------------------------------------------------------


def setc(m, x, y, z, col):
    """Sets one voxel, leaving out any that fall off the grid."""
    X, Y, Z = m.shape
    if 0 <= x < X and 0 <= y < Y and 0 <= z < Z: m.c[x, y, z] = m.colour(col)

def hull(m, P, cx, zs, zb, w, keel, deck, rail, bow=0.62, stern_w=0.82, open_top=False, wale=True, tuck=0.45):
    """A planked hull along z from the stern (zs) to the bow (zb), `w` voxels from the middle (cx) at its widest; its
    keel at y `keel`, the deck's top at `deck - 1` (those aboard stand at y `deck`) and the bulwarks' rail at `rail`.
    The bow comes to a point over the last (1 - `bow`) of its length; the stern is cut square at `stern_w` of the
    width. Below the water line (SINK) it is tarred; a wale in the owner's colour runs under the rail. An open boat
    (`open_top`) is hollow down to its bottom boards."""
    L = zb - zs
    X, Y, Z = m.shape

    def half(z, y):
        u = (z + 0.5 - zs) / L
        if u < 0 or u > 1: return -1
        if u > bow: plan = math.sqrt(max(0.0, 1 - ((u - bow) / (1 - bow)) ** 2))
        elif u < 0.12: plan = stern_w + (1 - stern_w) * u / 0.12
        else: plan = 1.0
        # the sides tuck in towards the keel and flare out a little to the rail
        t = (y + 0.5 - keel) / max(1, rail - keel)
        sect = tuck + (1 - tuck) * min(1.0, t) ** 0.5
        # the keel rises to meet the stem at the bow
        if u > bow and y < keel + (u - bow) / (1 - bow) * (deck - keel) * 0.7: return -1
        return w * plan * sect

    for z in range(max(0, zs), min(Z, zb + 1)):
        for y in range(max(0, keel), min(Y, rail + 1)):
            h = half(z, y)
            if h <= 0: continue
            for x in range(max(0, int(cx - h - 1)), min(X, int(cx + h + 2))):
                d = abs(x + 0.5 - cx)
                if d > h: continue
                shell = d > h - 2.2 or half(z + 1, y) < d or half(z - 1, y) < d
                if y >= deck and not shell: continue                       # above the deck only the bulwarks
                if open_top and y >= keel + 3 and not shell: continue      # an open boat is hollow
                if shell:
                    if y < SINK_OF[id(m)] + 1: P.put(x, y, z, TAR, TAR_D)
                    elif y % 4 == 0: P.put(x, y, z, HULL_D)                # the seams between the strakes
                    else: P.put(x, y, z, HULL, HULL_D, HULL_L)
                else:
                    P.put(x, y, z, HULL_D)
    # the rail along the top of the bulwarks, and the wale in the owner's colour under it
    for z in range(max(0, zs), min(Z, zb + 1)):
        h = half(z, rail)
        if h <= 0: continue
        for x in range(int(cx - h - 1), int(cx + h + 2)):
            if 0 <= x < X and abs(x + 0.5 - cx) <= h and abs(x + 0.5 - cx) > h - 2.2:
                P.put(x, rail, z, BEAM_D)
                if wale:
                    for y in (rail - 3, rail - 4):
                        hy = half(z, y)
                        if hy > 0 and abs(x + 0.5 - cx) > hy - 2.2 and m.c[x, y, z]:
                            team(m, x, y, z, x, y, z, dark=y == rail - 4)
    return half


def decking(m, P, half, cx, zs, zb, y0, y1):
    """Deck planks from y0 to y1 inside the hull, running along z, a dark seam every fourth voxel across."""
    X, Y, Z = m.shape
    for z in range(max(0, zs), min(Z, zb + 1)):
        for y in range(y0, y1 + 1):
            h = half(z, y)
            if h <= 0: continue
            for x in range(int(cx - h), int(cx + h) + 1):
                if 0 <= x < X and abs(x + 0.5 - cx) <= h - 1.5:
                    P.put(x, y, z, DECK_D if (x - cx) % 4 == 0 else DECK, DECK_D, DECK_L)


# ---- masts, sails, rigging ------------------------------------------------------------------------------------

def mast(m, P, cx, z, y0, y1, r=1.6, rake=0.0, bands=()):
    """A round mast from y0 to y1, leaning back `rake` voxels per voxel up; iron bands at `bands`. Returns its top."""
    for y in range(y0, y1 + 1):
        zc = z - (y - y0) * rake
        for x in range(int(cx - r) - 1, int(cx + r) + 2):
            for zz in range(int(zc - r) - 1, int(zc + r) + 2):
                if (x + 0.5 - cx) ** 2 + (zz + 0.5 - zc) ** 2 <= r * r:
                    P.put(x, y, zz, IRON_D if y in bands else WOOD, None if y in bands else WOOD_D, WOOD_L)
    return (cx, y1, z - (y1 - y0) * rake)


def line(m, a, b, col=ROPE_D):
    """A rope from a to b, a voxel thick."""
    a, b = np.array(a, float), np.array(b, float)
    n = int(max(abs(b - a))) + 1
    X, Y, Z = m.shape
    for k in range(n + 1):
        p = a + (b - a) * k / max(1, n)
        x, y, z = (int(round(v)) for v in p)
        if 0 <= x < X and 0 <= y < Y and 0 <= z < Z and not m.c[x, y, z]:
            m.c[x, y, z] = m.colour(col)


def yard(m, P, cx, y, z, half_len):
    timber(m, P, int(cx - half_len), y, int(z) - 1, int(cx + half_len), y + 1, int(z), 0, WOOD, WOOD_D, WOOD_L)


def square_sail(m, P, cx, z, y0, y1, half_w, bulge, bands=(), badge=None, patches=()):
    """A square sail hung from a yard at y1 to one at y0, billowing forward (+z) by up to `bulge` in the middle, two
    voxels thick. Its cloth is sewn in panels; `bands` are rows (fractions down from the top) in the owner's colour,
    `badge` a disc of the owner's colour with a gold rim at its middle (radius in voxels)."""
    H = y1 - y0
    for x in range(int(cx - half_w), int(cx + half_w) + 1):
        fx = (x + 0.5 - cx) / half_w
        for y in range(y0, y1 + 1):
            fy = (y - y0) / max(1, H)
            off = bulge * (1 - fx * fx) * math.sin(math.pi * min(1, fy * 0.85 + 0.15))
            zz = int(round(z + 1 + off))
            down = 1 - fy
            col = SAIL
            if any(abs(down - b) < 0.055 for b in bands): col = TEAM
            elif (x - int(cx)) % 7 == 0: col = SAIL_D                          # the panels' seams
            if badge:
                d = math.hypot(x + 0.5 - cx, y + 0.5 - (y0 + H * 0.5))
                if d <= badge: col = TEAM if d < badge - 1.6 else GOLD
            for (px, py, pr) in patches:
                if abs(x - px) <= pr and abs(y - py) <= pr: col = PATCH
            for t in (0, 1):
                if col == TEAM: team(m, x, y, zz + t, x, y, zz + t, dark=t == 1)
                else: P.put(x, y, zz + t, col, SAIL_D if col == SAIL else None, SAIL_L if col == SAIL else None)


def fore_aft_sail(m, P, cx, z_luff, z_leech, y_foot, y_head_luff, y_head_leech, bulge, bands=(), rake=0.0):
    """A fore-and-aft sail in the plane x = cx: its luff on the mast at z_luff (raked back by `rake`), its leech at
    z_leech, its foot on the boom at y_foot and its head on the gaff from y_head_luff down to y_head_leech, bellied to
    one side by up to `bulge`."""
    lo, hi = min(z_luff, z_leech), max(z_luff, z_leech)
    for z in range(int(lo) - 2, int(hi) + 2):
        for y in range(y_foot, max(y_head_luff, y_head_leech) + 1):
            luff = z_luff - (y - y_foot) * rake
            t = (luff - z) / max(1, luff - z_leech)
            if t < 0 or t > 1: continue
            head = y_head_luff + (y_head_leech - y_head_luff) * t
            if y > head: continue
            fy = (y - y_foot) / max(1, head - y_foot)
            off = bulge * math.sin(math.pi * t) * math.sin(math.pi * min(1, 0.2 + fy * 0.8))
            x = int(round(cx + off))
            col = SAIL
            if any(abs(fy - b) < 0.06 for b in bands): col = TEAM
            elif int(z) % 7 == 0: col = SAIL_D
            if col == TEAM: team(m, x, y, z, x, y, z)
            else: P.put(x, y, z, col, SAIL_D, SAIL_L)


def jib(m, P, cx, top, foot_a, foot_b, bulge):
    """A triangular headsail between three points (in the plane x ~ cx), bellied out."""
    a, b, c = (np.array(p, float) for p in (top, foot_a, foot_b))
    ys = range(int(min(a[1], b[1], c[1])), int(max(a[1], b[1], c[1])) + 1)
    zs = range(int(min(a[2], b[2], c[2])) - 1, int(max(a[2], b[2], c[2])) + 2)
    for y in ys:
        for z in zs:
            p = np.array((0, y + 0.5, z + 0.5))
            # barycentric in (y, z)
            v0, v1, v2 = (b - a)[1:], (c - a)[1:], (p - a)[1:]
            d = v0[0] * v1[1] - v1[0] * v0[1]
            if abs(d) < 1e-6: continue
            s = (v2[0] * v1[1] - v1[0] * v2[1]) / d
            t = (v0[0] * v2[1] - v2[0] * v0[1]) / d
            if s < 0 or t < 0 or s + t > 1: continue
            x = int(round(cx + bulge * math.sin(math.pi * min(1, s + t)) * (1 - abs(s - t))))
            P.put(x, y, z, SAIL, SAIL_D, SAIL_L)


def pennant(m, x, y, z, length, back=True, h=3):
    """A long pennant in the owner's colour streaming aft (-z) from a masthead, waving."""
    for k in range(length):
        zz = z - k if back else z + k
        yy = y + int(round(1.5 * math.sin(k * 0.45)))
        hh = max(1, h - k * h // max(1, length))
        team(m, x, yy, zz, x, yy + hh - 1, zz, dark=k % 5 == 4)


def flag(m, x, y, z, w, h):
    """A flag on a staff at the stern: the owner's colour with a gold stripe, rippling aft."""
    for k in range(w):
        dz = z - k
        ripple = int(round(1.2 * math.sin(k * 0.55)))
        for j in range(h):
            yy = y - j + ripple
            if abs(j - h // 2) <= 0: setc(m, x, yy, dz, GOLD)
            else: team(m, x, yy, dz, x, yy, dz, dark=k % 6 == 5)


def lantern(m, x, y, z):
    """A ship's lantern: an iron cage round a lit glass, a ring on top."""
    m.box(x - 2, y, z - 2, x + 2, y, z + 2, IRON_D)
    m.box(x - 2, y + 5, z - 2, x + 2, y + 5, z + 2, IRON_D)
    for (dx, dz) in ((-2, -2), (2, -2), (-2, 2), (2, 2)):
        m.box(x + dx, y + 1, z + dz, x + dx, y + 4, z + dz, IRON)
    m.box(x - 1, y + 1, z - 1, x + 1, y + 4, z + 1, LAMP)
    m.box(x, y + 6, z, x, y + 7, z, IRON_D)


def crate(m, P, x0, y0, z0, x1, y1, z1):
    """A wooden crate: planked sides with dark edges and a lid."""
    timber(m, P, x0, y0, z0, x1, y1, z1, 0, WOOD, WOOD_D, WOOD_L, seams=4)
    for (a, b) in ((x0, z0), (x1, z0), (x0, z1), (x1, z1)):
        m.box(a, y0, b, a, y1, b, BEAM_D)
    m.box(x0, y1, z0, x1, y1, z0, BEAM_D); m.box(x0, y1, z1, x1, y1, z1, BEAM_D)


def sack(m, P, c, r):
    P.ellipsoid(c, (r, r * 0.8, r), (190, 160, 110), (150, 124, 80), (210, 184, 136))
    m.box(int(c[0]), int(c[1] + r * 0.8), int(c[2]), int(c[0]), int(c[1] + r * 0.8) + 1, int(c[2]), ROPE_D)


def shield_row(m, P, cx, half, y, zs, zb, every=9, r=3):
    """Round shields hung along both bulwarks, every other one in the owner's colour, an iron boss in each."""
    for z in range(zs, zb, every):
        h = half(z, y)
        if h <= 0: continue
        for side in (-1, 1):
            x = int(round(cx + side * (h + 0.5)))
            for dy in range(-r, r + 1):
                for dz in range(-r, r + 1):
                    if dy * dy + dz * dz > r * r + 1: continue
                    xx = x + side
                    if dy * dy + dz * dz <= 1: setc(m, xx, y + dy, z + dz, IRON_L)
                    elif dy * dy + dz * dz > (r - 1) ** 2: setc(m, xx, y + dy, z + dz, IRON_D)
                    elif (z // every) % 2 == 0: team(m, xx, y + dy, z + dz, xx, y + dy, z + dz)
                    else: P.put(xx, y + dy, z + dz, WOOD, WOOD_D, WOOD_L)


# ---- the ships -------------------------------------------------------------------------------------------------
# SINK: voxels under the water line; DECK: how high (voxels) the deck is over it (UnitModels.DeckHeight, at a
# sixteenth of a block: the old models' (deck + lift) x scale / 8 blocks).
SINK = {'ship': 12, 'fishing_boat': 7, 'schooner': 10, 'bombard_ship': 14, 'pirate_sloop': 9}
DECK_AT = {'ship': 10, 'fishing_boat': 5, 'schooner': 10, 'bombard_ship': 16, 'pirate_sloop': 10}
SINK_OF = {}


def start(name, X, Y, Z, seed):
    m = blank(X, Y, Z)
    SINK_OF[id(m)] = SINK[name]
    return m, Painter(m, seed=seed), SINK[name], SINK[name] + DECK_AT[name]


def ship():
    """The troop ship: a broad, deep hull (bow +z) with a raised sterncastle, a gilded figurehead and a bowsprit; two
    masts with billowing square sails banded and badged in the owner's colour, a crow's nest, shrouds and stays,
    pennants, an ensign and a lantern at the stern, and round shields along the bulwarks."""
    X, Y, Z = 64, 150, 190
    m, P, sink, deck = start('ship', X, Y, Z, 11)
    cx, zs, zb = X / 2, 18, 176
    half = hull(m, P, cx, zs, zb, 26, 0, deck, deck + 5)
    decking(m, P, half, cx, zs, zb, deck - 2, deck - 1)
    # the sterncastle: a raised deck over the stern with a rail, windows in its back
    hull(m, P, cx, zs, zs + 30, 24, deck, deck + 9, deck + 13, bow=0.95, wale=False, tuck=1.0)
    decking(m, P, lambda z, y: 22 if zs <= z <= zs + 28 else -1, cx, zs, zs + 28, deck + 7, deck + 8)
    for x in range(int(cx) - 14, int(cx) + 15, 7):
        m.box(x, deck + 3, zs - 1, x + 3, deck + 6, zs, GLASS_D)
        m.box(x + 1, deck + 4, zs - 1, x + 2, deck + 5, zs - 1, LAMP)
    # the rudder and the stern lantern
    timber(m, P, int(cx) - 1, 2, zs - 4, int(cx) + 1, deck + 4, zs - 1, 1, BEAM, BEAM_D, BEAM_L)
    m.box(int(cx), deck + 14, zs + 1, int(cx), deck + 22, zs + 1, IRON_D)
    lantern(m, int(cx), deck + 22, zs + 1)
    # the bow: stem, bowsprit and a gilded figurehead
    timber(m, P, int(cx) - 1, deck - 2, zb - 2, int(cx) + 1, deck + 8, zb + 1, 1, BEAM, BEAM_D)
    for k in range(30):
        y = deck + 6 + k // 3
        m.box(int(cx) - 1, y, zb + k - 8, int(cx), y + 1, zb + k - 8, WOOD_D)
    P.ellipsoid((cx, deck + 3, zb + 3), (2.5, 4, 3), GOLD, GOLD_D)
    P.ellipsoid((cx, deck + 9, zb + 4), (2, 2.4, 2.2), GOLD, GOLD_D)
    # masts, yards and sails (between the two rows of seats, which are 15 voxels either side)
    fore = mast(m, P, cx, 128, deck, deck + 112, r=2.2, bands=(deck + 34, deck + 70))
    main = mast(m, P, cx, 64, deck, deck + 122, r=2.4, bands=(deck + 34, deck + 76))
    for (z, top, sail_top, sail_bot, hw) in ((128, deck + 112, deck + 102, deck + 44, 32), (64, deck + 122, deck + 112, deck + 46, 36)):
        yard(m, P, cx, sail_top + 1, z + 3, hw + 2)
        yard(m, P, cx, sail_bot - 2, z + 3, hw + 4)
        square_sail(m, P, cx, z + 3, sail_bot, sail_top, hw, 9, bands=(0.12, 0.88), badge=13 if z == 64 else None)
    # the crow's nest on the main mast
    for y in (deck + 96, deck + 97):
        for x in range(int(cx) - 6, int(cx) + 7):
            for z in range(64 - 6, 64 + 7):
                d = math.hypot(x + 0.5 - cx, z + 0.5 - 64)
                if 4 < d <= 6.5: P.put(x, y + 3, z, BEAM, BEAM_D)
                if d <= 6.5: P.put(x, y, z, BEAM_D)
    # rigging: shrouds from each masthead to the bulwarks, stays fore and aft
    for (z, top) in ((128, fore), (64, main)):
        for dz in (-10, -3, 4):
            for side in (-1, 1):
                line(m, (cx, top[1] - 12, z), (cx + side * (half(z + dz, deck + 5) - 1), deck + 5, z + dz))
    line(m, (cx, fore[1] - 4, 128), (cx, deck + 15, zb + 20))
    line(m, (cx, main[1] - 4, 64), (cx, fore[1] - 8, 128))
    line(m, (cx, main[1] - 4, 64), (cx, deck + 14, zs + 4))
    pennant(m, int(cx), fore[1] + 1, 128, 26)
    pennant(m, int(cx), main[1] + 1, 64, 32)
    # the ensign on its staff at the stern
    m.box(int(cx), deck + 13, zs + 6, int(cx), deck + 40, zs + 6, WOOD_D)
    flag(m, int(cx), deck + 40, zs + 5, 18, 11)
    shield_row(m, P, cx, half, deck + 2, zs + 36, zb - 30)
    # coils of rope and a pair of barrels on deck, clear of the seats
    for z in (40, 150):
        P.ellipsoid((cx, deck + 3, z), (4, 3, 4), (150, 104, 60), (110, 74, 40))
        m.box(int(cx) - 4, deck + 1, z, int(cx) + 4, deck + 1, z, IRON_D)
    return m


def fishing_boat():
    """The fishing boat: a small open boat (bow +z) with one mast and a patched lugsail banded in the owner's colour,
    a fisherman in a sou'wester at the tiller, a net hung over the side with its floats, a basket of silver fish and
    a lantern on a pole at the stern."""
    X, Y, Z = 40, 110, 104
    m, P, sink, deck = start('fishing_boat', X, Y, Z, 23)
    cx, zs, zb = X / 2, 10, 94
    half = hull(m, P, cx, zs, zb, 15, 0, deck, deck + 4, bow=0.66, stern_w=0.7, open_top=True)
    decking(m, P, half, cx, zs, zb, 3, 4)                                   # bottom boards
    for z in (34, 62):                                                       # thwarts
        timber(m, P, int(cx - half(z, deck) + 1), deck + 1, z, int(cx + half(z, deck) - 1), deck + 1, z + 3, 0, BEAM, BEAM_D)
    top = mast(m, P, cx, 60, 3, deck + 84, r=1.4)
    yard(m, P, cx, deck + 78, 62, 20)
    yard(m, P, cx, deck + 26, 62, 22)
    square_sail(m, P, cx, 62, deck + 26, deck + 78, 20, 6, bands=(0.3,), patches=((cx - 9, deck + 60, 3), (cx + 7, deck + 38, 2)))
    line(m, (cx, top[1] - 2, 60), (cx, deck + 4, zb - 2))
    line(m, (cx, top[1] - 2, 60), (cx, deck + 4, zs + 2))
    pennant(m, int(cx), top[1] + 1, 60, 14, h=2)
    # the fisherman at the stern, sitting on the back thwart with the tiller
    fx, fz = cx, 22
    P.limb((fx - 3, deck + 2, fz + 6), (fx - 3, deck + 6, fz), 2, 2, (70, 64, 60), (50, 46, 42))
    P.limb((fx + 3, deck + 2, fz + 6), (fx + 3, deck + 6, fz), 2, 2, (70, 64, 60), (50, 46, 42))
    P.ellipsoid((fx, deck + 13, fz), (5, 8, 4), SMOCK, SMOCK_D)
    P.limb((fx + 4, deck + 17, fz), (fx + 6, deck + 9, fz - 6), 1.6, 1.4, SMOCK, SMOCK_D)
    P.ellipsoid((fx, deck + 24, fz), (3.4, 3.6, 3.4), SKIN, SKIN_D)
    P.ellipsoid((fx, deck + 27, fz - 1), (5, 2, 5.5), (226, 186, 52), (180, 146, 30))   # the yellow sou'wester
    m.box(int(fx) - 1, deck + 24, int(fz) + 3, int(fx), deck + 24, int(fz) + 3, DARK)
    timber(m, P, int(cx) - 1, 2, zs - 5, int(cx), deck + 6, zs - 1, 1, BEAM, BEAM_D)     # rudder
    line(m, (cx, deck + 8, zs - 2), (fx + 6, deck + 9, fz - 6), WOOD_D)                 # tiller
    # the basket of fish amidships
    for x in range(int(cx) - 5, int(cx) + 6):
        for z in range(44, 55):
            for y in range(5, 12):
                d = math.hypot(x + 0.5 - cx, z - 49.5)
                if d <= 5.5 and (d > 4.4 or y == 5): P.put(x, y, z, WICKER_D if (x + y + z) % 3 == 0 else WICKER)
                elif d <= 4.4 and y >= 10: P.put(x, y + (1 if _noise(x, z, 0, 3) > 0.6 else 0), z, FISH, FISH_D)
    # the net over the starboard side, cork floats along its top
    for z in range(30, 76):
        h = half(z, deck + 3)
        for y in range(1, deck + 5):
            x = int(round(cx + h + 1 + (deck + 5 - y) * 0.25))
            if (z + y) % 3 == 0 or (z - y) % 3 == 0: setc(m, x, y, z, NET)
        if z % 6 == 0: m.box(int(round(cx + h + 1)), deck + 5, z, int(round(cx + h + 2)), deck + 5, z, (200, 90, 40))
    # the lantern on a pole at the stern
    m.box(int(cx) - 8, deck, zs + 4, int(cx) - 8, deck + 22, zs + 4, WOOD_D)
    lantern(m, int(cx) - 8, deck + 22, zs + 4)
    return m


def schooner():
    """The schooner: a long, narrow, low hull (bow +z) with a sharp clipper bow and a long bowsprit; two raked masts
    with gaff sails and a jib, banded in the owner's colour; a deck crossbow on a swivel at the bow; its cargo of
    crates and sacks lashed under a tarpaulin in the owner's colour amidships, and a lantern at the stern."""
    X, Y, Z = 44, 145, 200
    m, P, sink, deck = start('schooner', X, Y, Z, 31)
    cx, zs, zb = X / 2, 16, 166
    half = hull(m, P, cx, zs, zb, 18, 0, deck, deck + 4, bow=0.55, stern_w=0.72)
    decking(m, P, half, cx, zs, zb, deck - 2, deck - 1)
    timber(m, P, int(cx) - 1, 2, zs - 4, int(cx), deck + 3, zs - 1, 1, BEAM, BEAM_D)   # rudder
    # the long bowsprit and jib boom
    for k in range(34):
        y = deck + 3 + k // 5
        m.box(int(cx) - 1, y, zb - 4 + k, int(cx), y, zb - 4 + k, WOOD_D)
    # masts, raked aft, with gaff sails
    rake = 0.09
    fore = mast(m, P, cx, 118, deck, deck + 108, r=1.6, rake=rake, bands=(deck + 46,))
    main = mast(m, P, cx, 60, deck, deck + 120, r=1.8, rake=rake, bands=(deck + 52,))
    for (z, top, length) in ((118, fore, 46), (60, main, 54)):
        boom_y = deck + 14
        line(m, (cx, boom_y, z - 1), (cx, boom_y, z - length), WOOD_D)
        line(m, (cx, boom_y + 1, z - 1), (cx, boom_y + 1, z - length), WOOD)
        head_luff = top[1] - 18
        head_leech = top[1] - 4
        line(m, (cx, head_luff, z - head_luff * rake + deck * rake - 1), (cx, head_leech + 6, z - length + 4), WOOD_D)  # the gaff
        fore_aft_sail(m, P, cx, z - 2, z - length + 2, boom_y + 2, head_luff - 1, head_leech + 4, 4, bands=(0.62,), rake=rake)
    jib(m, P, cx, (cx, fore[1] - 20, fore[2] + 2), (cx, deck + 6, 122), (cx, deck + 9, zb + 26), 3)
    line(m, (cx, fore[1] - 8, fore[2]), (cx, deck + 9, zb + 28))
    line(m, (cx, main[1] - 6, main[2]), (cx, fore[1] - 10, fore[2]))
    for (z, top) in ((118, fore), (60, main)):
        for side in (-1, 1):
            line(m, (cx, top[1] - 20, top[2]), (cx + side * (half(z - 6, deck + 4) - 1), deck + 4, z - 6))
    pennant(m, int(cx), main[1] + 1, int(main[2]), 30)
    pennant(m, int(cx), fore[1] + 1, int(fore[2]), 22, h=2)
    # the deck crossbow on its swivel post at the bow
    bz = 148
    timber(m, P, int(cx) - 2, deck, bz - 2, int(cx) + 2, deck + 8, bz + 2, 1, BEAM, BEAM_D)
    timber(m, P, int(cx) - 2, deck + 9, bz - 10, int(cx) + 2, deck + 11, bz + 14, 2, WOOD, WOOD_D, WOOD_L)  # the stock
    for side in (-1, 1):                                                     # the bow arms, swept back
        for k in range(15):
            x = int(cx) + side * (2 + k)
            m.box(x, deck + 10, bz + 12 - (k * k) // 28, x, deck + 11, bz + 12 - (k * k) // 28, IRON)
        line(m, (cx + side * 16, deck + 11, bz + 4), (cx, deck + 12, bz - 6), (230, 220, 190))
    m.box(int(cx) - 1, deck + 12, bz - 4, int(cx), deck + 12, bz + 16, IRON_L)             # a bolt laid in
    rivets(m, [(int(cx) - 3, deck + 10, bz + 12), (int(cx) + 3, deck + 10, bz + 12)])
    # the cargo amidships between the masts, under a tarpaulin in the owner's colour
    crate(m, P, int(cx) - 7, deck, 78, int(cx) - 1, deck + 7, 88)
    crate(m, P, int(cx) + 1, deck, 80, int(cx) + 7, deck + 6, 90)
    crate(m, P, int(cx) - 5, deck + 8, 80, int(cx) + 3, deck + 13, 88)
    sack(m, P, (cx - 3, deck + 4, 97), 4)
    sack(m, P, (cx + 4, deck + 4, 99), 4)
    for z in range(76, 92):
        for x in range(int(cx) - 8, int(cx) + 9):
            for y in range(deck + 14, deck, -1):
                if m.c[x, y, z]:
                    if z < 86 or x < cx: team(m, x, y + 1, z, x, y + 1, z, dark=(x + z) % 5 == 0)
                    break
    line(m, (cx - 9, deck + 1, 84), (cx + 9, deck + 1, 84), ROPE_D)
    m.box(int(cx), deck + 4, zs + 2, int(cx), deck + 18, zs + 2, IRON_D)
    lantern(m, int(cx), deck + 18, zs + 2)
    return m


def bombard_ship():
    """The bombard ship: a broad, heavy hull (bow +z) bound in iron, a high sterncastle with lit windows, an iron-shod
    ram at the bow; one great mast with a square sail badged in the owner's colour; on the foredeck a great iron
    bombard banded with rings on its timber bed, a pile of stone shot beside it, and an ensign at the stern."""
    X, Y, Z = 104, 195, 270
    m, P, sink, deck = start('bombard_ship', X, Y, Z, 47)
    cx, zs, zb = X / 2, 22, 250
    half = hull(m, P, cx, zs, zb, 44, 0, deck, deck + 7, bow=0.7, stern_w=0.88, tuck=0.55)
    decking(m, P, half, cx, zs, zb, deck - 2, deck - 1)
    # iron bands round the hull every so often, riveted
    for z in range(zs + 20, zb - 30, 34):
        for y in range(sink, deck + 6):
            h = half(z, y)
            for side in (-1, 1):
                x = int(round(cx + side * (h - 0.6)))
                if 0 <= x < X and m.c[x, y, z]: m.c[x, y, z] = m.colour(IRON_D if y % 5 else IRON_L)
    # the ram at the bow
    for k in range(20):
        r = max(1, 6 - k // 4)
        m.box(int(cx) - r, sink - 2, zb - 8 + k, int(cx) + r, sink + 3, zb - 8 + k, IRON if k % 4 else IRON_L)
    # the sterncastle: two storeys over the stern, lit windows behind
    hull(m, P, cx, zs, zs + 56, 42, deck, deck + 18, deck + 24, bow=0.95, wale=False, tuck=1.0)
    decking(m, P, lambda z, y: 40 if zs <= z <= zs + 54 else -1, cx, zs, zs + 54, deck + 16, deck + 17)
    for x in range(int(cx) - 28, int(cx) + 29, 10):
        m.box(x, deck + 6, zs - 1, x + 5, deck + 12, zs, GLASS_D)
        m.box(x + 1, deck + 7, zs - 1, x + 4, deck + 11, zs - 1, LAMP)
    timber(m, P, int(cx) - 2, 2, zs - 6, int(cx) + 2, deck + 8, zs - 1, 1, BEAM, BEAM_D, BEAM_L)   # rudder
    for side in (-1, 1):                                                     # stern lanterns
        m.box(int(cx) + side * 30, deck + 25, zs + 2, int(cx) + side * 30, deck + 32, zs + 2, IRON_D)
        lantern(m, int(cx) + side * 30, deck + 32, zs + 2)
    # the mast, yards and the great sail (just aft of the middle, clear of the bombard)
    top = mast(m, P, cx, 112, deck, deck + 150, r=3.4, bands=(deck + 46, deck + 90, deck + 124))
    yard(m, P, cx, deck + 138, 116, 56)
    yard(m, P, cx, deck + 62, 116, 60)
    square_sail(m, P, cx, 116, deck + 64, deck + 137, 54, 12, bands=(0.1, 0.9), badge=20)
    for dz in (-16, -6, 6):
        for side in (-1, 1):
            line(m, (cx, top[1] - 20, 112), (cx + side * (half(112 + dz, deck + 7) - 1), deck + 7, 112 + dz))
    line(m, (cx, top[1] - 8, 112), (cx, deck + 10, zb - 4))
    line(m, (cx, top[1] - 8, 112), (cx, deck + 26, zs + 8))
    pennant(m, int(cx), top[1] + 1, 112, 44, h=4)
    m.box(int(cx), deck + 24, zs + 10, int(cx), deck + 64, zs + 10, WOOD_D)
    flag(m, int(cx), deck + 64, zs + 9, 28, 17)
    # the bombard on its bed on the foredeck, its mouth over the bow
    bx, by, bz0, bz1 = cx, deck + 14, 160, 232
    timber(m, P, int(bx) - 14, deck, bz0 - 4, int(bx) + 14, deck + 5, bz1 - 26, 2, BEAM, BEAM_D, BEAM_L)
    for z in range(bz0, bz1 + 1):
        r = 9.5 if z < bz0 + 14 else 7.5 + (1.2 if (z - bz0) % 12 < 3 else 0)
        for x in range(int(bx - r) - 1, int(bx + r) + 2):
            for y in range(int(by - r) - 1, int(by + r) + 2):
                d = math.hypot(x + 0.5 - bx, y + 0.5 - by)
                if d > r: continue
                if z > bz1 - 3 and d < 4.5: setc(m, x, y, z, DARK); continue  # its mouth
                ring = (z - bz0) % 12 < 3
                P.put(x, y, z, IRON_L if ring else IRON, IRON_D, IRON_L)
    P.ellipsoid((bx, by, bz0 - 1), (6, 6, 4), IRON_D, IRON)                  # the breech's knob
    for (dx, dz) in ((-12, bz0 + 4), (12, bz0 + 4), (-12, bz1 - 34), (12, bz1 - 34)):
        rivets(m, [(int(bx) + dx, deck + 6, dz)])
    # stone shot piled beside it
    for k, (dx, dy, dz) in enumerate(((-24, 0, 176), (-16, 0, 176), (-20, 0, 184), (-20, 7, 180), (24, 0, 176), (16, 0, 176))):
        stone(m, P, (cx + dx, deck + 4 + dy, dz), 4.2, seed=k)
    shield_row(m, P, cx, half, deck + 3, zs + 60, zb - 50, every=12, r=4)
    return m


# The pirates' sloop (a cove's ship, never anyone's colour until it is taken): a tarred black hull with a red wale, one
# tall raked mast under a black gaff sail with a bone-white skull on it, a black jib, a black flag at the masthead, a
# swivel gun on the bow, kegs and a sea chest on deck and a lantern at the stern.
PIR_SAIL, PIR_SAIL_D, PIR_SAIL_L = (44, 40, 42), (26, 24, 26), (64, 58, 60)
PIR_HULL, PIR_HULL_D, PIR_HULL_L = (62, 48, 40), (40, 30, 26), (84, 66, 54)
BONE_W, BONE_WD = (230, 222, 198), (196, 186, 160)
PIR_RED, PIR_RED_D = (168, 30, 32), (120, 18, 22)
SKULL = ("..XXXXX..",
         ".XXXXXXX.",
         "XXXXXXXXX",
         "XX..X..XX",
         "XX..X..XX",
         "XXXXXXXXX",
         ".XXX.XXX.",
         "..X.X.X..",
         "..XXXXX..")


def pirate_sloop():
    global SAIL, SAIL_D, SAIL_L, HULL, HULL_D, HULL_L
    saved = (SAIL, SAIL_D, SAIL_L, HULL, HULL_D, HULL_L)
    SAIL, SAIL_D, SAIL_L, HULL, HULL_D, HULL_L = PIR_SAIL, PIR_SAIL_D, PIR_SAIL_L, PIR_HULL, PIR_HULL_D, PIR_HULL_L
    try:
        X, Y, Z = 40, 160, 184
        m, P, sink, deck = start('pirate_sloop', X, Y, Z, 47)
        cx, zs, zb = X / 2, 14, 150
        half = hull(m, P, cx, zs, zb, 16, 0, deck, deck + 4, bow=0.58, stern_w=0.74)
        decking(m, P, half, cx, zs, zb, deck - 2, deck - 1)
        # a red wale along both sides under the rail
        for z in range(zs, zb + 1):
            h = half(z, deck + 2)
            if h <= 0: continue
            for side in (-1, 1):
                x = int(round(cx + side * (h - 0.5)))
                setc(m, x, deck + 2, z, PIR_RED if z % 9 else PIR_RED_D)
        timber(m, P, int(cx) - 1, 2, zs - 4, int(cx), deck + 3, zs - 1, 1, BEAM, BEAM_D)   # rudder
        for k in range(30):                                                                  # bowsprit
            y = deck + 3 + k // 5
            m.box(int(cx) - 1, y, zb - 4 + k, int(cx), y, zb - 4 + k, WOOD_D)
        rake = 0.08
        top = mast(m, P, cx, 92, deck, deck + 116, r=1.8, rake=rake, bands=(deck + 50,))
        boom_y = deck + 14
        length = 70
        line(m, (cx, boom_y, 91), (cx, boom_y, 92 - length), WOOD_D)
        line(m, (cx, boom_y + 1, 91), (cx, boom_y + 1, 92 - length), WOOD)
        head_luff, head_leech = top[1] - 16, top[1] - 6
        line(m, (cx, head_luff, 92 - head_luff * rake + deck * rake - 1), (cx, head_leech + 6, 92 - length + 4), WOOD_D)
        fore_aft_sail(m, P, cx, 90, 92 - length + 2, boom_y + 2, head_luff - 1, head_leech + 4, 5, rake=rake)
        # the skull on the sail, both sides (the sail is one voxel thick): 3 voxels to a square of the pattern
        sy, sz = boom_y + 44, 66
        for r, row in enumerate(SKULL):
            for c, ch in enumerate(row):
                for dy in range(3):
                    for dz in range(3):
                        y, z = sy + (len(SKULL) - 1 - r) * 3 + dy, sz - 13 + c * 3 + dz
                        for x in range(int(cx) - 6, int(cx) + 7):
                            if 0 <= z < Z and m.c[x, y, z]:
                                if ch == 'X': m.c[x, y, z] = m.colour(BONE_W if (dy + dz) % 3 else BONE_WD)
                                break
        # crossed bones under it
        for k in range(-12, 13):
            for (y, z) in ((sy - 6 + k // 3, sz + k), (sy - 6 - k // 3, sz + k)):
                for x in range(int(cx) - 6, int(cx) + 7):
                    if m.c[x, y, z]:
                        m.c[x, y, z] = m.colour(BONE_W)
                        break
        jib(m, P, cx, (cx, top[1] - 22, top[2] + 2), (cx, deck + 6, 98), (cx, deck + 9, zb + 22), 3)
        line(m, (cx, top[1] - 8, top[2]), (cx, deck + 9, zb + 24))
        for side in (-1, 1):
            line(m, (cx, top[1] - 20, top[2]), (cx + side * (half(84, deck + 4) - 1), deck + 4, 84))
        # the black flag at the masthead, a small skull on it, rippling aft
        fx, fy, fz = int(cx), int(top[1]) + 2, int(top[2])
        m.box(fx, fy - 2, fz, fx, fy + 14, fz, WOOD_D)
        for k in range(18):
            ripple = int(round(1.2 * math.sin(k * 0.55)))
            for j in range(12):
                y = fy + 13 - j + ripple
                skull = 5 <= k <= 11 and 3 <= j <= 9 and SKULL[min(8, (j - 3) * 9 // 7)][min(8, (k - 5) * 9 // 7)] == 'X'
                setc(m, fx, y, fz - 1 - k, BONE_W if skull else (PIR_SAIL_D if k % 6 == 5 else PIR_SAIL))
        pennant(m, fx, fy + 15, fz, 14, h=2)                      # a streamer in the holder's colour
        # the swivel gun on its post at the bow
        gz = 134
        timber(m, P, int(cx) - 2, deck, gz - 2, int(cx) + 2, deck + 7, gz + 2, 1, BEAM, BEAM_D)
        for k in range(18):
            r = 2.2 if k < 4 else 1.6
            for x in range(int(cx) - 3, int(cx) + 4):
                for y in range(deck + 7, deck + 13):
                    if (x + 0.5 - cx) ** 2 + (y + 0.5 - (deck + 10)) ** 2 <= r * r:
                        setc(m, x, y, gz - 4 + k, IRON_D if k in (3, 17) else IRON)
        setc(m, int(cx), deck + 10, gz + 14, DARK)
        # kegs and a sea chest on deck
        for (kx, kz) in ((-7, 52), (6, 48), (-6, 112)):
            for y in range(deck, deck + 9):
                for x in range(int(cx) + kx - 3, int(cx) + kx + 4):
                    for z in range(kz - 3, kz + 4):
                        bulge = 3.2 + 0.6 * math.sin(math.pi * (y - deck) / 8)
                        if (x + 0.5 - cx - kx) ** 2 + (z + 0.5 - kz) ** 2 <= bulge * bulge:
                            P.put(x, y, z, IRON_D if y in (deck + 1, deck + 7) else WOOD, WOOD_D, WOOD_L)
        timber(m, P, int(cx) - 5, deck, 26, int(cx) + 5, deck + 6, 34, 0, PIR_RED_D, BEAM_D, PIR_RED, seams=4)
        m.box(int(cx) - 5, deck + 6, 26, int(cx) + 5, deck + 7, 34, BEAM_D)
        m.box(int(cx) - 1, deck + 3, 25, int(cx), deck + 4, 25, GOLD)
        m.box(int(cx), deck + 4, zs + 2, int(cx), deck + 18, zs + 2, IRON_D)
        lantern(m, int(cx), deck + 18, zs + 2)
        return m
    finally:
        SAIL, SAIL_D, SAIL_L, HULL, HULL_D, HULL_L = saved


SHIPS = {'ship': ship, 'fishing_boat': fishing_boat, 'schooner': schooner, 'bombard_ship': bombard_ship, 'pirate_sloop': pirate_sloop}


def preview():
    kb.sheet([(n, f()) for n, f in SHIPS.items()], '/tmp/ships.png', sides=('front', 'left', 'back'), scale=2)


if __name__ == '__main__':
    preview()
