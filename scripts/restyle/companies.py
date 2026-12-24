"""The mercenary companies' soldiers (see data/companies.json and "Mercenary companies" in docs/rules.md), made by hand
from the low-poly Settlers (no Meshy model: Meshy was nearly out of credits): each the same mesh, voxel copy and rig as
the Settler it stands in for, repainted in its company's colours, so a company reads as one band of soldiers on any side.
Cloth and leather turn to the company's cloth (its light cloth to the company's second colour), metal to its own steel
(blackened for the Iron Ravens, polished pale for the Ashen Oath), skin and gold stay; the owner's colour is kept only on a
band at the chest (a sash or a tabard's worth), the rest of it in the company's cloth, so both the company and the side
that pays it show. Each captain is repainted from a Settler hero.

Writes game/models/lowpoly/<name>{.msh.gz,_lite.msh.gz,.vox.gz,.rig.gz}. The geometry is the Settler's to the triangle,
so its rig fits as it is and is copied (a mounted model has none: a mount moves in one piece).
Run: python3 scripts/restyle/companies.py
"""
import colorsys, gzip, os, shutil, struct, sys
sys.dont_write_bytecode = True
import numpy as np
import kb

LOW = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models', 'lowpoly') + os.sep

# Each company: (cloth, second cloth, metal tint or None to keep), and its models: name -> the Settler it is painted from.
COMPANIES = {
    'ravens': (((46, 49, 64), (196, 198, 206), (70, 72, 80)),
               {'raven_captain': 'marshal', 'raven_shield': 'knight', 'raven_crossbow': 'crossbowman'}),
    'sashes': (((168, 30, 40), (92, 60, 44), None),
               {'sash_captain': 'wolfheart', 'sash_blade': 'pathfinder', 'sash_archer': 'ranger'}),
    'dunes': (((214, 166, 72), (46, 150, 150), (176, 150, 110)),
              {'dune_captain': 'horselord', 'dune_lancer': 'lancer', 'dune_outrider': 'outrider'}),
    'cowls': (((104, 118, 96), (150, 146, 132), None),
              {'cowl_captain': 'bowmaster', 'cowl_longbow': 'longbowman', 'cowl_spear': 'spearman'}),
    'oath': (((226, 222, 212), (168, 140, 64), (214, 216, 222)),
             {'oath_captain': 'battle_priest', 'oath_knight': 'knight', 'oath_sister': 'healer'}),
}


def kind(rgb):
    """What a Settler's colour is: skin, metal, gold, glow, white, dark or cloth (cloth and leather)."""
    r, g, b = (v / 255 for v in rgb)
    h, l, s = colorsys.rgb_to_hls(r, g, b)
    if l < 0.1: return 'dark'
    if s > 0.6 and l > 0.45 and 0.4 < h < 0.6: return 'glow'
    if l > 0.8 and s < 0.25: return 'white'
    if s < 0.12: return 'metal'
    if 0.05 < h < 0.14 and s > 0.45 and l > 0.4: return 'gold'
    if h < 0.08 and l > 0.6 and s > 0.35: return 'skin'
    return 'cloth'


def shade(col, l, lo=0.55, hi=1.25):
    """col made lighter or darker as the Settler's colour was (l its lightness, 0..1)."""
    f = lo + (hi - lo) * min(1.0, max(0.0, (l - 0.15) / 0.6))
    return tuple(int(min(255, max(0, c * f))) for c in col)


def paint(rgb, palette):
    cloth, second, metal = palette
    k = kind(rgb)
    l = colorsys.rgb_to_hls(*(v / 255 for v in rgb))[1]
    if k in ('skin', 'gold', 'glow', 'dark'): return rgb
    if k == 'metal': return shade(metal, l, 0.6, 1.3) if metal else rgb
    if k == 'white': return shade(second, 0.7)
    # Light cloth (linen, pale leather) takes the second colour, the rest the company's cloth.
    return shade(second, l) if l > 0.62 else shade(cloth, l)


def mesh(src, out, palette):
    d = gzip.open(LOW + src + '.msh.gz').read()
    n = struct.unpack('<i', d[4:8])[0]
    a = np.frombuffer(d[8:8 + n * 48], np.uint8).reshape(n, 3, 16).copy()
    pos = a[:, :, :12].copy().view('<f4').reshape(n, 3, 3)
    mid = pos.mean(1)
    team = a[:, 0, 15] == 0
    lo_band = hi_band = 0
    if team.any():
        ty = mid[team, 1]
        lo_band, hi_band = np.percentile(ty, 50), np.percentile(ty, 72)
    for t in range(n):
        rgb = tuple(int(v) for v in a[t, 0, 12:15])
        if team[t]:
            if lo_band <= mid[t, 1] <= hi_band: continue  # the owner's colour, a band at the chest
            col = shade(palette[0], 0.45)
        else:
            col = paint(rgb, palette)
        a[t, :, 12:15] = col
        a[t, :, 15] = 255
    with open(LOW + out + '.msh.gz', 'wb') as f, gzip.GzipFile(fileobj=f, mode='wb', mtime=0) as g:
        g.write(d[:8] + a.tobytes() + d[8 + n * 48:])


def voxels(src, out, palette):
    m = kb.Model(LOW + src + '.vox.gz')
    xs, ys, zs = np.nonzero(m.c)
    new = m.c.copy()
    TEAM = (255, 0, 255)
    team_y = [y for x, y, z in zip(xs, ys, zs) if m.pal[m.c[x, y, z] - 1] == TEAM]
    lo_band, hi_band = (np.percentile(team_y, 50), np.percentile(team_y, 72)) if team_y else (0, 0)
    for x, y, z in zip(xs, ys, zs):
        rgb = m.pal[m.c[x, y, z] - 1]
        if rgb == TEAM:
            col = TEAM if lo_band <= y <= hi_band else shade(palette[0], 0.45)
        else:
            col = paint(rgb, palette)
        new[x, y, z] = m.colour(col)
    m.c = new
    m.save(LOW + out + '.vox.gz')


if __name__ == '__main__':
    for company, (palette, models) in COMPANIES.items():
        for out, src in models.items():
            mesh(src, out, palette)
            mesh(src + '_lite', out + '_lite', palette)
            voxels(src, out, palette)
            if os.path.exists(LOW + src + '.rig.gz'): shutil.copyfile(LOW + src + '.rig.gz', LOW + out + '.rig.gz')
            print(company, out, 'from', src)
