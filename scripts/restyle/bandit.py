"""The bandit (see "waylay" on a lair in data/units.json), made by hand from the low-poly pathfinder (no Meshy model):
the same mesh, voxel copy and rig, repainted as a hooded outlaw of the forests. The owner's colour (the pathfinder's
hood and cloak) turns to a patched woodland green, the pale linen and tan leather to dull, dirty browns, the bare skin below the neck to leather wraps, and a dark
scarf is drawn up over the lower half of the face, so only the eyes show under the hood. A wild monster, so no owner's
colour is left.

Writes game/models/lowpoly/bandit{.msh.gz,_lite.msh.gz,.vox.gz,.rig.gz}. The geometry is the pathfinder's to the
triangle, so its rig fits as it is and is copied. Run: python3 scripts/restyle/bandit.py
"""
import gzip, os, shutil, struct, sys
sys.dont_write_bytecode = True
import numpy as np
import kb

LOW = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models', 'lowpoly') + os.sep
GREEN, GREEN_D, GREEN_L = (62, 90, 50), (42, 62, 36), (88, 112, 60)
BROWN, BROWN_D = (112, 86, 60), (90, 68, 48)
SCARF = (52, 40, 34)
LEATHER_D = (78, 58, 42)
SKIN = {(231, 154, 123), (202, 123, 105)}
# The pathfinder's colours and what each becomes (the owner's colour, A = 0, is the green cloth).
SWAP = {(202, 172, 148): BROWN, (217, 193, 167): BROWN, (189, 150, 128): BROWN_D, (238, 237, 235): (150, 140, 120)}


def noise(c):
    """A steady pseudo-random 0..1 per triangle (or voxel) middle, so the patches fall in patches."""
    x, y, z = c[..., 0], c[..., 1], c[..., 2]
    v = np.sin(x * 0.61 + y * 0.37) + np.sin(y * 0.53 - z * 0.71) + np.sin(z * 0.43 + x * 0.29)
    return (v + 3) / 6


def paint(rgb, team, n, scarf=False, body=False):
    """The colour a pathfinder's colour becomes at a spot whose patch noise is n (scarf: the lower face; body: below the neck)."""
    if team:
        return GREEN_D if n < 0.38 else GREEN_L if n > 0.7 else GREEN
    if scarf and rgb in SKIN:
        return SCARF
    if body and rgb in SKIN:
        return LEATHER_D  # bound wrists and leather patches
    return SWAP.get(rgb, rgb)


def face(mid, skin):
    """The face's box from the skin above the shoulders: (lowest y, the eyes' y, its front z)."""
    head = skin & (mid[:, 1] > 46)
    ys = mid[head, 1]
    lo, hi = ys.min(), ys.max()
    return lo, lo + (hi - lo) * 0.55, mid[head, 2].max()


def mesh(name, out):
    d = gzip.open(LOW + name + '.msh.gz').read()
    n = struct.unpack('<i', d[4:8])[0]
    a = np.frombuffer(d[8:8 + n * 48], np.uint8).reshape(n, 3, 16).copy()
    pos = a[:, :, :12].copy().view('<f4').reshape(n, 3, 3)
    mid = pos.mean(1)
    nz = noise(mid)
    skin = np.array([tuple(int(v) for v in a[t, 0, 12:15]) in SKIN for t in range(n)])
    lo, eyes, front = face(mid, skin)
    scarfed = 0
    for t in range(n):
        r, g, b, al = a[t, 0, 12:16]
        x, y, z = mid[t]
        low = lo - 1 <= y <= eyes
        rgb = paint((int(r), int(g), int(b)), al == 0, nz[t], low, y < lo - 1)
        scarfed += int(low and skin[t])
        a[t, :, 12:15] = rgb
        a[t, :, 15] = 255
    with open(LOW + out + '.msh.gz', 'wb') as f, gzip.GzipFile(fileobj=f, mode='wb', mtime=0) as g:
        g.write(d[:8] + a.tobytes() + d[8 + n * 48:])
    return scarfed


def voxels():
    m = kb.Model(LOW + 'pathfinder.vox.gz')
    xs, ys, zs = np.nonzero(m.c)
    pts = np.stack([xs, ys, zs], -1).astype(float)
    n = noise(pts)
    cols = [tuple(m.pal[m.c[x, y, z] - 1]) for x, y, z in zip(xs, ys, zs)]
    skin = np.array([c in SKIN for c in cols])
    lo, eyes, _ = face(pts, skin)
    new = m.c.copy()
    for (x, y, z), k, rgb in zip(zip(xs, ys, zs), n, cols):
        new[x, y, z] = m.colour(paint(rgb, rgb == (255, 0, 255), k, lo - 1 <= y <= eyes, y < lo - 1))
    m.c = new
    m.save(LOW + 'bandit.vox.gz')
    return m


if __name__ == '__main__':
    scarves = mesh('pathfinder', 'bandit'), mesh('pathfinder_lite', 'bandit_lite')
    m = voxels()
    shutil.copyfile(LOW + 'pathfinder.rig.gz', LOW + 'bandit.rig.gz')
    print('bandit written; scarf triangles near/lite:', scarves)
    if '--preview' in sys.argv:
        kb.sheet([('bandit', m)], '/tmp/bandit.png', sides=('front', 'left', 'back'), scale=6)
