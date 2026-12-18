#!/usr/bin/env python3
"""A Meshy model (GLB, flat-painted) turned into a low-poly unit for the game, with Blender (bpy) and
fast_simplification (pip install bpy fast-simplification).

Writes, in the same coordinates (the file's voxels: x across, y up, z to the front):
  OUT.vox.gz       the model in voxels HEIGHT tall (VOXC, see game/scripts/Detail/Sculpted.Imported.cs): the game
                   cuts it into limbs and draws it far away;
  OUT.msh.gz       the low-poly mesh, about TRIS triangles, one flat colour per triangle;
  OUT_lite.msh.gz  a lighter one, about TRIS * 0.4 triangles, for the middle distance.
MSHC: "MSHC", int32 triangle count, then per corner 3 float32 (position) and 4 bytes (R, G, B, A); A = 0 is the
owner's colour, R its shade. Colours are grouped into a small palette (magenta is the team's).

Usage: meshy-lowpoly.py MODEL.glb OUT [HEIGHT=64] [TRIS=3000] [COLOURS=12] [GLOW=rrggbb,...]
GLOW: colours that glow (an orb, eyes, a flame), each kept as a palette colour of its own; triangles painted
with one are written with A = 128, which the game draws lit (Surface.Glow).
NOTEAM=1 in the environment: no owner's colour (wild monsters), so red eyes and markings keep their own colour.
WARM=0.6 in the environment: bright oranges toned down as well as dark browns (the unit shader makes them red)."""
import sys, os, gzip, struct, colorsys, math
import numpy as np, bpy, bmesh, fast_simplification
from mathutils import Vector
from mathutils.bvhtree import BVHTree

src, out = sys.argv[1], sys.argv[2]
HEIGHT = int(sys.argv[3]) if len(sys.argv) > 3 else 64
TRIS = int(sys.argv[4]) if len(sys.argv) > 4 else 3000
COLOURS = int(sys.argv[5]) if len(sys.argv) > 5 else 12
GLOW = [tuple(int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)) for h in sys.argv[6].split(',')] if len(sys.argv) > 6 and sys.argv[6] else []

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)
obj = [o for o in bpy.context.scene.objects if o.type == 'MESH'][0]
bpy.context.view_layer.objects.active = obj; obj.select_set(True)
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
img = [n.image for n in obj.active_material.node_tree.nodes if n.type == 'TEX_IMAGE'][0]
W, H = img.size; px = np.array(img.pixels[:], np.float32).reshape(H, W, 4)[..., :3]
bm0 = bmesh.new(); bm0.from_mesh(obj.data); bmesh.ops.triangulate(bm0, faces=bm0.faces[:]); bm0.faces.ensure_lookup_table()
uvl = bm0.loops.layers.uv.active; tree = BVHTree.FromBMesh(bm0)

def colour_at(p):
    """The texture's colour on the original model nearest point p."""
    loc, nrm, idx, d = tree.find_nearest(p)
    f = bm0.faces[idx]; a, b, c = (l.vert.co for l in f.loops)
    v0, v1, v2 = b - a, c - a, loc - a
    d00, d01, d11, d20, d21 = v0.dot(v0), v0.dot(v1), v1.dot(v1), v2.dot(v0), v2.dot(v1)
    den = d00 * d11 - d01 * d01 or 1e-12
    w1 = (d11 * d20 - d01 * d21) / den; w2 = (d00 * d21 - d01 * d20) / den; w0 = 1 - w1 - w2
    uv = f.loops[0][uvl].uv * w0 + f.loops[1][uvl].uv * w1 + f.loops[2][uvl].uv * w2
    return px[min(H - 1, max(0, int(uv.y * H))), min(W - 1, max(0, int(uv.x * W)))]

# The palette: the owner's colour (1: magenta, the crimson Meshy sometimes paints for it) and the model's own
# colours, grouped into a few (k-means over the texture where the surface uses it).
NOTEAM = os.environ.get('NOTEAM') == '1'
WARM = float(os.environ.get('WARM', '0'))
def team(rgb):
    if NOTEAM: return False
    h, s, v = colorsys.rgb_to_hsv(*rgb)
    return s > 0.45 and v > 0.25 and (h > 0.86 or h < 0.012)
rng = np.random.default_rng(1)
sample = []
for idx in rng.integers(0, len(bm0.faces), 6000):
    f = bm0.faces[int(idx)]; w = rng.dirichlet((1, 1, 1))
    c = colour_at(sum((l.vert.co * float(w[k]) for k, l in enumerate(f.loops)), Vector()))
    if not team(c): sample.append(c)
sample = np.array(sample, np.float32)
K = min(COLOURS, len(sample))
cent = sample[rng.choice(len(sample), K, replace=False)]
for _ in range(25):
    lab = ((sample[:, None] - cent[None]) ** 2).sum(-1).argmin(1)
    cent = np.array([sample[lab == k].mean(0) if (lab == k).any() else cent[k] for k in range(K)])
# The glowing colours as palette colours of their own, so a small orb is not lost in a bigger group.
cent = np.concatenate([cent, np.array(GLOW, np.float32).reshape(-1, 3)])
LIT = set(range(K + 2, K + 2 + len(GLOW)))
PAL = {1: None}
def tame(c):
    """Browns toned down: the game's unit shader makes strong colours richer still, and leather and chestnut
    horses would come out red."""
    h, s, v = colorsys.rgb_to_hsv(*(min(1, max(0, x)) for x in c))
    if h < 0.11 and s > 0.45 and v < 0.75: s *= 0.72
    # WARM=f: bright oranges toned down too (by f), for coats that must read brown or tan rather than red (a deer, a gnoll).
    if WARM and h < 0.09 and s > 0.45: s *= WARM
    return colorsys.hsv_to_rgb(h, s, v)
for k in range(len(cent)): PAL[k + 2] = tuple(int(round(x * 255)) for x in (cent[k] if k + 2 in LIT else tame(cent[k])))
def cls(rgb):
    if team(rgb): return 1
    # A bright colour near a glowing one glows: Meshy paints an orb or eyes a little off the colour asked for.
    for k, gc in enumerate(GLOW):
        h, s_, v = colorsys.rgb_to_hsv(*(min(1, max(0, x)) for x in rgb))
        if v > 0.55 and s_ > 0.35 and ((np.asarray(rgb) - np.asarray(gc)) ** 2).sum() < 0.12: return K + 2 + k
    return int(((cent - np.asarray(rgb, np.float32)) ** 2).sum(-1).argmin()) + 2

V = np.array([v.co[:] for v in bm0.verts]); F = np.array([[l.vert.index for l in f.loops] for f in bm0.faces])
lo, hi = V.min(0), V.max(0)
vs = (hi[2] - lo[2]) / (HEIGHT - 0.5)                          # metres (Blender units) per voxel
N = [int(math.ceil((hi[i] - lo[i]) / vs)) + 1 for i in range(3)]
def to_file(p):
    """Blender (x, y back, z up) to the file's voxels (x, y up, z to the front)."""
    p = np.asarray(p)
    return np.stack([(p[..., 0] - lo[0]) / vs, (p[..., 2] - lo[2]) / vs, N[1] - (p[..., 1] - lo[1]) / vs], -1)

# ---- voxels: inside the closed surface, coloured from the texture nearest
X, Y, Z = N[0], N[2], N[1]
cells = np.zeros((X, Y, Z), np.uint8)
for i in range(N[0]):
    for j in range(N[1]):
        for k in range(N[2]):
            p = Vector((lo[0] + (i + 0.5) * vs, lo[1] + (j + 0.5) * vs, lo[2] + (k + 0.5) * vs))
            loc, nrm, idx, d = tree.find_nearest(p)
            if loc is not None and (p - loc).dot(nrm) < 0 and d < 3 * vs:
                cells[i, k, N[1] - 1 - j] = cls(colour_at(p))
VOXPAL = [(255, 0, 255) if PAL[c] is None else PAL[c] for c in range(1, len(PAL) + 1)]
data = b'VOXC' + struct.pack('<4i', X, Y, Z, len(VOXPAL)) + b''.join(bytes(c) for c in VOXPAL) + cells.transpose(2, 1, 0).tobytes()
with open(out + '.vox.gz', 'wb') as fh, gzip.GzipFile(fileobj=fh, mode='wb', mtime=0) as g: g.write(data)
print('voxels', int((cells > 0).sum()), (X, Y, Z))

# ---- low-poly meshes: the shape cut down (welded first, so seams do not stop it), a flat colour per triangle
w = bmesh.new(); w.from_mesh(obj.data); bmesh.ops.remove_doubles(w, verts=w.verts[:], dist=1e-5)
bmesh.ops.triangulate(w, faces=w.faces[:])
WV = np.array([v.co[:] for v in w.verts], np.float32); WF = np.array([[v.index for v in f.verts] for f in w.faces], np.int32)
def write(target, path):
    v2, f2 = fast_simplification.simplify(WV, WF, target_reduction=1 - target / len(WF), agg=7)
    tri = v2[f2]
    cl = np.array([cls(colour_at(Vector(t.mean(0)))) for t in tri])
    # a triangle whose neighbours (sharing an edge) all disagree takes theirs: no lone specks
    edges = {}
    for t, f in enumerate(f2):
        for a, b in ((f[0], f[1]), (f[1], f[2]), (f[2], f[0])): edges.setdefault((min(a, b), max(a, b)), []).append(t)
    nb = [[] for _ in f2]
    for ts in edges.values():
        for a in ts:
            nb[a] += [b for b in ts if b != a]
    for t in range(len(f2)):
        ns = [cl[n] for n in nb[t]]
        if ns and cl[t] not in ns: cl[t] = max(set(ns), key=ns.count)
    pos = to_file(tri).astype(np.float32)                      # (n, 3, 3)
    body = bytearray(b'MSHC' + struct.pack('<i', len(tri)))
    for t in range(len(tri)):
        c = PAL[cl[t]]
        rgba = bytes((215, 0, 0, 0)) if c is None else bytes((*c, 128 if cl[t] in LIT else 255))
        for k in range(3): body += pos[t, k].tobytes() + rgba
    with open(path, 'wb') as fh, gzip.GzipFile(fileobj=fh, mode='wb', mtime=0) as g: g.write(bytes(body))
    print(path, len(tri), 'triangles', np.bincount(cl, minlength=len(PAL) + 1)[1:])
write(TRIS, out + '.msh.gz')
write(int(TRIS * 0.4), out + '_lite.msh.gz')
