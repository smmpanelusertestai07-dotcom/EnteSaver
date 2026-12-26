#!/usr/bin/env python3
"""The guns as the page GUNS and the gun pick show them, up close (our own work, from our own models).

    python3 paint_guns.py <work folder> [id ...]        (every gun without ids; then: python3 pack_guns.py <work folder> [id ...])

The models in the fighters' hands (assets/props/weapon_<id>.glb, tools/props/build_*.py) have one plain colour a part: right for a gun seen
at arm's length, plain for one that fills the screen. This script unfolds such a model face by face and gives every point of its skin a
surface, worked out by rules from the shape itself, no picture drawn or bought: brushed steel rubbed bare at the edges that stand out,
moulded parts with grey worn corners, oiled wood with its grain along the gun, paint chipped to the metal, shade and dust where another part
is near; then screws in the corners of its flat plates, and our own mark (a drop over two waves) on its widest field, both sides.
It writes <id>.mesh.npz, <id>.base.png (colour), <id>.mask.png (roughness, metal, height) and <id>.pick.png (the gun's picture for the
cards); pack_guns.py makes the game's files from them. Same model, same files (the seeds are fixed); about ten seconds a gun."""
import ast
import io
import json
import math
import os
import struct
import sys

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
MODELS = os.path.join(HERE, '..', '..', 'assets', 'props', 'weapon_%s.glb')
SIDE = 1024         # the surface picture, wide and high
METAL, WOOD = {'GunMetal', 'Steel', 'Brass', 'Chrome'}, {'Wood', 'Walnut', 'Amber', 'Oak'}
PAINT = {'Orange', 'Yellow', 'Red', 'Teal'}
PLATES = METAL | {'Graphite'}                  # (the parts that are screwed on)
STEP = 0.002        # the grid on which a gun's side is looked at for them (m)
GUNS = ['ar', 'smg', 'lever', 'sg', 'pistol', 'sniper', 'ak', 'groza', 'bizon', 'm1917', 'sks', 'kar98k', 'sidearm']


def palette():
    """The gun models' colours by name (tools/props/gunlib.py, read as text: it is a script for Blender)."""
    with open(os.path.join(HERE, '..', 'props', 'gunlib.py'), encoding='utf-8') as f:
        for n in ast.parse(f.read()).body:
            if isinstance(n, ast.Assign) and getattr(n.targets[0], 'id', '') == 'PALETTE':
                rows = ast.literal_eval(n.value)
                return [r[0] for r in rows], np.array([[int(r[1].lstrip('#')[k:k + 2], 16) for k in (0, 2, 4)] for r in rows], float)
    raise SystemExit('no PALETTE in gunlib.py')


def model(gid):
    """Corners, normals, picture places (upwards), triangles and the two swatch pictures; the length along y, up along z."""
    with open(MODELS % gid, 'rb') as f:
        d = f.read()
    n = struct.unpack('<I', d[12:16])[0]
    j, b = json.loads(d[20:20 + n]), d[28 + n:]

    def numbers(i):
        a = j['accessors'][i]
        v = j['bufferViews'][a['bufferView']]
        kind = {5126: np.float32, 5123: np.uint16, 5125: np.uint32}[a['componentType']]
        wide = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3}[a['type']]
        return np.frombuffer(b, kind, a['count'] * wide, v.get('byteOffset', 0) + a.get('byteOffset', 0)).reshape(-1, wide)
    p = j['meshes'][0]['primitives'][0]
    pictures = []
    for im in j['images']:
        v = j['bufferViews'][im['bufferView']]
        at = v.get('byteOffset', 0)
        pictures.append(Image.open(io.BytesIO(b[at:at + v['byteLength']])).convert('RGB'))
    pos, nor, uv = (numbers(p['attributes'][k]) for k in ('POSITION', 'NORMAL', 'TEXCOORD_0'))
    turn = lambda a: np.stack([a[:, 0], -a[:, 2], a[:, 1]], 1).astype(np.float64)
    return turn(pos), turn(nor), np.stack([uv[:, 0], 1 - uv[:, 1]], 1), numbers(p['indices']).reshape(-1, 3).astype(np.int32), pictures


def lin(c):
    return np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4)


def srgb(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= .0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - .055)


def ramp(x, a, b):
    return np.clip((x - a) / (b - a), 0, 1)


def smooth(x, a, b):
    t = ramp(x, a, b)
    return t * t * (3 - 2 * t)


def mix(k, a, b):
    k = k[:, None] if k.ndim == 1 else k
    return a * (1 - k) + b * k


def lattice(i, j, k, seed):
    u = np.uint32
    h = i.astype(u) * u(374761393) + j.astype(u) * u(668265263) + k.astype(u) * u(2147483647) + u(seed * 7919 & 0xffffffff)
    h = (h ^ (h >> u(13))) * u(1274126177)
    h ^= h >> u(16)
    return (h & u(0xffff)).astype(np.float32) / 65535.


def noise(p, by, octaves, seed):
    """Soft noise at the places p (m), `by` waves a metre along each axis, about 0.05 to 0.95."""
    q, total, weight, k = p * np.array(by, np.float32), 0, 0, 1.
    for o in range(octaves):
        at = q * 2 ** o + seed * 3.7 + o * 11.3
        i = np.floor(at).astype(np.int32)
        f = (at - i).astype(np.float32)
        f = f * f * (3 - 2 * f)
        for a in (0, 1):
            for b in (0, 1):
                for c in (0, 1):
                    w = (f[:, 0] if a else 1 - f[:, 0]) * (f[:, 1] if b else 1 - f[:, 1]) * (f[:, 2] if c else 1 - f[:, 2])
                    total = total + lattice(i[:, 0] + a, i[:, 1] + b, i[:, 2] + c, int(seed * 10) + o) * w * k
        weight += k
        k *= .5
    return .5 + (total / weight - .5) * .9


def edges_and_pieces(corners, normals, swatch):
    """Which edges of every triangle stand out (they wear), and the flat piece each triangle belongs to."""
    key = np.unique(np.rint(corners.reshape(-1, 3) * 2e4).astype(np.int64), axis=0, return_inverse=True)[1].reshape(-1, 3)
    middle, of = corners.mean(1), {}
    for t, (a, b, c) in enumerate(key):
        for e, (x, y) in enumerate(((b, c), (c, a), (a, b))):
            of.setdefault((min(x, y), max(x, y)), []).append((t, e))
    sharp, up = np.zeros((len(corners), 3), bool), np.arange(len(corners))

    def root(i):
        while up[i] != i:
            up[i] = up[up[i]]
            i = up[i]
        return i
    for v in of.values():
        if len(v) == 1:
            sharp[v[0]] = True
        for x in range(len(v)):
            for y in range(x + 1, len(v)):
                (i, a), (j, b) = v[x], v[y]
                same = normals[i] @ normals[j]
                if same > .9995 and swatch[i] == swatch[j]:
                    up[root(i)] = root(j)
                elif same < .93 and (middle[j] - middle[i]) @ normals[i] < 0:
                    sharp[i, a] = sharp[j, b] = True
    return sharp, np.unique([root(i) for i in range(len(corners))], return_inverse=True)[1]


def unfold(corners, normals, piece):
    """The triangles' places in the picture (pixels) and the pixels a metre: every piece flat, its grain way along the picture."""
    places, boxes = np.zeros((len(corners), 3, 2)), []
    for c in range(piece.max() + 1):
        m = np.where(piece == c)[0]
        n = normals[m[0]]
        for axis in ((0, 1., 0), (0, 0, 1.), (1., 0, 0)):
            u = np.array(axis) - n * (n @ np.array(axis))
            if np.linalg.norm(u) > .35:
                break
        u /= np.linalg.norm(u)
        q = np.stack([corners[m] @ u, corners[m] @ np.cross(n, u)], -1)
        q -= q.reshape(-1, 2).min(0)
        places[m] = q
        boxes.append(q.reshape(-1, 2).max(0))
    boxes, gap = np.array(boxes), 5
    scale = min(math.sqrt(.80 * SIDE * SIDE / boxes.prod(1).sum()), (SIDE - 2 * gap) / boxes.max())
    while True:
        x = y = gap
        row, at, fits = 0, np.zeros((len(boxes), 2)), True
        for c in np.argsort(-boxes[:, 1]):
            w, h = np.ceil(boxes[c] * scale) + gap
            if x + w > SIDE - 1:
                x, y, row = gap, y + row, 0
            if y + h > SIDE - 1:
                fits = False
                break
            at[c] = (x, y)
            x, row = x + w, max(row, h)
        if fits:
            return places * scale + at[piece][:, None], scale
        scale *= .97


def texels(places, sharp, scale):
    """For every pixel its triangle (2.6 pixels beyond the edge too), its place in it, and how far the next worn edge is (m)."""
    best, tri = np.full((SIDE, SIDE), -9.), np.zeros((SIDE, SIDE), np.int32)
    share, far = np.zeros((SIDE, SIDE, 3), np.float32), np.full((SIDE, SIDE), 9., np.float32)
    for t, (x, y) in enumerate(places.transpose(0, 2, 1)):
        area = (x[1] - x[0]) * (y[2] - y[0]) - (x[2] - x[0]) * (y[1] - y[0])
        if abs(area) < 1e-6:
            continue
        box = np.s_[max(int(y.min()) - 2, 0):min(int(y.max()) + 4, SIDE), max(int(x.min()) - 2, 0):min(int(x.max()) + 4, SIDE)]
        gx, gy = np.meshgrid(np.arange(box[1].start, box[1].stop) + .5, np.arange(box[0].start, box[0].stop) + .5)
        w1 = ((gx - x[0]) * (y[2] - y[0]) - (x[2] - x[0]) * (gy - y[0])) / area
        w2 = ((x[1] - x[0]) * (gy - y[0]) - (gx - x[0]) * (y[1] - y[0])) / area
        w = np.stack([1 - w1 - w2, w1, w2], -1)
        long = np.array([math.hypot(x[a] - x[b], y[a] - y[b]) for a, b in ((2, 1), (0, 2), (1, 0))])
        d = w * (abs(area) / np.maximum(long, 1e-6))
        inside = np.minimum(d.min(2), 0)
        k = (d.min(2) > -2.6) & (inside > best[box])
        best[box][k], tri[box][k], share[box][k] = inside[k], t, w[k]
        far[box][k] = np.maximum(np.where(sharp[t], d, 1e4).min(2) / scale, 0)[k]
    return best > -8, tri, share, far


def near_parts(p, n):
    """1 where nothing stands before a place of the skin, 0 in a deep corner: the gun in cells of 3 mm, looked at 9.5 mm away."""
    cell, low = .003, p.min(0) - .03
    size = np.ceil((p.max(0) + .03 - low) / cell).astype(int) + 1
    full = np.zeros(size, np.float32)
    full[tuple(((p - low) / cell).astype(int).T)] = 1
    for axis in range(3):
        full = sum(np.roll(full, k, axis) for k in range(-2, 3)) / 5
    return 1 - np.clip(full[tuple(np.clip(((p + n * .0095 - low) / cell).astype(int), 0, size - 1).T)] * 3.2, 0, 1)


def colours(p, c, rough, name, far, shade):
    """The colour (linear), roughness and height of every place, by its part's name in the palette."""
    big, mid = noise(p, (9, 9, 9), 3, 1.3), noise(p, (60, 60, 60), 4, 4.1)
    brush, patch = noise(p, (900, 26, 900), 2, 7.), big * .65 + mid * .35
    worn = (1 - smooth(far + (mid - .5) * .0022, .0003, .0019)) * ramp(shade, .25, .7)
    base, r, h = np.zeros_like(c), rough.copy(), np.full(len(p), .4, np.float32)
    metal, wood, paint, lens = (np.isin(name, list(k)) for k in (METAL, WOOD, PAINT, {'Lens'}))
    a = np.where(metal)[0]
    line = ramp(noise(p[a], (640, 14, 900), 1, 12.), .86, .92) * ramp(big[a], .50, .62)
    bare = np.minimum(worn[a] * ramp(mid[a], .30, .52) + line * .35, 1)
    steel = mix(ramp(brush[a] * .45 + patch[a] * .55, .36, .64), c[a] * .52, np.minimum(c[a] * 1.5, 1))
    base[a] = mix(bare, steel, np.where((name[a] == 'Brass')[:, None], np.array([.80, .62, .30]), np.array([.46, .44, .40])))
    r[a], h[a] = rough[a] * .86 + (patch[a] - .5) * .5 - bare * .10, .42 + brush[a] * .22
    a = np.where(wood)[0]
    own, bent = c[a] * np.array([.52, .47, .42]), p[a].copy()
    for axis, seed in ((0, 21.), (2, 22.)):
        bent[:, axis] += (noise(p[a], (14, 5, 14), 2, seed) - .5) * .02
    pores = ramp(noise(p[a], (1000, 18, 1000), 1, 9.), .66, .80)
    base[a] = mix(pores * .55, mix(ramp(noise(bent, (95, 4.2, 95), 5, 3.), .34, .66), own * .42, own * 1.45), own * .22)
    base[a] = mix(worn[a] * ramp(mid[a], .3, .6), base[a], np.minimum(own * np.array([1, 1.15, 1.4]) * 2.1, 1))
    r[a], h[a] = .40 + pores * .25 - worn[a] * .08, .55 - pores * .35
    a = np.where(paint)[0]
    chip = ramp(worn[a] * .55 + mid[a], .86, .94)
    base[a] = mix(chip, mix(patch[a], c[a] * .78, np.minimum(c[a] * 1.12, 1)), np.array([.055, .058, .062]))
    r[a], h[a] = rough[a] + (patch[a] - .5) * .3, .6 - chip * .4
    a = np.where(~(metal | wood | paint))[0]            # moulded parts and rubber: grey where hands and slings rub
    base[a] = mix(ramp(patch[a], .38, .62), c[a] * .72, np.minimum(c[a] * 1.45, 1))
    base[a] = mix(worn[a] * ramp(mid[a], .28, .60), base[a], np.minimum(c[a] * 2.6 + .035, 1))
    r[a], h[a] = rough[a] + (patch[a] - .5) * .36, .3 + ramp(noise(p[a], (900, 900, 900), 1, 2.2), .35, .65) * .4
    a = np.where(lens)[0]
    base[a] = mix(ramp(big[a], .35, .65), np.array([.010, .050, .060]), np.array([.03, .16, .17]))
    r[a], h[a] = .06, .5
    return mix((1 - shade) * ramp(mid, .42, .62) * .13, base, np.array([.15, .13, .105])) * (.30 + .70 * shade)[:, None], r, h


def nearest(x, y, far, wide, high):
    """A view of wide x high cells: for each the nearest triangle (-1: none) and the place in it. x, y (cells) and far: (triangles, 3)."""
    depth, tri, share = np.full((high, wide), 1e9), np.full((high, wide), -1), np.zeros((high, wide, 3))
    for t in range(len(x)):
        (xa, xb, xc), (ya, yb, yc) = x[t], y[t]
        area = (yb - yc) * (xa - xc) + (xc - xb) * (ya - yc)
        box = np.s_[max(int(y[t].min()), 0):min(int(y[t].max()) + 2, high), max(int(x[t].min()), 0):min(int(x[t].max()) + 2, wide)]
        if abs(area) < 1e-9 or box[0].stop <= box[0].start or box[1].stop <= box[1].start:
            continue
        gx, gy = np.meshgrid(np.arange(box[1].start, box[1].stop) + .5, np.arange(box[0].start, box[0].stop) + .5)
        u = ((yb - yc) * (gx - xc) + (xc - xb) * (gy - yc)) / area
        v = ((yc - ya) * (gx - xc) + (xa - xc) * (gy - yc)) / area
        w = np.stack([u, v, 1 - u - v], -1)
        z = w @ far[t]
        k = (w.min(-1) >= -1e-6) & (z < depth[box])
        depth[box][k], tri[box][k], share[box][k] = z[k], t, w[k]
    return tri, share


def regions(x, kind):
    """Connected flat fields of one swatch and one height: a list of masks. x: the surface's height, kind: its swatch (-1: not flat)."""
    left = kind >= 0
    out = []
    while left.any():
        seed = tuple(np.argwhere(left)[0])
        m = np.zeros(x.shape, bool)
        m[seed] = True
        like = left & (kind == kind[seed]) & (np.abs(x - x[seed]) < 0.0003)
        while True:
            g = m.copy()
            g[1:] |= m[:-1]
            g[:-1] |= m[1:]
            g[:, 1:] |= m[:, :-1]
            g[:, :-1] |= m[:, 1:]
            g &= like
            if (g == m).all():
                break
            m = g
        left &= ~m
        if m.sum() * STEP * STEP > 0.00012:
            out.append(m)
    return out


def depth(m):
    """How far each cell of the field is from its edge (cells)."""
    d = np.zeros(m.shape, int)
    a = np.pad(m, 1)
    k = 0
    while a.any():
        k += 1
        d[a[1:-1, 1:-1]] = k
        a = a & np.roll(a, 1, 0) & np.roll(a, -1, 0) & np.roll(a, 1, 1) & np.roll(a, -1, 1)
    return d


def places(ys, zs, x, kind, names, painted):
    """The screws' places (y, z, x: in the corners of the metal plates, never close together) and the mark's (the widest field that is
    not painted: how far its middle is from its edge, y, z, x, its cell; None without one)."""
    screws, best = [], None
    fields = sorted(regions(x, kind), key=lambda m: -m.sum())
    for m in fields:
        name = names[kind[tuple(np.argwhere(m)[0])]]
        d = depth(m)
        i, j = np.unravel_index(np.argmax(d), d.shape)
        room = d[i, j] * STEP
        if name not in painted and (best is None or room > best[0] + 0.0015):
            best = (room, ys[i], zs[j], x[i, j], i, j)
        if name not in PLATES or d.max() < 4:
            continue
        ring = np.argwhere(d == 4)
        corner = []
        for i, j in ring:
            a = m[max(i - 6, 0):i + 7, max(j - 6, 0):j + 7]
            corner.append(a.sum())
        for k in np.argsort(corner, kind='stable'):
            i, j = ring[k]
            if corner[k] > 0.72 * 169 or len(screws) >= 7:
                break
            p = (ys[i], zs[j], x[i, j])
            if all(math.hypot(p[0] - q[0], p[1] - q[1]) > 0.034 for q in screws):
                screws.append(p)
    if best is not None:
        screws = [s for s in screws if math.hypot(s[0] - best[1], s[1] - best[2]) > best[0] + 0.004]
    return screws, best


def mark_size(best):
    return min(max(best[0] * 1.25, 0.010), 0.034)


def side(corners, flat, part, sx):
    """What one looks at from the side sx, on a grid of STEP: the surface's x, and its part's number where it is flat (else -1)."""
    low, high = corners.reshape(-1, 3).min(0), corners.reshape(-1, 3).max(0)
    ys, zs = np.arange(low[1], high[1], STEP) + STEP / 2, np.arange(low[2], high[2], STEP) + STEP / 2
    tri, share = nearest((corners[..., 1] - low[1]) / STEP, (corners[..., 2] - low[2]) / STEP, -sx * corners[..., 0], len(ys), len(zs))
    x = np.where(tri >= 0, (share * corners[tri, :, 0]).sum(-1), np.nan)
    kind = np.where((tri >= 0) & (flat[tri, 0] * sx > .995), part[tri], -1)
    return ys, zs, np.where(kind >= 0, x, np.nan).T, kind.T


def drop_and_waves(a, b):
    """How far inside our own mark (a drop over two waves; shares of its size) the place a, b is: below 0 outside."""
    t = np.linspace(.62 * math.pi, -.62 * math.pi, 13)
    ring = np.array([(0, .52)] + [(.17 * math.sin(k), .17 - .17 * math.cos(k)) for k in t])[::-1]
    drop = np.full(a.shape, 9.)
    for p, q in zip(ring, np.roll(ring, -1, 0)):
        d = (q - p) / np.linalg.norm(q - p)
        drop = np.minimum(drop, d[0] * (b - p[1]) - d[1] * (a - p[0]))
    waves = [np.minimum(.0425 - abs(b - low - .0425 - .055 * np.sin(a / .52 * 2 * math.pi)), .52 - abs(a)) for low in (-.16, -.36)]
    return np.maximum(drop, np.maximum(*waves))


def fittings(p, n, sx, screws, best, turns, pixel, base, rough, metal, high):
    """The side's screws (a rubbed head in a dark seat, its slot turned as chance will) and the mark, painted over the finished skin."""
    def on(x, y, z, wide):
        return np.where((n[:, 0] * sx > .99) & (abs(p[:, 0] - x) < .0005) & (abs(p[:, 1] - y) < wide) & (abs(p[:, 2] - z) < wide))[0]

    def cover(inside):
        return np.clip(inside / pixel + .5, 0, 1)
    for (y, z, x), turn in zip(screws, turns):
        a = on(x, y, z, .006)
        dy, dz = p[a, 1] - y, p[a, 2] - z
        far, along, across = np.hypot(dy, dz), math.cos(turn) * dy + math.sin(turn) * dz, math.cos(turn) * dz - math.sin(turn) * dy
        head, slot = cover(.0031 - far), np.minimum(cover(.0023 - abs(along)), cover(.00055 - abs(across)))
        for k, colour, r, m, h in ((cover(.0040 - far) * .7, (.010, .011, .012), .7, .2, .25), (head, (.30, .31, .32), .34, .9, .62),
                                   (head * slot, (.006, .006, .007), .7, .2, .2)):
            base[a] = mix(k, base[a], np.array(colour))
            for channel, value in ((rough, r), (metal, m), (high, h)):
                channel[a] += (value - channel[a]) * k
    if best is not None:
        size = mark_size(best)
        a = on(best[3], best[1], best[2], size * .6)
        ink = cover(drop_and_waves((p[a, 1] - best[1]) * sx / size, (p[a, 2] - best[2]) / size) * size)
        ink = ink * (1 - .8 * ramp(noise(p[a], (260, 260, 260), 3, 4.1), .60, .74))      # (worn where hands were)
        base[a] = mix(ink, base[a], np.array([.68, .61, .43]))
        rough[a] += (.55 - rough[a]) * ink
        metal[a] *= 1 - ink


def paint(work, gid, names, table):
    pos, nor, uv, tri, swatches = model(gid)
    corners = pos[tri]
    flat = np.cross(corners[:, 1] - corners[:, 0], corners[:, 2] - corners[:, 0])
    area = np.linalg.norm(flat, axis=1)
    tri, corners, flat = tri[area > 1e-10], corners[area > 1e-10], flat[area > 1e-10] / area[area > 1e-10][:, None]
    flat[(flat * nor[tri].mean(1)).sum(1) < 0] *= -1
    at = uv[tri].mean(1)
    colour, metal = (np.asarray(s)[np.clip(((1 - at[:, 1]) * s.height).astype(int), 0, s.height - 1),
                                   np.clip((at[:, 0] * s.width).astype(int), 0, s.width - 1)] / 255. for s in swatches[:2])
    number = np.array([int(np.argmin(((table - q * 255) ** 2).sum(1))) for q in colour])
    part = np.array(names)[number]
    sharp, piece = edges_and_pieces(corners, flat, (colour * 255).astype(int) @ np.array([65536, 256, 1]))
    flat_out, scale = unfold(corners, flat, piece)
    on, t, share, far = texels(flat_out, sharp, scale)
    t, share = t[on], share[on].astype(np.float64)
    p = np.einsum('ij,ijk->ik', share, corners[t]).astype(np.float32)
    n = np.einsum('ij,ijk->ik', share, nor[tri][t])
    n /= np.linalg.norm(n, axis=1, keepdims=True) + 1e-9
    base, rough, high = colours(p, lin(colour[t]).astype(np.float32), metal[t][:, 1], part[t], far[on], near_parts(p, n))
    steel, chance, count = metal[t][:, 2].copy(), np.random.default_rng(sum(gid.encode())), 0
    for sx in (1, -1):
        screws, best = places(*side(corners, flat, number, sx), names, PAINT)
        fittings(p, n, sx, screws, best, chance.uniform(0, math.pi, len(screws)), 1 / scale, base, rough, steel, high)
        count += len(screws)
    for name, a, size in (('base', srgb(base), SIDE), ('mask', np.stack([np.clip(rough, .05, 1), steel, np.clip(high, 0, 1)], 1), SIDE // 2)):
        page = np.zeros((SIDE, SIDE, 3))
        page[on], page[~on] = a, np.median(a[::997], 0)
        Image.fromarray((page * 255 + .5).astype(np.uint8)).resize((size, size), Image.BOX).save(os.path.join(work, '%s.%s.png' % (gid, name)))
    np.savez(os.path.join(work, gid + '.mesh.npz'), pos=corners.reshape(-1, 3).astype(np.float32), nor=nor[tri].reshape(-1, 3).astype(np.float32),
             uv=np.stack([flat_out[..., 0] / SIDE, 1 - flat_out[..., 1] / SIDE], -1).reshape(-1, 2).astype(np.float32),
             tri=np.arange(len(tri) * 3, dtype=np.int32).reshape(-1, 3))
    pick(work, gid)
    print('%-8s %d pieces, %.0f pixels a metre, %d screws' % (gid, piece.max() + 1, scale, count), flush=True)


PICK_WIDE, PICK_HIGH, PICK_EDGE, PICK_FINER = 512, 288, 2, 3       # the cards' picture: at most so large, clear at its sides, painted finer
LAMPS = (((-1, -1.6, 1.5), (2.6, 2.184, 1.612)), ((1.3, 1.1, .9), (2.2, 1.716, 1.1)), ((-.9, 1.2, .5), (.975, 1.235, 1.235)), ((.9, -1.9, -.5), (.496, .72, .72)))


def pick(work, gid):
    """The gun's picture for the cards from its finished surfaces: a warm key, a thin warm rim, a cool sky. It is turned 12 degrees and its
    muzzle lifted (a long gun more, so that it uses a card's height too), and the picture ends where the gun ends (PICK_EDGE): a card is
    filled by the gun, not by the empty room round it."""
    m = np.load(os.path.join(work, gid + '.mesh.npz'))
    base, mask = (np.asarray(Image.open(os.path.join(work, '%s.%s.png' % (gid, k))).convert('RGB')) / 255. for k in ('base', 'mask'))
    a, tri = math.radians(-90 + 12), m['tri']
    lift = math.radians(18 if np.ptp(m['pos'][:, 1]) > 2 * np.ptp(m['pos'][:, 2]) else 8)
    turn = np.array([[math.cos(lift), 0, -math.sin(lift)], [0, 1, 0], [math.sin(lift), 0, math.cos(lift)]]) @ np.array(
        [[math.cos(a), -math.sin(a), 0], [math.sin(a), math.cos(a), 0], [0, 0, 1]])
    q, n = m['pos'] @ turn.T, m['nor'] @ turn.T
    q -= (q[tri].reshape(-1, 3).min(0) + q[tri].reshape(-1, 3).max(0)) / 2
    full, edge = np.ptp(q[tri].reshape(-1, 3), axis=0), 2 * PICK_EDGE * PICK_FINER
    scale = min((PICK_WIDE * PICK_FINER - edge) / full[0], (PICK_HIGH * PICK_FINER - edge) / full[2])
    wide, high = (PICK_FINER * math.ceil((full[k] * scale + edge) / PICK_FINER - 1e-6) for k in (0, 2))
    at, share = nearest(q[tri, 0] * scale + wide / 2, high / 2 - q[tri, 2] * scale, q[tri, 1], wide, high)
    on = at >= 0
    corner, share = tri[at[on]], share[on][:, :, None]
    normal, place = (n[corner] * share).sum(1), (m['uv'][corner] * share).sum(1)
    n = normal / (np.linalg.norm(normal, axis=1, keepdims=True) + 1e-9)
    n[n[:, 1] > 0] *= -1
    read = lambda im: im[np.clip(((1 - place[:, 1]) * im.shape[0]).astype(int), 0, im.shape[0] - 1),
                         np.clip((place[:, 0] * im.shape[1]).astype(int), 0, im.shape[1] - 1)]
    c, k = lin(read(base)), read(mask)
    r, metal, eye = np.clip(k[:, 0], .15, 1), k[:, 1:2], np.array([0, -1., 0])
    shine, own = .04 * (1 - metal) + c * metal, c * (1 - metal)
    light = (own * .55 + shine * 1.1) * np.array([.30, .36, .38]) * (.45 + .9 * (n[:, 2:3] * .5 + .5))
    power = np.clip((2 / r ** 4 - 2)[:, None], 1, 400)
    for toward, colour in LAMPS:
        toward = np.array(toward) / np.linalg.norm(toward)
        half = (toward + eye) / np.linalg.norm(toward + eye)
        gloss = shine * (power + 8) / 8 * np.clip(n @ half, 0, 1)[:, None] ** power * .35
        light += np.array(colour) * np.clip(n @ toward, 0, 1)[:, None] * (own + gloss)
    out = np.zeros((high, wide, 4))
    out[on, :3], out[..., 3] = srgb(light), on
    Image.fromarray((out * 255 + .5).astype(np.uint8)).save(os.path.join(work, gid + '.pick.png'))


if __name__ == '__main__':
    NAMES, TABLE = palette()
    os.makedirs(sys.argv[1], exist_ok=True)
    for one in sys.argv[2:] or GUNS:
        paint(sys.argv[1], one, NAMES, TABLE)
