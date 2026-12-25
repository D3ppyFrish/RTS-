"""The dragon (see "The dragon" under Monsters in docs/rules.md), sculpted here voxel by voxel at the Meshy models' scale
(a thirty-second of a block) with mounts.py's Painter, the way the harpy is (harpy.py). No Meshy model: Meshy's credits
had run out when the dragon came in (2026-12-24), so this stands in until one is made.

A wyvern, so that it rigs as the people do and the shared motion flies it: it stands on two great hind legs like a
bird's, its forelimbs are its wings. Facing +z: blood-red scales, darker down the back and a ridge of bone spines from
the crown to the tail's tip, a belly of plated gold, a long heavy tail held out behind, a horned head held high on a
thick neck with a long snout, amber eyes and a throat lit by the fire in it (both glow in the game). Each arm carries
a bat's wing of dark red hide on long bone fingers, ragged at the edge, hanging behind it from the shoulder to the
knee, so the arm carries it (scripts/rig-lowpoly.py gives thin things to the part they hang from) and it opens into
a wing when the arm is spread out level (the flying pose in game/scripts/Detail/DetailedUnits.Skeleton.cs, Flap).

Built at the harpy's proportions, S times over. Writes game/models/lowpoly/dragon.vox.gz; then
scripts/voxel-lowpoly.py dragon makes its meshes and scripts/rig-lowpoly.py dragon its rig.
Run: python3 scripts/restyle/dragon.py [SHEET.png]
"""
import os, sys
sys.dont_write_bytecode = True
import math
import numpy as np
import kb
from mounts import blank, Painter
from flyers import wing

LOW = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models', 'lowpoly') + os.sep

S = 2.4   # times the harpy's size

SCALE, SCALE_D, SCALE_L = (152, 38, 30), (104, 24, 22), (186, 66, 42)
BACK, BACK_D = (98, 22, 22), (70, 16, 18)
BELLY, BELLY_D, BELLY_L = (206, 152, 74), (168, 116, 52), (230, 186, 108)
HIDE, HIDE_D, HIDE_L = (118, 34, 32), (86, 22, 24), (146, 52, 40)
BONE, BONE_D = (226, 212, 176), (178, 160, 124)
CLAW = (36, 30, 30)
EYE = (255, 196, 54)     # glows (voxel-lowpoly.py MODELS)
FIRE = (255, 112, 28)    # glows
TEETH = (240, 232, 210)


def dragon():
    X, Y, Z = 200, 190, 190
    m = blank(X, Y, Z)
    P = Painter(m, 617)
    cx, cz = X // 2, 118

    def q(x, y, z):  # harpy units about the middle into the grid
        return (cx + x * S, y * S, cz + z * S)

    def lb(a, b, r0, r1, *col):
        P.limb(q(*a), q(*b), r0 * S, r1 * S, *col)

    def el(c, r, *col):
        P.ellipsoid(q(*c), tuple(v * S for v in r), *col)

    def spike(a, b, r0):
        lb(a, b, r0, 0.25, BONE, BONE_D)

    # legs: great scaled thighs, shanks bent back like a bird's, three hooked talons forward and one behind
    for sd in (-1, 1):
        hx = sd * 5.8
        lb((hx, 29, 0), (hx + sd * 1.2, 18, 4), 3.7, 2.9, SCALE, SCALE_D, SCALE_L)
        lb((hx + sd * 1.2, 18, 4), (hx + sd * 1.2, 6, -1), 2.4, 1.9, SCALE, SCALE_D, SCALE_L)
        el((hx + sd * 1.2, 5, -1), (2.4, 2.0, 2.4), SCALE, SCALE_D)
        for ang in (-0.5, 0, 0.5):
            tx, tz = hx + sd * 1.2 + math.sin(ang) * 5.5, -1 + math.cos(ang) * 5.5
            lb((hx + sd * 1.2, 4, -1), (tx, 1.4, tz), 1.3, 1.0, SCALE, SCALE_D)
            lb((tx, 1.4, tz), (tx + math.sin(ang) * 1.5, 0.4, tz + 2), 0.9, 0.4, CLAW)
        lb((hx + sd * 1.2, 4, -1), (hx + sd * 1.2, 1.4, -6), 1.1, 0.8, SCALE, SCALE_D)
        lb((hx + sd * 1.2, 1.4, -6), (hx + sd * 1.2, 0.4, -8), 0.8, 0.4, CLAW)
    # hips and a long heavy tail held out behind off the ground (so the rig finds only two legs), spined down its length
    el((0, 31, -1), (7, 5.5, 6.5), SCALE, SCALE_D, SCALE_L)
    tail = [(0, 30, -5), (0, 26, -13), (0.5, 22, -21), (1.5, 19, -28), (3, 17, -34), (5, 16, -39)]
    radii = [5.5, 4.2, 3.2, 2.4, 1.7, 1.0]
    for (a, b, ra, rb) in zip(tail, tail[1:], radii, radii[1:]):
        lb(a, b, ra, rb, SCALE, SCALE_D, SCALE_L)
        spike((a[0], a[1] + ra * 0.9, a[2]), (a[0], a[1] + ra * 0.9 + 2.2, a[2] - 1.4), 0.9)
    el((6, 15.8, -41), (1.6, 0.9, 2.6), BONE, BONE_D)   # a bony club at the tip
    # body: a deep chest and belly, plated gold underneath, darker down the back
    el((0, 38, 0), (6.3, 6, 6), SCALE, SCALE_D, SCALE_L)
    el((0, 44, 0.5), (7.2, 6, 6.2), SCALE, SCALE_D, SCALE_L)
    for k in range(6):
        el((0, 33.5 + k * 2.2, 5.2 - abs(k - 3) * 0.3), (5.2 - abs(k - 2.5) * 0.4, 1.1, 1.4), BELLY, BELLY_D, BELLY_L)
    el((0, 45, -4.2), (5.6, 6, 2.6), BACK, BACK_D)
    for k in range(4):
        spike((0, 36 + k * 3.4, -5.6), (0, 37 + k * 3.4, -8.4), 1.0)
    # neck: rising up and a little forward, gold under the throat (lit by the fire in it)
    lb((0, 48, 0.5), (0, 53, 2.5), 2.9, 2.5, SCALE, SCALE_D, SCALE_L)
    lb((0, 47.5, 2.6), (0, 52, 4.2), 1.7, 1.4, BELLY, BELLY_D)
    for y in range(int(49 * S), int(51.5 * S)):
        for x in range(int(cx - 1.2 * S), int(cx + 1.2 * S)):
            zt = int(cz + 5.4 * S)
            for z in range(zt - 3, zt + 2):
                if m.c[x, y, z]: m.c[x, y, z] = m.colour(FIRE)
    spike((0, 52, -1.6), (0, 53.5, -4.6), 1.1)
    # head: a broad skull, a long snout forward, a jaw with teeth, horns sweeping back, amber eyes under heavy brows
    el((0, 55.5, 2.5), (4.2, 3.6, 4.4), SCALE, SCALE_D, SCALE_L)
    lb((0, 55, 5), (0, 54, 11), 2.8, 2.0, SCALE, SCALE_D, SCALE_L)       # snout
    lb((0, 52.6, 4.6), (0, 52.4, 10.5), 2.0, 1.4, BELLY, BELLY_D)        # jaw
    for k in range(5):
        for sd in (-1, 1):
            P.put(int(cx + sd * 1.4 * S), int(53.4 * S), int(cz + (6.5 + k * 0.9) * S), TEETH)
    for sd in (-1, 1):
        P.put(int(cx + sd * 0.9 * S), int(55.2 * S), int(cz + 11.6 * S), CLAW)         # nostrils
        for dx in range(3):
            for dy in range(3):
                m.c[int(cx + sd * (2.6 * S) + dx - 1), int(56.4 * S) + dy, int(cz + 5.8 * S)] = m.colour(EYE)
        lb((sd * 2.2, 57.6, 4.6), (sd * 3.2, 58.2, 6.2), 0.9, 0.7, BACK, BACK_D)        # brow ridge
        lb((sd * 2.6, 57.5, 1.5), (sd * 4.6, 60.5, -3.5), 1.3, 0.6, BONE, BONE_D)       # horns, back and up
        lb((sd * 4.6, 60.5, -3.5), (sd * 5.2, 63.5, -6.5), 0.6, 0.25, BONE, BONE_D)
        lb((sd * 3.4, 54.5, 1.5), (sd * 4.8, 53.5, -1.5), 0.7, 0.25, BONE, BONE_D)      # cheek spurs
    spike((0, 58.6, 1.5), (0, 60.5, -1.5), 0.9)
    # arms: the wings' leading bones, hanging from the shoulders, a hooked thumb-claw at the wrist; the wing hide
    # behind each, long bone fingers running back down it and a ragged trailing edge, from the shoulder to the knee
    for sd in (-1, 1):
        sh, elb, wr = (sd * 9.3, 46, 0), (sd * 13, 37, -0.5), (sd * 14.8, 28, 0.5)
        el(sh, (3.0, 3.0, 3.0), SCALE, SCALE_D, SCALE_L)
        lb(sh, elb, 2.4, 1.9, SCALE, SCALE_D, SCALE_L)
        lb(elb, wr, 1.9, 1.5, SCALE, SCALE_D, SCALE_L)
        el((wr[0], wr[1] - 1.4, wr[2]), (1.6, 1.8, 1.6), SCALE, SCALE_D)
        lb((wr[0], wr[1] - 2, wr[2] + 0.6), (wr[0] + sd * 0.4, wr[1] - 4.6, wr[2] + 2.4), 0.8, 0.3, CLAW)
        pts = [q(sh[0], sh[1] + 1, sh[2] - 2.5), q(elb[0], elb[1], elb[2] - 2.5), q(wr[0], wr[1], wr[2] - 2.5),
               q(sd * 16, 15, -4)]
        wing(m, P, pts, [12 * S, 20 * S, 24 * S, 8 * S], HIDE, HIDE_D, HIDE_L, BACK_D, (BONE, BONE_D),
             ragged=True, rib=44, thick=1.5 * S, out=sd * 0.6 * S)
    return m


if __name__ == '__main__':
    from mounts import kb_trim
    m = kb_trim(dragon())
    m.save(LOW + 'dragon.vox.gz')
    print('dragon', m.shape)
    if len(sys.argv) > 1:
        kb.sheet([('dragon', m)], sys.argv[1], sides=('front', 'left', 'back'), scale=2)
