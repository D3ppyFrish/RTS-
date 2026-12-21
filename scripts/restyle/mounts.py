"""The Orcs' beast mounts restyled (issue #303): the wolf rider, the tusker and the giant rider.

The rider on each is the Orcs' restyled spearman (orcs.py, itself one of Sawyer's Meshy Settlers made an orc) cut at
the waist and seated, his legs astride. The wolf and the boar are sculpted here voxel by voxel at the Meshy models'
own scale (a thirty-second of a block), in their noisy, hand-painted way: each voxel takes one of a few nearby
tones. The giant is Sawyer's own Meshy stone giant, saddled. Run through build.py.
"""
import os
import numpy as np
import kb
from orcs import BONE, BONE_D, HIDE, HIDE_D, LEATHER, LEATHER_D, IRON, IRON_D, RAG, RAG_D, ORC_SKIN, DARK, WOOD, WOOD_D

M = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models') + os.sep

# Wolf: a big dark-grey wolf, pale belly and muzzle, a darker back, amber eyes (lit in the game)
WOLF, WOLF_D, WOLF_P = (154, 148, 138), (106, 100, 94), (222, 214, 198)
WOLF_EYE = (255, 190, 60)
# Boar: dark bristly brown-black, a grey-pink snout
BOAR, BOAR_D, BOAR_L = (116, 88, 66), (78, 60, 46), (150, 120, 92)
BRISTLE = (40, 32, 28)
SNOUT, SNOUT_D = (170, 128, 116), (120, 84, 76)
BOAR_EYE = (255, 70, 30)
TEETH = (240, 232, 210)
GIANT_EYE = (255, 179, 64)


def blank(X, Y, Z):
    m = object.__new__(kb.Model)
    m.pal = []
    m.c = np.zeros((X, Y, Z), np.uint8)
    return m


def _noise(x, y, z, seed):
    """A cheap hash in 0..1 per voxel (deterministic), for the textures' speckle."""
    x, y, z = int(x), int(y), int(z)
    h = (x * 73856093) ^ (y * 19349663) ^ (z * 83492791) ^ (seed * 2654435761)
    h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((h ^ (h >> 16)) & 0xFFFF) / 65535.0


def _blob(x, y, z, seed, size=3):
    """Smooth-ish noise: the hash taken on a coarse lattice, so speckle comes in patches the size of a few voxels."""
    return _noise(x // size, y // size, z // size, seed)


class Painter:
    """Fills shapes into a model with a tone picked per voxel: mostly the base colour, with patches of a dark and a
    light tone and a little speckle, the way Meshy's textures look once turned into voxels."""

    def __init__(self, m, seed=1):
        self.m, self.seed = m, seed

    def tone(self, x, y, z, base, dark=None, light=None, patch=0.22):
        r = _blob(x, y, z, self.seed)
        col = base
        if dark is not None and r < patch: col = dark
        elif light is not None and r > 1 - patch * 0.7: col = light
        f = 1 + 0.07 * (int(_noise(x, y, z, self.seed + 7) * 3) - 1)   # three steps keep the palette small
        return tuple(min(255, max(0, round(v * f))) for v in col)

    def put(self, x, y, z, base, dark=None, light=None, only_empty=False):
        X, Y, Z = self.m.shape
        x, y, z = int(x), int(y), int(z)
        if not (0 <= x < X and 0 <= y < Y and 0 <= z < Z): return
        if only_empty and self.m.c[x, y, z]: return
        self.m.c[x, y, z] = self.m.colour(self.tone(x, y, z, base, dark, light))

    def ellipsoid(self, c, r, base, dark=None, light=None, only_empty=False):
        cx, cy, cz = c
        rx, ry, rz = r
        for x in range(int(cx - rx) - 1, int(cx + rx) + 2):
            for y in range(int(cy - ry) - 1, int(cy + ry) + 2):
                for z in range(int(cz - rz) - 1, int(cz + rz) + 2):
                    if ((x + 0.5 - cx) / rx) ** 2 + ((y + 0.5 - cy) / ry) ** 2 + ((z + 0.5 - cz) / rz) ** 2 <= 1:
                        self.put(x, y, z, base, dark, light, only_empty)
        return self

    def limb(self, a, b, r0, r1, base, dark=None, light=None, only_empty=False):
        """A tapered capsule from a (radius r0) to b (radius r1)."""
        a, b = np.array(a, float), np.array(b, float)
        d = b - a
        L2 = max(1e-6, d @ d)
        lo = np.floor(np.minimum(a, b) - max(r0, r1) - 1).astype(int)
        hi = np.ceil(np.maximum(a, b) + max(r0, r1) + 1).astype(int)
        for x in range(lo[0], hi[0] + 1):
            for y in range(lo[1], hi[1] + 1):
                for z in range(lo[2], hi[2] + 1):
                    p = np.array((x + 0.5, y + 0.5, z + 0.5))
                    t = min(1, max(0, (p - a) @ d / L2))
                    q = a + t * d
                    if np.sum((p - q) ** 2) <= (r0 + (r1 - r0) * t) ** 2:
                        self.put(x, y, z, base, dark, light, only_empty)
        return self

    def paint(self, sel, base, dark=None, light=None):
        """Repaint the voxels a boolean grid picks."""
        for x, y, z in zip(*np.nonzero(sel)):
            self.put(x, y, z, base, dark, light)
        return self


# ---- the seated orc -----------------------------------------------------------------------------------------

RIDER_HIP = 13          # the restyled spearman's tunic ends here: below are his legs
RIDER_CX, RIDER_CZ = 18, 14   # the middle of his body


def rider(couched=False):
    """The Orcs' restyled spearman from the waist up (his own legs gone; the seated ones are drawn on the mount)."""
    from orcs import orc_spearman
    r = orc_spearman()
    r.c[:, :RIDER_HIP, :] = 0
    if couched:
        r.c[:7, :, :] = 0   # his upright spear goes: the tusker's is couched for the charge
    return r


def seat(m, r, hip, cz, half_width, P, couched_spear=None):
    """Paste the rider into the mount with his hips at (the middle of the mount's x, `hip`, `cz`), and draw his legs
    astride: thighs out over the flanks (`half_width` from the middle), shins hanging, hide-wrapped feet."""
    X, Y, Z = m.shape
    cx = X // 2
    ox, oy, oz = cx - RIDER_CX, hip - RIDER_HIP, cz - RIDER_CZ
    for x, y, z in zip(*np.nonzero(r.c)):
        X2, Y2, Z2 = x + ox, y + oy, z + oz
        if 0 <= X2 < X and 0 <= Y2 < Y and 0 <= Z2 < Z:
            m.c[X2, Y2, Z2] = m.colour(r.pal[r.c[x, y, z] - 1])
    for sd in (-1, 1):
        hx = cx + sd * 5
        kx = cx + sd * (half_width + 3)
        P.limb((hx, hip + 2, cz), (kx, hip - 3, cz + 7), 4.2, 3.8, HIDE_D, LEATHER_D)                 # thigh, hide breeches
        P.limb((kx, hip - 3, cz + 7), (kx + sd, hip - 15, cz + 4), 3.4, 3.0, ORC_SKIN, (96, 124, 52))  # bare green shin
        P.limb((kx, hip - 6, cz + 6), (kx + sd * 0.5, hip - 9, cz + 5.5), 3.8, 3.6, LEATHER, LEATHER_D)  # leather wrap
        P.ellipsoid((kx + sd, hip - 16.5, cz + 6), (3.2, 2.4, 4.6), HIDE, HIDE_D)                     # hide-wrapped foot
    if couched_spear:
        # a long spear couched under the right arm, levelled past the beast's head, bone tipped
        sx, sy, z0, z1 = cx - 13, hip + 10, cz - 18, couched_spear
        P.limb((sx, sy - 2, z0), (sx, sy, z1), 1.2, 1.2, WOOD, WOOD_D)
        P.limb((sx, sy, z1 - 1), (sx, sy, z1 + 9), 2.4, 0.4, BONE, BONE_D)
        P.limb((sx, sy - 1, cz + 4), (sx, sy - 0.6, cz + 8), 1.7, 1.7, LEATHER, LEATHER_D)          # the grip
        for i in range(5):                                                                    # a red rag tied behind the head
            P.put(sx, sy - 2 - i, z1 - 6 + (i // 2), RAG, RAG_D)
            P.put(sx, sy - 2 - i, z1 - 5 + (i // 2), RAG, RAG_D)
    return m


# ---- the wolf -----------------------------------------------------------------------------------------------

def wolf(m, P, cx, z0, k=1.0, W=1.0, coat=(WOLF, WOLF_D, WOLF_P), back=BRISTLE, eye=WOLF_EYE, muzzle=None):
    """A wolf sculpted into m facing +z, its middle at (cx, z0) and its paws on y 0: `k` times the wild wolf's size,
    `W` times as broad. coat: the base, dark and pale tones (belly, throat and muzzle pale, a dark stripe down the
    back in `back`), amber eyes (lit in the game). Returns its placing function p(x, y, z) and scale r(v)."""
    WOLF, WOLF_D, WOLF_P = coat
    BRISTLE = back
    WOLF_EYE = eye
    X, Y, Z = m.shape

    def p(x, y, z): return (cx + x * k * (W if abs(x) > 0 else 1), y * k, z0 + z * k)

    def r(v): return v * k

    # body: chest, barrel, haunches, the neck and a thick ruff
    P.ellipsoid(p(0, 19, -1), (r(6) * W, r(6.2), r(12)), WOLF, WOLF_D, WOLF_P)
    P.ellipsoid(p(0, 19.5, 7.5), (r(6.6) * W, r(7.2), r(6)), WOLF, WOLF_D, WOLF_P)
    P.ellipsoid(p(0, 19, -10), (r(6.2) * W, r(6.5), r(6)), WOLF, WOLF_D, WOLF_P)
    P.limb(p(0, 21, 9), p(0, 26, 14), r(5.2), r(4.6), WOLF, WOLF_D, WOLF_P)
    P.ellipsoid(p(0, 22.5, 11), (r(7) * W, r(6.5), r(4.6)), WOLF, WOLF_D, WOLF_P)
    # pale belly and throat, a dark stripe down the back
    xs, ys, zs = np.indices(m.shape)
    full = m.c > 0
    P.paint(full & (ys < r(15)) & (zs > z0 - r(16)) & (zs < z0 + r(14)), WOLF_P, muzzle or (176, 170, 156))
    P.paint(full & (ys > r(24)) & (abs(xs - cx) <= r(2.6)) & (zs < z0 + r(8)), WOLF_D, BRISTLE)
    # head: skull, cheeks, a long muzzle with a pale jaw, a black nose and a dark mouth
    P.ellipsoid(p(0, 27, 16.5), (r(4.8) * 1.1, r(4.6), r(5.2)), WOLF, WOLF_D)
    for sd in (-1, 1):
        P.ellipsoid((cx + sd * r(2.8) * 1.1, r(25.5), z0 + r(18)), (r(2.4), r(2.4), r(2.6)), WOLF_P, muzzle or (176, 170, 156))
    P.limb(p(0, 25.8, 19.5), p(0, 24.8, 26.5), r(2.9), r(2.1), WOLF, WOLF_D)
    sel = (m.c > 0) & (ys < r(24.6)) & (ys >= r(22)) & (zs > z0 + r(19))
    P.paint(sel, WOLF_P)
    P.paint((m.c > 0) & (abs(ys - r(23.6)) < 0.8) & (zs > z0 + r(20)), DARK)                 # mouth
    for sd in (-1, 1):                                                                       # fangs
        P.put(int(cx + sd * r(1.8)), int(r(23)), int(z0 + r(25.5)), TEETH)
    P.ellipsoid(p(0, 25.7, 27.2), (r(1.5), r(1.2), r(1.2)), DARK)                           # nose
    for sd in (-1, 1):
        ex = int(round(cx + sd * r(2.5)))
        for x in (ex, ex + sd):
            zf = max(z for z in range(Z) if m.c[x, int(r(28.2)), z]) if m.c[x, int(r(28.2)), :].any() else int(z0 + r(21))
            m.c[x, int(r(28.2)), zf] = m.colour(WOLF_EYE)
            m.c[x, int(r(28.2)) + 1, zf] = m.colour(WOLF_D)                                  # a heavy brow over it
        P.limb(p(sd * 2.8, 30.5, 15.5), p(sd * 3.6, 35.5, 15), r(2.1), r(0.5), WOLF, WOLF_D)  # ears
        P.limb(p(sd * 2.8, 31, 16.4), p(sd * 3.5, 34, 16.2), r(1), r(0.4), DARK)
    # legs: long forelegs, bent hind legs, dark paws
    for sd in (-1, 1):
        P.limb(p(sd * 4, 18, 9), p(sd * 4, 8, 10), r(2.9), r(2.2), WOLF, WOLF_D)
        P.limb(p(sd * 4, 8, 10), p(sd * 4, 1.5, 10.5), r(2.1), r(1.8), WOLF, WOLF_D)
        P.ellipsoid(p(sd * 4, 1.4, 11.7), (r(2.3), r(1.4), r(2.8)), WOLF_D, BRISTLE)
        P.ellipsoid(p(sd * 4, 16, -11), (r(3.2), r(5), r(4.5)), WOLF, WOLF_D)
        P.limb(p(sd * 4, 15, -11), p(sd * 4, 8, -14), r(3.4), r(2.1), WOLF, WOLF_D)
        P.limb(p(sd * 4, 8, -14), p(sd * 4, 1.5, -12), r(2), r(1.8), WOLF, WOLF_D)
        P.ellipsoid(p(sd * 4, 1.4, -11), (r(2.3), r(1.4), r(2.8)), WOLF_D, BRISTLE)
    # bushy tail, darker at the tip
    P.limb(p(0, 22, -16), p(0, 16, -24), r(2.9), r(2.4), WOLF, WOLF_D, WOLF_P)
    P.limb(p(0, 16, -24), p(0, 11, -27), r(2.4), r(1.2), WOLF_D, BRISTLE)
    return p, r


def wolf_rider():
    """A big dark wolf (one and a half times the wild ones), a blood-red cloth and a saddle on its back, a red collar
    with iron studs, and the Orcs' spearman astride it with his spear upright."""
    k = 1.45
    W = 1.25   # broader than the wild wolf, to carry an orc
    X, Y, Z = 64, 112, 96
    m = blank(X, Y, Z)
    P = Painter(m, 31)
    cx, z0 = X // 2, 44          # the wolf's middle (its origin in the sculpt) sits at z = z0
    p, r = wolf(m, P, cx, z0, k, W)
    xs, ys, zs = np.indices(m.shape)
    # a red collar with iron studs
    zc = z0 + r(13.2)
    ring = (m.c > 0) & (abs(zs - zc + (ys - r(24.3)) * 0.4) <= 1.2) & (ys > r(18)) & (ys < r(30))
    P.paint(ring, RAG, RAG_D)
    for sd in (-1, 1):
        P.ellipsoid(p(sd * 4.6, 24.4, 13.4), (1.4, 1.4, 1.4), IRON, IRON_D)
    # a blood-red cloth down the flanks with a bone-fringed hem, a leather saddle
    back = (m.c > 0) & (ys >= r(20)) & (zs > z0 - r(8)) & (zs < z0 + r(5))
    P.paint(back, RAG, RAG_D)
    hem = (m.c > 0) & (abs(ys - r(20)) < 1) & (zs > z0 - r(8)) & (zs < z0 + r(5)) & ((zs % 4) == 0)
    P.paint(hem, BONE, BONE_D)
    top = int(r(26))
    P.ellipsoid((cx, top, z0 - r(1.5)), (r(5) * W, r(1.6), r(5.6)), LEATHER, LEATHER_D)
    P.ellipsoid((cx, top + 1, z0 - r(7)), (r(4.4) * W, r(2), r(1.4)), LEATHER_D)          # the saddle's cantle
    seat(m, rider(), hip=top + 1, cz=int(z0 - r(1.5)), half_width=int(r(6.6) * W), P=P)
    return kb_trim(m)


# ---- the boar -----------------------------------------------------------------------------------------------

def boar(m, P, cx, z0, long_tusks=True):
    """A black-brown boar sculpted into m facing +z, its middle at (cx, z0) and its hooves on y 0: a great shoulder
    hump, a wedge of a head, small red eyes (lit in the game), tusks and a bristling mane down the spine. Returns the
    grid's x, y, z index arrays."""
    X, Y, Z = m.shape
    # body: a great shoulder hump falling away to lean haunches
    P.ellipsoid((cx, 22, z0 - 2), (14, 11, 23), BOAR, BOAR_D, BOAR_L)
    P.ellipsoid((cx, 26, z0 + 9), (14.5, 12, 12), BOAR, BOAR_D, BOAR_L)
    P.ellipsoid((cx, 20, z0 - 17), (12, 10, 9), BOAR, BOAR_D, BOAR_L)
    # head: a wedge sloping down to the snout
    P.ellipsoid((cx, 22, z0 + 24), (10, 10, 9), BOAR, BOAR_D, BOAR_L)
    P.limb((cx, 20, z0 + 27), (cx, 15, z0 + 38), 7.5, 5, BOAR, BOAR_D)
    P.ellipsoid((cx, 14.5, z0 + 40), (5.2, 4.4, 1.6), SNOUT, SNOUT_D)                        # the snout's disc
    for sd in (-1, 1):
        P.put(cx + sd * 2, 14, z0 + 41, DARK); P.put(cx + sd * 2, 15, z0 + 41, DARK)          # nostrils
    P.limb((cx, 12, z0 + 28), (cx, 11, z0 + 37), 4, 3.2, BOAR_D)                              # lower jaw
    # tusks: from the jaw, out, forward and curving up past the snout (a wild boar's short, a war boar's grown long)
    for sd in (-1, 1):
        if long_tusks:
            P.limb((cx + sd * 4.5, 12, z0 + 35), (cx + sd * 7.5, 15, z0 + 41), 1.8, 1.5, BONE, BONE_D)
            P.limb((cx + sd * 7.5, 15, z0 + 41), (cx + sd * 8.5, 22, z0 + 44), 1.5, 1.0, BONE, BONE_D)
            P.limb((cx + sd * 8.5, 22, z0 + 44), (cx + sd * 7.5, 26, z0 + 43), 1.0, 0.5, BONE_D)
        else:
            P.limb((cx + sd * 4.5, 12, z0 + 35), (cx + sd * 6.5, 15, z0 + 40), 1.6, 1.2, BONE, BONE_D)
            P.limb((cx + sd * 6.5, 15, z0 + 40), (cx + sd * 6.5, 19, z0 + 41), 1.2, 0.5, BONE_D)
    # eyes, small, mean and red (lit in the game), deep under the brow
    xs, ys, zs = np.indices(m.shape)
    for sd in (-1, 1):
        ex, ey = cx + sd * 6, 24
        zf = max(z for z in range(Z) if m.c[ex, ey, z])
        m.c[ex, ey, zf] = m.colour(BOAR_EYE)
        m.c[ex - sd, ey, zf] = m.colour(BOAR_EYE)
    # ears, laid back
    for sd in (-1, 1):
        P.limb((cx + sd * 7, 30, z0 + 20), (cx + sd * 10, 35, z0 + 15), 2.4, 0.8, BOAR, BOAR_D)
    # short thick legs with dark hooves
    for sd in (-1, 1):
        for (zl, top) in ((z0 + 13, 20), (z0 - 15, 17)):
            P.limb((cx + sd * 8, top, zl), (cx + sd * 8, 5, zl + 1), 4.8, 3.4, BOAR, BOAR_D)
            P.limb((cx + sd * 8, 5, zl + 1), (cx + sd * 8, 2, zl + 2), 3.4, 3.2, BRISTLE, DARK)
            P.put(cx + sd * 8, 0, zl + 4, DARK); P.put(cx + sd * 8, 1, zl + 4, DARK)
    # a thin tail with a tuft
    P.limb((cx, 25, z0 - 25), (cx, 18, z0 - 29), 1.2, 1, BOAR_D)
    P.ellipsoid((cx, 17, z0 - 29.5), (1.8, 2.4, 1.8), BRISTLE)
    # a bristling mane down the spine, tallest over the shoulders
    for z in range(z0 - 18, z0 + 24):
        col = m.c[cx, :, z]
        if not col.any(): continue
        y = np.nonzero(col)[0].max()
        h = int(1 + 4 * max(0, 1 - abs(z - (z0 + 10)) / 22) + (_noise(cx, 0, z, 5) > 0.5))
        for dx in (-1, 0, 1):
            for dy in range(1, h + (1 if dx == 0 else 0)):
                P.put(cx + dx, y + dy, z, BRISTLE, DARK)
    return np.indices(m.shape)


def tusker():
    """A huge black-brown war boar, its tusks grown long and curving up, a bone plate over its brow for the charge,
    a bristling mane, a blood-red hide cloth with bone spikes, and the Orcs' spearman astride it with his spear
    couched low ahead for the charge."""
    X, Y, Z = 68, 96, 112
    m = blank(X, Y, Z)
    P = Painter(m, 47)
    cx, z0 = X // 2, 50
    xs, ys, zs = boar(m, P, cx, z0)
    # a bone plate over the brow and down the nose ridge, riveted with iron
    plate = (m.c > 0) & (ys >= 25) & (ys <= 31) & (zs >= z0 + 26) & (abs(xs - cx) <= 5)
    P.paint(plate, BONE, BONE_D)
    P.limb((cx, 23, z0 + 31), (cx, 19, z0 + 36), 2.6, 2, BONE, BONE_D, only_empty=True)
    for sd in (-1, 1):
        P.put(cx + sd * 3, 29, max(z for z in range(Z) if m.c[cx + sd * 3, 29, z]) , IRON_D)
    # a blood-red hide cloth over the back, a bone-studded hem, and a leather saddle behind the mane
    back = (m.c > 0) & (ys >= 21) & (zs >= z0 - 12) & (zs <= z0 + 6)
    cloth = back & ~((abs(xs - cx) <= 1) & (ys >= 33))
    P.paint(cloth, RAG, RAG_D)
    hem = (m.c > 0) & (abs(ys - 21) < 1) & (zs >= z0 - 12) & (zs <= z0 + 6)
    P.paint(hem, HIDE_D)
    for sd in (-1, 1):
        for zz in (z0 - 9, z0 - 3, z0 + 3):
            x = cx + sd * 13
            y = 24
            while 0 < x < X - 1 and m.c[x, y, zz]: x += sd
            P.limb((x - sd, y, zz), (x + sd * 2, y + 2, zz), 1.2, 0.4, BONE, BONE_D)              # bone spikes
    top = max(np.nonzero(m.c[cx, :, z0 - 3])[0])
    P.ellipsoid((cx, top, z0 - 3), (7, 1.8, 6.5), LEATHER, LEATHER_D)
    P.ellipsoid((cx, top + 1, z0 - 9), (6, 2.2, 1.6), LEATHER_D)
    seat(m, rider(couched=True), hip=top + 1, cz=z0 - 3, half_width=14, P=P, couched_spear=z0 + 50)
    return kb_trim(m)


# ---- the giant ----------------------------------------------------------------------------------------------

def giant_rider():
    """Sawyer's Meshy stone giant, beaten and saddled: a blood-red hide cloth across its upper back with a bone-studded
    hem, iron chains hung from its shoulders, a red rag about its brow, and the Orcs' spearman perched behind its
    head, goading it with his spear."""
    m = kb.Model(M + 'lowpoly/stone_giant.vox.gz').grow(ny1=62, nz0=4)
    X, Y, Z = m.shape
    P = Painter(m, 53)
    xs, ys, zs = np.indices(m.shape)
    cx = 85
    # the cloth over the shoulders and upper back, behind the head
    cloth = (m.c > 0) & (ys >= 166) & (zs <= 26) & (abs(xs - cx) <= 34)
    P.paint(cloth, RAG, RAG_D)
    hem = (m.c > 0) & (abs(ys - 166) < 1.5) & (zs <= 26) & (abs(xs - cx) <= 34)
    P.paint(hem, HIDE_D)
    for x in range(cx - 32, cx + 33, 8):
        zz = 4 + 4
        col = np.nonzero(m.c[x, 166, :])[0]
        if len(col):
            z = col.min()
            P.limb((x, 166, z), (x, 164, z - 3), 1.4, 0.5, BONE, BONE_D)
    # a red rag tied round its brow, its ends trailing behind
    for y in (191, 192):
        band = np.zeros(m.shape, bool)
        band[:, y, :] = True
        P.paint(band & (m.c > 0) & (abs(xs - cx) <= 15), RAG, RAG_D)
    P.limb((cx + 4, 191, 22), (cx + 8, 183, 16), 1.3, 1.1, RAG, RAG_D)
    P.limb((cx - 2, 191, 22), (cx - 5, 185, 15), 1.3, 1.1, RAG, RAG_D)
    # iron chains looped from the shoulders
    for sd in (-1, 1):
        for i in range(14):
            t = i / 13
            x = int(cx + sd * (22 + 16 * t))
            y = int(172 - 18 * (1 - (2 * t - 1) ** 2))
            col = np.nonzero(m.c[x, y, :])[0]
            if not len(col): continue
            z = col.max() + 1
            P.put(x, y, z, IRON if i % 2 else IRON_D)
            P.put(x, y + 1, z, IRON_D if i % 2 else IRON)
    # its eyes glow as the wild giants' do (lit in the game; the same boxes Sculpted.cs lights on stone_giant)
    for x0 in (79, 86):
        m.c[x0:x0 + 4, 182:187, 51:55] = m.colour(GIANT_EYE)
    # the saddle and its rider, behind the head
    top = max(np.nonzero(m.c[cx, :, 12])[0])
    P.ellipsoid((cx, top, 12), (8, 2, 6), LEATHER, LEATHER_D)
    seat(m, rider(), hip=top + 1, cz=12, half_width=12, P=P)
    return kb_trim(m)


def kb_trim(m, pad=1):
    from orcs import trim
    return trim(m, pad)


MOUNTS = {'wolf_rider': wolf_rider, 'tusker': tusker, 'giant_rider': giant_rider}


if __name__ == '__main__':
    import sys
    names = sys.argv[1:] or list(MOUNTS)
    kb.sheet([(n, MOUNTS[n]()) for n in names], '/tmp/mz/mounts.png', sides=('front', 'left', 'back'), scale=4)
