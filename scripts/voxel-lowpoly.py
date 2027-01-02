#!/usr/bin/env python3
"""A voxel model (VOXC, game/models) turned into a low-poly unit for the game, for the units that have no Meshy model:
the same output as scripts/meshy-lowpoly.py, made from the voxels instead of a textured GLB.

  1. The voxels are smoothed a little and their surface taken (marching cubes), so steps become slopes.
  2. The surface is cut down to about 4000 triangles (fast_simplification), which leaves it faceted like the units
     designed with Meshy.
  3. The model's colours are grouped into a small palette (k-means, 16 of them); the owner's colour (magenta:
     green 0, red equal to blue) and the colours that glow are kept as they are. Each triangle takes the colour most
     of the voxels just under it have, shared out a little with its neighbours (one round) so
     specks of paint a voxel wide do not leave ragged triangles.

Writes, in the voxel copy's own coordinates (x across, y up, z to the front, one unit a voxel):
  game/models/lowpoly/NAME.msh.gz       about 4000 triangles, one flat colour each (MSHC, see Sculpted.Meshes.cs);
  game/models/lowpoly/NAME_lite.msh.gz  about 1600, for the middle distance.
The voxel copy itself (game/models/lowpoly/NAME.vox.gz) is read and left as it is: the game cuts it into limbs, gives
each triangle the limb under it and draws the voxels far away.

Usage: voxel-lowpoly.py --all                    every model in MODELS below
       voxel-lowpoly.py NAME [NAME ...]             those models (each as MODELS says, or the defaults)
       voxel-lowpoly.py --preview=OUT.png NAME ...  also draws each mesh from the front and side in OUT.png (Pillow)
In MODELS: glow, colours that glow (lanterns, eyes, crystals; triangles painted with one are written with A = 128);
boxes, parts of the voxel copy that glow; tris (4000); k, colours in the palette (16); smooth, how far the voxels are
blurred before the surface is taken, in voxels (0.6: more rounds the shapes off but loses thin things); up, how many
times finer the voxels are taken (2 for a model under 120 voxels, so a face keeps its edges); spread (1). Needs numpy, scipy, scikit-image and fast-simplification.
"""
import gzip
import os
import struct
import sys

import numpy as np
import fast_simplification
from scipy import ndimage as ndi
from scipy.spatial import cKDTree
from skimage import measure

LOW = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'game', 'models', 'lowpoly'))


def read_vox(path):
    d = gzip.open(path).read()
    assert d[:4] == b'VOXC', path
    X, Y, Z, n = struct.unpack('<4i', d[4:20])
    pal = np.frombuffer(d[20:20 + 3 * n], np.uint8).reshape(n, 3).astype(np.int32)
    cells = np.frombuffer(d[20 + 3 * n:20 + 3 * n + X * Y * Z], np.uint8).reshape(Z, Y, X).transpose(2, 1, 0)
    return cells, pal


def is_team(c):
    return c[1] == 0 and c[0] == c[2] and c[0] > 0


def palette(cells, pal, k, glow):
    """Groups the model's colours: returns, per palette entry (1-based), its group, and the groups' colours and kinds
    ('team' keeps its shade, 'lit' glows)."""
    n = len(pal)
    # Weighted by how much of the outside each colour paints: what is inside is never seen.
    occ = cells > 0
    shell = occ & ~ndi.binary_erosion(occ)
    counts = np.bincount(cells[shell], minlength=n + 1)[1:]
    fixed, free = [], []
    for i in range(n):
        if is_team(pal[i]):
            fixed.append((i, 'team'))
        elif any(tuple(pal[i]) == g for g in glow):
            fixed.append((i, 'lit'))
        else:
            free.append(i)
    group = np.zeros(n, np.int32)
    colours, kinds = [], []
    # The owner's colour in two shades at most (light and dark), the glowing colours each their own.
    for i, kind in fixed:
        group[i] = len(colours)
        colours.append(tuple(pal[i]))
        kinds.append(kind)
    if free:
        x = pal[free].astype(np.float64)
        w = counts[free].astype(np.float64) + 1
        kk = min(k, len(free))
        # k-means weighted by how much of the model's outside each colour paints, started from the most used.
        cent = x[np.argsort(-w)[:kk]].copy()
        for _ in range(40):
            lab = ((x[:, None] - cent[None]) ** 2).sum(-1).argmin(1)
            for j in range(kk):
                if (lab == j).any():
                    cent[j] = (x[lab == j] * w[lab == j, None]).sum(0) / w[lab == j].sum()
        base = len(colours)
        for j in range(kk):
            colours.append(tuple(int(round(v)) for v in cent[j]))
            kinds.append('plain')
        for t, i in enumerate(free):
            group[i] = base + lab[t]
    return group, colours, kinds


def surface(cells, smooth, tris):
    occ = (cells > 0).astype(np.float32)
    pad = 3
    f = np.pad(occ, pad)
    if smooth > 0:
        f = ndi.gaussian_filter(f, smooth)
    # Level under a half so thin things blurred thinner still come through.
    level = 0.5 if smooth <= 0 else 0.42
    v, faces, _, _ = measure.marching_cubes(f, level)
    v = v - pad + 0.5            # voxel x spans [x, x + 1]
    faces = faces[:, ::-1]       # counter-clockwise from outside
    target = 1 - min(1.0, tris / len(faces))
    v2, f2 = fast_simplification.simplify(v.astype(np.float32), faces.astype(np.int32), target_reduction=target, agg=6)
    # Drop slivers with no area.
    a = np.linalg.norm(np.cross(v2[f2[:, 1]] - v2[f2[:, 0]], v2[f2[:, 2]] - v2[f2[:, 0]]), axis=1)
    return v2, f2[a > 1e-6]


KINDS = []
SPREAD = 1


def paint(v, f, cells, group, ncol):
    """Each triangle's colour group: the most common among the voxels just under it, then one smoothing pass."""
    filled = np.argwhere(cells > 0)
    tree = cKDTree(filled + 0.5)
    gcell = group[cells[tuple(filled.T)] - 1]
    a, b, c = v[f[:, 0]], v[f[:, 1]], v[f[:, 2]]
    n = np.cross(b - a, c - a)
    n /= np.linalg.norm(n, axis=1, keepdims=True) + 1e-12
    mid = (a + b + c) / 3
    votes = np.zeros((len(f), ncol), np.float32)
    pts = [mid, mid * 0.5 + a * 0.5, mid * 0.5 + b * 0.5, mid * 0.5 + c * 0.5]
    rows = np.arange(len(f))
    for p in pts:
        # The voxel nearest the surface itself counts most (a cap or a belt one voxel thick lies right under it),
        # then those a little further in.
        _, idx = tree.query(p, k=1)
        np.add.at(votes, (rows, gcell[idx]), 2.0)
        _, idx = tree.query(p - n * 0.6, k=2)
        for j in range(2):
            np.add.at(votes, (rows, gcell[idx[:, j]]), 0.5)
    # Votes shared with the neighbours across each edge, weighted by area, so a speck of paint a voxel wide does not
    # leave a ragged triangle: the colour that covers most of the neighbourhood wins. Glowing and owner's colours,
    # small but wanted, keep their own votes doubled.
    area = np.linalg.norm(np.cross(b - a, c - a), axis=1) + 1e-6
    keep = np.array([k != 'plain' for k in KINDS], np.float32)
    votes /= votes.sum(1, keepdims=True)
    votes *= 1 + 3 * keep[None]
    edges = {}
    for t, (i, j, k) in enumerate(f):
        for e in ((i, j), (j, k), (k, i)):
            edges.setdefault((min(e), max(e)), []).append(t)
    pairs = np.array([ts for ts in edges.values() if len(ts) == 2], np.int64).reshape(-1, 2)
    for _ in range(SPREAD):
        w = votes * area[:, None]
        nbsum = np.zeros_like(votes)
        np.add.at(nbsum, pairs[:, 0], w[pairs[:, 1]])
        np.add.at(nbsum, pairs[:, 1], w[pairs[:, 0]])
        votes = votes + 0.5 * nbsum / area[:, None]
        votes /= votes.sum(1, keepdims=True)
    col = votes.argmax(1)
    # Every glowing speck (an eye one voxel across) keeps at least the triangle nearest it.
    lit = [g for g, kind in enumerate(KINDS) if kind == 'lit']
    if lit:
        ftree = cKDTree(mid)
        for cell, g in zip(filled, gcell):
            if g in lit:
                _, t = ftree.query(cell + 0.5)
                col[t] = g
    return col


def write_msh(path, v, f, col, colours, kinds):
    rgba = []
    for c, kind in zip(colours, kinds):
        if kind == 'team':
            rgba.append((c[0], 0, 0, 0))
        elif kind == 'lit':
            rgba.append((c[0], c[1], c[2], 128))
        else:
            rgba.append((c[0], c[1], c[2], 255))
    out = bytearray(b'MSHC' + struct.pack('<i', len(f)))
    for t, tri in enumerate(f):
        r = rgba[col[t]]
        for k in tri:
            out += struct.pack('<3f4B', float(v[k, 0]), float(v[k, 1]), float(v[k, 2]), *r)
    with gzip.open(path, 'wb', compresslevel=9) as fh:
        fh.write(bytes(out))


def preview(path, models):
    """Each model from the front and the side, flat-shaded, in a row."""
    from PIL import Image, ImageDraw
    S = 4
    tiles = []
    for name, v, f, col, colours, kinds in models:
        views = []
        for side in (False, True):
            p = v[:, [2, 1, 0]] * np.array([-1, 1, 1]) if side else v.copy()
            # depth: towards the viewer is +z (front) or -x... draw far first
            depth = p[f].mean(1)[:, 2]
            lo = p.min(0); hi = p.max(0)
            W, H = int((hi[0] - lo[0]) * S) + 8, int((hi[1] - lo[1]) * S) + 8
            im = Image.new('RGB', (W, H), (40, 44, 52))
            dr = ImageDraw.Draw(im)
            for t in np.argsort(depth):
                tri = p[f[t]]
                nrm = np.cross(tri[1] - tri[0], tri[2] - tri[0])
                if nrm[2] <= 0:
                    continue
                nrm = nrm / (np.linalg.norm(nrm) + 1e-12)
                s = 0.55 + 0.45 * max(0.0, nrm @ np.array([0.3, 0.8, 0.5]) / np.linalg.norm([0.3, 0.8, 0.5]))
                c = colours[col[t]]
                if kinds[col[t]] == 'team':
                    c = (c[0], int(c[0] * 0.15), int(c[0] * 0.2))
                if kinds[col[t]] == 'lit':
                    s = 1.0
                c = tuple(min(255, int(x * s)) for x in c)
                pts = [((q[0] - lo[0]) * S + 4, (hi[1] - q[1]) * S + 4) for q in tri]
                dr.polygon(pts, fill=c)
            views.append(im)
        w = sum(i.width for i in views) + 4
        h = max(i.height for i in views)
        tile = Image.new('RGB', (w, h), (40, 44, 52))
        x = 0
        for i in views:
            tile.paste(i, (x, h - i.height)); x += i.width + 4
        ImageDraw.Draw(tile).text((4, 4), name, fill=(255, 255, 255))
        tiles.append(tile)
    W = sum(t.width for t in tiles) + 8 * len(tiles)
    H = max(t.height for t in tiles)
    out = Image.new('RGB', (W, H), (30, 32, 38))
    x = 0
    for t in tiles:
        out.paste(t, (x, H - t.height)); x += t.width + 8
    out.save(path)


# The models made this way and what each needs: the colours that glow (as Sculpted.cs lights them), boxes of the voxel
# copy that glow (x0, y0, z0, x1, y1, z1 inclusive, as the rig's glows), how many triangles, how far to smooth.
GOBLIN_EYE = 'ffdc28'
SOUL = 'a65cff,e2c4ff'
# The goblins, ogres and kobolds, the troll, the merfolk and the pirate are made by scripts/restyle/reshape.py instead,
# the delver, the warlord's band, the necromancer and the vault sentinel by scripts/restyle/wildfolk.py (from rigged
# models, so they have bones), the centaurs by scripts/restyle/centaurs.py (the same), and the siege engines, which have moving parts, by scripts/restyle/machines.py.
MODELS = {
    'caravan': {}, 'pack_pony': {}, 'ox': {},
    'cave_wyrm': {'glow': 'b478ff,e2c4ff', 'tris': 4500},
    'blight_horror': {'glow': 'ff521a,aa46e8,d696ff', 'tris': 4500, 'smooth': 0.9},
    'dusk_warden': {'glow': '4de6f2,d696f0', 'tris': 4500, 'smooth': 0.8},
    'hydra': {'glow': 'ffdb33', 'smooth': 3.2, 'tris': 5000},
    'harpy': {'smooth': 0.7},
    # The gargoyle, awake (ember eyes and cracks) and as a statue: scripts/restyle/gargoyle.py.
    'gargoyle': {'glow': 'ff7a1e,ffb84a', 'smooth': 0.6}, 'gargoyle_stone': {'smooth': 0.6},
    'dragon': {'glow': 'ffc436,ff701c', 'tris': 5000, 'smooth': 0.9},
    'glider': {'smooth': 0.7},
    'skyreaver': {'glow': 'ff3c1e', 'smooth': 0.7},
    # The Gravebound, sculpted in voxels by scripts/restyle/gravebound.py: soul-fire eyes, gems and crystal, the lantern.
    'skeleton': {'glow': SOUL}, 'bone_archer': {'glow': SOUL}, 'grave_rider': {'glow': SOUL, 'tris': 4500},
    'gravecaller': {'glow': SOUL + ',78ff96'}, 'lich': {'glow': SOUL, 'tris': 4500},
    # The colossi, sculpted in voxels by scripts/restyle/colossi.py: the furnace, the mammoth's eyes, the soul-fire.
    'iron_colossus': {'glow': 'ff9628,ffde82', 'tris': 7000, 'smooth': 0.45}, 'war_mammoth': {'glow': 'ff3c1e', 'tris': 5500, 'smooth': 0.8},
    'bone_colossus': {'glow': SOUL, 'tris': 7000, 'smooth': 0.45},
    'elder_treant': {'glow': '96ff5a,dcffaa', 'tris': 7500, 'smooth': 0.55}, 'rune_golem': {'glow': 'ffbe3c,ffec96', 'tris': 6000, 'smooth': 0.3},
    'brood_mother': {'glow': '96e628,dcff78', 'tris': 6500, 'smooth': 0.6},
    'swamp_leviathan': {'glow': 'ffd228,fff5a0', 'tris': 6500, 'smooth': 0.5},
    'shadow_oni': {'glow': 'be5aff,f0c8ff', 'tris': 6000, 'smooth': 0.45},
    'erlking': {'glow': '96dcff,e6f8ff', 'tris': 6000, 'smooth': 0.4},
    # The basilisk, sculpted in voxels by scripts/restyle/basilisk.py: its eyes of green fire.
    'basilisk': {'glow': '78ff6e', 'tris': 4500, 'smooth': 0.7},
    'stone_giant': {'boxes': [(79, 182, 47, 82, 186, 50, 'ffb340'), (86, 182, 47, 89, 186, 50, 'ffb340')], 'tris': 4500, 'smooth': 0.9, 'k': 14, 'spread': 4},
}


def make(name, tris=4000, k=16, glow=(), smooth=0.6, boxes=(), up=None, spread=1):
    cells, pal = read_vox(os.path.join(LOW, name + '.vox.gz'))
    if boxes:
        cells = cells.copy()
        for x0, y0, z0, x1, y1, z1, hexc in boxes:
            rgb = tuple(int(hexc[i:i + 2], 16) for i in (0, 2, 4))
            pal = np.vstack([pal, np.array(rgb, np.int32)])
            box = cells[x0:x1 + 1, y0:y1 + 1, z0:z1 + 1]
            box[box > 0] = len(pal)
            glow = list(glow) + [rgb]
    group, colours, kinds = palette(cells, pal, k, glow)
    KINDS[:] = kinds
    if up is None:
        up = 2 if max(cells.shape) < 120 else 1
    global SPREAD
    SPREAD = spread
    made = []
    # A small model is taken at twice its voxels' fineness, so a face or a hand keeps its edges when it is smoothed.
    fine = cells.repeat(up, 0).repeat(up, 1).repeat(up, 2) if up > 1 else cells
    for suffix, n in (('', tris), ('_lite', int(tris * 0.4))):
        v, f = surface(fine, smooth * up, n)
        v = v / up
        col = paint(v, f, cells, group, len(colours))
        write_msh(os.path.join(LOW, name + suffix + '.msh.gz'), v, f, col, colours, kinds)
        print(f'{name}{suffix}: {len(f)} triangles, {len(colours)} colours, {kinds.count("team")} of the owner, {kinds.count("lit")} lit')
        if not suffix:
            made.append((name, v, f, col, colours, kinds))
    return made


def main():
    args = sys.argv[1:]
    prev = None
    if args and args[0].startswith('--preview='):
        prev = args.pop(0).split('=', 1)[1]
    names = list(MODELS) if args == ['--all'] else args
    made = []
    for name in names:
        o = MODELS.get(name, {})
        glow = [tuple(int(h[i:i + 2], 16) for i in (0, 2, 4)) for h in o['glow'].split(',')] if 'glow' in o else []
        made += make(name, o.get('tris', 4000), o.get('k', 16), glow, o.get('smooth', 0.6), o.get('boxes', ()), o.get('up'), o.get('spread', 1))
    if prev:
        preview(prev, made)


if __name__ == '__main__':
    main()
