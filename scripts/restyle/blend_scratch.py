"""A knight modelled from scratch in Blender (bpy): simple shapes, each with its own flat colour, joined, then
remeshed into blocks (voxels) and each block face coloured from the nearest part. Faces -Y (glTF +Z).
Usage: python3 blend_scratch.py OUT_DIR R,G,B [octree depth]"""
import sys, math, bpy, bmesh
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
outdir, team = sys.argv[1], tuple(int(v) / 255 for v in sys.argv[2].split(','))
depth = int(sys.argv[3]) if len(sys.argv) > 3 else 6
bpy.ops.wm.read_factory_settings(use_empty=True)
STEEL, STEEL_D, STEEL_L = (0.62, 0.66, 0.74), (0.40, 0.43, 0.52), (0.80, 0.83, 0.88)
GOLD, LEATHER, DARK, CREAM = (0.90, 0.66, 0.16), (0.42, 0.26, 0.14), (0.10, 0.09, 0.13), (0.92, 0.86, 0.72)
parts = []   # (object, colour)
def add(o, col): parts.append((o, col)); return o
def box(x0, y0, z0, x1, y1, z1, col, bevel=0.0):
    bpy.ops.mesh.primitive_cube_add(location=((x0+x1)/2, (y0+y1)/2, (z0+z1)/2))
    o = bpy.context.object; o.scale = ((x1-x0)/2, (y1-y0)/2, (z1-z0)/2)
    bpy.ops.object.transform_apply(scale=True)
    if bevel:
        m = o.modifiers.new('b', 'BEVEL'); m.width = bevel; m.segments = 2
        bpy.ops.object.modifier_apply(modifier='b')
    return add(o, col)
def ball(x, y, z, rx, ry, rz, col):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=16, ring_count=8, location=(x, y, z))
    o = bpy.context.object; o.scale = (rx, ry, rz); bpy.ops.object.transform_apply(scale=True); return add(o, col)
def cyl(x, y, z, r, h, col, rot=None, verts=16, r2=None):
    if r2 is None: bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=r, depth=h, location=(x, y, z))
    else: bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r, radius2=r2, depth=h, location=(x, y, z))
    o = bpy.context.object
    if rot: o.rotation_euler = rot; bpy.ops.object.transform_apply(rotation=True)
    return add(o, col)
def prism(pts, y0, y1, col):
    """An outline in x,z pushed out along y (the shield)."""
    me = bpy.data.meshes.new('p'); bm = bmesh.new()
    f = [bm.verts.new((x, y0, z)) for x, z in pts]; b = [bm.verts.new((x, y1, z)) for x, z in pts]
    bm.faces.new(f); bm.faces.new(b[::-1]); n = len(pts)
    for i in range(n): bm.faces.new((f[i], f[(i+1) % n], b[(i+1) % n], b[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:]); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new('p', me); bpy.context.scene.collection.objects.link(o); return add(o, col)

# --- legs and boots (chunky, short: heroic toy proportions)
for s in (-1, 1):
    box(s*5.5-3.2, -4.5, 0, s*5.5+3.2, 3.5, 4.5, STEEL_D, 0.8)            # sabaton
    box(s*5.5-2.8, -2.8, 4, s*5.5+2.8, 2.8, 13, STEEL, 0.6)               # greave
    ball(s*5.5, -2.6, 10, 2.4, 1.6, 2.0, STEEL_L)                        # knee cop
    box(s*5.5-3.0, -3.0, 12, s*5.5+3.0, 3.0, 19, STEEL_D, 0.5)            # thigh
# --- skirt of plates, belt, torso
box(-9.5, -5.5, 15, 9.5, 5.5, 21, STEEL, 0.8)
box(-9.8, -5.8, 20, 9.8, 5.8, 23, LEATHER, 0.4)
box(-2.0, -6.6, 20.3, 2.0, -5.6, 22.7, GOLD)                             # buckle
box(-9.0, -5.5, 22, 9.0, 5.5, 34, STEEL, 1.2)
ball(0, -3.0, 29, 8.2, 3.6, 6.5, STEEL_L)                                # breastplate
# --- tabard: team cloth front and back with a gold edge and a cream cross
box(-4.6, -7.6, 6, 4.6, -6.0, 31, GOLD)
box(-3.8, -8.0, 7, 3.8, -6.6, 30.4, team)
box(-0.8, -8.4, 18, 0.8, -7.8, 28, CREAM); box(-3.0, -8.4, 24.2, 3.0, -7.8, 25.8, CREAM)
box(-4.0, 5.6, 8, 4.0, 6.8, 30, team)
# --- cape hanging from the shoulders, flaring
prism([(-10, 35), (10, 35), (12, 2), (-12, 2)], 6.4, 8.4, team)
box(-10.5, 5.0, 33, 10.5, 8.0, 36, GOLD, 0.4)                            # clasp bar
# --- pauldrons, big and layered, with gold rims
for s in (-1, 1):
    ball(s*11, 0, 33, 6.2, 6.0, 4.6, STEEL)
    cyl(s*11, 0, 30.2, 6.0, 1.4, GOLD, verts=20)
    ball(s*11.6, 0, 29, 5.2, 5.0, 3.2, STEEL_D)
    box(s*11-2.6, -2.6, 16, s*11+2.6, 2.6, 28, STEEL_D, 0.6)             # arm
    box(s*11-3.0, -3.0, 13, s*11+3.0, 3.0, 17.5, STEEL, 0.8)             # gauntlet
# --- head: a big bucket helm with a visor slit, breaths, a gold cross and crown band, a team plume
box(-5.8, -5.8, 34, 5.8, 5.8, 47, STEEL, 1.2)
box(-6.2, -6.2, 46, 6.2, 6.2, 48.2, GOLD, 0.4)                           # crown band
box(-6.2, -6.2, 34, 6.2, 6.2, 35.6, GOLD, 0.3)                           # neck rim
box(-4.8, -6.6, 40.2, 4.8, -5.2, 41.8, DARK)                             # visor slit
for x in (-3.0, -1.2, 1.2, 3.0): box(x-0.4, -6.6, 36.6, x+0.4, -5.2, 38.6, DARK)   # breaths
box(-0.7, -6.9, 35.6, 0.7, -5.9, 46, GOLD)                               # nose cross, upright
box(-5.0, -6.9, 42.4, 5.0, -5.9, 43.6, GOLD)                             # brow
cyl(0, 0, 49.5, 1.2, 3.0, GOLD)                                          # plume holder
for k in range(9):                                                       # plume sweeping back
    t = k / 8; ball(0, 1 + t*10, 51 + 6*math.sin(t*2.6) - t*4, 3.4 - t*1.2, 3.0, 3.0 - t*0.8, team)
# --- kite shield on the left arm (viewer's right), team face, gold rim, cream cross
sh = [(-6, 12), (6, 12), (6.5, 4), (0, -9), (-6.5, 4)]
def shield(pts, y0, y1, col, inset=0.0):
    c = [(x*(1-inset), z*(1-inset)) for x, z in pts]
    return prism([(16.5 + x, 21 + z) for x, z in c], y0, y1, col)
shield(sh, -6.0, -3.4, GOLD); shield(sh, -6.6, -5.0, team, 0.14)
box(16.5-0.9, -7.0, 13, 16.5+0.9, -6.4, 30, CREAM); box(16.5-4.5, -7.0, 23.6, 16.5+4.5, -6.4, 25.4, CREAM)
# --- sword in the right hand (viewer's left): held point-down in front
box(-11.6, -7.5, -0.5, -10.4, -6.3, 14, STEEL_L)                         # blade
box(-14.5, -7.9, 14, -7.5, -5.9, 15.6, GOLD)                             # crossguard
box(-11.5, -7.4, 15.6, -10.5, -6.4, 19, LEATHER)                         # grip
ball(-11, -6.9, 19.8, 1.2, 1.2, 1.2, GOLD)                               # pommel

# Shift so the soles stand on z = 0, then: a flat-colour low-poly copy and a voxel copy.
src = []
for o, col in parts:
    o.data.attributes.new('part', 'INT', 'FACE')
    src.append((o, col))
cols = [c for _, c in src]
for i, (o, c) in enumerate(src):
    for a in o.data.attributes['part'].data: a.value = i
bpy.ops.object.select_all(action='DESELECT')
for o, _ in src: o.select_set(True)
bpy.context.view_layer.objects.active = src[0][0]; bpy.ops.object.join()
whole = bpy.context.object; whole.name = 'knight'
bpy.ops.object.location_clear()
minz = min(v.co.z for v in whole.data.vertices)
for v in whole.data.vertices: v.co.z -= minz
bm0 = bmesh.new(); bm0.from_mesh(whole.data); bm0.faces.ensure_lookup_table()
play = bm0.faces.layers.int.get('part'); tree = BVHTree.FromBMesh(bm0)
def paint(o, name, grain):
    bm = bmesh.new(); bm.from_mesh(o.data)
    while len(o.data.color_attributes): o.data.color_attributes.remove(o.data.color_attributes[0])
    lay = bm.loops.layers.color.new('Col')
    for f in bm.faces:
        c = f.calc_center_median()
        # look in from just outside the face: the first part met is the outermost (parts overlap inside)
        if grain:
            hit = tree.ray_cast(c + f.normal * 2.5, -f.normal, 5.0)
            idx = hit[2] if hit[0] is not None else tree.find_nearest(c)[2]
        else:   # the shapes themselves: the part the face sits on
            idx = tree.find_nearest(c + f.normal * 0.05)[2]
        col = cols[bm0.faces[idx][play]]
        if grain:   # a faint checker of light and shade between neighbouring blocks, so the voxels read
            k = (math.floor(c.x) + math.floor(c.y) * 3 + math.floor(c.z) * 5) % 7
            m = 1.06 if k == 0 else 0.94 if k == 3 else 1.0
            col = tuple(min(1, v * m) for v in col)
        for l in f.loops: l[lay] = (*col, 1)
    bm.to_mesh(o.data); bm.free()
    o.data.color_attributes.active_color = o.data.color_attributes['Col']
    for p in o.data.polygons: p.use_smooth = False
    bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o
    bpy.ops.export_scene.gltf(filepath=f'{outdir}/{name}.glb', use_selection=True, export_materials='NONE', export_vertex_color='ACTIVE')
    print(name, len(o.data.polygons), 'faces')
vox = whole.copy(); vox.data = whole.data.copy(); bpy.context.scene.collection.objects.link(vox)
m = vox.modifiers.new('rem', 'REMESH'); m.mode = 'BLOCKS'; m.octree_depth = depth; m.scale = 0.99; m.use_remove_disconnected = False
bpy.context.view_layer.objects.active = vox; bpy.ops.object.modifier_apply(modifier='rem')
paint(vox, f'scratch_voxel_d{depth}', True)
paint(whole, 'scratch_shapes', False)
