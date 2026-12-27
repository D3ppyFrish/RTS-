"""The pirates (a pirate cove's cutthroats, see "sea" on a lair in data/units.json), kitbashed from Sawyer's militia (see
build.py): the pitchfork and kettle helm gone, a red headscarf knotted at the back over dark hair, an eyepatch and a gold
earring, the shirt striped red on white, and a curved cutlass with a gold guard held up in the fist. A wild monster, so no
owner's colour. Run through build.py; `python3 pirates.py` writes a preview to /tmp/pirate.png.

The low-poly pirate the game draws is no longer made from these voxels: reshape.py makes it from the Settlers'
rigged foreman, so it has bones.
"""
import os
import sys
sys.dont_write_bytecode = True
import colorsys
import numpy as np
import kb

M = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models') + os.sep
RED, RED_D = (172, 30, 34), (122, 18, 24)
HAIR = (46, 32, 26)
STEEL, STEEL_L, STEEL_D = (176, 184, 196), (220, 226, 234), (110, 116, 128)
GOLD, GOLD_D = (226, 178, 52), (168, 120, 30)
BLACK = (24, 20, 20)
SASH = (60, 44, 96)

def pirate():
    m = kb.Model(M + 'militia.vox.gz')
    X, Y, Z = m.shape
    def hsv(k):
        r, g, b = m.pal[k - 1]; return colorsys.rgb_to_hsv(r / 255, g / 255, b / 255)
    # the pitchfork goes: its shaft below and above the fist, and its tines
    for x in range(0, 8):
        for y in range(Y):
            if 25 <= y <= 32: continue
            for z in range(16, 22):
                if x == 7 and y < 50: continue
                m.c[x, y, z] = 0
    # the kettle helm goes; what was under it is dark hair
    for x in range(0, X):
        for y in range(39, Y):
            for z in range(Z):
                k = m.c[x, y, z]
                if not k: continue
                h, s, v = hsv(k)
                if y >= 44 and s < 0.12: m.c[x, y, z] = 0
                elif s < 0.1 and v < 0.8: m.c[x, y, z] = m.colour(HAIR)
    # a red headscarf over the head, knotted at the back with two tails
    foot = m.c[:, 43, :] != 0
    foot[:9, :] = False
    for y in range(44, 48):
        for x, z in zip(*np.nonzero(foot)):
            if y == 47 and not (foot[x - 1, z] and foot[x + 1, z] and foot[x, z - 1] and foot[x, z + 1]): continue
            m.box(x, y, z, x, y, z, RED if (x + y + z) % 5 else RED_D, shade=0.05)
    zs = np.nonzero(foot)[1]
    zb, zf = zs.min(), zs.max()
    m.box(14, 43, zb - 1, 16, 45, zb - 1, RED_D)
    m.box(13, 37, zb - 2, 13, 43, zb - 2, RED)
    m.box(16, 38, zb - 2, 16, 43, zb - 2, RED_D)
    # an eyepatch on the right eye and its strap round the head
    m.box(12, 41, zf, 14, 42, zf, BLACK)
    m.box(10, 43, zf, 20, 43, zf, BLACK)
    m.box(21, 40, 12, 21, 40, 12, GOLD)            # a gold earring
    # a striped shirt, red on white, and a purple sash at the waist
    for x in range(X):
        for y in range(16, 39):
            for z in range(Z):
                k = m.c[x, y, z]
                if not k: continue
                h, s, v = hsv(k)
                if s < 0.2 and v > 0.75 and (y // 3) % 2 == 0:
                    m.c[x, y, z] = m.colour(RED if v > 0.9 else RED_D)
    # a cutlass held up in the fist: a gold guard, a curved steel blade and a pommel
    m.box(3, 32, 17, 7, 33, 21, GOLD, shade=0.04)
    m.box(4, 25, 18, 6, 25, 20, GOLD_D)
    for y in range(34, 51):
        bend = (y - 34) * (y - 34) // 60
        m.box(5, y, 18 + bend, 5, y, 20 + bend, STEEL)
        m.box(4, y, 19 + bend, 4, y, 19 + bend, STEEL_D)
        m.box(6, y, 20 + bend, 6, y, 20 + bend, STEEL_L)
    return m

PIRATES = {'pirate': pirate}


if __name__ == '__main__':
    m = pirate()
    kb.sheet([('pirate', m)], '/tmp/pirate.png', sides=('front', 'left', 'back'), scale=6)
