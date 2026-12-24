"""The Elves' hero, the wildwood queen (see "The Elves" in docs/rules.md), made by hand from the low-poly elf archer (no
Meshy model: Meshy was nearly out of credits): the same mesh, voxel copy and limbs, grown an eighth as big again so she
stands over her archers, and repainted as the glade folk's queen: the tunic a deep emerald, the leather dark heartwood,
the silver hair turned to gold. A crown of antlers rises from her brow, budding with leaves, a green stone glowing at
its front; the owner's colour stays where the archer wears it.

Writes game/models/lowpoly/wildwood_queen{.msh.gz,_lite.msh.gz,.vox.gz}; rig it after with scripts/rig-lowpoly.py
wildwood_queen (as the elf archer). Run: python3 scripts/restyle/wildwood_queen.py
"""
import gzip, os, struct, sys
sys.dont_write_bytecode = True
import numpy as np
import kb

LOW = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models', 'lowpoly') + os.sep
SRC = 'elf_archer'
OUT = 'wildwood_queen'
GROW = 1.125

# The elf archer's colours and the queen's (anything not listed stays).
SWAP = {
    (38, 58, 37): (30, 104, 54),       # the tunic: deep emerald
    (35, 27, 21): (52, 32, 22),        # leather: dark heartwood
    (45, 34, 26): (64, 40, 26),
    (75, 54, 42): (92, 60, 36),
    (215, 211, 205): (238, 204, 112),  # silver hair turned gold
    (102, 92, 90): (176, 146, 70),
}
ANTLER, ANTLER_D = (214, 192, 146), (160, 136, 96)
LEAF, LEAF_D = (96, 176, 70), (56, 128, 48)
GEM = (150, 255, 130)                  # a green stone in the crown's front, glowing


def swap(rgb):
    return SWAP.get(tuple(rgb), tuple(rgb))


def crown_voxels(m):
    """The crown in the voxel copy of the elf archer (its own coordinates): a thin band round the top of the head, and
    from it two antlers rising and branching outward, budding with leaves, a green stone at the band's front."""
    out = []
    top = max(y for y in range(m.shape[1]) if m.c[8:21, y, :].any())    # the top of the head, left of the bow
    xs, zs = np.nonzero(m.c[8:21, top - 2, :])
    cx, cz = xs.mean() + 8, zs.mean()
    r = 3.5
    for a in np.linspace(0, 2 * np.pi, 40, endpoint=False):
        out.append((int(round(cx + r * np.cos(a))), top - 1, int(round(cz + r * np.sin(a))), ANTLER_D))
    for side in (-1, 1):
        x, y, z = cx + side * 2.5, top, cz
        for j in range(9):                       # the beam, leaning out and back
            x += side * 0.45
            z -= 0.2
            y += 1
            out.append((int(round(x)), y, int(round(z)), ANTLER if j % 3 else ANTLER_D))
            if j in (2, 5):                      # tines forward and out
                for k in range(1, 4):
                    out.append((int(round(x + side * k * 0.7)), y + k, int(round(z + k * 0.6)), ANTLER))
                out.append((int(round(x + side * 2.8)), y + 4, int(round(z + 2.4)), LEAF))
        out.append((int(round(x)), y + 1, int(round(z)), LEAF))
        out.append((int(round(x + side)), y + 1, int(round(z)), LEAF_D))
        out.append((int(round(x)), y + 2, int(round(z)), LEAF))
    for k, a in enumerate(np.linspace(0, 2 * np.pi, 10, endpoint=False)):  # leaves round the band
        out.append((int(round(cx + (r + 1) * np.cos(a))), top, int(round(cz + (r + 1) * np.sin(a))), LEAF if k % 2 else LEAF_D))
    fx, fz = int(round(cx)), int(round(cz + r)) + 1
    out.append((fx, top - 1, fz, GEM))
    out.append((fx, top, fz, GEM))
    seen, uniq = set(), []
    for x, y, z, rgb in out:
        if (x, y, z) not in seen and 0 <= x < m.shape[0] and 0 <= z < m.shape[2]:
            seen.add((x, y, z))
            uniq.append((x, y, z, rgb))
    return uniq


def box(x0, y0, z0, s):
    """The 12 triangles of a cube s across from (x0, y0, z0), outward-facing."""
    c = np.array([[x0 + dx * s, y0 + dy * s, z0 + dz * s] for dx in (0, 1) for dy in (0, 1) for dz in (0, 1)], np.float32)
    faces = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
    tris = []
    for a, b, cc, d in faces:
        tris += [(c[a], c[b], c[cc]), (c[a], c[cc], c[d])]
    return tris


def mesh(src, out, crown):
    d = gzip.open(LOW + src + '.msh.gz').read()
    n = struct.unpack('<i', d[4:8])[0]
    a = np.frombuffer(d[8:8 + n * 48], np.uint8).reshape(n, 3, 16).copy()
    pos = a[:, :, :12].copy().view('<f4').reshape(n, 3, 3) * GROW
    a[:, :, :12] = pos.astype('<f4').view(np.uint8).reshape(n, 3, 12)
    for t in range(n):
        if a[t, 0, 15] == 0: continue  # the owner's colour stays
        rgb = swap(tuple(int(v) for v in a[t, 0, 12:15]))
        a[t, :, 12:15] = rgb
    extra = []
    for x, y, z, rgb in crown:
        for tri in box(x * GROW, y * GROW, z * GROW, GROW):
            row = np.zeros((3, 16), np.uint8)
            row[:, :12] = np.array(tri, '<f4').view(np.uint8).reshape(3, 12)
            row[:, 12:15] = rgb
            row[:, 15] = 128 if rgb == GEM else 255
            extra.append(row)
    a = np.concatenate([a, np.array(extra, np.uint8)]) if extra else a
    with open(LOW + out + '.msh.gz', 'wb') as f, gzip.GzipFile(fileobj=f, mode='wb', mtime=0) as g:
        g.write(b'MSHC' + struct.pack('<i', len(a)) + a.tobytes())
    return n, len(a)


def voxels(m, crown):
    """The voxel copy grown GROW times (nearest voxel), repainted, the crown added."""
    X, Y, Z = m.shape
    need = max(y for _, y, _, _ in crown) + 1
    if need > Y:                                    # room over the head for the antlers
        m.c = np.concatenate([m.c, np.zeros((X, need - Y, Z), m.c.dtype)], axis=1)
        X, Y, Z = m.c.shape
    for x, y, z, rgb in crown:
        m.c[x, y, z] = m.colour(rgb)
    nx, ny, nz = (int(round(v * GROW)) for v in (X, Y, Z))
    ix = np.minimum((np.arange(nx) / GROW).astype(int), X - 1)
    iy = np.minimum((np.arange(ny) / GROW).astype(int), Y - 1)
    iz = np.minimum((np.arange(nz) / GROW).astype(int), Z - 1)
    big = m.c[ix][:, iy][:, :, iz]
    pal = [swap(p) if p != (255, 0, 255) else p for p in m.pal]
    m.c = big
    m.pal = pal
    return m


if __name__ == '__main__':
    base = kb.Model(LOW + SRC + '.vox.gz')
    crown = crown_voxels(base)
    print('near', mesh(SRC, OUT, crown), 'lite', mesh(SRC + '_lite', OUT + '_lite', crown))
    queen = voxels(base, crown)
    queen.save(LOW + OUT + '.vox.gz')
    kb.sheet([(OUT, kb.Model(LOW + OUT + '.vox.gz'))], os.environ.get('PREVIEW', '/tmp/wildwood-queen.png'), sides=('front', 'left', 'back'), scale=4)
