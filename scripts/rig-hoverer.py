#!/usr/bin/env python3
"""Rigs the low-poly models that hang in the air on beating wings with their legs under them (the giant hornet):
writes game/models/lowpoly/NAME.hoverer.gz beside NAME.msh.gz, NAME_lite.msh.gz and NAME.vox.gz.

scripts/rig-lowpoly.py rigs what stands like a person, scripts/rig-beast.py what stands on four legs,
scripts/rig-crawler.py what stands on many and scripts/rig-serpent.py what lies on the ground; this rigs what stands
on nothing: an insect in the air, found from its shape alone:

  1. The triangles are filled in as voxels three times finer than the voxel copy (rig-lowpoly.py's voxelise).
  2. Its trunk is what is thick of it (`thick`): everything thinner than that (wings, legs, feelers, its sting) is
     taken off, and what is left in one piece is its head, its middle and its abdomen. The trunk is cut across its
     own length (which need not be the model's: one modelled with its abdomen hanging is cut across the slope of it)
     at its two narrowest places: its waist, behind which is the abdomen, and its neck, in front of which is the head.
     The abdomen is cut again half way along (`tail`), so it can curl: the end of it carries the sting.
  3. Each thin thing goes by where it joins the trunk. On the head it is the head's (feelers, jaws), on the abdomen
     the abdomen's (the sting, with the end of it). On the middle it is a wing if it goes up from where it joins and
     a leg if it hangs down: a bone each for a wing, turning where it joins; two for a leg long enough to have a
     knee (`knees`), cut half way along it.
  4. Every triangle of both meshes gets its part, and every corner a weight: how far it follows the part above its
     own (rig-beast.py's tri_parts and weights), so the game bends the skin round a joint instead of opening it.

The file ("RIGH" version 1, gzipped, little endian) is laid out as rig-crawler.py's: the height and the length (file
voxels); the number of bones, and for each its kind (0 the middle of its body, 1 the abdomen, 2 the end of the abdomen
with the sting, 3 the head, 4 a wing, 5 a leg's upper bone, 6 its lower bone), the bone above it (its place in this
list, -1 for the body), its joint and its far end (file voxels); the voxel copy's size and a part for each of its
voxels (a bone's place in the list plus 1, 0 for none; x fastest, then y, then z); then for the triangles close up
and further out, in their files' order, a part each and a weight a corner. The body comes first, then the abdomen and
its end, the head, the wings (those of the -x side first, each side's from the front back) and the legs in the same
order, a leg's lower bone straight after its upper one. It is read by game/scripts/Detail/Sculpted.Hoverers.cs.

Usage: scripts/rig-hoverer.py NAME [NAME ...]        (needs numpy and scipy; some seconds a model)
       scripts/rig-hoverer.py --all                  every model in HOVERERS below
       scripts/rig-hoverer.py --map=OUT.png NAME...  also draws each model from the side, the front and above in
                                                     OUT.png (needs Pillow), every part in its own colour with its joints

Look at the map of every new rig: the body is white, the abdomen grey and its end darker, the head pink, the wings
orange and yellow in turn, and each leg blue or green above its knee and paler below. Each wing should be cut where
it grows from the back and each leg where it leaves the body. Then see it move: the game's --lab=bend:NAME puts every
joint through its range in the same colours. Run it again for a model whenever its mesh or voxel copy is made again:
the game refuses a rig that does not fit.
"""
import importlib.util
import os
import sys

import numpy as np
from scipy import ndimage as ndi

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location('rig_crawler', os.path.join(HERE, 'rig-crawler.py'))
crawler = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(crawler)
beast = crawler.beast
low = beast.low
LOW, S = low.LOW, low.S
ALL = np.ones((3, 3, 3), bool)

BODY, ABDOMEN, STING, HEAD, WING, UPPER, LOWER = range(7)
KINDS = ['body', 'abdomen', 'sting', 'head', 'wing', 'upper', 'lower']
# how far a bone's skin bends from its joint, in joint radii: a wing is hinged, a leg nearly so
SOFT = {ABDOMEN: 1.0, STING: 1.0, HEAD: 0.7, WING: 0.25, UPPER: 0.5, LOWER: 1.0}

# The models, and what a few need told about them (shares of the model's height unless it says otherwise):
#   thick       how thick what counts as its trunk is: thinner than a ball of that is a wing, a leg, a feeler (0.04 without)
#   waist, neck where along its trunk (a share of its length, from behind) it is cut, for one whose shape does not
#               show it; False for a trunk with none
#   tail        False for an abdomen in one piece
#   knees       False for legs of one bone
HOVERERS = {'giant_hornet': {}}


def centre(m):
    return np.array(np.nonzero(m)).mean(1)


def valleys(area, deep):
    """Where a run of sizes is narrowest between two wider stretches: (how many times wider the lesser of them is, where), deepest first."""
    found = []
    n = len(area)
    for k in range(2, n - 2):
        if area[k] <= area[k - 1] and area[k] < area[k + 1] and area[k] > 0:
            depth = min(area[:k].max(), area[k + 1:].max()) / area[k]
            if depth >= deep: found.append((float(depth), k))
    found.sort(reverse=True)
    # two dips in one narrow place are one
    kept = []
    for depth, k in found:
        if all(abs(k - j) > 0.08 * n for _, j in kept): kept.append((depth, k))
    return kept


def segment(name, hints, say):
    T, C = low.loadmesh(f'{LOW}/{name}.msh.gz')
    cells, pal = low.load(f'{LOW}/{name}.vox.gz')
    F, odd = low.voxelise(T, cells.shape, S)
    ys = np.where(F.any((0, 2)))[0]
    lo, top = int(ys[0]), int(ys[-1])
    h = top - lo + 1
    zs = np.where(F.any((0, 1)))[0]
    length = int(zs[-1]) - int(zs[0]) + 1

    # --- The trunk: what is thick of it, in one piece.
    core = beast.opened(F, max(2.0, hints.get('thick', 0.04) * h))
    cl, cn = ndi.label(core, structure=ALL)
    if not cn: raise ValueError('nothing thick: no body')
    trunk = cl == int(np.argmax(ndi.sum(core, cl, range(1, cn + 1)))) + 1
    tv = np.argwhere(trunk)

    def lengthways(pts):
        """What is given, along its own length (the way it is longest, pointing forward): its middle, that way, each of its voxels' steps from its hind end, and how thick it is a step at a time (smoothed)."""
        mid = pts.mean(0)
        w, v = np.linalg.eigh(np.cov((pts - mid).T))
        axis = v[:, int(np.argmax(w))]
        if axis[2] < 0: axis = -axis
        along = (pts - mid) @ axis
        along = along - along.min()
        area = np.bincount(np.floor(along).astype(int)).astype(float)
        wide = max(3, int(0.05 * len(area))) | 1
        return mid, axis, along, np.convolve(np.pad(area, wide // 2, mode='edge'), np.ones(wide) / wide, 'valid')

    def cut(key, pts, along, smooth, least, most):
        """Where what is given is cut across its length: where it is told to be, else at the narrowest place between two wider stretches, if it has one."""
        said = hints.get(key, True)
        n = len(smooth)
        if said is False: return None
        if said is not True: return said * n
        dips = [k for depth, k in valleys(smooth, 1.15) if least * n <= k <= most * n]
        return float(dips[0]) if dips else None

    # Its waist, across the length of the whole of it; then its neck, across the length of what is in front of that
    # (a body modelled with its abdomen hanging or swung aside is not all in one line).
    mid, axis, ta, smooth = lengthways(tv.astype(float))
    n = len(smooth)
    waist = cut('waist', tv, ta, smooth, 0.15, 0.8)
    behind = ta < waist if waist is not None else np.zeros(len(tv), bool)
    fv = tv[~behind]
    fmid, faxis, fa, fsmooth = lengthways(fv.astype(float))
    neck = cut('neck', fv, fa, fsmooth, 0.3, 0.92)
    ahead = np.zeros(len(tv), bool)
    if neck is not None: ahead[~behind] = fa >= neck
    say(f'trunk {n} long, waist at {waist / n:.2f}' if waist is not None else f'trunk {n} long, no waist')
    say(f'neck at {neck / len(fsmooth):.2f} of what is in front of it' if neck is not None else 'no neck')
    back0, front0 = float(((tv - mid) @ axis).min()), float(((fv - fmid) @ faxis).min())

    def where(p):
        """How far along the trunk's own length a place is (steps from its hind end)."""
        return (np.asarray(p, float) - mid) @ axis - back0

    def forward(p):
        """How far along what is in front of the waist a place is (steps from the waist end of it)."""
        return (np.asarray(p, float) - fmid) @ faxis - front0

    P = np.zeros(F.shape, np.uint8)  # the bone's place + 1
    bones = [{'kind': BODY, 'above': -1}]
    P[tuple(tv[~behind & ~ahead].T)] = 1

    def seam(steps, at, fallback):
        """The middle of the trunk where it is cut."""
        near = np.abs(steps - at) <= 1.0
        return tv[near].mean(0) if near.any() else fallback

    fsteps = np.full(len(tv), -9.0)
    fsteps[~behind] = fa
    abdomen = sting = head = None
    half = None
    if behind.any():
        abdomen = len(bones)
        P[tuple(tv[behind].T)] = abdomen + 1
        j = seam(ta, waist, mid)
        # its far end: the middle of what is furthest from its waist
        far = tv[behind][ta[behind] <= np.percentile(ta[behind], 8)].mean(0)
        bones.append({'kind': ABDOMEN, 'above': 0, 'joint': j, 'end': far})
        if hints.get('tail', True):
            # cut again half way along its own length, from its waist to its far end
            own = far - j
            reach = np.linalg.norm(own)
            own = own / max(reach, 1e-6)
            d = (tv[behind] - j) @ own
            half = (j, own, 0.5 * reach)
            end = d >= half[2]
            if end.any() and (~end).any():
                sting = len(bones)
                P[tuple(tv[behind][end].T)] = sting + 1
                ring = tv[behind][np.abs(d - half[2]) <= 1.0]
                at = ring.mean(0) if len(ring) else j + own * half[2]
                bones[abdomen]['end'] = at
                bones.append({'kind': STING, 'above': abdomen, 'joint': at, 'end': far})
    if ahead.any():
        head = len(bones)
        P[tuple(tv[ahead].T)] = head + 1
        front = tv[ahead][fsteps[ahead] >= np.percentile(fsteps[ahead], 75)].mean(0)
        bones.append({'kind': HEAD, 'above': 0, 'joint': seam(fsteps, neck, fmid), 'end': front})
    body = P == 1
    bones[0]['joint'] = centre(body)
    bones[0]['end'] = bones[head]['joint'] if head is not None else centre(body) + faxis * 0.25 * len(fsmooth)

    # --- The thin things, each by where it joins the trunk.
    rest = F & ~ndi.binary_dilation(trunk, structure=ALL)
    rl, rn = ndi.label(rest, structure=ALL)
    margin = 0.06 * n
    wings, legs = [], []
    for i in range(1, rn + 1):
        piece = rl == i
        size = int(piece.sum())
        touch = ndi.binary_dilation(piece, structure=ALL, iterations=2) & trunk
        if size < 12 or not touch.any(): continue
        joint = centre(touch)
        at = where(joint)
        if neck is not None and forward(joint) >= neck and at >= (waist or 0):
            P[piece] = head + 1
        elif waist is not None and at < waist - margin:
            # the sting and whatever else grows on the abdomen: with the end of it, if that is where it grows
            part = abdomen
            if sting is not None and (joint - half[0]) @ half[1] >= half[2]: part = sting
            P[piece] = part + 1
            if part == (sting if sting is not None else abdomen):
                pv = np.argwhere(piece)
                tip = pv[np.argmax(np.linalg.norm(pv - bones[part]['joint'], axis=1))]
                if np.linalg.norm(tip - bones[part]['joint']) > np.linalg.norm(bones[part]['end'] - bones[part]['joint']): bones[part]['end'] = tip.astype(float)
        else:
            mine = {'all': piece, 'size': size, 'joint': joint, 'middle': centre(piece), 'touch': touch}
            (wings if mine['middle'][1] > joint[1] else legs).append(mine)
    # a hair on its back is no wing, a bristle under it no leg
    wings = [f for f in wings if f['size'] >= 0.2 * max(g['size'] for g in wings)]
    legs = [f for f in legs if f['size'] >= 0.2 * max(g['size'] for g in legs)]
    if len(wings) < 2: raise ValueError(f'{len(wings)} wings found')
    cx = bones[0]['joint'][0]
    order = lambda f: (f['joint'][0] > cx, -f['joint'][2])
    for wing in sorted(wings, key=order):
        pv = np.argwhere(wing['all'])
        # its tip: the middle of what is furthest from where it grows
        d = np.linalg.norm(pv - wing['joint'], axis=1)
        P[wing['all']] = len(bones) + 1
        bones.append({'kind': WING, 'above': 0, 'joint': wing['joint'], 'end': pv[d >= np.percentile(d, 92)].mean(0)})
    left = sum(1 for f in wings if f['joint'][0] <= cx)
    say(f'{len(wings)} wings ({left} and {len(wings) - left})')
    kneed = 0
    for leg in sorted(legs, key=order):
        seeds = ndi.binary_dilation(leg['touch'], structure=ALL, iterations=2) & leg['all']
        G = beast.geodesic(leg['all'], seeds)
        far = int(G.max())
        up = len(bones)
        P[leg['all']] = up + 1
        tip = centre(G >= max(0, far - 2))
        if hints.get('knees', True) and far >= 0.12 * h:
            knee_at = far // 2
            knee = centre((G >= knee_at - 1) & (G <= knee_at + 1))
            P[leg['all'] & (G >= knee_at)] = up + 2
            bones.append({'kind': UPPER, 'above': 0, 'joint': leg['joint'], 'end': knee})
            bones.append({'kind': LOWER, 'above': up, 'joint': knee, 'end': tip})
            kneed += 1
        else:
            bones.append({'kind': UPPER, 'above': 0, 'joint': leg['joint'], 'end': tip})
    left = sum(1 for f in legs if f['joint'][0] <= cx)
    say(f'{len(legs)} legs ({left} and {len(legs) - left}), {kneed} with knees')
    # what is left (the skin of the trunk under the thin things, scraps, a feeler in pieces) goes with what is nearest
    need = F & (P == 0)
    if need.any():
        idx = ndi.distance_transform_edt(P == 0, return_indices=True)[1]
        P[need] = P[idx[0][need], idx[1][need], idx[2][need]]
    info = {'height': h, 'length': length, 'lo': lo}
    return F, P, bones, info, cells


def export(name, out):
    notes = []
    F, P, bones, info, cells = segment(name, HOVERERS.get(name, {}), notes.append)
    return P, bones, crawler.write(name, out, b'RIGH', P, bones, info, cells, KINDS, SOFT, notes)


def tint(bones, k):
    kind = bones[k]['kind']
    if kind == BODY: return (235, 235, 235)
    if kind == ABDOMEN: return (160, 160, 170)
    if kind == STING: return (105, 105, 120)
    if kind == HEAD: return (255, 140, 200)
    if kind == WING: return (255, 150, 40) if sum(1 for b in bones[:k] if b['kind'] == WING) % 2 == 0 else (250, 220, 70)
    turn = sum(1 for b in bones[:k + 1] if b['kind'] == UPPER) if kind == UPPER else sum(1 for b in bones[:k] if b['kind'] == UPPER)
    blue = turn % 2 == 1
    if kind == UPPER: return (50, 90, 255) if blue else (40, 170, 40)
    return (90, 210, 255) if blue else (190, 240, 90)


def main(argv):
    maps = [a[len('--map='):] for a in argv if a.startswith('--map=')]
    names = [a for a in argv if not a.startswith('--')]
    if '--all' in argv: names = sorted(HOVERERS)
    if not names:
        print(__doc__)
        return 1
    failed = 0
    rows = []
    for name in names:
        try:
            P, bones, meshes = export(name, f'{LOW}/{name}.hoverer.gz')
            if maps: rows.append(crawler.picture(name, P, bones, meshes[0][0], tint=tint))
        except ValueError as e:  # a model that is no hoverer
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
