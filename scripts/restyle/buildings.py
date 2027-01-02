"""Sculpted building models, made from scratch in Blender (bpy): chunky, storybook shapes (a fat thatch roof
sagging along its ridge, a leaning chimney, bowed timbers, a foundation of lumpy stones), each part in a flat
colour, then written as triangles for the game (game/scripts/BuildingModels.cs).

Units are blocks. Blender's x is the game's x, Blender's y the game's z (the door is on +y, the game's +z side) and
Blender's z is up. The building's footprint is 0..W by 0..D; parts may reach out over it (eaves, steps).

Writes game/models/buildings/NAME.msh.gz: "MSHC", int32 triangle count, then per corner three float32 (x, y up,
z in blocks from the footprint's corner) and four bytes R, G, B, A: A 255 a plain colour, A 0 the owner's colour
(R its shade), A 128 glass that lights up at night, A 160 fire that always glows.

Usage: python3 scripts/restyle/buildings.py [NAME ...]   (default: every model)"""
import sys, os, gzip, struct, math, random, zlib
import bpy, bmesh
from mathutils import Vector, noise

OUT = os.path.join(os.path.dirname(__file__), '..', '..', 'game', 'models', 'buildings')
TEAM, GLASS, EMBER, SOULFIRE = 'team', 'glass', 'ember', 'soulfire'

# --- the palette ----------------------------------------------------------------------------------------------
THATCH, THATCH_D, THATCH_L = (0.74, 0.54, 0.25), (0.48, 0.32, 0.14), (0.84, 0.64, 0.32)
PLASTER, PLASTER_D = (0.95, 0.90, 0.78), (0.86, 0.80, 0.68)
TIMBER, TIMBER_D = (0.40, 0.25, 0.14), (0.28, 0.17, 0.10)
STONE, STONE_D, STONE_L = (0.58, 0.57, 0.55), (0.44, 0.43, 0.43), (0.70, 0.69, 0.66)
DOOR, IRON = (0.52, 0.31, 0.16), (0.22, 0.22, 0.25)
LEAF, LEAF_D, RED, YELLOW = (0.32, 0.60, 0.22), (0.22, 0.45, 0.16), (0.88, 0.22, 0.18), (0.98, 0.82, 0.25)
SLATE, SLATE_D = (0.30, 0.34, 0.44), (0.22, 0.25, 0.33)
TILE, TILE_D = (0.62, 0.34, 0.24), (0.46, 0.25, 0.18)
LOG, LOG_D, LOG_END = (0.52, 0.34, 0.19), (0.40, 0.25, 0.13), (0.80, 0.63, 0.40)
GOLD = (0.95, 0.72, 0.20)

parts = []  # (object, colour or TEAM/GLASS, shade jitter)
rng = random.Random(7)


def reset():
    parts.clear()
    bpy.ops.wm.read_factory_settings(use_empty=True)


def add(o, col, jitter=0.05):
    parts.append((o, col, jitter))
    return o


def turn_out(bm):
    """Winds every closed piece of the mesh so that its faces look out of it. The game takes a face's front from the
    order of its corners: a piece wound inside out shows its far inner faces while its building is whole, and turns
    dark once the building is damaged and both sides of its skin are drawn. recalc_face_normals alone is not enough:
    it goes by the normals the faces had before their corners were moved (a cylinder laid on its side by swapping two
    axes is a mirror of itself), and it can take a thin plate's outside for its inside. So what decides is the piece's
    volume taken by its faces' winding, which is below zero when they look inward
    (tests/Sim.Tests/BuildingModelTests.cs checks the files the same way)."""
    bm.normal_update()
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    seen = set()
    for first in bm.faces:
        if first in seen: continue
        seen.add(first)
        island, todo = [], [first]
        while todo:
            f = todo.pop()
            island.append(f)
            for e in f.edges:
                for g in e.link_faces:
                    if g not in seen:
                        seen.add(g); todo.append(g)
        if any(len(e.link_faces) != 2 for f in island for e in f.edges): continue  # an open sheet has no inside
        corners = [v.co for f in island for v in f.verts]
        mid = sum(corners, Vector()) / len(corners)
        volume = 0.0
        for f in island:
            vs = [v.co - mid for v in f.verts]
            vs = vs[-1:] + vs[:-1]  # the fan write() cuts a face into, from its last corner: a warped face counts as written
            for k in range(1, len(vs) - 1):
                volume += vs[0].dot(vs[k].cross(vs[k + 1]))
        if volume < 0: bmesh.ops.reverse_faces(bm, faces=island)


def obj(bm, col, jitter=0.05):
    me = bpy.data.meshes.new('p')
    turn_out(bm)
    bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new('p', me)
    bpy.context.scene.collection.objects.link(o)
    return add(o, col, jitter)


def box(x0, y0, z0, x1, y1, z1, col, bevel=0.0, jitter=0.05, wonk=0.0):
    # Given from its far corner to its near one a box would be a mirror of itself, and its bevel would grow outward.
    x0, x1, y0, y1, z0, z1 = min(x0, x1), max(x0, x1), min(y0, y1), max(y0, y1), min(z0, z1), max(z0, z1)
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = Vector(((x0 + x1) / 2 + v.co.x * (x1 - x0), (y0 + y1) / 2 + v.co.y * (y1 - y0), (z0 + z1) / 2 + v.co.z * (z1 - z0)))
        if wonk:
            v.co += Vector((rng.uniform(-wonk, wonk), rng.uniform(-wonk, wonk), rng.uniform(-wonk, wonk) * 0.5))
    if bevel:
        bmesh.ops.bevel(bm, geom=bm.edges[:] + bm.verts[:], offset=bevel, segments=2 if bevel >= 0.06 else 1, affect='EDGES')
    return obj(bm, col, jitter)


def beam(a, b, w, col, h=None, jitter=0.04):
    """A square timber from a to b, w across (h tall if given)."""
    a, b = Vector(a), Vector(b)
    d = (b - a); L = d.length; d.normalize()
    up = Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))
    s = d.cross(up).normalized(); u = s.cross(d).normalized()
    hw, hh = w / 2, (h if h is not None else w) / 2
    bm = bmesh.new()
    vs = []
    for end in (a, b):
        for (i, j) in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            vs.append(bm.verts.new(end + s * hw * i + u * hh * j))
    f = [bm.faces.new(vs[0:4]), bm.faces.new(vs[4:8][::-1])]
    for i in range(4):
        bm.faces.new((vs[i], vs[(i + 1) % 4], vs[4 + (i + 1) % 4], vs[4 + i]))
    return obj(bm, col, jitter)


def cyl(x, y, z, r, h, col, verts=8, r2=None, axis='Z', jitter=0.05):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=verts, radius1=r, radius2=r if r2 is None else r2, depth=h)
    for v in bm.verts:
        c = v.co.copy()
        if axis == 'X': c = Vector((c.z, c.y, c.x))
        elif axis == 'Y': c = Vector((c.x, c.z, c.y))
        v.co = c + Vector((x, y, z))
    return obj(bm, col, jitter)


def blob(x, y, z, rx, ry, rz, col, seg=6, lump=0.15, jitter=0.06):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=1, radius=1.0)
    for v in bm.verts:
        n = noise.noise(v.co * 2.3 + Vector((x * 3.1, y * 1.7, z * 2.9)))
        v.co = Vector((x + v.co.x * rx * (1 + lump * n), y + v.co.y * ry * (1 + lump * n), z + v.co.z * rz * (1 + lump * n)))
    return obj(bm, col, jitter)


def prism(pts, y0, y1, col, jitter=0.04):
    """An outline in (x, z) pushed along y from y0 to y1."""
    bm = bmesh.new()
    f = [bm.verts.new((x, y0, z)) for x, z in pts]
    b = [bm.verts.new((x, y1, z)) for x, z in pts]
    bm.faces.new(f); bm.faces.new(b[::-1])
    n = len(pts)
    for i in range(n):
        bm.faces.new((f[i], f[(i + 1) % n], b[(i + 1) % n], b[i]))
    return obj(bm, col, jitter)


def prism_x(pts, x0, x1, col, jitter=0.04):
    """An outline in (y, z) pushed along x from x0 to x1."""
    bm = bmesh.new()
    f = [bm.verts.new((x0, y, z)) for y, z in pts]
    b = [bm.verts.new((x1, y, z)) for y, z in pts]
    bm.faces.new(f); bm.faces.new(b[::-1])
    n = len(pts)
    for i in range(n):
        bm.faces.new((f[i], f[(i + 1) % n], b[(i + 1) % n], b[i]))
    return obj(bm, col, jitter)


# --- big pieces ---------------------------------------------------------------------------------------------------

def stones(x0, y0, x1, y1, h, courses=2, col=STONE):
    """A foundation of lumpy stones round the footprint, `courses` high, reaching up to h."""
    ch = h / courses
    for c in range(courses):
        z = c * ch + ch / 2
        for side in range(4):
            if side == 0: a, b, fixed, along_x = x0, x1, y0, True
            elif side == 1: a, b, fixed, along_x = x0, x1, y1, True
            elif side == 2: a, b, fixed, along_x = y0, y1, x0, False
            else: a, b, fixed, along_x = y0, y1, x1, False
            t = a + (0.25 if c % 2 else 0.0)
            while t < b - 0.05:
                w = rng.uniform(0.45, 0.8)
                m = min(t + w, b)
                cx = (t + m) / 2
                pal = rng.choice((STONE, STONE, STONE_D, STONE_L))
                if along_x: blob(cx, fixed, z, (m - t) / 2 + 0.04, 0.2, ch / 2 + 0.03, pal, lump=0.12)
                else: blob(fixed, cx, z, 0.2, (m - t) / 2 + 0.04, ch / 2 + 0.03, pal, lump=0.12)
                t = m
    box(x0 + 0.1, y0 + 0.1, 0, x1 - 0.1, y1 - 0.1, h, STONE_D)


def piece(corners_lo, corners_hi, col, jit=0.04):
    """A solid from two rings of corners (the same count), its ends capped: a plate, a curved tile, a bundle."""
    bm = bmesh.new()
    lo = [bm.verts.new(c) for c in corners_lo]
    hi = [bm.verts.new(c) for c in corners_hi]
    n = len(lo)
    bm.faces.new(lo[::-1]); bm.faces.new(hi)
    for i in range(n):
        bm.faces.new((lo[i], lo[(i + 1) % n], hi[(i + 1) % n], hi[i]))
    return obj(bm, col, jit)


def cover(kind, side, at, x0, x1, rows, col, col_d, col_l):
    """Lays a roof side in separate pieces, each course staggered by half a piece on the one below and each piece
    tilted up at its foot so it overlaps the next course down, in shades of the roof's colours:
    'tile' curved clay tiles, 'slate' slates with clipped corners, 'shingle' wooden shingles, 'thatch' bundles of
    reed with ragged feet."""
    width = {'tile': 0.3, 'slate': 0.34, 'shingle': 0.3, 'thatch': 0.27}[kind]
    rows = {'tile': rows + 3, 'slate': rows + 3, 'shingle': rows + 3, 'thatch': rows + 2}[kind]
    span = x1 - x0
    count = max(2, int(round(span / width)))
    w = span / count
    shades = (col, col, col_l, col, col_d if kind != 'thatch' else col_l)
    for j in range(rows):
        t0 = j / rows
        t1 = min(1.0, (j + 1.45) / rows)
        off = 0.5 if j % 2 else 0.0
        k0 = -1 if off else 0
        for k in range(k0, count):
            xa = x0 + (k + off) * w
            xb = xa + w
            xa, xb = max(x0, xa), min(x1, xb)
            if xb - xa < w * 0.3: continue
            xm = (xa + xb) / 2
            c = rng.choice(shades)
            foot = t0 - (rng.uniform(0.0, 0.05) if kind == 'thatch' and j == 0 else 0.0)
            pa, up, n = at(side, xm, max(0.0, foot))
            pb, _, _ = at(side, xm, t1)
            lift_a = {'tile': 0.07, 'slate': 0.06, 'shingle': 0.07, 'thatch': 0.1}[kind] + rng.uniform(-0.01, 0.015)
            lift_b = 0.015
            ax = Vector((1, 0, 0))
            hw = (xb - xa) / 2 * (0.94 if kind != 'thatch' else 1.1)
            if kind == 'thatch':
                # A bundle: a five-sided cone lying along the slope, fat at the foot, its foot ragged.
                ring_a, ring_b = [], []
                ra, rb = hw * 1.15, hw * 0.8
                ca = pa + n * (lift_a + ra * 0.35)
                cb = pb + n * (lift_b + rb * 0.3)
                for q in range(6):
                    ang = math.pi * (0.05 + 0.9 * q / 5)
                    v = ax * math.cos(ang) + n * math.sin(ang) * 0.9
                    ring_a.append(ca + v * ra - n * ra * 0.35)
                    ring_b.append(cb + v * rb - n * rb * 0.3)
                piece(ring_a, ring_b, c, 0.05)
            elif kind == 'tile':
                # A curved clay tile: a half-round channel, narrower at its head.
                ring_a, ring_b = [], []
                for q in range(5):
                    ang = math.pi * q / 4
                    va = ax * math.cos(ang) * hw + n * math.sin(ang) * hw * 0.55
                    vb = ax * math.cos(ang) * hw * 0.85 + n * math.sin(ang) * hw * 0.45
                    ring_a.append(pa + n * lift_a + va)
                    ring_b.append(pb + n * lift_b + vb)
                piece(ring_a, ring_b, c, 0.04)
            else:
                # A slate (corners clipped) or a wooden shingle (square, with a split now and then): a thin plate.
                th = 0.035 if kind == 'slate' else 0.045
                clip = hw * 0.35 if kind == 'slate' else 0.0
                tw = rng.uniform(-0.04, 0.04)  # a little askew
                a0, b0 = pa + n * lift_a, pb + n * lift_b
                outline = [a0 - ax * (hw - clip), a0 + ax * (hw - clip), a0 + ax * hw + up * clip * 1.2, b0 + ax * hw, b0 - ax * hw,
                           a0 - ax * hw + up * clip * 1.2]
                outline = [q + up * (tw * (q - a0).dot(ax)) for q in outline]
                piece(outline, [q + n * th for q in outline], c, 0.05)


def gable_roof(x0, x1, y0, y1, eave, ridge, thick, col, col_d, col_l, sag=0.12, over=0.45, rows=5, lumpy=True, along_x=True,
               step=0.13, kind=None):
    """A gable roof: two thick slabs from the eaves (y0, y1 out past the walls) up to a ridge running along x from
    x0 to x1, sagging in the middle, laid in courses: each course a strip of its own whose lower edge stands proud of
    the one below by `step`, so the roof reads in bold bands with a shadow under each; lumpy for thatch."""
    segs = 10
    mid = (y0 + y1) / 2

    def surface(side, i, t):
        """The roof's underlying surface at strip column i (of segs) and t from eave (0) to ridge (1)."""
        ye = y0 - over if side == 0 else y1 + over
        x = x0 + (x1 - x0) * i / segs
        s = sag * math.sin(math.pi * i / segs)
        y = ye + (mid - ye) * t
        z = eave + (ridge - eave) * t - s * t - 0.06 * math.sin(math.pi * t)
        return Vector((x, y, z))

    def slab(side, t0, t1, lift0, lift1, colour, jit, lump, bottom_drop):
        """A strip of roof from t0 to t1, its top `lift` over the surface (lift0 at its lower edge, lift1 at its top)."""
        bm = bmesh.new()
        n_up = Vector((0, -1 if side == 0 else 1, 1)).normalized()
        n_up = Vector((0, n_up.y * 0.35, 1)).normalized()
        steps_t = 3
        top, bot = [], []
        for i in range(segs + 1):
            rt, rb = [], []
            for j in range(steps_t + 1):
                u = j / steps_t
                t = t0 + (t1 - t0) * u
                p = surface(side, i, t)
                lift = lift0 + (lift1 - lift0) * u
                q = p + n_up * lift
                if lump and 0 < i < segs:
                    q += n_up * (lump * noise.noise(Vector((p.x * 1.9, p.y * 2.3 + j * 0.7, side * 5.0 + t0 * 9))))
                if j == 0 and 0 < i < segs:
                    q.z -= rng.uniform(0, lump * 0.8)  # a ragged lower edge
                rt.append(bm.verts.new(q))
                rb.append(bm.verts.new(p - Vector((0, 0, bottom_drop))))
            top.append(rt); bot.append(rb)
        for i in range(segs):
            for j in range(steps_t):
                bm.faces.new((top[i][j], top[i + 1][j], top[i + 1][j + 1], top[i][j + 1]))
                bm.faces.new((bot[i][j], bot[i][j + 1], bot[i + 1][j + 1], bot[i + 1][j]))
            bm.faces.new((top[i][0], bot[i][0], bot[i + 1][0], top[i + 1][0]))
            bm.faces.new((top[i][steps_t], top[i + 1][steps_t], bot[i + 1][steps_t], bot[i][steps_t]))
        for j in range(steps_t):
            bm.faces.new((top[0][j], top[0][j + 1], bot[0][j + 1], bot[0][j]))
            bm.faces.new((top[segs][j], bot[segs][j], bot[segs][j + 1], top[segs][j + 1]))
        return obj(bm, colour, jit)

    def at(side, x, t):
        """The surface at any x (not only a strip column), with the slope's direction up it and its normal."""
        i = (x - x0) / (x1 - x0) * segs
        p = surface(side, i, t)
        up = (surface(side, i, min(1.0, t + 0.02)) - surface(side, i, max(0.0, t - 0.02))).normalized()
        n = Vector((1, 0, 0)).cross(up) if side == 0 else up.cross(Vector((1, 0, 0)))
        if n.z < 0: n = -n
        return p, up, n.normalized()

    if kind:
        for side in (0, 1):
            slab(side, 0.0, 1.0, 0.0, 0.0, col_d, 0.03, 0.0, thick)
            cover(kind, side, at, x0, x1, rows, col, col_d, col_l)
        return ridge

    for side in (0, 1):
        # The body of the roof, its thick edge showing at the eaves and the gables.
        slab(side, 0.0, 1.0, 0.0, 0.0, col_d, 0.03, 0.0, thick)
        for j in range(rows):
            t0 = j / rows - (0.0 if j == 0 else 0.02)
            t1 = min(1.0, (j + 1) / rows + 0.04)
            colour = col_l if j % 2 == 1 else col
            if j == 0: colour = col
            slab(side, t0, t1, step * (1.0 + 0.15 * (rows - j) / rows), 0.02 + 0.02 * j / rows, colour, 0.06, 0.06 if lumpy else 0.0, 0.0)
    return ridge


def wall_box(x0, y0, x1, y1, z0, z1, col, lean=0.04):
    """Walls as one box, a little narrower at the top and pushed about, so they are not ruler-straight."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    for v in bm.verts:
        top = v.co.z > 0
        sx = (x1 - x0) * (1 - (lean if top else 0)); sy = (y1 - y0) * (1 - (lean if top else 0))
        v.co = Vector((cx + v.co.x * sx + (rng.uniform(-0.03, 0.03) if top else 0), cy + v.co.y * sy, z0 + (v.co.z + 0.5) * (z1 - z0)))
    # Rounded corners, so the walls are not a sharp box.
    upright = [e for e in bm.edges if abs(e.verts[0].co.z - e.verts[1].co.z) > 0.1]
    bmesh.ops.bevel(bm, geom=upright, offset=0.12, segments=2, affect='EDGES')
    return obj(bm, col, 0.02)


def window(x, y, z, w, h, facing, shutters=TEAM, box_=None):
    """A window on the wall facing facing ('+y', '-y', '+x', '-x') with its middle at (x, y, z): glass a little
    set in, a timber frame, shutters thrown open and a sill."""
    d = {'+y': (0, 1), '-y': (0, -1), '+x': (1, 0), '-x': (-1, 0)}[facing]
    ux, uy = (1, 0) if d[1] else (0, 1)
    def at(u, out):
        return (x + ux * u + d[0] * out, y + uy * u + d[1] * out)
    def slab(u0, u1, z0, z1, o0, o1, col):
        a, b = at(u0, o0), at(u1, o1)
        box(min(a[0], b[0]), min(a[1], b[1]), z0, max(a[0], b[0]), max(a[1], b[1]), z1, col)
    slab(-w / 2, w / 2, z - h / 2, z + h / 2, -0.02, 0.02, GLASS)
    slab(-w / 2 - 0.07, w / 2 + 0.07, z - h / 2 - 0.08, z - h / 2, 0, 0.12, TIMBER)
    slab(-w / 2 - 0.07, w / 2 + 0.07, z + h / 2, z + h / 2 + 0.08, 0, 0.08, TIMBER)
    slab(-w / 2 - 0.07, -w / 2, z - h / 2, z + h / 2, 0, 0.08, TIMBER)
    slab(w / 2, w / 2 + 0.07, z - h / 2, z + h / 2, 0, 0.08, TIMBER)
    slab(-0.025, 0.025, z - h / 2, z + h / 2, 0, 0.05, TIMBER_D)
    slab(-w / 2, w / 2, z - 0.025, z + 0.025, 0, 0.05, TIMBER_D)
    if shutters:
        slab(-w / 2 - 0.07 - w / 2 - 0.02, -w / 2 - 0.09, z - h / 2, z + h / 2, 0.02, 0.07, shutters)
        slab(w / 2 + 0.09, w / 2 + 0.07 + w / 2 + 0.02, z - h / 2, z + h / 2, 0.02, 0.07, shutters)
    if box_:
        slab(-w / 2 - 0.05, w / 2 + 0.05, z - h / 2 - 0.3, z - h / 2 - 0.08, 0.02, 0.24, TIMBER)
        for i in range(5):
            u = -w / 2 + (i + 0.5) * w / 5
            p = at(u, 0.14)
            blob(p[0], p[1], z - h / 2 - 0.02, 0.1, 0.1, 0.09, rng.choice(box_), lump=0.3)


def door(x, y, w, h, facing='+y', col=DOOR):
    d = 1 if facing == '+y' else -1
    # An arched plank door in a timber frame, a stone step.
    pts = [(x - w / 2, 0.0), (x + w / 2, 0.0), (x + w / 2, h - w / 2)]
    for i in range(1, 6):
        a = math.pi * i / 6
        pts.append((x + math.cos(a) * w / 2, h - w / 2 + math.sin(a) * w / 2))
    pts.append((x - w / 2, h - w / 2))
    prism(pts, y - 0.02 * d, y + 0.04 * d, col, 0.03)
    for i in (-1, 1):
        beam((x + i * (w / 2 + 0.06), y + 0.07 * d, 0), (x + i * (w / 2 + 0.06), y + 0.07 * d, h - w / 2), 0.12, TIMBER_D)
    for zz in (0.3, h - w / 2 - 0.15):
        box(x - w / 2, y + 0.04 * d, zz, x + w / 2, y + 0.07 * d, zz + 0.06, IRON)
    blob(x + w / 4, y + 0.09 * d, h * 0.45, 0.04, 0.04, 0.04, GOLD)
    box(x - w / 2 - 0.2, y, -0.05, x + w / 2 + 0.2, y + 0.45 * d if d > 0 else y, 0.12, STONE_L, 0.03)


# --- the models -------------------------------------------------------------------------------------------------

def house():
    """The cottage, 4 by 4: a fat golden thatch over half-timbered walls on lumpy stones, a leaning chimney."""
    W, D = 4.0, 4.0
    WALL0, WALL1 = 0.45, 2.95
    stones(0.05, 0.05, W - 0.05, D - 0.05, 0.5)
    wall_box(0.2, 0.2, W - 0.2, D - 0.2, WALL0, WALL1, PLASTER)
    # The frame: corner posts, a rail at the floor, one between storeys, a top plate, braces.
    for (x, y) in ((0.2, 0.2), (W - 0.2, 0.2), (0.2, D - 0.2), (W - 0.2, D - 0.2)):
        beam((x, y, WALL0), (x + rng.uniform(-0.04, 0.04), y, WALL1 + 0.05), 0.22, TIMBER_D)
    for y in (0.16, D - 0.16):
        beam((0.2, y, 0.52), (W - 0.2, y, 0.52), 0.15, TIMBER)
        beam((0.2, y, 1.85), (W - 0.2, y, 1.85), 0.14, TIMBER)
        beam((0.2, y, 2.9), (W - 0.2, y, 2.9), 0.18, TIMBER_D)
        for x in (1.0, 3.0):
            beam((x, y, 1.85), (x, y, 2.9), 0.12, TIMBER)
    for x in (0.16, W - 0.16):
        beam((x, 0.2, 0.52), (x, D - 0.2, 0.52), 0.15, TIMBER)
        beam((x, 0.2, 1.85), (x, D - 0.2, 1.85), 0.14, TIMBER)
        beam((x, 0.2, 2.9), (x, D - 0.2, 2.9), 0.18, TIMBER_D)
        beam((x, 0.3, 0.6), (x, 1.5, 1.8), 0.11, TIMBER)
        beam((x, D - 0.3, 0.6), (x, D - 1.5, 1.8), 0.11, TIMBER)
        beam((x, 1.3, 1.9), (x, 0.4, 2.85), 0.1, TIMBER)
        beam((x, D - 1.3, 1.9), (x, D - 0.4, 2.85), 0.1, TIMBER)
    # Gable ends: plaster up under the roof, with a king post and a round window.
    for x in (0.22, W - 0.22):
        o = 0.05 if x > 2 else -0.05
        prism_x([(0.25, 2.9), (D - 0.25, 2.9), (D / 2, 5.1)], x - 0.04, x + 0.04, PLASTER_D)
        beam((x + o, D / 2, 2.9), (x + o, D / 2, 3.6), 0.12, TIMBER_D)
        beam((x + o, 0.5, 3.05), (x + o, D / 2, 4.55), 0.1, TIMBER)
        beam((x + o, D - 0.5, 3.05), (x + o, D / 2, 4.55), 0.1, TIMBER)
        cyl(x + o * 1.2, D / 2, 4.05, 0.24, 0.06, TIMBER_D, verts=10, axis='X')
        cyl(x + o * 1.6, D / 2, 4.05, 0.16, 0.06, GLASS, verts=10, axis='X')
    # The roof: thick thatch in courses, gable along x, sagging, with a rolled ridge.
    gable_roof(-0.35, W + 0.35, 0.2, D - 0.2, 2.6, 5.45, 0.32, THATCH, THATCH_D, THATCH_L, sag=0.2, over=0.65, rows=5, kind='thatch')
    for i in range(10):
        x = -0.3 + (W + 0.6) * (i + 0.5) / 10
        blob(x, D / 2, 5.5 - 0.2 * math.sin(math.pi * (i + 0.5) / 10), (W + 0.6) / 10 * 0.66, 0.36, 0.22, THATCH_D, lump=0.2)
    for x in (-0.3, W + 0.3):  # pegs through the ridge ends
        beam((x, D / 2, 5.25), (x, D / 2, 5.95), 0.09, TIMBER_D)
    # Chimney: lumpy stones stacked, leaning, a cap and a pot.
    cx, cy = W - 0.85, 1.0
    for k in range(11):
        z = 0.4 + k * 0.58
        lean = k * 0.02
        blob(cx + lean, cy, z, 0.42, 0.42, 0.33, rng.choice((STONE, STONE_L, STONE_L)), lump=0.1)
    box(cx - 0.5 + 0.22, cy - 0.5, 6.4, cx + 0.5 + 0.22, cy + 0.5, 6.6, STONE_D, 0.04)
    cyl(cx + 0.22, cy, 6.8, 0.17, 0.4, (0.70, 0.36, 0.24), verts=8)
    # Windows: two in front, one in each side, shutters in the owner's colour, a flower box.
    window(1.05, D - 0.14, 1.25, 0.6, 0.6, '+y', box_=(RED, YELLOW, LEAF, RED))
    window(3.05, D - 0.14, 2.35, 0.5, 0.45, '+y')
    window(W - 0.14, 2.3, 1.25, 0.55, 0.55, '+x')
    window(0.14, 1.8, 1.25, 0.55, 0.55, '-x')
    window(1.5, 0.14, 1.25, 0.55, 0.55, '-y')
    window(2.6, 0.14, 2.35, 0.45, 0.42, '-y')
    # The door on the front, middle (the rules' door is at x = W/2), under a little hood.
    door(2.5, D - 0.17, 0.8, 1.7)
    prism([(2.0, 2.05), (3.0, 2.05), (2.5, 2.45)], D - 0.2, D + 0.35, THATCH_D, 0.05)
    beam((2.0, D + 0.3, 2.05), (2.0, D - 0.15, 1.6), 0.07, TIMBER)
    beam((3.0, D + 0.3, 2.05), (3.0, D - 0.15, 1.6), 0.07, TIMBER)
    # A bush by the door, a lamp, firewood stacked by the side wall.
    blob(3.6, D + 0.25, 0.3, 0.38, 0.32, 0.38, LEAF, lump=0.3)
    blob(3.3, D + 0.35, 0.22, 0.25, 0.22, 0.24, LEAF_D, lump=0.3)
    blob(3.55, D + 0.2, 0.62, 0.06, 0.06, 0.06, RED)
    beam((1.75, D - 0.05, 1.85), (1.75, D + 0.25, 1.85), 0.05, IRON)
    box(1.67, D + 0.18, 1.5, 1.83, D + 0.32, 1.75, GLASS)
    box(1.65, D + 0.16, 1.75, 1.85, D + 0.34, 1.81, IRON)
    for k in range(3):
        for j in range(3 - (k % 2)):
            cyl(W + 0.12 + 0.03 * k, 2.6 + j * 0.26 + (0.13 if k % 2 else 0), 0.14 + k * 0.22, 0.12, 0.9, LOG, verts=6, axis='Y')
            cyl(W + 0.12 + 0.03 * k, 2.6 + j * 0.26 + (0.13 if k % 2 else 0), 0.14 + k * 0.22, 0.1, 0.92, LOG_END, verts=6, axis='Y')


def swap_xy(since):
    """Turns the parts added since `since` (an index into parts) so x and y change places: a roof built with its
    ridge along x put along y. A mirror, so the faces are turned back out."""
    for o, _, _ in parts[since:]:
        for v in o.data.vertices:
            v.co.x, v.co.y = v.co.y, v.co.x
        o.data.flip_normals()


def log_wall(a, b, fixed, z0, z1, along_x, r=0.17, cols=(LOG, LOG_D, LOG)):
    """A wall of round logs laid one on another, from a to b along x (or y) at `fixed`, ends sticking out."""
    n = max(1, int((z1 - z0) / (r * 1.9)))
    for k in range(n):
        z = z0 + r + k * (z1 - z0 - 2 * r) / max(1, n - 1)
        L = b - a + 0.5
        c = rng.choice(cols)
        if along_x: cyl((a + b) / 2, fixed + (0.04 if k % 2 else -0.04), z, r + rng.uniform(-0.02, 0.02), L, c, verts=7, axis='X')
        else: cyl(fixed + (0.04 if k % 2 else -0.04), (a + b) / 2, z, r + rng.uniform(-0.02, 0.02), L, c, verts=7, axis='Y')


def stone_wall(x0, y0, x1, y1, z0, z1, quoins=True):
    """Rough stone walls: a box of mortar faced with lumpy stones in courses, big quoins at the corners."""
    box(x0, y0, z0, x1, y1, z1, STONE_D, jitter=0.02)
    ch = 0.38
    k = 0
    z = z0 + ch / 2
    while z < z1 - 0.1:
        for side in range(4):
            if side == 0: a, b, fixed, ax = x0, x1, y0, True
            elif side == 1: a, b, fixed, ax = x0, x1, y1, True
            elif side == 2: a, b, fixed, ax = y0, y1, x0, False
            else: a, b, fixed, ax = y0, y1, x1, False
            t = a + 0.15 + (0.3 if k % 2 else 0.0)
            while t < b - 0.3:
                w = rng.uniform(0.4, 0.75)
                m = min(t + w, b - 0.15)
                c = (t + m) / 2
                pal = rng.choice((STONE, STONE, STONE_L, STONE_D))
                if ax: blob(c, fixed, z, (m - t) / 2 + 0.02, 0.08, ch / 2 - 0.02, pal, lump=0.1)
                else: blob(fixed, c, z, 0.08, (m - t) / 2 + 0.02, ch / 2 - 0.02, pal, lump=0.1)
                t = m + 0.04
        if quoins:
            for (x, y) in ((x0, y0), (x1, y0), (x0, y1), (x1, y1)):
                sx = 0.3 if k % 2 else 0.18
                box(x - sx, y - (0.18 if k % 2 else 0.3), z - ch / 2 + 0.02, x + sx, y + (0.18 if k % 2 else 0.3), z + ch / 2 - 0.02, STONE_L, 0.08, jitter=0.06, wonk=0.03)
        z += ch
        k += 1


def banner(x, y, z_top, w, h, facing='+y', col=TEAM, trim=GOLD):
    """A cloth banner hanging from a pole off the wall, swallow-tailed, in the owner's colour."""
    d = 1 if facing == '+y' else -1
    beam((x - w / 2 - 0.08, y, z_top), (x + w / 2 + 0.08, y, z_top), 0.06, TIMBER_D)
    yy = y + 0.03 * d
    pts = [(x - w / 2, z_top - 0.03), (x + w / 2, z_top - 0.03), (x + w / 2, z_top - h), (x, z_top - h + 0.22), (x - w / 2, z_top - h)]
    prism(pts, yy - 0.025, yy + 0.025, col, 0.02)
    prism([(x - w / 2, z_top - 0.12), (x + w / 2, z_top - 0.12), (x + w / 2, z_top - 0.2), (x - w / 2, z_top - 0.2)], yy + 0.025 * d - 0.01, yy + 0.04 * d, trim, 0.02)
    blob(x, yy + 0.04 * d, z_top - h * 0.5, 0.12, 0.03, 0.12, trim, lump=0.0)


def flag(x, y, z, h=1.2, col=TEAM):
    beam((x, y, z), (x, y, z + h), 0.06, TIMBER_D)
    blob(x, y, z + h + 0.05, 0.06, 0.06, 0.06, GOLD)
    prism([(x, z + h - 0.05), (x + 0.75, z + h - 0.2), (x + 0.7, z + h - 0.35), (x, z + h - 0.5)], y - 0.02, y + 0.02, col, 0.02)


def barracks():
    """The barracks, 6 by 5: a log hall on a stone footing under a slate roof, a great door under a shield of the
    owner's colour with crossed swords, banners, a weapon rack and a straw training dummy out front."""
    W, D = 6.0, 5.0
    stone_wall(0.15, 0.15, W - 0.15, D - 0.15, 0.0, 0.85)
    # Log walls, crossed at the corners.
    for k, z0 in enumerate((0.85,)):
        log_wall(0.25, W - 0.25, 0.3, z0, 2.95, True)
        log_wall(0.25, W - 0.25, D - 0.3, z0, 2.95, True)
        log_wall(0.3, D - 0.3, 0.3, z0 + 0.17, 2.95, False)
        log_wall(0.3, D - 0.3, W - 0.3, z0 + 0.17, 2.95, False)
    box(0.35, 0.35, 0.85, W - 0.35, D - 0.35, 2.95, LOG_D)
    # Gable ends in boards.
    for x in (0.3, W - 0.3):
        prism_x([(0.3, 2.95), (D - 0.3, 2.95), (D / 2, 4.9)], x - 0.06, x + 0.06, LOG_D)
        for yy in (D / 2 - 0.7, D / 2, D / 2 + 0.7):
            beam((x + (0.08 if x > 3 else -0.08), yy, 2.95), (x + (0.08 if x > 3 else -0.08), yy, 4.9 - abs(yy - D / 2) * 1.5), 0.08, LOG)
        box(x - 0.1, D / 2 - 0.22, 3.4, x + 0.1, D / 2 + 0.22, 3.85, GLASS)
    # The slate roof.
    gable_roof(-0.3, W + 0.3, 0.3, D - 0.3, 2.7, 5.15, 0.24, SLATE, SLATE_D, (0.38, 0.42, 0.52), sag=0.08, over=0.55, rows=6,
               lumpy=False, step=0.09, kind='slate')
    beam((-0.35, D / 2, 5.2), (W + 0.35, D / 2, 5.2), 0.22, IRON)
    flag(W - 0.2, D / 2, 5.3, 1.3)
    flag(0.2, D / 2, 5.3, 1.0)
    # A great double door with iron bands, under a shield with crossed swords.
    dx = 3.5
    pts = [(dx - 0.65, 0.0), (dx + 0.65, 0.0), (dx + 0.65, 1.55)]
    for i in range(1, 8):
        a = math.pi * i / 8
        pts.append((dx + math.cos(a) * 0.65, 1.55 + math.sin(a) * 0.45))
    pts.append((dx - 0.65, 1.55))
    prism(pts, D - 0.2, D - 0.1, DOOR, 0.03)
    beam((dx, D - 0.08, 0.0), (dx, D - 0.08, 1.98), 0.05, TIMBER_D)
    for zz in (0.35, 1.2):
        box(dx - 0.62, D - 0.1, zz, dx + 0.62, D - 0.05, zz + 0.08, IRON)
    prism([(dx - 0.9, 0.0), (dx + 0.9, 0.0), (dx + 0.9, 0.2), (dx - 0.9, 0.2)], D - 0.15, D + 0.35, STONE_L, 0.03)
    for i in (-1, 1):
        beam((dx + i * 0.78, D - 0.05, 0.0), (dx + i * 0.78, D - 0.05, 2.15), 0.18, TIMBER_D)
    beam((dx - 0.95, D - 0.05, 2.15), (dx + 0.95, D - 0.05, 2.15), 0.2, TIMBER_D)
    cyl(dx, D + 0.02, 2.55, 0.42, 0.1, TEAM, verts=10, axis='Y')
    cyl(dx, D + 0.05, 2.55, 0.3, 0.1, GOLD, verts=10, axis='Y')
    cyl(dx, D + 0.08, 2.55, 0.24, 0.1, TEAM, verts=10, axis='Y')
    for i in (-1, 1):
        beam((dx - 0.42 * i, D + 0.14, 2.1), (dx + 0.42 * i, D + 0.14, 3.0), 0.06, (0.75, 0.77, 0.8))
        beam((dx - 0.3 * i - 0.08, D + 0.14, 2.32 + (0.0 if i > 0 else 0.0)), (dx - 0.3 * i + 0.08, D + 0.14, 2.17), 0.06, GOLD)
    # Banners either side of the door, windows with bars.
    banner(1.6, D - 0.08, 2.75, 0.55, 1.4)
    banner(W - 1.0, D - 0.08, 2.75, 0.55, 1.4)
    for (x, facing) in ((W - 0.18, '+x'), (0.18, '-x')):
        window(x, 1.6, 1.8, 0.5, 0.45, facing)
        window(x, 3.4, 1.8, 0.5, 0.45, facing)
    window(1.5, 0.18, 1.8, 0.5, 0.45, '-y')
    window(4.5, 0.18, 1.8, 0.5, 0.45, '-y')
    # A weapon rack: spears and a round shield.
    rx = 5.15
    beam((rx - 0.5, D + 0.45, 0.0), (rx - 0.5, D + 0.45, 1.2), 0.08, TIMBER)
    beam((rx + 0.5, D + 0.45, 0.0), (rx + 0.5, D + 0.45, 1.2), 0.08, TIMBER)
    beam((rx - 0.55, D + 0.45, 1.05), (rx + 0.55, D + 0.45, 1.05), 0.07, TIMBER)
    beam((rx - 0.55, D + 0.45, 0.35), (rx + 0.55, D + 0.45, 0.35), 0.07, TIMBER)
    for i in range(4):
        x = rx - 0.36 + i * 0.24
        beam((x, D + 0.32, 0.0), (x + 0.04, D + 0.5, 1.75), 0.04, TIMBER_D)
        prism([(x - 0.05, 1.7), (x + 0.11, 1.7), (x + 0.04, 1.98)], D + 0.47, D + 0.51, (0.75, 0.77, 0.8), 0.02)
    cyl(rx + 0.15, D + 0.62, 0.42, 0.3, 0.07, TEAM, verts=10, axis='Y')
    cyl(rx + 0.15, D + 0.67, 0.42, 0.09, 0.05, IRON, verts=8, axis='Y')
    # A training dummy on a post, a sword stuck in the ground beside it.
    tx, ty = 0.9, D + 0.85
    beam((tx, ty, 0.0), (tx, ty, 1.55), 0.1, TIMBER)
    beam((tx - 0.45, ty, 1.15), (tx + 0.45, ty, 1.15), 0.08, TIMBER)
    blob(tx, ty, 1.05, 0.26, 0.2, 0.38, THATCH, lump=0.2)
    blob(tx, ty, 1.62, 0.18, 0.17, 0.2, (0.8, 0.7, 0.5), lump=0.15)
    box(tx - 0.1, ty + 0.15, 1.58, tx + 0.1, ty + 0.2, 1.68, RED)
    beam((tx + 0.6, ty + 0.1, 0.0), (tx + 0.62, ty + 0.1, 0.75), 0.05, (0.75, 0.77, 0.8))
    beam((tx + 0.52, ty + 0.1, 0.6), (tx + 0.72, ty + 0.1, 0.6), 0.05, GOLD)
    # Barrels by the wall.
    for (x, y) in ((W + 0.25, 1.0), (W + 0.3, 1.6)):
        cyl(x, y, 0.35, 0.27, 0.7, LOG, verts=10)
        cyl(x, y, 0.2, 0.29, 0.06, IRON, verts=10)
        cyl(x, y, 0.55, 0.29, 0.06, IRON, verts=10)


def town_hall():
    """The town hall, 7 by 7: a stone ground floor, a jettied half-timbered upper floor, a red-tiled roof, and over the
    door a bell tower with a gold clock, a spire and the owner's flag; banners and lanterns either side of a great
    arched door up stone steps."""
    W, D = 7.0, 7.0
    stone_wall(0.15, 0.15, W - 0.15, D - 0.15, 0.0, 1.9)
    # The upper floor, jettied out over the stone, plastered in a dark frame.
    wall_box(0.05, 0.05, W - 0.05, D - 0.05, 1.9, 3.95, PLASTER, lean=0.01)
    for y in (0.0, D):
        beam((0.0, y, 1.95), (W, y, 1.95), 0.2, TIMBER_D)
        beam((0.0, y, 3.9), (W, y, 3.9), 0.2, TIMBER_D)
        for x in (0.05, 1.3, 2.4, 4.6, 5.7, W - 0.05):
            beam((x, y, 1.95), (x, y, 3.9), 0.14, TIMBER_D)
        for (xa, xb) in ((0.05, 1.3), (5.7, W - 0.05)):
            beam((xa, y, 2.0), (xb, y, 3.85), 0.1, TIMBER)
            beam((xb, y, 2.0), (xa, y, 3.85), 0.1, TIMBER)
    for x in (0.0, W):
        beam((x, 0.0, 1.95), (x, D, 1.95), 0.2, TIMBER_D)
        beam((x, 0.0, 3.9), (x, D, 3.9), 0.2, TIMBER_D)
        for y in (0.05, 1.5, 3.5, 5.5, D - 0.05):
            beam((x, y, 1.95), (x, y, 3.9), 0.14, TIMBER_D)
        beam((x, 1.5, 2.0), (x, 3.5, 3.85), 0.1, TIMBER)
        beam((x, 5.5, 2.0), (x, 3.5, 3.85), 0.1, TIMBER)
    # Brackets under the jetty.
    for x in (0.6, 2.0, 5.0, 6.4):
        for y, d in ((0.15, -1), (D - 0.15, 1)):
            beam((x, y, 1.55), (x, y + 0.16 * d, 1.9), 0.1, TIMBER_D)
    # Gable ends.
    for x in (0.08, W - 0.08):
        prism_x([(0.1, 3.95), (D - 0.1, 3.95), (D / 2, 7.0)], x - 0.05, x + 0.05, PLASTER_D)
        beam((x + (0.06 if x > 3 else -0.06), D / 2, 3.95), (x + (0.06 if x > 3 else -0.06), D / 2, 6.9), 0.14, TIMBER_D)
        window(x + (0.04 if x > 3 else -0.04), D / 2 - 0.9, 4.7, 0.55, 0.6, '+x' if x > 3 else '-x')
        window(x + (0.04 if x > 3 else -0.04), D / 2 + 0.9, 4.7, 0.55, 0.6, '+x' if x > 3 else '-x')
    # The red-tiled roof.
    gable_roof(-0.35, W + 0.35, 0.05, D - 0.05, 3.7, 7.35, 0.26, TILE, TILE_D, (0.68, 0.40, 0.29), sag=0.1, over=0.6, rows=8,
               lumpy=False, step=0.1, kind='tile')
    beam((-0.4, D / 2, 7.4), (W + 0.4, D / 2, 7.4), 0.24, TILE_D)
    # Upper windows, ground floor windows.
    for x in (1.85, 5.15):
        window(x, D + 0.02, 2.95, 0.6, 0.7, '+y', box_=(RED, YELLOW, LEAF))
        window(x, -0.02, 2.95, 0.6, 0.7, '-y')
    for x in (1.2, 5.8):
        window(x, D - 0.12, 1.0, 0.5, 0.6, '+y', shutters=None)
    for y in (1.6, 5.4):
        window(W - 0.12, y, 1.0, 0.5, 0.6, '+x', shutters=None)
        window(0.12, y, 1.0, 0.5, 0.6, '-x', shutters=None)
        window(W + 0.02, y, 2.95, 0.6, 0.7, '+x')
        window(-0.02, y, 2.95, 0.6, 0.7, '-x')
    # The bell tower over the door: stone, then timber, a gold clock, an open belfry, a tall spire, a flag.
    tx, ty = 3.5, D - 0.15
    stone_wall(tx - 0.95, ty - 0.85, tx + 0.95, ty + 0.85, 0.0, 5.5, quoins=True)
    box(tx - 1.05, ty - 0.95, 5.45, tx + 1.05, ty + 0.95, 5.65, STONE_L, 0.03)
    for (x, y) in ((tx - 0.85, ty - 0.75), (tx + 0.85, ty - 0.75), (tx - 0.85, ty + 0.75), (tx + 0.85, ty + 0.75)):
        beam((x, y, 5.65), (x, y, 6.9), 0.18, TIMBER_D)
    box(tx - 0.95, ty - 0.85, 6.9, tx + 0.95, ty + 0.85, 7.1, TIMBER_D)
    cyl(tx, ty, 6.35, 0.42, 0.55, GOLD, verts=10, r2=0.15)
    cyl(tx, ty, 6.72, 0.06, 0.25, IRON, verts=6)
    # Clock face on the front of the tower.
    cyl(tx, ty + 0.88, 4.6, 0.5, 0.08, STONE_L, verts=14, axis='Y')
    cyl(tx, ty + 0.92, 4.6, 0.4, 0.08, (0.95, 0.92, 0.82), verts=14, axis='Y')
    beam((tx, ty + 0.98, 4.6), (tx, ty + 0.98, 4.9), 0.04, IRON)
    beam((tx, ty + 0.98, 4.6), (tx + 0.22, ty + 0.98, 4.55), 0.04, IRON)
    cyl(tx, ty + 0.9, 4.6, 0.52, 0.05, GOLD, verts=14, axis='Y', r2=0.5)
    # The spire in the owner's colour, banded in gold.
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=4, radius1=1.45, radius2=0.02, depth=2.6)
    bmesh.ops.rotate(bm, verts=bm.verts[:], cent=Vector((0, 0, 0)), matrix=__import__('mathutils').Matrix.Rotation(math.pi / 4, 3, 'Z'))
    bmesh.ops.translate(bm, verts=bm.verts[:], vec=Vector((tx, ty, 7.1 + 1.3)))
    obj(bm, SLATE, 0.03)
    box(tx - 1.08, ty - 0.98, 7.1, tx + 1.08, ty + 0.98, 7.28, TEAM, 0.0)  # a band of the owner's colour round its foot
    flag(tx, ty, 9.6, 1.0)
    blob(tx, ty, 9.62, 0.12, 0.12, 0.12, GOLD)
    # The great door, up steps, with lanterns and banners.
    dx = 3.5
    pts = [(dx - 0.55, 0.0), (dx + 0.55, 0.0), (dx + 0.55, 1.5)]
    for i in range(1, 8):
        a = math.pi * i / 8
        pts.append((dx + math.cos(a) * 0.55, 1.5 + math.sin(a) * 0.55))
    pts.append((dx - 0.55, 1.5))
    prism(pts, ty + 0.82, ty + 0.9, DOOR, 0.03)
    beam((dx, ty + 0.92, 0.2), (dx, ty + 0.92, 2.0), 0.05, TIMBER_D)
    for zz in (0.5, 1.4):
        box(dx - 0.52, ty + 0.88, zz, dx + 0.52, ty + 0.94, zz + 0.07, IRON)
    pts2 = [(dx - 0.75, 0.0), (dx + 0.75, 0.0), (dx + 0.75, 1.5)]
    for i in range(1, 8):
        a = math.pi * i / 8
        pts2.append((dx + math.cos(a) * 0.75, 1.5 + math.sin(a) * 0.75))
    pts2.append((dx - 0.75, 1.5))
    prism(pts2, ty + 0.84, ty + 0.88, STONE_L, 0.02)
    for k in range(3):
        box(dx - 1.1 + k * 0.1, ty + 0.85, -0.05, dx + 1.1 - k * 0.1, ty + 0.85 + 0.75 - k * 0.25, 0.12 + k * 0.12, STONE_L if k % 2 == 0 else STONE, 0.03)
    for i in (-1, 1):
        banner(dx + i * 1.85, D - 0.02, 3.6, 0.6, 1.5)
        x = dx + i * 1.1
        beam((x, ty + 0.85, 1.9), (x, ty + 1.15, 1.9), 0.05, IRON)
        box(x - 0.1, ty + 1.05, 1.5, x + 0.1, ty + 1.25, 1.8, GLASS)
        box(x - 0.12, ty + 1.03, 1.8, x + 0.12, ty + 1.27, 1.87, IRON)
    # A chimney at the back.
    stone_wall(W - 1.6, 0.4, W - 0.8, 1.2, 5.0, 7.8, quoins=False)
    box(W - 1.7, 0.3, 7.75, W - 0.7, 1.3, 7.95, STONE_D, 0.03)
    # Planters and a bench.
    for x in (0.5, W - 0.5):
        box(x - 0.35, D + 0.1, 0.0, x + 0.35, D + 0.6, 0.35, TIMBER, 0.03)
        for k in range(4):
            blob(x - 0.22 + k * 0.15, D + 0.35, 0.42, 0.11, 0.11, 0.11, rng.choice((RED, YELLOW, LEAF, LEAF_D)), lump=0.3)


def storehouse():
    """The storehouse, 5 by 5: a weathered plank barn with its gable to the street, ochre tiles, a hoist over a loft
    door with a sack on the rope, wide barn doors and crates, barrels and sacks out front."""
    W, D = 5.0, 5.0
    WEATHER, WEATHER_D = (0.60, 0.56, 0.50), (0.45, 0.42, 0.38)
    stones(0.1, 0.1, W - 0.1, D - 0.1, 0.4, courses=1)
    box(0.25, 0.25, 0.35, W - 0.25, D - 0.25, 2.9, WEATHER_D)
    # Upright boards on every wall.
    for (a, b, fixed, ax) in ((0.25, W - 0.25, 0.22, True), (0.25, W - 0.25, D - 0.22, True), (0.25, D - 0.25, 0.22, False), (0.25, D - 0.25, W - 0.22, False)):
        t = a
        while t < b - 0.01:
            m = min(t + rng.uniform(0.28, 0.36), b)
            c = rng.choice((WEATHER, WEATHER, WEATHER_D, (0.66, 0.62, 0.55)))
            if ax: box(t, fixed - 0.04, 0.35, m - 0.02, fixed + 0.04, 2.9 + rng.uniform(-0.03, 0.03), c, jitter=0.02)
            else: box(fixed - 0.04, t, 0.35, fixed + 0.04, m - 0.02, 2.9 + rng.uniform(-0.03, 0.03), c, jitter=0.02)
            t = m
    for (x, y) in ((0.22, 0.22), (W - 0.22, 0.22), (0.22, D - 0.22), (W - 0.22, D - 0.22)):
        beam((x, y, 0.35), (x, y, 2.95), 0.22, TIMBER_D)
    for y in (0.16, D - 0.16):
        beam((0.2, y, 2.9), (W - 0.2, y, 2.9), 0.18, TIMBER_D)
    for x in (0.16, W - 0.16):
        beam((x, 0.2, 2.9), (x, D - 0.2, 2.9), 0.18, TIMBER_D)
    # Gable ends front and back, boarded, the front with a loft door and a hoist beam.
    for y in (0.22, D - 0.22):
        prism([(0.25, 2.9), (W - 0.25, 2.9), (W / 2, 5.05)], y - 0.05, y + 0.05, WEATHER_D)
    box(W / 2 - 0.45, D - 0.2, 3.0, W / 2 + 0.45, D - 0.12, 3.95, DOOR, 0.03)
    beam((W / 2 - 0.5, D - 0.1, 3.0), (W / 2 + 0.5, D - 0.1, 3.0), 0.08, TIMBER_D)
    beam((W / 2, D - 0.4, 4.35), (W / 2, D + 0.9, 4.35), 0.18, TIMBER_D)
    beam((W / 2, D + 0.55, 4.35), (W / 2, D + 0.05, 3.95), 0.1, TIMBER)
    cyl(W / 2, D + 0.8, 4.2, 0.1, 0.12, IRON, verts=8, axis='X')
    beam((W / 2, D + 0.8, 4.15), (W / 2, D + 0.8, 2.7), 0.03, (0.75, 0.65, 0.45))
    blob(W / 2, D + 0.8, 2.45, 0.25, 0.22, 0.3, (0.78, 0.68, 0.48), lump=0.2)
    # The roof, its ridge front to back.
    since = len(parts)
    gable_roof(-0.35, D + 0.35, 0.22, W - 0.22, 2.65, 5.25, 0.24, (0.86, 0.62, 0.30), (0.66, 0.44, 0.20), (0.94, 0.72, 0.38),
               sag=0.1, over=0.55, rows=6, lumpy=False, step=0.1, kind='shingle')
    swap_xy(since)
    beam((W / 2, -0.4, 5.3), (W / 2, D + 0.4, 5.3), 0.2, (0.66, 0.44, 0.20))
    # Wide barn doors, one standing open, with a cross brace.
    dx = 2.5
    box(dx - 0.85, D - 0.2, 0.3, dx + 0.85, D - 0.18, 2.1, (0.1, 0.08, 0.07))
    box(dx - 0.85, D - 0.18, 0.3, dx, D - 0.1, 2.1, DOOR)
    beam((dx - 0.8, D - 0.06, 0.4), (dx - 0.05, D - 0.06, 2.0), 0.09, TIMBER)
    box(dx + 0.85, D - 0.1, 0.3, dx + 0.93, D + 0.75, 2.1, DOOR)
    beam((dx + 0.97, D - 0.05, 0.4), (dx + 0.97, D + 0.7, 2.0), 0.09, TIMBER)
    beam((dx - 0.95, D - 0.08, 2.2), (dx + 0.95, D - 0.08, 2.2), 0.16, TIMBER_D)
    # Crates, barrels and sacks.
    def crate(x, y, z, s):
        box(x - s, y - s, z, x + s, y + s, z + 2 * s, LOG_END, jitter=0.06, wonk=0.02)
        for zz in (z + 0.02, z + 2 * s - 0.06):
            box(x - s - 0.01, y - s - 0.01, zz, x + s + 0.01, y + s + 0.01, zz + 0.05, TIMBER)
    crate(0.7, D + 0.45, 0.0, 0.28)
    crate(0.75, D + 0.5, 0.56, 0.22)
    crate(1.35, D + 0.55, 0.0, 0.24)
    for (x, y) in ((W - 0.5, D + 0.45), (W + 0.2, D - 0.6)):
        cyl(x, y, 0.35, 0.27, 0.7, LOG, verts=10)
        cyl(x, y, 0.15, 0.29, 0.06, IRON, verts=10)
        cyl(x, y, 0.55, 0.29, 0.06, IRON, verts=10)
    for (x, y) in ((W + 0.25, 1.2), (W + 0.3, 1.75), (W + 0.25, 1.48)):
        blob(x, y, 0.25 if y != 1.48 else 0.55, 0.24, 0.26, 0.26, (0.78, 0.68, 0.48), lump=0.2)
    window(-0.0, 2.5, 1.9, 0.45, 0.4, '-x')
    window(W, 2.5, 1.9, 0.45, 0.4, '+x')


# --- more pieces ------------------------------------------------------------------------------------------------

def frame(x0, y0, x1, y1, z0, z1, posts=(), braces=True, rail=None, col=TIMBER_D, col2=TIMBER):
    """A dark timber frame on plastered walls x0..x1 by y0..y1 from z0 to z1: corner posts, sill and top plate, a
    middle rail at `rail`, posts at `posts` along x (front and back) and braces in the corner bays."""
    for (x, y) in ((x0, y0), (x1, y0), (x0, y1), (x1, y1)):
        beam((x, y, z0), (x + rng.uniform(-0.03, 0.03), y, z1), 0.2, col)
    zs = [z0 + 0.07, z1 - 0.05] + ([rail] if rail else [])
    for y in (y0 - 0.04, y1 + 0.04):
        for z in zs:
            beam((x0, y, z), (x1, y, z), 0.15, col)
        for x in posts:
            beam((x, y, z0), (x, y, z1), 0.12, col2)
        if braces:
            zb = rail if rail else z1
            beam((x0 + 0.1, y, z0 + 0.1), (x0 + min(1.0, (x1 - x0) / 3), y, zb - 0.08), 0.1, col2)
            beam((x1 - 0.1, y, z0 + 0.1), (x1 - min(1.0, (x1 - x0) / 3), y, zb - 0.08), 0.1, col2)
    for x in (x0 - 0.04, x1 + 0.04):
        for z in zs:
            beam((x, y0, z), (x, y1, z), 0.15, col)
        if braces:
            zb = rail if rail else z1
            beam((x, y0 + 0.1, z0 + 0.1), (x, y0 + min(1.0, (y1 - y0) / 3), zb - 0.08), 0.1, col2)
            beam((x, y1 - 0.1, z0 + 0.1), (x, y1 - min(1.0, (y1 - y0) / 3), zb - 0.08), 0.1, col2)


def gable_end(x, y0, y1, z0, z1, col=PLASTER_D, frame_col=TIMBER_D, window_=True, out=1):
    """A plastered gable end at x between y0 and y1, from z0 up to its peak z1, with a king post and a round window."""
    prism_x([(y0, z0), (y1, z0), ((y0 + y1) / 2, z1)], x - 0.04, x + 0.04, col)
    o = 0.05 * out
    ym = (y0 + y1) / 2
    beam((x + o, ym, z0), (x + o, ym, z0 + (z1 - z0) * 0.35), 0.12, frame_col)
    beam((x + o, y0 + 0.25, z0 + 0.1), (x + o, ym, z0 + (z1 - z0) * 0.75), 0.1, frame_col)
    beam((x + o, y1 - 0.25, z0 + 0.1), (x + o, ym, z0 + (z1 - z0) * 0.75), 0.1, frame_col)
    if window_:
        zc = z0 + (z1 - z0) * 0.5
        cyl(x + o * 1.2, ym, zc, 0.24, 0.06, frame_col, verts=10, axis='X')
        cyl(x + o * 1.6, ym, zc, 0.16, 0.06, GLASS, verts=10, axis='X')


def chimney(cx, cy, z0, z1, lean=0.02):
    """A chimney of lumpy stones stacked up from z0 to z1, leaning a little, with a cap and a clay pot."""
    k, z = 0, z0
    while z < z1 - 0.4:
        blob(cx + k * lean, cy, z, 0.42, 0.42, 0.33, rng.choice((STONE, STONE_L, STONE_L)), lump=0.1)
        z += 0.58; k += 1
    top = z
    box(cx - 0.5 + k * lean, cy - 0.5, top - 0.1, cx + 0.5 + k * lean, cy + 0.5, top + 0.1, STONE_D, 0.04)
    cyl(cx + k * lean, cy, top + 0.3, 0.17, 0.4, (0.66, 0.38, 0.27), verts=8)


def crate(x, y, z, s):
    box(x - s, y - s, z, x + s, y + s, z + 2 * s, LOG_END, jitter=0.06, wonk=0.02)
    for zz in (z + 0.02, z + 2 * s - 0.06):
        box(x - s - 0.01, y - s - 0.01, zz, x + s + 0.01, y + s + 0.01, zz + 0.05, TIMBER)


def barrel(x, y, z=0.0, r=0.27, h=0.7):
    cyl(x, y, z + h / 2, r, h, LOG, verts=10)
    cyl(x, y, z + h * 0.22, r + 0.02, 0.06, IRON, verts=10)
    cyl(x, y, z + h * 0.78, r + 0.02, 0.06, IRON, verts=10)


def sack(x, y, z=0.25):
    blob(x, y, z, 0.24, 0.26, 0.26, (0.78, 0.68, 0.48), lump=0.2)


def log_pile(x0, y, z0, length, n=3, along_x=True):
    for k in range(n):
        for j in range(n - k):
            c = (x0 + j * 0.3 + k * 0.15, y, z0 + 0.14 + k * 0.24) if along_x else (x0, y + j * 0.3 + k * 0.15, z0 + 0.14 + k * 0.24)
            if along_x:
                cyl(c[0], c[1], c[2], 0.13, length, LOG, verts=7, axis='Y')
                cyl(c[0], c[1], c[2], 0.11, length + 0.02, LOG_END, verts=7, axis='Y')
            else:
                cyl(c[0], c[1], c[2], 0.13, length, LOG, verts=7, axis='X')
                cyl(c[0], c[1], c[2], 0.11, length + 0.02, LOG_END, verts=7, axis='X')


def awning(x0, x1, y, z, depth, col_a=TEAM, col_b=(0.92, 0.88, 0.78), stripes=6, out=1):
    """A striped cloth awning off a wall at y, sloping down and out by `depth`, scalloped at its edge."""
    w = (x1 - x0) / stripes
    for k in range(stripes):
        xa, xb = x0 + k * w, x0 + (k + 1) * w
        c = col_a if k % 2 == 0 else col_b
        prism([(xa, z), (xb, z), (xb, z - 0.03), (xa, z - 0.03)], y, y + 0.001 * out, c, 0.0)
        bm = bmesh.new()
        vs = [bm.verts.new(v) for v in ((xa, y, z), (xb, y, z), (xb, y + depth * out, z - depth * 0.45), (xa, y + depth * out, z - depth * 0.45))]
        bm.faces.new(vs if out > 0 else vs[::-1])
        vs2 = [bm.verts.new(v.co - Vector((0, 0, 0.03))) for v in vs]
        bm.faces.new(vs2[::-1] if out > 0 else vs2)
        for i in range(4):
            bm.faces.new((vs[i], vs2[i], vs2[(i + 1) % 4], vs[(i + 1) % 4]) if out > 0 else (vs[(i + 1) % 4], vs2[(i + 1) % 4], vs2[i], vs[i]))
        obj(bm, c, 0.02)
        # A scallop hanging from the edge.
        ye = y + depth * out
        prism([(xa, z - depth * 0.45), (xb, z - depth * 0.45), ((xa + xb) / 2, z - depth * 0.45 - 0.16)], ye - 0.015, ye + 0.015, c, 0.02)
    for x in (x0, x1):
        beam((x, y + depth * out, 0.0), (x, y + depth * out, z - depth * 0.45), 0.07, TIMBER)


# --- batch 1 ----------------------------------------------------------------------------------------------------

def large_house():
    """The large house, 6 by 6: a stone ground floor, a jettied half-timbered upper floor under mossy thatch with a
    dormer, a big chimney, a porch over the door on two posts, a bench and flowers."""
    W, D = 6.0, 6.0
    MOSS, MOSS_D, MOSS_L = (0.60, 0.50, 0.30), (0.40, 0.33, 0.20), (0.58, 0.56, 0.32)
    stone_wall(0.2, 0.2, W - 0.2, D - 0.2, 0.0, 1.9)
    wall_box(0.05, 0.05, W - 0.05, D - 0.05, 1.9, 3.95, PLASTER, lean=0.01)
    frame(0.05, 0.05, W - 0.05, D - 0.05, 1.9, 3.95, posts=(1.5, 3.0, 4.5))
    for x in (0.7, 2.3, 3.7, 5.3):
        for y, d in ((0.25, -1), (D - 0.25, 1)):
            beam((x, y, 1.55), (x, y + 0.2 * d, 1.9), 0.1, TIMBER_D)
    for x, o in ((0.08, -1), (W - 0.08, 1)):
        gable_end(x, 0.1, D - 0.1, 3.95, 6.9, out=o)
    gable_roof(-0.35, W + 0.35, 0.05, D - 0.05, 3.7, 7.3, 0.3, MOSS, MOSS_D, MOSS_L, sag=0.22, over=0.65, rows=7, kind='thatch')
    for i in range(14):
        x = -0.3 + (W + 0.6) * (i + 0.5) / 14
        blob(x, D / 2, 7.35 - 0.22 * math.sin(math.pi * (i + 0.5) / 14), (W + 0.6) / 14 * 0.66, 0.38, 0.22, MOSS_D, lump=0.2)
    # A dormer in the front of the roof.
    dx = 1.6
    box(dx - 0.5, D - 1.6, 4.6, dx + 0.5, D - 0.9, 5.6, PLASTER, 0.04)
    window(dx, D - 0.9, 5.05, 0.45, 0.45, '+y')
    prism([(dx - 0.75, 5.5), (dx + 0.75, 5.5), (dx, 6.15)], D - 1.9, D - 0.7, MOSS_D, 0.05)
    chimney(W - 0.55, 0.55, 0.4, 8.4)  # where the smoke rises (Ambience)
    # Windows: big ones below with stone sills, shuttered ones above.
    for x in (1.2, 4.8):
        window(x, D - 0.18, 1.0, 0.6, 0.65, '+y', shutters=None)
        window(x, 0.18, 1.0, 0.6, 0.65, '-y', shutters=None)
    for x in (1.2, 3.0, 4.8):
        window(x, D + 0.02, 2.95, 0.55, 0.65, '+y', box_=(RED, YELLOW, LEAF, (0.8, 0.5, 0.8)) if x != 3.0 else None)
        window(x, -0.02, 2.95, 0.55, 0.65, '-y')
    for y in (1.6, 4.4):
        window(W + 0.02, y, 2.95, 0.55, 0.65, '+x')
        window(-0.02, y, 2.95, 0.55, 0.65, '-x')
        window(W - 0.18, y, 1.0, 0.5, 0.6, '+x', shutters=None)
        window(0.18, y, 1.0, 0.5, 0.6, '-x', shutters=None)
    # The door under a porch on two posts.
    door(3.5, D - 0.2, 0.85, 1.65)
    for x in (2.7, 4.3):
        beam((x, D + 0.7, 0.0), (x, D + 0.7, 1.85), 0.14, TIMBER_D)
        box(x - 0.12, D + 0.58, 0.0, x + 0.12, D + 0.82, 0.12, STONE_L, 0.03)
    beam((2.6, D + 0.7, 1.85), (4.4, D + 0.7, 1.85), 0.14, TIMBER_D)
    prism([(2.4, 1.85), (4.6, 1.85), (3.5, 2.5)], D - 0.2, D + 0.95, MOSS_D, 0.05)
    # A bench, flower tubs, a barrel by the side.
    box(0.6, D + 0.25, 0.35, 1.9, D + 0.6, 0.45, TIMBER, 0.02)
    for x in (0.7, 1.8):
        box(x - 0.05, D + 0.3, 0.0, x + 0.05, D + 0.55, 0.35, TIMBER_D)
    for x in (5.2, 5.7):
        cyl(x, D + 0.45, 0.2, 0.2, 0.4, TIMBER, verts=8)
        for k in range(3):
            blob(x - 0.08 + k * 0.08, D + 0.45, 0.48, 0.1, 0.1, 0.1, rng.choice((RED, YELLOW, LEAF)), lump=0.3)
    barrel(W + 0.3, 3.5)
    log_pile(W + 0.15, 4.6, 0.0, 1.0, 3, along_x=False)


def manor():
    """The manor, 8 by 8: a grand stone lower floor and timbered upper floor under slates, a gabled wing to the
    front over a columned porch with a balcony, two tall chimneys, dormers and banners."""
    W, D = 8.0, 8.0
    stone_wall(0.2, 0.2, W - 0.2, D - 0.2, 0.0, 2.4)
    wall_box(0.1, 0.1, W - 0.1, D - 0.1, 2.4, 4.95, PLASTER, lean=0.01)
    frame(0.1, 0.1, W - 0.1, D - 0.1, 2.4, 4.95, posts=(1.6, 3.2, 4.8, 6.4))
    box(0.0, 0.0, 2.3, W, D, 2.5, STONE_L, 0.04)
    for x, o in ((0.12, -1), (W - 0.12, 1)):
        gable_end(x, 0.15, D - 0.15, 4.95, 8.3, out=o)
    gable_roof(-0.35, W + 0.35, 0.1, D - 0.1, 4.7, 8.75, 0.26, SLATE, SLATE_D, (0.36, 0.40, 0.48), sag=0.06, over=0.6, rows=8,
               lumpy=False, kind='slate')
    beam((-0.4, D / 2, 8.78), (W + 0.4, D / 2, 8.78), 0.22, IRON)
    # The front wing: a gabled bay over the porch, its ridge front to back.
    wx0, wx1 = 2.6, 5.4
    stone_wall(wx0, D - 0.4, wx1, D + 1.2, 2.4, 2.5, quoins=False)
    wall_box(wx0, D - 0.4, wx1, D + 1.2, 2.5, 4.95, PLASTER, lean=0.0)
    frame(wx0, D - 0.4, wx1, D + 1.2, 2.5, 4.95, posts=(4.0,))
    prism([(wx0, 4.95), (wx1, 4.95), ((wx0 + wx1) / 2, 6.9)], D + 1.16, D + 1.24, PLASTER_D)
    since = len(parts)
    gable_roof(D - 1.2, D + 1.55, wx0 - 0.05, wx1 + 0.05, 4.75, 7.2, 0.22, SLATE, SLATE_D, (0.36, 0.40, 0.48), sag=0.0, over=0.4,
               rows=5, lumpy=False, kind='slate')
    swap_xy(since)
    window(4.0, D + 1.26, 5.75, 0.45, 0.6, '+y', shutters=None)
    for x in (3.2, 4.8):
        window(x, D + 1.22, 3.7, 0.55, 0.75, '+y', box_=(RED, (0.85, 0.85, 0.9), LEAF))
    # Columns under the wing, a balcony rail, steps and the door.
    for x in (wx0 + 0.15, wx1 - 0.15):
        cyl(x, D + 1.0, 1.2, 0.17, 2.4, STONE_L, verts=8)
        box(x - 0.25, D + 0.75, 0.0, x + 0.25, D + 1.25, 0.2, STONE, 0.03)
        box(x - 0.25, D + 0.75, 2.2, x + 0.25, D + 1.25, 2.4, STONE, 0.03)
    for k in range(7):
        x = wx0 + 0.2 + k * (wx1 - wx0 - 0.4) / 6
        beam((x, D + 1.3, 2.5), (x, D + 1.3, 3.05), 0.06, TIMBER_D)
    beam((wx0, D + 1.3, 3.05), (wx1, D + 1.3, 3.05), 0.1, TIMBER_D)
    door(4.5, D - 0.2, 0.95, 1.9)
    for k in range(3):
        box(3.6 - k * 0.1, D + 1.1 + k * 0.2, -0.05, 5.4 + k * 0.1, D + 1.35 + k * 0.25, 0.14 - k * 0.04, STONE_L if k % 2 == 0 else STONE, 0.03)
    for x in (wx0 - 0.55, wx1 + 0.55):
        banner(x, D - 0.06, 4.6, 0.55, 1.7)
    # Windows round the rest.
    for x in (1.1, 6.9):
        window(x, D - 0.18, 1.2, 0.6, 0.8, '+y', shutters=None)
        window(x, D + 0.02, 3.7, 0.55, 0.75, '+y')
    for x in (1.4, 4.0, 6.6):
        window(x, 0.18, 1.2, 0.6, 0.8, '-y', shutters=None)
        window(x, -0.02, 3.7, 0.55, 0.75, '-y')
    for y in (1.6, 4.0, 6.4):
        window(W + 0.02, y, 3.7, 0.55, 0.75, '+x')
        window(-0.02, y, 3.7, 0.55, 0.75, '-x')
        window(W - 0.18, y, 1.2, 0.55, 0.8, '+x', shutters=None)
        window(0.18, y, 1.2, 0.55, 0.8, '-x', shutters=None)
    # Dormers on the back slope, two chimneys.
    for x in (2.0, 6.0):
        box(x - 0.5, 1.0, 5.6, x + 0.5, 1.7, 6.6, PLASTER, 0.04)
        window(x, 1.0, 6.05, 0.45, 0.45, '-y')
        prism([(x - 0.7, 6.5), (x + 0.7, 6.5), (x, 7.1)], 0.8, 1.9, SLATE_D, 0.04)
    chimney(0.9, 4.0, 4.5, 9.6)
    chimney(W - 0.55, 0.55, 2.4, 10.0)  # where the smoke rises (Ambience)
    # Hedges along the front, a lamp post.
    for x0, x1 in ((0.2, 2.2), (5.8, 7.8)):
        for k in range(5):
            blob(x0 + (k + 0.5) * (x1 - x0) / 5, D + 0.45, 0.35, 0.28, 0.25, 0.35, rng.choice((LEAF, LEAF_D)), lump=0.25)
    beam((2.2, D + 1.6, 0.0), (2.2, D + 1.6, 1.9), 0.07, IRON)
    box(2.1, D + 1.5, 1.9, 2.3, D + 1.7, 2.2, GLASS)
    box(2.08, D + 1.48, 2.2, 2.32, D + 1.72, 2.27, IRON)


def market():
    """The market hall, 5 by 5: an open hall of stout posts on a stone floor under a shingle roof, a sign hanging out
    front, striped stalls along both sides heaped with produce, cloth and pots, and crates and barrels about."""
    W, D = 5.0, 5.0
    box(0.1, 0.1, 0.0, W - 0.1, D - 0.1, 0.3, STONE, 0.04)
    for k in range(int(W / 0.5)):
        box(0.1 + k * 0.48, 0.1, 0.28, 0.1 + k * 0.48 + 0.46, D - 0.1, 0.32, rng.choice((STONE, STONE_L)), jitter=0.02)
    for x in (0.4, W / 2, W - 0.4):
        for y in (0.4, D - 0.4):
            beam((x, y, 0.3), (x, y, 2.8), 0.24, TIMBER_D)
            beam((x, y, 2.3), (x + (0.5 if x < W / 2 else -0.5 if x > W / 2 else 0.0), y, 2.75), 0.1, TIMBER)
    for y in (0.4, D - 0.4):
        beam((0.2, y, 2.8), (W - 0.2, y, 2.8), 0.22, TIMBER_D)
    for x in (0.4, W - 0.4):
        beam((x, 0.2, 2.8), (x, D - 0.2, 2.8), 0.22, TIMBER_D)
        gable_end(x, 0.3, D - 0.3, 2.85, 4.9, col=(0.62, 0.48, 0.32), window_=False, out=1 if x > 2 else -1)
    gable_roof(-0.4, W + 0.4, 0.3, D - 0.3, 2.55, 5.1, 0.22, (0.72, 0.55, 0.36), (0.52, 0.38, 0.24), (0.80, 0.63, 0.43), sag=0.1,
               over=0.6, rows=6, lumpy=False, kind='shingle')
    beam((-0.45, D / 2, 5.12), (W + 0.45, D / 2, 5.12), 0.2, (0.52, 0.38, 0.24))
    # A sign on a bracket out over the front.
    beam((W / 2, D - 0.3, 2.6), (W / 2, D + 0.6, 2.6), 0.08, IRON)
    box(W / 2 - 0.35, D + 0.35, 1.95, W / 2 + 0.35, D + 0.4, 2.5, TIMBER, 0.02)
    cyl(W / 2, D + 0.42, 2.22, 0.15, 0.04, GOLD, verts=8, axis='Y')
    # Stalls on the sides: counters under striped awnings, heaped with wares.
    wares = [(RED, (0.95, 0.6, 0.2), LEAF), ((0.6, 0.35, 0.6), (0.3, 0.45, 0.7), (0.9, 0.85, 0.7)), ((0.7, 0.45, 0.3), (0.55, 0.4, 0.3), GOLD)]
    for i, (x0, x1) in enumerate(((0.6, 2.3), (2.7, 4.4))):
        for y, out in ((D - 0.4, 1), (0.4, -1)):
            yc = y + 0.45 * out
            box(x0, min(y, yc + 0.25 * out), 0.32, x1, max(y, yc + 0.25 * out), 0.95, TIMBER, 0.03)
            for k in range(7):
                blob(x0 + 0.15 + k * (x1 - x0 - 0.3) / 6, yc, 1.05, 0.13, 0.13, 0.11, rng.choice(wares[(i + (out > 0)) % 3]), lump=0.25)
            awning(x0 - 0.05, x1 + 0.05, y, 2.25, 0.85, out=out, col_a=TEAM if (i + (out > 0)) % 2 == 0 else (0.7, 0.32, 0.25))
    # Goods about: crates, barrels, sacks, baskets.
    crate(W + 0.35, 0.8, 0.0, 0.26)
    crate(W + 0.35, 0.8, 0.52, 0.2)
    barrel(W + 0.35, 1.6)
    sack(W + 0.3, 2.3); sack(W + 0.35, 2.75)
    barrel(-0.35, 3.8); crate(-0.35, 3.0, 0.0, 0.25)
    for (x, y) in ((1.0, D + 0.4), (4.1, D + 0.45)):
        cyl(x, y, 0.15, 0.22, 0.3, (0.75, 0.6, 0.38), verts=8)
        for k in range(4):
            blob(x - 0.1 + (k % 2) * 0.2, y - 0.05 + (k // 2) * 0.1, 0.35, 0.09, 0.09, 0.09, rng.choice((RED, (0.95, 0.6, 0.2), YELLOW)), lump=0.2)


def smelter():
    """The smelter, 3 by 3: a squat stone furnace tapering up to a tall stack, its mouth glowing, a bellows on a
    timber frame, ore and coal heaped by it, and a lean-to roof over the work."""
    W, D = 3.0, 3.0
    stones(0.0, 0.0, W, D, 0.4, courses=1)
    # The furnace: an eight-sided stone stack tapering, in courses.
    cx, cy = W / 2, D / 2 - 0.1
    z = 0.3
    for k in range(9):
        r = 1.3 - k * 0.09
        h = 0.45
        cyl(cx, cy, z + h / 2, r, h, rng.choice((STONE, STONE_D, (0.42, 0.40, 0.38))), verts=8, r2=r - 0.08)
        z += h
    cyl(cx, cy, z + 0.6, 0.45, 1.2, STONE_D, verts=8, r2=0.4)
    cyl(cx, cy, z + 1.25, 0.52, 0.15, IRON, verts=8)
    cyl(cx, cy, z + 1.3, 0.3, 0.1, (0.1, 0.08, 0.08), verts=8)
    # Iron bands round it.
    for zz in (1.2, 2.6):
        cyl(cx, cy, zz, 1.33 - (zz - 0.3) / 0.45 * 0.09, 0.08, IRON, verts=8)
    # The glowing mouth on the front, an arch of brick round it.
    pts = [(cx - 0.35, 0.35), (cx + 0.35, 0.35), (cx + 0.35, 0.8)]
    for i in range(1, 6):
        a = math.pi * i / 6
        pts.append((cx + math.cos(a) * 0.35, 0.8 + math.sin(a) * 0.3))
    pts.append((cx - 0.35, 0.8))
    prism(pts, cy + 1.12, cy + 1.2, EMBER, 0.0)
    for i in range(7):
        a = math.pi * i / 6
        box(cx + math.cos(a) * 0.48 - 0.08, cy + 1.12, 0.8 + math.sin(a) * 0.42 - 0.08, cx + math.cos(a) * 0.48 + 0.08, cy + 1.3, 0.8 + math.sin(a) * 0.42 + 0.08, (0.62, 0.32, 0.24), 0.03)
    box(cx - 0.55, cy + 1.1, 0.3, cx + 0.55, cy + 1.45, 0.38, STONE_L, 0.03)
    blob(cx, cy + 1.25, 0.42, 0.25, 0.12, 0.06, EMBER, lump=0.3)
    # A bellows on the side.
    box(W + 0.05, 0.6, 0.0, W + 0.65, 1.4, 0.45, TIMBER, 0.03)
    prism_x([(0.7, 0.5), (1.3, 0.5), (1.0, 1.05)], W + 0.1, W + 0.6, (0.45, 0.32, 0.22), 0.03)
    beam((W + 0.35, 1.0, 1.0), (W - 0.15, 1.0, 0.9), 0.08, TIMBER_D)
    # Ore and coal heaps, a lean-to on posts over the front.
    for k in range(7):
        blob(-0.3 + rng.uniform(-0.2, 0.2), 0.8 + k * 0.2, 0.12 + (k % 3) * 0.05, 0.18, 0.18, 0.14, (0.55, 0.36, 0.3), lump=0.3)
    for k in range(6):
        blob(-0.35 + rng.uniform(-0.2, 0.2), 2.2 + k * 0.12, 0.1, 0.16, 0.16, 0.12, (0.13, 0.12, 0.12), lump=0.3)
    for x in (0.1, W - 0.1):
        beam((x, D + 0.9, 0.0), (x, D + 0.9, 1.7), 0.12, TIMBER_D)
    since = len(parts)
    prism([(-0.25, 2.05), (W + 0.25, 2.05), (W + 0.25, 1.65), (-0.25, 1.65)], D - 0.1, D + 1.1, (0.48, 0.34, 0.22), 0.03)
    beam((-0.2, D + 0.9, 1.7), (W + 0.2, D + 0.9, 1.7), 0.12, TIMBER_D)
    # An anvil on a stump.
    cyl(W - 0.5, D + 0.5, 0.25, 0.2, 0.5, LOG, verts=8)
    box(W - 0.75, D + 0.38, 0.5, W - 0.25, D + 0.62, 0.68, IRON, 0.02)
    prism([(W - 0.25, 0.68), (W - 0.05, 0.62), (W - 0.25, 0.56)], D + 0.42, D + 0.58, IRON, 0.02)


def sawmill():
    """The sawmill, 4 by 4: an open-fronted log shed under thatch, a big saw blade in a frame over a sawpit, a log
    on the trestles, planks stacked, sawdust and a pile of logs waiting."""
    W, D = 4.0, 4.0
    stones(0.05, 0.05, W - 0.05, D - 0.05, 0.35, courses=1)
    box(0.2, 0.2, 0.3, W - 0.2, D - 0.2, 0.36, (0.62, 0.46, 0.3), jitter=0.02)
    # Back and side walls of logs; the front open on posts.
    log_wall(0.25, W - 0.25, 0.3, 0.36, 2.6, True)
    log_wall(0.3, D - 0.3, 0.3, 0.5, 2.6, False)
    log_wall(0.3, D - 0.3, W - 0.3, 0.5, 2.6, False)
    for x in (0.3, W - 0.3, W / 2):
        beam((x, D - 0.25, 0.36), (x, D - 0.25, 2.65), 0.2, TIMBER_D)
    beam((0.2, D - 0.25, 2.6), (W - 0.2, D - 0.25, 2.6), 0.2, TIMBER_D)
    for x, o in ((0.3, -1), (W - 0.3, 1)):
        gable_end(x, 0.3, D - 0.3, 2.65, 4.5, col=LOG_D, window_=False, out=o)
    gable_roof(-0.35, W + 0.35, 0.3, D - 0.3, 2.4, 4.75, 0.28, THATCH, THATCH_D, THATCH_L, sag=0.15, over=0.6, rows=5, kind='thatch')
    for i in range(10):
        x = -0.3 + (W + 0.6) * (i + 0.5) / 10
        blob(x, D / 2, 4.8 - 0.15 * math.sin(math.pi * (i + 0.5) / 10), (W + 0.6) / 10 * 0.66, 0.34, 0.2, THATCH_D, lump=0.2)
    # The saw: a big steel blade in a frame over the pit, a log on trestles.
    cyl(W / 2, D - 1.4, 1.1, 0.65, 0.04, (0.72, 0.74, 0.78), verts=16, axis='Y')
    for k in range(16):
        a = 2 * math.pi * k / 16
        prism([(W / 2 + math.cos(a) * 0.63, 1.1 + math.sin(a) * 0.63), (W / 2 + math.cos(a + 0.2) * 0.75, 1.1 + math.sin(a + 0.2) * 0.75),
               (W / 2 + math.cos(a + 0.35) * 0.63, 1.1 + math.sin(a + 0.35) * 0.63)], D - 1.42, D - 1.38, (0.72, 0.74, 0.78), 0.0)
    cyl(W / 2, D - 1.4, 1.1, 0.12, 0.2, IRON, verts=8, axis='Y')
    for x in (W / 2 - 0.9, W / 2 + 0.9):
        beam((x, D - 1.4, 0.36), (x, D - 1.4, 1.3), 0.12, TIMBER)
    beam((W / 2 - 0.9, D - 1.4, 1.25), (W / 2 + 0.9, D - 1.4, 1.25), 0.1, TIMBER)
    cyl(W / 2, D - 0.6, 0.75, 0.22, W - 0.8, LOG, verts=8, axis='X')
    cyl(W / 2, D - 0.6, 0.75, 0.19, W - 0.75, LOG_END, verts=8, axis='X')
    for x in (0.8, W - 0.8):
        beam((x - 0.2, D - 0.6, 0.36), (x, D - 0.6, 0.55), 0.06, TIMBER)
        beam((x + 0.2, D - 0.6, 0.36), (x, D - 0.6, 0.55), 0.06, TIMBER)
    for k in range(5):
        blob(W / 2 + rng.uniform(-0.6, 0.6), D - 1.0 + rng.uniform(-0.3, 0.3), 0.38, 0.18, 0.15, 0.05, (0.86, 0.72, 0.5), lump=0.3)
    # Planks stacked out to one side, logs waiting on the other.
    for k in range(6):
        box(W + 0.15, 0.6, 0.06 + k * 0.08, W + 0.65, 2.6, 0.12 + k * 0.08, rng.choice(((0.78, 0.6, 0.4), (0.72, 0.55, 0.36))), 0.01, jitter=0.03)
    for y in (0.8, 2.4):
        box(W + 0.1, y - 0.05, 0.0, W + 0.7, y + 0.05, 0.06, TIMBER_D)
    log_pile(-1.0, 1.0, 0.0, 1.8, 3, along_x=False)


def mason_yard():
    """The mason's yard, 4 by 4: a low stone workshop under red tiles, a timber crane lifting a block, cut stone
    stacked, a banker with a block half dressed, chips about."""
    W, D = 4.0, 4.0
    stone_wall(0.2, 0.2, W - 0.2, D - 0.2, 0.0, 1.95)
    box(0.0, 0.0, 1.9, W, D, 2.05, TIMBER_D, 0.03)
    for x, o in ((0.2, -1), (W - 0.2, 1)):
        prism_x([(0.2, 2.0), (D - 0.2, 2.0), (D / 2, 3.4)], x - 0.05, x + 0.05, STONE, 0.04)
    gable_roof(-0.3, W + 0.3, 0.2, D - 0.2, 1.8, 3.6, 0.22, TILE, TILE_D, (0.68, 0.40, 0.29), sag=0.05, over=0.5, rows=5,
               lumpy=False, kind='tile')
    beam((-0.35, D / 2, 3.62), (W + 0.35, D / 2, 3.62), 0.2, TILE_D)
    # A wide doorway with a timber lintel.
    box(1.4, D - 0.1, 0.0, 2.6, D + 0.04, 1.5, (0.1, 0.08, 0.07))
    for x in (1.42, 2.58):
        beam((x, D + 0.05, 0.0), (x, D + 0.05, 1.5), 0.14, TIMBER_D)
    beam((1.25, D + 0.05, 1.55), (2.75, D + 0.05, 1.55), 0.2, TIMBER_D)
    window(0.8, D - 0.18, 1.1, 0.4, 0.45, '+y', shutters=None)
    window(3.2, D - 0.18, 1.1, 0.4, 0.45, '+y', shutters=None)
    # The crane: a mast, a jib and a rope with a block on it.
    mx, my = W + 0.5, D - 0.5
    beam((mx, my, 0.0), (mx, my, 3.4), 0.16, TIMBER_D)
    beam((mx, my, 3.2), (mx - 1.6, my + 0.8, 3.0), 0.12, TIMBER)
    beam((mx, my, 2.0), (mx - 1.2, my + 0.6, 2.95), 0.08, TIMBER)
    beam((mx - 1.5, my + 0.75, 2.98), (mx - 1.5, my + 0.75, 1.4), 0.03, (0.75, 0.65, 0.45))
    box(mx - 1.75, my + 0.5, 0.95, mx - 1.25, my + 1.0, 1.4, STONE_L, 0.04)
    cyl(mx + 0.25, my, 0.6, 0.22, 0.3, TIMBER, verts=8, axis='X')
    # Cut stone stacked, a banker with a block on it, chips.
    for k in range(3):
        for j in range(3 - k):
            box(-0.95 + j * 0.42 + k * 0.21, 0.6, k * 0.32, -0.95 + j * 0.42 + k * 0.21 + 0.4, 1.0, k * 0.32 + 0.3, rng.choice((STONE_L, (0.78, 0.76, 0.72))), 0.04)
    box(-0.9, 2.0, 0.0, -0.2, 2.5, 0.65, TIMBER, 0.02)
    box(-0.8, 2.05, 0.65, -0.3, 2.45, 1.0, STONE_L, 0.05)
    for k in range(8):
        blob(-0.6 + rng.uniform(-0.5, 0.5), 2.3 + rng.uniform(-0.5, 0.6), 0.04, 0.06, 0.06, 0.04, STONE_L, lump=0.3)


# --- batch 2 ----------------------------------------------------------------------------------------------------

def lodge_base(W, D, wall_h, thatch=(THATCH, THATCH_D, THATCH_L), ridge=None, rows=4):
    """A small log lodge on a stone footing under thatch, its door in the front: the shell of the lodges and huts."""
    stones(0.05, 0.05, W - 0.05, D - 0.05, 0.35, courses=1)
    for y in (0.3, D - 0.3):
        log_wall(0.3, W - 0.3, y, 0.3, wall_h, True)
    for x in (0.3, W - 0.3):
        log_wall(0.3, D - 0.3, x, 0.3, wall_h, False)
    box(0.35, 0.35, 0.3, W - 0.35, D - 0.35, wall_h, LOG_D, 0.02)
    ridge = ridge or wall_h + 1.7
    for x, o in ((0.3, -1), (W - 0.3, 1)):
        gable_end(x, 0.3, D - 0.3, wall_h, ridge - 0.2, col=LOG_D, window_=False, out=o)
    gable_roof(-0.35, W + 0.35, 0.3, D - 0.3, wall_h - 0.25, ridge, 0.28, *thatch, sag=0.15, over=0.55, rows=rows, kind='thatch')
    for i in range(10):
        x = -0.3 + (W + 0.6) * (i + 0.5) / 10
        blob(x, D / 2, ridge + 0.05 - 0.15 * math.sin(math.pi * (i + 0.5) / 10), (W + 0.6) / 10 * 0.66, 0.32, 0.2, thatch[1], lump=0.2)
    door(W / 2, D - 0.15, 0.8, 1.45)


def hunting_lodge():
    """The hunter's lodge, 4 by 4: a log lodge under thatch with antlers over the door, hides stretched on frames,
    a deer hanging from a rack, a chopping block and a bow on the wall."""
    W, D = 4.0, 4.0
    lodge_base(W, D, 2.0)
    # Antlers over the door.
    for o in (-1, 1):
        beam((W / 2, D - 0.1, 1.95), (W / 2 + o * 0.35, D + 0.0, 2.35), 0.05, LOG_END)
        beam((W / 2 + o * 0.2, D - 0.05, 2.15), (W / 2 + o * 0.25, D, 2.45), 0.04, LOG_END)
        beam((W / 2 + o * 0.35, D, 2.35), (W / 2 + o * 0.55, D, 2.5), 0.04, LOG_END)
    box(W / 2 - 0.1, D - 0.15, 1.85, W / 2 + 0.1, D, 2.05, LOG_END, 0.03)
    window(1.0, D - 0.12, 1.2, 0.4, 0.4, '+y')
    window(3.0, D - 0.12, 1.2, 0.4, 0.4, '+y')
    # Hides on frames to the side.
    HIDE, HIDE_D = (0.66, 0.48, 0.32), (0.52, 0.36, 0.24)
    for k, y in enumerate((0.9, 2.4)):
        for yy in (y - 0.5, y + 0.5):
            beam((W + 0.45, yy, 0.0), (W + 0.45, yy, 1.5), 0.07, TIMBER)
        beam((W + 0.45, y - 0.55, 1.45), (W + 0.45, y + 0.55, 1.45), 0.06, TIMBER)
        beam((W + 0.45, y - 0.55, 0.3), (W + 0.45, y + 0.55, 0.3), 0.06, TIMBER)
        prism_x([(y - 0.4, 0.4), (y + 0.42, 0.45), (y + 0.38, 1.35), (y, 1.4), (y - 0.38, 1.32)], W + 0.42, W + 0.48, HIDE if k else HIDE_D, 0.0)
    # A rack with a deer hung from it.
    for x in (-0.9, 0.1):
        beam((x, D - 0.6, 0.0), (x - 0.0, D - 0.6, 1.8), 0.08, TIMBER)
    beam((-1.0, D - 0.6, 1.8), (0.2, D - 0.6, 1.8), 0.08, TIMBER)
    blob(-0.4, D - 0.6, 1.05, 0.18, 0.2, 0.42, (0.6, 0.42, 0.28), lump=0.15)
    blob(-0.4, D - 0.6, 0.55, 0.1, 0.12, 0.14, (0.55, 0.38, 0.25), lump=0.15)
    beam((-0.4, D - 0.6, 1.45), (-0.4, D - 0.6, 1.8), 0.03, (0.75, 0.65, 0.45))
    # A chopping block, a quiver and bow on the wall, a basket of feathers.
    cyl(0.9, D + 0.55, 0.22, 0.24, 0.44, LOG, verts=8)
    cyl(0.9, D + 0.55, 0.45, 0.22, 0.02, LOG_END, verts=8)
    for i in range(6):
        a = math.pi * (0.15 + 0.7 * i / 5)
        beam((3.3 + math.cos(a) * 0.4 - 0.4, D - 0.08, 1.3 + math.sin(a) * 0.5), (3.3 + math.cos(a + 0.4) * 0.4 - 0.4, D - 0.08, 1.3 + math.sin(a + 0.4) * 0.5), 0.04, TIMBER_D)
    beam((2.9 - 0.05, D - 0.06, 1.42), (2.9 - 0.05, D - 0.06, 2.1), 0.01, (0.85, 0.82, 0.7))


def forester_lodge():
    """The forester's lodge, 4 by 4: a log lodge under mossy thatch, a nursery bed of saplings in front, a
    wheelbarrow, a spade stuck in the ground and a stack of seedling pots."""
    W, D = 4.0, 4.0
    MOSS = ((0.58, 0.52, 0.30), (0.40, 0.36, 0.20), (0.56, 0.58, 0.32))
    lodge_base(W, D, 2.0, thatch=MOSS)
    window(1.0, D - 0.12, 1.2, 0.4, 0.4, '+y', box_=(LEAF, LEAF_D, YELLOW))
    window(3.0, D - 0.12, 1.2, 0.4, 0.4, '+y', box_=(LEAF, LEAF_D, RED))
    # A raised bed of saplings along the side.
    box(W + 0.15, 0.4, 0.0, W + 0.9, D - 0.4, 0.28, LOG, 0.02)
    box(W + 0.2, 0.45, 0.2, W + 0.85, D - 0.45, 0.3, (0.36, 0.26, 0.18), jitter=0.04)
    for k in range(5):
        y = 0.7 + k * (D - 1.4) / 4
        beam((W + 0.52, y, 0.28), (W + 0.52, y, 0.7 + (k % 2) * 0.2), 0.04, TIMBER)
        blob(W + 0.52, y, 0.8 + (k % 2) * 0.2, 0.17, 0.17, 0.2, rng.choice((LEAF, LEAF_D, (0.4, 0.62, 0.26))), lump=0.25)
    # Pots, a barrow, a spade, a young tree by the door.
    for k in range(4):
        cyl(0.4 + (k % 2) * 0.3, D + 0.45 + (k // 2) * 0.3, 0.12, 0.12, 0.24, (0.66, 0.38, 0.27), verts=8, r2=0.09)
        blob(0.4 + (k % 2) * 0.3, D + 0.45 + (k // 2) * 0.3, 0.3, 0.09, 0.09, 0.1, LEAF, lump=0.3)
    box(-0.9, 1.2, 0.3, -0.25, 2.1, 0.62, TIMBER, 0.02, wonk=0.03)
    cyl(-0.58, 2.25, 0.18, 0.18, 0.08, IRON, verts=10, axis='X')
    beam((-0.8, 1.2, 0.4), (-0.85, 0.6, 0.55), 0.05, TIMBER_D)
    beam((-0.35, 1.2, 0.4), (-0.3, 0.6, 0.55), 0.05, TIMBER_D)
    for k in range(3):
        blob(-0.58 + (k - 1) * 0.15, 1.65, 0.68, 0.15, 0.2, 0.08, (0.36, 0.26, 0.18), lump=0.3)
    beam((3.4, D + 0.6, 0.0), (3.5, D + 0.6, 1.0), 0.04, TIMBER)
    box(3.33, D + 0.56, -0.05, 3.47, D + 0.64, 0.2, IRON)
    beam((-0.6, D + 0.3, 0.0), (-0.6, D + 0.3, 1.3), 0.08, LOG_D)
    blob(-0.6, D + 0.3, 1.55, 0.45, 0.45, 0.5, LEAF, lump=0.25)


def fishing_hut():
    """The fishing hut, 4 by 4: a weathered plank hut under thatch, nets hung out to dry on poles, fish drying on a
    rack, a rowing boat turned over on trestles, baskets and a crab pot."""
    W, D = 4.0, 4.0
    WEATHER, WEATHER_D = (0.60, 0.56, 0.50), (0.45, 0.42, 0.38)
    for x in (0.3, W - 0.3):
        for y in (0.3, D - 0.3):
            beam((x, y, -0.2), (x, y, 0.3), 0.2, LOG_D)
    box(0.15, 0.15, 0.25, W - 0.15, D - 0.15, 0.35, WEATHER_D, 0.02)
    k = 0
    for x in [0.3 + i * 0.3 for i in range(12)]:
        box(x, 0.3, 0.35, x + 0.29, 0.36, 2.0, rng.choice((WEATHER, WEATHER_D)), jitter=0.05)
        box(x, D - 0.36, 0.35, x + 0.29, D - 0.3, 2.0, rng.choice((WEATHER, WEATHER_D)), jitter=0.05)
    for y in [0.3 + i * 0.3 for i in range(12)]:
        box(0.3, y, 0.35, 0.36, y + 0.29, 2.0, rng.choice((WEATHER, WEATHER_D)), jitter=0.05)
        box(W - 0.36, y, 0.35, W - 0.3, y + 0.29, 2.0, rng.choice((WEATHER, WEATHER_D)), jitter=0.05)
    box(0.36, 0.36, 0.35, W - 0.36, D - 0.36, 1.98, WEATHER_D)
    for x, o in ((0.3, -1), (W - 0.3, 1)):
        prism_x([(0.3, 2.0), (D - 0.3, 2.0), (D / 2, 3.4)], x - 0.04, x + 0.04, WEATHER, 0.04)
    gable_roof(-0.3, W + 0.3, 0.3, D - 0.3, 1.75, 3.6, 0.26, THATCH, THATCH_D, THATCH_L, sag=0.18, over=0.5, rows=4, kind='thatch')
    for i in range(10):
        x = -0.25 + (W + 0.5) * (i + 0.5) / 10
        blob(x, D / 2, 3.65 - 0.15 * math.sin(math.pi * (i + 0.5) / 10), (W + 0.5) / 10 * 0.66, 0.32, 0.2, THATCH_D, lump=0.2)
    door(W / 2, D - 0.24, 0.75, 1.4, col=WEATHER_D)
    window(0.9, D - 0.26, 1.25, 0.4, 0.35, '+y', shutters=None)
    # A net on poles, sagging, with floats.
    NET = (0.62, 0.58, 0.48)
    for y in (0.4, 2.2):
        beam((W + 0.55, y, 0.0), (W + 0.55, y, 1.6), 0.07, TIMBER)
    for k in range(5):
        z = 0.5 + k * 0.25
        beam((W + 0.55, 0.45, z + 0.25), (W + 0.55, 1.3, z - 0.05), 0.015, NET)
        beam((W + 0.55, 1.3, z - 0.05), (W + 0.55, 2.15, z + 0.25), 0.015, NET)
    for k in range(7):
        y = 0.5 + k * 0.27
        beam((W + 0.55, y, 1.55), (W + 0.55, y, 0.5 + abs(y - 1.3) * 0.3), 0.015, NET)
    for y in (0.7, 1.3, 1.9):
        blob(W + 0.55, y, 1.56, 0.07, 0.07, 0.07, RED, lump=0.1)
    # Fish drying on a rack.
    for x in (0.2, 1.6):
        beam((x, D + 0.55, 0.0), (x, D + 0.55, 1.3), 0.06, TIMBER)
    beam((0.1, D + 0.55, 1.3), (1.7, D + 0.55, 1.3), 0.05, TIMBER)
    for k in range(5):
        x = 0.4 + k * 0.27
        blob(x, D + 0.55, 1.05, 0.06, 0.04, 0.18, (0.62, 0.66, 0.68), lump=0.1)
        prism([(x - 0.07, 0.85), (x + 0.07, 0.85), (x, 0.92)], D + 0.54, D + 0.56, (0.5, 0.54, 0.56), 0.0)
    # A boat turned over on trestles, baskets, a crab pot.
    for y in (0.8, 2.6):
        beam((-0.9, y, 0.0), (-0.9, y, 0.5), 0.06, TIMBER)
    blob(-0.9, 1.7, 0.62, 0.42, 1.25, 0.25, (0.48, 0.32, 0.2), seg=8, lump=0.03)
    box(-1.33, 0.6, 0.48, -0.47, 2.8, 0.55, (0.3, 0.42, 0.5), 0.02)
    for (x, y) in ((2.9, D + 0.5), (3.4, D + 0.45)):
        cyl(x, y, 0.15, 0.2, 0.3, (0.75, 0.6, 0.38), verts=8, r2=0.17)
        blob(x, y, 0.3, 0.13, 0.13, 0.06, (0.62, 0.66, 0.68), lump=0.3)
    cyl(3.0, D + 1.0, 0.2, 0.22, 0.4, (0.5, 0.38, 0.25), verts=8, r2=0.18)


def quarry():
    """The quarry's lodge, 5 by 5: a low stone hut under thatch, a timber hoist over a pit of cut faces, blocks
    stacked and on a sledge, picks and a wedge, rubble about."""
    W, D = 5.0, 5.0
    stone_wall(0.25, 1.5, 2.9, D - 0.25, 0.0, 1.55)
    for x, o in ((0.25, -1), (2.9, 1)):
        prism_x([(1.5, 1.55), (D - 0.25, 1.55), ((1.5 + D - 0.25) / 2, 2.6)], x - 0.05, x + 0.05, STONE, 0.04)
    gable_roof(-0.1, 3.25, 1.5, D - 0.25, 1.35, 2.8, 0.26, THATCH, THATCH_D, THATCH_L, sag=0.12, over=0.45, rows=4, kind='thatch')
    door(1.55, D - 0.2, 0.75, 1.3)
    window(2.4, D - 0.2, 0.95, 0.35, 0.35, '+y', shutters=None)
    # A pit of cut faces in the back corner, a hoist over it.
    px0, py0, px1, py1 = 3.1, 0.3, W - 0.2, 2.2
    for k in range(3):
        box(px0 + k * 0.15, py0 + k * 0.15, -0.6 + k * 0.2, px1 - k * 0.15, py1 - k * 0.15, -0.4 + k * 0.2 + 0.02,
            rng.choice((STONE_L, (0.78, 0.76, 0.72))), 0.03)
    for x in (px0 + 0.1, px1 - 0.1):
        beam((x, (py0 + py1) / 2 - 0.6, 0.0), ((px0 + px1) / 2, (py0 + py1) / 2, 2.4), 0.11, TIMBER_D)
        beam((x, (py0 + py1) / 2 + 0.6, 0.0), ((px0 + px1) / 2, (py0 + py1) / 2, 2.4), 0.11, TIMBER_D)
    cyl((px0 + px1) / 2, (py0 + py1) / 2, 2.3, 0.12, 0.2, IRON, verts=8, axis='Y')
    beam(((px0 + px1) / 2, (py0 + py1) / 2, 2.25), ((px0 + px1) / 2, (py0 + py1) / 2, 0.75), 0.03, (0.75, 0.65, 0.45))
    box((px0 + px1) / 2 - 0.25, (py0 + py1) / 2 - 0.25, 0.3, (px0 + px1) / 2 + 0.25, (py0 + py1) / 2 + 0.25, 0.72, STONE_L, 0.05)
    # Blocks stacked, a sledge with a block, picks, rubble.
    for k in range(2):
        for j in range(3 - k):
            box(3.2 + j * 0.5 + k * 0.25, 3.0, k * 0.4, 3.2 + j * 0.5 + k * 0.25 + 0.46, 3.5, k * 0.4 + 0.38, rng.choice((STONE_L, (0.78, 0.76, 0.72))), 0.05)
    for y in (3.9, 4.4):
        beam((3.2, y, 0.06), (4.7, y, 0.06), 0.1, TIMBER)
    box(3.5, 3.85, 0.12, 4.3, 4.45, 0.62, STONE_L, 0.05)
    beam((4.7, 4.15, 0.08), (5.3, 4.15, 0.3), 0.04, (0.75, 0.65, 0.45))
    for (x, y, a) in ((0.4, 0.6, 0.3), (0.9, 0.5, -0.2)):
        beam((x, y, 0.0), (x + a, y + 0.1, 1.0), 0.05, TIMBER)
        beam((x + a - 0.22, y + 0.1, 0.95), (x + a + 0.22, y + 0.1, 1.05), 0.06, IRON)
    for k in range(14):
        blob(rng.uniform(0.2, 3.0), rng.uniform(0.2, 1.3), 0.05, 0.1, 0.1, 0.07, rng.choice((STONE, STONE_L)), lump=0.35)


def mine():
    """The mine's head, 5 by 5: a stone pithead with a timbered adit mouth into the hill, a headframe with its wheel
    over the shaft, a plank roof, ore carts on rails, a lamp and a smithy chimney at the back."""
    W, D = 5.0, 5.0
    stone_wall(0.2, 0.2, W - 0.2, 2.6, 0.0, 2.3)
    PLANK, PLANK_D = (0.56, 0.40, 0.25), (0.44, 0.30, 0.18)
    since = len(parts)
    prism([(0.0, 2.15), (W, 2.15), (W, 2.55), (0.0, 2.55)], 0.0, 1.4, PLANK_D, 0.02)
    for k in range(int(W / 0.4)):
        box(k * 0.4 + 0.02, 0.0, 2.55, k * 0.4 + 0.38, 1.45, 2.63, rng.choice((PLANK, PLANK_D)), jitter=0.05)
    prism([(0.0, 2.55), (W, 2.55), (W, 2.15), (0.0, 2.15)], 1.4, 2.8, PLANK, 0.02)
    for k in range(int(W / 0.4)):
        box(k * 0.4 + 0.02, 1.4, 2.6, k * 0.4 + 0.38, 2.8, 2.68, rng.choice((PLANK, PLANK_D)), jitter=0.05)
    chimney(W - 0.55, 0.55, 2.0, 4.0)
    # The adit: a dark mouth framed in heavy timbers in the front wall of the pithead.
    box(1.4, 2.55, 0.0, 2.6, 2.7, 1.55, (0.06, 0.05, 0.05))
    for x in (1.3, 2.7):
        beam((x, 2.7, 0.0), (x, 2.7, 1.7), 0.22, TIMBER_D)
    beam((1.1, 2.7, 1.7), (2.9, 2.7, 1.7), 0.24, TIMBER_D)
    box(1.75, 2.75, 1.9, 2.25, 2.8, 2.15, TIMBER, 0.02)
    # Rails out of the mouth and an ore cart on them.
    for x in (1.75, 2.25):
        beam((x, 2.6, 0.04), (x, D + 0.6, 0.04), 0.04, IRON)
    for k in range(7):
        box(1.55, 2.8 + k * 0.4, 0.0, 2.45, 2.92 + k * 0.4, 0.03, TIMBER)
    box(1.62, 3.6, 0.15, 2.38, 4.4, 0.6, TIMBER, 0.03)
    for zz in (0.25, 0.55):
        box(1.6, 3.58, zz, 2.4, 4.42, zz + 0.05, IRON)
    for k in range(5):
        blob(1.8 + (k % 3) * 0.2, 3.8 + (k // 3) * 0.35, 0.65, 0.13, 0.13, 0.1, rng.choice(((0.55, 0.36, 0.3), (0.42, 0.32, 0.3))), lump=0.3)
    for x in (1.68, 2.32):
        for y in (3.75, 4.25):
            cyl(x, y, 0.12, 0.1, 0.04, IRON, verts=8, axis='X')
    # The headframe with its wheel over the shaft beside the pithead.
    hx, hy = 3.9, 3.8
    for dx in (-0.55, 0.55):
        beam((hx + dx, hy - 0.5, 0.0), (hx + dx * 0.3, hy, 3.1), 0.12, TIMBER_D)
        beam((hx + dx, hy + 0.5, 0.0), (hx + dx * 0.3, hy, 3.1), 0.12, TIMBER_D)
    beam((hx - 0.5, hy, 1.4), (hx + 0.5, hy, 1.4), 0.08, TIMBER)
    cyl(hx, hy, 3.1, 0.45, 0.08, TIMBER, verts=12, axis='X')
    cyl(hx, hy, 3.1, 0.35, 0.1, (0.15, 0.12, 0.1), verts=12, axis='X')
    for i in range(4):
        a = math.pi * i / 4
        beam((hx, hy + math.cos(a) * 0.38, 3.1 + math.sin(a) * 0.38), (hx, hy - math.cos(a) * 0.38, 3.1 - math.sin(a) * 0.38), 0.05, TIMBER)
    box(hx - 0.5, hy - 0.5, 0.0, hx + 0.5, hy + 0.5, 0.2, STONE_D, 0.04)
    box(hx - 0.35, hy - 0.35, 0.15, hx + 0.35, hy + 0.35, 0.22, (0.05, 0.04, 0.04))
    beam((hx, hy + 0.35, 3.1), (hx, hy + 0.35, 0.4), 0.025, (0.75, 0.65, 0.45))
    # A lamp by the mouth, a heap of spoil, a barrel.
    beam((0.9, 2.75, 1.6), (0.9, 3.0, 1.6), 0.04, IRON)
    box(0.82, 2.93, 1.3, 0.98, 3.09, 1.55, GLASS)
    for k in range(10):
        blob(rng.uniform(-0.6, 0.6), rng.uniform(3.2, 4.6), 0.1, 0.22, 0.22, 0.18, rng.choice((STONE_D, (0.4, 0.33, 0.28))), lump=0.35)
    barrel(W - 0.2, D - 0.2)


def siege_workshop():
    """The siege workshop, 6 by 6: a big open-fronted timber shed under thatch on a stone footing, a catapult
    half-built on the floor, a great wheel against the wall, beams on trestles, a rope coil and a winch."""
    W, D = 6.0, 6.0
    stones(0.05, 0.05, W - 0.05, D - 0.05, 0.35, courses=1)
    box(0.2, 0.2, 0.3, W - 0.2, D - 0.2, 0.36, (0.6, 0.46, 0.3), jitter=0.02)
    for k in range(int((W - 0.6) / 0.32)):
        box(0.3 + k * 0.32, 0.25, 0.36, 0.3 + k * 0.32 + 0.3, 0.33, 2.9, rng.choice((TIMBER, LOG_D, LOG)), jitter=0.04)
    for x in (0.3, W - 0.3):
        for k in range(int((D - 0.6) / 0.32)):
            box(x - 0.04, 0.3 + k * 0.32, 0.36, x + 0.04, 0.3 + k * 0.32 + 0.3, 2.9, rng.choice((TIMBER, LOG_D, LOG)), jitter=0.04)
    for x in (0.3, W / 3, 2 * W / 3, W - 0.3):
        beam((x, D - 0.25, 0.36), (x, D - 0.25, 2.95), 0.24, TIMBER_D)
        beam((x, 0.3, 0.36), (x, 0.3, 2.95), 0.2, TIMBER_D)
    beam((0.15, D - 0.25, 2.9), (W - 0.15, D - 0.25, 2.9), 0.24, TIMBER_D)
    for x in (W / 3, 2 * W / 3):
        beam((x - 0.6, D - 0.25, 2.85), (x, D - 0.25, 2.3), 0.1, TIMBER)
        beam((x + 0.6, D - 0.25, 2.85), (x, D - 0.25, 2.3), 0.1, TIMBER)
    for x, o in ((0.3, -1), (W - 0.3, 1)):
        gable_end(x, 0.3, D - 0.3, 2.95, 5.2, col=LOG_D, window_=False, out=o)
    gable_roof(-0.35, W + 0.35, 0.3, D - 0.3, 2.7, 5.45, 0.3, THATCH, THATCH_D, THATCH_L, sag=0.18, over=0.6, rows=6, kind='thatch')
    for i in range(14):
        x = -0.3 + (W + 0.6) * (i + 0.5) / 14
        blob(x, D / 2, 5.5 - 0.2 * math.sin(math.pi * (i + 0.5) / 14), (W + 0.6) / 14 * 0.66, 0.36, 0.22, THATCH_D, lump=0.2)
    for x in (1.2, W - 1.2):
        banner(x, D - 0.1, 2.75, 0.5, 1.0)
    # A catapult half built on the floor.
    cx, cy = W / 2, D / 2 + 0.3
    for x in (cx - 0.55, cx + 0.55):
        beam((x, cy - 1.0, 0.55), (x, cy + 1.0, 0.55), 0.16, LOG)
        beam((x, cy - 0.3, 0.55), (x, cy + 0.1, 1.6), 0.12, LOG)
        beam((x, cy + 0.5, 0.55), (x, cy + 0.1, 1.6), 0.12, LOG)
        for y in (cy - 0.75, cy + 0.75):
            cyl(x + (0.12 if x > cx else -0.12), y, 0.5, 0.2, 0.08, TIMBER_D, verts=10, axis='X')
    beam((cx - 0.6, cy + 0.1, 1.55), (cx + 0.6, cy + 0.1, 1.55), 0.1, LOG)
    beam((cx, cy - 0.9, 0.6), (cx, cy + 0.15, 1.5), 0.1, LOG_D)
    cyl(cx, cy - 0.95, 0.65, 0.2, 0.1, TIMBER_D, verts=8, r2=0.24)
    # A great wheel against the side wall, beams on trestles, a rope coil, a winch.
    cyl(0.55, 1.4, 0.75, 0.72, 0.12, TIMBER, verts=14, axis='X')
    cyl(0.55, 1.4, 0.75, 0.6, 0.14, (0.2, 0.15, 0.1), verts=14, axis='X')
    for i in range(4):
        a = math.pi * i / 4
        beam((0.55, 1.4 + math.cos(a) * 0.6, 0.75 + math.sin(a) * 0.6), (0.55, 1.4 - math.cos(a) * 0.6, 0.75 - math.sin(a) * 0.6), 0.06, TIMBER)
    cyl(0.55, 1.4, 0.75, 0.73, 0.06, IRON, verts=14, axis='X')
    for y in (D + 0.4, D + 1.2):
        beam((W - 2.0, y, 0.0), (W - 1.8, y, 0.5), 0.06, TIMBER)
        beam((W - 0.4, y, 0.0), (W - 0.6, y, 0.5), 0.06, TIMBER)
    box(W - 2.3, D + 0.6, 0.5, W - 0.1, D + 0.95, 0.75, LOG, 0.03)
    cyl(1.0, D + 0.6, 0.12, 0.3, 0.24, (0.72, 0.62, 0.42), verts=12, r2=0.28)
    cyl(1.0, D + 0.6, 0.25, 0.14, 0.03, (0.3, 0.24, 0.16), verts=10)
    box(W - 0.9, 0.5, 0.36, W - 0.5, 1.5, 0.9, TIMBER, 0.02)
    cyl(W - 0.7, 1.0, 1.0, 0.16, 1.0, LOG, verts=8, axis='Y')


def field_hospital():
    """The field hospital, 4 by 4: a long canvas tent on poles, its front flaps tied back, a red cross banner, cots
    inside, a herb drying rack, a water barrel and bandages hung on a line."""
    W, D = 4.0, 4.0
    CANVAS, CANVAS_D = (0.88, 0.85, 0.76), (0.74, 0.70, 0.60)
    stones(0.05, 0.05, W - 0.05, D - 0.05, 0.3, courses=1)
    box(0.2, 0.2, 0.28, W - 0.2, D - 0.2, 0.32, (0.62, 0.48, 0.32), jitter=0.02)
    # The tent: a ridge pole on two uprights, canvas falling to low side walls, ridged along its seams.
    for y in (0.4, D - 0.4):
        beam((W / 2, y, 0.3), (W / 2, y, 2.9), 0.1, TIMBER_D)
    beam((W / 2, 0.2, 2.9), (W / 2, D - 0.2, 2.9), 0.09, TIMBER_D)
    for side in (-1, 1):
        xe = W / 2 + side * 1.85
        for k in range(6):
            y0, y1 = 0.3 + k * (D - 0.6) / 6, 0.3 + (k + 1) * (D - 0.6) / 6
            c = CANVAS if k % 2 == 0 else CANVAS_D
            pts = [(W / 2, 2.95), (xe, 1.15), (xe + side * 0.04, 1.15), (W / 2, 3.0)]
            if side < 0:
                prism([(p[0], p[1]) for p in pts][::-1], y0, y1, c, 0.02)
            else:
                prism(pts, y0, y1, c, 0.02)
            box(min(xe, xe + side * 0.05), y0, 0.3, max(xe, xe + side * 0.05), y1, 1.17, c, jitter=0.03)
        for y in (0.3, D - 0.3):
            beam((xe + side * 0.7, y, 0.0), (xe - side * 0.05, y, 1.15), 0.02, (0.75, 0.65, 0.45))
            box(xe + side * 0.7 - 0.04, y - 0.04, -0.05, xe + side * 0.7 + 0.04, y + 0.04, 0.12, TIMBER)
    # The back end closed, the front's flaps tied back.
    prism([(W / 2 - 1.85, 1.17), (W / 2 + 1.85, 1.17), (W / 2, 2.95)], 0.25, 0.32, CANVAS_D, 0.02)
    box(W / 2 - 1.85, 0.25, 0.3, W / 2 + 1.85, 0.32, 1.17, CANVAS_D, jitter=0.02)
    for side in (-1, 1):
        prism([(W / 2 + side * 0.5, 2.6), (W / 2 + side * 1.85, 1.17), (W / 2 + side * 1.85, 0.3), (W / 2 + side * 1.2, 0.3)] if side > 0 else
              [(W / 2 + side * 1.2, 0.3), (W / 2 + side * 1.85, 0.3), (W / 2 + side * 1.85, 1.17), (W / 2 + side * 0.5, 2.6)], D - 0.32, D - 0.25, CANVAS, 0.02)
    box(W / 2 - 0.9, D - 0.35, 0.3, W / 2 + 0.9, D - 0.34, 2.0, (0.2, 0.16, 0.12))
    # A red cross banner on a pole in front.
    beam((W - 0.2, D + 0.6, 0.0), (W - 0.2, D + 0.6, 2.6), 0.06, TIMBER_D)
    box(W - 0.95, D + 0.58, 1.6, W - 0.22, D + 0.62, 2.5, CANVAS)
    box(W - 0.67, D + 0.56, 1.7, W - 0.5, D + 0.64, 2.4, RED)
    box(W - 0.88, D + 0.56, 1.97, W - 0.29, D + 0.64, 2.13, RED)
    # Cots inside, seen through the front.
    for x in (1.0, 3.0):
        box(x - 0.3, 1.0, 0.5, x + 0.3, 2.9, 0.62, CANVAS, 0.02)
        for (xx, yy) in ((x - 0.28, 1.05), (x + 0.28, 1.05), (x - 0.28, 2.85), (x + 0.28, 2.85)):
            beam((xx, yy, 0.32), (xx, yy, 0.55), 0.04, TIMBER)
        blob(x, 1.25, 0.7, 0.22, 0.15, 0.08, (0.95, 0.95, 0.92), lump=0.1)
    # A rack of drying herbs, a barrel, a line of bandages.
    for x in (-0.7, 0.2):
        beam((x, D + 0.5, 0.0), (x, D + 0.5, 1.4), 0.05, TIMBER)
    beam((-0.8, D + 0.5, 1.4), (0.3, D + 0.5, 1.4), 0.05, TIMBER)
    for k in range(5):
        blob(-0.55 + k * 0.17, D + 0.5, 1.2, 0.06, 0.05, 0.16, rng.choice((LEAF, LEAF_D, (0.55, 0.6, 0.3))), lump=0.3)
    barrel(-0.4, 1.5)
    beam((-0.6, 2.4, 1.5), (-0.6, 3.6, 1.5), 0.015, (0.75, 0.65, 0.45))
    for y in (2.6, 3.0, 3.35):
        box(-0.62, y - 0.08, 1.05, -0.58, y + 0.08, 1.5, (0.95, 0.95, 0.92))
    for y in (2.4, 3.6):
        beam((-0.6, y, 0.0), (-0.6, y, 1.55), 0.05, TIMBER)


def listening_post():
    """The listening post, 2 by 2: a squat stone drum half sunk in the ground under a little conical thatch, a big
    brass ear trumpet laid to the earth, a bench and a horn on a peg."""
    W, D = 2.0, 2.0
    BRASS = (0.78, 0.6, 0.3)
    z = 0.0
    for k in range(4):
        cyl(W / 2, D / 2, z + 0.25, 0.92 - k * 0.02, 0.5, rng.choice((STONE, STONE_L, STONE_D)), verts=10)
        z += 0.48
    cyl(W / 2, D / 2, z + 0.03, 0.98, 0.1, TIMBER_D, verts=10)
    # A cone of thatch in rings.
    for k in range(5):
        r = 1.2 - k * 0.24
        cyl(W / 2, D / 2, z + 0.15 + k * 0.28, r, 0.35, rng.choice((THATCH, THATCH_D, THATCH_L)), verts=12, r2=max(0.05, r - 0.28))
    blob(W / 2, D / 2, z + 1.55, 0.12, 0.12, 0.15, THATCH_D, lump=0.2)
    door(W / 2, D - 0.12, 0.55, 1.2)
    # A brass ear trumpet on a stand, its bell laid to the ground.
    beam((W + 0.25, 1.0, 0.0), (W + 0.25, 1.0, 0.8), 0.05, TIMBER)
    for k in range(6):
        t = k / 5
        cyl(W + 0.25 + t * 0.45, 1.0, 0.8 - t * 0.7, 0.05 + t * t * 0.3, 0.12, BRASS, verts=10, r2=0.05 + (t + 0.2) ** 2 * 0.3)
    beam((W + 0.25, 1.0, 0.85), (W - 0.05, 1.0, 1.0), 0.04, BRASS)
    # A bench and a horn on a peg.
    box(-0.6, 0.5, 0.35, -0.3, 1.5, 0.42, TIMBER, 0.02)
    for y in (0.6, 1.4):
        box(-0.55, y - 0.04, 0.0, -0.35, y + 0.04, 0.35, TIMBER_D)
    beam((0.15, D - 0.05, 1.2), (0.15, D + 0.08, 1.2), 0.03, TIMBER)
    for k in range(4):
        t = k / 3
        cyl(0.15 + t * 0.2, D + 0.1, 1.05 + t * 0.1, 0.03 + t * 0.06, 0.08, (0.9, 0.85, 0.7), verts=8)


def dock():
    """The dock, 5 by 4: a boathouse of tarred planks under thatch, its back on piles at the water, a jetty out
    in front, a ship's hull on the slip, coils of rope, a capstan and an anchor."""
    W, D = 5.0, 4.0
    TAR, TAR_D = (0.33, 0.27, 0.22), (0.24, 0.19, 0.16)
    for x in (0.25, W / 2, W - 0.25):
        for y in (0.25, D - 0.25):
            beam((x, y, -0.6), (x, y, 0.35), 0.2, LOG_D)
    box(0.1, 0.1, 0.25, W - 0.1, D - 0.1, 0.35, TIMBER, 0.02)
    for k in range(int((W - 0.4) / 0.35)):
        box(0.2 + k * 0.35, 0.16, 0.35, 0.2 + k * 0.35 + 0.34, 0.22, 2.6, rng.choice((TAR, TAR_D)), jitter=0.04)
    for x in (0.2, W - 0.2):
        for k in range(int((D - 0.4) / 0.35)):
            box(x - 0.03, 0.2 + k * 0.35, 0.35, x + 0.03, 0.2 + k * 0.35 + 0.34, 2.6, rng.choice((TAR, TAR_D)), jitter=0.04)
    for x in (0.2, W - 0.2):
        beam((x, D - 0.2, 0.35), (x, D - 0.2, 2.65), 0.2, TIMBER_D)
    beam((0.1, D - 0.2, 2.6), (W - 0.1, D - 0.2, 2.6), 0.22, TIMBER_D)
    for x, o in ((0.2, -1), (W - 0.2, 1)):
        gable_end(x, 0.2, D - 0.2, 2.65, 4.3, col=TAR, window_=False, out=o)
    gable_roof(-0.3, W + 0.3, 0.2, D - 0.2, 2.4, 4.55, 0.28, THATCH, THATCH_D, THATCH_L, sag=0.15, over=0.5, rows=5, kind='thatch')
    for i in range(12):
        x = -0.25 + (W + 0.5) * (i + 0.5) / 12
        blob(x, D / 2, 4.6 - 0.15 * math.sin(math.pi * (i + 0.5) / 12), (W + 0.5) / 12 * 0.66, 0.32, 0.2, THATCH_D, lump=0.2)
    banner(W / 2, D - 0.05, 2.45, 0.7, 0.9)
    # A hull on the slip inside, seen through the open front.
    blob(W / 2, D / 2, 0.75, 0.75, 1.5, 0.45, (0.5, 0.34, 0.2), seg=8, lump=0.03)
    box(W / 2 - 0.7, D / 2 - 1.45, 0.75, W / 2 + 0.7, D / 2 + 1.45, 1.22, (0.2, 0.16, 0.12))
    for k in range(5):
        y = D / 2 - 1.1 + k * 0.55
        beam((W / 2 - 0.7, y, 1.2), (W / 2 + 0.7, y, 1.2), 0.05, LOG_D)
    beam((W / 2, D / 2 + 1.5, 0.7), (W / 2, D / 2 + 1.75, 1.35), 0.12, LOG_D)
    # A capstan, rope coils, an anchor, barrels out front.
    cyl(0.6, D + 0.5, 0.35, 0.2, 0.7, TIMBER, verts=8)
    cyl(0.6, D + 0.5, 0.72, 0.26, 0.08, TIMBER_D, verts=8)
    for i in range(4):
        a = math.pi * i / 4
        beam((0.6 + math.cos(a) * 0.55, D + 0.5 + math.sin(a) * 0.55, 0.62), (0.6 - math.cos(a) * 0.55, D + 0.5 - math.sin(a) * 0.55, 0.62), 0.04, TIMBER_D)
    for (x, y) in ((W - 0.6, D + 0.45), (W - 1.15, D + 0.5)):
        cyl(x, y, 0.1, 0.25, 0.2, (0.72, 0.62, 0.42), verts=12, r2=0.23)
        cyl(x, y, 0.21, 0.11, 0.03, (0.3, 0.24, 0.16), verts=10)
    beam((W + 0.4, 1.3, 0.05), (W + 0.4, 1.3, 1.0), 0.08, IRON)
    beam((W + 0.4, 0.9, 0.25), (W + 0.4, 1.7, 0.25), 0.07, IRON)
    for o in (-1, 1):
        beam((W + 0.4, 1.3 + o * 0.4, 0.25), (W + 0.4, 1.3 + o * 0.5, 0.45), 0.07, IRON)
    cyl(W + 0.4, 1.3, 1.05, 0.1, 0.04, IRON, verts=8, axis='X')
    barrel(-0.35, 1.0)
    barrel(-0.35, 1.6)


# --- batch 3 ----------------------------------------------------------------------------------------------------

def merlons(x0, y0, x1, y1, z, h=0.45, w=0.45, gap=0.4, t=0.35, col=STONE):
    """A crenellated parapet round the top of a stone block x0..x1 by y0..y1 at height z."""
    for (a, b, fixed, along_x) in ((x0, x1, y0, True), (x0, x1, y1, True), (y0, y1, x0, False), (y0, y1, x1, False)):
        box(*(((a, fixed - t / 2, z, b, fixed + t / 2, z + 0.25) if along_x else (fixed - t / 2, a, z, fixed + t / 2, b, z + 0.25))), STONE_L, 0.04)
        n = max(1, int((b - a) / (w + gap)))
        for k in range(n + 1):
            u = a + k * (b - a - w) / n
            if along_x:
                box(u, fixed - t / 2, z + 0.25, u + w, fixed + t / 2, z + 0.25 + h, rng.choice((col, STONE_L)), 0.05)
            else:
                box(fixed - t / 2, u, z + 0.25, fixed + t / 2, u + w, z + 0.25 + h, rng.choice((col, STONE_L)), 0.05)


def arch_window(x, y, z, w, h, facing):
    """A tall arched window in a stone wall: dark glass under a round head, a stone surround."""
    d = {'+y': 1, '-y': -1}[facing]
    pts = [(x - w / 2, z - h / 2), (x + w / 2, z - h / 2), (x + w / 2, z + h / 2 - w / 2)]
    for i in range(1, 6):
        a = math.pi * i / 6
        pts.append((x + math.cos(a) * w / 2, z + h / 2 - w / 2 + math.sin(a) * w / 2))
    pts.append((x - w / 2, z + h / 2 - w / 2))
    if d > 0:
        prism(pts, y - 0.02, y + 0.03, GLASS, 0.0)
    else:
        prism(pts[::-1], y - 0.03, y + 0.02, GLASS, 0.0)
    for i in range(7):
        a = math.pi * i / 6
        cx, cz = x + math.cos(a) * (w / 2 + 0.08), z + h / 2 - w / 2 + math.sin(a) * (w / 2 + 0.08)
        box(cx - 0.08, y - 0.03 if d > 0 else y - 0.1, cz - 0.08, cx + 0.08, y + 0.1 if d > 0 else y + 0.03, cz + 0.08, STONE_L, 0.03)
    box(x - w / 2 - 0.1, min(y, y + d * 0.15), z - h / 2 - 0.12, x + w / 2 + 0.1, max(y, y + d * 0.15), z - h / 2, STONE_L, 0.03)
    beam((x, y + d * 0.03, z - h / 2), (x, y + d * 0.03, z + h / 2 - 0.05), 0.04, IRON)


def great_hall():
    """The great hall, 9 by 9: a long timbered hall on a tall stone floor under red tiles, a round stone tower
    with a conical slate roof at one corner, a gabled porch, tall windows, chimneys, banners and a flag."""
    W, D = 9.0, 9.0
    stone_wall(0.2, 0.2, W - 0.2, D - 0.2, 0.0, 2.8)
    box(0.0, 0.0, 2.7, W, D, 2.9, STONE_L, 0.04)
    wall_box(0.1, 0.1, W - 0.1, D - 0.1, 2.9, 5.95, PLASTER, lean=0.01)
    frame(0.1, 0.1, W - 0.1, D - 0.1, 2.9, 5.95, posts=(1.8, 3.6, 5.4, 7.2), rail=4.4)
    for x, o in ((0.12, -1), (W - 0.12, 1)):
        gable_end(x, 0.15, D - 0.15, 5.95, 10.0, out=o)
    gable_roof(-0.4, W + 0.4, 0.1, D - 0.1, 5.7, 10.4, 0.28, TILE, TILE_D, (0.68, 0.40, 0.29), sag=0.08, over=0.65, rows=10,
               lumpy=False, kind='tile')
    beam((-0.45, D / 2, 10.42), (W + 0.45, D / 2, 10.42), 0.24, TILE_D)
    for x in (1.0, 3.0, 6.0, 8.0):
        arch_window(x, D - 0.17, 1.4, 0.55, 1.4, '+y')
        arch_window(x, 0.17, 1.4, 0.55, 1.4, '-y')
    for x in (1.8, 3.6, 5.4, 7.2):
        window(x - 0.9, D + 0.02, 4.4, 0.55, 0.8, '+y')
        window(x - 0.9, -0.02, 4.4, 0.55, 0.8, '-y')
    for y in (2.0, 4.5, 7.0):
        window(W + 0.02, y, 4.4, 0.55, 0.8, '+x')
        window(-0.02, y, 4.4, 0.55, 0.8, '-x')
    # A round tower at the front left corner.
    tx, ty = 0.9, D - 0.9
    z = 0.0
    for k in range(13):
        cyl(tx, ty, z + 0.3, 1.3, 0.6, rng.choice((STONE, STONE_L, STONE_D)), verts=12)
        z += 0.58
    cyl(tx, ty, z + 0.1, 1.42, 0.2, STONE_L, verts=12)
    for k in range(6):
        r = 1.6 - k * 0.27
        cyl(tx, ty, z + 0.3 + k * 0.5, r, 0.55, rng.choice((SLATE, SLATE_D)), verts=12, r2=max(0.05, r - 0.3))
    flag(tx, ty, z + 3.3, 1.4)
    for zz in (2.0, 4.3, 6.4):
        window(tx, ty + 1.3, zz, 0.3, 0.55, '+y', shutters=None)
    # The porch and door.
    px = W / 2
    stone_wall(px - 1.3, D - 0.3, px + 1.3, D + 1.3, 0.0, 2.6, quoins=False)
    box(px - 0.75, D + 1.25, 0.0, px + 0.75, D + 1.36, 2.0, (0.08, 0.06, 0.05))
    door(px, D + 1.32, 1.3, 1.95)
    since = len(parts)
    gable_roof(D - 0.6, D + 1.65, px - 1.4, px + 1.4, 2.4, 4.1, 0.22, TILE, TILE_D, (0.68, 0.40, 0.29), sag=0.0, over=0.35,
               rows=4, lumpy=False, kind='tile')
    swap_xy(since)
    prism([(px - 1.3, 2.6), (px + 1.3, 2.6), (px, 3.9)], D + 1.25, D + 1.33, STONE, 0.03)
    cyl(px, D + 1.36, 3.15, 0.3, 0.05, GOLD, verts=10, axis='Y')
    for x in (px - 2.0, px + 2.0):
        banner(x, D + 0.02, 5.6, 0.7, 2.2)
    chimney(W - 0.55, 0.55, 3.0, 11.6)
    chimney(W - 3.0, 0.55, 3.0, 11.0)
    for x in (px - 1.9, px + 1.9):
        cyl(x, D + 1.6, 0.4, 0.3, 0.8, STONE, verts=8, r2=0.36)
        blob(x, D + 1.6, 0.95, 0.35, 0.35, 0.3, LEAF, lump=0.25)


def warehouse():
    """The warehouse, 7 by 7: a big barn of weathered planks on a stone footing under a tile roof, a loft door with
    a hoist beam, a wide double door, a loading platform with sacks, crates and barrels."""
    W, D = 7.0, 7.0
    WEATHER, WEATHER_D = (0.60, 0.56, 0.50), (0.45, 0.42, 0.38)
    stone_wall(0.15, 0.15, W - 0.15, D - 0.15, 0.0, 0.9, quoins=False)
    for k in range(int((W - 0.4) / 0.33)):
        x = 0.2 + k * 0.33
        for y in (0.2, D - 0.26):
            box(x, y, 0.9, x + 0.32, y + 0.06, 3.95, rng.choice((WEATHER, WEATHER_D)), jitter=0.05)
    for k in range(int((D - 0.4) / 0.33)):
        y = 0.2 + k * 0.33
        for x in (0.2, W - 0.26):
            box(x, y, 0.9, x + 0.06, y + 0.32, 3.95, rng.choice((WEATHER, WEATHER_D)), jitter=0.05)
    box(0.26, 0.26, 0.9, W - 0.26, D - 0.26, 3.9, WEATHER_D)
    frame(0.18, 0.18, W - 0.18, D - 0.18, 0.9, 3.95, posts=(W / 2,), braces=True, rail=2.4)
    for x, o in ((0.2, -1), (W - 0.2, 1)):
        prism_x([(0.2, 3.95), (D - 0.2, 3.95), (D / 2, 7.1)], x - 0.04, x + 0.04, WEATHER, 0.04)
    gable_roof(-0.35, W + 0.35, 0.2, D - 0.2, 3.7, 7.5, 0.26, TILE, TILE_D, (0.68, 0.40, 0.29), sag=0.1, over=0.55, rows=8,
               lumpy=False, kind='tile')
    beam((-0.4, D / 2, 7.52), (W + 0.4, D / 2, 7.52), 0.22, TILE_D)
    # A wide double door and a loft door with a hoist beam over it.
    for x0, x1 in ((W / 2 - 1.1, W / 2), (W / 2, W / 2 + 1.1)):
        box(x0 + 0.02, D - 0.2, 0.9, x1 - 0.02, D - 0.1, 3.0, DOOR, 0.02, jitter=0.03)
        beam((x0 + 0.05, D - 0.07, 1.0), (x1 - 0.05, D - 0.07, 2.9), 0.08, TIMBER_D)
    beam((W / 2 - 1.2, D - 0.05, 3.05), (W / 2 + 1.2, D - 0.05, 3.05), 0.16, TIMBER_D)
    box(W / 2 - 0.5, D - 0.22, 3.3, W / 2 + 0.5, D - 0.12, 4.5, DOOR, 0.02)
    beam((W / 2, D - 0.3, 4.8), (W / 2, D + 1.1, 4.8), 0.16, TIMBER_D)
    beam((W / 2, D + 1.0, 4.75), (W / 2, D + 1.0, 2.6), 0.025, (0.75, 0.65, 0.45))
    cyl(W / 2, D + 1.0, 4.65, 0.1, 0.12, IRON, verts=8, axis='X')
    for k in range(2):
        blob(W / 2 + (k - 0.5) * 0.2, D + 1.0, 2.4, 0.2, 0.2, 0.25, (0.78, 0.68, 0.48), lump=0.2)
    # A loading platform with goods.
    box(0.4, D - 0.1, 0.0, 2.3, D + 1.0, 0.85, TIMBER, 0.02)
    for x in (0.5, 2.2):
        beam((x, D + 0.9, 0.0), (x, D + 0.9, 0.8), 0.12, TIMBER_D)
    for x in (0.8, 1.4):
        sack(x, D + 0.5, 1.1)
    crate(1.95, D + 0.5, 0.85, 0.25)
    for (x, y) in ((W - 0.9, D + 0.5), (W - 0.35, D + 0.55), (W - 0.6, D + 1.05)):
        barrel(x, y)
    crate(W + 0.4, 2.0, 0.0, 0.3); crate(W + 0.4, 2.0, 0.6, 0.22); crate(W + 0.4, 2.8, 0.0, 0.28)
    for y in (4.0, 4.6, 5.2):
        sack(W + 0.35, y)
    for k in range(3):
        window(1.5 + k * 2.0, -0.02, 3.0, 0.5, 0.45, '-y', shutters=None)


def great_barracks():
    """The great barracks, 8 by 7: a long stone hall with a timbered upper floor under red tiles, a gatehouse front
    with a battlemented top, weapon racks, a training dummy and targets, banners."""
    W, D = 8.0, 7.0
    stone_wall(0.2, 0.2, W - 0.2, D - 0.2, 0.0, 2.2)
    wall_box(0.1, 0.1, W - 0.1, D - 0.1, 2.2, 3.95, PLASTER, lean=0.0)
    frame(0.1, 0.1, W - 0.1, D - 0.1, 2.2, 3.95, posts=(1.6, 3.2, 4.8, 6.4))
    for x, o in ((0.12, -1), (W - 0.12, 1)):
        gable_end(x, 0.15, D - 0.15, 3.95, 6.9, out=o)
    gable_roof(-0.35, W + 0.35, 0.1, D - 0.1, 3.7, 7.3, 0.26, TILE, TILE_D, (0.68, 0.40, 0.29), sag=0.08, over=0.55, rows=8,
               lumpy=False, kind='tile')
    beam((-0.4, D / 2, 7.32), (W + 0.4, D / 2, 7.32), 0.22, TILE_D)
    # A gatehouse in front: a square stone tower with an arched door and battlements.
    gx0, gx1 = W / 2 - 1.3, W / 2 + 1.3
    stone_wall(gx0, D - 0.6, gx1, D + 0.9, 0.0, 4.6)
    merlons(gx0 - 0.05, D - 0.65, gx1 + 0.05, D + 0.95, 4.6)
    pts = [(W / 2 - 0.7, 0.0), (W / 2 + 0.7, 0.0), (W / 2 + 0.7, 1.6)]
    for i in range(1, 6):
        a = math.pi * i / 6
        pts.append((W / 2 + math.cos(a) * 0.7, 1.6 + math.sin(a) * 0.7))
    pts.append((W / 2 - 0.7, 1.6))
    prism(pts, D + 0.85, D + 0.97, (0.08, 0.06, 0.05), 0.0)
    door(W / 2, D + 0.9, 1.2, 1.9)
    box(W / 2 - 0.15, D + 0.94, 2.55, W / 2 + 0.15, D + 1.0, 3.7, TEAM)
    prism([(W / 2 - 0.55, 2.7), (W / 2 + 0.55, 2.7), (W / 2 + 0.55, 3.6), (W / 2, 3.35), (W / 2 - 0.55, 3.6)], D + 0.92, D + 1.0, TEAM, 0.0)
    for zz in (3.2, ):
        for x in (gx0 + 0.4, gx1 - 0.4):
            box(x - 0.06, D + 0.88, zz - 0.3, x + 0.06, D + 0.96, zz + 0.3, (0.08, 0.06, 0.05))
    flag(W / 2, D + 0.15, 5.3, 1.3)
    for x in (1.2, 2.6, 5.4, 6.8):
        window(x, D - 0.18, 1.2, 0.35, 0.6, '+y', shutters=None)
        window(x, D + 0.02, 3.1, 0.5, 0.65, '+y')
        window(x, -0.02, 3.1, 0.5, 0.65, '-y')
    for x in (1.9, 6.1):
        banner(x, D + 0.02, 2.15, 0.55, 1.6)
    # A weapon rack, a dummy, a target.
    box(-0.9, 1.0, 0.6, -0.3, 3.0, 0.7, TIMBER, 0.02)
    for x in (-0.85, -0.35):
        for y in (1.05, 2.95):
            beam((x, y, 0.0), (x, y, 0.7), 0.05, TIMBER_D)
    for k in range(5):
        y = 1.3 + k * 0.35
        beam((-0.6, y, 0.05), (-0.6, y + 0.05, 1.9), 0.04, TIMBER)
        prism([(-0.66, 1.9), (-0.54, 1.9), (-0.6, 2.15)], y - 0.02 + 0.05, y + 0.02 + 0.05, (0.75, 0.76, 0.8), 0.0)
    beam((W + 0.7, 2.0, 0.0), (W + 0.7, 2.0, 1.6), 0.1, TIMBER)
    beam((W + 0.7, 1.6, 1.25), (W + 0.7, 2.4, 1.25), 0.08, TIMBER)
    blob(W + 0.7, 2.0, 1.2, 0.22, 0.22, 0.32, (0.78, 0.68, 0.48), lump=0.2)
    blob(W + 0.7, 2.0, 1.7, 0.15, 0.15, 0.16, (0.78, 0.68, 0.48), lump=0.2)
    cyl(W + 0.6, 4.5, 0.8, 0.5, 0.15, (0.85, 0.8, 0.65), verts=14, axis='X')
    cyl(W + 0.67, 4.5, 0.8, 0.34, 0.03, RED, verts=12, axis='X')
    cyl(W + 0.69, 4.5, 0.8, 0.14, 0.03, (0.85, 0.8, 0.65), verts=10, axis='X')
    beam((W + 0.5, 4.5, 0.0), (W + 0.55, 4.5, 0.5), 0.06, TIMBER)


def castle_keep():
    """The castle keep, 11 by 11: a great square stone keep with a battlemented top, round towers on its corners
    with slate cones, arrow slits, a gatehouse with a portcullis in front, a hall roof inside, banners and flags."""
    W, D = 11.0, 11.0
    stone_wall(1.0, 1.0, W - 1.0, D - 1.0, 0.0, 7.6)
    for zz in (2.6, 5.2):
        box(0.9, 0.9, zz, W - 0.9, D - 0.9, zz + 0.15, STONE_L, 0.03)
    merlons(1.0, 1.0, W - 1.0, D - 1.0, 7.6, t=0.4)
    gable_roof(1.5, W - 1.5, 1.5, D - 1.5, 7.4, 10.2, 0.26, SLATE, SLATE_D, (0.36, 0.40, 0.48), sag=0.0, over=0.1, rows=7,
               lumpy=False, kind='slate')
    for x, o in ((1.5, -1), (W - 1.5, 1)):
        prism_x([(1.5, 7.6), (D - 1.5, 7.6), (D / 2, 10.0)], x - 0.08, x + 0.08, STONE, 0.04)
    for (tx, ty) in ((1.3, 1.3), (W - 1.3, 1.3), (1.3, D - 1.3), (W - 1.3, D - 1.3)):
        z = 0.0
        for k in range(16):
            cyl(tx, ty, z + 0.3, 1.25, 0.6, rng.choice((STONE, STONE_L, STONE_D)), verts=12)
            z += 0.58
        cyl(tx, ty, z + 0.12, 1.4, 0.25, STONE_L, verts=12)
        for k in range(8):
            a = 2 * math.pi * k / 8
            box(tx + math.cos(a) * 1.25 - 0.2, ty + math.sin(a) * 1.25 - 0.2, z + 0.25, tx + math.cos(a) * 1.25 + 0.2, ty + math.sin(a) * 1.25 + 0.2, z + 0.7, STONE, 0.04)
        for k in range(6):
            r = 1.2 - k * 0.2
            cyl(tx, ty, z + 0.5 + k * 0.45, r, 0.5, rng.choice((SLATE, SLATE_D)), verts=12, r2=max(0.05, r - 0.22))
        flag(tx, ty, z + 3.1, 1.3)
        for zz in (2.5, 5.0, 7.5):
            for a in (0.25, 0.75, 1.25, 1.75):
                ang = math.pi * a
                box(tx + math.cos(ang) * 1.27 - 0.06, ty + math.sin(ang) * 1.27 - 0.06, zz - 0.35, tx + math.cos(ang) * 1.27 + 0.06, ty + math.sin(ang) * 1.27 + 0.06, zz + 0.35, (0.07, 0.06, 0.05))
    for x in (3.5, 5.5, 7.5):
        for zz in (3.8, 6.4):
            arch_window(x, D - 0.97, zz, 0.45, 1.0, '+y')
            arch_window(x, 0.97, zz, 0.45, 1.0, '-y')
    # The gatehouse with a portcullis.
    gx0, gx1 = W / 2 - 1.6, W / 2 + 1.6
    stone_wall(gx0, D - 1.2, gx1, D + 0.4, 0.0, 5.2)
    merlons(gx0 - 0.05, D - 1.25, gx1 + 0.05, D + 0.45, 5.2)
    pts = [(W / 2 - 0.9, 0.0), (W / 2 + 0.9, 0.0), (W / 2 + 0.9, 2.0)]
    for i in range(1, 6):
        a = math.pi * i / 6
        pts.append((W / 2 + math.cos(a) * 0.9, 2.0 + math.sin(a) * 0.9))
    pts.append((W / 2 - 0.9, 2.0))
    prism(pts, D + 0.35, D + 0.47, (0.06, 0.05, 0.04), 0.0)
    for k in range(6):
        x = W / 2 - 0.75 + k * 0.3
        beam((x, D + 0.5, 0.6), (x, D + 0.5, 2.6), 0.06, IRON)
    for z in (0.9, 1.5, 2.1):
        beam((W / 2 - 0.85, D + 0.52, z), (W / 2 + 0.85, D + 0.52, z), 0.05, IRON)
    for i in range(7):
        a = math.pi * i / 6
        cx, cz = W / 2 + math.cos(a) * 1.05, 2.0 + math.sin(a) * 1.05
        box(cx - 0.14, D + 0.38, cz - 0.14, cx + 0.14, D + 0.55, cz + 0.14, STONE_L, 0.03)
    for x in (W / 2 - 2.4, W / 2 + 2.4):
        banner(x, D - 0.97, 7.3, 0.9, 3.0)
    box(W / 2 - 0.4, D + 0.45, 3.4, W / 2 + 0.4, D + 0.52, 4.4, TEAM)
    cyl(W / 2, D + 0.53, 3.9, 0.25, 0.04, GOLD, verts=10, axis='Y')
    chimney(W - 0.55, 0.55, 4.0, 13.0)


def ashlar(a, b, fixed, z0, z1, along_x, out, ch=0.5, lo=0.7, hi=1.25, proud=0.07, cols=(STONE, STONE, STONE, STONE_L, STONE_D)):
    """A wall face of cut stone from a to b along x (or y) at `fixed`, facing `out` (+1 or -1): courses of squared
    blocks of uneven lengths, their joints staggered, each a little proud of the wall behind (which the caller makes)."""
    k, z = 0, z0
    while z < z1 - 0.05:
        top = min(z + ch, z1)
        t = a - (0.0 if k % 2 == 0 else rng.uniform(0.3, 0.6))
        while t < b - 0.05:
            m = min(t + rng.uniform(lo, hi), b)
            if b - m < 0.35: m = b
            u0, u1 = max(t, a) + 0.02, m - 0.02
            d = fixed + out * (proud + rng.uniform(0.0, 0.03))
            d0, d1 = min(fixed, d), max(fixed, d)
            col = rng.choice(cols)
            if along_x: box(u0, d0, z + 0.02, u1, d1, top - 0.02, col, 0.0, jitter=0.07, wonk=0.012)
            else: box(d0, u0, z + 0.02, d1, u1, top - 0.02, col, 0.0, jitter=0.07, wonk=0.012)
            t = m
        z = top
        k += 1


def round_ashlar(cx, cy, r, z0, z1, n=12, ch=0.5, proud=0.06, cols=(STONE, STONE, STONE, STONE_L, STONE_D)):
    """A round tower's face of cut stone from z0 to z1: a drum of mortar with courses of n stones round it, each a
    little proud of the drum, the joints of one course over the middles of the stones below."""
    cyl(cx, cy, (z0 + z1) / 2, r, z1 - z0, STONE_D, verts=n * 2, jitter=0.02)
    k, z = 0, z0
    while z < z1 - 0.05:
        top = min(z + ch, z1)
        turn = (0.5 if k % 2 else 0.0) + rng.uniform(-0.12, 0.12)
        for i in range(n):
            a0, a1 = 2 * math.pi * (i + turn) / n + 0.014, 2 * math.pi * (i + 1 + turn) / n - 0.014
            ro, ri = r + proud + rng.uniform(0.0, 0.03), r - 0.05
            ring = [(cx + math.cos(a0) * ri, cy + math.sin(a0) * ri), (cx + math.cos(a1) * ri, cy + math.sin(a1) * ri),
                    (cx + math.cos(a1) * ro, cy + math.sin(a1) * ro), (cx + math.cos(a0) * ro, cy + math.sin(a0) * ro)]
            piece([(x, y, z + 0.02) for (x, y) in ring], [(x, y, top - 0.02) for (x, y) in ring], rng.choice(cols), 0.07)
        z = top
        k += 1


def portcullis(cx, y, w, h, bars=6):
    """A gate's dark archway w wide and h to the spring of its round head, facing +y at y, an iron grille let down in
    it and a ring of stones round the arch."""
    pts = [(cx - w / 2, 0.0), (cx + w / 2, 0.0), (cx + w / 2, h)]
    for i in range(1, 6):
        a = math.pi * i / 6
        pts.append((cx + math.cos(a) * w / 2, h + math.sin(a) * w / 2))
    pts.append((cx - w / 2, h))
    prism(pts, y, y + 0.1, (0.06, 0.05, 0.04), 0.0)
    for k in range(bars):
        x = cx - w / 2 + (k + 0.5) * w / bars
        beam((x, y + 0.14, 0.5), (x, y + 0.14, h + w * 0.32), 0.06, IRON)
    for z in (0.8, h * 0.62, h * 1.05):
        beam((cx - w / 2 + 0.05, y + 0.16, z), (cx + w / 2 - 0.05, y + 0.16, z), 0.05, IRON)
    for i in range(9):
        a = math.pi * i / 8
        vx, vz = cx + math.cos(a) * (w / 2 + 0.16), h + math.sin(a) * (w / 2 + 0.16)
        box(vx - 0.15, y + 0.02, vz - 0.15, vx + 0.15, y + 0.2, vz + 0.15, STONE_L, 0.03)
    for sx in (-1, 1):
        box(cx + sx * (w / 2 + 0.16) - 0.15, y + 0.02, 0.0, cx + sx * (w / 2 + 0.16) + 0.15, y + 0.2, h, STONE_L, 0.03)


def brazier(x, y, z):
    """An iron fire basket on a post, its coals always glowing."""
    beam((x, y, z), (x, y, z + 0.55), 0.07, IRON)
    cyl(x, y, z + 0.68, 0.16, 0.26, IRON, verts=8, r2=0.26)
    blob(x, y, z + 0.86, 0.2, 0.2, 0.16, EMBER, lump=0.25)


def citadel():
    """The citadel, 13 by 13: curtain walls of cut stone nine high with a battlemented walk, a round tower on each
    corner under a cone of slates, a steep slate roof rising from the walls to a great square tower in the middle,
    twenty high, with turrets on its corners under a tall roof of its own, a gatehouse with a portcullis and fire
    baskets, banners and flags. Each tower stands in the columns the building's blocks give it (the citadel's parts in
    data/buildings.json), so each goes over by itself when the citadel comes down."""
    W, D = 13.0, 13.0
    C = W / 2
    top = 8.6
    # The curtain walls between the corner towers: mortar faced with cut stone, a plinth, string courses, battlements.
    box(0.45, 0.45, 0.0, W - 0.45, D - 0.45, top, STONE_D, jitter=0.02)
    for (fixed, ax, out) in ((0.45, True, -1), (D - 0.45, True, 1), (0.45, False, -1), (W - 0.45, False, 1)):
        ashlar(2.7, W - 2.7, fixed, 0.0, top, ax, out)
    box(0.33, 0.33, 0.0, W - 0.33, D - 0.33, 0.55, STONE_D, 0.05)
    for zz in (3.1, 6.1):
        box(0.34, 0.34, zz, W - 0.34, D - 0.34, zz + 0.16, STONE_L, 0.03)
    merlons(0.5, 0.5, W - 0.5, D - 0.5, top, h=0.55, w=0.5, gap=0.42, t=0.42)
    # The roof: from the wall-walk steeply up to the great tower, in courses of slate. Each course is four slabs, one
    # a side, that stop just short of the great tower's own columns: nothing of the roof lies inside the tower, so
    # once the walls and the roof are down the tower stands in its own stone (the game deals a model's faces to the
    # building's blocks, and the tower's blocks go over with the tower).
    z0, z1, h0, h1, rings = top + 0.3, 12.95, (W - 2.0) / 2, 2.52, 8
    def eave(t):
        return h0 + (h1 - h0) * t, z0 + (z1 - z0) * t + 0.3 * (1 - t) ** 3
    for k in range(rings):
        (ha, za), (hb, zb) = eave(k / rings), eave((k + 1) / rings)
        for (sx, sy) in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            def at(h, z, s):
                return (C + sx * h - sy * s * h, C + sy * h + sx * s * h, z)
            piece([at(ha, za - 0.14, -1), at(ha, za - 0.14, 1), at(hb, zb - 0.14, 1), at(hb, zb - 0.14, -1)],
                  [at(ha, za, -1), at(ha, za, 1), at(hb, zb, 1), at(hb, zb, -1)], SLATE if k % 2 == 0 else SLATE_D, 0.03)

    # A round tower on each corner, fourteen high: a battered foot, drums of stone, a corbelled gallery, a cone of slates.
    for (tx, ty) in ((1.5, 1.5), (W - 1.5, 1.5), (1.5, D - 1.5), (W - 1.5, D - 1.5)):
        cyl(tx, ty, 0.45, 1.7, 0.9, STONE_D, verts=14, r2=1.5)
        z = 13.4
        round_ashlar(tx, ty, 1.42, 0.9, z)
        cyl(tx, ty, z + 0.05, 1.5, 0.3, STONE_D, verts=14, r2=1.72)
        cyl(tx, ty, z + 0.33, 1.72, 0.26, STONE_L, verts=14)
        for k in range(10):
            a = 2 * math.pi * (k + 0.5) / 10
            mx, my = tx + math.cos(a) * 1.55, ty + math.sin(a) * 1.55
            box(mx - 0.22, my - 0.22, z + 0.46, mx + 0.22, my + 0.22, z + 0.98, STONE, 0.04)
        for k in range(7):
            r = 1.42 - k * 0.2
            cyl(tx, ty, z + 0.62 + k * 0.4, r, 0.46, rng.choice((SLATE, SLATE_D)), verts=14, r2=max(0.04, r - 0.22))
        blob(tx, ty, z + 3.32, 0.1, 0.1, 0.14, GOLD, lump=0.0)
        flag(tx, ty, z + 3.3, 1.3)
        for zz in (3.6, 7.2, 10.6, 12.6):
            for a in (0.25, 0.75, 1.25, 1.75):
                ang = math.pi * a
                sx, sy = tx + math.cos(ang) * 1.5, ty + math.sin(ang) * 1.5
                box(sx - 0.07, sy - 0.07, zz - 0.38, sx + 0.07, sy + 0.07, zz + 0.38, (0.07, 0.06, 0.05))

    # The great tower through the roof: square, twenty high. Under the roof it is plain (seen only once the walls are
    # down); over it cut stone with long quoins, tall windows, a corbelled top with battlements and a turret a corner.
    g0, g1 = C - 2.4, C + 2.4
    box(g0, g0, 0.0, g1, g1, 19.5, STONE_D, jitter=0.02)
    for (fixed, ax, out) in ((g0, True, -1), (g1, True, 1), (g0, False, -1), (g1, False, 1)):
        ashlar(g0 + 0.3, g1 - 0.3, fixed, 12.0, 19.5, ax, out, ch=0.52)
        ashlar(g0, g1, fixed, 0.0, 12.0, ax, out, ch=1.0, lo=1.4, hi=2.2, proud=0.05)
    z, k = 12.0, 0
    while z < 19.4:
        for (x, y) in ((g0, g0), (g1, g0), (g0, g1), (g1, g1)):
            sx, sy = (0.36, 0.2) if k % 2 else (0.2, 0.36)
            box(x - sx, y - sy, z + 0.02, x + sx, y + sy, min(z + 0.5, 19.5), STONE_L, 0.05, jitter=0.06)
        z += 0.52
        k += 1
    box(g0 - 0.3, g0 - 0.3, 19.5, g1 + 0.3, g1 + 0.3, 19.95, STONE_L, 0.05)
    # A string course where the roof meets it, over the roof's top edge.
    box(g0 - 0.2, g0 - 0.2, 13.0, g1 + 0.2, g1 + 0.2, 13.32, STONE_L, 0.04)
    for k in range(6):
        u = g0 + 0.2 + k * (g1 - g0 - 0.4) / 5
        for (fixed, ax, out) in ((g0, True, -1), (g1, True, 1), (g0, False, -1), (g1, False, 1)):
            if ax: box(u - 0.13, min(fixed, fixed + out * 0.28), 19.1, u + 0.13, max(fixed, fixed + out * 0.28), 19.5, STONE, 0.03)
            else: box(min(fixed, fixed + out * 0.28), u - 0.13, 19.1, max(fixed, fixed + out * 0.28), u + 0.13, 19.5, STONE, 0.03)
    merlons(g0 - 0.26, g0 - 0.26, g1 + 0.26, g1 + 0.26, 19.95, h=0.6, w=0.55, gap=0.45, t=0.45)
    hip_roof(C, C, 4.3, 4.3, 20.1, 3.3, SLATE, SLATE_D, flare=0.25, rings=7, thick=0.12, power=1.25, peak=0.08)
    blob(C, C, 23.6, 0.14, 0.14, 0.2, GOLD, lump=0.0)
    flag(C, C, 23.55, 1.9)
    for (x, y) in ((g0, g0), (g1, g0), (g0, g1), (g1, g1)):
        cyl(x, y, 18.45, 0.28, 0.9, STONE_D, verts=10, r2=0.62)
        cyl(x, y, 19.85, 0.62, 1.9, STONE, verts=10)
        cyl(x, y, 20.9, 0.7, 0.2, STONE_L, verts=10)
        cyl(x, y, 21.6, 0.72, 1.2, SLATE_D, verts=10, r2=0.04)
    for zz in (14.9, 17.5):
        arch_window(C - 1.0, g1 + 0.11, zz, 0.5, 1.2, '+y')
        arch_window(C + 1.0, g1 + 0.11, zz, 0.5, 1.2, '+y')
        arch_window(C - 1.0, g0 - 0.11, zz, 0.5, 1.2, '-y')
        arch_window(C + 1.0, g0 - 0.11, zz, 0.5, 1.2, '-y')
        for x in (g0 - 0.1, g1 + 0.1):
            for y in (C - 1.0, C + 1.0):
                box(x - 0.05, y - 0.07, zz - 0.5, x + 0.05, y + 0.07, zz + 0.5, (0.07, 0.06, 0.05))
    banner(C, g1 + 0.13, 19.0, 1.3, 3.4)

    # Tall windows in the front and back walls, slits in the sides.
    for x in (3.5, 9.5):
        for zz in (4.6, 7.3):
            arch_window(x, D - 0.34, zz, 0.5, 1.1, '+y')
            arch_window(x, 0.34, zz, 0.5, 1.1, '-y')
    for x in (C - 1.4, C + 1.4):
        arch_window(x, 0.34, 4.6, 0.5, 1.1, '-y')
        arch_window(x, 0.34, 7.3, 0.5, 1.1, '-y')
    for x in (0.36, W - 0.36):
        for y in (4.0, C, D - 4.0):
            for zz in (4.6, 7.3):
                box(x - 0.05, y - 0.07, zz - 0.45, x + 0.05, y + 0.07, zz + 0.45, (0.07, 0.06, 0.05))

    # The gatehouse in front: a stout block of its own with battlements, the portcullis, a shield and fire baskets.
    gx0, gx1 = C - 1.9, C + 1.9
    box(gx0, D - 1.0, 0.0, gx1, D + 0.3, 6.6, STONE_D, jitter=0.02)
    ashlar(gx0, gx1, D + 0.3, 0.0, 6.6, True, 1)
    ashlar(D - 0.45, D + 0.3, gx0, 0.0, 6.6, False, -1, lo=0.4, hi=0.7)
    ashlar(D - 0.45, D + 0.3, gx1, 0.0, 6.6, False, 1, lo=0.4, hi=0.7)
    box(gx0 - 0.1, D - 1.0, 6.6, gx1 + 0.1, D + 0.4, 6.82, STONE_L, 0.04)
    merlons(gx0 - 0.05, D - 0.95, gx1 + 0.05, D + 0.35, 6.82)
    portcullis(C, D + 0.4, 1.9, 2.3)
    box(C - 0.5, D + 0.42, 4.2, C + 0.5, D + 0.5, 5.5, TEAM)
    prism([(C - 0.5, 4.2), (C + 0.5, 4.2), (C, 3.65)], D + 0.42, D + 0.5, TEAM, 0.0)
    cyl(C, D + 0.52, 4.75, 0.3, 0.05, GOLD, verts=10, axis='Y')
    for x in (gx0 + 0.35, gx1 - 0.35):
        brazier(x, D - 0.1, 6.82)
        box(x - 0.06, D + 0.38, 3.9, x + 0.06, D + 0.46, 4.7, (0.07, 0.06, 0.05))
    for x in (C - 3.3, C + 3.3):
        banner(x, D - 0.33, 8.1, 1.0, 3.4)


def fortress():
    """The fortress, 10 by 9: a hall of cut stone six high with a battlemented walk under a steep tiled roof, a square
    tower either side of its gate, eleven high, each battlemented under a spire of tiles, a portcullis between them,
    weapon racks, a training dummy and a target, banners and flags. Its towers stand in the columns the building's
    blocks give them (the fortress's parts in data/buildings.json)."""
    W, D = 10.0, 9.0
    C = W / 2
    top = 5.7
    box(0.35, 0.35, 0.0, W - 0.35, D - 0.35, top, STONE_D, jitter=0.02)
    ashlar(0.35, W - 0.35, 0.35, 0.0, top, True, -1)
    ashlar(0.35, D - 2.9, 0.35, 0.0, top, False, -1)
    ashlar(0.35, D - 2.9, W - 0.35, 0.0, top, False, 1)
    ashlar(2.9, W - 2.9, D - 0.35, 0.0, top, True, 1)
    box(0.24, 0.24, 0.0, W - 0.24, D - 0.24, 0.5, STONE_D, 0.05)
    box(0.25, 0.25, 3.0, W - 0.25, D - 0.25, 3.15, STONE_L, 0.03)
    merlons(0.4, 0.4, W - 0.4, D - 0.4, top, h=0.5, w=0.48, gap=0.4, t=0.4)
    hip_roof(C, D / 2, W - 1.8, D - 1.8, top + 0.3, 5.0, TILE, TILE_D, flare=0.3, rings=8, thick=0.14, power=1.15, peak=0.25)
    blob(C, D / 2, top + 5.5, 0.12, 0.12, 0.18, GOLD, lump=0.0)

    # The two gate towers, square, eleven high: cut stone, a corbelled top with battlements, a spire of tiles.
    for tx in (1.5, W - 1.5):
        ty = D - 1.5
        x0, x1, y0, y1 = tx - 1.42, tx + 1.42, ty - 1.42, ty + 1.42
        box(x0, y0, 0.0, x1, y1, 10.7, STONE_D, jitter=0.02)
        for (a, b, fixed, ax, out) in ((x0, x1, y0, True, -1), (x0, x1, y1, True, 1), (y0, y1, x0, False, -1), (y0, y1, x1, False, 1)):
            ashlar(a + 0.25, b - 0.25, fixed, 0.0, 10.7, ax, out)
        z, k = 0.0, 0
        while z < 10.6:
            for (x, y) in ((x0, y0), (x1, y0), (x0, y1), (x1, y1)):
                sx, sy = (0.32, 0.18) if k % 2 else (0.18, 0.32)
                box(x - sx, y - sy, z + 0.02, x + sx, y + sy, min(z + 0.5, 10.7), STONE_L, 0.05, jitter=0.06)
            z += 0.52
            k += 1
        box(x0 - 0.14, y0 - 0.14, 0.0, x1 + 0.14, y1 + 0.14, 0.7, STONE_D, 0.06)
        box(x0 - 0.24, y0 - 0.24, 10.7, x1 + 0.24, y1 + 0.24, 11.05, STONE_L, 0.05)
        merlons(x0 - 0.2, y0 - 0.2, x1 + 0.2, y1 + 0.2, 11.05, h=0.5, w=0.5, gap=0.42, t=0.4)
        hip_roof(tx, ty, 2.5, 2.5, 11.15, 2.4, TILE, TILE_D, flare=0.2, rings=6, thick=0.1, power=1.3, peak=0.06)
        blob(tx, ty, 13.72, 0.1, 0.1, 0.14, GOLD, lump=0.0)
        flag(tx, ty, 13.7, 1.3)
        for zz in (3.6, 6.6, 9.2):
            box(tx - 0.06, y1 + 0.04, zz - 0.4, tx + 0.06, y1 + 0.14, zz + 0.4, (0.07, 0.06, 0.05))
            ox = x0 - 0.1 if tx < C else x1 + 0.1
            box(ox - 0.05, ty - 0.06, zz - 0.4, ox + 0.05, ty + 0.06, zz + 0.4, (0.07, 0.06, 0.05))

    # The gate between them: the portcullis, a banner over it, tall windows up the hall's front and back.
    portcullis(C, D - 0.25, 1.7, 2.1)
    box(C - 0.45, D - 0.24, 3.55, C + 0.45, D - 0.16, 4.75, TEAM)
    prism([(C - 0.45, 3.55), (C + 0.45, 3.55), (C, 3.05)], D - 0.24, D - 0.16, TEAM, 0.0)
    cyl(C, D - 0.14, 4.15, 0.26, 0.05, GOLD, verts=10, axis='Y')
    for x in (2.2, 4.0, 6.0, 7.8):
        arch_window(x, 0.24, 4.4, 0.45, 1.0, '-y')
    for x in (C - 1.5, C + 1.5):
        brazier(x, D - 0.6, top + 0.25)
    for y in (1.6, 3.4):
        for x in (0.26, W - 0.26):
            box(x - 0.05, y - 0.07, 4.0, x + 0.05, y + 0.07, 4.9, (0.07, 0.06, 0.05))
    for x in (0.0, W):
        banner_side = x - 0.02 if x == 0.0 else x + 0.02
        box(banner_side - 0.03, 2.2, 1.6, banner_side + 0.03, 3.0, 4.6, TEAM)
    # A weapon rack, a dummy, a target, as at every barracks.
    box(-0.9, 1.0, 0.6, -0.3, 3.0, 0.7, TIMBER, 0.02)
    for x in (-0.85, -0.35):
        for y in (1.05, 2.95):
            beam((x, y, 0.0), (x, y, 0.7), 0.05, TIMBER_D)
    for k in range(5):
        y = 1.3 + k * 0.35
        beam((-0.6, y, 0.05), (-0.6, y + 0.05, 1.9), 0.04, TIMBER)
        prism([(-0.66, 1.9), (-0.54, 1.9), (-0.6, 2.15)], y - 0.02 + 0.05, y + 0.02 + 0.05, (0.75, 0.76, 0.8), 0.0)
    beam((W + 0.7, 2.0, 0.0), (W + 0.7, 2.0, 1.6), 0.1, TIMBER)
    beam((W + 0.7, 1.6, 1.25), (W + 0.7, 2.4, 1.25), 0.08, TIMBER)
    blob(W + 0.7, 2.0, 1.2, 0.22, 0.22, 0.32, (0.78, 0.68, 0.48), lump=0.2)
    blob(W + 0.7, 2.0, 1.7, 0.15, 0.15, 0.16, (0.78, 0.68, 0.48), lump=0.2)
    cyl(W + 0.6, 4.5, 0.8, 0.5, 0.15, (0.85, 0.8, 0.65), verts=14, axis='X')
    cyl(W + 0.67, 4.5, 0.8, 0.34, 0.03, RED, verts=12, axis='X')
    cyl(W + 0.69, 4.5, 0.8, 0.14, 0.03, (0.85, 0.8, 0.65), verts=10, axis='X')
    beam((W + 0.5, 4.5, 0.0), (W + 0.55, 4.5, 0.5), 0.06, TIMBER)


def shrine():
    """The shrine, 3 by 3: a little round temple of pale stone on steps, columns holding up a domed tile roof, a
    glowing crystal on an altar inside, candles and offerings."""
    W, D = 3.0, 3.0
    MARBLE, MARBLE_D = (0.86, 0.84, 0.80), (0.74, 0.72, 0.68)
    CRYSTAL = (0.55, 0.75, 0.95)
    for k in range(3):
        cyl(W / 2, D / 2, 0.1 + k * 0.2, 1.48 - k * 0.12, 0.2, MARBLE_D if k % 2 else MARBLE, verts=16)
    for k in range(8):
        a = 2 * math.pi * (k + 0.5) / 8
        x, y = W / 2 + math.cos(a) * 1.05, D / 2 + math.sin(a) * 1.05
        cyl(x, y, 0.65, 0.16, 0.12, MARBLE_D, verts=8)
        cyl(x, y, 1.55, 0.12, 1.8, MARBLE, verts=8)
        cyl(x, y, 2.5, 0.17, 0.12, MARBLE_D, verts=8)
    cyl(W / 2, D / 2, 2.65, 1.3, 0.2, MARBLE, verts=16)
    for k in range(5):
        a0 = math.pi / 2 * k / 5
        a1 = math.pi / 2 * (k + 1) / 5
        cyl(W / 2, D / 2, 2.75 + math.sin(a0) * 1.0 + (math.sin(a1) - math.sin(a0)) * 0.5, 1.35 * math.cos(a0) + 0.02,
            (math.sin(a1) - math.sin(a0)) * 1.0 + 0.02, rng.choice((TILE, TILE_D)), verts=16, r2=1.35 * math.cos(a1) + 0.02)
    cyl(W / 2, D / 2, 3.85, 0.1, 0.3, GOLD, verts=8)
    blob(W / 2, D / 2, 4.05, 0.12, 0.12, 0.14, GOLD, lump=0.05)
    # The altar and its crystal glowing.
    box(W / 2 - 0.35, D / 2 - 0.35, 0.6, W / 2 + 0.35, D / 2 + 0.35, 1.25, MARBLE_D, 0.05)
    for k in range(5):
        a = 2 * math.pi * k / 5
        beam((W / 2, D / 2, 1.25), (W / 2 + math.cos(a) * 0.15, D / 2 + math.sin(a) * 0.15, 1.6 + (k % 2) * 0.15), 0.12, CRYSTAL)
    beam((W / 2, D / 2, 1.25), (W / 2, D / 2, 2.0), 0.16, CRYSTAL)
    for k in range(4):
        a = 2 * math.pi * (k + 0.25) / 4
        x, y = W / 2 + math.cos(a) * 0.55, D / 2 + math.sin(a) * 0.55
        cyl(x, y, 0.75, 0.04, 0.2, (0.95, 0.92, 0.82), verts=6)
        blob(x, y, 0.9, 0.03, 0.03, 0.05, EMBER, lump=0.0)
    for (x, y, c) in ((0.6, D + 0.25, RED), (W - 0.6, D + 0.3, YELLOW)):
        cyl(x, y, 0.1, 0.17, 0.2, (0.75, 0.6, 0.38), verts=8)
        blob(x, y, 0.25, 0.1, 0.1, 0.08, c, lump=0.3)


def sanctum():
    """The sanctum, 5 by 5: a stone temple with a columned front porch and pediment under red tiles, a round
    window of glowing glass, a small bell cupola, crystal shards set before it and braziers burning."""
    W, D = 5.0, 5.0
    MARBLE, MARBLE_D = (0.86, 0.84, 0.80), (0.74, 0.72, 0.68)
    CRYSTAL = (0.55, 0.75, 0.95)
    for k in range(3):
        box(0.0 + k * 0.1, 0.0 + k * 0.1, k * 0.18, W - k * 0.1, D + 0.6 - k * 0.15, k * 0.18 + 0.18, MARBLE_D if k % 2 else MARBLE, 0.03)
    box(0.5, 0.4, 0.54, W - 0.5, D - 1.2, 3.8, MARBLE, 0.06)
    for x in (0.5, W - 0.5):
        for y in (0.4, D - 1.2):
            box(x - 0.18, y - 0.18, 0.54, x + 0.18, y + 0.18, 3.8, MARBLE_D, 0.04)
    box(0.3, 0.2, 3.75, W - 0.3, D + 0.2, 4.0, MARBLE_D, 0.04)
    since = len(parts)
    gable_roof(0.2, D + 0.3, 0.2, W - 0.2, 3.85, 5.4, 0.2, TILE, TILE_D, (0.68, 0.40, 0.29), sag=0.0, over=0.3, rows=5,
               lumpy=False, kind='tile')
    swap_xy(since)
    for k in range(4):
        x = 0.8 + k * (W - 1.6) / 3
        cyl(x, D - 0.1, 0.62, 0.22, 0.16, MARBLE_D, verts=10)
        cyl(x, D - 0.1, 2.15, 0.16, 2.9, MARBLE, verts=10)
        cyl(x, D - 0.1, 3.68, 0.22, 0.16, MARBLE_D, verts=10)
    prism([(0.3, 4.0), (W - 0.3, 4.0), (W / 2, 5.25)], D + 0.18, D + 0.26, MARBLE, 0.03)
    cyl(W / 2, D + 0.27, 4.45, 0.35, 0.04, GLASS, verts=12, axis='Y')
    cyl(W / 2, D + 0.25, 4.45, 0.42, 0.04, MARBLE_D, verts=12, axis='Y')
    door(W / 2, D - 1.18, 1.0, 2.0)
    for x in (1.3, W - 1.3):
        arch_window(x, D - 1.18, 2.2, 0.45, 1.2, '+y')
    for y in (1.3, 2.6):
        box(W - 0.48, y - 0.22, 1.4, W - 0.44, y + 0.22, 2.8, GLASS)
        box(0.44, y - 0.22, 1.4, 0.48, y + 0.22, 2.8, GLASS)
    # A cupola with a bell over the back.
    for (x, y) in ((W / 2 - 0.4, 1.0), (W / 2 + 0.4, 1.0), (W / 2 - 0.4, 1.8), (W / 2 + 0.4, 1.8)):
        beam((x, y, 4.7), (x, y, 5.8), 0.08, MARBLE)
    cyl(W / 2, 1.4, 5.3, 0.2, 0.35, GOLD, verts=8, r2=0.1)
    for k in range(3):
        cyl(W / 2, 1.4, 5.9 + k * 0.25, 0.65 - k * 0.2, 0.3, TILE_D, verts=8, r2=max(0.05, 0.45 - k * 0.2))
    # Crystal shards and braziers before the steps.
    for x in (0.4, W - 0.4):
        cyl(x, D + 0.9, 0.4, 0.08, 0.8, IRON, verts=6)
        cyl(x, D + 0.9, 0.85, 0.25, 0.15, IRON, verts=8, r2=0.18)
        blob(x, D + 0.9, 0.98, 0.17, 0.17, 0.12, EMBER, lump=0.3)
    for (x, y) in ((1.4, D + 1.0), (W - 1.4, D + 1.0)):
        for k in range(3):
            a = 2 * math.pi * k / 3
            beam((x, y, 0.0), (x + math.cos(a) * 0.12, y + math.sin(a) * 0.12, 0.45 + k * 0.12), 0.1, CRYSTAL)


def foundry():
    """The foundry, 5 by 5: a stone hall under stone slabs, two tall chimney stacks, a great glowing furnace mouth
    with a crucible pouring, ingots stacked, coal heaps and a water trough."""
    W, D = 5.0, 5.0
    stone_wall(0.2, 0.2, W - 0.2, D - 0.2, 0.0, 3.8)
    box(0.05, 0.05, 3.75, W - 0.05, D - 0.05, 3.95, STONE_D, 0.05)
    for x, o in ((0.2, -1), (W - 0.2, 1)):
        prism_x([(0.2, 3.9), (D - 0.2, 3.9), (D / 2, 5.4)], x - 0.05, x + 0.05, STONE, 0.04)
    gable_roof(-0.25, W + 0.25, 0.2, D - 0.2, 3.75, 5.6, 0.24, STONE_D, (0.36, 0.35, 0.35), STONE, sag=0.0, over=0.45, rows=5,
               lumpy=False, kind='slate')
    chimney(W - 0.55, 0.55, 3.0, 7.2)
    chimney(0.8, 0.8, 3.0, 6.6)
    # The furnace mouth in the front, glowing, an arch of brick, a crucible pouring into a mould.
    cx = W / 2
    pts = [(cx - 0.6, 0.0), (cx + 0.6, 0.0), (cx + 0.6, 1.2)]
    for i in range(1, 6):
        a = math.pi * i / 6
        pts.append((cx + math.cos(a) * 0.6, 1.2 + math.sin(a) * 0.5))
    pts.append((cx - 0.6, 1.2))
    prism(pts, D - 0.25, D - 0.1, EMBER, 0.0)
    for i in range(9):
        a = math.pi * i / 8
        bx, bz = cx + math.cos(a) * 0.75, 1.2 + math.sin(a) * 0.65
        box(bx - 0.1, D - 0.2, bz - 0.1, bx + 0.1, D + 0.02, bz + 0.1, (0.62, 0.32, 0.24), 0.03)
    for x in (cx - 0.8, cx + 0.8):
        box(x - 0.1, D - 0.2, 0.0, x + 0.1, D + 0.02, 1.2, (0.62, 0.32, 0.24), 0.03)
    beam((cx - 1.0, D + 0.6, 0.0), (cx - 1.0, D + 0.6, 1.6), 0.08, IRON)
    beam((cx - 1.0, D + 0.6, 1.6), (cx - 0.3, D + 0.6, 1.6), 0.06, IRON)
    cyl(cx - 0.3, D + 0.6, 1.3, 0.2, 0.35, IRON, verts=8, r2=0.24)
    beam((cx - 0.15, D + 0.6, 1.25), (cx + 0.05, D + 0.6, 0.35), 0.06, EMBER)
    box(cx - 0.25, D + 0.4, 0.0, cx + 0.45, D + 0.8, 0.3, STONE_D, 0.03)
    box(cx - 0.15, D + 0.48, 0.3, cx + 0.35, D + 0.72, 0.32, EMBER)
    for x in (0.9, W - 0.9):
        window(x, D - 0.18, 2.4, 0.5, 0.6, '+y', shutters=None)
    # Ingots stacked, coal, a trough.
    for k in range(3):
        for j in range(4 - k):
            box(W + 0.15, 0.8 + j * 0.28 + k * 0.14, k * 0.12, W + 0.65, 0.8 + j * 0.28 + k * 0.14 + 0.24, k * 0.12 + 0.12, (0.5, 0.52, 0.56), 0.02)
    for k in range(8):
        blob(W + 0.4 + rng.uniform(-0.25, 0.25), 2.8 + rng.uniform(-0.4, 0.4), 0.1 + rng.uniform(0, 0.1), 0.18, 0.18, 0.12, (0.13, 0.12, 0.12), lump=0.3)
    box(-0.8, 1.0, 0.0, -0.2, 3.0, 0.5, TIMBER, 0.02)
    box(-0.72, 1.08, 0.42, -0.28, 2.92, 0.46, (0.3, 0.42, 0.5))


def crystal_lens():
    """The crystal lens, 3 by 3: a slender stone tower on a footing, a balcony of timber near the top, a great
    glowing crystal lens in a brass ring on top under a little conical roof on posts."""
    W, D = 3.0, 3.0
    BRASS = (0.78, 0.6, 0.3)
    CRYSTAL = (0.6, 0.82, 0.98)
    stones(0.0, 0.0, W, D, 0.5, courses=1)
    z = 0.4
    for k in range(9):
        cyl(W / 2, D / 2, z + 0.3, 1.1 - k * 0.02, 0.6, rng.choice((STONE, STONE_L, STONE_D)), verts=10)
        z += 0.58
    cyl(W / 2, D / 2, z, 1.45, 0.15, TIMBER_D, verts=12)
    for k in range(12):
        a = 2 * math.pi * k / 12
        beam((W / 2 + math.cos(a) * 1.38, D / 2 + math.sin(a) * 1.38, z), (W / 2 + math.cos(a) * 1.38, D / 2 + math.sin(a) * 1.38, z + 0.55), 0.04, TIMBER)
    cyl(W / 2, D / 2, z + 0.55, 1.42, 0.06, TIMBER, verts=12)
    for k in range(4):
        a = 2 * math.pi * (k + 0.5) / 4
        beam((W / 2 + math.cos(a) * 0.85, D / 2 + math.sin(a) * 0.85, z - 0.9), (W / 2 + math.cos(a) * 1.35, D / 2 + math.sin(a) * 1.35, z - 0.05), 0.08, TIMBER_D)
    door(W / 2, D / 2 + 1.07, 0.6, 1.3)
    for zz in (2.2, 3.6):
        window(W / 2, D / 2 + 1.08, zz, 0.3, 0.45, '+y', shutters=None)
    # The lens: a glowing disc in a brass ring on a yoke, under a roof on posts.
    lz = z + 1.1
    for x in (W / 2 - 0.55, W / 2 + 0.55):
        beam((x, D / 2, z), (x, D / 2, lz), 0.07, BRASS)
    cyl(W / 2, D / 2, lz, 0.55, 0.12, BRASS, verts=16, axis='X')
    cyl(W / 2, D / 2, lz, 0.45, 0.2, (0.6, 0.82, 0.98), verts=16, axis='X')
    for k in range(4):
        a = 2 * math.pi * (k + 0.5) / 4
        beam((W / 2 + math.cos(a) * 1.2, D / 2 + math.sin(a) * 1.2, z), (W / 2 + math.cos(a) * 1.2, D / 2 + math.sin(a) * 1.2, z + 1.85), 0.07, TIMBER_D)
    for k in range(4):
        r = 1.55 - k * 0.38
        cyl(W / 2, D / 2, z + 2.0 + k * 0.32, r, 0.35, rng.choice((SLATE, SLATE_D)), verts=12, r2=max(0.05, r - 0.4))
    blob(W / 2, D / 2, z + 3.25, 0.12, 0.12, 0.2, CRYSTAL, lump=0.05)


# --- faction buildings and great works -------------------------------------------------------------------------

HIDE, HIDE_D, HIDE_L = (0.62, 0.46, 0.32), (0.46, 0.33, 0.23), (0.72, 0.58, 0.42)
BONE = (0.88, 0.84, 0.72)
LACQUER, LACQUER_D = (0.62, 0.20, 0.16), (0.42, 0.14, 0.12)
DARKWOOD, DARKWOOD_D = (0.26, 0.20, 0.17), (0.18, 0.14, 0.12)
PAPER = (0.92, 0.88, 0.76)
RUNE = (1.0, 0.72, 0.3)
MUD, MUD_D, REED = (0.42, 0.34, 0.24), (0.32, 0.26, 0.18), (0.62, 0.60, 0.36)
MOSSY, BARK, BARK_D = (0.40, 0.55, 0.26), (0.42, 0.32, 0.22), (0.30, 0.23, 0.16)
GRASS, GRASS_D = (0.38, 0.58, 0.24), (0.28, 0.46, 0.18)


def hip_roof(cx, cy, w, d, z0, h, col, col_d, flare=0.35, rings=6, thick=0.12, power=1.5, peak=0.1):
    """A hipped roof over a w by d box centred at (cx, cy) from z0, rising h: rings of corners narrowing in a curve,
    the corners swept up at the eaves (flare), laid as bands of alternate shade like courses of tiles."""
    def ring(t, lift=0.0):
        k = (1 - t) ** power
        hw, hd = peak + (w / 2 - peak) * k, peak + (d / 2 - peak) * k
        z = z0 + h * t + lift
        up = flare * (1 - t) ** 3
        pts = []
        for (sx, sy) in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            pts.append((cx + sx * hw, cy + sy * hd, z + up))
        return pts
    for k in range(rings):
        t0, t1 = k / rings, (k + 1) / rings
        piece(ring(t0, -thick), ring(t1), col if k % 2 == 0 else col_d, 0.03)
    cyl(cx, cy, z0 + h + 0.05, peak + 0.06, 0.2, col_d, verts=4)


def tusk(x, y, z, length, dirx, diry, r=0.08):
    """A curved tusk or horn of bone from (x, y, z) out along (dirx, diry), curling up."""
    p = Vector((x, y, z))
    for k in range(4):
        t = (k + 1) / 4
        q = Vector((x + dirx * length * t, y + diry * length * t, z + length * 0.6 * t * t))
        beam(tuple(p), tuple(q), r * (1.1 - t * 0.6), BONE)
        p = q


def spikes(x0, y0, x1, y1, z, h, n, col=LOG):
    """A row of sharpened stakes from (x0, y0) to (x1, y1) standing on z."""
    for k in range(n):
        t = (k + 0.5) / n
        x, y = x0 + (x1 - x0) * t, y0 + (y1 - y0) * t
        hh = h * rng.uniform(0.85, 1.1)
        cyl(x, y, z + hh / 2, 0.11, hh, col, verts=6)
        cyl(x, y, z + hh + 0.12, 0.11, 0.24, LOG_END, verts=6, r2=0.01)


def hide_tent(cx, cy, r, h, z0=0.0, cols=(HIDE, HIDE_D, HIDE_L)):
    """A conical tent of stitched hides on poles poking out of its top."""
    for k in range(8):
        a0, a1 = 2 * math.pi * k / 8, 2 * math.pi * (k + 1) / 8
        lo = [(cx + math.cos(a0) * r, cy + math.sin(a0) * r, z0), (cx + math.cos(a1) * r, cy + math.sin(a1) * r, z0),
              (cx + math.cos(a1) * r * 0.97, cy + math.sin(a1) * r * 0.97, z0 + 0.06), (cx + math.cos(a0) * r * 0.97, cy + math.sin(a0) * r * 0.97, z0 + 0.06)]
        hi = [(cx + math.cos(a0) * 0.12, cy + math.sin(a0) * 0.12, z0 + h), (cx + math.cos(a1) * 0.12, cy + math.sin(a1) * 0.12, z0 + h),
              (cx + math.cos(a1) * 0.1, cy + math.sin(a1) * 0.1, z0 + h + 0.02), (cx + math.cos(a0) * 0.1, cy + math.sin(a0) * 0.1, z0 + h + 0.02)]
        piece(lo, hi, cols[k % 3], 0.03)
    for k in range(5):
        a = 2 * math.pi * k / 5 + 0.3
        beam((cx + math.cos(a) * 0.05, cy + math.sin(a) * 0.05, z0 + h - 0.3), (cx + math.cos(a) * 0.35, cy + math.sin(a) * 0.35, z0 + h + 0.6), 0.05, LOG_D)


def wolf_lodge():
    """The Orcs' wolf lodge, 4 by 4: a long low lodge of dark logs under shaggy hides, a ridge of tusks and a wolf
    skull over the door, a kennel of stakes beside it, bones and a chain on a post."""
    W, D = 4.0, 4.0
    stones(0.05, 0.05, W - 0.05, D - 0.05, 0.3, courses=1)
    for y in (0.35, D - 0.35):
        log_wall(0.35, W - 0.35, y, 0.25, 1.9, True, cols=(LOG_D, TIMBER, LOG_D))
    for x in (0.35, W - 0.35):
        log_wall(0.35, D - 0.35, x, 0.25, 1.9, False, cols=(LOG_D, TIMBER, LOG_D))
    box(0.4, 0.4, 0.25, W - 0.4, D - 0.4, 1.9, TIMBER_D)
    for x, o in ((0.35, -1), (W - 0.35, 1)):
        prism_x([(0.3, 1.9), (D - 0.3, 1.9), (D / 2, 3.3)], x - 0.05, x + 0.05, LOG_D, 0.04)
    gable_roof(-0.3, W + 0.3, 0.3, D - 0.3, 1.65, 3.55, 0.3, HIDE, HIDE_D, HIDE_L, sag=0.25, over=0.55, rows=4, kind='thatch')
    for i in range(7):
        x = 0.1 + i * (W - 0.2) / 6
        tusk(x, D / 2, 3.5, 0.45, 0, -0.6 if i % 2 else 0.6)
    # A wolf's skull and crossed bones over the door.
    door(W / 2, D - 0.25, 0.85, 1.4, col=TIMBER_D)
    blob(W / 2, D - 0.08, 1.75, 0.2, 0.14, 0.15, BONE, lump=0.1)
    prism([(W / 2 - 0.1, 1.7), (W / 2 + 0.1, 1.7), (W / 2, 1.5)], D - 0.04, D + 0.12, BONE, 0.0)
    for o in (-1, 1):
        beam((W / 2 + o * 0.15, D - 0.05, 1.85), (W / 2 + o * 0.3, D, 2.15), 0.05, BONE)
        beam((W / 2 - 0.45, D - 0.1, 1.6 + 0.1 * o), (W / 2 + 0.45, D - 0.1, 1.6 - 0.1 * o), 0.05, BONE)
    for x in (0.4, W - 0.4):
        banner(x, D - 0.12, 1.75, 0.35, 1.0)
    # A kennel of stakes, a post with a chain, bones on the ground.
    spikes(W + 0.15, 0.3, W + 0.15, D - 0.6, 0.0, 1.1, 8)
    spikes(W + 0.15, 0.3, W + 1.0, 0.3, 0.0, 1.0, 4)
    spikes(W + 0.15, D - 0.6, W + 1.0, D - 0.6, 0.0, 1.0, 4)
    beam((-0.6, D + 0.4, 0.0), (-0.6, D + 0.4, 1.3), 0.12, LOG_D)
    for k in range(5):
        cyl(-0.6 + 0.12 * k, D + 0.4 - 0.02 * k, 1.1 - k * 0.2, 0.06, 0.03, IRON, verts=6, axis='X')
    for k in range(6):
        a = rng.uniform(0, math.pi)
        x, y = rng.uniform(W + 0.3, W + 0.9), rng.uniform(0.6, 2.8)
        beam((x, y, 0.04), (x + math.cos(a) * 0.3, y + math.sin(a) * 0.3, 0.04), 0.05, BONE)


def boar_pen():
    """The boar pen, 4 by 4: a ring of sharpened stakes round a trodden yard, a hide-roofed shelter at the back,
    a trough, a heap of fodder and a gate of lashed poles."""
    W, D = 4.0, 4.0
    box(0.1, 0.1, -0.02, W - 0.1, D - 0.1, 0.06, (0.40, 0.32, 0.22), jitter=0.05)
    spikes(0.1, 0.1, W - 0.1, 0.1, 0.0, 1.4, 12)
    spikes(0.1, 0.1, 0.1, D - 0.1, 0.0, 1.4, 12)
    spikes(W - 0.1, 0.1, W - 0.1, D - 0.1, 0.0, 1.4, 12)
    spikes(0.1, D - 0.1, 1.3, D - 0.1, 0.0, 1.4, 4)
    spikes(2.7, D - 0.1, W - 0.1, D - 0.1, 0.0, 1.4, 4)
    for z in (0.4, 0.95):
        for (a, b2) in (((0.1, 0.1), (W - 0.1, 0.1)), ((0.1, 0.1), (0.1, D - 0.1)), ((W - 0.1, 0.1), (W - 0.1, D - 0.1))):
            beam((a[0], a[1], z), (b2[0], b2[1], z), 0.05, (0.62, 0.52, 0.34))
    # A gate of lashed poles, ajar.
    for k in range(5):
        beam((1.35 + k * 0.08, D + 0.05 + k * 0.22, 0.05), (1.35 + k * 0.08, D + 0.05 + k * 0.22, 1.2), 0.07, LOG)
    for z in (0.35, 0.95):
        beam((1.35, D + 0.05, z), (1.7, D + 0.95, z), 0.05, LOG_D)
    # A shelter at the back under hides on posts.
    for x in (0.5, W - 0.5):
        beam((x, 1.3, 0.0), (x, 1.3, 1.5), 0.12, TIMBER_D)
    prism([(0.2, 1.9), (W - 0.2, 1.9), (W - 0.2, 1.4), (0.2, 1.4)], 0.2, 0.25, HIDE_D, 0.02)
    prism([(0.25, 1.85), (W - 0.25, 1.85), (W - 0.25, 1.35), (0.25, 1.35)], 0.15, 1.5, HIDE, 0.03)
    for k in range(6):
        blob(0.4 + k * (W - 0.8) / 5, 1.45, 1.9, 0.32, 0.12, 0.1, rng.choice((HIDE, HIDE_D, HIDE_L)), lump=0.2)
    # A trough, fodder, a boar's skull on a stake.
    box(1.0, 2.4, 0.06, 2.4, 2.75, 0.4, LOG, 0.03)
    box(1.05, 2.45, 0.32, 2.35, 2.7, 0.36, (0.3, 0.42, 0.5))
    for k in range(6):
        blob(W - 0.8 + rng.uniform(-0.25, 0.25), 2.5 + rng.uniform(-0.3, 0.3), 0.15, 0.28, 0.28, 0.2, THATCH, lump=0.3)
    beam((W - 0.1, D - 0.1, 1.4), (W - 0.1, D - 0.1, 1.9), 0.06, LOG_D)
    blob(W - 0.1, D - 0.1, 2.0, 0.17, 0.2, 0.13, BONE, lump=0.1)
    for o in (-1, 1):
        tusk(W - 0.1 + o * 0.1, D + 0.05, 1.95, 0.25, o * 0.4, 0.5, r=0.04)


def crab_pots():
    """The Orcs' crab pots, 3 by 3: a little hide shelter on stilts over a drying frame, wicker pots stacked, nets,
    floats and a basket of claws."""
    W, D = 3.0, 3.0
    for x in (0.3, W - 0.3):
        for y in (0.3, D - 0.3):
            beam((x, y, 0.0), (x, y, 1.1), 0.12, LOG_D)
    box(0.15, 0.15, 1.0, W - 0.15, D - 0.15, 1.1, LOG, 0.02)
    hide_tent(W / 2, D / 2, 1.35, 1.8, z0=1.1)
    beam((W / 2, D + 0.4, 0.0), (W / 2, D - 0.15, 1.05), 0.06, LOG)
    for k in range(4):
        beam((W / 2 - 0.2, D + 0.3 - k * 0.15, 0.2 + k * 0.25), (W / 2 + 0.2, D + 0.3 - k * 0.15, 0.2 + k * 0.25), 0.04, LOG_D)
    WICKER = (0.66, 0.52, 0.32)
    for (x, y, z) in ((0.4, 0.6, 0.0), (0.9, 0.6, 0.0), (0.65, 0.6, 0.45), (2.3, 1.0, 0.0), (2.3, 1.6, 0.0)):
        cyl(x, y, z + 0.22, 0.22, 0.44, WICKER, verts=8, r2=0.16)
        cyl(x, y, z + 0.45, 0.1, 0.03, (0.2, 0.15, 0.1), verts=8)
    for y in (0.4, 2.2):
        beam((-0.4, y, 0.0), (-0.4, y, 1.2), 0.06, LOG)
    for k in range(4):
        beam((-0.4, 0.45, 1.1 - k * 0.22), (-0.4, 2.15, 1.1 - k * 0.22 - 0.1), 0.015, (0.62, 0.58, 0.48))
    for y in (0.8, 1.4, 1.9):
        blob(-0.4, y, 1.12, 0.07, 0.07, 0.07, RED, lump=0.1)
    cyl(1.6, D + 0.5, 0.15, 0.25, 0.3, WICKER, verts=8)
    for k in range(5):
        blob(1.5 + (k % 3) * 0.1, D + 0.45 + (k // 3) * 0.1, 0.35, 0.08, 0.06, 0.05, (0.85, 0.35, 0.22), lump=0.3)


def ooze_pool():
    """The oozes' pool in the swamp, 3 by 3 (a lair's totem): a bank of wet mud thrown up round a hollow, slimed boulders
    set round its lip, and what is left of those who went in: ribs, a skull, a helmet, a sword stood in the mud. The slime
    in it, heaving and running out between the stones, is the game's (OozeRenderer.Pools); its bed is green for far off."""
    MUD, MUD_D, MUD_W = (0.30, 0.22, 0.13), (0.21, 0.15, 0.09), (0.16, 0.13, 0.08)
    BED, SLIME, SLIME_D = (0.16, 0.42, 0.08), (0.34, 0.70, 0.16), (0.20, 0.50, 0.10)
    BONE_, RUST = (0.86, 0.82, 0.68), (0.42, 0.24, 0.14)
    c = 1.5
    sides = 16
    # The bank: rings of corners from its foot on the ground up over the lip and down into the hollow.
    rings = [(2.15, 0.0), (1.95, 0.22), (1.62, 0.62), (1.36, 0.86), (1.16, 0.84), (1.02, 0.6), (0.96, 0.4)]
    wob = [[(1 + rng.uniform(-0.06, 0.06), rng.uniform(-0.05, 0.05)) for _ in range(sides)] for _ in rings]
    for part, col in (((0, 1, 2), MUD), ((2, 3), MUD_D), ((3, 4, 5, 6), MUD_W)):
        bm = bmesh.new()
        made = []
        for r in part:
            rad, z = rings[r]
            made.append([bm.verts.new((c + math.cos(2 * math.pi * k / sides) * rad * wob[r][k][0],
                                       c + math.sin(2 * math.pi * k / sides) * rad * wob[r][k][0],
                                       z + (wob[r][k][1] if r else 0.0))) for k in range(sides)])
        for lo, hi in zip(made, made[1:]):
            for k in range(sides):
                n = (k + 1) % sides
                bm.faces.new((lo[k], lo[n], hi[n]))
                bm.faces.new((lo[k], hi[n], hi[k]))
        bank(bm, c, col)
    cyl(c, c, 0.4, 1.06, 0.08, BED, verts=sides)
    # Boulders round the lip, gaps left where the slime runs out (at the angles the game runs it: see Pools).
    for k, (a, r, s, h) in enumerate(((0.35, 1.36, 0.42, 0.5), (0.95, 1.42, 0.3, 0.34), (2.05, 1.38, 0.46, 0.58), (2.7, 1.44, 0.3, 0.32),
                                      (3.3, 1.36, 0.4, 0.46), (4.45, 1.4, 0.36, 0.42), (5.05, 1.36, 0.48, 0.62), (5.7, 1.46, 0.28, 0.3))):
        x, y = c + math.cos(a) * r, c + math.sin(a) * r
        blob(x, y, 0.72, s * 0.95, s * 0.8, h, STONE_D if k % 2 else STONE, lump=0.3)
        if k % 3 != 1:  # slime over its crown
            blob(x - math.cos(a) * 0.05, y - math.sin(a) * 0.05, 0.72 + h * 0.72, s * 0.72, s * 0.62, h * 0.34, SLIME if k % 2 else SLIME_D, lump=0.25)
    for (a, r, s) in ((0.7, 2.05, 0.16), (2.4, 2.1, 0.2), (3.8, 2.0, 0.14), (5.4, 2.12, 0.18)):
        blob(c + math.cos(a) * r, c + math.sin(a) * r, 0.08, s, s * 0.85, s * 0.8, STONE_D, lump=0.3)
    # Ribs standing out of the bank, bent over inward.
    for k in range(4):
        a = 1.36 + k * 0.17
        for q in range(4):
            def at(t):
                r, z = 1.95 - 0.95 * t * t, 0.15 + (0.95 - 0.08 * abs(k - 1.5)) * math.sin(t * 1.9)
                return (c + math.cos(a) * r, c + math.sin(a) * r, z)
            beam(at(q / 4), at((q + 1) / 4), 0.085 - 0.013 * q, BONE_)
    # A skull on the bank with its sockets to the south, and a helmet rolled beside it.
    sx, sy = c + math.cos(4.75) * 1.86, c + math.sin(4.75) * 1.86
    blob(sx, sy, 0.62, 0.2, 0.22, 0.19, BONE_, lump=0.05)
    box(sx - 0.1, sy - 0.22, 0.4, sx + 0.1, sy - 0.02, 0.53, BONE_, 0.02)
    for d in (-0.08, 0.08):
        blob(sx + d, sy - 0.19, 0.62, 0.05, 0.05, 0.055, (0.08, 0.06, 0.05), lump=0.0)
    hx, hy = c + math.cos(0.66) * 2.0, c + math.sin(0.66) * 2.0
    blob(hx, hy, 0.3, 0.2, 0.2, 0.21, RUST, lump=0.06)
    cyl(hx, hy, 0.22, 0.25, 0.05, IRON, verts=8)
    # A sword stood in the mud.
    bx, by = c + math.cos(3.0) * 1.9, c + math.sin(3.0) * 1.9
    beam((bx, by, 0.1), (bx - 0.12, by + 0.05, 1.0), 0.07, (0.45, 0.42, 0.38), h=0.03)
    beam((bx - 0.27, by + 0.05, 0.98), (bx + 0.05, by + 0.05, 1.06), 0.06, RUST)
    beam((bx - 0.12, by + 0.05, 1.0), (bx - 0.16, by + 0.07, 1.26), 0.055, TIMBER_D)


def bank(bm, c, col):
    """An open sheet of earth round a middle c, c: its faces turned up and out (nothing closes it, so they are not told by its inside)."""
    me = bpy.data.meshes.new('p')
    bm.normal_update()
    for f in bm.faces:
        if f.normal.z < 0: f.normal_flip()
    bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new('p', me)
    bpy.context.scene.collection.objects.link(o)
    return add(o, col, 0.12)


def plinth(W, D, h=0.6, col=STONE, col_l=STONE_L, steps=3):
    """A great work's stepped stone plinth over its whole footprint."""
    for k in range(steps):
        box(0.0 + k * 0.25, 0.0 + k * 0.25, k * h / steps, W - k * 0.25, D - k * 0.25, (k + 1) * h / steps,
            col if k % 2 == 0 else col_l, 0.04)


def hall_of_legends():
    """The Settlers' Hall of Legends, 7 by 7: a pale stone hall of columns on a stepped plinth under a gilded
    dome, statues of heroes before it, laurel banners, braziers burning."""
    W, D = 7.0, 7.0
    MARBLE, MARBLE_D = (0.88, 0.86, 0.82), (0.75, 0.73, 0.69)
    plinth(W, D, 0.75, MARBLE_D, MARBLE)
    box(1.1, 1.1, 0.75, W - 1.1, D - 1.1, 4.3, MARBLE, 0.06)
    for side in range(4):
        for k in range(6):
            t = 0.9 + k * (W - 1.8) / 5
            x, y = [(t, 0.95), (t, D - 0.95), (0.95, t), (W - 0.95, t)][side]
            cyl(x, y, 0.85, 0.24, 0.18, MARBLE_D, verts=10)
            cyl(x, y, 2.6, 0.18, 3.5, MARBLE, verts=10)
            cyl(x, y, 4.35, 0.24, 0.18, MARBLE_D, verts=10)
    box(0.7, 0.7, 4.4, W - 0.7, D - 0.7, 4.8, MARBLE_D, 0.05)
    box(0.8, 0.8, 4.8, W - 0.8, D - 0.8, 4.95, GOLD, 0.03)
    # The dome: rings of gilded tiles narrowing in a curve, a lantern on top.
    cyl(W / 2, D / 2, 5.25, 2.2, 0.6, MARBLE, verts=16)
    for k in range(6):
        a0, a1 = math.pi / 2 * k / 6, math.pi / 2 * (k + 1) / 6
        cyl(W / 2, D / 2, 5.55 + (math.sin(a0) + math.sin(a1)) / 2 * 2.0, 2.15 * math.cos(a0), (math.sin(a1) - math.sin(a0)) * 2.0 + 0.02,
            GOLD if k % 2 == 0 else (0.85, 0.62, 0.18), verts=16, r2=2.15 * math.cos(a1) + 0.05)
    for k in range(6):
        a = 2 * math.pi * k / 6
        beam((W / 2 + math.cos(a) * 0.3, D / 2 + math.sin(a) * 0.3, 7.5), (W / 2 + math.cos(a) * 0.3, D / 2 + math.sin(a) * 0.3, 8.1), 0.06, MARBLE)
    cyl(W / 2, D / 2, 8.25, 0.42, 0.3, GOLD, verts=8, r2=0.05)
    flag(W / 2, D / 2, 8.4, 1.2)
    door(W / 2, D - 1.08, 1.3, 2.4, col=(0.55, 0.38, 0.2))
    for x in (2.2, W - 2.2):
        banner(x, D - 1.08, 4.1, 0.75, 2.4)
    # Statues of heroes on pedestals before the steps, braziers.
    for x in (1.3, W - 1.3):
        box(x - 0.35, D + 0.3, 0.0, x + 0.35, D + 1.0, 0.8, MARBLE_D, 0.04)
        blob(x, D + 0.65, 1.3, 0.22, 0.18, 0.42, STONE_L, lump=0.1)
        blob(x, D + 0.65, 1.95, 0.14, 0.14, 0.16, STONE_L, lump=0.1)
        beam((x + 0.22, D + 0.65, 1.2), (x + 0.3, D + 0.7, 2.4), 0.05, STONE_L)
        beam((x - 0.2, D + 0.65, 1.55), (x - 0.4, D + 0.75, 1.1), 0.08, STONE_L)
    for x in (2.6, W - 2.6):
        cyl(x, D + 0.7, 0.45, 0.07, 0.9, IRON, verts=6)
        cyl(x, D + 0.7, 0.95, 0.28, 0.15, IRON, verts=8, r2=0.2)
        blob(x, D + 0.7, 1.1, 0.2, 0.2, 0.14, EMBER, lump=0.3)


def beast_throne():
    """The Orcs' beast throne, 7 by 7: a great hide-roofed longhouse of rough logs on a ring of stakes, a throne of
    tusks and skulls before it on a mound of stones, totems and fire pits."""
    W, D = 7.0, 7.0
    plinth(W, D, 0.45, STONE_D, STONE, 2)
    for y in (1.0, D - 1.6):
        log_wall(1.0, W - 1.0, y, 0.45, 3.4, True, cols=(LOG_D, TIMBER, LOG_D))
    for x in (1.0, W - 1.0):
        log_wall(1.0, D - 1.6, x, 0.45, 3.4, False, cols=(LOG_D, TIMBER, LOG_D))
    box(1.05, 1.05, 0.45, W - 1.05, D - 1.65, 3.4, TIMBER_D)
    for x, o in ((1.0, -1), (W - 1.0, 1)):
        prism_x([(0.9, 3.4), (D - 1.5, 3.4), ((D - 0.6) / 2, 5.8)], x - 0.06, x + 0.06, LOG_D, 0.04)
    gable_roof(0.6, W - 0.6, 0.9, D - 1.5, 3.1, 6.1, 0.34, HIDE, HIDE_D, HIDE_L, sag=0.35, over=0.6, rows=5, kind='thatch')
    for i in range(9):
        x = 0.7 + i * (W - 1.4) / 8
        tusk(x, (D - 0.6) / 2, 6.05, 0.6, 0, -0.6 if i % 2 else 0.6, r=0.1)
    for x in (0.7, W - 0.7):
        tusk(x, (D - 0.6) / 2, 5.6, 0.9, -0.5 if x < 3 else 0.5, 0, r=0.13)
    door(W / 2, D - 1.55, 1.2, 2.2, col=TIMBER_D)
    for x in (2.0, W - 2.0):
        banner(x, D - 1.5, 3.2, 0.7, 1.9)
    # The throne before it on a heap of stones.
    tx, ty = W / 2, D - 0.55
    for k in range(9):
        blob(tx + rng.uniform(-1.0, 1.0), ty + rng.uniform(-0.3, 0.35), 0.5, 0.35, 0.3, 0.3, rng.choice((STONE, STONE_D)), lump=0.3)
    box(tx - 0.55, ty - 0.35, 0.6, tx + 0.55, ty + 0.3, 1.0, LOG_D, 0.04)
    box(tx - 0.55, ty - 0.45, 1.0, tx + 0.55, ty - 0.2, 2.4, LOG_D, 0.04)
    for o in (-1, 1):
        tusk(tx + o * 0.5, ty - 0.3, 1.0, 1.0, o * 0.25, 0.1, r=0.11)
    blob(tx, ty - 0.3, 2.6, 0.28, 0.22, 0.22, BONE, lump=0.1)
    for o in (-1, 1):
        tusk(tx + o * 0.2, ty - 0.3, 2.7, 0.4, o * 0.5, 0.0, r=0.06)
    # Totems and fire pits along the front, stakes round the back.
    for x in (0.5, W - 0.5):
        cyl(x, D - 0.4, 1.3, 0.2, 2.6, LOG, verts=7)
        for k, c in enumerate((RED, BONE, (0.2, 0.5, 0.45))):
            cyl(x, D - 0.4, 0.8 + k * 0.6, 0.24, 0.25, c, verts=7)
        blob(x, D - 0.4, 2.75, 0.2, 0.17, 0.17, BONE, lump=0.1)
        for o in (-1, 1):
            tusk(x + o * 0.12, D - 0.4, 2.8, 0.3, o * 0.5, 0, r=0.05)
    for x in (1.5, W - 1.5):
        for k in range(7):
            a = 2 * math.pi * k / 7
            blob(x + math.cos(a) * 0.38, D - 0.35 + math.sin(a) * 0.3, 0.12, 0.12, 0.12, 0.1, STONE_D, lump=0.2)
        blob(x, D - 0.35, 0.18, 0.22, 0.2, 0.16, EMBER, lump=0.3)
    spikes(0.2, 0.25, W - 0.2, 0.25, 0.3, 1.5, 16)


def mountain_hall():
    """The Dwarves' mountain hall, 7 by 7: a massive squat hall of dressed stone blocks with a carved gate of bronze
    doors set deep under a heavy lintel, glowing runes along it, buttresses, braziers and a stone roof of slabs."""
    W, D = 7.0, 7.0
    GRANITE, GRANITE_D, GRANITE_L = (0.50, 0.49, 0.50), (0.38, 0.37, 0.39), (0.62, 0.61, 0.60)
    BRONZE = (0.66, 0.46, 0.24)
    plinth(W, D, 0.6, GRANITE_D, GRANITE, 2)
    # The hall in courses of big dressed blocks.
    for k in range(7):
        z = 0.6 + k * 0.6
        off = 0.0 if k % 2 == 0 else 0.6
        for side in range(4):
            n = 6
            for j in range(n):
                t0 = 0.6 + off * 0.5 + j * (W - 1.2) / n
                t1 = t0 + (W - 1.2) / n - 0.04
                t1 = min(t1, W - 0.6)
                c = rng.choice((GRANITE, GRANITE_L, GRANITE_D))
                if side == 0: box(t0, 0.6, z, t1, 0.85, z + 0.58, c, 0.06)
                elif side == 1: box(t0, D - 0.85, z, t1, D - 0.6, z + 0.58, c, 0.06)
                elif side == 2: box(0.6, t0, z, 0.85, t1, z + 0.58, c, 0.06)
                else: box(W - 0.85, t0, z, W - 0.6, t1, z + 0.58, c, 0.06)
    box(0.8, 0.8, 0.6, W - 0.8, D - 0.8, 4.8, GRANITE_D)
    # Buttresses at the corners and along the sides.
    for (x, y) in ((0.6, 0.6), (W - 0.6, 0.6), (0.6, D - 0.6), (W - 0.6, D - 0.6), (W / 2, 0.45), (0.45, D / 2), (W - 0.45, D / 2)):
        box(x - 0.4, y - 0.4, 0.6, x + 0.4, y + 0.4, 5.2, GRANITE_L, 0.08)
        prism([(x - 0.45, 5.2), (x + 0.45, 5.2), (x, 5.7)], y - 0.45, y + 0.45, GRANITE, 0.03)
    # A low stepped roof of stone slabs, a rune-carved crown.
    for k in range(4):
        box(0.5 + k * 0.55, 0.5 + k * 0.55, 4.8 + k * 0.38, W - 0.5 - k * 0.55, D - 0.5 - k * 0.55, 5.2 + k * 0.38, GRANITE if k % 2 == 0 else GRANITE_L, 0.06)
    box(W / 2 - 0.6, D / 2 - 0.6, 6.3, W / 2 + 0.6, D / 2 + 0.6, 7.0, GRANITE_L, 0.06)
    for (dx, dy) in ((0, -0.62), (0, 0.62), (-0.62, 0), (0.62, 0)):
        box(W / 2 + dx - (0.2 if dy else 0.03), D / 2 + dy - (0.03 if dy else 0.2), 6.5, W / 2 + dx + (0.2 if dy else 0.03), D / 2 + dy + (0.03 if dy else 0.2), 6.8, RUNE)
    # The gate: deep-set bronze doors under a great lintel, runes glowing along it, guardian statues.
    gx = W / 2
    box(gx - 1.3, D - 0.6, 0.6, gx + 1.3, D + 0.3, 3.9, GRANITE_L, 0.08)
    box(gx - 0.85, D + 0.25, 0.6, gx + 0.85, D + 0.32, 3.0, (0.08, 0.07, 0.06))
    for o in (-1, 1):
        box(gx + o * 0.02, D + 0.28, 0.62, gx + o * 0.8, D + 0.38, 2.9, BRONZE, 0.03)
        for zz in (1.1, 1.8, 2.5):
            cyl(gx + o * 0.4, D + 0.4, zz, 0.12, 0.05, (0.8, 0.6, 0.3), verts=8, axis='Y')
    box(gx - 1.5, D - 0.6, 3.9, gx + 1.5, D + 0.45, 4.5, GRANITE, 0.06)
    for k in range(7):
        x = gx - 1.2 + k * 0.4
        box(x - 0.1, D + 0.45, 4.05, x + 0.1, D + 0.5, 4.35, RUNE)
    for x in (gx - 1.9, gx + 1.9):
        box(x - 0.35, D - 0.3, 0.6, x + 0.35, D + 0.4, 1.0, GRANITE_D, 0.04)
        blob(x, D + 0.05, 1.6, 0.32, 0.28, 0.55, GRANITE_L, lump=0.1)
        blob(x, D + 0.05, 2.3, 0.2, 0.2, 0.2, GRANITE_L, lump=0.1)
        blob(x, D + 0.2, 2.05, 0.18, 0.12, 0.28, GRANITE, lump=0.1)
        box(x - 0.08, D + 0.3, 0.9, x + 0.08, D + 0.42, 2.6, BRONZE, 0.02)
        cyl(x, D + 0.36, 2.75, 0.18, 0.1, BRONZE, verts=6, axis='Y')
    for x in (0.4, W - 0.4):
        cyl(x, D + 0.35, 0.3, 0.32, 0.6, GRANITE_D, verts=8, r2=0.4)
        blob(x, D + 0.35, 0.7, 0.28, 0.28, 0.18, EMBER, lump=0.3)
    chimney(W - 0.55, 0.55, 4.0, 8.4)  # where the smoke rises (Ambience)
    # Rune bands round the walls.
    for x in (1.6, 2.4, 4.6, 5.4):
        box(x - 0.08, D - 0.58, 3.3, x + 0.08, D - 0.54, 3.6, RUNE)
        box(x - 0.08, 0.54, 3.3, x + 0.08, 0.58, 3.6, RUNE)


def moonless_shrine():
    """Clan Kage's moonless shrine, 7 by 7: a dark wooden pagoda of three tiers with swept-up eaves on a stone
    plinth, red lacquer posts, paper screens lit from within, a torii gate before it and stone lanterns."""
    W, D = 7.0, 7.0
    plinth(W, D, 0.6, STONE_D, STONE, 2)
    cx, cy = W / 2, D / 2
    tiers = [(4.6, 0.6, 2.2), (3.4, 3.2, 1.6), (2.3, 5.2, 1.3)]
    for i, (w, z, h) in enumerate(tiers):
        box(cx - w / 2, cy - w / 2, z, cx + w / 2, cy + w / 2, z + h, DARKWOOD, 0.03)
        for (sx, sy) in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            cyl(cx + sx * w / 2, cy + sy * w / 2, z + h / 2, 0.14, h, LACQUER, verts=8)
        n = 3 if i == 0 else 2
        for side in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            for k in range(n):
                t = -w / 2 + (k + 0.5) * w / n
                if side[1]:
                    x, y = cx + t, cy + side[1] * (w / 2 + 0.02)
                    box(x - w / n / 2 + 0.12, y - 0.02, z + 0.25, x + w / n / 2 - 0.12, y + 0.02, z + h - 0.2, GLASS)
                    for j in range(3):
                        beam((x - w / n / 2 + 0.12 + (j + 1) * (w / n - 0.24) / 4, y + side[1] * 0.03, z + 0.25), (x - w / n / 2 + 0.12 + (j + 1) * (w / n - 0.24) / 4, y + side[1] * 0.03, z + h - 0.2), 0.03, DARKWOOD_D)
                else:
                    x, y = cx + side[0] * (w / 2 + 0.02), cy + t
                    box(x - 0.02, y - w / n / 2 + 0.12, z + 0.25, x + 0.02, y + w / n / 2 - 0.12, z + h - 0.2, GLASS)
        roof_w = w + 1.4
        hip_roof(cx, cy, roof_w, roof_w, z + h - 0.05, 0.9 if i < 2 else 1.8, SLATE_D, (0.17, 0.19, 0.25), flare=0.4, rings=5,
                 power=1.3 if i < 2 else 1.7, peak=w / 2 - 0.3 if i < 2 else 0.1)
    cyl(cx, cy, 8.6, 0.06, 1.4, GOLD, verts=6)
    for k in range(5):
        cyl(cx, cy, 8.1 + k * 0.22, 0.16, 0.06, GOLD, verts=8)
    door(cx, cy + 2.32, 1.1, 1.8, col=LACQUER_D)
    # A torii gate before it, stone lanterns.
    gy = D - 0.25
    for x in (cx - 1.4, cx + 1.4):
        cyl(x, gy, 1.6, 0.13, 3.2, LACQUER, verts=8)
        cyl(x, gy, 0.15, 0.18, 0.3, DARKWOOD_D, verts=8)
    beam((cx - 1.9, gy, 2.75), (cx + 1.9, gy, 2.75), 0.14, LACQUER)
    prism([(cx - 2.1, 3.1), (cx + 2.1, 3.1), (cx + 2.2, 3.35), (cx, 3.22), (cx - 2.2, 3.35)], gy - 0.12, gy + 0.12, DARKWOOD_D, 0.0)
    box(cx - 0.12, gy - 0.05, 2.8, cx + 0.12, gy + 0.05, 3.15, LACQUER_D)
    for x in (0.7, W - 0.7):
        cyl(x, D - 0.6, 0.5, 0.12, 0.4, STONE_L, verts=6)
        box(x - 0.25, D - 0.85, 0.7, x + 0.25, D - 0.35, 1.15, STONE_L, 0.03)
        box(x - 0.15, D - 0.62, 0.78, x + 0.15, D - 0.33, 1.05, GLASS)
        hip_roof(x, D - 0.6, 0.75, 0.75, 1.15, 0.3, STONE, STONE_D, flare=0.08, rings=2, peak=0.05)


def eldertree():
    """The Elves' eldertree, 7 by 7: a vast twisting tree whose roots arch over a hall door, a canopy of leaves in
    great clumps, lamps of glowing glass hanging in its boughs, a living-wood stair winding round the trunk."""
    W, D = 7.0, 7.0
    cx, cy = W / 2, D / 2
    for k in range(9):
        a = 2 * math.pi * k / 9
        x0, y0 = cx + math.cos(a) * 3.1, cy + math.sin(a) * 3.1
        beam((x0, y0, 0.0), (cx + math.cos(a) * 1.4, cy + math.sin(a) * 1.4, 1.4), 0.38, rng.choice((BARK, BARK_D)))
        blob(x0, y0, 0.1, 0.35, 0.35, 0.2, BARK_D, lump=0.2)
    z = 0.0
    for k in range(12):
        r = 1.55 - k * 0.06
        tw = 0.1 * math.sin(k * 0.8)
        cyl(cx + tw, cy - tw, z + 0.35, r, 0.72, rng.choice((BARK, BARK_D, BARK)), verts=9, r2=r - 0.05)
        z += 0.7
    # Boughs and the canopy.
    for k in range(7):
        a = 2 * math.pi * k / 7 + 0.3
        zb = 5.0 + (k % 3) * 1.1
        x1, y1 = cx + math.cos(a) * 3.0, cy + math.sin(a) * 3.0
        beam((cx, cy, zb), (x1, y1, zb + 1.3), 0.32, BARK)
        blob(x1, y1, zb + 1.9, 1.5, 1.5, 1.0, rng.choice((LEAF, LEAF_D, (0.42, 0.62, 0.30))), lump=0.25)
        if k % 2 == 0:
            beam((x1 * 0.6 + cx * 0.4, y1 * 0.6 + cy * 0.4, zb + 0.8), (x1 * 0.6 + cx * 0.4, y1 * 0.6 + cy * 0.4, zb - 0.1), 0.02, (0.75, 0.65, 0.45))
            box(x1 * 0.6 + cx * 0.4 - 0.14, y1 * 0.6 + cy * 0.4 - 0.14, zb - 0.5, x1 * 0.6 + cx * 0.4 + 0.14, y1 * 0.6 + cy * 0.4 + 0.14, zb - 0.1, GLASS)
    for (dx, dy, dz, r) in ((0, 0, 10.0, 2.4), (1.2, 0.8, 9.0, 1.8), (-1.3, -0.6, 9.2, 1.9), (0.4, -1.4, 8.8, 1.7), (-0.6, 1.4, 8.9, 1.7)):
        blob(cx + dx, cy + dy, dz, r, r, r * 0.65, rng.choice((LEAF, LEAF_D, (0.42, 0.62, 0.30))), lump=0.25)
    # A hall door arched in the roots on the front, a lit window, a winding stair of living wood.
    door(cx, cy + 1.5, 1.0, 1.9, col=(0.48, 0.36, 0.2))
    beam((cx - 0.7, cy + 1.6, 0.0), (cx, cy + 1.75, 2.3), 0.22, BARK_D)
    beam((cx + 0.7, cy + 1.6, 0.0), (cx, cy + 1.75, 2.3), 0.22, BARK_D)
    for zz, a in ((3.4, 0.4), (5.6, 2.6)):
        box(cx + math.cos(a) * 1.45 - 0.2, cy + math.sin(a) * 1.45 - 0.2, zz, cx + math.cos(a) * 1.45 + 0.2, cy + math.sin(a) * 1.45 + 0.2, zz + 0.5, GLASS)
    for k in range(15):
        a0, a1 = k * 0.5 - 1.2, (k + 1) * 0.5 - 1.2
        z0, z1 = 0.4 + k * 0.32, 0.4 + (k + 1) * 0.32
        beam((cx + math.cos(a0) * 1.72, cy + math.sin(a0) * 1.72, z0), (cx + math.cos(a1) * 1.72, cy + math.sin(a1) * 1.72, z1), 0.22, (0.52, 0.42, 0.26))
    for k in range(6):
        blob(rng.uniform(0.3, W - 0.3), rng.uniform(0.3, D - 0.3), 0.1, 0.28, 0.28, 0.2, rng.choice((LEAF, LEAF_D, (0.9, 0.85, 0.5))), lump=0.3)


def spawning_mound():
    """The Reptilians' spawning mound, 7 by 7: a great heaped mound of mud and rotting reeds, warm pools round its
    foot, clutches of speckled eggs in hollows, a bone-framed mouth, reeds and standing stones."""
    W, D = 7.0, 7.0
    cx, cy = W / 2, D / 2
    for k in range(6):
        r = 3.3 - k * 0.5
        cyl(cx, cy, 0.35 + k * 0.7, r, 0.75, rng.choice((MUD, MUD_D)), verts=14, r2=r - 0.45)
    blob(cx, cy, 4.3, 0.8, 0.8, 0.55, MUD_D, lump=0.25)
    for k in range(28):
        a = rng.uniform(0, 2 * math.pi)
        rr = rng.uniform(0.6, 3.0)
        z = 0.3 + (3.3 - rr) * 1.25
        x, y = cx + math.cos(a) * rr, cy + math.sin(a) * rr
        beam((x, y, z - 0.2), (x + rng.uniform(-0.2, 0.2), y + rng.uniform(-0.2, 0.2), z + 0.5), 0.05, rng.choice((REED, THATCH_D)))
    # The mouth: a dark opening framed in great curved ribs.
    pts = [(cx - 0.75, 0.0), (cx + 0.75, 0.0)] + [(cx + math.cos(math.pi * i / 8) * 0.75, math.sin(math.pi * i / 8) * 1.3) for i in range(1, 8)]
    prism(pts, cy + 2.62, cy + 2.72, (0.07, 0.06, 0.05), 0.0)
    for o in (-1, 1):
        for k in range(3):
            tusk(cx + o * (0.75 + k * 0.25), cy + 3.0 - k * 0.3, 0.0, 1.5 - k * 0.2, -o * 0.4, 0.15, r=0.12)
    # Warm pools and clutches of eggs.
    for (x, y, r) in ((0.9, 0.9, 0.7), (W - 0.9, 1.1, 0.75), (W - 0.8, D - 0.9, 0.6)):
        cyl(x, y, 0.04, r + 0.15, 0.1, MUD_D, verts=10)
        cyl(x, y, 0.08, r, 0.04, (0.32, 0.44, 0.34), verts=10)
    for (x, y, z) in ((1.6, 4.9, 0.9), (5.2, 4.6, 1.2), (2.2, 1.8, 1.6), (4.6, 2.0, 2.0)):
        for k in range(5):
            a = 2 * math.pi * k / 5
            blob(x + math.cos(a) * 0.18, y + math.sin(a) * 0.18, z + 0.12, 0.13, 0.13, 0.17, rng.choice(((0.86, 0.84, 0.62), (0.78, 0.82, 0.58))), lump=0.05)
    for (x, y) in ((0.4, D - 0.5), (W - 0.3, D / 2)):
        box(x - 0.18, y - 0.14, 0.0, x + 0.18, y + 0.14, 1.6, STONE_D, 0.06, wonk=0.08)
        box(x - 0.2, y - 0.16, 0.9, x + 0.2, y + 0.16, 1.0, (0.3, 0.5, 0.42))
    for k in range(14):
        a = rng.uniform(0, 2 * math.pi)
        x, y = cx + math.cos(a) * 3.35, cy + math.sin(a) * 3.35
        if 0.2 < x < W - 0.2 and 0.2 < y < D - 0.2:
            beam((x, y, 0.0), (x, y, rng.uniform(0.7, 1.4)), 0.04, REED)


def hollow_hill():
    """The Fey's hollow hill, 7 by 7: a round grassy hill with a round green door and glowing round windows in its
    side, giant toadstools and flowers about it, a ring of standing stones and a little tree on top."""
    W, D = 7.0, 7.0
    cx, cy = W / 2, D / 2
    for k in range(7):
        a0, a1 = math.pi / 2 * k / 7, math.pi / 2 * (k + 1) / 7
        cyl(cx, cy, (math.sin(a0) + math.sin(a1)) / 2 * 4.0, 3.3 * math.cos(a0), (math.sin(a1) - math.sin(a0)) * 4.0 + 0.04,
            GRASS if k % 2 == 0 else GRASS_D, verts=16, r2=3.3 * math.cos(a1) + 0.1)
    # The round door in a stone surround, round windows lit.
    dy = cy + 2.75
    cyl(cx, dy + 0.15, 1.0, 0.95, 0.3, STONE_L, verts=14, axis='Y')
    cyl(cx, dy + 0.3, 1.0, 0.75, 0.1, (0.3, 0.52, 0.32), verts=14, axis='Y')
    cyl(cx, dy + 0.38, 1.0, 0.1, 0.06, GOLD, verts=8, axis='Y')
    box(cx - 0.95, dy, -0.05, cx + 0.95, dy + 0.6, 0.12, STONE_L, 0.03)
    for (a, z) in ((0.35, 1.5), (-0.35, 1.5), (0.9, 2.4)):
        x, y = cx + math.sin(a) * 2.8, cy + math.cos(a) * 2.8
        cyl(x, y, z, 0.38, 0.22, TIMBER, verts=10, axis='Y')
        cyl(x, y + 0.08, z, 0.3, 0.12, GLASS, verts=10, axis='Y')
    # A little tree on top, a chimney pot.
    beam((cx + 0.5, cy - 0.3, 3.8), (cx + 0.6, cy - 0.3, 5.0), 0.14, BARK)
    blob(cx + 0.6, cy - 0.3, 5.4, 0.8, 0.8, 0.6, (0.85, 0.62, 0.78), lump=0.3)
    cyl(cx - 0.8, cy + 0.6, 4.0, 0.18, 0.6, (0.66, 0.38, 0.27), verts=8)
    # Toadstools and flowers about it.
    for (x, y, h, r) in ((0.6, D - 0.6, 1.4, 0.6), (W - 0.6, D - 0.8, 1.0, 0.45), (0.5, 1.0, 0.8, 0.35), (W - 0.5, 0.7, 1.2, 0.5)):
        cyl(x, y, h / 2, 0.12, h, (0.92, 0.9, 0.82), verts=8)
        cyl(x, y, h + 0.12, r, 0.3, RED, verts=12, r2=0.1)
        for k in range(4):
            a = 2 * math.pi * k / 4 + 0.4
            blob(x + math.cos(a) * r * 0.55, y + math.sin(a) * r * 0.55, h + 0.2, 0.06, 0.06, 0.04, (0.95, 0.95, 0.9), lump=0.0)
    for k in range(20):
        a = rng.uniform(0, 2 * math.pi)
        rr = rng.uniform(2.6, 3.3)
        x, y = cx + math.cos(a) * rr, cy + math.sin(a) * rr
        blob(x, y, 0.2, 0.08, 0.08, 0.07, rng.choice((YELLOW, (0.85, 0.62, 0.9), (0.95, 0.95, 0.9), RED)), lump=0.2)
    for k in range(6):
        a = 2 * math.pi * k / 6 + 0.25
        x, y = cx + math.cos(a) * 3.2, cy + math.sin(a) * 3.2
        if 0.25 < x < W - 0.25 and 0.25 < y < D - 0.25:
            box(x - 0.16, y - 0.12, 0.0, x + 0.16, y + 0.12, 1.1, STONE_L, 0.06, wonk=0.06)


# --- each faction's own house, town hall, barracks and storehouse -------------------------------------------------

SIZES = {'house': (4.0, 4.0), 'town_hall': (7.0, 7.0), 'barracks': (6.0, 5.0), 'storehouse': (5.0, 5.0)}


def totem(x, y, h, cols=(RED, BONE, (0.2, 0.5, 0.45))):
    cyl(x, y, h / 2, 0.16, h, LOG, verts=7)
    for k, c in enumerate(cols):
        cyl(x, y, h * (0.35 + k * 0.2), 0.2, h * 0.1, c, verts=7)
    blob(x, y, h + 0.12, 0.17, 0.15, 0.14, BONE, lump=0.1)
    for o in (-1, 1):
        tusk(x + o * 0.1, y, h + 0.15, 0.25, o * 0.5, 0, r=0.04)


def orcs(kind):
    """The Orcs: low longhouses of dark logs under shaggy hides on a stone footing, tusks along the ridge, skulls,
    stakes and painted totems; the hall long and high with a great totem, the barracks behind stakes."""
    W, D = SIZES[kind]
    wall = {'house': 1.7, 'town_hall': 3.0, 'barracks': 2.2, 'storehouse': 2.0}[kind]
    ridge = wall + {'house': 1.6, 'town_hall': 3.0, 'barracks': 2.0, 'storehouse': 1.8}[kind]
    stones(0.05, 0.05, W - 0.05, D - 0.05, 0.3, courses=1, col=STONE_D)
    for y in (0.35, D - 0.35):
        log_wall(0.35, W - 0.35, y, 0.25, wall, True, cols=(LOG_D, TIMBER, LOG_D))
    for x in (0.35, W - 0.35):
        log_wall(0.35, D - 0.35, x, 0.25, wall, False, cols=(LOG_D, TIMBER, LOG_D))
    box(0.4, 0.4, 0.25, W - 0.4, D - 0.4, wall, TIMBER_D)
    for x, o in ((0.35, -1), (W - 0.35, 1)):
        prism_x([(0.3, wall), (D - 0.3, wall), (D / 2, ridge - 0.2)], x - 0.05, x + 0.05, LOG_D, 0.04)
    gable_roof(-0.3, W + 0.3, 0.3, D - 0.3, wall - 0.25, ridge, 0.3, HIDE, HIDE_D, HIDE_L, sag=0.3, over=0.55,
               rows=max(4, int(D)), kind='thatch')
    n = max(4, int(W * 1.6))
    for i in range(n):
        tusk(0.1 + i * (W - 0.2) / (n - 1), D / 2, ridge - 0.05, 0.35 + W * 0.03, 0, -0.6 if i % 2 else 0.6, r=0.06 + W * 0.006)
    door(W / 2, D - 0.25, 0.85 if kind == 'house' else 1.2, 1.4 if kind == 'house' else 1.9, col=TIMBER_D)
    blob(W / 2, D - 0.08, (1.4 if kind == 'house' else 1.9) + 0.35, 0.2, 0.14, 0.15, BONE, lump=0.1)
    for o in (-1, 1):
        beam((W / 2 + o * 0.15, D - 0.05, 1.85 if kind == 'house' else 2.35), (W / 2 + o * 0.35, D, 2.2 if kind == 'house' else 2.7), 0.05, BONE)
    for x in (0.5, W - 0.5):
        banner(x, D - 0.12, wall - 0.1, 0.35, min(1.0, wall - 0.5))
    if kind == 'house':
        cyl(W + 0.35, D - 0.5, 0.2, 0.22, 0.4, LOG, verts=7)
        for k in range(5):
            beam((-0.3, 0.6 + k * 0.6, 0.0), (-0.45, 0.6 + k * 0.6, 0.9), 0.05, BONE if k % 2 else LOG)
        hide_tent(-0.7, D - 0.8, 0.6, 1.3)
    elif kind == 'town_hall':
        totem(W / 2 - 1.8, D + 0.5, 3.4)
        totem(W / 2 + 1.8, D + 0.5, 3.4)
        totem(0.5, 0.5, 5.0)
        for x in (1.2, W - 1.2):
            for k in range(7):
                a = 2 * math.pi * k / 7
                blob(x + math.cos(a) * 0.35, D + 0.6 + math.sin(a) * 0.28, 0.1, 0.11, 0.11, 0.09, STONE_D, lump=0.2)
            blob(x, D + 0.6, 0.15, 0.2, 0.18, 0.14, EMBER, lump=0.3)
        flag(W / 2, D / 2, ridge, 1.4)
    elif kind == 'barracks':
        spikes(-0.3, 0.2, -0.3, D - 0.2, 0.0, 1.5, 9)
        spikes(W + 0.3, 0.2, W + 0.3, D - 0.2, 0.0, 1.5, 9)
        box(1.0, D + 0.5, 0.6, 2.4, D + 0.6, 0.7, TIMBER, 0.02)
        for k in range(5):
            x = 1.2 + k * 0.28
            beam((x, D + 0.55, 0.05), (x, D + 0.6, 1.8), 0.04, TIMBER)
            prism([(x - 0.12, 1.8), (x + 0.12, 1.8), (x, 2.1)], D + 0.53, D + 0.61, IRON, 0.0)
        totem(W - 0.8, D + 0.5, 2.6)
    else:
        for (x, y) in ((W + 0.4, 1.0), (W + 0.4, 1.7), (W + 0.35, 2.5)):
            barrel(x, y)
        for k in range(6):
            blob(-0.45 + rng.uniform(-0.15, 0.15), 0.8 + k * 0.5, 0.2, 0.28, 0.25, 0.25, rng.choice((HIDE, HIDE_D, (0.78, 0.68, 0.48))), lump=0.25)
        log_pile(0.5, D + 0.5, 0.0, 1.6, 3)


def dwarves(kind):
    """The Dwarves: squat halls of dressed granite under stepped stone-slab roofs, bronze-banded doors set deep under
    heavy lintels lit by glowing runes, buttresses at the corners; the hall crowned with a rune stone, the barracks with
    an anvil, the storehouse with a cart and kegs."""
    W, D = SIZES[kind]
    GRANITE, GRANITE_D, GRANITE_L = (0.50, 0.49, 0.50), (0.38, 0.37, 0.39), (0.62, 0.61, 0.60)
    BRONZE = (0.66, 0.46, 0.24)
    wall = {'house': 2.0, 'town_hall': 3.6, 'barracks': 2.6, 'storehouse': 2.4}[kind]
    box(0.0, 0.0, 0.0, W, D, 0.3, GRANITE_D, 0.04)
    courses = max(3, int(wall / 0.55))
    for k in range(courses):
        z = 0.3 + k * (wall - 0.3) / courses
        hz = (wall - 0.3) / courses - 0.03
        for side in range(4):
            L = W if side < 2 else D
            n = max(3, int(L / 1.0))
            off = 0.5 * (k % 2) * (L - 0.6) / n
            for j in range(n):
                t0 = 0.3 + off + j * (L - 0.6) / n
                t1 = min(t0 + (L - 0.6) / n - 0.04, L - 0.3)
                if t1 <= t0 + 0.1: continue
                c = rng.choice((GRANITE, GRANITE_L, GRANITE_D))
                if side == 0: box(t0, 0.3, z, t1, 0.5, z + hz, c, 0.05)
                elif side == 1: box(t0, D - 0.5, z, t1, D - 0.3, z + hz, c, 0.05)
                elif side == 2: box(0.3, t0, z, 0.5, t1, z + hz, c, 0.05)
                else: box(W - 0.5, t0, z, W - 0.3, t1, z + hz, c, 0.05)
    box(0.45, 0.45, 0.3, W - 0.45, D - 0.45, wall, GRANITE_D)
    for (x, y) in ((0.35, 0.35), (W - 0.35, 0.35), (0.35, D - 0.35), (W - 0.35, D - 0.35)):
        box(x - 0.3, y - 0.3, 0.0, x + 0.3, y + 0.3, wall + 0.3, GRANITE_L, 0.07)
        prism([(x - 0.33, wall + 0.3), (x + 0.33, wall + 0.3), (x, wall + 0.65)], y - 0.33, y + 0.33, GRANITE, 0.03)
    steps = {'house': 3, 'town_hall': 5, 'barracks': 4, 'storehouse': 3}[kind]
    for k in range(steps):
        i = k * min(W, D) / (2 * steps + 1)
        box(0.15 + i, 0.15 + i, wall + k * 0.32, W - 0.15 - i, D - 0.15 - i, wall + (k + 1) * 0.32, GRANITE if k % 2 == 0 else GRANITE_L, 0.06)
    top = wall + steps * 0.32
    dh = 1.5 if kind == 'house' else 2.0
    dw = 0.9 if kind == 'house' else 1.3
    box(W / 2 - dw / 2 - 0.3, D - 0.55, 0.3, W / 2 + dw / 2 + 0.3, D + 0.1, dh + 0.6, GRANITE_L, 0.06)
    box(W / 2 - dw / 2, D + 0.05, 0.3, W / 2 + dw / 2, D + 0.12, dh + 0.3, (0.08, 0.07, 0.06))
    for o in (-1, 1):
        box(W / 2 + o * 0.02, D + 0.1, 0.32, W / 2 + o * (dw / 2 - 0.04), D + 0.18, dh + 0.22, BRONZE, 0.03)
    box(W / 2 - dw / 2 - 0.45, D - 0.55, dh + 0.6, W / 2 + dw / 2 + 0.45, D + 0.22, dh + 1.0, GRANITE, 0.05)
    for k in range(int(dw / 0.3) + 1):
        x = W / 2 - dw / 2 + k * 0.3
        box(x - 0.07, D + 0.22, dh + 0.7, x + 0.07, D + 0.27, dh + 0.9, RUNE)
    for x in (0.9, W - 0.9):
        if abs(x - W / 2) > dw / 2 + 0.6:
            box(x - 0.18, D - 0.32, 0.9, x + 0.18, D - 0.27, 1.6, GLASS)
            box(x - 0.25, D - 0.32, 1.6, x + 0.25, D - 0.2, 1.72, GRANITE_L, 0.03)
    if kind == 'house':
        chimney(W - 0.7, 0.7, wall, top + 1.2)
        for x in (-0.3, W + 0.3):
            barrel(x, 1.5, r=0.24, h=0.6)
    elif kind == 'town_hall':
        box(W / 2 - 0.7, D / 2 - 0.7, top, W / 2 + 0.7, D / 2 + 0.7, top + 0.9, GRANITE_L, 0.06)
        for (dx, dy) in ((0, -0.72), (0, 0.72), (-0.72, 0), (0.72, 0)):
            box(W / 2 + dx - (0.25 if dy else 0.03), D / 2 + dy - (0.03 if dy else 0.25), top + 0.25, W / 2 + dx + (0.25 if dy else 0.03), D / 2 + dy + (0.03 if dy else 0.25), top + 0.6, RUNE)
        flag(W / 2, D / 2, top + 0.9, 1.3)
        for x in (W / 2 - 2.0, W / 2 + 2.0):
            banner(x, D - 0.27, wall - 0.2, 0.6, 1.8)
            cyl(x, D + 0.5, 0.3, 0.3, 0.6, GRANITE_D, verts=8, r2=0.38)
            blob(x, D + 0.5, 0.7, 0.26, 0.26, 0.16, EMBER, lump=0.3)
    elif kind == 'barracks':
        cyl(W + 0.5, D - 0.8, 0.25, 0.25, 0.5, LOG, verts=8)
        box(W + 0.25, D - 0.95, 0.5, W + 0.75, D - 0.65, 0.72, IRON, 0.02)
        prism([(W + 0.75, 0.72), (W + 0.95, 0.66), (W + 0.75, 0.6)], D - 0.9, D - 0.7, IRON, 0.02)
        for k in range(4):
            y = 0.8 + k * 0.6
            box(-0.55, y - 0.25, 0.35, -0.5, y + 0.25, 1.15, rng.choice((BRONZE, TEAM)), 0.02)
            cyl(-0.58, y, 0.75, 0.08, 0.05, IRON, verts=8, axis='X')
        banner(W / 2 - 1.6, D - 0.27, wall - 0.2, 0.5, 1.4)
        banner(W / 2 + 1.6, D - 0.27, wall - 0.2, 0.5, 1.4)
    else:
        for (x, y) in ((W + 0.4, 0.9), (W + 0.4, 1.6), (W + 0.35, 2.35)):
            barrel(x, y)
        box(-0.95, 1.0, 0.35, -0.2, 2.6, 0.75, TIMBER, 0.03)
        for y in (1.2, 2.4):
            cyl(-0.95, y, 0.3, 0.28, 0.06, TIMBER_D, verts=10, axis='X')
            cyl(-0.2, y, 0.3, 0.28, 0.06, TIMBER_D, verts=10, axis='X')
        for k in range(5):
            blob(-0.6 + rng.uniform(-0.2, 0.2), 1.2 + k * 0.3, 0.85, 0.15, 0.15, 0.12, rng.choice(((0.55, 0.36, 0.3), (0.42, 0.32, 0.3), GOLD)), lump=0.3)


def kage(kind):
    """Clan Kage: dark wooden houses on stone footings under hipped roofs of dark tile with swept-up eaves, paper
    screens lit within, red lacquer posts; the hall two tiers high, the barracks with a practice post, the storehouse
    raised on stilts against damp and rats."""
    W, D = SIZES[kind]
    wall = {'house': 1.9, 'town_hall': 2.6, 'barracks': 2.2, 'storehouse': 2.0}[kind]
    z0 = 0.55 if kind == 'storehouse' else 0.35
    if kind == 'storehouse':
        for x in (0.4, W / 2, W - 0.4):
            for y in (0.4, D / 2, D - 0.4):
                cyl(x, y, 0.3, 0.12, 0.6, DARKWOOD_D, verts=6)
        box(0.2, 0.2, 0.5, W - 0.2, D - 0.2, 0.6, DARKWOOD, 0.03)
    else:
        box(0.1, 0.1, 0.0, W - 0.1, D - 0.1, z0, STONE_D, 0.04)
        box(0.25, D - 0.3, z0, W - 0.25, D + 0.25, z0 + 0.1, DARKWOOD, 0.02)
    box(0.35, 0.35, z0, W - 0.35, D - 0.35, z0 + wall, DARKWOOD, 0.03)
    posts = max(3, int(W / 1.2) + 1)
    for k in range(posts):
        x = 0.35 + k * (W - 0.7) / (posts - 1)
        for y in (0.33, D - 0.33):
            cyl(x, y, z0 + wall / 2, 0.1, wall, LACQUER if kind != 'storehouse' else DARKWOOD_D, verts=8)
        if k < posts - 1:
            xa, xb = x + 0.12, x + (W - 0.7) / (posts - 1) - 0.12
            box(xa, D - 0.34, z0 + 0.3, xb, D - 0.31, z0 + wall - 0.25, PAPER if kind == 'storehouse' else GLASS)
            box(xa, 0.31, z0 + 0.3, xb, 0.34, z0 + wall - 0.25, PAPER if kind == 'storehouse' else GLASS)
            for j in range(1, 3):
                xx = xa + (xb - xa) * j / 3
                beam((xx, D - 0.3, z0 + 0.3), (xx, D - 0.3, z0 + wall - 0.25), 0.03, DARKWOOD_D)
            beam((xa, D - 0.3, z0 + wall * 0.55), (xb, D - 0.3, z0 + wall * 0.55), 0.03, DARKWOOD_D)
    for x in (0.33, W - 0.33):
        for y in (0.33 + (D - 0.66) * t for t in (0.33, 0.66)):
            cyl(x, y, z0 + wall / 2, 0.1, wall, LACQUER if kind != 'storehouse' else DARKWOOD_D, verts=8)
    beam((0.2, D - 0.33, z0 + wall), (W - 0.2, D - 0.33, z0 + wall), 0.14, DARKWOOD_D)
    beam((0.2, 0.33, z0 + wall), (W - 0.2, 0.33, z0 + wall), 0.14, DARKWOOD_D)
    rh = {'house': 1.6, 'town_hall': 1.4, 'barracks': 1.7, 'storehouse': 1.5}[kind]
    hip_roof(W / 2, D / 2, W + 1.0, D + 1.0, z0 + wall, rh if kind != 'town_hall' else 0.8, (0.36, 0.38, 0.44), (0.27, 0.29, 0.34),
             flare=0.35, rings=5, power=1.5, peak=0.15 if kind != 'town_hall' else min(W, D) / 2 - 1.0)
    door(W / 2, D - 0.3, 0.9 if kind == 'house' else 1.2, 1.5, col=LACQUER_D)
    if kind == 'town_hall':
        z1 = z0 + wall + 0.8
        w2 = min(W, D) - 2.6
        box(W / 2 - w2 / 2, D / 2 - w2 / 2, z1, W / 2 + w2 / 2, D / 2 + w2 / 2, z1 + 1.6, DARKWOOD, 0.03)
        for (sx, sy) in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            cyl(W / 2 + sx * w2 / 2, D / 2 + sy * w2 / 2, z1 + 0.8, 0.1, 1.6, LACQUER, verts=8)
        for sy in (-1, 1):
            box(W / 2 - w2 / 2 + 0.15, D / 2 + sy * (w2 / 2 + 0.02) - 0.02, z1 + 0.25, W / 2 + w2 / 2 - 0.15, D / 2 + sy * (w2 / 2 + 0.02) + 0.02, z1 + 1.35, GLASS)
        hip_roof(W / 2, D / 2, w2 + 1.4, w2 + 1.4, z1 + 1.6, 1.4, (0.36, 0.38, 0.44), (0.27, 0.29, 0.34), flare=0.35, rings=5, power=1.6)
        cyl(W / 2, D / 2, z1 + 3.4, 0.05, 1.0, GOLD, verts=6)
        for k in range(4):
            cyl(W / 2, D / 2, z1 + 3.1 + k * 0.2, 0.13, 0.05, GOLD, verts=8)
        gy = D + 0.55
        for x in (W / 2 - 1.2, W / 2 + 1.2):
            cyl(x, gy, 1.3, 0.11, 2.6, LACQUER, verts=8)
        beam((W / 2 - 1.6, gy, 2.25), (W / 2 + 1.6, gy, 2.25), 0.12, LACQUER)
        prism([(W / 2 - 1.8, 2.55), (W / 2 + 1.8, 2.55), (W / 2 + 1.9, 2.78), (W / 2, 2.66), (W / 2 - 1.9, 2.78)], gy - 0.1, gy + 0.1, DARKWOOD_D, 0.0)
        for x in (0.6, W - 0.6):
            cyl(x, D + 0.6, 0.4, 0.1, 0.4, STONE_L, verts=6)
            box(x - 0.22, D + 0.38, 0.6, x + 0.22, D + 0.82, 0.98, STONE_L, 0.03)
            box(x - 0.13, D + 0.58, 0.66, x + 0.13, D + 0.84, 0.9, GLASS)
            hip_roof(x, D + 0.6, 0.65, 0.65, 0.98, 0.28, STONE, STONE_D, flare=0.06, rings=2, peak=0.05)
    elif kind == 'house':
        box(-0.6, 1.0, 0.0, -0.1, 2.6, 0.35, STONE_L, 0.03, jitter=0.03)
        for k in range(3):
            blob(-0.35, 1.3 + k * 0.5, 0.45, 0.16, 0.16, 0.12, rng.choice((LEAF, LEAF_D, (0.8, 0.5, 0.65))), lump=0.25)
        beam((W + 0.4, D - 0.6, 0.0), (W + 0.4, D - 0.6, 1.3), 0.06, BARK)
        blob(W + 0.4, D - 0.6, 1.6, 0.5, 0.5, 0.35, (0.9, 0.7, 0.78), lump=0.3)
    elif kind == 'barracks':
        beam((W + 0.5, D - 0.8, 0.0), (W + 0.5, D - 0.8, 1.6), 0.12, LOG)
        beam((W + 0.5, D - 1.15, 1.2), (W + 0.5, D - 0.45, 1.2), 0.08, LOG)
        for k in range(3):
            cyl(W + 0.5, D - 0.8, 0.5 + k * 0.3, 0.14, 0.1, (0.75, 0.65, 0.45), verts=8)
        for k in range(4):
            y = 0.9 + k * 0.5
            beam((-0.4, y, 0.05), (-0.42, y, 1.4), 0.03, DARKWOOD)
            prism([(-0.48, 1.4), (-0.36, 1.4), (-0.42, 1.65)], y - 0.02, y + 0.02, (0.75, 0.76, 0.8), 0.0)
        banner(W / 2 - 1.5, D - 0.28, z0 + wall - 0.1, 0.45, 1.2)
        banner(W / 2 + 1.5, D - 0.28, z0 + wall - 0.1, 0.45, 1.2)
    else:
        beam((W / 2, D + 0.9, 0.0), (W / 2, D - 0.25, 0.6), 0.25, DARKWOOD)
        for k in range(4):
            sack(W + 0.35, 0.9 + k * 0.6)


def elves(kind):
    """The Elves: homes grown of living wood, round walls of pale bark rising into branches that hold a roof of
    leaves, round doors, lanterns of glowing glass; the hall a great hollow tree, the barracks arched like a bower,
    the storehouse woven baskets under a canopy."""
    W, D = SIZES[kind]
    LIVE, LIVE_D, LIVE_L = (0.70, 0.62, 0.46), (0.54, 0.46, 0.32), (0.80, 0.74, 0.58)
    LEAVES = (LEAF, LEAF_D, (0.42, 0.62, 0.30), (0.55, 0.66, 0.28))
    cx, cy = W / 2, D / 2
    r = min(W, D) / 2 - 0.2
    if kind == 'town_hall':
        for k in range(8):
            a = 2 * math.pi * k / 8 + 0.2
            beam((cx + math.cos(a) * 3.3, cy + math.sin(a) * 3.3, 0.0), (cx + math.cos(a) * 1.6, cy + math.sin(a) * 1.6, 1.2), 0.32, rng.choice((LIVE_D, LIVE)))
        z = 0.0
        for k in range(9):
            rr = 1.9 - k * 0.07
            cyl(cx, cy, z + 0.35, rr, 0.72, rng.choice((LIVE, LIVE_D, LIVE)), verts=10, r2=rr - 0.05)
            z += 0.7
        for k in range(6):
            a = 2 * math.pi * k / 6 + 0.4
            zb = 4.2 + (k % 2) * 0.8
            x1, y1 = cx + math.cos(a) * 2.9, cy + math.sin(a) * 2.9
            beam((cx, cy, zb), (x1, y1, zb + 1.1), 0.26, LIVE_D)
            blob(x1, y1, zb + 1.6, 1.3, 1.3, 0.85, rng.choice(LEAVES), lump=0.25)
        blob(cx, cy, 7.6, 2.3, 2.3, 1.4, rng.choice(LEAVES), lump=0.25)
        # A platform round the trunk with a rail, lanterns, a round door and windows.
        cyl(cx, cy, 3.4, 2.5, 0.15, LIVE_D, verts=12)
        for k in range(14):
            a = 2 * math.pi * k / 14
            beam((cx + math.cos(a) * 2.4, cy + math.sin(a) * 2.4, 3.45), (cx + math.cos(a) * 2.4, cy + math.sin(a) * 2.4, 3.95), 0.05, LIVE)
        cyl(cx, cy, 3.95, 2.42, 0.05, LIVE, verts=14)
        for zz, a in ((1.6, 0.8), (2.2, 2.4), (4.6, 1.2), (4.9, 4.0)):
            cyl(cx + math.cos(a) * 1.85, cy + math.sin(a) * 1.85, zz, 0.24, 0.12, GLASS, verts=10, axis='Y' if abs(math.sin(a)) > 0.7 else 'X')
        door(cx, cy + 1.85, 1.0, 1.8, col=(0.48, 0.36, 0.2))
        flag(cx, cy, 8.8, 1.0)
        return
    if kind == 'storehouse':
        for k in range(5):
            a = 2 * math.pi * k / 5
            beam((cx + math.cos(a) * 2.2, cy + math.sin(a) * 2.2, 0.0), (cx + math.cos(a) * 1.4, cy + math.sin(a) * 1.4, 3.0), 0.16, LIVE)
        for k in range(5):
            a = 2 * math.pi * (k + 0.5) / 5
            blob(cx + math.cos(a) * 1.3, cy + math.sin(a) * 1.3, 3.4, 1.2, 1.2, 0.6, rng.choice(LEAVES), lump=0.25)
        blob(cx, cy, 3.8, 1.5, 1.5, 0.7, rng.choice(LEAVES), lump=0.25)
        WICKER = (0.70, 0.56, 0.36)
        for (x, y, rr, h) in ((cx - 0.8, cy - 0.5, 0.45, 0.9), (cx + 0.7, cy - 0.6, 0.4, 0.8), (cx, cy + 0.6, 0.5, 1.0), (cx - 0.9, cy + 0.8, 0.35, 0.7), (cx + 1.0, cy + 0.8, 0.35, 0.6)):
            cyl(x, y, h / 2, rr, h, WICKER, verts=10, r2=rr * 0.85)
            for k in range(3):
                cyl(x, y, h * (0.25 + k * 0.25), rr + 0.02, 0.05, (0.55, 0.42, 0.26), verts=10)
            blob(x, y, h + 0.05, rr * 0.75, rr * 0.75, 0.15, rng.choice((RED, YELLOW, (0.78, 0.68, 0.48), LEAF)), lump=0.3)
        for k in range(4):
            a = 2 * math.pi * k / 4 + 0.6
            beam((cx + math.cos(a) * 1.0, cy + math.sin(a) * 1.0, 2.4), (cx + math.cos(a) * 1.0, cy + math.sin(a) * 1.0, 1.9), 0.015, (0.75, 0.65, 0.45))
            box(cx + math.cos(a) * 1.0 - 0.1, cy + math.sin(a) * 1.0 - 0.1, 1.6, cx + math.cos(a) * 1.0 + 0.1, cy + math.sin(a) * 1.0 + 0.1, 1.9, GLASS)
        return
    # House and barracks: a round (or oval) wall of living wood, branches arching over it into a roof of leaves.
    ry = D / 2 - 0.2
    rx = W / 2 - 0.2
    wall = 2.0 if kind == 'house' else 2.4
    for k in range(4):
        cyl(cx, cy, 0.25 + k * wall / 4 + wall / 8, 1.0, wall / 4, rng.choice((LIVE, LIVE_D, LIVE_L)), verts=14)
    # (scale the wall rings to the oval)
    for o in parts[-4:]:
        for v in o[0].data.vertices:
            v.co.x = cx + (v.co.x - cx) * rx
            v.co.y = cy + (v.co.y - cy) * ry
    n = 8 if kind == 'house' else 10
    for k in range(n):
        a = 2 * math.pi * k / n
        x0, y0 = cx + math.cos(a) * rx, cy + math.sin(a) * ry
        beam((x0, y0, 0.0), (x0, y0, wall + 0.2), 0.16, LIVE_D)
        beam((x0, y0, wall + 0.1), (cx + math.cos(a) * rx * 0.3, cy + math.sin(a) * ry * 0.3, wall + 1.6), 0.13, LIVE_D)
    for k in range(n):
        a = 2 * math.pi * (k + 0.5) / n
        blob(cx + math.cos(a) * rx * 0.75, cy + math.sin(a) * ry * 0.75, wall + 0.75, rx * 0.5, ry * 0.5, 0.55, rng.choice(LEAVES), lump=0.25)
    blob(cx, cy, wall + 1.5, rx * 0.65, ry * 0.65, 0.6, rng.choice(LEAVES), lump=0.25)
    cyl(cx, D - 0.25, 0.95, 0.6, 0.12, (0.48, 0.36, 0.2), verts=12, axis='Y')
    box(cx - 0.6, D - 0.31, 0.25, cx + 0.6, D - 0.19, 0.95, (0.48, 0.36, 0.2))
    cyl(cx, D - 0.17, 0.85, 0.06, 0.04, GOLD, verts=6, axis='Y')
    for a in (0.6, 2.5):
        x, y = cx + math.cos(a) * rx * 1.01, cy + math.sin(a) * ry * 1.01
        cyl(x, y, 1.35, 0.25, 0.1, GLASS, verts=10, axis='Y' if abs(math.sin(a)) > 0.7 else 'X')
    beam((cx + 0.9, D + 0.2, 0.0), (cx + 0.9, D + 0.2, 1.5), 0.05, LIVE_D)
    beam((cx + 0.9, D + 0.2, 1.5), (cx + 0.9, D + 0.0, 1.6), 0.04, LIVE_D)
    box(cx + 0.82, D + 0.12, 1.15, cx + 0.98, D + 0.28, 1.4, GLASS)
    if kind == 'barracks':
        for k in range(3):
            x = W + 0.3
            cyl(x, 1.0 + k * 1.2, 0.8, 0.4, 0.1, (0.85, 0.8, 0.65), verts=12, axis='X')
            cyl(x + 0.06, 1.0 + k * 1.2, 0.8, 0.25, 0.03, TEAM, verts=10, axis='X')
            beam((x, 1.0 + k * 1.2, 0.0), (x, 1.0 + k * 1.2, 0.4), 0.05, LIVE_D)
        banner(cx - 1.7, D - 0.6, 2.2, 0.45, 1.2)
        banner(cx + 1.7, D - 0.6, 2.2, 0.45, 1.2)
    else:
        for k in range(5):
            blob(rng.uniform(0.2, W - 0.2), D + 0.3 + rng.uniform(0, 0.4), 0.15, 0.12, 0.12, 0.1, rng.choice((YELLOW, (0.85, 0.62, 0.9), (0.95, 0.95, 0.9))), lump=0.2)


def reptilians(kind):
    """The Reptilians: huts of daubed mud and woven reed on stilts out of the damp, tall conical reed roofs bound
    with cord, bone and shell charms; the hall a great mud dome ribbed with bones, the barracks walled with stakes
    hung with shields of shell, the storehouse mud granaries."""
    W, D = SIZES[kind]
    cx, cy = W / 2, D / 2
    SHELL = (0.80, 0.74, 0.58)
    if kind in ('house', 'barracks'):
        stilt = 0.6
        for x in (0.4, W - 0.4) + ((W / 2,) if W > 5 else ()):
            for y in (0.4, D - 0.4):
                cyl(x, y, stilt / 2, 0.1, stilt + 0.2, LOG_D, verts=6)
        box(0.2, 0.2, stilt - 0.05, W - 0.2, D - 0.2, stilt + 0.08, LOG, 0.02)
        rx, ry = W / 2 - 0.4, D / 2 - 0.4
        wall = 1.6 if kind == 'house' else 2.0
        cyl(cx, cy, stilt + wall / 2, 1.0, wall, MUD, verts=12)
        for v in parts[-1][0].data.vertices:
            v.co.x = cx + (v.co.x - cx) * rx
            v.co.y = cy + (v.co.y - cy) * ry
        for k in range(3):
            cyl(cx, cy, stilt + 0.3 + k * wall / 3, 1.02, 0.06, REED, verts=12)
            for v in parts[-1][0].data.vertices:
                v.co.x = cx + (v.co.x - cx) * rx
                v.co.y = cy + (v.co.y - cy) * ry
        hz = stilt + wall
        rings = 6
        for k in range(rings):
            t0, t1 = k / rings, (k + 1) / rings
            r0, r1 = 1.25 * (1 - t0) + 0.05, 1.25 * (1 - t1) + 0.05
            cyl(cx, cy, hz + (t0 + t1) / 2 * (2.4 if kind == 'house' else 2.8), r0, (t1 - t0) * (2.4 if kind == 'house' else 2.8) + 0.05,
                rng.choice((REED, THATCH_D, THATCH)), verts=12, r2=r1)
            for v in parts[-1][0].data.vertices:
                v.co.x = cx + (v.co.x - cx) * (rx + 0.1)
                v.co.y = cy + (v.co.y - cy) * (ry + 0.1)
        top = hz + (2.4 if kind == 'house' else 2.8)
        for k in range(5):
            a = 2 * math.pi * k / 5
            beam((cx, cy, top - 0.3), (cx + math.cos(a) * 0.3, cy + math.sin(a) * 0.3, top + 0.4), 0.05, LOG_D)
        box(cx - 0.45, D / 2 + ry - 0.05, stilt, cx + 0.45, D / 2 + ry + 0.1, stilt + 1.3, (0.07, 0.06, 0.05))
        for k in range(4):
            box(cx - 0.4, D - 0.2 + k * 0.18, stilt - 0.12 - k * 0.15, cx + 0.4, D - 0.05 + k * 0.18, stilt - 0.06 - k * 0.15, LOG, 0.02)
        blob(cx, D / 2 + ry + 0.12, stilt + 1.55, 0.16, 0.12, 0.13, BONE, lump=0.1)
        for o in (-1, 1):
            beam((cx + o * 0.55, D / 2 + ry + 0.1, stilt + 1.5), (cx + o * 0.55, D / 2 + ry + 0.1, stilt + 0.9), 0.015, (0.6, 0.5, 0.3))
            blob(cx + o * 0.55, D / 2 + ry + 0.1, stilt + 0.85, 0.07, 0.05, 0.08, SHELL, lump=0.2)
        if kind == 'barracks':
            spikes(-0.3, 0.3, -0.3, D - 0.3, 0.0, 1.3, 7)
            for k in range(4):
                y = 0.7 + k * 0.9
                blob(-0.42, y, 0.85, 0.08, 0.32, 0.32, SHELL, lump=0.1)
            for x in (cx - 1.8, cx + 1.8):
                totem(x, D + 0.4, 2.2, cols=((0.3, 0.5, 0.42), BONE, (0.62, 0.32, 0.2)))
        else:
            for (x, y, rr) in ((W + 0.5, 1.0, 0.45),):
                cyl(x, y, 0.04, rr + 0.12, 0.08, MUD_D, verts=10)
                cyl(x, y, 0.07, rr, 0.04, (0.32, 0.44, 0.34), verts=10)
            for k in range(8):
                beam((W + 0.2 + (k % 3) * 0.2, D - 0.5 + (k // 3) * 0.2, 0.0), (W + 0.2 + (k % 3) * 0.2, D - 0.5 + (k // 3) * 0.2, rng.uniform(0.6, 1.1)), 0.03, REED)
        return
    if kind == 'town_hall':
        for k in range(6):
            r = 3.1 - k * 0.45
            cyl(cx, cy, 0.3 + k * 0.62, r, 0.66, rng.choice((MUD, MUD_D)), verts=14, r2=r - 0.4)
        blob(cx, cy, 3.9, 0.7, 0.7, 0.45, MUD_D, lump=0.2)
        for k in range(10):
            a = 2 * math.pi * k / 10
            pts = []
            for j in range(5):
                t = j / 4
                rr = 3.2 - t * 2.6
                pts.append((cx + math.cos(a) * rr, cy + math.sin(a) * rr, 0.1 + t * 3.6 + math.sin(math.pi * t) * 0.4))
            for j in range(4):
                beam(pts[j], pts[j + 1], 0.09, BONE)
        pts = [(cx - 0.75, 0.0), (cx + 0.75, 0.0)] + [(cx + math.cos(math.pi * i / 8) * 0.75, math.sin(math.pi * i / 8) * 1.5) for i in range(1, 8)]
        prism(pts, cy + 2.55, cy + 2.65, (0.07, 0.06, 0.05), 0.0)
        for o in (-1, 1):
            tusk(cx + o * 0.85, cy + 2.8, 0.0, 1.5, -o * 0.35, 0.15, r=0.12)
        for x in (0.5, W - 0.5):
            totem(x, D - 0.4, 3.0, cols=((0.3, 0.5, 0.42), BONE, (0.62, 0.32, 0.2)))
        for (x, y) in ((0.9, 0.9), (W - 0.9, 0.9)):
            cyl(x, y, 0.04, 0.7, 0.08, MUD_D, verts=10)
            cyl(x, y, 0.07, 0.56, 0.04, (0.32, 0.44, 0.34), verts=10)
        flag(cx, cy, 4.3, 1.2)
        return
    # The storehouse: three mud granaries like jars under reed caps, a woven fence.
    for (x, y, rr, h) in ((1.3, 1.3, 0.9, 2.2), (W - 1.3, 1.4, 0.85, 2.0), (cx, D - 1.3, 1.0, 2.4)):
        cyl(x, y, 0.15, rr * 0.7, 0.3, MUD_D, verts=10)
        cyl(x, y, 0.3 + h * 0.3, rr, h * 0.6, MUD, verts=12, r2=rr * 0.85)
        cyl(x, y, 0.3 + h * 0.75, rr * 0.85, h * 0.3, MUD, verts=12, r2=rr * 0.35)
        cyl(x, y, 0.3 + h + 0.25, rr * 0.6, 0.6, REED, verts=10, r2=0.05)
        box(x - 0.2, y + rr * 0.85, 0.6, x + 0.2, y + rr * 0.95, 1.1, LOG_D)
    for k in range(18):
        a = 2 * math.pi * k / 18
        x, y = cx + math.cos(a) * 2.35, cy + math.sin(a) * 2.35
        if k in (3, 4, 5):
            continue
        beam((x, y, 0.0), (x, y, 0.9), 0.05, REED)
    for k in range(4):
        sack(cx + 1.6 + (k % 2) * 0.4, D - 0.5 + (k // 2) * 0.3)


def fey(kind):
    """The Fey: homes in giant toadstools, pale stems with round doors and windows lit within under spotted caps;
    the hall a cluster of great toadstools round a flower, the barracks a ring of them, the storehouse a hollow stump
    under a cap, with flowers and glowing motes about."""
    W, D = SIZES[kind]
    cx, cy = W / 2, D / 2
    STEM, STEM_D = (0.90, 0.86, 0.74), (0.80, 0.75, 0.62)
    CAPS = ((0.78, 0.26, 0.24), (0.62, 0.38, 0.66), (0.86, 0.62, 0.30), (0.36, 0.52, 0.70))

    def toadstool(x, y, r, h, cap, door_=True, windows=2):
        for k in range(4):
            cyl(x, y, k * h / 4 + h / 8, r * (1.0 - k * 0.05), h / 4, STEM if k % 2 == 0 else STEM_D, verts=12, r2=r * (0.95 - k * 0.05))
        cr = r * 2.0
        for k in range(4):
            a0, a1 = math.pi / 2 * k / 4, math.pi / 2 * (k + 1) / 4
            cyl(x, y, h + (math.sin(a0) + math.sin(a1)) / 2 * cr * 0.6, cr * math.cos(a0), (math.sin(a1) - math.sin(a0)) * cr * 0.6 + 0.03,
                cap, verts=14, r2=cr * math.cos(a1) + 0.05)
        cyl(x, y, h - 0.04, cr * 0.98, 0.1, STEM_D, verts=14)
        for k in range(7):
            a = rng.uniform(0, 2 * math.pi)
            t = rng.uniform(0.2, 0.8)
            rr = cr * math.cos(t * math.pi / 2)
            blob(x + math.cos(a) * rr * 0.95, y + math.sin(a) * rr * 0.95, h + math.sin(t * math.pi / 2) * cr * 0.6 + 0.02, 0.1 * cr, 0.1 * cr, 0.04, (0.96, 0.94, 0.88), lump=0.0)
        if door_:
            cyl(x, y + r * 0.98, min(h * 0.33, 0.75), min(0.42, r * 0.5), 0.1, (0.35, 0.55, 0.32), verts=12, axis='Y')
            box(x - min(0.42, r * 0.5), y + r * 0.92, 0.0, x + min(0.42, r * 0.5), y + r * 1.02, min(h * 0.33, 0.75), (0.35, 0.55, 0.32))
        for w in range(windows):
            a = math.pi * (0.25 + 0.5 * w) + 0.3
            cyl(x + math.cos(a) * r * 0.98, y + math.sin(a) * r * 0.98, h * 0.6, 0.18, 0.08, GLASS, verts=10, axis='Y' if abs(math.sin(a)) > 0.7 else 'X')

    def flowers(n, x0, x1, y0, y1):
        for k in range(n):
            x, y = rng.uniform(x0, x1), rng.uniform(y0, y1)
            beam((x, y, 0.0), (x, y, 0.25), 0.025, LEAF_D)
            blob(x, y, 0.3, 0.09, 0.09, 0.06, rng.choice((YELLOW, (0.85, 0.62, 0.9), (0.95, 0.95, 0.9), RED)), lump=0.2)

    if kind == 'house':
        toadstool(cx, cy, 1.15, 2.4, CAPS[0])
        toadstool(W - 0.4, 0.6, 0.25, 0.8, CAPS[1], door_=False, windows=0)
        flowers(10, 0.0, W, D - 0.3, D + 0.6)
    elif kind == 'town_hall':
        toadstool(cx, cy - 0.5, 1.7, 4.2, CAPS[0], windows=3)
        toadstool(1.0, 1.1, 0.7, 2.6, CAPS[1], door_=False)
        toadstool(W - 1.0, 1.2, 0.65, 2.3, CAPS[3], door_=False)
        toadstool(0.9, D - 0.9, 0.5, 1.4, CAPS[2])
        # A giant flower beside the door.
        beam((W - 0.6, D - 0.3, 0.0), (W - 0.5, D - 0.3, 2.6), 0.1, LEAF_D)
        for k in range(6):
            a = 2 * math.pi * k / 6
            blob(W - 0.5 + math.cos(a) * 0.4, D - 0.3 + math.sin(a) * 0.4, 2.7, 0.35, 0.35, 0.08, (0.95, 0.8, 0.9), lump=0.1)
        blob(W - 0.5, D - 0.3, 2.75, 0.2, 0.2, 0.12, YELLOW, lump=0.1)
        flag(cx, cy - 0.5, 6.3, 1.0)
        for k in range(10):
            a = 2 * math.pi * k / 10
            blob(cx + math.cos(a) * 3.2, cy + math.sin(a) * 3.2, 1.0 + (k % 3) * 0.6, 0.06, 0.06, 0.06, (0.9, 1.0, 0.7), lump=0.0)
        flowers(18, 0.0, W, D - 0.4, D + 0.6)
    elif kind == 'barracks':
        toadstool(cx, cy, 1.25, 2.8, CAPS[1])
        toadstool(0.7, 0.8, 0.5, 1.5, CAPS[0], door_=False, windows=1)
        toadstool(W - 0.7, 0.8, 0.5, 1.5, CAPS[0], door_=False, windows=1)
        for k in range(8):
            a = 2 * math.pi * k / 8
            x, y = cx + math.cos(a) * 2.7, cy + math.sin(a) * 2.4
            if y < D - 0.3 or abs(x - cx) > 1.2:
                cyl(x, y, 0.2, 0.08, 0.4, STEM, verts=8)
                cyl(x, y, 0.45, 0.22, 0.12, CAPS[k % 4], verts=10, r2=0.05)
        for k in range(3):
            beam((W + 0.3, 1.0 + k * 1.2, 0.0), (W + 0.3, 1.0 + k * 1.2 + 0.05, 1.5), 0.03, LEAF_D)
            prism([(W + 0.25, 1.5), (W + 0.35, 1.5), (W + 0.3, 1.75)], 1.0 + k * 1.2, 1.06 + k * 1.2, (0.82, 0.86, 0.9), 0.0)
        banner(cx - 1.6, D - 0.2, 1.9, 0.45, 1.1)
        banner(cx + 1.6, D - 0.2, 1.9, 0.45, 1.1)
    else:
        for k in range(4):
            cyl(cx, cy, 0.4 + k * 0.5, 1.6 - k * 0.04, 0.52, rng.choice((BARK, BARK_D)), verts=11)
        for k in range(6):
            a = 2 * math.pi * k / 6
            beam((cx + math.cos(a) * 2.2, cy + math.sin(a) * 2.2, 0.0), (cx + math.cos(a) * 1.4, cy + math.sin(a) * 1.4, 0.7), 0.2, BARK_D)
        cyl(cx, cy, 2.18, 1.5, 0.06, LOG_END, verts=11)
        for k in range(4):
            a0, a1 = math.pi / 2 * k / 4, math.pi / 2 * (k + 1) / 4
            cyl(cx, cy, 2.9 + (math.sin(a0) + math.sin(a1)) / 2 * 1.2, 2.3 * math.cos(a0), (math.sin(a1) - math.sin(a0)) * 1.2 + 0.03, CAPS[2], verts=14, r2=2.3 * math.cos(a1) + 0.05)
        cyl(cx, cy, 2.55, 0.3, 0.7, STEM, verts=10)
        box(cx - 0.55, D / 2 + 1.5, 0.3, cx + 0.55, D / 2 + 1.62, 1.6, (0.1, 0.08, 0.06))
        for k in range(4):
            blob(cx - 0.3 + k * 0.2, D / 2 + 1.7, 0.4, 0.14, 0.14, 0.14, rng.choice((RED, YELLOW, (0.85, 0.62, 0.9))), lump=0.3)
        flowers(10, 0.0, W, D - 0.3, D + 0.6)


GRAVE_STONE, GRAVE_STONE_D, GRAVE_STONE_L = (0.56, 0.54, 0.58), (0.42, 0.40, 0.45), (0.72, 0.70, 0.72)
GRAVE_SLATE, GRAVE_SLATE_D = (0.32, 0.30, 0.38), (0.24, 0.22, 0.29)
GRAVE_MOSS = (0.30, 0.38, 0.24)


def gravebound(kind):
    """The Gravebound: their town a graveyard. Crypts of dark stone with steep slate roofs and pointed windows lit
    with violet soul-fire, iron railings with spiked tops, leaning headstones and crosses about; the hall a chapel of
    the dead with a bell spire and braziers of soul-fire at its door, the barracks an ossuary with skulls stacked in
    its niches, the storehouse a sepulchre with coffins stood outside it."""
    W, D = SIZES[kind]
    wall = {'house': 1.7, 'town_hall': 2.8, 'barracks': 2.0, 'storehouse': 1.8}[kind]
    z0 = 0.3

    def headstone(x, y, h=0.8, lean=0.0, cross=False):
        if cross:
            beam((x, y, 0.0), (x + lean, y, h + 0.15), 0.1, GRAVE_STONE_L)
            beam((x - 0.25 + lean * 0.7, y, h - 0.1), (x + 0.25 + lean * 0.7, y, h - 0.1), 0.09, GRAVE_STONE_L)
        else:
            w = 0.46
            pts = [(x - w / 2, 0.0), (x + w / 2, 0.0), (x + w / 2 + lean, h - w / 2)]
            for i in range(1, 5):
                a = math.pi * i / 5
                pts.append((x + lean + math.cos(a) * w / 2, h - w / 2 + math.sin(a) * w / 2))
            pts.append((x - w / 2 + lean, h - w / 2))
            prism(pts, y - 0.06, y + 0.06, rng.choice((GRAVE_STONE, GRAVE_STONE_L)), 0.05)
        blob(x, y + 0.25, 0.02, 0.18, 0.3, 0.06, (0.30, 0.24, 0.18), lump=0.2)   # the grave's mound

    def railing(x0, x1, y, h=0.6):
        beam((x0, y, h * 0.85), (x1, y, h * 0.85), 0.03, IRON)
        beam((x0, y, h * 0.3), (x1, y, h * 0.3), 0.03, IRON)
        n = max(2, int((x1 - x0) / 0.22))
        for k in range(n + 1):
            x = x0 + (x1 - x0) * k / n
            beam((x, y, 0.0), (x, y, h), 0.025, IRON)
            cyl(x, y, h + 0.06, 0.04, 0.12, IRON, verts=4, r2=0.0)

    def lancet(x, y, z, w, h, facing='+y'):
        """A pointed window, soul-fire within, in a frame of pale stone."""
        d = 0.03 if facing == '+y' else -0.03
        pts = [(x - w / 2, z), (x + w / 2, z), (x + w / 2, z + h - w * 0.6), (x, z + h), (x - w / 2, z + h - w * 0.6)]
        big = [(px + (px - x) * 0.35, pz + (pz - z - h / 2) * 0.12) for px, pz in pts]
        prism(big, y - 0.02, y + d * 1.5, GRAVE_STONE_L, 0.03)
        prism(pts, y + d * 1.5, y + d * 2.5, SOULFIRE, 0.0)

    def crypt(x0, y0, x1, y1, h, roof_h, windows=True):
        stones(x0 - 0.1, y0 - 0.1, x1 + 0.1, y1 + 0.1, z0, courses=1, col=GRAVE_STONE_D)
        box(x0, y0, z0, x1, y1, z0 + h, GRAVE_STONE, 0.03, jitter=0.06)
        # buttresses at the corners, stepped
        for x in (x0, x1):
            for y in (y0, y1):
                box(x - 0.18, y - 0.18, 0.0, x + 0.18, y + 0.18, z0 + h * 0.85, GRAVE_STONE_D, 0.02)
                cyl(x, y, z0 + h * 0.85 + 0.15, 0.16, 0.3, GRAVE_STONE_D, verts=4, r2=0.0)
        # a band of moss low on the walls
        box(x0 - 0.02, y0 - 0.02, z0, x1 + 0.02, y1 + 0.02, z0 + 0.15, GRAVE_MOSS, 0.0, jitter=0.12)
        hip_roof((x0 + x1) / 2, (y0 + y1) / 2, x1 - x0 + 0.5, y1 - y0 + 0.5, z0 + h, roof_h, GRAVE_SLATE, GRAVE_SLATE_D,
                 flare=0.05, rings=5, power=0.9, peak=0.08)
        if windows:
            n = max(1, int((x1 - x0) / 1.4))
            for k in range(n):
                x = x0 + (x1 - x0) * (k + 0.5) / n
                if abs(x - W / 2) > 0.7 or y1 < D - 0.5:
                    lancet(x, y1, z0 + h * 0.3, 0.32, h * 0.5)
                lancet(x, y0, z0 + h * 0.3, 0.32, h * 0.5, facing='-y')

    def brazier(x, y, z=0.0):
        cyl(x, y, z + 0.35, 0.06, 0.7, IRON, verts=6)
        cyl(x, y, z + 0.75, 0.18, 0.14, IRON, verts=8, r2=0.24)
        blob(x, y, z + 0.9, 0.16, 0.16, 0.18, SOULFIRE, lump=0.3)

    def skulls(x, y, z, n=3, facing='+y'):
        d = 1 if facing == '+y' else -1
        for k in range(n):
            sx = x + (k - (n - 1) / 2) * 0.2
            blob(sx, y, z, 0.09, 0.09, 0.09, BONE, lump=0.05)
            for e in (-0.035, 0.035):
                blob(sx + e, y + d * 0.08, z + 0.01, 0.025, 0.02, 0.025, (0.08, 0.06, 0.1), lump=0.0)

    def dead_tree(x, y, h=2.2):
        beam((x, y, 0.0), (x + 0.1, y, h), 0.1, BARK_D)
        for k, (dx, dy, dz) in enumerate(((0.6, 0.1, 0.5), (-0.5, 0.2, 0.4), (0.2, -0.5, 0.45), (-0.2, -0.3, 0.6))):
            zz = h * (0.55 + 0.12 * k)
            beam((x + 0.05, y, zz), (x + dx, y + dy, zz + dz), 0.045, BARK_D)

    if kind == 'house':
        crypt(0.5, 0.4, W - 0.5, D - 1.3, wall, 1.6)
        door(W / 2, D - 1.3, 0.8, 1.2, col=GRAVE_SLATE_D)
        skulls(W / 2, D - 1.25, z0 + 1.55, n=3)
        for x, y, c, l in ((0.35, D - 0.55, False, 0.05), (1.05, D - 0.35, True, -0.06), (W - 1.05, D - 0.4, False, -0.08), (W - 0.35, D - 0.6, True, 0.04)):
            headstone(x, y, lean=l, cross=c)
        railing(-0.1, 1.3, D + 0.15)
        railing(W - 1.3, W + 0.1, D + 0.15)
        flag(W - 0.4, 0.4, z0 + wall + 0.1, 1.2)
    elif kind == 'town_hall':
        crypt(1.0, 0.8, W - 1.0, D - 1.6, wall, 2.2)
        # the bell spire over the door
        sx, sy = W / 2, D - 2.0
        box(sx - 0.7, sy - 0.7, z0 + wall, sx + 0.7, sy + 0.7, z0 + wall + 1.8, GRAVE_STONE, 0.03)
        for (ax, ay, f) in ((sx, sy + 0.71, '+y'), (sx, sy - 0.71, '-y')):
            lancet(ax, ay, z0 + wall + 0.5, 0.36, 1.0, facing=f)
        hip_roof(sx, sy, 1.7, 1.7, z0 + wall + 1.8, 2.6, GRAVE_SLATE, GRAVE_SLATE_D, flare=0.05, rings=6, power=0.8, peak=0.05)
        beam((sx, sy, z0 + wall + 4.4), (sx, sy, z0 + wall + 5.1), 0.05, IRON)
        beam((sx - 0.22, sy, z0 + wall + 4.85), (sx + 0.22, sy, z0 + wall + 4.85), 0.04, IRON)
        door(W / 2, D - 1.6, 1.2, 1.8, col=GRAVE_SLATE_D)
        skulls(W / 2, D - 1.55, z0 + 2.15, n=5)
        for x in (W / 2 - 1.3, W / 2 + 1.3):
            brazier(x, D - 0.9)
        banner(W / 2 - 2.0, D - 1.55, z0 + wall - 0.2, 0.7, 1.5)
        banner(W / 2 + 2.0, D - 1.55, z0 + wall - 0.2, 0.7, 1.5)
        for k, (x, y) in enumerate(((0.3, 1.0), (0.4, 2.4), (0.3, 3.8), (W - 0.3, 1.2), (W - 0.4, 2.6), (W - 0.3, 4.0), (0.5, D - 0.4), (W - 0.5, D - 0.4))):
            headstone(x, y, lean=rng.uniform(-0.08, 0.08), cross=k % 3 == 1)
        railing(-0.1, W / 2 - 1.6, D + 0.2)
        railing(W / 2 + 1.6, W + 0.1, D + 0.2)
        dead_tree(0.6, 0.3, 2.6)
    elif kind == 'barracks':
        crypt(0.5, 0.5, W - 0.5, D - 1.4, wall, 1.4, windows=False)
        # niches along the front stacked with skulls
        for x in (1.1, W - 1.1):
            box(x - 0.45, D - 1.42, z0 + 0.4, x + 0.45, D - 1.35, z0 + 1.5, (0.08, 0.06, 0.1))
            for row in range(3):
                skulls(x, D - 1.36, z0 + 0.55 + row * 0.33, n=4)
        for x in (W / 2 - 1.6, W / 2 + 1.6):
            lancet(x, 0.5, z0 + 0.6, 0.32, 1.0, facing='-y')
        door(W / 2, D - 1.4, 1.0, 1.5, col=GRAVE_SLATE_D)
        skulls(W / 2, D - 1.35, z0 + 1.75, n=3)
        brazier(W / 2 + 0.9, D - 0.7)
        # a rack of rusted spears and a round shield of the owner's colour
        beam((0.3, D - 0.5, 0.0), (0.3, D - 0.5, 1.2), 0.05, TIMBER_D)
        beam((1.7, D - 0.5, 0.0), (1.7, D - 0.5, 1.2), 0.05, TIMBER_D)
        beam((0.2, D - 0.5, 1.0), (1.8, D - 0.5, 1.0), 0.04, TIMBER_D)
        for k in range(4):
            x = 0.5 + k * 0.33
            beam((x, D - 0.45, 0.0), (x + 0.05, D - 0.55, 1.6), 0.025, TIMBER)
            cyl(x + 0.06, D - 0.56, 1.68, 0.04, 0.18, (0.44, 0.36, 0.30), verts=4, r2=0.0)
        cyl(W - 0.6, D - 0.35, 0.55, 0.42, 0.06, TEAM, verts=12, axis='Y')
        blob(W - 0.6, D - 0.3, 0.55, 0.1, 0.06, 0.1, BONE, lump=0.05)
        flag(W - 0.5, 0.5, z0 + wall + 0.1, 1.3)
        headstone(W - 1.3, D - 0.4, lean=0.06, cross=True)
    else:  # storehouse
        crypt(0.5, 0.5, W - 0.5, D - 1.2, wall, 1.5, windows=False)
        # a wide arched mouth with iron gates opened
        pts = [(W / 2 - 0.8, z0), (W / 2 + 0.8, z0), (W / 2 + 0.8, z0 + 0.9)]
        for i in range(1, 6):
            a = math.pi * i / 6
            pts.append((W / 2 + math.cos(a) * 0.8, z0 + 0.9 + math.sin(a) * 0.6))
        pts.append((W / 2 - 0.8, z0 + 0.9))
        prism(pts, D - 1.25, D - 1.15, (0.06, 0.05, 0.08), 0.0)
        for sx in (-1, 1):
            box(W / 2 + sx * 0.85 - 0.04, D - 1.15, z0, W / 2 + sx * 0.85 + 0.04, D - 0.45, z0 + 1.2, IRON, 0.0)
        skulls(W / 2, D - 1.15, z0 + 1.7, n=3)
        for x in (1.0, W - 1.0):
            lancet(x, D - 1.2, z0 + 0.5, 0.3, 0.9)
        # coffins stood and stacked outside
        for k, (x, y, up) in enumerate(((0.35, D - 0.4, True), (W - 0.35, D - 0.5, True), (W - 1.2, D - 0.2, False))):
            if up:
                box(x - 0.2, y - 0.12, 0.0, x + 0.2, y + 0.12, 1.1, TIMBER_D, 0.02, wonk=0.04)
                beam((x - 0.12, y + 0.13, 0.75), (x + 0.12, y + 0.13, 0.75), 0.03, IRON)
            else:
                box(x - 0.55, y - 0.2, 0.0, x + 0.55, y + 0.2, 0.3, TIMBER_D, 0.02)
                box(x - 0.5, y - 0.18, 0.3, x + 0.5, y + 0.18, 0.58, TIMBER, 0.02)
        headstone(0.9, D - 0.25, lean=-0.05)
        flag(W - 0.5, 0.5, z0 + wall + 0.1, 1.2)


FACTION_STYLES = {'orcs': orcs, 'dwarves': dwarves, 'kage': kage, 'elves': elves, 'reptilians': reptilians, 'fey': fey, 'gravebound': gravebound}
for _f, _style in FACTION_STYLES.items():
    for _kind in SIZES:
        globals()[f'_{_kind}_{_f}'] = (lambda s=_style, k=_kind: (lambda: s(k)))()


MODELS = {'house': house, 'barracks': barracks, 'town_hall': town_hall, 'storehouse': storehouse,
          'large_house': large_house, 'manor': manor, 'market': market, 'smelter': smelter, 'sawmill': sawmill,
          'mason_yard': mason_yard, 'hunting_lodge': hunting_lodge, 'forester_lodge': forester_lodge,
          'fishing_hut': fishing_hut, 'quarry': quarry, 'mine': mine, 'siege_workshop': siege_workshop,
          'field_hospital': field_hospital, 'listening_post': listening_post, 'dock': dock,
          'great_hall': great_hall, 'warehouse': warehouse, 'great_barracks': great_barracks, 'castle_keep': castle_keep,
          'citadel': citadel, 'fortress': fortress,
          'shrine': shrine, 'sanctum': sanctum, 'foundry': foundry, 'crystal_lens': crystal_lens,
          'wolf_lodge': wolf_lodge, 'boar_pen': boar_pen, 'crab_pots': crab_pots, 'hall_of_legends': hall_of_legends,
          'beast_throne': beast_throne, 'mountain_hall': mountain_hall, 'moonless_shrine': moonless_shrine,
          'eldertree': eldertree, 'spawning_mound': spawning_mound, 'hollow_hill': hollow_hill,
          'ooze_pool': ooze_pool}
for _f, _style in FACTION_STYLES.items():
    for _kind in SIZES:
        MODELS[f'{_kind}.{_f}'] = (lambda s=_style, k=_kind: (lambda: s(k)))()


# --- writing -------------------------------------------------------------------------------------------------------

MUTE = 0.4  # how far every colour is drawn toward grey: the game's light and tone are vivid, so the palette is earthy


def shade(c, j):
    s = 1 + rng.uniform(-j, j)
    grey = 0.3 * c[0] + 0.55 * c[1] + 0.15 * c[2]
    c = tuple(v + (grey - v) * MUTE for v in c)
    return tuple(min(1.0, max(0.0, v * s)) for v in c)


def write(name):
    tris = []
    for o, col, jit in parts:
        me = o.data
        bm = bmesh.new(); bm.from_mesh(me)
        rows = o.get('rows')
        zs = [v.co.z for v in bm.verts]
        zlo, zhi = (min(zs), max(zs)) if zs else (0, 1)
        for f in bm.faces:
            if isinstance(col, tuple) and len(col) == 4 and col[0] == 'rows':
                _, c0, cd, cl = col
                t = (f.calc_center_median().z - zlo) / max(1e-6, zhi - zlo)
                r = int(t * rows * 1.6)
                base = cd if r == 0 else (cl if r % 2 == 1 else c0)
                if f.normal.z < -0.3: base = tuple(v * 0.7 for v in cd)
                rgb, a = shade(base, jit), 255
            elif col == TEAM:
                rgb, a = (rng.uniform(0.85, 1.0), 0, 0), 0
            elif col == GLASS:
                rgb, a = (0.34, 0.42, 0.52), 128
            elif col == EMBER:
                rgb, a = (1.0, 0.55 + rng.uniform(-0.08, 0.08), 0.18), 160
            elif col == SOULFIRE:  # the Gravebound's violet soul-fire, glowing as a fire does
                rgb, a = (0.66 + rng.uniform(-0.05, 0.05), 0.36, 1.0), 160
            else:
                rgb, a = shade(col, jit), 255
                if f.normal.z < -0.3:  # undersides (eaves, sills) in shade
                    rgb = tuple(v * 0.72 for v in rgb)
            # One colour a face, then the face cut into a fan of triangles (all faces here are convex).
            # Blender (x, y, z up) to the game's (x, y up, z): a mirror, so the corners are taken the other way
            # round to stay counter-clockwise seen from outside.
            vs = [(v.co.x, v.co.z, v.co.y) for v in reversed(f.verts)]
            for k in range(1, len(vs) - 1):
                tris.append(([vs[0], vs[k], vs[k + 1]], rgb, a))
        bm.free()
    os.makedirs(OUT, exist_ok=True)
    data = bytearray(b'MSHC') + struct.pack('<i', len(tris))
    for corners, rgb, a in tris:
        for p in corners:
            data += struct.pack('<fff', *p) + bytes((int(rgb[0] * 255), int(rgb[1] * 255), int(rgb[2] * 255), a))
    path = os.path.join(OUT, name + '.msh.gz')
    if os.path.exists(path):  # a model that comes out as it was is left alone: the file's header holds the time it was written
        with gzip.open(path, 'rb') as f:
            if f.read() == bytes(data):
                print(f'{name}: {len(tris)} triangles, unchanged')
                return
    with gzip.open(path, 'wb', compresslevel=9) as f:
        f.write(bytes(data))
    print(f'{name}: {len(tris)} triangles -> {path}')


if __name__ == '__main__':
    for name in sys.argv[1:] or list(MODELS):
        reset()
        rng.seed(zlib.crc32(name.encode()))
        MODELS[name]()
        write(name)
