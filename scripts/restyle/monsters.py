"""The wild monsters restyled (issue #303): every monster but Sawyer's own stone giant.

Monsters have no people to kitbash from Sawyer's models, so each is sculpted here voxel by voxel at the Meshy models'
own scale (a thirty-second of a block) with mounts.py's Painter, in their noisy, hand-painted way: each voxel takes one
of a few nearby tones. The wild wolf and boar are the Orcs' wolf and war boar (mounts.py) bare, the shade stalker and
the blight hound bigger, gaunter wolves of the wilds and the dark power, and the rest follow the old blocky models'
shapes and colours, lightened a little so they read in the game. Glowing eyes, lures, veins and crystals are exact
colours that Sculpted.cs lights. Each faces +z, like Sawyer's models. Run through build.py.
"""
import sys
sys.dont_write_bytecode = True
import math
import numpy as np
import kb
from mounts import blank, Painter, _noise, kb_trim, wolf, boar, WOLF_EYE, BOAR_EYE

DARK = (40, 34, 32)
BONE, BONE_D, BONE_L = (232, 222, 190), (186, 172, 140), (246, 240, 220)

# Lit in the game (Sculpted.cs): keep these in step with the colours there.
SHADE_EYE = (178, 235, 255)
BLIGHT_EYE = (255, 82, 26)
BLIGHT_VEIN, BLIGHT_VEIN_L = (170, 70, 232), (214, 150, 255)
SPIDER_EYE = (242, 46, 26)
CRAWLER_EYE = (102, 230, 255)
BOG_LIGHT = (140, 255, 115)
WYRM_CRYSTAL, WYRM_CRYSTAL_L = (180, 120, 255), (226, 196, 255)
WARDEN_VEIN = (77, 230, 242)
WARDEN_SPECK = (214, 150, 240)
LIT = {
    'wolf': [WOLF_EYE], 'boar': [BOAR_EYE], 'deer': [],
    'shade_stalker': [SHADE_EYE], 'blight_hound': [BLIGHT_EYE, BLIGHT_VEIN, BLIGHT_VEIN_L],
    'giant_spider': [SPIDER_EYE], 'giant_hornet': [], 'cave_crawler': [CRAWLER_EYE], 'giant_crab': [],
    'bog_horror': [BOG_LIGHT], 'cave_wyrm': [WYRM_CRYSTAL, WYRM_CRYSTAL_L],
    'blight_brute': [BLIGHT_EYE, BLIGHT_VEIN, BLIGHT_VEIN_L], 'blight_horror': [BLIGHT_EYE, BLIGHT_VEIN, BLIGHT_VEIN_L],
    'dusk_warden': [WARDEN_VEIN, WARDEN_SPECK],
}


# ---- helpers ------------------------------------------------------------------------------------------------

def glow(m, x, y, z, col):
    """A voxel of a lit colour, exact (the Painter's tones would vary it, and the game lights only the exact colour)."""
    X, Y, Z = m.shape
    x, y, z = int(x), int(y), int(z)
    if 0 <= x < X and 0 <= y < Y and 0 <= z < Z: m.c[x, y, z] = m.colour(col)


def fill(m, P, sel, base, dark=None, light=None, only_empty=False):
    """Fill the voxels a boolean grid picks with the Painter's tones."""
    for x, y, z in zip(*np.nonzero(sel)):
        P.put(x, y, z, base, dark, light, only_empty)


def vlimb(m, P, a, b, r0, r1, base, dark=None, light=None, only_empty=False):
    """Painter.limb, worked out with numpy for big shapes: a tapered capsule from a (radius r0) to b (radius r1)."""
    a, b = np.array(a, float), np.array(b, float)
    d = b - a
    L2 = max(1e-6, d @ d)
    R = max(r0, r1)
    lo = np.maximum(np.floor(np.minimum(a, b) - R - 1).astype(int), 0)
    hi = np.minimum(np.ceil(np.maximum(a, b) + R + 1).astype(int), np.array(m.shape) - 1)
    if (hi < lo).any(): return
    gx, gy, gz = np.meshgrid(*(np.arange(lo[i], hi[i] + 1) for i in range(3)), indexing='ij')
    p = np.stack((gx + 0.5, gy + 0.5, gz + 0.5), -1)
    t = np.clip(((p - a) @ d) / L2, 0, 1)
    q = a + t[..., None] * d
    inside = np.sum((p - q) ** 2, -1) <= (r0 + (r1 - r0) * t) ** 2
    for i, j, k in zip(*np.nonzero(inside)):
        P.put(lo[0] + i, lo[1] + j, lo[2] + k, base, dark, light, only_empty)


def vball(m, P, c, r, base, dark=None, light=None, only_empty=False):
    """Painter.ellipsoid, worked out with numpy for big shapes."""
    c, r = np.array(c, float), np.array(r, float)
    lo = np.maximum(np.floor(c - r - 1).astype(int), 0)
    hi = np.minimum(np.ceil(c + r + 1).astype(int), np.array(m.shape) - 1)
    gx, gy, gz = np.meshgrid(*(np.arange(lo[i], hi[i] + 1) for i in range(3)), indexing='ij')
    inside = ((gx + 0.5 - c[0]) / r[0]) ** 2 + ((gy + 0.5 - c[1]) / r[1]) ** 2 + ((gz + 0.5 - c[2]) / r[2]) ** 2 <= 1
    for i, j, k in zip(*np.nonzero(inside)):
        P.put(lo[0] + i, lo[1] + j, lo[2] + k, base, dark, light, only_empty)


def surface(m, x, y, z, toward):
    """The outermost voxel of the model from (x, y, z) going `toward` (+-1 on one axis: 'x+', 'x-', 'z+', 'z-',
    'y+'), or None. Used to paint marks (veins, cracks) onto the skin."""
    X, Y, Z = m.shape
    x, y, z = int(round(x)), int(round(y)), int(round(z))
    if not (0 <= x < X and 0 <= y < Y and 0 <= z < Z): return None
    axis, sd = toward[0], 1 if toward[1] == '+' else -1
    line = {'x': m.c[:, y, z], 'y': m.c[x, :, z], 'z': m.c[x, y, :]}[axis]
    nz = np.nonzero(line)[0]
    if not len(nz): return None
    i = nz.max() if sd > 0 else nz.min()
    return {'x': (i, y, z), 'y': (x, i, z), 'z': (x, y, i)}[axis]


def vein(m, pts, toward, col, col_l=None, width=1):
    """A lit line painted onto the skin through the points given (in the two axes across `toward`; the third is
    found on the surface), `width` voxels wide, the middle of each step in `col_l` when given."""
    axis = toward[0]
    for (a, b) in zip(pts, pts[1:]):
        n = int(max(abs(a[0] - b[0]), abs(a[1] - b[1]), abs(a[2] - b[2]))) + 1
        for i in range(n + 1):
            t = i / max(1, n)
            p = [a[k] + (b[k] - a[k]) * t for k in range(3)]
            for w in range(width):
                q = list(p)
                if axis == 'y': q[0] += w
                else: q[1] += w
                s = surface(m, *q, toward)
                if s: glow(m, *s, col_l if (col_l and w == width // 2 and i % 3 == 1) else col)


def crystal(m, base, tip, r, col, col_l):
    """A lit crystal prism: a tapered six-sided shaft from base to tip, its edges the light tone."""
    a, b = np.array(base, float), np.array(tip, float)
    d = b - a
    L = math.sqrt(d @ d)
    n = int(L * 1.5) + 1
    for i in range(n + 1):
        t = i / n
        c = a + d * t
        rr = r * (1 - 0.85 * max(0, t - 0.6) / 0.4) if t > 0.6 else r
        R = int(math.ceil(rr))
        for dx in range(-R, R + 1):
            for dz in range(-R, R + 1):
                if abs(dx) + abs(dz) * 0.6 > rr + 0.3 or abs(dz) + abs(dx) * 0.6 > rr + 0.3: continue
                edge = abs(dx) + abs(dz) * 0.6 > rr - 0.8 or t > 0.85
                glow(m, c[0] + dx, c[1], c[2] + dz, col_l if edge else col)


def tufts(m, P, sel_top, col, dark, h=3, every=0.5, seed=3):
    """Hair: short spikes up from some of the voxels a boolean grid picks."""
    X, Y, Z = m.shape
    for x, y, z in zip(*np.nonzero(sel_top)):
        if _noise(x, y, z, seed) > every: continue
        hh = 1 + int(_noise(x, z, y, seed + 1) * h)
        for k in range(1, hh + 1):
            if y + k < Y and not m.c[x, y + k, z]: P.put(x, y + k, z, col, dark)


def top_layer(m):
    """The voxels with nothing above them."""
    full = m.c > 0
    above = np.zeros_like(full)
    above[:, :-1, :] = full[:, 1:, :]
    return full & ~above


# ---- the wolf, the boar and the deer -----------------------------------------------------------------------

def wild_wolf():
    """The wild wolf: the Orcs' grey wolf (mounts.py) bare, at the wild size, amber eyes lit."""
    X, Y, Z = 40, 44, 70
    m = blank(X, Y, Z)
    P = Painter(m, 29)
    wolf(m, P, X // 2, 34)
    return kb_trim(m)


def wild_boar():
    """The wild boar: the Orcs' war boar (mounts.py) bare, its tusks short, small red eyes lit."""
    X, Y, Z = 68, 50, 90
    m = blank(X, Y, Z)
    P = Painter(m, 43)
    boar(m, P, X // 2, 40, long_tusks=False)
    return kb_trim(m)


DEER, DEER_D, DEER_L = (166, 108, 70), (124, 80, 52), (190, 132, 88)
DEER_MANE, DEER_MANE_D = (116, 82, 58), (88, 60, 42)
DEER_BELLY = (232, 212, 172)
ANTLER, ANTLER_D = (204, 184, 146), (160, 138, 104)
HOOF = (56, 44, 38)


def deer():
    """A red deer, after the fey's white stag (fey.py) a little smaller and wild: a long russet body on slim legs, a
    darker maned neck reaching forward, ears out to the sides, the pale rump patch and short tail, and a stag's wide
    branching antlers."""
    X, Y, Z = 64, 96, 80
    m = blank(X, Y, Z)
    P = Painter(m, 89)
    cx, z0 = X // 2, 38
    k = 0.86

    def p(x, y, z): return (cx + x * k, y * k, z0 + z * k)

    def r(*v): return tuple(a * k for a in v) if len(v) > 1 else v[0] * k
    # body: chest, barrel and haunches
    P.ellipsoid(p(0, 44, 9), r(8, 9.5, 10), DEER, DEER_D, DEER_L)
    P.ellipsoid(p(0, 45, 0), r(7.6, 8.6, 15), DEER, DEER_D, DEER_L)
    P.ellipsoid(p(0, 46, -11), r(7.8, 8.8, 8), DEER, DEER_D, DEER_L)
    xs, ys, zs = np.indices(m.shape)
    P.paint((m.c > 0) & (ys < r(40)), DEER_BELLY, (206, 186, 148))                          # a pale belly
    # the neck, up and forward, maned dark; the head
    P.limb(p(0, 48, 14), p(0, 64, 22), r(6), r(4.2), DEER_MANE, DEER_MANE_D)
    P.ellipsoid(p(0, 52, 17), r(5.5, 6, 4.5), DEER_MANE, DEER_MANE_D)                          # the shaggy throat
    P.ellipsoid(p(0, 66, 23), r(4.4, 4.6, 5), DEER, DEER_D)
    P.limb(p(0, 65.5, 25), p(0, 62, 32), r(3.4), r(2.2), DEER, DEER_D)                        # the muzzle
    P.ellipsoid(p(0, 62.5, 32.5), r(1.8, 1.5, 1.1), DARK)
    P.paint((m.c > 0) & (ys < r(63.5)) & (ys > r(58)) & (zs > z0 + r(25)), DEER_BELLY)          # a pale chin
    # the pale rump patch and a short dark-topped tail
    P.ellipsoid(p(0, 47, -18.5), r(5.5, 6.5, 1.6), DEER_BELLY, (206, 186, 148), only_empty=False)
    P.limb(p(0, 51, -19), p(0, 47, -21), r(1.6), r(1.2), DEER_D)
    # eyes on the sides of the head, ears out to the sides
    for sd in (-1, 1):
        s = surface(m, cx + sd * 10, r(67), z0 + r(25), 'x+' if sd < 0 else 'x-')
        if s:
            glow(m, *s, DARK); glow(m, s[0], s[1], s[2] + 1, DARK)
        P.limb(p(sd * 3.5, 69, 20), p(sd * 9, 71, 18), r(1.6), r(0.8), DEER, DEER_D)
        # the antlers: a beam up and back from the crown, tines forward and up, crowns at the top
        a, b, c, d = p(sd * 2.5, 70, 21), p(sd * 6.5, 79, 19), p(sd * 10.5, 88, 16), p(sd * 11, 96, 12)
        P.limb(a, b, r(1.6), r(1.4), ANTLER, ANTLER_D)
        P.limb(b, c, r(1.4), r(1.2), ANTLER, ANTLER_D)
        P.limb(c, d, r(1.2), r(0.7), ANTLER, ANTLER_D)
        P.limb(p(sd * 3.5, 73, 20.5), p(sd * 4.5, 77, 27), r(0.9), r(0.5), ANTLER, ANTLER_D)    # brow tine
        P.limb(b, p(sd * 8, 86, 24), r(0.9), r(0.5), ANTLER, ANTLER_D)
        P.limb(c, p(sd * 15.5, 94, 18), r(0.8), r(0.4), ANTLER, ANTLER_D)
        P.limb(p(sd * 10.8, 92, 14), p(sd * 8, 99, 15), r(0.8), r(0.4), ANTLER, ANTLER_D)
    # long slim legs, dark hooves
    for sd in (-1, 1):
        x = sd * 4.6
        P.limb(p(x, 42, 11), p(x, 22, 12), r(3), r(2), DEER, DEER_D)
        P.limb(p(x, 22, 12), p(x, 4, 11), r(1.8), r(1.5), DEER_D, DEER)
        P.ellipsoid(p(x, 2, 11.5), r(1.9, 2, 2.3), HOOF)
        P.ellipsoid(p(x, 42, -12), r(3.8, 8, 6.2), DEER, DEER_D, DEER_L)
        P.limb(p(x, 36, -13), p(x, 22, -17), r(3.2), r(2), DEER, DEER_D)
        P.limb(p(x, 22, -17), p(x, 4, -14), r(1.8), r(1.5), DEER_D, DEER)
        P.ellipsoid(p(x, 2, -13.5), r(1.9, 2, 2.3), HOOF)
    # a darker line down the spine
    P.paint((m.c > 0) & (ys > r(52)) & (abs(xs - cx) <= 1) & (zs < z0 + r(12)), DEER_D, DEER_MANE_D)
    return kb_trim(m)


# ---- the shadowed wilds' and the dark power's hounds ---------------------------------------------------------

SHADE, SHADE_D, SHADE_P = (72, 84, 118), (50, 58, 86), (118, 132, 164)
SHADE_MANE, SHADE_MANE_L = (122, 138, 170), (156, 172, 200)


def shade_stalker():
    """A shade stalker: a big gaunt wolf of the wilds, blue-black, ribs showing down its flanks, a ragged grey-blue
    mane bristling down its back, long fangs and cold pale eyes (lit)."""
    X, Y, Z = 52, 64, 88
    m = blank(X, Y, Z)
    P = Painter(m, 37)
    cx, z0 = X // 2, 42
    p, r = wolf(m, P, cx, z0, 1.25, 0.85, coat=(SHADE, SHADE_D, SHADE_P), back=(28, 32, 48), eye=SHADE_EYE,
                muzzle=(84, 96, 124))
    xs, ys, zs = np.indices(m.shape)
    # ribs: dark bands across the flanks
    for zr in (-3, 0, 3, 6):
        P.paint((m.c > 0) & (abs(zs - (z0 + r(zr))) < 1) & (ys > r(15)) & (ys < r(22)) & (abs(xs - cx) > r(3)),
                SHADE_D, (28, 32, 48))
    # a ragged mane down the neck and back, longest over the shoulders
    for z in range(int(z0 - r(14)), int(z0 + r(14))):
        col = m.c[cx, :, z]
        if not col.any(): continue
        y = np.nonzero(col)[0].max()
        h = int(2 + 5 * max(0, 1 - abs(z - (z0 + r(8))) / r(16)) + 2 * _noise(cx, 1, z, 9))
        for dx in (-2, -1, 0, 1, 2):
            hh = h - abs(dx) - (1 if _noise(cx + dx, 2, z, 4) > 0.6 else 0)
            for dy in range(1, max(1, hh)):
                P.put(cx + dx, y + dy - (1 if abs(dx) == 2 else 0), z - dy // 2, SHADE_MANE, SHADE_D, SHADE_MANE_L)
    # long fangs hanging past the jaw
    for sd in (-1, 1):
        x = int(cx + sd * r(1.6))
        for dy in range(4):
            glow(m, x, int(r(23)) - dy, int(z0 + r(24)), BONE if dy < 3 else BONE_D)
    return kb_trim(m)


BLIGHT, BLIGHT_D, BLIGHT_P = (70, 58, 82), (48, 40, 58), (98, 84, 114)


def blight_hound():
    """A blight hound: a big, lean black wolf of the dark power, violet veins glowing down its flanks and neck, a
    ridge of violet crystal spines down its back, bared bone fangs and ember eyes (lit)."""
    X, Y, Z = 52, 64, 88
    m = blank(X, Y, Z)
    P = Painter(m, 41)
    cx, z0 = X // 2, 42
    p, r = wolf(m, P, cx, z0, 1.25, 0.9, coat=(BLIGHT, BLIGHT_D, BLIGHT_P), back=(24, 20, 30), eye=BLIGHT_EYE,
                muzzle=(66, 56, 78))
    # violet veins down the flanks, forking
    for sd in (-1, 1):
        t = 'x+' if sd > 0 else 'x-'
        vein(m, [(0, r(23), z0 + r(12)), (0, r(19), z0 + r(5)), (0, r(21), z0 - r(3)), (0, r(17), z0 - r(10))], t, BLIGHT_VEIN, BLIGHT_VEIN_L)
        vein(m, [(0, r(19), z0 + r(5)), (0, r(14), z0 + r(1))], t, BLIGHT_VEIN)
        vein(m, [(0, r(21), z0 - r(3)), (0, r(25), z0 - r(7))], t, BLIGHT_VEIN)
        vein(m, [(0, r(14), z0 - r(11)), (0, r(8), z0 - r(13))], t, BLIGHT_VEIN)
    # a ridge of crystal spines down the back, tallest over the shoulders
    for i, zz in enumerate((-13, -8, -3, 2, 7, 11)):
        z = int(z0 + r(zz))
        col = m.c[cx, :, z]
        if not col.any(): continue
        y = np.nonzero(col)[0].max()
        h = (3, 4, 5, 6, 7, 5)[i]
        crystal(m, (cx, y, z), (cx, y + h, z - 2), 1.4, BLIGHT_VEIN, BLIGHT_VEIN_L)
    # bared fangs
    for sd in (-1, 1):
        x = int(cx + sd * r(1.6))
        for dy in range(3):
            glow(m, x, int(r(23)) - dy, int(z0 + r(24)), BONE if dy < 2 else BONE_D)
        glow(m, x, int(r(24.5)), int(z0 + r(25)), BONE)
    return kb_trim(m)


# ---- spiders, hornets, crawlers and crabs ---------------------------------------------------------------------

def jointed(m, P, pts, radii, col, dark=None, light=None, knob=None):
    """A jointed limb through the points given, each joint a knob in `knob` (else the dark tone)."""
    for i, (a, b) in enumerate(zip(pts, pts[1:])):
        P.limb(a, b, radii[i], radii[i + 1], col, dark, light)
        if 0 < i + 1 < len(pts) - 1:
            P.ellipsoid(b, (radii[i + 1] + 0.6,) * 3, knob or dark or col, dark)


SPIDER, SPIDER_D, SPIDER_L = (104, 78, 54), (66, 50, 36), (138, 106, 74)
SPIDER_MARK, SPIDER_MARK_D = (226, 206, 150), (190, 168, 116)
SPIDER_LEG, SPIDER_LEG_D = (74, 56, 40), (44, 34, 26)


def giant_spider():
    """A giant spider as big as a pony: a hairy brown body, a bulging abdomen with a pale cross on its back and pale
    chevrons down its sides, eight long legs arched high and banded, pale fangs and a cluster of red eyes (lit)."""
    X, Y, Z = 120, 64, 110
    m = blank(X, Y, Z)
    P = Painter(m, 97)
    cx, z0 = X // 2, 56
    # abdomen, waist and forebody
    vball(m, P, (cx, 26, z0 - 24), (17, 15, 20), SPIDER, SPIDER_D, SPIDER_L)
    P.limb((cx, 20, z0 - 6), (cx, 20, z0 - 2), 4, 4, SPIDER_D, SPIDER_LEG_D)
    vball(m, P, (cx, 21, z0 + 7), (12, 9, 12.5), SPIDER, SPIDER_D, SPIDER_L)
    xs, ys, zs = np.indices(m.shape)
    # the pale cross on the abdomen's back, and chevrons down its sides
    top = top_layer(m)
    cross = top & (ys > 30) & (zs < z0 - 6) & (((abs(xs - cx) <= 1.5) & (zs > z0 - 40) & (zs < z0 - 10)) |
                                               ((abs(zs - (z0 - 21)) <= 1.5) & (abs(xs - cx) < 11)))
    P.paint(cross, SPIDER_MARK, SPIDER_MARK_D)
    for i in range(3):
        zc = z0 - 14 - i * 9
        chev = (m.c > 0) & (abs(zs - zc + abs(xs - cx) * 0.3 - 6) <= 1) & (abs(xs - cx) > 9) & (ys > 18) & (ys < 34)
        P.paint(chev, SPIDER_MARK_D, SPIDER_MARK)
    # hair: bristles over the whole body
    tufts(m, P, top_layer(m) & (ys > 22), SPIDER_D, SPIDER_LEG_D, h=2, every=0.35, seed=7)
    # the face: a cluster of red eyes (two big in front, four small above), pale fangs and short feelers
    zf = max(np.nonzero(m.c[cx, 24, :])[0])
    for (dx, y, s) in ((-3, 24, 2), (2, 24, 2), (-5, 27, 1), (4, 27, 1), (-2, 28, 1), (1, 28, 1)):
        for ix in range(s):
            for iy in range(s):
                p = surface(m, cx + dx + ix, y + iy, 0, 'z+')
                if p: glow(m, *p, SPIDER_EYE)
    for sd in (-1, 1):
        P.limb((cx + sd * 3, 18, z0 + 17), (cx + sd * 3, 13, z0 + 20), 2.4, 2, SPIDER_D, SPIDER_LEG_D)
        P.limb((cx + sd * 3, 13, z0 + 20), (cx + sd * 2, 8, z0 + 19), 1.6, 0.5, SPIDER_MARK, SPIDER_MARK_D)
        jointed(m, P, [(cx + sd * 6, 18, z0 + 16), (cx + sd * 9, 21, z0 + 22), (cx + sd * 8, 12, z0 + 26)],
                (1.6, 1.4, 1.0), SPIDER_LEG, SPIDER_LEG_D)
    # eight legs, arched high and out from the forebody, the feet spread wide
    for i, (zh, zk, zf2) in enumerate(((z0 + 11, z0 + 22, z0 + 34), (z0 + 8, z0 + 13, z0 + 18),
                                         (z0 + 4, z0 + 1, z0 - 4), (z0 + 1, z0 - 10, z0 - 22))):
        for sd in (-1, 1):
            hip = (cx + sd * 10, 22, zh)
            knee = (cx + sd * 30, 44 - i * 2, zk)
            ankle = (cx + sd * 46, 22, zf2)
            foot = (cx + sd * 52, 0.6, zf2 + (2 if i < 2 else -2))
            jointed(m, P, [hip, knee, ankle, foot], (3.2, 2.6, 1.8, 1.0), SPIDER_LEG, SPIDER_LEG_D, SPIDER_L,
                    knob=SPIDER_MARK_D)
    # pale bands round the legs at the joints' sides
    sel = (m.c > 0) & (abs(xs - cx) > 16) & (((abs(xs - cx) - 16) % 9) == 0)
    P.paint(sel, SPIDER_MARK_D, SPIDER_LEG)
    return kb_trim(m)


AMBER, AMBER_D, AMBER_L = (238, 168, 34), (196, 128, 20), (252, 200, 80)
HBLACK, HBLACK_D = (44, 34, 28), (28, 22, 18)
WING, WING_D, WING_V = (214, 226, 234), (186, 200, 212), (150, 160, 170)
HEYE = (70, 40, 30)


def giant_hornet():
    """A giant hornet as long as a forearm, hovering: a black and amber banded abdomen ending in a sting, a narrow
    waist, an amber and black thorax, a black head with big dark-red eyes, an amber face and mandibles, feelers, legs
    dangling, and four pale veined wings spread wide. It floats off the ground (the game keeps the space below)."""
    X, Y, Z = 72, 60, 64
    m = blank(X, Y, Z)
    P = Painter(m, 101)
    cx, z0, h = X // 2, 32, 32            # its middle floats h above the ground
    # abdomen: banded, tapering to the sting, tipped down
    P.ellipsoid((cx, h - 2, z0 - 13), (6.5, 6, 11), AMBER, AMBER_D, AMBER_L)
    xs, ys, zs = np.indices(m.shape)
    P.paint((m.c > 0) & (((zs - (z0 - 24)) % 6) < 2), HBLACK, HBLACK_D)
    P.limb((cx, h - 4, z0 - 23), (cx, h - 8, z0 - 28), 1.6, 0.4, HBLACK, HBLACK_D)          # the sting
    P.limb((cx, h, z0 - 3), (cx, h + 1, z0 - 1), 1.6, 1.6, HBLACK)                          # the waist
    # thorax: amber with a black saddle
    P.ellipsoid((cx, h + 2, z0 + 3), (5.5, 5.5, 5.5), AMBER, AMBER_D, AMBER_L)
    xs, ys, zs = np.indices(m.shape)
    P.paint((m.c > 0) & (ys > h + 4) & (abs(zs - (z0 + 3)) < 6) & (abs(xs - cx) < 4), HBLACK, HBLACK_D)
    # head: black, big dark eyes round its sides, an amber face, mandibles
    P.ellipsoid((cx, h + 2, z0 + 11), (5, 4.6, 3.6), HBLACK, HBLACK_D)
    for sd in (-1, 1):
        P.ellipsoid((cx + sd * 3.6, h + 3, z0 + 11.5), (2, 3.2, 2.6), HEYE, (50, 28, 22))
        P.limb((cx + sd * 2, h - 1, z0 + 14), (cx + sd * 0.5, h - 3, z0 + 16), 1.2, 0.6, AMBER_D, AMBER)
        P.limb((cx + sd * 1.5, h + 5, z0 + 13), (cx + sd * 4, h + 11, z0 + 17), 0.8, 0.6, HBLACK)  # feelers
        P.limb((cx + sd * 4, h + 11, z0 + 17), (cx + sd * 6, h + 12, z0 + 22), 0.6, 0.5, HBLACK)
    P.ellipsoid((cx, h + 1, z0 + 14), (2.4, 2.4, 1), AMBER, AMBER_D)                         # the face
    # six legs dangling, amber at the feet
    for i, zz in enumerate((z0 + 6, z0 + 3, z0)):
        for sd in (-1, 1):
            jointed(m, P, [(cx + sd * 3, h - 2, zz), (cx + sd * (7 + i), h - 7, zz + 2 - i * 2),
                           (cx + sd * (6 + i), h - 15 - i * 2, zz - i * 2), (cx + sd * (6 + i), h - 17 - i * 2, zz - i * 2 + 1)],
                    (1.2, 1.0, 0.8, 0.6), HBLACK, HBLACK_D, knob=AMBER_D)
    # four wings, flat and pale with darker veins, spread out and back from the thorax's top
    for sd in (-1, 1):
        for (ang, L, W, dy) in ((0.35, 30, 7, 0), (0.75, 22, 5, -1)):
            ox, oz = cx + sd * 3, z0 + 4
            for u in np.arange(0, L, 0.5):
                w = W * math.sin(math.pi * min(1, (u + 2) / (L + 2)))
                for v in np.arange(-w, w, 0.5):
                    x = ox + sd * (u * math.cos(ang)) + sd * v * math.sin(ang) * 0.3
                    z = oz - u * math.sin(ang) + v * math.cos(ang) * 0.6
                    y = h + 7 + dy + u * 0.12
                    edge = abs(v) > w - 0.8 or int(u) % 7 == 0
                    xi, yi, zi = int(x), int(y), int(z)
                    if 0 <= xi < X and 0 <= zi < Z and not m.c[xi, yi, zi]:
                        P.put(xi, yi, zi, WING_V if edge else WING, None if edge else WING_D)
    return kb_trim(m)


CRAWL, CRAWL_D, CRAWL_L = (204, 198, 182), (150, 144, 130), (228, 224, 210)


def cave_crawler():
    """A cave crawler: a pale, segmented thing the size of a dog, low on six splayed legs, its back in overlapping
    plates, long feelers, curved pincer jaws and small glowing eyes (lit)."""
    X, Y, Z = 56, 36, 84
    m = blank(X, Y, Z)
    P = Painter(m, 107)
    cx, z0 = X // 2, 40
    # segments, from the tail to the head, overlapping
    segs = [(-24, 4.5, 4.5), (-18, 6.5, 6), (-11, 8, 7), (-3, 9, 7.5), (5, 8.5, 7.5), (12, 7.5, 6.5)]
    for (dz, rx, ry) in segs:
        P.ellipsoid((cx, ry + 2, z0 + dz), (rx, ry, 4.6), CRAWL, CRAWL_D, CRAWL_L)
    xs, ys, zs = np.indices(m.shape)
    for (dz, rx, ry) in segs:                                                   # a dark trailing edge to each plate
        P.paint((m.c > 0) & (zs == z0 + dz - 4) & (ys > 4), CRAWL_D, (110, 106, 96))
    P.paint((m.c > 0) & (ys <= 3), CRAWL_D, (110, 106, 96))
    # the head: low, a pair of curved pincer jaws, eyes, feelers
    P.ellipsoid((cx, 7, z0 + 19), (6, 5, 4.5), CRAWL_L, CRAWL)
    for sd in (-1, 1):
        jointed(m, P, [(cx + sd * 3, 5, z0 + 22), (cx + sd * 6, 5, z0 + 27), (cx + sd * 2, 5, z0 + 31)],
                (1.6, 1.2, 0.5), (112, 92, 70), (80, 64, 48))
        for dy in (8, 9):
            p = surface(m, cx + sd * 3, dy, 0, 'z+')
            if p: glow(m, *p, CRAWLER_EYE)
        jointed(m, P, [(cx + sd * 2, 10, z0 + 21), (cx + sd * 7, 16, z0 + 28), (cx + sd * 12, 15, z0 + 38)],
                (0.9, 0.7, 0.5), CRAWL_D)
    # six splayed legs, knees high, from the middle segments
    for i, dz in enumerate((8, -1, -10)):
        for sd in (-1, 1):
            jointed(m, P, [(cx + sd * 6, 6, z0 + dz), (cx + sd * 15, 14, z0 + dz + 3 - i * 3),
                           (cx + sd * 22, 0.5, z0 + dz + 5 - i * 6)], (2, 1.6, 0.8), CRAWL, CRAWL_D, knob=CRAWL_D)
    # a pair of short tail spines
    for sd in (-1, 1):
        P.limb((cx + sd * 2, 5, z0 - 27), (cx + sd * 5, 6, z0 - 34), 1.2, 0.4, CRAWL_D)
    return kb_trim(m)


CRAB, CRAB_D, CRAB_L = (204, 86, 52), (140, 50, 30), (226, 124, 80)
CRAB_BELLY, CRAB_BELLY_D = (236, 200, 150), (206, 168, 120)
CRAB_TIP = (60, 30, 24)


def giant_crab():
    """A giant crab the size of a cart: a wide, low, knobbly shell, red above and pale below, a spiked front edge,
    eight jointed legs splayed out, two great claws held up in front with dark tips, and black eyes on stalks."""
    X, Y, Z = 110, 64, 100
    m = blank(X, Y, Z)
    P = Painter(m, 113)
    cx, z0 = X // 2, 44
    # the shell: wide and low, a pale belly beneath
    vball(m, P, (cx, 24, z0), (29, 11, 21), CRAB, CRAB_D, CRAB_L)
    xs, ys, zs = np.indices(m.shape)
    P.paint((m.c > 0) & (ys < 19), CRAB_BELLY, CRAB_BELLY_D)
    # knobs and ridges on top
    for (dx, dz, r) in ((-12, -6, 3), (12, -6, 3), (-6, 6, 2.5), (6, 6, 2.5), (0, -12, 3), (-20, 4, 2), (20, 4, 2)):
        s = surface(m, cx + dx, 0, z0 + dz, 'y+')
        if s: P.ellipsoid((s[0], s[1], s[2]), (r, r * 0.8, r), CRAB_D, CRAB, only_empty=True)
    P.paint((m.c > 0) & (ys > 30) & (abs(abs(xs - cx) - 8) < 1), CRAB_D, CRAB_TIP)
    # spikes along the front edge
    for dx in range(-24, 25, 6):
        s = surface(m, cx + dx, 26, 0, 'z+')
        if s: P.limb(s, (s[0] + dx * 0.08, s[1] + 2, s[2] + 4), 1.6, 0.4, CRAB_D, CRAB_TIP)
    # eye stalks with black eyes, mouthparts
    for sd in (-1, 1):
        P.limb((cx + sd * 5, 28, z0 + 17), (cx + sd * 6, 38, z0 + 20), 1.4, 1.2, CRAB, CRAB_D)
        P.ellipsoid((cx + sd * 6, 39.5, z0 + 20), (2, 2, 2), (24, 20, 20))
    P.ellipsoid((cx, 19, z0 + 20), (6, 3, 2), CRAB_BELLY_D, CRAB_D)
    # eight legs, four a side, jointed and splayed, the pale underside showing
    for i, dz in enumerate((10, 3, -5, -13)):
        for sd in (-1, 1):
            jointed(m, P, [(cx + sd * 24, 20, z0 + dz), (cx + sd * 38, 30, z0 + dz + 2 - i * 2),
                           (cx + sd * 46, 14, z0 + dz + 3 - i * 3), (cx + sd * 49, 0.6, z0 + dz + 4 - i * 4)],
                    (3.6, 3, 2.2, 0.8), CRAB, CRAB_D, CRAB_L, knob=CRAB_D)
    # the great claws: arms forward from the shell's front, up, and a big pincer each, tips dark
    for sd in (-1, 1):
        sh, el = (cx + sd * 18, 22, z0 + 16), (cx + sd * 26, 26, z0 + 26)
        P.limb(sh, el, 4.5, 4, CRAB, CRAB_D, CRAB_L)
        P.ellipsoid(el, (5, 5, 5), CRAB_D, CRAB)
        wr = (cx + sd * 22, 32, z0 + 34)
        P.limb(el, wr, 4.2, 4.6, CRAB, CRAB_D, CRAB_L)
        P.ellipsoid((wr[0], wr[1] + 2, wr[2] + 4), (7, 8, 7), CRAB, CRAB_D, CRAB_L)        # the palm
        P.limb((wr[0] + sd * 1, wr[1] + 6, wr[2] + 9), (wr[0], wr[1] + 9, wr[2] + 17), 3.4, 1.2, CRAB, CRAB_D)  # upper finger
        P.limb((wr[0], wr[1] + 9, wr[2] + 17), (wr[0] - sd, wr[1] + 7, wr[2] + 20), 1.2, 0.6, CRAB_TIP)
        P.limb((wr[0] - sd * 1, wr[1] - 2, wr[2] + 9), (wr[0], wr[1] + 1, wr[2] + 16), 2.8, 1, CRAB, CRAB_D)  # lower finger
        P.limb((wr[0], wr[1] + 1, wr[2] + 16), (wr[0], wr[1] + 3, wr[2] + 18), 1, 0.5, CRAB_TIP)
        P.paint((m.c > 0) & (abs(xs - wr[0]) < 8) & (ys < wr[1] - 2) & (zs > wr[2]), CRAB_BELLY_D, CRAB_BELLY)
    return kb_trim(m)



# ---- the swamp's and the cavern's horrors ---------------------------------------------------------------------

MUD, MUD_D, MUD_L = (92, 84, 64), (62, 56, 44), (118, 108, 82)
SLIME, SLIME_D, SLIME_L = (118, 92, 132), (86, 66, 100), (150, 120, 164)
REED, REED_D, REED_T = (128, 140, 66), (92, 104, 46), (140, 104, 62)
CLAW, CLAW_D = (48, 40, 36), (30, 26, 24)


def bog_horror():
    """A bog horror: a hunched heap of mud and violet slime taller than a man on stumpy legs, reeds and weed growing
    from its back, long arms dragging to the ground with hooked dark claws, a head thrust forward with a dripping
    jaw and green eyes, and a cold green lure of light hanging from its brow before its face (eyes and lure lit)."""
    X, Y, Z = 84, 112, 80
    m = blank(X, Y, Z)
    P = Painter(m, 127)
    cx, z0 = X // 2, 38
    # stumpy legs, the heap of a body, a hunched back
    for sd in (-1, 1):
        P.limb((cx + sd * 10, 26, z0), (cx + sd * 12, 6, z0 + 2), 8, 7.5, MUD, MUD_D, MUD_L)
        P.ellipsoid((cx + sd * 12, 4, z0 + 5), (8, 4.5, 9), MUD_D, CLAW)
    vball(m, P, (cx, 44, z0), (21, 22, 16), MUD, MUD_D, MUD_L)
    vball(m, P, (cx, 64, z0 - 4), (19, 14, 15), MUD, MUD_D, MUD_L)
    xs, ys, zs = np.indices(m.shape)
    # violet slime down the front and over the hunched back, dripping
    front = (m.c > 0) & (zs > z0 + 8) & (ys > 28) & (ys < 62) & (abs(xs - cx) < 13)
    P.paint(front, SLIME, SLIME_D, SLIME_L)
    P.paint((m.c > 0) & (ys > 66) & (zs < z0 + 2), SLIME, SLIME_D, SLIME_L)
    for i in range(14):
        x = cx - 16 + int(_noise(i, 1, 2, 5) * 32)
        s = surface(m, x, 60 - int(_noise(i, 3, 4, 5) * 26), 0, 'z+')
        if not s: continue
        for dy in range(2 + int(_noise(i, 5, 6, 5) * 8)):
            P.put(s[0], s[1] - dy, s[2] + (1 if dy > 2 else 0), SLIME_D, SLIME)
    # the head, thrust forward from under the hump, and its dripping jaw
    P.limb((cx, 64, z0 + 6), (cx, 66, z0 + 16), 9, 8, MUD, MUD_D, MUD_L)
    P.ellipsoid((cx, 66, z0 + 20), (10, 9, 8), MUD, MUD_D, MUD_L)
    P.ellipsoid((cx, 58, z0 + 22), (8, 3.5, 6), SLIME_D, SLIME)
    P.paint((m.c > 0) & (abs(ys - 61) < 1) & (zs > z0 + 22), DARK)                                # the mouth
    for dx in (-5, -2, 1, 4):
        P.put(cx + dx, 60, int(z0 + 27), BONE_D); P.put(cx + dx, 59, int(z0 + 26), SLIME_D)
        for dy in range(3 + abs(dx) % 3):
            P.put(cx + dx, 56 - dy, int(z0 + 25), SLIME_L, SLIME)
    for sd in (-1, 1):
        for (dx, dy) in ((3, 0), (4, 0), (3, 1), (4, 1)):
            s = surface(m, cx + sd * dx, 68 + dy, 0, 'z+')
            if s: glow(m, *s, BOG_LIGHT)
    # the lure: a reedy stalk up from the brow, arching forward and down, a glowing bulb before the face
    P.limb((cx, 74, z0 + 20), (cx, 84, z0 + 26), 1.4, 1.2, REED_D, REED)
    P.limb((cx, 84, z0 + 26), (cx, 82, z0 + 34), 1.2, 1, REED_D, REED)
    P.limb((cx, 82, z0 + 34), (cx, 72, z0 + 37), 1, 0.8, REED_D, REED)
    for dx in (-1, 0, 1):
        for dy in (-1, 0, 1):
            for dz in (-1, 0, 1):
                if abs(dx) + abs(dy) + abs(dz) <= 2: glow(m, cx + dx, 70 + dy, z0 + 37 + dz, BOG_LIGHT)
    # long arms from the shoulders, dragging, with hooked claws
    for sd in (-1, 1):
        sh = (cx + sd * 20, 58, z0 + 2)
        el = (cx + sd * 30, 34, z0 + 4)
        wr = (cx + sd * 32, 10, z0 + 8)
        P.ellipsoid(sh, (8, 8, 8), MUD, MUD_D, MUD_L)
        P.limb(sh, el, 7, 5.5, MUD, MUD_D, MUD_L)
        P.limb(el, wr, 5.5, 5, MUD, MUD_D, MUD_L)
        P.ellipsoid((wr[0], wr[1] - 2, wr[2] + 2), (6, 4, 6.5), MUD_D, MUD)
        for f in (-1, 0, 1):
            base = (wr[0] + f * 3, wr[1] - 3, wr[2] + 6)
            P.limb(base, (base[0] + f, 4, base[2] + 5), 1.6, 1.2, CLAW, CLAW_D)
            P.limb((base[0] + f, 4, base[2] + 5), (base[0] + f, 0.6, base[2] + 2), 1.2, 0.5, CLAW_D)
        # weed hanging from the arms
        for i in range(4):
            x = int(el[0] + sd * 4)
            z = int(el[2] - 3 + i * 2)
            for dy in range(4 + i):
                P.put(x, int(el[1]) - dy, z, REED_D, MUD_D)
    # reeds and weed growing from its back
    for i, (dx, dz, h) in enumerate(((-9, -12, 22), (-3, -16, 28), (4, -14, 24), (10, -10, 18), (0, -8, 16),
                                     (-12, -4, 14), (13, -3, 15))):
        s = surface(m, cx + dx, 0, z0 + dz, 'y+')
        if not s: continue
        tip = (s[0] + dx * 0.25, s[1] + h, s[2] - 3)
        P.limb(s, tip, 1.1, 0.6, REED, REED_D)
        if i % 2 == 0:
            P.ellipsoid(tip, (1.3, 2.6, 1.3), REED_T, (110, 80, 46))                               # a bulrush head
    return kb_trim(m)


WYRM, WYRM_D, WYRM_L = (110, 106, 124), (78, 76, 90), (140, 136, 152)
WYRM_BELLY, WYRM_BELLY_D = (170, 162, 152), (138, 130, 122)


def cave_wyrm():
    """A cave wyrm as big as a house: a long blind serpent coiled on the cavern floor, grey scaled hide and a pale
    belly, violet crystals growing out of its back, a rearing neck and a wedge of a head, eyeless, with a jaw full of
    bone teeth and a great crystal set in its skull (the crystals lit)."""
    X, Y, Z = 72, 84, 196
    m = blank(X, Y, Z)
    P = Painter(m, 131)
    cx, z0 = X // 2, 100
    # the body: a chain of segments from the tail, winding side to side, thickening, then the neck rearing up
    path = []
    n = 60
    for i in range(n + 1):
        t = i / n
        z = z0 - 94 + t * 130
        x = cx + 14 * math.sin(t * math.pi * 2.2) * (1 - t * 0.6)
        r = 3 + 13 * min(1, t * 1.6) - 2 * max(0, t - 0.75) * 4
        path.append((x, r, z))
    for (a, b) in zip(path, path[1:]):
        vlimb(m, P, (a[0], a[1] * 0.8, a[2]), (b[0], b[1] * 0.8, b[2]), a[1], b[1], WYRM, WYRM_D, WYRM_L)
    neck = [(path[-1][0], 10, path[-1][2]), (cx, 26, z0 + 44), (cx, 46, z0 + 54), (cx, 58, z0 + 64)]
    rad = [12, 12, 11, 10]
    for i in range(3):
        vlimb(m, P, neck[i], neck[i + 1], rad[i], rad[i + 1], WYRM, WYRM_D, WYRM_L)
    xs, ys, zs = np.indices(m.shape)
    # scales: a darker edge every few voxels along it; a pale belly underneath and up the neck's front
    P.paint((m.c > 0) & (((zs + ys // 2) % 5) == 0) & (ys > 4), WYRM_D, (60, 58, 70))
    P.paint((m.c > 0) & (ys <= 4), WYRM_BELLY, WYRM_BELLY_D)
    # the head: a long wedge, the lower jaw hanging open, teeth, no eyes (scarred hollows where they would be)
    vball(m, P, (cx, 62, z0 + 70), (12, 9, 12), WYRM, WYRM_D, WYRM_L)
    vlimb(m, P, (cx, 63, z0 + 74), (cx, 61, z0 + 92), 9, 5, WYRM, WYRM_D, WYRM_L)
    vlimb(m, P, (cx, 52, z0 + 70), (cx, 46, z0 + 88), 7, 4, WYRM_BELLY, WYRM_BELLY_D)
    xs, ys, zs = np.indices(m.shape)
    P.paint((m.c > 0) & (ys > 50) & (ys < 56) & (zs > z0 + 74), DARK)                              # the gape
    for i, zz in enumerate(range(int(z0 + 76), int(z0 + 92), 3)):
        for sd in (-1, 1):
            x = cx + sd * (5 - i // 2)
            P.put(x, 55, zz, BONE, BONE_D); P.put(x, 54, zz, BONE_D)                                # upper teeth
            P.put(x, 51, zz - 1, BONE, BONE_D); P.put(x, 52, zz - 1, BONE_D)                        # lower teeth
    for sd in (-1, 1):
        s = surface(m, cx + sd * 12, 65, z0 + 76, 'x+' if sd > 0 else 'x-')
        if s:
            for dz in (0, 1, 2): glow(m, s[0], s[1], s[2] + dz, (64, 60, 72))
    # the crystal in its skull, and crystals down its back, biggest over the coils
    crystal(m, (cx, 68, z0 + 70), (cx, 82, z0 + 66), 3.2, WYRM_CRYSTAL, WYRM_CRYSTAL_L)
    crystal(m, (cx - 3, 67, z0 + 68), (cx - 8, 76, z0 + 64), 1.8, WYRM_CRYSTAL, WYRM_CRYSTAL_L)
    crystal(m, (cx + 3, 67, z0 + 68), (cx + 7, 75, z0 + 63), 1.6, WYRM_CRYSTAL, WYRM_CRYSTAL_L)
    for i in range(8, n - 6, 5):
        x, r, z = path[i]
        s = surface(m, x, 0, z, 'y+')
        if not s: continue
        h = 4 + r * 0.6
        lean = 3 if (i // 5) % 2 else -3
        crystal(m, s, (s[0] + lean, s[1] + h, s[2] - 2), 1.2 + r * 0.1, WYRM_CRYSTAL, WYRM_CRYSTAL_L)
        if r > 12:
            crystal(m, (s[0] - lean, s[1] - 2, s[2] + 3), (s[0] - lean * 2, s[1] + h * 0.6, s[2] + 4), 1.2,
                    WYRM_CRYSTAL, WYRM_CRYSTAL_L)
    return kb_trim(m)


# ---- the dark power's spawn --------------------------------------------------------------------------------

BSTONE, BSTONE_D, BSTONE_L = (108, 94, 128), (76, 66, 94), (136, 122, 156)
BHIDE, BHIDE_D = (70, 58, 82), (50, 42, 60)


def cracks(m, x0, x1, y0, y1, side, n, seed, col=BLIGHT_VEIN, col_l=BLIGHT_VEIN_L):
    """Glowing violet cracks wandering over one face of the model: n zig-zag lines within the box given."""
    for k in range(n):
        x = x0 + (x1 - x0) * _noise(k, 1, seed, 3)
        y = y0 + (y1 - y0) * _noise(k, 2, seed, 3)
        pts = [(x, y, 0)]
        for j in range(4):
            x += (_noise(k, j, seed, 7) - 0.5) * 10
            y -= 3 + _noise(k, j, seed, 8) * 5
            pts.append((x, y, 0))
        vein(m, [(p[0], p[1], p[2]) if side[0] == 'z' else (0, p[1], p[0]) for p in pts], side, col, col_l)


def blight_brute():
    """A blight brute: a hunched hulk of black-violet stone as tall as a door, split by glowing violet cracks, long
    arms down to fists dragging on the ground, a shard of corrupt crystal through its back and ember eyes under a
    heavy brow (cracks, crystal and eyes lit)."""
    X, Y, Z = 104, 128, 76
    m = blank(X, Y, Z)
    P = Painter(m, 137)
    cx, z0 = X // 2, 36
    # legs, short and thick
    for sd in (-1, 1):
        vlimb(m, P, (cx + sd * 12, 44, z0), (cx + sd * 14, 8, z0 + 2), 9, 8.5, BSTONE, BSTONE_D, BSTONE_L)
        vball(m, P, (cx + sd * 14, 5, z0 + 5), (10, 5.5, 11), BSTONE_D, BHIDE)
    # the body and a great hunched back
    vball(m, P, (cx, 62, z0), (24, 26, 16), BSTONE, BSTONE_D, BSTONE_L)
    vball(m, P, (cx, 84, z0 - 6), (28, 16, 17), BHIDE, BHIDE_D, BSTONE_D)
    # the head, low and forward under a heavy brow
    vball(m, P, (cx, 86, z0 + 16), (10, 10, 9), BSTONE, BSTONE_D, BSTONE_L)
    P.ellipsoid((cx, 92, z0 + 21), (11, 3, 5), BHIDE, BHIDE_D)
    P.ellipsoid((cx, 78, z0 + 22), (8, 4, 5), BSTONE_D, BHIDE)                                        # the jaw
    for sd in (-1, 1):
        for dx in (3, 4, 5):
            for dy in (88, 89):
                s = surface(m, cx + sd * dx, dy, 0, 'z+')
                if s: glow(m, *s, BLIGHT_EYE)
    # long arms, dragging fists
    for sd in (-1, 1):
        sh, el, wr = (cx + sd * 30, 84, z0), (cx + sd * 40, 50, z0 + 2), (cx + sd * 42, 18, z0 + 6)
        vball(m, P, sh, (12, 11, 12), BHIDE, BHIDE_D, BSTONE_D)
        vlimb(m, P, sh, el, 9.5, 8, BSTONE, BSTONE_D, BSTONE_L)
        vlimb(m, P, el, wr, 8, 8.5, BSTONE, BSTONE_D, BSTONE_L)
        vball(m, P, (wr[0], 10, wr[2] + 2), (11, 10, 11), BHIDE, BHIDE_D, BSTONE_D)
        for f in (-1, 0, 1):                                                                     # knuckles
            P.ellipsoid((wr[0] + f * 6, 4, wr[2] + 11), (3, 3, 3), BSTONE, BSTONE_D)
    # cracks down the front, the flanks and the arms
    cracks(m, cx - 18, cx + 18, 50, 76, 'z+', 6, 1)
    cracks(m, cx - 20, cx + 20, 60, 90, 'z-', 5, 2)
    for sd, t in ((-1, 'x-'), (1, 'x+')):
        cracks(m, z0 - 8, z0 + 8, 40, 70, t, 3, 3 + sd)
    # a shard of corrupt crystal through its back
    crystal(m, (cx - 4, 82, z0 - 12), (cx - 8, 116, z0 - 22), 4, BLIGHT_VEIN, BLIGHT_VEIN_L)
    crystal(m, (cx + 6, 86, z0 - 14), (cx + 12, 106, z0 - 20), 2.4, BLIGHT_VEIN, BLIGHT_VEIN_L)
    crystal(m, (cx - 14, 88, z0 - 10), (cx - 20, 100, z0 - 14), 1.8, BLIGHT_VEIN, BLIGHT_VEIN_L)
    return kb_trim(m)


def blight_horror():
    """A blight horror: the dark power's own spawn, twice a man's height on four thick legs of black stone, a vast
    hide-covered body plated on the breast, a burning ember heart showing through it, violet veins down its flanks,
    a great head with a gaping maw of bone fangs and ember eyes, a crown of violet crystal and shards down its back
    (heart, eyes, veins and crystals lit)."""
    X, Y, Z = 96, 184, 140
    m = blank(X, Y, Z)
    P = Painter(m, 139)
    cx, z0 = X // 2, 66
    # four thick legs: elephantine, clawed
    for (dz, top) in ((24, 60), (-26, 56)):
        for sd in (-1, 1):
            vlimb(m, P, (cx + sd * 26, top, z0 + dz), (cx + sd * 28, 8, z0 + dz + 2), 11, 10, BSTONE, BSTONE_D, BSTONE_L)
            vball(m, P, (cx + sd * 28, 6, z0 + dz + 5), (12, 6.5, 13), BSTONE_D, BHIDE)
            for f in (-1, 0, 1):
                P.limb((cx + sd * 28 + f * 6, 4, z0 + dz + 15), (cx + sd * 28 + f * 7, 0.6, z0 + dz + 20), 2.2, 0.8, BONE_D, BONE)
    # the vast body
    vball(m, P, (cx, 82, z0 - 2), (40, 34, 46), BHIDE, BHIDE_D, BSTONE_D)
    vball(m, P, (cx, 100, z0 + 20), (36, 28, 26), BHIDE, BHIDE_D, BSTONE_D)
    xs, ys, zs = np.indices(m.shape)
    # breast plates of stone, the heart burning through a split between them
    plate = (m.c > 0) & (zs > z0 + 34) & (ys > 62) & (ys < 120)
    P.paint(plate, BSTONE, BSTONE_D, BSTONE_L)
    P.paint(plate & ((ys % 12) == 0), BSTONE_D, BHIDE_D)
    for y in range(78, 100):
        w = 4 - abs(y - 89) / 3
        for dx in range(-int(w), int(w) + 1):
            s = surface(m, cx + dx, y, 0, 'z+')
            if s:
                glow(m, *s, BLIGHT_EYE)
                if abs(dx) < w - 1: glow(m, s[0], s[1], s[2] - 1, BLIGHT_EYE)
    # the head: thrust forward from the shoulders, a gaping maw
    vball(m, P, (cx, 124, z0 + 44), (22, 20, 18), BSTONE, BSTONE_D, BSTONE_L)
    vball(m, P, (cx, 102, z0 + 52), (18, 7, 16), BONE_D, BONE)                                        # the lower jaw
    xs, ys, zs = np.indices(m.shape)
    P.paint((m.c > 0) & (ys > 108) & (ys < 116) & (zs > z0 + 50), DARK)                               # the gape
    for dx in range(-14, 15, 4):
        zf = surface(m, cx + dx, 112, 0, 'z+')
        if not zf: continue
        P.limb((cx + dx, 117, zf[2] - 1), (cx + dx, 109, zf[2]), 2.2, 0.6, BONE, BONE_D)              # fangs down
        P.limb((cx + dx + 2, 107, zf[2] - 2), (cx + dx + 2, 113, zf[2] - 1), 1.8, 0.5, BONE, BONE_D)  # and up
    for sd in (-1, 1):
        for dx in (7, 8, 9, 10):
            for dy in (130, 131, 132):
                s = surface(m, cx + sd * dx, dy, 0, 'z+')
                if s: glow(m, *s, BLIGHT_EYE)
        P.ellipsoid((cx + sd * 9, 135, z0 + 56), (7, 2, 4), BHIDE, BHIDE_D)                       # the brow
    # the crown of crystal, and shards down its back
    for (dx, dz, h, r) in ((0, 44, 44, 4), (-11, 40, 32, 3), (11, 40, 32, 3), (-18, 34, 22, 2.2), (18, 34, 22, 2.2)):
        s = surface(m, cx + dx, 0, z0 + dz, 'y+')
        if s: crystal(m, (s[0], s[1] - 2, s[2]), (s[0] + dx * 0.3, s[1] + h, s[2] - 4), r, BLIGHT_VEIN, BLIGHT_VEIN_L)
    for (dx, dz, h) in ((-10, 4, 26), (8, -6, 30), (-4, -20, 22), (12, -30, 16), (-14, -36, 14), (2, 16, 18)):
        s = surface(m, cx + dx, 0, z0 + dz, 'y+')
        if s: crystal(m, (s[0], s[1] - 2, s[2]), (s[0] + dx * 0.4, s[1] + h, s[2] - 6), 2.6, BLIGHT_VEIN, BLIGHT_VEIN_L)
    # veins down the flanks
    for sd, t in ((-1, 'x-'), (1, 'x+')):
        cracks(m, z0 - 36, z0 + 30, 66, 110, t, 6, 11 + sd)
    return kb_trim(m)



# ---- the dusk tree's warden --------------------------------------------------------------------------------

BARK, BARK_D, BARK_L = (124, 120, 138), (82, 80, 96), (152, 148, 164)
BARK_W = (110, 98, 104)
LEAF, LEAF_D, LEAF_L = (150, 92, 190), (108, 64, 146), (176, 124, 210)


def dusk_warden():
    """The Dusk Warden: a hulking husk of grey-violet bark and bone guarding the dusk tree, three times a man's
    height. Root-like legs splayed into the ground, a hollow trunk of a body split down the chest where ribs of bone
    show over a cyan glow, cyan veins of light in the bark's furrows, long branching arms ending in twig claws, a
    skull of bone for a face with cyan eyes, and a crown of dead antler-branches hung with violet leaves and glowing
    specks (veins, eyes and specks lit)."""
    X, Y, Z = 132, 224, 96
    m = blank(X, Y, Z)
    P = Painter(m, 149)
    cx, z0 = X // 2, 46
    # legs: thick, twisted, with roots spreading over the ground
    for sd in (-1, 1):
        vlimb(m, P, (cx + sd * 18, 80, z0), (cx + sd * 22, 40, z0 + 2), 13, 11, BARK, BARK_D, BARK_L)
        vlimb(m, P, (cx + sd * 22, 40, z0 + 2), (cx + sd * 24, 6, z0), 11, 12, BARK, BARK_D, BARK_W)
        for (dx, dz) in ((1, 1), (1, -1), (0, 1.4), (1.2, 0), (-0.4, 1.2)):
            P.limb((cx + sd * 24, 8, z0), (cx + sd * (24 + dx * 16), 1, z0 + dz * 16), 4, 1.5, BARK_D, BARK)
    # the body: a hollow trunk, broad at the shoulders, a little hunched
    vlimb(m, P, (cx, 76, z0), (cx, 150, z0 + 4), 24, 30, BARK, BARK_D, BARK_L)
    vball(m, P, (cx, 152, z0), (40, 16, 22), BARK, BARK_D, BARK_L)
    xs, ys, zs = np.indices(m.shape)
    # bark furrows: dark grooves running down, some lit cyan
    furrow = (m.c > 0) & ((((xs * 7 + zs * 3) // 5 + (ys // 23)) % 6) == 0)
    P.paint(furrow, BARK_D, (44, 42, 54))
    lit = np.argwhere(furrow & (((xs + ys // 9) % 17) == 0) & (ys > 20))
    for x, y, z in lit:
        if _noise(x, y, z, 31) < 0.45: glow(m, x, y, z, WARDEN_VEIN)
    # the split chest: a hollow glowing cyan, crossed by ribs of bone
    for y in range(96, 142):
        w = 9 * math.sin(math.pi * (y - 96) / 46)
        for dx in range(-int(w), int(w) + 1):
            s = surface(m, cx + dx, y, 0, 'z+')
            if not s: continue
            for d in range(6):
                m.c[s[0], s[1], s[2] - d] = 0
            glow(m, s[0], s[1], s[2] - 6, WARDEN_VEIN if (dx + y) % 3 else (180, 250, 255))
    for y in range(100, 140, 7):
        zl, zr = surface(m, cx - 11, y, 0, 'z+'), surface(m, cx + 11, y, 0, 'z+')
        if zl and zr:
            zc = (zl[2] + zr[2]) / 2
            P.limb((cx - 11, y, zc - 1), (cx, y - 2, zc + 1), 1.8, 1.4, BONE, BONE_D)
            P.limb((cx + 11, y, zc - 1), (cx, y - 2, zc + 1), 1.8, 1.4, BONE, BONE_D)
    # the head: a long skull of bone, thrust forward, cyan eyes, the bark of the neck behind it
    P.limb((cx, 156, z0 + 2), (cx, 170, z0 + 14), 11, 9, BARK, BARK_D, BARK_L)
    vball(m, P, (cx, 176, z0 + 20), (12, 12, 12), BONE, BONE_D, BONE_L)
    P.limb((cx, 172, z0 + 26), (cx, 166, z0 + 38), 8, 5, BONE, BONE_D, BONE_L)                        # the snout
    for sd in (-1, 1):
        for dx in (3, 4, 5, 6):
            for dy in (176, 177, 178):
                s = surface(m, cx + sd * dx, dy, 0, 'z+')
                if s:
                    glow(m, *s, WARDEN_VEIN)
        P.put(cx + sd * 2, 167, z0 + 42, DARK)                                                       # nostrils
    xs, ys, zs = np.indices(m.shape)
    P.paint((m.c > 0) & (abs(ys - 166) < 1) & (zs > z0 + 30), DARK)                                  # the mouth line
    for dz in range(int(z0 + 32), int(z0 + 42), 3):
        for sd in (-1, 1):
            P.put(cx + sd * 4, 165, dz, BONE_L); P.put(cx + sd * 4, 164, dz, BONE_D)
    # bone shards jutting from the shoulders
    for sd in (-1, 1):
        for (dz, h) in ((-6, 18), (4, 14)):
            s = surface(m, cx + sd * 40, 0, z0 + dz, 'y+')
            if s: P.limb(s, (s[0] + sd * 6, s[1] + h, s[2] - 4), 2.8, 0.6, BONE, BONE_D)
    # the crown: antler-branches up and out from the skull, violet leaves, glowing specks
    for sd in (-1, 1):
        a, b, c = (cx + sd * 6, 186, z0 + 16), (cx + sd * 18, 200, z0 + 10), (cx + sd * 30, 214, z0 + 4)
        P.limb(a, b, 3, 2.4, ANTLER, ANTLER_D)
        P.limb(b, c, 2.4, 1.2, ANTLER, ANTLER_D)
        for t in (b, c, (cx + sd * 10, 210, z0 + 18), (cx + sd * 40, 206, z0)):
            P.limb(b if t is not b else a, t, 1.6, 0.8, ANTLER, ANTLER_D)
            vball(m, P, t, (6, 4, 6), LEAF, LEAF_D, LEAF_L)
    # the arms: long, gnarled, hanging down to twig claws by its knees
    for sd in (-1, 1):
        sh, el, wr = (cx + sd * 40, 150, z0), (cx + sd * 50, 104, z0 + 4), (cx + sd * 52, 62, z0 + 14)
        vball(m, P, sh, (14, 13, 14), BARK, BARK_D, BARK_L)
        vlimb(m, P, sh, el, 11, 9, BARK, BARK_D, BARK_L)
        vlimb(m, P, el, wr, 9, 7, BARK, BARK_D, BARK_L)
        P.ellipsoid(wr, (8, 8, 8), BARK, BARK_D)
        for f in (-1, 0, 1):
            base = (wr[0] + f * 4, wr[1] - 4, wr[2] + 3)
            mid = (base[0] + f * 3, base[1] - 14, base[2] + 6)
            P.limb(base, mid, 2.2, 1.6, BARK_D, BARK)
            P.limb(mid, (mid[0], mid[1] - 10, mid[2] + 1), 1.6, 0.5, BONE_D, BONE)
        # a broken branch off the forearm with a few leaves
        P.limb(el, (el[0] + sd * 14, el[1] + 12, el[2] - 4), 2.4, 0.8, BARK_D, BARK)
        vball(m, P, (el[0] + sd * 14, el[1] + 12, el[2] - 4), (5, 3.5, 5), LEAF, LEAF_D, LEAF_L)
    # glowing specks on the leaves
    xs, ys, zs = np.indices(m.shape)
    leaves = np.isin(m.c, [i + 1 for i, c in enumerate(m.pal)
                           if c[2] > c[1] + 50 and c[0] > c[1] + 30 and c not in (WARDEN_SPECK,)])
    for x, y, z in np.argwhere(leaves & top_layer(m)):
        if _noise(x, y, z, 77) < 0.12: glow(m, x, y + 1, z, WARDEN_SPECK)
    return kb_trim(m)


MONSTERS = {
    'wolf': wild_wolf, 'boar': wild_boar, 'deer': deer, 'shade_stalker': shade_stalker, 'blight_hound': blight_hound,
    'giant_spider': giant_spider, 'giant_hornet': giant_hornet, 'cave_crawler': cave_crawler, 'giant_crab': giant_crab,
    'bog_horror': bog_horror, 'cave_wyrm': cave_wyrm, 'blight_brute': blight_brute, 'blight_horror': blight_horror,
    'dusk_warden': dusk_warden,
}


if __name__ == '__main__':
    import sys, os
    names = sys.argv[1:] or list(MONSTERS)
    kb.sheet([(n, MONSTERS[n]()) for n in names], '/tmp/mz/monsters.png', sides=('front', 'left', 'back'),
             scale=int(os.environ.get('S', 4)))
