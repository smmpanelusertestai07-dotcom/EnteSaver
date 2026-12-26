# The card behind the lobby's stage (Resources/Art/UI/lobby_skyline.png), painted with numpy alone: the last step of
# monsoon_hall.py's view yard. It takes that view's clouds and gives them the colours of a clear monsoon evening, deep blue above
# and warm over the ground, with cream light on the clouds' edges; then it paints the works before them, clear of the haze, with
# their small lit windows, and last the card's soft edges.
# Alone, from a picture of the clouds:   python3 Tools/look/yard_card.py <clouds.png> <out.png>
import math

import numpy as np

# the card: 215 m wide, 99.18 m before the lobby's camera, 14 m to the right, its lower 8 % under the ground (LobbyStage.SKYLINE_*)
WIDE, AWAY, RIGHT, EYE_Y, EYE_Z = 215.0, 99.18, 14.0, -3.18, 0.95

# colours by the row of a card 384 high, as the picture has them (the lobby's look makes them a little darker and stronger)
CLEAR = [(0, "435A6A"), (42, "4B697F"), (123, "61869C"), (205, "8FA3A6"), (250, "D3B18D"), (300, "E4B182"), (354, "DAA87E"), (384, "C99C7C")]
DEEP = [(0, "384E5C"), (42, "3A5362"), (123, "466678"), (205, "66808D"), (250, "A18E85"), (300, "CA9D79"), (384, "B98F74")]
LIT = [(0, "7E9AAA"), (42, "93B2BE"), (100, "DED4C3"), (160, "F6DFBE"), (220, "FFE3B8"), (300, "FFD9A6"), (384, "F0C49A")]
LIT_SHARE = [(0, 0.25), (42, 0.38), (100, 0.65), (160, 0.85), (230, 0.75), (300, 0.4), (384, 0.2)]
DARK_SHARE, FAR_SIDE = 0.85, 0.4                # how dark a dark cloud gets; what the side away from the sun has of its light

HAZE, HAZE_FROM, MIST = 0.0050, 92.0, 3.0       # the air before the works: per metre, from this many metres on; the mist's height
WALL, BRICK, ROOF, PANE, LEAF, WOOD, SUNLIT = "4C605E", "6B544B", "43565B", "3B4A4D", "3A5246", "3A4745", "FFD9A0"
WINDOW, WINDOW_MIDDLE = "F0A21C", "FFD27A"


def rgb(h):
    return np.array([int(h[i:i + 2], 16) for i in (0, 2, 4)], np.float32) / 255.0


def ramp(at, stops):
    p, c = [s[0] for s in stops], np.stack([rgb(s[1]) for s in stops])
    return np.stack([np.interp(at, p, c[:, k]) for k in range(3)], -1).astype(np.float32)


def soft(a, ry, rx):
    """Three box blurs, the edges held."""
    for ax, r in ((0, int(ry)), (1, int(rx))):
        if r < 1:
            continue
        for _ in range(3):
            pad = [(0, 0)] * a.ndim
            pad[ax] = (r + 1, r)
            c = np.cumsum(np.pad(a, pad, "edge"), ax, np.float64)
            n = a.shape[ax]
            a = ((np.take(c, np.arange(2 * r + 1, 2 * r + 1 + n), ax) - np.take(c, np.arange(n), ax)) / (2 * r + 1)).astype(np.float32)
    return a


def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


class Card:
    def __init__(self, clouds, seed=7):
        self.h, self.w = clouds.shape[:2]
        self.k = self.h / 384.0
        self.random = np.random.RandomState(seed)
        self.row = (np.arange(self.h) + 0.5) / self.k
        self.sky(clouds)

    # ------------------------------------------------ the sky
    def sky(self, clouds):
        light = clouds @ np.array([0.30, 0.59, 0.11], np.float32)
        warm = clouds[..., 0] - clouds[..., 2]
        rel = light - soft(light, 26 * self.k, 60 * self.k)
        rel = np.clip(rel / (1.7 * (np.sqrt(soft(rel * rel, 60 * self.k, 110 * self.k)) + 0.012)), -1.0, 1.0)
        x = (np.arange(self.w) + 0.5) / self.w
        side = (FAR_SIDE + (1 - FAR_SIDE) * np.clip((x - 0.12) / 0.62, 0.0, 1.0) ** 1.2)[None, :, None]
        clear, deep, lit = (ramp(self.row, c)[:, None, :] for c in (CLEAR, DEEP, LIT))
        dark = np.clip(-rel, 0.0, 1.0)[..., None] ** 1.1 * DARK_SHARE
        share = np.interp(self.row, [s[0] for s in LIT_SHARE], [s[1] for s in LIT_SHARE])[:, None, None].astype(np.float32)
        bright = np.clip((np.clip(rel, 0.0, 1.0)[..., None] ** 1.3 * (0.45 + 0.55 * side) + 1.6 * np.clip(warm - 0.06, 0.0, 0.3)[..., None] * side) * share, 0.0, 1.0)
        c = clear * (1 - dark) + deep * dark
        self.p = np.clip(c * (1 - bright) + lit * bright, 0.0, 1.0).astype(np.float32)
        self.air = soft(self.p, 6 * self.k, 60 * self.k)         # what the haze before a far thing looks like: the sky round it

    # ------------------------------------------------ the works
    def at(self, x, y, z):
        d = (y - EYE_Y) / AWAY
        u, v = x / d, (z - EYE_Z) / d + EYE_Z
        high = WIDE * self.h / self.w
        return (u - RIGHT + WIDE / 2) / WIDE * self.w, (high * 0.92 - v) / high * self.h

    def cover(self, poly, ss=4):
        """What of each pixel a polygon (card pixels) covers: (row, column, share)."""
        p = np.asarray(poly, float)
        c0, r0 = np.maximum(np.floor(p.min(0)).astype(int) - 1, 0)
        c1, r1 = np.ceil(p.max(0)).astype(int) + 1
        c1, r1 = min(c1, self.w), min(r1, self.h)
        if c1 <= c0 or r1 <= r0:
            return 0, 0, np.zeros((0, 0), np.float32)
        x = (np.arange((c1 - c0) * ss) + 0.5) / ss + c0
        y = (np.arange((r1 - r0) * ss) + 0.5) / ss + r0
        inside = np.zeros((len(y), len(x)), bool)
        for (xa, ya), (xb, yb) in zip(p, np.roll(p, -1, 0)):
            if ya == yb:
                continue
            crossing = (y >= min(ya, yb)) & (y < max(ya, yb))
            inside[crossing] ^= x[None, :] < (xa + (y[crossing] - ya) * (xb - xa) / (yb - ya))[:, None]
        return r0, c0, inside.reshape(r1 - r0, ss, c1 - c0, ss).mean((1, 3)).astype(np.float32)

    def lay(self, r0, c0, share, colour, y, mist=True):
        """`colour` over the picture where `share` is, with the air of `y` metres before it."""
        r1, c1 = r0 + share.shape[0], c0 + share.shape[1]
        air = self.air[r0:r1, c0:c1]
        haze = 1.0 - math.exp(-max(y - HAZE_FROM, 0.0) * HAZE)
        if mist:
            ground = self.at(0.0, y, 0.0)[1]
            metre = self.h / (WIDE * self.h / self.w) / ((y - EYE_Y) / AWAY)
            z = (ground - (np.arange(r0, r1) + 0.5)) / metre
            low = np.clip(1.0 - z / MIST, 0.0, 1.0) ** 2 * 0.8
            haze = (1.0 - (1.0 - haze) * (1.0 - low))[:, None, None]
        c = colour * (1.0 - haze) + air * haze
        a = share[..., None]
        self.p[r0:r1, c0:c1] = self.p[r0:r1, c0:c1] * (1.0 - a) + c * a

    def poly(self, points, colour, y, mist=True):
        r0, c0, share = self.cover([self.at(*p) for p in points])
        if share.size:
            self.lay(r0, c0, share, rgb(colour) if isinstance(colour, str) else colour, y, mist)

    def line(self, a, b, thick, colour, y):
        """A bar `thick` metres wide from a to b (points of the yard), as the camera sees it."""
        (xa, ya), (xb, yb) = self.at(*a), self.at(*b)
        long_ = max(math.hypot(xb - xa, yb - ya), 1e-6)
        half = thick * 0.5 * self.w / WIDE / ((y - EYE_Y) / AWAY)
        nx, ny = -(yb - ya) / long_ * half, (xb - xa) / long_ * half
        r0, c0, share = self.cover([(xa + nx, ya + ny), (xb + nx, yb + ny), (xb - nx, yb - ny), (xa - nx, ya - ny)], 6)
        if share.size:
            self.lay(r0, c0, share, rgb(colour), y)

    def works(self, x, y, w, h, teeth, wall):
        """A long shed with a saw-tooth roof; the low sun from the right lies on the roof's slopes."""
        f, t = y - 10.0, w / teeth
        r0, c0, share = self.cover([self.at(*p) for p in ((x - w / 2, f, -0.6), (x + w / 2, f, -0.6), (x + w / 2, f, h - 0.6), (x - w / 2, f, h - 0.6))], 2)
        if share.size:
            n, m = share.shape
            worn = 0.90 + 0.12 * self.grain(n, m, 26, 34) + 0.10 * self.grain(n, m, 40, 3.5)       # broad stains, and streaks running down
            self.lay(r0, c0, share, rgb(wall) * worn[..., None], f)
        x0 = x - w / 2 + 1.6
        while x0 < x + w / 2 - 1.6:                                      # its windows, most of them dark
            self.poly([(x0 - 0.8, f, h * 0.43 - 0.55), (x0 + 0.8, f, h * 0.43 - 0.55), (x0 + 0.8, f, h * 0.43 + 0.55), (x0 - 0.8, f, h * 0.43 + 0.55)], PANE, f)
            x0 += 3.2
        for i in range(teeth):
            x0 = x - w / 2 + i * t
            self.poly([(x0, f, h - 0.6), (x0 + t, f, h - 0.6), (x0, f, h - 0.6 + t * 0.55)], ROOF, f)
            self.line((x0 + 0.1, f, h - 0.62 + t * 0.55), (x0 + t, f, h - 0.62), 0.34, SUNLIT, f)

    def lit(self, x, y, w, h, which):
        """The windows of a shed that are lit, by their number from the left, with their light on the wet air round them."""
        for i in which:
            at, f, z = x - w / 2 + 1.6 + 3.2 * i, y - 10.0, h * 0.43
            poly = [self.at(at + dx, f, z + dz) for dx, dz in ((-0.8, -0.55), (0.8, -0.55), (0.8, 0.55), (-0.8, 0.55))]
            cx, cy = np.mean(poly, 0)
            r = int(22 * self.k)
            r0, r1, c0, c1 = max(int(cy) - r, 0), min(int(cy) + r, self.h), max(int(cx) - r, 0), min(int(cx) + r, self.w)
            if r1 <= r0 or c1 <= c0:
                continue
            yy, xx = np.mgrid[r0:r1, c0:c1] + 0.5
            glow = np.exp(-((xx - cx) ** 2 + (yy - cy) ** 2) / (2 * (7.0 * self.k) ** 2))[..., None].astype(np.float32) * 0.42
            part = self.p[r0:r1, c0:c1]
            self.p[r0:r1, c0:c1] = part + (1.0 - part) * glow * rgb(WINDOW)
            r0, c0, share = self.cover(poly)
            yy = (np.arange(share.shape[0]) + r0 + 0.5 - cy) / (0.6 * self.k * 7)
            c = rgb(WINDOW)[None, None, :] + (rgb(WINDOW_MIDDLE) - rgb(WINDOW))[None, None, :] * np.exp(-yy * yy)[:, None, None]
            a = share[..., None]
            self.p[r0:r0 + share.shape[0], c0:c0 + share.shape[1]] = self.p[r0:r0 + share.shape[0], c0:c0 + share.shape[1]] * (1 - a) + c.astype(np.float32) * a

    def stack(self, x, y, h, r, wall):
        """A round brick stack, wider at its foot, a collar at its top, the sun on its right side."""
        rings = ((r, -1.0), (r * 0.63, h - 1.0), (r * 0.77, h - 0.8), (r * 0.77, h))
        r0, c0, share = self.cover([self.at(x - q, y, z) for q, z in rings] + [self.at(x + q, y, z) for q, z in reversed(rings)])
        if not share.size:
            return
        middle, foot = self.at(x, y, 0.0)
        metre = self.w / WIDE / ((y - EYE_Y) / AWAY)
        z = (foot - (np.arange(share.shape[0]) + r0 + 0.5)) / metre
        thick = np.interp(z, [q[1] for q in rings[:2]] + [h], [r, r * 0.63, r * 0.77]) * metre
        across = np.clip((np.arange(share.shape[1]) + c0 + 0.5 - middle)[None, :] / thick[:, None], -1.0, 1.0)
        base = np.where(((np.abs(z - h * 0.815) < h * 0.015) | (np.abs(z - h * 0.875) < h * 0.015))[:, None, None], rgb("CFC4AB"), rgb(wall))     # two painted bands
        lit = (smooth(0.25, 1.0, across) * 0.72)[..., None]
        c = base * (0.86 + 0.14 * np.abs(across))[..., None] * (0.94 + 0.12 * self.grain(*share.shape, 5, 4))[..., None] * (1 - lit) + rgb(SUNLIT) * lit
        self.lay(r0, c0, share, c.astype(np.float32), y)

    def tank(self, x, y, h, size, wall):
        e = size * 0.36
        for dx in (-e, e):
            self.line((x + dx, y, -0.6), (x + dx, y, h - 0.6), size * 0.085, wall, y)
        for z in (0.35, 0.7):
            self.line((x - e, y, h * z), (x + e, y, h * z), size * 0.055, wall, y)
        self.line((x - e, y, h * 0.35), (x + e, y, h * 0.7), size * 0.035, wall, y)
        self.line((x + e, y, h * 0.35), (x - e, y, h * 0.7), size * 0.035, wall, y)
        a, b, s = h - 0.6, h - 0.6 + size * 0.64, size * 0.5
        self.poly([(x - s, y, a + 0.4), (x - s * 0.8, y, a), (x + s * 0.8, y, a), (x + s, y, a + 0.4), (x + s, y, b - 0.4), (x + s * 0.6, y, b),
                   (x - s * 0.6, y, b), (x - s, y, b - 0.4)], wall, y)
        self.poly([(x + s * 0.86, y, a + 0.5), (x + s, y, a + 0.5), (x + s, y, b - 0.45), (x + s * 0.86, y, b - 0.3)], SUNLIT, y)

    def grain(self, h, w, high, wide=None):
        """Soft noise, 0 to 1, with spots about `high` by `wide` pixels."""
        wide = wide or high
        gh, gw = int(h / high) + 3, int(w / wide) + 3
        g = self.random.random_sample((gh, gw)).astype(np.float32)
        r, c = np.arange(h) / high, np.arange(w) / wide
        r0, c0 = r.astype(int), c.astype(int)
        fr, fc = smooth(0, 1, r - r0)[:, None], smooth(0, 1, c - c0)[None, :]
        return (g[r0][:, c0] * (1 - fr) + g[r0 + 1][:, c0] * fr) * (1 - fc) + (g[r0][:, c0 + 1] * (1 - fr) + g[r0 + 1][:, c0 + 1] * fr) * fc

    def tree(self, x, y, h, r):
        """A rain tree: a trunk that forks low, a wide crown of clumps, flat below and round above."""
        ran, fork = self.random, h * 0.3
        self.line((x, y, -0.6), (x + r * 0.03, y, fork), r * 0.085, WOOD, y)
        for q in range(6):
            reach = r * (-0.62 + 1.24 * q / 5.0) + ran.uniform(-0.05, 0.05) * r
            self.line((x + r * 0.03, y, fork - 0.05 * h), (x + reach, y, h * 0.74), r * 0.036, WOOD, y)
        cx, cy = self.at(x, y, h * 0.72)
        m = self.w / WIDE / ((y - EYE_Y) / AWAY)
        r0, r1, c0, c1 = max(int(cy - h * 0.5 * m), 0), min(int(cy + h * 0.14 * m), self.h), max(int(cx - r * 1.3 * m), 0), min(int(cx + r * 1.3 * m), self.w)
        if r1 <= r0 or c1 <= c0:
            return
        yy, xx = np.mgrid[r0:r1, c0:c1] + 0.5
        field, top = np.full(xx.shape, -1.0, np.float32), np.zeros(xx.shape, np.float32)
        for q in range(26):
            out = ran.uniform(-1.0, 1.0) * 0.86
            size = r * ran.uniform(0.2, 0.32) * (1.15 - 0.35 * abs(out))
            rise = (1.0 - out * out) * h * 0.24 * ran.uniform(0.25, 1.0)
            ex, ey = (xx - (cx + r * out * m)) / (size * 1.25 * m), (yy - (cy - rise * m)) / (size * 0.62 * m)
            f = (1.0 - ex * ex - ey * ey).astype(np.float32)
            top = np.where(f > field, (ex * 0.55 - ey * 0.85).astype(np.float32), top)
            field = np.maximum(field, f)
        leaves = self.grain(r1 - r0, c1 - c0, max(1.6, 0.5 * m)) * 0.6 + self.grain(r1 - r0, c1 - c0, max(3.0, 1.1 * m)) * 0.4
        share = smooth(0.0, 0.22, field + (leaves - 0.55) * 1.3)
        lit = np.clip(top * 0.42 + (leaves - 0.5) * 0.5, 0.0, 0.6)[..., None]
        self.lay(r0, c0, share.astype(np.float32), rgb(LEAF) * (1 - lit) + rgb("C9B27C") * lit, y)

    def palm(self, x, y, h, lean):
        ran, k, n = self.random, h / 9.5, 8
        for i in range(n):
            a, b = i / n, (i + 1) / n
            self.line((x + lean * h * a * a, y, h * a - 0.6), (x + lean * h * b * b, y, h * b - 0.6), (0.28 - 0.1 * a) * k, WOOD, y)
        cx, cz = x + lean * h, h - 0.6
        for q in range(13):
            a = 2 * math.pi * q / 13 + ran.uniform(-0.15, 0.15)
            up, long_ = ran.uniform(-0.1, 0.75), ran.uniform(2.3, 3.0) * k
            over, under = [], []
            for i in range(9):
                t = i / 8
                s = long_ * t
                z, wide = cz + up * s - 0.55 * s * s / long_, (0.30 * math.sin(math.pi * min(1.0, t * 0.92 + 0.08)) + 0.02) * k
                over.append((cx + math.cos(a) * s, y, z + wide * 0.55))
                under.append((cx + math.cos(a) * s, y, z - wide * (0.55 + 0.5 * abs(math.sin(a)))))
            self.poly(over + under[::-1], LEAF, y)

    def wires(self, places, h):
        k = h / 7.9
        for (x0, y0), (x1, y1) in zip(places, places[1:]):
            for off in (-0.85 * k, 0.0, 0.85 * k):
                q = [(x0 + (x1 - x0) * i / 12 + off, y0 + (y1 - y0) * i / 12, h - 0.35 * k - 4.4 * k * i / 12 * (1 - i / 12)) for i in range(13)]
                for a, b in zip(q, q[1:]):
                    self.line(a, b, 0.05 * k, WOOD, a[1])
        for x, y in places:
            self.line((x, y, -0.8), (x, y, h - 0.05), 0.24 * k, WOOD, y)
            self.line((x - k, y, h - 0.5 * k), (x + k, y, h - 0.5 * k), 0.15 * k, WOOD, y)

    def ground(self):
        """The flooded ground before the works: the warm air in it, darker toward the card's foot."""
        first = int(math.ceil(self.at(0.0, 94.0, -0.2)[1]))
        c = ramp(self.row[first:], [(353, "D9AA80"), (366, "B98F72"), (384, "93775F")])[:, None, :]
        self.p[first:] = self.p[first:] * 0.25 + c * 0.75

    def yard(self):
        self.tree(-30, 240, 17, 12)
        self.tree(120, 250, 17, 12)
        for x, y, w, h, teeth, wall in ((190, 220, 90, 12.0, 8, WALL), (-150, 215, 90, 12.0, 8, WALL)):
            self.works(x, y, w, h, teeth, wall)
        self.stack(70, 214, 34, 2.6, WALL)
        self.works(24, 200, 104, 11.0, 10, WALL)
        self.lit(24, 200, 104, 11.0, (7, 13, 14, 21, 23, 24, 28))
        self.stack(-112, 170, 25, 2.0, BRICK)
        self.stack(-26, 168, 32, 2.3, BRICK)
        self.works(-66, 150, 74, 9.0, 7, BRICK)
        self.lit(-66, 150, 74, 9.0, (2, 3, 14, 17, 19, 20, 22))
        self.works(112, 146, 56, 9.5, 5, BRICK)
        self.lit(112, 146, 56, 9.5, (1, 2, 5, 9, 12))
        for x, y, h, r in ((-10, 150, 12, 7), (6, 144, 9.5, 5.5), (-134, 140, 13, 8)):
            self.tree(x, y, h, r)
        self.tank(52, 138, 14, 7.0, WALL)
        for x, y, h, r in ((-47, 138, 11, 6), (90, 134, 10, 6), (36, 132, 11, 6), (-86, 130, 10, 6), (140, 130, 13, 8), (80, 128, 13, 7), (-96, 124, 13, 7)):
            self.tree(x, y, h, r)
        self.wires([(-104, 106), (-62, 109), (-20, 112), (22, 115), (64, 118), (106, 121), (148, 124)], 10.5)
        for x, y, h, lean in ((27, 122, 12, 0.06), (22, 118, 15, -0.09), (-78, 118, 14, 0.05), (-45.5, 116, 12.5, -0.08), (98, 114, 15.5, 0.08), (-40, 112, 15, 0.10)):
            self.palm(x, y, h, lean)
        self.ground()

    def alpha(self):
        """The edges fade out: the upper sixth into the stage's sky, the sides over 3 %."""
        h, w = self.h, self.w
        up = np.clip(np.arange(h) / (h / 6.0), 0.0, 1.0)
        side = np.clip(np.minimum(np.arange(w), w - 1 - np.arange(w)) / (w * 0.03), 0.0, 1.0)
        fade = np.minimum(up[:, None], side[None, :]).astype(np.float32)
        return fade * fade * (3.0 - 2.0 * fade)


def paint(clouds):
    """`clouds`: that view's sky, RGB from 0 to 1, the rows from the top down. The card: the same with its edges' alpha."""
    c = Card(np.asarray(clouds, np.float32))
    c.yard()
    return np.dstack([np.clip(c.p, 0.0, 1.0), c.alpha()])


if __name__ == "__main__":
    import sys

    from PIL import Image
    made = paint(np.asarray(Image.open(sys.argv[1]).convert("RGB"), np.float32) / 255.0)
    Image.fromarray(np.rint(made * 255.0).astype(np.uint8), "RGBA").save(sys.argv[2], optimize=True)
