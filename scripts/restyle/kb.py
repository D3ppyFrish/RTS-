"""Kitbash helpers for VOXC voxel models (game/scripts/Detail/Sculpted.Imported.cs)."""
import gzip, struct, colorsys, numpy as np
from PIL import Image, ImageDraw


class Model:
    def __init__(self, path):
        d = gzip.open(path).read()
        X, Y, Z, n = struct.unpack('<4i', d[4:20])
        self.pal = [tuple(d[20 + 3 * k:23 + 3 * k]) for k in range(n)]
        # cells[x, y, z], 0 empty, else palette index + 1
        self.c = np.frombuffer(d[20 + 3 * n:20 + 3 * n + X * Y * Z], np.uint8).reshape(Z, Y, X).transpose(2, 1, 0).copy()

    @property
    def shape(self):
        return self.c.shape

    def colour(self, rgb):
        rgb = tuple(int(v) for v in rgb)
        if rgb in self.pal:
            return self.pal.index(rgb) + 1
        assert len(self.pal) < 255
        self.pal.append(rgb)
        return len(self.pal)

    def grow(self, nx0=0, nx1=0, ny1=0, nz0=0, nz1=0):
        """Pad the grid (low/high x, high y, low/high z) so props can stick out."""
        self.c = np.pad(self.c, ((nx0, nx1), (0, ny1), (nz0, nz1)))
        return self

    def box(self, x0, y0, z0, x1, y1, z1, rgb, only_empty=False, only_full=False, shade=0.0, seed=0):
        """Fill an inclusive box. shade: random brightness jitter, like the imported textures."""
        rng = np.random.default_rng(seed + x0 * 7 + y0 * 13 + z0 * 17)
        X, Y, Z = self.c.shape
        for x in range(max(0, x0), min(X, x1 + 1)):
            for y in range(max(0, y0), min(Y, y1 + 1)):
                for z in range(max(0, z0), min(Z, z1 + 1)):
                    if only_empty and self.c[x, y, z]: continue
                    if only_full and not self.c[x, y, z]: continue
                    col = rgb
                    if shade:
                        f = 1 + shade * rng.choice((-1, -0.5, 0, 0.5, 1))
                        col = tuple(min(255, max(0, round(v * f))) for v in rgb)
                    self.c[x, y, z] = self.colour(col)
        return self

    def ball(self, cx, cy, cz, r, rgb, only_empty=False, only_full=False, shade=0.0, sy=1.0):
        rng = np.random.default_rng(int(cx * 31 + cy * 7 + cz))
        X, Y, Z = self.c.shape
        for x in range(int(cx - r - 1), int(cx + r + 2)):
            for y in range(int(cy - r * sy - 1), int(cy + r * sy + 2)):
                for z in range(int(cz - r - 1), int(cz + r + 2)):
                    if not (0 <= x < X and 0 <= y < Y and 0 <= z < Z): continue
                    if (x - cx) ** 2 + ((y - cy) / sy) ** 2 + (z - cz) ** 2 > r * r: continue
                    if only_empty and self.c[x, y, z]: continue
                    if only_full and not self.c[x, y, z]: continue
                    col = rgb
                    if shade:
                        f = 1 + shade * rng.choice((-1, -0.5, 0, 0.5, 1))
                        col = tuple(min(255, max(0, round(v * f))) for v in rgb)
                    self.c[x, y, z] = self.colour(col)
        return self

    def erase(self, x0, y0, z0, x1, y1, z1, where=None):
        X, Y, Z = self.c.shape
        sub = self.c[max(0, x0):min(X, x1 + 1), max(0, y0):min(Y, y1 + 1), max(0, z0):min(Z, z1 + 1)]
        if where is None:
            sub[:] = 0
        else:
            for k in np.unique(sub):
                if k and where(self.pal[k - 1]): sub[sub == k] = 0
        return self

    def recolour(self, pick, to, box=None, keep_value=True):
        """Swap colours that pick(h, s, v) accepts (0..1) to the hue and saturation of `to`, keeping each
        voxel's own brightness relative to the picked colours' mean, so the texture's shading stays."""
        th, ts, tv = colorsys.rgb_to_hsv(*(v / 255 for v in to))
        sel = self.c
        if box:
            x0, y0, z0, x1, y1, z1 = box
            sel = self.c[x0:x1 + 1, y0:y1 + 1, z0:z1 + 1]
        ks = [k for k in np.unique(sel) if k and pick(*colorsys.rgb_to_hsv(*(v / 255 for v in self.pal[k - 1])))]
        if not ks: return self
        vs = [colorsys.rgb_to_hsv(*(v / 255 for v in self.pal[k - 1]))[2] for k in ks]
        mv = sum(vs) / len(vs)
        for k, v in zip(ks, vs):
            nv = min(1, tv * (v / mv)) if keep_value else tv
            new = tuple(round(c * 255) for c in colorsys.hsv_to_rgb(th, ts, nv))
            sel[sel == k] = self.colour(new)
        return self

    def save(self, path):
        used = sorted(k for k in np.unique(self.c) if k)
        remap = np.zeros(256, np.uint8)
        pal = []
        for i, k in enumerate(used):
            remap[k] = i + 1
            pal.append(self.pal[k - 1])
        cells = remap[self.c]
        X, Y, Z = cells.shape
        data = b'VOXC' + struct.pack('<4i', X, Y, Z, len(pal)) + b''.join(bytes(p) for p in pal)
        data += cells.transpose(2, 1, 0).tobytes()
        with open(path, 'wb') as f, gzip.GzipFile(fileobj=f, mode='wb', mtime=0) as g: g.write(data)

    def view(self, side='front', scale=6, grid=True):
        """front: looking at the face (+z side) from +z, x to the right flipped so the model's left is on the right."""
        c = self.c
        if side == 'front':
            v = c[::-1, :, ::-1]          # depth along -z (from +z), image x = -x
            proj = v.transpose(2, 1, 0)   # [depth z][y][x]
        elif side == 'back':
            proj = c.transpose(2, 1, 0)   # depth from z=0, x to the right
        elif side == 'left':              # from -x looking +x, image horizontal = +z... keep z to the right
            proj = c                      # [x][y][z]
        else:                             # right: from +x
            proj = c[::-1, :, ::-1]
        D, H, W = proj.shape
        nz = proj != 0
        first = np.argmax(nz, axis=0); has = nz.any(axis=0)
        img = np.full((H, W, 3), 40, np.uint8)
        pal = np.array([(0, 0, 0)] + self.pal, float)
        ys, xs = np.nonzero(has)
        d = first[ys, xs]
        cols = pal[proj[d, ys, xs]] * (1 - 0.4 * d[:, None] / max(D, 1))
        img[H - 1 - ys, xs] = np.clip(cols, 0, 255)
        im = Image.fromarray(img).resize((W * scale, H * scale), Image.NEAREST)
        if grid:
            dr = ImageDraw.Draw(im)
            for gx in range(0, W, 5):
                lab = (W - 1 - gx) if side in ('front', 'right') else gx
                X = (gx) * scale
                dr.line([(X, 0), (X, H * scale)], fill=(90, 90, 90) if lab % 10 else (160, 160, 60))
            for gy in range(0, H, 5):
                Y = (H - gy) * scale
                dr.line([(0, Y), (W * scale, Y)], fill=(90, 90, 90) if gy % 10 else (160, 160, 60))
                dr.text((1, Y - 10), str(gy), fill=(255, 255, 0))
            for gx in range(0, W, 10):
                lab = (W - 1 - gx) if side in ('front', 'right') else gx
                dr.text((gx * scale + 1, 1), str(lab), fill=(0, 255, 255))
        return im


def sheet(models, out, sides=('front', 'left', 'back'), scale=6, grid=True):
    ims = []
    for name, m in models:
        row = [m.view(s, scale, grid) for s in sides]
        ims.append((name, row))
    W = sum(sum(i.width + 10 for i in r) + 20 for _, r in ims)
    H = max(max(i.height for i in r) for _, r in ims) + 16
    sh = Image.new('RGB', (W, H), (25, 25, 25))
    dr = ImageDraw.Draw(sh)
    x = 0
    for name, row in ims:
        dr.text((x + 2, 2), name, fill=(255, 255, 255))
        for i in row:
            sh.paste(i, (x, H - i.height)); x += i.width + 10
        x += 20
    sh.save(out)


def palette(m):
    import collections
    cnt = collections.Counter(m.c[m.c > 0].ravel().tolist())
    out = []
    for k, n in cnt.most_common():
        r, g, b = m.pal[k - 1]
        h, s, v = colorsys.rgb_to_hsv(r / 255, g / 255, b / 255)
        out.append((n, (r, g, b), round(h * 360), round(s, 2), round(v, 2)))
    return out


def ring(m, y0, y1, rgb, xr=None, zr=None, shade=0.06, ref_y=None, thick=1):
    """Fill empty voxels next to the model in each layer y0..y1 (a band round a head or waist).
    ref_y: take the outline from this layer instead (so a band can sit just above a head)."""
    X, Y, Z = m.c.shape
    for y in range(y0, y1 + 1):
        src = m.c[:, ref_y if ref_y is not None else y, :] != 0
        cur = src.copy()
        for _ in range(thick):
            grown = cur.copy()
            grown[1:, :] |= cur[:-1, :]; grown[:-1, :] |= cur[1:, :]
            grown[:, 1:] |= cur[:, :-1]; grown[:, :-1] |= cur[:, 1:]
            cur = grown
        add = cur & ~src if ref_y is None else cur & ~src | (src & (m.c[:, y, :] == 0) & False)
        for x, z in zip(*np.nonzero(add)):
            if xr and not (xr[0] <= x <= xr[1]): continue
            if zr and not (zr[0] <= z <= zr[1]): continue
            if m.c[x, y, z] == 0:
                m.box(x, y, z, x, y, z, rgb, shade=shade)


def back_z(m, y, x0, x1):
    zs = np.nonzero(m.c[x0:x1 + 1, y, :])[1]
    return zs.min() if len(zs) else None


def front_z(m, y, x0, x1):
    zs = np.nonzero(m.c[x0:x1 + 1, y, :])[1]
    return zs.max() if len(zs) else None


def cape(m, ytop, ybot, x0, x1, rgb, dark, hem=None, flare=6, gap=1, depth=2):
    """A cape hanging behind the body from ytop to ybot, flaring by `flare` voxels each side at the hem."""
    backs = {}
    for y in range(ybot, ytop + 1):
        b = back_z(m, y, x0, x1)
        backs[y] = b if b is not None else 99
    for y in range(ybot, ytop + 1):
        t = (ytop - y) / max(1, ytop - ybot)
        f = int(round(flare * t))
        zb = min(backs[yy] for yy in range(max(ybot, y - 6), min(ytop, y + 6) + 1)) - gap
        for x in range(x0 - f, x1 + f + 1):
            fold = ((x - x0 + 100) // 3) % 2
            col = dark if fold else rgb
            m.box(x, y, zb - depth + 1 - fold, x, y, zb - fold, col, only_empty=True, shade=0.05)
    if hem:
        for x in range(x0 - flare, x1 + flare + 1):
            zs = np.nonzero(m.c[x, ybot, :])[0]
            if len(zs): m.box(x, ybot, zs.min(), x, ybot, zs.min() + depth, hem, only_full=True)
