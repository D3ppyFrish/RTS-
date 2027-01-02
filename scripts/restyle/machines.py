#!/usr/bin/env python3
"""The siege engines, built as they would be: every beam, plank, wheel, rope and chain a piece of its own, put together
into parts that move. The catapult's arm turns in its bundle of twisted rope and is wound back by a windlass; the
battering ram's log swings on its chains; the siege tower's storeys slide up out of one another and its bridge comes
down on ropes; all of them roll on wheels that turn (game/scripts/Detail/DetailedUnits.Machines.cs moves them).

A model is made of convex pieces (`Kit.hull`: a beam, a plank, a wheel's spoke, a stone), each in a flat colour with a
little of its own shade on every face, at the low-poly units' scale: 32 units a block, x across, y up from the ground,
z to the front, the middle of the unit at x = z = 0. Its crew are drawn by the game beside it, so everything they lay
their hands on is at the height of a man's, about 62 units tall.

Writes to game/models/lowpoly, as scripts/voxel-lowpoly.py does:
  NAME.msh.gz, NAME_lite.msh.gz   the triangles close up and in the middle distance (fewer sides, no bevels), MSHC;
  NAME.vox.gz                     the same in voxels, for far away, VOXC;
  NAME.machine.gz                 its parts, in the layout of scripts/rig-crawler.py's rigs ("RIGM"): what each is
                                  (KINDS), the part that carries it, the point it turns about and its far end, then
                                  the part of every voxel and every triangle.

Usage: python3 -B scripts/restyle/machines.py [NAME ...] [--preview=OUT.png]   (default: every machine; needs numpy, scipy)
"""
import gzip
import math
import os
import struct
import sys

import numpy as np
from scipy.spatial import ConvexHull

LOW = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models', 'lowpoly'))

KINDS = ['frame', 'wheel', 'arm', 'stone', 'drum', 'rope', 'log', 'chain', 'storey', 'bridge', 'flag', 'load']
FRAME, WHEEL, ARM, STONE_, DRUM, ROPE_, LOG, CHAIN, STOREY, BRIDGE, FLAG, LOAD = range(len(KINDS))

BEAM, BEAM_D, BEAM_L = (138, 96, 56), (108, 74, 44), (164, 118, 72)
PLANK, PLANK_D, PLANK_L = (166, 121, 75), (138, 98, 60), (190, 146, 96)
IRON, IRON_D, IRON_L = (112, 116, 128), (82, 85, 95), (152, 157, 168)
ROPE, ROPE_D = (190, 160, 106), (146, 118, 74)
WICKER, WICKER_D, WICKER_L = (184, 140, 84), (164, 121, 70), (199, 156, 98)
LEATHER, LEATHER_D = (112, 72, 42), (80, 52, 32)
HIDE = [(156, 118, 80), (138, 101, 66), (172, 134, 95), (122, 88, 58), (148, 126, 98)]
STONE, STONE_D, STONE_L = (136, 132, 124), (108, 104, 98), (164, 160, 150)
BONE = (222, 210, 184)
TEAM, TEAM_D, TEAM_DD = 'team', 'team_d', 'team_dd'
SHADE = {TEAM: 255, TEAM_D: 205, TEAM_DD: 160}


def unpushed(col, share=0.85):
    """What to write for a colour to look as it is given: the game pushes a unit's colours richer and apart
    (DetailShader's pop), which on this much bare timber turns brown to red."""
    want = np.clip(np.asarray(col, float) / 255, 0, 1)
    mid = (want - 0.5) / 1.35 + 0.45
    grey = mid @ (0.299, 0.587, 0.114)
    got = mid
    for _ in range(12):                                     # the push depends on how rich the colour is: a few rounds find it
        t = np.clip((got.max() - got.min() - 0.12) / 0.23, 0, 1)
        got = grey + (mid - grey) / (1 + 0.5 * t * t * (3 - 2 * t))
    return tuple(int(v) for v in np.clip(np.round((want + (got - want) * share) * 255), 0, 255))


class Kit:
    """A machine being put together: its parts, and the pieces of each. `lod` 0 is close up, 1 the middle distance."""

    def __init__(self, lod=0, seed=1):
        self.lod = lod
        self.rng = np.random.default_rng(seed)
        self.parts = []                 # (kind, above, joint, end)
        self.tris, self.cols, self.of = [], [], []
        self.solid = []                 # (part, planes, lo, hi, colour): the pieces, for the voxels

    def part(self, kind, above, joint, end):
        self.parts.append((kind, above, tuple(map(float, joint)), tuple(map(float, end))))
        self.at = len(self.parts) - 1
        return self.at

    def on(self, part):
        """The pieces that follow go on this part."""
        self.at = part

    def shade(self, col, f):
        if isinstance(col, str): return (int(np.clip(SHADE[col] * f, 60, 255)), 0, 0, 0)
        return unpushed(np.array(col) * f) + (255,)

    def hull(self, pts, col, jitter=0.06, face=0.035):
        """The convex piece round these points."""
        pts = np.asarray(pts, float)
        h = ConvexHull(pts)
        tone = 1 + jitter * self.rng.uniform(-1, 1)
        faces = {}
        for s, e in zip(h.simplices, h.equations):
            a, b, c = pts[s]
            n = np.cross(b - a, c - a)
            if n @ e[:3] < 0: a, b, c = a, c, b
            key = tuple(np.round(e, 2))
            if key not in faces: faces[key] = tone * (1 + face * self.rng.uniform(-1, 1))
            self.tris.append((a, b, c)); self.cols.append(self.shade(col, faces[key])); self.of.append(self.at)
        self.solid.append((self.at, np.unique(np.round(h.equations, 4), axis=0), pts.min(0), pts.max(0), self.shade(col, round(tone * 20) / 20)))

    def box(self, x0, y0, z0, x1, y1, z1, col, bevel=0.0, **kw):
        lo, hi = np.array((x0, y0, z0), float), np.array((x1, y1, z1), float)
        lo, hi = np.minimum(lo, hi), np.maximum(lo, hi)
        self.hull(corners(lo, hi, bevel if self.lod == 0 else 0), col, **kw)

    def beam(self, a, b, w, h, col, w2=None, h2=None, bevel=0.0, up=(0, 1, 0), **kw):
        """A squared beam from a to b, w across and h deep (w2 and h2 at its far end)."""
        a, b = np.array(a, float), np.array(b, float)
        f = (b - a) / np.linalg.norm(b - a)
        side = np.cross(f, up)
        if np.linalg.norm(side) < 1e-3: side = np.cross(f, (1, 0, 0))
        side /= np.linalg.norm(side)
        over = np.cross(side, f)
        w2, h2 = w if w2 is None else w2, h if h2 is None else h2
        pts = []
        cut = bevel if self.lod == 0 else 0
        for at, ww, hh in ((a, w, h), (b, w2, h2)):
            for i, j in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                if cut:
                    pts += [at + side * i * (ww / 2 - cut) + over * j * hh / 2, at + side * i * ww / 2 + over * j * (hh / 2 - cut)]
                else: pts.append(at + side * i * ww / 2 + over * j * hh / 2)
        self.hull(pts, col, **kw)

    def rod(self, a, b, r, col, sides=8, r2=None, turn=0.5, **kw):
        """A round piece from a to b."""
        a, b = np.array(a, float), np.array(b, float)
        f = (b - a) / np.linalg.norm(b - a)
        side = np.cross(f, (0, 1, 0))
        if np.linalg.norm(side) < 1e-3: side = np.array((1.0, 0, 0))
        side /= np.linalg.norm(side)
        over = np.cross(side, f)
        n = sides if self.lod == 0 else max(4, sides * 2 // 3)
        pts = []
        for at, rr in ((a, r), (b, r if r2 is None else r2)):
            for k in range(n):
                t = (k + turn) * 2 * math.pi / n
                pts.append(at + (side * math.cos(t) + over * math.sin(t)) * rr)
        self.hull(pts, col, **kw)

    def ring(self, c, axis, r0, r1, half, col, n=14, turn=0.0, **kw):
        """A hoop round `axis` (0, 1 or 2) through c: from r0 out to r1, half as wide either way."""
        n = n if self.lod == 0 else max(8, n * 2 // 3)
        u, v = [(1, 2), (2, 0), (0, 1)][axis]
        for k in range(n):
            pts = []
            for t in (k + turn, k + 1 + turn):
                t = t * 2 * math.pi / n
                for r in (r0, r1):
                    for s in (-half, half):
                        p = np.array(c, float)
                        p[axis] += s; p[u] += r * math.cos(t); p[v] += r * math.sin(t)
                        pts.append(p)
            self.hull(pts, col, **kw)

    def blob(self, c, r, col, n=22, lump=0.16, squash=(1, 1, 1), **kw):
        """A lump of stone."""
        n = n if self.lod == 0 else max(8, n // 2)
        pts = []
        for k in range(n):
            y = 1 - 2 * (k + 0.5) / n
            t = k * 2.39996
            d = math.sqrt(1 - y * y)
            pts.append(np.array(c) + np.array((d * math.cos(t), y, d * math.sin(t))) * squash * r * (1 - lump * self.rng.random()))
        self.hull(pts, col, **{'jitter': 0.08, 'face': 0.05, **kw})

    def cord(self, a, b, r, col=ROPE, dark=ROPE_D, turns=6.0, sides=5):
        """A rope from a to b, its lay showing as lengths of two tones."""
        a, b = np.array(a, float), np.array(b, float)
        n = max(1, int(round(np.linalg.norm(b - a) / turns))) if self.lod == 0 else 1
        for k in range(n):
            self.rod(a + (b - a) * k / n, a + (b - a) * (k + 1) / n, r, dark if k % 2 else col, sides=sides, jitter=0.03)

    def links(self, a, b, r, col=IRON, dark=IRON_D):
        """A chain from a to b: flat links, every other one turned across."""
        a, b = np.array(a, float), np.array(b, float)
        n = max(2, int(round(np.linalg.norm(b - a) / (3.4 * r)))) if self.lod == 0 else 2
        for k in range(n):
            p, q = a + (b - a) * (k - 0.12) / n, a + (b - a) * (k + 1.12) / n
            wide, thin = 2 * r, 0.8 * r
            self.beam(p, q, *((wide, thin) if k % 2 else (thin, wide)), dark if k % 2 else col, up=(0, 0, 1), jitter=0.04)

    def wheel(self, frame, x0, x1, y, z, r, spokes=8):
        """A spoked wheel between x0 and x1 across: an iron tyre with its nails, a wooden rim, spokes and an iron hub."""
        w = self.part(WHEEL, frame, ((x0 + x1) / 2, y, z), ((x0 + x1) / 2, y + r, z))
        xm, half = (x0 + x1) / 2, abs(x1 - x0) / 2
        c = (xm, y, z)
        self.ring(c, 0, r * 0.90, r, half, IRON_D, n=14, jitter=0.05)
        self.ring(c, 0, r * 0.68, r * 0.91, half * 0.82, PLANK_D, n=14, jitter=0.10)
        if self.lod == 0:
            for k in range(7):                                                  # the tyre's nails: they show it turning
                t = (k + 0.25) * 2 * math.pi / 7
                p = np.array((xm, y + math.cos(t) * r * 0.80, z + math.sin(t) * r * 0.80))
                self.rod(p - (half * 0.98, 0, 0), p + (half * 0.98, 0, 0), r * 0.055, IRON_L, sides=4)
        for k in range(spokes // 2):
            t = k * 2 * math.pi / spokes
            d = np.array((0, math.cos(t), math.sin(t))) * r * 0.74
            col = PLANK_L if k == 0 else BEAM                                    # one pair paler than the rest
            self.beam(np.array(c) - d, np.array(c) + d, half * 0.9, r * 0.17, col, up=(1, 0, 0), jitter=0.05)
        self.rod((x0 - 0.6 * np.sign(x1 - x0), y, z), (x1 + 0.9 * np.sign(x1 - x0), y, z), r * 0.24, IRON, sides=8, r2=r * 0.17)
        return w


def corners(lo, hi, cut):
    pts = []
    for i in (0, 1):
        for j in (0, 1):
            for k in (0, 1):
                p = np.array((hi[0] if i else lo[0], hi[1] if j else lo[1], hi[2] if k else lo[2]))
                s = np.array((-1 if i else 1, -1 if j else 1, -1 if k else 1), float)
                if cut:
                    c = min(cut, (hi - lo).min() * 0.3)
                    for free in range(3):
                        q = p + s * c
                        q[free] = p[free]
                        # an edge taken off all along: two corners of every face
                        for other in range(3):
                            if other != free:
                                t = p.copy(); t[other] += s[other] * c; t[free] += 0
                                pts.append(t)
                else: pts.append(p)
    return pts


# --- the catapult -----------------------------------------------------------------------------------------------

def catapult(k):
    """An onager: a heavy frame on four wheels; an arm set in a bundle of twisted rope between its cheeks, a leather
    cup at its end; two posts, braced, with a padded bar across the top for the arm to strike; a windlass behind with
    handspikes to wind it down by, and a rack of stones on the rail. Boards in its owner's colour between the wheels,
    a band of it round the bar, a pennant."""
    f = k.part(FRAME, -1, (0, 14, 0), (0, 14, 50))
    for s in (-1, 1):
        k.box(s * 14, 12, -70, s * 21, 20.5, 50, BEAM, bevel=1.3)                 # the rails
        for z in (-70, 45):                                                      # shod in iron at both ends
            k.box(s * 13.4, 11.4, z, s * 21.6, 21.1, z + 5, IRON_D)
        k.box(s * 14, 20.5, -9, s * 21, 35, 13, BEAM_D, bevel=1.5)                # the cheeks the bundle is stretched between
        k.rod((s * 21, 27, 2), (s * 24, 27, 2), 8.5, IRON, sides=10)              # the washers its ends are twisted by
        k.rod((s * 24, 27, 2), (s * 25.4, 27, 2), 5, IRON_D, sides=8)
        k.beam((s * 25, 19, -4), (s * 25, 35, 8), 2.4, 2.6, IRON_L)
        k.box(s * 13.6, 20, 15, s * 21.4, 78, 24, BEAM, bevel=1.4)                # the posts
        k.box(s * 13, 77, 14.4, s * 22, 80, 24.6, IRON)
        k.beam((s * 17.5, 19, 47), (s * 17.5, 66, 22), 5.6, 6, BEAM_L, bevel=1)   # braced from the front
        k.beam((s * 17.5, 19, -16), (s * 17.5, 58, 17), 5, 5.4, BEAM_D, bevel=1)  # and from behind
        k.box(s * 13.2, 21, 13.8, s * 21.8, 25, 25.2, IRON_D)
        k.box(s * 14.4, 20.5, -71, s * 20.6, 35, -61, BEAM_D, bevel=1.2)          # the windlass's bearings
        # Its owner's boards between the wheels, bound in iron.
        k.box(s * 21, 7, -13, s * 23, 24, 13, TEAM, jitter=0.03)
        k.box(s * 21.2, 7, -2, s * 23.6, 24, 2, TEAM_D)
        for z in (-13.6, 11):
            k.box(s * 20.8, 6, z, s * 24, 25, z + 2.6, IRON_D)
    for z0, z1 in ((43, 50), (-50, -43), (-3, 4)):                                # tied across
        k.box(-14, 12.5, z0, 14, 18.6, z1, BEAM_D, bevel=1)
    for n, (x0, x1) in enumerate(((-13.6, -8.6), (-8.2, -2.9), (-2.5, 2.7), (3.1, 8.3), (8.7, 13.6))):   # a planked bed
        k.box(x0, 18.6, -47 + (n * 7) % 4, x1, 20.8, -8 - (n * 5) % 3, (PLANK, PLANK_L, PLANK_D)[n % 3])
        k.box(x0, 18.6, 25 + (n * 3) % 4, x1, 20.8, 46 - (n * 5) % 4, (PLANK_D, PLANK, PLANK_L)[n % 3])
    # The bar across the posts, its bolster lashed on, a band of its owner's colour either side of it.
    k.box(-25, 66, 14.6, 25, 76, 24.4, BEAM_L, bevel=1.6)
    k.hull([(x, y, z) for x in (-11, 11) for y, z in ((64.5, 14.6), (63.5, 9), (67.5, 6), (74.5, 6), (78.5, 9), (77.5, 14.6))], LEATHER, jitter=0.02)
    for x in (-8, 0, 8):
        k.hull([(x + d, y, z) for d in (-1, 1) for y, z in ((63.6, 24.8), (62.6, 8.4), (67, 5), (75, 5), (79.4, 8.4), (77.2, 24.8))], ROPE)
    for s in (-1, 1): k.box(s * 23.2, 65.4, 14, s * 25.8, 76.6, 25, TEAM)
    # The bundle: strands twisted from cheek to cheek.
    for n in range(8):
        t = n * math.pi / 4
        a = (-14, 27 + 5 * math.cos(t), 2 + 5 * math.sin(t))
        b = (14, 27 + 5 * math.cos(t + 0.9), 2 + 5 * math.sin(t + 0.9))
        k.rod(a, b, 3, ROPE if n % 2 else ROPE_D, sides=6)
    # The rack of stones on the right rail, by the one who loads.
    k.box(11.5, 20.5, -42, 24, 22, -21, PLANK_D)
    for z in (-42, -23): k.box(11.5, 22, z, 24, 29, z + 2, PLANK)
    for x in (11.5, 22.4): k.box(x, 22.6, -42, x + 1.6, 28.4, -21, PLANK_L)
    for n, (x, y, z) in enumerate(((17.5, 27, -36), (18, 27.5, -27.5), (17, 33.5, -32))):
        k.blob((x, y, z), 5.4, (STONE, STONE_D, STONE_L)[n], n=16)
    k.rod((-17.5, 78, 19.5), (-17.5, 108, 19.5), 1.1, BEAM_D, sides=5)             # the pennant's pole
    k.blob((-17.5, 109, 19.5), 1.9, IRON_L, n=8, lump=0)
    for z in (32, -32): k.rod((-30, 14, z), (30, 14, z), 2.4, IRON_D, sides=6)     # the axles
    for z in (32, -32):
        for s in (-1, 1): k.wheel(f, s * 24.6, s * 30.6, 14, z, 14)
    # The arm: one stout timber, lashed and banded, from the bundle back to the cup.
    a = k.part(ARM, f, (0, 27, 2), (0, 34, -50))
    k.beam((0, 27, 9), (0, 27.6, -20), 8.4, 9.4, BEAM_L, bevel=1.6)
    k.beam((0, 27.6, -20), (0, 28.2, -46), 8.4, 9.4, BEAM_L, w2=6, h2=6, bevel=1.4)
    for z in (-12, -20, -28):
        k.box(-4.8, 22.4, z - 1.5, 4.8, 32.8, z + 1.5, IRON_D if z == -20 else ROPE)
    k.rod((-13, 27.6, -37), (13, 27.6, -37), 1.7, IRON, sides=6)                   # the bar the windlass hauls on
    k.ring((0, 32.4, -51), 1, 6.6, 9.4, 3.4, LEATHER, n=10, jitter=0.08)            # the cup
    k.ring((0, 36.2, -51), 1, 7.2, 10, 1.0, IRON, n=10)
    k.rod((0, 27, -51), (0, 29.4, -51), 7.4, LEATHER_D, sides=10, r2=9)
    k.part(STONE_, a, (0, 36, -51), (0, 43, -51))
    k.blob((0, 36, -51), 7, STONE, n=26, lump=0.14)
    # The windlass: a drum with coils of rope on it and four handspikes through each end.
    k.part(DRUM, f, (0, 29, -66), (0, 44, -66))
    k.rod((-24, 29, -66), (24, 29, -66), 3.6, BEAM_L, sides=8)
    for s in (-1, 1):
        for x in (8, 10.6, 13.2): k.ring((s * x, 29, -66), 0, 3, 5.2, 1.2, ROPE if x != 10.6 else ROPE_D, n=9)
        k.rod((s * 23, 29, -66), (s * 28, 29, -66), 5, IRON_D, sides=8)
        for t in (0, math.pi / 2):
            d = np.array((0, math.cos(t), math.sin(t))) * 16
            c = np.array((s * (25.8 + (0.9 if t else -0.9)), 29, -66))
            k.beam(c - d, c + d, 2.6, 2.6, PLANK_L if t else PLANK, up=(1, 0, 0))
    for s in (-1, 1):                                                              # its ropes to the arm, stretched by the game
        k.part(ROPE_, f, (s * 11, 33, -66), (s * 11, 27.6, -37))
        k.cord((s * 11, 33, -66), (s * 11, 27.6, -37), 1.2)
    k.part(FLAG, f, (-17.5, 101, 19.5), (-17.5, 101, -6))
    k.hull([(-17.5 + d, y, z) for d in (-0.6, 0.6) for y, z in ((107, 18.6), (95, 18.6), (98, -4), (101, -8))], TEAM, jitter=0)


# --- the battering ram ------------------------------------------------------------------------------------------

def battering_ram(k):
    """A great log with an iron ram's head, hung on chains from the ridge of a narrow roof of wet hides on four wheels:
    the log goes the whole length and out at both ends, and the four who swing it stand outside the posts, so that it and
    they are seen at it from above. The ridge, the eaves and the hides at the front in its owner's colour, and a shield
    of it on the gable."""
    f = k.part(FRAME, -1, (0, 14, 0), (0, 14, 36))
    zs = (22, -50)                                                                # its two pairs of posts
    for s in (-1, 1):
        k.box(s * 16, 11, -80, s * 23, 20, 36, BEAM, bevel=1.3)
        for z in (-80, 31): k.box(s * 15.4, 10.4, z, s * 23.6, 20.6, z + 5, IRON_D)
        k.box(s * 16, 76, -72, s * 24, 82, 30, BEAM_D, bevel=1.3)                  # the eaves' timbers
        for n, z in enumerate(zs):
            k.box(s * 16.4, 20, z - 4.4, s * 23, 77, z + 4.4, (BEAM_L, BEAM)[n], bevel=1.2)
            k.box(s * 15.8, 20.5, z - 5, s * 23.6, 24.5, z + 5, IRON_D)
            k.box(s * 15.8, 68, z - 5, s * 23.6, 71, z + 5, IRON_D)
            for d in (-1, 1):                                                      # braced under the eaves
                if n == 0 and d == 1: continue
                k.beam((s * 19.8, 58, z + d * 3), (s * 19.8, 77, z + d * 20), 3.8, 4, BEAM_D)
        k.beam((s * 19.8, 19, 16), (s * 19.8, 40, -46), 3.2, 3.4, BEAM_D)           # and across from post to post
    k.box(-16, 12, 29, 16, 19, 35, BEAM_D, bevel=1)
    k.box(-16, 12, -79, 16, 19, -73, BEAM_D, bevel=1)
    for z in zs:
        k.box(-16, 76.5, z - 3, 16, 82, z + 3, BEAM, bevel=1)                      # tied across at the eaves
        k.box(-3.4, 82, z - 3, 3.4, 102, z + 3, BEAM_D)
        for s in (-1, 1): k.beam((s * 15, 81, z), (s * 3, 99, z), 3.6, 4, BEAM_D, up=(0, 0, 1))
    k.box(-4.4, 100, -74, 4.4, 108, 32, BEAM_L, bevel=1.4)                         # the ridge
    # The roof: hides laid over one another in rows from the eaves up, their lower edges ragged.
    rows, long = 3, 4
    z0, z1 = -75.0, 31.0
    for s in (-1, 1):
        for i in range(rows):
            for j in range(long):
                a, b = z0 + (z1 - z0) * j / long, z0 + (z1 - z0) * (j + 1) / long
                lo, hi = i / rows, (i + 1) / rows
                at = lambda t, lift: (s * (33 - 31 * t), 73 + 37 * t + lift)
                skew = k.rng.uniform(-2.2, 2.2, 4)
                lift = 1.2 * (j % 2) + 0.6 * i
                (xa, ya), (xb, yb) = at(lo - 0.045, lift + 2.4), at(hi, lift)
                pts = []
                for (x, y), za, zb in (((xa, ya), a - 1.5 + skew[0], b + 1.5 + skew[1]), ((xb, yb), a - 0.5, b + 0.5)):
                    pts += [(x, y, za), (x, y, zb), (x - s * 1.4, y - 2.4, za), (x - s * 1.4, y - 2.4, zb)]
                xm, ym = at(lo - 0.075, lift + 1.2)
                pts += [(xm, ym, (a + b) / 2 + skew[2])]
                front = j == long - 1
                k.hull(pts, (TEAM if i % 2 else TEAM_D) if front else HIDE[int(k.rng.integers(len(HIDE)))], jitter=0.07)
        k.box(s * 32, 70.5, -72, s * 35, 74.5, 29, TEAM_DD, jitter=0.02)            # the eaves' boards
        for z in (-48.5, -22, 4.5):                                                 # roped down
            k.beam((s * 35.4, 70, z), (s * 3, 112, z), 1.6, 1.8, ROPE_D, up=(0, 0, 1))
    k.hull([(x, y, z) for z in (-77, 34) for x, y in ((-6.5, 106), (0, 113.5), (6.5, 106), (0, 108))], TEAM, jitter=0)
    # The gable: boards, and a shield in its owner's colour with a bull's horns over it.
    for n in range(4):
        y = 82 + n * 5.4
        w = 33 - 31 * (y + 5 - 73) / 37
        k.box(-w, y, 26, w, y + 5, 28.4, (PLANK, PLANK_D, PLANK_L)[n % 3])
    k.rod((0, 90, 28), (0, 90, 31), 9, IRON_D, sides=10)
    k.rod((0, 90, 30), (0, 90, 32.6), 7.2, TEAM, sides=10, jitter=0)
    k.blob((0, 90, 33), 2.6, IRON_L, n=10, lump=0)
    for s in (-1, 1):
        k.rod((s * 6, 97, 30), (s * 13, 100, 31), 2.2, BONE, sides=6, r2=1.7)
        k.rod((s * 13, 100, 31), (s * 17, 108, 33), 1.7, BONE, sides=6, r2=0.4)
    for z in zs:
        k.rod((-31, 14, z), (31, 14, z), 2.4, IRON_D, sides=6)
    for z in zs:
        for s in (-1, 1): k.wheel(f, s * 25, s * 31, 14, z, 14)
    # Two pairs of chains from the ridge to the log.
    for z in (4, -34):
        k.part(CHAIN, f, (0, 100, z), (0, 45, z))
        for s in (-1, 1): k.links((s * 7, 100, z), (s * 8.6, 47, z), 1.5)
    log = k.part(LOG, f, (0, 45, -24), (0, 45, 50))
    tree = (118, 80, 46)
    for a, b, r, r2 in ((-94, -40, 8.4, 9), (-40, 8, 9, 9.4), (8, 36, 9.4, 9.2)):
        k.rod((0, 45, a), (0, 45, b), r, tree, sides=9, r2=r2, face=0.09)
    k.rod((0, 45, -95.4), (0, 45, -94), 7.2, (196, 160, 108), sides=9)
    for z in (-88, -56, -34, 4, 26):
        k.ring((0, 45, z), 2, 8.6, 10.6, 2.2, IRON if z not in (-34, 4) else IRON_D, n=9)
    for z in (-76, -12):                                                            # the pegs it is swung by
        k.rod((-37, 46, z), (37, 46, z), 2, PLANK_L, sides=6)
        for s in (-1, 1): k.rod((s * 24, 46, z), (s * 25.4, 46, z), 2.7, IRON_D, sides=6)
    # Its head: an iron cap, a brow, a blunt muzzle, and horns curled right round.
    k.rod((0, 45, 33), (0, 45, 42), 11, IRON_D, sides=9)
    k.hull([(x, y, z) for x, y, z in ((-9.5, 53, 40), (9.5, 53, 40), (-10.5, 45, 40), (10.5, 45, 40), (-8, 36, 40), (8, 36, 40),
                                      (-6.5, 51, 48), (6.5, 51, 48), (-6, 38, 50), (6, 38, 50), (-4.6, 47, 53), (4.6, 47, 53), (-4.4, 39, 53), (4.4, 39, 53))], IRON, face=0.06)
    for s in (-1, 1):
        k.box(s * 5.4, 47.6, 47.4, s * 8.6, 49.6, 49.8, IRON_D)                     # its eyes
        last = None
        n = 9 if k.lod == 0 else 5
        for m in range(n + 1):
            t = m / n * 4.6
            r = 8.6 - 4.6 * m / n
            p = np.array((s * (9.5 + 4.2 * m / n), 47.5 + r * math.cos(t - 0.3), 40.5 - r * math.sin(t - 0.3)))
            if last is not None: k.rod(last, p, 3.4 - 2.4 * (m - 1) / n, IRON_L if m % 2 else IRON, sides=6, r2=3.4 - 2.4 * m / n)
            last = p


# --- the siege tower --------------------------------------------------------------------------------------------

FLOOR, LIFT = 94, 60                 # the top floor's height with every storey down, and how far each can be raised


def siege_tower(k):
    """A tower on four wheels in four storeys, each standing inside the one below it and wound up out of it by ropes, so
    it is as tall as the wall it comes to; planked and hung with hides against fire, open behind where a ladder goes
    up each storey; a floor on top behind a breastwork in its owner's colour, and a bridge that drops onto the wall."""
    f = k.part(FRAME, -1, (0, 12, 0), (0, 12, 14))
    cz = -24                                                                        # its middle: its front stands at the wall's foot
    half = (36, 31.5, 27, 22.5)
    top = (78, 83, 88, FLOOR)
    k.box(-40, 10, cz - 44, 40, 16, cz - 37, BEAM_D, bevel=1.2)
    k.box(-34, 10, cz + 30, 34, 16, cz + 36, BEAM_D, bevel=1.2)
    for s in (-1, 1):
        k.box(s * 29, 9, cz - 46, s * 37, 17, cz + 37, BEAM, bevel=1.3)
        for z in (cz - 46, cz + 32): k.box(s * 28.4, 8.4, z, s * 37.6, 17.6, z + 5, IRON_D)
        k.box(s * 26, 24, cz - 60, s * 32, 32, cz - 34, BEAM_L, bevel=1.1)          # the handles it is pushed by
        k.box(s * 26, 16, cz - 46, s * 32, 32, cz - 40, BEAM_D)
    k.rod((-34, 28, cz - 57), (34, 28, cz - 57), 2.4, PLANK_L, sides=7)
    storeys = [f]
    for i in range(4):
        if i: storeys.append(k.part(STOREY, storeys[-1], (0, 10, cz), (0, top[i], cz)))
        w, y0, y1 = half[i], 16 if i == 0 else 10, top[i]
        post = 5.4 - 0.5 * i
        for sx in (-1, 1):
            for sz in (-1, 1):
                k.box(sx * w, y0, cz + sz * w, sx * (w - post), y1, cz + sz * (w - post), BEAM if (sx * sz > 0) else BEAM_L, bevel=1)
        for y in (y1 - 4.5, (y0 + y1) / 2 + 4):                                      # girts round it
            for sx in (-1, 1): k.box(sx * (w + 0.4), y, cz - w, sx * (w - 3), y + 4.5, cz + w, BEAM_D)
            k.box(-w, y, cz + w + 0.4, w, y + 4.5, cz + w - 3, BEAM_D)
            if y > (y0 + y1) / 2 + 5: k.box(-w, y, cz - w - 0.4, w, y + 4.5, cz - w + 3, BEAM_D)
        # Hides and planks on the two sides and the front.
        n = 4 if i < 3 else 3
        for sx in (-1, 1):
            for j in range(n):
                a = cz - w + post + (2 * w - 2 * post) * j / n
                b = cz - w + post + (2 * w - 2 * post) * (j + 1) / n
                for r, (lo, hi) in enumerate(((y0, (y0 + y1) / 2 + 2), ((y0 + y1) / 2 - 1, y1 - 2))):
                    col = HIDE[int(k.rng.integers(len(HIDE)))] if (j + r + i) % 3 else (PLANK_D if r else PLANK)
                    o = 0.5 * ((j + r) % 2)
                    k.hull([(sx * (w - 2 + o + d), y, z) for d in (0, 1.6) for y, z in
                            ((lo + k.rng.uniform(-1, 1), a - 0.4), (lo + k.rng.uniform(-1, 1), b + 0.4), (hi, a - 0.4), (hi, b + 0.4))], col)
        for j in range(n):
            a = -w + post + (2 * w - 2 * post) * j / n
            b = -w + post + (2 * w - 2 * post) * (j + 1) / n
            k.box(a - 0.3, y0, cz + w - 2.4, b + 0.3, y1 - 2, cz + w - 0.6 + 0.6 * (j % 2), PLANK_D if j % 2 else PLANK)
        # Open behind: a ladder up it, and a brace across either side.
        for sx in (-1, 1):
            k.box(sx * 7, y0, cz - w + 1, sx * 9.4, y1, cz - w + 3.4, PLANK_L)
            k.beam((sx * (w - 3), y0 + 2, cz - w + 2), (sx * 10, y1 - 5, cz - w + 2), 2.6, 3, BEAM_D, up=(0, 0, 1))
        for y in np.arange(y0 + 6, y1 - 2, 9.5): k.box(-7, y, cz - w + 1.4, 7, y + 2.4, cz - w + 3.2, PLANK)
    s3, w = storeys[3], half[3]
    k.on(s3)
    for n in range(5):                                                               # the floor, a hatch in it in front
        a = -w + 2 * w * n / 5
        k.box(a, FLOOR - 1, cz - w, a + 2 * w / 5 - 0.5, FLOOR + 1.4, cz + (w if n in (0, 4) else 2), (PLANK, PLANK_L, PLANK_D)[n % 3])
    for sx in (-1, 1):                                                               # the breastwork: posts, boards, its owner's colour
        for sz in (-1, 1): k.box(sx * w, FLOOR, cz + sz * w, sx * (w - 4), FLOOR + 27, cz + sz * (w - 4), BEAM_L, bevel=1)
        k.box(sx * (w + 0.6), FLOOR + 2, cz - w + 3, sx * (w - 1.8), FLOOR + 19, cz + w - 3, TEAM, jitter=0.03)
        k.box(sx * (w + 1), FLOOR + 9, cz - w + 1, sx * (w - 2.2), FLOOR + 12, cz + w - 1, IRON_D)
        k.box(sx * (w + 1), FLOOR + 19, cz - w, sx * (w - 3), FLOOR + 22.5, cz + w, BEAM_D)
        for z in (cz - 10, cz + 6): k.box(sx * (w + 0.8), FLOOR + 22, z - 4, sx * (w - 2), FLOOR + 29, z + 4, PLANK)
    k.box(-w + 3, FLOOR + 2, cz - w - 0.6, w - 3, FLOOR + 19, cz - w + 1.8, TEAM_D, jitter=0.03)
    k.box(-w, FLOOR + 19, cz - w - 1, w, FLOOR + 22.5, cz - w + 3, BEAM_D)
    k.rod((-w + 2, FLOOR + 20, cz - w + 2), (-w + 2, FLOOR + 58, cz - w + 2), 1.2, BEAM_D, sides=5)
    k.blob((-w + 2, FLOOR + 59, cz - w + 2), 2, IRON_L, n=8, lump=0)
    hz = cz + w + 2                                                                  # the bridge's hinge
    k.rod((-17, FLOOR, hz), (17, FLOOR, hz), 1.8, IRON, sides=6)
    k.part(BRIDGE, s3, (0, FLOOR, hz), (0, FLOOR + 46, hz))                           # drawn up: it stands on its end
    for n in range(4):
        a = -15 + 30 * n / 4
        k.box(a, FLOOR, hz - 1.4, a + 7.1, FLOOR + 44 + (n * 5) % 3, hz + 1.4, (PLANK, PLANK_L, PLANK_D)[n % 3])
    for y in (4, 16, 28, 40): k.box(-15.6, FLOOR + y, hz + 1.2, 15.6, FLOOR + y + 3.4, hz + 3.2, BEAM_D)
    for s in (-1, 1):
        k.box(s * 15, FLOOR + 1, hz - 3.4, s * 17, FLOOR + 45, hz + 2, BEAM)           # its kerbs
        k.beam((s * 9, FLOOR + 43, hz + 1), (s * 9, FLOOR + 50, hz + 4.5), 2.4, 2, IRON, w2=1, h2=0.8)   # and the hooks that bite the wall
    for s in (-1, 1):
        k.part(ROPE_, s3, (s * (w - 2), FLOOR + 27, cz + w - 2), (s * 16, FLOOR + 42, hz))
        k.cord((s * (w - 2), FLOOR + 27, cz + w - 2), (s * 16, FLOOR + 42, hz), 1.0, col=IRON, dark=IRON_D, turns=4)
    k.part(FLAG, s3, (-w + 2, FLOOR + 50, cz - w + 2), (-w + 2, FLOOR + 50, cz - w - 26))
    k.hull([(-w + 2 + d, y, z) for d in (-0.6, 0.6) for y, z in ((FLOOR + 57, cz - w + 1), (FLOOR + 42, cz - w + 1), (FLOOR + 45, cz - w - 24), (FLOOR + 50, cz - w - 28))], TEAM, jitter=0)
    # A windlass in the back of its foot winds the storeys up.
    k.part(DRUM, f, (0, 40, cz - 40), (0, 54, cz - 40))
    k.rod((-34, 40, cz - 40), (34, 40, cz - 40), 3.4, BEAM_L, sides=8)
    for s in (-1, 1):
        for x in (13, 15.6, 18.2): k.ring((s * x, 40, cz - 40), 0, 3, 5, 1.2, ROPE if x != 15.6 else ROPE_D, n=8)
        for t in (0, math.pi / 2):
            d = np.array((0, math.cos(t), math.sin(t))) * 14
            c = np.array((s * (38 + (0.9 if t else -0.9)), 40, cz - 40))
            k.beam(c - d, c + d, 2.6, 2.6, PLANK_L if t else PLANK, up=(1, 0, 0))
        k.on(f)
        k.box(s * 29, 16, cz - 44, s * 34, 45, cz - 36, BEAM_D, bevel=1)
        k.on(len(k.parts) - 1)
    for z in (cz - 30, cz + 22):
        k.on(f)
        k.rod((-46, 12, z), (46, 12, z), 2.2, IRON_D, sides=6)
        for s in (-1, 1): k.wheel(f, s * 39.4, s * 45.4, 12, z, 12)


# --- the cart ---------------------------------------------------------------------------------------------------

def sack(k, x, y, z, r, col, lean=0.0):
    """A full sack standing with its middle at (x, y, z), tied at the neck."""
    k.blob((x, y, z), r, col, n=20, lump=0.05, squash=(1, 1.12, 0.9), face=0.03)
    k.rod((x + lean, y + r * 0.95, z), (x + 1.5 * lean, y + r * 1.35, z), r * 0.32, col, sides=6, r2=r * 0.46)
    k.ring((x + lean, y + r * 1.04, z), 1, r * 0.26, r * 0.42, 0.7, ROPE_D, n=6)


HITCH = 78      # how far ahead of the axle the ox's yoke is (haulers.py's ox: its ends at x 15, y 46.5)


def cart(k):
    """A farm cart on two tall wheels, its middle over the axle: a planked bed on a pair of long timbers, open sides of
    rails between stakes with boards in its owner's colour, a tail board, and two shafts that rise along the ox's flanks
    to the ends of its yoke. The ox is a beast of its own (haulers.py's ox), and the game turns the cart about the yoke
    behind it. What it carries comes in three sorts (logs, a heap of stone, sacks and a barrel), each half a load and
    the other half, in the owner's tones: the game shows the ones it has, coloured as its goods are."""
    f = k.part(FRAME, -1, (0, 15, 0), (0, 15, 24))
    for s in (-1, 1):
        k.box(s * 9, 17, -27, s * 13, 21.4, 25, BEAM, bevel=1)                     # the timbers under the bed
        way = ((13.6, 19.4, -4), (15.2, 23.5, 32), (15.4, 34, 58), (15, 45.8, HITCH + 1))   # the shafts
        for n, (a, b) in enumerate(zip(way, way[1:])):
            r0, r1 = 4.2 - 0.5 * n, 3.7 - 0.5 * n
            k.beam((s * a[0], a[1], a[2]), (s * b[0], b[1], b[2] + (0.8 if n < 2 else 0)), r0, r0 + 0.5, (BEAM_L, BEAM, BEAM_L)[n], w2=r1, h2=r1 + 0.5, bevel=0.7)
        for z, y in ((14, 21.4), (32, 23.5)):
            k.box(s * 13, y - 3, z - 1.4, s * 17.8, y + 3, z + 1.4, IRON_D)
        k.ring((s * 15, 46.5, HITCH), 2, 2.4, 4, 1, IRON, n=8)                        # the rings they are pinned to the yoke by
    k.box(-16, 17.6, 20, 16, 21.6, 25.5, BEAM_D, bevel=1)                          # tied across, before and behind
    k.box(-16, 17.6, -28, 16, 21.6, -23, BEAM_D, bevel=1)
    for n, x in enumerate((-15.6, -10.3, -5.0, 0.3, 5.6, 10.6)):                     # the bed's planks
        k.box(x, 21.4, -27.4 + (n * 5) % 3, x + 5, 23.2, 24.6 - (n * 7) % 3, (PLANK, PLANK_L, PLANK_D)[n % 3])
    for s in (-1, 1):                                                               # the sides
        for n, z in enumerate((-25.5, -9, 7.5, 23)):
            k.box(s * 15.6, 17, z - 1.6, s * 18.6, 40 if n in (0, 3) else 38, z + 1.6, BEAM_L if n % 2 else BEAM, bevel=0.6)
            k.box(s * 15.2, 25, z - 2, s * 19, 26.8, z + 2, IRON_D)
        k.box(s * 14.2, 24, -26, s * 15.8, 31.6, 23.6, TEAM, jitter=0.03)
        k.box(s * 14.2, 33.6, -26, s * 15.8, 37, 23.6, PLANK, bevel=0.5)
    k.box(-15, 23.4, 22.4, 15, 31.6, 24.2, TEAM_D, jitter=0.03)                     # the front and tail boards
    k.box(-15, 33.6, 22.4, 15, 37, 24.2, PLANK_L, bevel=0.5)
    k.box(-15, 23.4, -27.2, 15, 32.6, -25.4, PLANK_D, bevel=0.5)
    for x in (-9, 9): k.box(x - 1.4, 21, -28.2, x + 1.4, 33.4, -27, IRON_D)
    k.rod((-24, 15, 0), (24, 15, 0), 2.6, IRON_D, sides=6)                         # the axle, in its blocks
    for s in (-1, 1): k.box(s * 8.4, 11.6, -4.6, s * 13.6, 17.4, 4.6, BEAM_D, bevel=1)
    k.rod((-17.1, 38, 23), (-17.1, 66, 23), 0.9, BEAM_D, sides=5)                    # a pennant at its corner
    k.blob((-17.1, 67, 23), 1.6, IRON_L, n=8, lump=0)
    for s in (-1, 1): k.wheel(f, s * 20.4, s * 24.4, 15, 0, 15, spokes=10)
    k.part(FLAG, f, (-17.1, 60, 23), (-17.1, 60, 2))
    k.hull([(-17.1 + d, y, z) for d in (-0.5, 0.5) for y, z in ((65, 22.2), (55, 22.2), (57.5, 4), (60, 1))], TEAM, jitter=0)
    # Logs, three and then two more on top.
    k.part(LOAD, f, (0, 23, 0), (0, 34, 0))
    for n, (x, z0, z1) in enumerate(((-9.4, -31, 19), (0, -29, 21), (9.3, -32, 18))):
        k.rod((x, 27.8, z0), (x, 27.8, z1), 4.6, TEAM if n != 1 else TEAM_D, sides=8, jitter=0.1)
        for z in (z0, z1): k.rod((x, 27.8, z - 0.3), (x, 27.8, z + 0.3), 3.7, PLANK_L, sides=8)
    k.part(LOAD, f, (0, 32, 0), (0, 41, 0))
    for n, (x, z0, z1) in enumerate(((-4.6, -30, 20), (4.8, -28, 19))):
        k.rod((x, 35.6, z0), (x, 35.6, z1), 4.4, TEAM_D if n else TEAM, sides=8, jitter=0.1)
        for z in (z0, z1): k.rod((x, 35.6, z - 0.3), (x, 35.6, z + 0.3), 3.5, PLANK_L, sides=8)
    # Stone, or anything else dug out of the ground, in a heap.
    k.part(LOAD, f, (0, 23, 0), (0, 34, 0))
    for n, (x, y, z, r) in enumerate(((-8, 28, -17, 6.4), (6, 28, -18, 6.8), (-6.6, 28, -3, 6.6), (7.6, 28, -4, 6.2), (-8, 28, 11, 6.2), (5.4, 28, 12, 6.8))):
        k.blob((x, y, z), r, (TEAM, TEAM_D, TEAM, TEAM_DD, TEAM_D, TEAM)[n], n=14, lump=0.2)
    k.part(LOAD, f, (0, 32, 0), (0, 41, 0))
    for n, (x, y, z, r) in enumerate(((-1, 37, -13, 6.6), (3, 37.4, 2, 6.8), (-5, 36, 5, 5.6), (0, 42, -5, 5.4))):
        k.blob((x, y, z), r, (TEAM, TEAM_D, TEAM_DD, TEAM)[n], n=14, lump=0.2)
    # Sacks and a barrel.
    k.part(LOAD, f, (0, 23, 0), (0, 34, 0))
    for n, (x, z) in enumerate(((-7.6, -17), (6.8, -16.6), (-7.2, -2), (7.4, -1.6))): sack(k, x, 30, z, 6.9, (TEAM, TEAM_D, TEAM_D, TEAM)[n], lean=(-1, 1)[n % 2])
    k.part(LOAD, f, (0, 23, 0), (0, 34, 0))
    for y0, y1, r0, r1, col in ((23.4, 32.5, 6.2, 7.6, PLANK), (32.5, 42, 7.6, 6.2, PLANK_L)): k.rod((-6, y0, 13), (-6, y1, 13), r0, col, sides=10, r2=r1)
    for y in (26, 39.4): k.ring((-6, y, 13), 1, 6.4, 7.7, 0.9, IRON_D, n=10)
    sack(k, 7, 30, 12.6, 6.7, TEAM, lean=0.8)
    sack(k, 0, 40, -10, 6.6, TEAM_D, lean=-0.8)


def pack(k):
    """What a mule or a pony has roped on its back, on a wooden pack frame whose foot is at its spine: logs, a crate of
    stones, or sacks, in the owner's tones (the game shows the one it carries, coloured as its goods are)."""
    f = k.part(FRAME, -1, (0, 0, 0), (0, 0, 12))
    for s in (-1, 1):
        k.box(s * 4, 0, -14, s * 9, 2, 14, PLANK if s < 0 else PLANK_D, bevel=0.6)
        for z in (-9, 9): k.beam((s * 6, 0.6, z), (-s * 3.4, 9, z + s * 0.8), 2, 2, BEAM_L if s < 0 else BEAM)
    for z in (-9, 9): k.box(-10, 0.6, z - 1.2, 10, 2.8, z + 1.2, BEAM_D)
    def lashed(z, w, top):
        way = ((-w, 1.5, z), (-w * 0.92, top - 5, z), (-w * 0.45, top, z), (w * 0.45, top, z), (w * 0.92, top - 5, z), (w, 1.5, z))
        for a, b in zip(way, way[1:]): k.cord(a, b, 0.75)
    k.part(LOAD, f, (0, 2, 0), (0, 14, 0))
    for n, (x, y, z0, z1) in enumerate(((-8.2, 5.4, -20, 16), (0, 5.2, -18, 19), (8.2, 5.6, -21, 17), (-4.2, 12, -19, 17), (4.3, 12.2, -17, 18))):
        k.rod((x, y, z0), (x, y, z1), 3.9, (TEAM, TEAM_D)[n % 2], sides=8, jitter=0.1)
        for z in (z0, z1): k.rod((x, y, z - 0.3), (x, y, z + 0.3), 3.1, PLANK_L, sides=8)
    for z in (-10, 9): lashed(z, 12.8, 17)
    k.part(LOAD, f, (0, 2, 0), (0, 14, 0))
    for s in (-1, 1):
        for y in (2.4, 7): k.box(s * 10.6, y, -12, s * 12.4, y + 3.6, 12, PLANK if y < 5 else PLANK_D, bevel=0.4)
        for y in (2.4, 7): k.box(-12, y, s * 11, 12, y + 3.6, s * 12.8, PLANK_D if y < 5 else PLANK_L, bevel=0.4)
        for z in (-12, 12): k.box(s * 10, 1.6, z - 1, s * 13, 11.6, z + 1, BEAM_D)
    for n, (x, y, z, r) in enumerate(((-5, 8, -5.6, 5.4), (5, 8, -5, 5.6), (-5, 8, 5.4, 5.6), (5.2, 8, 5.6, 5.2), (0, 13, 0.4, 5.4))):
        k.blob((x, y, z), r, (TEAM, TEAM_D, TEAM_DD, TEAM, TEAM_D)[n], n=14, lump=0.2)
    k.part(LOAD, f, (0, 2, 0), (0, 14, 0))
    sack(k, -6.4, 8, -7, 6.2, TEAM, lean=-1)
    sack(k, 6.4, 8.2, -6.6, 6.4, TEAM_D, lean=1)
    sack(k, -6.2, 8.2, 6.8, 6.4, TEAM_D, lean=-1)
    sack(k, 6.6, 8, 7, 6.2, TEAM, lean=1)
    lashed(0, 12.6, 15)


def turned(x=0.0, y=0.0, z=0.0):
    """A rotation: about x, then y, then z (degrees)."""
    (sx, cx), (sy, cy), (sz, cz) = ((math.sin(math.radians(a)), math.cos(math.radians(a))) for a in (x, y, z))
    return (np.array(((cz, -sz, 0), (sz, cz, 0), (0, 0, 1))) @ np.array(((cy, 0, sy), (0, 1, 0), (-sy, 0, cy)))
            @ np.array(((1, 0, 0), (0, cx, -sx), (0, sx, cx))))


def carcass(k, name, pose, about, place, size):
    """A beast of the game, dead, as a piece: the model NAME bent at the joints of its rig (scripts/rig-beast.py) as
    `pose` has each bone (by number) turned against the one above it, the
    point `about` of it brought to `place`, turned."""
    with gzip.open(f'{LOW}/{name}.beast.gz') as fh: rig = fh.read()
    bones, at = {}, 20
    for _ in range(struct.unpack_from('<i', rig, 16)[0]):
        bone, above = struct.unpack_from('<ii', rig, at)
        bones[bone] = (above, np.array(struct.unpack_from('<3f', rig, at + 8)))
        at += 32
    X, Y, Z = struct.unpack_from('<3i', rig, at)
    at += 12 + X * Y * Z
    meshes = []
    for _ in range(2):
        n = struct.unpack_from('<i', rig, at)[0]
        meshes.append((np.frombuffer(rig, np.uint8, n, at + 4).astype(int) - 1, np.frombuffer(rig, np.uint8, 3 * n, at + 4 + n).reshape(n, 3) / 255.0))
        at += 4 + 4 * n
    with gzip.open(f'{LOW}/{name}{"_lite" if k.lod else ""}.msh.gz') as fh: raw = fh.read()
    tri = np.frombuffer(raw, dtype=[('p', '<f4', 3), ('c', 'u1', 4)], offset=8).reshape(-1, 3)
    own, with_above = meshes[k.lod]
    put = {}
    for bone in sorted(bones, key=lambda b: len(chain(bones, b))):
        above, joint = bones[bone]
        R, t = put[above] if above >= 0 else (np.eye(3), np.zeros(3))
        mine = R @ turned(*pose.get(bone, (0, 0, 0)))
        put[bone] = (mine, R @ joint + t - mine @ joint)
    turn, to = place
    P = tri['p'].astype(float)
    out = np.zeros_like(P)
    for bone in bones:
        on = own == bone
        if not on.any(): continue
        (R, t), (Ra, ta) = put[bone], put.get(bones[bone][0], put[bone])
        w = with_above[on][..., None]
        out[on] = (P[on] @ R.T + t) * (1 - w) + (P[on] @ Ra.T + ta) * w
    out = (out - about) * size @ turn.T + to
    for v, c in zip(out, tri['c'][:, 0]):
        k.tris.append(v); k.cols.append(tuple(int(q) for q in c)); k.of.append(k.at)
    # its voxels (never seen close to): a lump to each bone
    for bone in bones:
        on = out[own == bone].reshape(-1, 3)
        if len(on) < 8: continue
        h = ConvexHull(on[:: max(1, len(on) // 60)], qhull_options='QJ')
        k.solid.append((k.at, h.equations, on.min(0), on.max(0), tuple(int(q) for q in tri['c'][own == bone][0, 0])))


def chain(bones, b):
    """The bones above `b`."""
    out = []
    while bones[b][0] >= 0:
        b = bones[b][0]
        out.append(b)
    return out


def game(k, x, y):
    """A stag over the shoulders, where a hunter has it: its back up behind the neck, its legs forward over both
    shoulders and down before the chest, its head lolling."""
    a = math.radians(22)
    carcass(k, 'deer', {
        0: (0, -24, 0), 1: (0, 46, 0), 2: (60, 40, 0), 3: (25, 25, 0),
        5: (0, 0, 18), 6: (0, 0, 62), 7: (0, 0, -4), 8: (0, 0, 74),
        9: (0, 0, 18), 10: (0, 0, 62), 11: (0, 0, -4), 12: (0, 0, 74),
    }, about=(13.5, 34, 32), place=(np.array(((0, 0, 1), (-math.cos(a), math.sin(a), 0), (-math.sin(a), -math.cos(a), 0))), (x, y + 1.5, -5)), size=0.66)


def burden(k):
    """What a worker carries, a part for each kind of it, in the owner's tones (the game colours them as the goods are):
    the miner's basket for the back, a log and a bundle of boards for the shoulder, a sack to hang behind it, a heap of
    ore for the basket, a dressed stone and a stack of ingots to hold in both arms, and a stag to go over both shoulders.
    Each turns about where it rests on the body: the basket, the stone and the ingots by the middle of the side against
    it, the log and the boards by the shoulder under them, the sack by its neck. They stand apart along x only so their
    voxels do."""
    f = k.part(FRAME, -1, (0, 16, 0), (0, 16, -18))
    # The basket: woven staves between two rings, its back flat to the wearer.
    sides = 8 if k.lod == 0 else 6
    def round_(y, t):                                                               # a corner of its wall at height y
        w = 8.2 + 3.6 * y / 24
        return np.array((w * math.cos(t), y, -8.6 - 0.72 * w * math.sin(t)))
    bands = 5 if k.lod == 0 else 1
    for a in range(sides):
        t0, t1 = ((a + d) * 2 * math.pi / sides for d in (0.5, 1.5))
        mid = np.array((0, 0, -8.6))
        for b in range(bands):
            y0, y1 = 24 * b / bands, 24 * (b + 1) / bands
            out = 0.5 * ((a + b) % 2) if k.lod == 0 else 0                           # over one stave, under the next
            pts = []
            for y in (y0, y1):
                for t in (t0, t1):
                    p = round_(y, t)
                    q = (p - mid) * (1, 0, 1); q /= np.linalg.norm(q)
                    pts += [p + q * out, p - q * 1.2]
            k.hull(pts, (WICKER, WICKER_D, WICKER_L)[(a * 2 + b) % 3], jitter=0.05)
        p, q = round_(24, t0), round_(24, t1)
        k.rod(p, q, 1.5, WICKER_D if a % 2 else BEAM, sides=5, jitter=0.05)
    k.hull([round_(y, (a + 0.5) * 2 * math.pi / sides) * (0.94, 1, 1) for a in range(sides) for y in (0, 2)], WICKER_D)
    # A log: bark, pale ends, the stub of a branch.
    x = -45
    k.part(LOAD, f, (x, 0, 0), (x, 0, 25))
    k.rod((x, 4.8, -27), (x, 4.8, 24), 5.0, TEAM, sides=9, r2=4.5, jitter=0)
    for t, z0, z1 in ((0.5, -24, -4), (1.4, -8, 18), (2.5, -20, 6), (3.6, -12, 21), (5.2, -25, 2)):
        c, s = math.cos(t), math.sin(t)
        if k.lod == 0: k.beam((x + c * 4.5, 4.8 + s * 4.5, z0), (x + c * 4.3, 4.8 + s * 4.3, z1), 2.0, 1.0, TEAM_D, up=(-s, c, 0), jitter=0.1)
    for z, r in ((-27, 4.0), (24, 3.6)): k.rod((x, 4.8, z - 0.4), (x, 4.8, z + 0.4), r, PLANK_L, sides=9)
    k.rod((x - 2, 7, -9), (x - 7.4, 11.4, -11), 1.6, TEAM_D, sides=6, r2=1.2)
    k.rod((x - 7.2, 11.2, -10.9), (x - 7.7, 11.6, -11.1), 1.0, PLANK_L, sides=6)
    # Boards, tied in two places.
    x = -80
    k.part(LOAD, f, (x, 0, 0), (x, 0, 25))
    for n, (d, z0, z1) in enumerate(((0, -27, 24), (-0.7, -25, 26), (0.6, -28, 22), (0, -24, 25))):
        k.box(x + d - 4.8, n * 2.1, z0, x + d + 4.8, n * 2.1 + 1.9, z1, (TEAM, TEAM_D, TEAM, TEAM_DD)[n], bevel=0.3, jitter=0.04)
    for z in (-15, 14):
        k.box(x - 5.8, -0.5, z - 0.9, x + 5.8, 0.1, z + 0.9, ROPE_D)
        k.box(x - 5.8, 8.3, z - 0.9, x + 5.8, 8.9, z + 0.9, ROPE)
        for s in (-1, 1): k.box(x + s * 5.3, -0.4, z - 0.9, x + s * 6, 8.8, z + 0.9, ROPE)
    # A sack, hanging by its neck.
    x = 78
    k.part(LOAD, f, (x, 26, 0), (x, 0, 0))
    k.blob((x, 11, 0), 10.4, TEAM, n=30 if k.lod == 0 else 24, lump=0.05, squash=(0.98, 1.06, 0.9), jitter=0, face=0.05)
    k.rod((x, 18, 0), (x, 23.4, 0), 6.4, TEAM, sides=8, r2=2.4, jitter=0)
    k.rod((x, 23.2, 0), (x, 27.4, 0), 2.2, TEAM_D, sides=7, r2=4.0)
    k.ring((x, 23.4, 0), 1, 1.8, 3.0, 0.9, ROPE_D, n=8)
    if k.lod == 0:
        k.beam((x - 5.6, 14, 8.0), (x - 1.0, 9.0, 9.3), 5, 0.7, TEAM_D, up=(0.2, 0.2, 1))        # a patch
        k.cord((x + 1.4, 23.6, 2.6), (x + 2.8, 18.4, 5.6), 0.5)                          # the end of the string
    # What is in the basket: heaped up over its rim.
    x = 40
    k.part(LOAD, f, (x, 16, 0), (x, 30, 0))
    k.hull([(x + 9.6 * math.cos(a * math.pi / 4), y, -8.6 - 6.9 * math.sin(a * math.pi / 4)) for a in range(8) for y in (16, 21)], TEAM_DD)
    for n, (a, y, b, r) in enumerate(((-6, 23, -11.6, 4.8), (5.6, 23, -12, 4.9), (-0.4, 23.4, -13, 4.6), (-6.2, 23.2, -5.4, 4.6), (6.2, 23, -5.2, 4.7), (0.4, 23.2, -4.6, 4.4), (-1.6, 27.4, -8.6, 4.9), (4.2, 26.6, -8.4, 3.8))):
        k.blob((x + a, y, b), r, (TEAM, TEAM_D, TEAM, TEAM_DD, TEAM, TEAM_D, TEAM, TEAM_D)[n], n=13, lump=0.22)
    # A dressed stone.
    x = 115
    k.part(LOAD, f, (x, 6.5, 0), (x, 6.5, 12))
    k.box(x - 9, 0, 0, x + 9, 12.6, 11.6, TEAM, bevel=1.4, jitter=0, face=0.07)
    if k.lod == 0:
        for a, b in ((-5, 4), (1, 8), (4.4, 3.4), (-2.6, 9)): k.box(x + a - 1.7, b - 0.4, 11.3, x + a + 1.7, b + 0.4, 11.9, TEAM_DD)
    # Ingots, five of them stacked.
    x = 150
    k.part(LOAD, f, (x, 6, 0), (x, 6, 12))
    def ingot(c, y, z, col):
        k.hull([(c + sx * (8.6 if top == 0 else 7.6), y + 4.2 * top, z + sz * (2.35 if top == 0 else 1.6)) for sx in (-1, 1) for sz in (-1, 1) for top in (0, 1)], col, jitter=0.05, face=0.08)
    k.box(x - 9.6, 0, 0, x + 9.6, 1.4, 14.6, PLANK_D, bevel=0.3)
    for n, z in enumerate((2.6, 7.3, 12.0)): ingot(x + (0.4, -0.5, 0.3)[n], 1.4, z, (TEAM, TEAM_D, TEAM)[n])
    for n, z in enumerate((5.0, 9.7)): ingot(x + (-0.3, 0.6)[n], 5.6, z, (TEAM_D, TEAM)[n])
    # A stag, by the back of the neck it lies across.
    x = 200
    k.part(LOAD, f, (x, 20, 0), (x, 20, -12))
    game(k, x, 20)


def tools(k):
    """What work is done with, a part for each: whatever its trade, a worker takes up the tool for it (see
    game/scripts/Detail/DetailedUnits.Trades.cs, whose `Tool` is in this order). Each has its grip at its own place, its
    shaft along y from there and its edge, its teeth or its hook towards z; what stands on the ground (the sawhorse,
    the stone being cut) has its foot there instead. They stand apart only so their voxels do."""
    ash, ash_d = (188, 146, 92), (156, 116, 70)
    edge = (206, 212, 222)
    k.part(FRAME, -1, (0, 0, 0), (0, 1, 0))
    k.box(-1, 0, -1, 1, 1, 1, BEAM_D)
    n = 0
    def tool(low=20):
        """The next one's place."""
        nonlocal n
        o = np.array(((n % 5 - 2) * 40.0, low, (n // 5 - 1.5) * 40.0))
        k.part(LOAD, 0, o, o + (0, 20, 0))
        n += 1
        return o
    def shaft(o, y0, y1, r=1.0, r2=None, col=ash, lean=0.0, wrap=(-3.5, 3.5)):
        """A shaft, its grip bound in the owner's colours."""
        k.rod(o + (0, y0, 0), o + (0, y1, lean), r, col, sides=6, r2=r2, jitter=0.04)
        if wrap: k.rod(o + (0, wrap[0], 0), o + (0, wrap[1], 0), r + 0.45, TEAM, sides=6, jitter=0.03)
    # An axe: a bearded blade, a poll behind, the shaft swelling at its foot.
    o = tool()
    shaft(o, -9, 22, 1.15, 0.95, wrap=(-3, 3))
    k.rod(o + (0, -11, -0.6), o + (0, -8.5, 0), 1.7, ash_d, sides=6, r2=1.2)
    k.box(*(o + (-1.7, 15.2, -3.6)), *(o + (1.7, 20.6, 2.4)), IRON_D, bevel=0.4)
    k.hull([o + p for p in ((-1.3, 15.8, 2), (1.3, 15.8, 2), (-1.3, 20, 2), (1.3, 20, 2), (-0.7, 12.6, 7.6), (0.7, 12.6, 7.6), (-0.7, 22, 7.6), (0.7, 22, 7.6))], IRON)
    k.hull([o + p for p in ((-0.7, 12.6, 7.6), (0.7, 12.6, 7.6), (-0.7, 22, 7.6), (0.7, 22, 7.6), (0, 11.4, 9.0), (0, 17.4, 10.4), (0, 23, 9.0))], edge)
    # A pickaxe: a point before, a chisel edge behind, both drooping.
    o = tool()
    shaft(o, -9, 22.5, 1.1, 1.35, wrap=(-3, 3))
    k.box(*(o + (-1.9, 18, -2.4)), *(o + (1.9, 22.4, 2.4)), IRON_D, bevel=0.4)
    for s in (1, -1):
        k.beam(o + (0, 20.4, 2 * s), o + (0, 19.6, 8 * s), 2.4, 3.0, IRON, w2=2.0, h2=2.4)
        if s > 0: k.beam(o + (0, 19.6, 7.8), o + (0, 16.4, 14.6), 2.0, 2.4, edge, w2=0.3, h2=0.4)
        else: k.beam(o + (0, 19.6, -7.8), o + (0, 17.2, -12.6), 2.0, 2.4, edge, w2=3.8, h2=0.5)
    # A hammer: a square face before, a claw behind.
    o = tool()
    shaft(o, -4.5, 13, 0.95, 0.85, wrap=(-4, 2.5))
    k.box(*(o + (-1.8, 10.6, -1.8)), *(o + (1.8, 14.4, 2.2)), IRON_D, bevel=0.4)
    k.rod(o + (0, 12.5, 2), o + (0, 12.5, 5.6), 2.15, IRON, sides=8)
    k.rod(o + (0, 12.5, 5.6), o + (0, 12.5, 6.2), 1.9, edge, sides=8)
    for s in (-1, 1): k.beam(o + (0.9 * s, 12.9, -1.6), o + (1.2 * s, 11.2, -6), 1.2, 1.8, IRON, w2=0.8, h2=0.6)
    # A mallet: a barrel of wood, hooped.
    o = tool()
    shaft(o, -4.5, 13, 0.95, 0.95, wrap=(-4, 2.5))
    k.rod(o + (0, 12.5, -5.4), o + (0, 12.5, 5.4), 3.2, PLANK, sides=8)
    for z in (-3.6, 3.6): k.rod(o + (0, 12.5, z - 0.6), o + (0, 12.5, z + 0.6), 3.45, IRON_D, sides=8)
    # A spade: a crosspiece at the top of its shaft, the blade dished, its edge bright.
    o = tool()
    shaft(o, -11, 13, 1.05, 1.15, wrap=(-3, 3))
    k.rod(o + (-3.6, -11.4, 0), o + (3.6, -11.4, 0), 1.15, ash_d, sides=6)
    k.rod(o + (0, 9.5, 0), o + (0, 14.5, 0.2), 1.6, IRON_D, sides=6, r2=1.9)
    for s in (-1, 1):
        k.hull([o + p for p in ((0, 13.5, -0.5), (0, 13.5, 0.5), (4.9 * s, 13.8, 0.7), (4.9 * s, 13.8, 1.5), (0, 24, -0.8), (0, 24, 0.1), (4.3 * s, 23, 0.5), (4.3 * s, 23, 1.2))], IRON)
        k.hull([o + p for p in ((0, 24, -0.8), (0, 24, 0.1), (4.3 * s, 23, 0.5), (4.3 * s, 23, 1.2), (0, 28.4, 0.2), (2.6 * s, 26.4, 0.7))], edge)
    # What it lifts: a clod, over the blade.
    o = tool()
    for (x, y, z), r, c in (((0, 19, 2.6), 4.6, TEAM), ((-2, 22.4, 2.2), 3.0, TEAM_D), ((2.4, 16.4, 2.4), 2.8, TEAM_D)):
        k.blob(o + (x, y, z), r, c, n=14, lump=0.2, squash=(1, 1, 0.8), jitter=0.04)
    # A hoe: a broad blade square to a long shaft.
    o = tool()
    shaft(o, -13, 24, 0.95, 0.95, wrap=(-3, 3))
    k.rod(o + (0, 22.4, 0), o + (0, 25, 0), 1.6, IRON_D, sides=6)
    k.beam(o + (0, 24, 0.4), o + (0, 23.4, 3.6), 1.5, 1.2, IRON_D)
    k.hull([o + p for p in ((-3, 24.4, 2.8), (3, 24.4, 2.8), (-3, 23.6, 2.8), (3, 23.6, 2.8), (-4.6, 21, 8), (4.6, 21, 8), (-4.6, 20.4, 7.8), (4.6, 20.4, 7.8))], IRON)
    k.hull([o + p for p in ((-4.6, 21, 8), (4.6, 21, 8), (-4.6, 20.4, 7.8), (4.6, 20.4, 7.8), (-4.8, 19.4, 9.8), (4.8, 19.4, 9.8))], edge)
    # A scythe: a peg to hold it by, the long blade curving away from its foot.
    o = tool()
    shaft(o, -13, 25, 1.0, 1.0, wrap=(-2.5, 2.5))
    k.rod(o + (0, -9, 0), o + (0, -9, 4.4), 0.9, ash_d, sides=6)
    k.rod(o + (0, 25, -1.2), o + (0, 25, 1.8), 1.5, IRON_D, sides=6)
    pts = [(1.4, 25.4, 3.6), (8.5, 26.6, 3.2), (15.5, 25.8, 2.4), (21.5, 22.8, 0.3)]
    for (z0, y0, w0), (z1, y1, w1) in zip(pts, pts[1:]):
        k.hull([o + p for p in ((-0.5, y0, z0), (0.5, y0, z0), (-0.5, y1, z1), (0.5, y1, z1), (-0.3, y0 - w0 * 0.55, z0), (0.3, y0 - w0 * 0.55, z0), (-0.3, y1 - w1 * 0.55, z1), (0.3, y1 - w1 * 0.55, z1))], IRON)
        k.hull([o + p for p in ((-0.3, y0 - w0 * 0.55, z0), (0.3, y0 - w0 * 0.55, z0), (-0.3, y1 - w1 * 0.55, z1), (0.3, y1 - w1 * 0.55, z1), (0, y0 - w0, z0), (0, y1 - w1, z1))], edge)
    # A crowbar: a claw at its tip, bent forward.
    o = tool()
    k.rod(o + (0, -10, 0), o + (0, 17, 0), 1.05, IRON_D, sides=6)
    k.rod(o + (0, -3, 0), o + (0, 3, 0), 1.5, TEAM, sides=6)
    k.beam(o + (0, 16.6, -0.2), o + (0, 20, 2.2), 2.0, 2.0, IRON, h2=1.7)
    k.beam(o + (0, 19.6, 1.8), o + (0, 20.4, 6.4), 2.2, 1.7, IRON_L, w2=3.4, h2=0.5)
    k.beam(o + (0, -9.6, 0), o + (0, -14, 0), 2.0, 2.0, IRON_L, w2=2.8, h2=0.5)
    # A fishing rod: whippy, a reel of line by the hand.
    o = tool()
    shaft(o, -9, 24, 1.0, 0.7, wrap=(-3, 3))
    k.rod(o + (0, 24, 0), o + (0, 47, 0.8), 0.7, ash_d, sides=5, r2=0.32)
    k.rod(o + (-1.6, 6.5, 1.6), o + (1.6, 6.5, 1.6), 1.7, ROPE, sides=7)
    # Its float.
    o = tool()
    k.rod(o + (0, 0, 0), o + (0, 1.5, 0), 1.5, (224, 218, 204), sides=8, r2=1.7)
    k.rod(o + (0, 1.5, 0), o + (0, 3.2, 0), 1.7, (208, 60, 44), sides=8, r2=0.8)
    k.rod(o + (0, 3.2, 0), o + (0, 5.6, 0), 0.35, (208, 60, 44), sides=5)
    # A saw: a bow of wood, the blade strung across it, its teeth towards z.
    o = tool()
    k.rod(o + (0, -2.5, -3.6), o + (0, 5, 5.4), 1.15, ash, sides=6)
    k.rod(o + (0, -1.6, -2.6), o + (0, 3, 2.9), 1.55, TEAM, sides=6)
    k.rod(o + (0, 2, -4.4), o + (0, 28, -4.4), 1.0, ash, sides=6)
    k.rod(o + (0, 0.6, -3.2), o + (0, 3, -4.6), 1.0, ash, sides=6)
    k.rod(o + (0, 27.4, -4.8), o + (0, 30.4, 5.4), 1.05, ash, sides=6)
    k.box(*(o + (-0.4, 4.4, 3.6)), *(o + (0.4, 30.2, 5.4)), IRON)
    for t in range(9 if k.lod == 0 else 4):
        w = 25.0 / (9 if k.lod == 0 else 4)
        y = 5 + t * w
        k.hull([o + p for p in ((-0.35, y, 5.2), (0.35, y, 5.2), (-0.35, y + w, 5.2), (0.35, y + w, 5.2), (0, y + w * 0.5, 7.0))], edge, jitter=0.03)
    # A chisel, for the other hand.
    o = tool()
    k.rod(o + (0, -5, 0), o + (0, 1.5, 0), 1.3, ash_d, sides=6)
    k.rod(o + (0, -5.8, 0), o + (0, -4.6, 0), 1.6, IRON_D, sides=6)
    k.beam(o + (0, 1.4, 0), o + (0, 8.4, 0), 1.3, 1.3, IRON, w2=2.6, h2=0.4)
    # A scrubbing brush, its bristles away from the hand.
    o = tool()
    k.box(*(o + (-2.6, 1.0, -5.4)), *(o + (2.6, 3.0, 5.4)), PLANK, bevel=0.5)
    k.box(*(o + (-1.4, -0.4, -2.2)), *(o + (1.4, 1.0, 2.2)), TEAM, bevel=0.3)
    k.box(*(o + (-2.2, 3.0, -5.0)), *(o + (2.2, 5.6, 5.0)), (214, 196, 148), bevel=0.2)
    # A trowel.
    o = tool()
    k.rod(o + (0, -3.6, 0), o + (0, 3, 0), 1.1, TEAM, sides=6)
    k.rod(o + (0, 3, 0), o + (0, 6, -0.9), 0.6, IRON_D, sides=5)
    k.hull([o + p for p in ((-2.2, 6, -0.6), (2.2, 6, -0.6), (0, 6, -1.6), (-2, 10, -0.6), (2, 10, -0.6), (0, 10, -1.6), (0, 14, -0.6))], IRON_L)
    # A sapling, its roots in a ball of earth.
    o = tool()
    k.blob(o + (0, -3.4, 0), 3.7, (104, 74, 50), n=16, lump=0.15, squash=(1, 0.85, 1))
    k.rod(o + (0, -1.4, 0), o + (0, 10, 0.5), 0.75, (120, 86, 54), sides=5, r2=0.45)
    for (x, y, z), r, c in (((0, 13, 0.6), 4.0, (92, 150, 62)), ((-2.8, 9.4, 1.4), 2.6, (76, 132, 52)), ((2.6, 10.4, -1.2), 2.8, (108, 168, 74))):
        k.blob(o + (x, y, z), r, c, n=13, lump=0.2)
    # What a sawyer stands at: a log laid across a pair of crossed legs, along x.
    o = tool(0)
    for x in (-8, 8):
        for s in (-1, 1): k.beam(o + (x, 0, 7.5 * s), o + (x, 27.5, -5 * s), 2.2, 2.2, BEAM if s > 0 else BEAM_D)
    k.rod(o + (-8, 12, 0), o + (8, 12, 0), 1.2, BEAM_D, sides=6)
    k.rod(o + (-19, 23.4, 0), o + (15, 23.4, 0), 4.6, (122, 88, 58), sides=9, r2=4.3)
    for x, r in ((-19, 3.8), (15, 3.5)): k.rod(o + (x - 0.4, 23.4, 0), o + (x + 0.4, 23.4, 0), r, PLANK_L, sides=9)
    # What a mason does: a rough stone on a stump.
    o = tool(0)
    k.rod(o + (0, 0, 0), o + (0, 12, 0), 8.4, BEAM_D, sides=9, r2=7.6)
    k.rod(o + (0, 12, 0), o + (0, 12.6, 0), 7.0, PLANK_L, sides=9)
    k.box(*(o + (-8, 12.6, -6)), *(o + (8, 23.6, 6)), STONE, bevel=1.2, face=0.07)
    k.box(*(o + (-8.4, 12.6, -5)), *(o + (-3, 25, 4.4)), STONE_L, bevel=1.6, face=0.08)
    # A fish, hung by its mouth.
    o = tool()
    k.hull([o + p for p in ((0, 0, 0), (0, -4, 2.4), (0, -4, -2.4), (1.4, -4.6, 0), (-1.4, -4.6, 0), (0, -9, 1.6), (0, -9, -1.6), (0.9, -8.6, 0), (-0.9, -8.6, 0), (0, -12, 0))], (150, 176, 196))
    k.hull([o + p for p in ((0.3, -11, 0), (-0.3, -11, 0), (0, -15, 2.8), (0, -13.4, 0), (0, -15, -2.8))], (112, 138, 162))
    # A hunter's bow, its back towards z, its string (the game draws it) from tip to tip on the other side.
    o = tool(28)
    yew, yew_d, horn = (176, 118, 66), (142, 92, 52), (222, 210, 184)
    k.rod(o + (0, -3.2, 0), o + (0, 3.2, 0), 1.35, TEAM, sides=6, jitter=0.03)
    limb = [(3.0, 0.1, 1.15), (9.0, 0.3, 1.1), (15.5, -1.5, 0.95), (20.5, -4.3, 0.8), (24.0, -6.9, 0.62), (26.0, -7.3, 0.5)]
    for s in (-1, 1):
        for q, ((y0, z0, r0), (y1, z1, r1)) in enumerate(zip(limb, limb[1:])):
            k.rod(o + (0, s * y0, z0), o + (0, s * y1, z1), r0, yew if q % 2 == 0 else yew_d, sides=6 if k.lod == 0 else 4, r2=r1, jitter=0.03)
        k.rod(o + (0, s * 8.2, 0.3), o + (0, s * 9.8, 0.25), 1.5, yew_d, sides=6)                      # bound
        k.rod(o + (0, s * 25.6, -7.3), o + (0, s * 27.2, -6.7), 0.62, horn, sides=5, r2=0.3)              # the nock
    # Its quiver, hung at the belt by the strap at its mouth, arrows in it.
    o = tool(28)
    k.rod(o + (0, -15, 0), o + (0, 1.5, 0), 2.1, LEATHER, sides=8, r2=2.9)
    k.rod(o + (0, -15.6, 0), o + (0, -14.2, 0), 2.35, LEATHER_D, sides=8)
    k.ring(o + (0, 1.2, 0), 1, 2.3, 3.25, 0.8, LEATHER_D, n=8)
    k.rod(o + (0, -7.5, 0), o + (0, -5.5, 0), 2.95, TEAM, sides=8)
    for q, (x, z, y) in enumerate(((-1.2, 0.6, 6.4), (0.9, 1.0, 7.2), (0.2, -1.2, 6.8), (1.4, -0.6, 5.8), (-0.9, -0.9, 5.4))[:5 if k.lod == 0 else 3]):
        k.rod(o + (x * 0.8, 0, z * 0.8), o + (x, y, z), 0.28, ash, sides=4)
        k.beam(o + (x, y - 3.2, z), o + (x, y - 0.3, z), 1.5, 0.25, (224, 216, 200) if q % 2 else (196, 84, 60), w2=1.1)
        if k.lod == 0: k.beam(o + (x, y - 3.2, z), o + (x, y - 0.3, z), 0.25, 1.5, (224, 216, 200), h2=1.1)
    # A horseman's sabre: a curved blade, its edge towards z, a bow of brass over the knuckles.
    o = tool()
    brass = (206, 164, 84)
    curve = [(3.0, 0.0, 1.5), (9.5, 0.9, 1.5), (16.0, 1.1, 1.45), (22.5, 0.2, 1.4), (28.0, -1.8, 1.2), (32.5, -4.6, 0.25)]
    k.rod(o + (0, -3.6, 0.2), o + (0, 2.4, 0), 0.95, LEATHER_D, sides=6)
    k.rod(o + (0, -4.9, 0.6), o + (0, -3.4, 0.2), 1.25, brass, sides=6)
    k.box(*(o + (-0.9, 2.2, -2.6)), *(o + (0.9, 3.4, 3.4)), brass, bevel=0.3)
    for (y0, z0), (y1, z1) in (((2.8, 3.0), (0.4, 4.0)), ((0.4, 4.0), (-3.0, 3.2)), ((-3.0, 3.2), (-4.4, 0.8))):
        k.rod(o + (0, y0, z0), o + (0, y1, z1), 0.5, brass, sides=5)
    for (y0, z0, w0), (y1, z1, w1) in zip(curve, curve[1:]):
        k.hull([o + p for p in ((-0.5, y0, z0 - w0), (0.5, y0, z0 - w0), (-0.5, y1, z1 - w1), (0.5, y1, z1 - w1), (-0.35, y0, z0 + w0 * 0.3), (0.35, y0, z0 + w0 * 0.3), (-0.35, y1, z1 + w1 * 0.3), (0.35, y1, z1 + w1 * 0.3))], IRON_L)
        k.hull([o + p for p in ((-0.35, y0, z0 + w0 * 0.3), (0.35, y0, z0 + w0 * 0.3), (-0.35, y1, z1 + w1 * 0.3), (0.35, y1, z1 + w1 * 0.3), (0, y0, z0 + w0), (0, y1, z1 + w1))], edge)
    # Its scabbard, where the blade is while it is in there.
    o = tool()
    for q, ((y0, z0, w0), (y1, z1, w1)) in enumerate(zip(curve, curve[1:])):
        k.rod(o + (0, y0 + 0.4, z0), o + (0, y1 + 0.4, z1), 1.9, LEATHER if q < 4 else brass, sides=6, r2=1.85 if q < 4 else 0.9)
    for q in (0, 2): k.rod(o + (0, curve[q][0] + 0.6, curve[q][1]), o + (0, curve[q][0] + 2.4, curve[q][1] + 0.15), 2.3, (brass, TEAM)[q // 2], sides=6)


MACHINES = {'catapult': catapult, 'battering_ram': battering_ram, 'siege_tower': siege_tower, 'cart': cart, 'pack': pack, 'burden': burden,
            'tools': tools}


# --- writing them -----------------------------------------------------------------------------------------------

def voxels(k):
    """The pieces in voxels, on a grid with the unit's middle in its own: cells (x, y, z), palette and each one's part."""
    lo = np.min([s[2] for s in k.solid], 0)
    hi = np.max([s[3] for s in k.solid], 0)
    hx, hz = (int(math.ceil(max(-lo[a], hi[a]))) + 1 for a in (0, 2))
    shape = (2 * hx, int(math.ceil(hi[1])) + 1, 2 * hz)
    cells, part, pal = np.zeros(shape, np.uint8), np.zeros(shape, np.uint8), []
    for p, planes, a, b, col in k.solid:
        col = (col[0], 0, col[0]) if col[3] == 0 else tuple(col[:3])
        col = tuple(int(round(v / 6) * 6) for v in col) if col[1] or col[2] != col[0] else col
        if col not in pal:
            if len(pal) < 250: pal.append(col)
            else: col = min(pal, key=lambda q: sum((u - v) ** 2 for u, v in zip(q, col)) + (1e6 if (q[1] == 0) != (col[1] == 0) else 0))
        i0 = np.maximum(np.floor(a - 0.5).astype(int) + (hx, 0, hz), 0)
        i1 = np.minimum(np.ceil(b + 0.5).astype(int) + (hx, 0, hz), np.array(shape))
        g = np.stack(np.meshgrid(*[np.arange(i0[d], i1[d]) for d in range(3)], indexing='ij'), -1) + 0.5 - (hx, 0, hz)
        inside = (g @ planes[:, :3].T + planes[:, 3] <= 0.42).all(-1)
        box = tuple(slice(i0[d], i1[d]) for d in range(3))
        cells[box][inside] = pal.index(col) + 1
        part[box][inside] = p + 1
    return cells, pal, part, (hx, hz)


def pack(path, data):
    with gzip.GzipFile(path, 'wb', mtime=0) as fh: fh.write(bytes(data))


def write(name, make):
    near, lite = Kit(0, seed=len(name)), Kit(1, seed=len(name))
    make(near); make(lite)
    assert near.parts == lite.parts
    cells, pal, part, (hx, hz) = voxels(near)
    X, Y, Z = cells.shape
    pack(f'{LOW}/{name}.vox.gz', b'VOXC' + struct.pack('<4i', X, Y, Z, len(pal)) + bytes(np.array(pal, np.uint8)) + cells.transpose(2, 1, 0).tobytes())
    shift = np.array((hx, 0, hz), float)
    for k, suffix in ((near, ''), (lite, '_lite')):
        v = (np.array(k.tris) + shift).astype('<f4')                                 # triangles, corners, xyz
        out = np.zeros((len(v), 3), dtype=[('p', '<f4', 3), ('c', 'u1', 4)])
        out['p'] = v
        out['c'] = np.array(k.cols, np.uint8)[:, None]
        pack(f'{LOW}/{name}{suffix}.msh.gz', b'MSHC' + struct.pack('<i', len(v)) + out.tobytes())
    b = bytearray(b'RIGM' + struct.pack('<i', 1) + struct.pack('<ff', Y, Z) + struct.pack('<i', len(near.parts)))
    for kind, above, joint, end in near.parts:
        b += struct.pack('<ii', kind, above) + struct.pack('<3f', *(np.array(joint) + shift)) + struct.pack('<3f', *(np.array(end) + shift))
    b += struct.pack('<3i', X, Y, Z) + part.transpose(2, 1, 0).tobytes()
    for k in (near, lite):
        b += struct.pack('<i', len(k.of)) + bytes(p + 1 for p in k.of) + bytes(3 * len(k.of))
    pack(f'{LOW}/{name}.machine.gz', b)
    print(f'{name}: {len(near.parts)} parts, {len(near.tris)} triangles close up, {len(lite.tris)} further out, {X}x{Y}x{Z} voxels, {len(pal)} colours')
    return near


def preview(path, kits):
    """Each from the side, the front, behind and above a corner, flat-shaded."""
    from PIL import Image, ImageDraw
    S, tiles = 4, []
    views = ((90, 0), (0, 0), (180, 0), (35, 35))
    for name, k in kits:
        t = np.array(k.tris)
        c = np.array(k.cols, float)
        team = c[:, 3] == 0
        c[team, 1] = c[team, 0] * 0.16; c[team, 2] = c[team, 0] * 0.2
        row = []
        for yaw, pitch in views:
            a, b = math.radians(yaw), math.radians(pitch)
            R = np.array(((math.cos(a), 0, -math.sin(a)), (math.sin(a) * -math.sin(b), math.cos(b), -math.cos(a) * math.sin(b)),
                          (math.sin(a) * math.cos(b), math.sin(b), math.cos(a) * math.cos(b))))
            p = t @ R.T
            n = np.cross(p[:, 1] - p[:, 0], p[:, 2] - p[:, 0])
            n /= np.linalg.norm(n, axis=1, keepdims=True) + 1e-9
            lo, hi = p.min((0, 1)), p.max((0, 1))
            im = Image.new('RGB', (int((hi[0] - lo[0]) * S) + 8, int((hi[1] - lo[1]) * S) + 8), (58, 92, 60))
            d = ImageDraw.Draw(im)
            light = 0.5 + 0.5 * np.clip(n @ (np.array((0.35, 0.75, 0.55)) / 1.0), 0, 1)
            for i in np.argsort(p[:, :, 2].max(1) + p[:, :, 2].mean(1)):
                if n[i, 2] <= 0: continue
                d.polygon([((q[0] - lo[0]) * S + 4, (hi[1] - q[1]) * S + 4) for q in p[i]], fill=tuple(int(min(255, v * light[i])) for v in c[i, :3]))
            row.append(im)
        tile = Image.new('RGB', (sum(i.width for i in row) + 24, max(i.height for i in row)), (58, 92, 60))
        x = 0
        for i in row: tile.paste(i, (x, tile.height - i.height)); x += i.width + 8
        tiles.append(tile)
    out = Image.new('RGB', (max(t.width for t in tiles), sum(t.height for t in tiles)), (58, 92, 60))
    y = 0
    for t in tiles: out.paste(t, (0, y)); y += t.height
    out.save(path)


def main(argv):
    shown = [a.split('=', 1)[1] for a in argv if a.startswith('--preview=')]
    names = [a for a in argv if not a.startswith('--')] or list(MACHINES)
    kits = [(n, write(n, MACHINES[n])) for n in names]
    if shown: preview(shown[0], kits)


if __name__ == '__main__':
    main(sys.argv[1:])
