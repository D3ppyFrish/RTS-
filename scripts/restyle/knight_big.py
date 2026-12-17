import sys; sys.path.insert(0,'/home/user/RTS-/scripts/restyle'); sys.dont_write_bytecode=True
import kb, colorsys, numpy as np
m = kb.Model('/tmp/meshy/knight_new.vox.gz')
def cls(p):
    h,s,v = colorsys.rgb_to_hsv(*(c/255 for c in p))
    if (h > 0.83 or h < 0.02) and s > 0.45 and v > 0.25: return 1   # team cloth
    if 0.05 < h < 0.17 and s >= 0.3 and v > 0.35: return 2          # gold
    if s >= 0.25 and v < 0.6: return 3                               # leather
    return 4 if v > 0.42 else 5                                       # steel light / dark
C = np.zeros(m.c.shape, np.uint8)
for k,p in enumerate(m.pal): C[m.c == k+1] = cls(p)
# majority filter over 3x3x3 among solid cells, twice, to remove speckles
for _ in range(2):
    P = np.pad(C, 1); counts = np.zeros(C.shape + (6,), np.int16)
    X,Y,Z = C.shape
    for dx in range(3):
        for dy in range(3):
            for dz in range(3):
                n = P[dx:dx+X, dy:dy+Y, dz:dz+Z]
                for c in range(1,6): counts[...,c] += (n == c)
    best = counts[...,1:].argmax(-1).astype(np.uint8) + 1
    keep = counts[..., :].max(-1) 
    own = np.take_along_axis(counts, C[...,None].astype(np.int64), -1)[...,0]
    swap = (C > 0) & (own <= 6)
    C = np.where(swap, best, C)
# most gold to steel: keep gold only where it touches another material (trim lines)
P = np.pad(C, 1); X,Y,Z = C.shape; other = np.zeros(C.shape, bool)
for dx in range(3):
    for dy in range(3):
        for dz in range(3):
            n = P[dx:dx+X, dy:dy+Y, dz:dz+Z]
            other |= (n > 0) & (n != 2) & (n != 4)
C = np.where((C == 2) & ~other, 4, C)
C[:, 54:, :] = np.where(C[:, 54:, :] > 0, 1, 0)  # the plume in team colour
# the helm: steel face, a dark visor slit and breaths, gold rims top and bottom
def front(x, y):
    zs = np.nonzero(C[x, y, :])[0]; return zs.max() if len(zs) else None
for x in range(23, 32):
    for y in range(47, 54):
        z = front(x, y)
        if z is None: continue
        C[x, y, z-1:z+1] = np.where(C[x, y, z-1:z+1] > 0, 4, 0)
        if y in (47, 53): C[x, y, z] = 2
for x in range(24, 31):
    z = front(x, 50)
    if z is not None: C[x, 50, z-1:z+1] = 6
for y in (48, 49):
    for x in (26, 28):
        z = front(x, y)
        if z is not None: C[x, y, z] = 6
B = int(sys.argv[1]) if len(sys.argv) > 1 else 2
X,Y,Z = C.shape; Xb,Yb,Zb = -(-X//B), -(-Y//B), -(-Z//B)
Cp = np.zeros((Xb*B, Yb*B, Zb*B), np.uint8); Cp[:X,:Y,:Z] = C
blk = Cp.reshape(Xb,B,Yb,B,Zb,B).transpose(0,2,4,1,3,5).reshape(Xb,Yb,Zb,B**3)
cnt = np.stack([(blk == c).sum(-1) for c in range(7)], -1)
cnt[...,6] *= 4   # dark details survive the coarsening
solid = cnt[...,1:6].sum(-1) + (blk == 6).sum(-1) >= max(2, B**3 * 3 // 8)
small = np.where(solid, cnt[...,1:].argmax(-1) + 1, 0).astype(np.uint8)
C = small.repeat(B,0).repeat(B,1).repeat(B,2)[:X,:Y,:Z]
PAL = {6:[(28,26,34),(28,26,34)], 1:[(255,0,255),(205,0,205)], 2:[(244,198,64),(196,146,38)], 3:[(112,74,46),(84,54,34)], 4:[(186,194,208),(150,158,174)], 5:[(110,118,134),(88,94,108)]}
out = np.zeros_like(m.c); m.pal = []
for x,y,z in zip(*np.nonzero(C)):
    c = C[x,y,z]; shade = 1 if ((x//B)*7 + (y//B)*3 + (z//B)*5) % 9 == 0 else 0   # a little grain
    out[x,y,z] = m.colour(PAL[c][shade])
m.c = out
m.save('/home/user/RTS-/game/models/sauce/knight_big.vox.gz')
kb.sheet([('knight',m)], '/tmp/work/big_sheet.png')
