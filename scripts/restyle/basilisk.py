"""The basilisk (see "Basilisks" under Monsters in docs/rules.md), sculpted here voxel by voxel at the Meshy models' scale
(a thirty-second of a block) with mounts.py's Painter, as the gargoyle is. No Meshy model: there were not enough Meshy
credits left when the basilisks came in (2026-12-29), so this stands in until one is made.

A great lizard as long as a cart, low on four splayed legs, facing +z: a long heavy barrel of grey-green scale with a
pale yellow belly, a ridge of dark spines down its back and a long tapering tail; a wedge of a head on a thick neck, a
lipless jaw full of teeth, a crown of bone spines standing up round the back of its skull (the king of serpents), a red
frill of skin on bone ribs fanned round its throat, and big eyes of green fire (lit in the game: their colour is listed
for scripts/voxel-lowpoly.py and kept in step with Detail/Sculpted.cs). A wild monster, so no owner's colour.

Writes game/models/lowpoly/basilisk.vox.gz; then scripts/voxel-lowpoly.py basilisk makes the meshes and
scripts/rig-beast.py basilisk the rig. Run: python3 scripts/restyle/basilisk.py [SHEET.png]
"""
import os, sys
sys.dont_write_bytecode = True
import math
import numpy as np
import kb
from mounts import blank, Painter, _noise

LOW = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models', 'lowpoly') + os.sep

SCALE, SCALE_D, SCALE_L = (98, 120, 84), (62, 80, 56), (132, 150, 104)
BELLY, BELLY_D = (200, 188, 128), (166, 152, 98)
SPINE, SPINE_D = (46, 52, 44), (30, 34, 30)
CROWN, CROWN_D, CROWN_L = (218, 192, 112), (170, 140, 72), (240, 222, 160)
FRILL, FRILL_D, FRILL_L = (176, 62, 50), (120, 38, 34), (206, 98, 72)
RIB = (94, 40, 34)
EYE = (120, 255, 110)        # lit in the game (Detail/Sculpted.cs)
MOUTH, TOOTH = (70, 24, 22), (236, 228, 204)
CLAW = (40, 36, 30)


def basilisk():
    X, Y, Z = 50, 44, 126
    m = blank(X, Y, Z)
    P = Painter(m, 53)
    cx, z0 = X // 2, 64

    # The barrel: shoulders, belly and hips, low to the ground.
    P.ellipsoid((cx, 14, z0), (10.5, 7.5, 20), SCALE, SCALE_D, SCALE_L)
    P.ellipsoid((cx, 15, z0 + 13), (11.5, 8.5, 10), SCALE, SCALE_D, SCALE_L)
    P.ellipsoid((cx, 14, z0 - 13), (10.5, 8, 9.5), SCALE, SCALE_D, SCALE_L)
    # The neck, thick and rising a little to the head.
    P.limb((cx, 16, z0 + 20), (cx, 19, z0 + 30), 7.2, 6, SCALE, SCALE_D, SCALE_L)
    # The tail, long and tapering, curving a little to one side.
    pts = [(cx, 14, z0 - 20), (cx + 1, 11.5, z0 - 32), (cx + 3, 8, z0 - 44), (cx + 5, 5, z0 - 54), (cx + 6, 3.5, z0 - 60)]
    rad = [7, 5.4, 3.8, 2.4, 1.2]
    for (a, b), r0, r1 in zip(zip(pts, pts[1:]), rad, rad[1:]):
        P.limb(a, b, r0, r1, SCALE, SCALE_D, SCALE_L)

    # Head: a skull, a long wedge of a snout, the lower jaw.
    P.ellipsoid((cx, 21, z0 + 34), (6.4, 5, 6.5), SCALE, SCALE_D, SCALE_L)
    P.limb((cx, 20.5, z0 + 37), (cx, 19, z0 + 46), 4.6, 2.8, SCALE, SCALE_D, SCALE_L)
    P.limb((cx, 16.5, z0 + 33), (cx, 16.5, z0 + 44), 4.6, 2.4, BELLY, BELLY_D)

    xs, ys, zs = np.indices(m.shape)
    full = m.c > 0
    # A pale belly and throat, under the barrel, neck and jaw.
    P.paint(full & (ys < 9) & (zs > z0 - 22) & (zs < z0 + 30), BELLY, BELLY_D)
    P.paint(full & (ys < 16) & (zs >= z0 + 22) & (zs < z0 + 32) & (abs(xs - cx) < 5), BELLY, BELLY_D)
    P.paint(full & (zs < z0 - 20) & (ys < 7) & (ys < 4 + 0.08 * (zs - (z0 - 60))), BELLY, BELLY_D)
    # Dark bands across the back and tail.
    for zb in range(z0 - 56, z0 + 20, 7):
        P.paint(full & (abs(zs - zb) < 1.2) & (ys > 12 - 0.1 * max(0, z0 - 20 - zb)), SCALE_D, SPINE)

    # The mouth: a dark line along the jaw, teeth along it.
    P.paint((m.c > 0) & (abs(ys - 18) < 0.8) & (zs > z0 + 36), MOUTH)
    for sd in (-1, 1):
        for zt in range(z0 + 37, z0 + 46, 2):
            w = 3.6 - 0.12 * (zt - (z0 + 37))
            P.put(int(round(cx + sd * w)), 17, zt, TOOTH)
    # Nostrils.
    for sd in (-1, 1):
        P.put(cx + sd * 1, 21, z0 + 46, MOUTH)

    # The eyes: big and set high on the sides of the skull, green fire, under a heavy scaled brow.
    for sd in (-1, 1):
        ex = cx + sd * 5
        for dy in (0, 1):
            for dz in (0, 1, 2):
                xx = ex
                while 0 <= xx + sd < X and m.c[xx + sd, 22 + dy, z0 + 35 + dz]: xx += sd
                m.c[xx, 22 + dy, z0 + 35 + dz] = m.colour(EYE)
        P.limb((cx + sd * 5.2, 24.6, z0 + 33), (cx + sd * 4.4, 24.4, z0 + 39), 1.4, 1.0, SCALE_D, SPINE)

    # The crown: bone spines standing up round the back of its skull, the middle ones tallest, swept back.
    for k, (ox, h) in enumerate(((-5, 5), (-3.2, 7), (-1.2, 9), (1.2, 9), (3.2, 7), (5, 5))):
        base = (cx + ox, 24.5, z0 + 31 + abs(ox) * 0.3)
        tip = (cx + ox * 1.35, 24.5 + h, z0 + 28 - 0.2 * h)
        P.limb(base, tip, 1.5, 0.5, CROWN, CROWN_D, CROWN_L)
    P.limb((cx - 5, 25, z0 + 31.5), (cx + 5, 25, z0 + 31.5), 1.4, 1.4, CROWN_D, CROWN)

    # The frill: a fan of red skin on dark bone ribs round its throat, behind the head, thin, open to the front.
    ring_z = z0 + 27
    for ang in np.linspace(-0.15 * math.pi, 1.15 * math.pi, 15):
        dx, dy = math.cos(ang), math.sin(ang) * 0.9 - 0.15
        a = (cx + dx * 5.5, 18.5 + dy * 5.5, ring_z + 1)
        b = (cx + dx * 13, 18.5 + dy * 12, ring_z - 2)
        P.limb(a, b, 0.8, 0.5, RIB)
    for x in range(X):
        for y in range(Y):
            dx, dy = (x + 0.5 - cx), (y + 0.5 - 18.5) / 0.95
            rr = math.hypot(dx, dy)
            ang = math.atan2(dy, dx)
            if not (5 <= rr <= 12.5) or ang < -0.18 * math.pi and ang > -0.82 * math.pi: continue
            edge = 12.5 - 0.9 * (0.5 + 0.5 * math.cos(ang * 14))   # scalloped between the ribs
            if rr > edge: continue
            z = int(round(ring_z - (rr - 5) * 0.4))
            for dz in (0, 1):
                if not m.c[x, y, z + dz]:
                    P.put(x, y, z + dz, FRILL, FRILL_D, FRILL_L)

    # A ridge of dark spines down the back and on along the tail.
    for zz in range(z0 - 44, z0 + 22, 3):
        col = m.c[cx, :, zz] if 0 <= zz < Z else None
        if col is None or not col.any(): continue
        y = int(np.nonzero(col)[0].max())
        h = 2 + int(3 * max(0, 1 - abs(zz - (z0 + 8)) / 30)) + (1 if _noise(cx, 1, zz, 5) > 0.6 else 0)
        P.limb((cx + 0.5, y, zz), (cx + 0.5, y + h, zz - 1.5), 1.1, 0.3, SPINE, SPINE_D)

    # Legs: sprawled out to the sides, elbows and knees high, thick forearms down to clawed feet.
    for sd in (-1, 1):
        for (zs_, zf, big) in ((z0 + 13, z0 + 17, 1.0), (z0 - 13, z0 - 11, 1.1)):
            sh = (cx + sd * 8.5, 13, zs_)
            el = (cx + sd * 15.5, 11, zs_ + 1)
            ft = (cx + sd * 16, 2, zf)
            P.limb(sh, el, 4.2 * big, 3.4 * big, SCALE, SCALE_D, SCALE_L)
            P.limb(el, ft, 3.2 * big, 2.4 * big, SCALE, SCALE_D, SCALE_L)
            P.ellipsoid((ft[0], 1.4, ft[2] + 1), (3.2, 1.5, 3.6), SCALE_D, SPINE)
            for t in (-1.6, 0, 1.6):
                P.limb((ft[0] + t, 1, ft[2] + 3), (ft[0] + t * 1.3, 0.6, ft[2] + 5.4), 0.8, 0.4, CLAW)
    return m


if __name__ == '__main__':
    from mounts import kb_trim
    m = kb_trim(basilisk())
    m.save(LOW + 'basilisk.vox.gz')
    print('basilisk', m.shape)
    if len(sys.argv) > 1:
        kb.sheet([('basilisk', m)], sys.argv[1], sides=('front', 'left', 'back'), scale=5)
