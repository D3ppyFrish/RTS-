#!/usr/bin/env python3
"""Rigs the four-legged low-poly beasts: writes game/models/lowpoly/NAME.beast.gz beside NAME.msh.gz, NAME_lite.msh.gz
and NAME.vox.gz.

A low-poly beast (a wolf, a boar, a deer) is a mesh in one piece standing as it was modelled. scripts/rig-lowpoly.py
rigs what stands like a person; this rigs what stands on four legs, from its shape alone:

  1. The triangles are filled in as voxels three times finer than the voxel copy (rig-lowpoly.py's voxelise).
  2. The four feet are the four things standing on the ground, one in each quarter. Each leg is followed up from its
     foot, slice by slice, until it joins the body (the slice it is in is suddenly much bigger, or is another leg's
     too). Its foot is on the ground under its ankle (where it is thinnest near the ground, not the middle of the
     paw), its top joint (hip or shoulder) a little way up into the body over the leg's top, its middle joint (hock
     or knee) where the leg is most bent, or a little under half way down it if it is straight. A foreleg's knee is
     put just in front of the line from shoulder to foot whichever way the model has it, so it folds forward as a
     knee does; a hock stays where it is, behind its own.
  3. What is left is the trunk. From behind, the tail is what there is before the trunk is thick (or as far as BEASTS
     says, for a tail as thick as the body; a tail that hangs apart from the body is still its tail, and turns about
     its own top); from the front, the neck starts just in front of the forelegs and the head a share of the way from
     there to the nose that BEASTS can set (measured through the body, so a neck that goes up is followed up). The
     trunk is split half way between hips and shoulders: the hindquarters carry the hind legs and the tail, the
     forequarters the forelegs and the neck, and the two turn about the waist, so the back bends.
  4. Every triangle of both meshes gets its part, and every corner a weight: how far it follows the part above its
     own (1 at the joint, falling away along the surface), so the game bends the skin round a joint instead of
     opening it (Detail/Sculpted.Rigged.cs, SkinnedParts).

The file ("RIGB" version 1, gzipped, little endian): the height and the length (file voxels); the number of bones,
and for each its kind (the order of BeastBone in game/scripts/Detail/Sculpted.Beasts.cs: hind 0, fore 1, neck 2,
head 3, tail 4, then upper and lower of the foreleg on the -x side 5 6, on the +x side 7 8, of the hind leg on the -x
side 9 10, on the +x side 11 12), the bone above it (-1 for the hindquarters), its joint and its far end (file
voxels); the voxel copy's size and a part for each of its voxels (a bone's kind plus 1, 0 for none; x fastest, then y,
then z); then for the triangles close up and further out, in their files' order, a part each and a weight a corner.

Usage: scripts/rig-beast.py NAME [NAME ...]        (needs numpy and scipy; a few seconds a model)
       scripts/rig-beast.py --all                  every beast in BEASTS below
       scripts/rig-beast.py --map=OUT.png NAME...  also draws each model from the side, the front and above in
                                                   OUT.png (needs Pillow), every part in its own colour with its joints

Look at the map of every new rig: the hindquarters are white, the forequarters grey, the neck violet, the head pink,
the tail orange, the legs' upper bones blue and green and their lower bones the paler blue and green. Each leg should
be one colour above its middle joint and one below, cut where it meets the belly; the head should be all of the head,
ears, horns and antlers too. Then see it move: the game's --lab=bend:NAME puts every joint through its range in the
same colours, --lab=reel:NAME through everything it does. Run it again for a model whenever its mesh or voxel copy
is made again: the game refuses a rig that does not fit.
"""
import gzip
import importlib.util
import os
import struct
import sys

import numpy as np
from scipy import ndimage as ndi
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components, dijkstra

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location('rig_lowpoly', os.path.join(HERE, 'rig-lowpoly.py'))
low = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(low)
LOW, S, EIGHT = low.LOW, low.S, low.EIGHT

HIND, FORE, NECK, HEAD, TAIL, FUL, FLL, FUR, FLR, HUL, HLL, HUR, HLR = range(13)
NAMES = ['hind', 'fore', 'neck', 'head', 'tail', 'foreUpL', 'foreLoL', 'foreUpR', 'foreLoR', 'hindUpL', 'hindLoL', 'hindUpR', 'hindLoR']
# bone -> (the bone above it, how far its skin bends from the joint in joint radii)
PARENT = {FORE: (HIND, 1.1), NECK: (FORE, 0.9), HEAD: (NECK, 0.7), TAIL: (HIND, 4.0),
          FUL: (FORE, 0.9), FLL: (FUL, 1.0), FUR: (FORE, 0.9), FLR: (FUR, 1.0),
          HUL: (HIND, 0.9), HLL: (HUL, 1.0), HUR: (HIND, 0.9), HLR: (HUR, 1.0)}
LEGS = ((FUL, FLL), (FUR, FLR), (HUL, HLL), (HUR, HLR))

# The beasts, and what a few need told about them (shares of the way from the front of the forelegs to the nose, or of
# the model's length):
#   head        where the head starts on the way from the neck's start to the nose (0.4 without)
#   neck        how far in front of the forelegs the neck starts (0.02 of the length without)
#   tail        how thick, as a share of the trunk, the body is where the tail ends (0.4 without)
#   tail_to     or where the tail ends, as a share of the length from behind: for a tail as thick as the body
#   nose_under  the nose is the front of what is under this share of the height: for horns that reach past it
#   hip, shoulder   how far up into the body over a leg its top joint is (0.3 without)
BEASTS = {'wolf': {'tail_to': 0.33}, 'boar': {'head': 0.2}, 'deer': {'nose_under': 0.72, 'head': 0.55}, 'shade_stalker': {},
          'blight_hound': {}, 'pack_pony': {'tail_to': 0.15, 'head': 0.5}}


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
    P = np.zeros(F.shape, np.uint8)  # bone + 1
    J = {}

    # --- The feet: the four things standing on the ground, one in each quarter.
    slab = F[:, lo:lo + max(2, int(0.05 * h)) + 1, :].any(1)
    fl, fn = ndi.label(slab, structure=EIGHT)
    if fn < 4: raise ValueError(f'{fn} things on the ground, not four feet')
    areas = np.array(ndi.sum(slab, fl, range(1, fn + 1)))
    cents = np.array(ndi.center_of_mass(slab, fl, range(1, fn + 1)))
    big = [i for i in np.argsort(-areas) if areas[i] >= 0.2 * np.sort(areas)[-4]][:8]
    # front and back: either side of the widest gap along the model between them
    order = sorted(big, key=lambda i: cents[i][1])
    gaps = [cents[order[k + 1]][1] - cents[order[k]][1] for k in range(len(order) - 1)]
    split = (cents[order[int(np.argmax(gaps))]][1] + cents[order[int(np.argmax(gaps)) + 1]][1]) / 2
    cx = float(np.mean([cents[i][0] for i in big]))
    feet = {}
    for (front, side), (up, lowr) in zip(((1, -1), (1, 1), (0, -1), (0, 1)), LEGS):
        best = None
        for i in big:
            if (cents[i][1] > split) != bool(front) or (cents[i][0] - cx) * side <= 0: continue
            if best is None or areas[i] > areas[best]: best = i
        if best is None: raise ValueError(f'no foot found for {NAMES[up]}')
        feet[up] = fl == best + 1

    # --- Each leg, followed up from its foot until it joins the body.
    prev = dict(feet)
    seen = {k: [] for k in feet}       # (y, mask) of each slice of each leg
    size = {k: [] for k in feet}
    done = {}
    for y in range(lo, top + 1):
        sl, sn = ndi.label(F[:, y, :], structure=EIGHT)
        ids = {}
        for k in prev:
            if k in done: continue
            ids[k] = low.comp_at(sl, ndi.binary_dilation(prev[k], EIGHT))
        for k, i in ids.items():
            if i == 0:
                if y - lo <= 0.06 * h: continue
                done[k] = y
                continue
            m = sl == i
            a = int(m.sum())
            shared = any(j != k and ids[j] == i for j in ids)
            grown = len(size[k]) > 4 and y - lo > 0.15 * h and a > hints.get('join', 2.2) * np.median(size[k])
            if (shared and y - lo > 0.1 * h) or grown:
                done[k] = y
                continue
            if shared:
                # two feet in one piece low down (hooves that touch): each keeps its own side of what joins them
                other = [j for j in ids if j != k and ids[j] == i][0]
                xk, zk = low.centre(prev[k]); xo, zo = low.centre(prev[other])
                gx, gz = np.nonzero(m)
                mine = (gx - xk) ** 2 + (gz - zk) ** 2 <= (gx - xo) ** 2 + (gz - zo) ** 2
                mm = np.zeros_like(m); mm[gx[mine], gz[mine]] = True
                m = mm
            seen[k].append((y, m)); size[k].append(int(m.sum())); prev[k] = m
        if len(done) == 4: break
    for k in feet:
        if len(seen[k]) < 0.12 * h: raise ValueError(f'{NAMES[k]} is only {len(seen[k])} slices high')
    body_top = np.where(F.any(1), F.shape[1] - 1 - np.argmax(F[:, ::-1, :], axis=1), -1)  # highest solid y of each column

    leg = np.zeros(F.shape, np.uint8)
    for (up, lowr), front in zip(LEGS, (True, True, False, False)):
        ytop, mtop = seen[up][-1]
        track = np.array([(low.centre(m)[0], y, low.centre(m)[1]) for y, m in seen[up]])
        # the foot: on the ground under where the leg is thinnest over its paw or hoof, not out at its toes
        low_part = max(3, int(0.3 * len(size[up])))
        thin = 1 + int(np.argmin(size[up][1:low_part]))
        foot = np.array([track[thin][0], lo, track[thin][2]], float)
        tx, tz = int(round(track[-1][0])), int(round(track[-1][2]))
        r = 2
        above = body_top[max(0, tx - r):tx + r + 1, max(0, tz - r):tz + r + 1].max()
        f = hints.get('shoulder' if front else 'hip', 0.3)
        hip = np.array([track[-1][0], ytop + f * max(0, above - ytop), track[-1][2]], float)
        # the middle joint: where the leg's own line is furthest from the straight way from the foot to its top
        along = hip - foot
        n = np.linalg.norm(along); along /= n
        rel = track - foot
        t = rel @ along
        off = rel - np.outer(t, along)
        dist = np.linalg.norm(off, axis=1)
        ok = (t >= 0.22 * n) & (t <= 0.62 * n)
        bent = float(dist[ok].max() / n) if ok.any() else 0.0
        if ok.any() and bent >= 0.07:
            knee = track[np.where(ok)[0][int(np.argmax(dist[ok]))]].astype(float)
        else:
            want = 0.45 * n
            knee = track[int(np.argmin(np.abs(t - want)))].astype(float)
        away = (knee - foot) - along * ((knee - foot) @ along)
        if front and away[2] < 0.02 * n:
            # A foreleg folds forward at the knee: its joint goes on the line of the leg, a touch to the front, so that
            # is the way the game bends it (the skin is its own shape whatever line the bones take through it).
            knee = foot + along * ((knee - foot) @ along) + np.array([0.0, 0.0, 0.02 * n])
            away = (knee - foot) - along * ((knee - foot) @ along)
        J[up] = (hip, knee); J[lowr] = (knee, foot)
        # how far its middle joint is off the line from its top to its foot, of its length: + forward, - back
        say(f'{NAMES[up]} top {ytop - lo}/{h} bent {np.linalg.norm(away) / n * (1 if away[2] >= 0 else -1):+.2f}')
        # its voxels: above the knee's level across the leg's line, or below
        cut = (knee - foot) @ along
        for y, m in seen[up]:
            gx, gz = np.nonzero(m)
            tt = (np.stack([gx, np.full(len(gx), y), gz], 1) - foot) @ along
            upper = tt >= cut
            P[gx[upper], y, gz[upper]] = up + 1
            P[gx[~upper], y, gz[~upper]] = lowr + 1
            leg[gx, y, gz] = 1
    B = F & (leg == 0)
    # scraps of the legs' slices left behind (a tuft, a claw) go with the leg they touch
    lab, n = ndi.label(B, structure=low.ALL26)
    if n > 1:
        sizes = np.bincount(lab.ravel()); sizes[0] = 0
        main = int(sizes.argmax())
        near = ndi.distance_transform_edt(P == 0, return_indices=True)[1]
        for i in range(1, n + 1):
            if i == main or sizes[i] > 0.02 * sizes[main]: continue
            m = lab == i
            gx, gy, gz = np.nonzero(m)
            P[m] = P[near[0][gx, gy, gz], near[1][gx, gy, gz], near[2][gx, gy, gz]]
            B[m] = False

    hipz = (J[HUL][0][2] + J[HUR][0][2]) / 2
    shz = (J[FUL][0][2] + J[FUR][0][2]) / 2
    hipy = (J[HUL][0][1] + J[HUR][0][1]) / 2
    if shz - hipz < 0.15 * length: raise ValueError('its hips and shoulders are not apart')

    # --- The tail: from behind, what there is before the trunk is thick.
    area = B.sum((0, 1)).astype(float)
    ref = float(np.median(area[int(hipz):int(shz) + 1]))
    thick = hints.get('tail', 0.4) * ref
    zc = z0
    while zc < hipz and area[zc] < thick: zc += 1
    if 'tail_to' in hints: zc = z0 + int(hints['tail_to'] * length)
    say('behind ' + ' '.join(f'{area[z] / ref:.1f}' for z in range(z0, int(hipz), max(1, length // 40))))
    # not into the hind legs' own tops
    zc = int(min(zc, min(np.nonzero(seen[k][-1][1])[1].min() for k in (HUL, HUR))))
    tail = B.copy(); tail[:, :, zc:] = False
    has_tail = tail.sum() > 30
    Bt = B & ~tail
    if has_tail:
        P[tail] = TAIL + 1
        touch = ndi.binary_dilation(Bt, low.ALL26) & tail
        if touch.any():
            root = np.array([v.mean() for v in np.nonzero(touch)], float)
            d = low.geodesic(tail, touch)
            tip = np.array([v.mean() for v in np.nonzero(d >= max(1, d.max() - 2))], float)
        else:
            # a tail apart from the body (it hangs behind it): from its top
            pts = np.stack(np.nonzero(tail), 1).astype(float)
            high = pts[:, 1] >= pts[:, 1].max() - 0.1 * (pts[:, 1].max() - pts[:, 1].min())
            root = pts[high].mean(0)
            far = np.linalg.norm(pts - root, axis=1)
            tip = pts[far >= 0.9 * far.max()].mean(0)
        J[TAIL] = (root, tip)
    say(f'tail from {(zc - z0) / length:.2f}' if has_tail else 'no tail')

    # --- The neck and the head, measured through the body from behind.
    zb = int(np.where(Bt.any((0, 1)))[0].min())
    seeds = np.zeros_like(Bt); seeds[:, :, zb:zb + 2] = Bt[:, :, zb:zb + 2]
    D = low.geodesic(Bt, seeds)
    def at_z(z):
        v = D[:, :, int(z)][Bt[:, :, int(z)]]
        return float(np.median(v)) if len(v) else float(z - zb)
    front_edge = max(np.nonzero(seen[k][-1][1])[1].max() for k in (FUL, FUR))
    d_neck = at_z(min(front_edge, z1)) + hints.get('neck', 0.02) * length
    # the nose: the front of it, under its horns if those reach further
    under = Bt & (np.arange(Y)[None, :, None] <= lo + hints.get('nose_under', 1.0) * h)
    zn = int(np.where(under.any((0, 1)))[0].max())
    nose_m = under & (np.arange(Z)[None, None, :] >= zn - 2)
    d_nose = float(np.median(D[nose_m]))
    nose = np.array([v.mean() for v in np.nonzero(nose_m)], float)
    span = d_nose - d_neck
    if span < 0.08 * length: raise ValueError('no room for a head in front of its forelegs')
    d_head = d_neck + hints.get('head', 0.4) * span
    reach = D >= 0
    P[reach & (D >= d_head)] = HEAD + 1
    P[reach & (D >= d_neck) & (D < d_head)] = NECK + 1
    zw = int(round((hipz + shz) / 2))
    trunk = reach & (D < d_neck)
    zz = np.arange(Z)[None, None, :]
    P[trunk & (zz >= zw)] = FORE + 1
    P[trunk & (zz < zw)] = HIND + 1
    # anything of the trunk not reached from behind (it hangs on by a corner) goes with what it touches
    left = Bt & (P == 0)
    if left.any():
        near = ndi.distance_transform_edt(~(Bt & (P > 0)), return_indices=True)[1]
        gx, gy, gz = np.nonzero(left)
        P[left] = P[near[0][gx, gy, gz], near[1][gx, gy, gz], near[2][gx, gy, gz]]

    def middle(mask):
        return np.array([v.mean() for v in np.nonzero(mask)], float)
    ring = reach & (np.abs(D - d_neck) <= 1.5)
    neck = middle(ring)
    ring = reach & (np.abs(D - d_head) <= 1.5)
    head = middle(ring)
    gx, gy = np.nonzero(Bt[:, :, zw])
    # the back bends about a line nearer the spine than the belly
    waist = np.array([gx.mean(), gy.mean() + 0.25 * (gy.max() - gy.mean()), zw], float)
    pelvis = np.array([(J[HUL][0][0] + J[HUR][0][0]) / 2, hipy, hipz], float)
    J[HIND] = (pelvis, waist)
    J[FORE] = (waist, neck)
    J[NECK] = (neck, head)
    J[HEAD] = (head, nose)
    info = {'height': h, 'length': length, 'lo': lo, 'has_tail': has_tail}
    return F, P, J, info, cells


def tri_parts(T, P, near):
    """The bone (plus 1) of each triangle: of the labelled fine voxel nearest a point just inside its middle; scraps go with what is round them."""
    n = len(T)
    mid = T.mean(1)
    nrm = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0])
    nrm = nrm / np.maximum(np.linalg.norm(nrm, axis=1, keepdims=True), 1e-9)
    q = (mid - nrm * (0.6 / S)) * S
    ix = np.clip(np.floor(q).astype(int), 0, np.array(P.shape) - 1)
    part = P[near[0][ix[:, 0], ix[:, 1], ix[:, 2]], near[1][ix[:, 0], ix[:, 1], ix[:, 2]], near[2][ix[:, 0], ix[:, 1], ix[:, 2]]].astype(np.int16)
    key = np.round(T.reshape(-1, 3) * 2000).astype(np.int64)
    _, inv = np.unique(key, axis=0, return_inverse=True)
    inv = inv.reshape(n, 3)
    edges = {}
    for t in range(n):
        for k in range(3):
            a, b = int(inv[t, k]), int(inv[t, (k + 1) % 3])
            edges.setdefault((min(a, b), max(a, b)), []).append(t)
    area = np.linalg.norm(np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]), axis=1) / 2
    pos = np.zeros((int(inv.max()) + 1, 3)); pos[inv.reshape(-1)] = T.reshape(-1, 3)
    # a few triangles of one part alone among another's would be torn out of it as the part moves
    for _ in range(3):
        ea, eb = [], []
        for ts in edges.values():
            if len(ts) == 2 and part[ts[0]] == part[ts[1]]: ea.append(ts[0]); eb.append(ts[1])
        nc, comp = connected_components(coo_matrix((np.ones(len(ea)), (ea, eb)), shape=(n, n)), directed=False)
        carea = np.bincount(comp, weights=area, minlength=nc)
        cpart = np.zeros(nc, np.int16); cpart[comp] = part
        most = np.zeros(len(NAMES) + 2)
        np.maximum.at(most, cpart, carea)
        border = {}
        for (a, b), ts in edges.items():
            if len(ts) == 2 and part[ts[0]] != part[ts[1]]:
                ln = float(np.linalg.norm(pos[a] - pos[b]))
                for me, other in ((ts[0], ts[1]), (ts[1], ts[0])):
                    d = border.setdefault(int(comp[me]), {})
                    d[int(part[other])] = d.get(int(part[other]), 0.0) + ln
        moved = 0
        newpart = part.copy()
        for c, around in border.items():
            if carea[c] >= 0.12 * most[cpart[c]]: continue
            newpart[comp == c] = max(around, key=around.get); moved += 1
        part = newpart
        if not moved: break
    return part.astype(np.uint8), inv


def weights(T, part, inv, J, say):
    """How far each corner follows its part's parent (0..1): 1 where the two meet at their joint, falling away along the surface."""
    n = len(T)
    nv = int(inv.max()) + 1
    pos = np.zeros((nv, 3)); pos[inv.reshape(-1)] = T.reshape(-1, 3)
    W = np.zeros((n, 3))
    used = {}
    for p in range(len(NAMES)):
        used[p] = np.zeros(nv, bool); used[p][inv[part == p + 1].reshape(-1)] = True
    def geo(tris, seeds):
        e = np.concatenate([inv[tris][:, [0, 1]], inv[tris][:, [1, 2]], inv[tris][:, [2, 0]]])
        l = np.linalg.norm(pos[e[:, 0]] - pos[e[:, 1]], axis=1)
        g = coo_matrix((np.concatenate([l, l]) + 1e-9, (np.concatenate([e[:, 0], e[:, 1]]), np.concatenate([e[:, 1], e[:, 0]]))), shape=(nv, nv)).tocsr()
        return dijkstra(g, directed=False, indices=np.nonzero(seeds)[0], min_only=True)
    radius, pins = {}, {}
    for child, (parent, soft) in PARENT.items():
        if child not in J or not used[child].any(): continue
        shared = used[child] & used[parent]
        if shared.sum() < 3: say(f'{NAMES[child]}: no seam'); continue
        pj = (np.array(J[child][0]) + 0.5) / S
        d = np.linalg.norm(pos - pj, axis=1)
        radius[child] = float(np.median(d[shared])); pins[child] = shared
    for child, pin in pins.items():
        parent, soft = PARENT[child]
        tris = part == child + 1
        g = geo(tris, pin)
        # not past the middle of the bone, or a short one would never be all its own
        reach = max(1.0, min(soft * radius[child], 0.55 * float(np.linalg.norm(np.array(J[child][1]) - np.array(J[child][0]))) / S))
        w = np.clip(1 - g / reach, 0, 1)
        w = w * w * (3 - 2 * w)
        # none where its own children are fixed to it: they follow it as it stands
        kids = np.zeros(nv, bool)
        for c2, (p2, s2) in PARENT.items():
            if p2 == child and c2 in pins: kids |= pins[c2]
        if kids.any():
            g2 = geo(tris, kids)
            w = w * np.clip(g2 / max(0.5, 0.4 * radius[child]), 0, 1)
        w[pin] = np.where(kids[pin], 0.0, 1.0)
        W[tris] = w[inv[tris]]
    return W, radius


def export(name, out):
    notes = []
    F, P, J, info, cells = segment(name, BEASTS.get(name, {}), notes.append)
    X, Y, Z = cells.shape
    near = ndi.distance_transform_edt(P == 0, return_indices=True)[1]
    meshes = []
    for suffix in ('', '_lite'):
        T, C = low.loadmesh(f'{LOW}/{name}{suffix}.msh.gz')
        part, inv = tri_parts(T, P, near)
        W, radius = weights(T, part, inv, J, notes.append)
        meshes.append((part, W))
    f = lambda p: tuple((np.array(p, float) + 0.5) / S)
    bones = [k for k in range(len(NAMES)) if k in J]
    b = bytearray(b'RIGB')
    b += struct.pack('<i', 1)
    b += struct.pack('<ff', info['height'] / S, info['length'] / S)
    b += struct.pack('<i', len(bones))
    for k in bones:
        parent = PARENT[k][0] if k in PARENT else -1
        b += struct.pack('<ii', k, parent) + struct.pack('<3f', *f(J[k][0])) + struct.pack('<3f', *f(J[k][1]))
    # the voxel copy's voxels: the part most of each one's fine voxels have, else the nearest labelled voxel's
    blocks = P.reshape(X, S, Y, S, Z, S).transpose(0, 2, 4, 1, 3, 5).reshape(X, Y, Z, S ** 3)
    counts = np.stack([(blocks == q).sum(-1) for q in range(len(NAMES) + 1)], -1)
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
        # a triangle of a bone the model does not have (the tail) goes with the hindquarters
        own = np.where(np.isin(part - 1, bones), part, HIND + 1).astype(np.uint8)
        b += struct.pack('<i', len(own)) + own.tobytes() + np.round(W * 255).astype(np.uint8).tobytes()
    with gzip.GzipFile(out, 'wb', mtime=0) as fh: fh.write(bytes(b))
    counts = np.bincount(meshes[0][0], minlength=len(NAMES) + 1)[1:]
    print(f'{name}: {len(bones)} bones, near {len(meshes[0][0])} lite {len(meshes[1][0])} tris ({" ".join(str(int(c)) for c in counts)}), {len(b)} bytes; {"; ".join(notes)}', flush=True)
    return P, J, meshes


# ---- A picture of the rig ---------------------------------------------------------------------------------

TINTS = {HIND: (235, 235, 235), FORE: (150, 150, 160), NECK: (170, 120, 255), HEAD: (255, 140, 200), TAIL: (255, 150, 40),
         FUL: (70, 110, 255), FLL: (70, 210, 255), FUR: (30, 60, 200), FLR: (0, 150, 200),
         HUL: (60, 190, 60), HLL: (190, 240, 90), HUR: (20, 130, 20), HLR: (140, 190, 40)}

def picture(name, P, J, part, px=4):
    """The model from its side, the front and above, every triangle in its part's colour, its joints and bones drawn over it."""
    from PIL import Image, ImageDraw
    T, C = low.loadmesh(f'{LOW}/{name}.msh.gz')
    X, Y, Z = [d / S for d in P.shape]
    nrm = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0])
    nrm /= np.maximum(np.linalg.norm(nrm, axis=1, keepdims=True), 1e-9)
    f = lambda p: (np.array(p, float) + 0.5) / S
    size = (X, Y, Z)
    views = []
    # across the picture (an axis), up it (an axis), and the way the eye looks (an axis and its sign)
    for ax, up, dz, sd in ((2, 1, 0, -1), (2, 1, 0, 1), (0, 1, 2, 1), (0, 2, 1, 1)):
        im = Image.new('RGB', (int(size[ax] * px) + 8, int(size[up] * px) + 8), (40, 40, 48))
        d = ImageDraw.Draw(im)
        at = lambda p: (4 + p[ax] * px, 4 + (size[up] - p[up]) * px)
        facing = nrm[:, dz] * sd
        for t in np.argsort(T.mean(1)[:, dz] * sd):
            if facing[t] <= 0: continue
            d.polygon([at(T[t, k]) for k in range(3)], fill=tuple(int(v * (0.55 + 0.45 * facing[t])) for v in TINTS[int(part[t]) - 1]))
        for k, (a, b) in J.items():
            d.line([at(f(a)), at(f(b))], fill=(0, 0, 0), width=2)
        for k, (a, b) in J.items():
            x, y = at(f(a))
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
    if '--all' in argv: names = sorted(BEASTS)
    if not names:
        print(__doc__)
        return 1
    failed = 0
    rows = []
    for name in names:
        try:
            P, J, meshes = export(name, f'{LOW}/{name}.beast.gz')
            if maps: rows.append(picture(name, P, J, meshes[0][0]))
        except ValueError as e:  # a model that does not stand on four legs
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
