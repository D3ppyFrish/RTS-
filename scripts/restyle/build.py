"""Builds the Settlers' restyled models (issue #303) from Sawyer's Meshy models. Run: python3 build.py [names...]"""
import os, sys
sys.dont_write_bytecode = True
import numpy as np
import kb

M = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models') + os.sep
GOLD, GOLD_D = (226, 178, 52), (168, 120, 30)
CRIMSON, CRIMSON_D = (150, 22, 28), (104, 14, 20)
STEEL, STEEL_D = (158, 170, 190), (104, 112, 130)
WOOD, WOOD_D = (120, 78, 40), (84, 52, 26)
LEATHER = (110, 72, 40)
FUR, FUR_D, FUR_P = (166, 158, 146), (118, 110, 102), (214, 206, 190)
WHITE = (232, 228, 214)
GLOW = (110, 230, 255)
FIRE = (255, 130, 30)
DARK = (40, 34, 32)

blue = lambda h, s, v: 0.55 < h < 0.68 and s > 0.6
red = lambda h, s, v: (h < 0.03 or h > 0.95) and s > 0.6 and v > 0.45
orange = lambda h, s, v: 0.04 < h < 0.11 and s > 0.6 and v > 0.6


def marshal():
    m = kb.Model(M + 'knight.vox.gz').grow(nz0=6, ny1=4)   # room for a cape behind and a crown above
    m.recolour(blue, GOLD)                                     # the knight's blue tabard turns gold
    # A gold crown round the helm (x 12..22, z 16..28 after the grid grew), points standing above it
    kb.ring(m, 54, 56, GOLD, ref_y=54)
    for (x, z) in ((11, 22), (23, 22), (17, 29), (13, 28), (21, 28), (11, 18), (23, 18), (17, 15)):
        m.box(x, 57, z, x, 58, z, GOLD)
    m.box(17, 58, 29, 17, 58, 29, (200, 20, 40))               # a ruby in the front point
    kb.cape(m, 46, 6, 11, 27, CRIMSON, CRIMSON_D, hem=GOLD_D, flare=5)
    return m



ROYAL, ROYAL_D = (64, 96, 204), (44, 64, 150)
FOREST, FOREST_D = (84, 158, 66), (60, 118, 50)
INDIGO = (86, 66, 182)
OLIVE = (142, 134, 72)
LAMP = (255, 236, 150)
FLAME_BLUE, FLAME_LIGHT, FLAME_DEEP = (120, 220, 255), (225, 250, 255), (70, 150, 235)
POT = (70, 58, 50)
tan = lambda h, s, v: 0.07 < h < 0.13 and 0.3 < s < 0.75 and v > 0.45
white = lambda h, s, v: s < 0.18 and v > 0.75


def master_builder():
    m = kb.Model(M + 'foreman.vox.gz').grow(nz0=3, ny1=4)
    m.recolour(orange, ROYAL)                                   # the foreman's orange shirt turns royal blue
    m.recolour(white, GOLD, box=(0, 20, 0, 35, 50, 51))         # and the white sash gold
    # A wide-brimmed leather hat with a gold band over the hair (head x 10..23, z 23..37 after the grow)
    kb.ring(m, 64, 64, LEATHER, ref_y=62, thick=3, shade=0.08)
    m.box(12, 64, 24, 22, 68, 36, LEATHER, only_empty=True, shade=0.08)
    kb.ring(m, 65, 65, GOLD, ref_y=66)
    # A gold builder's square slung on the back, and a rolled plan
    zb = kb.back_z(m, 36, 8, 26)
    m.box(9, 22, zb - 2, 10, 46, zb - 1, GOLD, shade=0.05).box(9, 22, zb - 2, 24, 23, zb - 1, GOLD, shade=0.05)
    m.box(26, 30, zb + 4, 28, 31, zb + 14, WHITE, shade=0.04).box(26, 30, zb + 8, 28, 31, zb + 9, CRIMSON)
    return m


def siege_engineer():
    m = kb.Model(M + 'foreman.vox.gz').grow(nz0=8, ny1=2)
    m.recolour(orange, OLIVE)
    m.recolour(white, LEATHER, box=(0, 20, 0, 35, 50, 56))
    kb.ring(m, 62, 63, LEATHER, ref_y=62, shade=0.08)             # leather cap
    m.box(12, 64, 26, 22, 65, 36, LEATHER, only_empty=True, shade=0.08)
    zf = kb.front_z(m, 63, 12, 22)                                # brass goggles pushed up on the cap
    m.box(12, 63, zf + 1, 22, 64, zf + 1, DARK).box(13, 63, zf + 2, 16, 64, zf + 2, (200, 160, 70)).box(18, 63, zf + 2, 21, 64, zf + 2, (200, 160, 70))
    m.box(14, 63, zf + 3, 15, 64, zf + 3, (170, 220, 235)).box(19, 63, zf + 3, 20, 64, zf + 3, (170, 220, 235))
    # A crate of fire pots on the back, fuses lit
    zb = kb.back_z(m, 36, 8, 26)
    m.box(8, 24, zb - 8, 26, 44, zb - 1, WOOD, only_empty=True, shade=0.1)
    m.box(8, 30, zb - 8, 26, 30, zb - 1, WOOD_D).box(8, 40, zb - 8, 26, 40, zb - 1, WOOD_D)
    for i, x in enumerate((10, 16, 22)):
        m.ball(x + 1.5, 48, zb - 4.5, 3.6, POT, shade=0.12)
        m.box(x + 1, 52, zb - 5, x + 2, 54, zb - 4, FIRE)
        m.box(x + 1, 55, zb - 5, x + 1, 55, zb - 5, (255, 220, 90))
    return m


def bowmaster():
    m = kb.Model(M + 'longbowman.vox.gz').grow(nz0=4, nx0=2, nx1=2, ny1=4)
    m.recolour(red, FOREST)                                       # the longbowman's red turns forest green
    m.recolour(tan, GOLD, box=(0, 0, 0, 9, 70, 40))               # a gilded bow
    kb.ring(m, 45, 46, GOLD, ref_y=46, xr=(8, 25))                 # gold rim on the helmet brim
    for y in range(53, 60):                                       # a white feather standing from the helm
        m.box(15, y, 10 + (y - 53) // 2, 15, y, 11 + (y - 53) // 2, WHITE)
    m.box(14, 52, 10, 16, 52, 12, GOLD)
    kb.cape(m, 43, 14, 9, 22, FOREST, FOREST_D, hem=GOLD_D, flare=3)
    return m


def horselord():
    m = kb.Model(M + 'lancer.vox.gz').grow(ny1=8)
    m.recolour(red, ROYAL)                                        # the caparison and plume turn royal blue
    # a gold hem along the caparison's bottom edge
    X, Y, Z = m.shape
    royal = {k + 1 for k, c in enumerate(m.pal) if 0.6 < __import__('colorsys').rgb_to_hsv(*(v / 255 for v in c))[0] < 0.7 and c[2] > 80}
    for x in range(X):
        for z in range(Z):
            col = m.c[x, :40, z]
            ys = [y for y in range(40) if col[y] in royal]
            if ys:
                y0 = min(ys)
                m.c[x, y0:y0 + 2, z] = np.where(m.c[x, y0:y0 + 2, z] > 0, m.colour(GOLD), 0)
    # a gold pennant at the lance head
    m.box(12, 84, 58, 12, 88, 66, GOLD, shade=0.05)
    return m


def breachmaster():
    m = kb.Model(M + 'demolisher.vox.gz').grow(ny1=4)
    m.recolour(red, (36, 36, 40))                                 # a black head cloth
    # a steel helm with a brow lamp over the cloth (head x 9..25, z 17..30, top y 61)
    m.ball(17, 58, 23.5, 9, STEEL, sy=0.6, only_empty=True, shade=0.08)
    kb.ring(m, 58, 58, GOLD, ref_y=58, xr=(7, 27), zr=(14, 33))
    zf = kb.front_z(m, 59, 12, 22)
    m.box(15, 58, zf + 1, 18, 61, zf + 2, (60, 54, 48)).box(16, 59, zf + 3, 17, 60, zf + 3, LAMP)
    # gilded pauldrons
    for x0 in (1, 25):
        m.box(x0, 46, 20, x0 + 6, 49, 30, GOLD, only_full=True, shade=0.06)
        kb.ring(m, 49, 50, GOLD, ref_y=48, xr=(x0, x0 + 6), zr=(18, 32))
    # gold hoops on the keg (barrel on the back, z < 17)
    for y in (22, 33, 44):
        m.box(0, y, 0, 33, y, 16, GOLD, only_full=True)
    return m


def archmage():
    m = kb.Model(M + 'battle_mage.vox.gz').grow(ny1=26, nx0=2, nx1=2)
    # the torch's fire turns a cold blue (it glows: see the rig)
    fl = lambda h, s, v: (h < 0.17 or h > 0.95) and s > 0.45 and v > 0.7
    X, Y, Z = m.shape
    for k in range(len(m.pal)):
        pass
    sub = m.c[:, 46:, :]
    import colorsys
    for k in np.unique(sub):
        if not k: continue
        h, s, v = colorsys.rgb_to_hsv(*(c / 255 for c in m.pal[k - 1]))
        if fl(h, s, v):
            sub[sub == k] = m.colour(FLAME_LIGHT if v > 0.95 and s < 0.6 else FLAME_BLUE if v > 0.85 else FLAME_DEEP)
    m.recolour(orange, INDIGO, box=(0, 0, 0, 40, 44, 40))
    m.recolour(lambda h, s, v: (h < 0.04 or h > 0.95) and s > 0.5, INDIGO, box=(0, 0, 0, 40, 44, 40))
    # steel pauldrons gilded
    m.recolour(lambda h, s, v: s < 0.15 and 0.35 < v < 0.8, GOLD, box=(9, 30, 0, 35, 40, 30))
    # a tall pointed hat with a wide brim (head about x 9..24, z 2..21, top y 50)
    cx, cz = 16.5, 11.5
    for y in range(48, 70):
        t = (y - 48) / 22
        r = 8.5 * (1 - t) + 0.8
        lean = int(4 * t * t)
        m.ball(cx, y, cz - lean, r, INDIGO if y != 50 else GOLD, sy=0.5, shade=0.06)
    m.ball(cx, 48, cz, 12, INDIGO, sy=0.12, only_empty=True, shade=0.05)
    m.box(int(cx), 70, int(cz) - 4, int(cx), 71, int(cz) - 4, GOLD)
    for (x, y) in ((13, 56), (19, 60), (15, 64)):
        zf = kb.front_z(m, y, x, x)
        if zf is not None: m.box(x, y, zf, x, y, zf, GOLD)
    return m


def wolfheart():
    m = kb.Model(M + 'spearman.vox.gz').grow(nz0=4, ny1=8, nz1=6)
    m.recolour(red, (158, 98, 60))                                # the red tunic becomes a dark leather jerkin
    # a wolf's head worn as a hood over the kettle helm (head x 8..18, z 9..18 after the grow, top y 50)
    m.recolour(lambda h, s, v: s < 0.15 and v > 0.3, FUR, box=(6, 43, 0, 25, 53, 40))
    m.ball(13.5, 50, 13, 6.5, FUR, sy=0.75, only_empty=True, shade=0.12)
    zf = 17
    m.box(10, 47, zf + 1, 17, 51, zf + 3, FUR, shade=0.1)          # the muzzle over the brow
    m.box(11, 47, zf + 4, 16, 50, zf + 7, FUR, shade=0.1)
    m.box(11, 46, zf + 1, 16, 46, zf + 7, FUR_P)                   # pale jaw with teeth
    m.box(12, 46, zf + 7, 12, 46, zf + 7, WHITE).box(15, 46, zf + 7, 15, 46, zf + 7, WHITE)
    m.box(12, 49, zf + 8, 15, 50, zf + 8, DARK)                    # nose
    m.box(10, 52, zf + 1, 11, 52, zf + 2, GLOW).box(16, 52, zf + 1, 17, 52, zf + 2, GLOW)   # the pelt's pale eyes
    for x in (9, 17):                                              # ears
        m.box(x, 54, 13, x + 2, 56, 15, FUR_D).box(x, 57, 13, x + 1, 58, 14, FUR_D)
    m.box(5, 40, 5, 22, 42, 20, FUR_P, only_empty=True, shade=0.1)  # ruff on the shoulders
    kb.cape(m, 42, 12, 7, 19, FUR, FUR_D, hem=FUR_P, flare=4, depth=2)
    return m


def sapper():
    m = kb.Model(M + 'militia.vox.gz').grow(nz0=3, ny1=2)
    m.recolour(lambda h, s, v: s < 0.2 and v > 0.75, (150, 120, 88), box=(0, 12, 0, 40, 44, 30))  # dusty work coat
    # the pitchfork's tines (x 1..10, y 53..61) become a spade
    m.erase(0, 53, 0, 11, 66, 30)
    m.box(4, 53, 20, 6, 54, 22, WOOD_D)
    m.box(2, 55, 19, 8, 63, 23, STEEL, shade=0.08)
    m.box(3, 64, 20, 7, 64, 22, STEEL_D)
    # a steel band round the kettle helm, a satchel of charges on the hip
    kb.ring(m, 47, 47, (60, 60, 64), ref_y=48, xr=(10, 24))
    m.box(21, 18, 14, 25, 24, 20, LEATHER, only_empty=True, shade=0.1)
    m.box(22, 25, 15, 23, 26, 16, DARK)
    return m


BUILD = {'marshal': marshal, 'master_builder': master_builder, 'siege_engineer': siege_engineer, 'bowmaster': bowmaster,
         'horselord': horselord, 'breachmaster': breachmaster, 'archmage': archmage, 'wolfheart': wolfheart, 'sapper': sapper}


# ---- Dwarves (from Sawyer's Meshy miner dwarf, game/models/dwarf.vox.gz) ------------------------------------
# The dwarf faces +z, 33 x 52 x 50. He carries a pick over his right shoulder (low x): its iron head hangs
# behind him (z <= 17), its handle runs forward and down to his right hand (x 1..5, z 40..47, y 24..31).
# A candle burns on his steel helm (y 44..49), a lantern hangs at his left hip (y 12..17).
IRON, IRON_D = (96, 100, 110), (70, 72, 80)
CANDLE = (255, 196, 90)
RUNE = (90, 235, 255)
BRONZE = (196, 132, 58)
DWARF_RED, DWARF_BLUE, SLATE = (150, 40, 36), (52, 84, 150), (70, 78, 96)
HORN, HORN_D = (232, 222, 196), (190, 176, 146)
tunic = lambda h, s, v: 0.05 < h < 0.1 and 0.18 < s < 0.37 and 0.5 < v < 0.84
_hsv = lambda rgb: __import__('colorsys').rgb_to_hsv(*(v / 255 for v in rgb))


def _mask(m, pick):
    ok = np.zeros(256, bool)
    for k, p in enumerate(m.pal):
        ok[k + 1] = pick(*_hsv(p))
    return ok[m.c]


def _pick_head(m):
    """The pick's iron head behind him."""
    X, Y, Z = m.shape
    grey = _mask(m, lambda h, s, v: s < 0.17 and v > 0.35)
    xs, ys, zs = np.indices(m.shape)
    return grey & (zs <= 17) & (ys >= 21) & (xs >= 8) & (xs <= 17)


def _handle(m):
    """The pick's wooden handle, from behind his head down to his right hand (and its iron butt)."""
    wood = _mask(m, lambda h, s, v: 0.07 < h < 0.13 and s > 0.42)
    grey = _mask(m, lambda h, s, v: s < 0.17 and v > 0.35)
    xs, ys, zs = np.indices(m.shape)
    line = 11 - 9 * (zs - 10) / 37
    near = (abs(xs - line) <= 2.5) & (ys >= 22) & (ys <= 39)
    return (wood & near) | (grey & (zs >= 39) & (xs <= 6) & (ys >= 22) & (ys <= 31))


def _candle(m):
    """The candle on his helm, wax and flame."""
    xs, ys, zs = np.indices(m.shape)
    return (ys >= 44) & (zs >= 18) & (m.c > 0)


def _tidy(m, smallest=12):
    """Drop loose scraps (pieces of fewer than `smallest` voxels) left where a prop was cut away."""
    from collections import deque
    X, Y, Z = m.shape
    seen = np.zeros(m.shape, bool)
    for start in zip(*np.nonzero(m.c)):
        if seen[start]: continue
        part, dq = [start], deque([start]); seen[start] = True
        while dq:
            x, y, z = dq.popleft()
            for dx, dy, dz in ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)):
                p = (x + dx, y + dy, z + dz)
                if 0 <= p[0] < X and 0 <= p[1] < Y and 0 <= p[2] < Z and m.c[p] and not seen[p]:
                    seen[p] = True; part.append(p); dq.append(p)
        if len(part) < smallest:
            for p in part: m.c[p] = 0
    return m


def _dwarf():
    """Sawyer's dwarf, a little brighter: his browns read darker in the game than the Settlers' reds and blues."""
    m = kb.Model(M + 'dwarf.vox.gz')
    m.pal = [tuple(min(255, round(v * 1.14)) for v in p) for p in m.pal]
    return m


def dwarf_miner():
    m = _dwarf()
    xs, ys, zs = np.indices(m.shape)
    skin = _mask(m, lambda h, s, v: h < 0.07 and s < 0.34 and v > 0.9)
    m.c[skin & (ys >= 46) & (zs >= 18)] = m.colour(CANDLE)                 # the candle's flame burns
    m.c[(ys >= 48) & (zs >= 18) & (m.c > 0)] = m.colour(LAMP)
    wax = np.array([p == (255, 255, 213) for p in m.pal])
    m.c[np.isin(m.c, np.nonzero(wax)[0] + 1) & (ys < 20)] = m.colour(LAMP)   # the lantern is lit
    return m


def dwarf_sapper():
    m = dwarf_miner()
    m.c[_pick_head(m)] = 0
    _tidy(m).grow(nz0=4)
    # a spade blade at the back end of the handle
    m.box(9, 32, 6, 15, 40, 8, STEEL, shade=0.08).box(10, 41, 6, 14, 41, 8, STEEL_D).box(11, 34, 9, 13, 36, 14, WOOD_D)
    # a powder keg strapped to his back, its fuse lit
    zb = kb.back_z(m, 26, 8, 26)
    for y in range(14, 33):
        r = 6.5 - abs(y - 23) * 0.12
        m.ball(17, y, zb - 6, r, WOOD, sy=0.01, only_empty=True, shade=0.1)
    for y in (16, 23, 30):
        m.box(9, y, zb - 14, 25, y, zb - 1, IRON_D, only_full=True)
    m.box(16, 33, zb - 6, 18, 33, zb - 5, WOOD_D)
    m.box(17, 34, zb - 6, 17, 36, zb - 6, DARK).box(17, 37, zb - 6, 17, 37, zb - 6, FIRE).box(17, 38, zb - 6, 17, 38, zb - 6, (255, 220, 90))
    # a red band round his helm
    kb.ring(m, 39, 39, DWARF_RED, ref_y=39)
    return m


def ironshield():
    m = _dwarf().grow(nx1=4, ny1=4, nz1=6)
    xs, ys, zs = np.indices(m.shape)
    m.c[_candle(m)] = 0
    m.recolour(tunic, STEEL, box=(0, 8, 0, 40, 40, 60))                  # plate over the tunic
    m.c[_pick_head(m)] = 0                                                 # the pick becomes a war hammer
    m.box(8, 30, 3, 16, 38, 11, IRON, shade=0.08).box(8, 33, 2, 16, 35, 12, IRON_D).box(11, 39, 6, 13, 41, 8, IRON_D)
    _tidy(m)
    # thick bone horns curving out from the helm, then up
    for sd, x0 in ((-1, 10), (1, 21)):
        for i, (dx, dy) in enumerate(((0, 0), (1, 0), (2, 1), (3, 2), (3, 3), (4, 4), (4, 5), (4, 6))):
            x = x0 + sd * dx
            r = 1 if i < 5 else 0
            m.box(min(x, x + sd * r), 40 + dy, 26, max(x, x + sd * r), 40 + dy + r, 27 + r, HORN if i < 6 else HORN_D)
    # a great round shield held before his left side, iron rimmed, a steel boss on a red field, gold bands
    zf = kb.front_z(m, 18, 18, 32)
    cx, cy, cz = 25, 17, zf + 2
    for y in range(cy - 10, cy + 11):
        for x in range(cx - 10, cx + 11):
            d = ((y - cy) ** 2 + (x - cx) ** 2) ** 0.5
            if d > 10: continue
            col = IRON_D if d > 8.6 else STEEL if d <= 2.5 else GOLD_D if abs(y - cy) in (5, 6) else DWARF_RED
            m.box(x, y, cz, x, y, cz + 1, col, shade=0.05)
            if d <= 2.5: m.box(x, y, cz + 2, x, y, cz + 2, STEEL_D)
    return m


def crossbowman():
    m = _dwarf()
    m.c[_candle(m)] = 0
    m.c[_pick_head(m)] = 0
    m.c[_handle(m)] = 0
    m.grow(nx0=6, nx1=4, nz1=6, ny1=2)                                            # x and z below are after the grow
    m.recolour(tunic, DWARF_BLUE, box=(0, 8, 0, 45, 40, 60))
    # a steel spike on the helm
    m.box(18, 44, 26, 20, 45, 28, STEEL_D).box(19, 46, 27, 19, 47, 27, STEEL)
    _tidy(m)
    # a heavy crossbow held level in his right hand
    y = 28
    m.box(8, y, 30, 10, y + 1, 52, WOOD, shade=0.08)                     # stock
    m.box(9, y + 2, 34, 9, y + 2, 51, (220, 210, 190))                    # bolt
    m.box(9, y + 2, 52, 9, y + 2, 53, STEEL)
    for i in range(12):                                                    # steel prod, swept back
        dz = i // 4
        for x in (9 + i, 9 - i):
            m.box(x, y, 50 - dz, x, y + 2, 50 - dz, STEEL, shade=0.05)
    m.box(0, y + 1, 46, 20, y + 1, 46, (200, 190, 160))                   # string
    # a case of bolts on his back
    zb = kb.back_z(m, 26, 12, 30)
    m.box(20, 16, zb - 4, 25, 36, zb - 1, LEATHER, only_empty=True, shade=0.1)
    m.box(20, 36, zb - 4, 25, 38, zb - 1, (220, 210, 190), only_empty=True)
    return m


def runesmith():
    m = _dwarf().grow(ny1=4)
    xs, ys, zs = np.indices(m.shape)
    m.c[_candle(m)] = 0
    m.recolour(tunic, SLATE, box=(0, 8, 0, 40, 40, 60))                  # a slate robe
    kb.ring(m, 39, 39, GOLD, ref_y=39)                                      # a gold circlet round the helm
    zf = kb.front_z(m, 40, 12, 20)
    m.box(15, 39, zf + 1, 16, 41, zf + 1, RUNE)                             # a rune on its brow
    m.c[_pick_head(m)] = 0                                                 # the pick becomes a rune hammer
    m.box(7, 30, 2, 17, 39, 11, Rock, shade=0.1)
    m.box(7, 34, 1, 17, 35, 12, BRONZE)
    m.box(11, 31, 1, 13, 33, 1, RUNE).box(12, 36, 1, 12, 38, 1, RUNE)
    m.box(6, 32, 5, 6, 37, 8, RUNE).box(18, 32, 5, 18, 37, 8, RUNE)
    # a leather apron over the robe, below the beard
    zf = kb.front_z(m, 18, 10, 22)
    m.box(11, 6, zf + 1, 22, 24, zf + 1, LEATHER, shade=0.08)
    return m


Rock = (130, 126, 118)
BUILD.update({'dwarf_miner': dwarf_miner, 'dwarf_sapper': dwarf_sapper, 'ironshield': ironshield,
              'crossbowman': crossbowman, 'runesmith': runesmith})

from orcs import ORCS
BUILD.update(ORCS)
from mounts import MOUNTS
BUILD.update(MOUNTS)
from deepfolk import DEEPFOLK
BUILD.update(DEEPFOLK)
from elves import ELVES
BUILD.update(ELVES)
from reptilians import REPTILIANS
BUILD.update(REPTILIANS)
from kage import KAGE
BUILD.update(KAGE)
from fey import FEY
BUILD.update(FEY)
from citystates import CITYSTATES
BUILD.update(CITYSTATES)
from monsters import MONSTERS
BUILD.update(MONSTERS)
from siege import SIEGE
BUILD.update(SIEGE)
from haulers import HAULERS
BUILD.update(HAULERS)
from ships import SHIPS
BUILD.update(SHIPS)
from pirates import PIRATES
BUILD.update(PIRATES)

if __name__ == '__main__':
    names = sys.argv[1:] or list(BUILD)
    built = []
    for n in names:
        m = BUILD[n]()
        # Models made low-poly from their voxels (scripts/voxel-lowpoly.py) keep the voxel copy beside the meshes: run
        # voxel-lowpoly.py on them again after.
        low = M + 'lowpoly' + os.sep + n + '.vox.gz'
        m.save(low if os.path.exists(low) else M + n + '.vox.gz')
        built.append((n, m))
    kb.sheet(built, os.environ.get('PREVIEW', '/tmp/restyle-preview.png'), sides=('front', 'left', 'back'), scale=5)
