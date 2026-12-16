"""Meshy GLB -> low-poly, flat-shaded GLB with one flat colour per face (magenta kept as team colour)."""
import sys, colorsys, numpy as np, trimesh, fast_simplification
src, out, target = sys.argv[1], sys.argv[2], int(sys.argv[3])
m = trimesh.load(src, force='mesh')
tex = np.asarray(m.visual.material.baseColorTexture.convert('RGB')); H, W = tex.shape[:2]
uv = m.visual.uv; F = m.faces
def sample(u):
    return tex[np.clip(((1 - u[:, 1]) * H).astype(int), 0, H-1), np.clip((u[:, 0] * W).astype(int), 0, W-1)]
# per face: the centroid and its three corners, median colour
pts = [uv[F].mean(1)] + [uv[F][:, k] * 0.6 + uv[F].mean(1) * 0.4 for k in range(3)]
col = np.median(np.stack([sample(p) for p in pts]), 0)
col = np.clip(255 * (col / 255.0) ** 0.7 * 1.08, 0, 255)  # as import-model.py brightens
PAL = {1:tuple(int(v) for v in (sys.argv[4] if len(sys.argv) > 4 else "255,0,255").split(",")), 2:(236,184,52), 3:(118,78,46), 4:(172,180,196), 5:(118,126,144), 6:(240,226,196), 7:(36,34,44)}
def cls(p):
    h,s,v = colorsys.rgb_to_hsv(*(c/255 for c in p))
    if h > 0.85 and s > 0.4: return 1
    if 0.07 < h < 0.16 and s > 0.4 and v > 0.85: return 2
    if 0.07 < h < 0.16 and s > 0.4: return 3
    if 0.07 < h < 0.16: return 6
    if v >= 0.74: return 4
    if v >= 0.5: return 5
    return 7
fc = np.array([cls(c) for c in col])
cent = m.triangles_center
w = trimesh.Trimesh(m.vertices, F, process=False); w.merge_vertices(merge_tex=True, merge_norm=True)
v2, f2 = fast_simplification.simplify(w.vertices.astype(np.float32), w.faces.astype(np.int32), target_reduction=1 - target / len(F), agg=7)
c2 = v2[f2].mean(1)
near = np.empty(len(f2), int)
for a in range(0, len(f2), 256):
    d = ((c2[a:a+256, None, :] - cent[None]) ** 2).sum(-1)
    # vote among the 12 nearest original faces
    idx = np.argpartition(d, 12, 1)[:, :12]
    for r, row in enumerate(idx):
        near[a + r] = np.bincount(fc[row], minlength=8).argmax()
low = trimesh.Trimesh(v2, f2, process=False)
# one smoothing pass: a face whose neighbours mostly disagree takes their colour
adj = low.face_adjacency
nb = [[] for _ in range(len(f2))]
for a, b in adj: nb[a].append(b); nb[b].append(a)
sm = near.copy()
for i, n in enumerate(nb):
    if len(n) >= 2:
        cnt = np.bincount(near[n], minlength=8)
        if cnt[near[i]] == 0 and cnt.max() >= 2: sm[i] = cnt.argmax()
low = trimesh.Trimesh(v2[f2].reshape(-1, 3), np.arange(len(f2) * 3).reshape(-1, 3), process=False)
rgb = np.array([PAL[c] for c in sm], np.uint8).repeat(3, 0)
low.visual = trimesh.visual.ColorVisuals(low, vertex_colors=np.hstack([rgb, np.full((len(rgb), 1), 255, np.uint8)]))
low.export(out)
print('faces', len(f2), 'colours', np.bincount(sm, minlength=8)[1:])
