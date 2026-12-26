"""Two cloths of the Unity app's own, painted from the clothes' shapes in character.glb (Resources/Art/character):

  shirt   character_default_Top.jpg: the first shirt, white cotton with its folds, seams and ribbed collar, and one sea-teal
          stripe across the chest. In character.glb it has a colour and no picture, and under a strong lamp a white shirt
          without folds is one white patch.
  dark    character_shadow_{Top,Pants,Helmet,Gloves}.jpg and character_hair.jpg: the black outfit as dark slate cloth. The first
          game's pictures of it are nearly black: in the shade a fighter in it was a hole in the picture. The weave, the
          creases and the seams of those pictures stay where they are and are lifted, with a few folds, one chest pocket and
          the hems painted in.

Every point of a picture knows where it lies on the man (his rest pose, metres), so a stripe is level all round, a hem runs
along the cloth's edge, and folds go where cloth pulls: from the armpits, over the belly, at elbows and knees.

usage: python3 tools/character/cloth_pictures.py shirt|dark [folder to write to]"""
import json
import os
import struct
import sys

import numpy as np
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
GAME = os.path.normpath(os.path.join(HERE, "..", ".."))
OURS = os.path.join(GAME, "Unity", "Assets", "WolfArena", "Resources", "Art", "character")
FIRST = os.path.join(GAME, "assets", "character")                   # the first game's pictures: what `dark` starts from


class Shape:
    """One piece of clothing: its points, normals, picture coordinates and triangles."""
    def __init__(self, name):
        with open(os.path.join(OURS, "character.glb"), "rb") as f:
            b = f.read()
        n = struct.unpack("<I", b[12:16])[0]
        self.js, self.bin = json.loads(b[20:20 + n]), b[28 + n:]
        p = next(m for m in self.js["meshes"] if m["name"] == "Outfit_" + name)["primitives"][0]
        at = p["attributes"]
        self.v, self.n, self.uv = self.of(at["POSITION"]), self.of(at["NORMAL"]), self.of(at["TEXCOORD_0"])
        self.t = self.of(p["indices"]).reshape(-1, 3).astype(int)

    def of(self, i):
        a = self.js["accessors"][i]
        view = self.js["bufferViews"][a["bufferView"]]
        kind = {5121: "u1", 5123: "<u2", 5125: "<u4", 5126: "<f4"}[a["componentType"]]
        wide = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}[a["type"]]
        return np.frombuffer(self.bin, kind, a["count"] * wide, view.get("byteOffset", 0) + a.get("byteOffset", 0)).reshape(-1, wide).astype(np.float64)

    def on_picture(self, size):
        """Where the piece lies on a picture `size` wide, and the point and the normal of each of those pixels."""
        ids = Image.new("I", (size, size), 0)
        pen, q = ImageDraw.Draw(ids), self.uv * size
        for k, t in enumerate(self.t):
            pen.polygon([tuple(q[i]) for i in t], fill=k + 1, outline=k + 1)
        ids = np.asarray(ids).astype(int)
        on = ids > 0
        r, c = np.nonzero(on)
        t = self.t[ids[on] - 1]
        a, b, e, x, y = q[t[:, 0]], q[t[:, 1]], q[t[:, 2]], c + 0.5, r + 0.5
        d = (b[:, 1] - e[:, 1]) * (a[:, 0] - e[:, 0]) + (e[:, 0] - b[:, 0]) * (a[:, 1] - e[:, 1])
        d = np.where(np.abs(d) < 1e-9, 1e-9, d)
        u = np.clip(((b[:, 1] - e[:, 1]) * (x - e[:, 0]) + (e[:, 0] - b[:, 0]) * (y - e[:, 1])) / d, 0, 1)
        v = np.clip(((e[:, 1] - a[:, 1]) * (x - e[:, 0]) + (a[:, 0] - e[:, 0]) * (y - e[:, 1])) / d, 0, 1)
        w = np.clip(1 - u - v, 0, 1)
        s = (u + v + w)[:, None]
        mix = lambda k: (u[:, None] * k[t[:, 0]] + v[:, None] * k[t[:, 1]] + w[:, None] * k[t[:, 2]]) / s
        return on, mix(self.v), mix(self.n)

    def edges(self):
        """The piece's open edges as pairs of points (a piece is cut in halves only on the picture)."""
        key, seen = {}, {}
        weld = [key.setdefault(tuple(np.round(p, 5)), len(key)) for p in self.v]
        for t in self.t:
            for i in range(3):
                e = tuple(sorted((weld[t[i]], weld[t[(i + 1) % 3]])))
                seen[e] = seen.get(e, 0) + 1
        at = np.array(list(key))
        return np.array([(at[a], at[b]) for (a, b), n in seen.items() if n == 1])


def rgb(h):
    return np.array([int(h[i:i + 2], 16) for i in (0, 2, 4)]) / 255.0


def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def line(away, wide):
    return np.exp(-(away / wide) ** 2)


def fold(p, a, b, wide, deep, back=0.8):
    """A fold from `a` to `b`, seen from the front (x, y): a dark valley and beside it the cloth's lit back."""
    a, b = np.array(a, float), np.array(b, float)
    d = b - a
    long = np.hypot(*d)
    u = d / long
    along, side = (p - a) @ u / long, (p - a) @ np.array([-u[1], u[0]])
    w = wide * (0.7 + 0.6 * np.clip(along, 0, 1))
    return smooth(-0.15, 0.2, along) * (1 - smooth(0.6, 1.1, along)) * deep * (-line(side, w) + back * line(side - 1.6 * w, 1.1 * w))


def noise(size, cells, seed):
    g = (np.random.RandomState(seed).random_sample((cells, cells)) * 255).astype(np.uint8)
    return np.asarray(Image.fromarray(g).resize((size, size), Image.BICUBIC), float) / 255 - 0.5


def bleed(a, on, steps):
    """The picture goes on past the cloth's edge, so no other colour comes in with its small sizes (mipmaps)."""
    a, on = a.copy(), on.copy()
    for _ in range(steps):
        total, count = np.zeros_like(a), np.zeros(on.shape)
        for ax, way in ((0, 1), (0, -1), (1, 1), (1, -1)):
            m = np.roll(on, way, ax)
            total += np.roll(a, way, ax) * m[..., None]
            count += m
        new = ~on & (count > 0)
        a[new] = total[new] / count[new][:, None]
        on |= new
    a[~on] = a[on].mean(0)
    return a


# ---------------------------------------------------------------- the first shirt

SHIRT, STRIPE = "D9D6CC", "0FA69B"                                 # the cloth's own colour stands in CharacterModel.Look.cs (TEE_CLOTH)
STRIPE_Y, STRIPE_H, LINE_Y, LINE_H = 1.262, 0.022, 1.238, 0.005     # the stripe's middle over the ground and its height, a thin line under it


def away(points, segments):
    """How far each point is from the nearest of the segments (m)."""
    best = np.full(len(points), 1e9)
    for a, b in segments:
        d = b - a
        t = np.clip(((points - a) @ d) / max(d @ d, 1e-12), 0, 1)
        best = np.minimum(best, np.linalg.norm(points - a - t[:, None] * d, axis=1))
    return best


def shirt(size=512):
    s, big = Shape("default_Top"), size * 2
    on, p, n = s.on_picture(big)
    x, y, front, light = p[:, 0], p[:, 1], n[:, 2] > 0, np.ones(len(p))
    folds = (((0.168, 1.350), (0.055, 1.300), .0085, .13), ((-0.170, 1.352), (-0.060, 1.285), .0080, .12), ((0.176, 1.330), (0.085, 1.225), .0100, .13),
             ((-0.178, 1.325), (-0.100, 1.205), .0100, .14), ((0.170, 1.300), (0.125, 1.150), .0110, .11), ((-0.172, 1.290), (-0.135, 1.130), .0110, .11),
             ((0.150, 1.120), (0.020, 1.065), .0120, .12), ((-0.155, 1.095), (-0.030, 1.040), .0120, .13), ((0.165, 1.060), (0.050, 0.985), .0130, .12),
             ((-0.165, 1.030), (-0.070, 0.965), .0120, .10), ((0.030, 1.160), (-0.075, 1.120), .0110, .08), ((0.105, 1.000), (0.010, 0.955), .0100, .08),
             ((0.215, 1.440), (0.250, 1.330), .0080, .12), ((-0.215, 1.440), (-0.255, 1.335), .0080, .12), ((0.262, 1.425), (0.305, 1.330), .0080, .10),
             ((-0.262, 1.425), (-0.300, 1.325), .0080, .10), ((0.060, 1.440), (0.120, 1.400), .0080, .06), ((-0.050, 1.436), (-0.125, 1.390), .0080, .06))
    for half, way in ((front, 1.0), (~front, -1.0)):                # his back has the same folds the other way round
        q = np.stack([x * way, y], 1)
        light += np.where(half, sum(fold(q, a, b, w, d, 0.55) for a, b, w, d in folds), 0)
    # a little lighter on what looks up, deeper where a sleeve meets the body
    light += 0.05 * n[:, 1] - 0.10 * smooth(0.02, 0.0, np.abs(np.abs(x) - 0.187)) * smooth(1.26, 1.36, y)
    # the hems: a shadow line along every open edge; the collar is a ribbed band
    open_ = s.edges()
    collar = (open_[:, :, 1].mean(1) > 1.40) & (np.abs(open_[:, :, 0].mean(1)) < 0.13)
    to_collar, to_hem = away(p, open_[collar]), away(p, open_[~collar])
    light -= 0.22 * line(to_hem - 0.022, 0.0022) - 0.05 * smooth(0.022, 0.016, to_hem) + 0.26 * line(to_collar - 0.020, 0.0022)
    light -= 0.07 * (to_collar < 0.019) * (0.5 + 0.5 * np.sin(np.arctan2(p[:, 2] + 0.01, x) * 150))
    light = np.clip(light, 0.45, 1.0)[:, None]
    bar = lambda at, high: 1 - smooth(high / 2 - 0.0011, high / 2 + 0.0011, np.abs(y - at))
    k = (np.maximum(bar(STRIPE_Y, STRIPE_H), bar(LINE_Y, LINE_H)) * (np.abs(x) < 0.198))[:, None]
    out = np.zeros((big, big, 3))
    out[on] = light * (1 - k + rgb(STRIPE) / rgb(SHIRT) * k)
    return {"default_Top": bleed(out, on, 20).reshape(size, 2, size, 2, 3).mean((1, 3))}


# ---------------------------------------------------------------- the black outfit

def lifted(name, colour, gain, paint):
    """The first game's picture of a piece as cloth of `colour`: what was lighter or darker than its middle by `gain` of that, then
    `paint`'s folds and seams on it."""
    s, old = Shape("shadow_" + name), np.asarray(Image.open(os.path.join(FIRST, "character_shadow_%s.jpg" % name)).convert("RGB"), float).mean(-1)
    size = old.shape[0]
    on, p, n = s.on_picture(size)
    middle = np.median(old[on])
    light = 1 + gain * np.clip((old - middle) / middle, -1.0, 1.6) + noise(size, size // 40, 3) * 0.10
    light[on] += paint(p, n)
    return bleed(np.clip(rgb(colour) * np.clip(light, 0.42, 1.75)[..., None], 0, 1), on, 12)


def top(p, n):
    x, y, front, body = p[:, 0], p[:, 1], n[:, 2] > 0, np.abs(p[:, 0]) < 0.2
    q, f = np.stack([x, y], 1), 0.10 * n[:, 1]                       # the shoulders catch the light
    for a, b, w, d in (((.165, 1.36), (.05, 1.30), .011, .22), ((-.165, 1.36), (-.055, 1.29), .011, .22), ((.17, 1.31), (.08, 1.21), .012, .22), ((-.17, 1.30), (-.09, 1.19), .012, .22),
                       ((.16, 1.13), (.03, 1.075), .013, .20), ((-.16, 1.11), (-.035, 1.05), .013, .20), ((.165, 1.05), (.06, 1.0), .012, .16), ((-.165, 1.03), (-.07, .985), .012, .16),
                       ((.355, 1.27), (.41, 1.155), .010, .24), ((-.355, 1.27), (-.41, 1.155), .010, .24), ((.385, 1.30), (.455, 1.205), .010, .20), ((-.385, 1.30), (-.455, 1.205), .010, .20),
                       ((.225, 1.44), (.25, 1.33), .010, .18), ((-.225, 1.44), (-.25, 1.33), .010, .18), ((.47, 1.17), (.505, 1.09), .009, .16), ((-.47, 1.17), (-.505, 1.09), .009, .16)):
        f = f + fold(q, a, b, w, d)
    chest = body * front
    f = f + (0.22 * line(y - 1.332, .0035) - 0.30 * line(y - 1.325, .0035) - 0.26 * line(y - 1.235, .003)) * chest * (np.abs(x - .085) < .05)     # one pocket on the chest
    f = f - 0.26 * (line(x - .035, .003) + line(x - .135, .003)) * chest * (y < 1.325) * (y > 1.235)
    return f - 0.28 * line(np.abs(x) - .192, .004) * (y > 1.33) - 0.30 * line(y - .985, .0035) * body        # the sleeves' seams, the hem


def pants(p, n):
    x, y = np.abs(p[:, 0]), p[:, 1]
    q, f = np.stack([x, y], 1), 0.05 * n[:, 1]
    for a, b, w, d in (((.05, .86), (.13, .80), .012, .18), ((.06, .82), (.15, .745), .012, .16), ((.09, .57), (.18, .53), .011, .22), ((.19, .60), (.11, .545), .011, .20),
                       ((.10, .50), (.185, .475), .011, .20), ((.12, .20), (.21, .165), .011, .20), ((.215, .15), (.13, .115), .011, .20), ((.13, .10), (.21, .085), .010, .16)):
        f = f + fold(q, a, b, w, d)
    return f


def helmet(p, n):
    x, y, z = p[:, 0], p[:, 1], p[:, 2] - .06
    f = 0.13 * smooth(1.66, 1.80, y) - 0.14 * smooth(1.66, 1.63, y) - 0.05
    round_ = np.arctan2(x, z)
    for a in (0.0, 1.15, -1.15):                                     # the cover is sewn of panels
        d = np.abs(np.angle(np.exp(1j * (round_ - a)))) * np.hypot(x, z)
        f = f + (0.10 * line(d - .0045, .0022) - 0.17 * line(d, .0018)) * (y > 1.668)
    return f


def gloves(p, n):
    y = p[:, 1]
    return (0.22 * n[:, 1] + 0.10 * n[:, 2] - 0.30 * line(y - 1.095, .0025) + 0.20 * line(y - 1.088, .0025)
            - 0.24 * (line(y - 1.045, .0022) + line(y - 1.02, .0022)) * (p[:, 2] > .3))


def dark():
    old = np.asarray(Image.open(os.path.join(FIRST, "character_hair.jpg")).convert("RGB"), float).mean(-1, keepdims=True)
    return {"shadow_Top": lifted("Top", "3A4146", 0.62, top), "shadow_Pants": lifted("Pants", "343A3E", 0.95, pants),
            "shadow_Helmet": lifted("Helmet", "3D4540", 0.90, helmet), "shadow_Gloves": lifted("Gloves", "2E3236", 0.0, gloves),
            "hair": np.clip(rgb("2A1F18") * (0.35 + 0.65 * np.clip(old / np.median(old), 0.25, 3.2)), 0, 1)}


if __name__ == "__main__":
    if len(sys.argv) < 2 or sys.argv[1] not in ("shirt", "dark"):
        raise SystemExit(__doc__)
    for name, a in (shirt() if sys.argv[1] == "shirt" else dark()).items():
        to = os.path.join(sys.argv[2] if len(sys.argv) > 2 else OURS, "character_%s.jpg" % name)
        Image.fromarray(np.rint(np.clip(a, 0, 1) * 255).astype(np.uint8)).save(to, quality=93, subsampling=0, optimize=True)
        print(name, a.shape[1], "px,", os.path.getsize(to), "bytes, middle", "%02X%02X%02X" % tuple(np.rint(np.median(a.reshape(-1, 3), 0) * 255).astype(int)))
