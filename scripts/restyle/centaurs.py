#!/usr/bin/env python3
"""The centaurs, put together from two rigged low-poly models (no Meshy model): the deer's body and legs, its neck,
head and tail taken off, broadened into a horse's and given a horse's tail, and the Elves' worker from the belt up,
bare-chested, standing where the neck was.

The first centaurs (citystates.py, then voxel-lowpoly.py) were the Settlers' horse rider grown into one beast: boxes,
with arms too close to the body for a rig to find, so the whole upper body struck in one piece. Here each is two
models in one frame:

  NAME       all of it, for far off and for the unit's picture, and for the beast's bones (rig-beast.py, `torso`)
  NAME_man   the upper body alone with the breast it stands on, for a person's bones (rig-lowpoly.py): up close the
             game draws this on the beast's shoulders in place of the upper body of the other, and moves it as it
             moves any person, arms, bow, lance, shield and all (DetailedUnits.Centaurs.cs)

NAME_man is written in the same voxel grid as NAME, so that what is in one place in the one is there in the other:
the game needs no more than that to put them together.

The man stands on a breast of his own, in the horse's coat, which goes down inside the horse's: bending at the belt,
he shows no gap. The bow and the arrows are the Elves' archer's.

Run rig-beast.py NAME and rig-lowpoly.py NAME_man afterwards (needs numpy and scipy, as this does).

Usage: scripts/restyle/centaurs.py [NAME ...]     (both of them without a name)
"""
import gzip, os, struct, sys
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import reshape as R
from reshape import Build, Donor, Shape, blob, box, coloured, cone, curve, lit_faces, paint, shaded, tube, LOW, TEAM
from reshape import CHEST, ELF_HAIR, ELF_SKIN, HAND_L, HAND_R, HEAD, LEGS, PELVIS, STEEL, STEEL_D

# The beast's bones, as rig-beast.py numbers them (the file's parts are one more).
NECK, B_HEAD, TAIL = 2, 3, 4

SKIN, SKIN_D = (214, 160, 120), (182, 128, 92)
PALE, PALE_D = (196, 152, 122), (164, 122, 96)
LEATHER, LEATHER_D = (122, 78, 44), (88, 56, 34)
IRON, IRON_D = (150, 156, 166), (104, 110, 120)
WOOD, WOOD_D = (126, 92, 58), (92, 66, 42)
HIDE, HIDE_D = (168, 128, 84), (128, 94, 60)
HOOF, HOOF_D = (62, 50, 42), (44, 36, 32)


class Coat:
    """What a centaur is coloured like: its coat from lit to shaded, its belly, its stockings, and its mane, tail and hair."""
    def __init__(self, coat, belly, socks, mane, skin):
        self.coat, self.belly, self.socks, self.mane, self.skin = coat, belly, socks, mane, skin


BAY = Coat(((164, 100, 56), (136, 80, 44), (108, 62, 36)), (176, 122, 80), ((58, 42, 34), (42, 32, 28)), ((48, 34, 28), (32, 24, 22)), (SKIN, SKIN_D))
GREY = Coat(((196, 192, 184), (168, 164, 158), (138, 134, 130)), (214, 210, 202), ((128, 124, 122), (104, 100, 100)), ((92, 88, 90), (66, 62, 66)), (PALE, PALE_D))


def normals(T):
    n = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0])
    return n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)


def rgba(rgb):
    return np.array([*rgb, 255], np.uint8)


def in_coat(T, tones):
    """Colours for T in three tones of a coat, by how far each face looks up."""
    up = normals(T) @ np.array([0.25, 0.85, 0.45])
    C = np.zeros((len(T), 4), np.uint8)
    C[:] = rgba(tones[1])
    C[up > 0.35] = rgba(tones[0])
    C[up < -0.3] = rgba(tones[2])
    return C


def split(T, C, axis, at, which=None):
    """The triangles of T (those `which` picks) cut along the plane where `axis` is `at`, so that a colour can end there in a straight edge."""
    out, col = [], []
    for t, tri in enumerate(T):
        v = tri[:, axis] - at
        if (which is not None and not which[t]) or v.min() >= -1e-6 or v.max() <= 1e-6:
            out.append(tri); col.append(C[t]); continue
        for side in (1, -1):
            poly = []
            for a, b, va, vb in zip(tri, np.roll(tri, -1, 0), v, np.roll(v, -1)):
                if side * va >= 0: poly.append(a)
                if va * vb < 0: poly.append(a + (b - a) * (va / (va - vb)))
            for i in range(1, len(poly) - 1):
                piece = np.array([poly[0], poly[i], poly[i + 1]])
                if np.linalg.norm(np.cross(piece[1] - piece[0], piece[2] - piece[0])) > 1e-7:
                    out.append(piece); col.append(C[t])
    return np.array(out), np.array(col)


# ---- the horse ----------------------------------------------------------------------------------------------

def beast_parts(name):
    """The part of every triangle of both meshes of a beast, and its joints and ends, from its beast rig file."""
    d = gzip.open(f'{LOW}/{name}.beast.gz').read()
    assert d[:4] == b'RIGB'
    n, = struct.unpack_from('<i', d, 16); o = 20
    J = {}
    for _ in range(n):
        k, _p = struct.unpack_from('<ii', d, o)
        J[k] = np.array(struct.unpack_from('<6f', d, o + 8)).reshape(2, 3); o += 32
    X, Y, Z = struct.unpack_from('<3i', d, o); o += 12 + X * Y * Z
    parts = []
    for _ in range(2):
        n, = struct.unpack_from('<i', d, o); o += 4
        parts.append(np.frombuffer(d, np.uint8, n, o).astype(int) - 1); o += 4 * n
    return parts, J


class Horse:
    """The deer's body made a horse's: its closed pieces, each (near triangles, colours, far triangles, colours)."""
    def __init__(self, coat, blanket=(0.34, 0.66)):
        parts, J = beast_parts('deer')
        self.J = J
        mid = np.array([J[0][0][0], 0, 0])
        legs = {k: (J[k][0], J[k][1]) for k in range(5, 13)}
        back = J[0][1][1]                               # the withers' height
        self.pieces = []
        solid = []
        for suffix, part in zip(('', '_lite'), parts):
            T, C = R.load_mesh(f'{LOW}/deer{suffix}.msh.gz')
            hoof = C[:, :3].max(1) < 40
            m = T.mean(1)
            # (the scut's root is the hindquarters' in its rig)
            keep = ~np.isin(part, (NECK, B_HEAD, TAIL)) & ~((m[:, 2] < J[TAIL][0][2] + 2.0) & (m[:, 1] > 0.84 * J[TAIL][0][1]))
            T, C, part, hoof = T[keep], C[keep], part[keep], hoof[keep]
            cap, src = R.close_holes(T)
            T, part, hoof = np.concatenate([T, cap]), np.concatenate([part, part[src]]), np.concatenate([hoof, hoof[src]])
            white = np.concatenate([C, C[src]])[:, :3].min(1) > 150
            T = self.broaden(T, mid, legs, back)
            col = in_coat(T, coat.coat)
            y = T.mean(1)[:, 1]
            shin = np.isin(part, (6, 8, 10, 12))
            lit = lit_faces(T)
            col[white & ~shin] = rgba(coat.belly)
            sock = shin & (y < 0.3 * back)
            col[sock & lit] = rgba(coat.socks[0]); col[sock & ~lit] = rgba(coat.socks[1])
            col[hoof & lit] = rgba(HOOF); col[hoof & ~lit] = rgba(HOOF_D)
            solid.append((T, col))
        # a blanket over its back in the owner's colour, cut square, a leather edge round it
        done = []
        z0, z1 = (self.at(mid, J, t) for t in blanket)
        low = 0.72 * back
        for T, C in solid:
            body = np.ones(len(T), bool)
            for axis, at in ((2, z0), (2, z0 + 1.6), (2, z1 - 1.6), (2, z1), (1, low), (1, low + 1.6)):
                T, C = split(T, C, axis, at, T.mean(1)[:, 1] > 0.6 * back)
            m = T.mean(1)
            on = (m[:, 2] > z0) & (m[:, 2] < z1) & (m[:, 1] > low)
            edge = on & ((m[:, 2] < z0 + 1.6) | (m[:, 2] > z1 - 1.6) | (m[:, 1] < low + 1.6))
            C = C.copy()
            shade = normals(T) @ np.array([0.25, 0.85, 0.45])
            C[on] = TEAM
            C[on & (shade < 0.2)] = (176, 0, 0, 0)
            C[edge] = rgba(LEATHER)
            # raised a little off its back, so that it lies on it rather than being painted there
            done.append((T, C))
        self.body = done
        rump = J[TAIL][0].copy()
        rump[0] = mid[0]
        self.add_tail(rump, coat)
        # where the man stands: the middle of its breast, at the withers' height
        fore = (J[5][0] + J[7][0]) / 2
        self.breast = np.array([mid[0], back, fore[2] + 2.5])
        self.back = back

    @staticmethod
    def at(mid, J, t):
        """A place along its back, from its hips (0) to its shoulders (1)."""
        hips, shoulders = (J[9][0] + J[11][0])[2] / 2, (J[5][0] + J[7][0])[2] / 2
        return hips + (shoulders - hips) * t

    @staticmethod
    def broaden(T, mid, legs, back):
        """A deer's trunk made a horse's barrel, its thin legs thick ones, each about its own line."""
        P = T.reshape(-1, 3).copy()
        x = P[:, 0] - mid[0]
        trunk = R.smooth(0.4 * back, 0.72 * back, P[:, 1])
        # each leg by the line down the middle of it
        leg = np.zeros_like(P)
        weight = np.zeros(len(P))
        for a in (5, 7, 9, 11):
            (top, knee), (_, foot) = legs[a], legs[a + 1]
            own = (np.sign(x) == np.sign(top[0] - mid[0])) & ((P[:, 2] > 30) == (top[2] > 30))
            t = np.clip((P[:, 1] - foot[1]) / (knee[1] - foot[1]), 0, 1)
            line = foot + (knee - foot) * t[:, None]
            t2 = np.clip((P[:, 1] - knee[1]) / (top[1] - knee[1]), 0, 1)
            line = np.where((P[:, 1] > knee[1])[:, None], knee + (top - knee) * t2[:, None], line)
            leg[own] = line[own]; weight[own] = 1
        stand = 1.22                                     # its feet as much further apart as its trunk is broader
        out = P.copy()
        fat = np.where(P[:, 1] < 0.12 * back, 1.12, 1.34)
        lx = mid[0] + (leg[:, 0] - mid[0]) * stand + (P[:, 0] - leg[:, 0]) * fat
        lz = leg[:, 2] + (P[:, 2] - leg[:, 2]) * np.where(P[:, 1] < 0.12 * back, 0.78, 1.22)
        bx = mid[0] + x * 1.26
        out[:, 0] = np.where(weight > 0, lx * (1 - trunk) + bx * trunk, bx)
        out[:, 2] = np.where(weight > 0, lz * (1 - trunk) + P[:, 2] * trunk, P[:, 2])
        # a fuller belly than a deer's tucked one
        belly = np.exp(-((P[:, 2] - 31) / 9) ** 2) * (1 - R.smooth(0.55 * back, 0.85 * back, P[:, 1])) * R.smooth(0.5 * back, 0.6 * back, P[:, 1])
        out[:, 1] -= 2.2 * belly
        return out.reshape(-1, 3, 3)

    def add_tail(self, rump, coat):
        """A horse's tail: out of the top of the rump and down behind it, full in the middle, in locks at its end."""
        y, z = rump[1] + 0.5, rump[2]
        pts, rad = curve([(rump[0], y, z + 3.0), (rump[0], y + 0.6, z - 1.5), (rump[0], y - 4, z - 5.5), (rump[0], y - 13, z - 7.5), (rump[0], y - 22, z - 7.0)],
                         [(1.6, 1.5), (1.9, 1.7), (2.9, 2.4), (3.1, 2.6), (1.3, 1.1)], 3)
        main = tube(pts, rad[:, 0], rad[:, 1], sides=7, u=(1, 0, 0))
        locks = [cone(np.array([rump[0] + dx, y - 15 + dy, z - 7.4]), np.array([rump[0] + 1.7 * dx, y - 29 + dy, z - 7.6 + dz]), 1.5, 0.9, sides=4)
                 for dx, dy, dz in ((-1.5, 0, 1.2), (0.3, -2, -1.4), (1.7, 1, 0.6))]
        self.tail = [shaded(t, *coat.mane) for t in (main, *locks)]
        # a tuft of hair over each hoof
        for k in (6, 8, 10, 12):
            foot = self.J[k][1]
            x = self.J[0][0][0] + (foot[0] - self.J[0][0][0]) * 1.22
            for dx, dz in ((-1.6, -1.2), (1.6, -1.2), (0, -2.4)):
                root = np.array([x + dx, 6.6, foot[2] + dz + (1.0 if k < 9 else 0.4)])
                self.tail.append(shaded(cone(root, root + np.array([dx * 0.5, -4.6, -0.7]), 1.5, 0.8, sides=4), *coat.socks))


# ---- the man ------------------------------------------------------------------------------------------------

def man(coat, scale):
    """The Elves' worker from the belt up, bare-chested, in his own units: (the build, his waist's middle and half sizes)."""
    d = Donor('elves_worker')
    b = Build(d, Shape(sx=1.1, sz=1.08))
    H = d.H
    level = d.J['waist'][1] - 0.045 * H                 # just under the belt
    def gone(k):
        T, C, part = d.meshes[k]
        far = np.linalg.norm(T.mean(1) - d.J['wristR'], axis=1) > 0.085 * H
        return (((part == HAND_R) & (far | (~coloured(C, ELF_SKIN) & (C[:, 3] != 0))))
                | ((part == HAND_L) & coloured(C, ELF_HAIR)))
    b.cut_off(level, (PELVIS, CHEST) + LEGS, gone)
    for k in b.mesh:
        T, C, part = b.mesh[k]
        team = C[:, 3] == 0
        lit = lit_faces(T)
        skin = coloured(C, ELF_SKIN) | (team & (part != HEAD))
        hair = coloured(C, ELF_HAIR)
        other = ~team & ~skin & ~hair & np.isin(part, (CHEST, PELVIS))
        belt = other & (T.mean(1)[:, 1] < d.J['waist'][1] + 0.06 * H)
        skin |= other & ~belt                           # (leaves on his shoulders)
        C[skin & lit] = rgba(coat.skin[0]); C[skin & ~lit] = rgba(coat.skin[1])
        C[hair & lit] = rgba(coat.mane[0]); C[hair & ~lit] = rgba(coat.mane[1])
        C[belt] = TEAM
    b.warp()
    P = b.mesh['near'][0].reshape(-1, 3)
    y0 = d.warp(np.array([[d.cx, level, d.cz]]), np.array([CHEST]), b.s)[0, 1]
    ring = P[np.abs(P[:, 1] - y0) < 1e-3]
    lo, hi = ring.min(0), ring.max(0)
    return b, (lo + hi) / 2, (hi - lo) / 2


def strap(b, side, r=0.016, behind=True):
    """A leather strap across his chest from the shoulder on `side` to the other hip, lying on the skin before and `behind`."""
    d, H = b.d, b.d.H
    T = b.mesh['near'][0][np.isin(b.mesh['near'][2], (CHEST, PELVIS))]
    sh = d.joint('shoulder' + side, b.s, CHEST)
    neck, waist = d.joint('neck', b.s, CHEST), d.joint('waist', b.s, CHEST)
    x0, y0 = neck[0] + (sh[0] - neck[0]) * 0.62, sh[1] + 0.03 * H
    x1, y1 = neck[0] - (sh[0] - neck[0]) * 0.4, waist[1] + 0.035 * H
    for front in (True, False)[:2 if behind else 1]:
        pts = []
        for t in np.linspace(0, 1, 9):
            x, y = x0 + (x1 - x0) * t, y0 + (y1 - y0) * t
            try: z = R.surface_z(T, x, y, front)
            except ValueError: continue
            pts.append((x, y, z + (0.002 if front else -0.002) * H))
        if len(pts) > 2: b.add(shaded(tube(pts, r * 1.4 * H, r * 0.6 * H, sides=4, u=np.array([0.6, 0.8 * np.sign(x1 - x0), 0])), LEATHER, LEATHER_D))


def mane_down(b, coat):
    """His hair running on down his neck and between his shoulder blades in tufts, as a horse's mane does."""
    d, H = b.d, b.d.H
    T = b.mesh['near'][0][np.isin(b.mesh['near'][2], (CHEST, PELVIS, HEAD))]
    neck, waist = d.joint('neck', b.s, CHEST), d.joint('waist', b.s, CHEST)
    for i, t in enumerate(np.linspace(0.05, 0.72, 5)):
        y = neck[1] + (waist[1] - neck[1]) * t
        z = R.surface_z(T, neck[0], y, False)
        root = np.array([neck[0], y, z + 0.012 * H])
        b.add(shaded(cone(root, root + np.array([(0.012 if i % 2 else -0.012) * H, -0.09 * H, -0.035 * H]), 0.03 * H, 0.02 * H, sides=4, u=(1, 0, 0)), *coat.mane))


def beard(b, tones, long=0.09):
    """A beard from his chin, in three locks."""
    H = b.d.H
    pts = b.mesh['near'][0][b.mesh['near'][2] == HEAD].reshape(-1, 3)
    nose = pts[pts[:, 2].argmax()]
    for dx, l in ((-0.024, 0.7), (0.024, 0.7), (0.0, 1.0)):
        root = np.array([b.d.joint('neck', b.s, CHEST)[0] + dx * H, nose[1] - 0.04 * H, nose[2] - 0.034 * H])
        b.add(shaded(cone(root, root + np.array([-0.2 * dx * H, -long * l * H, 0.004 * H]), 0.02 * H, 0.018 * H, sides=5), *tones))


def breast(coat, c, half, scale, horse):
    """What he stands on, in the horse's frame: from his belt down into its breast, in its coat."""
    top = horse.breast
    rx, rz = half[0] * scale * 1.04, half[2] * scale * 1.04
    line = [(0.0, 0.0, rx, rz), (-4.5, -0.2, rx * 1.2, rz * 1.14), (-10.5, -1.2, rx * 1.34, rz * 1.18),
            (-16.0, -2.4, rx * 1.1, rz * 0.96), (-20.0, -4.0, rx * 0.6, rz * 0.5)]
    pts, rad = curve([(top[0], top[1] + STAND + y, top[2] + z) for y, z, _, _ in line], [(u, v) for _, _, u, v in line], 1)
    pts[0] = (top[0], top[1] + STAND, top[2])
    T = tube(pts, rad[:, 0], rad[:, 1], sides=9, u=(1, 0, 0))
    # not turned on a lathe: each corner under his belt pushed in or out a little
    V, at = np.unique(np.round(T.reshape(-1, 3), 4), axis=0, return_inverse=True)
    low = V[:, 1] < top[1] + STAND - 1e-3
    V[low] += np.random.default_rng(5).uniform(-0.55, 0.55, (int(low.sum()), 3))
    T = V[at.ravel()].reshape(-1, 3, 3)
    return T, in_coat(T, coat.coat)


STAND = 3.0          # how far over the withers his belt is (voxels)
SCALE = 1.06         # his size beside the Elves' worker's


def assemble(name, coat, arm):
    """Writes centaur `name`: the whole and the man alone. `arm` gives the man his weapon and dress."""
    horse = Horse(coat)
    b, c, half = man(coat, SCALE)
    arm(b, coat)
    place = lambda P: (P - c) * SCALE + horse.breast + np.array([0, STAND, 0])
    stands = breast(coat, c, half, SCALE, horse)
    near_h, lite_h = horse.body
    extra = [(place(t), col) for t, col in b.extra] + [stands]
    men = {k: [(place(b.mesh[k][0]), b.mesh[k][1])] + extra for k in ('near', 'lite')}
    whole = {'near': [near_h] + horse.tail + men['near'], 'lite': [lite_h] + horse.tail + men['lite']}
    P = np.concatenate([t.reshape(-1, 3) for t, _ in whole['near']])
    lo = P.min(0)
    N = [int(np.ceil(v)) + 1 for v in P.max(0) - lo]
    for out, sets in ((name, whole), (name + '_man', men)):
        for suffix, key in (('', 'near'), ('_lite', 'lite')):
            R.save_mesh(f'{LOW}/{out}{suffix}.msh.gz', np.concatenate([t - lo for t, _ in sets[key]]), np.concatenate([col for _, col in sets[key]]))
        n = save_vox(f'{LOW}/{out}.vox.gz', [(t - lo, col) for t, col in sets['near']], N)
        print(f'{out}: {sum(len(t) for t, _ in sets["near"])} and {sum(len(t) for t, _ in sets["lite"])} triangles, {n} voxels {tuple(N)}', flush=True)


def save_vox(path, pieces, N):
    """The voxel copy, in a grid of N: what is inside any of the closed `pieces`, coloured from the nearest triangle."""
    solid = np.zeros(N, bool)
    for t, _ in pieces: solid |= R.parity_fill(t, N)
    solid |= R.ndi.binary_closing(solid, np.ones((3, 3, 3), bool), border_value=0)
    T, C = np.concatenate([t for t, _ in pieces]), np.concatenate([col for _, col in pieces])
    keys = [tuple(int(v) for v in k) for k in C]
    pal = sorted(set(keys))
    index = {k: i + 1 for i, k in enumerate(pal)}
    ix = np.argwhere(solid)
    _, near = R.cKDTree(T.mean(1)).query(ix + 0.5)
    cells = np.zeros(N, np.uint8)
    cells[ix[:, 0], ix[:, 1], ix[:, 2]] = [index[keys[t]] for t in near]
    rgb = [(255, 0, 255) if k[3] == 0 else k[:3] for k in pal]
    data = b'VOXC' + struct.pack('<4i', *N, len(rgb)) + b''.join(bytes(k) for k in rgb) + cells.transpose(2, 1, 0).tobytes()
    with open(path, 'wb') as fh, gzip.GzipFile(fileobj=fh, mode='wb', mtime=0) as g: g.write(data)
    return int(solid.sum())


# ---- the two of them ----------------------------------------------------------------------------------------

def archer(b, coat):
    """A bay centaur with a bow in his left hand and a quiver over his shoulder, his long dark hair a mane down his back."""
    d, H = b.d, b.d.H
    mane_down(b, coat)
    strap(b, 'L', behind=False)              # (the quiver lies over it)
    a = Donor('elf_archer')
    side = a.weapon_hand()
    T, C, part = a.meshes['near']
    bow = a.item('near', side, 0.045)
    k = H / a.H
    fist = T[(part == (HAND_L if side == 'L' else HAND_R)) & ~bow].reshape(-1, 3).mean(0)
    to = b.fist('R')
    cap, src = R.close_holes(T[bow])
    bt, bc = np.concatenate([T[bow], cap]), np.concatenate([C[bow], C[bow][src]])
    b.add(((bt - fist) * k + to, bc))
    # the quiver, slung across his back, its arrows over his shoulder
    chest = b.mesh['near'][0][np.isin(b.mesh['near'][2], (CHEST, PELVIS))]
    neck, waist = d.joint('neck', b.s, CHEST), d.joint('waist', b.s, CHEST)
    mid = neck + (waist - neck) * 0.3
    z = R.surface_z(chest, mid[0], mid[1], False) - 0.045 * H
    along = np.array([-0.42, 0.9, -0.05]); along /= np.linalg.norm(along)
    foot, top = np.array([mid[0], mid[1], z]) - 0.15 * H * along, np.array([mid[0], mid[1], z]) + 0.16 * H * along
    b.add(shaded(tube([foot, (foot + top) / 2, top], np.array([0.024, 0.031, 0.035]) * H, sides=6), LEATHER, LEATHER_D))
    for dx, dz, l in ((-0.018, 0.012, 0.1), (0.016, 0.014, 0.085), (0.0, -0.016, 0.11), (0.02, -0.01, 0.07)):
        root = top + np.array([dx, 0, dz]) * H - 0.02 * H * along
        tip = root + (l + 0.02) * H * along
        b.add(shaded(tube([root, tip], 0.0055 * H, sides=4), WOOD, WOOD_D))
        b.add(shaded(cone(tip, tip - 0.055 * H * along, 0.015 * H, 0.007 * H, sides=4), (236, 230, 214), (196, 188, 170)))


def lancer(b, coat):
    """A grey centaur with an iron cap, a beard, a long lance in his right hand and a round hide shield on his left arm."""
    d, H = b.d, b.d.H
    mane_down(b, coat)
    strap(b, 'R')
    for k in b.mesh:                                    # the cap: the top of his hair, iron
        T, C, part = b.mesh[k]
        top = T[part == HEAD].reshape(-1, 3)[:, 1].max()
        cap = (part == HEAD) & coloured(C, coat.mane) & (T.mean(1)[:, 1] > top - 0.07 * H)
        lit = lit_faces(T)
        C[cap & lit] = rgba(IRON); C[cap & ~lit] = rgba(IRON_D)
    c, h, lo, hi = b.head
    b.add(shaded(cone(np.array([d.joint('neck', b.s, CHEST)[0], hi[1] - 0.012 * H, c[2] - 0.1 * h[2]]), np.array([d.joint('neck', b.s, CHEST)[0], hi[1] + 0.055 * H, c[2] - 0.1 * h[2]]), 0.03 * H, sides=5), IRON, IRON_D))
    beard(b, coat.mane)
    g = b.fist('L')
    b.top = np.array([c[0], hi[1] + 0.055 * H, c[2] + 0.5 * h[2]])
    at, along = R.pole_in_fist(g, b.top, H)
    foot, head = at(g[1] - 0.42 * H), at(g[1] + 0.72 * H)
    b.add(shaded(tube([foot, head], 0.0125 * H, sides=5), WOOD, WOOD_D))
    b.add(shaded(cone(head - 0.01 * H * along, head + 0.17 * H * along, 0.026 * H, 0.01 * H, sides=4, u=(1, 0, 0)), STEEL, STEEL_D))
    # a pennon of the owner's colour under its head
    flag = head - 0.03 * H * along
    b.add((cone(flag - 0.035 * H * along, flag - 0.035 * H * along + np.array([-0.01, -0.02, -0.17]) * H, 0.034 * H, 0.005 * H, sides=4, u=along), np.array([TEAM] * 8, np.uint8)))
    w, e = b.wrist('R'), d.joint('elbowR', b.s, R.FARM_R)
    face = (w * 0.55 + e * 0.45) + np.array([0.034 * H, 0.0, 0.01 * H])
    b.add(shaded(blob(face, 0.15 * H, 71, squash=(0.09, 1.0, 1.0), rough=0.05), HIDE, HIDE_D))
    b.add(shaded(blob(face + np.array([0.014 * H, 0, 0]), 0.045 * H, 72, squash=(0.4, 1.0, 1.0), rough=0.05), IRON, IRON_D))


MODELS = {'centaur_archer': (BAY, archer), 'centaur_lancer': (GREY, lancer)}


def main(names):
    for n in names or MODELS: assemble(n, *MODELS[n])


if __name__ == '__main__':
    main(sys.argv[1:])
