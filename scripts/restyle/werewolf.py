"""The werewolf (see "hunt" on a lair in data/units.json), made from the low-poly gnoll (no Meshy model of its own): the
gnoll's hulking, hunched beast-man body, a third as tall again, its flail gone from the fist, repainted as a wolf that
walks like a man: grey fur, paler on the face and chest, a dark grey mane down the back where the gnoll's black one is,
the kilt left as torn brown breeches, and two silver eyes that glow (written with A = 128, drawn lit). A wild monster,
so no owner's colour.

Writes game/models/lowpoly/werewolf{.msh.gz,_lite.msh.gz,.vox.gz}; rig it after with scripts/rig-lowpoly.py werewolf
(the gnoll's hints). Run: python3 scripts/restyle/werewolf.py
"""
import gzip
import os
import struct
import sys
sys.dont_write_bytecode = True
import numpy as np

LOW = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models', 'lowpoly') + os.sep
GROW = 1.3          # a head taller than a gnoll, and as much broader
FLAIL_X = 9.5       # the flail hangs from the fist on the low x side, clear of the arm: everything further out goes
EYE = (209, 235, 255)
HAFT = [(53, 40, 32), (77, 67, 58), (101, 102, 97), (37, 28, 24)]

# The gnoll's colours and the werewolf's (the voxel copy's colours go to the nearest of these first).
SWAP = {
    (192, 135, 89): (160, 160, 166), (181, 140, 107): (178, 178, 184), (195, 173, 139): (214, 214, 218),
    (158, 135, 107): (140, 140, 147), (139, 110, 87): (124, 124, 131),                     # hide to grey fur
    (22, 22, 27): (84, 84, 94), (13, 15, 22): (70, 70, 80), (19, 12, 11): (62, 60, 66),     # black mane to dark grey
    (53, 40, 32): (90, 62, 38), (37, 28, 24): (68, 46, 30),                                 # kilt to torn breeches
    (101, 102, 97): (70, 56, 44), (77, 67, 58): (58, 46, 36),                               # iron bracers to leather
}
KEYS = np.array(list(SWAP), float)


def swap(rgb):
    k = KEYS[((KEYS - np.array(rgb, float)) ** 2).sum(1).argmin()]
    return SWAP[tuple(int(v) for v in k)]


def mesh(src, out, head):
    d = gzip.open(LOW + src + '.msh.gz').read()
    n = struct.unpack('<i', d[4:8])[0]
    a = np.frombuffer(d[8:8 + n * 48], np.uint8).reshape(n, 3, 16).copy()
    pos = a[:, :, :12].copy().view('<f4').reshape(n, 3, 3)
    mid = pos.mean(1)
    # The flail and what is left of its haft in the fist (iron, wood and leather below the bracer, by the hand).
    orig = a[:, 0, 12:15].astype(int)
    haft = np.isin(orig @ np.array([65536, 256, 1]), [c[0] * 65536 + c[1] * 256 + c[2] for c in HAFT])
    keep = (mid[:, 0] >= FLAIL_X) & ~(haft & (mid[:, 0] < 13) & (mid[:, 1] < 33))
    cx, y0, front = head
    for t in range(n):
        rgb = swap(tuple(int(v) for v in a[t, 0, 12:15]))
        alpha = 255
        x, y, z = mid[t]
        # The eyes: either side of the head's middle, on the front of the face under the brow.
        if y0 <= y <= y0 + 2.8 and z >= front - 3 and 1.0 <= abs(x - cx) <= 4.0 and sum(rgb) < 560:
            rgb, alpha = EYE, 128
        a[t, :, 12:15] = rgb
        a[t, :, 15] = alpha
    a = a[keep]
    pos = (pos[keep] * GROW).astype('<f4')
    a[:, :, :12] = pos.view(np.uint8).reshape(len(a), 3, 12)
    with open(LOW + out + '.msh.gz', 'wb') as f, gzip.GzipFile(fileobj=f, mode='wb', mtime=0) as g:
        g.write(b'MSHC' + struct.pack('<i', len(a)) + a.tobytes())
    return int((a[:, 0, 15] == 128).sum())


# The gnoll's head (its own voxels): the middle across, the eye line's height and the front of the face, by eye from
# the mesh (the snout's tip is at z 26, the nose at y 61, the ears rise from y 66 behind z 25).
HEAD = (37.5, 64.3, 25.5)


def voxels():
    d = gzip.open(LOW + 'gnoll.vox.gz').read()
    X, Y, Z, n = struct.unpack('<4i', d[4:20])
    pal = [tuple(d[20 + 3 * k:23 + 3 * k]) for k in range(n)]
    c = np.frombuffer(d[20 + 3 * n:20 + 3 * n + X * Y * Z], np.uint8).reshape(Z, Y, X).transpose(2, 1, 0).copy()
    c[:int(FLAIL_X), :, :] = 0
    new = [swap(p) for p in pal]
    NX, NY, NZ = (int(round(v * GROW)) for v in (X, Y, Z))
    ix = np.minimum((np.arange(NX) / GROW).astype(int), X - 1)
    iy = np.minimum((np.arange(NY) / GROW).astype(int), Y - 1)
    iz = np.minimum((np.arange(NZ) / GROW).astype(int), Z - 1)
    g = c[np.ix_(ix, iy, iz)]
    out = b'VOXC' + struct.pack('<4i', NX, NY, NZ, len(new)) + bytes(v for p in new for v in p)
    out += g.transpose(2, 1, 0).tobytes()
    with open(LOW + 'werewolf.vox.gz', 'wb') as f, gzip.GzipFile(fileobj=f, mode='wb', mtime=0) as gz:
        gz.write(out)


if __name__ == '__main__':
    head = HEAD
    eyes = mesh('gnoll', 'werewolf', head), mesh('gnoll_lite', 'werewolf_lite', head)
    voxels()
    print('werewolf written; head', tuple(round(v, 1) for v in head), 'eye triangles near/lite:', eyes)
