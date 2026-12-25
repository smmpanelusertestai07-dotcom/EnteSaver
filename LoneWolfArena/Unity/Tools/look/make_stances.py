"""The signs of RUN, JUMP, CROUCH and LIE DOWN, Resources/Art/Hud/stance_*.png: our man in his hooded raincoat, seen from the side,
facing right, with empty hands. White on nothing (the game tints them), 256 x 256. What he does is told by a mark of its own: two
strokes of speed, an arc he leaves the ground from, a small arrow down, the water he lies over. Drawn by this script alone, the same
files every time:

usage: python3 Tools/look/make_stances.py [--out folder]"""
import os
import sys

import numpy as np
from PIL import Image, ImageDraw

N, K = 256, 6                               # their size, and how much finer they are drawn
HERE = os.path.dirname(os.path.abspath(__file__))
FOLDER = os.path.join(HERE, "..", "..", "Assets", "WolfArena", "Resources", "Art", "Hud")
GAP = 5.0                                   # px of nothing between two parts that touch: they stay two parts at a thumb's size


class Sheet:
    """One sign: parts are laid on it, each cut free from what lies under it."""

    def __init__(self):
        self.ink = np.zeros((N * K, N * K), bool)

    def _mask(self, paint):
        img = Image.new("L", (N * K, N * K), 0)
        paint(ImageDraw.Draw(img))
        return np.asarray(img) > 127

    def _lay(self, paint, gap):
        if gap > 0.0:
            self.ink &= ~self._mask(lambda d: paint(d, gap))
        self.ink |= self._mask(lambda d: paint(d, 0.0))

    def limb(self, points, gap=0.0):
        """A round line through (x, y, half its thickness), each of its own thickness."""
        def paint(d, more):
            for (x0, y0, r0), (x1, y1, r1) in zip(points, points[1:]):
                for t in np.linspace(0.0, 1.0, 60):
                    x, y, r = x0 + (x1 - x0) * t, y0 + (y1 - y0) * t, r0 + (r1 - r0) * t + more
                    d.ellipse([(x - r) * K, (y - r) * K, (x + r) * K, (y + r) * K], fill=255)
        self._lay(paint, gap)

    def cloth(self, points, gap=0.0):
        """A closed soft outline through the points."""
        p = np.array(points, float)
        line = []
        for i in range(len(p)):
            a, b, c, e = p[i - 1], p[i], p[(i + 1) % len(p)], p[(i + 2) % len(p)]
            for t in np.linspace(0.0, 1.0, 24, endpoint=False):
                line.append(0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - e) * t * t + (3 * b - a - 3 * c + e) * t ** 3))

        def paint(d, more):
            d.polygon([(x * K, y * K) for x, y in line], fill=255)
            if more > 0.0:
                for x, y in line:
                    d.ellipse([(x - more) * K, (y - more) * K, (x + more) * K, (y + more) * K], fill=255)
        self._lay(paint, gap)

    def head(self, x, y, turn=0.0, size=1.0):
        """The hood with its peak at the back, and in it the face, looking to the right; `turn` in degrees, down is positive."""
        a = np.radians(turn)

        def at(px, py):
            px, py = px * size, py * size
            return x + px * np.cos(a) - py * np.sin(a), y + px * np.sin(a) + py * np.cos(a)
        self.cloth([at(*q) for q in ((12, -30), (31, -21), (27, -4), (24, 14), (17, 28), (-6, 31), (-23, 21), (-30, 0), (-36, -23), (-14, -31))], GAP)
        hole = at(21, 4)
        r = 18.5 * size
        self.ink &= ~self._mask(lambda d: d.ellipse([(hole[0] - r) * K, (hole[1] - r) * K, (hole[0] + r) * K, (hole[1] + r) * K], fill=255))
        self.limb([(*hole, 13.0 * size), (*hole, 13.0 * size)])

    def arc(self, x0, x1, y, high, thick):
        """A bent line from (x0, y) to (x1, y), `high` px down in its middle."""
        t = np.linspace(-1.0, 1.0, 40)
        self.limb([(x0 + (x1 - x0) * (v + 1) / 2, y + high * (1 - v * v), thick / 2) for v in t], GAP)

    def wave(self, x0, x1, y, turns, high, thick):
        t = np.linspace(0.0, 1.0, 90)
        self.limb([(x0 + (x1 - x0) * v, y - high * np.sin(v * turns * 2 * np.pi), thick / 2) for v in t], GAP)

    def save(self, to):
        img = Image.fromarray((self.ink * 255).astype(np.uint8)).resize((N, N), Image.BOX)
        out = np.full((N, N, 4), 255, np.uint8)
        out[..., 3] = np.asarray(img)
        Image.fromarray(out).save(to, optimize=True)


def sprint():
    s = Sheet()
    s.limb([(118, 158, 15), (92, 190, 12), (46, 186, 10), (36, 200, 10)])                     # the leg that pushed off, its boot
    s.limb([(136, 92, 10), (92, 92, 9), (66, 118, 9)])                                        # the arm behind
    s.cloth([(118, 80), (150, 72), (170, 90), (168, 124), (176, 160), (140, 172), (100, 174), (72, 162), (98, 134), (108, 104)], GAP)   # the coat, blown back
    s.limb([(150, 160, 16), (190, 172, 13), (184, 218, 11), (204, 222, 9)], GAP)              # the leg in front
    s.limb([(150, 100, 11), (178, 128, 10), (212, 108, 9)], GAP)                              # the arm in front
    s.head(170, 46, 8)
    s.limb([(14, 146, 5.5), (54, 146, 5.5)])
    s.limb([(20, 66, 5.5), (72, 66, 5.5)])
    return s


def jump():
    s = Sheet()
    s.limb([(112, 150, 14), (92, 180, 12), (52, 182, 10), (42, 196, 9)])                      # the leg drawn up behind
    s.limb([(116, 90, 10), (78, 92, 9), (52, 66, 9)])                                         # the arm behind, flung up
    s.cloth([(112, 74), (142, 72), (158, 90), (158, 118), (176, 154), (146, 160), (110, 164), (72, 152), (92, 122), (100, 94)], GAP)
    s.limb([(146, 146, 15), (186, 152, 13), (174, 194, 11), (196, 200, 9)], GAP)              # the knee in front
    s.limb([(140, 96, 11), (178, 96, 10), (206, 64, 9)], GAP)                                 # the arm in front, up
    s.head(142, 44, -6)
    s.arc(66, 190, 222, 18, 12)
    return s


def crouch():
    s = Sheet()
    s.limb([(104, 196, 16), (90, 228, 11), (116, 233, 9)])                                    # the foot behind
    s.cloth([(106, 134), (140, 130), (160, 150), (164, 178), (156, 208), (112, 220), (74, 212), (76, 178), (90, 152)], GAP)
    s.limb([(142, 192, 16), (186, 180, 14), (182, 228, 11), (206, 233, 9)], GAP)              # the knee in front
    s.limb([(136, 156, 11), (166, 174, 10), (202, 160, 9)], GAP)                              # the hand on it
    s.head(146, 102, 6)
    s.limb([(100, 22, 7.5), (128, 44, 7.5), (156, 22, 7.5)])                                  # down
    return s


def prone():
    s = Sheet()
    s.limb([(98, 148, 15), (54, 156, 12), (24, 150, 10), (20, 166, 9)])                       # the legs, the boots' toes down
    s.cloth([(170, 116), (182, 136), (176, 158), (130, 164), (84, 166), (62, 150), (84, 130), (128, 118)], GAP)
    s.limb([(160, 146, 11), (184, 168, 10), (222, 168, 9)], GAP)                              # the arm he leans on
    s.head(196, 118, 4)
    s.wave(18, 238, 208, 3, 8, 13)
    return s


def main():
    to = sys.argv[sys.argv.index("--out") + 1] if "--out" in sys.argv else FOLDER
    for name, draw in (("sprint", sprint), ("jump", jump), ("crouch", crouch), ("prone", prone)):
        draw().save(os.path.join(to, "stance_%s.png" % name))


if __name__ == "__main__":
    main()
