"""Looks at the emotes of emotes.py on the game's own bodies, without Blender: reads the bones of its --npz file, puts them
into the bodies' meshes (Unity/Assets/WolfArena/Resources/Art/character/meshy) and

  python3 emotes_look.py strip X.npz out.jpg --clips emote_wave[,..] [--bodies garaj,jugnu] [--views front,side] [--n 12]
          [--size 210] [--from s --to s | --at s,s,..] [--quality 2]      a strip of n pictures for each body and view
  python3 emotes_look.py measure X.npz [--clips ..] [--bodies ..] [--step 2]
          the feet (how far a standing foot's ball goes, how deep a sole is under the floor) and how deep the hands and
          forearms are in the trunk, the head, the legs or each other, in cm, with the moment it is worst
  python3 emotes_look.py wheel X.npz [folder]      the small white pictures of the emotes on the wheel, emote_<id>.png,
          drawn from the moves themselves at one moment each (PICTURES); without a folder Unity's Resources/Art/Hud

Needs numpy and Pillow."""
import json
import math
import os
import struct
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
MESHY = os.path.abspath(os.path.join(HERE, "..", "..", "Unity", "Assets", "WolfArena", "Resources", "Art", "character", "meshy"))
HUD = os.path.abspath(os.path.join(MESHY, "..", "..", "Hud"))
BODIES = ("garaj", "cheel", "hero_75", "orange", "jugnu", "koel", "purple", "yellow")
TYPES = {5121: np.uint8, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
COUNT = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}


def arg(name, default=None):
    return sys.argv[sys.argv.index(name) + 1] if name in sys.argv else default


class Body:
    """A body's mesh in the rig's space (he looks along -Y, up is Z), its weights, a colour for each triangle."""

    def __init__(self, name):
        self.name = name
        raw = open(os.path.join(MESHY, name + ".glb"), "rb").read()
        n = struct.unpack("<I", raw[12:16])[0]
        g, data = json.loads(raw[20:20 + n]), raw[20 + n + 8:]

        def acc(i):
            a = g["accessors"][i]
            v = g["bufferViews"][a["bufferView"]]
            t, c = np.dtype(TYPES[a["componentType"]]), COUNT[a["type"]]
            o, st = v.get("byteOffset", 0) + a.get("byteOffset", 0), v.get("byteStride", 0) or t.itemsize * c
            buf = np.frombuffer(data, np.uint8, count=st * (a["count"] - 1) + t.itemsize * c, offset=o)
            idx = np.arange(a["count"])[:, None] * st + np.arange(t.itemsize * c)[None]
            out = buf[idx].copy().view(t).reshape(a["count"], c).astype(np.float64)
            return out / np.iinfo(t).max if a.get("normalized") else out
        p = max((q for m in g["meshes"] for q in m["primitives"] if "JOINTS_0" in q["attributes"]), key=lambda q: g["accessors"][q["indices"]]["count"])
        at = p["attributes"]
        v, nn = acc(at["POSITION"]), acc(at["NORMAL"])
        self.v = np.stack([v[:, 0], -v[:, 2], v[:, 1]], 1)
        self.n = np.stack([nn[:, 0], -nn[:, 2], nn[:, 1]], 1)
        self.tri = acc(p["indices"]).astype(int).reshape(-1, 3)
        self.names = [g["nodes"][j]["name"] for j in g["skins"][0]["joints"]]
        self.j, self.w = acc(at["JOINTS_0"]).astype(int), acc(at["WEIGHTS_0"])
        self.w /= self.w.sum(1, keepdims=True)
        im = np.asarray(Image.open(os.path.join(MESHY, name + "_albedo.jpg")).convert("RGB").resize((1024, 1024), Image.BOX)).astype(np.float64)
        uv = acc(at["TEXCOORD_0"])[self.tri].mean(1)
        self.col = im[np.clip((uv[:, 1] % 1) * 1024, 0, 1023).astype(int), np.clip((uv[:, 0] % 1) * 1024, 0, 1023).astype(int)]
        self.main = np.array(self.names)[self.j[np.arange(len(self.j)), self.w.argmax(1)]]

    def bind(self, bones, rest):
        order = {b: i for i, b in enumerate(bones)}
        self.map = np.array([order[b] for b in self.names])
        self.inv = np.linalg.inv(rest)

    def pose(self, P, normals=False):
        """The mesh's points with the bones at P [b, 4, 4]."""
        M = (P @ self.inv)[self.map]
        A = np.einsum("nk,nkij->nij", self.w, M[self.j][:, :, :3, :])
        v = np.einsum("nij,nj->ni", A[:, :, :3], self.v) + A[:, :, 3]
        if not normals:
            return v
        n = np.einsum("nij,nj->ni", A[:, :, :3], self.n)
        return v, n / np.maximum(1e-9, np.linalg.norm(n, axis=1, keepdims=True))


VIEWS = {"front": 0.0, "side": 90.0, "left": -90.0, "back": 180.0, "q": 35.0, "ql": -35.0}


def draw(dr, body, v, view, ox, oy, k, light=True):
    """Draws a posed body: `k` pixels a metre, its feet at (ox, oy)."""
    a = math.radians(VIEWS[view])
    right, to = np.array([math.cos(a), math.sin(a), 0]), np.array([-math.sin(a), math.cos(a), 0])     # `to`: away from the eye
    right = np.array([math.cos(a), math.sin(a), 0.0])
    pitch = math.radians(7)
    up = np.array([0, 0, 1.0]) * math.cos(pitch) + to * math.sin(pitch)
    t = v[body.tri]
    n = np.cross(t[:, 1] - t[:, 0], t[:, 2] - t[:, 0])
    n /= np.maximum(1e-12, np.linalg.norm(n, axis=1, keepdims=True))
    eye = -to * math.cos(pitch) + np.array([0, 0, 1.0]) * math.sin(pitch)
    front = n @ eye > -0.02
    t, n, col = t[front], n[front], body.col[front]
    d = (t.mean(1)) @ eye
    o = np.argsort(d)
    key = (right * -0.45 - to * 0.75 + np.array([0, 0, 0.75]))
    key /= np.linalg.norm(key)
    shade = 0.62 + 0.62 * np.clip(n @ key, 0, 1) + 0.12 * n[:, 2]
    c = np.clip(col * shade[:, None] * 1.12 + 10, 0, 255).astype(int)
    x, y = ox + (t @ right) * k, oy - (t @ up) * k
    for i in o:
        dr.polygon([(x[i, 0], y[i, 0]), (x[i, 1], y[i, 1]), (x[i, 2], y[i, 2])], fill=(int(c[i, 0]), int(c[i, 1]), int(c[i, 2])))


def floor(dr, view, ox, oy, k, w):
    a = math.radians(VIEWS[view])
    right, to = np.array([math.cos(a), math.sin(a)]), np.array([-math.sin(a), math.cos(a)])
    s = math.sin(math.radians(7))
    for i in range(-10, 11):
        for p, q in (((i * 0.1, -1.0), (i * 0.1, 1.0)), ((-1.0, i * 0.1), (1.0, i * 0.1))):
            p, q = np.array(p), np.array(q)
            dr.line([(ox + p @ right * k, oy - p @ to * s * k), (ox + q @ right * k, oy - q @ to * s * k)], fill=(176, 170, 154) if i % 5 else (150, 143, 128), width=1)


def load(path):
    z = np.load(path)
    return z, [str(b) for b in z["bones"]], z["rest"]


def clips_of(z):
    want = arg("--clips")
    return want.split(",") if want else [k for k in z.files if k.startswith("emote_") and not k.endswith("_loop")]


def bodies_of(default):
    out = []
    for n in arg("--bodies", default).split(","):
        out.append(Body(n))
    return out


def strip(path, out):
    z, bones, rest = load(path)
    n, size, q = int(arg("--n", 12)), int(arg("--size", 210)), int(arg("--quality", 2))
    views = arg("--views", "front,side").split(",")
    bodies = bodies_of("garaj,jugnu")
    for b in bodies:
        b.bind(bones, rest)
    rows = []
    for clip in clips_of(z):
        P = z[clip]
        a, e = float(arg("--from", 0)) * 30, float(arg("--to", (len(P) - 1) / 30)) * 30
        fr = np.linspace(a, e, n).round().astype(int)
        if arg("--at"):
            fr = np.array([int(round(float(t) * 30)) for t in arg("--at").split(",")])
        for b in bodies:
            posed = [b.pose(P[f]) for f in fr]
            for view in views:
                w, h = int(size * 0.80), size
                im = Image.new("RGB", (w * len(fr) * q, h * q))
                k = h * q / float(arg("--metres", 2.55))
                foot = 0.93 * h * q + float(arg("--up", 0.0)) * k
                for i, v in enumerate(posed):
                    cell = Image.new("RGB", (w * q, h * q), (222, 215, 199) if i % 2 else (214, 207, 190))
                    cd = ImageDraw.Draw(cell)
                    floor(cd, view, w * q / 2, foot, k, w * q)
                    draw(cd, b, v, view, w * q / 2, foot, k)
                    im.paste(cell, (i * w * q, 0))
                im = im.resize((w * len(fr), h), Image.LANCZOS)
                dr = ImageDraw.Draw(im)
                for i, f in enumerate(fr):
                    dr.text((i * w + 4, 2), "%.2f" % (f / 30), fill=(120, 40, 20))
                dr.text((4, h - 12), "%s  %s  %s" % (clip, b.name, view), fill=(120, 40, 20))
                rows.append(im)
    sheet = Image.new("RGB", (rows[0].width, sum(r.height for r in rows)))
    y = 0
    for r in rows:
        sheet.paste(r, (0, y))
        y += r.height
    sheet.save(out, quality=90)
    print(out, sheet.size)


# --- the pictures on the wheel ---------------------------------------------------------------------------------------

# clip: moment s, turned to his left by degrees, the picture's lower edge, its height and its middle to his left in m; and
# what is drawn beside him (0..1 of the picture, y down)
PICTURES = {
    "emote_wave": (0.90, 12, 0.72, 1.66, -0.02, [("arc", 0.36, 0.22, 0.19, 150, 215), ("arc", 0.36, 0.22, 0.19, 325, 390)]),
    "emote_come": (0.80, 16, 0.70, 1.36, 0.0, [("line", 0.09, 0.40, 0.17, 0.50), ("line", 0.17, 0.50, 0.09, 0.60), ("line", 0.91, 0.40, 0.83, 0.50), ("line", 0.83, 0.50, 0.91, 0.60)]),
    "emote_clap": (1.54, 30, 0.72, 1.36, 0.10, [("line", 0.17, 0.30, 0.11, 0.21), ("line", 0.27, 0.25, 0.26, 0.14), ("line", 0.12, 0.41, 0.03, 0.37)]),
    "emote_laugh": (1.06, 34, 0.42, 1.36, 0.10, [("line", 0.20, 0.16, 0.12, 0.08), ("line", 0.30, 0.12, 0.27, 0.02), ("line", 0.15, 0.27, 0.05, 0.24)]),
    "emote_salute": (0.90, 10, 0.80, 1.22, 0.0, [("star", 0.86, 0.17, 0.11)]),
    "emote_dhol": (2.36, 18, -0.06, 2.42, 0.0, [("note", 0.86, 0.36, 0.15), ("note", 0.10, 0.62, 0.12)]),
    "emote_rain": (4.20, 8, -0.05, 2.20, 0.0, [("drop", 0.31, 0.15, 0.11), ("drop", 0.69, 0.15, 0.11), ("drop", 0.07, 0.17, 0.09), ("drop", 0.93, 0.17, 0.09)]),
    "emote_champion": (0.58, 14, 0.12, 2.62, 0.0, [("star", 0.13, 0.30, 0.11), ("star", 0.87, 0.26, 0.13), ("star", 0.84, 0.55, 0.08)]),
    "emote_sixer": (1.18, 22, 0.42, 1.86, -0.10, [("bat", 0.70, 0.17, 0.97, 0.47), ("ball", 0.13, 0.15, 0.055), ("line", 0.23, 0.25, 0.30, 0.32), ("line", 0.14, 0.29, 0.17, 0.38)]),
    "emote_kick": (0.67, 38, 0.02, 1.98, 0.06, [("line", 0.19, 0.86, 0.12, 0.93), ("line", 0.13, 0.79, 0.04, 0.82)]),
    "emote_thok": (0.60, -14, 0.10, 1.84, 0.06, [("line", 0.17, 0.44, 0.08, 0.40), ("line", 0.20, 0.35, 0.14, 0.27), ("line", 0.16, 0.54, 0.07, 0.55)]),
    "emote_swag": (1.30, 10, 0.86, 1.10, 0.0, [("star", 0.88, 0.16, 0.11), ("star", 0.11, 0.25, 0.08)]),
}
SIDE, FINE = 192, 4          # a picture's side in pixels; drawn this many times larger
LIMBS = ("_l", "_r")


def limb(bone):
    """Which of six parts a bone belongs to: head 0, trunk 1, arms 2 and 3, legs 4 and 5."""
    if bone in ("head", "neck_01"):
        return 0
    if bone[-2:] not in LIMBS or bone.startswith("clavicle"):
        return 1
    return (4 if bone.split("_")[0] in ("thigh", "calf", "foot", "ball") else 2) + LIMBS.index(bone[-2:])


def seen(body, v, turn, low, high, mid):
    """How near each pixel of the picture is (m, -9: nothing there) and whose it is, from the front, turned by `turn`."""
    n = SIDE * FINE
    a = math.radians(turn)
    x = v[:, 0] * math.cos(a) + v[:, 1] * math.sin(a)
    near = v[:, 0] * math.sin(a) - v[:, 1] * math.cos(a)
    k = n / high
    px, py = n / 2 + (x - mid) * k, n - (v[:, 2] - low) * k
    z, who = np.full((n, n), -9.0), np.full((n, n), -1)
    part = np.array([limb(str(b)) for b in body.main])
    for t in body.tri:
        X, Y, Z = px[t], py[t], near[t]
        d = (X[1] - X[0]) * (Y[2] - Y[0]) - (X[2] - X[0]) * (Y[1] - Y[0])
        x0, x1 = max(0, int(X.min())), min(n - 1, int(X.max()) + 1)
        y0, y1 = max(0, int(Y.min())), min(n - 1, int(Y.max()) + 1)
        if abs(d) < 1e-9 or x0 > x1 or y0 > y1:
            continue
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        b = ((gx - X[0]) * (Y[2] - Y[0]) - (X[2] - X[0]) * (gy - Y[0])) / d
        c = ((X[1] - X[0]) * (gy - Y[0]) - (gx - X[0]) * (Y[1] - Y[0])) / d
        q = Z[0] + (Z[1] - Z[0]) * b + (Z[2] - Z[0]) * c
        r = z[y0:y1 + 1, x0:x1 + 1]
        put = (b >= -1e-6) & (c >= -1e-6) & (b + c <= 1 + 1e-6) & (q > r)
        r[put] = q[put]
        who[y0:y1 + 1, x0:x1 + 1][put] = part[t[0]]
    return z, who


def nearest(z, r):
    """The nearest thing within r pixels of each pixel."""
    out = z.copy()
    for dy in range(-r, r + 1):
        for dx in range(-r, r + 1):
            if r * r + 1 >= dx * dx + dy * dy > (r - 2) * (r - 2):       # (the ring is enough: it was grown from inside)
                m = np.full_like(z, -9.0)
                m[max(0, dy):z.shape[0] + min(0, dy), max(0, dx):z.shape[1] + min(0, dx)] = \
                    z[max(0, -dy):z.shape[0] + min(0, -dy), max(0, -dx):z.shape[1] + min(0, -dx)]
                out = np.maximum(out, m)
    return out


def beside(dr, marks):
    """The small marks beside him."""
    n = SIDE * FINE
    w = int(0.034 * n)
    for m in marks:
        x, y, s = m[1] * n, m[2] * n, m[3] * n
        if m[0] == "arc":
            dr.arc([x - s, y - s, x + s, y + s], m[4], m[5], 255, w)
            for a in m[4:6]:
                ex, ey = x + (s - w / 2) * math.cos(math.radians(a)), y + (s - w / 2) * math.sin(math.radians(a))
                dr.ellipse([ex - w / 2, ey - w / 2, ex + w / 2, ey + w / 2], 255)
        elif m[0] == "line":
            ex, ey = m[3] * n, m[4] * n
            dr.line([x, y, ex, ey], 255, w)
            for px, py in ((x, y), (ex, ey)):
                dr.ellipse([px - w / 2, py - w / 2, px + w / 2, py + w / 2], 255)
        elif m[0] == "star":
            dr.polygon([(x + math.sin(i * math.pi / 5) * s * (0.62 if i % 2 == 0 else 0.27), y - math.cos(i * math.pi / 5) * s * (0.62 if i % 2 == 0 else 0.27)) for i in range(10)], 255)
        elif m[0] == "drop":
            r = s * 0.36
            dr.ellipse([x - r, y - r, x + r, y + r], 255)
            dr.polygon([(x - r * 0.94, y - r * 0.34), (x + r * 0.94, y - r * 0.34), (x, y - s)], 255)
        elif m[0] == "ball":
            dr.ellipse([x - s, y - s, x + s, y + s], 255)
        elif m[0] == "bat":
            # the handle, then the blade, from his hands to its end
            ex, ey = m[3] * n, m[4] * n
            mx, my = x + (ex - x) * 0.34, y + (ey - y) * 0.34
            long = math.hypot(ex - x, ey - y)
            ox, oy = (y - ey) / long * w * 1.05, (ex - x) / long * w * 1.05
            dr.line([x, y, mx, my], 255, int(w * 0.9))
            dr.polygon([(mx + ox * 0.7, my + oy * 0.7), (ex + ox, ey + oy), (ex - ox, ey - oy), (mx - ox * 0.7, my - oy * 0.7)], 255)
        elif m[0] == "note":
            r = s * 0.27
            dr.ellipse([x - r * 1.25, y - r, x + r * 1.25, y + r], 255)
            dr.line([x + r * 1.05, y, x + r * 1.05, y - s], 255, max(2, int(w * 0.7)))
            dr.line([x + r * 1.05, y - s + w * 0.3, x + r * 2.5, y - s * 0.66], 255, int(w * 0.9))


def wheel(path, folder):
    """White shapes, as the HUD's other pictures: where a limb is before the rest of him a gap goes round it."""
    z, bones, rest = load(path)
    os.makedirs(folder, exist_ok=True)
    body = bodies_of("hero_75")[0]
    body.bind(bones, rest)
    for clip in clips_of(z):
        t, turn, low, high, mid, marks = PICTURES[clip]
        d, who = seen(body, body.pose(z[clip][int(round(t * 30))]), turn, low, high, mid)
        there = d > -8
        cut = np.zeros_like(there)
        for g in range(6):
            if (who == g).any():
                cut |= (who != g) & (nearest(np.where(who == g, d, -9.0), int(2.4 * FINE)) - d > 0.035)
        im = Image.fromarray(np.where(there & ~cut, 255, 0).astype(np.uint8), "L").filter(ImageFilter.MedianFilter(4 * FINE + 1))
        beside(ImageDraw.Draw(im), marks)
        out = Image.new("RGBA", (SIDE, SIDE), (255, 255, 255, 0))
        out.putalpha(im.resize((SIDE, SIDE), Image.BOX))
        out.save(os.path.join(folder, clip + ".png"))
    print(folder)


TRUNK = ("pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "clavicle_l", "clavicle_r")
HEAD = ("head",)


def measure(path):
    z, bones, rest = load(path)
    step = int(arg("--step", 2))
    bodies = bodies_of(",".join(BODIES))
    ix = {b: i for i, b in enumerate(bones)}
    for clip in clips_of(z):
        P = z[clip]
        # a standing foot: its ball low and still; how far it goes in all while it stands
        for s in "lr":
            ball = P[:, ix["ball_" + s], :3, 3]
            low = ball[:, 2] < 0.0095
            worst, start = 0.0, None
            for f in range(len(P)):
                if not low[f]:
                    start = None
                    continue
                start = f if start is None else start
                worst = max(worst, float(np.linalg.norm(ball[f, :2] - ball[start, :2])))
            print("%-15s foot %s stands in %3d of %3d pictures, goes %.1f cm at most" % (clip, s, low.sum(), len(P), worst * 100))
        res = {}
        for b in bodies:
            b.bind(bones, rest)
            sets = {"trunk": np.isin(b.main, TRUNK), "head": np.isin(b.main, HEAD)}
            for s in "lr":
                sets["thigh_" + s] = np.isin(b.main, ("thigh_" + s, "calf_" + s))
                sets["hand_" + s] = np.array([m.endswith("_" + s) and (m.startswith(("hand", "thumb", "index", "middle", "ring", "pinky"))) for m in b.main])
                # the forearm but for its end at the elbow
                sets["fore_" + s] = (b.main == "lowerarm_" + s) & (np.linalg.norm(b.v - rest[ix["lowerarm_" + s], :3, 3], axis=1) > 0.09)
            sole = np.isin(b.main, ("foot_l", "foot_r", "ball_l", "ball_r"))
            for f in range(0, len(P), step):
                v, n = b.pose(P[f], normals=True)
                note(res, "sole under the floor", b.name, f, -float(v[sole, 2].min()))
                pairs = [("hand_" + s, t) for s in "lr" for t in ("trunk", "head", "thigh_l", "thigh_r")] + [("fore_" + s, t) for s in "lr" for t in ("trunk", "head")]
                pairs += [("hand_l", "hand_r"), ("hand_l", "fore_r"), ("hand_r", "fore_l"), ("fore_l", "fore_r")]
                for a, t in pairs:
                    va, vt, nt = v[sets[a]], v[sets[t]], n[sets[t]]
                    lo, hi = vt.min(0) - 0.02, vt.max(0) + 0.02
                    va = va[((va > lo) & (va < hi)).all(1)]
                    if not len(va):
                        continue
                    # the three nearest points of the other part: behind the skin of all three is inside
                    va, vt, nt = va[::2].astype(np.float32), vt.astype(np.float32), nt.astype(np.float32)
                    dd = (va * va).sum(1)[:, None] + (vt * vt).sum(1)[None] - 2.0 * (va @ vt.T)
                    i = np.argpartition(dd, 3, axis=1)[:, :3]
                    depth = ((vt[i] - va[:, None]) * nt[i]).sum(2).min(1)
                    ok = np.take_along_axis(dd, i, 1).min(1) < 0.0081
                    if ok.any():
                        note(res, a + " in " + t, b.name, f, float(depth[ok].max()))
        for k in sorted(res, key=lambda k: -max(x[0] for x in res[k].values())):
            r = sorted(((d, f, n) for n, (d, f) in res[k].items()), reverse=True)
            if r[0][0] > 0.006:
                print("   %-22s %s" % (k, "  ".join("%s %.1f@%.2f" % (n, d * 100, f / 30) for d, f, n in r[:4])))


def note(res, key, body, f, depth):
    r = res.setdefault(key, {})
    if body not in r or depth > r[body][0]:
        r[body] = (depth, f)


if __name__ == "__main__":
    what = sys.argv[1]
    if what == "strip":
        strip(sys.argv[2], sys.argv[3])
    elif what == "measure":
        measure(sys.argv[2])
    elif what == "wheel":
        wheel(sys.argv[2], sys.argv[3] if len(sys.argv) > 3 and sys.argv[3][:2] != "--" else HUD)
