#!/usr/bin/env python3
"""Rigs the low-poly units: writes game/models/lowpoly/NAME.rig.gz beside NAME.msh.gz, NAME_lite.msh.gz and NAME.vox.gz.

A low-poly unit (scripts/meshy-lowpoly.py) is a mesh in one piece standing as it was modelled, something in its hands.
To move like a person it needs bones: this finds them from the shape alone, with no skeleton from the modeller.

  1. The triangles are filled in as voxels three times finer than the voxel copy (voxelise).
  2. Stage one (rig) cuts the solid into legs, torso, head and arms: thin things (a blade, a bow, a cape's hem) are
     opened away, what is left is told apart by where it joins the trunk, and the thin things go back to whichever
     part carries them. Wings, and a pack or a quiver that rises behind the head, are the back's and not the head's.
  3. Stage two (stage2) splits each limb at its joints by how thick it is along its length (an elbow and a knee are
     where an arm and a leg are thinnest between their ends, a wrist is where the hand's thing begins), splits the
     torso at the waist, and places the 16 joints. What a hand holds is measured: a rod (its line from the grip to
     its far end) or a shield (a plate on the forearm, its face). An arm that comes out longer than half the model's
     height has had something thick followed as if it were more arm (a tower shield, an axe as thick as a wrist):
     it is measured again with only what is nearly as thick as the arm itself, and the line says so.
  4. export gives every voxel of the voxel copy and every triangle of both meshes its part, and every corner of every
     triangle a weight: how far it follows the part above its own (1 at the joint, falling away along the surface),
     so the game can bend the skin round a joint instead of opening it (Detail/Sculpted.Rigged.cs).

The file ("RIGC" version 1, gzipped, little endian) is read by game/scripts/Detail/Sculpted.Rigged.cs (ReadRig), which
describes it. Parts: 1 pelvis, 2 chest, 3 head, 4-6 upper arm, forearm and hand on the -x side, 7-9 on the +x side,
10-11 thigh and shin on the -x side, 12-13 on the +x side. A model with wings on its back (the backwings hint: the
Fey's) has two parts more, 14 the wings on the -x side and 15 those on the +x side, each turning about where it grows
from the back: its file is version 2, which has those two joints after the other 16. A model with a rider astride its
neck (the rider hint: the giant rider's orc) is rigged as the mount alone, and the rider is three parts more that go
with the mount's chest: 16 the rider's body and legs, turning about its seat, 17 its head, about its own neck, and 18
its weapon arm with what it holds, about its shoulder. Its file is version 3: the two wing joints (unused) and then
those three, 21 joints in all. A model with a tail (the tail hint: lizardfolk, ratfolk, kobolds, gargoyles, the
dragon) has it as a chain of five parts, 19 to 23 from its root to its tip, each turning on the one before it: its file
is version 4, 27 joints: the wings' and the rider's (unused), then where each piece of the tail starts and its tip.

Usage: scripts/rig-lowpoly.py NAME [NAME ...]     (needs numpy and scipy; a few seconds a model)
       scripts/rig-lowpoly.py --all               every model in game/models/lowpoly without a rig file yet, but those
                                                  the game draws in one piece (Unlimbed, below)
       scripts/rig-lowpoly.py --all --force       every model, again
       scripts/rig-lowpoly.py --map=OUT.png NAME [NAME ...]   also draws each model from four sides in OUT.png
                                                  (needs Pillow), every part in its own colour with its joints

Look at the map of every new rig: the upper arms are green, the forearms yellow, the hands and what they hold orange
(the +x side's darker), the thighs and shins blue, the head pink, the chest grey, the hips white and wings violet. A
rider is salmon, its head dark red and its weapon arm with what it holds teal. A tail is five reds and yellows by turns,
with nothing of a leg or of the cloth beside it. A thing in a hand
should be one colour from end to end; a quiver, a pack, a cloak and what is carried on a shoulder should be the
chest's; each arm's line should run from the shoulder down the arm to the hand. Then see it move: the game's
--lab=bend:NAME puts every joint through its range in the same colours. Each line this prints says what was found
(which hand has the weapon, a rod or a shield in each hand) and what was done about anything odd.

Run it again for a model whenever its mesh or voxel copy is made again: the game refuses a rig that does not fit.
A model that does not stand like a person (a beast, a rider, a machine) is not rigged: leave it out, and list it in
Unlimbed in game/scripts/Detail/Sculpted.Limbs.cs. HINTS below holds what a few models need told about them.
"""
import glob
import gzip
import os
import re
import struct
import sys

import numpy as np
from scipy import ndimage as ndi
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components, dijkstra
from scipy.spatial import cKDTree

LOW = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'game', 'models', 'lowpoly'))

# ---- Reading the model ------------------------------------------------------------------------------------

def load(path):
    d=gzip.open(path,'rb').read()
    assert d[:4]==b'VOXC'
    X,Y,Z,n=struct.unpack('<4i',d[4:20])
    pal=np.frombuffer(d,np.uint8,3*n,20).reshape(n,3)
    cells=np.frombuffer(d,np.uint8,X*Y*Z,20+3*n).reshape(Z,Y,X).transpose(2,1,0)  # [x,y,z]
    return cells,pal

def loadmesh(path):
    d=gzip.open(path,'rb').read()
    assert d[:4]==b'MSHC'
    n=struct.unpack('<i',d[4:8])[0]
    a=np.frombuffer(d,np.dtype([('p','<f4',3),('c','u1',4)]),n*3,8)
    return a['p'].reshape(n,3,3), a['c'].reshape(n,3,4)


# ---- Triangles to fine voxels ----------------------------------------------------------------------------

def voxelise(P, shape, s):
    """P: [n,3,3] triangle corners in coarse voxel units; shape coarse (X,Y,Z); s scale. Parity fill along z."""
    X,Y,Z=[d*s for d in shape]
    T=P*s
    hits=[[] for _ in range(X*Y)]
    for a,b,c in T:
        x0=max(0,int(np.floor(min(a[0],b[0],c[0])-0.5))); x1=min(X-1,int(np.ceil(max(a[0],b[0],c[0])-0.5)))
        y0=max(0,int(np.floor(min(a[1],b[1],c[1])-0.5))); y1=min(Y-1,int(np.ceil(max(a[1],b[1],c[1])-0.5)))
        if x1<x0 or y1<y0: continue
        xs=np.arange(x0,x1+1)+0.5; ys=np.arange(y0,y1+1)+0.5
        gx,gy=np.meshgrid(xs,ys,indexing='ij')
        d=(b[1]-c[1])*(a[0]-c[0])+(c[0]-b[0])*(a[1]-c[1])
        if abs(d)<1e-12: continue
        l1=((b[1]-c[1])*(gx-c[0])+(c[0]-b[0])*(gy-c[1]))/d
        l2=((c[1]-a[1])*(gx-c[0])+(a[0]-c[0])*(gy-c[1]))/d
        l3=1-l1-l2
        # half-open rule to avoid double counting on shared edges
        inside=(l1>=0)&(l2>=0)&(l3>=0)
        # tie-break: treat exact zeros consistently via tiny shift
        zz=l1*a[2]+l2*b[2]+l3*c[2]
        ii=np.argwhere(inside)
        for i,j in ii:
            hits[(x0+i)*Y+(y0+j)].append(zz[i,j])
    out=np.zeros((X,Y,Z),bool)
    odd=0
    for k,h in enumerate(hits):
        if not h: continue
        h=sorted(h)
        # merge near-duplicate crossings (shared edges)
        m=[h[0]]
        for v in h[1:]:
            if v-m[-1]>1e-6: m.append(v)
            else: m.pop() if False else None
        if len(h)%2: odd+=1
        x,y=divmod(k,Y)
        for i in range(0,len(h)-1,2):
            z0=int(np.ceil(h[i]-0.5)); z1=int(np.floor(h[i+1]-0.5))
            if z1>=z0: out[x,y,max(0,z0):min(Z,z1+1)]=True
    return out,odd


# ---- Stage one: legs, torso, head and arms ---------------------------------------------------------------

S = 3
EIGHT = np.ones((3, 3), bool)
ALL26 = np.ones((3, 3, 3), bool)
LEG_L, LEG_R, TORSO, HEAD, ARM_L, ARM_R = 1, 2, 3, 4, 5, 6
# What a few models need told about them. mirror: an arm that is not found (it is under a cloak) is where the other
# one is, mirrored. noarm: that arm carries a load on the shoulder and stays with the body. thick: how thick a thing
# may be and still be taken off as something worn or carried, as a share of the model's height (0.016 without): a
# stocky model whose maul rests its head on the shoulder needs more, or the maul is taken for part of the arm.
# neck, nod, headw: a head carried low and forward of the shoulders (a gnoll's) has no level neck to find. neck is how
# high the cut is at the body's middle (a share of the height), nod how much lower it gets for each step forward (and
# higher for each step back, so the hump of the back stays with the body), headw half the head's width where it is wider
# than the shoulders (a ruff, ears). wings: sheets behind the arms are wings the arms carry (the glider's canvas, the
# skyreaver's hide), not a cloak of the back's, however far behind the back they reach. hat: that share of the model's
# height is a tall hat over the head (the witch's), left out of the height the body's parts are measured by. backwings:
# thin sheets that grow from the back and stand out behind and beside the body are wings of their own (a fairy's), a
# part each side, not the chest's or the head's (see backwings). rider: someone sits astride its neck (the giant
# rider's orc): the rider is taken off first (astride) and the mount under it rigged as a person, the rider three parts
# more on the mount's chest. behind: what stands over the neck farther than that share of its height behind the body's
# middle is carried on the back (the warlord's banner), not the head's. tail: it has a tail, a chain of parts of its own;
# the hint is the way its end sticks out from the hips furthest (x, y, z), None for the usual, straight back (see tail).
# nowrist: its hands hold nothing however big its fists are, and stay on their forearms. strap: a strap across the
# chest that ends on the belt is the chest's, not the hips'.
HINTS = {'sprite': {'backwings': True}, 'wisp': {'backwings': True}, 'thorn_knight': {'backwings': True},
         'fey_worker': {'backwings': True}, 'fey_healer': {'backwings': True}, 'fey_sapper': {'backwings': True}, 'enchanter': {'backwings': True},
         'glider': {'wings': True, 'thick': 0.03}, 'dragon': {'wings': True, 'thick': 0.02, 'tail': None}, 'skyreaver': {'wings': True, 'thick': 0.035}, 'gargoyle': {'wings': True, 'tail': None}, 'gargoyle_stone': {'wings': True, 'tail': None}, 'marshal': {'mirror': True}, 'demolisher': {'noarm': (ARM_R,)}, 'ironshield': {'thick': 0.03},
         'gnoll': {'neck': 0.85, 'nod': 0.8, 'headw': 0.16}, 'werewolf': {'neck': 0.85, 'nod': 0.8, 'headw': 0.16},
         'scale_guard': {'tail': None}, 'blowpiper': {'tail': None}, 'marsh_shaman': {'tail': None}, 'swamp_king': {'tail': None},
         'reptilians_worker': {'tail': None}, 'reptilians_sapper': {'tail': None}, 'kobold_digger': {'tail': None}, 'kobold_spear': {'tail': None},
         'kunoichi': {'tail': None}, 'shinobi': {'tail': None}, 'shuriken_thrower': {'tail': None}, 'shadow_caster': {'tail': None},
         'kage_worker': {'tail': None}, 'kage_sapper': {'tail': None}, 'master_ninja': {'tail': (1, -0.1, -0.3)},
         'witch': {'hat': 0.17}, 'warlord': {'hat': 0.4, 'behind': 0.15}, 'giant_rider': {'rider': True, 'nowrist': True, 'neck': 1.0, 'nod': 1.4, 'headw': 0.11},
         'centaur_archer_man': {'strap': True}, 'centaur_lancer_man': {'strap': True}}

def unlimbed():
    """The models the game draws in one piece (Unlimbed in Sculpted.Limbs.cs): --all leaves them alone."""
    path = os.path.join(LOW, '..', '..', 'scripts', 'Detail', 'Sculpted.Limbs.cs')
    try: text = open(path).read()
    except OSError: return set()
    block = re.search(r'Unlimbed\s*=\s*new\(\)\s*\{(.*?)\};', text, re.S)
    return set(re.findall(r'"([a-z_0-9]+)"', block.group(1))) if block else set()

class Rig: pass

def opened(F, r):
    er = ndi.distance_transform_edt(F) > r
    return ndi.distance_transform_edt(~er) <= r

def frame(F):
    ys = np.where(F.any((0, 2)))[0]
    lo, top = ys[0], ys[-1]
    al = top - lo + 1
    xs, yy, zs = np.nonzero(F)
    band = (yy >= lo + 0.3 * al) & (yy <= lo + 0.6 * al)
    cx = np.median(xs[band])
    mid = max(2 * S, 0.08 * al)
    head = yy[np.abs(xs - cx) <= mid].max()
    h = head - lo + 1
    hb = (yy >= lo + 0.74 * h) & (yy <= lo + 0.88 * h)
    m = hb & (np.abs(xs - cx) <= 0.15 * h)
    if m.any(): cx = np.median(xs[m])
    m = hb & (np.abs(xs - cx) <= 0.1 * h)
    cz = np.median(zs[m]) if m.any() else np.median(zs[band])
    return lo, h, cx, cz

def comp_at(lab, mask):
    """The label in lab overlapping mask most (0 if none)."""
    v = lab[mask]; v = v[v > 0]
    if len(v) == 0: return 0
    return np.bincount(v).argmax()

def centre(m):
    x, z = np.nonzero(m)
    return x.mean(), z.mean()

def astride(F, lo, h, say):
    """One that sits astride another's neck, its legs down over the chest either side of its mount's head (the
    rider hint: the giant rider's orc): what is the rider's of the solid F, as {'all': its voxels, 'head': its head's,
    'arm': its weapon arm's with what the hand holds, 'seat': where it turns on its mount, 'neck': where its head
    turns, 'shoulder': where that arm turns}.

    It is followed down from its top, slice by slice, through its head, its shoulders and its waist; where its thighs
    part, its slice is a horseshoe open to the front, and where its mount's head comes up into the horseshoe's mouth it
    sits. Over that everything is its own. Under it are its legs: what stands out from its mount's bulk (the mount with
    everything thinner than its own trunk taken off), is joined to its thighs, and is neither in the mouth (the
    mount's head) nor behind it (the mount's nape, which it sits on). Its head is over where its slices first swell
    into shoulders. Its weapon arm is the one with the longer thing in its hand: cut off where it first stands clear
    of the trunk beside it, as a person's is, with the shoulder over that, and everything it carries with it."""
    X, Y, Z = F.shape
    ya = int(lo + 0.5 * h)                                   # it is all in the upper half
    top = F[:, ya:, :]
    xs, zs = np.arange(X)[:, None], np.arange(Z)[None, :]
    r0 = max(2, int(round(0.016 * h)))
    Bo = opened(top, r0) & top
    # followed down from its top to where its mount's head comes up between its thighs
    yt = int(np.where(Bo.any((0, 2)))[0][-1])
    prev = Bo[:, yt, :]
    cxr = np.nonzero(prev.any(1))[0].mean()
    track, front, seat = {yt: prev}, {}, None
    for y in range(yt - 1, 0, -1):
        sl, sn = ndi.label(Bo[:, y, :], structure=EIGHT)
        ids = np.unique(sl[ndi.binary_dilation(prev, EIGHT)]); ids = ids[ids > 0]
        if not len(ids): break
        m = np.isin(sl, ids)
        zm = np.nonzero(m[int(cxr - 0.03 * h):int(cxr + 0.03 * h) + 1, :].any(0))[0]
        front[y] = int(zm[-1]) if len(zm) else -1
        if y + 1 in front and yt - y > 0.08 * h and front[y] - front[y + 1] > 0.04 * h:
            seat = y
            break
        track[y] = m; prev = m
    if seat is None: raise ValueError('no rider found astride its neck')
    shoe, zb = track[seat + 1], front[seat + 1]
    al, an = ndi.label(shoe & (zs > zb), structure=EIGHT)
    thighs = {}
    for i in range(1, an + 1):
        m = al == i
        if m.sum() < (0.02 * h) ** 2: continue
        k = 0 if centre(m)[0] < cxr else 1
        if k not in thighs or m.sum() > thighs[k].sum(): thighs[k] = m
    if len(thighs) < 2: raise ValueError('a rider with no thighs either side of its mount\'s head')
    inner = int(np.nonzero(thighs[0].any(1))[0][-1]), int(np.nonzero(thighs[1].any(1))[0][0])
    # its legs: what stands out from the mount's bulk under the seat, beside the mouth and before its own back
    skin = max(2, int(round(0.009 * h)))
    off = ndi.distance_transform_edt(~(opened(top, int(round(0.06 * h))) & top))
    allowed = np.zeros(top.shape, bool)
    allowed[:inner[0] + 1, :seat + 1, max(0, zb - int(0.02 * h)):] = True
    allowed[inner[1]:, :seat + 1, max(0, zb - int(0.02 * h)):] = True
    lab, n = ndi.label(top & (off > skin) & allowed, structure=ALL26)
    seeds = np.zeros(top.shape, bool)
    seeds[:, seat, :] = ndi.binary_dilation(top[:, seat + 1, :] & allowed[:, seat, :], EIGHT, iterations=2)
    ids = np.unique(lab[seeds]); ids = ids[ids > 0]
    legs = (ndi.distance_transform_edt(~np.isin(lab, ids)) <= skin + 0.5) & (off > 1.5) & top
    legs[:, seat + 1:, :] = False
    A = top.copy(); A[:, :seat + 1, :] = False
    A |= legs
    # its head: over the last slice before its shoulders (where its slices, going down, at once double)
    ys = sorted(track, reverse=True)
    area = ndi.median_filter(np.array([float(track[y].sum()) for y in ys]), size=5, mode='nearest')
    tall = yt - seat
    step = max(2, int(0.03 * tall))
    k = next((i for i in range(int(0.05 * tall), min(len(ys), int(0.45 * tall)) - step) if area[i + step] >= 2 * area[i]), None)
    if k is None: k = int(0.2 * tall)
    yn = ys[k]
    up = A.copy(); up[:, :yn, :] = False
    lab, n = ndi.label(up, structure=ALL26)
    ids = np.unique(lab[:, yn, :][ndi.binary_dilation(track[yn], EIGHT)]); ids = ids[ids > 0]
    head = np.isin(lab, ids)
    # its arms: each side's piece of its thick body that hangs from the shoulder clear of the trunk and goes on down
    body = Bo & A
    arms = {}
    for side in (-1, 1):
        trunk = track[yn]
        for y in range(yn - 1, seat + int(0.25 * tall), -1):
            sl, sn = ndi.label(body[:, y, :], structure=EIGHT)
            under = ndi.binary_dilation(trunk, EIGHT, iterations=2)
            mid = comp_at(sl, under)
            if mid == 0: break
            trunk = sl == mid
            mx = np.nonzero(trunk.any(1))[0]
            edge = mx[-1] if side > 0 else mx[0]
            best = None
            for i in range(1, sn + 1):
                m = sl == i
                if i == mid or m.sum() < (0.012 * h) ** 2 or not (m & under).any(): continue
                px = np.nonzero(m.any(1))[0]
                gap = (px[0] - edge) if side > 0 else (edge - px[-1])
                if gap < 0 or gap > 0.12 * tall: continue
                if best is None or m.sum() > best[0].sum(): best = (m, gap)
            if best is None: continue
            # it goes on down for a while, clear of the trunk
            m, t2, ok = best[0], trunk, 0
            for yy in range(y - 1, y - int(0.14 * tall) - 1, -1):
                s2, n2 = ndi.label(body[:, yy, :], structure=EIGHT)
                j, jt = comp_at(s2, ndi.binary_dilation(m, EIGHT)), comp_at(s2, ndi.binary_dilation(t2, EIGHT))
                if j == 0 or j == jt: break
                m, t2, ok = s2 == j, s2 == jt, ok + 1
            if ok < int(0.1 * tall): continue
            arms[side] = dict(y=y, cut=edge + side * (0.5 + best[1] / 2), mask=best[0], trunk=trunk)
            break
    # labels: 1 its body, 2 its head, 3 and 4 its arms; then each thing it wears or carries whole, with what holds it
    Lr = np.zeros(top.shape, np.int8)
    lab, n = ndi.label(body, structure=ALL26)                 # its own thick body: not a thick thing it holds
    own = np.zeros(n + 1, bool)
    for y, m in track.items(): own[np.unique(lab[:, y, :][m])] = True
    own[0] = False
    Lr[own[lab]] = 1
    for side, a in arms.items():
        k = 3 if side < 0 else 4
        for y in range(a['y'], yn + 1):                       # the shoulder: beyond the cut, up to the neck
            Lr[:, y, :][body[:, y, :] & ((xs - a['cut']) * side > 0)] = k
        prev, trunk = a['mask'], a['trunk']
        for y in range(a['y'], seat, -1):                     # the arm, down from where it stands clear
            sl, sn = ndi.label(body[:, y, :], structure=EIGHT)
            jt = comp_at(sl, ndi.binary_dilation(trunk, EIGHT))
            ids = [i for i in np.unique(sl[ndi.binary_dilation(prev, EIGHT)]) if i > 0 and i != jt]
            if not ids: break
            prev = np.isin(sl, ids)
            if jt: trunk = sl == jt
            Lr[:, y, :][prev] = k
    Lr[head] = 2
    # what is left is thin. Skin goes with the thick part it lies on; each thing that stands off from the body (a
    # spike, what a hand holds) goes whole with what carries it
    bx = bbox(A)
    Lc, Ac = Lr[bx], A[bx]
    d, idx = ndi.distance_transform_edt(Lc == 0, return_indices=True)
    near = Ac & (Lc == 0) & (d <= 1.2 * r0)
    Lc[near] = Lc[idx[0][near], idx[1][near], idx[2][near]]
    lab, n = ndi.label(Ac & (Lc == 0), structure=ALL26)
    big = 0.0004 * tall ** 3
    for i, box in enumerate(ndi.find_objects(lab), 1):
        if box is None: continue
        b2 = tuple(slice(max(0, s_.start - 1), s_.stop + 1) for s_ in box)
        me = lab[b2] == i
        cnt = np.bincount(Lc[b2][ndi.binary_dilation(me, ALL26) & ~me], minlength=5).astype(float); cnt[0] = 0
        if cnt.sum() == 0: k = 1
        else:
            k = int(cnt.argmax())
            # what a hand holds is the hand's, wherever else it rests
            held = max((3, 4), key=lambda a: cnt[a])
            if cnt[held] > 0 and me.sum() >= big: k = held
        Lc[b2][me] = k
    # its weapon arm: the one that carries more
    vol = {side: int((Lr == (3 if side < 0 else 4)).sum()) for side in arms}
    side = max(vol, key=vol.get) if vol else 0
    karm = 3 if side < 0 else 4
    arm = Lr == karm if side else np.zeros(top.shape, bool)
    out = {}
    def whole(m):
        w = np.zeros(F.shape, bool); w[:, ya:, :] = m
        return w
    out['all'], out['head'], out['arm'] = whole(A), whole(Lr == 2), whole(arm)
    at = lambda x, y, z: (float(x), float(y + ya), float(z))
    # it turns on its mount about the middle of its waist, down at the seat
    waist = min((y for y in track if seat + 0.2 * tall <= y <= seat + 0.6 * tall), key=lambda y: track[y].sum(), default=seat + 1)
    wm = track[waist] & (Lr[:, waist, :] == 1)
    wx, wz = centre(wm if wm.any() else track[waist])
    out['seat'] = at(wx, seat + 1, wz)
    nx, nz = centre(track[yn])
    out['neck'] = at(nx, yn, nz)
    if side:
        # the arm turns about where it leaves the trunk: its voxels nearest the body
        q = np.stack(np.nonzero(arm & Bo), 1)
        d = ndi.distance_transform_edt(Lr != 1)[q[:, 0], q[:, 1], q[:, 2]]
        root = q[d <= d.min() + 0.02 * h].mean(0)
        out['shoulder'] = at(*root)
    say('rider: sits at %.2f, neck %.2f, legs %d, head %d, %s' % (
        (seat + ya - lo) / h, (yn + ya - lo) / h, legs.sum(), (Lr == 2).sum(),
        ('weapon arm %s %d' % ('-x' if side < 0 else '+x', arm.sum())) if side else 'no arm found'))
    return out

def rig(name, hints=None, debug=False):
    hints = hints if hints is not None else HINTS.get(name, {})
    P, C = loadmesh(f'{LOW}/{name}.msh.gz')
    cells, pal = load(f'{LOW}/{name}.vox.gz')
    F, odd = voxelise(P, cells.shape, S)
    R = Rig(); R.name = name; R.P = P; R.cells = cells; R.pal = pal
    R.rider, R.rnotes = None, []
    if hints.get('rider'):
        # one astride its neck is taken off first: what is left stands like a person
        lo0, h0, _, _ = frame(F)
        R.rider = astride(F, lo0, h0, R.rnotes.append)
        F = F & ~R.rider['all']
    R.F = F
    X, Y, Z = F.shape
    lo, h, cx, cz = frame(F)
    if 'hat' in hints: h = int(round(h * (1 - hints['hat'])))
    if 'behind' in hints:                                    # its middle by its own shoulders, not by what stands over them
        m = np.nonzero(F[int(cx - 0.1 * h):int(cx + 0.1 * h) + 1, int(lo + 0.74 * h):int(lo + 0.88 * h) + 1, :])[2]
        cz = np.median(m)
    R.lo, R.h, R.cx, R.cz = lo, h, cx, cz
    r = max(2, int(round(hints.get('thick', 0.016) * h)))
    T = opened(F, r)
    lab3, n3 = ndi.label(T, structure=ALL26)
    sizes = np.bincount(lab3.ravel()); sizes[0] = 0
    MB = lab3 == sizes.argmax()
    R.MB = MB
    MB2 = opened(F, max(3, int(round(0.03 * h)))) & MB
    L = np.zeros(F.shape, np.int8)
    fy = lambda f: int(round(lo + f * h))
    xs = np.arange(X)[:, None]; zs = np.arange(Z)[None, :]
    slices = {}
    def sl_of(y):
        if y not in slices: slices[y] = ndi.label(MB[:, y, :], structure=EIGHT)
        return slices[y]

    # --- Legs, from the feet up: the two blobs of the thick body that stand on the ground, until they join.
    slab = MB[:, lo:fy(0.06) + 1, :].any(1)
    fl, fn = ndi.label(slab, structure=EIGHT)
    feet = {}
    if fn:
        areas = ndi.sum(slab, fl, range(1, fn + 1)); cents = ndi.center_of_mass(slab, fl, range(1, fn + 1))
        for side, key in ((-1, LEG_L), (1, LEG_R)):
            best = None
            for i in range(fn):
                if (cents[i][0] - cx) * side <= 0.01 * h or areas[i] < (0.04 * h) ** 2: continue
                if abs(cents[i][0] - cx) > 0.3 * h: continue
                if best is None or areas[i] > areas[best]: best = i
            if best is not None: feet[key] = fl == best + 1
    crotch = None
    tracks = {LEG_L: {}, LEG_R: {}}
    cents = {LEG_L: {}, LEG_R: {}}
    if len(feet) == 2:
        prev = dict(feet); radii = {LEG_L: [], LEG_R: []}
        for y in range(lo, fy(0.52)):
            sl, sn = sl_of(y)
            ids = {k: comp_at(sl, ndi.binary_dilation(prev[k], EIGHT)) for k in prev}
            if 0 in ids.values():
                if y <= fy(0.06): continue
                break
            ms = {}
            for k in prev:
                m = sl == ids[k]
                # a leg is a round thing: no wider than half again its shin, about where it was below
                if y > fy(0.2) and len(radii[k]) > 4:
                    lim = 1.3 * np.median(radii[k]) + 1
                    px, pz = cents[k][max(cents[k])]
                    m = m & ((xs - px) ** 2 + (zs - pz) ** 2 <= lim ** 2)
                    if not m.any(): break
                ms[k] = m
            if len(ms) < 2: break
            cl, cr = centre(ms[LEG_L]), centre(ms[LEG_R])
            if ids[LEG_L] == ids[LEG_R]:
                # joined when what lies between their middles is solid
                n = 24
                px = np.linspace(cl[0], cr[0], n).round().astype(int); pz = np.linspace(cl[1], cr[1], n).round().astype(int)
                if MB[px, y, pz].mean() >= 0.92:
                    crotch = y; break
                # still apart: each keeps its own side of the piece they share
                half = (cl[0] + cr[0]) / 2
                ms[LEG_L] = ms[LEG_L] & (xs < half); ms[LEG_R] = ms[LEG_R] & (xs >= half)
                if not ms[LEG_L].any() or not ms[LEG_R].any(): crotch = y; break
            for k in prev:
                tracks[k][y] = ms[k]; prev[k] = ms[k]; cents[k][y] = centre(ms[k])
                if fy(0.08) <= y <= fy(0.2): radii[k].append(np.sqrt(ms[k].sum() / np.pi))
        if crotch is None and tracks[LEG_L]: crotch = max(tracks[LEG_L]) + 1
    if 'crotch' in hints: crotch = fy(hints['crotch'])
    legs = crotch is not None and crotch - lo > 0.04 * h and not hints.get('nolegs')
    R.crotch = crotch if legs else None; R.tracks = tracks; R.legcent = cents
    R.legs = legs
    if legs:
        for k in tracks:
            for y, m in tracks[k].items():
                if y < crotch: L[:, y, :][m] = k

    # --- The trunk: the blob over the hips in each slice, followed up to the head (and down a robe).
    def chain(body):
        """The trunk in each slice of body: the blob over the hips, followed up to the head (and down a robe)."""
        cache = {}
        def sb(y):
            if y not in cache: cache[y] = ndi.label(body[:, y, :], structure=EIGHT)
            return cache[y]
        out = {}
        if legs:
            ys0 = crotch
            a = cents[LEG_L][max(cents[LEG_L])]; b = cents[LEG_R][max(cents[LEG_R])]
            mx, mz = int(round((a[0] + b[0]) / 2)), int(round((a[1] + b[1]) / 2))
        else:
            ys0 = fy(0.3)
            mx, mz = int(cx), int(cz)
        sl, sn = sb(ys0)
        while sn == 0 and ys0 < Y - 1:
            ys0 += 1; sl, sn = sb(ys0)
        px, pz = np.nonzero(sl > 0)
        i = np.argmin((px - mx) ** 2 + (pz - mz) ** 2)
        out[ys0] = sl == sl[px[i], pz[i]]
        def follow(rng):
            prev = out[ys0]
            for y in rng:
                sl, sn = sb(y)
                if sn == 0: break
                v = sl[ndi.binary_dilation(prev, EIGHT)]; v = v[v > 0]
                if len(v) == 0: break
                cands = list(np.unique(v))
                cm = ndi.center_of_mass(sl > 0, sl, cands); ar = ndi.sum(sl > 0, sl, cands)
                big = max(ar)
                best = min(range(len(cands)), key=lambda j: (abs(cm[j][0] - cx) + abs(cm[j][1] - cz)) if ar[j] >= 0.3 * big else 1e9)
                out[y] = sl == cands[best]
                prev = out[y]
        follow(range(ys0 + 1, Y))
        if not legs: follow(range(ys0 - 1, lo - 1, -1))
        return out
    main = chain(MB)
    main2 = chain(MB2)
    R.main = main; R.main2 = main2
    y0 = max(main)
    # --- Armpits: on each side, the highest slice where a piece of the thick body stands apart from the trunk,
    # beside it, and goes on down.
    arm = {}
    def find_arm(side, key, body, least=0.05):
        cache = {}
        def sl_b(y):
            if y not in cache: cache[y] = ndi.label(body[:, y, :], structure=EIGHT)
            return cache[y]
        # an armpit is well over where the legs join: what stands apart down there is the top of a thigh
        floor = max(fy(0.36), crotch + int(0.08 * h)) if legs else fy(0.36)
        for y in range(fy(hints.get('armtop', 0.76)), floor, -1):
            if y not in main: continue
            sl, sn = sl_b(y)
            mid = comp_at(sl, main[y])
            if mid == 0: continue
            mm = sl == mid
            mx = np.nonzero(mm.any(1))[0]
            mz = np.nonzero(mm.any(0))[0]
            edge = mx[-1] if side > 0 else mx[0]
            found = None
            above = ndi.binary_dilation(main[y + 1], EIGHT, iterations=2) if y + 1 in main else None
            for i in range(1, sn + 1):
                if i == mid: continue
                m = sl == i
                a = m.sum()
                if a < (least * h) ** 2: continue
                if above is None or not (m & above).any(): continue
                px = np.nonzero(m.any(1))[0]; pz = np.nonzero(m.any(0))[0]
                c = centre(m)
                # beside the trunk, not behind it, and compact (a cape is wide)
                if (c[0] - cx) * side <= 0.6 * abs(edge - cx): continue
                if c[1] < mz[0] - 0.02 * h: continue
                if px[-1] - px[0] > 0.3 * h: continue
                inner = px[0] if side > 0 else px[-1]
                if found is None or a > found[4]: found = (m, inner, edge, pz[0], a)
            if found is None: continue
            # does it go on down for a while?
            m = found[0]; ok = 0
            for yy in range(y - 1, y - int(0.08 * h) - 1, -1):
                s2, n2 = sl_b(yy)
                j = comp_at(s2, m)
                if j == 0: break
                m2 = s2 == j
                if yy in main and j == comp_at(s2, main[yy]): break
                ok += 1; m = m2
            if ok < int(0.06 * h): continue
            gap = max(0.0, (found[1] - found[2]) * side)
            arm[key] = dict(y=y, cut=found[2] + side * (0.5 + gap / 2), back=found[3], mask=found[0], body=body)
            return True
        return False
    for side, key in ((-1, ARM_L), (1, ARM_R)):
        if key in hints.get('noarm', ()): continue
        # the slender (a fey's arm is a twig) are looked for last, so nothing thin is taken for an arm before a real one
        if not find_arm(side, key, MB2) and not find_arm(side, key, MB): find_arm(side, key, MB, 0.036)
    R.found = sorted(arm)
    if hints.get('mirror'):
        for key, other in ((ARM_L, ARM_R), (ARM_R, ARM_L)):
            if key not in arm and other in arm:
                o = arm[other]
                arm[key] = dict(y=o['y'], cut=2 * cx - o['cut'], back=o['back'], mask=None, mirror=True, body=MB)
    # both shoulders are cut as far out as the nearer one
    if len(arm) == 2:
        w = min(abs(arm[k]['cut'] - cx) for k in arm)
        w = max(w, 0.6 * max(abs(arm[k]['cut'] - cx) for k in arm))
        for k in arm: arm[k]['cut'] = cx + (-1 if k == ARM_L else 1) * w
    R.arm = arm
    # --- Neck: over the armpits, where the middle of the trunk has thinned to about half the chest's depth.
    ya = max([a['y'] for a in arm.values()] or [fy(0.6)])
    x0, x1 = int(cx - 0.1 * h), int(cx + 0.1 * h) + 1
    mida = {y: int(m[max(0, x0):x1, :].sum()) for y, m in main.items()}
    chest = np.median([mida[y] for y in range(ya - int(0.02 * h), ya + int(0.08 * h)) if y in mida] or [0])
    ny = None
    for y in range(ya + int(0.06 * h), min(ya + int(0.26 * h), y0 - int(0.05 * h))):
        if y in mida and mida[y] <= 0.55 * chest: ny = y; break
    R.neckfound = ny is not None
    if ny is None: ny = min(ya + int(0.16 * h), y0 - int(0.08 * h))
    if 'neck' in hints: ny = fy(hints['neck'])
    R.neck = ny
    # --- Seeds on the thick body.
    ytop = ny + int(0.05 * h)
    armlow = max([a['y'] for a in arm.values()] or [0])
    for key, a in arm.items():
        side = -1 if key == ARM_L else 1
        for y in range(a['y'], min(ytop, y0) + 1):
            if y not in main: continue
            m = main[y] & ((xs - a['cut']) * side > 0) & (zs >= a['back'] - 2) & (L[:, y, :] == 0)
            L[:, y, :][m] = key
        # the arm's own thick core, followed down from the armpit while it stays clear of the trunk's
        prev = a['mask']
        for y in range(a['y'], lo - 1, -1):
            if prev is None: break
            sl, sn = ndi.label(a['body'][:, y, :], structure=EIGHT)
            ids = np.unique(sl[ndi.binary_dilation(prev, EIGHT)]); ids = ids[ids > 0]
            trunk = comp_at(sl, main2[y]) if (a['body'] is MB2 and y in main2) else (comp_at(sl, main[y]) if y in main else 0)
            ids = [i for i in ids if i != trunk]
            if not ids: break
            m = np.isin(sl, ids)
            if legs and y < crotch: m &= (L[:, y, :] == 0)
            if not m.any(): break
            L[:, y, :][m & (L[:, y, :] == 0)] = key
            prev = m
    wc = 1.1 * max([abs(a['cut'] - cx) for a in arm.values()] or [0.14 * h])
    if 'headw' in hints: wc = hints['headw'] * h
    R.headw = wc
    # a head carried low and forward of the shoulders (a gnoll's) is cut off on a slope: `nod` lower for each step
    # forward of the body's middle, and as much higher behind it, so the hump of the back stays with the body
    nod = hints.get('nod', 0)
    for y, m in main.items():
        if y < armlow and y in main2: m = main2[y]
        free = m & (L[:, y, :] == 0)
        if nod:
            up = y > ny - nod * (zs - cz)
            inside = np.abs(xs - cx) <= wc
            L[:, y, :][free & up & inside] = HEAD
            L[:, y, :][free & (~up | (~inside & (y <= ny)))] = TORSO
            continue
        if y > ny: free &= np.abs(xs - cx) <= wc
        L[:, y, :][free] = HEAD if y > ny else TORSO
    # an arm held up climbs from its shoulder through what stands on it beyond the cut
    for key, a in arm.items():
        side = -1 if key == ARM_L else 1
        for y in range(a['y'] + 1, Y):
            sl = L[:, y, :]
            todo = MB[:, y, :] & (sl == 0) & ((xs - a['cut']) * side > 0)
            if not todo.any(): continue
            seed = todo & (L[:, y - 1, :] == key)
            if not seed.any(): continue
            cl, cn = ndi.label(todo, structure=EIGHT)
            ids = np.unique(cl[seed])
            up = np.isin(cl, ids[ids > 0])
            # what stands behind the shoulder is on the back (a quiver, a pack), not an arm held up
            if np.nonzero(up)[1].mean() < a['back']: break
            sl[up] = key
    # --- Labels run down the thick body, then up, slice by slice: from above (or below), then to what touches.
    rear2 = np.full(Y, np.nan)
    for y, m in main2.items(): rear2[y] = np.nonzero(m.any(0))[0][0]
    okr = ~np.isnan(rear2)
    rear2 = np.interp(np.arange(Y), np.nonzero(okr)[0], rear2[okr])
    def spread(y, dy):
        sl = L[:, y, :]
        body = MB[:, y, :]
        todo = body & (sl == 0)
        if not todo.any(): return
        if y <= ny and arm:
            # what hangs behind the trunk and the arms (a thick cloak, a pack) is the trunk's
            lim = rear2[y]
            am = (sl == ARM_L) | (sl == ARM_R)
            if am.any(): lim = min(lim, np.nonzero(am.any(0))[0][0])
            beh = todo & (zs < lim - 1)
            sl[beh] = TORSO
            todo &= ~beh
            if not todo.any(): return
        if 0 <= y + dy < Y:
            nb = L[:, y + dy, :]
            take = todo & (nb > 0)
            if legs and y >= crotch: take &= (nb != LEG_L) & (nb != LEG_R)
            sl[take] = nb[take]
            todo &= ~take
        if not todo.any() or not (sl > 0).any(): return
        cl, cn = sl_of(y)
        src = sl > 0
        if legs and y >= crotch: src &= (sl != LEG_L) & (sl != LEG_R)
        if not src.any(): return
        d, (ix, iz) = ndi.distance_transform_edt(~src, return_indices=True)
        tx, tz = np.nonzero(todo)
        nx_, nz_ = ix[tx, tz], iz[tx, tz]
        same = cl[nx_, nz_] == cl[tx, tz]
        sl[tx[same], tz[same]] = sl[nx_[same], nz_[same]]
    for _ in range(2):
        for y in range(Y - 2, -1, -1): spread(y, 1)
        for y in range(1, Y): spread(y, -1)
    # an arm that was not found beside the trunk (its side's is only guessed from the other's) does not hang there:
    # it is held up or out, and what is under its shoulder is the trunk's (a cloak's side)
    for key, a in arm.items():
        if a.get('mirror'):
            low = L[:, :max(0, a['y'] - int(0.02 * h)), :]
            low[low == key] = TORSO
    # --- What rises behind the head from the back (the top of a pack, a quiver) is not the head: where the head's thick
    # part comes apart when a little is taken off it all round, a piece behind and below the head goes to the trunk.
    R.notes = []
    H = L == HEAD
    if H.any():
        hb = bbox(H); Hb = H[hb]; ho = np.array([s_.start for s_ in hb])
        for re_ in (0.02, 0.03):
            lab, n = ndi.label(ndi.distance_transform_edt(Hb) > re_ * h, structure=ALL26)
            if n < 2: continue
            idx = ndi.distance_transform_edt(lab == 0, return_indices=True)[1]
            near = lab[idx[0], idx[1], idx[2]] * Hb
            qs = [np.stack(np.nonzero(near == i), 1) for i in range(1, n + 1)]
            top = max(range(n), key=lambda i: (qs[i][:, 1].max(), len(qs[i])))
            took = 0
            for i, q in enumerate(qs):
                if i == top or len(q) < 0.0002 * h ** 3: continue
                if (q[:, 2].mean() < qs[top][:, 2].mean() - 0.08 * h and q[:, 1].max() < qs[top][:, 1].max() - 0.03 * h
                        and q[:, 1].min() + ho[1] <= ny + 0.02 * h):
                    L[hb][near == i + 1] = TORSO; took += len(q)
            if took:
                R.notes.append(f'head: {took} behind it left to the body')
                break
    R.Lthick = L.copy()
    # a banner on the back is the trunk's however high over the head it stands
    if 'behind' in hints:
        m = F & (np.arange(Y)[None, :, None] > ny) & (zs[:, None, :] < cz - hints['behind'] * h)
        L[m] = TORSO
        R.notes.append(f'back: {int(m.sum())} over the neck and behind it left to the body')
    # the head's middle and how far it reaches, for telling what is the head's from what only stands by it
    hx, hy, hz = np.nonzero(L == HEAD)
    headc = np.array([hx.mean(), hy.mean(), hz.mean()]) if len(hx) else None
    headr = max(np.ptp(hx), np.ptp(hy), np.ptp(hz)) / 2 if len(hx) else 0.0
    # --- Everything else is something worn or carried: each piece whole, to what it hangs from or touches most.
    O = F & (L == 0)
    rear = np.full(Y, np.nan)
    for y in range(Y):
        m = (L[:, y, :] > 0) & (L[:, y, :] != ARM_L) & (L[:, y, :] != ARM_R)
        if m.any(): rear[y] = np.nonzero(m.any(0))[0][0]
    ok = ~np.isnan(rear)
    rear = np.interp(np.arange(Y), np.nonzero(ok)[0], rear[ok])
    behind = O & (np.arange(Z)[None, None, :] < rear[None, :, None])
    obj = np.zeros(F.shape, np.int32); n_obj = 0
    for part in (behind, O & ~behind):
        l, n = ndi.label(part, structure=ALL26)
        obj[part] = l[part] + n_obj; n_obj += n
    boxes = ndi.find_objects(obj)
    vol = np.bincount(obj.ravel(), minlength=n_obj + 1)
    isback = np.zeros(n_obj + 1, bool); isback[np.unique(obj[behind])] = True
    pending = [i for i in range(1, n_obj + 1) if boxes[i - 1] is not None]
    R.objects = []
    big = 0.0004 * h ** 3
    for rnd in range(12):
        left = []; assign = {}
        for i in pending:
            bx = tuple(slice(max(0, s.start - 1), s.stop + 1) for s in boxes[i - 1])
            me = obj[bx] == i
            ring = ndi.binary_dilation(me, ALL26) & ~me
            lb = L[bx]
            cnt = np.bincount(lb[ring], minlength=7).astype(float); cnt[0] = 0
            if cnt.sum() == 0: left.append(i); continue
            # what its top hangs from
            ys_ = np.nonzero(me.any((0, 2)))[0]
            cut = ys_[-1] - max(2, int(0.15 * (ys_[-1] - ys_[0] + 1)))
            topring = ring.copy(); topring[:, :max(0, cut), :] = False
            top = np.bincount(lb[topring], minlength=7).astype(float); top[0] = 0
            ybot = bx[1].start + ys_[0]
            arm_wing = hints.get('wings') and cnt[ARM_L] + cnt[ARM_R] > 0
            # a wing's piece behind the back waits a round for the piece in front of it to be the arm's
            if hints.get('wings') and isback[i] and not arm_wing and rnd == 0: left.append(i); continue
            if isback[i] and vol[i] >= big and not arm_wing: k = TORSO; why = 'behind'
            else:
                w = cnt.copy(); w[ARM_L] *= 2; w[ARM_R] *= 2
                if top.sum() >= 3:
                    k = int(top.argmax()); why = 'hangs'
                    # a little thing on the body's skin goes with the skin it is on
                    if vol[i] < big / 8: k = int(w.argmax()); why = 'small'
                else: k = int(w.argmax()); why = 'touch'
                if k == HEAD and vol[i] >= big / 8:
                    ymid = bx[1].start + (ys_[0] + ys_[-1]) / 2
                    if ymid < ny - 0.03 * h:
                        w2 = w.copy(); w2[HEAD] = 0
                        k = TORSO; why += '+lowhead'
                    elif headc is not None:
                        # most of a thing of the head's is by the head: a wing that brushes it is the back's
                        q = np.stack(np.nonzero(me), 1) + np.array([s_.start for s_ in bx])
                        if np.mean(np.linalg.norm(q - headc, axis=1) <= 1.5 * headr) < 0.5: k = TORSO; why += '+farhead'
                if arm_wing:
                    k = ARM_L if cnt[ARM_L] >= cnt[ARM_R] else ARM_R; why = 'wing'
                elif k in (ARM_L, ARM_R) and isback[i]:
                    w2 = cnt.copy(); w2[ARM_L] = w2[ARM_R] = 0
                    k = int(w2.argmax()) if w2.sum() > 0 else TORSO; why += '+behind'
                if k in (ARM_L, ARM_R) and not arm_wing:
                    other = ARM_R if k == ARM_L else ARM_L
                    if cnt[other] >= 0.2 * cnt[k] and cnt[TORSO] + cnt[HEAD] > 0: k = TORSO; why += '+botharms'
                    elif cnt[TORSO] >= (3.0 if why == 'hangs' else 1.5) * cnt[k]: k = TORSO; why += '+torso'
                if k in (LEG_L, LEG_R):
                    if cnt[LEG_L] > 0 and cnt[LEG_R] > 0: k = TORSO; why += '+bothlegs'
                    elif cnt[TORSO] * 3 >= cnt[k]: k = TORSO; why += '+torso'
                    elif legs and ybot >= crotch: k = TORSO; why += '+high'
            assign[i] = (k, cnt, top, why)
        if not assign: break
        lut = np.zeros(n_obj + 1, np.int8)
        for i, (k, cnt, top, why) in assign.items():
            lut[i] = k; R.objects.append((i, int(vol[i]), k, cnt, top, why, bool(isback[i])))
        m = lut[obj] > 0
        L[m] = lut[obj][m]
        pending = left
        if not pending: break
    if pending:
        # what touches nothing is hung on something too thin to show (a lantern on the crook of a staff): it goes with
        # what is nearest it, if that is near, and with the body if not
        gap, idx = ndi.distance_transform_edt(L == 0, return_indices=True)
        for i in pending:
            me = obj == i
            k = TORSO
            if vol[i] >= big / 8:
                d = gap[me]
                at = np.argmin(d)
                if d[at] <= 0.04 * h:
                    k = int(L[tuple(ix[me][at] for ix in idx)])
                    if k != TORSO: R.notes.append(f'{int(vol[i])} hanging free goes with the {("leg", "leg", "body", "head", "L arm", "R arm")[k - 1]}')
            L[me] = k
    if nod or hints.get('hat'):
        # what stands on that head (ears, a mane, a hat and the hood under it) goes with it, cut on the same slope
        up = np.arange(Y)[None, :, None] > ny - nod * (np.arange(Z)[None, None, :] - cz)
        worn = (L == TORSO) & up & (np.abs(np.arange(X)[:, None, None] - cx) <= wc)
        if 'behind' in hints: worn[:, :, :max(0, int(np.ceil(cz - hints['behind'] * h)))] = False
        L[worn] = HEAD
        if worn.any(): R.notes.append('head: %d of what stands on it with it' % worn.sum())
    R.obj = obj
    R.L = L
    return R, L


# ---- Stage two: joints, and what the hands hold ----------------------------------------------------------

# final parts
PELVIS, CHEST, HEADP, UARM_L, FARM_L, HAND_L, UARM_R, FARM_R, HAND_R, THIGH_L, SHIN_L, THIGH_R, SHIN_R = range(1, 14)
NAMES = ['-', 'pelvis', 'chest', 'head', 'uarmL', 'farmL', 'handL', 'uarmR', 'farmR', 'handR', 'thighL', 'shinL', 'thighR', 'shinR', 'wingL', 'wingR',
         'rider', 'riderHead', 'riderArm', 'tail1', 'tail2', 'tail3', 'tail4', 'tail5']
# wings on the back (the backwings hint), each side's a part of the chest's
WING_L, WING_R = 14, 15
# one astride its neck (the rider hint): its body with its legs, its head and its weapon arm with what that holds
RIDER, RIDER_HEAD, RIDER_ARM = 16, 17, 18
# a tail (the tail hint), from its root to its tip
TAIL = (19, 20, 21, 22, 23)
PARTS = 24
SIX = ndi.generate_binary_structure(3, 1)
DEBUG = False

def geodesic(mask, seeds):
    """Steps from seeds through mask (alternating 6 and 26 neighbours, near enough to distance); -1 outside or unreached."""
    d = np.full(mask.shape, -1, np.int32)
    front = seeds & mask
    d[front] = 0
    seen = front.copy()
    k = 0
    while front.any():
        k += 1
        grown = ndi.binary_dilation(front, SIX if k % 2 else ALL26) & mask & ~seen
        # joined on at a corner only: on with the next step
        if k % 2 and not grown.any(): grown = ndi.binary_dilation(front, ALL26) & mask & ~seen
        front = grown
        d[front] = k
        seen |= front
    return d

def bbox(m, pad=2):
    idx = np.nonzero(m)
    return tuple(slice(max(0, i.min() - pad), i.max() + pad + 1) for i in idx)

def plate_fill(q, ev, evec):
    """How much of its outline (an ellipse two deviations across) a flat thing fills."""
    c = q.mean(0)
    u = np.round((q - c) @ evec[:, 2]).astype(int); v = np.round((q - c) @ evec[:, 1]).astype(int)
    cells = len(set(zip(u.tolist(), v.tolist())))
    return cells / max(1.0, np.pi * 4 * np.sqrt(ev[2] * ev[1]))

def plate_disc(q, evec):
    """The radius of the biggest disc that fits in a flat thing's outline: large for a shield, small for a bow or an axe."""
    c = q.mean(0)
    u = np.round((q - c) @ evec[:, 2]).astype(int); v = np.round((q - c) @ evec[:, 1]).astype(int)
    u -= u.min() - 2; v -= v.min() - 2
    img = np.zeros((u.max() + 3, v.max() + 3), bool); img[u, v] = True
    img = ndi.binary_fill_holes(ndi.binary_closing(img, np.ones((3, 3), bool)))
    return float(ndi.distance_transform_edt(img).max())

def stage2(R, L):
    F, MB = R.F, R.MB
    X, Y, Z = F.shape
    lo, h, cx, cz = R.lo, R.h, R.cx, R.cz
    hints = HINTS.get(R.name, {})
    fy = lambda f: int(round(lo + f * h))
    P = np.zeros(F.shape, np.int8)
    J = {}          # joints, fine voxel coordinates (x, y, z)
    info = {}
    notes = info.setdefault('notes', [])
    obj = R.obj
    # ---- head
    P[L == HEAD] = HEADP
    ny = R.neck
    m = R.main.get(ny)
    if m is not None:
        mm = m & (np.abs(np.arange(X)[:, None] - cx) <= R.headw)
        if not mm.any(): mm = m
        c = centre(mm); J['neck'] = (c[0], ny, c[1])
    elif hints.get('nod') and (L == HEAD).any():
        # the slope's level is over the body's top (the giant rider's head hangs before its hump, under the rider's
        # seat): the head turns about the middle of the slope it is cut off on
        hx, _, hz = (v.mean() for v in np.nonzero(L == HEAD))
        J['neck'] = (hx, ny - hints['nod'] * (hz - cz), hz)
    else: J['neck'] = (cx, ny, cz)
    # ---- arms
    for key, (UA, FA, HA) in ((ARM_L, (UARM_L, FARM_L, HAND_L)), (ARM_R, (UARM_R, FARM_R, HAND_R))):
        if key not in R.arm: continue
        a = R.arm[key]; side = -1 if key == ARM_L else 1
        A = L == key
        if not A.any(): continue
        bx = bbox(A)
        Ab = A[bx]; core = Ab & MB[bx]
        off = np.array([s.start for s in bx])
        # radius of the arm at the armpit
        if a.get('mask') is not None: ra = np.sqrt(a['mask'].sum() / np.pi)
        else: ra = 0.045 * h
        ra = min(ra, 0.07 * h)
        # the shoulder: inside the arm's top, a little out from the cut and up from the armpit
        ys_, = np.nonzero(core.any((0, 2)))
        band = core[:, max(0, a['y'] - off[1] - int(0.03 * h)):a['y'] - off[1] + int(0.03 * h) + 1, :]
        if band.any():
            zc = np.nonzero(band.any((0, 1)))[0].mean() + off[2]
        else: zc = cz
        S = np.array([a['cut'] + side * 0.8 * ra, a['y'] + 0.7 * ra, zc])
        def along_arm(core, start=None):
            """How far along the arm each bit of its thick core is from the shoulder, as far as the hand; a handle is
            looked for from start along it (well out along the arm without)."""
            xx, yy, zz = np.nonzero(core)
            pts = np.stack([xx, yy, zz], 1) + off
            dist = np.linalg.norm(pts - S, axis=1)
            seeds = np.zeros(core.shape, bool)
            near = dist <= max(ra, dist.min() + 1)
            seeds[xx[near], yy[near], zz[near]] = True
            dcore = geodesic(core, seeds)
            reached = dcore >= 0
            # the hand: the far end of the thick arm, or where it thins to a handle if a thick weapon goes on from the fist
            D = int(dcore.max())
            N = np.bincount(dcore[reached], minlength=D + 1).astype(float)
            Ns = np.convolve(N, np.ones(3) / 3, mode='same')
            # a handle: well out along the arm it thins to under half of what it was, and stays thin
            k = int(max(0.2 * h, 2 * ra)) if start is None else int(start); kh = None
            while k <= D:
                lev = np.median(Ns[k // 2:k]) if k >= 2 else Ns[0]
                if Ns[k] < 0.45 * lev:
                    j = k
                    while j <= D and Ns[j] < 0.6 * lev: j += 1
                    if (j > D and D - k >= 0.8 * ra) or (j <= D and j - k >= 0.05 * h):
                        kh = k
                        break
                    if j > D: break
                    k = j
                else: k += 1
            if kh is not None:
                reached &= dcore <= kh
                D = kh
            if DEBUG: print('   arm', 'LR'[key == ARM_R], 'ra %.1f' % ra, 'D', D, 'of', len(N) - 1, 'N', ' '.join('%d' % v for v in Ns[::3]))
            return np.where(reached, dcore, -1), reached, D
        step = 2
        pad = int(2 * ra) + 2
        bb = tuple(slice(max(0, sl_.start - pad), sl_.stop + pad) for sl_ in bx)
        o2 = np.array([sl_.start for sl_ in bb])
        clear = ndi.distance_transform_edt(~((L[bb] == TORSO) | (L[bb] == HEAD)))
        def centre_line(dcore, reached):
            """The arm's middle from the shoulder to the hand, by bands of distance along it."""
            line = []
            px, py, pz = np.nonzero(reached)
            dv = dcore[px, py, pz]
            # the hand is the far end of the arm; what lies up on the shoulder against the neck (a collar, the shoulder
            # of a cloak) is not, however far round it goes
            cl = clear[px + off[0] - o2[0], py + off[1] - o2[1], pz + off[2] - o2[2]]
            free = ~((py + off[1] > S[1] + ra) & (cl < 0.8 * ra))
            far = int(np.argmax(np.where(free, dv, -1))) if free.any() else int(np.argmax(dv))
            D = int(dv[far])
            tip = np.array([px[far], py[far], pz[far]])
            # follow back from the tip so a side branch (a thick pauldron) does not pull the line
            cur = tip.astype(float)
            for dd in range(D, -1, -step):
                sel = (dv >= dd - step) & (dv <= dd)
                q = np.stack([px[sel], py[sel], pz[sel]], 1)
                if len(q) == 0: continue
                nearq = q[np.linalg.norm(q - cur, axis=1) <= 1.8 * ra + step]
                if len(nearq) == 0: nearq = q
                cur = nearq.mean(0)
                line.append((dd, cur + off))
            line.reverse()
            ds = np.array([l[0] for l in line], float); pl = np.array([l[1] for l in line])
            # lengths along the line
            seg = np.r_[0, np.cumsum(np.linalg.norm(np.diff(pl, axis=0), axis=1))]
            return px, py, pz, dv, ds, pl, seg
        dcore, reached, D = along_arm(core)
        px, py, pz, dv, ds, pl, seg = centre_line(dcore, reached)
        if seg[-1] + 0.5 * ra > 0.52 * h:
            # no arm is that long: something as thick as the opening leaves (a tower shield on the forearm, a maul in
            # the fist) was followed as if it were more arm. Only what is nearly as thick as the arm itself is arm; the
            # rest is carried, like any thin thing
            slim = opened(core, 0.6 * ra) & core
            if slim.any():
                d2, r2, D2 = along_arm(slim)
                # the arm's own skin, which went with the rest, goes back on; the skin of some other thick thing by the
                # arm (the head of a maul resting on the shoulder) stays that thing's
                gap, idx = ndi.distance_transform_edt(~r2, return_indices=True)
                skin = core & ~slim & (gap <= 0.6 * ra + 1.5)
                other = slim & ~r2
                if other.any(): skin &= gap <= ndi.distance_transform_edt(~other)
                d2[skin] = d2[idx[0][skin], idx[1][skin], idx[2][skin]]
                r2 = r2 | skin
                found = centre_line(d2, r2)
                if 0.25 * h <= found[6][-1] + 0.5 * ra < seg[-1]:
                    notes.append(f"{'LR'[key == ARM_R]} arm: {(seg[-1] + 0.5 * ra) / h:.2f} long with what it holds")
                    dcore, reached, D = d2, r2, D2
                    px, py, pz, dv, ds, pl, seg = found
        if seg[-1] + 0.5 * ra > 0.52 * h:
            # still: what it holds is as thick as the arm from end to end (a staff as thick as a wrist in the fist of a
            # short arm bent up in a wide sleeve). The arm ends where it thins to that, however near the shoulder
            d3, r3, D3 = along_arm(core, 1.5 * ra)
            if D3 < D:
                found = centre_line(d3, r3)
                if 0.12 * h <= found[6][-1] + 0.5 * ra < seg[-1]:
                    notes.append(f"{'LR'[key == ARM_R]} arm: {(seg[-1] + 0.5 * ra) / h:.2f} long with the staff in its fist")
                    dcore, reached, D = d3, r3, D3
                    px, py, pz, dv, ds, pl, seg = found
        total = seg[-1] + 0.5 * ra
        def at(frac):
            t = frac * seg[-1]
            i = min(np.searchsorted(seg, t), len(seg) - 1)
            return pl[i], ds[i]
        # elbow: where it bends most if it bends, else a little short of half way; wrist: before the fist
        fe = hints.get('elbow', 0.47)
        a0, a1 = pl[0], pl[-1]
        ab = a1 - a0; n = np.linalg.norm(ab) or 1
        dev = np.linalg.norm(np.cross(pl - a0, ab / n), axis=1)
        i = int(np.argmax(dev))
        if dev[i] > 0.13 * seg[-1] and 0.3 <= seg[i] / seg[-1] <= 0.68: fe = seg[i] / seg[-1]
        E, de = at(fe)
        fw = 1 - min(0.3, max(0.14, ra / max(1.0, seg[-1])))
        W, dw = at(hints.get('wrist', fw))
        J['shoulder' + 'LR'[key == ARM_R]] = tuple(S)
        J['elbow' + 'LR'[key == ARM_R]] = tuple(E)
        J['wrist' + 'LR'[key == ARM_R]] = tuple(W)
        J['hand' + 'LR'[key == ARM_R]] = tuple(pl[-1])
        # every piece of the arm: the thick arm by its distance along, each thing carried whole by where it is fixed
        # the thick arm: each bit goes with the part of the line it is on (inside the arm, where its distance along
        # agrees with the line's), and what stands off the arm (a pauldron, a sleeve, the back of the shoulder) with
        # the nearest of the arm itself, however far round from the shoulder it is
        sub = np.zeros(Ab.shape, np.int8)
        pts = np.stack([px, py, pz], 1) + off
        dl = np.linalg.norm(pts[:, None, :].astype(np.float32) - pl[None, :, :].astype(np.float32), axis=2)
        dl[np.abs(ds[None, :] - dv[:, None]) > 1.5 * ra + step] = np.inf
        inear = dl.argmin(1)
        dnear = dl[np.arange(len(pts)), inear]
        intube = dnear <= ra
        along = np.where(intube, ds[inear], dv.astype(float))
        tube = np.zeros(Ab.shape, bool)
        tube[px[intube], py[intube], pz[intube]] = True
        if intube.any() and not intube.all():
            par = np.zeros(Ab.shape)
            par[px[intube], py[intube], pz[intube]] = ds[inear[intube]]
            idx = ndi.distance_transform_edt(~tube, return_indices=True)[1]
            o = ~intube
            along[o] = par[idx[0][px[o], py[o], pz[o]], idx[1][px[o], py[o], pz[o]], idx[2][px[o], py[o], pz[o]]]
        del dl
        sub[px, py, pz] = np.where(along < de, UA, np.where(along < dw, FA, HA))
        # everything out past the wrist, the cuff round the hand too: what touches it may be in the hand
        beyond = reached & (dcore >= dw)
        ob = obj[bx] * (Ab & ~reached)
        # thick bits of the arm the line did not reach count as carried things too
        rest = Ab & ~reached & (ob == 0)
        rl, rn = ndi.label(rest, structure=ALL26)
        base = int(obj.max()) + 1
        ob = np.where(rest, rl + base, ob)
        held = np.zeros(Ab.shape, bool)
        ids = np.unique(ob); ids = ids[ids > 0]
        todo = list(ids)
        corelab = sub.copy()
        # each piece is looked at in its own box, a voxel wider all round (a big model has hundreds of them)
        boxes = ndi.find_objects(ob)
        def box(i):
            return tuple(slice(max(0, s.start - 1), min(n, s.stop + 1)) for s, n in zip(boxes[i - 1], ob.shape))
        for rnd in range(6):
            left = []
            for i in todo:
                at = box(i)
                me = ob[at] == i
                near = ndi.binary_dilation(me, ALL26)
                ring = near & (corelab[at] > 0)
                first = ring.any()
                if not first: ring = near & (sub[at] > 0) & ~me
                if not ring.any(): left.append(i); continue
                lab = np.bincount(sub[at][ring], minlength=14).astype(float)
                k = int(lab.argmax())
                # held in the fist: a good part of what it touches is the hand (or the cuff round it), or it is a long
                # thing reaching out from the hand
                inhand = float((ring & (beyond[at] | (sub[at] == HA))).sum())
                if inhand >= 6:
                    if inhand >= 0.25 * lab.sum(): k = HA
                    elif me.sum() >= 30:
                        q = np.stack(np.nonzero(me), 1) + off + np.array([s.start for s in at])
                        ev = np.linalg.eigvalsh(np.cov((q - q.mean(0)).T))
                        if np.linalg.norm(q - W, axis=1).max() >= 0.12 * h and ev[1] / ev[2] < 0.3: k = HA
                sub[at][me] = k
                if k == HA and me.sum() > 0.00008 * h ** 3: held[at] |= me
            todo = left
            if not todo: break
        if todo:
            # what touches nothing in the arm hangs from the nearest of it: from what the hand holds, or else the forearm's
            near_ = ndi.distance_transform_edt(sub == 0, return_indices=True)[1]
            for i in todo:
                at = box(i)
                me = ob[at] == i
                k = np.bincount(sub[tuple(ix[at][me] for ix in near_)], minlength=14)
                sub[at][me] = HA if k[HA] > k.sum() / 2 else FA
        sub[Ab & (sub == 0)] = FA
        # the thing held: its line from the grip, its reach, whether it is a plate (a shield)
        item = None
        if held.any():
            # a rod is one thing from end to end: what lies on its line beyond what the hand was seen to hold (the
            # butt of a staff that passes the elbow, a shovel's grip) is the rod too
            hl, hn = ndi.label(held, structure=ALL26)
            mainpiece = hl == (int(np.argmax(ndi.sum(held, hl, range(1, hn + 1)))) + 1) if hn > 1 else held
            q = np.stack(np.nonzero(mainpiece), 1) + off
            c = q.mean(0)
            ev, evec = np.linalg.eigh(np.cov((q - c).T))
            if ev[1] / ev[2] < 0.2:
                ax0 = evec[:, 2]
                def off_line(v):
                    w = v - c
                    return np.linalg.norm(w - np.outer(w @ ax0, ax0), axis=1)
                rr = min(max(2.0, 2 * np.percentile(off_line(q), 25) + 1), 0.6 * ra)
                # only what is thin as the rod is: not the forearm a hanging mace lies in line with
                cx_, cy_, cz_ = np.nonzero(Ab & ~held & ~opened(Ab, rr + 2))
                on = off_line(np.stack([cx_, cy_, cz_], 1) + off) <= rr
                cand = np.zeros(Ab.shape, bool)
                cand[cx_[on], cy_[on], cz_[on]] = True
                gl, gn = ndi.label(held | cand, structure=ALL26)
                ids = np.unique(gl[held]); ids = ids[ids > 0]
                more = np.isin(gl, ids) & cand
                if more.any():
                    held |= more
                    sub[more] = HA
                    notes.append(f"{'LR'[key == ARM_R]} rod: {int(more.sum())} more")
                # and what is fixed to it down below the hand, off its line, and joined to the body's own cloth more than
                # to the rod (the fold of a robe a staff's foot stands in) is the body's
                hx_, hy_, hz_ = np.nonzero(held)
                wide_ = off_line(np.stack([hx_, hy_, hz_], 1) + off) > 2 * rr + 2
                aside = np.zeros(Ab.shape, bool)
                aside[hx_[wide_], hy_[wide_], hz_[wide_]] = True
                al_, an_ = ndi.label(aside, structure=ALL26)
                Lb = L[bx]
                cloth = (Lb == TORSO) | (Lb == LEG_L) | (Lb == LEG_R)
                for i_ in range(1, an_ + 1):
                    piece = al_ == i_
                    if piece.sum() < 0.00002 * h ** 3 or np.nonzero(piece)[1].mean() + off[1] > W[1] - 0.1 * h: continue
                    ring = ndi.binary_dilation(piece, ALL26) & ~piece
                    # joined to it along a seam, not brushing it: the limb of a bow stands off its line too, by a cloak
                    if cloth[ring].sum() >= max(6, (ring & held).sum(), 0.1 * piece.sum()):
                        notes.append(f"{'LR'[key == ARM_R]} rod: {int(piece.sum())} of the body's left with the body")
                        held &= ~piece
                        sub[piece] = 0
                        Lb[piece] = TORSO
                        Ab = Ab & ~piece
            hl, hn = ndi.label(held, structure=ALL26)
            if hn > 1:
                szs = ndi.sum(held, hl, range(1, hn + 1))
                mainpiece = hl == (int(np.argmax(szs)) + 1)
            else: mainpiece = held
            q = np.stack(np.nonzero(mainpiece), 1) + off
            c = q.mean(0)
            cov = np.cov((q - c).T)
            ev, evec = np.linalg.eigh(cov)
            axis = evec[:, 2]
            q = np.stack(np.nonzero(held), 1) + off
            cov = np.cov((q - q.mean(0)).T)
            ev, evec = np.linalg.eigh(cov)
            axis = evec[:, 2]
            # it points to its heavy end: a hammer's head, a spear's long end
            if (q.mean(0) - W) @ axis < 0: axis = -axis
            # a short thing with a big head (a mallet): from the grip to the head, not along the head
            if ev[1] / ev[2] >= 0.2:
                dq = np.linalg.norm(q - W, axis=1)
                head_ = q[dq >= np.percentile(dq, 70)].mean(0) - W
                if np.linalg.norm(head_) > 0.08 * h: axis = head_ / np.linalg.norm(head_)
            pr = (q - W) @ axis
            normal = evec[:, 0]
            if normal[0] * side < 0: normal = -normal
            # a bow is flat too, but mostly air: a shield fills its outline (a tower shield is long, and still a shield)
            fill = plate_disc(q, evec)
            plate = (ev[1] / ev[2] > 0.3 or fill >= 0.12 * h) and ev[0] / ev[1] < 0.35
            if plate and fill < 0.08 * h: plate = False
            # a bow or a staff held by its middle points up
            if not plate and -pr.min() > 0.6 * pr.max() and axis[1] < 0: axis = -axis; pr = -pr
            if DEBUG: print('   held', 'LR'[key == ARM_R], 'ev', ' '.join('%.0f' % v for v in ev), 'ratios %.2f %.2f' % (ev[1] / ev[2], ev[0] / ev[1]), 'disc %.3f' % (fill / h), 'plate', plate)
            item = dict(axis=axis, reach=float(pr.max()), back=float(-pr.min()), plate=bool(plate), normal=normal, vol=int(held.sum()), fill=float(fill),
                        centre=q.mean(0), radius=float(2 * np.sqrt(ev[2])))
            if item['reach'] < 0.12 * h: item = None
        # a shield goes with the forearm it is on; an empty fist stays on its forearm
        if item is None or item['plate'] or hints.get('nowrist'):
            sub[sub == HA] = FA
            if item is not None and not item['plate']: item = None
        # a shield: the forearm and what is on it make one big filled plate
        shield = None
        rodheld = held if item is not None and not item['plate'] else np.zeros(Ab.shape, bool)
        q = np.stack(np.nonzero(((sub == FA) | (sub == HA)) & ~rodheld), 1) + off
        if len(q) > 0.0012 * h ** 3:
            ev, evec = np.linalg.eigh(np.cov((q - q.mean(0)).T))
            disc = plate_disc(q, evec)
            if (ev[1] / ev[2] > 0.25 or disc >= 0.12 * h) and ev[0] / ev[1] < 0.3 and disc >= 0.08 * h:
                normal = evec[:, 0]
                if normal[0] * side < 0: normal = -normal
                shield = dict(plate=True, normal=normal, centre=q.mean(0), radius=float(2 * np.sqrt(ev[2])), vol=len(q), axis=evec[:, 2], reach=0.0, back=0.0,
                              thick=float(2 * np.sqrt(ev[0]) + 2))
        info['shield' + 'LR'[key == ARM_R]] = shield
        ax_, ay_, az_ = np.nonzero(Ab & ((sub == UA) | (sub == FA)) & ~tube & ~held)
        if len(ax_):
            q = np.stack([ax_, ay_, az_], 1) + off
            dq, iq = cKDTree(pl).query(q)
            plate = np.zeros(len(q), bool)
            if shield is not None:
                # a shield is one thing: all of the plate goes with the forearm it is on
                w = q - shield['centre']
                across = w @ shield['normal']
                plate = (np.abs(across) <= shield['thick']) & (np.linalg.norm(w - np.outer(across, shield['normal']), axis=1) <= 1.15 * shield['radius'])
                sub[ax_[plate], ay_[plate], az_[plate]] = FA
            # what is fixed to the upper arm but is nowhere near the arm is the body's, not the arm's: a load carried
            # on the shoulder, a pack or a quiver behind it, the top of a cloak
            away = np.zeros(Ab.shape, bool)
            sel = (dq > 1.6 * ra) & ~plate
            away[ax_[sel], ay_[sel], az_[sel]] = True
            al, an = ndi.label(away, structure=ALL26)
            if an:
                lab_ = al[ax_, ay_, az_]
                # such a thing goes whole, down to where it stands on the arm
                foot = np.zeros(Ab.shape, bool)
                sel = (dq > 1.1 * ra) & ~plate
                foot[ax_[sel], ay_[sel], az_[sel]] = True
                for i in range(1, an + 1):
                    m_ = lab_ == i
                    if dq[m_].max() <= 2.8 * ra: continue
                    if ds[iq[m_][np.argmin(dq[m_])]] >= de: continue
                    gone = ndi.binary_dilation(al == i, ALL26, iterations=int(0.5 * ra) + 2, mask=foot)
                    notes.append(f"{'LR'[key == ARM_R]} arm: {int(gone.sum())} left to the body ({dq[m_].max() / ra:.1f} arms off)")
                    sub[gone] = 0
                    L[bx][gone] = TORSO
                    Ab = Ab & ~gone
        P[bx][Ab] = sub[Ab]
        info['item' + 'LR'[key == ARM_R]] = item
        info['arm' + 'LR'[key == ARM_R]] = dict(len=float(total), ra=float(ra), fe=float(fe))
        notes.append(f"{'LR'[key == ARM_R]} arm {total / h:.2f} long, {ra / h:.3f} thick")
    # ---- legs
    if R.legs:
        cr = R.crotch
        for key, (TH, SH) in ((LEG_L, (THIGH_L, SHIN_L)), (LEG_R, (THIGH_R, SHIN_R))):
            cents = R.legcent[key]
            top = max(y for y in cents if y < cr)
            hipy = cr + 0.03 * h
            robe = cr - lo < 0.2 * h
            if robe: hipy = lo + 0.36 * h
            kneey = int(round(lo + 0.5 * (hipy - lo) + 0.01 * h))
            ankley = int(round(lo + 0.09 * h))
            def cen(y):
                ys = [k for k in cents if k < cr]
                k = min(ys, key=lambda v: abs(v - y))
                return cents[k]
            ch = cen(top); ck = cen(kneey) if not robe else ch; ca = cen(ankley)
            s = 'LR'[key == LEG_R]
            J['hip' + s] = (ch[0], hipy, ch[1]); J['knee' + s] = (ck[0], kneey, ck[1]); J['ankle' + s] = (ca[0], ankley, ca[1])
            A = L == key
            ysel = np.arange(Y)[None, :, None]
            if robe: P[A] = SH
            else:
                core = A & MB
                P[core & (ysel >= kneey)] = TH; P[core & (ysel < kneey)] = SH
                # things on the leg, whole, by where most of them are
                ob = obj * (A & ~MB)
                ids = np.unique(ob); ids = ids[ids > 0]
                for i in ids:
                    me = ob == i
                    ym = np.nonzero(me.any((0, 2)))[0]
                    P[me] = TH if np.median(np.repeat(ym, me.sum((0, 2))[ym])) >= kneey else SH
                P[A & (P == 0)] = SH
    # ---- trunk: chest over the waist, hips under it; what hangs from the chest goes with the chest
    T = L == TORSO
    ya = max([a['y'] for a in R.arm.values()] or [fy(0.6)])
    if R.legs and R.crotch - lo >= 0.2 * h: wy = int(max(R.crotch + 0.06 * h, ya - 0.15 * h))
    else: wy = int(ya - 0.15 * h)
    wy = fy(hints['waist']) if 'waist' in hints else wy
    info['waist'] = wy
    ysel = np.arange(Y)[None, :, None]
    main2 = R.main2
    core = np.zeros(F.shape, bool)
    for y, m in main2.items(): core[:, y, :] = m
    core &= T
    sub = np.zeros(F.shape, np.int8)
    sub[core & (ysel >= wy)] = CHEST; sub[core & (ysel < wy)] = PELVIS
    # skin close to the trunk's core takes the core's part
    r2 = max(3, int(round(0.03 * h)))
    dist, idx = ndi.distance_transform_edt(~core, return_indices=True)
    skin = T & MB & ~core & (dist <= r2 + 2)
    sub[skin] = sub[idx[0][skin], idx[1][skin], idx[2][skin]]
    # thick things hanging off it (a fur cloak): from above, then from what touches in the slice
    rest = T & MB & (sub == 0)
    for _ in range(2):
        for y in list(range(Y - 2, -1, -1)) + list(range(1, Y)):
            todo = rest[:, y, :] & (sub[:, y, :] == 0)
            if not todo.any(): continue
            for dy in (1, -1):
                if not (0 <= y + dy < Y): continue
                nb = sub[:, y + dy, :] * T[:, y + dy, :]
                take = todo & (nb > 0)
                sub[:, y, :][take] = nb[take]; todo &= ~take
                if dy == 1: break
            if todo.any() and (sub[:, y, :] > 0).any():
                src = (sub[:, y, :] > 0)
                d2, (ix, iz) = ndi.distance_transform_edt(~src, return_indices=True)
                tx, tz = np.nonzero(todo)
                sub[tx, y, tz] = sub[ix[tx, tz], y, iz[tx, tz]]
    # thin things: whole, by what their top hangs from, else what they touch most
    ob = obj * (T & ~MB)
    ids = np.unique(ob); ids = ids[ids > 0]
    boxes = ndi.find_objects(ob)
    pend = [i for i in ids]
    for rnd in range(6):
        left = []
        for i in pend:
            b = boxes[i - 1]
            b = tuple(slice(max(0, s.start - 1), s.stop + 1) for s in b)
            me = ob[b] == i
            ring = ndi.binary_dilation(me, ALL26) & ~me
            sb = sub[b]
            cnt = np.bincount(sb[ring], minlength=3)[:3].astype(float); cnt[0] = 0
            if cnt.sum() == 0: left.append(i); continue
            ys_ = np.nonzero(me.any((0, 2)))[0]
            cut = ys_[-1] - max(2, int(0.15 * (ys_[-1] - ys_[0] + 1)))
            tr = ring.copy(); tr[:, :max(0, cut), :] = False
            top = np.bincount(sb[tr], minlength=3)[:3].astype(float); top[0] = 0
            k = int(top.argmax()) if top.sum() >= 3 else int(cnt.argmax())
            if 'strap' in hints and ys_[-1] + b[1].start >= wy + 0.1 * h: k = CHEST
            sub[b][me] = k
        pend = left
        if not pend: break
    sub[T & (sub == 0)] = np.where(ysel >= wy, CHEST, PELVIS)[0][None][:, :, :].repeat(X, 0).repeat(Z, 2)[T & (sub == 0)] if False else 0
    rem = T & (sub == 0)
    yy = np.broadcast_to(ysel, F.shape)
    sub[rem] = np.where(yy[rem] >= wy, CHEST, PELVIS)
    P[T] = sub[T]
    m = main2.get(wy)
    c = centre(m) if m is not None else (cx, cz)
    J['waist'] = (c[0], wy, c[1])
    # anything left
    left = F & (P == 0)
    if left.any():
        d, idx = ndi.distance_transform_edt(P == 0, return_indices=True)
        P[left] = P[idx[0][left], idx[1][left], idx[2][left]]
    R.P = P; R.J = J; R.info = info
    return P, J, info


# ---- Wings on the back ------------------------------------------------------------------------------------

def backwings(R, P, J, notes):
    """Fairy wings (the backwings hint): the thin sheets that grow from the back and stand out behind and beside the
    body become a part each side (WING_L, WING_R), with the joint each turns about where it grows from the back.
    A sheet is taken where it is behind the body or well clear of it, whichever of the chest and the head stage one
    gave it to; what of it lies close against the body stays the body's and bends with the wing as skin does. Hair
    and a crown are thin too, but do not reach out to the side: they stay the head's. A cloak reaches out as a wing
    does, but hangs down to the knees or the ground, where no wing goes: it stays the back's."""
    h = R.h
    X, Y, Z = P.shape
    cx = J['waist'][0]
    thick = R.Lthick > 0
    body = thick & (R.Lthick != ARM_L) & (R.Lthick != ARM_R)
    rear = np.full(Y, np.nan)
    for y in range(Y):
        zs = np.nonzero(body[:, y, :].any(0))[0]
        if len(zs): rear[y] = zs[0]
    ok = ~np.isnan(rear)
    rear = np.interp(np.arange(Y), np.nonzero(ok)[0], rear[ok])
    thin = ~thick & ((P == CHEST) | (P == HEADP))
    clear = ndi.distance_transform_edt(~thick) > 0.05 * h
    sheet = thin & (clear | (np.arange(Z)[None, None, :] < rear[None, :, None]))
    lab, n = ndi.label(sheet, structure=ALL26)
    big = 0.0004 * h ** 3
    took = {WING_L: 0, WING_R: 0}
    for i, box in enumerate(ndi.find_objects(lab), 1):
        if box is None: continue
        me = lab[box] == i
        if me.sum() < 0.05 * big: continue
        xs = np.nonzero(me.any((1, 2)))[0] + box[0].start
        left, right = cx - xs[0], xs[-1] - cx
        if max(left, right) < 0.2 * h: continue
        # a sheet that hangs down past the thighs is a cloak, however far it spreads (the enchanter's leaves)
        if np.nonzero(me.any((0, 2)))[0][0] + box[1].start - R.lo < 0.3 * h: continue
        view = P[box]
        if min(left, right) >= 0.2 * h:
            # one sheet across the back: each side of the middle is that side's wing
            side = (np.arange(box[0].start, box[0].stop) >= cx)[:, None, None] & me
            view[me & ~side] = WING_L; view[side] = WING_R
            took[WING_L] += int((me & ~side).sum()); took[WING_R] += int(side.sum())
        else:
            k = WING_L if left > right else WING_R
            view[me] = k; took[k] += int(me.sum())
    # what is left of the chest's thin things up by the head (the points of a crown, a lock of hair) is the head's:
    # it was the wing's neighbour, not the back's
    hy = np.nonzero((R.Lthick == HEAD).any((0, 2)))[0]
    if len(hy):
        near = ndi.distance_transform_edt(~thick, return_indices=True)[1]
        owner = R.Lthick[near[0], near[1], near[2]]
        crown = ~thick & (P == CHEST) & (owner == HEAD) & (np.arange(Y)[None, :, None] >= hy[0])
        P[crown] = HEADP
    # and what the head was given below the neck is where a wing grows from the back: it is the chest's, or it would
    # turn with the head and tear the wing's root
    if 'neck' in J: P[~thick & (P == HEADP) & (np.arange(Y)[None, :, None] < J['neck'][1])] = CHEST
    # each turns about where it grows from the back: its voxels nearest the trunk
    trunk = ndi.distance_transform_edt(R.Lthick != TORSO)
    for k, joint in ((WING_L, 'wingL'), (WING_R, 'wingR')):
        q = np.stack(np.nonzero(P == k), 1)
        if not len(q): continue
        d = trunk[q[:, 0], q[:, 1], q[:, 2]]
        root = q[d <= d.min() + 0.02 * h]
        J[joint] = tuple(root.mean(0))
    notes.append('wings: ' + (', '.join(f'{NAMES[k][-1]} {v}' for k, v in took.items() if v) or 'none found'))


# ---- A tail -----------------------------------------------------------------------------------------------

def tail(R, P, J, notes, way):
    """A tail (the tail hint) becomes a chain of five parts (TAIL), with the joint each turns about and its tip.

    Its end is the voxel of the trunk and the legs that is furthest out the way the hint says, below the waist. From there
    it is followed home: as what is further from the hips than so many steps through the solid is taken in step by step,
    the piece with that end in it grows by a ring of the tail each time, until the tail meets the body and it grows all at
    once by the whole body. What it was just before is the tail. It is cut in five by length along its middle."""
    h = R.h
    D = np.isin(P, (PELVIS, CHEST, THIGH_L, SHIN_L, THIGH_R, SHIN_R))
    lab, _ = ndi.label(D, structure=ALL26)
    D = lab == np.bincount(lab[D]).argmax()                  # not a loose scrap
    waist = np.array(J['waist'], float)
    hips = (np.array(J['hipL']) + np.array(J['hipR'])) / 2 if 'hipL' in J else waist - (0, 0.1 * h, 0)
    q = np.stack(np.nonzero(D), 1)
    low = q[q[:, 1] < waist[1]]
    end = tuple(low[np.argmax((low - waist) @ np.array(way or (0, -0.15, -1), float))])
    # a model may be hollow: from its voxels nearest the middle of its hips
    d = np.linalg.norm(q - hips, axis=1)
    core = q[d <= d.min() + 0.05 * h]
    seeds = np.zeros(P.shape, bool); seeds[tuple(core.T)] = True
    G = geodesic(D, seeds)
    if G[end] < 0:
        notes.append('tail: its end is not joined to the hips'); return
    step = max(1, int(round(0.008 * h)))
    best, volume, ring = None, 0, 0
    for g in range(int(G[end]) - 2 * step, 0, -step):
        lab, _ = ndi.label(D & (G > g), structure=ALL26)
        me = lab == lab[end]
        v = int(me.sum())
        if best is not None and v > 0.0004 * h ** 3 and v - volume > max(3 * ring, 0.0004 * h ** 3): break
        best, volume, ring = me, v, max(v - volume, ring)
    # from where it leaves the body to its tip, and the middle of it on the way
    root = best & (G <= G[best].min() + step)
    along = geodesic(best, root)
    best &= along >= 0
    q = np.stack(np.nonzero(best), 1)
    a = along[best]
    slab = max(2, int(round(0.012 * h)))
    line = np.stack([q[(a >= k) & (a < k + slab)].mean(0) for k in range(0, a.max() + 1, slab) if ((a >= k) & (a < k + slab)).any()])
    if len(line) > 4: line[1:-1] = (line[:-2] + 2 * line[1:-1] + line[2:]) / 4
    s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(line, axis=0), axis=1))])
    if len(line) < len(TAIL) + 1:
        notes.append('tail: too short'); return
    # which part of its length each voxel is at: by the place on that line nearest it
    k = np.clip(a // slab, 0, len(line) - 1).astype(int)
    lo, hi = np.maximum(k - 2, 0), np.minimum(k + 2, len(line) - 1)
    near, where = np.full(len(q), np.inf), np.zeros(len(q))
    for off in range(5):
        i = np.minimum(lo + off, hi)
        d = np.linalg.norm(q - line[i], axis=1)
        better = d < near
        near[better] = d[better]; where[better] = s[i[better]]
    cuts = np.linspace(0, s[-1], len(TAIL) + 1)
    piece = np.clip(np.searchsorted(cuts, where, side='right') - 1, 0, len(TAIL) - 1)
    P[tuple(q.T)] = np.array(TAIL)[piece]
    at = lambda c: tuple(np.array([np.interp(c, s, line[:, i]) for i in range(3)]))
    for i, c in enumerate(cuts): J[TAIL_JOINTS[i]] = at(c)
    notes.append(f'tail {s[-1] / h:.2f} long, {volume / h ** 3 * 1000:.1f} thousandths')


# ---- The rig file ----------------------------------------------------------------------------------------

JOINTS = ['waist', 'neck', 'shoulderL', 'elbowL', 'wristL', 'handL', 'shoulderR', 'elbowR', 'wristR', 'handR',
          'hipL', 'kneeL', 'ankleL', 'hipR', 'kneeR', 'ankleR']
# part -> (parent, joint, how far the skin bends from the joint in joint radii)
PARENT = {CHEST: (PELVIS, 'waist', 0.8), HEADP: (CHEST, 'neck', 0.5),
          UARM_L: (CHEST, 'shoulderL', 1.0), FARM_L: (UARM_L, 'elbowL', 1.0), HAND_L: (FARM_L, 'wristL', 0.5),
          UARM_R: (CHEST, 'shoulderR', 1.0), FARM_R: (UARM_R, 'elbowR', 1.0), HAND_R: (FARM_R, 'wristR', 0.5),
          THIGH_L: (PELVIS, 'hipL', 0.9), SHIN_L: (THIGH_L, 'kneeL', 0.9),
          THIGH_R: (PELVIS, 'hipR', 0.9), SHIN_R: (THIGH_R, 'kneeR', 0.9),
          WING_L: (CHEST, 'wingL', 1.0), WING_R: (CHEST, 'wingR', 1.0),
          TAIL[0]: (PELVIS, 'tail1', 1.0), **{TAIL[i]: (TAIL[i - 1], f'tail{i + 1}', 1.0) for i in range(1, len(TAIL))},
          RIDER: (CHEST, 'seat', 0.5), RIDER_HEAD: (RIDER, 'riderNeck', 0.5), RIDER_ARM: (RIDER, 'riderShoulder', 1.0)}
WING_JOINTS = ['wingL', 'wingR']
RIDER_JOINTS = ['seat', 'riderNeck', 'riderShoulder']
TAIL_JOINTS = ['tail1', 'tail2', 'tail3', 'tail4', 'tail5', 'tailTip']

def tri_parts(T, P, near):
    """The part of each triangle: of the labelled fine voxel nearest a point just inside its middle; lone ones go with their neighbours."""
    n = len(T)
    mid = T.mean(1)
    nrm = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0])
    ln = np.linalg.norm(nrm, axis=1, keepdims=True); nrm = nrm / np.maximum(ln, 1e-9)
    q = (mid - nrm * (0.6 / S)) * S
    ix = np.clip(np.floor(q).astype(int), 0, np.array(P.shape) - 1)
    i0, i1, i2 = near[0][ix[:, 0], ix[:, 1], ix[:, 2]], near[1][ix[:, 0], ix[:, 1], ix[:, 2]], near[2][ix[:, 0], ix[:, 1], ix[:, 2]]
    part = P[i0, i1, i2].astype(np.int16)
    # welded corners, and each triangle's neighbours across its edges
    key = np.round(T.reshape(-1, 3) * 2000).astype(np.int64)
    _, inv = np.unique(key, axis=0, return_inverse=True)
    inv = inv.reshape(n, 3)
    edges = {}
    for t in range(n):
        for k in range(3):
            a, b = int(inv[t, k]), int(inv[t, (k + 1) % 3])
            edges.setdefault((min(a, b), max(a, b)), []).append(t)
    nb = [[] for _ in range(n)]
    for ts in edges.values():
        if len(ts) == 2: nb[ts[0]].append(ts[1]); nb[ts[1]].append(ts[0])
    for _ in range(3):
        changed = 0
        for t in range(n):
            if len(nb[t]) < 2: continue
            around = [part[u] for u in nb[t]]
            same = sum(1 for a in around if a == part[t])
            if same == 0:
                vals, cnt = np.unique(around, return_counts=True)
                if cnt.max() >= 2: part[t] = vals[cnt.argmax()]; changed += 1
        if not changed: break
    # a few triangles of one part alone among another's (a patch of cloak by a hand, a fold by a shoulder) would be
    # torn out of it as the part moves: they go with what is round them
    area = np.linalg.norm(np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]), axis=1) / 2
    pos = np.zeros((int(inv.max()) + 1, 3)); pos[inv.reshape(-1)] = T.reshape(-1, 3)
    scrap = 0.004 * (T[:, :, 1].max() - T[:, :, 1].min()) ** 2
    for _ in range(2):
        ea, eb = [], []
        for ts in edges.values():
            if len(ts) == 2 and part[ts[0]] == part[ts[1]]: ea.append(ts[0]); eb.append(ts[1])
        nc, comp = connected_components(coo_matrix((np.ones(len(ea)), (ea, eb)), shape=(n, n)), directed=False)
        carea = np.bincount(comp, weights=area, minlength=nc)
        cpart = np.zeros(nc, np.int16); cpart[comp] = part
        most = np.zeros(PARTS + 1)
        np.maximum.at(most, cpart, carea)
        border = {}
        for (a, b), ts in edges.items():
            if len(ts) == 2 and part[ts[0]] != part[ts[1]]:
                ln_ = float(np.linalg.norm(pos[a] - pos[b]))
                for me, other in ((ts[0], ts[1]), (ts[1], ts[0])):
                    d = border.setdefault(int(comp[me]), {})
                    d[int(part[other])] = d.get(int(part[other]), 0.0) + ln_
        moved = 0
        newpart = part.copy()
        for c, around in border.items():
            # of the trunk and the head only a scrap: a pack or a quiver stands apart from the trunk behind a shoulder
            # (but the end of a thing in a hand is the hand's, wherever it rests)
            inhand = sum(v for k, v in around.items() if k in (HAND_L, HAND_R)) >= 0.9 * sum(around.values())
            if carea[c] >= (0.15 * most[cpart[c]] if cpart[c] > HEADP or inhand else min(0.15 * most[cpart[c]], scrap)): continue
            newpart[comp == c] = max(around, key=around.get); moved += 1
        part = newpart
        if not moved: break
    return part.astype(np.uint8), inv

def weights(T, part, inv, J, robe, rep):
    """How far each corner follows its part's parent (0..1): 1 where the two parts meet at their joint, falling away along the surface."""
    n = len(T)
    nv = int(inv.max()) + 1
    pos = np.zeros((nv, 3)); pos[inv.reshape(-1)] = T.reshape(-1, 3)
    W = np.zeros((n, 3))
    used = {}
    for p in range(1, PARTS):
        used[p] = np.zeros(nv, bool); used[p][inv[part == p].reshape(-1)] = True
    def geo(tris, seeds):
        e = np.concatenate([inv[tris][:, [0, 1]], inv[tris][:, [1, 2]], inv[tris][:, [2, 0]]])
        l = np.linalg.norm(pos[e[:, 0]] - pos[e[:, 1]], axis=1)
        g = coo_matrix((np.concatenate([l, l]) + 1e-9, (np.concatenate([e[:, 0], e[:, 1]]), np.concatenate([e[:, 1], e[:, 0]]))), shape=(nv, nv)).tocsr()
        return dijkstra(g, directed=False, indices=np.nonzero(seeds)[0], min_only=True)
    radius = {}
    pins = {}
    for child, (parent, joint, soft) in PARENT.items():
        if joint not in J or not used[child].any(): continue
        if robe and child in (SHIN_L, SHIN_R): continue
        # a boot under a robe has no thigh: its parent is the hips
        par = parent
        if not used[par].any():
            if child in (SHIN_L, SHIN_R): par = PELVIS
            elif child in (HAND_L, HAND_R): continue
            else: continue
        shared = used[child] & used[par]
        if shared.sum() < 3: rep.append(f'{child}: no seam'); continue
        pj = (np.array(J[joint]) + 0.5) / S
        d = np.linalg.norm(pos - pj, axis=1)
        r = float(np.median(d[shared]))
        pin = shared & (d <= 1.7 * r + 0.5)
        radius[child] = r; pins[child] = pin
    for child, pin in pins.items():
        parent, joint, soft = PARENT[child]
        tris = part == child
        g = geo(tris, pin)
        reach = max(1.0, soft * radius[child])
        # a tail curves from end to end: each piece's skin bends along the whole of it, not only by the joint
        if child in TAIL:
            i = TAIL.index(child)
            reach = max(reach, 0.9 * np.linalg.norm(np.subtract(J[TAIL_JOINTS[i + 1]], J[TAIL_JOINTS[i]])) / S)
        w = np.clip(1 - g / reach, 0, 1)
        w = w * w * (3 - 2 * w)
        # none where its own children are fixed to it: they follow it as it stands
        kids = np.zeros(nv, bool)
        for c2, (p2, j2, s2) in PARENT.items():
            if p2 == child and c2 in pins: kids |= pins[c2]
        if kids.any():
            g2 = geo(tris, kids)
            w = w * np.clip(g2 / max(0.5, 0.4 * radius[child]), 0, 1)
        w[pin] = np.where(kids[pin], 0.0, 1.0)
        W[tris] = w[inv[tris]]
    return W, radius

def export(name, out):
    R, L = rig(name)
    P, J, info = stage2(R, L)
    cells, pal = load(f'{LOW}/{name}.vox.gz')
    X, Y, Z = cells.shape
    assert P.shape == (X * S, Y * S, Z * S), (P.shape, cells.shape)
    rep = []
    if HINTS.get(name, {}).get('backwings'): backwings(R, P, J, rep)
    if 'tail' in HINTS.get(name, {}): tail(R, P, J, rep, HINTS[name]['tail'])
    if R.rider is not None:
        # the one astride its neck, taken off before its mount was rigged, is put back as parts of its own
        P[R.rider['all']] = RIDER; P[R.rider['head']] = RIDER_HEAD; P[R.rider['arm']] = RIDER_ARM
        J['seat'], J['riderNeck'] = R.rider['seat'], R.rider['neck']
        if 'shoulder' in R.rider: J['riderShoulder'] = R.rider['shoulder']
        rep += R.rnotes
    # coarse voxels: the part most of each one's fine voxels have, else the nearest labelled voxel's
    blocks = P.reshape(X, S, Y, S, Z, S).transpose(0, 2, 4, 1, 3, 5).reshape(X, Y, Z, S ** 3)
    counts = np.stack([(blocks == p).sum(-1) for p in range(PARTS)], -1)
    counts[..., 0] = 0
    coarse = counts.argmax(-1).astype(np.uint8)
    coarse[counts.max(-1) == 0] = 0
    solid = cells > 0
    need = solid & (coarse == 0)
    if need.any():
        d, idx = ndi.distance_transform_edt(coarse == 0, return_indices=True)
        coarse[need] = coarse[idx[0][need], idx[1][need], idx[2][need]]
    coarse[~solid] = 0
    near = ndi.distance_transform_edt(P == 0, return_indices=True)[1]
    robe = bool(R.legs) and R.crotch - R.lo < 0.2 * R.h
    meshes = []
    for suffix in ('', '_lite'):
        T, C = loadmesh(f'{LOW}/{name}{suffix}.msh.gz')
        part, inv = tri_parts(T, P, near)
        W, radius = weights(T, part, inv, J, robe, rep)
        meshes.append((part, W))
        if suffix == '': info['radius'] = radius
    # which hand the weapon is in: the longer thing held, else the hand without the shield
    def reach(s):
        it = info.get('item' + s)
        return it['reach'] if it is not None and not it['plate'] else 0.0
    def shield(s): return info.get('shield' + s) is not None
    hint = HINTS.get(name, {}).get('weapon')
    if hint: weapon = hint
    elif reach('L') > 0 or reach('R') > 0: weapon = -1 if reach('L') > reach('R') else 1
    elif shield('L') != shield('R'): weapon = 1 if shield('L') else -1
    else: weapon = 1 if 'shoulderR' in J else -1
    f = lambda p: tuple((np.array(p, float) + 0.5) / S)
    winged, ridden, tailed = any(j in J for j in WING_JOINTS), 'seat' in J, 'tail1' in J
    b = bytearray(b'RIGC')
    b += struct.pack('<i', 4 if tailed else 3 if ridden else 2 if winged else 1)
    b += struct.pack('<ffi', R.h / S, R.lo / S, weapon)
    for j in JOINTS + (WING_JOINTS if winged or ridden or tailed else []) + (RIDER_JOINTS if ridden or tailed else []) + (TAIL_JOINTS if tailed else []):
        b += struct.pack('<3f', *(f(J[j]) if j in J else (float('nan'),) * 3))
    for s in 'LR':
        it, sh = info.get("item" + s), info.get("shield" + s)
        if it is not None and it["plate"]: it = None
        if it is not None: sh = None
        if sh is not None:
            b += struct.pack('<i', 2) + struct.pack('<3f', *sh['normal']) + struct.pack('<f', sh['radius'] / S) + struct.pack('<3f', *f(sh['centre']))
        elif it is not None:
            b += struct.pack('<i', 1) + struct.pack('<3f', *it['axis']) + struct.pack('<f', it['reach'] / S) + struct.pack('<3f', it['back'] / S, 0, 0)
        else: b += struct.pack('<i', 0) + bytes(28)
    b += struct.pack('<3i', X, Y, Z) + coarse.transpose(2, 1, 0).tobytes()
    for part, W in meshes:
        b += struct.pack('<i', len(part)) + part.tobytes() + np.round(W * 255).astype(np.uint8).tobytes()
    with gzip.GzipFile(out, 'wb', mtime=0) as fh: fh.write(bytes(b))
    present = sorted(int(v) for v in set(np.unique(coarse)) - {0})
    its = ' '.join(f"{s}:{'shield' if info.get('shield' + s) is not None else ('rod %.2f' % (info['item' + s]['reach'] / R.h) if info.get('item' + s) is not None else '-')}" for s in 'LR')
    print(f'{name}: parts {present} weapon {weapon:+d} {its} near {len(meshes[0][0])} lite {len(meshes[1][0])} tris, {len(b)} bytes; {"; ".join(rep + R.notes + info["notes"])}', flush=True)
    return R, P, J, info, meshes


# ---- A picture of the rig ---------------------------------------------------------------------------------

TINTS = {PELVIS: (235, 235, 235), CHEST: (150, 150, 160), HEADP: (255, 140, 200), UARM_L: (70, 210, 70), FARM_L: (255, 240, 70),
         HAND_L: (255, 120, 30), UARM_R: (20, 150, 20), FARM_R: (200, 180, 0), HAND_R: (200, 60, 0), THIGH_L: (70, 110, 255),
         SHIN_L: (70, 210, 255), THIGH_R: (30, 60, 200), SHIN_R: (0, 150, 200), WING_L: (200, 130, 255), WING_R: (140, 70, 210),
         TAIL[0]: (255, 60, 60), TAIL[1]: (255, 200, 40), TAIL[2]: (200, 30, 90), TAIL[3]: (255, 160, 90), TAIL[4]: (150, 0, 30),
         RIDER: (230, 120, 110), RIDER_HEAD: (150, 60, 60), RIDER_ARM: (120, 230, 200)}
BONES = (('shoulderL', 'elbowL'), ('elbowL', 'wristL'), ('wristL', 'handL'), ('shoulderR', 'elbowR'), ('elbowR', 'wristR'),
         ('wristR', 'handR'), ('hipL', 'kneeL'), ('kneeL', 'ankleL'), ('hipR', 'kneeR'), ('kneeR', 'ankleR'), ('waist', 'neck'),
         ('seat', 'riderNeck'), *zip(TAIL_JOINTS, TAIL_JOINTS[1:]))

def picture(name, P, J, part, px=4):
    """The model from the front, the back and both sides, every triangle in its part's colour, its joints and bones drawn over it."""
    from PIL import Image, ImageDraw
    T, C = loadmesh(f'{LOW}/{name}.msh.gz')
    X, Y, Z = [d / S for d in P.shape]
    nrm = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0])
    nrm /= np.maximum(np.linalg.norm(nrm, axis=1, keepdims=True), 1e-9)
    f = lambda p: (np.array(p, float) + 0.5) / S
    views = []
    # across the picture (an axis and its sign), and the way the eye looks (an axis and its sign)
    for ax, sx, dz, sd, wide in ((0, 1, 2, 1, X), (0, -1, 2, -1, X), (2, 1, 0, -1, Z), (2, -1, 0, 1, Z)):
        im = Image.new('RGB', (int(wide * px) + 8, int(Y * px) + 8), (40, 40, 48))
        d = ImageDraw.Draw(im)
        at = lambda p: (4 + (p[ax] if sx > 0 else wide - p[ax]) * px, 4 + (Y - p[1]) * px)
        facing = nrm[:, dz] * sd
        for t in np.argsort(T.mean(1)[:, dz] * sd):
            if facing[t] <= 0: continue
            d.polygon([at(T[t, k]) for k in range(3)], fill=tuple(int(v * (0.55 + 0.45 * facing[t])) for v in TINTS[int(part[t])]))
        for a, b in BONES:
            if a in J and b in J: d.line([at(f(J[a])), at(f(J[b]))], fill=(0, 0, 0), width=2)
        for v in J.values():
            x, y = at(f(v))
            d.ellipse([x - 3, y - 3, x + 3, y + 3], fill=(255, 0, 255), outline=(0, 0, 0))
        views.append(im)
    row = Image.new('RGB', (sum(i.width for i in views), max(i.height for i in views) + 14), (40, 40, 48))
    x = 0
    for i in views: row.paste(i, (x, 14)); x += i.width
    ImageDraw.Draw(row).text((4, 1), name, fill=(255, 255, 255))
    return row


def main(argv):
    force = '--force' in argv
    maps = [a[len('--map='):] for a in argv if a.startswith('--map=')]
    names = [a for a in argv if not a.startswith('--')]
    if '--all' in argv:
        names = sorted(os.path.basename(p)[:-len('.vox.gz')] for p in glob.glob(f'{LOW}/*.vox.gz'))
        names = [n for n in names if os.path.exists(f'{LOW}/{n}.msh.gz') and os.path.exists(f'{LOW}/{n}_lite.msh.gz')]
        whole = unlimbed()
        names = [n for n in names if n not in whole]
        if not force: names = [n for n in names if not os.path.exists(f'{LOW}/{n}.rig.gz')]
    if not names:
        print(__doc__)
        return 1
    failed = 0
    rows = []
    for name in names:
        try:
            R, P, J, info, meshes = export(name, f'{LOW}/{name}.rig.gz')
            if maps: rows.append(picture(name, P, J, meshes[0][0]))
        except Exception as e:  # a model that does not stand like a person
            failed += 1
            print(f'{name}: not rigged ({type(e).__name__}: {e})', flush=True)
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
