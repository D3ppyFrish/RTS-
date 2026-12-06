"""The Fey's restyled models (issue #303), kitbashed from Sawyer's Meshy models (see build.py).

Each fey is one of Sawyer's Settlers made a fey (`feyify`): slighter and smaller, the skin turned a pale green-white,
big glowing sea-green eyes (lit in the game), long pointed ears standing up and out, wild lilac hair and two pairs of
glassy dragonfly wings on the back. Then dressed in moss, leaf and petal colours. The wisp is a tiny sprite inside a
ball of witchfire motes (lit), and the wild huntsman's white stag is sculpted voxel by voxel at the Meshy models' scale
with mounts.py's Painter, the restyled fey lord astride it. Run through build.py.
"""
import os
import sys
sys.dont_write_bytecode = True
import math
import numpy as np
import kb
from orcs import face, mask, scaled, trim, Face, skin
from mounts import blank, Painter, _noise

M = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models') + os.sep

FEY_SKIN, FEY_SKIN_D = (210, 234, 216), (176, 204, 186)
HAIR, HAIR_D, HAIR_L = (206, 186, 240), (164, 140, 212), (232, 220, 252)
FEY_EYE = (140, 255, 216)          # lit in the game
WING, WING_D, WING_L, WING_T = (204, 240, 236), (132, 196, 196), (232, 252, 248), (214, 206, 246)
MOSS, MOSS_D, MOSS_L = (88, 128, 84), (62, 96, 62), (116, 152, 100)
LEAF, LEAF_D, LEAF_L = (92, 160, 70), (62, 118, 50), (140, 196, 92)
PETAL, PETAL_D, PETAL_L = (222, 156, 200), (182, 112, 164), (240, 218, 232)
LILAC, LILAC_D = (196, 178, 230), (150, 130, 196)
BARK, BARK_D = (112, 84, 58), (80, 58, 40)
THORN, THORN_D = (196, 210, 150), (150, 168, 100)
ANTLER, ANTLER_D = (204, 184, 146), (160, 138, 104)
CAP, CAP_D, SPOT = (196, 44, 40), (146, 28, 30), (244, 238, 224)
ACORN, ACORN_D = (150, 104, 56), (110, 74, 38)
GOLD, GOLD_D = (226, 190, 84), (170, 134, 50)
WISP, WISP_CORE = (216, 255, 178), (255, 255, 216)   # witchfire, lit in the game
DEW = (150, 236, 255)              # the healer's dewdrop, lit in the game
STAG, STAG_D, STAG_L = (232, 232, 222), (196, 196, 184), (248, 248, 240)
HOOF = (70, 62, 58)
NOSE = (60, 54, 54)
WOOD, WOOD_D = (120, 78, 40), (84, 52, 26)

purple = lambda h, s, v: 0.72 < h < 0.88 and s > 0.5
sky = lambda h, s, v: 0.5 < h < 0.6 and s > 0.35 and v > 0.7
pale = lambda h, s, v: s < 0.2 and v > 0.7
hair_brown = lambda h, s, v: 0.03 < h < 0.12 and 0.3 < s < 0.8 and 0.12 < v < 0.55
red = lambda h, s, v: (h < 0.03 or h > 0.95) and s > 0.55 and v > 0.4
grey_metal = lambda h, s, v: s < 0.2 and 0.3 < v < 0.8
wood = lambda h, s, v: 0.05 < h < 0.14 and s > 0.35 and 0.3 < v < 0.8


def feyify(path, dress=None, sx=0.84, sy=0.86, sz=0.84, pre=None, wings='open', beard=None):
    """One of Sawyer's people made a fey: pale green-white skin, big glowing eyes, long ears standing up and out,
    lilac hair, dragonfly wings on the back (wings: 'open', 'folded' or None), then smaller and slighter.
    beard: what the beard below the chin becomes (a colour), else it is left to `dress`."""
    m = kb.Model(M + path)
    (x0, x1, y0, y1, cx, zf), pts = face(m)
    front = {}
    for (x, y, z) in pts:
        front[(x, y)] = max(front.get((x, y), -1), z)
    eyes = []                                       # the dark voxels Meshy paints on the face front
    for x in range(x0, x1 + 1):
        for y in range(y0 + 2, y1 + 1):
            zs = np.nonzero(m.c[x, y, :])[0]
            if not len(zs) or zs.max() < zf - 2: continue
            z = zs.max()
            if max(m.pal[m.c[x, y, z] - 1]) < 102: eyes.append((x, y, z))
    if eyes:
        ey = max(set(e[1] for e in eyes), key=lambda yy: sum(1 for e in eyes if e[1] == yy))
    else:
        ey = y0 + (y1 - y0) * 3 // 5
    if pre: pre(m)
    # a fey is beardless: hair on the face below the eyes turns to skin, the rest of the hair lilac
    facebox = (x0 - 1, y0, zf - 3, x1 + 1, ey - 1, zf + 1)
    m.recolour(hair_brown, FEY_SKIN, box=facebox, keep_value=False)
    m.recolour(pale, FEY_SKIN, box=facebox, keep_value=False)
    if beard:
        m.recolour(lambda h, s, v: pale(h, s, v) or hair_brown(h, s, v), beard,
                   box=(x0 - 3, y0 - 30, zf - 4, x1 + 3, y0 - 1, zf + 3))
    m.recolour(hair_brown, HAIR, box=(x0 - 4, y0 - 4, 0, x1 + 4, 99, 99))
    m.recolour(skin, FEY_SKIN)
    G = 16                                          # room for the wings either side and behind
    m.grow(nx0=G, nx1=G, ny1=10, nz0=8, nz1=2)
    x0, x1, cx, zf = x0 + G, x1 + G, cx + G, zf + 8
    front = {(x + G, y): z + 8 for (x, y), z in front.items()}
    P = Painter(m, seed=29)
    # big glowing eyes, two voxels tall, where Meshy painted them (else either side of the nose); the face's other
    # dark voxels turn skin
    for (x, y, z) in eyes:
        if y != ey: m.c[x + G, y, z + 8] = m.colour(FEY_SKIN_D)
    spots = [(x + G, z + 8) for (x, y, z) in eyes if y == ey] or \
        [(cx + sd * k, front.get((cx + sd * k, ey), zf)) for sd in (-1, 1) for k in (1, 2)]
    for (x, z) in spots:
        m.c[x, ey, z] = m.colour(FEY_EYE)
        if m.c[x, ey + 1, z]: m.c[x, ey + 1, z] = m.colour(FEY_EYE)
    # long pointed ears from the sides of the head, sweeping out and up past any hat
    for sd in (-1, 1):
        xe = x1 if sd > 0 else x0
        col = [z for z in range(m.shape[2]) if m.c[xe, ey, z]]
        if not col: continue
        zc = (min(col) + max(col)) // 2
        for _ in range(5):
            if m.c[xe + sd, ey, zc - 1:zc + 2].any() or m.c[xe + sd, ey + 3, zc - 1:zc + 2].any(): xe += sd
            else: break
        for i in range(9):
            x = xe + sd * (1 + (i * 2) // 3)
            y = ey - 1 + i
            h = 3 if i < 3 else 2 if i < 7 else 1
            for k in range(h):
                P.put(x, y - k, zc - i // 4, FEY_SKIN, FEY_SKIN_D)
            if i < 4: P.put(x, y - h, zc - i // 4, FEY_SKIN_D)
    if wings:
        add_wings(m, Face(x0, x1, y0, y1, cx, zf, ey), folded=wings == 'folded')
    if dress:
        dress(m, Face(x0, x1, y0, y1, cx, zf, ey))
    scaled(m, sx, sy, sz)
    return trim(m)


def wing(m, root, angle, length, width, z, thick=2, seed=0):
    """One glassy dragonfly wing in the x-y plane at depth z (thick voxels deep, going back), from root along angle
    (degrees, 0 out along +x, 90 straight up): pale panes, a darker rim and veins, tinted lilac towards the tip."""
    rx, ry = root
    ca, sa = math.cos(math.radians(angle)), math.sin(math.radians(angle))
    P = Painter(m, seed=seed + 61)
    X, Y, Z = m.shape
    r = int(length + width + 2)
    for x in range(int(rx) - r, int(rx) + r + 1):
        for y in range(int(ry) - r, int(ry) + r + 1):
            if not (0 <= x < X and 0 <= y < Y): continue
            px, py = x + 0.5 - rx, y + 0.5 - ry
            t = px * ca + py * sa                               # along the wing
            d = -px * sa + py * ca                              # across it
            if t < 0 or t > length: continue
            # a long rounded blade, narrow at the root, widest two thirds out
            w = width * math.sin(math.pi * min(1, (t / length) ** 0.8)) ** 0.6
            if abs(d) > w: continue
            rim = abs(d) > w - 1.1 or t > length - 1.2
            vein = abs(d - w * 0.15) < 0.55 or (int(t) % 6 == 0 and t > 3)
            col = WING_D if rim or vein else (WING_T if t > length * 0.7 else WING_L if abs(d) < w * 0.5 else WING)
            for k in range(thick):
                if 0 <= z - k < Z and not m.c[x, y, z - k]:
                    m.c[x, y, z - k] = m.colour(col)


def add_wings(m, f, folded=False, scale=1.0):
    """Two pairs of dragonfly wings from between the shoulder blades, spread out and up (folded: laid down along the
    back)."""
    ysh = f.y0 - 9                                     # between the shoulder blades
    zb = kb.back_z(m, ysh, f.cx - 4, f.cx + 4)
    if zb is None: return
    z = zb - 1
    m.box(f.cx - 1, ysh - 2, z, f.cx + 1, ysh + 1, zb - 1, WING_D)        # where they grow from
    for sd in (-1, 1):
        mirror = lambda a: a if sd > 0 else 180 - a
        root = (f.cx + 0.5 + sd * 1.5, ysh + 0.5)
        if folded:
            wing(m, root, mirror(-70), 22 * scale, 3.5 * scale, z - 1, seed=sd)
            wing(m, (root[0], root[1] - 2), mirror(-84), 18 * scale, 3 * scale, z - 3, seed=sd + 4)
        else:
            wing(m, root, mirror(28), 24 * scale, 5.5 * scale, z - 1, seed=sd)
            wing(m, (root[0], root[1] - 2), mirror(-18), 18 * scale, 4.2 * scale, z - 3, seed=sd + 4)


def leaf_crown(m, f, y=None, col=LEAF, dark=LEAF_D, light=LEAF_L, points=10):
    """A crown of little leaves round the head at y (default: the top of the head)."""
    P = Painter(m, seed=37)
    if y is None:
        y = max(yy for yy in range(m.shape[1]) if m.c[f.x0:f.x1 + 1, yy, :].any()) - 2
    kb.ring(m, y, y, col, ref_y=y, xr=(f.x0 - 3, f.x1 + 3))
    layer = np.argwhere(m.c[:, y, :])
    layer = layer[(layer[:, 0] >= f.x0 - 3) & (layer[:, 0] <= f.x1 + 3)]
    if not len(layer): return
    mx, mz = layer.mean(axis=0)
    rx = (layer[:, 0].max() - layer[:, 0].min()) / 2 + 0.5
    rz = (layer[:, 1].max() - layer[:, 1].min()) / 2 + 0.5
    for i in range(points):
        a = 2 * math.pi * i / points
        x, z = int(round(mx + rx * math.cos(a))), int(round(mz + rz * math.sin(a)))
        for k in range(1, 4):
            P.put(x, y + k, z + (1 if k == 3 and math.sin(a) > 0 else 0), col if k < 3 else light, dark)


def spots(m, sel, every=5, col=SPOT):
    """Pale spots on a toadstool cap: the cap's outer voxels on a sparse lattice."""
    for x, y, z in zip(*np.nonzero(sel)):
        if (x * 3 + y * 5 + z * 7) % every == 0 and _noise(x, y, z, 5) < 0.6:
            m.c[x, y, z] = m.colour(col)


def outer(m):
    full = m.c > 0
    inner = full.copy()
    for ax in range(3):
        inner &= np.roll(full, 1, axis=ax) & np.roll(full, -1, axis=ax)
    return full & ~inner


def _cut(m, x0, x1):
    """Take away a carried weapon: every voxel in the columns x0..x1 but the hand (skin). Returns the hand's middle."""
    sk = mask(m, skin)
    sk[:, :6] = False
    hand = np.argwhere(sk[x0:x1 + 1]) + (x0, 0, 0)
    sel = np.zeros(m.shape, bool); sel[x0:x1 + 1] = True
    m.c[sel & ~sk] = 0
    return tuple(int(v) for v in hand.mean(axis=0).round()) if len(hand) else None


# ---- the units --------------------------------------------------------------------------------------------

def fey_worker():
    """Sawyer's worker as a fey forager: the straw hat a red toadstool cap with white spots, a moss smock, the sack a
    basket of mushrooms."""
    def dress(m, f):
        hat = lambda h, s, v: 0.07 < h < 0.13 and 0.3 < s < 0.55 and v > 0.8
        sel = mask(m, hat); sel[:, :f.y0] = False
        P = Painter(m, seed=3)
        P.paint(sel, CAP, CAP_D)
        spots(m, sel & outer(m), every=4)
        m.recolour(lambda h, s, v: 0.05 < h < 0.13 and 0.25 < s < 0.6 and v > 0.45, MOSS, box=(0, 0, 0, 99, f.y0 - 1, 99))
        # the sack: a woven basket, a few red caps peeping out of its mouth
        sack = mask(m, lambda h, s, v: s < 0.3 and v > 0.85); sack[:, f.y0 - 1:] = False
        P.paint(sack, BARK, BARK_D, ACORN)
        pts = np.argwhere(sack)
        if len(pts):
            top = pts[:, 1].max()
            for (x, y, z) in pts[pts[:, 1] >= top - 1][::7]:
                P.ellipsoid((x + 0.5, top + 1.5, z + 0.5), (1.6, 1.1, 1.6), CAP, CAP_D, only_empty=True)
    return feyify('worker.vox.gz', dress)


def fey_sapper():
    """Sawyer's sapper as a fey digger: an acorn-cup helm, bark-brown clothes, the wings folded down the back and the
    tool's iron turned to antler."""
    def dress(m, f):
        helm = mask(m, grey_metal); helm[:, :f.ey + 1] = False
        P = Painter(m, seed=9)
        P.paint(helm, ACORN, ACORN_D)
        hs = np.argwhere(helm)
        if len(hs):                                   # the acorn's little stalk on top
            x, z = int(hs[:, 0].mean()), int(hs[:, 2].mean())
            t = hs[:, 1].max()
            m.box(x, t + 1, z, x, t + 3, z, BARK_D)
        m.recolour(grey_metal, ANTLER, box=(0, 0, 0, f.x0 - 3, 99, 99))
        m.recolour(lambda h, s, v: 0.03 < h < 0.17 and 0.15 < s < 0.7 and v > 0.3, MOSS, box=(f.x0 - 2, 0, 0, 99, f.y0 - 2, 99))
    return feyify('sapper.vox.gz', dress, wings='folded')


def fey_healer():
    """Sawyer's healer as a fey mender: a petal-pale robe and lilac hood, the beard a fall of lilac hair and the
    staff's leaves holding a glowing dewdrop (lit)."""
    def dress(m, f):
        m.recolour(pale, LILAC, box=(0, f.ey + 1, 0, 99, 99, 99))
        m.recolour(pale, PETAL_L, box=(0, 0, 0, 99, f.ey, 99))
        lf = mask(m, lambda h, s, v: 0.2 < h < 0.42 and s > 0.35)
        lf[:, :int(m.shape[1] * 0.6), :] = False
        lf[f.x0 - 2:] = False
        pts = np.argwhere(lf)
        if len(pts):
            c = pts.mean(axis=0).round().astype(int)
            fr = pts[:, 2].max()
            m.ball(c[0], c[1], fr + 1, 1.8, DEW)
    return feyify('healer.vox.gz', dress, beard=HAIR)


def sprite(scale=0.74, wings='open'):
    """Sawyer's militia as a little winged sprite: the pitchfork gone for a long thorn of a spear, a leaf-green tunic
    over moss, and a crown of leaves where the hat was."""
    hands = {}
    def pre(m):
        hands['r'] = _cut(m, 0, 7)
    def dress(m, f):
        hat = mask(m, grey_metal); hat[:, :f.ey + 1] = False
        m.c[hat] = 0
        top = max(yy for yy in range(m.shape[1]) if m.c[f.x0:f.x1 + 1, yy, :].any())
        P = Painter(m, seed=13)
        # wild lilac hair over the top of the head, where the hat sat
        layer = np.argwhere(m.c[f.x0 - 1:f.x1 + 2, f.ey + 2, :]) + (f.x0 - 1, 0)
        if len(layer):
            mx, mz = layer.mean(axis=0)
            P.ellipsoid((mx + 0.5, f.ey + 3, mz + 0.5), ((f.x1 - f.x0) / 2 + 1.5, 4.5, 6), HAIR, HAIR_D, HAIR_L, only_empty=True)
            for i, dx in enumerate(range(-4, 5, 2)):               # tufts sticking up
                P.limb((mx + dx, f.ey + 6, mz - 1), (mx + dx * 1.4, f.ey + 9 + (i % 2), mz - 2), 1.2, 0.5, HAIR, HAIR_D)
        m.recolour(lambda h, s, v: s < 0.3 and v > 0.6, LEAF, box=(0, 0, 0, 99, f.y0 - 1, 99))   # the shirt: leaf green
        m.recolour(lambda h, s, v: 0.02 < h < 0.15 and s > 0.15 and v < 0.6, MOSS, box=(0, 0, 0, 99, f.y0 - 12, 99))
        leaf_crown(m, f, y=f.ey + 4)
        # the thorn spear in the right hand: a green-brown shaft from the ground to past the head, a pale thorn tip
        x, y, z = hands['r'][0] + 16, hands['r'][1], hands['r'][2] + 8
        Y = m.shape[1]
        P.limb((x, 2, z), (x, Y - 16, z), 1.4, 1.2, BARK, BARK_D)
        P.limb((x, Y - 16, z), (x, Y - 4, z + 1), 1.5, 0.3, THORN, THORN_D)
        for yy in (12, 30, 44):                                    # little thorns along the shaft
            P.put(x + 1, yy, z, THORN_D)
            P.put(x - 1, yy + 6, z, THORN_D)
        P.limb((x, y - 2, z), (x, y + 2, z), 1.4, 1.4, LEAF_D, MOSS_D)   # leaf-wrapped grip
    return feyify('militia.vox.gz', dress, sx=scale, sy=scale, sz=scale, pre=pre, wings=wings)


def enchanter():
    """Sawyer's mage as a tall fey enchanter: the robe a long cloak of leaves, the wizard's hat gone for lilac hair and
    a crown of antlers, the beard a leafy mantle and the staff's crystal an orb of witchfire (lit)."""
    def dress(m, f):
        X, Y, Z = m.shape
        # the pointed hat goes: purple above the brow
        hat = mask(m, purple); hat[:, :f.ey + 2] = False
        m.c[hat] = 0
        P = Painter(m, seed=19)
        # lilac hair over the head and down the back
        layer = np.argwhere(m.c[f.x0 - 1:f.x1 + 2, f.ey + 1, :]) + (f.x0 - 1, 0)
        if len(layer):
            mx, mz = layer.mean(axis=0)
            P.ellipsoid((mx + 0.5, f.ey + 3, mz), ((f.x1 - f.x0) / 2 + 1.5, 5, 6), HAIR, HAIR_D, HAIR_L, only_empty=True)
            zb = kb.back_z(m, f.ey, f.x0, f.x1)
            for y in range(f.ey - 14, f.ey + 3):
                for x in range(f.x0, f.x1 + 1):
                    zs = np.nonzero(m.c[x, y, :])[0]
                    if len(zs) and zs.min() >= zb - 3: P.put(x, y, zs.min() - 1, HAIR, HAIR_D, only_empty=True)
            # antlers: from the temples up and out, two tines each
            for sd in (-1, 1):
                bx = mx + sd * ((f.x1 - f.x0) / 2 - 0.5)
                a = (bx, f.ey + 5, mz)
                b = (bx + sd * 4, f.ey + 12, mz - 1)
                c = (bx + sd * 7, f.ey + 19, mz - 2)
                P.limb(a, b, 1.3, 1.1, ANTLER, ANTLER_D)
                P.limb(b, c, 1.1, 0.6, ANTLER, ANTLER_D)
                P.limb(b, (bx + sd * 2, f.ey + 18, mz + 1), 0.9, 0.5, ANTLER, ANTLER_D)
                P.limb((bx + sd * 6, f.ey + 16, mz - 2), (bx + sd * 11, f.ey + 19, mz - 2), 0.8, 0.5, ANTLER, ANTLER_D)
        # the robe becomes a cloak of leaves: leaf greens in overlapping scales, a ragged hem of points
        robe = mask(m, purple)
        xs, ys, zs = np.indices(m.shape)
        P.paint(robe, LEAF, LEAF_D, LEAF_L)
        P.paint(robe & (((ys // 3) + (xs // 3)) % 4 == 0), MOSS, MOSS_D)
        lo = ys[robe].min() if robe.any() else 0
        hem = robe & (ys <= lo + 1) & ((xs + zs) % 3 == 0)
        m.c[hem & (ys == lo)] = 0
        # the beard below the chin: a mantle of pale young leaves
        m.recolour(pale, LEAF_L, box=(f.x0 - 3, 0, f.zf - 5, f.x1 + 3, f.y0 - 1, 99))
        # the crystal becomes witchfire, the staff pale birch
        m.recolour(sky, WISP, keep_value=False)
        m.recolour(lambda h, s, v: 0.45 < h < 0.62 and s > 0.1 and v > 0.85, WISP_CORE, keep_value=False)
    return feyify('mage.vox.gz', dress, sx=0.86, sy=1.0, sz=0.86)


def wisp():
    """A drifting mote of old magic: a tiny sprite at head height inside a ball of witchfire motes, a trail of sparks
    down to the ground. The motes and the sprite's eyes are lit in the game."""
    small = sprite(scale=0.4)
    sx, sy, sz = small.shape
    X, Y, Z = 48, 70, 48
    m = blank(X, Y, Z)
    cx, cy, cz = X // 2, 46, Z // 2
    ox, oy, oz = cx - sx // 2, cy - sy // 2, cz - sz // 2
    for x, y, z in zip(*np.nonzero(small.c)):
        m.c[x + ox, y + oy, z + oz] = m.colour(small.pal[small.c[x, y, z] - 1])
    P = Painter(m, seed=71)
    # the witchfire: a shell of motes round it, denser towards the bottom, a few bright cores
    R = 15
    for x in range(X):
        for y in range(Y):
            for z in range(Z):
                d = math.sqrt((x + 0.5 - cx) ** 2 + ((y + 0.5 - cy) * 0.95) ** 2 + (z + 0.5 - cz) ** 2)
                if m.c[x, y, z] or d > R: continue
                n = _noise(x, y, z, 3)
                if d > R - 1.2 and n < 0.08:
                    m.c[x, y, z] = m.colour(WISP if n > 0.06 else WISP_CORE)
                elif d < R - 3 and d > 7 and n < 0.012:
                    m.c[x, y, z] = m.colour(WISP_CORE)
    # a trail of sparks, thinning, curling down to the ground
    for i in range(30):
        t = i / 29
        y = cy - R + 1 - t * (cy - R)
        x = cx + 4 * math.sin(t * 5.5)
        z = cz - 3 * t + 2 * math.cos(t * 4)
        if _noise(i, 0, 0, 9) < 0.75 - 0.3 * t or i == 29:
            r = 1.6 * (1 - t) + 0.5
            m.ball(x, y, z, r, WISP_CORE if i % 5 == 0 else WISP)
    return trim(m)


# ---- the wild huntsman ------------------------------------------------------------------------------------

RIDER_HIP = 14


def fey_lord():
    """The rider: Sawyer's spearman as a fey lord of the Wild Hunt, the red tunic a deep green with gold, the helm a
    crown of leaves on lilac hair, wings folded, the spear's head an elf-struck stone (lit)."""
    def dress(m, f):
        m.recolour(red, (52, 104, 66))                                             # deep green tunic and shield
        m.recolour(lambda h, s, v: s < 0.2 and v > 0.5, GOLD, box=(f.x0 - 2, 0, 0, 99, f.y0 - 3, 99))   # mail and shield rim: gold scale
        helm = mask(m, grey_metal); helm[:, :f.ey + 1] = False; helm[:f.x0 - 3] = False
        P = Painter(m, seed=43)
        P.paint(helm, HAIR, HAIR_D, HAIR_L)
        leaf_crown(m, f)
        # the spear: its steel head an elf-struck stone of witchfire, a white pennant below it
        sp = mask(m, lambda h, s, v: s < 0.25 and v > 0.45)
        sp[f.x0 - 3:] = False
        sp[:, :int(m.shape[1] * 0.7)] = False
        m.c[sp] = m.colour(WISP)
        hs = np.argwhere(sp)
        if len(hs):
            x, z = int(hs[:, 0].mean()), int(hs[:, 2].mean())
            y = hs[:, 1].min() - 2
            for i in range(6):
                m.box(x, y - i, z - 1 - i, x, y - i, z - 1 - i // 2, STAG_L)
    return feyify('spearman.vox.gz', dress, sx=0.9, sy=0.9, sz=0.9, wings='folded')


def wild_huntsman():
    """A white stag of the Wild Hunt at the Meshy models' scale: long slender legs, a deep chest, a proud neck and a
    great crown of antlers, glowing eyes (lit), a deep green caparison with a gold hem; the fey lord astride it with
    his elf-struck spear upright and a hunting horn at his side. Faces +z."""
    X, Y, Z = 72, 130, 104
    m = blank(X, Y, Z)
    P = Painter(m, 83)
    cx, z0 = X // 2, 50
    # body: chest, barrel and haunches
    P.ellipsoid((cx, 44, z0 + 9), (8.5, 10, 10), STAG, STAG_D, STAG_L)
    P.ellipsoid((cx, 45, z0), (8, 9, 15), STAG, STAG_D, STAG_L)
    P.ellipsoid((cx, 46, z0 - 11), (8.2, 9, 8), STAG, STAG_D, STAG_L)
    # the neck, up and forward, the head
    P.limb((cx, 48, z0 + 14), (cx, 66, z0 + 22), 6, 4.2, STAG, STAG_D, STAG_L)
    P.ellipsoid((cx, 68, z0 + 23), (4.6, 4.8, 5.2), STAG, STAG_D, STAG_L)
    P.limb((cx, 67.5, z0 + 25), (cx, 64, z0 + 33), 3.6, 2.4, STAG, STAG_D)          # the muzzle
    P.ellipsoid((cx, 64.5, z0 + 33.5), (2, 1.6, 1.2), NOSE)
    # a pale ruff at the throat, a white scut
    P.ellipsoid((cx, 52, z0 + 18), (4.5, 5, 3.5), STAG_L, STAG)
    P.ellipsoid((cx, 50, z0 - 19), (2.4, 3, 2), STAG_L)
    # eyes on the sides of the head (lit), ears out to the sides
    for sd in (-1, 1):
        xe = cx + sd * 4
        for z in (z0 + 25, z0 + 26):
            col = [x for x in range(X) if m.c[x, 69, z]]
            if col: m.c[col[-1] if sd > 0 else col[0], 69, z] = m.colour(FEY_EYE)
        P.limb((cx + sd * 3.5, 71, z0 + 21), (cx + sd * 9, 73, z0 + 19), 1.6, 0.8, STAG, STAG_D)
        # the antlers: a beam up and back from the crown, tines forward and up
        a = (cx + sd * 2.5, 72, z0 + 22)
        b = (cx + sd * 7, 82, z0 + 20)
        c = (cx + sd * 12, 92, z0 + 17)
        d = (cx + sd * 13, 101, z0 + 13)
        P.limb(a, b, 1.6, 1.4, ANTLER, ANTLER_D)
        P.limb(b, c, 1.4, 1.2, ANTLER, ANTLER_D)
        P.limb(c, d, 1.2, 0.6, ANTLER, ANTLER_D)
        P.limb((cx + sd * 4, 75, z0 + 21.5), (cx + sd * 5, 80, z0 + 28), 0.9, 0.5, ANTLER, ANTLER_D)     # brow tine
        P.limb(b, (cx + sd * 9, 90, z0 + 25), 0.9, 0.5, ANTLER, ANTLER_D)
        P.limb((cx + sd * 10, 88, z0 + 18), (cx + sd * 16, 96, z0 + 22), 0.9, 0.5, ANTLER, ANTLER_D)
        P.limb(c, (cx + sd * 18, 99, z0 + 16), 0.8, 0.4, ANTLER, ANTLER_D)
        P.limb((cx + sd * 12.5, 97, z0 + 15), (cx + sd * 10, 104, z0 + 16), 0.8, 0.4, ANTLER, ANTLER_D)
    # long slender legs, dark hooves
    for sd in (-1, 1):
        x = cx + sd * 5
        P.limb((x, 42, z0 + 11), (x, 22, z0 + 12), 3.2, 2.2, STAG, STAG_D)
        P.limb((x, 22, z0 + 12), (x, 4, z0 + 11), 2, 1.6, STAG, STAG_D)
        P.ellipsoid((x, 2, z0 + 11.5), (2, 2, 2.4), HOOF)
        P.ellipsoid((x, 42, z0 - 12), (4, 8, 6.5), STAG, STAG_D, STAG_L)
        P.limb((x, 36, z0 - 13), (x, 22, z0 - 17), 3.4, 2.2, STAG, STAG_D)
        P.limb((x, 22, z0 - 17), (x, 4, z0 - 14), 2, 1.6, STAG, STAG_D)
        P.ellipsoid((x, 2, z0 - 13.5), (2, 2, 2.4), HOOF)
    # a few pale grey dapples on the flanks
    xs, ys, zs = np.indices(m.shape)
    full = m.c > 0
    P.paint(full & (ys > 36) & (ys < 54) & (abs(zs - z0) < 20) & (np.vectorize(lambda a: a < 0.12)(
        np.fromfunction(lambda x, y, z: (x // 3 * 7 + y // 3 * 13 + z // 3 * 5) % 17 / 17, m.shape))), STAG_D)
    # a deep green caparison down the flanks with a gold hem, a saddle
    back = full & (ys >= 44) & (zs > z0 - 10) & (zs < z0 + 8)
    P.paint(back, (52, 104, 66), (38, 80, 50))
    P.paint(full & (abs(ys - 44) < 1) & (zs > z0 - 10) & (zs < z0 + 8), GOLD, GOLD_D)
    top_y = max(np.nonzero(m.c[cx, :, z0])[0])
    P.ellipsoid((cx, top_y, z0 - 1), (7.5, 1.8, 7), (110, 72, 40), (80, 52, 30))
    # the rider from the waist up, legs astride
    r = fey_lord()
    r.c[:, :RIDER_HIP, :] = 0
    layer = np.argwhere(r.c[:, RIDER_HIP + 4, :])
    rcx, rcz = int(round(layer[:, 0].mean())), int(round(layer[:, 1].mean()))
    hip = top_y + 1
    ox, oy, oz = cx - rcx, hip - RIDER_HIP, z0 - 1 - rcz
    for x, y, z in zip(*np.nonzero(r.c)):
        X2, Y2, Z2 = x + ox, y + oy, z + oz
        if 0 <= X2 < X and 0 <= Y2 < Y and 0 <= Z2 < Z:
            m.c[X2, Y2, Z2] = m.colour(r.pal[r.c[x, y, z] - 1])
    cz = z0 - 1
    for sd in (-1, 1):
        hx, kx = cx + sd * 4, cx + sd * 11
        P.limb((hx, hip + 2, cz), (kx, hip - 3, cz + 6), 3.2, 2.8, MOSS, MOSS_D)                  # thigh, moss breeches
        P.limb((kx, hip - 3, cz + 6), (kx + sd, hip - 14, cz + 3), 2.6, 2.2, FEY_SKIN, FEY_SKIN_D)  # bare shin
        P.ellipsoid((kx + sd, hip - 15.5, cz + 5), (2.2, 1.8, 3.6), BARK, BARK_D)                  # bark slipper
    # a hunting horn at his left hip
    hx = cx + 11
    P.limb((hx, hip + 5, cz - 3), (hx + 1, hip + 1, cz + 4), 1.2, 2.2, ANTLER, ANTLER_D)
    P.ellipsoid((hx + 1, hip + 1, cz + 5), (2.4, 2.4, 0.8), ANTLER_D)
    return trim(m)


FEY = {'fey_worker': fey_worker, 'fey_sapper': fey_sapper, 'fey_healer': fey_healer, 'sprite': sprite,
       'wisp': wisp, 'enchanter': enchanter, 'wild_huntsman': wild_huntsman}

if __name__ == '__main__':
    names = sys.argv[1:] or list(FEY)
    kb.sheet([(n, FEY[n]()) for n in names], '/tmp/mz/fey.png', sides=('front', 'left', 'back'), scale=int(os.environ.get('S', 3)))
