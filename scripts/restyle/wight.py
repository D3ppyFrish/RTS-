"""The barrow wight (see "barrow" on a lair in data/units.json), made by hand from the low-poly knight (no Meshy model):
the same mesh, voxel copy and rig, repainted as one of the old dead in their grave gear. The bright plate is dulled to
old iron gone brown with rust in patches, the owner's colour (tabard, cape and plume) turned to rotted grave cloth in
mouldy grey-greens, the gold trim to green bronze, the shield's beast faded to bone, and two cold blue lights glow in
the helm's eye slit (written with A = 128, drawn lit). A wild monster, so no owner's colour is left.

Writes game/models/lowpoly/barrow_wight{.msh.gz,_lite.msh.gz,.vox.gz,.rig.gz}. The geometry is the knight's to the
triangle, so the knight's rig fits as it is and is copied. Run: python3 scripts/restyle/wight.py
"""
import gzip, os, shutil, struct, sys
sys.dont_write_bytecode = True
import numpy as np
import kb

LOW = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models', 'lowpoly') + os.sep
IRON, IRON_D, RUST, RUST_D = (142, 140, 134), (102, 100, 96), (152, 98, 62), (114, 74, 48)
CLOTH, CLOTH_D, CLOTH_L = (98, 110, 94), (70, 78, 68), (128, 136, 114)
BRONZE = (86, 120, 96)
BONE = (196, 190, 170)
LEATHER = (88, 68, 52)
DARK = (22, 22, 26)
EYE = (150, 220, 255)

# The knight's colours and what each becomes (the owner's colour, A = 0, is the cloth).
SWAP = {(150, 158, 176): 'iron', (96, 104, 122): 'iron_d', (222, 164, 38): BRONZE, (110, 70, 40): LEATHER,
        (226, 210, 176): BONE, (30, 28, 36): DARK}


def noise(c):
    """A steady pseudo-random 0..1 per triangle (or voxel) middle, so the rust and mould fall in patches."""
    x, y, z = c[..., 0], c[..., 1], c[..., 2]
    v = np.sin(x * 0.61 + y * 0.37) + np.sin(y * 0.53 - z * 0.71) + np.sin(z * 0.43 + x * 0.29)
    return (v + 3) / 6


def paint(rgb, team, n):
    """The colour a knight's colour becomes at a spot whose patch noise is n."""
    if team:
        return CLOTH_D if n < 0.4 else CLOTH_L if n > 0.68 else CLOTH
    to = SWAP.get(rgb, rgb)
    if to == 'iron': return RUST if n > 0.62 else IRON
    if to == 'iron_d': return RUST_D if n > 0.62 else IRON_D
    return to


def mesh(name, out):
    d = gzip.open(LOW + name + '.msh.gz').read()
    n = struct.unpack('<i', d[4:8])[0]
    a = np.frombuffer(d[8:8 + n * 48], np.uint8).reshape(n, 3, 16).copy()
    pos = a[:, :, :12].copy().view('<f4').reshape(n, 3, 3)
    mid = pos.mean(1)
    nz = noise(mid)
    # The helm: the plate (not the plume, which is the owner's colour) from the neck up, round the model's middle.
    helm = (mid[:, 1] > 48) & (mid[:, 1] < 56) & (np.abs(mid[:, 0] - 26.5) < 4.5) & (a[:, 0, 15] != 0)
    front = mid[helm, 2].max()
    cx = 26.5
    for t in range(n):
        r, g, b, al = a[t, 0, 12:16]
        rgb = paint((int(r), int(g), int(b)), al == 0, nz[t])
        alpha = 255
        x, y, z = mid[t]
        # The eye slit: two cold lights either side of the helm's middle, on its front face.
        if 50 <= y <= 52.2 and z >= front - 1.4 and 0.5 <= abs(x - cx) <= 3 and a[t, 0, 15] != 0:
            rgb, alpha = EYE, 128
        a[t, :, 12:15] = rgb
        a[t, :, 15] = alpha
    with open(LOW + out + '.msh.gz', 'wb') as f, gzip.GzipFile(fileobj=f, mode='wb', mtime=0) as g:
        g.write(d[:8] + a.tobytes() + d[8 + n * 48:])
    return int((a[:, 0, 15] == 128).sum())


def voxels():
    m = kb.Model(LOW + 'knight.vox.gz')
    xs, ys, zs = np.nonzero(m.c)
    n = noise(np.stack([xs, ys, zs], -1).astype(float))
    new = m.c.copy()
    for x, y, z, k in zip(xs, ys, zs, n):
        rgb = m.pal[m.c[x, y, z] - 1]
        new[x, y, z] = m.colour(paint(rgb, rgb == (255, 0, 255), k))
    m.c = new
    m.save(LOW + 'barrow_wight.vox.gz')


if __name__ == '__main__':
    eyes = mesh('knight', 'barrow_wight'), mesh('knight_lite', 'barrow_wight_lite')
    voxels()
    shutil.copyfile(LOW + 'knight.rig.gz', LOW + 'barrow_wight.rig.gz')
    print('barrow wight written; eye triangles near/lite:', eyes)
