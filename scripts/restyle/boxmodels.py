"""The hydra (game/scripts/UnitModels.cs, laid out in boxes an eighth of a block across) as voxel copies
at the low-poly units' scale, a thirty-second of a block to the voxel, for scripts/voxel-lowpoly.py to turn into
a low-poly model. The boxes are read from UnitModels.cs itself, so the copy keeps up with the box model; each box voxel
becomes four by four by four. The owner's band (TeamDark) is written magenta, so it keeps the owner's colour.

Writes game/models/lowpoly/hydra.vox.gz. Run: python3 scripts/restyle/boxmodels.py
"""
import gzip
import os
import re
import struct

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(HERE, '..', '..', 'game', 'scripts', 'UnitModels.cs')
LOW = os.path.join(HERE, '..', '..', 'game', 'models', 'lowpoly')
SCALE = 4


def colours(text):
    """Every `static readonly Color Name = new(r, g, b)` in the file, as 0..255."""
    out = {}
    for m in re.finditer(r'Color (\w+) = new\(([\d.]+)f, ([\d.]+)f, ([\d.]+)f(?:, ([\d.]+)f)?\)', text):
        r, g, b = (float(m.group(k)) for k in (2, 3, 4))
        a = m.group(5)
        if a is not None and float(a) == 0:
            # The owner's colour: magenta, its red giving the shade.
            out[m.group(1)] = (round(r * 255), 0, round(r * 255))
        else:
            out[m.group(1)] = (round(r * 255), round(g * 255), round(b * 255))
    return out


def boxes(text, name):
    """The boxes of model `name`, in order: (x0, y0, z0, x1, y1, z1, colour name)."""
    start = text.index(f'"{name}" => new Builder()')
    end = text.index('=> new Builder()', start + 20)
    body = text[start:end]
    return [tuple(int(v) for v in m.groups()[:6]) + (m.group(7),)
            for m in re.finditer(r'\.Box\((-?\d+), (-?\d+), (-?\d+), (-?\d+), (-?\d+), (-?\d+), (\w+)\)', body)]


def write(name, bs, cols):
    lo = np.min([b[:3] for b in bs], 0)
    hi = np.max([b[3:6] for b in bs], 0) + 1
    # Centred on the model's own middle (x 0, z 0), as the game centres a voxel copy; y from the ground.
    hx = max(-lo[0], hi[0]); hz = max(-lo[2], hi[2])
    X, Y, Z = 2 * hx * SCALE, hi[1] * SCALE, 2 * hz * SCALE
    cells = np.zeros((X, Y, Z), np.uint8)
    pal = []
    for x0, y0, z0, x1, y1, z1, c in bs:
        rgb = cols[c]
        if rgb not in pal:
            pal.append(rgb)
        k = pal.index(rgb) + 1
        cells[(x0 + hx) * SCALE:(x1 + 1 + hx) * SCALE, y0 * SCALE:(y1 + 1) * SCALE, (z0 + hz) * SCALE:(z1 + 1 + hz) * SCALE] = k
    out = b'VOXC' + struct.pack('<4i', X, Y, Z, len(pal)) + bytes(v for c in pal for v in c)
    out += cells.transpose(2, 1, 0).tobytes()
    with gzip.open(os.path.join(LOW, name + '.vox.gz'), 'wb', compresslevel=9) as f:
        f.write(out)
    print(f'{name}: {X}x{Y}x{Z}, {len(pal)} colours, {len(bs)} boxes')


def main():
    text = open(SRC).read()
    cols = colours(text)
    for name in ('hydra',):
        write(name, boxes(text, name), cols)


if __name__ == '__main__':
    main()
