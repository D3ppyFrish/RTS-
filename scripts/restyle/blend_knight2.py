"""The knight, modelled from scratch in Blender (bpy) and voxelised there into the game's VOXC format
(game/scripts/Detail/Sculpted.Imported.cs), shaded like pixel art: four tones per material, light on top,
shade below, a dark line where a detail meets what it sits on, mail in a checker. Magenta tones are drawn in
the owner's colour. Faces -Y in Blender (+z in the model).
Usage: python3 blend_knight2.py OUT.vox.gz [HEIGHT=64] [preview.png]"""
import sys, math, gzip, struct, bpy, bmesh, numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
out = sys.argv[1]; HEIGHT = int(sys.argv[2]) if len(sys.argv) > 2 else 64
bpy.ops.wm.read_factory_settings(use_empty=True)

# materials: base colour; tones made from it (highlight, base, shade, deep)
MAT = {'steel': (150, 158, 178), 'steel_l': (184, 192, 208), 'steel_d': (100, 108, 128), 'mail': (120, 126, 140),
       'gold': (226, 170, 46), 'leather': (112, 72, 42), 'dark': (34, 30, 40), 'cream': (232, 220, 186),
       'team': None, 'skin': (214, 160, 120)}
NAMES = list(MAT)
parts = []   # (object, material)
def add(o, mat): parts.append((o, mat)); return o
def box(x0, y0, z0, x1, y1, z1, mat, bevel=0.0):
    bpy.ops.mesh.primitive_cube_add(location=((x0+x1)/2, (y0+y1)/2, (z0+z1)/2))
    o = bpy.context.object; o.scale = ((x1-x0)/2, (y1-y0)/2, (z1-z0)/2); bpy.ops.object.transform_apply(scale=True)
    if bevel:
        m = o.modifiers.new('b', 'BEVEL'); m.width = bevel; m.segments = 2; bpy.ops.object.modifier_apply(modifier='b')
    return add(o, mat)
def ball(x, y, z, rx, ry, rz, mat):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=20, ring_count=10, location=(x, y, z))
    o = bpy.context.object; o.scale = (rx, ry, rz); bpy.ops.object.transform_apply(scale=True); return add(o, mat)
def rod(p0, p1, r, mat, sq=False, r1=None):
    """A bar from p0 to p1, round (or square with sq)."""
    p0, p1 = Vector(p0), Vector(p1); d = p1 - p0
    if r1 is None: bpy.ops.mesh.primitive_cylinder_add(vertices=4 if sq else 12, radius=r, depth=d.length, location=(p0 + p1) / 2)
    else: bpy.ops.mesh.primitive_cone_add(vertices=12, radius1=r, radius2=r1, depth=d.length, location=(p0 + p1) / 2)
    o = bpy.context.object; o.rotation_mode = 'QUATERNION'; o.rotation_quaternion = Vector((0, 0, 1)).rotation_difference(d)
    bpy.ops.object.transform_apply(rotation=True); return add(o, mat)
def prism(pts, y0, y1, mat, at=(0, 0, 0), turn=0.0):
    """An outline in x,z pushed out along y, turned about z by `turn` degrees and moved to `at` (the shield, the cape)."""
    me = bpy.data.meshes.new('p'); bm = bmesh.new()
    f = [bm.verts.new((x, y0, z)) for x, z in pts]; b = [bm.verts.new((x, y1, z)) for x, z in pts]
    bm.faces.new(f); bm.faces.new(b[::-1]); n = len(pts)
    for i in range(n): bm.faces.new((f[i], f[(i+1) % n], b[(i+1) % n], b[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:]); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new('p', me); bpy.context.scene.collection.objects.link(o)
    o.rotation_euler = (0, 0, math.radians(turn)); o.location = at
    bpy.context.view_layer.objects.active = o; o.select_set(True); bpy.ops.object.transform_apply(location=True, rotation=True)
    o.select_set(False); return add(o, mat)

# ---------- legs: mail thighs, steel greaves, knee cops, sabatons
for s in (-1, 1):
    x = s * 5.4
    box(x-3.0, -2.9, 12, x+3.0, 2.9, 19, 'mail', 0.5)
    box(x-2.8, -2.8, 4, x+2.8, 2.8, 12.5, 'steel', 0.6)
    box(x-0.5, -3.3, 5, x+0.5, -2.6, 11, 'steel_l')                      # greave ridge
    ball(x, -2.4, 12.2, 2.6, 1.8, 2.2, 'steel_l'); ball(x, -3.6, 12.2, 1.0, 0.8, 1.0, 'gold')   # knee cop and its stud
    box(x-3.2, -5.0, 0, x+3.2, 3.4, 4.4, 'steel_d', 0.8)                  # sabaton
    box(x-3.3, -3.0, 3.6, x+3.3, 3.0, 5.0, 'gold', 0.3)                   # ankle cuff
# ---------- hips: mail skirt, tassets, belt with buckle and pouch
box(-9.2, -5.4, 14, 9.2, 5.4, 22, 'mail', 0.8)
for s in (-1, 1): box(s*6.5-3.2, -5.9, 15.5, s*6.5+3.2, -4.6, 21.5, 'steel', 0.4)   # tassets
box(-9.6, -5.9, 20.5, 9.6, 5.9, 23, 'leather', 0.4)
box(-1.8, -6.6, 20.6, 1.8, -5.8, 22.9, 'gold'); box(-0.8, -6.9, 21.3, 0.8, -6.4, 22.2, 'dark')
box(-9.8, -4.0, 16.5, -7.2, 0.5, 21, 'leather', 0.4); box(-10.0, -3.4, 19.4, -7.0, 0.0, 20.6, 'gold')   # pouch
# ---------- torso: plate, breastplate with a ridge, gorget of mail
box(-8.8, -5.4, 22, 8.8, 5.4, 34, 'steel', 1.2)
ball(0, -3.2, 29, 8.0, 3.6, 6.2, 'steel_l')
box(-0.5, -7.0, 25, 0.5, -6.0, 33, 'steel')
box(-5.2, -5.2, 33, 5.2, 5.2, 36, 'mail', 0.6)
# ---------- tabard: team cloth front and back, gold edge, cream cross; cape and clasp
box(-4.8, -7.7, 6.5, 4.8, -6.2, 31, 'gold')
box(-4.0, -8.1, 7.3, 4.0, -6.8, 30.3, 'team')
box(-0.9, -9.0, 13.5, 0.9, -7.8, 27.5, 'cream'); box(-3.1, -9.0, 22.6, 3.1, -7.8, 24.4, 'cream')
box(-4.0, 5.6, 8, 4.0, 6.8, 30, 'team')
prism([(-10, 35), (10, 35), (12.5, 1.5), (-12.5, 1.5)], 6.6, 8.6, 'team')
prism([(-12.5, 1.5), (12.5, 1.5), (12.7, 3.0), (-12.7, 3.0)], 6.4, 8.8, 'gold')         # gold hem
box(-10.5, 5.2, 33, 10.5, 8.2, 35.6, 'gold', 0.4)
for s in (-1, 1): ball(s*8, -0.5, 34.5, 1.8, 1.8, 1.8, 'gold')                          # clasps
# ---------- pauldrons: three layered plates with gold rims and rivets
for s in (-1, 1):
    x = s * 11
    ball(x, 0, 33.5, 6.4, 6.2, 4.4, 'steel'); ball(x, 0, 36.2, 3.6, 3.4, 1.6, 'steel_l')
    rod((x, 0, 30.3), (x, 0, 31.7), 6.3, 'gold')
    ball(x + s*0.6, 0, 29.2, 5.4, 5.2, 3.0, 'steel_d'); rod((x + s*0.6, 0, 27.0), (x + s*0.6, 0, 28.2), 5.2, 'gold')
    for a in (-4, 0, 4): ball(x + a * 0.9, -6.0, 33.0, 0.8, 0.7, 0.8, 'gold')            # rivets along the front
# ---------- arms hang at the sides, forearms a little forward (the game raises the shield arm and swings the sword arm)
for s_ in (-1, 1):
    x = s_ * 11.8
    rod((x, 0, 30), (x, -0.3, 22), 2.6, 'steel_d', sq=True)
    ball(x, -0.3, 22, 2.8, 2.8, 2.8, 'steel')                                          # elbow cop
    rod((x, -0.3, 22), (x, -3.2, 15.5), 2.5, 'steel', sq=True)                         # forearm
    rod((x, -1.6, 19.2), (x, -2.4, 17.6), 3.0, 'gold')                                 # gauntlet cuff
    ball(x, -3.6, 14.2, 2.4, 2.4, 2.6, 'steel_d')                                      # fist
# ---------- sword in the right fist (viewer's left)
hx, hy, hz = -11.8, -3.6, 14.2
point = Vector((-0.15, -0.72, 0.68)).normalized()   # held ready, point forward and up
def along(k): return Vector((hx, hy, hz)) + point * k
rod(along(-3.6), along(2.0), 0.85, 'leather')                                          # grip
ball(*along(-4.4), 1.4, 1.4, 1.4, 'gold')                                              # pommel
side = Vector((1, 0, 0)).cross(point).normalized().cross(point).normalized()
side = Vector((1, 0, 0)) - point * point.x; side.normalize()
rod(along(2.4) - side * 4.0, along(2.4) + side * 4.0, 0.95, 'gold', sq=True)           # crossguard
ball(*along(2.4), 1.25, 1.25, 1.25, 'gold')
blade = rod(along(3.0), along(15.5), 1.5, 'steel_l', sq=True)                          # blade
rod(along(15.5), along(18.0), 1.5, 'steel_l', r1=0.2)                                  # point
rod(along(3.5), along(13.5), 0.5, 'steel_d')                                           # fuller
# ---------- kite shield strapped on the left forearm (viewer's right), face forward, turned a little out
sh = [(-5.6, 11), (5.6, 11), (6.1, 3), (0, -10.5), (-6.1, 3)]
inset = [(x * 0.82, z * 0.84 + 0.3) for x, z in sh]
at = (16.2, -5.4, 17.0)   # clear of the body, so the game's limb cut keeps it with the arm
prism(sh, 0.0, 1.8, 'gold', at, -22)
prism(inset, -0.6, 1.0, 'team', at, -22)
prism([(-0.9, 8.6), (0.9, 8.6), (0.9, -7.5), (-0.9, -7.5)], -1.1, 0.0, 'cream', at, -22)
prism([(-4.6, 4.6), (4.6, 4.6), (4.6, 2.8), (-4.6, 2.8)], -1.1, 0.0, 'cream', at, -22)
b_ = Vector(at) + Vector((0.6, -1.5, 3.7)); ball(b_.x, b_.y, b_.z, 1.6, 1.0, 1.6, 'gold')   # boss
rod((11.8, -3.0, 16.0), (15.0, -3.6, 16.6), 1.4, 'leather')                            # strap
# ---------- head: bucket helm with visor, breaths, cross, crown band, rivets, cheek plates, a plume
box(-5.9, -5.9, 35, 5.9, 5.9, 47.5, 'steel', 1.3)
box(-6.3, -6.3, 46.4, 6.3, 6.3, 48.6, 'gold', 0.4)
box(-6.3, -6.3, 35, 6.3, 6.3, 36.4, 'gold', 0.3)
box(-4.9, -6.7, 40.4, 4.9, -5.3, 42.0, 'dark')
for x in (-3.0, -1.5, 1.5, 3.0): box(x-0.45, -6.7, 37.0, x+0.45, -5.3, 39.0, 'dark')
box(-0.8, -7.0, 36.4, 0.8, -6.0, 46.4, 'gold')
box(-5.1, -7.0, 42.6, 5.1, -6.0, 43.8, 'gold')
for x in (-4.6, 4.6): ball(x, -6.4, 44.9, 0.7, 0.6, 0.7, 'gold')
for s in (-1, 1): ball(s * 6.2, 0, 41, 0.9, 1.0, 0.9, 'gold')                           # side rivets
rod((0, 0, 48.6), (0, 0.6, 51.5), 1.3, 'gold')
for k in range(11):
    t = k / 10; ball(0, 1.2 + t * 11, 52.5 + 5.5 * math.sin(t * 2.6) - t * 5.5, 3.5 - t * 1.4, 3.2 - t * 0.6, 3.1 - t * 1.0, 'team')

# ---------- voxelise: each part in its own turn, later parts over earlier ones
lo = Vector((min(min((o.matrix_world @ Vector(c)).x for c in o.bound_box) for o, _ in parts),
             min(min((o.matrix_world @ Vector(c)).y for c in o.bound_box) for o, _ in parts),
             min(min((o.matrix_world @ Vector(c)).z for c in o.bound_box) for o, _ in parts)))
hi = Vector((max(max((o.matrix_world @ Vector(c)).x for c in o.bound_box) for o, _ in parts),
             max(max((o.matrix_world @ Vector(c)).y for c in o.bound_box) for o, _ in parts),
             max(max((o.matrix_world @ Vector(c)).z for c in o.bound_box) for o, _ in parts)))
v = (hi.z - lo.z) / (HEIGHT - 0.5)
NX, NY, NZ = (int(math.ceil((hi[i] - lo[i]) / v)) + 1 for i in range(3))
M = np.zeros((NX, NY, NZ), np.int16); P = np.zeros((NX, NY, NZ), np.int16)   # material, part order (blender x, y, z)
for order, (o, mat) in enumerate(parts, 1):
    bm = bmesh.new(); bm.from_mesh(o.data); bm.transform(o.matrix_world); bm.normal_update()
    tree = BVHTree.FromBMesh(bm)
    bb = [o.matrix_world @ Vector(c) for c in o.bound_box]
    i0 = [max(0, int((min(p[k] for p in bb) - lo[k]) / v) - 1) for k in range(3)]
    i1 = [min((NX, NY, NZ)[k] - 1, int((max(p[k] for p in bb) - lo[k]) / v) + 1) for k in range(3)]
    mi = NAMES.index(mat) + 1
    for i in range(i0[0], i1[0] + 1):
        for j in range(i0[1], i1[1] + 1):
            for k in range(i0[2], i1[2] + 1):
                p = lo + Vector(((i + 0.5) * v, (j + 0.5) * v, (k + 0.5) * v))
                loc, nrm, _, d = tree.find_nearest(p)
                if loc is not None and (p - loc).dot(nrm) < 0:
                    M[i, j, k] = mi; P[i, j, k] = order
    bm.free()
# to the model's axes: x as is, y up (blender z), z to the front (blender -y)
M = M[:, ::-1, :].transpose(0, 2, 1).copy(); P = P[:, ::-1, :].transpose(0, 2, 1).copy()
X, Y, Z = M.shape
# ---------- pixel-art shading
filled = M > 0
def nb(a, dx, dy, dz, fill=0):
    r = np.full_like(a, fill); xs = slice(max(dx, 0), X + min(dx, 0)); ys = slice(max(dy, 0), Y + min(dy, 0)); zs = slice(max(dz, 0), Z + min(dz, 0))
    xd = slice(max(-dx, 0), X + min(-dx, 0)); yd = slice(max(-dy, 0), Y + min(-dy, 0)); zd = slice(max(-dz, 0), Z + min(-dz, 0))
    r[xd, yd, zd] = a[xs, ys, zs]; return r
T = np.ones(M.shape, np.int8)                                  # 0 light, 1 base, 2 shade, 3 deep
T[filled & (nb(M, 0, 1, 0) == 0)] = 0                          # open above: catches the light
T[filled & (nb(M, 0, -1, 0) == 0) & (nb(M, 0, 1, 0) > 0)] = 2  # open below: in shade
edge = np.zeros(M.shape, bool)                                 # a detail's outline on what it sits on
for d in ((1,0,0), (-1,0,0), (0,1,0), (0,-1,0), (0,0,1), (0,0,-1)):
    nm, npo = nb(M, *d), nb(P, *d)
    edge |= filled & (nm > 0) & (nm != M) & (npo > P)
T[edge] = 3
mail = M == NAMES.index('mail') + 1
T[mail & ~edge & ((np.indices(M.shape).sum(0) % 2) == 1)] = 2  # mail: rings in a checker
# a little grain on big plain areas
g = (np.indices(M.shape) * np.array([7, 3, 5])[:, None, None, None]).sum(0) % 17
T[filled & (T == 1) & (g == 0)] = 2
def ramp(rgb):
    return [tuple(min(255, int(c * f)) for c in rgb) for f in (1.22, 1.0, 0.78, 0.58)]
TEAM = [(255, 0, 255), (214, 0, 214), (168, 0, 168), (124, 0, 124)]
pal = []; C = np.zeros(M.shape, np.uint8)
for mi, name in enumerate(NAMES, 1):
    tones = TEAM if name == 'team' else ramp(MAT[name])
    for t in range(4):
        sel = (M == mi) & (T == t)
        if sel.any(): pal.append(tones[t]); C[sel] = len(pal)
data = b'VOXC' + struct.pack('<4i', X, Y, Z, len(pal)) + b''.join(bytes(p) for p in pal) + C.transpose(2, 1, 0).tobytes()
with open(out, 'wb') as f, gzip.GzipFile(fileobj=f, mode='wb', mtime=0) as gz: gz.write(data)
print('voxels', int(filled.sum()), 'dims', (X, Y, Z), 'colours', len(pal))
