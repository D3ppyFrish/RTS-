"""The city-states' troops restyled (issue #303), kitbashed from Sawyer's Meshy models (see build.py).

Goblins, ogres and the troll are Sawyer's Settlers put through orcs.py's `orcify` and reshaped: the goblins small,
yellow-green and long-eared with glowing yellow eyes; the ogres half again a person's height, twice as broad and
sallow, pot-bellied; the troll as tall, lean and grey-green with a long drooping nose and a mossy stone back. The
kobolds are reptilians.py's lizards made small, rust-scaled, with little bone horns and yellow eyes. The merfolk are
Settlers cut at the waist with a scaled fish tail coiled under them, sea-green skin and fins on the head. The
centaurs are Sawyer's horse rider grown into one beast: the horse's neck and head gone, the rider's upper body rising
from its chest. Props and colours follow the old blocky models. Run through build.py.

The low-poly goblins, ogres, kobolds, troll and merfolk the game draws are no longer made from these voxels:
reshape.py makes them from the rigged Meshy Orcs, Reptilians and Elves, so they have bones. Nor are the centaurs:
centaurs.py puts them together from the deer and the Elves' worker.
"""
import os
import sys
sys.dont_write_bytecode = True
import colorsys
import numpy as np
import kb
from orcs import orcify, face, mask, scaled, trim, Face, skin, parts, ORC_EYE, BONE, BONE_D
from mounts import Painter

M = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models') + os.sep

GOB, GOB_D = (132, 170, 64), (100, 134, 46)
GOB_EYE = (255, 220, 40)                   # lit in the game (the kobolds' too)
OGRE, OGRE_D = (186, 172, 112), (150, 136, 84)
OGRE_EYE = (60, 40, 30)
TROLL, TROLL_D, TROLL_L = (122, 140, 112), (90, 106, 84), (148, 164, 134)
TROLL_EYE = (255, 236, 150)                # small pale eyes, lit in the game
KOBOLD, KOBOLD_D, KOBOLD_L = (176, 84, 44), (128, 58, 30), (206, 116, 64)
MER, MER_D = (150, 206, 190), (112, 170, 156)
MER_SCALE, MER_SCALE_D, MER_SCALE_L = (54, 140, 150), (36, 100, 116), (90, 182, 182)
FIN, FIN_D = (110, 200, 210), (70, 150, 170)
WEED, WEED_D = (46, 92, 70), (30, 66, 50)
SHELL, SHELL_D, SHELL_P = (236, 222, 196), (196, 176, 146), (240, 172, 172)
PEARL = (240, 240, 250)
RAG, RAG_D = (96, 70, 52), (70, 50, 38)
LEATHER, LEATHER_D = (110, 72, 40), (80, 52, 30)
HIDE, HIDE_D = (132, 96, 62), (98, 70, 44)
WOOD, WOOD_D = (120, 78, 40), (84, 52, 26)
IRON, IRON_D = (96, 100, 110), (66, 68, 76)
STEEL, STEEL_D = (170, 178, 190), (120, 126, 138)
ROCK, ROCK_D, ROCK_L = (130, 128, 122), (96, 94, 90), (160, 158, 150)
MOSS, MOSS_D = (96, 132, 56), (68, 100, 40)
DARK = (40, 34, 32)
FIRE, FIRE_L = (255, 130, 30), (255, 220, 90)
CRYSTAL = (150, 110, 255)                  # the digger's crystal, lit in the game
CANDLE = (255, 236, 150)                   # the digger's candle, lit in the game

red = lambda h, s, v: (h < 0.03 or h > 0.95) and s > 0.55 and v > 0.4
pale = lambda h, s, v: s < 0.2 and v > 0.7
grey_metal = lambda h, s, v: s < 0.2 and 0.3 < v < 0.8
wood = lambda h, s, v: 0.05 < h < 0.14 and s > 0.35 and 0.3 < v < 0.8
tunic_brown = lambda h, s, v: 0.04 < h < 0.13 and 0.2 < s < 0.65 and v > 0.35
orc_green = lambda h, s, v: 0.2 < h < 0.3 and s > 0.4


def top_of(m, f):
    return max(y for y in range(m.shape[1]) if m.c[f.x0:f.x1 + 1, y, :].any())


def cut_tool(m, x0, x1, ymin=6):
    """Take a carried tool out of the columns x0..x1 (all but the hand, now green or skin). Returns the hand's middle."""
    hand_sel = mask(m, lambda h, s, v: orc_green(h, s, v) or skin(h, s, v))
    hand_sel[:, :ymin] = False
    sel = np.zeros(m.shape, bool); sel[x0:x1 + 1] = True
    groups = parts(sel & hand_sel)
    keep = m.c.copy()
    m.c[sel] = 0
    if not groups: return None
    best = max(groups, key=len)                     # the biggest group is the hand; the rest goes with the tool
    for p in best: m.c[p] = keep[p]
    return tuple(int(round(v)) for v in np.mean(best, axis=0))


def tool_columns(m, f, side=-1):
    """The x range of what is held out to one side (side -1: the low x side, the right hand)."""
    X = m.shape[0]
    if side < 0:
        xs = [x for x in range(0, f.x0 - 2) if m.c[x].any()]
    else:
        xs = [x for x in range(f.x1 + 3, X) if m.c[x].any()]
    return (min(xs), max(xs)) if xs else None


def clear_above(m, f, pad=3):
    """Take away what is left of a held tool above the head's top, outside the head's columns."""
    t = top_of(m, f)
    sel = np.zeros(m.shape, bool)
    sel[:f.x0 - pad, t - 2:] = True
    sel[f.x1 + pad + 1:, t - 2:] = True
    m.c[sel] = 0


def bandana(m, f, col, dark):
    """A cloth tied over the top of the head, its knot hanging behind."""
    t = top_of(m, f)
    P = Painter(m, seed=6)
    for y in (t - 2, t - 1, t):
        layer = m.c[:, y, :] != 0
        layer[:f.x0 - 1] = False; layer[f.x1 + 2:] = False
        for x, z in zip(*np.nonzero(layer)):
            P.put(x, y, z, col, dark)
    kb.ring(m, t - 1, t - 1, col, ref_y=t - 1, xr=(f.x0 - 1, f.x1 + 1))
    zs = np.nonzero(m.c[f.cx, t - 1, :])[0]
    if len(zs):
        zb = zs.min()
        for i in range(4):
            P.put(f.cx, t - 2 - i, zb - 1 - i // 2, col, dark)
            P.put(f.cx + 1, t - 2 - i, zb - 1 - i // 2, dark)


def ears(m, f, col, dark, length=7, rise=0.5):
    """Long pointed ears from the sides of the head, out sideways and a little up."""
    P = Painter(m, seed=41)
    for sd in (-1, 1):
        xe = f.x1 if sd > 0 else f.x0
        col_z = [z for z in range(m.shape[2]) if m.c[xe, f.ey, z]]
        if not col_z: continue
        zc = (min(col_z) + max(col_z)) // 2
        for i in range(length):
            x = xe + sd * (1 + i)
            y = f.ey - 1 + int(i * rise)
            h = 3 if i < 2 else 2 if i < length - 2 else 1
            for k in range(h):
                P.put(x, y + k, zc, col, dark)
                if i < length - 3: P.put(x, y + k, zc - 1, dark)


def eyes_to(m, rgb, frm=ORC_EYE):
    if tuple(frm) in m.pal:
        m.pal[m.pal.index(tuple(frm))] = tuple(rgb)


# ---- goblins ----------------------------------------------------------------------------------------------

def goblinify(path, dress=None):
    """One of Sawyer's people made a goblin: yellow-green skin, glowing yellow eyes, little fangs and long ears
    sticking out sideways, then a head shorter than a person and a little slighter."""
    def d(m, f):
        m.recolour(orc_green, GOB)
        ears(m, f, GOB, GOB_D, length=8, rise=0.4)
        P = Painter(m, seed=5)
        # a long pointed nose
        z = kb.front_z(m, f.ey - 1, f.cx - 1, f.cx + 1)
        if z is not None:
            P.put(f.cx, f.ey - 1, z + 1, GOB, GOB_D); P.put(f.cx, f.ey - 1, z + 2, GOB_D)
            P.put(f.cx, f.ey - 2, z + 1, GOB_D)
        if dress: dress(m, f)
    m = orcify(path, d, sx=0.9, sy=0.78, sz=0.9, ears=False)
    eyes_to(m, GOB_EYE)
    return m


def goblin_cutthroat():
    """Sawyer's militia as a goblin cutthroat: a dark bandana where the hat was, ragged brown clothes, the pitchfork gone
    for a long knife and a short one in the other hand."""
    def dress(m, f):
        hat = mask(m, grey_metal); hat[:, :f.y0 - 1] = False
        m.c[hat] = 0
        bandana(m, f, DARK, (64, 54, 50))
        m.recolour(pale, (150, 118, 84), box=(0, 0, 0, 99, f.y0, 99))
        m.recolour(tunic_brown, RAG, box=(0, 0, 0, 99, f.y0 - 1, 99))
        cols = tool_columns(m, f, -1)
        if cols:
            hand = cut_tool(m, *cols)
            clear_above(m, f)
            if hand:
                hx, hy, hz = hand
                m.box(hx, hy - 1, hz, hx, hy + 1, hz, DARK)                       # the grip
                m.box(hx, hy + 2, hz, hx, hy + 2, hz + 1, IRON_D)                  # the guard
                for i in range(9):                                                # a long curved knife
                    m.box(hx, hy + 3 + i, hz + (i // 4), hx, hy + 3 + i, hz + (i // 4), STEEL if i < 8 else STEEL_D, shade=0.05)
        # a short knife at the other hand, point down
        cols = tool_columns(m, f, 1)
        xl = (f.x1 + 4) if not cols else cols[0]
        sk = mask(m, orc_green); sk[:xl - 1] = False; sk[:, :8] = False; sk[:, f.y0 - 8:] = False
        hp = np.argwhere(sk)
        if len(hp):
            hx, hy, hz = (int(round(v)) for v in hp.mean(axis=0))
            m.box(hx, hy - 6, hz + 1, hx, hy - 1, hz + 1, STEEL, shade=0.05)
    return goblinify('militia.vox.gz', dress)


def goblin_slinger():
    """Sawyer's archer as a goblin slinger: the bow gone for a leather sling with a stone in its pouch, a leather cap
    and a bag of stones at the hip."""
    def dress(m, f):
        m.recolour(lambda h, s, v: 0.08 < h < 0.18 and s > 0.5 and v > 0.55, LEATHER, box=(0, 0, 0, 99, f.y0, 99))
        cols = tool_columns(m, f, 1)
        hand = cut_tool(m, *cols) if cols else None
        cols = tool_columns(m, f, -1)
        if cols: cut_tool(m, *cols)
        bow = mask(m, lambda h, s, v: 0.08 < h < 0.18 and s > 0.45); bow[:, :f.y1 + 2] = False
        m.c[bow] = 0                                   # what shows of the bow over the head
        # a leather cap over the hair
        t = top_of(m, f)
        kb.ring(m, t - 2, t - 1, LEATHER, ref_y=t - 2, xr=(f.x0 - 2, f.x1 + 2))
        m.box(f.x0 + 1, t + 1, f.zf - 12, f.x1 - 1, t + 1, f.zf - 2, LEATHER_D, only_empty=True, shade=0.06)
        if hand:
            hx, hy, hz = hand
            # the sling hanging from the fist, a stone in its pouch
            for i in range(1, 9):
                m.box(hx, hy - i, hz + (1 if i > 4 else 0), hx, hy - i, hz + (1 if i > 4 else 0), LEATHER_D)
            m.ball(hx, hy - 10, hz + 1, 1.6, LEATHER)
            m.ball(hx, hy - 9, hz + 1, 1.2, ROCK)
        # a bag of stones at the hip
        zf = kb.front_z(m, 20, f.cx - 6, f.cx + 6)
        if zf is not None:
            m.ball(f.cx - 5, 19, zf + 1, 2.6, LEATHER, only_empty=True, shade=0.08)
            m.box(f.cx - 6, 21, zf + 1, f.cx - 4, 22, zf + 2, ROCK, shade=0.1)
    return goblinify('archer.vox.gz', dress)


def goblin_bomber():
    """Sawyer's demolisher as a goblin keg bomber: the red cap leather, the keg on the back with its fuse lit."""
    def dress(m, f):
        m.recolour(red, LEATHER, box=(0, f.ey, 0, 99, 99, 99))
        m.recolour(lambda h, s, v: s < 0.15 and v > 0.55, (150, 118, 84), box=(0, 0, 0, 99, f.y0, 99))
        zb = kb.back_z(m, f.y0 - 6, 0, m.shape[0] - 1)
        if zb is not None:
            ys = [y for y in range(m.shape[1]) if m.c[f.cx, y, zb:zb + 3].any()]
            P = Painter(m, seed=8)
            t = max(y for y in range(m.shape[1]) if m.c[:, y, zb:zb + 4].any())
            m.box(f.cx, t + 1, zb + 2, f.cx, t + 4, zb + 2, DARK)
            m.box(f.cx, t + 5, zb + 2, f.cx, t + 5, zb + 2, FIRE)
            m.box(f.cx, t + 6, zb + 2, f.cx, t + 6, zb + 2, FIRE_L)
    return goblinify('demolisher.vox.gz', dress)


# ---- ogres and the troll ------------------------------------------------------------------------------------

def ogrify(path, dress=None):
    """One of Sawyer's people made an ogre: sallow skin, small dark eyes under a heavy brow, tusks, a pot belly, then
    half again as tall and twice as broad."""
    def d(m, f):
        if dress: dress(m, f)
        m.recolour(orc_green, OGRE)
        P = Painter(m, seed=12)
        # the pot belly
        yb = f.y0 * 5 // 9
        zf = kb.front_z(m, yb, f.cx - 4, f.cx + 4)
        if zf is not None:
            xs_ = [x for x in range(f.cx - 4, f.cx + 5) if m.c[x, yb, zf]]
            col = m.pal[m.c[xs_[0], yb, zf] - 1]
            P.ellipsoid((f.cx + 0.5, yb, zf - 1), (6.5, 5.5, 3.5), col, only_empty=True)
    m = orcify(path, d, sx=1.75, sy=1.45, sz=1.55, ears=False)
    eyes_to(m, OGRE_EYE)
    return m


def ogre_brute():
    """Sawyer's militia as an ogre brute: bare-chested and sallow, a hide loincloth, the kettle hat gone for a tuft of
    black hair, the pitchfork gone for a tree-trunk club studded with nails."""
    def dress(m, f):
        hat = mask(m, grey_metal); hat[:, :f.y0 - 1] = False
        m.c[hat] = 0
        t = top_of(m, f)
        zs = np.nonzero(m.c[f.cx, t, :])[0]
        if len(zs):
            z = (zs.min() + zs.max()) // 2
            Painter(m, seed=4).ellipsoid((f.cx + 0.5, t + 1, z), (2.5, 1.6, 3.5), DARK, (60, 50, 44), only_empty=True)
        m.recolour(pale, OGRE_D, box=(0, 0, 0, 99, f.y0, 99))
        m.recolour(tunic_brown, HIDE_D, box=(0, 0, 0, 99, f.y0 - 1, 99))
        cols = tool_columns(m, f, -1)
        if cols:
            hand = cut_tool(m, *cols)
            clear_above(m, f)
            if hand:
                hx, hy, hz = hand
                P = Painter(m, seed=19)
                P.limb((hx, hy - 3, hz), (hx, hy + 6, hz + 1), 1.4, 1.8, WOOD, WOOD_D)
                P.limb((hx, hy + 6, hz + 1), (hx, hy + 17, hz + 3), 2.2, 3.2, WOOD, WOOD_D)
                for (dx, dy, dz) in ((3, 12, 2), (-3, 14, 3), (0, 17, 6), (2, 9, 3), (-2, 10, -1)):
                    P.put(hx + dx, hy + dy, hz + dz, IRON)
    return ogrify('militia.vox.gz', dress)


def ogre_hurler():
    """Sawyer's worker as an ogre hurler: a hide cap for the straw hat, hide clothes, the sack full of rocks and a
    boulder resting on the shoulder on the pick's haft."""
    def dress(m, f):
        hat = lambda h, s, v: 0.07 < h < 0.13 and 0.3 < s < 0.55 and v > 0.8
        sel = mask(m, hat); sel[:, :f.y0] = False
        Painter(m, seed=3).paint(sel, HIDE, HIDE_D)
        m.recolour(tunic_brown, HIDE_D, box=(0, 0, 0, 99, f.y0 - 1, 99))
        P = Painter(m, seed=21)
        head = mask(m, lambda h, s, v: s < 0.2 and v > 0.25); head[:, :f.y1 + 1] = False
        pts = np.argwhere(head)
        if len(pts):                                   # the pick's head goes: a boulder rests on the haft, on the shoulder
            m.c[head] = 0
            c = pts.mean(axis=0)
            P.ellipsoid((c[0] + 0.5, c[1] - 1, c[2] + 0.5), (6, 5.5, 6), ROCK, ROCK_D, ROCK_L)
        P = Painter(m, seed=21)
        sack = mask(m, lambda h, s, v: s < 0.3 and v > 0.85); sack[:, f.y1:] = False
        P.paint(sack, LEATHER, LEATHER_D)
        pts = np.argwhere(sack)
        if len(pts):
            top = pts[:, 1].max()
            for (x, y, z) in pts[pts[:, 1] >= top - 1][::9]:
                P.ellipsoid((x + 0.5, top + 1.5, z + 0.5), (2, 1.6, 2), ROCK, ROCK_D, ROCK_L, only_empty=True)
    return ogrify('worker.vox.gz', dress)


def troll():
    """Sawyer's spearman as a troll: grey-green skin, small pale eyes, a long drooping nose, the helm gone for a mossy
    tuft, the mail turned to stony plates on a mossy stone back, a hide kilt, no shield, and the spear's head gone for
    a great stone maul lashed on."""
    def dress(m, f):
        cols = tool_columns(m, f, 1)
        if cols: cut_tool(m, *cols)                                      # the shield goes
        P = Painter(m, seed=27)
        # the spear: its steel head goes for a stone maul
        cols = tool_columns(m, f, -1)
        if cols:
            x0, x1 = cols
            sel = np.zeros(m.shape, bool); sel[x0:x1 + 1] = True
            steel = sel & mask(m, lambda h, s, v: s < 0.25 and v > 0.4)
            pts = np.argwhere(steel)
            if len(pts):
                top = pts[:, 1].max()
                m.c[steel & (np.indices(m.shape)[1] > top - 12)] = 0
                xc, zc = int(pts[:, 0].mean()), int(pts[:, 2].mean())
                yt = pts[pts[:, 1] > top - 12][:, 1].min()
                for y in (yt - 1, yt):
                    kb.ring(m, y, y, HIDE_D, xr=(xc - 3, xc + 3))
                P.ellipsoid((xc + 0.5, yt + 3, zc + 0.5), (4.5, 4, 4.5), (131, 129, 123), (97, 95, 91), (161, 159, 151))
        helm = mask(m, lambda h, s, v: s < 0.25 and v > 0.3); helm[:, :f.y0 - 1] = False
        helm[:f.x0 - 3] = False
        m.c[helm] = 0
        m.recolour(lambda h, s, v: s < 0.25 and v > 0.3, ROCK)          # the mail and greaves: stony plates
        m.recolour(orc_green, TROLL)
        m.recolour(red, HIDE)
        m.recolour(lambda h, s, v: 0.3 < h < 0.48 and s > 0.2 and v < 0.9, HIDE_D)
        t = top_of(m, f)
        zs = np.nonzero(m.c[f.cx, t, :])[0]
        if len(zs):
            z = (zs.min() + zs.max()) // 2
            P.ellipsoid((f.cx + 0.5, t + 1, z - 1), (3, 1.8, 4), MOSS, MOSS_D, only_empty=True)
        # the nose
        z = kb.front_z(m, f.ey - 1, f.cx - 1, f.cx + 1)
        if z is not None:
            P.limb((f.cx + 0.5, f.ey - 0.5, z + 0.5), (f.cx + 0.5, f.ey - 4, z + 4), 1.6, 1.1, TROLL_D, TROLL)
        # a mossy stone back between the shoulders
        yb = f.y0 - 8
        zb = kb.back_z(m, yb, f.cx - 4, f.cx + 4)
        if zb is not None:
            P.ellipsoid((f.cx + 0.5, yb, zb + 1), (7, 6, 3.2), ROCK, ROCK_D, ROCK_L, only_empty=True)
            P.ellipsoid((f.cx - 2, yb + 3, zb - 1), (3, 2, 2), MOSS, MOSS_D, only_empty=True)
            P.ellipsoid((f.cx + 3, yb - 3, zb), (2.5, 1.5, 1.5), MOSS, MOSS_D, only_empty=True)
    m = orcify('spearman.vox.gz', dress, sx=1.3, sy=1.42, sz=1.35)
    eyes_to(m, TROLL_EYE)
    return m


# ---- kobolds ------------------------------------------------------------------------------------------------

def koboldify(path, dress=None, s=0.82):
    """One of reptilians.py's lizards made a kobold: rust scales, little bone horns and yellow eyes, small."""
    import reptilians as R
    def d(m, f):
        scaley = lambda h, s_, v: 0.28 < h < 0.5 and s_ > 0.2
        m.recolour(lambda h, s_, v: 0.03 < h < 0.1 and s_ > 0.6 and 0.3 < v < 0.85, BONE_D, box=(0, f.ey - 2, 0, 99, 99, 99))  # crest to bone spines
        m.recolour(scaley, KOBOLD)
        P = Painter(m, seed=44)
        t = top_of(m, f)
        for sd in (-1, 1):                                      # little bone horns, swept back
            x = f.cx + sd * 3
            zs = np.nonzero(m.c[x, t - 1, :])[0]
            if not len(zs): continue
            z = (zs.min() + zs.max()) // 2
            for i in range(5):
                P.put(x + sd * (i // 3), t + i // 2, z - i, BONE if i < 4 else BONE_D)
        if dress: dress(m, f)
    m = R.lizardify(path, d, sx=s, sy=s * 0.95, sz=s)
    eyes_to(m, GOB_EYE, R.LIZARD_EYE)
    return m


def kobold_digger():
    """Sawyer's tunneller as a kobold digger: rust scales, the helmet's lamp a lit candle, and a sack with a glowing
    crystal in it."""
    def dress(m, f):
        m.recolour(tunic_brown, LEATHER, box=(0, 0, 0, 99, f.y0 - 1, 99))
        t = top_of(m, f)
        zf = kb.front_z(m, t, f.x0, f.x1)
        if zf is not None:
            m.box(f.cx, t + 1, zf - 3, f.cx, t + 3, zf - 3, (240, 230, 200))
            m.box(f.cx, t + 4, zf - 3, f.cx, t + 5, zf - 3, CANDLE)
        zb = kb.back_z(m, f.y0 - 6, f.cx - 4, f.cx + 4)
        if zb is not None:
            P = Painter(m, seed=50)
            P.ellipsoid((f.cx + 0.5, f.y0 - 8, zb - 3), (5, 6, 3.5), LEATHER, LEATHER_D, only_empty=True)
            m.box(f.cx - 1, f.y0 - 4, zb - 4, f.cx + 1, f.y0 - 1, zb - 3, CRYSTAL).box(f.cx, f.y0, zb - 4, f.cx, f.y0 + 1, zb - 4, CRYSTAL)
    return koboldify('tunneller.vox.gz', dress, s=0.9)


def kobold_spear():
    """Sawyer's spearman as a kobold spear: rust scales, a leather vest and a hide shield, the long spear kept."""
    def dress(m, f):
        m.recolour(red, HIDE)
    return koboldify('spearman.vox.gz', dress)


# ---- merfolk ------------------------------------------------------------------------------------------------

hair_brown = lambda h, s, v: 0.03 < h < 0.12 and 0.3 < s < 0.8 and 0.12 < v < 0.55


def merify(path, dress=None, hip_at=0.36):
    """One of Sawyer's people made a merfolk: pale sea-green skin, weed-dark hair, fins for ears and a fin crest over
    the head, the legs gone below the hip for a thick scaled fish tail coiled under it to stand on, its fluke curled
    up behind."""
    m = kb.Model(M + path)
    (x0, x1, y0, y1, cx, zf), pts = face(m)
    X, Y, Z = m.shape
    hip = int(round(Y * hip_at))
    helm = mask(m, lambda h, s, v: s < 0.25 and v > 0.3); helm[:, :y0 - 1] = False; helm[:x0 - 4] = False; helm[x1 + 5:] = False
    m.c[helm] = 0
    m.recolour(hair_brown, WEED, box=(x0 - 4, y0 - 6, 0, x1 + 4, 99, 99))
    m.recolour(skin, MER)
    # the body's middle, at the hip
    body = np.argwhere(m.c[x0 - 4:x1 + 5, hip + 1:hip + 4, :]) + (x0 - 4, hip + 1, 0)
    zc = int(round(body[:, 2].mean())) if len(body) else zf - 6
    G = 22
    m.grow(nx0=4, nx1=4, ny1=6, nz0=G, nz1=4)
    x0, x1, cx, zf, zc = x0 + 4, x1 + 4, cx + 4, zf + G, zc + G
    m.c[:, :hip, :] = 0                                           # the legs go
    P = Painter(m, seed=53)
    f = Face(x0, x1, y0, y1, cx, zf, 0)
    # the eyes' row
    ey = y0 + (y1 - y0) * 3 // 5
    for y in range(y0 + 2, y1):
        if any(max(m.pal[m.c[x, y, zz] - 1]) < 90 for x in range(x0, x1 + 1) for zz in [kb.front_z(m, y, x, x)] if zz is not None and m.c[x, y, zz]):
            ey = y; break
    f.ey = ey
    cxf = cx + 0.5
    # the tail: down from the hips to the ground, coiling back under the body, then up behind to the fluke
    pts = [(cxf, hip + 3, zc), (cxf, hip - 6, zc + 2), (cxf, 5, zc + 1), (cxf, 3.5, zc - 8), (cxf, 6, zc - 15),
           (cxf, 12, zc - 19)]
    rs = [7.5, 7, 6, 4.6, 3.4, 2.2]
    for a, b, ra, rb in zip(pts, pts[1:], rs, rs[1:]):
        P.limb(a, b, ra, rb, MER_SCALE, MER_SCALE_D, MER_SCALE_L, only_empty=True)
    # its fluke: two fins fanned out from the tail's tip
    tx, ty, tz = pts[-1]
    for sd in (-1, 1):
        P.limb((tx, ty, tz), (tx + sd * 7, ty + 6, tz - 3), 2.2, 1.0, FIN, FIN_D)
        P.limb((tx, ty + 1, tz), (tx + sd * 4, ty + 7, tz - 2), 1.6, 0.8, FIN, FIN_D)
    # a pale scaled belly down the front of the tail, a dark fin ridge along its back
    xs, ys, zs = np.indices(m.shape)
    tail = (m.c > 0) & (ys < hip + 2)
    front = tail & (np.roll(m.c, -1, axis=2) == 0) & (abs(xs - cx) <= 3) & (zs > zc - 3)
    P.paint(front, (170, 214, 196), (140, 190, 176))
    for y in range(6, hip, 3):
        zs_ = np.nonzero(m.c[cx, y, :])[0]
        if len(zs_) and zs_.min() < zc: P.put(cx, y, zs_.min() - 1, FIN_D)
    # fins for ears and a fin crest from brow to nape
    ears(m, f, FIN, FIN_D, length=5, rise=0.8)
    t = top_of(m, f)
    zs_ = np.nonzero(m.c[cx, t, :])[0]
    if len(zs_):
        for z in range(zs_.min() - 2, zs_.max() - 1):
            h = 4 if zs_.min() + 2 < z < zs_.max() - 4 else 2
            for k in range(1, h + 1):
                P.put(cx, t + k, z, FIN if k < h else FIN_D)
    if dress: dress(m, f)
    return trim(m)


def merfolk_trident():
    """Sawyer's militia as a merfolk warrior: the pitchfork a trident of bright steel, the shirt a coat of sea-green
    scale, a shield of shell on the other arm."""
    def dress(m, f):
        m.recolour(pale, MER_SCALE_D, box=(0, 0, 0, 99, f.y0, 99))
        m.recolour(tunic_brown, (70, 60, 44), box=(0, 0, 0, 99, f.y0 - 1, 99))
        cols = tool_columns(m, f, -1)
        if cols:
            m.recolour(lambda h, s, v: s < 0.25 and v < 0.85, STEEL, box=(cols[0], f.y0, 0, cols[1], 99, 99))
        # a shell shield on the left arm
        X = m.shape[0]
        arm = np.argwhere(m.c[f.x1 + 3:, f.y0 - 16:f.y0 - 6, :]) + (f.x1 + 3, f.y0 - 16, 0)
        if len(arm):
            ax, ay, az = arm.mean(axis=0)
            P = Painter(m, seed=61)
            xa = arm[:, 0].max() + 2
            for y in range(int(ay) - 7, int(ay) + 8):
                for z in range(int(az) - 7, int(az) + 8):
                    d = ((y - ay) ** 2 + (z - az) ** 2) ** 0.5
                    if d > 7: continue
                    ridge = int(np.arctan2(y - ay, z - az) * 7 / np.pi) % 2
                    P.put(xa, y, z, SHELL if ridge else SHELL_D)
                    if d < 5: P.put(xa + 1, y, z, SHELL_P if d < 2 else SHELL)
    return merify('militia.vox.gz', dress)


def merfolk_harpooner():
    """Sawyer's spearman as a merfolk harpooner: the spear a barbed harpoon, the red tunic sea-green scale, the shield a
    shell, a coil of line at the hip and a string of pearls."""
    def dress(m, f):
        cols_r = tool_columns(m, f, 1)
        if cols_r:
            m.recolour(red, SHELL, box=(cols_r[0], 0, 0, 99, 99, 99))
            m.recolour(lambda h, s, v: s < 0.25, SHELL_D, box=(cols_r[0], 0, 0, 99, 99, 99))
        m.recolour(red, MER_SCALE_D)
        cols = tool_columns(m, f, -1)
        if cols:
            steel = mask(m, lambda h, s, v: s < 0.25 and v > 0.4)
            steel[:cols[0]] = False; steel[cols[1] + 1:] = False
            pts = np.argwhere(steel)
            if len(pts):
                top = pts[:, 1].max()
                pts = pts[pts[:, 1] > top - 8]
                xc, zc = int(round(pts[:, 0].mean())), int(round(pts[:, 2].mean()))
                for i, y in enumerate((top - 3, top - 6)):           # barbs swept back from the head
                    for sd in (-1, 1):
                        m.box(xc, y, zc + sd, xc, y, zc + sd * 2, STEEL)
                        m.box(xc, y - 1, zc + sd * 2, xc, y - 1, zc + sd * 2, STEEL_D)
        body = mask(m, lambda h, s, v: s < 0.25 and v > 0.3); body[:, f.y0 - 1:] = False
        if cols: body[:cols[1] + 1] = False
        if cols_r: body[cols_r[0]:] = False
        Painter(m, seed=72).paint(body, MER_SCALE, MER_SCALE_D, MER_SCALE_L)    # the mail: sea-green scale
        # a coil of line at the hip
        P = Painter(m, seed=71)
        zs = np.nonzero(m.c[f.x1 + 1, f.y0 - 18, :])[0]
        z = (zs.min() + zs.max()) // 2 if len(zs) else f.zf - 6
        for a in range(0, 360, 20):
            r = np.radians(a)
            P.put(f.x1 + 2, int(round(f.y0 - 20 + 3 * np.sin(r))), int(round(z + 3 * np.cos(r))), (196, 180, 140), (160, 144, 106))
        # a string of pearls round the neck
        zf = kb.front_z(m, f.y0 - 2, f.cx - 4, f.cx + 4)
        if zf is not None:
            for x in range(f.cx - 3, f.cx + 4, 2):
                P.put(x, f.y0 - 2 - (1 if abs(x - f.cx) < 2 else 0), zf + 1, PEARL)
    return merify('spearman.vox.gz', dress)


# ---- centaurs -----------------------------------------------------------------------------------------------

HORSE_COAT = lambda h, s, v: 0.04 < h < 0.1 and 0.42 < s < 0.58 and 0.6 < v < 0.75
tunic_blue = lambda h, s, v: 0.5 < h < 0.65 and s > 0.12 and 0.35 < v < 0.75
PALE_COAT, PALE_COAT_D = (214, 208, 196), (176, 170, 158)
SASH, SASH_D = (150, 40, 34), (110, 28, 24)
WAIST = 42          # in Sawyer's horse rider, the rider's belt
NECK_Z = 37         # and where the horse's neck rises


def centaurify(dress=None, coat=None, keep_helm=False):
    """Sawyer's horse rider grown into one beast: the horse's neck and head gone, the rider's legs, saddle and the
    rider's upper body lifted off and set down over the horse's chest, rising from it where the neck was. The rider's
    skin and coat recoloured so the two halves read as one."""
    m = kb.Model(M + 'rider.vox.gz')
    X, Y, Z = m.shape
    m.grow(ny1=4, nz1=8)
    X, Y, Z = m.shape
    xs, ys, zs = np.indices(m.shape)
    full = m.c > 0
    upper = full & (ys >= WAIST) & (zs < NECK_Z + 7)
    neck = full & (ys >= 37) & (zs >= NECK_Z) & ~upper
    top = m.c.copy(); top[~upper] = 0
    m.c[upper | neck] = 0
    # the rider's legs, the saddle's flaps and his boots on the flanks turn to the horse's coat
    lower = (m.c > 0) & (ys >= 18)
    legs = lower & ~mask(m, HORSE_COAT) & ~mask(m, lambda h, s, v: v < 0.3)
    coat_rgb = (171, 119, 86)
    Painter(m, seed=81).paint(legs & ~(abs(zs - 27) < 9) | legs & (ys < 30), coat_rgb, (150, 104, 74))
    grey = mask(m, lambda h, s, v: s < 0.25) & (ys < WAIST) & (ys >= 18)             # stirrups and the rider's boots
    Painter(m, seed=82).paint(grey & ~mask(m, lambda h, s, v: v < 0.3), coat_rgb, (150, 104, 74))
    # the upper body set down over the chest
    dz, dy = 13, -3
    for x, y, z in zip(*np.nonzero(top)):
        if 0 <= z + dz < Z and 0 <= y + dy < Y:
            m.c[x, y + dy, z + dz] = top[x, y, z]
    # where the two meet: the horse's chest swells up into the waist
    P = Painter(m, seed=83)
    cx = X // 2 + 0.5
    P.ellipsoid((cx, 37, NECK_Z + 6), (8, 6, 7), coat_rgb, (150, 104, 74), only_empty=True)
    if coat:
        m.recolour(HORSE_COAT, coat[0])
        m.recolour(lambda h, s, v: 0.04 < h < 0.11 and 0.4 < s < 0.6 and 0.45 < v < 0.6, coat[1])
    if not keep_helm:
        sk = mask(m, skin); sk[:, :55] = False
        hp = np.argwhere(sk)
        if len(hp):
            y0 = hp[:, 1].min()
            helm = mask(m, lambda h, s, v: s < 0.15 and v > 0.4); helm[:, :y0 - 1] = False
            hx = hp[:, 0]; helm[:hx.min() - 5] = False; helm[hx.max() + 6:] = False
            m.c[helm] = 0
    if dress: dress(m)
    return trim(m)


def _face_of(m):
    """The face (orcs.face) of the centaur's upper body."""
    return face(m)[0]


def _hair(m, f, col, dark, cap=True):
    """A mane of long hair over the head (cap) and down the back."""
    x0, x1, y0, y1, cx, zf = f
    P = Painter(m, seed=87)
    t = max(y for y in range(m.shape[1]) if m.c[x0:x1 + 1, y, :].any())
    zs = np.nonzero(m.c[cx, t - 1, :])[0]
    if not len(zs): return
    zb, zt = zs.min(), zs.max()
    if cap:
        P.ellipsoid((cx + 0.5, t, (zb + zt) / 2), ((x1 - x0) / 2 + 1.5, 2.2, (zt - zb) / 2 + 1), col, dark, only_empty=True)
    for i in range(16):
        y = t - 1 - i
        zs = np.nonzero(m.c[cx, y, :])[0]
        if not len(zs): continue
        for x in range(cx - 2, cx + 3):
            P.put(x, y, zs.min() - 1, col, dark, only_empty=True)


def centaur_archer():
    """A brown centaur, bare-armed, the rider's tunic a leather jerkin with a red sash, long dark hair down its back,
    the spear gone for a short horse bow and a quiver of arrows on its back."""
    def dress(m):
        f = _face_of(m)
        x0, x1, y0, y1, cx, zf = f
        m.recolour(tunic_blue, LEATHER, box=(0, y0 - 18, 0, 99, 99, 99))
        _hair(m, f, (58, 40, 30), (40, 28, 22))
        # the spear goes (but the hand)
        cols = [x for x in range(0, x0 - 3) if m.c[x, y0 - 4:, :].any()]
        hand = None
        if cols:
            hand = cut_tool(m, min(cols), max(cols), ymin=40)
        P = Painter(m, seed=89)
        if hand:
            hx, hy, hz = hand
            # a short recurved bow held upright in the fist
            for i in range(-11, 12):
                bend = int(round(2.5 * (1 - (i / 11) ** 2)))
                tip = 1 if abs(i) > 9 else 0
                P.put(hx, hy + i, hz + 2 + bend - tip, WOOD, WOOD_D)
            m.box(hx, hy - 9, hz + 1, hx, hy + 9, hz + 1, (230, 222, 200))     # the string
            m.box(hx, hy - 1, hz + 3, hx, hy + 1, hz + 4, LEATHER_D)            # the grip
        # the quiver on its back, fletched
        zb = kb.back_z(m, y0 - 10, x0, x1)
        if zb is not None:
            for y in range(y0 - 20, y0 - 2):
                for x in range(cx + 1, cx + 4):
                    for z in (zb - 1, zb - 2, zb - 3):
                        P.put(x + (y - y0) // 6, y, z, LEATHER, LEATHER_D, only_empty=True)
            for x in range(cx + 1, cx + 4):
                for z in (zb - 1, zb - 2, zb - 3):
                    P.put(x, y0 - 1, z, (236, 232, 220), (210, 204, 190), only_empty=True)
        # a red sash across the chest
        zf_ = kb.front_z(m, y0 - 8, x0, x1)
        for i in range(14):
            x = x0 - 3 + i
            y = y0 - 14 + i
            zs = np.nonzero(m.c[x, y, :])[0] if 0 <= x < m.shape[0] else []
            if len(zs): P.put(x, y, zs.max(), SASH, SASH_D)
    return centaurify(dress)


def centaur_lancer():
    """A pale grey centaur in a leather jerkin and an iron cap, a long lance in the fist and a hide shield on the other
    arm, long fair hair down its back."""
    def dress(m):
        f = _face_of(m)
        x0, x1, y0, y1, cx, zf = f
        m.recolour(tunic_blue, LEATHER_D, box=(0, y0 - 18, 0, 99, 99, 99))
        _hair(m, f, (214, 190, 130), (180, 156, 100), cap=False)
        # a hide shield on the left arm
        arm = np.argwhere(m.c[x1 + 4:, y0 - 16:y0 - 4, :]) + (x1 + 4, y0 - 16, 0)
        if len(arm):
            ax, ay, az = arm.mean(axis=0)
            xa = arm[:, 0].max() + 1
            P = Painter(m, seed=91)
            for y in range(int(ay) - 8, int(ay) + 7):
                for z in range(int(az) - 6, int(az) + 7):
                    d = ((y - ay) ** 2 + (z - az) ** 2) ** 0.5
                    if d > 7: continue
                    col = SASH if abs(y - ay) < 1.2 else (HIDE_D if d > 6 else HIDE)
                    P.put(xa, y, z, col, None)
                    if d < 6: P.put(xa + 1, y, z, HIDE, HIDE_D)
        # the spear: longer, a lance
        steel = mask(m, lambda h, s, v: s < 0.15 and v > 0.5); steel[:, :y1] = False
        steel[x0 - 2:] = False
        pts = np.argwhere(steel)
        if len(pts):
            yt = pts[:, 1].max()
            xc, zc = int(round(pts[:, 0].mean())), int(round(pts[:, 2].mean()))
            m.grow(ny1=12)
            for y in range(yt + 1, yt + 10):
                m.box(xc, y, zc, xc, y, zc, STEEL if y > yt + 4 else STEEL_D)
            m.box(xc, yt + 10, zc, xc, yt + 11, zc, STEEL)
    return centaurify(dress, coat=(PALE_COAT, PALE_COAT_D), keep_helm=True)


CITYSTATES = {
    'goblin_cutthroat': goblin_cutthroat, 'goblin_slinger': goblin_slinger, 'goblin_bomber': goblin_bomber,
    'ogre_brute': ogre_brute, 'ogre_hurler': ogre_hurler, 'troll': troll,
    'kobold_digger': kobold_digger, 'kobold_spear': kobold_spear,
    'merfolk_trident': merfolk_trident, 'merfolk_harpooner': merfolk_harpooner,
    'centaur_archer': centaur_archer, 'centaur_lancer': centaur_lancer,
}


def preview(names, out='/tmp/mz/citystates.png'):
    kb.sheet([(n, CITYSTATES[n]()) for n in names], out, sides=('front', 'left'), scale=3)


if __name__ == '__main__':
    preview(sys.argv[1:] or list(CITYSTATES))
