"""The colossi (see "Colossi" in docs/rules.md), sculpted by hand in voxels (no Meshy model), each about five times a
man's height so it towers over an army:

  iron_colossus   the Settlers': a knight of riveted iron plate, a furnace glowing through the grille in its chest and
                  the slit of its great helm, two chimneys venting on its back, a tabard of the owner's colour, a
                  hammer the size of a cart in one hand and a great sword in the other
  war_mammoth     the Orcs': a shaggy mammoth, long curled tusks capped in iron, a trunk hanging to the ground, a
                  saddle cloth of the owner's colour and a timber war-tower lashed on its back, orc archers looking
                  over the parapet and banners of the owner's colour at its corners
  bone_colossus   the Gravebound's: a giant of fused bones round a core of soul-fire burning in its ribcage, a skull
                  crowned in iron, shoulders heaped with skulls, a scythe of bone for its left forearm and a great
                  claw for its right, rags of the owner's colour hung from its hips

The furnace and the soul-fire are written in the colours in GLOW (scripts/voxel-lowpoly.py MODELS lights them). Writes
game/models/lowpoly/<name>.vox.gz (VOXC: x across, y up, z to the front, a voxel 1/32 of a block); then
scripts/voxel-lowpoly.py makes the meshes and scripts/rig-lowpoly.py the rigs of the two that stand like people (the
mammoth is drawn in one piece). Run:

  python3 scripts/restyle/colossi.py [--preview=OUT.png] [NAME ...]
  python3 scripts/voxel-lowpoly.py iron_colossus war_mammoth bone_colossus
  python3 scripts/rig-lowpoly.py iron_colossus bone_colossus
"""
import math, os, sys
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gravebound import Grid, hash01, rags, skull, BONE, BONE_D, BONE_DD, SOCKET, SOUL, SOUL_L, TEAM, TEAM_D, RAG_D, WOOD, WOOD_D, preview  # noqa: E402

IRON, IRON_L, IRON_D, IRON_DD = (84, 88, 100), (128, 132, 144), (56, 58, 68), (36, 36, 44)
BRASS, BRASS_D = (184, 146, 72), (130, 98, 46)
FIRE, FIRE_L = (255, 150, 40), (255, 222, 130)
LEATHER = (92, 60, 38)
FUR, FUR_D, FUR_L = (118, 80, 50), (80, 52, 32), (150, 108, 70)
SKIN_D = (60, 50, 46)
IVORY, IVORY_D = (232, 222, 196), (196, 182, 150)
ORC, ORC_D = (98, 140, 66), (66, 100, 44)
EYE = (255, 60, 30)
PLANK, PLANK_D = (132, 96, 60), (98, 70, 44)
BONE_L = (240, 234, 212)

GLOW = {'iron_colossus': (FIRE, FIRE_L), 'war_mammoth': (EYE,), 'bone_colossus': (SOUL, SOUL_L),
        'elder_treant': ((150, 255, 90), (220, 255, 170)), 'rune_golem': ((255, 190, 60), (255, 236, 150)), 'brood_mother': ((150, 230, 40), (220, 255, 120))}


def bands(g, mask, colour, every, dark, axis=1, width=1.2):
    """Plate seams: the voxels of mask in colour, darkened in a line every `every` voxels along axis."""
    q = g.p[axis]
    g.put(mask & (g.c == g.col(colour)) & ((q % every) < width), dark)


def rivets(g, mask, every, colour):
    x, y, z = g.p
    dots = ((np.floor(x) % every) == 0) & ((np.floor(y) % every) == 0)
    g.put(mask & dots & (g.c > 0), colour)


def curve(points, n):
    """n points along a Catmull-Rom curve through points."""
    P = [np.array(p, np.float32) for p in points]
    P = [P[0]] + P + [P[-1]]
    out = []
    segs = len(P) - 3
    for i in range(n):
        t = i / (n - 1) * segs
        k = min(int(t), segs - 1)
        u = t - k
        p0, p1, p2, p3 = P[k], P[k + 1], P[k + 2], P[k + 3]
        out.append(0.5 * ((2 * p1) + (-p0 + p2) * u + (2 * p0 - 5 * p1 + 4 * p2 - p3) * u * u + (-p0 + 3 * p1 - 3 * p2 + p3) * u ** 3))
    return out


def tube(g, pts, r0, r1, colour):
    n = len(pts)
    for i in range(n - 1):
        t = i / max(1, n - 2)
        g.put(g.rod(tuple(pts[i]), tuple(pts[i + 1]), r0 + (r1 - r0) * t, r0 + (r1 - r0) * (i + 1) / max(1, n - 1)), colour)


# --- the iron colossus -------------------------------------------------------------------------------------------

def iron_colossus():
    g = Grid(124, 182, 76)
    cx, cz = 62, 36
    x, y, z = g.p
    # legs in greaves and cuisses, knee cops, broad sabatons
    for sx in (-1, 1):
        hip, knee, ankle = (cx + sx * 15, 88, cz), (cx + sx * 17, 50, cz + 2), (cx + sx * 18, 11, cz)
        g.put(g.rod(ankle, knee, 9.0, 10.0), IRON)
        g.put(g.rod(knee, hip, 11.0, 12.5), IRON)
        g.put(g.ell(ankle[0], 6, ankle[2] + 4, 10, 6.5, 15), IRON_D)
        g.put(g.ell(ankle[0], 9, ankle[2] + 15, 7, 4, 4) , IRON)
        g.put(g.ball(knee, 11.5), IRON_L)
        g.put(g.ell(knee[0], knee[1], knee[2] + 7, 7, 8, 4), BRASS)  # a brass boss on each knee
    bands(g, g.box(0, 12, 0, 124, 86, 76), IRON, 9, IRON_D)
    # an armoured skirt of overlapping plates, the tabard of the owner's colour down the front and back
    skirt = (((x - cx) / (24 + (100 - y) * 0.22)) ** 2 + ((z - cz) / (17 + (100 - y) * 0.12)) ** 2 <= 1) & (y >= 66) & (y <= 100)
    g.put(skirt, IRON_L)
    g.put(skirt & ((y % 8) < 1.5), IRON_D)
    tab = (np.abs(x - cx) <= 11) & (y >= 52) & (y <= 108)
    front = tab & (z >= cz + 15) & (z <= cz + 26 + (100 - y) * 0.13) & (z >= cz + 16 + (100 - y) * 0.11)
    rags(g, front, TEAM, TEAM_D, hem=52, ragged=4)
    back = tab & (z <= cz - 13) & (z >= cz - 22 - (100 - y) * 0.11) & (z <= cz - 14 - (100 - y) * 0.09)
    rags(g, back, TEAM, TEAM_D, hem=56, ragged=4)
    # the trunk: a waist, a barrel of a breastplate, a gorget
    g.put(g.ell(cx, 102, cz, 22, 12, 15), IRON_D)
    chest = g.ell(cx, 124, cz, 31, 25, 20)
    g.put(chest, IRON)
    g.put(chest & (np.abs(x - cx) < 1.6) & (z > cz), IRON_L)  # the ridge down the breastplate
    bands(g, chest, IRON, 11, IRON_D)
    rivets(g, chest & ~g.ell(cx, 124, cz, 29, 23, 18), 6, IRON_L)
    # the furnace grille in the chest, fire behind iron bars, a brass frame
    grille = g.box(cx - 11, 112, cz + 10, cx + 11, 134, cz + 22) & g.ell(cx, 124, cz, 32, 26, 21)
    g.put(grille & ~g.ell(cx, 124, cz, 29, 24, 17.5), BRASS)
    fire = g.box(cx - 9, 114, cz + 10, cx + 9, 132, cz + 22) & ~g.ell(cx, 124, cz, 26, 22, 16)
    g.put(fire & g.ell(cx, 124, cz, 32, 26, 21), FIRE)
    g.put(fire & g.ell(cx, 124, cz, 32, 26, 21) & (np.abs(x - cx) < 4) & (np.abs(y - 121) < 4), FIRE_L)
    g.put(fire & g.ell(cx, 124, cz, 32, 26, 21) & ((y % 5) < 1.6), IRON_DD)
    # a belt with a brass buckle
    g.put(g.ell(cx, 101, cz, 23.5, 3, 16.5) & ~g.ell(cx, 101, cz, 21, 4, 14), LEATHER)
    g.put(g.box(cx - 4, 98, cz + 14, cx + 4, 104, cz + 18), BRASS)
    # two chimneys on the back, venting fire
    for sx in (-1, 1):
        px, pz = cx + sx * 11, cz - 19
        g.put(g.rod((px, 118, pz), (px, 168, pz - 4), 4.6), IRON_D)
        g.put(g.rod((px, 164, pz - 3.6), (px, 170, pz - 4), 5.8), IRON_DD)
        g.put(g.ball((px, 169, pz - 4), 3.2), FIRE)
        g.put(g.ball((px, 171, pz - 4), 1.8), FIRE_L)
    # the gorget and the great helm: flat-topped, an eye slit glowing, breaths of fire, a plume of the owner's colour
    g.put(g.ell(cx, 146, cz, 15, 6, 13), IRON_D)
    helm = g.ell(cx, 160, cz + 1, 13, 17, 13) & (y <= 172)
    g.put(helm, IRON)
    g.put(helm & (np.abs(x - cx) < 1.4) & (z > cz + 4), IRON_L)
    slit = g.box(cx - 9, 158.5, cz + 8, cx + 9, 161.5, cz + 16) & helm
    g.put(slit, FIRE)
    g.put(slit & (np.abs(x - cx) > 2) & (np.abs(x - cx) < 6), FIRE_L)
    vents = helm & (z > cz + 9) & (y > 148) & (y < 156) & ((np.floor(x) % 3) == 0) & (np.abs(x - cx) < 7)
    g.put(vents, IRON_DD)
    g.put(g.box(cx - 13.5, 171, cz - 12, cx + 13.5, 173, cz + 14) & g.ell(cx, 160, cz + 1, 14, 18, 14), IRON_D)  # a crown band
    for k in range(9):
        t = k / 8
        g.put(g.ball((cx, 175 + math.sin(t * math.pi) * 3.5, cz + 10 - t * 26), 3.6 - t * 1.2), TEAM if k % 2 == 0 else TEAM_D)
    # great pauldrons in layers, brass-edged
    for sx in (-1, 1):
        sh = (cx + sx * 34, 138, cz)
        for k in range(3):
            p = g.ell(sh[0] + sx * k * 2.5, sh[1] - k * 6, sh[2], 15 - k * 0.5, 10 - k, 15 - k * 0.5) & (y >= sh[1] - k * 6 - 3)
            g.put(p, IRON_L if k == 0 else IRON)
            g.put(p & ~g.ell(sh[0] + sx * k * 2.5, sh[1] - k * 6 + 1.2, sh[2], 14 - k * 0.5, 10 - k, 14 - k * 0.5), BRASS)
    # the arms: hanging a little out, vambraces, gauntleted fists
    arms = [((cx - 33, 132, cz), (cx - 42, 102, cz + 2), (cx - 46, 76, cz + 9)),
            ((cx + 33, 132, cz), (cx + 42, 102, cz + 2), (cx + 46, 76, cz + 9))]
    for sh, el, wr in arms:
        g.put(g.rod(sh, el, 8.0, 8.0), IRON_D)
        g.put(g.ball(el, 9.5), IRON_L)
        g.put(g.rod(el, wr, 8.6, 9.6), IRON)
        g.put(g.ball(wr, 10), IRON_D)
    bands(g, g.box(0, 70, 0, 124, 120, 76) & ((np.abs(x - cx) > 36)), IRON, 8, IRON_D)
    # the hammer in the +x fist: a long haft, a head of banded iron near the ground, a spike
    hx, hz = arms[1][2][0] + 1, arms[1][2][2] + 1
    g.put(g.rod((hx, 26, hz), (hx, 98, hz), 3.0), WOOD_D)
    g.put(g.rod((hx, 90, hz), (hx, 97, hz), 3.6), BRASS)
    head = g.box(hx - 8, 10, hz - 15, hx + 8, 32, hz + 15)
    g.put(head, IRON_D)
    g.put(head & (np.abs(z - hz) > 12.5), IRON_L)
    g.put(head & (np.abs(y - 21) < 1.5), BRASS)
    g.put(g.rod((hx, 32, hz), (hx, 40, hz), 2.4, 0.8), IRON_L)
    # the great sword in the -x fist, its point near the ground ahead of the foot
    sx0, sz0 = arms[0][2][0] - 1, arms[0][2][2] + 1
    g.put(g.box(sx0 - 2.5, 66, sz0 - 9, sx0 + 2.5, 70, sz0 + 9), BRASS)  # the cross-guard
    g.put(g.rod((sx0, 70, sz0), (sx0, 90, sz0), 2.2), LEATHER)
    g.put(g.ball((sx0, 91, sz0), 3.2), BRASS)
    for k in range(60):
        yy = 66 - k
        w = 4.6 - max(0, k - 48) * 0.36
        if w <= 0.4:
            break
        g.put(g.box(sx0 - 1.3, yy - 1, sz0 - w, sx0 + 1.3, yy, sz0 + w), IRON_L if k % 12 else IRON)
    g.put(g.box(sx0 - 0.6, 10, sz0 - 1, sx0 + 0.6, 66, sz0 + 1) & (g.c > 0), IRON)  # the fuller
    g.write('iron_colossus')
    return g


# --- the war mammoth ---------------------------------------------------------------------------------------------

def war_mammoth():
    g = Grid(104, 178, 206)
    cx = 52
    x, y, z = g.p
    shag = hash01(np.floor(x / 2), np.floor(y / 5), np.floor(z / 2))
    # four pillar legs, broad feet with pale toenails
    for sx in (-1, 1):
        for lz in (58, 128):
            top = (cx + sx * 21, 76, lz)
            g.put(g.rod((cx + sx * 22, 8, lz), top, 12.5, 15), FUR_D)
            g.put(g.ell(cx + sx * 22, 6, lz, 15, 7, 15), SKIN_D)
            for k in (-1, 0, 1):
                g.put(g.ball((cx + sx * 22 + k * 7, 4, lz + 13), 3.2), IVORY_D)
    # the body: a shaggy barrel, high at the shoulders, its long coat hanging in ragged locks below the belly
    body = g.ell(cx, 84, 94, 36, 38, 66) | g.ell(cx, 104, 120, 30, 26, 34)
    g.put(body & (shag < 0.55), FUR)
    g.put(body & (shag >= 0.55), FUR_D)
    g.put(body & (shag > 0.92), FUR_L)
    coat = (g.ell(cx, 80, 94, 40, 42, 68) & ~g.ell(cx, 80, 94, 34, 30, 60)) & (y < 80)
    hem = 34 + hash01(np.floor(x / 3), 2, np.floor(z / 3)) * 14
    g.put(coat & (y >= hem) & (shag < 0.6), FUR)
    g.put(coat & (y >= hem) & (shag >= 0.6), FUR_D)
    # the saddle cloth of the owner's colour, edged, over the flanks
    cloth = g.ell(cx, 86, 94, 38.5, 40, 68) & ~g.ell(cx, 86, 94, 35, 37, 64.5) & (y >= 86) & (np.abs(z - 94) <= 30)
    g.put(cloth, TEAM)
    g.put(cloth & ((y < 89) | (np.abs(np.abs(z - 94) - 29) < 1.6)), TEAM_D)
    for zz in (68, 120):  # girth straps
        g.put(g.ell(cx, 84, 94, 39, 41, 69) & ~g.ell(cx, 84, 94, 35, 36, 64) & (np.abs(z - zz) < 2.2), LEATHER)
    # the head: a high domed brow, small eyes burning red, little shaggy ears
    g.put(g.ell(cx, 100, 160, 24, 28, 22), FUR_D)
    g.put(g.ell(cx, 120, 156, 16, 12, 14) & (shag < 0.6), FUR)
    g.put(g.ell(cx, 120, 156, 16, 12, 14) & (shag >= 0.6), FUR_L)
    for sx in (-1, 1):
        g.put(g.ell(cx + sx * 25, 104, 150, 4, 13, 10), FUR_D)
        g.put(g.ball((cx + sx * 15, 104, 176), 2.6), EYE)
        g.put(g.ell(cx + sx * 15, 108, 175, 5, 1.6, 3), IRON_D)  # a heavy brow
        # war paint: a stripe of the owner's colour under each eye
        g.put(g.ell(cx + sx * 16, 97, 175, 2.2, 6, 3) & (g.c > 0), TEAM)
    # the trunk, hanging nearly to the ground, its tip curled forward
    trunk = curve([(cx, 92, 176), (cx, 70, 186), (cx, 40, 190), (cx, 18, 192), (cx, 12, 199), (cx, 18, 203)], 28)
    tube(g, trunk, 9.5, 3.4, SKIN_D)
    for i, p in enumerate(trunk[:-3]):
        if i % 2 == 0:
            g.put(g.ell(p[0], p[1], p[2], 9.8 - i * 0.22, 1.0, 9.8 - i * 0.22) & (g.c == g.col(SKIN_D)), FUR_D)
    # two long tusks curling out, forward and up, capped in iron
    for sx in (-1, 1):
        tusk = curve([(cx + sx * 12, 82, 172), (cx + sx * 18, 56, 186), (cx + sx * 28, 46, 198), (cx + sx * 38, 56, 202), (cx + sx * 42, 76, 198)], 26)
        tube(g, tusk, 5.6, 2.6, IVORY)
        for i in (8, 15):
            p = tusk[i]
            g.put(g.ball(tuple(p), 5.8 - i * 0.12) & (g.c == g.col(IVORY)), IVORY_D)
        g.put(g.rod(tuple(tusk[-3]), tuple(tusk[-1]), 3.4, 2.2), IRON_D)
        g.put(g.rod(tuple(tusk[-1]), tuple(tusk[-1] + np.array((sx * 1.5, 6, -2.0))), 2.0, 0.4), IRON_L)
    # the tail
    tube(g, curve([(cx, 96, 30), (cx, 80, 24), (cx, 62, 26)], 8), 3, 2, FUR_D)
    g.put(g.ell(cx, 56, 26, 4, 7, 4), FUR_L)
    # the war-tower lashed on its back: a timber box, a crenellated parapet, posts and banners
    t0, t1, tz0, tz1, ty0, ty1 = cx - 24, cx + 24, 64, 124, 112, 142
    tower = g.box(t0, ty0, tz0, t1, ty1, tz1)
    g.put(tower, PLANK)
    g.put(tower & ((np.floor(y) % 6) < 1), PLANK_D)
    g.put(g.box(t0 + 3, ty0 + 3, tz0 + 3, t1 - 3, ty1 + 4, tz1 - 3), None)  # hollow, the crew stands inside
    g.put(g.box(t0 + 3, ty0, tz0 + 3, t1 - 3, ty0 + 3, tz1 - 3), PLANK_D)  # its floor
    crenel = g.box(t0, ty1, tz0, t1, ty1 + 7, tz1) & ~g.box(t0 + 3, ty1, tz0 + 3, t1 - 3, ty1 + 8, tz1 - 3)
    crenel &= ((np.floor(x / 6) + np.floor(z / 6)) % 2 == 0)
    g.put(crenel, PLANK)
    for px in (t0 + 1.5, t1 - 1.5):
        for pz in (tz0 + 1.5, tz1 - 1.5):
            g.put(g.rod((px, ty0 - 2, pz), (px, ty1 + 22, pz), 2.2), WOOD_D)
            g.put(g.box(px - 0.8, ty1 + 6, pz - (7 if pz > 90 else -1), px + 0.8, ty1 + 20, pz + (1 if pz > 90 else 7)), TEAM)
            g.put(g.box(px - 0.9, ty1 + 6, pz - (7 if pz > 90 else -1), px + 0.9, ty1 + 7.5, pz + (1 if pz > 90 else 7)), TEAM_D)
    g.put(g.box(t0 - 1, ty0 + 6, tz0 - 1, t1 + 1, ty0 + 9, tz1 + 1) & ~g.box(t0 + 1, 0, tz0 + 1, t1 - 1, 200, tz1 - 1), LEATHER)  # lashings
    g.put(g.box(t0 - 1, ty1 - 9, tz0 - 1, t1 + 1, ty1 - 6, tz1 + 1) & ~g.box(t0 + 1, 0, tz0 + 1, t1 - 1, 200, tz1 - 1), LEATHER)
    # a shield of the owner's colour hung on each side
    for sx in (-1, 1):
        d, rr = g.disc((cx + sx * (24.6), 127, 94), (1, 0, 0), 9, 1.6)
        g.put(d, TEAM)
        g.put(d & (rr > 7.4), IRON_D)
        g.put(d & (rr < 2.2), IRON_L)
    # the crew: three orc archers over the parapet, iron caps, bows
    for k, (ox, oz) in enumerate(((-12, 76), (10, 94), (-6, 112))):
        hc = (cx + ox, ty1 + 8, oz)
        g.put(g.ell(hc[0], hc[1] - 6, hc[2], 6, 6, 5), LEATHER)
        g.put(g.ball(hc, 4.8), ORC)
        g.put(g.ell(hc[0], hc[1] + 2.2, hc[2], 5.4, 3, 5.4) & (y >= hc[1] + 1), IRON_D)
        g.put(g.box(hc[0] - 3, hc[1] - 3.2, hc[2] + 3.8, hc[0] + 3, hc[1] - 2.2, hc[2] + 5), ORC_D)
        g.put(g.rod((hc[0] + 6, hc[1] - 10, hc[2] + 2), (hc[0] + 6, hc[1] + 8, hc[2] + 2), 0.9), WOOD_D)
    g.write('war_mammoth')
    return g


# --- the bone colossus -------------------------------------------------------------------------------------------

def big_ribs(g, cx, y0, y1, cz, w, d, ribs, thick):
    x, y, z = g.p
    h = (y1 - y0)
    for k in range(ribs):
        yy = y0 + h * (k + 0.5) / ribs
        tw = w * (0.78 + 0.22 * math.sin(math.pi * (k + 0.8) / (ribs + 0.6)))
        ring = (((x - cx) / tw) ** 2 + ((z - cz) / d) ** 2)
        band = (ring <= 1) & (ring >= 0.62) & (np.abs(y - yy + (np.abs(x - cx) / w) * 5.0) <= thick)
        g.put(band, BONE if k % 2 == 0 else BONE_D)
    g.put(g.box(cx - 3, y0 + h * 0.12, cz + d - 4, cx + 3, y1, cz + d + 0.5) & g.ell(cx, (y0 + y1) / 2, cz, w, h, d + 1), BONE)


def bone(g, a, b, r):
    g.put(g.rod(a, b, r), BONE)
    for p in (a, b):
        g.put(g.ball(p, r * 1.5), BONE_D)


def bone_colossus():
    g = Grid(128, 184, 80)
    cx, cz = 64, 36
    x, y, z = g.p
    # legs of great bones, kneecaps, splayed bony feet
    for sx in (-1, 1):
        hip, knee, ankle = (cx + sx * 15, 84, cz), (cx + sx * 19, 46, cz + 4), (cx + sx * 20, 10, cz)
        bone(g, hip, knee, 7.5)
        bone(g, knee, ankle, 6.5)
        g.put(g.rod((knee[0] + sx * 4.5, knee[1] - 3, knee[2] - 1), (ankle[0] + sx * 4.5, ankle[1] + 4, ankle[2] - 1), 2.4), BONE_D)  # the fibula
        g.put(g.ball((knee[0], knee[1], knee[2] + 6), 6.0), BONE)
        g.put(g.ell(ankle[0], 5, ankle[2] + 4, 9, 5, 7), BONE_D)
        for k in (-1, 0, 1):
            g.put(g.rod((ankle[0] + k * 4, 4, ankle[2] + 6), (ankle[0] + k * 5, 2.5, ankle[2] + 18), 2.2, 1.4), BONE)
    # the pelvis, a wide bowl; skulls fused into it
    g.put(g.ell(cx, 90, cz, 23, 10, 14) & ~g.ell(cx, 95, cz + 2, 15, 10, 10), BONE_D)
    for sx in (-1, 1):
        skull(g, (cx + sx * 12, 88, cz + 11), 0.75, jaw=False)
    # rags of the owner's colour hung from the hips, front and back
    tab = (np.abs(x - cx) <= 13) & (y <= 92)
    rags(g, tab & (z >= cz + 13) & (z <= cz + 16 + (92 - y) * 0.1), TEAM, TEAM_D, hem=44, ragged=8)
    rags(g, tab & (z <= cz - 11) & (z >= cz - 14 - (92 - y) * 0.1), RAG_D, TEAM_D, hem=48, ragged=8)
    # the spine, thick vertebrae on a solid column binding the hips to the ribs
    g.put(g.rod((cx, 86, cz - 6), (cx, 116, cz - 9), 6.5), BONE_D)
    for k in range(8):
        yy = 92 + k * 6.5
        g.put(g.ell(cx, yy, cz - 12, 5.5, 2.6, 5.0), BONE if k % 2 else BONE_D)
        g.put(g.rod((cx, yy, cz - 14), (cx, yy - 1, cz - 20), 1.8), BONE_D)
    # the ribcage, a core of soul-fire burning inside it
    g.put(g.ball((cx, 120, cz - 1), 10), SOUL)
    g.put(g.ball((cx, 121, cz), 6), SOUL_L)
    for k in range(6):
        a = k * math.pi / 3
        g.put(g.rod((cx, 120, cz - 1), (cx + math.cos(a) * 14, 120 + math.sin(a) * 12, cz - 4), 1.3, 0.5), SOUL)  # tendrils
    big_ribs(g, cx, 102, 142, cz - 1, 27, 17, 6, 2.2)
    g.put(g.ell(cx, 122, cz - 5, 19, 22, 10) & (g.c == 0), RAG_D)  # grave-murk inside the ribs round the core
    for sx in (-1, 1):  # shoulder blades binding the arms to the trunk
        g.put(g.ell(cx + sx * 21, 136, cz - 8, 12, 9, 6), BONE_D)
    # collarbones, the neck
    g.put(g.rod((cx - 30, 143, cz), (cx + 30, 143, cz), 3.0), BONE)
    g.put(g.rod((cx, 138, cz - 9), (cx, 152, cz - 2), 7.0), BONE_D)
    # shoulders heaped with skulls
    for sx in (-1, 1):
        sh = (cx + sx * 32, 142, cz)
        g.put(g.ball(sh, 9), BONE_D)
        for k, (ox, oy, oz) in enumerate(((0, 6, 3), (sx * 6, 2, -4), (sx * -5, 4, -6), (sx * 7, -1, 6))):
            skull(g, (sh[0] + ox, sh[1] + oy, sh[2] + oz), 0.8 - k * 0.06, jaw=False)
    # the great skull, crowned in iron with soul gems
    head = (cx, 161, cz + 2)
    skull(g, head, 2.05)
    crown = g.ell(head[0], head[1] + 5, head[2], 12.6, 6, 13.2) & ~g.ell(head[0], head[1] + 5, head[2], 10.6, 11, 11.2) & (y >= head[1] + 4)
    g.put(crown, (96, 96, 102))
    ang = np.arctan2(z - head[2], x - head[0])
    spikes = g.ell(head[0], head[1] + 4, head[2], 11, 20, 11.6) & ~g.ell(head[0], head[1] + 4, head[2], 8.8, 20, 9.4)
    spikes &= (y >= head[1] + 6) & ((y - head[1] - 6) <= 11 * np.abs(np.cos(ang * 3.5)) ** 2)
    g.put(spikes, (96, 96, 102))
    for a in (math.pi / 2, math.pi / 2 - 0.9, math.pi / 2 + 0.9):
        g.put(g.ball((head[0] + math.cos(a) * 10.4, head[1] + 6, head[2] + math.sin(a) * 11), 2.0), SOUL_L if a == math.pi / 2 else SOUL)
    # the arms: +x a great claw, -x ending in a scythe of fused bone
    arms = [((cx - 32, 140, cz), (cx - 42, 108, cz + 2), (cx - 46, 80, cz + 10)),
            ((cx + 32, 140, cz), (cx + 42, 108, cz + 2), (cx + 46, 80, cz + 10))]
    for sh, el, wr in arms:
        bone(g, sh, el, 6.5)
        g.put(g.rod(el, wr, 4.4), BONE)
        g.put(g.rod((el[0] + 3, el[1], el[2] - 2), (wr[0] + 3, wr[1], wr[2] - 2), 2.6), BONE_D)
    # the claw: a palm and long curved fingers
    wr = np.array(arms[1][2])
    g.put(g.ell(wr[0] + 1, wr[1] - 5, wr[2] + 2, 6, 7, 5), BONE)
    for k in (-1, 0, 1, 2):
        f = curve([wr + (k * 3.2 - 1, -9, 4), wr + (k * 3.6 - 1, -20, 8), wr + (k * 4 - 1, -30, 6)], 8)
        tube(g, f, 1.9, 0.8, BONE_D if k % 2 else BONE)
    # the scythe: the forearm grown into a long curved blade, its edge pale
    wl = np.array(arms[0][2])
    g.put(g.ball(tuple(wl), 6.5), BONE_D)
    blade = curve([wl, wl + (-2, -16, 10), wl + (-3, -36, 18), wl + (-3, -54, 16), wl + (-2, -66, 6)], 30)
    for i, p in enumerate(blade):
        t = i / (len(blade) - 1)
        w = 7.5 * (1 - t) + 1.2
        g.put(g.ell(p[0], p[1], p[2], 2.2, 3.4, w), BONE if i % 6 else BONE_D)
        g.put(g.ell(p[0], p[1], p[2] + w * 0.7, 1.4, 3.0, w * 0.35), BONE_L)
    # thousands of bones: a mottle of darker bones over the pale
    mot = hash01(np.floor(x / 3), np.floor(y / 3), np.floor(z / 3))
    for col in (BONE, BONE_D):
        m = g.c == g.col(col)
        g.put(m & (mot < 0.18), BONE_DD if col == BONE_D else BONE_D)
        g.put(m & (mot > 0.9), BONE_L)
    g.write('bone_colossus')
    return g


# --- the elder treant --------------------------------------------------------------------------------------------

BARK, BARK_D, BARK_L = (96, 70, 46), (64, 46, 30), (128, 98, 66)
MOSS, MOSS_D = (88, 120, 52), (60, 88, 36)
LEAF, LEAF_D, LEAF_L = (70, 128, 50), (46, 92, 34), (110, 160, 70)
SAP, SAP_L = (150, 255, 90), (220, 255, 170)
GRANITE, GRANITE_D, GRANITE_L = (118, 116, 112), (84, 82, 80), (150, 148, 142)
RUNE, RUNE_L = (255, 190, 60), (255, 236, 150)
CHITIN, CHITIN_D, CHITIN_L = (48, 40, 50), (30, 24, 32), (84, 72, 88)
ACID, ACID_L = (150, 230, 40), (220, 255, 120)
BELLY, BELLY_D = (150, 118, 84), (112, 86, 60)


def furrows(g, mask, colour, dark):
    """Bark: the voxels of mask in colour, cut by deep vertical furrows that wander a little."""
    x, y, z = g.p
    a = np.arctan2(z - z.mean(), x - x.mean())
    wob = np.sin(y * 0.11 + a * 3.0) * 0.6
    g.put(mask & (g.c == g.col(colour)) & (np.sin(a * 11 + wob) > 0.72), dark)


def elder_treant():
    g = Grid(136, 192, 88)
    cx, cz = 68, 44
    x, y, z = g.p
    # two legs of twisted root, splaying into great feet of roots on the ground
    for sx in (-1, 1):
        hip, knee, ankle = (cx + sx * 15, 84, cz), (cx + sx * 20, 46, cz + 3), (cx + sx * 22, 12, cz)
        g.put(g.rod(ankle, knee, 10.0, 10.5), BARK)
        g.put(g.rod(knee, hip, 11.5, 13.0), BARK)
        g.put(g.ball(knee, 12), BARK_D)
        for k, (ox, oz) in enumerate(((10, 14), (-6, 16), (14, -4), (-10, -10), (2, -14))):
            g.put(g.rod((ankle[0], 10, ankle[2]), (ankle[0] + sx * ox * 1.2, 2.5, ankle[2] + oz), 6.0 - k * 0.4, 2.2), BARK_D)
    # the trunk: a great oak bole, wider at the hips and shoulders, a hollow face in the bark
    trunk = g.ell(cx, 112, cz, 26, 36, 20) | g.ell(cx, 136, cz, 30, 18, 21) | g.rod((cx, 84, cz), (cx, 150, cz), 20)
    g.put(trunk, BARK)
    furrows(g, trunk, BARK, BARK_D)
    g.put(trunk & ~g.ell(cx, 120, cz - 2, 25, 40, 18) & (hash01(np.floor(x / 3), np.floor(y / 3), np.floor(z / 3)) > 0.8), BARK_L)
    # moss on the shoulders and the north side
    g.put(trunk & (z < cz - 12) & (hash01(np.floor(x / 2), np.floor(y / 4), 1) > 0.55), MOSS_D)
    # the face: a brow of bark over two deep eyes glowing with sap, a gnarled mouth
    face = (cx, 142, cz + 18)
    g.put(g.ell(face[0], face[1] + 7, face[2], 19, 4.5, 5), BARK_D)
    for sx in (-1, 1):
        eye = (cx + sx * 8, 140, cz + 19)
        g.put(g.ell(*eye, 4.6, 3.6, 4), BARK_D)
        g.put(g.ell(eye[0], eye[1], eye[2] + 1, 3, 2.4, 3), SAP)
        g.put(g.ball((eye[0], eye[1], eye[2] + 2.4), 1.4), SAP_L)
    g.put(g.ell(cx, 127, cz + 19, 9, 3, 4), BARK_D)
    g.put(g.ell(cx, 127, cz + 20, 6.5, 1.6, 3), SAP)
    # the arms: great boughs from the shoulders, gnarled elbows, hands of branching twigs
    arms = [((cx - 30, 140, cz), (cx - 44, 108, cz + 4), (cx - 48, 78, cz + 12)),
            ((cx + 30, 140, cz), (cx + 44, 108, cz + 4), (cx + 48, 78, cz + 12))]
    for sh, el, wr in arms:
        g.put(g.rod(sh, el, 10.0, 8.5), BARK)
        g.put(g.ball(el, 9.5), BARK_D)
        g.put(g.rod(el, wr, 8.0, 6.5), BARK)
        w = np.array(wr)
        for k in range(5):
            a = (k - 2) * 0.45
            tip = w + (math.sin(a) * 14, -18 + abs(k - 2) * 3, 6 + math.cos(a) * 4)
            f = curve([w, w + (math.sin(a) * 6, -8, 4), tip], 8)
            tube(g, f, 3.4, 1.2, BARK_D if k % 2 else BARK)
    furrows(g, g.box(0, 70, 0, 136, 150, 88) & (np.abs(x - cx) > 30), BARK, BARK_D)
    # the crown: boughs up out of the shoulders into a great canopy of leaves, blossoms of the owner's colour in it
    for k, (ox, oz, top) in enumerate(((-22, -6, 172), (20, -4, 176), (0, -10, 184), (-10, 8, 168), (14, 10, 170))):
        g.put(g.rod((cx + ox * 0.4, 146, cz + oz * 0.3), (cx + ox, top, cz + oz), 6.5 - k * 0.5, 3.0), BARK_D)
    leaf = hash01(np.floor(x / 3), np.floor(y / 3), np.floor(z / 3))
    canopy = (g.ell(cx, 174, cz - 2, 46, 16, 34) | g.ell(cx - 24, 166, cz, 24, 12, 22) | g.ell(cx + 24, 168, cz - 4, 24, 12, 22)
              | g.ell(cx, 184, cz - 4, 28, 8, 22))
    canopy &= (leaf < 0.86) & (y >= 152)
    g.put(canopy, LEAF)
    g.put(canopy & (leaf < 0.3), LEAF_D)
    g.put(canopy & (leaf > 0.74), LEAF_L)
    g.put(canopy & (hash01(np.floor(x / 4), np.floor(y / 4) + 7, np.floor(z / 4)) > 0.95), TEAM)
    # vines hanging from the shoulders, a girdle of the owner's colour bound round the trunk
    for k in range(7):
        vx = cx - 27 + k * 9
        f = curve([(vx, 156, cz + 14 - abs(k - 3) * 3), (vx + 1, 132, cz + 21 - abs(k - 3) * 2), (vx - 1, 112 + (k % 3) * 6, cz + 22 - abs(k - 3) * 2)], 8)
        tube(g, f, 1.4, 1.0, MOSS)
    g.put(g.ell(cx, 96, cz, 25, 3.2, 20.5) & ~g.ell(cx, 96, cz, 22, 4, 17.5), TEAM)
    g.put(g.ell(cx, 93.5, cz, 25, 0.8, 20.5) & ~g.ell(cx, 93.5, cz, 22, 2, 17.5), TEAM_D)
    g.write('elder_treant')
    return g


# --- the rune golem ----------------------------------------------------------------------------------------------

def runes(g, mask, every, colour, light):
    """Rune lines cut into stone and glowing: short strokes on a grid over the mask's skin."""
    x, y, z = g.p
    h = hash01(np.floor(x / every), np.floor(y / every), np.floor(z / every))
    stroke = ((np.abs((y % every) - every / 2) < 1.0) & (h > 0.8)) | ((np.abs((x % every) - every / 2) < 1.0) & (h < 0.1))
    g.put(mask & stroke, colour)
    g.put(mask & stroke & (h > 0.92), light)


def rune_golem():
    g = Grid(132, 176, 84)
    cx, cz = 66, 42
    x, y, z = g.p
    stone = hash01(np.floor(x / 4), np.floor(y / 4), np.floor(z / 4))
    # thick legs of stacked stone, iron bands at the knee and ankle, blocky feet
    for sx in (-1, 1):
        hip, knee, ankle = (cx + sx * 16, 80, cz), (cx + sx * 18, 44, cz + 2), (cx + sx * 19, 12, cz)
        g.put(g.rod(ankle, knee, 11.0, 12.0), GRANITE)
        g.put(g.rod(knee, hip, 13.0, 14.0), GRANITE)
        g.put(g.ell(knee[0], knee[1], knee[2], 14, 5, 14) & ~g.ell(knee[0], knee[1], knee[2], 12, 7, 12), IRON_D)
        g.put(g.ell(ankle[0], ankle[1] + 2, ankle[2], 12.5, 3, 12.5) & ~g.ell(ankle[0], ankle[1] + 2, ankle[2], 10.5, 5, 10.5), IRON_D)
        g.put(g.box(ankle[0] - 12, 0, ankle[2] - 11, ankle[0] + 12, 11, ankle[2] + 17), GRANITE_D)
    # the trunk: a great slab of a chest on a narrower waist, cracks and runes in it, a glowing rune-heart
    g.put(g.ell(cx, 92, cz, 24, 14, 17), GRANITE_D)
    chest = g.box(cx - 34, 104, cz - 20, cx + 34, 146, cz + 20) & g.ell(cx, 124, cz, 44, 32, 26)
    g.put(chest, GRANITE)
    g.put(chest & (stone < 0.25), GRANITE_D)
    g.put(chest & (stone > 0.85), GRANITE_L)
    g.put(g.ell(cx, 124, cz, 46, 34, 22) & ~g.ell(cx, 124, cz, 44, 30, 21) & (np.abs(y - 112) < 3), IRON_D)  # an iron band
    heart = g.ell(cx, 128, cz + 19, 7, 8, 4)
    g.put(heart, RUNE)
    g.put(g.ell(cx, 128, cz + 20, 3.5, 4, 3), RUNE_L)
    runes(g, chest & ~g.ell(cx, 124, cz, 42, 30, 24), 9, RUNE, RUNE_L)
    # the head: a squat block sunk between the shoulders, a heavy brow, two glowing eyes
    head = g.box(cx - 13, 146, cz - 10, cx + 13, 166, cz + 14) & g.ell(cx, 156, cz + 2, 17, 14, 16)
    g.put(head, GRANITE)
    g.put(g.box(cx - 14, 158, cz + 8, cx + 14, 163, cz + 16) & g.ell(cx, 156, cz + 2, 18, 15, 17), GRANITE_D)
    for sx in (-1, 1):
        g.put(g.box(cx + sx * 7 - 3, 153, cz + 12, cx + sx * 7 + 3, 157, cz + 16), RUNE)
        g.put(g.box(cx + sx * 7 - 1.2, 154, cz + 13, cx + sx * 7 + 1.2, 156, cz + 16.5), RUNE_L)
    g.put(g.box(cx - 3, 164, cz - 4, cx + 3, 170, cz + 8), RUNE)  # a crest rune
    # great shoulders of boulders, banner of the owner's colour hung from one
    for sx in (-1, 1):
        sh = (cx + sx * 38, 140, cz)
        g.put(g.ell(*sh, 15, 13, 15), GRANITE)
        g.put(g.ell(*sh, 15, 13, 15) & (stone < 0.3), GRANITE_D)
        g.put(g.ell(sh[0], sh[1] + 2, sh[2], 16, 3, 16) & ~g.ell(sh[0], sh[1] + 2, sh[2], 14, 5, 14), IRON_D)
    flag = g.box(cx - 12, 92, cz + 17, cx + 12, 108, cz + 20) | (g.box(cx - 9, 80, cz + 17, cx + 9, 92, cz + 20) & (np.abs(x - cx) > (92 - y) * 0.6))
    g.put(flag, TEAM)
    g.put(flag & ((y > 105) | (np.abs(np.abs(x - cx) - 10) < 1.2)), TEAM_D)
    # the arms: thick stone, iron-banded wrists, huge fists near the knees
    arms = [((cx - 38, 136, cz), (cx - 46, 106, cz + 2), (cx - 48, 76, cz + 8)),
            ((cx + 38, 136, cz), (cx + 46, 106, cz + 2), (cx + 48, 76, cz + 8))]
    for sh, el, wr in arms:
        g.put(g.rod(sh, el, 11.0, 10.0), GRANITE)
        g.put(g.ball(el, 11), GRANITE_D)
        g.put(g.rod(el, wr, 10.5, 11.5), GRANITE)
        g.put(g.ell(wr[0], wr[1] + 6, wr[2], 13, 3, 13) & ~g.ell(wr[0], wr[1] + 6, wr[2], 11.5, 5, 11.5), IRON_D)
        g.put(g.box(wr[0] - 11, wr[1] - 20, wr[2] - 10, wr[0] + 11, wr[1] + 2, wr[2] + 12), GRANITE_D)
        g.put(g.box(wr[0] - 11.5, wr[1] - 12, wr[2] + 12, wr[0] + 11.5, wr[1] - 9, wr[2] + 12.5), RUNE)  # a rune line across the knuckles
    # cracks: dark lines wandering over the stone
    crack = (np.abs(np.sin(x * 0.21 + np.sin(y * 0.13) * 2) + np.cos(z * 0.17 + y * 0.05)) < 0.06)
    for col in (GRANITE, GRANITE_D):
        g.put((g.c == g.col(col)) & crack, IRON_DD)
    g.write('rune_golem')
    return g


# --- the brood mother --------------------------------------------------------------------------------------------

def brood_mother():
    g = Grid(150, 116, 214)
    cx = 75
    x, y, z = g.p
    shell = hash01(np.floor(x / 3), np.floor(y / 3), np.floor(z / 3))
    # six legs, each a thigh up and out from the thorax and a shin down to a hooked foot
    for sx in (-1, 1):
        for k, lz in enumerate((132, 112, 92)):
            hip = (cx + sx * 16, 54, lz)
            knee = (cx + sx * 50, 84 - k * 4, lz + (k - 1) * 18)
            foot = (cx + sx * 66, 3, lz + (k - 1) * 34)
            g.put(g.rod(hip, knee, 9.0, 7.0), CHITIN)
            g.put(g.ball(knee, 8.0), CHITIN_L)
            g.put(g.rod(knee, foot, 7.0, 3.0), CHITIN_D)
            g.put(g.rod(foot, (foot[0] + sx * 3, 1.5, foot[2] + 5), 2.0, 1.0), CHITIN_L)
    # the thorax: an armoured hump, plates edged pale
    thorax = g.ell(cx, 56, 114, 24, 22, 34)
    g.put(thorax, CHITIN)
    g.put(thorax & ((np.floor(z) % 11) < 1.6), CHITIN_L)
    g.put(thorax & (shell > 0.88), CHITIN_L)
    # the abdomen: a vast swollen sac trailing behind, banded plates on top, a pale soft belly, glowing egg-sacs
    ab = g.ell(cx, 52, 52, 38, 34, 52)
    g.put(ab, BELLY)
    g.put(ab & (shell < 0.3), BELLY_D)
    top = ab & (y > 40 + np.abs(x - cx) * 0.25)
    g.put(top, CHITIN)
    g.put(top & ((np.floor(z) % 12) < 2), CHITIN_L)
    for k, (ox, oy, oz) in enumerate(((-24, 46, 54), (24, 46, 54), (-18, 36, 28), (18, 36, 28), (0, 30, 60), (-28, 54, 72), (28, 54, 72))):
        g.put(g.ell(cx + ox, oy, oz, 7, 6, 8) & (g.c > 0) | g.ell(cx + ox * 1.06, oy, oz, 6, 5, 7), ACID)
        g.put(g.ball((cx + ox * 1.08, oy, oz), 2.6), ACID_L)
    g.put(g.ell(cx, 46, 4, 10, 10, 6), CHITIN_D)  # the ovipositor
    # spines along the back, banners of the owner's colour stretched between the two tallest
    for k in range(7):
        zz = 30 + k * 16
        top_y = 86 + 6 * math.sin(k / 6 * math.pi)
        g.put(g.rod((cx, 70 if zz > 100 else 82, zz), (cx, top_y + 14, zz - 6), 3.2, 1.0), CHITIN_D)
        for sx in (-1, 1):
            g.put(g.rod((cx + sx * 16, 66 if zz > 100 else 78, zz), (cx + sx * 24, top_y + 4, zz - 6), 2.4, 0.8), CHITIN_D)
    cloth = g.box(cx - 1, 84, 60, cx + 1, 100, 92)
    g.put(cloth & (y < 84 + (z - 60) * 0.1 + 14), TEAM)
    g.put(cloth & (y < 88), TEAM_D)
    # the head: a broad armoured skull, clusters of glowing eyes, great sickle mandibles, antennae
    head = g.ell(cx, 60, 160, 25, 21, 22)
    g.put(head, CHITIN)
    g.put(head & (shell > 0.82), CHITIN_L)
    g.put(g.ell(cx, 72, 152, 22, 6, 16) & (y > 68), CHITIN_D)  # a crest
    for sx in (-1, 1):
        for k, (ox, oy) in enumerate(((7, 66), (12, 62), (5, 60), (13, 68))):
            g.put(g.ball((cx + sx * ox, oy, 173 - abs(ox) * 0.25), 2.4 - k * 0.2), ACID)
        g.put(g.ball((cx + sx * 7, 66, 175), 1.2), ACID_L)
        mand = curve([(cx + sx * 10, 52, 170), (cx + sx * 22, 46, 186), (cx + sx * 16, 42, 204), (cx + sx * 4, 44, 210)], 16)
        tube(g, mand, 5.0, 1.0, CHITIN_D)
        for p in mand[6:12]:
            g.put(g.ball((p[0] - sx * 3, p[1] + 1, p[2]), 1.5), BONE)  # teeth on the inner edge
        ant = curve([(cx + sx * 6, 74, 168), (cx + sx * 16, 96, 182), (cx + sx * 26, 104, 200)], 14)
        tube(g, ant, 1.6, 0.8, CHITIN_D)
    # dripping acid from the jaws
    g.put(g.rod((cx, 46, 176), (cx, 28, 178), 2.0, 0.8), ACID)
    g.write('brood_mother')
    return g


MAKERS = {'iron_colossus': iron_colossus, 'war_mammoth': war_mammoth, 'bone_colossus': bone_colossus,
          'elder_treant': elder_treant, 'rune_golem': rune_golem, 'brood_mother': brood_mother}

if __name__ == '__main__':
    args = sys.argv[1:]
    prev = next((a.split('=', 1)[1] for a in args if a.startswith('--preview=')), None)
    names = [a for a in args if not a.startswith('--')] or list(MAKERS)
    grids = [MAKERS[n]() for n in names]
    if prev:
        preview(prev, grids)
