"""Knight redesign from Meshy's flat-colour paint: each texture colour put in one of a few flat classes,
speckles voted away, then drawn in a fixed palette (magenta = team colour)."""
import sys; sys.path.insert(0,'/home/user/RTS-/scripts/restyle'); sys.dont_write_bytecode=True
import kb, colorsys, numpy as np
src, out = sys.argv[1], sys.argv[2]
m = kb.Model(src)
def cls(p):
    h,s,v = colorsys.rgb_to_hsv(*(c/255 for c in p))
    if h > 0.85 and s > 0.4: return 1            # team cloth, plume, shield face
    if 0.07 < h < 0.16 and s > 0.4 and v > 0.85: return 2   # gold
    if 0.07 < h < 0.16 and s > 0.4: return 3     # tan / leather
    if 0.07 < h < 0.16: return 6                 # cream (the lion)
    if v >= 0.74: return 4                       # steel
    if v >= 0.5: return 5                        # shadowed steel
    return 7                                     # dark: visor, gaps
C = np.zeros(m.c.shape, np.uint8)
for k,p in enumerate(m.pal): C[m.c == k+1] = cls(p)
X,Y,Z = C.shape
for _ in range(2):
    P = np.pad(C, 1); counts = np.zeros(C.shape + (8,), np.int16)
    for dx in range(3):
        for dy in range(3):
            for dz in range(3):
                n = P[dx:dx+X, dy:dy+Y, dz:dz+Z]
                for c in range(1,8): counts[...,c] += (n == c)
    best = counts[...,1:].argmax(-1).astype(np.uint8) + 1
    own = np.take_along_axis(counts, C[...,None].astype(np.int64), -1)[...,0]
    C = np.where((C > 0) & (own <= 5), best, C)
# the helm's face (the model faces +z): a dark visor slit and breaths, gold rims
def front(x, y):
    zs = np.nonzero(C[x, y, :])[0]; return zs.max() if len(zs) else None
for x in range(23, 32):
    for y in range(47, 54):
        z = front(x, y)
        if z is None or C[x, y, z] == 1: continue
        C[x, y, z-1:z+1] = np.where(C[x, y, z-1:z+1] > 0, 2 if y in (47, 53) else 4, 0)
for x in range(24, 31):
    z = front(x, 50)
    if z is not None: C[x, 50, z-1:z+1] = 7
for y in (48, 49):
    for x in (26, 28):
        z = front(x, y)
        if z is not None: C[x, y, z] = 7
PAL = {1:[(255,0,255),(214,0,214)], 2:[(246,196,64),(206,154,40)], 3:[(128,86,52),(104,68,40)],
       4:[(206,212,222),(184,190,202)], 5:[(140,148,164),(124,132,148)], 6:[(240,226,196),(222,206,174)], 7:[(36,34,44),(36,34,44)]}
o = np.zeros_like(m.c); m.pal = []
for x,y,z in zip(*np.nonzero(C)):
    c = C[x,y,z]; o[x,y,z] = m.colour(PAL[c][1 if (x*7 + y*3 + z*5) % 9 == 0 else 0])
m.c = o; m.save(out)
kb.sheet([('knight', m)], '/tmp/work/flat_sheet.png')
