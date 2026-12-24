"""The Reptilians' hero, the swamp king (see "The Reptilians" in docs/rules.md), made by hand from the low-poly scale guard
(no Meshy model: Meshy was nearly out of credits): the same mesh, voxel copy and limbs, grown a quarter as big again in
every way so it stands a head over its warriors, and repainted as the brood's oldest bull: the scales gone dark and mossy
with age, the pale throat yellowed to old ivory, the club's stone teeth turned black obsidian and the hide shield
darkened. A crown of bone spikes stands round the brow, and the owner's colour stays where the scale guard wears it.

Writes game/models/lowpoly/swamp_king{.msh.gz,_lite.msh.gz,.vox.gz}; rig it after with scripts/rig-lowpoly.py swamp_king
(the scale guard needs no hints, nor does the king). Run: python3 scripts/restyle/swamp_king.py
"""
import gzip, os, struct, sys
sys.dont_write_bytecode = True
import numpy as np
import kb

LOW = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models', 'lowpoly') + os.sep
SRC = 'scale_guard'
OUT = 'swamp_king'
GROW = 1.25

# The scale guard's colours and the king's (anything not listed stays).
SWAP = {
    (34, 66, 38): (44, 58, 30),      # scales: darker, mossier
    (49, 82, 51): (62, 76, 40),
    (18, 49, 24): (26, 38, 20),
    (78, 91, 70): (88, 92, 58),
    (241, 190, 138): (214, 196, 150),  # the pale throat and belly, old ivory
    (117, 108, 98): (44, 36, 54),    # the club's grey stone teeth: black obsidian
    (153, 145, 128): (70, 60, 84),
    (90, 64, 51): (70, 48, 36),      # hide and leather a shade darker
    (72, 49, 36): (58, 38, 28),
}
BONE, BONE_D = (230, 218, 186), (186, 170, 134)
GEM = (255, 200, 40)                 # an amber stone in the crown's front, lit like the brood's eyes


def swap(rgb):
    return SWAP.get(tuple(rgb), tuple(rgb))


def crown_voxels(m):
    """The bone crown in the voxel copy of the scale guard (its own coordinates): a round band two voxels deep set on the
    back of the skull behind the eyes (round the crest's middle, so not along the snout), and six spikes standing out
    of it, the tallest at the front over an amber stone."""
    out = []
    xs, zs = np.nonzero(m.c[24:46, 63, :])                  # the top of the skull, the crest on it
    cx, cz = xs.mean() + 24, zs.mean()
    r = 5.0
    top = 61
    ring = set()
    for a in np.linspace(0, 2 * np.pi, 64, endpoint=False):
        ring.add((int(round(cx + r * np.cos(a))), int(round(cz + r * np.sin(a)))))
    for y in (top - 1, top):
        for x, z in sorted(ring):
            out.append((x, y, z, BONE_D if (x + z + y) % 3 == 0 else BONE))
    for k, a in enumerate(np.linspace(0, 2 * np.pi, 6, endpoint=False) + np.pi / 2):   # the first spike at the front (+z)
        sx, sz = int(round(cx + r * np.cos(a))), int(round(cz + r * np.sin(a)))
        h = 5 if k == 0 else 3
        for j in range(1, h + 1):
            out.append((sx, top + j, sz, BONE if j < h else BONE_D))
    fx, fz = int(round(cx)), int(round(cz + r)) + 1
    out.append((fx, top - 1, fz, GEM))
    out.append((fx, top, fz, GEM))
    return out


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
    for x, y, z, rgb in crown:
        m.c[x, y, z] = m.colour(rgb)
    X, Y, Z = m.shape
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
    king = voxels(base, crown)
    king.save(LOW + OUT + '.vox.gz')
    kb.sheet([(OUT, kb.Model(LOW + OUT + '.vox.gz'))], os.environ.get('PREVIEW', '/tmp/swamp-king.png'), sides=('front', 'left', 'back'), scale=4)
