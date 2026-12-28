#!/usr/bin/env python3
"""The last wild people in the block look, reshaped from rigged low-poly units as reshape.py's are (no Meshy model):
the warlord and his four marauders, the necromancer and his risen dead, the skinchanger and the vaults' sentinel; and the
delver, who had a low-poly look but no bones.

Each is a unit that already rigs well, its triangles moved and repainted, what it held taken away and its own gear
built on. What is hung on a body here (`drape`: a cloak; `panel`: a banner's cloth) is a thin closed sheet laid just
clear of it, since the model is filled by counting the skins a line crosses (see reshape.py).

Run scripts/rig-lowpoly.py NAME afterwards for the rig.
Usage: scripts/restyle/wildfolk.py [NAME ...]     (all of them without a name)
"""
import sys
sys.dont_write_bytecode = True
import numpy as np
from reshape import (Build, Donor, Shape, blob, box, cone, cut_bands, held_line, horn, lit_faces, paint, shaded, surface_z, tube,
                     ARMS, BONE, BONE_D, CHEST, FARM_L, FARM_R, HAND_L, HAND_R, HEAD, IRON, IRON_D, LEATHER, LEGS, PELVIS, UARM_L, UARM_R)

RED, RED_D = (138, 31, 26), (98, 21, 18)                   # the warlord's rust red
WAR_IRON, WAR_IRON_D, WAR_IRON_DD = (94, 94, 106), (68, 68, 79), (46, 46, 56)
WAR_STEEL, WAR_STEEL_D = (146, 150, 160), (98, 102, 112)
HIDE, HIDE_D, HIDE_DD = (122, 92, 64), (94, 69, 47), (66, 48, 33)
PELT, PELT_L, PELT_D = (84, 60, 44), (112, 82, 60), (54, 38, 29)
TAN, TAN_D = (158, 114, 88), (130, 90, 68)
WAR_EYE = (255, 140, 38)                                   # lit in the game: the warlord's eyes
LEATHER_D = (72, 48, 30)
ROBE, ROBE_D, ROBE_L = (72, 57, 94), (50, 39, 67), (108, 84, 136)   # the necromancer's
DEAD, DEAD_D, DEAD_DD = (150, 160, 132), (118, 128, 104), (84, 92, 76)
WITCH_LIGHT = (115, 255, 128)                              # lit: the necromancer's eyes and his staff's, the risen dead's
RAG, RAG_D = (116, 108, 92), (86, 80, 68)
RUST, RUST_D = (112, 74, 48), (78, 52, 36)
GORE = (62, 22, 20)
SKIN_GREY, SKIN_FOLD, SKIN_DEEP = (150, 146, 140), (120, 114, 108), (88, 82, 78)
PALE_EYE = (255, 246, 200)                                 # lit: the skinchanger's
WORN, WORN_D, APRON, APRON_D = (206, 156, 128), (170, 122, 98), (72, 92, 136), (52, 68, 104)
SENTINEL, SENTINEL_D, SENTINEL_DD = (100, 98, 114), (76, 74, 90), (56, 54, 68)
BRONZE, BRONZE_D = (150, 108, 54), (108, 76, 38)
CRYSTAL_L = (180, 120, 255)                                # lit: the sentinel's heart and eyes, the delver's staff
LAMP = (255, 236, 150)                                     # lit: the delver's
HOOD, HOOD_D = (62, 64, 78), (42, 44, 56)


# ---- painting and shapes ------------------------------------------------------------------------------------

def tone(C, sel, lit, light, dark):
    """The triangles `sel` picks painted: `light` where they face the light, `dark` elsewhere."""
    C[sel & lit] = (*light, 255)
    C[sel & ~lit] = (*dark, 255)


def levels(b, k):
    """What a painter goes by for one of the two meshes: triangles, colours (to change), parts, rgb as it was, how high
    each is (a share of the donor's height), which faces are lit, which are in the owner's colour."""
    T, C, part = b.mesh[k]
    return T, C, part, C[:, :3].astype(int).copy(), (T.mean(1)[:, 1] - b.d.lo) / b.d.H, lit_faces(T), C[:, 3] == 0


def like(rgb, *colours, off=3):
    """Which of `rgb` are one of `colours` (within `off`)."""
    m = np.zeros(len(rgb), bool)
    for c in colours: m |= np.abs(rgb - np.array(c)).max(1) <= off
    return m


def grey(rgb, lo=0, hi=255):
    """Which of `rgb` are metal or stone: no hue to speak of, their brightest channel from `lo` to `hi`."""
    v = rgb.max(1)
    return (v - rgb.min(1) <= 0.13 * v + 6) & (v >= lo) & (v <= hi)


def slab(outline, grip, up, out, thick, edge=0.0):
    """A flat thing (a blade, a skull on a banner): `outline` a list of (along `up`, along `out`) from `grip`, `thick`
    its half thickness in the middle, `edge` at its rim (0: sharp all round). The outline is seen whole from its
    middle."""
    up, out = np.asarray(up, float), np.asarray(out, float)
    side = np.cross(up, out); side /= np.linalg.norm(side)
    P = [np.asarray(grip, float) + up * a + out * o for a, o in outline]
    mid = np.mean(P, 0)
    t = []
    for i in range(len(P)):
        a, b = P[i], P[(i + 1) % len(P)]
        t.append((mid + side * thick, a + side * edge, b + side * edge))
        t.append((mid - side * thick, b - side * edge, a - side * edge))
        if edge > 0: t += [(a + side * edge, a - side * edge, b - side * edge), (a + side * edge, b - side * edge, b + side * edge)]
    t = np.array(t)
    n = np.cross(t[:, 1] - t[:, 0], t[:, 2] - t[:, 0])
    if (n * (t.mean(1) - mid)).sum() < 0: t = t[:, ::-1]
    return t


def sheet(grid, thick):
    """A thin closed sheet: `grid` rows of points, `thick` its thickness, put behind them (toward -z)."""
    F = np.asarray(grid, float)
    B = F - np.array([0, 0, thick])
    n, m = F.shape[:2]
    t = []
    for i in range(n - 1):
        for j in range(m - 1):
            a, b, c, d = F[i, j], F[i, j + 1], F[i + 1, j + 1], F[i + 1, j]
            t += [(a, c, b), (a, d, c)] if (i + j) % 2 else [(a, d, b), (b, d, c)]
            a, b, c, d = B[i, j], B[i, j + 1], B[i + 1, j + 1], B[i + 1, j]
            t += [(a, b, c), (a, c, d)] if (i + j) % 2 else [(a, b, d), (b, c, d)]
    def rim(p, q, pb, qb): t.extend([(p, q, qb), (p, qb, pb)])
    for j in range(m - 1):
        rim(F[0, j], F[0, j + 1], B[0, j], B[0, j + 1])
        rim(F[-1, j + 1], F[-1, j], B[-1, j + 1], B[-1, j])
    for i in range(n - 1):
        rim(F[i + 1, 0], F[i, 0], B[i + 1, 0], B[i, 0])
        rim(F[i, -1], F[i + 1, -1], B[i, -1], B[i + 1, -1])
    return np.array(t)


def drape(b, top, bottom, wide, rows=9, cols=9, gap=0.01, thick=0.018, folds=0.014, flare=0.1, ragged=0.035, x=None):
    """A cloak: from the level `top` to `bottom` (shares of the height from the feet, on the reshaped model), `wide` its
    half width at the top and at the bottom, hanging clear of whatever stands out behind the body, in folds that deepen
    downward, its hem ragged."""
    H, T = b.d.H, b.mesh['near'][0]
    cx = b.d.cx if x is None else x
    lo = T[..., 1].min()
    mid = T.mean(1)
    grid, back = [], None
    for i in range(rows):
        s = i / (rows - 1)
        y = lo + (top + (bottom - top) * s) * H
        w = (wide[0] + (wide[1] - wide[0]) * s) * H
        row = []
        line = []
        for j in range(cols):
            u = 2 * j / (cols - 1) - 1
            near = (np.abs(T[..., 0].mean(1) - (cx + u * w)) < 0.05 * H) & (np.abs(mid[:, 1] - y) < 0.04 * H)
            line.append(T[near][..., 2].min() if near.any() else np.nan)
        line = np.array(line)
        fill = np.nanmax(line) if np.isfinite(line).any() else (back.max() if back is not None else b.d.cz)
        line = np.where(np.isfinite(line), line, fill)
        # cloth does not go in where the body does: no nearer the front than the cloth over it, but for its own fall
        line = np.minimum(line, back) if back is not None else line
        line = np.minimum(line, np.convolve(np.pad(line, 1, mode='edge'), [0.25, 0.5, 0.25], mode='valid'))
        back = line
        for j in range(cols):
            u = 2 * j / (cols - 1) - 1
            z = line[j] - (gap + flare * s * s) * H - folds * H * (0.3 + s) * (1 if j % 2 else -1)
            yy = y - (ragged * H * (1 if j % 2 else -0.4) if i == rows - 1 else 0)
            row.append((cx + u * w, yy, z))
        grid.append(row)
    return sheet(grid, thick * H)


def skull(b, at, r, back=False, flat=0.75):
    """A skull facing +z (or -z) at `at`, `r` its half width, `flat` how deep it is for that (small: laid on a banner):
    its cranium, cheekbones and toothed jaw, two dark eyes and the hole of its nose."""
    s = -1 if back else 1
    at = np.asarray(at, float)
    dark = (24, 18, 18)
    b.add(shaded(blob(at, r, 61, squash=(1.0, 0.92, flat), rough=0.04), BONE, BONE_D))
    b.add(shaded(box(at + np.array([0, -0.8 * r, s * 0.25 * flat * r]), (0.62 * r, 0.24 * r, 0.62 * flat * r)), BONE, BONE_D))
    b.add(shaded(box(at + np.array([0, -1.22 * r, s * 0.25 * flat * r]), (0.46 * r, 0.15 * r, 0.5 * flat * r)), BONE_D, BONE_D))
    face = s * 0.86 * flat * r
    for sg in (-1, 1): b.add(paint(blob(at + np.array([sg * 0.38 * r, -0.14 * r, face]), 0.27 * r, 62, squash=(1.0, 0.95, 0.5 * flat), rough=0.0), dark))
    b.add(paint(cone(at + np.array([0, -0.62 * r, s * 0.9 * flat * r]), at + np.array([0, -0.34 * r, s * 0.92 * flat * r]), 0.13 * r, sides=3), dark))
    for x in (-0.24, 0.0, 0.24): b.add(paint(box(at + np.array([x * r, -1.06 * r, s * 0.86 * flat * r]), (0.035 * r, 0.2 * r, 0.07 * r)), dark))


def cap_horns(b, length, r, y=0.62, inset=0.012, up=0.8, out=0.55, z=0.0, colours=(BONE, BONE_D)):
    """Two horns from the sides of the head at `y` (a share of its height; from where its surface is there, `inset` of
    the donor's height in), out and curving up."""
    c, h, lo, hi = b.head
    H = b.d.H
    T, _, part = b.mesh['near']
    P = T[part == HEAD].reshape(-1, 3)
    at = lo[1] + y * 2 * h[1]
    ring = P[np.abs(P[:, 1] - at) < 0.025 * H]
    for sg in (-1, 1):
        base = np.array([(ring[:, 0].max() if sg > 0 else ring[:, 0].min()) - sg * inset * H, at, c[2] + z * h[2]])
        L = length * H
        pts = [base + np.array([sg * out * 0.75 * L, 0.14 * up * L, 0.03 * L]), base + np.array([sg * out * 1.05 * L, 0.55 * up * L, 0.08 * L]),
               base + np.array([sg * out * 0.95 * L, 1.0 * up * L, 0.16 * L])]
        b.add(shaded(horn(base, pts, r * H, sides=6), *colours))


# ---- the warlord and his warband (MonsterSystem.Warlord.cs) ----------------------------------------------------------

def warlord():
    """The Settlers' breachmaster made a raider chief: his plate blackened, his horned helm's horns bone and a crown of
    iron spikes round it, his eyes burning orange through its slit, a skull on his breastplate, spikes on his pauldrons,
    a war-kilt and a long ragged cloak in rust red, a great cleaver in the fist for his maul, and on his back a tall war
    banner, red with a white skull, so that he is known across the field."""
    d = Donor('breachmaster')
    b = Build(d, Shape(sx=1.06, sz=1.05, head=1.06))
    side = d.weapon_hand()
    grip0, ax = held_line(d, side)
    out = -1 if side == 'L' else 1
    ax = np.array([out * 0.42, 1.0, 0.62]); ax /= np.linalg.norm(ax)      # held up, and out clear of his shoulder
    off = grip0 - d.J['hand' + side]
    b.drop(lambda k: d.item(k, side, beyond=0.05) & ~like(b.mesh[k][1][:, :3].astype(int), (214, 154, 120)))    # but his fingers
    H = d.H
    for k in b.mesh:
        T, C, part, rgb, y, lit, team = levels(b, k)
        blue = (rgb[:, 2] > rgb[:, 0] + 8) & ~team
        light = blue & (rgb.max(1) >= 72)
        C[blue] = (*WAR_IRON_D, 255); C[blue & lit] = (*WAR_IRON, 255); C[light] = (*WAR_STEEL_D, 255)
        head = part == HEAD
        horny = team & head & (y > (d.J['neck'][1] - d.lo) / H + 0.05)
        cloth = team & ~horny
        plate = cloth & (part == CHEST)
        tone(C, plate, lit, WAR_IRON, WAR_IRON_DD)
        tone(C, cloth & ~plate, lit, RED, RED_D)
        tone(C, horny, lit, BONE, BONE_D)
        tone(C, like(rgb, (62, 48, 34), (75, 63, 56)) & np.isin(part, (11, 13)), lit, HIDE_DD, (44, 32, 24))
        flesh = like(rgb, (214, 154, 120))
        tone(C, flesh & head, lit, WAR_IRON_DD, WAR_IRON_DD)
        tone(C, flesh & ~head, lit, WAR_IRON, WAR_IRON_DD)               # black gauntlets
        tone(C, like(rgb, (128, 106, 92), (94, 83, 76)), lit, WAR_STEEL, WAR_STEEL_D)
    b.warp()
    return finish_warlord(b, side, ax, off, H)


def finish_warlord(b, side, ax, off, H):
    c, h, lo, hi = b.head
    d = b.d
    near, part = b.mesh['near'][0], b.mesh['near'][2]
    # the helm without its horns: where the eyes and the crown go by
    helm = near[(part == HEAD) & (np.abs(near.mean(1)[:, 0] - c[0]) < 0.5 * h[0])].reshape(-1, 3)
    top = helm[:, 1].max()
    neck = b.d.joint('neck', b.s, CHEST)
    ey = neck[1] + 0.52 * (top - neck[1])
    # eyes burning orange through the slit
    slit = lambda x: helm[(np.abs(helm[:, 1] - ey) < 0.03 * H) & (np.abs(helm[:, 0] - x) < 0.02 * H)][:, 2].max()
    b.add(paint(box((c[0], ey, slit(c[0]) - 0.006 * H), (0.046 * H, 0.011 * H, 0.012 * H)), (12, 10, 12)))
    for sg in (-1, 1):
        x = c[0] + sg * 0.024 * H
        b.add(paint(box((x, ey, slit(c[0]) + 0.004 * H), (0.013 * H, 0.008 * H, 0.008 * H)), WAR_EYE, lit=True))
    # a crown of iron spikes round the helm
    ring = helm[(helm[:, 1] > top - 0.05 * H)]
    rx, rz = (ring[:, 0].max() - ring[:, 0].min()) / 2, (ring[:, 2].max() - ring[:, 2].min()) / 2
    rc = np.array([c[0], top - 0.028 * H, (ring[:, 2].max() + ring[:, 2].min()) / 2])
    for i in range(7):
        a = 2 * np.pi * (i + 0.5) / 7
        out = np.array([np.sin(a) * rx * 0.8, 0, np.cos(a) * rz * 0.8])
        b.add(shaded(cone(rc + out, rc + out * 1.35 + np.array([0, (0.075 if i % 2 else 0.055) * H, 0]), 0.013 * H, sides=4), WAR_STEEL, WAR_STEEL_D))
    # the skull on his breastplate
    w = b.d.joint('waist', b.s, CHEST)
    sy = w[1] + 0.66 * (neck[1] - w[1])
    skull(b, (w[0], sy, surface_z(near, w[0], sy) + 0.004 * H), 0.052 * H)
    # spikes on his pauldrons
    for sg, s in ((-1, 'L'), (1, 'R')):
        sh = b.d.joint('shoulder' + s, b.s, CHEST)
        for dx, dz, L in ((0.02, 0.0, 0.1), (0.07, -0.03, 0.085), (0.06, 0.045, 0.075)):
            x, z = sh[0] + sg * dx * H, sh[2] + dz * H
            col = near[(np.abs(near.mean(1)[:, 0] - x) < 0.03 * H) & (np.abs(near.mean(1)[:, 2] - z) < 0.03 * H)]
            if not len(col): continue
            base = np.array([x, col[..., 1].max() - 0.02 * H, z])
            b.add(shaded(cone(base, base + np.array([sg * (0.25 + 4 * dx) * L * H, L * H, dz * 0.8 * H]), 0.02 * H, sides=5), WAR_STEEL, WAR_STEEL_D))
    # his cloak, and the banner on his back: a pole, a bar across its top and the cloth hanging from it
    b.add(shaded(drape(b, 0.79, 0.1, (0.17, 0.33)), RED, RED_D))
    back = near[(np.abs(near.mean(1)[:, 0] - w[0]) < 0.06 * H) & (near.mean(1)[:, 1] > w[1]) & (near.mean(1)[:, 1] < neck[1])][..., 2].min()
    foot = np.array([w[0], w[1] + 0.02 * H, back - 0.07 * H])
    tip = foot + np.array([0, 1.12 * H, -0.05 * H])
    b.add(paint(tube([foot, tip], 0.014 * H, sides=6), LEATHER_D))
    b.add(shaded(cone(tip, tip + np.array([0, 0.09 * H, 0]), 0.026 * H, sides=4), WAR_STEEL, WAR_STEEL_D))
    bar = tip + np.array([0, -0.05 * H, -0.004 * H])
    b.add(paint(tube([bar + np.array([-0.25 * H, 0, 0]), bar + np.array([0.25 * H, 0, 0])], 0.012 * H, sides=5), LEATHER_D))
    rows, cols, tall = 6, 7, 0.44
    grid = [[(bar[0] + (2 * j / (cols - 1) - 1) * 0.235 * H,
              bar[1] - (0.012 + tall * i / (rows - 1)) * H - (0.055 * H * (1 if j % 2 else -0.3) if i == rows - 1 else 0),
              bar[2] - 0.03 * H + 0.012 * H * np.sin(1.4 * j + 1.1 * i) * (0.2 + i / rows)) for j in range(cols)] for i in range(rows)]
    b.add(shaded(sheet(grid, 0.014 * H), RED, RED_D))
    for back in (False, True):
        skull(b, bar + np.array([0, -0.2 * H, (-0.052 if back else -0.02) * H]), 0.085 * H, back=back, flat=0.3)
    # his cleaver: a long haft through the fist and a great broad blade, its back straight, its belly heavy to the point
    g = b.hand(side) + off
    front = np.array([0, 0, 1.0]); front -= ax * front.dot(ax); front /= np.linalg.norm(front)
    b.add(paint(tube([g - ax * 0.16 * H, g + ax * 0.2 * H], 0.015 * H, sides=6), LEATHER_D))
    b.add(shaded(blob(g - ax * 0.17 * H, 0.026 * H, 71, rough=0.1), WAR_IRON, WAR_IRON_DD))
    b.add(shaded(box(g + ax * 0.19 * H, (0.022 * H, 0.03 * H, 0.03 * H)), WAR_IRON, WAR_IRON_DD))
    blade = [(0.2, -0.035), (0.2, 0.05), (0.25, 0.1), (0.36, 0.14), (0.49, 0.16), (0.57, 0.13), (0.64, 0.02), (0.56, -0.045), (0.38, -0.035)]
    b.add(shaded(slab([(a * H, o * H) for a, o in blade], g, ax, front, 0.014 * H, 0.004 * H), WAR_STEEL, WAR_STEEL_D))
    return b


def raider(b, pelt=None, skin=(), hide=(), cap=None):
    """A donor's colours turned to the warband's: its owner's colour to rust-red rags, `skin` tanned, `hide` hide, the
    greys `pelt` picks (of the triangles' colours, parts and heights) a shaggy brown pelt, those `cap` picks dark iron."""
    for k in b.mesh:
        T, C, part, rgb, y, lit, team = levels(b, k)
        if pelt is not None:
            m = pelt(rgb, part, y) & ~team
            v = rgb.max(1)
            C[m] = (*PELT, 255); C[m & (v > 128)] = (*PELT_L, 255); C[m & (v < 112)] = (*PELT_D, 255)
        if cap is not None: tone(C, cap(rgb, part, y) & ~team, lit, WAR_IRON, WAR_IRON_DD)
        tone(C, like(rgb, *hide) & ~team, lit, HIDE, HIDE_D)
        tone(C, like(rgb, *skin) & ~team, lit, TAN, TAN_D)
        tone(C, team, lit, RED, RED_D)


def empty_hand(b, side):
    """What the donor's hand on `side` holds taken away; the point its line goes through in the fist (from the hand's
    joint) and the line's direction, for what is put there instead."""
    grip, ax = held_line(b.d, side)
    b.drop(lambda k: b.d.item(k, side, beyond=0.05))
    return grip - b.d.J['hand' + side], ax


def across(ax, toward=(0, 0, 1.0)):
    """The direction square to `ax` nearest `toward`: which way an edge faces."""
    v = np.asarray(toward, float) - ax * np.dot(toward, ax)
    return v / np.linalg.norm(v)


def marauder():
    """The Settlers' wolfheart made a raider: the wolf's pelt a shaggy brown one with horns where its ears were, rust-red
    rags over hide, a stripe of red war paint across the face, a broad bearded axe in the fist and a hatchet in the other."""
    d = Donor('wolfheart')
    b = Build(d, Shape())
    H = d.H
    side = d.weapon_hand()
    hands = (HAND_L, HAND_R)
    raider(b, pelt=lambda c, p, y: grey(c, 90) & ~np.isin(p, hands), skin=((216, 149, 124), (198, 135, 112)))
    off, _ = empty_hand(b, side)
    out = -1 if side == 'L' else 1
    ax = np.array([out * 0.3, -0.25, 1.0]); ax /= np.linalg.norm(ax)       # carried out in front of him, clear of the arm
    top = (d.meshes['near'][0][d.meshes['near'][2] == HEAD][..., 1].max() - d.lo) / H
    ears = lambda k: (b.mesh[k][2] == HEAD) & (b.mesh[k][0][..., 1].max(1) > d.lo + (top - 0.045) * H)
    b.drop(ears)
    b.warp()
    war_paint(b)
    cap_horns(b, 0.17, 0.028, y=0.86)
    g = b.hand(side) + off
    edge = across(ax, (0, -0.2, 1.0))
    b.add(paint(tube([g - ax * 0.1 * H, g + ax * 0.36 * H], 0.014 * H, sides=6), LEATHER_D))
    blade = [(0.22, 0.0), (0.2, 0.05), (0.1, 0.1), (0.13, 0.155), (0.24, 0.175), (0.35, 0.15), (0.36, 0.1), (0.325, 0.05), (0.32, 0.0)]
    b.add(shaded(slab([(a * H, o * H) for a, o in blade], g, ax, edge, 0.017 * H, 0.003 * H), WAR_STEEL, WAR_STEEL_D))
    b.add(shaded(box(g + ax * 0.27 * H, (0.024 * H, 0.03 * H, 0.03 * H)), WAR_IRON, WAR_IRON_DD))
    return b


def marauder_shield():
    """The Settlers' spearman made a raider: horns on his iron coif, rust-red rags, the round shield hide on wood with an
    iron rim and a red slash of paint, a spiked club in the fist for his spear."""
    d = Donor('spearman')
    b = Build(d, Shape(sx=1.04))
    H = d.H
    side = d.weapon_hand()
    arm = FARM_R if side == 'L' else FARM_L
    for k in b.mesh:                                        # the shield before the rags: its face is in the owner's colour
        T, C, part, rgb, y, lit, team = levels(b, k)
        tone(C, team & (part == arm), lit, HIDE, HIDE_D)
        tone(C, like(rgb, (147, 122, 98), (171, 157, 137)) & (part == arm), lit, WAR_IRON, WAR_IRON_DD)
    raider(b, cap=lambda c, p, y: grey(c, 70))
    off, ax = empty_hand(b, side)
    b.warp()
    cap_horns(b, 0.18, 0.03, y=0.7)
    g = b.hand(side) + off
    if ax[1] < 0: ax = -ax
    b.add(paint(tube([g - ax * 0.1 * H, g + ax * 0.14 * H, g + ax * 0.24 * H, g + ax * 0.4 * H, g + ax * 0.44 * H], np.array([0.014, 0.016, 0.03, 0.044, 0.026]) * H, sides=7), (96, 66, 42)))
    u = across(ax); v = np.cross(ax, u)
    for i in range(9):
        a = i * 2.4; out = u * np.cos(a) + v * np.sin(a)
        root = g + ax * (0.26 + 0.02 * i) * H + out * 0.03 * H
        b.add(shaded(cone(root, root + out * 0.05 * H, 0.012 * H, sides=4), WAR_STEEL, WAR_STEEL_D))
    return b


def marauder_pike():
    """The Settlers' militia made a raider: horns on his iron hat, rust-red rags and hide, no shield, and in the fist for
    his pitchfork a pike longer than he is by half, a red rag tied under its iron head."""
    d = Donor('militia')
    b = Build(d, Shape())
    H = d.H
    side = d.weapon_hand()
    other = 'R' if side == 'L' else 'L'
    raider(b, cap=lambda c, p, y: grey(c, 70) & (p == HEAD), skin=((246, 172, 131),), hide=((59, 63, 65), (81, 84, 85)))
    off, ax = empty_hand(b, side)
    down = strapless(b, other)
    b.warp()
    fist(b, other, down, (TAN, TAN_D))
    war_paint(b)
    cap_horns(b, 0.17, 0.028, y=0.8)
    g = b.hand(side) + off
    if ax[1] < 0: ax = -ax
    top = g + ax * 1.0 * H
    b.add(paint(tube([g - ax * 0.5 * H, top], 0.013 * H, sides=6), LEATHER_D))
    u = across(ax)
    head = [(0.98, 0.0), (1.03, 0.032), (1.2, 0.0), (1.03, -0.032)]
    b.add(shaded(slab([(a * H, o * H) for a, o in head], g, ax, u, 0.014 * H, 0.002 * H), WAR_STEEL, WAR_STEEL_D))
    rag = g + ax * 0.94 * H
    b.add(shaded(blob(rag, 0.024 * H, 72, rough=0.15), RED, RED_D))
    for dz, dy in ((-0.05, -0.12), (-0.085, -0.075)):
        b.add(shaded(cone(rag, rag + np.array([0.01, dy, dz]) * H, 0.018 * H, 0.006 * H, sides=4, u=(1, 0, 0)), RED, RED_D))
    return b


def marauder_bow():
    """The Settlers' ranger made a raider: his wolf's pelt brown and horned, rust-red rags under it, his bow of horn."""
    d = Donor('ranger')
    b = Build(d, Shape())
    H = d.H
    side = d.weapon_hand()
    hand = HAND_R if side == 'R' else HAND_L
    raider(b, pelt=lambda c, p, y: grey(c, 72) & ~np.isin(p, (HAND_L, HAND_R)), skin=(), hide=((100, 86, 67), (55, 48, 38)))
    for k in b.mesh:
        T, C, part, rgb, y, lit, team = levels(b, k)
        tone(C, like(rgb, (20, 38, 30)), lit, RED, RED_D)
        tone(C, like(rgb, (15, 12, 18)), lit, PELT_D, (40, 28, 22))
        tone(C, (part == HEAD) & like(rgb, (192, 131, 71)), lit, TAN, TAN_D)
        bow = (part == hand) & like(rgb, (192, 131, 71))
        tone(C, bow, lit, BONE, BONE_D)
    b.warp()
    war_paint(b)
    cap_horns(b, 0.17, 0.028, y=0.84)
    return b


def war_paint(b, y=0.7, high=0.1):
    """A stripe of red war paint across the bare skin of the face."""
    c, h, lo, hi = b.head
    for k in b.mesh:
        T, C, part = b.mesh[k]
        skin = (part == HEAD) & like(C[:, :3].astype(int), TAN, TAN_D, off=1)
        if not skin.any(): continue
        P = T[skin].reshape(-1, 3)
        a, z = P[:, 1].min(), P[:, 1].max()
        mid = a + (z - a) * y
        T2, src = cut_bands(T, skin, (z - a) * high * 2, mid - (z - a) * high)
        C, part = C[src], part[src]
        sel = (part == HEAD) & like(C[:, :3].astype(int), TAN, TAN_D, off=1) & (np.abs(T2.mean(1)[:, 1] - mid) < (z - a) * high)
        C[sel] = (*RED, 255)
        b.mesh[k] = [T2, C, part]


# ---- the necromancer and his risen dead (MonsterSystem.Necromancers.cs) ------------------------------------------------

def necromancer():
    """The Settlers' seer made a necromancer: drawn out thin and stooped, his robe black with a violet lining and its hem
    and sleeves in tatters, a sunken grey-green face with green witch-light for eyes deep in the hood, a string of teeth
    and a small skull at the breast, and on his blackened staff for its crystal a skull whose eyes burn green."""
    d = Donor('seer')
    b = Build(d, Shape(sx=0.84, sz=0.92, head=0.98, legs=1.05, arms=1.08, lean=0.1, weld=0.08))
    H = d.H
    side = d.weapon_hand()
    hand = HAND_L if side == 'L' else HAND_R
    T, C, part = d.meshes['near']
    gem = (part == hand) & like(C[:, :3].astype(int), (103, 217, 223))
    top = T[gem].reshape(-1, 3)
    top = np.array([(top[:, 0].min() + top[:, 0].max()) / 2, top[:, 1].min(), (top[:, 2].min() + top[:, 2].max()) / 2])
    b.drop(lambda k: (b.mesh[k][2] == hand) & (b.mesh[k][0].mean(1)[:, 1] > top[1] - 0.004 * H))
    for k in b.mesh:
        T, C, part, rgb, y, lit, team = levels(b, k)
        tone(C, team, lit, ROBE, ROBE_D)
        patch = team & (np.arange(len(C)) % 17 == 0) & ~np.isin(part, (HEAD,))
        C[patch] = (*ROBE_L, 255)
        tone(C, like(rgb, (61, 49, 73)), lit, ROBE_L, ROBE_D)
        tone(C, like(rgb, (234, 164, 123), (245, 183, 138), (151, 113, 92)), lit, DEAD, DEAD_D)
        face = (part == HEAD) & ~team                         # what is under the hood: hardly to be seen but for the eyes
        tone(C, face, lit, DEAD_DD, (40, 42, 40))
        band = face & grey(rgb, 120)                          # the seer's blindfold: where his eyes are
        tone(C, band, lit, (58, 52, 66), (40, 36, 48))
        if k == 'near': blind = band.copy()
        tone(C, like(rgb, (75, 47, 32), (78, 56, 34), (82, 57, 42)), lit, (52, 42, 40), (30, 24, 24))
        tone(C, like(rgb, (212, 164, 101), (196, 146, 82)), lit, BONE, BONE_D)
    b.warp()
    eyes_at(b, WITCH_LIGHT, middle(b.mesh['near'][0], blind), apart=0.0135, size=0.0062)
    tatters(b, (ROBE, ROBE_D), like_=(ROBE, ROBE_D, ROBE_L))
    # the string of teeth and the little skull at his breast
    near = b.mesh['near'][0]
    neck, w = b.d.joint('neck', b.s, CHEST), b.d.joint('waist', b.s, CHEST)
    for i in range(-3, 4):
        x = neck[0] + i * 0.022 * H; y = neck[1] - (0.085 - 0.0055 * i * i) * H
        z = surface_z(near, x, y)
        if i == 0: skull(b, (x, y - 0.012 * H, z + 0.006 * H), 0.024 * H)
        else: b.add(shaded(cone((x, y + 0.008 * H, z + 0.002 * H), (x, y - 0.024 * H, z + 0.008 * H), 0.0085 * H, sides=4), BONE, BONE_D))
    # the skull on his staff
    at = b.d.warp(top[None], np.array([hand]), b.s)[0]
    crowned(b, at + np.array([0, 0.055 * H, 0.0]), 0.06 * H)
    return b


def crowned(b, at, r):
    """A staff's skull: horned, its eyes burning with witch-light."""
    b.add(shaded(blob(at, r, 61, squash=(0.95, 0.95, 1.05), rough=0.04), BONE, BONE_D))
    b.add(shaded(box(at + np.array([0, -0.92 * r, 0.35 * r]), (0.5 * r, 0.26 * r, 0.5 * r)), BONE, BONE_D))
    for sg in (-1, 1):
        b.add(paint(blob(at + np.array([sg * 0.4 * r, -0.08 * r, 0.93 * r]), 0.27 * r, 62, squash=(1, 0.9, 0.5), rough=0.0), WITCH_LIGHT, lit=True))
        base = at + np.array([sg * 0.72 * r, 0.45 * r, 0])
        b.add(shaded(horn(base, [base + np.array([sg * 0.55, 0.35, 0]) * r, base + np.array([sg * 0.7, 1.05, 0.1]) * r], 0.24 * r, sides=5), (52, 42, 40), (30, 24, 24)))


def eyes_at(b, rgb, where, apart, size, one=False):
    """Two small lit eyes on the face at the height of `where` (a point), `apart` either side of it and `size` their
    half height (shares of the donor's height); only the one on the +x side with `one`."""
    H = b.d.H
    T, C, part = b.mesh['near']
    face = T[part == HEAD]
    out = []
    for sg in ((1,) if one else (-1, 1)):
        x, y = where[0] + sg * apart * H, where[1]
        P = face.reshape(-1, 3)
        near = P[(np.abs(P[:, 0] - x) < 0.03 * H) & (np.abs(P[:, 1] - y) < 0.03 * H)]
        try: z = surface_z(face, x, y)
        except ValueError: z = near[:, 2].max()
        out.append(box((x, y, z + 0.002 * H), (size * 1.25 * H, size * H, 0.007 * H)))
    b.add(paint(np.concatenate(out), rgb, lit=True))


def middle(T, sel):
    """The middle of the box round the triangles `sel` picks."""
    P = T[sel].reshape(-1, 3)
    return (P.min(0) + P.max(0)) / 2


def tatters(b, colours, like_, n=12, long=0.06):
    """Strips hanging from a robe's hem, all round it: from its lowest points, `long` their length."""
    H = b.d.H
    T, C, part = b.mesh['near']
    robe = like(C[:, :3].astype(int), *like_, off=1) & np.isin(part, (PELVIS,) + LEGS)
    P = np.unique(T[robe].reshape(-1, 3), axis=0)
    a = np.arctan2(P[:, 0] - b.d.cx, P[:, 2] - b.d.cz)
    for i in range(n):
        m = np.abs(a - (-np.pi + 2 * np.pi * (i + 0.5) / n)) < np.pi / n
        if not m.any(): continue
        p = P[m][np.argmin(P[m][:, 1])]
        L = long * (0.6 + 0.4 * ((i * 7) % 5) / 2) * H
        L = min(L, p[1] - T[..., 1].min() - 0.004 * H)
        if L < 0.012 * H: continue
        b.add(shaded(cone(p + np.array([0, 0.002 * H, 0]), p + np.array([0, -L, 0]), 0.024 * H, 0.008 * H, sides=4, u=(np.cos(a[m].mean()), 0, -np.sin(a[m].mean()))), *colours))


def risen_dead():
    """The Settlers' militia made one of the risen dead: grey-green and rotting in the rags of his coat, his hat and
    buckles rusted, his breast torn open on bare ribs, a shin gone to the bone, one eye lit and one gone dark, his shield
    lost and the stump of a rusted sword in his fist for the pitchfork. Bent forward, his arms hang long."""
    d = Donor('militia')
    b = Build(d, Shape(sx=0.93, sz=0.9, head=0.98, arms=1.1, lean=0.16, weld=0.08))
    H = d.H
    side = d.weapon_hand(); other = 'R' if side == 'L' else 'L'
    off, ax = empty_hand(b, side)
    down = strapless(b, other)
    waist, neck = (d.J['waist'][1] - d.lo) / H, (d.J['neck'][1] - d.lo) / H
    for k in b.mesh:
        T, C, part, rgb, y, lit, team = levels(b, k)
        mid = T.mean(1)
        flesh = like(rgb, (246, 172, 131))
        tone(C, team, lit, RAG, RAG_D)
        torn = team & (np.arange(len(C)) % 7 == 0) & np.isin(part, ARMS + (PELVIS,))
        C[torn] = (*DEAD_D, 255)
        tone(C, flesh, lit, DEAD, DEAD_D)
        tone(C, grey(rgb, 100) & ~team, lit, RUST, RUST_D)
        tone(C, grey(rgb, 0, 99) & np.isin(part, LEGS + (PELVIS,)), lit, (112, 104, 94), (82, 76, 70))
        tone(C, grey(rgb, 0, 99) & np.isin(part, ARMS), lit, RAG, RAG_D)
        jaw = (part == HEAD) & grey(rgb, 0, 99) & (y < neck + 0.09)
        tone(C, jaw, lit, BONE, BONE_D)
        if k == 'near': face = flesh & (part == HEAD)
        shin = (part == LEGS[1]) & (y > 0.12)
        tone(C, shin, lit, BONE, BONE_D)
        hole = team & (part == CHEST) & (T.mean(1)[:, 2] > d.cz) & (np.abs(mid[:, 0] - d.J['neck'][0] - 0.03 * H) < 0.075 * H) & (y > waist + 0.04) & (y < neck - 0.08)
        C[hole] = (*GORE, 255)
    b.warp()
    eyes_at(b, WITCH_LIGHT, middle(b.mesh['near'][0], face) + np.array([0, 0.012 * H, 0]), apart=0.03, size=0.011, one=True)
    near = b.mesh['near'][0]
    w, n = b.d.joint('waist', b.s, CHEST), b.d.joint('neck', b.s, CHEST)
    # the ribs, over the hole in his coat, and the breastbone they meet at
    for i in range(4):
        pts = []
        y = w[1] + (0.13 + 0.05 * i) * H
        for x in np.linspace(-0.05, 0.1, 6):
            px = w[0] + x * H
            try: pts.append((px, y - 6 * (x - 0.025) ** 2 * H, surface_z(near, px, y) + 0.006 * H))
            except ValueError: pass
        if len(pts) > 2: b.add(shaded(tube(pts, 0.0095 * H, sides=4), BONE, BONE_D))
    fist(b, other, down, (DEAD, DEAD_D))
    g = b.hand(side) + off
    if ax[1] < 0: ax = -ax
    out = -1 if side == 'L' else 1
    ax = np.array([out * 0.25, -0.3, 1.0]); ax /= np.linalg.norm(ax)
    b.add(paint(tube([g - ax * 0.07 * H, g + ax * 0.04 * H], 0.012 * H, sides=5), LEATHER_D))
    b.add(shaded(box(g + ax * 0.05 * H, (0.045 * H, 0.012 * H, 0.014 * H)), RUST, RUST_D))
    blade = [(0.055, -0.02), (0.055, 0.02), (0.2, 0.022), (0.235, 0.004), (0.25, 0.018), (0.275, -0.012), (0.2, -0.022)]
    b.add(shaded(slab([(a * H, o * H) for a, o in blade], g, ax, across(ax, (0, 1.0, 0)), 0.008 * H, 0.002 * H), (120, 106, 92), RUST))
    return b


def strapless(b, side):
    """The militia's shield taken off the arm on `side`, and the hand that held its strap; which way that arm goes on
    from the wrist (for the `fist` put there once the body is warped)."""
    d, H = b.d, b.d.H
    arm = FARM_R if side == 'R' else FARM_L
    wrist = d.J['wrist' + side]
    down = d.J['hand' + side] - wrist; down /= np.linalg.norm(down)
    def shield(k):
        T, C, part = b.mesh[k]
        rgb, held = C[:, :3].astype(int), np.isin(part, (arm, arm + 1))
        return held & (grey(rgb, 100) | like(rgb, (184, 147, 124), (165, 130, 108), (117, 93, 78)) | ((T.mean(1) - wrist) @ down > -0.01 * H))
    b.drop(shield)
    return down


def fist(b, side, down, colours):
    """A plain fist for the hand `strapless` took, on the end of that arm."""
    H = b.d.H
    T, _, part = b.mesh['near']
    P = np.unique(T[np.isin(part, (FARM_R, HAND_R) if side == 'R' else (FARM_L, HAND_L))].reshape(-1, 3), axis=0)
    far = P[np.argsort(P @ down)[-9:]].mean(0)
    b.add(shaded(blob(far + down * 0.024 * H, 0.038 * H, 73, squash=(0.8, 1.1, 1.1), rough=0.12), *colours))


# ---- the skinchanger, the vaults' sentinel, and the delver ------------------------------------------------------------

EAR = 0.05                                                 # how far out from the middle of an elf's head its ears begin


def skinchanger():
    """The Elves' worker made a skinchanger: gaunt and too tall, its arms down past its knees and ending in long fingers,
    its clothes and hair and boots all one loose grey skin in folds, no ears and no face but two pale eyes and a slit; over
    its shoulder and down its back the worn skin of the last worker it was, apron and empty face and all."""
    d = Donor('elves_worker')
    b = Build(d, Shape(sx=0.92, sz=0.95, head=1.04, legs=1.06, arms=1.26, lean=0.1, weld=0.09))
    H = d.H
    skull_ = middle(d.meshes['near'][0], (d.meshes['near'][2] == HEAD) & like(d.meshes['near'][1][:, :3].astype(int), (250, 211, 141)))
    ears = lambda k: (b.mesh[k][2] == HEAD) & (np.abs(b.mesh[k][0][..., 0] - skull_[0]).max(1) > EAR * H)
    def held(k):                                             # the sickle and the basket, but not the breeches behind it
        rgb, part = b.mesh[k][1][:, :3].astype(int), b.mesh[k][2]
        basket = like(rgb, (165, 126, 86), (148, 109, 74), (123, 87, 57), (110, 149, 70), (138, 124, 60), (179, 142, 103), (195, 173, 113), (250, 211, 141))
        beside = (part == HAND_R) & ~like(rgb, (252, 203, 188), (247, 181, 164)) & (b.mesh[k][0].mean(1)[:, 0] > d.J['kneeR'][0] + 0.05 * H)
        return (np.isin(part, (HAND_L, HAND_R)) & basket) | beside | like(rgb, (110, 149, 70))
    b.drop(lambda k: ears(k) | held(k))
    for k in b.mesh:
        T, C, part, rgb, y, lit, team = levels(b, k)
        tone(C, np.ones(len(C), bool), lit, SKIN_GREY, SKIN_FOLD)
        fold = (team & ~lit) | like(rgb, (79, 55, 39), (123, 87, 57), (179, 142, 103))
        C[fold & (np.arange(len(C)) % 3 == 0)] = (*SKIN_DEEP, 255)
        face = (part == HEAD) & like(rgb, (252, 203, 188), (247, 181, 164))
        C[(part == HEAD)] = (*SKIN_GREY, 255); C[(part == HEAD) & ~lit] = (*SKIN_FOLD, 255)
        if k == 'near': bare = face
    b.warp()
    near = b.mesh['near'][0]
    m = middle(near, bare)
    P = near[b.mesh['near'][2] == HEAD]
    eyes_at(b, PALE_EYE, m + np.array([0, 0.016 * H, 0]), apart=0.02, size=0.0085)
    try: b.add(paint(box((m[0], m[1] - 0.03 * H, surface_z(P, m[0], m[1] - 0.03 * H) + 0.001 * H), (0.024 * H, 0.0035 * H, 0.004 * H)), (52, 44, 44)))
    except ValueError: pass
    # long fingers from both hands
    for side in 'LR':
        T, _, part = b.mesh['near']
        hand = T[part == (HAND_L if side == 'L' else HAND_R)].reshape(-1, 3)
        wrist = b.wrist(side)
        way = hand.mean(0) - wrist; way /= np.linalg.norm(way)
        tip = hand[np.argsort((hand - wrist) @ way)[-12:]].mean(0) - way * 0.012 * H
        for i in range(4):
            root = tip + np.array([0, 0, (i - 1.5) * 0.017 * H])
            end = root + way * (0.095 - 0.012 * abs(i - 1.3)) * H + np.array([0, -0.035 * H, (i - 1.5) * 0.016 * H])
            b.add(shaded(horn(root, [(root + end) / 2 + np.array([(0.014 if side == 'R' else -0.014) * H, 0, 0]), end], 0.0125 * H, sides=4), SKIN_FOLD, SKIN_DEEP))
    # the worn skin: down its back from the shoulder, the apron over it, and the empty face hung from its top
    n = b.d.joint('neck', b.s, CHEST)
    lo = near[..., 1].min()
    top = (n[1] - lo) / H - 0.03
    x = n[0] + 0.05 * H
    skin = drape(b, top, top - 0.46, (0.075, 0.115), rows=6, cols=6, gap=0.006, folds=0.01, flare=0.03, ragged=0.06, x=x)
    b.add(shaded(skin, WORN, WORN_D))
    back = skin.reshape(-1, 3)
    at = lambda yy: back[np.abs(back[:, 1] - yy) < 0.06 * H][:, 2].min()
    y1, y2 = lo + (top - 0.17) * H, lo + (top - 0.38) * H
    z = min(at(y1), at(y2)) - 0.012 * H
    b.add(shaded(sheet([[(x - s * H, yy, z), (x, yy, z - 0.004 * H), (x + s * H, yy, z)]
                        for s, yy in ((0.045, y1), (0.075, (y1 + y2) / 2), (0.08, y2))], 0.008 * H), APRON, APRON_D))
    fz = at(lo + (top - 0.08) * H) - 0.008 * H
    fy = lo + (top - 0.075) * H
    b.add(shaded(blob((x, fy, fz - 0.01 * H), 0.052 * H, 81, squash=(0.9, 1.15, 0.28), rough=0.08), WORN, WORN_D))
    for dx, dy, rx, ry in ((-0.018, 0.012, 0.0105, 0.009), (0.018, 0.012, 0.0105, 0.009), (0.0, -0.024, 0.014, 0.011)):
        b.add(paint(box((x + dx * H, fy + dy * H, fz - 0.024 * H), (rx * H, ry * H, 0.004 * H)), (30, 22, 22)))
    return b


def vault_sentinel():
    """The Dwarves' rune golem made a guardian of the old builders: black stone banded in old bronze, its breastplate,
    shoulders, knuckles and brow of bronze, its runes, heart and eyes a violet crystal's light, a shard of it on its brow."""
    d = Donor('rune_golem')
    b = Build(d, Shape(sx=1.08, sz=1.08, legs=0.92, head=1.12, arms=1.06, weld=0.06))
    H = d.H
    for k in b.mesh:
        T, C, part, rgb, y, lit, team = levels(b, k)
        glow = C[:, 3] == 128
        dark = like(rgb, (56, 58, 68), (36, 36, 44))
        tone(C, like(rgb, (118, 116, 112), (150, 148, 142)), lit, SENTINEL, SENTINEL_D)
        tone(C, like(rgb, (84, 82, 80)), lit, SENTINEL_D, SENTINEL_DD)
        tone(C, dark | team, lit, BRONZE, BRONZE_D)
        # bronze over the shoulders, a belt, bands at the wrists and the ankles
        sh = (d.J['shoulderL'][1] - d.lo) / H
        waist = (d.J['waist'][1] - d.lo) / H
        band = (np.isin(part, (UARM_L, UARM_R)) & (y > sh + 0.0)) | (np.isin(part, (PELVIS, CHEST)) & (np.abs(y - waist) < 0.025))
        tone(C, band & ~glow, lit, BRONZE, BRONZE_D)
        C[glow] = (*CRYSTAL_L, 128)
    b.warp()
    c, h, lo, hi = b.head
    root = np.array([c[0], hi[1] - 0.02 * H, c[2] + 0.1 * h[2]])
    b.add(paint(tube([root, root + np.array([0, 0.05 * H, 0.004 * H]), root + np.array([0.004 * H, 0.1 * H, -0.006 * H])], np.array([0.016, 0.02, 0.0]) * H, sides=5), CRYSTAL_L, lit=True))
    for sg in (-1, 1):
        r2 = root + np.array([sg * 0.03 * H, 0, -0.004 * H])
        b.add(paint(cone(r2, r2 + np.array([sg * 0.022 * H, 0.05 * H, 0]), 0.012 * H, sides=5), CRYSTAL_L, lit=True))
    return b


def delver():
    """The Settlers' archer made a guide of the deep caves: his hood and cloak the grey of the rock, his jerkin his
    owner's colour, no bow or quiver; a lamp lit on his brow, a pack with a coil of rope on his back, and in the fist a
    staff tipped with crystal."""
    d = Donor('archer')
    b = Build(d, Shape())
    H = d.H
    side = d.weapon_hand(); other = 'R' if side == 'L' else 'L'
    grip, ax = held_line(d, side)
    off = grip - d.J['hand' + side]
    neck = d.J['neck']
    quiver = lambda k: (b.mesh[k][2] == CHEST) & (b.mesh[k][0].mean(1)[:, 1] > neck[1] + 0.02 * H) & (b.mesh[k][0].mean(1)[:, 2] < neck[2] - 0.02 * H)
    hand = HAND_L if side == 'L' else HAND_R
    bow = lambda k: (b.mesh[k][2] == hand) & ~like(b.mesh[k][1][:, :3].astype(int), (228, 160, 135), (229, 226, 223))
    b.drop(lambda k: bow(k) | quiver(k))
    for k in b.mesh:
        T, C, part, rgb, y, lit, team = levels(b, k)
        front = T.mean(1)[:, 2] > d.cz
        cloak = team & ~((part == CHEST) & front & (y < (neck[1] - d.lo) / H - 0.06))
        tone(C, cloak, lit, HOOD, HOOD_D)
        jerkin = like(rgb, (99, 76, 57)) & np.isin(part, (CHEST, PELVIS))
        C[jerkin & lit] = (215, 0, 0, 0); C[jerkin & ~lit] = (165, 0, 0, 0)
        tone(C, like(rgb, (50, 65, 74), (31, 45, 53)), lit, (70, 60, 52), (48, 42, 38))
    b.warp()
    near, part = b.mesh['near'][0], b.mesh['near'][2]
    w, n = b.d.joint('waist', b.s, CHEST), b.d.joint('neck', b.s, CHEST)
    # the lamp on his brow, on a strap round the hood
    c, h, lo, hi = b.head
    y = lo[1] + 0.74 * 2 * h[1]
    z = surface_z(near[part == HEAD], c[0], y)
    b.add(shaded(box((c[0], y, z + 0.008 * H), (0.03 * H, 0.026 * H, 0.014 * H)), BRONZE, BRONZE_D))
    b.add(paint(box((c[0], y, z + 0.028 * H), (0.02 * H, 0.017 * H, 0.0055 * H)), LAMP, lit=True))
    # the pack: a sack under its flap, a coil of rope hung on it and a blanket rolled over the top
    py = w[1] + 0.34 * (n[1] - w[1])
    back = near[(np.abs(near.mean(1)[:, 0] - w[0]) < 0.1 * H) & (np.abs(near.mean(1)[:, 1] - py) < 0.13 * H)][..., 2].min()
    pc = np.array([w[0], py, back - 0.058 * H])
    b.add(shaded(blob(pc, 0.115 * H, 91, squash=(1.0, 1.25, 0.5), rough=0.07), HIDE, HIDE_D))
    roll = pc + np.array([0, 0.175 * H, 0.0])
    b.add(shaded(tube([roll + np.array([-0.13 * H, 0, 0]), roll + np.array([0.13 * H, 0, 0])], 0.034 * H, sides=7), RAG, RAG_D))
    ring = [pc + np.array([np.sin(a) * 0.062 * H, np.cos(a) * 0.075 * H - 0.02 * H, -0.071 * H]) for a in np.linspace(0, 2 * np.pi, 10)[:-1]]
    for a, e in zip(ring, ring[1:] + ring[:1]):
        b.add(shaded(tube([a + (e - a) * 0.02, a + (e - a) * 0.98], 0.017 * H, sides=5), (196, 176, 128), (156, 136, 96)))
    # the staff, and the crystal on it
    g = b.hand(side) + off
    ax = np.array([(-1 if side == 'L' else 1) * 0.06, 1.0, 0.16]); ax /= np.linalg.norm(ax)
    foot = (g[1] - near[..., 1].min()) / ax[1]
    b.add(paint(tube([g - ax * (foot - 0.004 * H), g + ax * 0.2 * H, g + ax * 0.62 * H], 0.013 * H, sides=6), LEATHER_D))
    tip = g + ax * 0.61 * H
    b.add(paint(tube([tip - ax * 0.012 * H, tip + ax * 0.05 * H, tip + ax * 0.13 * H], np.array([0.014, 0.034, 0.0]) * H, sides=5), CRYSTAL_L, lit=True))
    for sg in (-1, 1):
        e = tip + across(ax, (sg, 0, 0)) * 0.03 * H
        b.add(paint(cone(e, e + ax * 0.06 * H + across(ax, (sg, 0, 0)) * 0.02 * H, 0.012 * H, sides=4), CRYSTAL_L, lit=True))
    return b


MODELS = {'warlord': (warlord, 146), 'marauder': (marauder, 70), 'marauder_shield': (marauder_shield, 70),
          'marauder_pike': (marauder_pike, 104), 'marauder_bow': (marauder_bow, 70),
          'necromancer': (necromancer, 84), 'risen_dead': (risen_dead, 62), 'skinchanger': (skinchanger, 86), 'vault_sentinel': (vault_sentinel, 122),
          'delver': (delver, 82)}


def main(names):
    for n in names or MODELS:
        make, height = MODELS[n]
        make().write(n, height)


if __name__ == '__main__':
    main(sys.argv[1:])
