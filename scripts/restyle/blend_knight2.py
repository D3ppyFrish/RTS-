"""The knight, modelled from scratch in Blender (bpy) and voxelised there into the game's VOXC format
(game/scripts/Detail/Sculpted.Imported.cs), in flat colours (the game's lighting shades them), mail in a checker. Magenta tones are drawn in
the owner's colour. Faces -Y in Blender (+z in the model).
Usage: python3 blend_knight2.py OUT.vox.gz [HEIGHT=64] [preview.png]"""
import sys, math, gzip, struct, bpy, bmesh, numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
out = sys.argv[1]; HEIGHT = int(sys.argv[2]) if len(sys.argv) > 2 else 64
bpy.ops.wm.read_factory_settings(use_empty=True)

# materials: base colour; tones made from it (highlight, base, shade, deep)
MAT = {'steel': (112, 120, 140), 'steel_l': (150, 158, 178), 'steel_d': (74, 80, 98), 'mail': (92, 98, 112),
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

def dagged(x0, x1, top, bottom, teeth, depth):
    """An outline from x0 to x1, top to bottom, its lower edge cut into `teeth` points (dagged cloth)."""
    pts = [(x0, top), (x1, top)]
    w = (x1 - x0) / teeth
    for t in range(teeth, 0, -1):
        pts += [(x0 + t * w, bottom), (x0 + (t - 0.5) * w, bottom + depth)]
    pts.append((x0, bottom)); return pts
def spike(p, d, r, length, mat='steel_l'):
    d = Vector(d).normalized(); rod(Vector(p), Vector(p) + d * length, r, mat, r1=0.15)

# ---------- legs: a wide stance, mail thighs under layered tassets, heavy greaves, spiked knees, big sabatons
for s_ in (-1, 1):
    x = s_ * 6.0
    box(x-3.3, -3.1, 12.5, x+3.3, 3.1, 20, 'mail', 0.5)
    box(x-3.1, -3.1, 4, x+3.1, 3.1, 13, 'steel', 0.6)
    box(x-0.5, -3.6, 5, x+0.5, -2.9, 11.5, 'steel_l')                                   # greave ridge
    ball(x, -2.8, 12.6, 2.9, 2.0, 2.4, 'steel_l'); rod((x, -3.0, 13.6), (x, -3.0, 11.6), 3.0, 'gold')
    spike((x, -4.4, 12.6), (0, -1, 0.25), 0.9, 2.6)                                     # knee spike
    box(x-3.5, -6.2, 0, x+3.5, 3.6, 4.6, 'steel_d', 0.9)                                # sabaton
    box(x-3.5, -6.4, 0, x+3.5, -4.8, 2.6, 'gold', 0.4)                                  # toe cap
    box(x-3.6, -3.3, 3.8, x+3.6, 3.3, 5.2, 'gold', 0.3)                                 # ankle cuff
# ---------- hips: mail skirt, two rows of tassets, a heavy belt
box(-10.0, -5.6, 13, 10.0, 5.6, 22, 'mail', 0.8)
for s_ in (-1, 1):
    box(s_*7-3.6, -6.3, 17.5, s_*7+3.6, -4.8, 22, 'steel', 0.4)
    box(s_*7.4-3.4, -6.7, 14.0, s_*7.4+3.4, -5.2, 18.2, 'steel', 0.4)
    box(s_*7.4-3.4, -6.9, 14.0, s_*7.4+3.4, -6.2, 14.9, 'paint:gold')
box(-10.4, -6.2, 20.6, 10.4, 6.2, 23.6, 'leather', 0.4)
box(-2.2, -7.0, 20.4, 2.2, -6.0, 23.8, 'gold', 0.3); box(-1.0, -7.3, 21.4, 1.0, -6.8, 22.8, 'dark')
# ---------- torso: a V of plate, broad chest over a narrow waist, a ridged breastplate, a layered gorget
box(-8.4, -5.6, 22, 8.4, 5.6, 29, 'steel', 1.0)
box(-10.6, -6.2, 27, 10.6, 6.2, 36.5, 'steel', 1.4)
ball(0, -3.6, 31, 9.2, 3.8, 6.4, 'steel_l')
box(-0.6, -7.6, 25.5, 0.6, -6.4, 35, 'steel_l')                                          # ridge
rod((0, 0, 35.5), (0, 0, 37.4), 6.6, 'steel'); rod((0, 0, 37.0), (0, 0, 38.6), 5.8, 'steel_l')
rod((0, 0, 36.9), (0, 0, 37.5), 6.7, 'gold')
# ---------- tabard: team cloth with a dagged hem, a gold edge, a cream cross; the back panel; a dagged cape
prism(dagged(-5.4, 5.4, 33.5, 5.0, 3, 2.6), -8.3, -6.5, 'gold')
prism(dagged(-4.6, 4.6, 33.0, 5.8, 3, 2.4), -8.7, -7.3, 'team')
box(-1.2, -9.2, 14.0, 1.2, -8.4, 30.0, 'cream'); box(-4.0, -9.2, 23.0, 4.0, -8.4, 25.6, 'cream')
prism(dagged(-4.6, 4.6, 33.0, 6.0, 3, 2.4), 6.2, 7.4, 'team')
prism(dagged(-12.0, 12.0, 37.5, 2.0, 6, 3.0), 7.0, 9.0, 'team')
box(-12.0, 5.6, 35.4, 12.0, 8.8, 38.0, 'gold', 0.4)
for s_ in (-1, 1): ball(s_*9, -0.5, 37.6, 1.9, 1.9, 1.9, 'gold')                          # clasps
# ---------- pauldrons: big, three lames deep, gold-rimmed, a raised guard by the neck, spikes on top
for s_ in (-1, 1):
    x = s_ * 12.6
    ball(x, 0, 35.2, 7.6, 7.2, 5.2, 'steel'); ball(x + s_*0.6, 0, 38.6, 4.4, 4.2, 2.0, 'steel_l')
    rod((x, 0, 31.4), (x, 0, 32.8), 7.4, 'gold')
    ball(x + s_*0.8, 0, 30.2, 6.6, 6.4, 3.4, 'steel_d'); rod((x + s_*0.8, 0, 27.6), (x + s_*0.8, 0, 28.8), 6.4, 'gold')
    ball(x + s_*1.2, 0, 26.6, 5.4, 5.4, 2.8, 'steel'); rod((x + s_*1.2, 0, 24.6), (x + s_*1.2, 0, 25.6), 5.3, 'gold')
    box(s_*8.0 - 0.9, -5.0, 36.5, s_*8.0 + 0.9, 5.0, 42.5, 'steel', 0.4)                 # haute-piece by the neck
    box(s_*8.0 - 1.0, -5.1, 42.0, s_*8.0 + 1.0, 5.1, 43.0, 'gold')
    for k, (dy, up) in enumerate(((-3.6, 1.0), (0.0, 1.2), (3.6, 1.0))):
        spike((x + s_*2.6, dy, 39.4), (s_*0.55, 0, up), 1.3, 4.4)                       # spikes
    for dx in (-3.6, 0, 3.6): ball(x + dx, -7.0, 34.4, 0.8, 0.7, 0.8, 'gold')              # rivets
# ---------- arms: heavy, forearms reaching forward to the fists (the game raises the shield arm and swings the sword arm)
for s_ in (-1, 1):
    x = s_ * 13.0
    rod((x, 0, 30), (x, -0.6, 22), 2.9, 'steel_d', sq=True)
    ball(x, -0.6, 22, 3.1, 3.1, 3.1, 'steel'); spike((x, 2.0, 22), (s_*0.3, 1, 0), 0.9, 2.6)   # elbow cop and spike
    rod((x, -0.6, 22), (x, -6.6, 17.0), 2.7, 'steel', sq=True)
    rod((x, -3.8, 19.8), (x, -5.4, 18.5), 3.6, 'gold', r1=3.0)                         # flared gauntlet cuff
    box(x - 2.5, -9.6, 14.2, x + 2.5, -6.0, 18.6, 'steel_d', 0.5)                       # fist
    for dz in (15.2, 17.4): box(x - 2.6, -10.2, dz - 0.4, x + 2.6, -9.4, dz + 0.4, 'steel_l')   # knuckle plates
# ---------- a greatsword upright in the right fist (viewer's left), square to the grid
sx, sy = -13.0, -7.8
box(sx - 1.1, sy - 1.1, 9.6, sx + 1.1, sy + 1.1, 11.8, 'gold')                           # pommel
box(sx - 0.8, sy - 0.8, 11.8, sx + 0.8, sy + 0.8, 19.6, 'leather')                       # grip
box(sx - 5.4, sy - 1.1, 19.6, sx + 5.4, sy + 1.1, 21.4, 'gold')                          # crossguard
box(sx - 5.8, sy - 1.2, 21.0, sx - 4.4, sy + 1.2, 22.4, 'gold'); box(sx + 4.4, sy - 1.2, 21.0, sx + 5.8, sy + 1.2, 22.4, 'gold')
box(sx - 1.2, sy - 1.2, 19.2, sx + 1.2, sy + 1.2, 22.0, 'gold')
box(sx - 1.6, sy - 0.6, 21.4, sx + 1.6, sy + 0.6, 44.0, 'steel_l')                       # blade
box(sx - 1.0, sy - 0.6, 44.0, sx + 1.0, sy + 0.6, 46.2, 'steel_l')
box(sx - 0.4, sy - 0.6, 46.2, sx + 0.4, sy + 0.6, 47.6, 'steel_l')
box(sx - 0.4, sy - 0.8, 23.0, sx + 0.4, sy + 0.8, 41.0, 'paint:steel')                   # fuller
# ---------- a big kite shield on the left fist (viewer's right), square to the front, clear of the body
at = (19.2, -12.6, 18.0)   # its inner edge past the body's width, so the game's limb cut keeps it whole with the arm
sh = [(-6.6, 12.5), (6.6, 12.5), (7.0, 3.5), (0, -12.5), (-7.0, 3.5)]
inset = [(x * 0.82, z * 0.84 + 0.4) for x, z in sh]
prism(sh, 0.0, 2.4, 'gold', at)
prism(inset, -1.0, 1.8, 'team', at)
prism([(-1.2, 10.0), (1.2, 10.0), (1.2, -8.8), (-1.2, -8.8)], -2.0, -0.8, 'cream', at)
prism([(-5.2, 5.8), (5.2, 5.8), (5.2, 3.4), (-5.2, 3.4)], -2.0, -0.8, 'cream', at)
ball(at[0], at[1] - 2.2, at[2] + 4.6, 1.8, 1.2, 1.8, 'gold')                             # boss
for px, pz in ((-5.6, 11.4), (5.6, 11.4), (-6.2, 4.0), (6.2, 4.0), (-3.2, -4.6), (3.2, -4.6), (0, -10.2)):
    ball(at[0] + px, at[1] - 0.6, at[2] + pz, 0.8, 0.8, 0.8, 'steel_l')                 # studs on the rim
box(13.0, -11.0, 15.2, 18.0, -9.6, 17.6, 'leather')                                      # grip to the shield
# ---------- head: a tall great helm with a ridged crest, a T visor framed in gold, a big sweeping plume
rod((0, 0, 37.5), (0, 0, 48.0), 6.2, 'steel')
ball(0, 0, 48.0, 6.2, 6.2, 3.4, 'steel')
rod((0, 0, 37.5), (0, 0, 39.0), 6.6, 'gold'); rod((0, 0, 47.2), (0, 0, 48.4), 6.4, 'gold')
box(-0.8, -6.8, 45.5, 0.8, 4.0, 52.4, 'steel_l')                                         # ridge over the crown
box(-0.9, -6.9, 51.6, 0.9, 4.1, 52.6, 'gold')
box(-5.8, -7.0, 42.0, 5.8, -4.4, 44.8, 'paint:gold')                                     # the T's frame
box(-1.9, -7.0, 38.6, 1.9, -4.4, 44.8, 'paint:gold')
box(-4.8, -7.0, 42.8, 4.8, -4.6, 44.0, 'cut'); box(-4.8, -4.8, 42.8, 4.8, -3.8, 44.0, 'dark')   # the T, cut in
box(-0.9, -7.0, 38.8, 0.9, -4.6, 44.0, 'cut'); box(-0.9, -4.8, 38.8, 0.9, -3.8, 44.0, 'dark')
for s_ in (-1, 1):
    for z in (39.4, 40.8): box(s_*3.6 - 0.4, -7.0, z - 0.35, s_*3.6 + 0.4, -5.0, z + 0.35, 'cut')   # breaths
    ball(s_ * 6.1, 0, 43, 0.9, 1.0, 0.9, 'gold')                                          # side rivets
rod((0, 3.0, 50.0), (0, 4.6, 53.5), 1.3, 'gold')                                          # plume holder, at the back
for k in range(13):
    t = k / 12; ball(0, 4.6 + t * 12, 54.5 + 4.5 * math.sin(t * 2.4) - t * 9, 3.6 - t * 1.6, 3.4 - t * 0.8, 3.2 - t * 1.2, 'team')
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
    mode = 'cut' if mat == 'cut' else 'paint' if mat.startswith('paint:') else 'add'
    mi = 0 if mode == 'cut' else NAMES.index(mat.split(':')[-1]) + 1
    for i in range(i0[0], i1[0] + 1):
        for j in range(i0[1], i1[1] + 1):
            for k in range(i0[2], i1[2] + 1):
                p = lo + Vector(((i + 0.5) * v, (j + 0.5) * v, (k + 0.5) * v))
                loc, nrm, _, d = tree.find_nearest(p)
                if loc is not None and (p - loc).dot(nrm) < 0 and (mode != 'paint' or M[i, j, k] > 0):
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
# Flat colours: the game's own lighting gives the light and shade. Only mail keeps a pattern, its rings in a checker.
T = np.ones(M.shape, np.int8)
mail = M == NAMES.index('mail') + 1
T[mail & ((np.indices(M.shape).sum(0) % 2) == 1)] = 2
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
