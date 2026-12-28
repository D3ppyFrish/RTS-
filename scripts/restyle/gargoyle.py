"""The gargoyle (see "Gargoyles turn to stone by day" under Monsters in docs/rules.md), sculpted here voxel by voxel at
the Meshy models' scale (a thirty-second of a block) with mounts.py's Painter, as the harpy is. No Meshy model: Meshy's
credits had run out when the gargoyles came in (2026-12-28), so this stands in until one is made.

A squat, broad-shouldered thing of living stone standing as the Meshy people stand, facing +z: a heavy brow, ram's
horns curling back from the skull, pointed ears, a short snout full of fangs, a ridge of spines down its hunched back, a
thick tail, bent goat's legs on clawed feet, long arms ending in three hooked talons. Its arms are its wings: a bat's
membrane hangs behind each arm from the shoulder to below the knee, stretched on three long finger bones that run from
the wrist down to its scalloped edge, so the arm carries it (scripts/rig-lowpoly.py, the wings hint) and it opens into a
wing when the arm is spread out level (the flying pose in game/scripts/Detail/DetailedUnits.Skeleton.cs, Flap).

Two models of the one shape. gargoyle: awake, the stone a darker blue-grey with ember eyes and thin glowing cracks over
the chest and down the arms (the fire inside it; its glow colours are listed for scripts/voxel-lowpoly.py). gargoyle_stone:
a statue, pale weathered grey with lichen and moss, the eyes and cracks dead; the game draws it while the rules say it
is stone (UnitRenderer.cs), crouched on its plinth (DetailedUnits.Perch.cs). A wild monster, so no owner's colour.

Writes game/models/lowpoly/gargoyle.vox.gz and gargoyle_stone.vox.gz; then scripts/voxel-lowpoly.py NAME makes the
meshes and scripts/rig-lowpoly.py NAME the rig of each. Run: python3 scripts/restyle/gargoyle.py [SHEET.png]
"""
import os, sys
sys.dont_write_bytecode = True
import math
import numpy as np
import kb
from mounts import blank, Painter

LOW = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models', 'lowpoly') + os.sep

# Awake: dark blue-grey stone, ember fire showing through. Asleep: pale weathered stone, lichen and moss.
AWAKE = {
    'skin': ((92, 96, 108), (66, 70, 82), (118, 122, 132)),
    'wing': ((70, 66, 78), (50, 46, 58), (88, 84, 96)),
    'horn': ((54, 50, 52), (36, 34, 36), (74, 70, 70)),
    'claw': (30, 28, 30),
    'eye': (255, 122, 30), 'crack': (255, 184, 74), 'mouth': (120, 40, 24),
}
STONE = {
    'skin': ((150, 148, 140), (132, 130, 124), (166, 164, 156)),
    'wing': ((134, 132, 126), (116, 114, 108), (150, 148, 140)),
    'horn': ((112, 108, 102), (88, 86, 82), (134, 130, 124)),
    'claw': (86, 84, 80),
    'eye': (64, 62, 60), 'crack': None, 'mouth': (70, 68, 64),
}
LICHEN, MOSS = (164, 162, 96), (92, 112, 64)


def at(m, x, y, z, col):
    X, Y, Z = m.shape
    x, y, z = int(x), int(y), int(z)
    if 0 <= x < X and 0 <= y < Y and 0 <= z < Z: m.c[x, y, z] = m.colour(col)


def membrane(m, P, sh, wr, tip, fingers, look, sd):
    """A bat's wing hanging behind the arm: a sheet one or two voxels thick filling the fan between the arm (shoulder to
    wrist) and the finger bones that run from the wrist down to the tips, its lower edge scalloped between them."""
    skin, dark, light = look['wing']
    bone = look['skin'][1]
    X, Y, Z = m.shape
    pts = [np.array(sh, float), np.array(wr, float)] + [np.array(f, float) for f in fingers] + [np.array(tip, float)]
    # The sheet: triangles from the shoulder fanned through the wrist and each finger tip in turn.
    ring = [np.array(wr, float)] + [np.array(f, float) for f in fingers]
    root = np.array(sh, float) + np.array((0, -6, -1.0))
    for a, b in zip(ring, ring[1:]):
        for c0 in (np.array(sh, float), root):
            n = 26
            for i in range(n + 1):
                for j in range(n + 1 - i):
                    u, v = i / n, j / n
                    p = c0 + (a - c0) * u + (b - c0) * v
                    # scallop: pull the edge in between finger tips
                    edge = 1 - u - v
                    if edge < 0.08:
                        mid = abs(u - v) / max(1e-3, u + v)
                        if mid < 0.55: continue
                    for t in (0, 0.6):
                        x, y, z = p[0] + sd * t * 0.3, p[1], p[2] - 2.2 - t
                        P.put(x, y, z, skin, dark, light)
    # The finger bones, and the arm's own spar along the top edge.
    for f in fingers:
        P.limb(wr, f, 0.9, 0.5, bone)
    P.limb(sh, wr, 1.0, 0.8, bone, only_empty=True)
    P.limb(fingers[-1], tip, 0.6, 0.4, bone)


def gargoyle(look):
    X, Y, Z = 66, 66, 44
    m = blank(X, Y, Z)
    P = Painter(m, 211)
    skin, skin_d, skin_l = look['skin']
    horn, horn_d, horn_l = look['horn']
    cx, cz = X // 2, 24
    # Legs: thick thighs, a goat's backward knee, a long hock and a clawed foot of three toes forward and a spur behind.
    for sd in (-1, 1):
        hx = cx + sd * 5
        P.limb((hx, 27, cz), (hx + sd, 17, cz + 4), 3.6, 2.8, skin, skin_d, skin_l)
        P.limb((hx + sd, 17, cz + 4), (hx + sd, 7, cz - 2), 2.6, 1.8, skin, skin_d, skin_l)
        P.limb((hx + sd, 7, cz - 2), (hx + sd, 2, cz), 1.8, 1.6, skin, skin_d)
        P.ellipsoid((hx + sd, 2, cz + 1), (2.6, 2, 3), skin, skin_d)
        for ang in (-0.5, 0, 0.5):
            tx, tz = hx + sd + math.sin(ang) * 4.5, cz + 1 + math.cos(ang) * 4.5
            P.limb((hx + sd, 2, cz + 1), (tx, 1.2, tz), 1.1, 0.9, skin, skin_d)
            P.limb((tx, 1.2, tz), (tx + math.sin(ang) * 1.2, 0.5, tz + 1.6), 0.8, 0.4, look['claw'])
        P.limb((hx + sd, 2, cz - 1), (hx + sd, 0.5, cz - 4), 0.8, 0.4, look['claw'])
    # Hips, a loincloth of rough stone scales, and a thick tail curling down behind and round to one side.
    P.ellipsoid((cx, 29, cz), (8.5, 5, 6), skin, skin_d, skin_l)
    tail = [(cx, 28, cz - 5), (cx + 1, 24, cz - 11), (cx + 2, 19, cz - 15), (cx + 4, 14, cz - 17), (cx + 6, 11, cz - 16)]
    for k, (a, b) in enumerate(zip(tail, tail[1:])):
        P.limb(a, b, 3.0 - k * 0.6, 2.4 - k * 0.6, skin, skin_d, skin_l)
    P.ellipsoid((cx + 6.5, 10, cz - 15), (1.6, 2.2, 1.6), horn, horn_d)   # the tail's barb
    # Body: a deep barrel of a chest, hunched forward a little, a broad back with a ridge of spines.
    P.ellipsoid((cx, 35, cz), (8, 5, 6), skin, skin_d, skin_l)
    P.ellipsoid((cx, 42, cz + 0.5), (10, 6.5, 7), skin, skin_d, skin_l)
    P.ellipsoid((cx, 46, cz - 1), (11.5, 3.5, 6), skin, skin_d, skin_l)             # the shoulders' hump
    for k in range(6):
        y = 47 - k * 3.4
        P.limb((cx, y, cz - 5 - (1 if k < 3 else 0)), (cx, y + 1.5, cz - 9.5 + k * 0.3), 1.2, 0.3, horn, horn_d)
    # Ribs and a breastbone carved on the chest.
    for k in range(3):
        for sd in (-1, 1):
            P.limb((cx + sd * 1.5, 43 - k * 2.6, cz + 7), (cx + sd * 7.5, 41.5 - k * 2.6, cz + 4.5), 0.6, 0.5, skin_d)
    P.limb((cx, 46, cz + 7.2), (cx, 37, cz + 6.2), 0.7, 0.6, skin_d)
    # Neck and head, thrust a little forward: a heavy brow, a short snout, fangs, pointed ears, ram's horns.
    P.limb((cx, 46, cz + 1), (cx, 50, cz + 3), 3.6, 3.2, skin, skin_d)
    P.ellipsoid((cx, 54, cz + 3.5), (5, 5, 5), skin, skin_d, skin_l)
    P.ellipsoid((cx, 51.5, cz + 7.5), (3.4, 2.6, 3), skin, skin_d)                 # the snout
    P.ellipsoid((cx, 56.5, cz + 6.5), (5.2, 1.6, 2), skin_d)                       # the brow
    for sd in (-1, 1):
        at(m, cx + sd * 2 - (1 if sd > 0 else 0), 55, cz + 8.4, look['eye'])
        at(m, cx + sd * 2 - (1 if sd > 0 else 0), 54, cz + 8.2, look['eye'])
        at(m, cx + sd * 1, 52.5, cz + 10.4, horn_d)                                # nostrils
        for f in (0, 1):
            at(m, cx + sd * (1 + f * 1.5) - (1 if sd > 0 else 0), 49.5, cz + 9.5 - f, (236, 230, 214) if look is AWAKE else horn_l)   # fangs
        P.limb((cx + sd * 4.5, 56, cz + 2), (cx + sd * 8.5, 60, cz), 1.2, 0.4, skin, skin_d)                 # ears
        # A ram's horn: up and back from the brow, round and down past the ear, the point forward.
        h = [(cx + sd * 3, 58, cz + 4), (cx + sd * 5, 61.5, cz + 0.5), (cx + sd * 7, 60, cz - 3.5),
             (cx + sd * 8.5, 55.5, cz - 2.5), (cx + sd * 8.5, 53, cz + 1.5)]
        for k, (a, b) in enumerate(zip(h, h[1:])):
            P.limb(a, b, 1.9 - k * 0.35, 1.6 - k * 0.35, horn, horn_d, horn_l)
    for x in range(cx - 2, cx + 2): at(m, x, 50, cz + 9.6, look['mouth'])
    # Arms, hanging out a little from the sides, heavy forearms, three hooked talons; the wings behind them.
    for sd in (-1, 1):
        sh, el, wr = (cx + sd * 10, 45, cz), (cx + sd * 14, 36, cz), (cx + sd * 16, 27, cz + 1)
        P.limb(sh, el, 3.0, 2.4, skin, skin_d, skin_l)
        P.limb(el, wr, 2.6, 2.0, skin, skin_d, skin_l)
        P.ellipsoid((wr[0], wr[1] - 1.5, wr[2]), (2, 2.2, 2), skin, skin_d)
        for f in (-0.8, 0, 0.8):
            P.limb((wr[0], wr[1] - 3, wr[2] + f), (wr[0] + sd * 0.3, wr[1] - 6, wr[2] + f * 1.6 + 1.2), 0.8, 0.4, look['claw'])
        # The wing: three finger bones from the wrist fanning down and back to the membrane's points, the last by the knee.
        wrist = (wr[0] + sd * 0.5, wr[1] + 1, cz - 2)
        fingers = [(cx + sd * 18, 17, cz - 4), (cx + sd * 17.5, 12, cz - 6), (cx + sd * 15.5, 11, cz - 8)]
        membrane(m, P, (sh[0], sh[1] + 1, cz - 2), wrist, (cx + sd * 12.5, 22, cz - 7), fingers, look, sd)
        # A claw at the wing's top, over the shoulder.
        P.limb((sh[0], sh[1] + 1, cz - 3), (sh[0] + sd * 1.5, sh[1] + 5, cz - 5), 1.0, 0.4, look['claw'])
    if look['crack'] is not None:
        # The fire inside it, showing through thin cracks over the chest and down the arms.
        c = look['crack']
        for path in ([(cx - 3, 46, cz + 7.3), (cx - 1, 43, cz + 7.6), (cx - 4, 40, cz + 7), (cx - 2, 37, cz + 6.4)],
                     [(cx + 4, 45, cz + 7), (cx + 2, 42, cz + 7.5), (cx + 5, 39, cz + 6.8)]):
            for a, b in zip(path, path[1:]):
                for t in np.linspace(0, 1, 6):
                    at(m, a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t, c)
        for sd in (-1, 1):
            for t in np.linspace(0, 1, 9):
                at(m, cx + sd * (10.5 + 3 * t) + sd * 2.6, 44 - 9 * t, cz + 0.5 * math.sin(t * 6), c)
    else:
        # A statue's weathering: lichen on the upper faces, moss in the hollows low down.
        nz = np.argwhere(m.c > 0)
        for x, y, z in nz:
            if y + 1 < Y and m.c[x, y + 1, z] == 0:
                r = (x * 7 + y * 13 + z * 29) % 23
                if r == 0: at(m, x, y, z, LICHEN)
                elif r == 5 and y < 30: at(m, x, y, z, MOSS)
    return m


if __name__ == '__main__':
    from mounts import kb_trim
    made = []
    for name, look in (('gargoyle', AWAKE), ('gargoyle_stone', STONE)):
        m = kb_trim(gargoyle(look))
        m.save(LOW + name + '.vox.gz')
        print(name, m.shape)
        made.append((name, m))
    if len(sys.argv) > 1:
        kb.sheet(made, sys.argv[1], sides=('front', 'left', 'back'), scale=6)
