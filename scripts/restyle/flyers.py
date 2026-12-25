"""The players' flyers (see "Flyers" under Combat in docs/rules.md): the glider and the Orcs' skyreaver, sculpted here voxel
by voxel at the Meshy models' scale with mounts.py's Painter, the way the harpy is (harpy.py). No Meshy model: Meshy's
credits had run out when they came in (2026-12-23), so these stand in until one is made.

Both stand as the Meshy people stand, facing +z, their wings a sheet hanging behind each arm from the shoulder to the
knee, so the arm carries it (scripts/rig-lowpoly.py gives thin things to the part they hang from) and it opens into a
wing when the arm is spread out level (the flying pose in game/scripts/Detail/DetailedUnits.Skeleton.cs, Flap).

  glider     a lean scout in a padded leather cap and brass goggles, a tunic in the owner's colour, belted, brown
             breeches and boots; wings of oiled cream canvas stretched on cane spars, a stripe of the owner's colour
             along each.
  skyreaver  a big orc, green skin, tusks, red eyes, a black topknot, a harness of hide straps and bone over a bare
             chest, a loincloth in the owner's colour, fur boots; bat wings of stitched dark hide on long bone spars,
             ragged at the edge, and a crude iron cleaver in the right fist.

Writes game/models/lowpoly/{glider,skyreaver}.vox.gz; then scripts/voxel-lowpoly.py glider skyreaver makes their
meshes and scripts/rig-lowpoly.py glider skyreaver their rigs. Run: python3 scripts/restyle/flyers.py [SHEET.png]
"""
import os, sys
sys.dont_write_bytecode = True
import math
import numpy as np
import kb
from mounts import blank, Painter

LOW = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models', 'lowpoly') + os.sep

TEAM, TEAM_D = (200, 0, 200), (150, 0, 150)      # the owner's colour (green 0, red equal to blue)
SKIN, SKIN_D, SKIN_L = (222, 170, 136), (190, 140, 112), (236, 190, 160)
LEATHER, LEATHER_D, LEATHER_L = (112, 76, 46), (82, 54, 32), (140, 98, 62)
CLOTH, CLOTH_D = (96, 76, 58), (70, 54, 40)
CANVAS, CANVAS_D, CANVAS_L = (226, 212, 176), (196, 180, 142), (240, 230, 204)
CANE, CANE_D = (150, 112, 58), (118, 86, 40)
BRASS, GLASS = (204, 164, 70), (120, 170, 190)
BOOT, BOOT_D = (70, 50, 36), (50, 36, 26)
ORC, ORC_D, ORC_L = (118, 150, 66), (90, 118, 50), (140, 170, 84)
HIDE, HIDE_D, HIDE_L = (74, 58, 50), (52, 40, 36), (98, 78, 66)
BONE, BONE_D = (226, 214, 184), (184, 168, 132)
FUR, FUR_D = (104, 86, 66), (76, 62, 48)
HAIR = (34, 30, 30)
IRON, IRON_D = (110, 114, 122), (76, 78, 86)
ORC_EYE = (255, 60, 30)   # glows (voxel-lowpoly.py MODELS)
MOUTH = (90, 50, 44)


def put1(m, x, y, z, col):
    X, Y, Z = m.shape
    x, y, z = int(x), int(y), int(z)
    if 0 <= x < X and 0 <= y < Y and 0 <= z < Z: m.c[x, y, z] = m.colour(col)


def wing(m, P, pts, widths, base, dark, light, edge, spar, band=None, ragged=False, thick=2.0, out=0.0, rib=12):
    """A wing hanging behind the line through pts (shoulder, elbow, wrist, tip), each point's width its depth backwards
    (-z) and a little down: the skin or canvas in base, a spar along the arm's line and a few running back across it
    (spar), the far edge in edge (ragged: scalloped between the spars, as a bat's), a band of colour along the leading
    edge if band is given; a spar every `rib` half-voxels along the arm."""
    X, Y, Z = m.shape
    for seg, (a, b, wa, wb) in enumerate(zip(pts, pts[1:], widths, widths[1:])):
        a, b = np.array(a, float), np.array(b, float)
        L = max(1, int(np.linalg.norm(b - a) * 2))
        for k in range(L + 1):
            t = k / L
            p = a + (b - a) * t
            w = wa + (wb - wa) * t
            on_rib = (k % rib) == 0
            if ragged: w *= 0.82 + 0.18 * abs(math.cos(k / 7 * math.pi))
            for d in np.arange(0, w, 0.5):
                for s in np.arange(-thick / 2, thick / 2, 0.5):
                    x, y, z = p[0] + s + out, p[1] - d * 0.3, p[2] - d
                    xi, yi, zi = int(x), int(y), int(z)
                    if not (0 <= xi < X and 0 <= yi < Y and 0 <= zi < Z): continue
                    if d < 1.2 or on_rib: P.put(xi, yi, zi, *spar)
                    elif band is not None and d < 3.2: P.put(xi, yi, zi, band, None)
                    elif d > w - 1.4: P.put(xi, yi, zi, edge, None)
                    else: P.put(xi, yi, zi, base, dark, light)


def person(m, P, cx, cz, k, skin, legs, boots, body, arms):
    """A person standing at the Meshy scale, k times as broad: legs, hips, body, neck, head; returns (shoulder, elbow,
    wrist) on each side. legs, boots, body are (base, dark[, light]) colours; arms the upper arm's."""
    for sd in (-1, 1):
        hx = cx + sd * 3.6 * k
        P.limb((hx, 29, cz), (hx + sd * 0.4, 16, cz + 0.8), 3.2 * k, 2.6 * k, *legs)
        P.limb((hx + sd * 0.4, 16, cz + 0.8), (hx + sd * 0.4, 5, cz), 2.5 * k, 2.3 * k, *boots)
        P.ellipsoid((hx + sd * 0.4, 2.2, cz + 1.4), (2.6 * k, 2.2, 3.6), *boots)
    P.ellipsoid((cx, 30, cz), (6.4 * k, 4.4, 4.4 * k), *legs)
    P.ellipsoid((cx, 37, cz), (5.8 * k, 5, 4 * k), *body)
    P.ellipsoid((cx, 43, cz), (6.8 * k, 5, 4.3 * k), *body)
    P.limb((cx, 47, cz), (cx, 50.5, cz + 0.5), 2.3 * k, 2.1 * k, skin[0], skin[1])
    sides = {}
    for sd in (-1, 1):
        sh, el, wr = (cx + sd * 8 * k, 45, cz), (cx + sd * 10.8 * k, 37, cz - 0.5), (cx + sd * 12 * k, 29, cz + 0.5)
        P.ellipsoid(sh, (2.6 * k, 2.6, 2.6 * k), *arms)
        P.limb(sh, el, 2.1 * k, 1.8 * k, *arms)
        P.limb(el, wr, 1.8 * k, 1.5 * k, *arms)
        P.ellipsoid((wr[0], wr[1] - 1.6, wr[2]), (1.6 * k, 1.9, 1.6 * k), skin[0], skin[1])
        sides[sd] = (sh, el, wr)
    return sides


def glider():
    X, Y, Z = 64, 70, 44
    m = blank(X, Y, Z)
    P = Painter(m, 211)
    cx, cz = X // 2, 26
    arm = person(m, P, cx, cz, 1.0, (SKIN, SKIN_D, SKIN_L), (CLOTH, CLOTH_D), (BOOT, BOOT_D), (TEAM, TEAM_D), (TEAM, TEAM_D))
    # a broad belt with a pouch, cuffs of leather on the forearms, a harness strap across the chest
    for x in range(cx - 7, cx + 8):
        for z in range(cz - 5, cz + 6):
            if m.c[x, 33, z] or m.c[x, 34, z]:
                P.put(x, 33, z, LEATHER_D); P.put(x, 34, z, LEATHER_D)
    P.ellipsoid((cx + 4, 32, cz + 4), (2, 2, 1.4), LEATHER, LEATHER_D)
    P.put(cx, 34, cz + 4.5, BRASS)
    for t in np.arange(0, 1, 0.05):
        x, y = cx - 6 + 12 * t, 46 - 10 * t
        for dz in (4, 4.6):
            P.put(x, y, cz + dz, LEATHER, LEATHER_D)
    for sd in (-1, 1):
        sh, el, wr = arm[sd]
        P.limb(el, wr, 2.0, 1.8, LEATHER, LEATHER_D, LEATHER_L)
    # the head: a padded leather cap with flaps, brass goggles pushed up on it, a cheerful face
    P.ellipsoid((cx, 54.5, cz + 0.5), (4, 4.6, 4.1), SKIN, SKIN_D, SKIN_L)
    P.ellipsoid((cx, 57, cz - 0.3), (4.6, 3.4, 4.6), LEATHER, LEATHER_D, LEATHER_L)
    for sd in (-1, 1):
        P.limb((cx + sd * 3.8, 56, cz + 0.5), (cx + sd * 3.9, 51.5, cz + 1), 1.3, 1.1, LEATHER, LEATHER_D)
        P.ellipsoid((cx + sd * 1.8, 58.2, cz + 4.2), (1.5, 1.3, 0.9), BRASS)
        put1(m, cx + sd * 1.8, 58.2, cz + 4.9, GLASS)
        put1(m, cx + sd * 1.6 - (1 if sd > 0 else 0), 55, cz + 4.4, (40, 30, 26))   # eyes
    for x in range(cx - 4, cx + 5): put1(m, x, 58.2, cz + 3.6, LEATHER_D)          # the goggles' strap
    for x in range(cx - 1, cx + 1): put1(m, x, 52.3, cz + 4.2, MOUTH)
    # the wings: oiled canvas on cane spars behind each arm, from the shoulder to below the knee, the owner's stripe along
    # the leading edge
    for sd in (-1, 1):
        sh, el, wr = arm[sd]
        tip = (cx + sd * 13.5, 12, cz - 3)
        wing(m, P, [(sh[0] + sd, sh[1] - 1, sh[2] - 2), (el[0], el[1], el[2] - 2), (wr[0], wr[1], wr[2] - 2), tip],
             [6, 11, 14, 6], CANVAS, CANVAS_D, CANVAS_L, CANVAS_D, (CANE, CANE_D), band=TEAM, thick=1.6, out=sd * 1.2)
    return m


def skyreaver():
    X, Y, Z = 72, 72, 46
    m = blank(X, Y, Z)
    P = Painter(m, 307)
    cx, cz = X // 2, 27
    k = 1.18
    arm = person(m, P, cx, cz, k, (ORC, ORC_D, ORC_L), (HIDE, HIDE_D, HIDE_L), (FUR, FUR_D), (ORC, ORC_D, ORC_L), (ORC, ORC_D, ORC_L))
    # a loincloth in the owner's colour, hanging front and back over the hide breeches; a belt of hide with a bone buckle
    for sz in (1, -1):
        for y in range(20, 30):
            for x in range(cx - 4, cx + 5):
                z = cz + sz * (5.6 - (30 - y) * 0.05)
                P.put(x, y, z, TEAM, TEAM_D)
    for x in range(cx - 8, cx + 9):
        for z in range(cz - 6, cz + 7):
            if m.c[x, 32, z] or m.c[x, 33, z]:
                P.put(x, 32, z, HIDE_D); P.put(x, 33, z, HIDE_D)
    P.ellipsoid((cx, 32.5, cz + 5.5), (1.6, 1.4, 0.8), BONE, BONE_D)
    # the harness: two hide straps crossing the bare chest and back, bone studs, a bone pauldron on each shoulder
    for t in np.arange(0, 1, 0.04):
        for sd in (-1, 1):
            x, y = cx + sd * (7 - 14 * t), 46 - 12 * t
            for dz in (5.2, -5.2):
                P.put(x, y, cz + dz, HIDE, HIDE_D)
    for sd in (-1, 1):
        sh, el, wr = arm[sd]
        P.ellipsoid((sh[0], sh[1] + 1.2, sh[2]), (3.4, 2.2, 3.4), BONE, BONE_D)
        P.limb(el, wr, 2.4, 2.1, HIDE, HIDE_D)   # hide bracers
    # the head: green, heavy-browed, tusks up from the jaw, red eyes, pointed ears, a black topknot
    hy = 54.5
    P.ellipsoid((cx, hy, cz + 0.6), (4.6, 5, 4.6), ORC, ORC_D, ORC_L)
    P.ellipsoid((cx, hy - 2.6, cz + 2.6), (3.4, 2.4, 2.6), ORC, ORC_D)                 # jaw
    for sd in (-1, 1):
        put1(m, cx + sd * 1.8 - (1 if sd > 0 else 0), hy + 0.6, cz + 5.0, ORC_EYE)
        P.put(cx + sd * 2, hy + 1.8, cz + 4.6, ORC_D)                                   # brow
        P.limb((cx + sd * 1.9, hy - 3, cz + 4.4), (cx + sd * 2.1, hy - 0.8, cz + 5), 0.7, 0.5, BONE)   # tusks
        P.limb((cx + sd * 4.2, hy + 0.5, cz), (cx + sd * 7, hy + 2.5, cz - 1), 1.1, 0.5, ORC, ORC_D)   # ears
    for x in range(cx - 2, cx + 2): put1(m, x, hy - 3.2, cz + 4.8, MOUTH)
    P.ellipsoid((cx, hy + 4.4, cz - 0.8), (2, 1.6, 2), HAIR)
    P.limb((cx, hy + 5, cz - 1), (cx, hy + 1, cz - 6.5), 1.3, 0.8, HAIR)
    # the cleaver in the right fist (+x side): a short haft, a broad iron blade forward and down
    sh, el, wr = arm[1]
    gx, gy, gz = wr[0], wr[1] - 1.6, wr[2]
    P.limb((gx, gy + 2.5, gz - 0.5), (gx, gy - 3, gz + 0.5), 0.8, 0.8, LEATHER_D)
    for y in range(int(gy - 11), int(gy - 2)):
        for z in range(int(gz), int(gz + 6 - max(0, (gy - 5 - y)) * 0.25)):
            for dx in (0, 0.5):
                P.put(gx + dx, y, z, IRON, IRON_D)
    # the wings: stitched dark hide on long bone spars, ragged between the spars, from the shoulder to the knee
    for sd in (-1, 1):
        sh, el, wr = arm[sd]
        tip = (cx + sd * 16, 13, cz - 4)
        wing(m, P, [(sh[0] + sd, sh[1] - 1, sh[2] - 2.5), (el[0], el[1], el[2] - 2.5), (wr[0], wr[1], wr[2] - 2.5), tip],
             [7, 13, 16, 7], HIDE, HIDE_D, HIDE_L, HIDE_D, (BONE, BONE_D), ragged=True, thick=1.8, out=sd * 1.4)
    return m


FLYERS = {'glider': glider, 'skyreaver': skyreaver}

if __name__ == '__main__':
    from mounts import kb_trim
    made = []
    for name, make in FLYERS.items():
        m = kb_trim(make())
        m.save(LOW + name + '.vox.gz')
        print(name, m.shape)
        made.append((name, m))
    if len(sys.argv) > 1:
        kb.sheet(made, sys.argv[1], sides=('front', 'left', 'back'), scale=5)
