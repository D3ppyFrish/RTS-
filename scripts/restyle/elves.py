"""The Elves' restyled models (issue #303), kitbashed from Sawyer's Meshy models (see build.py).

Each elf is one of Sawyer's Settlers made an elf (`elfify`): slimmer and a little taller, long pointed ears swept back
and up, green eyes and fair hair, then dressed in leaf green, moss, birch white and gold. The treant has no person to
grow from, so it is sculpted voxel by voxel at the Meshy models' scale with mounts.py's Painter: a walking tree half
again as tall as an elf, root legs and branch arms, eyes glowing in the bark under a crown of leaves. Run through
build.py.
"""
import os
import numpy as np
import kb
from orcs import face, mask, scaled, trim, Face
from mounts import blank, Painter, _noise

M = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models') + os.sep

LEAF, LEAF_D, LEAF_L = (76, 142, 58), (50, 104, 40), (124, 184, 80)
MOSS, MOSS_D = (104, 128, 62), (74, 96, 44)
CLOAK, CLOAK_D = (58, 98, 52), (40, 70, 38)
BIRCH, BIRCH_D = (226, 222, 198), (180, 174, 150)
GOLD, GOLD_D = (222, 184, 74), (166, 128, 42)
HAIR = (230, 204, 134)
ELF_EYE = (60, 170, 90)
BARK, BARK_D, BARK_L = (146, 110, 74), (106, 78, 52), (184, 146, 102)
WOOD, WOOD_D = (120, 78, 40), (84, 52, 26)
YEW = (150, 96, 46)
LEATHER = (110, 72, 40)
STEEL, STEEL_D = (176, 186, 196), (120, 128, 140)
TREANT_EYE = (255, 214, 90)       # lit in the game
BLOSSOM = (240, 236, 170)         # the druid's staff light, lit in the game

red = lambda h, s, v: (h < 0.03 or h > 0.95) and s > 0.55 and v > 0.4
orange = lambda h, s, v: 0.04 < h < 0.17 and s > 0.55 and v > 0.5
tan = lambda h, s, v: 0.05 < h < 0.13 and 0.25 < s < 0.6 and v > 0.45
brown = lambda h, s, v: 0.03 < h < 0.14 and 0.25 < s < 0.75 and 0.25 < v <= 0.7
pale = lambda h, s, v: s < 0.2 and v > 0.78
grey = lambda h, s, v: s < 0.22 and 0.35 < v <= 0.78


def elfify(path, dress=None, sx=0.9, sy=1.06, sz=0.92):
    """One of Sawyer's people made an elf: long pointed ears swept back and up, green eyes, then slimmer and taller."""
    m = kb.Model(M + path)
    (x0, x1, y0, y1, cx, zf), pts = face(m)
    X, Y, Z = m.shape
    # eyes: the dark voxels on the face's front (Meshy paints them) on the commonest row, turned green
    eyes = []
    for x in range(x0, x1 + 1):
        for y in range(y0 + 2, y1 + 1):
            zs = np.nonzero(m.c[x, y, :])[0]
            if not len(zs) or zs.max() < zf - 2: continue
            r, g, b = m.pal[m.c[x, y, zs.max()] - 1]
            if max(r, g, b) < 102: eyes.append((x, y, zs.max()))
    if eyes:
        ey = max(set(e[1] for e in eyes), key=lambda yy: sum(1 for e in eyes if e[1] == yy))
        for (x, y, z) in eyes:
            if y == ey: m.c[x, y, z] = m.colour(ELF_EYE)
    else:
        ey = y0 + (y1 - y0) * 3 // 5
    m.grow(nx0=6, nx1=6, ny1=8, nz0=8, nz1=2)
    x0, x1, cx = x0 + 6, x1 + 6, cx + 6
    skin_rgb = m.pal[m.c[cx, ey - 1, np.nonzero(m.c[cx, ey - 1, :])[0].max()] - 1]
    # long pointed ears, swept back and up from the sides of the head at eye level
    for sd in (-1, 1):
        xe = x1 if sd > 0 else x0
        col = [z for z in range(m.shape[2]) if m.c[xe, ey, z]]
        if not col: continue
        zc = (min(col) + max(col)) // 2 + 1
        # past a helm or hood that is wider than the face (at most 4 voxels), so the ears show
        for _ in range(4):
            if m.c[xe + sd, ey, zc - 2:zc + 1].any() or m.c[xe + sd, ey + 2, zc - 3:zc].any(): xe += sd
            else: break
        for i in range(6):
            x = xe + sd * (1 + i // 2)
            y = ey - 1 + i
            z = zc - i // 2
            h = 2 if i < 4 else 1
            m.box(x, y, z - h + 1, x, y, z, skin_rgb, only_empty=True)
            if i < 3: m.box(x, y - 1, z, x, y - 1, z, skin_rgb, only_empty=True)
    if dress:
        dress(m, Face(x0, x1, y0, y1, cx, zf + 8, ey))
    scaled(m, sx, sy, sz)
    return trim(m)


def hair(m, f, col=HAIR, length=10):
    """Long fair hair falling down the back of the head and between the shoulders, tapering to a point."""
    zb = kb.back_z(m, f.ey, f.x0, f.x1)
    if zb is None: return
    half0 = (f.x1 - f.x0) // 2 - 1
    for y in range(f.ey - length, f.ey + 3):
        half = max(0, half0 - max(0, f.ey - y) // 3)
        for x in range(f.cx - half, f.cx + half + 1):
            zs = np.nonzero(m.c[x, y, :])[0]
            if not len(zs) or zs.min() < zb - 3: continue
            m.box(x, y, zs.min() - 1, x, y, zs.min() - 1, col, only_empty=True, shade=0.08)


def leaves(P, c, r, seed=0):
    """A clump of leaves: a rough ball of greens with gaps, the way the game's tree crowns look."""
    cx, cy, cz = c
    rx, ry, rz = r
    for x in range(int(cx - rx) - 1, int(cx + rx) + 2):
        for y in range(int(cy - ry) - 1, int(cy + ry) + 2):
            for z in range(int(cz - rz) - 1, int(cz + rz) + 2):
                d = ((x + 0.5 - cx) / rx) ** 2 + ((y + 0.5 - cy) / ry) ** 2 + ((z + 0.5 - cz) / rz) ** 2
                if d > 1 or (d > 0.6 and _noise(x, y, z, seed + 3) < 0.35): continue
                P.put(x, y, z, LEAF, LEAF_D, LEAF_L, only_empty=True)


# ---- the units --------------------------------------------------------------------------------------------

def elf_worker():
    def dress(m, f):
        m.recolour(lambda h, s, v: 0.07 < h < 0.13 and 0.3 < s < 0.55 and v > 0.8, MOSS, box=(0, f.y0, 0, 99, 99, 99))  # a moss-green hat
        m.recolour(tan, LEAF, box=(0, 0, 0, 99, f.y0 - 1, 99))                    # a leaf-green smock
        m.recolour(lambda h, s, v: s < 0.3 and v > 0.85, BIRCH)                     # the sack, birch-pale linen
        hair(m, f, length=8)
    return elfify('worker.vox.gz', dress)


def elf_sapper():
    def dress(m, f):
        m.recolour(lambda h, s, v: 0.05 < h < 0.12 and 0.2 < s < 0.6 and v > 0.45, MOSS, box=(0, 0, 0, 99, f.y0, 99))
        kb.ring(m, f.y1 + 1, f.y1 + 1, LEAF, ref_y=f.y1 + 1)                          # a green band round the helm
        hair(m, f, length=8)
    return elfify('sapper.vox.gz', dress)


def glade_warden():
    """Sawyer's spearman in leaf-green mail with gold trim, a leaf-bladed sword in place of the spear and a cloak."""
    def dress(m, f):
        m.recolour(red, LEAF)                                                         # tunic and shield leaf green
        hair(m, f)
        # the spear becomes a sword: cut the shaft above and below the hand, put a leaf-shaped blade above it
        X, Y, Z = m.shape
        wood = mask(m, lambda h, s, v: 0.05 < h < 0.14 and s > 0.35 and 0.3 < v < 0.8)
        xs = np.nonzero(wood[:f.x0 - 2, :, :].any(axis=(1, 2)))[0]
        if len(xs):
            sx0, sx1 = xs.min(), xs.max()
            col = m.c[sx0:sx1 + 1]
            ys = np.nonzero(wood[sx0:sx1 + 1].any(axis=(0, 2)))[0]
            hand = 26
            for y in range(Y):
                if y < hand - 3 or y > hand + 3:
                    sl = col[:, y, :]
                    sl[wood[sx0:sx1 + 1, y, :]] = 0
            # the steel spearhead (above the shaft) goes too
            m.erase(sx0 - 1, ys.max() - 2, 0, sx1 + 1, Y, Z, where=lambda c: max(c) - min(c) < 40)
            zs = np.nonzero(m.c[sx0:sx1 + 1, hand, :])[1]
            zc = int(zs.mean()) if len(zs) else f.zf - 6
            xc = (sx0 + sx1) // 2
            m.box(xc - 2, hand + 4, zc - 1, xc + 2, hand + 5, zc + 1, GOLD, shade=0.05)          # crossguard
            for i, y in enumerate(range(hand + 6, hand + 26)):
                w = 1 if i < 14 else (1 if i < 17 else 0)
                if i in range(5, 12): w = 1
                m.box(xc - w, y, zc, xc + w, y, zc, STEEL if i % 4 else STEEL_D)
            m.box(xc, hand + 26, zc, xc, hand + 27, zc, STEEL)
        # a gold circlet over the helm's brim and a cloak behind
        kb.ring(m, f.y1 - 1, f.y1 - 1, GOLD, ref_y=f.y1 - 1, xr=(f.x0 - 2, f.x1 + 2))
        kb.cape(m, f.y0 - 4, 10, f.x0 - 1, f.x1 + 1, CLOAK, CLOAK_D, hem=GOLD_D, flare=4)
    return elfify('spearman.vox.gz', dress)


def elf_archer():
    """Sawyer's archer in a leaf-green jerkin over a moss shirt and a green cap with its feather, fair hair down
    his back."""
    def dress(m, f):
        m.recolour(lambda h, s, v: 0.04 < h < 0.105 and s > 0.6 and v > 0.45, LEAF_D, box=(f.x0 - 1, 0, 0, 99, f.y0 - 1, 99))  # not the bow
        m.recolour(lambda h, s, v: 0.105 <= h < 0.17 and s > 0.6 and v > 0.5, LEAF, box=(0, 0, 0, 99, f.y0 - 1, 99))
        cap = lambda h, s, v: 0.02 < h < 0.09 and 0.3 < s < 0.7 and 0.35 < v < 0.85
        m.recolour(cap, CLOAK, box=(0, f.ey + 2, 0, 99, 99, f.zf - 1))
        m.recolour(cap, CLOAK, box=(0, f.y1 - 1, 0, 99, 99, 99))
        hair(m, f, length=12)
    return elfify('archer.vox.gz', dress)


def druid():
    """Sawyer's healer as a druid: a moss and bark-brown robe, a crown of leaves on the hood, and the leafy staff
    blossoming with a pale light at its head."""
    def dress(m, f):
        beard = (slice(f.x0 - 1, f.x1 + 2), slice(f.y0 - 12, f.ey + 1), slice(f.zf - 3, None))
        keep = m.c[beard].copy()
        m.recolour(pale, (150, 120, 80), box=(0, 0, 0, 99, f.ey, 99))                   # a bark-brown robe
        m.recolour(pale, MOSS, box=(0, f.ey + 1, 0, 99, 99, 99))                         # a moss hood
        m.c[beard] = keep
        m.recolour(lambda h, s, v: 0.3 < h < 0.45 and s > 0.3 and v < 0.7, CLOAK)       # the sash, a deep green
        top = max(y for y in range(m.shape[1]) if m.c[f.x0:f.x1 + 1, y, :].any())
        P = Painter(m, seed=5)
        for i, (dx, dz) in enumerate(((-4, 0), (4, 0), (0, 4), (0, -4), (-3, 3), (3, 3), (-3, -3), (3, -3))):
            zs = np.nonzero(m.c[f.cx, top - 2, :])[0]
            zc = (zs.min() + zs.max()) // 2 if len(zs) else f.zf - 6
            P.ellipsoid((f.cx + dx + 0.5, top - 1 + (i % 2), zc + dz + 0.5), (1.6, 1.2, 1.6), LEAF, LEAF_D, LEAF_L, only_empty=True)
        # the staff's leaves: a little white blossom lit in their middle
        lf = mask(m, lambda h, s, v: 0.2 < h < 0.42 and s > 0.35)
        lf[:, :int(m.shape[1] * 0.6), :] = False
        lf[f.x0 - 2:f.x1 + 3] = False
        pts = np.argwhere(lf)
        if len(pts):
            c = pts.mean(axis=0).round().astype(int)
            front = max(p[2] for p in pts if abs(p[0] - c[0]) <= 1 and abs(p[1] - c[1]) <= 1) if any(
                abs(p[0] - c[0]) <= 1 and abs(p[1] - c[1]) <= 1 for p in pts) else c[2]
            for dx, dy in ((0, 0), (1, 0), (-1, 0), (0, 1), (0, -1)):
                m.box(c[0] + dx, c[1] + dy, front + 1, c[0] + dx, c[1] + dy, front + 1, BLOSSOM)
                m.box(c[0] + dx, c[1] + dy, c[2] - (front - c[2]) - 1, c[0] + dx, c[1] + dy, c[2] - (front - c[2]) - 1, BLOSSOM)
    return elfify('healer.vox.gz', dress)


def treant():
    """A walking tree half again as tall as an elf (about 96 voxels), root legs, a thick trunk with grooved bark and a
    moss sash, branch arms with twig fingers, glowing eyes under heavy brows and a crown of leaves. Faces +z."""
    X, Y, Z = 60, 104, 48
    m = blank(X, Y, Z)
    P = Painter(m, seed=11)
    cx, cz = 30, 24
    # root legs, splaying into root toes
    for sd in (-1, 1):
        hip = (cx + sd * 7, 38, cz)
        knee = (cx + sd * 9, 20, cz + 1)
        foot = (cx + sd * 10, 4, cz)
        P.limb(hip, knee, 6, 5, BARK, BARK_D, BARK_L)
        P.limb(knee, foot, 5, 4.5, BARK, BARK_D, BARK_L)
        for dx, dz in ((sd * 6, 7), (sd * 2, 9), (sd * 8, -5), (sd * -3, -6), (sd * 8, 2)):
            P.limb(foot, (foot[0] + dx, 1, foot[2] + dz), 3, 1.5, BARK_D, BARK)
    # the trunk: wider at the hips and shoulders, leaning a little forward
    P.limb((cx, 34, cz), (cx, 52, cz + 1), 12, 11, BARK, BARK_D, BARK_L)
    P.limb((cx, 52, cz + 1), (cx, 74, cz + 2), 11, 13, BARK, BARK_D, BARK_L)
    P.ellipsoid((cx, 76, cz + 2), (14, 7, 11), BARK, BARK_D, BARK_L)
    xs, ys, zs = np.indices(m.shape)
    # grooves running up the bark
    for gx in (-8, -3, 2, 7):
        sel = (m.c > 0) & (abs(xs - (cx + gx)) < 1) & (ys > 36) & (ys < 80) & (((ys // 9) + gx) % 3 != 0)
        P.paint(sel, BARK_D)
    # a moss sash round the waist, hanging in tatters
    sel = (m.c > 0) & (ys >= 44) & (ys <= 48)
    P.paint(sel, MOSS, MOSS_D)
    for x in range(cx - 10, cx + 11, 3):
        zs_ = np.nonzero(m.c[x, 44, :])[0]
        if len(zs_): P.limb((x, 44, zs_.max()), (x, 38 - (x % 4), zs_.max() + 1), 1.2, 0.8, MOSS, MOSS_D)
    # the face, high on the trunk: heavy brows, glowing eyes in hollows, a knot of a mouth
    zf = cz + 2 + 11
    for sd in (-1, 1):
        P.limb((cx + sd * 2, 70, zf + 1), (cx + sd * 9, 72, zf - 1), 2, 1.6, BARK_D, BARK)
        for x in range(cx + sd * 4, cx + sd * 7, sd):
            for y in (66, 67):
                col = np.nonzero(m.c[x, y, :])[0]
                if len(col):
                    m.c[x, y, col.max()] = 0
                    m.c[x, y, col.max() - 1] = m.colour(TREANT_EYE)
    P.ellipsoid((cx, 63, zf), (1.5, 2.5, 1.5), BARK_D)
    P.ellipsoid((cx, 57, zf - 0.5), (3, 1.2, 1.5), (52, 38, 26))
    # branch arms, hanging long, with twig fingers and leafy shoots off the shoulders
    for sd in (-1, 1):
        sh = (cx + sd * 13, 72, cz + 1)
        el = (cx + sd * 19, 54, cz + 3)
        wr = (cx + sd * 20, 36, cz + 5)
        P.limb(sh, el, 5, 4, BARK, BARK_D, BARK_L)
        P.limb(el, wr, 4, 3.2, BARK, BARK_D, BARK_L)
        for dx, dz in ((sd * 3, 3), (sd * 1, -2), (sd * 5, 0), (0, 4)):
            P.limb(wr, (wr[0] + dx, 26, wr[2] + dz), 1.6, 0.8, BARK_D, BARK)
        P.limb((cx + sd * 12, 78, cz), (cx + sd * 21, 92, cz - 2), 2.4, 1.2, BARK, BARK_D)
        leaves(P, (cx + sd * 21, 93, cz - 2), (6, 4.5, 6), seed=sd + 2)
        leaves(P, (cx + sd * 19, 56, cz + 6), (3.5, 3, 3), seed=sd + 7)
    # the crown of leaves on the head, moss on the shoulders
    leaves(P, (cx, 88, cz), (16, 10, 13), seed=1)
    leaves(P, (cx + 4, 97, cz - 2), (9, 6, 8), seed=4)
    for sd in (-1, 1):
        P.ellipsoid((cx + sd * 11, 80, cz + 3), (4, 2, 4), MOSS, MOSS_D, only_empty=True)
    # a few blossoms in the crown
    for (x, y, z) in ((cx - 8, 92, cz + 11), (cx + 6, 95, cz + 8), (cx + 12, 86, cz + 10), (cx - 13, 84, cz + 6)):
        col = np.nonzero(m.c[x, y, :])[0]
        if len(col): m.c[x, y, col.max()] = m.colour(BIRCH)
    return trim(m)


ELVES = {'elf_worker': elf_worker, 'elf_sapper': elf_sapper, 'glade_warden': glade_warden, 'elf_archer': elf_archer,
         'druid': druid, 'treant': treant}


if __name__ == '__main__':
    import sys
    names = sys.argv[1:] or list(ELVES)
    kb.sheet([(n, ELVES[n]()) for n in names], '/tmp/mz/elves.png', sides=('front', 'left', 'back'), scale=3)
