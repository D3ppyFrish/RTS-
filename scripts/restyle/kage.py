"""Clan Kage's restyled models (issue #303), kitbashed from Sawyer's Meshy models (see build.py).

Each ratfolk ninja is one of Sawyer's Settlers made a rat (`ratify`): the skin turned to grey-brown fur with a pale
muzzle, a pointed snout with a pink nose and whiskers grown out of the face, beady red eyes (lit in the game), two big
round ears with pink insides on top of the head, and a long bare pink tail from the small of the back to the ground.
Then dressed in dark ninja wrappings with a red sash. Run through build.py.
"""
import os
import sys
sys.dont_write_bytecode = True
import numpy as np
import kb
from orcs import face, mask, scaled, trim, Face, skin
from mounts import Painter

M = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models') + os.sep

FUR, FUR_D, FUR_L = (128, 115, 102), (92, 82, 74), (150, 138, 122)
MUZZLE, MUZZLE_D = (196, 184, 166), (164, 152, 136)
GREY, GREY_D, GREY_L = (172, 172, 178), (130, 130, 138), (206, 206, 210)   # the master ninja's old grey fur
PINK, PINK_D = (224, 152, 152), (186, 118, 120)
RAT_EYE = (242, 52, 40)           # lit in the game
NOSE = (120, 50, 60)
WHISKER = (200, 196, 188)
NINJA, NINJA_D, NINJA_L = (34, 34, 44), (22, 22, 30), (52, 52, 66)
SASH, SASH_D = (168, 28, 36), (118, 18, 26)
STEEL, STEEL_D = (186, 192, 206), (120, 126, 140)
GOLD = (226, 178, 52)
WOOD, WOOD_D = (120, 78, 40), (84, 52, 26)
LEATHER, LEATHER_D = (110, 72, 40), (80, 52, 30)
STRAW, STRAW_D = (204, 178, 104), (160, 136, 74)
ROPE = (168, 140, 92)
IRON = (96, 100, 110)
SHADOW, SHADOW_CORE = (150, 70, 230), (220, 170, 255)   # the shadow caster's flame, lit in the game
DEAD_WOOD = (78, 66, 60)

red = lambda h, s, v: (h < 0.03 or h > 0.95) and s > 0.55 and v > 0.4
orange = lambda h, s, v: 0.04 < h < 0.17 and s > 0.6 and v > 0.5
purple = lambda h, s, v: 0.72 < h < 0.88 and s > 0.5
sky = lambda h, s, v: 0.5 < h < 0.6 and s > 0.35 and v > 0.7
pale = lambda h, s, v: s < 0.2 and v > 0.78
grey_metal = lambda h, s, v: s < 0.2 and 0.3 < v < 0.8
cloth = lambda h, s, v: 0.03 < h < 0.17 and 0.15 < s < 0.75 and v > 0.3      # browns, tans and ochres of the clothes
hair_brown = lambda h, s, v: 0.03 < h < 0.12 and 0.3 < s < 0.8 and 0.12 < v < 0.55


def ratify(path, dress=None, fur=(FUR, FUR_D, FUR_L), sx=0.96, sy=0.96, sz=1.0, tail=True, ears=True, pre=None, masked=None):
    """One of Sawyer's people made a rat: fur for skin, a pointed snout with whiskers, red eyes, round ears, a tail."""
    FB, FD, FL = fur
    m = kb.Model(M + path)
    (x0, x1, y0, y1, cx, zf), pts = face(m)
    front = {}
    for (x, y, z) in pts:
        front[(x, y)] = max(front.get((x, y), -1), z)
    eyes = []                                       # the dark voxels Meshy paints on the face front
    for x in range(x0, x1 + 1):
        for y in range(y0 + 2, y1 + 1):
            zs = np.nonzero(m.c[x, y, :])[0]
            if not len(zs) or zs.max() < zf - 2: continue
            z = zs.max()
            if max(m.pal[m.c[x, y, z] - 1]) < 102: eyes.append((x, y, z))
    if eyes:
        ey = max(set(e[1] for e in eyes), key=lambda yy: sum(1 for e in eyes if e[1] == yy))
    else:
        ey = y0 + (y1 - y0) * 3 // 5
    if pre: pre(m)                                  # weapons cut, clothes dyed: after the eyes are found
    head = (x0 - 1, y0 - 3, zf - 12, x1 + 1, ey + 1, zf + 1)
    m.recolour(hair_brown, FD, box=head, keep_value=False)                  # beard and hair on the face: fur
    m.recolour(lambda h, s, v: s < 0.15 and v > 0.7, FL, box=head, keep_value=False)
    m.recolour(skin, FB)
    dz = 22 if tail else 2
    m.grow(nx0=4, nx1=4, ny1=8, nz0=dz, nz1=8)
    x0, x1, cx, zf = x0 + 4, x1 + 4, cx + 4, zf + dz
    front = {(x + 4, y): z + dz for (x, y), z in front.items()}
    P = Painter(m, seed=31)
    # the face front: fur above the eyes, the pale muzzle below
    for (x, y), z in front.items():
        m.c[x, y, z] = m.colour(P.tone(x, y, z, FB, FD, FL) if y > ey else P.tone(x, y, z, MUZZLE, MUZZLE_D))
    # the snout: a wedge from the eyes down to the chin, tapering forward to a pink nose
    L = 6
    for i in range(L):
        z = zf + 1 + i
        hw = 2 if i < 2 else 1 if i < 5 else 0
        top = ey - 1 - i // 2
        bot = y0 + 1 + i // 2
        for x in range(cx - hw, cx + hw + 1):
            for y in range(bot, top + 1):
                P.put(x, y, z, FB if y >= top - (0 if i < 3 else 1) else MUZZLE, FD if y >= top else MUZZLE_D)
        if i == L - 1:
            for y in range(bot, top + 1):
                m.c[cx, y, z] = m.colour(PINK)
    nose_y = ey - 1 - (L - 1) // 2
    m.c[cx, nose_y, zf + L + 1] = m.colour(PINK_D)
    m.c[cx, nose_y - 1, zf + L] = m.colour(NOSE)
    m.c[cx, y0 + 1, zf + 2] = m.colour(WHISKER)
    if masked:
        # a cloth mask over the snout and jaw, up to just under the nose
        xs, ys, zs = np.indices(m.shape)
        sel = (m.c > 0) & (ys >= y0 - 1) & (ys <= nose_y - 2) & (abs(xs - cx) <= (x1 - x0) // 2 + 1) & (zs >= zf - 6)
        P.paint(sel, masked, tuple(int(v * 0.75) for v in masked))
    # whiskers: thin pale lines fanning out sideways from the snout
    wz = zf + 4
    for sd in (-1, 1):
        for k, dy in enumerate((2, -1)):
            for t in range(1, 5):
                x = cx + sd * (1 + t)
                y = nose_y + (dy * t) // 3
                if 0 <= x < m.shape[0] and not m.c[x, y, wz - t // 3]:
                    m.c[x, y, wz - t // 3] = m.colour(WHISKER)
    # beady red eyes (lit), where Meshy painted the eyes (else either side of the snout's root), the face's other
    # dark voxels furred over
    for (x, y, z) in eyes:
        if y != ey: m.c[x + 4, y, z + dz] = m.colour(P.tone(x, y, z, FB, FD))
    spots = [(x + 4, z + dz) for (x, y, z) in eyes if y == ey] or [(cx + sd * 2, front.get((cx + sd * 2, ey), zf)) for sd in (-1, 1)]
    for (x, z) in spots:
        m.c[x, ey, z] = m.colour(RAT_EYE)
        P.put(x, ey + 1, z + 1, FD)
    # two big round ears on top of the head, standing up and a little out, pink inside
    if ears:
        zs = [z for (x, y), z in front.items() if y >= ey]
        zc = zf - 4
        for sd in (-1, 1):
            ex, eyc = cx + sd * ((x1 - x0) // 2 + 1), y1 + 4
            for x in range(ex - 4, ex + 5):
                for y in range(eyc - 4, eyc + 5):
                    d = ((x - ex) ** 2 + (y - eyc) ** 2) ** 0.5
                    if d > 4.8: continue
                    for z in (zc - 1, zc):
                        if not (0 <= x < m.shape[0]): continue
                        if m.c[x, y, z] and y <= y1: continue
                        inner = z == zc and d < 3.3
                        P.put(x, y, z, PINK if inner else FB, PINK_D if inner else FD)
    if tail:
        # a long bare tail from the small of the back, down to the ground and trailing behind, its tip curled up
        yb = y0 * 9 // 20
        zs = np.nonzero(m.c[cx, yb, :])[0]
        zb = zs.min() if len(zs) else zf - 12
        a, b, c, d = (cx, yb, zb + 2), (cx, yb - 8, zb - 6), (cx, 1.5, zb - 14), (cx, 1.5, zb - 21)
        P.limb(a, b, 1.9, 1.6, PINK, PINK_D)
        P.limb(b, c, 1.6, 1.2, PINK, PINK_D)
        P.limb(c, d, 1.2, 0.9, PINK, PINK_D)
        P.limb(d, (cx, 5, zb - 24), 0.9, 0.6, PINK, PINK_D)
    if dress:
        dress(m, Face(x0, x1, y0, y1, cx, zf, ey))
    scaled(m, sx, sy, sz)
    return trim(m)


# ---- the units --------------------------------------------------------------------------------------------

def kage_worker():
    """Sawyer's worker as a ratfolk farmhand: a straw hat, dark-dyed clothes and a basket for a sack."""
    def dress(m, f):
        m.recolour(lambda h, s, v: 0.07 < h < 0.13 and 0.3 < s < 0.55 and v > 0.8, STRAW, box=(0, f.y0, 0, 99, 99, 99))
    return ratify('worker.vox.gz', dress)



def _cut(m, x0, x1, keep_y=None):
    """Take away a carried weapon: every voxel in the columns x0..x1 but the hand (skin) and, if given, the rows
    keep_y (y0, y1) of the body. Returns the hand's middle (x, y, z), or None."""
    sk = mask(m, skin)
    sk[:, :6] = False                                  # skin-coloured bits of a weapon's foot are not a hand
    hand = np.argwhere(sk[x0:x1 + 1]) + (x0, 0, 0)
    sel = np.zeros(m.shape, bool); sel[x0:x1 + 1] = True
    if keep_y: sel[:, keep_y[0]:keep_y[1] + 1] = False
    m.c[sel & ~sk] = 0
    return tuple(int(v) for v in hand.mean(axis=0).round()) if len(hand) else None


def _left_hand(m):
    """The middle of the skin furthest out on the left side (+x) below the chest."""
    sk = mask(m, skin)
    sk[:, int(m.shape[1] * 0.55):] = False
    a = np.argwhere(sk)
    a = a[a[:, 0] >= a[:, 0].max() - 3]
    return tuple(int(v) for v in a.mean(axis=0).round())


def _shift(p, dz):
    return None if p is None else (p[0] + 4, p[1], p[2] + dz)


def _star(m, x, y, z, col=STEEL, dark=STEEL_D, plane='z'):
    """A four-pointed throwing star, 5 across, in the x-y plane (facing +z) or the y-z plane (plane='x')."""
    for d in range(-2, 3):
        for (a, b) in ((d, 0), (0, d)):
            c = dark if (a, b) == (0, 0) else col
            if plane == 'z': m.box(x + a, y + b, z, x + a, y + b, z, c)
            else: m.box(x, y + b, z + a, x, y + b, z + a, c)


def _wraps(m, below=None):
    """Dark ninja wrappings, before the model is made a rat: every colour but the skin made dark cloth by its
    brightness (below: only rows under this one)."""
    sk = mask(m, skin)
    for k in np.unique(m.c):
        if not k: continue
        r, g, b = m.pal[k - 1]
        tone = (r + g + b) / 3
        new = NINJA_L if tone > 150 else NINJA if tone > 80 else NINJA_D
        sel = (m.c == k) & ~sk
        if below is not None: sel[:, below:] = False
        m.c[sel] = m.colour(new)
    return m


def _sash(m, y, f, col=SASH, dark=SASH_D, h=2):
    P = Painter(m, seed=41)
    xs, ys, zs = np.indices(m.shape)
    ring = (m.c > 0) & (ys >= y) & (ys < y + h) & (abs(xs - f.cx) < 12)
    shell = ring & ~(np.roll(m.c > 0, 1, axis=2) & np.roll(m.c > 0, -1, axis=2) & np.roll(m.c > 0, 1, axis=0) & np.roll(m.c > 0, -1, axis=0))
    P.paint(shell, col, dark)
    # the knot's tails hanging at the left hip
    zfr = kb.front_z(m, y, f.cx - 6, f.cx - 4)
    if zfr is not None:
        m.box(f.cx - 6, y - 6, zfr + 1, f.cx - 5, y - 1, zfr + 1, dark)


def kage_sapper():
    """Sawyer's sapper as a ratfolk tunneller: soot-dark clothes, a leather dust mask over the snout, the pick kept."""
    def dress(m, f):
        m.recolour(lambda h, s, v: 0.03 < h < 0.17 and 0.15 < s < 0.7 and v > 0.3, NINJA_L, box=(0, 0, 0, 99, f.y0 - 2, 99))
        _sash(m, f.y0 - 22, f, LEATHER, LEATHER_D)
    return ratify('sapper.vox.gz', dress, masked=LEATHER)


def kunoichi():
    """Sawyer's militia as a ratfolk assassin: the pitchfork gone, dark wrappings and hood, a cloth mask over the
    snout, a red sash, and a short blade in each hand."""
    hands = {}
    def pre(m):
        hands['r'] = _cut(m, 0, 7)
        hands['l'] = _left_hand(m)
        _wraps(m)
    def dress(m, f):
        _sash(m, 24, f)
        X, Y, Z = m.shape
        hr, hl = _shift(hands['r'], 22), _shift(hands['l'], 22)
        x, y, z = hr                                                         # the right hand's blade, up
        m.box(x, y - 1, z, x, y + 2, z, LEATHER_D)
        m.box(x - 1, y + 3, z - 1, x + 1, y + 3, z + 1, GOLD)
        m.box(x, y + 4, z, x, y + 11, z + 1, STEEL, shade=0.04)
        m.box(x, y + 12, z + 1, x, y + 12, z + 1, STEEL_D)
        x, y, z = hl[0] + 2, hl[1], hl[2] + 2                                # the left's, held reversed, down
        m.box(x, y - 1, z, x, y + 2, z, LEATHER_D)
        m.box(x, y - 2, z - 1, x + 1, y - 2, z + 1, GOLD)
        for i in range(9):
            m.box(x, y - 3 - i, z + i // 3, x + 1, y - 3 - i, z + i // 3, STEEL if i < 8 else STEEL_D)
    return ratify('militia.vox.gz', dress, pre=pre, masked=NINJA_D)


def shinobi():
    """Sawyer's pathfinder as a ratfolk scout: the spear gone, a dark hooded cloak, a short sword across the back
    and a grappling hook coiled at the hip."""
    def pre(m):
        _cut(m, 0, 5, keep_y=None)
        _wraps(m)
    def dress(m, f):
        _sash(m, 20, f)
        zb = kb.back_z(m, 36, f.cx - 6, f.cx + 6)
        if zb is not None:
            for i in range(22):                                              # a sword slung across the back
                x, y = f.cx - 9 + i, 22 + i
                m.box(x, y, zb - 1, x, y, zb - 1, NINJA_D if i < 18 else LEATHER_D)
            m.box(f.cx + 8, 39, zb - 2, f.cx + 10, 41, zb - 1, GOLD)
            m.box(f.cx + 10, 42, zb - 1, f.cx + 13, 45, zb - 1, LEATHER_D)
        # a coil of rope and an iron hook at the right hip
        zf = kb.front_z(m, 18, f.cx - 8, f.cx - 4) or f.zf
        for x in range(f.cx - 10, f.cx - 4):
            for y in range(12, 19):
                if abs(((x - f.cx + 7) ** 2 + (y - 15) ** 2) ** 0.5 - 2.6) < 0.8: m.box(x, y, zf - 1, x, y, zf, ROPE)
        m.box(f.cx - 8, 8, zf, f.cx - 7, 11, zf, IRON).box(f.cx - 9, 8, zf, f.cx - 6, 8, zf, IRON)
    return ratify('pathfinder.vox.gz', dress, pre=pre, masked=NINJA)


def shuriken_thrower():
    """Sawyer's archer as a ratfolk skirmisher: the bow gone, dark wrappings, a bandolier of throwing stars across
    the chest and one ready in the hand."""
    hands = {}
    def pre(m):
        hands['r'] = _cut(m, 0, 6)
        _wraps(m)
    def dress(m, f):
        _sash(m, 22, f)
        # the bandolier: a leather strap from the left shoulder to the right hip, steel stars along it
        for i in range(0, 20):
            x, y = f.cx + 7 - (i * 14) // 20, f.y0 - 3 - i
            zf = kb.front_z(m, y, x, x)
            if zf is None: continue
            m.box(x, y, zf + 1, x + 1, y, zf + 1, LEATHER_D)
            if i % 6 == 3: _star(m, x, y, zf + 2)
        h = _shift(hands['r'], 22)
        if h: _star(m, h[0] - 1, h[1] + 3, h[2] + 1, plane='x')
    return ratify('archer.vox.gz', dress, pre=pre, masked=NINJA)


def shadow_caster():
    """Sawyer's mage as an old ratfolk sorcerer: the robe and hat dyed near black with a violet sheen, the beard
    a pale grey ruff, and the crystal a violet shadow flame (lit in the game)."""
    def dress(m, f):
        m.recolour(purple, (48, 36, 66))
        m.recolour(sky, SHADOW, keep_value=False)
        m.recolour(lambda h, s, v: 0.45 < h < 0.62 and s > 0.1 and v > 0.85, SHADOW_CORE, keep_value=False)
        m.recolour(lambda h, s, v: 0.05 < h < 0.14 and s > 0.3, DEAD_WOOD)                  # the staff, dead wood
    return ratify('mage.vox.gz', dress, fur=(GREY, GREY_D, GREY_L))


def master_ninja():
    """The master ninja (a hero): Sawyer's militia as an old grey rat in black with a red cape and a long sword with
    a gold guard held up in the right hand, a white beard under the snout."""
    hands = {}
    def pre(m):
        hands['r'] = _cut(m, 0, 7)
        _wraps(m)
    def dress(m, f):
        _sash(m, 24, f, GOLD, (168, 120, 30))
        kb.cape(m, f.y0 - 2, 6, f.cx - 9, f.cx + 9, SASH, SASH_D, hem=GOLD, flare=4)
        # a white beard under the snout
        for i in range(5):
            m.box(f.cx - 1 + (i > 2), f.y0 - 1 - i, f.zf + 2 - i // 2, f.cx + 1 - (i > 2), f.y0 - 1 - i, f.zf + 3 - i // 2, WHISKER)
        x, y, z = _shift(hands['r'], 22)
        m.box(x, y - 2, z, x, y + 3, z, NINJA_D)                             # the long grip, bound
        m.box(x - 1, y + 4, z - 1, x + 1, y + 4, z + 1, GOLD)
        m.box(x, y + 5, z, x, y + 24, z + 1, STEEL, shade=0.04)              # the long blade
        m.box(x, y + 25, z + 1, x, y + 26, z + 1, STEEL_D)
    return ratify('militia.vox.gz', dress, pre=pre, fur=(GREY, GREY_D, GREY_L))


KAGE = {'kage_worker': kage_worker, 'kage_sapper': kage_sapper, 'kunoichi': kunoichi, 'shinobi': shinobi,
        'shuriken_thrower': shuriken_thrower, 'shadow_caster': shadow_caster, 'master_ninja': master_ninja}
ALL = KAGE

if __name__ == '__main__':
    import sys
    names = sys.argv[1:] or list(ALL)
    kb.sheet([(n, ALL[n]()) for n in names], '/tmp/mz/kage.png', sides=('front', 'left', 'back'), scale=int(os.environ.get('S', 4)))
