"""The Orcs' restyled models (issue #303), kitbashed from Sawyer's Meshy models (see build.py).

Each orc is one of Sawyer's Settlers made into an orc (`orcify`): broadened and a little taller, skin turned green,
tusks, glowing red eyes, pointed ears and a black topknot, then dressed in hide, bone and iron. Run through build.py.
"""
import os
import colorsys
import numpy as np
import kb

M = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models') + os.sep

ORC_SKIN = (118, 150, 66)
ORC_EYE = (255, 60, 30)
BONE, BONE_D = (226, 214, 184), (184, 168, 132)
HIDE, HIDE_D = (132, 96, 62), (98, 70, 44)
LEATHER, LEATHER_D = (110, 72, 40), (80, 52, 30)
IRON, IRON_D = (96, 100, 110), (66, 68, 76)
RAG, RAG_D = (128, 32, 26), (92, 24, 20)
HAIR = (34, 30, 30)
WOOD, WOOD_D = (120, 78, 40), (84, 52, 26)
TOXIC = (150, 255, 70)
FIRE = (255, 130, 30)
MOSS = (88, 122, 52)
DARK = (40, 34, 32)

_hsv = lambda rgb: colorsys.rgb_to_hsv(*(v / 255 for v in rgb))
skin = lambda h, s, v: 0.025 < h < 0.085 and 0.18 < s < 0.43 and v > 0.8


def mask(m, pick):
    ok = np.zeros(256, bool)
    for k, p in enumerate(m.pal):
        ok[k + 1] = pick(*_hsv(p))
    return ok[m.c]


def scaled(m, sx, sy, sz):
    """Nearest-neighbour rescale of the grid, so the texture's blocky look stays."""
    X, Y, Z = m.shape
    nx, ny, nz = round(X * sx), round(Y * sy), round(Z * sz)
    ix = np.minimum((np.arange(nx) / sx).astype(int), X - 1)
    iy = np.minimum((np.arange(ny) / sy).astype(int), Y - 1)
    iz = np.minimum((np.arange(nz) / sz).astype(int), Z - 1)
    m.c = m.c[ix][:, iy][:, :, iz]
    return m


def parts(sel):
    """Connected groups (6-neighbour) of the voxels in a boolean grid, as lists of (x, y, z)."""
    from collections import deque
    X, Y, Z = sel.shape
    seen = np.zeros(sel.shape, bool)
    out = []
    for start in zip(*np.nonzero(sel)):
        if seen[start]: continue
        part, dq = [start], deque([start]); seen[start] = True
        while dq:
            x, y, z = dq.popleft()
            for dx, dy, dz in ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)):
                p = (x + dx, y + dy, z + dz)
                if 0 <= p[0] < X and 0 <= p[1] < Y and 0 <= p[2] < Z and sel[p] and not seen[p]:
                    seen[p] = True; part.append(p); dq.append(p)
        out.append(part)
    return out


def face(m):
    """The bare face of one of Sawyer's people: the biggest group of skin above the chest.
    Returns (x0, x1, y0, y1, centre x, front z) and the face's voxels."""
    X, Y, Z = m.shape
    sk = mask(m, skin)
    sk[:, :int(Y * 0.55), :] = False
    best = max(parts(sk), key=len)
    xs, ys, zs = (np.array(v) for v in zip(*best))
    # the chin: the lowest layer as wide as a face (the neck and an open collar below it are narrower)
    y0, y1 = ys.min(), ys.max()
    wide = [y for y in range(y0, y1 + 1) if (ys == y).any() and xs[ys == y].max() - xs[ys == y].min() >= 6]
    if wide and wide[0] <= y1 - 4: y0 = wide[0]
    keep = ys >= y0
    best = [p for p, k in zip(best, keep) if k]
    xs, zs = xs[keep], zs[keep]
    return (xs.min(), xs.max(), y0, y1, int(round(xs.mean())), zs.max()), best


def orcify(path, dress=None, sx=1.22, sy=1.04, sz=1.18, ears=True):
    """One of Sawyer's people made an orc: glowing red eyes, a heavy brow, tusks and pointed ears put on the face,
    the skin turned green, then broadened and a little taller."""
    m = kb.Model(M + path)
    (x0, x1, y0, y1, cx, zf), pts = face(m)
    X, Y, Z = m.shape
    front = {}
    for (x, y, z) in pts:
        front[(x, y)] = max(front.get((x, y), -1), z)
    # eyes: the dark voxels on the face's front (Meshy paints them), else two set into the upper half
    eyes = []
    for x in range(x0, x1 + 1):
        for y in range(y0, y1 + 1):
            zs = np.nonzero(m.c[x, y, :])[0]
            if not len(zs): continue
            z = zs.max()
            if z < zf - 2: continue
            h, s, v = _hsv(m.pal[m.c[x, y, z] - 1])
            if v < 0.4 and y > y0 + 1: eyes.append((x, y, z))
    if eyes:
        ey = max(set(e[1] for e in eyes), key=lambda yy: sum(1 for e in eyes if e[1] == yy))
        eyes = [e for e in eyes if e[1] == ey]
    else:
        ey = y0 + (y1 - y0) * 3 // 5
        eyes = [(cx + sd * 2, ey, front.get((cx + sd * 2, ey), zf)) for sd in (-1, 1)]
    for (x, y, z) in eyes:
        m.c[x, y, z] = m.colour(ORC_EYE)
    m.recolour(skin, ORC_SKIN)
    # a heavy brow ridge over the eyes
    for x in range(min(e[0] for e in eyes) - 1, max(e[0] for e in eyes) + 2):
        z = front.get((x, ey + 1))
        if z is not None and m.c[x, ey + 1, z]:
            m.box(x, ey + 1, z + 1, x, ey + 1, z + 1, ORC_SKIN, only_empty=True, shade=0.1)
    # tusks from the lower jaw, standing proud of the lips
    for sd in (-1, 1):
        tx = cx + sd * 2
        z = max(front.get((tx, y0), zf), front.get((tx, y0 + 1), zf))
        m.box(tx, y0, z + 1, tx, y0 + 1, z + 1, BONE).box(tx, y0 + 2, z + 1, tx, y0 + 2, z + 1, BONE_D)
    m.grow(nx0=4, nx1=4, nz1=2)
    x0, x1, cx = x0 + 4, x1 + 4, cx + 4
    # pointed ears sticking out sideways and up, behind the face
    if ears:
        for sd in (-1, 1):
            xe = x1 if sd > 0 else x0
            col = [z for z in range(Z) if m.c[xe, ey, z]]
            if not col: continue
            zc = (min(col) + max(col)) // 2
            for i in range(3):
                m.box(xe + sd * (1 + i), ey - 1 + i, zc - 1, xe + sd * (1 + i), ey + i, zc, ORC_SKIN, only_empty=True, shade=0.1)
    m.grow(ny1=8, nz0=10, nz1=10)
    if dress:
        dress(m, Face(x0, x1, y0, y1, cx, zf + 10, ey))
    m.c = m.c[:, :, :]
    scaled(m, sx, sy, sz)
    return trim(m)


class Face:
    def __init__(self, x0, x1, y0, y1, cx, zf, ey):
        self.x0, self.x1, self.y0, self.y1, self.cx, self.zf, self.ey = x0, x1, y0, y1, cx, zf, ey


def trim(m, pad=1):
    """Cut the grid down to the model (keeping the ground at y 0) with a voxel to spare round it."""
    xs, ys, zs = np.nonzero(m.c)
    m.c = m.c[max(0, xs.min() - pad):xs.max() + 1 + pad, :ys.max() + 1 + pad, max(0, zs.min() - pad):zs.max() + 1 + pad]
    return m


def horns(m, f, y_base, col=BONE, tip=BONE_D, spread=3, rise=6):
    """Bone horns from either side of a helm or hood at y_base, curving out then up."""
    for sd, x in ((-1, f.x0 - 1), (1, f.x1 + 1)):
        zs = [z for z in range(m.shape[2]) if m.c[x - sd, y_base, z]]
        zc = (min(zs) + max(zs)) // 2 if zs else f.zf - 4
        for i in range(rise):
            dx = min(spread, i)
            m.box(x + sd * dx, y_base + i, zc, x + sd * dx, y_base + i, zc + (1 if i < rise - 2 else 0), col if i < rise - 2 else tip)


def preview(names):
    ms = [(n, ORCS[n]() if n in ORCS else orcify(n + '.vox.gz')) for n in names]
    kb.sheet(ms, '/tmp/mz/orcs.png', sides=('front', 'left'), scale=5)


# ---- the units --------------------------------------------------------------------------------------------

orange = lambda h, s, v: 0.04 < h < 0.17 and s > 0.6 and v > 0.5
red = lambda h, s, v: (h < 0.03 or h > 0.95) and s > 0.55 and v > 0.4
purple = lambda h, s, v: 0.72 < h < 0.88 and s > 0.5
pale = lambda h, s, v: s < 0.2 and v > 0.78
sky = lambda h, s, v: 0.5 < h < 0.6 and s > 0.35 and v > 0.7


def orc_worker():
    def dress(m, f):
        m.recolour(lambda h, s, v: 0.07 < h < 0.13 and 0.3 < s < 0.55 and v > 0.85, HIDE, box=(0, f.y0, 0, 99, 99, 99))  # straw hat to hide
        m.recolour(lambda h, s, v: s < 0.3 and v > 0.85, (176, 140, 96))                                     # the sack, sewn hide
    return orcify('worker.vox.gz', dress)


def orc_spearman():
    def dress(m, f):
        m.recolour(red, RAG)                                                   # the red tunic and shield, a dark blood red
        top = max(y for y in range(m.shape[1]) if m.c[f.x0:f.x1 + 1, y, :].any())
        horns(m, f, top - 3)
    return orcify('spearman.vox.gz', dress)


def orc_archer():
    def dress(m, f):
        m.recolour(orange, HIDE, box=(0, 0, 0, 99, f.y0 + 1, 99))             # a hide jerkin
        kb.ring(m, f.ey + 2, f.ey + 3, RAG, ref_y=f.ey + 2, xr=(f.x0 - 1, f.x1 + 1), zr=(f.zf - 14, f.zf + 1))  # a rag headband
    return orcify('archer.vox.gz', dress)


def orc_sapper():
    def dress(m, f):
        m.recolour(lambda h, s, v: 0.05 < h < 0.12 and 0.2 < s < 0.6 and v > 0.45, HIDE_D, box=(0, 0, 0, 99, f.y0, 99))
        kb.ring(m, f.y1 + 1, f.y1 + 1, RAG, ref_y=f.y1 + 1)                       # a red band round the helm
    return orcify('sapper.vox.gz', dress)


def orc_shaman():
    def dress(m, f):
        m.recolour(purple, (96, 62, 40), box=(0, 0, 0, 99, f.y1, 99))            # a long hide robe
        m.recolour(purple, RAG, box=(0, f.y1 + 1, 0, 99, 99, 99))                # a blood-red pointed hood
        m.recolour(sky, TOXIC, keep_value=False)                                 # the staff's crystal burns a sickly green
        m.recolour(lambda h, s, v: 0.45 < h < 0.62 and s > 0.1 and v > 0.85, (220, 255, 190), keep_value=False)
        horns(m, f, f.y1 + 2, spread=2, rise=5)
    return orcify('mage.vox.gz', dress)


def orc_healer():
    def dress(m, f):
        beard = (slice(f.x0 - 1, f.x1 + 2), slice(f.y0 - 9, f.ey + 1), slice(f.zf - 3, None))
        keep = m.c[beard].copy()
        m.recolour(pale, (170, 146, 104), box=(0, 0, 0, 99, f.ey, 99))           # an undyed hide robe (the beard stays white)
        m.recolour(pale, (150, 126, 88), box=(0, f.ey + 1, 0, 99, 99, 99))        # and hood
        m.c[beard] = keep
    return orcify('healer.vox.gz', dress)


def war_drummer():
    def dress(m, f):
        m.recolour(pale, HIDE, box=(0, 0, 0, 99, f.y0 - 1, 99))                  # a hide jerkin over the shirt
        m.erase(0, f.y1 + 4, 0, f.x0 - 3, 99, 99)                               # the pitchfork's tines go: a drumstick
        X, Y, Z = m.shape
        # a great drum slung on the belly, its head facing forward
        zf = kb.front_z(m, 27, f.cx - 4, f.cx + 4)
        for z in range(zf + 1, zf + 8):
            for x in range(f.cx - 8, f.cx + 9):
                for y in range(19, 36):
                    d = ((x - f.cx) ** 2 + (y - 27.5) ** 2) ** 0.5
                    if d > 8: continue
                    if z == zf + 7: col = (214, 194, 150) if d < 7 else BONE_D
                    elif z in (zf + 1, zf + 6) and d > 6.8: col = BONE
                    else: col = WOOD if (x + y) % 5 else WOOD_D
                    if not m.c[x, y, z]: m.box(x, y, z, x, y, z, col, shade=0.05)
        m.box(f.cx - 1, 26, zf + 8, f.cx + 1, 29, zf + 8, RAG)                  # a red hand painted on the head
        # a crest of red feathers on the helm
        top = max(y for y in range(Y) if m.c[f.x0:f.x1 + 1, y, :].any())
        for i, x in enumerate(range(f.cx - 2, f.cx + 3)):
            m.box(x, top + 1, f.zf - 6, x, top + 3 + (2 - abs(i - 2)), f.zf - 6, RAG if i % 2 else (190, 40, 30))
    return orcify('militia.vox.gz', dress)


ORCS = {'orc_worker': orc_worker, 'orc_spearman': orc_spearman, 'orc_archer': orc_archer, 'orc_sapper': orc_sapper,
        'orc_shaman': orc_shaman, 'orc_healer': orc_healer, 'war_drummer': war_drummer}


if __name__ == '__main__':
    import sys
    preview(sys.argv[1:] or list(ORCS))
