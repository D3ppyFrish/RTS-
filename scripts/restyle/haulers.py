"""The hauling beasts restyled to match Sawyer's Meshy models: the caravan's pack mule, the hauling cart and its ox, and
the pack pony (Handcarts). (The delver, once made here too, is now wildfolk.py's, so that it has bones.)

The beasts and the cart are sculpted voxel by voxel at the Meshy models' own scale (a thirty-second of a block) in their noisy,
hand-painted way (mounts.py's Painter), like the deer and the siege engines. The beasts keep their owner's colour in
saddlebags, saddle cloths and the cart's cover through the magenta TEAM tones (siege.py), and face +z. The game puts
what a hauler carries on its back (UnitRenderer's load, behind the middle), so each one's back is there to take it.
Run through build.py.
"""
import numpy as np
import kb
from mounts import blank, Painter, kb_trim
from monsters import glow, surface
from siege import team, timber, wheel, rivets, stone, WOOD, WOOD_D, BEAM, BEAM_D, BEAM_L, IRON, IRON_D, \
    IRON_L, ROPE, ROPE_D, LEATHER, LEATHER_D, HIDE, HIDE_D, STONE, STONE_D

M = kb.__file__.rsplit('/', 1)[0] + '/../../game/models/'

DARK = (40, 34, 32)
HOOF = (58, 48, 40)
EYE = (24, 20, 18)
MULE, MULE_D, MULE_L = (124, 104, 88), (92, 76, 64), (150, 130, 112)
MULE_MUZZLE = (196, 182, 160)
BAY, BAY_D, BAY_L = (142, 92, 54), (104, 66, 38), (168, 116, 72)
MANE, MANE_D = (44, 34, 28), (30, 24, 20)
OX, OX_D, OX_L = (170, 140, 102), (128, 102, 72), (196, 170, 130)
OX_DARK = (96, 74, 52)
HORN, HORN_D = (226, 214, 180), (150, 136, 110)
PLANK, PLANK_D = (176, 132, 78), (128, 92, 50)


# ---- the beasts ---------------------------------------------------------------------------------------------

def quadruped(m, P, cx, z0, back, length, girth, coat, legs=None, neck_rise=12, head_len=10, head_r=4.6):
    """A hoofed beast facing +z, its middle at (cx, z0), its back `back` voxels up: barrel, chest and haunches, four
    legs with hooves, a neck rising forward and a long head. Returns the head's front (x, y, z) and the withers."""
    base, dark, light = coat
    lb, ld = legs or (dark, base)
    by = back - girth                                      # the barrel's middle
    P.ellipsoid((cx, by, z0), (girth * 0.92, girth, length), base, dark, light)
    P.ellipsoid((cx, by + 0.5, z0 + length * 0.62), (girth * 0.95, girth * 1.05, girth * 1.1), base, dark, light)  # chest
    P.ellipsoid((cx, by + 0.8, z0 - length * 0.62), (girth * 0.98, girth * 1.05, girth * 1.05), base, dark, light)  # haunches
    # legs: upper leg into the body, a slimmer cannon down to the hoof
    for sd in (-1, 1):
        x = cx + sd * girth * 0.5
        for zf, back_leg in ((z0 + length * 0.6, False), (z0 - length * 0.62, True)):
            knee = by - girth * 0.55 - (back - girth) * 0.35
            P.limb((x, by - 1, zf), (x, knee, zf - (2 if back_leg else 0)), girth * 0.38, girth * 0.27, base, dark)
            P.limb((x, knee, zf - (2 if back_leg else 0)), (x, 2.5, zf), girth * 0.24, girth * 0.22, lb, ld)
            P.ellipsoid((x, 1.2, zf + 0.5), (girth * 0.27, 1.3, girth * 0.32), HOOF)
    # the neck up and forward, the head on it pointing forward and down
    nb = (cx, by + girth * 0.4, z0 + length * 0.8)
    nt = (cx, back + neck_rise, z0 + length * 0.8 + neck_rise * 0.55)
    P.limb(nb, nt, girth * 0.62, girth * 0.42, base, dark, light)
    hb = (cx, nt[1] + 1, nt[2] + 1)
    hf = (cx, nt[1] - head_len * 0.45, nt[2] + head_len)
    P.limb(hb, hf, head_r, head_r * 0.72, base, dark)
    withers = (cx, back, z0 + length * 0.55)
    return hb, hf, withers


def tail(P, cx, root, turn, tip, r0, r1, *tones):
    """A tail that grows out of the rump: its dock from `root` (y, z), inside the haunches, back to `turn`, where it
    falls to `tip`. A tail begun behind the rump hangs in the air a few voxels off it, and swings there on its bone."""
    P.limb((cx,) + root, (cx,) + turn, r0, r0, *tones)
    P.limb((cx,) + turn, (cx,) + tip, r0, r1, *tones)


def eyes(m, hb, half):
    cx, y, z = hb
    for sd in (-1, 1):
        s = surface(m, cx + sd * (half + 3), y + 0.5, z + 2, 'x+' if sd < 0 else 'x-')
        if s: glow(m, *s, EYE); glow(m, s[0], s[1] + 1, s[2], EYE)


def saddlebag(m, P, x0, x1, y0, y1, z0, z1):
    """A bag hung on a flank in the owner's colour, with a leather flap and strap."""
    team(m, x0, y0, z0, x1, y1, z1)
    for x in range(x0, x1 + 1):
        for z in range(z0, z1 + 1):
            P.put(x, y1, z, LEATHER, LEATHER_D)
            P.put(x, y1 - 1, z, LEATHER, LEATHER_D)
    mid = (z0 + z1) // 2
    for y in range(y0 + 2, y1):
        for x in (x0, x1):
            P.put(x, y, mid, LEATHER_D)
    rivets(m, [(x0, y0 + 3, mid), (x1, y0 + 3, mid)], IRON_L)


def caravan():
    """The caravan: a sturdy grey-brown pack mule with a pale muzzle and belly, long ears, a dark stripe down its
    back, a pack saddle and saddlebags in its owner's colour (what it carries goes on top, behind the withers)."""
    X, Y, Z = 48, 64, 76
    m = blank(X, Y, Z)
    P = Painter(m, 51)
    cx, z0 = X // 2, 34
    hb, hf, w = quadruped(m, P, cx, z0, back=31, length=15, girth=8.5, coat=(MULE, MULE_D, MULE_L),
                          legs=(MULE_D, MULE), neck_rise=9, head_len=12, head_r=4.6)
    xs, ys, zs = np.indices(m.shape)
    P.paint((m.c > 0) & (ys < 19) & (ys > 11) & (abs(zs - z0) < 14), MULE_MUZZLE, MULE_L)         # pale belly
    P.paint((m.c > 0) & (zs > hf[2] - 4), MULE_MUZZLE, (170, 156, 136))                            # pale muzzle
    P.ellipsoid((cx, hf[1] - 0.5, hf[2] + 0.5), (2.6, 2.0, 1.2), DARK)                           # nostrils
    eyes(m, hb, 4)
    for sd in (-1, 1):                                                                            # long ears
        P.limb((cx + sd * 2.5, hb[1] + 3, hb[2] - 1), (cx + sd * 5, hb[1] + 13, hb[2] - 3), 1.8, 1.2, MULE, MULE_D)
        P.put(cx + sd * 5, hb[1] + 13, hb[2] - 3, MANE)
    # a short upright mane and the dark stripe down the back, a tufted tail
    P.limb((cx, w[1] + 2, w[2] + 2), (cx, hb[1] + 3, hb[2] - 2), 1.4, 1.2, MANE, MANE_D)
    P.paint((m.c > 0) & (abs(xs - cx) <= 1) & (ys >= 30) & (zs < w[2]), MANE, MANE_D)
    tail(P, cx, (28.5, z0 - 15.5), (27.5, z0 - 19.5), (14, z0 - 22.5), 1.4, 1.0, MULE_D)
    P.ellipsoid((cx, 12, z0 - 22.5), (1.8, 3, 1.8), MANE)
    # the pack saddle: a leather pad, a wooden frame of two crossed trees, a girth strap
    for z in range(z0 - 14, z0 + 5):
        for x in range(cx - 8, cx + 9):
            top = surface(m, x, 40, z, 'y+')
            if top and top[1] > 26: P.put(x, top[1] + 1, z, LEATHER, LEATHER_D)
    for zc in (z0 - 12, z0 + 2):
        for i in range(-6, 7):
            P.put(cx + i, 34 - abs(i) // 2, zc, WOOD_D, WOOD)
            P.put(cx + i, 34 - abs(i) // 2, zc + 1, WOOD_D, WOOD)
    for y in range(14, 34):
        for sd in (-1, 1):
            s = surface(m, cx + sd * 14, y, z0 + 2, 'x+' if sd < 0 else 'x-')
            if s: P.put(s[0] + sd, s[1], s[2], LEATHER_D)
    # saddlebags in its owner's colour on both flanks, rolled blanket on top of the saddle's front
    saddlebag(m, P, cx - 12, cx - 9, 16, 29, z0 - 11, z0 + 1)
    saddlebag(m, P, cx + 9, cx + 12, 16, 29, z0 - 11, z0 + 1)
    for x in range(cx - 7, cx + 8):
        for y in range(33, 37):
            for z in range(z0 - 1, z0 + 3):
                if (y - 35) ** 2 + (z - z0 - 1) ** 2 <= 4.5:
                    P.put(x, y, z, (190, 170, 128) if (x // 3) % 2 else (150, 120, 84))
    # a halter and lead rope
    for y in range(int(hf[1]) - 2, int(hb[1]) + 2):
        for sd in (-1, 1):
            s = surface(m, cx + sd * 8, y, hf[2] - 6, 'x+' if sd < 0 else 'x-')
            if s: m.c[s] = m.colour(LEATHER_D)
    return kb_trim(m)


def pack_pony():
    """The pack pony (Handcarts): small, quick and bay with a black mane, tail and legs, a saddle cloth in its owner's
    colour, wicker panniers on both flanks, one with planks and one with stone."""
    X, Y, Z = 48, 60, 70
    m = blank(X, Y, Z)
    P = Painter(m, 63)
    cx, z0 = X // 2, 32
    hb, hf, w = quadruped(m, P, cx, z0, back=27, length=13, girth=7.2, coat=(BAY, BAY_D, BAY_L),
                          legs=(MANE, MANE_D), neck_rise=10, head_len=10, head_r=4.0)
    xs, ys, zs = np.indices(m.shape)
    P.ellipsoid((cx, hf[1] - 0.5, hf[2] + 0.5), (2.2, 1.7, 1.0), DARK)
    P.paint((m.c > 0) & (zs >= hb[2] + 4) & (abs(xs - cx) <= 1) & (ys > hf[1] + 1), (226, 214, 196))   # a blaze
    eyes(m, hb, 3)
    for sd in (-1, 1):                                                                            # short ears
        P.limb((cx + sd * 2, hb[1] + 3, hb[2] - 1), (cx + sd * 3, hb[1] + 7, hb[2] - 2), 1.4, 0.9, BAY, BAY_D)
    # a thick shaggy mane down the neck and a forelock, a full tail
    for t in np.linspace(0, 1, 16):
        y = w[1] + 1 + t * (hb[1] + 4 - w[1] - 1)
        z = w[2] + t * (hb[2] - 1 - w[2])
        P.ellipsoid((cx, y, z), (1.6, 2.2, 1.6), MANE, MANE_D)
    P.ellipsoid((cx, hb[1] + 2, hb[2] + 3), (1.6, 1.6, 1.4), MANE, MANE_D)
    tail(P, cx, (25, z0 - 13), (24, z0 - 17.5), (8, z0 - 21), 2.4, 1.6, MANE, MANE_D)
    # the saddle cloth in its owner's colour, a leather pad and girth
    for z in range(z0 - 10, z0 + 6):
        for x in range(cx - 10, cx + 11):
            top = surface(m, x, 40, z, 'y+')
            if top and top[1] > 17:
                team(m, x, top[1] + 1, z, x, top[1] + 1, z, dark=(z in (z0 - 10, z0 + 5)))
    for z in range(z0 - 6, z0 + 3):
        for x in range(cx - 4, cx + 5):
            top = surface(m, x, 40, z, 'y+')
            if top: P.put(x, top[1] + 1, z, LEATHER, LEATHER_D)
    # wicker panniers on both flanks: a basket weave of two tones, planks in one and grey stone in the other
    for sd in (-1, 1):
        x0, x1 = (cx - 12, cx - 8) if sd < 0 else (cx + 8, cx + 12)
        for x in range(x0, x1 + 1):
            for y in range(12, 25):
                for z in range(z0 - 8, z0 + 4):
                    edge = x in (x0, x1) or z in (z0 - 8, z0 + 3) or y == 12
                    if edge: P.put(x, y, z, ROPE if (y + z) % 2 else ROPE_D)
        if sd < 0:
            for i, x in enumerate(range(x0 + 1, x1)):
                timber(m, P, x, 20 + i % 2, z0 - 9, x, 26 + i % 2, z0 + 4, 2, PLANK, PLANK_D, BEAM_L)
        else:
            for k, (x, y, z) in enumerate(((cx + 10, 25, z0 - 5), (cx + 10, 25, z0 + 1), (cx + 10, 28, z0 - 2))):
                stone(m, P, (x, y, z), 2.6, seed=k)
    return kb_trim(m)


def cart():
    """The cart (hauling between storage): a cream-dun ox with dark legs and pale horns under a wooden yoke, pulling a
    planked cart on two big iron-shod wheels, its load bundled under a cover in its owner's colour."""
    X, Y, Z = 60, 64, 128
    m = blank(X, Y, Z)
    P = Painter(m, 77)
    cx = X // 2
    oz = 78                                                   # the ox's middle
    hb, hf, w = quadruped(m, P, cx, oz, back=34, length=14, girth=8.6, coat=(OX, OX_D, OX_L),
                          legs=(OX_DARK, OX_D), neck_rise=3, head_len=10, head_r=5.0)
    xs, ys, zs = np.indices(m.shape)
    P.ellipsoid((cx, w[1] - 2, w[2] + 1), (6, 5, 5), OX, OX_D, OX_L)                              # the hump
    P.ellipsoid((cx, 13, oz + 12), (4.5, 5, 6), OX_L, OX)                                          # dewlap
    P.paint((m.c > 0) & (zs > hf[2] - 4), OX_DARK, OX_D)                                           # dark muzzle
    P.ellipsoid((cx, hf[1] - 0.5, hf[2] + 0.5), (3, 2, 1.2), DARK)
    eyes(m, hb, 5)
    for sd in (-1, 1):                                                                            # horns out and up
        P.limb((cx + sd * 4, hb[1] + 3, hb[2]), (cx + sd * 10, hb[1] + 5, hb[2] + 1), 1.8, 1.4, HORN, HORN_D)
        P.limb((cx + sd * 10, hb[1] + 5, hb[2] + 1), (cx + sd * 12, hb[1] + 10, hb[2] + 3), 1.4, 0.8, HORN, HORN_D)
        P.limb((cx + sd * 4, hb[1] + 2, hb[2] - 2), (cx + sd * 8, hb[1] + 1, hb[2] - 4), 1.2, 0.8, OX, OX_D)  # ears
    tail(P, cx, (27, oz - 16), (26, oz - 20), (10, oz - 23), 1.3, 1.0, OX_D)
    P.ellipsoid((cx, 9, oz - 23), (1.8, 2.6, 1.8), OX_DARK)
    # the yoke across the neck, its bows down round the throat
    yz = int(w[2] + 4)
    timber(m, P, cx - 13, w[1] + 3, yz - 1, cx + 13, w[1] + 5, yz + 1, 0, BEAM, BEAM_D, BEAM_L)
    for sd in (-1, 1):
        for y in range(int(w[1]) - 8, int(w[1]) + 4):
            P.put(cx + sd * 9, y, yz, WOOD_D)
    # the shafts from the yoke back along both flanks to the cart
    bz1 = 50                                                  # the cart bed's front
    for sd in (-1, 1):
        x = cx + sd * 12
        for z in range(bz1 - 2, yz + 1):
            y = 18 + (z - bz1) * (w[1] + 3 - 18) / (yz - bz1)
            P.put(x, int(y), z, BEAM, BEAM_D, BEAM_L)
            P.put(x, int(y) + 1, z, BEAM, BEAM_D, BEAM_L)
    # the cart: a planked bed on two crossbeams, low planked sides, an axle and two big spoked wheels
    bz0 = 10
    bx0, bx1 = cx - 14, cx + 14
    timber(m, P, bx0, 16, bz0, bx1, 17, bz1, 2, PLANK, PLANK_D, BEAM_L, seams=5)                   # the bed
    for zc in (bz0 + 4, bz1 - 4):
        timber(m, P, bx0 - 1, 14, zc - 1, bx1 + 1, 15, zc + 1, 0)
    for x in (bx0, bx1):
        timber(m, P, x, 18, bz0, x, 25, bz1, 2, PLANK, PLANK_D, BEAM_L)
        timber(m, P, x, 21, bz0, x, 21, bz1, 2, BEAM_D, BEAM_D, BEAM_D)
    for z in (bz0, bz1):
        timber(m, P, bx0, 18, z, bx1, 25, z, 0, PLANK, PLANK_D, BEAM_L)
    for z in range(bz0, bz1 + 1, 10):                                                             # stakes
        for x in (bx0, bx1):
            timber(m, P, x, 14, z, x, 27, z, 1, BEAM, BEAM_D, BEAM_L)
            rivets(m, [(x + (-1 if x == bx0 else 1), 23, z)], IRON_L)
    az = (bz0 + bz1) // 2
    timber(m, P, bx0 - 4, 10, az - 1, bx1 + 4, 12, az + 1, 0, IRON_D, IRON_D, IRON)                # axle
    wheel(m, P, bx0 - 5, bx0 - 3, 11.5, az + 0.5, 11.5)
    wheel(m, P, bx1 + 3, bx1 + 5, 11.5, az + 0.5, 11.5)
    # the load: sacks and a barrel heaped in the bed, bundled under a cover in its owner's colour, roped down
    P.ellipsoid((cx, 26, az + 3), (12, 9, 17), (200, 180, 140), (160, 140, 104))
    m.c[(ys < 18)] = m.c[(ys < 18)]                                                               # (bed kept)
    sel = (ys >= 25) & (abs(xs - cx) <= 13) & (abs(zs - az - 3) <= 16)
    cover = np.argwhere(sel & (m.c > 0))
    for x, y, z in cover:
        if y >= 28 or abs(x - cx) >= 12:
            team(m, x, y, z, x, y, z, dark=((z - az) % 9 == 0))
    for zc in (az - 6, az + 4, az + 13):                                                          # ropes over it
        for x in range(bx0, bx1 + 1):
            s = surface(m, x, 45, zc, 'y+')
            if s and s[1] >= 25: m.c[s] = m.colour(ROPE)
    P.ellipsoid((cx, 25, bz0 + 4), (6, 4, 3), LEATHER, LEATHER_D, only_empty=True)               # a sack at the tail
    return kb_trim(m)


HAULERS = {'caravan': caravan, 'pack_pony': pack_pony, 'cart': cart}


if __name__ == '__main__':
    import sys
    names = sys.argv[1:] or list(HAULERS)
    kb.sheet([(n, HAULERS[n]()) for n in names], '/tmp/haulers.png', sides=('front', 'left', 'back'), scale=4)
