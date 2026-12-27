#!/usr/bin/env python3
"""The city-states' goblins, ogres, kobolds, troll and merfolk, the witch and the pirate, reshaped from rigged
low-poly units (no Meshy model).

The first goblins, ogres and kobolds (citystates.py, then voxel-lowpoly.py) were boxes too blocky for rig-lowpoly.py
to find arms on, so they stood stiff. These are made instead from units that already rig well, the Meshy-designed
Orcs and Reptilians, by moving their triangles and adding a few: every corner is moved by a smooth function of where
it is (the head grown or shrunk about the neck, the legs shortened, the body broadened, an ogre's belly pushed out),
so the surface stays whole and the arms stay apart from the body. What the donor holds is kept, taken away, put in
the other hand as well (mirrored), or swapped for something new (a bomb, a boulder, a sling); ears, eyes, tusks and
horns are added as small closed shapes. The skin and scales are repainted colour for colour.

The troll, the two merfolk and the pirate came the same way later (they were the last people in the block look, and
stood stiff too): the troll is the orc worker grown tall, long-armed and stooped (a shape's `lean`; its `weld` keeps
the skin whole at the shoulder when an arm is lengthened or carried forward, where a tear would leave the model
hollow there and the rig without that arm), the merfolk the Elves' worker cut flat under the belt (`Build.cut_off`)
and set on a tail (`tube` along a `curve`), the pirate the Settlers' foreman with his shirt cut into stripes
(`cut_bands`). A shape set against the body should share no room with it: the model is filled by counting the skins a
line crosses, and where two closed shapes overlap the count comes out even, which is hollow. A pole that reaches over
the head leans forward past the body's highest point (`pole_in_fist`), or the rig takes what is up there for something
worn on the back.

Then the model is scaled to its height and written as the low-poly files the game reads:

  game/models/lowpoly/NAME.msh.gz, NAME_lite.msh.gz   both meshes (MSHC, see meshy-lowpoly.py)
  game/models/lowpoly/NAME.vox.gz                       the voxel copy (VOXC), filled from the near mesh

Run scripts/rig-lowpoly.py NAME afterwards for the rig (needs numpy and scipy, as this does).

Usage: scripts/restyle/reshape.py [NAME ...]     (all of them without a name)
"""
import os, sys, gzip, struct, colorsys
import numpy as np
from scipy import ndimage as ndi
from scipy.spatial import cKDTree

LOW = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models', 'lowpoly'))
S = 3  # the rig's fine voxels to a coarse one
JOINTS = ['waist', 'neck', 'shoulderL', 'elbowL', 'wristL', 'handL', 'shoulderR', 'elbowR', 'wristR', 'handR',
          'hipL', 'kneeL', 'ankleL', 'hipR', 'kneeR', 'ankleR']
PELVIS, CHEST, HEAD, UARM_L, FARM_L, HAND_L, UARM_R, FARM_R, HAND_R = 1, 2, 3, 4, 5, 6, 7, 8, 9
ARMS = (UARM_L, FARM_L, HAND_L, UARM_R, FARM_R, HAND_R)
TEAM = (215, 0, 0, 0)  # the owner's colour (A = 0, R its shade)

GOB, GOB_D, GOB_DD, GOB_L = (150, 184, 70), (128, 162, 56), (104, 136, 44), (176, 186, 110)
GOB_EYE = (255, 220, 40)                     # lit in the game (Sculpted.GoblinEye), the kobolds' too
OGRE, OGRE_D, OGRE_DD, OGRE_L = (200, 178, 122), (176, 154, 102), (148, 128, 84), (214, 194, 146)
KOBOLD, KOBOLD_D, KOBOLD_DD, KOBOLD_L = (182, 86, 42), (156, 70, 34), (118, 52, 26), (206, 118, 66)
BONE, BONE_D = (232, 220, 190), (196, 182, 150)
IRON, IRON_D = (66, 64, 70), (40, 38, 44)
STONE, STONE_D = (128, 124, 118), (96, 92, 88)
LEATHER = (110, 72, 40)
CANDLE = (255, 236, 150)                     # lit (the digger's candle)
CRYSTAL = (150, 110, 255)                    # lit (the digger's crystal)
FUSE = (255, 130, 30)                        # lit (the bomb's fuse)


# ---- reading and writing --------------------------------------------------------------------------------

def load_mesh(path):
    d = gzip.open(path, 'rb').read()
    assert d[:4] == b'MSHC', path
    n = struct.unpack('<i', d[4:8])[0]
    a = np.frombuffer(d, np.dtype([('p', '<f4', 3), ('c', 'u1', 4)]), n * 3, 8)
    return a['p'].reshape(n, 3, 3).astype(np.float64), a['c'].reshape(n, 3, 4)[:, 0].copy()


def save_mesh(path, T, C):
    body = bytearray(b'MSHC' + struct.pack('<i', len(T)))
    pos = T.astype(np.float32)
    for t in range(len(T)):
        rgba = bytes(int(v) for v in C[t])
        for k in range(3): body += pos[t, k].tobytes() + rgba
    with open(path, 'wb') as fh, gzip.GzipFile(fileobj=fh, mode='wb', mtime=0) as g: g.write(bytes(body))


def load_rig(name):
    """The donor's rig: its height, its joints (in the mesh's own units) and the part of each triangle of both meshes."""
    d = gzip.open(f'{LOW}/{name}.rig.gz', 'rb').read()
    assert d[:4] == b'RIGC'
    version = struct.unpack_from('<i', d, 4)[0]
    o = 8
    h, lo, weapon = struct.unpack_from('<ffi', d, o); o += 12
    J = {}
    for j in JOINTS:
        v = np.array(struct.unpack_from('<3f', d, o)); o += 12
        if not np.isnan(v).any(): J[j] = v
    if version >= 2: o += 2 * 12                  # where wings grow from the back (rig-lowpoly.py's backwings)
    o += 2 * 32                                   # what each hand holds
    X, Y, Z = struct.unpack_from('<3i', d, o); o += 12 + X * Y * Z
    parts = []
    for _ in range(2):
        n = struct.unpack_from('<i', d, o)[0]; o += 4
        parts.append(np.frombuffer(d, np.uint8, n, o).copy()); o += n * 4
    return dict(h=h, lo=lo, weapon=weapon, J=J, near=parts[0], lite=parts[1])


def save_vox(path, T, C):
    """The voxel copy: inside the near mesh (and each added shape), coloured from the nearest triangle."""
    N = [int(np.ceil(T[..., i].max())) + 1 for i in range(3)]
    solid = parity_fill(T, N)
    solid = ndi.binary_closing(solid, np.ones((3, 3, 3), bool), border_value=0) | solid
    keys = [tuple(int(v) for v in c) for c in C]
    pal = sorted(set(keys))
    index = {k: i + 1 for i, k in enumerate(pal)}
    mid = T.mean(1)
    tree = cKDTree(mid)
    ix = np.argwhere(solid)
    _, near = tree.query(ix + 0.5)
    cells = np.zeros(N, np.uint8)
    cells[ix[:, 0], ix[:, 1], ix[:, 2]] = [index[keys[t]] for t in near]
    rgb = [(255, 0, 255) if k[3] == 0 else k[:3] for k in pal]
    data = b'VOXC' + struct.pack('<4i', *N, len(rgb)) + b''.join(bytes(c) for c in rgb) + cells.transpose(2, 1, 0).tobytes()
    with open(path, 'wb') as fh, gzip.GzipFile(fileobj=fh, mode='wb', mtime=0) as g: g.write(data)
    return N, int(solid.sum())


def parity_fill(T, N):
    """Voxels whose centres are inside the surface, counted along z (as rig-lowpoly.py's voxelise)."""
    X, Y, Z = N
    hits = {}
    for a, b, c in T:
        x0 = max(0, int(np.floor(min(a[0], b[0], c[0]) - 0.5))); x1 = min(X - 1, int(np.ceil(max(a[0], b[0], c[0]) - 0.5)))
        y0 = max(0, int(np.floor(min(a[1], b[1], c[1]) - 0.5))); y1 = min(Y - 1, int(np.ceil(max(a[1], b[1], c[1]) - 0.5)))
        if x1 < x0 or y1 < y0: continue
        d = (b[1] - c[1]) * (a[0] - c[0]) + (c[0] - b[0]) * (a[1] - c[1])
        if abs(d) < 1e-12: continue
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5, indexing='ij')
        l1 = ((b[1] - c[1]) * (gx - c[0]) + (c[0] - b[0]) * (gy - c[1])) / d
        l2 = ((c[1] - a[1]) * (gx - c[0]) + (a[0] - c[0]) * (gy - c[1])) / d
        l3 = 1 - l1 - l2
        zz = l1 * a[2] + l2 * b[2] + l3 * c[2]
        for i, j in np.argwhere((l1 >= 0) & (l2 >= 0) & (l3 >= 0)):
            hits.setdefault((x0 + i, y0 + j), []).append(zz[i, j])
    out = np.zeros(N, bool)
    for (x, y), h in hits.items():
        h = sorted(h)
        for i in range(0, len(h) - 1, 2):
            z0 = int(np.ceil(h[i] - 0.5)); z1 = int(np.floor(h[i + 1] - 0.5))
            if z1 >= z0: out[x, y, max(0, z0):min(Z, z1 + 1)] = True
    return out


def close_holes(T):
    """Fans over every hole in a triangle soup (its open edges chained into loops), facing the way the surface round
    it faces. Returns the new triangles and, for each, the triangle beside it (for its colour and part)."""
    P = np.round(T.reshape(-1, 3), 4)
    _, idx = np.unique(P, axis=0, return_inverse=True)
    idx = idx.reshape(-1, 3)
    pos = {int(i): T.reshape(-1, 3)[n] for n, i in enumerate(idx.ravel())}
    count, owner = {}, {}
    for t, (a, b, c) in enumerate(idx):
        for e in ((a, b), (b, c), (c, a)):
            key = (min(e), max(e))
            count[key] = count.get(key, 0) + 1
            owner[(int(e[0]), int(e[1]))] = t
    nxt = {}
    for (a, b), t in owner.items():
        if count[(min(a, b), max(a, b))] == 1: nxt.setdefault(a, []).append((b, t))
    tris, src = [], []
    used = set()
    for start in list(nxt):
        for b0, t0 in nxt[start]:
            if (start, b0) in used: continue
            loop, ts, a, b = [start], [t0], start, b0
            used.add((start, b0))
            while b != start and len(loop) < 10000:
                loop.append(b)
                cand = [(c, t) for c, t in nxt.get(b, []) if (b, c) not in used]
                if not cand: break
                c, t = cand[0]; used.add((b, c)); ts.append(t); a, b = b, c
            if b != start or len(loop) < 3: continue
            ring = [pos[i] for i in loop]
            mid = np.mean(ring, 0)
            for i in range(len(ring)):
                tris.append((ring[(i + 1) % len(ring)], ring[i], mid)); src.append(ts[i])
    if not tris: return np.zeros((0, 3, 3)), np.zeros(0, int)
    return np.array(tris), np.array(src)


# ---- shapes -----------------------------------------------------------------------------------------------

def frame_of(axis):
    """Two unit vectors square to axis and to each other."""
    a = axis / np.linalg.norm(axis)
    up = np.array([0.0, 1.0, 0.0]) if abs(a[1]) < 0.9 else np.array([1.0, 0.0, 0.0])
    u = np.cross(a, up); u /= np.linalg.norm(u)
    return u, np.cross(a, u)


def cone(base, tip, ru, rv=None, sides=5, u=None):
    """A closed cone (a pyramid of `sides` faces) from an elliptical base (radii ru, rv along u and the third axis) to a point."""
    base, tip = np.asarray(base, float), np.asarray(tip, float)
    rv = ru if rv is None else rv
    fu, fv = frame_of(tip - base)
    if u is not None:
        a = (tip - base) / np.linalg.norm(tip - base)
        fu = np.asarray(u, float) - a * np.dot(u, a); fu /= np.linalg.norm(fu); fv = np.cross(a, fu)
    ring = [base + fu * ru * np.cos(t) + fv * rv * np.sin(t) for t in np.linspace(0, 2 * np.pi, sides, endpoint=False)]
    tris = []
    for k in range(sides):
        a, b = ring[k], ring[(k + 1) % sides]
        tris += [(a, b, tip), (b, a, base)]
    return np.array(tris)


def horn(base, points, r, sides=5):
    """A curved horn: a run of frusta through `points`, narrowing to a point at the last."""
    pts = [np.asarray(base, float)] + [np.asarray(p, float) for p in points]
    rs = np.linspace(r, 0.0, len(pts))
    rings = []
    for i, p in enumerate(pts):
        d = pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]
        fu, fv = frame_of(d)
        rings.append([p + (fu * np.cos(t) + fv * np.sin(t)) * rs[i] for t in np.linspace(0, 2 * np.pi, sides, endpoint=False)])
    tris = []
    for i in range(len(pts) - 1):
        for k in range(sides):
            a, b = rings[i][k], rings[i][(k + 1) % sides]
            c, e = rings[i + 1][k], rings[i + 1][(k + 1) % sides]
            tris += [(a, b, e), (a, e, c)]
    for k in range(sides):
        tris.append((rings[0][(k + 1) % sides], rings[0][k], pts[0]))
    return np.array(tris)


def tube(points, ru, rv=None, sides=6, u=None):
    """A closed tube through `points` with a ring at each: radii ru across `u` (or the frame's own first axis) and rv
    across the other, a number or one for each point (0 closes it to a point there). A blade, a tail, a pole."""
    pts = [np.asarray(p, float) for p in points]
    n = len(pts)
    ru = np.broadcast_to(np.asarray(ru, float), (n,))
    rv = ru if rv is None else np.broadcast_to(np.asarray(rv, float), (n,))
    rings = []
    for i, p in enumerate(pts):
        d = pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]
        a = d / np.linalg.norm(d)
        if u is None: fu, fv = frame_of(d)
        else:
            fu = np.asarray(u, float) - a * np.dot(u, a); fu /= np.linalg.norm(fu); fv = np.cross(a, fu)
        rings.append([p + fu * ru[i] * np.cos(t) + fv * rv[i] * np.sin(t) for t in np.linspace(0, 2 * np.pi, sides, endpoint=False)])
    tris = []
    for i in range(n - 1):
        for k in range(sides):
            a, b = rings[i][k], rings[i][(k + 1) % sides]
            c, e = rings[i + 1][k], rings[i + 1][(k + 1) % sides]
            tris += [(a, b, e), (a, e, c)]
    for k in range(sides):
        tris.append((rings[0][(k + 1) % sides], rings[0][k], pts[0]))
        tris.append((rings[-1][k], rings[-1][(k + 1) % sides], pts[-1]))
    tris = np.array(tris)
    area = np.linalg.norm(np.cross(tris[:, 1] - tris[:, 0], tris[:, 2] - tris[:, 0]), axis=1)
    return tris[area > 1e-9]


def box(centre, half):
    c, h = np.asarray(centre, float), np.asarray(half, float)
    v = np.array([[x, y, z] for x in (-1, 1) for y in (-1, 1) for z in (-1, 1)], float) * h + c
    q = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
    return np.array([t for a, b, e, f in q for t in ((v[a], v[b], v[e]), (v[a], v[e], v[f]))])


def blob(centre, r, seed, squash=(1.0, 1.0, 1.0), rough=0.18):
    """A rough rock or a bomb: an icosahedron split once, its corners pushed in and out a little."""
    t = (1 + 5 ** 0.5) / 2
    V = [(-1, t, 0), (1, t, 0), (-1, -t, 0), (1, -t, 0), (0, -1, t), (0, 1, t), (0, -1, -t), (0, 1, -t),
         (t, 0, -1), (t, 0, 1), (-t, 0, -1), (-t, 0, 1)]
    F = [(0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11), (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6), (7, 1, 8),
         (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9), (4, 9, 5), (2, 4, 11), (6, 2, 10), (8, 6, 7), (9, 8, 1)]
    V = [np.array(v, float) / np.linalg.norm(v) for v in V]
    mids = {}
    def mid(a, b):
        k = (min(a, b), max(a, b))
        if k not in mids:
            m = V[a] + V[b]; V.append(m / np.linalg.norm(m)); mids[k] = len(V) - 1
        return mids[k]
    F2 = []
    for a, b, c in F:
        ab, bc, ca = mid(a, b), mid(b, c), mid(c, a)
        F2 += [(a, ab, ca), (b, bc, ab), (c, ca, bc), (ab, bc, ca)]
    rng = np.random.default_rng(seed)
    P = np.array(V) * (1 + rng.uniform(-rough, rough, (len(V), 1))) * r * np.asarray(squash) + np.asarray(centre, float)
    return P[np.array(F2)]


def paint(tris, rgb, lit=False):
    rgb = tuple(rgb)
    return tris, np.array([(*rgb, 128 if lit else 255)] * len(tris), np.uint8)


def shaded(tris, light, dark):
    """Each face light or dark by which way it faces (up and to the front light, the rest dark)."""
    n = np.cross(tris[:, 1] - tris[:, 0], tris[:, 2] - tris[:, 0])
    n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)
    up = n @ np.array([0.3, 0.8, 0.5]) > 0.1
    return tris, np.array([(*(light if u else dark), 255) for u in up], np.uint8)


# ---- the reshaping ----------------------------------------------------------------------------------------

def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


class Shape:
    """How a donor is reshaped. Distances are shares of the donor's height."""
    def __init__(self, head=1.0, sx=1.0, sz=1.0, legs=1.0, belly=0.0, belly_y=0.42, arms=1.0, neck_drop=0.0, sx_legs=None, lower=None, lean=0.0,
                 weld=0.0):
        self.lower = lower or {}
        self.lean = lean
        self.weld = weld            # the stretch of an arm, from where its skin joins the trunk's, over which its changes ease in
        self.sx_legs = sx if sx_legs is None else sx_legs
        self.head, self.sx, self.sz, self.legs, self.belly, self.belly_y, self.arms, self.neck_drop = head, sx, sz, legs, belly, belly_y, arms, neck_drop


class Donor:
    def __init__(self, name):
        self.name = name
        self.rig = load_rig(name)
        self.J = self.rig['J']
        self.H = self.rig['h']
        self.lo = self.rig['lo']
        feet = [self.J[k] for k in ('ankleL', 'ankleR') if k in self.J]
        self.cx = float(np.mean([f[0] for f in feet]))
        self.cz = float(np.mean([f[2] for f in feet]))
        self.hip_y = float(np.mean([self.J[k][1] for k in ('hipL', 'hipR') if k in self.J]))
        self.meshes = {}
        for suffix, key in (('', 'near'), ('_lite', 'lite')):
            T, C = load_mesh(f'{LOW}/{name}{suffix}.msh.gz')
            assert len(T) == len(self.rig[key]), (name, suffix, len(T), len(self.rig[key]))
            self.meshes[key] = (T, C, self.rig[key].copy())

    def weapon_hand(self):
        """The side (L or R) of the hand the donor's weapon is in (the rig's -1 is the -x side, L)."""
        return 'L' if self.rig['weapon'] < 0 else 'R'

    def item(self, key, side, beyond=0.05):
        """The triangles of what the hand on `side` holds: its hand's, farther than `beyond` from the wrist."""
        T, C, part = self.meshes[key]
        hand = HAND_L if side == 'L' else HAND_R
        wrist = self.J['wrist' + side]
        far = np.linalg.norm(T.mean(1) - wrist, axis=1) > beyond * self.H
        return (part == hand) & far

    def eased(self, P, part, parts, s):
        """How much of an arm's change each point takes: all of it, or with the shape's `weld` nothing where the
        arm's skin joins the trunk's and all of it that far out from there, so the skin at the shoulder stays whole
        (lengthened or carried forward whole, an arm tears off the chest, and a model filled by counting the skins
        a line crosses comes out hollow along the tear)."""
        m = np.isin(part, parts)
        if m.ndim < P.ndim - 1: m = m[..., None]
        m = np.broadcast_to(m, P.shape[:-1])
        if not s.weld: return m.astype(float)
        T, tp = (P, part) if P.ndim == 3 else (self.meshes['near'][0], self.meshes['near'][2])
        arm = np.isin(tp, parts)
        if not arm.any() or arm.all(): return m.astype(float)
        a = np.unique(T[arm].reshape(-1, 3), axis=0)
        seam = a[cKDTree(np.unique(T[~arm].reshape(-1, 3), axis=0)).query(a)[0] < 1e-4]
        if not len(seam): return m.astype(float)
        far = cKDTree(seam).query(P.reshape(-1, 3))[0].reshape(P.shape[:-1])
        return m * smooth(0.0, s.weld * self.H, far)

    def warp(self, P, part, s):
        """Every point moved by the shape: head about the neck, legs shortened, the body broadened, the belly out."""
        H, J = self.H, self.J
        x, y, z = P[..., 0], P[..., 1], P[..., 2]
        out = P.copy()
        ease = {side: self.eased(P, part, parts, s) for side, parts in (('L', (UARM_L, FARM_L, HAND_L)), ('R', (UARM_R, FARM_R, HAND_R)))} if s.weld else None
        armish = np.isin(part, ARMS)
        if armish.ndim < P.ndim - 1: armish = armish[..., None]
        armish = np.broadcast_to(armish, x.shape)
        # the head grown about the neck (only near it: not a hand raised beside it)
        neck = J['neck']
        r = np.hypot(x - neck[0], z - neck[2])
        w = smooth(neck[1] - 0.025 * H, neck[1] + 0.04 * H, y) * (1 - smooth(0.13 * H, 0.2 * H, r)) * ~armish
        pivot = neck + np.array([0, -s.neck_drop * H, 0])
        grown = pivot + (P - neck) * s.head
        out += w[..., None] * (grown - P)
        # an ogre's belly: the front of the trunk pushed forward and out
        if s.belly:
            by = self.lo + s.belly_y * H
            g = np.exp(-((y - by) / (0.13 * H)) ** 2 - ((x - self.cx) / (0.17 * H)) ** 2) * ~armish
            front = smooth(self.cz - 0.04 * H, self.cz + 0.05 * H, z)
            out[..., 2] += s.belly * H * g * front
            out[..., 0] += (x - self.cx) * s.belly * 1.6 * g
        # an arm held up and out lowered toward the side, turned about its shoulder (the turn eased in over the
        # first stretch of the upper arm, so the skin at the shoulder stays whole)
        for side, angle in s.lower.items():
            sh = J['shoulder' + side]
            parts = (UARM_L, FARM_L, HAND_L) if side == 'L' else (UARM_R, FARM_R, HAND_R)
            m = np.isin(part, parts)
            if m.ndim < P.ndim - 1: m = m[..., None]
            m = np.broadcast_to(m, x.shape)
            d = out - sh
            reach = np.linalg.norm(d, axis=-1)
            a = np.radians(angle) * smooth(0.0, 0.1 * H, reach) * m * (-1 if side == 'R' else 1)
            c, sn = np.cos(a), np.sin(a)
            nx = d[..., 0] * c - d[..., 1] * sn
            ny = d[..., 0] * sn + d[..., 1] * c
            out[..., 0] = sh[0] + nx; out[..., 1] = sh[1] + ny
        # arms lengthened (or shortened) down from the shoulder
        if s.arms != 1.0:
            for side, parts in (('L', (UARM_L, FARM_L, HAND_L)), ('R', (UARM_R, FARM_R, HAND_R))):
                sh = J.get('shoulder' + side)
                if sh is None: continue
                m = np.isin(part, parts)
                if m.ndim < P.ndim - 1: m = m[..., None]
                m = np.broadcast_to(m, x.shape)
                if ease: out = np.where(m[..., None], sh + (out - sh) * (1 + (s.arms - 1) * ease[side][..., None]), out)
                else: out[m] = sh + (out[m] - sh) * s.arms
        # legs shortened: what is below the hips squeezed, what is above it let down
        y2 = out[..., 1]
        below = y2 < self.hip_y
        out[..., 1] = np.where(below, self.lo + (y2 - self.lo) * s.legs, y2 - (self.hip_y - self.lo) * (1 - s.legs))
        # broader or slimmer about the line through the feet (the legs by their own measure: an ogre's feet stay
        # under him, or the rig's finder takes them for something else)
        t = smooth(self.lo + (self.hip_y - self.lo) * s.legs * 0.6, self.lo + (self.hip_y - self.lo) * s.legs * 1.2, out[..., 1])
        sx = s.sx_legs + (s.sx - s.sx_legs) * t
        out[..., 0] = self.cx + (out[..., 0] - self.cx) * sx
        out[..., 2] = self.cz + (out[..., 2] - self.cz) * s.sz
        # bent forward from the hips (a troll's stoop): everything above them carried forward by its height over them
        # (an arm goes whole with its shoulder, and hangs straight down from it)
        if s.lean:
            top = self.lo + (self.hip_y - self.lo) * s.legs
            over = np.maximum(out[..., 1] - top, 0)
            for side, parts in (('L', (UARM_L, FARM_L, HAND_L)), ('R', (UARM_R, FARM_R, HAND_R))):
                sh = J.get('shoulder' + side)
                if sh is None: continue
                m = np.isin(part, parts)
                if m.ndim < P.ndim - 1: m = m[..., None]
                m = np.broadcast_to(m, x.shape)
                shoulder = sh[1] - (self.hip_y - self.lo) * (1 - s.legs) - top
                over = np.where(m, over + (shoulder - over) * ease[side] if ease else shoulder, over)
            out[..., 2] += s.lean * over
        return out

    def joint(self, name, s, part):
        return self.warp(self.J[name][None], np.array([part]), s)[0]


def recolour(C, table):
    """Colours swapped by the table (an exact colour, or a test on its hue, saturation and value, to a new one)."""
    out = C.copy()
    for i, c in enumerate(C):
        if c[3] == 0: continue
        key = tuple(int(v) for v in c[:3])
        if key in table:
            out[i, :3] = table[key]; continue
        h, s_, v = colorsys.rgb_to_hsv(*(np.array(key) / 255))
        for test, new in table.get('tests', []):
            if test(h, s_, v):
                out[i, :3] = new(key) if callable(new) else new
                break
    return out


def surface_z(T, x, y, front=True):
    """Where a line along z through (x, y) first meets the surface from the front (or from behind)."""
    a, b, c = T[:, 0], T[:, 1], T[:, 2]
    d = (b[:, 1] - c[:, 1]) * (a[:, 0] - c[:, 0]) + (c[:, 0] - b[:, 0]) * (a[:, 1] - c[:, 1])
    ok = np.abs(d) > 1e-12
    d = np.where(ok, d, 1)
    l1 = ((b[:, 1] - c[:, 1]) * (x - c[:, 0]) + (c[:, 0] - b[:, 0]) * (y - c[:, 1])) / d
    l2 = ((c[:, 1] - a[:, 1]) * (x - c[:, 0]) + (a[:, 0] - c[:, 0]) * (y - c[:, 1])) / d
    l3 = 1 - l1 - l2
    hit = ok & (l1 >= 0) & (l2 >= 0) & (l3 >= 0)
    z = (l1 * a[:, 2] + l2 * b[:, 2] + l3 * c[:, 2])[hit]
    return z.max() if front else z.min()


def head_box(T, part):
    """The head's triangles' bounds: centre, half sizes, its front (largest z) at eye height."""
    m = part == HEAD
    if not m.any(): raise SystemExit('no head found in the donor')
    P = T[m].reshape(-1, 3)
    lo, hi = P.min(0), P.max(0)
    return (lo + hi) / 2, (hi - lo) / 2, lo, hi


class Build:
    """One reshaped model: the donor's meshes moved, with things taken away and added, for both levels of detail."""
    def __init__(self, donor, shape):
        self.d, self.s = donor, shape
        self.mesh = {k: [T.copy(), C.copy(), part.copy()] for k, (T, C, part) in donor.meshes.items()}
        self.extra = []      # (tris, colours) added to both meshes after the warp

    def drop(self, sel):
        """The triangles `sel` picks taken away, and the holes they leave closed (the mesh is one welded piece, and
        a hole would spoil the inside-out counting that fills it with voxels)."""
        for k in self.mesh:
            T, C, part = self.mesh[k]
            keep = ~sel(k)
            T, C, part = T[keep], C[keep], part[keep]
            cap = close_holes(T)
            self.mesh[k] = [np.concatenate([T, cap[0]]), np.concatenate([C, C[cap[1]]]), np.concatenate([part, part[cap[1]]])]

    def cut_off(self, level, parts, also=None):
        """What lies under `level` of the triangles of `parts` taken away, those across it cut along it, and the flat
        hole that leaves closed (a body cut at the waist for a tail to go on from there: a flat cut, so that what is
        set against it shares no room with it). `also` picks more of the donor's triangles to take away whole."""
        def cross(a, c):
            lo, hi = (a, c) if (a[1], a[0], a[2]) < (c[1], c[0], c[2]) else (c, a)      # the same point from either side
            p = lo + (hi - lo) * ((level - lo[1]) / (hi[1] - lo[1])); p[1] = level
            return p
        for k in self.mesh:
            T, C, part = self.mesh[k]
            sel = np.isin(part, parts)
            gone = also(k) if also else np.zeros(len(T), bool)
            out, src = [], []
            for t, tri in enumerate(T):
                if gone[t] or (sel[t] and tri[:, 1].max() <= level): continue
                if not sel[t] or tri[:, 1].min() >= level:
                    out.append(tri); src.append(t); continue
                poly = []
                for a, c in zip(tri, np.roll(tri, -1, axis=0)):
                    if a[1] >= level: poly.append(a)
                    if (a[1] >= level) != (c[1] >= level): poly.append(cross(a, c))
                for i in range(1, len(poly) - 1):
                    out.append(np.array([poly[0], poly[i], poly[i + 1]])); src.append(t)
            T, src = np.array(out), np.array(src)
            C, part = C[src], part[src]
            cap = close_holes(T)
            self.mesh[k] = [np.concatenate([T, cap[0]]), np.concatenate([C, C[cap[1]]]), np.concatenate([part, part[cap[1]]])]

    def mirror_item(self, side):
        """What the hand on `side` holds put in the other hand too, mirrored across the body."""
        d = self.d
        other = 'R' if side == 'L' else 'L'
        for k in self.mesh:
            T, C, part = self.mesh[k]
            m = d.item(k, side, beyond=0.035)
            M = T[m][:, ::-1].copy()                  # corners reversed: a mirror turns the faces inside out
            M[..., 0] = 2 * d.cx - M[..., 0]
            src = d.J['wrist' + side].copy(); src[0] = 2 * d.cx - src[0]
            M += d.J['wrist' + other] - src
            hand = HAND_R if other == 'R' else HAND_L
            self.mesh[k] = [np.concatenate([T, M]), np.concatenate([C, C[m]]), np.concatenate([part, np.full(len(M), hand, np.uint8)])]

    def paint(self, table):
        for k in self.mesh:
            self.mesh[k][1] = recolour(self.mesh[k][1], table)

    def head_colour(self, rgb):
        """The owner's colour on the head (a crest, a hood) painted over: a kobold's head is its scales."""
        for k in self.mesh:
            T, C, part = self.mesh[k]
            m = (part == HEAD) & (C[:, 3] == 0)
            C[m] = (*rgb, 255)

    def warp(self):
        for k in self.mesh:
            T, C, part = self.mesh[k]
            self.mesh[k][0] = self.d.warp(T, part, self.s)
        self.head = head_box(self.mesh['near'][0], self.mesh['near'][2])

    def hand(self, side):
        return self.d.joint('hand' + side, self.s, HAND_L if side == 'L' else HAND_R)

    def fist(self, side):
        """The middle of the hand on `side` as it is now (what it held taken away): where a new shaft goes through."""
        T, _, part = self.mesh['near']
        return T[part == (HAND_L if side == 'L' else HAND_R)].reshape(-1, 3).mean(0)

    def wrist(self, side):
        return self.d.joint('wrist' + side, self.s, HAND_L if side == 'L' else HAND_R)

    def add(self, tc):
        self.extra.append(tc)

    def write(self, out, height):
        """Scaled to `height` voxels tall, set on the origin, written as the three files."""
        T0 = self.mesh['near'][0]
        P = np.concatenate([T0.reshape(-1, 3)] + [t.reshape(-1, 3) for t, _ in self.extra])
        lo, hi = P.min(0), P.max(0)
        k = (height - 0.5) / (hi[1] - lo[1])
        place = lambda T: (T - lo) * k
        res = {}
        for key in ('near', 'lite'):
            T, C, _ = self.mesh[key]
            T = np.concatenate([T] + [t for t, _ in self.extra]); C = np.concatenate([C] + [c for _, c in self.extra])
            res[key] = (place(T), C)
        save_mesh(f'{LOW}/{out}.msh.gz', *res['near'])
        save_mesh(f'{LOW}/{out}_lite.msh.gz', *res['lite'])
        N, n = save_vox(f'{LOW}/{out}.vox.gz', *res['near'])
        print(f'{out}: from {self.d.name}, {len(res["near"][0])} and {len(res["lite"][0])} triangles, {n} voxels {tuple(N)}', flush=True)


# ---- what is added to a head ------------------------------------------------------------------------------

def eyes(b, rgb, y=0.5, x=0.36, size=0.09, lit=True):
    """Two small glowing eyes on the front of the face: y and x as shares of the head's height and half width."""
    T, _, part = b.mesh['near']
    c, h, lo, hi = b.head
    ey = lo[1] + y * 2 * h[1]
    m = part == HEAD
    pts = T[m].reshape(-1, 3)
    out = []
    for sgn in (-1, 1):
        ex = c[0] + sgn * x * h[0]
        near = pts[(np.abs(pts[:, 1] - ey) < 0.22 * h[1]) & (np.abs(pts[:, 0] - ex) < 0.3 * h[0])]
        fz = near[:, 2].max() if len(near) else hi[2]
        r = size * h[1]
        out.append(box((ex, ey, fz - 0.2 * r), (r * 1.1, r * 0.8, r * 0.7)))
    b.add(paint(np.concatenate(out), rgb, lit))


def ears(b, rgb, long=0.85, up=0.3, back=0.3, y=0.5):
    """Long pointed goblin ears from the sides of the head, swept out, up and back."""
    c, h, lo, hi = b.head
    ey = lo[1] + y * 2 * h[1]
    out = []
    for sgn in (-1, 1):
        base = np.array([c[0] + sgn * 0.8 * h[0], ey, c[2] - 0.1 * h[2]])
        tip = base + np.array([sgn * long * h[0] * 1.6, up * 2 * h[1], -back * 2 * h[2]])
        out.append(cone(base, tip, 0.4 * h[1], 0.1 * h[1], sides=4, u=(0, 1, 0)))
    b.add(shaded(np.concatenate(out), *rgb))


def tusks(b, rgb, y=0.18, x=0.35, size=0.3):
    c, h, lo, hi = b.head
    T, _, part = b.mesh['near']
    pts = T[part == HEAD].reshape(-1, 3)
    ty = lo[1] + y * 2 * h[1]
    out = []
    for sgn in (-1, 1):
        tx = c[0] + sgn * x * h[0]
        near = pts[(np.abs(pts[:, 1] - ty) < 0.2 * h[1]) & (np.abs(pts[:, 0] - tx) < 0.3 * h[0])]
        fz = near[:, 2].max() if len(near) else hi[2]
        base = np.array([tx, ty, fz - 0.06 * h[2]])
        out.append(cone(base, base + np.array([sgn * 0.08 * h[0], size * 2 * h[1], 0.12 * h[2]]), 0.09 * h[1], sides=4))
    b.add(shaded(np.concatenate(out), *rgb))


def horns(b, rgb, x=0.45, length=1.0, y=0.85):
    c, h, lo, hi = b.head
    out = []
    for sgn in (-1, 1):
        base = np.array([c[0] + sgn * x * h[0], lo[1] + y * 2 * h[1], c[2] + 0.1 * h[2]])
        L = length * h[1]
        pts = [base + np.array([sgn * 0.25 * L, 0.55 * L, -0.35 * L]), base + np.array([sgn * 0.4 * L, 0.85 * L, -0.95 * L]),
               base + np.array([sgn * 0.42 * L, 0.75 * L, -1.45 * L])]
        out.append(horn(base, pts, 0.2 * h[1]))
    b.add(shaded(np.concatenate(out), *rgb))


# ---- the models -------------------------------------------------------------------------------------------

ORC_SKIN = {(126, 142, 68): GOB, (110, 124, 56): GOB_D, (92, 106, 42): GOB_DD, (140, 108, 109): GOB_L,
            (213, 183, 137): BONE}
ORC_SKIN_OGRE = {(126, 142, 68): OGRE, (110, 124, 56): OGRE_D, (92, 106, 42): OGRE_DD, (140, 108, 109): OGRE_L,
                 (213, 183, 137): BONE}
SAPPER_SKIN = {(111, 112, 76): GOB, (97, 100, 67): GOB_D, (176, 143, 112): BONE}
SAPPER_SKIN_OGRE = {(111, 112, 76): OGRE, (97, 100, 67): OGRE_D, (176, 143, 112): BONE}
ARCHER_SKIN = {(99, 94, 48): GOB, (70, 65, 55): GOB_DD}
LIZARD_SAPPER = {(214, 97, 19): KOBOLD, (198, 87, 16): KOBOLD_D, (165, 97, 60): KOBOLD_L, (30, 84, 81): KOBOLD_DD,
                 (61, 113, 105): (140, 64, 32), (110, 143, 122): (176, 118, 76), (37, 58, 46): (88, 40, 22)}
SCALE_GUARD = {(34, 66, 38): KOBOLD_D, (49, 82, 51): KOBOLD, (18, 49, 24): KOBOLD_DD, (78, 91, 70): KOBOLD_L,
               (64, 61, 44): (110, 70, 44)}


def goblin(donor, table, **kw):
    b = Build(Donor(donor), Shape(head=kw.pop('head', 1.45), sx=kw.pop('sx', 0.82), sz=kw.pop('sz', 0.85), legs=kw.pop('legs', 0.82),
                                  arms=kw.pop('arms', 1.08), neck_drop=0.01))
    b.paint(table)
    return b


def goblin_head(b):
    ears(b, (GOB, GOB_D))
    eyes(b, GOB_EYE, y=0.55, x=0.36)


def goblin_cutthroat():
    """The orc worker made small and big-headed, long-eared and yellow-eyed, his hatchet in both hands."""
    b = goblin('orcs_worker', ORC_SKIN)
    b.mirror_item(b.d.weapon_hand())
    b.warp(); goblin_head(b)
    return b


def goblin_slinger():
    """The orc archer made a goblin: the bow taken away, a sling's cord and a stone in its pouch in that hand."""
    b = goblin('orcs_archer', ARCHER_SKIN)
    side = b.d.weapon_hand()
    b.drop(lambda k: b.d.item(k, side, beyond=0.06))
    b.warp(); goblin_head(b)
    w, hd = b.wrist(side), b.hand(side)
    H = b.d.H
    down = hd + (hd - w) / max(np.linalg.norm(hd - w), 1e-6) * 0.02 * H
    pouch = down + np.array([0, -0.2 * H, 0.02 * H])
    b.add(paint(cone(down, pouch, 0.008 * H, sides=4), LEATHER))
    b.add(paint(blob(pouch + np.array([0, -0.015 * H, 0]), 0.03 * H, 3, squash=(1, 0.8, 1), rough=0.1), LEATHER))
    b.add(paint(blob(pouch + np.array([0, -0.005 * H, 0.018 * H]), 0.02 * H, 4), STONE))
    return b


def goblin_bomber():
    """The orc sapper made a goblin: the pick taken away, a black bomb with a lit fuse in that hand, the sack of
    powder kept on the back."""
    b = goblin('orcs_sapper', SAPPER_SKIN)
    side = b.d.weapon_hand()
    b.drop(lambda k: b.d.item(k, side, beyond=0.06))
    b.warp(); goblin_head(b)
    H = b.d.H
    hd = b.hand(side)
    c = hd + np.array([0, 0.035 * H, 0.03 * H])
    b.add(paint(blob(c, 0.06 * H, 5, rough=0.04), IRON_D))
    b.add(paint(box(c + np.array([0, 0.06 * H, 0]), (0.012 * H, 0.008 * H, 0.012 * H)), IRON))
    b.add(paint(horn(c + np.array([0, 0.065 * H, 0]), [c + np.array([0.01 * H, 0.1 * H, -0.01 * H])], 0.006 * H, sides=4), LEATHER))
    b.add(paint(blob(c + np.array([0.01 * H, 0.105 * H, -0.01 * H]), 0.018 * H, 6, rough=0.2), FUSE, lit=True))
    return b


def ogre(donor, table, **kw):
    b = Build(Donor(donor), Shape(head=0.78, lower=kw.pop('lower', None), sx=kw.pop('sx', 1.42), sz=kw.pop('sz', 1.25), legs=0.78, sx_legs=kw.pop('sx_legs', 1.1), belly=kw.pop('belly', 0.12),
                                  belly_y=0.4, arms=1.06))
    b.paint(table)
    return b


def ogre_head(b):
    tusks(b, (BONE, BONE_D))
    eyes(b, (60, 40, 30), y=0.55, x=0.35, size=0.08, lit=False)


def ogre_brute():
    """The orc worker made an ogre: half again as broad, pot-bellied, small-headed and tusked, sallow; the hatchet
    grown with him into a great cleaver."""
    b = ogre('orcs_worker', ORC_SKIN_OGRE)
    b.warp(); ogre_head(b)
    return b


def ogre_hurler():
    """The orc worker made an ogre as the brute is, the hatchet taken away and a boulder in that hand, a sack of
    rocks slung on his back."""
    b = ogre('orcs_worker', ORC_SKIN_OGRE, belly=0.1)
    side = b.d.weapon_hand()
    b.drop(lambda k: b.d.item(k, side, beyond=0.05))
    b.warp(); ogre_head(b)
    H = b.d.H
    hd = b.hand(side)
    sgn = -1 if side == 'L' else 1
    b.add(shaded(blob(hd + np.array([sgn * 0.01 * H, -0.06 * H, 0.03 * H]), 0.08 * H, 11, squash=(1, 0.9, 1)), STONE, STONE_D))
    # the sack: its front just touching the back between the shoulder blades
    T = b.mesh['near'][0].reshape(-1, 3)
    w, n = b.d.joint('waist', b.s, CHEST), b.d.joint('neck', b.s, CHEST)
    y = w[1] + 0.55 * (n[1] - w[1])
    # the back where most lines along z meet it (not a lock of hair hanging down the middle)
    back = float(np.median([surface_z(b.mesh['near'][0], w[0] + dx * H, y + dy * H, front=False)
                            for dx in (-0.08, -0.05, 0.05, 0.08) for dy in (-0.03, 0.03)]))
    r = 0.11 * H
    b.add(shaded(blob((w[0] + 0.03 * H, y, back - 0.7 * r), r, 12, squash=(1.1, 1.25, 0.8), rough=0.12), (120, 96, 64), (92, 72, 48)))
    for k, (dx, dy) in enumerate(((-0.04, 0.12), (0.05, 0.13), (0.0, 0.16))):
        b.add(shaded(blob((w[0] + (0.03 + dx) * H, y + dy * H, back - 0.7 * r), 0.045 * H, 20 + k), STONE, STONE_D))
    return b


def kobold(donor, table):
    b = Build(Donor(donor), Shape(head=1.45, sx=0.85, sz=0.9, legs=0.8, arms=1.0))
    b.paint(table)
    b.head_colour(KOBOLD_D)
    return b


def kobold_head(b):
    horns(b, (BONE, BONE_D))
    eyes(b, GOB_EYE, y=0.62, x=0.5, size=0.08)


def kobold_digger():
    """The lizardfolk sapper made a kobold: small and rust-scaled, bone horns, yellow eyes, the shovel kept, a candle
    on the head and a violet crystal at the belt, both lit."""
    b = kobold('reptilians_sapper', LIZARD_SAPPER)
    b.warp(); kobold_head(b)
    c, h, lo, hi = b.head
    H = b.d.H
    top = np.array([c[0], hi[1] - 0.05 * h[1], c[2] - 0.1 * h[2]])
    b.add(paint(box(top + np.array([0, 0.035 * H, 0]), (0.012 * H, 0.035 * H, 0.012 * H)), (236, 226, 200)))
    b.add(paint(cone(top + np.array([0, 0.07 * H, 0]), top + np.array([0, 0.11 * H, 0]), 0.012 * H, sides=4), CANDLE, lit=True))
    w = b.d.joint('waist', b.s, PELVIS)
    T = b.mesh['near'][0]
    band = T.reshape(-1, 3)
    front = band[np.abs(band[:, 1] - w[1]) < 0.04 * H][:, 2].max()
    cpos = np.array([w[0] + 0.07 * H, w[1] - 0.02 * H, front])
    b.add(paint(cone(cpos - np.array([0, 0.03 * H, 0]), cpos + np.array([0, 0.05 * H, 0.01 * H]), 0.02 * H, sides=5), CRYSTAL, lit=True))
    return b


def kobold_spear():
    """The lizardfolk scale guard made a kobold: small and rust-scaled, bone horns, yellow eyes, spear and shield kept."""
    b = kobold('scale_guard', SCALE_GUARD)
    b.warp(); kobold_head(b)
    return b


# ---- the witch covens' witch (MonsterSystem.Covens.cs) ---------------------------------------------------------

WITCH_DRESS, WITCH_DRESS_D = (54, 78, 50), (40, 58, 38)
WITCH_SHAWL, WITCH_SHAWL_D, WITCH_PATCH = (107, 56, 128), (84, 42, 100), (153, 92, 173)
WITCH_SKIN, WITCH_SKIN_D = (168, 184, 148), (140, 156, 120)
WITCH_HAT, WITCH_HAT_D = (31, 26, 36), (20, 17, 24)
WITCH_FIRE = (140, 255, 90)                  # lit (Sculpted: the witch's eyes and the flame in her lantern)
HEALER_WITCH = {(230, 161, 125): WITCH_SKIN, (205, 204, 193): (98, 86, 72), (173, 172, 154): (80, 70, 58)}


def witch():
    """The Settlers' healer made a witch of the forest covens: bent, thin and grey-green, her red robe a dark green
    dress under a violet shawl and hood with patches, a tall black hat with a wide brim and a crooked tip over the
    hood, a long hooked nose, green witch-fire for eyes, the staff's lantern burning green. The owner's colour is
    left only on the robe's hem."""
    d = Donor('healer')
    b = Build(d, Shape(head=1.12, sx=0.88, sz=0.92, legs=0.94, arms=1.06, neck_drop=0.03))
    b.paint(HEALER_WITCH)
    for k in b.mesh:
        T, C, part = b.mesh[k]
        team = C[:, 3] == 0
        n = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0])
        lit = (n[:, 1] + n[:, 2]) > 0
        shawl = team & np.isin(part, (CHEST, HEAD) + ARMS)
        dress = team & ~shawl & (part != 12)
        C[shawl & lit] = (*WITCH_SHAWL, 255); C[shawl & ~lit] = (*WITCH_SHAWL_D, 255)
        patch = shawl & (np.arange(len(C)) % 23 == 0)
        C[patch] = (*WITCH_PATCH, 255)
        C[dress & lit] = (*WITCH_DRESS, 255); C[dress & ~lit] = (*WITCH_DRESS_D, 255)
        # the lantern's green glass burning with witch-fire
        rgb = C[:, :3].astype(int)
        glass = (part == (HAND_R if d.weapon_hand() == 'R' else HAND_L)) & (
            np.all(rgb == (150, 164, 105), 1) | np.all(rgb == (113, 139, 80), 1))
        C[glass] = (*WITCH_FIRE, 128)
    b.warp()
    c, h, lo, hi = b.head
    H = d.H
    # the hat: a wide brim sat low on the hood, a tall crown tapering and bent back at the tip
    brim_y = hi[1] - 0.3 * h[1]
    bc = np.array([c[0], brim_y, c[2] - 0.05 * h[2]])
    brim = cone(bc, bc + np.array([0, 0.035 * H, 0]), 2.0 * h[0], 1.85 * h[2], sides=9)
    crown = horn(bc + np.array([0, 0.01 * H, 0]),
                 [bc + np.array([0, 0.1 * H, -0.01 * H]), bc + np.array([0.005 * H, 0.18 * H, -0.04 * H]),
                  bc + np.array([0.01 * H, 0.23 * H, -0.1 * H])], 0.85 * h[0], sides=7)
    b.add(shaded(brim, WITCH_HAT, WITCH_HAT_D))
    b.add(shaded(crown, WITCH_HAT, WITCH_HAT_D))
    band = horn(bc + np.array([0, 0.012 * H, 0]), [bc + np.array([0, 0.03 * H, -0.002 * H])], 0.84 * h[0], sides=7)
    b.add(paint(band[:len(band) - 7], WITCH_SHAWL))
    # the long hooked nose and the green eyes, on the face under the hood
    T, _, part = b.mesh['near']
    pts = T[part == HEAD].reshape(-1, 3)
    ny = lo[1] + 0.42 * 2 * h[1]
    near = pts[(np.abs(pts[:, 1] - ny) < 0.15 * h[1]) & (np.abs(pts[:, 0] - c[0]) < 0.2 * h[0])]
    fz = near[:, 2].max() if len(near) else hi[2]
    base = np.array([c[0], ny, fz - 0.1 * h[2]])
    b.add(shaded(horn(base, [base + np.array([0, -0.015 * H, 0.05 * H]), base + np.array([0, -0.045 * H, 0.08 * H])],
                      0.03 * H, sides=4), WITCH_SKIN, WITCH_SKIN_D))
    eyes(b, WITCH_FIRE, y=0.56, x=0.28, size=0.1)
    return b


# ---- the pirate coves' pirates ("sea" on a lair in data/units.json) ---------------------------------------------

PIRATE_RED, PIRATE_RED_D = (172, 30, 34), (122, 18, 24)
PIRATE_SHIRT, PIRATE_SHIRT_D = (228, 222, 206), (196, 190, 174)
PIRATE_SASH, PIRATE_SASH_D = (60, 44, 96), (44, 32, 72)
STEEL, STEEL_D = (190, 198, 210), (120, 126, 138)
GOLD, GOLD_D = (226, 178, 52), (168, 120, 30)
BLACK = (24, 20, 20)


def held_line(d, side):
    """The line of what the donor's hand on `side` holds: the point of it in the fist and its direction away from it."""
    m = d.item('near', side)
    P = d.meshes['near'][0][m].reshape(-1, 3)
    c = P.mean(0)
    ax = np.linalg.svd(P - c, full_matrices=False)[2][0]
    fist = (d.J['wrist' + side] + d.J['hand' + side]) / 2
    grip = c + ax * np.dot(fist - c, ax)
    t = (P - grip) @ ax
    if -t.min() > t.max(): ax = -ax
    return grip, ax


def cut_bands(T, sel, step, y0=0.0):
    """The triangles `sel` picks cut along the levels y0 + i * step, so that each piece lies in one band (stripes
    with straight edges, however big the triangles). Returns the new triangles and the one each came from."""
    out, src = [], []
    for t, tri in enumerate(T):
        first = int(np.floor((tri[:, 1].min() - y0) / step + 1e-6)); last = int(np.floor((tri[:, 1].max() - y0) / step - 1e-6))
        if not sel[t] or first >= last:
            out.append(tri); src.append(t); continue
        for i in range(first, last + 1):
            poly = list(tri)
            for level, above in ((y0 + i * step, True), (y0 + (i + 1) * step, False)):
                cut = []
                for a, c in zip(poly, poly[1:] + poly[:1]):
                    ia = a[1] >= level if above else a[1] <= level
                    ic = c[1] >= level if above else c[1] <= level
                    if ia: cut.append(a)
                    if ia != ic: cut.append(a + (c - a) * ((level - a[1]) / (c[1] - a[1])))
                poly = cut
                if len(poly) < 3: break
            for j in range(1, len(poly) - 1):
                piece = np.array([poly[0], poly[j], poly[j + 1]])
                if np.linalg.norm(np.cross(piece[1] - piece[0], piece[2] - piece[0])) > 1e-7:
                    out.append(piece); src.append(t)
    return np.array(out), np.array(src)


def lit_faces(T):
    """Which triangles face up or to the front (painted the lighter of two shades)."""
    n = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0])
    n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)
    return n @ np.array([0.3, 0.8, 0.5]) > 0.1


def pirate():
    """The Settlers' foreman made a pirate: the waistcoat and shirt one shirt striped red on white, a violet sash at
    the waist, a red headscarf over the brow knotted behind, a black patch over one eye and a gold ring in one ear,
    the hammer gone and a curved cutlass with a gold guard in that fist. A wild monster: no owner's colour."""
    d = Donor('foreman')
    b = Build(d, Shape(sx=0.97))
    side = d.weapon_hand()
    grip0, ax = held_line(d, side)
    off = grip0 - d.J['hand' + side]
    b.drop(lambda k: d.item(k, side, beyond=0.05))
    H = d.H
    waist = (d.J['waist'][1] - d.lo) / H
    band = 0.036
    is_shirt = lambda C, part: np.isin(part, (PELVIS, CHEST) + ARMS) & (
        (C[:, 3] == 0) | np.all(C[:, :3].astype(int) == (209, 206, 190), 1) | np.all(C[:, :3].astype(int) == (194, 190, 175), 1))
    for k in b.mesh:
        T, C, part = b.mesh[k]
        T, src = cut_bands(T, is_shirt(C, part), band * H, d.lo)
        b.mesh[k] = [T, C[src], part[src]]
        T, C, part = b.mesh[k]
        rgb = C[:, :3].astype(int)
        y = (T.mean(1)[:, 1] - d.lo) / H
        lit = lit_faces(T)
        team = C[:, 3] == 0
        shirt = is_shirt(C, part)
        sash = shirt & (y < waist + 0.035) & np.isin(part, (PELVIS, CHEST))
        stripe = np.floor(y / band).astype(int) % 2 == 0
        C[shirt & stripe & lit] = (*PIRATE_RED, 255); C[shirt & stripe & ~lit] = (*PIRATE_RED_D, 255)
        C[shirt & ~stripe & lit] = (*PIRATE_SHIRT, 255); C[shirt & ~stripe & ~lit] = (*PIRATE_SHIRT_D, 255)
        C[sash & lit] = (*PIRATE_SASH, 255); C[sash & ~lit] = (*PIRATE_SASH_D, 255)
        # the headscarf: all of the head above the brow, whatever it was
        head = part == HEAD
        skin = head & np.all(rgb == (232, 155, 120), 1)
        if skin.any():
            brow = y[skin].min() + 0.66 * (y[skin].max() - y[skin].min())
            scarf = head & (y > brow)
            C[scarf & lit] = (*PIRATE_RED, 255); C[scarf & ~lit] = (*PIRATE_RED_D, 255)
        C[head & team] = (*PIRATE_RED, 255)
    b.warp()
    c, h, lo, hi = b.head
    T, C, part = b.mesh['near']
    red = (part == HEAD) & np.all(C[:, :3].astype(int) == PIRATE_RED, 1)
    pts = T[red].reshape(-1, 3)
    top, back = pts[:, 1].max(), pts[:, 2].min()
    brow_y = pts[:, 1].min()
    # the knot behind, and its two ends hanging
    kn = np.array([c[0] + 0.25 * h[0], brow_y + 0.3 * (top - brow_y), back + 0.01 * H])
    b.add(shaded(blob(kn, 0.022 * H, 31, rough=0.1), PIRATE_RED, PIRATE_RED_D))
    for dx, dy in ((0.012, -0.075), (-0.02, -0.06)):
        b.add(shaded(cone(kn, kn + np.array([dx * H, dy * H, -0.03 * H]), 0.016 * H, 0.006 * H, sides=4, u=(1, 0, 0)), PIRATE_RED, PIRATE_RED_D))
    # the patch over one eye, its strap up across the brow, and the ring in the other side's ear
    face = T[part == HEAD].reshape(-1, 3)
    ey = brow_y - 0.028 * H
    ex = c[0] - 0.36 * h[0]
    near = face[(np.abs(face[:, 1] - ey) < 0.02 * H) & (np.abs(face[:, 0] - ex) < 0.3 * h[0])]
    fz = near[:, 2].max() if len(near) else hi[2]
    b.add(paint(box((ex, ey, fz - 0.004 * H), (0.019 * H, 0.016 * H, 0.008 * H)), BLACK))
    b.add(paint(tube([(ex, ey + 0.01 * H, fz), (c[0] + 0.1 * h[0], brow_y + 0.012 * H, fz + 0.004 * H)], 0.005 * H, sides=4), BLACK))
    b.add(shaded(blob((c[0] + 0.98 * h[0], ey - 0.03 * H, c[2] - 0.05 * h[2]), 0.013 * H, 32, rough=0.05), GOLD, GOLD_D))
    # the cutlass: pommel, grip in the fist, a guard, and a broad blade curving up to its point
    g = b.hand(side) + off
    n = np.cross(ax, np.array([1.0, 0, 0])); n /= np.linalg.norm(n)
    if n[1] < 0: n = -n                                         # the blade's edge side: up and forward
    b.add(shaded(blob(g - ax * 0.045 * H, 0.016 * H, 33, rough=0.05), GOLD, GOLD_D))
    b.add(paint(tube([g - ax * 0.04 * H, g + ax * 0.035 * H], 0.011 * H, sides=5), LEATHER))
    b.add(shaded(box(g + ax * 0.04 * H, (0.014 * H, 0.03 * H, 0.03 * H)), GOLD, GOLD_D))
    ts = np.array([0.045, 0.14, 0.24, 0.33, 0.4, 0.44])
    bend = np.array([0.0, 0.004, 0.02, 0.05, 0.085, 0.115])
    wide = np.array([0.022, 0.026, 0.03, 0.03, 0.02, 0.0])
    b.add(shaded(tube([g + ax * t * H + n * e * H for t, e in zip(ts, bend)], 0.008 * H, wide * H, sides=6, u=(1, 0, 0)), STEEL, STEEL_D))
    return b


# ---- the troll bridge's trolls (CityStateSystem: crossing, toll) -----------------------------------------------

TROLL, TROLL_D, TROLL_DD, TROLL_L = (107, 128, 107), (92, 111, 93), (77, 94, 79), (128, 146, 124)
MOSS, MOSS_D = (77, 102, 56), (58, 80, 42)
HIDE, HIDE_D = (114, 92, 70), (90, 71, 54)
TROLL_EYE = (255, 236, 150)                  # lit in the game (Sculpted: the troll's pale eyes)
ORC_SKIN_TROLL = {(126, 142, 68): TROLL, (110, 124, 56): TROLL_D, (92, 106, 42): TROLL_DD, (140, 108, 109): TROLL_L,
                  (213, 183, 137): BONE}


def troll():
    """The orc worker made a troll: tall and long-legged, stooped, its arms hanging to its knees, grey-green; a long
    drooping nose, a heavy brow over small pale eyes, wide drooping ears, its topknot a tuft of moss, stones and moss
    grown on its back; the jerkin a hide wrap, the kilt kept in its owner's colour; the hatchet gone and a maul of
    stone lashed to a pole in that fist."""
    d = Donor('orcs_worker')
    b = Build(d, Shape(head=1.4, sx=0.94, sz=1.02, legs=1.16, arms=1.3, neck_drop=0.02, lean=0.2, weld=0.1))
    side = d.weapon_hand()
    grip0, ax = held_line(d, side)
    off = grip0 - d.J['hand' + side]
    b.drop(lambda k: d.item(k, side, beyond=0.05))
    b.paint(ORC_SKIN_TROLL)
    H = d.H
    waist = (d.J['waist'][1] - d.lo) / H
    skull = None
    for k in b.mesh:
        T, C, part = b.mesh[k]
        team = C[:, 3] == 0
        if k == 'near': skull = (part == HEAD) & ~team       # the head without its topknot: where the face is
        lit = lit_faces(T)
        y = (T.mean(1)[:, 1] - d.lo) / H
        wrap = team & (part == CHEST) & (y > waist + 0.07)
        C[wrap & lit] = (*HIDE, 255); C[wrap & ~lit] = (*HIDE_D, 255)
        tuft = team & (part == HEAD)
        C[tuft & lit] = (*MOSS, 255); C[tuft & ~lit] = (*MOSS_D, 255)
    b.warp()
    face = b.mesh['near'][0][skull].reshape(-1, 3)
    lo, hi = face.min(0), face.max(0)
    c, h = (lo + hi) / 2, (hi - lo) / 2
    b.head = (c, h, lo, hi)                                   # what is put on the head goes by the skull
    def front(y, x=0.0, rx=0.25, ry=0.12):
        near = face[(np.abs(face[:, 1] - y) < ry * 2 * h[1]) & (np.abs(face[:, 0] - c[0] - x) < rx * h[0])]
        return near[:, 2].max() if len(near) else hi[2]
    at = lambda share: lo[1] + share * 2 * h[1]
    # the nose: from between the eyes, thick, long, drooping past the mouth
    base = np.array([c[0], at(0.6), front(at(0.6)) - 0.012 * H])
    b.add(shaded(tube([base, base + np.array([0, -0.022 * H, 0.03 * H]), base + np.array([0, -0.058 * H, 0.046 * H]),
                       base + np.array([0, -0.085 * H, 0.036 * H])], np.array([0.02, 0.024, 0.024, 0.004]) * H, sides=5),
                 TROLL_L, TROLL_D))
    # the brow: a heavy ridge over the eyes
    by = at(0.8)
    b.add(shaded(box((c[0], by, front(by, rx=0.5) - 0.004 * H), (0.5 * h[0], 0.013 * H, 0.022 * H)), TROLL_D, TROLL_DD))
    eyes(b, TROLL_EYE, y=0.64, x=0.27, size=0.2)
    ears(b, (TROLL_D, TROLL_DD), long=0.6, up=-0.16, back=0.2, y=0.55)
    # moss round the root of the tuft
    for i, (dx, dz, up) in enumerate(((-0.3, -0.05, 0.035), (0.28, -0.1, 0.04), (0.05, 0.2, 0.03))):
        root = np.array([c[0] + dx * h[0], hi[1] - 0.012 * H, c[2] + dz * h[2]])
        b.add(shaded(cone(root, root + np.array([dx * 0.03 * H, up * H, -0.015 * H]), 0.024 * H, sides=4), MOSS, MOSS_D))
    # stones and moss grown on the back, between and over the shoulder blades
    w, n = b.d.joint('waist', b.s, CHEST), b.d.joint('neck', b.s, CHEST)
    mesh = b.mesh['near'][0]
    for i, (dx, t, r, moss) in enumerate(((-0.07, 0.62, 0.075, False), (0.08, 0.7, 0.085, False), (0.0, 0.88, 0.07, False),
                                          (-0.1, 0.84, 0.05, True), (0.1, 0.5, 0.05, True), (0.02, 0.72, 0.045, True))):
        spot = w + (n - w) * t
        x = spot[0] + dx * H
        try: back = surface_z(mesh, x, spot[1], front=False)
        except ValueError: continue
        shape = blob((x, spot[1], back - 0.25 * r * H), r * H, 40 + i, squash=(1.0, 0.85, 0.7), rough=0.2)
        b.add(shaded(shape, *((MOSS, MOSS_D) if moss else (STONE, STONE_D))))
    # the maul: a pole through the fist, a stone lashed to its far end
    g = b.hand(side) + off
    far = g + ax * 0.5 * H
    b.add(paint(tube([g - ax * 0.14 * H, far], 0.014 * H, sides=5), (84, 66, 50)))
    b.add(shaded(blob(far, 0.085 * H, 47, squash=(1.0, 0.8, 1.15), rough=0.16), STONE, STONE_D))
    b.add(shaded(blob(far, 0.09 * H, 47, squash=(0.17, 0.8, 1.15), rough=0.16), HIDE, HIDE_D))
    return b


LEGS = (10, 11, 12, 13)                      # both thighs and shins, as rig-lowpoly.py numbers them
MER_SKIN, MER_SKIN_D = (140, 191, 184), (110, 162, 158)
MER_SCALE, MER_SCALE_D, MER_BELLY = (51, 140, 140), (31, 92, 102), (150, 204, 186)
MER_FIN, MER_FIN_D = (89, 184, 204), (58, 138, 164)
MER_HAIR, MER_HAIR_D = (31, 92, 102), (22, 66, 76)
SHELL, SHELL_D, SHELL_PINK, PEARL = (237, 204, 184), (204, 172, 156), (224, 140, 133), (242, 242, 230)
ROPE, ROPE_D = (196, 176, 128), (156, 136, 96)
ELF_SKIN = ((252, 203, 188), (247, 181, 164))
ELF_HAIR = ((250, 211, 141), (195, 173, 113))


def coloured(C, colours):
    """Which triangles are one of `colours` (r, g, b)."""
    key = C[:, 0].astype(int) << 16 | C[:, 1].astype(int) << 8 | C[:, 2]
    return np.isin(key, [r << 16 | g << 8 | bl for r, g, bl in colours])


def curve(points, radii, pieces=4):
    """A smooth line through `points` (a Catmull-Rom curve), `pieces` steps to each stretch, with the rows of
    `radii` eased along it: what a tube wants so that it bends without its rings crossing."""
    P = np.array(points, float); Rd = np.array(radii, float)
    Q = np.concatenate([[2 * P[0] - P[1]], P, [2 * P[-1] - P[-2]]])
    out, rad = [], []
    for i in range(len(P) - 1):
        a, b, c, e = Q[i], Q[i + 1], Q[i + 2], Q[i + 3]
        for t in np.arange(pieces) / pieces:
            out.append(0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - e) * t * t + (3 * b - a - 3 * c + e) * t ** 3))
            rad.append(Rd[i] + (Rd[i + 1] - Rd[i]) * (t * t * (3 - 2 * t)))
    out.append(P[-1]); rad.append(Rd[-1])
    return np.array(out), np.array(rad)


def merfolk():
    """The Elves' worker made one of the merfolk, without what it holds: cut off under the belt and set on a scaled fish
    tail that runs down, back along the ground and up behind into a fluke; pale sea-green skin in place of the tunic,
    its belt a sash in the owner's colour with an end hanging, weed-dark hair, the long ears fins, a crest of fin
    spines over the head. The basket and the sickle are gone: the callers put a weapon in the fist. Returns the build
    and the waist the tail starts from (its middle, half width and half thickness)."""
    d = Donor('elves_worker')
    b = Build(d, Shape(legs=0.78))                 # let down: it stands on the coil of its tail, lower than on legs
    H = d.H
    level = d.J['waist'][1] - 0.045 * H            # just under the belt
    def gone(k):
        T, C, part = d.meshes[k]
        far = np.linalg.norm(T.mean(1) - d.J['wristR'], axis=1) > 0.085 * H
        return (((part == HAND_R) & (far | (~coloured(C, ELF_SKIN) & (C[:, 3] != 0))))   # the basket and what is in it
                | ((part == HAND_L) & coloured(C, ELF_HAIR)))                              # the sickle
    b.cut_off(level, (PELVIS, CHEST) + LEGS, gone)
    neck = d.J['neck']
    for k in b.mesh:
        T, C, part = b.mesh[k]
        team = C[:, 3] == 0
        lit = lit_faces(T)
        skin = coloured(C, ELF_SKIN) | (team & (part != HEAD))        # the tunic and its sleeves: bare skin
        hair = coloured(C, ELF_HAIR)
        sash = ~team & ~skin & ~hair & np.isin(part, (CHEST, PELVIS))  # the belt and its pouch
        ear = coloured(C, ELF_SKIN) & (part == HEAD) & (np.abs(T.mean(1)[:, 0] - neck[0]) > 0.055 * H)
        C[skin & lit] = (*MER_SKIN, 255); C[skin & ~lit] = (*MER_SKIN_D, 255)
        C[hair & lit] = (*MER_HAIR, 255); C[hair & ~lit] = (*MER_HAIR_D, 255)
        C[ear & lit] = (*MER_FIN, 255); C[ear & ~lit] = (*MER_FIN_D, 255)
        C[sash] = (215, 0, 0, 0)
    b.warp()
    P = b.mesh['near'][0].reshape(-1, 3)
    y0 = d.warp(np.array([[d.cx, level, d.cz]]), np.array([CHEST]), b.s)[0, 1]
    ring = P[np.abs(P[:, 1] - y0) < 1e-3]          # the cut
    lo, hi = ring.min(0), ring.max(0)
    c = (lo + hi) / 2
    rx, rz = (hi[0] - lo[0]) / 2 * 1.1, (hi[2] - lo[2]) / 2 * 1.1      # the tail a little wider than the waist all round
    # the tail: (height, how far back, half width, half thickness), down from the waist, back along the ground, up
    line = [(y0 - d.lo, 0.0, rx, rz), (y0 - d.lo - 0.07 * H, 0.004 * H, rx * 1.14, rz * 1.12), (0.22 * H, 0.012 * H, rx * 1.0, rz * 1.0),
            (0.118 * H, -0.02 * H, 0.084 * H, 0.068 * H), (0.062 * H, -0.115 * H, 0.074 * H, 0.054 * H),
            (0.05 * H, -0.25 * H, 0.06 * H, 0.045 * H), (0.068 * H, -0.37 * H, 0.045 * H, 0.037 * H),
            (0.15 * H, -0.45 * H, 0.03 * H, 0.027 * H), (0.26 * H, -0.462 * H, 0.017 * H, 0.015 * H)]
    pts, rad = curve([(c[0], y + d.lo, c[2] + z) for y, z, _, _ in line], [(u, v) for _, _, u, v in line])
    pts[0] = (c[0], y0, c[2])
    tail = tube(pts, rad[:, 0], rad[:, 1], sides=8, u=(1, 0, 0))
    top = np.abs(tail[:, :, 1] - y0).max(1) < 0.012 * H              # its first ring kept level, flat against the cut
    n = np.cross(tail[:, 1] - tail[:, 0], tail[:, 2] - tail[:, 0])
    n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)
    lit = n @ np.array([0.3, 0.8, 0.5]) > 0.1
    belly = (n[:, 2] > 0.55) & (tail.mean(1)[:, 1] > d.lo + 0.1 * H)
    col = np.where(belly[:, None], MER_BELLY, np.where(lit[:, None], MER_SCALE, MER_SCALE_D))
    b.add((tail, np.concatenate([col, np.full((len(tail), 1), 255)], 1).astype(np.uint8)))
    # the fluke: two lobes spread from the tail's tip
    tip = pts[-1]
    lobes = [cone(tip - np.array([0, 0.02 * H, 0]), tip + np.array([sgn * 0.095 * H, 0.075 * H, -0.03 * H]), 0.042 * H, 0.009 * H, sides=4, u=(0, 1, 0))
             for sgn in (-1, 1)]
    b.add(shaded(np.concatenate(lobes), MER_FIN, MER_FIN_D))
    # a fin at each hip, swept back and down
    for sgn in (-1, 1):
        root = np.array([c[0] + sgn * rx * 1.1, y0 - 0.09 * H, c[2] - 0.2 * rz])
        b.add(shaded(cone(root, root + np.array([sgn * 0.07 * H, -0.075 * H, -0.06 * H]), 0.04 * H, 0.008 * H, sides=4, u=(0, 1, 0)), MER_FIN, MER_FIN_D))
    # the sash's end, hanging in front of the hip
    root = np.array([c[0] - 0.45 * rx, y0 + 0.012 * H, c[2] + rz * 1.12 + 0.008 * H])
    end = cone(root, root + np.array([-0.012 * H, -0.19 * H, 0.004 * H]), 0.036 * H, 0.006 * H, sides=4, u=(1, 0, 0))
    b.add((end, np.array([(215, 0, 0, 0)] * len(end), np.uint8)))
    # the crest: fin spines over the crown, leaning back
    T, _, part = b.mesh['near']
    head = T[part == HEAD].reshape(-1, 3)
    crown = head[head[:, 1] > head[:, 1].max() - 0.035 * H]
    hx, hz, hy = crown[:, 0].mean(), crown[:, 2].mean(), head[:, 1].max()
    spines = []
    for dz, up in ((0.035, 0.06), (0.0, 0.085), (-0.04, 0.075), (-0.075, 0.05)):
        root = np.array([hx, hy - 0.02 * H, hz + dz * H])
        spines.append(cone(root, root + np.array([0, up * H, -0.035 * H]), 0.026 * H, 0.007 * H, sides=4, u=(0, 0, 1)))
    b.add(shaded(np.concatenate(spines), MER_FIN, MER_FIN_D))
    b.top = np.array([hx, hy + 0.065 * H, hz - 0.035 * H])  # the tip of the tallest spine: the highest point of the body
    return b, (c, rx, rz, y0)


def pole_in_fist(g, top, H, clear=0.04):
    """The line of a pole stood in the fist at g that reaches over the head: leaning forward, enough to pass `clear` of
    the height in front of `top`, the body's highest point. Returns where the pole is at a height, and the way it
    points. What stands over the head and behind its top the rig takes for something worn on the back, which stays
    with the body when the arm moves: a trident's head left behind in the air on a thrust."""
    lean = max(0.06, (top[2] + clear * H - g[2]) / max(1e-6, top[1] - g[1]))
    along = np.array([0.0, 1.0, lean]) / np.hypot(1.0, lean)
    return (lambda y: np.array([g[0], y, g[2] + (y - g[1]) * lean])), along


def merfolk_trident():
    """A merfolk warrior: a trident of bright steel stood in its weapon fist, a shield of scallop shell on its other
    arm, a cap of shell over its hair."""
    b, (c, rx, rz, y0) = merfolk()
    d, H = b.d, b.d.H
    for k in b.mesh:                               # the cap: the top of the hair, shell
        T, C, part = b.mesh[k]
        top = T[part == HEAD].reshape(-1, 3)[:, 1].max()
        cap = (part == HEAD) & (coloured(C, (MER_HAIR, MER_HAIR_D))) & (T.mean(1)[:, 1] > top - 0.075 * H)
        lit = lit_faces(T)
        C[cap & lit] = (*SHELL, 255); C[cap & ~lit] = (*SHELL_D, 255)
    g = b.fist('L')                                # the hand the sickle was in: the one most soldiers have a weapon in
    at, along = pole_in_fist(g, b.top, H)
    foot, head = at(d.lo + 0.02 * H), at(d.lo + 0.93 * H)
    b.add(shaded(tube([foot, head], 0.012 * H, sides=5), (112, 88, 62), (84, 64, 46)))
    b.add(shaded(box(head, (0.062 * H, 0.012 * H, 0.012 * H)), STEEL, STEEL_D))
    tines = [cone(head + np.array([dx * H, 0.008 * H, 0]), head + np.array([dx * 1.12 * H, 0, 0]) + up * H * along, 0.012 * H, sides=4)
             for dx, up in ((-0.052, 0.14), (0.0, 0.18), (0.052, 0.14))]
    b.add(shaded(np.concatenate(tines), STEEL, STEEL_D))
    w, e = b.wrist('R'), d.joint('elbowR', b.s, FARM_R)
    at = (w * 0.6 + e * 0.4) + np.array([0.03 * H, 0.0, 0.01 * H])
    b.add(shaded(blob(at, 0.145 * H, 61, squash=(0.095, 1.0, 0.95), rough=0.08), SHELL, SHELL_D))
    f = b.fist('R')                                # the boss over the knuckles
    b.add(shaded(blob(np.array([at[0] + 0.016 * H, f[1], f[2]]), 0.046 * H, 62, squash=(0.3, 1.0, 1.0), rough=0.1), SHELL_PINK, (190, 110, 108)))
    return b


def merfolk_harpooner():
    """A merfolk harpooner: a barbed harpoon stood in its weapon fist, a coil of line at its other hip and a string
    of pearls at its throat."""
    b, (c, rx, rz, y0) = merfolk()
    d, H = b.d, b.d.H
    g = b.fist('L')
    at, along = pole_in_fist(g, b.top, H)
    foot, head = at(d.lo + 0.1 * H), at(d.lo + 0.84 * H)
    b.add(shaded(tube([foot, head], 0.011 * H, sides=5), (112, 88, 62), (84, 64, 46)))
    b.add(shaded(cone(head, head + 0.13 * H * along, 0.022 * H, 0.01 * H, sides=4, u=(1, 0, 0)), STEEL, STEEL_D))
    barbs = [cone(head + np.array([sgn * 0.01 * H, 0, 0]) + 0.05 * H * along, head + np.array([sgn * 0.045 * H, 0, 0]) - 0.01 * H * along,
                  0.012 * H, 0.007 * H, sides=4, u=(0, 1, 0))
             for sgn in (-1, 1)]
    b.add(shaded(np.concatenate(barbs), STEEL, STEEL_D))
    # the coil of line, hung at the left hip
    hip = np.array([c[0] + rx * 1.14 + 0.014 * H, y0 - 0.085 * H, c[2] + 0.01 * H])
    ring = [hip + 0.052 * H * np.array([0, np.cos(t), np.sin(t)]) for t in np.linspace(0, 1.86 * np.pi, 10)]
    b.add(shaded(tube(ring, 0.013 * H, sides=5), ROPE, ROPE_D))
    # the pearls: a string round the throat, hanging a little in front
    neck = d.joint('neck', b.s, CHEST)
    pearls = [box(neck + np.array([0.05 * H * np.sin(t), -0.035 * H - 0.02 * H * np.cos(t), 0.012 * H + 0.04 * H * np.cos(t)]), (0.0085 * H,) * 3)
              for t in np.linspace(-1.25, 1.25, 7)]
    b.add(paint(np.concatenate(pearls), PEARL))
    return b


MODELS = {'pirate': (pirate, 65), 'troll': (troll, 85), 'merfolk_trident': (merfolk_trident, 74), 'merfolk_harpooner': (merfolk_harpooner, 65),
          'goblin_cutthroat': (goblin_cutthroat, 42), 'goblin_slinger': (goblin_slinger, 42), 'goblin_bomber': (goblin_bomber, 42),
          'ogre_brute': (ogre_brute, 80), 'ogre_hurler': (ogre_hurler, 80), 'kobold_digger': (kobold_digger, 46),
          'kobold_spear': (kobold_spear, 46), 'witch': (witch, 74)}


def main(names):
    for n in names or MODELS:
        make, height = MODELS[n]
        make().write(n, height)


if __name__ == '__main__':
    main(sys.argv[1:])
