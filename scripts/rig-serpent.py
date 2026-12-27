#!/usr/bin/env python3
"""Rigs the low-poly models that go on no legs at all (the cave wyrm): writes game/models/lowpoly/NAME.serpent.gz
beside NAME.msh.gz, NAME_lite.msh.gz and NAME.vox.gz.

scripts/rig-lowpoly.py rigs what stands like a person, scripts/rig-beast.py what stands on four legs and
scripts/rig-crawler.py what stands on many; this rigs what lies on the ground along its whole length and goes by
winding: a chain of bones from the tip of its tail to its head, found from its shape alone:

  1. The triangles are filled in as voxels three times finer than the voxel copy (rig-lowpoly.py's voxelise).
  2. What stands on its back (spines, crystals) is taken off: whatever is thinner than a ball of `spines` of its
     height. The tip of its tail is thinner than that too, and is all there is behind the body, so it stays.
  3. It is followed from the tip of its tail through the solid, a step at a time in every direction at once: how many
     steps each voxel is from the tail says how far along it is, and the middle of the voxels as far along as each
     other is its spine. Its chest is where the spine starts to climb (it carries its neck and head up off the
     ground; one that lies flat is cut two thirds of the way along), and its head begins where its neck is
     narrowest: its throat.
  4. What lies on the ground is cut into `spine` pieces of the same length, the last of them its chest, and its neck
     into `neck` pieces. The chest is the root: each piece behind it hangs from the one in front of it, and each
     piece of the neck from the one below it.
  5. Its mouth is the deepest groove across the front of its head, seen from the side, and its jaw is what is below
     that, back to where the underside of the head ends and the front of the neck drops away: the notch between
     them is its hinge. A head with no groove has no jaw of its own.
  6. Every triangle of both meshes gets its part, and every corner a weight: how far it follows the part above its
     own (rig-beast.py's tri_parts and weights), so the game bends the skin round a joint instead of opening it.
     What stands on its back goes with the piece of it that is nearest.

The file ("RIGS" version 1, gzipped, little endian) is laid out as rig-crawler.py's: the height and the length (file
voxels); the number of bones, and for each its kind (0 the chest, 1 a piece of the body behind it, 2 a piece of the
neck, 3 the head, 4 the jaw), the bone above it (its place in this list, -1 for the chest), its joint and its far end
(file voxels); the voxel copy's size and a part for each of its voxels (a bone's place in the list plus 1, 0 for none;
x fastest, then y, then z); then for the triangles close up and further out, in their files' order, a part each and a
weight a corner. The chest comes first, then the body from the chest back to the tail, the neck from the chest up, the
head and the jaw. It is read by game/scripts/Detail/Sculpted.Serpents.cs.

Usage: scripts/rig-serpent.py NAME [NAME ...]        (needs numpy and scipy; some seconds a model)
       scripts/rig-serpent.py --all                  every model in SERPENTS below
       scripts/rig-serpent.py --map=OUT.png NAME...  also draws each model from the side, the front and above in
                                                     OUT.png (needs Pillow), every part in its own colour with its joints

Look at the map of every new rig: the chest is white, the body behind it blue and green in turn to the tail, the neck
purple (paler in turn), the head pink and the jaw orange. The head should be all of the head and none of the neck, and
the jaw all that drops when its mouth opens. Then see it move: the game's --lab=bend:NAME puts every joint through its
range in the same colours. Run it again for a model whenever its mesh or voxel copy is made again: the game refuses a
rig that does not fit.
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

CHEST, BODY, NECK, HEAD, JAW = range(5)
KINDS = ['chest', 'body', 'neck', 'head', 'jaw']
# how far a bone's skin bends from its joint, in joint radii: a jaw is hinged, the rest of it bends all the way along
SOFT = {BODY: 1.0, NECK: 1.0, HEAD: 0.7, JAW: 0.12}

# The models, and what a few need told about them (shares of the model's height unless it says otherwise):
#   spines      how thick what stands on its back may be: thinner than that is not its body (0.08 without)
#   spine       how many pieces what lies on the ground is cut into, its chest one of them (7 without)
#   neck        how many pieces its neck is cut into (3 without)
#   chest, head where along it (a share of its length, from the tail) its chest ends and its head begins, for a model
#               whose spine does not show it
#   jaw         False for a head that has a groove across its front that is not its mouth
SERPENTS = {'cave_wyrm': {}}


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
    if length < 1.5 * h: raise ValueError('not long enough for a serpent')

    # --- Its body, without what stands on its back; the tip of its tail with it.
    core = beast.opened(F, hints.get('spines', 0.08) * h)
    lab, n = ndi.label(core)
    if n == 0: raise ValueError('nothing thick enough to be a body')
    core = lab == 1 + int(np.argmax(ndi.sum(core, lab, range(1, n + 1))))
    zc = int(np.where(core.any((0, 1)))[0][0])
    B = core.copy()
    B[:, :, :zc + 2] |= F[:, :, :zc + 2]
    seeds = np.zeros_like(B)
    seeds[:, :, z0:z0 + 3] = B[:, :, z0:z0 + 3]
    G = beast.geodesic(B, seeds)
    B &= G >= 0
    gm = int(G.max())

    # --- Its spine: the middle of the voxels as far along as each other.
    at = np.nonzero(B)
    g = G[at]
    w = max(2, gm // 60)
    box = np.ones(2 * w + 1)
    count = np.convolve(np.bincount(g, minlength=gm + 1).astype(float), box, 'same')
    line = np.stack([np.convolve(np.bincount(g, weights=at[a], minlength=gm + 1), box, 'same') for a in range(3)], 1) / np.maximum(count, 1)[:, None]
    area = count / (2 * w + 1)
    span = max(4, gm // 20)

    def rise(a):
        d = line[min(gm, a + span)] - line[max(0, a - span)]
        return d[1] / max(float(np.linalg.norm(d)), 1e-6)

    if 'chest' in hints: chest = int(hints['chest'] * gm)
    else:
        chest = next((a for a in range(gm // 3, gm - span) if rise(a) > 0.5), None)
        if chest is None:
            chest = 2 * gm // 3
            say('lies flat')
    if 'head' in hints: head = int(hints['head'] * gm)
    else:
        a0, a1 = chest + int(0.3 * (gm - chest)), gm - max(span, gm // 20)
        if a1 <= a0: raise ValueError('no room for a neck and a head')
        # the first place it stops narrowing and widens again: further on it narrows to its snout, which is no throat
        head = a0
        for a in range(a0, a1):
            if area[a] < area[head]: head = a
            elif area[a] > 1.08 * area[head]: break
    say(f'{gm} steps long, chest at {chest}, head at {head}')

    spine, neck = hints.get('spine', 7), hints.get('neck', 3)
    if chest < 4 * spine or head - chest < 4 * neck: raise ValueError('pieces too short to bend')
    # the bones in the file's order: the chest, the body from it back to the tail, the neck up from it, the head
    lying = np.clip(G * spine // chest, 0, spine - 1)
    rising = np.clip((G - chest) * neck // (head - chest), 0, neck - 1)
    bone = np.where(G >= head, spine + neck, np.where(G >= chest, spine + rising, spine - 1 - lying))
    P = np.zeros(F.shape, np.uint8)
    P[B] = bone[B] + 1
    cut = lambda k: chest * k / spine
    mid = lambda a: line[int(np.clip(round(a), 0, gm))]
    bones = [{'kind': CHEST, 'above': -1, 'joint': mid((cut(spine - 1) + chest) / 2), 'end': mid(chest)}]
    for j in range(1, spine):
        bones.append({'kind': BODY, 'above': j - 1, 'joint': mid(cut(spine - j)), 'end': mid(cut(spine - 1 - j))})
    bones[-1]['end'] = np.array(np.nonzero(seeds)).mean(1)
    step = (head - chest) / neck
    for j in range(neck):
        bones.append({'kind': NECK, 'above': spine + j - 1 if j else 0, 'joint': mid(chest + j * step), 'end': mid(chest + (j + 1) * step)})
    # everything else of it goes with the labelled voxel nearest: what stands on its back, and the corners the opening took off
    near = ndi.distance_transform_edt(P == 0, return_indices=True)[1]
    P = np.where(F, P[near[0], near[1], near[2]], 0).astype(np.uint8)
    hd = spine + neck
    H = P == hd + 1
    if not H.any(): raise ValueError('no head')
    hz = np.where(H.any((0, 1)))[0]
    tip = np.array(np.nonzero(H[:, :, hz[-1] - 2:])).mean(1) + (0, 0, hz[-1] - 2)
    bones.append({'kind': HEAD, 'above': hd - 1, 'joint': mid(head), 'end': tip})

    # --- Its jaw: what is below the groove across the front of its head.
    if hints.get('jaw', True):
        cx = int(round(mid(head)[0]))
        N = (P >= spine + 1)  # its neck and its head
        slab = N[max(0, cx - 2):cx + 3].any(0)  # [y, z] down its middle
        hy = np.where(H.any((0, 2)))[0]
        # how far forward it reaches at each height, and the deepest groove between two bulges: its mouth
        front = np.array([np.max(np.nonzero(slab[y])[0], initial=-1) for y in range(Y)], float)
        best, mouth = 0.0, None
        for y in range(hy[0] + 2, hy[-1] - 1):
            if front[y] < 0: continue
            deep = min(front[y + 1:hy[-1] + 1].max(), front[hy[0]:y].max()) - front[y]
            if deep > best: best, mouth = deep, y
        if mouth is None or best < max(3, 0.015 * h): say('no mouth to see: no jaw')
        else:
            # the underside of what is below the mouth, from the front back: the jaw ends where it meets the front of
            # the neck, which drops away under it; the notch between them is its hinge
            zf = int(front[hy[0]:mouth].max())
            under = lambda z: int(np.min(np.nonzero(slab[:mouth, z])[0], initial=mouth))
            floor = float(np.median([under(z) for z in range(zf - int(0.4 * (zf - mid(head)[2])), zf - 1)]))
            hinge = next((z for z in range(zf - 2, 0, -1) if under(z) < floor - 0.06 * h), int(mid(head)[2]))
            hinge = max(range(hinge + 1, min(zf, hinge + 1 + max(2, int(0.12 * h)))), key=under, default=hinge + 1)
            Jw = N.copy()
            Jw[:, mouth:, :] = False
            Jw[:, :, :hinge] = False
            if Jw.sum() < 0.02 * H.sum(): say('no jaw under its mouth')
            else:
                P[Jw] = hd + 2
                jz = np.where(Jw.any((0, 1)))[0]
                jtip = np.array(np.nonzero(Jw[:, :, jz[-1] - 2:])).mean(1) + (0, 0, jz[-1] - 2)
                bones.append({'kind': JAW, 'above': hd, 'joint': np.array([mid(head)[0], under(hinge), hinge], float), 'end': jtip})
                say(f'mouth {best:.0f} deep at height {(mouth - lo) / h:.2f}, jaw hinged {(zf - hinge) / h:.2f} back')
    info = {'height': h, 'length': length, 'lo': lo}
    return F, P, bones, info, cells


def export(name, out):
    notes = []
    F, P, bones, info, cells = segment(name, SERPENTS.get(name, {}), notes.append)
    return P, bones, crawler.write(name, out, b'RIGS', P, bones, info, cells, KINDS, SOFT, notes)


def tint(bones, k):
    kind = bones[k]['kind']
    if kind == CHEST: return (235, 235, 235)
    if kind == HEAD: return (255, 140, 200)
    if kind == JAW: return (255, 150, 40)
    turn = sum(1 for b in bones[:k] if b['kind'] == kind)
    if kind == BODY: return (50, 90, 255) if turn % 2 == 0 else (40, 170, 40)
    return (150, 90, 220) if turn % 2 == 0 else (210, 180, 255)


def main(argv):
    maps = [a[len('--map='):] for a in argv if a.startswith('--map=')]
    names = [a for a in argv if not a.startswith('--')]
    if '--all' in argv: names = sorted(SERPENTS)
    if not names:
        print(__doc__)
        return 1
    failed = 0
    rows = []
    for name in names:
        try:
            P, bones, meshes = export(name, f'{LOW}/{name}.serpent.gz')
            if maps: rows.append(crawler.picture(name, P, bones, meshes[0][0], tint=tint))
        except ValueError as e:  # a model that is no serpent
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
