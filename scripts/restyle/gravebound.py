"""The Gravebound's dead (see "The Gravebound" in docs/rules.md), sculpted by hand in voxels (no Meshy model, no Settler
underneath): every one of them bare bone, so they read as the dead and not as men in dark armour.

  skeleton     a skeleton warrior: skull, ribcage and spine open to the air, arm and leg bones, a rusted spear and a
               round shield in the owner's colour, a rag of the owner's colour hung from the hips
  bone_archer  a skeleton bowman: a hood and a sash of the owner's colour over the bones, a quiver of black-fletched
               arrows on its back, a long bow of old yew in its hand
  grave_rider  a skeleton knight on a dead horse: the horse's ribs bare along its flank, rotted hide on its neck and
               rump, a skull for a head; the rider in a rusted helm and a cloak of the owner's colour, a long lance
  gravecaller  a hooded caller of the dead: a robe of the owner's colour gone to rags at the hem, a skull in the hood,
               bone hands, a crooked staff hung with a lantern of green grave-light
  lich         the lich, a head taller than the rest: a crown of iron with violet gems, a skull with burning eyes, the
               ribcage open under a high-collared mantle of the owner's colour, a robe to the ground, a great staff
               with a soul crystal in a cage of bone

Every eye burns with violet soul-fire, the gravecaller's lantern green: the colours in GLOW are written as glowing
(scripts/voxel-lowpoly.py MODELS). Writes game/models/lowpoly/<name>.vox.gz (VOXC: x across, y up, z to the front, a
voxel 1/32 of a block); then scripts/voxel-lowpoly.py makes the meshes and scripts/rig-lowpoly.py the rigs of all but
the rider (a mount is drawn in one piece). Run:

  python3 scripts/restyle/gravebound.py [--preview=OUT.png]
  python3 scripts/voxel-lowpoly.py skeleton bone_archer grave_rider gravecaller lich
  python3 scripts/rig-lowpoly.py skeleton bone_archer gravecaller lich
"""
import gzip, math, os, struct, sys
import numpy as np

LOW = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models', 'lowpoly')

BONE, BONE_D, BONE_DD = (226, 216, 186), (184, 170, 138), (130, 116, 92)
SOCKET = (26, 18, 30)
SOUL, SOUL_L = (166, 92, 255), (226, 196, 255)     # soul-fire: eyes, gems, the lich's crystal (glow)
GRAVE = (120, 255, 150)                             # the gravecaller's lantern (glow)
RUST, RUST_D, IRON = (112, 96, 84), (78, 68, 62), (96, 96, 102)
RAG, RAG_D = (60, 54, 64), (40, 36, 44)
WOOD, WOOD_D = (98, 70, 46), (66, 46, 30)
HIDE, HIDE_D = (104, 98, 86), (70, 64, 58)
FLETCH = (30, 28, 34)
TEAM, TEAM_D = (255, 0, 255), (150, 0, 150)
GLOW = {'skeleton': (SOUL, SOUL_L), 'bone_archer': (SOUL, SOUL_L), 'grave_rider': (SOUL, SOUL_L),
        'gravecaller': (SOUL, SOUL_L, GRAVE), 'lich': (SOUL, SOUL_L)}


class Grid:
    def __init__(self, X, Y, Z):
        self.c = np.zeros((X, Y, Z), np.uint8)
        self.pal = []
        self.X, self.Y, self.Z = X, Y, Z
        g = np.indices((X, Y, Z)).astype(np.float32) + 0.5
        self.p = g  # voxel middles

    def col(self, rgb):
        if rgb not in self.pal:
            self.pal.append(rgb)
        return self.pal.index(rgb) + 1

    def put(self, mask, rgb, over=True):
        i = self.col(rgb) if rgb else 0
        if over:
            self.c[mask] = i
        else:
            self.c[mask & (self.c == 0)] = i

    # --- shapes, each a mask over the grid ---
    def ell(self, cx, cy, cz, rx, ry, rz):
        x, y, z = self.p
        return ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 + ((z - cz) / rz) ** 2 <= 1

    def ball(self, c, r):
        return self.ell(c[0], c[1], c[2], r, r, r)

    def rod(self, a, b, r, r2=None):
        """A capsule from a to b, radius r at a and r2 at b."""
        r2 = r if r2 is None else r2
        a, b = np.array(a, np.float32), np.array(b, np.float32)
        d = b - a
        L2 = float(d @ d) or 1e-6
        x, y, z = self.p
        t = ((x - a[0]) * d[0] + (y - a[1]) * d[1] + (z - a[2]) * d[2]) / L2
        t = np.clip(t, 0, 1)
        qx, qy, qz = x - (a[0] + t * d[0]), y - (a[1] + t * d[1]), z - (a[2] + t * d[2])
        return qx * qx + qy * qy + qz * qz <= (r + (r2 - r) * t) ** 2

    def box(self, x0, y0, z0, x1, y1, z1):
        x, y, z = self.p
        return (x >= x0) & (x <= x1) & (y >= y0) & (y <= y1) & (z >= z0) & (z <= z1)

    def disc(self, c, n, r, t):
        """A disc round c, facing n, radius r, t thick."""
        n = np.array(n, np.float32); n /= np.linalg.norm(n)
        x, y, z = self.p
        dx, dy, dz = x - c[0], y - c[1], z - c[2]
        h = dx * n[0] + dy * n[1] + dz * n[2]
        rr = dx * dx + dy * dy + dz * dz - h * h
        return (np.abs(h) <= t / 2) & (rr <= r * r), np.sqrt(np.maximum(rr, 0))

    def write(self, name):
        X, Y, Z = self.c.shape
        data = b'VOXC' + struct.pack('<4i', X, Y, Z, len(self.pal))
        data += bytes(v for rgb in self.pal for v in rgb)
        data += self.c.transpose(2, 1, 0).astype(np.uint8).tobytes()
        with open(os.path.join(LOW, name + '.vox.gz'), 'wb') as f:
            f.write(gzip.compress(data, mtime=0))
        print(f'{name}: {X}x{Y}x{Z}, {int((self.c > 0).sum())} voxels, {len(self.pal)} colours')


def hash01(x, y, z):
    return (np.sin(x * 12.9898 + y * 78.233 + z * 37.719) * 43758.5453) % 1.0


def rags(g, mask, rgb, dark, hem=None, ragged=3.0):
    """Cloth with a torn hem: below hem a column is cut away by a steady noise, and shaded in stripes."""
    x, y, z = g.p
    m = mask
    if hem is not None:
        cut = hem + hash01(np.floor(x / 2), 0, np.floor(z / 2)) * ragged
        m = m & (y >= cut)
    stripe = hash01(np.floor(x / 3), 1, np.floor(z / 3)) < 0.35
    g.put(m & ~stripe, rgb)
    g.put(m & stripe, dark)


# --- the bones ---------------------------------------------------------------------------------------------------

def skull(g, c, s=1.0, jaw=True):
    """A skull at c (the middle of the cranium) facing +z, about 13 voxels across at s=1."""
    cx, cy, cz = c
    g.put(g.ell(cx, cy, cz, 5.4 * s, 5.6 * s, 6.0 * s), BONE)
    # the face, a little narrower, forward and down
    g.put(g.ell(cx, cy - 2.6 * s, cz + 1.8 * s, 4.6 * s, 4.0 * s, 4.6 * s), BONE)
    # cheekbones
    for sx in (-1, 1):
        g.put(g.ell(cx + sx * 3.6 * s, cy - 2.0 * s, cz + 3.2 * s, 1.6 * s, 1.3 * s, 1.6 * s), BONE)
    if jaw:
        g.put(g.ell(cx, cy - 6.2 * s, cz + 2.0 * s, 3.6 * s, 1.8 * s, 3.8 * s), BONE_D)
        # teeth: a light row over a dark gap
        g.put(g.box(cx - 3 * s, cy - 5.2 * s, cz + 4.6 * s, cx + 3 * s, cy - 4.4 * s, cz + 6.4 * s), SOCKET)
        x, y, z = g.p
        teeth = g.box(cx - 2.8 * s, cy - 4.9 * s, cz + 4.2 * s, cx + 2.8 * s, cy - 3.4 * s, cz + 6.2 * s) & (np.floor(x) % 2 == 0)
        g.put(teeth, BONE)
    # eye sockets deep and dark, a soul-fire in each
    for sx in (-1, 1):
        e = (cx + sx * 2.2 * s, cy - 1.0 * s, cz + 4.6 * s)
        g.put(g.ell(e[0], e[1], e[2], 1.9 * s, 1.7 * s, 2.2 * s), SOCKET)
        g.put(g.ball((e[0], e[1], e[2] - 0.6 * s), 1.1 * s), SOUL)
        g.put(g.ball((e[0], e[1] + 0.2 * s, e[2] - 0.2 * s), 0.55 * s), SOUL_L)
    # the nose, a dark triangle
    x, y, z = g.p
    nose = g.box(cx - 1.0 * s, cy - 3.6 * s, cz + 4.8 * s, cx + 1.0 * s, cy - 2.2 * s, cz + 7 * s) & (np.abs(x - cx) <= (y - (cy - 3.6 * s)) * 0.7 + 0.3)
    g.put(nose & (g.c > 0), SOCKET)


def ribcage(g, cx, y0, y1, cz, w, d, ribs=4, colour=BONE):
    """Ribs in rings round the spine, open between them, the sternum down the front."""
    x, y, z = g.p
    h = (y1 - y0)
    for k in range(ribs):
        yy = y0 + h * (k + 0.5) / ribs
        tw = w * (0.78 + 0.22 * math.sin(math.pi * (k + 0.8) / (ribs + 0.6)))
        ring = (((x - cx) / tw) ** 2 + ((z - cz) / d) ** 2)
        band = (ring <= 1) & (ring >= 0.52) & (np.abs(y - yy + (np.abs(x - cx) / w) * 1.2) <= 1.05)
        g.put(band, colour if k % 2 == 0 else BONE_D)
    g.put(g.box(cx - 1.2, y0 + h * 0.15, cz + d - 1.6, cx + 1.2, y1, cz + d + 0.4), colour)
    # the spine behind
    g.put(g.rod((cx, y0 - 2, cz - d + 1.2), (cx, y1 + 2, cz - d + 1.6), 1.7), BONE_D)


def limb(g, a, b, r, joint=True, colour=BONE):
    g.put(g.rod(a, b, r), colour)
    if joint:
        g.put(g.ball(b, r * 1.45), BONE_D)
        g.put(g.ball(a, r * 1.35), BONE_D)


def hand(g, c, r=2.0):
    g.put(g.ell(c[0], c[1], c[2], r, r * 1.3, r * 1.1), BONE)
    for k in (-1, 0, 1):
        g.put(g.rod((c[0] + k * r * 0.5, c[1] - r * 0.6, c[2] + r * 0.4), (c[0] + k * r * 0.5, c[1] - r * 1.8, c[2] + r * 0.6), 0.6), BONE_D)


def skeleton_body(g, cx, cz, top=62, arms=None, legs=True, ribs=True, bulk=1.0):
    """A standing skeleton, the skull's crown at top. arms: ((shoulder, elbow, wrist) for -x, then +x) or None for the
    default, arms hanging a little out from the sides."""
    s = top / 62.0
    hip_y, knee_y, ankle_y = 29 * s, 15 * s, 3.5 * s
    lx = 5.0 * s
    if legs:
        for sx in (-1, 1):
            hip = (cx + sx * lx, hip_y, cz)
            knee = (cx + sx * (lx + 0.6), knee_y, cz + 1.2)
            ankle = (cx + sx * (lx + 0.8), ankle_y, cz - 0.2)
            limb(g, hip, knee, 2.1 * bulk)
            limb(g, knee, ankle, 1.8 * bulk)
            g.put(g.ell(ankle[0], 1.6, ankle[2] + 2.4, 2.2, 1.6, 4.0), BONE)  # the foot
            g.put(g.ball(knee, 2.7 * bulk), BONE)  # kneecap
    # pelvis: a wide bowl
    g.put(g.ell(cx, hip_y + 2.2 * s, cz, 7.0 * s, 3.4 * s, 4.2 * s) & ~g.ell(cx, hip_y + 4.0 * s, cz + 0.6, 4.6 * s, 3.4 * s, 3.0 * s), BONE_D)
    if ribs:
        ribcage(g, cx, 35 * s, 48 * s, cz, 7.6 * s, 4.6 * s)
        g.put(g.rod((cx, hip_y + 2 * s, cz - 2.6), (cx, 36 * s, cz - 3.0), 1.8), BONE_D)  # the lumbar spine
    # collarbones and the neck
    g.put(g.rod((cx - 9 * s, 48.5 * s, cz), (cx + 9 * s, 48.5 * s, cz), 1.3), BONE)
    g.put(g.rod((cx, 47 * s, cz - 1.5), (cx, 52 * s, cz - 0.8), 1.7), BONE_D)
    skull(g, (cx, top - 6.0 * s, cz + 0.2), s)
    if arms is None:
        arms = []
        for sx in (-1, 1):
            arms.append(((cx + sx * 9.6 * s, 47.5 * s, cz), (cx + sx * 11.6 * s, 35 * s, cz + 1.0), (cx + sx * 12.4 * s, 24.5 * s, cz + 3.0)))
    for sh, el, wr in arms:
        g.put(g.ball(sh, 2.8 * s * bulk), BONE)  # the shoulder
        limb(g, sh, el, 1.8 * bulk)
        limb(g, el, wr, 1.6 * bulk)
        d = np.array(wr) - np.array(el); d = d / np.linalg.norm(d)
        hand(g, tuple(np.array(wr) + d * 2.0), 2.0)
    return arms


# --- the five --------------------------------------------------------------------------------------------------

def skeleton():
    g = Grid(52, 76, 30)
    cx, cz = 24, 13
    # the spear arm bent at the elbow, the hand forward; the shield arm hanging, the shield on its forearm
    arms = [((cx - 9.6, 47.5, cz), (cx - 11.8, 36.0, cz + 0.5), (cx - 12.4, 31.0, cz + 8.0)),
            ((cx + 9.6, 47.5, cz), (cx + 12.0, 36.0, cz + 0.5), (cx + 13.0, 31.0, cz + 7.5))]
    arms = skeleton_body(g, cx, cz, arms=arms, bulk=1.2)
    (_, _, wl), (_, _, wr) = arms
    # a rag of the owner's colour hung before and behind the hips, and a belt of rusted iron
    x, y, z = g.p
    rags(g, g.box(cx - 5.5, 16, cz + 3.0, cx + 5.5, 31, cz + 5.2) & (np.abs(x - cx) <= 5.5 - (31 - y) * 0.12), TEAM, TEAM_D, hem=16, ragged=4)
    rags(g, g.box(cx - 5.0, 18, cz - 5.6, cx + 5.0, 31, cz - 3.4), TEAM, TEAM_D, hem=18, ragged=4)
    g.put(g.box(cx - 7.2, 30, cz - 4.5, cx + 7.2, 32.2, cz + 5.0) & g.ell(cx, 31, cz, 7.6, 3, 5.4), RUST_D)
    # a rusted pauldron on the shield shoulder, and a rusted half-helm
    g.put(g.ell(cx + 11.0, 48.0, cz, 3.4, 2.8, 3.8) & (g.p[1] >= 47), RUST)
    g.put(g.ell(cx, 57.5, cz + 0.2, 6.2, 5.0, 6.6) & (g.p[1] >= 58.0) & ~g.ell(cx, 57.5, cz + 0.2, 5.0, 4.0, 5.4), RUST)
    g.put(g.box(cx - 0.8, 51, cz + 5.6, cx + 0.8, 58.5, cz + 7.0), RUST_D)  # the nose guard
    # the spear in the -x hand, upright, a rusted head and a rag of the owner's colour under it
    hx, hz = wl[0] - 0.4, wl[2] + 2.4
    g.put(g.rod((hx, 1, hz), (hx, 66, hz), 1.0), WOOD)
    g.put(g.rod((hx, 66, hz), (hx, 74.5, hz), 2.0, 0.3), RUST)
    g.put(g.box(hx - 2.2, 64.5, hz - 0.8, hx + 2.2, 66, hz + 0.8), RUST_D)
    rags(g, g.box(hx - 0.6, 57, hz - 3.5, hx + 0.6, 64, hz - 0.6), TEAM, TEAM_D, hem=None)
    # the round shield on the +x forearm, facing the front, painted the owner's colour with a bone boss
    sc = (wr[0] + 3.0, 31.0, wr[2] + 2.5)
    face, rr = g.disc(sc, (0.45, 0, 1), 8.8, 2.2)
    g.put(face & (rr > 7.4), RUST_D)
    g.put(face & (rr <= 7.4), TEAM)
    g.put(face & (rr <= 7.4) & (np.abs(g.p[0] - sc[0]) < 1.2), TEAM_D)
    g.put(g.ball((sc[0] + 0.9, sc[1], sc[2] + 1.6), 2.4), BONE)
    g.write('skeleton')
    return g


def bone_archer():
    g = Grid(52, 74, 32)
    cx, cz = 24, 15
    s = 1.0
    # the bow arm reaches forward on +x, the other hangs at the side
    arms = [((cx - 9.6, 47.5, cz), (cx - 11.8, 35.5, cz + 0.5), (cx - 12.6, 25.0, cz + 2.4)),
            ((cx + 9.6, 47.5, cz), (cx + 12.6, 38.0, cz + 4.0), (cx + 14.0, 31.0, cz + 10.0))]
    arms = skeleton_body(g, cx, cz, top=61, arms=arms)
    x, y, z = g.p
    # a hood and a mantle of the owner's colour over the skull and shoulders
    head = (cx, 55.0, cz + 0.2)
    hood = g.ell(head[0], head[1] + 0.8, head[2] - 0.6, 7.6, 7.8, 8.0) & ~g.ell(head[0], head[1] + 0.2, head[2] + 0.2, 6.2, 6.6, 6.8)
    hood &= ~((z > head[2] + 2.4) & (y < head[1] + 3.5) & (np.abs(x - cx) < 5.4))   # open in front for the face
    rags(g, hood, TEAM, TEAM_D)
    mantle = g.ell(cx, 46.5, cz, 11.6, 4.6, 7.2) & (y >= 44) & ~g.ell(cx, 46.5, cz, 9.0, 3.2, 5.6)
    rags(g, mantle, TEAM, TEAM_D, hem=43.5, ragged=2.5)
    # a sash across the chest, and a loin rag
    sash = g.rod((cx - 8, 47, cz + 3.8), (cx + 7, 31, cz + 3.8), 1.4) | g.rod((cx - 8, 47, cz - 4.8), (cx + 7, 31, cz - 4.8), 1.4)
    g.put(sash & ~(g.c == g.col(SOUL)), TEAM_D)
    rags(g, g.box(cx - 5.0, 17, cz + 3.0, cx + 5.0, 31, cz + 5.0), RAG, RAG_D, hem=17, ragged=4)
    g.put(g.box(cx - 7.0, 30, cz - 4.5, cx + 7.0, 32, cz + 5.0) & g.ell(cx, 31, cz, 7.4, 3, 5.2), WOOD_D)
    # the quiver on the back, black fletchings out of the top over the -x shoulder
    qa, qb = (cx + 4, 28, cz - 7.0), (cx - 5, 50, cz - 7.0)
    g.put(g.rod(qa, qb, 2.8), WOOD_D)
    g.put(g.rod((qa[0] + 0.5, 30, qa[2]), (qa[0] + 0.2, 31, qa[2]), 3.1), RUST)
    for k in range(4):
        tip = (qb[0] - 1.6 + k * 1.1, qb[1] + 6.5 + (k % 2), qb[2] + (k - 1.5) * 0.9)
        g.put(g.rod((qb[0] - 1 + k * 0.6, qb[1], qb[2]), tip, 0.55), WOOD)
        g.put(g.rod((tip[0], tip[1] - 2.6, tip[2]), tip, 1.1, 0.4), FLETCH)
    # the bow, a long curve of old yew held upright in the +x hand, the string drawn thin
    (_, _, wr) = arms[1]
    el = arms[1][1]
    d = np.array(wr) - np.array(el); d /= np.linalg.norm(d)
    hx, hy, hz = np.array(wr) + d * 2.0   # the grip, in the hand
    pts = []
    for k in range(25):
        t = (k / 24) * 2 - 1
        pts.append((hx + 0.6 * t * t, hy + t * 22.0, hz - 3.0 * t * t))
    for a, b in zip(pts, pts[1:]):
        g.put(g.rod(a, b, 1.6), WOOD if abs(a[1] - hy) > 4 else WOOD_D)
    g.put(g.rod(pts[0], pts[-1], 0.45), BONE_D)
    g.write('bone_archer')
    return g


def grave_rider():
    g = Grid(46, 96, 98)
    cx = 22
    x, y, z = g.p
    # --- the dead horse, head to +z ---
    bz0, bz1, by = 26, 70, 42  # the barrel from rump to chest, its middle height
    # rotted hide over the rump and the chest; the ribs bare between them
    g.put(g.ell(cx, by + 1, bz0 + 5, 10.0, 10.0, 9.0), HIDE)
    g.put(g.ell(cx, by + 1, bz1 - 3, 9.4, 10.6, 7.8), HIDE)
    ribs = (z > bz0 + 11) & (z < bz1 - 8)
    for k in range(6):
        zz = bz0 + 13.5 + k * 4.2
        ring = ((x - cx) / 9.8) ** 2 + ((y - by) / 10.0) ** 2
        band = (ring <= 1) & (ring >= 0.55) & (np.abs(z - zz) <= 1.3) & (y < by + 8.5)
        g.put(band & ribs, BONE if k % 2 == 0 else BONE_D)
    g.put(g.rod((cx, by + 8.5, bz0 + 2), (cx, by + 9.5, bz1 + 2), 2.2), BONE_D)  # the backbone along the top
    g.put(g.ell(cx, by + 1, (bz0 + bz1) / 2, 6.0, 6.5, 12.0) & ribs, SOCKET)       # the dark hollow inside
    # patches of the hide gone to bone
    patch = (hash01(np.floor(x / 3), np.floor(y / 3), np.floor(z / 3)) < 0.22) & (g.c == g.col(HIDE))
    g.put(patch, HIDE_D)
    # the legs: bare bone below the knee, hooves of old iron
    for sx, zz, back in ((-1, bz0 + 4, True), (1, bz0 + 4, True), (-1, bz1 - 3, False), (1, bz1 - 3, False)):
        top = (cx + sx * 5.2, by - 4, zz)
        knee = (cx + sx * 5.4, by - 17, zz + (-2.5 if back else 2.0))
        foot = (cx + sx * 5.4, 4, zz + (1.0 if back else 0.0))
        g.put(g.rod(top, knee, 3.2, 2.2), HIDE if back else HIDE_D)
        limb(g, knee, foot, 1.8)
        g.put(g.rod((foot[0], 0.5, foot[2] + 0.5), (foot[0], 4.2, foot[2] + 0.5), 2.6), IRON)
    # the neck reaching up and forward, a mane of rags, and the horse's skull
    neck_a, neck_b = (cx, by + 4, bz1 - 2), (cx, by + 22, bz1 + 12)
    g.put(g.rod(neck_a, neck_b, 5.6, 3.8), HIDE_D)
    for k in range(7):
        t = k / 6
        p = (cx, neck_a[1] + (neck_b[1] - neck_a[1]) * t + 4.2, neck_a[2] + (neck_b[2] - neck_a[2]) * t - 3.6)
        g.put(g.rod(p, (p[0] + (k % 2 - 0.5) * 2, p[1] - 6 - (k % 3), p[2] - 2.4), 1.0), RAG)
    hs = (cx, by + 22, bz1 + 14)   # the back of the horse's skull
    snout = (cx, by + 13, bz1 + 26)
    g.put(g.rod(hs, snout, 4.2, 2.6), BONE)
    g.put(g.rod((cx, by + 18, bz1 + 16), (cx, by + 11.5, bz1 + 24.5), 2.6, 2.0), BONE_D)  # the jaw
    for sx in (-1, 1):
        e = (cx + sx * 3.6, by + 20.5, bz1 + 17.5)
        g.put(g.ball(e, 1.9), SOCKET)
        g.put(g.ball((e[0] + sx * 0.3, e[1], e[2]), 1.25), SOUL)
        g.put(g.rod((cx + sx * 2.4, by + 24.5, bz1 + 13.5), (cx + sx * 3.0, by + 28.5, bz1 + 11.5), 1.1, 0.5), BONE_D)  # the ears
    g.put(g.rod((cx, by + 14.5, bz1 + 25.5), (cx, by + 14.5, bz1 + 26.5), 1.2) , SOCKET)
    # the tail, a hank of rag
    g.put(g.rod((cx, by + 6, bz0 - 3), (cx, by - 14, bz0 - 8), 1.8, 0.8), RAG_D)
    # a caparison of the owner's colour over the back, hanging torn down each flank, and a saddle
    cap = g.box(cx - 11.2, by + 1, 43, cx + 11.2, by + 11.5, 55) & g.ell(cx, by, (bz0 + bz1) / 2, 11.2, 12.4, 30) & ~g.ell(cx, by, (bz0 + bz1) / 2, 9.8, 11.0, 30)
    rags(g, cap, TEAM, TEAM_D, hem=by, ragged=4)
    g.put(g.ell(cx, by + 10.4, 49, 6.0, 2.2, 7.0), WOOD_D)
    # --- the rider, a skeleton knight sitting at the saddle, lance couched on +x ---
    rz, ry = 49, by + 11   # the seat
    hip = (cx, ry + 1.5, rz)
    g.put(g.ell(cx, ry + 3, rz, 6.4, 3.0, 4.4), BONE_D)   # pelvis
    for sx in (-1, 1):
        kn = (cx + sx * 9.2, ry - 1, rz + 6)
        an = (cx + sx * 9.6, ry - 14, rz + 4)
        limb(g, (cx + sx * 4.6, ry + 2, rz), kn, 2.0)
        limb(g, kn, an, 1.8)
        g.put(g.ell(an[0], an[1] - 1.5, an[2] + 2, 2.0, 1.4, 3.4), RUST)  # iron boots in the stirrups
    ribcage(g, cx, ry + 7, ry + 19, rz, 7.4, 4.6)
    g.put(g.rod((cx, ry + 3, rz - 2.6), (cx, ry + 8, rz - 3.0), 1.8), BONE_D)
    # a breastplate of rusted iron over the ribs' top half
    g.put(g.ell(cx, ry + 16, rz + 1.0, 8.2, 5.0, 5.6) & (y >= ry + 14) & (z >= rz + 1.5), RUST)
    g.put(g.rod((cx - 9, ry + 20, rz), (cx + 9, ry + 20, rz), 1.3), BONE)
    g.put(g.rod((cx, ry + 19, rz - 1.4), (cx, ry + 24, rz - 0.8), 1.7), BONE_D)
    head = (cx, ry + 28.5, rz + 0.4)
    skull(g, head, 0.95)
    # a great helm of rust open at the face, a crest of the owner's colour
    helm = g.ell(head[0], head[1] + 0.4, head[2], 6.4, 6.4, 6.8) & ~g.ell(head[0], head[1] + 0.2, head[2] + 0.2, 5.3, 5.5, 5.8)
    helm &= ~((z > head[2] + 2) & (y < head[1] + 1.5) & (y > head[1] - 5.5) & (np.abs(x - cx) < 4.4))
    helm &= y > head[1] - 4
    g.put(helm, RUST)
    g.put(g.box(cx - 1, head[1] + 5.5, head[2] - 6, cx + 1, head[1] + 9, head[2] + 4) & g.ell(cx, head[1] + 4, head[2] - 1, 2, 6, 6.5), TEAM)
    # shoulders and arms: -x on the reins, +x holding the lance couched
    for sx in (-1, 1):
        sh = (cx + sx * 9.6, ry + 19.5, rz)
        g.put(g.ell(sh[0], sh[1] + 0.6, sh[2], 4.0, 3.0, 4.2), RUST)
        el = (cx + sx * 11.4, ry + 10.5, rz + 4)
        wr = (cx + sx * 8.0, ry + 7.5, rz + 11)
        limb(g, sh, el, 1.8)
        limb(g, el, wr, 1.6)
        hand(g, wr, 2.0)
    g.put(g.rod((cx - 8, ry + 7.5, rz + 11), (cx, by + 14, bz1 + 18), 0.5), WOOD_D)   # the reins to the horse's jaw
    # a long cloak of the owner's colour off the shoulders and down over the horse's back
    cloak = g.box(cx - 10, by + 6, rz - 10, cx + 10, ry + 21, rz - 3.5) & (np.abs(x - cx) <= 7.5 + (ry + 21 - y) * 0.12)
    cloak &= (z <= rz - 3.5 - (ry + 21 - y) * 0.35) & (z >= rz - 8.0 - (ry + 21 - y) * 0.42)
    rags(g, cloak, TEAM, TEAM_D, hem=by + 5, ragged=5)
    # the lance, couched under the +x arm, reaching past the horse's head, with a pennant of the owner's colour
    la, lb = (cx + 9.5, ry + 11, rz - 10), (cx + 9.5, ry + 16, rz + 46)
    g.put(g.rod(la, lb, 1.1), WOOD)
    g.put(g.rod((cx + 9.5, ry + 11.0, rz + 13), (cx + 9.5, ry + 13.4, rz + 17), 2.6, 1.4), RUST_D)   # the vamplate
    tip = (lb[0], lb[1] + (lb[1] - la[1]) / 56 * 7, lb[2] + 7)
    g.put(g.rod(lb, tip, 1.8, 0.2), RUST)
    pen = g.box(cx + 9, lb[1] - 4.6, lb[2] - 9, cx + 10, lb[1] - 0.6, lb[2] - 1) & (y <= lb[1] - 0.6 - (lb[2] - 1 - z) * 0.0)
    rags(g, pen & (y >= lb[1] - 4.6 + (lb[2] - z) * 0.35), TEAM, TEAM_D)
    g.write('grave_rider')
    return g


def gravecaller():
    g = Grid(52, 74, 32)
    cx, cz = 24, 15
    x, y, z = g.p
    # a long robe of the owner's colour, wide at the hem and torn there, a rope belt
    robe = (((x - cx) / (6.8 + (44 - y) * 0.16)) ** 2 + ((z - cz) / (5.2 + (44 - y) * 0.11)) ** 2 <= 1) & (y <= 46) & (y >= 0)
    rags(g, robe, TEAM, TEAM_D, hem=0.5, ragged=4)
    g.put(robe & (np.abs(y - 30) < 1.2), RAG)
    g.put(g.rod((cx + 2, 30, cz + 5.5), (cx + 3, 21, cz + 6.2), 0.9), RAG)
    # bone feet peeping out under it
    for sx in (-1, 1):
        g.put(g.ell(cx + sx * 4, 1.4, cz + 7.5, 2.0, 1.4, 3.0), BONE)
    # the chest: a mantle over the shoulders, ribs showing through a rent in the front
    g.put(g.ell(cx, 44, cz, 9.6, 6.0, 6.4) & (y >= 40), RAG)
    g.put(g.ell(cx, 44, cz, 9.6, 6.0, 6.4) & (y >= 40) & (hash01(np.floor(x / 2), 3, np.floor(z / 2)) < 0.4), RAG_D)
    rent = g.ell(cx, 37, cz + 5.4, 3.2, 5.0, 2.6)
    g.put(rent & (g.c > 0), SOCKET)
    for k in range(3):
        g.put(g.rod((cx - 2.8, 34.5 + k * 2.3, cz + 4.6), (cx + 2.8, 34.5 + k * 2.3, cz + 4.6), 0.75), BONE)
    # a deep hood of the owner's colour, the skull far back in its shadow, stooped forward
    head = (cx, 53.5, cz + 2.0)
    skull(g, head, 0.9)
    hood = g.ell(head[0], head[1] + 1.4, head[2] - 0.6, 7.4, 8.0, 8.2) & ~g.ell(head[0], head[1] + 0.8, head[2] + 1.2, 6.0, 6.6, 7.6)
    hood &= ~((z > head[2] + 3.2) & (y < head[1] + 2.6) & (np.abs(x - cx) < 4.6))
    hood |= g.rod((head[0], head[1] + 6.5, head[2] - 4), (head[0], head[1] + 2, head[2] - 11), 2.0, 0.8)   # the hood's point
    rags(g, hood, TEAM_D, TEAM)
    # sleeves of rag, bone hands: -x hangs clawing, +x holds the staff out to the side
    arms = [((cx - 9.5, 45, cz), (cx - 13.6, 36, cz + 2.5), (cx - 15.0, 29, cz + 6.0)),
            ((cx + 9.5, 45, cz), (cx + 13.6, 37, cz + 2.0), (cx + 16.0, 32.0, cz + 5.0))]
    for sh, el, wr in arms:
        g.put(g.rod(sh, el, 3.4, 3.0), TEAM_D)
        g.put(g.rod(el, wr, 3.0, 3.6), TEAM)
        d = np.array(wr) - np.array(el); d /= np.linalg.norm(d)
        hand(g, tuple(np.array(wr) + d * 2.4), 1.9)
    # the crooked staff of black wood, a hook at its top, a lantern of grave-light hung from it
    hx, hz = arms[1][2][0] + 1.5, arms[1][2][2] + 2.2
    g.put(g.rod((hx, 1, hz), (hx, 62, hz - 0.8), 1.6), WOOD_D)
    g.put(g.rod((hx, 62, hz - 0.8), (hx - 2.5, 67.5, hz + 1.5), 1.5), WOOD_D)
    g.put(g.rod((hx - 2.5, 67.5, hz + 1.5), (hx - 6.0, 66, hz + 3.5), 1.4), WOOD_D)
    g.put(g.rod((hx - 6.0, 66, hz + 3.5), (hx - 6.0, 61.0, hz + 3.5), 0.9), IRON)
    lc = (hx - 6.0, 58.0, hz + 3.5)
    g.put(g.box(lc[0] - 2.4, lc[1] - 3.4, lc[2] - 2.4, lc[0] + 2.4, lc[1] + 3.4, lc[2] + 2.4), IRON)
    g.put(g.box(lc[0] - 1.6, lc[1] - 2.6, lc[2] - 2.6, lc[0] + 1.6, lc[1] + 2.6, lc[2] + 2.6), GRAVE)
    g.put(g.box(lc[0] - 2.6, lc[1] - 2.6, lc[2] - 1.6, lc[0] + 2.6, lc[1] + 2.6, lc[2] + 1.6), GRAVE)
    # a skull hung at the belt
    skull(g, (cx - 6.0, 27.0, cz + 6.0), 0.38, jaw=False)
    g.write('gravecaller')
    return g


def lich():
    g = Grid(60, 84, 34)
    cx, cz = 28, 16
    x, y, z = g.p
    # a robe to the ground in black and the owner's colour, falling in panels
    robe = (((x - cx) / (7.6 + (46 - y) * 0.17)) ** 2 + ((z - cz) / (5.8 + (46 - y) * 0.12)) ** 2 <= 1) & (y <= 48)
    panel = (np.floor((np.arctan2(z - cz, x - cx) + math.pi) / (2 * math.pi) * 10) % 2 == 0)
    rags(g, robe & panel, TEAM, TEAM_D, hem=0.5, ragged=3)
    rags(g, robe & ~panel, RAG_D, RAG, hem=0.5, ragged=3)
    g.put(robe & (np.abs(y - 31) < 1.3), (150, 120, 60))   # a belt of tarnished gold
    g.put(g.ball((cx, 31, cz + 7.4), 1.8), SOUL)            # a soul gem at the clasp
    # the ribcage open under the mantle, the spine behind
    ribcage(g, cx, 36, 50, cz + 1.0, 7.0, 4.6)
    g.put(g.ell(cx, 43, cz + 1.0, 4.0, 6.0, 3.2) & (g.c == 0), RAG_D)
    # the high-collared mantle of the owner's colour, spiked shoulders of bone
    mantle = g.ell(cx, 50, cz, 13.0, 5.2, 8.0) & (y >= 47.5) & ~g.ell(cx, 50, cz + 2.0, 6.0, 6.0, 6.6)
    rags(g, mantle, TEAM, TEAM_D)
    collar = g.box(cx - 9.5, 50, cz - 7.5, cx + 9.5, 63, cz - 1.5) & ~g.ell(cx, 56, cz + 1, 7.4, 10, 6.5) & (np.abs(x - cx) <= 4 + (y - 50) * 0.55)
    g.put(collar, TEAM_D)
    for sx in (-1, 1):
        g.put(g.ell(cx + sx * 11, 51, cz, 4.6, 3.6, 5.0), BONE_D)
        for k in range(3):
            g.put(g.rod((cx + sx * (9 + k * 2.4), 52, cz - 1 + k), (cx + sx * (11 + k * 3.2), 58 + k * 0.5, cz - 2 + k), 1.2, 0.3), BONE)
    # the skull, its crown of iron set with soul gems
    head = (cx, 59.5, cz + 0.8)
    skull(g, head, 1.05)
    crown = g.ell(head[0], head[1] + 2.2, head[2], 6.4, 3.2, 6.8) & ~g.ell(head[0], head[1] + 2.2, head[2], 5.2, 6, 5.6) & (y >= head[1] + 1.6)
    g.put(crown, IRON)
    ang = np.arctan2(z - head[2], x - head[0])
    spikes = g.box(head[0] - 7, head[1] + 3, head[2] - 7, head[0] + 7, head[1] + 10, head[2] + 7)
    spikes &= g.ell(head[0], head[1] + 2.2, head[2], 6.6, 10, 7.0) & ~g.ell(head[0], head[1] + 2.2, head[2], 5.0, 10, 5.4)
    spikes &= (y - head[1] - 3) <= 6.5 * np.abs(np.cos(ang * 3.5)) ** 2
    g.put(spikes, IRON)
    for a in (math.pi / 2, math.pi / 2 - 0.9, math.pi / 2 + 0.9):
        g.put(g.ball((head[0] + math.cos(a) * 6.2, head[1] + 3.6, head[2] + math.sin(a) * 6.6), 1.3), SOUL_L if a == math.pi / 2 else SOUL)
    # bone arms in wide sleeves: -x raised holding the staff, +x out clawing, a soul-fire in the palm
    arms = [((cx - 11, 49, cz), (cx - 15.5, 41, cz + 2.0), (cx - 16.5, 36, cz + 7.5)),
            ((cx + 11, 49, cz), (cx + 15.5, 40, cz + 2.0), (cx + 18.5, 33.5, cz + 6.0))]
    for sh, el, wr in arms:
        g.put(g.rod(sh, el, 3.6, 3.4), TEAM_D)
        g.put(g.rod(el, (np.array(el) + (np.array(wr) - np.array(el)) * 0.6), 3.4, 4.6), RAG_D)
        limb(g, (np.array(el) + (np.array(wr) - np.array(el)) * 0.5), wr, 1.6)
        d = np.array(wr) - np.array(el); d /= np.linalg.norm(d)
        hand(g, tuple(np.array(wr) + d * 2.4), 2.1)
    palm = np.array(arms[1][2]) + np.array((1.5, 3.4, 1.5))
    g.put(g.ball(tuple(palm), 2.0), SOUL)
    g.put(g.ball(tuple(palm + (0, 0.6, 0)), 1.0), SOUL_L)
    # the great staff: black wood, a cage of bone ribs at the top round a soul crystal
    hx, hz = arms[0][2][0] - 0.8, arms[0][2][2] + 2.6
    g.put(g.rod((hx, 1, hz), (hx, 70, hz), 1.6), WOOD_D)
    cc = (hx, 76.0, hz)
    g.put(g.ell(cc[0], cc[1], cc[2], 2.4, 4.0, 2.4), SOUL)
    g.put(g.ell(cc[0], cc[1] + 0.5, cc[2], 1.2, 2.2, 1.2), SOUL_L)
    for k in range(4):
        a = k * math.pi / 2 + 0.4
        mid = (hx + math.cos(a) * 3.8, 76, hz + math.sin(a) * 3.8)
        g.put(g.rod((hx, 70.5, hz), mid, 0.8), BONE)
        g.put(g.rod(mid, (hx, 82, hz), 0.7), BONE_D)
    g.write('lich')
    return g


MAKERS = {'skeleton': skeleton, 'bone_archer': bone_archer, 'grave_rider': grave_rider, 'gravecaller': gravecaller, 'lich': lich}


def preview(path, grids):
    from PIL import Image
    tiles = []
    for gr in grids:
        c, pal = gr.c, [(0, 0, 0)] + gr.pal
        pal = np.array(pal, np.uint8)
        X, Y, Z = c.shape
        occ = c > 0
        # front: the voxel nearest +z in each (x, y); side: nearest -x in each (z, y)
        zi = Z - 1 - np.argmax(occ[:, :, ::-1], axis=2)
        front = np.where(occ.any(2)[..., None], pal[np.take_along_axis(c, zi[..., None], 2)[..., 0]], 40)
        xi = np.argmax(occ, axis=0)
        side = np.where(occ.any(0)[..., None], pal[np.take_along_axis(c, xi[None], 0)[0]], 40)
        for im in (front, side.transpose(1, 0, 2)):
            tiles.append(Image.fromarray(im.transpose(1, 0, 2)[::-1].astype(np.uint8)).resize((im.shape[0] * 4, im.shape[1] * 4), Image.NEAREST))
    W = sum(t.width + 8 for t in tiles); H = max(t.height for t in tiles)
    out = Image.new('RGB', (W, H), (40, 40, 40)); px = 0
    for t in tiles:
        out.paste(t, (px, H - t.height)); px += t.width + 8
    out.save(path)


if __name__ == '__main__':
    args = sys.argv[1:]
    prev = next((a.split('=', 1)[1] for a in args if a.startswith('--preview=')), None)
    names = [a for a in args if not a.startswith('--')] or list(MAKERS)
    grids = [MAKERS[n]() for n in names]
    if prev:
        preview(prev, grids)
