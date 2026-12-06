"""The Reptilians' restyled models (issue #303), kitbashed from Sawyer's Meshy models (see build.py).

Each lizardfolk is one of Sawyer's Settlers made a lizard (`lizardify`): the skin turned to teal-green scales with a
pale yellow throat, a long snout with a lipless jaw, nostrils and teeth grown out of the face, amber eyes set to the
sides of the head under a heavy brow, a crest of spines down the back of the head and neck, and a long tail from the
small of the back to the ground. Then dressed in hide, bone, reed and obsidian. The raptor rider's swamp raptor is
sculpted voxel by voxel at the Meshy models' scale with mounts.py's Painter, the restyled scale guard astride it. Run
through build.py.
"""
import os
import numpy as np
import kb
from orcs import face, mask, scaled, trim, Face, skin
from mounts import blank, Painter

M = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models') + os.sep

SCALE, SCALE_D, SCALE_L = (72, 132, 96), (46, 96, 68), (110, 164, 112)
BELLY, BELLY_D = (206, 196, 128), (168, 156, 96)
CREST, CREST_D = (196, 92, 40), (146, 60, 28)
LIZARD_EYE = (255, 200, 40)       # lit in the game
SLIT = (30, 24, 18)
TEETH = (240, 232, 210)
BONE, BONE_D = (226, 214, 184), (184, 168, 132)
HIDE, HIDE_D = (122, 98, 64), (90, 70, 46)
REED, REED_D = (150, 150, 82), (112, 110, 58)
LEATHER, LEATHER_D = (110, 72, 40), (80, 52, 30)
OBSIDIAN = (38, 30, 48)
WOOD, WOOD_D = (120, 78, 40), (84, 52, 26)
TOXIC = (150, 255, 70)            # the blowpipe's venom dart
BOG_LIGHT = (190, 255, 120)       # the shaman's bog light, lit in the game
BOG_CORE = (240, 255, 200)
MUD = (92, 78, 52)

red = lambda h, s, v: (h < 0.03 or h > 0.95) and s > 0.55 and v > 0.4
orange = lambda h, s, v: 0.04 < h < 0.17 and s > 0.6 and v > 0.5
purple = lambda h, s, v: 0.72 < h < 0.88 and s > 0.5
sky = lambda h, s, v: 0.5 < h < 0.6 and s > 0.35 and v > 0.7
pale = lambda h, s, v: s < 0.2 and v > 0.78
tunic_brown = lambda h, s, v: 0.05 < h < 0.12 and 0.2 < s < 0.6 and v > 0.45
hair_brown = lambda h, s, v: 0.03 < h < 0.12 and 0.3 < s < 0.8 and 0.12 < v < 0.55


def lizardify(path, dress=None, sx=1.04, sy=1.04, sz=1.0, tail=True):
    """One of Sawyer's people made a lizard: scales for skin, a snout, eyes on the sides, a crest and a tail."""
    m = kb.Model(M + path)
    (x0, x1, y0, y1, cx, zf), pts = face(m)
    front = {}
    for (x, y, z) in pts:
        front[(x, y)] = max(front.get((x, y), -1), z)
    # the eyes' row: the dark voxels Meshy paints on the face front, else three fifths up
    eyes = []
    for (x, y), z in front.items():
        r, g, b = m.pal[m.c[x, y, z] - 1]
        if max(r, g, b) < 102 and y > y0 + 1: eyes.append((x, y, z))
    if eyes:
        ey = max(set(e[1] for e in eyes), key=lambda yy: sum(1 for e in eyes if e[1] == yy))
    else:
        ey = y0 + (y1 - y0) * 3 // 5
    # hair and beard on the face go (a lizard is bare): the brown and white hair on the face's box turns to scale
    head = (x0 - 1, y0 - 3, zf - 12, x1 + 1, ey + 1, zf + 1)
    m.recolour(hair_brown, SCALE_D, box=head, keep_value=False)
    m.recolour(skin, SCALE)
    m.grow(nx0=2, nx1=2, ny1=6, nz0=26 if tail else 4, nz1=8)
    dz = 26 if tail else 4
    x0, x1, cx, zf = x0 + 2, x1 + 2, cx + 2, zf + dz
    front = {(x + 2, y): z + dz for (x, y), z in front.items()}
    P = Painter(m, seed=17)
    # the face front: scale, the throat and chin pale
    for (x, y), z in front.items():
        m.c[x, y, z] = m.colour(P.tone(x, y, z, SCALE, SCALE_D, SCALE_L) if y > y0 + 1 else P.tone(x, y, z, BELLY, BELLY_D))
    # the snout: an upper jaw from just under the eyes, a lower jaw below a dark mouth line, tapering forward
    L = 8
    for i in range(L):
        z = zf + 1 + i
        hw = 2 if i < 5 else 1
        top = ey if i < 2 else (ey - 1 if i < 5 else ey - 2)
        for x in range(cx - hw, cx + hw + 1):
            for y in range(y0 + 2, top + 1):
                P.put(x, y, z, SCALE, SCALE_D, SCALE_L)
            if i < L - 1:
                P.put(x, y0, z, BELLY, BELLY_D)                       # the lower jaw, pale beneath
                if i < L - 3 and abs(x - cx) < hw + (1 if i < 3 else 0): P.put(x, y0 - 1, z, BELLY, BELLY_D)
                m.c[x, y0 + 1, z] = m.colour(SLIT)                    # the mouth line
    for sd in (-1, 1):
        for z in (zf + 2, zf + 4, zf + 6):
            m.c[cx + sd * (2 if z < zf + 6 else 1), y0 + 1, z] = m.colour(TEETH)   # teeth along the jaw
        m.c[cx + sd, ey - 2, zf + L] = m.colour(SLIT)                  # nostrils on the snout's tip
    # eyes to the sides of the head, amber with a heavy scaled brow over them
    for sd in (-1, 1):
        ex = cx + sd * ((x1 - x0) // 2)
        z = front.get((ex, ey), zf)
        m.c[ex, ey, z] = m.colour(LIZARD_EYE)
        m.c[ex - sd, ey, z] = m.colour(LIZARD_EYE)
        m.c[ex, ey, z + 1] = 0
        for x in (ex - sd, ex, ex + sd):
            P.put(x, ey + 1, z + 1, SCALE_D)
    # a crest of spines down the back of the head and neck, standing out backwards
    zb = kb.back_z(m, ey, x0, x1)
    if zb is not None:
        for i, y in enumerate(range(y1 + 2, y0 - 8, -1)):
            zs = np.nonzero(m.c[cx, y, :])[0]
            if not len(zs): continue
            zb = zs.min()
            n = 3 if i % 3 == 0 else 2
            for k in range(1, n + 1):
                P.put(cx, y, zb - k, CREST if k < n else CREST_D, CREST_D)
    if tail:
        # a long thick tail from the small of the back, sweeping down behind to the ground, a dark ridge on top
        yb = y0 * 11 // 20
        zs = np.nonzero(m.c[cx, yb, :])[0]
        zb = zs.min() if len(zs) else zf - 12
        a, b, c = (cx, yb, zb + 3), (cx, yb - 9, zb - 9), (cx, 2, zb - 22)
        P.limb(a, b, 4.4, 3.4, SCALE, SCALE_D, SCALE_L)
        P.limb(b, c, 3.4, 1.0, SCALE, SCALE_D, SCALE_L)
        xs, ys, zs = np.indices(m.shape)
        tl = (m.c > 0) & (zs < zb) & (ys < yb + 4)
        # pale underside, a dark ridge along the top
        under = tl & (np.roll(m.c, 1, axis=1) == 0) & (ys > 0)
        ridge = tl & (np.roll(m.c, -1, axis=1) == 0) & (abs(xs - cx) < 1)
        P.paint(tl & (abs(xs - cx) <= 2) & (np.roll(m.c, -1, axis=1) == 0), SCALE_D)
        P.paint(ridge & ((zs % 3) == 0), CREST_D)
    if dress:
        dress(m, Face(x0, x1, y0, y1, cx, zf, ey))
    scaled(m, sx, sy, sz)
    return trim(m)


# ---- the units --------------------------------------------------------------------------------------------

def lizard_worker():
    """Sawyer's worker as a lizard fisher: a reed hat, a hide smock and a reed basket for a sack."""
    def dress(m, f):
        m.recolour(lambda h, s, v: 0.07 < h < 0.13 and 0.3 < s < 0.55 and v > 0.8, REED, box=(0, f.y0, 0, 99, 99, 99))
        m.recolour(lambda h, s, v: 0.05 < h < 0.13 and 0.25 < s < 0.6 and v > 0.45, HIDE, box=(0, 0, 0, 99, f.y0 - 1, 99))
        m.recolour(lambda h, s, v: s < 0.3 and v > 0.85, REED)
    return lizardify('worker.vox.gz', dress)


def lizard_sapper():
    def dress(m, f):
        m.recolour(tunic_brown, HIDE_D, box=(0, 0, 0, 99, f.y0, 99))
        kb.ring(m, f.y1 + 1, f.y1 + 1, BONE, ref_y=f.y1 + 1)
    return lizardify('sapper.vox.gz', dress)


def scale_guard(raptor=False, tail=True):
    """Sawyer's spearman as a lizard warrior: hide tunic and shield rimmed with bone, bone pauldrons, and the spear
    cut down to a club set with obsidian teeth. For the raptor rider (raptor=True) he keeps a long bone-headed spear."""
    def dress(m, f):
        m.recolour(red, HIDE)                                                     # tunic and shield, hide
        X, Y, Z = m.shape
        wood = mask(m, lambda h, s, v: 0.05 < h < 0.14 and s > 0.35 and 0.3 < v < 0.8)
        xs = np.nonzero(wood[:f.x0 - 2, :, :].any(axis=(1, 2)))[0]
        sx0, sx1 = xs.min(), xs.max()
        ys = np.nonzero(wood[sx0:sx1 + 1].any(axis=(0, 2)))[0]
        if raptor:
            # the steel spearhead turns bone
            m.recolour(lambda h, s, v: s < 0.25 and v > 0.45, BONE, box=(sx0 - 1, ys.max() - 2, 0, sx1 + 1, 99, 99))
        else:
            sc = mask(m, lambda h, s, v: 0.3 < h < 0.45 and s > 0.25)
            sc[:sx0 - 2] = False; sc[sx1 + 3:] = False; sc[:, :12] = False; sc[:, 40:] = False
            hp = np.argwhere(sc)
            hand, zc = (int(hp[:, 1].mean()), int(hp[:, 2].mean())) if len(hp) else (28, f.zf - 4)
            keep = np.zeros(m.shape, bool); keep[sx0 - 2:sx1 + 3, hand - 3:hand + 4] = True
            gone = np.zeros(m.shape, bool); gone[sx0:sx1 + 1] = True
            m.c[gone & ~keep & ~sc] = 0
            xc = (sx0 + sx1) // 2
            m.box(xc, hand + 3, zc, xc, hand + 8, zc, WOOD, shade=0.06)                     # the haft
            m.box(xc - 1, hand + 9, zc - 1, xc + 1, hand + 19, zc + 1, WOOD_D, shade=0.06)   # the head of the club
            for y in range(hand + 10, hand + 19, 2):                                         # obsidian teeth down its edges
                m.box(xc, y, zc + 2, xc, y, zc + 2, OBSIDIAN).box(xc, y + 1, zc - 2, xc, y + 1, zc - 2, OBSIDIAN)
                m.box(xc - 2, y, zc, xc - 2, y, zc, OBSIDIAN).box(xc + 2, y + 1, zc, xc + 2, y + 1, zc, OBSIDIAN)
            m.box(xc, hand - 5, zc, xc, hand - 4, zc, WOOD_D)                                # the haft's butt below the fist
        # bone shoulder plates
        sh = f.y0 - 3
        occ = np.nonzero(m.c[f.cx - 10:f.cx + 11, sh, :].any(axis=1))[0] + f.cx - 10
        zs = np.nonzero(m.c[f.cx, sh, :])[0]
        if len(occ) and len(zs):
            zm = (zs.min() + zs.max()) // 2
            for xe in (occ.min() + 2, occ.max() - 2):
                m.ball(xe, sh + 1, zm, 3.2, BONE, shade=0.06, sy=0.6)
                m.ball(xe, sh + 2, zm, 1.2, BONE_D)
        # a bone rim round the shield: the hide (was red) voxels beside empty space at the shield's edge
    return lizardify('spearman.vox.gz', dress, tail=tail)


def blowpiper():
    """Sawyer's archer as a lizard hunter: the bow gone for a reed blowpipe as tall as he is, a venom-green dart in
    its mouth, a reed-woven jerkin and a pouch of darts at the hip."""
    def dress(m, f):
        X, Y, Z = m.shape
        sc = mask(m, lambda h, s, v: 0.3 < h < 0.45 and s > 0.25)                   # the scaled hand stays
        bow = np.zeros(m.shape, bool); bow[:7] = True
        m.c[bow & ~sc] = 0
        hand = np.argwhere(sc[:8])
        hx, hy, hz = (hand.mean(axis=0).round().astype(int) if len(hand) else (5, 31, 20))
        P = Painter(m, seed=23)
        P.limb((hx - 1, 4, hz), (hx - 1, Y - 4, hz), 1.1, 0.9, REED, REED_D)        # the blowpipe
        for y in (14, 30, 46):
            m.box(hx - 2, y, hz - 1, hx, y, hz + 1, LEATHER_D)                     # bindings
        m.box(hx - 1, Y - 4, hz, hx - 1, Y - 2, hz, TOXIC)                          # the dart in its mouth
        m.recolour(orange, REED, box=(7, 0, 0, 99, f.y0 - 1, 99))                   # a reed-woven jerkin
        m.recolour(lambda h, s, v: 0.04 < h < 0.11 and 0.3 < s < 0.7 and v > 0.3, HIDE, box=(0, f.y1 - 1, 0, 99, 99, 99))
        # a pouch of darts at the right hip, feathered green
        zf = kb.front_z(m, 20, f.cx + 2, f.cx + 6)
        if zf is not None:
            m.box(f.cx + 3, 17, zf + 1, f.cx + 6, 21, zf + 2, LEATHER, shade=0.06)
            m.box(f.cx + 4, 22, zf + 1, f.cx + 5, 23, zf + 2, TOXIC)
    return lizardify('archer.vox.gz', dress)


def marsh_shaman():
    """Sawyer's mage as a marsh shaman: a long robe of reeds and mud-dyed hide, a hood of hide, a necklace of frog
    skulls, and the staff's crystal become a bog light (lit in the game)."""
    def dress(m, f):
        m.recolour(purple, REED_D, box=(0, 0, 0, 99, f.y0 - 1, 99))                 # a long reed robe
        m.recolour(purple, HIDE_D, box=(0, f.y0, 0, 99, 99, 99))                    # a hide hood
        m.recolour(pale, REED, box=(f.x0 - 3, f.y0 - 34, 0, f.x1 + 3, f.y0 - 1, 99))  # the beard: a reed mantle
        m.recolour(sky, BOG_LIGHT, keep_value=False)
        m.recolour(lambda h, s, v: 0.45 < h < 0.62 and s > 0.1 and v > 0.85, BOG_CORE, keep_value=False)
        # frog skulls strung round the neck
        y = f.y0 - 2
        for x in range(f.cx - 4, f.cx + 5, 2):
            zs = np.nonzero(m.c[x, y, :])[0]
            if len(zs): m.box(x, y, zs.max() + 1, x, y - (1 if x % 4 else 0), zs.max() + 1, BONE)
        # reeds and a hanging tuft of moss off the hood's point
        top = max(yy for yy in range(m.shape[1]) if m.c[f.x0:f.x1 + 1, yy, :].any())
        zs = np.nonzero(m.c[f.cx, top - 1, :])[0]
        if len(zs):
            for i, dx in enumerate((-2, 0, 2)):
                m.box(f.cx + dx, top, zs.min() + i, f.cx + dx, top + 3 + i, zs.min() + i, REED)
    return lizardify('mage.vox.gz', dress)


RAPTOR, RAPTOR_D, RAPTOR_L = (98, 116, 58), (66, 80, 38), (132, 146, 76)
STRIPE = (64, 52, 34)
RIDER_HIP = 14          # the scale guard's tunic ends about here: below are his legs


def raptor_rider():
    """A swamp raptor at the Meshy models' scale: long hind legs with heavy thighs and a sickle claw, a body held
    level, a long stiff tail, a long jaw full of teeth and a crest of red quills; striped olive hide, a pale belly.
    The Reptilians' scale guard sits astride it on a hide saddle, a bone-headed spear held upright. Faces +z."""
    X, Y, Z = 60, 112, 132
    m = blank(X, Y, Z)
    P = Painter(m, 53)
    cx, z0 = X // 2, 66
    # body, chest, neck and head
    P.ellipsoid((cx, 34, z0), (9, 9, 17), RAPTOR, RAPTOR_D, RAPTOR_L)
    P.ellipsoid((cx, 36, z0 + 12), (8, 9.5, 9), RAPTOR, RAPTOR_D, RAPTOR_L)
    P.limb((cx, 40, z0 + 16), (cx, 54, z0 + 26), 6, 4.6, RAPTOR, RAPTOR_D, RAPTOR_L)
    P.ellipsoid((cx, 57, z0 + 29), (5.2, 5, 6.5), RAPTOR, RAPTOR_D, RAPTOR_L)
    P.limb((cx, 57, z0 + 32), (cx, 55, z0 + 45), 4.2, 2.6, RAPTOR, RAPTOR_D, RAPTOR_L)          # the long snout
    P.limb((cx, 52, z0 + 30), (cx, 51.5, z0 + 42), 3.2, 2.0, BELLY, BELLY_D)                    # the lower jaw
    xs, ys, zs = np.indices(m.shape)
    head = (m.c > 0) & (zs > z0 + 30)
    P.paint(head & (ys == 53), SLIT)                                                             # the mouth
    for z in range(z0 + 33, z0 + 44, 2):                                                         # teeth along it
        for sd in (-1, 1):
            xe = [x for x in range(X) if m.c[x, 53, z]]
            if xe: P.put(xe[0] if sd < 0 else xe[-1], 52 + (z % 4 == 1), z, TEETH)
    for sd in (-1, 1):                                                                           # nostrils
        zt = max(z for z in range(Z) if m.c[cx + sd, 56, z])
        m.c[cx + sd, 56, zt] = m.colour(SLIT)
    # eyes on the sides of the head, amber (lit in the game), a heavy brow over each
    for sd in (-1, 1):
        for z in (z0 + 30, z0 + 31):
            xe = max(x for x in range(X) if m.c[x, 58, z]) if sd > 0 else min(x for x in range(X) if m.c[x, 58, z])
            m.c[xe, 58, z] = m.colour(LIZARD_EYE)
            P.put(xe + sd, 59, z, RAPTOR_D)
    # hind legs: heavy thighs, long shanks, feet with three toes and a raised sickle claw
    for sd in (-1, 1):
        x = cx + sd * 8
        P.ellipsoid((x, 30, z0 - 3), (4.2, 8.5, 7.5), RAPTOR, RAPTOR_D, RAPTOR_L)
        P.limb((x, 25, z0 - 5), (x + sd, 10, z0 - 12), 3.8, 2.6, RAPTOR, RAPTOR_D)
        P.limb((x + sd, 10, z0 - 12), (x + sd, 3, z0 - 7), 2.4, 2.0, STRIPE, RAPTOR_D)
        for dx in (-2, 0, 2):
            P.limb((x + sd, 2, z0 - 7), (x + sd + dx, 1.5, z0 + 1), 1.4, 1.1, STRIPE, RAPTOR_D)
            P.put(x + sd + dx, 1, z0 + 2, BONE_D)
        P.limb((x + sd, 4, z0 - 6), (x + sd, 8, z0 - 3), 1.1, 0.5, BONE, BONE_D)                # the sickle claw
        # small clawed forearms tucked under the chest
        P.limb((cx + sd * 6, 34, z0 + 17), (cx + sd * 7, 27, z0 + 21), 2.2, 1.6, RAPTOR, RAPTOR_D)
        for dz in (0, 2):
            P.limb((cx + sd * 7, 27, z0 + 21 + dz), (cx + sd * 7, 24, z0 + 23 + dz), 0.9, 0.5, BONE, BONE_D)
    # the long stiff tail
    P.limb((cx, 37, z0 - 14), (cx, 35, z0 - 34), 6.5, 4, RAPTOR, RAPTOR_D, RAPTOR_L)
    P.limb((cx, 35, z0 - 34), (cx, 31, z0 - 58), 4, 1, RAPTOR, RAPTOR_D, RAPTOR_L)
    # a pale belly and throat, dark stripes across the back and tail
    full = m.c > 0
    under = full & ~np.roll(full, 1, axis=1) & (ys > 22) & (zs > z0 - 30) & ((ys < 33) | (zs > z0 + 12))
    under |= np.roll(under, 1, axis=1) & full
    P.paint(under, BELLY, BELLY_D)
    top = full & ~np.roll(full, -1, axis=1)
    P.paint(top & ((zs // 5) % 2 == 0) & (zs < z0 + 26) & (ys > 32), STRIPE)
    P.paint(full & ~np.roll(full, -2, axis=1) & ((zs // 5) % 2 == 0) & (zs < z0 + 26) & (ys > 32) & (abs(xs - cx) > 4), STRIPE)
    # a crest of red quills over the head and down the neck
    for z in range(z0 + 14, z0 + 34):
        col = np.nonzero(m.c[cx, :, z])[0]
        if not len(col): continue
        y = col.max()
        h = 2 + (z % 3 == 0) + (z > z0 + 24)
        for dy in range(1, h + 1):
            P.put(cx, y + dy, z - dy // 2, CREST, CREST_D)
    # a leather halter round the snout, reins back to the saddle
    for x in range(X):
        for y in range(48, 62):
            if m.c[x, y, z0 + 36]: m.c[x, y, z0 + 36] = m.colour(LEATHER_D)
    # a hide saddle cloth with a bone-studded hem, the saddle on top
    back = full & (ys >= 37) & (zs > z0 - 9) & (zs < z0 + 7)
    P.paint(back, HIDE, HIDE_D)
    P.paint(full & (abs(ys - 37) < 1) & (zs > z0 - 9) & (zs < z0 + 7) & (zs % 3 == 0), BONE, BONE_D)
    top_y = max(np.nonzero(m.c[cx, :, z0])[0])
    P.ellipsoid((cx, top_y, z0 - 1), (7.5, 1.8, 7), LEATHER, LEATHER_D)
    P.ellipsoid((cx, top_y + 1, z0 - 7), (6, 2.4, 1.6), LEATHER_D)
    # the rider: the scale guard (spear, no tail) from the waist up, legs astride
    r = scale_guard(raptor=True, tail=False)
    r.c[:, :RIDER_HIP, :] = 0
    layer = np.argwhere(r.c[:, RIDER_HIP + 4, :])
    rcx, rcz = int(round(layer[:, 0].mean())), int(round(layer[:, 1].mean()))
    hip = top_y + 1
    ox, oy, oz = cx - rcx, hip - RIDER_HIP, z0 - 1 - rcz
    for x, y, z in zip(*np.nonzero(r.c)):
        X2, Y2, Z2 = x + ox, y + oy, z + oz
        if 0 <= X2 < X and 0 <= Y2 < Y and 0 <= Z2 < Z:
            m.c[X2, Y2, Z2] = m.colour(r.pal[r.c[x, y, z] - 1])
    cz = z0 - 1
    for sd in (-1, 1):
        hx, kx = cx + sd * 4, cx + sd * 12
        P.limb((hx, hip + 2, cz), (kx, hip - 3, cz + 6), 3.6, 3.2, HIDE_D, HIDE)                 # thigh, hide breeches
        P.limb((kx, hip - 3, cz + 6), (kx + sd, hip - 14, cz + 3), 3.0, 2.6, SCALE, SCALE_D)       # scaled shin
        P.ellipsoid((kx + sd, hip - 15.5, cz + 5), (2.6, 2, 4.2), SCALE_D, SCALE)                 # clawed foot
        for dx in (-1, 1):
            P.put(kx + sd + dx, hip - 16, cz + 9, BONE)
    return trim(m)


REPTILIANS = {'lizard_worker': lizard_worker, 'lizard_sapper': lizard_sapper, 'scale_guard': scale_guard,
           'blowpiper': blowpiper, 'marsh_shaman': marsh_shaman, 'raptor_rider': raptor_rider}

if __name__ == '__main__':
    import sys
    names = sys.argv[1:] or list(REPTILIANS)
    kb.sheet([(n, REPTILIANS[n]()) for n in names], '/tmp/mz/rept.png', sides=('front', 'left', 'back'), scale=4)
