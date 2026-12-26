"""The small white pictures of the vault's poses, one for each card: pose_<kind>_<clip>.png, drawn from the clips themselves on
the game's own body, as emotes_look.py draws those of the emotes.

  python3 poses_look.py [folder]        without a folder Unity's Resources/Art/Hud

Needs numpy and Pillow."""
import json
import math
import os
import struct
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

import emotes_look as look

CLIPS = os.path.join(os.path.dirname(look.MESHY), "")
FILES = ("character.glb", "anims_extra.glb", "anims_extra2.glb")
# picture: the clip, when in it (a share of its length), how far he is turned, the marks beside him
PICTURES = {
    "pose_lobby_auto": ("lobby_easy", 0.5, 18, []),
    "pose_lobby_random": ("lobby_hip", 0.5, -18, [("star", 0.80, 0.20, 0.13), ("star", 0.20, 0.30, 0.09)]),
    "pose_lobby_lobby_hip": ("lobby_hip", 0.5, 18, []),
    "pose_lobby_lobby_shift": ("lobby_shift", 0.5, 18, []),
    "pose_lobby_lobby_look": ("lobby_look", 0.45, 18, []),
    "pose_lobby_lobby_stance": ("lobby_stance", 0.0, 18, []),
    "pose_victory_auto": ("victory", 0.5, 0, [("star", 0.16, 0.52, 0.10), ("star", 0.84, 0.52, 0.10)]),
    "pose_victory_victory": ("victory", 0.5, 18, []),
    "pose_victory_victory_pose": ("victory_pose", 0.7, 18, []),
}
LOW, HIGH = -0.02, 2.12        # the picture's foot and height (m), the same for all of them


def read(path):
    raw = open(path, "rb").read()
    n = struct.unpack("<I", raw[12:16])[0]
    return json.loads(raw[20:20 + n]), raw[20 + n + 8:]


def values(g, data, i):
    a = g["accessors"][i]
    v = g["bufferViews"][a["bufferView"]]
    t, c = np.dtype(look.TYPES[a["componentType"]]), look.COUNT[a["type"]]
    o, st = v.get("byteOffset", 0) + a.get("byteOffset", 0), v.get("byteStride", 0) or t.itemsize * c
    buf = np.frombuffer(data, np.uint8, count=st * (a["count"] - 1) + t.itemsize * c, offset=o)
    out = buf[np.arange(a["count"])[:, None] * st + np.arange(t.itemsize * c)[None]].copy().view(t).reshape(a["count"], c)
    return out.astype(np.float64) / np.iinfo(t).max if a.get("normalized") else out.astype(np.float64)


def clip_at(name, share):
    """The bones' own values in clip `name` at that moment: bone -> {"rotation" | "translation": value}."""
    for f in FILES:
        g, data = read(os.path.join(CLIPS, f))
        for a in g.get("animations", []):
            if a["name"] != name:
                continue
            out, end = {}, max(values(g, data, s["input"])[-1, 0] for s in a["samplers"])
            for ch in a["channels"]:
                s = a["samplers"][ch["sampler"]]
                t, v = values(g, data, s["input"])[:, 0], values(g, data, s["output"])
                k = min(len(t) - 1, int(np.searchsorted(t, share * end)))
                out.setdefault(g["nodes"][ch["target"]["node"]]["name"], {})[ch["target"]["path"]] = v[k]
            return out
    raise SystemExit("no clip " + name)


def matrix(node, own):
    t, r, s = (own.get(k, node.get(k, d)) for k, d in (("translation", [0, 0, 0]), ("rotation", [0, 0, 0, 1]), ("scale", [1, 1, 1])))
    x, y, z, w = r
    m = np.eye(4)
    m[:3, :3] = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                          [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                          [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]]) * np.array(s)
    m[:3, 3] = t
    return m


def posed(body, g, data, own):
    """The body's points (he looks along -Y, up is Z) with its bones as `own` has them."""
    nodes = g["nodes"]
    parent = {c: i for i, n in enumerate(nodes) for c in n.get("children", [])}
    world = {}

    def at(i):
        if i not in world:
            m = matrix(nodes[i], own.get(nodes[i].get("name", ""), {}))
            world[i] = at(parent[i]) @ m if i in parent else m
        return world[i]
    skin = g["skins"][0]
    inv = values(g, data, skin["inverseBindMatrices"]).reshape(-1, 4, 4).transpose(0, 2, 1)
    m = np.stack([at(j) @ inv[k] for k, j in enumerate(skin["joints"])])
    a = np.einsum("nk,nkij->nij", body.w, m[body.j][:, :, :3, :])
    v = np.stack([body.v[:, 0], body.v[:, 2], -body.v[:, 1]], 1)
    p = np.einsum("nij,nj->ni", a[:, :, :3], v) + a[:, :, 3]
    return np.stack([p[:, 0], -p[:, 2], p[:, 1]], 1)


def main(folder):
    body = look.Body("hero_75")
    g, data = read(os.path.join(look.MESHY, "hero_75.glb"))
    for name, (clip, share, turn, marks) in PICTURES.items():
        d, who = look.seen(body, posed(body, g, data, clip_at(clip, share)), turn, LOW, HIGH, 0.0)
        there, cut = d > -8, np.zeros_like(d, bool)
        for part in range(6):
            if (who == part).any():
                cut |= (who != part) & (look.nearest(np.where(who == part, d, -9.0), int(2.4 * look.FINE)) - d > 0.035)
        im = Image.fromarray(np.where(there & ~cut, 255, 0).astype(np.uint8), "L").filter(ImageFilter.MedianFilter(4 * look.FINE + 1))
        look.beside(ImageDraw.Draw(im), marks)
        out = Image.new("RGBA", (look.SIDE, look.SIDE), (255, 255, 255, 0))
        out.putalpha(im.resize((look.SIDE, look.SIDE), Image.BOX))
        out.save(os.path.join(folder, name + ".png"))
        print(name, "%.1f %% white" % (np.asarray(out)[:, :, 3].mean() / 2.55))


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else look.HUD)
