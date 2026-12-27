#!/usr/bin/env python3
"""The city-states' goblins, ogres and kobolds, reshaped from rigged low-poly units (no Meshy model).

The first goblins, ogres and kobolds (citystates.py, then voxel-lowpoly.py) were boxes too blocky for rig-lowpoly.py
to find arms on, so they stood stiff. These are made instead from units that already rig well, the Meshy-designed
Orcs and Reptilians, by moving their triangles and adding a few: every corner is moved by a smooth function of where
it is (the head grown or shrunk about the neck, the legs shortened, the body broadened, an ogre's belly pushed out),
so the surface stays whole and the arms stay apart from the body. What the donor holds is kept, taken away, put in
the other hand as well (mirrored), or swapped for something new (a bomb, a boulder, a sling); ears, eyes, tusks and
horns are added as small closed shapes. The skin and scales are repainted colour for colour. Then the model is
scaled to its height and written as the low-poly files the game reads:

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
    o = 8
    h, lo, weapon = struct.unpack_from('<ffi', d, o); o += 12
    J = {}
    for j in JOINTS:
        v = np.array(struct.unpack_from('<3f', d, o)); o += 12
        if not np.isnan(v).any(): J[j] = v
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
    def __init__(self, head=1.0, sx=1.0, sz=1.0, legs=1.0, belly=0.0, belly_y=0.42, arms=1.0, neck_drop=0.0, sx_legs=None, lower=None):
        self.lower = lower or {}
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

    def warp(self, P, part, s):
        """Every point moved by the shape: head about the neck, legs shortened, the body broadened, the belly out."""
        H, J = self.H, self.J
        x, y, z = P[..., 0], P[..., 1], P[..., 2]
        out = P.copy()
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
                out[m] = sh + (out[m] - sh) * s.arms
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


MODELS = {'goblin_cutthroat': (goblin_cutthroat, 42), 'goblin_slinger': (goblin_slinger, 42), 'goblin_bomber': (goblin_bomber, 42),
          'ogre_brute': (ogre_brute, 80), 'ogre_hurler': (ogre_hurler, 80), 'kobold_digger': (kobold_digger, 46),
          'kobold_spear': (kobold_spear, 46), 'witch': (witch, 74)}


def main(names):
    for n in names or MODELS:
        make, height = MODELS[n]
        make().write(n, height)


if __name__ == '__main__':
    main(sys.argv[1:])
