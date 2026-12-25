"""The champions (see "Champions" in docs/rules.md): a melee hero for each faction that had none to duel with, made by
hand from the faction's own low-poly soldier as the swamp king was (scripts/restyle/swamp_king.py; no Meshy model), so
each stands in its people's look: the same mesh, voxel copy and limbs, grown bigger so it stands a head over its
warriors, repainted, and crowned with something of its own.

  orc_warchief     the orc spearman grown 30%: skin darker and mossier, iron blackened, a crown of bone tusks
  dwarf_thane      the ironshield grown 20%: the steel washed with gold, a gold crown set with a ruby
  brood_champion   the skitterling grown 60%: the chitin dark violet, a ridge of glowing crystal spikes on its back
  elf_blademaster  the glade warden grown 15%: the greens deeper, the steel bright silver, a silver circlet and emerald
  thorn_knight     the sprite grown 35%: the tunic gone to bark armour, a crown of dark thorns
  death_knight     the skeleton grown 30%: the iron gone black, the bone yellowed, a spiked iron crown with a cold blue gem

Writes game/models/lowpoly/NAME{.msh.gz,_lite.msh.gz,.vox.gz} for each; then rig the four that stand like people with
scripts/rig-lowpoly.py orc_warchief dwarf_thane elf_blademaster death_knight (the skitterling and the sprite are drawn
in one piece: Unlimbed in game/scripts/Detail/Sculpted.Limbs.cs). Run: python3 scripts/restyle/champions.py [NAME ...]
PREVIEW=out.png draws every one beside the soldier it was made from.
"""
import colorsys, gzip, os, struct, sys
sys.dont_write_bytecode = True
import numpy as np
from scipy import ndimage as ndi
import kb

LOW = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models', 'lowpoly') + os.sep


def hsv(rgb):
    return colorsys.rgb_to_hsv(*(v / 255 for v in rgb))


def rgb_of(h, s, v):
    return tuple(int(round(min(1, max(0, c)) * 255)) for c in colorsys.hsv_to_rgb(h % 1, min(1, max(0, s)), min(1, max(0, v))))


def mix(a, b, t):
    return tuple(int(round(x + (y - x) * t)) for x, y in zip(a, b))


def is_green(h, s, v): return 0.17 < h < 0.45 and s > 0.2
def is_metal(h, s, v): return s < 0.18 and v > 0.3
def is_brown(h, s, v): return 0.02 < h < 0.13 and s > 0.25 and v < 0.7
def is_bone(h, s, v): return s < 0.3 and v > 0.65


def orc(rgb, f=1.0):
    h, s, v = hsv(rgb)
    if is_green(h, s, v): return rgb_of(h - 0.03, s * 0.9, v * 0.72)     # older, mossier skin
    if is_metal(h, s, v): return rgb_of(h, s, v * 0.55)                 # blackened iron
    if is_brown(h, s, v): return rgb_of(h, s, v * 0.75)                 # darker hide
    return rgb


def dwarf(rgb, f=1.0):
    h, s, v = hsv(rgb)
    if is_metal(h, s, v): return mix(rgb, (230, 180, 70), 0.55)        # gilded plate
    return rgb


def brood(rgb, f=1.0):
    h, s, v = hsv(rgb)
    if v > 0.85 and s > 0.5: return rgb                                  # the lit eyes stay
    return rgb_of(0.76, max(0.35, s), v * 0.7)                          # dark violet chitin


def elf(rgb, f=1.0):
    h, s, v = hsv(rgb)
    if is_green(h, s, v): return rgb_of(h + 0.02, min(1, s * 1.15), v * 0.8)  # deeper leaf green
    if is_metal(h, s, v): return rgb_of(0.6, 0.06, min(1, v * 1.2))           # bright silver
    return rgb


def fey(rgb, f=1.0):
    h, s, v = hsv(rgb)
    if v > 0.75 and s < 0.35: return rgb                                 # pale skin and glassy wings stay
    if 0.6 < h < 0.95 and s > 0.2: return rgb_of(0.07, 0.55, v * 0.6)    # lilac tunic gone to bark
    return rgb


def grave(rgb, f=1.0):
    h, s, v = hsv(rgb)
    if v > 0.85 and s > 0.5: return rgb
    if is_bone(h, s, v) and f < 0.78: return rgb_of(0.62, 0.12, 0.18 + 0.25 * v)  # plate of black iron over the bones
    if is_bone(h, s, v): return mix(rgb, (200, 184, 140), 0.5)          # the skull, old yellowed bone
    if s < 0.25: return rgb_of(0.66, 0.15, v * 0.35)                    # black iron
    if is_brown(h, s, v): return rgb_of(h, s * 0.6, v * 0.5)
    return rgb


BONE, BONE_D = (230, 218, 186), (186, 170, 134)
GOLD, GOLD_D = (236, 190, 60), (186, 140, 40)
SILVER, SILVER_D = (226, 232, 240), (170, 178, 190)
IRON, IRON_D = (48, 48, 58), (30, 30, 38)
THORN, THORN_D = (64, 82, 40), (44, 52, 30)
CRYSTAL, CRYSTAL_D = (150, 220, 255), (90, 170, 230)

#          name               source            grow  paint  crown colours          spikes height gem               lit gem
HEROES = {
    'orc_warchief':    ('orcs_spearman', 1.30, orc,   (BONE, BONE_D),       6, 4, (200, 40, 30)),
    'dwarf_thane':     ('ironshield',    1.20, dwarf, (GOLD, GOLD_D),       5, 2, (220, 30, 50)),
    'brood_champion':  ('skitterling',   1.60, brood, (CRYSTAL, CRYSTAL_D), 5, 4, None),
    'elf_blademaster': ('glade_warden',  1.15, elf,   (SILVER, SILVER_D),   0, 0, (60, 230, 120)),
    'thorn_knight':    ('sprite',        1.35, fey,   (THORN, THORN_D),     8, 3, None),
    'death_knight':    ('skeleton',      1.30, grave, (IRON, IRON_D),       6, 3, (110, 200, 255)),
}
# Colours drawn lit (the alpha byte 128 in the mesh, as the swamp king's amber): gems and the brood's crystal.
LIT = {CRYSTAL, CRYSTAL_D}


def head_top(m):
    """The crown of the head in the voxel copy: the highest layer with a solid patch near the body's upright line (the
    middle of its lower half, so a raised spear, a shield's rim or a wing tip does not count), and the middle and radius
    of that patch a little below the very top, where the head is round."""
    occ = m.c > 0
    X, Y, Z = occ.shape
    ys = np.nonzero(occ.any(axis=(0, 2)))[0]
    low = occ[:, ys.min():(ys.min() + ys.max()) // 2, :].any(axis=1)
    bx, bz = (v.mean() for v in np.nonzero(low))

    def patch(y):
        lab, n = ndi.label(occ[:, y, :])
        best, bd = None, 1e9
        for j in range(1, n + 1):
            px, pz = np.nonzero(lab == j)
            if len(px) < 6: continue
            d = (px.mean() - bx) ** 2 + (pz.mean() - bz) ** 2
            if d < bd: best, bd = (px, pz), d
        return best if best is not None and bd < 49 else None

    for y in range(Y - 1, -1, -1):
        if patch(y) is None: continue
        yb = max(0, y - 2)
        xs, zs = patch(yb) or patch(y)
        cx, cz = xs.mean(), zs.mean()
        r = max(2.5, np.sqrt(((xs - cx) ** 2 + (zs - cz) ** 2).max()) + 0.5)
        return cx, yb, cz, r
    raise SystemExit('no head found')


def crown_voxels(m, colours, spikes, height, gem):
    """A band two voxels deep round the head just under its top, `spikes` spikes standing out of it (the first, at the
    front (+z), tallest), and a gem in the front of the band."""
    light, dark = colours
    cx, top, cz, r = head_top(m)
    out = []
    ring = set()
    for a in np.linspace(0, 2 * np.pi, 72, endpoint=False):
        ring.add((int(round(cx + r * np.cos(a))), int(round(cz + r * np.sin(a)))))
    for y in (top, top + 1):
        for x, z in sorted(ring):
            out.append((x, y, z, dark if (x + z + y) % 3 == 0 else light))
    for k, a in enumerate(np.linspace(0, 2 * np.pi, spikes, endpoint=False) + np.pi / 2 if spikes else []):
        sx, sz = int(round(cx + r * np.cos(a))), int(round(cz + r * np.sin(a)))
        h = height + 1 if k == 0 else height
        for j in range(1, h + 1):
            out.append((sx, top + 1 + j, sz, light if j < h else dark))
    if gem:
        fx, fz = int(round(cx)), int(round(cz + r)) + 1
        out.append((fx, top, fz, gem))
        out.append((fx, top + 1, fz, gem))
    X, Y, Z = m.shape
    return [(x, y, z, c) for x, y, z, c in out if 0 <= x < X and 0 <= z < Z and 0 <= y]


def box(x0, y0, z0, s):
    """The 12 triangles of a cube s across from (x0, y0, z0), outward-facing."""
    c = np.array([[x0 + dx * s, y0 + dy * s, z0 + dz * s] for dx in (0, 1) for dy in (0, 1) for dz in (0, 1)], np.float32)
    faces = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
    tris = []
    for a, b, cc, d in faces:
        tris += [(c[a], c[b], c[cc]), (c[a], c[cc], c[d])]
    return tris


def mesh(src, out, grow, paint, crown, gems, head):
    d = gzip.open(LOW + src + '.msh.gz').read()
    n = struct.unpack('<i', d[4:8])[0]
    a = np.frombuffer(d[8:8 + n * 48], np.uint8).reshape(n, 3, 16).copy()
    pos = a[:, :, :12].copy().view('<f4').reshape(n, 3, 3) * grow
    a[:, :, :12] = pos.astype('<f4').view(np.uint8).reshape(n, 3, 12)
    ty = pos[:, :, 1].mean(axis=1)
    y0, y1 = pos[:, :, 1].min(), (head + 2) * grow  # height as a share of the way up to the top of the head
    cache = {}
    for t in range(n):
        if a[t, 0, 15] == 0: continue  # the owner's colour stays
        key = (tuple(int(v) for v in a[t, 0, 12:15]), round(float((ty[t] - y0) / (y1 - y0)), 2))
        if key not in cache: cache[key] = paint(*key)
        a[t, :, 12:15] = cache[key]
    extra = []
    for x, y, z, rgb in crown:
        for tri in box(x * grow, y * grow, z * grow, grow):
            row = np.zeros((3, 16), np.uint8)
            row[:, :12] = np.array(tri, '<f4').view(np.uint8).reshape(3, 12)
            row[:, 12:15] = rgb
            row[:, 15] = 128 if rgb in gems else 255
            extra.append(row)
    a = np.concatenate([a, np.array(extra, np.uint8)]) if extra else a
    with open(LOW + out + '.msh.gz', 'wb') as f, gzip.GzipFile(fileobj=f, mode='wb', mtime=0) as g:
        g.write(b'MSHC' + struct.pack('<i', len(a)) + a.tobytes())
    return n, len(a)


def voxels(m, grow, paint, crown, head):
    """The voxel copy repainted, the crown added, grown `grow` times (nearest voxel)."""
    ys = np.nonzero((m.c > 0).any(axis=(0, 2)))[0]
    y0, y1 = ys.min(), head + 2
    old = m.c.copy()
    for y in range(y0, ys.max() + 1):
        f = round(float((y - y0) / (y1 - y0)), 2)
        layer = old[:, y, :]
        for k in np.unique(layer):
            if not k or m.pal[k - 1] == (255, 0, 255): continue
            m.c[:, y, :][layer == k] = m.colour(paint(m.pal[k - 1], f))
    for x, y, z, rgb in crown:
        if y >= m.shape[1]: m.grow(ny1=y - m.shape[1] + 1)
        m.c[x, y, z] = m.colour(rgb)
    X, Y, Z = m.shape
    nx, ny, nz = (int(round(v * grow)) for v in (X, Y, Z))
    ix = np.minimum((np.arange(nx) / grow).astype(int), X - 1)
    iy = np.minimum((np.arange(ny) / grow).astype(int), Y - 1)
    iz = np.minimum((np.arange(nz) / grow).astype(int), Z - 1)
    m.c = m.c[ix][:, iy][:, :, iz]
    return m


def make(name):
    src, grow, paint, colours, spikes, height, gem = HEROES[name]
    base = kb.Model(LOW + src + '.vox.gz')
    crown = crown_voxels(base, colours, spikes, height, gem)
    head = head_top(base)[1]
    gems = set(LIT) | ({gem} if gem else set())
    print(name, 'near', mesh(src, name, grow, paint, crown, gems, head), 'lite', mesh(src + '_lite', name + '_lite', grow, paint, crown, gems, head))
    voxels(base, grow, paint, crown, head).save(LOW + name + '.vox.gz')


if __name__ == '__main__':
    names = sys.argv[1:] or list(HEROES)
    for name in names: make(name)
    if os.environ.get('PREVIEW'):
        rows = []
        for name in names:
            rows += [(HEROES[name][0], kb.Model(LOW + HEROES[name][0] + '.vox.gz')), (name, kb.Model(LOW + name + '.vox.gz'))]
        kb.sheet(rows, os.environ['PREVIEW'], sides=('front', 'left'), scale=3, grid=False)
