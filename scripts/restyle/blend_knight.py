"""Blender (bpy) pass on Meshy's flat-painted knight: a low-poly cut (Decimate) and a voxel cut (Remesh, blocks),
each face coloured from the original's texture at the nearest point, snapped to a small palette (magenta = team)."""
import sys, colorsys, bpy, bmesh, numpy as np
from mathutils.bvhtree import BVHTree
src, outdir, team = sys.argv[1], sys.argv[2], tuple(int(v) for v in sys.argv[3].split(','))
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)
obj = [o for o in bpy.context.scene.objects if o.type == 'MESH'][0]
bpy.context.view_layer.objects.active = obj; obj.select_set(True)
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
me = obj.data
img = [n.image for n in obj.active_material.node_tree.nodes if n.type == 'TEX_IMAGE'][0]
W, H = img.size; px = np.array(img.pixels[:], np.float32).reshape(H, W, 4)[..., :3]
# the original, for looking colours up
bm0 = bmesh.new(); bm0.from_mesh(me); bmesh.ops.triangulate(bm0, faces=bm0.faces[:]); bm0.faces.ensure_lookup_table()
uvl = bm0.loops.layers.uv.active; tree = BVHTree.FromBMesh(bm0)
PAL = {1: team, 2: (222,164,38), 3: (110,70,40), 4: (150,158,176), 5: (96,104,122), 6: (226,210,176), 7: (30,28,36)}
def cls(rgb):
    h, s, v = colorsys.rgb_to_hsv(*rgb)
    if h > 0.85 and s > 0.4: return 1
    if 0.07 < h < 0.16 and s > 0.4 and v > 0.80: return 2
    if 0.07 < h < 0.16 and s > 0.4: return 3
    if 0.07 < h < 0.16: return 6
    if v >= 0.62: return 4
    if v >= 0.33: return 5
    return 7
def colour_at(p):
    loc, nrm, idx, d = tree.find_nearest(p)
    f = bm0.faces[idx]; a, b, c = (l.vert.co for l in f.loops)
    # barycentric weights of loc in the triangle
    v0, v1, v2 = b - a, c - a, loc - a
    d00, d01, d11, d20, d21 = v0.dot(v0), v0.dot(v1), v1.dot(v1), v2.dot(v0), v2.dot(v1)
    den = d00 * d11 - d01 * d01 or 1e-12
    w1 = (d11 * d20 - d01 * d21) / den; w2 = (d00 * d21 - d01 * d20) / den; w0 = 1 - w1 - w2
    uv = f.loops[0][uvl].uv * w0 + f.loops[1][uvl].uv * w1 + f.loops[2][uvl].uv * w2
    x = min(W - 1, max(0, int(uv.x * W))); y = min(H - 1, max(0, int(uv.y * H)))
    return px[y, x]   # byte images come back as stored (sRGB)
def paint(o, name):
    bm = bmesh.new(); bm.from_mesh(o.data); bm.faces.ensure_lookup_table()
    cl = [cls(colour_at(f.calc_center_median())) for f in bm.faces]
    # a face whose neighbours all disagree takes theirs
    for f in bm.faces:
        ns = [cl[g.index] for e in f.edges for g in e.link_faces if g is not f]
        if ns and cl[f.index] not in ns: cl[f.index] = max(set(ns), key=ns.count)
    lay = bm.loops.layers.color.new('Col')
    for f in bm.faces:
        r, g, b = (v / 255 for v in PAL[cl[f.index]])
        for l in f.loops: l[lay] = (r, g, b, 1)   # sRGB values: the game reads vertex colours as sRGB
    bm.to_mesh(o.data); bm.free()
    o.data.color_attributes.active_color = o.data.color_attributes['Col']; o.data.color_attributes.render_color_index = o.data.color_attributes.active_color_index
    o.data.materials.clear()
    for p in o.data.polygons: p.use_smooth = False
    bpy.ops.object.select_all(action='DESELECT'); o.select_set(True)
    bpy.ops.export_scene.gltf(filepath=f'{outdir}/{name}.glb', use_selection=True, export_materials='NONE', export_vertex_color='ACTIVE')
    print(name, len(o.data.polygons), 'faces', np.bincount(cl, minlength=8)[1:])
def copy(name):
    o = obj.copy(); o.data = obj.data.copy(); o.name = name; bpy.context.scene.collection.objects.link(o); return o
size = max(obj.dimensions)
# low-poly shapes cut elsewhere (fast_simplification keeps the outline cleaner than Decimate), painted here
for path in sys.argv[4:]:
    before = set(bpy.context.scene.objects)
    bpy.ops.import_scene.gltf(filepath=path)
    o = [x for x in bpy.context.scene.objects if x not in before and x.type == 'MESH'][0]
    bpy.context.view_layer.objects.active = o; o.select_set(True); bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    while len(o.data.color_attributes): o.data.color_attributes.remove(o.data.color_attributes[0])
    paint(o, path.rsplit('/', 1)[1][:-4] + '_blender')
for depth, name in ((6, 'knight_voxel'),):
    o = copy(name); m = o.modifiers.new('rem', 'REMESH'); m.mode = 'BLOCKS'; m.octree_depth = depth; m.use_remove_disconnected = False; m.scale = 0.9
    bpy.context.view_layer.objects.active = o; bpy.ops.object.modifier_apply(modifier='rem'); paint(o, name)
