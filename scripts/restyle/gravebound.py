"""The Gravebound's dead (see "The Gravebound" in docs/rules.md), made by hand from the low-poly Settlers (no Meshy model:
Meshy was out of credits): each the same mesh, voxel copy and rig as the Settler it stands in for, repainted as one of the
dead raised to serve. Skin turns to bare bone, gone grey-brown in patches; cloth and leather to rotted grave rags in dusky
violet-greys; bright metal to old iron with rust breaking through; gold to tarnished bronze; the owner's colour stays
(a faded tabard, so the side still reads); magic glows (the mage's crystal) and the eyes burn with violet soul-fire
(written with A = 128, drawn lit).

  skeleton    from the spearman      bone_archer from the archer      grave_rider from the rider
  gravecaller from the mage          lich        from the archmage

Writes game/models/lowpoly/<name>{.msh.gz,_lite.msh.gz,.vox.gz,.rig.gz}. The geometry is the Settler's to the triangle,
so its rig fits as it is and is copied (the rider has none: a mount moves in one piece). Run: python3 scripts/restyle/gravebound.py
"""
import colorsys, gzip, os, shutil, struct, sys
sys.dont_write_bytecode = True
import numpy as np
import kb

LOW = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models', 'lowpoly') + os.sep
BONE, BONE_D, BONE_L = (206, 198, 174), (156, 146, 122), (228, 222, 202)
IRON, RUST = (118, 116, 112), (112, 90, 74)
RAG, RAG_D, RAG_L = (98, 90, 104), (64, 58, 70), (124, 118, 122)
BRONZE = (112, 106, 84)
DARK = (20, 16, 24)
SOUL = (150, 80, 240)

MODELS = {'skeleton': 'spearman', 'bone_archer': 'archer', 'grave_rider': 'rider', 'gravecaller': 'mage', 'lich': 'archmage'}


def noise(c):
    """A steady pseudo-random 0..1 per triangle (or voxel) middle, so the rot and rust fall in broad patches."""
    x, y, z = c[..., 0], c[..., 1], c[..., 2]
    v = np.sin(x * 0.19 + y * 0.13) + np.sin(y * 0.16 - z * 0.22) + np.sin(z * 0.13 + x * 0.1)
    return (v + 3) / 6


def kind(rgb):
    """What a Settler's colour is: skin, metal, gold, glow, white, dark or cloth (cloth and leather)."""
    r, g, b = (v / 255 for v in rgb)
    h, l, s = colorsys.rgb_to_hls(r, g, b)
    if l < 0.1: return 'dark'
    if s > 0.6 and l > 0.45 and 0.4 < h < 0.6: return 'glow'          # the mage's crystal, cyan
    if l > 0.8 and s < 0.25: return 'white'
    if s < 0.12: return 'metal'
    if 0.05 < h < 0.14 and s > 0.45 and l > 0.4: return 'gold'
    if h < 0.08 and l > 0.6 and s > 0.35: return 'skin'                # warm and light: faces and hands
    return 'cloth'


def paint(rgb, team, n):
    """(colour, alpha) a Settler's colour becomes at a spot whose patch noise is n; team keeps the owner's colour, faded."""
    if team:
        return (int(rgb[0] * 0.8), 0, 0), 0
    k = kind(rgb)
    l = sum(rgb) / 765
    if k == 'skin' or k == 'white': return (BONE_D if n < 0.3 else BONE_L if n > 0.75 else BONE), 255
    if k == 'metal': return (RUST if n > 0.6 else IRON) if l > 0.25 else DARK, 255
    if k == 'gold': return BRONZE, 255
    if k == 'glow': return SOUL, 128
    if k == 'dark': return DARK, 255
    # Light cloth and leather is laid open to the bone beneath, in patches; the darker is grave rags.
    if l > 0.3: return (BONE_D if n < 0.5 else BONE), 255
    return (RAG_D if l < 0.18 else RAG_L if l > 0.45 else RAG), 255


def mesh(src, out):
    d = gzip.open(LOW + src + '.msh.gz').read()
    n = struct.unpack('<i', d[4:8])[0]
    a = np.frombuffer(d[8:8 + n * 48], np.uint8).reshape(n, 3, 16).copy()
    pos = a[:, :, :12].copy().view('<f4').reshape(n, 3, 3)
    mid = pos.mean(1)
    nz = noise(mid)
    was = [kind(tuple(int(v) for v in a[t, 0, 12:15])) if a[t, 0, 15] != 0 else 'team' for t in range(n)]
    # The face: the skin highest up; its eyes are the dark triangles on its front, which burn with soul-fire.
    # A face under a helm or hood reads as cloth: warm colours high up are skin too.
    height = mid[:, 1].max()
    for t in range(n):
        r, g, b = (int(v) / 255 for v in a[t, 0, 12:15])
        h, l, s = colorsys.rgb_to_hls(r, g, b)
        if was[t] == 'cloth' and h < 0.1 and l > 0.4 and s > 0.12 and mid[t, 1] > 0.8 * height: was[t] = 'skin'
    skin = np.array([w == 'skin' for w in was])
    # The owner's colour only on a band round the chest (a tabard's or a sash's worth); the rest of it is grave rags.
    team = np.array([w == 'team' for w in was])
    if team.any():
        ty = mid[team, 1]
        lo_band, hi_band = np.percentile(ty, 45), np.percentile(ty, 75)
    eyes = 0
    if skin.any():
        top = mid[skin, 1].max()
        face = skin & (mid[:, 1] > top - 9)
        lo, hi = mid[face].min(0) - 0.5, mid[face].max(0) + 0.5
        front = mid[face, 2].max()
    for t in range(n):
        rgb = tuple(int(v) for v in a[t, 0, 12:15])
        col, alpha = paint(rgb, a[t, 0, 15] == 0, nz[t])
        if was[t] == 'skin': col, alpha = paint((230, 180, 150), False, nz[t])
        if was[t] == 'team' and not lo_band <= mid[t, 1] <= hi_band:
            col, alpha = (RAG_D if nz[t] < 0.4 else RAG), 255
        if skin.any() and was[t] in ('dark', 'cloth') and sum(rgb) < 240 and np.all(mid[t] >= lo) and np.all(mid[t] <= hi) \
                and mid[t, 2] > front - 3:
            col, alpha = SOUL, 128
            eyes += 1
        a[t, :, 12:15] = col
        a[t, :, 15] = alpha
    # Two points of soul-fire for eyes: on the front of the head (the highest part near the body's middle, so not a spear
    # or a staff), either side of the nose, in the middle of the head's height.
    cx = np.median(mid[:, 0])
    body = np.abs(mid[:, 0] - cx) < 5
    top = np.percentile(mid[body, 1], 99)
    head = body & (mid[:, 1] > top - 9) & (mid[:, 1] < top)
    if head.any():
        hz = mid[head, 2].max()
        hy = (mid[head, 1].min() + top) / 2
        for t in np.nonzero(head)[0]:
            x, y, z = mid[t]
            if z > hz - 1.6 and 0.6 <= abs(x - cx) <= 2.6 and abs(y - hy) <= 1.2:
                a[t, :, 12:15] = SOUL
                a[t, :, 15] = 128
                eyes += 1
    with open(LOW + out + '.msh.gz', 'wb') as f, gzip.GzipFile(fileobj=f, mode='wb', mtime=0) as g:
        g.write(d[:8] + a.tobytes() + d[8 + n * 48:])
    return eyes


def voxels(src, out):
    m = kb.Model(LOW + src + '.vox.gz')
    xs, ys, zs = np.nonzero(m.c)
    n = noise(np.stack([xs, ys, zs], -1).astype(float))
    new = m.c.copy()
    for x, y, z, k in zip(xs, ys, zs, n):
        rgb = m.pal[m.c[x, y, z] - 1]
        col, _ = paint(rgb, rgb == (255, 0, 255), k)
        new[x, y, z] = m.colour((255, 0, 255) if rgb == (255, 0, 255) else col)
    m.c = new
    m.save(LOW + out + '.vox.gz')


if __name__ == '__main__':
    for out, src in MODELS.items():
        eyes = mesh(src, out), mesh(src + '_lite', out + '_lite')
        voxels(src, out)
        if os.path.exists(LOW + src + '.rig.gz'): shutil.copyfile(LOW + src + '.rig.gz', LOW + out + '.rig.gz')
        print(out, 'from', src, '; soul-fire eye triangles near/lite:', eyes)
