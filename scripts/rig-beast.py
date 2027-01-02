#!/usr/bin/env python3
"""Rigs the four-legged low-poly beasts, and the one that goes on two legs: writes game/models/lowpoly/NAME.beast.gz
beside NAME.msh.gz, NAME_lite.msh.gz and NAME.vox.gz.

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

A beast with a rider (a horse and its lancer, a wolf and its orc: `rider` in BEASTS) is rigged the same once its rider
is taken off it (find_rider), between steps 2 and 3. The rider is the highest thick thing over its back, followed
down to where it sits; a spear, a cloak or reins go with whoever holds them, or are shared out along their length.
The rider gets two bones of its own, its body, turning where it sits, and its head, and five more for its arms: the
upper arm and forearm of the one with its weapon, the weapon in that hand, and the upper arm and forearm of the other
with what shield it has (find_arms). Where those are in a model is told by ARMS below, as points read off its mesh: a
rider is small, and its arms lie along its body, its cloak and its mount's neck. Its legs stay the beast's, as they
grip it, and the beast's back bends behind the saddle rather than under it. A centaur (`torso`)
is found the same way, but its body from the waist up is the beast's own neck and its head the beast's head. Those are
for when it is seen from further off: up close that body is a person's, a model and a rig of its own (NAME_man, made
by restyle/centaurs.py and rig-lowpoly.py), and the beast is drawn without its neck and head.

A beast that carries a howdah or a cabin with its crew (the war mammoth, the swamp leviathan: `load` in BEASTS) has
that taken off it first (find_load): what is thin is not the beast's own body, and of that the load is what stands
highest over its back, with everything in it and on it. It gets no bone: it goes with the forequarters in one piece,
and none of it bends.

A beast with more heads than one (the hydra: `heads` in BEASTS) has each on a neck of its own that stands on its back
(find_necks). Going up from where it is thickest, the necks are what there is from the first level at which it is in
as many pieces of about a size as it has heads. Each is followed up from its foot: its head is what there is past
where it is last as thin as a neck, and the neck under that is cut in two half way along, so each neck has two bones
and bends in the middle. The first neck is the one in the middle, the others follow from -x to +x. The rest of it
(its trunk, tail and legs) is rigged as any beast's is.

A beast that goes on two legs (the raptor under its rider: `arms` in BEASTS) stands on two feet, one a side, and those
are its hind legs. Its forelegs are its arms, which hang from its chest and reach no ground: each is followed up as a
leg is, but from its claws, the lowest thing in front of its toes on its side that is no leg, and it ends there, where
they hang, not on the ground under them. An arm starts as thin as its claws, so it has joined the body when a slice
of it is much bigger than any before it, not than most of them (`join` says how much bigger, for an arm or a thigh
that is heavy where it meets the body). Its upper bone is the forequarters' as a foreleg's is, and its elbow is left
to bend the way it was modelled.

A rider with a tail of its own (the lizard on the raptor: `rider_tail` in BEASTS) gets a third bone for it. The tail
is the piece of the rider behind its back that reaches furthest back, its back being as far back as its body goes
between its neck and half way down to where it sits. It turns where it leaves the back, and the rider sits where its
body is, not its tail. The beast's own tail is found as any beast's is, once the rider and all of it are off its back.

The file ("RIGB" version 1, gzipped, little endian): the height and the length (file voxels); the number of bones,
and for each its kind (the order of BeastBone in game/scripts/Detail/Sculpted.Beasts.cs: hind 0, fore 1, neck 2,
head 3, tail 4, then upper and lower of the foreleg on the -x side 5 6, on the +x side 7 8, of the hind leg on the -x
side 9 10, on the +x side 11 12, a rider's body 13 and head 14, and for one with more heads than one the upper half
of its first neck 15 (its lower half is the neck, 2, and its head, 3, is on this), then the lower half, upper half and
head of its second neck 16 17 18 and of its third 19 20 21, a rider's own tail 22, and its weapon arm's upper arm 23
and forearm 24, its weapon 25, and its other arm's 26 and 27), the bone above it (-1 for the
hindquarters), its joint and its far end (file voxels); the voxel copy's size and a part for each of its voxels (a
bone's kind plus 1, 0 for none; x fastest, then y, then z); then for the triangles close up and further out, in their
files' order, a part each and a weight a corner.

Usage: scripts/rig-beast.py NAME [NAME ...]        (needs numpy and scipy; a few seconds a model, a minute with a rider)
       scripts/rig-beast.py --all                  every beast in BEASTS below
       scripts/rig-beast.py --map=OUT.png NAME...  also draws each model from the side, the front and above in
                                                   OUT.png (needs Pillow), every part in its own colour with its joints

Look at the map of every new rig: the hindquarters are white, the forequarters grey, the neck violet, the head pink,
the tail orange, the legs' upper bones blue and green and their lower bones the paler blue and green. Each leg should
be one colour above its middle joint and one below, cut where it meets the belly; the head should be all of the head,
ears, horns and antlers too. A rider is yellow, its head red, its weapon arm bright red and orange with its weapon
green, and its other arm dark and pale blue, its shield with the pale; its legs are the grey and white of the beast
under them, and a tail of its own is a darker yellow. The arms of one that goes on two legs are the
forelegs' blue and green, each cut at its elbow. Each neck of one with more heads than one is dark violet below and
pale violet above, in a shade of its own, with its head pink. Then see it move: the game's --lab=bend:NAME puts every
joint through its range in the same colours, --lab=reel:NAME through everything it does. Run it again for a model
whenever its mesh or voxel copy is made again: the game refuses a rig that does not fit.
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

(HIND, FORE, NECK, HEAD, TAIL, FUL, FLL, FUR, FLR, HUL, HLL, HUR, HLR, RIDER, RHEAD,
 NECKUP, NECK2, NECK2UP, HEAD2, NECK3, NECK3UP, HEAD3, RTAIL, RARM, RFORE, RWEAPON, ROFF, ROFFORE) = range(28)
NAMES = ['hind', 'fore', 'neck', 'head', 'tail', 'foreUpL', 'foreLoL', 'foreUpR', 'foreLoR', 'hindUpL', 'hindLoL', 'hindUpR', 'hindLoR',
         'rider', 'riderHead', 'neckUp', 'neck2', 'neck2Up', 'head2', 'neck3', 'neck3Up', 'head3', 'riderTail',
         'riderArm', 'riderFore', 'riderWeapon', 'riderOff', 'riderOffFore']
# bone -> (the bone above it, how far its skin bends from the joint in joint radii)
PARENT = {FORE: (HIND, 1.1), NECK: (FORE, 0.9), HEAD: (NECK, 0.7), TAIL: (HIND, 4.0),
          FUL: (FORE, 0.9), FLL: (FUL, 1.0), FUR: (FORE, 0.9), FLR: (FUR, 1.0),
          HUL: (HIND, 0.9), HLL: (HUL, 1.0), HUR: (HIND, 0.9), HLR: (HUR, 1.0),
          RIDER: (FORE, 0.8), RHEAD: (RIDER, 0.7), RTAIL: (RIDER, 2.5),
          RARM: (RIDER, 1.1), RFORE: (RARM, 1.0), RWEAPON: (RFORE, 0.8), ROFF: (RIDER, 1.1), ROFFORE: (ROFF, 1.0)}
# and of a beast with more heads than one: each neck is two bones, and its head is on the upper one
MANY = {**PARENT, NECKUP: (NECK, 1.2), HEAD: (NECKUP, 0.7), NECK2: (FORE, 0.9), NECK2UP: (NECK2, 1.2), HEAD2: (NECK2UP, 0.7),
        NECK3: (FORE, 0.9), NECK3UP: (NECK3, 1.2), HEAD3: (NECK3UP, 0.7)}
NECKS = ((NECK, NECKUP, HEAD), (NECK2, NECK2UP, HEAD2), (NECK3, NECK3UP, HEAD3))
LEGS = ((FUL, FLL), (FUR, FLR), (HUL, HLL), (HUR, HLR))

# The beasts, and what a few need told about them (shares of the way from the front of the forelegs to the nose, or of
# the model's length):
#   head        where the head starts on the way from the neck's start to the nose (0.4 without)
#   neck        how far in front of the forelegs the neck starts (0.02 of the length without)
#   tail        how thick, as a share of the trunk, the body is where the tail ends (0.4 without)
#   tail_to     or where the tail ends, as a share of the length from behind: for a tail as thick as the body
#   nose_under  the nose is the front of what is under this share of the height: for horns that reach past it
#   hip, shoulder   how far up into the body over a leg its top joint is (0.3 without)
#   rider       it carries a rider, to be told from it
#   torso       it is a centaur: what stands on its shoulders is its own body
#   thin        what is thinner than this share of the height is no body (a spear, a cloak, fur; 0.022 without, and
#               more by itself while the rider and the beast's head stay in one piece)
#   load        it carries something on its back (a howdah and those in it), to be told from it (find_load): True, or
#               the share of the height under which a thing is too thin to be the beast's own body (0.03 without)
#   heads       it has this many heads, each on a neck of its own that stands on its back (find_necks); the game moves three
#   arms        it goes on two legs: two feet on the ground, one a side, and its forelegs are arms followed up from
#               their claws, which hang in front of its toes
#   join        a leg or an arm has joined the body where a slice of it is this many times bigger than those before
#               it (2.2 without): more for one that is heavy where it meets the body
#   yoke        it wears a yoke across its neck: from and to which share of its length, and under which share of its
#               height, that is. It lies on the forequarters, whole and stiff, and the neck starts in front of it
#   rider_tail  its rider has a tail of its own behind its back (find_rider), which gets a bone
BEASTS = {'wolf': {'tail_to': 0.33}, 'boar': {'head': 0.2}, 'deer': {'nose_under': 0.72, 'head': 0.55}, 'shade_stalker': {},
          'blight_hound': {}, 'blight_brute': {'head': 0.1}, 'blight_horror': {'head': 0.12}, 'pack_pony': {'tail_to': 0.15, 'head': 0.5},
          'caravan': {'tail_to': 0.15, 'head': 0.5}, 'ox': {'tail_to': 0.15, 'head': 0.38, 'nose_under': 0.8, 'yoke': (0.55, 0.67, 0.84)},
          'rider': {'rider': True}, 'lancer': {'rider': True}, 'horselord': {'rider': True}, 'outrider': {'rider': True},
          'grave_rider': {'rider': True}, 'dune_captain': {'rider': True}, 'dune_lancer': {'rider': True}, 'dune_outrider': {'rider': True},
          'wolf_rider': {'rider': True}, 'tusker': {'rider': True}, 'orcs_rider': {'rider': True}, 'wild_huntsman': {'rider': True},
          'centaur_archer': {'torso': True}, 'centaur_lancer': {'torso': True},
          'war_mammoth': {'load': True, 'tail': 0.15}, 'swamp_leviathan': {'load': True, 'tail_to': 0.3},
          'hydra': {'heads': 3}, 'basilisk': {'tail_to': 0.45}, 'raptor_rider': {'rider': True, 'rider_tail': True, 'arms': True, 'join': 4}}

# The arms of the riders, in the mesh's own units (the corners in NAME.msh.gz; -x is a rider's right):
#   weapon      the shoulder, elbow and wrist of the arm with the weapon in it
#   held        the two ends of what it holds: the butt and the point (none: empty-handed)
#   off         the shoulder, elbow and wrist of the other
#   shield      a line down the middle of the shield on that arm, if it bears one
#   seat        where the rider turns on its mount, if find_rider has that wrong (a mane, a cloak)
#   neck, top   where its head turns and the top of it, if its shoulders went with its head
#   front       what is further forward than this and no arm or weapon is its mount's (a mane, its neck under the hands)
#   body        lines along what is its body, or hangs from it, however near an arm it is, each with how far round it
#   rein        the same of what is its mount's: the rein in the hand that lets it go for a sword
# thick, shaft, fist, broad, trunk, deep and skull are how far round those lines each goes, as shares of the height
# (trunk and deep: of how far out its shoulders are).
ARMS = {
    'rider': {'weapon': ((9, 70, 40), (5.5, 61, 35), (4.5, 56.5, 43)), 'held': ((4.5, 47, 33), (4.5, 80, 81)),
              'off': ((31, 70, 42), (32, 61, 49), (21, 59, 58)), 'shield': ((12, 56, 59), (12, 67, 59))},
    'lancer': {'weapon': ((7, 61, 31), (5.5, 52, 34), (8, 58, 42)), 'held': ((8, 58, 40), (8, 87, 89)),
               'off': ((26.5, 61, 31), (28, 53, 30), (27, 50, 38)), 'shield': ((30.5, 54, 32), (32, 36, 30)), 'broad': 0.09},
    'horselord': {'weapon': ((20, 71, 40), (10, 71, 36), (4, 75, 36)), 'held': ((4, 77, 37), (15, 95, 52)),
                  'off': ((39, 70, 45), (41, 62, 47), (36, 55, 55)), 'seat': (30, 50.5, 45), 'neck': (30, 75, 44), 'top': (30, 84, 44),
                  'front': 57, 'body': (((22, 66, 34), (12, 58, 6), 0.05), ((16, 64, 30), (10, 55, 6), 0.05))},
    'outrider': {'weapon': ((8, 70, 47), (4, 64, 43), (4.5, 57, 52)),
                 'off': ((30, 70, 48), (30, 64, 53), (25, 59, 61)), 'seat': (19, 52, 46), 'neck': (19, 77, 46), 'top': (19, 87, 45), 'front': 62.5,
                 'body': (((33, 66, 42), (34, 55, 36), 0.04), ((7, 64, 36), (6, 56, 29), 0.04), ((8, 53, 46), (8, 53, 30), 0.03),
                          ((15, 85, 36), (29, 64, 35), 0.05)),
                 'rein': (((4.8, 57, 57), (5.5, 58.5, 61), 0.03), ((5.5, 58.5, 61), (6.3, 66, 66), 0.03), ((6.3, 66, 66), (8, 69, 73), 0.045))},
    'grave_rider': {'weapon': ((32, 73, 48), (34.5, 64, 53), (32, 61, 60)), 'held': ((31.5, 63.5, 43), (32, 70, 98)),
                    'off': ((13, 73, 48), (10, 64, 52), (14, 60, 60)), 'body': (((18, 72, 42), (18, 59, 41), 0.06), ((27, 72, 42), (27, 59, 41), 0.06))},
    'wolf_rider': {'weapon': ((39, 74, 57), (42.5, 66, 62), (36, 66, 74)), 'held': ((41, 52, 44), (24, 90, 116)),
                   'off': ((9, 76, 50), (9, 66, 47), (10, 56, 52)), 'seat': (26, 52, 60), 'neck': (26, 77, 62), 'top': (27, 89, 61), 'front': 68,
                   'body': (((36, 58, 64), (36, 55, 50), 0.045), ((33, 52, 47), (24, 52, 46), 0.03), ((36, 82, 60), (38, 76, 56), 0.03), ((16, 82, 56), (10, 79, 52), 0.03))},
    'tusker': {'weapon': ((36, 66, 30), (30, 61, 28), (27, 54, 27)), 'held': ((36, 46, 28), (14, 68, 30)),
               'off': ((60, 67, 41), (63, 63, 45), (59, 61, 51)), 'seat': (48, 46, 34), 'neck': (49, 70, 38), 'top': (49, 81, 36), 'skull': 0.055,
               'body': (((40, 73, 32), (36, 71, 30), 0.03), ((56, 73, 36), (60, 71, 36), 0.03))},
    'wild_huntsman': {'weapon': ((13, 76, 33), (9, 69, 32), (4, 64, 36)), 'held': ((4, 46, 2), (5, 97, 92)),
                      'off': ((36, 76, 35), (39, 69, 38), (35, 62, 49)), 'seat': (24, 54, 38), 'neck': (25, 82, 35), 'top': (25, 90, 35), 'skull': 0.06, 'front': 50,
                      'body': (((36, 68, 29), (33, 56, 29), 0.04), ((34, 58, 46), (32, 56, 38), 0.03), ((36, 84, 32), (30, 85, 28), 0.03))},
    'raptor_rider': {'weapon': ((15, 77, 60), (9, 68, 60), (10, 63.5, 64)), 'held': ((3, 50, 48), (28, 95, 107)),
                     'off': ((37, 76, 60), (38, 68, 63), (31, 64, 74)), 'seat': (26, 56.5, 62), 'body': (((36, 57, 68), (35, 57, 60), 0.03),)},
}
# the same riders in other colours
ARMS.update({'dune_captain': ARMS['horselord'], 'dune_lancer': ARMS['lancer'], 'dune_outrider': ARMS['outrider']})
# the Orcs' own rider is the tusker made smaller (scripts/restyle/orc_rider.py)
def _smaller(v, by): return tuple(_smaller(w, by) if isinstance(w, tuple) else w * by for w in v)
ARMS['orcs_rider'] = {k: _smaller(v, 0.88) if k in ('weapon', 'held', 'off', 'seat', 'neck', 'top') else
                      tuple((_smaller(a, 0.88), _smaller(b, 0.88), r) for a, b, r in v) if k == 'body' else v for k, v in ARMS['tusker'].items()}


def geodesic(mask, seeds):
    """rig-lowpoly.py's geodesic (steps from seeds through mask, 6 and 26 neighbours in turn; -1 outside or unreached),
    by the voxels at the front alone: the same answer, many times sooner on a model as big as a horse and its rider."""
    X, Y, Z = mask.shape
    m = np.zeros((X + 2, Y + 2, Z + 2), bool); m[1:-1, 1:-1, 1:-1] = mask
    sy, sx = Z + 2, (Y + 2) * (Z + 2)
    offs26 = np.array([dx * sx + dy * sy + dz for dx in (-1, 0, 1) for dy in (-1, 0, 1) for dz in (-1, 0, 1) if (dx, dy, dz) != (0, 0, 0)])
    offs6 = np.array([-sx, sx, -sy, sy, -1, 1])
    d = np.full(m.shape, -1, np.int32)
    flat, free = d.reshape(-1), m.reshape(-1).copy()
    s = np.zeros_like(m); s[1:-1, 1:-1, 1:-1] = seeds & mask
    front = np.flatnonzero(s.reshape(-1))
    flat[front] = 0; free[front] = False
    k = 0
    while len(front):
        k += 1
        c = (front[:, None] + (offs6 if k % 2 else offs26)[None, :]).reshape(-1)
        front = np.unique(c[free[c]])
        flat[front] = k; free[front] = False
    return d[1:-1, 1:-1, 1:-1]


def opened(B, r):
    """B without what is thinner than a ball of radius r: a spear, reins, a cloak, the corners of everything."""
    inside = ndi.distance_transform_edt(B) > r
    return (ndi.distance_transform_edt(~inside) <= r) & B


def find_rider(B, lo, h, hipz, shz, hints, say):
    """What sits on a beast's back, or stands on a centaur's shoulders: {'all': its voxels, 'head': its head's, 'seat':
    where it turns on the beast, 'neck': where its head turns, 'top': the top of its head, 'back': how far back it sits}.

    Its top is the highest thing over the back that is not thin. It is followed down from there slice by slice until
    its slice is the beast's own back (it has the hips and the shoulders in it): the slice above is where it sits. What
    is thick above that and in one piece with what was followed is its body; if that takes in the beast's head (hands
    on its neck), less is counted as thick until they part, and failing that each voxel goes with the nearer. A thin
    thing (a spear, a cloak, reins) is its own if it touches its body much more than the beast, and is shared out
    along its length if both hold it about as much. Its legs, under where it sits, stay the beast's: they grip it."""
    X, Y, Z = B.shape
    span = shz - hipz
    if hints.get('torso'): za, zb = int((hipz + shz) / 2), Z - 1
    else: za, zb = max(0, int(hipz - 0.1 * span)), min(Z - 1, int(shz + 0.1 * span))
    r0 = max(2, int(round(hints.get('thin', 0.022) * h)))
    found = None
    for r in range(r0, max(r0, int(0.05 * h)) + 1, 2):
        Bo = opened(B, r)
        ys = np.where(Bo[:, :, za:zb + 1].any((0, 2)))[0]
        if not len(ys): break
        yt = int(ys[-1])
        sl, sn = ndi.label(Bo[:, yt, :], structure=EIGHT)
        start = np.zeros((X, Z), bool); start[:, za:zb + 1] = Bo[:, yt, za:zb + 1]
        prev = sl == low.comp_at(sl, start)
        track = [(yt, prev)]
        seat = None
        for y in range(yt - 1, lo, -1):
            sl, sn = ndi.label(Bo[:, y, :], structure=EIGHT)
            i = low.comp_at(sl, ndi.binary_dilation(prev, EIGHT))
            if i == 0:
                # nothing under it (the tip of a horn, a crest that leans): what is nearest it in this slice, if near
                if sn == 0: continue
                gap = np.array(ndi.minimum(ndi.distance_transform_edt(~prev), sl, range(1, sn + 1)))
                if gap.min() > 0.06 * h: continue
                i = int(gap.argmin()) + 1
            m = sl == i
            zs = np.nonzero(m.any(0))[0]
            if zs.min() <= hipz and zs.max() >= shz:
                seat = y
                break
            track.append((y, m)); prev = m
        if seat is None or len(track) < 0.1 * h: continue
        above = Bo.copy(); above[:, :seat + 1, :] = False
        lab, n = ndi.label(above, structure=low.ALL26)
        top = np.zeros_like(Bo); top[:, yt, :] = track[0][1]
        # every piece the slices followed are in (a horn's tip can be a piece of its own)
        own = np.zeros_like(Bo)
        for y, m in track: own[:, y, :] = m
        hit = np.bincount(lab[own], minlength=n + 1); hit[0] = 0
        core = (hit >= 20)[lab]
        found = (r, Bo, yt, track, seat, top, core)
        # in one piece with its mount's head (its hands on the neck): again with less counted as body, until they part
        if hints.get('torso') or not core[:, :, min(Z - 1, int(shz + 0.3 * span)):].any(): break
    if found is None: raise ValueError('no rider found over its back')
    r, Bo, yt, track, seat, top, core = found
    front = np.zeros_like(core); front[:, :, min(Z - 1, int(shz + 0.3 * span)):] = True
    if not hints.get('torso') and (core & front).any():
        # still in one piece (it holds its mount round the neck): each voxel with the nearer through the piece, the
        # rider's own middle behind the shoulders or what is well in front of them
        own = np.zeros_like(core)
        for y, m in track: own[:, y, :int(shz)] = m[:, :int(shz)]
        d_his = geodesic(core, own & core)
        d_its = geodesic(core, front & core)
        core = core & (d_his >= 0) & ((d_its < 0) | (d_his <= d_its))
        say('parted from its mount\'s head')
    # the beast's own body: the biggest thick piece of the rest
    lab, n = ndi.label(Bo & ~core, structure=low.ALL26)
    mount = lab == int(np.bincount(lab.ravel())[1:].argmax()) + 1
    rest = B & ~core & ~mount
    lab, n = ndi.label(rest, structure=low.ALL26)
    by_rider = np.bincount(lab[ndi.binary_dilation(core, low.ALL26) & rest], minlength=n + 1)
    by_mount = np.bincount(lab[ndi.binary_dilation(mount, low.ALL26) & rest], minlength=n + 1)
    size = np.bincount(lab[rest], minlength=n + 1)
    apart = (by_rider == 0) & (by_mount == 0)
    his = (by_rider > 0) & (by_rider >= 4 * by_mount)
    its = ~his & ~apart & ((by_mount >= 4 * by_rider) | (by_rider == 0))
    his[0] = its[0] = apart[0] = False
    R = core | (his[lab] & rest)
    shared = ~his & ~its & ~apart
    shared[0] = False
    if shared.any():
        # a piece both hold about as much (a spear in the hand that rests on the boot, reins): each end with the
        # one it is nearer along the piece itself
        piece = shared[lab] & rest
        d_his = geodesic(piece, ndi.binary_dilation(core, low.ALL26) & piece)
        d_its = geodesic(piece, ndi.binary_dilation(mount, low.ALL26) & piece)
        R |= piece & (d_his >= 0) & ((d_its < 0) | (d_his <= d_its))
    if apart.any():
        # a piece that touches neither (a spear a hair off the hand that holds it): with the one that comes nearer it,
        # now that each has its arms, its cloak and its fur
        loose = apart[lab] & rest
        ids = np.nonzero(apart)[0]
        to_his = np.array(ndi.minimum(ndi.distance_transform_edt(~R), lab, ids))
        to_its = np.array(ndi.minimum(ndi.distance_transform_edt(~(B & ~R & ~loose)), lab, ids))
        mine = np.zeros(n + 1, bool); mine[ids] = to_his <= to_its
        R |= mine[lab] & rest
    # its head: over where it is thinnest between its top and its shoulders
    tall = yt - seat
    area = np.array([int(m.sum()) for y, m in track], float)
    area = ndi.median_filter(area, size=5, mode='nearest')
    down = yt - np.array([y for y, m in track])
    k = None
    for i in range(1, len(area) - 1):
        if down[i] < 0.08 * tall or down[i] > 0.4 * tall: continue
        below = area[i:i + max(2, int(0.2 * tall))]
        # thinner than the head over it and the shoulders under it
        if area[i] <= area[max(0, i - 3):i + 4].min() and area[i] < 0.85 * area[:i].max() and below.max() > 1.25 * area[i]:
            k = i
            break
    if k is None:
        # no neck to see (a hood, a mantle): its head is the top fifth of it
        k = int(np.argmin(np.abs(down - 0.22 * tall)))
    yn, mn = track[k]
    up = R.copy(); up[:, :yn, :] = False
    # what is over its neck, as far as it is nearer through itself to the neck than to anything else of the rider that
    # comes up beside the neck (a raised arm whose blade touches a horn, a shoulder guard, a banner's pole)
    off = ndi.distance_transform_edt(~mn)
    wide = np.sqrt(mn.sum() / np.pi)
    seeds = np.zeros_like(R); seeds[:, yn, :] = R[:, yn, :] & (off <= max(2.0, 0.25 * wide))
    d_neck = geodesic(up, seeds)
    seeds = np.zeros_like(R); seeds[:, yn, :] = R[:, yn, :] & (off > 0.6 * wide)
    d_else = geodesic(up, seeds) if seeds.any() else np.full(R.shape, -1)
    head = up & (d_neck >= 0) & ((d_else < 0) | (d_neck <= d_else))
    ys1, m1 = track[-1]
    sx, sz = low.centre(m1)
    nx, nz = low.centre(mn)
    tx, tz = low.centre(track[0][1])
    say(f'rider sits at {(seat - lo) / h:.2f} of the height, its neck at {(yn - lo) / h:.2f}, {int(R.sum() / max(1, B.sum()) * 100)}% of the body, thin under {r}')
    out = {'all': R, 'head': head, 'seat': np.array([sx, seat + 1.0, sz]), 'neck': np.array([nx, float(yn), nz]),
           'top': np.array([tx, float(yt), tz]), 'back': int(np.nonzero(m1.any(0))[0].min())}
    if hints.get('rider_tail'):
        # A rider with a tail of its own (a lizard's): what of it reaches furthest back behind its back, which is as
        # far back as its body goes between its neck and half way down to where it sits. It sits where its body
        # is, not its tail.
        torso = [m for y, m in track if yn - 0.5 * (yn - seat) <= y <= yn]
        back = min(int(np.nonzero(m.any(0))[0].min()) for m in torso)
        cut = back - max(1, int(0.01 * h))
        zz = np.arange(Z)[None, None, :]
        lab, n = ndi.label(R & ~head & (zz < cut), structure=low.ALL26)
        if n == 0: raise ValueError('no tail behind its rider')
        ends = np.array(ndi.minimum(np.broadcast_to(zz, R.shape), lab, range(1, n + 1)))
        tail = lab == int(ends.argmin()) + 1
        root = np.array([v.mean() for v in np.nonzero(tail & (zz >= cut - 3))], float)
        d = geodesic(tail, tail & (zz >= cut - 3))
        tip = np.array([v.mean() for v in np.nonzero(d >= max(1, d.max() - 2))], float)
        gx, gz = np.nonzero(m1[:, cut:])
        out.update(tail=tail, tail_root=root, tail_tip=tip, back=cut, seat=np.array([gx.mean(), seat + 1.0, cut + gz.mean()]))
        say(f'its own tail from {(back - int(ends.min())) / h:.2f} of the height behind its back')
    return out


def find_arms(name, R, head, seat, neck, h, say):
    """The arms of a rider (ARMS): each of its voxels (R) as the part it is of (a bone plus 1; 0 for what is its mount's
    after all), where each bone turns and ends, and the rein it lets go of. What lies close to the line of an arm, or
    of what it holds, is that; what lies close to its spine is its body; the rest goes with whichever it is nearest
    along itself (a shoulder guard, a pennant, an axe's head)."""
    spec = ARMS[name]
    at = lambda p: np.array(p, float) * S - 0.5
    if 'seat' in spec: seat = at(spec['seat'])
    if 'neck' in spec: neck = at(spec['neck'])
    grid = np.stack(np.nonzero(R), 1)
    def away(a, b):
        """How far each voxel is from the line from a to b."""
        d = b - a
        t = np.clip((grid - a) @ d / max(1e-9, d @ d), 0, 1)
        return np.linalg.norm(grid - a - t[:, None] * d, axis=1)
    J, near = {}, []
    thick = spec.get('thick', 0.045) * h
    for bones, key in (((RARM, RFORE, RWEAPON), 'weapon'), ((ROFF, ROFFORE), 'off')):
        shoulder, elbow, hand = (at(p) for p in spec[key])
        J[bones[0]] = (shoulder, elbow); J[bones[1]] = (elbow, hand)
        way = (elbow - shoulder) / np.linalg.norm(elbow - shoulder)
        # the upper arm, but not the body's side of the shoulder
        near.append((bones[0], np.where((grid - shoulder) @ way < -0.35 * thick, 1e9, away(shoulder, elbow)) / thick))
        near.append((bones[1], away(elbow, hand) / thick))
        if key == 'weapon':
            fist = np.linalg.norm(grid - hand, axis=1) / (spec.get('fist', 0.035) * h)
            if 'held' in spec:
                a, b = (at(p) for p in spec['held'])
                J[RWEAPON] = (hand, b)
                fist = np.minimum(fist, away(a, b) / (spec.get('shaft', 0.02) * h))
            else:
                J[RWEAPON] = (hand, hand + (hand - elbow) * 0.3)
            near.append((RWEAPON, fist * 0.7))
        elif 'shield' in spec:
            near.append((ROFFORE, away(*(at(p) for p in spec['shield'])) / (spec.get('broad', 0.03) * h)))
    # its spine, as broad as its shoulders leave it
    wide = spec.get('trunk', 0.72) * min(abs(J[k][0][0] - neck[0]) for k in (RARM, ROFF))
    deep = spec.get('deep', 0.9) * wide
    mid = seat + np.clip((grid[:, 1] - seat[1]) / max(1.0, neck[1] - seat[1]), 0, 1)[:, None] * (neck - seat)
    near.append((RIDER, np.sqrt(((grid[:, 0] - mid[:, 0]) / wide) ** 2 + ((grid[:, 2] - mid[:, 2]) / deep) ** 2)))
    for a, b, r in spec.get('body', ()): near.append((RIDER, 0.5 * away(at(a), at(b)) / (r * h)))
    for a, b, r in spec.get('rein', ()): near.append((len(NAMES) + 1, 0.5 * away(at(a), at(b)) / (r * h)))
    if 'neck' in spec:
        # its head over again: what is close to the line up from its neck, and over that
        top = at(spec['top'])
        near.append((RHEAD, np.where(grid[:, 1] < neck[1], 1e9, 0.5 * away(neck, top) / (spec.get('skull', 0.065) * h))))
        head = np.zeros_like(R)
        J[RIDER], J[RHEAD] = (seat, neck), (neck, top)
    score = np.stack([v for k, v in near])
    own = np.array([k for k, v in near])[score.argmin(0)]
    sure = score.min(0) <= 1
    if 'front' in spec:
        # further forward than it reaches, and no arm or weapon of its: its mount's
        own[(grid[:, 2] > at((0, 0, spec['front']))[2]) & ~(sure & np.isin(own, (RARM, RFORE, RWEAPON, ROFF, ROFFORE)))] = len(NAMES)
        sure |= own == len(NAMES)
    out = np.zeros(R.shape, np.uint8)
    reach = np.full(R.shape, 1 << 30, np.int64)
    free = R & ~head
    for k in sorted(set(own[sure])):
        seeds = np.zeros_like(R)
        g = grid[sure & (own == k)]
        seeds[g[:, 0], g[:, 1], g[:, 2]] = True
        d = geodesic(free, seeds & free)
        better = (d >= 0) & (d < reach)
        reach[better] = d[better]; out[better] = k + 1
    left = free & (out == 0)
    if left.any():
        # a piece in no touch with any of it: with what it is nearest
        near = ndi.distance_transform_edt(out == 0, return_indices=True)[1]
        g = np.nonzero(left)
        out[left] = out[near[0][g], near[1][g], near[2][g]]
    out[head] = RHEAD + 1
    rein = out == len(NAMES) + 2
    out[out > len(NAMES)] = 0
    say('arms ' + ' '.join(f'{NAMES[k]} {int((out == k + 1).sum() / S ** 3)}' for k in J))
    return out, J, rein


def find_load(B, lo, h, hipz, shz, hints, say):
    """What a beast carries on its back (a howdah, a cabin, and those who ride in it): {'all': its voxels, 'back': how
    far back it starts}.

    The beast's own body is the biggest thing left of it once everything thin is taken off (a howdah is walls, posts
    and a roof; those in it are small). Of what was taken off, the load is the piece that stands highest over its back
    between its hips and its shoulders, with every piece that is inside it or on it (its crew, who touch nothing, or
    stand on the back itself). Tusks, ears, a tail and the plates along a back are pieces of their own, and stay the
    beast's. It moves in one piece with the forequarters, and nothing of it bends (see export)."""
    X, Y, Z = B.shape
    span = shz - hipz
    r = max(2, int(round((0.03 if hints['load'] is True else hints['load']) * h)))
    Bo = opened(B, r)
    lab, n = ndi.label(Bo, structure=low.ALL26)
    if n == 0: raise ValueError('nothing of it is thick enough to be its body')
    own = lab == int(np.bincount(lab.ravel())[1:].argmax()) + 1
    # a hair's breadth off the body, so that what is left of its skin (the edges of its folds) joins nothing to anything
    skin = max(2, r // 5)
    rest = B & ~ndi.binary_dilation(own, low.ALL26, iterations=skin)
    lab, n = ndi.label(rest, structure=low.ALL26)
    # the highest of them over the back
    za, zb = max(0, int(hipz - 0.1 * span)), min(Z - 1, int(shz + 0.1 * span))
    over = rest.copy(); over[:, :, :za] = False; over[:, :, zb + 1:] = False
    over &= np.maximum.accumulate(own, axis=1)        # the body is under it
    ys = np.where(over.any((0, 2)))[0]
    if not len(ys): raise ValueError('nothing found on its back')
    seed = int(np.bincount(lab[:, int(ys[-1]), :][over[:, int(ys[-1]), :]]).argmax())
    gx, gy, gz = np.nonzero(lab == seed)
    box = (gx.min(), gx.max(), gy.min(), gz.min(), gz.max())
    # in it or on it: a piece whose middle is within the load's walls, and that comes up as high as its floor
    cents = np.array(ndi.center_of_mass(rest, lab, range(1, n + 1)))
    tops = np.array(ndi.maximum(np.broadcast_to(np.arange(Y)[None, :, None], rest.shape), lab, range(1, n + 1)))
    take = np.zeros(n + 1, bool)
    take[1:] = (cents[:, 0] >= box[0]) & (cents[:, 0] <= box[1]) & (cents[:, 2] >= box[3]) & (cents[:, 2] <= box[4]) & (tops >= box[2])
    take[seed] = True
    # and back down to the body it stands on
    load = ndi.binary_dilation(take[lab], low.ALL26, iterations=skin + 1, mask=B & ~own)
    zs = np.nonzero(B.any((0, 1)))[0]
    say(f'load from {(box[3] - zs[0]) / len(zs):.2f} to {(box[4] - zs[0]) / len(zs):.2f} of the length, '
        f'{int(load.sum() / max(1, B.sum()) * 100)}% of the body, {int(take.sum()) - 1} things in it, thin under {r}')
    return {'all': load, 'back': int(box[3])}


def find_necks(Bt, count, hints, say):
    """The necks of a beast with more heads than one (the hydra), each with its head, in Bt (its trunk without its tail).

    They are what stands on its back from the level where that parts into as many as it has heads (a spike of its back
    is much smaller, and stays on it). Each is measured along itself from where it stands. Its head is what is beyond
    the last of its thinnest stretch (or BEASTS' `head` share of its length), turning where the neck goes into it, and
    its nose the front of that. The neck is two bones of the same length along it, so that it bends in the middle
    as a snake's does when it draws back to strike. The one in the middle comes first, then that on the -x side.
    """
    X, Y, Z = Bt.shape
    y = int(np.argmax(Bt.sum((0, 2))))
    while True:
        if y >= Y: raise ValueError(f'its back does not part into {count} necks')
        sl, sn = ndi.label(Bt[:, y, :], structure=EIGHT)
        sz = np.sort(np.bincount(sl.ravel())[1:])[::-1]
        if len(sz) >= count and sz[count - 1] >= 0.3 * sz[0]: break
        y += 1
    above = Bt.copy(); above[:, :y, :] = False
    lab, n = ndi.label(above, structure=low.ALL26)
    sizes = np.bincount(lab.ravel()); sizes[0] = 0
    ids = [int(i) for i in np.argsort(-sizes)[:count]]
    if sizes[ids[-1]] < 0.2 * sizes[ids[0]]: raise ValueError(f'{count} necks do not stand on its back')
    xs = np.where(Bt.any((1, 2)))[0]
    cx = (xs[0] + xs[-1]) / 2
    zz = np.arange(Z)[None, None, :]
    middle = lambda mask: np.array([v.mean() for v in np.nonzero(mask)], float)
    found = []
    for i in ids:
        m = lab == i
        base = m.copy(); base[:, y + 2:, :] = False
        d = geodesic(m, base)
        far = int(d.max())
        # how thick it is along itself, three steps at a time
        thick = np.bincount(d[m] // 3, minlength=far // 3 + 1).astype(float)
        a, b = int(0.3 * len(thick)), int(0.8 * len(thick))
        if 'head' in hints: d_head = hints['head'] * far
        else: d_head = 3.0 * (a + int(np.nonzero(thick[a:b + 1] <= 1.15 * thick[a:b + 1].min())[0].max()) + 1)
        d_mid = d_head / 2
        ring = lambda at: middle(m & (np.abs(d - at) <= 1.5))
        head = m & (d >= d_head)
        zf = int(np.where(head.any((0, 1)))[0].max())
        found.append({'all': m, 'low': m & (d < d_mid), 'up': m & (d >= d_mid) & (d < d_head), 'head': head,
                      'base': middle(base), 'mid': ring(d_mid), 'skull': ring(d_head), 'nose': middle(head & (zz >= zf - 2))})
    # the middle one first: how far each stands from the middle, in tenths of the width, then from -x to +x
    found.sort(key=lambda nk: (round(abs(nk['base'][0] - cx) / (0.1 * (xs[-1] - xs[0] + 1))), nk['base'][0]))
    say('necks from %.2f: ' % (y / Y) + ', '.join(
        'at x %+.2f head from %.2f' % ((nk['base'][0] - cx) / (xs[-1] - xs[0] + 1), np.linalg.norm(nk['skull'] - nk['base']) /
                                      max(1.0, np.linalg.norm(nk['nose'] - nk['base']))) for nk in found))
    return found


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

    # --- The feet: the four things standing on the ground, one in each quarter (two, one a side, for one with arms).
    arms = bool(hints.get('arms'))
    stands = 2 if arms else 4
    slab = F[:, lo:lo + max(2, int(0.05 * h)) + 1, :].any(1)
    fl, fn = ndi.label(slab, structure=EIGHT)
    if fn < stands: raise ValueError(f'{fn} things on the ground, not {"two" if arms else "four"} feet')
    areas = np.array(ndi.sum(slab, fl, range(1, fn + 1)))
    cents = np.array(ndi.center_of_mass(slab, fl, range(1, fn + 1)))
    big = [i for i in np.argsort(-areas) if areas[i] >= 0.2 * np.sort(areas)[-stands]][:8]
    # front and back: either side of the widest gap along the model between them
    order = sorted(big, key=lambda i: cents[i][1])
    gaps = [cents[order[k + 1]][1] - cents[order[k]][1] for k in range(len(order) - 1)]
    split = (cents[order[int(np.argmax(gaps))]][1] + cents[order[int(np.argmax(gaps)) + 1]][1]) / 2 if gaps else 0.0
    cx = float(np.mean([cents[i][0] for i in big]))
    feet = {}
    for (front, side), (up, lowr) in zip(((1, -1), (1, 1), (0, -1), (0, 1)), LEGS):
        if arms and front: continue
        best = None
        for i in big:
            if (not arms and (cents[i][1] > split) != bool(front)) or (cents[i][0] - cx) * side <= 0: continue
            if best is None or areas[i] > areas[best]: best = i
        if best is None: raise ValueError(f'no foot found for {NAMES[up]}')
        feet[up] = fl == best + 1
    # the front of its toes: an arm hangs in front of them
    toes = max(int(np.nonzero(m)[1].max()) for m in feet.values())

    # --- Each leg, followed up from its foot until it joins the body.
    prev = dict(feet)
    seen = {k: [] for k in (FUL, FUR, HUL, HUR)}       # (y, mask) of each slice of each leg
    size = {k: [] for k in seen}
    began = {k: lo for k in feet}      # the level each starts at: the ground, or an arm's claws
    done = {}
    for y in range(lo, top + 1):
        sl, sn = ndi.label(F[:, y, :], structure=EIGHT)
        ids = {}
        for k in prev:
            if k in done: continue
            ids[k] = low.comp_at(sl, ndi.binary_dilation(prev[k], EIGHT))
        if arms and y - lo > 0.08 * h:
            # An arm starts at the lowest thing in front of its toes that is no leg, on each side; what its other
            # claws leave beside that goes with it afterwards, as a scrap of it.
            for side, up in ((-1, FUL), (1, FUR)):
                if up in prev: continue
                best = None
                for i in range(1, sn + 1):
                    if i in ids.values(): continue
                    gx, gz = np.nonzero(sl == i)
                    if gz.mean() <= toes or (gx.mean() - cx) * side <= 0 or len(gx) < 4: continue
                    if best is None or len(gx) > best[0]: best = (len(gx), i)
                if best is not None:
                    prev[up] = sl == best[1]; ids[up] = best[1]; began[up] = y
        for k, i in ids.items():
            if i == 0:
                if y - began[k] <= 0.06 * h: continue
                done[k] = y
                continue
            m = sl == i
            a = int(m.sum())
            shared = any(j != k and ids[j] == i for j in ids)
            # an arm starts as thin as its claws: it has joined the body when it is much more than it has ever been
            arm = arms and k in (FUL, FUR)
            grown = len(size[k]) > 4 and y - began[k] > (0.08 if arm else 0.15) * h and a > hints.get('join', 2.2) * (max(size[k]) if arm else np.median(size[k]))
            if (shared and y - began[k] > 0.1 * h) or grown:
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
    for k in seen:
        if k not in prev: raise ValueError(f'no arm found for {NAMES[k]}')
        if len(seen[k]) < (0.06 if k not in feet else 0.12) * h: raise ValueError(f'{NAMES[k]} is only {len(seen[k])} slices high')
    body_top = np.where(F.any(1), F.shape[1] - 1 - np.argmax(F[:, ::-1, :], axis=1), -1)  # highest solid y of each column

    leg = np.zeros(F.shape, np.uint8)
    for (up, lowr), front in zip(LEGS, (True, True, False, False)):
        ytop, mtop = seen[up][-1]
        track = np.array([(low.centre(m)[0], y, low.centre(m)[1]) for y, m in seen[up]])
        # the foot: on the ground under where the leg is thinnest over its paw or hoof, not out at its toes
        low_part = max(3, int(0.3 * len(size[up])))
        thin = 1 + int(np.argmin(size[up][1:low_part]))
        foot = np.array([track[thin][0], lo, track[thin][2]], float)
        # an arm ends at its claws, where they hang
        if up not in feet: foot = track[0].astype(float)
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
        if front and not arms and away[2] < 0.02 * n:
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
    hipz = (J[HUL][0][2] + J[HUR][0][2]) / 2
    shz = (J[FUL][0][2] + J[FUR][0][2]) / 2
    hipy = (J[HUL][0][1] + J[HUR][0][1]) / 2
    if shz - hipz < 0.15 * length: raise ValueError('its hips and shoulders are not apart')

    # --- Its rider, or a centaur's own body from the waist up: taken off before the beast's tail, neck and head are found.
    rider = None
    whole = B
    if hints.get('rider') or hints.get('torso'):
        rider = find_rider(B, lo, h, hipz, shz, hints, say)
        if name in ARMS:
            # and its arms and what is in its hands, told from its body
            rider['parts'], rider['joints'], rider['rein'] = find_arms(name, rider['all'], rider['head'], rider['seat'], rider['neck'], h, say)
            rider['all'] = rider['parts'] > 0
            if RIDER in rider['joints']: rider['seat'], rider['neck'], rider['top'] = (rider['joints'][k][e] for k, e in ((RIDER, 0), (RHEAD, 0), (RHEAD, 1)))
        B = B & ~rider['all']
    # What it carries on its back: taken off the same way, and its trunk is as thick as it is without it.
    load = None
    if hints.get('load'):
        load = find_load(B, lo, h, hipz, shz, hints, say)
        B = B & ~load['all']
        whole = B

    # scraps of the legs' slices left behind (a tuft, a claw) go with the leg they touch
    lab, n = ndi.label(B, structure=low.ALL26)
    if n > 1:
        sizes = np.bincount(lab.ravel()); sizes[0] = 0
        main = int(sizes.argmax())
        off, near = ndi.distance_transform_edt(P == 0, return_indices=True)
        for i in range(1, n + 1):
            if i == main or sizes[i] > 0.02 * sizes[main]: continue
            m = lab == i
            gx, gy, gz = np.nonzero(m)
            # under a rider, only what is at a leg: a scrap by its hand goes with the trunk it is over
            if rider is not None and off[gx, gy, gz].min() > 3: continue
            P[m] = P[near[0][gx, gy, gz], near[1][gx, gy, gz], near[2][gx, gy, gz]]
            B[m] = False


    # --- The tail: from behind, what there is before the trunk is thick.
    area = B.sum((0, 1)).astype(float)
    ref = float(np.median(whole.sum((0, 1))[int(hipz):int(shz) + 1]))   # with its rider on: as thick as it looks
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
            d = geodesic(tail, touch)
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
    D = geodesic(Bt, seeds)
    def at_z(z):
        v = D[:, :, int(z)][Bt[:, :, int(z)]]
        return float(np.median(v)) if len(v) else float(z - zb)
    reach = D >= 0
    zz = np.arange(Z)[None, None, :]
    torso = bool(hints.get('torso'))
    zw = int(round((hipz + shz) / 2))
    if rider is not None and not torso:
        # the back bends behind where the rider sits, as a horse's does, so the rider is on the forequarters alone
        zw = int(round(min(zw, max(hipz + 0.2 * (shz - hipz), rider['back'] - 1))))
    if load is not None:
        # and behind what it carries, which stands on the forequarters
        zw = int(round(min(zw, max(hipz + 0.2 * (shz - hipz), load['back'] - 1))))
    necks = find_necks(Bt, int(hints['heads']), hints, say) if hints.get('heads', 1) > 1 else None
    if torso:
        trunk = reach
    elif necks:
        trunk = reach.copy()
        for nk, (lower, upper, skull) in zip(necks, NECKS):
            trunk &= ~nk['all']
            P[nk['low']] = lower + 1
            P[nk['up']] = upper + 1
            P[nk['head']] = skull + 1
            J[lower] = (nk['base'], nk['mid']); J[upper] = (nk['mid'], nk['skull']); J[skull] = (nk['skull'], nk['nose'])
    else:
        front_edge = max(np.nonzero(seen[k][-1][1])[1].max() for k in (FUL, FUR))
        d_neck = at_z(min(front_edge, z1)) + hints.get('neck', 0.02) * length
        if 'yoke' in hints:
            y0, y1 = (int(round(z0 + f * length)) for f in hints['yoke'][:2])
            d_neck = at_z(y1 + 1)
        # the nose: the front of it, under its horns if those reach further
        under = Bt & (np.arange(Y)[None, :, None] <= lo + hints.get('nose_under', 1.0) * h)
        zn = int(np.where(under.any((0, 1)))[0].max())
        nose_m = under & (np.arange(Z)[None, None, :] >= zn - 2)
        d_nose = float(np.median(D[nose_m]))
        nose = np.array([v.mean() for v in np.nonzero(nose_m)], float)
        span = d_nose - d_neck
        if span < 0.08 * length: raise ValueError('no room for a head in front of its forelegs')
        d_head = d_neck + hints.get('head', 0.4) * span
        P[reach & (D >= d_head)] = HEAD + 1
        P[reach & (D >= d_neck) & (D < d_head)] = NECK + 1
        trunk = reach & (D < d_neck)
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
    if torso:
        # a centaur: its body from the waist up is its neck, and turns where it stands on its shoulders
        neck, head = rider['seat'], rider['neck']
        zf = int(np.where(rider['head'].any((0, 1)))[0].max())
        nose = middle(rider['head'] & (zz >= zf - 2))
        P[rider['all']] = NECK + 1
        P[rider['head']] = HEAD + 1
    elif necks:
        # its forequarters reach to where the neck in the middle stands on them
        neck = necks[0]['base']
    else:
        ring = reach & (np.abs(D - d_neck) <= 1.5)
        neck = middle(ring)
        ring = reach & (np.abs(D - d_head) <= 1.5)
        head = middle(ring)
        if rider is not None:
            P[rider['all']] = RIDER + 1
            P[rider['head']] = RHEAD + 1
            if 'parts' in rider:
                P[rider['all']] = rider['parts'][rider['all']]
                P[rider['rein']] = FORE + 1
                J.update(rider['joints'])
            J[RIDER] = (rider['seat'], rider['neck'])
            J[RHEAD] = (rider['neck'], rider['top'])
            if 'tail' in rider:
                P[rider['tail']] = RTAIL + 1
                J[RTAIL] = (rider['tail_root'], rider['tail_tip'])
    gx, gy = np.nonzero(Bt[:, :, zw])
    # the back bends about a line nearer the spine than the belly
    waist = np.array([gx.mean(), gy.mean() + 0.25 * (gy.max() - gy.mean()), zw], float)
    pelvis = np.array([(J[HUL][0][0] + J[HUR][0][0]) / 2, hipy, hipz], float)
    J[HIND] = (pelvis, waist)
    J[FORE] = (waist, neck)
    if not necks:
        J[NECK] = (neck, head)
        J[HEAD] = (head, nose)
    info = {'height': h, 'length': length, 'lo': lo, 'has_tail': has_tail, 'above': MANY if necks else PARENT}
    if 'yoke' in hints:
        lies = Bt & (zz >= y0) & (zz <= y1) & (np.arange(Y)[None, :, None] <= lo + hints['yoke'][2] * h)
        P[lies] = FORE + 1
        info['stiff'] = lies & (D - at_z((y0 + y1) / 2) > 3) | lies & ~reach
    if rider is not None and 'rein' in rider and rider['rein'].any(): info['rein'] = ndi.binary_dilation(rider['rein'], low.ALL26, iterations=4) & ~np.isin(P, (RFORE + 1, RWEAPON + 1))
    if load is not None:
        P[load['all']] = FORE + 1
        # its triangles are those on it: just inside it, or a hair off it, and not in the beast
        info['stiff'] = ndi.binary_dilation(load['all'], low.ALL26) & ~(F & ~load['all'])
    return F, P, J, info, cells


def tri_parts(T, P, near, count=len(NAMES)):
    """The bone (plus 1) of each triangle: of the labelled fine voxel nearest a point just inside its middle; scraps go with what is round them.
    (count: how many bones there are, for a tool with bones of its own: rig-crawler.py.)"""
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
        most = np.zeros(count + 2)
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


def inside(T, mask):
    """The triangles of T that are of the fine voxels of mask: a point just inside each one's middle is in it (as tri_parts looks)."""
    mid = T.mean(1)
    nrm = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0])
    nrm = nrm / np.maximum(np.linalg.norm(nrm, axis=1, keepdims=True), 1e-9)
    q = np.clip(np.floor((mid - nrm * (0.6 / S)) * S).astype(int), 0, np.array(mask.shape) - 1)
    return mask[q[:, 0], q[:, 1], q[:, 2]]


def weights(T, part, inv, J, say, above=PARENT, names=NAMES):
    """How far each corner follows its part's parent (0..1): 1 where the two meet at their joint, falling away along the surface.
    (above, names: the bones and what is above each, for a tool with bones of its own: rig-crawler.py.)"""
    n = len(T)
    nv = int(inv.max()) + 1
    pos = np.zeros((nv, 3)); pos[inv.reshape(-1)] = T.reshape(-1, 3)
    W = np.zeros((n, 3))
    used = {}
    for p in range(len(names)):
        used[p] = np.zeros(nv, bool); used[p][inv[part == p + 1].reshape(-1)] = True
    def geo(tris, seeds):
        e = np.concatenate([inv[tris][:, [0, 1]], inv[tris][:, [1, 2]], inv[tris][:, [2, 0]]])
        l = np.linalg.norm(pos[e[:, 0]] - pos[e[:, 1]], axis=1)
        g = coo_matrix((np.concatenate([l, l]) + 1e-9, (np.concatenate([e[:, 0], e[:, 1]]), np.concatenate([e[:, 1], e[:, 0]]))), shape=(nv, nv)).tocsr()
        return dijkstra(g, directed=False, indices=np.nonzero(seeds)[0], min_only=True)
    radius, pins = {}, {}
    for child, (parent, soft) in above.items():
        if child not in J or not used[child].any(): continue
        shared = used[child] & used[parent]
        if names is NAMES and child == RIDER:
            # wherever it meets its mount, not its forequarters alone: a coat's hem on the croup goes with the mount too
            for p in range(len(names)):
                if p not in (RIDER, RHEAD): shared |= used[child] & used[p]
        if shared.sum() < 3: say(f'{names[child]}: no seam'); continue
        pj = (np.array(J[child][0]) + 0.5) / S
        d = np.linalg.norm(pos - pj, axis=1)
        radius[child] = float(np.median(d[shared])); pins[child] = shared
    for child, pin in pins.items():
        parent, soft = above[child]
        tris = part == child + 1
        g = geo(tris, pin)
        # not past the middle of the bone, or a short one would never be all its own
        reach = max(1.0, min(soft * radius[child], 0.55 * float(np.linalg.norm(np.array(J[child][1]) - np.array(J[child][0]))) / S))
        w = np.clip(1 - g / reach, 0, 1)
        w = w * w * (3 - 2 * w)
        # none where its own children are fixed to it: they follow it as it stands
        kids = np.zeros(nv, bool)
        for c2, (p2, s2) in above.items():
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
        man = f'{LOW}/{name}_man{suffix}.msh.gz'
        if 'torso' in BEASTS.get(name, {}) and os.path.exists(man):
            # its own body is a model by itself too (restyle/centaurs.py), whose triangles are the last of its own: all of
            # those are that, its breast down inside the beast's too, and nothing else is, so that it can be left out
            own = np.arange(len(part)) >= len(part) - len(low.loadmesh(man)[0])
            part[own & ~np.isin(part, (NECK + 1, HEAD + 1))] = NECK + 1
            part[~own & np.isin(part, (NECK + 1, HEAD + 1))] = FORE + 1
        # too small a scrap to be kept apart but for being known: the rein out of the hand that leaves it
        if 'rein' in info: part[inside(T, info['rein']) | (part == RWEAPON + 1) & (T.mean(1)[:, 2] * S > J[RWEAPON][0][2] + 0.07 * info['height'])] = FORE + 1
        W, radius = weights(T, part, inv, J, notes.append, info['above'])
        if 'stiff' in info:
            # what it carries bends nowhere: its walls would lean where they come down by the joint in its back
            W[inside(T, info['stiff'])] = 0
        meshes.append((part, W))
    f = lambda p: tuple((np.array(p, float) + 0.5) / S)
    bones = [k for k in range(len(NAMES)) if k in J]
    b = bytearray(b'RIGB')
    b += struct.pack('<i', 1)
    b += struct.pack('<ff', info['height'] / S, info['length'] / S)
    b += struct.pack('<i', len(bones))
    for k in bones:
        parent = info['above'][k][0] if k in info['above'] else -1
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
         HUL: (60, 190, 60), HLL: (190, 240, 90), HUR: (20, 130, 20), HLR: (140, 190, 40),
         RIDER: (250, 220, 60), RHEAD: (230, 70, 60),
         NECKUP: (210, 180, 255), NECK2: (150, 90, 220), NECK2UP: (200, 160, 245), HEAD2: (255, 110, 170),
         NECK3: (120, 70, 190), NECK3UP: (185, 150, 235), HEAD3: (235, 90, 150), RTAIL: (200, 160, 30),
         RARM: (255, 60, 30), RFORE: (255, 150, 60), RWEAPON: (60, 255, 200), ROFF: (40, 90, 255), ROFFORE: (110, 200, 255)}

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
