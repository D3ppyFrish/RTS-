#!/usr/bin/env python3
"""Rigs the low-poly models that go on many legs (an ant, a spider, a crab): writes game/models/lowpoly/NAME.crawler.gz
beside NAME.msh.gz, NAME_lite.msh.gz and NAME.vox.gz.

scripts/rig-lowpoly.py rigs what stands like a person and scripts/rig-beast.py what stands on four legs; this rigs
whatever stands on five legs or more, however many it turns out to have (the cave crawler has twenty), from its shape
alone; and, told so (`least`), what drags itself along on fewer, as the brood mother does on her two great arms:

  1. The triangles are filled in as voxels three times finer than the voxel copy (rig-lowpoly.py's voxelise).
  2. The feet are the things standing on the ground. Each leg is followed from its foot through the solid, a step at
     a time in every direction at once, for as long as each step finds about as much as the one before: a leg is as
     thick all the way along, and where it joins the body the next step is suddenly several times bigger. That is
     its top joint. Its middle joint is where it is furthest from the line between its top and its foot (a spider's
     leg goes up before it comes down), or half way along a straight one. A limb that ends in several toes, each
     standing on the ground by itself, is one leg (`bunch`): it is followed up from all of them at once.
  3. What is left is the body. Along its length it is cut where it is narrowest behind the legs (what is behind the
     waist is the abdomen, which hangs from it) and in front of them (the head, with its feelers and jaws). A model
     with no waist is in one piece. With `claws`, the thick things joined to the body by something thin (a crab's
     claws on their arms) are a bone each.
  4. Every triangle of both meshes gets its part, and every corner a weight: how far it follows the part above its
     own (rig-beast.py's tri_parts and weights), so the game bends the skin round a joint instead of opening it.

The file ("RIGL" version 1, gzipped, little endian): the height and the length (file voxels); the number of bones, and
for each its kind (0 the body, 1 the abdomen, 2 the head, 3 a claw, 4 a leg's upper bone, 5 its lower bone), the bone
above it (its place in this list, -1 for the body), its joint and its far end (file voxels); the voxel copy's size and
a part for each of its voxels (a bone's place in the list plus 1, 0 for none; x fastest, then y, then z); then for the
triangles close up and further out, in their files' order, a part each and a weight a corner. The body comes first,
and a leg's lower bone straight after its upper one; the legs of the -x side come before those of the +x side, each
side's from the front back. It is read by game/scripts/Detail/Sculpted.Crawlers.cs.

Usage: scripts/rig-crawler.py NAME [NAME ...]        (needs numpy and scipy; some seconds a model)
       scripts/rig-crawler.py --all                  every model in CRAWLERS below
       scripts/rig-crawler.py --map=OUT.png NAME...  also draws each model from the side, the front and above in
                                                     OUT.png (needs Pillow), every part in its own colour with its joints

Look at the map of every new rig: the body is white, the abdomen grey, the head pink, a claw orange, and each leg
blue or green above its middle joint and paler below, the colours taking turns from the front back. Each leg should be
cut where it meets the body, and the head should be all of the head, feelers and jaws too. Then see it move: the
game's --lab=bend:NAME puts every joint through its range in the same colours. Run it again for a model whenever its
mesh or voxel copy is made again: the game refuses a rig that does not fit.
"""
import gzip
import importlib.util
import os
import struct
import sys

import numpy as np
from scipy import ndimage as ndi

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location('rig_beast', os.path.join(HERE, 'rig-beast.py'))
beast = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(beast)
low = beast.low
LOW, S = low.LOW, low.S
ALL = np.ones((3, 3, 3), bool)

BODY, ABDOMEN, HEAD, CLAW, UPPER, LOWER = range(6)
KINDS = ['body', 'abdomen', 'head', 'claw', 'upper', 'lower']
# how far a bone's skin bends from its joint, in joint radii
SOFT = {ABDOMEN: 1.0, HEAD: 0.7, CLAW: 0.9, UPPER: 0.9, LOWER: 1.0}

# The models, and what a few need told about them (shares of the model's height unless it says otherwise):
#   feet        how high off the ground a foot may be (0.18 without)
#   join        how many times bigger than the leg so far a step is where the leg meets the body (2.2 without)
#   legs        the most legs it has: the thickest things on the ground past that many are not legs
#   abdomen, head   False for a model that has none of its own; or where along its length (a share, from behind) it
#               is cut, for a model with no waist or no neck to see
#   waist       how much narrower than what is behind it the body must be at its waist (0.7 without)
#   neck        the same in front, for the head (0.8 without)
#   claws       how thick (a share of the height) what counts as a claw is: thick things joined to the body by thin ones
#   bunch       feet standing nearer each other than this share of the height are the toes of one leg (a limb that
#               ends in several): it is followed up from all of them at once, past where they meet, to the body
#   least       the fewest legs it may have (4 without)
CRAWLERS = {'skitterling': {}, 'spitter': {'abdomen': False, 'head': 0.72}, 'burrower': {'abdomen': False, 'head': 0.6}, 'brood_champion': {},
            'giant_spider': {'head': False}, 'giant_crab': {'claws': 0.07, 'abdomen': False, 'head': False},
            'cave_crawler': {'abdomen': False, 'head': 0.84}, 'brood_mother': {'bunch': 0.3, 'least': 2, 'join': 4}}


def centre(m):
    return np.array(np.nonzero(m)).mean(1)


def segment(name, hints, say):
    T, C = low.loadmesh(f'{LOW}/{name}.msh.gz')
    cells, pal = low.load(f'{LOW}/{name}.vox.gz')
    F, odd = low.voxelise(T, cells.shape, S)
    # the filling goes wrong along a line here and there (a ray that grazes an edge): nothing is one voxel thin
    F = ndi.binary_opening(F, structure=np.ones((2, 2, 1), bool))
    X, Y, Z = F.shape
    ys = np.where(F.any((0, 2)))[0]
    lo, top = int(ys[0]), int(ys[-1])
    h = top - lo + 1
    zs = np.where(F.any((0, 1)))[0]
    z0, z1 = int(zs[0]), int(zs[-1])
    length = z1 - z0 + 1

    # --- The feet: the things standing on the ground.
    k = max(3, int(hints.get('feet', 0.18) * h))
    slab = np.zeros_like(F)
    slab[:, lo:lo + k, :] = F[:, lo:lo + k, :]
    fl, fn = ndi.label(slab, structure=ALL)
    sizes = np.array(ndi.sum(slab, fl, range(1, fn + 1)))
    if fn < 5: raise ValueError(f'{fn} things on the ground: not enough feet')
    feet = [fl == i + 1 for i in np.argsort(-sizes) if sizes[i] >= 0.2 * np.median(np.sort(sizes)[-4:])]
    if hints.get('bunch'):
        # toes of one leg: each foot with every other that stands by it, or by one that does
        at = np.array([centre(m)[[0, 2]] for m in feet])
        group = list(range(len(feet)))
        for a in range(len(feet)):
            for b in range(a):
                if np.linalg.norm(at[a] - at[b]) <= hints['bunch'] * h:
                    ga, gb = group[a], group[b]
                    group = [gb if g == ga else g for g in group]
        bunches = []
        for g in dict.fromkeys(group):
            m = np.zeros(F.shape, bool)
            for k in range(len(feet)):
                if group[k] == g: m |= feet[k]
            bunches.append(m)
        say(f'{len(feet)} feet in {len(bunches)} bunches')
        feet = bunches

    # --- Each leg, followed from its foot until it joins the body.
    legs = []
    taken = np.zeros(F.shape, bool)
    join = hints.get('join', 2.2)
    least = max(6, int(0.15 * h))
    look = max(4, int(0.08 * h))
    for seeds in feet:
        G = beast.geodesic(F, seeds)
        a = np.bincount(G[G >= 0]).astype(float)
        # steps go through faces and through corners in turn, one kind finding more than the other
        a = np.convolve(np.concatenate([a[:1], a, a[-1:]]), [0.25, 0.5, 0.25], 'valid')
        if len(a) <= least + 2: say(f'a foot at x{centre(seeds)[0]:.0f} z{centre(seeds)[2]:.0f} with no leg'); continue
        root = None
        for d in range(least, len(a)):
            # much more than the leg has had at all so far, and more still a little further on: a calf is twice an
            # ankle too, but the leg is thin again above it
            usual, most = float(np.median(a[2:d])), float(np.percentile(a[2:d], 90))
            if a[d] > join * usual and a[d] > 1.5 * most and a[min(d + look, len(a) - 1)] > 1.5 * a[d]: root = d; break
        if root is None: say(f'a foot at x{centre(seeds)[0]:.0f} z{centre(seeds)[2]:.0f} with no body over it'); continue
        # back to where it began to widen
        while root > least and a[root - 1] > 1.1 * most: root -= 1
        own = (G >= 0) & (G < root) & ~taken
        # a second foot of a leg that is another's already (a claw with two toes on the ground)
        if not own.any(): say(f'a foot at x{centre(seeds)[0]:.0f} z{centre(seeds)[2]:.0f} of a leg found already'); continue
        # the leg's middle, a step at a time from its foot
        pts = np.argwhere(own)
        g = G[own]
        mid = np.array([pts[g == d].mean(0) if (g == d).any() else [np.nan] * 3 for d in range(root)])
        ok = ~np.isnan(mid[:, 0])
        for c in range(3): mid[:, c] = np.interp(np.arange(root), np.nonzero(ok)[0], mid[ok, c])
        sm = np.stack([np.convolve(np.pad(mid[:, c], 3, mode='edge'), np.ones(7) / 7, 'valid') for c in range(3)], 1)
        fp = np.argwhere(seeds)
        low_y = fp[:, 1].min()
        toe = fp[fp[:, 1] <= low_y + 1].mean(0)
        foot = np.array([toe[0], lo, toe[2]])
        hip = sm[root - 1]
        # the knee: furthest from the line between hip and foot
        line = (foot - hip) / max(np.linalg.norm(foot - hip), 1e-6)
        rel = sm - hip
        off = np.linalg.norm(rel - np.outer(rel @ line, line), axis=1)
        span = slice(int(0.25 * root), int(0.8 * root) + 1)
        dk = int(np.argmax(off[span])) + span.start
        bent = off[dk] / max(np.linalg.norm(foot - hip), 1e-6)
        if bent < 0.08: dk = root // 2
        legs.append({'all': own, 'G': G, 'root': root, 'knee_at': dk, 'hip': hip, 'knee': sm[dk], 'foot': foot, 'usual': usual, 'bent': bent})
        taken |= own
    most = hints.get('legs')
    if most and len(legs) > most:
        # the thinnest are the legs
        legs = sorted(legs, key=lambda l: l['usual'])[:most]
        taken = np.zeros(F.shape, bool)
        for l in legs: taken |= l['all']
    if len(legs) < hints.get('least', 4): raise ValueError(f'{len(legs)} legs found')
    B = F & ~taken
    # scraps of leg left behind go with the body they touch; what is cut off altogether goes with the leg next to it
    bl, bn = ndi.label(B, structure=ALL)
    if bn > 1:
        bs = np.array(ndi.sum(B, bl, range(1, bn + 1)))
        main = int(np.argmax(bs)) + 1
        for l in legs:
            near = ndi.binary_dilation(l['all'], structure=ALL)
            for j in np.unique(bl[near & B]):
                if j and j != main: l['all'] = l['all'] | (bl == j)
        taken = np.zeros(F.shape, bool)
        for l in legs: taken |= l['all']
        B = F & ~taken
    cx = centre(B)[0]

    # --- The bones: the body first, then what hangs from it, then the legs, -x side first, each side from the front back.
    P = np.zeros(F.shape, np.uint8)  # the bone's place + 1
    bones = [{'kind': BODY, 'above': -1}]
    P[B] = 1
    area = B.sum((0, 1)).astype(float)
    wide = max(3, int(0.04 * length)) | 1
    smooth = np.convolve(np.pad(area, wide // 2, mode='edge'), np.ones(wide) / wide, 'valid')
    hips = np.array([l['hip'][2] for l in legs])

    def cut(start, step, end, share, said, least):
        """The narrowest place from start towards end, if what is past it is wider again by enough (or where the model is said to be cut)."""
        if said is not True: return z0 + int(said * length)
        best = None
        z = int(round(start))
        while (z - end) * step < 0:
            past = smooth[z0:z] if step < 0 else smooth[z + 1:z1 + 1]
            if len(past) and smooth[z] > 0 and smooth[z] < share * past.max() and past.max() > least * smooth.max():
                if best is None or smooth[z] < smooth[best]: best = z
            z += step
        return best

    if hints.get('abdomen', True):
        # from the middle of the legs back (an ant's hind legs join it at its waist); from the front ones forward
        zw = cut(float(np.median(hips)), -1, z0 + int(0.08 * length), hints.get('waist', 0.7), hints.get('abdomen', True), 0.25)
        if zw is not None:
            part = B.copy(); part[:, :, zw:] = False
            if part.any():
                P[part] = len(bones) + 1
                seam = B[:, :, zw:zw + 2]
                j = centre(seam) + [0, 0, zw]
                far = part.copy(); far[:, :, z0 + max(2, int(0.25 * (zw - z0))):] = False
                bones.append({'kind': ABDOMEN, 'above': 0, 'joint': j, 'end': centre(far)})
                say(f'waist at {(zw - z0) / length:.2f}')
        else: say('no waist')
    if hints.get('head', True):
        zn = cut(float(hips.max()), 1, z1 - int(0.04 * length), hints.get('neck', 0.8), hints.get('head', True), 0.1)
        if zn is not None:
            part = B.copy(); part[:, :, :zn + 1] = False
            if part.any():
                P[part] = len(bones) + 1
                seam = B[:, :, zn - 1:zn + 1]
                j = centre(seam) + [0, 0, zn - 1]
                # its far end: the front of what is thick of it, not the tips of its feelers
                thick = part & beast.opened(B, max(1.5, 0.02 * h))
                if not thick.any(): thick = part
                tz = np.where(thick.any((0, 1)))[0]
                far = thick.copy(); far[:, :, :int(tz[0] + 0.75 * (tz[-1] - tz[0]))] = False
                bones.append({'kind': HEAD, 'above': 0, 'joint': j, 'end': centre(far)})
                say(f'neck at {(zn - z0) / length:.2f}')
        else: say('no neck')
    if len(bones) > 1:
        # A thin thing that lies across a cut (a feeler swept back, a crown) is all of whichever part it stands on.
        core = beast.opened(B, max(2.0, 0.03 * h))
        tl, tn = ndi.label(B & ~core, structure=ALL)
        if tn:
            ids = range(1, tn + 1)
            mixed = np.nonzero(np.array(ndi.minimum(P, tl, ids)) != np.array(ndi.maximum(P, tl, ids)))[0] + 1
            for j in mixed:
                piece = tl == j
                stands = P[ndi.binary_dilation(piece, structure=ALL, iterations=2) & core]
                P[piece] = np.bincount(stands if len(stands) else P[piece]).argmax()
    if hints.get('claws'):
        core = beast.opened(B, hints['claws'] * h)
        cl, cn = ndi.label(core, structure=ALL)
        cs = np.array(ndi.sum(core, cl, range(1, cn + 1)))
        main = int(np.argmax(cs)) + 1
        trunk = cl == main
        rest = B & ~ndi.binary_dilation(trunk, structure=ALL)
        rl, rn = ndi.label(rest, structure=ALL)
        found = []
        for j in range(1, cn + 1):
            if j == main or cs[j - 1] < 0.04 * cs[main - 1]: continue
            ids = np.unique(rl[cl == j]); ids = ids[ids > 0]
            if not len(ids): continue
            arm = np.isin(rl, ids)
            touch = arm & ndi.binary_dilation(trunk, structure=ALL, iterations=2)
            if not touch.any(): continue
            found.append((arm, centre(touch), centre(cl == j)))
        for arm, joint, end in sorted(found, key=lambda f: f[1][0]):
            P[arm & (P == 1)] = len(bones) + 1
            bones.append({'kind': CLAW, 'above': 0, 'joint': joint, 'end': end})
        say(f'{len(found)} claws')
    body = P == 1
    bc = centre(body)
    bones[0]['joint'] = np.array([cx, bc[1], (hips.min() + hips.max()) / 2])
    bz = np.where(body.any((0, 1)))[0]
    bones[0]['end'] = np.array([cx, bc[1], float(bz[-1])])
    order = sorted(legs, key=lambda l: (l['hip'][0] > cx, -l['hip'][2]))
    for l in order:
        up = len(bones)
        upper = l['all'] & (l['G'] >= l['knee_at'])
        # scraps taken in with the leg are its upper bone's
        P[l['all']] = up + 1
        P[l['all'] & (l['G'] >= 0) & (l['G'] < l['knee_at'])] = up + 2
        bones.append({'kind': UPPER, 'above': 0, 'joint': l['hip'], 'end': l['knee']})
        bones.append({'kind': LOWER, 'above': up, 'joint': l['knee'], 'end': l['foot']})
    left = sum(1 for l in legs if l['hip'][0] <= cx)
    say(f'{len(legs)} legs ({left} and {len(legs) - left}), bent ' + ' '.join(f'{l["bent"]:.2f}' for l in order))
    info = {'height': h, 'length': length, 'lo': lo}
    return F, P, bones, info, cells


def write(name, out, magic, P, bones, info, cells, kinds, soft, notes):
    """Writes a rig of bones in a list (this tool's, or rig-serpent.py's with its own magic, kinds and softness): see the file's layout above."""
    X, Y, Z = cells.shape
    n = len(bones)
    names = [f'{kinds[b["kind"]]}{k}' for k, b in enumerate(bones)]
    J = {k: (b['joint'], b['end']) for k, b in enumerate(bones)}
    above = {k: (b['above'], soft[b['kind']]) for k, b in enumerate(bones) if b['above'] >= 0}
    near = ndi.distance_transform_edt(P == 0, return_indices=True)[1]
    meshes = []
    for suffix in ('', '_lite'):
        T, C = low.loadmesh(f'{LOW}/{name}{suffix}.msh.gz')
        part, inv = beast.tri_parts(T, P, near, n)
        W, radius = beast.weights(T, part, inv, J, notes.append, above, names)
        meshes.append((part, W))
    f = lambda p: tuple((np.array(p, float) + 0.5) / S)
    b = bytearray(magic)
    b += struct.pack('<i', 1)
    b += struct.pack('<ff', info['height'] / S, info['length'] / S)
    b += struct.pack('<i', n)
    for bone in bones:
        b += struct.pack('<ii', bone['kind'], bone['above']) + struct.pack('<3f', *f(bone['joint'])) + struct.pack('<3f', *f(bone['end']))
    # the voxel copy's voxels: the part most of each one's fine voxels have, else the nearest labelled voxel's
    blocks = P.reshape(X, S, Y, S, Z, S).transpose(0, 2, 4, 1, 3, 5).reshape(X, Y, Z, S ** 3)
    counts = np.stack([(blocks == q).sum(-1) for q in range(n + 1)], -1)
    counts[..., 0] = 0
    coarse = counts.argmax(-1).astype(np.uint8)
    coarse[counts.max(-1) == 0] = 0
    solid = cells > 0
    need = solid & (coarse == 0)
    if need.any():
        idx = ndi.distance_transform_edt(coarse == 0, return_indices=True)[1]
        coarse[need] = coarse[idx[0][need], idx[1][need], idx[2][need]]
    coarse[~solid] = 0
    b += struct.pack('<3i', X, Y, Z) + coarse.transpose(2, 1, 0).tobytes()
    for part, W in meshes:
        b += struct.pack('<i', len(part)) + part.astype(np.uint8).tobytes() + np.round(W * 255).astype(np.uint8).tobytes()
    with gzip.GzipFile(out, 'wb', mtime=0) as fh: fh.write(bytes(b))
    counts = np.bincount(meshes[0][0], minlength=n + 1)[1:]
    print(f'{name}: {n} bones, near {len(meshes[0][0])} lite {len(meshes[1][0])} tris ({" ".join(str(int(c)) for c in counts)}), {len(b)} bytes; {"; ".join(notes)}', flush=True)
    return meshes


def export(name, out):
    notes = []
    F, P, bones, info, cells = segment(name, CRAWLERS.get(name, {}), notes.append)
    return P, bones, write(name, out, b'RIGL', P, bones, info, cells, KINDS, SOFT, notes)


# ---- A picture of the rig ---------------------------------------------------------------------------------

def tint(bones, k):
    kind = bones[k]['kind']
    if kind == BODY: return (235, 235, 235)
    if kind == ABDOMEN: return (150, 150, 160)
    if kind == HEAD: return (255, 140, 200)
    if kind == CLAW: return (255, 150, 40)
    turn = sum(1 for b in bones[:k + 1] if b['kind'] == UPPER) if kind == UPPER else sum(1 for b in bones[:k] if b['kind'] == UPPER)
    blue = turn % 2 == 1
    if kind == UPPER: return (50, 90, 255) if blue else (40, 170, 40)
    return (90, 210, 255) if blue else (190, 240, 90)


def picture(name, P, bones, part, px=4, tint=tint):
    """The model from its side, the front and above, every triangle in its part's colour (tint: a bone's colour), its joints and bones drawn over it."""
    from PIL import Image, ImageDraw
    T, C = low.loadmesh(f'{LOW}/{name}.msh.gz')
    X, Y, Z = [d / S for d in P.shape]
    nrm = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0])
    nrm /= np.maximum(np.linalg.norm(nrm, axis=1, keepdims=True), 1e-9)
    f = lambda p: (np.array(p, float) + 0.5) / S
    size = (X, Y, Z)
    tints = [tint(bones, k) for k in range(len(bones))]
    views = []
    # across the picture (an axis), up it (an axis), and the way the eye looks (an axis and its sign)
    for ax, up, dz, sd in ((2, 1, 0, -1), (2, 1, 0, 1), (0, 1, 2, 1), (2, 0, 1, 1), (2, 0, 1, -1)):
        im = Image.new('RGB', (int(size[ax] * px) + 8, int(size[up] * px) + 8), (40, 40, 48))
        d = ImageDraw.Draw(im)
        at = lambda p: (4 + p[ax] * px, 4 + (size[up] - p[up]) * px)
        facing = nrm[:, dz] * sd
        for t in np.argsort(T.mean(1)[:, dz] * sd):
            if facing[t] <= 0: continue
            d.polygon([at(T[t, k]) for k in range(3)], fill=tuple(int(v * (0.55 + 0.45 * facing[t])) for v in tints[int(part[t]) - 1]))
        for bone in bones:
            d.line([at(f(bone['joint'])), at(f(bone['end']))], fill=(0, 0, 0), width=2)
        for bone in bones:
            x, y = at(f(bone['joint']))
            d.ellipse([x - 3, y - 3, x + 3, y + 3], fill=(255, 0, 255), outline=(0, 0, 0))
        views.append(im)
    row = Image.new('RGB', (sum(i.width for i in views), max(i.height for i in views) + 14), (40, 40, 48))
    x = 0
    for i in views: row.paste(i, (x, 14)); x += i.width
    ImageDraw.Draw(row).text((4, 1), name, fill=(255, 255, 255))
    return row


def main(argv):
    maps = [a[len('--map='):] for a in argv if a.startswith('--map=')]
    names = [a for a in argv if not a.startswith('--')]
    if '--all' in argv: names = sorted(CRAWLERS)
    if not names:
        print(__doc__)
        return 1
    failed = 0
    rows = []
    for name in names:
        try:
            P, bones, meshes = export(name, f'{LOW}/{name}.crawler.gz')
            if maps: rows.append(picture(name, P, bones, meshes[0][0]))
        except ValueError as e:  # a model that does not stand on many legs
            failed += 1
            print(f'{name}: not rigged ({e})', flush=True)
    if rows:
        from PIL import Image
        sheet = Image.new('RGB', (max(r.width for r in rows), sum(r.height for r in rows)), (40, 40, 48))
        y = 0
        for r in rows: sheet.paste(r, (0, y)); y += r.height
        sheet.save(maps[0])
        print(f'{maps[0]}: {len(rows)} models', flush=True)
    return 1 if failed else 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
