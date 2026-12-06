"""The Deepfolk's hive insects restyled (issue #303): the skitterling, the spitter and the burrower.

The Deepfolk have no people to kitbash from Sawyer's models, so each insect is sculpted here voxel by voxel at the
Meshy models' own scale (a thirty-second of a block) with mounts.py's Painter, in their noisy, hand-painted way: each
voxel takes one of a few nearby tones. Brown-black chitin (lighter than the old block models' so it reads in the
game), banded segments, a violet sheen on the back plates for the crystal deeps they come from, bone-tipped claws and
amber eyes (lit in the game). Each faces +z, like Sawyer's models. Run through build.py.
"""
import numpy as np
import kb
from mounts import blank, Painter, _noise, kb_trim

CHITIN, CHITIN_D, CHITIN_L = (156, 124, 102), (110, 88, 74), (196, 164, 134)
SHEEN, SHEEN_D, SHEEN_L = (140, 116, 206), (104, 86, 166), (182, 162, 236)   # the back plates' violet sheen
BONE, BONE_D = (232, 222, 192), (186, 172, 140)
HIVE_EYE = (255, 178, 38)
SAC, SAC_D, SAC_L = (122, 146, 50), (88, 108, 34), (160, 186, 70)
ACID, ACID_L = (178, 255, 64), (226, 255, 150)                             # glowing (lit in the game)
DARK = (70, 56, 50)


def _segments(m, P, z_from, z_to, step, xs, ys, zs, base=CHITIN_D, dark=DARK, below=None):
    """Darker bands across a body every `step` voxels along z, so it reads as segmented."""
    sel = (m.c > 0) & (zs >= z_from) & (zs <= z_to) & (((zs - z_from) % step) == 0)
    if below is not None: sel &= ys <= below
    P.paint(sel, base, dark)


def _plates(m, P, z_from, z_to, y_min, xs, ys, zs, cx, half):
    """The violet back plates: the top of the body between z_from and z_to, above y_min, within `half` of the middle."""
    P.paint((m.c > 0) & (zs >= z_from) & (zs <= z_to) & (ys >= y_min) & (abs(xs - cx) <= half), SHEEN, SHEEN_D, SHEEN_L)


def _eyes(m, cx, y, x_off, w=2, h=2):
    """Compound eyes on either side of the face: the frontmost voxels of a small patch, amber."""
    X, Y, Z = m.shape
    for sd in (-1, 1):
        for x in range(cx + sd * x_off, cx + sd * (x_off + w), sd):
            for yy in range(y, y + h):
                col = np.nonzero(m.c[x, yy, :])[0]
                if len(col): m.c[x, yy, col.max()] = m.colour(HIVE_EYE)


def _leg(P, hip, knee, foot, r=(2.2, 1.8, 1.2), col=CHITIN_D, dark=DARK):
    """A jointed insect leg: thigh up and out to the knee, shin down to a bone-tipped foot."""
    P.limb(hip, knee, r[0], r[1], col, dark)
    P.limb(knee, foot, r[1], r[2], col, dark)
    P.ellipsoid(knee, (r[1] + 0.6, r[1] + 0.6, r[1] + 0.6), CHITIN, CHITIN_D)   # a knobbed joint
    P.put(int(foot[0]), int(foot[1]), int(foot[2]), BONE_D)


def _glow(m, x, y, z, col):
    """A voxel of a lit colour, exact (the Painter's tones would vary it, and the game lights only the exact colour)."""
    X, Y, Z = m.shape
    if 0 <= x < X and 0 <= y < Y and 0 <= z < Z: m.c[x, y, z] = m.colour(col)


def _antenna(P, base, mid, tip):
    P.limb(base, mid, 1.0, 0.8, CHITIN_D, DARK)
    P.limb(mid, tip, 0.8, 0.5, CHITIN_D, DARK)


# ---- the skitterling ----------------------------------------------------------------------------------------

def skitterling():
    """A lean, low hive insect the size of a dog on six splayed legs, a banded abdomen behind, and a pair of bone
    sickle claws raised high in front of its head like a mantis."""
    X, Y, Z = 48, 40, 70
    m = blank(X, Y, Z)
    P = Painter(m, 61)
    cx, z0 = X // 2, 34
    # abdomen, waist, thorax and head
    P.ellipsoid((cx, 13, z0 - 17), (8.5, 7.5, 12), CHITIN, CHITIN_D, CHITIN_L)
    P.limb((cx, 12, z0 - 6), (cx, 13, z0 - 2), 3.2, 3.6, CHITIN_D, DARK)
    P.ellipsoid((cx, 13.5, z0 + 3), (6.5, 6, 7.5), CHITIN, CHITIN_D, CHITIN_L)
    P.ellipsoid((cx, 15, z0 + 13.5), (5.6, 5, 5), CHITIN, CHITIN_D, CHITIN_L)
    xs, ys, zs = np.indices(m.shape)
    _segments(m, P, z0 - 27, z0 - 8, 4, xs, ys, zs)
    _plates(m, P, z0 - 25, z0 - 9, 17, xs, ys, zs, cx, 6)
    _plates(m, P, z0 - 2, z0 + 8, 17, xs, ys, zs, cx, 4)
    P.paint((m.c > 0) & (ys <= 8) & (zs < z0 + 9), CHITIN_D, DARK)                           # a darker underside
    # a stinger at the abdomen's tip
    P.limb((cx, 12, z0 - 28), (cx, 9, z0 - 32), 1.8, 0.5, BONE, BONE_D)
    # mandibles closing in front of the mouth, bone tipped
    for sd in (-1, 1):
        P.limb((cx + sd * 3, 12, z0 + 17), (cx + sd * 3.5, 11, z0 + 20), 1.4, 1.1, CHITIN_D, DARK)
        P.limb((cx + sd * 3.5, 11, z0 + 20), (cx + sd * 1, 11, z0 + 22), 1.1, 0.6, BONE, BONE_D)
    _eyes(m, cx, 16, 3, w=2, h=2)
    for sd in (-1, 1):
        _antenna(P, (cx + sd * 2, 19, z0 + 15), (cx + sd * 4, 25, z0 + 19), (cx + sd * 7, 27, z0 + 25))
    # the sickle claws, raised: upper arm up and forward from the thorax, a bone blade curving down and in
    for sd in (-1, 1):
        sh, el = (cx + sd * 5, 16, z0 + 7), (cx + sd * 8, 27, z0 + 11)
        P.limb(sh, el, 2.4, 2.0, CHITIN, CHITIN_D)
        P.ellipsoid(el, (2.6, 2.6, 2.6), CHITIN_D, DARK)
        P.limb(el, (cx + sd * 8, 31, z0 + 17), 2.0, 1.6, CHITIN, CHITIN_D)
        P.limb((cx + sd * 8, 31, z0 + 17), (cx + sd * 7.5, 27, z0 + 23), 1.6, 1.2, BONE, BONE_D)
        P.limb((cx + sd * 7.5, 27, z0 + 23), (cx + sd * 6.5, 21, z0 + 24), 1.2, 0.5, BONE, BONE_D)
        for i in range(3):                                                                    # serrations
            P.put(int(cx + sd * 7.5), 29 - i * 2, z0 + 20 + i, BONE_D)
    # six splayed legs from the thorax, knees high, feet spread fore and aft
    for i, (zh, zf) in enumerate(((z0 + 6, z0 + 13), (z0 + 2, z0 + 2), (z0 - 2, z0 - 11))):
        for sd in (-1, 1):
            _leg(P, (cx + sd * 5, 12, zh), (cx + sd * 13, 19, (zh + zf) / 2), (cx + sd * 18, 0.5, zf))
    return kb_trim(m)


# ---- the spitter --------------------------------------------------------------------------------------------

def spitter():
    """A hive insect with a swollen, veined acid sac for an abdomen that glows through its skin, rearing up on its
    long forelegs to spit, acid dripping from its jaws."""
    X, Y, Z = 52, 52, 72
    m = blank(X, Y, Z)
    P = Painter(m, 67)
    cx, z0 = X // 2, 38
    # the sac: a great bloated abdomen behind, with chitin bands across the top
    P.ellipsoid((cx, 19, z0 - 17), (12.5, 12.5, 15), SAC, SAC_D, SAC_L)
    xs, ys, zs = np.indices(m.shape)
    bands = (m.c > 0) & (ys >= 21) & ((((zs - (z0 - 32)) % 6) <= 1))
    P.paint(bands, CHITIN, CHITIN_D, CHITIN_L)
    P.paint((m.c > 0) & (ys >= 28) & (abs(xs - cx) <= 4) & (zs < z0 - 4), SHEEN, SHEEN_D, SHEEN_L)  # a plated ridge
    # glowing blisters on the sac's flanks
    for (dx, y, dz) in ((-11, 18, -12), (11, 20, -16), (-9, 13, -22), (10, 12, -9), (-12, 22, -19), (12, 16, -23)):
        x = int(cx + dx); z = int(z0 + dz)
        sd = -1 if dx < 0 else 1
        while 0 < x < X - 1 and m.c[x, y, z]: x += sd
        _glow(m, x - sd, y, z, ACID); _glow(m, x - sd, y + 1, z, ACID_L)
    # the thorax rearing up, the head held high
    P.limb((cx, 15, z0 - 3), (cx, 24, z0 + 7), 6.5, 5.5, CHITIN, CHITIN_D, CHITIN_L)
    P.ellipsoid((cx, 29, z0 + 12), (6, 5.5, 5.8), CHITIN, CHITIN_D, CHITIN_L)
    xs, ys, zs = np.indices(m.shape)
    _segments(m, P, z0 - 3, z0 + 6, 3, xs, ys, zs)
    P.paint((m.c > 0) & (ys >= 27) & (abs(xs - cx) <= 3) & (zs >= z0) & (zs <= z0 + 9), SHEEN, SHEEN_D, SHEEN_L)
    # the spitting mouth: an acid-green maw between short mandibles, a drip falling from it
    zf = max(np.nonzero(m.c[cx, 26, :])[0])
    for dx in (-1, 0, 1):
        for y in (25, 26):
            _glow(m, cx + dx, y, zf, ACID)
    _glow(m, cx, 26, zf + 1, ACID_L)
    for y in range(20, 24):
        _glow(m, cx, y, zf - 1 + (y - 20) // 3, ACID if y % 2 else ACID_L)
    for sd in (-1, 1):
        P.limb((cx + sd * 3, 26, z0 + 16), (cx + sd * 2, 24, z0 + 19), 1.3, 0.6, BONE, BONE_D)
    _eyes(m, cx, 30, 3, w=2, h=2)
    for sd in (-1, 1):
        _antenna(P, (cx + sd * 2, 34, z0 + 13), (cx + sd * 5, 40, z0 + 15), (cx + sd * 9, 44, z0 + 12))
    # legs: long forelegs braced well ahead, the rest under the sac
    for sd in (-1, 1):
        _leg(P, (cx + sd * 4, 20, z0 + 5), (cx + sd * 11, 25, z0 + 12), (cx + sd * 14, 0.5, z0 + 20))
        _leg(P, (cx + sd * 5, 16, z0 + 1), (cx + sd * 15, 21, z0 + 1), (cx + sd * 20, 0.5, z0 + 2))
        _leg(P, (cx + sd * 6, 13, z0 - 3), (cx + sd * 17, 17, z0 - 9), (cx + sd * 21, 0.5, z0 - 16))
    return kb_trim(m)


# ---- the burrower -------------------------------------------------------------------------------------------

def burrower():
    """A broad, heavy digging insect, low and armoured in overlapping plates, a bone horn on its head for breaking
    rock and two great shovel claws, their edges worn pale."""
    X, Y, Z = 60, 40, 70
    m = blank(X, Y, Z)
    P = Painter(m, 71)
    cx, z0 = X // 2, 34
    # the body: a broad domed back, falling to a blunt rear
    P.ellipsoid((cx, 13, z0 - 6), (15, 10.5, 18), CHITIN, CHITIN_D, CHITIN_L)
    P.ellipsoid((cx, 11, z0 + 9), (12, 8.5, 7), CHITIN, CHITIN_D, CHITIN_L)
    xs, ys, zs = np.indices(m.shape)
    P.paint((m.c > 0) & (ys <= 6), CHITIN_D, DARK)                                          # a dark underside
    # overlapping armour plates across the back: the violet sheen, each with a raised, darker trailing edge
    _plates(m, P, z0 - 22, z0 + 12, 15, xs, ys, zs, cx, 12)
    for zb in range(z0 - 20, z0 + 13, 6):
        top = (m.c > 0) & (zs == zb) & (ys >= 14)
        P.paint(top, CHITIN_D, DARK)
        for x, y, z in zip(*np.nonzero(top)):
            P.put(x, y + 1, z, SHEEN_D, only_empty=True)
    # the head: low and wide, eyes small, a bone horn curving up from the brow
    P.ellipsoid((cx, 9, z0 + 17), (9, 6.5, 5.5), CHITIN_D, DARK, CHITIN)
    xs, ys, zs = np.indices(m.shape)
    _eyes(m, cx, 11, 5, w=2, h=2)
    P.limb((cx, 12, z0 + 19), (cx, 19, z0 + 23), 3.0, 2.0, BONE, BONE_D)
    P.limb((cx, 19, z0 + 23), (cx, 24, z0 + 22), 2.0, 0.6, BONE, BONE_D)
    for sd in (-1, 1):                                                                      # short mandibles
        P.limb((cx + sd * 4, 6, z0 + 21), (cx + sd * 2, 5, z0 + 24), 1.4, 0.7, BONE, BONE_D)
    # the shovel claws: thick forearms out and forward, then broad flat scoops, their front edges worn to bone
    for sd in (-1, 1):
        sh, el = (cx + sd * 11, 10, z0 + 8), (cx + sd * 19, 9, z0 + 13)
        P.limb(sh, el, 4, 3.4, CHITIN, CHITIN_D)
        P.ellipsoid(el, (3.8, 3.8, 3.8), CHITIN_D, DARK)
        P.limb(el, (cx + sd * 19, 4, z0 + 19), 3.4, 3, CHITIN, CHITIN_D)
        P.ellipsoid((cx + sd * 19, 3, z0 + 23), (6, 2.2, 6.5), CHITIN_D, DARK, CHITIN)
        for x in range(int(cx + sd * 19) - 6, int(cx + sd * 19) + 7):                      # the worn front edge, toothed
            col = np.nonzero(m.c[x, 3, :])[0]
            if len(col):
                z = col.max()
                P.put(x, 3, z, BONE, BONE_D)
                P.put(x, 2, z, BONE_D)
                if x % 3 == 0: P.put(x, 3, z + 1, BONE)
    # four short, thick hind legs
    for zh, zf in ((z0 - 2, z0 - 1), (z0 - 13, z0 - 18)):
        for sd in (-1, 1):
            _leg(P, (cx + sd * 12, 9, zh), (cx + sd * 19, 13, zh + (zf - zh) / 2), (cx + sd * 22, 0.5, zf),
                 r=(3.2, 2.6, 2.0))
    # a blunt rear plate, scarred
    P.paint((m.c > 0) & (zs <= z0 - 21) & (ys >= 8), SHEEN_D, DARK)
    return kb_trim(m)


DEEPFOLK = {'skitterling': skitterling, 'spitter': spitter, 'burrower': burrower}


if __name__ == '__main__':
    import sys
    names = sys.argv[1:] or list(DEEPFOLK)
    kb.sheet([(n, DEEPFOLK[n]()) for n in names], '/tmp/mz/deepfolk.png', sides=('front', 'left', 'back'), scale=5)
