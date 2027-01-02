#!/usr/bin/env python3
"""The Orcs' rider, the one their barracks trains (the last soldier that was still drawn in the old blocks), made from
the tusker's low-poly model (no Meshy model): a younger war boar than the tusker's, smaller, grey-brown instead of black,
with shorter tusks, and its rider in plain hide where the tusker's wears iron.

Writes game/models/lowpoly/orcs_rider{.msh.gz,_lite.msh.gz,.vox.gz}; run scripts/rig-beast.py orcs_rider after it, and
both again whenever the tusker's model or rig is made again (the rig tells what is the boar's and what the rider's).
Run: python3 scripts/restyle/orc_rider.py
"""
import gzip, os, struct, sys
sys.dont_write_bytecode = True
import numpy as np
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import reshape as r

SIZE, TUSK = 0.88, 0.6
RIDER = {13, 14, 23, 24, 25, 26, 27}    # rig-beast.py's bones of a rider, its arms and what it holds

# (Greyer than it should look: the game's light pulls browns towards orange.) The boar's black hide, its crest and its tusks; the rider's iron. What is not here stays as it is.
BOAR = {(27, 28, 34): (112, 100, 86), (20, 23, 29): (90, 79, 67), (16, 18, 24): (72, 63, 54), (12, 14, 19): (52, 45, 39), (4, 6, 11): (32, 27, 24),
        (39, 39, 41): (66, 56, 48), (210, 171, 121): (226, 216, 192)}
ORC = {(71, 69, 63): (92, 76, 58), (39, 39, 41): (62, 51, 41), (27, 28, 34): (76, 64, 52), (20, 23, 29): (54, 46, 38)}
IVORY = (210, 171, 121)


def parts(name):
    """The bone of each triangle of both meshes of a rigged beast."""
    d = gzip.open(f'{r.LOW}/{name}.beast.gz').read()
    bones = struct.unpack_from('<i', d, 16)[0]
    o = 20 + bones * 32
    X, Y, Z = struct.unpack_from('<3i', d, o); o += 12 + X * Y * Z
    out = []
    for _ in range(2):
        n = struct.unpack_from('<i', d, o)[0]; o += 4
        out.append(np.frombuffer(d, np.uint8, n, o).astype(int) - 1); o += n * 4
    return out


def shorten(T, ivory):
    """Each tusk drawn in towards where it grows."""
    key = np.unique(np.round(T.reshape(-1, 3) * 1000).astype(int), axis=0, return_inverse=True)[1].reshape(-1, 3)
    idx = np.nonzero(ivory)[0]
    if not len(idx): return T
    n = key.max() + 1
    a = np.concatenate([key[idx, 0], key[idx, 1]]); b = np.concatenate([key[idx, 1], key[idx, 2]])
    comp = connected_components(coo_matrix((np.ones(len(a)), (a, b)), shape=(n, n)), directed=False)[1]
    at = np.zeros((n, 3)); at[key.reshape(-1)] = T.reshape(-1, 3)
    hide = np.zeros(n, bool); hide[key[~ivory].reshape(-1)] = True
    for c in np.unique(comp[key[idx, 0]]):
        mine = np.nonzero(comp == c)[0]
        root = mine[hide[mine]]
        if not len(root) or len(root) == len(mine): continue
        free = mine[~hide[mine]]
        base = at[root].mean(0)
        at[free] = base + (at[free] - base) * TUSK
    return at[key]


def main():
    bone = parts('tusker')
    for k, suffix in enumerate(('', '_lite')):
        T, C = r.load_mesh(f'{r.LOW}/tusker{suffix}.msh.gz')
        rider = np.isin(bone[k], list(RIDER))
        ivory = ~rider & (C[:, :3] == IVORY).all(1)
        T = shorten(T, ivory) * SIZE
        for t in range(len(T)):
            if C[t, 3] == 0: continue
            C[t, :3] = (ORC if rider[t] else BOAR).get(tuple(int(v) for v in C[t, :3]), C[t, :3])
        r.save_mesh(f'{r.LOW}/orcs_rider{suffix}.msh.gz', T, C)
        if k == 0: size, filled = r.save_vox(f'{r.LOW}/orcs_rider.vox.gz', T, C)
        print(f'orcs_rider{suffix}: {len(T)} triangles, {int(ivory.sum())} of tusk, {int(rider.sum())} of the rider')
    print(f'voxels {size}, {filled} filled')


if __name__ == '__main__': main()
