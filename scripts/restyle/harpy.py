"""The harpy (see "flies" on a unit in data/units.json), sculpted here voxel by voxel at the Meshy models' scale (a
thirty-second of a block) with mounts.py's Painter, in their noisy, hand-painted way. No Meshy model: Meshy's credits
had run out when the harpies came in (2026-12-23), so this stands in until one is made.

A lean bird-woman standing as the Meshy people stand, facing +z: pale skin, wild dark hair streaming back,
amber eyes, a bodice of storm-grey feathers, a fan of tail feathers behind, feathered thighs over yellow scaly
bird shanks and hooked black talons. Her arms are her wings: a sheet of grey feathers, banded and dark-tipped, hangs
behind each arm from the shoulder to below the knee, so the arm carries it (scripts/rig-lowpoly.py gives thin things
to the part they hang from) and it opens into a wing when the arm is spread out level (the flying pose in
game/scripts/Detail/DetailedUnits.Skeleton.cs, Flap). A wild monster, so no owner's colour.

Writes game/models/lowpoly/harpy.vox.gz; then scripts/voxel-lowpoly.py harpy makes its meshes and
scripts/rig-lowpoly.py harpy its rig. Run: python3 scripts/restyle/harpy.py
"""
import os, sys
sys.dont_write_bytecode = True
import math
import numpy as np
import kb
from mounts import blank, Painter

LOW = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models', 'lowpoly') + os.sep

SKIN, SKIN_D, SKIN_L = (214, 196, 184), (178, 158, 150), (232, 218, 206)
FEATHER, FEATHER_D, FEATHER_L = (98, 106, 124), (70, 76, 92), (138, 146, 162)
PRIMARY, PRIMARY_D = (54, 56, 70), (36, 38, 48)
COVERT = (176, 172, 160)
HAIR, HAIR_D = (46, 40, 50), (30, 26, 34)
LEG, LEG_D, LEG_L = (214, 172, 66), (170, 130, 46), (236, 200, 104)
CLAW = (34, 30, 30)
MOUTH = (96, 52, 56)
EYE = (120, 74, 24)    # amber, dark enough to read as eyes at a distance


def glow(m, x, y, z, col):
    X, Y, Z = m.shape
    x, y, z = int(x), int(y), int(z)
    if 0 <= x < X and 0 <= y < Y and 0 <= z < Z: m.c[x, y, z] = m.colour(col)


def sheet(m, P, pts, widths, back, base, dark, tips, thick=1.6, out=0.0):
    """A sheet of feathers hanging behind the line through pts (shoulder to wrist and on), each point's width the
    sheet's depth backwards (-z), thick voxels across; banded every few voxels, the far edge in `tips`."""
    X, Y, Z = m.shape
    for (a, b, wa, wb) in zip(pts, pts[1:], widths, widths[1:]):
        a, b = np.array(a, float), np.array(b, float)
        L = max(1, int(np.linalg.norm(b - a) * 2))
        for k in range(L + 1):
            t = k / L
            p = a + (b - a) * t
            w = wa + (wb - wa) * t
            for d in np.arange(0, w, 0.5):
                for s in np.arange(-thick / 2, thick / 2, 0.5):
                    x, y, z = p[0] + s + out, p[1] - d * 0.25, p[2] - d * back
                    xi, yi, zi = int(x), int(y), int(z)
                    if not (0 <= xi < X and 0 <= yi < Y and 0 <= zi < Z): continue
                    if d > w - 1.6:
                        P.put(xi, yi, zi, tips, PRIMARY_D)
                    elif (int(p[1]) % 5) == 0:
                        P.put(xi, yi, zi, dark, None)
                    else:
                        P.put(xi, yi, zi, base, dark, FEATHER_L)


def harpy():
    X, Y, Z = 64, 70, 40
    m = blank(X, Y, Z)
    P = Painter(m, 131)
    cx, cz = X // 2, 24
    # legs: feathered thighs, yellow scaly shanks bent back like a bird's, three hooked talons forward and one behind
    for sd in (-1, 1):
        hx = cx + sd * 4
        P.limb((hx, 29, cz), (hx + sd * 0.5, 20, cz + 3), 3.4, 2.6, FEATHER, FEATHER_D, FEATHER_L)
        P.limb((hx + sd * 0.5, 20, cz + 3), (hx + sd * 0.5, 6, cz - 1), 1.6, 1.3, LEG, LEG_D, LEG_L)
        P.ellipsoid((hx + sd * 0.5, 5, cz - 1), (1.8, 1.6, 1.8), LEG, LEG_D)
        for ang in (-0.45, 0, 0.45):
            tx, tz = hx + sd * 0.5 + math.sin(ang) * 5, cz - 1 + math.cos(ang) * 5
            P.limb((hx + sd * 0.5, 4, cz - 1), (tx, 1.5, tz), 1.1, 0.9, LEG, LEG_D)
            P.limb((tx, 1.5, tz), (tx + math.sin(ang) * 1.5, 0.5, tz + 1.8), 0.9, 0.5, CLAW)
        P.limb((hx + sd * 0.5, 4, cz - 1), (hx + sd * 0.5, 1.5, cz - 5), 1.0, 0.8, LEG, LEG_D)
        P.limb((hx + sd * 0.5, 1.5, cz - 5), (hx + sd * 0.5, 0.5, cz - 7), 0.8, 0.5, CLAW)
    # hips and a short skirt of feathers, a fan of tail feathers behind
    P.ellipsoid((cx, 31, cz), (7, 4.5, 5), FEATHER, FEATHER_D, FEATHER_L)
    for k in range(-5, 6):
        P.limb((cx + k * 1.2, 31, cz), (cx + k * 1.5, 25, cz + (1 if abs(k) < 3 else -1) * 2.5), 1.4, 0.9, FEATHER, FEATHER_D, FEATHER_L)
    for k in range(-3, 4):
        P.limb((cx + k * 0.8, 30, cz - 4), (cx + k * 2.2, 19, cz - 12), 1.3, 1.0, PRIMARY if abs(k) == 3 else FEATHER, PRIMARY_D)
    # body: a slim waist of bare skin under a bodice of feathers
    P.ellipsoid((cx, 36, cz), (5, 4, 4), SKIN, SKIN_D, SKIN_L)
    P.ellipsoid((cx, 43, cz), (6, 5, 4.2), SKIN, SKIN_D, SKIN_L)
    P.ellipsoid((cx, 42.5, cz + 0.4), (6.3, 2.6, 4.5), FEATHER, FEATHER_D, FEATHER_L)   # a band of feathers over the breast
    P.ellipsoid((cx, 47, cz - 1.5), (7.5, 2.2, 3.4), PRIMARY, PRIMARY_D)               # dark ruff over the shoulders, behind
    P.limb((cx, 47, cz), (cx, 50.5, cz + 0.5), 2.2, 2, SKIN, SKIN_D)          # neck
    # head: pale, a sharp chin, amber eyes, a hooked nose, a dark snarl; wild hair streaming back
    P.ellipsoid((cx, 54.5, cz + 0.5), (3.8, 4.6, 4), SKIN, SKIN_D, SKIN_L)
    P.ellipsoid((cx, 52, cz + 2), (2.4, 2.2, 2.4), SKIN, SKIN_D)
    for sd in (-1, 1):
        glow(m, cx + sd * 1.6 - (1 if sd > 0 else 0), 55, cz + 4.3, EYE)
        P.put(cx + sd * 2, 56, cz + 4, HAIR_D)   # brows
    P.put(cx, 54, cz + 4.6, SKIN_D); P.put(cx - 1, 54, cz + 4.6, SKIN_D)
    for x in range(cx - 2, cx + 2): P.put(x, 52, cz + 4, MOUTH)
    P.ellipsoid((cx, 57, cz - 0.5), (4.6, 3.6, 4.4), HAIR, HAIR_D)
    for k in range(9):
        a = -1.1 + k * 0.275
        sx, sz = math.sin(a), -math.cos(a)
        P.limb((cx + sx * 2.5, 57, cz - 1 + sz * 1.5), (cx + sx * 6, 52 - abs(a) * 2, cz - 6 + sz * 3), 1.6, 0.7, HAIR, HAIR_D)
    for k in range(5):
        P.limb((cx - 3 + k * 1.5, 60, cz), (cx - 4 + k * 2, 63.5, cz - 4), 1.1, 0.6, HAIR, HAIR_D)
    # arms, hanging a little out from the sides, hands ending in claws; the wings behind them
    for sd in (-1, 1):
        sh, el, wr = (cx + sd * 7.5, 45, cz), (cx + sd * 10.5, 37, cz - 0.5), (cx + sd * 12, 29, cz + 0.5)
        P.limb(sh, el, 2.0, 1.6, SKIN, SKIN_D, SKIN_L)
        P.limb(el, wr, 1.6, 1.3, SKIN, SKIN_D, SKIN_L)
        P.ellipsoid((wr[0], wr[1] - 1.5, wr[2]), (1.4, 1.8, 1.4), SKIN, SKIN_D)
        for f in (-0.7, 0, 0.7):
            P.limb((wr[0], wr[1] - 2.5, wr[2] + f), (wr[0] + sd * 0.3, wr[1] - 5, wr[2] + f * 1.6 + 0.8), 0.6, 0.4, CLAW)
        # the wing: coverts along the arm, then long banded flight feathers hanging down behind it past the knee
        tip = (cx + sd * 13, 9, cz - 3)
        sheet(m, P, [(sh[0], sh[1], sh[2] - 2), (el[0], el[1], el[2] - 2), (wr[0], wr[1], wr[2] - 2), tip], [6, 10, 13, 5], 0.9,
              FEATHER, FEATHER_D, PRIMARY, thick=2.0, out=sd * 0.5)
    return m


if __name__ == '__main__':
    from mounts import kb_trim
    m = kb_trim(harpy())
    m.save(LOW + 'harpy.vox.gz')
    print('harpy', m.shape)
    if len(sys.argv) > 1:
        kb.sheet([('harpy', m)], sys.argv[1], sides=('front', 'left', 'back'), scale=6)
