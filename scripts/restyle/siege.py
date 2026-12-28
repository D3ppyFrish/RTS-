"""Timbers, iron fittings, wheels, ropes and stones for models sculpted voxel by voxel at the Meshy models' own scale (a
thirty-second of a block) and in their noisy, hand-painted way (mounts.py's Painter): what the ships (ships.py) and the
caravan and cart (haulers.py) are built of. The siege engines they were first made for (issue #303) have moving parts
now and come from machines.py.

Unlike the people, these keep their owner's colour: voxels painted in the magenta TEAM tones (green 0, red equal to
blue) are drawn in the owner's colour by the game (Sculpted.Imported.cs, `team: true`), red giving the shade.
"""
import math
from mounts import _noise

WOOD, WOOD_D, WOOD_L = (128, 84, 44), (88, 56, 30), (156, 108, 62)
BEAM, BEAM_D, BEAM_L = (106, 70, 38), (74, 48, 26), (134, 92, 52)
IRON, IRON_D, IRON_L = (104, 108, 118), (70, 72, 80), (146, 150, 160)
ROPE, ROPE_D = (176, 146, 96), (132, 106, 66)
LEATHER, LEATHER_D = (112, 74, 42), (82, 54, 30)
HIDE, HIDE_D = (150, 112, 74), (112, 80, 50)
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
