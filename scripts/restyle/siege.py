"""The siege engines restyled (issue #303): the catapult and the battering ram, shared by every faction.

Sculpted voxel by voxel at the Meshy models' own scale (a thirty-second of a block) and in their noisy, hand-painted
way (mounts.py's Painter): chunky planked timbers, iron-shod spoked wheels, rope lashings and riveted iron fittings,
in the same browns and iron greys as Sawyer's worker and foreman. Both face +z (forward).

Unlike the people, a siege engine keeps its owner's colour: voxels painted in the magenta TEAM tones (green 0, red
equal to blue) are drawn in the owner's colour by the game (Sculpted.Imported.cs, `team: true`), red giving the shade.
Run through build.py.
"""
import math
import numpy as np
import kb
from mounts import blank, Painter, _noise
from monsters import vlimb, vball

WOOD, WOOD_D, WOOD_L = (128, 84, 44), (88, 56, 30), (156, 108, 62)
BEAM, BEAM_D, BEAM_L = (106, 70, 38), (74, 48, 26), (134, 92, 52)
IRON, IRON_D, IRON_L = (104, 108, 118), (70, 72, 80), (146, 150, 160)
ROPE, ROPE_D = (176, 146, 96), (132, 106, 66)
LEATHER, LEATHER_D = (112, 74, 42), (82, 54, 30)
HIDE, HIDE_D, HIDE_L = (150, 112, 74), (112, 80, 50), (178, 140, 98)
STITCH = (70, 48, 30)
STONE, STONE_D, STONE_L = (132, 128, 120), (98, 94, 88), (164, 160, 150)
# The owner's colour, in three shades (red is the shade, see the module notes)
TEAM, TEAM_D, TEAM_DD = (255, 0, 255), (200, 0, 200), (150, 0, 150)


def team(m, x0, y0, z0, x1, y1, z1, dark=False, only_full=False):
    """A box in the owner's colour, with a little of the Painter's speckle in its shade."""
    X, Y, Z = m.shape
    for x in range(max(0, x0), min(X, x1 + 1)):
        for y in range(max(0, y0), min(Y, y1 + 1)):
            for z in range(max(0, z0), min(Z, z1 + 1)):
                if only_full and not m.c[x, y, z]: continue
                r = _noise(x // 2, y // 2, z // 2, 41)
                col = (TEAM_D if r < 0.2 else TEAM) if not dark else (TEAM_DD if r < 0.2 else TEAM_D)
                m.c[x, y, z] = m.colour(col)


def timber(m, P, x0, y0, z0, x1, y1, z1, along, base=BEAM, dark=BEAM_D, light=BEAM_L, seams=0):
    """A squared beam or a board: grain streaks along its length (`along` 0, 1 or 2 for x, y or z), and with `seams`
    a dark line every that many voxels across it, so a wide board reads as planks."""
    X, Y, Z = m.shape
    for x in range(max(0, x0), min(X, x1 + 1)):
        for y in range(max(0, y0), min(Y, y1 + 1)):
            for z in range(max(0, z0), min(Z, z1 + 1)):
                p = (x, y, z)
                # grain: noise constant along the beam, so streaks run its length
                q = [c for i, c in enumerate(p) if i != along]
                g = _noise(q[0], q[1], along * 7, 5)
                col = dark if g < 0.18 else light if g > 0.86 else base
                if seams:
                    across = [c - o for i, (c, o) in enumerate(zip(p, (x0, y0, z0))) if i != along]
                    if any(a % seams == seams - 1 for a in across[:1]): col = dark
                P.put(x, y, z, col)
    return m


def rivets(m, pts, col=IRON_L):
    for p in pts:
        x, y, z = p
        if 0 <= x < m.shape[0] and 0 <= y < m.shape[1] and 0 <= z < m.shape[2]:
            m.c[x, y, z] = m.colour(col)


def wheel(m, P, x0, x1, cy, cz, r):
    """A spoked wheel in the y-z plane, x0..x1 thick: an iron tyre, a wooden felloe, eight spokes and an iron hub."""
    for x in range(x0, x1 + 1):
        for y in range(int(cy - r) - 1, int(cy + r) + 2):
            for z in range(int(cz - r) - 1, int(cz + r) + 2):
                dy, dz = y + 0.5 - cy, z + 0.5 - cz
                d = math.hypot(dy, dz)
                if d > r: continue
                outer = x in (x0, x1)
                if d > r - 1.6: P.put(x, y, z, IRON, IRON_D, IRON_L)                    # tyre
                elif d > r - 4: P.put(x, y, z, WOOD, WOOD_D, WOOD_L)                    # felloe
                elif d < 3.2: P.put(x, y, z, IRON_D if d < 1.5 else IRON, None, IRON_L)  # hub
                else:
                    a = math.atan2(dy, dz) % (math.pi / 4)
                    if min(a, math.pi / 4 - a) * d < 1.3 and (outer or x == (x0 + x1) // 2):
                        P.put(x, y, z, BEAM, BEAM_D)                                     # spokes
    # the hub's cap sticks out a voxel, riveted
    for y in range(int(cy) - 1, int(cy) + 1):
        for z in range(int(cz) - 1, int(cz) + 1):
            for x in (x0 - 1, x1 + 1):
                if 0 <= x < m.shape[0]: P.put(x, y, z, IRON_D)


def rope_wrap(m, P, x0, x1, cy, cz, r, axis_turns=3):
    """A bundle of twisted rope round an axle along x: ridges spiral round it."""
    for x in range(x0, x1 + 1):
        for y in range(int(cy - r) - 1, int(cy + r) + 2):
            for z in range(int(cz - r) - 1, int(cz + r) + 2):
                dy, dz = y + 0.5 - cy, z + 0.5 - cz
                if dy * dy + dz * dz > r * r: continue
                a = math.atan2(dy, dz)
                twist = (a / (2 * math.pi) * axis_turns + x / 3.0) % 1
                P.put(x, y, z, ROPE_D if twist < 0.3 else ROPE)


def stone(m, P, c, r, seed=0):
    """A rough stone: a ball with a few knocked-off faces."""
    cx, cy, cz = c
    for x in range(int(cx - r) - 1, int(cx + r) + 2):
        for y in range(int(cy - r) - 1, int(cy + r) + 2):
            for z in range(int(cz - r) - 1, int(cz + r) + 2):
                dx, dy, dz = x + 0.5 - cx, y + 0.5 - cy, z + 0.5 - cz
                rr = r * (0.86 + 0.2 * _noise(int(dx > 0) + 2 * int(dy > 0) + 4 * int(dz > 0), seed, 0, 9))
                if dx * dx + dy * dy + dz * dz <= rr * rr:
                    P.put(x, y, z, STONE, STONE_D, STONE_L)


def catapult():
    """A wooden catapult (an onager) on four iron-shod wheels: a heavy planked frame, a twisted-rope torsion bundle
    the arm pivots in, the arm drawn back with a stone in its sling cup, an A-frame with a padded stop bar it strikes,
    the frame's side boards in its owner's colour, a pennant on the A-frame and spare stones in a crate at the back."""
    X, Y, Z = 52, 66, 88
    m = blank(X, Y, Z)
    P = Painter(m, seed=23)
    cx = X // 2
    # the frame: two long side rails, cross beams at the front, middle and back
    timber(m, P, 9, 10, 6, 14, 15, 81, 2)
    timber(m, P, 37, 10, 6, 42, 15, 81, 2)
    for z0 in (6, 40, 76):
        timber(m, P, 15, 11, z0, 36, 14, z0 + 5, 0)
    # a planked bed over the back half, where the arm lies
    timber(m, P, 15, 14, 12, 36, 15, 39, 2, WOOD, WOOD_D, WOOD_L, seams=4)
    # axles and wheels
    for wz in (18, 68):
        for x in range(4, 48): P.put(x, 10, wz, IRON_D); P.put(x, 9, wz, IRON_D)
        wheel(m, P, 3, 7, 10, wz, 10.5)
        wheel(m, P, 44, 48, 10, wz, 10.5)
    # side boards in the owner's colour along the rails' outsides, between the wheels, banded in iron
    team(m, 8, 9, 30, 8, 18, 56)
    team(m, 43, 9, 30, 43, 18, 56)
    for z in (30, 43, 56):
        for y in range(9, 19): P.put(8, y, z, IRON_D); P.put(43, y, z, IRON_D)
    for z in (6, 81):
        for y in (10, 15): rivets(m, [(8, y, z), (43, y, z)])
    # iron corner straps on the rails, riveted
    for z0 in (6, 76):
        for x0, x1 in ((9, 14), (37, 42)):
            for x in range(x0, x1 + 1):
                for y in (10, 15): P.put(x, y, z0 + 2, IRON); P.put(x, y, z0 + 3, IRON_D)
    # the A-frame: two posts up from the rails at the front of the bed, braced back and forward, the stop bar on top
    for x0 in (10, 37):
        timber(m, P, x0, 16, 50, x0 + 4, 50, 54, 1)
        vlimb(m, P, (x0 + 2.5, 16, 70), (x0 + 2.5, 40, 54), 2.0, 2.0, BEAM, BEAM_D, BEAM_L)  # forward braces
        vlimb(m, P, (x0 + 2.5, 16, 36), (x0 + 2.5, 34, 50), 1.8, 1.8, BEAM, BEAM_D, BEAM_L)  # back braces
    timber(m, P, 10, 46, 49, 41, 51, 55, 0)                                    # the stop bar
    for x in range(15, 37):                                                    # its padding: a leather bolster
        for y in range(44, 47):
            for z in range(46, 50): P.put(x, y, z, LEATHER, LEATHER_D)
    for x in range(15, 37, 4):
        for y in range(44, 52): P.put(x, y, 45, ROPE_D)                         # roped on
    for x0 in (10, 37):                                                        # iron caps on the posts
        for x in range(x0, x0 + 5):
            for z in range(50, 55): P.put(x, 51, z, IRON, IRON_D)
    # the torsion bundle between the rails at the back of the A-frame, iron ratchet wheels at each end
    rope_wrap(m, P, 15, 36, 20, 42, 5.2)
    for x in (13, 14, 37, 38):
        for y in range(13, 28):
            for z in range(35, 50):
                if (y + 0.5 - 20) ** 2 + (z + 0.5 - 42) ** 2 <= 49:
                    d = math.hypot(y + 0.5 - 20, z + 0.5 - 42)
                    P.put(x, y, z, IRON_D if d > 5.8 or d < 1.5 else IRON, None, IRON_L)
    # the arm, drawn back from the bundle and resting on the bed, iron-banded, with a sling cup at its end
    vlimb(m, P, (cx, 21, 44), (cx, 19, 13), 2.6, 2.2, BEAM, BEAM_D, BEAM_L)
    for z in (36, 28, 20):
        for x in range(cx - 3, cx + 3):
            for y in range(16, 24):
                if (x + 0.5 - cx) ** 2 + (y + 0.5 - (19 + (z - 13) * 2 / 31)) ** 2 <= 10.5: P.put(x, y, z, IRON_D)
    # the cup: an iron-bound leather bowl
    for x in range(cx - 6, cx + 6):
        for y in range(17, 27):
            for z in range(3, 16):
                dx, dy, dz = x + 0.5 - cx, y + 0.5 - 25, z + 0.5 - 9
                d = math.sqrt(dx * dx + dy * dy * 1.2 + dz * dz)
                if 4.4 < d <= 6.3 and dy < 1.5:
                    P.put(x, y, z, IRON if dy > 0 else LEATHER, IRON_D if dy > 0 else LEATHER_D)
    stone(m, P, (cx, 25.5, 9), 4.6, seed=1)                                    # and its stone
    # spare stones in a slatted crate on the front of the frame
    timber(m, P, 16, 15, 60, 35, 15, 74, 0, WOOD, WOOD_D, WOOD_L)
    for x0, x1, z0, z1 in ((16, 35, 60, 60), (16, 35, 74, 74), (16, 16, 60, 74), (35, 35, 60, 74)):
        timber(m, P, x0, 16, z0, x1, 21, z1, 0 if z0 == z1 else 2, WOOD, WOOD_D, WOOD_L)
    for y in range(16, 22, 2):
        for x in range(16, 36):
            if m.c[x, y, 60]: m.c[x, y, 60] = 0
    for i, (sx, sz) in enumerate(((21, 65), (30, 66), (25, 70), (21, 71), (30, 71))):
        stone(m, P, (sx + 0.5, 20 + (i % 2), sz), 3.4, seed=i + 3)
    stone(m, P, (25.5, 24, 67.5), 3.2, seed=9)
    # a pennant in the owner's colour on a pole at the top of the left post
    for y in range(51, 64): P.put(12, y, 52, BEAM_D)
    for y in range(56, 63):
        for z in range(53, 53 + (63 - y) + 4):
            team(m, 12, y, z, 12, y, z, dark=(y == 56))
    P.put(12, 64, 52, IRON_L)
    return m


def battering_ram():
    """A battering ram: an iron-headed log slung on chains from the ridge beam of a long shed on four wheels, its
    pitched roof of stitched wet hides (against fire), the ridge and eaves in its owner's colour, a shield in the
    owner's colour on the front gable."""
    X, Y, Z = 54, 64, 100
    m = blank(X, Y, Z)
    P = Painter(m, seed=31)
    cx = X / 2
    # the base: two long rails and cross beams
    timber(m, P, 8, 8, 4, 13, 13, 87, 2)
    timber(m, P, 40, 8, 4, 45, 13, 87, 2)
    for z0 in (4, 44, 82):
        timber(m, P, 14, 9, z0, 39, 12, z0 + 5, 0)
    # axles and wheels
    for wz in (18, 72):
        for x in range(3, 51): P.put(x, 9, wz, IRON_D); P.put(x, 8, wz, IRON_D)
        wheel(m, P, 2, 6, 9.5, wz, 9.5)
        wheel(m, P, 47, 51, 9.5, wz, 9.5)
    # the posts of the shed: three pairs, a beam along each side at the eaves
    for z0 in (5, 44, 82):
        for x0 in (9, 40):
            timber(m, P, x0, 14, z0, x0 + 3, 38, z0 + 3, 1)
    for x0 in (8, 40):
        timber(m, P, x0, 36, 3, x0 + 5, 39, 88, 2)
    # the ridge beam, held up on king posts over each cross pair
    timber(m, P, 25, 48, 2, 28, 51, 89, 2)
    for z0 in (5, 44, 82):
        timber(m, P, 25, 40, z0, 28, 47, z0 + 3, 1)
        timber(m, P, 12, 37, z0, 41, 39, z0 + 3, 0)                       # tie beams
    # the roof: a pitched gable of hides, stitched in panels, from the eaves to the ridge
    half = 25.0
    for x in range(0, X):
        dx = abs(x + 0.5 - cx)
        if dx > half: continue
        top = 55 - dx * 0.72                                               # the roof's slope
        for t in range(3):
            y = int(top) - t
            for z in range(1, 91):
                panel = (z - 1) % 15
                col = STITCH if panel == 14 and t == 0 else None
                if col: m.c[x, y, z] = m.colour(col)
                else: P.put(x, y, z, HIDE, HIDE_D, HIDE_L)
    # the ridge and the eaves in the owner's colour
    for x in range(int(cx) - 3, int(cx) + 3):
        for z in range(0, 92):
            for y in range(53, 58):
                if m.c[x, y, z]: team(m, x, y, z, x, y, z)
    for x in list(range(0, 4)) + list(range(X - 4, X)):
        dx = abs(x + 0.5 - cx)
        if dx > half: continue
        top = int(55 - dx * 0.72)
        for z in range(1, 91):
            team(m, x, top - 2, z, x, top, z, dark=True)
    # ropes lashing the hides down to the eaves beam
    for z in range(8, 90, 15):
        for y in range(30, 40):
            for x in (7, 46): P.put(x, y, z, ROPE, ROPE_D)
    # the chains from the ridge beam to the log
    for z in (24, 64):
        for y in range(29, 48):
            P.put(26 if y % 2 else 27, y, z, IRON_D if y % 2 else IRON)
    # the log: a long trunk, bark and rings, banded in iron, swung on its chains
    vlimb(m, P, (cx, 26, 6), (cx, 26, 86), 5.2, 5.2, WOOD, WOOD_D, WOOD_L)
    for x in range(int(cx) - 5, int(cx) + 6):
        for y in range(20, 33):
            if (x + 0.5 - cx) ** 2 + (y + 0.5 - 26) ** 2 <= 9: P.put(x, y, 5, WOOD_L)   # the sawn end's rings
            if 9 < (x + 0.5 - cx) ** 2 + (y + 0.5 - 26) ** 2 <= 16: P.put(x, y, 5, WOOD_D)
    for z in (22, 26, 62, 66):
        for x in range(int(cx) - 7, int(cx) + 7):
            for y in range(18, 35):
                d = (x + 0.5 - cx) ** 2 + (y + 0.5 - 26) ** 2
                if 25 < d <= 38: P.put(x, y, z, IRON, IRON_D)
    # the iron head: a heavy capped cylinder narrowing to a blunt ram's head with curled horns
    vlimb(m, P, (cx, 26, 84), (cx, 26, 92), 6.6, 5.6, IRON, IRON_D, IRON_L)
    vball(m, P, (cx, 26, 94), (4.8, 4.8, 4.8), IRON, IRON_D, IRON_L)
    for z in range(84, 92, 3):
        for x in range(int(cx) - 8, int(cx) + 8):
            for y in range(17, 36):
                d = (x + 0.5 - cx) ** 2 + (y + 0.5 - 26) ** 2
                if 36 < d <= 46: P.put(x, y, z, IRON_D)
    for side in (-1, 1):                                                   # curled horns
        for k in range(28):
            a = k / 27 * 1.6 * math.pi
            r = 5.0 - k * 0.1
            hx = cx + side * (5 + 1.4 * k / 27 * 2)
            hy = 29 + r * math.sin(a)
            hz = 90 - r * math.cos(a) + 2
            for ddx in (0, side):
                for ddy in (0, 1):
                    P.put(int(hx) + ddx, int(hy) + ddy, int(hz), IRON_D, None, IRON_L)
    rivets(m, [(int(cx) + dx, 26 + dy, 98) for dx, dy in ((-2, 1), (1, 1))], (40, 34, 32))  # its eyes
    # a shield in the owner's colour on the front gable, over a crossed beam
    zf = 88
    for x in range(int(cx) - 5, int(cx) + 5):
        for y in range(40, 52):
            dx = abs(x + 0.5 - cx)
            if dx <= 5 - max(0, 44 - y) * 1.0:
                if dx > 3.8 or y in (40, 51) or y == 41 and dx > 2.5: P.put(x, y, zf + 2, IRON_D)
                else: team(m, x, y, zf + 2, x, y, zf + 2)
    return m


def preview():
    """Front, side and back views of both, for a quick look while sculpting."""
    kb.sheet([('catapult', catapult()), ('battering_ram', battering_ram())], '/tmp/siege.png',
             sides=('front', 'left', 'back'), scale=5)


SIEGE = {'catapult': catapult, 'battering_ram': battering_ram}

if __name__ == '__main__':
    preview()
